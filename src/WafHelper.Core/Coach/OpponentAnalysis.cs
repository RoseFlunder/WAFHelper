using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

/// <summary>Own average value against the opponent's in one duel (e.g. own attack vs. their defence).</summary>
public sealed record LineDuel(string Key, double Own, double Opponent)
{
    public double Difference => Own - Opponent;
}

/// <summary>An opponent player in the expected lineup at his pitch position.</summary>
/// <param name="Strength">Strength on the position as the game's lineup screen shows it (no form, fitness, satisfaction).</param>
public sealed record OpponentPlayer(Position Position, Player Player, PositionRating Rating, int Across, int Depth, double Strength);

/// <summary>
/// Everything known about the next match that the coach logic can use: the opponent's expected lineup (rated like
/// our own players), duels by part of the team, the opponent's tactical profile and the own team's training state.
/// </summary>
public sealed class OpponentAnalysis
{
    public const string DuelTotal = "Opp_Cmp_Total", DuelAttack = "Opp_Cmp_Attack", DuelMidfield = "Opp_Cmp_Midfield",
        DuelDefence = "Opp_Cmp_Defence", DuelKeeper = "Opp_Cmp_Keeper";

    public required Fixture Match { get; init; }
    /// <summary>The own match after this one (null when the save has none).</summary>
    public Fixture? FollowingMatch { get; init; }
    /// <summary>
    /// The following match comes within <see cref="WeeklyPlanAdvisor.EnglishWeekGap"/> days (English week):
    /// freshness lost in this match is not back by then.
    /// </summary>
    public bool IsCongested => FollowingMatch is { } f && f.Date.DayNumber - Match.Date.DayNumber <= WeeklyPlanAdvisor.EnglishWeekGap;
    public int? DaysToFollowingMatch => FollowingMatch is { } f ? f.Date.DayNumber - Match.Date.DayNumber : null;
    public required uint Opponent { get; init; }
    public required string OpponentName { get; init; }
    public bool IsHome { get; init; }
    public IReadOnlyList<OpponentPlayer> Lineup { get; init; } = [];
    public string Formation { get; init; } = "";
    public double OpponentAverage { get; init; }
    /// <summary>Own recommended XI against the opponent's XI; empty when either side is unknown.</summary>
    public IReadOnlyList<LineDuel> Duels { get; init; } = [];
    public TacticalProfile? OpponentTactics { get; init; }
    /// <summary>Own team's training state (pressing, philosophies, …) from its team record.</summary>
    public TacticalProfile? OwnTactics { get; init; }

    public LineDuel? Duel(string key) => Duels.FirstOrDefault(d => d.Key == key);

    /// <summary>Opponent's average value of its full-backs/wide defenders (left, right) and its central defenders.</summary>
    public (double Left, double Right, double Centre)? DefenceShape
    {
        get
        {
            var def = Lineup.Where(p => p.Position.LineOf() == Line.Abwehr).ToList();
            var left = def.Where(p => p.Across < 300).Select(p => p.Rating.Value).ToList();
            var right = def.Where(p => p.Across > 700).Select(p => p.Rating.Value).ToList();
            var centre = def.Where(p => p.Across is >= 300 and <= 700).Select(p => p.Rating.Value).ToList();
            if (centre.Count == 0 || (left.Count == 0 && right.Count == 0)) return null;
            return (left.DefaultIfEmpty(double.NaN).Average(), right.DefaultIfEmpty(double.NaN).Average(), centre.Average());
        }
    }

    /// <summary>The opponent's most dangerous outfield player (highest match-day value).</summary>
    public OpponentPlayer? KeyPlayer =>
        Lineup.Where(p => p.Position != Position.TW).OrderByDescending(p => p.Rating.Value).FirstOrDefault();

    /// <summary>Builds the analysis for the next match on or after <paramref name="today"/>; null without a known fixture.</summary>
    public static OpponentAnalysis? Build(SaveGame save, DateOnly today, PlayerEvaluator evaluator, LineupProposal? own)
    {
        if (save.OwnTeam == 0 || save.NextMatch(today) is not { } match) return null;
        var team = match.Opponent(save.OwnTeam);
        var following = save.NextMatch(match.Date.AddDays(1));
        save.TeamSheets.TryGetValue(save.OwnTeam, out var ownSheet);
        if (!save.TeamSheets.TryGetValue(team, out var sheet))
            return new OpponentAnalysis
            {
                Match = match, FollowingMatch = following, Opponent = team, OpponentName = save.Clubs.TeamName(team),
                IsHome = match.IsHome(save.OwnTeam), OwnTactics = ownSheet?.Tactics,
            };

        var lineup = new List<OpponentPlayer>();
        for (var i = 0; i < sheet.Lineup.Count && i < sheet.LineupPositions.Count; i++)
        {
            if (!save.Players.TryGetValue(sheet.Lineup[i], out var p)) continue;
            var (across, depth) = sheet.LineupPositions[i];
            var pos = PitchZones.PositionAt(across, depth);
            lineup.Add(new OpponentPlayer(pos, p, evaluator.Rate(p, pos), across, depth, evaluator.StrengthOn(p, pos)));
        }
        var oppAvg = lineup.Count > 0 ? lineup.Average(x => x.Rating.Value) : 0;

        return new OpponentAnalysis
        {
            Match = match,
            FollowingMatch = following,
            Opponent = team,
            OpponentName = save.Clubs.TeamName(team),
            IsHome = match.IsHome(save.OwnTeam),
            Lineup = lineup.OrderBy(x => x.Position).ToList(),
            Formation = PitchZones.FormationName(sheet.LineupPositions.Skip(1)),
            OpponentAverage = oppAvg,
            Duels = own is not null && lineup.Count == 11 ? CompareLines(own, lineup, oppAvg) : [],
            OpponentTactics = sheet.Tactics,
            OwnTactics = ownSheet?.Tactics,
        };
    }

    private static List<LineDuel> CompareLines(LineupProposal own, List<OpponentPlayer> opp, double oppAvg)
    {
        double Avg(IEnumerable<double> v) => v.DefaultIfEmpty(0).Average();
        double OwnLine(Line l) => Avg(own.StartingEleven.Where(a => a.Slot.Position.LineOf() == l).Select(a => a.Rating.Value));
        double OppLine(Line l) => Avg(opp.Where(x => x.Position.LineOf() == l).Select(x => x.Rating.Value));

        var duels = new List<LineDuel> { new(DuelTotal, own.StartingEleven.Average(a => a.Rating.Value), oppAvg) };
        foreach (var (key, mine, theirs) in new[]
                 {
                     (DuelAttack, Line.Angriff, Line.Abwehr),
                     (DuelMidfield, Line.Mittelfeld, Line.Mittelfeld),
                     (DuelDefence, Line.Abwehr, Line.Angriff),
                     (DuelKeeper, Line.Tor, Line.Tor),
                 })
        {
            var a = OwnLine(mine);
            var b = OppLine(theirs);
            if (a > 0 && b > 0) duels.Add(new LineDuel(key, a, b));
        }
        return duels;
    }
}
