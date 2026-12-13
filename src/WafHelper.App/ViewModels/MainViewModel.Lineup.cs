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

/// <summary>Formations, pitches (recommendation and the lineup set in the game), comparison, notes.</summary>
public partial class MainViewModel
{
    // ---------------------------------------------------------------- lineup
    public ObservableCollection<FormationOptionViewModel> Formations { get; } = [];

    [ObservableProperty]
    public partial FormationOptionViewModel? SelectedFormation { get; set; }

    partial void OnSelectedFormationChanged(FormationOptionViewModel? value)
    {
        if (value is not null) ShowProposal(value.Proposal);
    }

    private PitchViewModel? _recommendedPitch, _inGamePitch;

    /// <summary>The pitch on screen: the recommendation or — in live mode, switched — the lineup set in the game.</summary>
    [ObservableProperty] public partial PitchViewModel? Pitch { get; set; }

    /// <summary>Show the lineup set in the game instead of the recommendation (pitch and tactics tab follow it).</summary>
    [ObservableProperty] public partial bool ShowInGame { get; set; }

    partial void OnShowInGameChanged(bool value)
    {
        UpdateShownPitch();
        ShowTactics();
    }

    [RelayCommand] private void ShowRecommendedPitch() => ShowInGame = false;
    [RelayCommand] private void ShowInGamePitch() => ShowInGame = true;

    private void UpdateShownPitch() => Pitch = ShowInGame && _inGamePitch is not null ? _inGamePitch : _recommendedPitch;
    public ObservableCollection<string> Notes { get; } = [];

    [ObservableProperty]
    public partial bool HasNotes { get; set; }

    // ---------------------------------------------------------------- comparison with the game's lineup
    [ObservableProperty] public partial bool HasCompare { get; set; }
    [ObservableProperty] public partial string CompareSummary { get; set; } = "";
    [ObservableProperty] public partial string CompareIn { get; set; } = "";
    [ObservableProperty] public partial string CompareOut { get; set; } = "";
    [ObservableProperty] public partial bool HasCompareChanges { get; set; }

    // ---------------------------------------------------------------- rotation (starts for unhappy players)
    public sealed record RotationOption(RotationMode Mode, string Name);

    /// <summary>Rebuilt on each read so the names follow the UI language (records compare by value).</summary>
    public IReadOnlyList<RotationOption> RotationOptions =>
        Enum.GetValues<RotationMode>().Select(m => new RotationOption(m, Loc.T($"Rot_{m}"))).ToList();

    public RotationOption SelectedRotation
    {
        get => RotationOptions.First(o => o.Mode == _settings.Rotation);
        set
        {
            if (value is null || value.Mode == _settings.Rotation) return;
            _settings.Rotation = value.Mode;
            _settings.Save();
            OnPropertyChanged();
            Recalculate();
        }
    }

    /// <summary>The strongest eleven without rotation – the squad planner judges depth against it.</summary>
    private LineupProposal? _strongestProposal;

    private void Recalculate()
    {
        var available = Squad.Where(r => r.IsAvailable).Select(r => r.Player).ToList();
        var keepFormation = SelectedFormation?.Proposal.Formation.Name;
        var opponent = available.Count >= 11 ? Analyze(null) : null;
        var proposals = OrderByMatchup(available.Count >= 11 ? _planner.PlanAll(available) : [], opponent);
        _strongestProposal = proposals.FirstOrDefault();

        // give unhappy players a start where the gap to the next opponent allows it
        if (_strongestProposal is { } strongest && _settings.Rotation != RotationMode.Off)
        {
            var gap = Analyze(strongest)?.Duel(OpponentAnalysis.DuelTotal)?.Difference;
            var policy = RotationPolicy.For(_settings.Rotation, gap);
            if (policy.MaxSwaps > 0) proposals = OrderByMatchup(_planner.PlanAll(available, policy), opponent);
        }

        Formations.Clear();
        for (var i = 0; i < proposals.Count; i++)
            Formations.Add(new FormationOptionViewModel(proposals[i], i == 0));
        SelectedFormation = Formations.FirstOrDefault(f => f.Proposal.Formation.Name == keepFormation) ?? Formations.FirstOrDefault();
        if (SelectedFormation is null) { ClearLineup(); UpdateOpponent(Analyze(null)); }
    }

    /// <summary>Opponent-aware: among nearly equal formations prefer the one that fits the next opponent's XI.</summary>
    private static IReadOnlyList<LineupProposal> OrderByMatchup(IReadOnlyList<LineupProposal> proposals, OpponentAnalysis? opponent)
    {
        if (proposals.Count == 0) return proposals;
        var (ordered, reason, _) = MatchupAdvisor.Order(proposals, opponent);
        return reason is null ? ordered : [ordered[0] with { Notes = [reason, .. ordered[0].Notes] }, .. ordered.Skip(1)];
    }

    /// <summary>Next opponent against the given own XI (null without save, date or fixture).</summary>
    private OpponentAnalysis? Analyze(LineupProposal? own) =>
        _save is not null && GameDate is { } today ? OpponentAnalysis.Build(_save, today, _evaluator, own) : null;

    private void UpdateOpponent(OpponentAnalysis? analysis) =>
        Opponent = analysis is not null ? new OpponentViewModel(analysis, SelectPlayer) : OpponentViewModel.Empty;

