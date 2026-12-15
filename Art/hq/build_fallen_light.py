# furn_war_fallen_light: a shop's twin fluorescent batten that came down in the rocket strike. One ceiling chain still
# holds it by its upper end; the mains flex, pulled taut to its ceiling outlet, holds the middle over, so the batten
# hangs steeply (about 24 degrees off vertical) instead of plumb. The second chain snapped: three links still dangle from
# the lower eye. The fixing tore a chunk of ceiling plaster loose that now hangs tilted on its bolts.
#
# Round 2 (STYLE.md): starts from Poly Haven's scanned `mounted_fluorescent_lights` (its open twin-tube batten, with the
# scan's own diff / normal), scaled 1.27 to a 4 ft (1.16 m) fitting and damaged: kinked, twisted and dented housing (real
# geometry), the lower end cover gone with the sides splayed and a corner peeled, one tube broken to jagged stubs at both
# holders, the other slipped in its holder, wires out of the open end. The albedo is rebaked into a unique UV layout and
# composited with ambientCG Rust007 where the enamel chipped (mask from the geometry: profile corners, dent rims, torn end,
# broken up by 3D noise), crevice grime from a Cycles AO bake and blast dust by world-up normal (grain from the
# ceiling_interior scan). Chain / plate / hook / eyes: ambientCG Rust004. Plaster: Poly Haven ceiling_interior (painted
# face, lifted to cream) and damaged_plaster (fracture, brick-free window). Wires: grain from Poly Haven
# modular_electric_cables. No emissive. Top (z = 1.6) = the ceiling plane; the lowest wire tip is at z = 0.
#
# Run: /home/claude/bvenv/bin/python Art/hq/build_fallen_light.py            (build + bake + export)
#      /home/claude/bvenv/bin/python Art/hq/build_fallen_light.py preview    (previews + review sheet, separate run)
import os, sys, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import numpy as np
from PIL import Image
import bpy, bmesh
from mathutils import Matrix, Vector

NAME = 'furn_war_fallen_light'
TEXREL = 'Art/hq_textures/fallen_light/'
TEX = os.path.join(K.ROOT, TEXREL)
os.makedirs(TEX, exist_ok=True)
CC0 = '/home/claude/cc0/assets/'
SCAN = CC0 + 'mounted_fluorescent_lights/2k/'
CEIL = 1.6
S = 1.27                       # scan batten 0.91 m -> 1.16 m (a 4 ft twin T5 fitting)
BAKE = 2048


# ======================================================================== small helpers

class B:
    """Mesh with shared vertices and per-corner UVs (smooth surfaces need welded vertices)."""
    def __init__(self): self.v, self.f = [], []

    def vert(self, p, M=None):
        p = Vector(p)
        if M is not None: p = M @ p
        self.v.append(tuple(p)); return len(self.v) - 1

    def face(self, idx, uvs, mat, smooth=True): self.f.append((tuple(idx), list(uvs), mat, smooth))

    def build(self, name, sharp=35):
        keys = list(dict.fromkeys(f[2] for f in self.f))
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], [f[0] for f in self.f])
        uvl = me.uv_layers.new(name='UVMap')
        for p, f in zip(me.polygons, self.f):
            for k, li in enumerate(p.loop_indices): uvl.data[li].uv = f[1][k]
        for k in keys: me.materials.append(K._mats[k])
        me.polygons.foreach_set('material_index', [keys.index(f[2]) for f in self.f])
        me.polygons.foreach_set('use_smooth', [f[3] for f in self.f])
        me.validate(); me.update()
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
        if sharp:
            try: me.set_sharp_from_angle(angle=math.radians(sharp))
            except Exception: pass
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        return ob


def frames(P, closed=False):
    P = [Vector(p) for p in P]; n = len(P)
    Tn = []
    for i in range(n):
        t = (P[(i + 1) % n] - P[(i - 1) % n]) if closed else (P[min(i + 1, n - 1)] - P[max(i - 1, 0)])
        Tn.append(t.normalized())
    ref = Vector((0, 0, 1)) if abs(Tn[0].z) < 0.9 else Vector((1, 0, 0))
    N = [(ref - Tn[0] * ref.dot(Tn[0])).normalized()]
    for i in range(1, n):
        v = N[-1] - Tn[i] * N[-1].dot(Tn[i]); N.append(v.normalized() if v.length > 1e-9 else N[-1])
    return P, Tn, N, [t.cross(nn) for t, nn in zip(Tn, N)]


def sweep(b, P, r, sides, mat, uband=(0, 1), vscale=0.1, closed=False, caps=True, voff=0.0):
    """Tube of radius r (number or per-point list) along polyline P. UV: u across uband (around), v = length / vscale."""
    P, Tn, N, Bn = frames(P, closed)
    n = len(P)
    rr = r if isinstance(r, (list, tuple)) else [r] * n
    rings, lens, s = [], [0.0], 0.0
    for i in range(1, n): s += (P[i] - P[i - 1]).length; lens.append(s)
    for i in range(n):
        rings.append([b.vert(P[i] + (N[i] * math.cos(2 * math.pi * j / sides) + Bn[i] * math.sin(2 * math.pi * j / sides)) * rr[i])
                      for j in range(sides)])
    u0, u1 = uband
    for i in range(n if closed else n - 1):
        i2 = (i + 1) % n
        va = voff + lens[i] / vscale
        vb = voff + (lens[i2] if i2 else s + (P[0] - P[-1]).length) / vscale
        for j in range(sides):
            j2 = (j + 1) % sides
            ua, ub = u0 + (u1 - u0) * j / sides, u0 + (u1 - u0) * (j + 1) / sides
            b.face([rings[i][j], rings[i][j2], rings[i2][j2], rings[i2][j]], [(ua, va), (ub, va), (ub, vb), (ua, vb)], mat)
    if caps and not closed:
        uc = (u0 + u1) / 2
        for ring, rev, vv in ((rings[0], True, voff), (rings[-1], False, voff + s / vscale)):
            idx = list(reversed(ring)) if rev else ring
            b.face(idx, [(uc + (u1 - u0) * 0.4 * math.cos(2 * math.pi * k / sides), vv + 0.01 * math.sin(2 * math.pi * k / sides))
                         for k in range(sides)], mat, False)
    return rings


def spline(ctrl, per_m=60, min_n=4):
    C = [Vector(c) for c in ctrl]
    C = [C[0] * 2 - C[1]] + C + [C[-1] * 2 - C[-2]]
    out = []
    for i in range(1, len(C) - 2):
        p0, p1, p2, p3 = C[i - 1], C[i], C[i + 1], C[i + 2]
        k = max(min_n, int((p2 - p1).length * per_m))
        for j in range(k):
            t = j / k
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(C[-2])
    return out


def smoothstep(a, b, x):
    if isinstance(x, np.ndarray):
        t = np.clip((x - a) / (b - a), 0, 1)
    else:
        t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def vnoise(p, seed=0):
    """Smooth 3D wobble for geometry only (never a visible surface)."""
    x, y, z = p
    s = 0.0
    for k, (f, a) in enumerate(((23.0, 1.0), (51.0, 0.5), (113.0, 0.25))):
        ph = seed * 1.7 + k * 2.3
        s += a * math.sin(x * f + ph) * math.sin(y * f * 1.3 + ph * 1.9 + z * f * 0.7) * math.cos(z * f * 1.1 - x * f * 0.4 + ph * 0.6)
    return s / 1.75


def srgb(lin):
    lin = np.clip(lin, 0, None)
    return np.where(lin <= 0.0031308, lin * 12.92, 1.055 * np.power(lin, 1 / 2.4) - 0.055)


