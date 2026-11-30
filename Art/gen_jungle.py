# The jungle level, "Searching for El Dorado": writes ../Content/Levels/jungle_level.json.
#   "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" gen_jungle.py ../Content/Levels/jungle_level.json
# (any Python 3 works; that's the one that comes with Blender). The old layout and its scripts are in Art/old_levels.
#
# The route, south to north (+Z), built from the level-design tips in docs/inbound-shovel-tips.md:
#   1. The Landing    ashore after the boat ambush. A fallen trunk teaches the jump; an old wall teaches the climb.
#                     A squeeze through the rocks on the right leads to a hidden hollow with a shrine (a secret).
#   2. The River      the hard way: stepping stones and a hanging vine to swing on. The safe way: a fallen tree
#                     further east. The big waterfall is the landmark; a cave behind it holds a glint.
#   3. The Cliff      the climbing set piece: a carved wall up the 9 m cliff, lip by lip, with a leap sideways
#                     between two columns. The long way round: a broken stairway in the east.
#   4. The Ruins      the clifftop courtyard, a giant stone head, the first full view of the temple; then a stone
#                     bridge over a chasm that crumbles behind you.
#   5. The Ravine     a swing bar across, or climb down into it and up the other side.
#   6. The Temple     a stepped pyramid, climbed tier by tier (the third use of climbing); its door leads to
#                     temple_level.json.
# Every area has a checkpoint where it starts. Eight glints sit off the path, mostly as rewards for the harder way.
# Teach-reuse-reuse: jumping (trunk, stones, bridge), climbing (old wall, cliff, temple), swinging (vine, bar).
import json, math, random, sys

rng = random.Random(4711)
R = lambda v: round(v, 2)
def j(o): return json.dumps(o, separators=(", ", ": "))

ROCK = ["#7C7666", "#857E6C", "#6F6A5C", "#8D8572", "#77735F"]
STONE = ["#8A8670", "#7F7B66", "#918C75"]
MOSSY = "#6E7258"
DARK = "#3E3B31"
GRASS = "#3F4A27"
BARK = ["#6B5640", "#5E4B37", "#77624A"]

sections = []   # (title, [boxes])
decor = []      # (title, [decor])
keep_clear = [] # (x, z, r): no trees or rocks scattered here (the path, set pieces)

def box(c, s, color, style="box", climb=False, tag="", **extra):
    b = {"position": [R(v) for v in c], "size": [R(v) for v in s], "color": color}
    if style != "box": b["style"] = style
    if climb: b["climbable"] = True
    if tag: b["tag"] = tag
    b.update(extra)
    return b

