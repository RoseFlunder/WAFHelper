using System.Buffers.Binary;

namespace WafHelper.Core.Save;

/// <summary>
/// A player's contract with the own club (research/SAVEFORMAT.md "Contracts"), labelled from the game's contract screen
/// (Vukić: Handgeld 0 €, Grundgehalt 105 000 € p.J., Siegprämie 500 €, Einsatzprämie 650 €; Božić: 0 / 170 000 / 2 000 / 1 200).
/// </summary>
/// <param name="Salary">Basic salary per year ("Grundgehalt … p.J.").</param>
/// <param name="SigningFee">"Handgeld" paid when signing.</param>
/// <param name="WinBonus">"Siegprämie" per win.</param>
/// <param name="AppearanceBonus">"Einsatzprämie" per appearance.</param>
public sealed record Contract(DateOnly Start, DateOnly End, double Salary, double SigningFee, double WinBonus, double AppearanceBonus);

/// <summary>
/// Contract records: <c>+0 u32 player ID · +4 u32 club ID · +8 u32 contract no. · +12 u32 start (Julian day) ·
/// +16 u32 end (Julian day, usually 30.06.) · +20 4 × double</c>. Found by looking for 30 June dates near the squad's
/// IDs (fixture: all 24 squad players, 0x0C24_2BFD…0x0C77_258D, not aligned).
/// </summary>
public static class ContractReader
{
    public const int RecordSize = 52;

    public static Contract? Decode(ReadOnlySpan<byte> r, uint id, uint club)
    {
        if (r.Length < RecordSize || BinaryPrimitives.ReadUInt32LittleEndian(r) != id
            || BinaryPrimitives.ReadUInt32LittleEndian(r[4..]) != club) return null;
        var start = BinaryPrimitives.ReadUInt32LittleEndian(r[12..]);
        var end = BinaryPrimitives.ReadUInt32LittleEndian(r[16..]);
        if (start is < 2_440_000 or > 2_475_000 || end <= start || end > 2_475_000) return null;
        var money = new double[4];
        for (var k = 0; k < 4; k++)
        {
            money[k] = BinaryPrimitives.ReadDoubleLittleEndian(r[(20 + k * 8)..]);
            if (!double.IsFinite(money[k]) || money[k] is < 0 or > 1e9 || money[k] != Math.Round(money[k])) return null;
        }
        if (money[0] <= 0) return null;
        return new Contract(RecordLayout.JulianToDate(start)!.Value, RecordLayout.JulianToDate(end)!.Value,
            money[0], money[1], money[2], money[3]);
    }

    /// <summary>
    /// Contracts of every player of <paramref name="clubs"/> (the league's first teams), for the salary market. Contract
    /// records lie in one area (fixture ≈ 0x0C24…0x0C78, ordered by contract no.), so only the area around the own
    /// club's contracts (<paramref name="near"/>, ± 8 MB) is scanned.
    /// </summary>
    public static IReadOnlyList<(uint PlayerId, uint Club, Contract Contract)> ReadMarket(byte[] data, IReadOnlySet<uint> clubs,
        IReadOnlyDictionary<uint, Model.Player> players, (int From, int To) near)
    {
        var result = new Dictionary<uint, (uint, uint, Contract)>();
        if (clubs.Count == 0) return [];
        var maxClub = clubs.Max();
        var isClub = new bool[maxClub + 1];
        foreach (var c in clubs) isClub[c] = true;
        var span = data.AsSpan();
        var from = Math.Max(0, near.From - 8 * 1024 * 1024);
        var to = Math.Min(span.Length - RecordSize, near.To + 8 * 1024 * 1024);
        for (var i = from; i < to; i++)
        {
            var club = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 4)..]);
            if (club > maxClub || !isClub[club]) continue;
            var id = BinaryPrimitives.ReadUInt32LittleEndian(span[i..]);
            if (!players.ContainsKey(id) || Decode(span.Slice(i, RecordSize), id, club) is not { } c) continue;
            // a player may have older contracts: keep the newest
            if (!result.TryGetValue(id, out var old) || old.Item3.Start < c.Start) result[id] = (id, club, c);
        }
        return result.Values.ToList();
    }

    /// <summary>
    /// The newest contract of every player with any club (club IDs 1…4095), from the contract area ± 8 MB around
    /// <paramref name="near"/> – the transfer market. Older contracts with former clubs are dropped.
    /// </summary>
    public static IReadOnlyDictionary<uint, (uint Club, Contract Contract)> ReadAll(byte[] data,
        IReadOnlyDictionary<uint, Model.Player> players, (int From, int To) near)
    {
        var result = new Dictionary<uint, (uint, Contract)>();
        if (near.To <= 0 || players.Count == 0) return result;
        var maxId = players.Keys.Max();
        var isPlayer = new bool[maxId + 1];
        foreach (var id in players.Keys) isPlayer[id] = true;
        var span = data.AsSpan();
        var from = Math.Max(0, near.From - 8 * 1024 * 1024);
        var to = Math.Min(span.Length - RecordSize, near.To + 8 * 1024 * 1024);
        for (var i = from; i < to; i++)
        {
            var club = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 4)..]);
            if (club is 0 or > 4095) continue;
            var id = BinaryPrimitives.ReadUInt32LittleEndian(span[i..]);
            if (id > maxId || !isPlayer[id]) continue;
            // the start date is the cheapest strong check before decoding the doubles
            var start = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 12)..]);
            if (start is < 2_440_000 or > 2_475_000) continue;
            if (Decode(span.Slice(i, RecordSize), id, club) is not { } c) continue;
            if (!result.TryGetValue(id, out var old) || old.Item2.Start < c.Start) result[id] = (club, c);
        }
        return result;
    }

    /// <summary>The own club's contract of every squad player (club ID = low 24 bits of the team reference).</summary>
    public static IReadOnlyDictionary<uint, Contract> Read(byte[] data, IReadOnlyCollection<uint> squad, uint ownTeam) =>
        Read(data, squad, ownTeam, out _);

    /// <param name="area">Byte range of the own contracts (where the other clubs' contracts are, too).</param>
    public static IReadOnlyDictionary<uint, Contract> Read(byte[] data, IReadOnlyCollection<uint> squad, uint ownTeam, out (int From, int To) area)
    {
        var result = new Dictionary<uint, Contract>();
        area = (0, 0);
        int lo = int.MaxValue, hi = 0;
        if (squad.Count == 0 || ownTeam == 0) return result;
        var club = ownTeam & 0xFFFFFF;
        var max = squad.Max();
        var inSquad = new bool[max + 1];
        foreach (var id in squad) inSquad[id] = true;

        // the club ID follows the player ID: search for it with the vectorised IndexOf, then check the record
        var span = data.AsSpan();
        Span<byte> clubBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(clubBytes, club);
        for (var p = span.IndexOf(clubBytes); p >= 0; )
        {
            var i = p - 4;
            if (i >= 0 && i + RecordSize <= span.Length)
            {
                var id = BinaryPrimitives.ReadUInt32LittleEndian(span[i..]);
                if (id <= max && inSquad[id] && !result.ContainsKey(id) && Decode(span.Slice(i, RecordSize), id, club) is { } c)
                {
                    result[id] = c;
                    lo = Math.Min(lo, i);
                    hi = Math.Max(hi, i);
                }
            }
            var next = span[(p + 1)..].IndexOf(clubBytes);
            p = next < 0 ? -1 : p + 1 + next;
        }
        if (result.Count > 0) area = (lo, hi);
        return result;
    }
}
