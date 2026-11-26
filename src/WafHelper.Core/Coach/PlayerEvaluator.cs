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
    double Value,
    double SatisfactionEffect = 0)
{
    public string FitText => Loc.T($"Fit_{Fit}");

    public string Explain() => Loc.F("Explain_Rating",
        SkillBonus.ToString("+0.0;-0.0;±0", Loc.Culture), FormEffect.ToString("+0.0;-0.0;±0", Loc.Culture),
        (-FitnessPenalty).ToString("+0.0;-0.0;±0", Loc.Culture), (-PositionPenalty).ToString("+0.0;-0.0;±0", Loc.Culture),
        SatisfactionEffect.ToString("+0.0;-0.0;±0", Loc.Culture));
}

/// <summary>
/// Estimates how strong a player is on a given position right now.
/// Base is the level (Stufe); skills that count on the position (guide table) adjust it, form and fitness
/// modify the match-day value, playing out of position costs heavily.
/// The weights are heuristics, tuned so the result stays close to the in-game "Stärke".
/// </summary>
public sealed class PlayerEvaluator
{
    // Fitted to the in-game "Stä." of 25 players (19 first team Stufe 4–7, 6 second team Stufe 3–6):
    //   Stärke ≈ Stufe + 0.066 − 0.071 × Stufe + 0.134 × Σ(weight × skill)      (mean error 0.03, max 0.21)
    // i.e. the higher the level, the more skills are needed to exceed it — as the guide states.
    // The displayed "Stä." does NOT contain the satisfaction effect (guide); it is added to the match-day value.
    public double SkillScale { get; init; } = 0.134;
    public double StrengthOffset { get; init; } = 0.066;
    public double LevelFactor { get; init; } = -0.071;
    public double FormScale { get; init; } = 0.15;
    public int NormalForm { get; init; } = 8;
    public int FitnessOk { get; init; } = 80;
    public double FitnessScale { get; init; } = 0.06;
    // Position penalties fitted to the game's lineup screen (26.11.2026): secondary positions Punz LA→ST 7.4,
    // Makowski ZM→LM 6.2; unfamiliar position Loch RA→RAV 6.0.
    public double SecondaryPenalty { get; init; } = 0.7;
    public double ForeignPenalty { get; init; } = 1.6;
    public double ForeignGoalkeeperPenalty { get; init; } = 8.0;

    public double SkillBonus(Player p, Position pos)
    {
        var sum = 0.0;
        foreach (var (skill, value) in p.Skills)
            sum += GuideData.Weight(pos, skill) * value;
        return StrengthOffset + LevelFactor * p.Level + Math.Clamp(sum * SkillScale, -2.0, 2.0);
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
        var satisfaction = p.Satisfaction.StrengthEffect();
        var value = p.Level + skill + form - fitness - posPenalty + satisfaction;
        return new PositionRating(pos, fit, skill, form, fitness, posPenalty, value, satisfaction);
    }

    /// <summary>Estimated in-game "Stärke" on the main position (level + skills).</summary>
    public double EstimatedStrength(Player p) => p.Level + SkillBonus(p, p.MainPosition);

    /// <summary>Estimated in-game "Stärke" on <paramref name="pos"/> as the lineup screen shows it (level, skills, position).</summary>
    public double StrengthOn(Player p, Position pos)
    {
        var r = Rate(p, pos);
        return p.Level + r.SkillBonus - r.PositionPenalty;
    }

    public static string FitnessTrafficLight(int fitness) => fitness switch
    {
        >= 80 => "grün",
        >= 65 => "gelb",
        _ => "rot",
    };
}
