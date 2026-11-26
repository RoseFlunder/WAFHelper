using WafHelper.Core.Model;

namespace WafHelper.Core.Coach;

/// <summary>Tables transcribed from "WAF2024 – Der ultimative Guide" (Teil 2.1 Spielerwerte).</summary>
public static class GuideData
{
    private static readonly Position[] FieldColumns =
    [
        Position.LAV, Position.RAV, Position.IV, Position.LI, Position.DM, Position.LM, Position.RM,
        Position.ZM, Position.OM, Position.LA, Position.RA, Position.HS, Position.ST,
    ];

    // Guide p.41: how much a skill counts towards strength on a position (blank = 0).
    //                                        LAV   RAV   IV    LI    DM    LM    RM    ZM    OM    LA    RA    HS    ST
    private static readonly (Skill Skill, double[] W)[] FieldTable =
    [
        (Skill.Antritt,        [1,    1,    1,    0.75, 1,    0.75, 0.75, 1,    1,    1,    1,    1,    1   ]),
        (Skill.Aufbauspiel,    [1,    1,    1,    1,    1,    0,    0,    0,    0,    0,    0,    0,    0   ]),
        (Skill.Ausdauer,       [0.5,  0.5,  0.5,  0.5,  1,    1,    1,    1,    1,    1,    1,    0.75, 0.75]),
        (Skill.Ballbehauptung, [0.5,  0.5,  0.75, 0.75, 1,    0.75, 0.75, 1,    1,    0.75, 0.75, 1,    1   ]),
        (Skill.Ballgewinne,    [1,    1,    1,    1,    1,    0.75, 0.75, 0.5,  0.5,  0.25, 0.25, 0.5,  0.5 ]),
        (Skill.Dribbling,      [0,    0,    0,    0,    0,    0.75, 0.75, 1,    1,    1,    1,    1,    0.75]),
        (Skill.AlleinGegenTorwart, [0, 0,    0,    0,    0,    0,    0,    0,    0.5,  0.75, 0.75, 1,    1   ]),
        (Skill.Flanken,        [1,    1,    0,    0,    0,    1,    1,    0.25, 0.25, 1,    1,    0.25, 0.25]),
        (Skill.Kopfball,       [0.25, 0.25, 1,    1,    1,    0.25, 0.25, 0.5,  0.5,  0.25, 0.25, 0.75, 1   ]),
        (Skill.Kreativitaet,   [0.25, 0.25, 0.25, 0.25, 0.25, 0.5,  0.5,  1,    1,    1,    1,    0.75, 0.75]),
        (Skill.KurzePaesse,    [0.5,  0.5,  0.5,  0.5,  1,    0.5,  0.5,  1,    1,    0.5,  0.5,  0.75, 0.5 ]),
        (Skill.LangePaesse,    [0.5,  0.5,  0.75, 0.75, 1,    0.75, 0.75, 1,    1,    0.5,  0.5,  0.5,  0   ]),
        (Skill.Manndeckung,    [0.5,  0.5,  1,    0.25, 1,    0.25, 0.25, 0.25, 0,    0,    0,    0,    0   ]),
        (Skill.Schnelligkeit,  [1,    1,    1,    1,    0.75, 1,    1,    1,    1,    1,    1,    1,    1   ]),
        (Skill.Schusskraft,    [0.25, 0.25, 0.5,  0.5,  0.75, 0.5,  0.5,  1,    1,    0.5,  0.5,  1,    1   ]),
        (Skill.Schusstechnik,  [0.25, 0.25, 0.5,  0.5,  0.75, 0.5,  0.5,  1,    1,    0.5,  0.5,  1,    1   ]),
        (Skill.Stellungsspiel, [0.75, 0.75, 1,    1,    1,    0.5,  0.5,  0.5,  0.25, 0,    0,    0.25, 0.25]),
        (Skill.Technik,        [0.5,  0.5,  0.5,  0.5,  0.75, 0.75, 0.75, 1,    1,    0.75, 0.75, 1,    1   ]),
        (Skill.Torriecher,     [0,    0,    0,    0,    0.25, 0.5,  0.5,  0.5,  0.75, 0.5,  0.5,  0.75, 1   ]),
        (Skill.Uebersicht,     [0.5,  0.5,  1,    1,    1,    0.25, 0.25, 1,    1,    0.25, 0.25, 0.5,  0.25]),
        (Skill.Volleys,        [0,    0,    0.25, 0.25, 0.5,  0,    0,    0.5,  0.75, 0.25, 0.25, 1,    1   ]),
        (Skill.Zweikampf,      [1,    1,    1,    1,    1,    0.5,  0.5,  0.5,  0,    0,    0,    0,    0   ]),
    ];

