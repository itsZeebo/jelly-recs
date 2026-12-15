using Jellyfin.Plugin.FriendsRecommend.Core;
using Xunit;

namespace Jellyfin.Plugin.FriendsRecommend.Tests;

public class RecommendationRulesTests
{
    private static readonly Guid Alice = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();
    private static readonly Guid Movie = Guid.NewGuid();
    private static readonly Guid Show = Guid.NewGuid();

    private static HashSet<string> Pre(params (Guid U, Guid I)[] keys)
        => keys.Select(k => RecommendationRules.Key(k.U, k.I)).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void PostLaunchFavorite_CountsEvenIfUnwatched()
    {
        var fav = new FavoriteFact(Alice, Movie, Watched: false);
        Assert.True(RecommendationRules.Counts(fav, Pre(), PreLaunchMode.WatchedOnly));
        Assert.True(RecommendationRules.Counts(fav, Pre(), PreLaunchMode.None));
    }

    [Theory]
    [InlineData(PreLaunchMode.WatchedOnly, true, true)]
    [InlineData(PreLaunchMode.WatchedOnly, false, false)]
    [InlineData(PreLaunchMode.All, false, true)]
    [InlineData(PreLaunchMode.None, true, false)]
    public void PreLaunchFavorite_FollowsMode(PreLaunchMode mode, bool watched, bool expected)
    {
        var fav = new FavoriteFact(Alice, Movie, watched);
        Assert.Equal(expected, RecommendationRules.Counts(fav, Pre((Alice, Movie)), mode));
    }

    [Fact]
    public void Snapshot_IsPerUser()
    {
        // Alice's pre-launch favorite doesn't make Bob's new favorite "pre-launch".
        var bobFav = new FavoriteFact(Bob, Movie, Watched: false);
        Assert.True(RecommendationRules.Counts(bobFav, Pre((Alice, Movie)), PreLaunchMode.WatchedOnly));
    }

    [Fact]
    public void ComputeRecommended_DedupesAndExcludesUsers()
    {
        var favs = new[]
        {
            new FavoriteFact(Alice, Movie, true),
            new FavoriteFact(Bob, Movie, true),
            new FavoriteFact(Bob, Show, false),
        };

        var all = RecommendationRules.ComputeRecommended(favs, Pre(), PreLaunchMode.WatchedOnly, new HashSet<Guid>());
        Assert.Equal(new HashSet<Guid> { Movie, Show }, all);

        var noBob = RecommendationRules.ComputeRecommended(favs, Pre(), PreLaunchMode.WatchedOnly, new HashSet<Guid> { Bob });
        Assert.Equal(new HashSet<Guid> { Movie }, noBob);
    }

    [Fact]
    public void ComputeRecommended_ItemStaysIfAnyoneCounts()
    {
        // Alice's old unwatched favorite doesn't count, but Bob's new one does.
        var favs = new[] { new FavoriteFact(Alice, Show, false), new FavoriteFact(Bob, Show, false) };
        var result = RecommendationRules.ComputeRecommended(favs, Pre((Alice, Show)), PreLaunchMode.WatchedOnly, new HashSet<Guid>());
        Assert.Contains(Show, result);
    }

    [Fact]
    public void Prune_DropsUnfavorited()
    {
        var current = Pre((Alice, Movie));
        var pruned = RecommendationRules.Prune(Pre((Alice, Movie), (Alice, Show)), current);
        Assert.Equal(current, pruned);
    }

    [Fact]
    public void Diff_AddsAndRemoves()
    {
        var other = Guid.NewGuid();
        var (add, remove) = RecommendationRules.Diff(new HashSet<Guid> { Movie, other }, new HashSet<Guid> { Movie, Show });
        Assert.Equal(new[] { Show }, add);
        Assert.Equal(new[] { other }, remove);
    }

    [Fact]
    public void Order_MostRecommendedFirst_ThenNewest()
    {
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        var favs = new[]
        {
            new FavoriteFact(Alice, older, true),
            new FavoriteFact(Alice, newer, true),
            new FavoriteFact(Alice, Movie, true),
            new FavoriteFact(Bob, Movie, true),
        };
        var seen = new Dictionary<Guid, DateTime>
        {
            [older] = new DateTime(2026, 1, 1),
            [newer] = new DateTime(2026, 6, 1),
            [Movie] = new DateTime(2025, 1, 1),
        };

        Assert.Equal(new[] { Movie, newer, older }, RecommendationRules.Order(favs, seen));
    }
}
