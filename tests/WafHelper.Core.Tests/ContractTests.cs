using System.Diagnostics;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Contracts of the own squad from the save (values from the fixture, labels still to confirm in the game).</summary>
public class ContractTests(ITestOutputHelper output)
{
    [Fact]
    public void Every_squad_player_has_a_contract()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        foreach (var p in s.Squad.OrderByDescending(p => s.Contracts.GetValueOrDefault(p.Id)?.Salary))
            output.WriteLine(s.Contracts.TryGetValue(p.Id, out var c)
                ? $"{p.ShortName,-24} L{p.Level} {c.Start:dd.MM.yyyy}–{c.End:dd.MM.yyyy} {c.Salary,9:#,0} | {c.Value2,9:#,0} | {c.Value3,6:#,0} | {c.Value4,6:#,0}"
                : $"{p.ShortName,-24} –");
        Assert.Equal(s.Squad.Count, s.Contracts.Count);
        Assert.All(s.Contracts.Values, c => Assert.True(c.End > c.Start && c.Salary > 0));
    }

    [Theory]
    [InlineData(39350u, 170_000, 2030)] // Božić
    [InlineData(39356u, 27_000, 2029)]  // Janzen
    [InlineData(43104u, 90_000, 2029)]  // Bluhm
    public void Reads_salary_and_end_date(uint id, double salary, int endYear)
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        var c = s.Contracts[id];
        Assert.Equal(salary, c.Salary);
        Assert.Equal(new DateOnly(endYear, 6, 30), c.End);
    }

    [Fact]
    public void Market_rates_the_squad_salaries()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        var market = Coach.SalaryMarket.Build(s, today);
        Assert.NotNull(market);
        output.WriteLine($"league contracts {s.LeagueContracts.Count}, recent {market.SampleSize}, ×{market.PerLevel:0.00} per level");
        for (var l = 4; l <= 9; l++) output.WriteLine($"  level {l}: {market.Typical(l),9:#,0}");
        var ev = new Coach.PlayerEvaluator();
        foreach (var p in s.Squad.OrderBy(p => ev.EstimatedStrength(p)))
        {
            var a = market.Assess(p, s.Contracts.GetValueOrDefault(p.Id), ev.EstimatedStrength(p));
            output.WriteLine($"{p.ShortName,-24} Stä {ev.EstimatedStrength(p):0.0} {a.Salary,9:#,0} vs fair {a.Fair,9:#,0} ({a.Low:#,0}–{a.High:#,0}) {a.Verdict,-18} {a.Text}");
        }
        Assert.InRange(s.LeagueContracts.Count, 300, 1000);
        Assert.InRange(market.PerLevel, 1.2, 1.6);             // salaries grow steeply with the level
        Assert.InRange(market.Typical(7), 100_000, 200_000);   // 3. Liga, level 7
        Assert.Equal(Coach.PayVerdict.StronglyUnderpaid, market.Assess(s.Players[39356], s.Contracts[39356], ev.EstimatedStrength(s.Players[39356])).Verdict); // Janzen 27 000
        Assert.Equal(Coach.PayVerdict.Unknown, market.Assess(s.Players[39350], null, 6.7).Verdict);
    }

    /// <summary>Pay labels from the players' motivation screens in the game (26.11.2026).</summary>
    [Theory]
    [InlineData(38382u, Coach.PayVerdict.Fair)]              // Welz: no pay remark
    [InlineData(39341u, Coach.PayVerdict.Fair)]              // Schimmelpfennig: no pay remark
    [InlineData(43168u, Coach.PayVerdict.Underpaid)]         // Sinn: "Ist unterbezahlt."
    [InlineData(41177u, Coach.PayVerdict.Overpaid)]          // Roßmann: "Ist überbezahlt."
    [InlineData(39345u, Coach.PayVerdict.Overpaid)]          // Fritsche: "Ist überbezahlt."
    [InlineData(39350u, Coach.PayVerdict.StronglyOverpaid)]  // Božić: "Ist stark überbezahlt."
    [InlineData(39353u, Coach.PayVerdict.Fair)]              // Ewers (TW, 34): no pay remark
    [InlineData(39356u, Coach.PayVerdict.StronglyUnderpaid)] // Janzen: "Ist stark unterbezahlt."
    public void Pay_verdict_matches_the_game(uint id, Coach.PayVerdict expected)
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        var market = Coach.SalaryMarket.Build(s, today)!;
        var p = s.Players[id];
        var a = market.Assess(p, s.Contracts[id], new Coach.PlayerEvaluator().EstimatedStrength(p));
        output.WriteLine($"{p.ShortName}: {a.Salary:#,0} / fair {a.Fair:#,0} = {a.Ratio:P0} → {a.Verdict}");
        Assert.Equal(expected, a.Verdict);
    }

    [Fact]
    public void Reading_contracts_is_fast()
    {
        if (!File.Exists(Fixtures.Oldenburg) || Fixtures.OldenburgSave.Value is not { } s) return;
        var data = SaveGameReader.Decompress(File.ReadAllBytes(Fixtures.Oldenburg));
        var sw = Stopwatch.StartNew();
        var contracts = ContractReader.Read(data, s.Squad.Select(p => p.Id).ToList(), s.OwnTeam);
        output.WriteLine($"{contracts.Count} contracts in {sw.ElapsedMilliseconds} ms");
        Assert.Equal(s.Squad.Count, contracts.Count);
    }
}
