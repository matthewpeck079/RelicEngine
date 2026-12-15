# furn_war_rubble_small: a small, low spill of debris on an indoor floor where plaster and a piece of wall fell
# (prologue block, after the strike). Lower and sparser than rubble_large, mostly plaster.
# Round 2 (STYLE.md): every surface comes from CC0 photo scans (cc0.py, Poly Haven + ambientCG):
#   PaintedPlaster015 + blue_plaster_weathered (painted skin of the plaster pieces, faded tints per piece),
#   Plaster003 (white gypsum layer on broken edges), rough_plaster_broken (brown sand-cement render behind it),
#   concrete_debris (broken concrete faces), Plaster001 (skim coat, settled gypsum dust), yellow_brick (single bricks
#   cut out of the scan), rust_coarse_01 (rebar), rubble + concrete_debris (the grit and fines on the floor).
# Pieces are fractured (plane-cut cells, voxel-remeshed, displaced, decimated), all different, and dropped with a
# rigid-body simulation onto a low fines bed on the floor; then they sink a little and the fines rise around them.
# All chunk surfaces are baked (scan textures + dust by normal + AO) into one 2048 atlas; the bed's colour/normal/
# alpha are composed from the scans with numpy over its footprint (the thin dust spread is cut by alpha).
# Footprint ~1.1 x 0.9 m, low (~0.25 m), a little heavier toward +y (where the wall plaster came from), front -y.
# Run: /home/claude/bvenv/bin/python Art/hq/build_rubble_small.py            (build + export)
#      /home/claude/bvenv/bin/python Art/hq/build_rubble_small.py preview    (Cycles previews + review sheet)
import os, sys, math, glob
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import numpy as np
from PIL import Image, ImageDraw
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
import mathutils.noise as mnoise

NAME = 'furn_war_rubble_small'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'rubble_small')
CC0 = '/home/claude/cc0/assets'
SEED = 4471
X0, X1, Y0, Y1 = -0.55, 0.55, -0.45, 0.45
WALL_Y = 0.452
REVIEW = os.path.join(K.PREVIEWS, 'review', NAME + '_vs_ref.jpg')
SCANS = (('concrete_debris', '2k'), ('rubble', '2k'), ('PaintedPlaster015', '2k'), ('blue_plaster_weathered', '2k'),
         ('Plaster003', '2k'), ('Plaster001', '2k'), ('rough_plaster_broken', '2k'), ('yellow_brick', '2k'),
         ('rust_coarse_01', '2k'))


def scan(asset, kind):
    pats = {'diff': ['*_diff_*', '*_Color.jpg'], 'nor': ['*_nor_gl_*', '*_NormalGL.jpg'], 'disp': ['*_disp_*', '*_Displacement.jpg']}[kind]
    for p in pats:
        f = sorted(glob.glob(os.path.join(CC0, asset, '*', p)))
        f = [x for x in f if '2k' in x.lower()] or [x for x in f if '1k' in x.lower()] or f
        if f: return f[0]
    raise FileNotFoundError(f'{asset} {kind}: run python3 /home/claude/cc0/cc0.py get {asset}')


def fetch():
    """The scans this model uses (downloaded on demand, checksum-checked by cc0.py)."""
    for a, r in SCANS:
        try: scan(a, 'diff')
        except FileNotFoundError: os.system(f'python3 /home/claude/cc0/cc0.py get {a} {r}')


# ---------------------------------------------------------------- numpy helpers
def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


class VNoise:
    """Value noise on a seeded lattice (numpy, any coordinates): identical for the mesh and the textures."""
    def __init__(self, seed, n=256):
        self.g = np.random.default_rng(seed).random((n, n)); self.n = n

    def __call__(self, x, y):
        n = self.n; x = np.asarray(x, np.float64); y = np.asarray(y, np.float64)
        xi = np.floor(x).astype(np.int64); yi = np.floor(y).astype(np.int64)
        fx = x - xi; fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
        g = self.g; a = g[yi % n, xi % n]; b = g[yi % n, (xi + 1) % n]; c = g[(yi + 1) % n, xi % n]; d = g[(yi + 1) % n, (xi + 1) % n]
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

    def fbm(self, x, y, oct=5, lac=2.03, gain=0.5):
        s, amp, tot = 0.0, 1.0, 0.0
        for o in range(oct):
            s = s + amp * self(x * lac ** o + 17.3 * o, y * lac ** o - 9.1 * o); tot += amp; amp *= gain
        return s / tot


NZ = [VNoise(SEED + i) for i in range(6)]

# the heap: soft union of lobes (centre x, y, radius x, y, height); peak toward the back, a spill lobe to the front-left
LOBES = [(0.02, 0.12, 0.30, 0.22, 0.075), (-0.24, 0.16, 0.20, 0.17, 0.045), (0.25, 0.05, 0.19, 0.16, 0.035),
         (-0.08, -0.12, 0.26, 0.15, 0.016), (0.20, 0.24, 0.14, 0.10, 0.05)]


def lobes(X, Y, grow=1.0, warp=True):
    if warp:
        wx = (NZ[0].fbm(X * 3.0 + 4, Y * 3.0, 3) - 0.5) * 0.10; wy = (NZ[1].fbm(X * 3.0, Y * 3.0 + 7, 3) - 0.5) * 0.10
        X = X + wx; Y = Y + wy
    acc = 0.0
    for cx, cy, rx, ry, h in LOBES:
        d = np.sqrt(((X - cx) / (rx * grow)) ** 2 + ((Y - cy) / (ry * grow)) ** 2)
        f = h * np.clip(1 - d, 0, 1) ** 1.35
        acc = acc + f ** 3
    return acc ** (1 / 3)


def bed_raw(X, Y):
    """Height of the fines heap (m) before the floor film."""
    H = lobes(X, Y)
    H = H * (1 + 0.35 * (NZ[2].fbm(X * 7, Y * 7, 4) - 0.5)) + (NZ[3].fbm(X * 26, Y * 26, 3) - 0.5) * 0.010 * smoothstep(0.004, 0.03, H)
    return np.maximum(H, 0.0)


def spread(X, Y):
    """0..1 how much loose fines lie here (wider than the heap, ragged)."""
    s = (lobes(X, Y, grow=1.75) / 0.075) ** 0.7
    s = s * (0.55 + 0.9 * NZ[4].fbm(X * 5, Y * 5, 4))
    return np.clip(s, 0, 1)


def bed_height(X, Y):
    return bed_raw(X, Y) + 0.0012 + 0.003 * spread(X, Y)


def load_rgb(p, size=None):
    im = Image.open(p).convert('RGB')
    if size: im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255


