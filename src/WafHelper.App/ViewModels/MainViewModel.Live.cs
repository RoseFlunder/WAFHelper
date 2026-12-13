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

/// <summary>Live mode: reading the running game every few seconds and rebuilding when something changed.</summary>
public partial class MainViewModel
{
    // live game reading
    private readonly DispatcherTimer _liveTimer;
    private LiveGameReader? _live;
    private LiveMatchReader? _matchReader;
    private LiveSnapshot? _snapshot;
    private string _liveSignature = "";
    private bool _liveBusy;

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
            var matchReader = _matchReader ??= reader.CreateMatchReader();
            var (snap, match) = await Task.Run(() =>
            {
                var s = reader.Read(save);
                if (s.FullScan) ReleaseMemory(); // a full heap scan leaves ~150 MB of buffers and candidate lists behind
                var own = save.Squad.Select(p => p.Id).Concat(s.Squad.Select(p => p.Id)).ToHashSet();
                LiveMatchState? m = null;
                try { m = matchReader.Read(own); }
                catch (Exception ex) { Debug.WriteLine($"live match: {ex.Message}"); }
                return (s, m);
            });
            if (!LiveMode || reader != _live) return;
            ApplyLiveMatch(match);
            if (snap.LineupOrder.Count == 0)
            {
                _snapshot = null;
                SetLiveStatus("Live_NoLineup");
                return;
            }
            _snapshot = snap;
            LogFitness(snap, save);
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


    // ---------------------------------------------------------------- freshness research log
    private readonly FitnessLog _fitnessLog = new(FitnessLog.DefaultPath);
    private bool _fitnessLogOpened;

    /// <summary>"Frische-Log: 312 Einträge seit 24.04.2028" – or how it starts while still empty.</summary>
    [ObservableProperty] public partial string FitnessLogText { get; set; } = "";

    private void UpdateFitnessLogText()
    {
        if (!_fitnessLogOpened)
        {
            try { _fitnessLog.Open(); } catch (IOException) { }
            _fitnessLogOpened = true;
        }
        FitnessLogText = _fitnessLog.Rows == 0
            ? Loc.T("Ui_FitnessLogEmpty")
            : Loc.F("Ui_FitnessLog", _fitnessLog.Rows, _fitnessLog.FirstDate);
    }

    /// <summary>Appends the squad's fatigue to the log when it changed (one row per player and change).</summary>
    private void LogFitness(LiveSnapshot snap, SaveGame save)
    {
        if (snap.GameDate is not { } date || save.OwnTeam == 0) return;
        try
        {
            _fitnessLog.Record(date, save.OwnTeam, snap.Squad, snap.LineupOrder, save.Fixtures);
            _fitnessLogOpened = true;
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"fitness log: {ex.Message}");
        }
        UpdateFitnessLogText();
    }

    [RelayCommand]
    private void OpenFitnessLog()
    {
        var path = _fitnessLog.FilePath;
        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        var args = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{folder}\"";
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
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
        _matchReader = null;
        ApplyLiveMatch(null);
        var hadSnapshot = _snapshot is not null;
        _snapshot = null;
        _liveSignature = "";
        LiveStatus = status;
        LiveBrush = Palette.Neutral;
        HasCompare = false;
        if (hadSnapshot) RebuildAll();
    }
}
