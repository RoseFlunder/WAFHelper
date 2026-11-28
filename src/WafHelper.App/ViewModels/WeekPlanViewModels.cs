using Avalonia.Media;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;

namespace WafHelper.App.ViewModels;

/// <summary>One load dot of a unit (game: five dots, green / yellow / orange / red).</summary>
public sealed record WeekDotViewModel(IBrush Brush);

/// <summary>One intensity bar (game: three rising bars under a unit).</summary>
public sealed record WeekBarViewModel(IBrush Brush, double Height);

/// <summary>One of the two training slots of a day, styled like the game's unit card.</summary>
public sealed class WeekSlotViewModel
{
    public bool IsEmpty { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Opponent for the video analysis (game: club name under "Videoanalyse").</summary>
    public string Subtitle { get; init; } = "";
    public bool HasSubtitle => Subtitle.Length > 0;
    public string Reason { get; init; } = "";
    public string Group { get; init; } = "";
    public IReadOnlyList<WeekDotViewModel> Dots { get; init; } = [];
    public IReadOnlyList<WeekBarViewModel> Bars { get; init; } = [];
    public bool HasBars => Bars.Count > 0;

    public static readonly WeekSlotViewModel Empty = new() { IsEmpty = true };

    private static readonly IBrush DotOff = Palette.Brush("#1B1F24");
    private static readonly IBrush BarOff = Palette.Brush("#14181D");
    private static readonly IBrush BarOn = Palette.Brush("#F08A1C");

    /// <summary>The game's three rising intensity bars, <paramref name="intensity"/> of them lit.</summary>
    public static IReadOnlyList<WeekBarViewModel> IntensityBars(int intensity) =>
        Enumerable.Range(0, 3).Select(i => new WeekBarViewModel(i < intensity ? BarOn : BarOff, 6 + i * 5)).ToList();

    public static WeekSlotViewModel For(PlannedUnit unit, int intensity, string opponent)
    {
        var load = WeeklyPlanAdvisor.Load(unit.Unit);
        var (count, on) = load switch
        {
            < 0 => (1, Palette.Brush("#30A46C")),
            0 => (0, DotOff),
            3 => (3, Palette.Brush("#F2D21B")),
            4 => (4, Palette.Brush("#F08A1C")),
            _ => (5, Palette.Brush("#E5484D")),
        };
        var isVideo = unit.Unit == TrainingUnit.VideoNaechsterGegner;
        var noLoad = isVideo || unit.Unit == TrainingUnit.Anreise; // no dots, no intensity
        return new WeekSlotViewModel
        {
            Name = GameTerms.TrainingUnit(unit.Unit),
            Subtitle = isVideo ? opponent : "",
            Reason = unit.Reason,
            Group = unit.Unit == TrainingUnit.Anreise ? "" : GameTerms.TrainingParticipants(unit.Who),
            Dots = noLoad ? [] : Enumerable.Range(0, 5).Select(i => new WeekDotViewModel(i < count ? on : DotOff)).ToList(),
            Bars = noLoad ? [] : IntensityBars(intensity),
        };
    }
}

/// <summary>One day column of the week, styled like the game's training screen.</summary>
public sealed class WeekDayViewModel
{
    public string Header { get; init; } = "";
    public IBrush HeaderBrush { get; init; } = Brushes.Transparent;
    public string DateText { get; init; } = "";
    public string Reason { get; init; } = "";
    public bool IsMatch { get; init; }
    public bool IsTraining => !IsMatch && !IsPast;
    public bool IsPast { get; init; }
    public double Opacity => IsPast ? 0.35 : 1;
    public string MatchTitle { get; init; } = "";
    public string Opponent { get; init; } = "";
    public string Venue { get; init; } = "";
    public IReadOnlyList<WeekSlotViewModel> Slots { get; init; } = [];

    public static IBrush KindBrush(DayKind k) => k switch
    {
        DayKind.Load => Palette.Brush("#1C6FB0"),
        DayKind.Tapering => Palette.Brush("#D46A0C"),
        DayKind.Match => Palette.Brush("#7A1010"),
        DayKind.Regeneration => Palette.Brush("#1D7A1D"),
        _ => Palette.Brush("#4A525C"),
    };
}

/// <summary>A player row of a training group (columns like the game's group list).</summary>
public sealed record WeekGroupRowViewModel(string Position, string Secondary, string Name, string Strength, int Form, string Age,
    int Condition, int Freshness);

/// <summary>A training group like the game's "Trainingsgruppe n": week type, description and players.</summary>
public sealed record WeekGroupViewModel(string Title, string WeekType, string Description, int Intensity, IReadOnlyList<WeekGroupRowViewModel> Rows)
{
    public IReadOnlyList<WeekBarViewModel> Bars { get; } = WeekSlotViewModel.IntensityBars(Intensity);
    public string IntensityTip => Loc.F("Ui_GroupIntensity", Intensity);
}