def sample(img, s, t):
    """Bilinear, wrapping; s, t in texture units (uv: v up), img rows top-down (like Blender's mapping)."""
    h, w = img.shape[:2]
    px = (s % 1.0) * w - 0.5; py = (1.0 - (t % 1.0)) * h - 0.5
    x0 = np.floor(px).astype(np.int64); y0 = np.floor(py).astype(np.int64); fx = (px - x0)[..., None]; fy = (py - y0)[..., None]
    if img.ndim == 2: img = img[..., None]
    a = img[y0 % h, x0 % w]; b = img[y0 % h, (x0 + 1) % w]; c = img[(y0 + 1) % h, x0 % w]; d = img[(y0 + 1) % h, (x0 + 1) % w]
    r = (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy
    return r[..., 0] if r.shape[-1] == 1 else r


def lin2srgb(c):
    c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def brick_rects():
    """Single bricks (pixel rects, inset off the mortar) found in the yellow_brick scan by its saturation profile."""
    a = load_rgb(scan('yellow_brick', 'diff'))
    mx, mn = a.max(2), a.min(2); sat = (mx - mn) / (mx + 1e-4)
    def sm(p, k):
        w = np.ones(k) / k; return np.convolve(np.r_[p[-k:], p, p[:k]], w, 'same')[k:-k]
    row = sm(sat.mean(1), 5); thr = np.percentile(row, 25)
    mins = [i for i in range(len(row)) if row[i] < thr and row[i] == row[max(0, i - 25):i + 25].min()]
    mort = np.percentile(sat, 8); rects = []
    for r0, r1 in zip(mins[:-1], mins[1:]):
        col = sm(sat[r0:r1].mean(0), 5); t = np.percentile(col, 20)
        cm = [i for i in range(len(col)) if col[i] < t and col[i] == col[max(0, i - 50):i + 50].min()]
        for c0, c1 in zip(cm[:-1], cm[1:]):
            if 120 < c1 - c0 < 280:
                x0, x1, y0, y1 = c0 + 12, c1 - 12, r0 + 10, r1 - 10
                sub = sat[y0:y1, x0:x1]
                if sm(sub.mean(0), 7).min() > mort * 1.35 and sm(sub.mean(1), 3).min() > mort * 1.35 and sub.mean() > mort * 1.8:
                    rects.append((x0, y0, x1, y1))
    K.log('brick rects found', len(rects))
    return rects, a.shape[1]


# ---------------------------------------------------------------- piece geometry
def rand_unit(rng):
    return Vector(rng.normal(size=3)).normalized()


def cell_bm(dims, rng, cuts=(), ncut=0, keep=(0.25, 0.65)):
    """A convex fragment: a box (dims) cut by planes (normal, offset) and/or ncut random planes."""
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * dims[0], v.co.y * dims[1], v.co.z * dims[2]))
    planes = list(cuts)
    for _ in range(ncut):
        n = rand_unit(rng); ext = sum(abs(n[i]) * dims[i] / 2 for i in range(3))
        planes.append((n, rng.uniform(*keep) * ext))
    for n, d in planes:
        n = Vector(n).normalized()
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=n * d, plane_no=n, clear_outer=True)
        bnd = [e for e in bm.edges if e.is_boundary]
        if bnd: bmesh.ops.holes_fill(bm, edges=bnd, sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_object(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob); return ob


def apply_mod(ob, md):
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=md.name)


def remesh(ob, voxel):
    md = ob.modifiers.new('rm', 'REMESH'); md.mode = 'VOXEL'; md.voxel_size = voxel; md.adaptivity = 0.0
    apply_mod(ob, md)


def decimate(ob, faces):
    n = len(ob.data.polygons)
    if n > faces:
        md = ob.modifiers.new('dc', 'DECIMATE'); md.decimate_type = 'COLLAPSE'; md.ratio = faces / n; apply_mod(ob, md)


def displace(ob, fn):
    """Move each vertex along its normal by fn(co, normal) metres."""
    me = ob.data; n = len(me.vertices)
    co = np.zeros(n * 3); nr = np.zeros(n * 3)
    me.vertices.foreach_get('co', co); me.vertices.foreach_get('normal', nr)
    co = co.reshape(-1, 3); nr = nr.reshape(-1, 3)
    d = np.array([fn(Vector(c), Vector(q)) for c, q in zip(co, nr)])
    co = co + nr * d[:, None]
    me.vertices.foreach_set('co', co.ravel()); me.update()


def fracture_noise(p, f, seed):
    """Broken-surface relief: conchoidal facets (Voronoi F2-F1) over a fractal undulation, -1..1-ish."""
    q = p * f + Vector((seed * 1.37, seed * 0.71, seed * 2.11))
    a = mnoise.fractal(q, 0.9, 2.1, 4, noise_basis='PERLIN_NEW')
    b = mnoise.noise(q * 2.3, noise_basis='VORONOI_F2F1')
    return 0.65 * a + 0.55 * (b - 0.25)


def on_box(c, dims, tol):
    return any(abs(c[i]) >= dims[i] / 2 - tol for i in range(3))


def set_face_data(ob, fn):
    """fn(poly, loop_coords) -> (mid, [uv per loop]); writes face attribute 'mid' and UV layer 'src'."""
    me = ob.data
    uvl = me.uv_layers.get('src') or me.uv_layers.new(name='src')
    att = me.attributes.get('mid') or me.attributes.new('mid', 'INT', 'FACE')
    mids = []
    for p in me.polygons:
        lc = [me.vertices[me.loops[li].vertex_index].co.copy() for li in p.loop_indices]
        mid, uvs = fn(p, lc)
        mids.append(mid)
        for li, uv in zip(p.loop_indices, uvs): uvl.data[li].uv = uv
    att.data.foreach_set('value', mids)


def set_tint(ob, rgb):
    me = ob.data
    a = me.attributes.get('tint') or me.attributes.new('tint', 'FLOAT_COLOR', 'FACE')
    a.data.foreach_set('color', [c for _ in me.polygons for c in (*rgb, 1.0)])


def cube_uv(co, n, tile, off):
    ax = max(range(3), key=lambda i: abs(n[i]))
    if ax == 0: u, v = co.y * (1 if n.x > 0 else -1), co.z
    elif ax == 1: u, v = -co.x * (1 if n.y > 0 else -1), co.z
    else: u, v = co.x, co.y * (1 if n.z > 0 else -1)
    return (u / tile + off[0], v / tile + off[1])


# scan tile sizes (metres per repeat) on the pieces
T_CONC, T_SKIM, T_PAINT, T_GYP, T_BACK, T_RUST = 0.55, 0.8, 0.9, 0.45, 0.6, 0.35
M_CONC, M_SKIM, M_BRICK, M_BRICKB, M_PAINT, M_GYP, M_BACK, M_RUST, M_PAINT2 = range(9)
NMAT = 9
# faded paints over the PaintedPlaster015 scan's grey (linear multipliers): pale green, blue-grey, cream, off-white
PAINTS = [(0.88, 1.0, 0.86), (0.86, 0.93, 1.02), (1.04, 0.98, 0.84), (1.0, 0.98, 0.94)]


def concrete_chunk(name, size, rng, seed, faces, skim=False):
    dims = (size * rng.uniform(0.75, 1.2), size * rng.uniform(0.6, 1.0), size * rng.uniform(0.4, 0.8))
    bm = cell_bm(dims, rng, ncut=int(rng.integers(4, 8)), keep=(0.2, 0.7))
    ob = bm_object(name, bm)
    vox = max(0.0028, size / 26); remesh(ob, vox)
    amp = size * 0.045
    displace(ob, lambda c, nn: (0.0008 if on_box(c, dims, vox * 0.8) else amp) * fracture_noise(c, 9.0 / size, seed))
    decimate(ob, faces)
    off = (rng.random(), rng.random())
    def fd(p, lc):
        if skim and on_box(p.center, dims, vox * 1.5) and abs(p.normal[2]) > 0.8:
            return M_SKIM, [cube_uv(v, p.normal, T_SKIM, off) for v in lc]
        return M_CONC, [cube_uv(v, p.normal, T_CONC, off) for v in lc]
    set_face_data(ob, fd); set_tint(ob, (1, 1, 1))
    return ob


