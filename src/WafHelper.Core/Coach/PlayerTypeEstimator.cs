using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// Estimates the player type (Anführer, Künstler, Analytiker, Teamspieler).
/// The game derives it from the six character traits plus some skills; this rule was fitted to the
/// in-game symbols of 19 players (16/19 correct), so the UI marks it as an estimate.
/// Traits: 0 Aufgeschlossenheit, 1 Perfektionismus, 2 Geselligkeit, 3 Verträglichkeit, 4 Selbstsicherheit, 5 Verhandlungen.
/// </summary>
public static class PlayerTypeEstimator
{
    public static PlayerType Estimate(Player p) => Scores(p).MaxBy(kv => kv.Value).Key;

    public static IReadOnlyDictionary<PlayerType, int> Scores(Player p)
    {
        var c = p.Character;
        return new Dictionary<PlayerType, int>
        {
            [PlayerType.Anfuehrer] = 2 * c[4],
            [PlayerType.Analytiker] = c[4] + c[5],
            [PlayerType.Teamspieler] = c[2] + c[3],
            [PlayerType.Kuenstler] = c[0] + c[1],
        };
    }

    /// <summary>Strength of the type expression 1..3 (game shows three variants per type).</summary>
    public static int Intensity(Player p)
    {
        var top = Scores(p).Values.Max();
        return top >= 7 ? 3 : top >= 5 ? 2 : 1;
    }
}
