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
/// <para>Game verdict, calibrated on nine player screens (26.11.2026). The game judges by the <b>level</b> (Stufe) and
/// age: fair salary = <see cref="FairFactor"/> × the league's typical salary at level 6, × <see cref="GamePerLevel"/> per
/// level (3. Liga ≈ 75 800 € at level 6, 106 900 € at level 7). Fair = <see cref="UnderBelow"/>–<see cref="OverAbove"/>
/// of it, strongly overpaid above <see cref="StronglyOverAbove"/>, strongly underpaid below <see cref="StronglyUnderBelow"/>.
/// Reproduced for players up to 30: Welz 92 %, Schimmelpfennig 106 % fair; Sinn 90 % under; Janzen 36 % strongly
/// under; Roßmann 112 %, Fritsche 136 %, Vukić 138 % over; Božić 159 % strongly over. Margins are small (Welz/Sinn
/// 70 000 / 68 000 € on either side of the lower edge).</para>
/// <para>From age <see cref="NoVerdictFromAge"/> the game's fair salary is higher and follows no simple rule (needed
/// factor on the level's fair salary: Ochs 31 &gt; 1.39 "unterbezahlt" at 126 %, Niebuhr 32 1.15–1.38 fair, Lühr 33
/// 1.62–1.94 fair, Ewers 34 TW 0.55–0.66 fair) – a hidden input (market value? highest career level?) is missing, so the
/// verdict is left open for them.</para>
/// <para>In the game an overpaid player gains satisfaction (+1), an underpaid one loses it (−2, strongly −4).</para>
/// </summary>
public sealed class SalaryMarket
{
    /// <summary>The game's fair salary at level 6 relative to the league's typical salary at level 6.</summary>
    public const double FairFactor = 0.882;
    /// <summary>Growth of the game's fair salary per level (the league market grows a little faster, ≈ × 1.49).</summary>
    public const double GamePerLevel = 1.41;
    public const double UnderBelow = 0.91, OverAbove = 1.09, StronglyOverAbove = 1.48, StronglyUnderBelow = 1 / 1.48;
    /// <summary>From this age no verdict is given: the game rates older players by something not decoded yet.</summary>
    public const int NoVerdictFromAge = 31;    /// <summary>Levels below this are paid about the league's minimum (3. Liga: levels 2–4 all ≈ 36 000–40 000).</summary>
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

    /// <summary>The game's fair salary per year at <paramref name="level"/>.</summary>
    public double Fair(int level)
    {
        var fair = FairFactor * Typical(6) * Math.Pow(GamePerLevel, level - 6);
        var minimum = FairFactor * Typical(FitFromLevel - 1); // weakest players: the league's minimum pay
        return Math.Max(fair, minimum);
    }

    /// <summary>Salary range the game counts as fair (acceptable for both sides).</summary>
    public (double From, double To) FairRange(int level) =>
        (RoundUp(Fair(level) * UnderBelow), RoundDown(Fair(level) * OverAbove));

    public SalaryAssessment Assess(Player p, Contract? contract, DateOnly today)
    {
        var fair = Fair(p.Level);
        var (low, high) = FairRange(p.Level);
        if (contract is null) return new SalaryAssessment(0, fair, low, high, PayVerdict.Unknown, Loc.F("Pay_NoContract", low, high));
        var ratio = contract.Salary / fair;
        if (p.Age(today) >= NoVerdictFromAge)
            return new SalaryAssessment(contract.Salary, fair, low, high, PayVerdict.Unknown, Loc.F("Pay_Veteran", NoVerdictFromAge, ratio, Round(fair)));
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
