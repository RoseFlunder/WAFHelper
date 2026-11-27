using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.App.ViewModels;

/// <summary>One row in the squad list.</summary>
public partial class PlayerRowViewModel : ViewModelBase
{
    private readonly Action _availabilityChanged;

    public PlayerRowViewModel(Player player, PlayerEvaluator evaluator, Action availabilityChanged, DateOnly? gameDate = null)
    {
        Player = player;
        InjuryDays = gameDate is { } today ? player.InjuryDaysLeft(today) : 0;
        _availabilityChanged = availabilityChanged;
        Type = PlayerTypeEstimator.Estimate(player);
        Strength = evaluator.EstimatedStrength(player);
        (Stars, StarBrush) = Palette.Stars(player.Level);
    }

    public Player Player { get; }
    public PlayerType Type { get; }
    public double Strength { get; }

    public string Name => Player.ShortName;
    public string Position => Player.MainPosition.Text();
    public string SecondaryPositions => Player.SecondaryPositions.Positions();
    public int Level => Player.Level;
    public string Stars { get; }
    public IBrush StarBrush { get; }
    public string StrengthText => Strength.ToString("0.0");
    public int Form => Player.Form;
    public IBrush FormBrush => Palette.ForForm(Player.Form);
    public int Fitness => Player.Fitness;
    public IBrush FitnessBrush => Palette.ForFitness(Player.Fitness);
    public string TypeGlyph => Palette.GlyphForType(Type);
    public IBrush TypeBrush => Palette.ForType(Type);
    public string TypeName => Type.Text();
    public string SatisfactionGlyph => Palette.GlyphForSatisfaction(Player.Satisfaction);
    public string SatisfactionTip => Loc.F("Sat_Tip", Player.Satisfaction.Text(), Player.Satisfaction.StrengthEffect());
    public string Tooltip => Loc.F("Ui_RowTip", Player.Name, Player.Level, Player.Form, Player.Condition, Player.Freshness, Type.Text())
        + "\n" + SatisfactionTip
        + (IsInjured ? "\n" + Loc.F("Inj_Tip", Player.InjuredUntil, InjuryDays) : "")
        + (IsSuspended ? "\n" + Loc.F("Ban_Tip", Player.SuspendedGames) : "");

    /// <summary>Days until the player is available again (0 = fit), as the game counts them.</summary>
    public int InjuryDays { get; }
    public bool IsInjured => InjuryDays > 0;
    public bool IsSuspended => Player.IsSuspended;
    /// <summary>Injured or suspended players cannot be ticked as available.</summary>
    public bool CanToggle => !IsInjured && !IsSuspended;
    public bool HasBadge => IsInjured || IsSuspended;
    public string InjuryBadge => IsInjured ? Loc.F("Inj_Badge", InjuryDays)
        : IsSuspended ? Loc.F("Ban_Badge", Player.SuspendedGames) : "";

    [ObservableProperty]
    public partial bool IsAvailable { get; set; } = true;

    [ObservableProperty]
    public partial string Role { get; set; } = "";

    [ObservableProperty]
    public partial IBrush RoleBrush { get; set; } = Brushes.Transparent;

    partial void OnIsAvailableChanged(bool value) => _availabilityChanged();
}
