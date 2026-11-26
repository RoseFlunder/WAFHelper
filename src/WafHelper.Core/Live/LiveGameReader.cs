using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.Versioning;
using WafHelper.Core.Games;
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
    bool FullScan,
    /// <summary>
    /// Pitch position of each starter as placed in the game (same order as the eleven):
    /// Across 0 = left touchline … 1000 = right, Depth 0 = own goal line … 1000 = opponent's. Null if unreadable.
    /// </summary>
    IReadOnlyList<(int Across, int Depth)>? StarterPositions = null,
    /// <summary>Current in-game date: read from the game's global variable, or estimated as a fallback.</summary>
    DateOnly? GameDate = null,
    /// <summary>True when <see cref="GameDate"/> was read directly (not estimated).</summary>
    bool GameDateExact = false)
{
    public IReadOnlyList<uint> StartingEleven => LineupOrder.Take(11).ToList();
    public IReadOnlyList<uint> Bench => LineupOrder.Skip(11).Take(9).ToList();
}

/// <summary>
/// Reads the manager's squad live from the running game (process name per <see cref="GameEdition"/>).
/// <para>
/// The game keeps the same bit-packed player records in RAM as in the save (first 353 bytes identical), so the
/// save's decoder and name pools are reused. The live matchday lineup is a structure holding exactly 11 u32
/// player IDs (the starters, slot order), followed by formation data and — about 0x60 bytes later — the bench
/// and reserves as another u32 run. (Other squad lists in RAM are stale copies and do not follow edits.)
/// The first read scans the heap for that structure and for the player records; later reads only re-read
/// the cached addresses and rescan when something no longer validates.
/// </para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LiveGameReader : IDisposable
{
    private const int Chunk = 16 * 1024 * 1024;
    private const int Overlap = RecordLayout.SaveRecordSize + 64;
    private const int MinRun = 9, MaxSquad = 40, StartingEleven = 11;
    /// <summary>Bench run starts this many bytes after the end of the starting eleven at most.</summary>
    private const ulong MaxBenchGap = 0x400;


    private readonly ProcessMemory _memory;
    private readonly Dictionary<uint, ulong> _recordAddress = new();
    private ulong _elevenAddress;
    private ulong _benchAddress;
    private DateOnly? _gameDate;      // estimated during the last full scan
    private DateTime _gameDateAt;
    private ulong? _moduleBase;
    /// <summary>Only needed when the date cannot be read directly: a full scan re-estimates it this often.</summary>
    public TimeSpan GameDateRefresh { get; set; } = TimeSpan.FromMinutes(1);

    private LiveGameReader(ProcessMemory memory, GameEdition edition)
    {
        _memory = memory;
        Edition = edition;
    }

    /// <summary>Release of the attached game process.</summary>
    public GameEdition Edition { get; }

    public int ProcessId => _memory.ProcessId;

    /// <summary>Address of the live starting-eleven ID run (0 before the first scan) – for research probes.</summary>
    internal ulong LineupAddress => _elevenAddress;

    internal ProcessMemory Memory => _memory;
    public bool HasExited => _memory.HasExited;

    /// <summary>Forgets all cached addresses; the next <see cref="Read"/> does a full heap scan.</summary>
    public void Invalidate()
    {
        _recordAddress.Clear();
        _elevenAddress = _benchAddress = 0;
    }

    /// <summary>Attaches to a running game, trying <paramref name="preferred"/> first, then every known release.</summary>
    public static LiveGameReader? TryAttach(GameEdition? preferred = null)
    {
        foreach (var edition in GameEditions.All.Prepend(preferred).OfType<GameEdition>().Distinct())
            if (ProcessMemory.Open(edition.ProcessName) is { } m) return new LiveGameReader(m, edition);
        return null;
    }

    /// <summary>True when the game process of any known release is running.</summary>
    public static bool IsAnyGameRunning() =>
        GameEditions.All.Any(e => System.Diagnostics.Process.GetProcessesByName(e.ProcessName).Length > 0);

    /// <summary>Reads the squad. <paramref name="save"/> supplies the name pools and the IDs known at save time.</summary>
    public LiveSnapshot Read(SaveGame save)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var full = false;

        var exactDate = ReadGameDate();
        var lineup = RereadLineup(save);
        var estimateStale = exactDate is null && DateTime.UtcNow - _gameDateAt > GameDateRefresh;
        if (lineup is null || !RecordsStillValid(lineup, save) || estimateStale)
        {
            full = true;
            lineup = FullScan(save);
        }

        var squad = new List<Player>(lineup.Count);
        var rec = new byte[RecordLayout.SaveRecordSize];
        // players listed neither in the eleven nor on the bench (e.g. injured) still belong to the squad
        var everyone = lineup.Concat(save.Squad.Select(p => p.Id).Where(id => !lineup.Contains(id)));
        foreach (var id in everyone)
        {
            if (!_recordAddress.TryGetValue(id, out var addr)) continue;
            if (_memory.Read(addr, rec) != rec.Length) continue;
            squad.Add(RecordLayout.Decode(rec, save.FirstNames, save.LastNames));
        }
        return new LiveSnapshot(squad, lineup, DateTime.Now, sw.Elapsed, full, ReadStarterPositions(),
            exactDate ?? _gameDate, exactDate is not null);
    }

    /// <summary>
    /// Reads the game's global current date at <see cref="GameEdition.GameDateModuleOffset"/> (found by recording
    /// every location holding 09.09.2027 and advancing two days: of 129 locations that moved by exactly 2 days,
    /// only one was in the module, the rest are heap copies). Returns null when the edition has no offset, the
    /// module is not found or the value is not a plausible date close to the heap estimate (e.g. after a game
    /// update moved the variable; find the new one with <c>GameDateProbe</c>).
    /// </summary>
    public DateOnly? ReadGameDate()
    {
        if (Edition.GameDateModuleOffset is not { } offset) return null;
        _moduleBase ??= _memory.MainModule()?.Base;
        if (_moduleBase is not { } module) return null;
        var buf = new byte[4];
        if (_memory.Read(module + offset, buf) != 4) return null;
        var jd = BinaryPrimitives.ReadUInt32LittleEndian(buf);
        if (jd is < 2_440_000 or > 2_475_000) return null;
        var date = RecordLayout.JulianToDate(jd);
        // sanity check against the estimate once one exists (the variable must not be something else)
        if (_gameDate is { } estimated && Math.Abs(estimated.DayNumber - date!.Value.DayNumber) > 45) return null;
        return date;
    }

    /// <summary>The 11 starter IDs are directly followed by 11 (across, depth) u32 pairs in the range 0..1000.</summary>
    private List<(int, int)>? ReadStarterPositions()
    {
        if (_elevenAddress == 0) return null;
        var buf = new byte[StartingEleven * 8];
        if (_memory.Read(_elevenAddress + StartingEleven * 4, buf) != buf.Length) return null;
        var result = new List<(int, int)>(StartingEleven);
        for (var i = 0; i < StartingEleven; i++)
        {
            var across = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i * 8));
            var depth = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i * 8 + 4));
            if (across > 1000 || depth > 1000) return null;
            result.Add(((int)across, (int)depth));
        }
        return result;
    }

    // ------------------------------------------------------------------ cheap refresh
    private List<uint>? RereadLineup(SaveGame save)
    {
        if (_elevenAddress == 0) return null;
        var ids = new IdTable(save);
        var eleven = ReadRun(_elevenAddress, StartingEleven, ids);
        if (eleven.Count != StartingEleven) return null;
        var bench = ReadRun(_benchAddress, MaxSquad, ids).Where(id => !eleven.Contains(id)).ToList();
        return bench.Count == 0 ? null : [.. eleven, .. bench];
    }

    /// <summary>Reads up to <paramref name="max"/> distinct plausible IDs starting at <paramref name="address"/>.</summary>
    private List<uint> ReadRun(ulong address, int max, IdTable ids)
    {
        var buf = new byte[max * 4];
        var n = _memory.Read(address, buf) / 4;
        var run = new List<uint>(max);
        for (var i = 0; i < n; i++)
        {
            var v = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i * 4));
            if (!ids.IsPlausible(v) || run.Contains(v)) break;
            run.Add(v);
        }
        return run;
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
    /// <summary>
    /// The manager's squad at save time, or players created after the save (IDs only grow). Restricting the scan
    /// to these IDs makes the 11-player run end exactly where the formation data begins. Flat table for speed.
    /// </summary>
    private sealed class IdTable
    {
        private readonly bool[] _known;
        private readonly uint _newFrom, _newLimit;

        public IdTable(SaveGame save)
        {
            var maxAll = save.Players.Count == 0 ? 0u : save.Players.Keys.Max();
            var squadMax = save.Squad.Count == 0 ? 0u : save.Squad.Max(p => p.Id);
            _known = new bool[squadMax + 1];
            foreach (var p in save.Squad) _known[p.Id] = true;
            _known[0] = false;
            _newFrom = maxAll + 1;
            _newLimit = maxAll + 1_000_000u;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsPlausible(uint id) => id < (uint)_known.Length ? _known[id] : id >= _newFrom && id < _newLimit;
    }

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
        _elevenAddress = _benchAddress = 0;
        var saveSquad = save.Squad.Select(p => p.Id).ToHashSet();
        var goalkeepers = save.Players.Values.Where(p => p.MainPosition == Position.TW).Select(p => p.Id).ToHashSet();

        var lists = new List<(ulong Address, uint[] Ids)>();
        var recordCandidates = new Dictionary<uint, List<ulong>>();
        var dates = new GameDateEstimator();

        var ids = new IdTable(save);
        var sync = new object();
        // ReadProcessMemory is ~4-5x faster when several threads read different regions at once
        Parallel.ForEach(_memory.HeapRegions().ToList(),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 16) },
            () => (Buffer: ArrayPool<byte>.Shared.Rent(Chunk + Overlap),
                   Lists: new List<(ulong, uint[])>(),
                   Records: new Dictionary<uint, List<ulong>>(),
                   Dates: new GameDateEstimator()),
            (region, _, local) =>
            {
                for (ulong offset = 0; offset < region.Size; offset += Chunk)
                {
                    var want = (int)Math.Min((ulong)Chunk + Overlap, region.Size - offset);
                    var n = _memory.Read(region.Base + offset, local.Buffer.AsSpan(0, want)) & ~7;
                    if (n < 8) continue;
                    var scanEnd = (int)Math.Min((ulong)n, (ulong)Chunk); // the overlap is only look-ahead
                    Scan(local.Buffer.AsSpan(0, n), scanEnd, region.Base + offset, ids, save, local.Lists, local.Records);
                    local.Dates.AddWords(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(local.Buffer.AsSpan(0, scanEnd & ~3)));
                }
                return local;
            },
            local =>
            {
                ArrayPool<byte>.Shared.Return(local.Buffer);
                lock (sync)
                {
                    lists.AddRange(local.Lists);
                    dates.Merge(local.Dates);
                    foreach (var (id, addrs) in local.Records)
                    {
                        if (!recordCandidates.TryGetValue(id, out var all)) recordCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                }
            });

        _gameDate = dates.EstimateDate() ?? _gameDate;
        _gameDateAt = DateTime.UtcNow;

        // the live lineup: a run of exactly 11 (goalkeeper first) followed closely by the bench run
        var byAddress = lists.OrderBy(l => l.Address).ToList();
        var best = byAddress
            .Where(l => l.Ids.Length == StartingEleven && goalkeepers.Contains(l.Ids[0]))
            .Select(xi =>
            {
                var end = xi.Address + StartingEleven * 4;
                var bench = byAddress.FirstOrDefault(b => b.Address > end && b.Address <= end + MaxBenchGap);
                return (Eleven: xi, Bench: bench);
            })
            .Where(c => c.Bench.Ids is not null)
            .OrderByDescending(c => c.Eleven.Ids.Concat(c.Bench.Ids).Count(saveSquad.Contains))
            .ThenBy(c => c.Bench.Address - c.Eleven.Address)
            .FirstOrDefault();

        if (best.Eleven.Ids is null) return [];
        _elevenAddress = best.Eleven.Address;
        _benchAddress = best.Bench.Address;
        List<uint> lineup = [.. best.Eleven.Ids, .. best.Bench.Ids.Where(id => !best.Eleven.Ids.Contains(id))];

        foreach (var id in lineup.Concat(saveSquad))
            if (recordCandidates.TryGetValue(id, out var addrs))
                _recordAddress[id] = addrs.Min();
        return lineup;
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
            if (len is < MinRun or > MaxSquad) continue;
            var run = words.Slice(i, len).ToArray();
            if (run.Distinct().Count() == len) lists.Add((baseAddress + (ulong)(i * 4), run));
        }
    }

    public void Dispose() => _memory.Dispose();
}
