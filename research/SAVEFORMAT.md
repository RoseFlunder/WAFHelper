# WAF2024 savegame format (reverse-engineered)

Status: research notes, verified against `Oldenburg2.bin` (season 2027) and the editor DB.
Decoder prototype: [waf_save.py](waf_save.py).

## Locations

| Path | Content |
|---|---|
| `%USERPROFILE%\Saved Games\We Are Football\saves_waf2024\*.bin` | Savegames (`autosave_1..10` rotate every few minutes) |
| `%USERPROFILE%\Saved Games\We Are Football\DatabaseWAF2024\WeAreFootball2024.sqlite` | Editor start DB (SQLite) – schema reference only |
| `%USERPROFILE%\Saved Games\We Are Football\waf2024\<Manager>.lineup` | Saved named lineups ("Stamm11") |
| `D:\SteamLibrary\steamapps\common\WeAreFootball2024\Editor\Editor.exe` | .NET editor – enums for positions/skills (read via reflection) |

## Container

* Bytes `0..339`: uncompressed header (u32 version-ish, manager name at 0x14 (UTF-8, zero padded), club badge file at 0x54, ...).
* Byte `340..EOF`: **one zstd frame** → ~320 MB raw data.
* All values little endian. Dates are **Julian day numbers** (u32), `date = fromordinal(jd - 1721425)`.

## Player block

`[u64 count][count × 353-byte records]` — at raw offset `0x435B17` in the sample save
(found by signature: 20 consecutive records with a plausible birth JD at +28).
IDs are ascending, gaps = deleted players. In the running game (`waf2024.exe`, native C++) the same
records live in RAM with a 416-byte stride; the first ~345 bytes are byte-identical → the save is a raw struct dump
(C++ bit-fields), so the same decoder works for live memory reading (`ReadProcessMemory`).

### Record layout (offsets from record start; `byte+bit:width`)

