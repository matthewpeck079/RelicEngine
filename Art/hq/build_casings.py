# furn_war_casings (round 2): the spot someone fired from. ~34 spent 7.62x39 cases (mostly green-lacquered steel, some
# brass, a few grey polymer-coated) clumped where they fell to the right of the shooter, with stragglers that rolled
# away; lying on their sides at random angles, several dented at the neck, crimped, bent or stepped on; concrete chips and
# grit among them, all in a grey dust decal. 0.9 x 0.7 m, under 3 cm high. Follows Art/hq/STYLE.md, round 2:
#  - every surface is composited from CC0 photo scans (ambientCG Metal015 steel, Metal042B / Metal048C brass, Metal046B
#    dark steel for soot streaks; Poly Haven concrete_debris, dirt_floor); procedural noise is only a mask between scans.
#  - the cases are dropped with Bullet rigid bodies, so they settle on, against and across each other and the grit.
#  - lacquer wear, soot, dust and AO are driven per texel by baked geometry data (world normal, AO, height).
# Build:    /home/claude/bvenv/bin/python Art/hq/build_casings.py
# Previews: /home/claude/bvenv/bin/python Art/hq/build_casings.py preview     (separate run; also the review sheet)
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import hq_kit as K
import bpy, bmesh, math, random
import numpy as np
from PIL import Image, ImageFilter, ImageDraw
from mathutils import Matrix, Vector, noise as mnoise

NAME = 'furn_war_casings'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'casings')
REVIEW = os.path.join(K.PREVIEWS, 'review')
CC0 = '/home/claude/cc0/assets'
W_X, W_Y = 0.90, 0.70           # footprint (the dust decal)
DECAL_Z = 0.0008
SINK = 0.0004                   # props settle this far into the dust
HMAX = 0.0292                   # nothing may stand higher (before the sink)
SIM = 10.0                      # Bullet runs at 10x size (small bodies are unstable at real size)
R = random.Random(7621)


def acg(a, m): return f'{CC0}/{a}/1K-JPG/{a}_1K-JPG_{m}.jpg'
def phv(a, m): return f'{CC0}/{a}/2k/{a}_{m}_2k.jpg'


SCANS = dict(
    steel=(acg('Metal015', 'Color'), acg('Metal015', 'NormalGL')),
    brass=(acg('Metal042B', 'Color'), acg('Metal042B', 'NormalGL')),
    brass2=(acg('Metal048C', 'Color'), acg('Metal048C', 'NormalGL')),
    gun=(acg('Metal046B', 'Color'), acg('Metal046B', 'NormalGL')),
    rust=(acg('Metal013', 'Color'), acg('Metal013', 'NormalGL')),
    paper=(acg('Paper003', 'Color'), acg('Paper003', 'NormalGL')),
    filt=(acg('Paper002', 'Color'), acg('Paper002', 'NormalGL')),
    conc=(phv('concrete_debris', 'diff'), phv('concrete_debris', 'nor_gl')),
    dirt=(phv('dirt_floor', 'diff'), phv('dirt_floor', 'nor_gl')),
    mdust=(phv('moon_dusted_04', 'diff'), phv('moon_dusted_04', 'nor_gl')),
    gran=(f'{CC0}/granular_concrete/1k/granular_concrete_diff_1k.jpg', f'{CC0}/granular_concrete/1k/granular_concrete_nor_gl_1k.jpg'),
)
MDUST_DISP = phv('moon_dusted_04', 'disp')
CONC_DISP = phv('concrete_debris', 'disp')
_cache = {}


def alb(key, size=1024):
    k = ('a', key, size)
    if k not in _cache:
        im = Image.open(SCANS[key][0]).convert('RGB')
        if im.size != (size, size): im = im.resize((size, size), Image.LANCZOS)
        _cache[k] = np.asarray(im, np.float32) / 255
    return _cache[k]


def nrm(key, size=1024):
    k = ('n', key, size)
    if k not in _cache:
        im = Image.open(SCANS[key][1]).convert('RGB')
        if im.size != (size, size): im = im.resize((size, size), Image.LANCZOS)
        _cache[k] = np.asarray(im, np.float32) / 127.5 - 1
    return _cache[k]


def disp(size=1024, src=None):
    src = src or CONC_DISP
    k = ('d', size, src)
    if k not in _cache:
        im = Image.open(src).convert('L').resize((size, size), Image.LANCZOS)
        _cache[k] = np.asarray(im, np.float32)[..., None] / 255
    return _cache[k]


def mean(key): return alb(key).reshape(-1, 3).mean(0)


# ---------------------------------------------------------------- texture maths
def samp(img, u, v):
    """Bilinear, wrapping sample of an (H, W, C) image at uv (1 = one repeat, v up)."""
    H, W = img.shape[:2]
    x = np.mod(u * W - 0.5, W); y = np.mod((1 - v) * H - 0.5, H)
    x0 = np.floor(x).astype(np.int32); y0 = np.floor(y).astype(np.int32)
    fx = (x - x0)[..., None]; fy = (y - y0)[..., None]
    x0 %= W; y0 %= H; x1 = (x0 + 1) % W; y1 = (y0 + 1) % H
    return (img[y0, x0] * (1 - fx) * (1 - fy) + img[y0, x1] * fx * (1 - fy) +
            img[y1, x0] * (1 - fx) * fy + img[y1, x1] * fx * fy)


def sm(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def sm1(x):
    t = min(1.0, max(0.0, x)); return t * t * (3 - 2 * t)


def lum(c): return c[..., 0] * 0.3 + c[..., 1] * 0.59 + c[..., 2] * 0.11


def mix(a, b, m): return a + (b - a) * np.asarray(m)[..., None]


def nnorm(n): return n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)


def nflat(n, s):
    f = np.zeros_like(n); f[..., 2] = 1; return nnorm(f + (n - f) * np.asarray(s)[..., None])


def fnoise(h, w, beta=2.0, seed=0):
    """Tileable fractal noise 0..1, used only as a mask between scans."""
    g = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None]; fx = np.fft.rfftfreq(w)[None, :]
    f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1
    sp = np.fft.rfft2(g.standard_normal((h, w))) / f ** (beta / 2); sp[0, 0] = 0
    n = np.fft.irfft2(sp, s=(h, w)); n = (n - n.min()) / (n.max() - n.min())
    return n.astype(np.float32)[..., None]


NZ = {s: fnoise(512, 512, 2.2, s) for s in (1, 2, 3)}


def save_rgb(a, name, q=92):
    p = os.path.join(TEX, name)
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGB').save(p, quality=q)
    return p


def save_nrm(n, name): return save_rgb(n * 0.5 + 0.5, name, 94)


def fimg(a): return Image.fromarray(np.ascontiguousarray(a, np.float32), 'F')


def blur(a, r):
    """Separable gaussian (sigma r px, wrapping) of an (H, W, C) float array."""
    k = int(math.ceil(r * 3)); x = np.arange(-k, k + 1, dtype=np.float32); w = np.exp(-0.5 * (x / max(r, 1e-3)) ** 2)
    w /= w.sum(); out = np.zeros_like(a)
    for i, wi in zip(range(-k, k + 1), w): out += np.roll(a, i, axis=0) * wi
    a2 = out; out = np.zeros_like(a)
    for i, wi in zip(range(-k, k + 1), w): out += np.roll(a2, i, axis=1) * wi
    return out


