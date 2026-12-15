# furn_war_slab_fallen: a broken piece of reinforced-concrete ceiling slab (~2.8 x 2.0 m, 17 cm with its plaster and
# screed) that fell ceiling-side down and lies tilted: its low edge on the floor (towards +y), its high edge (towards -y,
# the front) propped ~1 m up on a heap of crushed debris. It cracked through on landing: the two halves still hang on the
# rebar, the crack open a little on the underside. The underside keeps the old ceiling plaster and its faded blue-grey
# paint, peeled and fallen off in places (hacked concrete soffit, spalled cover with the bottom rebar mesh showing); the
# broken edges are fractures (different top and bottom outlines, conchoidal facets, aggregate, chipped lips) with bent,
# snapped, rusty rebar; the top is rough slab concrete with patches of screed, dusty. Debris and dust heaped where it
# meets the floor and under the propped edge.
#
# Round 2 (Art/hq/STYLE.md): every visible surface is a CC0 photo scan (python3 /home/claude/cc0/cc0.py):
#   PaintedPlaster015 (ambientCG)  faded painted ceiling plaster      hacked_concrete  soffit where the plaster fell off
#   Plaster002 (ambientCG)         fresh broken gypsum at plaster edge cracked_concrete crack lines in the plaster
#   concrete_floor_damaged_01      water-stain mottling (as a mask)   gravel_concrete  screed
#   rough_concrete                 slab top under the screed, fracture relief (its displacement drives geometry)
#   Gravel030 (ambientCG)          broken aggregate (fracture faces), crushed debris  rock_embedded_concrete  aggregate
#   rubble                         debris heap                         sandy_gravel     dust
#   rust_coarse_01                 rebar
# Procedural noise is used only as masks between scans and to shape geometry.
# Run: /home/claude/bvenv/bin/python Art/hq/build_slab_fallen.py            (textures + build + export)
#      /home/claude/bvenv/bin/python Art/hq/build_slab_fallen.py --review   (review renders + side-by-side)
import math, os, sys, subprocess
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
import hq_kit as K
from mathutils import Vector, Matrix, geometry as G, noise as MN

NAME = 'furn_war_slab_fallen'
TEX = 'Art/hq_textures/slab_fallen'
CC0 = '/home/claude/cc0/assets'
REVIEW = '/mnt/project-files/relic_shop/hq/review/' + NAME + '_vs_ref.jpg'
PH = ['hacked_concrete', 'cracked_concrete', 'concrete_floor_damaged_01', 'gravel_concrete', 'rough_concrete',
      'rock_embedded_concrete', 'rubble', 'sandy_gravel', 'rust_coarse_01']
ACG = ['PaintedPlaster015', 'Plaster002', 'Gravel030']

# layers along the slab normal w (w = 0: the concrete soffit, the old ceiling side)
T_PL = 0.014     # ceiling plaster (w < 0)
T_C = 0.130      # concrete
T_SC = 0.028     # screed
TILT = math.radians(27.0)
HINGE = math.radians(4.5)
# atlas over slab-local x in [AX0, AX0+AXS], y in [AY0, AY0+AYS]
AX0, AXS, AY0, AYS = -1.5, 3.0, -0.2, 2.45
AW, AH = 2048, 1672


def AUt(x, y):  # top face
    return ((x - AX0) / AXS, (y - AY0) / AYS)


def AUb(x, y):  # bottom face (u mirrored so the tangent frame stays right-handed seen from below)
    return ((AX0 + AXS - x) / AXS, (y - AY0) / AYS)


# ----------------------------------------------------------------------------------------------------------------
# scans
# ----------------------------------------------------------------------------------------------------------------
def scan_path(a, kind, res='2k'):
    if a in ACG:
        k = {'diff': 'Color', 'nor_gl': 'NormalGL', 'disp': 'Displacement'}[kind]
        R = res.upper()
        return f'{CC0}/{a}/{R}-JPG/{a}_{R}-JPG_{k}.jpg'
    return f'{CC0}/{a}/{res}/{a}_{kind}_{res}.jpg'


def ensure_scans():
    for a in PH + ACG:
        for _ in range(3):
            if all(os.path.exists(scan_path(a, k)) for k in ('diff', 'nor_gl', 'disp')): break
            subprocess.run(['python3', '/home/claude/cc0/cc0.py', 'get', a, '2k'])


_cache = {}


def load(a, kind='diff', gray=False):
    key = (a, kind, gray)
    if key not in _cache:
        im = Image.open(scan_path(a, kind))
        im = im.convert('L' if gray else 'RGB')
        _cache[key] = np.asarray(im, dtype=np.float32) / 255.0
    return _cache[key]


def samp(img, U, V, scale, ou=0.0, ov=0.0):
    """Bilinear wrapped sample of a scan at metres (U right, V up), `scale` metres per repeat."""
    H, W = img.shape[:2]
    x = ((U / scale + ou) % 1.0) * W - 0.5
    y = ((1.0 - (V / scale + ov)) % 1.0) * H - 0.5
    x0 = np.floor(x).astype(np.int64); y0 = np.floor(y).astype(np.int64)
    fx = (x - x0).astype(np.float32); fy = (y - y0).astype(np.float32)
    if img.ndim == 3: fx = fx[..., None]; fy = fy[..., None]
    x0 %= W; y0 %= H; x1 = (x0 + 1) % W; y1 = (y0 + 1) % H
    return (img[y0, x0] * (1 - fx) + img[y0, x1] * fx) * (1 - fy) + (img[y1, x0] * (1 - fx) + img[y1, x1] * fx) * fy


def spec(n, m, beta, rng, fmin=1.0, fmax=None):
    """Periodic noise (mask), amplitude ~ f^-beta, zero mean, unit std."""
    w = rng.standard_normal((n, m))
    F = np.fft.rfft2(w)
    fy = np.fft.fftfreq(n)[:, None] * n; fx = np.fft.rfftfreq(m)[None, :] * m
    f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1
    a = f ** (-beta); a[f < fmin] = 0
    if fmax: a *= np.exp(-np.maximum(0, f - fmax) / (0.25 * fmax))
    r = np.fft.irfft2(F * a, s=(n, m))
    return ((r - r.mean()) / (r.std() + 1e-9)).astype(np.float32)


def blur(a, r):
    if a.ndim == 3: return np.stack([blur(a[..., k], r) for k in range(a.shape[2])], -1)
    n, m = a.shape
    fy = np.fft.fftfreq(n)[:, None]; fx = np.fft.rfftfreq(m)[None, :]
    g = np.exp(-2 * (math.pi * r) ** 2 * (fx * fx + fy * fy))
    return np.fft.irfft2(np.fft.rfft2(a) * g, s=(n, m)).astype(np.float32)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    t = np.asarray(t, np.float32)
    if t.ndim == 2 and np.ndim(a) == 3: t = t[..., None]
    return a * (1 - t) + b * t


def lum(a):
    return a @ np.array([0.3, 0.59, 0.11], np.float32)


def desat(a, k):
    l = lum(a)[..., None]
    return l + (a - l) * k


def match(a, ref_mean, k=1.0):
    """Shift a scan's mean colour towards ref_mean (keeps its detail)."""
    m = a.reshape(-1, 3).mean(0)
    return a + (np.array(ref_mean, np.float32) - m) * k


def save_jpg(a, p, q=88, size=None):
    im = Image.fromarray((np.clip(a, 0.02, 0.98) * 255 + 0.5).astype(np.uint8), 'RGB')
    if size and im.size != size: im = im.resize(size, Image.LANCZOS)
    im.save(p, quality=q)


def ndec(c): return c * 2.0 - 1.0


def nenc(n):
    n = n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
    return n * 0.5 + 0.5


def nflat(n, k):
    """Scale a decoded normal map's slope by k."""
    o = n.copy(); o[..., 0] *= k; o[..., 1] *= k
    return o


# ----------------------------------------------------------------------------------------------------------------
# mask fields over slab-local 2D (shared by geometry and atlases so they agree)
# ----------------------------------------------------------------------------------------------------------------
FX0, FXS, FY0, FYS = -1.7, 3.4, -0.4, 2.8


class Field:
    def __init__(self, rng, beta, fmax, n=512):
        self.a = spec(n, n, beta, rng, 1, fmax)
        self.n = n

    def __call__(self, P):
        n = self.n
        x = (P[..., 0] - FX0) / FXS * n - 0.5; y = (P[..., 1] - FY0) / FYS * n - 0.5
        x0 = np.floor(x).astype(np.int64); y0 = np.floor(y).astype(np.int64)
        fx = (x - x0).astype(np.float32); fy = (y - y0).astype(np.float32)
        x0 %= n; y0 %= n; x1 = (x0 + 1) % n; y1 = (y0 + 1) % n
        a = self.a
        return (a[y0, x0] * (1 - fx) + a[y0, x1] * fx) * (1 - fy) + (a[y1, x0] * (1 - fx) + a[y1, x1] * fx) * fy


def seg_dist(P, A, B, chunk=3000):
    """Min distance of points P (K,2) to segments A->B (N,2), and the index of the nearest segment."""
    d = B - A; L2 = np.maximum((d * d).sum(1), 1e-12)
    out = np.empty(len(P), np.float32); idx = np.empty(len(P), np.int64)
    for s in range(0, len(P), chunk):
        Q = P[s:s + chunk]
        t = np.clip(((Q[:, None, :] - A[None]) * d[None]).sum(2) / L2[None], 0, 1)
        q = A[None] + t[..., None] * d[None]
        D = ((Q[:, None, :] - q) ** 2).sum(2)
        idx[s:s + chunk] = D.argmin(1); out[s:s + chunk] = np.sqrt(D.min(1))
    return out, idx


def inside(P, poly):
    A = poly; B = np.roll(poly, -1, 0)
    px, py = P[:, 0:1], P[:, 1:2]
    yi, yj, xi, xj = A[None, :, 1], B[None, :, 1], A[None, :, 0], B[None, :, 0]
    c = ((yi > py) != (yj > py)) & (px < (xj - xi) * (py - yi) / np.where(yj - yi == 0, 1e-12, yj - yi) + xi)
    return (c.sum(1) % 2) == 1


