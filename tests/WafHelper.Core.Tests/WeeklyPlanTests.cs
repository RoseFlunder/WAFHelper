using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Rules of the week plan on small hand-made squads (day types, intensity, groups, tactics).</summary>
public class WeeklyPlanTests(ITestOutputHelper output)
{
    /// <summary>A Sunday; the previous match was on Saturday.</summary>
    private static readonly DateOnly Sunday = new(2027, 11, 14);
    private uint _nextId = 1;

    private Player P(Position pos = Position.ZM, int fresh = 95, int condition = 95, DateOnly? injuredUntil = null) => new()
    {
        Id = _nextId++, FirstName = "T", LastName = $"{pos}{_nextId - 1}", MainPosition = pos, Level = 6, MaxLevel = 6,
        Condition = condition, Freshness = fresh, Form = 8, BirthDate = Sunday.AddYears(-25), InjuredUntil = injuredUntil,
    };

    private (List<Player> Squad, HashSet<uint> Starters) Squad(int fresh = 95, params Player[] reserves)
    {
        var starters = Enumerable.Range(0, 11).Select(i => P(i == 0 ? Position.TW : Position.ZM, fresh)).ToList();
        return ([.. starters, .. reserves], starters.Select(p => p.Id).ToHashSet());
    }

    private static TacticalProfile Tactics(int pressing = 95, int counterPressing = 95) =>
        new(5, [0, 0, 0, 80, 90, 100, 60, 0, 0], 95, pressing, counterPressing, 95, 95, 95, 95, 95, 95, 95, 95, 95, 95, 95, 95, 95, 95);

    private void Dump(WeekPlan plan)
    {
        foreach (var d in plan.Days)
            output.WriteLine($"{d.Date:ddd dd.MM.} {d.Kind,-12} {d.Intensity} {string.Join(", ", d.Units.Select(u => u.Unit + (u.Who == Participants.All ? "" : $"({u.Who})")))} – {d.Reason}");
        foreach (var g in plan.Groups) output.WriteLine($"{g.Kind}: {string.Join(", ", g.Players.Select(p => p.LastName))}");
        foreach (var h in plan.Hints) output.WriteLine("• " + h);
    }

