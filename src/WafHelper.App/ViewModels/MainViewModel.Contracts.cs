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

/// <summary>Contracts tab: squad salaries against the league market.</summary>
public partial class MainViewModel
{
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
}
