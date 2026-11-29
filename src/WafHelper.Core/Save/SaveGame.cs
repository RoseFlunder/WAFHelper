using System.Buffers.Binary;
using System.Text;
using WafHelper.Core.Games;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using ZstdSharp;

namespace WafHelper.Core.Save;

/// <summary>A decoded We Are Football save game.</summary>
public sealed class SaveGame
{
    public required string FilePath { get; init; }
    /// <summary>Release the save belongs to (from its folder, otherwise <see cref="GameEditions.Default"/>).</summary>
    public GameEdition Edition { get; init; } = GameEditions.Default;
    /// <summary>Save format version from the header (u32 at 0x00, e.g. 316; older 2024 saves: 305).</summary>
    public int FormatVersion { get; init; }
    /// <summary>Second header value (u32 at 0x04, e.g. 32141), changes together with the format version.</summary>
    public int FormatBuild { get; init; }
    public required DateTime SavedAt { get; init; }
    public required string ManagerName { get; init; }
    public required string ClubBadge { get; init; }
    public required IReadOnlyDictionary<uint, Player> Players { get; init; }
    /// <summary>Current squad of the manager's club (empty if it could not be located).</summary>
    public required IReadOnlyList<Player> Squad { get; init; }
    /// <summary>In-game date at save time (header u32 at 0x10; estimated with <see cref="GameDateEstimator"/> if missing).</summary>
    public DateOnly? GameDate { get; init; }

    /// <summary>Club and team names (save string pool).</summary>
    public ClubDirectory Clubs { get; init; } = ClubDirectory.Empty;
    /// <summary>Team reference of the manager's first team (club ID, team number 0), 0 if unknown.</summary>
    public uint OwnTeam { get; init; }
    /// <summary>Upcoming matches of the manager's first team, from the save date on.</summary>
    public IReadOnlyList<Fixture> Fixtures { get; init; } = [];

    /// <summary>Team sheets (expected lineup, squad, tactical profile) of the own team and the next opponents.</summary>
    public IReadOnlyDictionary<uint, TeamSheet> TeamSheets { get; init; } = new Dictionary<uint, TeamSheet>();

    /// <summary>Current training goal of each squad player (the game's training table), by player ID.</summary>
    public IReadOnlyDictionary<uint, CurrentTrainingGoal> TrainingGoals { get; init; } = new Dictionary<uint, CurrentTrainingGoal>();

    /// <summary>Contract of each squad player with the own club, by player ID.</summary>
    public IReadOnlyDictionary<uint, Contract> Contracts { get; init; } = new Dictionary<uint, Contract>();

    /// <summary>Current contracts of all players of the league's first teams (salary market).</summary>
    public IReadOnlyList<(uint PlayerId, uint Club, Contract Contract)> LeagueContracts { get; init; } = [];

    /// <summary>Newest contract of every player (any club; may have ended – compare with the game date).</summary>
    public IReadOnlyDictionary<uint, (uint Club, Contract Contract)> AllContracts { get; init; } = new Dictionary<uint, (uint, Contract)>();

    /// <summary>Club and team (first, second, U19, U17) of every player with a club.</summary>
    public ClubRoster Roster { get; init; } = ClubRoster.Empty;

    /// <summary>The game's latest yearly market value per player (see <see cref="MarketValueTable"/>).</summary>
    public IReadOnlyDictionary<uint, (int Year, double Value)> MarketValues { get; init; } = new Dictionary<uint, (int, double)>();

    /// <summary>Country and league of every team (first and second teams), by team reference.</summary>
    public IReadOnlyDictionary<uint, TeamInfo> Teams { get; init; } = new Dictionary<uint, TeamInfo>();

    /// <summary>Country and league of a club's first or second team.</summary>
    public TeamInfo? TeamOf(int club, SquadTeam team = SquadTeam.First) =>
        Teams.GetValueOrDefault((uint)club | (team == SquadTeam.Second ? 1u << 24 : 0));

    /// <summary>The manager's person record (languages, nationality); null if not found.</summary>
    public ManagerRecord? Manager { get; init; }

    /// <summary>Club ID of the manager's club (0 if unknown).</summary>
    public int OwnClub => (int)(OwnTeam & 0xFFFFFF);

