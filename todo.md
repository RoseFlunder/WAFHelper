# WAF Co-Trainer – nächste Meilensteine

Stand: 27.11.2026

Starten: `dotnet run --project src/WafHelper.App -c Release`

---

## ✅ Erledigt seit dem letzten Stand

- Verletzungen aus den Spielerdaten („verletzt bis“), Kader hakt Verletzte automatisch ab – geprüft gegen die Verletztenliste im Spiel (06.09. und 09.09.2027).
- Datumswechsel geprüft: nach 3 simulierten Tagen sind Brunner und Eyüboğlu wieder verfügbar, Krasser/Klatt/Dehn mit 6/27/1 Tagen wie im Spiel.
- **Spieldatum direkt gelesen** (`waf2024.exe + 0x16FB124`), Schätzung nur noch als Rückfall („≈“). *(noch committen)*
- **Kaderplaner** (Tab „Kaderplaner“, `SquadPlanner`): Kadertiefe je Position in der empfohlenen Grundordnung (kein Backup / Schwachstelle / Vertrag läuft aus), eigener Nachwuchs (2. Mannschaft, U19 mit „letztem U19-Jahr“, auffällige U17), Scouting-Vorschläge im Rahmen von Transferbudget und Max.-Gehalt (Wechselbereitschaft, Ablöse/ablösefrei, Gehaltswunsch, Marktwert ≈, Spielertyp-Lücken, Charakter- und Verletzungshinweise, Potenzial), Vertragsempfehlungen (verlängern / kurz verlängern / auslaufen lassen / Transferliste). Neue Daten: **Vereins- und Mannschaftszugehörigkeit aller Spieler** (`ClubRoster`), **Marktwert-Jahreswerte** (`MarketValueTable`), **Verträge aller Vereine**, **Verletzungsanfälligkeit**. Geprüft gegen 2. Mannschaft (6) und U19 (5, davon 2 im letzten Jahr).

- **Match-Engine ausgewertet** ([research/MATCH_ENGINE.md](research/MATCH_ENGINE.md)): Szenenbibliothek `scenedata.bin` (1 815 Angriffsszenen) mit Fähigkeitsprüfungen je Beteiligtem. Duelle im `MatchupAdvisor` jetzt nach den Prüfungen der Engine (Verteidiger: Manndeckung, Kopfball, Zweikampf, Schnelligkeit, Stellungsspiel gegen Abschluss: Schnelligkeit, Übersicht, Kopfball, Allein gegen TW, Schuss); Trainingsziele und Mannschaftsfokus halb Stärke-Gewicht (Guide), halb Engine-Prüfungen (`EngineData`). Fähigkeiten der gespielten Spielphilosophie bekommen einen kleinen Bonus (+0,15, nur wenn auf der Position nützlich).

## ▶ Als Nächstes (Empfehlung)

1. **Live-Spiel-Vorschläge** (M4b) – Plan in research/LIVE_MATCH.md; Tests + Tab „Spiel“ mit Handeingabe, dann Minute/Spielstand im Speicher suchen.
2. **Kaderplaner im Spiel prüfen** (M5) – Vorschläge scouten, Wechselbereitschaft/Ablöse und Potenzial-Schätzung abgleichen.
2. **Idealpunkte je Position** bestimmen (Koordinaten) für „wohin ziehen“-Hinweise.
3. **Nachfolgende Trainingsziele (2–5)** finden (wie Ziel 1: Ziel im Spiel ändern, Speicher vergleichen).
4. **Gelbe Karten** (M1) und prüfen, ob Ilićs Sperre nach dem nächsten Spiel auf 1 zählt.

---

## M0 · Offene Prüfungen (kurz)

