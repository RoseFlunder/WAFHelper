using WafHelper.Core.Live;
using WafHelper.Core.Save;
using Xunit;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

public class SuspensionTests(ITestOutputHelper output)
{
    /// <summary>Ilić's entry after his red card (save of 22.11.2027): player 39362, club 22, 2 games.</summary>
    private static readonly byte[] IlicEntry = Convert.FromHexString("C2990000" + "16000000" + "02010000" + "0200002B");

    [Fact]
    public void Decodes_a_ban_entry_of_the_own_club()
    {
        Assert.Equal(16, IlicEntry.Length);
        Assert.Equal(2, Suspensions.Decode(IlicEntry, 22));
        Assert.Null(Suspensions.Decode(IlicEntry, 23));                 // another club
        var date = (byte[])IlicEntry.Clone();
        date[10] = 0x25;                                                // a Julian day there: some other list
        Assert.Null(Suspensions.Decode(date, 22));
    }

    [Fact]
    public void Finds_entries_at_any_offset_of_the_save()
    {
        var data = new byte[1000];
        Random.Shared.NextBytes(data);
        IlicEntry.CopyTo(data, 517);                                    // packed: odd offset
        var found = Suspensions.Find(data, new HashSet<uint> { 39362, 39363 }, 22);
        Assert.Equal(new Dictionary<uint, int> { [39362] = 2 }, found);
    }

    [Fact]
    public void Fixture_squad_has_no_suspensions()
    {
        if (Fixtures.OldenburgSave.Value is not { } save) return;
        Assert.All(save.Squad, p => Assert.Equal(0, p.SuspendedGames));
    }

    /// <summary>The user's save after Ilić's red card (not a fixture: skips when the file is not there).</summary>
    [Fact]
    [Trait("Category", "Live")]
    public void Current_save_and_game_show_Ilic_suspended()
    {
        var path = Path.Combine(SaveGameLocator.DefaultSaveFolder, "Oldenburg2.bin");
        if (!File.Exists(path)) return;
        var save = SaveGameReader.Load(path);
        if (save.GameDate != new DateOnly(2027, 11, 22)) return;       // overwritten since
        var suspended = save.Squad.Where(p => p.IsSuspended).ToList();
        foreach (var p in suspended) output.WriteLine($"save: {p.Name} {p.SuspendedGames}");
        Assert.Equal(["Ilić"], suspended.Select(p => p.LastName));
        Assert.Equal(2, suspended[0].SuspendedGames);

        using var reader = LiveGameReader.TryAttach(save.Edition);
        if (reader is null) return;
        var live = reader.Read(save).Squad.Where(p => p.IsSuspended).ToList();
        foreach (var p in live) output.WriteLine($"live: {p.Name} {p.SuspendedGames}");
        Assert.Contains(live, p => p.LastName == "Ilić" && p.SuspendedGames > 0);
    }
}
