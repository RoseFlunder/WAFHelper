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

public sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name;
}

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly AppSettings _settings;
    private readonly PlayerEvaluator _evaluator = new();
    private readonly LineupPlanner _planner;
    private readonly DispatcherTimer _reloadDebounce;
    private FileSystemWatcher? _watcher;
    private CancellationTokenSource? _loadCts;
    private SaveGame? _save;
    private readonly HashSet<uint> _unavailable = [];
    private bool _suppressRecalc;

    // live game reading
    private readonly DispatcherTimer _liveTimer;
    private LiveGameReader? _live;
    private LiveSnapshot? _snapshot;
    private string _liveSignature = "";
    private bool _liveBusy;

    public MainViewModel() : this(AppSettings.Load()) { }

    public MainViewModel(AppSettings settings)
    {
        _settings = settings;
        _planner = new LineupPlanner(_evaluator);
        Languages = Loc.Languages.Select(l => new LanguageOption(l.Code, l.Name)).ToList();
        _selectedLanguage = Languages.FirstOrDefault(l => l.Code == Loc.Language) ?? Languages[0];
        AutoRefresh = settings.AutoRefresh;
        AlwaysOnTop = settings.AlwaysOnTop;
        LiveMode = settings.LiveMode;
        LiveStatus = Loc.T(LiveMode ? "Live_NotRunning" : "Live_Off");

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _liveTimer.Tick += async (_, _) => await PollLiveAsync();
        _liveTimer.Start();

        _reloadDebounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _reloadDebounce.Tick += async (_, _) =>
        {
            _reloadDebounce.Stop();
            Status = Loc.T("Status_AutoReload");
            RefreshSaveList(selectNewest: true);
            await LoadSelectedAsync();
        };

        RefreshSaveList(selectNewest: true);
        StartWatcher();
    }

    public string SaveFolder => _settings.SaveFolder ?? SaveGameLocator.DefaultSaveFolder;

    // ---------------------------------------------------------------- header
    public IReadOnlyList<LanguageOption> Languages { get; }

    private LanguageOption _selectedLanguage;
    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is null || value == _selectedLanguage) return;
            SetProperty(ref _selectedLanguage, value);
            Loc.SetLanguage(value.Code);
            _settings.Language = value.Code;
            _settings.Save();
            RebuildAll();
        }
    }

    public ObservableCollection<SaveFileInfo> Saves { get; } = [];

    [ObservableProperty]
    public partial SaveFileInfo? SelectedSave { get; set; }

    partial void OnSelectedSaveChanged(SaveFileInfo? value)
    {
        if (value is not null && !_suppressRecalc) _ = LoadSelectedAsync();
    }

    [ObservableProperty]
    public partial bool AutoRefresh { get; set; }

    partial void OnAutoRefreshChanged(bool value)
    {
        _settings.AutoRefresh = value;
        _settings.Save();
    }

    [ObservableProperty]
    public partial bool AlwaysOnTop { get; set; }

    partial void OnAlwaysOnTopChanged(bool value)
    {
        _settings.AlwaysOnTop = value;
        _settings.Save();
    }

    [ObservableProperty]
    public partial bool LiveMode { get; set; }

    partial void OnLiveModeChanged(bool value)
    {
        _settings.LiveMode = value;
        _settings.Save();
        if (!value) StopLive(Loc.T("Live_Off"));
        else
        {
            LiveStatus = Loc.T("Live_Connecting");
            _ = PollLiveAsync();
        }
    }

    [ObservableProperty]
    public partial string LiveStatus { get; set; } = "";

    [ObservableProperty]
    public partial IBrush LiveBrush { get; set; } = Palette.Neutral;

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string ClubTitle { get; set; } = "";

    [ObservableProperty]
    public partial string GameDateText { get; set; } = "";

    [ObservableProperty]
    public partial string NextMatchText { get; set; } = "";

    /// <summary>Next opponent: expected lineup, strength comparison, tactical profile.</summary>
    [ObservableProperty]
    public partial OpponentViewModel Opponent { get; set; } = OpponentViewModel.Empty;

    [ObservableProperty]
    public partial string NextMatchTip { get; set; } = "";

    /// <summary>Current in-game date: live from the game, otherwise estimated from the save.</summary>
    private DateOnly? GameDate => _snapshot?.GameDate ?? _save?.GameDate;

    // ---------------------------------------------------------------- squad
    public ObservableCollection<PlayerRowViewModel> Squad { get; } = [];

    // ---------------------------------------------------------------- lineup
    public ObservableCollection<FormationOptionViewModel> Formations { get; } = [];

    [ObservableProperty]
    public partial FormationOptionViewModel? SelectedFormation { get; set; }

    partial void OnSelectedFormationChanged(FormationOptionViewModel? value)
    {
        if (value is not null) ShowProposal(value.Proposal);
    }

    /// <summary>One or two pitches: the recommendation and — in live mode — the current lineup in the game.</summary>
    public ObservableCollection<PitchViewModel> Pitches { get; } = [];
    public ObservableCollection<string> Notes { get; } = [];

    [ObservableProperty]
    public partial bool HasNotes { get; set; }

    // ---------------------------------------------------------------- comparison with the game's lineup
    [ObservableProperty] public partial bool HasCompare { get; set; }
    [ObservableProperty] public partial string CompareSummary { get; set; } = "";
    [ObservableProperty] public partial string CompareIn { get; set; } = "";
    [ObservableProperty] public partial string CompareOut { get; set; } = "";
    [ObservableProperty] public partial bool HasCompareChanges { get; set; }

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
    public ObservableCollection<TrainingLineViewModel> TeamTraining { get; } = [];

    /// <summary>Who takes which task ("Aufgaben verteilen") in the recommended eleven.</summary>
    public ObservableCollection<TrainingLineViewModel> Tasks { get; } = [];
    [ObservableProperty] public partial bool HasTasks { get; set; }

    // ---------------------------------------------------------------- player detail
    [ObservableProperty]
    public partial PlayerDetailViewModel? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial bool HasSelectedPlayer { get; set; }

    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    // ================================================================ commands
    [RelayCommand]
    private async Task Reload()
    {
        // reload the save file AND re-read the running game from scratch
        _live?.Invalidate();
        _liveSignature = "";
        RefreshSaveList(selectNewest: false);
        await LoadSelectedAsync();
        await PollLiveAsync();
    }

    private void RefreshSaveList(bool selectNewest)
    {
        var current = SelectedSave?.Path;
        var list = SaveGameLocator.List(SaveFolder);
        _suppressRecalc = true;
        Saves.Clear();
        foreach (var s in list) Saves.Add(s);
        SelectedSave = selectNewest || current is null
            ? Saves.FirstOrDefault()
            : Saves.FirstOrDefault(s => s.Path == current) ?? Saves.FirstOrDefault();
        _suppressRecalc = false;
        if (Saves.Count == 0) Status = Loc.F("Status_NoSaves", SaveFolder);
    }

    public async Task LoadSelectedAsync()
    {
        if (SelectedSave is not { } file) return;
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        IsBusy = true;
        Status = Loc.F("Status_Loading", file.Name);
        var sw = Stopwatch.StartNew();
        try
        {
            var save = await Task.Run(() =>
            {
                var loaded = SaveGameReader.Load(file.Path, cts.Token);
                // decoding leaves ~400 MB of garbage (decompressed file on the large object heap) while the save keeps
                // ~50 MB
                ReleaseMemory();
                return loaded;
            }, cts.Token);
            if (cts.IsCancellationRequested) return;
            _save = save;
            _liveSignature = "";
            ClubTitle = $"{save.ClubName} · {save.ManagerName}";
            RebuildAll();
            Status = save.Squad.Count == 0
                ? Loc.T("Status_NoSquad")
                : Loc.F("Status_Loaded", file.Name, save.ClubName, save.Squad.Count, save.SavedAt, sw.Elapsed.TotalSeconds)
                  + $" · {save.Edition.Name}";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Status = Loc.F("Status_Error", ex.Message);
        }
        finally
        {
            if (cts == _loadCts) IsBusy = false;
        }
    }

    /// <summary>Next match from the save's schedule ("⚽ Sa, 18.09. · Preussen Dortmund 2 (A) · 5. Spieltag · in 12 Tagen").</summary>
    private void UpdateNextMatch(DateOnly? today)
    {
        NextMatchText = NextMatchTip = "";
        if (_save is not { OwnTeam: not 0 } save || today is not { } d) return;
        var upcoming = save.Fixtures.Where(f => f.Date >= d).Take(6).ToList();
        if (upcoming.Count == 0) return;
        string Line(Fixture f) => Loc.F("Ui_NextMatch", f.Date, save.Clubs.TeamName(f.Opponent(save.OwnTeam)),
            Loc.T(f.IsHome(save.OwnTeam) ? "Ui_Home" : "Ui_Away"), f.Matchday, DaysText(f.Date.DayNumber - d.DayNumber));
        NextMatchText = Line(upcoming[0]);
        NextMatchTip = Loc.F("Ui_NextMatchTip", string.Join('\n', upcoming.Select(Line)));
    }

    private static string DaysText(int days) => days switch
    {
        0 => Loc.T("Ui_Today"),
        1 => Loc.T("Ui_Tomorrow"),
        _ => Loc.F("Ui_InDays", days),
    };

    // ================================================================ building the view
    /// <summary>Rebuilds every text and list (after loading or switching the language).</summary>
    private void RebuildAll()
    {
        if (_save is null) return;
        // live mode: the game's own per-position strength where available, the model otherwise
        _evaluator.GameTables = _snapshot?.StrengthTables is { Count: > 0 } tables ? tables : null;
        var selectedId = SelectedPlayer?.Player.Id;
        Squad.Clear();
        var today = GameDate;
        var exact = _snapshot is { GameDateExact: true };
        GameDateText = today is { } d ? Loc.F(exact ? "Ui_GameDate" : "Ui_GameDateEstimated", d) : "";
        UpdateNextMatch(today);
        _suppressAvailability = true;
        foreach (var p in CurrentSquad.OrderBy(p => p.MainPosition).ThenByDescending(p => p.Level))
        {
            var row = new PlayerRowViewModel(p, _evaluator, OnAvailabilityChanged, today);
            // injured players are never available; others keep the user's manual choice
            row.IsAvailable = !row.IsInjured && !_unavailable.Contains(p.Id);
            Squad.Add(row);
        }
        _suppressAvailability = false;
        UpdateSalaries();
        Recalculate();
        SelectedPlayer = null;
        if (selectedId is { } id && CurrentSquad.FirstOrDefault(p => p.Id == id) is { } sel) SelectPlayer(sel);
        else HasSelectedPlayer = false;
    }

    /// <summary>Training goals set in the game: live when available, otherwise from the save.</summary>
    private IReadOnlyDictionary<uint, CurrentTrainingGoal> CurrentTrainingGoals =>
        _snapshot?.TrainingGoals is { Count: > 0 } live ? live : _save?.TrainingGoals ?? new Dictionary<uint, CurrentTrainingGoal>();

    /// <summary>Live values from the running game when available, otherwise the save game.</summary>
    private IReadOnlyList<Player> CurrentSquad =>
        _snapshot is { Squad.Count: > 0 } snap ? snap.Squad : _save?.Squad ?? [];

    private bool _suppressAvailability;

    private void OnAvailabilityChanged()
    {
        if (_suppressAvailability) return;
        // remember only manual choices; injuries are re-applied from the game data
        _unavailable.Clear();
        foreach (var r in Squad.Where(r => !r.IsAvailable && !r.IsInjured)) _unavailable.Add(r.Player.Id);
        Recalculate();
    }

    private void Recalculate()
    {
        var available = Squad.Where(r => r.IsAvailable).Select(r => r.Player).ToList();
        var keepFormation = SelectedFormation?.Proposal.Formation.Name;
        var proposals = available.Count >= 11 ? _planner.PlanAll(available) : [];
        // opponent-aware: among nearly equal formations prefer the one that fits the next opponent's XI
        var (ordered, reason, _) = MatchupAdvisor.Order(proposals, proposals.Count > 0 ? Analyze(null) : null);
        proposals = reason is null ? ordered : [ordered[0] with { Notes = [reason, .. ordered[0].Notes] }, .. ordered.Skip(1)];

        Formations.Clear();
        for (var i = 0; i < proposals.Count; i++)
            Formations.Add(new FormationOptionViewModel(proposals[i], i == 0));
        SelectedFormation = Formations.FirstOrDefault(f => f.Proposal.Formation.Name == keepFormation) ?? Formations.FirstOrDefault();
        if (SelectedFormation is null) { ClearLineup(); UpdateOpponent(Analyze(null)); }
    }

    /// <summary>Next opponent against the given own XI (null without save, date or fixture).</summary>
    private OpponentAnalysis? Analyze(LineupProposal? own) =>
        _save is not null && GameDate is { } today ? OpponentAnalysis.Build(_save, today, _evaluator, own) : null;

    private void UpdateOpponent(OpponentAnalysis? analysis) =>
        Opponent = analysis is not null ? new OpponentViewModel(analysis, SelectPlayer) : OpponentViewModel.Empty;

    private void ClearLineup()
    {
        Pitches.Clear();
        Notes.Clear();
        HasNotes = false;
    }

    private void ShowProposal(LineupProposal proposal)
    {
        ClearLineup();
        var current = BuildInGameProposal();
        var currentIds = current?.StartingEleven.Select(a => a.Player.Id).ToHashSet();
        var recommendedIds = proposal.StartingEleven.Select(a => a.Player.Id).ToHashSet();

        Pitches.Add(BuildPitch(proposal, Loc.T("Pitch_Recommended"), Palette.Good,
            a => currentIds is not null && !currentIds.Contains(a.Player.Id) ? SlotDiff.In : SlotDiff.None));
        if (current is not null)
            Pitches.Add(BuildPitch(current, Loc.T("Pitch_Current"), Palette.Analytiker,
                a => !recommendedIds.Contains(a.Player.Id) ? SlotDiff.Out : SlotDiff.None));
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

        UpdateComparison(proposal);
        UpdateOpponent(Analyze(proposal));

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
            GoalsInGame.Add(new TrainingLineViewModel($"{p.ShortName} · {line.Title}", line.Detail, line.Brush));
        }
        HasGoalsInGame = GoalsInGame.Count > 0;
    }

    /// <summary>Index of the "Spieler" tab (Taktik, Training, Verträge, Spieler, Gegner).</summary>
    private const int PlayerTabIndex = 3;

    private SalaryMarket? _salaryMarket;

    /// <summary>Squad salaries against the league market, most notable first.</summary>
    public ObservableCollection<TrainingLineViewModel> Salaries { get; } = [];
    [ObservableProperty] public partial bool HasSalaries { get; set; }

    private void UpdateSalaries()
    {
        Salaries.Clear();
        var today = GameDate ?? DateOnly.FromDateTime(DateTime.Today);
        _salaryMarket = _save is not null ? SalaryMarket.Build(_save, today) : null;
        if (_save is null || _salaryMarket is null) { HasSalaries = false; return; }
        foreach (var (p, a) in CurrentSquad.Select(p => (p, a: _salaryMarket.Assess(p, _save.Contracts.GetValueOrDefault(p.Id), today)))
                     .OrderByDescending(x => Math.Abs(Math.Log(Math.Max(x.a.Ratio, 0.01)))))
        {
            var end = _save.Contracts.TryGetValue(p.Id, out var c) ? Loc.F("Contract_Line", c.Salary, c.End) : Loc.T("Pay_Unknown");
            Salaries.Add(new TrainingLineViewModel($"{p.ShortName} (L{p.Level}) · {end}", a.Text, PlayerDetailViewModel.PayBrush(a.Verdict)));
        }
        HasSalaries = Salaries.Count > 0;
    }

    /// <summary>Every squad player's training goal in the game, compared with the recommendation.</summary>
    public ObservableCollection<TrainingLineViewModel> GoalsInGame { get; } = [];
    [ObservableProperty] public partial bool HasGoalsInGame { get; set; }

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

    [ObservableProperty]
    public partial PlayerRowViewModel? SelectedRow { get; set; }

    partial void OnSelectedRowChanged(PlayerRowViewModel? value)
    {
        if (value is not null) SelectPlayer(value.Player);
    }

    private void SelectPlayer(Player p)
    {
        // the game's date, not the computer's: ages (and the veteran pay rule) depend on it
        SelectedPlayer = new PlayerDetailViewModel(p, _evaluator, GameDate ?? DateOnly.FromDateTime(DateTime.Today),
            CurrentTrainingGoals.GetValueOrDefault(p.Id), _save?.Contracts.GetValueOrDefault(p.Id), _salaryMarket);
        HasSelectedPlayer = true;
        SelectedTab = PlayerTabIndex;
    }

    private PitchViewModel BuildPitch(LineupProposal p, string title, IBrush accent, Func<SlotAssignment, SlotDiff> diff) =>
        new(title,
            Loc.F("Pitch_Subtitle", p.Formation.Name, p.AverageValue,
                p.StartingEleven.Count == 0 ? 0 : p.StartingEleven.Average(x => x.Rating.Strength)),
            p.StartingEleven.Select(a => new PitchSlotViewModel(a, SelectPlayer, diff(a))).ToList(),
            p.Bench.Select((b, i) => new BenchItemViewModel(b, i + 1, SelectPlayer)).ToList(),
            accent);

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

    // ================================================================ live game reading
    private async Task PollLiveAsync()
    {
        if (!LiveMode || _liveBusy || !OperatingSystem.IsWindows()) return;
        if (_save is null)
        {
            SetLiveStatus("Live_NeedSave");
            return;
        }

        if (_live is { HasExited: true })
        {
            StopLive(Loc.T("Live_NotRunning"));
            return;
        }
        if (_live is null)
        {
            _live = LiveGameReader.TryAttach(_save.Edition);
            if (_live is null)
            {
                SetLiveStatus("Live_NotRunning");
                return;
            }
            // RAM layout and name pools must come from the same release as the loaded save
            if (_live.Edition != _save.Edition)
            {
                StopLive(Loc.F("Live_OtherEdition", _live.Edition.Name, _save.Edition.Name));
                return;
            }
            SetLiveStatus("Live_Connecting");
        }

        _liveBusy = true;
        var reader = _live;
        var save = _save;
        try
        {
            var snap = await Task.Run(() =>
            {
                var s = reader.Read(save);
                if (s.FullScan) ReleaseMemory(); // a full heap scan leaves ~150 MB of buffers and candidate lists behind
                return s;
            });
            if (!LiveMode || reader != _live) return;
            if (snap.LineupOrder.Count == 0)
            {
                _snapshot = null;
                SetLiveStatus("Live_NoLineup");
                return;
            }
            _snapshot = snap;
            var tableCount = snap.StrengthTables?.Count ?? 0;
            LiveStatus = Loc.F("Live_Connected", snap.ReadAt) +
                         (tableCount > 0 ? Loc.F("Live_Tables", tableCount) : Loc.T("Live_NoTables"));
            LiveBrush = Palette.Good;
            var signature = $"{snap.GameDate}|" + string.Join(';', snap.LineupOrder) + "|" +
                            string.Join(';', snap.Squad.Select(p => $"{p.Id}:{p.Level}:{p.Form}:{p.Condition}:{p.Freshness}")) + "|" +
                            // moving a player on the pitch changes only his coordinates (and his current-spot value)
                            string.Join(';', snap.StarterPositions ?? []) + "|" +
                            string.Join(';', (snap.TrainingGoals ?? new Dictionary<uint, CurrentTrainingGoal>())
                                .OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{(int)kv.Value.Skill}:{kv.Value.Progress}")) + "|" +
                            string.Join(';', (snap.StrengthTables ?? new Dictionary<uint, PositionStrengthTable>())
                                .OrderBy(kv => kv.Key).Select(kv => kv.Value.Current.ToString("0.00", CultureInfo.InvariantCulture))) + "|" +
                            string.Join(';', (snap.StrengthTables ?? new Dictionary<uint, PositionStrengthTable>())
                                .OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{string.Join(',', kv.Value.ByPosition.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture)))}"));
            if (signature != _liveSignature)
            {
                _liveSignature = signature;
                RebuildAll();
            }
        }
        catch (Exception ex)
        {
            StopLive(Loc.F("Status_Error", ex.Message));
        }
        finally
        {
            _liveBusy = false;
        }
    }

    /// <summary>
    /// Collects and compacts (large object heap included) after the two memory-heavy steps, loading a save and a full
    /// live scan, instead of waiting for memory pressure: the app runs next to the game.
    /// </summary>
    private static void ReleaseMemory()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private void SetLiveStatus(string key)
    {
        LiveStatus = Loc.T(key);
        LiveBrush = Palette.Neutral;
    }

    private void StopLive(string status)
    {
        _live?.Dispose();
        _live = null;
        var hadSnapshot = _snapshot is not null;
        _snapshot = null;
        _liveSignature = "";
        LiveStatus = status;
        LiveBrush = Palette.Neutral;
        HasCompare = false;
        if (hadSnapshot) RebuildAll();
    }

    // ================================================================ auto refresh
    private void StartWatcher()
    {
        if (!Directory.Exists(SaveFolder)) return;
        _watcher = new FileSystemWatcher(SaveFolder, "*.bin")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnSaveFolderChanged;
        _watcher.Created += OnSaveFolderChanged;
        _watcher.Renamed += OnSaveFolderChanged;
    }

    private void OnSaveFolderChanged(object sender, FileSystemEventArgs e)
    {
        if (!AutoRefresh) return;
        // the game writes the file in several chunks: restart the debounce on every event
        Dispatcher.UIThread.Post(() =>
        {
            _reloadDebounce.Stop();
            _reloadDebounce.Start();
        });
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _loadCts?.Cancel();
        _liveTimer.Stop();
        _live?.Dispose();
    }
}
