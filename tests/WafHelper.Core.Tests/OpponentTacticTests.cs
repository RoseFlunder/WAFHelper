using WafHelper.Core.Coach;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Tactic advice against the next opponent (Preussen Dortmund 2) with the own training state from the save.</summary>
public class OpponentTacticTests(ITestOutputHelper output)
{
    private static readonly Lazy<SaveGame?> Save =
        new(() => File.Exists(Fixtures.Oldenburg) ? SaveGameReader.Load(Fixtures.Oldenburg) : null);

    private static (LineupProposal Own, OpponentAnalysis Match)? Plan()
    {
        if (Save.Value is not { } s) return null;
        var ev = new PlayerEvaluator();
        var own = new LineupPlanner(ev).PlanAll(s.Squad)[0];
        var match = OpponentAnalysis.Build(s, new DateOnly(2027, 9, 6), ev, own);
        return match is null ? null : (own, match);
    }

    [Fact]
    public void Analysis_knows_opponent_and_both_training_states()
    {
        if (Plan() is not { } p) return; // Spielstand nicht vorhanden
        Assert.Equal("Preussen Dortmund 2", p.Match.OpponentName);
        Assert.False(p.Match.IsHome);
        Assert.Equal(11, p.Match.Lineup.Count);
        Assert.Equal("3-4-2-1", p.Match.Formation);
        Assert.NotNull(p.Match.OpponentTactics);
        Assert.Equal(98, p.Match.OwnTactics!.CounterPressing);
        Assert.Equal(5, p.Match.Duels.Count);
    }

    [Fact]
    public void Recommends_a_trained_philosophy_and_respects_training_state()
    {
        if (Plan() is not { } p) return; // Spielstand nicht vorhanden
        var advice = TacticAdvisor.Advise(p.Own, p.Match);
        output.WriteLine($"Philosophie: {advice.Philosophy} ({advice.GamePhilosophy})");
        foreach (var r in advice.GamePhilosophyReasons) output.WriteLine("  • " + r);
        output.WriteLine("Pressing: " + advice.Pressing);
        output.WriteLine("Einsatz: " + advice.Einsatz);
        output.WriteLine("Flügel: " + advice.Fluegelspiel);
        foreach (var n in advice.MatchNotes) output.WriteLine("  ! " + n);

        // only philosophies the team has trained (own levels 40 100 78 58 13 98 100 99 75)
        Assert.NotNull(advice.GamePhilosophy);
        Assert.True(p.Match.OwnTactics!.PhilosophyLevels[advice.GamePhilosophy!.Value] >= TacticAdvisor.MinTrained);
        // no short build-up against Preussen's counter-pressing (98)
        Assert.DoesNotContain(advice.GamePhilosophy.Value, new[] { 4, 6 });
        // own pressing 52 → only at times, counter-pressing 98 → yes
        Assert.Contains("52", advice.Pressing);
        Assert.Contains("98", advice.Pressing);
        Assert.NotEmpty(advice.MatchNotes);
    }

    [Fact]
    public void Without_opponent_a_game_philosophy_is_still_recommended()
    {
        if (Plan() is not { } p) return; // Spielstand nicht vorhanden
        var plain = TacticAdvisor.Advise(p.Own);
        Assert.NotNull(plain.GamePhilosophy);
        Assert.Equal(WafHelper.Core.Localization.GameTerms.Philosophy(plain.GamePhilosophy!.Value), plain.Philosophy);
        Assert.Equal(9, plain.PhilosophyFits.Count);
        Assert.All(plain.PhilosophyFits, f => Assert.Null(f.Trained));
        Assert.Empty(plain.MatchNotes);
    }

    [Fact]
    public void Philosophies_know_their_skills()
    {
        Assert.Equal(9, GuideData.PhilosophySkills.Count);
        // "Defensiv mit langen Bällen": long balls onto tall target players who hold the ball
        Assert.Contains(Model.Skill.LangePaesse, GuideData.PhilosophySkills[2]);
        Assert.Contains(Model.Skill.Kopfball, GuideData.PhilosophySkills[2]);
        // "Ballbesitzfußball": safe passing
        Assert.Contains(Model.Skill.KurzePaesse, GuideData.PhilosophySkills[4]);
    }
}
