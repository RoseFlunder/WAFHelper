using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>A player of the opponent's expected lineup.</summary>
public sealed partial class OpponentPlayerViewModel(OpponentPlayer entry, Action<Player> select)
{
    private Player Player => entry.Player;
    public string PositionText => entry.Position.Text();
    public string Name => Player.Name;
    public string Detail => $"{Player.MainPosition.Text()} · {Loc.T("Ui_ColLevel")} {Player.Level} · {Loc.T("Ui_ColForm")} {Player.Form} · {Loc.T("Ui_ColFit")} {Player.Fitness}";
    public string ValueText => entry.Rating.Strength.ToString("0.0", Loc.Culture); // as the game's lineup screen shows it
    public IBrush ValueBrush => entry.Rating.Value >= 6.5 ? Palette.Bad : entry.Rating.Value >= 5.5 ? Palette.Ok : Palette.Good;
    public IBrush TypeBrush => Palette.ForType(PlayerTypeEstimator.Estimate(Player));
    public string TypeGlyph => Palette.GlyphForType(PlayerTypeEstimator.Estimate(Player));

    [RelayCommand]
    private void Select() => select(Player);
}

/// <summary>Everything the "Gegner" tab shows about the next opponent (see <see cref="OpponentAnalysis"/>).</summary>
public sealed class OpponentViewModel
{
    public bool HasOpponent { get; }
    public string Title { get; } = "";
    public string Subtitle { get; } = "";
    public string LineupHeader { get; } = "";
    public string PhilosophyText { get; } = "";
    public bool HasTactics { get; }
    public IReadOnlyList<OpponentPlayerViewModel> Lineup { get; } = [];
    public IReadOnlyList<BarViewModel> Comparison { get; } = [];
    public IReadOnlyList<BarViewModel> Tactics { get; } = [];
    public IReadOnlyList<string> Notes { get; } = [];

    public static OpponentViewModel Empty { get; } = new();

    private OpponentViewModel() { }

    public OpponentViewModel(OpponentAnalysis analysis, Action<Player> select)
    {
        HasOpponent = true;
        Title = analysis.OpponentName;
        Subtitle = Loc.F("Opp_Sub", analysis.Match.Date, Loc.T(analysis.IsHome ? "Opp_Home" : "Opp_Away"), analysis.Match.Matchday);
        if (analysis.Lineup.Count == 0) return;

        Lineup = analysis.Lineup.Select(p => new OpponentPlayerViewModel(p, select)).ToList();
        LineupHeader = Loc.F("Opp_Lineup", analysis.Formation, analysis.OpponentAverage);
        Comparison = analysis.Duels.Select(d => Duel(Loc.T(d.Key), d.Own, d.Opponent)).ToList();
        Notes = TacticAdvisor.MatchNotes(analysis);

        if (analysis.OpponentTactics is { } t)
        {
            HasTactics = true;
            PhilosophyText = Loc.F("Opp_Philosophy", GameTerms.Philosophy(t.Philosophy), t.PhilosophyLevel);
            Tactics =
            [
                Bar("Tac_Pressing", t.Pressing), Bar("Tac_CounterPressing", t.CounterPressing), Bar("Tac_Counter", t.Counter),
                Bar("Tac_Crosses", t.Crosses), Bar("Tac_LowCrosses", t.LowCrosses),
                Bar("Tac_Centre", t.AttacksCentre), Bar("Tac_Wide", t.AttacksWide),
                Bar("Tac_Offside", t.OffsideTrap), Bar("Tac_LongShots", t.LongShots), Bar("Tac_Dribbling", t.Dribbling),
                Bar("Tac_FreeKicks", t.FreeKicks),
            ];
        }
    }

    /// <summary>Bar filled by the own share of both values; green when the own side is ahead.</summary>
    private static BarViewModel Duel(string label, double own, double opp)
    {
        var diff = own - opp;
        var share = own + opp > 0 ? own / (own + opp) * 100 : 50;
        // stretch around 50 % so small differences are visible
        var percent = Math.Clamp(50 + (share - 50) * 5, 3, 100);
        return new BarViewModel(label, percent,
            $"{own.ToString("0.0", Loc.Culture)} : {opp.ToString("0.0", Loc.Culture)}",
            diff >= 0.2 ? Palette.Good : diff <= -0.2 ? Palette.Bad : Palette.Ok,
            Loc.F("Opp_DuelTip", own, opp));
    }

    private static BarViewModel Bar(string key, int value) =>
        new(Loc.T(key), Math.Max(2, value), value.ToString(), value >= 75 ? Palette.Bad : value >= 50 ? Palette.Ok : Palette.Good);
}
