using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>A slot on the pitch. X: 0 = left touchline … 1 = right; Y: 0 = opponent's goal … 1 = own goal.</summary>
public sealed record FormationSlot(Position Position, double X, double Y);

public sealed record Formation(string Name, IReadOnlyList<FormationSlot> Slots)
{
    public override string ToString() => Name;

    private static FormationSlot S(Position p, double x, double y) => new(p, x, y);

    private static readonly FormationSlot Tw = S(Position.TW, 0.5, 0.93);

    public static readonly IReadOnlyList<Formation> All =
    [
        new("4-4-2", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.LM, .12, .46), S(Position.ZM, .37, .5), S(Position.ZM, .63, .5), S(Position.RM, .88, .46),
            S(Position.ST, .37, .18), S(Position.ST, .63, .18)]),
        new("4-4-2 Raute", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.DM, .5, .58), S(Position.LM, .2, .46), S(Position.RM, .8, .46), S(Position.OM, .5, .34),
            S(Position.ST, .37, .16), S(Position.ST, .63, .16)]),
        new("4-2-3-1", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.DM, .37, .56), S(Position.DM, .63, .56), S(Position.LM, .15, .36), S(Position.OM, .5, .36), S(Position.RM, .85, .36),
            S(Position.ST, .5, .14)]),
        new("4-3-3", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.DM, .5, .57), S(Position.ZM, .3, .46), S(Position.ZM, .7, .46),
            S(Position.LA, .15, .2), S(Position.ST, .5, .14), S(Position.RA, .85, .2)]),
        new("4-1-4-1", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.DM, .5, .6), S(Position.LM, .12, .42), S(Position.ZM, .37, .45), S(Position.ZM, .63, .45), S(Position.RM, .88, .42),
            S(Position.ST, .5, .14)]),
        new("4-3-1-2", [Tw, S(Position.LAV, .12, .72), S(Position.IV, .37, .77), S(Position.IV, .63, .77), S(Position.RAV, .88, .72),
            S(Position.ZM, .25, .5), S(Position.DM, .5, .56), S(Position.ZM, .75, .5), S(Position.OM, .5, .34),
            S(Position.ST, .37, .16), S(Position.HS, .63, .2)]),
        new("3-5-2", [Tw, S(Position.IV, .25, .76), S(Position.LI, .5, .79), S(Position.IV, .75, .76),
            S(Position.LM, .1, .45), S(Position.DM, .37, .56), S(Position.DM, .63, .56), S(Position.RM, .9, .45), S(Position.OM, .5, .34),
            S(Position.ST, .37, .16), S(Position.ST, .63, .16)]),
        new("5-3-2", [Tw, S(Position.LAV, .1, .66), S(Position.IV, .3, .76), S(Position.LI, .5, .79), S(Position.IV, .7, .76), S(Position.RAV, .9, .66),
            S(Position.ZM, .25, .46), S(Position.DM, .5, .54), S(Position.ZM, .75, .46),
            S(Position.ST, .37, .16), S(Position.ST, .63, .16)]),
    ];
}
