using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public sealed record SlotAssignment(FormationSlot Slot, Player Player, PositionRating Rating, PlayerType Type);

public sealed record BenchPick(Player Player, Position CoversPosition, PositionRating Rating, string Reason, PlayerType Type);

public sealed record LineupProposal(
    Formation Formation,
    IReadOnlyList<SlotAssignment> StartingEleven,
    IReadOnlyList<BenchPick> Bench,
    double TotalValue,
    IReadOnlyDictionary<PlayerType, int> TypeCounts,
    IReadOnlyList<string> Notes)
{
    public double AverageValue => StartingEleven.Count == 0 ? 0 : TotalValue / StartingEleven.Count;
    public IEnumerable<PlayerType> MissingTypes => Enum.GetValues<PlayerType>().Where(t => TypeCounts.GetValueOrDefault(t) == 0);
}

/// <summary>How readily the planner starts unhappy players (user setting).</summary>
public enum RotationMode { Off, Balanced, Generous }

/// <summary>
/// How much strength the starting eleven may give up to let players who need minutes start, and in how many swaps.
/// Playing is what lifts a player's mood (game: "hat nicht gespielt", "zu wenige Minuten"), so a weak opponent is the
/// time to give them a start; against a stronger one they only get a bench spot.
/// </summary>
public sealed record RotationPolicy(double Budget, int MaxSwaps)
{
    public static readonly RotationPolicy None = new(0, 0);

    /// <summary>Own average match-day value minus the opponent's at or above which we count as clearly stronger.</summary>
    public const double ClearlyStronger = 0.5;
    /// <summary>Below this gap the opponent counts as clearly stronger.</summary>
    public const double ClearlyWeaker = -0.3;

    /// <param name="strengthGap">Own minus opponent average (null: no next opponent known – treated as even).</param>
    public static RotationPolicy For(RotationMode mode, double? strengthGap)
    {
        var gap = strengthGap ?? 0;
        var level = gap >= ClearlyStronger ? 2 : gap >= ClearlyWeaker ? 1 : 0;
        return (mode, level) switch
        {
            (RotationMode.Off, _) => None,
            (RotationMode.Balanced, 2) => new(1.5, 2),
            (RotationMode.Balanced, 1) => new(0.5, 1),
            (RotationMode.Balanced, _) => None,
            (_, 2) => new(3.0, 3),
            (_, 1) => new(1.5, 2),
            _ => new(0.5, 1),
        };
    }
}

/// <summary>
/// Picks the best eleven for a formation (optimal assignment), enforces the guide's player-type rule
/// ("mindestens ein Anführer, Künstler, Analytiker und Teamspieler auf dem Feld — verzichte lieber auf 2–3 Stufen")
/// and fills the bench (9 places: Ersatztorwart + Abdeckung aller Mannschaftsteile).
/// </summary>
public sealed class LineupPlanner(PlayerEvaluator evaluator)
{
    public const int BenchSize = 9;

    /// <summary>
    /// Bonus on the bench ranking for players who need minutes (guide: players who don't play become unhappy,
    /// even a short appearance helps; goalkeepers take it more calmly). Applied instead of the satisfaction
    /// penalty, which only matters for the starting eleven.
    /// </summary>
    public static double MinutesNeed(Player p) => p.MainPosition == Position.TW ? 0 : p.Satisfaction switch
    {
        Satisfaction.WillWeg => 1.5,
        Satisfaction.Unzufrieden => 1.0,
        Satisfaction.Zufrieden => 0.2,
        _ => 0,
    };
    /// <summary>
    /// Who should be rotated into the eleven, most urgent first (0 = not needed): "will weg", "unzufrieden", and
    /// "zufrieden" at the bottom of its bar (about to drop a level). Goalkeepers take it calmly (guide).
    /// </summary>
    public static int StartNeed(Player p) => p.MainPosition == Position.TW ? 0
        : p.Satisfaction == Satisfaction.WillWeg ? 3
        : p.Satisfaction == Satisfaction.Unzufrieden ? 2
        : p.Satisfaction == Satisfaction.Zufrieden && p.SatisfactionScore <= (int)Satisfaction.Zufrieden * 5 ? 1
        : 0;

    /// <summary>A tired player gains little from a start; he gets his minutes off the bench.</summary>
    public const int MinRotationFitness = 65;

    /// <summary>Maximum total strength we give up to get a missing player type onto the pitch.</summary>
    public double MaxTypeBalanceCost { get; init; } = 3.0;

