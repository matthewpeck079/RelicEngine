import json, math, random, sys
rng = random.Random(1532)
R = lambda v: round(v, 2)
def j(o): return json.dumps(o, separators=(", ", ": "))
def path_x(z): return 4.0 * math.sin(z / 14.0)

sections = []
foot = []
def box(p, s, color, style="box", climb=False, tag="", track=True, extra=None):
    b = {"position": [R(v) for v in p], "size": [R(v) for v in s], "color": color}
    if style != "box": b["style"] = style
    if climb: b["climbable"] = True
    if tag: b["tag"] = tag
    if extra: b.update(extra)
    if track: foot.append((p[0], p[2], max(s[0], s[2]) * 0.55))
    return b

ROCK = ["#7C7666", "#857E6C", "#6F6A5C", "#8D8572", "#77735F"]
STONE = ["#8A8670", "#7F7B66", "#918C75"]
DARK = "#4A4639"

sections.append(("Ground, split by the stream channel (the stream bed is below the water)", [
    box([0, -0.5, -36.25], [120, 1, 47.5], "#3F4A27", tag="ground", track=False, extra={"surface": "ground"}),
    box([0, -0.5, 31.25], [120, 1, 77.5], "#3F4A27", tag="ground", track=False, extra={"surface": "ground"}),
    box([0, -1.4, -10], [120, 1, 5], "#4A4A36", tag="stream-bed", track=False, extra={"surface": "rock"}),
]))
stones = []
for z in (-11.7, -10.0, -8.3):
    x = path_x(z) + rng.uniform(-0.3, 0.3)
    stones.append(box([x, -0.38, z], [1.4, 1.05, 1.2], rng.choice(ROCK), "rock", tag="stepping-stone", track=False))
banks = []
for side_z in (-12.9, -7.1):
    x = -11
    while x < 30:
        w = rng.uniform(1.2, 2.6)
        if abs(x - path_x(side_z)) > 2.2:
            banks.append(box([x, -0.1, side_z + rng.uniform(-0.2, 0.2)], [w, rng.uniform(0.5, 0.9), rng.uniform(0.9, 1.4)],
                             rng.choice(ROCK), "rock", tag="bank-rock", track=False))
        x += w + rng.uniform(0.6, 2.5)
sections.append(("Stepping stones across the stream (or just wade through)", stones))
sections.append(("Rocks along the stream banks", banks))

cliff = [box([-19, 7.5, -10], [14, 16, 28], "#6E6B5C", tag="cliff", extra={"blocksCamera": True, "surface": "rock"})]
for (y, z) in ((1.5, -20), (4, -3), (9, -16), (12.5, -4), (2.5, -14.5), (6, 0.5)):
    cliff.append(box([-12.2 + rng.uniform(-0.4, 0.3), y, z], [rng.uniform(2.5, 4), rng.uniform(2.5, 4.5), rng.uniform(3, 5)],
                     rng.choice(ROCK), "rock", tag="cliff-rock", track=False))
foot.append((-19, -10, 15))
sections.append(("The cliff on the left, where the waterfall comes down", cliff))

def scatter_rocks(n, zmin, zmax, wmin, wmax, hmin, hmax, title, climb_every=0):
    out = []; tries = 0
    while len(out) < n and tries < 4000:
        tries += 1
        x, z = rng.uniform(-27, 27), rng.uniform(zmin, zmax)
        w, d = rng.uniform(wmin, wmax), rng.uniform(wmin * 0.8, wmax * 0.8)
        if abs(x - path_x(z)) < 3.2 + w / 2: continue
        if x < -10 and -26 < z < 6: continue
        if any(math.hypot(x - fx, z - fz) < fr + max(w, d) * 0.55 for fx, fz, fr in foot): continue
        if math.hypot(x - path_x(-46), z + 46) < 5: continue
        h = rng.uniform(hmin, hmax)
        climb = climb_every and len(out) % climb_every == 0 and h > 2.6
        out.append(box([x, h / 2, z], [w, h, d], rng.choice(ROCK), "rock", climb=climb, tag="boulder"))
    sections.append((title, out))
scatter_rocks(14, -54, -15, 2, 6, 1, 3.6, "Boulders around the clearing")
slabs = []
for (z, side, w, h, d) in ((-1, 1, 6.5, 0.9, 4), (5, -1, 7, 1.1, 4.5), (11, 1, 5.5, 0.8, 3.5)):
    x = path_x(z) + side * 5.2
    slabs.append(box([x, h / 2, z], [w, h, d], rng.choice(ROCK), "rock", tag="slab"))
