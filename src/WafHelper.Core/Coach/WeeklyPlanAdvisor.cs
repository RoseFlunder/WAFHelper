using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

/// <summary>Day types of the game's season planning (<c>ID_TRAINING_DAY_TITLE_1…5</c>).</summary>
public enum DayKind { Regeneration, Free, Load, Tapering, Match }

/// <summary>Training groups of the game's training screen that the plan fills (<c>ID_TRAININGSGRUPPE_…</c>).</summary>
public enum GroupKind { Rebuild, Condition, Regeneration, Skills }

/// <summary>Training units of the game's training screen that the plan uses (<c>ID_TRE_…</c>).</summary>
public enum TrainingUnit
{
    AktiveErholung, Auslaufen, Gymnastik, Ausdauerlauf, Hiit, Sprints, VideoNaechsterGegner,
    Pressing, Gegenpressing, KonterPass, Abseitsfalle, Freistoesse, EckenKurz, EckenStrafraum, EckenRueckraum,
    FlacheHereingaben, Flanken, AngriffeMitte, AngriffeAussen, UeberUnterzahl, Distanzschuesse,
    Dribbling, Kopfbaelle, Zweikaempfe, Paesse, Technik, Torabschluesse, IndividuelleFaehigkeiten, Einwuerfe, Elfmeter,
    /// <summary>Not a training unit: the game fills the second slot of the day before an away match with the travel.</summary>
    Anreise,
}

/// <summary>Who takes part in a unit (game: "Alle" / "Erste 11" / "Reservisten").</summary>
public enum Participants { All, FirstEleven, Reserves }

/// <summary>One unit on a day: what to train, for whom and why.</summary>
public sealed record PlannedUnit(TrainingUnit Unit, string Reason, Participants Who = Participants.All);

/// <summary>One day of the week plan; <paramref name="Intensity"/> 1–3 as in the game (0 = no training).</summary>
public sealed record PlanDay(DateOnly Date, DayKind Kind, int Intensity, IReadOnlyList<PlannedUnit> Units, string Reason);

/// <summary>A training group of the week (game: groups 2–4, group 1 is everybody else); <paramref name="Intensity"/> 1–3 as for a day.</summary>
public sealed record PlanGroup(GroupKind Kind, IReadOnlyList<Player> Players, string Reason, int Intensity);

public sealed record WeekPlan(IReadOnlyList<PlanDay> Days, IReadOnlyList<PlanGroup> Groups, IReadOnlyList<string> Hints);

/// <summary>Everything the week plan looks at.</summary>
/// <param name="Matches">Dates of the own team's coming matches (any order).</param>
/// <param name="Starters">Players expected to play (the recommended eleven).</param>
/// <param name="Tactics">Own team's training state of the tactics (team record), null if unknown.</param>
/// <param name="Philosophy">Philosophy we recommend for the next match (index 0–8), null if none.</param>
public sealed record WeekInput(
    DateOnly Today,
    IReadOnlyList<DateOnly> Matches,
    IReadOnlyList<Player> Squad,
    IReadOnlySet<uint> Starters,
    TacticalProfile? Tactics = null,
    int? Philosophy = null,
    IReadOnlyList<TeamTrainingFocus>? Focus = null,
    IReadOnlyDictionary<uint, CurrentTrainingGoal>? Goals = null,
    IReadOnlyList<StyleFit>? SceneFits = null,
    IReadOnlySet<DateOnly>? AwayMatches = null);

/// <summary>
/// Suggests the training days until the next match, following the game's own day types (Regeneration – Frei –
/// Belastung – Tapering – Spiel) and the guide's rules on freshness and conditioning (Teil "Fitness"):
/// <list type="bullet">
/// <item>Fitness = Kondition × Frische. What the fitness log measured (<see cref="FreshnessForecast"/>): training
/// fatigue is gone two days later, match fatigue fades slowly (about 78 % left per day) and "Aktive Erholung" takes about
/// 12 off it. So the plan looks at the freshness forecast for the next match day, not at today's freshness.</item>
/// <item>English weeks hurt freshness most → between two matches within three days only regeneration and tapering.</item>
/// <item>Conditioning grows in training and above all in matches → players who don't play need extra fitness units
/// (game: training group "Kondition", units for "Reservisten" only).</item>
/// <item>Intensity 1–3 scales positive and negative effects to 80/100/120 %.</item>
/// <item>Tactics are unlearned without training; the plan keeps the tactics we use above <see cref="TacticAdvisor.MinTrained"/>.</item>
/// </list>
/// The game does not expose each unit's exact load or skill list in readable data, so units are picked by name
/// (Pressing trains the Pressing value, Kopfbälle the Kopfball skill …); the game's tooltip shows the details.
/// </summary>
public static class WeeklyPlanAdvisor
{
    // Thresholds on the forecast for the match day. It includes the lasting fatigue (about 10) and what is left of the
    // last training days, so even a fresh eleven comes out near 84: the log showed 79–88 at the end of the day before
    // the match (24.04.–20.05.2028).

