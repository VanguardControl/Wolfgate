"""Builds the raw grid for The Last Light (Resources/Maps/_WG/MoyoOutpost/last_light.yml).

Lays the ring, the habitat and the walkway from the floor plan Kiki approved (plan v3), then writes a format 6 map:
tiles, walls, doors, docking locks, lights and furniture. Run it, then let LastLightTest's atmos pass (see the module
README) fill the air and re-save the file through the engine.

    python3 Tools/_WG/MoyoOutpost/build_last_light.py
"""
import base64, math, random, struct, sys
from pathlib import Path

OUT = Path(__file__).resolve().parents[3] / "Resources/Maps/_WG/MoyoOutpost/last_light.yml"
W = H = 47
OX, OY = 8, 13                      # habitat origin in grid cells
CX, CY = OX + 15.5, OY + 10.5        # ring centre (cell centres are +0.5)
R_IN, R_OUT = 17.5, 20.7
rnd = random.Random(1083)

grid = [[" "] * W for _ in range(H)]
floor = {}


def dist(x, y):
    return math.hypot(x + 0.5 - CX, y + 0.5 - CY)


# Ring corridor and its walls.
for y in range(H):
    for x in range(W):
        if R_IN < dist(x, y) <= R_OUT:
            grid[y][x] = "."
            floor[(x, y)] = "WGMoyoDeckNavy"
ringwall = set()
for y in range(H):
    for x in range(W):
        if grid[y][x] != " ":
            continue
        if any(0 <= x + dx < W and 0 <= y + dy < H and (x + dx, y + dy) in floor
               for dx in (-1, 0, 1) for dy in (-1, 0, 1)):
            grid[y][x] = "#"
            ringwall.add((x, y))


def S(x, y, c, fl=None):
    grid[y + OY][x + OX] = c
    if fl:
        floor[(x + OX, y + OY)] = fl


# Habitat rooms (habitat cells): name, x0, y0, x1, y1, wall, floor.
ROOMS = [("rest", 10, 14, 19, 20, "C", "WGMoyoDeckCommoner"), ("med", 4, 14, 10, 20, "#", "WGMoyoDeckNavy"),
         ("util", 19, 14, 24, 20, "#", "WGMoyoDeckNavyWorn"), ("booth", 8, 2, 14, 5, "#", "WGMoyoDeckNavy"),
         ("hall", 4, 5, 19, 14, "#", "WGMoyoDeckNavy"), ("outfit", 19, 5, 26, 14, "#", "WGMoyoDeckNavy"),
         ("archive", 14, 0, 21, 5, "R", "WGMoyoPaleRoyal")]
for _, x0, y0, x1, y1, c, fl in ROOMS:
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            if x in (x0, x1) or y in (y0, y1):
                S(x, y, c)
            else:
                S(x, y, ".", fl)
for x in range(9, 14):                 # the Keeper's counter line
    S(x, 5, ".", "WGMoyoDeckNavy")

# Walkway: habitat rows 9-11, walls on 8 and 12, a lens door through the ring's inner wall.
for side in (-1, 1):
    x = 3 if side < 0 else 27
    while (x + OX, OY + 10) not in ringwall:
        for y in (9, 10, 11):
            S(x, y, ".", "WGMoyoDeckNavy")
        for y in (8, 12):
            if grid[y + OY][x + OX] == " " or (x + OX, y + OY) in ringwall:
                S(x, y, "#")
        x += side
    S(x, 10, "D", "WGMoyoDeckNavy")
    x += side
    while (x + OX, OY + 10) in ringwall:
        S(x, 10, ".", "WGMoyoDeckNavy")
        for y in (9, 11):
            if grid[y + OY][x + OX] == ".":
                S(x, y, "#")
        x += side

for x, y, c in [(4, 10, "D"), (17, 5, "E"), (19, 10, "D"), (26, 10, "D"), (7, 14, "D"), (14, 14, "F"), (21, 14, "D"),
                (5, 5, "v"), (6, 5, "v"), (17, 0, "w"), (18, 0, "w"), (26, 6, "v"), (26, 7, "v"), (26, 13, "v"),
                (6, 20, "v"), (7, 20, "v"), (8, 20, "v"), (13, 20, "p"), (14, 20, "p"), (15, 20, "p"), (16, 20, "p")]:
    S(x, y, c)
    if c in "DEF":
        floor[(x + OX, y + OY)] = "WGMoyoPaleRoyal" if c == "E" else "WGMoyoDeckNavy"

# Docking locks on the outer wall: (lock cell, filler cell, facing).
outer = [p for p in ringwall if dist(*p) > R_OUT - 0.5]
top, bot = min(y for _, y in outer), max(y for _, y in outer)
lef, rig = min(x for x, _ in outer), max(x for x, _ in outer)
c = OX + 15
DOCKS = [((c - 3, top), (c - 4, top), "N"), ((c + 4, top), (c + 3, top), "N"),
         ((c - 4, bot), (c - 3, bot), "S"), ((c + 3, bot), (c + 4, bot), "S"),
         ((lef, OY + 9), (lef, OY + 10), "W"), ((rig, OY + 10), (rig, OY + 9), "E")]
