"""
WAF2024 savegame decoder (research prototype).

Usage:  python waf_save.py <savegame.bin> [club-history-anchor-hex]
Requires: pip install zstandard

Findings are documented in SAVEFORMAT.md next to this file.
"""
import struct
import sys
import datetime
import zstandard

RECORD_SIZE = 353  # bytes per player record in the save (in RAM the stride is 416)

POSITIONS = {0: "-", 1: "TW", 2: "LAV", 3: "RAV", 4: "IV", 5: "LI", 6: "DM", 7: "LM",
             8: "RM", 9: "ZM", 10: "OM", 11: "LA", 12: "RA", 13: "HS", 14: "ST"}

SKILLS = {  # Editor.Spieler+ePlayerSkills
    1: "Abstöße", 2: "Abwürfe", 3: "Aktives Mitspielen", 4: "Antritt", 5: "Aufbauspiel",
    6: "Ausdauer", 7: "Ballbehauptung", 8: "Ballgewinne", 9: "Dribbling", 10: "Ecken",
    11: "Allein gegen Torwart", 12: "Eins gegen eins", 13: "Einwürfe", 14: "Elfmeter TW",
    15: "Elfmeter", 16: "Fangsicherheit", 17: "Fausten", 18: "Flanken", 19: "Freistöße TW",
    20: "Freistöße", 21: "Herauslaufen", 22: "Kopfball", 23: "Kreativität", 24: "Kurze Pässe",
    25: "Lange Pässe", 26: "Manndeckung", 27: "Paraden", 28: "Reflexe", 29: "Schnelligkeit",
    30: "Schusskraft", 31: "Schusstechnik", 32: "Stellungsspiel", 33: "Technik",
    34: "Torriecher", 35: "Übersicht", 36: "Volleys", 37: "Zweikampf",
}

# Names as shown in the in-game profile (DB columns: chopenminded, chperfection, chsocialising,
# chteamplayer, chconfidence, chsincerity)
CHARACTER = ["Aufgeschlossenheit", "Perfektionismus", "Geselligkeit", "Verträglichkeit",
             "Selbstsicherheit", "Verhandlungen"]


def jd_to_date(jd: int):
    return datetime.date.fromordinal(jd - 1721425) if jd > 1721425 else None


def load(path: str) -> bytes:
    raw = open(path, "rb").read()
    zpos = raw.find(b"\x28\xb5\x2f\xfd")  # zstd magic, at 340 in all saves seen so far
    return zstandard.ZstdDecompressor().decompressobj().decompress(raw[zpos:])


def read_pool(d: bytes, start: int) -> list[str]:
    """String pool: sequence of [u64 len][utf-8 bytes]."""
    out, p = [], start
    while p + 8 <= len(d):
        n = struct.unpack_from("<Q", d, p)[0]
        if n > 100:
            break
        try:
            s = d[p + 8:p + 8 + n].decode("utf-8")
        except UnicodeDecodeError:
            break
        if any(ord(c) < 32 for c in s):
            break
        out.append(s)
        p += 8 + n
    return out


