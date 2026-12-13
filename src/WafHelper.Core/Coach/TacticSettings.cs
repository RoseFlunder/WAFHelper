using WafHelper.Core.Localization;
using WafHelper.Core.Model;
using WafHelper.Core.Save;

namespace WafHelper.Core.Coach;

/// <summary>One of the five attacking lanes of the game's "Flügelspiel" panel (left wing … right wing).</summary>
/// <param name="Advantage">Own average value minus the opponent's in this lane (game: number under the badge).</param>
/// <param name="Percent">Recommended share of attacks (all five add up to 100).</param>
public sealed record LaneAdvice(int Index, double Advantage, int Percent)
{
    public string Name => Loc.T($"Lane_{Index}");
}

/// <summary>A recommended value for one slider or dropdown of the game's tactics screen.</summary>
/// <param name="Level">Slider position: Ausrichtung/Pressing 0–10, Flanken 0–2 (flach … hoch), Ecken 0–20 %,
/// Konter … Schwalben 0–3 (aus … viel), Fouls 0–7; −1 when unknown.</param>
/// <param name="Trained">The team's training level for this control (0–100, the game's "Trainingszustand"), if any.</param>
public sealed record SettingAdvice(string Key, string Value, string Reason, int Level = -1, int? Trained = null)
{
    public string Name => Loc.T($"Set_{Key}");
}

/// <summary>Recommended values for the controls of the game's tactics screen ("Allgemeine Taktik").</summary>
/// <param name="SceneFits">How well the eleven fits the scene styles behind the settings (<see cref="SceneFit"/>).</param>
public sealed record TacticSettings(IReadOnlyList<SettingAdvice> Settings, IReadOnlyList<LaneAdvice> Lanes, bool SideSwitch,
    string SideSwitchReason, IReadOnlyList<StyleFit> SceneFits);

/// <summary>
/// Derives the tactics-screen settings from the own XI, the next opponent and the own training state.
/// <list type="bullet">
/// <item>Lanes: own vs. opponent average value per lane with the opponent mirrored onto the own view; same sign and
/// ranking as the game's own lane numbers (Oldenburg vs. Preussen Dortmund 2: +0.2 −0.4 −1.6 +0.1 +0.9).</item>
/// <item>Sliders act "je nach Trainingszustand" (guide): untrained ones stay low.</item>
/// <item>Pressing/Gegenpressing cost stamina like effort (guide: +4 % each), so they follow freshness.</item>
/// <item>Crosses, counters, long shots, dribbling, short corners and side switches also follow the eleven's fit to the
/// match engine's scenes of that kind (<see cref="SceneFit"/>): ±1 step from ±<see cref="FitThreshold"/>.</item>
/// </list>
/// </summary>
public static class TacticSettingsAdvisor
{
    /// <summary>Lane centres across the pitch (0 = left touchline … 1 = right), game layout of the five sliders.</summary>
    private static readonly double[] LaneCentre = [0.12, 0.33, 0.5, 0.67, 0.88];
    private const double LaneWidth = 0.06;
    /// <summary>Default share per lane when both sides are equal (centre a bit heavier, like the game's default).</summary>
    private static readonly double[] LaneBase = [16, 20, 28, 20, 16];
    private const double LaneSensitivity = 0.9;

    /// <summary>Scene fit (skill points) from which a style is played more (or less) – about a third of the range seen.</summary>
    public const double FitThreshold = 0.15;