def boxblur(a, r):
    """Edge-clamped box blur along both axes (cumsum); three passes approximate a Gaussian."""
    r = max(1, int(r))
    for ax in (0, 1):
        pad = [(0, 0)] * a.ndim; pad[ax] = (r + 1, r)
        c = np.cumsum(np.pad(a, pad, mode='edge'), axis=ax)
        hi = np.take(c, range(2 * r + 1, c.shape[ax]), axis=ax)
        lo = np.take(c, range(0, c.shape[ax] - 2 * r - 1), axis=ax)
        a = (hi - lo) / (2 * r + 1)
    return a


def gblur(a, r):
    for _ in range(3): a = boxblur(a, max(1, round(r * 0.58)))
    return a


def load_rgb(p, size=None):
    im = Image.open(p).convert('RGB')
    if size: im = im.resize(size, Image.LANCZOS)
    return np.asarray(im, dtype=np.float32) / 255.0


def save_jpg(a, name, q=92):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(TEX, name), quality=q)
    return TEXREL + name


# ======================================================================== scan-based textures for the small materials

WSTRIP = {k: i for i, k in enumerate(['brown', 'blue', 'gy', 'black', 'white', 'copper', 'grey'])}


def wband(k):
    n = len(WSTRIP); w = 1.0 / n
    return (WSTRIP[k] * w + w * 0.08, WSTRIP[k] * w + w * 0.92)


def tex_wire():
    """1024 x 256 strips (u) of conductor / sheath colours carrying the cable scan's grain (modular_electric_cables)."""
    cab = load_rgb(CC0 + 'modular_electric_cables/1k/textures/modular_electric_cables_diff_1k.jpg')
    H, W = cab.shape[:2]
    reg = cab[int((1 - 0.61) * H):int((1 - 0.48) * H), int(0.33 * W):int(0.37 * W)]   # the scan's cable_10cm sheath
    lum = reg.mean(axis=2); lum = lum / lum.mean()
    strips = [(0.30, 0.16, 0.08), (0.08, 0.18, 0.42), 'gy', (0.10, 0.10, 0.10), (0.78, 0.77, 0.73), (0.62, 0.34, 0.20), (0.58, 0.56, 0.52)]
    SW, SH = 1024 // len(strips) + 1, 256
    tile = np.asarray(Image.fromarray((np.clip(lum / 2, 0, 1) * 255).astype(np.uint8)).resize((SW, SH), Image.LANCZOS), np.float32) / 255 * 2
    cols = []
    for c in strips:
        if c == 'gy':
            uu = np.arange(SW)[None, :] / SW
            base = np.broadcast_to(np.where(((uu * 2) % 1 < 0.5)[..., None], np.array([0.60, 0.53, 0.10]), np.array([0.12, 0.34, 0.13])), (SH, SW, 3))
        else:
            base = np.broadcast_to(np.array(c), (SH, SW, 3))
        cols.append(base * (0.75 + 0.25 * tile[..., None]))
    img = np.concatenate(cols, axis=1)[:, :1024]
    lum_ = img.mean(axis=2, keepdims=True)
    img = (img * 0.75 + lum_ * 0.25) * 0.70 + np.array([0.56, 0.54, 0.50]) * 0.30     # blast dust film, colours dulled
    return save_jpg(img, 'wire.jpg')


def tex_ceiling():
    """Painted ceiling face: ceiling_interior scan, colour lifted to the block's cream ceiling paint."""
    a = load_rgb(CC0 + 'ceiling_interior/1k/ceiling_interior_diff_1k.jpg')
    lum = a.mean(axis=2, keepdims=True)
    out = np.array([0.80, 0.77, 0.69]) * (lum / lum.mean()) ** 0.8 * 0.92 + (a - lum) * 0.25
    return save_jpg(out, 'ceiling.jpg'), CC0 + 'ceiling_interior/1k/ceiling_interior_nor_gl_1k.jpg'


def tex_rust():
    """Rust004 scan dulled and darkened (old plated chain / plate gone brown, not fresh orange), with a dust film."""
    a = load_rgb(CC0 + 'Rust004/1K-JPG/Rust004_1K-JPG_Color.jpg', (512, 512))
    lum = a.mean(axis=2, keepdims=True)
    out = (a * 0.65 + lum * 0.35) * 0.72
    out = out * 0.85 + np.array([0.52, 0.50, 0.46]) * 0.15
    return save_jpg(out, 'rust.jpg', 90)


def tex_fracture():
    """damaged_plaster scan with its brick-pink pulled to the grey-beige of gypsum plaster (keeps the scan's detail)."""
    a = load_rgb(CC0 + 'damaged_plaster/1k/damaged_plaster_diff_1k.jpg')
    lum = a.mean(axis=2, keepdims=True)
    out = np.array([0.70, 0.67, 0.61]) * (lum / lum.mean()) ** 0.9 + (a - lum) * 0.15
    return save_jpg(out, 'fracture.jpg')


def plaster_window():
    """The brick-free square of damaged_plaster (least red / dark) as a UV window (u0, v0, size)."""
    a = load_rgb(CC0 + 'damaged_plaster/1k/damaged_plaster_diff_1k.jpg', (256, 256))
    brick = np.clip((a[..., 0] - a[..., 2]) - 0.13, 0, 1) * 4 + (a.mean(axis=2) < 0.45)
    best, bw = None, 64
    for y in range(0, 256 - bw, 8):
        for x in range(0, 256 - bw, 8):
            s = brick[y:y + bw, x:x + bw].mean()
            if best is None or s < best[0]: best = (s, x, y)
    _, x, y = best
    return (x / 256, 1 - (y + bw) / 256, bw / 256)


BUILD = not (len(sys.argv) > 1 and sys.argv[-1] == 'preview')

