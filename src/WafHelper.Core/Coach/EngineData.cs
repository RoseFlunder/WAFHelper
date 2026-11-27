using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// Pitch zones of the match engine's attack scenes. The scenes are authored in one generic 4-3-3 per team (numpad
/// grid: 1/2/3 backs, 5 central midfield, 7/8/9 attack); the three central midfielders are told apart by depth.
/// </summary>
public enum EngineZone
{
    BackLeft, BackCentre, BackRight, MidDeep, MidCentre, MidHigh, AttackLeft, AttackCentre, AttackRight, Keeper,
}

/// <summary>Skill checks of one zone, for the attacking or the defending team: summed check weight and shares.</summary>
public sealed record ZoneChecks(bool Attacking, EngineZone Zone, int Weight, (Skill Skill, double Share)[] Shares);

/// <summary>
/// What the match engine actually checks, per pitch zone: the game's scene library
/// (<c>datafiles.wsz → gamedata/scenedata.bin</c>, 5 497 attack scenes) lists every outfield player's zone and the
/// skill checks of each participant. Generated with <c>python -I research/waf_scenes.py --csharp</c> (shares ≥ 1 %).
/// Unlike <see cref="GuideData"/> (how a skill counts towards the displayed strength), this says which skills decide
/// the scenes. Set-piece skills only matter for the taker (zone 0 in the scenes) and are left out.
/// </summary>
public static class EngineData
{
    public static readonly IReadOnlyList<ZoneChecks> Zones =
    [
        new(true, EngineZone.BackLeft, 1749, [(Skill.Flanken, 0.244), (Skill.LangePaesse, 0.154), (Skill.Uebersicht, 0.146), (Skill.Schnelligkeit, 0.126), (Skill.Aufbauspiel, 0.094), (Skill.KurzePaesse, 0.074), (Skill.Ballgewinne, 0.033), (Skill.Dribbling, 0.029), (Skill.Antritt, 0.025), (Skill.Schusskraft, 0.021), (Skill.Schusstechnik, 0.019), (Skill.Kreativitaet, 0.012), (Skill.AlleinGegenTorwart, 0.011)]),
        new(true, EngineZone.BackCentre, 1711, [(Skill.Aufbauspiel, 0.316), (Skill.Kopfball, 0.267), (Skill.LangePaesse, 0.155), (Skill.Uebersicht, 0.078), (Skill.KurzePaesse, 0.037), (Skill.Ballgewinne, 0.032), (Skill.Antritt, 0.026), (Skill.Ballbehauptung, 0.026), (Skill.Stellungsspiel, 0.014), (Skill.Zweikampf, 0.011)]),
        new(true, EngineZone.BackRight, 633, [(Skill.Uebersicht, 0.232), (Skill.Flanken, 0.201), (Skill.LangePaesse, 0.199), (Skill.Aufbauspiel, 0.071), (Skill.Schnelligkeit, 0.062), (Skill.Schusskraft, 0.055), (Skill.KurzePaesse, 0.041), (Skill.Schusstechnik, 0.030), (Skill.Ballgewinne, 0.028), (Skill.Kopfball, 0.021), (Skill.Stellungsspiel, 0.019), (Skill.Torriecher, 0.014), (Skill.Dribbling, 0.013)]),
        new(true, EngineZone.MidDeep, 1761, [(Skill.Uebersicht, 0.220), (Skill.LangePaesse, 0.213), (Skill.KurzePaesse, 0.128), (Skill.Schusskraft, 0.090), (Skill.Schnelligkeit, 0.077), (Skill.Schusstechnik, 0.064), (Skill.Flanken, 0.040), (Skill.Torriecher, 0.039), (Skill.Dribbling, 0.032), (Skill.Technik, 0.018), (Skill.Ballbehauptung, 0.017), (Skill.Antritt, 0.012), (Skill.Stellungsspiel, 0.010), (Skill.Zweikampf, 0.010), (Skill.Ballgewinne, 0.010)]),
        new(true, EngineZone.MidHigh, 4384, [(Skill.Uebersicht, 0.170), (Skill.KurzePaesse, 0.153), (Skill.LangePaesse, 0.087), (Skill.Kopfball, 0.064), (Skill.Schusstechnik, 0.061), (Skill.Schusskraft, 0.059), (Skill.Torriecher, 0.057), (Skill.Schnelligkeit, 0.056), (Skill.Dribbling, 0.052), (Skill.AlleinGegenTorwart, 0.044), (Skill.Kreativitaet, 0.044), (Skill.Technik, 0.038), (Skill.Stellungsspiel, 0.036), (Skill.Antritt, 0.029), (Skill.Ballgewinne, 0.023), (Skill.Flanken, 0.014)]),
        new(true, EngineZone.MidCentre, 2586, [(Skill.Uebersicht, 0.231), (Skill.KurzePaesse, 0.190), (Skill.LangePaesse, 0.186), (Skill.Schusskraft, 0.069), (Skill.Schusstechnik, 0.056), (Skill.Dribbling, 0.039), (Skill.Ballgewinne, 0.034), (Skill.Kreativitaet, 0.032), (Skill.Torriecher, 0.031), (Skill.Kopfball, 0.029), (Skill.Volleys, 0.026), (Skill.Schnelligkeit, 0.023), (Skill.Stellungsspiel, 0.018), (Skill.Technik, 0.018)]),
        new(true, EngineZone.AttackLeft, 5727, [(Skill.Schnelligkeit, 0.161), (Skill.Flanken, 0.155), (Skill.Uebersicht, 0.154), (Skill.Dribbling, 0.077), (Skill.KurzePaesse, 0.069), (Skill.LangePaesse, 0.063), (Skill.Torriecher, 0.044), (Skill.Technik, 0.039), (Skill.AlleinGegenTorwart, 0.038), (Skill.Antritt, 0.036), (Skill.Schusskraft, 0.032), (Skill.Stellungsspiel, 0.026), (Skill.Schusstechnik, 0.026), (Skill.Kopfball, 0.022), (Skill.Kreativitaet, 0.021), (Skill.Ballgewinne, 0.011), (Skill.Ballbehauptung, 0.010)]),
        new(true, EngineZone.AttackCentre, 7040, [(Skill.Kopfball, 0.162), (Skill.Schnelligkeit, 0.117), (Skill.Uebersicht, 0.099), (Skill.KurzePaesse, 0.092), (Skill.AlleinGegenTorwart, 0.079), (Skill.Torriecher, 0.069), (Skill.Schusskraft, 0.064), (Skill.Schusstechnik, 0.064), (Skill.Stellungsspiel, 0.056), (Skill.Antritt, 0.033), (Skill.Technik, 0.033), (Skill.Dribbling, 0.032), (Skill.Kreativitaet, 0.029), (Skill.Ballbehauptung, 0.027), (Skill.Volleys, 0.026)]),
        new(true, EngineZone.AttackRight, 4281, [(Skill.Schnelligkeit, 0.180), (Skill.Uebersicht, 0.131), (Skill.KurzePaesse, 0.080), (Skill.Flanken, 0.067), (Skill.AlleinGegenTorwart, 0.067), (Skill.Dribbling, 0.061), (Skill.Kopfball, 0.060), (Skill.Schusstechnik, 0.055), (Skill.Torriecher, 0.054), (Skill.Schusskraft, 0.052), (Skill.Volleys, 0.052), (Skill.Technik, 0.038), (Skill.Antritt, 0.032), (Skill.LangePaesse, 0.025), (Skill.Stellungsspiel, 0.015), (Skill.Ballgewinne, 0.014)]),
        new(false, EngineZone.BackLeft, 330, [(Skill.Schnelligkeit, 0.270), (Skill.Manndeckung, 0.239), (Skill.Zweikampf, 0.194), (Skill.Kopfball, 0.179), (Skill.Stellungsspiel, 0.085), (Skill.Antritt, 0.015)]),
        new(false, EngineZone.BackCentre, 1593, [(Skill.Manndeckung, 0.195), (Skill.Kopfball, 0.173), (Skill.Zweikampf, 0.169), (Skill.Schnelligkeit, 0.132), (Skill.Stellungsspiel, 0.130), (Skill.Aufbauspiel, 0.072), (Skill.LangePaesse, 0.045), (Skill.KurzePaesse, 0.021), (Skill.Technik, 0.019), (Skill.Ballbehauptung, 0.019)]),
        new(false, EngineZone.BackRight, 411, [(Skill.Aufbauspiel, 0.229), (Skill.Zweikampf, 0.221), (Skill.Schnelligkeit, 0.180), (Skill.Manndeckung, 0.146), (Skill.Stellungsspiel, 0.088), (Skill.Kopfball, 0.049), (Skill.Antritt, 0.029), (Skill.Uebersicht, 0.019), (Skill.KurzePaesse, 0.019), (Skill.Ballbehauptung, 0.015)]),
        new(false, EngineZone.MidDeep, 189, [(Skill.Schnelligkeit, 0.296), (Skill.Manndeckung, 0.206), (Skill.Stellungsspiel, 0.132), (Skill.LangePaesse, 0.095), (Skill.Kopfball, 0.063), (Skill.Uebersicht, 0.053), (Skill.Zweikampf, 0.048), (Skill.Antritt, 0.032), (Skill.Ballbehauptung, 0.032), (Skill.Ballgewinne, 0.026), (Skill.Paraden, 0.016)]),
        new(false, EngineZone.MidHigh, 46, [(Skill.Zweikampf, 0.326), (Skill.Manndeckung, 0.283), (Skill.Schnelligkeit, 0.130), (Skill.Kopfball, 0.065), (Skill.Uebersicht, 0.065), (Skill.Ballbehauptung, 0.065), (Skill.Stellungsspiel, 0.065)]),
        new(false, EngineZone.MidCentre, 60, [(Skill.Kopfball, 0.217), (Skill.Manndeckung, 0.200), (Skill.Uebersicht, 0.167), (Skill.Zweikampf, 0.117), (Skill.Ballbehauptung, 0.067), (Skill.KurzePaesse, 0.067), (Skill.Schnelligkeit, 0.050), (Skill.Ballgewinne, 0.050), (Skill.Stellungsspiel, 0.033), (Skill.Aufbauspiel, 0.033)]),
        new(false, EngineZone.AttackLeft, 22, [(Skill.Kopfball, 0.409), (Skill.Stellungsspiel, 0.318), (Skill.Manndeckung, 0.182), (Skill.Antritt, 0.091)]),
        new(false, EngineZone.AttackCentre, 36, [(Skill.Stellungsspiel, 0.583), (Skill.KurzePaesse, 0.333), (Skill.Kopfball, 0.083)]),
        new(false, EngineZone.AttackRight, 49, [(Skill.KurzePaesse, 0.286), (Skill.Uebersicht, 0.245), (Skill.LangePaesse, 0.122), (Skill.Stellungsspiel, 0.122), (Skill.Kopfball, 0.102), (Skill.Ballgewinne, 0.061), (Skill.Manndeckung, 0.061)]),
        new(false, EngineZone.Keeper, 6112, [(Skill.Paraden, 0.328), (Skill.Reflexe, 0.319), (Skill.Fangsicherheit, 0.237), (Skill.Herauslaufen, 0.091), (Skill.Fausten, 0.011)]),
    ];

