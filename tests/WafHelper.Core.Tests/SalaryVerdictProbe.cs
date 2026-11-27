using System.Globalization;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Research: the game's pay verdicts (motivation screen) with every candidate input, as CSV for model fitting.
/// Runs only with WAF_PROBE=verdict; WAF_PROBE_OUT = output file. Verdicts: SU, U, F, O, SO.
/// </summary>
public class SalaryVerdictProbe(ITestOutputHelper output)
{
    /// <summary>Newest save, game state of 27.11.2026 (15.11.2027 in the game).</summary>
    public static readonly (string Last, string Verdict)[] Current =
    [
        ("Ewers", "U"), ("Vukić", "O"), ("Kersten", "O"), ("Bluhm", "F"), ("Weitzel", "F"), ("Fritsche", "O"), ("Petri", "F"),
        ("Roßmann", "O"), ("Tölle", "F"), ("Janzen", "SU"), ("Ochs", "U"), ("Lühr", "F"), ("Gindl", "O"),
    ];

    /// <summary>Fixture save (September 2027), verdicts of 26.11.2026.</summary>
    public static readonly (string Last, string Verdict)[] September =
    [
        ("Welz", "F"), ("Schimmelpfennig", "F"), ("Sinn", "U"), ("Roßmann", "O"), ("Fritsche", "O"), ("Božić", "SO"),
        ("Ewers", "F"), ("Janzen", "SU"), ("Vukić", "O"), ("Ochs", "U"), ("Niebuhr", "F"), ("Lühr", "F"),
    ];

    [Fact]
    public void Probe()
    {
        if (Environment.GetEnvironmentVariable("WAF_PROBE") != "verdict") return;
        var file = Environment.GetEnvironmentVariable("WAF_PROBE_OUT") ?? Path.Combine(Path.GetTempPath(), "verdicts.csv");
        using var w = new StreamWriter(file);
        w.WriteLine("set;name;verdict;age;level;maxlevel;strength;form;exp;talent;tw;salary;start;end;yearsleft;mv;mvprev;levelfair;typical6;perlevel");
        Dump(w, "now", SaveGameReader.Load(SaveGameLocator.List().First().Path), Current);
        Dump(w, "sep", Fixtures.OldenburgSave.Value!, September);
        output.WriteLine(file);
    }

    private static void Dump(StreamWriter w, string set, SaveGame s, (string Last, string Verdict)[] verdicts)
    {
        var today = s.GameDate!.Value;
        var market = Coach.SalaryMarket.Build(s, today)!;
        var ev = new Coach.PlayerEvaluator();
        foreach (var (last, verdict) in verdicts)
        {
            var p = s.Squad.Single(x => x.LastName == last);
            var c = s.Contracts[p.Id];
            var mv = s.MarketValues.GetValueOrDefault(p.Id);
            w.WriteLine(string.Join(";", set, last, verdict, Inv((today.DayNumber - p.BirthDate!.Value.DayNumber) / 365.25), p.Level, p.MaxLevel,
                Inv(ev.EstimatedStrength(p)), p.Form, p.Experience, p.Talent, p.MainPosition == Model.Position.TW ? 1 : 0, Inv(c.Salary),
                c.Start.ToString("yyyy-MM-dd"), c.End.ToString("yyyy-MM-dd"), Inv((c.End.DayNumber - today.DayNumber) / 365.25),
                Inv(mv.Value), mv.Year, Inv(market.Fair(p.Level)), Inv(market.Typical(6)), Inv(market.PerLevel)));
        }
    }

    private static string Inv(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
