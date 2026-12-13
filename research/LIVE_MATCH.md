# Live-Match-Vorschläge (Halbzeit & 70. Minute) – Plan

Stand: 27.11.2026 · Wunsch: Während eines Spiels in der Halbzeit und um die 70. Minute Vorschläge bekommen –
Spieler schonen, jungen oder unzufriedenen Spielern Einsatzzeit geben, Ausrichtung / Einsatz / Taktik nach
Spielstand anpassen.

## 1. Ziel

Ein Tab **„Spiel“** in der App, der während eines Spiels (Live-Modus) automatisch erkennt:

- **Spielminute** und **Spielstand**,
- wer auf dem Platz steht und wer auf der Bank sitzt,
- die **aktuelle Fitness** der Spieler im Spiel,

und daraus zu zwei Zeitpunkten Vorschläge macht:

| Zeitpunkt | Wofür |
|---|---|
| **Halbzeit** | Ausrichtung/Einsatz nach Spielstand, nur klar platte Spieler wechseln (Fitness ≤ 60), Ansprache |
| **≈ 70. Minute** | Wechsel (bis 3 auf einmal), Ergebnis sichern oder Risiko erhöhen, Einsatzzeit für Spieler, die sie brauchen |

Bis Minute und Spielstand live gelesen werden, kann man sie **von Hand eingeben** (Zwei Zahlenfelder + Umschalter
Halbzeit / 70. Minute) – die Vorschläge funktionieren dann schon.

## 2. Regeln (Entwurf, `src/WafHelper.Core/Coach/MatchAdvisor.cs`)

### Ausrichtung nach Spielstand

Ausgangspunkt ist die vor dem Spiel gewählte Ausrichtung; immer **innerhalb des Bereichs der Spielphilosophie**
(`GuideData.OrientationRange`, im Spiel abgelesen am 27.11.2026).

| Spielstand | Halbzeit | 70. Minute |
|---|---|---|
| Führung ≥ 2 | 2 Stufen defensiver (verwalten) | 2 Stufen defensiver |
| Führung 1 | unverändert | 1 Stufe defensiver, auf Konter lauern |
| Unentschieden, wir stärker (Kräftevergleich > +0,3) | +1 | +2 |
| Unentschieden sonst | unverändert | +1 |
| Rückstand 1 | +1 | +2 |
| Rückstand ≥ 2 | +2 | ganz nach vorne (Maximum der Philosophie) |

Reicht der Bereich der Philosophie nicht, nennt die App eine **offensivere, ausreichend einstudierte Philosophie**
(≥ 70 % Trainingsstand) oder sagt, dass mehr nicht geht.

### Einsatz

- Führung ≥ 2, oder Führung ab der 70. Minute → **reduzieren** (Kräfte für die nächsten Spiele).
- Ø Frische der Feldspieler < 65 → **reduzieren**.
- Rückstand und noch frisch genug → **erhöhen**.
- sonst beibehalten.

### Wechsel (höchstens 2 zur Halbzeit, 3 um die 70.; insgesamt 5)

Einwechselspieler brauchen Fitness ≥ 75 und dürfen nicht verletzt sein; Torhüter nur für Torhüter.

1. **Platte Spieler** zuerst raus (Halbzeit ≤ 60, 70. Minute ≤ 70 Fitness) – Ersatz mit dem besten Spieltagswert
   auf genau dieser Position.
2. **Rückstand** (ab der 70. oder bei 2+ Toren Rückstand): schwächster Verteidiger/DM raus, bester Angreifer
   von der Bank rein.
3. **Knappe Führung ab der 70.**: ein **Bollwerk** / **Super-Bollwerk** (Guide: Einwechselbonus) für einen müden
   Angreifer oder Mittelfeldspieler. Bollwerk-Punkte = Summe der positiven Werte von Zweikampf, Kopfball,
   Robustheit, Ballgewinne, Manndeckung, Antritt; nötig 4 / 6, weniger bei schwächeren Spielern
   (Stärke < 4: 1 / 2, < 7: 2 / 3, < 10: 3 / 4).
4. **Spiel entschieden** (2+ Tore Führung ab der 70.; ein Rückstand gilt nie als entschieden – dann zählen Tore): Einsatzminuten für **unzufriedene** (Guide: schon ein kurzer
   Einsatz hilft), **junge** (≤ 21) und Spieler im **Formtief** (Form ≤ 6; Guide: Kurzauftritte helfen aus der
   Krise) – möglichst auf einer Position, die sie spielen können.