# ---------------------------------------------------------------- baking geometry data into a UV atlas
def bake_data(ob, size, passes, ao_dist=0.02, hide=()):
    """Cycles emission bakes of geometry data into float images: nrm (world normal 0..1), ao, pt (pointiness),
    z (world height, metres). Returns {pass: (size, size, 3) array, row 0 = v top}."""
    sc = bpy.context.scene
    sc.render.bake.target = 'IMAGE_TEXTURES'; sc.render.bake.margin = 12
    try: sc.render.bake.margin_type = 'EXTEND'
    except Exception: pass
    me = ob.data
    mi = [0] * len(me.polygons); me.polygons.foreach_get('material_index', mi)
    mats = list(me.materials)
    m = bpy.data.materials.new('bake_tmp'); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial'); em = nt.nodes.new('ShaderNodeEmission')
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    geo = nt.nodes.new('ShaderNodeNewGeometry')
    tex = nt.nodes.new('ShaderNodeTexImage'); nt.nodes.active = tex
    me.materials.clear(); me.materials.append(m); me.polygons.foreach_set('material_index', [0] * len(mi))
    for o in hide: o.hide_render = True
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    res = {}
    for p in passes:
        for l in list(em.inputs['Color'].links): nt.links.remove(l)
        if p == 'nrm':
            vm = nt.nodes.new('ShaderNodeVectorMath'); vm.operation = 'MULTIPLY_ADD'
            vm.inputs[1].default_value = (0.5, 0.5, 0.5); vm.inputs[2].default_value = (0.5, 0.5, 0.5)
            nt.links.new(geo.outputs['Normal'], vm.inputs[0]); nt.links.new(vm.outputs[0], em.inputs['Color'])
            sc.cycles.samples = 1
        elif p == 'z':
            sep = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(geo.outputs['Position'], sep.inputs[0])
            nt.links.new(sep.outputs['Z'], em.inputs['Color'])
            sc.cycles.samples = 1
        elif p == 'ao':
            ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.samples = 16
            ao.inputs['Distance'].default_value = ao_dist
            nt.links.new(ao.outputs['AO'], em.inputs['Color']); sc.cycles.samples = 6
        elif p == 'pt':
            nt.links.new(geo.outputs['Pointiness'], em.inputs['Color']); sc.cycles.samples = 1
        img = bpy.data.images.new('bk_' + p, size, size, alpha=True, float_buffer=True)
        tex.image = img
        bpy.ops.object.bake(type='EMIT', use_clear=True, margin=12)
        a = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(a)
        res[p] = a.reshape(size, size, 4)[::-1, :, :3].copy()
        bpy.data.images.remove(img)
        K.log('baked', p, 'on', ob.name)
    me.materials.clear()
    for mm in mats: me.materials.append(mm)
    me.polygons.foreach_set('material_index', mi)
    bpy.data.materials.remove(m)
    for o in hide: o.hide_render = False
    return res


def composite(size, fn, data, rows=256):
    """Runs fn(U, V, data_rows) -> (albedo, normal) over the atlas in row bands (keeps memory small)."""
    A = np.zeros((size, size, 3), np.float32); N = np.zeros((size, size, 3), np.float32)
    u = ((np.arange(size) + 0.5) / size).astype(np.float32)
    for r0 in range(0, size, rows):
        r1 = min(size, r0 + rows)
        v = (1 - (np.arange(r0, r1) + 0.5) / size).astype(np.float32)
        U, V = np.meshgrid(u, v)
        a, n = fn(U, V, {k: d[r0:r1] for k, d in data.items()})
        A[r0:r1] = a; N[r0:r1] = n
    return A, N


def uv_scale(ob):
    """Metres per UV unit of a smart-projected mesh (its 3D area over its UV area)."""
    me = ob.data; uvl = me.uv_layers.active.data; a3 = auv = 0.0
    for p in me.polygons:
        a3 += p.area
        pts = [uvl[li].uv for li in p.loop_indices]
        s = 0.0
        for i in range(len(pts)):
            x0, y0 = pts[i]; x1, y1 = pts[(i + 1) % len(pts)]; s += x0 * y1 - x1 * y0
        auv += abs(s) / 2
    return math.sqrt(a3 / max(auv, 1e-9))


def smart_uv(ob, margin=0.006):
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=margin)
    bpy.ops.object.mode_set(mode='OBJECT')


# ---------------------------------------------------------------- shared-vertex mesh builder
class G:
    def __init__(self):
        self.v, self.f, self.uv, self.mat, self.smooth = [], [], [], [], []

    def verts(self, pts):
        b = len(self.v); self.v.extend(tuple(p) for p in pts); return list(range(b, b + len(pts)))

    def face(self, idx, uvs, mat, smooth=True):
        self.f.append(tuple(idx)); self.uv.append(list(uvs)); self.mat.append(mat); self.smooth.append(smooth)

    def build(self, name):
        keys = list(dict.fromkeys(self.mat))
        me = bpy.data.meshes.new(name); me.from_pydata(self.v, [], self.f)
        uvl = me.uv_layers.new(name='UVMap')
        uvl.data.foreach_set('uv', [c for uvs in self.uv for uv in uvs for c in uv])
        for k in keys: me.materials.append(K._mats[k])
        me.polygons.foreach_set('material_index', [keys.index(m) for m in self.mat])
        me.polygons.foreach_set('use_smooth', self.smooth)
        me.validate(); me.update()
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        return ob


def lathe(g, prof, seg, mat, umap, vmap, caps, deform=None):
    """prof [(r, z, hard)] in metres, revolved around z; a hard corner gets its ring twice. caps: [(ring, uv centre,
    uv radius, facing down)]."""
    rings = []
    for i, (r, z, hard) in enumerate(prof):
        pts = []
        for s in range(seg):
            a = 2 * math.pi * s / seg
            p = Vector((r * math.cos(a), r * math.sin(a), z))
            pts.append(deform(p) if deform else p)
        idx = g.verts(pts); rings.append((idx, idx))
        if hard and 0 < i < len(prof) - 1: rings[-1] = (idx, g.verts(pts))
    for i in range(len(prof) - 1):
        lo = rings[i][1]; hi = rings[i + 1][0]; v0, v1 = vmap(i), vmap(i + 1)
        for s in range(seg):
            t = (s + 1) % seg; u0, u1 = umap(s / seg), umap((s + 1) / seg)
            g.face([lo[s], lo[t], hi[t], hi[s]], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], mat, True)
    for ri, (cu, cv), ur, down in caps:
        ring = rings[ri][0] if down else rings[ri][1]
        order = list(range(seg))[::-1] if down else list(range(seg))
        cp = g.verts([g.v[ring[s]] for s in order])
        g.face(cp, [(cu + ur * math.cos(2 * math.pi * s / seg), cv + ur * math.sin(2 * math.pi * s / seg)) for s in order],
               mat, False)


# ---------------------------------------------------------------- 7.62x39 case (mm: radius, axial z; outside then inside)
PROFILE = [
    (5.30, 0.00, 'h'), (5.67, 0.35, 'h'), (5.67, 1.40, 'h'), (5.05, 1.55, 'h'), (4.78, 2.05, 'h'), (4.78, 2.55, 'h'),
    (5.20, 3.05, ''), (5.57, 3.55, 'h'), (5.55, 8.0, ''), (5.45, 16.0, ''), (5.31, 24.0, ''), (5.05, 30.3, 'h'),
    (4.72, 31.6, ''), (4.33, 32.7, 'h'), (4.31, 36.0, ''), (4.29, 38.45, ''), (4.12, 38.70, 'h'),
    (3.93, 38.62, 'h'), (3.93, 36.0, ''), (3.95, 33.2, ''), (4.55, 31.4, ''), (4.85, 29.0, ''), (4.70, 26.0, ''),
]
OUTER_N = 17
_L = [0.0]
for _i in range(1, len(PROFILE)):
    _L.append(_L[-1] + math.hypot(PROFILE[_i][0] - PROFILE[_i - 1][0], PROFILE[_i][1] - PROFILE[_i - 1][1]))
VS = [l / _L[-1] for l in _L]
FO = VS[OUTER_N - 1]            # end of the mouth lip (profile fraction)
LP = _L[-1] / 1000              # profile length, metres
CASE_L, CASE_R = 0.0387, 0.0058
CASE_ORG = 0.0165                # centre of mass above the base (the head is heavier)
NCELL, PAD = 6, 0.035           # case atlas: 6 x 6 cells, one per case


