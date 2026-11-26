using WafHelper.Core.Coach;
using WafHelper.Core.Model;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Task suggestions ("Aufgaben verteilen") for the recommended Oldenburg eleven (fixture save).</summary>
public class TaskAdvisorTests(ITestOutputHelper output)
{
    [Fact]
    public void Suggests_every_task_from_the_starting_eleven()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        var proposal = new LineupPlanner(new PlayerEvaluator()).PlanAll(s.Squad)[0];
        var tasks = TaskAdvisor.Advise(proposal, s.GameDate);
        foreach (var t in tasks)
            output.WriteLine($"{t.TaskText,-34} {t.Player.ShortName,-24} ({t.Reason}){(t.Alternative is { } a ? $" · alt. {a.ShortName}" : "")}");

        Assert.Equal(Enum.GetValues<TeamTask>().Length, tasks.Count);
        var eleven = proposal.StartingEleven.Select(a => a.Player).ToHashSet();
        Assert.All(tasks, t => Assert.Contains(t.Player, eleven));
        Assert.All(tasks, t => Assert.NotEqual(t.Player, t.Alternative));

        var byTask = tasks.ToDictionary(t => t.Task);
        Assert.NotEqual(Position.TW, byTask[TeamTask.NotfallTorwart].Player.MainPosition);
        var defenders = proposal.StartingEleven.Where(a => a.Slot.Position.LineOf() == Line.Abwehr || a.Slot.Position == Position.DM)
            .Select(a => a.Player).ToHashSet();
        Assert.Contains(byTask[TeamTask.Abwehrchef].Player, defenders);

        // the set-piece skill dominates: nobody in the eleven is better at it than the suggested taker
        foreach (var (task, skill) in new[] { (TeamTask.Elfmeter, Skill.Elfmeter), (TeamTask.EckenLinks, Skill.Ecken),
                     (TeamTask.EckenRechts, Skill.Ecken), (TeamTask.FreistossLinks, Skill.Freistoesse), (TeamTask.Einwuerfe, Skill.Einwuerfe) })
        {
            var best = proposal.StartingEleven.Where(a => a.Slot.Position != Position.TW).Max(a => a.Player.SkillValue(skill));
            Assert.Equal(best, byTask[task].Player.SkillValue(skill));
        }
    }

    [Fact]
    public void Corners_prefer_the_foot_that_curls_towards_goal()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        var proposal = new LineupPlanner(new PlayerEvaluator()).PlanAll(s.Squad)[0];
        var tasks = TaskAdvisor.Advise(proposal).ToDictionary(t => t.Task);
        var left = tasks[TeamTask.EckenLinks].Player;
        var right = tasks[TeamTask.EckenRechts].Player;
        // with equal corner skill a right-footed player takes the left corners and a left-footed one the right corners
        if (left.SkillValue(Skill.Ecken) == right.SkillValue(Skill.Ecken) && left != right)
        {
            Assert.True(left.Foot >= 2, $"{left.ShortName} foot {left.Foot}");
            Assert.True(right.Foot <= 2, $"{right.ShortName} foot {right.Foot}");
        }
    }

    [Fact]
    public void Too_few_players_give_no_tasks()
    {
        var empty = new LineupProposal(Formation.All[0], [], [], 0, new Dictionary<PlayerType, int>(), []);
        Assert.Empty(TaskAdvisor.Advise(empty));
    }
}
