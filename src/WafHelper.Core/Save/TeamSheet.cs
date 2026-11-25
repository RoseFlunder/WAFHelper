using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>The game's tactical profile of a team ("Taktisches Profil"), all values 0–100.</summary>
public sealed record TacticalProfile(
    int Philosophy,
    IReadOnlyList<int> PhilosophyLevels,
    int Counter, int Pressing, int CounterPressing, int LowCrosses, int Crosses, int FreeKicks,
    int CornersShort, int CornersBox, int CornersEdge, int LongShots, int Dribbling, int Diving,
    int AttacksCentre, int AttacksWide, int Outnumbering, int Outnumbered, int OffsideTrap)
{
    public const int PhilosophyCount = 9;

    /// <summary>Training level of the active philosophy.</summary>
    public int PhilosophyLevel => Philosophy >= 0 && Philosophy < PhilosophyLevels.Count ? PhilosophyLevels[Philosophy] : 0;
}

/// <summary>
/// A team's sheet from its team record: expected lineup (as the game shows it for the next match), bench,
/// squad and tactical profile.
/// <para>
/// Every team (first and second teams alike) has a record starting with <c>[team ref][0][team ref]</c>;
/// offsets from that start: +28 11 starter IDs, +72 11 × (across, depth) u32, +172 bench IDs (up to 11, then 0),
/// +330 active philosophy (byte), +332 17 tactic bytes, +349 9 philosophy training levels, +380 squad IDs (until 0).
/// Verified against the in-game lineup and tactical profile of Preussen Dortmund 2 and the own team's
/// training state (save 24.11.2026).
/// </para>
/// </summary>
public sealed record TeamSheet(
    uint Team,
    int Stadium,
    IReadOnlyList<uint> Lineup,
    IReadOnlyList<(int Across, int Depth)> LineupPositions,
    IReadOnlyList<uint> Bench,
    IReadOnlyList<uint> Squad,
    TacticalProfile? Tactics)
{
    private const int LineupOffset = 28, PositionsOffset = 72, BenchOffset = 172, BenchMax = 11;
    private const int PhilosophyOffset = 330, TacticsOffset = 332, PhilosophyLevelsOffset = 349, SquadOffset = 380;
    private const int SquadMax = 60;

    /// <summary>Finds and decodes the record of <paramref name="team"/>; null if not found.</summary>
    public static TeamSheet? Read(ReadOnlySpan<byte> data, uint team, Func<uint, bool> isPlayer)
    {
        Span<byte> pattern = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(pattern, team);
        BinaryPrimitives.WriteUInt32LittleEndian(pattern[4..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(pattern[8..], team);

        var from = 0;
        while (from < data.Length)
        {
            var idx = data[from..].IndexOf(pattern);
            if (idx < 0) return null;
            var start = from + idx;
            from = start + 1;
            if (start + SquadOffset + 4 * SquadMax > data.Length) continue;
            var rec = data[start..];
            var lineup = ReadIds(rec[LineupOffset..], 11, isPlayer);
            if (lineup.Count != 11 || lineup.Distinct().Count() != 11) continue;

            var positions = new List<(int, int)>(11);
            for (var i = 0; i < 11; i++)
            {
                var across = BinaryPrimitives.ReadInt32LittleEndian(rec[(PositionsOffset + 8 * i)..]);
                var depth = BinaryPrimitives.ReadInt32LittleEndian(rec[(PositionsOffset + 8 * i + 4)..]);
                positions.Add((Math.Clamp(across, 0, 1000), Math.Clamp(depth, 0, 1000)));
            }

            return new TeamSheet(team,
                BinaryPrimitives.ReadInt32LittleEndian(rec[20..]),
                lineup,
                positions,
                ReadIds(rec[BenchOffset..], BenchMax, isPlayer),
                ReadIds(rec[SquadOffset..], SquadMax, isPlayer),
                ReadTactics(rec));
        }
        return null;
    }

    private static List<uint> ReadIds(ReadOnlySpan<byte> s, int max, Func<uint, bool> isPlayer)
    {
        var list = new List<uint>(max);
        for (var i = 0; i < max; i++)
        {
            var id = BinaryPrimitives.ReadUInt32LittleEndian(s[(4 * i)..]);
            if (!isPlayer(id)) break;
            list.Add(id);
        }
        return list;
    }

    private static TacticalProfile? ReadTactics(ReadOnlySpan<byte> rec)
    {
        var t = rec.Slice(TacticsOffset, 17);
        var levels = rec.Slice(PhilosophyLevelsOffset, TacticalProfile.PhilosophyCount);
        int philosophy = rec[PhilosophyOffset];
        foreach (var b in t) if (b > 100) return null;
        foreach (var b in levels) if (b > 100) return null;
        if (philosophy >= TacticalProfile.PhilosophyCount) return null;
        return new TacticalProfile(philosophy, levels.ToArray().Select(b => (int)b).ToList(),
            Counter: t[0], Pressing: t[1], CounterPressing: t[2], LowCrosses: t[3], Crosses: t[4], FreeKicks: t[5],
            CornersShort: t[6], CornersBox: t[7], CornersEdge: t[8], LongShots: t[9], Dribbling: t[10], Diving: t[11],
            AttacksCentre: t[12], AttacksWide: t[13], Outnumbering: t[14], Outnumbered: t[15], OffsideTrap: t[16]);
    }
}
