"""Our own changes to the Prologue on top of the Roblox dump, applied by Art/port_roblox_level.py on every run.

    edit(parts, origin) -> parts      (the dump's parts, changed, plus authored ones in the same form)

- The dump's box-built tower (Prologue/Tower/*, its climb route and crates too) is gone. In its place stands a
  war-damaged Tehran apartment block from our city kit (Art/build_city.py), and north of it a 60 m street of tall
  blocks (city() below): real-shaped models, their collision from the kit, the dunes under the street levelled.
- The fence's diamond-plate "Mesh" (a 55% see-through sheet) becomes welded wire, so it reads as a fence.
- Near-black parts (tyres, chassis) are lifted a little: Relic's shade is darker than Roblox's ambient.
- One look for "grab this" on every hold (HOLD_*): a pale chipped stone lip with a worn yellow edge; holds are
  authored as `hold(...)` (body, pale cap named "rock" = climbable, yellow edge, broken bits), used by the ruins.
Everything is in metres and turned into dump-style parts (studs), so the converter bakes it and makes its collision.
"""
import json, math, os, random

S = 0.36
HOLD_STONE = 'a89a80'       # the stone body of a hold
HOLD_CAP = 'e6dcc2'         # pale chipped top where the hands go
MARK = 'e0b84a'             # worn yellow: the edge of every hold, the ladder and the pipe
HOLD_CHUNK = '8e8270'
REBAR = '6a3c24'
SCAR = '7a6c5a'             # broken render round a hold


def rot_axis(axis, deg):
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    if axis == 'x': return [1, 0, 0, 0, c, -s, 0, s, c]
    if axis == 'y': return [c, 0, s, 0, 1, 0, -s, 0, c]
    return [c, -s, 0, s, c, 0, 0, 0, 1]


def mul(A, B):
    return [sum(A[3 * i + k] * B[3 * k + j] for k in range(3)) for i in range(3) for j in range(3)]


IDENT = [1, 0, 0, 0, 1, 0, 0, 0, 1]


def part(origin, path, centre, size, color, rot=None, shape='Block', collide=True, cls='Part'):
    """A dump-style part from metres (centre, full size)."""
    return dict(path=path, name=path.rsplit('/', 1)[-1], cls=cls, shape=shape,
                pos=[origin[i] + centre[i] / S for i in range(3)], rot=list(rot or IDENT),
                size=[s / S for s in size], material='Concrete', color=color, transparency=0.0, collide=collide,
                mesh='', tags='', attrs='')


def m_box(p, origin):
    """Axis-aligned bounds (metres) of a part: (lo, hi)."""
    c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
    h = [s * 0.5 * S for s in p['size']]
    R = p['rot']
    e = [sum(abs(R[3 * i + j]) * h[j] for j in range(3)) for i in range(3)]
    return [c[i] - e[i] for i in range(3)], [c[i] + e[i] for i in range(3)]


def lum(hexc):
    r, g, b = (int(hexc[i:i + 2], 16) for i in (0, 2, 4))
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


# ---------------------------------------------------------------- ground
# The station was built for ground at 2.5 studs (0.9 m: the tower's and annex's bottoms, the crates, the door step),
# but the dump's terrain under the yard is a flat pad at 0.18 m, so all of it stood 0.72 m in the air and nobody could
# clamber onto the crates from the ground. Raise the pad to 0.9 m, easing back into the dunes over its edge.
PAD = dict(x0=-19.0, x1=19.0, z0=-19.0, z1=13.0, top=0.9, ease=3.0)


def raise_pad(meta, rows, origin):
    """Lift terrain columns (in place) under the station's pad to pad['top'] metres, eased out over pad['ease'] m;
    the street's pad also brings the dunes down to it."""
    return sum(_pad(meta, rows, origin, pad) for pad in (PAD, STREET_PAD, BLOCK_PAD))


def _pad(meta, rows, origin, pad):
    n = 0
    for j, row in enumerate(rows):
        z = (meta['z0'] + 4 * j - origin[2]) * S
        for i, cell in enumerate(row):
            if cell[0] in '.n': continue
            x = (meta['x0'] + 4 * i - origin[0]) * S
            out = max(pad['x0'] - x, x - pad['x1'], pad['z0'] - z, z - pad['z1'], 0.0)
            if out >= pad['ease']: continue
            f = cell.split(',')
            h = (float(f[0]) - origin[1]) * S
            want = pad['top'] - (pad['top'] - h) * (out / pad['ease']) ** 2 if out > 0 else pad['top']
            if want > h + 0.005 or (pad.get('flatten') and want < h - 0.005):
                f[0] = '%.3f' % (want / S + origin[1]); row[i] = ','.join(f); n += 1
    return n