def oval(x, y, amt, ca, sa):
    u = x * ca + y * sa; w = -x * sa + y * ca
    u *= 1 - amt; w *= 1 + amt * 0.8
    return u * ca - w * sa, u * sa + w * ca


def case_deform(dent, rnd):
    ov = rnd.uniform(0.0, 0.05); oa = rnd.uniform(0, math.pi); ca, sa = math.cos(oa), math.sin(oa)
    a0 = rnd.uniform(-math.pi, math.pi); depth = rnd.uniform(0.7, 1.7) / 1000; zc = rnd.uniform(30.5, 36.5) / 1000
    wid = rnd.uniform(0.45, 0.8)
    bend = math.radians(rnd.uniform(5, 11)) * rnd.choice((-1, 1))
    crush = rnd.uniform(0.14, 0.28)
    crimp = rnd.uniform(0.18, 0.32)

    def f(p):
        x, y, z = p.x, p.y, p.z
        t = sm1((z - 0.031) / 0.007)
        if t > 0: x, y = oval(x, y, ov * t, ca, sa)
        if dent == 'neck':
            r = math.hypot(x, y)
            if r > 1e-6:
                ang = math.atan2(y, x)
                da = math.atan2(math.sin(ang - a0), math.cos(ang - a0))
                w = math.exp(-(da / wid) ** 2) * math.exp(-((z - zc) / 0.0028) ** 2)
                s = (r - depth * w) / r; x, y = x * s, y * s
        elif dent == 'crimp':                       # mouth squashed flat by the bolt
            x, y = oval(x, y, crimp * sm1((z - 0.0325) / 0.005), ca, sa)
        elif dent == 'crushed':                     # stepped on: flattened, worst at the thin mouth end
            w = sm1((z - 0.005) / 0.012) * (0.55 + 0.45 * sm1((z - 0.028) / 0.008))
            x, y = oval(x, y, crush * w, ca, sa)
        if dent == 'bent' and z > 0.0305:           # neck kinked over
            k = sm1((z - 0.0305) / 0.004) * bend; dz = z - 0.0305
            x, z = x * math.cos(k) + dz * math.sin(k), -x * math.sin(k) + dz * math.cos(k) + 0.0305
        return Vector((x, y, z))
    return f


def make_case(k, dent, rnd):
    g = G()
    cu0, cv0, cs = (k % NCELL) / NCELL, (k // NCELL) / NCELL, 1 / NCELL
    umap = lambda f: cu0 + cs * (PAD + (0.75 - 2 * PAD) * f)
    vmap = lambda i: cv0 + cs * (PAD + (1 - 2 * PAD) * VS[i])
    prof = [(r / 1000, z / 1000, h) for r, z, h in PROFILE]
    caps = [(0, (cu0 + cs * 0.875, cv0 + cs * 0.5), cs * 0.11, True),
            (len(prof) - 1, (cu0 + cs * 0.875, cv0 + cs * 0.12), cs * 0.04, False)]
    lathe(g, prof, 20, 'tmp', umap, vmap, caps, case_deform(dent, rnd))
    ob = g.build('case%02d' % k)
    ob.data.transform(Matrix.Translation((0, 0, -CASE_ORG)))     # origin = centre of mass (Bullet uses the origin)
    return ob


# ---------------------------------------------------------------- cigarette butt (atlas 2 x 2 cells)
BUTTS = []                       # per butt: length, filter length, burnt length, scan offset


def make_butt(k, rnd):
    L = rnd.uniform(0.025, 0.034); FL = rnd.uniform(0.020, 0.0225); BL = rnd.uniform(0.0015, 0.0035)
    BUTTS.append((L, FL, BL, rnd.random()))
    r = 0.0039
    zs = [0.0, 0.0005] + list(np.linspace(0.0015, L - 0.0012, 16)) + [L - 0.0004, L]
    prof = []
    for i, z in enumerate(zs):
        rr = r * (0.93 if i in (0, len(zs) - 1) else 1.0)
        prof.append((rr, float(z), 'h' if i in (1, len(zs) - 2) else ''))
    crush = rnd.uniform(0.35, 0.6); bend = math.radians(rnd.uniform(-40, 40)); piv = FL + rnd.uniform(0.0, 0.004)
    off = Vector((rnd.uniform(0, 99), rnd.uniform(0, 99), rnd.uniform(0, 99)))

    def deform(p):
        x, y, z = p.x, p.y, p.z
        t = sm1((z - FL + 0.002) / max(L - FL, 0.003))           # stubbed end flattened
        x, y = x * (1 - crush * t), y * (1 + crush * 0.55 * t)
        if z > FL - 0.001:                                       # the paper crumples, the filter stays firm
            n = mnoise.noise(Vector((x * 900, y * 900, z * 500)) + off)
            s = 1 + 0.14 * n * sm1((z - FL) / 0.003); x, y = x * s, y * s
        if z > piv:
            kk = bend * sm1((z - piv) / 0.004); dz = z - piv
            x, z = x * math.cos(kk) + dz * math.sin(kk), -x * math.sin(kk) + dz * math.cos(kk) + piv
        return Vector((x, y, z))
    g = G()
    cu0, cv0, cs, pad = (k % 2) / 2, (k // 2) / 2, 0.5, 0.03
    umap = lambda f: cu0 + cs * (pad + (0.75 - 2 * pad) * f)
    vmap = lambda i: cv0 + cs * (pad + (1 - 2 * pad) * zs[i] / L)
    caps = [(0, (cu0 + cs * 0.875, cv0 + cs * 0.72), cs * 0.1, True),
            (len(prof) - 1, (cu0 + cs * 0.875, cv0 + cs * 0.28), cs * 0.1, False)]
    lathe(g, prof, 12, 'tmp', umap, vmap, caps, deform)
    ob = g.build('butt%d' % k)
    ob.data.transform(Matrix.Translation((0, 0, -L / 2)))
    return ob, L


# ---------------------------------------------------------------- AKM-pattern steel magazine
MAG = dict(Rr=0.385, D0=0.057, D1=0.063, phi=0.55, T=0.0232)


def make_mag(rnd):
    Rr, D0, D1, phi, T = MAG['Rr'], MAG['D0'], MAG['D1'], MAG['phi'], MAG['T']
    ns, nt = 46, 56
    RIB = 0.0014
    RIBS = ((0.25, 0.05), (0.60, 0.055))

    def P(s, t):
        a = phi * s; D = D0 + (D1 - D0) * s
        rx, ry = Rr - Rr * math.cos(a), -Rr * math.sin(a)
        fx, fy = Rr - (Rr - D) * math.cos(a), -(Rr - D) * math.sin(a)
        return rx + (fx - rx) * t, ry + (fy - ry) * t

    def rib(s, t):
        h = 0.0
        for tc, w in RIBS:
            d = abs(t - tc) / w
            if d < 1: h += 0.5 + 0.5 * math.cos(math.pi * d)
        return RIB * h * sm1((s - 0.09) / 0.07) * sm1((0.93 - s) / 0.06)

    dent_s, dent_t, dent_d = rnd.uniform(0.55, 0.8), rnd.uniform(0.35, 0.8), rnd.uniform(0.0008, 0.0015)

    def dent(s, t):
        return dent_d * math.exp(-((s - dent_s) / 0.05) ** 2 - ((t - dent_t) / 0.12) ** 2)

    tt = sorted(set([round(j / nt, 5) for j in range(nt + 1)] +
                    [round(tc + w * f, 5) for tc, w in RIBS for f in (-0.66, -0.33, 0, 0.33, 0.66)]))
    ss = [i / ns for i in range(ns + 1)]
    bm = bmesh.new()
    VT = [[bm.verts.new((*P(s, t), T / 2 + rib(s, t) - dent(s, t))) for t in tt] for s in ss]
    VB = [[bm.verts.new((*P(s, t), -T / 2 - rib(s, t))) for t in tt] for s in ss]
    nI, nJ = len(ss) - 1, len(tt) - 1
    for i in range(nI):
        for j in range(nJ):
            bm.faces.new((VT[i][j], VT[i + 1][j], VT[i + 1][j + 1], VT[i][j + 1]))
            bm.faces.new((VB[i][j], VB[i][j + 1], VB[i + 1][j + 1], VB[i + 1][j]))
    for i in range(nI):
        bm.faces.new((VT[i][0], VB[i][0], VB[i + 1][0], VT[i + 1][0]))
        bm.faces.new((VT[i][nJ], VT[i + 1][nJ], VB[i + 1][nJ], VB[i][nJ]))
    for j in range(nJ):
        bm.faces.new((VT[nI][j], VB[nI][j], VB[nI][j + 1], VT[nI][j + 1]))
    cap = [bm.faces.new((VT[0][j], VT[0][j + 1], VB[0][j + 1], VB[0][j])) for j in range(nJ)]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # feed opening: inset the top by the sheet thickness and push the follower down into the body
    bmesh.ops.inset_region(bm, faces=cap, thickness=0.0011, depth=0)
    ex = bmesh.ops.extrude_face_region(bm, geom=cap)
    nv = [e for e in ex['geom'] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=nv, vec=(0, -0.0052, 0))
    bmesh.ops.delete(bm, geom=cap, context='FACES')

    def box(x0, x1, y0, y1, z0, z1, M=Matrix.Identity(4)):
        vs = [bm.verts.new(M @ Vector(c)) for c in ((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
                                                    (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1))]
        for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            bm.faces.new([vs[q] for q in f])
    zi = T / 2 - 0.0011
    box(0.003, D0 * 0.55, -0.0011, 0.0004, zi - 0.0016, T / 2)          # feed lips, curled over the follower
    box(0.003, D0 * 0.55, -0.0011, 0.0004, -T / 2, -zi + 0.0016)
    box(0.004, 0.030, -0.0052, -0.0026, -zi, 0.0)                       # follower step
    box(D0 - 0.0018, D0 + 0.0034, -0.0016, 0.0088, -0.0074, 0.0074)    # front locking lug
    box(-0.0032, 0.0012, -0.0125, -0.0035, -0.0062, 0.0062)            # rear catch
    br, bf = Vector(P(1, 0) + (0,)), Vector(P(1, 1) + (0,))
    rad = (bf - br).normalized()
    tan = Vector((P(1, 0.5)[0] - P(0.98, 0.5)[0], P(1, 0.5)[1] - P(0.98, 0.5)[1], 0)).normalized()
    Mf = Matrix(((rad.x, tan.x, 0, br.x), (rad.y, tan.y, 0, br.y), (0, 0, 1, 0), (0, 0, 0, 1)))
    Lf = (bf - br).length
    box(-0.0016, Lf + 0.0042, -0.0008, 0.0040, -T / 2 - 0.0011, T / 2 + 0.0011, Mf)   # floor plate
    box(Lf - 0.004, Lf + 0.0042, 0.0035, 0.0058, -0.004, 0.004, Mf)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new('mag'); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    me.materials.append(K._mats['tmp'])
    ob = bpy.data.objects.new('mag', me); bpy.context.collection.objects.link(ob)
    md = ob.modifiers.new('bevel', 'BEVEL'); md.width = 0.0006; md.segments = 2; md.limit_method = 'ANGLE'
    md.angle_limit = math.radians(32)
    try: md.harden_normals = True
    except Exception: pass
    K.apply_all([ob])
    c = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
    me.transform(Matrix.Translation((-c.x, -c.y, 0)))
    return ob


# ---------------------------------------------------------------- concrete chips and grit
def make_chunk(name, rnd, size, sub=3, cuts=3):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((rnd.uniform(0, 50), rnd.uniform(0, 50), rnd.uniform(0, 50)))
    for v in bm.verts:
        v.co *= 1 + 0.32 * mnoise.fractal(v.co * 1.7 + off, 0.8, 2.0, 4)
    sx, sy, sz = size * rnd.uniform(0.8, 1.2), size * rnd.uniform(0.55, 0.9), size * rnd.uniform(0.35, 0.6)
    bmesh.ops.scale(bm, vec=(sx / 2, sy / 2, sz / 2), verts=bm.verts)
    flat = set()
    planes = [(Vector((0, 0, -sz * rnd.uniform(0.1, 0.25))), Vector((rnd.uniform(-.1, .1), rnd.uniform(-.1, .1), -1)))]
    for _ in range(cuts):
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.2, 0.9))).normalized()
        planes.append((d * size * rnd.uniform(0.18, 0.35), d))
    for co, no in planes:
        r = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no,
                                   clear_outer=True)
        edges = [e for e in r['geom_cut'] if isinstance(e, bmesh.types.BMEdge)]
        if edges:
            try:
                f = bmesh.ops.edgeloop_fill(bm, edges=edges); flat.update(f['faces'])
            except Exception:
                pass
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    flags = [f not in flat for f in bm.faces]
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    me.polygons.foreach_set('use_smooth', flags)
    me.materials.append(K._mats['tmp'])
    zmin = min(v.co.z for v in me.vertices); me.transform(Matrix.Translation((0, 0, -zmin)))
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


