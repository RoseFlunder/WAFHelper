using Avalonia.Media;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>Details of the selected player (Spieler tab).</summary>
public sealed class PlayerDetailViewModel
{
    public PlayerDetailViewModel(Player p, PlayerEvaluator evaluator, DateOnly today, Core.Save.CurrentTrainingGoal? gameGoal = null,
        Core.Save.Contract? contract = null, SalaryMarket? market = null, int? philosophy = null)
    {
        Contract = ContractLines(p, contract, market, today);
        Player = p;
        var type = PlayerTypeEstimator.Estimate(p);
        Header = p.Name;
        var age = p.Age(today);
        SubHeader = $"{p.MainPosition.Text()}{(p.SecondaryPositions.Count > 0 ? " / " + p.SecondaryPositions.Positions() : "")}" +
                    $" · {(age is { } a ? Loc.F("Ui_Years", a) : "")} · {p.HeightCm} cm";
        (Stars, StarBrush) = Palette.Stars(p.Level);
        LevelText = Loc.F("Ui_LevelText", p.Level) + (p.MaxLevel > p.Level ? Loc.F("Ui_LevelMax", p.MaxLevel) : "");
        StrengthText = Loc.F("Ui_StrengthText", evaluator.EstimatedStrength(p));
        TypeText = Loc.F("Ui_TypeText", Palette.GlyphForType(type), type.Text());
        TypeBrush = Palette.ForType(type);

        Stats =
        [
            new BarViewModel(Loc.T("Ui_Stat_Form"), p.Form * 10, p.Form.ToString(), Palette.ForForm(p.Form)),
            new BarViewModel(Loc.T("Ui_Stat_Condition"), p.Condition, p.Condition.ToString(), Palette.ForFitness(p.Condition)),
            new BarViewModel(Loc.T("Ui_Stat_Freshness"), p.Freshness, p.Freshness.ToString(), Palette.ForFitness(p.Freshness)),
            new BarViewModel(Loc.T("Ui_Stat_Fitness"), p.Fitness, p.Fitness.ToString(), Palette.ForFitness(p.Fitness)),
            new BarViewModel(Loc.T("Ui_Stat_Satisfaction"), Math.Max(4, p.SatisfactionScore * 100.0 / 24),
                $"{Palette.GlyphForSatisfaction(p.Satisfaction)} {p.Satisfaction.StrengthEffect():+0.0;-0.0;±0}",
                Palette.ForSatisfaction(p.Satisfaction), Loc.F("Sat_Tip", p.Satisfaction.Text(), p.Satisfaction.StrengthEffect())),
            new BarViewModel(Loc.T("Ui_Stat_Progress"), Math.Min(100, p.LevelProgress / 6.0), p.LevelProgress.ToString(), Palette.Analytiker,
                Loc.T("Ui_Stat_ProgressTip")),
        ];

        Character = Enumerable.Range(0, 6)
            .Select(i => new BarViewModel(GameTerms.Trait(i), p.Character[i] * 25, $"{p.Character[i]}/4", TypeBrush))
            .ToList();

        Skills = p.Skills
            .OrderByDescending(kv => kv.Value)
            .Select(kv => new BarViewModel(kv.Key.Text(), Math.Abs(kv.Value) * 50, Names.SkillLevel(kv.Value), Palette.ForSkill(kv.Value),
                Loc.F("Ui_CountsOn", p.MainPosition.Text(), GuideData.Weight(p.MainPosition, kv.Key))))
            .ToList();

        PositionValues = Enum.GetValues<Position>().Where(x => x != Position.None)
            .Select(pos => evaluator.Rate(p, pos))
            .OrderByDescending(r => r.Value)
            .Take(5)
            .Select(r => new BarViewModel($"{r.Position.Text()} ({r.FitText})", Math.Clamp(r.Value * 10, 0, 100), r.Value.ToString("0.0"),
                r.Fit == PositionFit.Haupt ? Palette.Good : r.Fit == PositionFit.Neben ? Palette.Analytiker : Palette.Neutral, r.Explain()))
            .ToList();

        var plan = TrainingAdvisor.ForPlayer(p, today: today, philosophy: philosophy);
        var recommended = plan.Goals
            .Select((g, i) => new TrainingLineViewModel($"{i + 1}. {g.Skill.Text()} {Names.SkillLevel(g.Current)} → {Names.SkillLevel(g.Target)}",
                g.Reason, g.Current < 0 ? Palette.Bad : Palette.Good));
        // the goal currently set in the game first, with the verdict
        Training = gameGoal is null
            ? recommended.ToList()
            : [GoalLine(p, gameGoal, TrainingAdvisor.Check(plan, gameGoal)), .. recommended];
        Hints = [
            .. p.IsInjured(today) ? [Loc.F("Inj_Tip", p.InjuredUntil, p.InjuryDaysLeft(today))] : Array.Empty<string>(),
            .. p.IsSuspended ? [Loc.F("Ban_Tip", p.SuspendedGames)] : Array.Empty<string>(),
            .. plan.Hints,
        ];
    }