    public static TacticSettings Advise(LineupProposal own, OpponentAnalysis? match, int philosophy, double avgFresh,
        PlayerEvaluator? evaluator = null)
    {
        evaluator ??= new PlayerEvaluator();
        var training = match?.OwnTactics;
        var opp = match?.OpponentTactics;
        var diff = match?.Duel(OpponentAnalysis.DuelTotal)?.Difference ?? 0;
        var freshFactor = avgFresh >= 85 ? 1.0 : avgFresh >= 75 ? 0.75 : 0.5;
        var settings = new List<SettingAdvice>();
        var ownField = own.StartingEleven.Where(a => a.Slot.Position != Position.TW).Select(a => (a.Player, a.Slot.Position)).ToList();
        var oppField = match?.Lineup.Where(p => p.Position != Position.TW).Select(p => (p.Player, p.Position)).ToList();
        var fits = SceneFit.All(ownField, oppField).ToDictionary(f => f.Style);

        // ---- Ausrichtung 0–10: neutral against equals, offensive against weaker teams (guide tip); −1 when tired
        // and only within what the chosen philosophy allows (the game's slider is limited by it)
        var wanted = Math.Clamp(5 + (int)Math.Round(diff * 4) - (avgFresh < 80 ? 1 : 0), 0, 10);
        var (minO, maxO) = GuideData.OrientationRange(philosophy);
        var orientation = Math.Clamp(wanted, minO, maxO);
        var orientReason = match is null ? Loc.T("SetR_OrientNoOpp") : Loc.F("SetR_Orient", diff, avgFresh);
        if (orientation != wanted)
            orientReason += " " + (minO == maxO
                ? Loc.F("SetR_OrientFixed", Loc.T($"Orient_{wanted}"), Loc.T($"Orient_{minO}"))
                : Loc.F("SetR_OrientLimited", Loc.T($"Orient_{wanted}"), Loc.T($"Orient_{minO}"), Loc.T($"Orient_{maxO}")));
        settings.Add(new SettingAdvice("Orientation", Loc.T($"Orient_{orientation}"), orientReason, orientation));

        // ---- Pressing / Gegenpressing frequency 0–10 from the training level, scaled down when not fresh
        if (training is not null)
        {
            var press = Math.Clamp((int)Math.Round(training.Pressing / 10.0 * freshFactor), 0, 10);
            var counter = Math.Clamp((int)Math.Round(training.CounterPressing / 10.0 * freshFactor), 0, 10);
            settings.Add(new SettingAdvice("Pressing", Loc.T($"Press_Freq_{press}"), Loc.F("SetR_Press", training.Pressing, avgFresh), press, training.Pressing));
            settings.Add(new SettingAdvice("CounterPressing", Loc.T($"Press_Freq_{counter}"), Loc.F("SetR_Press", training.CounterPressing, avgFresh), counter, training.CounterPressing));
        }

        // ---- Flanken flach ↔ hoch: fit to the high-ball scenes vs. the wing attacks without them (crossers, our forwards'
        // headers against his centre backs), height (the scenes don't show it – half the old weight) and training
        var forwards = own.StartingEleven.Where(a => a.Slot.Position.LineOf() == Line.Angriff || a.Slot.Position == Position.OM).Select(a => a.Player).ToList();
        var oppBacks = match?.Lineup.Where(p => p.Position is Position.IV or Position.LI).Select(p => p.Player).ToList() ?? [];
        if (forwards.Count > 0)
        {
            var ownHeight = forwards.Average(p => p.HeightCm);
            var oppHeight = oppBacks.Count > 0 ? oppBacks.Average(p => p.HeightCm) : ownHeight;
            var trainedHigh = training?.Crosses ?? 50;
            var trainedLow = training?.LowCrosses ?? 50;
            var high = fits[EngineStyle.HighCrosses];
            var low = fits[EngineStyle.LowCrosses];
            var edge = 3 * (high.Fit - low.Fit) + (ownHeight - oppHeight) / 16.0 + (trainedHigh - trainedLow) / 25.0;
            var key = edge >= 0.5 ? "Cross_High" : edge <= -0.5 ? "Cross_Low" : "Cross_Mixed";
            settings.Add(new SettingAdvice("Crosses", Loc.T(key),
                Loc.F("SetR_Crosses", ownHeight, oppBacks.Count > 0 ? oppHeight : 0, trainedHigh, trainedLow)
                + Loc.F("SetR_CrossScenes", high.Fit, low.Fit, high.KeyChecks),
                key switch { "Cross_Low" => 0, "Cross_High" => 2, _ => 1 }));
        }

        // ---- Corners short / edge of the box (max 20 % each): only what has been trained
        if (training is not null)
        {
            // short corners only while they suit the eleven at least as well as corners into the box
            var shortCorners = Slider("CornersShort", training.CornersShort, 50, 20);
            if (shortCorners.Level > 0 && fits[EngineStyle.CornersShort].Fit - fits[EngineStyle.CornersBox].Fit <= -FitThreshold)
                shortCorners = shortCorners with
                {
                    Value = "0 %", Level = 0,
                    Reason = shortCorners.Reason + Loc.F("SetR_CornersBoxBetter", fits[EngineStyle.CornersBox].KeyChecks),
                };
            settings.Add(shortCorners);
            settings.Add(Slider("CornersEdge", training.CornersEdge, 50, 20));
        }

        // ---- Other sliders: training level decides, the match situation tips the balance
        if (training is not null)
        {
            var oppStronger = diff <= -0.3;
            var oppPace = match?.Lineup.Where(p => p.Position.LineOf() == Line.Angriff)
                .Select(p => p.Player.SkillValue(Skill.Schnelligkeit) + p.Player.SkillValue(Skill.Antritt)).DefaultIfEmpty(0).Average() ?? 0;

            settings.Add(Situational("Counter", training.Counter, oppStronger || (opp?.Pressing ?? 0) >= 75, "SetR_CounterUp", "SetR_Trained",
                fit: fits[EngineStyle.Counter]));
            settings.Add(Situational("LongShots", training.LongShots, false, "", "SetR_Trained", fit: fits[EngineStyle.LongShots]));
            settings.Add(Situational("Offside", training.OffsideTrap, false, "", oppPace >= 2 ? "SetR_OffsideFast" : "SetR_Trained", lower: oppPace >= 2));
            settings.Add(Situational("Dribbling", training.Dribbling, !oppStronger && diff >= 0.3, "SetR_DribblingUp", "SetR_Trained",
                fit: fits[EngineStyle.Dribbling]));
            settings.Add(Situational("Diving", training.Diving, false, "", "SetR_Diving", lower: true));
        }

        // ---- Fouls 0–7: a tactical foul is worth it against strong counter-attacks
        var fouls = (opp?.Counter ?? 0) >= 70 ? 3 : 2;
        settings.Add(new SettingAdvice("Fouls", Loc.T($"Fouls_{fouls}"),
            fouls == 3 ? Loc.F("SetR_FoulsCounter", opp!.Counter) : Loc.T("SetR_FoulsDefault"), fouls));

        // ---- Lanes and side switch
        var lanes = match is null || match.Lineup.Count == 0 ? [] : Lanes(own, match, evaluator);
        var (sideSwitch, sideReason) = SideSwitch(own, lanes, opp, fits[EngineStyle.SideSwitch]);
        return new TacticSettings(settings, lanes, sideSwitch, sideReason, fits.Values.ToList());
    }

