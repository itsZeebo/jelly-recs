using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.FriendsRecommend.Core;

/// <summary>
/// Remembers when each title first entered the collection, so newer recommendations sort first.
/// </summary>
public sealed class FirstSeenStore
{
    private readonly string _path;
    private readonly object _lock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="FirstSeenStore"/> class.
    /// </summary>
    /// <param name="dataFolder">Folder to store the file in.</param>
    public FirstSeenStore(string dataFolder)
    {
        _path = Path.Combine(dataFolder, "first-seen.json");
    }

    /// <summary>
    /// Records "now" for new items and forgets items that left the collection.
    /// </summary>
    /// <param name="current">Items currently recommended.</param>
    /// <param name="persist">Whether to write the result to disk.</param>
    /// <returns>First-seen time per current item.</returns>
    public Dictionary<Guid, DateTime> Update(IReadOnlyCollection<Guid> current, bool persist)
    {
        lock (_lock)
        {
            var stored = Load();
            var now = DateTime.UtcNow;
            var result = current.ToDictionary(id => id, id => stored.TryGetValue(id, out var t) ? t : now);
            if (persist && (result.Count != stored.Count || result.Keys.Any(k => !stored.ContainsKey(k))))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(result));
                File.Move(tmp, _path, overwrite: true);
            }

            return result;
        }
    }

    private Dictionary<Guid, DateTime> Load()
        => File.Exists(_path)
            ? JsonSerializer.Deserialize<Dictionary<Guid, DateTime>>(File.ReadAllText(_path)) ?? new()
            : new();
}
