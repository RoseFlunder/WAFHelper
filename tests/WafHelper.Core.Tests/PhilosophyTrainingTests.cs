using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit;

namespace WafHelper.Core.Tests;

public class PhilosophyTrainingTests
{
    private const int Ballbesitz = 4; // Kurze Pässe, Technik, Kopfball, Stellungsspiel, Antritt, Aufbauspiel, Kreativität

    [Fact]
    public void Bonus_only_for_philosophy_skills_that_are_useful_on_the_position()
    {
        Assert.True(TrainingAdvisor.FitsPhilosophy(Position.IV, Skill.Aufbauspiel, Ballbesitz));
        // Aufbauspiel is worthless for a striker – no bonus just for the stars
        Assert.False(TrainingAdvisor.FitsPhilosophy(Position.ST, Skill.Aufbauspiel, Ballbesitz));
        Assert.False(TrainingAdvisor.FitsPhilosophy(Position.IV, Skill.Manndeckung, Ballbesitz)); // not a philosophy skill
        Assert.False(TrainingAdvisor.FitsPhilosophy(Position.IV, Skill.Aufbauspiel, null));

        Assert.Equal(EngineData.TrainingWeight(Position.IV, Skill.Aufbauspiel) + TrainingAdvisor.PhilosophyBonus,
            TrainingAdvisor.Weight(Position.IV, Skill.Aufbauspiel, Ballbesitz), 9);
        Assert.Equal(EngineData.TrainingWeight(Position.IV, Skill.Manndeckung),
            TrainingAdvisor.Weight(Position.IV, Skill.Manndeckung, Ballbesitz), 9);
    }

    [Fact]
    public void Philosophy_skills_move_up_in_the_goals_and_say_why()
    {
        var p = new Player { Id = 1, FirstName = "X", LastName = "Y", MainPosition = Position.IV, Level = 6 };
        var today = new DateOnly(2027, 9, 1);
        var without = TrainingAdvisor.ForPlayer(p, today: today).Goals;
        var with = TrainingAdvisor.ForPlayer(p, today: today, philosophy: Ballbesitz).Goals;

        var stellung = with.SingleOrDefault(g => g.Skill == Skill.Stellungsspiel);
        Assert.NotNull(stellung);
        // the gain grows by exactly the bonus share of the weight
        var w = EngineData.TrainingWeight(Position.IV, Skill.Stellungsspiel);
        if (without.SingleOrDefault(g => g.Skill == Skill.Stellungsspiel) is { } before)
            Assert.Equal(before.Gain * (w + TrainingAdvisor.PhilosophyBonus) / w, stellung.Gain, 9);
        else
            Assert.True(stellung.Gain >= without.Min(g => g.Gain)); // moved into the top five
        Assert.Contains("„", stellung.Reason);
        Assert.DoesNotContain(with.Where(g => !GuideData.PhilosophySkills[Ballbesitz].Contains(g.Skill)), g => g.Reason.Contains("„"));
    }
}