# ---------------------------------------------------------------- layout and settling
def seg_dist(a0, a1, b0, b1):
    def clamp(x): return max(0.0, min(1.0, x))
    d1 = a1 - a0; d2 = b1 - b0; r = a0 - b0
    a = d1.dot(d1); e = d2.dot(d2); f = d2.dot(r)
    if a < 1e-12 and e < 1e-12: return (a0 - b0).length
    if a < 1e-12: s = 0.0; t = clamp(f / e)
    else:
        c = d1.dot(r)
        if e < 1e-12: t = 0.0; s = clamp(-c / a)
        else:
            b = d1.dot(d2); den = a * e - b * b
            s = clamp((b * f - c * e) / den) if den > 1e-12 else 0.0
            t = (b * s + f) / e
            if t < 0: t = 0.0; s = clamp(-c / a)
            elif t > 1: t = 1.0; s = clamp((b - c) / a)
    return ((a0 + d1 * s) - (b0 + d2 * t)).length


BLOCK = []                       # (p0, p1, radius) capsules of everything already placed


def free3(p0, p1, r, pad=0.0008):
    return all(seg_dist(p0, p1, q0, q1) > r + rr + pad for q0, q1, rr in BLOCK)


def drop_pose(x, y, yaw, length, r, org, pitch=0.0, spin=0.0, z=0.004, zmax=0.05):
    """A drop height where a lying capsule (axis along its local z, from -org to length - org) is clear of
    everything placed so far."""
    while z < zmax:
        M = (Matrix.Translation((x, y, z + r)) @ Matrix.Rotation(math.radians(yaw), 4, 'Z') @
             Matrix.Rotation(math.radians(90 + pitch), 4, 'Y') @ Matrix.Rotation(math.radians(spin), 4, 'Z'))
        p0 = M @ Vector((0, 0, -org)); p1 = M @ Vector((0, 0, length - org))
        if free3(p0, p1, r):
            BLOCK.append((p0, p1, r)); return M
        z += 0.006
    return None


