using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Rules of the half-time / 70th-minute advisor (research/LIVE_MATCH.md) on small hand-made squads, so that each rule
/// can be checked on its own: fitness, age, satisfaction and skills are set per player.
/// </summary>
public class MatchAdvisorRuleTests(ITestOutputHelper output)
{
    private static readonly DateOnly Today = new(2027, 11, 15);
    private readonly PlayerEvaluator _ev = new();
    private uint _nextId = 1;

    private Player P(Position pos, int fitness = 95, int age = 25, Satisfaction sat = Satisfaction.Zufrieden, int level = 6,
        int form = 8, params (Skill Skill, int Value)[] skills)
    {
        var p = new Player
        {
            Id = _nextId++, FirstName = "T", LastName = $"{pos}{_nextId - 1}", MainPosition = pos, Level = level, MaxLevel = level,
            Condition = 100, Freshness = fitness, Form = form, BirthDate = Today.AddYears(-age).AddDays(-10),
            Skills = skills.ToDictionary(s => s.Skill, s => s.Value),
        };
        p.Satisfaction = sat;
        return p;
    }

    /// <summary>4-4-2 (TW, LAV, IV, IV, RAV, LM, ZM, ZM, RM, ST, ST); <paramref name="change"/> replaces starters by slot.</summary>
    private LineupProposal Lineup(IEnumerable<Player> bench, params (int Slot, Player Player)[] change)
    {
        var formation = Formation.All.First(f => f.Name == "4-4-2");
        var starters = formation.Slots.Select(s => P(s.Position)).ToArray();
        foreach (var (slot, player) in change) starters[slot] = player;
        var eleven = formation.Slots.Select((s, i) => new SlotAssignment(s, starters[i], _ev.Rate(starters[i], s.Position),
            PlayerTypeEstimator.Estimate(starters[i]))).ToList();
        var picks = bench.Select(b => new BenchPick(b, b.MainPosition, _ev.Rate(b, b.MainPosition), "", PlayerTypeEstimator.Estimate(b))).ToList();
        return new LineupProposal(formation, eleven, picks, eleven.Sum(a => a.Rating.Value), new Dictionary<PlayerType, int>(), []);
    }

    private IReadOnlyList<MatchAdvice> Advise(LineupProposal l, MatchMoment m, int own, int opp, int philosophy = 4, int planned = 5,
        double strengthDiff = 0, IReadOnlyList<PhilosophyFit>? fits = null)
    {
        var advice = MatchAdvisor.Advise(l, new MatchSituation(m, own, opp, philosophy, planned, strengthDiff), _ev, Today, fits);
        foreach (var a in advice) output.WriteLine($"{a.Kind,-12} {a.Title} – {a.Detail}");
        return advice;
    }

    private static List<MatchAdvice> Subs(IEnumerable<MatchAdvice> a) => a.Where(x => x.Kind == MatchAdviceKind.Substitution && x.Out is not null).ToList();
    private static int Orientation(IEnumerable<MatchAdvice> a) => a.Single(x => x.Kind == MatchAdviceKind.Tactic).Orientation!.Value;

    // ---------------------------------------------------------------- Ausrichtung

    [Fact]
    public void Orientation_always_stays_within_the_philosophy()
    {
        var lineup = Lineup([]);
        for (var philosophy = 0; philosophy < 9; philosophy++)
        {
            var (min, max) = GuideData.OrientationRange(philosophy);
            foreach (var moment in Enum.GetValues<MatchMoment>())
                foreach (var (own, opp) in new[] { (3, 0), (1, 0), (0, 0), (0, 1), (0, 3) })
                {
                    var o = MatchAdvisor.Advise(lineup, new MatchSituation(moment, own, opp, philosophy, Math.Clamp(5, min, max), 0.5), _ev, Today)
                        .Single(x => x.Kind == MatchAdviceKind.Tactic).Orientation!.Value;
                    Assert.InRange(o, min, max);
                }
        }
    }