sections.append(("Big flat rock slabs past the stream", slabs))
scatter_rocks(12, -5, 15, 2.5, 7, 1.2, 4.2, "Boulder field", climb_every=3)

ruins = [
    box([0, 1.6, 29], [44, 3.2, 22], STONE[0], "ruin", climb=True, tag="ruin-terrace", track=False),
    box([17, 0.55, 15.4], [3, 1.1, 1.6], STONE[1], "ruin", tag="ruin-step", track=False),
    box([17, 1.1, 17.0], [3, 2.2, 1.6], STONE[1], "ruin", tag="ruin-step", track=False),
]
foot.append((0, 29, 23)); foot.append((17, 16, 2))
sections.append(("Ancient wall and terrace: climb the front edge, or take the crumbling steps on the right", ruins))
terrace = [
    box([-5, 4.1, 24], [2.6, 1.8, 1.6], STONE[2], "ruin", tag="carved-block", track=False, extra={"model": "carved_block"}),
    box([8, 4.7, 30], [1.2, 3, 1.2], STONE[1], "ruin", tag="broken-pillar", track=False, extra={"model": "pillar_broken"}),
    box([-9, 4.2, 33], [1.2, 2, 1.2], STONE[1], "ruin", tag="broken-pillar", track=False, extra={"model": "pillar_broken"}),
    box([12, 5.2, 36], [1.2, 4, 1.2], STONE[1], "ruin", tag="broken-pillar", track=False, extra={"model": "pillar_broken"}),
    box([-14, 3.6, 22], [2.2, 0.8, 1.4], STONE[2], "ruin", tag="rubble", track=False, extra={"model": "rubble"}),
    box([15, 3.55, 27], [1.6, 0.7, 1.2], STONE[2], "ruin", tag="rubble", track=False, extra={"model": "rubble"}),
]
sections.append(("On the terrace: a carved stone block, broken pillars and rubble", terrace))
facade = [
    box([-11.75, 9.2, 41], [20.5, 12, 2], STONE[0], "ruin", tag="temple-front", track=False),
    box([11.75, 9.2, 41], [20.5, 12, 2], STONE[0], "ruin", tag="temple-front", track=False),
    box([0, 10.95, 41], [3, 8.5, 2], STONE[0], "ruin", tag="temple-lintel", track=False),
    box([0, 16.2, 41.5], [30, 2, 3], STONE[1], "ruin", tag="temple-tier", track=False),
    box([0, 17.7, 42], [18, 1, 3], STONE[1], "ruin", tag="temple-tier", track=False),
    box([-2.3, 6.2, 39.6], [0.9, 6, 0.9], STONE[2], "ruin", tag="door-column", track=False, extra={"model": "pillar"}),
    box([2.3, 6.2, 39.6], [0.9, 6, 0.9], STONE[2], "ruin", tag="door-column", track=False, extra={"model": "pillar"}),
]
sections.append(("Temple front with the doorway into the chamber", facade))
chamber = [
    box([0, 1.6, 51], [22, 3.2, 18], "#3E3B31", "ruin", tag="chamber-floor", track=False),
    box([-11, 9.2, 51], [2, 12, 18], DARK, "ruin", tag="chamber-wall", track=False),
    box([11, 9.2, 51], [2, 12, 18], DARK, "ruin", tag="chamber-wall", track=False),
    box([0, 9.2, 61], [24, 12, 2], DARK, "ruin", tag="chamber-wall", track=False),
    box([0, 15.7, 44.5], [24, 1, 5], DARK, "ruin", tag="chamber-roof", track=False),
    box([-6, 15.7, 51], [12, 1, 8], DARK, "ruin", tag="chamber-roof", track=False),
    box([8, 15.7, 51], [8, 1, 8], DARK, "ruin", tag="chamber-roof", track=False),
    box([-6, 15.7, 58], [12, 1, 6], DARK, "ruin", tag="chamber-roof", track=False),
    box([7, 15.7, 58], [10, 1, 6], DARK, "ruin", tag="chamber-roof", track=False),
]
for x in (-5.5, 5.5):
    for z in (47, 55):
        chamber.append(box([x, 9.2, z], [1.3, 12, 1.3], "#55513F", "ruin", tag="chamber-pillar", track=False, extra={"model": "pillar"}))
