using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

/// <summary>Positions that cover the same role in the squad (backup planning).</summary>
public enum RoleGroup { TW, IV, LAV, RAV, DM, ZM, LM, RM, OM, ST }

public enum DepthStatus { Ok, Expiring, WeakStarter, NoBackup }

/// <summary>Starters and backup of one role in the recommended formation.</summary>
public sealed record PositionDepth(
    RoleGroup Group,
    Position Position,
    IReadOnlyList<(Player Player, double Strength)> Starters,
    (Player Player, double Strength)? Backup,
    double StarterStrength,
    DepthStatus Status,
    string Text)
{
    /// <summary>Strength a backup needs to be a real option (starter − 1.5).</summary>
    public double BackupThreshold => StarterStrength - SquadPlanner.BackupGap;

    public int Priority => Status switch { DepthStatus.NoBackup => 3, DepthStatus.WeakStarter => 2, DepthStatus.Expiring => 1, _ => 0 };
}

public enum YouthAdvice { PromoteNow, PromoteReady, LastYearSign, LastYearRelease, Develop, NoPerspective, Watch }

/// <summary>A player of the own second team or youth with what to do with him.</summary>
public sealed record YouthProspect(Player Player, SquadTeam Team, Position Position, double Strength, double Peak,
    bool LastU19Year, YouthAdvice Advice, string Text, IReadOnlyList<string> Notes);

public enum Willingness { High, Medium }

/// <summary>A player on the market for one of our needs.</summary>
public sealed record TransferTarget(
    Player Player,
    Position Position,
    double Strength,
    double Peak,
    string ClubName,
    Contract? Contract,
    double? MarketValue,
    double SalaryAsk,
    double Fee,
    bool FreeInSummer,
    Willingness Willingness,
    string WillingnessReason,
    PlayerType Type,
    IReadOnlyList<string> Notes,
    double Score);

public sealed record ScoutingNeed(PositionDepth Need, string Brief, IReadOnlyList<TransferTarget> Targets);

public enum ContractAction { ExtendEarly, Extend, ExtendShort, Keep, LetExpire, TransferList }

public sealed record ContractAdvice(Player Player, Contract? Contract, ContractAction Action, string Text, IReadOnlyList<string> Notes);

public sealed record SquadPlan(
    IReadOnlyList<PositionDepth> Depth,
    IReadOnlyList<YouthProspect> Youth,
    IReadOnlyList<ScoutingNeed> Scouting,
    IReadOnlyList<ContractAdvice> Contracts,
    IReadOnlyList<string> Summary);

/// <summary>Money and transfer limits for the market search.</summary>
/// <param name="CoachLanguages">Languages the manager speaks (<c>ID_SPRACHEN_n</c>); null = Deutsch.</param>
public sealed record PlannerOptions(double TransferBudget, double MaxSalary, int TargetsPerNeed = 5, int MaxNeeds = 5,
    IReadOnlyCollection<int>? CoachLanguages = null);

/// <summary>
/// Kaderplaner: depth per role in the recommended formation, the own second team and U19 as the first source, then
/// attainable players on the market, and what to do with the running contracts.
/// <para>Rules from the guide: development is faster the younger (3 % per year under 25) and the more talented the
/// player; from 30 a level is lost every 1–3 years ("nur kurzfristig verlängern"); market value falls in the last
/// contract year; extend improving players early ("nach einem Stufenaufstieg wird es deutlich teurer"); at least one
/// player of every type on the pitch, two are optimal; team spirit −1 for Geselligkeit, Verträglichkeit or
/// Verhandlungen = 0 and for difficult players; transfer windows 1.7.–31.8. and 1.1.–31.1.; U19 = 18 on 30 June.</para>
/// <para>Heuristics (not from the game): backup = within 1.5 of the weaker starter; the peak level estimate; the
/// willingness to move (club strength, playing time, contract end, satisfaction).</para>
/// </summary>
public sealed class SquadPlanner(PlayerEvaluator evaluator)
{
    public const double BackupGap = 1.5;
    /// <summary>A starter this far below the eleven's average is a weak spot.</summary>
    public const double WeakStarterGap = 0.8;
    private const int ClubCoreSize = 14;

