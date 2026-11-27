using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Research: what the league pays by age, level and position. Runs only with WAF_PROBE=salary.</summary>
public class SalaryProbe(ITestOutputHelper output)
{
    [Fact]
    public void Probe()
    {
        if (Environment.GetEnvironmentVariable("WAF_PROBE") != "salary") return;
        var s = Fixtures.OldenburgSave.Value!;
        var today = s.GameDate!.Value;
        var rows = s.LeagueContracts.Where(c => s.Players.ContainsKey(c.PlayerId))
            .Select(c => (p: s.Players[c.PlayerId], c.Contract)).ToList();
        output.WriteLine($"league contracts {rows.Count}");
        foreach (var gk in new[] { false, true })
            foreach (var band in new[] { (18, 24), (25, 27), (28, 30), (31, 32), (33, 34), (35, 40) })
                foreach (var level in Enumerable.Range(3, 7))
                {
                    var g = rows.Where(r => (r.p.MainPosition == Model.Position.TW) == gk && r.p.Level == level
                                            && r.p.Age(today) is { } a && a >= band.Item1 && a <= band.Item2)
                        .Select(r => r.Contract.Salary).Order().ToList();
                    if (g.Count < 3) continue;
                    output.WriteLine($"{(gk ? "TW " : "Feld")} {band.Item1}-{band.Item2} L{level}: n={g.Count,3} q25 {g[g.Count / 4],8:#,0} med {g[g.Count / 2],8:#,0} q75 {g[g.Count * 3 / 4],8:#,0}");
                }
        var market = Coach.SalaryMarket.Build(s, today)!;
        foreach (var (id, verdict) in new (uint, string)[] { (39352, "UNDER"), (39344, "fair"), (39351, "fair"), (39353, "fair") })
        {
            var q = s.Players[id];
            var gk = q.MainPosition == Model.Position.TW;
            foreach (var minAge in new[] { 29, 31 })
            {
                var pool = rows.Where(r => (r.p.MainPosition == Model.Position.TW) == gk && r.p.Age(today) >= minAge && r.p.Level >= 4)
                    .Select(r => r.Contract.Salary * Math.Pow(market.PerLevel, q.Level - r.p.Level)).Order().ToList();
                if (pool.Count == 0) continue;
                double Q(double f) => pool[(int)Math.Min(pool.Count - 1, f * pool.Count)];
                var sal = s.Contracts[id].Salary;
                output.WriteLine($"{q.ShortName,-18} game {verdict,-5} sal {sal,8:#,0} | age>={minAge} n={pool.Count,3} q20 {Q(.2),8:#,0} q33 {Q(1/3.0),8:#,0} med {Q(.5),8:#,0} q67 {Q(2/3.0),8:#,0} q80 {Q(.8),8:#,0} ratio {sal / Q(.5):0.00}");
            }
        }
        foreach (var id in new uint[] { 39352, 39344, 39351, 39353 })
        {
            var p = s.Players[id];
            var c = s.Contracts[id];
            output.WriteLine($"{p.ShortName} {p.Age(today)} L{p.Level} max{p.MaxLevel} {p.MainPosition} salary {c.Salary:#,0} start {c.Start} end {c.End} mv {s.MarketValues.GetValueOrDefault(id).Value:#,0}");
        }
    }
}
