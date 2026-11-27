"""Skill checks of the WAF2024 match engine per pitch zone, read from the scene library.

The match engine plays pre-built attack scenes ("Angriff_###_N[_#]", 1 815 names / 5 497 variants) stored in
<game>/datafiles.wsz -> datafiles/gamedata/scenedata.bin (zstd). See research/MATCH_ENGINE.md for the format.

Player entry (slots 1..20 = the 20 outfield players, in order; 32 = defending keeper, 36 = ball):
    u8 slot, u8 attacking (1 = attacking team), u8 ?, u8 zone, u8 ?, u8 slot, u8 segments, 11 bytes,
    then `segments` x 50-byte path segments (3 points x (x, y) float32, timing; ends with ff 04 ff 00 00).
    x = along the pitch (attack towards x = 1), y = across (positive = left of the attacking team).
    zone = numpad grid of a generic 4-3-3 the scenes are authored in:
        7 8 9   left / centre / right attack
        4 5 6   midfield (4/6 rare)
        1 2 3   left back / centre back / right back
        0       set-piece taker (no position)
Skill check (role = slot of the same scene, 32 = defending keeper):
    u8 role, 01 01 01 00, u64 38, char[38]  - character i = weight 0-4 of skill i (save order, see SAVEFORMAT.md)

Scene header (after the name): u64 type, u64 frequency weight (%), u16 category (1/2/4, +0x8000), u16 style tags,
    ..., u8 start area (bitmask) at +37, f32 factor at +44 - see header().

Usage:  python -I research/waf_scenes.py ["<game folder>"] [--csharp | --types | --styles-csharp]
"""
import bisect
import collections
import re
import struct
import sys
import zipfile

import zstandard

SKILLS = {1: "Abstoesse", 2: "Abwuerfe", 3: "AktivesMitspielen", 4: "Antritt", 5: "Aufbauspiel", 6: "Ausdauer",
          7: "Ballbehauptung", 8: "Ballgewinne", 9: "Dribbling", 10: "Ecken", 11: "AlleinGegenTorwart",
          12: "EinsGegenEins", 13: "Einwuerfe", 14: "Elfmeter", 15: "ElfmeterTorwart", 16: "Fangsicherheit",
          17: "Fausten", 18: "Flanken", 19: "Freistoesse", 20: "FreistoesseTorwart", 21: "Herauslaufen", 22: "Kopfball",
          23: "Kreativitaet", 24: "KurzePaesse", 25: "LangePaesse", 26: "Manndeckung", 27: "Paraden", 28: "Reflexe",
          29: "Schnelligkeit", 30: "Schusskraft", 31: "Schusstechnik", 32: "Stellungsspiel", 33: "Technik",
          34: "Torriecher", 35: "Uebersicht", 36: "Volleys", 37: "Zweikampf"}

SCENE = re.compile(rb"Angriff_\d{3}_[A-Za-z0-9_]+")
CHECK = re.compile(rb"([\x01-\x20])\x01\x01\x01\x00&\x00{7}([0-9]{38})")
SEGMENT_END = b"\xff\x04\xff\x00\x00"

# zone groups used by the app (EngineZone in src/WafHelper.Core/Coach/EngineData.cs)
ZONE_NAMES = {1: "BackLeft", 2: "BackCentre", 3: "BackRight", "5d": "MidDeep", "5m": "MidCentre", "5h": "MidHigh",
              7: "AttackLeft", 8: "AttackCentre", 9: "AttackRight", "K": "Keeper"}


def load(game_dir: str) -> bytes:
    with zipfile.ZipFile(f"{game_dir}/datafiles.wsz") as z:
        raw = z.read("datafiles/gamedata/scenedata.bin")
    return zstandard.ZstdDecompressor().stream_reader(raw).read()


def players(data: bytes, lo: int, hi: int) -> list[dict]:
    """The 20 outfield entries of one scene; [] when the scene does not parse."""
    candidates = collections.defaultdict(list)
    for i in range(lo, hi - 7):
        s = data[i]
        if 1 <= s <= 20 and data[i + 5] == s and 1 <= data[i + 6] <= 40 and data[i + 1] in (0, 1):
            candidates[s].append(i)
    chosen, nxt = {}, hi
    for s in range(20, 0, -1):  # slot s is the last candidate before slot s+1 (path floats can look like headers)
        before = [i for i in candidates.get(s, []) if i < nxt]
        if not before:
            return []
        chosen[s] = nxt = before[-1]
    out = []
    for s in range(1, 21):
        i = chosen[s]
        x, y = struct.unpack_from("<ff", data, data.find(SEGMENT_END, i, hi) + 5)
        attacking = data[i + 1] == 1
        out.append(dict(slot=s, attacking=attacking, zone=data[i + 3], depth=x if attacking else 1 - x, y=y))
    return out