    /// <summary>A 0–20 % style slider: only from <paramref name="minTrained"/> on, then scaled by the training level.</summary>
    private static SettingAdvice Slider(string key, int trained, int minTrained, int max)
    {
        var percent = trained < minTrained ? 0 : (int)Math.Round(max * trained / 100.0 / 5) * 5;
        return new SettingAdvice(key, $"{percent} %", Loc.F(trained < minTrained ? "SetR_NotTrained" : "SetR_Trained", trained), percent, trained);
    }

    /// <summary>
    /// A slider without fixed steps: off / low / medium / high from the training level, ±1 by the situation and ±1 by
    /// the eleven's fit to the scenes of that kind (only while the style is trained at all; never down to "off").
    /// </summary>
    private static SettingAdvice Situational(string key, int trained, bool raise, string raiseReason, string reason, bool lower = false,
        StyleFit? fit = null)
    {
        var level = trained switch { < 30 => 0, < 50 => 1, < 75 => 2, _ => 3 };
        var untrained = level == 0;
        if (raise && level is > 0 and < 3) level++;
        if (lower && level > 0) level--;
        if (fit is not null && !untrained)
        {
            if (fit.Fit >= FitThreshold && level < 3) level++;
            else if (fit.Fit <= -FitThreshold && level > 1) level--;
        }
        var why = Loc.F(trained < 30 ? "SetR_NotTrained" : reason, trained);
        if (raise && level > 0 && raiseReason.Length > 0) why += " " + Loc.T(raiseReason);
        if (fit is not null && !untrained) why += SceneText(fit);
        return new SettingAdvice(key, Loc.T($"Amount_{level}"), why, level, trained);
    }

