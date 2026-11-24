using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public enum TacticStyle { Tempo, Possession, Wings, Pressing, Defence, Creative }

public sealed record TacticDimension(TacticStyle Style, double Score)
{
    public string Name => Loc.T($"Dim_{Style}");
    public string Description => Loc.T($"Dim_{Style}_Desc");
}

public sealed record TacticAdvice(
    IReadOnlyList<TacticDimension> Dimensions,
    string Philosophy,
    string PhilosophyReason,
    string Pressing,
    string Einsatz,
    string Fluegelspiel,
    IReadOnlyList<string> TypeBalanceNotes);

/// <summary>
/// Suggests a playing style from the starting eleven's skill profile, fitness and player-type mix.
/// Scores are the average skill value (−2..+2) weighted by how much the skill matters on each player's slot.
/// </summary>
public static class TacticAdvisor
{
    private static readonly Dictionary<TacticStyle, Skill[]> StyleSkills = new()
    {
        [TacticStyle.Tempo] = [Skill.Schnelligkeit, Skill.Antritt, Skill.LangePaesse, Skill.AlleinGegenTorwart],
        [TacticStyle.Possession] = [Skill.KurzePaesse, Skill.Technik, Skill.Uebersicht, Skill.Ballbehauptung, Skill.Aufbauspiel],
        [TacticStyle.Wings] = [Skill.Flanken, Skill.Kopfball, Skill.Dribbling],
        [TacticStyle.Pressing] = [Skill.Ausdauer, Skill.Ballgewinne, Skill.Zweikampf, Skill.Antritt],
        [TacticStyle.Defence] = [Skill.Stellungsspiel, Skill.Manndeckung, Skill.Zweikampf, Skill.Kopfball],
        [TacticStyle.Creative] = [Skill.Kreativitaet, Skill.Dribbling, Skill.Schusstechnik, Skill.Torriecher, Skill.Schusskraft],
    };

    public static TacticAdvice Advise(LineupProposal lineup)
    {
        var xi = lineup.StartingEleven.Where(a => a.Slot.Position != Position.TW).ToList();
        var dims = StyleSkills.Select(kv =>
        {
            double sum = 0, weight = 0;
            foreach (var a in xi)
                foreach (var s in kv.Value)
                {
                    var w = Math.Max(0.25, GuideData.Weight(a.Slot.Position, s));
                    sum += w * a.Player.SkillValue(s);
                    weight += w;
                }
            return new TacticDimension(kv.Key, weight == 0 ? 0 : sum / weight);
        }).OrderByDescending(d => d.Score).ToList();

        var best = dims[0];
        var avgFresh = xi.Count == 0 ? 100 : xi.Average(a => a.Player.Freshness);
        var avgCond = xi.Count == 0 ? 100 : xi.Average(a => a.Player.Condition);
        var pressingScore = dims.First(d => d.Style == TacticStyle.Pressing).Score;

        var pressing = avgFresh < 75 ? Loc.F("Press_Tired", avgFresh)
            : pressingScore > 0.15 ? Loc.T("Press_High")
            : Loc.T("Press_Mid");

        var einsatz = avgFresh switch
        {
            < 70 => Loc.T("Effort_Low"),
            < 85 => Loc.T("Effort_Normal"),
            _ => Loc.T("Effort_High"),
        };
        if (avgCond < 85) einsatz += Loc.F("Effort_Condition", avgCond);

        var left = xi.Where(a => a.Slot.X < 0.35).Sum(a => a.Player.SkillValue(Skill.Flanken) + a.Player.SkillValue(Skill.Dribbling));
        var right = xi.Where(a => a.Slot.X > 0.65).Sum(a => a.Player.SkillValue(Skill.Flanken) + a.Player.SkillValue(Skill.Dribbling));
        var centre = xi.Where(a => a.Slot.X is >= 0.35 and <= 0.65).Sum(a => a.Player.SkillValue(Skill.KurzePaesse) + a.Player.SkillValue(Skill.Kreativitaet));
        var fluegel = Loc.T(
            left > right + 1 && left >= centre ? "Wing_Left"
            : right > left + 1 && right >= centre ? "Wing_Right"
            : centre > Math.Max(left, right) ? "Wing_Centre"
            : "Wing_Even");

        var typeNotes = new List<string>();
        foreach (var t in lineup.MissingTypes)
            typeNotes.Add(Loc.F("Type_Missing", t.Text()));
        var counts = lineup.TypeCounts;
        if (counts.GetValueOrDefault(PlayerType.Anfuehrer) >= 4) typeNotes.Add(Loc.T("Type_TooManyLeaders"));
        if (counts.GetValueOrDefault(PlayerType.Kuenstler) >= 4) typeNotes.Add(Loc.T("Type_TooManyArtists"));
        if (counts.GetValueOrDefault(PlayerType.Analytiker) >= 5) typeNotes.Add(Loc.T("Type_TooManyAnalysts"));
        if (typeNotes.Count == 0) typeNotes.Add(Loc.T("Type_Balanced"));

        return new TacticAdvice(dims, Loc.T($"Phil_{best.Style}"),
            Loc.F("Phil_Reason", best.Name, best.Score, best.Description),
            pressing, einsatz, fluegel, typeNotes);
    }
}
