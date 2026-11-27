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
/// <para>Game verdict, calibrated on 25 verdicts from the motivation screens (13 of 27.11.2026 on the newest save, 12 of
/// 26.11.2026 on the fixture). The game's fair salary grows with the <b>level</b> (through the league's level salary
/// <see cref="Fair(int)"/>: <see cref="FairFactor"/> × typical salary at level 6, × <see cref="GamePerLevel"/> per level), a
/// little with the <b>market value</b>, and for field players by ≈ 18 % per year over 30 (keepers ≈ 2 %):
/// fair = e^<see cref="ModelLog"/> × levelSalary^<see cref="LevelExponent"/> × marketValue^<see cref="ValueExponent"/>
/// × e^(<see cref="AgeGrowth"/> × years over 30) (keepers: <see cref="KeeperAgeGrowth"/>). Fair = <see cref="UnderBelow"/>–
/// <see cref="OverAbove"/> of it, strongly overpaid above <see cref="StronglyOverAbove"/>, strongly underpaid below
/// <see cref="StronglyUnderBelow"/>. Hits 22 of 25: all players from 30 (Ochs under, Lühr, Niebuhr, Schimmelpfennig fair,
/// Gindl, Kersten, Vukić over, Janzen strongly under, Ewers under now); misses Bluhm and Weitzel (fair; the level rule
/// missed them too) and Ewers in September (fair then, under now with the same inputs – the game also uses something
/// time-dependent, probably its current market value, which the save does not hold). The market value used is the game's
/// yearly value (<see cref="MarketValueTable"/>); without one the level salary × age factor is used.</para>
/// <para>In the game an overpaid player gains satisfaction (+1), an underpaid one loses it (−2, strongly −4).</para>
/// </summary>
public sealed class SalaryMarket
{
    /// <summary>The game's fair salary at level 6 relative to the league's typical salary at level 6.</summary>
    public const double FairFactor = 0.882;
    /// <summary>Growth of the game's fair salary per level (the league market grows a little faster, ≈ × 1.49).</summary>
    public const double GamePerLevel = 1.41;
    public const double UnderBelow = 0.91, OverAbove = 1.09, StronglyOverAbove = 1.48, StronglyUnderBelow = 1 / 1.48;
    /// <summary>Fitted pay model (see the class remarks): constant, exponents and growth per year over 30.</summary>
    public const double ModelLog = 2.185, LevelExponent = 0.621, ValueExponent = 0.157, AgeGrowth = 0.167, KeeperAgeGrowth = 0.024;
    /// <summary>Levels below this are paid about the league's minimum (3. Liga: levels 2–4 all ≈ 36 000–40 000).</summary>
    public const int FitFromLevel = 4;
    private readonly double _a, _b, _floor;
    private readonly IReadOnlyDictionary<uint, (int Year, double Value)> _marketValues;

    public int SampleSize { get; }

    private SalaryMarket(double a, double b, double floor, int n, IReadOnlyDictionary<uint, (int Year, double Value)> marketValues)
    {
        _a = a; _b = b; _floor = floor; SampleSize = n; _marketValues = marketValues;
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
        return new SalaryMarket(my - b * mx, b, floor, recent.Count, save.MarketValues);
    }

    /// <summary>Typical salary in this league at a level or strength (never below the league's minimum pay).</summary>
    public double Typical(double strength) => Math.Max(_floor, Math.Exp(_a + _b * strength));

    /// <summary>Salary growth per level / strength point (e.g. 1.49 = +49 %).</summary>
    public double PerLevel => Math.Exp(_b);

    /// <summary>The league's level salary the game starts from (the fair salary of a player in his twenties without
    /// market value); see <see cref="Fair(Player, DateOnly)"/> for the full rule.</summary>
    public double Fair(int level)
    {
        var fair = FairFactor * Typical(6) * Math.Pow(GamePerLevel, level - 6);
        var minimum = FairFactor * Typical(FitFromLevel - 1); // weakest players: the league's minimum pay
        return Math.Max(fair, minimum);
    }

    /// <summary>The game's fair salary per year for <paramref name="p"/> (level, market value, age, keeper).</summary>
    public double Fair(Player p, DateOnly today)
    {
        var level = Fair(p.Level);
        var age = p.BirthDate is { } b ? (today.DayNumber - b.DayNumber) / 365.25 : 25;
        var growth = p.MainPosition == Position.TW ? KeeperAgeGrowth : AgeGrowth;
        var ageFactor = Math.Exp(growth * Math.Max(0, age - 30));
        if (!_marketValues.TryGetValue(p.Id, out var mv) || mv.Value <= 0) return level * ageFactor;
        return Math.Exp(ModelLog) * Math.Pow(level, LevelExponent) * Math.Pow(mv.Value, ValueExponent) * ageFactor;
    }

    /// <summary>Salary range the game counts as fair (acceptable for both sides).</summary>
    public (double From, double To) FairRange(Player p, DateOnly today) => Range(Fair(p, today));

    private static (double From, double To) Range(double fair) => (RoundUp(fair * UnderBelow), RoundDown(fair * OverAbove));

    public SalaryAssessment Assess(Player p, Contract? contract, DateOnly today)
    {
        var fair = Fair(p, today);
        var (low, high) = Range(fair);
        if (contract is null) return new SalaryAssessment(0, fair, low, high, PayVerdict.Unknown, Loc.F("Pay_NoContract", low, high));
        var ratio = contract.Salary / fair;
        var verdict = ratio < StronglyUnderBelow ? PayVerdict.StronglyUnderpaid
            : ratio < UnderBelow ? PayVerdict.Underpaid
            : ratio > StronglyOverAbove ? PayVerdict.StronglyOverpaid
            : ratio > OverAbove ? PayVerdict.Overpaid
            : PayVerdict.Fair;
        return new SalaryAssessment(contract.Salary, fair, low, high, verdict, Loc.F($"Pay_{verdict}", Round(fair), low, high, ratio));
    }

    /// <summary>Opening demand relative to the fair salary, and how much each point of "Verhandlungen" lowers it.</summary>
    public const double DemandFactor = 1.90, DemandPerNegotiationPoint = 0.063;

    /// <summary>
    /// The basic salary the player asks for when contract talks open (estimate). Fitted on three demands of 27.11.2026:
    /// Ewers 160 000 € (fair ≈ 89 500 €, Verhandlungen 1), Ochs 150 000 € (≈ 79 500 €, 1), Lühr 160 000 € (≈ 97 100 €, 4) –
    /// ≈ 1.65–1.9 × fair, lower for players with a high (honest, modest) negotiation trait; the game asks round 10 000 €.
    /// </summary>
    public double ExpectedDemand(Player p, DateOnly today)
    {
        var factor = DemandFactor - DemandPerNegotiationPoint * p.Character[5];
        return Math.Round(Fair(p, today) * factor / 10_000) * 10_000;
    }

    /// <summary>Salaries rounded like the game's offers (1 000 steps).</summary>
    public static double Round(double v) => Math.Round(v / 1_000) * 1_000;
    private static double RoundUp(double v) => Math.Ceiling(v / 1_000) * 1_000;
    private static double RoundDown(double v) => Math.Floor(v / 1_000) * 1_000;
}
