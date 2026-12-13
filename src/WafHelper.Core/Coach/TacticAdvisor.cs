using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

public enum TacticStyle { Tempo, Possession, Wings, Pressing, Defence, Creative }

public sealed record TacticDimension(TacticStyle Style, double Score)
{
    public string Name => Loc.T($"Dim_{Style}");
    public string Description => Loc.T($"Dim_{Style}_Desc");
}

/// <summary>How well the starting eleven's skills suit one game philosophy, and how well the team has trained it.</summary>
/// <param name="SkillSum">Sum of the philosophy's skill values (−2…+2) over the starting eleven, as the game counts it.</param>
/// <param name="Trained">Training level 0–100, null when unknown.</param>
public sealed record PhilosophyFit(int Index, int SkillSum, int? Trained)
{
    public string Name => GameTerms.Philosophy(Index);
    public IReadOnlyList<Skill> Skills => GuideData.PhilosophySkills[Index];
    /// <summary>The game's 0–5 star rating ("Spielerfähigkeiten passend zur Spielphilosophie").</summary>
    public int Stars => Math.Clamp(SkillSum / GuideData.PointsPerPhilosophyStar, 0, 5);
    /// <summary>Skill fit as a fraction of five stars (0…1, continuous).</summary>
    public double Score => Math.Clamp(SkillSum / (5.0 * GuideData.PointsPerPhilosophyStar), 0, 1);
    /// <summary>Effort 1–5 (tactics screen "Aufwand").</summary>
    public int Effort => GuideData.PhilosophyEffort[Index];
    /// <summary>"★★" (filled stars only – the UI font draws ☆ like ★), "–" for none.</summary>
    public string StarText => Stars == 0 ? "–" : new string('★', Stars);
}

public sealed record TacticAdvice(
    IReadOnlyList<TacticDimension> Dimensions,
    string Philosophy,
    string PhilosophyReason,
    string Pressing,
    string Einsatz,
    string Fluegelspiel,
    IReadOnlyList<string> TypeBalanceNotes)
{
    /// <summary>Recommended game philosophy (0–8, <c>ID_SPIELPHILOSOPHIE_n</c>).</summary>
    public int? GamePhilosophy { get; init; }
    /// <summary>All 9 game philosophies: skill fit of the XI and training level.</summary>
    public IReadOnlyList<PhilosophyFit> PhilosophyFits { get; init; } = [];
    /// <summary>Why: strength comparison, training level, opponent's pressing.</summary>
    public IReadOnlyList<string> GamePhilosophyReasons { get; init; } = [];
    /// <summary>Notes for the next match (duels, the opponent's tactics, key player).</summary>
    public IReadOnlyList<string> MatchNotes { get; init; } = [];
}

/// <summary>
/// Suggests a playing style from the starting eleven's skill profile, fitness and player-type mix and – when the
/// next opponent is known – a game philosophy, pressing and direction of attack against it.
/// Scores are the average skill value (−2..+2) weighted by how much the skill matters on each player's slot.
/// </summary>
public static class TacticAdvisor
{
    private static readonly Dictionary<TacticStyle, Skill[]> StyleSkills = new()
    {
        [TacticStyle.Tempo] = [Skill.Schnelligkeit, Skill.Antritt, Skill.LangePaesse, Skill.AlleinGegenTorwart],
        [TacticStyle.Possession] = [Skill.KurzePaesse, Skill.Technik, Skill.Uebersicht, Skill.Ballbehauptung, Skill.Aufbauspiel],
        [TacticStyle.Wings] = [Skill.Flanken, Skill.Kopfball, Skill.Dribbling],
        [TacticStyle.Pressing] = [Skill.Ausdauer, Skill.Ballgewinne, Skill.Zweikampf, Skill.Antritt],
        [TacticStyle.Defence] = [Skill.Stellungsspiel, Skill.Manndeckung, Skill.Zweikampf, Skill.Kopfball],
        [TacticStyle.Creative] = [Skill.Kreativitaet, Skill.Dribbling, Skill.Schusstechnik, Skill.Torriecher, Skill.Schusskraft],
    };

    /// <summary>Philosophies count as trained from this level on (0–100).</summary>
    public const int MinTrained = 70;

    /// <summary>How offensive each game philosophy is (0 = Bus vor dem Tor parken … 8 = Volle Attacke).</summary>
    private static readonly double[] Offensiveness = [0, 1, 1.5, 3, 4.5, 5, 6.5, 7, 8];

    /// <summary>Philosophies built on short passing out of the back (risky against heavy pressing).</summary>
    private static readonly int[] ShortBuildUp = [4, 6];

    private const double DuelThreshold = 0.4;