    /// <summary>"Im Spiel: Kreativität · 82 %" with the comparison against our recommendation, coloured by verdict.</summary>
    public static TrainingLineViewModel GoalLine(Player p, Core.Save.CurrentTrainingGoal goal, GoalCheck check) =>
        new(Loc.F("Goal_InGame", goal.Skill.Text(), goal.Progress), check.Text, check.Verdict switch
        {
            GoalVerdict.Matches => Palette.Good,
            GoalVerdict.Acceptable => Palette.Ok,
            GoalVerdict.Switch => Palette.Bad,
            _ => Palette.Neutral,
        });

    /// <summary>Salary, contract end, market comparison and a guide value for an offer.</summary>
    public IReadOnlyList<TrainingLineViewModel> Contract { get; }
    public bool HasContract => Contract.Count > 0;

    public static IBrush PayBrush(PayVerdict v) => v switch
    {
        PayVerdict.Fair => Palette.Good,
        PayVerdict.Underpaid or PayVerdict.Overpaid => Palette.Ok,
        PayVerdict.StronglyUnderpaid or PayVerdict.StronglyOverpaid => Palette.Bad,
        _ => Palette.Neutral,
    };

    private static List<TrainingLineViewModel> ContractLines(Player p, Core.Save.Contract? contract, SalaryMarket? market, DateOnly today)
    {
        var lines = new List<TrainingLineViewModel>();
        if (contract is null && market is null) return lines;
        var a = market?.Assess(p, contract, today);
        if (contract is not null)
            lines.Add(new TrainingLineViewModel(Loc.F("Contract_Line", contract.Salary, contract.End), a?.Text ?? "",
                a is null ? Palette.Neutral : PayBrush(a.Verdict)));
        if (market is not null)
            lines.Add(new TrainingLineViewModel(Loc.F("Contract_Demand", market.ExpectedDemand(p, today)),
                Loc.F("Contract_DemandHint", p.Character[5]), Palette.Ok));
        if (market is not null && a is not null)
            lines.Add(new TrainingLineViewModel(Loc.F("Contract_Offer", a.Low, a.High),
                Loc.F("Contract_Market", p.Level, SalaryMarket.Round(a.Fair), a.Low, a.High, market.SampleSize, p.Age(today) ?? 0),
                Palette.Analytiker));
        if (contract is { } c && (c.SigningFee > 0 || c.WinBonus > 0 || c.AppearanceBonus > 0))
            lines.Add(new TrainingLineViewModel(Loc.F("Contract_Extras", c.WinBonus, c.AppearanceBonus, c.SigningFee), "", Palette.Neutral));
        return lines;
    }

    public Player Player { get; }
    public string Header { get; }
    public string SubHeader { get; }
    public string Stars { get; }
    public IBrush StarBrush { get; }
    public string LevelText { get; }
    public string StrengthText { get; }
    public string TypeText { get; }
    public IBrush TypeBrush { get; }
    public IReadOnlyList<BarViewModel> Stats { get; }
    public IReadOnlyList<BarViewModel> Character { get; }
    public IReadOnlyList<BarViewModel> Skills { get; }
    public IReadOnlyList<BarViewModel> PositionValues { get; }
    public IReadOnlyList<TrainingLineViewModel> Training { get; }
    public IReadOnlyList<string> Hints { get; }
    public bool HasNoSkills => Skills.Count == 0;
}
