using System.Diagnostics;
using WafHelper.Core.Model;
using WafHelper.Core.Save;
using Xunit.Abstractions;

namespace WafHelper.Core.Tests;

/// <summary>Current training goals from the save's training table, checked against the in-game profiles (26.11.2026).</summary>
public class TrainingTableTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(39350u, Skill.Kreativitaet, 82)]   // Božić: Kreativität +, 82 %
    [InlineData(39362u, Skill.KurzePaesse, 16)]    // Ilić: Kurze Pässe +, 16 %
    [InlineData(43168u, Skill.Ausdauer, 49)]       // Sinn: Ausdauer +, 49 %
    [InlineData(39355u, Skill.FreistoesseTorwart, 90)] // Vukić (TW): Freistöße --, 90 % – the goalkeeper's free kicks
    public void Current_goal_matches_the_player_profile(uint id, Skill skill, int progress)
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        Assert.True(s.TrainingGoals.TryGetValue(id, out var goal));
        Assert.Equal(skill, goal.Skill);
        Assert.Equal(progress, goal.Progress);
        Assert.NotNull(goal.Date);
        Assert.True(goal.Date <= s.GameDate && goal.Date > s.GameDate!.Value.AddDays(-30)); // last training update
    }

    [Fact]
    public void Every_squad_player_has_a_goal()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        foreach (var p in s.Squad)
            output.WriteLine(s.TrainingGoals.TryGetValue(p.Id, out var g)
                ? $"{p.ShortName,-24} {g.Skill.Text(),-20} {g.Progress,3} %"
                : $"{p.ShortName,-24} –");
        Assert.Equal(s.Squad.Count, s.TrainingGoals.Count);
        Assert.All(s.TrainingGoals.Keys, id => Assert.Contains(s.Squad, p => p.Id == id));
    }

    [Fact]
    public void Decoder_rejects_other_ids_and_implausible_entries()
    {
        // Božić's entry from the save: id, JD 2461654, 82, 82, skill 23, 94, 94, 23, 0
        byte[] e = [0xB6, 0x99, 0, 0, 0xD6, 0x8F, 0x25, 0, 0x52, 0x52, 0x17, 0x5E, 0x5E, 0x17, 0, 0xD5];
        var goal = TrainingTable.Decode(e, 39350);
        Assert.Equal(Skill.Kreativitaet, goal?.Skill);
        Assert.Equal(82, goal?.Progress);
        Assert.Equal(RecordLayout.JulianToDate(2461654), goal?.Date);
        Assert.Null(TrainingTable.Decode(e, 39351));
        var bad = (byte[])e.Clone(); bad[10] = 40;
        Assert.Null(TrainingTable.Decode(bad, 39350));
        bad = (byte[])e.Clone(); bad[9] = 101;
        Assert.Null(TrainingTable.Decode(bad, 39350));
    }

    [Fact]
    public void Compares_the_game_goal_with_the_recommendation()
    {
        if (Fixtures.OldenburgSave.Value is not { GameDate: { } today } s) return;
        foreach (var p in s.Squad)
        {
            var plan = Coach.TrainingAdvisor.ForPlayer(p, today: today);
            var check = Coach.TrainingAdvisor.Check(plan, s.TrainingGoals[p.Id]);
            output.WriteLine($"{p.ShortName,-24} {s.TrainingGoals[p.Id].Skill.Text(),-18} {s.TrainingGoals[p.Id].Progress,3} % → {check.Verdict,-10} {check.Text}");
            Assert.NotEqual(Coach.GoalVerdict.Unknown, check.Verdict);
            if (check.Verdict == Coach.GoalVerdict.Switch) Assert.True(s.TrainingGoals[p.Id].Progress < Coach.TrainingAdvisor.KeepFromProgress);
        }
        // a far advanced goal is never switched, a goal equal to the top recommendation always fits
        var bozic = s.Players[39350];
        var plan2 = Coach.TrainingAdvisor.ForPlayer(bozic, today: today);
        Assert.Equal(Coach.GoalVerdict.Matches, Coach.TrainingAdvisor.Check(plan2, new CurrentTrainingGoal(Skill.Fangsicherheit, 80, today)).Verdict);
        Assert.Equal(Coach.GoalVerdict.Switch, Coach.TrainingAdvisor.Check(plan2, new CurrentTrainingGoal(Skill.Fangsicherheit, 10, today)).Verdict);
        Assert.Equal(Coach.GoalVerdict.Matches, Coach.TrainingAdvisor.Check(plan2, new CurrentTrainingGoal(plan2.Goals[0].Skill, 0, today)).Verdict);
        Assert.Equal(Coach.GoalVerdict.Unknown, Coach.TrainingAdvisor.Check(plan2, null).Verdict);
    }

    [Fact]
    public void Reading_the_table_is_fast()
    {
        if (!File.Exists(Fixtures.Oldenburg) || Fixtures.OldenburgSave.Value is not { } s) return;
        var data = SaveGameReader.Decompress(File.ReadAllBytes(Fixtures.Oldenburg));
        var sw = Stopwatch.StartNew();
        var goals = TrainingTable.Read(data, s.Squad.Select(p => p.Id).ToList());
        output.WriteLine($"{goals.Count} goals in {sw.ElapsedMilliseconds} ms ({data.Length / 1_000_000} MB)");
        Assert.Equal(s.Squad.Count, goals.Count);
    }
}

