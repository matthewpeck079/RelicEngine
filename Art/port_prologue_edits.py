"""Our own changes to the Prologue on top of the Roblox dump, applied by Art/port_roblox_level.py on every run.

    edit(parts, origin) -> parts      (the dump's parts, changed, plus authored ones in the same form)

- War damage made real: the dump's "holes" were dark backing blocks and chunks stuck on an intact wall. Each hole now
  cuts the wall, window and stains it sits on, keeping the pale broken chunks and rebar round its edge.
- The fence's diamond-plate "Mesh" (a 55% see-through sheet) becomes welded wire, so it reads as a fence.
- Near-black parts (tyres, chassis) are lifted a little: Relic's shade is darker than Roblox's ambient.
- One look for "grab this" on every hold (HOLD_*): a pale chipped stone lip with a worn yellow edge. The tower's
  ledges get it; holds are authored as `hold(...)` (body, pale cap named "rock" = climbable, yellow edge, broken bits).
- The climb from the 27.2 m balcony to the roof: broken stones up the east pier, through a broken gap in the cornice.
Everything is in metres and turned into dump-style parts (studs), so the converter bakes it and makes its collision.
"""
import math, random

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


def raise_pad(meta, rows, origin, pad=PAD):
    """Lift terrain columns (in place) under the station's pad to pad['top'] metres, eased out over pad['ease'] m."""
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
            if want > h + 0.005:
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
def cut_holes(parts, origin):
    """Each War/Holes cluster (chunks + rebar round a blast) cuts the wall it sits on; its dark backing goes."""
    tower = 'Prologue/Tower/'
    holes = [p for p in parts if p['path'].startswith(tower + 'War/Holes/') and p['name'] in ('Chunk', 'Rebar')]
    clusters = {}
    for p in holes:
        lo, hi = m_box(p, origin)
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]
        k = (round(c[0] / 3), round(c[1] / 3))
        clusters.setdefault(k, []).append(c)
    regions = []
    for cs in clusters.values():
        xs = [c[0] for c in cs]; ys = [c[1] for c in cs]; zs = [c[2] for c in cs]
        regions.append((min(xs) + 0.15, max(xs) - 0.15, min(ys) + 0.1, max(ys) - 0.1, sum(zs) / len(zs)))
    cut_groups = ('Shell/', 'Windows/', 'War/Pocks/', 'War/Stains/', 'Weathering/')

    def in_hole(p):
        if not p['path'].startswith(tower): return False
        rel = p['path'][len(tower):]
        if not rel.startswith(cut_groups) or '_Pier' in p['name'] or 'Jamb' in p['name']: return False
        lo, hi = m_box(p, origin)
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]
        return any(x0 <= c[0] <= x1 and y0 <= c[1] <= y1 and abs(c[2] - z) < 0.8 for x0, x1, y0, y1, z in regions)

    dark = lambda p: p['path'].startswith((tower + 'War/Holes/', tower + 'War/Blast/')) and p['name'] in ('Chunk', 'Debris') and lum(p['color']) < 70
    kept = [p for p in parts if not in_hole(p) and not dark(p)]
    return kept, len(parts) - len(kept), len(regions)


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


def mount_dishes(parts, origin):
    """The satellite dishes hung in the air off the tower's faces: each gets an arm back to its wall."""
    extra = []
    for p in parts:
        if not p['path'].startswith('Prologue/Tower/Weathering/Dish'): continue
        lo, hi = m_box(p, origin)
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]
        if abs(c[0]) > 7.3:
            face = math.copysign(7.6, c[0]); a = [(face + c[0]) / 2, c[1], c[2]]; s = [abs(c[0] - face) + 0.05, 0.05, 0.05]
        else:
            face = math.copysign(4.72, c[2]); a = [c[0], c[1], (face + c[2]) / 2]; s = [0.05, 0.05, abs(c[2] - face) + 0.05]
        extra.append(part(origin, 'Prologue/Holds/DishArm', a, s, '6e6a62', collide=False))
    return parts + extra


def lift_darks(parts):
    for p in parts:
        r, g, b = (int(p['color'][i:i + 2], 16) for i in (0, 2, 4))
        if max(r, g, b) < 64:
            p['color'] = '%02x%02x%02x' % tuple(int(36 + v * 0.7) for v in (r, g, b))   # tyre 1e1e1e -> 393939


# The tower's own grab edges (its "shiny ledges", lifted to the top they lie against): the way they face, the face's
# x or z, the span along it, and the top. Measured from the dump (Tower/ClimbRoute).
LEDGES = [
    ('annex roof edge', '+x', 12.44, (-4.43, 1.55), 4.54),
    ('shaft top (ladder)', '+z', -4.21, (7.09, 10.19), 14.26),
    ('balcony (pipe top)', '-z', -4.69, (7.20, 9.36), 27.19),
]


