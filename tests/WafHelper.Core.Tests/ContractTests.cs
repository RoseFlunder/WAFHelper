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
                ? $"{p.ShortName,-24} L{p.Level} {c.Start:dd.MM.yyyy}–{c.End:dd.MM.yyyy} {c.Salary,9:#,0} | Handgeld {c.SigningFee,9:#,0} | Sieg {c.WinBonus,6:#,0} | Einsatz {c.AppearanceBonus,6:#,0}"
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
        foreach (var p in s.Squad.OrderBy(p => p.Level).ThenBy(p => p.Age(today)))
        {
            var a = market.Assess(p, s.Contracts.GetValueOrDefault(p.Id), today);
            output.WriteLine($"{p.ShortName,-24} L{p.Level} {p.Age(today)} J {a.Salary,9:#,0} vs fair {a.Fair,9:#,0} ({a.Low:#,0}–{a.High:#,0}) {a.Verdict,-18} {a.Text}");
        }
        Assert.InRange(s.LeagueContracts.Count, 300, 1000);
        Assert.InRange(market.PerLevel, 1.2, 1.6);             // salaries grow steeply with the level
        Assert.InRange(market.Typical(7), 100_000, 200_000);   // 3. Liga, level 7
        Assert.Equal(Coach.PayVerdict.StronglyUnderpaid, market.Assess(s.Players[39356], s.Contracts[39356], today).Verdict); // Janzen 27 000
        Assert.Equal(Coach.PayVerdict.Unknown, market.Assess(s.Players[39350], null, today).Verdict);
    }

    /// <summary>Pay labels from the players' motivation screens in the game (26.11.2026).</summary>
    [Fact]
    public void Contract_values_match_the_contract_screen()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        // Vukić: Handgeld 0 €, Grundgehalt 105 000 € p.J., Siegprämie 500 €, Einsatzprämie 650 €, bis 30.06.2032
        Assert.Equal(new DateOnly(2032, 6, 30), s.Contracts[39355].End);
        Assert.Equal((105_000d, 0d, 500d, 650d), (s.Contracts[39355].Salary, s.Contracts[39355].SigningFee, s.Contracts[39355].WinBonus, s.Contracts[39355].AppearanceBonus));
        // Božić: 0 / 170 000 / 2 000 / 1 200, bis 30.06.2030
        Assert.Equal((170_000d, 0d, 2_000d, 1_200d), (s.Contracts[39350].Salary, s.Contracts[39350].SigningFee, s.Contracts[39350].WinBonus, s.Contracts[39350].AppearanceBonus));
    }

    [Theory]
    [InlineData(38382u, Coach.PayVerdict.Fair)]              // Welz: no pay remark
    [InlineData(39341u, Coach.PayVerdict.Fair)]              // Schimmelpfennig: no pay remark
    [InlineData(43168u, Coach.PayVerdict.Underpaid)]         // Sinn: "Ist unterbezahlt."
    [InlineData(41177u, Coach.PayVerdict.Overpaid)]          // Roßmann: "Ist überbezahlt."
    [InlineData(39345u, Coach.PayVerdict.Overpaid)]          // Fritsche: "Ist überbezahlt."
    [InlineData(39350u, Coach.PayVerdict.StronglyOverpaid)]  // Božić: "Ist stark überbezahlt."
    [InlineData(39356u, Coach.PayVerdict.StronglyUnderpaid)] // Janzen: "Ist stark unterbezahlt."
    [InlineData(39355u, Coach.PayVerdict.Overpaid)]          // Vukić (TW): "Ist überbezahlt." (not strongly)
    [InlineData(39352u, Coach.PayVerdict.Underpaid)]         // Ochs (31): "Ist unterbezahlt."
    [InlineData(39344u, Coach.PayVerdict.Fair)]              // Niebuhr (32): no pay remark
    [InlineData(39351u, Coach.PayVerdict.Fair)]              // Lühr (33): no pay remark
    // known miss: Ewers (TW, 34) had no pay remark in September but "Ist unterbezahlt." in November with the same inputs
    public void Pay_verdict_matches_the_game(uint id, Coach.PayVerdict expected)
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        var market = Coach.SalaryMarket.Build(s, today)!;
        var p = s.Players[id];
        var a = market.Assess(p, s.Contracts[id], today);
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

/// <summary>Pay verdicts of 27.11.2026 on the newest real save (motivation screens).</summary>
public class CurrentPayVerdictTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")] // needs the user's real save
    public void Model_matches_the_games_verdicts_of_november()
    {
        var file = SaveGameLocator.List().FirstOrDefault()?.Path;
        if (file is null) return;
        var s = SaveGameReader.Load(file);
        var today = s.GameDate!.Value;
        var market = Coach.SalaryMarket.Build(s, today)!;
        var expected = new Dictionary<string, Coach.PayVerdict>
        {
            ["Ewers"] = Coach.PayVerdict.Underpaid, ["Vukić"] = Coach.PayVerdict.Overpaid, ["Kersten"] = Coach.PayVerdict.Overpaid,
            ["Fritsche"] = Coach.PayVerdict.Overpaid, ["Petri"] = Coach.PayVerdict.Fair, ["Roßmann"] = Coach.PayVerdict.Overpaid,
            ["Tölle"] = Coach.PayVerdict.Fair, ["Janzen"] = Coach.PayVerdict.StronglyUnderpaid, ["Ochs"] = Coach.PayVerdict.Underpaid,
            ["Lühr"] = Coach.PayVerdict.Fair, ["Gindl"] = Coach.PayVerdict.Overpaid,
            // known misses of the model: Bluhm and Weitzel are "fair" in the game
        };
        foreach (var (name, verdict) in expected)
        {
            var p = s.Squad.Single(x => x.LastName == name);
            var a = market.Assess(p, s.Contracts[p.Id], today);
            output.WriteLine($"{name,-10} {a.Salary,8:#,0} / fair {a.Fair,8:#,0} = {a.Ratio:P0} → {a.Verdict} (game {verdict})");
            Assert.Equal(verdict, a.Verdict);
        }
    }

    /// <summary>Opening demands in the contract talks of 27.11.2026 (estimate within one 10 000 € step).</summary>
    [Fact]
    [Trait("Category", "Live")]
    public void Expected_demands_match_the_contract_talks()
    {
        var file = SaveGameLocator.List().FirstOrDefault()?.Path;
        if (file is null) return;
        var s = SaveGameReader.Load(file);
        var today = s.GameDate!.Value;
        var market = Coach.SalaryMarket.Build(s, today)!;
        foreach (var (name, demand) in new[] { ("Ewers", 160_000d), ("Ochs", 150_000d), ("Lühr", 160_000d) })
        {
            var p = s.Squad.Single(x => x.LastName == name);
            var expected = market.ExpectedDemand(p, today);
            output.WriteLine($"{name}: expected {expected:#,0}, game {demand:#,0}");
            Assert.InRange(expected, demand - 10_000, demand + 10_000);
        }
    }
}