chamber += [
    box([6, 3.65, 57], [1.2, 0.9, 1.2], "#6E5434", tag="old-crate", track=False, extra={"model": "crate"}),
    box([7.3, 3.55, 58.4], [1.0, 0.7, 1.0], "#6E5434", tag="old-crate", track=False, extra={"model": "crate"}),
    box([6.4, 4.45, 57.3], [0.8, 0.7, 0.8], "#7A5E3A", tag="old-crate", track=False, extra={"model": "crate"}),
    box([-3, 3.6, 58], [1.5, 0.8, 1.2], "#4F4B3C", "ruin", tag="rubble", track=False, extra={"model": "rubble"}),
]
sections.append(("Inside the temple: a dim chamber, light through holes in the roof, old Spanish crates", chamber))

edge = []
pts = []
for z in range(-58, 66, 8): pts += [(-31, z), (31, z)]
for x in range(-27, 30, 9): pts += [(x, -61), (x, 66)]
for (x, z) in pts:
    if x < -25 and -26 < z < 6: continue
    edge.append(box([x + rng.uniform(-1, 1), 4.5, z + rng.uniform(-1, 1)], [rng.uniform(9, 13), rng.uniform(8, 13), rng.uniform(8, 12)],
                    rng.choice(ROCK), "rock", tag="edge-rock", track=False))
sections.append(("Big boulders all around the edge (the walls of the area)", edge))
trees = []; tries = 0
while len(trees) < 30 and tries < 5000:
    tries += 1
    x, z = rng.uniform(-28, 28), rng.uniform(-56, 64)
    t = rng.uniform(0.8, 1.6)
    if abs(x - path_x(z)) < 3.2: continue
    if -14 < z < -6: continue
    if -10 < z < 62 and abs(x) < 23: continue
    if x < -10 and -26 < z < 6: continue
    if any(math.hypot(x - fx, z - fz) < fr + t + 0.8 for fx, fz, fr in foot): continue
    h = rng.uniform(14, 22)
    trees.append(box([x, h / 2, z], [t, h, t], rng.choice(["#6B5640", "#5E4B37", "#77624A"]), "tree", tag="tree"))
for (x, z) in ((-13, 0), (14, 3), (-16, 12), (19, 8), (6, -3), (-6, 9)):
    if any(math.hypot(x - fx, z - fz) < fr + 2 for fx, fz, fr in foot) or abs(x - path_x(z)) < 3.5: continue
    t = rng.uniform(1.0, 1.6); h = rng.uniform(15, 22)
    trees.append(box([x, h / 2, z], [t, h, t], "#5E4B37", "tree", tag="tree"))
    foot.append((x, z, t))
sections.append(("Trees", trees))

decor = []
decor.append(("The waterfall, falling from the top of the cliff into the stream", [
    {"shape": "waterfall", "position": [-11.7, 14.5, -10], "size": [0.45, 14.9, 3.6]},
]))
def okay_ground(x, z, margin):
    if -13.2 < z < -6.8: return False
    if x < -10.5 and -26 < z < 6: return False
    if -11 < z < 62 and abs(x) < 22.5: return z < 17.5
    if abs(x - path_x(z)) < margin: return False
    return not any(math.hypot(x - fx, z - fz) < fr * 0.8 for fx, fz, fr in foot)
def scatter(kind, n, rmin, rmax, extra, margin, terrace_share=0.0, r=None):
    r = r or rng
    out = []; tries = 0
    while len(out) < n and tries < 8000:
        tries += 1
        if r.random() < terrace_share:
            x, z, y = r.uniform(-20, 20), r.uniform(19.5, 38.5), 3.2
            if math.hypot(x + 5, z - 24) < 2.2 or math.hypot(x - 8, z - 30) < 1.2: continue
        else:
            x, z, y = r.uniform(-28, 28), r.uniform(-56, 62), 0
            if not okay_ground(x, z, margin): continue
        item = {"shape": kind, "position": [R(x), y, R(z)], "radius": R(r.uniform(rmin, rmax))}
        item.update(extra()); out.append(item)
    return out
decor.append(("Bushes", scatter("bush", 55, 0.8, 1.8, lambda: {}, 2.4, 0.1)))
decor.append(("Big leaves and ferns", scatter("fern", 65, 0.8, 2.0, lambda: {"count": rng.randint(5, 9)}, 1.8, 0.2)))
decor.append(("Grass", scatter("grass", 95, 0.8, 1.8, lambda: {"count": rng.randint(30, 55)}, 1.2, 0.2)))

