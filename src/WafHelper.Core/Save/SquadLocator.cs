using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>
/// Finds the manager's current squad in the decompressed save.
/// <list type="bullet">
/// <item>Every club has ~9 consecutive lists (u32 player IDs, any byte alignment) holding the same set of
/// ~20–30 players in different orders.</item>
/// <item>Shortly before the player block the save stores a sorted list of every player ID that ever played for
/// the manager's club ("club history").</item>
/// </list>
/// The squad is the repeating ID set with the largest overlap with the club history.
/// </summary>
public static class SquadLocator
{
    public const int MinSquad = 16;
    private const int MaxSquad = 40, MinRepeats = 3;
    private const int HistorySearchWindow = 256 * 1024;

    public static IReadOnlyList<uint> Find(byte[] data, IEnumerable<uint> playerIds, (int Start, int End) playerBlock)
    {
        var ids = playerIds.ToArray();
        if (ids.Length == 0) return [];
        var valid = new bool[ids.Max() + 1];
        foreach (var id in ids) valid[id] = true;
        bool IsId(uint v) => v != 0 && v < valid.Length && valid[v];

        var history = FindClubHistory(data, playerBlock.Start, IsId);
        if (history.Count == 0) return [];

        var span = data.AsSpan();
        var groups = new Dictionary<string, (int Offset, uint[] List, int Count)>();
        var run = new List<uint>(MaxSquad + 1);
        var seen = new HashSet<uint>();

        for (var p = 0; p + 4 <= data.Length;)
        {
            if (p >= playerBlock.Start && p < playerBlock.End) { p = playerBlock.End; continue; }
            var v = BinaryPrimitives.ReadUInt32LittleEndian(span[p..]);
            // quick reject: only runs that start with a former/current player of our club are interesting
            if (!IsId(v) || !history.Contains(v)) { p++; continue; }

            run.Clear(); seen.Clear();
            var q = p;
            while (q + 4 <= data.Length && run.Count <= MaxSquad)
            {
                var w = BinaryPrimitives.ReadUInt32LittleEndian(span[q..]);
                if (!IsId(w) || !seen.Add(w)) break;
                run.Add(w);
                q += 4;
            }

            if (run.Count is >= MinSquad and <= MaxSquad && run.Count(history.Contains) * 10 >= run.Count * 8)
            {
                var key = string.Join(',', run.OrderBy(x => x));
                groups[key] = groups.TryGetValue(key, out var g) ? g with { Count = g.Count + 1 } : (p, run.ToArray(), 1);
                p = q;
            }
            else
            {
                p++;
            }
        }

        var best = groups.Values
            .Where(g => g.Count >= MinRepeats)
            .OrderByDescending(g => g.List.Count(history.Contains))
            .ThenByDescending(g => g.Count)
            .ThenByDescending(g => g.Offset) // later in file = more recent list
            .FirstOrDefault();
        return best.List ?? [];
    }

    /// <summary>Longest strictly ascending u32 run (mostly valid IDs) in the window before the player block.</summary>
    internal static HashSet<uint> FindClubHistory(byte[] data, int playerBlockStart, Func<uint, bool> isId)
    {
        var span = data.AsSpan();
        var from = Math.Max(0, playerBlockStart - HistorySearchWindow);
        var best = new List<uint>();
        for (var align = 0; align < 4; align++)
        {
            var cur = new List<uint>();
            for (var p = from + align; p + 4 <= playerBlockStart; p += 4)
            {
                var v = BinaryPrimitives.ReadUInt32LittleEndian(span[p..]);
                var ascending = cur.Count == 0 || v > cur[^1];
                if (v != 0 && v != uint.MaxValue && ascending && v < 50_000_000) cur.Add(v);
                else
                {
                    Consider(cur);
                    cur = v != 0 && v != uint.MaxValue && v < 50_000_000 ? [v] : [];
                }
            }
            Consider(cur);
        }
        return [.. best.Where(isId)];

        void Consider(List<uint> run)
        {
            if (run.Count >= MinSquad && run.Count(isId) * 10 >= run.Count * 7 && run.Count > best.Count)
                best = [.. run];
        }
    }
}
