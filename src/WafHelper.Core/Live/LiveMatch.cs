using System.Buffers.Binary;
using System.Runtime.Versioning;

namespace WafHelper.Core.Live;

/// <summary>State of the running match as held by the game's match engine.</summary>
/// <param name="Minute">Match minute (1 … 90+; 45 during the break).</param>
/// <param name="IsHome">The manager's team plays at home (its eleven is the first one in the record).</param>
/// <param name="Candidates">Raw values around the score fields, by offset name (research log).</param>
public sealed record LiveMatchState(
    int Minute, bool IsHome,
    int OwnGoals, int OpponentGoals,
    double OwnXg, double OpponentXg,
    int OwnChances, int OpponentChances,
    float HomeStrength, float AwayStrength,
    ulong Address,
    IReadOnlyDictionary<string, uint> Candidates)
{
    public bool IsFinished => Minute > 90;
}

/// <summary>
/// Layout of the match engine's record (research/LIVE_MATCH.md). Offsets are relative to <c>A</c>, the two float32
/// team strengths (home, away). Each team has a statistics block; the away block is the home block + 0x960.
/// Behind <c>A</c> come the two teams' line-ups: 11 starter IDs at A+0x168 (home) and A+0x228 (away), each followed
/// by the u32 500 and 1.
/// </summary>
public static class LiveMatchLayout
{
    public const int HomeElevenOffset = 0x168, AwayElevenOffset = 0x228, ElevenMarker = 500;
    public const int AwayBlock = 0x960;
    public const int XgOffset = -0xA04, ChancesOffset = -0x9ED, MinuteOffset = -0x99C;

    /// <summary>
    /// Score: home goals u32 at A+0x8C8, away goals u32 at A+0x8DC. Checked with five matches of 29.11.2026
    /// (research/LIVE_MATCH.md): A+0x8DC rises with every goal of the away side – the opponent at home, the own team
    /// away – together with its xG and chances, and matches the known results 1:0 (Mainz 2) and 2:1 (Essen).
    /// A+0x8D4, read before, is something else: it stays 0 in away matches and jumped 0 → 2 after the final whistle
    /// of a 3:0 at home.
    /// </summary>
    public const int HomeGoalsOffset = 0x8C8, AwayGoalsOffset = 0x8DC;

    /// <summary>Bytes read around <c>A</c>: from <see cref="WindowBefore"/> before it to <see cref="WindowAfter"/> after.</summary>
    public const int WindowBefore = 0xA20, WindowAfter = 0x900;
    public const int WindowSize = WindowBefore + WindowAfter;

    /// <summary>
    /// Decodes a window read from <c>A − WindowBefore</c>. Null when it does not look like a match record of the
    /// manager's team (<paramref name="ownIds"/>: the own squad's player IDs).
    /// </summary>
    public static LiveMatchState? Decode(byte[] window, ulong address, IReadOnlySet<uint> ownIds)
    {
        if (window.Length < WindowSize) return null;
        var w = window;
        uint U(int rel) => BinaryPrimitives.ReadUInt32LittleEndian(w.AsSpan(WindowBefore + rel));
        float F(int rel) => BinaryPrimitives.ReadSingleLittleEndian(w.AsSpan(WindowBefore + rel));
        byte B(int rel) => w[WindowBefore + rel];

        var home = F(0);
        var away = F(4);
        if (!(home is > 1 and < 1000) || !(away is > 1 and < 1000)) return null;
        if (U(HomeElevenOffset + 44) != ElevenMarker || U(AwayElevenOffset + 44) != ElevenMarker) return null;
        var homeOwn = OwnCount(w, WindowBefore + HomeElevenOffset, ownIds);
        var awayOwn = OwnCount(w, WindowBefore + AwayElevenOffset, ownIds);
        bool isHome;
        if (homeOwn >= 9 && awayOwn <= 2) isHome = true;
        else if (awayOwn >= 9 && homeOwn <= 2) isHome = false;
        else return null;

        int minute = Math.Max(B(MinuteOffset), B(MinuteOffset + AwayBlock));
        if (minute is < 1 or > 130) return null;

        var homeGoals = (int)U(HomeGoalsOffset);
        var awayGoals = (int)U(AwayGoalsOffset);
        if (homeGoals > 30 || awayGoals > 30) homeGoals = awayGoals = 0;
        double homeXg = F(XgOffset), awayXg = F(XgOffset + AwayBlock);
        int homeChances = B(ChancesOffset), awayChances = B(ChancesOffset + AwayBlock);

        var candidates = new Dictionary<string, uint>
        {
            ["A+0x8C8"] = U(HomeGoalsOffset),
            ["A+0x8CC"] = U(HomeGoalsOffset + 4),
            ["A+0x8D0"] = U(HomeGoalsOffset + 8),
            ["A+0x8D4"] = U(HomeGoalsOffset + 12),
            ["A+0x8D8"] = U(HomeGoalsOffset + 16),
            ["A+0x8DC"] = U(AwayGoalsOffset),
        };
        return isHome
            ? new LiveMatchState(minute, true, homeGoals, awayGoals, homeXg, awayXg, homeChances, awayChances, home, away, address, candidates)
            : new LiveMatchState(minute, false, awayGoals, homeGoals, awayXg, homeXg, awayChances, homeChances, home, away, address, candidates);
    }

