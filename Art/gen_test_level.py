# The one big test level: writes ../Content/Levels/test_level.json.
#   "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" gen_test_level.py ../Content/Levels/test_level.json
# (any Python 3 works). Every mechanic in one place, each piece labelled with its size so you can feel what reaches.
#
#   Middle   the old Test Ruins, unchanged (spawn, stepped cliff, ledge wall, floating platforms, pillar, arch):
#            the movement and camera scenarios run here.
#   East     measuring range: gap lanes 1-8 m, walls 0.5-2 m to vault or jump onto, climbable walls 1.5-4 m to grab.
#   North    climbing course: lip wall (hops, side leaps), overhanging ledge, pipe, ladder, back leap, swing bar, rope,
#            crumbling ledges, and a stair with broken flights.
#   West     combat range: a walled arena (guards see 90 m, so nothing in it can see out) with three guards and cover.
#   South    water and physics: a deep pool, a camp of crates and barrels to shove, a foliage patch, glints, a log to
#            vault, and a tower with a "Hold F to look" spot.
import json, math, random, sys

rng = random.Random(1234)
R = lambda v: round(v, 2)

boxes, decor = [], []
sections = {}   # box index -> a comment line written above it in the level file

def section(title):
    sections[len(boxes)] = title

def box(x0, x1, y0, y1, z0, z1, color, tag, **extra):
    """A box from its min/max corners (easier to lay out than center + size)."""
    b = {"position": [R((x0 + x1) / 2), R((y0 + y1) / 2), R((z0 + z1) / 2)],
         "size": [R(x1 - x0), R(y1 - y0), R(z1 - z0)], "color": color, "tag": tag}
    b.update(extra)
    boxes.append(b)
    return b

def zone(x0, x1, z0, z1, say, tag, y0=0.0, y1=3.0, **extra):
    """An invisible label: walking in shows the subtitle (every time)."""
    return box(x0, x1, y0, y1, z0, z1, "#E0C040", tag, hidden=True, solid=False, say=say, once=False, **extra)

def stripe(x0, x1, z0, z1, color="#F2F2F2"):
    """A painted mark on the ground (scenery, no collision)."""
    decor.append({"shape": "box", "position": [R((x0 + x1) / 2), 0.01, R((z0 + z1) / 2)],
                  "size": [R(x1 - x0), 0.02, R(z1 - z0)], "color": color})

GROUND, STONE, DARK, CLIMB, LEDGE = "#6E8B4E", "#A89F91", "#8A7F70", "#B5A383", "#C2B59B"

# ============================================================ ground (with the pool cut out of it)
POOL = (-20, 20, 70, 100)   # x0 x1 z0 z1
section("Ground")
box(-160, 160, -1, 0, -160, POOL[2], GROUND, "ground")
box(-160, 160, -1, 0, POOL[3], 160, GROUND, "ground")
box(-160, POOL[0], -1, 0, POOL[2], POOL[3], GROUND, "ground")
box(POOL[1], 160, -1, 0, POOL[2], POOL[3], GROUND, "ground")
box(POOL[0], POOL[1], -5, -4, POOL[2], POOL[3], "#5A6B70", "pool-floor")

# ============================================================ middle: the old Test Ruins, exactly as they were
section("Middle: the old Test Ruins (stepped cliff, ledge wall, floating platforms, pillar, arch)")
box(3, 5, 0, 0.8, 3, 5, STONE, "step")
box(-3, 3, 0, 2.5, -5, -3, "#B5A383", "cliff-1", climbable=True)
box(-3, 3, 0, 5, -7, -5, "#A8977A", "cliff-2", climbable=True)
box(-3, 3, 0, 7.5, -9, -7, "#9B8B70", "cliff-3", climbable=True)
box(8, 16, 0, 9.4, -6.5, -5.5, "#8E8478", "ledge-wall-top", climbable=True)
for i, y in enumerate((2.1, 3.9, 5.7, 7.5)):
    box(10.5, 13.5, y - 0.1, y + 0.1, -5.5, -5.1, LEDGE, f"ledge-{i + 1}", climbable=True)
for i, (x, y, z) in enumerate(((-6, 0.8, 2), (-9.5, 1.6, 0), (-13, 2.4, -2), (-16.5, 3.2, -4))):
    box(x - 1.25, x + 1.25, y - 0.2, y + 0.2, z - 1.25, z + 1.25, "#7D9AAA", f"platform-{i + 1}", climbable=True)
