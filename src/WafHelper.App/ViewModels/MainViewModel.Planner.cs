using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.App.ViewModels;

/// <summary>One need on the market with its candidates.</summary>
public sealed record ScoutingNeedViewModel(string Title, string Brief, IBrush Brush, IReadOnlyList<TrainingLineViewModel> Targets)
{
    public bool HasTargets => Targets.Count > 0;
}

/// <summary>Kaderplaner tab: depth, own youth, scouting and contracts.</summary>
public partial class MainViewModel
{
    private const double DefaultTransferBudget = 300_000;

    public ObservableCollection<string> PlanSummary { get; } = [];
    public ObservableCollection<TrainingLineViewModel> PlanDepth { get; } = [];
    public ObservableCollection<TrainingLineViewModel> PlanYouth { get; } = [];
    public ObservableCollection<ScoutingNeedViewModel> PlanScouting { get; } = [];
    public ObservableCollection<TrainingLineViewModel> PlanContracts { get; } = [];
    [ObservableProperty] public partial bool HasPlan { get; set; }

    /// <summary>Transfer budget for the market search (€), saved in the settings.</summary>
    [ObservableProperty] public partial decimal? PlannerBudget { get; set; }

    /// <summary>Highest salary per year a new player may ask for (€); default: the squad's highest salary.</summary>
    [ObservableProperty] public partial decimal? PlannerMaxSalary { get; set; }

    private bool _plannerSettingsLoaded;

    partial void OnPlannerBudgetChanged(decimal? value) => OnPlannerLimitsChanged();
    partial void OnPlannerMaxSalaryChanged(decimal? value) => OnPlannerLimitsChanged();

