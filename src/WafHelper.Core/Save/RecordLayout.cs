using System.Buffers.Binary;
using WafHelper.Core.Model;

namespace WafHelper.Core.Save;

/// <summary>
/// Bit layout of one player record. The game stores C++ bit-field structs; the save is a raw dump of
/// the first <see cref="SaveRecordSize"/> bytes, in RAM the stride is <see cref="MemoryRecordSize"/>.
/// See research/SAVEFORMAT.md for how each field was verified.
/// </summary>
public static class RecordLayout
{
    public const int SaveRecordSize = 353;
    public const int MemoryRecordSize = 416;

    public const int BirthDateOffset = 28; // u32 Julian day number
    private const int JulianDayOfDateOnlyMin = 1721426; // DateOnly.MinValue (0001-01-01)

    public static ulong Bits(ReadOnlySpan<byte> rec, int byteOffset, int bit, int width)
    {
        Span<byte> buf = stackalloc byte[8];
        buf.Clear();
        var n = Math.Min(8, rec.Length - byteOffset);
        rec.Slice(byteOffset, n).CopyTo(buf);
        var v = BinaryPrimitives.ReadUInt64LittleEndian(buf);
        return (v >> bit) & ((1UL << width) - 1);
    }

    public static int B(ReadOnlySpan<byte> rec, int byteOffset, int bit, int width) =>
        (int)Bits(rec, byteOffset, bit, width);

    public static uint ReadId(ReadOnlySpan<byte> rec) => (uint)BinaryPrimitives.ReadUInt64LittleEndian(rec);

    public static uint ReadBirthJulian(ReadOnlySpan<byte> rec) =>
        BinaryPrimitives.ReadUInt32LittleEndian(rec[BirthDateOffset..]);

    public static bool IsPlausibleBirthJulian(uint jd) => jd is > 2_400_000 and < 2_470_000;

    public static uint ToJulian(DateOnly date) => (uint)(date.DayNumber + JulianDayOfDateOnlyMin);

    public static DateOnly? JulianToDate(uint jd) =>
        jd >= JulianDayOfDateOnlyMin && jd < JulianDayOfDateOnlyMin + 3_652_059
            ? DateOnly.FromDayNumber((int)(jd - JulianDayOfDateOnlyMin))
            : null;

    public const int SkillMatrixOffset = 184, SkillMatrixEntries = 42;
    private const int EmptyMatrixEntry = 512;

    /// <summary>
    /// Development matrix: 42 entries × 10 bits from byte 184 (42 = options of a Jahrhunderttalent); low 6 bits skill,
    /// high 4 bits state (2 learned, 6 choosable, 8 locked); 512 = empty. Verified on Bluhm's and Kast's matrices
    /// (27.11.2026).
    /// </summary>
    public static IReadOnlyList<SkillOption> DecodeSkillMatrix(ReadOnlySpan<byte> rec)
    {
        if (rec.Length < SkillMatrixOffset + (SkillMatrixEntries * 10 + 7) / 8) return [];
        var list = new List<SkillOption>();
        for (var i = 0; i < SkillMatrixEntries; i++)
        {
            var bit = i * 10;
            var v = B(rec, SkillMatrixOffset + bit / 8, bit % 8, 10);
            var skill = v & 63;
            if (v == EmptyMatrixEntry || skill is 0 or > 37) continue;
            list.Add(new SkillOption((Skill)skill, (SkillOptionState)(v >> 6)));
        }
        return list;
    }

    public static Player Decode(ReadOnlySpan<byte> rec, IReadOnlyList<string> firstNames, IReadOnlyList<string> lastNames)
    {
        var fi = B(rec, 8, 0, 18);
        var li = B(rec, 8, 18, 18);

        var skills = new Dictionary<Skill, int>();
        for (var s = 1; s <= 37; s++)
        {
            var v = B(rec, 60 + 4 * (s / 8), 3 * (s % 8), 3) - 2;
            if (v != 0) skills[(Skill)s] = Math.Clamp(v, -2, 2);
        }

        var secondary = new List<Position>(3);
        foreach (var (by, bi) in new[] { (52, 4), (53, 0), (53, 4) })
        {
            var p = B(rec, by, bi, 4);
            if (p is > 0 and <= 14) secondary.Add((Position)p);
        }

        var main = B(rec, 52, 0, 4);
        return new Player
        {
            Id = ReadId(rec),
            FirstName = fi < firstNames.Count ? firstNames[fi] : "?",
            LastName = li < lastNames.Count ? lastNames[li] : "?",
            BirthDate = JulianToDate(ReadBirthJulian(rec)),
            HeightCm = rec[40],
            Nationality = rec[56],
            // bytes 100–104: spoken languages (100 %), 105: language being learned, 106: its progress (stale when 105 = 0)
            Languages = rec.Slice(100, 5).ToArray().Where(b => b is > 0 and <= 200).Select(b => (int)b).ToArray(),
            LearningLanguage = rec[105],
            LearningProgress = rec[105] == 0 ? 0 : Math.Min((int)rec[106], 100),
            Talent = B(rec, 34, 6, 4),
            Foot = B(rec, 35, 2, 4),
            MainPosition = main is > 0 and <= 14 ? (Position)main : Position.None,
            SecondaryPositions = secondary,
            Level = B(rec, 32, 0, 5),
            Form = B(rec, 32, 5, 4),
            MaxLevel = B(rec, 33, 5, 5),
            Condition = rec[41],
            Freshness = Math.Clamp(100 - rec[50], 0, 100),
            // byte 50 = sum of bytes 42–48 (all saves of a career checked, 13.12.2026)
            FatigueParts = [rec[42], rec[43], rec[44], rec[45], rec[46], rec[47], rec[48]],
            FatigueFlags = rec[49],
            LevelProgress = BinaryPrimitives.ReadUInt16LittleEndian(rec[118..]),
            InjuredUntil = JulianToDate(BinaryPrimitives.ReadUInt32LittleEndian(rec[96..])),
            // byte 256: bits 0–2 fine step (0..4), bits 3–5 level (0 will weg … 4 glücklich)
            Satisfaction = (Satisfaction)Math.Clamp(B(rec, 256, 3, 3), 0, 4),
            SatisfactionScore = Math.Clamp(B(rec, 256, 3, 3), 0, 4) * 5 + Math.Min(B(rec, 256, 0, 3), 4),
            Character = [B(rec, 80, 0, 3), B(rec, 80, 3, 3), B(rec, 80, 6, 3), B(rec, 81, 1, 3), B(rec, 81, 4, 3), B(rec, 81, 7, 3)],
            InjuryProneness = Math.Min(B(rec, 92, 0, 3), 4),
            SkillOptions = DecodeSkillMatrix(rec),
            FlexibilitySkill = B(rec, 92, 3, 3),
            FlexibilityWill = B(rec, 92, 6, 3),
            Experience = B(rec, 93, 1, 3),
            Hardness = B(rec, 93, 4, 4),
            Skills = skills,
        };
    }
}
