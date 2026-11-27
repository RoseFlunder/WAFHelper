"""Skill checks of the WAF2024 match engine, read from the scene library.

The match engine plays pre-built attack scenes ("Angriff_###_N_#", ~5 500 of them) stored in
<game>/datafiles.wsz -> datafiles/gamedata/scenedata.bin (zstd). Each scene lists, per participant, a
38-character skill vector: character i = weight (0-4) of skill i (editor enum, see SAVEFORMAT.md).

Entry layout (partially decoded):  u64 count, then count x { u8 role, u8 1, u8 1, u8 1, u8 0, u64 38, char[38] }
  role 1..10  = attackers in order of involvement (1 = ball carrier at the start)
  role 11..20 = defenders
  role 31     = attacking goalkeeper (rare), role 32 = defending goalkeeper

Usage:  python -I research/waf_scenes.py "D:/SteamLibrary/steamapps/common/WeAreFootball2024" [--csharp]
        role groups: Starter = role 1, Support = role 2, Finish = roles 3-10, Defend = roles 11-20, Keeper = role 32
"""
import collections
import re
import sys
import zipfile

import zstandard

SKILLS = {1: "Abstöße", 2: "Abwürfe", 3: "Aktives Mitspielen", 4: "Antritt", 5: "Aufbauspiel", 6: "Ausdauer",
          7: "Ballbehauptung", 8: "Ballgewinne", 9: "Dribbling", 10: "Ecken", 11: "Allein gegen Torwart",
          12: "Eins gegen eins (TW)", 13: "Einwürfe", 14: "Elfmeter (14)", 15: "Elfmeter (15)", 16: "Fangsicherheit",
          17: "Fausten", 18: "Flanken", 19: "Freistöße (19)", 20: "Freistöße (20)", 21: "Herauslaufen", 22: "Kopfball",
          23: "Kreativität", 24: "Kurze Pässe", 25: "Lange Pässe", 26: "Manndeckung", 27: "Paraden", 28: "Reflexe",
          29: "Schnelligkeit", 30: "Schusskraft", 31: "Schusstechnik", 32: "Stellungsspiel", 33: "Technik",
          34: "Torriecher", 35: "Übersicht", 36: "Volleys", 37: "Zweikampf"}

ENTRY = re.compile(rb"([\x01-\x20])\x01\x01\x01\x00&\x00{7}([0-9]{38})")
SCENE = re.compile(rb"Angriff_\d{3}_[A-Za-z0-9_]+")


def group(role: int) -> str:
    if role == 1:
        return "Starter"
    if role == 2:
        return "Support"
    if 3 <= role <= 10:
        return "Finish"
    if 11 <= role <= 20:
        return "Defend"
    return "Keeper" if role == 32 else f"Rolle {role}"


GROUPS = ("Starter", "Support", "Finish", "Defend", "Keeper")
ENUM = {1: "Abstoesse", 2: "Abwuerfe", 3: "AktivesMitspielen", 4: "Antritt", 5: "Aufbauspiel", 6: "Ausdauer",
        7: "Ballbehauptung", 8: "Ballgewinne", 9: "Dribbling", 10: "Ecken", 11: "AlleinGegenTorwart",
        12: "EinsGegenEins", 13: "Einwuerfe", 14: "Elfmeter", 15: "ElfmeterTorwart", 16: "Fangsicherheit",
        17: "Fausten", 18: "Flanken", 19: "Freistoesse", 20: "FreistoesseTorwart", 21: "Herauslaufen", 22: "Kopfball",
        23: "Kreativitaet", 24: "KurzePaesse", 25: "LangePaesse", 26: "Manndeckung", 27: "Paraden", 28: "Reflexe",
        29: "Schnelligkeit", 30: "Schusskraft", 31: "Schusstechnik", 32: "Stellungsspiel", 33: "Technik",
        34: "Torriecher", 35: "Uebersicht", 36: "Volleys", 37: "Zweikampf"}


def main(game_dir: str) -> None:
    with zipfile.ZipFile(f"{game_dir}/datafiles.wsz") as z:
        raw = z.read("datafiles/gamedata/scenedata.bin")
    data = zstandard.ZstdDecompressor().stream_reader(raw).read()
    print(f"Szenen: {len(set(SCENE.findall(data)))}")

    weight = collections.defaultdict(collections.Counter)
    for m in ENTRY.finditer(data):
        g = group(m.group(1)[0])
        for i, ch in enumerate(m.group(2).decode()):
            if ch != "0":
                weight[g][i] += int(ch)

    csharp = "--csharp" in sys.argv
    for g in GROUPS:
        total = sum(weight[g].values())
        if csharp:
            # shares >= 1 %, as pasted into src/WafHelper.Core/Coach/EngineData.cs
            items = ", ".join(f"(Skill.{ENUM[i]}, {w / total:.3f})" for i, w in weight[g].most_common() if w / total >= 0.01)
            print(f"        [EngineRole.{g}] = [{items}],")
            continue
        print(f"\n{g} (Summe der Gewichte {total})")
        for i, w in weight[g].most_common(15):
            print(f"  {SKILLS.get(i, str(i)):<22} {100 * w / total:5.1f} %")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else "D:/SteamLibrary/steamapps/common/WeAreFootball2024")