    /// <summary>" Spielszenen: Passung +0.21 …" with the own and the opponent's part and the key checks.</summary>
    internal static string SceneText(StyleFit fit) => fit.Opponent is { } opp
        ? Loc.F("SetR_SceneFitOpp", fit.Fit, fit.Own, opp, fit.KeyChecks)
        : Loc.F("SetR_SceneFit", fit.Fit, fit.KeyChecks);

    /// <summary>
    /// Advantage per lane: own vs. opponent average strength on the position (as on the lineup screen – the game's
    /// lane numbers don't include form or fitness), every outfield player weighted by his distance to the lane centre.
    /// The opponent's lineup is mirrored (his left side faces our right side).
    /// </summary>
    internal static List<LaneAdvice> Lanes(LineupProposal own, OpponentAnalysis match, PlayerEvaluator evaluator)
    {
        var mine = own.StartingEleven.Where(a => a.Slot.Position != Position.TW)
            .Select(a => (X: a.Slot.X, V: evaluator.StrengthOn(a.Player, a.Slot.Position))).ToList();
        var theirs = match.Lineup.Where(p => p.Position != Position.TW).Select(p => (X: 1 - p.Across / 1000.0, V: p.Strength)).ToList();

        double LaneValue(List<(double X, double V)> players, double centre)
        {
            double sum = 0, weight = 0;
            foreach (var (x, v) in players)
            {
                var w = Math.Exp(-Math.Pow((x - centre) / LaneWidth, 2) / 2);
                sum += w * v;
                weight += w;
            }
            return weight < 1e-6 ? 0 : sum / weight;
        }

        var advantage = LaneCentre.Select(c => LaneValue(mine, c) - LaneValue(theirs, c)).ToArray();
        var raw = advantage.Select((a, i) => LaneBase[i] * Math.Exp(LaneSensitivity * a)).ToArray();
        var total = raw.Sum();
        var percent = raw.Select(r => (int)Math.Round(r / total * 100)).ToArray();
        percent[Array.IndexOf(percent, percent.Max())] += 100 - percent.Sum(); // rounding remainder on the largest
        return advantage.Select((a, i) => new LaneAdvice(i, a, percent[i])).ToList();
    }

    /// <summary>
    /// Regular side switches (game: long diagonal balls unsettle the defence): worth it when one wing is clearly
    /// stronger than the centre, the opponent presses hard, and the XI can play long passes.
    /// </summary>
    private static (bool On, string Reason) SideSwitch(LineupProposal own, List<LaneAdvice> lanes, TacticalProfile? opp, StyleFit fit)
    {
        var scenes = SceneText(fit);
        var longPasses = own.StartingEleven.Sum(a => a.Player.SkillValue(Skill.LangePaesse));
        if (longPasses < 0) return (false, Loc.F("SetR_SwitchNoPasses", longPasses) + scenes);
        var bestWing = lanes.Where(l => l.Index is 0 or 4).Select(l => l.Advantage).DefaultIfEmpty(0).Max();
        var centre = lanes.FirstOrDefault(l => l.Index == 2)?.Advantage ?? 0;
        if (lanes.Count > 0 && bestWing - centre >= 1.0) return (true, Loc.F("SetR_SwitchWing", bestWing, centre, longPasses) + scenes);
        if ((opp?.Pressing ?? 0) >= 75) return (true, Loc.F("SetR_SwitchPress", opp!.Pressing, longPasses) + scenes);
        if (fit.Fit >= FitThreshold) return (true, Loc.T("SetR_SwitchScenes") + scenes);
        return (false, Loc.F("SetR_SwitchNo", longPasses) + scenes);
    }
}