def simulate(active, passive, frames=150):
    sc = bpy.context.scene
    S = Matrix.Scale(SIM, 4)
    for o, *_ in active: o.matrix_world = S @ o.matrix_world
    for o in passive: o.matrix_world = S @ o.matrix_world
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, -0.5 * SIM)); fl = bpy.context.active_object
    fl.scale = (40, 40, SIM)
    bpy.ops.rigidbody.world_add()
    rbw = sc.rigidbody_world
    try: rbw.substeps_per_frame = 20
    except Exception: pass
    rbw.solver_iterations = 30
    rbw.point_cache.frame_start = 1; rbw.point_cache.frame_end = frames
    sc.frame_start = 1; sc.frame_end = frames

    def add(o, typ, shape, mass=1.0, fr=0.5, rest=0.15, damp=(0.05, 0.1), margin=0.0012):
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.rigidbody.object_add(type=typ)
        rb = o.rigid_body; rb.collision_shape = shape; rb.mass = mass; rb.friction = fr; rb.restitution = rest
        rb.use_margin = True; rb.collision_margin = margin
        rb.linear_damping, rb.angular_damping = damp
    add(fl, 'PASSIVE', 'BOX', margin=0.001)
    for o in passive: add(o, 'PASSIVE', 'CONVEX_HULL', fr=0.8)
    for o, mass, fr, rest, damp in active: add(o, 'ACTIVE', 'CONVEX_HULL', mass, fr, rest, damp)
    for f in range(1, frames + 1): sc.frame_set(f)
    mats = {o.name: o.matrix_world.copy() for o, *_ in active}
    bpy.ops.rigidbody.world_remove()
    Si = Matrix.Scale(1 / SIM, 4)
    for o, *_ in active: o.matrix_world = Si @ mats[o.name]
    for o in passive: o.matrix_world = Si @ o.matrix_world
    bpy.data.objects.remove(fl, do_unlink=True)
    for o in [a[0] for a in active] + passive:
        o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
    K.log('settled', len(active), 'bodies')


def zmax(o): return max(v.co.z for v in o.data.vertices)


def inside(o, mx=0.43, my=0.33):
    return all(abs(v.co.x) < mx and abs(v.co.y) < my for v in o.data.vertices)


