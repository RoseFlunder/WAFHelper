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
        var ids = new List<uint>(n);
        for (var k = 0; k < n; k++)
            ids.Add(RecordLayout.Decode(data.AsSpan(start + k * RecordLayout.SaveRecordSize, RecordLayout.SaveRecordSize), first, last).Id);
        Lap("decode players");
        var squad = SquadLocator.Find(data, ids, (start, start + n * RecordLayout.SaveRecordSize)); Lap("squad");
        Assert.NotEmpty(squad);
    }
}
