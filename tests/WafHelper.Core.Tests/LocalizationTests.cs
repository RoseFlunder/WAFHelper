using System.Resources;
using System.Globalization;
using WafHelper.Core.Coach;
using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Tests;

[Collection("Language")] // switches the global language, must not run in parallel with itself
public class LocalizationTests
{
    [Fact]
    public void Every_key_exists_in_german_and_english()
    {
        var rm = new ResourceManager("WafHelper.Core.Localization.Strings", typeof(Loc).Assembly);
        var de = rm.GetResourceSet(CultureInfo.GetCultureInfo("de"), true, true)!.Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
        var en = rm.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, false)!.Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
        Assert.Equal(de.Keys.Order(), en.Keys.Order());
        Assert.All(en, kv => Assert.NotEqual("", kv.Value));
    }

    [Fact]
    public void Game_terms_follow_language()
    {
        try
        {
            Loc.SetLanguage("en");
            Assert.Equal("Robustness", Skill.Ballbehauptung.Text());
            Assert.Equal("CD", Position.IV.Text());
            Assert.Equal("Leader", PlayerType.Anfuehrer.Text());
            Assert.Equal("Agreeableness", GameTerms.Trait(3));

            Loc.SetLanguage("de");
            Assert.Equal("Robustheit", Skill.Ballbehauptung.Text());
            Assert.Equal("RAS", Position.RA.Text());
            Assert.Equal("Anführer", PlayerType.Anfuehrer.Text());
        }
        finally { Loc.SetLanguage("de"); }
    }

    [Fact]
    public void Advice_is_produced_in_english()
    {
        if (!File.Exists(Fixtures.Oldenburg)) return;
        try
        {
            Loc.SetLanguage("en");
            var save = SaveGameReader.Load(Fixtures.Oldenburg);
            var best = new LineupPlanner(new PlayerEvaluator()).PlanAll(save.Squad)[0];
            var tactic = TacticAdvisor.Advise(best);
            Assert.Contains("Strongest profile", tactic.PhilosophyReason);
            Assert.Equal("Backup goalkeeper", best.Bench[0].Reason);
            Assert.DoesNotContain("[", tactic.Pressing);
        }
        finally { Loc.SetLanguage("de"); }
    }
}
