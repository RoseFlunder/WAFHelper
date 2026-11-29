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
