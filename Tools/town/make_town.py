"""Builds Assets/_TTBT/Levels/town.json (Chapter 1 area) and renders a preview PNG with the real sprites,
using the same projection and draw order as the game (Iso.CellToWorld / Iso.Order)."""
import json, sys, os
from PIL import Image

PROJ = "D:/Game Development/TinyTownBigTrouble/Assets/_TTBT"
OUT_JSON = PROJ + "/Levels/town.json"
OUT_PNG = sys.argv[1] if len(sys.argv) > 1 else "town_preview.png"

H, W = 24, 34
g = [['g'] * W for _ in range(H)]

def put(r, c, ch):
    if 0 <= r < H and 0 <= c < W: g[r][c] = ch

def hline(r, c0, c1, ch):
    for c in range(c0, c1 + 1): put(r, c, ch)

def vline(c, r0, r1, ch):
    for r in range(r0, r1 + 1): put(r, c, ch)

levels = {l["id"]: l for l in json.load(open(PROJ + "/Levels/levels.json", encoding="utf8"))}
sites = [
    {"id": "T1", "origin": [2, 2], "park": [8, 6], "chapter": 1},
    {"id": "T2", "origin": [2, 13], "park": [8, 17], "chapter": 1},
    {"id": "T3", "origin": [2, 24], "park": [8, 28], "chapter": 1},
]
# houses behind the districts (rows 0-1) and down the west edge
for c in range(0, W): put(1, c, 'h' if c % 3 else 'm')
for c in range(0, 8): put(0, c, 'm' if c % 4 == 1 else 'h')
for r in range(2, 8): put(r, 0, 'h' if r % 3 else 'm')
# river from the north-east edge, along row 0, down into T1's inlet (T1 local (1,6),(2,6) = town (3,8),(4,8))
hline(0, 8, W - 1, 'w'); vline(8, 0, 2, 'w')
# streets: main street under the districts, two cross streets between them, two streets through the blocks
hline(8, 0, W - 1, 's'); vline(12, 1, 22, 's'); vline(23, 1, 22, 's'); hline(15, 0, W - 1, 's'); hline(22, 0, W - 1, 's')
# house blocks south of the main street
for r in (10, 11, 13, 14, 16, 17, 19, 20):
    for c in range(0, W):
        if g[r][c] == 'g': put(r, c, 'm' if (r * 7 + c * 3) % 5 == 0 else 'h')
# depot yard on the main street, east end
for rc in [(9, 30), (9, 31), (10, 30), (10, 31), (11, 30), (11, 31)]: put(*rc, 'g')
put(9, 30, 'D'); put(9, 31, 'c'); put(10, 30, 'c'); put(10, 31, 'c')
# a small hill and rock by the depot, behind nothing playable
put(12, 33, '1'); put(13, 33, '1'); put(14, 33, '2'); put(14, 32, '1'); put(18, 33, 'r')
# storm debris on the open grass rows
for rc in [(9, 3), (9, 20), (12, 7), (12, 26), (18, 4), (18, 15), (21, 9), (21, 29), (23, 18), (7, 33)]:
    if g[rc[0]][rc[1]] == 'g': put(*rc, 'd')
rows = [''.join(r) for r in g]
town = {"version": 1, "size": [H, W], "rows": rows, "depot": [9, 30], "sites": sites,
        "legend": "g grass, 1-3 grass hill, s street, w river, r rock, h house, m shop, d debris, c crates, D depot"}
with open(OUT_JSON, "w", encoding="utf8") as f:
    f.write("{\n")
    f.write('  "version": 1,\n  "legend": "%s",\n' % town["legend"])
    f.write('  "depot": [9, 30],\n')
    f.write('  "sites": [\n' + ",\n".join("    " + json.dumps(s) for s in sites) + "\n  ],\n")
    f.write('  "rows": [\n' + ",\n".join('    "%s"' % r for r in rows) + "\n  ]\n}\n")