class Fields:
    """Where the plaster is, where the cover concrete spalled off, where the screed is, chipped top lips."""
    def __init__(self, outer, crack, seed=5):
        rng = np.random.default_rng(seed)
        self.N = [Field(rng, 1.9, 9), Field(rng, 1.5, 14), Field(rng, 1.6, 10), Field(rng, 1.5, 16), Field(rng, 1.7, 9),
                  Field(rng, 1.5, 18), Field(rng, 1.2, 40), Field(rng, 1.3, 30)]
        self.outer = outer; self.crack = crack
        self.oA, self.oB = outer, np.roll(outer, -1, 0)
        self.cA, self.cB = crack[:-1], crack[1:]
        self.rc = load('rough_concrete', 'disp', True)

    def dists(self, P):
        dO, _ = seg_dist(P, self.oA, self.oB)
        dC, _ = seg_dist(P, self.cA, self.cB)
        return dO, dC

    def eval(self, P, dO=None, dC=None):
        if dO is None: dO, dC = self.dists(P)
        N = [f(P) for f in self.N]
        dE = np.minimum(dO, dC)
        # ceiling plaster: lost along the broken edges (a varying band), round the crack, and in a few big flakes
        sP = (0.78 + 0.22 * N[0] - 0.85 * np.exp(-dE / (0.07 + 0.04 * np.clip(N[1], -1, 2)))
              - 0.30 * np.exp(-dC / 0.10) - 0.22 * smooth(1.1, 1.8, N[2]))
        plaster = smooth(0.47, 0.53, sP)
        # cover concrete spalled off the soffit along stretches of the outer edges (shows the bottom mesh)
        sS = np.exp(-dO / (0.05 + 0.05 * np.clip(N[3] + 1, 0, 3))) * (0.45 + 0.55 * N[4]) + 0.35 * np.exp(-dC / 0.025)
        spall = smooth(0.42, 0.62, sS)
        rcv = samp(self.rc, P[..., 0], P[..., 1], 0.7, 0.3, 0.1)
        spall_d = spall * np.clip(0.032 + 0.016 * (rcv - 0.5) * 2 + 0.006 * N[6], 0.012, 0.05)
        # screed: patchy, broken back from the edges
        sT = 0.80 + 0.12 * N[5] - 0.9 * np.exp(-dE / (0.008 + 0.05 * np.clip(N[2] + 0.4, 0, 2.2) ** 2)) - 0.25 * np.exp(-dC / (0.01 + 0.04 * np.clip(N[3] + 0.5, 0, 2)))
        screed = smooth(0.47, 0.53, sT)
        # chipped top lip of the fracture
        sK = np.exp(-dE / 0.03) * (0.4 + 0.5 * N[7])
        chip = smooth(0.35, 0.55, sK) * (0.010 + 0.012 * rcv)
        return dict(plaster=plaster, spall=spall, spall_d=spall_d, screed=screed, chip=chip, dO=dO, dC=dC, dE=dE,
                    N=N, rcv=rcv, sP=sP, sT=sT)


# ----------------------------------------------------------------------------------------------------------------
# outline: chains of fractal broken edge (shared by the two halves along the crack)
# ----------------------------------------------------------------------------------------------------------------
def frac_line(a, b, rng, minlen, big=0.10, small=0.17):
    a = np.array(a, float); b = np.array(b, float)
    d = b - a; L = np.linalg.norm(d)
    if L < minlen: return [a]
    perp = np.array([-d[1], d[0]]) / L
    m = (a + b) / 2 + perp * L * rng.uniform(-1, 1) * (big if L > 0.25 else small) + d * rng.uniform(-0.1, 0.1)
    return frac_line(a, m, rng, minlen, big, small) + frac_line(m, b, rng, minlen, big, small)


def chain(ctrl, rng, minlen=0.014, big=0.10, small=0.17):
    pts = []
    for i in range(len(ctrl) - 1): pts += frac_line(ctrl[i], ctrl[i + 1], rng, minlen, big, small)
    pts.append(np.array(ctrl[-1], float))
    return np.array(pts)


CR = (1.38, 0.97); CL = (-1.36, 1.04)
CHAINS = {
    'low': [(-1.30, 0.03), (-0.55, -0.01), (0.35, 0.05), (1.34, -0.02)],
    'r1': [(1.34, -0.02), (1.42, 0.50), CR],
    'r2': [CR, (1.31, 1.42), (1.20, 1.97)],
    'high': [(1.20, 1.97), (0.62, 2.03), (0.30, 1.83), (-0.12, 1.80), (-0.42, 2.00), (-1.12, 1.94)],
    'l2': [(-1.12, 1.94), (-1.28, 1.42), CL],
    'l1': [CL, (-1.40, 0.52), (-1.30, 0.03)],
    'crack': [CR, (0.85, 1.06), (0.30, 0.98), (-0.25, 1.09), (-0.80, 0.99), CL],
}


def per1d(n, rng, cut, amp=1.0):
    m = max(n, 4)
    F = np.fft.rfft(rng.standard_normal(m))
    f = np.arange(len(F)); F[f > cut] = 0; F[0] = 0
    r = np.fft.irfft(F, m)[:n]
    return r / (r.std() + 1e-9) * amp


def make_chains(rng):
    C = {}
    for k, ctrl in CHAINS.items():
        ctrl = [(x * 0.96, y * 0.86) for x, y in ctrl]
        if k == 'crack': C[k] = chain(ctrl, rng, 0.015, 0.06, 0.14)
        else: C[k] = chain(ctrl, rng, 0.017, 0.09, 0.16)
    return C