    [Theory]
    [InlineData(MatchMoment.HalfTime, 2, 0, 3)]   // clear lead: 2 steps more defensive
    [InlineData(MatchMoment.HalfTime, 1, 0, 5)]   // narrow lead at the break: keep
    [InlineData(MatchMoment.Minute70, 1, 0, 4)]   // narrow lead late: one step deeper
    [InlineData(MatchMoment.HalfTime, 0, 0, 5)]   // draw against an equal opponent: keep
    [InlineData(MatchMoment.Minute70, 0, 0, 6)]   // draw late: a little more
    [InlineData(MatchMoment.HalfTime, 0, 1, 6)]   // behind: more offensive
    [InlineData(MatchMoment.Minute70, 0, 1, 7)]
    [InlineData(MatchMoment.Minute70, 0, 2, 8)]   // 2 down late: as far as Ballbesitz allows (max 8)
    public void Orientation_follows_the_score(MatchMoment moment, int own, int opp, int expected) =>
        Assert.Equal(expected, Orientation(Advise(Lineup([]), moment, own, opp, philosophy: 4, planned: 5)));

    [Fact]
    public void Draw_against_a_weaker_opponent_pushes_more()
    {
        Assert.Equal(6, Orientation(Advise(Lineup([]), MatchMoment.HalfTime, 0, 0, planned: 5, strengthDiff: 0.5)));
        Assert.Equal(7, Orientation(Advise(Lineup([]), MatchMoment.Minute70, 0, 0, planned: 5, strengthDiff: 0.5)));
    }

    [Fact]
    public void When_the_philosophy_is_not_offensive_enough_a_trained_alternative_is_named()
    {
        // Abgesichertes Aufbauspiel (2–6), 2 down late: wants everything forward
        var fits = new[] { new PhilosophyFit(3, 8, 90), new PhilosophyFit(6, 10, 85), new PhilosophyFit(8, 4, 20) };
        var advice = Advise(Lineup([]), MatchMoment.Minute70, 0, 2, philosophy: 3, planned: 4, fits: fits);
        var tactic = advice.Single(x => x.Kind == MatchAdviceKind.Tactic);
        Assert.Equal(6, tactic.Orientation);
        Assert.Contains(fits[1].Name, tactic.Detail);   // kurze Pässe: trained 85 %, up to Extrem offensiv
        Assert.DoesNotContain(fits[2].Name, tactic.Detail); // Volle Attacke: only 20 % trained

        // nothing trained enough: the cap is named instead
        var none = Advise(Lineup([]), MatchMoment.Minute70, 0, 2, philosophy: 3, planned: 4, fits: [new PhilosophyFit(3, 8, 90)]);
        Assert.Contains(Localization.Loc.T("Orient_6"), none.Single(x => x.Kind == MatchAdviceKind.Tactic).Detail);
    }

    // ---------------------------------------------------------------- Einsatz

    [Theory]
    [InlineData(MatchMoment.HalfTime, 2, 0, 95, "Match_EffortSave_Title")]
    [InlineData(MatchMoment.Minute70, 1, 0, 95, "Match_EffortSave_Title")]
    [InlineData(MatchMoment.HalfTime, 1, 0, 95, "Match_EffortKeep_Title")]
    [InlineData(MatchMoment.HalfTime, 0, 1, 95, "Match_EffortUp_Title")]
    [InlineData(MatchMoment.HalfTime, 0, 1, 60, "Match_EffortTired_Title")] // behind but exhausted
    public void Effort_follows_score_and_freshness(MatchMoment moment, int own, int opp, int freshness, string expectedKey)
    {
        var tiredTeam = Enumerable.Range(1, 10).Select(i => (i, P(Formation.All.First(f => f.Name == "4-4-2").Slots[i].Position, fitness: freshness))).ToArray();
        var effort = Advise(Lineup([], tiredTeam), moment, own, opp).Single(x => x.Kind == MatchAdviceKind.Effort);
        Assert.Equal(Localization.Loc.T(expectedKey), effort.Title);
    }

    // ---------------------------------------------------------------- substitutions

    [Fact]
    public void Exhausted_player_comes_off_for_a_fit_bench_player_on_his_position()
    {
        var tired = P(Position.ZM, fitness: 55);
        var benchZm = P(Position.ZM, fitness: 95);
        var benchSt = P(Position.ST, fitness: 95);
        var subs = Subs(Advise(Lineup([benchSt, benchZm], (6, tired)), MatchMoment.HalfTime, 0, 0));
        var sub = Assert.Single(subs);
        Assert.Same(tired, sub.Out);
        Assert.Same(benchZm, sub.In);
    }