def brick_piece(name, rng, seed, rects, W, faces, kind):
    L, Wd, H = rng.uniform(0.205, 0.225), rng.uniform(0.098, 0.11), rng.uniform(0.05, 0.058)
    dims = (L, Wd, H); cuts = []
    if kind in ('half', 'third'):
        keep = rng.uniform(0.0, 0.25) if kind == 'half' else rng.uniform(-0.3, -0.12)
        cuts.append((Vector((1, rng.normal(0, 0.35), rng.normal(0, 0.35))), keep * L))
    for _ in range(int(rng.integers(1, 3))):          # chipped corners / arrises
        n = Vector((rng.choice([-1, 1]) * rng.uniform(0.3, 1), rng.choice([-1, 1]) * rng.uniform(0.3, 1), rng.choice([-1, 1]) * rng.uniform(0.3, 1)))
        ext = sum(abs(n.normalized()[i]) * dims[i] / 2 for i in range(3)); cuts.append((n, ext * rng.uniform(0.72, 0.9)))
    ob = bm_object(name, cell_bm(dims, rng, cuts=cuts)); vox = 0.0026; remesh(ob, vox)
    displace(ob, lambda c, nn: (0.0007 * mnoise.noise(c * 160 + Vector((seed, 0, 0))) if on_box(c, dims, vox * 0.8)
                                else 0.0032 * fracture_noise(c, 45.0, seed)))
    decimate(ob, faces)
    pick = lambda k: rects[(seed * 7 + k * 13) % len(rects)]
    def fd(p, lc):
        n = p.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        orig = on_box(p.center, dims, vox * 1.6) and abs(n[ax]) > 0.75
        x0, y0, x1, y1 = pick(ax * 2 + (n[ax] > 0) + (0 if orig else 6)); out = []
        for v in lc:
            if ax == 1: u, w = v.x / L + 0.5, v.z / H + 0.5
            elif ax == 0: u, w = (v.y / Wd + 0.5) * (Wd / L) + 0.3, v.z / H + 0.5
            else: u, w = v.x / L + 0.5, v.y / Wd + 0.5
            out.append(((x0 + u * (x1 - x0)) / W, 1 - (y1 - w * (y1 - y0)) / W))
        return (M_BRICK if orig else M_BRICKB), out
    set_face_data(ob, fd); set_tint(ob, (1, 1, 1))
    return ob


def outline(rng, R, aspect, k):
    """An irregular broken-plaster outline: a few corners joined by jagged, slightly wandering edges."""
    ang = np.sort(rng.uniform(0, 2 * np.pi, k)); pts = []
    corners = [Vector((math.cos(a) * R * rng.uniform(0.7, 1.15), math.sin(a) * R * aspect * rng.uniform(0.7, 1.15), 0)) for a in ang]
    for i in range(k):
        a, b = corners[i], corners[(i + 1) % k]
        seg = max(3, int((b - a).length / 0.012))
        nrm = Vector((-(b - a).y, (b - a).x, 0)).normalized()
        bow = rng.normal(0, 0.006)
        for j in range(seg):
            t = j / seg
            jag = (rng.normal(0, 0.0025) + bow * math.sin(t * math.pi)) if j else 0
            pts.append(a.lerp(b, t) + nrm * jag)
    return pts


def slab_pieces(name, rng, seed, R, aspect, t, faces, split, tint, pk=M_PAINT, render=0.45):
    """A plaster slab (painted skin on +z, gypsum edges, brown back), optionally broken in two. Returns objects."""
    pts = outline(rng, R, aspect, int(rng.integers(5, 8)))
    halves = [None]
    if split:
        n = Vector((rng.normal(), rng.normal(), 0)).normalized(); d = rng.uniform(-0.25, 0.25) * R
        halves = [(n, d), (-n, -d)]
    obs = []
    for hi, cut in enumerate(halves):
        bm = bmesh.new()
        f = bm.faces.new([bm.verts.new((p.x, p.y, t / 2)) for p in pts])
        if f.normal.z < 0: f.normal_flip()
        ext = bmesh.ops.extrude_face_region(bm, geom=[f])
        for v in [e for e in ext['geom'] if isinstance(e, bmesh.types.BMVert)]: v.co.z -= t
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if cut:
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=cut[0] * cut[1], plane_no=cut[0], clear_outer=True)
            bnd = [e for e in bm.edges if e.is_boundary]
            if bnd: bmesh.ops.holes_fill(bm, edges=bnd, sides=0)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        ob = bm_object(f'{name}_{hi}', bm)
        remesh(ob, min(0.0035, t / 4.5))
        s2 = seed * 3 + hi
        def dfn(c, nn, s2=s2):
            if nn.z > 0.7 and c.z > 0: return 0.0004 * mnoise.noise(c * 90 + Vector((s2, 0, 0)))
            if nn.z < -0.7 and c.z < 0: return 0.0028 * fracture_noise(c, 30.0, s2)
            return 0.0022 * fracture_noise(c, 55.0, s2)
        displace(ob, dfn)
        # a slab off a wall is slightly curved and twisted
        me = ob.data; bend = rng.uniform(-0.25, 0.35); tw = rng.normal(0, 0.15)
        for v in me.vertices:
            x, y = v.co.x, v.co.y
            v.co.z += bend * (x * x + 0.4 * y * y) + tw * x * y
        me.update()
        decimate(ob, faces)
        off = (rng.random(), rng.random()); off2 = (rng.random(), rng.random())
        # layer boundary on the broken edge: white gypsum finish coat over the brown render (wavy, per piece)
        def zloc(c, bend=bend, tw=tw): return c.z - (bend * (c.x * c.x + 0.4 * c.y * c.y) + tw * c.x * c.y)
        split_z = t / 2 - t * (1 - render)
        def fd(p, lc, off=off, off2=off2, s2=seed):
            n = p.normal; c = p.center
            if n.z > 0.6 and zloc(c) > t / 2 - 0.004: return pk, [(v.x / T_PAINT + off[0], v.y / T_PAINT + off[1]) for v in lc]
            if n.z < -0.6: return M_BACK, [(v.x / T_BACK + off2[0], -v.y / T_BACK + off2[1]) for v in lc]
            wav = 0.0025 * mnoise.noise(Vector((c.x * 40 + s2, c.y * 40, 0)))
            if zloc(c) > split_z + wav: return M_GYP, [cube_uv(v, n, T_GYP, off) for v in lc]
            return M_BACK, [cube_uv(v, n, T_BACK, off2) for v in lc]
        set_face_data(ob, fd); set_tint(ob, tint)
        obs.append(ob)
    return obs