# ---------------------------------------------------------------- holds
def hold(origin, name, normal, face, along, top, width=0.62, seed=0):
    """A broken stone sticking out of a wall: the player hangs from its pale cap (a "rock": climbable).
    normal: '+x' '-x' '+z' '-z' (the way the wall faces); face: the wall's x or z; along: centre along the wall."""
    rng = random.Random(seed)
    ax = normal[1]; sgn = 1 if normal[0] == '+' else -1

    def at(u, n, y):   # u along the wall, n out of it, y up -> world
        return [face + sgn * n, y, along + u] if ax == 'x' else [along + u, y, face + sgn * n]

    def sz(w, h, d):   # width along, height, depth out
        return [d, h, w] if ax == 'x' else [w, h, d]

    spin_axis = 'x' if ax == 'x' else 'z'   # turning about the wall's normal
    path = f'Prologue/Holds/{name}'
    out = [
        # The stone (a "rock": climbable), 0.18 m deep: a first hold 2.2 m over the floor clears a standing head
        # (1.8 m), like climb_moves' rock-0, and the grab probes 5 cm under its top, so it must be thicker than that.
        part(origin, path + '/rock', at(0, 0.115, top - 0.09), sz(width, 0.18, 0.33), HOLD_STONE),
        # Its pale chipped top, drawn a few mm proud (no collision of its own).
        part(origin, path + '/Cap', at(0, 0.12, top - 0.016), sz(width + 0.02, 0.04, 0.34), HOLD_CAP, collide=False),
        # The worn yellow edge along its front, a hair proud of the cap.
        part(origin, path + '/Edge', at(0, 0.292, top - 0.03), sz(width + 0.03, 0.065, 0.012), MARK, collide=False),
        # Broken render round it, a few mm off the wall.
        part(origin, path + '/Scar', at(rng.uniform(-0.08, 0.08), 0.004, top - 0.18), sz(width + 0.35, 0.5, 0.006), SCAR, collide=False),
    ]
    # A chunk hanging off its underside, turned a little, and a rebar stub out of its end.
    tilt = rng.uniform(-18, 18)
    out.append(part(origin, path + '/Chunk', at(rng.uniform(-0.12, 0.12), 0.12, top - 0.27), sz(width * 0.55, 0.12, 0.22),
                    HOLD_CHUNK, rot=rot_axis(spin_axis, tilt), collide=False))
    side = rng.choice((-1, 1))
    bar = rot_axis('z', 90) if ax == 'x' else rot_axis('y', 90)   # a Roblox cylinder runs along its x
    bar = mul(rot_axis('y', side * 12), bar) if ax == 'x' else mul(rot_axis('x', side * 12), bar)
    out.append(part(origin, path + '/Rebar', at(side * width * 0.32, 0.30, top - 0.12), [0.26, 0.028, 0.028], REBAR,
                    rot=bar, shape='Cylinder', collide=False))
    return out


# ---------------------------------------------------------------- the edits
def wire_fences(parts, origin):
    """Fence 'Mesh' sheets -> welded wire: vertical and horizontal wires 15 cm apart in the sheet's own plane."""
    out = []
    n = 0
    for p in parts:
        if not (p['path'].endswith('/Fence/Mesh') and p['transparency'] > 0): out.append(p); continue
        n += 1
        R = p['rot']
        hs = [s * 0.5 * S for s in p['size']]
        thin = hs.index(min(hs))
        a, b = [i for i in range(3) if i != thin]           # the sheet's two in-plane local axes
        c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
        r, g, bl = (int(p['color'][i:i + 2], 16) for i in (0, 2, 4))
        col = '%02x%02x%02x' % (int(r * 0.8), int(g * 0.8), int(bl * 0.8))
        for along, across in ((a, b), (b, a)):
            k = max(1, int(2 * hs[along] / 0.15))
            for j in range(k + 1):
                off = -hs[along] + 2 * hs[along] * j / k
                local = [0.0, 0.0, 0.0]; local[along] = off
                w = [c[i] + sum(R[3 * i + m] * local[m] for m in range(3)) for i in range(3)]
                size = [0.012, 0.012, 0.012]; size[across] = 2 * hs[across]
                # One name per sheet: settling moves a sheet's wires together (long fence runs group by name).
                q = part(origin, p['path'] + f'Wire{n}', w, size, col, rot=R, collide=False)
                out.append(q)
    return out, n




def lift_darks(parts):
    for p in parts:
        r, g, b = (int(p['color'][i:i + 2], 16) for i in (0, 2, 4))
        if '/Yard/Truck/' in p['path'] and max(r, g, b) < 64:
            # The truck by the south approach is seen from its shaded back: its rubber and chassis read as a black disc
            # and a black hole. Weathered, sun-greyed rubber and dusty steel instead.
            p['color'] = '%02x%02x%02x' % tuple(int(100 + v * 0.5) for v in (r, g, b))  # tyre 1e1e1e -> 737373
        elif max(r, g, b) < 64:
            p['color'] = '%02x%02x%02x' % tuple(int(36 + v * 0.7) for v in (r, g, b))   # tyre 1e1e1e -> 393939


