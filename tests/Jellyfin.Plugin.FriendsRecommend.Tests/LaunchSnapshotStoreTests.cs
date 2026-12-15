using Jellyfin.Plugin.FriendsRecommend.Core;
using Xunit;

namespace Jellyfin.Plugin.FriendsRecommend.Tests;

public sealed class LaunchSnapshotStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fr-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void TakeIfMissing_OnlyOnce_AndPersists()
    {
        var store = new LaunchSnapshotStore(_dir);
        Assert.False(store.Exists);
        Assert.True(store.TakeIfMissing(new[] { "a", "b" }));
        Assert.False(store.TakeIfMissing(new[] { "c" }));

        var reloaded = new LaunchSnapshotStore(_dir);
        Assert.True(reloaded.Exists);
        Assert.NotNull(reloaded.TakenUtc);
        Assert.Equal(new HashSet<string> { "a", "b" }, reloaded.GetKeys());
    }

    [Fact]
    public void Remove_And_Replace_KeepTimestamp()
    {
        var store = new LaunchSnapshotStore(_dir);
        store.TakeIfMissing(new[] { "a", "b", "c" });
        var taken = store.TakenUtc;

        store.Remove("a");
        store.Replace(new[] { "b" });

        var reloaded = new LaunchSnapshotStore(_dir);
        Assert.Equal(new HashSet<string> { "b" }, reloaded.GetKeys());
        Assert.Equal(taken, reloaded.TakenUtc);
    }

    [Fact]
    public void Remove_And_Replace_NoopWithoutSnapshot()
    {
        var store = new LaunchSnapshotStore(_dir);
        store.Remove("a");
        store.Replace(new[] { "a" });
        Assert.False(store.Exists);
    }
}