    /// <summary>Next match on or after <paramref name="today"/>.</summary>
    public Fixture? NextMatch(DateOnly today) => Fixtures.FirstOrDefault(f => f.Date >= today);

    /// <summary>Name pools (first names, last names) the player records index into.</summary>
    public required IReadOnlyList<string> FirstNames { get; init; }
    public required IReadOnlyList<string> LastNames { get; init; }
    /// <summary>Raw 8-byte name block (record bytes 8..15) per player — a stable fingerprint for finding records in RAM.</summary>
    public required IReadOnlyDictionary<uint, ulong> NameBlocks { get; init; }

    public byte[] RawNameBlock(uint id) =>
        BitConverter.GetBytes(NameBlocks.TryGetValue(id, out var b) ? b : 0UL);

    /// <summary>Club name guessed from the badge file name ("oldenburg.png" → "Oldenburg").</summary>
    public string ClubName =>
        OwnTeam != 0 ? Clubs.TeamName(OwnTeam)
        : Path.GetFileNameWithoutExtension(ClubBadge) is { Length: > 0 } s
            ? char.ToUpperInvariant(s[0]) + s[1..]
            : "?";
}

public static class SaveGameReader
{
    private static readonly byte[] ZstdMagic = [0x28, 0xB5, 0x2F, 0xFD];

    public static SaveGame Load(string path, CancellationToken ct = default) => Load(path, null, ct);

    /// <param name="edition">Release of the save; detected from its folder when null.</param>
    public static SaveGame Load(string path, GameEdition? edition, CancellationToken ct = default)
    {
        edition ??= GameEditions.FromSavePath(path) ?? GameEditions.Default;
        var raw = ReadShared(path);
        var header = raw.AsSpan(0, Math.Min(raw.Length, 340));
        var data = Decompress(raw);
        ct.ThrowIfCancellationRequested();

        var (blockStart, count) = FindPlayerBlock(data);
        var blockEnd = blockStart + count * RecordLayout.SaveRecordSize;
        var (first, last) = FindNamePools(data, blockEnd);
        ct.ThrowIfCancellationRequested();

        var players = new Dictionary<uint, Player>(count);
        var nameBlocks = new Dictionary<uint, ulong>(count);
        for (var k = 0; k < count; k++)
        {
            var rec = data.AsSpan(blockStart + k * RecordLayout.SaveRecordSize, RecordLayout.SaveRecordSize);
            var p = RecordLayout.Decode(rec, first, last);
            players[p.Id] = p;
            nameBlocks[p.Id] = BinaryPrimitives.ReadUInt64LittleEndian(rec[8..]);
        }

        var headerDate = header.Length >= 0x14
            ? RecordLayout.JulianToDate(BinaryPrimitives.ReadUInt32LittleEndian(header[0x10..]))
            : null;
        // the estimate (histogram of all dates in the file, ~0.6 s in Debug) only when the header has no date
        var gameDate = headerDate is { Year: > 1990 and < 2200 } ? headerDate : EstimateDate(data);
        var clubs = ClubDirectory.Read(data, edition.ClubNames);
        var ownClub = clubs.FindClub(BadgeToName(ReadCString(header, 0x54, 0x40)));
        var ownTeam = (uint)ownClub;
        var fixtures = ownTeam == 0 || gameDate is not { } gd
            ? []
            : FixtureReader.ForTeam(data, ownTeam, gd.AddDays(-60), gd.AddDays(400));
        var sheets = new Dictionary<uint, TeamSheet>();
        if (ownTeam != 0)
        {
            foreach (var team in fixtures.Take(3).Select(f => f.Opponent(ownTeam)).Prepend(ownTeam).Distinct())
                if (TeamSheet.Read(data, team, players.ContainsKey) is { } sheet) sheets[team] = sheet;
        }
        // the own team record holds the squad (same set as the locator finds, 4 ms instead of 0.4 s / 4 s in Debug);
        // the full-file locator remains the fallback when the club or its record is not found
        var squadIds = sheets.TryGetValue(ownTeam, out var ownSheet) && ownSheet.Squad.Count >= SquadLocator.MinSquad
            ? ownSheet.Squad
            : SquadLocator.Find(data, players.Keys, (blockStart, blockEnd));
        // red cards and yellow-card bans of the own squad (separate list, found by shape)
        if (ownTeam != 0)
            foreach (var (id, games) in Suspensions.Find(data, squadIds.Where(players.ContainsKey).ToHashSet(), ownTeam & 0xFFFFFF))
                players[id].SuspendedGames = games;
        var contracts = ContractReader.Read(data, squadIds.Where(players.ContainsKey).ToList(), ownTeam, out var contractArea);
        ct.ThrowIfCancellationRequested();
        var allContracts = ContractReader.ReadAll(data, players, contractArea);
        // the league's first teams (team number 0) from the fixtures: their contracts are the salary market
        var leagueClubs = fixtures.Select(f => f.Opponent(ownTeam)).Append(ownTeam)
            .Where(t => t != 0 && t >> 24 == 0).Select(t => t & 0xFFFFFF).ToHashSet();
        var anchors = squadIds.Where(players.ContainsKey).ToList();
        var roster = ownTeam == 0 ? ClubRoster.Empty : ClubRoster.Read(data, anchors, (int)(ownTeam & 0xFFFFFF), players.ContainsKey);
        var marketValues = gameDate is { } mvDate
            ? MarketValueTable.Read(data, anchors, mvDate.Year, players.ContainsKey)
            : new Dictionary<uint, (int, double)>();
        return new SaveGame
        {
            FilePath = path,
            Edition = edition,
            FormatVersion = header.Length >= 8 ? BinaryPrimitives.ReadInt32LittleEndian(header) : 0,
            FormatBuild = header.Length >= 8 ? BinaryPrimitives.ReadInt32LittleEndian(header[4..]) : 0,
            SavedAt = File.GetLastWriteTime(path),
            ManagerName = ReadCString(header, 0x14, 0x40),
            ClubBadge = ReadCString(header, 0x54, 0x40),
            Players = players,
            Squad = squadIds.Distinct().Where(players.ContainsKey).Select(id => players[id]).ToList(),
            GameDate = gameDate,
            Clubs = clubs,
            OwnTeam = ownTeam,
            Fixtures = fixtures,
            TeamSheets = sheets,
            TrainingGoals = TrainingTable.Read(data, squadIds.Where(players.ContainsKey).ToList()),
            Contracts = contracts,
            LeagueContracts = allContracts
                .Where(kv => leagueClubs.Contains(kv.Value.Club) && (gameDate is not { } today || kv.Value.Contract.End >= today))
                .Select(kv => (kv.Key, kv.Value.Club, kv.Value.Contract)).ToList(),
            AllContracts = allContracts,
            Manager = ManagerRecord.Find(data, ReadCString(header, 0x14, 0x40), first, last),
            Teams = TeamDirectory.Read(data, ownTeam),
            Roster = roster,
            MarketValues = marketValues,
            FirstNames = first,
            LastNames = last,
            NameBlocks = nameBlocks,
        };
    }