    /// <summary>
    /// Forecast freshness on the next match day under which a player trains in the regeneration group, and under which
    /// the eleven get an extra recovery day: tired players recover there while the others train.
    /// </summary>
    public const int RegenerationFreshness = 76;
    /// <summary>Forecast freshness of the eleven on the match day from which a strain day may be hard (intensity 3).</summary>
    public const int HardDayForecast = 82;
    /// <summary>Forecast freshness of the eleven under which strain days are light (intensity 1).</summary>
    public const int LightDayForecast = 74;
    /// <summary>Match fatigue (average of the eleven) still left on the day before the match from which its second unit is "Aktive Erholung".</summary>
    public const double PreMatchRecoveryMatchFatigue = 4;
    /// <summary>Conditioning under which a player who does not play goes into the conditioning group.</summary>
    public const int LowCondition = 85;
    /// <summary>Goal progress from which a player is worth the "Fähigkeiten" group and the boost at the start of the week.</summary>
    public const int NearGoal = 70;
    /// <summary>The game offers training groups 2–4 besides the main group.</summary>
    public const int MaxGroups = 3;
    /// <summary>Below this freshness a group's hard week (intensity 3) is eased to 2.</summary>
    public const int HardWeekFreshness = 85;
    /// <summary>
    /// Strain days in a row after which a calmer day follows: the fitness log has at most six in a row (15.–20.05.2028,
    /// freshness steady near 72 %), longer blocks are not observed yet – so a calmer day as a precaution.
    /// </summary>
    public const int MaxStrainInRow = 6;
    /// <summary>Two matches at most this many days apart form an English week.</summary>
    public const int EnglishWeekGap = 3;
    /// <summary>Training slots per day in the game's training screen.</summary>
    public const int SlotsPerDay = 2;

    /// <summary>
    /// Units the game counts as preparation for the next opponent ("Vorbereitung auf Gegner": Zweikampf, Einwürfe,
    /// Freistöße, Ecken, Elfmeter – the same for every opponent), besides team scouting and the video analysis.
    /// A bonus, not a must: they only fill slots the team's own needs leave free.
    /// </summary>
    public static readonly TrainingUnit[] PreparationUnits =
        [TrainingUnit.Zweikaempfe, TrainingUnit.Einwuerfe, TrainingUnit.Freistoesse, TrainingUnit.EckenStrafraum, TrainingUnit.Elfmeter];

    /// <summary>
    /// The only units the game offers in the second slot of the day before a match (the first one is the video
    /// analysis; unit list of the training screen, 27.11.2026): recovery, gymnastics and the set pieces. Before an
    /// away match the game puts the travel ("Anreise") there instead.
    /// </summary>
    public static readonly TrainingUnit[] PreMatchUnits =
    [
        TrainingUnit.AktiveErholung, TrainingUnit.EckenRueckraum, TrainingUnit.EckenStrafraum, TrainingUnit.EckenKurz,
        TrainingUnit.Elfmeter, TrainingUnit.Freistoesse, TrainingUnit.Gymnastik,
    ];

    /// <summary>
    /// Forecast freshness of the eleven from which a set piece may replace the recovery the day before a match (when no
    /// match fatigue is left for the recovery to take off).
    /// </summary>
    public const int PreMatchSetPieceFreshness = 76;

    private static bool IsCorner(TrainingUnit u) => u is TrainingUnit.EckenKurz or TrainingUnit.EckenStrafraum or TrainingUnit.EckenRueckraum;

