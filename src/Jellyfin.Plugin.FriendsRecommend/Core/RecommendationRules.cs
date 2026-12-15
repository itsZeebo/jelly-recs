using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.FriendsRecommend.Core;

/// <summary>
/// One user's favorite on a movie or series.
/// </summary>
/// <param name="UserId">The user who favorited the item.</param>
/// <param name="ItemId">The movie or series.</param>
/// <param name="Watched">Movie played, or at least one episode of the series played.</param>
public sealed record FavoriteFact(Guid UserId, Guid ItemId, bool Watched);

/// <summary>
/// How favorites that existed before the plugin was installed are treated.
/// </summary>
public enum PreLaunchMode
{
    /// <summary>Count them only if the user watched the item.</summary>
    WatchedOnly = 0,

    /// <summary>Count all of them.</summary>
    All = 1,

    /// <summary>Ignore them; only favorites made after launch count.</summary>
    None = 2,
}

/// <summary>
/// Pure decision logic, kept free of Jellyfin types so it can be unit tested.
/// </summary>
public static class RecommendationRules
{
    /// <summary>
    /// Builds the snapshot key for a (user, item) favorite.
    /// </summary>
    /// <param name="userId">User id.</param>
    /// <param name="itemId">Item id.</param>
    /// <returns>The key.</returns>
    public static string Key(Guid userId, Guid itemId) => userId.ToString("N") + ":" + itemId.ToString("N");

    /// <summary>
    /// Decides whether a single favorite counts as a recommendation.
    /// </summary>
    /// <param name="fav">The favorite.</param>
    /// <param name="preLaunch">Keys of favorites that existed at launch.</param>
    /// <param name="mode">Pre-launch handling.</param>
    /// <returns>True if it counts.</returns>
    public static bool Counts(FavoriteFact fav, IReadOnlySet<string> preLaunch, PreLaunchMode mode)
    {
        if (!preLaunch.Contains(Key(fav.UserId, fav.ItemId)))
        {
            // Made after launch: a heart now means "recommend", watched or not.
            return true;
        }

        return mode switch
        {
            PreLaunchMode.All => true,
            PreLaunchMode.None => false,
            _ => fav.Watched,
        };
    }

    /// <summary>
    /// Computes the set of item ids that belong in the collection.
    /// </summary>
    /// <param name="favorites">All current movie/series favorites.</param>
    /// <param name="preLaunch">Keys of favorites that existed at launch.</param>
    /// <param name="mode">Pre-launch handling.</param>
    /// <param name="excludedUsers">Users whose favorites never count.</param>
    /// <returns>Item ids.</returns>
    public static HashSet<Guid> ComputeRecommended(
        IEnumerable<FavoriteFact> favorites,
        IReadOnlySet<string> preLaunch,
        PreLaunchMode mode,
        IReadOnlySet<Guid> excludedUsers)
    {
        return favorites
            .Where(f => !excludedUsers.Contains(f.UserId))
            .Where(f => Counts(f, preLaunch, mode))
            .Select(f => f.ItemId)
            .ToHashSet();
    }

    /// <summary>
    /// Orders recommended items: most recommenders first, then most recently added, then by id
    /// so the order is stable.
    /// </summary>
    /// <param name="favorites">Favorites that count (after exclusions and the pre-launch rule).</param>
    /// <param name="firstSeen">When each item first appeared in the collection.</param>
    /// <returns>Ordered item ids.</returns>
    public static List<Guid> Order(IEnumerable<FavoriteFact> favorites, IReadOnlyDictionary<Guid, DateTime> firstSeen)
    {
        return favorites
            .GroupBy(f => f.ItemId)
            .Select(g => (Id: g.Key, Count: g.Select(f => f.UserId).Distinct().Count()))
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => firstSeen.TryGetValue(x.Id, out var t) ? t : DateTime.MaxValue)
            .ThenBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();
    }

    /// <summary>
    /// Drops snapshot entries that are no longer favorites, so that un-favoriting and
    /// re-favoriting after launch makes the favorite count as a new one.
    /// </summary>
    /// <param name="preLaunch">Current snapshot.</param>
    /// <param name="currentFavoriteKeys">Keys of all current favorites.</param>
    /// <returns>The pruned snapshot.</returns>
    public static HashSet<string> Prune(IEnumerable<string> preLaunch, IReadOnlySet<string> currentFavoriteKeys)
        => preLaunch.Where(currentFavoriteKeys.Contains).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Works out which items to add to and remove from the collection.
    /// </summary>
    /// <param name="current">Item ids currently in the collection.</param>
    /// <param name="desired">Item ids that should be in it.</param>
    /// <returns>Items to add and to remove.</returns>
    public static (List<Guid> ToAdd, List<Guid> ToRemove) Diff(IReadOnlySet<Guid> current, IReadOnlySet<Guid> desired)
        => (desired.Where(id => !current.Contains(id)).ToList(), current.Where(id => !desired.Contains(id)).ToList());
}