    /// <summary>
    /// Scene zones a position plays in. Left and right are pooled: the scenes use the left side about twice as often
    /// (authoring, not a game rule) and the defending samples per side are small.
    /// </summary>
    public static IReadOnlyList<EngineZone> ZonesOf(Position p) => p switch
    {
        Position.TW => [EngineZone.Keeper],
        Position.LAV or Position.RAV => [EngineZone.BackLeft, EngineZone.BackRight],
        Position.IV or Position.LI => [EngineZone.BackCentre],
        Position.DM => [EngineZone.MidDeep],
        Position.ZM => [EngineZone.MidCentre],
        Position.OM => [EngineZone.MidHigh],
        Position.LM or Position.RM or Position.LA or Position.RA => [EngineZone.AttackLeft, EngineZone.AttackRight],
        Position.ST => [EngineZone.AttackCentre],
        Position.HS => [EngineZone.AttackCentre, EngineZone.MidHigh],
        _ => [],
    };

    /// <summary>Below this summed weight a position's own defending checks are too few; its back zone stands in.</summary>
    public const int MinDefendingWeight = 150;

    private static IReadOnlyList<EngineZone> DefendingZonesOf(Position p)
    {
        var own = ZonesOf(p);
        if (Zones.Where(z => !z.Attacking && own.Contains(z.Zone)).Sum(z => z.Weight) >= MinDefendingWeight) return own;
        // forwards and wide midfielders hardly defend in the scenes: judge them like the back on their side
        return p is Position.LM or Position.RM or Position.LA or Position.RA
            ? [EngineZone.BackLeft, EngineZone.BackRight]
            : [EngineZone.MidDeep];
    }

