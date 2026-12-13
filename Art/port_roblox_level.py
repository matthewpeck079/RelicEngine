"""Roblox world dump (Port/roblox/world/<Level>.tsv) -> Relic level (Content/Levels/<level>.json) + baked models.

    py Art/port_roblox_level.py [Prologue ...]      (re-runnable; overwrites its own outputs)

What comes out, per level:
  Content/Models/rbx_<level>_<n>.glb   every visible part baked into meshes (exact shapes, rotations and colours),
                                       one file per 64 m tile, drawn as decor "model" (turn 0, size = exact bounds).
  Content/Levels/<level>.json          hidden solid boxes for collision, the models, zones, lights, spawn.
  Content/Levels/roblox/<level>_markers.json  every named zone/marker with its Roblox name, tags and attributes, in Relic
                                       coordinates (for the Story slice to hook), plus the transform used.

Transform: relic = (roblox_studs - ORIGIN[level]) * 0.36. Both engines are right-handed, y up: no axis flip.
0.36 m/stud: the Roblox avatar is 5 studs tall (GameSettings.lua), Relic's player 1.8 m.
Relic boxes can't rotate, so rotated parts collide as a few axis-aligned boxes (vertical-column slices merged).
"""
import csv, json, math, os, struct, sys
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORLD = os.path.join(ROOT, 'Port', 'roblox', 'world')
MODELS = os.path.join(ROOT, 'Content', 'Models')
LEVELS = os.path.join(ROOT, 'Content', 'Levels')

S = 0.36                      # metres per stud
TILE = 64.0                   # metres: one model file per tile (culling)
MAX_VERTS = 65000             # raylib meshes use 16-bit indices
CLEAR = 0.3                   # Roblox Transparency from which a part is drawn see-through (glass is 0.42-0.55)

# Per level: origin (studs) and which terrain region it stands on, plus where the player starts.
LEVELS_CFG = {
    'Prologue': dict(origin=(-6000.0, 0.0, 6000.0), terrain='P', spawn='Pro_CP1', start_marker='Pro_Start', crop_groups=('City', 'Yard', 'Zones'), look='Desert', ambience='street'),
}

PART_CLASSES = {'Part', 'WedgePart', 'CornerWedgePart', 'TrussPart', 'MeshPart', 'UnionOperation', 'Seat', 'SpawnLocation'}
TERRAIN_COLORS = {896: '636466', 912: '947c5f', 1280: '6f7e3e', 1284: '6a8640', 1296: 'cfcba7', 1328: 'ebfdff',
                  1344: '797062', 1360: '8c8268'}


# ---------------------------------------------------------------- reading
def read_parts(name):
    rows = list(csv.DictReader(open(os.path.join(WORLD, name + '.tsv'), encoding='utf-8'), delimiter='\t'))
    parts, lights = [], []
    last_by_path = {}
    for r in rows:
        cls = r['class']
        if cls in PART_CLASSES:
            p = dict(
                path=r['path'], name=r['path'].rsplit('/', 1)[-1], cls=cls, shape=r['shape'],
                pos=[float(r['px']), float(r['py']), float(r['pz'])],
                rot=[float(r[k]) for k in ('r00', 'r01', 'r02', 'r10', 'r11', 'r12', 'r20', 'r21', 'r22')],
                size=[float(r['sx']), float(r['sy']), float(r['sz'])],
                material=r['material'], color=r['color'] or 'a3a2a5',
                transparency=float(r['transparency'] or 0), collide=r['cancollide'] == 'true',
                mesh=r['meshid'] or '', tags=r['tags'] or '', attrs=r['attributes'] or '')
            parts.append(p)
            last_by_path[r['path']] = p
        elif cls in ('PointLight', 'SpotLight', 'SurfaceLight'):
            # Lights sit inside a part (their own position is 0,0,0): the dump is depth-first, so it's the last one seen.
            parent = last_by_path.get(r['path'].rsplit('/', 1)[0])
            if parent is None: continue
            kv = dict(x.split('=', 1) for x in r['tags'].split(';') if '=' in x)
            if kv.get('Enabled', 'true') != 'true': continue
            lights.append(dict(pos=parent['pos'], color=r['material'], brightness=float(kv.get('Brightness', 1)),
                               range=float(kv.get('Range', 16)), path=r['path']))
    return parts, lights


# ---------------------------------------------------------------- geometry
def mat_apply(R, v):
    return (R[0] * v[0] + R[1] * v[1] + R[2] * v[2],
            R[3] * v[0] + R[4] * v[1] + R[5] * v[2],
            R[6] * v[0] + R[7] * v[1] + R[8] * v[2])


