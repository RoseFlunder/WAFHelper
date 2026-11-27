# Match engine – what the game files show

Stand: 27.11.2026 · Script: [waf_scenes.py](waf_scenes.py)

## Where the engine lives

- Code: native, in `waf2024.exe` / `areunion.dll` (no scripts, no tunable config files). RTTI names show the
  structure: `MATCHSCENEDATA`, `MATCHSCENEDECISIONS`, `MATCHSCENEPLAYERSKILLS`, `MATCHSCENEBALLPATH`,
  `INGAMEMATCHEXPECTEDGOALS`, `INGAMEMATCHDESERVEDGOALS`, `CLUBATTACKEDITOR…`, `INGAMETACTICALANALYSISATTACKS`.
- Data: `datafiles.wsz` is a plain zip; every file in `datafiles/gamedata/` is zstd-compressed.
  `scenedata.bin` (57 MB unpacked) is the **scene library**: 1 815 attack scenes (`Angriff_###_N[_#]`,
  5 497 copies/variants) with player paths, ball path, decisions and **skill checks per participant**.
  `scenemode.bin`, `texteventlist.bin`, `randomevents.bin` are not decoded yet.
- The engine is **scene-based**: a match is a sequence of pre-built attacks; the participants' skills decide how far a
  scene gets.

## Skill checks per participant

Entry: `u64 count`, then `count × { u8 role, 01 01 01 00, u64 38, char[38] }`; character *i* = weight 0–4 of skill *i*
(the **save** order: 14 Elfmeter, 19 Freistöße – field-player variants are the ones used, e.g. role 1 with skill 19
starts free-kick scenes). Roles: **1–10 attackers** in order of involvement (1 = ball carrier at the start),
**11–20 defenders**, 32 = defending goalkeeper, 31 = attacking goalkeeper (rare).

Share of all check weight (all scenes):

| Attackers (32 331) | | Defenders (2 514) | | Goalkeeper (6 121) | |
|---|---|---|---|---|---|
| Übersicht | 13.8 % | **Manndeckung** | 20.1 % | Paraden | 32.7 % |
| Schnelligkeit | 10.2 % | Kopfball | 17.7 % | Reflexe | 31.9 % |
| Kurze Pässe | 9.4 % | Zweikampf | 15.9 % | Fangsicherheit | 23.7 % |
| Lange Pässe | 7.8 % | Schnelligkeit | 15.7 % | Herauslaufen | 9.1 % |
| Kopfball | 7.2 % | Stellungsspiel | 12.6 % | Fausten | 1.1 % |
| Flanken | 6.8 % | Schusskraft (Blocken?) | 3.8 % | Eins gegen eins | 0.8 % |
| Schusstechnik | 5.3 % | Ballbehauptung | 2.8 % | | |
| Schusskraft | 5.1 % | Antritt | 2.7 % | | |
| Torriecher | 4.3 % | | | | |
| Dribbling | 4.3 % | | | | |
| Allein gegen Torwart | 4.0 % | | | | |

Never or almost never checked in scenes: Ausdauer, Aktives Mitspielen, Abstöße, Abwürfe, Einwürfe (they act outside
the scenes – fitness drain, build-up, set pieces).

Role 1 (who starts the attack): Übersicht, Lange Pässe, Kurze Pässe, Flanken, Aufbauspiel, Freistöße, Schnelligkeit.
Roles 3–10 (finishers): Schnelligkeit, Kopfball, Allein gegen Torwart, Torriecher, Schusskraft/-technik, Volleys.

## Defender skills in detail

Defender checks (794 entries) almost never combine Manndeckung and Zweikampf (3×): **Manndeckung** alone (178×) or with
Kopfball (22×) = staying with the attacker, at crosses; **Zweikampf** alone (85×) or with Schnelligkeit (36×) = the
duel for the ball. **Ballgewinne** is hardly a defender check (≈ 15×): 158 of its 173 checks are on attacking roles 2–4
(winning a loose/second ball that starts or keeps an attack). Man-marking assignments on the match screen are not in
the scenes; the game texts (`ID_TM_MANNDECKER_UEBERFORDERT_*`, `ID_TAKTIK_MANNDECKUNG_DROHT`) suggest they add a
tracked duel on top – effect unknown.

## Used in the app (`src/WafHelper.Core/Coach/EngineData.cs`)

- `EngineData.Shares`: the table above per role group (Starter = role 1, Support = 2, Finish = 3–10, Defend, Keeper),
  generated with `waf_scenes.py --csharp`.
- `EngineData.RolesOf(position)`: **assumed** mix of roles per position (e.g. IV = 75 % Defend + 25 % Starter,
  ST = 85 % Finish + 15 % Support) until the slot → position part of the scenes is decoded.
- `MatchupAdvisor.SkillEdge`: defenders' score in the Defend checks against the forwards' score in the Finish checks
  (no pitch-side difference – the scenes carry none), `SkillWeight` 0.3.
- Training goals and team focus: weight = ½ guide strength weight + ½ engine relevance (`EngineData.TrainingWeight`);
  the strength formula itself (`GuideData`, calibrated against the game) is unchanged. Effect on the Oldenburg fixture:
  team focus Übersicht, Kopfball, Lange Pässe, Manndeckung, Schusskraft (was Ballbehauptung, Ballgewinne, Lange
  Pässe, Übersicht, Ausdauer); keeper goals now include Paraden.
- Philosophy stars: skills of the philosophy set in the game (else the recommended one) get +0.15 training weight
  (`TrainingAdvisor.PhilosophyBonus`), only where the skill already has ≥ 0.3 on the position. A tie-breaker: one level
  = ¼ star, and neither the game files nor the guide say how much the stars count (guide p. 60: the philosophy enters
  team strength; "Was ist gut/schlecht" lists "Spielerfähigkeiten passen zur Spielphilosophie"). On the fixture it
  lifts Kopfball to the top of the team focus and changes none of the starters' top-3 goals. The real effect could be
  measured with the game's "Einzelnes Spiel simulieren" (result distribution).

## Open

- Role → position: the player entries per scene (slot, team, start coordinates) are not decoded; with them the
  weights can be split per position (e.g. what a LA vs. ST is checked on).
- Scene header: category/side/philosophy, i.e. which scenes a formation or philosophy plays.
- Meaning of the weights 1–4 (probably the strength of the check).