    private static int OwnCount(byte[] w, int at, IReadOnlySet<uint> ownIds)
    {
        var n = 0;
        for (var i = 0; i < 11; i++)
        {
            var id = BinaryPrimitives.ReadUInt32LittleEndian(w.AsSpan(at + 4 * i));
            if (id == 0) return 0;
            if (ownIds.Contains(id)) n++;
        }
        return n;
    }
}

/// <summary>
/// Finds the match engine's record of the manager's current match in the running game and re-reads it cheaply.
/// The record is found through the own starting eleven (the team strengths change during the match).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LiveMatchReader
{
    private const int Chunk = 4 * 1024 * 1024;
    private const int Overlap = 64;
    private readonly ProcessMemory _memory;
    private ulong _address;
    private DateTime _lastScan = DateTime.MinValue;

    /// <summary>Without a record (or with a finished one) a full scan looks again this often.</summary>
    public TimeSpan Rescan { get; set; } = TimeSpan.FromSeconds(30);

    internal LiveMatchReader(ProcessMemory memory) => _memory = memory;

    /// <summary>The current match, or null when none is running (or none was found yet).</summary>
    public LiveMatchState? Read(IReadOnlySet<uint> ownIds)
    {
        var state = _address != 0 ? ReadAt(_address, ownIds) : null;
        if (state is { IsFinished: false }) return state;
        if (DateTime.UtcNow - _lastScan < Rescan) return state;
        _lastScan = DateTime.UtcNow;
        // a finished record can stay in memory after the match – a new one wins
        var found = Scan(ownIds).Select(a => ReadAt(a, ownIds)).OfType<LiveMatchState>()
            .OrderBy(s => s.IsFinished).ThenBy(s => s.Address == _address).FirstOrDefault();
        _address = found?.Address ?? 0;
        return found;
    }

    private LiveMatchState? ReadAt(ulong a, IReadOnlySet<uint> ownIds)
    {
        var buf = new byte[LiveMatchLayout.WindowSize];
        return _memory.Read(a - LiveMatchLayout.WindowBefore, buf) == buf.Length ? LiveMatchLayout.Decode(buf, a, ownIds) : null;
    }

    /// <summary>Addresses <c>A</c> whose home or away eleven is a run of own player IDs followed by the marker.</summary>
    private List<ulong> Scan(IReadOnlySet<uint> ownIds)
    {
        var result = new List<ulong>();
        var sync = new object();
        Parallel.ForEach(_memory.HeapRegions().ToList(), new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 16) },
            () => new byte[Chunk + Overlap],
            (region, _, buf) =>
            {
                for (ulong off = 0; off < region.Size; off += Chunk)
                {
                    var want = (int)Math.Min((ulong)(Chunk + Overlap), region.Size - off);
                    var n = _memory.Read(region.Base + off, buf.AsSpan(0, want)) & ~3;
                    var end = Math.Min(n, Chunk);
                    for (var i = 0; i + 48 <= n && i < end; i += 4)
                    {
                        if (!ownIds.Contains(BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i)))) continue;
                        if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i + 44)) != LiveMatchLayout.ElevenMarker) continue;
                        var own = 0;
                        for (var k = 0; k < 11; k++)
                            if (ownIds.Contains(BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i + 4 * k)))) own++;
                        if (own < 9) continue;
                        var at = region.Base + off + (ulong)i;
                        lock (sync)
                        {
                            result.Add(at - LiveMatchLayout.HomeElevenOffset);
                            result.Add(at - LiveMatchLayout.AwayElevenOffset);
                        }
                    }
                }
                return buf;
            },
            _ => { });
        return result;
    }
}
