# We Are Football savegame format (reverse-engineered)

Everything below was decoded from **We Are Football 2024** (save format version 316). Values that differ between
releases (process/folder names, the module offset of the game date, the club-name gaps of the start database) live
in `src/WafHelper.Core/Games/GameEdition.cs`; the data formats are shared. When a newer release (e.g. 2027)
changes a format, branch on `SaveGame.Edition` / `SaveGame.FormatVersion` in the affected reader.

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

* Bytes `0..339`: uncompressed header:
  * `0x00` u32 format version (316 in current 2024 saves, 305 in saves from April 2024), `0x04` u32 build (32141 / 30857),
  * `0x10` u32 **in-game date at save time** (Julian day; autosaves advance by exactly one week),
  * `0x14` manager name (UTF-8, zero padded), `0x54` club badge file, ...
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
| **Fatigue** | `50` u8 | **Frische = 100 − value**; byte 50 = **sum of bytes 42–48** (seven parts, see "Freshness recovery") ✅ |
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
(computed: level ± skills/position, + satisfaction bonus). In the save the field-player skill comes first in both pairs (unlike the editor enum): over all 84 861 players slots 14
and 19 are held only by field players, 15 and 20 only by goalkeepers (checked 27.11.2026; Bluhm's free-kick-wall node is 19).
Goalkeeper-only slots: 1, 2, 3, 12, 15, 16, 17, 20, 21, 27, 28 = the guide's 11 goalkeeper skills.

**Still unknown:** Biss (hunger), injury status/type, suspensions, the game's fair-pay value, following training goals (2–5), player type
(Anführer/Künstler/…, derived in-game from character + skills), shirt number.

### Enums (from `Editor.exe`)

Positions: 1 TW, 2 LAV, 3 RAV, 4 IV, 5 LI, 6 DM, 7 LM, 8 RM, 9 ZM, 10 OM, 11 LA, 12 RA, 13 HS, 14 ST.

Skills: 1 Abstöße, 2 Abwürfe, 3 Aktives Mitspielen, 4 Antritt, 5 Aufbauspiel, 6 Ausdauer, 7 Ballbehauptung,
8 Ballgewinne, 9 Dribbling, 10 Ecken, 11 Allein gegen Torwart, 12 Eins gegen eins (TW), 13 Einwürfe, **14 Elfmeter,
15 Elfmeter TW**, 16 Fangsicherheit, 17 Fausten, 18 Flanken, **19 Freistöße, 20 Freistöße TW**, 21 Herauslaufen, 22 Kopfball,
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

### Strength cache (per-player strength on every position)

Found 26.11.2026 by searching all doubles equal to the lineup-screen value and moving Božić from RAS (5.3) to ZM
(4.6). The game keeps a **688-byte structure per player** for both teams of the lineup screen (41 players seen:
Oldenburg and Preussen Dortmund 2), in arrays with stride 0x2B0. Offsets from the `u64` player ID:

| Offset | Content |
|---|---|
| +0 | u32 player ID, then a u32 that is usually 0 (390 for Fritsche) – not a u64 |
| +8 | first name (inline, NUL-terminated) |
| +248 | double: strength at the player's **current spot** (what the lineup screen shows, rounded) |
| +256 | double: strength on the main position |
| +384 | 14 doubles: strength at the **ideal spot** of TW LAV RAV IV LI DM LM RM ZM OM LA RA HS ST |

Used in live mode (`LiveGameReader` → `LiveSnapshot.StrengthTables` → `PlayerEvaluator.GameTables`): the full heap
scan recognises an entry by the u32 ID of any player in the save (8-byte aligned), the first letter of the
first name at +8 (ASCII only), all 14 values > 0.05 and +256 equal to the table value of the main position
(48 players = both squads, scan 2.8 s; Ayden had two identical copies). Reading the ID as u64 missed six of our
starters. **The game frees the cache when the lineup screen closes** (after switching screens 1 of 42 entries was
left), so the reader keeps the last table of each player as long as level, positions, foot and skills are
unchanged (`StrengthFingerprint`), and rescans every 60 s while fewer than 11 entries are live. Players without
an entry keep the model below.

Research tool: `tests/WafHelper.Core.Tests/StrengthCacheProbe.cs` (`WAF_PROBE=export` writes the tables as CSV;
the export of 26.11.2026 is the test fixture `tests/Fixtures/strength_tables_2026-11-26.csv`).

What the tables show (model in `PlayerEvaluator` / `PositionSteps`, mean error 0.036 over 574 values):
* **Table value = level + skill bonus (position weights) − steps × 0.1 × level.** Whole steps (LM↔LAV 1.5).
  Secondary position = 1 step; it does not make neighbouring positions cheaper.
* Steps by main → target, e.g. ST→HS 1, ST→OM/LA/RA 2, ST→ZM 3, ST→RM 4, ST→LM 5, ST→defence 6–7, IV→LA 8.
* **Foot** (record field 0–4: 0/1 left, 2 two-footed, 3/4 right; 3 and 4 behave alike): the weak side usually
  costs one more step; left-footed players mirror right-footed ones exactly (Kast LM ↔ Wiedenmann RM);
  two-footed players take the cheaper side. Goalkeepers in the field ≈ 0.25 (+0.1 × level on the strong side),
  field players in goal 0.15–0.27.
* Unexplained: Keitel and Janzen (IV, right-footed, like Tölle/Brunner/Steuer) need one step less on every wide
  position; Husmann one less on IV/DM/ST. No visible attribute (flexibility, experience, hardness, character) matches.
* **Exact spot:** the current-spot value is lower when a player stands away from the ideal spot of his zone
  (Keitel IV 7.00 → 6.65, Oseguera HS 6.68 → 6.33; Božić ST 6.7 centred, 6.0 further right). Live mode rates the
  in-game lineup at the current-spot value and notes players losing ≥ 0.1; the ideal coordinates themselves are unknown.
* No such table in `waf2024.exe` as data (searched byte/int/float/double matrices with a 1.0/100 diagonal).

## Training goals (training table)

Found 26.11.2026 by changing Božić's current goal in the running game from Kreativität (23) to Ausdauer (6) and
looking for the one byte near his ID that followed (`StrengthCacheProbe` modes `gsnap` / `gcmp`). The table holds
one **16-byte entry per player of the own club**, sorted by player ID (fixture ≈ raw offset 0x12AC_660D, not
4-byte aligned; in RAM 16-byte aligned):

| Offset | Content |
|---|---|
| +0 | u32 player ID |
| +4 | u32 Julian day (last training update, 05.09.2027 in the fixture) |
| +8 | u8 progress before the last update |
| +9 | u8 **progress % of the current goal** (what the profile shows; Ilić 15 / 16 → game 16 %) |
| +10 | u8 **current goal** (skill enum) |
| +11, +12 | u8 unknown (often equal, 0–99) |
| +13 | u8 skill – equals +10, but still showed the old goal right after a change (follows on the next update) |
| +14 | 0 |

Verified against the profiles of Božić (Kreativität 82 %), Ilić (Kurze Pässe 16 %), Sinn (Ausdauer 49 %) and Vukić
(Freistöße 90 %); all 24 squad players have an entry. **Changing the goal resets the progress to 0** (Božić 82 → 0).
The following goals 2–5 and the "Lernt Position" progress are not in it. Readers: `TrainingTable` (save: the 64 KB
window with the most squad entries; 37 ms in Release) and `LiveGameReader` (same rule over the RAM candidates;
stale copies with old dates exist).
## Suspensions (ban list)

Not in the player record (neither the 353 save bytes nor the 416 bytes in RAM): a separate list of 16-byte entries

    u32 player, u32 club, u8 games left, u8 ?(1..5), 00 00, u8 ?(0..7), 00, u8 0|1, u8 league?(e.g. 0x2B)

Found 27.11.2026 with Ilić (red card, banned for 2 games): `c2 99 00 00 | 16 00 00 00 | 02 01 00 00 02 00 00 2b` – new
in the save of 22.11.2027, absent on 16.11.2027; the same entry 4-byte aligned in the running game. The list holds all
clubs' bans (81 entries, games 0–2; entries with 0 games are kept). No count or fixed offset known, so `Suspensions`
finds the own squad's entries by shape: squad player ID + own club ID (u32 at +4, `OwnTeam & 0xFFFFFF`) + the layout
(bytes +10, +11, +13 = 0, +14 ≤ 1, +15 ≠ 0); packed in the save (any offset), word-aligned in RAM (found in the live full
scan, re-read every cycle; a full scan follows when an own match day has passed). **Open:** the other small fields
(card type? reason?), whether the count goes down per match played (check after Ilić's next match), cup vs. league bans,
yellow-card counts.

## Contracts

Found 26.11.2026 by looking for 30 June dates near the squad's player IDs (all 24 at the same distance). One record
per contract, not aligned, in one area ordered by contract number (fixture ≈ 0x0C24_2BFD…0x0C77_258D):

| Offset | Content |
|---|---|
| +0 | u32 player ID |
| +4 | u32 club ID (low 24 bits of a team reference; the record does not say first or second team) |
| +8 | u32 contract number (ascending) |
| +12 | u32 start (Julian day) |
| +16 | u32 end (Julian day, usually 30.06.) |
| +20 | double **Grundgehalt per year** ("p.J." on the contract screen; Vukić 105 000, Božić 170 000) |
| +28 | double Handgeld (signing fee; 0 for both, Tölle 200 000, Kast 180 000) |
| +36 | double Siegprämie (win bonus; Vukić 500, Božić 2 000) |
| +44 | double Einsatzprämie (appearance bonus; Vukić 650, Božić 1 200) |

Labelled from the contract screens of Vukić and Božić (26.11.2026). Not in the record: Marktwert (Vukić 420 000 €,
Božić 1.5 Mio €), release clause, extension options, "Vertragsauflösung Abstieg".

Players keep older contracts (other clubs); the newest by start date is the current one.
Only 30 current contracts name the own club (24 first team + 6 others, e.g. Krasser of the second team); the rest of the
second team and the youth have none with club 22 or the team references 0x01…04000016. The own second team's team record
(fixture 0x6DD7534) has a lineup with gaps and an empty squad list. Record byte 36 (12 players ≠ 0xFF, values 1–20) is not
the team either. → The second team / youth squads still need a reference list from the game. `ContractReader` reads the
own squad (14 ms) and, for the salary market, every contract of the league's first teams in ± 8 MB around them
(fixture 3. Liga: 526 current contracts). Salary by level (contracts of the last three years, level ≥ 4):
≈ 39 000 (L4), 58 000 (L5), 86 000 (L6), 128 000 (L7), 191 000 (L8) – × 1.49 per level; levels 2–4 are paid about
the same minimum (≈ 38 000). Age and talent hardly matter.

**The game's pay verdict** (motivation screen: "Ist unterbezahlt" −2 satisfaction, "Ist stark unterbezahlt" −4,
"Ist überbezahlt" / "stark überbezahlt" +1; not stored – computed). Recalibrated 27.11.2026 on 25 verdicts (13 on the
newest save, 12 on the fixture; inputs from the matching save, research tools `SalaryVerdictProbe`, `SalaryProbe`):
fair = e^2.185 × levelSalary^0.621 × marketValue^0.157 × e^(0.167 × years over 30), keepers e^(0.024 × years over 30);
levelSalary = 0.882 × the league's typical salary at level 6 × 1.41 per level, marketValue = the game's yearly value.
Fair = 91–109 %, strongly over above 148 %, strongly under below 68 %. Hits 22 of 25 – every player from 30 (Ochs under
twice, Lühr fair twice, Niebuhr, Schimmelpfennig fair, Gindl, Kersten, Vukić over, Janzen strongly under, Ewers under in
November); misses Bluhm and Weitzel ("fair", the level-only rule missed them too) and Ewers in September (fair then,
under in November with identical inputs except time – the game probably uses its current market value, which the save
does not hold). The level-only rule hit 16 of 25. League salaries confirm the age effect: older field players earn
more per level (level 5: median 42 000 € under 25, 74 000 € at 31–32, 85 000 € at 33–34), older keepers do not.
Contract demands when talks open (27.11.2026): Ewers 160 000 € (fair ≈ 89 500 €, Verhandlungen 1), Ochs 150 000 €
(≈ 79 500 €, 1), Lühr 160 000 € (≈ 97 100 €, 4) – not the market value (Lühr's is 110 000 €) but ≈ 1.65–1.9 × fair,
lower for a high (honest, modest) negotiation trait: demand ≈ fair × (1.90 − 0.063 × Verhandlungen), rounded to
10 000 € (`SalaryMarket.ExpectedDemand`, all three exact).
## Club roster (club and team of every player)

Found 27.11.2026 next to the own second team's players (`ClubRoster`). One table of **12-byte entries**, grouped by club
(fixture ≈ raw 0x0309_398C, 84 803 entries, 83 153 players, all 1 771 clubs):

| Offset | Content |
|---|---|
| +0 | u32 player ID; `0x7FFFFFFF` = free shirt number slot |
| +4 | u16 club ID |
| +6 | u8 **team**: 0 first team, 1 second team, **5 U19, 6 U17** (the editor DB numbers the youth teams 2 and 3) |
| +7 | u8 team the player came from (own U19 products in the first team keep 5: Pauli, Weitzel; Krasser, Hollerer 5 in the second team) |
| +8 | u8 9 (1 or 8 for 16 players), u8 shirt number (0 in the youth teams) |
| +10 | u16 0 |

Verified with the game: Oldenburg first team = the 24-man squad, second team 6 players (Silvestri, Yildirim, Freese,
Hollerer, Krasser, Nachbaur), U19 5 (Klatt, Buck, Eyüboğlu, Steinlechner, Bretschneider – the two born 2009 in their
last U19 year), U17 13. Players missing from the table (≈ 1 700) have no club; only those without a current contract
are free agents. Second-team players often have no contract record at all.

## Market value history

Found 27.11.2026 (`MarketValueTable`): **24-byte records** `+0 u32 ?, +4 u32 ?, +8 u32 player ID, +12 u32 year,
+16 double market value (€)`, about four years per player (fixture ≈ raw 0x102A_F043, 316 700 records, values for
84 679 players). Same values in RAM. The current year's value is **not** the live "Marktwert" column of the squad list
(27.11.2026: Tölle 1.3 Mio both, Brunner 700 000 both, Vukić 400 000 vs. 440 000, Sinn 950 000 vs. 1.5 Mio,
Kersten 32 000 vs. 19 000) – the game recomputes the live value (contract length, form, …) and keeps it only while the
squad screen is open (a double at +384 of a UI structure, gone after closing). The app shows it as "≈".

**Nationality** (byte 56) = the game's country ID `ID_LAND_n` (43 Deutschland, 139 Österreich, 162 Schweiz, 99 Kroatien;
same IDs as `locavaluescountry.countryname` in the editor DB; the save's country-name pool lacks Liberia = 106, so pool
index ≠ ID from there on).

**Languages** (found 27.11.2026 with the in-game profiles, "Sprachen"): bytes **100–104** = up to five languages the
player speaks fully (`ID_SPRACHEN_n`, 0 = empty), byte **105** = the language he is learning (0 = none), byte **106** =
its progress in % (stale when 105 = 0, e.g. Božić 83). Verified: Ilić and Božić 1, 13 (Deutsch, Bosn./Serb./Kroat.),
Schröter 1, 2, Brunner 1, Justus Schaefer 1, 2, 3, David Junge 1, 2 learning 6 (Dänisch) at 45 %, Ricardo Matthias 1, 2
learning 13 at 28 %. Found by searching the live memory around Junge's ID for 45; earlier bit-field searches missed it
because they assumed nationality-based languages. The country table `CountryLanguages` is only a fallback.
Game reasons for dissatisfaction: `ID_ZUFRIEDENHEIT_PUNKT_40` "Kaum Verständigung im Team möglich", `_41` "Wenige
Kollegen mit gleicher Sprache", `_42` "Spricht Landesprache nicht".

**Development matrix** ("Trainingsziel ändern", found 27.11.2026 with Bluhm's, Kast's and Fritsche's screens): bytes
**184–236** = 42 entries × 10 bits (42 = options of a Jahrhunderttalent), low 6 bits skill (record skill enum), high
4 bits state, 512 = empty. States: **2** learned (green), **3** learned second level ++ (own node, Fritsche: Zweikampf),
**6** choosable now (white, edge to a learned node), **7** second level choosable (Niebuhr: Ballgewinne +1 → +2),
**8** locked (faded; needs an adjacent strength, and a weakness on the edge blocks it – Fritsche's Manndeckung waits
for his Übersicht −2), **9** second level locked. Weaknesses are not nodes of their own: they can always be trained.
The graph's edges are not in the record (fixed geometry, nodes assigned per player) – the states already say what is
reachable. Every squad player's current goal is choosable or a weakness (test).

**Injury proneness** (`92+0:3`) uses the game's five levels `ID_VERLETZUNGSANFAELLIGKEIT_0…4` (Sehr gering … Stark
erhöht): Sinn 1 = "Recht gering" as in his profile. **Talent** `34+6:4` = `ID_TALENT_0…7` (0 none … 5 Jahrhunderttalent,
6/7 special status; distribution 63 909 / 14 589 / 4 413 / 1 523 / 355 / 72).

## Manager

Found 27.11.2026 (`ManagerRecord`): the manager is a person record like the staff (stride 344, fixture ≈ raw
0x3BB2BE4): `+0 u64 person ID` (0x78FFD; the same ID appears next to the club's records), `+8` 36-bit name block
(first-name index | last-name index << 18, as in the player records – a manager's own name is appended to the end of the
name pools, here first name 83376 and last name 50633), `+16 u8 nationality` (`ID_LAND_n`), `+22..26` up to five language IDs
(`ID_SPRACHEN_n`). Located by the manager name in the save header. Verified: Deutschland, Deutsch/Englisch/Französisch
as in the game's manager profile. The anonymised test fixture has another header name, so the record is not found there.

## Current game date

**Live (running game):** global u32 Julian day at **`waf2024.exe + 0x16FB124`** (`GameEdition.GameDateModuleOffset`) (module data, survives restarts
as long as the executable is unchanged). Found by recording all 589 locations holding 09.09.2027 and advancing two
days in-game: 129 moved by exactly +2, one of them in the module — the rest are heap copies. The app validates the
value (plausible date, ≤ 45 days from the heap estimate) and falls back to the estimate otherwise. To re-locate it
after a game update use `tests/WafHelper.Core.Tests/GameDateProbe.cs` (`WAF_PROBE=snapshot` / `compare`).

**Save game:** header u32 at `0x10` (see Container). Only if that is missing/implausible it is estimated
(`GameDateEstimator`, also used for the live fallback): count how often each Julian day occurs as a u32.

* Past days are dense: weekdays ≥ ~1 100 hits, matchdays 10 000–35 000 (matches, training, news, statistics).
* Today and the future are sparse: ~200–800 hits (fixtures, injury ends; future matchdays ~2 000).
* Today = the **last busy→quiet transition**: a day below 60 % of the weekday floor (25th percentile of the
  previous 28 days), preceded by a busy day and followed by a quiet week. Earlier quiet stretches (summer break)
  end in busy days again; single-day spikes (career start, contract ends on 30.06.) don't affect the percentile.
* Verified live on 06.09.2027 and — after simulating three days without a matchday — on 09.09.2027
  (injury days 6 / 27 / 1 exactly as in the game's injury list). Both histograms are unit tests.

## Clubs, teams and fixtures (M3, work in progress)

### Club IDs and team references
* Clubs have their own save IDs, **not** the editor DB IDs (`sampledatabase.sqlite` uses different numbers).
* A team reference is a u32: low 24 bits = club ID, high byte = team number (0 = first team, 1 = second team, …).
  Example: `0x00000016` = Oldenburg (club 22), `0x01000004` = Preussen Dortmund **2** (club 4, team 1).
* Club records: one record per club ID 1…1771, stride **11 781 bytes**, contiguous (fixture: club 23 header at
  0x5795883). Header pattern `[id][0][id][?][FFFFFFFF][stadium]…`; the record also holds the squad ID lists
  (that's what `SquadLocator` finds for the own club = record 22).

### Country and league of each team (`TeamDirectory`)
* Team records start `[u32 team ref][u32 0][u32 team ref][u8 country]` (+12 = `ID_LAND_n`; the next bytes vary, +16 is
  often but not always `FFFFFFFF`). Records have different lengths (22 → 23: 13 013 bytes, ≈ 11 800 on average), so
  they are found by scanning for the header around the own team's record (first and second teams lie in one area,
  fixture ≈ 0x5000000…0x7200000).
* **+368 u32 league key** = country << 24 | league number within the country (0 = top league); +372 holds the same key
  (next season?). Oldenburg 0x2B000002 = 3. Liga, Preussen Dortmund 2 the same. Matches the fixtures' competition for
  1 483 of 1 493 first teams; the country matches the editor database for 1 719 of 1 728 clubs.
* League numbers are not tiers: Germany 0 (Ø top-14 level 10.5), 1 (8.6), 2 (7.1), 3–7 (≈ 6.0, the five
  Regionalligen). `LeagueTable` derives tiers per country (a new tier when a league is > 0.4 weaker than the tier above).
* Match records (see Fixtures) hold the same key at **D+40** (0x2B000002 for the 3. Liga); D+56 is a larger
  competition group (249 = German league system, 121 teams).

### Scouting network (not found yet)
"Persönliches → Netzwerk" (27.11.2026): flags by level – large Deutschland, Frankreich; medium Dänemark, Österreich;
small Italien, Belgien, Marokko (game texts `ID_NETZWERKSTUFE_1…3_BENOETIGT`). Not found as a country-indexed array
(u8…f64, by ID or name-pool index, exact levels or "these seven on top") nor as (country, level) pairs. Next: diff two
saves around "Spielermarkt sondieren" for a new country.

### Club names
* Name pool at the very start of the raw data: `[u64 byte size = 0x12570][strings, NUL-terminated, 4-byte aligned]`.
  Sections: 0…1758 club names, 1759…1762 `ownteam1…4`, then country names, short names, 3-letter codes
  (from 2415), `DUM1…4`, then **second-team names from index 3359** (same order: `pool[3359 + k]` = `pool[k] + " 2"`).
* `pool index = club ID − 1 − gaps below ID`: 1 771 club records but only 1 763 named entries → **8 IDs have no
  name**: 375 (Belarus), 982 (Wales), 1057 + 1058 (Australia), 1137 (New Zealand), 1161 (Colombia),
  1169 (Venezuela), 1273 (Jamaica) — filler clubs in 8-team leagues whose name list is one or two short.
  Found by checking every league's names against the country of its opponents; within such a league the gap is
  assumed at the end (exact position only matters for that exotic league). Verified against the in-game
  schedules: 1. Liga, 2. Liga (München Giesing 148, Elversberg 579), 3. Liga, Regionalliga West (Ahlen 691,
  Bocholt 776, Hohkeppel 1766, T. Dortmund 1767) and Nord (Ottensen 699, Bremer TSG 1352). `ownteam1…4` = IDs 1768…1771.
* Implemented in `ClubDirectory` (gaps applied only if the pool has exactly 1 759 club names, i.e. the same database).
* The running game holds `[u32 date][u32 club ID][name]` rows (e.g. league table/schedule UI) → reliable
  ID→name pairs in live mode.

### Fixtures
* Match records, 60 bytes, in one block (fixture ≈ 0xCA5E000…0xCBA8000), sorted by date. Offsets relative to the
  date field `D`: `D+4` home team ref, `D+8` away team ref, `D+12` home team ref again, `D+16` stadium,
  `D+48` match number, `D+52` matchday (0-based). Implemented in `FixtureReader`. Played matches are removed.
* Verified against the in-game schedule (3. Liga 2027/28, matchday 5 on 18.09.2027): all 10 pairings, e.g.
  `(0x01000004, 22)` = Preussen Dortmund 2 – Oldenburg; Oldenburg's full schedule until 13.05.2028 decodes.

### Team records (lineup, squad, tactical profile)
* Every team (first and second teams) has a record starting with `[team ref][0][team ref][?][FFFFFFFF][stadium]`.
  First-team records are the 11 781-byte "club records" above; second teams live in a separate area
  (fixture ≈ 0x6D9xxxx). Offsets from the record start:

  | Offset | Content |
  |---|---|
  | +20 | stadium |
  | +28 | 11 starter IDs = the lineup the game shows for the next match ("Stamm11"), slot order |
  | +72 | 11 × (across, depth) u32, same coordinates as the live lineup (see `PitchZones`) |
  | +172 | bench IDs (up to 11, then 0) |
  | +330 | active philosophy (byte, 0–8 = `ID_SPIELPHILOSOPHIE_n`) |
  | +332 | 17 bytes: Konter, Pressing, Gegenpressing, flache Hereingaben, hohe Flanken, Freistöße, Ecken kurz, Ecken Strafraum, Ecken Rückraum, Distanzschüsse, Dribblings, Schwalben, Angriffe Mitte, Angriffe außen, Überzahl, Unterzahl, Abseitsfalle |
  | +349 | 9 bytes: training level of each philosophy |
  | +380 | squad IDs (until 0), followed by more lists of the same players |
* Verified against the in-game expected lineup and tactical profile of Preussen Dortmund 2 and the own
  training state (Pressing 52, Gegenpressing 98, Freistöße 68, Abseitsfalle 37 …). Implemented in `TeamSheet`.
* `PitchZones`: central players at depth ≥ 695 are HS (game shows depth 700 as HS, 691 still as OM – Ilić's
  current-spot value 4.73 is above his HS value 4.44, below his OM value 5.00).

### Freshness recovery (open, log running)
* Byte 50 (fatigue, Frische = 100 − value) is the **sum of bytes 42–48** in every save of the Oldenburg career
  (13 saves, 397 player rows, 13.12.2026; research tool `FreshnessProbe`, `WAF_PROBE=fresh`). Byte 49 next to them
  is 96 for first-team players and 64 for the second team in all of them.
* The seven parts look like loads of single days or matches, each fading on its own:
  - the weekly autosaves are all Mondays, two days after the Saturday match; only the players of that match carry a
    large part (about 10–18, Ilić once 37), some a second one;
  - a part of 2 for the whole squad, players who didn't play included, looks like a training day;
  - the Wednesday match of an English week (05.04.2028) has left nothing by the Monday after (10.04.) – a match's
    load is gone within about five days, so this is not a fixed seven-day window;
  - in the off-season (28.06.2027) the whole squad has the same small parts 8 / 0 / 2 / 4 / 2, the second-team
    player the same values one slot further – a ring buffer with a moving position, values halving per day?
* Consequence for training: if each load fades at its own rate, the regeneration group cannot make it vanish faster;
  it only adds less new load. Whether "Aktive Erholung" lowers existing parts is open.
* **Daily log:** the app's live mode appends every change of a squad player's fatigue parts, condition and form to
  `%APPDATA%\WafHelper\fitness-log.csv` (`FitnessLog`, one row per player and change, with game date, weekday,
  role XI/B/R and a match-day flag). Open questions it should answer: decay per day, which part a day or match
  writes into, and the effect of the regeneration group (intensity 1) and "Aktive Erholung". Note the training units
  of each day next to the log; the game does not store them readably.

* **Measured with the log (24.04.–26.05.2028, three replayed weeks, 13.12.2026):**
  - parts 42–45 are the training days in turn: a strain day writes about 9 / 12 / 14 (intensity 1 / 2 / 3; extra groups
    up to 20); what is left the next day: × 0.33 after a strain day, × 0.25 after a recovery day, × 0.11 after a day
    without strain (day before the match, free day), which adds nothing itself;
  - parts 46–47 are the last two matches: about 30 for 90 minutes, × 0.78 per day with or without training;
  - a recovery day takes about 12 off the match part at once (30 → 18, 21 → 9, 13 → 5), about 6 more later that day;
  - part 48 hardly moved in a month (9–12) – lasting fatigue;
  - byte 49 is the same for the whole squad on a day: the day type of the plan (224 strain day, 160 recovery,
    96 free / day before the match / match day, 32 on match days in one week);
  - six strain days in a row kept the eleven at 67–73 %, one free day brought them to 90 %.
  `FreshnessForecast` uses these numbers; back-tested on 44 Monday → Friday runs of starters with the actual daily
  loads: mean error 2.5 points, bias −0.6. The week plan now goes by the forecast for the match day.

### Training impression and satisfaction reasons (open)
* Game texts: training impression `ID_TRAININGSEINDRUCK_0…7` = hat nicht trainiert, miserabel, schwach, unauffällig,
  normal, gut, stark, top ("bezieht sich in der Regel auf die letzte Woche … bestimmt vor allem die Form derjenigen
  Spieler, die nicht zum Einsatz kamen"); separately a training grade (`ID_TRAININGSNOTE`, "T.-Note").
  The exe's player-list columns include `trainingprogress`, `trainingimpression`, `will`, `icon_satisfaction`.
* Satisfaction reasons `ID_ZUFRIEDENHEIT_PUNKT_n`: playing time (5 "hat nicht gespielt", 6 "kaum", 7 "zu wenige
  Minuten", 45 "ein bisschen zu wenig", 8 "ganze Saison nicht", 9 "zu viel Konkurrenz", 12 "ist Stammspieler"),
  11 "spielt auf falscher Position", 4 "zweite Mannschaft ist inakzeptabel", pay, success, language, …
* Player record candidates (only filled for the own club's players, ~0 elsewhere): bytes 280–285 small signed values
  (−4…+8, trends?), bytes 286–304 a history of 19 values 0…11 (weekly/daily ratings?), byte 308 small counter.
  Not yet matched. A 3-bit field that is 0 for injured players does not exist.
* Reference values (save 24.11.2026 = running game 26.11.2026, records byte-identical):
  Bluhm (43104) training impression **3 "Unauffällig"**, Biss ~75 %, Härte "Fair geht vor", flexibility
  "Will keine Experimente" / "Findet sich schnell zurecht"; Sinn (43168) **6 "Stark"**, Biss 100 %,
  injury proneness "Recht gering". No field in the 353-byte record (nor in the 63 extra bytes the game keeps in RAM)
  has 3/6 for these two and stays within 0–7 for the whole squad (only false hits: injury date, name indices,
  height) → the impression is most likely kept outside the player record (training data of the club) or derived.
* Squad-list columns (shirt number, appearances, goals, assists, Ø grade, contract end, market value) are **not**
  in the player record either (brute force over all bit fields for the 24 squad players, see the in-game list of
  26.11.2026). Around 0x11C5_0000–0x11CA_0000 (fixture) are per-match event logs with player IDs (marker
  `4B A0 4D 00`), a possible source for appearances/goals.

### Game rules used by the coach (from the tactics screen, 26.11.2026)
* Philosophy skill stars = sum of the philosophy's skill values (−2…+2) over the starting eleven / 4 (0–5 stars);
  skill lists per philosophy from the tactics-screen icons (`GuideData.PhilosophySkills`), effort per philosophy.
* Lane numbers ("Flügelspiel"): own vs. opponent strength on position (lineup screen, no form/fitness) per lane,
  opponent mirrored. Oldenburg vs. Preussen Dortmund 2: +0.2 −0.4 −1.6 +0.1 +0.9 (our model: same ranking).
* Strength on position: see "Strength cache" below (steps × 10 % of the level, plus the exact spot on the pitch).
* Option labels: `ID_AUSRICHTUNG_0…10`, `ID_PRESSING_STATUS_TEXT_0…10`, `ID_FOULS_TAKTIK_0…7`, `ID_SEITENWECHSEL`.