def local_polys(shape, cls, hx, hy, hz):
    """Convex shape as outward polygons (lists of local points), smooth: per-vertex normals or None."""
    if cls in ('WedgePart', 'CornerWedgePart'):
        # Roblox wedge: full bottom, tall face at +Z, slope rising from the -Z bottom edge to the +Z top edge.
        a, b, c, d = (-hx, -hy, -hz), (hx, -hy, -hz), (hx, -hy, hz), (-hx, -hy, hz)
        e, f = (-hx, hy, hz), (hx, hy, hz)
        return [([a, b, c, d], None), ([d, c, f, e], None), ([a, e, f, b], None), ([a, d, e], None), ([b, f, c], None)]
    if shape == 'Cylinder':
        r = min(hy, hz); n = 16
        ring = [(math.cos(2 * math.pi * i / n), math.sin(2 * math.pi * i / n)) for i in range(n)]
        polys = [([(-hx, r * c, r * s) for c, s in ring], None), ([(hx, r * c, r * s) for c, s in ring], None)]
        for i in range(n):
            (c0, s0), (c1, s1) = ring[i], ring[(i + 1) % n]
            polys.append(([(-hx, r * c0, r * s0), (hx, r * c0, r * s0), (hx, r * c1, r * s1), (-hx, r * c1, r * s1)],
                          [(0, c0, s0), (0, c0, s0), (0, c1, s1), (0, c1, s1)]))
        return polys
    if shape == 'Ball':
        r = min(hx, hy, hz); nu, nv = 14, 8
        polys = []
        for j in range(nv):
            t0, t1 = math.pi * j / nv - math.pi / 2, math.pi * (j + 1) / nv - math.pi / 2
            for i in range(nu):
                p0, p1 = 2 * math.pi * i / nu, 2 * math.pi * (i + 1) / nu
                ns = [(math.cos(t) * math.cos(p), math.sin(t), math.cos(t) * math.sin(p)) for t, p in
                      ((t0, p0), (t1, p0), (t1, p1), (t0, p1))]
                polys.append(([(r * x, r * y, r * z) for x, y, z in ns], ns))
        return polys
    c = [(sx * hx, sy * hy, sz * hz) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    # index = 4*(x>0) + 2*(y>0) + (z>0)
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return [([c[i] for i in f], None) for f in faces]


def srgb_to_linear(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hex_rgb(h):
    h = h.lstrip('#')
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


class MeshBuilder:
    def __init__(self):
        self.pos, self.nrm, self.col, self.idx = [], [], [], []

    def add_poly(self, pts, normals, rgba):
        # Newell normal, then make it face away from the polygon's own centre's side of the shape (caller keeps convex).
        n = [0.0, 0.0, 0.0]
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
        ln = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2)
        if ln < 1e-12: return
        n = [v / ln for v in n]
        base = len(self.pos)
        for k, p in enumerate(pts):
            self.pos.append(p)
            self.nrm.append(normals[k] if normals else n)
            self.col.append(rgba)
        for k in range(1, len(pts) - 1):
            self.idx.extend((base, base + k, base + k + 1))


def add_part(mb, p, origin, alpha=1.0):
    hx, hy, hz = (s * 0.5 for s in p['size'])
    R = p['rot']
    centre = [(p['pos'][i] - origin[i]) * S for i in range(3)]
    # A MeshPart's mesh isn't here (missing_meshes.md): a magenta box of its exact bounds marks the stand-in.
    r, g, b = hex_rgb('C040C0' if p['cls'] == 'MeshPart' else p['color'])
    rgba = (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), alpha)
    polys = local_polys(p['shape'], p['cls'], hx, hy, hz)
    allpts = [v for pts, _ in polys for v in pts]
    lc = mat_apply(R, [sum(v[i] for v in allpts) / len(allpts) for i in range(3)])
    inner = [centre[i] + lc[i] * S for i in range(3)]      # inside the solid (a wedge's middle isn't its box's)
    for pts, normals in polys:
        # Outward winding: flip polygons whose Newell normal points at the shape's centre.
        w = [tuple(centre[i] + mat_apply(R, v)[i] * S for i in range(3)) for v in pts]
        cen = [sum(q[i] for q in w) / len(w) for i in range(3)]
        nx = sum((w[i][1] - w[(i + 1) % len(w)][1]) * (w[i][2] + w[(i + 1) % len(w)][2]) for i in range(len(w)))
        ny = sum((w[i][2] - w[(i + 1) % len(w)][2]) * (w[i][0] + w[(i + 1) % len(w)][0]) for i in range(len(w)))
        nz = sum((w[i][0] - w[(i + 1) % len(w)][0]) * (w[i][1] + w[(i + 1) % len(w)][1]) for i in range(len(w)))
        if nx * (cen[0] - inner[0]) + ny * (cen[1] - inner[1]) + nz * (cen[2] - inner[2]) < 0:
            w.reverse()
            if normals: normals = list(reversed(normals))
        wn = [mat_apply(R, v) for v in normals] if normals else None
        mb.add_poly(w, wn, rgba)


# ---------------------------------------------------------------- GLB
def write_glb(path, mb, name):
    """One mesh; one primitive per <= MAX_VERTS slice (raylib: 16-bit indices). Returns (min, max)."""
    prims, bin_parts, views, accessors = [], [], [], []
    offset = 0

    def add_view(data, target):
        nonlocal offset
        pad = (-len(data)) % 4
        bin_parts.append(data + b'\0' * pad)
        views.append(dict(buffer=0, byteOffset=offset, byteLength=len(data), target=target))
        offset += len(data) + pad
        return len(views) - 1

    # Split the triangle list into slices that each reference < MAX_VERTS vertices (polygons never share verts).
    tris = [mb.idx[i:i + 3] for i in range(0, len(mb.idx), 3)]
    start = 0
    while start < len(tris):
        lo = min(tris[start])
        end = start
        while end < len(tris) and max(tris[end]) - lo < MAX_VERTS: end += 1
        hi = max(max(t) for t in tris[start:end])
        vs = range(lo, hi + 1)
        P = [mb.pos[v] for v in vs]
        mn = [min(q[i] for q in P) for i in range(3)]
        mx = [max(q[i] for q in P) for i in range(3)]
        pv = add_view(b''.join(struct.pack('<3f', *q) for q in P), 34962)
        nv = add_view(b''.join(struct.pack('<3f', *mb.nrm[v]) for v in vs), 34962)
        cv = add_view(b''.join(struct.pack('<4B', *(min(255, int(round(c * 255))) for c in mb.col[v])) for v in vs), 34962)
        # Planar UVs from the dominant normal axis (surface textures, if a material wants one later).
        uv = []
        for v in vs:
            q, n = mb.pos[v], mb.nrm[v]
            ax = max(range(3), key=lambda i: abs(n[i]))
            a, b = [(q[1], q[2]), (q[0], q[2]), (q[0], q[1])][ax]
            uv.append(struct.pack('<2f', a * 0.5, b * 0.5))
        tv = add_view(b''.join(uv), 34962)
        flat = [i - lo for t in tris[start:end] for i in t]
        iv = add_view(struct.pack('<%dH' % len(flat), *flat), 34963)
        n0 = len(accessors)
        accessors += [
            dict(bufferView=pv, componentType=5126, count=len(P), type='VEC3', min=mn, max=mx),
            dict(bufferView=nv, componentType=5126, count=len(P), type='VEC3'),
            dict(bufferView=cv, componentType=5121, normalized=True, count=len(P), type='VEC4'),
            dict(bufferView=tv, componentType=5126, count=len(P), type='VEC2'),
            dict(bufferView=iv, componentType=5123, count=len(flat), type='SCALAR'),
        ]
        prims.append(dict(attributes=dict(POSITION=n0, NORMAL=n0 + 1, COLOR_0=n0 + 2, TEXCOORD_0=n0 + 3), indices=n0 + 4, material=0))
        start = end
    binary = b''.join(bin_parts)
    gltf = dict(asset=dict(version='2.0', generator='Art/port_roblox_level.py'),
                scene=0, scenes=[dict(nodes=[0])], nodes=[dict(mesh=0, name=name)],
                meshes=[dict(name=name, primitives=prims)],
                materials=[dict(name='roblox_parts', pbrMetallicRoughness=dict(baseColorFactor=[1, 1, 1, 1], metallicFactor=0, roughnessFactor=0.9))],
                buffers=[dict(byteLength=len(binary))], bufferViews=views, accessors=accessors)
    js = json.dumps(gltf, separators=(',', ':')).encode()
    js += b' ' * ((-len(js)) % 4)
    with open(path, 'wb') as f:
        f.write(struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(binary)))
        f.write(struct.pack('<II', len(js), 0x4E4F534A)); f.write(js)
        f.write(struct.pack('<II', len(binary), 0x004E4942)); f.write(binary)
    allp = mb.pos
    return [min(q[i] for q in allp) for i in range(3)], [max(q[i] for q in allp) for i in range(3)]


