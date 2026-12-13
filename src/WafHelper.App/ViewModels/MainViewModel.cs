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
        UpdateFitnessLogText();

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
            OnPropertyChanged(nameof(RotationOptions));
            OnPropertyChanged(nameof(SelectedRotation));
            UpdateFitnessLogText();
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


    // ---------------------------------------------------------------- player detail
    [ObservableProperty]
    public partial PlayerDetailViewModel? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial bool HasSelectedPlayer { get; set; }

    /// <summary>Tab in the right column of the matchday page (Taktik, Spieler, Gegner).</summary>
    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    /// <summary>Full-screen page: 0 Spieltag, 1 Training, 2 Kader &amp; Verträge.</summary>
    [ObservableProperty]
    public partial int SelectedPage { get; set; }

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
            // injured and suspended players are never available; others keep the user's manual choice
            row.IsAvailable = row.CanToggle && !_unavailable.Contains(p.Id);
            Squad.Add(row);
        }
        _suppressAvailability = false;
        UpdateSalaries();
        Recalculate();
        UpdatePlanner();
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
        // remember only manual choices; injuries and suspensions are re-applied from the game data
        _unavailable.Clear();
        foreach (var r in Squad.Where(r => !r.IsAvailable && r.CanToggle)) _unavailable.Add(r.Player.Id);
        Recalculate();
    }


    /// <summary>Index of the "Spieler" tab in the matchday page's right column (Taktik, Spieler, Gegner).</summary>
    private const int PlayerTabIndex = 1;


    [ObservableProperty]
    public partial PlayerRowViewModel? SelectedRow { get; set; }

    partial void OnSelectedRowChanged(PlayerRowViewModel? value)
    {
        if (value is not null) SelectPlayer(value.Player);
    }

    private void SelectPlayer(Player p) => SelectPlayer(p, switchTab: true);

    /// <param name="switchTab">Show the profile tab on the matchday page (not when picking on the training page).</param>
    private void SelectPlayer(Player p, bool switchTab)
    {
        // the game's date, not the computer's: ages (and the veteran pay rule) depend on it
        SelectedPlayer = new PlayerDetailViewModel(p, _evaluator, GameDate ?? DateOnly.FromDateTime(DateTime.Today),
            CurrentTrainingGoals.GetValueOrDefault(p.Id), _save?.Contracts.GetValueOrDefault(p.Id), _salaryMarket, _trainingPhilosophy);
        HasSelectedPlayer = true;
        if (switchTab) SelectedTab = PlayerTabIndex;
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