    [Fact]
    public void Nobody_comes_off_at_half_time_who_is_only_a_bit_tired()
    {
        var advice = Advise(Lineup([P(Position.ZM)], (6, P(Position.ZM, fitness: 65))), MatchMoment.HalfTime, 0, 0);
        Assert.Empty(Subs(advice));
        Assert.Contains(advice, a => a.Kind == MatchAdviceKind.Substitution && a.Title == Localization.Loc.T("Match_NoSubTitle"));
        // at the 70th minute 65 counts as tired
        Assert.Single(Subs(Advise(Lineup([P(Position.ZM)], (6, P(Position.ZM, fitness: 65))), MatchMoment.Minute70, 0, 0)));
    }

    [Fact]
    public void Goalkeepers_are_only_replaced_by_goalkeepers()
    {
        var tiredKeeper = P(Position.TW, fitness: 50);
        // no keeper on the bench: no change, although field players are available
        Assert.DoesNotContain(Subs(Advise(Lineup([P(Position.IV), P(Position.ST)], (0, tiredKeeper)), MatchMoment.Minute70, 0, 0)),
            s => s.Out == tiredKeeper);
        // with a keeper on the bench
        var benchKeeper = P(Position.TW);
        var sub = Assert.Single(Subs(Advise(Lineup([P(Position.IV), benchKeeper], (0, tiredKeeper)), MatchMoment.Minute70, 0, 0)));
        Assert.Same(benchKeeper, sub.In);
        // a field player never comes on for the keeper, and a keeper never for a field player
        var tiredSt = P(Position.ST, fitness: 50);
        Assert.DoesNotContain(Subs(Advise(Lineup([P(Position.TW)], (9, tiredSt)), MatchMoment.Minute70, 0, 0)), s => s.Out == tiredSt);
    }

    [Fact]
    public void Tired_injured_or_exhausted_bench_players_do_not_come_on()
    {
        var tired = P(Position.ZM, fitness: 50);
        var benchTired = P(Position.ZM, fitness: 60);
        var injured = new Player
        {
            Id = _nextId++, FirstName = "T", LastName = "Injured", MainPosition = Position.ZM, Level = 6, Condition = 100, Freshness = 100,
            Form = 8, BirthDate = Today.AddYears(-25), InjuredUntil = Today.AddDays(3),
        };
        Assert.Empty(Subs(Advise(Lineup([benchTired, injured], (6, tired)), MatchMoment.Minute70, 0, 0)));
    }

    [Fact]
    public void At_most_two_changes_at_half_time_and_three_at_the_70th_minute()
    {
        var exhausted = Enumerable.Range(1, 10).Select(i => (i, P(Formation.All.First(f => f.Name == "4-4-2").Slots[i].Position, fitness: 50))).ToArray();
        var bench = Enumerable.Range(0, 9).Select(_ => P(Position.ZM)).ToList();
        Assert.Equal(2, Subs(Advise(Lineup(bench, exhausted), MatchMoment.HalfTime, 0, 0)).Count);
        Assert.Equal(3, Subs(Advise(Lineup(bench, exhausted), MatchMoment.Minute70, 0, 0)).Count);
        Assert.True(MatchAdvisor.MaxSubstitutions >= 3);
    }

    [Fact]
    public void Nobody_is_brought_on_twice_or_taken_off_twice()
    {
        var exhausted = Enumerable.Range(1, 10).Select(i => (i, P(Formation.All.First(f => f.Name == "4-4-2").Slots[i].Position, fitness: 50))).ToArray();
        var subs = Subs(Advise(Lineup([P(Position.ZM), P(Position.ST)], exhausted), MatchMoment.Minute70, 0, 3));
        Assert.Equal(subs.Count, subs.Select(s => s.Out!.Id).Distinct().Count());
        Assert.Equal(subs.Count, subs.Select(s => s.In!.Id).Distinct().Count());
    }

    [Fact]
    public void Behind_late_an_attacker_comes_on_for_a_defender()
    {
        var striker = P(Position.ST, level: 7);
        var sub = Assert.Single(Subs(Advise(Lineup([P(Position.IV), striker]), MatchMoment.Minute70, 0, 1)));
        Assert.Same(striker, sub.In);
        Assert.True(sub.Out!.MainPosition is Position.IV or Position.LAV or Position.RAV or Position.DM or Position.LI);
        // at half time one goal down is not enough for that
        Assert.Empty(Subs(Advise(Lineup([P(Position.IV), P(Position.ST)]), MatchMoment.HalfTime, 0, 1)));
        // two down: already at half time
        Assert.Single(Subs(Advise(Lineup([P(Position.ST)]), MatchMoment.HalfTime, 0, 2)));
    }

