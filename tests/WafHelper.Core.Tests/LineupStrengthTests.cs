using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>
/// Strength on the assigned position as the game's lineup screen shows it (Oldenburg vs. Preussen Dortmund 2,
/// 26.11.2026), including secondary positions (Punz LA→ST, Makowski ZM→LM) and an unfamiliar one (Loch RA→RAV).
/// The lineup screen also lowers a value when the player stands off the position's ideal spot: Keitel (6.6) and
/// Oseguera (6.3) did, so their ideal-spot values from the game's strength table are used (7.0, 6.68); Ayden
/// (6.9 off-spot, not in the table) is left out.
/// </summary>
public class LineupStrengthTests(ITestOutputHelper output)
{
    // (player id, position on the lineup screen, game value)
    public static readonly (uint Id, Position Pos, double Game)[] Reference =
    [
        (39353, Position.TW, 6.9), (43104, Position.LAV, 7.0), (39345, Position.RAV, 7.0), (41177, Position.IV, 6.7),
        (39344, Position.IV, 5.8), (39341, Position.DM, 6.0), (37620, Position.LM, 5.8), (39346, Position.RM, 6.9),
        (43168, Position.ZM, 6.2), (39362, Position.OM, 5.0), (39350, Position.ST, 6.7),
        (443615, Position.TW, 6.7), (443614, Position.RAV, 6.0), (42962, Position.IV, 7.0), (43065, Position.LAV, 5.7),
        (430374, Position.RM, 5.9), (41691, Position.ZM, 6.7), (38005, Position.ZM, 5.7), (42018, Position.LM, 6.2),
        (43057, Position.HS, 6.68), (443610, Position.ST, 7.4),
        // second lineup screen (26.11.2026): Oldenburg players moved out of position
        (41177, Position.RAV, 5.9), (39345, Position.IV, 4.8), (39346, Position.DM, 6.0),
        (39341, Position.RM, 4.9), (39350, Position.OM, 5.3), (39362, Position.ST, 3.9),
    ];

    [Fact]
    public void Strength_on_position_matches_lineup_screen()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return;
        var s = SaveGameReader.Load(Fixtures.Oldenburg);
        var ev = new PlayerEvaluator();
        var errors = new List<double>();
        foreach (var (id, pos, game) in Reference)
        {
            var p = s.Players[id];
            var est = ev.StrengthOn(p, pos);
            errors.Add(Math.Abs(est - game));
            output.WriteLine($"{p.ShortName,-22} {p.MainPosition,-3}→{pos,-3} {ev.Rate(p, pos).Fit,-5} Stufe {p.Level}  ours {est:0.00}  game {game:0.0}  Δ {est - game:+0.00;-0.00}");
        }
        output.WriteLine($"mean error {errors.Average():0.00}, max {errors.Max():0.00}");
        Assert.True(errors.Average() < 0.08);
        Assert.True(errors.Max() < 0.25);
    }
}
