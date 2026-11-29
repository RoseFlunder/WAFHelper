using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public enum MatchMoment { HalfTime, Minute70 }

/// <summary>State of the running match the advice is for.</summary>
/// <param name="Philosophy">Active philosophy (index <c>ID_SPIELPHILOSOPHIE_n</c>).</param>
/// <param name="PlannedOrientation">Ausrichtung chosen before the match (0–10).</param>
/// <param name="StrengthDiff">Own minus opponent average match-day value (positive = we are stronger).</param>
public sealed record MatchSituation(MatchMoment Moment, int OwnGoals, int OpponentGoals, int Philosophy, int PlannedOrientation,
    double StrengthDiff = 0)
{
    public int GoalDiff => OwnGoals - OpponentGoals;
}

public enum MatchAdviceKind { Tactic, Effort, Substitution }

/// <summary>One suggestion for the break or the 70th minute.</summary>
/// <param name="Orientation">For the tactic suggestion: the suggested Ausrichtung (0–10).</param>
public sealed record MatchAdvice(MatchAdviceKind Kind, string Title, string Detail, Player? Out = null, Player? In = null,
    int? Orientation = null);

/// <summary>
/// Suggestions at half time and around the 70th minute from the score, the players' fitness and satisfaction and the
/// bench. Rules: Ausrichtung by score within the philosophy's range (offer a more offensive, trained philosophy when
/// the range is not enough); Einsatz by score and freshness; substitutions for tired players, offensive changes when
/// behind, a "Bollwerk" (guide: substitution bonus) to hold a narrow lead, and minutes for unhappy, young or
/// out-of-form players when a clear lead decides the match (guide: even a short appearance helps).
/// </summary>
public static class MatchAdvisor
{
    public const int MaxSubstitutions = 5;
    /// <summary>Starters at or below this fitness should come off (half time: only the clearly exhausted).</summary>
    public const int TiredAtHalfTime = 60, TiredAt70 = 70;
    /// <summary>Bench players need at least this fitness to come on.</summary>
    public const int FitToComeOn = 75;
    /// <summary>Young players who profit from minutes.</summary>
    public const int YoungAge = 21;

    private static readonly Skill[] BollwerkSkills =
        [Skill.Zweikampf, Skill.Kopfball, Skill.Ballbehauptung, Skill.Ballgewinne, Skill.Manndeckung, Skill.Antritt];

    /// <summary>
    /// Guide: "Bollwerk" / "Super-Bollwerk" (bonus when substituted) from Zweikampf, Kopfball, Robustheit, Ballgewinne,
    /// Manndeckung, Antritt: 4 / 6 points, fewer for weaker players (strength &lt; 4: 1 / 2, &lt; 7: 2 / 3, &lt; 10: 3 / 4).
    /// Returns 0 (none), 1 (Bollwerk) or 2 (Super-Bollwerk).
    /// </summary>
    public static int BollwerkLevel(Player p, double strength)
    {
        var points = BollwerkSkills.Sum(s => Math.Max(0, p.SkillValue(s)));
        var (normal, super) = strength < 4 ? (1, 2) : strength < 7 ? (2, 3) : strength < 10 ? (3, 4) : (4, 6);
        return points >= super ? 2 : points >= normal ? 1 : 0;
    }