# ======================================================================== build
if BUILD:
    K.start()
    sc = bpy.context.scene
    K.material('rust', alb=tex_rust(), nrm=CC0 + 'Rust004/1K-JPG/Rust004_1K-JPG_NormalGL.jpg', rough=0.75, metal=0.2)
    K.material('wire', alb=tex_wire(), rough=0.5)
    cj, cn = tex_ceiling()
    K.material('ceiling', alb=cj, nrm=cn, rough=0.9)
    K.material('plbreak', alb=tex_fracture(), nrm=CC0 + 'damaged_plaster/1k/damaged_plaster_nor_gl_1k.jpg', rough=0.95)
    PW = plaster_window()

    # ==================================================================== 1. the scanned batten, scaled and sorted

    bpy.ops.import_scene.gltf(filepath=SCAN + 'mounted_fluorescent_lights_2k.gltf')
    src = bpy.data.objects['mounted_fluorescent_lights_b']          # the open twin-tube batten of the set
    for o in list(bpy.context.scene.objects):
        if o is not src: bpy.data.objects.remove(o, do_unlink=True)
    SCAN_MAT = src.data.materials[0]
    GLASS_MAT = src.data.materials[1]
    gi = 1
    bm = bmesh.new(); bm.from_mesh(src.data)
    bmesh.ops.scale(bm, vec=(S, S, S), verts=bm.verts)
    cat = bm.faces.layers.int.new('cat')        # 0 housing sheet, 1 holder, 2 tube A, 3 tube B glass, 4 end box, 5 B caps
    bm.faces.ensure_lookup_table()

    seen = set(); comps = []
    for f in bm.faces:
        if f.index in seen: continue
        st = [f]; comp = []; seen.add(f.index)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen: seen.add(h.index); st.append(h)
        comps.append(comp)
    glass_y = []
    for comp in comps:
        vs = {v for g in comp for v in g.verts}
        xs = [v.co.x for v in vs]; ys = [v.co.y for v in vs]; zs = [v.co.z for v in vs]
        isg = comp[0].material_index == gi
        span = max(xs) - min(xs); cy = (min(ys) + max(ys)) / 2; cx = (min(xs) + max(xs)) / 2
        if isg: c = 2 if cy > 0 else 3
        elif span > 0.25: c = 0
        elif min(zs) > -0.0125 * S and max(ys) - min(ys) > 0.035 * S: c = 4
        elif max(zs) < -0.0195 * S and min(zs) > -0.0345 * S and abs(cx) > 0.448 * S: c = 2 if cy > 0 else 5
        else: c = 1
        for g in comp: g[cat] = c
        if isg: glass_y.append(cy)
    TY = max(glass_y)
    gl = [v.co for f in bm.faces if f[cat] == 2 and f.material_index == gi for v in f.verts]
    TZ = (min(p.z for p in gl) + max(p.z for p in gl)) / 2
    GX = max(p.x for p in gl)                              # glass end (inside the caps)
    HX = max(v.co.x for v in bm.verts)                     # half length
    HZ = min(v.co.z for f in bm.faces if f[cat] == 0 for v in f.verts)
    HW = max(abs(v.co.y) for f in bm.faces if f[cat] == 0 for v in f.verts)
    ZC = HZ / 2
    K.log(f'scan batten: half length {HX:.3f}, half width {HW:.4f}, depth {-HZ:.4f}, tubes y +-{TY:.4f} z {TZ:.4f}, glass to {GX:.3f}')

    # the lower end's cover box was blown off
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[cat] == 4 and f.calc_center_median().x > 0], context='FACES')

    # tube B: only jagged stubs left at both holders
    STUB = {-1: 0.072, 1: 0.034}

    def gl_geom(c):
        fs = [f for f in bm.faces if f[cat] == c]
        return list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
    for sgn in (-1, 1):
        xs_ = sgn * (GX - STUB[sgn])
        bmesh.ops.bisect_plane(bm, geom=gl_geom(3), dist=1e-6, plane_co=(xs_, 0, 0), plane_no=(1, 0, 0))
        bmesh.ops.bisect_plane(bm, geom=gl_geom(3), dist=1e-6, plane_co=(xs_ + sgn * 0.016, 0, 0), plane_no=(1, 0, 0))
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[cat] == 3 and
                               abs(f.calc_center_median().x) < GX - STUB[1 if f.calc_center_median().x > 0 else -1]], context='FACES')
    r_ = np.random.default_rng(5)
    for sgn in (-1, 1):
        xs_ = sgn * (GX - STUB[sgn])
        key = lambda v: math.atan2(v.co.z - TZ, v.co.y + TY)
        ring = sorted({v for f in bm.faces if f[cat] == 3 for v in f.verts if abs(v.co.x - xs_) < 1e-5}, key=key)
        mid = sorted({v for f in bm.faces if f[cat] == 3 for v in f.verts if abs(v.co.x - (xs_ + sgn * 0.016)) < 1e-5}, key=key)
        n = len(ring)
        depth = r_.uniform(0.0, 1.0, n) ** 1.6 * (0.030 if sgn < 0 else 0.016)
        depth[::3] *= 0.35
        depth[r_.integers(0, n, 2)] = 0.0                  # a couple of long shards
        for v, d in zip(ring, depth): v.co.x += sgn * d
        for v, d in zip(mid, depth[:len(mid)]): v.co.x += sgn * max(0.0, d - 0.010)
        K.log(f'tube B stub {sgn}: ring {n} verts, mid {len(mid)}')

    # dense cuts through the housing sheet so it can bend and dent
    for x in np.arange(-HX + 0.006, HX - 0.004, 0.0085):
        bmesh.ops.bisect_plane(bm, geom=gl_geom(0), dist=1e-6, plane_co=(float(x), 0, 0), plane_no=(1, 0, 0))
    for y in (-0.018, -0.009, 0.0, 0.009, 0.018):
        bmesh.ops.bisect_plane(bm, geom=gl_geom(0), dist=1e-6, plane_co=(0, y, 0), plane_no=(0, 1, 0))
    for z in (HZ * 0.33, HZ * 0.66):
        bmesh.ops.bisect_plane(bm, geom=gl_geom(0), dist=1e-6, plane_co=(0, 0, z), plane_no=(0, 0, 1))

    def part_obj(name, cats):
        b2 = bm.copy()
        cl = b2.faces.layers.int['cat']
        bmesh.ops.delete(b2, geom=[f for f in b2.faces if f[cl] not in cats], context='FACES')
        me = bpy.data.meshes.new(name); b2.to_mesh(me); b2.free()
        me.materials.clear(); me.materials.append(SCAN_MAT); me.materials.append(GLASS_MAT)
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        return ob
    o_sheet = part_obj('sheet', (0, 4))
    o_hold = part_obj('holders', (1, 5))
    o_ta = part_obj('tubeA', (2,))
    o_tb = part_obj('tubeB', (3,))
    bm.free()
    bpy.data.objects.remove(src, do_unlink=True)
    for o in (o_sheet, o_tb):                            # sheet steel / glass wall thickness (the engine culls back faces)
        md = o.modifiers.new('solid', 'SOLIDIFY'); md.thickness = 0.0007; md.offset = 0.0; md.use_even_offset = True
    K.apply_all([o_sheet, o_tb])

    # ==================================================================== 2. damage: kink, twist, dents, torn end

    XK, KW = 0.115, 0.06                    # the kink where it struck the counter edge on the way down
    THY, THZ = math.radians(9.0), math.radians(-5.0)
    TWIST = math.radians(3.5)
    DENTS = [((-0.21, 0.004, 0.0), 0.034, 0.0055),
             ((0.06, HW, ZC), 0.030, 0.0065),
             ((XK + 0.01, -HW, 0.0), 0.026, 0.0075),     # crushed corner at the kink
             ((0.38, 0.010, 0.0), 0.050, 0.0045),
             ((0.47, -HW, HZ * 0.7), 0.030, 0.0080),
             ((-0.47, HW, 0.0), 0.020, 0.0040),
             ((0.25, -0.006, HZ), 0.040, 0.0035)]

    def n_out(p):
        if abs(p.y) > HW - 0.0012: return Vector((0, math.copysign(1, p.y), 0))
        return Vector((0, 0, 1)) if p.z > ZC else Vector((0, 0, -1))

    def dent_amt(p):
        return sum(dep * math.exp(-2.2 * (Vector(p) - Vector(c)).length_squared / (r * r)) for c, r, dep in DENTS)

    def bend(p):
        x, y, z = p
        a = TWIST * (x / HX)
        y, z = y * math.cos(a) - (z - ZC) * math.sin(a), y * math.sin(a) + (z - ZC) * math.cos(a) + ZC
        f = smoothstep(XK - KW / 2, XK + KW / 2, x)
        R = Matrix.Rotation(f * THZ, 3, 'Z') @ Matrix.Rotation(f * THY, 3, 'Y')
        piv = Vector((XK, 0, ZC))
        return piv + R @ (Vector((x, y, z)) - piv)

    def torn_end(p):
        x, y, z = p
        t = smoothstep(HX - 0.10, HX, x)
        if t <= 0: return Vector(p)
        side = min(1.0, abs(y) / HW) ** 2
        y = y * (1 + 0.30 * t * t * side) + (0.004 * t * vnoise((x, y, z), 3) if abs(y) > HW - 0.002 else 0)
        if y < -0.006 and z > ZC:                    # the -y top corner peeled outward and up
            u = t * min(1.0, (-y - 0.006) / 0.02)
            z += 0.016 * u * u
            y -= 0.006 * u * u
        return Vector((x, y, z))

    wear_sheet = []
    for v in o_sheet.data.vertices:
        p0 = v.co.copy()
        d = dent_amt(p0)
        n = n_out(p0)
        p = torn_end(p0) - n * d + n * 0.00035 * vnoise(p0, 1)
        v.co = bend(p)
        dy = HW - abs(p0.y); dz = min(abs(p0.z), abs(p0.z - HZ))
        corner = math.exp(-(min(dy, 0.02) ** 2 + min(dz, 0.02) ** 2) / 0.0035 ** 2)
        endw = smoothstep(HX - 0.06, HX, p0.x) * 0.9 + smoothstep(-HX + 0.03, -HX, p0.x) * 0.35
        wear_sheet.append((min(1.0, corner * 0.8 + endw), min(1.0, d / 0.004)))

    def set_mask(ob, vals, catv):
        a = ob.data.color_attributes.new('hqm', 'FLOAT_COLOR', 'POINT')
        for i, w in enumerate(vals): a.data[i].color = (w[0], w[1], catv, 1.0)

    set_mask(o_sheet, wear_sheet, 1.0)
    for ob in (o_hold, o_tb):
        for v in ob.data.vertices: v.co = bend(v.co.copy())
    set_mask(o_hold, [(0.0, 0.0)] * len(o_hold.data.vertices), 0.0)
    # old tubes blacken in a band just inside each cap: the R channel carries that band for the glass
    set_mask(o_tb, [(smoothstep(GX - 0.075, GX - 0.02, abs(v.co.x)), 0.0) for v in o_tb.data.vertices], 0.5)
    # tube A stays straight (glass doesn't bend): moved rigidly onto its displaced holders; its lower end slipped 5 mm
    a0, a1 = Vector((-GX, TY, TZ)), Vector((GX, TY, TZ))
    p0, p1 = bend(a0), bend(a1) + Vector((0, 0.0, -0.005))
    q = (a1 - a0).rotation_difference(p1 - p0)
    mid0, mid1 = (a0 + a1) / 2, (p0 + p1) / 2
    ends_a = [(smoothstep(GX - 0.075, GX - 0.02, abs(v.co.x)), 0.0) for v in o_ta.data.vertices]
    for v in o_ta.data.vertices: v.co = mid1 + q @ (v.co - mid0)
    set_mask(o_ta, ends_a, 0.5)

    # ==================================================================== 3. pose: steep hang

    D = Vector((0.80, 0.14, -0.58)).normalized()          # batten axis, top end -> bottom end
    Nf = (Vector((0.0, 1.0, 0.6)) - D * Vector((0.0, 1.0, 0.6)).dot(D)).normalized()   # mounting face normal (local +z)
    Yl = Nf.cross(D)
    ROT = Matrix((D, Yl, Nf)).transposed().to_4x4()        # columns: local x, y, z
    EYE_TOP = Vector((-HX + 0.075, 0.0, 0.0))            # chain eye on the mounting face (local)
    EYE_BOT = Vector((HX - 0.075, 0.0, 0.0))             # the eye whose chain snapped
    EYE_H, EYE_R = 0.0115, 0.0072
    GLAND = Vector((-0.12, -0.012, 0.0))                 # flex entry knockout
    fitting = [o_sheet, o_hold, o_ta, o_tb]
    POSE = ROT.copy()

    def L2W(p): return POSE @ Vector(p)

    # ==================================================================== 4. wires out of the open end

    wb = B()

    def wire(ctrl, colour, r=0.0014, sides=6, bare=0.008):
        P = spline(ctrl, 260)
        s = 0.0; cut = len(P) - 1
        for i in range(len(P) - 1, 0, -1):
            s += (P[i] - P[i - 1]).length
            if s >= bare: cut = i; break
        sweep(wb, P[:cut + 1], r, sides, 'wire', uband=wband(colour), vscale=0.06)
        sweep(wb, P[cut:], r * 0.55, 5, 'wire', uband=wband('copper'), vscale=0.03)

    WIRE_SPEC = [('brown', 0.010, -0.0045, 0.20), ('blue', -0.008, -0.0060, 0.15), ('gy', 0.001, -0.0035, 0.24),
                 ('black', 0.014, -0.0090, 0.11), ('white', -0.013, -0.0085, 0.13)]
    WIRES = []
    for k, (colr, yy, zz, length) in enumerate(WIRE_SPEC):
        r_ = np.random.default_rng(40 + k)
        loc = [Vector((HX - 0.11, yy * 0.6, zz)), Vector((HX - 0.05, yy * 0.8, zz)), Vector((HX - 0.005, yy, zz))]
        loc = [bend(torn_end(p)) for p in loc]
        e = loc[-1]
        loc.append(e + Vector((0.018, r_.uniform(-0.004, 0.004), r_.uniform(-0.003, 0.003))))
        WIRES.append((colr, loc, length, r_.uniform(0, 6.28), 0.0011 if colr in ('black', 'white') else 0.0015))

    def wire_world(pts_local, length, ph):
        P = [L2W(p) for p in pts_local]
        e = P[-1]
        out = list(P)
        for t in np.linspace(0.2, 1.0, 5):
            out.append(e + Vector((0.012 * t + 0.010 * math.sin(ph + t * 5.0) * t, 0.008 * math.cos(ph + t * 4.0) * t, -length * t)))
        return out

    # ==================================================================== 5. lowest point -> z = 0

    zmin = 1e9
    for o in fitting:
        for v in o.data.vertices: zmin = min(zmin, (POSE @ v.co).z)
    for colr, pts, length, ph, r in WIRES:
        for p in spline(wire_world(pts, length, ph), 260): zmin = min(zmin, p.z - r)
    POSE = ROT.copy(); POSE.translation = Vector((0, 0, -zmin))
    for o in fitting: o.data.transform(POSE); o.data.update()
    for colr, pts, length, ph, r in WIRES: wire(wire_world(pts, length, ph), colr, r=r)

    # ==================================================================== 6. plaster chunk + fixing, chain, flex

    def ring_top(e): return L2W(e + Vector((0, 0, EYE_H))) - D * EYE_R       # upper inside of a batten eye
    def ring_low(e): return L2W(e + Vector((0, 0, EYE_H))) + D * EYE_R
    attach_w = ring_top(EYE_TOP)
    CDIR = Vector((-0.17, 0.03, 1.0)).normalized()       # the chain leans: the flex pulls the batten's middle to +x
    PL_T = 0.034
    TILT = math.radians(7.0)

    def plaster_chunk(R, thick, seed, nseg=36):
        r_ = np.random.default_rng(seed)
        b = B()
        ang = np.linspace(0, 2 * math.pi, nseg, endpoint=False)
        ph = r_.uniform(0, 6.3, 4)
        rad = R * (1 + 0.26 * np.sin(2 * ang + ph[0]) + 0.15 * np.sin(3 * ang + ph[1]) + 0.09 * np.sin(5 * ang + ph[2]) + 0.05 * np.sin(9 * ang + ph[3]))
        rad *= 1 + r_.uniform(-0.09, 0.09, nseg)
        lay = [(1.00, 0.0), (0.97, -thick * 0.3), (0.93, -thick * 0.62), (0.90, -thick)]
        u0, v0, ws = PW
        rings = []
        for li, (f, z) in enumerate(lay):
            jit = r_.uniform(-1, 1, nseg)
            ids = []
            for i in range(nseg):
                rr = rad[i] * (f + (0.035 * jit[i] if 0 < li < 3 else 0))
                zz = z + (r_.uniform(-0.005, 0.005) if 0 < li < 3 else 0) + (r_.uniform(-0.0015, 0.001) if li == 3 else 0)
                ids.append(b.vert((rr * math.cos(ang[i]), rr * math.sin(ang[i]), zz)))
            rings.append(ids)
        cum = [0.0]
        for i in range(1, nseg + 1):
            cum.append(cum[-1] + (Vector(b.v[rings[0][i % nseg]]) - Vector(b.v[rings[0][i - 1]])).length)
        sc_ = ws / 0.30                                   # 0.30 m of fracture per window
        for li in range(3):
            for i in range(nseg):
                i2 = (i + 1) % nseg
                ua, ub = u0 + cum[i] * sc_, u0 + cum[i + 1] * sc_
                va, vb = v0 + ws * 0.6 + lay[li][1] * sc_ * 3, v0 + ws * 0.6 + lay[li + 1][1] * sc_ * 3
                b.face([rings[li + 1][i], rings[li + 1][i2], rings[li][i2], rings[li][i]], [(ua, vb), (ub, vb), (ub, va), (ua, va)], 'plbreak')
        def uvb(p): return (0.31 + p[0] / 0.5, 0.47 + p[1] / 0.5)
        def uvt(p): return (u0 + ws * 0.5 + p[0] * sc_, v0 + ws * 0.5 + p[1] * sc_)
        prev = rings[3]
        for f in (0.7, 0.4, 0.15):
            ids = [b.vert((rad[i] * 0.9 * f * math.cos(ang[i]), rad[i] * 0.9 * f * math.sin(ang[i]), -thick + r_.uniform(-0.0008, 0.0008))) for i in range(nseg)]
            for i in range(nseg):
                q_ = [prev[i], ids[i], ids[(i + 1) % nseg], prev[(i + 1) % nseg]]
                b.face(q_, [uvb(b.v[k]) for k in q_], 'ceiling')
            prev = ids
        c = b.vert((0, 0, -thick))
        for i in range(nseg):
            q_ = [prev[i], c, prev[(i + 1) % nseg]]
            b.face(q_, [uvb(b.v[k]) for k in q_], 'ceiling')
        ct = b.vert((0, 0, 0.0))
        for i in range(nseg):
            q_ = [rings[0][(i + 1) % nseg], ct, rings[0][i]]
            b.face(q_, [uvt(b.v[k]) for k in q_], 'plbreak')
        return b.build('plaster', sharp=40)

    chunk = plaster_chunk(0.105, PL_T, 31)
    fx = K.Mesh()
    PZ = -PL_T - 0.0012
    fx.box(-0.045, 0.045, -0.024, 0.024, PZ - 0.003, PZ, 'rust', uv=('tile', 0.25))
    for bx in (-0.032, 0.032):
        fx.cyl(0.010, PZ - 0.0055, PZ - 0.003, 'rust', seg=12, M=K.Mt(bx + 0.002, 0.003), side=(0, 0, 0.2, 0.02), bottom=(0.1, 0.1, 0.15, 0.15))
    fx.cyl(0.0055, PZ - 0.0215, PZ - 0.003, 'rust', seg=10, M=K.Mt(0, 0), side=(0, 0, 0.2, 0.1))
    fob = fx.build('fixing', bevel=0.001)
    hb = B()
    HOOK_Z = PZ - 0.031
    sweep(hb, [(0.0105 * math.sin(a), 0.0, HOOK_Z + 0.0105 * math.cos(a)) for a in np.linspace(0, 2 * math.pi, 24, endpoint=False)],
          0.0028, 8, 'rust', uband=(0, 0.05), vscale=0.15, closed=True)
    hob = hb.build('hook')
    hinge = Vector((-0.10, 0, 0))
    TM = Matrix.Translation(hinge) @ Matrix.Rotation(TILT, 4, Vector((0.25, 1, 0)).normalized()) @ Matrix.Translation(-hinge)
    for o in (chunk, fob, hob): o.data.transform(TM)
    hook_low = TM @ Vector((0, 0, HOOK_Z - 0.0105 + 0.0028))     # inside bottom of the hook ring
    ztop = max(v.co.z for o in (chunk, fob, hob) for v in o.data.vertices)
    Hz = CEIL - ztop + hook_low.z
    clen = (Hz - attach_w.z) / CDIR.z
    H = attach_w + CDIR * clen
    TR_ = Matrix.Translation(Vector((H.x - hook_low.x, H.y - hook_low.y, CEIL - ztop)))
    for o in (chunk, fob, hob): o.data.transform(TR_)
    K.log(f'chain {clen:.3f} m from {tuple(round(c, 3) for c in H)} to {tuple(round(c, 3) for c in attach_w)}')

    cb = B()
    for e in (EYE_TOP, EYE_BOT):                          # rusty eye bolts on the mounting face
        base = L2W(e)
        ring_c = L2W(e + Vector((0, 0, EYE_H)))
        pts = [ring_c + Nf * (EYE_R * math.cos(a)) + D * (EYE_R * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 18, endpoint=False)]
        sweep(cb, pts, 0.0024, 7, 'rust', uband=(0.3, 0.35), vscale=0.15, closed=True)
        sweep(cb, [base - Nf * 0.003, ring_c - Nf * EYE_R], 0.0032, 8, 'rust', uband=(0.4, 0.45), vscale=0.15)
        sweep(cb, [base, base + Nf * 0.0035], 0.0072, 6, 'rust', uband=(0.5, 0.6), vscale=0.15)

    def link(c, axis, side, hl, hw, r, open_gap=0.0, seed=0):
        pts = []
        for a in np.linspace(0, 2 * math.pi, 22, endpoint=False):
            if open_gap and abs((a + math.pi) % (2 * math.pi) - math.pi) < open_gap: continue
            off = (hl - hw) if math.cos(a) >= 0 else -(hl - hw)
            pts.append(c + axis * (off + hw * math.cos(a)) + side * (hw * math.sin(a)))
        if open_gap:                                      # torn link: the two ends spread apart
            pts = [p + side * (0.0018 * (1 if i < len(pts) / 2 else -1)) * (abs(i - len(pts) / 2) / (len(pts) / 2)) for i, p in enumerate(pts)]
        sweep(cb, pts, r, 7, 'rust', uband=(0.1 + 0.1 * (seed % 3), 0.15 + 0.1 * (seed % 3)), vscale=0.12, closed=not open_gap, voff=seed * 0.37)

    top_c = H
    bot_c = attach_w
    dd = bot_c - top_c; cl = dd.length; dd.normalize()
    s1 = dd.cross(Vector((0, 1, 0))).normalized(); s2 = dd.cross(s1).normalized()
    nl = max(2, int(round(cl / 0.0215)))
    step = cl / nl
    r_ = np.random.default_rng(77)
    for k in range(nl):
        c = top_c + dd * (step * (k + 0.5))
        ax = s1 if k % 2 == 0 else s2
        tw = math.radians(r_.uniform(-14, 14))
        ax = (ax * math.cos(tw) + dd.cross(ax) * math.sin(tw)).normalized()
        sz = r_.uniform(0.97, 1.04)
        rw = 0.0021 * r_.uniform(0.95, 1.05)
        link(c, dd, ax, (step + 2.6 * rw) / 2, 0.0056 * sz, rw, seed=k)
    # the snapped chain: three links hanging plumb from the lower eye, the last one torn open
    down = Vector((0, 0, -1))
    c = ring_low(EYE_BOT) + down * (0.0135 - 0.0021 * 1.3)
    for k in range(3):
        ax = Vector((1, 0, 0)) if k % 2 == 0 else Vector((0, 1, 0))
        tw = math.radians(r_.uniform(-25, 25))
        ax = (ax * math.cos(tw) + down.cross(ax) * math.sin(tw)).normalized()
        link(c, down, ax, 0.0135, 0.0056, 0.0021, open_gap=(0.6 if k == 2 else 0.0), seed=40 + k)
        c = c + down * 0.0215 + Vector((r_.uniform(-0.0015, 0.0015), r_.uniform(-0.0015, 0.0015), 0))
    chain = cb.build('chain', sharp=0)

    # mains flex: from the knockout up to where it was plastered into the ceiling. Taut (it holds the batten's middle
    # over), but old PVC flex keeps the kinks of its coil and twists: small permanent bends along it, a slack crook
    # where it leaves the batten and a short curl where it was ripped out of the plaster.
    rk = np.random.default_rng(91)
    g0 = L2W(GLAND)
    FDIR = Vector((0.86, 0.10, 1.0)).normalized()
    fl = (CEIL - g0.z) / FDIR.z
    side_ = FDIR.cross(Vector((0, 1, 0))).normalized(); side2 = FDIR.cross(side_).normalized()
    fpts = [L2W(GLAND - Vector((0, 0, 0.004))), g0 + Nf * 0.012, g0 + Nf * 0.026 + D * 0.012 + FDIR * 0.02]
    for t in np.linspace(0.06, 0.97, 16):
        p = g0 + Nf * 0.012 + FDIR * (fl * t)
        p.z -= 0.022 * math.sin(math.pi * t)
        k_ = math.sin(t * 37.0 + 1.3) * 0.5 + math.sin(t * 83.0 + 0.4) * 0.3
        p += side_ * (0.006 * k_) + side2 * (0.005 * math.sin(t * 51.0 + 2.0))
        fpts.append(p)
    FTOP = g0 + FDIR * fl
    FTOP.z = CEIL
    fpts += [FTOP + Vector((-0.010, 0.006, -0.022)), FTOP + Vector((0.004, 0.009, -0.008)), FTOP + Vector((0.0, 0.0, -0.002))]
    sweep(wb, spline(fpts, 140), 0.0034, 8, 'wire', uband=wband('white'), vscale=0.08)
    sweep(wb, [L2W(GLAND - Vector((0, 0, 0.002))), L2W(GLAND + Vector((0, 0, 0.004)))], 0.0058, 10, 'wire', uband=wband('black'), vscale=0.05)

    # the through-feed to the next fitting: a round grey flex out of the torn end, slack, sagging in a loop below the
    # end and climbing back up to the ceiling where it was clipped
    e0 = L2W(bend(torn_end(Vector((HX - 0.12, 0.007, -0.007)))))
    e1 = L2W(bend(torn_end(Vector((HX + 0.004, 0.009, -0.008)))))
    CT = e1 + Vector((0.20, 0.07, 0.0)); CT.z = CEIL
    tp = [e0, e1, e1 + D * 0.03]
    st = e1 + D * 0.03
    for t in np.linspace(0.05, 1.0, 22):
        u = t ** 1.8
        p = st.lerp(CT, u)
        p.z -= 0.20 * math.sin(math.pi * t) ** 1.5 * (1 - t)
        p += side_ * (0.004 * math.sin(t * 29.0 + 0.7))
        tp.append(p)
    tp[-1] = CT + Vector((0, 0, -0.002))
    tp.insert(-1, CT + Vector((0.006, -0.004, -0.02)))
    sweep(wb, spline(tp, 140), 0.0039, 8, 'wire', uband=wband('grey'), vscale=0.08)
    zl = min(p.z for p in spline(tp, 140))
    K.log(f'through-feed lowest z {zl:.3f}')

    # where both cables went into the ceiling plaster: small broken patches around the holes
    patches = []
    for k_, (cpos, R_, th_) in enumerate(((FTOP, 0.034, 0.011), (CT, 0.028, 0.009))):
        pc = plaster_chunk(R_, th_, 60 + k_, nseg=22)
        pc.data.transform(Matrix.Translation(Vector((cpos.x, cpos.y, CEIL - R_ * 0.09))) @ Matrix.Rotation(math.radians(4 + 3 * k_), 4, Vector((1, 0.4, 0)).normalized()))
        patches.append(pc)
    wires = wb.build('wires', sharp=0)

    # ==================================================================== 7. bake the batten's own texture

    bpy.ops.object.select_all(action='DESELECT')
    for o in fitting: o.select_set(True)
    bpy.context.view_layer.objects.active = o_sheet
    bpy.ops.object.join()
    fit = bpy.context.active_object; fit.name = 'fitting'
    me = fit.data
    orig_uv = me.uv_layers[0].name
    uvb_ = me.uv_layers.new(name='bake')
    me.uv_layers.active = uvb_
    uvb_.active_render = True
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.002, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    sc.render.bake.margin = 6
    sc.render.bake.target = 'IMAGE_TEXTURES'
    sc.render.bake.use_clear = True
    w = bpy.data.worlds.new('bw'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (1, 1, 1, 1)

    def img_node(nt, path, noncolor=False, uv=None, box=None):
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(path, check_existing=True)
        if noncolor: t.image.colorspace_settings.name = 'Non-Color'
        if uv:
            u = nt.nodes.new('ShaderNodeUVMap'); u.uv_map = uv; nt.links.new(u.outputs['UV'], t.inputs['Vector'])
        if box:
            tc = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping')
            mp.inputs['Scale'].default_value = (box, box, box)
            nt.links.new(tc.outputs['Object'], mp.inputs['Vector']); nt.links.new(mp.outputs['Vector'], t.inputs['Vector'])
            t.projection = 'BOX'; t.projection_blend = 0.25
        return t

    def emit(nt, out, sock):
        e = nt.nodes.new('ShaderNodeEmission'); nt.links.new(sock, e.inputs['Color'])
        nt.links.new(e.outputs['Emission'], out.inputs['Surface'])

    def b_alb(nt, out): emit(nt, out, img_node(nt, SCAN + 'textures/mounted_fluorescent_lights_diff_2k.jpg', uv=orig_uv).outputs['Color'])

    def b_nrm(nt, out):
        bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
        t = img_node(nt, SCAN + 'textures/mounted_fluorescent_lights_nor_gl_2k.jpg', noncolor=True, uv=orig_uv)
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = orig_uv
        nt.links.new(t.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], bs.inputs['Normal'])
        nt.links.new(bs.outputs['BSDF'], out.inputs['Surface'])

    def b_rust(nt, out): emit(nt, out, img_node(nt, CC0 + 'Rust007/1K-JPG/Rust007_1K-JPG_Color.jpg', box=2.2).outputs['Color'])

    def b_rustn(nt, out):
        bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
        t = img_node(nt, CC0 + 'Rust007/1K-JPG/Rust007_1K-JPG_Displacement.jpg', noncolor=True, box=2.2)
        bp = nt.nodes.new('ShaderNodeBump'); bp.inputs['Distance'].default_value = 0.0012; bp.inputs['Strength'].default_value = 1.0
        nt.links.new(t.outputs['Color'], bp.inputs['Height']); nt.links.new(bp.outputs['Normal'], bs.inputs['Normal'])
        nt.links.new(bs.outputs['BSDF'], out.inputs['Surface'])

    PM = CC0 + 'PaintedMetal012/1K-JPG/PaintedMetal012_1K-JPG_Color.jpg'

    def b_pm(nt, out): emit(nt, out, img_node(nt, PM, box=1.9).outputs['Color'])

    def b_dust(nt, out): emit(nt, out, img_node(nt, CC0 + 'ceiling_interior/1k/ceiling_interior_diff_1k.jpg', box=3.0).outputs['Color'])

    def b_m1(nt, out):
        ca = nt.nodes.new('ShaderNodeVertexColor'); ca.layer_name = 'hqm'
        sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(ca.outputs['Color'], sp.inputs['Color'])
        geo = nt.nodes.new('ShaderNodeNewGeometry')
        sx = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(geo.outputs['Normal'], sx.inputs['Vector'])
        mz = nt.nodes.new('ShaderNodeMath'); mz.operation = 'MULTIPLY_ADD'
        mz.inputs[1].default_value = 0.5; mz.inputs[2].default_value = 0.5
        nt.links.new(sx.outputs['Z'], mz.inputs[0])
        cc = nt.nodes.new('ShaderNodeCombineColor')
        nt.links.new(sp.outputs['Red'], cc.inputs['Red']); nt.links.new(sp.outputs['Green'], cc.inputs['Green'])
        nt.links.new(mz.outputs['Value'], cc.inputs['Blue'])
        emit(nt, out, cc.outputs['Color'])

    def b_m2(nt, out):
        tc = nt.nodes.new('ShaderNodeTexCoord')
        n1 = nt.nodes.new('ShaderNodeTexNoise'); n1.inputs['Scale'].default_value = 70.0; n1.inputs['Detail'].default_value = 8.0
        n1.inputs['Roughness'].default_value = 0.62
        n2 = nt.nodes.new('ShaderNodeTexNoise'); n2.inputs['Scale'].default_value = 11.0; n2.inputs['Detail'].default_value = 5.0
        n2.inputs['Roughness'].default_value = 0.55
        for nn in (n1, n2): nt.links.new(tc.outputs['Object'], nn.inputs['Vector'])
        ca = nt.nodes.new('ShaderNodeVertexColor'); ca.layer_name = 'hqm'
        sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(ca.outputs['Color'], sp.inputs['Color'])
        cc = nt.nodes.new('ShaderNodeCombineColor')
        nt.links.new(n1.outputs['Fac'], cc.inputs['Red']); nt.links.new(n2.outputs['Fac'], cc.inputs['Green'])
        nt.links.new(sp.outputs['Blue'], cc.inputs['Blue'])
        emit(nt, out, cc.outputs['Color'])

    def b_ao(nt, out): nt.links.new(nt.nodes.new('ShaderNodeBsdfDiffuse').outputs['BSDF'], out.inputs['Surface'])

    def run_bake(name, build, kind='EMIT', samples=1):
        m = bpy.data.materials.new(name); m.use_nodes = True
        nt = m.node_tree
        for n_ in list(nt.nodes): nt.nodes.remove(n_)
        out = nt.nodes.new('ShaderNodeOutputMaterial')
        build(nt, out)
        im = bpy.data.images.new(name, BAKE, BAKE, alpha=False, float_buffer=True)
        im.colorspace_settings.name = 'Non-Color'
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = im
        nt.nodes.active = tn; tn.select = True
        for i in range(len(me.materials)): me.materials[i] = m
        sc.cycles.samples = samples
        bpy.ops.object.select_all(action='DESELECT'); fit.select_set(True); bpy.context.view_layer.objects.active = fit
        if kind == 'NORMAL': sc.render.bake.normal_space = 'TANGENT'
        bpy.ops.object.bake(type=kind)
        a = np.empty(BAKE * BAKE * 4, np.float32); im.pixels.foreach_get(a)
        K.log('baked', name)
        return a.reshape(BAKE, BAKE, 4)[..., :3].copy()

    ALB = run_bake('fl_alb', b_alb)
    NRM = run_bake('fl_nrm', b_nrm, 'NORMAL')
    RUS = run_bake('fl_rust', b_rust)
    RUN = run_bake('fl_rustn', b_rustn, 'NORMAL')
    DUS = run_bake('fl_dust', b_dust)
    PMB = run_bake('fl_pm', b_pm)
    M1 = run_bake('fl_m1', b_m1)
    M2 = run_bake('fl_m2', b_m2)
    sc.world.light_settings.distance = 0.06
    AO = run_bake('fl_ao', b_ao, 'AO', 24)[..., 0]

    # ------------------------------------------------------------------ composite (Blender rows: bottom-up)
    albs = srgb(np.clip(ALB, 0, 1))
    wear, dent, upz = M1[..., 0], M1[..., 1], M1[..., 2] * 2 - 1
    nA, nB, catm = M2[..., 0], M2[..., 1], M2[..., 2]
    sheet = smoothstep(0.7, 0.8, catm)
    glass = smoothstep(0.3, 0.4, catm) * (1 - sheet)
    ao = np.clip(AO, 0, 1)
    endband = wear * glass                                   # blackened band inside each tube cap
    chipv = wear * 0.80 + dent * 0.85 + (nA - 0.5) * 0.9 + (nB - 0.5) * 0.45 - 0.02
    chip = smoothstep(0.60, 0.635, chipv) * sheet
    halo = np.clip(gblur(chip, 4) * 1.6 - chip, 0, 1) * sheet
    rust = srgb(np.clip(RUS, 0, 1))
    rl = rust.mean(axis=2, keepdims=True)
    rust = (rust * 0.7 + rl * 0.3) * 0.62 * (0.85 + 0.3 * (nB[..., None] - 0.5))     # dark, dull rust in the chips
    # aged enamel: the scan's white batten yellowed, then the real weathering of PaintedMetal012 (streaks, bare-steel
    # chips, rust pin-holes) multiplied in as a ratio against its own clean white
    pm = srgb(np.clip(PMB, 0, 1))
    white = np.percentile(pm.reshape(-1, 3)[::97], 96, axis=0)
    pmr = np.clip(pm / white, 0, 1.04)
    col = albs * np.array([0.92, 0.88, 0.78])
    col = col * (1 - sheet[..., None]) + col * pmr * sheet[..., None]
    col = col * (1 - halo[..., None] * 0.4) + col * np.array([0.80, 0.68, 0.52]) * halo[..., None] * 0.4   # rust bleeding under the enamel
    col = col * (1 - chip[..., None]) + rust * chip[..., None]
    col = col * (1 - glass[..., None] * 0.3) + col * np.array([0.92, 0.90, 0.84]) * glass[..., None] * 0.3   # old tubes
    eb = endband * (0.75 + 0.5 * nB)
    col = col * (1 - eb[..., None] * 0.62) + np.array([0.20, 0.18, 0.16]) * eb[..., None] * 0.62
    col = col * (0.38 + 0.62 * ao[..., None] ** 0.9)                                      # crevice grime
    dust = srgb(np.clip(DUS, 0, 1)).mean(axis=2, keepdims=True)
    dust = np.array([0.55, 0.53, 0.49]) * (dust / max(1e-4, float(dust.mean()))) ** 0.7
    up = np.clip(upz, 0, 1)
    dm = np.clip(0.22 + up ** 1.2 * (0.6 + 0.7 * nB) + (1 - ao) * 0.22, 0, 0.88)
    dm = dm * (0.72 + 0.56 * smoothstep(0.3, 0.7, nA))
    col = col * (1 - dm[..., None]) + dust * dm[..., None]
    col = np.clip(col, 0.03, 0.9)
    save_jpg(col[::-1], 'fitting.jpg', 90)
    n = NRM * 2 - 1
    rn = RUN * 2 - 1
    n = n * (1 - chip[..., None]) + rn * chip[..., None]
    gy_, gx_ = np.gradient(-gblur(chip, 1.3))
    n[..., 0] += -gx_ * 6.0; n[..., 1] += -gy_ * 6.0
    n /= np.linalg.norm(n, axis=2, keepdims=True) + 1e-6
    save_jpg((n * 0.5 + 0.5)[::-1], 'fitting_n.jpg', 92)

    K.material('fitting', alb=TEXREL + 'fitting.jpg', nrm=TEXREL + 'fitting_n.jpg', rough=0.55)
    me.materials.clear(); me.materials.append(K._mats['fitting'])
    me.polygons.foreach_set('material_index', [0] * len(me.polygons))
    me.uv_layers.remove(me.uv_layers[orig_uv])
    me.uv_layers[0].name = 'UVMap'
    for o in bpy.data.objects:
        if o.type == 'MESH':
            for a in list(o.data.color_attributes): o.data.color_attributes.remove(a)

    # ==================================================================== 8. export
    size = K.finish(NAME, [fit, chunk, fob, hob, chain, wires] + patches)
    print('SIZE', size)
    print('GLB MB', round(os.path.getsize(os.path.join(K.OUT, NAME + '.glb')) / 1e6, 2))

