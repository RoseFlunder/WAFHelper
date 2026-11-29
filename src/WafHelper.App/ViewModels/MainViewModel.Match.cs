using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>
/// Match tab: suggestions at half time and around the 70th minute (research/LIVE_MATCH.md). The score and the moment
/// are typed in until they can be read from the running game.
/// </summary>
public partial class MainViewModel
{
    /// <summary>Lineup, philosophy and strength comparison the match advice is built on (set with every rebuild).</summary>
    private sealed record MatchBasis(LineupProposal Lineup, bool InGame, int Philosophy, int SuggestedOrientation, double StrengthDiff,
        IReadOnlyList<PhilosophyFit> Fits);

    private MatchBasis? _matchBasis;
    /// <summary>The user picked the pre-match orientation by hand; rebuilds keep it.</summary>
    private bool _plannedOrientationTouched;
    private bool _settingPlannedOrientation;

    [ObservableProperty] public partial decimal? MatchOwnGoals { get; set; } = 0;
    [ObservableProperty] public partial decimal? MatchOpponentGoals { get; set; } = 0;
    /// <summary>Half time (otherwise around the 70th minute); <see cref="MatchAt70"/> is its mirror for the second radio button.</summary>
    [ObservableProperty] public partial bool MatchAtHalfTime { get; set; } = true;
    public bool MatchAt70
    {
        get => !MatchAtHalfTime;
        set => MatchAtHalfTime = !value;
    }
    /// <summary>Ausrichtung chosen before the match (0–10); defaults to the app's suggestion for the active philosophy.</summary>
    [ObservableProperty] public partial int MatchPlannedOrientation { get; set; } = 5;

    /// <summary>Names of the 11 Ausrichtung steps in the current language (rebuilt on a language switch).</summary>
    [ObservableProperty] public partial IReadOnlyList<string> OrientationNames { get; set; } = [];

    [ObservableProperty] public partial string MatchBasisText { get; set; } = "";
    [ObservableProperty] public partial bool HasMatchAdvice { get; set; }
    public ObservableCollection<TrainingLineViewModel> MatchAdviceItems { get; } = [];

    partial void OnMatchOwnGoalsChanged(decimal? value) => ShowMatchAdvice();
    partial void OnMatchOpponentGoalsChanged(decimal? value) => ShowMatchAdvice();
    partial void OnMatchAtHalfTimeChanged(bool value)
    {
        OnPropertyChanged(nameof(MatchAt70));
        ShowMatchAdvice();
    }

    partial void OnMatchPlannedOrientationChanged(int value)
    {
        if (value < 0) return; // the combo box clears its selection while its items are replaced
        if (!_settingPlannedOrientation) _plannedOrientationTouched = true;
        ShowMatchAdvice();
    }

    [RelayCommand]
    private void ResetMatch()
    {
        MatchOwnGoals = 0;
        MatchOpponentGoals = 0;
        MatchAtHalfTime = true;
        _plannedOrientationTouched = false;
        if (_matchBasis is not null) SetPlannedOrientation(_matchBasis.SuggestedOrientation);
    }

    /// <summary>Basis for the match tab: the eleven set in the game (live mode) or else the recommended one.</summary>
    private void UpdateMatchBasis(LineupProposal recommended, LineupProposal? inGame)
    {
        var lineup = inGame ?? recommended;
        var analysis = Analyze(lineup);
        var tactic = TacticAdvisor.Advise(lineup, analysis);
        // the philosophy actually set in the game (own team record), otherwise the recommended one
        var philosophy = analysis?.OwnTactics?.Philosophy is >= 0 and < 9 and var active ? active : tactic.GamePhilosophy ?? 5;
        var outfield = lineup.StartingEleven.Where(a => a.Slot.Position != Position.TW).ToList();
        var avgFresh = outfield.Count == 0 ? 100 : outfield.Average(a => a.Player.Freshness);
        var settings = TacticSettingsAdvisor.Advise(lineup, analysis, philosophy, avgFresh, _evaluator);
        var orientation = settings.Settings.FirstOrDefault(s => s.Key == "Orientation")?.Level is >= 0 and var o ? o : 5;
        _matchBasis = new MatchBasis(lineup, inGame is not null, philosophy, orientation,
            analysis?.Duel(OpponentAnalysis.DuelTotal)?.Difference ?? 0, tactic.PhilosophyFits);

        var names = Enumerable.Range(0, 11).Select(i => Loc.T($"Orient_{i}")).ToList();
        if (!names.SequenceEqual(OrientationNames))
        {
            var keep = MatchPlannedOrientation;
            _settingPlannedOrientation = true;
            try { OrientationNames = names; }
            finally { _settingPlannedOrientation = false; }
            SetPlannedOrientation(keep);
        }

        var (min, max) = GuideData.OrientationRange(philosophy);
        if (!_plannedOrientationTouched || MatchPlannedOrientation < min || MatchPlannedOrientation > max)
            SetPlannedOrientation(orientation);
        ShowMatchAdvice();
    }

    private void SetPlannedOrientation(int value)
    {
        _settingPlannedOrientation = true;
        try { MatchPlannedOrientation = value; }
        finally { _settingPlannedOrientation = false; }
        ShowMatchAdvice();
    }

    private void ShowMatchAdvice()
    {
        MatchAdviceItems.Clear();
        if (_matchBasis is not { } b || GameDate is not { } today)
        {
            MatchBasisText = "";
            HasMatchAdvice = false;
            return;
        }

        var (min, max) = GuideData.OrientationRange(b.Philosophy);
        MatchBasisText = Loc.F(b.InGame ? "Ui_MatchBasisInGame" : "Ui_MatchBasisRecommended", GameTerms.Philosophy(b.Philosophy),
            Loc.T($"Orient_{min}"), Loc.T($"Orient_{max}"));

        var situation = new MatchSituation(MatchAtHalfTime ? MatchMoment.HalfTime : MatchMoment.Minute70,
            (int)(MatchOwnGoals ?? 0), (int)(MatchOpponentGoals ?? 0), b.Philosophy,
            Math.Clamp(MatchPlannedOrientation, 0, 10), b.StrengthDiff);
        foreach (var a in MatchAdvisor.Advise(b.Lineup, situation, _evaluator, today, b.Fits))
        {
            var brush = a.Kind switch
            {
                MatchAdviceKind.Tactic => Palette.Analytiker,
                MatchAdviceKind.Effort => Palette.Ok,
                _ => a.Out is null ? Palette.Neutral : Palette.Good,
            };
            MatchAdviceItems.Add(new TrainingLineViewModel(a.Title, a.Detail, brush));
        }
        HasMatchAdvice = MatchAdviceItems.Count > 0;
    }
}