    [Fact]
    public void Standard_week_follows_the_games_day_types()
    {
        var (squad, starters) = Squad();
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), Sunday.AddDays(6)], squad, starters, Tactics()));
        Dump(plan);
        Assert.Equal([DayKind.Regeneration, DayKind.Load, DayKind.Load, DayKind.Load, DayKind.Load, DayKind.Tapering, DayKind.Match],
            plan.Days.Take(7).Select(d => d.Kind));
        Assert.Equal(DayKind.Regeneration, plan.Days[7].Kind);   // Sunday after the match, end of the game week
        Assert.Equal(TrainingUnit.VideoNaechsterGegner, plan.Days[5].Units[0].Unit);
        Assert.Equal(2, plan.Days[5].Units.Count);                // tapering: video plus a light unit
        Assert.True(WeeklyPlanAdvisor.Load(plan.Days[5].Units[1].Unit) <= 3);
        Assert.Contains(plan.Days[0].Units, u => u.Unit == TrainingUnit.AktiveErholung && u.Who == Participants.FirstEleven);
        Assert.Contains(plan.Days[0].Units, u => u.Who == Participants.Reserves);   // reserves train after the match
        Assert.All(plan.Days.Where(d => d.Kind != DayKind.Match), d => Assert.Equal(WeeklyPlanAdvisor.SlotsPerDay, d.Units.Count));
        Assert.Equal(3, plan.Days[1].Intensity);         // fresh team, far from the match
        Assert.Equal(2, plan.Days[2].Intensity);         // never two hard days running
        Assert.True(plan.Days[4].Intensity <= 2);        // last strain day before the tapering
        Assert.Equal(1, plan.Days[5].Intensity);
    }

    [Fact]
    public void Day_before_a_home_match_uses_only_the_units_the_game_allows()
    {
        var match = Sunday.AddDays(6);
        foreach (var fresh in new[] { 95, 82 })
        {
            var (squad, starters) = Squad(fresh);
            var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), match], squad, starters, Tactics()));
            var before = plan.Days.Single(d => d.Date == match.AddDays(-1));
            Assert.Equal(TrainingUnit.VideoNaechsterGegner, before.Units[0].Unit);
            Assert.Contains(before.Units[1].Unit, WeeklyPlanAdvisor.PreMatchUnits);
            if (fresh < WeeklyPlanAdvisor.PreMatchSetPieceFreshness)
                Assert.Equal(TrainingUnit.AktiveErholung, before.Units[1].Unit);   // tired: recover instead of a set piece
        }
    }

    [Fact]
    public void Day_before_an_away_match_is_taken_by_the_travel()
    {
        var (squad, starters) = Squad();
        var match = Sunday.AddDays(6);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), match], squad, starters, Tactics(),
            AwayMatches: new HashSet<DateOnly> { match }));
        Dump(plan);
        var before = plan.Days.Single(d => d.Date == match.AddDays(-1));
        Assert.Equal([TrainingUnit.VideoNaechsterGegner, TrainingUnit.Anreise], before.Units.Select(u => u.Unit));
        Assert.Empty(plan.Days.Single(d => d.Date == match).Units);   // the match day itself has no training slot
    }

    [Fact]
    public void English_week_has_no_strain_between_the_matches()
    {
        var (squad, starters) = Squad();
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), Sunday.AddDays(2), Sunday.AddDays(5)], squad, starters));
        Dump(plan);
        Assert.Equal([DayKind.Regeneration, DayKind.Tapering, DayKind.Match, DayKind.Regeneration, DayKind.Tapering, DayKind.Match],
            plan.Days.Take(6).Select(d => d.Kind));
        Assert.Contains(plan.Hints, h => h.Contains("16.11.") && h.Contains("19.11."));
    }

    [Fact]
    public void Tired_players_recover_in_the_regeneration_group()
    {
        var (squad, starters) = Squad(fresh: 65);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(6)], squad, starters)); // yesterday unknown
        Dump(plan);
        Assert.DoesNotContain(plan.Days, d => d.Kind == DayKind.Free);
        Assert.All(plan.Days.Where(d => d.Kind == DayKind.Load), d => Assert.Equal(1, d.Intensity));
        Assert.Contains(plan.Groups, g => g.Kind == GroupKind.Regeneration && g.Players.Count == 11);
    }

    [Fact]
    public void Reserves_without_condition_and_returning_players_get_their_groups()
    {
        var unfit = P(condition: 70);
        var back = P(injuredUntil: Sunday.AddDays(3));
        var (squad, starters) = Squad(95, unfit, back, P());
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), Sunday.AddDays(6)], squad, starters));
        Dump(plan);
        Assert.Equal([unfit], plan.Groups.Single(g => g.Kind == GroupKind.Condition).Players);
        Assert.Equal([back], plan.Groups.Single(g => g.Kind == GroupKind.Rebuild).Players);
        // the day after the match: the eleven recover, the reserves without match practice run
        Assert.Contains(plan.Days[0].Units, u => u.Unit == TrainingUnit.Ausdauerlauf && u.Who == Participants.Reserves);
    }

    [Fact]
    public void At_most_three_groups_each_player_in_one_with_an_intensity()
    {
        var unfit = P(condition: 70);
        var back = P(injuredUntil: Sunday.AddDays(3));
        var learner = P();
        var (squad, starters) = Squad(65, unfit, back, learner);
        var goals = new Dictionary<uint, CurrentTrainingGoal>
        {
            [squad[3].Id] = new(Skill.Technik, 85, null),   // tired starter: already in regeneration
            [learner.Id] = new(Skill.Technik, 85, null),
        };
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), Sunday.AddDays(6)], squad, starters, Goals: goals));
        Dump(plan);
        // four groups would qualify; the game has room for three, by priority
        Assert.Equal([GroupKind.Rebuild, GroupKind.Regeneration, GroupKind.Condition], plan.Groups.Select(g => g.Kind));
        var all = plan.Groups.SelectMany(g => g.Players).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal([1, 1, 3], plan.Groups.Select(g => g.Intensity));
    }

    [Fact]
    public void Group_intensity_eases_for_tired_players()
    {
        Assert.Equal(3, WeeklyPlanAdvisor.GroupIntensity(GroupKind.Skills, [P(fresh: 90)]));
        Assert.Equal(2, WeeklyPlanAdvisor.GroupIntensity(GroupKind.Skills, [P(fresh: 90), P(fresh: 82)]));
        Assert.Equal(1, WeeklyPlanAdvisor.GroupIntensity(GroupKind.Rebuild, [P(fresh: 100)]));
    }

    [Fact]
    public void Weak_tactics_and_team_weaknesses_are_trained_first()
    {
        var (squad, starters) = Squad();
        var focus = new List<TeamTrainingFocus> { new(Skill.Kopfball, 5, ""), new(Skill.KurzePaesse, 4, "") };
        var goals = new Dictionary<uint, CurrentTrainingGoal> { [squad[3].Id] = new(Skill.Technik, 85, null) };
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), Sunday.AddDays(6)], squad, starters,
            Tactics(pressing: 40, counterPressing: 60), Philosophy: 6, Focus: focus, Goals: goals));
        Dump(plan);
        var units = plan.Days.SelectMany(d => d.Units).Select(u => u.Unit).ToList();
        Assert.Equal(TrainingUnit.Pressing, plan.Days.First(d => d.Kind == DayKind.Load).Units[0].Unit);
        Assert.Contains(TrainingUnit.Gegenpressing, units);
        Assert.Contains(TrainingUnit.Kopfbaelle, units);
        Assert.DoesNotContain(TrainingUnit.Zweikaempfe, units);  // preparation only fills what the needs leave
        // the day before the match: a set piece of the preparation (Einwürfe is not offered in that slot)
        Assert.Equal(TrainingUnit.Freistoesse, plan.Days.Single(d => d.Kind == DayKind.Tapering).Units[1].Unit);
        Assert.Equal([squad[3]], plan.Groups.Single(g => g.Kind == GroupKind.Skills).Players);
        Assert.Contains(plan.Hints, h => h.Contains("60 %"));   // philosophy 6 trained to 60 %
    }

    [Fact]
    public void Without_a_match_it_plans_two_game_weeks_of_basics()
    {
        var (squad, starters) = Squad();
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday.AddDays(1), [], squad, starters)); // a Monday
        Dump(plan);
        Assert.Equal(14, plan.Days.Count);
        Assert.DoesNotContain(plan.Days, d => d.Kind is DayKind.Match or DayKind.Tapering);
        // no match fatigue to shed: daily training keeps the eleven near 72 % but builds nothing up (fitness log,
        // six training days in a row 15.–20.05.2028); longer blocks are not observed, so a calmer day after six
        Assert.Equal(Enumerable.Repeat(DayKind.Load, WeeklyPlanAdvisor.MaxStrainInRow).Append(DayKind.Regeneration),
            plan.Days.Take(WeeklyPlanAdvisor.MaxStrainInRow + 1).Select(d => d.Kind));
        Assert.DoesNotContain(plan.Days.Zip(plan.Days.Skip(1)), p => p.First.Intensity >= 3 && p.Second.Intensity >= 3);
        Assert.All(plan.Days, d => Assert.Equal(WeeklyPlanAdvisor.SlotsPerDay, d.Units.Count));
    }
    [Fact]
    public void Plans_the_week_for_the_real_save()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } save) return;
        var best = new LineupPlanner(new PlayerEvaluator()).PlanAll(save.Squad.Where(p => !p.IsInjured(today)).ToList())[0];
        var analysis = OpponentAnalysis.Build(save, today, new PlayerEvaluator(), best);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(today, save.Fixtures.Select(f => f.Date).ToList(), save.Squad,
            best.StartingEleven.Select(a => a.Player.Id).ToHashSet(), analysis?.OwnTactics,
            TacticAdvisor.Advise(best, analysis).GamePhilosophy, TrainingAdvisor.TeamFocus(best), save.TrainingGoals,
            AwayMatches: save.Fixtures.Where(f => f.Involves(save.OwnTeam) && !f.IsHome(save.OwnTeam)).Select(f => f.Date).ToHashSet()));
        output.WriteLine($"Heute {today:ddd dd.MM.yyyy}, nächstes Spiel {save.NextMatch(today)?.Date:ddd dd.MM.}");
        Dump(plan);
        var next = save.NextMatch(today.AddDays(1));
        Assert.Equal(WeeklyPlanAdvisor.WeekStart(today).AddDays(13), plan.Days[^1].Date);
        if (next is not null && next.Date <= plan.Days[^1].Date)
            Assert.Equal(DayKind.Match, plan.Days.Single(d => d.Date == next.Date).Kind);
        Assert.All(plan.Days, d => Assert.True(d.Units.Count <= WeeklyPlanAdvisor.SlotsPerDay));
    }
}