### Halbzeitansprache (noch offen)

Guide: „Du spielst super!“ wirkt bei Note ≤ 1,5 und Spieler unter den Top 10 des Kaders, sonst ab Note 2,5. Dafür
brauchen wir die **Spielnoten** live – siehe Abschnitt 3.

### Weitere Ideen

- **Biss** („Gierig“ … „Satt“, im Motivationsbildschirm) wirkt laut Guide unter Druck (Rückstand) – Spieler mit
  hohem Biss bevorzugt einwechseln, sobald Biss dekodiert ist.
- **Gelbe Karten**: vorbelastete Spieler bei Führung früher runter (noch nicht dekodiert).
- Nächstes Spiel in ≤ 3 Tagen → Schonung höher gewichten (Spielplan ist bekannt).

## 3. Daten aus dem laufenden Spiel finden (Live-Speicher)

Vorgehen wie beim Spieldatum, der Stärketabelle und den Trainingszielen: **Schnappschuss → im Spiel etwas ändern →
vergleichen** (`tests/WafHelper.Core.Tests/StrengthCacheProbe.cs`, Modi `vsnap` / `vchg` / `gsnap` / `gcmp`).

| Was | Wie finden | Wer muss was tun |
|---|---|---|
| **Spielminute** | Schnappschuss aller u32/u8 = Minute in der Halbzeit (45), dann ein paar Minuten weiterspielen und Stellen suchen, die genau mitgezählt haben | Spiel in der Halbzeit anhalten, Bescheid geben; nach ein paar Minuten wieder anhalten |
| **Spielstand** | Schnappschuss Tore eigenes Team / Gegner (z. B. 1 und 0), nach dem nächsten Tor vergleichen; Tore liegen vermutlich neben der Minute | Spielstand durchsagen, nach einem Tor erneut |
| **Fitness im Spiel** | prüfen, ob Kondition/Frische im Spielerdatensatz (Bytes 41/50) während des Spiels sinken – `LiveGameReaderTests` in der Halbzeit laufen lassen und mit vor dem Spiel vergleichen | Halbzeit: Fitness von 2–3 Spielern aus der Spielansicht nennen |
| **Auf dem Platz / Bank / Wechsel** | die Live-Aufstellung (`LiveGameReader`) ändert sich bei Wechseln vermutlich mit – nach einem Wechsel prüfen | einen Wechsel machen |
| **Spielnoten** | Note eines Spielers (z. B. 2,5) als float/double/u8 ×10 suchen, nach der nächsten Aktualisierung vergleichen | Noten von 2–3 Spielern nennen |
| **Gelbe Karten** | Spieler mit Gelb im Spiel: Bit/Byte im Datensatz oder in einer Spielliste | sobald es eine Gelbe gibt |

Wichtig: Das Spiel nur **anhalten**, nicht beenden – der Speicher darf sich zwischen Schnappschuss und Vergleich
nur durch die eine Änderung verändern.

### Gefunden am 29.11.2026 (Oldenburg – Mainz 2, Spiel angehalten bei 0:0 / 19. / 1:0 in der 22.)

Spieldatensatz im Heap, Bezugspunkt **A** = zwei float32 Teamstärken (Heim, Gast; im Spiel „Teamstärke“ 108,84 / 71,79).
Ab A+0x168 folgen die Startelf-IDs (Heim), dann Positionswerte, ab A+0x2B8 die Gast-IDs; Zuschauer (u32) bei A+0xA0.

Je Mannschaft ein Statistikblock, **Gast = Heim + 0x960**:

| Was | Heim | Gast | geprüft |
|---|---|---|---|
| ~~Tore~~ Schüsse aufs Tor? (u8) | A−0x9EC | A−0x8C | 0 / 0 / 1 / **2** zur Halbzeit bei 1:0 – also nicht die Tore |
| **xG** (float32) | A−0xA04 | A−0xA4 | 0,24 / 0,80 / 1,30 / 1,83 / 2,86 : **0,27** am Ende = Anzeige (Gast-Spiegel bestätigt) |
| **Chancen** (u8) | A−0x9ED | A−0x8D | 1 / 2 / 3 / 4 / **7 : 1** am Ende = Anzeige (bestätigt) |
| Minute (u8, „zuletzt aktualisiert“) | A−0x9AB, A−0x99C | A−0x3C | 1 / 19 / 22 |