def mark_ledges(parts, origin):
    """The tower's own climbable ledges take the hold look: a pale chipped band on top, a worn yellow front edge."""
    extra = []
    for name, normal, face, (a, b), top in LEDGES:
        ax = normal[1]; sgn = 1 if normal[0] == '+' else -1
        mid, span = (a + b) / 2, b - a

        def at(n, y):
            return [face + sgn * n, y, mid] if ax == 'x' else [mid, y, face + sgn * n]

        def sz(h, d):
            return [d, h, span] if ax == 'x' else [span, h, d]

        path = 'Prologue/Holds/Ledge ' + name
        extra.append(part(origin, path + '/Cap', at(-0.13, top + 0.004), sz(0.012, 0.28), HOLD_CAP, collide=False))
        extra.append(part(origin, path + '/Edge', at(0.006, top - 0.03), sz(0.07, 0.012), MARK, collide=False))
    return parts + extra


def gap_crown(parts, origin, z0, z1):
    """A broken gap in the east cornice and parapet between z0 and z1 (where the stones reach the roof)."""
    out = []
    for p in parts:
        if not (p['path'].startswith('Prologue/Tower/Facade/East/Crown') or p['path'] == 'Prologue/Tower/Roof/Parapet'):
            out.append(p); continue
        lo, hi = m_box(p, origin)
        if not (lo[2] < z0 and hi[2] > z1 and lo[0] > 6.5):
            out.append(p); continue
        R = p['rot']
        j = max(range(3), key=lambda k: abs(R[6 + k]))   # the part's own axis that lies along world z (they're quarter-turned)
        if p['path'].endswith('/Crown'):
            # Broken ends: chunks of the cornice still hanging on at both sides of the gap.
            rng = random.Random(7)
            for zc in (z0, z1):
                for k in range(3):
                    s = rng.uniform(0.18, 0.34)
                    c = [rng.uniform(lo[0] + 0.1, hi[0] - 0.1), rng.uniform(lo[1] + 0.2, hi[1] - 0.15), zc + rng.uniform(-0.12, 0.12)]
                    rot = mul(rot_axis('x', rng.uniform(-35, 35)), rot_axis('y', rng.uniform(-30, 30)))
                    out.append(part(origin, 'Prologue/Holds/CrownBreak', c, [s, s * 0.8, s * 0.9], p['color'], rot=rot, collide=False))
        for a, b in ((lo[2], z0), (z1, hi[2])):
            q = dict(p); q['pos'] = list(p['pos']); q['size'] = list(p['size'])
            q['pos'][2] = origin[2] + (a + b) / 2 / S
            q['size'][j] = (b - a) / S
            out.append(q)
    return out


# The stones from the balcony (27.18 m) up the east pier (x 7.60, z -1.93..-0.95) to its top at 36.0 m, through a
# gap broken in the cornice. The first is 2.2 m over the balcony floor (a standing jump's grab); then 0.7 of the
# measured reach at most (leap up 1.86 m -> 1.3 m): these are 1.10 m apart.
BALCONY_TO_ROOF = [29.38, 30.48, 31.59, 32.69, 33.79, 34.90, 36.0]


def edit(parts, origin):
    info = {}
    parts, cut, nholes = cut_holes(parts, origin)
    parts, fences = wire_fences(parts, origin)
    lift_darks(parts)
    parts = mount_dishes(parts, origin)
    parts = mark_ledges(parts, origin)
    for p in parts:   # the service ladder and the drainpipe: worn yellow, like every hold's edge
        if p['path'].startswith('Prologue/Tower/ClimbRoute/') and p['name'] in ('Ladder', 'Rail', 'Rung', 'Drainpipe'):
            p['color'] = MARK
        # The balcony's little brackets: climbing the pipe from its east side (the way you come off the ladder) the
        # head met one at 24.8 m and the climb stopped there for good. They're decoration: walk-through.
        if p['path'] == 'Prologue/Tower/ClimbRoute/Bracket':
            p['collide'] = False
    # The drainpipe can only be climbed to its top from its south side: from the east (where the ladder lets you off)
    # the balcony's slab is right over your head at 25 m and the climb stops there. A broken pillar stub on the shaft
    # top closes the east side (2 m: too tall to clamber onto), so you walk round and take the pipe from the south.
    parts.append(part(origin, 'Prologue/Holds/PipeStub', [7.94, 15.26, -4.88], [0.48, 2.0, 0.28], 'a49478'))
    for k, (y, tilt) in enumerate(((16.32, 14), (16.18, -9))):
        parts.append(part(origin, 'Prologue/Holds/PipeStubBreak', [7.94 + (k - 0.5) * 0.18, y, -4.88], [0.22, 0.16, 0.26], 'a49478',
                          rot=rot_axis('z', tilt), collide=False))
    parts = gap_crown(parts, origin, -2.15, -0.75)
    for i, top in enumerate(BALCONY_TO_ROOF):
        parts += hold(origin, f'EastPier{i + 1}', '+x', 7.60, -1.44, top, seed=100 + i)
    print(f'  edits: {nholes} holes cut ({cut} parts out), {fences} fence sheets wired, {len(BALCONY_TO_ROOF)} stones balcony -> roof')
    for name, r in info.items():
        print(f'  ruin {name}: stones up the {r["face"]} face from {r["foot"][1]:.2f} to the floor at {r["floor"]:.2f}, '
              f'then to the roof at {r["top"]:.2f}; foot at {r["foot"][0]:.2f} {r["foot"][2]:.2f}, lip at {r["lip"][0]:.2f} {r["lip"][2]:.2f}')
    return parts