def span(x0, x1, y0, y1, z0, z1, color, style="box", climb=False, tag="", **extra):
    """A box from its edges."""
    return box([(x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2], [x1 - x0, y1 - y0, z1 - z0], color, style, climb, tag, **extra)

def zone(x0, x1, y0, y1, z0, z1, tag, **behaviour):
    """An invisible event zone: walk into it and it does something (say, checkpoint, collapse, go to a level)."""
    # Every line gets a stable id from its zone's tag (lines.csv: the voice script and translation are keyed by it).
    if "say" in behaviour: behaviour.setdefault("sayId", f"jungle_level.say.{tag}")
    if "cutsceneText" in behaviour: behaviour.setdefault("cutsceneTextId", f"jungle_level.cutscene.{tag}")
    return span(x0, x1, y0, y1, z0, z1, "#E0C040", "box", tag=tag, solid=False, hidden=True, **behaviour)

def rock(x, base, z, w, h, d, tag="boulder", climb=False):
    return box([x, base + h / 2, z], [w, h, d], rng.choice(ROCK), "rock", climb, tag)

def clear(x, z, r): keep_clear.append((x, z, r))
def is_clear(x, z, r=0):
    return all(math.hypot(x - cx, z - cz) > cr + r for cx, cz, cr in keep_clear)

# ============================================================ the land: lowland, river, two plateaus, chasm, ravine
W = 40   # the ground runs x -40..40 (the valley's walls stand on it, wandering in and out; see LEFT and RIGHT)
P1 = 9.0  # plateau height
sections.append(("The land: lowland in the south, the river, the cliff up to the plateaus, the chasm and the ravine", [
    span(-W, W, -1, 0, -84, -41, GRASS, tag="ground", surface="ground"),                 # south lowland
    span(-W, W, -3.5, -2.5, -41, -23, "#4A4A36", tag="river-bed", surface="rock"),       # river bed, deep under the water
    span(-W, W, -1, 0, -23, -6, GRASS, tag="ground", surface="ground"),                  # north lowland, at the cliff's foot
    span(-W, W, -1, P1 - 0.02, -6, 19, "#6E6B5C", "rock", tag="plateau", surface="rock"),  # first plateau (the ruins)
    span(-W, W, -1, 0, 19, 29, "#4F4C3E", tag="chasm-floor", surface="rock"),            # the chasm under the bridge
    span(-W, W, -1, P1 - 0.02, 29, 37, "#6E6B5C", "rock", tag="plateau", surface="rock"),  # second plateau, south part
    span(-W, W, -1, 3.5, 37, 43, "#5A5746", "rock", tag="ravine-floor", surface="rock"),  # the ravine
    span(-W, W, -1, P1 - 0.02, 43, 92, "#6E6B5C", "rock", tag="plateau", surface="rock"),  # second plateau: the temple
]))
# Grassy tops on the plateaus (thin, so they read as ground, not rock). Their top is exactly P1, level with the tops of the climbing walls: a 2 cm step there and climbing up onto the plateau fails (no room to stand).
sections.append(("Grass on the plateaus", [
    span(-W, W, P1 - 0.02, P1, -6, 19, GRASS, tag="ground", surface="ground"),
    span(-W, W, P1 - 0.02, P1, 29, 37, GRASS, tag="ground", surface="ground"),
    span(-W, W, P1 - 0.02, P1, 43, 92, GRASS, tag="ground", surface="ground"),
]))

# ============================================================ 1. the landing
spawn = (0.0, 0.0, -76.0)
landing = []
# The gully: solid rock walls either side (no gaps: the first steps go one way only, north), with boulders
# in front of them so they don't look like walls.
for sx in (-1, 1):
    landing.append(span(min(sx * 9, sx * 16), max(sx * 9, sx * 16), 0, 9, -86, -52, "#6E6B5C", "rock", tag="gully-wall", surface="rock"))
for z in range(-84, -52, 4):
    for sx in (-1, 1):
        landing.append(rock(sx * (8.6 + rng.uniform(0, 0.8)), 0, z + rng.uniform(-1, 1), rng.uniform(2.5, 4.5), rng.uniform(3, 8), rng.uniform(3, 5), "gully-rock"))
# A fallen trunk across the gully: the first jump (a meter high), from wall to wall.
landing.append(span(-9, 9, 0, 1.0, -67.6, -66.4, BARK[1], tag="fallen-trunk", surface="bark", model="fallen_log"))
# An old wall across the gully, 2.2 m: the first climb (the only way on), from wall to wall.
landing.append(span(-9, 9, 0, 2.2, -59, -58, STONE[0], "ruin", True, "old-wall"))
for x in (-6.5, -1.5, 4):
    landing.append(box([x, 2.2 + 0.35, -58.5], [1.6, 0.7, 1.0], STONE[2], "ruin", tag="rubble", model="rubble"))
clear(0, -72, 6); clear(0, -62, 9)
sections.append(("1. The Landing: the gully, a fallen trunk (jump) and the old wall (climb)", landing))

hollow = [
    # The squeeze: two rocks with a gap just wide enough on the right of the clearing...
    rock(19.5, 0, -48, 4, 7, 5, "squeeze-rock"), rock(19.5, 0, -42, 4, 7, 5, "squeeze-rock"),
    # ...into a hollow walled by rocks, with an old shrine.
    rock(26, 0, -51, 8, 9, 4, "hollow-rock"), rock(32, 0, -44, 4, 10, 12, "hollow-rock"), rock(26, 0, -37, 8, 9, 4, "hollow-rock"),
    span(23.5, 28.5, 0, 0.4, -46.5, -41.5, STONE[1], "ruin", tag="shrine-floor"),
    box([24, 1.9, -46], [0.9, 3.0, 0.9], STONE[2], "ruin", tag="shrine-pillar", model="pillar_broken"),
    box([28, 2.1, -46], [0.9, 3.4, 0.9], STONE[2], "ruin", tag="shrine-pillar", model="pillar_broken"),
    box([26, 1.3, -42.2], [2.4, 1.8, 1.2], STONE[0], "ruin", tag="shrine-block", model="carved_block"),
    zone(21.2, 23, 0, 2.5, -46, -44, "hollow-say", say="A shrine, out here? Somebody wanted this found. Or didn't."),
]
clear(22, -45, 3)
sections.append(("1. The hidden hollow behind the squeeze (a secret)", hollow))

# The south lowland past the wall: a wider clearing with boulders, trees around.
south = []
for i in range(9):
    x = rng.choice([-1, 1]) * rng.uniform(7, 16); z = rng.uniform(-54, -44)
    if is_clear(x, z, 3): south.append(rock(x, 0, z, rng.uniform(2, 4.5), rng.uniform(1.2, 3.2), rng.uniform(2, 4)))
# A random boulder at (14.2, -48.1) sealed glint 1's pocket (flowbot: unreachable). Dropped after the draws so `rng` stays in step.
south = [b for b in south if math.hypot(b["position"][0] - 15.6, b["position"][2] + 50.2) > 3]
south.append(rock(12.5, 0, -48.5, 3.5, 2.6, 3, "glint-boulder"))   # glint 1 hides behind this one
sections.append(("1. Boulders in the clearing", south))

# ============================================================ 2. the river
river = []
# The hard way: stepping stones, then a vine to swing on over the deep middle, then two more stones.
# Stones big enough to land on and a walking jump apart (a walking jump carries about 4 m).
STONES = ((0.3, -38.0), (-0.3, -34.0), (0.2, -26.6))
VINE_Z = -30.3
for (x, z) in STONES:
    river.append(box([x, -0.9, z], [2.4, 2.2, 2.4], rng.choice(ROCK), "rock", tag="stepping-stone"))   # top at 0.2
river.append(span(-0.06, 0.06, 1.2, 6.8, VINE_Z - 0.06, VINE_Z + 0.06, "#3A5224", "rope", tag="swing-vine", solid=False, blocksCamera=False))  # hangs from a branch
# Two trees standing in the river hold up a thick old liana, sagging between them; the swing vine hangs from its
# lowest point (drawn in the decor below: a square beam here looked like a plank in mid-air). Rooted on the river bed, well
# clear of the stones and the swing (x 0, swinging along z); solid, so nobody swims through them; never block the camera.
for sx in (-1, 1):
    river.append(box([sx * 5.4, -2.5 + 9, VINE_Z], [1.2, 18, 1.2], BARK[1], "tree", tag="vine-tree", blocksCamera=False))
# The safe way: a fallen tree bridging the river further east.
river.append(span(17.2, 18.8, -0.2, 0.6, -43, -21, BARK[2], tag="fallen-tree", surface="bark"))
river.append(box([18, 1.6, -43.2], [3.4, 3.2, 1.6], BARK[1], tag="fallen-tree-roots", surface="bark"))
# Rocks along the banks
for side_z in (-41.6, -22.4):
    x = -30
    while x < 30:
        w = rng.uniform(1.4, 3.0)
        if abs(x) > 3 and abs(x - 18) > 2.5:
            river.append(rock(x, -0.6, side_z + rng.uniform(-0.3, 0.3), w, rng.uniform(0.9, 1.5), rng.uniform(1.0, 1.6), "bank-rock"))
        x += w + rng.uniform(0.8, 3.0)
# The big waterfall comes off a cliff on the west side; a cave ledge hides behind it (glint 2).
river.append(span(-W, -24, -3, 16, -44, -20, "#6E6B5C", "rock", tag="falls-cliff", surface="rock"))
river.append(span(-24, -21.5, 0, 2.6, -37, -33, "#5E5A4A", "rock", True, "falls-cave-ledge"))
river.append(rock(-19.5, 0, -43.5, 3, 2.2, 3, "falls-step", climb=True))
clear(0, -32, 4); clear(18, -32, 3)
sections.append(("2. The River: stepping stones and a swinging vine (the hard way), a fallen tree (the safe way), the waterfall", river))

river_events = [
    zone(-8, 8, 0, 3, -45, -43, "river-say", say="The bridge is long gone. Those stones, then... that vine."),
    zone(-10, 26, 0, 3, -21.5, -19, "river-checkpoint", checkpoint=True, say="Still dry. Mostly."),
]
sections.append(("2. River events: a hint at the bank, a checkpoint across it", river_events))

# ============================================================ 3. the cliff
cliff = [
    # The carved climbing wall, in two columns: climb the first, leap right to the second, climb to the top.
    # (Facing the cliff, the player's right is -X: so the second column is on the -X side.)
    span(1.2, 7, 0, 6.0, -6.6, -6, STONE[1], "ruin", True, "climb-wall-low"),
    span(-6.0, -1.0, 4.5, P1, -6.6, -6, STONE[1], "ruin", True, "climb-wall-high"),
    zone(0.7, 7.5, 4.0, 7.5, -8.0, -6.6, "climb-say", say="Dead end. Jump across, to the right."),
    zone(-9, 8, 0, 3, -11, -8.5, "cliff-say", say="Up the old carvings... or the long way round, by the stairs."),
]
# The long way round: a broken stairway up the cliff in the east, a meter a step.
x = 13.0
for h in range(1, 10):
    cliff.append(span(x, x + 2.2, 0, float(h), -9.5, -6, rng.choice(STONE), "ruin", tag="stairway"))
    x += 2.2
cliff.append(span(x, x + 3, 0, P1, -9.5, -6, STONE[0], "ruin", tag="stairway-top"))
for xx in (13.5, 19, 25):
    cliff.append(box([xx, 0.35, -11], [1.6, 0.7, 1.2], STONE[2], "ruin", tag="rubble", model="rubble"))
clear(-3, -9, 5); clear(22, -8, 6)
sections.append(("3. The Cliff: the carved climbing wall (with a leap across) and the broken stairway the long way round", cliff))

# Dressing for the two climbing walls, so they read as old carved stonework set into the cliff, not flat panels
# stuck on it. All of it is walk-through scenery (solid:false): lips, climbing and the map only see the walls.
# Its own random stream, so the rest of the level (trees, rocks...) keeps exactly the layout it had.
crng = random.Random(606)
def walk_through(b): b.update(solid=False, blocksCamera=False); return b
wall_dress = []
LIP_HEIGHT = 0.25   # GameSettings.LipHeight
def carved_blocks(x0, x1, y0, y1, face=-6.6, facing=-1, into=None):
    """Blocks of varied size jutting a little out of the wall's face (z -6.6), between its rows of lips,
    each block its own shade and some with a carving. They stay well inside the lips' 0.3 m."""
    top = y1
    while top - 1.5 >= y0 - 0.01:
        band0, band1 = top - 1.5 + 0.06, top - LIP_HEIGHT - 0.06   # under this row's lip, above the next one
        x = x0
        while x < x1 - 0.3:
            w = min(x1 - x, crng.uniform(1.4, 2.8))       # few, big, uneven blocks (small even ones read as tiles)
            if x1 - (x + w) < 0.8: w = x1 - x
            if crng.random() < 0.7:                        # and gaps, where the wall itself shows
                out = crng.choice((0.06, 0.12, 0.18))
                h0 = band0 + crng.uniform(0, 0.15); h1 = band1 - crng.uniform(0, 0.15)
                za, zb = sorted((face + facing * out, face - facing * 0.02))
                (wall_dress if into is None else into).append(walk_through(span(x + 0.05, x + w - 0.05, h0, h1, za, zb, crng.choice(STONE + [MOSSY]), tag="carved-block", surface="stone")))   # plain stone: the ruin style's moss streaks look like tape on blocks this thin
            x += w
        top -= 1.5
carved_blocks(1.2, 7, 0, 6.0)        # the low wall
carved_blocks(-6.0, -1.0, 4.5, P1)   # the high wall
# Rock round the walls' outer edges and under the high one, so their straight edges disappear into the cliff.
# Only the outer sides: the low wall's -X end and the high wall's +X end are where the leap goes, kept clear.
for y0, y1 in ((0, 2.4), (2.0, 4.4), (4.0, 6.6)):
    # x from 7.1: the rock model is drawn 12% wider than its box, so it just meets the wall's end without covering its lips
    wall_dress.append(walk_through(span(7.1, 8.8 + crng.uniform(0, 0.6), y0, y1, -7.1 + crng.uniform(0, 0.15), -5.8, crng.choice(ROCK), "rock", tag="wall-frame-rock")))
for y0, y1 in ((4.2, 6.8), (6.4, 9.2)):
    wall_dress.append(walk_through(span(-8.0 - crng.uniform(0, 0.6), -6.1, y0, y1, -7.0 + crng.uniform(0, 0.15), -5.8, crng.choice(ROCK), "rock", tag="wall-frame-rock")))
wall_dress.append(walk_through(span(-6.2, -1.2, 3.2, 4.4, -6.85, -5.9, crng.choice(ROCK), "rock", tag="wall-frame-rock")))   # a rock shelf the high wall stands on (low and shallow: a missed leap falls past it)
wall_dress.append(walk_through(span(6.4, 8.8, 0, 0.9, -7.8, -6.0, crng.choice(ROCK), "rock", tag="wall-foot-rock")))      # fallen stone at the low wall's outer foot
sections.append(("3. The climbing walls' dressing: jutting carved blocks and framing rock (walk-through scenery)", wall_dress))

# ============================================================ 4. the ruins and the bridge
ruins = [
    zone(-8, 8, P1, P1 + 3, -5.6, -2, "top-checkpoint", checkpoint=True, say="There it is. The temple. El Dorado... maybe."),
    zone(21, 34, P1, P1 + 3, -5.6, -2, "stairs-checkpoint", checkpoint=True),
    # The giant stone head, looking north (the landmark of the ruins).
    box([-12, P1 + 2.6, 2], [5.2, 5.2, 4.6], STONE[0], "ruin", tag="stone-head", model="carved_block"),
    box([-12, P1 + 6.2, 2.2], [3.6, 2.0, 3.4], MOSSY, "ruin", tag="stone-head-crown", model="carved_block"),
    # Broken columns around the courtyard
    box([-5, P1 + 1.7, 8], [1.2, 3.4, 1.2], STONE[1], "ruin", tag="broken-pillar", model="pillar_broken"),
    box([5, P1 + 2.2, 10], [1.2, 4.4, 1.2], STONE[1], "ruin", tag="broken-pillar", model="pillar_broken"),
    box([10, P1 + 3, 4], [1.2, 6, 1.2], STONE[1], "ruin", tag="pillar", model="pillar"),
    box([-8, P1 + 0.4, 13], [2.2, 0.8, 1.4], STONE[2], "ruin", tag="rubble", model="rubble"),
    # A tall column with a pipe up it: glint 3 on top (an optional climb)
    span(16, 18.4, P1, P1 + 7, 12, 14.4, STONE[0], "ruin", tag="tall-column"),
    span(17.11, 17.29, P1, P1 + 7.2, 11.72, 11.9, "#5C5446", "pipe", tag="column-pipe", solid=False, blocksCamera=False),
]
# The bridge over the chasm: four slabs, each shaking and falling just after you're on it. Run!
for i, z0 in enumerate((19.0, 21.5, 24.0, 26.5)):
    ruins.append(span(-1.6, 1.6, P1 - 0.7, P1, z0, z0 + 2.5, STONE[i % 3], "ruin", tag="bridge-slab", crumble="hold", crumbleDelay=0.55, model="carved_block", surface="stone", turn=i % 4))   # carved stone, each turned its own way
ruins.append(zone(-2, 2, P1, P1 + 2.5, 16, 18.5, "bridge-say", say="This bridge has seen better centuries."))
# Fell in? The chasm's far wall is carved and climbable; a glint lies in the chasm (glint 4).
ruins.append(span(-8, 8, 0, P1, 28.4, 29, STONE[1], "ruin", True, "chasm-climb"))

def dress_trench(z0, z1, floor, top, name, keep_x=(), L=W, avoid=()):
    """Fill a trench (the chasm, the ravine) so it reads as a place, not a gap: rockfalls closing both ends, rock
    outcrops and ledges down both walls, boulders and rubble on the floor. keep_x: x ranges left open (climbs)."""
    out = []
    width = z1 - z0
    for sx in (-1, 1):                                   # rockfalls piled up at both ends, wall to wall
        x = sx * (L - 6)
        out.append(span(min(x, sx * L), max(x, sx * L), floor, top + 1.5, z0 - 0.5, z1 + 0.5, "#6E6B5C", "rock", tag=name + "-end", surface="rock"))
        for i in range(5):
            h = rng.uniform(2.5, top - floor + 1)
            rx, rz, rw, rd = x - sx * rng.uniform(1, 4), rng.uniform(z0 + 1.5, z1 - 1.5), rng.uniform(2.5, 4.5), rng.uniform(2.5, 4.5)
            if any(math.hypot(rx - ax, rz - az) < max(rw, rd) / 2 + 1.5 for ax, az in avoid): continue   # never on a glint
            out.append(rock(rx, floor, rz, rw, h, rd, name + "-rockfall"))
    for (face, inward) in ((z0, 1), (z1, -1)):           # outcrops on both walls (not where a climb is)
        x = -L + 7
        while x < L - 7:
            w = rng.uniform(2.5, 5.5)
            if not any(a - 1 < x + w / 2 < b + 1 for a, b in keep_x):
                y0 = floor + rng.uniform(1.5, top - floor - 2.5); h = rng.uniform(1.2, 3.0); dpt = rng.uniform(0.8, 1.8)
                zz0, zz1 = (face, face + dpt) if inward > 0 else (face - dpt, face)
                out.append(span(x, x + w, y0, min(top - 0.3, y0 + h), zz0, zz1, rng.choice(ROCK), "rock", tag=name + "-outcrop"))
            x += w + rng.uniform(1.0, 4.0)
    for i in range(9):                                   # boulders on the floor
        x, z = rng.uniform(-L + 8, L - 8), rng.uniform(z0 + 1.2, z1 - 1.2)
        if abs(x) < 3 or any(a - 1 < x < b + 1 for a, b in keep_x) or any(math.hypot(x - ax, z - az) < 3 for ax, az in avoid): continue
        out.append(rock(x, floor, z, rng.uniform(1.4, 3.5), rng.uniform(0.8, 2.6), rng.uniform(1.4, min(3.2, width * 0.4)), name + "-boulder"))
    for x in (-12, -6, 7, 13):
        out.append(box([x + rng.uniform(-1, 1), floor + 0.35, rng.uniform(z0 + 2, z1 - 2)], [1.6, 0.7, 1.2], rng.choice(STONE), "ruin", tag="rubble", model="rubble"))
    return out
chasm_detail = dress_trench(19, 29, 0, P1, "chasm", keep_x=((-8, 8),), L=17, avoid=((9.0, 24.0),))
# The old bridge's fallen slabs, long before you: on the chasm floor under the new one
chasm_detail += [span(-2.5, 0.5, 0, 0.6, 21.5, 24, STONE[2], "ruin", tag="fallen-slab"),
                 span(1.0, 3.8, 0, 0.5, 24.8, 27, STONE[1], "ruin", tag="fallen-slab")]
sections.append(("4. The chasm under the bridge: rockfalls at the ends, outcrops on the walls, boulders and old slabs below", chasm_detail))
clear(0, 10, 4); clear(0, 24, 4); clear(-12, 2, 4)
sections.append(("4. The Ruins: checkpoints at the top, the stone head, columns, and the crumbling bridge over the chasm", ruins))

# ============================================================ 5. the ravine
ravine = [
    span(-3, 3, 12.0, 12.12, 39.94, 40.06, "#4A3E30", "bar", tag="swing-bar", solid=False, blocksCamera=False),   # swing across
    box([-3.3, 10.5, 40], [0.7, 3.4, 0.7], STONE[2], "ruin", tag="bar-post", solid=False, model="pillar"),   # old carved columns holding the bar
    box([3.3, 10.5, 40], [0.7, 3.4, 0.7], STONE[2], "ruin", tag="bar-post", solid=False, model="pillar"),
    # (In front of the ravine's walls, not inside the plateau: their faces and tops must be open to climb.)
    span(-14, -6, 3.5, P1, 42.4, 43, STONE[1], "ruin", True, "ravine-climb"),     # or climb down and up here
    span(-14, -6, 3.5, P1, 37, 37.6, STONE[1], "ruin", True, "ravine-climb"),     # (and back, if you fall in)
    zone(-6, 6, P1, P1 + 3, 31, 35, "ravine-say", say="A bar across... or down and up the old carvings."),
]
clear(0, 40, 5); clear(-10, 40, 4)
sections.append(("5. The Ravine: a swing bar across, or the climbing walls down and up", ravine))
sections.append(("5. The ravine's rockfalls, outcrops and boulders", dress_trench(37, 43, 3.5, P1, "ravine", keep_x=((-14, -6), (-4, 4)), L=22, avoid=((6.0, 40.0),))))

# ============================================================ 6. the temple
T = P1
temple = [
    zone(-20, 20, T, T + 3, 44, 48, "temple-checkpoint", checkpoint=True, say="Up the steps... what's left of them."),
    span(-16, 16, T, T + 3, 52, 84, STONE[0], "ruin", True, "temple-tier"),
    span(-12, 12, T + 3, T + 6, 55, 81, STONE[1], "ruin", True, "temple-tier"),
    span(-8, 8, T + 6, T + 9, 58, 78, STONE[0], "ruin", True, "temple-tier"),
    # The shrine on top, with a doorway in its south face.
    span(-5, -1.2, T + 9, T + 14, 61, 75, STONE[1], "ruin", tag="temple-shrine"),
    span(1.2, 5, T + 9, T + 14, 61, 75, STONE[1], "ruin", tag="temple-shrine"),
    span(-1.2, 1.2, T + 12, T + 14, 61, 75, STONE[1], "ruin", tag="temple-lintel"),
    span(-1.2, 1.2, T + 9, T + 12, 63, 75, DARK, "ruin", tag="temple-dark"),
    zone(-1.2, 1.2, T + 9, T + 12, 61, 62.6, "temple-door", say="Here goes nothing.",
         goToLevel="temple_level.json", cutsceneText="Into the temple of El Dorado..."),
    box([-2.3, T + 9 + 1.5, 60.4], [0.8, 3, 0.8], STONE[2], "ruin", tag="door-column", model="pillar"),
    box([2.3, T + 9 + 1.5, 60.4], [0.8, 3, 0.8], STONE[2], "ruin", tag="door-column", model="pillar"),
    # Where the second flight's lower steps fell (see the stairs below)
    box([-3.6, T + 3.4, 52.9], [2.6, 0.8, 1.2], STONE[2], "ruin", tag="rubble", model="rubble"),
]
# The grand stair up the front, ground to shrine. The first flight is whole (0.3 m steps: walked up, StepHeight 0.4).
# The two above have lost their lower halves: what's left starts with a 2.1 m ledge (grab range 1.0-2.3 m) and a
# landing deep enough to stand on after climbing up (a single tread wasn't: the climb-up needs room), then three steps
# to the next tier. So the tiers are still climbed, and "what's left of them" is what you see.
# One block per tread, side by side (overlapping blocks reaching back to the tier confused the player's collision).
def whole_flight(z0, z1, base, steps=10, rise=0.3):
    run = (z1 - z0) / steps
    for i in range(steps):
        temple.append(span(-2.2, 2.2, base, base + rise * (i + 1), z0 + run * i, z0 + run * (i + 1), STONE[i % 3], tag="temple-stair", surface="stone"))
def broken_flight(z0, z1, base):
    temple.append(span(-2.2, 2.2, base, base + 2.1, z0 + 1.0, z1 - 0.9, STONE[0], climb=True, tag="temple-stair-ledge", surface="stone"))
    for k in range(3):
        temple.append(span(-2.2, 2.2, base, base + 2.1 + 0.3 * (k + 1), z1 - 0.9 + 0.3 * k, z1 - 0.6 + 0.3 * k, STONE[(k + 1) % 3], tag="temple-stair", surface="stone"))
whole_flight(48, 52, T)             # flight 1: whole, ground to the first tier
broken_flight(52, 55, T + 3)        # flight 2: lower half gone
broken_flight(55, 58, T + 6)        # flight 3: lower half gone
# Its sides: low stone cheek walls running up beside the whole flight (walk-through, so they never change the climb).
for sx in (-1, 1):
    for (z0, z1, b) in ((48, 52, T), (52, 55, T + 3), (55, 58, T + 6)):
        for i in range(4):
            za, zb = z0 + (z1 - z0) * i / 4, z0 + (z1 - z0) * (i + 1) / 4
            temple.append(walk_through(span(min(sx * 2.2, sx * 2.75), max(sx * 2.2, sx * 2.75), b, b + 3 * (i + 1) / 4 + 0.25, za, zb, STONE[1], tag="temple-stair-cheek", surface="stone")))
# The tiers' front corners have slumped: heaps of fallen stone at each (walk-through, the climb is unchanged).
for (hx, zf, b) in ((16, 52, T), (12, 55, T + 3), (8, 58, T + 6)):
    for sx in (-1, 1):
        temple.append(walk_through(box([sx * (hx - 0.4), b + 0.7, zf - 0.6], [3.2, 1.4, 2.6], STONE[2], "ruin", tag="temple-corner-fall", model="rubble", turn=(1 if sx > 0 else 3))))
clear(0, 49, 6)
sections.append(("6. The Temple: a stepped pyramid climbed tier by tier, the shrine and its door to the next level", temple))

# ============================================================ glints (the eight secrets)
glints = [
    [15.6, 0, -50.2],       # 1 behind the boulder in the clearing
    [-22.6, 2.6, -35.0],    # 2 the cave ledge behind the waterfall
    [17.2, P1 + 7, 13.2],   # 3 on top of the tall column (up the pipe)
    [9.0, 0, 24.0],         # 4 down in the chasm, under the bridge
    [6.0, 3.5, 40.0],       # 5 in the ravine
    [14.5, T + 3, 80.5],    # 6 the temple's back corner, first tier
    [-7.0, T + 9, 76.5],    # 7 the top tier, behind the shrine
    [26.0, 0.4, -44.0],     # 8 the hidden shrine
]

# ============================================================ the valley: its walls, winding, terraced, never straight
# The level was a 68 m wide box: dead-straight rock walls at x = +-34 the whole way, mirrored both sides. Now the way
# runs up a valley whose walls wander in and out: tight in the gully and at the chasm, opening out at the clearing,
# the river, the cliff top and the temple. Each wall is terraced rock stepping back and up (a broken skyline), with
# boulders and plants at its foot and trees on its ledges. Where its walls stand on each side, by z (straight between):
# every set piece, glint and test spot sits inside, with room to spare.
LEFT = [(-96, -10), (-53, -10), (-50, -29), (-41, -29), (-23, -24), (-19, -19), (-7, -18), (-4, -21), (15, -21),
        (19, -17), (29, -17), (33, -19), (37, -22), (44, -23), (92, -23), (98, -18)]
RIGHT = [(-96, 10), (-53, 10), (-50, 34), (-37, 34), (-33, 26), (-23, 25), (-19, 31), (-12, 37), (-1, 37), (6, 25),
         (15, 23), (19, 17), (29, 17), (33, 19), (37, 22), (44, 23), (92, 23), (98, 18)]
def profile(pts, z):
    if z <= pts[0][0]: return pts[0][1]
    for (z0, x0), (z1, x1) in zip(pts, pts[1:]):
        if z <= z1: return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return pts[-1][1]
def left_at(z): return profile(LEFT, z)
def right_at(z): return profile(RIGHT, z)
def inside(x, z, m=0.0):
    """Between the valley walls, at least m from both."""
    return left_at(z) + m < x < right_at(z) - m

def base_at(z):
    """The ground height across the level at this z (the river, the chasm and the ravine are lower)."""
    if -41 < z < -23: return -1
    if 19 <= z < 29: return 0
    if 37 <= z < 43: return 3.5
    return P1 if z >= -6 else 0

clear(15, -14, 9)      # Art/scenarios/movement_checks.txt runs and jumps across this open lowland
clear(0, -43.5, 3.5)   # the bank where the stepping-stone jump starts: the first stone has to stay in view
clear(-11.5, -15.5, 4.5)   # the old expedition's camp (landmarks, below)
clear(-16, 11, 5)          # the giant kapok tree
vrng = random.Random(9090)   # the valley's own random stream
CLIFF = ["#6E6B5C", "#66634F", "#76725F", "#716C5A"]
valley = []
valley_trees = []
valley_green = []
z = -96.0
while z < 100:
    seg = vrng.uniform(4.5, 7.0)
    z0, z1 = z, z + seg + 1.5                     # overlapping, so no sky shows between pieces
    zc = (z0 + z1) / 2
    lo = min(base_at(z0), base_at(zc), base_at(z1)); hi = max(base_at(z0), base_at(zc), base_at(z1))
    for sx in (-1, 1):
        x_in = (left_at(zc) if sx < 0 else right_at(zc)) + sx * vrng.uniform(0.0, 1.4)   # only ever outward
        if sx < 0 and -46 <= zc <= -18: x_in = -34.0   # the waterfall's cliff is the wall here (its own piece)
        # Never over a set piece, a glint or a test spot: the wall backs off past anything kept clear on its side.
        for (cx, cz, cr) in keep_clear + [(g[0], g[2], 2.0) for g in glints]:
            if sx * cx > 0 and z0 - cr < cz < z1 + cr and sx * cx + cr > sx * x_in:
                x_in = sx * (sx * cx + cr + 0.5)
        def slab(a, b, top, tag):
            valley.append(span(min(sx * a, sx * b), max(sx * a, sx * b), lo - 1, top, z0, z1, vrng.choice(CLIFF), "rock", tag=tag, surface="rock"))
        t1 = hi + vrng.uniform(7, 12)
        t2 = t1 + vrng.uniform(3, 7)
        t3 = t2 + vrng.uniform(4, 8)
        a = abs(x_in); s2 = a + vrng.uniform(4, 7); s3 = s2 + vrng.uniform(5, 8)
        slab(a, a + 8, t1, "valley-wall")              # the face you see from the way
        slab(s2, s2 + 9, t2, "valley-terrace")         # stepping back and up
        slab(s3, s3 + 10, t3, "valley-terrace")
        slab(s3 + 9, 64, t3 + vrng.uniform(-2, 4), "valley-back")   # behind it all, so nothing shows past the top
        # A boulder or two at the foot (on dry ground, never on a set piece or a glint)
        g = None if (-41 < zc < -23 or 19 <= zc < 29 or 37 <= zc < 43) else base_at(zc)
        for _ in range(vrng.randint(0, 2)):
            bz = vrng.uniform(z0 + 1, z1 - 1); bw = vrng.uniform(1.8, 3.6)
            bx = sx * (a - vrng.uniform(0.2, 0.9))
            if g is None or not is_clear(bx, bz, bw / 2 + 0.5): continue
            valley.append(rock(bx, g, bz, bw, vrng.uniform(1.0, 3.5), vrng.uniform(1.8, 3.4), "valley-foot-rock"))
        # Trees on the ledges (the canopy beyond), vines down the face, ferns at the foot
        for (ledge_x, ledge_y) in ((a + vrng.uniform(1.5, 4), t1), (s2 + vrng.uniform(1, 5), t2)):
            if vrng.random() < 0.55:
                tt = vrng.uniform(0.9, 1.6); th = vrng.uniform(9, 15)
                valley_trees.append(box([R(sx * ledge_x), R(ledge_y + th / 2), R(vrng.uniform(z0 + 1, z1 - 1))], [R(tt), R(th), R(tt)], vrng.choice(BARK), "tree", tag="tree", blocksCamera=False))
        for _ in range(vrng.randint(1, 3)):
            vz = vrng.uniform(z0 + 0.5, z1 - 0.5); length = vrng.uniform(3, min(9, t1 - lo - 1)); vx = sx * (a - 0.15)
            valley_green.append({"shape": "rope", "points": [[R(vx), R(t1), R(vz)], [R(vx - sx * 0.3), R(t1 - length * 0.5), R(vz + 0.2)], [R(vx - sx * 0.15), R(t1 - length), R(vz)]],
                                 "radius": R(vrng.uniform(0.035, 0.06)), "color": vrng.choice(["#3A5224", "#4A5A2A", "#33461F"])})
        if g is not None and vrng.random() < 0.8:
            fx = sx * (a - vrng.uniform(0.8, 2.0)); fz = vrng.uniform(z0 + 1, z1 - 1)
            if is_clear(fx, fz, 0.5):
                valley_green.append({"shape": "fern", "position": [R(fx), g, R(fz)], "radius": R(vrng.uniform(1.0, 1.8)), "count": vrng.randint(6, 9)})
    z += seg
# The two ends: rock across the valley behind the landing and behind the temple.
for (za, zb, g, half) in ((-100, -84, 0, 12), (91.5, 104, P1, 25)):
    valley.append(span(-half, half, g - 1, g + vrng.uniform(9, 12), za, zb, vrng.choice(CLIFF), "rock", tag="valley-end", surface="rock"))
    valley.append(span(-half - 4, half + 4, g - 1, g + vrng.uniform(15, 20), za - 6 if za < 0 else za + 5, zb - 5 if za < 0 else zb + 6, vrng.choice(CLIFF), "rock", tag="valley-end", surface="rock"))
sections.append(("The valley: terraced rock walls winding in and out along the way, closed at both ends", valley))
sections.append(("Trees on the valley's ledges (the canopy beyond)", valley_trees))
decor.append(("The valley walls: vines down their faces, ferns at their foot", valley_green))

# Relief on the plateaus, which were dead-flat tables: rock outcrops off the way, some low enough to vault (about a
# meter), some tall enough to be landmarks. Never on the route (|x| < 5), a set piece, a glint, or the valley wall.
prng = random.Random(3131)
relief = []
for (za, zb) in ((-1, 16), (30, 36), (45, 90)):
    placed = 0
    for _ in range(80):
        if placed >= (6 if zb - za < 10 else 9): break
        x, rz = prng.uniform(-22, 22), prng.uniform(za, zb)
        if abs(x) < 5 or not inside(x, rz, 3) or not is_clear(x, rz, 3): continue
        if any(math.hypot(x - gx, rz - gz) < 4 for gx, _, gz in glints): continue
        if za == 45 and abs(x) < 18 and 50 < rz < 86: continue   # the temple's footprint
        tall = prng.random() < 0.35
        w, d = prng.uniform(2.0, 4.5), prng.uniform(2.0, 4.0)
        if rz - d / 2 < za - 0.5 or rz + d / 2 > zb + 0.5: continue   # wholly on its plateau, never hanging over an edge
        h = prng.uniform(2.5, 4.5) if tall else prng.uniform(0.9, 1.1)
        relief.append(rock(x, P1, rz, w, h, d, "plateau-outcrop"))
        clear(x, rz, max(w, d) / 2 + 0.5)
        placed += 1
sections.append(("Relief on the plateaus: outcrops off the way, some to vault, some to steer by", relief))

# ============================================================ trees, in clusters with a few loners (the snail swarm tip)
def ground_y(x, z):
    if z < -41: return 0
    if z < -23: return None          # the river
    if z < -6: return 0
    if z < 19: return P1
    if z < 29: return None           # the chasm
    if z < 37: return P1
    if z < 43: return None           # the ravine
    if abs(x) < 17 and 51 < z < 85: return None   # the temple
    return P1

trees = []
def tree_at(x, z):
    y = ground_y(x, z)
    if y is None or not is_clear(x, z, 2.5) or not inside(x, z, 3): return
    if any(math.hypot(x - t["position"][0], z - t["position"][2]) < 3.2 for t in trees): return
    t = rng.uniform(0.9, 1.6); h = rng.uniform(15, 23)
    trees.append(box([x, y + h / 2, z], [t, h, t], rng.choice(BARK), "tree", tag="tree", blocksCamera=False))   # thin trunks: the camera passes them instead of snapping in
centres = [(-22, -70), (22, -72), (-24, -50), (-26, -14), (24, -16), (-25, 6), (26, 2), (-26, 33), (26, 34), (-26, 60), (27, 70), (-24, 86), (22, 88)]
for cx, cz in centres:
    for _ in range(rng.randint(3, 5)):
        tree_at(cx + rng.gauss(0, 3.0), cz + rng.gauss(0, 3.0))
for _ in range(14):
    tree_at(rng.uniform(-30, 30), rng.uniform(-82, 90))
sections.append(("Trees, in clusters with a few on their own", trees))

# ============================================================ decor
water = [
    {"shape": "waterfall", "position": [-24.2, 15.8, -30], "size": [0.45, 16.2, 4.2]},
    {"shape": "flow", "position": [0, -0.36, -32], "size": [68, 0.01, 17]},
    {"shape": "cylinder", "position": [-22.5, -0.39, -30], "radius": 3.2, "height": 0.02, "color": "#EEF4F270", "outline": False},
]
for (x, z) in STONES:
    water.append({"shape": "cylinder", "position": [x, -0.39, z], "radius": 1.1, "height": 0.02, "color": "#E8F0EE55", "outline": False})
decor.append(("The river: the big waterfall, the current, foam round the stones and under the falls", water))

trail = []
def trail_line(points, y=0.003):
    for (x0, z0), (x1, z1) in zip(points, points[1:]):
        n = max(1, int(math.hypot(x1 - x0, z1 - z0) / 1.6))
        for i in range(n):
            t = i / n
            trail.append({"shape": "cylinder", "position": [R(x0 + (x1 - x0) * t + rng.uniform(-0.3, 0.3)), y, R(z0 + (z1 - z0) * t)],
                          "radius": R(rng.uniform(1.3, 1.8)), "height": 0.004, "color": "#5A4B30", "outline": False})
trail_line([(0, -78), (0, -68)]); trail_line([(0, -57), (1, -49), (0, -42)]); trail_line([(0, -22), (-2, -14), (-3, -8)])
trail_line([(-2, -4), (0, 6), (0, 17)], P1 + 0.003); trail_line([(0, 30), (0, 36)], P1 + 0.003); trail_line([(0, 44), (0, 51)], P1 + 0.003)
decor.append(("The trail along the main way", trail))

lights = [
    {"shape": "torch", "position": [-3.2, T + 9, 60.6], "radius": 7, "color": "#FFB060"},
    {"shape": "torch", "position": [3.2, T + 9, 60.6], "radius": 7, "color": "#FFB060"},
    {"shape": "torch", "position": [-3, P1, 15.5], "radius": 6, "color": "#FFB060"},
    {"shape": "torch", "position": [3, P1, 15.5], "radius": 6, "color": "#FFB060"},
    {"shape": "lantern", "position": [25.5, 0.4, -43.5], "radius": 5, "color": "#FFC878"},
]
decor.append(("Torches at the bridge and the temple door, a lantern at the hidden shrine", lights))

glyphs = [
    {"shape": "glyphs", "position": [-12, P1 + 2.6, -0.33], "size": [4.4, 3.6, 0.06], "color": "#A39D84", "seed": 53},
    {"shape": "glyphs", "position": [0, T + 13, 60.96], "size": [2.2, 0.9, 0.06], "color": "#A39D84", "seed": 54},
    {"shape": "glyphs", "position": [-3.1, T + 11, 60.96], "size": [1.6, 3.2, 0.06], "color": "#A39D84", "seed": 55},
    {"shape": "glyphs", "position": [3.1, T + 11, 60.96], "size": [1.6, 3.2, 0.06], "color": "#A39D84", "seed": 56},
    {"shape": "glyphs", "position": [26, 1.3, -42.82], "size": [2.0, 1.4, 0.06], "color": "#918C75", "seed": 57},
    ]
decor.append(("Carvings: the climbing wall, the stone head, the temple door, the shrine, the old wall", glyphs))

vines = []
# The thick liana the swing vine hangs from: trunk to trunk over the river, lowest (6.95 m, bottom 6.77) right above
# the swing vine's top (6.8 m). A still "rope", not a "liana": lianas sway in the wind and the swing vine doesn't.
vines.append({"shape": "rope", "points": [[-5.1, 9.2, VINE_Z], [-3.2, 7.9, VINE_Z], [-1.4, 7.12, VINE_Z], [0, 6.95, VINE_Z],
                                          [1.4, 7.12, VINE_Z], [3.2, 7.9, VINE_Z], [5.1, 9.2, VINE_Z]], "radius": 0.18, "color": BARK[0]})
for x in range(-6, 7, 2):
    length = rng.uniform(1.5, 4)
    vines.append({"shape": "rope", "points": [[x, P1, -6.68], [x + 0.1, P1 - length * 0.5, -6.7], [x - 0.05, P1 - length, -6.69]], "radius": 0.04, "color": "#3A5224"})
for x in (-14, -9, 9, 14):
    length = rng.uniform(1.5, 3)
    vines.append({"shape": "rope", "points": [[x, T + 3, 51.9], [x + 0.1, T + 3 - length * 0.5, 51.88], [x, T + 3 - length, 51.9]], "radius": 0.05, "color": "#3A5224"})
tops = [(t["position"][0], t["position"][1] - t["size"][1] / 2, t["position"][2], t["size"][1]) for t in trees]
pairs = [(a, b) for i, a in enumerate(tops) for b in tops[i + 1:] if 5 < math.hypot(a[0] - b[0], a[2] - b[2]) < 12 and abs(a[1] - b[1]) < 1]
rng.shuffle(pairs)
for a, b in pairs[:16]:
    vines.append({"shape": "liana", "points": [[R(a[0]), R(a[1] + a[3] * rng.uniform(0.5, 0.7)), R(a[2])], [R(b[0]), R(b[1] + b[3] * rng.uniform(0.5, 0.7)), R(b[2])]],
                  "radius": R(rng.uniform(0.04, 0.07)), "color": rng.choice(["#3A5224", "#4A5A2A", "#33461F"])})
decor.append(("Vines on the climbing wall and the temple, lianas between the trees", vines))

# Roots and vines hanging down the chasm and ravine walls, ferns and grass on their floors.
trench_green = []
for (z0, z1, floor) in ((19, 29, 0.0), (37, 43, 3.5)):
    L = 17 if floor == 0.0 else 22
    for x in range(-L + 6, L - 5, 3):
        for face, dz in ((z0, 0.08), (z1, -0.08)):
            if rng.random() < 0.65:
                length = rng.uniform(2, P1 - floor - 0.5)
                trench_green.append({"shape": "rope", "points": [[x, P1, face + dz], [x + rng.uniform(-0.3, 0.3), P1 - length * 0.5, face + dz * 1.5], [x + rng.uniform(-0.3, 0.3), P1 - length, face + dz]],
                                     "radius": R(rng.uniform(0.03, 0.06)), "color": rng.choice(["#3A5224", "#4A5A2A", "#5A4A30"])})
    for _ in range(14):
        x, z = rng.uniform(-L + 7, L - 7), rng.uniform(z0 + 0.8, z1 - 0.8)
        trench_green.append({"shape": rng.choice(["fern", "grass", "groundcover", "pebbles"]), "position": [R(x), floor, R(z)], "radius": R(rng.uniform(0.8, 1.6)), "count": rng.randint(6, 30)})
decor.append(("Roots and vines down the chasm and ravine walls, plants on their floors", trench_green))

shafts = []
for (x, y, z) in ((0, 0, -70), (-4, 0, -48), (2, 0, -14), (-2, P1, 4), (0, P1, 46), (0, T + 9, 58)):
    shafts.append({"shape": "lightshaft", "points": [[R(x + 4), R(y + 24), R(z - 3)], [R(x), R(y), R(z)]], "radius": R(rng.uniform(1.8, 2.8)), "color": "#FFF0C01C"})
decor.append(("Sunbeams through the canopy along the way", shafts))

# Ground plants in clusters with loners, on solid ground, never on the way through.
def scatter(kind, clusters, per, loners, rmin, rmax, extra):
    out = []
    def put(x, z):
        y = ground_y(x, z)
        if y is None or not is_clear(x, z, 0.5) or not inside(x, z, 1.5) or z < -83 or z > 91: return
        pass
        item = {"shape": kind, "position": [R(x), y, R(z)], "radius": R(rng.uniform(rmin, rmax))}
        item.update(extra()); out.append(item)
    for _ in range(clusters):
        cx, cz = rng.uniform(-30, 30), rng.uniform(-82, 90)
        for _ in range(rng.randint(per - 2, per + 2)): put(cx + rng.gauss(0, 1.6), cz + rng.gauss(0, 1.6))
    for _ in range(loners): put(rng.uniform(-30, 30), rng.uniform(-82, 90))
    return out
decor.append(("Ferns, grass, leaf litter and pebbles, in clusters", scatter("fern", 16, 5, 14, 0.8, 1.8, lambda: {"count": rng.randint(5, 9)})
              + scatter("grass", 18, 6, 20, 0.8, 1.6, lambda: {"count": rng.randint(28, 50)})
              + scatter("groundcover", 14, 5, 20, 1.2, 2.8, lambda: {"count": rng.randint(12, 22)})
              + scatter("pebbles", 10, 4, 16, 0.6, 1.6, lambda: {"count": rng.randint(5, 11)})))

# Painted foliage (the editor's Foliage layer): [x, y, z, size, yaw] per kind, in clusters.
foliage = {"bush": [], "fern": [], "broadleaf": [], "grass": []}
for kind, clusters, per, smin, smax in (("bush", 22, 4, 0.8, 1.4), ("fern", 26, 5, 0.7, 1.2), ("broadleaf", 14, 4, 0.7, 1.1), ("grass", 24, 7, 0.8, 1.3)):
    for _ in range(clusters):
        cx, cz = rng.uniform(-30, 30), rng.uniform(-82, 90)
        for _ in range(rng.randint(per - 1, per + 2)):
            x, z = cx + rng.gauss(0, 1.8), cz + rng.gauss(0, 1.8)
            y = ground_y(x, z)
            if y is None or not is_clear(x, z, 0.8) or not inside(x, z, 1.5): continue
            foliage[kind].append([R(x), R(y), R(z), R(rng.uniform(smin, smax)), R(rng.uniform(0, 360))])

# The landing gully was a bare lawn: plants thick along both walls and at the corners of the trunk and the old wall,
# the middle (|x| < 3) left clear for the walk. Own random stream, so the rest of the level doesn't reshuffle.
lrng = random.Random(707)
landing_dress = []
for kind, n, smin, smax in (("broadleaf", 30, 0.8, 1.3), ("bush", 22, 0.9, 1.5), ("fern", 44, 0.8, 1.3), ("grass", 50, 0.9, 1.4)):
    for _ in range(n):
        side = lrng.choice((-1, 1))
        x, z = side * lrng.uniform(3.4, 8.4), lrng.uniform(-84, -59.5)
        if abs(z + 67) < 1.0 and abs(x) < 8.6: continue                       # not inside the trunk
        y = ground_y(x, z)
        if y is None or not is_clear(x, z, 0.6): continue
        foliage[kind].append([R(x), R(y), R(z), R(lrng.uniform(smin, smax)), R(lrng.uniform(0, 360))])
for _ in range(22):
    x, z = lrng.choice((-1, 1)) * lrng.uniform(3.5, 8.0), lrng.uniform(-83, -60)
    if abs(z + 67) < 1.2 or not is_clear(x, z, 0.5): continue
    landing_dress.append({"shape": lrng.choice(["groundcover", "groundcover", "groundcover"]), "position": [R(x), 0, R(z)],
                          "radius": R(lrng.uniform(1.0, 2.2)), "count": lrng.randint(10, 20)})
decor.append(("The landing: ground cover and stones along the gully walls", landing_dress))

# ============================================================ the jungle proper
# The level read as lawns with plants round the edges. A jungle is layers: undergrowth everywhere but the way
# through (thinning toward the middle), more trees standing back from the route, and vines hanging out of the
# canopy. Its own random stream (the rest of the level keeps its exact layout). Plants never collide (the player
# parts them); the new trees do, so they stay off the middle and away from edges, set pieces, ledges and glints.
jrng = random.Random(2026)
EDGES = (-41, -23, -6, 19, 29, 37, 43, 51)   # where the ground steps (river, cliff, chasm, ravine, temple)
def near_edge(z, m): return any(abs(z - e) < m for e in EDGES)
glint_spots = [(15.6, -50.2), (-22.6, -35.0), (17.2, 13.2), (9.0, 24.0), (6.0, 40.0), (14.5, 80.5), (-7.0, 76.5), (26.0, -44.0)]
def near_glint(x, z, m): return any(math.hypot(x - gx, z - gz) < m for gx, gz in glint_spots)

# More trees, back from the route: |x| >= 10, spaced like a forest, never by a ledge or a glint.
jungle_trees = []
for _ in range(900):
    x, z = jrng.choice((-1, 1)) * jrng.uniform(8, W - 4), jrng.uniform(-82, 90)
    y = ground_y(x, z)
    if not inside(x, z, 3): continue
    if y is None or near_edge(z, 3.5) or near_glint(x, z, 4) or not is_clear(x, z, 3): continue
    if any(math.hypot(x - t["position"][0], z - t["position"][2]) < 3.4 for t in trees + jungle_trees): continue
    t = jrng.uniform(0.8, 1.5); h = jrng.uniform(13, 22)
    jungle_trees.append(box([R(x), R(y + h / 2), R(z)], [R(t), R(h), R(t)], jrng.choice(BARK), "tree", tag="tree", blocksCamera=False))
sections.append(("The jungle proper: more trees, back from the route", jungle_trees))

# Undergrowth on a jittered grid over all the ground, thick at the sides and thinning to bare earth down the middle.
for gx in [-W + 2 + 1.5 * i for i in range(int((2 * W - 3) / 1.5))]:
    for gz in [-82 + 1.5 * i for i in range(int(173 / 1.5))]:
        x, z = gx + jrng.uniform(-0.7, 0.7), gz + jrng.uniform(-0.7, 0.7)
        y = ground_y(x, z)
        if y is None or near_edge(z, 1.2) or not is_clear(x, z, 0.8) or not inside(x, z, 1.0): continue
        side = min(1.0, max(0.0, (abs(x) - 3.0) / 8.0))                      # 0 down the middle, 1 from |x| = 11
        if jrng.random() > 0.28 + 0.52 * side: continue                    # never a solid carpet: gaps of earth between
        r = jrng.random()
        # Mostly ferns and grass; the big-leafed bushes were a sea of giant flat leaves, so only a few, as accents.
        kind = "fern" if r < 0.45 else "grass" if r < 0.72 else "broadleaf" if r < 0.92 else "bush"
        foliage[kind].append([R(x), R(y), R(z), R(jrng.uniform(0.75, 1.15) * (0.85 + 0.3 * side)), R(jrng.uniform(0, 360))])

# Vines hanging straight out of the canopy, a few to every tree, ending at all heights above the ground.
hanging = []
for t in trees + jungle_trees:
    tx, ty0, tz, th = t["position"][0], t["position"][1] - t["size"][1] / 2, t["position"][2], t["size"][1]
    for _ in range(jrng.randint(1, 3)):
        a = jrng.uniform(0, math.tau); off = jrng.uniform(1.2, 3.5)
        x, z = tx + math.cos(a) * off, tz + math.sin(a) * off
        top = ty0 + th * jrng.uniform(0.6, 0.8); bottom = ty0 + jrng.uniform(0.6, 4.5)
        mid = (top + bottom) / 2
        hanging.append({"shape": "rope", "points": [[R(x), R(top), R(z)], [R(x + jrng.uniform(-0.15, 0.15)), R(mid), R(z + jrng.uniform(-0.15, 0.15))], [R(x), R(bottom), R(z)]],
                        "radius": R(jrng.uniform(0.02, 0.045)), "color": jrng.choice(["#3A5224", "#4A5A2A", "#33461F", "#55603A"])})
decor.append(("The jungle proper: vines hanging out of the canopy", hanging))

# The floor between the plants was dead flat: fallen logs and mossy boulders, off the route (|x| >= 7), solid,
# low enough to step round or hop, never by a ledge, a glint or a tree.
floor_bits = []
standing = trees + jungle_trees
def room_for(x, z, r): return all(math.hypot(x - t["position"][0], z - t["position"][2]) > r for t in standing + floor_bits)
for _ in range(260):
    x, z = jrng.choice((-1, 1)) * jrng.uniform(7, W - 3), jrng.uniform(-82, 90)
    y = ground_y(x, z)
    if not inside(x, z, 2.5): continue
    if y is None or near_edge(z, 3) or near_glint(x, z, 3.5) or not is_clear(x, z, 2): continue
    if jrng.random() < 0.4:
        L, d = jrng.uniform(4, 8), jrng.uniform(0.55, 0.85)
        along_x = jrng.random() < 0.5
        size = [L, d, d * 1.1] if along_x else [d * 1.1, d, L]
        if not room_for(x, z, L / 2 + 1.2): continue
        floor_bits.append(box([R(x), R(y + d / 2), R(z)], [R(v) for v in size], BARK[1], tag="jungle-log", surface="bark",
                              model="fallen_log", **({} if along_x else {"turn": 1})))
    else:
        w, h, dd = jrng.uniform(1.0, 2.4), jrng.uniform(0.6, 1.5), jrng.uniform(1.0, 2.2)
        if not room_for(x, z, max(w, dd) / 2 + 1.2): continue
        floor_bits.append(box([R(x), R(y + h / 2), R(z)], [R(w), R(h), R(dd)], jrng.choice(ROCK), "rock", tag="jungle-boulder"))
sections.append(("The jungle proper: fallen logs and mossy boulders off the route", floor_bits))

# More sunbeams breaking through the canopy along the way.
more_shafts = []
for _ in range(10):
    x, z = jrng.choice((-1, 1)) * jrng.uniform(3, 12), jrng.uniform(-80, 88)
    y = ground_y(x, z)
    if y is None or near_edge(z, 2): continue
    more_shafts.append({"shape": "lightshaft", "points": [[R(x + 4), R(y + 24), R(z - 3)], [R(x), R(y), R(z)]], "radius": R(jrng.uniform(1.6, 2.6)), "color": "#FFF0C01C"})
decor.append(("The jungle proper: more sunbeams through the canopy", more_shafts))

# ============================================================ the temple, overgrown
# The pyramid was three plain tiers. All of this is walk-through dressing (no collision, no ledges, the camera
# ignores it), so the climb is exactly what it was: a broken roof comb on the shrine, carved friezes round each
# tier, a strangler fig growing out of the back corner with its roots poured over the stone, vines down the faces.
trng = random.Random(4242)
temple_dress = []
for x0, x1, h in ((-4.2, -1.6, 2.8), (-1.0, 1.0, 3.6), (1.6, 4.2, 2.2)):      # the roof comb, broken unevenly
    temple_dress.append(walk_through(span(x0, x1, T + 14, T + 14 + h, 66.8, 69.2, STONE[1], "ruin", tag="temple-comb")))
temple_dress.append(walk_through(span(-5.3, 5.3, T + 14, T + 14.35, 60.7, 75.3, STONE[2], tag="temple-cornice", surface="stone")))
for (hx, z0, z1, y0) in ((16, 52, 84, T), (12, 55, 81, T + 3), (8, 58, 78, T + 6)):   # a frieze band round each tier
    band = (y0 + 1.0, y0 + 1.9)
    x = -hx + 0.3
    while x < hx - 0.6:                                   # the front face
        w = trng.uniform(0.9, 1.6)
        out = trng.choice((0.05, 0.1, 0.14))
        temple_dress.append(walk_through(span(x, min(x + w - 0.08, hx - 0.3), band[0], band[1], z0 - out, z0 + 0.02,
                                              trng.choice(STONE + [MOSSY]), tag="temple-frieze", surface="stone")))
        x += w
    for sx in (-1, 1):                                    # the sides
        z = z0 + 0.3
        while z < z1 - 0.6:
            w = trng.uniform(0.9, 1.6); out = trng.choice((0.05, 0.1, 0.14))
            xa, xb = (hx - 0.02, hx + out) if sx > 0 else (-hx - out, -hx + 0.02)
            temple_dress.append(walk_through(span(xa, xb, band[0], band[1], z, min(z + w - 0.08, z1 - 0.3),
                                                  trng.choice(STONE + [MOSSY]), tag="temple-frieze", surface="stone")))
            z += w
# The strangler fig on the back-left corner of the first tier (away from the route and from glint 6, back-right).
fig = (-14.0, T + 3, 81.5)
temple_dress.append(walk_through(box([fig[0], fig[1] + 9, fig[2]], [1.8, 18, 1.8], BARK[0], "tree", tag="temple-fig")))
roots = []
for k in range(9):
    a = -math.pi * 0.1 + k / 8 * math.pi * 1.2 + trng.uniform(-0.15, 0.15)   # fanning out to the south and the west
    dx, dz = math.cos(a + math.pi), -math.sin(a)
    start = [fig[0] + dx * 0.6, fig[1] + 1.4, fig[2] + dz * 0.6]
    edge_x = fig[0] + dx * 2.2; edge_z = fig[2] + dz * 2.2
    pts = [start, [edge_x, fig[1] + 0.25, edge_z]]
    if abs(edge_x) > 15.5 or edge_z > 83.5:          # pours over the tier's edge, down the face, onto the ground
        pts += [[edge_x + dx * 0.6, fig[1] - 1.5, edge_z + dz * 0.6], [edge_x + dx * 1.4, T + 0.1, edge_z + dz * 1.4]]
    else:
        pts += [[edge_x + dx * 1.5, fig[1] + 0.12, edge_z + dz * 1.5]]
    roots.append({"shape": "rope", "points": [[R(v) for v in p] for p in pts], "radius": R(trng.uniform(0.12, 0.26)), "color": trng.choice(BARK)})
drape = []
for (hx, z0, z1, top) in ((16, 52, 84, T + 3), (12, 55, 81, T + 6), (8, 58, 78, T + 9)):
    for _ in range(14):
        side = trng.random()
        length = trng.uniform(1.0, 2.8)
        if side < 0.5: x, z = trng.uniform(-hx + 0.5, hx - 0.5), z0 - 0.04
        else: x, z = (hx + 0.04) * (1 if side < 0.75 else -1), trng.uniform(z0 + 0.5, z1 - 0.5)
        if abs(x) < 2 and z < 60: continue                # keep the middle of the front clear (the climbing line)
        drape.append({"shape": "rope", "points": [[R(x), R(top), R(z)], [R(x), R(top - length * 0.5), R(z)], [R(x), R(top - length), R(z)]],
                      "radius": R(trng.uniform(0.03, 0.05)), "color": trng.choice(["#3A5224", "#4A5A2A", "#33461F"])})
for (hx, z0, z1, top) in ((16, 52, 84, T + 3), (12, 55, 81, T + 6)):          # plants rooted on the tiers, at the back and sides
    for _ in range(30):
        x, z = trng.uniform(-hx + 0.4, hx - 0.4), trng.uniform(z0 + 0.4, z1 - 0.4)
        inner = 12 if top == T + 3 else 8
        if abs(x) < inner - 0.5 and z0 + 3 < z < z1 - 3 + 0: continue     # only on the open rim of each tier
        if abs(x) < 2.5 and z < z0 + 3: continue                          # not on the climbing line
        foliage[trng.choice(["fern", "grass", "broadleaf"])].append([R(x), R(top), R(z), R(trng.uniform(0.6, 1.1)), R(trng.uniform(0, 360))])
sections.append(("The temple, overgrown: roof comb, friezes, a strangler fig (all walk-through dressing)", temple_dress))

# ============================================================ the river banks
# The grass met the water in a dead-straight line. Small stones half sunk at the waterline (walk-through: they must
# never become a way across that skips the stones and the vine), reeds standing in the shallows, a thick fringe of
# grass and leaning leaves on the banks. Never at the two crossings (stones at x 0, fallen tree at x 18).
brng = random.Random(5151)
bank_dress = []
WATER_Y = -0.4
for bank, into in ((-41.0, 1), (-23.0, -1)):      # into: which way the water is from the bank edge
    x = -23.5
    while x < right_at(bank) - 1:
        step = brng.uniform(0.5, 1.3)
        if abs(x) > 3.5 and abs(x - 18) > 3 and abs(abs(x) - 5.4) > 1.2:
            r = brng.random()
            if r < 0.35:                                           # a stone at the waterline
                w, h, d = brng.uniform(0.5, 1.2), brng.uniform(0.45, 0.85), brng.uniform(0.5, 1.0)
                zc = bank + into * brng.uniform(0.1, 0.5)
                bank_dress.append(walk_through(box([R(x), R(WATER_Y - 0.25 + h / 2), R(zc)], [R(w), R(h), R(d)], brng.choice(ROCK), "rock", tag="bank-stone")))
            if r > 0.25:                                           # reeds in the shallows
                foliage["grass"].append([R(x + brng.uniform(-0.3, 0.3)), WATER_Y, R(bank + into * brng.uniform(0.2, 1.0)), R(brng.uniform(0.7, 1.2)), R(brng.uniform(0, 360))])
            zb = bank - into * brng.uniform(0.2, 1.4)              # on the bank, just back from the edge
            kind = "grass" if brng.random() < 0.55 else "broadleaf" if brng.random() < 0.6 else "fern"
            foliage[kind].append([R(x + brng.uniform(-0.3, 0.3)), 0, R(zb), R(brng.uniform(0.8, 1.4)), R(brng.uniform(0, 360))])
        x += step
sections.append(("The river banks: stones at the waterline (walk-through)", bank_dress))
decor.append(("The temple, overgrown: the fig's roots over the stone, vines down the tiers", roots + drape))

# ============================================================ landmarks: one of each, seen from far, never repeated
# (docs/inbound-shovel-tips.md, "Keep players oriented"). Somebody came this way before you: their riverboat lies
# wrecked in the river, their camp is abandoned at the foot of the cliff. A giant kapok on the cliff top stands over
# the whole canopy, and carved way-stones mark the two forks. Story told by things, not words: no new lines.
# All walk-through where it could open a new way (the wreck, the stones), so the routes are exactly what they were.
mrng = random.Random(8181)
landmarks = []
props = []
# The wreck: an old riverboat, half sunk mid-river east of the stones, its wheelhouse still above the water.
landmarks.append({"shape": "model", "position": [11.2, -2.75, -33.2], "size": [9.5, 2.7, 3.9], "model": "boat_hull", "turn": 1, "color": "#5E5240"})   # only its rim above the water
landmarks.append({"shape": "model", "position": [13.6, -1.3, -33.1], "size": [2.4, 2.3, 2.6], "model": "boat_wheelhouse", "turn": 1, "color": "#6B6150"})   # half under
# Years in the river: vines from the bank trees draped over it, ferns rooted on its rotten deck.
for vx in (8.6, 11.0, 13.9):
    landmarks.append({"shape": "rope", "points": [[vx - 0.4, 1.6, -36.0], [vx, 0.55, -34.6], [vx + 0.2, 0.42, -33.2], [vx - 0.1, 0.5, -31.8], [vx + 0.3, -0.35, -30.9]],
                      "radius": 0.05, "color": "#3A5224"})
for (fx, fz) in ((7.8, -33.6), (9.9, -32.7), (12.0, -33.8)):
    landmarks.append({"shape": "fern", "position": [fx, 0.35, fz], "radius": 0.8, "count": 6, "seed": int(fx * 100)})
landmarks.append({"shape": "cylinder", "position": [11.2, -0.39, -33.2], "radius": 4.8, "height": 0.02, "color": "#E8F0EE40", "outline": False})   # foam round it
# The camp: a tarp on poles, crates, fuel drums, a cold fire ring, a lamp left burning low.
CX, CZ = -11.5, -15.5
for (px, pz) in ((-1.8, -1.5), (1.8, -1.5), (-1.8, 1.5), (1.8, 1.5)):
    props.append(walk_through(box([CX + px, 1.1, CZ + pz], [0.12, 2.2, 0.12], BARK[0], tag="camp-pole", surface="bark")))
props.append(walk_through(span(CX - 2.1, CX + 2.1, 2.2, 2.26, CZ - 1.8, CZ + 1.8, "#8C8467", tag="camp-tarp")))
# The camp's gear is real physics (Core/RigidBodies.cs): walk into the crates and they shove along, knock the top one
# off, shoot a drum and it jumps. Light: the crates are half empty, the drums and the tank empty.
props += [box([CX - 1.0, 0.45, CZ + 0.9], [1.3, 0.9, 1.0], "#8E6A44", tag="camp-crate", model="crate", dynamic=True, mass=40),
          box([CX - 1.0, 1.25, CZ + 0.9], [0.9, 0.7, 0.8], "#9C7A4E", tag="camp-crate", model="crate", dynamic=True, mass=20),
          box([CX + 1.1, 0.4, CZ + 1.0], [1.1, 0.8, 0.9], "#8E6A44", tag="camp-crate", model="crate", dynamic=True, mass=35),
          box([CX + 2.6, 0.55, CZ - 0.4], [0.8, 1.1, 0.8], "#5B6650", tag="camp-drum", model="barrel", dynamic=True, mass=25),
          box([CX + 2.7, 0.5, CZ + 0.7], [0.75, 1.0, 0.75], "#6B5B45", tag="camp-drum", model="barrel", dynamic=True, mass=25),
          box([CX - 2.7, 0.45, CZ - 0.9], [1.4, 0.9, 0.7], "#57604E", tag="camp-tank", model="gas_tank", dynamic=True, mass=60)]
landmarks.append({"shape": "pebbles", "position": [CX + 0.6, 0, CZ - 3.6], "radius": 0.75, "count": 11, "seed": 81})   # the fire ring
for k in range(2):
    props.append(walk_through(box([CX + 0.6 + (k - 0.5) * 0.3, 0.12, CZ - 3.6], [1.1, 0.22, 0.22], BARK[1], tag="camp-firewood", model="fallen_log", turn=k)))
landmarks.append({"shape": "lantern", "position": [CX + 1.8, 1.55, CZ - 1.5], "radius": 4.5, "color": "#FFC07A"})   # hung on a tarp pole (the crates move)
# The giant kapok on the cliff top: the tallest thing in the jungle, its buttress roots spread over the ground.
KX, KZ = -16.0, 11.0
props.append(box([KX, P1 + 20, KZ], [3.6, 40, 3.6], BARK[0], "tree", tag="kapok", blocksCamera=False))   # twice the jungle's height
for k in range(8):
    a = k / 8 * math.tau + mrng.uniform(-0.2, 0.2); dx, dz = math.cos(a), math.sin(a)
    landmarks.append({"shape": "rope", "points": [[R(KX + dx * 1.2), R(P1 + 3.2), R(KZ + dz * 1.2)], [R(KX + dx * 2.2), R(P1 + 1.0), R(KZ + dz * 2.2)], [R(KX + dx * 3.6), R(P1 + 0.1), R(KZ + dz * 3.6)]],
                      "radius": R(mrng.uniform(0.28, 0.42)), "color": BARK[0]})
# Way-stones at the forks: the river (the stones, or the fallen tree east) and the cliff (the carvings, or the stairs).
for (wx, wz, wy) in ((4.6, -44.6, 0.0), (15.2, -44.8, 0.0), (9.6, -10.6, 0.0)):
    props.append(walk_through(box([wx, wy + 0.8, wz], [0.6, 1.6, 0.6], STONE[1], "ruin", tag="way-stone", model="pillar_broken")))
    landmarks.append({"shape": "glyphs", "position": [wx, wy + 0.95, wz - 0.31], "size": [0.45, 0.9, 0.06], "color": "#A39D84", "seed": int(wx * 10 + 500)})
# Banana plants: big ragged leaves, a different silhouette from everything else, in a few clumps beside the way.
for _ in range(60):
    if sum(1 for d in landmarks if d.get("model") == "plant_banana") >= 16: break
    x, z = mrng.choice((-1, 1)) * mrng.uniform(3.8, 12), mrng.uniform(-56, 44)
    y = ground_y(x, z)
    if y is None or near_edge(z, 2) or not inside(x, z, 2) or not is_clear(x, z, 1.5) or near_glint(x, z, 3): continue
    for _ in range(mrng.randint(1, 3)):
        bx, bz = x + mrng.uniform(-1.2, 1.2), z + mrng.uniform(-1.2, 1.2)
        hgt = mrng.uniform(2.4, 3.6)
        landmarks.append({"shape": "model", "position": [R(bx), y, R(bz)], "size": [R(hgt * 0.7), R(hgt), R(hgt * 0.7)], "model": "plant_banana", "turn": mrng.randint(0, 3)})
sections.append(("Landmarks: the camp of the expedition before you, the giant kapok, way-stones at the forks", props))
decor.append(("Landmarks: the wrecked riverboat, the camp's fire and lamp, the kapok's roots, carvings, banana plants", landmarks))
# ============================================================ more life: lianas through the canopy, the river's surface
# The lianas were only strung between the first few trees (most now stand outside the valley): string them between
# all the trees, near neighbours at similar heights. And the river was one flat sheet: lily pads and floating leaves
# in the slack water along the banks, never on the crossings.
qrng = random.Random(6262)
canopy = []
all_trees = [t for t in trees + jungle_trees if t["tag"] == "tree"]
tops = [(t["position"][0], t["position"][1] - t["size"][1] / 2, t["position"][2], t["size"][1]) for t in all_trees]
pairs = [(a, b) for i, a in enumerate(tops) for b in tops[i + 1:] if 4 < math.hypot(a[0] - b[0], a[2] - b[2]) < 11 and abs(a[1] - b[1]) < 1]
qrng.shuffle(pairs)
for a, b in pairs[:70]:
    ya, yb = a[1] + a[3] * qrng.uniform(0.45, 0.7), b[1] + b[3] * qrng.uniform(0.45, 0.7)
    mid = [(a[0] + b[0]) / 2, min(ya, yb) - qrng.uniform(1.0, 2.5), (a[2] + b[2]) / 2]   # sagging between them
    canopy.append({"shape": "liana", "points": [[R(a[0]), R(ya), R(a[2])], [R(v) for v in mid], [R(b[0]), R(yb), R(b[2])]],
                   "radius": R(qrng.uniform(0.035, 0.07)), "color": qrng.choice(["#3A5224", "#4A5A2A", "#33461F", "#55603A"])})
for bank, into in ((-41.0, 1), (-23.0, -1)):
    for _ in range(40):
        x = qrng.uniform(-22, right_at(bank) - 2)
        if abs(x) < 3.5 or abs(x - 18) < 3 or abs(abs(x) - 5.4) < 1.5 or 6 < x < 16.5: continue   # the crossings, the vine trees, the wreck
        z = bank + into * qrng.uniform(0.6, 3.5)
        canopy.append({"shape": "cylinder", "position": [R(x), -0.385, R(z)], "radius": R(qrng.uniform(0.25, 0.55)), "height": 0.015,
                       "color": qrng.choice(["#3E5A2A", "#4A6630", "#55702F", "#6B6A34"]), "outline": False})
decor.append(("More life: lianas through the canopy, lily pads and leaves on the slack water", canopy))
# The cliff foot was a bare lawn: kept clear of anything solid (the movement tests run and jump across it), but plants
# don't collide (you walk through them, they part), so a meadow of ferns and grass, thinning toward the path.
for gx in [-17 + 1.4 * i for i in range(int(52 / 1.4))]:
    for gz in [-22 + 1.4 * i for i in range(int(13 / 1.4))]:
        x, z = gx + qrng.uniform(-0.6, 0.6), gz + qrng.uniform(-0.6, 0.6)
        if not inside(x, z, 1.5) or abs(x - (-2 + (z + 14) * 0.1)) < 2.8: continue   # the trail up to the climb
        if x > 12 and z > -10.2: continue                                            # the stairway and its rubble
        if math.hypot(x - CX, z - CZ) < 4.0 or math.hypot(x - 9.6, z + 10.6) < 1.2: continue   # the camp, the way-stone
        near_path = min(1.0, max(0.0, (abs(x) - 3) / 7))
        if qrng.random() > 0.25 + 0.45 * near_path: continue
        r = qrng.random()
        kind = "fern" if r < 0.45 else "grass" if r < 0.8 else "broadleaf"
        foliage[kind].append([R(x), 0, R(z), R(qrng.uniform(0.75, 1.15)), R(qrng.uniform(0, 360))])
# ============================================================ the north half, dressed
# The chasm's climbing wall was one flat 16 m panel and the ravine's two the same: carved blocks jutting out between
# their lips like the cliff's. The temple's sides were long plain faces over bare ground: fallen blocks and rubble
# along their foot, ferns and grass, and more vines down them. All walk-through; every climb is what it was.
krng = random.Random(7373)
north_dress = []
carved_blocks(-8, 8, 0, P1, face=28.4, facing=-1, into=north_dress)        # the chasm's far wall (faces south)
carved_blocks(-14, -6, 3.5, P1, face=42.4, facing=-1, into=north_dress)    # the ravine's far wall
carved_blocks(-14, -6, 3.5, P1, face=37.6, facing=1, into=north_dress)     # the ravine's near wall (faces north)
north_green = []
for x in range(-7, 8, 2):                                                   # roots hanging down the chasm wall
    if krng.random() < 0.7:
        length = krng.uniform(2.5, 7)
        north_green.append({"shape": "rope", "points": [[x + krng.uniform(-0.4, 0.4), P1, 28.32], [x + krng.uniform(-0.3, 0.3), P1 - length * 0.5, 28.26], [x + krng.uniform(-0.3, 0.3), P1 - length, 28.3]],
                            "radius": R(krng.uniform(0.03, 0.06)), "color": krng.choice(["#3A5224", "#4A5A2A", "#5A4A30"])})
for _ in range(16):                                                         # the chasm floor: plants, stones, leaf litter
    x, z = krng.uniform(-10, 10), krng.uniform(20, 27.6)
    if abs(x) < 2.2 or math.hypot(x - 9, z - 24) < 1.5: continue
    north_green.append({"shape": krng.choice(["fern", "groundcover", "pebbles", "grass"]), "position": [R(x), 0, R(z)], "radius": R(krng.uniform(0.7, 1.4)), "count": krng.randint(6, 24)})
for (hx, z0, z1, base) in ((16, 52, 84, T), (12, 55, 81, T + 3)):           # the temple's sides
    for sx in (-1, 1):
        z = z0 + 2
        while z < z1 - 1:
            r = krng.random()
            if r < 0.35:                                                    # a fallen block, half sunk in the ground
                w = krng.uniform(1.0, 1.8)
                north_dress.append(walk_through(box([R(sx * (hx + krng.uniform(0.6, 1.4))), R(base + w * 0.3), R(z)], [R(w), R(w * 0.8), R(w * 0.9)],
                                                    krng.choice(STONE), "ruin", tag="temple-fallen-block", model="carved_block", turn=krng.randint(0, 3))))
            elif r < 0.55:
                north_dress.append(walk_through(box([R(sx * (hx + krng.uniform(0.6, 1.6))), R(base + 0.3), R(z)], [1.4, 0.6, 1.1], krng.choice(STONE), "ruin", tag="rubble", model="rubble", turn=krng.randint(0, 3))))
            if base == T:                                                   # plants at the foot of the first tier
                kind = krng.choice(["fern", "fern", "grass", "broadleaf"])
                foliage[kind].append([R(sx * (hx + krng.uniform(0.4, 2.4))), base, R(z + krng.uniform(-1, 1)), R(krng.uniform(0.8, 1.2)), R(krng.uniform(0, 360))])
            length = krng.uniform(1.2, 2.8)                                 # vines down the side
            vx = sx * (hx + 0.05)
            north_green.append({"shape": "rope", "points": [[R(vx), base + 3, R(z)], [R(vx), R(base + 3 - length * 0.5), R(z + 0.1)], [R(vx), R(base + 3 - length), R(z)]],
                                "radius": R(krng.uniform(0.03, 0.05)), "color": krng.choice(["#3A5224", "#4A5A2A", "#33461F"])})
            z += krng.uniform(2.2, 3.6)
for (x, y, z) in ((3.5, 0, 24.5), (-9, 3.5, 40)):                          # sunbeams down into the chasm and the ravine
    north_green.append({"shape": "lightshaft", "points": [[R(x + 4), R(y + 24), R(z - 3)], [R(x), R(y), R(z)]], "radius": 2.4, "color": "#FFF0C024"})
sections.append(("The north half, dressed: carved blocks on the chasm and ravine walls, fallen stone round the temple", north_dress))
decor.append(("The north half, dressed: roots down the chasm wall, its floor's plants, vines down the temple's sides", north_green))
# ============================================================ write it
out = [
    "// Jungle: \"Searching for El Dorado\". Made by Art/gen_jungle.py (edit that, not this file, then run it again).",
    "// Ashore after the boat; jump the trunk, climb the old wall; cross the river by the stones and the vine (or the",
    "// fallen tree); climb the carved cliff (or take the stairs); cross the crumbling bridge; swing over the ravine;",
    "// climb the temple and go in. Eight glints off the path. Checkpoints at every area.",
    "{",
    '  "name": "Searching for El Dorado",',
    '  "startSubtitle": "Made it ashore. No boat, no radio. The temple has to be north, past the falls.",',
    '  "startSubtitleId": "jungle_level.start",',
    '  "skyColor": "#B8CAC2",', '  "skyTopColor": "#86A9C4",',
    '  "waterLevel": -0.4,', '  "waveScale": 0.06,', '  "waterDeepColor": "#2C4A3C",', '  "waterShallowColor": "#4E7A60",',
    '  // Sunlight through the canopy. Neutral shade and little haze, so things keep their own colours (all-green',
    '  // light, thick mist, sunbeams and bloom made everything one yellow-green blur).',
    '  "lighting": { "sunDirection": [0.35, 0.85, 0.3], "sunColor": "#FFE2B0", "sunStrength": 1.0,',
    '                "ambientColor": "#8E9EA0", "exposure": 1.2, "fogStart": 45, "fogEnd": 190, "sunShafts": 0.2, "bloom": 0.15, "saturation": 1.05, "contrast": 1.04,',
    '                "groundCalm": 0.75, "moss": 0.8, "mist": 0.15, "mistHeight": 1.4, "mistFloor": 0, "mistColor": "#D8DAD4" },',
    '  "ambience": "jungle",',
    f'  "playerSpawn": [{spawn[0]}, {spawn[1]}, {spawn[2]}],', '  "playerSpawnYawDegrees": 0,',
    f'  "glints": {j(glints)},',
    f'  "foliage": {j(foliage)},',
    "", '  "boxes": [']
for title, items in sections:
    out.append(f"    // {title}")
    out += [f"    {j(it)}," for it in items]
out += ["  ],", "", '  "decor": [']
for title, items in decor:
    out.append(f"    // {title}")
    out += [f"    {j(it)}," for it in items]
out += ["  ],", "}"]
open(sys.argv[1], "w").write("\n".join(out) + "\n")
print("boxes", sum(len(i) for _, i in sections), "decor", sum(len(i) for _, i in decor), "trees", len(trees),
      "foliage", sum(len(v) for v in foliage.values()))
