using System.Text;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Research tool for freshness recovery (SAVEFORMAT.md "Fatigue"). Runs only with WAF_PROBE=fresh.
/// Reads every save of the current career (autosaves and manual saves, sorted by game date) and writes the squad's
/// condition and the fatigue bytes 42–55 (byte 50 = 46 + 47 + 48, Frische = 100 − byte 50) per save, plus the own
/// matches around each date, to WAF_PROBE_OUT (default: %TEMP%\fresh.csv).
/// Optional: WAF_SAVE_GLOB (default "*.bin") to pick the files.
/// </summary>
public class FreshnessProbe(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")]
    public void Probe()
    {
        if (Environment.GetEnvironmentVariable("WAF_PROBE") != "fresh") return;
        var folder = SaveGameLocator.DefaultSaveFolder;
        var glob = Environment.GetEnvironmentVariable("WAF_SAVE_GLOB") ?? "*.bin";
        var outFile = Environment.GetEnvironmentVariable("WAF_PROBE_OUT") ?? Path.Combine(Path.GetTempPath(), "fresh.csv");

        var newest = SaveGameReader.Load(SaveGameLocator.List(folder).First().Path);
        var club = newest.OwnTeam;
        var squadIds = newest.Squad.Select(p => p.Id).ToHashSet();

        var rows = new List<(DateOnly Date, string Line)>();
        var matches = new SortedSet<DateOnly>();
        foreach (var file in Directory.EnumerateFiles(folder, glob))
        {
            SaveGame save;
            try { save = SaveGameReader.Load(file); }
            catch (Exception e) { output.WriteLine($"skip {Path.GetFileName(file)}: {e.Message}"); continue; }
            if (save.OwnTeam != club || save.GameDate is not { } date) { output.WriteLine($"skip {Path.GetFileName(file)}: other career"); continue; }
            foreach (var f in save.Fixtures.Where(f => f.Involves(club))) matches.Add(f.Date);

            var data = SaveGameReader.Decompress(File.ReadAllBytes(file));
            var (start, count) = SaveGameReader.FindPlayerBlock(data);
            for (var k = 0; k < count; k++)
            {
                var rec = data.AsSpan(start + k * Core.Save.RecordLayout.SaveRecordSize, Core.Save.RecordLayout.SaveRecordSize).ToArray();
                var id = BitConverter.ToUInt32(rec);
                if (!squadIds.Contains(id) || !save.Players.TryGetValue(id, out var p)) continue;
                var bytes = string.Join(";", Enumerable.Range(42, 14).Select(i => rec[i]));
                rows.Add((date, $"{date:yyyy-MM-dd};{Path.GetFileName(file)};{id};{p.LastName};{p.MainPosition};{p.Condition};{p.Freshness};{bytes}"));
            }
            output.WriteLine($"{Path.GetFileName(file)}: {date}");
        }

        var sb = new StringBuilder("date;file;id;name;pos;cond;fresh;" + string.Join(";", Enumerable.Range(42, 14).Select(i => $"b{i}")) + "\n");
        foreach (var r in rows.OrderBy(r => r.Date).ThenBy(r => r.Line)) sb.Append(r.Line).Append('\n');
        sb.Append("# own matches: ").Append(string.Join(", ", matches.Select(d => d.ToString("yyyy-MM-dd")))).Append('\n');
        File.WriteAllText(outFile, sb.ToString());
        output.WriteLine($"{rows.Count} rows → {outFile}");
    }
}