def zone_group(p: dict, team: list[dict]):
    """Zone of a player as used by the app; central midfielders split by depth within their team."""
    z = p["zone"]
    if z in (4, 7):
        return 7
    if z in (6, 9):
        return 9
    if z != 5:
        return z if z in (1, 2, 3, 8) else None
    mids = sorted((q for q in team if q["zone"] == 5), key=lambda q: q["depth"])
    rank = mids.index(p)
    if len(mids) == 1:
        return "5m"
    if rank == 0:
        return "5d"
    if rank == len(mids) - 1:
        return "5h"
    return "5m"


# scene types (header field A) as far as the content shows them
SCENE_TYPES = {0: "Kurzpass-Kombination", 1: "Aufbau durch die Mitte", 2: "Kombination / Abschluss zentral", 3: "Abschluss (kurz)",
               4: "Flügelangriff mit Flanke", 5: "Flügelangriff ohne Flanke", 6: "Seitenwechsel mit Flanke",
               7: "Seitenwechsel", 10: "Schnelles Umschalten von hinten", 12: "Langer Ball von hinten", 14: "Ecke (Strafraum)",
               15: "Ecke (Flanke)", 16: "Ecke kurz", 18: "Freistoß direkt", 19: "Freistoß seitlich", 20: "Einwurf"}
# style tags (header field D)
TAGS = {2: "Freistoß direkt", 4: "Distanzschuss", 32: "hohe Bälle / Kopfball", 128: "Dribbling"}


def header(data: bytes, name: re.Match) -> dict:
    """Fields after the scene name: A type, B frequency weight (%), C category (1/2/4, +0x8000 flag), D style tags,
    H start area (bitmask, 128 = behind the own back line ... 8 = midfield), f multiplier (0.6-1.2, unknown)."""
    e = name.end()
    a, b = struct.unpack_from("<QQ", data, e)
    c, d = struct.unpack_from("<HH", data, e + 16)
    return dict(type=a, weight=b if b <= 1000 else 100, category=c & 0x7FFF, flag=bool(c & 0x8000), tags=d,
                start=data[e + 37], factor=round(struct.unpack_from("<f", data, e + 44)[0], 3))


def types_report(data: bytes) -> None:
    """Per scene type and tag: how often (by frequency weight) and the most-checked skills per zone."""
    names = list(SCENE.finditer(data))
    groups = collections.defaultdict(lambda: [0, collections.defaultdict(collections.Counter)])
    for k, m in enumerate(names):
        lo, hi = m.start(), names[k + 1].start() if k + 1 < len(names) else len(data)
        ps = players(data, lo, hi)
        if not ps:
            continue
        h = header(data, m)
        keys = ([f"Typ {h['type']} {SCENE_TYPES.get(h['type'], '?')}"]
                + [f"Tag {bit} {name}" for bit, name in TAGS.items() if h["tags"] & bit]
                + [f"Kategorie {h['category']}"])
        by_slot = {p["slot"]: p for p in ps}
        for key in keys:
            groups[key][0] += h["weight"]
        for c in CHECK.finditer(data, lo, hi):
            p = by_slot.get(c.group(1)[0])
            if p is None or not p["attacking"]:
                continue
            zone = zone_group(p, [q for q in ps if q["attacking"]])
            for key in keys:
                for i, ch in enumerate(c.group(2).decode()):
                    if ch != "0":
                        groups[key][1][ZONE_NAMES.get(zone, "Standard")][i] += int(ch)
    total = sum(g[0] for k, g in groups.items() if k.startswith("Typ"))
    for key in sorted(groups, key=lambda k: (k.split()[0], -groups[k][0])):
        freq, zones = groups[key]
        print(f"\n{key}: {100 * freq / total:.1f} % der Szenen (gewichtet)")
        for zone, w in sorted(zones.items(), key=lambda z: -sum(z[1].values()))[:4]:
            tot = sum(w.values())
            print(f"  {zone:<13} " + ", ".join(f"{SKILLS[i]} {100 * x / tot:.0f} %" for i, x in w.most_common(4)))


SET_PIECES = {14, 15, 16, 18, 19, 20, 21}