def rebar_lump(name, rng, seed, faces):
    size = 0.12; dims = (0.12, 0.095, 0.07)
    bm = cell_bm(dims, rng, cuts=[(Vector((1, 0.1, 0.05)), 0.035)], ncut=4, keep=(0.3, 0.7))
    ob = bm_object(name, bm); vox = 0.0035; remesh(ob, vox)
    displace(ob, lambda c, nn: (0.0008 if on_box(c, dims, vox * 0.8) else 0.005) * fracture_noise(c, 9.0 / size, seed))
    decimate(ob, faces)
    off = (rng.random(), rng.random())
    set_face_data(ob, lambda p, lc: (M_CONC, [cube_uv(v, p.normal, T_CONC, off) for v in lc]))
    # the bar: 12 mm, enters the lump, leaves through the broken +x face and bends up and sideways
    pts = []
    for i in range(30):
        s = -0.04 + i * 0.01
        if s < 0.045: p = Vector((s, 0.008, 0.002))
        else:
            k = min(1.0, (s - 0.045) / 0.08); a = math.radians(40) * k * k
            p = Vector((0.045 + (s - 0.045) * math.cos(a), 0.008 + (s - 0.045) * 0.35 * k, 0.002 + (s - 0.045) * math.sin(a)))
        pts.append(p)
    bmr = bmesh.new(); r = 0.005; seg = 8; rings = []
    for i, p in enumerate(pts):
        tdir = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = tdir.orthogonal().normalized(); b = tdir.cross(a)
        rr = r * (1 + 0.08 * math.sin(i * 2.7))
        rings.append([bmr.verts.new(p + (a * math.cos(2 * math.pi * j / seg) + b * math.sin(2 * math.pi * j / seg)) * rr) for j in range(seg)])
    for i in range(len(rings) - 1):
        for j in range(seg):
            bmr.faces.new((rings[i][j], rings[i][(j + 1) % seg], rings[i + 1][(j + 1) % seg], rings[i + 1][j]))
    bmr.faces.new(rings[-1]); bmr.faces.new(list(reversed(rings[0])))
    bmesh.ops.recalc_face_normals(bmr, faces=bmr.faces)
    bar = bm_object(name + '_bar', bmr)
    me = bar.data; uvl = me.uv_layers.new(name='src'); att = me.attributes.new('mid', 'INT', 'FACE')
    for p in me.polygons:
        p.use_smooth = True
        js = [me.loops[li].vertex_index % seg for li in p.loop_indices]
        wrap = max(js) == seg - 1 and min(js) == 0
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index; ring, j = divmod(vi, seg)
            if wrap and j == 0: j = seg
            uvl.data[li].uv = (j / seg * 0.038 / T_RUST, ring * 0.01 / T_RUST)
    att.data.foreach_set('value', [M_RUST] * len(me.polygons))
    bpy.ops.object.select_all(action='DESELECT'); bar.select_set(True); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    set_tint(ob, (1, 1, 1))
    return ob


def crumb(name, rng, seed, rects, W):
    kind = rng.choice(['plaster', 'plaster', 'conc', 'plaster', 'brick', 'conc'])
    s = rng.uniform(0.012, 0.034) * (1.25 if kind == 'conc' else 1.0)
    if kind == 'plaster': dims = (s * rng.uniform(1, 1.8), s * rng.uniform(0.8, 1.4), rng.uniform(0.008, 0.014))
    else: dims = (s * rng.uniform(0.8, 1.3), s * rng.uniform(0.6, 1.0), s * rng.uniform(0.4, 0.8))
    bm = cell_bm(dims, rng, ncut=int(rng.integers(3, 6)), keep=(0.15, 0.6))
    for v in bm.verts: v.co += Vector(rng.normal(0, s * 0.03, 3))
    ob = bm_object(name, bm)
    off = (rng.random(), rng.random())
    def fd(p, lc):
        if kind == 'plaster':
            if p.normal.z > 0.7 and p.center.z > 0: return M_PAINT, [(v.x / T_PAINT + off[0], v.y / T_PAINT + off[1]) for v in lc]
            return M_GYP, [cube_uv(v, p.normal, T_GYP, off) for v in lc]
        if kind == 'brick':
            x0, y0, x1, y1 = rects[(seed * 5 + p.index) % len(rects)]
            return M_BRICKB, [((x0 + (0.5 + v.x / 0.06) * (x1 - x0) * 0.4) / W, 1 - (y1 - (0.5 + v.z / 0.06) * (y1 - y0)) / W) for v in lc]
        return M_CONC, [cube_uv(v, p.normal, T_CONC, off) for v in lc]
    set_face_data(ob, fd)
    set_tint(ob, PAINTS[int(rng.integers(0, len(PAINTS)))])
    return ob


def medium_chunk(name, rng, seed, rects, W):
    k = rng.random()
    if k < 0.25: return concrete_chunk(name, rng.uniform(0.035, 0.06), rng, seed, 260)
    if k < 0.85:
        return slab_pieces(name, rng, seed, rng.uniform(0.03, 0.06), rng.uniform(0.55, 1.0), rng.uniform(0.010, 0.02), 300,
                           False, PAINTS[int(rng.integers(0, 4))], M_PAINT2 if rng.random() < 0.3 else M_PAINT,
                           rng.uniform(0.3, 0.7))[0]
    return brick_piece(name, rng, seed, rects, W, 300, 'third')


# ---------------------------------------------------------------- bed mesh
def bed_mesh(keep_fn):
    step = 0.01
    xs = np.arange(X0, X1 + 1e-6, step); ys = np.arange(Y0, Y1 + 1e-6, step)
    GX, GY = np.meshgrid(xs, ys)
    Z = bed_height(GX, GY)
    nx, ny = len(xs), len(ys)
    keepv = keep_fn(GX, GY)
    bm = bmesh.new(); V = {}
    def vert(i, j):
        if (i, j) not in V: V[(i, j)] = bm.verts.new((xs[i], ys[j], Z[j, i]))
        return V[(i, j)]
    for j in range(ny - 1):
        for i in range(nx - 1):
            if not (keepv[j, i] or keepv[j, i + 1] or keepv[j + 1, i] or keepv[j + 1, i + 1]): continue
            q = [vert(i, j), vert(i + 1, j), vert(i + 1, j + 1), vert(i, j + 1)]
            if (i + j) % 2: bm.faces.new((q[0], q[1], q[2])); bm.faces.new((q[0], q[2], q[3]))
            else: bm.faces.new((q[0], q[1], q[3])); bm.faces.new((q[1], q[2], q[3]))
    ob = bm_object('bed', bm)
    me = ob.data; uvl = me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        p.use_smooth = True
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            uvl.data[li].uv = ((c.x - X0) / (X1 - X0), (c.y - Y0) / (Y1 - Y0))
    return ob


# ---------------------------------------------------------------- bed textures (numpy over the footprint)
BED_RES = 1024
T_DEB, T_RUB = 0.62, 0.35
OFF_DEB, OFF_RUB = (0.37, 0.11), (0.71, 0.53)


def bed_fields(res=BED_RES):
    u = (np.arange(res) + 0.5) / res
    X = np.broadcast_to(X0 + u[None, :] * (X1 - X0), (res, res))
    Y = np.broadcast_to(Y0 + u[::-1, None] * (Y1 - Y0), (res, res))   # image rows top-down = +y first
    return X, Y


def rub_mask(X, Y):
    return smoothstep(0.52, 0.66, NZ[2].fbm(X * 3.6 + 11, Y * 3.6 - 3, 4))