    /// <summary>Monday of the game week (the training screen shows Monday–Sunday) that contains <paramref name="d"/>.</summary>
    public static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Plans from today to the end of next game week (Sunday): this week and the next as the game shows them.</summary>
    public static WeekPlan Plan(WeekInput input)
    {
        var today = input.Today;
        var last = WeekStart(today).AddDays(13);
        var matches = input.Matches.Where(d => d >= today).Distinct().Order().ToList();
        // the save drops played matches, so "yesterday" is only known when the caller passes it
        var played = input.Matches.ToHashSet();
        var available = input.Squad.Where(p => !p.IsInjured(today)).ToList();
        var starters = available.Where(p => input.Starters.Contains(p.Id)).ToList();
        var reserves = available.Where(p => !input.Starters.Contains(p.Id)).ToList();
        // freshness of the eleven on the next match day, from today's fatigue parts and the days up to it
        var firstMatch = matches.FirstOrDefault();
        var extraRecovery = new HashSet<DateOnly>();
        double Forecast(Player p) => firstMatch == default ? p.Freshness
            : FreshnessForecast.After(p, ForecastDays(today, firstMatch, played, extraRecovery));
        double TeamForecast() => starters.Count > 0 ? starters.Average(Forecast) : 100;
        double MatchFatigue() => starters.Count > 0 ? starters.Average(p => FreshnessForecast.Parts(p).Match) : 0;
        // match fatigue of the eleven left on the day before the first match (what a recovery unit there could take off)
        double MatchFatigueBefore() => firstMatch == default || starters.Count == 0 ? 0
            : starters.Average(p => FreshnessForecast.PartsAfter(p,
                ForecastDays(today, firstMatch.AddDays(-1), played, extraRecovery)).Match);
        var fresh = TeamForecast();
        var reservesLowCondition = reserves.Count(p => p.Condition < LowCondition && p.MainPosition != Position.TW);

        // needs are used in turn and come round again (tactics are unlearned without training)
        var days = new List<PlanDay>();
        var needs = TacticNeeds(input).Concat(SkillNeeds(input)).ToList();
        var nextNeed = 0;
        PlannedUnit? TakeNeed(int maxLoad, ICollection<PlannedUnit> already)
        {
            for (var i = 0; i < needs.Count; i++)
            {
                var n = needs[(nextNeed + i) % needs.Count];
                if (Load(n.Unit) > maxLoad || already.Any(u => u.Unit == n.Unit)
                    || (days.Count > 0 && days[^1].Units.Any(u => u.Unit == n.Unit))) continue; // not two days running
                nextNeed = (nextNeed + i + 1) % needs.Count;
                return n;
            }
            return null;
        }

        var prepMissing = new List<TrainingUnit>(PreparationUnits);
        void Used(TrainingUnit u) => prepMissing.RemoveAll(x => x == u || (IsCorner(x) && IsCorner(u)));
        // set pieces can still be trained the day before the match, so earlier days take the other preparation units first
        PlannedUnit? TakePrep(int maxLoad, ICollection<PlannedUnit> already)
        {
            var u = prepMissing.OrderBy(x => PreMatchUnits.Contains(x))
                .FirstOrDefault(x => Load(x) <= maxLoad && already.All(a => a.Unit != x), (TrainingUnit)(-1));
            return (int)u < 0 ? null : new PlannedUnit(u, Loc.T("Unit_Prep"));
        }
        // a slot is only left empty when nothing at all fits
        PlannedUnit Filler(int maxLoad, ICollection<PlannedUnit> already, bool prepOpen) =>
            TakeNeed(maxLoad, already) ?? (prepOpen ? TakePrep(maxLoad, already) : null)
            ?? (already.Any(u => u.Unit == TrainingUnit.IndividuelleFaehigkeiten)
                ? new(TrainingUnit.Technik, Loc.T("Unit_Light"))
                : new(TrainingUnit.IndividuelleFaehigkeiten, Loc.T("Unit_Goals")));

        var strainInRow = 0;
        var reservesDue = true;   // reserves get a conditioning unit after each match they did not play
        var afterAMatch = false;  // today's freshness says little about the days after the next match
        for (var d = today; d <= last; d = d.AddDays(1))
        {
            var next = matches.FirstOrDefault(m => m >= d);
            var hasNext = next != default;
            var k = hasNext ? next.DayNumber - d.DayNumber : int.MaxValue / 2; // days left until the next match
            var prev = played.Where(m => m < (hasNext ? next : d)).DefaultIfEmpty().Max();
            var englishWeek = hasNext && prev != default && next.DayNumber - prev.DayNumber <= EnglishWeekGap;
            var prepOpen = hasNext && k <= 7;

            if (hasNext && k == 0)
            {
                days.Add(new PlanDay(d, DayKind.Match, 0, [], Loc.T(d == today ? "Week_MatchToday" : "Week_Match")));
                prepMissing = new List<TrainingUnit>(PreparationUnits);
                reservesDue = true;
                afterAMatch = true;
                strainInRow = 0;
                continue;
            }
            if (played.Contains(d.AddDays(-1)))
            {
                // the eleven recover, the reserves (who did not play) train
                var units = new List<PlannedUnit> { new(TrainingUnit.AktiveErholung, Loc.T("Unit_RecoveryEleven"), Participants.FirstEleven) };
                if (reservesDue && reservesLowCondition > 0)
                {
                    units.Add(new(TrainingUnit.Ausdauerlauf, Loc.F("Unit_ReservesCondition", reservesLowCondition), Participants.Reserves));
                    reservesDue = false;
                }
                // team tactics wait for the whole team; the reserves work on their own goals
                else units.Add(new(TrainingUnit.IndividuelleFaehigkeiten, Loc.T("Unit_ReservesGoals"), Participants.Reserves));
                foreach (var u in units) Used(u.Unit);
                days.Add(new PlanDay(d, DayKind.Regeneration, 2, units, Loc.T("Week_RegenAfterMatch")));
                strainInRow = 0;
                continue;
            }
            if (hasNext && (k == 1 || (k == 2 && englishWeek)))
            {
                // like the game's tapering day: video analysis of the opponent plus one light (yellow) unit
                var units = new List<PlannedUnit> { new(TrainingUnit.VideoNaechsterGegner, Loc.T("Unit_Video")) };
                // the day right before the match: the game allows only a few units in the second slot, or the travel
                var second = k == 1
                    ? input.AwayMatches?.Contains(next) == true
                        ? new PlannedUnit(TrainingUnit.Anreise, Loc.T("Unit_Travel"))
                        : PreMatchUnit(input, fresh, afterAMatch ? double.MaxValue : MatchFatigueBefore(), prepMissing)
                    : TakePrep(3, units) ?? TakeNeed(3, units) ?? new(TrainingUnit.Paesse, Loc.T("Unit_Light"));
                units.Add(second);
                Used(second.Unit);
                days.Add(new PlanDay(d, DayKind.Tapering, 1, units, Loc.T(englishWeek ? "Week_TaperShort" : "Week_Taper")));
                continue;
            }
            if (!afterAMatch && k >= 3 && extraRecovery.Count == 0 && fresh < RegenerationFreshness
                && MatchFatigue() >= FreshnessForecast.RecoveryRelief / 2.0)
            {
                // the last match still weighs on the eleven by the next one: one more recovery day (training fatigue
                // would be gone by then anyway, match fatigue is not)
                extraRecovery.Add(d);
                var before = fresh;
                fresh = TeamForecast();
                var units = new List<PlannedUnit> { new(TrainingUnit.AktiveErholung, Loc.T("Unit_Recovery")) };
                units.Add(Filler(3, units, prepOpen));
                foreach (var u in units) Used(u.Unit);
                days.Add(new PlanDay(d, DayKind.Regeneration, 1, units, Loc.F("Week_RegenForecast", before, fresh)));
                strainInRow = 0;
                continue;
            }
            if (strainInRow >= MaxStrainInRow && k >= 3)
            {
                var units = new List<PlannedUnit> { new(TrainingUnit.AktiveErholung, Loc.T("Unit_Recovery")) };
                units.Add(Filler(3, units, prepOpen));
                foreach (var u in units) Used(u.Unit);
                days.Add(new PlanDay(d, DayKind.Regeneration, 1, units, Loc.F("Week_RegenRhythm", MaxStrainInRow)));
                strainInRow = 0;
                continue;
            }

            // strain day: intensity by the forecast for the match day – training fatigue three or more days before
            // it is gone by then (14 → 5 → 2 → 1), two days before a little is left; heavy (red) units from three days
            var intensity = fresh >= HardDayForecast && k >= 3 && !afterAMatch ? 3 : fresh < LightDayForecast ? 1 : 2;
            if (k <= 2 || afterAMatch) intensity = Math.Min(intensity, 2);
            if (days.Count > 0 && days[^1].Intensity >= 3) intensity = Math.Min(intensity, 2); // never two hard days running
            var maxLoad = k >= 3 && intensity > 1 ? 5 : 4;
            var dayUnits = new List<PlannedUnit>();
            if (reservesDue && reservesLowCondition > 0 && k >= 3)
            {
                dayUnits.Add(new(TrainingUnit.Ausdauerlauf, Loc.F("Unit_ReservesCondition", reservesLowCondition), Participants.Reserves));
                reservesDue = false;
            }
            // the team's needs first; the preparation for the opponent only fills what is left
            while (dayUnits.Count < SlotsPerDay) dayUnits.Add(Filler(maxLoad, dayUnits, prepOpen));
            foreach (var u in dayUnits) Used(u.Unit);
            strainInRow++;
            days.Add(new PlanDay(d, DayKind.Load, intensity, dayUnits, Loc.F("Week_Load", intensity, fresh)));
        }

        return new WeekPlan(days, Groups(input, starters, reserves, Forecast), Hints(input, matches, fresh));
    }