Tore: Kandidaten mit 0 / 0 / 1 / 1 (Minute 1 / 19 / 22 / Halbzeit) sind u32 **A−0x960** (nach „11“ Spielern) und
u32 **A+0x8C8** (davor eine 0 – evtl. Gast). Endstand 1:0 – beide blieben 1, unentschieden. Beim nächsten Spiel mit
einem Gegentor oder einem 2. eigenen Tor entscheiden.

Die Startelf-IDs bei A+0x168 (Heim) und A+0x2B8 (Gast) bleiben nach Wechseln unverändert (4 Wechsel 71./88.,
Liste gleich) – gut als Signatur, aber wer gerade auf dem Platz steht, steht woanders.

Wichtig für das Finden von A: die **Teamstärken ändern sich im Spiel** (108,84 / 71,79 → Halbzeit 106,52 / 70,14 →
Ende 96,12 / 68,04). Suche daher über die Startelf-IDs bei A+0x168, nicht über die Stärkewerte. Minute (u8 A−0x9AB)
zum Schluss 91; xG am Ende 2,86.

Fitness/Noten im Spiel: stehen **nicht** in den Spielerdatensätzen (die bleiben während des Spiels auf dem Stand vor
dem Spiel) und auch nicht als u8/float in Aufstellungsreihenfolge innerhalb ±32 KB um A; auch nicht neben den
Spieler-IDs im Heap (Fitness als u8 + Note ×10 als u8). Mannschaftswerte zur Halbzeit: Kondition 88 / Frische 80,
Gegner 80 / 69.

Noch offen: Fitness im Spiel (Byte-Felder um A−0x840 sinken mit), Spielnoten,
Wechsel, und eine stabile Signatur zum Finden von A (Kandidat: Startelf-ID-Folge bei A+0x168).

### Umsetzung (`src/WafHelper.Core/Live/LiveMatch.cs`)

- `LiveMatchReader` sucht A über die eigene Startelf (≥ 9 eigene IDs, danach u32 500) bei A+0x168 (Heimspiel) oder
  A+0x228 (Auswärtsspiel; im Log vom 29.11.2026 bestätigt: zwei Auswärtsspiele erkannt, unsere xG/Chancen im zweiten
  Statistikblock passen zu unseren Toren).
- `LiveMatchLayout.Decode` prüft Teamstärken (1…1000), beide Marker und die Minute (1…130); `LiveMatchTests` prüft es an
  den fünf Speicherauszügen dieses Spiels (per `WAF_MATCH_SNAPS`, nicht im Repo).
- Nach dem Spiel nutzt das Spiel denselben Datensatz für andere Partien weiter (andere IDs) – er wird dann abgelehnt.
- 2. Spiel (Oldenburg – R. Essen, 5.2.2028, Heimspiel, gleiche Adresse A wiederverwendet): live gefunden ab Minute 23;
  beim 1:0 in der 55. gingen **A+0x8C8 und A−0x960 wieder gemeinsam** 0 → 1, A+0x8C4 blieb 0. Beim **2:0 in der 68.**
  ging A+0x8C8 auf 2, A−0x960 blieb 1 → **Heimtore = u32 A+0x8C8 (bestätigt)**; A−0x960 ist etwas anderes.
  Beim **2:1 (Gegentor 75.)** blieb A+0x8C4 bei 0 (falsche Vermutung); 0 → 1 gingen **A+0x8D4** und A+0x8DC.
  Die Felder bilden je Team drei u32 (Tore, ?, ?) ab A+0x8C8 (Heim) bzw. **A+0x8D4 (Gast)**; A+0x8DC (drittes Gastfeld)
  war beim Mainz-Spiel 0 und das Heim-Gegenstück A+0x8D0 dort 1 – also kein Torzähler. Gasttore = A+0x8D4, A+0x8DC
  wird bis zum nächsten Gegentor mitgeloggt.
- Tore aus A+0x8C8 (Heim) / A+0x8D4 (Gast). Jede Änderung der Kandidaten landet in
  `%APPDATA%\WafHelper\match-log.csv`; ein Gegentor oder ein 2:0 klärt, welche Stelle stimmt.
