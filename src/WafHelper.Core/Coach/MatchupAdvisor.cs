using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>
/// Duels on one side of the pitch (0 = our left, 1 = centre, 2 = our right) against the opponent's expected XI,
/// as average match-day values. <see cref="Defence"/> = our defenders vs. their forwards and wide midfielders
/// on that side, <see cref="Attack"/> = our forwards and wide midfielders vs. their defenders. Null when one side
/// of the duel has nobody there.
/// </summary>
public sealed record SideDuel(int Side, double? Defence, double? Attack, string? TheirBestForward, string? TheirWeakestDefender);

/// <summary>How well one formation's eleven fits the opponent's expected eleven.</summary>
public sealed record MatchupRating(LineupProposal Proposal, IReadOnlyList<SideDuel> Sides, double Score)
{
    /// <summary>The most negative defensive duel (our weakest side), if any.</summary>
    public SideDuel? WeakestDefence => Sides.Where(s => s.Defence is not null).MinBy(s => s.Defence);
    /// <summary>The best attacking duel (their weakest side), if any.</summary>
    public SideDuel? BestAttack => Sides.Where(s => s.Attack is not null).MaxBy(s => s.Attack);
}

/// <summary>
/// Opponent-aware formation choice (todo M3 step 2). Among formations whose total is close to the best one, it
/// prefers the one that covers the weakest duel against the opponent's forwards and exploits his weakest defensive
/// side. Score = total + <see cref="DefenceWeight"/> × Σ negative defensive duels + <see cref="AttackWeight"/> ×
/// best positive attacking duel. A duel is the difference of the average match-day values plus
/// <see cref="SkillWeight"/> × the skill advantage (<see cref="SkillEdge"/>: pace and dribbling vs. tackling on the wings,
/// heading, tackling and shooting vs. positioning in the centre). Heuristic weights: the game's duel rules are unknown.
/// </summary>
public static class MatchupAdvisor
{
    /// <summary>Only formations at most this far below the best total are considered (≈ 0.14 per player).</summary>
    public const double Tolerance = 1.5;
    public const double DefenceWeight = 1.0;
    public const double AttackWeight = 0.5;

    public static int SideOf(double x) => x < 0.3 ? 0 : x > 0.7 ? 2 : 1;

    /// <summary>Duel value per skill point of advantage (skills −2…+2, averaged per side of the duel).</summary>
    public const double SkillWeight = 0.15;

    /// <summary>
    /// Skill advantage of <paramref name="ours"/> in a duel on <paramref name="side"/>, in skill points (averages):
    /// on the wings pace (Schnelligkeit + Antritt) on both sides plus tackling against dribbling; in the centre
    /// heading on both sides plus tackling against dribbling (defending) or shooting technique against positioning
    /// (attacking). Defending: ours are the defenders; attacking: ours are the forwards.
    /// </summary>
    public static double SkillEdge(IEnumerable<Player> ours, IEnumerable<Player> theirs, int side, bool defending)
    {
        var o = ours.ToList();
        var t = theirs.ToList();
        if (o.Count == 0 || t.Count == 0) return 0;
        double Avg(List<Player> ps, params Skill[] skills) => ps.Average(p => skills.Sum(p.SkillValue));
        var (defenders, forwards) = defending ? (o, t) : (t, o);
        var sign = defending ? 1 : -1; // positive = advantage for us
        var edge = side == 1
            ? Avg(defenders, Skill.Kopfball) - Avg(forwards, Skill.Kopfball)
              + (defending
                  ? Avg(defenders, Skill.Zweikampf) - Avg(forwards, Skill.Dribbling)
                  : Avg(defenders, Skill.Stellungsspiel) - Avg(forwards, Skill.Schusstechnik))
            : Avg(defenders, Skill.Schnelligkeit, Skill.Antritt) - Avg(forwards, Skill.Schnelligkeit, Skill.Antritt)
              + Avg(defenders, Skill.Zweikampf) - Avg(forwards, Skill.Dribbling);
        return sign * edge;
    }

    private static bool IsForward(Position p) => p.LineOf() == Line.Angriff || p is Position.LM or Position.RM or Position.OM;
    private static bool IsWideMidfield(Position p) => p is Position.LM or Position.RM;

