# The story's test level: writes ../Content/Levels/story_test.json.
#   python gen_story_test_level.py ../Content/Levels/story_test.json
# A stand-in for the prologue (Field Station Seven) until the Levels slice's real level lands: every marker, zone and
# set piece Content/story.json and Game/Crumbling.Events.cs bind to, by the Roblox game's names, in a small space.
#
#   Middle   the prologue: the truck spot, the yard, the chained door, a tower to climb, the desk on its roof
#            (Pro_* markers, Cam_Pro* cutscene cameras, checkpoints 701-704, every pro_* bark, two hints, Pro_End).
#   East     one stall per scripted event, west to east: rockfall, beam fall, ledge fall, ledge slip, slab slide,
#            walkway, the two levers and the vault door.
import json, math, sys

R = lambda v: round(v, 3)
boxes, markers = [], []
sections = {}

def section(title):
    sections[len(boxes)] = title

def box(x0, x1, y0, y1, z0, z1, color, tag, **extra):
    """A box from its min/max corners."""
    b = {"position": [R((x0 + x1) / 2), R((y0 + y1) / 2), R((z0 + z1) / 2)],
         "size": [R(x1 - x0), R(y1 - y0), R(z1 - z0)], "color": color, "tag": tag}
    b.update(extra)
    boxes.append(b)
    return b

def zone(x0, x1, y0, y1, z0, z1, tag, **extra):
    """An invisible story zone (walk in)."""
    return box(x0, x1, y0, y1, z0, z1, "#E0C040", tag, hidden=True, solid=False, **extra)

def marker(name, at, look_at=None, look=None):
    """A named spot; look = a direction, or look_at = a point it looks toward."""
    if look is None:
        d = [look_at[i] - at[i] for i in range(3)]
        n = math.sqrt(sum(c * c for c in d))
        look = [c / n for c in d]
    markers.append({"name": name, "position": [R(v) for v in at], "look": [R(v) for v in look]})

GROUND, STONE, PALE, DARK, CLIMB = "#B9A47E", "#A89F91", "#C8BDA6", "#8A7F70", "#B5A383"

section("Ground (dry steppe)")
box(-40, 130, -1, 0, -30, 40, GROUND, "ground")

# ============================================================ the prologue
section("Prologue: the yard, the chained door, the tower, the desk on its roof")
HIP = 0.9   # the Roblox markers for people sit at the hip (the root part); the game puts the feet on the ground under them
marker("Pro_Start", [0, HIP, 0], look=[0, 0, 1])
marker("Pro_WadeTruck", [-3, 0, 1], look=[0, 0, 1])
marker("Pro_WadeGate", [-1.5, 0, 5], look=[0, 0, 1])
marker("Pro_WadeDoor", [-1.5, 0, 9], look=[0, 0, 1])
marker("Pro_WadeBelow", [5, 0, 11], look=[1, 0, 0.4])
box(-6, -2.2, 0, 1.6, -1.5, 1.5, "#5C4A36", "truck")
box(-5, 5, 0, 6, 11, 13, STONE, "station-front", style="ruin")          # the chained front door is in this wall
box(-1, 1, 0, 2.2, 10.9, 11, "#4A3A2A", "station-door")
box(6, 10, 0, 2.0, 11, 16, CLIMB, "annex", climbable=True)            # chest-high-ish: clamber onto it
box(6, 8, 0, 4, 16, 18, CLIMB, "tower-step", climbable=True)         # then up a step...
box(8, 10, 0, 6, 16, 18, CLIMB, "tower", climbable=True)              # ...and the tower
box(5, 11, 6, 6.3, 15, 19, STONE, "roof", climbable=True)
box(7.2, 8.6, 6.3, 7.1, 17, 17.8, "#6B5640", "desk")
marker("Pro_Desk", [7.9, 6.3 + HIP, 16.6], look=[0, 0, 1])
# intro: wide on the station from the track, the two of them by the truck, the climb ahead
marker("Cam_Pro1", [-14, 4, -12], look_at=[0, 3, 10])
marker("Cam_Pro1b", [-11, 3.2, -9], look_at=[0, 2.5, 10])
marker("Cam_Pro2", [2.2, 1.7, 2.6], look_at=[-1, 1.3, -0.5])
marker("Cam_Pro2b", [2.6, 1.6, 2.1], look_at=[-1, 1.3, -0.5])
marker("Cam_Pro3", [-2.4, 1.8, -3.2], look_at=[2, 3, 14])
marker("Cam_Pro3b", [-2.0, 2.4, -2.6], look_at=[6, 5, 16])
# outro: the desk on the roof, then close on the map
marker("Cam_ProEnd1", [10.4, 7.9, 15.0], look_at=[7.9, 7.0, 17.2])
marker("Cam_ProEnd1b", [10.0, 7.7, 15.6], look_at=[7.9, 7.0, 17.2])
marker("Cam_ProEnd2", [6.9, 8.0, 16.5], look_at=[7.9, 7.1, 17.4])
marker("Cam_ProEnd2b", [7.0, 7.85, 16.75], look_at=[7.9, 7.1, 17.4])