    /// <summary>Summed check weight per skill on a position: all checks, or only attacking / only defending ones.</summary>
    private static Dictionary<Skill, double> Mix(Position p, bool? attacking)
    {
        var zones = attacking == false ? DefendingZonesOf(p) : ZonesOf(p);
        var mix = new Dictionary<Skill, double>();
        foreach (var z in Zones.Where(z => zones.Contains(z.Zone) && (attacking is null || z.Attacking == attacking)))
            foreach (var (skill, share) in z.Shares)
                if (!GuideData.SetPieceSkills.Contains(skill))
                    mix[skill] = mix.GetValueOrDefault(skill) + z.Weight * share;
        return mix;
    }

    private static readonly Dictionary<(Position, bool?), Dictionary<Skill, double>> Mixes =
        (from p in Enum.GetValues<Position>() from a in new bool?[] { null, true, false } select (p, a))
        .ToDictionary(x => x, x => Mix(x.p, x.a));

    private static readonly Dictionary<(Position, Skill), double> RelevanceTable = BuildRelevance();

    private static Dictionary<(Position, Skill), double> BuildRelevance()
    {
        var d = new Dictionary<(Position, Skill), double>();
        foreach (var pos in Enum.GetValues<Position>())
        {
            var mix = Mixes[(pos, null)];
            if (mix.Count == 0) continue;
            var max = mix.Values.Max();
            foreach (var (skill, v) in mix) d[(pos, skill)] = v / max;
        }
        return d;
    }

