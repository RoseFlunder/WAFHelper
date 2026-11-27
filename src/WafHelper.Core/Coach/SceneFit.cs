using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>Kinds of attack scenes behind the tactics-screen settings (from the scene headers, research/MATCH_ENGINE.md).</summary>
public enum EngineStyle
{
    /// <summary>Scenes tagged "high balls / headers", set pieces excluded.</summary>
    HighCrosses,
    /// <summary>Wing attacks (types 4/5/6) without that tag.</summary>
    LowCrosses,
    /// <summary>Scenes tagged "long shot".</summary>
    LongShots,
    /// <summary>Scenes tagged "dribbling".</summary>
    Dribbling,
    /// <summary>Fast transition from the back and long balls behind the defence (types 10/12).</summary>
    Counter,
    /// <summary>Corners into the box (types 14/15).</summary>
    CornersBox,
    /// <summary>Short corners (type 16).</summary>
    CornersShort,
    /// <summary>Switches of play (types 6/7).</summary>
    SideSwitch,
}

/// <summary>Skill checks of one zone in the scenes of one style (weight already scaled by the scenes' frequency).</summary>
public sealed record StyleChecks(EngineStyle Style, bool Attacking, EngineZone Zone, int Weight, (Skill Skill, double Share)[] Shares);

/// <summary>
/// How well an eleven fits the scenes of a style, in skill points: its score in the style's checks minus its score
/// in all scenes (positive = the style suits these players better than an average attack). With an opponent, his
/// defenders' advantage in the same scenes is subtracted.
/// </summary>
/// <param name="KeyChecks">The checks that weigh most, with the own players there, e.g. "Kopfball (ST), Flanken (LM, RM)".</param>
public sealed record StyleFit(EngineStyle Style, double Fit, double Own, double? Opponent, string KeyChecks);

