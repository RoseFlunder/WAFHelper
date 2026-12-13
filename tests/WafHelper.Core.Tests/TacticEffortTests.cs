using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

/// <summary>Effort ("Aufwand") always costs: a clearly stronger team doesn't need "Volle Attacke".</summary>
public class TacticEffortTests
{
    // Bus, Spiel zerstören, lange Bälle, Abgesichert, Ballbesitz, Kontr. Offensive, kurze Pässe, Direkt, Volle Attacke
    private const int KurzePaesse = 6, Direkt = 7, VolleAttacke = 8;

    private static readonly DateOnly Day = new(2028, 4, 29);

    /// <summary>All nine philosophies trained to 90 % with the same skill fit (2 stars), optionally one better.</summary>
    private static List<PhilosophyFit> Fits(int? better = null, int betterSum = 16) =>
        Enumerable.Range(0, 9).Select(i => new PhilosophyFit(i, i == better ? betterSum : 8, 90)).ToList();

    private static OpponentAnalysis Match(double own, double opponent, int? daysToNext = null) => new()
    {
        Match = new Fixture(Day, 1, 2, 0, 0, 0),
        FollowingMatch = daysToNext is { } d ? new Fixture(Day.AddDays(d), 3, 1, 0, 0, 0) : null,
        Opponent = 2,
        OpponentName = "Gegner",
        Duels = [new LineDuel(OpponentAnalysis.DuelTotal, own, opponent)],
    };

    [Fact]
    public void Clearly_stronger_fresh_team_plays_controlled_attack_not_full_attack()
    {
        var (choice, _) = TacticAdvisor.ChoosePhilosophy(Fits(), null, Match(7.0, 6.0));
        Assert.Equal(KurzePaesse, choice);
        Assert.True(GuideData.PhilosophyEffort[choice] <= 3);
    }

    [Fact]
    public void Clearly_better_skills_can_still_justify_more_effort_when_fresh()
    {
        var (choice, _) = TacticAdvisor.ChoosePhilosophy(Fits(better: Direkt), null, Match(7.0, 6.0));
        Assert.Equal(Direkt, choice);
    }

    [Fact]
    public void Tired_team_drops_the_high_effort_choice_and_says_why()
    {
        var (choice, reasons) = TacticAdvisor.ChoosePhilosophy(Fits(better: Direkt), null, Match(7.0, 6.0), avgFresh: 75);
        Assert.NotEqual(Direkt, choice);
        Assert.True(GuideData.PhilosophyEffort[choice] < GuideData.PhilosophyEffort[Direkt]);
        Assert.Contains(reasons, r => r.Contains(new PhilosophyFit(Direkt, 0, 0).Name));
    }

    [Fact]
    public void English_week_saves_energy_too()
    {
        var (choice, reasons) = TacticAdvisor.ChoosePhilosophy(Fits(better: Direkt), null, Match(7.0, 6.0, daysToNext: 3));
        Assert.NotEqual(Direkt, choice);
        Assert.Contains(Loc.F("TPhil_Congested", 3), reasons);
    }

    [Fact]
    public void Full_attack_needs_far_better_skills()
    {
        var (choice, _) = TacticAdvisor.ChoosePhilosophy(Fits(better: VolleAttacke, betterSum: 12), null, Match(7.5, 6.0));
        Assert.NotEqual(VolleAttacke, choice);
    }

    [Fact]
    public void Effort_weight_grows_with_tiredness_low_condition_and_congestion()
    {
        var fresh = TacticAdvisor.EffortWeight(95, 95, false);
        Assert.True(TacticAdvisor.EffortWeight(75, 95, false) > fresh);
        Assert.True(TacticAdvisor.EffortWeight(95, 70, false) > fresh);
        Assert.True(TacticAdvisor.EffortWeight(95, 95, true) > fresh);
    }

    [Fact]
    public void Match_effort_is_high_only_when_it_pays()
    {
        var high = TacticAdvisor.MatchEffort(95, 95, Match(6.5, 6.4));
        var weaker = TacticAdvisor.MatchEffort(95, 95, Match(7.0, 6.0));
        var congested = TacticAdvisor.MatchEffort(95, 95, Match(6.5, 6.4, daysToNext: 2));
        var tired = TacticAdvisor.MatchEffort(65, 95, Match(6.5, 6.4));
        Assert.StartsWith(Loc.T("Effort_High"), high);
        Assert.StartsWith(Loc.T("Effort_Normal"), weaker);
        Assert.Contains(Loc.T("Effort_WeakerOpponent"), weaker);
        Assert.StartsWith(Loc.T("Effort_Normal"), congested);
        Assert.StartsWith(Loc.T("Effort_Low"), tired);
    }
}
