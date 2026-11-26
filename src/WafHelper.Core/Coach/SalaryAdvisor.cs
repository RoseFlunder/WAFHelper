using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

public enum PayVerdict { Unknown, StronglyUnderpaid, Underpaid, Fair, Overpaid, StronglyOverpaid }

/// <summary>A player's salary against the league market.</summary>
/// <param name="Market">Typical salary for his level in the league (fit through recent contracts).</param>
/// <param name="Low">Lower end of the usual range (25 % of comparable contracts are below).</param>
/// <param name="High">Upper end of the usual range (25 % are above).</param>
public sealed record SalaryAssessment(double Salary, double Market, double Low, double High, PayVerdict Verdict, string Text)
{
    public double Ratio => Market > 0 ? Salary / Market : 0;
}

/// <summary>
/// Salary market of the own league: log-linear fit of salary by level over contracts signed in the last three years by
/// players of the league's first teams (fixture 3. Liga: ≈ 72 000 at level 5 … 190 000 at level 8, × 1.37 per level).
/// The game's own fair-pay value and its thresholds for "unterbezahlt / überbezahlt" are not decoded; the verdict here
/// is an estimate from the market (outside the 25–75 % range = under/overpaid, beyond × 0.6 / × 1.6 = strongly).
/// </summary>
public sealed class SalaryMarket
{
    public const double StrongFactor = 1.6;
    /// <summary>Levels below this are paid about the league's minimum (3. Liga: levels 2–4 all ≈ 36 000–40 000).</summary>
    public const int FitFromLevel = 4;
    private readonly double _a, _b, _lowFactor, _highFactor, _floor;

    public int SampleSize { get; }

    private SalaryMarket(double a, double b, double low, double high, double floor, int n)
    {
        _a = a; _b = b; _lowFactor = low; _highFactor = high; _floor = floor; SampleSize = n;
    }

    /// <summary>Null when fewer than 30 recent contracts are known.</summary>
    public static SalaryMarket? Build(SaveGame save, DateOnly today, int years = 3)
    {
        var all = save.LeagueContracts.Where(c => save.Players.ContainsKey(c.PlayerId)).ToList();
        var recent = all
            .Where(c => c.Contract.Start >= today.AddYears(-years) && save.Players[c.PlayerId].Level >= FitFromLevel)
            .Select(c => (Level: (double)save.Players[c.PlayerId].Level, Log: Math.Log(c.Contract.Salary)))
            .ToList();
        if (recent.Count < 30) return null;
        // minimum level of pay: median of the weakest players' contracts (any start date, there are few)
        var weak = all.Where(c => save.Players[c.PlayerId].Level < FitFromLevel).Select(c => c.Contract.Salary).OrderBy(x => x).ToList();
        var floor = weak.Count >= 5 ? weak[weak.Count / 2] : 0;
        var mx = recent.Average(r => r.Level);
        var my = recent.Average(r => r.Log);
        var sxx = recent.Sum(r => (r.Level - mx) * (r.Level - mx));
        var b = sxx > 0 ? recent.Sum(r => (r.Level - mx) * (r.Log - my)) / sxx : 0;
        var a = my - b * mx;
        var residuals = recent.Select(r => r.Log - (a + b * r.Level)).OrderBy(x => x).ToList();
        double Quantile(double q) => residuals[(int)Math.Clamp(q * residuals.Count, 0, residuals.Count - 1)];
        return new SalaryMarket(a, b, Math.Exp(Quantile(0.25)), Math.Exp(Quantile(0.75)), floor, recent.Count);
    }

    /// <summary>Typical salary at <paramref name="level"/> in this league (never below the league's minimum level of pay).</summary>
    public double Typical(int level) => Math.Max(_floor, Math.Exp(_a + _b * level));

    /// <summary>Guide value for an offer: from the market's middle to the upper end of the usual range.</summary>
    public (double From, double To) OfferRange(Player p)
    {
        var market = Typical(p.Level);
        return (Round(market), Round(market * _highFactor));
    }

    /// <summary>Salary growth per level (e.g. 1.37 = +37 %).</summary>
    public double PerLevel => Math.Exp(_b);

    public SalaryAssessment Assess(Player p, Contract? contract)
    {
        var market = Typical(p.Level);
        var low = market * _lowFactor;
        var high = market * _highFactor;
        if (contract is null) return new SalaryAssessment(0, market, low, high, PayVerdict.Unknown, Loc.F("Pay_NoContract", Round(low), Round(high)));
        var s = contract.Salary;
        var verdict = s < market / StrongFactor ? PayVerdict.StronglyUnderpaid
            : s < low ? PayVerdict.Underpaid
            : s > market * StrongFactor ? PayVerdict.StronglyOverpaid
            : s > high ? PayVerdict.Overpaid
            : PayVerdict.Fair;
        var text = Loc.F($"Pay_{verdict}", Round(market), Round(low), Round(high), s / market);
        return new SalaryAssessment(s, market, low, high, verdict, text);
    }

    /// <summary>Salaries rounded like the game's offers (1 000 steps, 5 000 above 100 000).</summary>
    public static double Round(double v) => v >= 100_000 ? Math.Round(v / 5_000) * 5_000 : Math.Round(v / 1_000) * 1_000;
}
