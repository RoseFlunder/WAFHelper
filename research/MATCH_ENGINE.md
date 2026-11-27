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

## Scene format (decoded part)

**Player entries** – slots 1–20 are the 20 outfield players, in slot order; 32 = defending goalkeeper (no zone),
33 = attacking goalkeeper (rare), 36 = ball:

    u8 slot, u8 attacking (1 = attacking team), u8 ?, u8 zone, u8 ?, u8 slot, u8 segments, 11 bytes,
    segments × 50 bytes: 3 points (x, y float32), timing floats, ends with ff 04 ff 00 00

x runs along the pitch (the attack goes towards x = 1), y across it (positive = left of the attacking team). The
attacking flag, not the slot number, says the team (slots 1–10 are attackers in 92 % of entries). Path floats can
look like headers: take, for each slot, the last candidate before the next slot's header.

**Zone** = a numpad grid; the scenes are authored in **one generic 4-3-3 per team** (`1 2 2 3 | 5 5 5 | 7 8 9` in
9 of 10 scenes), the game places the real players into it:

| zone | 7 left attack | 8 centre attack | 9 right attack |
|---|---|---|---|
| | 4 left mid (rare) | 5 central midfield (3×) | 6 right mid (rare) |
| | 1 left back | 2 centre back (2×) | 3 right back |

0 = set-piece taker (Freistöße 29 %, Ecken 12 %, Einwürfe 7 %). Average depth from the own goal orders the zones the
same way for both teams (attackers 2: 0.08, 1/3: 0.16, 5: 0.30, 7/9: 0.45, 8: 0.49), and the sides mirror correctly.
The three central midfielders are told apart by depth within the scene (deepest = DM, highest = OM).

**Scene header** (after the name; `waf_scenes.py --types` prints the report below):

    u64 type, u64 frequency weight (%), u16 category (1/2/4, +0x8000 flag), u16 style tags, u32 0, u32 ?, u32 ?, u32 ?,
    u8 0, u8 start area (+37, bitmask), …, f32 factor (+44, 0.6–1.2, unknown), then the first skill-check list

- **Frequency weight**: 100 for 93 % of the scenes; 60–90 almost only for set pieces.
- **Start area**: bitmask from deep to high (128 = behind the own back line, 64 = at the own goal, 32 = own half,
  16/8 = around the halfway line).
- **Almost all scenes start on the left** (y > 0): the game must mirror them for the right side.

Scene types (field `type`, read from the content; share weighted by frequency):

| type | share | scene | most-checked skills (attacking team) |
|---|---|---|---|
| 1 | 20.9 % | build-up through the middle | Übersicht, Kurze Pässe; finishers Allein gegen TW, Torriecher |
| 4 | 11.8 % | wing attack with a cross | wing/full back **Flanken ~50 %**, centre forward **Kopfball 53 %** |
| 5 | 9.1 % | wing attack without a cross | Übersicht, Schnelligkeit, Allein gegen TW |
| 10 | 7.8 % | fast transition from the own goal | **Schnelligkeit 30–46 %** everywhere |
| 2 | 7.3 % | central combination / shot | **Schusstechnik, Schusskraft**, Torriecher |
| 14 | 6.0 % | corner into the box | Ecken 73 %; IV/ST **Kopfball 43–74 %** |
| 19 | 5.7 % | free kick from the side | Flanken, Freistöße; IV/ST Kopfball |
| 12 | 5.6 % | long ball from the back | ST **Schnelligkeit 53 %**, DM/OM Lange Pässe |
| 0 | 5.6 % | short-passing combination | **Kurze Pässe ~40 %**, Übersicht |
| 18 | 4.4 % | direct free kick | Freistöße 45 %, Schusstechnik 33 % |
| 6 / 7 | 3.5 % each | switch of play (6 with a cross) | full back Lange Pässe/Übersicht; IV Aufbauspiel 86 % (7) |
| 3 | 2.8 % | short-range shot | Schusstechnik, Schusskraft |
| 20 | 2.6 % | throw-in | Einwürfe |
| 15 / 16 | 2.4 % / 0.9 % | corner as a cross / short corner | Kopfball / **Volleys ~50 %** |

Style tags (field `tags`, bitmask): **32 = high balls / headers** (21.7 % of scenes: Flanken, ST/IV Kopfball 58–67 %),
**4 = long shots** (11.9 %: Schusstechnik/-kraft of OM, ZM, ST), **128 = dribbling** (2.1 %: Dribbling, Technik,
Schnelligkeit), 2 = direct free kick; 1, 8, 64, 256, 8192 not yet clear.

Category (field `category`, always exactly one): **2 = crosses / aerial** (42 %), **4 = pace / through balls** (29 %:
Schnelligkeit, Allein gegen TW), **1 = finishing and set pieces** (27 %). Hypothesis: these are the team's attack
channels wide / counter / centre (the team record has trained levels `AttacksWide`, `Counter`, `AttacksCentre`) –
not proven.

**Skill checks**: `u64 count`, then `count × { u8 role, 01 01 01 00, u64 38, char[38] }`; character *i* = weight 0–4 of
skill *i* (the **save** order: 14 Elfmeter, 19 Freistöße). **Role = slot** of the same scene (32 = defending keeper).

Share of all check weight (all scenes), by team:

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

### Per zone (left and right pooled in the app)