box(5.25, 6.75, 0, 1.2, 5.25, 6.75, STONE, "pillar-step")
box(7.25, 8.75, 0, 4, 5.25, 6.75, "#9E8F7A", "pillar", climbable=True)
box(-6.5, -5.5, 0, 3, 12, 16, DARK, "arch-left")
box(-2.5, -1.5, 0, 3, 12, 16, DARK, "arch-right")
box(-6.5, -1.5, 3, 3.5, 12, 16, "#7A705F", "arch-roof", climbable=True)
# The hub's treasure: glints like the jungle level's (a golden glow on the surface; press E), set down on whatever
# stands below each spot (see hub_glints below). They were floating gold balls.
hub_treasure = [[4, 1.6, 4], [0, 8.3, -8], [12, 10.2, -6], [-16.5, 4.2, -4], [8, 4.9, 6], [-4, 1, 14]]

section("Signposts pointing at each zone")
# Signposts: a tall coloured post at the edge of the middle pointing at each zone.
for (x, z, color, say, tag) in ((40, 0, "#D98C3A", "East. The measuring range. Gaps, walls and grabs, each with its size.", "sign-east"),
                                (0, -40, "#4F8FC0", "North. The climbing course. Ledges, pipes, ladders, a bar, a rope.", "sign-north"),
                                (-40, 0, "#B04A3A", "West. The combat range. Three guards behind cover.", "sign-west"),
                                (0, 40, "#3FA0A0", "South. Water and physics. Pool, props, foliage, a log, a lookout.", "sign-south")):
    box(x - 0.4, x + 0.4, 0, 6, z - 0.4, z + 0.4, color, tag)
    zone(x - 4, x + 4, z - 4, z + 4, say, tag + "-say")

# ============================================================ east: measuring range
section("East: measuring range")
# Gap lanes: a 16 m run-up (0.4 m high, so a miss only drops you 0.4 m), the gap, a landing block. Lines every metre.
for i, g in enumerate((1, 2, 3, 4, 5, 6, 7, 8)):
    z0 = -26 + i * 6
    box(50, 66, 0, 0.4, z0, z0 + 4, STONE, f"gap{g}-runup")
    box(66 + g, 72 + g, 0, 0.4, z0, z0 + 4, "#C9C0B0", f"gap{g}-landing")
    for k in range(1, g):
        stripe(66 + k - 0.03, 66 + k + 0.03, z0, z0 + 4)
    stripe(66, 66 + g, z0 - 0.1, z0, "#D04040")
    zone(58, 66, z0, z0 + 4, f"Gap {g} m. A jogging jump reaches about 3.7 m, a sprinting jump about 6.4 m.", f"gap{g}-say", y0=0.4, y1=3.4)

# Plain walls (not climbable): what you can vault, mantle or jump up onto.
for i, h in enumerate((0.5, 0.75, 1.0, 1.15, 1.25, 1.5, 1.75, 2.0)):
    x0 = 50 + i * 6
    box(x0, x0 + 3, 0, h, 28, 31, STONE, f"wall-{h}")
    zone(x0, x0 + 3, 31, 34, f"Wall {h} m. Run into it up to 0.9 m to climb onto it; press jump at it up to 1.57 m.", f"wall-{h}-say")

# Climbable walls: what a jump can grab.
for i, h in enumerate((1.5, 2.0, 2.5, 2.75, 3.0, 3.25, 3.5, 4.0)):
    x0 = 50 + i * 6
    box(x0, x0 + 3, 0, h - 0.2, 44, 47, CLIMB, f"climb-{h}")                       # a plain wall with a thin climbable cap:
    box(x0, x0 + 3, h - 0.2, h, 44, 47, LEDGE, f"climb-{h}-cap", climbable=True)  # caps that thin grow no extra lips, so h is exact
    zone(x0, x0 + 3, 47, 50, f"Climbable wall {h} m. Jump at it to grab the top.", f"climb-{h}-say")

# ============================================================ north: climbing course (wall faces at z -70)
section("North: climbing course")
# The lip wall: a column of ledges to hop up, and a row of ledges with widening gaps to leap across.
box(-30, 0, 0, 12, -72, -70, "#8E8478", "lip-wall")   # not climbable itself: a climbable wall this tall grows a lip every 1.5 m
for i, y in enumerate((2.1, 3.9, 5.7, 7.5, 9.3)):
    box(-27.5, -24.5, y - 0.1, y + 0.1, -70, -69.6, LEDGE, f"hop-ledge-{i + 1}", climbable=True)
