using System.Text.RegularExpressions;
using WafHelper.Core.Games;
using WafHelper.Core.Model;

namespace WafHelper.Core.Localization;

/// <summary>
/// Game wording (positions, skills, character traits, player types) taken from the game's own translation files
/// (<c>&lt;game&gt;\Editor\Translation\GameText_de-de.txt</c> / <c>GameText_en-uk.txt</c>), so the app uses exactly
/// the terms shown in the game. Built-in fallbacks are used when the game folder is not found.
/// </summary>
public static partial class GameTerms
{
    private static Dictionary<string, string> _texts = new();
    private static string _language = "de";

    /// <summary>Install folder of the game; detected from Steam's library folders when not set.</summary>
    public static string? GameFolder { get; set; } = DetectGameFolder();

    public static bool LoadedFromGame { get; private set; }

    public static void Load(string language)
    {
        _language = language;
        _texts = new Dictionary<string, string>();
        LoadedFromGame = false;
        if (GameFolder is null) return;
        var file = Path.Combine(GameFolder, "Editor", "Translation", language == "en" ? "GameText_en-uk.txt" : "GameText_de-de.txt");
        if (!File.Exists(file)) return;
        foreach (var line in File.ReadLines(file))
        {
            var space = line.IndexOf(' ');
            if (space <= 0 || !line.StartsWith("ID_", StringComparison.Ordinal)) continue;
            var key = line[..space];
            if (key.StartsWith("ID_POS_KURZ_") || key.StartsWith("ID_ATTRIBUT_") || key.StartsWith("ID_GLOSSAR_WORT_") ||
                (key.StartsWith("ID_SPIELPHILOSOPHIE_") && key.Length == "ID_SPIELPHILOSOPHIE_0".Length) ||
                IsNumbered(key, "ID_LAND_") || IsNumbered(key, "ID_SPRACHEN_") || IsNumbered(key, "ID_TALENT_") ||
                IsNumbered(key, "ID_VERLETZUNGSANFAELLIGKEIT_") || key.StartsWith("ID_TRE_") ||
                key.StartsWith("ID_TRAINING_DAY_TITLE_") || key.StartsWith("ID_TRAININGSGRUPPE_") || key.StartsWith("ID_TRAININGGRUPPE"))
                _texts[key] = StripGenderMarkup(line[(space + 1)..].Trim());
        }
        LoadedFromGame = _texts.Count > 0;
    }