    /// <summary>
    /// The days from <paramref name="today"/> up to the match as the plan treats the eleven: the day after a match and the
    /// extra recovery days are recovery without training, the day before the match is the light tapering day, the others
    /// are strain days at intensity 2 (the usual one; one hard day changes the match day by about one point).
    /// </summary>
    internal static IEnumerable<ForecastDay> ForecastDays(DateOnly today, DateOnly match, IReadOnlySet<DateOnly> played,
        IReadOnlySet<DateOnly> extraRecovery)
    {
        for (var d = today; d < match; d = d.AddDays(1))
            yield return played.Contains(d.AddDays(-1)) || extraRecovery.Contains(d) ? new ForecastDay(0, true)
                : d.AddDays(1) == match ? new ForecastDay(FreshnessForecast.TaperingLoad, false)
                : new ForecastDay(FreshnessForecast.TrainingLoad(2), false);
    }

    /// <summary>
    /// The second unit of the day before a home match (one of <see cref="PreMatchUnits"/>): "Aktive Erholung" by
    /// default – the only recovering one there; a set piece of the opponent preparation that is still missing when the
    /// eleven is fresh (<see cref="PreMatchSetPieceFreshness"/>) and no other match comes before in the plan (freshness
    /// unknown then).
    /// Corners: short only when they fit the eleven clearly better than corners into the box (<see cref="SceneFit"/>).
    /// </summary>
    /// <param name="matchFatigue">Match fatigue of the eleven left that day; <see cref="double.MaxValue"/> when unknown
    /// (a match comes before in the plan).</param>
    internal static PlannedUnit PreMatchUnit(WeekInput input, double fresh, double matchFatigue, IReadOnlyList<TrainingUnit> prepMissing)
    {
        var setPiece = prepMissing.FirstOrDefault(u => PreMatchUnits.Contains(u) && u != TrainingUnit.AktiveErholung, (TrainingUnit)(-1));
        var unknown = matchFatigue == double.MaxValue;
        // recovery only takes match fatigue off – with none left a set piece is worth more
        if (unknown || matchFatigue >= PreMatchRecoveryMatchFatigue || fresh < PreMatchSetPieceFreshness)
            return new PlannedUnit(TrainingUnit.AktiveErholung,
                unknown ? Loc.T("Unit_PreMatchRecoveryLater") : Loc.F("Unit_PreMatchRecovery", fresh));
        if ((int)setPiece < 0)
            return new PlannedUnit(TrainingUnit.AktiveErholung, Loc.T("Unit_PreMatchNothingLeft"));
        if (IsCorner(setPiece) && input.SceneFits is { } fits
            && fits.FirstOrDefault(f => f.Style == EngineStyle.CornersShort) is { } shortFit
            && fits.FirstOrDefault(f => f.Style == EngineStyle.CornersBox) is { } boxFit
            && shortFit.Fit - boxFit.Fit >= TacticSettingsAdvisor.FitThreshold)
            return new PlannedUnit(TrainingUnit.EckenKurz, Loc.F("Unit_PreMatchShortCorners", shortFit.KeyChecks));
        return new PlannedUnit(setPiece, Loc.F("Unit_PreMatchSetPiece", fresh));
    }

