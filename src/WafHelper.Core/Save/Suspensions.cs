using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>
/// The game's list of suspensions (red cards, yellow-card bans): 16-byte entries
/// <c>u32 player, u32 club, u8 games, u8 ?, 00 00, u8 ?, 00, u8 0|1, u8 league</c> – no count or fixed offset known, so
/// the own squad's entries are found by shape: player ID of the squad, followed by the own club ID and the entry
/// layout. Packed in the save (any byte offset), 4-byte aligned in memory. Found 27.11.2026 with Ilić (red card,
/// 2 games): <c>c2 99 00 00 | 16 00 00 00 | 02 01 00 00 02 00 00 2b</c>; the meaning of the other small fields
/// (card type, matchday?) is still open. See research/SAVEFORMAT.md "Suspensions".
/// </summary>
public static class Suspensions
{
    public const int EntrySize = 16;

    /// <summary>Games still suspended when <paramref name="entry"/> is a ban entry of <paramref name="club"/>, else null.</summary>
    public static int? Decode(ReadOnlySpan<byte> entry, uint club)
    {
        if (entry.Length < EntrySize || BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]) != club) return null;
        var e = entry.Slice(8, 8);
        if (e[0] > 9 || e[1] is < 1 or > 9 || e[2] != 0 || e[3] != 0 || e[5] != 0 || e[6] > 1 || e[7] == 0) return null;
        return e[0];
    }

    /// <summary>Remaining suspended games of the squad players with an entry in <paramref name="data"/> (the decompressed save).</summary>
    public static Dictionary<uint, int> Find(ReadOnlySpan<byte> data, IReadOnlySet<uint> squad, uint club)
    {
        var result = new Dictionary<uint, int>();
        if (squad.Count == 0) return result;
        Span<byte> clubBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(clubBytes, club);
        // every entry has the club ID at +4: jump from one occurrence of it to the next (vectorised search)
        var from = 4;
        while (from < data.Length)
        {
            var hit = data[from..].IndexOf(clubBytes);
            if (hit < 0) break;
            var at = from + hit - 4;
            from += hit + 1;
            if (at + EntrySize > data.Length) break;
            var id = BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
            if (!squad.Contains(id) || Decode(data.Slice(at, EntrySize), club) is not { } games) continue;
            result[id] = Math.Max(result.GetValueOrDefault(id), games);
        }
        return result;
    }
}
