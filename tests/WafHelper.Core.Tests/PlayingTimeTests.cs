using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Unhappy players get minutes off the bench instead of dropping out of the matchday squad.</summary>
public class PlayingTimeTests(ITestOutputHelper output)
{
    private static readonly Lazy<SaveGame?> Save =
        new(() => File.Exists(Fixtures.Oldenburg) ? SaveGameReader.Load(Fixtures.Oldenburg) : null);

    [Fact]
    public void Unhappy_reserve_moves_onto_the_bench()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var planner = new LineupPlanner(new PlayerEvaluator());
        var squad = Save.Value.Squad.ToList();
        var formation = planner.PlanAll(squad)[0].Formation;
        var before = planner.Plan(formation, squad);
        var inSquad = before.StartingEleven.Select(a => a.Player.Id).Concat(before.Bench.Select(b => b.Player.Id)).ToHashSet();

        // the best outfield reserve outside the 20
        var ev = new PlayerEvaluator();
        var reserve = squad.Where(p => !inSquad.Contains(p.Id) && p.MainPosition != Position.TW)
            .OrderByDescending(p => ev.Rate(p, p.MainPosition).Value).First();
        output.WriteLine($"Reserve: {reserve.ShortName} ({reserve.Satisfaction})");

        var unhappy = reserve.WithSatisfaction(Satisfaction.Unzufrieden);
        var after = planner.Plan(formation, squad.Select(p => p.Id == reserve.Id ? unhappy : p).ToList());
        foreach (var b in after.Bench) output.WriteLine($"  {b.Player.ShortName,-24} {b.Reason}");
        foreach (var n in after.Notes) output.WriteLine("  ! " + n);

        var pick = Assert.Single(after.Bench, b => b.Player.Id == reserve.Id);
        Assert.Contains(unhappy.Satisfaction.Text(), pick.Reason);
        Assert.Contains(after.Notes, n => n.Contains(reserve.ShortName));
    }

    [Fact]
    public void Goalkeepers_and_happy_players_need_no_extra_minutes()
    {
        Assert.Equal(0, LineupPlanner.MinutesNeed(new Player { Id = 1, FirstName = "A", LastName = "B", MainPosition = Position.TW }
            .WithSatisfaction(Satisfaction.WillWeg)));
        Assert.Equal(0, LineupPlanner.MinutesNeed(new Player { Id = 2, FirstName = "C", LastName = "D", MainPosition = Position.ZM }
            .WithSatisfaction(Satisfaction.Gluecklich)));
        Assert.True(LineupPlanner.MinutesNeed(new Player { Id = 3, FirstName = "E", LastName = "F", MainPosition = Position.ZM }
            .WithSatisfaction(Satisfaction.WillWeg)) > 0);
    }
}