    /// <summary>
    /// Load of a unit as the game's unit list shows it (dots, read from the training screen 27.11.2026):
    /// −1 green (recovery, guide: +1 freshness), 0 none (video analysis), 3 yellow, 4 orange, 5 red. The guide's
    /// freshness cost per symbol is 10/6/3/2 points; the intensity multiplies it by 0.8/1/1.2.
    /// </summary>
    public static int Load(TrainingUnit u) => u switch
    {
        TrainingUnit.AktiveErholung or TrainingUnit.Auslaufen => -1,
        TrainingUnit.VideoNaechsterGegner or TrainingUnit.Anreise => 0,
        TrainingUnit.Gymnastik or TrainingUnit.Freistoesse or TrainingUnit.EckenKurz or TrainingUnit.EckenStrafraum
            or TrainingUnit.EckenRueckraum or TrainingUnit.Distanzschuesse or TrainingUnit.Paesse or TrainingUnit.Technik
            or TrainingUnit.Torabschluesse or TrainingUnit.Einwuerfe or TrainingUnit.Elfmeter => 3,
        TrainingUnit.Ausdauerlauf or TrainingUnit.Hiit or TrainingUnit.Sprints or TrainingUnit.Pressing
            or TrainingUnit.Gegenpressing => 5,
        _ => 4,
    };

