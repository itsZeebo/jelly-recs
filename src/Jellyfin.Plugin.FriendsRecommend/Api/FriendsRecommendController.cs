using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FriendsRecommend.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.FriendsRecommend.Api;

/// <summary>
/// Admin-only endpoints used by the plugin's settings page.
/// </summary>
[ApiController]
[Route("FriendsRecommend")]
[Authorize(Policy = Policies.RequiresElevation)]
public class FriendsRecommendController : ControllerBase
{
    private readonly CollectionSyncService _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="FriendsRecommendController"/> class.
    /// </summary>
    /// <param name="sync">Sync service.</param>
    public FriendsRecommendController(CollectionSyncService sync)
    {
        _sync = sync;
    }

    /// <summary>
    /// Shows what a sync would do, without changing anything.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Counts only; never who favorited what.</returns>
    [HttpGet("Preview")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public Task<SyncResult> Preview(CancellationToken cancellationToken) => _sync.PreviewAsync(cancellationToken);

    /// <summary>
    /// Runs a sync now.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>What was changed.</returns>
    [HttpPost("Sync")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public Task<SyncResult> Sync(CancellationToken cancellationToken) => _sync.SyncAsync(cancellationToken);
}
