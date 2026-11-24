using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public sealed record TrainingGoal(Skill Skill, int Current, int Target, double Gain, int LearnTime, string Reason);

public sealed record PlayerTrainingPlan(Player Player, Position ForPosition, IReadOnlyList<TrainingGoal> Goals, IReadOnlyList<string> Hints);

public sealed record TeamTrainingFocus(Skill Skill, double Need, string Reason);

/// <summary>
/// Suggests training goals (guide: up to five goals per player, weaknesses must be removed first, all levels
/// are learned one after another). Priority = position weight × gain / learning time.
/// </summary>
public static class TrainingAdvisor
{
    public static PlayerTrainingPlan ForPlayer(Player p, Position? position = null, DateOnly? today = null)
    {
        var pos = position ?? p.MainPosition;
        var age = p.Age(today ?? DateOnly.FromDateTime(DateTime.Today)) ?? 25;
        var candidates = new List<TrainingGoal>();

        foreach (var (skill, weight) in GuideData.RelevantSkills(pos))
        {
            var cur = p.SkillValue(skill);
            if (cur >= 2) continue;
            var target = cur + 1;
            var learn = GuideData.LearnTime(skill);
            var ageFactor = GuideData.AgeDependent(skill) && age > 28 ? 0.6 : 1.0;
            var weaknessBonus = cur < 0 ? 1.5 : 1.0; // a weakness hurts and blocks further learning
            var gain = weight * weaknessBonus * ageFactor / learn;
            var reason = cur < 0
                ? Loc.F("Train_Weakness", Names.SkillLevel(cur), weight, pos.Text())
                : Loc.F("Train_Normal", weight, pos.Text(), Loc.T($"Learn_{learn}"));
            candidates.Add(new TrainingGoal(skill, cur, target, gain, learn, reason));
        }

        var goals = candidates.OrderByDescending(g => g.Gain).Take(5).ToList();
        var hints = new List<string>();
        var critical = pos == Position.TW ? 35 : 31;
        if (age >= critical)
            hints.Add(Loc.F("Hint_Age", critical, string.Join(", ", GuideData.DecayingWithAge.Select(s => s.Text()))));
        else if (age < 25)
            hints.Add(Loc.F("Hint_Young", (25 - age) * 3));
        if (p.MaxLevel > p.Level)
            hints.Add(Loc.F("Hint_MaxLevel", p.MaxLevel, p.Level));
        if (p.Form <= 6)
            hints.Add(Loc.T("Hint_FormCrisis"));
        if (p.Condition < 90)
            hints.Add(Loc.F("Hint_Condition", p.Condition));
        return new PlayerTrainingPlan(p, pos, goals, hints);
    }

    /// <summary>Team-wide focus: skills where the starting eleven is weakest, weighted by position.</summary>
    public static IReadOnlyList<TeamTrainingFocus> TeamFocus(LineupProposal lineup, int take = 5)
    {
        var need = new Dictionary<Skill, double>();
        foreach (var a in lineup.StartingEleven)
            foreach (var (skill, w) in GuideData.RelevantSkills(a.Slot.Position))
                need[skill] = need.GetValueOrDefault(skill) + w * (2 - a.Player.SkillValue(skill)) / GuideData.LearnTime(skill);

        return need.OrderByDescending(kv => kv.Value).Take(take)
            .Select(kv => new TeamTrainingFocus(kv.Key, kv.Value,
                Loc.F("Focus_Reason", lineup.StartingEleven.Where(a => GuideData.Weight(a.Slot.Position, kv.Key) >= 1).Select(a => a.Slot.Position).Distinct().Positions())))
            .ToList();
    }
}
