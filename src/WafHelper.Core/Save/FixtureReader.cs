using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>A scheduled (not yet played) match.</summary>
/// <param name="Matchday">1-based matchday within the competition.</param>
public sealed record Fixture(DateOnly Date, uint Home, uint Away, int Stadium, int MatchNumber, int Matchday)
{
    public bool Involves(uint team) => Home == team || Away == team;
    public bool IsHome(uint team) => Home == team;
    public uint Opponent(uint team) => Home == team ? Away : Home;
}

/// <summary>
/// Reads match records from the save. Each is 60 bytes; relative to the date field <c>D</c> (u32 Julian day):
/// <c>D+4</c> home team, <c>D+8</c> away team, <c>D+12</c> home team again, <c>D+16</c> stadium,
/// <c>D+48</c> match number, <c>D+52</c> matchday (0-based). Played matches are removed from the list.
/// Team references: low 24 bits club ID, high byte team number (see <see cref="ClubDirectory"/>).
/// </summary>
public static class FixtureReader
{
    private const int RecordTail = 56;

    /// <summary>All upcoming matches of <paramref name="team"/> between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public static IReadOnlyList<Fixture> ForTeam(ReadOnlySpan<byte> data, uint team, DateOnly from, DateOnly to)
    {
        var lo = (uint)RecordLayout.ToJulian(from);
        var hi = (uint)RecordLayout.ToJulian(to);
        var found = new Dictionary<(DateOnly, uint, uint), Fixture>();
        // Julian days ~2.46M = 0x0025_xxxx: jump (vectorised) to every 0x25 byte and test the date ending there
        for (var p = data.IndexOf((byte)0x25); p >= 0; )
        {
            var q = p - 2;
            var next = data[(p + 1)..].IndexOf((byte)0x25);
            p = next < 0 ? -1 : p + 1 + next;
            if (q < 4 || q + RecordTail > data.Length || data[q + 3] != 0) continue;
            var jd = BinaryPrimitives.ReadUInt32LittleEndian(data[q..]);
            if (jd < lo || jd > hi) continue;
            var home = BinaryPrimitives.ReadUInt32LittleEndian(data[(q + 4)..]);
            var away = BinaryPrimitives.ReadUInt32LittleEndian(data[(q + 8)..]);
            if (home != team && away != team) continue;
            if (home == away || BinaryPrimitives.ReadUInt32LittleEndian(data[(q + 12)..]) != home) continue;
            if (!IsTeamRef(home) || !IsTeamRef(away)) continue;
            var stadium = BinaryPrimitives.ReadInt32LittleEndian(data[(q + 16)..]);
            var number = BinaryPrimitives.ReadInt32LittleEndian(data[(q + 48)..]);
            var matchday = BinaryPrimitives.ReadInt32LittleEndian(data[(q + 52)..]);
            if (matchday is < 0 or > 100 || number is < 0 or > 10_000) continue;
            var date = RecordLayout.JulianToDate(jd)!.Value;
            found.TryAdd((date, home, away), new Fixture(date, home, away, stadium, number, matchday + 1));
        }
        return found.Values.OrderBy(f => f.Date).ToList();
    }

    private static bool IsTeamRef(uint v) => (v & 0xFFFFFF) is > 0 and < 10_000 && v >> 24 < 8;
}