- [x] ~~Live-Update ohne Neustart~~ – bestätigt (25.11.2026): Wechsel in der Startelf erscheint nach kurzer Verzögerung in der App.
- [x] ~~Datumswechsel im Live-Modus~~ – geprüft (siehe oben); Anzeige in der laufenden App beim nächsten Spieltag einmal mit ansehen.
- [x] ~~Spielneustart / anderer Spielstand im Spiel~~ – bestätigt (25.11.2026): Spiel beenden zeigt „Spiel läuft nicht“, nach Neustart und Laden verbindet sich die App neu, Aufstellungswechsel erscheinen wieder, Datum exakt.

## M1 · Verfügbarkeit vollständig machen

- [x] ~~**Sperren** finden~~ – eigene Sperrliste (16-Byte-Einträge Spieler, Verein, Spiele …), Referenz Ilić (Rot, 2 Spiele, 27.11.2026); im Spielstand und live. Kader hakt Gesperrte automatisch ab („gesperrt · 2 Sp.“), keine Einwechselvorschläge. Offen: zählt die Sperre pro Spiel herunter (nach Ilićs nächstem Spiel prüfen)? Pokal- vs. Ligasperre, Bedeutung der übrigen Felder.
- [ ] **Gelbe Karten** (Gefahr einer Sperre) als Hinweis anzeigen.
- [ ] **Verletzungsart** dekodieren (Byte 108 ≠ `ID_VERLETZUNG_n` – Zuordnung mit mehr Beispielen ermitteln) und **Status** unterscheiden: verletzt / Aufbautraining / Diagnose.
- [ ] Spieler im **Aufbautraining** ggf. als „eingeschränkt einsetzbar“ statt „nicht verfügbar“ behandeln (laut Guide prüfen).

## M2 · Stärke genauer berechnen

- [x] ~~Zufriedenheit dekodieren und einrechnen~~ – Byte 256 (Stufe 0–4 + Feinwert), geprüft an 7 Spielern; +0,2/+0,1/0/−1/−2 fließt in den Spieltagswert, Smiley-Spalte „Zuf.“ im Kader, Hinweis bei unzufriedenen Startern.
- [x] ~~Stärke-Formel neu kalibriert~~ – 25 Spieler (inkl. 2. Mannschaft): `0,93 × Stufe + 0,07 + 0,134 × Fähigkeiten`, Ø-Fehler 0,03 (vorher 0,08).
- [x] ~~Einsatzzeit für unzufriedene Spieler~~ – freie Bankplätze werten Unzufriedenheit nicht als Abzug, sondern als Bedarf an Einsatzzeit (Torhüter ausgenommen); Hinweise „einwechseln“ bzw. „nicht im Spieltagskader“. Startelf bleibt nach Spieltagswert (dort kostet Unzufriedenheit echte Stärke).
- [ ] **Trainingseindruck** dekodieren (Skala 0–7 aus den Spieltexten bekannt; Referenzen: Bluhm „Unauffällig“, Sinn „Stark“; liegt nicht im Spielerdatensatz – vermutlich in den Trainingsdaten des Vereins, siehe SAVEFORMAT.md) und bei knappen Entscheidungen berücksichtigen; optional Regel „Versprechen Mannschaft: nach Trainingsleistung aufstellen“ (Guide: gleich starker Spieler darf 1 Formpunkt schwächer sein, je Stärkepunkt 2 Formpunkte mehr) als Einstellung.
- [ ] **Zufriedenheitsgründe** dekodieren (Spieltexte `ID_ZUFRIEDENHEIT_PUNKT_n`: Einsatzzeit in 5 Stufen, falsche Position, Stammspieler …) – dann gezielt die Spieler mit „hat kaum gespielt“ einwechseln.
- [ ] **Biss** (Gierig … Satt) dekodieren – wirkt laut Guide nur unter Druck (Rückstand); als Hinweis/Joker-Kriterium nutzen.
- [ ] **Spielertyp** direkt aus den Daten lesen statt schätzen (aktuell 16/19 Treffer) – oder Schätzung um Fähigkeiten erweitern.
- [ ] **Positionslernen** (Fortschritt auf neuer Position, z. B. „RAS, HS“ bei Schröter) berücksichtigen.

## M3 · Gegneranalyse