    private static DateOnly? EstimateDate(byte[] data)
    {
        var dates = new GameDateEstimator();
        for (var align = 0; align < 4; align++)
            dates.AddWords(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(
                data.AsSpan(align, (data.Length - align) / 4 * 4)));
        return dates.EstimateDate();
    }

    /// <summary>The game may be writing the file while we read; open with shared access and retry.</summary>
    private static byte[] ReadShared(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var buf = new byte[fs.Length];
                fs.ReadExactly(buf);
                return buf;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(500);
            }
        }
    }

    public static byte[] Decompress(byte[] raw)
    {
        var z = raw.AsSpan().IndexOf(ZstdMagic);
        if (z < 0) throw new InvalidDataException(Loc.T("Err_NoZstd"));
        using var input = new MemoryStream(raw, z, raw.Length - z);
        using var dec = new DecompressionStream(input);
        using var output = new MemoryStream(raw.Length * 5);
        dec.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>"oldenburg.png" → "oldenburg" (matched case-insensitively against the club names).</summary>
    private static string BadgeToName(string badge) =>
        Path.GetFileNameWithoutExtension(badge).Replace('_', ' ');

    private static string ReadCString(ReadOnlySpan<byte> s, int offset, int max)
    {
        if (offset >= s.Length) return "";
        var slice = s.Slice(offset, Math.Min(max, s.Length - offset));
        var end = slice.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? slice : slice[..end]);
    }

    /// <summary>Find <c>[u64 count][count × 353-byte records]</c> by its signature.</summary>
    public static (int Start, int Count) FindPlayerBlock(byte[] data)
    {
        var limit = Math.Min(data.Length - 8, 96 * 1024 * 1024);
        var span = data.AsSpan();
        for (var p = 0; p < limit; p++)
        {
            // cheap pre-check: high 5 bytes of the u64 count are zero
            if (span[p + 3] != 0 || span[p + 4] != 0 || span[p + 5] != 0 || span[p + 6] != 0 || span[p + 7] != 0) continue;
            var n = BinaryPrimitives.ReadUInt64LittleEndian(span[p..]);
            if (n is < 10_000 or > 1_000_000) continue;
            var start = p + 8;
            if ((long)start + (long)n * RecordLayout.SaveRecordSize > data.Length) continue;
            var ok = true;
            for (var k = 0; k < 20 && ok; k++)
                ok = RecordLayout.IsPlausibleBirthJulian(RecordLayout.ReadBirthJulian(span.Slice(start + k * RecordLayout.SaveRecordSize)));
            if (ok) return (start, (int)n);
        }
        throw new InvalidDataException(Loc.T("Err_NoPlayers"));
    }

    /// <summary>The first-name pool is directly followed by the last-name pool; each is <c>[u64 count][count × (u64 len, utf8)]</c>.</summary>
    public static (List<string> First, List<string> Last) FindNamePools(byte[] data, int searchFrom)
    {
        var span = data.AsSpan();
        // a count of 1 000 … 1 000 000 is three bytes followed by five zero bytes: jump (vectorised) to the start of
        // each zero run instead of testing every byte (1.8 s → a few ms in Debug builds)
        ReadOnlySpan<byte> fiveZeros = [0, 0, 0, 0, 0];
        for (var q = searchFrom + 3; q < data.Length - 16;)
        {
            var hit = span[q..].IndexOf(fiveZeros);
            if (hit < 0) break;
            var z = q + hit;                       // first of at least five zero bytes
            var runEnd = span[z..].IndexOfAnyExcept((byte)0);
            q = runEnd < 0 ? data.Length : z + runEnd; // continue after this zero run
            var p = z - 3;
            if (p < searchFrom || p >= data.Length - 16) continue;
            var n = BinaryPrimitives.ReadUInt64LittleEndian(span[p..]);
            if (n is < 1000 or > 1_000_000) continue;
            if (!LooksLikePool(span, p + 8, (int)Math.Min(n, 32))) continue;
            var first = TryReadPool(span, p + 8, (int)n, out var end);
            if (first is null) continue;
            if (end + 8 > data.Length) continue;
            var n2 = BinaryPrimitives.ReadUInt64LittleEndian(span[end..]);
            if (n2 is < 1000 or > 1_000_000) continue;
            var last = TryReadPool(span, end + 8, (int)n2, out _);
            if (last is not null) return (first, last);
        }
        throw new InvalidDataException(Loc.T("Err_NoNames"));
    }

    /// <summary>Allocation-free check of the first entries: plausible lengths, printable bytes.</summary>
    private static bool LooksLikePool(ReadOnlySpan<byte> span, int p, int entries)
    {
        for (var i = 0; i < entries; i++)
        {
            if (p + 8 > span.Length) return false;
            var len = BinaryPrimitives.ReadUInt64LittleEndian(span[p..]);
            if (len > 100 || p + 8 + (int)len > span.Length) return false;
            foreach (var b in span.Slice(p + 8, (int)len)) if (b < 0x20) return false;
            if (len == 0 && i > 0) return false; // only entry 0 ("kein Name") may be empty
            p += 8 + (int)len;
        }
        return true;
    }

    private static List<string>? TryReadPool(ReadOnlySpan<byte> span, int p, int count, out int end)
    {
        var list = new List<string>(count);
        end = p;
        for (var i = 0; i < count; i++)
        {
            if (p + 8 > span.Length) return null;
            var len = BinaryPrimitives.ReadUInt64LittleEndian(span[p..]);
            if (len > 100 || p + 8 + (int)len > span.Length) return null;
            var bytes = span.Slice(p + 8, (int)len);
            foreach (var b in bytes) if (b < 0x20) return null;
            list.Add(Encoding.UTF8.GetString(bytes));
            p += 8 + (int)len;
        }
        end = p;
        return list;
    }
}