| Field | Location | Notes / confidence |
|---|---|---|
| Player ID | `0` u64 | used by club lists |
| First name index | `8+0:18` | index into first-name pool |
| Last name index | `8+18:18` | index into last-name pool |
| **Stufe (level)** | `32+0:5` | 1..20; ✅ verified in-game (19 players + profile) |
| **Form** | `32+5:4` | 0..10; ✅ exact for 19 players |
| **Höchster Karrierewert** | `33+5:5` | equals level for all sampled players, ✅ profile stars |
| **Kondition** | `41` u8 | 0..100; ✅ profile (Bluhm 97) |
| **Fatigue** | `50` u8 | **Frische = 100 − value**; byte 50 = bytes 46+47+48 (sub-components) ✅ |
| *derived* Fit. (squad list) | — | `Kondition × Frische / 100`, exact for all 19 |
| **Fortschritt** (level progress) | `118` u16 | 263 for Bluhm (profile "263 / 550"); threshold not stored here |
| Team strength rank | `160+3:5` | 1 = strongest in own team |
| **Injured until** | `96` u32 JD | unavailable (injured / rebuild training / diagnosis) up to and including this date; past = fit. ✅ 5 players vs in-game injury list (1, 2, 4, 9, 30 days) — game shows `max(1, until − today)` |
| Injury type | `108` u8 (?) | same value for two "Jochbeinbruch" cases, but no simple mapping to `ID_VERLETZUNG_n` yet |
| **Satisfaction** | `256+0:6` | bits 3–5 = level 0 will weg · 1 unzufrieden · 2 zufrieden · 3 sehr zufrieden · 4 glücklich; bits 0–2 = step 0..4 within the level (profile bar). ✅ 7 players vs. smileys (2nd-team list + Bluhm), all 84 785 players in range. Strength effect (guide): +0.2 / +0.1 / 0 / −1 / −2, not contained in the displayed "Stä." |
| Swag factor | `33+1:4` | 100 % vs DB |
| Talent | `34+6:4` | 100 % vs DB |
| Foot | `35+2:4` | 100 % vs DB |
| Birth date | `28` u32 JD | 100 % |
| Own-club marker | `36` u8 | `0xFF` for everyone else; small numbers for some players of the manager's club — meaning TBD |
| Height (cm) | `40` u8 | 100 % |
| Main position | `52+0:4` | 100 %, enum below |
| Secondary pos 1..3 | `52+4:4`, `53+0:4`, `53+4:4` | 100 % |
| Nationality | `56` u8 | 100 % vs DB country id |
| Skills 1..37 | word `w = s//8` at byte `60 + 4w`, bit `3*(s%8)`, width 3 | value `0..4` = `--, -, neutral, +, ++` (≈95–99 % vs 3-year-old DB) |
| Character ×6 | `80+0`, `80+3`, `80+6`, `81+1`, `81+4`, `81+7` (3 bit each) | In-game names: Aufgeschlossenheit, Perfektionismus, Geselligkeit, Verträglichkeit, Selbstsicherheit, Verhandlungen; 0..4 (98.6 % vs DB, ✅ exact vs Bluhm's profile) |
| Injury proneness | `92+0:3` | 58 % (changes in game) |
| Flexibility (Können) | `92+3:3` | 100 % |
| Flexibility (Wollen) | `92+6:3` | 100 % |
| Experience | `93+1:3` | 100 % |
| Hardness | `93+4:4` | 100 % |
| Skin / hair | `-5`… (in previous 8 bytes before name block) | appearance, irrelevant |

Not stored in the player record: shirt number, appearances/goals (season stats), displayed Stärke
(computed: level ± skills/position, + satisfaction bonus). Skill 14 (`SKILL_GK_PENALTYTAKING`) shows up on some
field players — enum/slot mapping for 14/15 still to double-check against the in-game icons.

**Still unknown:** Biss (hunger), injury status/type, suspensions, contract, training goals, player type
(Anführer/Künstler/…, derived in-game from character + skills), shirt number.

### Enums (from `Editor.exe`)

Positions: 1 TW, 2 LAV, 3 RAV, 4 IV, 5 LI, 6 DM, 7 LM, 8 RM, 9 ZM, 10 OM, 11 LA, 12 RA, 13 HS, 14 ST.

Skills: 1 Abstöße, 2 Abwürfe, 3 Aktives Mitspielen, 4 Antritt, 5 Aufbauspiel, 6 Ausdauer, 7 Ballbehauptung,
8 Ballgewinne, 9 Dribbling, 10 Ecken, 11 Allein gegen Torwart, 12 Eins gegen eins (TW), 13 Einwürfe, 14 Elfmeter TW,
15 Elfmeter, 16 Fangsicherheit, 17 Fausten, 18 Flanken, 19 Freistöße TW, 20 Freistöße, 21 Herauslaufen, 22 Kopfball,
23 Kreativität, 24 Kurze Pässe, 25 Lange Pässe, 26 Manndeckung, 27 Paraden, 28 Reflexe, 29 Schnelligkeit,
30 Schusskraft, 31 Schusstechnik, 32 Stellungsspiel, 33 Technik, 34 Torriecher, 35 Übersicht, 36 Volleys, 37 Zweikampf.

## Name pools

Directly after the player block area: `[u64 count][count × (u64 len, UTF-8 bytes)]` for first names
(83 377 entries in sample), immediately followed by the same for last names (50 634).

## Club data (partial)

* Just before the player block: sorted list (u32) of every player ID that ever played for the manager's club.
* At ~`0x5792940`: repeated u32 lists of ~24 player IDs (2-byte misaligned) — looks like lineup/matchday squad history.
  These are 25-slot lists (`0`-padded) of the **current squad** in different orders (9 lists in the sample).
* The player record has **no club field** (no shared value across the 24 squad members).
* Live memory: the squad is a contiguous u32 list in UI order — 11 starters, then 8 bench, then the rest
  (found next to formation coordinates `227, 879, 626, …` that also appear in `<Manager>.lineup`).
* **Open:** a robust, offset-free way to locate the current squad list in the save.

## Live memory (running game)

Implemented in `src/WafHelper.Core/Live/` (read-only: `PROCESS_QUERY_INFORMATION | PROCESS_VM_READ`).

* Player records live on the heap (committed, private, read/write regions), 16-byte aligned, **not** in one array
  (newer players are allocated separately). Bytes 0..352 are identical to the save record → same decoder,
  names resolved with the save's name pools.
* Record identification: `u64 id` (upper half 0) + same 8-byte name block, birth JD and height as in the save.
* The lineup screen order is a contiguous `u32` list of player IDs: 11 starters, then the bench (9), then the rest
  (two identical copies seen). Chosen by: overlap with the saved squad, first entry is a goalkeeper, length, copies.
* `ReadProcessMemory` delivers ~340 MB/s per thread; scanning ~2.9 GB in parallel (16 threads) takes ~3 s.
  Afterwards only the cached addresses are re-read (≈1 ms); a full rescan happens when they no longer validate.

## Current game date

**Live (running game):** global u32 Julian day at **`waf2024.exe + 0x16FB124`** (module data, survives restarts
as long as the executable is unchanged). Found by recording all 589 locations holding 09.09.2027 and advancing two
days in-game: 129 moved by exactly +2, one of them in the module — the rest are heap copies. The app validates the
value (plausible date, ≤ 45 days from the heap estimate) and falls back to the estimate otherwise. To re-locate it
after a game update use `tests/WafHelper.Core.Tests/GameDateProbe.cs` (`WAF_PROBE=snapshot` / `compare`).

**Save game / fallback:** estimated as follows.

Not stored in an obvious place (the save header date at `0x14` is *not* today — e.g. 05.07.2027 while the game
was at 06.09.2027). Estimated instead (`GameDateEstimator`): count how often each Julian day occurs as a u32.

* Past days are dense: weekdays ≥ ~1 100 hits, matchdays 10 000–35 000 (matches, training, news, statistics).
* Today and the future are sparse: ~200–800 hits (fixtures, injury ends; future matchdays ~2 000).
* Today = the **last busy→quiet transition**: a day below 60 % of the weekday floor (25th percentile of the
  previous 28 days), preceded by a busy day and followed by a quiet week. Earlier quiet stretches (summer break)
  end in busy days again; single-day spikes (career start, contract ends on 30.06.) don't affect the percentile.
* Verified live on 06.09.2027 and — after simulating three days without a matchday — on 09.09.2027
  (injury days 6 / 27 / 1 exactly as in the game's injury list). Both histograms are unit tests.
