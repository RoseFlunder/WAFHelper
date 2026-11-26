using System.Diagnostics;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

public class PerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public void Load_stages_timing()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return;
        var sw = Stopwatch.StartNew();
        void Lap(string what) { output.WriteLine($"{what,-20} {sw.ElapsedMilliseconds,6} ms"); sw.Restart(); }

        var raw = File.ReadAllBytes(Fixtures.Oldenburg); Lap("read");
        var data = SaveGameReader.Decompress(raw); Lap("decompress");
        var (start, n) = SaveGameReader.FindPlayerBlock(data); Lap("player block");
        var (first, last) = SaveGameReader.FindNamePools(data, start + n * RecordLayout.SaveRecordSize); Lap("name pools");
        output.WriteLine($"  player block ends at {start + n * RecordLayout.SaveRecordSize:X}, data {data.Length:X}, {first.Count} + {last.Count} names");
        var ids = new List<uint>(n);
        for (var k = 0; k < n; k++)
            ids.Add(RecordLayout.Decode(data.AsSpan(start + k * RecordLayout.SaveRecordSize, RecordLayout.SaveRecordSize), first, last).Id);
        Lap("decode players");
        var squad = SquadLocator.Find(data, ids, (start, start + n * RecordLayout.SaveRecordSize)); Lap("squad (locator)");
        Assert.NotEmpty(squad);

        // the own team record holds the same squad (the loader uses it and falls back to the locator)
        var known = ids.ToHashSet();
        var s = Fixtures.OldenburgSave.Value!;
        var sheet = TeamSheet.Read(data, s.OwnTeam, known.Contains); Lap("squad (team record)");
        Assert.NotNull(sheet);
        Assert.Equal(squad.ToHashSet(), sheet.Squad.ToHashSet());

        Span<byte> pattern = stackalloc byte[12];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(pattern, s.OwnTeam);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(pattern[8..], s.OwnTeam);
        var hits = 0;
        for (var from = 0; ;)
        {
            var i = data.AsSpan(from).IndexOf(pattern);
            if (i < 0) break;
            hits++;
            from += i + 1;
        }
        Lap($"pattern hits {hits}");
        foreach (var team in s.TeamSheets.Keys)
        {
            TeamSheet.Read(data, team, known.Contains);
            Lap($"sheet {team:X8}");
        }

        var dates = new GameDateEstimator();
        for (var align = 0; align < 4; align++)
            dates.AddWords(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(data.AsSpan(align, (data.Length - align) / 4 * 4)));
        Lap("date estimator");
        ClubDirectory.Read(data, s.Edition.ClubNames); Lap("club names");
        FixtureReader.ForTeam(data, s.OwnTeam, s.GameDate!.Value.AddDays(-60), s.GameDate!.Value.AddDays(400)); Lap("fixtures");
        TrainingTable.Read(data, s.Squad.Select(p => p.Id).ToList()); Lap("training table");
        ContractReader.Read(data, s.Squad.Select(p => p.Id).ToList(), s.OwnTeam, out var area); Lap("contracts");
        var clubs = s.LeagueContracts.Select(c => c.Club).ToHashSet();
        ContractReader.ReadMarket(data, clubs, s.Players, area); Lap("league contracts");
        data = null!; raw = null!;
        var before = GC.GetTotalMemory(true);
        var again = SaveGameReader.Load(Fixtures.Oldenburg); Lap("full load");
        var peak = GC.GetTotalMemory(false);
        var kept = GC.GetTotalMemory(true);
        output.WriteLine($"  managed memory: before {before / 1_000_000} MB, right after load {peak / 1_000_000} MB, after GC {kept / 1_000_000} MB (save object ≈ {(kept - before) / 1_000_000} MB)");
        GC.KeepAlive(again);
        Assert.True(kept - before < 300_000_000, "a loaded save should not keep the raw data alive");
    }
}