/// <summary>
/// Fit of the own eleven to the scene styles the tactics settings choose between, from the match engine's checks per
/// zone (generated with <c>python -I research/waf_scenes.py --styles-csharp</c>). Set-piece skills are left out:
/// the taker is chosen separately.
/// </summary>
public static class SceneFit
{
    public static readonly IReadOnlyList<StyleChecks> Styles =
    [
        new(EngineStyle.HighCrosses, true, EngineZone.BackLeft, 495, [(Skill.Flanken, 0.346), (Skill.LangePaesse, 0.212), (Skill.Uebersicht, 0.163), (Skill.Aufbauspiel, 0.109), (Skill.KurzePaesse, 0.067), (Skill.Dribbling, 0.055)]),
        new(EngineStyle.HighCrosses, true, EngineZone.BackCentre, 156, [(Skill.LangePaesse, 0.449), (Skill.Uebersicht, 0.250), (Skill.Aufbauspiel, 0.179), (Skill.KurzePaesse, 0.103)]),
        new(EngineStyle.HighCrosses, true, EngineZone.BackRight, 111, [(Skill.Flanken, 0.639), (Skill.Uebersicht, 0.163), (Skill.Kopfball, 0.117), (Skill.LangePaesse, 0.081)]),
        new(EngineStyle.HighCrosses, true, EngineZone.MidDeep, 162, [(Skill.LangePaesse, 0.315), (Skill.Uebersicht, 0.278), (Skill.Flanken, 0.216), (Skill.Schnelligkeit, 0.173)]),
        new(EngineStyle.HighCrosses, true, EngineZone.MidHigh, 426, [(Skill.Kopfball, 0.248), (Skill.Uebersicht, 0.220), (Skill.KurzePaesse, 0.143), (Skill.Technik, 0.082), (Skill.Stellungsspiel, 0.073), (Skill.Dribbling, 0.063), (Skill.Flanken, 0.056), (Skill.LangePaesse, 0.049), (Skill.Torriecher, 0.045)]),
        new(EngineStyle.HighCrosses, true, EngineZone.MidCentre, 291, [(Skill.KurzePaesse, 0.381), (Skill.LangePaesse, 0.286), (Skill.Kopfball, 0.139), (Skill.Uebersicht, 0.083), (Skill.Dribbling, 0.052), (Skill.Stellungsspiel, 0.041)]),
        new(EngineStyle.HighCrosses, true, EngineZone.AttackLeft, 910, [(Skill.Flanken, 0.456), (Skill.Kopfball, 0.092), (Skill.Uebersicht, 0.089), (Skill.Schnelligkeit, 0.082), (Skill.Dribbling, 0.070), (Skill.Antritt, 0.059), (Skill.Stellungsspiel, 0.036), (Skill.LangePaesse, 0.030), (Skill.Technik, 0.030), (Skill.Kreativitaet, 0.023)]),
        new(EngineStyle.HighCrosses, true, EngineZone.AttackCentre, 730, [(Skill.Kopfball, 0.701), (Skill.Uebersicht, 0.071), (Skill.Stellungsspiel, 0.053), (Skill.Torriecher, 0.035), (Skill.Ballbehauptung, 0.033), (Skill.Schnelligkeit, 0.025), (Skill.Antritt, 0.021)]),
        new(EngineStyle.HighCrosses, true, EngineZone.AttackRight, 516, [(Skill.Kopfball, 0.313), (Skill.Flanken, 0.275), (Skill.Uebersicht, 0.209), (Skill.Dribbling, 0.078), (Skill.KurzePaesse, 0.041), (Skill.Schnelligkeit, 0.029), (Skill.Antritt, 0.023)]),
        new(EngineStyle.HighCrosses, false, EngineZone.BackLeft, 55, [(Skill.Kopfball, 0.509), (Skill.Manndeckung, 0.491)]),
        new(EngineStyle.HighCrosses, false, EngineZone.BackCentre, 237, [(Skill.Kopfball, 0.511), (Skill.Manndeckung, 0.397), (Skill.Stellungsspiel, 0.042), (Skill.Ballbehauptung, 0.025)]),
        new(EngineStyle.HighCrosses, false, EngineZone.BackRight, 35, [(Skill.Manndeckung, 0.343), (Skill.Kopfball, 0.314), (Skill.Aufbauspiel, 0.286), (Skill.Schnelligkeit, 0.057)]),
        new(EngineStyle.LowCrosses, true, EngineZone.BackLeft, 552, [(Skill.Flanken, 0.337), (Skill.Schnelligkeit, 0.263), (Skill.Uebersicht, 0.214), (Skill.LangePaesse, 0.087), (Skill.Dribbling, 0.038), (Skill.AlleinGegenTorwart, 0.022)]),
        new(EngineStyle.LowCrosses, true, EngineZone.BackCentre, 48, [(Skill.Aufbauspiel, 0.625), (Skill.Ballgewinne, 0.375)]),
        new(EngineStyle.LowCrosses, true, EngineZone.BackRight, 243, [(Skill.LangePaesse, 0.369), (Skill.Uebersicht, 0.323), (Skill.Flanken, 0.123), (Skill.KurzePaesse, 0.062), (Skill.Schnelligkeit, 0.037), (Skill.Dribbling, 0.033), (Skill.Ballgewinne, 0.025)]),
        new(EngineStyle.LowCrosses, true, EngineZone.MidDeep, 141, [(Skill.Schnelligkeit, 0.426), (Skill.KurzePaesse, 0.170), (Skill.LangePaesse, 0.128), (Skill.Uebersicht, 0.106), (Skill.Stellungsspiel, 0.106), (Skill.AlleinGegenTorwart, 0.021), (Skill.Schusskraft, 0.021), (Skill.Flanken, 0.021)]),
        new(EngineStyle.LowCrosses, true, EngineZone.MidHigh, 519, [(Skill.Uebersicht, 0.112), (Skill.Kopfball, 0.110), (Skill.Torriecher, 0.103), (Skill.Schusstechnik, 0.101), (Skill.Schusskraft, 0.094), (Skill.KurzePaesse, 0.069), (Skill.AlleinGegenTorwart, 0.065), (Skill.Schnelligkeit, 0.065), (Skill.Antritt, 0.064), (Skill.Stellungsspiel, 0.058), (Skill.LangePaesse, 0.058), (Skill.Kreativitaet, 0.046), (Skill.Volleys, 0.023)]),
        new(EngineStyle.LowCrosses, true, EngineZone.MidCentre, 366, [(Skill.Uebersicht, 0.258), (Skill.KurzePaesse, 0.134), (Skill.LangePaesse, 0.131), (Skill.Schusskraft, 0.104), (Skill.Volleys, 0.101), (Skill.Technik, 0.074), (Skill.Schusstechnik, 0.071), (Skill.Dribbling, 0.055), (Skill.AlleinGegenTorwart, 0.033)]),
        new(EngineStyle.LowCrosses, true, EngineZone.AttackLeft, 1792, [(Skill.Uebersicht, 0.250), (Skill.Flanken, 0.174), (Skill.Schnelligkeit, 0.123), (Skill.LangePaesse, 0.091), (Skill.Dribbling, 0.075), (Skill.KurzePaesse, 0.064), (Skill.Antritt, 0.061), (Skill.Technik, 0.045)]),
        new(EngineStyle.LowCrosses, true, EngineZone.AttackCentre, 929, [(Skill.Uebersicht, 0.174), (Skill.Technik, 0.117), (Skill.AlleinGegenTorwart, 0.096), (Skill.Stellungsspiel, 0.093), (Skill.Schusskraft, 0.075), (Skill.KurzePaesse, 0.074), (Skill.Schusstechnik, 0.062), (Skill.Dribbling, 0.055), (Skill.Torriecher, 0.053), (Skill.Schnelligkeit, 0.048), (Skill.Kreativitaet, 0.045), (Skill.Antritt, 0.039), (Skill.Volleys, 0.034), (Skill.Kopfball, 0.030)]),
        new(EngineStyle.LowCrosses, true, EngineZone.AttackRight, 782, [(Skill.Uebersicht, 0.183), (Skill.Volleys, 0.148), (Skill.KurzePaesse, 0.134), (Skill.AlleinGegenTorwart, 0.105), (Skill.Dribbling, 0.060), (Skill.Schusstechnik, 0.054), (Skill.Schusskraft, 0.054), (Skill.Technik, 0.050), (Skill.Schnelligkeit, 0.045), (Skill.Flanken, 0.041), (Skill.Torriecher, 0.037), (Skill.Kopfball, 0.037), (Skill.Antritt, 0.027)]),
        new(EngineStyle.LowCrosses, false, EngineZone.BackLeft, 67, [(Skill.Schnelligkeit, 0.370), (Skill.Zweikampf, 0.300), (Skill.Kopfball, 0.195), (Skill.Stellungsspiel, 0.105), (Skill.Manndeckung, 0.030)]),
        new(EngineStyle.LowCrosses, false, EngineZone.BackCentre, 260, [(Skill.Stellungsspiel, 0.263), (Skill.LangePaesse, 0.184), (Skill.Manndeckung, 0.177), (Skill.Technik, 0.119), (Skill.Kopfball, 0.100), (Skill.Zweikampf, 0.069), (Skill.Schnelligkeit, 0.061)]),
        new(EngineStyle.LowCrosses, false, EngineZone.BackRight, 143, [(Skill.Schnelligkeit, 0.286), (Skill.Aufbauspiel, 0.251), (Skill.Zweikampf, 0.219), (Skill.Manndeckung, 0.119), (Skill.KurzePaesse, 0.056), (Skill.Stellungsspiel, 0.021), (Skill.Kopfball, 0.021)]),
        new(EngineStyle.LowCrosses, false, EngineZone.MidDeep, 47, [(Skill.Schnelligkeit, 0.745), (Skill.Manndeckung, 0.191), (Skill.Stellungsspiel, 0.064)]),
        new(EngineStyle.LongShots, true, EngineZone.BackLeft, 119, [(Skill.Aufbauspiel, 0.151), (Skill.Ballgewinne, 0.151), (Skill.LangePaesse, 0.126), (Skill.Flanken, 0.126), (Skill.Schusskraft, 0.118), (Skill.Schusstechnik, 0.076), (Skill.Kreativitaet, 0.076), (Skill.KurzePaesse, 0.076), (Skill.Schnelligkeit, 0.025), (Skill.Manndeckung, 0.025), (Skill.Antritt, 0.025), (Skill.Dribbling, 0.025)]),
        new(EngineStyle.LongShots, true, EngineZone.BackCentre, 110, [(Skill.Aufbauspiel, 0.583), (Skill.Ballgewinne, 0.218), (Skill.Uebersicht, 0.054), (Skill.LangePaesse, 0.054), (Skill.Schusstechnik, 0.054), (Skill.Schusskraft, 0.036)]),
        new(EngineStyle.LongShots, true, EngineZone.BackRight, 72, [(Skill.Schusskraft, 0.250), (Skill.Uebersicht, 0.208), (Skill.Schusstechnik, 0.167), (Skill.LangePaesse, 0.167), (Skill.Ballgewinne, 0.083), (Skill.Stellungsspiel, 0.042), (Skill.Torriecher, 0.042), (Skill.Schnelligkeit, 0.042)]),
        new(EngineStyle.LongShots, true, EngineZone.MidDeep, 320, [(Skill.Schusskraft, 0.369), (Skill.Schusstechnik, 0.212), (Skill.Schnelligkeit, 0.084), (Skill.Torriecher, 0.066), (Skill.Dribbling, 0.056), (Skill.Uebersicht, 0.053), (Skill.LangePaesse, 0.047), (Skill.Technik, 0.038), (Skill.Kreativitaet, 0.038)]),
        new(EngineStyle.LongShots, true, EngineZone.MidHigh, 451, [(Skill.Schusskraft, 0.237), (Skill.Schusstechnik, 0.199), (Skill.Torriecher, 0.125), (Skill.Dribbling, 0.111), (Skill.KurzePaesse, 0.080), (Skill.Antritt, 0.053), (Skill.Ballgewinne, 0.040), (Skill.Kopfball, 0.033), (Skill.Kreativitaet, 0.027), (Skill.Technik, 0.027)]),
        new(EngineStyle.LongShots, true, EngineZone.MidCentre, 421, [(Skill.Schusskraft, 0.215), (Skill.Schusstechnik, 0.207), (Skill.LangePaesse, 0.155), (Skill.Uebersicht, 0.135), (Skill.Torriecher, 0.068), (Skill.Ballgewinne, 0.063), (Skill.KurzePaesse, 0.062), (Skill.Dribbling, 0.027), (Skill.Technik, 0.027), (Skill.Schnelligkeit, 0.021)]),
        new(EngineStyle.LongShots, true, EngineZone.AttackLeft, 360, [(Skill.Torriecher, 0.186), (Skill.Schnelligkeit, 0.181), (Skill.Schusstechnik, 0.133), (Skill.Schusskraft, 0.117), (Skill.Uebersicht, 0.100), (Skill.Dribbling, 0.083), (Skill.Stellungsspiel, 0.075), (Skill.LangePaesse, 0.058), (Skill.Technik, 0.050)]),
        new(EngineStyle.LongShots, true, EngineZone.AttackCentre, 525, [(Skill.Schusstechnik, 0.288), (Skill.Schusskraft, 0.258), (Skill.Torriecher, 0.141), (Skill.Volleys, 0.093), (Skill.Dribbling, 0.063), (Skill.Schnelligkeit, 0.038), (Skill.Uebersicht, 0.032), (Skill.Technik, 0.023)]),
        new(EngineStyle.LongShots, true, EngineZone.AttackRight, 321, [(Skill.Schusstechnik, 0.258), (Skill.Torriecher, 0.159), (Skill.Schusskraft, 0.152), (Skill.Schnelligkeit, 0.115), (Skill.Uebersicht, 0.097), (Skill.Volleys, 0.073), (Skill.KurzePaesse, 0.065), (Skill.Technik, 0.044)]),
        new(EngineStyle.LongShots, false, EngineZone.BackCentre, 47, [(Skill.Aufbauspiel, 0.425), (Skill.KurzePaesse, 0.212), (Skill.Stellungsspiel, 0.170), (Skill.Schnelligkeit, 0.108), (Skill.Ballbehauptung, 0.085)]),
        new(EngineStyle.Dribbling, true, EngineZone.BackCentre, 69, [(Skill.Aufbauspiel, 0.826), (Skill.Ballgewinne, 0.174)]),
        new(EngineStyle.Dribbling, true, EngineZone.MidHigh, 143, [(Skill.Dribbling, 0.308), (Skill.Antritt, 0.189), (Skill.Torriecher, 0.133), (Skill.Uebersicht, 0.126), (Skill.Technik, 0.084), (Skill.Schusstechnik, 0.084), (Skill.Schusskraft, 0.042), (Skill.AlleinGegenTorwart, 0.021)]),
        new(EngineStyle.Dribbling, true, EngineZone.MidCentre, 70, [(Skill.Dribbling, 0.457), (Skill.AlleinGegenTorwart, 0.129), (Skill.Schusskraft, 0.100), (Skill.LangePaesse, 0.086), (Skill.Schnelligkeit, 0.086), (Skill.Torriecher, 0.057), (Skill.Ballbehauptung, 0.043), (Skill.Kreativitaet, 0.043)]),
        new(EngineStyle.Dribbling, true, EngineZone.AttackLeft, 312, [(Skill.Dribbling, 0.295), (Skill.Schnelligkeit, 0.253), (Skill.Torriecher, 0.154), (Skill.Uebersicht, 0.087), (Skill.Technik, 0.087), (Skill.Schusstechnik, 0.048), (Skill.Antritt, 0.035)]),
        new(EngineStyle.Dribbling, true, EngineZone.AttackCentre, 137, [(Skill.Technik, 0.325), (Skill.Dribbling, 0.270), (Skill.Kreativitaet, 0.153), (Skill.Torriecher, 0.087), (Skill.Schusstechnik, 0.086), (Skill.AlleinGegenTorwart, 0.066)]),
        new(EngineStyle.Dribbling, true, EngineZone.AttackRight, 173, [(Skill.Dribbling, 0.260), (Skill.Technik, 0.260), (Skill.KurzePaesse, 0.156), (Skill.Torriecher, 0.145), (Skill.Kopfball, 0.121), (Skill.Schusstechnik, 0.023)]),
        new(EngineStyle.Dribbling, false, EngineZone.BackCentre, 46, [(Skill.Zweikampf, 0.652), (Skill.Stellungsspiel, 0.196), (Skill.Antritt, 0.087), (Skill.Ballgewinne, 0.065)]),
        new(EngineStyle.Counter, true, EngineZone.BackLeft, 117, [(Skill.Ballgewinne, 0.410), (Skill.Schnelligkeit, 0.308), (Skill.LangePaesse, 0.154), (Skill.KurzePaesse, 0.094), (Skill.Schusstechnik, 0.034)]),
        new(EngineStyle.Counter, true, EngineZone.BackCentre, 185, [(Skill.Aufbauspiel, 0.649), (Skill.LangePaesse, 0.151), (Skill.Zweikampf, 0.097), (Skill.Schnelligkeit, 0.086)]),
        new(EngineStyle.Counter, true, EngineZone.BackRight, 78, [(Skill.Aufbauspiel, 0.423), (Skill.LangePaesse, 0.308), (Skill.Uebersicht, 0.269)]),
        new(EngineStyle.Counter, true, EngineZone.MidDeep, 71, [(Skill.LangePaesse, 0.845), (Skill.Schnelligkeit, 0.085), (Skill.AlleinGegenTorwart, 0.042), (Skill.KurzePaesse, 0.028)]),
        new(EngineStyle.Counter, true, EngineZone.MidHigh, 743, [(Skill.Uebersicht, 0.240), (Skill.Schnelligkeit, 0.230), (Skill.LangePaesse, 0.217), (Skill.Kreativitaet, 0.097), (Skill.KurzePaesse, 0.075), (Skill.Ballgewinne, 0.049), (Skill.AlleinGegenTorwart, 0.035), (Skill.Schusstechnik, 0.032)]),
        new(EngineStyle.Counter, true, EngineZone.MidCentre, 314, [(Skill.LangePaesse, 0.385), (Skill.Uebersicht, 0.278), (Skill.Ballgewinne, 0.096), (Skill.Antritt, 0.067), (Skill.Schnelligkeit, 0.054), (Skill.Dribbling, 0.048), (Skill.Ballbehauptung, 0.030)]),
        new(EngineStyle.Counter, true, EngineZone.AttackLeft, 1133, [(Skill.Schnelligkeit, 0.318), (Skill.Dribbling, 0.139), (Skill.LangePaesse, 0.087), (Skill.AlleinGegenTorwart, 0.079), (Skill.Uebersicht, 0.059), (Skill.Torriecher, 0.054), (Skill.Technik, 0.051), (Skill.Ballgewinne, 0.045), (Skill.Schusskraft, 0.037), (Skill.Zweikampf, 0.026), (Skill.KurzePaesse, 0.025), (Skill.Flanken, 0.024), (Skill.Schusstechnik, 0.020)]),
        new(EngineStyle.Counter, true, EngineZone.AttackCentre, 1239, [(Skill.Schnelligkeit, 0.444), (Skill.AlleinGegenTorwart, 0.142), (Skill.Uebersicht, 0.091), (Skill.Kreativitaet, 0.046), (Skill.Schusskraft, 0.040), (Skill.Kopfball, 0.039), (Skill.Torriecher, 0.037), (Skill.Schusstechnik, 0.034), (Skill.Technik, 0.027), (Skill.KurzePaesse, 0.026), (Skill.LangePaesse, 0.022)]),
        new(EngineStyle.Counter, true, EngineZone.AttackRight, 973, [(Skill.Schnelligkeit, 0.467), (Skill.AlleinGegenTorwart, 0.099), (Skill.LangePaesse, 0.090), (Skill.Dribbling, 0.061), (Skill.Torriecher, 0.057), (Skill.Uebersicht, 0.041), (Skill.Technik, 0.037), (Skill.Schusskraft, 0.026), (Skill.Kopfball, 0.022)]),
        new(EngineStyle.Counter, false, EngineZone.BackLeft, 30, [(Skill.Schnelligkeit, 0.637), (Skill.Zweikampf, 0.363)]),
        new(EngineStyle.Counter, false, EngineZone.BackCentre, 289, [(Skill.Schnelligkeit, 0.419), (Skill.Zweikampf, 0.383), (Skill.Stellungsspiel, 0.097), (Skill.Schusskraft, 0.035), (Skill.Kopfball, 0.035), (Skill.Manndeckung, 0.021)]),
        new(EngineStyle.Counter, false, EngineZone.MidDeep, 31, [(Skill.LangePaesse, 0.516), (Skill.Uebersicht, 0.323), (Skill.Schnelligkeit, 0.097), (Skill.Ballgewinne, 0.065)]),
        new(EngineStyle.CornersBox, true, EngineZone.BackCentre, 196, [(Skill.Kopfball, 0.697), (Skill.Uebersicht, 0.107), (Skill.KurzePaesse, 0.076), (Skill.Ballbehauptung, 0.052), (Skill.Torriecher, 0.046), (Skill.Antritt, 0.021)]),
        new(EngineStyle.CornersBox, true, EngineZone.MidDeep, 35, [(Skill.Flanken, 0.508), (Skill.Ballbehauptung, 0.441), (Skill.Schusstechnik, 0.051)]),
        new(EngineStyle.CornersBox, true, EngineZone.MidHigh, 98, [(Skill.KurzePaesse, 0.274), (Skill.Kopfball, 0.134), (Skill.Dribbling, 0.104), (Skill.Volleys, 0.104), (Skill.Torriecher, 0.091), (Skill.Antritt, 0.085), (Skill.Flanken, 0.085), (Skill.Uebersicht, 0.061), (Skill.Schusskraft, 0.030), (Skill.Schusstechnik, 0.030)]),
        new(EngineStyle.CornersBox, true, EngineZone.AttackLeft, 57, [(Skill.Flanken, 0.703), (Skill.KurzePaesse, 0.182), (Skill.Schusstechnik, 0.052), (Skill.Kopfball, 0.031), (Skill.Ballbehauptung, 0.031)]),
        new(EngineStyle.CornersBox, true, EngineZone.AttackCentre, 664, [(Skill.Kopfball, 0.443), (Skill.Antritt, 0.117), (Skill.Ballbehauptung, 0.112), (Skill.Stellungsspiel, 0.079), (Skill.Volleys, 0.069), (Skill.Schusstechnik, 0.068), (Skill.Schusskraft, 0.066)]),
        new(EngineStyle.CornersBox, false, EngineZone.BackCentre, 72, [(Skill.Kopfball, 0.767), (Skill.Manndeckung, 0.111), (Skill.Ballbehauptung, 0.058), (Skill.Stellungsspiel, 0.042), (Skill.Paraden, 0.022)]),
        new(EngineStyle.CornersShort, true, EngineZone.AttackCentre, 53, [(Skill.Volleys, 0.425), (Skill.Kopfball, 0.188), (Skill.Schusskraft, 0.176), (Skill.Torriecher, 0.114), (Skill.Schusstechnik, 0.097)]),
        new(EngineStyle.CornersShort, true, EngineZone.AttackRight, 58, [(Skill.Volleys, 0.505), (Skill.Schusstechnik, 0.221), (Skill.Schusskraft, 0.186), (Skill.Technik, 0.088)]),
        new(EngineStyle.SideSwitch, true, EngineZone.BackLeft, 137, [(Skill.KurzePaesse, 0.474), (Skill.LangePaesse, 0.219), (Skill.Flanken, 0.153), (Skill.Aufbauspiel, 0.088), (Skill.Kreativitaet, 0.066)]),
        new(EngineStyle.SideSwitch, true, EngineZone.BackCentre, 148, [(Skill.Aufbauspiel, 0.845), (Skill.LangePaesse, 0.155)]),
        new(EngineStyle.SideSwitch, true, EngineZone.BackRight, 254, [(Skill.Uebersicht, 0.321), (Skill.LangePaesse, 0.298), (Skill.Flanken, 0.259), (Skill.Schusskraft, 0.051), (Skill.Schnelligkeit, 0.047)]),
        new(EngineStyle.SideSwitch, true, EngineZone.MidDeep, 48, [(Skill.Uebersicht, 0.562), (Skill.LangePaesse, 0.438)]),
        new(EngineStyle.SideSwitch, true, EngineZone.MidHigh, 241, [(Skill.Uebersicht, 0.261), (Skill.KurzePaesse, 0.187), (Skill.Torriecher, 0.154), (Skill.AlleinGegenTorwart, 0.095), (Skill.Kopfball, 0.091), (Skill.Flanken, 0.062), (Skill.Schusskraft, 0.046), (Skill.Stellungsspiel, 0.037), (Skill.Schusstechnik, 0.033), (Skill.Dribbling, 0.033)]),
        new(EngineStyle.SideSwitch, true, EngineZone.MidCentre, 197, [(Skill.LangePaesse, 0.325), (Skill.Uebersicht, 0.228), (Skill.KurzePaesse, 0.122), (Skill.Volleys, 0.091), (Skill.Schusstechnik, 0.076), (Skill.Kopfball, 0.076), (Skill.Schusskraft, 0.066)]),
        new(EngineStyle.SideSwitch, true, EngineZone.AttackLeft, 331, [(Skill.Flanken, 0.245), (Skill.Kopfball, 0.160), (Skill.Uebersicht, 0.100), (Skill.Schnelligkeit, 0.091), (Skill.Stellungsspiel, 0.091), (Skill.LangePaesse, 0.082), (Skill.Dribbling, 0.082), (Skill.Schusstechnik, 0.057), (Skill.AlleinGegenTorwart, 0.039), (Skill.Antritt, 0.027)]),
        new(EngineStyle.SideSwitch, true, EngineZone.AttackCentre, 423, [(Skill.Kopfball, 0.267), (Skill.Stellungsspiel, 0.206), (Skill.Schnelligkeit, 0.135), (Skill.AlleinGegenTorwart, 0.102), (Skill.Schusskraft, 0.080), (Skill.Schusstechnik, 0.066), (Skill.Kreativitaet, 0.035), (Skill.KurzePaesse, 0.035)]),
        new(EngineStyle.SideSwitch, true, EngineZone.AttackRight, 811, [(Skill.Flanken, 0.237), (Skill.Uebersicht, 0.184), (Skill.Dribbling, 0.163), (Skill.Antritt, 0.102), (Skill.KurzePaesse, 0.101), (Skill.Technik, 0.058), (Skill.Torriecher, 0.054), (Skill.Schnelligkeit, 0.047), (Skill.Schusstechnik, 0.032)]),
        new(EngineStyle.SideSwitch, false, EngineZone.BackLeft, 55, [(Skill.Zweikampf, 0.564), (Skill.Schnelligkeit, 0.218), (Skill.Kopfball, 0.127), (Skill.Antritt, 0.055), (Skill.Manndeckung, 0.036)]),
        new(EngineStyle.SideSwitch, false, EngineZone.BackCentre, 167, [(Skill.Kopfball, 0.329), (Skill.Manndeckung, 0.281), (Skill.Zweikampf, 0.132), (Skill.Stellungsspiel, 0.126), (Skill.Schnelligkeit, 0.078), (Skill.Ballbehauptung, 0.036)]),
        new(EngineStyle.SideSwitch, false, EngineZone.BackRight, 31, [(Skill.Manndeckung, 0.287), (Skill.Kopfball, 0.287), (Skill.Stellungsspiel, 0.191), (Skill.Zweikampf, 0.172), (Skill.Antritt, 0.064)]),
    ];