    private static readonly (RoleGroup Group, Position[] Positions)[] Groups =
    [
        (RoleGroup.TW, [Position.TW]),
        (RoleGroup.IV, [Position.IV, Position.LI]),
        (RoleGroup.LAV, [Position.LAV]),
        (RoleGroup.RAV, [Position.RAV]),
        (RoleGroup.DM, [Position.DM]),
        (RoleGroup.ZM, [Position.ZM]),
        (RoleGroup.LM, [Position.LM, Position.LA]),
        (RoleGroup.RM, [Position.RM, Position.RA]),
        (RoleGroup.OM, [Position.OM]),
        (RoleGroup.ST, [Position.ST, Position.HS]),
    ];

    public static RoleGroup GroupOf(Position p) => Groups.First(g => g.Positions.Contains(p)).Group;

    private static Position[] PositionsOf(RoleGroup g) => Groups.First(x => x.Group == g).Positions;

    /// <summary>Last day of the running season (30 June).</summary>
    public static DateOnly SeasonEnd(DateOnly today) => new(today.Month >= 7 ? today.Year + 1 : today.Year, 6, 30);

    /// <summary>U19 players who are too old for the U19 next season (born in the year they turn 19 after this season).</summary>
    public static bool IsLastU19Year(Player p, DateOnly today) =>
        p.BirthDate is { } b && b.Year <= SeasonEnd(today).Year - 19;

    /// <summary>
    /// Estimated peak level (heuristic): growth until 26, faster with talent; a higher career best is regained cheaply
    /// (30 % of the points) while the player is young; no growth from 30.
    /// </summary>
    public static double PeakLevel(Player p, DateOnly today)
    {
        var age = p.Age(today) ?? 25;
        double level = p.Level;
        if (p.MaxLevel > p.Level && age <= 28) level = p.MaxLevel;
        if (age >= 30) return level;
        var talent = p.Talent is >= 0 and <= 5 ? p.Talent : 0;
        double[] perYear = [0.2, 0.3, 0.4, 0.55, 0.7, 0.85];
        var years = Math.Max(0, 26 - age);
        var growth = years * perYear[talent] + (age < 28 ? 0.1 * talent : 0);
        return Math.Min(20, level + growth);
    }

    /// <summary>Character and fitness remarks (guide: team spirit −1 for a trait at 0; injury proneness from the profile).</summary>
    public static IReadOnlyList<string> CharacterNotes(Player p)
    {
        var notes = new List<string>();
        var zero = new List<string>();
        if (p.Character[2] == 0) zero.Add(GameTerms.Trait(2));
        if (p.Character[3] == 0) zero.Add(GameTerms.Trait(3));
        if (p.Character[5] == 0) zero.Add(GameTerms.Trait(5));
        if (zero.Count >= 2) notes.Add(Loc.F("Plan_Difficult", string.Join(", ", zero)));
        else if (zero.Count == 1) notes.Add(Loc.F("Plan_TraitZero", zero[0]));
        if (p.InjuryProneness >= 3) notes.Add(Loc.F("Plan_Injury", GameTerms.InjuryProneness(p.InjuryProneness)));
        return notes;
    }

    private int _clubLanguage = CountryLanguages.German;
    private IReadOnlyCollection<int> _coachLanguages = [CountryLanguages.German];

    /// <summary>Language situation of <paramref name="p"/> in <paramref name="squad"/> (club language, coach languages).</summary>
    private LanguageAssessment Language(Player p, IReadOnlyCollection<Player> squad) =>
        CountryLanguages.Assess(p, squad, _clubLanguage, _coachLanguages);

    private static double CharacterPenalty(Player p) =>
        0.3 * new[] { p.Character[2], p.Character[3], p.Character[5] }.Count(v => v == 0)
        + (p.InjuryProneness switch { 4 => 0.6, 3 => 0.3, _ => 0 });