def bed_alpha(X, Y, disp_deb, disp_rub, mrub):
    """The fines' cut-out: a solid heap with a broken edge, then a thinning scatter of grit whose grains are the scans'
    own fragments (their displacement maps), fewer and fewer away from the heap."""
    Hr = bed_raw(X, Y)
    dd = sample(disp_deb, X / T_DEB + OFF_DEB[0], Y / T_DEB + OFF_DEB[1])
    dr = sample(disp_rub, X / T_RUB + OFF_RUB[0], Y / T_RUB + OFF_RUB[1])
    g = (dd - 0.488) / 0.097 * (1 - mrub) + (dr - 0.41) / 0.091 * mrub
    F = np.clip(lobes(X, Y, grow=2.1) / 0.075, 0, 1)
    n = NZ[5].fbm(X * 14, Y * 14, 3)
    a = (Hr + 0.005 * g > 0.011) | (F ** 0.5 + 0.16 * g + 0.3 * (n - 0.5) > 0.55)
    edge = np.minimum.reduce([X - X0, X1 - X, Y - Y0, Y1 - Y]) > 0.012
    return a & edge


def compose_bed(ao):
    X, Y = bed_fields()
    deb_d = load_rgb(scan('concrete_debris', 'diff')); rub_d = load_rgb(scan('rubble', 'diff'))
    deb_n = load_rgb(scan('concrete_debris', 'nor')); rub_n = load_rgb(scan('rubble', 'nor'))
    deb_h = load_rgb(scan('concrete_debris', 'disp'))[..., 0]; rub_h = load_rgb(scan('rubble', 'disp'))[..., 0]
    mr = rub_mask(X, Y)[..., None]
    sd = lambda img: sample(img, X / T_DEB + OFF_DEB[0], Y / T_DEB + OFF_DEB[1])
    sr = lambda img: sample(img, X / T_RUB + OFF_RUB[0], Y / T_RUB + OFF_RUB[1])
    col = sd(deb_d) * (1 - mr) + sr(rub_d) * mr
    nrm = (sd(deb_n) * 2 - 1) * (1 - mr) + (sr(rub_n) * 2 - 1) * mr
    # pale gypsum dust settles in the low, flat parts and greys everything
    Hr = bed_raw(X, Y)
    dust = (0.32 + 0.36 * smoothstep(0.42, 0.72, NZ[4].fbm(X * 9, Y * 9, 4))) * (0.65 + 0.35 * smoothstep(0.05, 0.0, Hr))
    dust = dust[..., None]
    dcol = np.array([0.70, 0.67, 0.62], np.float32)
    lum = col.mean(2, keepdims=True)
    col = col * 0.75 + lum * 0.25
    col = col * (1 - dust) + (dcol * (0.85 + 0.3 * (lum - 0.45))) * dust
    col = col * (0.5 + 0.5 * ao[..., None])
    nrm[..., :2] *= (1 - dust * 0.6)
    nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
    alpha = bed_alpha(X, Y, deb_h, rub_h, mr[..., 0])
    rgba = np.dstack([np.clip(col, 0.03, 0.97), alpha.astype(np.float32)])
    Image.fromarray((rgba * 255).astype(np.uint8), 'RGBA').save(os.path.join(TEX, 'fines.png'), optimize=True)
    Image.fromarray(((nrm * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8)).save(os.path.join(TEX, 'fines_n.jpg'), quality=92)
    return alpha


# ---------------------------------------------------------------- bake material for the chunk atlas
def bake_material(atlas, atlas_n):
    m = bpy.data.materials.new('bake_chunks'); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; L = nt.links
    for n in list(N): N.remove(n)
    out = N.new('ShaderNodeOutputMaterial')
    uv = N.new('ShaderNodeUVMap'); uv.uv_map = 'src'
    def img(path, color=True):
        t = N.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(path, check_existing=True)
        if not color: t.image.colorspace_settings.name = 'Non-Color'
        L.new(uv.outputs['UV'], t.inputs['Vector']); return t
    S = {M_CONC: 'concrete_debris', M_SKIM: 'Plaster001', M_BRICK: 'brick', M_BRICKB: 'brick',
         M_PAINT: 'PaintedPlaster015', M_GYP: 'Plaster003', M_BACK: 'rough_plaster_broken', M_RUST: 'rust_coarse_01',
         M_PAINT2: 'paint2'}
    tints = {M_CONC: (0.92, 0.92, 0.9), M_SKIM: (0.86, 0.85, 0.82), M_BRICK: (1, 1, 1), M_BRICKB: (1.08, 0.9, 0.78),
             M_PAINT: (1, 1, 1), M_GYP: (0.86, 0.84, 0.80), M_BACK: (0.92, 0.9, 0.86), M_RUST: (0.85, 0.85, 0.85),
             M_PAINT2: (1, 1, 1)}
    def spath(a, kind):
        if a == 'brick': return os.path.join(TEX, 'brick.jpg') if kind == 'diff' else scan('yellow_brick', 'nor')
        if a == 'paint2': return os.path.join(TEX, 'paint2.jpg') if kind == 'diff' else scan('blue_plaster_weathered', 'nor')
        return scan(a, kind)
    att = N.new('ShaderNodeAttribute'); att.attribute_type = 'GEOMETRY'; att.attribute_name = 'mid'
    tint = N.new('ShaderNodeAttribute'); tint.attribute_type = 'GEOMETRY'; tint.attribute_name = 'tint'
    def mixc(f, a, b):
        x = N.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MIX'
        L.new(f, x.inputs[0]); L.new(a, x.inputs[6]); L.new(b, x.inputs[7]); return x.outputs[2]
    def mulc(a, rgb=None, sock=None):
        x = N.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = 1.0
        L.new(a, x.inputs[6])
        if sock is not None: L.new(sock, x.inputs[7])
        else: x.inputs[7].default_value = (*rgb, 1)
        return x.outputs[2]
    def is_id(k):
        c = N.new('ShaderNodeMath'); c.operation = 'COMPARE'; L.new(att.outputs['Fac'], c.inputs[0])
        c.inputs[1].default_value = k; c.inputs[2].default_value = 0.5; return c.outputs[0]
    col = None; nor = None; cache = {}
    for k in range(NMAT):
        if S[k] not in cache: cache[S[k]] = (img(spath(S[k], 'diff')), img(spath(S[k], 'nor'), False))
        td, tn = cache[S[k]]
        c = mulc(td.outputs['Color'], tints[k])
        if k == M_PAINT:
            c = mulc(c, sock=tint.outputs['Color'])
        if k in (M_PAINT, M_PAINT2):
            # paint flaked off in patches: the gypsum under it shows (noise only as the mask between two scans)
            nz = N.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 22; nz.inputs['Detail'].default_value = 8
            nz.inputs['Roughness'].default_value = 0.65
            tc = N.new('ShaderNodeTexCoord'); L.new(tc.outputs['Object'], nz.inputs['Vector'])
            rp = N.new('ShaderNodeMapRange'); rp.inputs['From Min'].default_value = 0.66; rp.inputs['From Max'].default_value = 0.69
            L.new(nz.outputs['Fac'], rp.inputs['Value'])
            if 'Plaster003' not in cache: cache['Plaster003'] = (img(scan('Plaster003', 'diff')), img(scan('Plaster003', 'nor'), False))
            g = cache['Plaster003'][0]
            c = mixc(rp.outputs['Result'], c, mulc(g.outputs['Color'], (0.86, 0.84, 0.80)))
        col = c if col is None else mixc(is_id(k), col, c)
        nor = tn.outputs['Color'] if nor is None else mixc(is_id(k), nor, tn.outputs['Color'])
    # dust: on what faces up (world normal), in crevices (AO), broken up by a mask; its colour from the gypsum scan
    geo = N.new('ShaderNodeNewGeometry')
    sep = N.new('ShaderNodeSeparateXYZ'); L.new(geo.outputs['Normal'], sep.inputs[0])
    up = N.new('ShaderNodeMapRange'); up.inputs['From Min'].default_value = 0.25; up.inputs['From Max'].default_value = 0.95
    L.new(sep.outputs['Z'], up.inputs['Value'])
    ao = N.new('ShaderNodeAmbientOcclusion'); ao.samples = 10; ao.inputs['Distance'].default_value = 0.07
    tc2 = N.new('ShaderNodeTexCoord')
    nz2 = N.new('ShaderNodeTexNoise'); nz2.inputs['Scale'].default_value = 9; nz2.inputs['Detail'].default_value = 6
    L.new(tc2.outputs['Object'], nz2.inputs['Vector'])
    nr = N.new('ShaderNodeMapRange'); nr.inputs['From Min'].default_value = 0.38; nr.inputs['From Max'].default_value = 0.68
    nr.inputs['To Min'].default_value = 0.25; L.new(nz2.outputs['Fac'], nr.inputs['Value'])
    m1 = N.new('ShaderNodeMath'); m1.operation = 'MULTIPLY'; L.new(up.outputs['Result'], m1.inputs[0]); L.new(nr.outputs['Result'], m1.inputs[1])
    inv = N.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0; L.new(ao.outputs['AO'], inv.inputs[1])
    cr = N.new('ShaderNodeMath'); cr.operation = 'MULTIPLY_ADD'; L.new(inv.outputs[0], cr.inputs[0]); cr.inputs[1].default_value = 0.55
    L.new(m1.outputs[0], cr.inputs[2])
    dm = N.new('ShaderNodeMath'); dm.operation = 'MULTIPLY_ADD'; L.new(cr.outputs[0], dm.inputs[0]); dm.inputs[1].default_value = 0.9
    dm.inputs[2].default_value = 0.12; dm.use_clamp = True
    dmap = N.new('ShaderNodeMapping'); dmap.inputs['Scale'].default_value = (2.2, 2.2, 2.2); L.new(tc2.outputs['Object'], dmap.inputs['Vector'])
    dimg = N.new('ShaderNodeTexImage'); dimg.image = bpy.data.images.load(scan('Plaster001', 'diff'), check_existing=True)
    dimg.projection = 'BOX'; dimg.projection_blend = 0.3; L.new(dmap.outputs['Vector'], dimg.inputs['Vector'])
    # less dust sticks to the rebar's scale and the painted skin than to porous gypsum, brick and concrete
    def fmul(a, b):
        x = N.new('ShaderNodeMath'); x.operation = 'MULTIPLY'; L.new(a, x.inputs[0])
        if isinstance(b, float): x.inputs[1].default_value = b
        else: L.new(b, x.inputs[1])
        return x.outputs[0]
    def one_minus(sock, k):
        x = N.new('ShaderNodeMath'); x.operation = 'MULTIPLY_ADD'; L.new(sock, x.inputs[0])
        x.inputs[1].default_value = -k; x.inputs[2].default_value = 1.0; return x.outputs[0]
    dmo = fmul(fmul(fmul(dm.outputs[0], one_minus(is_id(M_RUST), 0.7)), one_minus(is_id(M_PAINT), 0.3)), one_minus(is_id(M_PAINT2), 0.3))
    col = mixc(dmo, col, mulc(dimg.outputs['Color'], (0.66, 0.63, 0.58)))
    aom = N.new('ShaderNodeMapRange'); aom.inputs['To Min'].default_value = 0.3; L.new(ao.outputs['AO'], aom.inputs['Value'])
    col = mulc(col, sock=aom.outputs['Result'])
    em = N.new('ShaderNodeEmission'); L.new(col, em.inputs['Color'])
    # normal: the scans' normal (tangent on 'src'), flattened where dust fills the pores
    nm = N.new('ShaderNodeNormalMap'); nm.uv_map = 'src'; L.new(nor, nm.inputs['Color'])
    vm = N.new('ShaderNodeMix'); vm.data_type = 'VECTOR'
    dn = N.new('ShaderNodeMath'); dn.operation = 'MULTIPLY'; L.new(dmo, dn.inputs[0]); dn.inputs[1].default_value = 0.6
    L.new(dn.outputs[0], vm.inputs[0]); L.new(nm.outputs['Normal'], vm.inputs[4]); L.new(geo.outputs['Normal'], vm.inputs[5])
    bs = N.new('ShaderNodeBsdfPrincipled'); L.new(vm.outputs[1], bs.inputs['Normal'])
    ta = N.new('ShaderNodeTexImage'); ta.image = atlas
    tb = N.new('ShaderNodeTexImage'); tb.image = atlas_n
    return m, out, em, bs, ta, tb


def bake(ob, mat, out, src, target, kind):
    nt = mat.node_tree
    for l in list(out.inputs['Surface'].links): nt.links.remove(l)
    nt.links.new(src.outputs[0], out.inputs['Surface'])
    for n in nt.nodes: n.select = False
    target.select = True; nt.nodes.active = target
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    sc = bpy.context.scene; sc.render.bake.margin = 8; sc.render.bake.use_clear = True
    if kind == 'NORMAL':
        sc.cycles.samples = 2
        bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', margin=8)
    else:
        sc.cycles.samples = 6
        bpy.ops.object.bake(type='EMIT', margin=8)


# ---------------------------------------------------------------- the build
def rigid(ob, kind, mass=1.0, shape='CONVEX_HULL', friction=0.85):
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.rigidbody.object_add()
    rb = ob.rigid_body; rb.type = kind; rb.collision_shape = shape; rb.friction = friction; rb.restitution = 0.04
    rb.use_margin = True; rb.collision_margin = 0.0008
    if kind == 'ACTIVE':
        rb.mass = mass; rb.linear_damping = 0.25; rb.angular_damping = 0.45


def volume(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data); v = abs(bm.calc_volume()); bm.free(); return v


def box_obj(name, x, y, z):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((x[0] + (v.co.x + 0.5) * (x[1] - x[0]), y[0] + (v.co.y + 0.5) * (y[1] - y[0]), z[0] + (v.co.z + 0.5) * (z[1] - z[0])))
    return bm_object(name, bm)


def build():
    fetch()
    os.makedirs(TEX, exist_ok=True)
    K.start()
    rng = np.random.default_rng(SEED)
    rects, W = brick_rects()
    sc = bpy.context.scene
    # the blue-green paint scan, faded toward grey (a 1970s pale green that has sat in the dust)
    b2 = load_rgb(scan('blue_plaster_weathered', 'diff')); l2 = b2.mean(2, keepdims=True)
    b2 = (b2 * 0.55 + l2 * 0.45) * np.array([0.98, 1.0, 0.97]) * 1.04
    Image.fromarray((np.clip(b2, 0, 1) * 255).astype(np.uint8)).save(os.path.join(TEX, 'paint2.jpg'), quality=92)
    # the yellow brick scan, its colour knocked back by years of grime (it was behind plaster, never cleaned)
    br = load_rgb(scan('yellow_brick', 'diff')); lb = br.mean(2, keepdims=True)
    br = (br * 0.62 + lb * 0.38) * np.array([0.95, 0.92, 0.88])
    Image.fromarray((np.clip(br, 0, 1) * 255).astype(np.uint8)).save(os.path.join(TEX, 'brick.jpg'), quality=92)

    # -- the pieces, all different
    pieces = []      # (object, density, group); group orders the drop
    tints = list(PAINTS); rng.shuffle(tints)
    # plaster slabs off the wall (radius, aspect, thickness, broken in two, paint scan, render share of the edge)
    for i, (R, asp, t, split, pk, rd) in enumerate([
            (0.19, 0.58, 0.024, True, M_PAINT, 0.5), (0.15, 0.75, 0.02, False, M_PAINT2, 0.4),
            (0.13, 0.55, 0.028, True, M_PAINT, 0.6), (0.11, 0.85, 0.018, False, M_PAINT, 0.35),
            (0.09, 0.7, 0.022, False, M_PAINT2, 0.55), (0.16, 0.45, 0.016, False, M_PAINT, 0.3),
            (0.08, 0.9, 0.025, True, M_PAINT, 0.5), (0.12, 0.6, 0.02, False, M_PAINT, 0.45)]):
        for ob in slab_pieces(f'slab{i}', rng, 100 + i, R, asp, t, 2200 if R > 0.1 else 1400, split, tints[i % 4], pk, rd):
            pieces.append((ob, 1250, 0))
    # a few concrete lumps (the wall's concrete edge) and bricks from the infill behind the plaster
    for i, (s, skim) in enumerate([(0.15, True), (0.11, False), (0.085, True)]):
        pieces.append((concrete_chunk(f'conc{i}', s, rng, 200 + i, 2400 if s > 0.12 else 1600, skim), 2300, 0))
    for i, kind in enumerate(['whole', 'half', 'third', 'half']):
        pieces.append((brick_piece(f'brick{i}', rng, 300 + i, rects, W, 1100, kind), 1800, 1))
    for i in range(20):
        pieces.append((medium_chunk(f'med{i}', rng, 400 + i, rects, W), 2000, 2))
    for i in range(55):
        pieces.append((crumb(f'crumb{i}', rng, 600 + i, rects, W), 1900, 3))
    pieces.append((rebar_lump('rebar', rng, 900, 2200), 2400, 4))
    K.log('pieces', len(pieces))

    # -- colliders: the fines bed, a wall at the back, a floor
    bed0 = bed_mesh(lambda X, Y: np.ones_like(X, bool))
    bpy.ops.rigidbody.world_add()
    rw = sc.rigidbody_world; rw.substeps_per_frame = 20; rw.solver_iterations = 25
    rw.point_cache.frame_start = 1; rw.point_cache.frame_end = 260
    rigid(bed0, 'PASSIVE', shape='MESH', friction=0.95)
    # Bullet's box shape is centred on the object origin: put the origin in the box's middle (top face at z = 0)
    floor = box_obj('floor', (-1.5, 1.5), (-1.5, 1.5), (-0.05, 0.05)); floor.location.z = -0.05
    rigid(floor, 'PASSIVE', shape='BOX', friction=0.8)

    # -- drop: big pieces first, low over the heap; then bricks, mediums, crumbs, the rebar lump last
    placed = []
    order = sorted(range(len(pieces)), key=lambda i: (pieces[i][2], rng.random()))
    zbase = 0.0
    for idx in order:
        ob, dens, grp = pieces[idx]
        me = ob.data
        ctr = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
        me.transform(Matrix.Translation(-ctr)); me.update()
        rad = max(v.co.length for v in me.vertices)
        for _ in range(80):
            if grp <= 1: x, y = np.clip(rng.normal(0.0, 0.2), -0.40 + rad * 0.6, 0.40 - rad * 0.6), np.clip(0.08 + rng.normal(0, 0.14), -0.28 + rad * 0.6, 0.34 - rad * 0.6)
            elif grp == 4: x, y = -0.12, 0.0
            else: x, y = rng.uniform(-0.45, 0.45), rng.uniform(-0.36, 0.36)
            z = float(bed_height(np.array(x), np.array(y))) + rad + 0.02 + zbase
            p = Vector((float(x), float(y), z))
            if all((p - q).length > rad + r2 + 0.005 for q, r2 in placed): break
            zbase += 0.008
        placed.append((p, rad))
        if grp == 4: rot = Matrix.Rotation(math.radians(-15), 4, 'Y') @ Matrix.Rotation(math.radians(200), 4, 'Z')
        elif ob.name.startswith('slab'):
            rot = Matrix.Rotation(rng.normal(0, 0.5), 4, 'X') @ Matrix.Rotation(rng.uniform(0, 6.28), 4, 'Z')
            if rng.random() < 0.25: rot = Matrix.Rotation(math.pi, 4, 'X') @ rot     # some land painted face down
        else: rot = Matrix.Rotation(rng.uniform(0, 6.28), 4, rand_unit(rng))
        ob.matrix_world = Matrix.Translation(p) @ rot
        rigid(ob, 'ACTIVE', mass=max(0.002, volume(ob) * dens), friction=0.9 if grp != 3 else 0.75)
    K.log('simulating', len(pieces), 'pieces, drop column top', round(zbase, 2))
    for f in range(1, 261):
        sc.frame_set(f)
    mats = {ob.name: ob.matrix_world.copy() for ob, _, _ in pieces}
    bpy.ops.object.select_all(action='DESELECT')
    for ob, _, _ in pieces: ob.select_set(True)
    for o in (bed0, floor): o.select_set(True)
    bpy.context.view_layer.objects.active = bed0
    bpy.ops.rigidbody.objects_remove()
    bpy.ops.rigidbody.world_remove()
    for o in (floor, bed0): bpy.data.objects.remove(o, do_unlink=True)

    # -- settle: keep what stayed on the footprint, sink heavy pieces a little into the fines
    keep = []
    for ob, dens, grp in pieces:
        ob.matrix_world = mats[ob.name]
        me = ob.data; me.transform(ob.matrix_world); ob.matrix_world = Matrix.Identity(4); me.update()
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        if min(xs) < X0 + 0.015 or max(xs) > X1 - 0.015 or min(ys) < Y0 + 0.015 or max(ys) > Y1 - 0.015 or min(zs) < -0.01:
            bpy.data.objects.remove(ob, do_unlink=True); continue
        h = max(zs) - min(zs)
        sink = min(0.006, 0.12 * h) if grp != 3 else 0.0015
        sink = max(0.0, min(sink, min(zs)))          # on the bare floor: rest on it, never through it
        me.transform(Matrix.Translation((0, 0, -sink))); me.update()
        keep.append(ob)
    K.log('kept', len(keep), 'of', len(pieces))

    # -- one chunk mesh; fines rise into collars around every contact
    bpy.ops.object.select_all(action='DESELECT')
    for o in keep: o.select_set(True)
    bpy.context.view_layer.objects.active = keep[0]; bpy.ops.object.join()
    chunks = bpy.context.active_object; chunks.name = 'chunks'
    bm = bmesh.new(); bm.from_mesh(chunks.data); bvh = BVHTree.FromBMesh(bm); bm.free()

    rub = load_rgb(scan('rubble', 'disp'))[..., 0]; deb = load_rgb(scan('concrete_debris', 'disp'))[..., 0]
    def alpha_win(X, Y):
        ok = np.zeros_like(X, bool)
        for dx in (-0.012, 0, 0.012):
            for dy in (-0.012, 0, 0.012):
                ok |= bed_alpha(X + dx, Y + dy, deb, rub, rub_mask(X + dx, Y + dy)) | (bed_raw(X + dx, Y + dy) > 0.003)
        return ok
    bed = bed_mesh(alpha_win)
    me = bed.data; lifted = 0
    for v in me.vertices:
        hit = bvh.find_nearest(v.co, 0.035)
        if hit[0] is None: continue
        if hit[0].z >= v.co.z - 0.005:
            v.co.z += 0.55 * (0.035 - hit[3]) * (0.4 + 0.6 * float(NZ[3](v.co.x * 90, v.co.y * 90))); lifted += 1
    me.update()
    K.log('bed verts', len(me.vertices), 'lifted', lifted)

    # -- atlas UVs for the chunks
    me = chunks.data
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    md = chunks.modifiers.new('es', 'EDGE_SPLIT'); md.split_angle = math.radians(38); apply_mod(chunks, md)
    uva = me.uv_layers.new(name='UVMap'); me.uv_layers.active = uva; uva.active_render = True
    bpy.ops.object.select_all(action='DESELECT'); chunks.select_set(True); bpy.context.view_layer.objects.active = chunks
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0025, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    K.log('atlas uv done, chunk verts', len(me.vertices))

    # -- bake the chunk atlas (colour, then normal); then the bed's AO
    AT = 2048
    atlas = bpy.data.images.new('atlas', AT, AT, alpha=False, float_buffer=True); atlas.colorspace_settings.name = 'Non-Color'
    atlas_n = bpy.data.images.new('atlas_n', AT, AT, alpha=False, float_buffer=True); atlas_n.colorspace_settings.name = 'Non-Color'
    mat, out, em, bs, ta, tb = bake_material(atlas, atlas_n)
    me.materials.clear(); me.materials.append(mat)
    bmat = bpy.data.materials.new('bake_bed'); bmat.use_nodes = True
    bed.data.materials.append(bmat)
    w = bpy.data.worlds.new('w'); sc.world = w
    K.log('baking atlas colour'); bake(chunks, mat, out, em, ta, 'EMIT')
    K.log('baking atlas normal'); bake(chunks, mat, out, bs, tb, 'NORMAL')
    px = np.array(atlas.pixels[:], np.float32).reshape(AT, AT, 4)[::-1, :, :3]
    Image.fromarray((lin2srgb(px) * 255).astype(np.uint8)).save(os.path.join(TEX, 'chunks.jpg'), quality=90)
    pn = np.array(atlas_n.pixels[:], np.float32).reshape(AT, AT, 4)[::-1, :, :3]
    Image.fromarray((np.clip(pn, 0, 1) * 255).astype(np.uint8)).save(os.path.join(TEX, 'chunks_n.jpg'), quality=92)

    aoimg = bpy.data.images.new('bed_ao', BED_RES, BED_RES, alpha=False, float_buffer=True); aoimg.colorspace_settings.name = 'Non-Color'
    nt = bmat.node_tree; t = nt.nodes.new('ShaderNodeTexImage'); t.image = aoimg
    for n in nt.nodes: n.select = False
    t.select = True; nt.nodes.active = t
    try: w.light_settings.distance = 0.12
    except Exception: pass
    bpy.ops.object.select_all(action='DESELECT'); bed.select_set(True); bpy.context.view_layer.objects.active = bed
    sc.cycles.samples = 24
    K.log('baking bed AO'); bpy.ops.object.bake(type='AO', margin=4)
    ao = np.array(aoimg.pixels[:], np.float32).reshape(BED_RES, BED_RES, 4)[::-1, :, 0]
    compose_bed(ao)

    # -- export materials; drop the bake-only data
    for a in ('mid', 'tint'):
        if a in me.attributes: me.attributes.remove(me.attributes[a])
    me.uv_layers.remove(me.uv_layers['src'])
    K.material('rubble_chunks', alb=os.path.join(TEX, 'chunks.jpg'), nrm=os.path.join(TEX, 'chunks_n.jpg'), rough=0.9)
    K.material('rubble_fines', alb=os.path.join(TEX, 'fines.png'), nrm=os.path.join(TEX, 'fines_n.jpg'), rough=0.95, cutout=True)
    me.materials.clear(); me.materials.append(K._mats['rubble_chunks'])
    me.polygons.foreach_set('material_index', [0] * len(me.polygons))
    bed.data.materials.clear(); bed.data.materials.append(K._mats['rubble_fines'])
    size = K.finish(NAME, [chunks, bed])
    K.log('size', size, 'glb MB', round(os.path.getsize(os.path.join(K.OUT, NAME + '.glb')) / 1e6, 2))


SHEET_SCANS = (('PaintedPlaster015', (200, 200, 1000, 1000)), ('blue_plaster_weathered', (300, 300, 1100, 1100)),
               ('Plaster003', (500, 500, 1300, 1300)), ('rough_plaster_broken', (900, 100, 1700, 900)),
               ('concrete_debris', (600, 600, 1400, 1400)), ('rubble', (500, 500, 1300, 1300)),
               ('yellow_brick', (380, 0, 1180, 800)), ('rust_coarse_01', (600, 600, 1400, 1400)),
               ('Plaster001', (400, 400, 1200, 1200)))


def review(render=True):
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    if render: K.preview(NAME, views=('three', 'front'), samples=40, res=(900, 675))
    three = Image.open(os.path.join(K.PREVIEWS, NAME + '_three.png')).convert('RGB').resize((900, 675))
    front = Image.open(os.path.join(K.PREVIEWS, NAME + '_front.png')).convert('RGB').resize((900, 675)).crop((0, 180, 900, 560))
    sheet = Image.new('RGB', (1530, 1065), (40, 40, 40))
    sheet.paste(three, (0, 0)); sheet.paste(front, (0, 685))
    d = ImageDraw.Draw(sheet)
    d.text((8, 8), NAME + ' - Cycles render of the exported glb (three-quarter)', fill=(255, 255, 0))
    d.text((8, 693), 'front', fill=(255, 255, 0))
    for k, (a, box) in enumerate(SHEET_SCANS):
        im = Image.open(scan(a, 'diff')).convert('RGB').crop(box).resize((200, 200))
        x, y = 920 + (k % 3) * 205, 20 + (k // 3) * 225
        sheet.paste(im, (x, y + 16)); d.text((x, y), a + ' (scan)', fill=(255, 255, 0))
    cp = os.path.join(K.PREVIEWS, NAME + '_close.png')        # optional close-up under window light (made separately)
    if os.path.exists(cp):
        sheet.paste(Image.open(cp).convert('RGB').resize((520, 358)), (920, 700))
        d.text((925, 704), 'close-up, dim room + window light', fill=(255, 255, 0))
    sheet.save(REVIEW, quality=90)
    K.log('review', REVIEW)


if __name__ == '__main__':
    if 'sheet' in sys.argv[1:]: review(False)
    elif 'preview' in sys.argv[1:]: review()
    else: build()