# ---------------------------------------------------------------- the city
# Our city kit (Art/build_city.py -> Content/Models/city_*.glb and city_kit.json): an 8-storey Tehran apartment block
# where the dump's tower stood, and north of it a street of tall blocks, both sides, running away from the yard.
KIT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Content', 'Models', 'city_kit.json')
FURNITURE = os.path.join(os.path.dirname(KIT), 'furniture.json')
STREET_X = 1.5                   # the street's middle line (it runs along z)
STREET_Z0, STREET_SEG = 14.0, 30.0
STREET_SEGS = 2                  # 60 m of street: z 14 to 74
BUILDING_LINE = 8.0              # the blocks' fronts stand this far either side of the middle line
GROUND_Y = 0.85                  # the street's base: road surface at 0.9, sidewalks at 1.1
BLOCK_Y = 1.05                   # the blocks' base: their ground floors level with the sidewalk
WEST_ROW = ['city_block_shops', 'city_block_tower', 'city_block_shops_b', 'city_block_ruin', 'city_block_flat']
EAST_ROW = ['city_block_shops_b', 'city_block_shops', 'city_block_ruin', 'city_block_tower', 'city_block_shops']
# The street's ground: the dunes under it levelled to the station's pad height (kept clear of the ruins' footings).
STREET_PAD = dict(x0=-19.0, x1=22.5, z0=12.0, z1=76.0, top=0.9, ease=5.0, flatten=True)   # (ease 1 m, under the columns' 1.44 m, left a 2.8 m cliff of dune at the street's end: stood on as air)
# ...and under the big corner block at the street's far end (city_block_flat: x -25.4 to -6.5, z 62 to 82).
BLOCK_PAD = dict(x0=-28.0, x1=-5.0, z0=60.0, z1=86.0, top=0.9, ease=5.0, flatten=True)   # (to z 86: the alley along its north end)
PLACED = []                      # decor for every kit model placed: port_roblox_level.py draws them
START = {}                       # where the player starts: in the flat on the street's far-end block
BOXES = []                       # level boxes as they are (the flat's doors, switch, TV: Interactables.cs)
# The intro's first shot (Content/story.json Pro_Intro): Rook asleep on the flat's sofa (furn_sofa at -9.75, 21.75,
# 62.83, 2.45 m long along x). Pro_Couch is the seat under his hips, its look the clip's facing (lie_to_idle: toward
# his feet, so his head rests on the +X arm and his heels reach the other); the camera pushes in from the room.
def _toward(a, b): d = [b[i] - a[i] for i in range(3)]; n = math.sqrt(sum(v * v for v in d)); return [round(v / n, 4) for v in d]
_COUCH_LOOK = [-9.75, 22.35, 62.95]
MARKERS = [dict(name='Pro_Couch', position=[-9.55, 22.17, 62.95], look=[-1.0, 0.0, 0.0]),
           dict(name='Cam_ProCouch', position=[-8.2, 23.45, 66.9], look=_toward([-8.2, 23.45, 66.9], _COUCH_LOOK)),
           dict(name='Cam_ProCouchb', position=[-8.9, 23.0, 65.2], look=_toward([-8.9, 23.0, 65.2], _COUCH_LOOK)),
           # asleep, close and soft: a slow push-in on his face and chest from the sofa's foot end (Pro_Intro's first shot)
           dict(name='Cam_ProSleep', position=[-9.75, 23.15, 65.0], look=_toward([-9.75, 23.15, 65.0], [-9.0, 22.4, 62.95])),
           dict(name='Cam_ProSleepb', position=[-9.55, 23.05, 64.75], look=_toward([-9.55, 23.05, 64.75], [-9.05, 22.4, 62.95])),
           # Awake, the chapter starts him on his feet between the sofa and the coffee table (story.json "start"), facing the
           # pillows on the floor; the way out (the hall, the front door at x -16.6) is behind him.
           dict(name='Pro_Wake', position=[-9.6, 22.65, 63.55], look=[-0.958, 0.0, -0.287]),
           # The intro's crash throws him off the sofa's front onto the floor (Pro_CouchFloor: his hips on the floor there),
           # where he lies dazed and gets up, in the gap between the sofa and the coffee table. The armchairs stand either
           # side of it, so both cameras look down over the coffee table: Cam_ProCrash wider (the sofa and the floor in
           # front of it), Cam_ProFloor closer down on him.
           dict(name='Pro_CouchFloor', position=[-9.55, 21.77, 63.6], look=[-1.0, 0.0, 0.0]),
           dict(name='Cam_ProCrash', position=[-9.2, 24.4, 65.7], look=_toward([-9.2, 24.4, 65.7], [-9.75, 21.9, 63.3])),
           dict(name='Cam_ProFloor', position=[-9.3, 23.55, 65.1], look=_toward([-9.3, 23.55, 65.1], [-9.8, 21.95, 63.6]))]
# The sofa's pillows start on the floor by its foot end (he slept without them): hold E there and he picks them up and
# puts them back where the decor has them, 1:1 (Interactables "carry"). The decor (tag Pillows) stays at that place on
# the sofa; the thing says where they lie (centre x, floor y, centre z, yaw, tilt in degrees) and where he stands to
# pick them up and to put them down (x, z each). Once only: "sets" a flag a reload keeps.
PILLOW_SEAT = 0.42                      # the decor's height over the floor (build_city.py's sofa set)
def pillows_on_floor(x, floor, z):
    """The use thing for the pillows whose decor stands at (x, floor + PILLOW_SEAT, z) on the sofa (its front: +z)."""
    lx, lz = x - 1.6, z + 0.85         # off the sofa's foot end, clear of the side table, the armchair and the tea glasses
    return dict(position=[round(lx, 3), round(floor + 0.3, 3), round(lz, 3)], size=[0.7, 0.6, 1.1], solid=False, hidden=True,
                tag='PillowsFloor', use='put the pillows back', hold=True, sets='pillows_back', carry='Pillows',
                carryFrom=[round(lx, 3), round(floor, 3), round(lz, 3), 90.0, 78.0],
                carryStands=[round(lx + 0.45, 3), round(lz, 3), round(x, 3), round(z + 0.83, 3)])