def chain_attrs(P, rng, kind, K_):
    """Per-point fracture attributes along a chain, in the physical frame (normal = right of the chain direction).
    slant: top outline offset; off[k]: ring offsets (conchoidal facets + scan relief)."""
    n = len(P)
    t = np.gradient(P, axis=0); t /= np.linalg.norm(t, axis=1)[:, None]
    nrm = np.stack([t[:, 1], -t[:, 0]], 1)
    seg = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]
    rc = load('rough_concrete', 'disp', True); ag = load('Gravel030', 'disp', True)
    crack = kind == 'crack'
    slant = per1d(n, rng, max(2, n // 40), 0.012 if crack else 0.022) + (0 if crack else rng.uniform(-0.01, 0.01))
    hinge = np.clip(0.5 + per1d(n, rng, max(2, n // 25), 0.18), 0.15, 0.85)
    facet = per1d(n, rng, max(2, n // 18), 0.006 if crack else 0.011)
    chunky = per1d(n, rng, max(2, n // 30), 0.004 if crack else 0.009)
    off = []
    for k in range(K_ + 1):
        tt = k / K_
        tri = 1 - np.abs(tt - hinge) / np.maximum(hinge, 1 - hinge)
        wv = T_C * tt
        rel = (samp(rc, seg, np.full(n, wv), 0.55, 0.2, 0.6) - 0.5) * 0.016 + (samp(ag, seg, np.full(n, wv), 0.35, 0.7, 0.2) - 0.5) * 0.006
        o = facet * tri + chunky * np.sin(math.pi * tt) + rel * math.sin(math.pi * min(1, tt * 1.15 + 0.05))
        off.append(o)
    return dict(P=P, nrm=nrm, seg=seg, slant=slant, off=np.array(off))


# ----------------------------------------------------------------------------------------------------------------
class SM:
    """Mesh with shared vertices and per-corner UVs."""
    def __init__(self):
        self.v, self.f, self.uv, self.m, self.s = [], [], [], [], []

    def vert(self, p):
        self.v.append(tuple(float(c) for c in p)); return len(self.v) - 1

    def verts(self, A):
        b = len(self.v); self.v += [tuple(map(float, p)) for p in A]; return list(range(b, b + len(A)))

    def face(self, idx, uvs, mat, smooth=True):
        self.f.append(tuple(idx)); self.uv.append([tuple(map(float, u)) for u in uvs]); self.m.append(mat); self.s.append(smooth)

    def transform(self, M):
        if not self.v: return
        V = np.array(self.v); V = V @ np.array(M.to_3x3()).T + np.array(M.translation)
        self.v = [tuple(p) for p in V]

    def build(self, name, sharp=50):
        keys = list(dict.fromkeys(self.m))
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        uvl = me.uv_layers.new(name='UVMap')
        flat = [c for uvs in self.uv for u in uvs for c in u]
        uvl.data.foreach_set('uv', flat)
        for k in keys: me.materials.append(K._mats[k])
        me.polygons.foreach_set('material_index', [keys.index(m) for m in self.m])
        me.polygons.foreach_set('use_smooth', self.s)
        me.validate(clean_customdata=False)
        bm = bmesh.new(); bm.from_mesh(me)
        loose = [v for v in bm.verts if not v.link_faces]
        if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(sharp): e.smooth = False
        bm.to_mesh(me); bm.free(); me.update()
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        return ob


# ----------------------------------------------------------------------------------------------------------------
# the slab halves
# ----------------------------------------------------------------------------------------------------------------
KR = 8


def piece_outline(A, spec_):
    """Concatenate chains (name, reversed) into a CCW outline with per-point physical attributes."""
    P, nrm, slant, off, sign = [], [], [], [], []
    for name, rev in spec_:
        a = A[name]
        idx = np.arange(len(a['P']))
        if rev: idx = idx[::-1]
        idx = idx[:-1]
        s = -1.0 if rev else 1.0      # outward normal = s * physical normal (right of chain direction)
        P.append(a['P'][idx]); nrm.append(a['nrm'][idx]); slant.append(a['slant'][idx]); off.append(a['off'][:, idx])
        sign.append(np.full(len(idx), s))
    return dict(P=np.concatenate(P), nrm=np.concatenate(nrm), slant=np.concatenate(slant), off=np.concatenate(off, 1),
                sign=np.concatenate(sign))


def build_piece(sm, O, F, rng, mats):
    """One slab half from its outline O (dict from piece_outline)."""
    P = O['P']; N = len(P)
    A, B = P, np.roll(P, -1, 0)
    area = 0.5 * np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1])
    assert area > 0, 'outline must be CCW'
    # interior points: a coarse jittered grid, plus a fine one where a mask changes (crisp plaster / screed steps)
    pts = []
    for s, coarse in ((0.034, True), (0.017, False)):
        xs = np.arange(P[:, 0].min() - s, P[:, 0].max() + s, s); ys = np.arange(P[:, 1].min() - s, P[:, 1].max() + s, s)
        G2 = np.stack(np.meshgrid(xs, ys), -1).reshape(-1, 2)
        if not coarse: G2 = G2 + s * 0.5
        G2 = G2 + rng.uniform(-0.3, 0.3, G2.shape) * s
        G2 = G2[inside(G2, P)]
        d, _ = seg_dist(G2, A, B)
        G2 = G2[d > s * 0.6]
        if not coarse:
            f = F.eval(G2)
            band = (np.abs(f['sP'] - 0.5) < 0.06) | (np.abs(f['sT'] - 0.5) < 0.06) | ((f['spall'] > 0.03) & (f['spall'] < 0.97)) | (d[d > s * 0.6] < 0.06)
            G2 = G2[band]
        pts.append(G2)
    G2 = np.concatenate(pts)
    res = G.delaunay_2d_cdt([Vector(p) for p in P] + [Vector(p) for p in G2], [], [list(range(N))], 1, 2e-4, True)
    V2 = np.array([tuple(v) for v in res[0]]); tris = [tuple(f) for f in res[2]]
    out_of = {}
    for i, o in enumerate(res[3]):
        for j in o:
            if j < N: out_of[j] = i
    ring_idx = np.array([out_of[j] for j in range(N)])
    nv = len(V2)
    f = F.eval(V2)
    d, near = seg_dist(V2, A, B)
    hv = samp(load('hacked_concrete', 'disp', True), V2[:, 0], V2[:, 1], 1.0, 0.21, 0.33)
    w0 = -T_PL * f['plaster'] + f['spall_d'] + 0.002 * (hv - 0.5) * (1 - f['plaster'])
    gv = samp(load('gravel_concrete', 'disp', True), V2[:, 0], V2[:, 1], 1.0, 0.1, 0.5)
    rv = f['rcv']
    w1 = T_C + T_SC * f['screed'] - f['chip'] + 0.0025 * (gv - 0.5) * f['screed'] + 0.005 * (rv - 0.5) * (1 - f['screed'])
    # the top outline leans in or out of the bottom one (oblique fracture): shift top-face vertices near the edge
    phys = O['nrm'] * O['sign'][:, None]          # outward normal
    sl = O['slant'] * O['sign']                     # slant along the outward normal
    fall = np.clip(1 - d / 0.09, 0, 1) ** 2
    P1 = V2 + phys[near] * (sl[near] * fall)[:, None]
    P1[ring_idx] = P + phys * sl[:, None]
    i0 = sm.verts(np.c_[V2, w0]); i1 = sm.verts(np.c_[P1, w1])
    for t in tris:
        sm.face([i1[k] for k in t], [AUt(*V2[k]) for k in t], mats['top'])
        r = t[::-1]
        sm.face([i0[k] for k in r], [AUb(*V2[k]) for k in r], mats['bot'])
    # fracture walls: rings from the bottom outline to the top outline
    seg = np.r_[0, np.cumsum(np.linalg.norm(B - A, axis=1))]
    rings = []
    for k in range(KR + 1):
        if k == 0: rings.append([i0[j] for j in ring_idx]); continue
        if k == KR: rings.append([i1[j] for j in ring_idx]); continue
        t = k / KR
        ww = w0[ring_idx] * (1 - t) + w1[ring_idx] * t
        p = P + phys * (sl * t)[:, None] + O['nrm'] * O['off'][k][:, None]   # physical offsets: the crack lips match
        rings.append(sm.verts(np.c_[p, ww]))
    US = 0.55
    for k in range(KR):
        for j in range(N):
            j2 = (j + 1) % N
            a, b, c2, d2 = rings[k][j], rings[k][j2], rings[k + 1][j2], rings[k + 1][j]
            ua, ub = seg[j] / US, seg[j + 1] / US
            sm.face([a, b, c2, d2], [(ua, sm.v[a][2] / US), (ub, sm.v[b][2] / US), (ub, sm.v[c2][2] / US), (ua, sm.v[d2][2] / US)], mats['wall'])
    K.log('piece: %d face verts, %d tris, outline %d' % (nv, len(tris), N))
    return dict(V2=V2, w0=w0, w1=w1, f=f)


def slab_matrix():
    c, s = math.cos(TILT), math.sin(TILT)
    U = Vector((1, 0, 0)); V = Vector((0, c, s)); W = U.cross(V)          # low edge at the front, top faces the front
    B = Matrix((U, V, W)).transposed().to_4x4()
    roll = Matrix.Rotation(math.radians(-1.5), 4, V)                       # one end of the propped edge higher
    return Matrix.Rotation(math.radians(3), 4, 'Z') @ roll @ B


def hinge_matrix(C):
    """Local rotation of the high half about the crack line at the top surface: it sags, the crack opens below."""
    a = np.array(C['crack'][0]); b = np.array(C['crack'][-1])
    ax = Vector((b[0] - a[0], b[1] - a[1], 0)).normalized()
    piv = Vector((a[0], a[1], T_C + T_SC))
    for sgn in (1, -1):
        R = Matrix.Translation(piv) @ Matrix.Rotation(sgn * HINGE, 4, ax) @ Matrix.Translation(-piv)
        test = R @ Vector((0.0, 1.9, T_C + T_SC))
        if test.z < T_C + T_SC: return R @ Matrix.Translation((0, 0.012, 0))     # and pulled apart a little
    raise RuntimeError('hinge')


# ----------------------------------------------------------------------------------------------------------------
# rebar
# ----------------------------------------------------------------------------------------------------------------
def tube(sm, pts, r, mat, seg=6, cap=True):
    pts = [Vector(p) for p in pts]
    if len(pts) < 2: return
    t0 = (pts[1] - pts[0]).normalized()
    ref = Vector((0, 0, 1)) if abs(t0.z) < 0.9 else Vector((1, 0, 0))
    nrm = t0.cross(ref).normalized()
    rings = []; s = 0.0; prev = t0
    for i, p in enumerate(pts):
        if i > 0: s += (p - pts[i - 1]).length
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])
        if t.length < 1e-9: t = prev
        t = t.normalized()
        ax = prev.cross(t)
        if ax.length > 1e-6: nrm = Matrix.Rotation(prev.angle(t), 3, ax.normalized()) @ nrm
        nrm = (nrm - t * nrm.dot(t)).normalized(); b = t.cross(nrm); prev = t
        rings.append(([sm.vert(p + (nrm * math.cos(2 * math.pi * k / seg) + b * math.sin(2 * math.pi * k / seg)) * r)
                       for k in range(seg)], s / 0.15))
    for i in range(len(rings) - 1):
        (ra, va), (rb, vb) = rings[i], rings[i + 1]
        for k in range(seg):
            k2 = (k + 1) % seg; u0, u1 = k / seg * 0.2, (k + 1) / seg * 0.2
            sm.face([ra[k], ra[k2], rb[k2], rb[k]], [(u0, va), (u1, va), (u1, vb), (u0, vb)], mat)
    if cap:
        for (rl, v), rev in ((rings[-1], False), (rings[0], True)):
            idx = rl[::-1] if rev else rl
            sm.face(idx, [(0.5 + 0.02 * math.cos(2 * math.pi * k / seg), v + 0.02 * math.sin(2 * math.pi * k / seg)) for k in range(seg)], mat, False)


def build_rebar(sm, rng, polys, F, mats_world, floor_z):
    """Bottom mesh (10 mm, ~20 cm) and top mesh (8 mm, ~25 cm). Only what shows: in spalled hollows, across the open
    crack, and out of the broken edges, snapped at random lengths and bent by one smooth field so a protruding piece of
    mesh bends together."""
    oA, oB = F.oA, F.oB
    polyA, polyB = polys
    MA, MB = mats_world
    Fd = Field(np.random.default_rng(91), 1.6, 8)
    Fl = Field(np.random.default_rng(92), 1.6, 8)
    bars = []
    x0, x1, y0, y1 = -1.75, 1.75, -0.45, 2.45
    for v in np.arange(0.06, 2.0, 0.195): bars.append(('x', v + rng.uniform(-0.025, 0.025), 0.030, 0.0050))
    for u in np.arange(-1.33, 1.4, 0.2): bars.append(('y', u + rng.uniform(-0.025, 0.025), 0.041, 0.0050))
    for v in np.arange(0.15, 2.0, 0.25): bars.append(('x', v + rng.uniform(-0.03, 0.03), T_C - 0.040, 0.0042))
    for u in np.arange(-1.25, 1.4, 0.25): bars.append(('y', u + rng.uniform(-0.03, 0.03), T_C - 0.030, 0.0042))
    step = 0.011
    count = 0
    for axis, c0, w, r in bars:
        L0, L1 = (x0, x1) if axis == 'x' else (y0, y1)
        n = int((L1 - L0) / step)
        s = L0 + (L1 - L0) * np.arange(n + 1) / n
        P = np.stack([s, np.full_like(s, c0)], 1) if axis == 'x' else np.stack([np.full_like(s, c0), s], 1)
        P = P + np.stack([per1d(n + 1, rng, 6, 0.002), per1d(n + 1, rng, 6, 0.002)], 1)
        inA = inside(P, polyA); inB = inside(P, polyB); ins = inA | inB
        dAo, _ = seg_dist(P, polyA, np.roll(polyA, -1, 0)); dBo, _ = seg_dist(P, polyB, np.roll(polyB, -1, 0))
        sideB = np.where(ins, inB, dBo < dAo)
        dO, _ = seg_dist(P, oA, oB)
        dC, _ = seg_dist(P, F.cA, F.cB)
        f = F.eval(P, dO, dC)
        if w < T_C / 2:
            surf = -T_PL * f['plaster'] + f['spall_d']
            exposed_in = ins & (surf > w - r * 0.4)
            gap = ins & (dC < 0.03)
        else:
            surf = T_C + T_SC * f['screed'] - f['chip']
            exposed_in = ins & (surf < w + r * 0.4)
            gap = np.zeros_like(ins)
        out = ~ins
        keep = exposed_in | gap
        # snapped lengths at each protruding end
        i = 0
        while i <= n:
            if out[i]:
                j = i
                while j + 1 <= n and out[j + 1]: j += 1
                run = list(range(i, j + 1))
                for anchor, idxs in ((i > 0 and ins[i - 1], run), (j < n and ins[j + 1], run[::-1])):
                    if not anchor: continue
                    u = rng.random()
                    Lout = rng.uniform(0.0, 0.03) if u < 0.35 else rng.uniform(0.04, 0.14) if u < 0.80 else rng.uniform(0.15, 0.28) if u < 0.97 else rng.uniform(0.30, 0.40)
                    for k in idxs:
                        if dO[k] > Lout: break
                        keep[k] = True
                i = j + 1
            else:
                i += 1
        k_idx = np.where(keep)[0]
        if len(k_idx) == 0: continue
        runs = np.split(k_idx, np.where(np.diff(k_idx) > 1)[0] + 1)
        for run in runs:
            a = run[0] if out[run[0]] else max(0, run[0] - 3)       # anchor 3 cm into the concrete, never into air
            b = run[-1] if out[run[-1]] else min(n, run[-1] + 3)
            if a > 0 and out[a - 1] is False: pass
            ids = list(range(a, b + 1))
            if len(ids) < 3: continue
            pts = []
            for k in ids:
                p = P[k]
                dd = float(dO[k]) if out[k] else 0.0
                droop = max(0.15, 0.7 + 0.8 * Fd(p[None])[0])
                lat = 0.8 * Fl(p[None])[0]
                ww = w - droop * dd ** 1.5
                q = p.copy()
                if out[k]:
                    _, ni = seg_dist(p[None], oA, oB)
                    tdir = oB[ni[0]] - oA[ni[0]]; tdir = tdir / np.linalg.norm(tdir)
                    q = q + tdir * lat * dd * dd
                Mw = MB if sideB[k] else MA
                pts.append(Mw @ Vector((q[0], q[1], ww)))
            # keep the bar's length when it bends, then let the floor stop it
            L = [float(np.linalg.norm(P[ids[i2 + 1]] - P[ids[i2]])) for i2 in range(len(ids) - 1)]
            for i2 in range(1, len(pts)):
                dv = pts[i2] - pts[i2 - 1]
                if dv.length > 1e-9 and out[ids[i2]]: pts[i2] = pts[i2 - 1] + dv.normalized() * L[i2 - 1]
            # sharp kinks where a bar was bent over the broken edge (snapped bars stay straighter)
            for end in (0, 1):
                seq = list(range(len(pts))) if end == 1 else list(range(len(pts) - 1, -1, -1))
                prot = [q for q in seq if out[ids[q]]]
                if len(prot) < 4 or rng.random() > 0.6: continue
                kq = prot[min(len(prot) - 2, int(rng.uniform(0.15, 0.6) * len(prot)))]
                pos = seq.index(kq)
                tip = seq[pos + 1:]
                c0 = pts[kq].copy()
                tdir = (pts[tip[0]] - c0).normalized()
                ax = tdir.cross(Vector((0, 0, -1)))
                if ax.length < 1e-3: continue
                ax = (ax.normalized() + Vector(rng.normal(0, 0.5, 3))).normalized()
                Rk = Matrix.Rotation(math.radians(rng.uniform(15, 70)), 3, ax)
                for q in tip: pts[q] = c0 + Rk @ (pts[q] - c0)
            for p in pts:
                if p.z < floor_z + r: p.z = floor_z + r
            tube(sm, pts, r, 'rust', 6)
            count += 1
    K.log('rebar runs', count)


# ----------------------------------------------------------------------------------------------------------------
# debris
# ----------------------------------------------------------------------------------------------------------------
def hull2d(P):
    P = sorted(map(tuple, P))
    if len(P) < 3: return np.array(P)
    def cross(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for p in P:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(P):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return np.array(lo[:-1] + up[:-1])


def _refine_displace(bm, rng, size, flat_tags, amp_scan, amp_noise):
    """Subdivide to an edge length that suits the size, then roughen the broken faces with the rough_concrete scan."""
    target = max(0.02, size * 0.2)
    for _ in range(3):
        big = [e for e in bm.edges if e.calc_length() > target]
        if not big: break
        bmesh.ops.subdivide_edges(bm, edges=big, cuts=1, use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.normal_update()
    flat = set()
    for f in bm.faces:
        if f[flat_tags] in (1, 2):
            for v in f.verts: flat.add(v)
    rc = load('rough_concrete', 'disp', True)
    ou, ov = rng.uniform(0, 1, 2); sd = Vector(rng.uniform(0, 100, 3))
    for v in bm.verts:
        h = float(samp(rc, np.array(v.co.x + v.co.z * 0.7), np.array(v.co.y - v.co.z * 0.4), 0.45, ou, ov)) - 0.5
        nn = MN.noise(v.co * (5.0 / size) + sd) * 0.6 + MN.noise(v.co * (13.0 / size) + sd) * 0.3
        d = h * amp_scan + nn * amp_noise
        if v in flat: d *= 0.15
        v.co += v.normal * d
    bm.normal_update()


def rubble_bm(rng, size):
    """An irregular broken lump: hull of random points in a squashed ellipsoid, a few flat fracture cuts, roughened."""
    bm = bmesh.new()
    a, b, c = size / 2, size / 2 * rng.uniform(0.55, 0.9), size / 2 * rng.uniform(0.35, 0.7)
    for _ in range(int(rng.integers(18, 34))):
        d = rng.normal(0, 1, 3); d /= np.linalg.norm(d); d *= rng.uniform(0.75, 1.0)
        bm.verts.new((d[0] * a, d[1] * b, d[2] * c))
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    for _ in range(int(rng.integers(2, 5))):
        n = Vector(rng.normal(0, 1, 3)).normalized()
        co = n * (abs(n.x) * a + abs(n.y) * b + abs(n.z) * c) * rng.uniform(0.35, 0.7)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=n, clear_outer=True)
        bnd = [e for e in bm.edges if e.is_boundary]
        if bnd: bmesh.ops.holes_fill(bm, edges=bnd, sides=0)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    tag = bm.faces.layers.int.new('skin')
    _refine_displace(bm, rng, size, tag, min(0.025, size * 0.12), size * 0.07)
    return bm, {}


def slabfrag_bm(rng, size, layers=None):
    """A broken piece of slab: irregular outline, flat soffit (plaster / bare) and top (screed / bare), fractured sides."""
    bm = bmesh.new()
    k = int(rng.integers(9, 15))
    ang = np.sort(rng.uniform(0, 2 * math.pi, k))
    rx, ry = size / 2, size / 2 * rng.uniform(0.55, 0.95)
    P2 = np.stack([np.cos(ang) * rx * rng.uniform(0.6, 1.0, k), np.sin(ang) * ry * rng.uniform(0.6, 1.0, k)], 1)
    H2 = hull2d(P2)
    t = rng.uniform(0.10, 0.16)
    if layers is None: layers = (rng.random() < 0.55, rng.random() < 0.5)       # (plaster below, screed on top)
    bot = [bm.verts.new((p[0], p[1], -t / 2)) for p in H2]
    top = [bm.verts.new((p[0], p[1], t / 2)) for p in H2]
    tag = bm.faces.layers.int.new('skin')
    fb = bm.faces.new(bot[::-1]); fb[tag] = 2
    ft = bm.faces.new(top); ft[tag] = 1
    n = len(H2)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bot[i], bot[j], top[j], top[i]))
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for f in bm.faces:
        if f[tag] == 0:
            pass
    # triangulate keeps the layer on split faces
    _refine_displace(bm, rng, size, tag, min(0.022, size * 0.09), min(0.03, size * 0.07))
    skins = {}
    if layers[0]: skins['bot'] = 'bot'
    if layers[1]: skins['top'] = 'top'
    tags = {}
    for f in bm.faces:
        if f[tag] == 1: tags[f] = 'top'
        elif f[tag] == 2: tags[f] = 'bot'
    return bm, tags, skins


def emit(sm, bm, tags, Mw, skins, rng, src):
    idx = {v: sm.vert(Mw @ v.co) for v in bm.verts}
    R = Mw.to_3x3()
    pb = src['plaster'][int(rng.integers(0, len(src['plaster'])))]
    pt = src['screed'][int(rng.integers(0, len(src['screed'])))]
    for f in bm.faces:
        mat = skins.get(tags.get(f)) or 'wall'
        if mat == 'bot':
            uvs = [AUb(pb[0] - v.co.x, pb[1] + v.co.y) for v in f.verts]
        elif mat == 'top':
            uvs = [AUt(pt[0] + v.co.x, pt[1] + v.co.y) for v in f.verts]
        else:
            US = 0.55
            n = (R @ f.normal).normalized()
            ax = max(range(3), key=lambda i: abs(n[i]))
            uvs = []
            for v in f.verts:
                p = Vector(sm.v[idx[v]])
                if ax == 0: uvs.append((p.y * (1 if n.x > 0 else -1) / US, p.z / US))
                elif ax == 1: uvs.append((p.x * (-1 if n.y > 0 else 1) / US, p.z / US))
                else: uvs.append((p.x / US, p.y * (1 if n.z > 0 else -1) / US))
        sm.face([idx[v] for v in f.verts], uvs, mat, True)


class SlabHit:
    """Is a world point inside one of the slab halves (with margin)?  And the underside height above (x, y)."""
    def __init__(self, halves):
        self.h = [(poly, M.inverted(), M) for poly, M in halves]

    def inside(self, P, margin=0.004):
        P = np.asarray(P, float)
        hit = np.zeros(len(P), bool)
        for poly, Mi, _ in self.h:
            L = P @ np.array(Mi.to_3x3()).T + np.array(Mi.translation)
            cand = (L[:, 2] > -T_PL - margin) & (L[:, 2] < T_C + T_SC + margin)
            if cand.any():
                hit[cand] |= inside(L[cand, :2], poly)
        return hit

    def under(self, X, Y):
        """Height of the slab underside above world (X, Y) (inf where there is none)."""
        X = np.asarray(X, float); Y = np.asarray(Y, float)
        Z = np.full(X.shape, np.inf)
        for poly, Mi, M in self.h:
            W = np.array(M.to_3x3())[:, 2]; o = np.array(M @ Vector((0, 0, -T_PL)))
            z = o[2] - (W[0] * (X - o[0]) + W[1] * (Y - o[1])) / W[2]
            Pw = np.stack([X.ravel(), Y.ravel(), z.ravel()], 1)
            L = Pw @ np.array(Mi.to_3x3()).T + np.array(Mi.translation)
            ins = inside(L[:, :2], poly).reshape(X.shape)
            Z = np.where(ins, np.minimum(Z, z), Z)
        return Z


class HF:
    """Height fields on a grid: fines (soft, chunks sink into it) and chunks (hard, things rest on them)."""
    def __init__(self, box, cell=0.026):
        self.x0, self.x1, self.y0, self.y1 = box; self.c = cell
        self.gx = np.arange(self.x0, self.x1 + cell, cell); self.gy = np.arange(self.y0, self.y1 + cell, cell)
        self.X, self.Y = np.meshgrid(self.gx, self.gy)
        self.F = np.zeros_like(self.X); self.C = np.zeros_like(self.X)

    def _ij(self, x, y):
        i = np.clip(np.round((np.asarray(x) - self.x0) / self.c).astype(int), 0, len(self.gx) - 1)
        j = np.clip(np.round((np.asarray(y) - self.y0) / self.c).astype(int), 0, len(self.gy) - 1)
        return j, i

    def fines(self, x, y): j, i = self._ij(x, y); return self.F[j, i]

    def hard(self, x, y): j, i = self._ij(x, y); return self.C[j, i]

    def stamp(self, W):
        """Add a placed chunk (world vertices) to the hard field: its upper surface over its outline."""
        H2 = hull2d(W[:, :2])
        if len(H2) < 3: return
        j0, i0 = self._ij(H2[:, 0].min(), H2[:, 1].min()); j1, i1 = self._ij(H2[:, 0].max(), H2[:, 1].max())
        if j1 < j0 or i1 < i0: return
        Xs = self.X[j0:j1 + 1, i0:i1 + 1]; Ys = self.Y[j0:j1 + 1, i0:i1 + 1]
        Pc = np.stack([Xs.ravel(), Ys.ravel()], 1)
        ins = inside(Pc, H2)
        if not ins.any(): return
        Pc = Pc[ins]
        d2 = ((Pc[:, None, :] - W[None, :, :2]) ** 2).sum(2)
        near = d2 < (self.c * 1.6) ** 2
        z = np.where(near, W[None, :, 2], -1).max(1)
        k = np.argmin(d2, 1); z = np.where(z < 0, W[k, 2], z)
        jj = ((Pc[:, 1] - self.y0) / self.c).round().astype(int); ii = ((Pc[:, 0] - self.x0) / self.c).round().astype(int)
        self.C[jj, ii] = np.maximum(self.C[jj, ii], z)


def build_debris(rng, hit, M_A, M_B, src, box):
    """Crushed debris: a fines pile at its angle of repose round chunk stacks that carry the propped edge, a ridge of
    crushed stuff along the foot, chunks dropped onto what is already there (they settle on the biggest face, sink a
    little into the fines, rest on other chunks), all inside the footprint."""
    hf = HF(box)
    X, Y = hf.X, hf.Y
    P = np.stack([X, Y], -1)
    fA = Field(np.random.default_rng(31), 1.7, 12); fB = Field(np.random.default_rng(32), 1.3, 40)
    Zu = hit.under(X, Y)
    # support spots along the propped (high) edge
    spots = []
    for lx in (-0.88 + rng.uniform(-0.08, 0.08), 0.02 + rng.uniform(-0.1, 0.1), 0.86 + rng.uniform(-0.08, 0.08)):
        p = M_B @ Vector((lx, 1.36 + rng.uniform(-0.04, 0.04), 0)); spots.append((p.x, p.y))
    # fines: cones at the angle of repose (~36 deg) round the spots, the ridge along the foot, a thin skirt
    tanr = math.tan(math.radians(40))
    Hf = np.zeros_like(X)
    zsp = [float(hit.under(np.array([sx]), np.array([sy]))[0]) for sx, sy in spots]
    K.log('spot heights', zsp)
    assert all(np.isfinite(zsp)), zsp
    for (sx, sy), zu in zip(spots, zsp):
        top = zu * rng.uniform(0.50, 0.62)
        d = np.hypot(X - sx, (Y - sy) * 1.15) * np.clip(1 + 0.30 * fA(P * 1.4 + sx), 0.7, 1.5)
        d = np.sqrt(d * d + 0.18 ** 2) - 0.18                 # crushed top, not a point
        Hf = np.maximum(Hf, top - d * tanr)
    spl = np.array(spots)
    dl, _ = seg_dist(P.reshape(-1, 2), spl[:-1], spl[1:]); dl = dl.reshape(X.shape)
    Hf = np.maximum(Hf, np.mean(zsp) * (0.36 + 0.10 * fA(P * 1.9 + 21)) - dl * tanr * np.clip(1 + 0.3 * fB(P * 0.7), 0.7, 1.5))
    foot = np.array([tuple(M_A @ Vector((x, 0.0, 0)))[:2] for x in np.linspace(-1.32, 1.32, 12)])
    dfoot, _ = seg_dist(P.reshape(-1, 2), foot[:-1], foot[1:]); dfoot = dfoot.reshape(X.shape)
    Hf = np.maximum(Hf, np.clip(0.06 + 0.03 * fA(P * 2.1 + 7), 0.02, 0.12) - dfoot * tanr * 0.9)
    Hf = Hf + (0.018 * fA(P * 3.1 + 3) + 0.008 * fB(P)) * np.clip(Hf / 0.05, 0, 1) + 0.035 * fA(P * 5.3 + 9) * np.clip(Hf / 0.25, 0, 1)
    dsp = np.min([np.hypot(X - sx, Y - sy) for sx, sy in spots], 0)
    near = np.maximum(np.exp(-dfoot / 0.10), np.exp(-dsp / 0.30)) * smooth(-0.5, 0.5, fB(P * 1.3 + 5) + 0.2)
    skirt = 0.009 * smooth(-0.2, 0.6, fA(P * 2.0 + 11) + 0.25) * near
    Hf = np.maximum(Hf, skirt)
    Hf = np.minimum(Hf, Zu - 0.005)
    # keep inside the box edges
    edge = np.minimum.reduce([X - box[0], box[1] - X, Y - box[2], box[3] - Y])
    Hraw = np.where(Hf > 0, Hf * smooth(0.02, 0.20, edge), Hf - 0.05 * smooth(0.20, 0.02, edge))
    Hf = np.maximum(Hraw, 0)
    hf.F = Hf

    ch = SM()
    placed = []

    def settle(bm, R, x, y, sink, need_under=True):
        W0 = np.array([tuple(R @ v.co) for v in bm.verts])
        h = W0[:, 2].max() - W0[:, 2].min()
        xs, ys = x + W0[:, 0], y + W0[:, 1]
        dz_hard = (hf.hard(xs, ys) - W0[:, 2]).max()
        dz_soft = (hf.fines(xs, ys) - W0[:, 2]).max() - sink * h
        dz = max(dz_hard, dz_soft, -W0[:, 2].min() - h * 0.1)
        W = W0 + np.array([x, y, dz])
        return W, dz, h

    def inbox(W, m=0.0):
        return (W[:, 0].min() > box[0] - m) and (W[:, 0].max() < box[1] + m) and (W[:, 1].min() > box[2] - m) and (W[:, 1].max() < box[3] + m)

    def rest_rot(bm, tilt):
        fbig = max(bm.faces, key=lambda f: f.calc_area())
        R0 = fbig.normal.rotation_difference(Vector((0, 0, -1))).to_matrix().to_4x4()
        return Matrix.Rotation(rng.uniform(0, 6.283), 4, 'Z') @ Matrix.Rotation(rng.uniform(-tilt, tilt), 4, 'X') @ \
            Matrix.Rotation(rng.uniform(-tilt, tilt), 4, 'Y') @ R0

    def put(bm, tags, skins, W, R, dz, x, y):
        Mw = Matrix.Translation((x, y, dz)) @ R
        emit(ch, bm, tags, Mw, skins, rng, src)
        hf.stamp(W)
        placed.append(W)

    # stacks under the propped edge: slab fragments and lumps dropped on each other, the last one fitted to the gap
    nst = 0
    for (sx, sy) in spots:
        for level in range(3):
            gap_here = float(hit.under(np.array([sx]), np.array([sy]))[0]) - max(hf.hard(sx, sy), hf.fines(sx, sy))
            if not np.isfinite(gap_here) or gap_here < 0.03: break
            last = gap_here < 0.30
            ok = False
            for attempt in range(8):
                size = rng.uniform(0.26, 0.42) if not last else rng.uniform(0.22, 0.36)
                if rng.random() < (0.7 if not last else 0.25):
                    bm, tags, skins = slabfrag_bm(rng, size)
                else:
                    bm, tags = rubble_bm(rng, size); skins = {}
                R = rest_rot(bm, 0.18)
                s_tot = 1.0
                x = sx + rng.uniform(-0.05, 0.05); y = sy + rng.uniform(-0.05, 0.05)
                if last:
                    # scale in z so the top just meets the underside
                    for it in range(4):
                        W, dz, h = settle(bm, R, x, y, 0.06)
                        under = hit.under(W[:, 0], W[:, 1])
                        if not np.isfinite(under).any(): break
                        clear = np.nanmin(np.where(np.isfinite(under), under - W[:, 2], np.inf))
                        if abs(clear) < 0.006: break
                        hh = h + clear - 0.002
                        if hh < 0.03: break
                        s = hh / h
                        s_tot *= s
                        zc = min((R @ v.co).z for v in bm.verts)
                        Ri = R.inverted()
                        for v in bm.verts:
                            wv = R @ v.co; wv.z = zc + (wv.z - zc) * s; v.co = Ri @ wv
                    W, dz, h = settle(bm, R, x, y, 0.06)
                    under = hit.under(W[:, 0], W[:, 1])
                    clear = np.nanmin(np.where(np.isfinite(under), under - W[:, 2], np.inf))
                    if -0.012 < clear < 0.02 and 0.6 < s_tot < 1.5 and not hit.inside(W, -0.01).any():
                        put(bm, tags, skins, W, R, dz, x, y); ok = True; nst += 1; bm.free(); break
                else:
                    W, dz, h = settle(bm, R, x, y, 0.05)
                    if not hit.inside(W).any():
                        put(bm, tags, skins, W, R, dz, x, y); ok = True; nst += 1; bm.free(); break
                bm.free()
            if last and ok: break
            if not ok: break
    K.log('stack chunks', nst)

    def scatter(n, sizes, where, sink, tilt, frag_p=0.25, plaster_p=0.15):
        cnt = 0
        for _ in range(n):
            x, y = where()
            size = rng.uniform(*sizes)
            if rng.random() < frag_p:
                bm, tags, skins = slabfrag_bm(rng, size)
            else:
                bm, tags = rubble_bm(rng, size); skins = {}
            R = rest_rot(bm, tilt)
            W, dz, h = settle(bm, R, x, y, sink)
            ext = max(W[:, 0].max() - W[:, 0].min(), W[:, 1].max() - W[:, 1].min())
            if inbox(W) and h < 1.1 * ext and not hit.inside(W).any():
                put(bm, tags, skins, W, R, dz, x, y); cnt += 1
            bm.free()
        return cnt

    def near_spots(r):
        def f():
            sx, sy = spots[int(rng.integers(0, len(spots)))]
            a = rng.uniform(0, 2 * math.pi); t = math.sqrt(rng.uniform(0.05, 1)) * r
            return sx + math.cos(a) * t, sy + math.sin(a) * t * 0.8
        return f

    def along_foot():
        p = M_A @ Vector((rng.uniform(-1.35, 1.35), rng.uniform(-0.04, 0.0), 0))
        return p.x + rng.uniform(-0.03, 0.03), p.y - abs(rng.normal(0, 0.09))

    def anywhere():
        return rng.uniform(box[0] + 0.05, box[1] - 0.05), rng.uniform(box[2] + 0.05, box[3] - 0.05)

    c1 = scatter(16, (0.12, 0.24), near_spots(0.45), 0.25, 0.6, 0.4)
    c2 = scatter(70, (0.025, 0.10), near_spots(0.6), 0.3, 1.0)
    c3 = scatter(45, (0.02, 0.08), along_foot, 0.3, 0.7)
    c4 = scatter(30, (0.012, 0.05), anywhere, 0.2, 0.5)
    K.log('scatter', c1, c2, c3, c4)

    # fines mesh
    sm = SM()
    mask = Hf > 0.0015
    keep = mask | np.roll(mask, 1, 0) | np.roll(mask, -1, 0) | np.roll(mask, 1, 1) | np.roll(mask, -1, 1)
    vid = -np.ones(X.shape, np.int64)
    thr = 0.0015
    NJ, NI = X.shape
    for j, i in zip(*np.where(keep)):
        if mask[j, i]:
            vid[j, i] = sm.vert((X[j, i], Y[j, i], Hf[j, i])); continue
        # an outside vertex: slide it onto the field's zero contour so the edge of the pile is not stair-stepped
        acc = []
        for dj, di in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)):
            jj, ii = j + dj, i + di
            if 0 <= jj < NJ and 0 <= ii < NI and mask[jj, ii]:
                t = np.clip((thr - Hraw[j, i]) / max(Hraw[jj, ii] - Hraw[j, i], 1e-6), 0, 0.95)
                acc.append((X[j, i] + t * (X[jj, ii] - X[j, i]), Y[j, i] + t * (Y[jj, ii] - Y[j, i])))
        px, py = np.mean(acc, 0) if acc else (X[j, i], Y[j, i])
        vid[j, i] = sm.vert((px, py, 0.0))
    for j in range(X.shape[0] - 1):
        for i in range(X.shape[1] - 1):
            q = [vid[j, i], vid[j, i + 1], vid[j + 1, i + 1], vid[j + 1, i]]
            if min(q) < 0: continue
            if not (mask[j, i] or mask[j, i + 1] or mask[j + 1, i + 1] or mask[j + 1, i]): continue
            sm.face(q, [(sm.v[k][0] / 1.2, sm.v[k][1] / 1.2) for k in q], 'heap')
    K.log('heap verts', len(sm.v))
    return sm, ch


def on_slab_bits(rng, data, M_A, M_B, src):
    """A few bits that fell after the slab and lie on its top face."""
    ch = SM()
    for half, M, ylo, yhi, cnt in (('A', M_A, 0.10, 0.70, 5), ('B', M_B, 1.08, 1.45, 3)):
        d = data[half]
        V2, w1 = d['V2'], d['w1']
        for _ in range(cnt):
            p = np.array([rng.uniform(-1.05, 1.05), rng.uniform(ylo, yhi)])
            bm, tags = rubble_bm(rng, rng.uniform(0.05, 0.13))
            fbig = max(bm.faces, key=lambda f: f.calc_area())
            R0 = fbig.normal.rotation_difference(Vector((0, 0, -1))).to_matrix().to_4x4()
            R = Matrix.Rotation(rng.uniform(0, 6.283), 4, 'Z') @ R0
            Lv = np.array([tuple(R @ v.co) for v in bm.verts])
            near = ((V2[None, :, :] - (p + Lv[:, :2])[:, None, :]) ** 2).sum(2).argmin(1)
            dz = (w1[near] - Lv[:, 2]).max() - (Lv[:, 2].max() - Lv[:, 2].min()) * 0.1
            Ml = M @ Matrix.Translation((p[0], p[1], dz)) @ R
            emit(ch, bm, tags, Ml, {}, rng, src)
            bm.free()
    return ch


# ----------------------------------------------------------------------------------------------------------------
# textures
# ----------------------------------------------------------------------------------------------------------------
def fields_on_atlas(F, X, Y):
    gw, gh = AW // 8, AH // 8
    xs = X[4::8, 4::8][:gh, :gw]; ys = Y[4::8, 4::8][:gh, :gw]
    Pc = np.stack([xs.ravel(), ys.ravel()], 1)
    dO, dC = F.dists(Pc)
    up = lambda a: np.asarray(Image.fromarray(a.reshape(gh, gw).astype(np.float32), 'F').resize((AW, AH), Image.BILINEAR))
    return F.eval(np.stack([X, Y], -1), up(dO), up(dC))


def make_textures(out, F):
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(23)
    cu = (np.arange(AW, dtype=np.float32) + 0.5) / AW; rv = (np.arange(AH, dtype=np.float32) + 0.5) / AH
    UU, VV = np.meshgrid(cu, 1 - rv)
    dust_c = match(desat(load('sandy_gravel'), 0.75), (0.45, 0.43, 0.40))
    agg = match(desat(load('Gravel030'), 0.55), (0.45, 0.44, 0.42)); aggN = ndec(load('Gravel030', 'nor_gl'))
    rkc = match(desat(load('rock_embedded_concrete'), 0.35), (0.44, 0.43, 0.41)); rkN = ndec(load('rock_embedded_concrete', 'nor_gl'))
    rcc = match(desat(load('rough_concrete'), 0.35), (0.48, 0.47, 0.445)); rcN = ndec(load('rough_concrete', 'nor_gl'))

    def fracture_at(U, V, sc=0.5):
        """Broken concrete: aggregate (Gravel030, rock_embedded) in rough paste (rough_concrete)."""
        m = smooth(-0.3, 0.6, spec(U.shape[0], U.shape[1], 1.4, rng, 2, 30))
        a = mix(samp(rcc, U, V, sc * 1.4, 0.3, 0.7), samp(agg, U, V, sc * 0.9, 0.1, 0.4), 0.55)
        a = mix(a, samp(rkc, U, V, sc, 0.6, 0.2), m * 0.45)
        n = mix(samp(rcN, U, V, sc * 1.4, 0.3, 0.7), samp(aggN, U, V, sc * 0.9, 0.1, 0.4), 0.55)
        n = mix(n, samp(rkN, U, V, sc, 0.6, 0.2), m * 0.45)
        return a, n

    # ---- fracture tile (walls and chunks), 0.55 m per repeat; dusty (vertex colour darkens the faces dust can't sit on)
    ctx = (rng, UU, VV, dust_c, agg, aggN, rkc, rkN, rcc, rcN, fracture_at)
    tex_fracture(out, ctx)
    import gc
    tex_top(out, F, ctx); gc.collect()
    tex_bottom(out, F, ctx); gc.collect()
    _cache.clear(); gc.collect()
    dust_c = match(desat(load('sandy_gravel'), 0.75), (0.45, 0.43, 0.40))
    agg = match(desat(load('Gravel030'), 0.55), (0.45, 0.44, 0.42)); aggN = ndec(load('Gravel030', 'nor_gl'))
    tex_misc(out, (rng, None, None, dust_c, agg, aggN, None, None, None, None, None))
    _cache.clear(); gc.collect()
    K.log('textures written')


def tex_fracture(out, ctx):
    rng, UU, VV, dust_c, agg, aggN, rkc, rkN, rcc, rcN, fracture_at = ctx
    T = 2048
    tu, tv = np.meshgrid((np.arange(T) + 0.5) / T * 0.55, (1 - (np.arange(T) + 0.5) / T) * 0.55)
    a = mix(samp(rcc, tu, tv, 0.55, 0.3, 0.7), samp(agg, tu, tv, 0.55 / 2, 0.1, 0.4), 0.5)
    mk = smooth(-0.3, 0.7, spec(T, T, 1.4, rng, 2, 24))
    a = mix(a, samp(rkc, tu, tv, 0.55, 0.6, 0.2), mk * 0.5)
    n = mix(samp(rcN, tu, tv, 0.55, 0.3, 0.7), samp(aggN, tu, tv, 0.55 / 2, 0.1, 0.4), 0.5)
    n = mix(n, samp(rkN, tu, tv, 0.55, 0.6, 0.2), mk * 0.5)
    dm = np.clip(0.28 + 0.18 * spec(T, T, 1.3, rng, 1, 40), 0, 0.7)
    gd = lum(a); cav = smooth(0.0, 0.08, blur(gd, 5) - gd)
    a = mix(a, samp(dust_c, tu, tv, 0.55, 0.2, 0.2), dm * (1 - 0.5 * cav))
    a = a * (1 - 0.25 * cav[..., None])
    save_jpg(a, out + '/fracture.jpg', 86, (1536, 1536))
    save_jpg(nenc(nflat(n, 1.2)), out + '/fracture_n.jpg', 85, (1536, 1536))


def tex_top(out, F, ctx):
    rng, UU, VV, dust_c, agg, aggN, rkc, rkN, rcc, rcN, fracture_at = ctx
    Y = AY0 + VV * AYS
    # ---- top atlas: screed patches on rough slab concrete, chipped lips, heavy dust
    X = AX0 + UU * AXS
    f = fields_on_atlas(F, X, Y)
    gc = match(desat(load('gravel_concrete'), 0.7), (0.47, 0.455, 0.425)); gcN = ndec(load('gravel_concrete', 'nor_gl'))
    m2 = smooth(-0.4, 0.4, spec(AH, AW, 1.7, rng, 1, 10))
    scr = mix(samp(gc, X, Y, 1.1, 0.1, 0.5), samp(gc, X, Y, 0.93, 0.62, 0.17), m2)
    scr = scr.mean((0, 1)) + (scr - scr.mean((0, 1))) * 1.5
    scrN = mix(samp(gcN, X, Y, 1.1, 0.1, 0.5), samp(gcN, X, Y, 0.93, 0.62, 0.17), m2)
    st = blur(lum(samp(load('concrete_floor_damaged_01'), X, Y, 1.6, 0.4, 0.3)), 2.0)
    scr = scr * (1 - 0.32 * smooth(-0.02, 0.14, st.mean() - st))[..., None]       # old mortar / water marks
    con = samp(rcc, X, Y, 1.2, 0.5, 0.5) * 0.82; conN = samp(rcN, X, Y, 1.2, 0.5, 0.5)
    fa, fn = fracture_at(X, Y)
    S = f['screed']
    alb = mix(con, scr, S)
    rim = np.clip(blur(S, 3.0) * (1 - S) * 2.2, 0, 1)                         # shadowed foot of each screed step
    alb = alb * (1 - 0.15 * rim[..., None])
    ck = smooth(0.0, 0.004, f['chip'])
    alb = mix(alb, fa, ck)
    nrm = mix(mix(conN, scrN, S), fn, ck)
    D = (0.14 + 0.18 * spec(AH, AW, 1.4, rng, 1, 30) + 0.25 * np.exp(-np.maximum(Y, 0) / 0.5)
         + 0.15 * (1 - S) + 0.25 * rim + 0.15 * ck)
    D = np.clip(D, 0, 0.92)
    alb = mix(alb, samp(dust_c, X, Y, 0.8, 0.3, 0.6), D * 0.75)
    nrm = mix(nrm, np.array([0, 0, 1], np.float32) * np.ones_like(nrm), D * 0.4)
    g = lum(samp(load('Gravel030'), X, Y, 0.3, 0.29, 0.81))
    alb = alb * (1 - (0.25 * smooth(0.05, 0.15, blur(g, 4) - g) * D)[..., None])
    save_jpg(alb, out + '/top.jpg', 86)
    save_jpg(nenc(nrm), out + '/top_n.jpg', 84)


def tex_bottom(out, F, ctx):
    rng, UU, VV, dust_c, agg, aggN, rkc, rkN, rcc, rcN, fracture_at = ctx
    Y = AY0 + VV * AYS
    # ---- bottom atlas: faded painted plaster, peeled / fallen off to the hacked soffit, spalled cover, cracks, stains
    X = AX0 + AXS - UU * AXS
    U = -X                                   # scans run in the atlas' own direction
    f = fields_on_atlas(F, X, Y)
    pp = load('PaintedPlaster015'); ppN = ndec(load('PaintedPlaster015', 'nor_gl'))
    m1 = smooth(-0.35, 0.35, spec(AH, AW, 1.6, rng, 1, 10))
    paint = mix(samp(pp, U, Y, 1.25, 0.13, 0.41), samp(pp, U, Y, 1.05, 0.57, 0.08), m1)
    paintN = mix(samp(ppN, U, Y, 1.25, 0.13, 0.41), samp(ppN, U, Y, 1.05, 0.57, 0.08), m1)
    paint = desat(paint, 0.8) * np.array([1.0, 0.99, 0.965], np.float32) * 1.03       # faded, a touch yellowed
    hc = load('hacked_concrete'); hcN = ndec(load('hacked_concrete', 'nor_gl'))
    m3 = smooth(-0.3, 0.3, spec(AH, AW, 1.6, rng, 1, 8))
    soff = desat(mix(samp(hc, U, Y, 1.7, 0.21, 0.33), samp(hc, U, Y, 1.45, 0.66, 0.71), m3), 0.8) * 0.88
    soffN = mix(samp(hcN, U, Y, 1.7, 0.21, 0.33), samp(hcN, U, Y, 1.45, 0.66, 0.71), m3)
    gyp = match(desat(load('Plaster002'), 0.5), (0.74, 0.72, 0.67))
    gypc = samp(gyp, U, Y, 0.9, 0.4, 0.4)
    fa, fn = fracture_at(U, Y)
    Pm = f['plaster']
    alb = mix(soff, paint, Pm)
    nrm = mix(soffN, paintN, Pm)
    edge_in = np.clip((1 - blur(Pm, 2.5)) * Pm * 3.2, 0, 1)          # fresh broken gypsum round each plaster edge
    edge_out = np.clip(blur(Pm, 4.0) * (1 - Pm) * 2.6, 0, 1)          # shadow in the hollow next to it
    alb = mix(alb, gypc, edge_in * 0.85)
    alb = alb * (1 - 0.32 * edge_out[..., None])
    st = blur(lum(samp(load('concrete_floor_damaged_01'), U, Y, 1.5, 0.61, 0.27)), 2.5)
    stain = smooth(0.0, 0.10, st.mean() - st)
    tide = np.clip(np.abs(blur(stain, 1.0) - blur(stain, 6.0)) * 6, 0, 1)
    alb = alb * (1 - (0.16 * stain * Pm)[..., None] * np.array([0.75, 0.92, 1.18], np.float32))
    alb = alb * (1 - (0.10 * tide * Pm)[..., None])
    cc = load('cracked_concrete'); cl = lum(samp(cc, U, Y, 0.9, 0.37, 0.12)); ccN = ndec(load('cracked_concrete', 'nor_gl'))
    Cn = np.clip((blur(cl, 8) - cl - 0.04) / 0.10, 0, 1)
    wc = np.clip(np.exp(-f['dC'] / 0.25) + 0.6 * np.exp(-f['dO'] / 0.12) + 0.15, 0, 1) * smooth(-0.5, 0.6, f['N'][7] + 0.2)
    Cm = Cn * wc * Pm
    alb = alb * (1 - 0.45 * Cm[..., None])
    nrm = mix(nrm, samp(ccN, U, Y, 0.9, 0.37, 0.12), Cm * 0.8)
    spm = smooth(0.0, 0.006, f['spall_d'])
    alb = mix(alb, fa * 0.92, spm); nrm = mix(nrm, fn, spm)
    sprim = np.clip(blur(spm, 3) * (1 - spm) * 2.0, 0, 1)
    alb = alb * (1 - 0.25 * sprim[..., None])
    D = (0.10 + 0.08 * spec(AH, AW, 1.3, rng, 1, 30) + 0.25 * np.exp(-f['dE'] / 0.10) + 0.25 * (1 - Pm) + 0.2 * spm + 0.2 * Cm)
    D = np.clip(D, 0, 0.6)
    alb = mix(alb, samp(dust_c, U, Y, 0.8, 0.7, 0.1), D * 0.7)
    save_jpg(alb, out + '/bottom.jpg', 86)
    save_jpg(nenc(nrm), out + '/bottom_n.jpg', 84)


def tex_misc(out, ctx):
    rng, UU, VV, dust_c, agg, aggN, rkc, rkN, rcc, rcN, fracture_at = ctx
    T = 1024
    # ---- rebar rust, darker under dust
    ru = mix(desat(load('rust_coarse_01'), 0.85) * 0.80, dust_c, 0.18)
    save_jpg(ru, out + '/rust.jpg', 88, (512, 512))
    save_jpg(load('rust_coarse_01', 'nor_gl'), out + '/rust_n.jpg', 90, (512, 512))

    # ---- heap tile: crushed concrete (Gravel030) with rubble pieces, dust; 1.2 m per repeat
    hu, hv = np.meshgrid((np.arange(T) + 0.5) / T * 1.2, (1 - (np.arange(T) + 0.5) / T) * 1.2)
    rb = match(desat(load('rubble'), 0.6), (0.46, 0.44, 0.415))
    mh = smooth(-0.2, 0.5, spec(T, T, 1.5, rng, 2, 20))
    h = mix(samp(agg, hu, hv, 0.6), samp(rb, hu, hv, 1.2, 0.3, 0.3), mh * 0.6)
    hn = mix(samp(aggN, hu, hv, 0.6), samp(ndec(load('rubble', 'nor_gl')), hu, hv, 1.2, 0.3, 0.3), mh * 0.6)
    dm = np.clip(0.35 + 0.2 * spec(T, T, 1.3, rng, 1, 30), 0, 0.8)
    h = mix(h, samp(dust_c, hu, hv, 0.6, 0.5, 0.5), dm)
    save_jpg(h, out + '/heap.jpg', 86)
    save_jpg(nenc(hn), out + '/heap_n.jpg', 85)


# ----------------------------------------------------------------------------------------------------------------
def dust_colours(obs):
    """After the AO bake: tiling materials keep their dusty texture on upward faces and darken on steep and downward
    faces, so the dust follows the shape."""
    for ob in obs:
        me = ob.data
        col = me.color_attributes['Col']
        keys = [m.get('hq_key', '') for m in me.materials]
        mw = ob.matrix_world.to_3x3()
        for p in me.polygons:
            key = keys[p.material_index]
            if key in ('top', 'bot'): continue
            up = max(0.0, (mw @ p.normal).normalized().z)
            k = {'wall': (0.72, 0.28), 'heap': (0.86, 0.14), 'rust': (0.85, 0.15)}.get(key, (0.8, 0.2))
            g = k[0] + k[1] * up ** 0.7
            for li in p.loop_indices:
                c = col.data[li].color
                col.data[li].color = (c[0] * g, c[1] * g, c[2] * g, 1.0)


def main_build():
    ensure_scans()
    out = K.path(TEX)
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(11)
    C = make_chains(rng)
    A = {k: chain_attrs(v, rng, k, KR) for k, v in C.items()}
    OA = piece_outline(A, [('low', False), ('r1', False), ('crack', False), ('l1', False)])
    OB = piece_outline(A, [('r2', False), ('high', False), ('l2', False), ('crack', True)])
    outer = np.concatenate([C['low'][:-1], C['r1'][:-1], C['r2'][:-1], C['high'][:-1], C['l2'][:-1], C['l1'][:-1]])
    F = Fields(outer, C['crack'])
    if '--notex' not in sys.argv:
        for fn in os.listdir(out): os.remove(os.path.join(out, fn))
        make_textures(out, F)
    K.start()
    T = TEX + '/'
    K.material('top', T + 'top.jpg', T + 'top_n.jpg', rough=0.93)
    K.material('bot', T + 'bottom.jpg', T + 'bottom_n.jpg', rough=0.9)
    K.material('wall', T + 'fracture.jpg', T + 'fracture_n.jpg', rough=0.95)
    K.material('rust', T + 'rust.jpg', T + 'rust_n.jpg', rough=0.85, metal=0.1)
    K.material('heap', T + 'heap.jpg', T + 'heap_n.jpg', rough=0.97)
    mats = dict(top='top', bot='bot', wall='wall')
    smA, smB = SM(), SM()
    dA = build_piece(smA, OA, F, rng, mats)
    dB = build_piece(smB, OB, F, rng, mats)
    M0 = slab_matrix(); H = hinge_matrix(C)
    MA, MB = M0, M0 @ H
    smA.transform(MA); smB.transform(MB)
    zmin = min(min(p[2] for p in smA.v), min(p[2] for p in smB.v))
    lift = Matrix.Translation((0, 0, -zmin))
    smA.transform(lift); smB.transform(lift)
    MA, MB = lift @ MA, lift @ MB
    hit = SlabHit([(OA['P'], MA), (OB['P'], MB)])
    xy = np.array([p[:2] for p in smA.v + smB.v])
    box = (xy[:, 0].min() - 0.03, xy[:, 0].max() + 0.03, xy[:, 1].min() - 0.18, xy[:, 1].max() + 0.07)
    K.log('slab plan box', [round(b, 3) for b in box])
    rb = SM()
    build_rebar(rb, rng, (OA['P'], OB['P']), F, (MA, MB), 0.0)
    src = {'plaster': dA['V2'][dA['f']['plaster'] > 0.99], 'screed': dA['V2'][dA['f']['screed'] > 0.99]}
    heap, chunks = build_debris(rng, hit, MA, MB, src, box)
    bits = on_slab_bits(rng, {'A': dA, 'B': dB}, MA, MB, src)
    obs = [smA.build('slabA'), smB.build('slabB'), rb.build('rebar', 70), heap.build('heap', 80), chunks.build('chunks', 45),
           bits.build('bits', 45)]
    if '--noao' not in sys.argv:
        K.bake_ao(obs, samples=40, distance=0.35, strength=0.8)
    else:
        for o in obs:
            o.data.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
            for d in o.data.color_attributes['Col'].data: d.color = (1, 1, 1, 1)
    dust_colours(obs)
    size = K.finish(NAME, obs)
    K.log('size', size)


# ----------------------------------------------------------------------------------------------------------------
# review: Cycles renders of the exported glb in a dim room with a window, beside the scans used
# ----------------------------------------------------------------------------------------------------------------
def render_view(out, cam_loc, target, lens=35, samples=96, res=tuple(int(v) for v in os.environ.get("RES", "1200x900").split("x"))):
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene
    sc.cycles.samples = samples
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.5, 0.52, 0.55, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.1

    def plane(size, loc, rot, col):
        bpy.ops.mesh.primitive_plane_add(size=size, location=loc, rotation=rot)
        m = bpy.data.materials.new('r'); m.use_nodes = True
        m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = col
        m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.95
        bpy.context.active_object.data.materials.append(m)
    plane(14, (0, 0, 0), (0, 0, 0), (0.30, 0.285, 0.26, 1))
    plane(14, (0, 4.6, 3), (math.radians(90), 0, 0), (0.42, 0.42, 0.40, 1))
    ld = bpy.data.lights.new('win', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.6; ld.energy = 480
    lo = bpy.data.objects.new('win', ld); sc.collection.objects.link(lo)
    lo.location = (-3.4, -0.8, 1.9); lo.rotation_euler = (0, math.radians(-75), math.radians(-12))
    sk = bpy.data.lights.new('sky', 'AREA'); sk.size = 4; sk.energy = 70
    so = bpy.data.objects.new('sky', sk); sc.collection.objects.link(so); so.location = (0.5, -2.5, 4.5)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = lens
    cam.location = Vector(cam_loc)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    K.log('render', out)


VIEWS = [('front', (1.7, -3.3, 1.75), (0.0, 0.0, 0.3), 32),
         ('back', (-1.6, 3.4, 1.45), (0.0, 0.3, 0.35), 32),
         ('under', (-0.5, 2.3, 0.42), (0.2, 0.2, 0.32), 26),
         ('edge', (2.5, -0.9, 1.0), (1.0, 0.0, 0.3), 32)]


def review():
    tmp = '/tmp/slab_review'; os.makedirs(tmp, exist_ok=True)
    only = [a.split('=')[1] for a in sys.argv if a.startswith('--only=')]
    shots = []
    for name, loc, tgt, lens in VIEWS:
        p = f'{tmp}/{name}.png'
        if '--norender' not in sys.argv and (not only or name in only[0].split(',')):
            render_view(p, loc, tgt, lens, samples=int(os.environ.get("RS", "72")), res=tuple(int(v) for v in os.environ.get("RES", "1200x900").split("x")))
        shots.append((name, p))
    if '--nosheet' in sys.argv: return
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 18)
    except Exception: font = ImageFont.load_default()
    Wl, Hl = 1200, 900
    left = Image.new('RGB', (Wl * 2, Hl * 2), (20, 20, 20))
    for i, (name, p) in enumerate(shots):
        im = Image.open(p).convert('RGB').resize((Wl, Hl))
        d = ImageDraw.Draw(im); d.rectangle((0, 0, 520, 26), fill=(0, 0, 0))
        d.text((6, 4), f'{NAME}: Cycles render, {name}', fill=(255, 255, 255), font=font)
        left.paste(im, ((i % 2) * Wl, (i // 2) * Hl))
    refs = [('PaintedPlaster015', 'ceiling paint'), ('hacked_concrete', 'soffit, plaster off'), ('Plaster002', 'broken gypsum'),
            ('rough_concrete', 'slab top, fracture relief'), ('gravel_concrete', 'screed'), ('Gravel030', 'aggregate, crushed'),
            ('rock_embedded_concrete', 'aggregate'), ('cracked_concrete', 'paint cracks'), ('concrete_floor_damaged_01', 'stain mask'),
            ('sandy_gravel', 'dust'), ('rubble', 'heap'), ('rust_coarse_01', 'rebar')]
    cw, chh = 600, Hl * 2 // 4
    right = Image.new('RGB', (cw * 3, Hl * 2), (20, 20, 20))
    for i, (a, lab) in enumerate(refs):
        im = Image.open(scan_path(a, 'diff')).convert('RGB').resize((cw, cw)).crop((0, 0, cw, chh))
        d = ImageDraw.Draw(im); d.rectangle((0, 0, cw, 26), fill=(0, 0, 0)); d.text((6, 4), f'scan: {a} ({lab})', fill=(255, 255, 255), font=font)
        right.paste(im, ((i % 3) * cw, (i // 3) * chh))
    S = Image.new('RGB', (left.width + right.width, Hl * 2), (20, 20, 20))
    S.paste(left, (0, 0)); S.paste(right, (left.width, 0))
    S = S.resize((S.width * 2 // 3, S.height * 2 // 3), Image.LANCZOS)
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    S.save(REVIEW, quality=86)
    K.log('review', REVIEW)


if __name__ == '__main__':
    if '--review' in sys.argv: review()
    else: main_build()