    /// <summary>Opponent term only when his defenders have at least this much check weight in the style.</summary>
    public const int MinOpponentWeight = 50;

    private static bool Counts(Skill s) => !GuideData.SetPieceSkills.Contains(s);

    private static double ZoneScore(Player p, (Skill Skill, double Share)[] shares)
    {
        var used = shares.Where(x => Counts(x.Skill)).ToList();
        var total = used.Sum(x => x.Share);
        return total == 0 ? 0 : used.Sum(x => x.Share * p.SkillValue(x.Skill)) / total;
    }

    /// <summary>Weighted average over the zones where the team has players (players of a pooled position count for both sides).</summary>
    private static double? TeamScore(IReadOnlyList<(Player Player, Position Position)> team,
        IEnumerable<(EngineZone Zone, int Weight, (Skill Skill, double Share)[] Shares)> zones)
    {
        double sum = 0, weight = 0;
        foreach (var (zone, w, shares) in zones)
        {
            var there = team.Where(x => EngineData.ZonesOf(x.Position).Contains(zone)).ToList();
            if (there.Count == 0) continue;
            sum += w * there.Average(x => ZoneScore(x.Player, shares));
            weight += w;
        }
        return weight == 0 ? null : sum / weight;
    }

    private static IEnumerable<(EngineZone, int, (Skill, double)[])> StyleZones(EngineStyle style, bool attacking) =>
        Styles.Where(s => s.Style == style && s.Attacking == attacking).Select(s => (s.Zone, s.Weight, s.Shares));

