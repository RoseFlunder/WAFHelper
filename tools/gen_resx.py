"""Generates src/WafHelper.Core/Localization/Strings.resx (German, neutral) and Strings.en.resx from one table.

Run:  python tools/gen_resx.py      (edit TABLE below, then re-run)

Game terms (positions, skills, character traits, player types) are NOT here: they are read from the game's own
translation files at runtime (see GameTerms.cs).
"""
import os
from xml.sax.saxutils import escape

TABLE = [
    # ---- errors / save ----
    ("Err_NoZstd", "Kein zstd-Block im Spielstand gefunden.", "No zstd block found in the save game."),
    ("Err_NoPlayers", "Spielerdaten im Spielstand nicht gefunden.", "Player data not found in the save game."),
    ("Err_NoNames", "Namenslisten im Spielstand nicht gefunden.", "Name lists not found in the save game."),
    # ---- evaluator ----
    ("Fit_Haupt", "Hauptposition", "main position"),
    ("Fit_Neben", "Nebenposition", "secondary position"),
    ("Fit_Fremd", "fremde Position", "foreign position"),
    ("Explain_Rating", "Stufe + Fähigkeiten {0} · Form {1} · Fitness {2} · Position {3} · Zufriedenheit {4}",
     "Level + skills {0} · form {1} · fitness {2} · position {3} · satisfaction {4}"),
    ("Sat_WillWeg", "will weg", "wants to leave"),
    ("Sat_Unzufrieden", "unzufrieden", "unhappy"),
    ("Sat_Zufrieden", "zufrieden", "content"),
    ("Sat_SehrZufrieden", "sehr zufrieden", "very satisfied"),
    ("Sat_Gluecklich", "glücklich", "happy"),
    ("Sat_Tip", "Zufriedenheit: {0} ({1:+0.0;-0.0;±0} Stärke im Spiel)", "Satisfaction: {0} ({1:+0.0;-0.0;±0} strength in matches)"),
    ("Note_Unhappy", "{0} ist {1} ({2:+0.0;-0.0} Stärke) – Gespräch, Einsatzzeit oder Vertrag können helfen.",
     "{0} is {1} ({2:+0.0;-0.0} strength) – a talk, playing time or a new contract can help."),
    ("Ui_ColSat", "Zuf.", "Sat."),
    ("Ui_Stat_Satisfaction", "Zufriedenheit", "Satisfaction"),
    ("Line_Tor", "Tor", "Goal"),
    ("Line_Abwehr", "Abwehr", "Defence"),
    ("Line_Mittelfeld", "Mittelfeld", "Midfield"),
    ("Line_Angriff", "Angriff", "Attack"),
    # ---- lineup planner ----
    ("Note_TooFew", "Zu wenige verfügbare Spieler.", "Not enough players available."),
    ("Note_NoType", "Kein {0} im Kader verfügbar – das kostet laut Guide deutlich Spielstärke.",
     "No {0} available in the squad – according to the guide this costs a lot of strength."),
    ("Note_TypeSwap", "{0} spielt für {1}, damit ein {2} auf dem Platz steht (kostet {3:0.0} Stärke).",
     "{0} plays instead of {1} so that a {2} is on the pitch (costs {3:0.0} strength)."),
    ("Note_TypeTooExpensive", "Ein {0} fehlt in der Startelf; der beste Kandidat ({1}) würde {2:0.0} Stärke kosten.",
     "No {0} in the starting eleven; the best candidate ({1}) would cost {2:0.0} strength."),
    ("Note_Foreign", "{0} spielt auf fremder Position ({1}).", "{0} plays out of position ({1})."),
    ("Note_FitnessRed", "{0} ist mit Fitness {1} im roten Bereich – Wechsel einplanen.",
     "{0} is in the red zone with fitness {1} – plan a substitution."),
    ("Bench_Keeper", "Ersatztorwart", "Backup goalkeeper"),
    ("Bench_Cover", "Absicherung {0}", "Cover for {0}"),
    ("Bench_Alternative", "Alternative für {0}", "Alternative for {0}"),
    ("Bench_TopForm", "In Topform", "In top form"),
    ("Bench_Joker", "Joker", "Impact sub"),
    # ---- tactic advisor ----
    ("Dim_Tempo", "Tempo / Konter", "Pace / counter"),
    ("Dim_Tempo_Desc", "Schnelle Spieler für Umschaltspiel und lange Bälle in die Tiefe.",
     "Fast players for transitions and long balls in behind."),
    ("Dim_Possession", "Ballbesitz", "Possession"),
    ("Dim_Possession_Desc", "Sicheres Kurzpassspiel und Kontrolle im Mittelfeld.", "Safe short passing and control in midfield."),
    ("Dim_Wings", "Flügelspiel", "Wing play"),
    ("Dim_Wings_Desc", "Flanken von außen und Kopfballstärke im Zentrum.", "Crosses from wide and heading strength in the box."),
    ("Dim_Pressing", "Pressing", "Pressing"),
    ("Dim_Pressing_Desc", "Laufstarke, zweikampfstarke Spieler für frühes Anlaufen.", "Hard-running, strong-tackling players to press high."),
    ("Dim_Defence", "Kompakte Defensive", "Compact defence"),
    ("Dim_Defence_Desc", "Gutes Stellungsspiel und Manndeckung hinten.", "Good anticipation and marking at the back."),
    ("Dim_Creative", "Kreativität / Abschluss", "Creativity / finishing"),
    ("Dim_Creative_Desc", "Ideen und Torgefahr in der Offensive.", "Ideas and goal threat in attack."),
    ("Phil_Tempo", "Konterfußball", "Counter-attacking"),
    ("Phil_Possession", "Ballbesitzfußball", "Possession football"),
    ("Phil_Wings", "Flügelspiel / Flanken", "Wing play / crosses"),
    ("Phil_Pressing", "Pressing / Gegenpressing", "Pressing / counter-pressing"),
    ("Phil_Defence", "Defensiv & kompakt", "Defensive & compact"),
    ("Phil_Creative", "Offensiv & kreativ", "Attacking & creative"),
    ("Phil_Reason", "Stärkstes Profil der Startelf: {0} ({1:+0.00;-0.00}). {2}",
     "Strongest profile of the starting eleven: {0} ({1:+0.00;-0.00}). {2}"),
    ("Press_Tired", "Pressing eher niedrig halten – die Startelf hat im Schnitt nur {0:0} Frische.",
     "Keep pressing low – the starting eleven averages only {0:0} freshness."),
    ("Press_High", "Hohes Pressing möglich: Ausdauer und Zweikampfwerte passen.", "High pressing is possible: stamina and tackling are good."),
    ("Press_Mid", "Mittleres Pressing; für hohes Pressing fehlen Ausdauer/Ballgewinne.",
     "Medium pressing; stamina/ball wins are lacking for high pressing."),
    ("Effort_Low", "Einsatz reduzieren – viele Spieler sind müde (Frische < 70).", "Reduce effort – many players are tired (freshness < 70)."),
    ("Effort_Normal", "Normaler Einsatz; nur in wichtigen Spielphasen erhöhen.", "Normal effort; raise it only in key phases of the match."),
    ("Effort_High", "Hoher Einsatz vertretbar, die Mannschaft ist frisch.", "High effort is fine, the team is fresh."),
    ("Effort_Condition", " Kondition im Schnitt {0:0}: Konditionstraining einplanen.", " Average condition {0:0}: schedule fitness training."),
    ("Wing_Left", "Angriffe bevorzugt über links.", "Attack preferably down the left."),
    ("Wing_Right", "Angriffe bevorzugt über rechts.", "Attack preferably down the right."),
    ("Wing_Centre", "Angriffe bevorzugt durch die Mitte.", "Attack preferably through the middle."),
    ("Wing_Even", "Flügelspiel ausgeglichen – alle Regler gleichmäßig einstellen.", "Wing play balanced – set all sliders evenly."),
    ("Type_Missing", "Kein {0} in der Startelf – laut Guide empfindlicher Nachteil.",
     "No {0} in the starting eleven – a serious disadvantage according to the guide."),
    ("Type_TooManyLeaders", "Viele Anführer: Gefahr von Streit, Teamspieler leiden darunter.", "Many leaders: risk of conflict, team players suffer."),
    ("Type_TooManyArtists", "Viele Künstler: wenig Struktur, defensive Anfälligkeit steigt.", "Many artists: little structure, more defensive vulnerability."),
    ("Type_TooManyAnalysts", "Viele Analytiker: taktisch stark, aber wenig Kreativität und Emotion.",
     "Many analysts: tactically strong, but little creativity and emotion."),
    ("Type_Balanced", "Spielertypen sind gut verteilt.", "Player types are well balanced."),
    # ---- training advisor ----
    ("Train_Weakness", "Schwäche abbauen ({0}), zählt {1:0.##} auf {2}", "Remove weakness ({0}), counts {1:0.##} on {2}"),
    ("Train_Normal", "zählt {0:0.##} auf {1}, Lerndauer {2}", "counts {0:0.##} on {1}, learning time {2}"),
    ("Learn_1", "schnell", "fast"),
    ("Learn_2", "mittel", "medium"),
    ("Learn_3", "langsam", "slow"),
    ("Hint_Age", "Ab {0} verliert der Spieler {1} – lieber Stellungsspiel/Übersicht statt Tempo trainieren.",
     "From {0} the player loses {1} – rather train anticipation/overview than pace."),
    ("Hint_Young", "Junger Spieler: {0}% Bonus auf Aufwertungen – Einsatzzeit und gute Form fördern.",
     "Young player: {0}% bonus on level-ups – give minutes and keep the form up."),
    ("Hint_MaxLevel", "Höchster Karrierewert {0} > Stufe {1}: braucht nur ~30% der Punkte zur Rückkehr.",
     "Career best {0} > level {1}: needs only ~30% of the points to get back."),
    ("Hint_FormCrisis", "Formkrise: hartes Training, Kurzeinsätze und Förderung am Wochenstart helfen.",
     "Form crisis: hard training, short appearances and support at the start of the week help."),
    ("Hint_Condition", "Kondition {0}: Konditionstraining einplanen.", "Condition {0}: schedule fitness training."),
    ("Focus_Reason", "Wichtig für {0}", "Important for {0}"),
    # ---- UI ----
    ("Ui_AppTitle", "WAF Co-Trainer", "WAF Assistant Coach"),
    ("Ui_SaveGame", "Spielstand", "Save game"),
    ("Ui_Reload", "Neu laden", "Reload"),
    ("Ui_ReloadTip", "Lädt den Spielstand neu und liest das laufende Spiel komplett neu ein. Im Live-Modus kommen Änderungen im Spiel aber auch ohne Klick nach spätestens 3 Sekunden an.",
     "Reloads the save game and re-reads the running game from scratch. In live mode, changes in the game also arrive on their own within 3 seconds."),
    ("Ui_AutoRefresh", "Automatisch aktualisieren", "Auto refresh"),
    ("Ui_AlwaysOnTop", "Immer im Vordergrund", "Always on top"),
    ("Ui_Language", "Sprache", "Language"),
    ("Ui_Squad", "Kader", "Squad"),
    ("Ui_SquadHint", "Haken entfernen = nicht verfügbar (verletzt, gesperrt, geschont)", "Untick = not available (injured, suspended, rested)"),
    ("Ui_ColPos", "Pos.", "Pos."),
    ("Ui_ColName", "Name", "Name"),
    ("Ui_ColLevel", "Stufe", "Level"),
    ("Ui_ColStrength", "Stä.", "Str."),
    ("Ui_ColForm", "Fo.", "Fo."),
    ("Ui_ColFit", "Fit.", "Fit."),
    ("Ui_ColType", "Typ", "Type"),
    ("Ui_Formation", "Grundordnung", "Formation"),
    ("Ui_Recommended", "★ Empfehlung", "★ Recommended"),
    ("Ui_Average", "Ø", "avg"),
    ("Ui_StartingEleven", "Startelf", "Starting eleven"),
    ("Ui_Bench", "Bank", "Bench"),
    ("Ui_Notes", "Hinweise", "Notes"),
    ("Ui_TabTactic", "Taktik", "Tactics"),
    ("Ui_TabTraining", "Training", "Training"),
    ("Ui_TabPlayer", "Spieler", "Player"),
    ("Ui_Philosophy", "Spielphilosophie", "Playing philosophy"),
    ("Ui_Profile", "Profil der Startelf", "Starting eleven profile"),
    ("Ui_Pressing", "Pressing", "Pressing"),
    ("Ui_Effort", "Einsatz", "Effort"),
    ("Ui_WingPlay", "Flügelspiel", "Wing play"),
    ("Ui_TypeBalance", "Spielertypen auf dem Feld", "Player types on the pitch"),
    ("Ui_TypeEstimated", "Spielertyp ist aus den Charakterwerten geschätzt.", "Player type is estimated from the character values."),
    ("Ui_TeamFocus", "Trainingsschwerpunkte der Mannschaft", "Team training focus"),
    ("Ui_SelectPlayer", "Spieler auf dem Feld, auf der Bank oder im Kader anklicken.", "Click a player on the pitch, on the bench or in the squad."),
    ("Ui_Character", "Charakter", "Character"),
    ("Ui_Skills", "Fähigkeiten", "Skills"),
    ("Ui_NoSkills", "Keine besonderen Stärken oder Schwächen.", "No particular strengths or weaknesses."),
    ("Ui_BestPositions", "Beste Positionen", "Best positions"),
    ("Ui_TrainingGoals", "Trainingsziele", "Training goals"),
    ("Ui_Hints", "Hinweise", "Hints"),
    ("Ui_Stat_Form", "Form", "Form"),
    ("Ui_Stat_Condition", "Kondition", "Condition"),
    ("Ui_Stat_Freshness", "Frische", "Freshness"),
    ("Ui_Stat_Fitness", "Fitness", "Fitness"),
    ("Ui_Stat_Progress", "Fortschritt", "Progress"),
    ("Ui_Stat_ProgressTip", "Punkte zur nächsten Stufe (Grenzwert hängt von der Stufe ab)",
     "Points towards the next level (threshold depends on the level)"),
    ("Ui_LevelText", "Stufe {0}", "Level {0}"),
    ("Ui_LevelMax", " (Höchstwert {0})", " (career best {0})"),
    ("Ui_StrengthText", "Stärke ≈ {0:0.0}", "Strength ≈ {0:0.0}"),
    ("Ui_TypeText", "{0} {1} (geschätzt)", "{0} {1} (estimated)"),
    ("Ui_Years", "{0} Jahre", "{0} years"),
    ("Ui_CountsOn", "Zählt auf {0}: {1:0.##}", "Counts on {0}: {1:0.##}"),
    ("Ui_ChipTip", "{0} auf {1} ({2})\nWert {3:0.0}: {4}\nForm {5} · Kondition {6} · Frische {7} · Typ {8}",
     "{0} as {1} ({2})\nValue {3:0.0}: {4}\nForm {5} · condition {6} · freshness {7} · type {8}"),
    ("Ui_RowTip", "{0}\nStufe {1} · Form {2} · Kondition {3} · Frische {4}\nTyp (geschätzt): {5}",
     "{0}\nLevel {1} · form {2} · condition {3} · freshness {4}\nType (estimated): {5}"),
    ("Ui_BenchTip", "{0} · {1}\nFitness {2} · Form {3}", "{0} · {1}\nFitness {2} · form {3}"),
    ("Status_Loading", "Lade {0} …", "Loading {0} …"),
    ("Status_Loaded", "{0} · {1} · {2} Spieler im Kader · Stand {3:dd.MM. HH:mm} · geladen in {4:0.0} s",
     "{0} · {1} · {2} players in squad · saved {3:dd/MM HH:mm} · loaded in {4:0.0} s"),
    ("Status_NoSaves", "Keine Spielstände gefunden in {0}", "No save games found in {0}"),
    ("Status_NoSquad", "Kader konnte im Spielstand nicht gefunden werden.", "Could not find the squad in the save game."),
    ("Status_Error", "Fehler: {0}", "Error: {0}"),
    ("Status_AutoReload", "Neuer Spielstand erkannt – lade …", "New save detected – loading …"),
    # ---- live game reading ----
    ("Ui_Live", "Live aus dem Spiel", "Live from game"),
    ("Ui_LiveTip", "Liest Form, Fitness und deine Aufstellung direkt aus dem laufenden Spiel (nur lesend, alle 3 s).",
     "Reads form, fitness and your lineup directly from the running game (read-only, every 3 s)."),
    ("Live_Off", "○ Live aus", "○ Live off"),
    ("Live_NotRunning", "○ Spiel läuft nicht", "○ Game not running"),
    ("Live_Connecting", "◌ Verbinde mit dem Spiel …", "◌ Connecting to the game …"),
    ("Live_Connected", "● Live · {0:HH:mm:ss}", "● Live · {0:HH:mm:ss}"),
    ("Live_NoLineup", "○ Aufstellung im Spiel nicht gefunden", "○ Lineup not found in the game"),
    ("Live_NeedSave", "○ Erst einen Spielstand laden", "○ Load a save game first"),
    ("Ui_Compare", "Abgleich mit deiner Aufstellung im Spiel", "Compared with your lineup in the game"),
    ("Cmp_Match", "{0} von 11 Startern stimmen mit der Empfehlung überein.", "{0} of 11 starters match the recommendation."),
    ("Cmp_Same", "Deine Startelf entspricht der Empfehlung. ✔", "Your starting eleven matches the recommendation. ✔"),
    ("Cmp_In", "Rein", "In"),
    ("Cmp_Out", "Raus", "Out"),
    ("Pitch_Recommended", "Empfehlung", "Recommended"),
    ("Pitch_Current", "Aktuell im Spiel", "Current (in game)"),
    ("Pitch_Subtitle", "{0} · Ø {1:0.00}", "{0} · avg {1:0.00}"),
    ("Bench_InGame", "Bank im Spiel", "Bench in game"),
    ("Inj_Badge", "verletzt · {0} T.", "injured · {0} d"),
    ("Inj_Tip", "Verletzt bzw. nicht einsatzbereit bis {0:dd.MM.yyyy} – noch {1} Tag(e).",
     "Injured / not available until {0:dd/MM/yyyy} – {1} day(s) left."),
    ("Ui_GameDate", "📅 {0:ddd, dd.MM.yyyy}", "📅 {0:ddd, dd/MM/yyyy}"),
    ("Ui_GameDateEstimated", "📅 ≈ {0:ddd, dd.MM.yyyy}", "📅 ≈ {0:ddd, dd/MM/yyyy}"),
    ("Ui_NextMatch", "⚽ {0:ddd, dd.MM.} · {1} ({2}) · {3}. Spieltag · {4}", "⚽ {0:ddd, dd/MM} · {1} ({2}) · matchday {3} · {4}"),
    ("Ui_NextMatchTip", "Nächste Spiele:\n{0}", "Upcoming matches:\n{0}"),
    ("Ui_Home", "H", "H"),
    ("Ui_Away", "A", "A"),
    ("Ui_Today", "heute", "today"),
    ("Ui_Tomorrow", "morgen", "tomorrow"),
    ("Ui_InDays", "in {0} Tagen", "in {0} days"),
    ("Diff_In", "Laut Empfehlung neu in die Startelf.", "Recommended to come into the starting eleven."),
    ("Diff_Out", "Laut Empfehlung nicht in der Startelf.", "Not in the recommended starting eleven."),
]

HEADER = """<?xml version="1.0" encoding="utf-8"?>
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
"""


def write(path, column):
    lines = [HEADER.rstrip("\n")]
    for row in TABLE:
        lines.append(f'  <data name="{row[0]}" xml:space="preserve"><value>{escape(row[column])}</value></data>')
    lines.append("</root>")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def main():
    keys = [r[0] for r in TABLE]
    assert len(keys) == len(set(keys)), "duplicate keys"
    here = os.path.dirname(os.path.abspath(__file__))
    target = os.path.join(here, "..", "src", "WafHelper.Core", "Localization")
    os.makedirs(target, exist_ok=True)
    write(os.path.join(target, "Strings.resx"), 1)
    write(os.path.join(target, "Strings.en.resx"), 2)
    print(f"{len(TABLE)} keys written to {os.path.normpath(target)}")


if __name__ == "__main__":
    main()