zone(-3, 3, 0, 3, -2, 2, "Pro_CP1", checkpoint=True, order=701)
zone(-3, 3, 0, 3, 4, 7, "Bark_ProYard", bark="pro_yard")
zone(-3, 3, 0, 3, 8.5, 10.9, "Bark_ProDoor", bark="pro_door")
zone(5, 6, 0, 3, 11, 16, "Pro_CP2", checkpoint=True, order=702)
zone(4.5, 6, 0, 3, 11, 16, "Hint_ProClamber", hint="Clamber")
zone(4, 5, 0, 3, 11, 16, "Bark_ProClimb", bark="pro_climb")
zone(6, 10, 2.0, 4, 11, 16, "Pro_CP3", checkpoint=True, order=703)
zone(6, 10, 2.0, 4, 11, 15, "Hint_ProClimb", hint="Climb")
zone(6, 8, 2.0, 4, 15, 16, "Bark_ProLadder", bark="pro_ladder")
zone(8, 10, 2.0, 4, 15, 16, "Bark_ProPipe", bark="pro_pipe")
zone(5, 11, 6.3, 8.5, 15, 16.5, "Pro_CP4", checkpoint=True, order=704)
zone(9, 11, 6.3, 8.5, 16.5, 19, "Bark_ProView", bark="pro_view")
zone(5, 7, 6.3, 8.5, 16.5, 19, "Bark_ProInside", bark="pro_inside")
zone(7.2, 8.6, 6.3, 8.5, 16.2, 17, "Pro_End", endChapter=True)
zone(-12, -10, 0, 3, -2, 2, "Pit", kill=True)   # stands in for a chasm (KillZone)
zone(-7, -5, 0, 3, -6, -4, "Cut_ProStation", cutscene="Pro_Station")   # a mid-chapter cutscene (story.json), off the walked path

# ============================================================ the scripted events (TempleRuinsBuilder B.events, scaled)
section("Event: TempleRockfall (stand on the blocks choking the door; the wall, the column, then the door seals)")
box(23.6, 24.8, 0, 10, -12, -6, STONE, "rockfall-wall-n")
box(23.6, 24.8, 0, 10, -4, 2, STONE, "rockfall-wall-s")
box(23.6, 24.8, 9.4, 10, -6, -4, STONE, "rockfall-lintel")
box(23.6, 24.8, 0, 1.6, -6, -4, PALE, "rockfall-choke", climbable=True)   # the blocks choking the doorway
zone(23.4, 25.0, 1.6, 3.6, -6, -4, "rockfall-trigger", event="TempleRockfall", when="standing")
zone(21, 29, 0, 6, -6.5, -3.5, "TempleRockfall.DoorZone")
for i, y in enumerate((6.1, 7.2, 8.3)):   # they drop 12.5 studs (4.5 m) onto the choke
    box(23.65, 24.75, y, y + 1.1, -6, -4, PALE, f"plug-{i + 1}", group="TempleRockfall.Plug")
for row in range(3):
    for k, (z0, z1) in enumerate(((-11, -9.2), (-9.2, -7.4), (-3.6, -1.8), (-1.8, 0))):
        box(24.8, 25.5, 3 + row * 0.68, 3.66 + row * 0.68, z0, z1 - 0.03, DARK if (row + k) % 2 else STONE, f"facing-{row}-{k}", group="TempleRockfall.Loose")
for i in range(5):
    box(27, 27.9, i * 0.85, (i + 1) * 0.85 - 0.02, 2.2, 3.1, PALE if i % 2 else STONE, f"drum-{i + 1}", group="TempleRockfall.Drum")
marker("TempleRockfall.Fall", [27.4, 0.5, 2.6], look=[0.98, 0, -0.17])

section("Event: TempleBeamFall (walk the cross wall: the pier buckles, the beam drops and becomes the bridge)")
box(40, 41.2, 0, 4, -8, 0.6, CLIMB, "beam-wall", climbable=True)
box(40, 44, 0, 4, 7, 10, CLIMB, "beam-gallery", climbable=True)
for i, (y0, y1) in enumerate(((4, 5.4), (5.4, 6.8), (6.8, 7.9))):
    box(40, 41.2, y0, y1, -0.3, 0.6, PALE, f"pier-{i + 1}", group="TempleBeamFall.Pier")
box(40.05, 41.15, 7.9, 8.5, -0.3, 7.2, PALE, "beam", group="TempleBeamFall.Beam")
zone(40, 41.2, 4, 6, -7, -3, "beamfall-trigger", event="TempleBeamFall", when="standing")

section("Event: TempleLedgeFall (hanging from the terrace face: the parapet above comes down past you)")
box(52, 53, 0, 3, -6, -2, CLIMB, "ledgefall-face", climbable=True)
box(53, 54.5, 0, 6, -7, -1, STONE, "ledgefall-terrace")
for i, z in enumerate((-6.8, -5.4, -4.0, -2.6)):
    box(52.7, 53.6, 6, 6.6 + 0.1 * i, z, z + 1.3, PALE, f"parapet-{i + 1}", group="TempleLedgeFall.Loose")