    /// <param name="match">Next opponent and own training state; null → advice from the own lineup only.</param>
    public static TacticAdvice Advise(LineupProposal lineup, OpponentAnalysis? match = null)
    {
        var xi = lineup.StartingEleven.Where(a => a.Slot.Position != Position.TW).ToList();
        var dims = StyleSkills.Select(kv =>
        {
            double sum = 0, weight = 0;
            foreach (var a in xi)
                foreach (var s in kv.Value)
                {
                    var w = Math.Max(0.25, GuideData.Weight(a.Slot.Position, s));
                    sum += w * a.Player.SkillValue(s);
                    weight += w;
                }
            return new TacticDimension(kv.Key, weight == 0 ? 0 : sum / weight);
        }).OrderByDescending(d => d.Score).ToList();

        var best = dims[0];
        var avgFresh = xi.Count == 0 ? 100 : xi.Average(a => a.Player.Freshness);
        var avgCond = xi.Count == 0 ? 100 : xi.Average(a => a.Player.Condition);
        var pressingScore = dims.First(d => d.Style == TacticStyle.Pressing).Score;

        var own = match?.OwnTactics;
        var opp = match?.OpponentTactics;
        var pressing = avgFresh < 75 ? Loc.F("Press_Tired", avgFresh)
            : own is not null ? TrainedPressing(own)
            : pressingScore > 0.15 ? Loc.T("Press_High")
            : Loc.T("Press_Mid");

        var einsatz = MatchEffort(avgFresh, avgCond, match);

        var left = xi.Where(a => a.Slot.X < 0.35).Sum(a => a.Player.SkillValue(Skill.Flanken) + a.Player.SkillValue(Skill.Dribbling));
        var right = xi.Where(a => a.Slot.X > 0.65).Sum(a => a.Player.SkillValue(Skill.Flanken) + a.Player.SkillValue(Skill.Dribbling));
        var centre = xi.Where(a => a.Slot.X is >= 0.35 and <= 0.65).Sum(a => a.Player.SkillValue(Skill.KurzePaesse) + a.Player.SkillValue(Skill.Kreativitaet));
        var fluegel = AgainstDefence(match) ?? Loc.T(
            left > right + 1 && left >= centre ? "Wing_Left"
            : right > left + 1 && right >= centre ? "Wing_Right"
            : centre > Math.Max(left, right) ? "Wing_Centre"
            : "Wing_Even");

        var typeNotes = new List<string>();
        foreach (var t in lineup.MissingTypes)
            typeNotes.Add(Loc.F("Type_Missing", t.Text()));
        var counts = lineup.TypeCounts;
        if (counts.GetValueOrDefault(PlayerType.Anfuehrer) >= 4) typeNotes.Add(Loc.T("Type_TooManyLeaders"));
        if (counts.GetValueOrDefault(PlayerType.Kuenstler) >= 4) typeNotes.Add(Loc.T("Type_TooManyArtists"));
        if (counts.GetValueOrDefault(PlayerType.Analytiker) >= 5) typeNotes.Add(Loc.T("Type_TooManyAnalysts"));
        if (typeNotes.Count == 0) typeNotes.Add(Loc.T("Type_Balanced"));

        var fits = Enumerable.Range(0, GuideData.PhilosophySkills.Count)
            .Select(i => new PhilosophyFit(i, SkillSum(lineup.StartingEleven, GuideData.PhilosophySkills[i]), own?.PhilosophyLevels[i]))
            .ToList();
        var (philosophy, reasons) = ChoosePhilosophy(fits, opp, match, avgFresh, avgCond);
        return new TacticAdvice(dims, GameTerms.Philosophy(philosophy),
            Loc.F("Phil_Reason", best.Name, best.Score, best.Description),
            pressing, einsatz, fluegel, typeNotes)
        {
            GamePhilosophy = philosophy,
            GamePhilosophyReasons = reasons,
            PhilosophyFits = fits,
            MatchNotes = match is null ? [] : MatchNotes(match),
        };
    }

    /// <summary>Sum of the skill values (−2…+2) of <paramref name="skills"/> over the whole starting eleven.</summary>
    internal static int SkillSum(IEnumerable<SlotAssignment> eleven, Skill[] skills) =>
        eleven.Sum(a => skills.Sum(s => a.Player.SkillValue(s)));

    /// <summary>
    /// Game philosophy: the strength comparison sets how offensive to play, only philosophies the team has trained
    /// (≥ <see cref="MinTrained"/>) are eligible, short build-up is avoided against heavy pressing and the XI's
    /// strongest style tips the balance.
    /// </summary>
    /// <summary>Weight of the skill fit (0…1 = 0…5 stars) against the distance in offensiveness (0…8).</summary>
    private const double SkillFitWeight = 2.0;

    /// <summary>Own minus opponent average from which the match counts as clearly won on paper.</summary>
    public const double ClearlyStronger = 0.5;