- [x] ~~Spielplan im Spielstand gefunden~~ – 60-Byte-Spieldatensätze (Datum, Heim, Gast, Stadion, Spieltag); Teamreferenz = Vereins-ID + Mannschaftsnummer im obersten Byte. Geprüft am 5. Spieltag 3. Liga (18.09.2027: Preussen Dortmund 2 – Oldenburg).
- [x] ~~Vereinsnamen zuordnen~~ – Namensliste im Spielstand; 8 Vereins-IDs ohne Namen (Füllvereine in 8er-Ligen: Belarus, Wales, Australien ×2, Neuseeland, Kolumbien, Venezuela, Jamaika). Geprüft mit den Spielplänen von 1./2./3. Liga und Regionalliga West/Nord.
- [x] ~~Nächsten Gegner anzeigen~~ – Kopfzeile: „⚽ Sa, 18.09. · Preussen Dortmund 2 (A) · 5. Spieltag · in 12 Tagen“, Tooltip mit den nächsten 6 Spielen.
- [x] ~~Gegnerkader dekodieren~~ – Mannschaftsdatensatz: erwartete Aufstellung (wie im Spiel), Bank, Kader, taktisches Profil (Philosophie + 17 Werte). Geprüft an Preussen Dortmund 2 und am eigenen Trainingszustand.
- [x] ~~Ansicht „Gegner“~~ – Tab mit erwarteter Elf (Klick → Spielerprofil), Kräftevergleich (Angriff : Abwehr, Mittelfeld, Abwehr : Angriff, Torwart), Hinweisen und taktischem Profil.
- [x] ~~Taktik-Empfehlung gegnerabhängig~~ – Spielphilosophie aus Kräftevergleich, nur einstudierte Philosophien (≥ 70 %), kein kurzes Aufbauspiel gegen starkes Pressing; Pressing/Gegenpressing nach eigenem Trainingsstand; Angriffsseite gegen die schwächste Stelle der gegnerischen Abwehr; Block „Gegen den nächsten Gegner“ im Taktik-Tab.
- [x] ~~Spielphilosophien mit Spielnamen und passenden Fähigkeiten~~ – Tab „Taktik“ listet alle 9 Philosophien (Passung der Startelf + Trainingsstand); Fähigkeiten fließen in die Empfehlung ein.
- [x] ~~Zuordnung Philosophie ↔ Fähigkeiten wie im Spiel~~ – Fähigkeiten aus den Icons des Taktikbildschirms, Sterne = Summe der Fähigkeitswerte der Startelf / 4 (alle 9 Philosophien geprüft), Aufwand je Philosophie; Trainingsstände der Philosophien bestätigt.
- [x] ~~Einstellungen des Taktikbildschirms~~ – Ausrichtung (0–10), Pressing/Gegenpressing-Häufigkeit (0–10, nach Trainingsstand und Frische), Flanken flach↔hoch, Ecken kurz/Rückraum, Konter, Distanzschüsse, Abseitsfalle, Dribblings, Schwalben, Fouls (0–7), Flügelspiel (5 Bereiche, Reihenfolge wie im Spiel), regelmäßige Seitenwechsel.
- [x] ~~Stärke auf Position kalibriert~~ – Aufstellungsbildschirm beider Teams (22 Spieler, Ø-Fehler 0,07): Nebenposition −0,7, fremde Position −1,6.
- [x] ~~Positionsstrafe nach Entfernung~~ – Stärketabelle des Spiels im Speicher gefunden (je Spieler 14 Positionswerte, beide Teams): je „Schritt“ von der Hauptposition −10 % der Stufe, Nebenposition = 1 Schritt, schwacher Fuß meist +1 Schritt (Linksfüßer gespiegelt, Beidfüßer günstigere Seite). Modell `PositionSteps`, Ø-Fehler 0,036 über 574 Werte (vorher pauschal −0,7/−1,6, Fehler bis 0,65). Ayden/Oseguera/Keitel waren keine Modellfehler: sie standen nicht auf dem Idealpunkt ihrer Position.
- [x] ~~**Stärketabelle live lesen**~~ – im Live-Modus kommen die Positionswerte eigener Spieler und des nächsten Gegners direkt aus dem Spiel (42 Spieler, Vollscan 2,6 s), Form/Fitness/Zufriedenheit wie bisher obendrauf; ohne Tabelle (Aufstellung im Spiel noch nicht geöffnet) weiter das Modell. Statuszeile zeigt „Stärken aus dem Spiel: n Spieler“. Das Spiel gibt die Tabelle beim Verlassen der Aufstellung frei – die App merkt sich die letzten Werte, solange Stufe/Fähigkeiten/Positionen gleich bleiben.
- [x] ~~**Genaue Position auf dem Feld**~~ – „Aktuell im Spiel“ rechnet mit dem Wert an der tatsächlichen Stelle (live), Hinweis „steht nicht ideal auf …: x statt y“ ab 0,1 Verlust. App aktualisiert jetzt auch, wenn nur ein Spieler auf dem Feld verschoben wird. HS-Grenze auf Tiefe 695 korrigiert.
- [ ] Idealpunkte je Position bestimmen (Koordinaten), um die Empfehlung direkt mit „wohin ziehen“ zu versehen.
- [ ] Flügelspiel-Werte genauer an die Zahlen im Spiel angleichen (Rangfolge stimmt, Beträge weichen ab: z. B. Zentral −1,1 statt −1,6) – mit der neuen Positionsstrafe und dem Idealpunkt neu prüfen.
- [x] ~~**Aufstellung gegnerabhängig** (Schritt 2)~~ – `MatchupAdvisor`: Duelle je Seite (links/Mitte/rechts, Gegner gespiegelt) – unsere Abwehr gegen seine Stürmer/Außen, unser Angriff gegen seine Abwehr; unter Grundordnungen bis 1,5 Gesamtwert hinter der besten zählt Gesamtwert + negative Abwehrduelle + 0,5 × bestes Angriffsduell, Begründung als Hinweis. Gewichte sind Heuristik. Gegen Preussen Dortmund 2 bleibt es bei 4-2-3-1 (alle Viererketten haben dieselben Abwehrduelle).
- [x] ~~Duelle nach Fähigkeiten~~ – Flügel: Tempo (Schnelligkeit + Antritt) und Dribbling gegen Zweikampf; Mitte: Kopfball, Zweikampf gegen Dribbling bzw. Schusstechnik gegen Stellungsspiel; 0,15 je Fähigkeitspunkt.
- [ ] Sechser als Absicherung der Mitte in den Abwehrduellen berücksichtigen.
- [x] ~~Spielereinträge der Szenen dekodiert~~ – Slot, Team, Zone (Ziffernblock-Raster einer generischen 4-3-3), Laufwege; Prüfungen je Zone statt angenommener Rollenmischung (`EngineData.Zones`, `ZonesOf`), Duelle mit den Prüfungen der jeweiligen Position.
- [x] ~~Szenenkopf dekodiert~~ – Szenentyp (Aufbau, Flügel mit/ohne Flanke, Umschalten, langer Ball, Kombination, Ecken, Freistöße, Einwurf …), Häufigkeitsgewicht, Kategorie (Flanken / Tempo / Abschluss), Stil-Tags (hohe Bälle, Distanzschuss, Dribbling), Startbereich; Prüfungen je Szenentyp in research/MATCH_ENGINE.md.
- [x] ~~**Taktik-Einstellungen nach Engine**~~ – `SceneFit`: Passung der Elf (und der gegnerischen Abwehr) zu den Szenen hinter Flanken hoch/flach, Konter, Distanzschüsse, Dribblings, Ecken kurz/Strafraum, Seitenwechsel; `TacticSettingsAdvisor` verschiebt die Regler danach, Begründung mit Passung und entscheidenden Fähigkeiten. Offen: Rückraum-Ecken (kein eigener Szenentyp erkannt), Passungen als eigene Übersicht im Taktik-Tab.
- [ ] Wirkung einer Einstellung im Spiel messen (z. B. Distanzschüsse 0 vs. Maximum) – Auswahlregeln stehen nur im Code; Kategorie = Angriffskanal (Flügel / Konter / Zentrum)? klären.
- [ ] `scenemode.bin`: Katalog der Aktionen/Ergebnisse (Pass, Flanke, Steilpass, Schussergebnisse, „Ball geht in Feld 15…28“) + große Binärtabelle – noch nicht dekodiert.
- [ ] Manndeckung-Zuweisung im Spiel: Wirkung prüfen (Texte `ID_TM_MANNDECKER_UEBERFORDERT_*`) – ggf. Vorschlag „wen in Manndeckung nehmen“.
- [x] ~~Spieltagswert mit den Stärkewerten der Aufstellungsansicht abgleichen~~ – Loch RAV 6,03 (Spiel 6,0), Skorupski 6,70 (6,7).
- [x] ~~Eigenen Trainingszustand in die Taktik-Empfehlung einbeziehen~~ – Philosophien und Pressing/Gegenpressing (Flanken, Standards noch offen).