    private static IEnumerable<(EngineZone, int, (Skill, double)[])> AllZones(bool attacking) =>
        EngineData.Zones.Where(z => z.Attacking == attacking && z.Zone != EngineZone.Keeper).Select(z => (z.Zone, z.Weight, z.Shares));

    /// <param name="own">Own outfield players with their positions.</param>
    /// <param name="opponent">The opponent's outfield players, or null.</param>
    public static StyleFit Fit(EngineStyle style, IReadOnlyList<(Player Player, Position Position)> own,
        IReadOnlyList<(Player Player, Position Position)>? opponent = null)
    {
        var ownFit = (TeamScore(own, StyleZones(style, true)) ?? 0) - (TeamScore(own, AllZones(true)) ?? 0);
        double? oppFit = null;
        if (opponent is { Count: > 0 }
            && Styles.Where(s => s.Style == style && !s.Attacking).Sum(s => s.Weight) >= MinOpponentWeight
            && TeamScore(opponent, StyleZones(style, false)) is { } oppStyle
            && TeamScore(opponent, AllZones(false)) is { } oppAll)
            oppFit = oppStyle - oppAll;
        return new StyleFit(style, ownFit - (oppFit ?? 0), ownFit, oppFit, KeyChecks(style, own));
    }

    public static IReadOnlyList<StyleFit> All(IReadOnlyList<(Player Player, Position Position)> own,
        IReadOnlyList<(Player Player, Position Position)>? opponent = null) =>
        Enum.GetValues<EngineStyle>().Select(s => Fit(s, own, opponent)).ToList();