    private void ClearLineup()
    {
        _recommendedPitch = _inGamePitch = null;
        Pitch = null;
        Notes.Clear();
        HasNotes = false;
    }

    private void ShowProposal(LineupProposal proposal)
    {
        ClearLineup();
        var current = BuildInGameProposal();
        var currentIds = current?.StartingEleven.Select(a => a.Player.Id).ToHashSet();
        var recommendedIds = proposal.StartingEleven.Select(a => a.Player.Id).ToHashSet();

        _recommendedPitch = BuildPitch(proposal, Loc.T("Pitch_Recommended"), Palette.Good,
            a => currentIds is not null && !currentIds.Contains(a.Player.Id) ? SlotDiff.In : SlotDiff.None, recommendation: true);
        _inGamePitch = current is null ? null : BuildPitch(current, Loc.T("Pitch_Current"), Palette.Analytiker,
            a => !recommendedIds.Contains(a.Player.Id) ? SlotDiff.Out : SlotDiff.None, recommendation: false);
        UpdateShownPitch();
        foreach (var n in proposal.Notes) Notes.Add(n);
        foreach (var n in current?.Notes ?? []) Notes.Add(n); // in-game lineup: players off their ideal spot
        HasNotes = Notes.Count > 0;

        // mark roles in the squad list
        var starters = proposal.StartingEleven.ToDictionary(a => a.Player.Id, a => a.Slot.Position);
        var bench = proposal.Bench.Select((b, i) => (b.Player.Id, i)).ToDictionary(x => x.Id, x => x.i + 1);
        foreach (var row in Squad)
        {
            if (starters.TryGetValue(row.Player.Id, out var pos)) { row.Role = pos.Text(); row.RoleBrush = Palette.Good; }
            else if (bench.TryGetValue(row.Player.Id, out var b)) { row.Role = $"B{b}"; row.RoleBrush = Palette.Analytiker; }
            else { row.Role = ""; row.RoleBrush = Brushes.Transparent; }
        }

        _shownProposal = proposal;
        _shownInGame = current;
        HasInGameLineup = current is not null;
        ShowTactics();
        UpdateMatchBasis(proposal, current);

        UpdateComparison(proposal);
        UpdateOpponent(Analyze(proposal));
        UpdateTraining(proposal);
    }

    private PitchViewModel BuildPitch(LineupProposal p, string title, IBrush accent, Func<SlotAssignment, SlotDiff> diff, bool recommendation) =>
        new(title,
            Loc.F("Pitch_Subtitle", p.Formation.Name, p.AverageValue,
                p.StartingEleven.Count == 0 ? 0 : p.StartingEleven.Average(x => x.Rating.Strength)),
            p.StartingEleven.Select(a => new PitchSlotViewModel(a, SelectPlayer, diff(a))).ToList(),
            p.Bench.Select((b, i) => new BenchItemViewModel(b, i + 1, SelectPlayer)).ToList(),
            Reserves(p),
            accent,
            recommendation);

    /// <summary>Everybody of the squad outside the eleven and the bench, in squad-list order; unavailable ones dimmed.</summary>
    private List<BenchItemViewModel> Reserves(LineupProposal p)
    {
        var used = p.StartingEleven.Select(a => a.Player.Id).Concat(p.Bench.Select(b => b.Player.Id)).ToHashSet();
        return Squad.Where(r => !used.Contains(r.Player.Id))
            .Select(r => new BenchItemViewModel(
                new BenchPick(r.Player, r.Player.MainPosition, _evaluator.Rate(r.Player, r.Player.MainPosition),
                    Loc.T(r.IsAvailable ? "Reserve_Available" : "Reserve_Unavailable"), PlayerTypeEstimator.Estimate(r.Player)),
                0, SelectPlayer, unavailable: !r.IsAvailable))
            .ToList();
    }

    /// <summary>The lineup currently set in the game (live mode), placed at the game's own pitch coordinates.</summary>
    private LineupProposal? BuildInGameProposal() =>
        _snapshot is { StarterPositions: { Count: 11 } spots } snap
            ? InGameLineup.Build(CurrentSquad, snap.StartingEleven, spots, snap.Bench, _evaluator)
            : null;

    private void UpdateComparison(LineupProposal proposal)
    {
        if (_snapshot is not { LineupOrder.Count: >= 11 } snap)
        {
            HasCompare = false;
            return;
        }
        var names = CurrentSquad.ToDictionary(p => p.Id, p => p.LastName);
        string Name(uint id) => names.TryGetValue(id, out var n) ? n : id.ToString();
        var game = snap.StartingEleven.ToHashSet();
        var recommended = proposal.StartingEleven.Select(a => a.Player.Id).ToList();
        var inIds = recommended.Where(id => !game.Contains(id)).ToList();
        var outIds = snap.StartingEleven.Where(id => !recommended.Contains(id)).ToList();
        CompareSummary = inIds.Count == 0 ? Loc.T("Cmp_Same") : Loc.F("Cmp_Match", 11 - inIds.Count);
        CompareIn = $"{Loc.T("Cmp_In")}: {string.Join(", ", inIds.Select(Name))}";
        CompareOut = $"{Loc.T("Cmp_Out")}: {string.Join(", ", outIds.Select(Name))}";
        HasCompareChanges = inIds.Count > 0;
        HasCompare = true;
    }
}
