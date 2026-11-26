using System.Buffers.Binary;
using WafHelper.Core.Live;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Research tool for the game's per-player strength cache (SAVEFORMAT.md "Strength cache"). Runs only with WAF_PROBE
/// set and the game running; uses the newest real save for names and IDs.
/// WAF_PROBE=lineup                                  → starters with their pitch coordinates
/// WAF_PROBE=vsnap  WAF_PROBE_V=6.0                  → record every float/double/int×10 location holding a value
/// WAF_PROBE=vcmp   WAF_PROBE_V=5.3                  → keep the recorded locations that now hold the new value
/// WAF_PROBE=vchg   WAF_PROBE_V=5.3                  → list recorded locations that changed away from it, by new value
/// WAF_PROBE=around                                  → hex/double dump around the doubles found by vchg
/// WAF_PROBE=stride WAF_PROBE_ADDR=&lt;hex&gt;             → cache structures (id, current value, table) near an address
/// WAF_PROBE=export WAF_PROBE_OUT=&lt;file&gt;             → every cached table as CSV (format of Fixtures.StrengthTables)
/// WAF_PROBE=find   WAF_PROBE_IDS=1,2 [WAF_PROBE_PLAUSIBLE=1] → every location of these IDs with the decoded fields
/// WAF_PROBE=pattern                                 → search tables by values (edit the ranges in the code)
/// WAF_PROBE=head   WAF_PROBE_ADDR=&lt;hex&gt;             → first 32 bytes at an address
/// </summary>
public class StrengthCacheProbe(ITestOutputHelper output)
{
    private static readonly string SnapFile = Path.Combine(Path.GetTempPath(), "waf_value_probe.txt");