class Player:
    """Field offsets relative to record start (u64 id at +0)."""

    def __init__(self, rec: bytes, first: list[str], last: list[str]):
        self.rec = rec
        self.bits = int.from_bytes(rec, "little")
        self.id = struct.unpack_from("<Q", rec, 0)[0]
        fi, li = self.f(8, 0, 18), self.f(8, 18, 18)  # direct indexes into the name pools
        self.firstname = first[fi] if 0 <= fi < len(first) else "?"
        self.lastname = last[li] if 0 <= li < len(last) else "?"
        self.birth = jd_to_date(struct.unpack_from("<I", rec, 28)[0])
        self.height = rec[40]
        # verified against in-game squad list + profile (live memory, 19 players)
        self.level = self.f(32, 0, 5)          # Stufe 1..20
        self.form = self.f(32, 5, 4)           # Form 0..10
        self.max_level = self.f(33, 5, 5)      # höchster Karrierewert
        self.condition = rec[41]               # Kondition 0..100
        self.fatigue = rec[50]                 # Frische = 100 - fatigue
        self.level_progress = struct.unpack_from("<H", rec, 118)[0]  # Fortschritt (1 sample)
        self.team_strength_rank = self.f(160, 3, 5)  # rank inside own team (1 = strongest)
        self.talent = self.f(34, 6, 4)
        self.foot = self.f(35, 2, 4)
        self.swag = self.f(33, 1, 4)
        self.mainpos = self.f(52, 0, 4)
        self.secpos = [self.f(52, 4, 4), self.f(53, 0, 4), self.f(53, 4, 4)]
        self.nationality = rec[56]
        self.character = [self.f(80, 3 * i, 3) for i in range(6)]
        self.flexibility = self.f(92, 3, 3)
        self.flexibility_mind = self.f(92, 6, 3)
        self.experience = self.f(93, 1, 3)
        self.hardness = self.f(93, 4, 4)
        # 37 skills, 3 bit each (0..4 == -2..+2), 8 per 32-bit word starting at byte 60
        self.skills = {}
        for s in range(1, 38):
            bit = 60 * 8 + 32 * (s // 8) + 3 * (s % 8)
            self.skills[s] = ((self.bits >> bit) & 7) - 2
        self.own_club_marker = rec[36]  # != 0xFF for players of the manager's club (meaning TBD)

    def f(self, byte: int, bit: int, width: int) -> int:
        return (self.bits >> (byte * 8 + bit)) & ((1 << width) - 1)

    @property
    def name(self):
        return f"{self.firstname} {self.lastname}"

    @property
    def freshness(self):
        return 100 - self.fatigue

    @property
    def fitness(self):
        """'Fit.' column in the squad screen = Kondition x Frische."""
        return self.condition * self.freshness // 100


def find_player_block(d: bytes) -> tuple[int, int]:
    """Locate [u64 count][count * 353-byte records] by scanning for the record signature."""
    import re
    # candidate counts: u64 with upper 5 bytes zero
    for m in re.finditer(rb"[\x00-\xff]{3}\x00\x00\x00\x00\x00", d[:64 * 2**20]):
        p = m.start()
        n = struct.unpack_from("<Q", d, p)[0]
        if not 10_000 < n < 1_000_000:
            continue
        r = p + 8
        if all(2_400_000 < struct.unpack_from("<I", d, r + k * RECORD_SIZE + 28)[0] < 2_470_000
               for k in range(20)):
            return r, n
    raise ValueError("player block not found")


def find_name_pools(d: bytes, block_end: int) -> tuple[list[str], list[str]]:
    """Firstname pool is followed directly by the lastname pool (each with u64 count prefix)."""
    p = block_end
    while True:
        n = struct.unpack_from("<Q", d, p)[0]
        if 1000 < n < 500_000:
            pool = read_pool(d, p + 8)
            if len(pool) >= n - 1:
                end = p + 8 + sum(8 + len(s.encode()) for s in pool)
                n2 = struct.unpack_from("<Q", d, end)[0]
                pool2 = read_pool(d, end + 8)
                if len(pool2) >= n2 - 1 and n2 > 1000:
                    return pool, pool2
        p += 1


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    d = load(sys.argv[1])
    start, n = find_player_block(d)
    first, last = find_name_pools(d, start + n * RECORD_SIZE)
    players = {}
    for k in range(n):
        p = Player(d[start + k * RECORD_SIZE:start + (k + 1) * RECORD_SIZE], first, last)
        players[p.id] = p
    print(f"{n} players, {len(first)} first names, {len(last)} last names")
    if len(sys.argv) > 2:  # explicit squad: comma separated player IDs
        own = [players[int(x)] for x in sys.argv[2].split(",")]
    else:
        own = [p for p in players.values() if p.own_club_marker != 0xFF]
        print(f"{len(own)} records with own-club marker (squad detection still open)")
    for p in sorted(own, key=lambda x: x.mainpos):
        sk = ", ".join(f"{SKILLS[s]} {'+' * v if v > 0 else '-' * -v}" for s, v in p.skills.items() if v)
        print(f"{p.id:7d} {p.name:26s} {p.birth} {POSITIONS[p.mainpos]:>3s}/{'/'.join(POSITIONS[x] for x in p.secpos if x)}"
              f" tal={p.talent} char={p.character}")
        print(f"         Stufe {p.level} (max {p.max_level})  Form {p.form}  Kondition {p.condition}"
              f"  Frische {p.freshness}  Fit {p.fitness}  Fortschritt {p.level_progress}")
        print(f"         {sk}")


if __name__ == "__main__":
    main()
