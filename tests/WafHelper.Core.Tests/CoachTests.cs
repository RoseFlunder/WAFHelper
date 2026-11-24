using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

public class CoachTests(ITestOutputHelper output)
{
    private static readonly string SavePath = Fixtures.Oldenburg;
    private static readonly Lazy<SaveGame?> Save = new(() => File.Exists(SavePath) ? SaveGameReader.Load(SavePath) : null);

    // In-game "Stä." from the squad screen (24.11.2026) – includes satisfaction bonus (+0.1/+0.2).
    private static readonly Dictionary<uint, double> IngameStrength = new()
    {
        [39353] = 6.9, [43104] = 7.0, [39345] = 7.0, [41177] = 6.7, [39344] = 5.8, [39341] = 6.0, [37620] = 5.8,
        [39346] = 6.9, [43168] = 6.2, [39362] = 5.0, [39350] = 6.7, [39355] = 5.7, [430508] = 5.1, [39493] = 6.0,
        [42660] = 6.6, [38382] = 5.6, [39352] = 5.0, [39363] = 5.3, [39351] = 5.1,
    };

    [Fact]
    public void Hungarian_finds_optimal_assignment()
    {
        double[,] cost = { { 4, 1, 3 }, { 2, 0, 5 }, { 3, 2, 2 } };
        Assert.Equal([1, 0, 2], Hungarian.Solve(cost));
    }

    [Fact]
    public void Estimated_strength_is_close_to_ingame()
    {
        if (Save.Value is null) return;
        var ev = new PlayerEvaluator();
        var errors = new List<double>();
        foreach (var (id, ingame) in IngameStrength)
        {
            var p = Save.Value.Players[id];
            var est = ev.EstimatedStrength(p);
            errors.Add(Math.Abs(est - ingame));
            output.WriteLine($"{p.ShortName,-26} Stufe {p.Level}  geschätzt {est:0.00}  im Spiel {ingame:0.0}  Typ {PlayerTypeEstimator.Estimate(p).Text()}");
        }
        output.WriteLine($"Mittlerer Fehler {errors.Average():0.00}, max {errors.Max():0.00}");
        Assert.True(errors.Average() < 0.5);
    }

    [Fact]
    public void Plans_lineup_for_real_squad()
    {
        if (Save.Value is null) return;
        var planner = new LineupPlanner(new PlayerEvaluator());
        var all = planner.PlanAll(Save.Value.Squad);
        foreach (var p in all) output.WriteLine($"{p.Formation.Name,-12} Summe {p.TotalValue:0.0}");

        var best = all[0];
        output.WriteLine($"\nEmpfehlung {best.Formation.Name}");
        foreach (var a in best.StartingEleven)
            output.WriteLine($"  {a.Slot.Position,-3} {a.Player.ShortName,-26} {a.Rating.Value:0.0} ({a.Rating.Fit}, {a.Type.Text()})");
        output.WriteLine("Bank:");
        foreach (var b in best.Bench) output.WriteLine($"  {b.CoversPosition,-3} {b.Player.ShortName,-26} {b.Reason}");
        foreach (var n in best.Notes) output.WriteLine("  ! " + n);

        var tactic = TacticAdvisor.Advise(best);
        output.WriteLine($"\nTaktik: {tactic.Philosophy} – {tactic.PhilosophyReason}");
        output.WriteLine(tactic.Pressing); output.WriteLine(tactic.Einsatz); output.WriteLine(tactic.Fluegelspiel);
        foreach (var f in TrainingAdvisor.TeamFocus(best)) output.WriteLine($"Training: {f.Skill.Text()} – {f.Reason}");

        Assert.Equal(11, best.StartingEleven.Count);
        Assert.Equal(LineupPlanner.BenchSize, best.Bench.Count);
        Assert.Equal(20, best.StartingEleven.Select(a => a.Player.Id).Concat(best.Bench.Select(b => b.Player.Id)).Distinct().Count());
        Assert.Equal(Position.TW, best.StartingEleven.Single(a => a.Slot.Position == Position.TW).Player.MainPosition);
    }
}

public class PitchZoneTests
{
    // In-game coordinates of the lineup 4-1-4-1 with an attacking midfielder (read from the running game, 24.11.2026)
    private static readonly (int, int)[] Ingame =
        [(500, 1), (124, 227), (879, 227), (626, 227), (374, 227), (636, 418), (130, 592), (884, 609), (364, 490), (503, 665), (513, 872)];

    [Fact]
    public void Maps_ingame_coordinates_to_positions()
    {
        Model.Position[] expected = [Model.Position.TW, Model.Position.LAV, Model.Position.RAV, Model.Position.IV, Model.Position.IV,
            Model.Position.DM, Model.Position.LM, Model.Position.RM, Model.Position.ZM, Model.Position.OM, Model.Position.ST];
        Assert.Equal(expected, Ingame.Select(c => WafHelper.Core.Coach.PitchZones.PositionAt(c.Item1, c.Item2)));
    }

    [Fact]
    public void Names_formation_by_zones() =>
        Assert.Equal("4-1-3-1-1", WafHelper.Core.Coach.PitchZones.FormationName(Ingame));
}