## M4 · Taktik & Training ausbauen

- [x] ~~Taktik-/Typen-Panel auch für die **aktuelle Aufstellung im Spiel**~~ – Umschalter oben im Tab „Taktik“ (nur im Live-Modus): Philosophie, Einstellungen, Flügelspiel, Spielertypen und Aufgaben für die Elf im Spiel. Aufstellung im Spiel als `InGameLineup` in Core (getestet mit der gespeicherten Aufstellung).
- [x] ~~**Aktuelle Trainingsziele** lesen und mit den Empfehlungen vergleichen~~ – Trainingstabelle im Spielstand und live (aktuelles Ziel + Fortschritt); Spielerprofil zeigt „Im Spiel: … · n %“ mit Bewertung, Tab „Training“ eine Übersicht aller Spieler (Wechselkandidaten zuerst). Ab 50 % Fortschritt: erst abschließen (Wechsel setzt auf 0).
- [x] ~~Entwicklungsmatrix~~ – Bytes 184–236 (42 × 10 Bit: Skill + Status gelernt/wählbar/gesperrt); Trainingsvorschläge nur noch für wählbare Knoten und Schwächen, Hinweis auf gesperrte Knoten.
- [x] ~~Skill 19/20 und 14/15 vertauscht~~ – im Spielstand kommt die Feldspieler-Fähigkeit zuerst (14 Elfmeter, 15 Elfmeter TW, 19 Freistöße, 20 Freistöße TW); Elfmeter-/Freistoßschützen werden jetzt nach der richtigen Fähigkeit gewählt.
- [ ] Nachfolgende Trainingsziele (2–5) und „Lernt Position“-Fortschritt finden.
- [x] ~~**Wochentrainingsplan**~~ – `WeeklyPlanAdvisor`, Tab „Training“ → „Wochenplan bis zum nächsten Spiel“: Tagestypen wie in der Saisonplanung des Spiels (Regeneration / Frei / Belastung / Tapering / Spiel), Intensität 1–3 nach Frische der Startelf, nach 5 Belastungstagen am Stück Regeneration, englische Woche nur Regeneration + Tapering; Einheiten mit den Spielnamen (`ID_TRE_…`): Taktiken mit niedrigem Trainingsstand zuerst (Pressing, Gegenpressing, Konter, Standards …), dann Schwächen der Startelf (Kopfball → Kopfbälle …), Ausdauerlauf nur für Reservisten ohne Kondition; Trainingsgruppen (Aufbau, Regeneration, Kondition, Fähigkeiten) und Boost-Kandidat. Bis 14 Tage (Länderspielpause).
  - [x] ~~Belastung je Einheit~~ – Punkte aus der Einheitenliste des Spiels übernommen (grün/gelb/orange/rot); rote Einheiten nur ab 3 Tagen vor dem Spiel, Tapering nur gelb. Darstellung wie „Trainingsplanung“: 7 Tagesspalten Mo–So mit 2 Slots, diese und nächste Woche; Trainingsgruppen wie im Spiel (Trainingsgruppe 2…).
  - [x] ~~Vorbereitung auf Gegner~~ – Zweikampf, Einwürfe, Freistöße, Ecken, Elfmeter vor jedem Spiel einplanen (+ Videoanalyse). Offen: prüfen, ob die Liste je Gegner wechselt.
  - [x] ~~Tag vor dem Spiel~~ – zweiter Platz nur mit den Einheiten, die das Spiel dort anbietet (Aktive Erholung, Ecken kurz/Strafraum/Rückraum, Elfmeter, Freistöße, Gymnastik); Standards nur bei frischer Elf (Ø ≥ 90), sonst Aktive Erholung; kurze Ecken nur, wenn sie laut Szenen deutlich besser passen. Vor Auswärtsspielen belegt die Anreise den Platz. Einwürfe/Zweikämpfe kommen deshalb an früheren Tagen.
  - [ ] Frische über die Woche vorrechnen (Verlust je Punkt laut Guide 10/6/3/2, Erholungsrate pro Tag noch unbekannt).
  - [ ] Welche Einheiten welche Spielphilosophie trainieren (Tooltip im Spiel) – dann Philosophie-Training gezielt einplanen.
  - [ ] Gespielte Spiele fehlen im Spielstand: „Tag nach dem Spiel“ wird nur über die Frische erkannt – letztes Spieldatum suchen (Spielberichte).