    public SquadPlan Plan(SaveGame save, LineupProposal proposal, DateOnly today, SalaryMarket? market, PlannerOptions options)
    {
        var squad = save.Squad;
        var seasonEnd = SeasonEnd(today);
        _clubLanguage = CountryLanguages.ClubLanguage(squad);
        _coachLanguages = options.CoachLanguages ?? [CountryLanguages.German];
        var depth = AnalyseDepth(save, proposal, today, seasonEnd);
        var youth = AnalyseYouth(save, depth, today);
        var contracts = AdviseContracts(save, depth, proposal, today, seasonEnd, market);

        // a need solved by a youth player ready now drops out of the market search
        var solvedInternally = youth.Where(y => y.Advice == YouthAdvice.PromoteNow).Select(y => GroupOf(y.Position)).ToHashSet();
        var needs = depth.Where(d => d.Priority > 0 && !(d.Status == DepthStatus.NoBackup && solvedInternally.Contains(d.Group)))
            .OrderByDescending(d => d.Priority).ThenBy(d => d.StarterStrength).Take(options.MaxNeeds).ToList();
        var scouting = market is null ? [] : Scout(save, proposal, needs, today, seasonEnd, market, options);

        var summary = new List<string>();
        var missing = Enum.GetValues<PlayerType>().Where(t => proposal.TypeCounts.GetValueOrDefault(t) < 2).ToList();
        if (missing.Count > 0)
            summary.Add(Loc.F("Plan_TypesShort", string.Join(", ", missing.Select(t => $"{t.Text()} ({proposal.TypeCounts.GetValueOrDefault(t)})"))));
        var lonely = squad.Select(p => (p, l: Language(p, squad))).Where(x => x.l.IsProblem).ToList();
        summary.Add(lonely.Count == 0
            ? Loc.F("Plan_LanguageOk", GameTerms.Language(_clubLanguage))
            : Loc.F("Plan_LanguageIssues", string.Join(", ", lonely.Select(x => $"{x.p.ShortName} ({GameTerms.Language(x.l.Language)})"))));
        summary.Add(TransferWindow(today));
        if (squad.Count > 0)
        {
            var salaries = squad.Select(p => save.Contracts.GetValueOrDefault(p.Id)?.Salary ?? 0).Where(s => s > 0).Order().ToList();
            if (salaries.Count > 0)
                summary.Add(Loc.F("Plan_SalaryStructure", Money(salaries[^1]), Money(salaries[salaries.Count / 2]), Money(options.MaxSalary), Money(options.TransferBudget)));
        }
        return new SquadPlan(depth, youth, scouting, contracts, summary);
    }

    // ------------------------------------------------------------------ depth
    private List<PositionDepth> AnalyseDepth(SaveGame save, LineupProposal proposal, DateOnly today, DateOnly seasonEnd)
    {
        var starters = proposal.StartingEleven.ToDictionary(a => a.Player.Id);
        var xi = proposal.StartingEleven.Select(a => evaluator.StrengthOn(a.Player, a.Slot.Position)).ToList();
        var average = xi.Count > 0 ? xi.Average() : 0;
        var groups = proposal.StartingEleven.GroupBy(a => GroupOf(a.Slot.Position)).ToDictionary(g => g.Key, g => g.ToList());
        var others = save.Squad.Where(p => !starters.ContainsKey(p.Id) && !p.IsInjured(today.AddDays(60))).ToList();
        var used = new HashSet<uint>();
        var result = new List<PositionDepth>();

        // scarce roles first: few non-starters can play them
        var order = groups.Keys.OrderBy(g => others.Count(p => PositionsOf(g).Any(p.CanPlay))).ToList();
        foreach (var g in order)
        {
            var slots = groups[g];
            var pos = slots.GroupBy(s => s.Slot.Position).MaxBy(x => x.Count())!.Key;
            var st = slots.Select(s => (s.Player, Strength: evaluator.StrengthOn(s.Player, s.Slot.Position))).ToList();
            var starterStrength = st.Min(s => s.Strength);
            var best = others.Where(p => !used.Contains(p.Id))
                .Select(p => (Player: p, Strength: evaluator.StrengthOn(p, pos)))
                .OrderByDescending(x => x.Strength).FirstOrDefault();
            var backup = best.Player is not null && best.Strength >= starterStrength - BackupGap ? best : default;
            (Player, double)? bk = backup.Player is null ? null : backup;
            if (bk is not null) used.Add(backup.Player!.Id);

            bool Leaving(Player p) => save.Contracts.GetValueOrDefault(p.Id) is { } c && c.End <= seasonEnd && (p.Age(today) ?? 0) >= 31;
            var status = bk is null ? DepthStatus.NoBackup
                : starterStrength < average - WeakStarterGap ? DepthStatus.WeakStarter
                : st.Any(s => Leaving(s.Player)) || Leaving(backup.Player!) ? DepthStatus.Expiring
                : DepthStatus.Ok;
            var text = status switch
            {
                DepthStatus.NoBackup => Loc.F("Depth_NoBackup", starterStrength - BackupGap)
                                        + (best.Player is { } fallback ? Loc.F("Depth_Fallback", fallback.ShortName, best.Strength) : ""),
                DepthStatus.WeakStarter => Loc.F("Depth_WeakStarter", starterStrength, average),
                DepthStatus.Expiring => Loc.F("Depth_Expiring", string.Join(", ", st.Select(s => s.Player).Append(backup.Player!).Where(Leaving).Select(p => p.ShortName))),
                _ => Loc.T("Depth_Ok"),
            };
            result.Add(new PositionDepth(g, pos, st, bk, starterStrength, status, text));
        }
        return result.OrderBy(d => d.Group).ToList();
    }