zone(-28, -24, -69.6, -66, "Ledge column. Hang and press jump to hop to the ledge above (1.8 m apart).", "hop-say")
x = -22.0
for gap in (None, 1.5, 2.0, 2.5, 3.0):
    if gap:
        zone(x, x + gap, -69.6, -66, f"Side leap across a {gap} m gap. Hang, then jump with A or D.", f"leap-{gap}-say")
        x += gap
    box(x, x + 2, 2.0, 2.2, -70, -69.6, LEDGE, "leap-ledge", climbable=True)
    x += 2

# Overhanging ledge: a band sticking 0.4 m out over a 3 m wall. Stood against the wall, a standing jump catches it.
box(6, 12, 0, 3.0, -72, -70, DARK, "overhang-wall")
box(6, 12, 2.8, 3.0, -70, -69.6, "#B5523F", "overhang-band", climbable=True)
zone(6, 12, -69.6, -66, "Overhanging ledge, 3 m up. Stand against the wall and jump.", "overhang-say")

# Pipe and ladder, each up a block to its top.
box(16, 20, 0, 7, -74, -70, "#9B8B70", "pipe-block", climbable=True)
box(17.91, 18.09, 0.2, 6.8, -69.79, -69.61, "#5C5446", "pipe", style="pipe", solid=False, blocksCamera=False)
zone(16, 20, -69.6, -66, "Pipe. Jump onto it, W/S to climb, Space alone hops up it.", "pipe-say")
box(24, 28, 0, 6, -74, -70, "#9B8B70", "ladder-block", climbable=True)
box(25.7, 26.3, 0, 6, -70, -69.88, "#9AA0A6", "ladder", style="ladder", solid=False, blocksCamera=False)
zone(24, 28, -69.6, -66, "Ladder. Walk into it, W/S to climb.", "ladder-say")

# Back leap: hang on the ledge, jump with S, catch the pipe 2.8 m behind you.
box(32, 38, 0, 8, -74, -70, "#8E8478", "backleap-wall")
box(33.5, 36.5, 2.4, 2.6, -70, -69.6, LEDGE, "backleap-ledge", climbable=True)
box(34.91, 35.09, 0.2, 6.2, -66.89, -66.71, "#5C5446", "backleap-pipe", style="pipe", solid=False, blocksCamera=False)
zone(32, 38, -69.6, -67.2, "Back leap. Hang on the ledge, then jump with S to the pipe behind you.", "backleap-say")

# Crumbling ledges: they drop just after you let go of them.
box(44, 60, 0, 10, -74, -70, "#8E8478", "crumble-wall")
for i in range(4):
    x0 = 45 + i * 3.4
    box(x0, x0 + 2.2, 2.3, 2.5, -70, -69.6, "#C9A27A", "crumble-ledge", climbable=True, crumble="after")
zone(44, 60, -69.6, -66, "Crumbling ledges. Each falls just after you leave it. Keep moving.", "crumble-say")

# Swing bar and rope, each across a 6-7 m gap between two raised platforms (ladders up; the pit is only ground).
for (x0, top, kind, tag) in ((-30, 4.0, "bar", "swing"), (-16, 3.0, "rope", "rope")):
    box(x0, x0 + 6, 0, top, -100, -94, CLIMB, f"{tag}-near", climbable=True)
    box(x0 + 2.7, x0 + 3.3, 0, top, -94, -93.88, "#9AA0A6", f"{tag}-ladder", style="ladder", solid=False, blocksCamera=False)
    if kind == "bar":
        box(x0, x0 + 6, top + 3.0, top + 3.12, -103.06, -102.94, "#4A3E30", "swing-bar", style="bar", solid=False, blocksCamera=False)
        box(x0, x0 + 6, 0, top, -112, -106, CLIMB, f"{tag}-far", climbable=True)
        zone(x0, x0 + 6, -100, -97, f"Swing bar, 6 m gap. Jump to the bar, W/S to swing, Space to let go.", f"{tag}-say", y0=top, y1=top + 3)
    else:
        box(x0 + 2.94, x0 + 3.06, top + 0.4, top + 6.0, -103.56, -103.44, "#3A5224", "swing-rope", style="rope", solid=False, blocksCamera=False)
        box(x0, x0 + 6, 0, top, -113, -107, CLIMB, f"{tag}-far", climbable=True)
        zone(x0, x0 + 6, -100, -97, f"Rope, 7 m gap. Jump to it, W/S to swing, Space to let go.", f"{tag}-say", y0=top, y1=top + 3)

