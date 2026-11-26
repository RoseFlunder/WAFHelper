using WafHelper.Core.Coach;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>The suggested Ausrichtung stays within what the chosen philosophy allows on the tactics screen.</summary>
public class OrientationRangeTests(ITestOutputHelper output)
{
    [Fact]
    public void Ranges_as_on_the_tactics_screen()
    {
        Assert.Equal((0, 1), GuideData.OrientationRange(0));   // Bus vor dem Tor parken: Extrem … Äußerst defensiv
        Assert.Equal((0, 5), GuideData.OrientationRange(1));   // Spiel zerstören: Extrem defensiv … Neutral
        Assert.Equal((2, 6), GuideData.OrientationRange(3));   // Abgesichertes Aufbauspiel: Sehr defensiv … Vorsichtig offensiv
        Assert.Equal((2, 8), GuideData.OrientationRange(4));   // Ballbesitz: Sehr defensiv … Sehr offensiv
        Assert.Equal((4, 7), GuideData.OrientationRange(5));   // Kontrollierte Offensive: Vorsichtig defensiv … Offensiv
        Assert.Equal((8, 10), GuideData.OrientationRange(7));  // Direkter Angriff: Sehr … Extrem offensiv
        Assert.Equal((10, 10), GuideData.OrientationRange(8)); // Volle Attacke: only Extrem offensiv
        Assert.Equal((0, 10), GuideData.OrientationRange(-1)); // unknown: full range
    }

    [Fact]
    public void Advice_stays_within_the_philosophy()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        var ev = new PlayerEvaluator();
        var own = new LineupPlanner(ev).PlanAll(s.Squad)[0];
        var match = OpponentAnalysis.Build(s, today, ev, own);
        for (var philosophy = 0; philosophy < 9; philosophy++)
        {
            foreach (var fresh in new[] { 70.0, 95.0 })
            {
                var o = TacticSettingsAdvisor.Advise(own, match, philosophy, fresh, ev).Settings.Single(x => x.Key == "Orientation");
                var (min, max) = GuideData.OrientationRange(philosophy);
                output.WriteLine($"philosophy {philosophy}, freshness {fresh}: {o.Level} ({o.Value}) – {o.Reason}");
                Assert.InRange(o.Level, min, max);
            }
        }
    }
}
