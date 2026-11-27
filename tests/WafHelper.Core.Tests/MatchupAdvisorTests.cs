using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Opponent-aware formation choice against Preussen Dortmund 2 (fixture save).</summary>
public class MatchupAdvisorTests(ITestOutputHelper output)
{
    private static (IReadOnlyList<LineupProposal> Proposals, OpponentAnalysis Match)? Setup()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return null;
        var ev = new PlayerEvaluator();
        var proposals = new LineupPlanner(ev).PlanAll(s.Squad);
        var match = OpponentAnalysis.Build(s, today, ev, null);
        return match is { Lineup.Count: 11 } ? (proposals, match) : null;
    }

    [Fact]
    public void Rates_every_formation_against_the_opponent()
    {
        if (Setup() is not var (proposals, match)) return;
        foreach (var p in proposals)
        {
            var r = MatchupAdvisor.Rate(p, match);
            string F(double? v) => v is { } x ? x.ToString("+0.0;-0.0") : "  · ";
            output.WriteLine($"{p.Formation.Name,-12} total {p.TotalValue,5:0.0} score {r.Score,5:0.0} | " +
                             string.Join(" | ", r.Sides.Select(sd => $"{"LCR"[sd.Side]} def {F(sd.Defence)} att {F(sd.Attack)}")));
            Assert.Equal(3, r.Sides.Count);
            Assert.True(r.Score <= p.TotalValue + MatchupAdvisor.AttackWeight * 10);
        }
    }

    [Fact]
    public void Chooses_within_tolerance_and_explains_a_change()
    {
        if (Setup() is not var (proposals, match)) return;
        var (ordered, reason, chosen) = MatchupAdvisor.Order(proposals, match);
        output.WriteLine($"best total: {proposals[0].Formation.Name} {proposals[0].TotalValue:0.0}");
        output.WriteLine($"chosen:     {ordered[0].Formation.Name} {ordered[0].TotalValue:0.0} score {chosen?.Score:0.0}");
        output.WriteLine(reason ?? "(no change)");

        Assert.Equal(proposals.Count, ordered.Count);
        Assert.Equal(proposals.ToHashSet(), ordered.ToHashSet());                       // a permutation
        Assert.True(ordered[0].TotalValue >= proposals[0].TotalValue - MatchupAdvisor.Tolerance);
        Assert.Equal(ordered[0] != proposals[0], reason is not null);                    // a change is explained
        Assert.Equal(proposals.Skip(1).Where(p => p != ordered[0]), ordered.Skip(1).Where(p => p != proposals[0]));
    }

    private static Player P(uint id, params (Skill Skill, int Value)[] skills) => new()
    {
        Id = id, FirstName = "X", LastName = $"P{id}", MainPosition = Position.ST, Level = 6,
        Skills = skills.ToDictionary(s => s.Skill, s => s.Value),
    };

    [Fact]
    public void Skill_edge_uses_the_engine_checks_of_each_position()
    {
        var slowBack = P(1, (Skill.Schnelligkeit, -1));
        var fastStriker = P(2, (Skill.Schnelligkeit, 2), (Skill.Kopfball, 1), (Skill.AlleinGegenTorwart, 1));
        var defending = MatchupAdvisor.SkillEdge([(slowBack, Position.IV)], [(fastStriker, Position.ST)], defending: true);
        Assert.True(defending < -0.4, $"{defending}");
        // the same pair with us attacking: exactly the opposite
        Assert.Equal(-defending, MatchupAdvisor.SkillEdge([(fastStriker, Position.ST)], [(slowBack, Position.IV)], defending: false), 9);

        // a centre back defends with Manndeckung first; a striker barely needs Dribbling
        var marker = P(3, (Skill.Manndeckung, 2));
        var header = P(4, (Skill.Kopfball, 2));
        var dribbler = P(5, (Skill.Dribbling, 2));
        Assert.True(MatchupAdvisor.SkillEdge([(marker, Position.IV)], [(P(6), Position.ST)], defending: true)
                    > MatchupAdvisor.SkillEdge([(header, Position.IV)], [(P(6), Position.ST)], defending: true));
        Assert.True(MatchupAdvisor.SkillEdge([(P(7), Position.IV)], [(dribbler, Position.ST)], defending: true) > -0.1);
        // on the wing the same dribbler counts more
        Assert.True(MatchupAdvisor.SkillEdge([(P(7), Position.LAV)], [(dribbler, Position.LA)], defending: true)
                    < MatchupAdvisor.SkillEdge([(P(7), Position.IV)], [(dribbler, Position.ST)], defending: true));
        Assert.Equal(0, MatchupAdvisor.SkillEdge([], [(fastStriker, Position.ST)], defending: true));
    }

    [Fact]
    public void Engine_relevance_differs_by_position()
    {
        Assert.True(EngineData.Relevance(Position.TW, Skill.Paraden) > 0.9);
        Assert.Equal(0, EngineData.Relevance(Position.TW, Skill.Abstoesse));
        Assert.Equal(0, EngineData.Relevance(Position.ST, Skill.Ausdauer));
        Assert.Equal(0, EngineData.Relevance(Position.DM, Skill.Freistoesse)); // set pieces are left to the taker
        // centre backs head the ball and start the build-up; strikers are checked on heading most
        Assert.Equal(1, EngineData.Relevance(Position.IV, Skill.Kopfball));
        Assert.True(EngineData.Relevance(Position.IV, Skill.Aufbauspiel) > 0.8);
        Assert.Equal(1, EngineData.Relevance(Position.ST, Skill.Kopfball));
        // crosses come from the wings, long balls from deep
        Assert.True(EngineData.Relevance(Position.LA, Skill.Flanken) > 2 * EngineData.Relevance(Position.ST, Skill.Flanken));
        Assert.True(EngineData.Relevance(Position.DM, Skill.LangePaesse) > EngineData.Relevance(Position.OM, Skill.LangePaesse));
        // left and right are pooled
        Assert.Equal(EngineData.Relevance(Position.LAV, Skill.Flanken), EngineData.Relevance(Position.RAV, Skill.Flanken));
    }

    [Fact]
    public void Without_opponent_lineup_the_order_is_unchanged()
    {
        if (Setup() is not var (proposals, _)) return;
        var (ordered, reason, chosen) = MatchupAdvisor.Order(proposals, null);
        Assert.Same(proposals, ordered);
        Assert.Null(reason);
        Assert.Null(chosen);
    }

    [Fact]
    public void Explanation_is_localised()
    {
        if (Setup() is not var (proposals, match)) return;
        try
        {
            Loc.SetLanguage("en");
            var (_, reason, _) = MatchupAdvisor.Order(proposals, match);
            if (reason is not null) Assert.StartsWith("Against ", reason);
        }
        finally { Loc.SetLanguage("de"); }
    }
}
