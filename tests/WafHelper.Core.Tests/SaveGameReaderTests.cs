using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

/// <summary>
/// Integration tests against the real save game "Oldenburg2.bin" (24.11.2026).
/// Expected values come from in-game screenshots. Skipped when the file is not present.
/// </summary>
public class SaveGameReaderTests
{
    private static readonly string SavePath = Fixtures.Oldenburg;
    private static readonly Lazy<SaveGame?> Save = new(() => File.Exists(SavePath) ? SaveGameReader.Load(SavePath) : null);

    [Fact]
    public void Decodes_Bluhm_like_ingame_profile()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var p = Save.Value!.Players[43104];
        Assert.Equal("Dominik Bluhm", p.Name);
        Assert.Equal(new DateOnly(2005, 6, 3), p.BirthDate);
        Assert.Equal(175, p.HeightCm);
        Assert.Equal(Position.LAV, p.MainPosition);
        Assert.Equal([Position.LM], p.SecondaryPositions);
        Assert.Equal(7, p.Level);
        Assert.Equal(9, p.Form);
        Assert.Equal(97, p.Condition);
        Assert.Equal(74, p.Freshness);
        Assert.Equal(71, p.Fitness);
        Assert.Equal(263, p.LevelProgress);
        Assert.Equal([0, 4, 0, 2, 0, 0], p.Character);
    }

    [Theory]
    [InlineData(39353u, 8, 94)]  // Ewers
    [InlineData(39345u, 9, 74)]  // Fritsche
    [InlineData(41177u, 8, 60)]  // Roßmann
    [InlineData(39362u, 8, 67)]  // Ilić
    [InlineData(39351u, 7, 89)]  // Lühr
    public void Form_and_fitness_match_squad_screen(uint id, int form, int fit)
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var p = Save.Value!.Players[id];
        Assert.Equal(form, p.Form);
        Assert.Equal(fit, p.Fitness);
    }

    [Fact]
    public void Finds_current_squad_and_header()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var s = Save.Value!;
        Assert.Equal("Oldenburg", s.ClubName);
        Assert.Equal("Max Trainer", s.ManagerName); // anonymised fixture
        uint[] expected = [39353, 43104, 39345, 41177, 39344, 39341, 37620, 39346, 43168, 39362, 39350, 39355,
                           430508, 39493, 42660, 38382, 39352, 39363, 39351, 430505, 39356, 519128, 519129, 21213];
        Assert.Equal(expected.Order(), s.Squad.Select(p => p.Id).Order());
    }

    [Fact]
    public void Estimates_game_date_and_injuries()
    {
        if (Save.Value is null) return; // Spielstand nicht vorhanden
        var s = Save.Value!;
        Assert.NotNull(s.GameDate);
        // the fixture was saved during the 2027/28 season preparation/early season
        Assert.InRange(s.GameDate!.Value, new DateOnly(2027, 6, 1), new DateOnly(2027, 9, 6));
        // Brunner was injured until 06.09.2027 (long-term injury, still injured at save time)
        var brunner = s.Players[21213];
        Assert.Equal(new DateOnly(2027, 9, 6), brunner.InjuredUntil);
        Assert.True(brunner.IsInjured(s.GameDate!.Value));
        // fit regulars are not injured
        Assert.False(s.Players[39353].IsInjured(s.GameDate!.Value)); // Ewers
    }
}
