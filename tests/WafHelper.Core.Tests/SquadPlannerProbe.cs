using System.Globalization;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Research tool for the Kaderplaner (SAVEFORMAT.md "Club roster", "Market value history"). Runs only with WAF_PROBE set.
/// WAF_PROBE=kader [WAF_SAVE=&lt;file&gt;] [WAF_PROBE_OUT=&lt;csv&gt;] → squad attributes and contracts as CSV (newest save)
/// WAF_PROBE=mv      → market value history records of a few squad players in the running game
/// WAF_PROBE=mvnear  → offsets near a player ID holding his current market value (squad screen open in the game)
/// WAF_PROBE=rec     → the RAM-only tail (bytes 353..415) of the squad's live player records
/// </summary>
public class SquadPlannerProbe(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Live")]
    public void Probe()
    {
        var mode = Environment.GetEnvironmentVariable("WAF_PROBE");
        if (mode is not ("kader" or "mv" or "mvnear" or "rec" or "lang")) return;
        if (mode == "lang") { LanguageWindows(); return; }
        if (mode == "rec") { RecordTail(); return; }
        if (mode == "mvnear") { NearValues(); return; }
        if (mode == "mv") { LiveMarketValues(); return; }
        var save = SaveGameReader.Load(Environment.GetEnvironmentVariable("WAF_SAVE") ?? SaveGameLocator.List().First().Path);
        var today = save.GameDate!.Value;
        var outFile = Environment.GetEnvironmentVariable("WAF_PROBE_OUT") ?? Path.Combine(Path.GetTempPath(), "kader.csv");
        using var w = new StreamWriter(outFile);
        w.WriteLine("id;last;first;level;max;talent;age;birth;pos;end;salary;form;exp;swag");
        foreach (var p in save.Squad)
        {
            var c = save.Contracts.GetValueOrDefault(p.Id);
            w.WriteLine(string.Join(";", p.Id, p.LastName, p.FirstName, p.Level, p.MaxLevel, p.Talent,
                ((today.DayNumber - p.BirthDate!.Value.DayNumber) / 365.25).ToString("0.00", CultureInfo.InvariantCulture),
                p.BirthDate, p.MainPosition, c?.End, c?.Salary, p.Form, p.Experience, 0));
        }
        output.WriteLine($"{today} {save.Squad.Count} → {outFile}");
    }

    /// <summary>Windows around a player ID in RAM that hold language IDs 13 and 1 together with a 100 % value.</summary>
    private void LanguageWindows()
    {
        var save = SaveGameReader.Load(SaveGameLocator.List().First().Path);
        using var reader = WafHelper.Core.Live.LiveGameReader.TryAttach(save.Edition)!;
        var m = reader.Memory;
        var id = uint.Parse(Environment.GetEnvironmentVariable("WAF_PROBE_IDS") ?? "39362");
        var buf = new byte[16 * 1024 * 1024];
        const int W = 256;
        var shown = 0;
        foreach (var (b, s, _) in m.WritableRegions())
            for (ulong o = 0; o < s; o += (ulong)buf.Length - 2 * W)
            {
                var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                for (var i = W; i + W <= n; i += 4)
                {
                    if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i)) != id) continue;
                    var win = buf.AsSpan(i - W, 2 * W);
                    // WAF_PROBE_PCT: a distinctive learning progress (David Junge: Dänisch 45 %)
                    var pct = double.Parse(Environment.GetEnvironmentVariable("WAF_PROBE_PCT") ?? "45", System.Globalization.CultureInfo.InvariantCulture);
                    var hit = win.IndexOf(BitConverter.GetBytes(pct)) >= 0 || win.IndexOf(BitConverter.GetBytes((float)pct)) >= 0
                              || win.IndexOf(BitConverter.GetBytes(pct / 100)) >= 0 || win.IndexOf(BitConverter.GetBytes((float)(pct / 100))) >= 0
                              || win.IndexOf((ReadOnlySpan<byte>)[6, (byte)pct]) >= 0 || win.IndexOf((ReadOnlySpan<byte>)[(byte)pct, 0, 0, 0, 6, 0, 0, 0]) >= 0
                              || win.IndexOf((ReadOnlySpan<byte>)[6, 0, 0, 0, (byte)pct, 0, 0, 0]) >= 0;
                    if (!hit || shown++ > 40) continue;
                    output.WriteLine($"{b + o + (ulong)i:X}");
                    for (var r = -64; r < 128; r += 32) output.WriteLine($"  {r,4} {Convert.ToHexString(buf.AsSpan(i + r, 32))}");
                }
            }
        output.WriteLine($"shown {shown}");
    }

    /// <summary>Doubles in the RAM-only tail (bytes 353..415) of the squad's live player records.</summary>
    private void RecordTail()
    {
        var save = SaveGameReader.Load(SaveGameLocator.List().First().Path);
        using var reader = WafHelper.Core.Live.LiveGameReader.TryAttach(save.Edition)!;
        var m = reader.Memory;
        var extra = (Environment.GetEnvironmentVariable("WAF_PROBE_IDS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse);
        var want = save.Squad.Select(p => p.Id).Concat(extra).ToHashSet();
        var buf = new byte[16 * 1024 * 1024];
        foreach (var (b, s, _) in m.WritableRegions())
            for (ulong o = 0; o < s; o += (ulong)buf.Length - 512)
            {
                var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                for (var i = 0; i + 416 <= n; i += 16)
                {
                    var id = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(i));
                    if (id > uint.MaxValue || !want.Contains((uint)id)) continue;
                    if (System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(i + 8)) != save.NameBlocks.GetValueOrDefault((uint)id)) continue;
                    var p = save.Players[(uint)id];
                    var sb = new System.Text.StringBuilder($"{p.LastName,-16} L{p.Level} ");
                    for (var k = 352; k + 8 <= 416; k += 8)
                        sb.Append($"{k}:{System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + k)):G6} ");
                    sb.Append(" | ").Append(Convert.ToHexString(buf.AsSpan(i + 353, 63)));
                    output.WriteLine(sb.ToString());
                }
            }
    }

    /// <summary>Offsets (relative to a u32 player ID) holding that player's current market value as double/float/int.</summary>
    private void NearValues()
    {
        var save = SaveGameReader.Load(SaveGameLocator.List().First().Path);
        using var reader = WafHelper.Core.Live.LiveGameReader.TryAttach(save.Edition)!;
        var m = reader.Memory;
        var mv = new Dictionary<uint, double> { [43168] = 1_500_000, [39355] = 440_000, [39353] = 160_000, [519128] = 19_000, [39345] = 1_400_000, [38382] = 900_000, [39352] = 140_000 };
        var hits = new Dictionary<string, HashSet<uint>>();
        var buf = new byte[16 * 1024 * 1024];
        const int W = 2048;
        foreach (var (b, s, _) in m.WritableRegions())
            for (ulong o = 0; o < s; o += (ulong)buf.Length - 2 * W)
            {
                var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                var span = buf.AsSpan(0, n);
                for (var i = W; i + W <= n; i += 4)
                {
                    var id = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span[i..]);
                    if (!mv.TryGetValue(id, out var v)) continue;
                    for (var d = -W; d < W - 8; d += 4)
                    {
                        var q = span[(i + d)..];
                        string? kind = null;
                        if (System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(q) == v) kind = "d";
                        else if (System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(q) == (float)v) kind = "f";
                        else if (System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(q) == (int)v) kind = "i";
                        else if (System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(q) == (int)(v / 1000)) kind = "k";
                        if (kind is null) continue;
                        var key = $"{kind}{d:+0;-0}";
                        if (!hits.TryGetValue(key, out var set)) hits[key] = set = [];
                        set.Add(id);
                    }
                }
            }
        foreach (var (k, set) in hits.OrderByDescending(h => h.Value.Count).Take(30))
            output.WriteLine($"{k,8} {set.Count} {string.Join(",", set)}");
    }

    /// <summary>Market value history records [u32 player][u32 year][double] of a few squad players in the running game.</summary>
    private void LiveMarketValues()
    {
        var save = SaveGameReader.Load(SaveGameLocator.List().First().Path);
        using var reader = WafHelper.Core.Live.LiveGameReader.TryAttach(save.Edition)!;
        var m = reader.Memory;
        var ids = new uint[] { 43168, 39355, 39353, 519128, 43104, 39345 };
        var buf = new byte[16 * 1024 * 1024];
        foreach (var (b, s, _) in m.WritableRegions())
            for (ulong o = 0; o < s; o += (ulong)buf.Length - 64)
            {
                var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                for (var i = 0; i + 16 <= n; i += 4)
                {
                    var id = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i));
                    if (Array.IndexOf(ids, id) < 0) continue;
                    var yr = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i + 4));
                    if (yr is < 2020 or > 2035) continue;
                    var v = System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(buf.AsSpan(i + 8));
                    if (v is > 1000 and < 1e9) output.WriteLine($"{b + o + (ulong)i:X} {id} {yr} {v:#,0}");
                }
            }
    }
}
