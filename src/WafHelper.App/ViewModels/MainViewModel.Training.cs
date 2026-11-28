using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WafHelper.Core.Coach;
using WafHelper.Core.Live;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.App.ViewModels;

/// <summary>Training tab: team focus and the training goals set in the game.</summary>
public partial class MainViewModel
{
    public ObservableCollection<TrainingLineViewModel> TeamTraining { get; } = [];

    /// <summary>Every squad player's training goal in the game, compared with the recommendation.</summary>
    public ObservableCollection<TrainingLineViewModel> GoalsInGame { get; } = [];
    [ObservableProperty] public partial bool HasGoalsInGame { get; set; }

    /// <summary>Week plan like the game's training screen: seven day columns (Monday–Sunday), this week and the next.</summary>
    public ObservableCollection<WeekDayViewModel> WeekColumns { get; } = [];
    public ObservableCollection<WeekGroupViewModel> WeekGroups { get; } = [];
    public ObservableCollection<string> WeekHints { get; } = [];
    [ObservableProperty] public partial bool HasWeekGroups { get; set; }
    [ObservableProperty] public partial string WeekTitle { get; set; } = "";
    [ObservableProperty] public partial bool CanShowPreviousWeek { get; set; }
    [ObservableProperty] public partial bool CanShowNextWeek { get; set; }

    private WeekPlan? _weekPlan;
    private DateOnly _weekToday;
    private int _weekPage;

    [RelayCommand] private void PreviousWeek() { if (_weekPage > 0) { _weekPage--; ShowWeek(); } }
    [RelayCommand] private void NextWeek() { if (_weekPage < 1) { _weekPage++; ShowWeek(); } }

    /// <summary>
    /// Philosophy whose skills get the training bonus: the one set in the game (the team drills it), else our
    /// recommendation. Null before the first training update.
    /// </summary>
    private int? _trainingPhilosophy;

    private int? TrainingPhilosophy(LineupProposal proposal, OpponentAnalysis? analysis)
    {
        var played = (analysis?.OwnTactics ?? _save?.TeamSheets.GetValueOrDefault(_save.OwnTeam)?.Tactics)?.Philosophy;
        return played is >= 0 and < TacticalProfile.PhilosophyCount ? played : TacticAdvisor.Advise(proposal, analysis).GamePhilosophy;
    }

    /// <summary>Team training focus and the game's training goals against our recommendation.</summary>
    private void UpdateTraining(LineupProposal proposal)
    {
        _trainingPhilosophy = TrainingPhilosophy(proposal, Analyze(proposal));
        TeamTraining.Clear();
        foreach (var f in TrainingAdvisor.TeamFocus(proposal, philosophy: _trainingPhilosophy))
            TeamTraining.Add(new TrainingLineViewModel(f.Skill.Text(), f.Reason, Palette.Ok));

        // goals set in the game vs. our recommendation, players to switch first
        GoalsInGame.Clear();
        var goals = CurrentTrainingGoals;
        var today = GameDate ?? DateOnly.FromDateTime(DateTime.Today);
        foreach (var (p, goal, check) in CurrentSquad.Where(p => goals.ContainsKey(p.Id))
                     .Select(p => (p, goal: goals[p.Id], check: TrainingAdvisor.Check(TrainingAdvisor.ForPlayer(p, today: today, philosophy: _trainingPhilosophy), goals[p.Id])))
                     .OrderByDescending(x => x.check.Verdict).ThenBy(x => x.p.MainPosition))
        {
            var line = PlayerDetailViewModel.GoalLine(p, goal, check);
            var player = p;
            GoalsInGame.Add(new TrainingLineViewModel($"{p.ShortName} · {line.Title}", line.Detail, line.Brush,
                new RelayCommand(() => SelectPlayer(player, switchTab: false))));
        }
        HasGoalsInGame = GoalsInGame.Count > 0;

        UpdateWeekPlan(proposal, today, goals);
    }