zone(51.2, 52.2, 1.0, 3.4, -6, -2, "ledgefall-trigger", event="TempleLedgeFall", when="hanging")

section("Event: TempleLedgeSlip (the hold you hang from slips 2.5 m down the wall with you on it; then the last hold is in reach)")
box(60, 61, 0, 9, -7, -1, STONE, "slip-wall")
box(55, 59, 0, 3, -6, -2, STONE, "slip-ledge-walk")   # stand here, jump the gap to the hold (it hangs you over the gap)
box(59.75, 60, 5.95, 6.15, -5, -3, PALE, "slip-hold", climbable=True, group="TempleLedgeSlip.Ledge")
box(59.75, 60, 2.6, 2.8, -5, -3, PALE, "slip-last-hold", climbable=True)
zone(58.9, 59.9, 4.2, 6.8, -5.5, -2.5, "slip-trigger", event="TempleLedgeSlip", when="hanging")

section("Event: TempleSlabSlide (the slab tips under you and you go down onto the slope)")
box(63, 66, 0, 2.75, -6, -2, STONE, "slab-approach")
box(66, 69, 2.6, 2.75, -6, -2, PALE, "slab", group="TempleSlabSlide.Slab")
box(66, 69, 0, 0.6, -6, -2, "#6B5640", "slab-mud")
box(66, 69, 6, 6.4, -6, -2, STONE, "slab-lintel")
for i, x in enumerate((66.2, 67.1, 68.0)):
    box(x, x + 0.8, 5.4, 6, -5.5, -4.6, PALE, f"slab-stone-{i + 1}", group="TempleSlabSlide.Loose")
zone(66, 69, 2.75, 4.5, -6, -2, "slab-trigger", event="TempleSlabSlide", when="standing")

section("Event: TempleWalkway (the walkway over the pit gives way span by span behind you: keep running)")
box(72, 74, 0, 3, -6, -2, STONE, "walkway-start")
box(90, 92, 0, 3, -6, -2, STONE, "walkway-end")
for i, x in enumerate(range(74, 90, 4)):
    box(x, x + 4, 2.7, 3, -6, -2, PALE, f"span-{i + 1}", group="TempleWalkway.Span")
zone(74, 75.5, 3, 5, -6, -2, "walkway-trigger", event="TempleWalkway", when="standing")

section("Event: the crypt's two levers (walk into each; both pulled, the vault door slides down into the floor)")
box(100, 100.4, 0, 1.0, -9, -8.6, DARK, "LeverBase1", event="Lever1")
box(100.1, 100.3, 1.0, 1.6, -8.9, -8.7, "#8C6A3C", "lever-handle-1", solid=False, group="Levers.Handle1")
box(100, 100.4, 0, 1.0, 0.6, 1.0, DARK, "LeverBase2", event="Lever2")
box(100.1, 100.3, 1.0, 1.6, 0.7, 0.9, "#8C6A3C", "lever-handle-2", solid=False, group="Levers.Handle2")
box(106, 106.4, 0, 4, -10, -6, STONE, "vault-wall-n")
box(106, 106.4, 0, 4, -2, 2, STONE, "vault-wall-s")
box(106, 106.4, 2.46, 4, -6, -2, STONE, "vault-lintel")
box(106.05, 106.35, 0, 2.46, -6, -2, "#5E564A", "vault-door", group="Levers.VaultDoor")

level = {
    "name": "Story Test (prologue stand-in)",
    "skyColor": "#E2C49A",
    "skyTopColor": "#7FA2C8",
    "playerSpawn": [0, 0, 0],
    "playerSpawnYawDegrees": 0,
    "lighting": {"sunDirection": [-0.5, 0.35, -0.4], "sunColor": "#FFD9A6", "fogStart": 60, "fogEnd": 260},
    "boxes": boxes,
    "markers": markers,
}

HEADER = """// Relic Engine level file, written by Art/gen_story_test_level.py (edit that, not this: a rerun overwrites it).
// The story's test level: the prologue's markers and zones (Content/story.json) and the scripted events' pieces
// (Game/Crumbling.Events.cs), by the Roblox game's names. position = box center, size = full size, in meters.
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
                        rows.append("")
                    rows.append("    // " + sections[idx])
                rows.append("    " + json.dumps(e, separators=(", ", ": ")) + ("," if idx < len(v) - 1 else ""))
            out.append(f'  "{k}": [\n' + "\n".join(rows) + f"\n  ]{comma}\n")
        else:
            out.append(f'  "{k}": {json.dumps(v, separators=(", ", ": "))}{comma}\n')
    out.append("}\n")
    with open(path, "w", encoding="utf-8") as f:
        f.write("".join(out))
    print(f"boxes {len(boxes)} markers {len(markers)}")

write(sys.argv[1] if len(sys.argv) > 1 else "../Content/Levels/story_test.json")
