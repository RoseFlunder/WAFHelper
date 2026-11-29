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
    bool GameDateExact = false,
    /// <summary>
    /// The game's per-position strength of the players it currently keeps for the lineup screen (own team and next
    /// opponent), by player ID. Empty until the lineup screen has been opened in the game.
    /// </summary>
    IReadOnlyDictionary<uint, PositionStrengthTable>? StrengthTables = null,
    /// <summary>Current training goal of each squad player from the game's training table, by player ID.</summary>
    IReadOnlyDictionary<uint, CurrentTrainingGoal>? TrainingGoals = null)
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
    /// <summary>
    /// Read size per call. 4 MB keeps the scan buffers small (one per thread, allocated per full scan and dropped
    /// afterwards – a pool would keep 16 × 8 MB alive for the whole session; full scans are rare).
    /// </summary>
    private const int Chunk = 4 * 1024 * 1024;
    private static readonly int Overlap = Math.Max(RecordLayout.SaveRecordSize, StrengthSize) + 64;
    private const int MinRun = 9, MaxSquad = 40, StartingEleven = 11;
    /// <summary>Bench run starts this many bytes after the end of the starting eleven at most.</summary>
    private const ulong MaxBenchGap = 0x400;


    // strength cache (SAVEFORMAT.md "Strength cache"): offsets from the u64 player ID
    internal const int StrengthCurrentOffset = 248, StrengthMainOffset = 256, StrengthTableOffset = 384;
    internal const int StrengthSize = StrengthTableOffset + 14 * 8;

    private readonly ProcessMemory _memory;
    private readonly Dictionary<uint, ulong> _recordAddress = new();
    private readonly Dictionary<uint, ulong> _strengthAddress = new();
    private readonly Dictionary<uint, ulong> _trainingAddress = new();
    /// <summary>Ban-list entries of squad players (<see cref="Suspensions"/>) found in the last full scan.</summary>
    private readonly Dictionary<uint, ulong> _banAddress = new();
    /// <summary>Game date of the last full scan: after an own match day has passed, scan again for new bans.</summary>
    private DateOnly? _banScanDate;
    /// <summary>Last table seen per player, with the player data it depends on (kept after the game frees it).</summary>
    private readonly Dictionary<uint, (string Fingerprint, PositionStrengthTable Table)> _lastTables = new();
    private DateTime _strengthScanAt;
    /// <summary>
    /// The game builds the strength cache when the lineup screen opens and frees it when the screen closes. While
    /// fewer than 11 entries are live, a full scan looks for them again this often.
    /// </summary>
    public TimeSpan StrengthRescan { get; set; } = TimeSpan.FromSeconds(60);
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

    /// <summary>Reader for the running match (half time / 70th-minute advice) on the same process.</summary>
    public LiveMatchReader CreateMatchReader() => new(_memory);

    /// <summary>Address of a player's live record from the last scan (research probes).</summary>
    internal ulong? RecordAddress(uint id) => _recordAddress.TryGetValue(id, out var a) ? a : null;

    /// <summary>Most copies of one player's strength-cache entry seen in the last full scan (diagnostics).</summary>
    internal int StrengthCopies { get; private set; }

    /// <summary>All strength-cache addresses per player from the last full scan (diagnostics).</summary>
    internal IReadOnlyDictionary<uint, List<ulong>> StrengthCandidates { get; private set; } = new Dictionary<uint, List<ulong>>();
    public bool HasExited => _memory.HasExited;

    /// <summary>Forgets all cached addresses; the next <see cref="Read"/> does a full heap scan.</summary>
    public void Invalidate()
    {
        _recordAddress.Clear();
        _strengthAddress.Clear();
        _banAddress.Clear();
        _lastTables.Clear();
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
        // a red card from the last match: its ban entry is new, only a full scan finds it
        var matchSinceScan = exactDate is { } now && _banScanDate is { } scanned && now > scanned
                             && save.Fixtures.Any(f => f.Date >= scanned && f.Date < now);
        if (lineup is null || !RecordsStillValid(lineup, save) || estimateStale || matchSinceScan)
        {
            full = true;
            lineup = FullScan(save);
        }

        var strengths = ReadStrengthTables(save);
        if (strengths.Count < StartingEleven && !full && DateTime.UtcNow - _strengthScanAt > StrengthRescan)
        {
            full = true;
            lineup = FullScan(save);
            strengths = ReadStrengthTables(save);
        }

        var squad = new List<Player>(lineup.Count);
        var rec = new byte[RecordLayout.SaveRecordSize];
        // players listed neither in the eleven nor on the bench (e.g. injured) still belong to the squad
        var everyone = lineup.Concat(save.Squad.Select(p => p.Id).Where(id => !lineup.Contains(id)));
        var seen = new HashSet<uint>();
        foreach (var id in everyone)
        {
            if (!_recordAddress.TryGetValue(id, out var addr)) continue;
            if (_memory.Read(addr, rec) != rec.Length) continue;
            var player = RecordLayout.Decode(rec, save.FirstNames, save.LastNames);
            // a player listed twice, or two IDs pointing at the same record, must appear only once
            if (!seen.Add(player.Id)) continue;
            player.SuspendedGames = LiveSuspension(id);
            squad.Add(player);
        }
        return new LiveSnapshot(squad, lineup, DateTime.Now, sw.Elapsed, full, ReadStarterPositions(),
            exactDate ?? _gameDate, exactDate is not null, MergeWithLastTables(strengths, squad, save), ReadTrainingGoals());
    }

    /// <summary>
    /// Games still suspended from the player's live ban entry; 0 when he has none or it no longer decodes (served).
    /// </summary>
    private int LiveSuspension(uint id)
    {
        if (!_banAddress.TryGetValue(id, out var addr)) return 0;
        var buf = new byte[Suspensions.EntrySize];
        if (_memory.Read(addr, buf) != buf.Length || BinaryPrimitives.ReadUInt32LittleEndian(buf) != id) return 0;
        return _clubOfBans is { } club ? Suspensions.Decode(buf, club) ?? 0 : 0;
    }

    private uint? _clubOfBans;

    /// <summary>Re-reads the cached training-table entries (current goal and progress of each squad player).</summary>
    private Dictionary<uint, CurrentTrainingGoal> ReadTrainingGoals()
    {
        var result = new Dictionary<uint, CurrentTrainingGoal>();
        var buf = new byte[TrainingTable.EntrySize];
        foreach (var (id, addr) in _trainingAddress)
            if (_memory.Read(addr, buf) == buf.Length && TrainingTable.Decode(buf, id) is { } goal)
                result[id] = goal;
        return result;
    }

    /// <summary>What the game's table of a player depends on: level, positions, foot and skills.</summary>
    internal static string StrengthFingerprint(Player p) =>
        $"{p.Level}|{p.MainPosition}|{string.Join(',', p.SecondaryPositions)}|{p.Foot}|" +
        string.Join(',', p.Skills.Where(kv => kv.Value != 0).OrderBy(kv => kv.Key).Select(kv => $"{(int)kv.Key}:{kv.Value}"));

    /// <summary>
    /// Live tables plus the last table of every other player whose data has not changed since (the game frees the
    /// cache when the lineup screen closes). Own players are checked against the live record, others against the save.
    /// </summary>
    private Dictionary<uint, PositionStrengthTable> MergeWithLastTables(
        Dictionary<uint, PositionStrengthTable> live, List<Player> squad, SaveGame save)
    {
        var current = squad.ToDictionary(p => p.Id);
        string? Fingerprint(uint id) =>
            current.TryGetValue(id, out var p) || save.Players.TryGetValue(id, out p) ? StrengthFingerprint(p) : null;

        foreach (var (id, table) in live)
            if (Fingerprint(id) is { } f) _lastTables[id] = (f, table);

        var result = new Dictionary<uint, PositionStrengthTable>(live);
        foreach (var (id, (fingerprint, table)) in _lastTables.ToList())
        {
            if (result.ContainsKey(id)) continue;
            if (Fingerprint(id) == fingerprint) result[id] = table;
            else _lastTables.Remove(id); // level or skills changed: the old table is outdated
        }
        return result;
    }

    /// <summary>Re-reads the cached strength-table addresses; entries that no longer validate are dropped.</summary>
    private Dictionary<uint, PositionStrengthTable> ReadStrengthTables(SaveGame save)
    {
        var result = new Dictionary<uint, PositionStrengthTable>();
        var buf = new byte[StrengthSize];
        foreach (var (id, addr) in _strengthAddress.ToList())
        {
            if (_memory.Read(addr, buf) == buf.Length
                && BinaryPrimitives.ReadUInt32LittleEndian(buf) == id
                && save.Players.TryGetValue(id, out var p)
                && DecodeStrength(buf, p.MainPosition) is { } table)
                result[id] = table;
            else
                _strengthAddress.Remove(id);
        }
        return result;
    }

    /// <summary>
    /// Decodes a strength-cache entry starting at its u64 player ID. Valid when all 15 values are plausible and the
    /// stored main-position value equals the table entry of <paramref name="main"/>.
    /// </summary>
    internal static PositionStrengthTable? DecodeStrength(ReadOnlySpan<byte> s, Position main)
    {
        if (s.Length < StrengthSize) return null;
        var mainIndex = Array.IndexOf(PositionStrengthTable.Order, main);
        if (mainIndex < 0) return null;
        var values = new double[14];
        for (var k = 0; k < values.Length; k++)
        {
            var v = BinaryPrimitives.ReadDoubleLittleEndian(s[(StrengthTableOffset + k * 8)..]);
            // every position has a positive value (field players in goal and goalkeepers in the field ≈ 0.15–0.35)
            if (!double.IsFinite(v) || v is <= 0.05 or > 25) return null;
            values[k] = v;
        }
        var current = BinaryPrimitives.ReadDoubleLittleEndian(s[StrengthCurrentOffset..]);
        var mainValue = BinaryPrimitives.ReadDoubleLittleEndian(s[StrengthMainOffset..]);
        if (!double.IsFinite(current) || current is < 0 or > 25) return null;
        if (values[mainIndex] < 0.5 || Math.Abs(mainValue - values[mainIndex]) > 1e-9) return null;
        return new PositionStrengthTable(current, values);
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

    /// <summary>Main position and first letter of every player of the save, for recognising strength-cache entries.</summary>
    private sealed class StrengthIndex
    {
        private readonly byte[] _main;
        private readonly byte[] _firstLetter;

        public StrengthIndex(SaveGame save)
        {
            var max = save.Players.Count == 0 ? 0u : save.Players.Keys.Max();
            _main = new byte[max + 1];
            _firstLetter = new byte[max + 1];
            foreach (var p in save.Players.Values)
            {
                _main[p.Id] = (byte)p.MainPosition;
                var c = p.FirstName.Length > 0 ? p.FirstName[0] : '\0';
                _firstLetter[p.Id] = c is > '\0' and < (char)128 ? (byte)c : (byte)0; // non-ASCII: not checked
            }
        }

        /// <summary>Main position if <paramref name="entry"/> (starting at the u64 ID) can be this player's entry.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public Position? Candidate(uint id, ReadOnlySpan<byte> entry)
        {
            if (id >= (uint)_main.Length || _main[id] == 0 || entry.Length < StrengthSize) return null;
            var f = _firstLetter[id];
            if (f != 0 && entry[8] != f) return null;
            return (Position)_main[id];
        }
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
        _strengthAddress.Clear();
        _strengthScanAt = DateTime.UtcNow;
        _elevenAddress = _benchAddress = 0;
        var saveSquad = save.Squad.Select(p => p.Id).ToHashSet();
        var strengthIndex = new StrengthIndex(save);
        var strengthCandidates = new Dictionary<uint, List<ulong>>();
        var trainingCandidates = new Dictionary<uint, List<ulong>>();
        _trainingAddress.Clear();
        _banAddress.Clear();
        var bans = new BanScan(saveSquad, save.OwnTeam & 0xFFFFFF);
        _clubOfBans = bans.Club;
        var banCandidates = new Dictionary<uint, List<ulong>>();
        var goalkeepers = save.Players.Values.Where(p => p.MainPosition == Position.TW).Select(p => p.Id).ToHashSet();

        var lists = new List<(ulong Address, uint[] Ids)>();
        var recordCandidates = new Dictionary<uint, List<ulong>>();
        var dates = new GameDateEstimator();

        var ids = new IdTable(save);
        var sync = new object();
        // ReadProcessMemory is ~4-5x faster when several threads read different regions at once
        Parallel.ForEach(_memory.HeapRegions().ToList(),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 16) },
            () => (Buffer: new byte[Chunk + Overlap],
                   Lists: new List<(ulong, uint[])>(),
                   Records: new Dictionary<uint, List<ulong>>(),
                   Strengths: new Dictionary<uint, List<ulong>>(),
                   Training: new Dictionary<uint, List<ulong>>(),
                   Bans: new Dictionary<uint, List<ulong>>(),
                   Dates: new GameDateEstimator()),
            (region, _, local) =>
            {
                for (ulong offset = 0; offset < region.Size; offset += Chunk)
                {
                    var want = (int)Math.Min((ulong)(Chunk + Overlap), region.Size - offset);
                    var n = _memory.Read(region.Base + offset, local.Buffer.AsSpan(0, want)) & ~7;
                    if (n < 8) continue;
                    var scanEnd = (int)Math.Min((ulong)n, (ulong)Chunk); // the overlap is only look-ahead
                    Scan(local.Buffer.AsSpan(0, n), scanEnd, region.Base + offset, ids, save, local.Lists, local.Records,
                        strengthIndex, local.Strengths, local.Training, bans, local.Bans);
                    local.Dates.AddWords(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(local.Buffer.AsSpan(0, scanEnd & ~3)));
                }
                return local;
            },
            local =>
            {
                lock (sync)
                {
                    lists.AddRange(local.Lists);
                    dates.Merge(local.Dates);
                    foreach (var (id, addrs) in local.Records)
                    {
                        if (!recordCandidates.TryGetValue(id, out var all)) recordCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                    foreach (var (id, addrs) in local.Training)
                    {
                        if (!trainingCandidates.TryGetValue(id, out var all)) trainingCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                    foreach (var (id, addrs) in local.Strengths)
                    {
                        if (!strengthCandidates.TryGetValue(id, out var all)) strengthCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                    foreach (var (id, addrs) in local.Bans)
                    {
                        if (!banCandidates.TryGetValue(id, out var all)) banCandidates[id] = all = [];
                        all.AddRange(addrs);
                    }
                }
            });

        _gameDate = dates.EstimateDate() ?? _gameDate;
        _gameDateAt = DateTime.UtcNow;
        _banScanDate = ReadGameDate() ?? _gameDate;
        // copies of the list may exist: the entry with the most games left is the current one (a served ban counts down)
        foreach (var (id, addrs) in banCandidates)
            _banAddress[id] = addrs.MaxBy(a => LiveBanGames(a, bans.Club));
        foreach (var (id, addrs) in strengthCandidates)
            _strengthAddress[id] = addrs.Min();
        StrengthCopies = strengthCandidates.Count == 0 ? 0 : strengthCandidates.Values.Max(a => a.Count);
        StrengthCandidates = strengthCandidates;
        // the real table holds the whole squad in one block; stale copies and false hits are scattered
        var allTraining = trainingCandidates.SelectMany(kv => kv.Value.Select(a => (Id: kv.Key, Addr: a))).OrderBy(x => x.Addr).ToList();
        if (allTraining.Count > 0)
        {
            const ulong window = 64 * 1024;
            var start = allTraining.Select(x => x.Addr)
                .MaxBy(s => allTraining.Where(y => y.Addr >= s && y.Addr < s + window).Select(y => y.Id).Distinct().Count());
            foreach (var g in allTraining.Where(x => x.Addr >= start && x.Addr < start + window).GroupBy(x => x.Id))
                _trainingAddress[g.Key] = g.Min(x => x.Addr);
        }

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
        List<uint> lineup = [.. best.Eleven.Ids.Concat(best.Bench.Ids).Distinct()];

        foreach (var id in lineup.Concat(saveSquad))
            if (recordCandidates.TryGetValue(id, out var addrs))
                _recordAddress[id] = addrs.Min();
        return lineup;
    }

    private int LiveBanGames(ulong addr, uint club)
    {
        var buf = new byte[Suspensions.EntrySize];
        return _memory.Read(addr, buf) == buf.Length ? Suspensions.Decode(buf, club) ?? -1 : -1;
    }

    /// <summary>What the scan needs to recognise ban entries of the own squad.</summary>
    private sealed record BanScan(HashSet<uint> Squad, uint Club);

    /// <summary>
    /// One pass over a chunk (region bases are page-aligned, so word index = 4-byte alignment):
    /// runs of distinct player IDs → lineup candidates; 8-aligned "u64 id + matching record" → record candidates.
    /// </summary>
    private static void Scan(ReadOnlySpan<byte> bytes, int scanEnd, ulong baseAddress, IdTable ids, SaveGame save,
        List<(ulong, uint[])> lists, Dictionary<uint, List<ulong>> records,
        StrengthIndex strengthIndex, Dictionary<uint, List<ulong>> strengths, Dictionary<uint, List<ulong>> training,
        BanScan banScan, Dictionary<uint, List<ulong>> bans)
    {
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes);
        var endWord = scanEnd / 4;
        var recordWords = RecordLayout.SaveRecordSize / 4 + 1;
        for (var i = 0; i < endWord; i++)
        {
            var v = words[i];

            // strength-cache entry of any known player (own team and opponent): u32 id at 8-byte alignment
            // (the following u32 is not always 0, e.g. 390 for Fritsche)
            if ((i & 1) == 0 && v != 0
                && strengthIndex.Candidate(v, bytes[(i * 4)..]) is { } main
                && DecodeStrength(bytes[(i * 4)..], main) is not null)
            {
                if (!strengths.TryGetValue(v, out var list)) strengths[v] = list = [];
                list.Add(baseAddress + (ulong)(i * 4));
                continue;
            }

            if (!ids.IsPlausible(v)) continue;

            // ban-list entry of a squad player: u32 id, u32 own club, entry layout (4-byte aligned in RAM)
            if (i + 4 <= words.Length && words[i + 1] == banScan.Club && banScan.Squad.Contains(v)
                && Suspensions.Decode(bytes.Slice(i * 4, Suspensions.EntrySize), banScan.Club) is not null)
            {
                if (!bans.TryGetValue(v, out var bl)) bans[v] = bl = [];
                bl.Add(baseAddress + (ulong)(i * 4));
                continue;
            }

            // training-table entry of a squad player: u32 id followed by a Julian day (16-byte aligned in RAM)
            if ((i & 3) == 0 && i + 4 <= words.Length && words[i + 1] is >= 0x253B40 and <= 0x25C4D8
                && TrainingTable.Decode(bytes.Slice(i * 4, TrainingTable.EntrySize), v) is not null)
            {
                if (!training.TryGetValue(v, out var tl)) training[v] = tl = [];
                tl.Add(baseAddress + (ulong)(i * 4));
                continue;
            }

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