# ---------------------------------------------------------------- collision
def part_planes(p, origin):
    """The part as world-space planes n.x <= d (metres), for slicing into vertical columns."""
    hx, hy, hz = (s * 0.5 * S for s in p['size'])
    R = p['rot']
    c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
    ax = [(R[0], R[3], R[6]), (R[1], R[4], R[7]), (R[2], R[5], R[8])]   # local x, y, z axes in world
    planes = []
    def add(n, h):
        d = sum(n[i] * c[i] for i in range(3)) + h
        planes.append((n, d))
    if p['cls'] in ('WedgePart', 'CornerWedgePart'):
        add(ax[0], hx); add(tuple(-v for v in ax[0]), hx)
        add(tuple(-v for v in ax[1]), hy); add(ax[2], hz)
        # slope through (y=-hy, z=-hz) and (y=+hy, z=+hz): normal (0, hz, -hy) normalised
        ln = math.hypot(hy, hz)
        n = tuple((ax[1][i] * hz - ax[2][i] * hy) / ln for i in range(3))
        add(n, 0.0)
        return planes
    if p['shape'] == 'Cylinder':
        r = min(hy, hz)
        add(ax[0], hx); add(tuple(-v for v in ax[0]), hx)
        for k in range(8):
            a = 2 * math.pi * k / 8
            n = tuple(ax[1][i] * math.cos(a) + ax[2][i] * math.sin(a) for i in range(3))
            add(n, r)
        return planes
    if p['shape'] == 'Ball':
        r = min(hx, hy, hz) * 0.85
        for n in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
            add(n, r)
        return planes
    for i, h in enumerate((hx, hy, hz)):
        add(ax[i], h); add(tuple(-v for v in ax[i]), h)
    return planes


def column(planes, x, z):
    lo, hi = -1e9, 1e9
    for n, d in planes:
        rhs = d - n[0] * x - n[2] * z
        if abs(n[1]) < 1e-9:
            if rhs < 0: return None
        elif n[1] > 0: hi = min(hi, rhs / n[1])
        else: lo = max(lo, rhs / n[1])
    return (lo, hi) if hi - lo > 1e-3 else None


def is_axis_aligned(R):
    return all(abs(v) < 1e-3 or abs(abs(v) - 1) < 1e-3 for v in R)


def collision_boxes(p, origin):
    """Axis-aligned boxes (centre, size) that stand in for this part's collision, in metres."""
    planes = part_planes(p, origin)
    # World AABB from the planes' shape: sample corners of the local box.
    hx, hy, hz = (s * 0.5 * S for s in p['size'])
    R = p['rot']
    c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
    ext = [abs(R[3 * i]) * hx + abs(R[3 * i + 1]) * hy + abs(R[3 * i + 2]) * hz for i in range(3)]
    mn = [c[i] - ext[i] for i in range(3)]; mx = [c[i] + ext[i] for i in range(3)]
    if min(ext) < 0.01:
        return []                                  # paper-thin (ink, decals): nothing to bump into
    if p['cls'] == 'Part' and p['shape'] == 'Block' and is_axis_aligned(R):
        return [(c, [2 * e for e in ext])]
    if max(mx[i] - mn[i] for i in range(3)) < 0.5:
        return []                                  # small debris: walk through it
    vol_obb = 8 * hx * hy * hz
    vol_aabb = (mx[0] - mn[0]) * (mx[1] - mn[1]) * (mx[2] - mn[2])
    if p['shape'] == 'Block' and p['cls'] == 'Part' and vol_aabb <= 1.6 * vol_obb:
        return [(c, [mx[i] - mn[i] for i in range(3)])]
    # Slice into vertical columns and merge columns whose top and bottom match (to 0.15 m).
    span = max(mx[0] - mn[0], mx[2] - mn[2])
    res = max(0.3, span / 24)
    nx = max(1, int(math.ceil((mx[0] - mn[0]) / res))); nz = max(1, int(math.ceil((mx[2] - mn[2]) / res)))
    rx = (mx[0] - mn[0]) / nx; rz = (mx[2] - mn[2]) / nz
    q = 0.15
    cells = {}
    for i in range(nx):
        for k in range(nz):
            iv = column(planes, mn[0] + (i + 0.5) * rx, mn[2] + (k + 0.5) * rz)
            if iv: cells[(i, k)] = (round(iv[0] / q), round(iv[1] / q))
    out, done = [], set()
    for (i, k) in sorted(cells, key=lambda t: (t[1], t[0])):
        if (i, k) in done: continue
        v = cells[(i, k)]
        i1 = i
        while cells.get((i1 + 1, k)) == v and (i1 + 1, k) not in done: i1 += 1
        k1 = k
        while all(cells.get((ii, k1 + 1)) == v and (ii, k1 + 1) not in done for ii in range(i, i1 + 1)): k1 += 1
        for ii in range(i, i1 + 1):
            for kk in range(k, k1 + 1): done.add((ii, kk))
        y0, y1 = v[0] * q, v[1] * q
        if y1 - y0 < 0.05: y1 = y0 + 0.05
        out.append(([mn[0] + (i + i1 + 1) * rx / 2, (y0 + y1) / 2, mn[2] + (k + k1 + 1) * rz / 2],
                    [(i1 - i + 1) * rx, y1 - y0, (k1 - k + 1) * rz]))
    return out


# ---------------------------------------------------------------- terrain
def read_terrain(region):
    path = os.path.join(WORLD, '_terrain.txt')
    cur = None; rows = []
    meta = None
    for line in open(path, encoding='utf-8'):
        line = line.rstrip('\n')
        if not line or line.startswith('#'): continue
        if line.startswith('@REGION'):
            if cur == region: break
            _, n, w, d, x0, z0 = line.split()
            cur = n
            if n == region: meta = dict(w=int(w), d=int(d), x0=float(x0), z0=float(z0))
            continue
        if cur != region: continue
        row = []
        for e in line.split(' '):
            k = 1
            if '*' in e: e, k = e.rsplit('*', 1); k = int(k)
            row.extend([e] * k)
        rows.append(row)
    return meta, rows


def fine_rects(name, origin):
    """Where steep terrain gets the finer collision (studs: x0, x1, z0, z1): round our flattened pads, whose edges dunes
    drop to in a column or two (Prologue only; elsewhere none)."""
    if name != 'Prologue': return []
    import port_prologue_edits as e
    m = 4.0
    return [((p['x0'] - p['ease'] - m) / S + origin[0], (p['x1'] + p['ease'] + m) / S + origin[0],
             (p['z0'] - p['ease'] - m) / S + origin[2], (p['z1'] + p['ease'] + m) / S + origin[2]) for p in (e.PAD, e.STREET_PAD, e.BLOCK_PAD)]