# The air in front of the start flat's balcony, out over the street: falling through it kills (StoryTriggers "when":
# "falling" fires only while airborne and dropping fast, so the street below never trips it).
BALCONY_FALL = dict(position=[1.3, 9.75, 68], size=[13.2, 15.5, 16], solid=False, hidden=True, tag='BalconyFall',
                    kill=True, when='falling')


# The street fight (Content/story.json: bark "pro_ambush", the objective with "encounter": "street"): quiet down the
# street's far end, then three men halfway along it, a fight, and the calm after it. A checkpoint where the street
# begins, so a death never sends you back up the block; then a strip across the street wakes the group (guards stand
# idle till then; guardPerception: they must see or hear you once awake). Every guard of the level is in the group, so
# none of them acts before the strip (perception is the whole level's). Guards stand off the road's middle line.
STREET_GUARDS = [dict(position=[-4.6, 1.1, 37.0], type='Mercenary', group='street'),
                 dict(position=[7.6, 1.1, 33.5], type='Mercenary', group='street'),
                 dict(position=[4.6, 0.9, 41.0], type='Rusher', group='street')]
STREET_ZONES = [
    dict(position=[1.5, 2.4, 71.5], size=[15.0, 3.0, 9.0], solid=False, hidden=True, tag='Pro_CPStreet',
         checkpoint=True, order=702, turn=2),
    # (north of z 64: prologue_street.txt's walk up the road from the yard stops short of it)
    dict(position=[1.5, 2.4, 65.5], size=[16.0, 3.0, 2.0], solid=False, hidden=True, tag='Pro_Ambush',
         encounter='street', bark='pro_ambush', hint='Aim'),
    # the first control hint, where you start in the flat (Pro_Flat); story.json chains Fire after Aim
    dict(position=[-9.75, 22.9, 68.8], size=[3.0, 2.5, 3.0], solid=False, hidden=True, tag='Hint_ProMove', hint='Move'),
    # ...and where he wakes (Pro_Wake: the chapter's start); the hint shows once, whichever he's in first
    dict(position=[-9.6, 22.9, 63.55], size=[2.0, 2.5, 1.0], solid=False, hidden=True, tag='Hint_ProWake', hint='Move'),
]
# Crates staggered down the road between the strip and the guards, so the fight has cover (C) to move through;
# the middle lane (x 0.3..2.8) stays open for prologue_street.txt's walk up the road. Art/scenarios/street_cover.txt.
STREET_COVER = [dict(position=p, size=s, color='#8E6A44', tag='StreetCover', model='crate') for p, s in [
    ([4.1, 1.6, 60.0], [2.6, 1.4, 1.2]), ([-1.05, 1.4, 54.5], [2.7, 1.0, 1.2]),
    ([-4.6, 1.82, 50.5], [2.0, 1.4, 1.2]), ([-1.05, 1.6, 43.5], [2.7, 1.4, 1.2])]]   # (the east lane: the Rusher's run)
CHECKPOINT_ORDERS = {'Pro_CP1': 703, 'Pro_CP2': 704}   # the street (702) comes first now; 701 stays the chapter's start (the flat)


def street_fight(level, boxes):
    """The street fight into the level: its guards, perception on, its zones; the dump's later checkpoints renumbered."""
    level['guardPerception'] = True
    level['guards'] = [dict(g) for g in STREET_GUARDS]
    for b in boxes:
        if b.get('tag') in CHECKPOINT_ORDERS: b['order'] = CHECKPOINT_ORDERS[b['tag']]
    boxes += [dict(z) for z in STREET_ZONES] + [dict(c) for c in STREET_COVER] + [dict(ALLEY_ZONE)]


def turned(x, z, turn):
    """A point in a kit model's Relic frame (x, z), turned `turn` quarter turns the way the engine turns models."""
    c, s_ = [(1, 0), (0, 1), (-1, 0), (0, -1)][turn % 4]
    return x * c + z * s_, -x * s_ + z * c


def place_kit(origin, kit, name, cx, base, cz, turn, path):
    """Stand kit model `name` with its footprint's middle at (cx, cz), its base at `base`, turned `turn` quarter turns
    (0: its front faces -z, 1: -x, 3: +x). Its decor goes in PLACED; returns its collision as hidden parts."""
    k = kit[name]
    sx, sy, sz = k['size']
    PLACED.append(dict(shape='model', model=name, position=[round(cx, 3), round(base, 3), round(cz, 3)],
                       size=[sz, sy, sx] if turn % 2 else [sx, sy, sz], turn=turn % 4, tag=name))
    out = []
    for bx0, bx1, by0, by1, bz0, bz1 in k['boxes']:
        corners = [turned(x, -y, turn) for x in (bx0, bx1) for y in (by0, by1)]   # Blender (x, y) -> Relic (x, -y)
        xs = [q[0] for q in corners]; zs = [q[1] for q in corners]
        q = part(origin, path, [cx + (min(xs) + max(xs)) / 2, base + (bz0 + bz1) / 2, cz + (min(zs) + max(zs)) / 2],
                 [max(xs) - min(xs), bz1 - bz0, max(zs) - min(zs)], 'c4a882')
        q['transparency'] = 1.0       # collision only: the model is what's drawn
        out.append(q)
    return out