for a, b, _ in DOCKS:
    for x, y in (a, b):
        assert grid[y][x] == "#", f"dock cell {x},{y} is not hull"
        grid[y][x] = "L"
        floor[(x, y)] = "WGMoyoDeckNavy"

# Facing -> rotation in radians (an entity faces south at 0).
ROT = {"S": 0.0, "E": math.pi / 2, "N": math.pi, "W": -math.pi / 2}
ents = []  # (proto, cell x, cell y, rotation)


def E(proto, x, y, rot=0.0, hab=True):
    ents.append((proto, x + OX if hab else x, y + OY if hab else y, rot))


WALLS = {"#": "WGMoyoHullNavy", "R": "WGMoyoHullRoyal", "C": "WGMoyoHullCommoner", "v": "WGMoyoViewportNavy",
         "w": "WGMoyoViewportRoyal", "p": "WGMoyoViewportCommoner"}
DOORS = {"D": "WGMoyoLensDoorNavy", "E": "WGMoyoLensDoorRoyal", "F": "WGMoyoLensDoorCommoner"}


def wallish(x, y):
    return 0 <= x < W and 0 <= y < H and grid[y][x] in "#RCvwpLDEF"


for y in range(H):
    for x in range(W):
        ch = grid[y][x]
        if ch in WALLS:
            E(WALLS[ch], x, y, hab=False)
        elif ch in DOORS:
            # A door in a north-south wall turns to face east.
            rot = ROT["E"] if wallish(x, y - 1) and wallish(x, y + 1) else 0.0
            E(DOORS[ch], x, y, rot, hab=False)
for a, b, face in DOCKS:
    E("WGMoyoDockingLockNavy", a[0], a[1], ROT[face], hab=False)
    E("WGMoyoDockingLockFiller", b[0], b[1], ROT[face], hab=False)

# Wall lights stand on the floor cell south of the wall they light from.
for x, y in [(7, 5), (15, 5), (20, 5), (22, 5), (25, 5), (11, 2), (5, 14), (9, 14), (17, 14), (23, 14)]:
    E("WGMoyoWallLightViolet" if (y == 14 and 10 < x < 19) else "WGMoyoWallLightCyan", x, y + 1)
for proto, x, y in [("WGMoyoPlaqueStoreCyan", 24, 5), ("WGMoyoPlaqueWaterCyan", 8, 14), ("WGMoyoPlaqueRestViolet", 12, 14)]:
    E(proto, x, y)

# Keeper's booth and counter (the Keeper stands at 11,4; the barter tile is 11,6).
for x in range(9, 14):
    E("WGMoyoTableLong", x, 5)
E("WGMoyoTank", 9, 3)
E("WGMoyoContainer", 13, 3)
# Archive (royal): lamps and seats; the lore thread's shelves, terminal and lectern go at 15-16,1 / 19-20,1 / 20,3 / 17,2.
E("WGMoyoOrbLampCyan", 17, 1)
E("WGMoyoOrbLampCyan", 18, 1)
E("WGMoyoSeat", 15, 3, ROT["E"])
E("WGMoyoSeat", 15, 4, ROT["E"])
E("WGMoyoKelp4", 20, 1)
# Hall.
for tx in (7, 15):
    E("WGMoyoTableRound", tx, 12)
    E("WGMoyoSeat", tx - 1, 12, ROT["E"])
    E("WGMoyoSeat", tx + 1, 12, ROT["W"])
for proto, x, y in [("WGMoyoKelp1", 5, 6), ("WGMoyoKelp3", 18, 13), ("WGMoyoKelp2", 5, 13), ("WGMoyoKelp4", 18, 6)]:
    E(proto, x, y)
# The station's name plaque on the walkway wall at each entrance to the habitat.
for x in (3, 27):
    assert grid[OY + 8][OX + x] == "#"
    E("WGMoyoOutpostNamePlaque", x, 8)
# Ghost and admin warp, named after the grid when the POI spawns.
assert grid[OY + 9][OX + 11] == "."
E("WarpPoint", 11, 9)
# Outfitter.
E("WGVendingMachineMoyoOutpost", 22, 6)
for x in (20, 21, 24, 25):
    E("WGMoyoContainer", x, 6)
for x in range(21, 25):
    E("WGMoyoTableLong", x, 8)
for proto, x in [("WGMoyoOutpostArmourStandHeavy", 22), ("WGMoyoOutpostArmourStandScout", 23),
                 ("WGMoyoOutpostArmourStandHardsuit", 24), ("WGMoyoOutpostArmourStandFormal", 25)]:
    E(proto, x, 13)
# Medical nook.
E("WGMoyoTank", 5, 15)
E("WGMoyoConsole", 6, 15)
E("WGMoyoContainer", 8, 15)
E("WGMoyoContainer", 9, 15)
E("WGMoyoRestPod", 9, 18)
E("WGMoyoSeat", 5, 18)
# Rest quarters.
for x, y in [(11, 15), (11, 17), (18, 15), (18, 17)]:
    E("WGMoyoRestPod", x, y)