# ------------- preview render -------------
man = json.load(open(PROJ + "/Art/Sprites/sprites_manifest.json"))
cache = {}
def spr(key):
    if key not in cache: cache[key] = Image.open(PROJ + "/Art/Sprites/" + key + ".png").convert("RGBA")
    return cache[key]

def order(r, c, layer): return ((r + c) * 128 + r) * 20 + layer
def world(r, c, h): return ((c - r) * 0.5, -(c + r) * 0.25 + h * 0.125)

draws = []  # (order, key, wx, wy)
def add(r, c, layer, key, h=0): draws.append((order(r, c, layer), key, *world(r, c, h)))
def variant(r, c): return ((r * 64 + c) * 2654435761 % (2 ** 32)) % 3

site_cells = {}
for s in sites:
    L = levels[s["id"]]; orow, ocol = s["origin"]
    for lr in range(1, len(L["rows"]) - 1):
        for lc in range(1, len(L["rows"][0]) - 1):
            site_cells[(orow + lr, ocol + lc)] = (L, lr, lc)

def is_street(r, c): return 0 <= r < H and 0 <= c < W and rows[r][c] == 's' and (r, c) not in site_cells
for r in range(H):
    for c in range(W):
        if (r, c) in site_cells:
            L, lr, lc = site_cells[(r, c)]; ch = L["rows"][lr][lc]
            if ch == '~': add(r, c, 0, f"Terrain/river_v{variant(r, c)}")
            elif ch == '#': add(r, c, 0, "Terrain/rock_h1")
            elif ch.isdigit(): add(r, c, 0, f"Terrain/land_h{min(3, int(ch))}_v{variant(r, c)}")
            else:
                add(r, c, 0, f"Terrain/land_h0_v{variant(r, c)}")
                b = {'H': 'home', 'M': 'market', 'C': 'clinic', 'L': 'mill'}.get(ch)
                if ch == 'R': add(r, c, 10, "Buildings/reservoir")
                elif ch == 'G': add(r, c, 10, "Buildings/generator")
                elif b: add(r, c, 10, f"Buildings/{b}_storm")
            continue
        ch = rows[r][c]
        if ch == 'w': add(r, c, 0, f"Terrain/river_v{variant(r, c)}"); continue
        if ch == 'r': add(r, c, 0, "Terrain/rock_h1"); continue
        h = int(ch) if ch.isdigit() else 0
        add(r, c, 0, f"Terrain/land_h{h}_v{variant(r, c)}")
        if ch == 's':
            m = ''.join(d for d, (dr, dc) in zip("NESW", [(-1, 0), (0, 1), (1, 0), (0, -1)]) if is_street(r + dr, c + dc))
            add(r, c, 2, "Pieces/Road/road_" + (m or "none"))
        elif ch in 'hm': add(r, c, 10, "Buildings/home_storm" if ch == 'h' else "Buildings/market_storm")
        elif ch == 'D': add(r, c, 10, "Buildings/mill_storm")
        elif ch == 'c': add(r, c, 9, f"Props/crate_wood_{(r + c) % 6}")
        elif ch == 'd': add(r, c, 9, "Props/debris_branch")

PPU = 256; SCALE = 0.25
xs = [d[2] for d in draws]; ys = [d[3] for d in draws]
minx, maxx, miny, maxy = min(xs) - 1, max(xs) + 1, min(ys) - 1, max(ys) + 2
img = Image.new("RGBA", (int((maxx - minx) * PPU * SCALE), int((maxy - miny) * PPU * SCALE)), (46, 54, 60, 255))
for o, key, wx, wy in sorted(draws):
    im = spr(key); pv = man[key]["pivot"]
    w, h = int(im.width * SCALE), int(im.height * SCALE); sm = im.resize((w, h), Image.LANCZOS)
    px = (wx - minx) * PPU * SCALE - pv[0] * w; py = (maxy - wy) * PPU * SCALE - (1 - pv[1]) * h
    img.alpha_composite(sm, (int(px), int(py)))
img.convert("RGB").save(OUT_PNG)
print("rows", H, "x", W, "draws", len(draws), "->", OUT_PNG, img.size)
for r in rows: print(r)
