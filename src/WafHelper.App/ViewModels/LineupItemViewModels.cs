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
    /// <summary>Smiley only for unhappy players (they need minutes) – keeps the chips quiet otherwise.</summary>
    public string MoodGlyph => Palette.MoodGlyph(a.Player);
    public string MoodTip => Palette.MoodTip(a.Player);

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
    public string MoodGlyph => Palette.MoodGlyph(b.Player);
    public string MoodTip => Palette.MoodTip(b.Player);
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
    IBrush Accent,
    bool IsRecommendation)
{
    public bool HasReserves => Reserves.Count > 0;
}

/// <summary>Entry of the formation selector.</summary>
public sealed class FormationOptionViewModel(LineupProposal proposal, bool recommended)
{
    public LineupProposal Proposal { get; } = proposal;
    public string Display => $"{Proposal.Formation.Name}   {Loc.T("Ui_Average")} {Proposal.AverageValue:0.00}{(recommended ? "   " + Loc.T("Ui_Recommended") : "")}";
}

/// <summary>
/// One control of the game's tactics screen drawn like the game: a read-only slider at the recommended position and,
/// where known, the training level ("Trainingszustand") as a thin bar. The reasoning sits in the tooltip.
/// </summary>
public sealed class SettingSliderViewModel(SettingAdvice a)
{
    public string Name => a.Name;
    public string Value => a.Value;
    public string Reason => a.Reason;
    public bool HasSlider => a.Level >= 0;
    public double Level => Math.Max(0, a.Level);
    public double Maximum => a.Key switch
    {
        "Orientation" or "Pressing" or "CounterPressing" => 10,
        "Crosses" => 2,
        "CornersShort" or "CornersEdge" => 20,
        "Fouls" => 7,
        _ => 3,
    };
    /// <summary>Tick spacing: one per step, every 5 % for the corner sliders.</summary>
    public double TickFrequency => Maximum == 20 ? 5 : 1;
    public string LowLabel => a.Key switch { "Orientation" => Loc.T("SetEnd_Defensive"), "Crosses" => Loc.T("SetEnd_Low"), _ => "" };
    public string HighLabel => a.Key switch { "Orientation" => Loc.T("SetEnd_Offensive"), "Crosses" => Loc.T("SetEnd_High"), _ => "" };
    public bool HasEndLabels => LowLabel.Length > 0;
    public bool HasTrained => a.Trained is not null;
    public int Trained => a.Trained ?? 0;
    public string TrainedText => a.Trained is { } t ? $"{t}/100" : "";
    /// <summary>Green from the level the advisor counts as trained, amber below, red when barely trained.</summary>
    public IBrush TrainedBrush => a.Trained switch
    {
        >= TacticAdvisor.MinTrained => Palette.Good,
        >= 30 => Palette.Ok,
        _ => Palette.Bad,
    };
}

/// <summary>One of the five attacking lanes, drawn like the game's "Flügelspiel" panel.</summary>
public sealed class LaneViewModel(LaneAdvice l)
{
    public string Name => l.Name;
    public string Advantage => l.Advantage.ToString("+0.0;-0.0;±0", Loc.Culture);
    public IBrush AdvantageBrush => l.Advantage >= 0.3 ? Palette.Good : l.Advantage <= -0.3 ? Palette.Bad : Brushes.White;
    public string Percent => $"{l.Percent} %";
    /// <summary>Share of attacks on the vertical bar; 40 % fills it (the game's lanes rarely go beyond).</summary>
    public double Fill => Math.Min(100, l.Percent * 2.5);
}

/// <summary>A labelled bar (tactic dimensions, character traits, type balance).</summary>
public sealed record BarViewModel(string Label, double Percent, string ValueText, IBrush Brush, string Tooltip = "");

/// <summary>A training goal line.</summary>
/// <param name="Select">Optional click action (e.g. show the player's training goals).</param>
public sealed record TrainingLineViewModel(string Title, string Detail, IBrush Brush, IRelayCommand? Select = null);