| Zone | Attacking team | Defending team |
|---|---|---|
| Full back (1/3) | Flanken 23 %, Übersicht 17 %, Lange Pässe 17 %, Schnelligkeit 11 %, Aufbauspiel 9 % | Schnelligkeit 22 %, Zweikampf 21 %, Manndeckung 19 %, Aufbauspiel 13 %, Kopfball 11 % |
| Centre back (2) | **Aufbauspiel 32 %**, **Kopfball 27 %**, Lange Pässe 16 %, Übersicht 8 % | Manndeckung 20 %, Kopfball 17 %, Zweikampf 17 %, Schnelligkeit 13 %, Stellungsspiel 13 % |
| Deep midfield (DM) | Übersicht 22 %, Lange Pässe 21 %, Kurze Pässe 13 %, Schusskraft 9 % | Schnelligkeit 30 %, Manndeckung 21 %, Stellungsspiel 13 % (few checks) |
| Central midfield (ZM) | Übersicht 23 %, Kurze Pässe 19 %, Lange Pässe 19 %, Schusskraft 7 % | very few checks |
| High midfield (OM) | Übersicht 17 %, Kurze Pässe 15 %, Lange Pässe 9 %, shooting 6 % each, Kreativität 4 % | very few checks |
| Wing (7/9) | Schnelligkeit 17 %, Übersicht 14 %, Flanken 12 %, Dribbling 7 %, Kurze Pässe 7 % | hardly any |
| Centre forward (8) | **Kopfball 16 %**, Schnelligkeit 12 %, Übersicht 10 %, Kurze Pässe 9 %, Allein gegen TW 8 %, Torriecher 7 % | hardly any |

The left side is used about twice as often as the right (authoring bias), hence the pooling.

## Defender skills in detail

Defender checks (794 entries) almost never combine Manndeckung and Zweikampf (3×): **Manndeckung** alone (178×) or with
Kopfball (22×) = staying with the attacker, at crosses; **Zweikampf** alone (85×) or with Schnelligkeit (36×) = the
duel for the ball. **Ballgewinne** is hardly a defender check (≈ 15×): 158 of its 173 checks are on attacking roles 2–4
(winning a loose/second ball that starts or keeps an attack). Man-marking assignments on the match screen are not in
the scenes; the game texts (`ID_TM_MANNDECKER_UEBERFORDERT_*`, `ID_TAKTIK_MANNDECKUNG_DROHT`) suggest they add a
tracked duel on top – effect unknown.

## Used in the app (`src/WafHelper.Core/Coach/EngineData.cs`)

- `EngineData.Zones`: check weight and shares per zone and team, generated with `waf_scenes.py --csharp`.
- `EngineData.ZonesOf(position)`: TW → keeper; LAV/RAV → both backs; IV/LI → centre back; DM/ZM/OM → deep / central /
  high midfield; LM/RM/LA/RA → both wings; ST → centre forward; HS → centre forward + high midfield (judgement: the
  scenes have no second striker). Positions with too few defending checks (wings, forwards) are judged like the back
  zone on their side (`MinDefendingWeight`).
- `MatchupAdvisor.SkillEdge`: each defender's score in his position's defending checks against each attacker's score in
  his position's attacking checks, `SkillWeight` 0.3.
- `SceneFit` (`waf_scenes.py --styles-csharp`): check tables per zone for the scene styles behind the tactics settings –
  high balls (tag 32, no set pieces), low wing play (types 4/5/6 without tag 32), long shots (tag 4), dribbling (tag 128),
  counter (types 10/12), corners into the box (14/15) and short (16), side switch (6/7). Fit = the eleven's score in the
  style's checks minus its score in all scenes; with an opponent his defenders' advantage in the same scenes is
  subtracted. `TacticSettingsAdvisor` moves Konter, Distanzschüsse and Dribblings one step up/down from ±0.15, weighs
  Flanken hoch/flach by the two fits (× 3, plus half the old height term and the training levels), drops short corners
  when corners into the box fit clearly better and turns side switches on from +0.15; every reason shows the fit and the
  deciding checks. Fixture vs. Preussen Dortmund 2: Konter viel → mittel (their backs are strong in pace and tackling:
  −0.49), corners into the box +0.28, high balls +0.21.
- Training goals and team focus: weight = ½ guide strength weight + ½ engine relevance (`EngineData.TrainingWeight`);
  the strength formula itself (`GuideData`, calibrated against the game) is unchanged. Effect on the Oldenburg fixture:
  team focus Übersicht, Lange Pässe, Kopfball, Schusskraft, Aufbauspiel (guide only: Ballbehauptung, Ballgewinne,
  Lange Pässe, Übersicht, Ausdauer); keeper goals include Paraden.
- Philosophy stars: skills of the philosophy set in the game (else the recommended one) get +0.15 training weight
  (`TrainingAdvisor.PhilosophyBonus`), only where the skill already has ≥ 0.3 on the position. A tie-breaker: one level
  = ¼ star, and neither the game files nor the guide say how much the stars count (guide p. 60: the philosophy enters
  team strength; "Was ist gut/schlecht" lists "Spielerfähigkeiten passen zur Spielphilosophie"). On the fixture it
  lifts Kopfball to the top of the team focus and changes none of the starters' top-3 goals. The real effect could be
  measured with the game's "Einzelnes Spiel simulieren" (result distribution).

## Open

- How the tactic settings pick scenes: the scene header has types and tags matching the settings (Flanken hoch, Dribblings,
  Distanzschüsse, Seitenwechsel, Flügelspiel, Ecken kurz/Strafraum, Konter), but the selection rules are in the
  compiled code. A test in the game (e.g. Distanzschüsse 0 vs. maximum, count long shots in the match report) would
  show how strongly a setting shifts the mix.
- Category = attack channel (wide / counter / centre)? Tags 1, 8, 64, 256, 8192; the factor at +44.
- Meaning of the check weights 1–4 (probably the strength of the check).
- The two unknown player-header bytes and the timing floats of the path segments.
