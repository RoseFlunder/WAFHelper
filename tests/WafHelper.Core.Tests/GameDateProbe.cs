using System.Buffers.Binary;
using System.Diagnostics;
using WafHelper.Core.Games;
using WafHelper.Core.Live;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Tool to (re)locate the game's global current date, e.g. after a game update moved
/// <see cref="GameEdition.GameDateModuleOffset"/>. Does nothing unless WAF_PROBE is set.
/// WAF_PROBE_EDITION=&lt;id&gt; selects the release (default: the first one that is running).
/// WAF_PROBE=snapshot WAF_PROBE_JD=&lt;julian day&gt;  → records every u32 location holding that date.
/// WAF_PROBE=compare  WAF_PROBE_DAYS=&lt;n&gt;          → shows which recorded locations moved by exactly n days.
/// </summary>
public class GameDateProbe(ITestOutputHelper output)
{
    private static readonly string File_ = Path.Combine(Path.GetTempPath(), "waf_date_probe.txt");

    [Fact]
    [Trait("Category", "Live")] // needs the running game; skip with --filter "Category!=Live"
    public void Probe()
    {
        var mode = Environment.GetEnvironmentVariable("WAF_PROBE");
        if (mode is null || !OperatingSystem.IsWindows()) return;
        var edition = GameEditions.ById(Environment.GetEnvironmentVariable("WAF_PROBE_EDITION"))
                      ?? GameEditions.All.FirstOrDefault(e => Process.GetProcessesByName(e.ProcessName).Length > 0);
        if (edition is null) return;
        using var m = ProcessMemory.Open(edition.ProcessName)!;
        output.WriteLine(edition.Name);
        var module = m.MainModule();
        output.WriteLine($"module base {module?.Base:X} size {module?.Size:X}");

        if (mode == "snapshot")
        {
            var jd = uint.Parse(Environment.GetEnvironmentVariable("WAF_PROBE_JD")!);
            var lines = new List<string>();
            var buf = new byte[16 * 1024 * 1024];
            int heap = 0, image = 0;
            foreach (var (b, s, isImage) in m.WritableRegions())
                for (ulong o = 0; o < s; o += (ulong)buf.Length)
                {
                    var n = m.Read(b + o, buf.AsSpan(0, (int)Math.Min((ulong)buf.Length, s - o)));
                    for (var i = 0; i + 4 <= n; i += 4)
                        if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i)) == jd)
                        {
                            lines.Add($"{b + o + (ulong)i:X} {(isImage ? "image" : "heap")}");
                            if (isImage) image++; else heap++;
                        }
                }
            File.WriteAllLines(File_, [$"jd {jd}", .. lines]);
            output.WriteLine($"snapshot: {lines.Count} locations ({heap} heap, {image} module data) -> {File_}");
        }
        else if (mode == "compare")
        {
            var days = int.Parse(Environment.GetEnvironmentVariable("WAF_PROBE_DAYS")!);
            var all = File.ReadAllLines(File_);
            var jd = uint.Parse(all[0].Split(' ')[1]);
            var expected = jd + (uint)days;
            var buf = new byte[4];
            var moved = 0;
            foreach (var line in all.Skip(1))
            {
                var parts = line.Split(' ');
                var addr = Convert.ToUInt64(parts[0], 16);
                if (m.Read(addr, buf) != 4) continue;
                var v = BinaryPrimitives.ReadUInt32LittleEndian(buf);
                if (v != expected) continue;
                moved++;
                var rel = module is { } mod && addr >= mod.Base && addr < mod.Base + mod.Size ? $" = waf2024.exe+{addr - mod.Base:X}" : "";
                output.WriteLine($"MOVED {addr:X} ({parts[1]}){rel}: {jd} -> {v}");
            }
            output.WriteLine($"compare: {moved} of {all.Length - 1} locations moved by exactly {days} day(s) to {expected}");
        }
    }
}
