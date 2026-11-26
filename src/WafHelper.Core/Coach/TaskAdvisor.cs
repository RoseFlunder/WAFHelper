using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>The tasks of the game's "Aufgaben verteilen" screen (guide: set pieces, captain, defensive leader,
/// emergency goalkeeper).</summary>
public enum TeamTask
{
    Kapitaen, Abwehrchef, Elfmeter, FreistossLinks, FreistossRechts, EckenLinks, EckenRechts, Einwuerfe, NotfallTorwart,
}

/// <summary>Suggested player for a task, the runner-up and why.</summary>
public sealed record TaskAdvice(TeamTask Task, Player Player, Player? Alternative, string Reason)
{
    public string TaskText => Loc.T($"Task_{Task}");
}

/// <summary>
/// Suggests who takes which task among the starting eleven. The guide names the tasks but gives no rules, so the
/// ranking is a transparent heuristic: the matching set-piece skill counts most, then related skills (shooting
/// technique, crossing), and for free kicks and corners the foot that curls the ball towards goal (right foot from
/// the left, left foot from the right). Captain and defensive leader by player type, confidence and experience.
/// </summary>
public static class TaskAdvisor
{
    private const int Confidence = 4, Sociability = 2; // character trait indices (PlayerTypeEstimator)

    public static IReadOnlyList<TaskAdvice> Advise(LineupProposal proposal, DateOnly? today = null)
    {
        var eleven = proposal.StartingEleven;
        if (eleven.Count < 11) return [];
        var outfield = eleven.Where(a => a.Slot.Position != Position.TW).ToList();
        var result = new List<TaskAdvice>();

        void Add(TeamTask task, IEnumerable<SlotAssignment> candidates, Func<SlotAssignment, (double Score, List<string> Why)> rate)
        {
            var ranked = candidates.Select(a => (a, r: rate(a))).OrderByDescending(x => x.r.Score)
                .ThenByDescending(x => x.a.Player.Level).ToList();
            if (ranked.Count == 0) return;
            var why = ranked[0].r.Why.Count > 0 ? string.Join(", ", ranked[0].r.Why) : Loc.T("TaskR_NoSkill");
            result.Add(new TaskAdvice(task, ranked[0].a.Player, ranked.Count > 1 ? ranked[1].a.Player : null, why));
        }

        Add(TeamTask.Kapitaen, eleven, a => Captain(a, today));
        Add(TeamTask.Abwehrchef, outfield.Where(a => a.Slot.Position.LineOf() == Line.Abwehr || a.Slot.Position == Position.DM),
            a => DefensiveLeader(a));
        Add(TeamTask.Elfmeter, outfield, a => Skills(a.Player, (Skill.Elfmeter, 3), (Skill.Schusstechnik, 1), (Skill.Schusskraft, 0.5))
            .Plus(0.3 * (a.Player.Character[Confidence] - 2), a.Player.Character[Confidence] >= 3 ? Loc.T("TaskR_Confident") : null));
        Add(TeamTask.FreistossLinks, outfield, a => Skills(a.Player, (Skill.Freistoesse, 3), (Skill.Schusstechnik, 1), (Skill.Flanken, 0.5), (Skill.Schusskraft, 0.5))
            .Plus(CurlBonus(a.Player, fromLeft: true)));
        Add(TeamTask.FreistossRechts, outfield, a => Skills(a.Player, (Skill.Freistoesse, 3), (Skill.Schusstechnik, 1), (Skill.Flanken, 0.5), (Skill.Schusskraft, 0.5))
            .Plus(CurlBonus(a.Player, fromLeft: false)));
        Add(TeamTask.EckenLinks, outfield, a => Skills(a.Player, (Skill.Ecken, 3), (Skill.Flanken, 1), (Skill.Technik, 0.3))
            .Plus(CurlBonus(a.Player, fromLeft: true)));
        Add(TeamTask.EckenRechts, outfield, a => Skills(a.Player, (Skill.Ecken, 3), (Skill.Flanken, 1), (Skill.Technik, 0.3))
            .Plus(CurlBonus(a.Player, fromLeft: false)));
        Add(TeamTask.Einwuerfe, outfield, a => Skills(a.Player, (Skill.Einwuerfe, 3))
            .Plus(a.Slot.Position is Position.LAV or Position.RAV or Position.LM or Position.RM ? 0.5 : 0,
                a.Slot.Position is Position.LAV or Position.RAV or Position.LM or Position.RM ? Loc.T("TaskR_Wide") : null));
        Add(TeamTask.NotfallTorwart, outfield, a => (a.Player.HeightCm / 10.0, [Loc.F("TaskR_Height", a.Player.HeightCm)]));
        return result;
    }

    private static (double Score, List<string> Why) Skills(Player p, params (Skill Skill, double Weight)[] weights)
    {
        double score = 0;
        var why = new List<string>();
        foreach (var (skill, weight) in weights)
        {
            var v = p.SkillValue(skill);
            if (v == 0) continue;
            score += weight * v;
            why.Add($"{skill.Text()} {Names.SkillLevel(v)}");
        }
        return (score + 0.05 * p.Level, why);
    }

    private static (double, string?) CurlBonus(Player p, bool fromLeft)
    {
        var right = p.Foot >= 3;
        if (PositionSteps.IsTwoFooted(p.Foot)) return (0.5, Loc.T("TaskR_TwoFooted"));
        return fromLeft == right ? (0.5, Loc.T(right ? "TaskR_RightFoot" : "TaskR_LeftFoot")) : (0, null);
    }

    private static (double Score, List<string> Why) Plus(this (double Score, List<string> Why) x, (double Bonus, string? Why) b) =>
        x.Plus(b.Bonus, b.Why);

    private static (double Score, List<string> Why) Plus(this (double Score, List<string> Why) x, double bonus, string? why)
    {
        if (why is not null) x.Why.Add(why);
        return (x.Score + bonus, x.Why);
    }

    private static (double, List<string>) Captain(SlotAssignment a, DateOnly? today)
    {
        var p = a.Player;
        var why = new List<string>();
        double score = 0.1 * p.Level + 0.5 * p.Character[Confidence] + 0.3 * p.Character[Sociability] + 0.5 * p.Experience;
        if (a.Type == PlayerType.Anfuehrer) { score += 2; why.Add(PlayerType.Anfuehrer.Text()); }
        if (p.Character[Confidence] >= 3) why.Add(Loc.T("TaskR_Confident"));
        if (p.Experience >= 3) why.Add(Loc.T("TaskR_Experienced"));
        if (today is { } d && p.Age(d) is >= 26) { score += 0.5; why.Add(Loc.F("TaskR_Age", p.Age(d)!.Value)); }
        return (score, why);
    }

    private static (double, List<string>) DefensiveLeader(SlotAssignment a)
    {
        var (score, why) = Skills(a.Player, (Skill.Stellungsspiel, 1), (Skill.Uebersicht, 1), (Skill.Manndeckung, 0.5), (Skill.Kopfball, 0.5));
        score += 0.5 * a.Player.Experience + 0.3 * a.Player.Character[Confidence];
        if (a.Slot.Position is Position.IV or Position.LI) score += 0.5;
        if (a.Type == PlayerType.Anfuehrer) { score += 1; why.Add(PlayerType.Anfuehrer.Text()); }
        if (a.Player.Experience >= 3) why.Add(Loc.T("TaskR_Experienced"));
        return (score, why);
    }
}