- **Geklärt am 13.12.2026 mit dem Log von fünf Spielen (29.11.2026, zwei davon auswärts): Gasttore = u32 A+0x8DC.**
  A+0x8DC steigt mit jedem Tor der Gastmannschaft, jeweils zusammen mit deren xG/Chancen – im Heimspiel 18:26 in der
  54. und 89. (Gegner-xG 0,58 → 0,76 → 1,26), auswärts mit unseren Toren in der 25., 29. und 93.
  A+0x8D4 ist etwas anderes: auswärts blieb es immer 0, im Heimspiel 18:26 stieg es in der 51. ohne Gegnerchance,
  beim 3:0 (18:42) sprang es nach dem Abpfiff von 0 auf 2. Bisher zeigte die App daher Gegentore, die es nicht gab,
  und auswärts nie eigene Tore. Mainz 1:0 und Essen 2:1 passen zu A+0x8DC. A+0x8C8 (Heimtore) stimmt in allen fünf
  Spielen; ein Heimtor ohne neue Chance (82., 3:0) war vermutlich ein Elfmeter.
- **Live bestätigt am 13.12.2026** mit sechs Spielen (drei auswärts), Endstände vom Spieler abgeglichen: 0:1 (A),
  0:2 (H), 5:1 (H), 1:2 (A), 2:0 (A), 2:2 (H). A+0x8DC stieg jedes Mal genau mit dem Tor der Gastmannschaft, auch
  mit den eigenen Auswärtstoren. A+0x8D4 stieg dagegen ohne Gegnerchance (5:1: auf 2 in der 35., der Gegner hatte
  noch keine) und meist bei Chancen ohne Tor – vermutlich Paraden, nicht weiter verfolgt.

## 4. Umsetzung in der App

1. **Tab „Spiel“**: Spielstand (Wir / Gegner), Zeitpunkt (Halbzeit / 70. Minute), Vorschlagsliste
   (Taktik · Einsatz · Wechsel mit „X ↔ Y (Position)“ und Begründung). Eingaben von Hand, bis Abschnitt 3 erledigt ist.
2. Danach **automatisch**: Minute und Spielstand live; der Tab springt in der Halbzeit und ab Minute 65 nach vorne
   (oder ein Hinweis in der Statuszeile).
3. Grundlage ist die **Aufstellung im Spiel** (`InGameLineup`, Live-Modus) inkl. Bank; ohne Live-Modus die Empfehlung.
4. Philosophie / geplante Ausrichtung: aus dem eigenen Mannschaftsdatensatz (aktive Philosophie, Byte +330) bzw. dem
   Taktikvorschlag der App.

## 5. Tests

- Regeltests mit dem Fixture: Führung ≥ 2 → defensiver und Einsatzminuten für Unzufriedene/Junge; knappe Führung →
  Bollwerk; Rückstand → offensiver Wechsel; Ausrichtung immer im Bereich der Philosophie; nie mehr als 3 Wechsel auf
  einmal; Torhüter nur für Torhüter.
- Live-Test (Kategorie `Live`) für Minute/Spielstand, sobald gefunden.

## 6. Stand des Codes

- `MatchAdvisor` (Core) mit Texten DE/EN in `tools/gen_resx.py` (`Match_*`, `Ui_Match*`); die vorgeschlagene
  Ausrichtung steht zusätzlich als Zahl in `MatchAdvice.Orientation`.
- **Tab „Spiel“** (rechte Spalte der Spieltag-Seite, `MainViewModel.Match.cs`): Zeitpunkt Halbzeit / 70. Minute,
  Spielstand von Hand, Ausrichtung vor dem Spiel (vorbelegt mit dem App-Vorschlag für die aktive Philosophie aus dem
  eigenen Mannschaftsdatensatz, Byte +330). Grundlage ist die Aufstellung im Spiel (Live-Modus), sonst die Empfehlung;
  Kräftevergleich aus der Gegneranalyse. Fitness ist noch der Stand vor dem Spiel.
- **37 Regeltests** (`MatchAdvisorTests.Rules.cs`) mit selbst gebauten Kadern: Ausrichtung je Spielstand und immer im
  Bereich der Philosophie, Alternative Philosophie nur wenn einstudiert, Einsatz nach Spielstand/Frische, platte
  Spieler raus (Halbzeit ≤ 60, 70. ≤ 70), Torhüter nur für Torhüter, keine verletzten/müden Einwechsler, höchstens
  2 / 3 Wechsel, niemand doppelt, Angreifer bei Rückstand, Bollwerk bei knapper Führung, Einsatzzeit für
  Unzufriedene > Junge > Formtief, Bollwerk-Punkte laut Guide. Gegenprobe: zwei absichtlich eingebaute Regelfehler
  werden von 1 bzw. 3 Tests erkannt.
- Nächster Schritt: gemeinsam im laufenden Spiel Minute, Spielstand und Fitness suchen (Abschnitt 3).