trail = []; z = -56
while z <= 17:
    if not (-13.5 < z < -6.5):
        trail.append({"shape": "cylinder", "position": [R(path_x(z) + rng.uniform(-0.3, 0.3)), 0.003, R(z)],
                      "radius": R(rng.uniform(1.5, 2.0)), "height": 0.004, "color": "#5A4B30", "outline": False})
    z += 1.5
decor.append(("Dirt trail up to the wall", trail))

vines = []
for x in (-18, -11, -3.5, 6, 13, 20):
    x += rng.uniform(-1, 1); length = rng.uniform(1.2, 2.6)
    vines.append({"shape": "rope", "points": [[R(x), 3.25, 17.9], [R(x + 0.1), 3.2 - length * 0.5, 17.85], [R(x - 0.05), 3.2 - length, 17.88]],
                  "radius": 0.04, "color": "#3A5224"})
for x in (-17, -9, -4, 4.5, 10, 16):
    x += rng.uniform(-1, 1); length = rng.uniform(3, 7)
    vines.append({"shape": "rope", "points": [[R(x), 15.1, 39.9], [R(x + 0.15), 15.1 - length * 0.5, 39.85], [R(x - 0.1), 15.1 - length, 39.88]],
                  "radius": 0.05, "color": "#3A5224"})
decor.append(("Vines hanging down the wall and the temple front", vines))

decor.append(("Old barrels in the chamber", [
    {"shape": "model", "model": "barrel", "position": [-7, 3.2, 57], "size": [0.84, 1.0, 0.84], "color": "#5A4430"},
    {"shape": "model", "model": "barrel", "position": [-6.0, 3.2, 58.1], "size": [0.84, 1.0, 0.84], "color": "#5A4430"},
    {"shape": "model", "model": "barrel", "position": [-7.6, 3.2, 58.4], "size": [0.84, 1.0, 0.84], "color": "#4E3B2A"},
]))

shafts = []
for z in (-48, -36, -24, 0, 9):
    x = path_x(z) + rng.uniform(-5, 5)
    shafts.append({"shape": "lightshaft", "points": [[R(x + 4), 24, R(z - 3)], [R(x), 0, R(z)]], "radius": R(rng.uniform(1.6, 2.6)), "color": "#FFF0C01C"})
shafts.append({"shape": "lightshaft", "points": [[2, 16.2, 51], [1.4, 3.2, 51.6]], "radius": 1.9, "color": "#FFF0C026"})
shafts.append({"shape": "lightshaft", "points": [[1, 16.2, 58], [0.6, 3.2, 58.4]], "radius": 1.2, "color": "#FFF0C026"})
decor.append(("Sunbeams through the canopy, and through the holes in the chamber roof", shafts))

# ======================= extra detail (its own random stream, so the layout above never moves) =======================
r2 = random.Random(9071)
STONE_HEX = "#8A8670"
glyphs = [
    # carved block on the terrace: front, back and both ends
    {"shape": "glyphs", "position": [-5, 4.1, 23.17], "size": [2.2, 1.4, 0.06], "color": "#918C75", "seed": 11},
    {"shape": "glyphs", "position": [-5, 4.1, 24.83], "size": [2.2, 1.4, 0.06], "color": "#918C75", "seed": 12},
    {"shape": "glyphs", "position": [-6.33, 4.1, 24], "size": [0.06, 1.4, 1.2], "color": "#918C75", "seed": 13},
    {"shape": "glyphs", "position": [-3.67, 4.1, 24], "size": [0.06, 1.4, 1.2], "color": "#918C75", "seed": 14},
    # either side of the temple door, and a frieze across the top
    {"shape": "glyphs", "position": [-4.6, 5.6, 39.97], "size": [2.4, 3.2, 0.08], "color": STONE_HEX, "seed": 21},
    {"shape": "glyphs", "position": [4.6, 5.6, 39.97], "size": [2.4, 3.2, 0.08], "color": STONE_HEX, "seed": 22},
    {"shape": "glyphs", "position": [-11, 13.6, 39.96], "size": [14, 1.1, 0.08], "color": STONE_HEX, "seed": 23},
    {"shape": "glyphs", "position": [11, 13.6, 39.96], "size": [14, 1.1, 0.08], "color": STONE_HEX, "seed": 24},
]
for i, x in enumerate((-17, -9, 9.5, 14)):
    glyphs.append({"shape": "glyphs", "position": [x, 1.9, 17.97], "size": [2.0, 1.2, 0.08], "color": STONE_HEX, "seed": 30 + i})
