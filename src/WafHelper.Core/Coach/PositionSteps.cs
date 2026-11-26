using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// How far a position is from a player's main position, in "steps". The game deducts 10 % of the level per step
/// (see <see cref="PlayerEvaluator"/>). Read from the game's own per-position strength table of 41 players
/// (live memory, 26.11.2026, research/SAVEFORMAT.md "Strength cache"): every off-position value is
/// level + skill bonus − steps × 0.1 × level, with whole (once 1.5) steps.
/// <list type="bullet">
/// <item>A secondary position is always 1 step.</item>
/// <item>The matrix is for right-footed players. Left-footed players use the mirrored matrix
/// (LAV↔RAV, LM↔RM, LA↔RA – Kast LM left-footed mirrors Wiedenmann RM right-footed exactly);
/// two-footed players take the cheaper of both (Ochs, Steinbauer).</item>
/// <item>Not covered: two of five centre-backs (Keitel, Janzen) need one step less on all wide positions,
/// for no visible reason – live mode reads the game's table directly.</item>
/// </list>
/// </summary>
public static class PositionSteps
{
    private static readonly Position[] Columns =
    [
        Position.LAV, Position.RAV, Position.IV, Position.LI, Position.DM, Position.LM, Position.RM,
        Position.ZM, Position.OM, Position.LA, Position.RA, Position.HS, Position.ST,
    ];

    // Right-footed players. Rows: main position, columns: target.
    // LM row from a two-footed player (no right-footed left midfielder in the data), LI row estimated from IV/DM.
    //                                         LAV  RAV  IV   LI   DM   LM   RM   ZM   OM   LA   RA   HS   ST
    private static readonly (Position Main, double[] Steps)[] Right =
    [
        (Position.LAV, [0,   2,   3,   3,   4,   1.5, 4,   5,   6,   3,   5,   7,   7  ]),
        (Position.RAV, [3,   0,   3,   3,   4,   5,   1.5, 5,   6,   6,   2,   7,   7  ]),
        (Position.IV,  [3,   2,   0,   1,   2,   5,   4,   4,   7,   8,   7,   7,   6  ]),
        (Position.LI,  [3,   2,   1,   0,   1,   5,   4,   3,   6,   8,   7,   7,   7  ]),
        (Position.DM,  [4,   3,   2,   1,   0,   2,   2,   2,   4,   7,   6,   6,   6  ]),
        (Position.LM,  [1.5, 4,   5,   4,   2,   0,   2,   2,   3,   2,   4,   3,   5  ]),
        (Position.RM,  [5,   1.5, 5,   4,   2,   3,   0,   2,   3,   5,   2,   3,   5  ]),
        (Position.ZM,  [5,   4,   4,   2,   2,   2,   2,   0,   1,   3,   2,   2,   3  ]),
        (Position.OM,  [6,   5,   7,   4,   4,   3,   2,   1,   0,   2,   2,   1,   2  ]),
        (Position.LA,  [3,   5,   7,   7,   6,   2,   4,   3,   2,   0,   2,   1,   2  ]),
        (Position.RA,  [6,   2,   8,   7,   7,   5,   2,   3,   2,   3,   0,   1,   2  ]),
        (Position.HS,  [7,   6,   7,   6,   6,   3,   2,   2,   1,   1,   1,   0,   1  ]),
        (Position.ST,  [7,   6,   6,   6,   6,   5,   4,   3,   2,   2,   2,   1,   0  ]),
    ];

    private static readonly Dictionary<(Position, Position), double> RightSteps = Build();

    private static Dictionary<(Position, Position), double> Build()
    {
        var d = new Dictionary<(Position, Position), double>();
        foreach (var (main, steps) in Right)
            for (var i = 0; i < Columns.Length; i++) d[(main, Columns[i])] = steps[i];
        return d;
    }

    public static Position Mirror(Position p) => p switch
    {
        Position.LAV => Position.RAV, Position.RAV => Position.LAV,
        Position.LM => Position.RM, Position.RM => Position.LM,
        Position.LA => Position.RA, Position.RA => Position.LA,
        _ => p,
    };

    /// <summary>Foot field 0..4: 0/1 left, 2 both, 3/4 right (3 and 4 behave the same for positions).</summary>
    public static bool IsLeftFooted(int foot) => foot <= 1;
    public static bool IsTwoFooted(int foot) => foot == 2;

    /// <summary>True for a wide position on the side of the strong foot (both sides for two-footed players).</summary>
    public static bool IsStrongFlank(int foot, Position pos)
    {
        var right = pos is Position.RAV or Position.RM or Position.RA;
        var left = pos is Position.LAV or Position.LM or Position.LA;
        return IsTwoFooted(foot) ? right || left : IsLeftFooted(foot) ? left : right;
    }

    /// <summary>Steps from the player's positions to <paramref name="target"/> (field positions only).</summary>
    public static double Steps(Player p, Position target)
    {
        if (target == p.MainPosition) return 0;
        if (p.SecondaryPositions.Contains(target)) return 1;
        var right = RightSteps[(p.MainPosition, target)];
        var mirrored = RightSteps[(Mirror(p.MainPosition), Mirror(target))];
        return IsTwoFooted(p.Foot) ? Math.Min(right, mirrored) : IsLeftFooted(p.Foot) ? mirrored : right;
    }
}