/// <summary>Development matrix (record bytes 184–236) against the "Trainingsziel ändern" screens of 27.11.2026.</summary>
public class SkillMatrixTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void Bluhm_and_Fritsche_match_the_game()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        var bluhm = s.Players[43104];
        Assert.Equal([Model.Skill.Einwuerfe, Model.Skill.Zweikampf, Model.Skill.Aufbauspiel, Model.Skill.Ballgewinne],
            bluhm.SkillOptions.Where(o => o.State == Model.SkillOptionState.Learned).Select(o => o.Skill));
        Assert.Contains(Model.Skill.Stellungsspiel, bluhm.ChoosableSkills);
        Assert.Contains(Model.Skill.Antritt, bluhm.ChoosableSkills);
        Assert.Contains(Model.Skill.Kopfball, bluhm.ChoosableSkills);
        Assert.DoesNotContain(Model.Skill.Flanken, bluhm.ChoosableSkills); // faded node

        var fritsche = s.Players[39345];
        Assert.Equal([Model.Skill.Flanken], fritsche.ChoosableSkills);
        Assert.Contains(fritsche.SkillOptions, o => o.Skill == Model.Skill.Zweikampf && o.State == Model.SkillOptionState.LearnedTwice);
        var plan = Coach.TrainingAdvisor.ForPlayer(fritsche);
        output.WriteLine(string.Join(", ", plan.Goals.Select(g => $"{g.Skill} {g.Current}→{g.Target}")));
        output.WriteLine(string.Join(" | ", plan.Hints));
        // weaknesses are always allowed, strengths only from the matrix: no Ausdauer, Technik, Torriecher yet
        Assert.All(plan.Goals, g => Assert.True(g.Current < 0 || g.Skill == Model.Skill.Flanken, g.Skill.ToString()));
        Assert.Contains(plan.Goals, g => g.Skill == Model.Skill.Uebersicht);
    }

    [Fact]
    public void Every_current_goal_is_choosable_or_a_weakness()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        foreach (var p in s.Squad.Where(p => s.TrainingGoals.ContainsKey(p.Id)))
        {
            var goal = s.TrainingGoals[p.Id].Skill;
            output.WriteLine($"{p.ShortName,-24} {goal,-18} {p.SkillValue(goal),2} options: {string.Join(" ", p.SkillOptions.Select(o => $"{o.Skill}:{(int)o.State}"))}");
            Assert.True(p.SkillValue(goal) < 0 || p.ChoosableSkills.Contains(goal), $"{p.ShortName}: {goal}");
        }
    }
}

/// <summary>Skill slots 14/15 and 19/20: field-player skill first (only field players hold 14 and 19).</summary>
public class SkillSlotTests
{
    [Fact]
    public void Goalkeeper_skills_are_held_only_by_goalkeepers()
    {
        if (Fixtures.OldenburgSave.Value is not { } s) return;
        int Holders(Skill k, bool keepers) =>
            s.Players.Values.Count(p => (p.MainPosition == Model.Position.TW) == keepers && p.SkillValue(k) != 0);
        foreach (var k in Coach.GuideData.GoalkeeperSkills)
            Assert.Equal(0, Holders(k, keepers: false));
        foreach (var k in new[] { Skill.Elfmeter, Skill.Freistoesse })
        {
            Assert.Equal(0, Holders(k, keepers: true));
            Assert.True(Holders(k, keepers: false) > 1000, k.ToString());
        }
        // Bluhm's free-kick-wall node in the development matrix is the field players' free kicks
        Assert.Contains(Skill.Freistoesse, s.Players[43104].ChoosableSkills);
    }
}
