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
/// are learned one after another). Priority = training weight × gain / learning time, where the training weight
/// (<see cref="EngineData.TrainingWeight"/>) blends the guide's strength weight with how often the match engine checks
/// the skill on that position. Skills of the played philosophy get <see cref="PhilosophyBonus"/> (they raise its stars
/// on the tactics screen), but only when they are already useful on the position.
/// </summary>
public static class TrainingAdvisor
{
    /// <summary>
    /// Added to the training weight of a philosophy skill. Small on purpose: one level raises the stars by only ¼
    /// (<see cref="GuideData.PointsPerPhilosophyStar"/>) and the game does not say how much the stars count – a
    /// tie-breaker between skills of about equal worth, not a reason to train a skill the position does not need.
    /// </summary>
    public const double PhilosophyBonus = 0.15;

    /// <summary>Minimum training weight on the position for the philosophy bonus.</summary>
    public const double PhilosophyBonusFrom = 0.3;

    /// <summary>Training weight of <paramref name="s"/> on <paramref name="pos"/> including the philosophy bonus.</summary>
    public static double Weight(Position pos, Skill s, int? philosophy)
    {
        var w = EngineData.TrainingWeight(pos, s);
        return w + (FitsPhilosophy(pos, s, philosophy) ? PhilosophyBonus : 0);
    }

    /// <summary>True when <paramref name="s"/> supports <paramref name="philosophy"/> and is useful enough on the position.</summary>
    public static bool FitsPhilosophy(Position pos, Skill s, int? philosophy) =>
        philosophy is { } i && i >= 0 && i < GuideData.PhilosophySkills.Count && GuideData.PhilosophySkills[i].Contains(s)
        && EngineData.TrainingWeight(pos, s) >= PhilosophyBonusFrom;

    /// <param name="philosophy">The philosophy the team plays (<c>ID_SPIELPHILOSOPHIE_n</c>); its skills get a small bonus.</param>
    public static PlayerTrainingPlan ForPlayer(Player p, Position? position = null, DateOnly? today = null, int? philosophy = null)
    {
        var pos = position ?? p.MainPosition;
        var age = p.Age(today ?? DateOnly.FromDateTime(DateTime.Today)) ?? 25;
        var candidates = new List<TrainingGoal>();

        // development matrix: a weakness can always be trained; a new strength (or the next +) only when its node has an
        // edge to a learned one – the game offers exactly the "choosable" nodes
        var choosable = p.HasSkillMatrix ? p.ChoosableSkills.ToHashSet() : null;
        foreach (var (skill, _) in EngineData.TrainingSkills(pos))
        {
            var weight = Weight(pos, skill, philosophy);
            var cur = p.SkillValue(skill);
            if (cur >= 2) continue;
            if (choosable is not null && cur >= 0 && !choosable.Contains(skill)) continue;
            var target = cur + 1;
            var learn = GuideData.LearnTime(skill);
            var ageFactor = GuideData.AgeDependent(skill) && age > 28 ? 0.6 : 1.0;
            var weaknessBonus = cur < 0 ? 1.5 : 1.0; // a weakness hurts and blocks further learning
            var gain = weight * weaknessBonus * ageFactor / learn;
            var reason = cur < 0
                ? Loc.F("Train_Weakness", Names.SkillLevel(cur), GuideData.Weight(pos, skill), pos.Text(), EngineData.Relevance(pos, skill))
                : Loc.F("Train_Normal", GuideData.Weight(pos, skill), pos.Text(), Loc.T($"Learn_{learn}"), EngineData.Relevance(pos, skill));
            if (FitsPhilosophy(pos, skill, philosophy))
                reason += Loc.F("Train_Philosophy", GameTerms.Philosophy(philosophy!.Value));
            candidates.Add(new TrainingGoal(skill, cur, target, gain, learn, reason));
        }

        var goals = candidates.OrderByDescending(g => g.Gain).Take(5).ToList();
        var hints = new List<string>();
        if (choosable is not null)
        {
            // useful skills the matrix offers only later (they need another strength next to them first)
            var locked = p.SkillOptions.Where(o => o.State is SkillOptionState.Locked or SkillOptionState.LockedTwice
                                                   && p.SkillValue(o.Skill) >= 0 && EngineData.TrainingWeight(pos, o.Skill) >= 0.5)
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
        var weight = EngineData.TrainingWeight(plan.ForPosition, current.Skill);
        if (GuideData.SetPieceSkills.Contains(current.Skill))
            return new GoalCheck(GoalVerdict.Acceptable, best.Skill, Loc.F("GoalCheck_SetPiece", best.Skill.Text()));
        if (weight >= 0.6)
            return new GoalCheck(GoalVerdict.Acceptable, best.Skill,
                Loc.F("GoalCheck_Slow", plan.ForPosition.Text(), weight, best.Skill.Text()));
        return new GoalCheck(GoalVerdict.Switch, best.Skill, Loc.F("GoalCheck_Switch", plan.ForPosition.Text(), weight, best.Skill.Text()));
    }

    /// <summary>
    /// Team-wide focus: skills where the starting eleven is weakest, weighted by position (strength + engine checks),
    /// with the bonus for skills of <paramref name="philosophy"/>.
    /// </summary>
    public static IReadOnlyList<TeamTrainingFocus> TeamFocus(LineupProposal lineup, int take = 5, int? philosophy = null)
    {
        var need = new Dictionary<Skill, double>();
        foreach (var a in lineup.StartingEleven)
            foreach (var (skill, _) in EngineData.TrainingSkills(a.Slot.Position))
                need[skill] = need.GetValueOrDefault(skill)
                              + Weight(a.Slot.Position, skill, philosophy) * (2 - a.Player.SkillValue(skill)) / GuideData.LearnTime(skill);

        return need.OrderByDescending(kv => kv.Value).Take(take)
            .Select(kv => new TeamTrainingFocus(kv.Key, kv.Value, Loc.F("Focus_Reason", FocusPositions(lineup, kv.Key).Positions())
                + (philosophy is { } i && i >= 0 && i < GuideData.PhilosophySkills.Count && GuideData.PhilosophySkills[i].Contains(kv.Key)
                    ? Loc.F("Train_Philosophy", GameTerms.Philosophy(i)) : "")))
            .ToList();
    }

    /// <summary>Positions of the eleven where the skill counts most (at least the best one).</summary>
    private static IEnumerable<Position> FocusPositions(LineupProposal lineup, Skill skill)
    {
        var byWeight = lineup.StartingEleven.Select(a => (a.Slot.Position, W: EngineData.TrainingWeight(a.Slot.Position, skill)))
            .Where(x => x.W > 0).OrderByDescending(x => x.W).ToList();
        if (byWeight.Count == 0) return [];
        var threshold = Math.Min(0.6, byWeight[0].W);
        return byWeight.Where(x => x.W >= threshold).Select(x => x.Position).Distinct();
    }
}
