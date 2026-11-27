using WafHelper.Core.Localization;

namespace WafHelper.Core.Model;

/// <summary>Positions as used by the game (Editor.Defines+ePlayerPosition).</summary>
public enum Position : byte
{
    None = 0, TW = 1, LAV = 2, RAV = 3, IV = 4, LI = 5, DM = 6, LM = 7,
    RM = 8, ZM = 9, OM = 10, LA = 11, RA = 12, HS = 13, ST = 14,
}

/// <summary>Skills as used by the game (Editor.Spieler+ePlayerSkills).</summary>
public enum Skill : byte
{
    Abstoesse = 1, Abwuerfe = 2, AktivesMitspielen = 3, Antritt = 4, Aufbauspiel = 5,
    Ausdauer = 6, Ballbehauptung = 7, Ballgewinne = 8, Dribbling = 9, Ecken = 10,
    // 14/15 and 19/20: the field-player skill comes first in the save (slots 14 and 19 are held only by field players,
    // 15 and 20 only by goalkeepers – 84 861 players, 27.11.2026), unlike the editor's enum order
    AlleinGegenTorwart = 11, EinsGegenEins = 12, Einwuerfe = 13, Elfmeter = 14,
    ElfmeterTorwart = 15, Fangsicherheit = 16, Fausten = 17, Flanken = 18, Freistoesse = 19,
    FreistoesseTorwart = 20, Herauslaufen = 21, Kopfball = 22, Kreativitaet = 23, KurzePaesse = 24,
    LangePaesse = 25, Manndeckung = 26, Paraden = 27, Reflexe = 28, Schnelligkeit = 29,
    Schusskraft = 30, Schusstechnik = 31, Stellungsspiel = 32, Technik = 33, Torriecher = 34,
    Uebersicht = 35, Volleys = 36, Zweikampf = 37,
}

public enum PlayerType { Anfuehrer, Kuenstler, Analytiker, Teamspieler }

/// <summary>State of a node in the development matrix (upper 4 bits of a matrix entry).</summary>
public enum SkillOptionState
{
    /// <summary>Learned strength (green node).</summary>
    Learned = 2,
    /// <summary>Learned second level (++), its own node (Fritsche: Zweikampf ++).</summary>
    LearnedTwice = 3,
    /// <summary>Can be chosen as training goal now (white node, edge to a learned one).</summary>
    Choosable = 6,
    /// <summary>Second level (+ → ++) can be chosen now (Niebuhr: Ballgewinne +1 in training).</summary>
    ChoosableTwice = 7,
    /// <summary>Visible but not reachable yet (faded node) – needs an adjacent strength, and no weakness on the edge.</summary>
    Locked = 8,
    /// <summary>Second level not reachable yet.</summary>
    LockedTwice = 9,
}

/// <summary>A node of the development matrix. States other than the named ones (seen: 7, 9) are kept as they are.</summary>
public readonly record struct SkillOption(Skill Skill, SkillOptionState State);

public enum Line { Tor, Abwehr, Mittelfeld, Angriff }

/// <summary>Satisfaction levels as stored by the game (record byte 256, bits 3–5).</summary>
public enum Satisfaction { WillWeg = 0, Unzufrieden = 1, Zufrieden = 2, SehrZufrieden = 3, Gluecklich = 4 }

/// <summary>Display texts in the current language (game wording where the game has a term).</summary>
public static class Names
{
    public static string Text(this Skill s) => GameTerms.Skill(s);
    public static string Text(this Position p) => GameTerms.Position(p);
    public static string Text(this PlayerType t) => GameTerms.Type(t);
    public static string Text(this Line l) => Loc.T($"Line_{l}");

    public static string Positions(this IEnumerable<Position> ps) => string.Join(", ", ps.Select(p => p.Text()));

    public static string Text(this Satisfaction s) => Loc.T($"Sat_{s}");

    /// <summary>Guide (Spielerwerte): +0.2 happy, +0.1 very satisfied, −1 unhappy, −2 wants to leave.</summary>
    public static double StrengthEffect(this Satisfaction s) => s switch
    {
        Satisfaction.Gluecklich => 0.2,
        Satisfaction.SehrZufrieden => 0.1,
        Satisfaction.Unzufrieden => -1.0,
        Satisfaction.WillWeg => -2.0,
        _ => 0.0,
    };

    public static Line LineOf(this Position p) => p switch
    {
        Position.TW => Line.Tor,
        Position.LAV or Position.RAV or Position.IV or Position.LI => Line.Abwehr,
        Position.DM or Position.LM or Position.RM or Position.ZM or Position.OM => Line.Mittelfeld,
        _ => Line.Angriff,
    };

    public static string SkillLevel(int v) => v switch
    {
        -2 => "−−", -1 => "−", 1 => "+", 2 => "++", _ => "",
    };
}
