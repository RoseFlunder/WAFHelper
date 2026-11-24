using System.Diagnostics;
using WafHelper.Core.Live;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Runs only while We Are Football 2024 is running (uses the newest real save, not the fixture).</summary>
public class LiveGameReaderTests(ITestOutputHelper output)
{
    [Fact]
    public void Reads_squad_and_lineup_from_running_game()
    {
        if (!OperatingSystem.IsWindows() || Process.GetProcessesByName(LiveGameReader.ProcessName).Length == 0) return;
        var newest = SaveGameLocator.List().FirstOrDefault();
        if (newest is null) return;

        var save = SaveGameReader.Load(newest.Path);
        using var reader = LiveGameReader.TryAttach();
        Assert.NotNull(reader);

        var first = reader.Read(save);
        output.WriteLine($"Vollscan {first.Duration.TotalMilliseconds:0} ms, {first.LineupOrder.Count} IDs, {first.Squad.Count} Datensätze");
        var byId = first.Squad.ToDictionary(p => p.Id);
        for (var i = 0; i < first.LineupOrder.Count; i++)
        {
            var id = first.LineupOrder[i];
            var label = i < 11 ? $"{i + 1,2}" : i < 20 ? $"B{i - 10}" : "  ";
            output.WriteLine(byId.TryGetValue(id, out var p)
                ? $"{label} {p.ShortName,-26} {p.MainPosition,-3} Stufe {p.Level} Form {p.Form} Kond {p.Condition} Frische {p.Freshness} Fit {p.Fitness}"
                : $"{label} {id} (kein Datensatz gefunden)");
        }

        Assert.True(first.FullScan);
        Assert.InRange(first.LineupOrder.Count, 16, 40);
        Assert.Equal(first.LineupOrder.Count, first.Squad.Count);
        Assert.Equal(Model.Position.TW, byId[first.LineupOrder[0]].MainPosition);

        var second = reader.Read(save);
        output.WriteLine($"Aktualisierung {second.Duration.TotalMilliseconds:0} ms (Vollscan: {second.FullScan})");
        Assert.False(second.FullScan);
        Assert.Equal(first.LineupOrder, second.LineupOrder);
    }
}
