using Jellyfin.Plugin.FriendsRecommend.Core;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.FriendsRecommend.Configuration;

/// <summary>
/// Plugin settings.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the collection name shown to users.
    /// </summary>
    public string CollectionName { get; set; } = "Friends Recommend";

    /// <summary>
    /// Gets or sets how favorites made before launch are treated.
    /// </summary>
    public PreLaunchMode PreLaunchMode { get; set; } = PreLaunchMode.WatchedOnly;

    /// <summary>
    /// Gets or sets user ids (N or D format) whose favorites never count.
    /// </summary>
    public string[] ExcludedUserIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the managed collection. Managed by the plugin.
    /// </summary>
    public string CollectionId { get; set; } = string.Empty;
}