def terrain(meta, rows, origin, box, fine=None):
    """Heightmap mesh + merged collision boxes over the crop box (studs: x0, x1, z0, z1)."""
    x0, x1, z0, z1 = box
    i0 = max(0, int((x0 - meta['x0']) / 4)); i1 = min(meta['w'] - 1, int((x1 - meta['x0']) / 4))
    j0 = max(0, int((z0 - meta['z0']) / 4)); j1 = min(len(rows) - 1, int((z1 - meta['z0']) / 4))
    H, M = {}, {}
    overhangs = 0
    for j in range(j0, j1 + 1):
        for i in range(i0, i1 + 1):
            e = rows[j][i]
            if e == '.': continue
            f = e.split(',')
            if f[0] == 'n': continue
            H[(i, j)] = float(f[0]); M[(i, j)] = int(f[1])
            if 'o' in f[2:]: overhangs += 1
    mb = MeshBuilder()
    # Vertices at column centres; quads between four land columns.
    def wpos(i, j):
        return ((meta['x0'] + 4 * i - origin[0]) * S, (H[(i, j)] - origin[1]) * S, (meta['z0'] + 4 * j - origin[2]) * S)

    def vnormal(i, j):
        # Smooth shading: central differences of the neighbouring columns (studs cancel: both axes are 4-stud steps).
        h = H[(i, j)]
        dx = (H.get((i + 1, j), h) - H.get((i - 1, j), h)) / 8
        dz = (H.get((i, j + 1), h) - H.get((i, j - 1), h)) / 8
        ln = math.sqrt(dx * dx + 1 + dz * dz)
        return (-dx / ln, 1 / ln, -dz / ln)
    for j in range(j0, j1):
        for i in range(i0, i1):
            q = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
            if not all(k in H for k in q): continue
            pts = [wpos(*k) for k in q]
            r, g, b = hex_rgb(TERRAIN_COLORS.get(M[(i, j)], '8c8268'))
            rgba = (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), 1.0)
            mb.add_poly(pts, [vnormal(*k) for k in q], rgba)
    # Collision: rectangles of columns whose heights stay within 0.25 m, topped at their highest.
    tol = 0.25 / S
    floor = (min(H.values()) - origin[1]) * S - 3.0
    boxes, done = [], set()
    # Steep columns (a neighbour over 1 m off: dune faces, the dunes easing down to the street's pad) as 3 x 3 smaller
    # boxes, each topped at the drawn surface over its middle. A whole column topped at its own height stood up to 1.4 m
    # over the drawn slope at its edge: you could stand on air beside the street's end (x -3.6, z 77.8).
    def surf(fi, fj):
        i, j = math.floor(fi), math.floor(fj); u, v = fi - i, fj - j
        own = H[(round(fi), round(fj))]
        return sum(H.get(k, own) * w for k, w in (((i, j), (1 - u) * (1 - v)), ((i + 1, j), u * (1 - v)),
                                                   ((i, j + 1), (1 - u) * v), ((i + 1, j + 1), u * v)))
    steep_tol = 1.0 / S
    for (i, j), h in H.items():
        if not (i0 <= i <= i1 and j0 <= j <= j1): continue
        sx, sz = meta['x0'] + 4 * i, meta['z0'] + 4 * j
        if fine is not None and not any(r[0] <= sx <= r[1] and r[2] <= sz <= r[3] for r in fine): continue   # (only round the pads: 106k boxes over every dune)
        if max(abs(H.get((i + di, j + dj), h) - h) for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1))) <= steep_tol: continue
        done.add((i, j))
        for a in (-1, 0, 1):
            for b in (-1, 0, 1):
                fi, fj = i + a / 3, j + b / 3
                top = (surf(fi, fj) - origin[1]) * S
                cx = (meta['x0'] + 4 * fi - origin[0]) * S; cz = (meta['z0'] + 4 * fj - origin[2]) * S
                boxes.append(([cx, (top + floor) / 2, cz], [4 * S / 3, top - floor, 4 * S / 3]))
    for j in range(j0, j1 + 1):
        for i in range(i0, i1 + 1):
            if (i, j) not in H or (i, j) in done: continue
            lo = hi = H[(i, j)]
            ie = i
            while (ie + 1, j) in H and (ie + 1, j) not in done and max(hi, H[(ie + 1, j)]) - min(lo, H[(ie + 1, j)]) <= tol:
                ie += 1; lo = min(lo, H[(ie, j)]); hi = max(hi, H[(ie, j)])
            je = j
            while True:
                row = [(ii, je + 1) for ii in range(i, ie + 1)]
                if not all(k in H and k not in done for k in row): break
                nl = min(lo, *(H[k] for k in row)); nh = max(hi, *(H[k] for k in row))
                if nh - nl > tol: break
                lo, hi = nl, nh; je += 1
            for ii in range(i, ie + 1):
                for jj in range(j, je + 1): done.add((ii, jj))
            top = (hi - origin[1]) * S; bottom = floor     # every column reaches one floor: solid ground, and it leads to the ground
            cx = (meta['x0'] + 4 * (i + ie) / 2 - origin[0]) * S
            cz = (meta['z0'] + 4 * (j + je) / 2 - origin[2]) * S
            boxes.append(([cx, (top + bottom) / 2, cz], [(ie - i + 1) * 4 * S, top - bottom, (je - j + 1) * 4 * S]))
    return mb, boxes, H, overhangs


def terrain_height(meta, rows, origin):
    """Terrain surface (relic m) at relic (x, z): bilinear between column centres, like the baked mesh."""
    def h(x, z):
        fi = (x / S + origin[0] - meta['x0']) / 4; fj = (z / S + origin[2] - meta['z0']) / 4
        i, j = math.floor(fi), math.floor(fj); u, v = fi - i, fj - j
        tot = wsum = 0.0
        for di, dj, w in ((0, 0, (1 - u) * (1 - v)), (1, 0, u * (1 - v)), (0, 1, (1 - u) * v), (1, 1, u * v)):
            jj, ii = j + dj, i + di
            if 0 <= jj < len(rows) and 0 <= ii < len(rows[jj]) and rows[jj][ii][0] not in '.n':
                tot += float(rows[jj][ii].split(',')[0]) * w; wsum += w
        return None if wsum == 0 else (tot / wsum - origin[1]) * S
    return h


SETTLE_GROUPS = ('Yard/Clutter', 'Yard/Truck', 'Yard/BusWreck', 'Yard/Container', 'Yard/Fence', 'Warzone/Bits',
                 'Warzone/Craters', 'Warzone/Hedgehogs', 'Warzone/RazorWire', 'Warzone/Sandbags', 'Warzone/Wrecks')


