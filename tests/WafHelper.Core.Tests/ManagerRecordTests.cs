using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>The manager's person record (languages from the game's manager profile: Deutsch, Englisch, Französisch).</summary>
public class ManagerRecordTests(ITestOutputHelper output)
{
    [Fact]
    public void Fixture_manager_record()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        output.WriteLine($"header name '{s.ManagerName}' → {s.Manager}");
        if (s.Manager is null) return; // the fixture's header name is anonymised; see the real-save probe below
        Assert.Equal(43, s.Manager.Nationality);
        Assert.Equal([1, 2, 4], s.Manager.Languages);
    }

    [Fact]
    [Trait("Category", "Live")] // needs the user's real save
    public void Real_save_manager_speaks_german_english_french()
    {
        var file = SaveGameLocator.List().FirstOrDefault()?.Path;
        if (file is null) return;
        var s = SaveGameReader.Load(file);
        output.WriteLine($"{s.ManagerName} → {s.Manager}");
        Assert.NotNull(s.Manager);
        Assert.Equal(43, s.Manager.Nationality);
        Assert.Equal([1, 2, 4], s.Manager.Languages);
    }
}