# scene styles behind the tactics-screen settings (EngineStyle in src/WafHelper.Core/Coach/SceneFit.cs)
STYLES = {
    "HighCrosses": lambda h: h["tags"] & 32 and h["type"] not in SET_PIECES,
    "LowCrosses": lambda h: h["type"] in (4, 5, 6) and not h["tags"] & 32,
    "LongShots": lambda h: h["tags"] & 4,
    "Dribbling": lambda h: h["tags"] & 128,
    "Counter": lambda h: h["type"] in (10, 12),
    "CornersBox": lambda h: h["type"] in (14, 15),
    "CornersShort": lambda h: h["type"] == 16,
    "SideSwitch": lambda h: h["type"] in (6, 7),
}


def styles_csharp(data: bytes, min_weight: int = 30) -> None:
    """Zone check tables per style, as pasted into SceneFit.cs (zones with summed weight >= min_weight)."""
    names = list(SCENE.finditer(data))
    weight = collections.defaultdict(collections.Counter)  # (style, attacking, zone) -> skill -> weight
    for k, m in enumerate(names):
        lo, hi = m.start(), names[k + 1].start() if k + 1 < len(names) else len(data)
        ps = players(data, lo, hi)
        if not ps:
            continue
        h = header(data, m)
        styles = [name for name, test in STYLES.items() if test(h)]
        if not styles:
            continue
        by_slot = {p["slot"]: p for p in ps}
        for c in CHECK.finditer(data, lo, hi):
            p = by_slot.get(c.group(1)[0])
            if p is None:
                continue
            zone = zone_group(p, [q for q in ps if q["attacking"] == p["attacking"]])
            if zone is None:
                continue
            for st in styles:
                for i, ch in enumerate(c.group(2).decode()):
                    if ch != "0" and SKILLS[i] not in ("Ecken", "Freistoesse", "Einwuerfe", "Elfmeter"):
                        weight[(st, p["attacking"], zone)][i] += int(ch) * h["weight"] / 100
    for key in sorted(weight, key=lambda k: (list(STYLES).index(k[0]), not k[1], str(k[2]))):
        total = sum(weight[key].values())
        if total < min_weight:
            continue
        items = ", ".join(f"(Skill.{SKILLS[i]}, {w / total:.3f})" for i, w in weight[key].most_common() if w / total >= 0.02)
        st, att, zone = key
        print(f"        new(EngineStyle.{st}, {'true' if att else 'false'}, EngineZone.{ZONE_NAMES[zone]}, {round(total)}, [{items}]),")


def collect(data: bytes):
    names = [m.start() for m in SCENE.finditer(data)]
    weight = collections.defaultdict(collections.Counter)  # (attacking, group) -> skill -> summed weight
    checks = collections.Counter()
    failed = 0
    for k, lo in enumerate(names):
        hi = names[k + 1] if k + 1 < len(names) else len(data)
        ps = players(data, lo, hi)
        if not ps:
            failed += 1
            continue
        by_slot = {p["slot"]: p for p in ps}
        for m in CHECK.finditer(data, lo, hi):
            role = m.group(1)[0]
            if role == 32:
                key = (False, "K")
            elif role in by_slot:
                p = by_slot[role]
                group = zone_group(p, [q for q in ps if q["attacking"] == p["attacking"]])
                if group is None:
                    continue  # set-piece taker
                key = (p["attacking"], group)
            else:
                continue
            checks[key] += 1
            for i, ch in enumerate(m.group(2).decode()):
                if ch != "0":
                    weight[key][i] += int(ch)
    return len(names), failed, weight, checks


def main(game_dir: str, csharp: bool, types: bool = False) -> None:
    data = load(game_dir)
    if types:
        types_report(data)
        return
    if "--styles-csharp" in sys.argv:
        styles_csharp(data)
        return
    scenes, failed, weight, checks = collect(data)
    order = sorted(weight, key=lambda k: (k[1] == "K", not k[0], str(k[1])))
    if not csharp:
        print(f"Szenen: {scenes} (nicht lesbar: {failed})")
    for key in order:
        total = sum(weight[key].values())
        shares = [(i, w / total) for i, w in weight[key].most_common() if w / total >= 0.01]
        if csharp:
            items = ", ".join(f"(Skill.{SKILLS[i]}, {s:.3f})" for i, s in shares)
            print(f"        new({'true' if key[0] else 'false'}, EngineZone.{ZONE_NAMES[key[1]]}, {total}, [{items}]),")
        else:
            side = "Angriff" if key[0] else "Abwehr"
            print(f"\n{side} {ZONE_NAMES[key[1]]}: {checks[key]} Prüfungen, Gewicht {total}")
            print("  " + ", ".join(f"{SKILLS[i]} {100 * s:.0f} %" for i, s in shares[:10]))


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    main(args[0] if args else "D:/SteamLibrary/steamapps/common/WeAreFootball2024", "--csharp" in sys.argv,
         "--types" in sys.argv)