    /// <summary>
    /// The two skills the style checks most in zones where the team has players, each with the positions that carry
    /// most of it, e.g. "Kopfball (ST, IV), Flanken (LM, RM)".
    /// </summary>
    private static string KeyChecks(EngineStyle style, IReadOnlyList<(Player Player, Position Position)> own)
    {
        var checks = Styles.Where(s => s.Style == style && s.Attacking)
            .SelectMany(s => s.Shares.Where(x => Counts(x.Skill)).Select(x => (s.Zone, x.Skill, W: s.Weight * x.Share,
                Positions: own.Where(o => EngineData.ZonesOf(o.Position).Contains(s.Zone)).Select(o => o.Position).ToList())))
            .Where(x => x.Positions.Count > 0)
            .ToList();
        var parts = checks.GroupBy(x => x.Skill)
            .Select(g => (Skill: g.Key, W: g.Sum(x => x.W),
                // positions of the zones that make up at least a quarter of this skill's weight
                Positions: g.Where(x => x.W >= g.Sum(y => y.W) / 4).OrderByDescending(x => x.W).SelectMany(x => x.Positions).Distinct().ToList()))
            .OrderByDescending(x => x.W).Take(2)
            .Select(x => $"{x.Skill.Text()} ({x.Positions.Positions()})");
        return string.Join(", ", parts);
    }
}
