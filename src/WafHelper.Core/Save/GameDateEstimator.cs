namespace WafHelper.Core.Save;

/// <summary>
/// Estimates the current in-game date. The game stamps countless objects (matches, training, news, statistics)
/// with past dates, while only few objects (fixtures, injury ends) carry future dates. Counting how often each
/// date value occurs shows the boundary:
/// <list type="bullet">
/// <item>past days: weekdays ≥ ~1 100 hits, matchdays 10 000–35 000;</item>
/// <item>today and the future: ~200–800 hits (future matchdays ~2 000).</item>
/// </list>
/// "Today" is the last busy→quiet transition: a day below 60 % of the recent weekday floor, preceded by a busy
/// day and followed by a quiet week (earlier quiet stretches such as the summer break end in busy days again)
/// (quietest past weekday seen: 1 114 hits vs. floor ~1 500; busiest "today": 783).
/// Verified on a running game on two days: 06.09.2027 (783 hits vs floor ~1 200) and 09.09.2027 (588 hits).
/// </summary>
public sealed class GameDateEstimator
{
    private const uint First = 2_440_000; // 1968
    private const uint Last = 2_475_000;  // 2063
    private const int History = 28;       // days used for the weekday floor
    private const double TodayFactor = 0.6, WeekFactor = 0.5, DenseFactor = 0.5;

    private readonly int[] _counts = new int[Last - First];

    public void Add(uint value)
    {
        if (value - First < (uint)_counts.Length) _counts[value - First]++;
    }

    public void AddWords(ReadOnlySpan<uint> words)
    {
        foreach (var w in words)
            if (w - First < (uint)_counts.Length) _counts[w - First]++;
    }

    public void Merge(GameDateEstimator other)
    {
        for (var i = 0; i < _counts.Length; i++) _counts[i] += other._counts[i];
    }

    /// <summary>For tests: set the count of one day directly.</summary>
    public void SetCount(DateOnly day, int count) => _counts[(uint)RecordLayout.ToJulian(day) - First] = count;

    /// <summary>Julian day number of "today", or null when the data shows no clear boundary.</summary>
    public uint? EstimateJulianDay()
    {
        var n = _counts.Length;
        // weekday floor of the 4 weeks before each day (25th percentile: ignores matchday spikes)
        var floors = new int[n];
        var window = new int[History];
        var maxFloor = 0;
        for (var d = History; d < n; d++)
        {
            Array.Copy(_counts, d - History, window, 0, History);
            Array.Sort(window);
            floors[d] = window[History / 4];
            maxFloor = Math.Max(maxFloor, floors[d]);
        }
        if (maxFloor < 100) return null;

        // the LAST busy→quiet transition: earlier quiet stretches (summer break) are followed by busy days again,
        // later sparse days (the future) are not preceded by a busy day
        var week = new int[7];
        int? today = null;
        for (var d = History; d + 7 < n; d++)
        {
            var floor = floors[d];
            if (floor < DenseFactor * maxFloor) continue;            // only inside the dense history
            if (_counts[d] >= TodayFactor * floor) continue;        // today itself is sparse …
            if (_counts[d - 1] < TodayFactor * floor) continue;     // … the day before was still busy …
            Array.Copy(_counts, d, week, 0, 7);
            Array.Sort(week);
            if (week[3] >= WeekFactor * floor) continue;             // … and the coming week stays sparse
            today = d;
        }
        return today is { } t ? First + (uint)t : null;
    }

    public DateOnly? EstimateDate() =>
        EstimateJulianDay() is { } jd ? RecordLayout.JulianToDate(jd) : null;
}
