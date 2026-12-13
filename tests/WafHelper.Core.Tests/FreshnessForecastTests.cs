using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Freshness forecast from the fatigue parts and the week plan built on it (fitness log, 24.04.–26.05.2028).</summary>
public class FreshnessForecastTests(ITestOutputHelper output)
{
    /// <summary>A Sunday; the previous match was on Saturday, the next one is on Saturday again.</summary>
    private static readonly DateOnly Sunday = new(2027, 11, 14);
    private static readonly DateOnly NextSaturday = Sunday.AddDays(6);
    private uint _nextId = 1;

    /// <param name="parts">The seven fatigue parts: four training, two match, one lasting.</param>
    private Player P(int[] parts, Position pos = Position.ZM) => new()
    {
        Id = _nextId++, FirstName = "T", LastName = $"{pos}{_nextId - 1}", MainPosition = pos, Level = 6, MaxLevel = 6,
        Condition = 98, Freshness = 100 - parts.Sum(), FatigueParts = parts, FatigueFlags = 96, Form = 8,
        BirthDate = Sunday.AddYears(-25),
    };

    private (List<Player> Squad, HashSet<uint> Starters) Eleven(int[] parts)
    {
        var xi = Enumerable.Range(0, 11).Select(i => P(parts, i == 0 ? Position.TW : Position.ZM)).ToList();
        return (xi, xi.Select(p => p.Id).ToHashSet());
    }

    private void Dump(WeekPlan plan)
    {
        foreach (var d in plan.Days.Take(7))
            output.WriteLine($"{d.Date:ddd dd.MM.} {d.Kind,-12} {d.Intensity} {string.Join(", ", d.Units.Select(u => u.Unit))} – {d.Reason}");
        foreach (var g in plan.Groups) output.WriteLine($"{g.Kind}: {g.Players.Count}");
    }

    [Fact]
    public void Training_fatigue_fades_fast_match_fatigue_slowly()
    {
        var p = P([12, 0, 0, 0, 0, 30, 10]);
        var afterTraining = FreshnessForecast.PartsAfter(p, [new ForecastDay(12, false)]);
        Assert.Equal(4 + 12, afterTraining.Training, 1);              // 12 → 4, plus today's 12
        Assert.Equal(30 * FreshnessForecast.MatchDecay, afterTraining.Match, 1);
        Assert.Equal(10, afterTraining.Lasting);

        var afterRest = FreshnessForecast.PartsAfter(p, [new ForecastDay(0, false)]);
        Assert.True(afterRest.Training < 2);                           // the day before a match: 12 → 1

        var afterRecovery = FreshnessForecast.PartsAfter(p, [new ForecastDay(0, true)]);
        Assert.Equal(30 * FreshnessForecast.MatchDecay - FreshnessForecast.RecoveryRelief, afterRecovery.Match, 1);
    }

    [Fact]
    public void Without_the_parts_the_forecast_keeps_todays_freshness()
    {
        var old = new Player { Id = 1, FirstName = "A", LastName = "B", MainPosition = Position.ZM, Condition = 90, Freshness = 70 };
        Assert.Equal(70, FreshnessForecast.After(old, [new ForecastDay(0, true), new ForecastDay(0, false)]), 1);
    }

    [Fact]
    public void Tired_from_the_match_today_is_not_tired_on_the_next_match_day()
    {
        // the day after the match: 60 % fresh, but almost all of it is match fatigue that a recovery day and a week take off
        var (squad, starters) = Eleven([0, 0, 0, 0, 0, 30, 10]);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), NextSaturday], squad, starters));
        Dump(plan);
        Assert.Equal(DayKind.Regeneration, plan.Days[0].Kind);         // recovery right after the match
        Assert.Equal(3, plan.Days[1].Intensity);                       // Monday may be hard: gone by Saturday
        Assert.DoesNotContain(plan.Groups, g => g.Kind == GroupKind.Regeneration);
    }

    [Fact]
    public void Lingering_match_fatigue_gets_one_more_recovery_day()
    {
        // Monday after a match two days ago (no recovery yet): heavy match fatigue would still weigh on Saturday
        var monday = Sunday.AddDays(1);
        var (squad, starters) = Eleven([0, 0, 0, 0, 15, 30, 10]);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(monday, [Sunday.AddDays(-1), NextSaturday], squad, starters));
        Dump(plan);
        Assert.Equal(DayKind.Regeneration, plan.Days[0].Kind);
        Assert.Equal(TrainingUnit.AktiveErholung, plan.Days[0].Units[0].Unit);
        Assert.Equal(1, plan.Days.Take(5).Count(d => d.Kind == DayKind.Regeneration)); // only one extra day
    }

    [Fact]
    public void Day_before_the_match_recovers_only_when_match_fatigue_is_left()
    {
        var (squad, starters) = Eleven([0, 0, 0, 0, 0, 0, 8]);
        var input = new WeekInput(Sunday, [NextSaturday], squad, starters);
        TrainingUnit[] missing = [TrainingUnit.Freistoesse];
        // match fatigue left: recovery takes it off
        Assert.Equal(TrainingUnit.AktiveErholung, WeeklyPlanAdvisor.PreMatchUnit(input, 85, 7, missing).Unit);
        // none left and fresh enough: the set piece still missing
        Assert.Equal(TrainingUnit.Freistoesse, WeeklyPlanAdvisor.PreMatchUnit(input, 85, 0, missing).Unit);
        // too tired all the same
        Assert.Equal(TrainingUnit.AktiveErholung, WeeklyPlanAdvisor.PreMatchUnit(input, 70, 0, missing).Unit);
        // nothing else left to train
        Assert.Equal(TrainingUnit.AktiveErholung, WeeklyPlanAdvisor.PreMatchUnit(input, 85, 0, []).Unit);
        // in a whole plan: heavy match fatigue from the last match is still there on Friday
        var tired = Eleven([0, 0, 0, 0, 0, 40, 8]);
        var plan = WeeklyPlanAdvisor.Plan(new WeekInput(Sunday, [Sunday.AddDays(-1), NextSaturday], tired.Squad, tired.Starters));
        Dump(plan);
        Assert.Equal(TrainingUnit.AktiveErholung, plan.Days.Single(d => d.Date == NextSaturday.AddDays(-1)).Units[1].Unit);
    }
}