    /// <summary>Tactics we use that lose most if not trained: weight × missing level, below 90 only.</summary>
    private static IEnumerable<PlannedUnit> TacticNeeds(WeekInput input)
    {
        if (input.Tactics is not { } t) yield break;
        var list = new List<(TrainingUnit Unit, int Level, double Weight)>
        {
            (TrainingUnit.Pressing, t.Pressing, 1.0), (TrainingUnit.Gegenpressing, t.CounterPressing, 1.0),
            (TrainingUnit.KonterPass, t.Counter, 0.8), (TrainingUnit.Freistoesse, t.FreeKicks, 0.6),
            (TrainingUnit.EckenStrafraum, t.CornersBox, 0.6), (TrainingUnit.AngriffeAussen, t.AttacksWide, 0.6),
            (TrainingUnit.AngriffeMitte, t.AttacksCentre, 0.6), (TrainingUnit.Flanken, t.Crosses, 0.5),
            (TrainingUnit.FlacheHereingaben, t.LowCrosses, 0.4), (TrainingUnit.Abseitsfalle, t.OffsideTrap, 0.4),
            (TrainingUnit.UeberUnterzahl, Math.Min(t.Outnumbering, t.Outnumbered), 0.3),
            (TrainingUnit.EckenKurz, t.CornersShort, 0.2), (TrainingUnit.EckenRueckraum, t.CornersEdge, 0.2),
            (TrainingUnit.Distanzschuesse, t.LongShots, 0.2),
        };
        foreach (var (unit, level, _) in list.Where(x => x.Level < 90).OrderByDescending(x => x.Weight * (100 - x.Level)).Take(4))
            yield return new PlannedUnit(unit, Loc.F(level < TacticAdvisor.MinTrained ? "Unit_TacticLow" : "Unit_TacticKeep", level));
    }

    /// <summary>The team's weakest skills (team focus) as units with a matching name.</summary>
    private static IEnumerable<PlannedUnit> SkillNeeds(WeekInput input)
    {
        if (input.Focus is null) yield break;
        var seen = new HashSet<TrainingUnit>();
        foreach (var f in input.Focus)
        {
            var unit = UnitFor(f.Skill);
            if (seen.Add(unit))
                yield return new PlannedUnit(unit, Loc.F("Unit_Skill", f.Skill.Text()));
        }
    }