    [Fact]
    public void Narrow_lead_late_brings_on_a_bollwerk()
    {
        var plain = P(Position.IV);
        var bollwerk = P(Position.IV, skills: [(Skill.Zweikampf, 2), (Skill.Kopfball, 1), (Skill.Manndeckung, 1)]);
        var tiredMid = P(Position.ZM, fitness: 78); // not exhausted, but the most tired midfielder
        var sub = Assert.Single(Subs(Advise(Lineup([plain, bollwerk], (6, tiredMid)), MatchMoment.Minute70, 1, 0)));
        Assert.Same(bollwerk, sub.In);
        Assert.Same(tiredMid, sub.Out);
        // without a Bollwerk on the bench: no such change
        Assert.Empty(Subs(Advise(Lineup([plain], (6, P(Position.ZM, fitness: 78))), MatchMoment.Minute70, 1, 0)));
    }

    [Fact]
    public void Decided_match_gives_minutes_to_unhappy_young_and_out_of_form_players()
    {
        var unhappy = P(Position.ZM, sat: Satisfaction.Unzufrieden);
        var young = P(Position.ST, age: 19);
        var slump = P(Position.IV, form: 5);
        var happyVeteran = P(Position.ZM, age: 30);
        var subs = Subs(Advise(Lineup([happyVeteran, slump, young, unhappy]), MatchMoment.Minute70, 3, 0));
        Assert.Equal([unhappy, young, slump], subs.Select(s => s.In!).ToList()); // order: unhappy > young > form
        Assert.DoesNotContain(subs, s => s.In == happyVeteran);
        Assert.DoesNotContain(subs, s => s.Out!.MainPosition == Position.TW);
        // not when clearly behind: then the changes go towards scoring
        Assert.DoesNotContain(Subs(Advise(Lineup([unhappy]), MatchMoment.Minute70, 0, 3)), s => s.In == unhappy);
        // but not in a close match or at half time
        Assert.Empty(Subs(Advise(Lineup([unhappy]), MatchMoment.Minute70, 1, 1)));
        Assert.Empty(Subs(Advise(Lineup([unhappy]), MatchMoment.HalfTime, 3, 0)));
    }

    [Fact]
    public void Players_who_need_minutes_come_on_where_they_can_play()
    {
        var unhappyStriker = P(Position.ST, sat: Satisfaction.WillWeg);
        var sub = Assert.Single(Subs(Advise(Lineup([unhappyStriker]), MatchMoment.Minute70, 2, 0)));
        Assert.Equal(Position.ST, sub.Out!.MainPosition);
    }

    // ---------------------------------------------------------------- Bollwerk (guide)

    [Theory]
    [InlineData(3.5, 1, 1)]   // weak player: 1 point is enough for a Bollwerk
    [InlineData(3.5, 2, 2)]   //              2 for a Super-Bollwerk
    [InlineData(6.0, 1, 0)]   // strength < 7: Bollwerk from 2, Super from 3
    [InlineData(6.0, 2, 1)]
    [InlineData(6.0, 3, 2)]
    [InlineData(8.0, 3, 1)]   // strength < 10: 3 / 4
    [InlineData(8.0, 4, 2)]
    [InlineData(10.5, 3, 0)]  // otherwise 4 / 6
    [InlineData(10.5, 4, 1)]
    [InlineData(10.5, 6, 2)]
    public void Bollwerk_points_as_in_the_guide(double strength, int points, int expected)
    {
        var skills = new[] { Skill.Zweikampf, Skill.Kopfball, Skill.Ballbehauptung, Skill.Ballgewinne, Skill.Manndeckung, Skill.Antritt };
        var values = new List<(Skill, int)>();
        for (var i = 0; i < points; i++) values.Add((skills[i % skills.Length], 1));
        var p = P(Position.IV, skills: values.GroupBy(v => v.Item1).Select(g => (g.Key, g.Sum(x => x.Item2))).ToArray());
        Assert.Equal(expected, MatchAdvisor.BollwerkLevel(p, strength));
    }

    [Fact]
    public void Weaknesses_do_not_reduce_bollwerk_points()
    {
        var p = P(Position.IV, skills: [(Skill.Zweikampf, 2), (Skill.Kopfball, -2)]);
        Assert.Equal(1, MatchAdvisor.BollwerkLevel(p, 6.0)); // 2 points (the weakness counts 0)
    }
}
