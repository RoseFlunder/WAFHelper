using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public enum PositionFit { Haupt, Neben, Fremd }

public sealed record PositionRating(
    Position Position,
    PositionFit Fit,
    double SkillBonus,
    double FormEffect,
    double FitnessPenalty,
    double PositionPenalty,
    double Value)
{
    public string FitText => Loc.T($"Fit_{Fit}");

    public string Explain() => Loc.F("Explain_Rating",
        SkillBonus.ToString("+0.0;-0.0;±0", Loc.Culture), FormEffect.ToString("+0.0;-0.0;±0", Loc.Culture),
        (-FitnessPenalty).ToString("+0.0;-0.0;±0", Loc.Culture), (-PositionPenalty).ToString("+0.0;-0.0;±0", Loc.Culture));
}

/// <summary>
/// Estimates how strong a player is on a given position right now.
/// Base is the level (Stufe); skills that count on the position (guide table) adjust it, form and fitness
/// modify the match-day value, playing out of position costs heavily.
/// The weights are heuristics, tuned so the result stays close to the in-game "Stärke".
/// </summary>
public sealed class PlayerEvaluator
{
    // Fitted to the in-game "Stä." of 19 players: Stärke ≈ Stufe − 0.42 + 0.163 × Σ(weight × skill)
    // (mean error 0.06, max 0.2; the offset already contains the usual satisfaction bonus).
    public double SkillScale { get; init; } = 0.163;
    public double StrengthOffset { get; init; } = -0.42;
    public double FormScale { get; init; } = 0.15;
    public int NormalForm { get; init; } = 8;
    public int FitnessOk { get; init; } = 80;
    public double FitnessScale { get; init; } = 0.06;
    public double SecondaryPenalty { get; init; } = 0.4;
    public double ForeignPenalty { get; init; } = 2.0;
    public double ForeignGoalkeeperPenalty { get; init; } = 8.0;

    public double SkillBonus(Player p, Position pos)
    {
        var sum = 0.0;
        foreach (var (skill, value) in p.Skills)
            sum += GuideData.Weight(pos, skill) * value;
        return StrengthOffset + Math.Clamp(sum * SkillScale, -2.0, 2.0);
    }

    public PositionRating Rate(Player p, Position pos)
    {
        var fit = p.MainPosition == pos ? PositionFit.Haupt
            : p.SecondaryPositions.Contains(pos) ? PositionFit.Neben
            : PositionFit.Fremd;

        var skill = SkillBonus(p, pos);
        var form = (p.Form - NormalForm) * FormScale;
        var fitness = Math.Max(0, FitnessOk - p.Fitness) * FitnessScale;
        var posPenalty = fit switch
        {
            PositionFit.Haupt => 0,
            PositionFit.Neben => SecondaryPenalty,
            _ when pos == Position.TW || p.MainPosition == Position.TW => ForeignGoalkeeperPenalty,
            _ => ForeignPenalty,
        };
        var value = p.Level + skill + form - fitness - posPenalty;
        return new PositionRating(pos, fit, skill, form, fitness, posPenalty, value);
    }

    /// <summary>Estimated in-game "Stärke" on the main position (level + skills).</summary>
    public double EstimatedStrength(Player p) => p.Level + SkillBonus(p, p.MainPosition);

    public static string FitnessTrafficLight(int fitness) => fitness switch
    {
        >= 80 => "grün",
        >= 65 => "gelb",
        _ => "rot",
    };
}
