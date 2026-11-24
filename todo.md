# WAF Co-Trainer – nächste Meilensteine

Stand: 24.11.2026 · letzter Commit `e3ffc98` (Verletzungen + Spieldatum)

---

## M0 · Offene Prüfungen aus der letzten Session (kurz, zuerst)

- [ ] **Live-Update ohne Neustart prüfen**: im Spiel einen Starter tauschen → rechtes Feld „Aktuell im Spiel“ und Abgleich-Karte müssen sich innerhalb von ~3 s ändern.
- [ ] **Datumswechsel im Live-Modus prüfen**: einen Tag weiterspielen → Kopfzeile springt auf den nächsten Tag, Brunner ist danach wieder verfügbar (Haken automatisch gesetzt).
- [ ] Verhalten bei **Spielneustart / anderem Spielstand im Spiel** testen (Live-Verbindung baut sich neu auf, kein veralteter Kader).

## M1 · Verfügbarkeit vollständig machen

- [ ] **Sperren** (Rot/Gelb-Rot, Gelbsperre) finden – braucht einen gesperrten Spieler als Referenz.
- [ ] **Gelbe Karten** (Gefahr einer Sperre) als Hinweis anzeigen.
- [ ] **Verletzungsart** dekodieren (Byte 108 ≠ `ID_VERLETZUNG_n` – Zuordnung mit mehr Beispielen ermitteln) und **Status** unterscheiden: verletzt / Aufbautraining / Diagnose.
- [ ] Spieler im **Aufbautraining** ggf. als „eingeschränkt einsetzbar“ statt „nicht verfügbar“ behandeln (laut Guide prüfen).

## M2 · Stärke genauer berechnen

- [ ] **Zufriedenheit / Motivation** dekodieren (Profil „Motivation“: Bonus +0,1/+0,2, Malus −1/−2 bei Unzufriedenheit) und in die Bewertung einrechnen.
- [ ] Danach die **Stärke-Formel neu kalibrieren** (aktuell Ø-Fehler 0,06; Zufriedenheit steckt pauschal im Offset).
- [ ] **Spielertyp** direkt aus den Daten lesen statt schätzen (aktuell 16/19 Treffer) – oder Schätzung um Fähigkeiten erweitern.
- [ ] **Positionslernen** (Fortschritt auf neuer Position, z. B. „RAS, HS“ bei Schröter) berücksichtigen.

## M3 · Gegneranalyse

- [ ] **Nächsten Gegner** ermitteln (Spielplan aus Save/RAM).
- [ ] Gegnerkader dekodieren (Kader-Lokalisierung für beliebige Vereine verallgemeinern), Stärke je Mannschaftsteil vergleichen.
- [ ] Taktik-Empfehlung **gegnerabhängig** machen (z. B. Flügel des Gegners schwach → Angriffe darüber; stärkerer Gegner → kompakt/Konter).
- [ ] Ansicht „Gegenüberstellung“: eigene Elf vs. gegnerische Elf.

## M4 · Taktik & Training ausbauen

- [ ] Taktik-/Typen-Panel auch für die **aktuelle Aufstellung im Spiel** anzeigen (Umschalter oder zweite Spalte).
- [ ] **Aktuelle Trainingsziele** der Spieler aus dem Datensatz lesen und mit den Empfehlungen vergleichen.
- [ ] **Wochentrainingsplan** vorschlagen (Belastung vs. Frische/Kondition, Taktiktraining, Spieltag-Rhythmus).
- [ ] **Standards/Aufgaben** vorschlagen (Ecken, Freistöße, Elfmeter, Kapitän, Abwehrchef) aus den Fähigkeiten.
- [ ] Empfohlene Grundordnung an die **Positionszonen des Spiels** angleichen (Koordinaten wie im Spiel, z. B. 4-1-3-1-1).

## M5 · Kader & Nachwuchs

- [ ] **2. Mannschaft, U19, U17** anzeigen (z. B. Krasser, Klatt, Dehn) – Kandidaten für Hochziehen.
- [ ] Kaderanalyse: Positionen ohne Backup, Altersstruktur, Spieler mit Potenzial (Talent, höchster Karrierewert).
- [ ] **Vertragsende**, Rückennummer, Einsätze/Tore der Saison dekodieren.

## M6 · Komfort & Auslieferung

- [ ] Eigenes **App-Icon** statt Avalonia-Logo.
- [ ] **Release-Build als Single-File-EXE** (`dotnet publish`), kurze Installationsanleitung.
- [ ] **Einstellungsdialog**: Spielordner, Spielstandordner, Sprache, Aktualisierungsintervall.
- [ ] Ladezeit im Debug-Build (~7 s) prüfen; Release liegt bei ~1,4 s.
- [ ] Optional: Empfehlung als **`.lineup`-Datei** exportieren, die das Spiel laden kann (Format von `<Manager>.lineup` dekodieren). Achtung: Das wäre der erste Schreibzugriff in den Spielordner – vorher bewusst entscheiden.

## M7 · Qualität & Projekt

- [ ] Weitere **anonymisierte Fixtures** (anderer Verein / andere Saison) für robustere Tests.
- [ ] Tests für Kader-/Aufstellungserkennung mit neuen Spielern, die noch nicht im Spielstand sind.
- [ ] **Git-Remote** (z. B. GitHub, privat) einrichten und pushen; Git LFS für Fixtures ist bereits konfiguriert.
- [ ] README um Screenshots ergänzen.

---

### Bekannte Einschränkungen (Referenz)

- Spielertyp ist geschätzt (6 Charakterwerte, 16/19 korrekt).
- Spieler, die nach dem letzten Speichern verpflichtet wurden, haben im Live-Modus evtl. keinen Namen.
- Formationsname „Aktuell im Spiel“ wird aus Zonen gezählt (z. B. 4-1-3-1-1) und kann vom Namen im Spiel abweichen.
- Details zum Dateiformat: [research/SAVEFORMAT.md](research/SAVEFORMAT.md)