def settle_dressing(parts, origin, ground, groups=SETTLE_GROUPS, rigid=10.0):
    """The yard and war-zone dressing was placed for flat ground at ~2.5 studs, but the terrain under much of it is lower
    (up to ~0.8 m): drop each floating object onto what's under it, like PropKit.settle. Objects = parts whose boxes touch
    (a crater, a car, a coil), moved together; touching sets wider than `rigid` m fall back to same-name sets, then single
    parts. Never raises anything. The pole line isn't in the groups: its wires hang. Returns how many objects dropped."""
    mine = [p for p in parts if '/'.join(p['path'].split('/')[1:3]) in groups and p['transparency'] < 1]
    ids = {id(p) for p in mine}
    box = {id(p): aabb(p, origin) for p in parts if p['transparency'] < 1}
    lo = {k: [c[i] - s[i] / 2 for i in range(3)] for k, (c, s) in box.items()}
    hi = {k: [c[i] + s[i] / 2 for i in range(3)] for k, (c, s) in box.items()}
    # What else holds things up: every other drawn part's box (the tower's plinth, the yard's slabs), on a 2 m grid.
    cell = defaultdict(list)
    for p in parts:
        k = id(p)
        if k in ids or k not in box or p['transparency'] >= CLEAR or not p['collide']: continue
        for gx in range(math.floor(lo[k][0] / 2), math.floor(hi[k][0] / 2) + 1):
            for gz in range(math.floor(lo[k][2] / 2), math.floor(hi[k][2] / 2) + 1): cell[(gx, gz)].append(k)

    def support(x, z, below):
        best = ground(x, z)
        for k in cell[(math.floor(x / 2), math.floor(z / 2))]:
            if lo[k][0] <= x <= hi[k][0] and lo[k][2] <= z <= hi[k][2] and hi[k][1] <= below + 0.05:
                best = hi[k][1] if best is None else max(best, hi[k][1])
        return best

    def objects(ps, same_name):
        par = {id(p): id(p) for p in ps}
        def find(a):
            while par[a] != a: par[a] = par[par[a]]; a = par[a]
            return a
        grid = defaultdict(list)
        for p in ps:
            k = id(p)
            for gx in range(math.floor(lo[k][0] / 2), math.floor(hi[k][0] / 2) + 1):
                for gz in range(math.floor(lo[k][2] / 2), math.floor(hi[k][2] / 2) + 1): grid[(gx, gz)].append(p)
        for ks in grid.values():
            for a in ks:
                for b in ks:
                    if id(a) < id(b) and (not same_name or a['name'] == b['name']) and all(
                            lo[id(a)][i] - 0.05 <= hi[id(b)][i] and lo[id(b)][i] - 0.05 <= hi[id(a)][i] for i in range(3)):
                        par[find(id(a))] = find(id(b))
        out = defaultdict(list)
        for p in ps: out[find(id(p))].append(p)
        return list(out.values())

    def width(ps):
        return max(max(hi[id(p)][i] for p in ps) - min(lo[id(p)][i] for p in ps) for i in (0, 2))

    todo, final = objects(mine, False), []
    for o in todo:
        if width(o) <= rigid: final.append(o); continue
        for o2 in objects(o, True):
            final.extend([o2] if width(o2) <= rigid else [[p] for p in o2])
    dropped = 0
    for o in final:
        bottom = min(lo[id(p)][1] for p in o)
        gaps = []
        for p in o:
            k = id(p)
            if lo[k][1] > bottom + 0.1: continue        # only the parts it stands on
            g = support((lo[k][0] + hi[k][0]) / 2, (lo[k][2] + hi[k][2]) / 2, lo[k][1])
            if g is not None: gaps.append(lo[k][1] - g)
        if gaps and min(gaps) > 0.08:
            d = (min(gaps) + 0.02) / S                     # studs; a hair into the sand
            for p in o: p['pos'][1] -= d
            dropped += 1
    return dropped


# ---------------------------------------------------------------- level
def r3(v): return [round(x, 3) for x in v]


def aabb(p, origin):
    """Centre and size (metres) of the axis-aligned box round a part."""
    c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
    h = [s * 0.5 * S for s in p['size']]
    R = p['rot']
    return c, [2 * sum(abs(R[3 * i + j]) * h[j] for j in range(3)) for i in range(3)]


CLIMBABLE_NAMES = {'rock', 'shinyledge'}       # Roblox GameSettings.ClimbableNames: only these parts can be grabbed


def attrs_of(p):
    return dict(x.split('=', 1) for x in p['attrs'].split(';') if '=' in x)


def climb_kind(p):
    tags = p['tags'].split(',')
    if 'ClimbLadder' in tags: return 'ladder'
    if 'ClimbPole' in tags: return 'pipe'
    name = ''.join(ch for ch in p['name'].lower() if ch not in ' _-')
    if name in CLIMBABLE_NAMES and attrs_of(p).get('NoClimb') != 'true': return 'ledge'
    return None


def kit_sizes():
    """PropKit kits' sizes in studs (W, H, D) from their header comments ("~16 x 5 x 12"), and how far they sink."""
    import re
    text = open(os.path.join(ROOT, 'Port', 'roblox', 'src', 'ReplicatedStorage', 'Shared', 'PropKit.lua'), encoding='utf-8').read()
    out = {}
    for m in re.finditer(r'^\t(\w+) = \{ -- (.*)$', text, re.M):
        name, note = m.group(1), m.group(2)
        dims = re.search(r'~([\d.]+) x ([\d.]+) x ([\d.]+)', note)
        tall = re.search(r'~([\d.]+) (?:studs )?(?:tall|long|across|wide)', note)
        size = [float(v) for v in dims.groups()] if dims else ([float(tall.group(1)) * 0.4, float(tall.group(1)), float(tall.group(1)) * 0.4]
                                                               if tall else [4.0, 4.0, 4.0])
        sink = re.search(r'Sink = ([\d.]+)', text[m.end():m.end() + 300])
        out[name] = (size, float(sink.group(1)) if sink else 0.0, note)
    return out


# PropBuilder kits we have our own models for (Art/build_port_rocks.py, built at the kit's proportions).
KIT_MODELS = {'BoulderA': 'street_boulder_b', 'RockCluster': 'street_boulder_a'}   # Poly Haven's scanned boulders (Art/build_street_nature.py)
KIT_COLLIDE = (0.8, 0.85)     # a rock's collision box: this share of its footprint and height (its edges are rounded off)