    /// <summary>
    /// The manager's languages: read from the save's manager record; typed in the tab ("Deutsch, Englisch, Französisch")
    /// and saved as language IDs only when the record is not found.
    /// </summary>
    public string CoachLanguagesText
    {
        get => string.Join(", ", CoachLanguages.Select(GameTerms.Language));
        set
        {
            if (CoachLanguagesFromSave) return;
            var ids = (value ?? "").Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ParseLanguage).Where(id => id > 0).Distinct().ToList();
            _settings.CoachLanguages = ids.Count > 0 ? ids : null;
            _settings.Save();
            OnPropertyChanged();
            UpdatePlanner();
        }
    }

    /// <summary>True when the languages come from the save (the field is then read-only).</summary>
    public bool CoachLanguagesFromSave => _save?.Manager is { Languages.Count: > 0 };

    private IReadOnlyList<int> CoachLanguages =>
        _save?.Manager is { Languages.Count: > 0 } m ? m.Languages
        : _settings.CoachLanguages is { Count: > 0 } l ? l
        : [CountryLanguages.German];

    /// <summary>Language ID for a name in the current UI language (case-insensitive, prefix allowed: "franz" → Französisch).</summary>
    private static int ParseLanguage(string name)
    {
        var all = Enumerable.Range(1, GameTerms.LanguageCount).Select(i => (i, n: GameTerms.Language(i))).ToList();
        return all.FirstOrDefault(x => string.Equals(x.n, name, StringComparison.OrdinalIgnoreCase)).i is var exact and > 0
            ? exact
            : all.FirstOrDefault(x => x.n.StartsWith(name, StringComparison.OrdinalIgnoreCase)).i;
    }

    private void OnPlannerLimitsChanged()
    {
        if (!_plannerSettingsLoaded) return;
        _settings.PlannerBudget = (double?)PlannerBudget;
        _settings.PlannerMaxSalary = (double?)PlannerMaxSalary;
        _settings.Save();
        UpdatePlanner();
    }

    private void UpdatePlanner()
    {
        PlanSummary.Clear();
        PlanDepth.Clear();
        PlanYouth.Clear();
        PlanScouting.Clear();
        PlanContracts.Clear();
        OnPropertyChanged(nameof(CoachLanguagesText)); // language names follow the UI language
        OnPropertyChanged(nameof(CoachLanguagesFromSave));
        var proposal = Formations.FirstOrDefault()?.Proposal;
        if (_save is not { } save || proposal is null || save.Squad.Count == 0) { HasPlan = false; return; }
        var today = GameDate ?? DateOnly.FromDateTime(DateTime.Today);

        if (!_plannerSettingsLoaded)
        {
            var topSalary = save.Squad.Select(p => save.Contracts.GetValueOrDefault(p.Id)?.Salary ?? 0).DefaultIfEmpty(0).Max();
            PlannerBudget = (decimal)(_settings.PlannerBudget ?? DefaultTransferBudget);
            PlannerMaxSalary = (decimal)(_settings.PlannerMaxSalary ?? (topSalary > 0 ? topSalary : 150_000));
            _plannerSettingsLoaded = true;
        }

        var plan = new SquadPlanner(_evaluator).Plan(save, proposal, today, _salaryMarket,
            new PlannerOptions((double)(PlannerBudget ?? 0), (double)(PlannerMaxSalary ?? 0), CoachLanguages: CoachLanguages));

        foreach (var s in plan.Summary) PlanSummary.Add(s);

        foreach (var d in plan.Depth)
        {
            var starters = string.Join(", ", d.Starters.Select(s => $"{s.Player.LastName} {s.Strength:0.0}"));
            var backup = d.Backup is { } b ? $"{b.Player.LastName} {b.Strength:0.0}" : "–";
            var brush = d.Status switch
            {
                DepthStatus.NoBackup => Palette.Bad,
                DepthStatus.WeakStarter or DepthStatus.Expiring => Palette.Ok,
                _ => Palette.Good,
            };
            PlanDepth.Add(new TrainingLineViewModel($"{d.Position.Text()} · {starters} · {Loc.T("Ui_PlanBackup")}: {backup}", d.Text, brush));
        }

        foreach (var y in plan.Youth)
        {
            var title = Loc.F("Youth_Line", y.Player.ShortName, Loc.T($"Team_{y.Team}"), y.Player.Age(today), y.Position.Text(),
                y.Player.Level, GameTerms.Talent(y.Player.Talent)) + (y.LastU19Year ? " · " + Loc.T("Youth_LastYearTag") : "");
            var brush = y.Advice switch
            {
                YouthAdvice.PromoteNow or YouthAdvice.PromoteReady => Palette.Good,
                YouthAdvice.LastYearSign => Palette.Ok,
                YouthAdvice.LastYearRelease => Palette.Bad,
                _ => Palette.Neutral,
            };
            PlanYouth.Add(new TrainingLineViewModel(title, Join(y.Text, y.Notes), brush));
        }

        foreach (var n in plan.Scouting)
        {
            var targets = n.Targets.Select(t => TargetLine(t, today)).ToList();
            var brush = n.Need.Status == DepthStatus.NoBackup ? Palette.Bad : Palette.Ok;
            PlanScouting.Add(new ScoutingNeedViewModel($"{n.Need.Position.Text()} · {n.Need.Text}", n.Brief, brush, targets));
        }

        foreach (var c in plan.Contracts)
        {
            var end = c.Contract is { } k ? $" · {k.End:dd.MM.yyyy} · {SquadPlanner.Money(k.Salary)}" : "";
            var brush = c.Action switch
            {
                ContractAction.Extend or ContractAction.ExtendEarly => Palette.Good,
                ContractAction.ExtendShort => Palette.Ok,
                ContractAction.TransferList => Palette.Bad,
                _ => Palette.Neutral,
            };
            PlanContracts.Add(new TrainingLineViewModel(
                $"{Loc.T($"CAction_{c.Action}")} · {c.Player.ShortName} ({c.Player.Age(today)}, {c.Player.MainPosition.Text()}, {Loc.T("Ui_PlanLevel")} {c.Player.Level}){end}",
                Join(c.Text, c.Notes), brush));
        }
        HasPlan = true;
    }

    private static TrainingLineViewModel TargetLine(TransferTarget t, DateOnly today)
    {
        var title = Loc.F("Target_Line", t.Player.ShortName, t.Player.MainPosition.Text(), t.Player.Age(today), t.ClubName,
            t.Player.Level, t.Strength, t.Peak);
        var fee = t.Contract is null && t.ClubName == Loc.T("Target_NoClub") ? Loc.T("Target_FeeFree")
            : t.FreeInSummer ? Loc.F("Target_FeeSummer", t.MarketValue is { } mv ? SquadPlanner.Money(mv) : "?")
            : SquadPlanner.Money(t.Fee);
        var money = Loc.F("Target_Money",
            t.Contract is { } c ? c.End.ToString("dd.MM.yyyy") : "?",
            t.Contract is { } c2 ? SquadPlanner.Money(c2.Salary) : "?",
            SquadPlanner.Money(t.SalaryAsk),
            t.MarketValue is { } v ? SquadPlanner.Money(v) : "?",
            fee);
        var will = Loc.F("Target_Will", Loc.T($"Will_{t.Willingness}"), t.WillingnessReason);
        var lines = new List<string> { money, will, $"{Loc.T("Ui_PlanType")}: {t.Type.Text()}" };
        lines.AddRange(t.Notes);
        var brush = t.Willingness == Willingness.High ? Palette.Good : Palette.Ok;
        return new TrainingLineViewModel(title, string.Join("\n", lines), brush);
    }

    private static string Join(string text, IReadOnlyList<string> notes) =>
        notes.Count == 0 ? text : text + "\n" + string.Join("\n", notes);
}
