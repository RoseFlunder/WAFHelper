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

    private static Dictionary<uint, PositionStrengthTable> LoadTables() =>
        File.ReadAllLines(Fixtures.StrengthTables).Select(l => l.Split(';')).ToDictionary(
            a => uint.Parse(a[0]),
            a => new PositionStrengthTable(double.Parse(a[1], CultureInfo.InvariantCulture),
                a.Skip(2).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()));

    [Fact]
    public void Game_tables_replace_the_model_and_keep_form_fitness_and_satisfaction()
    {
        if (!File.Exists(Fixtures.Oldenburg) || !File.Exists(Fixtures.StrengthTables)) return;
        var s = SaveGameReader.Load(Fixtures.Oldenburg);
        var tables = LoadTables();
        var model = new PlayerEvaluator();
        var live = new PlayerEvaluator { GameTables = tables };

        var keitel = s.Players[42962]; // model is one step off on wide positions
        Assert.Equal(tables[42962][Position.LAV], live.StrengthOn(keitel, Position.LAV), 9);
        Assert.NotEqual(tables[42962][Position.LAV], model.StrengthOn(keitel, Position.LAV), 1);
        Assert.Equal(tables[42962][Position.IV], live.EstimatedStrength(keitel), 9);

        // match-day value = game strength + the same form, fitness and satisfaction effects as the model
        var r = live.Rate(keitel, Position.LAV);
        var m = model.Rate(keitel, Position.LAV);
        Assert.True(r.FromGame);
        Assert.False(m.FromGame);
        Assert.Equal(m.FormEffect, r.FormEffect);
        Assert.Equal(m.FitnessPenalty, r.FitnessPenalty);
        Assert.Equal(tables[42962][Position.LAV] + r.FormEffect - r.FitnessPenalty + r.SatisfactionEffect, r.Value, 9);

        // players without a table (e.g. not on the lineup screen) still use the model
        var other = s.Players.Values.First(p => !tables.ContainsKey(p.Id) && p.MainPosition == Position.ST);
        Assert.Equal(model.StrengthOn(other, Position.OM), live.StrengthOn(other, Position.OM), 9);
    }

    [Fact]
    public void Decodes_a_strength_cache_entry_and_rejects_inconsistent_ones()
    {
        var entry = new byte[Live.LiveGameReader.StrengthSize];
        double[] values = [0.27, 1.74, 2.44, 2.48, 2.48, 2.51, 3.18, 3.88, 4.61, 5.31, 5.28, 5.28, 6.01, 6.71];
        BitConverter.TryWriteBytes(entry.AsSpan(0), 39350UL);
        BitConverter.TryWriteBytes(entry.AsSpan(Live.LiveGameReader.StrengthCurrentOffset), 4.61);
        BitConverter.TryWriteBytes(entry.AsSpan(Live.LiveGameReader.StrengthMainOffset), 6.71);
        for (var k = 0; k < values.Length; k++)
            BitConverter.TryWriteBytes(entry.AsSpan(Live.LiveGameReader.StrengthTableOffset + k * 8), values[k]);

        var t = Live.LiveGameReader.DecodeStrength(entry, Position.ST);
        Assert.NotNull(t);
        Assert.Equal(6.71, t[Position.ST]);
        Assert.Equal(4.61, t.Current);
        Assert.Equal(5.28, t[Position.RA]);
        // main value must match the main position's entry
        Assert.Null(Live.LiveGameReader.DecodeStrength(entry, Position.OM));
        BitConverter.TryWriteBytes(entry.AsSpan(Live.LiveGameReader.StrengthTableOffset), double.NaN);
        Assert.Null(Live.LiveGameReader.DecodeStrength(entry, Position.ST));
    }
}
