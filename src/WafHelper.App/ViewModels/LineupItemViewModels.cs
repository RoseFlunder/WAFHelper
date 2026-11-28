using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>Anything that can be placed on the pitch panel (relative coordinates 0..1).</summary>
public interface IPitchItem
{
    double X { get; }
    double Y { get; }
}

/// <summary>How a starter differs from the other pitch: +1 = comes in (recommendation), −1 = goes out (current).</summary>
public enum SlotDiff { None, In, Out }

/// <summary>A player chip on the pitch.</summary>
public sealed partial class PitchSlotViewModel(SlotAssignment a, Action<Player> select, SlotDiff diff = SlotDiff.None) : ViewModelBase, IPitchItem
{
    public IBrush DiffBrush => diff switch
    {
        SlotDiff.In => Palette.Good,
        SlotDiff.Out => Palette.Bad,
        _ => Brushes.Transparent,
    };

    public string DiffMark => diff switch
    {
        SlotDiff.In => "+",
        SlotDiff.Out => "−",
        _ => "",
    };

    public double X => a.Slot.X;
    public double Y => a.Slot.Y;
    public Player Player => a.Player;
    public string Position => a.Slot.Position.Text();
    public string Name => a.Player.LastName;
    /// <summary>Strength as the game shows it (no form, fitness, satisfaction); the match-day value is in the tooltip.</summary>
    public string Value => a.Rating.Strength.ToString("0.0");
    /// <summary>Match-day value (with form, fitness, satisfaction) – what the recommendation is based on.</summary>
    public string MatchDayValue => Loc.F("Ui_MatchDayShort", a.Rating.Value);
    public int Fitness => a.Player.Fitness;
    public IBrush FitnessBrush => Palette.ForFitness(a.Player.Fitness);
    public int Form => a.Player.Form;
    public string TypeGlyph => Palette.GlyphForType(a.Type);
    public IBrush TypeBrush => Palette.ForType(a.Type);

    /// <summary>White = main position, blue = secondary, red = foreign (like the game).</summary>
    public IBrush PositionBrush => a.Rating.Fit switch
    {
        PositionFit.Haupt => Brushes.White,
        PositionFit.Neben => Palette.Brush("#7FB2FF"),
        _ => Palette.Bad,
    };

    public string Tooltip => Loc.F("Ui_ChipTip", a.Player.Name, a.Slot.Position.Text(), a.Rating.FitText, a.Rating.Value,
        a.Rating.Explain(), a.Player.Form, a.Player.Condition, a.Player.Freshness, a.Type.Text())
        + diff switch
        {
            SlotDiff.In => "\n" + Loc.T("Diff_In"),
            SlotDiff.Out => "\n" + Loc.T("Diff_Out"),
            _ => "",
        };

    [RelayCommand]
    private void Select() => select(a.Player);
}

/// <summary>A bench player (<paramref name="number"/> 1–9), or a reserve outside the matchday squad (0, no slot label).</summary>
public sealed partial class BenchItemViewModel(BenchPick b, int number, Action<Player> select, bool unavailable = false) : ViewModelBase
{
    public string Slot => number > 0 ? $"B{number}" : "";
    /// <summary>Reserves that are injured, suspended or unticked in the squad list are dimmed.</summary>
    public double Opacity => unavailable ? 0.45 : 1;
    public Player Player => b.Player;
    public string Position => b.CoversPosition.Text();
    public string Name => b.Player.LastName;
    public string Reason => b.Reason;
    public string Value => b.Rating.Strength.ToString("0.0");
    public IBrush FitnessBrush => Palette.ForFitness(b.Player.Fitness);
    public string TypeGlyph => Palette.GlyphForType(b.Type);
    public IBrush TypeBrush => Palette.ForType(b.Type);
    public string Tooltip => Loc.F("Ui_BenchTip", b.Player.Name, b.Reason, b.Player.Fitness, b.Player.Form, b.Rating.Strength, b.Rating.Value);

    [RelayCommand]
    private void Select() => select(b.Player);
}

/// <summary>One pitch with its bench (recommendation or the current lineup in the game).</summary>
public sealed record PitchViewModel(
    string Title,
    string Subtitle,
    IReadOnlyList<PitchSlotViewModel> Slots,
    IReadOnlyList<BenchItemViewModel> Bench,
    IReadOnlyList<BenchItemViewModel> Reserves,
    IBrush Accent)
{
    public bool HasReserves => Reserves.Count > 0;
}

/// <summary>Entry of the formation selector.</summary>
public sealed class FormationOptionViewModel(LineupProposal proposal, bool recommended)
{
    public LineupProposal Proposal { get; } = proposal;
    public string Display => $"{Proposal.Formation.Name}   {Loc.T("Ui_Average")} {Proposal.AverageValue:0.00}{(recommended ? "   " + Loc.T("Ui_Recommended") : "")}";
}

/// <summary>A labelled bar (tactic dimensions, character traits, type balance).</summary>
public sealed record BarViewModel(string Label, double Percent, string ValueText, IBrush Brush, string Tooltip = "");

/// <summary>A training goal line.</summary>
/// <param name="Select">Optional click action (e.g. show the player's training goals).</param>
public sealed record TrainingLineViewModel(string Title, string Detail, IBrush Brush, IRelayCommand? Select = null);