    // ------------------------------------------------------------------ own youth
    private List<YouthProspect> AnalyseYouth(SaveGame save, IReadOnlyList<PositionDepth> depth, DateOnly today)
    {
        var result = new List<YouthProspect>();
        if (save.Roster.IsEmpty || save.OwnClub == 0) return result;
        var average = depth.Count > 0 ? depth.Average(d => d.StarterStrength) : 0;
        foreach (var team in new[] { SquadTeam.Second, SquadTeam.U19, SquadTeam.U17 })
            foreach (var id in save.Roster.Members(save.OwnClub, team))
            {
                if (!save.Players.TryGetValue(id, out var p)) continue;
                // best role: the one where he is closest to a real backup
                // he helps where he beats both the backup threshold and the current backup
                static double Bar(PositionDepth d) => Math.Max(d.BackupThreshold, d.Backup?.Strength ?? 0);
                var options = depth.Select(d => (d, s: evaluator.StrengthOn(p, d.Position))).ToList();
                if (options.Count == 0) continue;
                var (best, strength) = options.MaxBy(o => o.s - Bar(o.d));
                var mainDepth = depth.FirstOrDefault(d => PositionsOf(d.Group).Contains(p.MainPosition));
                var peak = PeakLevel(p, today);
                var last = team == SquadTeam.U19 && IsLastU19Year(p, today);
                var helps = strength >= Bar(best) && team != SquadTeam.U17;
                var position = helps ? best.Position : mainDepth?.Position ?? p.MainPosition;
                var age = p.Age(today) ?? 0;
                YouthAdvice advice;
                string text;
                if (helps && best.Status == DepthStatus.NoBackup)
                    (advice, text) = (YouthAdvice.PromoteNow, Loc.F("Youth_PromoteNow", best.Position.Text(), strength));
                else if (helps)
                    (advice, text) = (YouthAdvice.PromoteReady, Loc.F("Youth_PromoteReady", best.Position.Text(), strength, best.Backup?.Player.ShortName ?? "–"));
                else if (last && peak >= average - 0.5)
                    (advice, text) = (YouthAdvice.LastYearSign, Loc.F("Youth_LastYearSign", peak));
                else if (last)
                    (advice, text) = (YouthAdvice.LastYearRelease, Loc.F("Youth_LastYearRelease", peak));
                else if (peak >= average - 0.5)
                    (advice, text) = (YouthAdvice.Develop, Loc.F("Youth_Develop", peak));
                else if (team == SquadTeam.Second && age >= 23)
                    (advice, text) = (YouthAdvice.NoPerspective, Loc.F("Youth_NoPerspective", peak));
                else
                    (advice, text) = (YouthAdvice.Watch, Loc.F("Youth_Watch", peak));
                // the U17 only matters when someone stands out
                if (team == SquadTeam.U17 && peak < average) continue;
                var youthNotes = CharacterNotes(p).ToList();
                if (Language(p, save.Squad) is { IsProblem: true } yl) youthNotes.Add($"{GameTerms.Country(p.Nationality)}: {yl.Text}");
                result.Add(new YouthProspect(p, team, position, strength, peak, last, advice, text, youthNotes));
            }
        return result.OrderBy(y => y.Advice).ThenByDescending(y => y.Peak).ToList();
    }