    /// <summary>Goalkeeper skills (the guide lists 11; all count fully for TW).</summary>
    public static readonly Skill[] GoalkeeperSkills =
    [
        Skill.Abstoesse, Skill.Abwuerfe, Skill.AktivesMitspielen, Skill.EinsGegenEins, Skill.ElfmeterTorwart,
        Skill.Fangsicherheit, Skill.Fausten, Skill.FreistoesseTorwart, Skill.Herauslaufen, Skill.Paraden, Skill.Reflexe,
    ];

    /// <summary>Set-piece skills: no position weight, but useful for "Aufgaben verteilen".</summary>
    public static readonly Skill[] SetPieceSkills = [Skill.Ecken, Skill.Freistoesse, Skill.Elfmeter, Skill.Einwuerfe];

    /// <summary>
    /// Skills that support each game philosophy (index = <c>ID_SPIELPHILOSOPHIE_n</c>), as shown with icons on the
    /// game's tactics screen ("Spielerfähigkeiten passend zur Spielphilosophie", icons from <c>skills1</c> imageset).
    /// </summary>
    public static readonly IReadOnlyList<Skill[]> PhilosophySkills =
    [
        /* 0 Bus vor dem Tor parken */            [Skill.LangePaesse, Skill.Schnelligkeit, Skill.Antritt, Skill.Schusskraft, Skill.Zweikampf],
        /* 1 Spiel zerstören, direkte Pässe */    [Skill.Antritt, Skill.Schusskraft, Skill.Schnelligkeit, Skill.Zweikampf],
        /* 2 Defensiv mit langen Bällen */        [Skill.LangePaesse, Skill.Antritt, Skill.Kopfball, Skill.Schnelligkeit, Skill.Schusskraft, Skill.Zweikampf],
        /* 3 Abgesichertes Aufbauspiel */         [Skill.Kopfball, Skill.Stellungsspiel, Skill.Technik, Skill.Antritt, Skill.Aufbauspiel],
        /* 4 Ballbesitzfußball */                 [Skill.KurzePaesse, Skill.Technik, Skill.Kopfball, Skill.Stellungsspiel, Skill.Antritt, Skill.Aufbauspiel, Skill.Kreativitaet],
        /* 5 Kontrollierte Offensive */           [Skill.KurzePaesse, Skill.Technik, Skill.Kopfball, Skill.Stellungsspiel, Skill.Antritt, Skill.Aufbauspiel, Skill.Kreativitaet],
        /* 6 Angriffsfußball mit kurzen Pässen */ [Skill.KurzePaesse, Skill.Stellungsspiel, Skill.Technik, Skill.Antritt, Skill.Schnelligkeit, Skill.Kreativitaet],
        /* 7 Direkter Angriffsfußball */          [Skill.KurzePaesse, Skill.Stellungsspiel, Skill.Technik, Skill.Antritt, Skill.Schnelligkeit, Skill.Kreativitaet],
        /* 8 Volle Attacke */                     [Skill.KurzePaesse, Skill.Schnelligkeit, Skill.Antritt, Skill.Zweikampf, Skill.Kreativitaet],
    ];

    /// <summary>
    /// The game's star rating of a philosophy's skills: sum of the matching skill values (−2…+2) over the starting
    /// eleven, 4 points per star, 0–5 (all 9 philosophies verified against the tactics screen, 26.11.2026).
    /// </summary>
    public const int PointsPerPhilosophyStar = 4;