def join(obs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name
    return o


# ---------------------------------------------------------------- per-texel compositing
CP = {}                          # per case cell: kind, colour, soot, dust, scan offsets...
LACQ, GREY, BRASS = 0, 1, 2


def case_params(kinds):
    n = NCELL * NCELL
    CP['kind'] = np.zeros(n, np.int32)
    for k, kd in kinds.items(): CP['kind'][k] = kd
    g = np.random.default_rng(91)
    CP['ou'] = g.uniform(0, 1, n).astype(np.float32); CP['ov'] = g.uniform(0, 1, n).astype(np.float32)
    CP['tint'] = (1 + g.normal(0, 0.07, (n, 3)) + g.normal(0, 0.06, (n, 1))).astype(np.float32)
    CP['soot'] = g.uniform(0.35, 1.0, n).astype(np.float32)
    CP['sa'] = g.uniform(0, 1, n).astype(np.float32)
    CP['dust'] = g.uniform(0.2, 1.0, n).astype(np.float32)
    CP['wear'] = g.uniform(0.0, 1.0, n).astype(np.float32)
    CP['ext'] = g.uniform(0, 1, n).astype(np.float32)
    CP['tarn'] = g.uniform(0.0, 1.0, n).astype(np.float32)
    CP['pin'] = g.normal(0, 0.06, (n, 2)).astype(np.float32)


def cases_fn(U, V, d):
    cx = np.minimum((U * NCELL).astype(np.int32), NCELL - 1); cy = np.minimum((V * NCELL).astype(np.int32), NCELL - 1)
    k = cy * NCELL + cx
    lu = U * NCELL - cx; lv = V * NCELL - cy
    strip = lu < 0.75
    a = np.clip((lu - PAD) / (0.75 - 2 * PAD), 0, 1); prof = np.clip((lv - PAD) / (1 - 2 * PAD), 0, 1)
    tile = 0.11                                            # metres one scan repeat covers on the cases
    su = CP['ou'][k] + np.where(strip, a * 0.0357, lu * 0.006) / tile
    sv = CP['ov'][k] + np.where(strip, prof * LP, lv * 0.006) / tile
    kind = CP['kind'][k]
    s_raw = samp(alb('steel') / mean('steel'), su, sv)
    lacq = s_raw * np.array([0.44, 0.42, 0.31]) * CP['tint'][k]
    grey = s_raw * np.array([0.31, 0.31, 0.29]) * CP['tint'][k] ** 0.5
    b1 = samp(alb('brass') / mean('brass'), su, sv) * np.array([0.72, 0.56, 0.27])
    b2 = samp(alb('brass2') / mean('brass2'), su * 1.4 + 0.37, sv * 1.4 + 0.11) * np.array([0.78, 0.62, 0.32])
    nm = samp(NZ[1], su * 0.8, sv * 0.8)[..., 0]
    brass = mix(b1, b2, sm(0.45, 0.7, nm) * 0.6) * CP['tint'][k] ** 0.6
    tarn = sm(0.35, 0.75, samp(NZ[2], su * 1.3, sv * 1.3)[..., 0] * 0.8 + CP['tarn'][k] * 0.4)
    brass = mix(brass, brass * np.array([0.62, 0.52, 0.40]), tarn * 0.55)
    col = np.where((kind == BRASS)[..., None], brass, np.where((kind == GREY)[..., None], grey, lacq))
    # rubbed through to bare steel: rim, extractor groove edge, shoulder, and the extractor's scrape line
    bare = s_raw * np.array([0.50, 0.49, 0.46])
    var = (lum(s_raw) - 1.0) * 2.5
    zone = (sm(VS[3] + 0.02, VS[1], prof) * 0.9 + np.exp(-((prof - VS[11]) / 0.012) ** 2) * 0.6 +
            np.exp(-((prof - VS[7]) / 0.01) ** 2) * 0.5) * strip
    da = np.abs(((a - CP['ext'][k]) + 0.5) % 1.0 - 0.5)
    zone = zone + np.exp(-(da / 0.012) ** 2) * sm(VS[8], VS[2], prof) * strip
    wear = sm(0.55, 0.85, zone * (0.5 + 0.6 * CP['wear'][k]) + var * 0.25) * (kind != BRASS)
    col = mix(col, bare, wear)
    # powder soot: streaky smoke from the neck down the shoulder, heavier on one side; black inside
    gun = alb('gun') / mean('gun')
    streak = lum(samp(gun, CP['ou'][k] + a * 0.5, CP['ov'][k] + prof * 0.04))
    side = 0.55 + 0.45 * np.cos(2 * np.pi * (a - CP['sa'][k]))
    szone = sm(VS[10] - 0.02, VS[14], prof) * (prof <= FO)
    soot = np.clip(szone ** 1.2 * CP['soot'][k] * side * (0.3 + 0.75 * streak), 0, 0.9) * strip
    sootc = np.array([0.12, 0.11, 0.10]) * (0.8 + 0.4 * streak[..., None])
    col = mix(col, sootc, soot)
    inner = (prof > FO + 0.004) & strip
    col = np.where(inner[..., None], np.array([0.10, 0.095, 0.09]) * (0.75 + 0.5 * streak[..., None]), col)
    # case head: copper Berdan primer, faded red sealant ring, firing pin strike, worn rim edge
    rr = np.hypot(lu - 0.875, lv - 0.5) / 0.11
    head = ~strip
    pc = samp(alb('brass') / mean('brass'), su * 2, sv * 2) * np.array([0.55, 0.36, 0.22])
    hc = mix(col, pc, rr < 0.5)
    ring = np.exp(-((rr - 0.52) / 0.035) ** 2) * (kind != BRASS)
    hc = mix(hc, np.array([0.36, 0.17, 0.18]), ring * 0.55)
    pin = np.hypot(lu - 0.875 - CP['pin'][k][..., 0] * 0.11, lv - 0.5 - CP['pin'][k][..., 1] * 0.11) / 0.11
    hc = hc * (1 - 0.55 * np.exp(-(pin / 0.12) ** 2))[..., None]
    hc = mix(hc, bare, sm(0.88, 1.0, rr) * 0.6 * (kind != BRASS))
    col = np.where(head[..., None], hc, col)
    # dust: settles on what faces up; fines gather at the contact with the floor
    nz = d['nrm'][..., 2] * 2 - 1
    z = d['z'][..., 0]
    ao = d['ao'][..., 0]
    conc = samp(alb('mdust') / mean('mdust'), su * 0.5, sv * 0.5)
    grain = lum(samp(alb('gran') / mean('gran'), su * 0.6, sv * 0.6))
    dm = sm(0.25, 0.95, nz) * CP['dust'][k] * sm(0.6, 1.3, grain * 0.6 + samp(NZ[3], su * 0.6, sv * 0.6)[..., 0] * 0.9)
    cd = sm(0.0035, 0.0004, z) * sm(0.9, 0.4, ao)
    dust = np.clip(dm * 0.45 + cd * 0.55, 0, 0.75)
    col = mix(col, conc * np.array([0.60, 0.58, 0.54]), dust)
    col = col * (0.45 + 0.55 * ao)[..., None]
    col = np.clip(col, 0.03, 0.9)
    # normals: the scans' grain (softened: it is compressed onto a small case), grit where the dust lies
    ns = samp(nrm('steel'), su, sv); nb = samp(nrm('brass'), su, sv)
    n = nflat(np.where((kind == BRASS)[..., None], nb, ns), 0.6)
    n = nnorm(n + (samp(nrm('conc'), su * 0.35, sv * 0.35) - n) * (dust * 0.6)[..., None])
    n = np.where(inner[..., None], nflat(n, 0.2), n)
    return col, n


def mag_fn(sm_, U, V, d):
    su, sv = U * sm_ / 0.30, V * sm_ / 0.30
    gun = samp(alb('gun') / mean('gun'), su, sv)
    col = gun * np.array([0.19, 0.19, 0.18])
    st = samp(alb('steel') / mean('steel'), su * 1.3, sv * 1.3)
    pt = d['pt'][..., 0]; ao = d['ao'][..., 0]; nz = d['nrm'][..., 2] * 2 - 1; z = d['z'][..., 0]
    var = (lum(st) - 1) * 0.08 + (samp(NZ[1], su * 2, sv * 2)[..., 0] - 0.5) * 0.06
    wear = sm(0.515, 0.56, pt + var)
    col = mix(col, st * np.array([0.47, 0.46, 0.44]), wear * 0.85)
    rs = samp(alb('rust') / mean('rust'), su, sv) * np.array([0.40, 0.25, 0.15])
    rm = sm(0.55, 0.85, (1 - ao) * 0.9 + samp(NZ[2], su * 1.5, sv * 1.5)[..., 0] * 0.6) * 0.75
    col = mix(col, rs, rm)
    conc = samp(alb('conc') / mean('conc'), su * 0.5, sv * 0.5)
    dm = sm(0.3, 0.9, nz) * sm(0.45, 1.1, lum(conc) * 0.6 + samp(NZ[3], su, sv)[..., 0] * 0.8)
    cd = sm(0.004, 0.0005, z) * 0.7 + sm(0.8, 0.3, ao) * 0.35
    dust = np.clip(dm * 0.75 + cd, 0, 0.85)
    col = mix(col, conc * np.array([0.58, 0.56, 0.52]), dust)
    col = np.clip(col * (0.4 + 0.6 * ao)[..., None], 0.03, 0.9)
    n = nflat(samp(nrm('gun'), su, sv), 0.9)
    n = nnorm(n + (samp(nrm('rust'), su, sv) - n) * (rm * 0.7)[..., None])
    n = nnorm(n + (samp(nrm('conc'), su * 0.5, sv * 0.5) - n) * (dust * 0.5)[..., None])
    return col, n


def butts_fn(U, V, d):
    cx = np.minimum((U * 2).astype(np.int32), 1); cy = np.minimum((V * 2).astype(np.int32), 1)
    k = cy * 2 + cx
    lu = U * 2 - cx; lv = V * 2 - cy; pad = 0.03
    Ls = np.array([b[0] for b in BUTTS], np.float32); FLs = np.array([b[1] for b in BUTTS], np.float32)
    BLs = np.array([b[2] for b in BUTTS], np.float32); off = np.array([b[3] for b in BUTTS], np.float32)
    strip = lu < 0.75
    a = np.clip((lu - pad) / (0.75 - 2 * pad), 0, 1)
    z = np.clip((lv - pad) / (1 - 2 * pad), 0, 1) * Ls[k]
    su = off[k] + np.where(strip, a * 0.0245, lu * 0.008) / 0.12
    sv = off[k] * 0.7 + np.where(strip, z, lv * 0.008) / 0.12
    cork = samp(alb('dirt') / mean('dirt'), su * 0.5, sv * 0.5) * np.array([0.80, 0.55, 0.32])
    paper = samp(alb('paper') / mean('paper'), su, sv) * np.array([0.80, 0.77, 0.70])
    col = np.where((z < FLs[k])[..., None], cork, paper)
    col = mix(col, cork * 0.9, np.exp(-((z - FLs[k] + 0.0006) / 0.00025) ** 2) * 0.5)   # tipping seam
    nb = samp(NZ[1], su * 2, sv * 2)[..., 0]
    edge = Ls[k] - BLs[k] + (nb - 0.5) * 0.002
    col = mix(col, col * np.array([0.78, 0.62, 0.42]), sm(edge - 0.006, edge, z) * 0.6)
    gun = samp(alb('gun') / mean('gun'), su, sv)
    ash = samp(alb('conc') / mean('conc'), su * 2, sv * 2) * np.array([0.47, 0.46, 0.44])
    char = gun * np.array([0.10, 0.09, 0.08])
    col = mix(col, mix(char, ash, sm(0.55, 0.7, nb)), sm(edge - 0.0003, edge + 0.0003, z))
    # the ends: filter fibre with a tar-brown centre, charred stub with ash
    rf = np.hypot(lu - 0.875, lv - 0.72) / 0.1
    filt = samp(alb('filt') / mean('filt'), su * 3, sv * 3) * np.array([0.82, 0.79, 0.71])
    filt = mix(filt, filt * np.array([0.62, 0.48, 0.32]), sm(0.8, 0.1, rf) * 0.7)
    filt = mix(filt, cork, sm(0.86, 0.98, rf))
    endc = mix(char, ash, sm(0.5, 0.65, nb))
    fe = (~strip & (lv > 0.5))
    col = np.where(fe[..., None], filt, np.where((~strip)[..., None], endc, col))
    nz = d['nrm'][..., 2] * 2 - 1; ao = d['ao'][..., 0]; zw = d['z'][..., 0]
    conc = samp(alb('conc') / mean('conc'), su * 0.4, sv * 0.4)
    dust = np.clip(sm(0.2, 0.9, nz) * sm(0.5, 1.2, lum(conc) + nb * 0.4) * 0.5 + sm(0.003, 0.0004, zw) * 0.5, 0, 0.8)
    col = mix(col, conc * np.array([0.58, 0.56, 0.52]), dust)
    col = np.clip(col * (0.5 + 0.5 * ao)[..., None], 0.03, 0.88)
    n = nflat(np.where(fe[..., None], samp(nrm('filt'), su * 3, sv * 3), samp(nrm('paper'), su, sv)), 0.8)
    return col, n


def rubble_fn(sm_, U, V, d):
    su, sv = U * sm_ / 0.9, V * sm_ / 0.9
    c = samp(alb('conc', 2048), su, sv) * (0.92 + 0.12 * samp(NZ[1], su * 3, sv * 3))
    ao = d['ao'][..., 0]; nz = d['nrm'][..., 2] * 2 - 1
    dust = sm(0.35, 0.95, nz) * sm(0.4, 0.8, samp(NZ[2], su * 4, sv * 4)[..., 0]) * 0.55
    c = mix(c, samp(alb('conc'), su * 0.7, sv * 0.7) * 1.25 * np.array([0.98, 0.97, 0.94]), dust)
    c = np.clip(c * (0.45 + 0.55 * ao)[..., None], 0.03, 0.9)
    return c, nflat(samp(nrm('conc', 2048), su, sv), 1.0)


def decal_tex(d, pw, ph):
    """Dust decal over the footprint: the moon_dusted_04 powder scan as the dust film, concrete_debris chips as grit.
    The cutout can't be half see-through, so thin dust is drawn the way it really looks: broken up into specks along
    the scans' own grain (their displacement maps), solid where it drifted against the cases and the chips (baked AO)."""
    v = 1 - (np.arange(ph) + 0.5) / ph; u = (np.arange(pw) + 0.5) / pw
    U, V = np.meshgrid(u.astype(np.float32), v.astype(np.float32))
    X = (U - 0.5) * W_X; Y = (V - 0.5) * W_Y

    def rs(a): return np.asarray(fimg(a[..., 0]).resize((pw, ph), Image.BILINEAR), np.float32)
    ao = rs(d['ao']); aos = rs(d['aos'])
    du, dv = X / 0.55 + 0.21, Y / 0.55 + 0.63                     # dust scan: 0.55 m a repeat
    cu, cv = X / 0.45 + 0.31, Y / 0.45 + 0.17                     # chips: concrete_debris shrunk to grit size
    lo = fnoise(ph, pw, 3.0, 51)[..., 0]; mid = fnoise(ph, pw, 2.0, 52)[..., 0]
    dust = samp(alb('mdust', 2048) / mean('mdust'), du, dv) * np.array([0.60, 0.58, 0.54])
    gran = samp(alb('gran') / mean('gran'), X / 0.3, Y / 0.3) * np.array([0.52, 0.50, 0.47])
    col = mix(dust, gran, sm(0.4, 0.75, lo) * 0.45) * (0.93 + 0.14 * mid)[..., None]
    hf = samp(disp(2048, MDUST_DISP), du * 3.1, dv * 3.1)[..., 0]  # the powder's own grain, as the speck pattern
    hf2 = lum(samp(alb('gran') / mean('gran'), X / 0.22 + 0.4, Y / 0.22))
    cd = samp(disp(2048), cu, cv)[..., 0]
    # dust density: settled thicker where the fall is and drifted against the cases; swept thin where the shooter knelt
    fall = np.clip(1.2 - np.hypot((X - 0.12) / 0.46, (Y - 0.0) / 0.36), 0, 1)
    edge = np.minimum.reduce([X + W_X / 2, W_X / 2 - X, Y + W_Y / 2, W_Y / 2 - Y])
    kneel = np.exp(-(((X + 0.31) / 0.07) ** 2 + ((Y + 0.15) / 0.05) ** 2)) + \
        0.8 * np.exp(-(((X + 0.17) / 0.055) ** 2 + ((Y + 0.23) / 0.04) ** 2))
    cov = fall * (0.35 + 0.65 * lo) + (mid - 0.5) * 0.4 + sm(0.97, 0.6, aos) * 0.35 + sm(0.9, 0.5, ao) * 0.15 - kneel * 0.5
    cov = cov * sm(0.0, 0.09, edge)
    a = sm(0.0, 1.0, (cov - 0.55 + (hf - 0.5) * 1.1 + (hf2 - 1.0) * 0.5) * 9)
    # grit and chips: the scan's own particles, mostly in the fall, dark where they sit proud
    grit = sm(0.74, 0.80, cd + (lo - 0.5) * 0.12) * sm(0.02, 0.2, fall) * (edge > 0.01)
    gc = samp(alb('conc', 2048) / mean('conc'), cu, cv) * np.array([0.50, 0.48, 0.45])
    col = mix(col, gc * (0.75 + 0.5 * (cd[..., None] - 0.74)), grit)
    a = np.maximum(a, (grit > 0.5) * 1.0)
    a[edge < 0.003] = 0
    col = np.clip(col * (0.72 + 0.28 * ao)[..., None], 0.03, 0.9)
    n = nflat(samp(nrm('mdust', 2048), du, dv), 0.6)
    n = nnorm(n + (nflat(samp(nrm('conc', 2048), cu, cv), 1.0) - n) * grit[..., None])
    return col, a, n


# ---------------------------------------------------------------- build
def build():
    K.start()
    os.makedirs(TEX, exist_ok=True)
    K.material('tmp')
    kinds, cases = {}, []
    ncase = NCELL * NCELL
    dent_pool = ['neck'] * 8 + ['crimp'] * 3 + ['bent'] * 2 + ['crushed'] * 3 + [None] * (ncase - 16)
    R.shuffle(dent_pool)
    for k in range(ncase):
        u = R.random(); kinds[k] = BRASS if u < 0.24 else GREY if u < 0.28 else LACQ
        cases.append(make_case(k, dent_pool[k], random.Random(1000 + k)))
    case_params(kinds)
    # --- debris: a few concrete chips in the fall (cases fetch up against them) and grit
    chunks = []
    for i, (x, y, s) in enumerate(((0.205, 0.020, 0.024), (0.285, -0.085, 0.016), (0.045, 0.125, 0.019),
                                   (0.335, -0.150, 0.021), (-0.08, -0.13, 0.013), (-0.36, 0.23, 0.026),
                                   (0.11, -0.235, 0.011), (0.37, 0.20, 0.017), (-0.17, 0.26, 0.010), (0.15, 0.17, 0.009))):
        o = make_chunk('chunk%d' % i, random.Random(300 + i), s)
        o.matrix_world = Matrix.Translation((x, y, -0.0006)) @ Matrix.Rotation(R.uniform(0, 6.28), 4, 'Z')
        chunks.append(o)
        BLOCK.append((Vector((x, y, 0.004)), Vector((x, y, s * 0.45)), s * 0.55))
    g = np.random.default_rng(31)
    for i in range(70):
        if i < 44: x, y = 0.14 + g.normal(0, 0.12), 0.0 + g.normal(0, 0.10)
        else: x, y = g.uniform(-0.41, 0.41), g.uniform(-0.31, 0.31)
        if abs(x) > 0.42 or abs(y) > 0.32: continue
        s = float(g.uniform(0.002, 0.0065)) if i % 5 else float(g.uniform(0.0065, 0.009))
        o = make_chunk('grit%d' % i, random.Random(500 + i), s, sub=1, cuts=1)
        o.matrix_world = Matrix.Translation((x, y, -0.0003)) @ Matrix.Rotation(float(g.uniform(0, 6.28)), 4, 'Z')
        chunks.append(o)
        BLOCK.append((Vector((x, y, s * 0.2)), Vector((x, y, s * 0.3)), s * 0.5))
    # --- drop poses: a clump where the ejected cases landed (a comet to the shooter's right), stragglers rolled away
    active = []
    H = Vector((0.12, 0.04)); dr = Vector((math.cos(math.radians(-30)), math.sin(math.radians(-30))))
    pr = Vector((-dr.y, dr.x))
    kept = []
    for k, o in enumerate(cases):
        M = None
        for _ in range(400):
            u = R.random()
            if u < 0.74:
                t = float(g.beta(1.3, 3.4))
                p = H + dr * (t * 0.34 - 0.03) + pr * R.gauss(0, 0.02 + 0.09 * t)
            elif u < 0.94:                                   # rolled away
                a = R.uniform(-1.2, 1.9); rr = R.uniform(0.17, 0.34)
                p = H + Vector((math.cos(a) * rr, math.sin(a) * rr * 0.8))
            else:                                            # by the shooter's knee
                p = Vector((-0.28 + R.gauss(0, 0.05), -0.06 + R.gauss(0, 0.07)))
            if abs(p.x) > 0.40 or abs(p.y) > 0.30: continue
            M = drop_pose(p.x, p.y, R.uniform(0, 360), CASE_L, CASE_R, CASE_ORG, pitch=R.uniform(-12, 12),
                          spin=R.uniform(0, 360), z=R.uniform(0.002, 0.012))
            if M: break
        if M:
            o.matrix_world = M; kept.append(o); active.append((o, 0.4, 0.45, 0.25, (0.08, 0.35)))
        else:
            bpy.data.objects.remove(o, do_unlink=True)
    simulate(active, chunks)
    final = []
    for o in kept:
        if zmax(o) > HMAX or not inside(o):
            K.log('dropping', o.name, round(zmax(o), 4)); bpy.data.objects.remove(o, do_unlink=True)
        else: final.append(o)
    K.log('cases kept', len(final))
    for o in final:
        o.data.transform(Matrix.Translation((0, 0, -SINK)))
    cases_ob = join(final, 'cases'); rubble = join(chunks, 'rubble')
    gd = G(); vs = gd.verts([(-W_X / 2, -W_Y / 2, DECAL_Z), (W_X / 2, -W_Y / 2, DECAL_Z), (W_X / 2, W_Y / 2, DECAL_Z),
                            (-W_X / 2, W_Y / 2, DECAL_Z)])
    gd.face(vs, [(0, 0), (1, 0), (1, 1), (0, 1)], 'tmp', False); decal = gd.build('dust')
    # --- bake geometry data and composite the scans
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, -SINK)); floor = bpy.context.active_object
    smart_uv(rubble, 0.004)
    dc = bake_data(cases_ob, 2048, ('nrm', 'z', 'ao'), ao_dist=0.015, hide=[decal])
    dc['ao'] = blur(dc['ao'], 0.8)
    ca, cn = composite(2048, cases_fn, dc); del dc
    drb = bake_data(rubble, 1024, ('nrm', 'ao'), ao_dist=0.02, hide=[decal])
    s_rub = uv_scale(rubble)
    ra, rn = composite(1024, lambda U, V, d: rubble_fn(s_rub, U, V, d), drb)
    dd = bake_data(decal, 1024, ('ao',), ao_dist=0.04)
    dd['aos'] = bake_data(decal, 1024, ('ao',), ao_dist=0.008)['ao']
    for k in ('ao', 'aos'): dd[k] = blur(dd[k], 1.2)
    da, dalpha, dn = decal_tex(dd, 2048, int(round(2048 * W_Y / W_X)))
    bpy.data.objects.remove(floor, do_unlink=True)
    for f in os.listdir(TEX):
        os.remove(os.path.join(TEX, f))                                   # earlier rounds' textures
    K.material('cases', alb=save_rgb(ca, 'cases.jpg'), nrm=save_nrm(cn, 'cases_n.jpg'), rough=0.42, metal=0.6)
    K.material('rubble', alb=save_rgb(ra, 'rubble.jpg'), nrm=save_nrm(rn, 'rubble_n.jpg'), rough=0.95)
    p = os.path.join(TEX, 'dust.png')
    Image.fromarray(np.dstack([(np.clip(da, 0, 1) * 255 + 0.5).astype(np.uint8),
                               (np.clip(dalpha, 0, 1) * 255 + 0.5).astype(np.uint8)]), 'RGBA').save(p, optimize=True)
    K.material('dust', alb=p, nrm=save_nrm(dn, 'dust_n.jpg'), rough=0.95, cutout=True)
    for o, key in ((cases_ob, 'cases'), (rubble, 'rubble'), (decal, 'dust')):
        o.data.materials.clear(); o.data.materials.append(K._mats[key])
        o.data.polygons.foreach_set('material_index', [0] * len(o.data.polygons))
        for at in list(o.data.color_attributes): o.data.color_attributes.remove(at)
    return K.finish(NAME, [cases_ob, rubble, decal])