    [Fact]
    [Trait("Category", "Live")] // needs the running game; skip with --filter "Category!=Live"
    public void Probe()
    {
        var mode = Environment.GetEnvironmentVariable("WAF_PROBE");
        if (mode is null || !OperatingSystem.IsWindows()) return;
        var save = SaveGameReader.Load(SaveGameLocator.List().First().Path);
        using var reader = LiveGameReader.TryAttach(save.Edition)!;
        var snap = reader.Read(save);
        var byId = snap.Squad.ToDictionary(p => p.Id);
        for (var i = 0; i < 11; i++)
        {
            var p = byId[snap.LineupOrder[i]];
            output.WriteLine($"{i,2} {p.LastName,-16} {p.MainPosition} {snap.StarterPositions![i]}");
        }
        var m = reader.Memory;
        var v = double.Parse(Environment.GetEnvironmentVariable("WAF_PROBE_V") ?? "0", System.Globalization.CultureInfo.InvariantCulture);

        bool Matches(ReadOnlySpan<byte> b, char kind) => kind switch
        {
            'f' => Math.Abs(BinaryPrimitives.ReadSingleLittleEndian(b) - v) < 0.05,
            'd' => Math.Abs(BinaryPrimitives.ReadDoubleLittleEndian(b) - v) < 0.05,
            _ => BinaryPrimitives.ReadInt32LittleEndian(b) == (int)Math.Round(v * 10),
        };

        if (mode == "vsnap")
        {
            var lines = new List<string>();
            var buf = new byte[16 * 1024 * 1024];
            foreach (var (b, s, _) in m.WritableRegions())
                for (ulong o = 0; o < s; o += (ulong)buf.Length)
                {
                    var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                    for (var i = 0; i + 8 <= n; i += 4)
                    {
                        var span = buf.AsSpan(i);
                        if (Matches(span, 'f')) lines.Add($"{b + o + (ulong)i:X} f");
                        if (Matches(span, 'i')) lines.Add($"{b + o + (ulong)i:X} i");
                        if ((i & 7) == 0 && Matches(span, 'd')) lines.Add($"{b + o + (ulong)i:X} d");
                    }
                }
            File.WriteAllLines(SnapFile, lines);
            output.WriteLine($"snapshot {lines.Count} locations");
        }
        else if (mode == "vchg")
        {
            var buf = new byte[8];
            var changed = new List<(string Line, double New)>();
            foreach (var line in File.ReadAllLines(SnapFile))
            {
                var parts = line.Split(' ');
                var addr = Convert.ToUInt64(parts[0], 16);
                if (m.Read(addr, buf) != 8) continue;
                double now = parts[1][0] switch
                {
                    'f' => BinaryPrimitives.ReadSingleLittleEndian(buf),
                    'd' => BinaryPrimitives.ReadDoubleLittleEndian(buf),
                    _ => BinaryPrimitives.ReadInt32LittleEndian(buf) / 10.0,
                };
                if (Math.Abs(now - v) >= 0.05 && now is > 0.5 and < 10) changed.Add((line, now));
            }
            output.WriteLine($"changed to plausible values: {changed.Count}");
            foreach (var g in changed.GroupBy(c => $"{c.Line.Split(' ')[1]} {Math.Round(c.New, 1):0.0}").OrderByDescending(g => g.Count()).Take(30))
                output.WriteLine($"  {g.Key}: {g.Count()}  e.g. {g.First().Line} = {g.First().New:0.0000}");
            File.WriteAllLines(SnapFile + ".changed", changed.Select(c => $"{c.Line} {c.New:0.0000}"));
        }
        else if (mode == "around")
        {
            foreach (var l in File.ReadAllLines(SnapFile + ".changed").Where(l => l.Split(' ')[1] == "d"))
            {
                var addr = Convert.ToUInt64(l.Split(' ')[0], 16);
                var buf = new byte[0x200];
                m.Read(addr - 0x100, buf);
                output.WriteLine($"=== {l}  (lineup {(long)addr - (long)reader.LineupAddress:X})");
                for (var o = 0; o < buf.Length; o += 8)
                {
                    var d = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(o));
                    var f0 = BinaryPrimitives.ReadSingleLittleEndian(buf.AsSpan(o));
                    var f1 = BinaryPrimitives.ReadSingleLittleEndian(buf.AsSpan(o + 4));
                    var u0 = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o));
                    var u1 = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o + 4));
                    output.WriteLine($"{o - 0x100:+000;-000} d={(double.IsFinite(d) && Math.Abs(d) < 1e6 ? d.ToString("0.0000") : "-"),-12} u={u0},{u1} f={(Math.Abs(f0) < 1e6 ? f0.ToString("0.000") : "-")},{(Math.Abs(f1) < 1e6 ? f1.ToString("0.000") : "-")}");
                }
            }
        }
        else if (mode == "stride")
        {
            var anchor = Convert.ToUInt64(Environment.GetEnvironmentVariable("WAF_PROBE_ADDR"), 16);
            var ids = snap.Squad.Select(p => p.Id).ToHashSet();
            foreach (var p in save.Players.Values) ids.Add(p.Id);
            const int span = 0x40000;
            var buf = new byte[2 * span];
            m.Read(anchor - span, buf);
            for (var o = 0; o + 8 <= buf.Length; o += 8)
            {
                var id = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o));
                if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o + 4)) != 0 || !save.Players.TryGetValue(id, out var pl)) continue;
                // name string 8 bytes later?
                var name = System.Text.Encoding.Latin1.GetString(buf, o + 8, 8);
                if (!pl.FirstName.StartsWith(name.Split('\0')[0][..Math.Min(3, name.Split('\0')[0].Length)]) || name[0] == '\0') continue;
                var cur = o + 248 < buf.Length ? BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(o + 248)) : 0;
                var tbl = Enumerable.Range(0, 14).Select(k => o + 384 + k * 8 + 8 <= buf.Length ? BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(o + 384 + k * 8)) : double.NaN);
                output.WriteLine($"{o - span:+000000;-000000} {id,7} {pl.ShortName,-24} {pl.MainPosition,-3} cur {cur:0.00} | {string.Join(" ", tbl.Select(t => t.ToString("0.00")))}");
            }
        }
        else if (mode == "export")
        {
            var rows = new List<string>();
            var seen = new HashSet<uint>();
            var buf = new byte[16 * 1024 * 1024 + 1024];
            foreach (var (b, s) in m.HeapRegions())
                for (ulong o = 0; o < s; o += 16 * 1024 * 1024)
                {
                    var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                    for (var i = 0; i + 520 <= n && i < 16 * 1024 * 1024; i += 8)
                    {
                        var id = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i));
                        if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i + 4)) != 0 || !save.Players.TryGetValue(id, out var pl)) continue;
                        if (pl.FirstName.Length < 2 || buf[i + 8] != (byte)pl.FirstName[0] || buf[i + 9] != (byte)pl.FirstName[1]) continue;
                        var tbl = new double[14];
                        var ok = true;
                        for (var k = 0; k < 14 && ok; k++)
                        {
                            tbl[k] = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + 384 + k * 8));
                            ok = double.IsFinite(tbl[k]) && tbl[k] is >= 0 and < 25;
                        }
                        if (!ok || tbl.Max() < 0.5 || tbl[0] == 0 && tbl[1] == 0) continue;
                        var cur = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + 248));
                        if (!seen.Add(id)) continue;
                        rows.Add($"{id};{cur.ToString(System.Globalization.CultureInfo.InvariantCulture)};{string.Join(';', tbl.Select(t => t.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)))}");
                    }
                }
            var path = Environment.GetEnvironmentVariable("WAF_PROBE_OUT")!;
            File.WriteAllLines(path, rows);
            output.WriteLine($"exported {rows.Count} players -> {path}");
        }
        else if (mode == "head")
        {
            var addr = Convert.ToUInt64(Environment.GetEnvironmentVariable("WAF_PROBE_ADDR"), 16);
            var buf = new byte[32];
            m.Read(addr, buf);
            output.WriteLine($"HEAD {addr:X}: {Convert.ToHexString(buf)} = u32 {string.Join(" ", Enumerable.Range(0, 8).Select(k => BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(k * 4))))}");
        }
        else if (mode == "pattern")
        {
            // 14 consecutive doubles with RAV≈7.0, IV≈4.8, RA≈5.2 (Fritsche from the screenshots); prints what precedes
            var buf = new byte[16 * 1024 * 1024 + 1024];
            foreach (var (b, s) in m.HeapRegions())
                for (ulong o = 0; o < s; o += 16 * 1024 * 1024)
                {
                    var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                    for (var i = 400; i + 112 <= n && i < 16 * 1024 * 1024; i += 8)
                    {
                        double D(int k) => BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + k * 8));
                        if (!(D(2) is > 6.9 and < 7.05) || !(D(3) is > 4.6 and < 5.0) || !(D(11) is > 5.0 and < 5.4)) continue;
                        var tbl = string.Join(" ", Enumerable.Range(0, 14).Select(k => D(k).ToString("0.00")));
                        var ids = string.Join(" ", Enumerable.Range(0, 96).Select(k => BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i - 384 + k * 4)))
                            .Select((u, k) => (u, k)).Where(x => save.Players.ContainsKey(x.u) && x.u > 1000).Select(x => $"{x.u}@{x.k * 4 - 384}"));
                        output.WriteLine($"{b + o + (ulong)i:X} | {tbl} | ids before: {ids}");
                    }
                }
        }
        else if (mode == "find")
        {
            // every 8-aligned u64 == id, with the bytes the cache decoder looks at
            var wanted = Environment.GetEnvironmentVariable("WAF_PROBE_IDS")!.Split(',').Select(uint.Parse).ToHashSet();
            var buf = new byte[16 * 1024 * 1024 + 1024];
            foreach (var (b, s) in m.HeapRegions())
                for (ulong o = 0; o < s; o += 16 * 1024 * 1024)
                {
                    var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                    for (var i = 0; i + 520 <= n && i < 16 * 1024 * 1024; i += 4)
                    {
                        var id = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i));
                        if (!wanted.Contains(id) || BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i + 4)) != 0) continue;
                        if (Environment.GetEnvironmentVariable("WAF_PROBE_PLAUSIBLE") == "1")
                        {
                            var mv = BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + 256));
                            if (!(mv is > 0.5 and < 25)) continue;
                        }
                        var name = System.Text.Encoding.Latin1.GetString(buf, i + 8, 12).Replace('\0', '.');
                        var d = (int off) => BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + off));
                        var tbl = string.Join(" ", Enumerable.Range(0, 14).Select(k => d(384 + k * 8)).Select(x => double.IsFinite(x) && Math.Abs(x) < 100 ? x.ToString("0.00") : "-"));
                        output.WriteLine($"{b + o + (ulong)i:X} id {id} '{name}' cur {d(248):0.00} main {d(256):0.00} | {tbl}");
                    }
                }
        }
        else if (mode == "vcmp")
        {
            var keep = new List<string>();
            var buf = new byte[8];
            foreach (var line in File.ReadAllLines(SnapFile))
            {
                var parts = line.Split(' ');
                var addr = Convert.ToUInt64(parts[0], 16);
                if (m.Read(addr, buf) != 8) continue;
                if (Matches(buf, parts[1][0])) keep.Add(line);
            }
            File.WriteAllLines(SnapFile, keep);
            output.WriteLine($"remaining {keep.Count}");
            foreach (var l in keep.Take(40))
            {
                var addr = Convert.ToUInt64(l.Split(' ')[0], 16);
                m.Read(addr, buf);
                output.WriteLine($"{l} f={BinaryPrimitives.ReadSingleLittleEndian(buf):0.0000} d={BinaryPrimitives.ReadDoubleLittleEndian(buf):0.0000} i={BinaryPrimitives.ReadInt32LittleEndian(buf)} dist={(long)addr - (long)reader.LineupAddress:X}");
            }
        }
    }
}