# Stair with broken flights (the old temple stair): walk up flight 1, then grab and climb a 2.1 m ledge, twice.
SX0, SX1, ZS = 4, 12, -120
for k in range(1, 11):                                   # flight 1: ten 0.3 m steps going north (-z); the last is a landing
    box(SX0, SX1, 0, 0.3 * k, -127.5 if k == 10 else ZS - 0.6 * k, ZS - 0.6 * (k - 1), STONE, "stair-1")
box(SX0, SX1, 0, 5.1, -130.5, -127.5, CLIMB, "stair-ledge-2", climbable=True)   # 3.0 -> 5.1: grab and climb
box(SX0, SX1, 0, 7.2, -150, -130.5, CLIMB, "stair-ledge-3", climbable=True)     # 5.1 -> 7.2
zone(SX0, SX1, -120, -116, "Broken stair. Walk up, then jump and grab each 2.1 m ledge.", "stair-say")

# ============================================================ west: combat range (closed arena; entrance with a baffle)
WALL = "#7A705F"
section("West: combat range")
box(-121, -59, 0, 10, -26, -25, WALL, "arena-wall")
box(-121, -59, 0, 10, 25, 26, WALL, "arena-wall")
box(-121, -120, 0, 10, -25, 25, WALL, "arena-wall")
box(-60, -59, 0, 10, -25, -3, WALL, "arena-wall")
box(-60, -59, 0, 10, 3, 25, WALL, "arena-wall")
box(-66, -65, 0, 10, -7, 7, WALL, "arena-baffle")                       # blocks any line of sight out of the door
zone(-59, -50, -3, 3, "Combat range. Chest-high cover (1.4 m) stops their shots; waist-high (1.0 m) doesn't.", "arena-say")
box(-73, -71.6, 0, 1.4, -10, -6, "#8E6A44", "cover-chest", model="crate")   # player's cover
box(-73, -71.6, 0, 1.0, 6, 10, "#8E6A44", "cover-waist", model="crate")
for z in (-8, 0, 8):                                                        # guards' cover, 30 m away
    box(-101, -100, 0, 1.0, z - 1.5, z + 1.5, "#6F6A5C", "guard-cover", style="rock")
guards = [{"position": [-103, 0, z], "type": "Mercenary"} for z in (-8, 0, 8)]
ammo = [[-70, 0.3, 0], [-70, 0.3, -14], [-70, 0.3, 14]]

# ============================================================ south: water and physics
section("South: water and physics")
zone(-20, 20, 66, 70, "Deep water. Falling in stings, then puts you back on the bank.", "pool-say")

# A camp of crates and barrels: real physics props to shove and shoot.
for (x, z, w, h, d, m, model) in ((32, 62, 1.3, 0.9, 1.0, 40, "crate"), (32, 62, 0.9, 0.7, 0.8, 20, "crate"),
                                  (34.2, 62.1, 1.1, 0.8, 0.9, 35, "crate"), (36.5, 61.6, 0.7, 1.0, 0.7, 30, "barrel"),
                                  (37.5, 63.2, 0.7, 1.0, 0.7, 30, "barrel"), (35, 64.5, 1.2, 0.9, 1.0, 40, "crate")):
    base = 0.9 if (m == 20) else 0.0                                         # the small crate sits on the first one
    box(x - w / 2, x + w / 2, base, base + h, z - d / 2, z + d / 2, "#8E6A44", "camp-prop", model=model, dynamic=True, mass=m)
zone(26, 30, 58, 68, "Physics props. Walk into them to shove them, shoot them to knock them about.", "camp-say")

# Foliage patch: dense jungle plants to wade through (they dissolve between the camera and you).
foliage = {"fern": [], "bush": [], "broadleaf": [], "grass": []}
for kind, n in (("fern", 70), ("bush", 30), ("broadleaf", 40), ("grass", 90)):
    for _ in range(n):
        foliage[kind].append([R(rng.uniform(-48, -24)), 0, R(rng.uniform(58, 92)), R(rng.uniform(0.9, 1.35)), R(rng.uniform(0, 360))])