    public static IReadOnlyList<MatchAdvice> Advise(LineupProposal lineup, MatchSituation s, PlayerEvaluator evaluator,
        DateOnly today, IReadOnlyList<PhilosophyFit>? philosophies = null)
    {
        var advice = new List<MatchAdvice>();
        var starters = lineup.StartingEleven;
        if (starters.Count < 11) return advice;
        var late = s.Moment == MatchMoment.Minute70;
        var d = s.GoalDiff;

        // ---------------------------------------------------------------- Ausrichtung
        var shift = d switch
        {
            >= 2 => -2,
            1 => late ? -1 : 0,
            0 => s.StrengthDiff > 0.3 ? (late ? 2 : 1) : late ? 1 : 0,
            -1 => late ? 2 : 1,
            _ => late ? 10 : 2,
        };
        var wanted = Math.Clamp(s.PlannedOrientation + shift, 0, 10);
        var (min, max) = GuideData.OrientationRange(s.Philosophy);
        var target = Math.Clamp(wanted, min, max);
        var why = Loc.T(d switch
        {
            >= 2 => "Match_OrientSafe",
            1 => late ? "Match_OrientHold" : "Match_OrientKeep",
            0 => s.StrengthDiff > 0.3 ? "Match_OrientPush" : late ? "Match_OrientDrawLate" : "Match_OrientKeep",
            -1 => "Match_OrientBehind",
            _ => late ? "Match_OrientAllIn" : "Match_OrientBehind",
        });
        var title = target == s.PlannedOrientation
            ? Loc.F("Match_OrientStay", Loc.T($"Orient_{target}"))
            : Loc.F("Match_OrientTo", Loc.T($"Orient_{s.PlannedOrientation}"), Loc.T($"Orient_{target}"));
        if (wanted > max)
        {
            // more attack wanted than the philosophy allows: name a trained, more offensive philosophy
            var better = philosophies?
                .Where(f => f.Index > s.Philosophy && f.Trained is >= TacticAdvisor.MinTrained && GuideData.OrientationRange(f.Index).Max > max)
                .OrderByDescending(f => f.Stars).FirstOrDefault();
            why += " " + (better is not null
                ? Loc.F("Match_SwitchPhilosophy", better.Name, Loc.T($"Orient_{GuideData.OrientationRange(better.Index).Max}"), better.Trained ?? 0)
                : Loc.F("Match_OrientCapped", Loc.T($"Orient_{max}")));
        }
        else if (wanted < min)
            why += " " + Loc.F("Match_OrientFloor", Loc.T($"Orient_{min}"));
        advice.Add(new MatchAdvice(MatchAdviceKind.Tactic, title, why, Orientation: target));

        // ---------------------------------------------------------------- Einsatz
        var outfield = starters.Where(a => a.Slot.Position != Position.TW).ToList();
        var fresh = outfield.Average(a => a.Player.Freshness);
        var effort = d >= 2 || (d >= 1 && late) ? "Match_EffortSave"
            : fresh < 65 ? "Match_EffortTired"
            : d < 0 ? "Match_EffortUp"
            : "Match_EffortKeep";
        advice.Add(new MatchAdvice(MatchAdviceKind.Effort, Loc.T(effort + "_Title"), Loc.F(effort, fresh)));

        // ---------------------------------------------------------------- substitutions
        var bench = lineup.Bench.Select(b => b.Player).Where(p => p.Fitness >= FitToComeOn && !p.IsUnavailable(today)).ToList();
        var used = new HashSet<uint>();
        var maxNow = late ? 3 : 2;

        void Sub(SlotAssignment off, Player on, string reasonKey, params object[] args)
        {
            used.Add(off.Player.Id);
            used.Add(on.Id);
            var r = evaluator.Rate(on, off.Slot.Position);
            advice.Add(new MatchAdvice(MatchAdviceKind.Substitution,
                Loc.F("Match_SubTitle", off.Player.LastName, on.LastName, off.Slot.Position.Text()),
                Loc.F(reasonKey, args) + " " + Loc.F("Match_SubValues", off.Rating.Value, r.Value), off.Player, on));
        }

        Player? BestFor(SlotAssignment slot, Func<Player, double>? bonus = null) =>
            bench.Where(p => !used.Contains(p.Id) && (slot.Slot.Position == Position.TW) == (p.MainPosition == Position.TW))
                .MaxBy(p => evaluator.Rate(p, slot.Slot.Position).Value + (bonus?.Invoke(p) ?? 0));

        int Subs() => advice.Count(a => a.Kind == MatchAdviceKind.Substitution);

        // 1. exhausted players first
        var tiredLimit = late ? TiredAt70 : TiredAtHalfTime;
        foreach (var a in starters.Where(a => a.Player.Fitness <= tiredLimit).OrderBy(a => a.Player.Fitness))
        {
            if (Subs() >= maxNow) break;
            if (BestFor(a) is { } on) Sub(a, on, "Match_SubTired", a.Player.LastName, a.Player.Fitness);
        }

        // 2. behind: an attacker for the weakest defender / defensive midfielder (late, or 2+ goals down)
        if (d < 0 && (late || d <= -2) && Subs() < maxNow)
        {
            var off = starters.Where(a => !used.Contains(a.Player.Id) && a.Slot.Position is Position.IV or Position.LI or Position.DM or Position.LAV or Position.RAV)
                .MinBy(a => a.Rating.Value);
            var attackers = bench.Where(p => !used.Contains(p.Id) && p.MainPosition.LineOf() == Line.Angriff || p.MainPosition == Position.OM)
                .Where(p => !used.Contains(p.Id)).OrderByDescending(p => evaluator.Rate(p, p.MainPosition).Value).ToList();
            if (off is not null && attackers.FirstOrDefault() is { } on)
            {
                used.Add(off.Player.Id);
                used.Add(on.Id);
                advice.Add(new MatchAdvice(MatchAdviceKind.Substitution,
                    Loc.F("Match_SubTitle", off.Player.LastName, on.LastName, on.MainPosition.Text()),
                    Loc.F("Match_SubOffensive", on.MainPosition.Text()) + " " + Loc.F("Match_SubValues", off.Rating.Value, evaluator.Rate(on, on.MainPosition).Value),
                    off.Player, on));
            }
        }

        // 3. narrow lead late: a Bollwerk for a tiring attacker or midfielder
        if (d == 1 && late && Subs() < maxNow)
        {
            var off = starters.Where(a => !used.Contains(a.Player.Id) && a.Slot.Position.LineOf() is Line.Angriff or Line.Mittelfeld)
                .MinBy(a => a.Player.Fitness);
            var bollwerk = bench.Where(p => !used.Contains(p.Id))
                .Select(p => (p, level: BollwerkLevel(p, evaluator.EstimatedStrength(p))))
                .Where(x => x.level > 0).OrderByDescending(x => x.level).ThenByDescending(x => evaluator.EstimatedStrength(x.p))
                .FirstOrDefault();
            if (off is not null && bollwerk.p is { } on)
                Sub(off, on, bollwerk.level == 2 ? "Match_SubSuperBollwerk" : "Match_SubBollwerk", on.LastName);
        }

        // 4. decided match (a lead of 2+ goals late): minutes for unhappy, young or out-of-form bench players;
        //    behind is never "decided" – there the changes go towards scoring
        if (late && d >= 2)
        {
            static int Need(Player p, DateOnly today) =>
                (p.Satisfaction <= Satisfaction.Unzufrieden ? 3 : 0) + (p.Age(today) <= YoungAge ? 2 : 0) + (p.Form <= 6 ? 1 : 0);
            foreach (var on in bench.Where(p => !used.Contains(p.Id) && Need(p, today) > 0).OrderByDescending(p => Need(p, today)))
            {
                if (Subs() >= maxNow) break;
                var off = starters.Where(a => !used.Contains(a.Player.Id) && a.Slot.Position != Position.TW)
                    .OrderBy(a => evaluator.Rate(on, a.Slot.Position).Fit == PositionFit.Fremd ? 1 : 0) // a position he can play
                    .ThenBy(a => a.Player.Fitness).FirstOrDefault();
                if (off is null) break;
                var reason = on.Satisfaction <= Satisfaction.Unzufrieden ? "Match_SubUnhappy"
                    : on.Age(today) <= YoungAge ? "Match_SubYoung" : "Match_SubForm";
                Sub(off, on, reason, on.LastName, on.Satisfaction.Text(), on.Age(today) ?? 0);
            }
        }

        if (Subs() == 0)
            advice.Add(new MatchAdvice(MatchAdviceKind.Substitution, Loc.T("Match_NoSubTitle"), Loc.T(late ? "Match_NoSub70" : "Match_NoSubHalf")));
        return advice;
    }
}
