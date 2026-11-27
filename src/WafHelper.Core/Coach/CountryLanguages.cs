using WafHelper.Core.Localization;
using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

public enum LanguageFit { Native, Speaks, Teammates, FewTeammates, CoachOnly, Nobody }

/// <summary>How well a player can communicate in a squad (game reasons for dissatisfaction:
/// <c>ID_ZUFRIEDENHEIT_PUNKT_40</c> "Kaum Verständigung im Team möglich", <c>_41</c> "Wenige Kollegen mit gleicher Sprache",
/// <c>_42</c> "Spricht Landesprache nicht").</summary>
public sealed record LanguageAssessment(LanguageFit Fit, int Language, int Teammates, string Text)
{
    /// <summary>Score effect in the squad planner (heuristic).</summary>
    public double ScoreEffect => Fit switch
    {
        LanguageFit.Native => 0.3,
        LanguageFit.Speaks => 0.15,
        LanguageFit.Teammates => -0.3,
        LanguageFit.FewTeammates => -0.5,
        LanguageFit.CoachOnly => -0.7,
        _ => -1.0,
    };

    public bool IsProblem => Fit >= LanguageFit.FewTeammates;
}

/// <summary>
/// Fallback languages per country (game country IDs = player record byte 56 = <c>ID_LAND_n</c>; language IDs =
/// <c>ID_SPRACHEN_n</c>) and the language check. A player's own languages come from the save (record bytes 100–104,
/// <see cref="Player.Languages"/>); this hand-made table of official / widely spoken languages (main language first) is
/// used only when a record has none, and for the mother tongue.
/// </summary>
public static class CountryLanguages
{
    public const int German = 1, English = 2;

    private static readonly Dictionary<int, int[]> Table = new()
    {
        [1] = [42, 90], [2] = [10], [3] = [20], [4] = [10, 4, 37], [5] = [93, 2], [6] = [2], [7] = [3, 4], [8] = [5],
        [9] = [2], [10] = [2], [11] = [3, 4, 61], [12] = [3], [13] = [49, 25], [14] = [88, 9], [15] = [50, 25],
        [16] = [18, 19], [17] = [2], [18] = [2], [19] = [10], [20] = [32], [21] = [2], [22] = [9, 4, 1], [23] = [2, 3],
        [24] = [4], [25] = [2], [26] = [58], [27] = [3, 91, 51], [28] = [13], [29] = [96, 2], [30] = [5], [31] = [2],
        [32] = [33], [33] = [44], [34] = [4, 84], [35] = [75, 4], [36] = [2], [37] = [3], [38] = [31], [39] = [2],
        [40] = [3], [41] = [88, 9], [42] = [6], [43] = [1], [44] = [2], [45] = [3], [46] = [4, 10, 38], [47] = [3],
        [48] = [3], [49] = [4], [50] = [2], [51] = [15, 10], [52] = [59], [53] = [6], [54] = [62, 2], [55] = [23, 16],
        [56] = [4], [57] = [4, 61], [58] = [2, 46, 113], [59] = [39], [60] = [2, 117, 60], [61] = [2, 3], [62] = [2],
        [63] = [14], [64] = [2], [65] = [3, 92], [66] = [4, 64], [67] = [5], [68] = [2], [69] = [66, 4], [70] = [3],
        [71] = [69, 2], [72] = [30, 2], [73] = [33, 68], [74] = [10, 77], [75] = [90], [76] = [2], [77] = [21],
        [78] = [22], [79] = [8], [80] = [2, 89], [81] = [12], [82] = [10], [83] = [10], [84] = [71], [85] = [4, 2],
        [86] = [2, 4], [87] = [5], [88] = [29, 25], [89] = [10], [90] = [35, 2], [91] = [74, 25], [92] = [3],
        [93] = [10, 4], [94] = [20, 13], [95] = [4, 79], [96] = [4, 79], [97] = [27], [98] = [27], [99] = [13],
        [100] = [3], [101] = [10], [102] = [78], [103] = [95, 2], [104] = [43, 25], [105] = [10, 4], [106] = [2, 76],
        [107] = [10], [108] = [1], [109] = [80], [110] = [1, 4], [111] = [69, 5], [112] = [82, 4], [113] = [55, 2],
        [114] = [33], [115] = [57], [116] = [4, 46], [117] = [36, 2], [118] = [10, 37, 4], [119] = [10], [120] = [85, 2, 4],
        [121] = [3], [122] = [28, 25], [123] = [83], [124] = [13], [125] = [2], [126] = [5, 81], [127] = [53],
        [128] = [2, 87, 47, 56], [129] = [86], [130] = [4], [131] = [2], [132] = [3], [133] = [9], [134] = [4, 45],
        [135] = [2, 45, 115, 67], [136] = [2], [137] = [26], [138] = [10], [139] = [1], [140] = [102, 5], [141] = [109, 34, 2],
        [142] = [10], [143] = [3], [144] = [105, 2], [145] = [3, 65], [146] = [3, 91], [147] = [63, 2], [148] = [7],
        [149] = [5], [150] = [3, 2], [151] = [40, 20], [152] = [75, 4, 2], [153] = [28], [154] = [25], [155] = [2],
        [156] = [2, 52], [157] = [93, 2], [158] = [8], [159] = [10], [160] = [2], [161] = [16], [162] = [1, 4, 8],
        [163] = [4, 113], [164] = [13], [165] = [2, 4], [166] = [2], [167] = [2, 97], [168] = [2, 31, 33, 101], [169] = [17],
        [170] = [41], [171] = [38, 10], [172] = [3], [173] = [98, 101], [174] = [2], [175] = [2], [176] = [2],
        [177] = [2, 47, 114, 116], [178] = [10, 2], [179] = [2, 10], [180] = [9], [181] = [99, 2], [182] = [10], [183] = [5],
        [184] = [90, 25], [185] = [4], [186] = [38, 10], [187] = [35, 2], [188] = [103], [189] = [4, 60], [190] = [106, 2],
        [191] = [2], [192] = [4, 10], [193] = [17], [194] = [10, 4], [195] = [11], [196] = [107], [197] = [2], [198] = [2, 35],
        [199] = [108, 25], [200] = [24], [201] = [3], [202] = [2], [203] = [110, 25], [204] = [54, 2, 4], [205] = [3],
        [206] = [10], [207] = [111], [208] = [2], [209] = [112, 25], [210] = [94, 4], [211] = [14, 11],
    };