def prop_standin(p, origin, kits):
    """A PropSpot (PropBuilder builds a Blender kit there): the kit's box, turned to the nearest quarter turn.
    Kits in KIT_MODELS get their model; anything else is a plain magenta stand-in box tagged standin:<Kit>.
    Returns (box, model decor or None); the box is the collision (hidden when there's a model)."""
    a = attrs_of(p)
    kit = a.get('Kit', '?')
    scale = float(a.get('KitScale', 1))
    size, sink, _ = kits.get(kit, ([4.0, 4.0, 4.0], 0.0, ''))
    R = p['rot']
    # PropBuilder: the kit's base is the spot's bottom face, turned like the spot; Sink pushes it into the ground.
    base = [p['pos'][i] - R[3 * i + 1] * p['size'][1] / 2 for i in range(3)]
    w, h, d = (v * scale for v in size)
    # Relic models turn in quarter turns: the nearest one to the spot's yaw (its right vector), the box swapped to match.
    turn = round(math.degrees(math.atan2(-R[6], R[0])) / 90) % 4
    if turn % 2: w, d = d, w
    c = [(base[0] - origin[0]) * S, (base[1] - sink * scale + h / 2 - origin[1]) * S, (base[2] - origin[2]) * S]
    b = dict(position=r3(c), size=r3([w * S, h * S, d * S]), tag='standin:' + kit, color='#C040C0')
    if kit not in KIT_MODELS: return b, None
    b = dict(position=b['position'], size=b['size'], hidden=True, tag='prop:' + kit)
    return b, dict(shape='model', model=KIT_MODELS[kit], size=b['size'][:], turn=turn, tag='prop:' + kit)


def place_prop(b, model):
    """After settling: the model stands on the box's bottom; the collision box shrinks inside it, same bottom."""
    p, s = b['position'], b['size']
    model['position'] = r3([p[0], p[1] - s[1] / 2 - s[1] * 0.08, p[2]])     # its foot a little into the sand
    fw, fh = KIT_COLLIDE
    bottom = p[1] - s[1] / 2
    b['size'] = r3([s[0] * fw, s[1] * fh, s[2] * fw])
    b['position'] = r3([p[0], bottom + b['size'][1] / 2, p[2]])


def ground_at(x, z, below, solids):
    """Top of the highest solid box under (x, z) whose top is no higher than `below`."""
    best = None
    for b in solids:
        p, s = b['position'], b['size']
        if abs(x - p[0]) <= s[0] / 2 and abs(z - p[2]) <= s[2] / 2:
            top = p[1] + s[1] / 2
            if top <= below and (best is None or top > best): best = top
    return best


def settle(b, solids):
    """PropKit.settle: stand a prop on the ground under ALL of its base (the lowest point under it), so no edge floats."""
    p, s = b['position'], b['size']
    bottom = p[1] - s[1] / 2
    pts = [(p[0] + dx * s[0] * 0.4, p[2] + dz * s[2] * 0.4) for dx, dz in ((0, 0), (-1, -1), (1, -1), (-1, 1), (1, 1))]
    grounds = [g for g in (ground_at(x, z, bottom + max(1.0, s[1]), solids) for x, z in pts) if g is not None]
    if grounds:
        p[1] = round(min(grounds) + s[1] / 2 - 0.05, 3)     # a hair sunk in, like the kit's Sink


def story_fields(z, origin):
    """The Story slice's zone fields (story-level-schema.md in the shared notes) from the Roblox tags/attributes."""
    tags, a, f = z['tags'].split(','), attrs_of(z), {}
    if 'Checkpoint' in tags:
        f['checkpoint'] = True
        if 'Order' in a: f['order'] = int(a['Order'])
    if 'BarkZone' in tags and 'Bark' in a: f['bark'] = a['Bark']
    if 'HintZone' in tags and 'Hint' in a: f['hint'] = a['Hint']
    if 'ChapterEnd' in tags: f['endChapter'] = True
    if 'KillZone' in tags: f['kill'] = True
    if 'LookZone' in tags and 'Look' in a:
        v = [float(x) for x in a['Look'].split(',')]
        f['lookAt'] = r3([(v[i] - origin[i]) * S for i in range(3)])
    if 'EventTrigger' in tags and 'Event' in a:
        f['event'] = a['Event']
        if a.get('RequireClimbing') == 'true': f['when'] = 'hanging'
        elif a.get('RequireGrounded') == 'true': f['when'] = 'standing'
    return f


def level_markers(origin, box):
    """Markers.tsv parts standing in this level's area (studs x0, x1, z0, z1): name, position, look (unit)."""
    rows = csv.DictReader(open(os.path.join(WORLD, 'Markers.tsv'), encoding='utf-8'), delimiter='\t')
    out = []
    for r in rows:
        if r['class'] != 'Part': continue
        x, z = float(r['px']), float(r['pz'])
        if not (box[0] <= x <= box[1] and box[2] <= z <= box[3]): continue
        pos = [float(r['px']), float(r['py']), float(r['pz'])]
        look = [-float(r['r02']), -float(r['r12']), -float(r['r22'])]
        out.append(dict(name=r['path'].rsplit('/', 1)[-1], position=r3([(pos[i] - origin[i]) * S for i in range(3)]),
                        look=[round(v, 4) for v in look]))
    return out


def look_yaw(R):
    # Roblox CFrame looks down -Z: the look vector is -(third column).
    lx, lz = -R[2], -R[8]
    return math.degrees(math.atan2(lx, lz))