TREE_SIZE = (6.58, 7.5, 5.07)    # street_tree.glb's size (x, up, z): Art/build_street_nature.py's printout


def city(origin):
    """The block by the yard, the street segments and the two rows of blocks along them: their collision parts."""
    kit = json.load(open(KIT))
    PLACED.clear(); BOXES.clear()
    out = place_kit(origin, kit, 'city_block_parking', 1.5, GROUND_Y, -1.0, 0, 'Prologue/City/Block')
    for i in range(STREET_SEGS):
        cz = STREET_Z0 + STREET_SEG * (i + 0.5)
        out += place_kit(origin, kit, 'city_street', STREET_X, GROUND_Y, cz, 0, 'Prologue/City/Street')
        # A scanned tree in each of the street's pits (build_city.py street(): x +-5.7, y +-3.75/11.25; its trunk's
        # collision is the street's), turned a different way each so the row doesn't repeat.
        for j, (s, y) in enumerate((s, y) for s in (-1, 1) for y in (-11.25, -3.75, 3.75, 11.25)):
            t = (i * 8 + j * 3) % 4
            PLACED.append(dict(shape='model', model='street_tree', position=[round(STREET_X + s * 5.7, 3), round(GROUND_Y + 0.08, 3), round(cz - y, 3)],
                               size=[TREE_SIZE[2], TREE_SIZE[1], TREE_SIZE[0]] if t % 2 else list(TREE_SIZE), turn=t, tag='street_tree'))
    for row, side in ((WEST_ROW, -1), (EAST_ROW, 1)):
        z = STREET_Z0
        for name in row:
            k = kit[name]
            width, front = k['size'][0], k['front']
            # West blocks face +x (turn 3), east ones -x (turn 1); their front face on the building line.
            cx = STREET_X + side * (BUILDING_LINE + front)
            out += place_kit(origin, kit, name, cx, BLOCK_Y, z + width / 2, 3 if side < 0 else 1, 'Prologue/City/Block')
            z += width
    # You start in the flat halfway up the west row's last block, at the street's far end, facing out to its balcony.
    name, turn = WEST_ROW[-1], 3
    k = kit[name]
    cx = STREET_X - (BUILDING_LINE + k['front'])
    cz = STREET_Z0 + sum(kit[n]['size'][0] for n in WEST_ROW) - k['size'][0] / 2
    ix, iz = turned(k['inside'][0], -k['inside'][1], turn)
    lx, lz = turned(k['look'][0], -k['look'][1], turn)
    START.update(pos=[round(cx + ix, 3), round(BLOCK_Y + k['inside'][2] + 0.02, 3), round(cz + iz, 3)],
                 yaw=round(math.degrees(math.atan2(lx, lz)), 1))
    # Its real furniture (Art/build_furniture.py's models; build_city.py records where each piece stands). The models'
    # fronts face +z in their own frame; a piece's facing is in the kit's Blender frame (x, y), so Relic (x, -y).
    sizes = json.load(open(FURNITURE))
    FURN_INSET = 0.04
    for model, x, y, z, fx, fy, solid in k.get('furniture', []):
        px, pz = turned(x, -y, turn)
        want = turned(fx, -fy, turn)
        t = next(t for t in range(4) if all(abs(a - b) < 1e-6 for a, b in zip(turned(0, 1, t), want)))
        w, h, d = sizes[model]
        pillows = model == 'furn_pillows' and x < 0 and z > 15   # the start flat's (not the mirrored north flats')
        PLACED.append(dict(shape='model', model=model, position=[round(cx + px, 3), round(BLOCK_Y + z, 3), round(cz + pz, 3)],
                           size=[d, h, w] if t % 2 else [w, h, d], turn=t, tag='Pillows' if pillows else 'furniture'))
        if pillows: BOXES.append(pillows_on_floor(cx + px, BLOCK_Y + z - PILLOW_SEAT, cz + pz))
        if solid:   # its collision: a box of its own, so walking into a sofa or a table doesn't vault it (PlayerVault.cs)
            cw, cd = w - 2 * FURN_INSET, d - 2 * FURN_INSET   # a little inside the model's bounds: its legs and arms flare out
            q = part(origin, 'Prologue/City/Furniture', [cx + px, BLOCK_Y + z + h / 2, cz + pz], [cd, h, cw] if t % 2 else [cw, h, cd], 'c4a882')
            q['transparency'] = 1.0   # collision only: the model is what's drawn
            out.append(q)
    # Things you press E at in it (build_city.py's big_flat 'things'): boxes go into the level as they are, lights as decor.
    for th in k.get('things', []):
        th = dict(th)
        if 'light' in th:
            x, y, z = th.pop('light')
            PLACED.append(dict(shape='light', position=[round(cx + y, 3), round(BLOCK_Y + z, 3), round(cz + x, 3)], **th))
            continue
        x0, x1, y0, y1, z0, z1 = th.pop('box')
        BOXES.append(dict(position=[round(cx + (y0 + y1) / 2, 3), round(BLOCK_Y + (z0 + z1) / 2, 3), round(cz + (x0 + x1) / 2, 3)],
                          size=[round(y1 - y0, 3), round(z1 - z0, 3), round(x1 - x0, 3)], **th))
    wall_marks(origin, out, START['pos'])
    return out


