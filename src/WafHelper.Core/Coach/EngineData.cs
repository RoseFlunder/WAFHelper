using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>Participant groups of the match engine's attack scenes (see research/MATCH_ENGINE.md).</summary>
public enum EngineRole
{
    /// <summary>Role 1: the player who has the ball when the attack starts.</summary>
    Starter,
    /// <summary>Role 2: the second attacker involved.</summary>
    Support,
    /// <summary>Roles 3–10: the later attackers, who receive, cross and finish.</summary>
    Finish,
    /// <summary>Roles 11–20: defenders.</summary>
    Defend,
    /// <summary>Role 32: the defending goalkeeper.</summary>
    Keeper,
}

/// <summary>
/// What the match engine actually checks: the share of all skill-check weight per participant group in the game's
/// scene library (<c>datafiles.wsz → gamedata/scenedata.bin</c>, 1 815 attack scenes), generated with
/// <c>python -I research/waf_scenes.py --csharp</c> (shares ≥ 1 %).
/// Unlike <see cref="GuideData"/> (how a skill counts towards the displayed strength), this says which skills decide
/// duels in a match. Set-piece skills only matter for the taker and are left out of <see cref="Relevance"/>.
/// </summary>
public static class EngineData
{
    public static readonly IReadOnlyDictionary<EngineRole, (Skill Skill, double Share)[]> Shares =
        new Dictionary<EngineRole, (Skill Skill, double Share)[]>
        {
            [EngineRole.Starter] = [(Skill.Uebersicht, 0.150), (Skill.LangePaesse, 0.132), (Skill.KurzePaesse, 0.092), (Skill.Flanken, 0.085), (Skill.Aufbauspiel, 0.083), (Skill.Freistoesse, 0.075), (Skill.Schnelligkeit, 0.069), (Skill.Schusstechnik, 0.056), (Skill.Dribbling, 0.046), (Skill.Schusskraft, 0.042), (Skill.Ecken, 0.034), (Skill.Antritt, 0.021), (Skill.Torriecher, 0.021), (Skill.Kreativitaet, 0.021), (Skill.Einwuerfe, 0.018), (Skill.Technik, 0.018), (Skill.Stellungsspiel, 0.015)],
            [EngineRole.Support] = [(Skill.Uebersicht, 0.144), (Skill.KurzePaesse, 0.118), (Skill.LangePaesse, 0.102), (Skill.Schnelligkeit, 0.086), (Skill.Flanken, 0.084), (Skill.Kopfball, 0.066), (Skill.Dribbling, 0.057), (Skill.Technik, 0.043), (Skill.Schusstechnik, 0.041), (Skill.Schusskraft, 0.038), (Skill.Torriecher, 0.038), (Skill.Kreativitaet, 0.030), (Skill.Antritt, 0.029), (Skill.Aufbauspiel, 0.029), (Skill.AlleinGegenTorwart, 0.024), (Skill.Stellungsspiel, 0.019), (Skill.Ballgewinne, 0.018), (Skill.Ballbehauptung, 0.017)],
            [EngineRole.Finish] = [(Skill.Schnelligkeit, 0.133), (Skill.Uebersicht, 0.127), (Skill.Kopfball, 0.114), (Skill.KurzePaesse, 0.078), (Skill.AlleinGegenTorwart, 0.072), (Skill.Schusskraft, 0.065), (Skill.Schusstechnik, 0.061), (Skill.Torriecher, 0.060), (Skill.Flanken, 0.048), (Skill.Stellungsspiel, 0.044), (Skill.Volleys, 0.033), (Skill.Dribbling, 0.031), (Skill.LangePaesse, 0.029), (Skill.Antritt, 0.028), (Skill.Technik, 0.023), (Skill.Ballgewinne, 0.021), (Skill.Kreativitaet, 0.015), (Skill.Ballbehauptung, 0.012)],
            [EngineRole.Defend] = [(Skill.Manndeckung, 0.201), (Skill.Kopfball, 0.177), (Skill.Zweikampf, 0.159), (Skill.Schnelligkeit, 0.157), (Skill.Stellungsspiel, 0.126), (Skill.Schusskraft, 0.038), (Skill.Ballbehauptung, 0.028), (Skill.Antritt, 0.027), (Skill.Schusstechnik, 0.020), (Skill.KurzePaesse, 0.016), (Skill.Torriecher, 0.015), (Skill.Ballgewinne, 0.015)],
            [EngineRole.Keeper] = [(Skill.Paraden, 0.327), (Skill.Reflexe, 0.319), (Skill.Fangsicherheit, 0.237), (Skill.Herauslaufen, 0.091), (Skill.Fausten, 0.011)],
        };

    /// <summary>
    /// Which scene roles a position plays. Assumption: the scenes store roles, not positions (the slot → position
    /// part is not decoded yet), so this is how often a position typically starts, supports, finishes or defends.
    /// </summary>
    public static IReadOnlyList<(EngineRole Role, double Part)> RolesOf(Position p) => p switch
    {
        Position.TW => [(EngineRole.Keeper, 1)],
        Position.IV or Position.LI => [(EngineRole.Defend, 0.75), (EngineRole.Starter, 0.25)],
        Position.LAV or Position.RAV => [(EngineRole.Defend, 0.6), (EngineRole.Starter, 0.2), (EngineRole.Support, 0.2)],
        Position.DM => [(EngineRole.Defend, 0.4), (EngineRole.Starter, 0.4), (EngineRole.Support, 0.2)],
        Position.ZM => [(EngineRole.Starter, 0.35), (EngineRole.Support, 0.45), (EngineRole.Finish, 0.2)],
        Position.LM or Position.RM => [(EngineRole.Starter, 0.2), (EngineRole.Support, 0.5), (EngineRole.Finish, 0.3)],
        Position.OM => [(EngineRole.Support, 0.5), (EngineRole.Finish, 0.5)],
        Position.LA or Position.RA => [(EngineRole.Support, 0.4), (EngineRole.Finish, 0.6)],
        Position.HS => [(EngineRole.Support, 0.3), (EngineRole.Finish, 0.7)],
        Position.ST => [(EngineRole.Support, 0.15), (EngineRole.Finish, 0.85)],
        _ => [],
    };

    private static readonly Dictionary<(Position, Skill), double> RelevanceTable = BuildRelevance();

    private static Dictionary<(Position, Skill), double> BuildRelevance()
    {
        var d = new Dictionary<(Position, Skill), double>();
        foreach (var pos in Enum.GetValues<Position>())
        {
            var mix = new Dictionary<Skill, double>();
            foreach (var (role, part) in RolesOf(pos))
                foreach (var (skill, share) in Shares[role])
                    if (!GuideData.SetPieceSkills.Contains(skill))
                        mix[skill] = mix.GetValueOrDefault(skill) + part * share;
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

    /// <summary>Weighted average skill value (−2…+2) of <paramref name="p"/> in the checks of <paramref name="role"/>.</summary>
    public static double Score(Player p, EngineRole role)
    {
        var shares = Shares[role].Where(x => !GuideData.SetPieceSkills.Contains(x.Skill)).ToList();
        return shares.Sum(x => x.Share * p.SkillValue(x.Skill)) / shares.Sum(x => x.Share);
    }
}
