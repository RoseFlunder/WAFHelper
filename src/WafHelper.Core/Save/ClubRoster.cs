using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>Team of a club a player belongs to (the save's team byte; the editor DB numbers the youth teams 2 and 3).</summary>
public enum SquadTeam : byte { First = 0, Second = 1, U19 = 5, U17 = 6 }

/// <param name="Club">Club ID (as in <see cref="ClubDirectory"/>).</param>
/// <param name="Team">Team the player is in now.</param>
/// <param name="Origin">Second team byte: the team he came from (own youth players promoted to the first team keep U19).</param>
/// <param name="Shirt">Shirt number (0 = none, youth teams).</param>
public sealed record Membership(int Club, SquadTeam Team, SquadTeam Origin, int Shirt);

/// <summary>
/// The players of every club and team (research/SAVEFORMAT.md "Club roster"). One table of 12-byte entries, grouped by
/// club: <c>+0 u32 player ID (0x7FFFFFFF = free shirt number) · +4 u16 club ID, u8 team, u8 origin team ·
/// +8 u8 9, u8 shirt number</c>. Found 27.11.2026 next to the own second team's players; covers 83 153 of 84 861
/// players in 1 771 clubs (fixture season 2027/28: first team 24, second team 6, U19 5, U17 13 players, matching the game).
/// Players missing from it have no club.
/// </summary>
public sealed class ClubRoster
{
    public const int EntrySize = 12;
    private const uint FreeSlot = 0x7FFF_FFFF;

    public static ClubRoster Empty { get; } = new(new Dictionary<uint, Membership>());

    public IReadOnlyDictionary<uint, Membership> ByPlayer { get; }

    private ClubRoster(IReadOnlyDictionary<uint, Membership> byPlayer) => ByPlayer = byPlayer;

    public bool IsEmpty => ByPlayer.Count == 0;

    public Membership? Of(uint player) => ByPlayer.GetValueOrDefault(player);

    /// <summary>Players of one team of a club.</summary>
    public IEnumerable<uint> Members(int club, SquadTeam team) =>
        ByPlayer.Where(kv => kv.Value.Club == club && kv.Value.Team == team).Select(kv => kv.Key);

    /// <summary>
    /// Finds the table through an entry of a known player of <paramref name="club"/> (e.g. the own first team) and reads it
    /// completely. Empty when no anchor is found.
    /// </summary>
    public static ClubRoster Read(ReadOnlySpan<byte> data, IEnumerable<uint> anchors, int club, Func<uint, bool> isPlayer)
    {
        Span<byte> pattern = stackalloc byte[6];
        foreach (var anchor in anchors.Take(8))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pattern, anchor);
            BinaryPrimitives.WriteUInt16LittleEndian(pattern[4..], (ushort)club);
            for (var from = 0; from < data.Length;)
            {
                var hit = data[from..].IndexOf(pattern);
                if (hit < 0) break;
                var p = from + hit;
                from = p + 1;
                if (!IsEntry(data, p, isPlayer) || !IsEntry(data, p - EntrySize, isPlayer) || !IsEntry(data, p + EntrySize, isPlayer)) continue;
                var start = p;
                while (IsEntry(data, start - EntrySize, isPlayer)) start -= EntrySize;
                var end = p;
                while (IsEntry(data, end + EntrySize, isPlayer)) end += EntrySize;
                if ((end - start) / EntrySize < 1000) continue; // a copy of one club's list, not the table
                var result = new Dictionary<uint, Membership>((end - start) / EntrySize + 1);
                for (var q = start; q <= end; q += EntrySize)
                {
                    var id = BinaryPrimitives.ReadUInt32LittleEndian(data[q..]);
                    if (id == FreeSlot) continue;
                    result[id] = new Membership(
                        BinaryPrimitives.ReadUInt16LittleEndian(data[(q + 4)..]),
                        (SquadTeam)data[q + 6], (SquadTeam)data[q + 7], data[q + 9]);
                }
                return new ClubRoster(result);
            }
        }
        return Empty;
    }

    private static bool IsEntry(ReadOnlySpan<byte> data, int p, Func<uint, bool> isPlayer)
    {
        if (p < 0 || p + EntrySize > data.Length) return false;
        var id = BinaryPrimitives.ReadUInt32LittleEndian(data[p..]);
        var club = BinaryPrimitives.ReadUInt16LittleEndian(data[(p + 4)..]);
        var team = data[p + 6];
        var origin = data[p + 7];
        return (id == FreeSlot || isPlayer(id)) && club is > 0 and < 4096 && team <= 6 && origin <= 6
               && data[p + 10] == 0 && data[p + 11] == 0;
    }
}