zone(-24, -20, 70, 80, "Foliage patch. Walk in. Plants between the camera and you fade away.", "foliage-say")

# Glints (hidden treasure: press E by them).
glints = [[25, 0, 110], [-36, 0, 75], [-27, 4.0, -97], [74, 0.4, 0]]   # the last is on the 5 m gap's landing

def surface_below(x, y, z):
    """The top of the highest solid, visible box under (x, z) at or below height y (the ground is 0)."""
    top = 0.0
    for b in boxes:
        if b.get("hidden") or b.get("solid") is False: continue
        (cx, cy, cz), (sx, sy, sz) = b["position"], b["size"]
        t = cy + sy / 2
        if abs(x - cx) <= sx / 2 and abs(z - cz) <= sz / 2 and top < t <= y + 0.05: top = t
    return R(top)

hub_glints = [[x, surface_below(x, y, z), z] for x, y, z in hub_treasure]

# Logs and low walls to vault.
box(-6, 6, 0, 1.0, 120, 121.2, "#6B5640", "vault-log", model="fallen_log")
zone(-6, 6, 112, 119, "A 1 m log. Press jump at it to climb up onto it.", "vault-say")
box(14, 18, 0, 0.6, 120, 121, STONE, "vault-wall-0.6")
box(22, 26, 0, 0.9, 120, 121, STONE, "vault-wall-0.9")
box(30, 34, 0, 0.7, 120, 120.3, STONE, "vault-wall-thin")        # thin enough (VaultMaxDepth 0.86) to vault over; the rest are climbed onto
box(-16, -10, 0, 3.0, 114, 121, STONE, "vault-drop-walk")        # a 3 m high walk with a low parapet at its end:
box(-16, -10, 3.0, 3.6, 120.7, 121, STONE, "vault-drop-parapet")  # vaulting it is a drop past VaultMaxDrop, into a fall

# The tower and its lookout spot ("Hold F to look").
box(58, 62, 0, 22, 128, 132, "#9B8B70", "tower", style="ruin")
zone(36, 44, 116, 124, "Something up there. Hold F to look.", "look-say", lookAt=[60, 20, 130])

level = {
    "name": "Test Level",
    "skyColor": "#9CC9E8",
    "skyTopColor": "#6FA3D0",
    "playerSpawn": [0, 0, 8],
    "playerSpawnYawDegrees": 180,
    "waterLevel": -0.4,
    "waveScale": 0.06,
    "lighting": {"fogStart": 90, "fogEnd": 320},
    "boxes": boxes,
    "decor": decor,
    "treasures": [],
    "glints": hub_glints + glints,
    "guards": guards,
    "ammoPickups": ammo,
    "foliage": foliage,
}

HEADER = """// Relic Engine level file, written by Art/gen_test_level.py (edit that, not this: a rerun overwrites it).
// position = box center, size = full width/height/depth, all in meters.
// "climbable": true boxes can be grabbed on their top edge (drawn with a yellow rim).
"""

def write(path):
    out = [HEADER, "{\n"]
    keys = list(level.keys())
    for i, k in enumerate(keys):
        v = level[k]
        comma = "," if i < len(keys) - 1 else ""
        if isinstance(v, list) and v and isinstance(v[0], dict):
            rows = []
            for idx, e in enumerate(v):
                if k == "boxes" and idx in sections:
                    if idx:
                        rows.append("")                      # a blank line between sections
                    rows.append("    // " + sections[idx])   # the section's comment, right above its first box
                rows.append("    " + json.dumps(e, separators=(", ", ": ")) + ("," if idx < len(v) - 1 else ""))
            out.append(f'  "{k}": [\n' + "\n".join(rows) + f"\n  ]{comma}\n")
        else:
            out.append(f'  "{k}": {json.dumps(v, separators=(", ", ": "))}{comma}\n')
    out.append("}\n")
    with open(path, "w", encoding="utf-8") as f:
        f.write("".join(out))
    print(f"boxes {len(boxes)} decor {len(decor)} guards {len(guards)} glints {len(glints)} foliage {sum(len(v) for v in foliage.values())}")

write(sys.argv[1] if len(sys.argv) > 1 else "../Content/Levels/test_level.json")
