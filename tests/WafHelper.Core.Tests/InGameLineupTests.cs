using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// The lineup set in the game as a proposal: from the own team record of the fixture save (same coordinates as the
/// live lineup), with spot losses from game tables, and the tactics tab built for it.
/// </summary>
public class InGameLineupTests(ITestOutputHelper output)
{
    private static (Save.SaveGame Save, Save.TeamSheet Sheet)? Setup() =>
        Fixtures.OldenburgSave.Value is { } s && s.TeamSheets.TryGetValue(s.OwnTeam, out var sheet) && sheet.Lineup.Count == 11
            ? (s, sheet) : null;

    [Fact]
    public void Builds_the_saved_lineup_at_its_coordinates()
    {
        if (Setup() is not var (s, sheet)) return;
        var p = InGameLineup.Build(s.Squad, sheet.Lineup, sheet.LineupPositions, sheet.Bench, new PlayerEvaluator());
        Assert.NotNull(p);
        output.WriteLine($"{p.Formation.Name}: " + string.Join(", ", p.StartingEleven.Select(a => $"{a.Player.LastName} {a.Slot.Position}")));
        Assert.Equal(11, p.StartingEleven.Count);
        Assert.Equal(Position.TW, p.StartingEleven[0].Slot.Position);
        Assert.Equal(sheet.Lineup, p.StartingEleven.Select(a => a.Player.Id));
        Assert.DoesNotContain(p.Bench, b => sheet.Lineup.Contains(b.Player.Id));
        Assert.Equal(11, p.TypeCounts.Values.Sum());
        Assert.Empty(p.Notes); // no game tables → no spot notes
    }

    [Fact]
    public void Rates_a_starter_at_his_current_spot()
    {
        if (Setup() is not var (s, sheet)) return;
        var ev = new PlayerEvaluator();
        var plain = InGameLineup.Build(s.Squad, sheet.Lineup, sheet.LineupPositions, sheet.Bench, ev)!;
        var striker = plain.StartingEleven.Last();
        var pos = striker.Slot.Position;
        var ideal = ev.StrengthOn(striker.Player, pos);
        // game table: ideal value on his position, 0.7 lower at his current spot (Božić ST 6.7 → 6.0)
        var values = PositionStrengthTable.Order.Select(x => x == pos ? ideal : 0.3).ToArray();
        ev.GameTables = new Dictionary<uint, PositionStrengthTable> { [striker.Player.Id] = new(ideal - 0.7, values) };

        var live = InGameLineup.Build(s.Squad, sheet.Lineup, sheet.LineupPositions, sheet.Bench, ev)!;
        var r = live.StartingEleven.Last().Rating;
        Assert.Equal(0.7, r.SpotPenalty, 9);
        Assert.Equal(plain.StartingEleven.Last().Rating.Value - 0.7, r.Value, 9);
        // what the game shows on its lineup screen: the value at the spot, without form, fitness and satisfaction
        Assert.Equal(ideal - 0.7, r.Strength, 9);
        Assert.Equal(r.Value - r.FormEffect + r.FitnessPenalty - r.SatisfactionEffect, r.Strength, 9);
        Assert.Contains(live.Notes, n => n.Contains(striker.Player.LastName));
    }

    [Fact]
    public void Tactics_types_and_tasks_work_for_the_in_game_lineup()
    {
        if (Setup() is not var (s, sheet) || s.GameDate is not { } today) return;
        var ev = new PlayerEvaluator();
        var p = InGameLineup.Build(s.Squad, sheet.Lineup, sheet.LineupPositions, sheet.Bench, ev)!;
        var match = OpponentAnalysis.Build(s, today, ev, p);
        var tactic = TacticAdvisor.Advise(p, match);
        var settings = TacticSettingsAdvisor.Advise(p, match, tactic.GamePhilosophy ?? 5, 90, ev);
        var tasks = TaskAdvisor.Advise(p, today);
        output.WriteLine($"{tactic.Philosophy} · lanes {string.Join(" ", settings.Lanes.Select(l => l.Percent))} · captain {tasks[0].Player.ShortName}");
        Assert.False(string.IsNullOrEmpty(tactic.Philosophy));
        Assert.Equal(5, settings.Lanes.Count);
        Assert.Equal(Enum.GetValues<TeamTask>().Length, tasks.Count);
        Assert.All(tasks, t => Assert.Contains(t.Player.Id, sheet.Lineup));
    }

    [Fact]
    public void Incomplete_lineup_gives_null()
    {
        if (Setup() is not var (s, sheet)) return;
        Assert.Null(InGameLineup.Build(s.Squad, sheet.Lineup.Take(10).ToList(), sheet.LineupPositions, sheet.Bench, new PlayerEvaluator()));
        Assert.Null(InGameLineup.Build(s.Squad, [.. sheet.Lineup.Take(10), 999_999_999u], sheet.LineupPositions, sheet.Bench, new PlayerEvaluator()));
    }
}
