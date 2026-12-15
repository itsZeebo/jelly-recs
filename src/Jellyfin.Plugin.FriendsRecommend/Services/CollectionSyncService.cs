using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.FriendsRecommend.Core;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FriendsRecommend.Services;

/// <summary>
/// Result of a sync or a dry run.
/// </summary>
public sealed class SyncResult
{
    /// <summary>Gets or sets a value indicating whether changes were applied.</summary>
    public bool Applied { get; set; }

    /// <summary>Gets or sets when the launch snapshot was taken (null: not yet; the next sync takes it).</summary>
    public DateTime? LaunchUtc { get; set; }

    /// <summary>Gets or sets the number of users with at least one counted favorite.</summary>
    public int ContributingUsers { get; set; }

    /// <summary>Gets or sets the number of movie/series favorites across all non-excluded users.</summary>
    public int TotalFavorites { get; set; }

    /// <summary>Gets or sets how many of those existed before launch.</summary>
    public int PreLaunchFavorites { get; set; }

    /// <summary>Gets or sets how many favorites were not counted because of the pre-launch rule.</summary>
    public int PreLaunchNotCounted { get; set; }

    /// <summary>Gets or sets the number of distinct titles that belong in the collection.</summary>
    public int CollectionSize { get; set; }

    /// <summary>Gets or sets the number of titles added (or that would be added).</summary>
    public int Added { get; set; }

    /// <summary>Gets or sets the number of titles removed (or that would be removed).</summary>
    public int Removed { get; set; }
}

/// <summary>
/// Rebuilds the shared collection from everyone's favorites.
/// </summary>
public sealed class CollectionSyncService : IDisposable
{
    /// <summary>
    /// Keep the order the plugin sets (most recommended first, then newest).
    /// A per-user "unwatched first" order isn't possible: in Jellyfin 12.4 the IsPlayed and
    /// IsUnplayed comparers both register as IsUnplayed, so that sort can put watched titles first.
    /// </summary>
    public const string DisplayOrder = "Default";