# Old posters and sprayed tags (decor "poster" / "graffiti", Game/Posters.cs): on the shop fronts down the street, and
# in the start flat. Each is laid flat on the first wall a ray meets from where it's aimed: (kind, from, direction,
# width, height, seed, paint). The street's rays start over the road, at the height the mark's middle is; the zs keep\n# on shutters and piers, not over the shops' open fronts (their collision is shut, their models open); clear of the street trees (x +-5.7 off the middle, z 3.75 and 11.25 either side of each segment's middle).
MARKS = [('poster', (-3.0, 1.95, 19.5), 'w', 0.6, 0.8, 1, None), ('poster', (-3.0, 1.85, 20.3), 'w', 0.6, 0.8, 2, None),
         ('graffiti', (-3.0, 1.75, 21.9), 'w', 1.4, 0.65, 0, '#2C2C30'), ('poster', (-3.0, 2.0, 42.6), 'w', 0.6, 0.8, 0, None),
         ('poster', (-3.0, 1.9, 59.6), 'w', 0.6, 0.8, 3, None),
         ('poster', (-3.0, 1.95, 60.35), 'w', 0.6, 0.8, 2, None),
         ('poster', (6.0, 1.9, 24.0), 'e', 0.6, 0.8, 3, None),
         ('poster', (6.0, 2.0, 45.5), 'e', 0.6, 0.8, 1, None), ('poster', (6.0, 1.9, 46.25), 'e', 0.6, 0.8, 0, None),
         ('graffiti', (6.0, 1.6, 57.0), 'e', 1.8, 0.75, 0, '#2C2C30'), ('graffiti', (6.0, 1.5, 70.0), 'e', 1.5, 0.65, 2, '#7A2A24')]
FLAT_MARKS = [('poster', (0.0, 1.55, 0.0), 'n', 0.5, 0.68, 1, None)]   # from the start: Rook's own, a gig he went to
DIRS = dict(w=(-1, 0, 0), e=(1, 0, 0), n=(0, 0, 1), s=(0, 0, -1))


def wall_marks(origin, parts, start):
    boxes = [m_box(p, origin) for p in parts if p['path'] == 'Prologue/City/Block']

    def hit(o, d):
        best = None
        for lo, hi in boxes:
            if all(lo[i] <= o[i] <= hi[i] for i in range(3)): continue
            t0, t1, axis = -1e9, 1e9, -1
            for i in range(3):
                if d[i] == 0:
                    if not lo[i] <= o[i] <= hi[i]: break
                    continue
                a, b = (lo[i] - o[i]) / d[i], (hi[i] - o[i]) / d[i]
                if a > b: a, b = b, a
                if a > t0: t0, axis = a, i
                t1 = min(t1, b)
            else:
                if t0 <= t1 and t0 > 0 and (best is None or t0 < best[0]): best = (t0, axis)
        return best

    marks = [(k, o, dn, w, h, s, c) for k, o, dn, w, h, s, c in MARKS]
    marks += [(k, (start[0] + o[0], start[1] + o[1], start[2] + o[2]), dn, w, h, s, c) for k, o, dn, w, h, s, c in FLAT_MARKS]
    for kind, o, dn, w, h, seed, paint in marks:
        d = DIRS[dn]
        got = hit(o, d)
        if not got or got[0] > 12: print('[marks] no wall for', kind, o, dn); continue
        t, axis = got
        thick = 0.01
        gap = 0.1 if kind == 'graffiti' else 0.004   # (the fronts' render stands up to ~8 cm proud of their collision: the paint,
        # multiplied into what's behind it, can stand off that far unseen)
        c = [o[i] + d[i] * (t - thick / 2 - gap) for i in range(3)]
        size = [w, h, thick] if axis == 2 else [thick, h, w]
        m = dict(shape=kind, position=[round(v, 3) for v in c], size=size, seed=seed, tag='wall_' + kind)
        if paint: m['color'] = paint
        PLACED.append(m)


# ---------------------------------------------------------------- the alley
# After the rocket you fall into the first storey's north flat; the way out is down the stairs, through the corner shop
# on the start block's ground floor and its stock room (build_city.py store()), and out of its back door into this
# alley along the block's north end, roofed over with sheets of corrugated iron: out of the helicopter's sight
# (matthew: "the alley is to hide from the helicopter"). Shut at its west end; it comes out on the street's far end.
ALLEY_Z0, ALLEY_Z1 = 81.9, 85.5          # the start block's north wall; the back of the building across it
ALLEY_X0, ALLEY_X1 = -27.6, -5.3         # its shut west end; the street
ALLEY_DOOR_X = -23.05                    # the shop's back door (build_city.py store(): bdoor)
ALLEY_ZONE = dict(position=[-16.5, 2.2, 83.7], size=[6.0, 2.6, 3.4], solid=False, hidden=True, tag='Pro_Alley',
                  bark='pro_alley')   # under the iron: out of sight (story.json moves the objective on)