# ---------------------------------------------------------------- previews and the review sheet
def interior_scene():
    """The exported model on a dusty terrazzo-grey floor, lit like a dim room by one window to the left."""
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene; sc.cycles.samples = 48
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.45, 0.43, 0.40, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.12
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, -0.0005))
    fm = bpy.data.materials.new('floor'); fm.use_nodes = True
    b = fm.node_tree.nodes['Principled BSDF']
    t = fm.node_tree.nodes.new('ShaderNodeTexImage')
    t.image = bpy.data.images.load(f'{CC0}/terrazzo_tiles/2k/terrazzo_tiles_diff_2k.jpg')
    mp = fm.node_tree.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (3.0, 3.0, 1)
    tc = fm.node_tree.nodes.new('ShaderNodeTexCoord')
    fm.node_tree.links.new(tc.outputs['UV'], mp.inputs['Vector']); fm.node_tree.links.new(mp.outputs['Vector'], t.inputs['Vector'])
    hs = fm.node_tree.nodes.new('ShaderNodeHueSaturation'); hs.inputs['Saturation'].default_value = 0.45
    hs.inputs['Value'].default_value = 0.8
    fm.node_tree.links.new(t.outputs['Color'], hs.inputs['Color']); fm.node_tree.links.new(hs.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 0.75
    bpy.context.active_object.data.materials.append(fm)
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.2; ld.size_y = 1.4; ld.energy = 110
    ld.color = (0.92, 0.95, 1.0)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-1.6, 0.4, 1.1); lo.rotation_euler = (Vector((0.1, 0, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    return sc, cam


def render_views():
    sc, cam = interior_scene()
    for tag, loc, tgt, lens, res in (('close', (0.05, -0.30, 0.16), (0.14, 0.02, 0.0), 50, (1100, 760)),
                                     ('wide', (0.0, -1.05, 0.95), (0.02, 0.0, 0.0), 40, (1100, 760)),
                                     ('macro', (0.22, -0.19, 0.11), (0.17, 0.02, 0.004), 60, (1100, 760))):
        cam.data.lens = lens
        sc.render.resolution_x, sc.render.resolution_y = res
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(K.PREVIEWS, f'{NAME}_{tag}.png')
        bpy.ops.render.render(write_still=True)


def review():
    os.makedirs(REVIEW, exist_ok=True)
    left = [Image.open(os.path.join(K.PREVIEWS, f'{NAME}_{v}.png')).convert('RGB') for v in ('close', 'macro', 'wide')]
    Wl = 960; colh = sum(int(im.height * Wl / im.width) for im in left)
    refs = [('Metal015 steel (ambientCG)', SCANS['steel'][0]), ('Metal042B brass (ambientCG)', SCANS['brass'][0]),
            ('Metal048C brass (ambientCG)', SCANS['brass2'][0]), ('Metal046B dark steel / soot (ambientCG)', SCANS['gun'][0]),
            ('concrete_debris (Poly Haven)', f'{CC0}/concrete_debris/preview.png'),
            ('moon_dusted_04 dust (Poly Haven)', SCANS['mdust'][0]),
            ('granular_concrete grit (Poly Haven)', SCANS['gran'][0])]
    rw = 360; rh = colh // len(refs)
    sheet = Image.new('RGB', (Wl + rw, colh), (24, 24, 24)); dr = ImageDraw.Draw(sheet)
    y = 0
    labs = ('render: close, crouched', 'render: macro', 'render: standing view')
    for im, lab in zip(left, labs):
        h = int(im.height * Wl / im.width); sheet.paste(im.resize((Wl, h)), (0, y))
        dr.text((8, y + 6), lab, fill=(255, 255, 255)); y += h
    for i, (lab, p) in enumerate(refs):
        if not os.path.exists(p): continue
        im = Image.open(p).convert('RGB')
        c = im.resize((rw, rh - 4)) if p.endswith('preview.png') else \
            im.crop((0, 0, im.width // 2, im.height // 2)).resize((rw, rh - 4))
        sheet.paste(c, (Wl, i * rh)); dr.text((Wl + 6, i * rh + 4), lab, fill=(255, 255, 255))
    out = os.path.join(REVIEW, f'{NAME}_vs_ref.jpg'); sheet.save(out, quality=88)
    K.log('review', out)


if __name__ == '__main__':
    if 'preview' in sys.argv:
        render_views(); review()
    else:
        print(build())
