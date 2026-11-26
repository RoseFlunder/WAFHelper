using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Philosophy skill fit for the lineup set in the game (team record) against the game's star rating on the tactics
/// screen (26.11.2026) for all 9 philosophies.
/// </summary>
public class PhilosophyFitTests(ITestOutputHelper output)
{
    [Fact]
    public void Rates_philosophies_with_the_game_stars()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return;
        var s = SaveGameReader.Load(Fixtures.Oldenburg);
        var sheet = s.TeamSheets[s.OwnTeam];
        var ev = new PlayerEvaluator();
        var slots = new List<SlotAssignment>();
        for (var i = 0; i < 11; i++)
        {
            var p = s.Players[sheet.Lineup[i]];
            var (x, y) = sheet.LineupPositions[i];
            var pos = PitchZones.PositionAt(x, y);
            slots.Add(new SlotAssignment(new FormationSlot(pos, x / 1000.0, 1 - y / 1000.0), p, ev.Rate(p, pos), PlayerTypeEstimator.Estimate(p)));
            output.WriteLine($"{pos,-3} {p.ShortName}");
        }
        var proposal = new LineupProposal(new Formation("ingame", slots.Select(a => a.Slot).ToList()), slots, [], 0,
            new Dictionary<PlayerType, int>(), []);
        var advice = TacticAdvisor.Advise(proposal);
        foreach (var f in advice.PhilosophyFits)
            output.WriteLine($"{f.SkillSum,3}  {f.StarText}  {f.Name}");

        // Bus, Spiel zerstören, lange Bälle, Abgesichert, Ballbesitz, Kontr. Offensive, kurze Pässe, Direkt, Volle Attacke
        int[] gameStars = [2, 2, 2, 1, 1, 1, 2, 2, 3];
        Assert.Equal(gameStars, advice.PhilosophyFits.OrderBy(f => f.Index).Select(f => f.Stars));
    }

    /// <summary>The game's lane numbers for this lineup against Preussen Dortmund 2 (tactics screen, 26.11.2026).</summary>
    [Fact]
    public void Lane_advantages_rank_like_the_game()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return;
        var s = SaveGameReader.Load(Fixtures.Oldenburg);
        var sheet = s.TeamSheets[s.OwnTeam];
        var ev = new PlayerEvaluator();
        var slots = new List<SlotAssignment>();
        for (var i = 0; i < 11; i++)
        {
            var p = s.Players[sheet.Lineup[i]];
            var (x, y) = sheet.LineupPositions[i];
            var pos = PitchZones.PositionAt(x, y);
            slots.Add(new SlotAssignment(new FormationSlot(pos, x / 1000.0, 1 - y / 1000.0), p, ev.Rate(p, pos), PlayerTypeEstimator.Estimate(p)));
        }
        var own = new LineupProposal(new Formation("ingame", slots.Select(a => a.Slot).ToList()), slots, [], 0,
            new Dictionary<PlayerType, int>(), []);
        var match = OpponentAnalysis.Build(s, new DateOnly(2027, 9, 6), ev, own)!;
        var settings = TacticSettingsAdvisor.Advise(own, match, 5, 80, ev);
        double[] game = [0.2, -0.4, -1.6, 0.1, 0.9];
        foreach (var l in settings.Lanes) output.WriteLine($"{l.Name,-14} {l.Advantage,6:+0.00;-0.00}  game {game[l.Index],5:+0.0;-0.0}  {l.Percent,3} %");
        foreach (var a in settings.Settings) output.WriteLine($"{a.Name,-28} {a.Value}  – {a.Reason}");
        output.WriteLine($"Seitenwechsel: {settings.SideSwitch} – {settings.SideSwitchReason}");

        var adv = settings.Lanes.Select(l => l.Advantage).ToArray();
        Assert.Equal(2, Array.IndexOf(adv, adv.Min()));   // centre is the weakest lane
        Assert.True(adv[4] > adv[3] && adv[3] > adv[1]);   // right wing > right > left, as in the game
        Assert.Equal(100, settings.Lanes.Sum(l => l.Percent));
    }
}