- [x] ~~**Standards/Aufgaben** vorschlagen~~ – `TaskAdvisor`, Tab „Taktik“ → „Aufgaben verteilen“: Kapitän, Abwehrchef, Elfmeter, Freistöße/Ecken links und rechts (Fuß, der zum Tor dreht), Einwürfe, Feldspieler ins Tor; mit Begründung und Alternative. Heuristik – der Guide nennt keine Regeln.
- [ ] Aufgaben im Spiel aus dem Spielstand/Speicher lesen und mit dem Vorschlag vergleichen.
- [ ] Empfohlene Grundordnung an die **Positionszonen des Spiels** angleichen (Koordinaten wie im Spiel, z. B. 4-1-3-1-1).

## M4b · Live-Spiel: Halbzeit & 70. Minute

- [ ] Plan: [research/LIVE_MATCH.md](research/LIVE_MATCH.md) – Ausrichtung/Einsatz nach Spielstand, Wechsel (platte Spieler, offensiv bei Rückstand, Bollwerk bei knapper Führung, Einsatzzeit für Unzufriedene/Junge), Daten aus dem laufenden Spiel (Minute, Spielstand, Fitness, Noten). `MatchAdvisor` als Entwurf vorhanden.

## M5 · Kader & Nachwuchs

- [x] ~~**2. Mannschaft, U19, U17** anzeigen~~ – über die Vereinsliste (`ClubRoster`, SAVEFORMAT.md „Club roster“), im Kaderplaner mit Empfehlung (hochziehen / Vertrag im letzten U19-Jahr / entwickeln / keine Perspektive).
- [x] ~~Kaderanalyse: Positionen ohne Backup, Spieler mit Potenzial~~ – Kaderplaner. Offen: Altersstruktur als Übersicht.
- [ ] Kaderplaner im Spiel prüfen: Wechselbereitschaft und Ablöse der Vorschläge mit echten Verhandlungen abgleichen (Heuristik: Vereinsniveau Ø Top-14, Stammplatz, Zufriedenheit, Vertragsende); Potenzial-Schätzung mit dem „Entwicklungspotenzial“ im Spielerprofil (`ID_POTENZIAL_0…8`) kalibrieren.
- [x] ~~Sprache im Kaderplaner~~ – gesprochene Sprachen aus dem Spielstand (Länder-Tabelle nur als Rückfall); Kandidaten mit Vereinssprache bevorzugt (Deutschland, Österreich, Schweiz, Liechtenstein, Luxemburg optimal), Abzug bei „Wenige Kollegen mit gleicher Sprache“ / „Kaum Verständigung“ (eigene Trainersprachen im Tab mildern), Hinweis für eigene Spieler ohne Sprachpartner, Lernfortschritt („lernt Deutsch (45 %)“).
- [x] ~~Gesprochene/gelernte Sprachen~~ – Spielerdatensatz Bytes 100–104 (Sprachen), 105/106 (lernt gerade, %); geprüft an 7 Spielerprofilen.
- [x] ~~Sprachen des Trainers aus dem Spielstand lesen~~ – Personendatensatz des Trainers (`ManagerRecord`, über den Namen im Header); Eingabe im Tab nur noch als Rückfall.
- [x] ~~Land und Liga der Vereine~~ – Teamdatensatz +12 (Land), +368 (Liga-Schlüssel), Liga-Stufen je Land aus der Stärke; Scouting zeigt die Liga und bevorzugt Spieler aus dem eigenen Land.
- [ ] **Scouting-Netzwerk** finden (Persönliches → Netzwerk: Stufen je Land) – warten, bis im Spiel „Ihre Kenntnisse über die Spieler in … haben sich verbessert“ kommt, dann die wöchentlichen Autosaves von vor und nach der Meldung vergleichen („Spielermarkt sondieren“ dauert für eine Stufe zu viele Wochen); danach Ligen mit schwachem Netzwerk ausblenden. Keine Handeingabe als Zwischenlösung.
- [ ] Transferliste des Spiels (Spieler „auf TL“) finden.
- [ ] „Schwieriger Spieler“ und andere Spezialstatus (Positiver Typ, Träumt von großem Club …) dekodieren – bisher nur Hinweis aus Charakterwerten = 0.
- [ ] Vereinsbudget (Transfer-/Gehaltsbudget) aus dem Spielstand lesen statt Eingabe im Tab.
- [x] ~~**Vertragsende und Gehalt**~~ – Vertragsdatensätze (Start, Ende, Gehalt, drei weitere Werte); Tab „Verträge“ und Abschnitt „Vertrag & Gehalt“ im Spielerprofil: Gehalt gegen den Markt der eigenen Liga (526 Verträge), Richtwert für ein Angebot.
- [x] ~~**Gehaltsbewertung des Spiels kalibrieren**~~ – an sechs Spielerprofilen: faires Gehalt = 0,915 × Liga-Markt bei der **Stärke** des Spielers, angemessen 91,5–109 %, stark überbezahlt ab 140 %; alle sechs stimmen. App zeigt „für beide Seiten akzeptabel: von – bis“.
- [x] ~~Gehaltsbewertung neu kalibriert~~ – an zehn Profilen: nach **Stufe** (nicht Stärke, kein Torhüterfaktor – Vukić widerlegt beides), für Spieler ab 31 noch keine sichere Regel (Ochs, Niebuhr, Lühr, Ewers passen zu keiner Altersformel) – dort keine Bewertung; Vertragswerte benannt (Grundgehalt p.J., Handgeld, Sieg-, Einsatzprämie).
- [x] ~~Gehaltsregel für Spieler ab 31~~ – neu kalibriert an 25 Urteilen (Stufe, Marktwert, Alter; Feldspieler ab 30 ≈ +18 %/Jahr, Torhüter kaum): trifft 22, alle ab 30.
- [x] ~~Gehaltsforderungen in Vertragsgesprächen~~ – ≈ faires Gehalt × (1,90 − 0,063 × Verhandlungen), auf 10 000 € gerundet; Ewers, Ochs, Lühr exakt. Im Profil und bei den Vertragsempfehlungen. Weitere Forderungen (jüngere Spieler, Neuverpflichtungen) zum Prüfen sammeln.
- [ ] Aktuellen Marktwert der Kaderliste (vom Spiel berechnet) finden – würde Bluhm/Weitzel und Ewers' Wechsel erklären.
- [ ] Rückennummer, Einsätze/Tore der Saison dekodieren (Spielberichte mit Spieler-IDs als mögliche Quelle, Kaderliste vom 26.11.2026 als Referenz).

