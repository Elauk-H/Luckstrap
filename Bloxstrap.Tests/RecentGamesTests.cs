using Bloxstrap.Integrations;
using Bloxstrap.Models.Entities;
using Xunit;

namespace Bloxstrap.Tests;

public class RecentGamesTests
{
    [Fact]
    public void KeepsOnlyFourDistinctGamesNewestFirst()
    {
        static ActivityData Entry(long place, long universe, int minute) => new()
        {
            PlaceId = place, UniverseId = universe, TimeJoined = DateTime.Today.AddMinutes(minute)
        };
        var rows = new[] { Entry(1, 2, 1), Entry(2, 0, 5), Entry(3, 2, 6), Entry(0, 10, 9),
            Entry(4, 4, 4), Entry(5, 5, 3), Entry(6, 6, 2), Entry(2, 0, 7) };
        Assert.Equal(new long[] { 2, 3, 4, 5 }, RecentGames.SelectLatest(rows).Select(x => x.PlaceId).ToArray());
        Assert.Empty(RecentGames.SelectLatest(Array.Empty<ActivityData>()));
    }
}