    public LineupProposal Plan(Formation formation, IReadOnlyList<Player> available, RotationPolicy? rotation = null)
    {
        var notes = new List<string>();
        if (available.Count < formation.Slots.Count)
            return new LineupProposal(formation, [], [], 0, new Dictionary<PlayerType, int>(), [Loc.T("Note_TooFew")]);

        var types = available.ToDictionary(p => p.Id, PlayerTypeEstimator.Estimate);
        var assignment = Assign(formation, available);
        var eleven = assignment.Select((p, i) => p).ToList();

        // Player-type balance: swap in a bench player of a missing type where it costs least.
        foreach (var missing in Enum.GetValues<PlayerType>())
        {
            if (eleven.Any(p => types[p.Id] == missing)) continue;
            var best = (Cost: double.MaxValue, Slot: -1, Player: (Player?)null);
            for (var s = 0; s < formation.Slots.Count; s++)
            {
                var current = eleven[s];
                var currentType = types[current.Id];
                // don't remove the only representative of another type
                if (eleven.Count(p => types[p.Id] == currentType) == 1) continue;
                foreach (var cand in available.Where(p => types[p.Id] == missing && !eleven.Contains(p)))
                {
                    var cost = evaluator.Rate(current, formation.Slots[s].Position).Value
                             - evaluator.Rate(cand, formation.Slots[s].Position).Value;
                    if (cost < best.Cost) best = (cost, s, cand);
                }
            }

            if (best.Player is null)
            {
                notes.Add(Loc.F("Note_NoType", missing.Text()));
            }
            else if (best.Cost <= MaxTypeBalanceCost)
            {
                notes.Add(Loc.F("Note_TypeSwap", best.Player.ShortName, eleven[best.Slot].ShortName, missing.Text(), best.Cost));
                eleven[best.Slot] = best.Player;
            }
            else
            {
                notes.Add(Loc.F("Note_TypeTooExpensive", missing.Text(), best.Player.ShortName, best.Cost));
            }
        }

        var rotated = Rotate(formation, available, eleven, types, rotation ?? RotationPolicy.None, notes);

        var starting = formation.Slots
            .Select((slot, i) => new SlotAssignment(slot, eleven[i], evaluator.Rate(eleven[i], slot.Position), types[eleven[i].Id]))
            .ToList();

        foreach (var a in starting)
        {
            if (a.Rating.Fit == PositionFit.Fremd)
                notes.Add(Loc.F("Note_Foreign", a.Player.ShortName, a.Slot.Position.Text()));
            if (a.Player.Satisfaction <= Satisfaction.Unzufrieden && !rotated.Contains(a.Player.Id))
                notes.Add(Loc.F("Note_Unhappy", a.Player.ShortName, a.Player.Satisfaction.Text(), a.Player.Satisfaction.StrengthEffect()));
            if (a.Player.Fitness < 65)
                notes.Add(Loc.F("Note_FitnessRed", a.Player.ShortName, a.Player.Fitness));
        }

        var bench = PickBench(formation, available.Where(p => !eleven.Contains(p)).ToList(), types);

        // keep unhappy players happy: a substitute appearance on the bench, a warning for those left out
        foreach (var b in bench.Where(b => b.Player.Satisfaction <= Satisfaction.Unzufrieden && b.Player.MainPosition != Position.TW))
            notes.Add(Loc.F("Note_GiveMinutes", b.Player.ShortName, b.Player.Satisfaction.Text()));
        var benchIds = bench.Select(b => b.Player.Id).ToHashSet();
        foreach (var p in available.Where(p => !eleven.Contains(p) && !benchIds.Contains(p.Id)
                                               && p.Satisfaction <= Satisfaction.Unzufrieden && p.MainPosition != Position.TW))
            notes.Add(Loc.F("Note_UnhappyLeftOut", p.ShortName, p.Satisfaction.Text()));

        var counts = Enum.GetValues<PlayerType>().ToDictionary(t => t, t => starting.Count(a => a.Type == t));
        return new LineupProposal(formation, starting, bench, starting.Sum(a => a.Rating.Value), counts, notes);
    }

    /// <summary>Plans every formation and returns them best first.</summary>
    public IReadOnlyList<LineupProposal> PlanAll(IReadOnlyList<Player> available, RotationPolicy? rotation = null) =>
        Formation.All.Select(f => Plan(f, available, rotation)).OrderByDescending(p => p.TotalValue).ToList();