## M6 · Komfort & Auslieferung

- [ ] Eigenes **App-Icon** statt Avalonia-Logo.
- [x] ~~**Release als Single-File-EXE**~~ – `tools\publish.ps1` → `publish\WafHelper.App.exe` (≈ 48 MB, eigenständig), Anleitung im README; Starttest erfolgreich.
- [x] ~~Speicherbedarf~~ – 1,3 GB → ≈ 320 MB: Speicher nach dem Laden und nach einem Live-Vollscan sofort freigeben (kompaktierende GC), Scanpuffer 4 MB je Thread ohne Pool (Vollscan dabei schneller, ≈ 1,9 s).
- [ ] **Einstellungsdialog**: Spielordner, Spielstandordner, Sprache, Aktualisierungsintervall.
- [x] ~~Ladezeit im Debug-Build~~ – 8 s → 1,2 s: Kader aus dem eigenen Mannschaftsdatensatz statt Suche über die ganze Datei (Suche bleibt als Rückfall), Namenslisten/Spielplan/Trainingstabelle per vektorisiertem `IndexOf`, Datumsschätzung nur noch ohne Datum im Header. Tests: 93 in 3 s (Release) / 9 s (Debug).
- [ ] Optional: Empfehlung als **`.lineup`-Datei** exportieren, die das Spiel laden kann (Format von `<Manager>.lineup` dekodieren). Achtung: Das wäre der erste Schreibzugriff in den Spielordner – vorher bewusst entscheiden.