def convert(name):
    cfg = LEVELS_CFG[name]
    origin = cfg['origin']
    lname = name.lower()
    parts, lights = read_parts(name)
    meta, rows = read_terrain(cfg['terrain'])
    if name == 'Prologue':
        import port_prologue_edits   # our own changes on top of the dump (the station's ground, real war damage, holds)
        print(f'  ground: {port_prologue_edits.raise_pad(meta, rows, origin)} terrain columns raised to the station pad')
        parts = port_prologue_edits.edit(parts, origin, terrain_height(meta, rows, origin))

    for p in parts: p['kind'] = climb_kind(p)
    spots = [p for p in parts if 'PropSpot' in p['tags'].split(',')]
    zones = [p for p in parts if p['transparency'] >= 0.5 and (p['tags'] or p['attrs']) and p not in spots]
    drawn = [p for p in parts if p['transparency'] < 1 and p['kind'] not in ('ladder', 'pipe') and p not in zones and p not in spots]
    # See-through parts (glass, shards, stains, streaks, scorch marks: Roblox Transparency >= CLEAR) go in their own model,
    # drawn after everything solid with alpha = 1 - Transparency; the rest are opaque.
    visible = [p for p in drawn if p['transparency'] < CLEAR]
    clear = [p for p in drawn if p['transparency'] >= CLEAR]
    settled = settle_dressing(parts, origin, terrain_height(meta, rows, origin))

    # --- models, one per tile
    tiles = defaultdict(list)
    for p in visible:
        c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
        tiles[(math.floor(c[0] / TILE), math.floor(c[2] / TILE))].append(p)
    for f in os.listdir(MODELS):
        if f.startswith(f'rbx_{lname}_') and f.endswith('.glb'): os.remove(os.path.join(MODELS, f))
    decor = []
    n = 0
    for key in sorted(tiles):
        mb = MeshBuilder()
        for p in tiles[key]: add_part(mb, p, origin)
        if not mb.idx: continue
        model = f'rbx_{lname}_{n:02d}'; n += 1
        mn, mx = write_glb(os.path.join(MODELS, model + '.glb'), mb, model)
        decor.append(dict(shape='model', model=model, position=r3([(mn[0] + mx[0]) / 2, mn[1], (mn[2] + mx[2]) / 2]),
                          size=r3([mx[i] - mn[i] for i in range(3)]), turn=0, tag=model))
    if clear:
        mb = MeshBuilder()
        for p in clear: add_part(mb, p, origin, alpha=1.0 - p['transparency'])
        model = f'rbx_{lname}_clear'
        mn, mx = write_glb(os.path.join(MODELS, model + '.glb'), mb, model)
        # A see-through colour marks it glass for DecorRenderer (the parts' own vertex alpha is what's drawn).
        decor.append(dict(shape='model', model=model, position=r3([(mn[0] + mx[0]) / 2, mn[1], (mn[2] + mx[2]) / 2]),
                          size=r3([mx[i] - mn[i] for i in range(3)]), turn=0, color='#FFFFFF80', tag=model))

    # --- collision
    boxes = []
    for p in parts:
        if p['kind'] in ('ladder', 'pipe'):
            # Relic's own ladders and drainpipes (PlayerTraversal), marked like the test level's: drawn, not solid.
            c, s = aabb(p, origin)
            boxes.append(dict(position=r3(c), size=r3(s), color='#' + p['color'].upper(), style=p['kind'], solid=False,
                              blocksCamera=False, tag=p['name']))
            continue
        if not p['collide']: continue
        for c, s in collision_boxes(p, origin):
            b = dict(position=r3(c), size=r3(s), hidden=True, tag=p['name'])
            if p['kind'] == 'ledge': b['climbable'] = True
            boxes.append(b)

    # Roblox hand-holds sit a hair under the surface you climb onto (the shiny ledge 3.6 cm below the roof edge): Roblox
    # finds the top by raycast, Relic climbs onto the hold's own top, so lift each hold to the top it lies against.
    for b in boxes:
        if not b.get('climbable') or b.get('style'): continue
        lo = [b['position'][i] - b['size'][i] / 2 for i in range(3)]; hi = [b['position'][i] + b['size'][i] / 2 for i in range(3)]
        lift = max((o['position'][1] + o['size'][1] / 2 for o in boxes if o is not b and o.get('solid', True)
                    and all(o['position'][i] - o['size'][i] / 2 <= hi[i] + 0.01 and o['position'][i] + o['size'][i] / 2 >= lo[i] - 0.01 for i in (0, 2))
                    and hi[1] < o['position'][1] + o['size'][1] / 2 <= hi[1] + 0.1 and o['position'][1] - o['size'][1] / 2 <= hi[1]), default=None)
        if lift is not None:
            b['size'][1] = round(lift - lo[1], 3); b['position'][1] = round((lift + lo[1]) / 2, 3)

    # --- terrain under the playable part (crop to the groups that matter, plus a margin)
    crop_parts = [p for p in parts if p['path'].split('/')[1] in cfg['crop_groups']]
    xs = [p['pos'][0] for p in crop_parts]; zs = [p['pos'][2] for p in crop_parts]
    margin = 40
    tmb, tboxes, heights, overhangs = terrain(meta, rows, origin, (min(xs) - margin, max(xs) + margin, min(zs) - margin, max(zs) + margin),
                                                fine_rects(name, origin))
    tmodel = f'rbx_{lname}_terrain'
    mn, mx = write_glb(os.path.join(MODELS, tmodel + '.glb'), tmb, tmodel)
    decor.append(dict(shape='model', model=tmodel, position=r3([(mn[0] + mx[0]) / 2, mn[1], (mn[2] + mx[2]) / 2]),
                      size=r3([mx[i] - mn[i] for i in range(3)]), turn=0, tag=tmodel))
    for c, s in tboxes:
        boxes.append(dict(position=r3(c), size=r3(s), hidden=True, tag='terrain'))
    if name == 'Prologue':   # our city kit's models (Art/build_city.py), drawn whole; their collision came in with the edits
        decor += port_prologue_edits.PLACED

    # --- props PropBuilder makes at PropSpots (our own models where we have one, else stand-ins: the kit meshes aren't here)
    kits = kit_sizes()
    solids = [b for b in boxes if b.get('solid', True)]
    for p in spots:
        b, model = prop_standin(p, origin, kits)
        settle(b, solids)
        if model:
            place_prop(b, model)
            decor.append(model)
        boxes.append(b)

    # --- zones
    zone_list = []
    for z in zones:
        c, s = aabb(z, origin)
        R = z['rot']
        b = dict(position=r3(c), size=r3(s), solid=False, hidden=True, tag=z['name'])
        b.update(story_fields(z, origin))
        boxes.append(b)
        zone_list.append(dict(name=z['name'], path=z['path'], tags=z['tags'], attributes=z['attrs'], position=r3(c),
                            size=r3([s * S for s in z['size']]), rotation=[round(v, 4) for v in R], yaw=round(look_yaw(R), 1)))

    # --- lights
    for l in lights:
        c = [(l['pos'][i] - origin[i]) * S for i in range(3)]
        decor.append(dict(shape='light', position=r3(c), color='#' + l['color'].upper(), radius=round(l['range'] * S, 2),
                          intensity=round(l['brightness'], 2)))

    # --- spawn: the start checkpoint's x/z, dropped onto whatever is under it
    sp = next(z for z in zones if z['name'] == cfg['spawn'])
    sx, sz = [(sp['pos'][i] - origin[i]) * S for i in (0, 2)]
    sy_top = (sp['pos'][1] - origin[1]) * S + sp['size'][1] * S / 2
    ground = max((b['position'][1] + b['size'][1] / 2 for b in boxes if b.get('solid', True)
                  and abs(sx - b['position'][0]) <= b['size'][0] / 2 and abs(sz - b['position'][2]) <= b['size'][2] / 2
                  and b['position'][1] + b['size'][1] / 2 <= sy_top + 0.5), default=0.0)
    spawn = [round(sx, 3), round(ground + 0.02, 3), round(sz, 3)]

    markers = level_markers(origin, (min(xs) - margin, max(xs) + margin, min(zs) - margin, max(zs) + margin))
    yaw = look_yaw(sp['rot'])
    start = next((m for m in markers if m['name'] == cfg.get('start_marker')), None)
    if start: yaw = math.degrees(math.atan2(start['look'][0], start['look'][2]))   # the story's own start facing
    if name == 'Prologue' and port_prologue_edits.START:   # our own start: in the flat up the street's far-end block
        spawn, yaw = port_prologue_edits.START['pos'], port_prologue_edits.START['yaw']
        # ...and the story's: chapter 1 starts at Pro_Flat (Content/story.json). Markers sit at the hip.
        markers.append(dict(name='Pro_Flat', position=r3([spawn[0], spawn[1] + 0.9, spawn[2]]),
                            look=[round(math.sin(math.radians(yaw)), 4), 0.0, round(math.cos(math.radians(yaw)), 4)]))
        markers += [dict(m) for m in port_prologue_edits.MARKERS]
        boxes.append(dict(port_prologue_edits.BALCONY_FALL))
        boxes += [dict(b) for b in port_prologue_edits.BOXES]
    level = dict(
        name=name, look=cfg.get('look', 'Place'), playerSpawn=spawn, playerSpawnYawDegrees=round(yaw, 1), markers=markers,
        skyColor='#C4D0E0', skyTopColor='#7FA6D6',
        lighting=dict(sunDirection=[-0.55, 0.45, 0.7], fogStart=120, fogEnd=900),
    )
    if cfg.get('ambience'): level['ambience'] = cfg['ambience']   # GameAudio's bed (street: made in code)
    if name == 'Prologue' and port_prologue_edits.START: port_prologue_edits.street_fight(level, boxes)
    write_level(os.path.join(LEVELS, lname + '.json'), level, boxes, decor, name)
    os.makedirs(os.path.join(LEVELS, 'roblox'), exist_ok=True)
    with open(os.path.join(LEVELS, 'roblox', lname + '_markers.json'), 'w', encoding='utf-8') as f:
        json.dump(dict(source=f'Port/roblox/world/{name}.tsv', metresPerStud=S, originStuds=origin,
                       transform='relic = (roblox - originStuds) * metresPerStud; same axes (y up, right-handed)',
                       zones=zone_list), f, indent=1)
    print(f'{name}: {len(parts)} parts ({len(visible)} solid, {len(clear)} see-through, {settled} floating objects settled), {n} tile models, '
          f'{len(boxes)} boxes ({len(tboxes)} terrain), {len(lights)} lights, {len(spots)} props, {len(zone_list)} zones, {len(markers)} markers; '
          f'terrain {len(heights)} columns, {overhangs} with caves/overhangs under them (top surface only); spawn {spawn}')


