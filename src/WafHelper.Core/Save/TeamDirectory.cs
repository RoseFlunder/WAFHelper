using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>Country and league of a team (first or second team).</summary>
/// <param name="Country">Country ID (<c>ID_LAND_n</c>), team record byte +12.</param>
/// <param name="League">League key: country &lt;&lt; 24 | league number within the country (0 = top league), team record +368;
/// 0 when the team plays in no league.</param>
public sealed record TeamInfo(int Country, uint League)
{
    public int LeagueCountry => (int)(League >> 24);
    public int LeagueNumber => (int)(League & 0xFFFFFF);
}

/// <summary>
/// Country and league of every team, from the team records (research/SAVEFORMAT.md "Clubs, teams and fixtures"):
/// <c>[u32 team ref][u32 0][u32 team ref][u8 country]…</c>, league key (country &lt;&lt; 24 | number) at +368 (+372 holds
/// the same key, probably next season's). Records have different lengths (they hold lists); first-team and second-team
/// records lie in one area of ≈ 35 MB (fixture ≈ 0x5000000…0x7200000), which is scanned around the own team's record.
/// Verified 27.11.2026: Oldenburg 43 / 0x2B000002 (3. Liga), Preussen Dortmund 2 the same; the league matches the
/// competition of the fixtures (match record D+40) for 1 483 of 1 493 first teams, the country the editor database for
/// 1 719 of 1 728 clubs.
/// </summary>
public static class TeamDirectory
{
    private const int CountryOffset = 12, LeagueOffset = 368;
    private const int ScanBefore = 40 << 20, ScanAfter = 60 << 20;

    /// <param name="ownTeam">Team reference of the manager's first team (anchor of the scan).</param>
    public static IReadOnlyDictionary<uint, TeamInfo> Read(ReadOnlySpan<byte> data, uint ownTeam)
    {
        var result = new Dictionary<uint, TeamInfo>();
        var anchor = FindOwn(data, ownTeam);
        if (anchor < 0) return result;
        var from = Math.Max(0, anchor - ScanBefore);
        var to = Math.Min(data.Length - LeagueOffset - 4, anchor + ScanAfter);
        for (var p = from; p < to; p++)
        {
            var team = BinaryPrimitives.ReadUInt32LittleEndian(data[p..]);
            if (team == 0 || (team & 0xFFFFFF) > 4095 || team >> 24 > 7) continue;
            if (BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 8)..]) != team
                || BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 4)..]) != 0) continue;
            if (Decode(data, p) is not { } info) continue;
            if (!result.TryGetValue(team, out var old) || old.League == 0 && info.League != 0) result[team] = info;
        }
        return result;
    }

    private static TeamInfo? Decode(ReadOnlySpan<byte> data, int p)
    {
        int country = data[p + CountryOffset];
        if (country is 0 or > 250) return null;
        var league = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + LeagueOffset)..]);
        // the league belongs to the team's country (or there is none); anything else is not a team record
        if (league != 0 && (league >> 24 != country || (league & 0xFFFFFF) > 64)) return null;
        return new TeamInfo(country, league);
    }

    private static int FindOwn(ReadOnlySpan<byte> data, uint team)
    {
        if (team == 0) return -1;
        Span<byte> pattern = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(pattern, team);
        BinaryPrimitives.WriteUInt32LittleEndian(pattern[4..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(pattern[8..], team);
        for (var from = 0; from < data.Length - LeagueOffset - 4;)
        {
            var hit = data[from..].IndexOf(pattern);
            if (hit < 0) return -1;
            var p = from + hit;
            from = p + 1;
            if (p + LeagueOffset + 4 <= data.Length && Decode(data, p) is { League: not 0 }) return p;
        }
        return -1;
    }
}
