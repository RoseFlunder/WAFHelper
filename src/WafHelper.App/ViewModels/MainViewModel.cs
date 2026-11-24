using System.Collections.ObjectModel;
using System.Diagnostics;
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

    public ObservableCollection<PitchSlotViewModel> PitchSlots { get; } = [];
    public ObservableCollection<BenchItemViewModel> Bench { get; } = [];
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
    public ObservableCollection<TrainingLineViewModel> TeamTraining { get; } = [];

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
        RefreshSaveList(selectNewest: false);
        await LoadSelectedAsync();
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
            var save = await Task.Run(() => SaveGameReader.Load(file.Path, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            _save = save;
            _liveSignature = "";
            ClubTitle = $"{save.ClubName} · {save.ManagerName}";
            RebuildAll();
            Status = save.Squad.Count == 0
                ? Loc.T("Status_NoSquad")
                : Loc.F("Status_Loaded", file.Name, save.ClubName, save.Squad.Count, save.SavedAt, sw.Elapsed.TotalSeconds);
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

    // ================================================================ building the view
    /// <summary>Rebuilds every text and list (after loading or switching the language).</summary>
    private void RebuildAll()
    {
        if (_save is null) return;
        var selectedId = SelectedPlayer?.Player.Id;
        Squad.Clear();
        foreach (var p in CurrentSquad.OrderBy(p => p.MainPosition).ThenByDescending(p => p.Level))
            Squad.Add(new PlayerRowViewModel(p, _evaluator, OnAvailabilityChanged) { IsAvailable = !_unavailable.Contains(p.Id) });
        Recalculate();
        SelectedPlayer = null;
        if (selectedId is { } id && CurrentSquad.FirstOrDefault(p => p.Id == id) is { } sel) SelectPlayer(sel);
        else HasSelectedPlayer = false;
    }

    /// <summary>Live values from the running game when available, otherwise the save game.</summary>
    private IReadOnlyList<Player> CurrentSquad =>
        _snapshot is { Squad.Count: > 0 } snap ? snap.Squad : _save?.Squad ?? [];

    private void OnAvailabilityChanged()
    {
        _unavailable.Clear();
        foreach (var r in Squad.Where(r => !r.IsAvailable)) _unavailable.Add(r.Player.Id);
        Recalculate();
    }

    private void Recalculate()
    {
        var available = Squad.Where(r => r.IsAvailable).Select(r => r.Player).ToList();
        var keepFormation = SelectedFormation?.Proposal.Formation.Name;
        var proposals = available.Count >= 11 ? _planner.PlanAll(available) : [];

        Formations.Clear();
        for (var i = 0; i < proposals.Count; i++)
            Formations.Add(new FormationOptionViewModel(proposals[i], i == 0));
        SelectedFormation = Formations.FirstOrDefault(f => f.Proposal.Formation.Name == keepFormation) ?? Formations.FirstOrDefault();
        if (SelectedFormation is null) ClearLineup();
    }

    private void ClearLineup()
    {
        PitchSlots.Clear();
        Bench.Clear();
        Notes.Clear();
        HasNotes = false;
    }

    private void ShowProposal(LineupProposal proposal)
    {
        ClearLineup();
        foreach (var a in proposal.StartingEleven) PitchSlots.Add(new PitchSlotViewModel(a, SelectPlayer));
        for (var i = 0; i < proposal.Bench.Count; i++) Bench.Add(new BenchItemViewModel(proposal.Bench[i], i + 1, SelectPlayer));
        foreach (var n in proposal.Notes) Notes.Add(n);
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

        var tactic = TacticAdvisor.Advise(proposal);
        Philosophy = tactic.Philosophy;
        PhilosophyReason = tactic.PhilosophyReason;
        Pressing = tactic.Pressing;
        Effort = tactic.Einsatz;
        WingPlay = tactic.Fluegelspiel;
        TacticBars.Clear();
        foreach (var d in tactic.Dimensions)
            TacticBars.Add(new BarViewModel(d.Name, Math.Clamp((d.Score + 1) * 50, 2, 100), d.Score.ToString("+0.00;-0.00;0.00"),
                d.Score > 0.1 ? Palette.Good : d.Score < -0.1 ? Palette.Bad : Palette.Ok, d.Description));
        TypeBars.Clear();
        foreach (var t in Enum.GetValues<PlayerType>())
        {
            var n = proposal.TypeCounts.GetValueOrDefault(t);
            TypeBars.Add(new BarViewModel($"{Palette.GlyphForType(t)} {t.Text()}", n * 100.0 / 11, n.ToString(),
                n == 0 ? Palette.Bad : Palette.ForType(t)));
        }
        TypeNotes.Clear();
        foreach (var n in tactic.TypeBalanceNotes) TypeNotes.Add(n);

        UpdateComparison(proposal);

        TeamTraining.Clear();
        foreach (var f in TrainingAdvisor.TeamFocus(proposal))
            TeamTraining.Add(new TrainingLineViewModel(f.Skill.Text(), f.Reason, Palette.Ok));
    }

    [ObservableProperty]
    public partial PlayerRowViewModel? SelectedRow { get; set; }

    partial void OnSelectedRowChanged(PlayerRowViewModel? value)
    {
        if (value is not null) SelectPlayer(value.Player);
    }

    private void SelectPlayer(Player p)
    {
        SelectedPlayer = new PlayerDetailViewModel(p, _evaluator, DateOnly.FromDateTime(DateTime.Today));
        HasSelectedPlayer = true;
        SelectedTab = 2;
    }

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
            _live = LiveGameReader.TryAttach();
            if (_live is null)
            {
                SetLiveStatus("Live_NotRunning");
                return;
            }
            SetLiveStatus("Live_Connecting");
        }

        _liveBusy = true;
        var reader = _live;
        var save = _save;
        try
        {
            var snap = await Task.Run(() => reader.Read(save));
            if (!LiveMode || reader != _live) return;
            if (snap.LineupOrder.Count == 0)
            {
                _snapshot = null;
                SetLiveStatus("Live_NoLineup");
                return;
            }
            _snapshot = snap;
            LiveStatus = Loc.F("Live_Connected", snap.ReadAt);
            LiveBrush = Palette.Good;
            var signature = string.Join(';', snap.LineupOrder) + "|" +
                            string.Join(';', snap.Squad.Select(p => $"{p.Id}:{p.Level}:{p.Form}:{p.Condition}:{p.Freshness}"));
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
