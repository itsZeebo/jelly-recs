using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FriendsRecommend.Core;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FriendsRecommend.Services;

/// <summary>
/// Listens for favorite and played changes and schedules a debounced sync.
/// </summary>
public sealed class FavoriteListener : IHostedService, IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(15);

    private readonly IUserDataManager _userDataManager;
    private readonly CollectionSyncService _sync;
    private readonly ILogger<FavoriteListener> _logger;
    private readonly Timer _timer;

    /// <summary>
    /// Initializes a new instance of the <see cref="FavoriteListener"/> class.
    /// </summary>
    /// <param name="userDataManager">User data manager.</param>
    /// <param name="sync">Sync service.</param>
    /// <param name="logger">Logger.</param>
    public FavoriteListener(IUserDataManager userDataManager, CollectionSyncService sync, ILogger<FavoriteListener> logger)
    {
        _userDataManager = userDataManager;
        _sync = sync;
        _logger = logger;
        _timer = new Timer(_ => _ = RunSyncAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _userDataManager.UserDataSaved += OnUserDataSaved;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _userDataManager.UserDataSaved -= OnUserDataSaved;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => _timer.Dispose();

    private void OnUserDataSaved(object? sender, UserDataSaveEventArgs e)
    {
        var item = e.Item;
        var isTitle = item is Movie || item is Series;

        switch (e.SaveReason)
        {
            case UserDataSaveReason.UpdateUserRating:
            case UserDataSaveReason.UpdateUserData:
            case UserDataSaveReason.Import:
                if (!isTitle)
                {
                    return;
                }

                // Un-favorited: forget it was a pre-launch favorite, so favoriting it
                // again later counts as a new (post-launch) recommendation.
                if (e.UserData is { IsFavorite: false })
                {
                    _sync.Snapshot.Remove(RecommendationRules.Key(e.UserId, item.Id));
                }

                break;

            case UserDataSaveReason.TogglePlayed:
            case UserDataSaveReason.PlaybackFinished:
                // A pre-launch favorite can start counting once it's watched.
                if (!(isTitle || item is Episode))
                {
                    return;
                }

                break;

            default:
                return;
        }

        _timer.Change(Debounce, Timeout.InfiniteTimeSpan);
    }

    private async Task RunSyncAsync()
    {
        try
        {
            await _sync.SyncAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Friends Recommend: sync after favorite change failed");
        }
    }
}
