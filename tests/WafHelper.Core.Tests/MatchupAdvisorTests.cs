using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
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