    /// <summary>
    /// Most offensive level the strength comparison aims for (6.5 = "Angriffsfußball mit kurzen Pässen"). A clearly
    /// stronger team wins with a controlled attacking style; "Volle Attacke" (effort 5) or "Direkter Angriff" (4) only
    /// come in when the XI's skills or training clearly favour them.
    /// </summary>
    private const double MaxTargetOffensiveness = 6.5;

    /// <summary>
    /// What one point of "Aufwand" above the calmest philosophy (2) costs, in steps of offensiveness. Effort always
    /// costs freshness – which the next matches need – and costs more the more tired the XI already is, the lower
    /// its conditioning and when the following match comes within three days.
    /// </summary>
    internal static double EffortWeight(double avgFresh, double avgCond, bool congested)
    {
        var w = 0.25 + 0.05 * Math.Max(0, 90 - avgFresh) + 0.03 * Math.Max(0, 85 - avgCond);
        return congested ? 1.5 * w + 0.25 : w;
    }

    internal static (int Philosophy, List<string> Reasons) ChoosePhilosophy(
        IReadOnlyList<PhilosophyFit> fits, TacticalProfile? opp, OpponentAnalysis? match, double avgFresh = 100, double avgCond = 100)
    {
        var congested = match?.IsCongested ?? false;
        var effortWeight = EffortWeight(avgFresh, avgCond, congested);
        var diff = match?.Duel(OpponentAnalysis.DuelTotal)?.Difference ?? 0;
        var target = Math.Min(MaxTargetOffensiveness, 5 + Math.Clamp(diff * 3, -4, 3));
        var oppPresses = opp is not null && (opp.Pressing >= 75 || opp.CounterPressing >= 80);
        var trainingKnown = fits.All(f => f.Trained is not null);

        var eligible = trainingKnown ? fits.Where(f => f.Trained >= MinTrained).ToList() : fits.ToList();
        if (eligible.Count == 0) eligible = [fits.MaxBy(f => f.Trained ?? 0)!];

        double Fit(PhilosophyFit f) =>
            -Math.Abs(Offensiveness[f.Index] - target)
            + (f.Trained ?? 0) / 200.0
            + (oppPresses && ShortBuildUp.Contains(f.Index) ? -1.0 : 0)
            + SkillFitWeight * f.Score;
        double EffortCost(PhilosophyFit f) => effortWeight * Math.Max(0, f.Effort - 2);
        var choice = eligible.MaxBy(f => Fit(f) - EffortCost(f))!;
        // the choice without the effort cost: when it differs, effort was what decided
        var withoutEffort = eligible.MaxBy(Fit)!;

        var reasons = new List<string>();
        if (match?.Duel(OpponentAnalysis.DuelTotal) is { } total)
        {
            var key = total.Difference >= 0.3 ? "TPhil_Stronger" : total.Difference <= -0.3 ? "TPhil_Weaker" : "TPhil_Even";
            reasons.Add(Loc.F(key, total.Own, total.Opponent, match.OpponentName));
        }
        reasons.Add(Loc.F(choice.Stars >= 2 ? "TPhil_Skills" : "TPhil_SkillsWeak", choice.Stars,
            string.Join(", ", choice.Skills.Select(s => s.Text()))));
        if (withoutEffort.Index != choice.Index && withoutEffort.Effort > choice.Effort)
        {
            reasons.Add(Loc.F("TPhil_EffortSaved", withoutEffort.Name, withoutEffort.Effort, choice.Effort));
            if (congested) reasons.Add(Loc.F("TPhil_Congested", match!.DaysToFollowingMatch ?? 0));
            else if (avgFresh < FreshForEffort) reasons.Add(Loc.F("TPhil_Tired", avgFresh));
        }
        if (choice.Trained is { } level) reasons.Add(Loc.F("TPhil_Trained", level));
        if (oppPresses && eligible.Any(f => ShortBuildUp.Contains(f.Index)))
            reasons.Add(Loc.F("TPhil_AvoidBuildUp", match!.OpponentName));
        if (trainingKnown)
        {
            // the best fit by strength and skills alone, if the team hasn't trained it enough
            var ideal = fits.MaxBy(f => -Math.Abs(Offensiveness[f.Index] - target) + SkillFitWeight * f.Score)!;
            if (ideal.Index != choice.Index && ideal.Trained < MinTrained)
                reasons.Add(Loc.F("TPhil_NotTrained", ideal.Name, ideal.Trained));
        }
        return (choice.Index, reasons);
    }

    /// <summary>Below this average freshness the XI counts as tired.</summary>
    private const double FreshForEffort = 85;

