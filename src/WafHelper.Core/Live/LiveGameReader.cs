using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.Versioning;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Live;

/// <summary>State of the manager's team as currently held by the running game.</summary>
public sealed record LiveSnapshot(
    IReadOnlyList<Player> Squad,
    /// <summary>Player IDs in the order of the game's lineup screen: 11 starters, then the bench, then the rest.</summary>
    IReadOnlyList<uint> LineupOrder,
    DateTime ReadAt,
    TimeSpan Duration,
    bool FullScan)
{
    public IReadOnlyList<uint> StartingEleven => LineupOrder.Take(11).ToList();
    public IReadOnlyList<uint> Bench => LineupOrder.Skip(11).Take(9).ToList();
}

/// <summary>
/// Reads the manager's squad live from the running <c>waf2024.exe</c>.
/// <para>
/// The game keeps the same bit-packed player records in RAM as in the save (first 353 bytes identical), so the
/// save's decoder and name pools are reused. The first read scans the heap for (a) the lineup list — a run of
/// u32 player IDs in UI order — and (b) the records of those players; later reads only re-read the cached
/// addresses and rescan when something no longer validates.
/// </para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LiveGameReader : IDisposable
{
    public const string ProcessName = "waf2024";
    private const int Chunk = 16 * 1024 * 1024;
    private const int Overlap = RecordLayout.SaveRecordSize + 64;
    private const int MinSquad = 16, MaxSquad = 40;

    private readonly ProcessMemory _memory;
    private readonly Dictionary<uint, ulong> _recordAddress = new();
    private ulong _lineupAddress;
    private int _lineupLength;

    private LiveGameReader(ProcessMemory memory) => _memory = memory;

    public int ProcessId => _memory.ProcessId;
    public bool HasExited => _memory.HasExited;

    public static LiveGameReader? TryAttach() => ProcessMemory.Open(ProcessName) is { } m ? new LiveGameReader(m) : null;

    /// <summary>Reads the squad. <paramref name="save"/> supplies the name pools and the IDs known at save time.</summary>
    public LiveSnapshot Read(SaveGame save)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var full = false;

        var lineup = RereadLineup(save);
        if (lineup is null || !RecordsStillValid(lineup, save))
        {
            full = true;
            lineup = FullScan(save);
        }

        var squad = new List<Player>(lineup.Count);
        var rec = new byte[RecordLayout.SaveRecordSize];
        foreach (var id in lineup)
        {
            if (!_recordAddress.TryGetValue(id, out var addr)) continue;
            if (_memory.Read(addr, rec) != rec.Length) continue;
            squad.Add(RecordLayout.Decode(rec, save.FirstNames, save.LastNames));
        }
        return new LiveSnapshot(squad, lineup, DateTime.Now, sw.Elapsed, full);
    }

    // ------------------------------------------------------------------ cheap refresh
    private List<uint>? RereadLineup(SaveGame save)
    {
        if (_lineupAddress == 0) return null;
        var buf = new byte[_lineupLength * 4 + 4];
        if (_memory.Read(_lineupAddress, buf) != buf.Length) return null;
        var ids = new List<uint>(_lineupLength);
        for (var i = 0; i < _lineupLength; i++) ids.Add(BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i * 4)));
        // still a list of distinct, known players (lineup changes keep the address, a squad change may not)
        var plausible = IdFilter(save);
        return ids.All(plausible) && ids.Distinct().Count() == ids.Count && BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(_lineupLength * 4)) is var next && !plausible(next)
            ? ids
            : null;
    }

    private bool RecordsStillValid(List<uint> lineup, SaveGame save)
    {
        var rec = new byte[RecordLayout.SaveRecordSize];
        foreach (var id in lineup)
        {
            if (!_recordAddress.TryGetValue(id, out var addr)) return false;
            if (_memory.Read(addr, rec) != rec.Length || !LooksLikeRecordOf(rec, id, save)) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ full heap scan
    /// <summary>Known players, or new ones created after the save (IDs only grow). Flat table for a fast heap scan.</summary>
    private sealed class IdTable
    {
        private readonly bool[] _known;
        private readonly uint _newLimit;

        public IdTable(SaveGame save)
        {
            var max = save.Players.Count == 0 ? 0u : save.Players.Keys.Max();
            _known = new bool[max + 1];
            foreach (var id in save.Players.Keys) _known[id] = true;
            _known[0] = false;
            _newLimit = max + 1_000_000u;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsPlausible(uint id) => id < (uint)_known.Length ? _known[id] : id < _newLimit;
    }

    private static Func<uint, bool> IdFilter(SaveGame save) => new IdTable(save).IsPlausible;

    private static bool LooksLikeRecordOf(ReadOnlySpan<byte> rec, uint id, SaveGame save)
    {
        if (BinaryPrimitives.ReadUInt64LittleEndian(rec) != id) return false;
        if (!RecordLayout.IsPlausibleBirthJulian(RecordLayout.ReadBirthJulian(rec))) return false;
        if (rec[40] is < 140 or > 215) return false; // height
        if (save.Players.TryGetValue(id, out var known))
        {
            // static fields must match the save: name, birth date, height
            var date = RecordLayout.JulianToDate(RecordLayout.ReadBirthJulian(rec));
            if (date != known.BirthDate || rec[40] != known.HeightCm) return false;
        }
        return true;
    }

    private List<uint> FullScan(SaveGame save)
    {
        _recordAddress.Clear();
        _lineupAddress = 0;
        var saveSquad = save.Squad.Select(p => p.Id).ToHashSet();
        var goalkeepers = save.Players.Values.Where(p => p.MainPosition == Position.TW).Select(p => p.Id).ToHashSet();

        // pass 1: candidate lineup lists (runs of distinct plausible IDs, 4-byte aligned)
        var lists = new List<(ulong Address, uint[] Ids)>();
        // pass 2 needs the wanted IDs, so remember record candidates for every plausible ID seen at 8-byte alignment
        var recordCandidates = new Dictionary<uint, List<ulong>>();

        var ids = new IdTable(save);
        var sync = new object();
        // ReadProcessMemory is ~4-5x faster when several threads read different regions at once
        Parallel.ForEach(_memory.HeapRegions().ToList(),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 16) },
            () => (Buffer: ArrayPool<byte>.Shared.Rent(Chunk + Overlap),
                   Lists: new List<(ulong, uint[])>(),
                   Records: new Dictionary<uint, List<ulong>>()),
            (region, _, local) =>
            {
                for (ulong offset = 0; offset < region.Size; offset += Chunk)
                {
                    var want = (int)Math.Min((ulong)Chunk + Overlap, region.Size - offset);
                    var n = _memory.Read(region.Base + offset, local.Buffer.AsSpan(0, want)) & ~7;
                    if (n < 8) continue;
                    var scanEnd = (int)Math.Min((ulong)n, (ulong)Chunk); // the overlap is only look-ahead
                    Scan(local.Buffer.AsSpan(0, n), scanEnd, region.Base + offset, ids, save, local.Lists, local.Records);
                }
                return local;
            },
            local =>
            {
                ArrayPool<byte>.Shared.Return(local.Buffer);
                lock (sync)
                {
                    lists.AddRange(local.Lists);
                    foreach (var (id, addrs) in local.Records)
                    {
                        if (!recordCandidates.TryGetValue(id, out var all)) recordCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                }
            });

        // choose the lineup list: most overlap with the saved squad, starts with a goalkeeper, longest, most copies
        var best = lists
            .GroupBy(l => string.Join(',', l.Ids))
            .Select(g => (Address: g.Min(x => x.Address), g.First().Ids, Copies: g.Count()))
            .OrderByDescending(l => l.Ids.Count(saveSquad.Contains) - l.Ids.Count(id => !saveSquad.Contains(id)))
            .ThenByDescending(l => goalkeepers.Contains(l.Ids[0]))
            .ThenByDescending(l => l.Ids.Length)
            .ThenByDescending(l => l.Copies)
            .FirstOrDefault();

        if (best.Ids is null) return [];
        _lineupAddress = best.Address;
        _lineupLength = best.Ids.Length;

        foreach (var id in best.Ids)
            if (recordCandidates.TryGetValue(id, out var addrs))
                _recordAddress[id] = addrs.Min();
        return [.. best.Ids];
    }

    /// <summary>
    /// One pass over a chunk (region bases are page-aligned, so word index = 4-byte alignment):
    /// runs of distinct player IDs → lineup candidates; 8-aligned "u64 id + matching record" → record candidates.
    /// </summary>
    private static void Scan(ReadOnlySpan<byte> bytes, int scanEnd, ulong baseAddress, IdTable ids, SaveGame save,
        List<(ulong, uint[])> lists, Dictionary<uint, List<ulong>> records)
    {
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes);
        var endWord = scanEnd / 4;
        var recordWords = RecordLayout.SaveRecordSize / 4 + 1;
        for (var i = 0; i < endWord; i++)
        {
            var v = words[i];
            if (!ids.IsPlausible(v)) continue;

            // record: u64 id (upper half 0) at 8-byte alignment
            if ((i & 1) == 0 && i + recordWords < words.Length && words[i + 1] == 0)
            {
                var rec = bytes.Slice(i * 4, RecordLayout.SaveRecordSize);
                if (LooksLikeRecordOf(rec, v, save)
                    && (!save.NameBlocks.TryGetValue(v, out var nb) || BinaryPrimitives.ReadUInt64LittleEndian(rec[8..]) == nb))
                {
                    if (!records.TryGetValue(v, out var list)) records[v] = list = [];
                    list.Add(baseAddress + (ulong)(i * 4));
                }
                continue;
            }

            // list run: only start at the beginning of a run
            if (i > 0 && ids.IsPlausible(words[i - 1])) continue;
            var j = i + 1;
            while (j < words.Length && j - i <= MaxSquad && ids.IsPlausible(words[j])) j++;
            var len = j - i;
            if (len is < MinSquad or > MaxSquad) continue;
            var run = words.Slice(i, len).ToArray();
            if (run.Distinct().Count() == len) lists.Add((baseAddress + (ulong)(i * 4), run));
        }
    }

    public void Dispose() => _memory.Dispose();
}