    /// <summary>The unit whose name matches a skill; everything else is trained by "Individuelle Fähigkeiten".</summary>
    public static TrainingUnit UnitFor(Skill s) => s switch
    {
        Skill.Kopfball => TrainingUnit.Kopfbaelle,
        Skill.Zweikampf or Skill.Ballgewinne => TrainingUnit.Zweikaempfe,
        Skill.Flanken => TrainingUnit.Flanken,
        Skill.Dribbling => TrainingUnit.Dribbling,
        Skill.Technik => TrainingUnit.Technik,
        Skill.KurzePaesse or Skill.LangePaesse => TrainingUnit.Paesse,
        Skill.Schusstechnik or Skill.Schusskraft or Skill.Torriecher or Skill.AlleinGegenTorwart or Skill.Volleys => TrainingUnit.Torabschluesse,
        Skill.Schnelligkeit or Skill.Antritt => TrainingUnit.Sprints,
        Skill.Ausdauer => TrainingUnit.Ausdauerlauf,
        _ => TrainingUnit.IndividuelleFaehigkeiten,
    };

    /// <summary>
    /// At most <see cref="MaxGroups"/> groups, by priority: rebuild, regeneration, condition, skills.
    /// A player is in one group only (the first that wants him).
    /// </summary>
    private static List<PlanGroup> Groups(WeekInput input, List<Player> starters, List<Player> reserves, Func<Player, double> forecast)
    {
        var today = input.Today;
        var groups = new List<PlanGroup>();
        var taken = new HashSet<uint>();

        void Add(GroupKind kind, IEnumerable<Player> candidates, string reason)
        {
            if (groups.Count >= MaxGroups) return;
            var players = candidates.Where(p => !taken.Contains(p.Id)).ToList();
            if (players.Count == 0) return;
            taken.UnionWith(players.Select(p => p.Id));
            groups.Add(new PlanGroup(kind, players, reason, GroupIntensity(kind, players)));
        }

        // back from an injury within the last week, or coming back within the next one
        Add(GroupKind.Rebuild, input.Squad.Where(p => p.InjuredUntil is { } u && u >= today.AddDays(-7) && u < today.AddDays(7))
            .OrderBy(p => p.InjuredUntil), Loc.T("Group_Rebuild"));

        // by the forecast for the match day: who is tired now only from training or from the last match recovers anyway
        Add(GroupKind.Regeneration, starters.Concat(reserves).Where(p => forecast(p) < RegenerationFreshness).OrderBy(forecast),
            Loc.F("Group_Regen", RegenerationFreshness));

        Add(GroupKind.Condition, reserves.Where(p => p.Condition < LowCondition && p.MainPosition != Position.TW).OrderBy(p => p.Condition),
            Loc.F("Group_Condition", LowCondition));

        if (input.Goals is { } goals)
            Add(GroupKind.Skills, input.Squad.Where(p => goals.TryGetValue(p.Id, out var g) && g.Progress is >= NearGoal and < 100 && !p.IsInjured(today))
                .OrderByDescending(p => goals[p.Id].Progress), Loc.F("Group_Skills", NearGoal));
        return groups;
    }

    /// <summary>
    /// Rebuild and regeneration train gently (1); condition and skills groups train hard (3),
    /// eased to 2 when one of them is below <see cref="HardWeekFreshness"/> % freshness.
    /// </summary>
    public static int GroupIntensity(GroupKind kind, IReadOnlyList<Player> players) => kind switch
    {
        GroupKind.Rebuild or GroupKind.Regeneration => 1,
        _ => players.Any(p => p.Freshness < HardWeekFreshness) ? 2 : 3,
    };

    private static List<string> Hints(WeekInput input, List<DateOnly> matches, double fresh)
    {
        var hints = new List<string>();
        for (var i = 1; i < matches.Count && matches[i] <= WeekStart(input.Today).AddDays(13); i++)
            if (matches[i].DayNumber - matches[i - 1].DayNumber <= EnglishWeekGap)
            {
                hints.Add(Loc.F("Hint_EnglishWeek", matches[i - 1], matches[i]));
                break;
            }
        if (matches.Count == 0) hints.Add(Loc.T("Hint_NoMatch"));
        if (input.Philosophy is { } ph && input.Tactics is { } t && ph >= 0 && ph < t.PhilosophyLevels.Count
            && t.PhilosophyLevels[ph] < 90)
            hints.Add(Loc.F("Hint_PhilosophyTraining", GameTerms.Philosophy(ph), t.PhilosophyLevels[ph]));
        if (input.Goals is { } goals)
        {
            var best = input.Squad.Where(p => goals.TryGetValue(p.Id, out var g) && g.Progress < 100 && !p.IsInjured(input.Today))
                .MaxBy(p => goals[p.Id].Progress);
            if (best is not null && goals[best.Id].Progress >= 50)
                hints.Add(Loc.F("Hint_Boost", best.Name, goals[best.Id].Skill.Text(), goals[best.Id].Progress));
        }
        hints.Add(Loc.T("Hint_Freshness"));
        hints.Add(Loc.T("Hint_Intensity"));
        return hints;
    }

