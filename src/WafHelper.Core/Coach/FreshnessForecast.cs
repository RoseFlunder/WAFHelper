using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>What a day does to a player's fatigue: training load added and whether a recovery unit takes some off.</summary>
/// <param name="Load">Training fatigue the day adds (see <see cref="FreshnessForecast.TrainingLoad"/>); 0 without training.</param>
/// <param name="Recovery">The day has "Aktive Erholung" for the player.</param>
public readonly record struct ForecastDay(int Load, bool Recovery);

/// <summary>
/// Freshness ahead, from the seven fatigue parts of the player record (<see cref="Player.FatigueParts"/>) and what the
/// fitness log showed (research/SAVEFORMAT.md "Freshness recovery", log of 24.04.–26.05.2028, three replayed weeks):
/// <list type="bullet">
/// <item>Training (parts 1–4): a training day adds about 9 / 12 / 14 at intensity 1 / 2 / 3. A third of it is left after
/// the next training day, a quarter after a recovery day and only a ninth after a day without strain (the day before a
/// match, a free day) – which adds nothing itself. Daily training keeps the eleven near 72 % but never builds up.</item>
/// <item>Matches (parts 5–6): about 30 for 90 minutes; fades only to about 78 % per day, with or without training – still
/// 3–6 after a week.</item>
/// <item>A recovery day ("Aktive Erholung") takes about 12 off the match part at once (30 → 18, 21 → 9, 13 → 5).</item>
/// <item>Part 7 hardly moved in a month (9–12): lasting fatigue, it caps freshness near 90.</item>
/// </list>
/// Back-tested on the log (44 Monday → Friday runs of starters, actual daily loads): mean error 2.5 points, bias −0.6.
/// Without the parts (old data, hand-made players) the whole fatigue is taken as lasting – the forecast is then today's
/// freshness, as the planner assumed before.
/// </summary>
public static class FreshnessForecast
{
    /// <summary>Share of the training fatigue left after a strain day.</summary>
    public const double TrainingDecay = 1 / 3.0;
    /// <summary>Share of the training fatigue left after a recovery day.</summary>
    public const double RecoveryDayDecay = 0.25;
    /// <summary>Share of the training fatigue left after a day without strain (day before the match, free day).</summary>
    public const double RestDayDecay = 0.11;
    /// <summary>Load from which a day counts as a strain day for the decay.</summary>
    public const int StrainLoad = 6;
    /// <summary>Share of the match fatigue left the next day.</summary>
    public const double MatchDecay = 0.78;
    /// <summary>Match fatigue a recovery day takes off.</summary>
    public const int RecoveryRelief = 12;
    /// <summary>Fatigue of a tapering day (video analysis and a light unit; logged: nothing new on the day before the match).</summary>
    public const int TaperingLoad = 0;

    /// <summary>Fatigue a training day adds at the given intensity (logged: 9 / 12 / 14).</summary>
    public static int TrainingLoad(int intensity) => intensity switch { <= 0 => 0, 1 => 9, 2 => 12, _ => 14 };

    /// <summary>Fatigue split into training, match and lasting parts (100 − freshness in total).</summary>
    public static (double Training, double Match, double Lasting) Parts(Player p)
    {
        if (p.FatigueParts.Count != 7) return (0, 0, 100 - p.Freshness);
        var f = p.FatigueParts;
        return (f[0] + f[1] + f[2] + f[3], f[4] + f[5], f[6]);
    }

    /// <summary>Freshness after the given days (the first is today, its training not done yet).</summary>
    public static double After(Player p, IEnumerable<ForecastDay> days)
    {
        var (training, match, lasting) = PartsAfter(p, days);
        return Math.Clamp(100 - training - match - lasting, 0, 100);
    }

    /// <summary>The fatigue parts after the given days.</summary>
    public static (double Training, double Match, double Lasting) PartsAfter(Player p, IEnumerable<ForecastDay> days)
    {
        var (training, match, lasting) = Parts(p);
        foreach (var d in days)
        {
            training = training * (d.Load >= StrainLoad ? TrainingDecay : d.Recovery ? RecoveryDayDecay : RestDayDecay) + d.Load;
            match *= MatchDecay;
            if (d.Recovery) match = Math.Max(0, match - RecoveryRelief);
        }
        return (training, match, lasting);
    }
}
