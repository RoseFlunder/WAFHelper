namespace WafHelper.Core.Model;

/// <summary>A player as decoded from a save game or the running game.</summary>
public sealed class Player
{
    public required uint Id { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string Name => $"{FirstName} {LastName}";
    public string ShortName => $"{LastName}, {FirstName}";

    public DateOnly? BirthDate { get; init; }
    public int HeightCm { get; init; }
    /// <summary>Country ID (<c>ID_LAND_n</c>: 43 Deutschland, 139 Österreich, 162 Schweiz).</summary>
    public int Nationality { get; init; }

    /// <summary>Languages the player speaks fully (<c>ID_SPRACHEN_n</c>, up to five; Ilić: Deutsch, Bosn./Serb./Kroat.).</summary>
    public IReadOnlyList<int> Languages { get; init; } = [];

    /// <summary>Language the player is learning (0 = none) and its progress in %.</summary>
    public int LearningLanguage { get; init; }
    public int LearningProgress { get; init; }

    /// <summary>
    /// The player's development matrix ("Trainingsziel ändern"): skill nodes with their state – learned strengths,
    /// options he can choose now (an edge to a learned node) and locked nodes further out. Weaknesses are not part of it;
    /// they can always be trained.
    /// </summary>
    public IReadOnlyList<SkillOption> SkillOptions { get; init; } = [];

    /// <summary>Skills the player can choose as a new strength right now.</summary>
    public IEnumerable<Skill> ChoosableSkills => SkillOptions
        .Where(o => o.State is SkillOptionState.Choosable or SkillOptionState.ChoosableTwice).Select(o => o.Skill);

    /// <summary>True when the matrix is known (record bytes 184–236 filled).</summary>
    public bool HasSkillMatrix => SkillOptions.Count > 0;
    public int Talent { get; init; }
    public int Foot { get; init; }

    public Position MainPosition { get; init; }
    public IReadOnlyList<Position> SecondaryPositions { get; init; } = [];

    /// <summary>Stufe 1..20.</summary>
    public int Level { get; init; }
    public int MaxLevel { get; init; }
    /// <summary>Form 0..10.</summary>
    public int Form { get; init; }
    /// <summary>Kondition 0..100.</summary>
    public int Condition { get; init; }
    /// <summary>Frische 0..100.</summary>
    public int Freshness { get; init; }
    /// <summary>
    /// The seven parts of fatigue (record bytes 42–48); Frische = 100 − their sum. They look like the loads of
    /// recent days or matches, each fading on its own (research: SAVEFORMAT.md "Fatigue", logged by FitnessLog).
    /// </summary>
    public IReadOnlyList<int> FatigueParts { get; init; } = [];
    /// <summary>Record byte 49 next to the fatigue parts (96 first team, 64 second team so far; meaning open).</summary>
    public int FatigueFlags { get; init; }
    /// <summary>"Fit." as in the squad screen = Kondition × Frische.</summary>
    public int Fitness => Condition * Freshness / 100;
    public int LevelProgress { get; init; }

    /// <summary>Unavailable (injured, rebuild training, diagnosis) up to and including this date; past dates = fit.</summary>
    public DateOnly? InjuredUntil { get; init; }

    public bool IsInjured(DateOnly today) => InjuredUntil is { } u && u >= today;

    /// <summary>Days as the game shows them ("noch 1 Tag" on the last day).</summary>
    public int InjuryDaysLeft(DateOnly today) =>
        InjuredUntil is { } u && u >= today ? Math.Max(1, u.DayNumber - today.DayNumber) : 0;

    /// <summary>
    /// Games the player is still suspended for (red card, yellow-card ban) – from the game's ban list, not from the
    /// player record (<see cref="Save.Suspensions"/>); set by the save and live readers after decoding.
    /// </summary>
    public int SuspendedGames { get; set; }

    public bool IsSuspended => SuspendedGames > 0;

    /// <summary>Cannot play the next match: injured or suspended.</summary>
    public bool IsUnavailable(DateOnly today) => IsInjured(today) || IsSuspended;

    /// <summary>Satisfaction level (smiley in the game) – affects match strength directly.</summary>
    public Satisfaction Satisfaction { get; internal set; } = Satisfaction.Zufrieden;

    /// <summary>Fine satisfaction value 0..24 (level × 5 + step 0..4) – the bar in the player profile.</summary>
    public int SatisfactionScore { get; internal set; } = 12;

    /// <summary>Injury proneness 0 "Sehr gering" … 4 "Stark erhöht" (✅ Sinn 1 "Recht gering"; changes during the game).</summary>
    public int InjuryProneness { get; init; } = 2;

    public int Experience { get; init; }
    public int Hardness { get; init; }
    public int FlexibilitySkill { get; init; }
    public int FlexibilityWill { get; init; }

    /// <summary>Six character traits 0..4 (see <see cref="Names.CharacterTraits"/>).</summary>
    public IReadOnlyList<int> Character { get; init; } = new int[6];

    /// <summary>Skill values −2..+2 (0 = neutral, not shown in game).</summary>
    public IReadOnlyDictionary<Skill, int> Skills { get; init; } = new Dictionary<Skill, int>();

    public int SkillValue(Skill s) => Skills.TryGetValue(s, out var v) ? v : 0;

    public int? Age(DateOnly today) =>
        BirthDate is { } b ? today.Year - b.Year - (today.DayOfYear < b.DayOfYear ? 1 : 0) : null;

    public bool CanPlay(Position p) => p == MainPosition || SecondaryPositions.Contains(p);

    public override string ToString() => $"{Name} ({MainPosition}, Stufe {Level})";

    /// <summary>Copy with a different satisfaction (tests and what-if calculations).</summary>
    internal Player WithSatisfaction(Satisfaction satisfaction)
    {
        var copy = (Player)MemberwiseClone();
        copy.Satisfaction = satisfaction;
        copy.SatisfactionScore = (int)satisfaction * 5 + 2;
        return copy;
    }
}
