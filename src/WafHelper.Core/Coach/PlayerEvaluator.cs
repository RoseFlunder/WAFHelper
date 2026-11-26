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
    double SatisfactionEffect = 0,
    bool FromGame = false,
    double SpotPenalty = 0)
{
    public string FitText => Loc.T($"Fit_{Fit}");

    /// <summary>
    /// Strength on the position as the game's lineup screen and squad list show it: level, skills, position and spot –
    /// without form, fitness and satisfaction (those are only in the match-day <see cref="Value"/>).
    /// </summary>
    public double Strength => Value - FormEffect + FitnessPenalty - SatisfactionEffect;

    /// <summary>
    /// The same rating for a player standing off the ideal spot of his position, losing <paramref name="loss"/>
    /// (live mode: the game's value at the current spot vs. its table value for the position).
    /// </summary>
    public PositionRating AtSpot(double loss) => this with { SpotPenalty = loss, Value = Value - loss };

    public string Explain() => Loc.F("Explain_Rating",
        SkillBonus.ToString("+0.0;-0.0;±0", Loc.Culture), FormEffect.ToString("+0.0;-0.0;±0", Loc.Culture),
        (-FitnessPenalty).ToString("+0.0;-0.0;±0", Loc.Culture), (-PositionPenalty).ToString("+0.0;-0.0;±0", Loc.Culture),
        SatisfactionEffect.ToString("+0.0;-0.0;±0", Loc.Culture)) +
        (SpotPenalty > 0.005 ? Loc.F("Explain_Spot", (-SpotPenalty).ToString("+0.0;-0.0;±0", Loc.Culture)) : "") +
        (FromGame ? Loc.T("Explain_FromGame") : "");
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
    // Out of position the game deducts 10 % of the level per step (PositionSteps): secondary position = 1 step,
    // e.g. ST→OM 2, ST→ZM 3, IV→LA 8. Read from the game's per-position strength table (live memory, 26.11.2026);
    // the lineup screen additionally lowers the value when a player stands off the position's ideal spot.
    public double StepFactor { get; init; } = 0.1;
    /// <summary>Strength of a field player in goal or a goalkeeper in the field (game: 0.15–0.27).</summary>
    public double CrossGoalkeeperStrength { get; init; } = 0.25;

    /// <summary>
    /// The game's own per-position strength (live mode, by player ID). Where a player has a table, the strength on
    /// a position comes from the game instead of the model; form, fitness and satisfaction are added as before.
    /// </summary>
    public IReadOnlyDictionary<uint, PositionStrengthTable>? GameTables { get; set; }

    private PositionStrengthTable? GameTable(Player p) =>
        GameTables is { } t && t.TryGetValue(p.Id, out var table) ? table : null;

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
        var table = GameTable(p);
        // with the game's table the position penalty is whatever separates our skill estimate from the game's value
        var posPenalty = table is null ? PositionPenalty(p, pos, skill) : p.Level + skill - table[pos];
        var satisfaction = p.Satisfaction.StrengthEffect();
        var value = p.Level + skill + form - fitness - posPenalty + satisfaction;
        return new PositionRating(pos, fit, skill, form, fitness, posPenalty, value, satisfaction, table is not null);
    }

    /// <summary>Strength lost by playing on <paramref name="pos"/> instead of the main position.</summary>
    public double PositionPenalty(Player p, Position pos, double skillBonus)
    {
        if (pos == p.MainPosition) return 0;
        if (pos == Position.TW || p.MainPosition == Position.TW)
        {
            // goalkeepers in the field: one step more on the side of their strong foot (right-footed: RAV/RM/RA)
            var strongSide = p.MainPosition == Position.TW && PositionSteps.IsStrongFlank(p.Foot, pos);
            var strength = CrossGoalkeeperStrength + (strongSide ? StepFactor * p.Level : 0);
            return Math.Max(0, p.Level + skillBonus - strength);
        }
        return PositionSteps.Steps(p, pos) * StepFactor * p.Level;
    }

    /// <summary>Estimated in-game "Stärke" on the main position (level + skills).</summary>
    public double EstimatedStrength(Player p) =>
        GameTable(p) is { } t ? t[p.MainPosition] : p.Level + SkillBonus(p, p.MainPosition);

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
