using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Jellyfin.Plugin.FriendsRecommend.Core;

/// <summary>
/// Persists the set of favorites that existed when the plugin was first run ("launch").
/// </summary>
public sealed class LaunchSnapshotStore
{
    private readonly string _path;
    private readonly object _lock = new();
    private Snapshot? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaunchSnapshotStore"/> class.
    /// </summary>
    /// <param name="dataFolder">Folder to store the snapshot file in.</param>
    public LaunchSnapshotStore(string dataFolder)
    {
        _path = Path.Combine(dataFolder, "launch-snapshot.json");
    }

    /// <summary>
    /// Gets a value indicating whether the launch snapshot has been taken.
    /// </summary>
    public bool Exists
    {
        get
        {
            lock (_lock)
            {
                return Load() is not null;
            }
        }
    }

    /// <summary>
    /// Gets when the snapshot was taken, or null.
    /// </summary>
    public DateTime? TakenUtc
    {
        get
        {
            lock (_lock)
            {
                return Load()?.TakenUtc;
            }
        }
    }

    /// <summary>
    /// Returns a copy of the snapshot keys (empty if none taken).
    /// </summary>
    /// <returns>The keys.</returns>
    public HashSet<string> GetKeys()
    {
        lock (_lock)
        {
            return new HashSet<string>(Load()?.Keys ?? new List<string>(), StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Creates the snapshot if it does not exist yet.
    /// </summary>
    /// <param name="keys">Keys of all favorites right now.</param>
    /// <returns>True if a new snapshot was written.</returns>
    public bool TakeIfMissing(IEnumerable<string> keys)
    {
        lock (_lock)
        {
            if (Load() is not null)
            {
                return false;
            }

            Save(new Snapshot { TakenUtc = DateTime.UtcNow, Keys = new List<string>(keys) });
            return true;
        }
    }

    /// <summary>
    /// Replaces the snapshot keys, keeping the original timestamp.
    /// </summary>
    /// <param name="keys">New keys.</param>
    public void Replace(IEnumerable<string> keys)
    {
        lock (_lock)
        {
            var existing = Load();
            if (existing is null)
            {
                return;
            }

            Save(new Snapshot { TakenUtc = existing.TakenUtc, Keys = new List<string>(keys) });
        }
    }

    /// <summary>
    /// Removes one key (the user un-favorited the item).
    /// </summary>
    /// <param name="key">Key to remove.</param>
    public void Remove(string key)
    {
        lock (_lock)
        {
            var existing = Load();
            if (existing is null || !existing.Keys.Remove(key))
            {
                return;
            }

            Save(existing);
        }
    }

    /// <summary>
    /// Deletes the snapshot so the next sync treats "now" as launch.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _cache = null;
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
    }

    private Snapshot? Load()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        if (!File.Exists(_path))
        {
            return null;
        }

        _cache = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(_path));
        return _cache;
    }

    private void Save(Snapshot snapshot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot));
        File.Move(tmp, _path, overwrite: true);
        _cache = snapshot;
    }

    private sealed class Snapshot
    {
        public DateTime TakenUtc { get; set; }

        public List<string> Keys { get; set; } = new();
    }
}
