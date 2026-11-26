using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

public enum PayVerdict { Unknown, StronglyUnderpaid, Underpaid, Fair, Overpaid, StronglyOverpaid }

/// <summary>A player's salary against the game's fair pay for his strength.</summary>
/// <param name="Fair">Fair salary for his strength (the middle of the range the game accepts as fair).</param>
/// <param name="Low">Lowest salary the game still counts as fair (below: "unterbezahlt").</param>
/// <param name="High">Highest salary the game still counts as fair (above: "überbezahlt").</param>
public sealed record SalaryAssessment(double Salary, double Fair, double Low, double High, PayVerdict Verdict, string Text)
{
    public double Ratio => Fair > 0 ? Salary / Fair : 0;
}

/// <summary>
/// Salary market of the own league and the game's pay verdict.
/// <para>Market: log-linear fit of salary by level over contracts signed in the last three years by players of the
/// league's first teams (fixture 3. Liga: ≈ 58 000 at level 5 … 191 000 at level 8, × 1.49 per level); levels below 4 are
/// paid about the league's minimum.</para>
/// <para>Game verdict, calibrated on six profiles (26.11.2026): the game judges by the player's <b>strength</b> (Sinn
/// 68 000 € at 6.2 is underpaid, Welz 70 000 € at 5.6 is fine) against a fair salary of
/// <see cref="FairFactor"/> × the market at that strength (≈ 79 000 € at 6.0 in the 3. Liga); fair = 91.5 %–109 % of it,
/// strongly overpaid from 140 % (Božić 170 000 € at 6.7), strongly underpaid below 71 % (Janzen 38 %); goalkeepers
/// × <see cref="GoalkeeperFactor"/>. Checked on eight profiles: Welz, Schimmelpfennig, Ewers (TW) fair; Sinn under;
/// Janzen strongly under; Roßmann, Fritsche over; Božić strongly over.</para>
/// <para>In the game an overpaid player gains satisfaction (+1), an underpaid one loses it (−2).</para>
/// </summary>
public sealed class SalaryMarket
{
    /// <summary>The game's fair salary relative to the league market at the same strength.</summary>
    public const double FairFactor = 0.915;
    public const double UnderBelow = 0.915, OverAbove = 1.093, StronglyOverAbove = 1.40, StronglyUnderBelow = 1 / 1.40;
    /// <summary>
    /// Goalkeepers are paid less: in the league they earn 0.63 × what field players of the same level earn (median 0.66
    /// vs. 1.05, contracts of the last three years), and the game agrees – Ewers (TW, 64 000 € at 6.9) has no pay remark.
    /// </summary>
    public const double GoalkeeperFactor = 0.63;
    /// <summary>Levels below this are paid about the league's minimum (3. Liga: levels 2–4 all ≈ 36 000–40 000).</summary>
    public const int FitFromLevel = 4;
    private readonly double _a, _b, _floor;

    public int SampleSize { get; }

    private SalaryMarket(double a, double b, double floor, int n)
    {
        _a = a; _b = b; _floor = floor; SampleSize = n;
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
        return new SalaryMarket(my - b * mx, b, floor, recent.Count);
    }

    /// <summary>Typical salary in this league at a level or strength (never below the league's minimum pay).</summary>
    public double Typical(double strength) => Math.Max(_floor, Math.Exp(_a + _b * strength));

    /// <summary>Salary growth per level / strength point (e.g. 1.49 = +49 %).</summary>
    public double PerLevel => Math.Exp(_b);

    /// <summary>The game's fair salary at <paramref name="strength"/>.</summary>
    public double Fair(double strength, bool goalkeeper = false) =>
        FairFactor * Typical(strength) * (goalkeeper ? GoalkeeperFactor : 1);

    /// <summary>Salary range the game counts as fair at <paramref name="strength"/> (acceptable for both sides).</summary>
    public (double From, double To) FairRange(double strength, bool goalkeeper = false) =>
        (RoundUp(Fair(strength, goalkeeper) * UnderBelow), RoundDown(Fair(strength, goalkeeper) * OverAbove));

    /// <param name="strength">The player's strength ("Stärke", e.g. <see cref="PlayerEvaluator.EstimatedStrength"/>).</param>
    public SalaryAssessment Assess(Player p, Contract? contract, double strength)
    {
        var goalkeeper = p.MainPosition == Position.TW;
        var fair = Fair(strength, goalkeeper);
        var (low, high) = FairRange(strength, goalkeeper);
        if (contract is null) return new SalaryAssessment(0, fair, low, high, PayVerdict.Unknown, Loc.F("Pay_NoContract", low, high));
        var ratio = contract.Salary / fair;
        var verdict = ratio < StronglyUnderBelow ? PayVerdict.StronglyUnderpaid
            : ratio < UnderBelow ? PayVerdict.Underpaid
            : ratio > StronglyOverAbove ? PayVerdict.StronglyOverpaid
            : ratio > OverAbove ? PayVerdict.Overpaid
            : PayVerdict.Fair;
        return new SalaryAssessment(contract.Salary, fair, low, high, verdict, Loc.F($"Pay_{verdict}", Round(fair), low, high, ratio));
    }

    /// <summary>Salaries rounded like the game's offers (1 000 steps).</summary>
    public static double Round(double v) => Math.Round(v / 1_000) * 1_000;
    private static double RoundUp(double v) => Math.Ceiling(v / 1_000) * 1_000;
    private static double RoundDown(double v) => Math.Floor(v / 1_000) * 1_000;
}
