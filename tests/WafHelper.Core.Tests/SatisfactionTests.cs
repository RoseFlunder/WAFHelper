using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

public class SatisfactionTests
{
    private static readonly Lazy<SaveGame?> Save = new(() => File.Exists(Fixtures.Oldenburg) ? SaveGameReader.Load(Fixtures.Oldenburg) : null);

    [Theory]
    [InlineData(Satisfaction.Gluecklich, 0.2)]
    [InlineData(Satisfaction.SehrZufrieden, 0.1)]
    [InlineData(Satisfaction.Zufrieden, 0.0)]
    [InlineData(Satisfaction.Unzufrieden, -1.0)]
    [InlineData(Satisfaction.WillWeg, -2.0)]
    public void Strength_effect_follows_the_guide(Satisfaction s, double effect) => Assert.Equal(effect, s.StrengthEffect());

    [Fact]
    public void Unhappy_player_loses_match_value_but_not_displayed_strength()
    {
        var happy = new Player { Id = 1, FirstName = "A", LastName = "B", Level = 6, MainPosition = Position.ZM, Form = 8, Condition = 100, Freshness = 100, Satisfaction = Satisfaction.Gluecklich };
        var unhappy = new Player { Id = 2, FirstName = "C", LastName = "D", Level = 6, MainPosition = Position.ZM, Form = 8, Condition = 100, Freshness = 100, Satisfaction = Satisfaction.WillWeg };
        var ev = new PlayerEvaluator();
        Assert.Equal(ev.EstimatedStrength(happy), ev.EstimatedStrength(unhappy));   // "Stä." as shown in the game
        Assert.Equal(2.2, ev.Rate(happy, Position.ZM).Value - ev.Rate(unhappy, Position.ZM).Value, 6);
    }

    [Fact]
    public void Save_has_all_five_levels_and_bluhm_is_happy()
    {
        if (Save.Value is null) return;
        var levels = Save.Value.Players.Values.GroupBy(p => p.Satisfaction).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(5, levels.Count);
        Assert.True(levels[Satisfaction.SehrZufrieden] > levels[Satisfaction.WillWeg]); // most players are satisfied
        Assert.Equal(Satisfaction.Gluecklich, Save.Value.Players[43104].Satisfaction);  // Bluhm: "+0.2" in his profile
        Assert.All(Save.Value.Players.Values, p => Assert.InRange(p.SatisfactionScore, 0, 24));
    }
}