## M8 · Weitere Spielversionen (z. B. We Are Football 2027)

- [x] ~~Versionsspezifisches gebündelt~~ – `GameEdition` (Prozess, Steam-/Spielstandordner, Datumsadresse, Namenslücken der Start-DB); Erkennung über Spielstandordner bzw. laufenden Prozess; Live-Modus verweigert gemischte Versionen; Format-Version und Spieldatum aus dem Spielstand-Header.
- [ ] Sobald WAF 2027 da ist: Eintrag in `GameEditions` anlegen, Spielstand-Header (Format-Version) prüfen, Datensätze/Offsets mit den Tests gegen einen 2027-Spielstand abgleichen, Datumsadresse mit `GameDateProbe` suchen, Namenslücken prüfen.

## M7 · Qualität & Projekt

- [ ] Weitere **anonymisierte Fixtures** (anderer Verein / andere Saison) für robustere Tests.
- [ ] Tests für Kader-/Aufstellungserkennung mit neuen Spielern, die noch nicht im Spielstand sind.
- [ ] **Git-Remote** (z. B. GitHub, privat) einrichten und pushen; Git LFS für Fixtures ist bereits konfiguriert.
- [ ] README um Screenshots ergänzen.

---

### Bekannte Einschränkungen (Referenz)

- Spielertyp ist geschätzt (6 Charakterwerte, 16/19 korrekt).
- Stärke auf fremder Position ist ohne Live-Tabelle modelliert; einzelne Spieler weichen um 1 Schritt (≈0,6–0,7) ab, und der genaue Standort in der Zone ist nicht berücksichtigt.
- Spieler, die nach dem letzten Speichern verpflichtet wurden, haben im Live-Modus evtl. keinen Namen.
- Formationsname „Aktuell im Spiel“ wird aus Zonen gezählt (z. B. 4-1-3-1-1) und kann vom Namen im Spiel abweichen.
- Die Datumsadresse `waf2024.exe + 0x16FB124` gilt für die aktuelle Spielversion; nach einem Update ggf. mit `GameDateProbe` neu finden.
- Details zum Dateiformat: [research/SAVEFORMAT.md](research/SAVEFORMAT.md)