    /// <summary>"ID_LAND_43" but not "ID_LAND_KUERZEL_43".</summary>
    private static bool IsNumbered(string key, string prefix) =>
        key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal) && key.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>"{FF#Anführer|Anführerin}" → "Anführer".</summary>
    private static string StripGenderMarkup(string s) => GenderMarkup().Replace(s, m => m.Groups[1].Value);

    [GeneratedRegex(@"\{FF#([^|}]*)\|[^}]*\}")]
    private static partial Regex GenderMarkup();

    private static string Get(string key, string de, string en) =>
        _texts.TryGetValue(key, out var v) && v.Length > 0 ? v : _language == "en" ? en : de;

    public static string Position(Position p) => p == Model.Position.None
        ? "-"
        : Get($"ID_POS_KURZ_{(int)p}", FallbackPositionsDe[(int)p], FallbackPositionsEn[(int)p]);

    public static string Skill(Skill s)
    {
        var (key, de, en) = SkillKeys[s];
        return Get("ID_ATTRIBUT_" + key, de, en);
    }

    public static string Type(PlayerType t) => t switch
    {
        PlayerType.Anfuehrer => Get("ID_GLOSSAR_WORT_ANFUEHRER", "Anführer", "Leader"),
        PlayerType.Kuenstler => Get("ID_GLOSSAR_WORT_KUENSTLER", "Künstler", "Artist"),
        PlayerType.Analytiker => Get("ID_GLOSSAR_WORT_ANALYTIKER", "Analytiker", "Analyst"),
        _ => Get("ID_GLOSSAR_WORT_TEAMSPIELER", "Teamspieler", "Team player"),
    };

    private static readonly string[] PhilosophiesDe =
    [
        "Bus vor dem Tor parken", "Spiel zerstören und direkte Pässe", "Defensiv mit langen Bällen",
        "Abgesichertes, ruhiges Aufbauspiel", "Ballbesitzfußball", "Kontrollierte Offensive",
        "Angriffsfußball mit kurzen Pässen", "Direkter Angriffsfußball", "Volle Attacke",
    ];

    private static readonly string[] PhilosophiesEn =
    [
        "Total defending", "Destroy their game and then direct passes", "Defensive with long balls",
        "Secured, safe and structured play", "Ball possession football", "Controlled offensive",
        "Offensive football with short passes", "Direct offensive football", "All-out attack",
    ];

    /// <summary>Game philosophy 0..8 (order as in the game and the team record).</summary>
    public static string Philosophy(int index) => index is >= 0 and < 9
        ? Get($"ID_SPIELPHILOSOPHIE_{index}", PhilosophiesDe[index], PhilosophiesEn[index])
        : "?";

    /// <summary>Character trait 0..5 (order as stored in the save).</summary>
    public static string Trait(int index) => index switch
    {
        0 => Get("ID_GLOSSAR_WORT_AUFGESCHLOSSENHEIT", "Aufgeschlossenheit", "Openness"),
        1 => Get("ID_GLOSSAR_WORT_PERFEKTIONISMUS", "Perfektionismus", "Perfectionism"),
        2 => Get("ID_GLOSSAR_WORT_GESELLIGKEIT", "Geselligkeit", "Extraversion"),
        3 => Get("ID_GLOSSAR_WORT_VERTRAEGLICHKEIT", "Verträglichkeit", "Agreeableness"),
        4 => Get("ID_GLOSSAR_WORT_SELBSTSICHERHEIT", "Selbstsicherheit", "Confidence"),
        _ => Get("ID_GLOSSAR_WORT_VERHANDLUNGEN", "Verhandlungen", "Negotiations"),
    };

    private static readonly string[] TalentDe = ["Kein besonderes Talent", "Talent", "Großes Talent", "Riesentalent", "Megatalent", "Jahrhunderttalent", "Unerfülltes Versprechen", "Ewiges Talent"];
    private static readonly string[] TalentEn = ["No special talent", "Talent", "Hot prospect", "Huge prospect", "Mega prospect", "Prospect of the century", "Promise not yet fulfilled", "Never really made it"];

    /// <summary>Talent 0..7 as the game names it (0 none … 5 Jahrhunderttalent, 6/7 special status).</summary>
    public static string Talent(int value) => value is >= 0 and < 8
        ? Get($"ID_TALENT_{value}", TalentDe[value], TalentEn[value])
        : "?";

    /// <summary>Country name (<c>ID_LAND_n</c>, same IDs as the player's nationality).</summary>
    /// <summary>A training unit of the game's training screen (<c>ID_TRE_…</c>).</summary>
    public static string TrainingUnit(Coach.TrainingUnit u)
    {
        if (u == Coach.TrainingUnit.Anreise) return Get("ID_ANREISE", "Anreise", "Travel");
        var (key, de, en) = Coach.WeeklyPlanAdvisor.UnitKey(u);
        return Get("ID_TRE_" + key, de, en);
    }

    /// <summary>Day type of the game's season planning (<c>ID_TRAINING_DAY_TITLE_1…5</c>).</summary>
    public static string DayKind(Coach.DayKind k) => k switch
    {
        Coach.DayKind.Regeneration => Get("ID_TRAINING_DAY_TITLE_1", "Regeneration", "Regeneration"),
        Coach.DayKind.Free => Get("ID_TRAINING_DAY_TITLE_2", "Frei", "Free"),
        Coach.DayKind.Load => Get("ID_TRAINING_DAY_TITLE_3", "Belastung", "Strain"),
        Coach.DayKind.Tapering => Get("ID_TRAINING_DAY_TITLE_4", "Tapering", "Tapering"),
        _ => Get("ID_TRAINING_DAY_TITLE_5", "Spiel", "Match"),
    };

    /// <summary>Who takes part in a unit (game: "Alle" / "Reservisten", <c>ID_TRAININGGRUPPE0/2</c>).</summary>
    public static string TrainingParticipants(Coach.Participants who) => who switch
    {
        Coach.Participants.FirstEleven => Get("ID_TRAININGGRUPPE1", "Erste 11", "First 11"),
        Coach.Participants.Reserves => Get("ID_TRAININGGRUPPE2", "Reservisten", "Reserves"),
        _ => Get("ID_TRAININGGRUPPE0", "Alle", "All"),
    };

    /// <summary>Training group of the game's training screen (<c>ID_TRAININGSGRUPPE_…</c>).</summary>
    public static string TrainingGroup(Coach.GroupKind g) => g switch
    {
        Coach.GroupKind.Rebuild => Get("ID_TRAININGSGRUPPE_AUFBAU", "Aufbau", "Rehabilitation"),
        Coach.GroupKind.Condition => Get("ID_TRAININGSGRUPPE_KONDITION", "Kondition", "Stamina"),
        Coach.GroupKind.Regeneration => Get("ID_TRAININGSGRUPPE_REGENERATION", "Regeneration", "Regeneration"),
        _ => Get("ID_TRAININGSGRUPPE_FAEHIGKEITEN", "Fähigkeiten", "Skills"),
    };

    public static string Country(int id) => Get($"ID_LAND_{id}", $"#{id}", $"#{id}");

    /// <summary>Language name (<c>ID_SPRACHEN_n</c>: 1 Deutsch, 2 Englisch, 4 Französisch …).</summary>
    public static string Language(int id) => id switch
    {
        1 => Get("ID_SPRACHEN_1", "Deutsch", "German"),
        2 => Get("ID_SPRACHEN_2", "Englisch", "English"),
        3 => Get("ID_SPRACHEN_3", "Spanisch", "Spanish"),
        4 => Get("ID_SPRACHEN_4", "Französisch", "French"),
        _ => Get($"ID_SPRACHEN_{id}", $"#{id}", $"#{id}"),
    };

    /// <summary>All language IDs the game knows (1…117).</summary>
    public const int LanguageCount = 117;

    private static readonly string[] InjuryDe = ["Sehr gering", "Recht gering", "Normal", "Leicht erhöht", "Stark erhöht"];
    private static readonly string[] InjuryEn = ["Very low", "Relatively minor", "Normal", "Slightly increased", "Significantly increased"];

    /// <summary>Injury proneness 0..4 ("Sehr gering" … "Stark erhöht").</summary>
    public static string InjuryProneness(int value) => value is >= 0 and < 5
        ? Get($"ID_VERLETZUNGSANFAELLIGKEIT_{value}", InjuryDe[value], InjuryEn[value])
        : "?";

    private static readonly string[] FallbackPositionsDe = ["-", "TW", "LAV", "RAV", "IV", "LI", "DM", "LM", "RM", "ZM", "OM", "LAS", "RAS", "HS", "ST"];
    private static readonly string[] FallbackPositionsEn = ["-", "GK", "LWB", "RWB", "CD", "SW", "DM", "LM", "RM", "CM", "AM", "LA", "RA", "DF", "ST"];

    private static readonly Dictionary<Skill, (string Key, string De, string En)> SkillKeys = new()
    {
        [Model.Skill.Abstoesse] = ("ABSTOESSE", "Abstöße", "Goal kicks"),
        [Model.Skill.Abwuerfe] = ("ABWUERFE", "Abwürfe", "Throw-outs"),
        [Model.Skill.AktivesMitspielen] = ("AKTIVES_MITSPIELEN", "Aktives Mitspielen", "Active participation"),
        [Model.Skill.Antritt] = ("ANTRITT", "Antritt", "Acceleration"),
        [Model.Skill.Aufbauspiel] = ("AUFBAUSPIEL", "Aufbauspiel", "Build-up play"),
        [Model.Skill.Ausdauer] = ("AUSDAUER", "Ausdauer", "Stamina"),
        [Model.Skill.Ballbehauptung] = ("BALLBEHAUPTUNG", "Robustheit", "Robustness"),
        [Model.Skill.Ballgewinne] = ("BALLGEWINNE", "Ballgewinne", "Ball wins"),
        [Model.Skill.Dribbling] = ("DRIBBLING", "Dribbling", "Dribbling"),
        [Model.Skill.Ecken] = ("ECKEN", "Ecken", "Corners"),
        [Model.Skill.AlleinGegenTorwart] = ("EINS_GEGEN_EINS_F", "Allein gegen Torwart", "Solo run"),
        [Model.Skill.EinsGegenEins] = ("EINS_GEGEN_EINS_T", "Eins gegen eins", "One on one"),
        [Model.Skill.Einwuerfe] = ("EINWUERFE", "Einwürfe", "Throw-ins"),
        [Model.Skill.ElfmeterTorwart] = ("ELFMETER_T", "Elfmeter (TW)", "Penalty kicks (GK)"),
        [Model.Skill.Elfmeter] = ("ELFMETER_F", "Elfmeter", "Penalty kicks"),
        [Model.Skill.Fangsicherheit] = ("FANGSICHERHEIT", "Fangsicherheit", "Catching"),
        [Model.Skill.Fausten] = ("FAUSTEN", "Fausten", "Punching"),
        [Model.Skill.Flanken] = ("FLANKEN", "Flanken", "Crosses"),
        [Model.Skill.FreistoesseTorwart] = ("FREISTOESSE_T", "Freistöße (TW)", "Free kicks (GK)"),
        [Model.Skill.Freistoesse] = ("FREISTOESSE_F", "Freistöße", "Free kicks"),
        [Model.Skill.Herauslaufen] = ("HERAUSLAUFEN", "Herauslaufen", "Rushing out"),
        [Model.Skill.Kopfball] = ("KOPFBALL", "Kopfball", "Headers"),
        [Model.Skill.Kreativitaet] = ("KREATIVITAET", "Kreativität", "Creativity"),
        [Model.Skill.KurzePaesse] = ("KURZE_PAESSE", "Kurze Pässe", "Short passes"),
        [Model.Skill.LangePaesse] = ("LANGE_PAESSE", "Lange Pässe", "Long passes"),
        [Model.Skill.Manndeckung] = ("MANNDECKUNG", "Manndeckung", "Marking"),
        [Model.Skill.Paraden] = ("PARADEN", "Paraden", "Saves"),
        [Model.Skill.Reflexe] = ("REFLEXE", "Reflexe", "Reflexes"),
        [Model.Skill.Schnelligkeit] = ("SCHNELLIGKEIT", "Schnelligkeit", "Pace"),
        [Model.Skill.Schusskraft] = ("SCHUSSKRAFT", "Schusskraft", "Shot power"),
        [Model.Skill.Schusstechnik] = ("SCHUSSTECHNIK", "Schusstechnik", "Shooting technique"),
        [Model.Skill.Stellungsspiel] = ("STELLUNGSSPIEL", "Stellungsspiel", "Anticipation"),
        [Model.Skill.Technik] = ("TECHNIK", "Technik", "Technique"),
        [Model.Skill.Torriecher] = ("TORRIECHER", "Torriecher", "Goalscoring instinct"),
        [Model.Skill.Uebersicht] = ("UEBERSICHT", "Übersicht", "Overview"),
        [Model.Skill.Volleys] = ("VOLLEYS", "Volleys", "Volleys"),
        [Model.Skill.Zweikampf] = ("ZWEIKAMPF", "Zweikampf", "Tackling"),
    };

    /// <summary>Looks for the game in all Steam library folders: <paramref name="edition"/> first, then every known release.</summary>
    public static string? DetectGameFolder(GameEdition? edition = null)
    {
        var candidates = new List<string>();
        foreach (var steam in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                 })
        {
            var vdf = Path.Combine(steam, "Steam", "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in VdfPath().Matches(File.ReadAllText(vdf)))
                candidates.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        return GameEditions.All.Prepend(edition).OfType<GameEdition>().Distinct()
            .SelectMany(e => candidates.Select(lib => Path.Combine(lib, "steamapps", "common", e.SteamFolder)))
            .FirstOrDefault(Directory.Exists);
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex VdfPath();
}
