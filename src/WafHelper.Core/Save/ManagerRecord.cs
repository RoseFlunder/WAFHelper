using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>The manager's person record (research/SAVEFORMAT.md "Manager").</summary>
/// <param name="Id">Person ID (0x78FFD in the fixture; the same ID appears next to the club's records).</param>
/// <param name="Nationality">Country ID (<c>ID_LAND_n</c>).</param>
/// <param name="Languages">Languages the manager speaks (<c>ID_SPRACHEN_n</c>).</param>
public sealed record ManagerRecord(uint Id, int Nationality, IReadOnlyList<int> Languages)
{
    private const int NameBlockOffset = 8, NationalityOffset = 16, LanguagesOffset = 22, MaxLanguages = 5;

    /// <summary>
    /// Finds the manager's person record by his name (from the save header): the 36-bit name block
    /// (first-name index | last-name index &lt;&lt; 18, as in the player records) at +8, a u64 ID at +0, the
    /// nationality at +16 and up to five language IDs from +22 (staff records, stride 344). Found 27.11.2026:
    /// the own manager, nationality and languages as in the game's manager profile.
    /// </summary>
    public static ManagerRecord? Find(ReadOnlySpan<byte> data, string managerName, IReadOnlyList<string> firstNames, IReadOnlyList<string> lastNames)
    {
        var space = managerName.LastIndexOf(' ');
        if (space <= 0) return null;
        var first = managerName[..space].Trim();
        var last = managerName[(space + 1)..].Trim();
        var firstIdx = Indices(firstNames, first);
        var lastIdx = Indices(lastNames, last);
        Span<byte> pattern = stackalloc byte[4];
        foreach (var f in firstIdx)
            foreach (var l in lastIdx)
            {
                // 36-bit block: keep it 64-bit; indices are non-negative, cast via uint (no sign extension)
                var block = (ulong)(uint)f | ((ulong)(uint)l << 18);
                BinaryPrimitives.WriteUInt32LittleEndian(pattern, (uint)block);
                for (var from = 0; from < data.Length;)
                {
                    var hit = data[from..].IndexOf(pattern);
                    if (hit < 0) break;
                    var p = from + hit;
                    from = p + 1;
                    var start = p - NameBlockOffset;
                    if (start < 0 || start + LanguagesOffset + MaxLanguages > data.Length) continue;
                    if ((BinaryPrimitives.ReadUInt64LittleEndian(data[p..]) & ((1UL << 36) - 1)) != block) continue;
                    var id = BinaryPrimitives.ReadUInt64LittleEndian(data[start..]);
                    if (id is 0 or > uint.MaxValue) continue;
                    int nationality = data[start + NationalityOffset];
                    if (nationality is 0 or > 250) continue;
                    var langs = new List<int>();
                    var ok = true;
                    foreach (var b in data.Slice(start + LanguagesOffset, MaxLanguages))
                    {
                        if (b == 0) break;
                        if (b > 200) { ok = false; break; }
                        langs.Add(b);
                    }
                    if (!ok || langs.Count == 0) continue;
                    return new ManagerRecord((uint)id, nationality, langs);
                }
            }
        return null;
    }

    private static List<int> Indices(IReadOnlyList<string> pool, string name)
    {
        var list = new List<int>();
        for (var i = 0; i < pool.Count; i++)
            if (string.Equals(pool[i], name, StringComparison.Ordinal)) list.Add(i);
        // names added by the player (own manager) sit at the end of the pool: try those first
        list.Reverse();
        return list;
    }
}
