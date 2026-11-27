using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public sealed record TrainingGoal(Skill Skill, int Current, int Target, double Gain, int LearnTime, string Reason);

public sealed record PlayerTrainingPlan(Player Player, Position ForPosition, IReadOnlyList<TrainingGoal> Goals, IReadOnlyList<string> Hints);

public sealed record TeamTrainingFocus(Skill Skill, double Need, string Reason);

public enum GoalVerdict { Unknown, Matches, Acceptable, Switch }

/// <summary>The game's current training goal compared with the recommendation.</summary>
/// <param name="Suggested">The recommended skill when it differs from the current goal.</param>
public sealed record GoalCheck(GoalVerdict Verdict, Skill? Suggested, string Text);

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

        // development matrix: a weakness can always be trained; a new strength (or the next +) only when its node has an
        // edge to a learned one – the game offers exactly the "choosable" nodes
        var choosable = p.HasSkillMatrix ? p.ChoosableSkills.ToHashSet() : null;
        foreach (var (skill, weight) in GuideData.RelevantSkills(pos))
        {
            var cur = p.SkillValue(skill);
            if (cur >= 2) continue;
            if (choosable is not null && cur >= 0 && !choosable.Contains(skill)) continue;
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
        if (choosable is not null)
        {
            // useful skills the matrix offers only later (they need another strength next to them first)
            var locked = p.SkillOptions.Where(o => o.State is SkillOptionState.Locked or SkillOptionState.LockedTwice
                                                   && p.SkillValue(o.Skill) >= 0 && GuideData.Weight(pos, o.Skill) >= 0.5)
                .Select(o => o.Skill).Distinct().ToList();
            if (locked.Count > 0)
            {
                hints.Add(Loc.F("Hint_MatrixLocked", string.Join(", ", locked.Select(s => s.Text()))));
                // a weakness lying on an edge blocks that edge (Fritsche: Manndeckung only after Übersicht −)
                var weaknesses = p.Skills.Where(kv => kv.Value < 0).Select(kv => kv.Key.Text()).ToList();
                if (weaknesses.Count > 0) hints.Add(Loc.F("Hint_MatrixWeakness", string.Join(", ", weaknesses)));
            }
            if (goals.Count == 0) hints.Add(Loc.T("Hint_MatrixNothing"));
        }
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

    /// <summary>From this progress on, switching the goal is not advised: the game resets the progress to 0.</summary>
    public const int KeepFromProgress = 50;

    /// <summary>
    /// The game's current goal against the recommendation: fine when it is the top recommendation (or any of the
    /// five), otherwise suggest the best one — unless the goal is already far advanced (switching resets progress).
    /// </summary>
    public static GoalCheck Check(PlayerTrainingPlan plan, Save.CurrentTrainingGoal? current)
    {
        if (current is null) return new GoalCheck(GoalVerdict.Unknown, null, Loc.T("GoalCheck_Unknown"));
        var best = plan.Goals.FirstOrDefault();
        var rank = plan.Goals.Select((g, i) => (g, i)).FirstOrDefault(x => x.g.Skill == current.Skill).i + 1;
        var inPlan = plan.Goals.Any(g => g.Skill == current.Skill);
        if (best is null || (inPlan && rank == 1))
            return new GoalCheck(GoalVerdict.Matches, null, Loc.T("GoalCheck_Best"));
        if (current.Progress >= KeepFromProgress)
            return new GoalCheck(GoalVerdict.Matches, best.Skill, Loc.F("GoalCheck_Finish", current.Progress, best.Skill.Text()));
        if (inPlan)
            return new GoalCheck(GoalVerdict.Acceptable, best.Skill, Loc.F("GoalCheck_Rank", rank, best.Skill.Text()));
        // not in our top five: fine if it counts fully on the position (just slower to learn), else switch
        var weight = GuideData.Weight(plan.ForPosition, current.Skill);
        if (GuideData.SetPieceSkills.Contains(current.Skill))
            return new GoalCheck(GoalVerdict.Acceptable, best.Skill, Loc.F("GoalCheck_SetPiece", best.Skill.Text()));
        if (weight >= 0.75)
            return new GoalCheck(GoalVerdict.Acceptable, best.Skill,
                Loc.F("GoalCheck_Slow", plan.ForPosition.Text(), weight, best.Skill.Text()));
        return new GoalCheck(GoalVerdict.Switch, best.Skill, Loc.F("GoalCheck_Switch", plan.ForPosition.Text(), weight, best.Skill.Text()));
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