def write_level(path, level, boxes, decor, name):
    lines = [f'// Relic level converted from the Roblox world (Port/roblox/world/{name}.tsv) by Art/port_roblox_level.py.',
             '// Edit the converter, not this file: a rerun overwrites it. Visible parts are baked into rbx_* models;',
             '// the hidden boxes are their collision.', '{']
    for k, v in level.items():
        lines.append(f'  "{k}": {json.dumps(v)},')
    for key, items in (('boxes', boxes), ('decor', decor)):
        lines.append(f'  "{key}": [')
        lines += [f'    {json.dumps(it)},' for it in items]
        lines.append('  ],')
    lines.append('}')
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines) + '\n')


# Only original levels are ported. Jungle, Ambushed, Chapter3, Chapter5, Chapter6 and U1Coffin recreate another game's
# levels (Story.lua says so) and stay out: never add them here or to LEVELS_CFG.
STORY_LEVELS = list(LEVELS_CFG)


def mesh_report(path=os.path.join(ROOT, 'Port', 'roblox', 'missing_meshes.md')):
    """Every MeshPart mesh id and PropSpot kit in the converted levels, and whether any local file names it."""
    local = []
    for base in (os.path.join(ROOT, 'Port', 'roblox', 'art_src'), os.path.join(ROOT, 'Art')):
        for dp, _, fs in os.walk(base):
            for f in fs:
                if f.endswith(('.py', '.lua', '.json', '.txt', '.md')):
                    try: local.append(open(os.path.join(dp, f), encoding='utf-8', errors='ignore').read())
                    except OSError: pass
    blob = '\n'.join(local)
    meshes = defaultdict(list)
    kits = defaultdict(list)
    for lv in STORY_LEVELS:
        for r in csv.DictReader(open(os.path.join(WORLD, lv + '.tsv'), encoding='utf-8'), delimiter='\t'):
            mid = (r.get('meshid') or '').strip()
            if mid and r['sx']:
                meshes[mid].append((lv, r['path'], [float(r['sx']), float(r['sy']), float(r['sz'])]))
            if 'PropSpot' in (r.get('tags') or '').split(','):
                kits[dict(x.split('=', 1) for x in (r.get('attributes') or '').split(';') if '=' in x).get('Kit', '?')].append(lv)
    lines = ['# Roblox meshes with no local source (Levels slice)', '',
             'Made by `py Art/port_roblox_level.py --mesh-report`. A mesh id counts as having a source if any file under',
             '`Port/roblox/art_src` or `Art/` mentions its number; none here do. Nothing was downloaded.',
             "Each place one is used is baked as a magenta box of the part's exact bounds (its collision too).", '',
             f'{len(meshes)} mesh ids, {sum(len(v) for v in meshes.values())} parts.', '',
             '| mesh id | parts | levels | size studs (min..max of the largest side) | size m (largest) | used at (first) |',
             '|---|---|---|---|---|---|']
    for mid, uses in sorted(meshes.items(), key=lambda kv: -len(kv[1])):
        num = ''.join(ch for ch in mid if ch.isdigit())
        src = 'yes' if num and num in blob else ''
        big = [max(u[2]) for u in uses]
        lvs = ', '.join(sorted({u[0] for u in uses}))
        lines.append(f'| {num or mid}{" (local)" if src else ""} | {len(uses)} | {lvs} | {min(big):.1f}..{max(big):.1f} | '
                     f'{max(big) * S:.2f} | `{uses[0][1]}` |')
    lines += ['', '## PropKit kits at PropSpots (built at runtime by PropBuilder from uploaded Blender meshes)', '',
              'Their Blender files are not in the repo. Each spot gets the box of its kit\'s PropKit.lua size x KitScale:',
              'kits with our own model (original, built from code by `Art/build_port_rocks.py`) draw it there, tagged `prop:<Kit>`;',
              'the rest are magenta boxes tagged `standin:<Kit>`.', '', '| kit | spots | levels | model |', '|---|---|---|---|']
    for k, lvs in sorted(kits.items(), key=lambda kv: -len(kv[1])):
        lines.append(f'| {k} | {len(lvs)} | {", ".join(sorted(set(lvs)))} | {KIT_MODELS.get(k, "stand-in box")} |')
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines) + '\n')
    print(f'mesh report: {len(meshes)} ids, {sum(len(v) for v in meshes.values())} parts, {sum(len(v) for v in kits.values())} prop spots -> {path}')


if __name__ == '__main__':
    if '--mesh-report' in sys.argv:
        mesh_report(); sys.exit(0)
    for nm in sys.argv[1:] or ['Prologue']:
        convert(nm)