    // ------------------------------------------------------------------ market
    private List<ScoutingNeed> Scout(SaveGame save, LineupProposal proposal, IReadOnlyList<PositionDepth> needs, DateOnly today,
        DateOnly seasonEnd, SalaryMarket market, PlannerOptions options)
    {
        var result = new List<ScoutingNeed>();
        if (needs.Count == 0) return result;
        var clubStrength = ClubStrengths(save);
        var own = clubStrength.GetValueOrDefault(save.OwnClub);
        var leagues = LeagueTable.Build(save, clubStrength);
        var ownCountry = save.TeamOf(save.OwnClub)?.Country ?? 0;
        var typeCount = proposal.TypeCounts;
        var picked = new HashSet<uint>();
        var squadAverageLevel = save.Squad.Count > 0 ? save.Squad.Average(p => p.Level) : 5;
        var squadSalaries = save.Squad.Select(p => save.Contracts.GetValueOrDefault(p.Id)?.Salary ?? 0).Where(s => s > 0).Order().ToList();
        var medianSalary = squadSalaries.Count > 0 ? squadSalaries[squadSalaries.Count / 2] : 0;
        var valueCap = Math.Max(options.TransferBudget,
            save.Squad.Select(p => save.MarketValues.TryGetValue(p.Id, out var x) ? x.Value : 0).DefaultIfEmpty(0).Max());

        foreach (var need in needs)
        {
            var positions = PositionsOf(need.Group);
            var upgrade = need.Status == DepthStatus.WeakStarter;
            var minStrength = upgrade ? need.StarterStrength + 0.4 : need.StarterStrength - 1.0;
            var candidates = new List<TransferTarget>();
            foreach (var p in save.Players.Values)
            {
                if (!positions.Contains(p.MainPosition) && !p.SecondaryPositions.Any(positions.Contains)) continue;
                var membership = save.Roster.Of(p.Id);
                if (membership is { } m && (m.Club == save.OwnClub || m.Team is SquadTeam.U19 or SquadTeam.U17)) continue;
                if (p.Age(today) is not ({ } age and >= 18 and <= 32)) continue;
                if (p.IsInjured(today.AddDays(30))) continue;
                var strength = evaluator.StrengthOn(p, need.Position);
                if (strength < minStrength) continue;

                var contract = save.AllContracts.TryGetValue(p.Id, out var cc) && cc.Contract.End >= today ? cc.Contract : null;
                // only players without a club are free agents (second-team players often have no contract record)
                var free = contract is null && membership is null;
                var salaryAsk = SalaryMarket.Round(Math.Max(contract?.Salary * 1.1 ?? 0, market.Fair(p, today)));
                if (salaryAsk > options.MaxSalary) continue;
                double? mv = save.MarketValues.TryGetValue(p.Id, out var v) ? v.Value : null;
                // a player worth more than our most valuable one won't come to us, however his contract runs
                if (mv > valueCap) continue;
                var freeInSummer = contract is { } c0 && c0.End <= seasonEnd;
                var fee = free || freeInSummer ? 0 : mv ?? market.Fair(p.Level) * 4;
                if (fee > options.TransferBudget) continue;

                var (will, reason) = Willing(save, p, membership, contract, free, freeInSummer, clubStrength, own, today);
                if (will is null) continue;

                var peak = PeakLevel(p, today);
                var type = PlayerTypeEstimator.Estimate(p);
                var language = Language(p, save.Squad);
                var team = membership is { } tm ? save.TeamOf(tm.Club, tm.Team) : null;
                var league = team is { League: not 0 } ? leagues.Describe(team.League) : null;
                var notes = new List<string>();
                if (league is not null) notes.Add(league);
                notes.Add($"{GameTerms.Country(p.Nationality)}: {language.Text}");
                // players from the own country's leagues are easier to scout and to judge; abroad needs a network
                var countryEffect = team is null || ownCountry == 0 ? 0 : team.Country == ownCountry ? 0.3 : -0.3;
                var typeBonus = 0.0;
                if (typeCount.GetValueOrDefault(type) == 0) { typeBonus = 0.5; notes.Add(Loc.F("Target_TypeMissing", type.Text())); }
                else if (typeCount.GetValueOrDefault(type) == 1) { typeBonus = 0.25; notes.Add(Loc.F("Target_TypeFew", type.Text())); }
                notes.AddRange(CharacterNotes(p));
                if (p.Talent is >= 2 and <= 5) notes.Add(GameTerms.Talent(p.Talent));

                var reference = upgrade ? need.StarterStrength : need.Backup?.Strength ?? need.BackupThreshold;
                // a backup only has to be good enough: more strength counts little, a salary above the median does
                var gain = upgrade ? strength - reference : Math.Min(strength - reference, 0.8);
                var overMedian = upgrade || medianSalary <= 0 ? 0 : Math.Max(0, salaryAsk - medianSalary) / medianSalary;
                var score = gain - overMedian
                            + (age <= 24 ? Math.Clamp(peak - p.Level, 0, 4) * 0.25 : 0)
                            - (age >= 30 ? (age - 29) * 0.2 : 0)
                            + typeBonus - CharacterPenalty(p) + language.ScoreEffect + countryEffect
                            - (options.TransferBudget > 0 ? fee / options.TransferBudget * 0.5 : 0)
                            - salaryAsk / Math.Max(options.MaxSalary, 1) * 0.3
                            - (will == Willingness.Medium ? 0.3 : 0)
                            - (p.Level > squadAverageLevel + 2 ? 0.5 : 0); // probably too ambitious for us
                var clubName = membership is { } mm
                    ? save.Clubs.TeamName((uint)mm.Club | (mm.Team == SquadTeam.Second ? 1u << 24 : 0))
                    : Loc.T("Target_NoClub");
                candidates.Add(new TransferTarget(p, need.Position, strength, peak, clubName, contract, mv, salaryAsk, fee,
                    freeInSummer, will.Value, reason, type, notes, score));
            }
            var top = candidates.Where(c => !picked.Contains(c.Player.Id)).OrderByDescending(c => c.Score).Take(options.TargetsPerNeed).ToList();
            foreach (var t in top) picked.Add(t.Player.Id);
            var brief = upgrade
                ? Loc.F("Scout_BriefUpgrade", need.Position.Text(), minStrength, Money(options.MaxSalary))
                : Loc.F("Scout_BriefBackup", need.Position.Text(), minStrength, Money(options.MaxSalary));
            result.Add(new ScoutingNeed(need, brief, top));
        }
        return result;
    }

