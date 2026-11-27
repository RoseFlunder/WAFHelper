using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>
/// The game's market value history: one 24-byte record per player and year,
/// <c>+0 u32 ?, +4 u32 ?, +8 u32 player ID, +12 u32 year, +16 double market value (€)</c>, about four years per player
/// (fixture: 316 700 records, 0x102A_F043…). The value of the current year is the game's last yearly value, not the
/// live "Marktwert" column: on 27.11.2026 the squad list showed 0.6–1.6 × of it (Sinn 1.5 Mio vs. 950 000, Vukić 440 000
/// vs. 400 000, Tölle 1.3 Mio both) – good enough to judge what a player costs, not to the euro.
/// </summary>
public static class MarketValueTable
{
    public const int RecordSize = 24;
    private const int IdOffset = 8;

    /// <summary>Latest yearly market value per player; empty when the table is not found.</summary>
    public static IReadOnlyDictionary<uint, (int Year, double Value)> Read(ReadOnlySpan<byte> data, IEnumerable<uint> anchors,
        int year, Func<uint, bool> isPlayer)
    {
        Span<byte> pattern = stackalloc byte[8];
        foreach (var anchor in anchors.Take(8))
            foreach (var y in new[] { year, year - 1 })
            {
                BinaryPrimitives.WriteUInt32LittleEndian(pattern, anchor);
                BinaryPrimitives.WriteUInt32LittleEndian(pattern[4..], (uint)y);
                for (var from = 0; from < data.Length;)
                {
                    var hit = data[from..].IndexOf(pattern);
                    if (hit < 0) break;
                    var p = from + hit - IdOffset;
                    from += hit + 1;
                    if (!IsRecord(data, p, isPlayer) || !IsRecord(data, p + RecordSize, isPlayer) && !IsRecord(data, p - RecordSize, isPlayer)) continue;
                    var start = p;
                    while (IsRecord(data, start - RecordSize, isPlayer)) start -= RecordSize;
                    var end = p;
                    while (IsRecord(data, end + RecordSize, isPlayer)) end += RecordSize;
                    if ((end - start) / RecordSize < 1000) continue;
                    var result = new Dictionary<uint, (int, double)>();
                    for (var q = start; q <= end; q += RecordSize)
                    {
                        var id = BinaryPrimitives.ReadUInt32LittleEndian(data[(q + IdOffset)..]);
                        var yr = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[(q + 12)..]);
                        var v = BinaryPrimitives.ReadDoubleLittleEndian(data[(q + 16)..]);
                        if (!result.TryGetValue(id, out var old) || old.Item1 <= yr) result[id] = (yr, v);
                    }
                    return result;
                }
            }
        return new Dictionary<uint, (int, double)>();
    }

    private static bool IsRecord(ReadOnlySpan<byte> data, int p, Func<uint, bool> isPlayer)
    {
        if (p < 0 || p + RecordSize > data.Length) return false;
        var id = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + IdOffset)..]);
        var yr = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 12)..]);
        var v = BinaryPrimitives.ReadDoubleLittleEndian(data[(p + 16)..]);
        return yr is >= 1990 and <= 2200 && isPlayer(id) && double.IsFinite(v) && v is >= 0 and < 1e10;
    }
}
