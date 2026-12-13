using WafHelper.Core.Coach;
using WafHelper.Core.Model;

namespace WafHelper.Core.Tests;

/// <summary>Unhappy players start when the next opponent leaves room for it (rotation budget).</summary>
public class RotationTests
{
    private static readonly Formation Formation = Formation.All[0];

    /// <summary>Two players per slot of the formation: a first choice (level 7) and a backup (level 6).</summary>
    private static List<Player> Squad()
    {
        var squad = new List<Player>();
        uint id = 1;
        foreach (var level in new[] { 7, 6 })
            foreach (var slot in Formation.Slots)
                squad.Add(new Player
                {
                    Id = id++, FirstName = "F" + id, LastName = "L" + id, Level = level, MainPosition = slot.Position,
                    Form = 8, Condition = 100, Freshness = 100,
                }.WithSatisfaction(Satisfaction.SehrZufrieden));
        return squad;
    }

    /// <summary>The squad with one outfield backup made unhappy.</summary>
    private static (List<Player> Squad, Player Unhappy) WithUnhappyBackup(Satisfaction level = Satisfaction.Unzufrieden)
    {
        var squad = Squad();
        var backup = squad.Last(p => p.Level == 6 && p.MainPosition != Position.TW);
        var unhappy = backup.WithSatisfaction(level);
        return (squad.Select(p => p.Id == backup.Id ? unhappy : p).ToList(), unhappy);
    }

    private static readonly LineupPlanner Planner = new(new PlayerEvaluator());

    private static bool Starts(LineupProposal p, Player player) => p.StartingEleven.Any(a => a.Player.Id == player.Id);

    [Fact]
    public void Without_rotation_the_unhappy_backup_only_gets_the_bench()
    {
        var (squad, unhappy) = WithUnhappyBackup();
        var plan = Planner.Plan(Formation, squad);
        Assert.False(Starts(plan, unhappy));
        Assert.Contains(plan.Bench, b => b.Player.Id == unhappy.Id);
    }

    [Fact]
    public void With_budget_the_unhappy_backup_starts_on_his_own_position()
    {
        var (squad, unhappy) = WithUnhappyBackup();
        var plan = Planner.Plan(Formation, squad, new RotationPolicy(5, 1));
        var slot = Assert.Single(plan.StartingEleven, a => a.Player.Id == unhappy.Id);
        Assert.Equal(unhappy.MainPosition, slot.Slot.Position);
        Assert.Contains(plan.Notes, n => n.Contains(unhappy.ShortName));
        // no "is unhappy, −1" warning for a player we started on purpose
        Assert.DoesNotContain(plan.Notes, n => n.Contains(unhappy.ShortName) && n.Contains("-1"));
    }

    [Fact]
    public void Too_small_a_budget_keeps_the_strongest_eleven()
    {
        var (squad, unhappy) = WithUnhappyBackup();
        var plan = Planner.Plan(Formation, squad, new RotationPolicy(0.05, 1));
        Assert.False(Starts(plan, unhappy));
    }

    [Fact]
    public void Swap_limit_and_urgency_order_are_respected()
    {
        var squad = Squad();
        var backups = squad.Where(p => p.Level == 6 && p.MainPosition != Position.TW).Take(3).ToList();
        var levels = new[] { Satisfaction.Unzufrieden, Satisfaction.WillWeg, Satisfaction.Unzufrieden };
        var changed = backups.Select((p, i) => p.WithSatisfaction(levels[i])).ToList();
        squad = squad.Select(p => changed.FirstOrDefault(c => c.Id == p.Id) ?? p).ToList();

        var plan = Planner.Plan(Formation, squad, new RotationPolicy(10, 1));
        var started = changed.Where(p => Starts(plan, p)).ToList();
        Assert.Equal(Satisfaction.WillWeg, Assert.Single(started).Satisfaction); // most urgent first
    }

    [Fact]
    public void Tired_players_and_goalkeepers_are_not_rotated_in()
    {
        var (squad, unhappy) = WithUnhappyBackup();
        var tired = new Player
        {
            Id = unhappy.Id, FirstName = unhappy.FirstName, LastName = unhappy.LastName, Level = unhappy.Level,
            MainPosition = unhappy.MainPosition, Form = 8, Condition = 60, Freshness = 60,
        }.WithSatisfaction(Satisfaction.Unzufrieden);
        squad = squad.Select(p => p.Id == tired.Id ? tired : p).ToList();
        Assert.False(Starts(Planner.Plan(Formation, squad, new RotationPolicy(5, 1)), tired));

        var keeper = new Player { Id = 99, FirstName = "T", LastName = "W", MainPosition = Position.TW }.WithSatisfaction(Satisfaction.WillWeg);
        Assert.Equal(0, LineupPlanner.StartNeed(keeper));
    }

    [Fact]
    public void Start_need_ranks_by_mood()
    {
        Player Zm(Satisfaction s) => new Player { Id = 1, FirstName = "A", LastName = "B", MainPosition = Position.ZM }.WithSatisfaction(s);
        Assert.Equal(3, LineupPlanner.StartNeed(Zm(Satisfaction.WillWeg)));
        Assert.Equal(2, LineupPlanner.StartNeed(Zm(Satisfaction.Unzufrieden)));
        Assert.Equal(0, LineupPlanner.StartNeed(Zm(Satisfaction.Zufrieden)));    // middle of the bar
        Assert.Equal(0, LineupPlanner.StartNeed(Zm(Satisfaction.Gluecklich)));
        var atRisk = Zm(Satisfaction.Zufrieden);
        atRisk.SatisfactionScore = (int)Satisfaction.Zufrieden * 5;                // bottom of "zufrieden"
        Assert.Equal(1, LineupPlanner.StartNeed(atRisk));
    }

    [Theory]
    [InlineData(RotationMode.Off, 2.0, 0)]
    [InlineData(RotationMode.Balanced, 1.0, 2)]
    [InlineData(RotationMode.Balanced, 0.0, 1)]
    [InlineData(RotationMode.Balanced, null, 1)]
    [InlineData(RotationMode.Balanced, -1.0, 0)]
    [InlineData(RotationMode.Generous, 1.0, 3)]
    [InlineData(RotationMode.Generous, -1.0, 1)]
    public void Policy_follows_the_gap_to_the_opponent(RotationMode mode, double? gap, int swaps) =>
        Assert.Equal(swaps, RotationPolicy.For(mode, gap).MaxSwaps);
}