    private static (Willingness?, string) Willing(SaveGame save, Player p, Membership? membership, Contract? contract, bool free,
        bool freeInSummer, IReadOnlyDictionary<int, (double Strength, double CoreLevel)> clubs, (double Strength, double CoreLevel) own,
        DateOnly today)
    {
        if (free) return (Willingness.High, Loc.T("Will_Free"));
        if (membership is not { } m) return (Willingness.Medium, Loc.T("Will_Unknown"));
        if (m.Team == SquadTeam.Second) return (Willingness.High, Loc.T("Will_SecondTeam"));
        var club = clubs.GetValueOrDefault(m.Club);
        if (club.Strength <= own.Strength + 0.3) return (Willingness.High, Loc.F("Will_StepUp", club.Strength, own.Strength));
        if (p.Level < club.CoreLevel) return (Willingness.Medium, Loc.F("Will_Bench", club.CoreLevel));
        if (p.Satisfaction <= Satisfaction.Unzufrieden) return (Willingness.Medium, Loc.F("Will_Unhappy", p.Satisfaction.Text()));
        if (freeInSummer) return (Willingness.Medium, Loc.T("Will_ContractEnds"));
        return (null, "");
    }

    /// <summary>Average level of every club's best 14 first-team players and the level a player needs to be among them.</summary>
    private static Dictionary<int, (double Strength, double CoreLevel)> ClubStrengths(SaveGame save)
    {
        var levels = new Dictionary<int, List<int>>();
        foreach (var (id, m) in save.Roster.ByPlayer)
        {
            if (m.Team != SquadTeam.First || !save.Players.TryGetValue(id, out var p)) continue;
            if (!levels.TryGetValue(m.Club, out var list)) levels[m.Club] = list = [];
            list.Add(p.Level);
        }
        return levels.ToDictionary(kv => kv.Key, kv =>
        {
            var top = kv.Value.OrderDescending().Take(ClubCoreSize).ToList();
            return (top.Average(), (double)top[Math.Min(10, top.Count - 1)]);
        });
    }