# ======================================================================== previews + review sheet (separate run)
else:
    from PIL import ImageDraw
    K.start()
    sc = bpy.context.scene
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    obs = [o for o in sc.objects if o.type == 'MESH']
    sc.cycles.samples = 48
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX'
    # dim interior: weak grey ambient, a window (big area light) off to the left front, a ceiling plane at the top
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.42, 0.40, 0.37, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.25
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.1; ld.energy = 260
    ld.color = (1.0, 0.96, 0.9)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = Vector((-1.6, -1.5, 1.2)); lo.rotation_euler = (Vector((0, 0, 0.8)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, CEIL + 0.0004))
    cm = K.material('roomceil', alb=TEXREL + 'ceiling.jpg', rough=0.9)
    pl = bpy.context.active_object; pl.data.materials.append(cm)
    for poly in pl.data.polygons: poly.flip()
    pl.data.uv_layers.active.data.foreach_set('uv', [c * 6 for c in [0, 0, 1, 0, 1, 1, 0, 1]])
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 800, 1000

    def mverts(key):
        out = []
        for o in obs:
            ks = [i for i, m in enumerate(o.data.materials) if m and key in m.name]
            if not ks: continue
            vi = {v for p in o.data.polygons if p.material_index in ks for v in p.vertices}
            out += [o.matrix_world @ o.data.vertices[i].co for i in vi]
        return out
    fv = mverts('fitting'); pv = mverts('plbreak') + mverts('ceiling')
    allv = [o.matrix_world @ v.co for o in obs for v in o.data.vertices]
    lowend = min(fv, key=lambda p: p.z)
    topend = max(fv, key=lambda p: p.z)
    plc = max(mverts('rust'), key=lambda p: p.z)                 # the fixing plate under the torn plaster
    mn = Vector([min(p[i] for p in allv) for i in range(3)]); mx = Vector([max(p[i] for p in allv) for i in range(3)])
    shots = {'full': ((mn + mx) / 2, Vector((0.45, -1.0, 0.05)), 1.95, 40, (800, 1000)),
             'low': (lowend + Vector((0, 0, 0.06)), Vector((0.35, -1.0, 0.35)), 0.42, 50, (1000, 800)),
             'mid': ((lowend + topend) / 2, Vector((-0.3, -1.0, 0.2)), 0.50, 50, (1000, 800)),
             'top': (plc + Vector((0, 0, -0.08)), Vector((0.2, -1.0, -0.35)), 0.55, 50, (1000, 800))}
    for k, (tgt, d, span, lens, res) in shots.items():
        sc.render.resolution_x, sc.render.resolution_y = res
        cam.data.lens = lens
        dist = span / (36.0 / lens) * 1.05
        cam.location = tgt + d.normalized() * dist
        cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(K.PREVIEWS, f'{NAME}_{k}.png')
        if os.path.exists(sc.render.filepath) and os.path.getmtime(sc.render.filepath) > os.path.getmtime(os.path.join(K.OUT, NAME + '.glb')):
            continue                                     # already rendered for this export (resumable)
        bpy.ops.render.render(write_still=True)
    P = K.PREVIEWS
    rev = os.path.join(P, 'review'); os.makedirs(rev, exist_ok=True)
    H = 1000
    full = Image.open(os.path.join(P, f'{NAME}_full.png')).convert('RGB').resize((800, H))
    cl = [Image.open(os.path.join(P, f'{NAME}_{k}.png')).convert('RGB').resize((625, 500)) for k in ('low', 'mid', 'top')]
    refs = [(SCAN.rsplit('/', 2)[0] + '/preview.png', 'scan: mounted_fluorescent_lights'),
            (SCAN + 'textures/mounted_fluorescent_lights_diff_2k.jpg', 'its diff (crop)'),
            (CC0 + 'Rust007/1K-JPG/Rust007_1K-JPG_Color.jpg', 'Rust007 (chips)'),
            (CC0 + 'Rust004/1K-JPG/Rust004_1K-JPG_Color.jpg', 'Rust004 (chain)'),
            (CC0 + 'damaged_plaster/1k/damaged_plaster_diff_1k.jpg', 'damaged_plaster'),
            (CC0 + 'ceiling_interior/1k/ceiling_interior_diff_1k.jpg', 'ceiling_interior (paint/dust)'),
            (CC0 + 'PaintedMetal012/1K-JPG/PaintedMetal012_1K-JPG_Color.jpg', 'PaintedMetal012 (enamel wear)')]
    T = 250
    tiles = []
    for p, lab in refs:
        im = Image.open(p).convert('RGB')
        if 'crop' in lab: im = im.crop((0, 0, im.width // 2, im.height // 2))
        if 'scan' in lab: im = im.crop((0, 0, im.width, im.width // 2)).resize((T * 2, T))
        else: im = im.resize((T, T))
        tiles.append((im, lab))
    Wd = 800 + 625 * 2 + 2 * T
    sheet = Image.new('RGB', (Wd, H), (30, 30, 30))
    dr = ImageDraw.Draw(sheet)
    sheet.paste(full, (0, 0)); dr.text((8, 8), 'RENDER of exported glb: full', fill=(255, 255, 0))
    pos = [(800, 0), (1425, 0), (800, 500)]
    for (x, y), im, lab in zip(pos, cl, ('lower end', 'kink / dents', 'ceiling fixing')):
        sheet.paste(im, (x, y)); dr.text((x + 8, y + 8), 'RENDER: ' + lab, fill=(255, 255, 0))
    fit = Image.open(os.path.join(TEX, 'fitting.jpg')).convert('RGB').resize((500, 500)).crop((0, 0, 500, 500))
    sheet.paste(fit.resize((625, 500)), (1425, 500)); dr.text((1433, 508), 'baked fitting albedo', fill=(255, 255, 0))
    x0 = 800 + 1250; y = 0; col = 0
    for im, lab in tiles:
        if im.width > T:
            sheet.paste(im, (x0, y)); dr.text((x0 + 6, y + 6), 'SCAN: ' + lab, fill=(0, 255, 255)); y += T; continue
        sheet.paste(im, (x0 + col * T, y)); dr.text((x0 + col * T + 6, y + 6), 'SCAN: ' + lab, fill=(0, 255, 255))
        col += 1
        if col == 2: col = 0; y += T
    sheet.save(os.path.join(rev, f'{NAME}_vs_ref.jpg'), quality=88)
    K.log('review', os.path.join(rev, f'{NAME}_vs_ref.jpg'))