for i, (x, z) in enumerate(((-5.5, 47), (5.5, 47), (-5.5, 55), (5.5, 55))):
    glyphs.append({"shape": "glyphs", "position": [x, 6.5, z - 0.68], "size": [1.1, 2.4, 0.06], "color": "#6A6550", "seed": 40 + i})
decor.append(("Carved glyph panels: the stone block, the old wall, the temple front and the chamber pillars", glyphs))

decor.append(("Leaf litter", scatter("groundcover", 85, 1.2, 3.0, lambda: {"count": r2.randint(12, 22)}, 0.0, 0.15, r2)))
decor.append(("Pebbles", scatter("pebbles", 55, 0.6, 1.8, lambda: {"count": r2.randint(5, 12)}, 1.0, 0.1, r2)))
decor.append(("More undergrowth", scatter("fern", 40, 0.7, 1.7, lambda: {"count": r2.randint(5, 8)}, 1.6, 0.15, r2)
              + scatter("grass", 60, 0.8, 1.6, lambda: {"count": r2.randint(25, 45)}, 1.0, 0.15, r2)
              + scatter("bush", 25, 0.7, 1.4, lambda: {}, 2.2, 0.1, r2)))

# Lianas between nearby trees
tree_tops = [(t["position"][0], t["position"][2], t["size"][1]) for t in trees]
lianas = []
pairs = [(a, b) for i, a in enumerate(tree_tops) for b in tree_tops[i + 1:] if 5 < math.hypot(a[0] - b[0], a[1] - b[1]) < 13]
r2.shuffle(pairs)
for a, b in pairs[:14]:
    lianas.append({"shape": "liana", "points": [[R(a[0]), R(a[2] * r2.uniform(0.55, 0.75)), R(a[1])], [R(b[0]), R(b[2] * r2.uniform(0.55, 0.75)), R(b[1])]],
                   "radius": R(r2.uniform(0.04, 0.07)), "color": r2.choice(["#3A5224", "#4A5A2A", "#33461F"])})
decor.append(("Lianas strung between the trees", lianas))

water = [{"shape": "flow", "position": [9, -0.36, -10], "size": [40, 0.01, 4.4]}]
for st in stones:
    x, _, z = st["position"]
    water.append({"shape": "cylinder", "position": [x, -0.39, z], "radius": 0.95, "height": 0.02, "color": "#E8F0EE55", "outline": False})
water.append({"shape": "cylinder", "position": [-10.6, -0.39, -10], "radius": 2.6, "height": 0.02, "color": "#EEF4F270", "outline": False})
decor.append(("The stream: flowing streaks on the surface, foam round the stepping stones and under the waterfall", water))

out = ["// Jungle: \"Searching for El Dorado\". Start in a clearing, cross the stream under the waterfall,",
       "// pass the rock slabs, climb the old wall (or the steps on the right) and enter the temple.",
       "{", '  "name": "Searching for El Dorado",', '  "skyColor": "#B4C2A0",', '  "skyTopColor": "#8FA886",',
       '  "waterLevel": -0.4,', '  "waveScale": 0.06,', '  "waterDeepColor": "#2C4A3C",', '  "waterShallowColor": "#4E7A60",',
       '  // Sunlight filtering through the canopy, green shade, and jungle haze in the distance.',
       '  "lighting": { "sunDirection": [0.35, 0.85, 0.3], "sunColor": "#FFE6B8", "sunStrength": 0.75,',
       '                "ambientColor": "#8E9C84", "fogStart": 20, "fogEnd": 115 },',
       f'  "playerSpawn": [{R(path_x(-46))}, 0, -46],', '  "playerSpawnYawDegrees": 0,', "", '  "boxes": [']
for title, items in sections:
    out.append(f"    // {title}")
    for it in items: out.append(f"    {j(it)},")
out += ["  ],", "", '  "decor": [']
for title, items in decor:
    out.append(f"    // {title}")
    for it in items: out.append(f"    {j(it)},")
out += ["  ],", "}"]
open(sys.argv[1], "w").write("\n".join(out) + "\n")
print("boxes", sum(len(i) for _, i in sections), "decor", sum(len(i) for _, i in decor))

# The hidden hollow, the atmosphere (mist, moss, ambience) and the treasures go on top.
import os, subprocess
subprocess.run([sys.executable, os.path.join(os.path.dirname(os.path.abspath(__file__)), "expand_jungle.py"), sys.argv[1]], check=True)