    // ------------------------------------------------------------------ contracts
    private List<ContractAdvice> AdviseContracts(SaveGame save, IReadOnlyList<PositionDepth> depth, LineupProposal proposal,
        DateOnly today, DateOnly seasonEnd, SalaryMarket? market)
    {
        var starters = proposal.StartingEleven.Select(a => a.Player.Id).ToHashSet();
        var backups = depth.Where(d => d.Backup is not null).Select(d => d.Backup!.Value.Player.Id).ToHashSet();
        var result = new List<ContractAdvice>();
        foreach (var p in save.Squad)
        {
            var c = save.Contracts.GetValueOrDefault(p.Id);
            var age = p.Age(today) ?? 25;
            var peak = PeakLevel(p, today);
            var improving = age <= 24 && peak >= p.Level + 1;
            var starter = starters.Contains(p.Id);
            var backup = backups.Contains(p.Id);
            var pay = market?.Assess(p, c, today);
            var mv = save.MarketValues.TryGetValue(p.Id, out var v) ? v.Value : (double?)null;
            var mvText = mv is { } m ? Money(m) : "?";
            ContractAction action;
            string text;
            if (c is null) { action = ContractAction.Keep; text = Loc.T("Contract_NoData"); }
            else if (c.End <= seasonEnd)
            {
                var weakSpot = depth.Any(d => d.Status == DepthStatus.WeakStarter && d.Starters.Any(s => s.Player.Id == p.Id));
                if (improving || (starter || backup) && age <= 29)
                    (action, text) = (ContractAction.Extend, Loc.F("Contract_Extend", pay?.Low ?? 0, pay?.High ?? 0) + DemandNote(p, market, today));
                else if (starter && weakSpot)
                    (action, text) = (ContractAction.LetExpire, Loc.F("Contract_LetExpireWeak", mvText));
                else if (starter || backup && age <= 32)
                    (action, text) = (ContractAction.ExtendShort, Loc.F("Contract_ExtendShort", age, pay?.Low ?? 0, pay?.High ?? 0) + DemandNote(p, market, today));
                else
                    (action, text) = (ContractAction.LetExpire, Loc.F("Contract_LetExpire", mvText));
            }
            else if (c.End <= seasonEnd.AddYears(1) && improving)
                (action, text) = (ContractAction.ExtendEarly, Loc.T("Contract_ExtendEarly"));
            else if (!starter && !backup && (age >= 27 || peak < (depth.Count > 0 ? depth.Average(d => d.BackupThreshold) : 0)))
                (action, text) = (ContractAction.TransferList, Loc.F("Contract_TransferListSurplus", mvText, Money(c.Salary)));
            else if (!starter && age >= 30 && pay?.Verdict is PayVerdict.Overpaid or PayVerdict.StronglyOverpaid
                     || !starter && age >= 31 && c.End > seasonEnd.AddYears(1))
                (action, text) = (ContractAction.TransferList, Loc.F("Contract_TransferListVeteran", mvText, Money(c.Salary)));
            else
                (action, text) = (ContractAction.Keep, Loc.F("Contract_Keep", c.End));
            var notes = CharacterNotes(p).ToList();
            if (Language(p, save.Squad) is { IsProblem: true } cl) notes.Add($"{GameTerms.Country(p.Nationality)}: {cl.Text}");
            if (pay is { Verdict: PayVerdict.StronglyUnderpaid or PayVerdict.Underpaid }) notes.Add(pay.Text);
            result.Add(new ContractAdvice(p, c, action, text, notes));
        }
        return result.OrderBy(a => a.Action switch
        {
            ContractAction.Extend => 0, ContractAction.ExtendShort => 1, ContractAction.LetExpire => 2,
            ContractAction.ExtendEarly => 3, ContractAction.TransferList => 4, _ => 5,
        }).ThenBy(a => a.Contract?.End ?? DateOnly.MaxValue).ToList();
    }

    /// <summary>" · fordert zum Start ≈ 160.000 €" (estimate, see <see cref="SalaryMarket.ExpectedDemand"/>).</summary>
    private static string DemandNote(Player p, SalaryMarket? market, DateOnly today) =>
        market is null ? "" : Loc.F("Contract_DemandShort", Money(market.ExpectedDemand(p, today)));

    // ------------------------------------------------------------------ helpers
    /// <summary>Next transfer window (1.7.–31.8., 1.1.–31.1.).</summary>
    public static string TransferWindow(DateOnly today) => today.Month switch
    {
        7 or 8 => Loc.F("Plan_WindowOpen", new DateOnly(today.Year, 8, 31)),
        1 => Loc.F("Plan_WindowOpen", new DateOnly(today.Year, 1, 31)),
        >= 9 => Loc.F("Plan_WindowNext", new DateOnly(today.Year + 1, 1, 1)),
        _ => Loc.F("Plan_WindowNext", new DateOnly(today.Year, 7, 1)),
    };

    /// <summary>"1,2 Mio €" / "440.000 €" like the game.</summary>
    public static string Money(double v) => v >= 1_000_000
        ? Loc.F("Money_Mio", Math.Round(v / 100_000) / 10)
        : Loc.F("Money", Math.Round(v / 1_000) * 1_000);
}
