using Bloxstrap.Models.Entities;

namespace Bloxstrap.Integrations;

public static class RecentGames
{
    public static ActivityData[] SelectLatest(IEnumerable<ActivityData> history)
    {
        var seenPlaces = new HashSet<long>();
        var seenGames = new HashSet<long>();
        var result = new List<ActivityData>(4);
        foreach (var game in history.Where(x => x.PlaceId > 0).OrderByDescending(x => x.TimeJoined))
        {
            bool newPlace = seenPlaces.Add(game.PlaceId);
            bool newGame = game.UniverseId <= 0 || seenGames.Add(game.UniverseId);
            if (!newPlace || !newGame) continue;
            result.Add(game);
            if (result.Count == 4) break;
        }
        return result.ToArray();
    }
}