    private void UpdateWeekPlan(LineupProposal proposal, DateOnly today, IReadOnlyDictionary<uint, CurrentTrainingGoal> goals)
    {
        WeekColumns.Clear(); WeekGroups.Clear(); WeekHints.Clear();
        if (_save is null) { HasWeekGroups = false; _weekPlan = null; return; }
        var analysis = Analyze(proposal);
        var input = new WeekInput(today,
            _save.Fixtures.Where(f => f.Date >= today).Select(f => f.Date).ToList(),
            CurrentSquad,
            proposal.StartingEleven.Select(a => a.Player.Id).ToHashSet(),
            analysis?.OwnTactics ?? _save.TeamSheets.GetValueOrDefault(_save.OwnTeam)?.Tactics,
            TacticAdvisor.Advise(proposal, analysis).GamePhilosophy,
            TrainingAdvisor.TeamFocus(proposal, philosophy: _trainingPhilosophy),
            goals,
            SceneFit.All(proposal.StartingEleven.Where(a => a.Slot.Position != Position.TW).Select(a => (a.Player, a.Slot.Position)).ToList(),
                analysis?.Lineup.Where(p => p.Position != Position.TW).Select(p => (p.Player, p.Position)).ToList()),
            _save.Fixtures.Where(f => f.Involves(_save.OwnTeam) && !f.IsHome(_save.OwnTeam)).Select(f => f.Date).ToHashSet());
        var plan = WeeklyPlanAdvisor.Plan(input);
        if (_weekPlan is null || _weekToday != today) _weekPage = 0;
        _weekPlan = plan;
        _weekToday = today;
        ShowWeek();

        var number = 2; // the game's group 1 is everybody else
        foreach (var g in plan.Groups)
            WeekGroups.Add(new WeekGroupViewModel(Loc.F("Ui_WeekGroupTitle", number++), GameTerms.TrainingGroup(g.Kind), g.Reason, g.Intensity,
                g.Players.Select(p => new WeekGroupRowViewModel(p.MainPosition.Text(), p.SecondaryPositions.Positions(), p.ShortName,
                    _evaluator.EstimatedStrength(p).ToString("0.0"), p.Form, p.Age(today)?.ToString() ?? "", p.Condition, p.Freshness)).ToList()));
        HasWeekGroups = WeekGroups.Count > 0;
        foreach (var h in plan.Hints) WeekHints.Add(h);
    }

    /// <summary>Seven columns Monday–Sunday of the shown game week; days before today are greyed out.</summary>
    private void ShowWeek()
    {
        WeekColumns.Clear();
        if (_weekPlan is null || _save is null) return;
        var monday = WeeklyPlanAdvisor.WeekStart(_weekToday).AddDays(7 * _weekPage);
        WeekTitle = Loc.F("Ui_WeekTitle", monday, monday.AddDays(6));
        CanShowPreviousWeek = _weekPage > 0;
        CanShowNextWeek = _weekPage < 1;
        var byDate = _weekPlan.Days.ToDictionary(d => d.Date);
        for (var d = monday; d < monday.AddDays(7); d = d.AddDays(1))
        {
            var date = Loc.F("Ui_WeekDate", d);
            if (!byDate.TryGetValue(d, out var day))
            {
                WeekColumns.Add(new WeekDayViewModel { Header = "–", HeaderBrush = Palette.Brush("#30363D"), DateText = date, IsPast = true });
                continue;
            }
            var fixture = _save.Fixtures.FirstOrDefault(f => f.Date == d && f.Involves(_save.OwnTeam));
            var nextFixture = _save.Fixtures.FirstOrDefault(f => f.Date > d && f.Involves(_save.OwnTeam));
            var opponent = nextFixture is null ? "" : _save.Clubs.TeamName(nextFixture.Opponent(_save.OwnTeam));
            var slots = day.Units.Select(u => WeekSlotViewModel.For(u, day.Intensity, opponent)).ToList();
            while (slots.Count < WeeklyPlanAdvisor.SlotsPerDay) slots.Add(WeekSlotViewModel.Empty);
            WeekColumns.Add(new WeekDayViewModel
            {
                Header = GameTerms.DayKind(day.Kind),
                HeaderBrush = WeekDayViewModel.KindBrush(day.Kind),
                DateText = date,
                Reason = day.Reason,
                IsMatch = day.Kind == DayKind.Match,
                MatchTitle = fixture is null ? "" : Loc.F("Ui_WeekMatchday", fixture.Matchday),
                Opponent = fixture is null ? "" : _save.Clubs.TeamName(fixture.Opponent(_save.OwnTeam)),
                Venue = fixture is null ? "" : Loc.T(fixture.IsHome(_save.OwnTeam) ? "Ui_WeekHome" : "Ui_WeekAway"),
                Slots = day.Kind == DayKind.Match ? [] : slots,
            });
        }
    }
}
