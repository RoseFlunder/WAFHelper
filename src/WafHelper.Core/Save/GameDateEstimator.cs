namespace WafHelper.Core.Save;

/// <summary>
/// Estimates the current in-game date. The game stamps countless objects (matches, training, news, statistics)
/// with past dates, while only few objects (fixtures, injury ends) carry future dates. Counting how often each
/// date value occurs therefore shows a sharp drop at "today". Verified on a running game: dense up to Sunday
/// 05.09.2027 (~14 000 hits/day), then ~800 → game date Monday 06.09.2027, which matches the in-game injury list.
/// </summary>
public sealed class GameDateEstimator
{
    private const uint First = 2_440_000; // 1968
    private const uint Last = 2_475_000;  // 2063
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

    /// <summary>Julian day number of "today", or null when the data shows no clear drop.</summary>
    public uint? EstimateJulianDay()
    {
        // today = the day with the sharpest drop: busy days before, almost empty days after.
        // Medians of 7 days ignore single-day spikes (career start, contract end dates like 30.06.).
        var best = -1;
        var bestBefore = 0;
        var window = new int[7];
        for (var d = 7; d + 7 < _counts.Length; d++)
        {
            var before = Median(d - 7, window);
            if (before <= bestBefore) continue;
            var after = Median(d, window);
            if (after < 0.15 * before)
            {
                best = d;
                bestBefore = before;
            }
        }
        return best < 0 || bestBefore < 50 ? null : First + (uint)best;
    }

    private int Median(int start, int[] window)
    {
        Array.Copy(_counts, start, window, 0, window.Length);
        Array.Sort(window);
        return window[window.Length / 2];
    }

    public DateOnly? EstimateDate() =>
        EstimateJulianDay() is { } jd ? RecordLayout.JulianToDate(jd) : null;
}
