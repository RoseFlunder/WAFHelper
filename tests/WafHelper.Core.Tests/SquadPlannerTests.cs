using WafHelper.Core.Coach;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Kaderplaner on the fixture (Oldenburg, 3. Liga, 15.09.2027).</summary>
public class SquadPlannerTests(ITestOutputHelper output)
{
    private static (SquadPlan Plan, SaveGame Save, DateOnly Today)? Run(double budget = 500_000, double maxSalary = 150_000)
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return null;
        var evaluator = new PlayerEvaluator();
        var proposal = new LineupPlanner(evaluator).PlanAll(s.Squad.Where(p => !p.IsInjured(today)).ToList())[0];
        var plan = new SquadPlanner(evaluator).Plan(s, proposal, today, SalaryMarket.Build(s, today), new PlannerOptions(budget, maxSalary));
        return (plan, s, today);
    }

    [Fact]
    public void Prints_the_plan()
    {
        if (Run() is not var (plan, s, today)) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Run();
        output.WriteLine($"planner {sw.ElapsedMilliseconds} ms");
        foreach (var line in plan.Summary) output.WriteLine(line);
        output.WriteLine("--- depth");
        foreach (var d in plan.Depth)
            output.WriteLine($"{d.Group,-4} {string.Join(", ", d.Starters.Select(x => $"{x.Player.LastName} {x.Strength:0.0}"))} | backup {d.Backup?.Player.LastName} {d.Backup?.Strength:0.0} | {d.Status}: {d.Text}");
        output.WriteLine("--- youth");
        foreach (var y in plan.Youth)
            output.WriteLine($"{y.Team,-6} {y.Player.ShortName,-24} {y.Player.Age(today)} L{y.Player.Level} tal{y.Player.Talent} {y.Position} {y.Strength:0.0} peak {y.Peak:0.0} last={y.LastU19Year} {y.Advice}: {y.Text} {string.Join("; ", y.Notes)}");
        output.WriteLine("--- scouting");
        foreach (var n in plan.Scouting)
        {
            output.WriteLine($"{n.Need.Group} ({n.Need.Status}) {n.Brief}");
            foreach (var t in n.Targets)
                output.WriteLine($"   {t.Score:0.00} {t.Player.ShortName,-24} {t.Player.Age(today)} {t.Player.MainPosition} L{t.Player.Level} {t.Strength:0.0} peak {t.Peak:0.0} {t.ClubName} | {t.Contract?.End} sal {t.Contract?.Salary:#,0} ask {t.SalaryAsk:#,0} mv {t.MarketValue:#,0} fee {t.Fee:#,0} summer={t.FreeInSummer} | {t.Willingness}: {t.WillingnessReason} | {t.Type} | {string.Join("; ", t.Notes)}");
        }
        output.WriteLine("--- contracts");
        foreach (var c in plan.Contracts)
            output.WriteLine($"{c.Action,-13} {c.Player.ShortName,-24} {c.Player.Age(today)} L{c.Player.Level} {c.Contract?.End} {c.Text} {string.Join("; ", c.Notes)}");

        Assert.Equal(s.Squad.Count, plan.Contracts.Count);
        Assert.Contains(plan.Youth, y => y.Team == SquadTeam.Second);
        Assert.NotEmpty(plan.Depth);
    }

    [Fact]
    public void U19_players_born_2009_are_in_their_last_year()
    {
        if (Run() is not var (plan, s, today)) return;
        var u19 = plan.Youth.Where(y => y.Team == SquadTeam.U19).ToDictionary(y => y.Player.LastName, y => y.LastU19Year);
        Assert.True(u19.GetValueOrDefault("Steinlechner"));   // born 2009
        Assert.True(u19.GetValueOrDefault("Eyüboğlu"));       // born 2009
        Assert.False(u19.GetValueOrDefault("Klatt", false));  // born 2010
    }

    [Fact]
    public void Targets_fit_budget_and_salary()
    {
        if (Run(budget: 300_000, maxSalary: 100_000) is not var (plan, _, _)) return;
        foreach (var t in plan.Scouting.SelectMany(n => n.Targets))
        {
            Assert.InRange(t.SalaryAsk, 0, 100_000);
            Assert.InRange(t.Fee, 0, 300_000);
        }
    }
}

/// <summary>Language check (country languages; game reasons "Wenige Kollegen mit gleicher Sprache", "Kaum Verständigung").</summary>
public class LanguageTests
{
    private static Model.Player P(uint id, int nation) => new() { Id = id, FirstName = "A", LastName = $"P{id}", Nationality = nation };

    [Fact]
    public void German_speaking_countries_are_native_for_a_german_club()
    {
        var squad = Enumerable.Range(1, 10).Select(i => P((uint)i, 43)).ToList();
        foreach (var nation in new[] { 43, 139, 162, 108 }) // Deutschland, Österreich, Schweiz, Liechtenstein
            Assert.Equal(LanguageFit.Native, CountryLanguages.Assess(P(99, nation), squad, CountryLanguages.German, [1]).Fit);
        Assert.Equal(LanguageFit.Speaks, CountryLanguages.Assess(P(99, 22), squad, CountryLanguages.German, [1]).Fit); // Belgien
    }

    [Fact]
    public void Lonely_speakers_are_flagged_and_the_coach_helps_a_little()
    {
        var squad = Enumerable.Range(1, 10).Select(i => P((uint)i, 43)).Append(P(50, 99)).ToList(); // one Croat
        Assert.Equal(LanguageFit.FewTeammates, CountryLanguages.Assess(P(99, 28), squad, 1, [1]).Fit);   // Bosnier: 1 Kroate
        Assert.Equal(LanguageFit.Nobody, CountryLanguages.Assess(P(99, 56), squad, 1, [1]).Fit);         // Franzose
        Assert.Equal(LanguageFit.CoachOnly, CountryLanguages.Assess(P(99, 56), squad, 1, [1, 2, 4]).Fit); // Trainer spricht Französisch
        var two = squad.Append(P(51, 164)).ToList(); // + Serbe
        Assert.Equal(LanguageFit.Teammates, CountryLanguages.Assess(P(99, 28), two, 1, [1]).Fit);
    }

    [Fact]
    public void Croats_in_the_fixture_squad_have_one_partner_each()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        Assert.Equal(43, s.Players[43104].Nationality);  // Bluhm: Deutschland
        Assert.Equal(139, s.Players[21213].Nationality); // Brunner: Österreich
        Assert.Equal(CountryLanguages.German, CountryLanguages.ClubLanguage(s.Squad));
        Assert.Equal(LanguageFit.FewTeammates, CountryLanguages.Assess(s.Players[39362], s.Squad, 1, [1]).Fit); // Ilić (Kroatien) – nur Božić
    }
}