def alley(origin):
    """The alley's parts: its ground, the building across it, the iron roof over it and what's left lying in it."""
    path = 'Prologue/City/Alley'
    out = []
    zc, zw = (ALLEY_Z0 + ALLEY_Z1) / 2, ALLEY_Z1 - ALLEY_Z0
    xc, xw = (ALLEY_X0 + ALLEY_X1) / 2, ALLEY_X1 - ALLEY_X0
    def add(centre, size, color, rot=None, collide=True):
        out.append(part(origin, path, centre, size, color, rot=rot, collide=collide))
    def lo(x0, x1, y0, y1, z0, z1, color, collide=True):   # a box from its bounds (x, y up, z)
        add([(x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2], [x1 - x0, y1 - y0, z1 - z0], color, collide=collide)
    lo(ALLEY_X0, ALLEY_X1, 0.86, 0.92, ALLEY_Z0, ALLEY_Z1, '7f786a')                        # packed dirt and old concrete
    for x0, x1, z0, z1 in ((-22.0, -19.5, 82.6, 83.9), (-14.0, -11.8, 83.0, 84.6), (-9.5, -7.6, 82.2, 83.2)):
        lo(x0, x1, 0.92, 0.925, z0, z1, '6c6658', collide=False)                             # darker patches (oil, damp)
    lo(ALLEY_DOOR_X - 0.8, ALLEY_DOOR_X + 0.8, 0.92, 1.02, ALLEY_Z0, ALLEY_Z0 + 0.65, '9d978c')   # the back door's step
    # The building across it: two storeys of brick backing onto the alley, barred windows, a shut steel door, an air
    # cooler on a bracket, a drainpipe, a plastic water tank.
    lo(ALLEY_X0, ALLEY_X1, 0.9, 8.4, ALLEY_Z1, ALLEY_Z1 + 9.0, '9a6a54')
    lo(ALLEY_X0, ALLEY_X1, 8.4, 8.9, ALLEY_Z1 - 0.15, ALLEY_Z1 + 9.0, 'b8ad98')
    for x in (-25.0, -19.0, -15.6, -10.0, -7.0):
        for y in (2.2, 5.4):
            if (x, y) == (-15.6, 2.2): continue
            lo(x - 0.5, x + 0.5, y, y + 1.0, ALLEY_Z1 - 0.02, ALLEY_Z1, '2a2826', collide=False)
            for k in range(5):
                bx = x - 0.4 + k * 0.2
                lo(bx - 0.015, bx + 0.015, y, y + 1.0, ALLEY_Z1 - 0.07, ALLEY_Z1 - 0.02, '3b3936', collide=False)
            lo(x - 0.6, x + 0.6, y - 0.08, y, ALLEY_Z1 - 0.12, ALLEY_Z1, 'c8c0ae', collide=False)
    lo(-16.2, -15.0, 0.92, 3.1, ALLEY_Z1 - 0.04, ALLEY_Z1, '4a5a52', collide=False)          # its back door, shut
    lo(-16.35, -14.85, 3.1, 3.2, ALLEY_Z1 - 0.2, ALLEY_Z1, '8e8c86', collide=False)
    lo(-19.4, -18.6, 3.0, 3.6, ALLEY_Z1 - 0.65, ALLEY_Z1, 'c9c6bc')                           # an air cooler
    lo(-19.3, -18.7, 3.35, 3.55, ALLEY_Z1 - 0.67, ALLEY_Z1 - 0.65, '5e5c58', collide=False)
    lo(-12.6, -12.48, 0.92, 8.4, ALLEY_Z1 - 0.12, ALLEY_Z1, '5a5c5e', collide=False)         # a drainpipe
    lo(-9.8, -8.8, 0.92, 2.1, ALLEY_Z1 - 1.0, ALLEY_Z1, '3a6ea8')                             # a water tank
    lo(-9.7, -8.9, 2.1, 2.2, ALLEY_Z1 - 0.9, ALLEY_Z1 - 0.1, '2e5a8c')
    lo(ALLEY_X0, ALLEY_X1, 2.75, 2.85, ALLEY_Z0, ALLEY_Z0 + 0.1, '5a5c5e', collide=False)   # a water main along the block
    # The west end shut by a wall, rubble at its foot.
    lo(ALLEY_X0 - 0.4, ALLEY_X0, 0.9, 4.2, ALLEY_Z0, ALLEY_Z1, 'b98a68')
    # What's lying about: a skip, gas bottles, crates, sacks of rubbish, a pallet against the wall.
    lo(-21.2, -19.4, 0.92, 2.05, ALLEY_Z1 - 1.15, ALLEY_Z1 - 0.05, '4a6a52')
    lo(-21.3, -19.3, 2.05, 2.12, ALLEY_Z1 - 1.2, ALLEY_Z1, '3e5a46', collide=False)
    for i, x in enumerate((-24.9, -24.55)):
        lo(x - 0.15, x + 0.15, 0.92, 2.0, ALLEY_Z1 - 0.4, ALLEY_Z1 - 0.1, 'a8452f' if i == 0 else '6f8597')
    for x, y, z in ((-13.2, 0.92, 84.7), (-12.6, 0.92, 84.7), (-12.9, 1.42, 84.7)):
        lo(x - 0.28, x + 0.28, y, y + 0.48, z - 0.3, z + 0.3, '8e6a44')
    for x, z, t in ((-17.4, 85.0, 20), (-17.0, 84.7, -35), (-6.9, 84.9, 60)):
        add([x, 1.12, z], [0.7, 0.4, 0.55], '2e3a2e', rot=rot_axis('y', t))
    add([-11.0, 1.6, ALLEY_Z0 + 0.22], [1.2, 1.4, 0.12], '8a6a4a', rot=rot_axis('x', -12))
    # The iron roof: corrugated sheets laid on poles across from the block's wall to the building's (one missing: a
    # shaft of daylight), each sloping down to the north; the east end under a tarp and lines of washing.
    for i, x in enumerate((-26.4, -24.4, -22.4, -20.4, -18.4, -16.4, -12.4, -10.4)):
        lo(x - 1.05, x - 0.95, 3.08, 3.2, ALLEY_Z0, ALLEY_Z1, '6a5a44', collide=False)       # a pole
        rot = rot_axis('x', 6)
        col = ('8a6a52', '7e7c76', 'a08a6a')[i % 3]
        add([x, 3.35, zc], [2.04, 0.03, zw + 0.3], col, rot=rot, collide=False)
        for k in range(7):
            add([x - 0.9 + k * 0.3, 3.38, zc], [0.06, 0.04, zw + 0.3], col, rot=rot, collide=False)
    lo(-8.0, -7.92, 2.95, 2.97, ALLEY_Z0, ALLEY_Z1, 'd8d4c8', collide=False)                 # washing lines
    lo(-6.5, -6.42, 2.95, 2.97, ALLEY_Z0, ALLEY_Z1, 'd8d4c8', collide=False)
    for x, z0, w, col in ((-7.96, 82.4, 0.7, 'c8b8a0'), (-7.96, 83.4, 0.5, '8a2a2a'), (-7.96, 84.3, 0.6, '3a5a7a'),
                          (-6.46, 82.6, 0.9, 'e8e2d0'), (-6.46, 83.9, 0.55, '6a7a4a')):
        lo(x - 0.01, x + 0.01, 2.95 - w, 2.95, z0, z0 + 0.5, col, collide=False)
    add([-8.8, 3.25, zc], [1.8, 0.03, zw + 0.4], '3a5a7a', rot=rot_axis('x', -4), collide=False)   # a tarp
    return out


def in_street(p, origin):
    """A part standing where the street and its blocks now are (rock props, the yard fence across the street's end)."""
    x, z = (p['pos'][0] - origin[0]) * S, (p['pos'][2] - origin[2]) * S
    if 'PropSpot' in p['tags'].split(','):
        return any(pad['x0'] - 2 < x < pad['x1'] + 2 and pad['z0'] - 2 < z < pad['z1'] + 2 for pad in (STREET_PAD, BLOCK_PAD))
    return '/Yard/Fence/' in p['path'] and STREET_X - 8.2 < x < STREET_X + 8.2 and 11.0 < z < 15.5


# The dump's zones for climbing its old tower (barks about the ladder, the pipe, the view; climb hints; checkpoints up
# its floors): nothing to climb now, so they go. The yard, the door, the two ground checkpoints and Pro_End stay.
OLD_TOWER_ZONES = {'Prologue/Zones/' + n for n in ('Bark_ProClimb', 'Bark_ProLadder', 'Bark_ProPipe', 'Bark_ProView',
                                                   'Bark_ProInside', 'Hint_ProClimb', 'Hint_ProClamber',
                                                   'Pro_CP3', 'Pro_CP4', 'Pro_CP5')}


def edit(parts, origin, ground):
    """ground(x, z): the terrain's height (metres) there, after raise_pad: what the ruins are built on."""
    import port_prologue_ruins
    parts = [p for p in parts if not p['path'].startswith('Prologue/Tower/') and p['path'] not in OLD_TOWER_ZONES
             and not in_street(p, origin)]
    ruins, info = port_prologue_ruins.build(origin, ground)
    parts = parts + ruins + city(origin) + alley(origin)
    parts, fences = wire_fences(parts, origin)
    parts = [p for p in parts if not in_street(p, origin)]     # the fence's wires too, once they're made
    lift_darks(parts)
    print(f'  edits: old tower removed, {len(PLACED)} city models placed, {fences} fence sheets wired')
    for name, r in info.items():
        print(f'  ruin {name}: stones up the {r["face"]} face from {r["foot"][1]:.2f} to the floor at {r["floor"]:.2f}, '
              f'then to the roof at {r["top"]:.2f}; foot at {r["foot"][0]:.2f} {r["foot"][2]:.2f}, lip at {r["lip"][0]:.2f} {r["lip"][2]:.2f}')
        if 'corner' in r:
            c = r['corner']
            print(f'  ruin {name} corner: stone (x z top) {c["stone"][0]:.2f} {c["stone"][2]:.2f} {c["stone"][1]:.2f} '
                  f'round to {c["target"][0]:.2f} {c["target"][2]:.2f} {c["target"][1]:.2f}, then up that face to the roof')
    return parts