    /// <summary>
    /// "Einsatz" for the match: high only when it pays – the team is fresh, the opponent is not clearly weaker and
    /// the next match is not within three days. Against a stronger opponent a little more effort is worth it.
    /// </summary>
    internal static string MatchEffort(double avgFresh, double avgCond, OpponentAnalysis? match)
    {
        var diff = match?.Duel(OpponentAnalysis.DuelTotal)?.Difference;
        var congested = match?.IsCongested ?? false;
        string text;
        if (avgFresh < 70) text = Loc.T("Effort_Low");
        else if (congested) text = Loc.T("Effort_Normal") + Loc.F("Effort_Congested", match!.DaysToFollowingMatch ?? 0);
        else if (diff >= ClearlyStronger) text = Loc.T("Effort_Normal") + Loc.T("Effort_WeakerOpponent");
        else if (avgFresh < FreshForEffort) text = Loc.T("Effort_Normal");
        else text = Loc.T("Effort_High");
        if (avgCond < 85) text += Loc.F("Effort_Condition", avgCond);
        if (diff <= -0.3 && avgFresh >= 70 && !congested) text += " " + Loc.T("Effort_StrongerOpponent");
        return text;
    }

    private static string TrainedPressing(TacticalProfile own)
    {
        static string Level(int v, string on, string some, string off) =>
            Loc.F(v >= MinTrained ? on : v >= 50 ? some : off, v);
        return Level(own.Pressing, "Press_On", "Press_Some", "Press_Off") + " · "
             + Level(own.CounterPressing, "CPress_On", "CPress_Some", "CPress_Off");
    }

    /// <summary>Direction of attack against the opponent's weakest part of the defence.</summary>
    private static string? AgainstDefence(OpponentAnalysis? match)
    {
        if (match?.DefenceShape is not { } shape) return null;
        var sides = new List<(bool Left, double Value)>();
        if (!double.IsNaN(shape.Left)) sides.Add((true, shape.Left));
        if (!double.IsNaN(shape.Right)) sides.Add((false, shape.Right));
        if (sides.Count == 0) return null;
        var weakest = sides.MinBy(x => x.Value);
        if (weakest.Value <= shape.Centre - DuelThreshold)
        {
            // their left side faces our right wing and vice versa
            var defender = match.Lineup
                .Where(p => p.Position.LineOf() == Line.Abwehr && (weakest.Left ? p.Across < 300 : p.Across > 700))
                .MinBy(p => p.Rating.Value)!;
            return Loc.F(weakest.Left ? "Wing_VsTheirLeft" : "Wing_VsTheirRight",
                defender.Player.ShortName, defender.Rating.Value, shape.Centre);
        }
        var bestWide = sides.MaxBy(x => x.Value).Value;
        if (shape.Centre <= bestWide - DuelThreshold) return Loc.F("Wing_VsTheirCentre", shape.Centre, bestWide);
        return null;
    }

    /// <summary>Concrete notes for the next match: duels, the opponent's tactics and its key player.</summary>
    public static List<string> MatchNotes(OpponentAnalysis match)
    {
        var notes = new List<string>();
        if (match.Duel(OpponentAnalysis.DuelTotal) is { } total)
        {
            if (total.Difference >= 0.3) notes.Add(Loc.F("Opp_NoteWeaker", total.Own, total.Opponent));
            else if (total.Difference <= -0.3) notes.Add(Loc.F("Opp_NoteStronger", total.Opponent, total.Own));
        }
        foreach (var d in match.Duels.Where(d => d.Key is not (OpponentAnalysis.DuelTotal or OpponentAnalysis.DuelKeeper)))
        {
            if (d.Difference >= DuelThreshold) notes.Add(Loc.F("Opp_NoteAdvantage", Loc.T(d.Key), d.Difference));
            else if (d.Difference <= -DuelThreshold) notes.Add(Loc.F("Opp_NoteDisadvantage", Loc.T(d.Key), d.Difference));
        }
        if (match.KeyPlayer is { Rating.Value: >= 6.5 } key)
            notes.Add(Loc.F("Opp_NoteKeyPlayer", key.Player.ShortName, key.Position.Text(), key.Rating.Value));
        if (match.OpponentTactics is { } t)
        {
            if (t.Pressing >= 75 || t.CounterPressing >= 80) notes.Add(Loc.F("Opp_NotePress", t.Pressing, t.CounterPressing));
            if (t.Counter >= 70) notes.Add(Loc.F("Opp_NoteCounter", t.Counter));
            if (Math.Max(t.Crosses, t.LowCrosses) >= 75) notes.Add(Loc.F("Opp_NoteCrosses", Math.Max(t.Crosses, t.LowCrosses)));
            if (t.OffsideTrap >= 70) notes.Add(Loc.F("Opp_NoteOffside", t.OffsideTrap));
        }
        return notes;
    }
}