    /// <summary>Languages of a country, main language first (empty if unknown).</summary>
    public static IReadOnlyList<int> Of(int country) => Table.TryGetValue(country, out var l) ? l : [];

    /// <summary>Languages the player speaks: from the save (record bytes 100–104), the home country's otherwise.</summary>
    public static IReadOnlyList<int> Of(Player p) => p.Languages.Count > 0 ? p.Languages : Of(p.Nationality);

    /// <summary>Mother tongue: the home country's main language if he speaks it, else the first he speaks.</summary>
    public static int MainLanguage(Player p)
    {
        var home = Of(p.Nationality).FirstOrDefault();
        var spoken = Of(p);
        return home != 0 && spoken.Contains(home) ? home : spoken.FirstOrDefault(home);
    }

    /// <summary>The club's language: the main language of the squad's most common nationality (Oldenburg: Deutsch).</summary>
    public static int ClubLanguage(IEnumerable<Player> squad) =>
        squad.GroupBy(MainLanguage).Where(g => g.Key != 0).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(German);

    /// <summary>How <paramref name="p"/> could communicate in <paramref name="squad"/> with a coach speaking <paramref name="coach"/>.</summary>
    public static LanguageAssessment Assess(Player p, IReadOnlyCollection<Player> squad, int clubLanguage, IReadOnlyCollection<int> coach)
    {
        var langs = Of(p);
        if (langs.Count == 0) return new LanguageAssessment(LanguageFit.Speaks, 0, 0, Loc.T("Lang_Unknown"));
        var main = MainLanguage(p);
        var also = string.Join(", ", langs.Where(l => l != clubLanguage).Select(GameTerms.Language));
        var learning = p.LearningLanguage != 0 ? Loc.F("Lang_Learning", GameTerms.Language(p.LearningLanguage), p.LearningProgress) : "";
        if (main == clubLanguage)
            return new LanguageAssessment(LanguageFit.Native, main, 0, Loc.F("Lang_Native", GameTerms.Language(main))
                + (also.Length > 0 ? Loc.F("Lang_Also", also) : "") + learning);
        if (langs.Contains(clubLanguage))
            return new LanguageAssessment(LanguageFit.Speaks, clubLanguage, 0, Loc.F("Lang_Speaks", GameTerms.Language(clubLanguage))
                + (also.Length > 0 ? Loc.F("Lang_Also", also) : "") + learning);
        // learning the club language: the problem shrinks with his progress (text only)
        if (p.LearningLanguage == clubLanguage) learning = Loc.F("Lang_LearningLocal", GameTerms.Language(clubLanguage), p.LearningProgress);
        // best shared language with the squad (players of other countries count when they share any official language)
        var (lang, mates) = langs
            .Select(l => (l, n: squad.Count(o => o.Id != p.Id && Of(o).Contains(l))))
            .OrderByDescending(x => x.n).First();
        var name = GameTerms.Language(lang);
        var local = GameTerms.Language(clubLanguage);
        if (mates >= 2) return new LanguageAssessment(LanguageFit.Teammates, lang, mates, Loc.F("Lang_Teammates", name, mates, local) + learning);
        if (mates == 1) return new LanguageAssessment(LanguageFit.FewTeammates, lang, mates, Loc.F("Lang_FewTeammates", name, local) + learning);
        var coachLang = langs.FirstOrDefault(coach.Contains);
        if (coachLang != 0) return new LanguageAssessment(LanguageFit.CoachOnly, coachLang, 0, Loc.F("Lang_CoachOnly", GameTerms.Language(coachLang), local) + learning);
        return new LanguageAssessment(LanguageFit.Nobody, main, 0, Loc.F("Lang_Nobody", string.Join("/", langs.Select(GameTerms.Language)), local) + learning);
    }
}
