using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

/// <summary>Date histograms recorded from the running game (hits per day in the heap).</summary>
public class GameDateEstimatorTests
{
    // Recorded on the in-game date Mon 06.09.2027 (02.08.–01.10.2027)
    private static readonly int[] At0609 =
    [
        3274, 1347, 3548, 1620, 1409, 12046, 8610, 1786, 1624, 3653, 1387, 1350, 22729, 10080, 1630, 1578, 3026, 1343, 1122,
        23056, 12169, 1577, 1536, 3088, 1520, 1194, 27892, 11017, 1560, 11036, 21431, 1123, 1931, 35012, 13737,
        783, 404, 465, 402, 310, 505, 347, 236, 285, 284, 197, 181, 1869, 632, 98, 110, 173, 98, 92, 797, 262, 975, 21, 125, 23, 26,
    ];

    // Recorded three simulated days later, on Thu 09.09.2027 (22.08.–23.09.2027)
    private static readonly int[] At0909From2208 =
    [
        10509, 1566, 1535, 3093, 1526, 1192, 27881, 11174, 1557, 10990, 21502, 1114, 1923, 34993, 13974, 1378, 3208, 1155,
        588, 356, 587, 435, 377, 427, 409, 238, 228, 2156, 649, 180, 185, 273, 101,
    ];

    private static readonly DateOnly Start = new(2027, 8, 2);

    private static GameDateEstimator Build(int[] counts, DateOnly from)
    {
        var e = new GameDateEstimator();
        for (var i = 0; i < counts.Length; i++) e.SetCount(from.AddDays(i), counts[i]);
        return e;
    }

    [Fact]
    public void Finds_monday_0609()
    {
        Assert.Equal(new DateOnly(2027, 9, 6), Build(At0609, Start).EstimateDate());
    }

    [Fact]
    public void Finds_thursday_0909_after_three_days_without_matchday()
    {
        // the past before 22.08. did not change: reuse it from the first recording
        var e = Build(At0609[..20], Start);
        var from = new DateOnly(2027, 8, 22);
        for (var i = 0; i < At0909From2208.Length; i++) e.SetCount(from.AddDays(i), At0909From2208[i]);
        for (var d = new DateOnly(2027, 9, 24); d <= new DateOnly(2027, 10, 1); d = d.AddDays(1))
            e.SetCount(d, At0609[d.DayNumber - Start.DayNumber]);
        Assert.Equal(new DateOnly(2027, 9, 9), e.EstimateDate());
    }
}