    /// <summary>Game text key (after <c>ID_TRE_</c>) and German/English fallback of a unit.</summary>
    public static (string Key, string De, string En) UnitKey(TrainingUnit u) => u switch
    {
        TrainingUnit.AktiveErholung => ("AKTIVE_ERHOLUNG", "Aktive Erholung", "Active recuperation"),
        TrainingUnit.Auslaufen => ("AUSLAUFEN", "Auslaufen", "Warm-down"),
        TrainingUnit.Gymnastik => ("GYMNASTIK_STABILISATION", "Gymnastik/Stabilisation", "Gymnastics/stabilisation"),
        TrainingUnit.Ausdauerlauf => ("AUSDAUERLAUF", "Ausdauerlauf", "Endurance run"),
        TrainingUnit.Hiit => ("HIIT", "HIIT", "HIIT"),
        TrainingUnit.Sprints => ("SPRINTS", "Sprints", "Sprints"),
        TrainingUnit.VideoNaechsterGegner => ("VIDEOANLYSE_NAECHSTER_SPIEL", "Videoanalyse nächster Gegner", "Video analysis of next opponent"),
        TrainingUnit.Pressing => ("PRESSING", "Pressing", "Pressing"),
        TrainingUnit.Gegenpressing => ("GEGENPRESSING", "Gegenpressing", "Counter-pressing"),
        TrainingUnit.KonterPass => ("KONTER_MIT_PASSSPIEL", "Konter mit Passspiel", "Counter-att. with direct passing"),
        TrainingUnit.Abseitsfalle => ("ABSEITSFALLEN", "Abseitsfalle", "Offside trap"),
        TrainingUnit.Freistoesse => ("FREISTOESSE_5_VARIANTEN", "Freistöße", "Free kicks"),
        TrainingUnit.EckenKurz => ("ECKEN_KURZ", "Ecken kurz", "Short corners"),
        TrainingUnit.EckenStrafraum => ("ECKEN_STRAFRAUM", "Ecken Strafraum", "Corners into the box"),
        TrainingUnit.EckenRueckraum => ("ECKEN_RUECKRAUM", "Ecken Rückraum", "Corners front of the box"),
        TrainingUnit.FlacheHereingaben => ("FLACHE_HEREINGABEN", "Flache Hereingaben", "Low crosses"),
        TrainingUnit.Flanken => ("FLANKEN", "Flanken", "Crosses"),
        TrainingUnit.AngriffeMitte => ("ANGRIFFE_DURCH_DIE_MITTE", "Angriffe durch die Mitte", "Attacks d. the centre"),
        TrainingUnit.AngriffeAussen => ("ANGRIFFE_UEBER_AUSSEN", "Angriffe über Außen", "Wing attacks"),
        TrainingUnit.UeberUnterzahl => ("UEBER_UND_UNTERZAHL", "Über- und Unterzahl", "One man up/down"),
        TrainingUnit.Distanzschuesse => ("DISTANZSCHUESSE", "Distanzschüsse", "Distance shots"),
        TrainingUnit.Dribbling => ("DRIBBLING", "Dribbling", "Dribbling"),
        TrainingUnit.Kopfbaelle => ("KOPFBAELLE", "Kopfbälle", "Headers"),
        TrainingUnit.Zweikaempfe => ("ZWEIKAEMPFE", "Zweikämpfe", "Tackles"),
        TrainingUnit.Paesse => ("PAESSE", "Pässe", "Passing"),
        TrainingUnit.Technik => ("TECHNIK", "Technik", "Technique"),
        TrainingUnit.Torabschluesse => ("TORABSCHLUESSE", "Torabschlüsse", "Finishings"),
        TrainingUnit.Einwuerfe => ("EINWUERFE", "Einwürfe", "Throw-ins"),
        TrainingUnit.Elfmeter => ("ELFMETER", "Elfmeter", "Penalty kick"),
        _ => ("INDIVIDUELLE_FAEHIGKEIT", "Individuelle Fähigkeiten", "Individual skills"),
    };
}
