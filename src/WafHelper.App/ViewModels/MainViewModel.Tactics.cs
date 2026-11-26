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

/// <summary>Tactics tab: philosophy, settings, lanes, player types and tasks.</summary>
public partial class MainViewModel
{
    // ---------------------------------------------------------------- tactic / training
    [ObservableProperty] public partial string Philosophy { get; set; } = "";
    [ObservableProperty] public partial string PhilosophyReason { get; set; } = "";
    [ObservableProperty] public partial string Pressing { get; set; } = "";
    [ObservableProperty] public partial string Effort { get; set; } = "";
    [ObservableProperty] public partial string WingPlay { get; set; } = "";
    public ObservableCollection<BarViewModel> TacticBars { get; } = [];
    public ObservableCollection<BarViewModel> TypeBars { get; } = [];
    public ObservableCollection<string> TypeNotes { get; } = [];
    /// <summary>Why the game philosophy was chosen (strength comparison, training level, opponent's pressing).</summary>
    public ObservableCollection<string> PhilosophyReasons { get; } = [];
    /// <summary>Notes for the next match (duels, opponent's tactics, key player).</summary>
    public ObservableCollection<string> MatchNotes { get; } = [];
    [ObservableProperty] public partial bool HasMatchNotes { get; set; }
    /// <summary>Recommended values for the game's tactics screen (orientation, pressing, sliders, fouls).</summary>
    public ObservableCollection<SettingAdvice> SettingItems { get; } = [];
    /// <summary>Five attacking lanes: advantage and recommended share.</summary>
    public ObservableCollection<BarViewModel> LaneBars { get; } = [];
    [ObservableProperty] public partial bool HasLanes { get; set; }
    [ObservableProperty] public partial string SideSwitchText { get; set; } = "";
    [ObservableProperty] public partial string SideSwitchReason { get; set; } = "";

    /// <summary>Who takes which task ("Aufgaben verteilen") in the recommended eleven.</summary>
    public ObservableCollection<TrainingLineViewModel> Tasks { get; } = [];
    [ObservableProperty] public partial bool HasTasks { get; set; }

    private LineupProposal? _shownProposal, _shownInGame;

    /// <summary>Live mode: the game currently has a lineup set (the tactics tab can be built for it).</summary>
    [ObservableProperty] public partial bool HasInGameLineup { get; set; }

    /// <summary>Tactics tab for the lineup set in the game instead of the recommended eleven.</summary>
    [ObservableProperty] public partial bool TacticsForInGame { get; set; }

    partial void OnTacticsForInGameChanged(bool value) => ShowTactics();

    /// <summary>Philosophy, settings, lanes, player types and tasks for the recommended or the in-game eleven.</summary>
    private void ShowTactics()
    {
        var proposal = TacticsForInGame && _shownInGame is not null ? _shownInGame : _shownProposal;
        if (proposal is null) return;
        var analysis = Analyze(proposal);
        var tactic = TacticAdvisor.Advise(proposal, analysis);
        Philosophy = tactic.Philosophy;
        PhilosophyReason = tactic.PhilosophyReason;
        PhilosophyReasons.Clear();
        foreach (var r in tactic.GamePhilosophyReasons) PhilosophyReasons.Add(r);
        MatchNotes.Clear();
        foreach (var n in tactic.MatchNotes) MatchNotes.Add(n);
        HasMatchNotes = MatchNotes.Count > 0;

        var outfield = proposal.StartingEleven.Where(a => a.Slot.Position != Position.TW).ToList();
        var avgFresh = outfield.Count == 0 ? 100 : outfield.Average(a => a.Player.Freshness);
        var settings = TacticSettingsAdvisor.Advise(proposal, analysis, tactic.GamePhilosophy ?? 5, avgFresh, _evaluator);
        SettingItems.Clear();
        foreach (var s in settings.Settings) SettingItems.Add(s);
        LaneBars.Clear();
        foreach (var l in settings.Lanes)
            LaneBars.Add(new BarViewModel(l.Name, Math.Max(3, l.Percent * 2.5),
                $"{l.Advantage.ToString("+0.0;-0.0;±0", Loc.Culture)} · {l.Percent} %",
                l.Advantage >= 0.3 ? Palette.Good : l.Advantage <= -0.3 ? Palette.Bad : Palette.Ok));
        HasLanes = LaneBars.Count > 0;
        SideSwitchText = Loc.T(settings.SideSwitch ? "Ui_On" : "Ui_Off");
        SideSwitchReason = settings.SideSwitchReason;
        Pressing = tactic.Pressing;
        Effort = tactic.Einsatz;
        WingPlay = tactic.Fluegelspiel;
        TacticBars.Clear();
        foreach (var f in tactic.PhilosophyFits.OrderByDescending(f => f.Index == tactic.GamePhilosophy).ThenByDescending(f => f.SkillSum))
        {
            var chosen = f.Index == tactic.GamePhilosophy;
            var trained = f.Trained is { } t ? $" · {t} %" : "";
            TacticBars.Add(new BarViewModel((chosen ? "▶ " : "") + f.Name, Math.Max(3, f.Score * 100),
                f.StarText + trained,
                f.Trained is < TacticAdvisor.MinTrained ? Palette.Neutral : f.Stars >= 3 ? Palette.Good : f.Stars >= 2 ? Palette.Ok : Palette.Bad,
                Loc.F("Ui_PhilosophyFitTip", string.Join(", ", f.Skills.Select(s => s.Text())), f.SkillSum, f.Effort)));
        }
        TypeBars.Clear();
        foreach (var t in Enum.GetValues<PlayerType>())
        {
            var n = proposal.TypeCounts.GetValueOrDefault(t);
            TypeBars.Add(new BarViewModel($"{Palette.GlyphForType(t)} {t.Text()}", n * 100.0 / 11, n.ToString(),
                n == 0 ? Palette.Bad : Palette.ForType(t)));
        }
        TypeNotes.Clear();
        foreach (var n in tactic.TypeBalanceNotes) TypeNotes.Add(n);

        Tasks.Clear();
        foreach (var t in TaskAdvisor.Advise(proposal, GameDate))
            Tasks.Add(new TrainingLineViewModel(Loc.F("Task_Line", t.TaskText, t.Player.ShortName),
                t.Reason + (t.Alternative is { } alt ? Loc.F("Task_Alternative", alt.ShortName) : ""), Palette.Neutral));
        HasTasks = Tasks.Count > 0;
    }
}
