using System.Buffers.Binary;
using System.Text;

namespace WafHelper.Core.Save;

/// <summary>
/// Club and team names from the string pool at the start of the save.
/// <para>
/// A team reference is a u32: low 24 bits = club ID, high byte = team number (0 = first team, 1 = second team).
/// The pool lists the club names in ID order (entry k = club k+1), followed by <c>ownteam1…4</c>, country names,
/// short names, 3-letter codes, <c>DUM1…4</c> and then the second-team names in the same order ("Mainz 2").
/// </para>
/// <para>
/// 8 club IDs have no entry (filler clubs in 8-team leagues whose name list is short); they shift every later
/// name by one. Their positions were determined from the fixtures (league ↔ country of the names) and verified
/// against the in-game schedules of the 1./2./3. Liga and the Regionalligen West and Nord.
/// </para>
/// </summary>
public sealed class ClubDirectory
{
    /// <summary>Club IDs without a name entry (WAF2024 start database).</summary>
    public static readonly IReadOnlyList<int> UnnamedClubIds = [375, 982, 1057, 1058, 1137, 1161, 1169, 1273];

    /// <summary>Number of club names before <c>ownteam1</c> in the database the gaps above belong to.</summary>
    private const int KnownClubNameCount = 1759;

    private readonly List<string> _pool;
    private readonly int _clubCount;   // entries before "ownteam1" (plus the 4 ownteam slots)
    private readonly int _secondTeamStart;
    private readonly int[] _gaps;

    private ClubDirectory(List<string> pool, int clubCount, int secondTeamStart, int[] gaps)
    {
        _pool = pool;
        _clubCount = clubCount;
        _secondTeamStart = secondTeamStart;
        _gaps = gaps;
    }

    public static ClubDirectory Empty { get; } = new([], 0, -1, []);

    public bool IsEmpty => _clubCount == 0;

    /// <summary>Reads the pool <c>[u64 byte size][NUL-terminated strings, 4-byte aligned]</c> near the start of the data.</summary>
    public static ClubDirectory Read(ReadOnlySpan<byte> data)
    {
        var limit = Math.Min(data.Length - 16, 64 * 1024);
        for (var p = 0; p < limit; p += 4)
        {
            var size = BinaryPrimitives.ReadUInt64LittleEndian(data[p..]);
            if (size is < 10_000 or > 2_000_000 || p + 8 + (long)size > data.Length) continue;
            var pool = ReadStrings(data.Slice(p + 8, (int)size));
            var own = pool.IndexOf("ownteam1");
            var dum = pool.FindIndex(s => s.StartsWith("DUM4", StringComparison.Ordinal));
            if (own < 100 || dum < own) continue;
            var gaps = own == KnownClubNameCount ? UnnamedClubIds.ToArray() : [];
            return new ClubDirectory(pool, own + 4, dum + 1, gaps);
        }
        return Empty;
    }

    private static List<string> ReadStrings(ReadOnlySpan<byte> s)
    {
        var list = new List<string>(8000);
        var p = 0;
        while (p < s.Length)
        {
            var end = s[p..].IndexOf((byte)0);
            if (end < 0) break;
            list.Add(Encoding.UTF8.GetString(s.Slice(p, end)).TrimEnd());
            p = (p + end + 4) & ~3;
        }
        return list;
    }

    public static int ClubId(uint teamRef) => (int)(teamRef & 0xFFFFFF);
    public static int TeamNumber(uint teamRef) => (int)(teamRef >> 24);

    /// <summary>Index into the name list for a club ID, or -1 for clubs without a name.</summary>
    private int NameIndex(int clubId)
    {
        if (clubId <= 0 || _gaps.Contains(clubId)) return -1;
        var idx = clubId - 1 - _gaps.Count(g => g < clubId);
        return idx < _clubCount ? idx : -1;
    }

    /// <summary>Display name of a team ("Preussen Dortmund 2" for team number 1).</summary>
    public string TeamName(uint teamRef)
    {
        var club = ClubId(teamRef);
        var team = TeamNumber(teamRef);
        var idx = NameIndex(club);
        if (idx < 0) return $"#{club}" + (team > 0 ? $" ({team + 1})" : "");
        if (team == 1 && _secondTeamStart >= 0 && _secondTeamStart + idx < _pool.Count)
            return _pool[_secondTeamStart + idx];
        return team == 0 ? _pool[idx] : $"{_pool[idx]} {team + 1}";
    }

    /// <summary>Club ID for an exact first-team name (e.g. derived from the badge file), or 0.</summary>
    public int FindClub(string name)
    {
        for (var i = 0; i < Math.Min(_clubCount, _pool.Count); i++)
        {
            if (!string.Equals(_pool[i], name, StringComparison.OrdinalIgnoreCase)) continue;
            var id = i + 1;
            foreach (var g in _gaps.Order()) if (g <= id) id++;
            return id;
        }
        return 0;
    }
}