E("WGMoyoTableRound", 14, 17)
E("WGMoyoSeat", 13, 17, ROT["E"])
E("WGMoyoSeat", 15, 17, ROT["W"])
E("WGMoyoOrbLampViolet", 16, 15)
E("WGMoyoKelp2", 13, 15)
# Utility.
E("WGMoyoOutpostGenerator", 20, 15)
E("WGMoyoPump", 22, 15)
E("WGMoyoTank", 23, 15)
E("WGMoyoContainer", 20, 18)
E("WGMoyoConsole", 23, 18)
# Ring lamps at the diagonals and the north and south, clear of the docks and the walkway.
for a in range(45, 360, 45):
    if a == 180:
        continue
    x = int(CX + 19.0 * math.cos(math.radians(a)))
    y = int(CY + 19.0 * math.sin(math.radians(a)))
    if (x, y) in floor and grid[y][x] == ".":
        E("WGMoyoOrbLampCyan", x, y, hab=False)
# Glow path down the walkway, dock to dock.
row = OY + 10
for x in range(W):
    if (x, row) in floor and grid[row][x] in ".DL" and grid[row][x] != "L":
        E("WGMoyoGlowPathCyan", x, row, hab=False)
# Grates down the middle of the hall and the walkway.
for x in range(W):
    if (x, row) in floor and grid[row][x] == "." and not (OX + 19 <= x <= OX + 26):
        floor[(x, row)] = "WGMoyoGrateChannel"

# Tiles under walls and doors: the footing under hull, deck under doors.
for y in range(H):
    for x in range(W):
        if grid[y][x] in WALLS and (x, y) not in floor:
            floor[(x, y)] = "WGMoyoFooting"

# Cells to world tiles: x right, y up, the habitat roughly centred on the origin.
def world(x, y):
    return x - 23, 23 - y


VARIANTS = {"WGMoyoDeckNavy": 4, "WGMoyoDeckNavyWorn": 4, "WGMoyoDeckCommoner": 4, "WGMoyoPaleRoyal": 4}
tilemap = {"Space": 0}
for t in sorted(set(floor.values())):
    tilemap[t] = len(tilemap)
chunks = {}
for (x, y), t in floor.items():
    wx, wy = world(x, y)
    key = (wx // 16, wy // 16)
    chunks.setdefault(key, {})[(wx % 16, wy % 16)] = (tilemap[t], rnd.randrange(VARIANTS.get(t, 1)))

L = ["meta:", "  format: 6", "  postmapinit: false", "tilemap:"]
L += [f"  {i}: {n}" for n, i in tilemap.items()]
L += ["entities:", "- proto: ''", "  entities:", "  - uid: 1", "    components:", "    - type: MetaData",
      "      name: The Last Light", "    - type: Transform", "      parent: invalid", "    - type: MapGrid", "      chunks:"]
for (cx, cy) in sorted(chunks):
    data = bytearray()
    for ty in range(16):
        for tx in range(16):
            tid, var = chunks[(cx, cy)].get((tx, ty), (0, 0))
            data += struct.pack("<iBBB", tid, 0, var, 0)
    L += [f"        {cx},{cy}:", f"          ind: {cx},{cy}", f"          tiles: {base64.b64encode(bytes(data)).decode()}",
          "          version: 7"]
L += ["    - type: Broadphase", "    - type: Physics", "      bodyStatus: InAir", "      angularDamping: 0.05",
      "      linearDamping: 0.05", "      fixedRotation: false", "      bodyType: Dynamic", "    - type: Fixtures",
      "      fixtures: {}", "    - type: OccluderTree", "    - type: SpreaderGrid", "    - type: Shuttle",
      "    - type: GridPathfinding", "    - type: Gravity", "      gravityShakeSound: !type:SoundPathSpecifier",
      "        path: /Audio/Effects/alert.ogg", "    - type: DecalGrid", "      chunkCollection:", "        version: 2",
      "        nodes:", "        - node:", "            color: '#FFFFFFFF'", "            id: WGMoyoDecalMarkLens",
      "          decals:"]
bx, by = world(11 + OX, 6 + OY)
L += [f"            0: {bx},{by}", "    - type: GridAtmosphere", "      version: 2", "      data:", "        chunkSize: 4",
      "    - type: GasTileOverlay", "    - type: RadiationGridResistance"]
uid = 2
by_proto = {}
for proto, x, y, rot in ents:
    by_proto.setdefault(proto, []).append((x, y, rot))
for proto in sorted(by_proto):
    L += [f"- proto: {proto}", "  entities:"]
    for x, y, rot in sorted(by_proto[proto], key=lambda e: (e[1], e[0])):
        wx, wy = world(x, y)
        L += [f"  - uid: {uid}", "    components:", "    - type: Transform"]
        if rot:
            L.append(f"      rot: {rot!r} rad")
        L += [f"      pos: {wx + 0.5},{wy + 0.5}", "      parent: 1"]
        uid += 1
OUT.parent.mkdir(parents=True, exist_ok=True)
OUT.write_text("\n".join(L) + "\n")
print(f"{OUT}: {len(floor)} tiles, {uid - 2} entities")
