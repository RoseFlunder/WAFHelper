using WafHelper.Core.Games;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

public class GameEditionTests
{
    [Fact]
    public void Detects_release_from_save_folder()
    {
        var path = Path.Combine("C:", "Users", "x", "Saved Games", "We Are Football", "saves_waf2024", "Oldenburg.bin");
        Assert.Same(GameEditions.Waf2024, GameEditions.FromSavePath(path));
        Assert.Null(GameEditions.FromSavePath(Path.Combine("C:", "temp", "Oldenburg.bin")));
        Assert.Same(GameEditions.Waf2024, GameEditions.ById("WAF2024"));
        Assert.Contains(GameEditions.Default, GameEditions.All);
    }

    [Fact]
    public void Editions_are_unique()
    {
        Assert.Equal(GameEditions.All.Count, GameEditions.All.Select(e => e.Id).Distinct().Count());
        Assert.Equal(GameEditions.All.Count, GameEditions.All.Select(e => e.ProcessName).Distinct().Count());
        Assert.Equal(GameEditions.All.Count, GameEditions.All.Select(e => e.SaveFolderName).Distinct().Count());
    }

    [Fact]
    public void Reads_format_version_and_game_date_from_header()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return; // Spielstand nicht vorhanden
        var save = SaveGameReader.Load(Fixtures.Oldenburg);
        Assert.Same(GameEditions.Waf2024, save.Edition); // fixture is outside the save folder → default release
        Assert.Equal(316, save.FormatVersion);
        Assert.Equal(32141, save.FormatBuild);
        Assert.Equal(new DateOnly(2027, 9, 6), save.GameDate); // the in-game date when the fixture was saved
    }
}