    /// <summary>
    /// Lets players who need minutes start where it costs the eleven little: each one, most urgent first, takes the
    /// slot on one of his own positions (never a foreign one – "spielt auf falscher Position" is a complaint of its
    /// own) where the loss is smallest. The loss is counted on his value without the satisfaction penalty, because
    /// playing is what removes it. Unhappy starters and the only player of a type are not dropped for it.
    /// </summary>
    /// <returns>IDs of the players rotated in.</returns>
    private HashSet<uint> Rotate(Formation formation, IReadOnlyList<Player> available, List<Player> eleven,
        Dictionary<uint, PlayerType> types, RotationPolicy policy, List<string> notes)
    {
        var rotated = new HashSet<uint>();
        if (policy.MaxSwaps <= 0 || policy.Budget <= 0) return rotated;
        var spent = 0.0;
        var candidates = available
            .Where(p => !eleven.Contains(p) && StartNeed(p) > 0 && p.Fitness >= MinRotationFitness)
            .OrderByDescending(StartNeed).ThenBy(p => p.SatisfactionScore);

        foreach (var cand in candidates)
        {
            if (rotated.Count >= policy.MaxSwaps) break;
            var best = (Cost: double.MaxValue, Slot: -1);
            for (var s = 0; s < formation.Slots.Count; s++)
            {
                var pos = formation.Slots[s].Position;
                var current = eleven[s];
                if (!cand.CanPlay(pos) || rotated.Contains(current.Id) || StartNeed(current) >= 2) continue;
                if (types[current.Id] != types[cand.Id] && eleven.Count(p => types[p.Id] == types[current.Id]) == 1) continue;
                var r = evaluator.Rate(cand, pos);
                var cost = evaluator.Rate(current, pos).Value - (r.Value - r.SatisfactionEffect);
                if (cost < best.Cost) best = (cost, s);
            }
            if (best.Slot < 0) continue;
            var loss = Math.Max(0, best.Cost);
            if (spent + loss > policy.Budget) continue;
            spent += loss;
            notes.Add(Loc.F("Note_Rotation", cand.ShortName, eleven[best.Slot].ShortName, cand.Satisfaction.Text(), loss));
            eleven[best.Slot] = cand;
            rotated.Add(cand.Id);
        }
        return rotated;
    }

    private List<Player> Assign(Formation formation, IReadOnlyList<Player> players)
    {
        var slots = formation.Slots;
        var cost = new double[slots.Count, players.Count];
        for (var s = 0; s < slots.Count; s++)
            for (var j = 0; j < players.Count; j++)
                cost[s, j] = -evaluator.Rate(players[j], slots[s].Position).Value;
        var result = Hungarian.Solve(cost);
        return result.Select(j => players[j]).ToList();
    }

    private List<BenchPick> PickBench(Formation formation, List<Player> rest, Dictionary<uint, PlayerType> types)
    {
        var bench = new List<BenchPick>();

        void Take(Player p, Position pos, string reason)
        {
            bench.Add(new BenchPick(p, pos, evaluator.Rate(p, pos), reason, types[p.Id]));
            rest.Remove(p);
        }

        // 1. Ersatztorwart
        var gk = rest.Where(p => p.MainPosition == Position.TW).MaxBy(p => evaluator.Rate(p, Position.TW).Value);
        if (gk is not null) Take(gk, Position.TW, Loc.T("Bench_Keeper"));

        // 2. One cover per outfield line, then per distinct position in the formation
        var fieldPositions = formation.Slots.Select(s => s.Position).Where(p => p != Position.TW).Distinct().ToList();
        foreach (var line in new[] { Line.Abwehr, Line.Mittelfeld, Line.Angriff })
        {
            var positions = fieldPositions.Where(p => p.LineOf() == line).ToList();
            if (positions.Count == 0 || bench.Count >= BenchSize) continue;
            var best = rest.SelectMany(p => positions.Select(pos => (p, pos, r: evaluator.Rate(p, pos))))
                .Where(x => x.r.Fit != PositionFit.Fremd)
                .OrderByDescending(x => x.r.Value).FirstOrDefault();
            if (best.p is not null) Take(best.p, best.pos, Loc.F("Bench_Cover", line.Text()));
        }

        foreach (var pos in fieldPositions)
        {
            if (bench.Count >= BenchSize) break;
            if (bench.Any(b => b.CoversPosition == pos || b.Player.CanPlay(pos))) continue;
            var best = rest.Where(p => p.CanPlay(pos)).MaxBy(p => evaluator.Rate(p, pos).Value);
            if (best is not null) Take(best, pos, Loc.F("Bench_Alternative", pos.Text()));
        }

        // 3. Fill with the most useful remaining players (best value on any formation slot). Unhappiness doesn't
        //    count against them here – a substitute appearance is what lifts it (MinutesNeed).
        while (bench.Count < BenchSize && rest.Count > 0)
        {
            var best = rest.SelectMany(p => fieldPositions.Select(pos => (p, pos, r: evaluator.Rate(p, pos))))
                .Select(x => (x.p, x.pos, score: x.r.Value - x.r.SatisfactionEffect + MinutesNeed(x.p)))
                .OrderByDescending(x => x.score).FirstOrDefault();
            if (best.p is null) break;
            var reason = best.p.Satisfaction <= Satisfaction.Unzufrieden && MinutesNeed(best.p) > 0
                ? Loc.F("Bench_NeedsMinutes", best.p.Satisfaction.Text())
                : best.p.Form >= 9 ? Loc.T("Bench_TopForm") : Loc.T("Bench_Joker");
            Take(best.p, best.pos, reason);
        }

        return bench;
    }
}
