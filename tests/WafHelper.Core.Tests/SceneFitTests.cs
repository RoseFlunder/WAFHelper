using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit;

namespace WafHelper.Core.Tests;

public class SceneFitTests
{
    private static uint _id;

    private static (Player, Position) P(Position pos, params (Skill Skill, int Value)[] skills) => (new Player
    {
        Id = ++_id, FirstName = "X", LastName = $"P{_id}", MainPosition = pos, Level = 6,
        Skills = skills.ToDictionary(s => s.Skill, s => s.Value),
    }, pos);

    /// <summary>4-3-3 without any strengths or weaknesses.</summary>
    private static List<(Player, Position)> Plain() =>
    [
        P(Position.LAV), P(Position.IV), P(Position.IV), P(Position.RAV), P(Position.DM), P(Position.ZM), P(Position.OM),
        P(Position.LA), P(Position.ST), P(Position.RA),
    ];

    [Fact]
    public void A_team_without_strengths_fits_every_style_equally()
    {
        foreach (var f in SceneFit.All(Plain()))
            Assert.Equal(0, f.Fit, 9);
    }

    [Fact]
    public void Crossers_and_a_heading_striker_suit_high_balls()
    {
        var team = Plain();
        team[7] = P(Position.LA, (Skill.Flanken, 2));
        team[9] = P(Position.RA, (Skill.Flanken, 2));
        team[8] = P(Position.ST, (Skill.Kopfball, 2));
        var high = SceneFit.Fit(EngineStyle.HighCrosses, team);
        Assert.True(high.Fit > SceneFitTestsLimits.Clear, $"{high.Fit}");
        Assert.True(high.Fit > SceneFit.Fit(EngineStyle.LowCrosses, team).Fit);
        Assert.True(high.Fit > SceneFit.Fit(EngineStyle.Counter, team).Fit);
        Assert.Contains("ST", high.KeyChecks);
    }

    [Fact]
    public void Pace_suits_counters_unless_the_opponent_defends_with_pace()
    {
        var team = Plain();
        team[7] = P(Position.LA, (Skill.Schnelligkeit, 2));
        team[8] = P(Position.ST, (Skill.Schnelligkeit, 2));
        team[9] = P(Position.RA, (Skill.Schnelligkeit, 2));
        var alone = SceneFit.Fit(EngineStyle.Counter, team);
        Assert.True(alone.Fit > SceneFitTestsLimits.Clear, $"{alone.Fit}");
        Assert.Null(alone.Opponent);

        var fastBacks = Plain();
        fastBacks[1] = P(Position.IV, (Skill.Schnelligkeit, 2), (Skill.Zweikampf, 2));
        fastBacks[2] = P(Position.IV, (Skill.Schnelligkeit, 2), (Skill.Zweikampf, 2));
        var against = SceneFit.Fit(EngineStyle.Counter, team, fastBacks);
        Assert.NotNull(against.Opponent);
        Assert.True(against.Fit < alone.Fit);
    }

    [Fact]
    public void Shooters_in_midfield_suit_long_shots()
    {
        var team = Plain();
        team[5] = P(Position.ZM, (Skill.Schusskraft, 2), (Skill.Schusstechnik, 2));
        team[6] = P(Position.OM, (Skill.Schusskraft, 2), (Skill.Schusstechnik, 2));
        Assert.True(SceneFit.Fit(EngineStyle.LongShots, team).Fit > SceneFitTestsLimits.Clear);
        Assert.True(SceneFit.Fit(EngineStyle.LongShots, team).Fit > SceneFit.Fit(EngineStyle.HighCrosses, team).Fit);
    }
}

file static class SceneFitTestsLimits
{
    /// <summary>Clearly above the advisor's threshold.</summary>
    public const double Clear = TacticSettingsAdvisor.FitThreshold;
}