    /// <summary>How much the engine checks <paramref name="s"/> on <paramref name="p"/>: 1 = the most-checked skill there, 0 = never.</summary>
    public static double Relevance(Position p, Skill s) => RelevanceTable.TryGetValue((p, s), out var r) ? r : 0;

    public static IEnumerable<(Skill Skill, double Relevance)> RelevantSkills(Position p) =>
        RelevanceTable.Where(kv => kv.Key.Item1 == p).Select(kv => (kv.Key.Item2, kv.Value)).OrderByDescending(x => x.Value);

    /// <summary>
    /// Training value of a skill on a position: half how it counts towards strength (guide), half how often the
    /// engine checks it. Strength drives the match-day value, the checks decide the scenes – both matter.
    /// </summary>
    public static double TrainingWeight(Position p, Skill s) => (GuideData.Weight(p, s) + Relevance(p, s)) / 2;

    /// <summary>Skills worth training on a position (guide or engine), by <see cref="TrainingWeight"/>.</summary>
    public static IEnumerable<(Skill Skill, double Weight)> TrainingSkills(Position p) =>
        GuideData.RelevantSkills(p).Select(x => x.Skill).Union(RelevantSkills(p).Select(x => x.Skill))
            .Select(s => (s, TrainingWeight(p, s))).Where(x => x.Item2 >= 0.1).OrderByDescending(x => x.Item2);

    /// <summary>
    /// Weighted average skill value (−2…+2) of <paramref name="p"/> in the checks of <paramref name="position"/> when
    /// its team attacks (<paramref name="attacking"/>) or defends.
    /// </summary>
    public static double Score(Player p, Position position, bool attacking)
    {
        var mix = Mixes[(position, attacking)];
        var total = mix.Values.Sum();
        return total == 0 ? 0 : mix.Sum(kv => kv.Value * p.SkillValue(kv.Key)) / total;
    }
}
