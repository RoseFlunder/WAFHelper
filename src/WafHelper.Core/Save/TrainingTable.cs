using System.Buffers.Binary;
using WafHelper.Core.Model;

namespace WafHelper.Core.Save;

/// <summary>A player's current training goal as the game shows it under "Aktuelle Trainingsziele".</summary>
/// <param name="Progress">Progress towards the next level of <paramref name="Skill"/> in percent (0–100).</param>
/// <param name="Date">Date stored with the entry (the day of the last training update).</param>
public sealed record CurrentTrainingGoal(Skill Skill, int Progress, DateOnly? Date);

/// <summary>
/// The club's training table: one 16-byte entry per player, sorted by ID (research/SAVEFORMAT.md "Training goals").
/// <c>+0 u32 player ID · +4 u32 Julian day · +8 u8 progress (previous) · +9 u8 progress % · +10 u8 current goal
/// (skill enum) · +11, +12 u8 unknown · +13 u8 skill (follows the goal after the next training day) · +14 0</c>.
/// Found by changing Božić's goal from Kreativität (23) to Ausdauer (6) in the running game; verified against the
/// profiles of Božić (82 %), Ilić (16 %), Sinn (49 %) and Vukić (90 %). Not 4-byte aligned in the save, 16-byte
/// aligned in RAM; only the following goals (2–5) are not in it.
/// </summary>
public static class TrainingTable
{
    public const int EntrySize = 16;

    /// <summary>Decodes one entry starting at the player ID; null when it is not a plausible entry for <paramref name="id"/>.</summary>
    public static CurrentTrainingGoal? Decode(ReadOnlySpan<byte> e, uint id)
    {
        if (e.Length < EntrySize || BinaryPrimitives.ReadUInt32LittleEndian(e) != id) return null;
        var jd = BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
        if (!IsPlausibleJulian(jd) || e[8] > 100 || e[9] > 100 || e[10] is 0 or > 37 || e[14] != 0) return null;
        return new CurrentTrainingGoal((Skill)e[10], e[9], RecordLayout.JulianToDate(jd));
    }

    private static bool IsPlausibleJulian(uint jd) => jd is >= 2_440_000 and <= 2_475_000;

    /// <summary>
    /// Finds the entries of <paramref name="squad"/> in the decompressed save: the 64 KB window holding entries of
    /// the most squad players wins (other copies of IDs and dates elsewhere are rare and scattered).
    /// </summary>
    public static IReadOnlyDictionary<uint, CurrentTrainingGoal> Read(byte[] data, IReadOnlyCollection<uint> squad)
    {
        if (squad.Count == 0) return new Dictionary<uint, CurrentTrainingGoal>();
        var max = squad.Max();
        var inSquad = new bool[max + 1];
        foreach (var id in squad) inSquad[id] = true;

        var hits = new List<(int Offset, uint Id, CurrentTrainingGoal Goal)>();
        var span = data.AsSpan();
        // every plausible Julian day (0x253B40…0x25C4D8) has 0x25 as its third byte: find those with the vectorised
        // IndexOf (fast in Debug builds too), then check the entry starting 6 bytes earlier
        for (var p = span.IndexOf((byte)0x25); p >= 0; )
        {
            var i = p - 6;
            if (i >= 0 && i + EntrySize <= span.Length && span[p + 1] == 0)
            {
                var id = BinaryPrimitives.ReadUInt32LittleEndian(span[i..]);
                if (id <= max && inSquad[id] && Decode(span.Slice(i, EntrySize), id) is { } goal) hits.Add((i, id, goal));
            }
            var next = span[(p + 1)..].IndexOf((byte)0x25);
            p = next < 0 ? -1 : p + 1 + next;
        }
        if (hits.Count == 0) return new Dictionary<uint, CurrentTrainingGoal>();

        const int window = 64 * 1024;
        var best = hits.Select(h => (Start: h.Offset,
                Players: hits.Where(x => x.Offset >= h.Offset && x.Offset < h.Offset + window).Select(x => x.Id).Distinct().Count()))
            .MaxBy(x => x.Players);
        return hits.Where(h => h.Offset >= best.Start && h.Offset < best.Start + window)
            .GroupBy(h => h.Id).ToDictionary(g => g.Key, g => g.First().Goal);
    }
}