    public static MatchupRating Rate(LineupProposal own, OpponentAnalysis match)
    {
        // opponent mirrored: his left side faces our right side
        var theirs = match.Lineup.Where(p => p.Position != Position.TW)
            .Select(p => (Side: SideOf(1 - p.Across / 1000.0), p.Position, p.Rating.Value, p.Player)).ToList();
        var mine = own.StartingEleven.Where(a => a.Slot.Position != Position.TW)
            .Select(a => (Side: SideOf(a.Slot.X), a.Slot.Position, a.Rating.Value, a.Player)).ToList();

        var sides = new List<SideDuel>();
        for (var side = 0; side < 3; side++)
        {
            var s = side;
            // defence: our defenders there (wide midfielders when no defender covers that side)
            var ownBack = mine.Where(m => m.Side == s && m.Position.LineOf() == Line.Abwehr).ToList();
            if (ownBack.Count == 0) ownBack = mine.Where(m => m.Side == s && IsWideMidfield(m.Position)).ToList();
            var theirFront = theirs.Where(t => t.Side == s && IsForward(t.Position)).ToList();
            double? defence = ownBack.Count > 0 && theirFront.Count > 0
                ? ownBack.Average(m => m.Value) - theirFront.Average(t => t.Value)
                  + SkillWeight * SkillEdge(ownBack.Select(m => m.Player), theirFront.Select(t => t.Player), s, defending: true)
                : null;

            // attack: our forwards there vs. their defenders (their wide midfielders when no defender is there)
            var ownFront = mine.Where(m => m.Side == s && IsForward(m.Position)).ToList();
            var theirBack = theirs.Where(t => t.Side == s && t.Position.LineOf() == Line.Abwehr).ToList();
            if (theirBack.Count == 0) theirBack = theirs.Where(t => t.Side == s && IsWideMidfield(t.Position)).ToList();
            double? attack = ownFront.Count > 0 && theirBack.Count > 0
                ? ownFront.Average(m => m.Value) - theirBack.Average(t => t.Value)
                  + SkillWeight * SkillEdge(ownFront.Select(m => m.Player), theirBack.Select(t => t.Player), s, defending: false)
                : null;

            sides.Add(new SideDuel(s, defence, attack,
                theirFront.Count > 0 ? theirFront.MaxBy(t => t.Value).Player.LastName : null,
                theirBack.Count > 0 ? theirBack.MinBy(t => t.Value).Player.LastName : null));
        }

        var penalty = sides.Sum(x => Math.Min(0, x.Defence ?? 0));
        var chance = sides.Select(x => Math.Max(0, x.Attack ?? 0)).DefaultIfEmpty(0).Max();
        return new MatchupRating(own, sides, own.TotalValue + DefenceWeight * penalty + AttackWeight * chance);
    }

    /// <summary>
    /// Reorders <paramref name="proposals"/> (best total first) so that the best matchup within
    /// <see cref="Tolerance"/> comes first; the rest keep their order. Returns a reason when the first one changed.
    /// </summary>
    public static (IReadOnlyList<LineupProposal> Ordered, string? Reason, MatchupRating? Chosen) Order(
        IReadOnlyList<LineupProposal> proposals, OpponentAnalysis? match)
    {
        if (proposals.Count == 0 || match is null || match.Lineup.Count < 11) return (proposals, null, null);
        var best = proposals.MaxBy(p => p.TotalValue)!;
        var ratings = proposals.Where(p => p.StartingEleven.Count == 11 && p.TotalValue >= best.TotalValue - Tolerance)
            .Select(p => Rate(p, match)).ToList();
        if (ratings.Count == 0) return (proposals, null, null);
        var chosen = ratings.MaxBy(r => r.Score)!;
        var ordered = new List<LineupProposal> { chosen.Proposal };
        ordered.AddRange(proposals.Where(p => p != chosen.Proposal));
        if (chosen.Proposal == best) return (ordered, null, chosen);

        var baseline = ratings.First(r => r.Proposal == best);
        return (ordered, Explain(chosen, baseline, match), chosen);
    }

    private static string Explain(MatchupRating chosen, MatchupRating baseline, OpponentAnalysis match)
    {
        var cost = baseline.Proposal.TotalValue - chosen.Proposal.TotalValue;
        // the side whose defensive duel improved most, else the attacking duel that improved most
        var defGain = chosen.Sides.Zip(baseline.Sides)
            .Select(x => (Side: x.First, Gain: Math.Min(0, x.First.Defence ?? 0) - Math.Min(0, x.Second.Defence ?? 0), Was: x.Second.Defence))
            .MaxBy(x => x.Gain);
        var why = defGain.Gain > 0.05
            ? Loc.F("Matchup_Defence", Loc.T($"Side_{defGain.Side.Side}"), defGain.Side.TheirBestForward ?? "",
                defGain.Was ?? 0, defGain.Side.Defence ?? 0)
            : chosen.BestAttack is { } att
                ? Loc.F("Matchup_Attack", Loc.T($"SideAt_{att.Side}"), att.TheirWeakestDefender ?? "", att.Attack ?? 0,
                    baseline.BestAttack?.Attack ?? 0)
                : "";
        return Loc.F("Matchup_Choice", chosen.Proposal.Formation.Name, baseline.Proposal.Formation.Name,
            match.OpponentName, cost, why);
    }
}
