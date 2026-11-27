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

    /// <summary>Team training focus and the game's training goals against our recommendation.</summary>
    private void UpdateTraining(LineupProposal proposal)
    {
        TeamTraining.Clear();
        foreach (var f in TrainingAdvisor.TeamFocus(proposal))
            TeamTraining.Add(new TrainingLineViewModel(f.Skill.Text(), f.Reason, Palette.Ok));

        // goals set in the game vs. our recommendation, players to switch first
        GoalsInGame.Clear();
        var goals = CurrentTrainingGoals;
        var today = GameDate ?? DateOnly.FromDateTime(DateTime.Today);
        foreach (var (p, goal, check) in CurrentSquad.Where(p => goals.ContainsKey(p.Id))
                     .Select(p => (p, goal: goals[p.Id], check: TrainingAdvisor.Check(TrainingAdvisor.ForPlayer(p, today: today), goals[p.Id])))
                     .OrderByDescending(x => x.check.Verdict).ThenBy(x => x.p.MainPosition))
        {
            var line = PlayerDetailViewModel.GoalLine(p, goal, check);
            var player = p;
            GoalsInGame.Add(new TrainingLineViewModel($"{p.ShortName} · {line.Title}", line.Detail, line.Brush,
                new RelayCommand(() => SelectPlayer(player, switchTab: false))));
        }
        HasGoalsInGame = GoalsInGame.Count > 0;
    }
}
