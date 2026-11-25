using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

/// <summary>
/// Team records: expected lineup and tactical profile of the next opponent (Preussen Dortmund 2) and the own
/// team's training state, checked against the in-game screens (save 24.11.2026, game date 06.09.2027).
/// </summary>
public class TeamSheetTests
{
    private static readonly Lazy<SaveGame?> Save =
        new(() => File.Exists(Fixtures.Oldenburg) ? SaveGameReader.Load(Fixtures.Oldenburg) : null);

    private const uint PreussenDortmund2 = (1u << 24) | 4;

    [Fact]
    public void Reads_expected_lineup_of_the_next_opponent()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var s = Save.Value;
        Assert.True(s.TeamSheets.TryGetValue(PreussenDortmund2, out var sheet));

        string[] names = ["Julek Skorupski", "Leonhard Husmann", "Konstantin Loch", "Mateo Keitel", "Ireneusz Makowski",
            "Bonifacy Sadlok", "Alvaro Oseguera", "Robin Kirchhoff", "Luca Punz", "Deniz Stenzel", "Ödül Ayden"];
        Assert.Equal(names, sheet!.Lineup.Select(id => s.Players[id].Name));

        // positions as shown in the game: TW, LAV, RAV, IV, LM, ZM, HS, RM, ST, ZM, HS → 3-4-2-1
        Position[] expected = [Position.TW, Position.LAV, Position.RAV, Position.IV, Position.LM, Position.ZM,
            Position.HS, Position.RM, Position.ST, Position.ZM, Position.HS];
        Assert.Equal(expected, sheet.LineupPositions.Select(p => PitchZones.PositionAt(p.Across, p.Depth)));
        Assert.Equal("3-4-2-1", PitchZones.FormationName(sheet.LineupPositions.Skip(1)));

        Assert.Equal(11, sheet.Bench.Count);
        Assert.Equal("Hugo Arnold", s.Players[sheet.Bench[0]].Name);
        Assert.Equal(24, sheet.Squad.Count);
        Assert.Subset(sheet.Squad.ToHashSet(), sheet.Lineup.ToHashSet());
    }

    [Fact]
    public void Reads_tactical_profile_of_the_next_opponent()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var t = Save.Value.TeamSheets[PreussenDortmund2].Tactics;
        Assert.NotNull(t);
        Assert.Equal(1, t.Philosophy); // "Spiel zerstören und direkte Pässe"
        Assert.Equal(100, t.PhilosophyLevel);
        Assert.Equal((80, 98, 76, 19), (t.Pressing, t.CounterPressing, t.Counter, t.LongShots));
        Assert.Equal((52, 13, 25, 52), (t.OffsideTrap, t.Dribbling, t.Diving, t.FreeKicks));
        Assert.Equal((35, 3, 27), (t.CornersShort, t.CornersEdge, t.CornersBox));
        Assert.Equal((99, 97, 24, 19), (t.Outnumbering, t.Outnumbered, t.AttacksCentre, t.AttacksWide));
        Assert.Equal((43, 89), (t.Crosses, t.LowCrosses));
    }

    [Fact]
    public void Reads_own_training_state()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var t = Save.Value.TeamSheets[22].Tactics;
        Assert.NotNull(t);
        Assert.Equal((52, 98, 73, 70), (t.Pressing, t.CounterPressing, t.Crosses, t.LowCrosses));
        Assert.Equal((10, 0, 48), (t.CornersShort, t.CornersEdge, t.CornersBox));
        Assert.Equal((79, 35, 37, 2, 0, 68), (t.Counter, t.LongShots, t.OffsideTrap, t.Dribbling, t.Diving, t.FreeKicks));
    }
}
