using System.Globalization;
using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Strength on every position against the game's own per-position table (41 players of Oldenburg and
/// Preussen Dortmund 2, read from live memory on 26.11.2026; see SAVEFORMAT.md "Strength cache").
/// </summary>
public class PositionStrengthTableTests(ITestOutputHelper output)
{
    private static readonly Position[] TableOrder =
    [
        Position.TW, Position.LAV, Position.RAV, Position.IV, Position.LI, Position.DM, Position.LM,
        Position.RM, Position.ZM, Position.OM, Position.LA, Position.RA, Position.HS, Position.ST,
    ];

    [Fact]
    public void Strength_on_every_position_matches_the_game_table()
    {
        if (!File.Exists(Fixtures.Oldenburg) || !File.Exists(Fixtures.StrengthTables)) return;
        var s = SaveGameReader.Load(Fixtures.Oldenburg);
        var ev = new PlayerEvaluator();
        var errors = new List<double>();
        var off = new List<string>();
        foreach (var line in File.ReadAllLines(Fixtures.StrengthTables))
        {
            var a = line.Split(';');
            if (!s.Players.TryGetValue(uint.Parse(a[0]), out var p)) continue;
            for (var i = 0; i < TableOrder.Length; i++)
            {
                var game = double.Parse(a[2 + i], CultureInfo.InvariantCulture);
                var est = ev.StrengthOn(p, TableOrder[i]);
                var err = Math.Abs(est - game);
                errors.Add(err);
                if (err > 0.3) off.Add($"{p.ShortName} {p.MainPosition}→{TableOrder[i]}: ours {est:0.00} game {game:0.00}");
            }
        }
        output.WriteLine($"{errors.Count} values, mean error {errors.Average():0.000}, max {errors.Max():0.00}, {off.Count} off by > 0.3");
        foreach (var o in off) output.WriteLine(o);
        Assert.True(errors.Count > 500);
        Assert.True(errors.Average() < 0.08);
        Assert.True(off.Count <= 13, "more than the known outliers (Keitel, Janzen wide positions; Husmann 3)");
    }
}
