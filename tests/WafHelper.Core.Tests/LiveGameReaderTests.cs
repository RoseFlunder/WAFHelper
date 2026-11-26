using System.Diagnostics;
using WafHelper.Core.Live;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Runs only while the game is running (uses the newest real save, not the fixture).</summary>
public class LiveGameReaderTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")] // needs the running game; skip with --filter "Category!=Live"
    public void Reads_squad_and_lineup_from_running_game()
    {
        if (!OperatingSystem.IsWindows() || !LiveGameReader.IsAnyGameRunning()) return;
        var newest = SaveGameLocator.List().FirstOrDefault();
        if (newest is null) return;

        var baseline = GC.GetTotalMemory(true);
        var save = SaveGameReader.Load(newest.Path);
        output.WriteLine($"Speicher: vorher {baseline / 1_000_000} MB, nach Laden (nach GC) {GC.GetTotalMemory(true) / 1_000_000} MB");
        using var reader = LiveGameReader.TryAttach(save.Edition);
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

        Assert.NotNull(first.StarterPositions);
        for (var i = 0; i < 11; i++)
        {
            var (across, depth) = first.StarterPositions![i];
            var pl = byId[first.LineupOrder[i]];
            output.WriteLine($"Slot {i + 1,2}: {pl.LastName,-16} quer {across,4} tief {depth,4} -> {WafHelper.Core.Coach.PitchZones.PositionAt(across, depth)}");
        }
        Assert.InRange(first.StarterPositions![0].Depth, 0, 80); // goalkeeper on the goal line
        output.WriteLine($"Spieldatum: {first.GameDate:ddd dd.MM.yyyy} (direkt gelesen: {first.GameDateExact})");
        Assert.NotNull(first.GameDate);
        Assert.True(first.GameDateExact, "global date variable waf2024.exe+0x16FB124 not readable – game updated?");
        foreach (var p in first.Squad.Where(p => p.IsInjured(first.GameDate!.Value)))
            output.WriteLine($"verletzt: {p.ShortName} bis {p.InjuredUntil:dd.MM.yyyy}, noch {p.InjuryDaysLeft(first.GameDate!.Value)} Tag(e)");
        Assert.True(first.FullScan);
        Assert.InRange(first.LineupOrder.Count, 12, 40);
        Assert.True(first.Squad.Count >= first.LineupOrder.Count); // squad also holds players outside the lineup (e.g. injured)
        Assert.Equal(Model.Position.TW, byId[first.LineupOrder[0]].MainPosition);

        // strength cache: present once the lineup screen has been opened (own team + next opponent)
        var tables = first.StrengthTables ?? new Dictionary<uint, PositionStrengthTable>();
        output.WriteLine($"Stärketabellen: {tables.Count} Spieler (max. {reader.StrengthCopies} Kopien je Spieler)");
        foreach (var (id, t) in tables.Take(30))
        {
            var name = save.Players.TryGetValue(id, out var sp) ? $"{sp.ShortName} ({sp.MainPosition})" : id.ToString();
            output.WriteLine($"  {name,-30} aktuell {t.Current:0.00} | {string.Join(" ", t.ByPosition.Select(v => v.ToString("0.0")))}");
        }

        for (var i = 0; i < 11 && first.StarterPositions is { } spots; i++)
        {
            var id = first.LineupOrder[i];
            if (!tables.TryGetValue(id, out var t)) continue;
            var pos = WafHelper.Core.Coach.PitchZones.PositionAt(spots[i].Across, spots[i].Depth);
            output.WriteLine($"Standort {byId[id].LastName,-16} {spots[i]} -> {pos,-3} ideal {t[pos]:0.00} aktuell {t.Current:0.00} Verlust {t[pos] - t.Current:+0.00;-0.00}");
        }

        var goals = first.TrainingGoals ?? new Dictionary<uint, Save.CurrentTrainingGoal>();
        output.WriteLine($"Trainingsziele: {goals.Count} Spieler");
        foreach (var (id, g) in goals)
            output.WriteLine($"  Ziel {byId.GetValueOrDefault(id)?.ShortName ?? id.ToString(),-24} {g.Skill.Text(),-18} {g.Progress,3} %  ({g.Date:dd.MM.yyyy})");
        Assert.True(goals.Count >= 11, "training table not found in RAM");

        var entry = new byte[LiveGameReader.StrengthSize];
        foreach (var (id, addrs) in reader.StrengthCandidates.Where(kv => kv.Value.Count > 1))
        {
            var main = save.Players[id].MainPosition;
            var copies = addrs.OrderBy(a => a).Select(a =>
            {
                reader.Memory.Read(a, entry);
                var t = LiveGameReader.DecodeStrength(entry, main);
                return $"{a:X}: {(t is null ? "-" : $"{t.Current:0.00}/{t[main]:0.00} [{string.Join(" ", t.ByPosition.Select(v => v.ToString("0.0")))}]")}";
            });
            output.WriteLine($"Kopien {save.Players[id].LastName,-14} {string.Join(" || ", copies)}");
        }

        // strength per squad player: save record vs. live record vs. game table (what the app shows)
        var ev = new WafHelper.Core.Coach.PlayerEvaluator { GameTables = tables };
        var model = new WafHelper.Core.Coach.PlayerEvaluator();
        foreach (var p in first.Squad.OrderBy(p => p.MainPosition))
        {
            var saved = save.Players.GetValueOrDefault(p.Id);
            output.WriteLine($"STÄ {p.ShortName,-24} {p.MainPosition,-3} save L{saved?.Level} live L{p.Level} prog {p.LevelProgress,3} " +
                             $"model {model.EstimatedStrength(p):0.00} table {(tables.TryGetValue(p.Id, out var t) ? t[p.MainPosition].ToString("0.00") : "-"),5} " +
                             $"spot {(t is null ? "-" : t.Current.ToString("0.00"))} app {ev.EstimatedStrength(p):0.00} form {p.Form} fit {p.Fitness} sat {p.Satisfaction}");
        }
        output.WriteLine($"save file: {newest.Path} ({File.GetLastWriteTime(newest.Path):dd.MM. HH:mm}), save date {save.GameDate:dd.MM.yyyy}, live date {first.GameDate:dd.MM.yyyy}");

        var afterScan = GC.GetTotalMemory(true);
        output.WriteLine($"Speicher nach Laden + Vollscan (nach GC): {afterScan / 1_000_000} MB");

        var second = reader.Read(save);
        output.WriteLine($"Aktualisierung {second.Duration.TotalMilliseconds:0} ms (Vollscan: {second.FullScan})");
        Assert.False(second.FullScan);
        Assert.Equal(first.LineupOrder, second.LineupOrder);
    }
}
