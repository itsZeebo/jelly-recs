using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FriendsRecommend.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.FriendsRecommend.Tasks;

/// <summary>
/// Full rebuild of the collection. Safety net for anything the event listener missed.
/// </summary>
public class SyncCollectionTask : IScheduledTask
{
    private readonly CollectionSyncService _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncCollectionTask"/> class.
    /// </summary>
    /// <param name="sync">Sync service.</param>
    public SyncCollectionTask(CollectionSyncService sync)
    {
        _sync = sync;
    }

    /// <inheritdoc />
    public string Name => "Rebuild Friends Recommend collection";

    /// <inheritdoc />
    public string Key => "FriendsRecommendSync";

    /// <inheritdoc />
    public string Description => "Rebuilds the shared recommendations collection from everyone's favorites.";

    /// <inheritdoc />
    public string Category => "Friends Recommend";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        progress.Report(0);
        await _sync.SyncAsync(cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger },
            new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromHours(6).Ticks },
        ];
    }
}