    private const string Overview = "Movies and shows people on this server marked as favorite. Tap the heart on something you loved to recommend it here. It's anonymous.";

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ICollectionManager _collectionManager;
    private readonly ILogger<CollectionSyncService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LaunchSnapshotStore? _snapshot;
    private FirstSeenStore? _firstSeen;

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionSyncService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="userManager">User manager.</param>
    /// <param name="userDataManager">User data manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="logger">Logger.</param>
    public CollectionSyncService(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        ICollectionManager collectionManager,
        ILogger<CollectionSyncService> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _collectionManager = collectionManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets the launch snapshot store.
    /// </summary>
    public LaunchSnapshotStore Snapshot => _snapshot ??= new LaunchSnapshotStore(Plugin.Instance!.DataFolderPath);

    private FirstSeenStore FirstSeen => _firstSeen ??= new FirstSeenStore(Plugin.Instance!.DataFolderPath);

    /// <summary>
    /// Computes what a sync would do without changing anything.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public Task<SyncResult> PreviewAsync(CancellationToken cancellationToken) => RunAsync(false, cancellationToken);

    /// <summary>
    /// Brings the collection in line with current favorites.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public Task<SyncResult> SyncAsync(CancellationToken cancellationToken) => RunAsync(true, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task<SyncResult> RunAsync(bool apply, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RunLockedAsync(apply, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SyncResult> RunLockedAsync(bool apply, CancellationToken cancellationToken)
    {
        var plugin = Plugin.Instance!;
        var config = plugin.Configuration;
        var excluded = ParseIds(config.ExcludedUserIds);

        // 1. Everyone's current movie/series favorites.
        var raw = new List<(User User, BaseItem Item)>();
        foreach (var user in _userManager.GetUsers())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var items = _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IsFavorite = true,
                Recursive = true,
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
                DtoOptions = new DtoOptions(false),
            });
            raw.AddRange(items.Select(i => (user, i)));
        }

        var currentKeys = raw.Select(r => RecommendationRules.Key(r.User.Id, r.Item.Id)).ToHashSet(StringComparer.Ordinal);

        // 2. Launch snapshot: taken on the first real sync. A dry run before that treats
        //    every existing favorite as pre-launch, which is what the first sync will do.
        HashSet<string> preLaunch;
        if (!Snapshot.Exists)
        {
            if (apply)
            {
                Snapshot.TakeIfMissing(currentKeys);
                _logger.LogInformation("Friends Recommend: launch snapshot taken with {Count} existing favorites", currentKeys.Count);
            }

            preLaunch = currentKeys;
        }
        else
        {
            var stored = Snapshot.GetKeys();
            preLaunch = RecommendationRules.Prune(stored, currentKeys);
            if (apply && preLaunch.Count != stored.Count)
            {
                Snapshot.Replace(preLaunch);
            }
        }

        // 3. Decide. Watched status only matters for pre-launch favorites.
        var facts = new List<FavoriteFact>();
        foreach (var (user, item) in raw)
        {
            if (excluded.Contains(user.Id))
            {
                continue;
            }

            var key = RecommendationRules.Key(user.Id, item.Id);
            var needWatched = config.PreLaunchMode == PreLaunchMode.WatchedOnly && preLaunch.Contains(key);
            facts.Add(new FavoriteFact(user.Id, item.Id, needWatched && IsWatched(user, item)));
        }

        var desired = RecommendationRules.ComputeRecommended(facts, preLaunch, config.PreLaunchMode, excluded);
        var counted = facts.Where(f => RecommendationRules.Counts(f, preLaunch, config.PreLaunchMode)).ToList();
        var firstSeen = FirstSeen.Update(desired, persist: apply);
        var ordered = RecommendationRules.Order(counted, firstSeen);

        var result = new SyncResult
        {
            Applied = apply,
            LaunchUtc = Snapshot.TakenUtc,
            TotalFavorites = facts.Count,
            PreLaunchFavorites = facts.Count(f => preLaunch.Contains(RecommendationRules.Key(f.UserId, f.ItemId))),
            PreLaunchNotCounted = facts.Count(f => !RecommendationRules.Counts(f, preLaunch, config.PreLaunchMode)),
            ContributingUsers = counted.Select(f => f.UserId).Distinct().Count(),
            CollectionSize = desired.Count,
        };

        // 4. Compare with the collection.
        var collection = FindCollection(config.CollectionId);
        var current = collection is null
            ? new HashSet<Guid>()
            : collection.LinkedChildren.Where(c => c.ItemId.HasValue).Select(c => c.ItemId!.Value).ToHashSet();
        var (toAdd, toRemove) = RecommendationRules.Diff(current, desired);
        result.Added = toAdd.Count;
        result.Removed = toRemove.Count;

        if (!apply)
        {
            return result;
        }

        if (collection is null)
        {
            if (desired.Count == 0)
            {
                // Don't show an empty collection; create it once there's something in it.
                return result;
            }

            collection = await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions
            {
                Name = config.CollectionName,
                IsLocked = true,
                ItemIdList = ordered.Select(id => id.ToString("N")).ToArray(),
            }).ConfigureAwait(false);

            config.CollectionId = collection.Id.ToString("N");
            plugin.SaveConfiguration();
            _logger.LogInformation("Friends Recommend: created collection {Name} with {Count} titles", config.CollectionName, desired.Count);
        }
        else
        {
            if (toAdd.Count > 0)
            {
                await _collectionManager.AddToCollectionAsync(collection.Id, toAdd).ConfigureAwait(false);
            }

            if (toRemove.Count > 0)
            {
                await _collectionManager.RemoveFromCollectionAsync(collection.Id, toRemove).ConfigureAwait(false);
            }

            if (toAdd.Count + toRemove.Count > 0)
            {
                _logger.LogInformation("Friends Recommend: added {Added}, removed {Removed}", toAdd.Count, toRemove.Count);
            }
        }

        // Re-read: the collection manager may have replaced the cached instance.
        collection = FindCollection(config.CollectionId) ?? collection;
        var reordered = ReorderLinkedChildren(collection, ordered);
        await SaveIfChangedAsync(collection, config.CollectionName, reordered, cancellationToken).ConfigureAwait(false);
        return result;
    }

    private bool IsWatched(User user, BaseItem item)
    {
        if (item is Series)
        {
            return _libraryManager.GetCount(new InternalItemsQuery(user)
            {
                AncestorIds = [item.Id],
                IncludeItemTypes = [BaseItemKind.Episode],
                IsPlayed = true,
                Recursive = true,
                Limit = 1,
            }) > 0;
        }

        var data = _userDataManager.GetUserData(user, item);
        return data is not null && (data.Played || data.PlayCount > 0);
    }

    private BoxSet? FindCollection(string id)
        => Guid.TryParse(id, out var guid) ? _libraryManager.GetItemById(guid) as BoxSet : null;

    private static bool ReorderLinkedChildren(BoxSet collection, IReadOnlyList<Guid> ordered)
    {
        var rank = new Dictionary<Guid, int>();
        for (var i = 0; i < ordered.Count; i++)
        {
            rank[ordered[i]] = i;
        }

        var reordered = collection.LinkedChildren
            .OrderBy(c => c.ItemId.HasValue && rank.TryGetValue(c.ItemId.Value, out var r) ? r : int.MaxValue)
            .ToArray();
        if (reordered.SequenceEqual(collection.LinkedChildren))
        {
            return false;
        }

        collection.LinkedChildren = reordered;
        return true;
    }

    private static async Task SaveIfChangedAsync(BoxSet collection, string name, bool reordered, CancellationToken cancellationToken)
    {
        if (!reordered
            && string.Equals(collection.DisplayOrder, DisplayOrder, StringComparison.Ordinal)
            && string.Equals(collection.Name, name, StringComparison.Ordinal)
            && string.Equals(collection.Overview, Overview, StringComparison.Ordinal)
            && collection.IsLocked)
        {
            return;
        }

        collection.DisplayOrder = DisplayOrder;
        collection.Name = name;
        collection.Overview = Overview;
        collection.IsLocked = true;
        await collection.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
    }

    private static HashSet<Guid> ParseIds(IEnumerable<string> ids)
    {
        var set = new HashSet<Guid>();
        foreach (var id in ids)
        {
            if (Guid.TryParse(id, out var guid))
            {
                set.Add(guid);
            }
        }

        return set;
    }
}