    /// <summary>
    /// Effort ("Aufwand") of each philosophy as shown on the tactics screen, 1 (low) … 5 (maximum):
    /// green Abgesichert, yellow lange Bälle/Ballbesitz/Kontr. Offensive/kurze Pässe, orange Bus/Spiel zerstören/
    /// direkter Angriff, red Volle Attacke.
    /// </summary>
    public static readonly IReadOnlyList<int> PhilosophyEffort = [4, 4, 3, 2, 3, 3, 3, 4, 5];

    /// <summary>
    /// Ausrichtung the tactics screen allows for each philosophy (0 = Extrem defensiv … 5 = Neutral … 10 = Extrem
    /// offensiv; game text: "durch die Spielphilosophie eingeschränkt"), read from the game 27.11.2026.
    /// "Bus vor dem Tor parken" not checked yet – assumed Extrem defensiv only, mirroring "Volle Attacke".
    /// </summary>
    private static readonly (int Min, int Max)[] OrientationRanges =
    [
        /* 0 Bus vor dem Tor parken */            (0, 1),
        /* 1 Spiel zerstören, direkte Pässe */    (0, 5),
        /* 2 Defensiv mit langen Bällen */        (0, 5),
        /* 3 Abgesichertes Aufbauspiel */         (2, 6),
        /* 4 Ballbesitzfußball */                 (2, 8),
        /* 5 Kontrollierte Offensive */           (4, 7),
        /* 6 Angriffsfußball mit kurzen Pässen */ (5, 10),
        /* 7 Direkter Angriffsfußball */          (8, 10),
        /* 8 Volle Attacke */                     (10, 10),
    ];

    /// <summary>Selectable Ausrichtung (0–10) for philosophy <paramref name="index"/>; the full range if unknown.</summary>
    public static (int Min, int Max) OrientationRange(int index) =>
        index >= 0 && index < OrientationRanges.Length ? OrientationRanges[index] : (0, 10);

    private static readonly Dictionary<(Position, Skill), double> Weights = Build();

    private static Dictionary<(Position, Skill), double> Build()
    {
        var d = new Dictionary<(Position, Skill), double>();
        foreach (var (skill, w) in FieldTable)
            for (var i = 0; i < FieldColumns.Length; i++)
                if (w[i] > 0) d[(FieldColumns[i], skill)] = w[i];
        foreach (var s in GoalkeeperSkills) d[(Position.TW, s)] = 1;
        return d;
    }

    public static double Weight(Position p, Skill s) => Weights.TryGetValue((p, s), out var w) ? w : 0;

    public static IEnumerable<(Skill Skill, double Weight)> RelevantSkills(Position p) =>
        Weights.Where(kv => kv.Key.Item1 == p).Select(kv => (kv.Key.Item2, kv.Value)).OrderByDescending(x => x.Value);

    /// <summary>Guide p.42: learning speed 1 = fast, 2 = medium, 3 = slow.</summary>
    public static int LearnTime(Skill s) => s switch
    {
        Skill.Abstoesse or Skill.Abwuerfe or Skill.AktivesMitspielen or Skill.Fausten => 1,
        Skill.Antritt or Skill.Dribbling or Skill.Fangsicherheit or Skill.Flanken or Skill.Freistoesse
            or Skill.Herauslaufen or Skill.Kreativitaet or Skill.KurzePaesse or Skill.Reflexe or Skill.Schnelligkeit
            or Skill.Schusstechnik or Skill.Stellungsspiel or Skill.Technik or Skill.Torriecher or Skill.Volleys => 3,
        _ => 2,
    };

    /// <summary>Guide p.42: learning depends on age for these skills.</summary>
    public static bool AgeDependent(Skill s) => s is Skill.AktivesMitspielen or Skill.Antritt or Skill.Aufbauspiel
        or Skill.Ausdauer or Skill.Dribbling or Skill.Kreativitaet or Skill.Paraden or Skill.Reflexe or Skill.Schnelligkeit
        or Skill.Schusstechnik or Skill.Technik or Skill.Torriecher or Skill.Uebersicht;

    /// <summary>Guide p.46: from the critical age (TW 35, field 31) these skills decay.</summary>
    public static readonly Skill[] DecayingWithAge = [Skill.Reflexe, Skill.Antritt, Skill.Ausdauer, Skill.Schnelligkeit];
}
