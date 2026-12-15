# furn_war_rubble_large: the heap left where an exterior wall and part of a floor slab came down inside a flat.
# ~2.6 x 1.8 m footprint, ~0.9 m high. Style: Art/hq/STYLE.md (Round 2: real scans, real weight).
#
# Every visible surface is a CC0 photo scan (python3 /home/claude/cc0/cc0.py get <asset> 2k):
#   fracture faces   Poly Haven gravel_concrete + concrete_debris (cement with aggregate); their disp maps and
#                    broken_wall's disp also shape the fracture relief in the geometry
#   floor finish     Poly Haven terrazzo_tiles (regraded from brown to the grey-beige of 70s Tehran terrazzo)
#   ceiling paint    Poly Haven peeling_painted_wall (pink paint regraded to cream, cracks and peel kept)
#   wall paint       Poly Haven blue_plaster_weathered (regraded to faded pale green)
#   bricks           Poly Haven yellow_brick (each brick face maps onto one real brick of the scan)
#   rebar / conduit  Poly Haven rust_coarse_01
#   window frame     Poly Haven rusty_painted_metal (red paint regraded to grey-green, rust streaks kept)
#   fines            Poly Haven rubble, concrete_debris, brick_gravel, moon_dusted_04 (powder), composited into one
#                    unique 2048 texture over the heap; masks from the heap's own geometry (thickness, slope,
#                    contact with pieces, height-field AO)
# Procedural noise is only used as blend masks between scans and to break up the chipping of edges.
# Pieces: the slab and the wall are Voronoi-fractured into cells (fracture planes slanted through the thickness),
# fracture faces subdivided and displaced by the scans' height maps, broken arrises chipped. Every piece, brick and
# crumb is its own cell (no repeats). They are dropped with Bullet rigid bodies onto a core of fines so they settle
# on each other; then the fines are filled in between them (blurred piece heights, relaxed to the angle of repose)
# so the big pieces end up partly buried. Rebar sticks out where a bar line leaves a fracture face.
# Run: /home/claude/bvenv/bin/python Art/hq/build_rubble_large.py   (textures if missing + build + export + review)
#      RL_TEX=1 forces the scan textures; RL_REVIEW=1 only renders the review sheet.
import os, sys
os.environ.setdefault('OMP_NUM_THREADS', '1'); os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import math
import numpy as np
from PIL import Image, ImageDraw
import hq_kit as K
import bpy, bmesh
from mathutils import Vector, Matrix, noise
from mathutils.bvhtree import BVHTree

NAME = 'furn_war_rubble_large'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'rubble_large')
CC0 = '/home/claude/cc0/assets'
REVIEW = '/mnt/project-files/relic_shop/hq/review/furn_war_rubble_large_vs_ref.jpg'
SEED = 1977
X0, X1, Y0, Y1 = -1.45, 1.45, -1.05, 1.05          # working area of the heap (fines grid), metres
GRES = 0.01
DX, DY = 1.31, 0.91                                 # half extents of the dust decal = the model's footprint


# =============================================================================================== image helpers
def scan(asset, kind, size=None, gray=False):
    p = os.path.join(CC0, asset, '2k', f'{asset}_{kind}_2k.jpg')
    if not os.path.exists(p): p = p.replace('.jpg', '.png')
    im = Image.open(p).convert('L' if gray else 'RGB')
    if size and im.size != (size, size): im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255


def gauss(a, s):
    """Gaussian blur (sigma in pixels), edges reflected; 2D or 3D arrays."""
    if s <= 0: return a
    if a.ndim == 3: return np.stack([gauss(a[..., i], s) for i in range(a.shape[2])], 2)
    p = int(3 * s) + 1
    b = np.pad(a, p, mode='reflect')
    fy = np.fft.fftfreq(b.shape[0]); fx = np.fft.fftfreq(b.shape[1])
    g = np.exp(-2 * (math.pi * s) ** 2 * (fy[:, None] ** 2 + fx[None, :] ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(b) * g))[p:-p, p:-p].astype(np.float32)


def fnoise(rng, n, beta=2.0, m=None):
    m = m or n
    w = rng.standard_normal((m, n)); fx = np.fft.fftfreq(n) * n; fy = np.fft.fftfreq(m) * m
    k = np.sqrt(fx[None, :] ** 2 + fy[:, None] ** 2); k[0, 0] = 1
    flt = 1.0 / k ** beta; flt[0, 0] = 0
    r = np.real(np.fft.ifft2(np.fft.fft2(w) * flt))
    a, b = np.percentile(r, 1), np.percentile(r, 99)
    return np.clip((r - a) / (b - a), 0, 1).astype(np.float32)


def lum(a): return a @ np.array([0.2126, 0.7152, 0.0722], np.float32)


def grade(a, sat=1.0, gain=1.0, lift=0.0, tint=(1, 1, 1), gamma=1.0):
    L = lum(a)[..., None]
    a = L + (a - L) * sat
    a = np.clip(a, 0, 1) ** gamma * gain * np.array(tint, np.float32)
    return np.clip(a * (1 - lift) + lift, 0.03, 0.95)


def save(a, name, q=88):
    im = Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255 + 0.5), 'RGBA' if a.shape[2] == 4 else 'RGB')
    if name.endswith('.png'): im.save(os.path.join(TEX, name), optimize=True)
    else: im.save(os.path.join(TEX, name), quality=q)


def mix_nrm(ns, ws):
    v = sum((n * 2 - 1) * w[..., None] for n, w in zip(ns, ws))
    v[..., 2] = np.maximum(v[..., 2], 0.05)
    v /= np.linalg.norm(v, axis=2, keepdims=True) + 1e-6
    return v * 0.5 + 0.5


def dusty(alb, disp, cover, rng, powder):
    """Dust settled on a scan: the scan's pits fill first, patchy; the powder is the moon_dusted scan."""
    cav = np.clip(0.55 - disp, 0, 1) * 2.0
    m = np.clip(cover + cav * 0.6 + (fnoise(rng, alb.shape[0], 1.3) - 0.5) * 0.55, 0, 1) ** 1.2
    return alb * (1 - m[..., None]) + powder * m[..., None]


def regrade_paint(a, target, sat_lo=0.12, sat_hi=0.35, lgain=1.0):
    """Recolour the saturated (painted) pixels of a scan to `target`, keeping the scan's own light/dark detail;
    bare plaster, rust and stains (low saturation) keep their own colour."""
    mx, mn = a.max(2), a.min(2); s = (mx - mn) / (mx + 1e-4)
    w = np.clip((s - sat_lo) / (sat_hi - sat_lo), 0, 1)[..., None]
    L = lum(a)[..., None]; Lm = float(np.median(L))
    rep = np.array(target, np.float32) * (L / Lm) ** 0.8 * lgain
    return np.clip(a * (1 - w) + rep * w, 0.03, 0.95)


# =============================================================================================== scan textures
BRICK_ROWS = [80, 156, 237, 318, 395, 472, 549, 632, 711, 788, 864, 945, 1023, 1104, 1181, 1262, 1341, 1420, 1498,
              1577, 1654, 1736, 1814, 1895, 1972]                 # bed joints of yellow_brick (px of 2048, from top)
BRICK_PHASE = [140, 60, 151, 73, 154, 69, 38, 115, 27, 105, 29, 98, 26, 114, 11, 71, 153, 75, 154, 73, 6, 77, 151, 79]
BRICK_PER = 240                                                   # head-joint period (px), measured
BRICK_TU, BRICK_TV = 2048 / 240 * 0.225, 2048 / 79 * 0.065        # metres per repeat: 205 x 55 mm bricks + joints


def make_textures():
    os.makedirs(TEX, exist_ok=True)
    for f in os.listdir(TEX): os.remove(os.path.join(TEX, f))
    rng = np.random.default_rng(SEED)
    n = 1024
    powder = grade(gauss(scan('moon_dusted_04', 'diff', n), 1.0), sat=0.5, gain=1.15, tint=(1.0, 0.99, 0.96))
    # fracture faces: gravel_concrete (cement + fine aggregate) with patches of concrete_debris (coarser)
    gc, cd = scan('gravel_concrete', 'diff', n), scan('concrete_debris', 'diff', n)
    rc = grade(scan('rock_embedded_concrete', 'diff', n), sat=0.3, gain=1.05)       # river-gravel aggregate
    m = np.clip((fnoise(rng, n, 2.2) - 0.5) * 2.5, 0, 1) * 0.6
    m2 = np.clip((fnoise(rng, n, 1.8) - 0.38) * 2.2, 0, 1) * 0.8
    cd = grade(cd, sat=0.5)
    a = gc * (1 - m2[..., None]) + rc * m2[..., None]
    a = grade(a * (1 - m[..., None]) + cd * m[..., None], sat=0.6, gain=0.77, tint=(1.0, 0.985, 0.955))
    d = (scan('gravel_concrete', 'disp', n, True) * (1 - m2) + scan('rock_embedded_concrete', 'disp', n, True) * m2) * (1 - m) \
        + scan('concrete_debris', 'disp', n, True) * m
    nr = mix_nrm([scan('gravel_concrete', 'nor_gl', n), scan('rock_embedded_concrete', 'nor_gl', n)], [1 - m2, m2])
    save(a, 'frac.jpg'); save(mix_nrm([nr, scan('concrete_debris', 'nor_gl', n)], [1 - m, m]), 'frac_n.jpg', 86)
    save(dusty(a, d, 0.55, rng, powder), 'frac_d.jpg')
    np.save('/tmp/rl_fracdisp.npy', np.asarray(Image.fromarray(np.uint8(d * 255)).resize((512, 512)), np.float32) / 255)
    np.save('/tmp/rl_bigdisp.npy', scan('broken_wall', 'disp', 512, True))
    # terrazzo floor finish: brown terrazzo regraded to grey-beige
    a = grade(scan('terrazzo_tiles', 'diff', 1536), sat=0.45, gain=0.9, tint=(1.0, 0.985, 0.95))
    d = scan('terrazzo_tiles', 'disp', 1536, True)
    save(a, 'terr.jpg', 84); save(scan('terrazzo_tiles', 'nor_gl', n), 'terr_n.jpg', 86)
    pw2 = np.asarray(Image.fromarray(np.uint8(powder * 255)).resize((1536, 1536)), np.float32) / 255
    save(dusty(a, d, 0.5, rng, pw2), 'terr_d.jpg', 84)
    # ceiling: peeling pink paint regraded to an old cream
    a = grade(regrade_paint(scan('peeling_painted_wall', 'diff', n), (0.76, 0.72, 0.61), 0.10, 0.30), sat=0.9, gain=0.9)
    d = scan('peeling_painted_wall', 'disp', n, True)
    save(a, 'cream.jpg'); save(scan('peeling_painted_wall', 'nor_gl', n), 'cream_n.jpg', 86)
    save(dusty(a, d, 0.55, rng, powder), 'cream_d.jpg')
    # wall paint: weathered turquoise plaster regraded to a faded pale green
    a = grade(regrade_paint(scan('blue_plaster_weathered', 'diff', n), (0.62, 0.72, 0.60), 0.08, 0.28), sat=0.75, gain=0.98)
    d = scan('blue_plaster_weathered', 'disp', n, True)
    save(a, 'green.jpg'); save(scan('blue_plaster_weathered', 'nor_gl', n), 'green_n.jpg', 86)
    save(dusty(a, d, 0.5, rng, powder), 'green_d.jpg')
    # brick: yellow_brick at 2048 so one brick face keeps real detail
    a = grade(scan('yellow_brick', 'diff', 2048), sat=0.68, gain=0.9, lift=0.02, tint=(1.0, 0.95, 0.8))
    d = scan('yellow_brick', 'disp', 2048, True)
    save(a, 'brick.jpg', 74); save(scan('yellow_brick', 'nor_gl', 1024), 'brick_n.jpg', 84)
    pw2 = np.asarray(Image.fromarray(np.uint8(powder * 255)).resize((2048, 2048)), np.float32) / 255
    save(dusty(a, d, 0.22, rng, pw2), 'brick_d.jpg', 74)
    # broken brick / bed faces: fired clay grain (gravel_concrete's grain carrying the brick scan's mean colour)
    bmean = a.reshape(-1, 3).mean(0)
    g = scan('gravel_concrete', 'diff', n); L = lum(g)[..., None]
    bx = np.clip(bmean * (L / L.mean()) ** 1.3 * 1.02, 0.03, 0.95)
    save(bx, 'brickx.jpg'); save(scan('gravel_concrete', 'nor_gl', n), 'brickx_n.jpg', 78)
    save(dusty(bx, scan('gravel_concrete', 'disp', n, True), 0.3, rng, powder), 'brickx_d.jpg')
    # rust
    save(grade(scan('rust_coarse_01', 'diff', 512), sat=0.75, gain=0.55, lift=0.02, gamma=1.2), 'rust.jpg')
    save(scan('rust_coarse_01', 'nor_gl', 512), 'rust_n.jpg', 86)
    # window frame paint: red paint regraded to faded grey-green, rust streaks kept
    a = regrade_paint(scan('rusty_painted_metal', 'diff', 512), (0.38, 0.42, 0.38), 0.25, 0.55)
    save(grade(a, sat=0.8), 'paint.jpg'); save(scan('rusty_painted_metal', 'nor_gl', 512), 'paint_n.jpg', 86)
    K.log('scan textures written')


MATS = ['frac', 'frac_d', 'terr', 'terr_d', 'cream', 'cream_d', 'green', 'green_d', 'brick', 'brick_d', 'brickx',
        'brickx_d', 'rust', 'paint', 'fines', 'dust']
MI = {k: i for i, k in enumerate(MATS)}
DUSTV = {MI[k]: MI[k + '_d'] for k in ('frac', 'terr', 'cream', 'green', 'brick', 'brickx')}
TILE = {'brickx': 0.45, 'frac': 0.55, 'terr': 2.6, 'cream': 1.3, 'green': 1.3, 'rust': 0.3, 'paint': 0.7}


def setup_materials():
    for k in MATS[:-2]:
        base = k[:-2] if k.endswith('_d') else k
        K.material(k, alb=os.path.join(TEX, k + '.jpg'), nrm=os.path.join(TEX, base + '_n.jpg'),
                   rough=0.6 if base in ('rust', 'paint') else 0.92)


def setup_heap_materials():
    K.material('fines', alb=os.path.join(TEX, 'fines.jpg'), nrm=os.path.join(TEX, 'fines_n.jpg'), rough=0.95)
    K.material('dust', alb=os.path.join(TEX, 'dust.png'), nrm=os.path.join(TEX, 'dust_n.jpg'), rough=1.0, cutout=True)


# =============================================================================================== cell geometry
FRACD = BIGD = None


def samp(A, u, v):
    """Bilinear, wrapping sample of a (n, n) map at uv (v up)."""
    n = A.shape[0]
    x = (np.asarray(u) % 1.0) * n - 0.5; y = (1 - np.asarray(v) % 1.0) * n - 0.5
    x0 = np.floor(x).astype(int); y0 = np.floor(y).astype(int); fx = x - x0; fy = y - y0
    x0 %= n; y0 %= n; x1 = (x0 + 1) % n; y1 = (y0 + 1) % n
    return A[y0, x0] * (1 - fx) * (1 - fy) + A[y0, x1] * fx * (1 - fy) + A[y1, x0] * (1 - fx) * fy + A[y1, x1] * fx * fy


def basis(nv):
    nv = np.asarray(nv, float)
    up = np.array([0, 0, 1.0]) if abs(nv[2]) < 0.9 else np.array([0, 1.0, 0])
    u = np.cross(up, nv); u /= np.linalg.norm(u); w = np.cross(nv, u)
    return u, w


def polyhedron(N, D):
    P = len(N); pts = []
    for i in range(P):
        for j in range(i + 1, P):
            for k in range(j + 1, P):
                A = N[[i, j, k]]
                if abs(np.linalg.det(A)) < 1e-7: continue
                x = np.linalg.solve(A, D[[i, j, k]])
                if np.all(N @ x <= D + 1e-7): pts.append(x)
    if len(pts) < 4: return None
    pts = np.unique(np.round(np.array(pts), 7), axis=0)
    return pts if len(pts) >= 4 else None


def hull_bm(pts):
    bm = bmesh.new()
    for p in pts: bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    for v in [v for v in bm.verts if not v.link_faces]: bm.verts.remove(v)
    return bm


class Cell:
    """A broken piece: planes (normals N, offsets D, per-plane material or 'frac'), its hull points (the rigid body
    proxy), what it is. Stored about its centroid."""
    def __init__(self, N, D, mats, pts, kind, **kw):
        self.N, self.D, self.mats, self.kind = np.array(N, float), np.array(D, float), list(mats), kind
        self.rebar = []; self.M = Matrix.Identity(4); self.frac_as = None; self.uvmode = None
        self.__dict__.update(kw)
        c = pts.mean(0)
        self.D = self.D - self.N @ c; self.pts = pts - c; self.center = c
        self.size = float(np.max(self.pts.max(0) - self.pts.min(0)))
        bm = hull_bm(self.pts); self.vol = abs(bm.calc_volume()); bm.free()


def cell_mesh(rng, c, L=0.016, Lflat=0.05, amp=0.016, famp=0.004, chip=0.012, chipw=0.03, wallmode=False):
    """Hi-res mesh of a cell: hull, subdivided (fine on fracture faces), fracture faces displaced by the scan height
    maps (broken_wall disp for the large undulation, the fracture scans' disp for the grain), broken arrises
    chipped. Returns a bmesh in the cell's local frame."""
    N, D, mats = c.N, c.D, c.mats
    bm = hull_bm(c.pts)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1.0), verts=bm.verts[:], edges=bm.edges[:])
    bm.normal_update()
    pl = bm.faces.layers.int.new('pl')
    for f in bm.faces:
        cc = np.array(f.calc_center_median()); nn = np.array(f.normal)
        f[pl] = int(np.argmin(np.abs(N @ cc - D) * 20 + (1 - N @ nn)))
    isfrac = [m == 'frac' for m in mats]
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for _ in range(14):
        le = []
        for e in bm.edges:
            fr = any(isfrac[f[pl]] for f in e.link_faces)
            if e.calc_length() > (L if fr else Lflat): le.append(e)
        if not le: break
        bmesh.ops.subdivide_edges(bm, edges=le, cuts=1, use_grid_fill=False)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    same = [e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][pl] == e.link_faces[1][pl]
            and not isfrac[e.link_faces[0][pl]]]
    if same:
        try: bmesh.ops.beautify_fill(bm, faces=list({f for e in same for f in e.link_faces}), edges=same)
        except Exception: pass
    bm.verts.ensure_lookup_table(); bm.verts.index_update()
    co = np.array([v.co[:] for v in bm.verts])
    S = D[None, :] - co @ N.T
    on = np.abs(S) < 2e-5
    disp = np.zeros_like(co)
    off = rng.uniform(0, 1, (len(N), 4))
    for k in range(len(N)):
        if not isfrac[k] or amp <= 0: continue
        idx = np.where(on[:, k])[0]
        if not len(idx): continue
        u, w = basis(N[k]); pu, pw = co[idx] @ u, co[idx] @ w
        h = amp * (samp(BIGD, pu / 0.9 + off[k, 0], pw / 0.9 + off[k, 1]) - 0.5) * 2.2
        h += famp * (samp(FRACD, pu / 0.35 + off[k, 2], pw / 0.35 + off[k, 3]) - 0.5) * 2
        if wallmode:                                          # bricks pulled out of or left proud of the break
            wc = co[idx] + c.center
            course = np.floor(wc[:, 2] / 0.065).astype(int)
            bi = np.floor((wc[:, 0] + 0.1075 * (course % 2)) / 0.215).astype(int)
            hsh = np.sin(course * 12.9898 + bi * 78.233 + c.seed) * 43758.5453
            h += (hsh - np.floor(hsh) - 0.5) * 0.035
        disp[idx] += N[k][None, :] * h[:, None]
    if chip > 0:                                              # chipping along broken arrises
        Sm = np.where(on, np.inf, np.maximum(S, 0)); m = Sm.min(1); non = on.sum(1)
        nearest = np.argmin(Sm, 1)
        fr_near = np.array([any(isfrac[k] for k in np.where(on[i])[0]) or isfrac[nearest[i]] for i in range(len(co))])
        o3 = Vector(rng.uniform(-100, 100, 3))
        mask = np.array([max(0.0, min(1.0, (noise.noise(Vector(p) * 22 + o3) + 0.1) * 2.4)) for p in co])
        mask2 = np.array([0.5 + 0.5 * noise.noise(Vector(p) * 60 + o3) for p in co])
        w = chipw * (0.6 + 0.8 * mask2)
        depth = chip * mask * np.where(non >= 2, 1.0, np.clip(1 - m / w, 0, 1) ** 1.6) * np.where(fr_near, 1.0, 0.25)
        for i in np.where(depth > 1e-5)[0]:
            ks = [k for k in np.where(on[i])[0] if isfrac[k]]
            if not ks: continue
            nv = N[ks].sum(0); disp[i] -= nv / (np.linalg.norm(nv) + 1e-9) * depth[i]
    for v, p in zip(bm.verts, co + disp): v.co = p
    # UVs + materials from the undisplaced positions
    uvl = bm.loops.layers.uv.verify()
    ou = rng.uniform(0, 1, (len(N), 2))
    for f in bm.faces:
        k = f[pl]; key = mats[k]
        if key == 'frac' and c.frac_as is not None: key = c.frac_as(f, co)
        f.material_index = MI[key]
        if c.uvmode is not None and c.uvmode(f, k, key, co, uvl): continue
        u, w_ = basis(N[k]); t = TILE.get(key, 0.55)
        for lp in f.loops:
            p = co[lp.vert.index]
            lp[uvl].uv = (p @ u / t + ou[k, 0], p @ w_ / t + ou[k, 1])
    bm.faces.layers.int.remove(pl)
    bm.normal_update()
    return bm


def outline_planes(rng, a, b, k, jitter=0.15, rmin=0.82, tiltmax=0.35):
    """k vertical-ish planes round an a x b ellipse: an irregular broken outline in plan."""
    N, D = [], []
    ang0 = rng.uniform(0, 2 * math.pi)
    for i in range(k):
        t = ang0 + 2 * math.pi * (i + rng.uniform(-jitter, jitter) * 2) / k
        c, s = math.cos(t), math.sin(t)
        r = 1.0 / math.sqrt((c / a) ** 2 + (s / b) ** 2) * rng.uniform(rmin, 1.0)
        tilt = rng.uniform(-tiltmax, tiltmax)
        nv = np.array([c, s, tilt]); nv /= np.linalg.norm(nv)
        N.append(nv); D.append(r / math.sqrt(1 + tilt * tilt))
    return N, D


def voronoi_cells(rng, baseN, baseD, basemats, seeds, kind, min_vol=4e-5, **kw):
    cells = []
    for i, s in enumerate(seeds):
        N, D, mats = list(baseN), list(baseD), list(basemats)
        for j, s2 in enumerate(seeds):
            if i == j: continue
            nv = s2 - s; nv = nv / np.linalg.norm(nv)
            N.append(nv); D.append(nv @ (s + s2) / 2); mats.append('frac')
        NN, DD = np.array(N), np.array(D)
        pts = polyhedron(NN, DD)
        if pts is None: continue
        keep = [k for k in range(len(N)) if np.sum(np.abs(pts @ NN[k] - DD[k]) < 1e-6) >= 3]
        c = Cell(NN[keep], DD[keep], [mats[k] for k in keep], pts, kind, seed=float(rng.uniform(0, 99)), **kw)
        if c.vol < min_vol: continue
        cells.append(c)
    return cells


def slab_rebar(rng, c, t, spx=0.15, spy=0.2, p_out=0.55):
    """Bottom steel of the slab (10 mm bars): where a bar line leaves the cell through a fracture face, it may stick
    out (snapped, bent)."""
    lo, hi = c.pts.min(0) + c.center, c.pts.max(0) + c.center
    out = []
    for axis, sp, z in ((0, spx, -t / 2 + 0.025), (1, spy, -t / 2 + 0.036)):
        o = 1 - axis
        for cpos in np.arange(-3.0 + c.bar_off[axis], 3.0, sp):
            if not (lo[o] < cpos < hi[o]): continue
            p0 = np.zeros(3); p0[o] = cpos; p0[2] = z; p0 -= c.center
            d = np.zeros(3); d[axis] = 1
            smin, smax, kmin, kmax = -9.0, 9.0, -1, -1
            for k in range(len(c.N)):
                nd = c.N[k] @ d; r = c.D[k] - c.N[k] @ p0
                if abs(nd) < 1e-9:
                    if r < 0: smin, smax = 1, -1
                    continue
                s = r / nd
                if nd > 0 and s < smax: smax, kmax = s, k
                if nd < 0 and s > smin: smin, kmin = s, k
            if smax - smin < 0.04: continue
            for s, k, sg in ((smax, kmax, 1), (smin, kmin, -1)):
                if k < 0 or c.mats[k] != 'frac' or rng.random() > p_out: continue
                L = min(0.5, 0.03 + rng.exponential(0.11))
                out.append((p0 + d * (s - sg * 0.03), d * sg, L))
    return out


def brick_cell(rng, frac):
    """A buff brick (205 x 100 x 55 mm) or a broken part of one."""
    a, b, h = 0.205, 0.10, 0.055
    N = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    D = [a / 2, a / 2, b / 2, b / 2, h / 2, h / 2]
    mats = ['brick'] * 6
    if frac < 1.0:
        nv = np.array([1, rng.uniform(-0.5, 0.5), rng.uniform(-0.4, 0.4)]); nv /= np.linalg.norm(nv)
        N.append(nv); D.append(a * (frac - 0.5)); mats.append('frac')
    for _ in range(int(rng.integers(0, 3))):                 # corners knocked off
        nv = np.array([rng.choice([-1, 1]) * rng.uniform(0.4, 1), rng.choice([-1, 1]) * rng.uniform(0.3, 1),
                       rng.choice([-1, 1]) * rng.uniform(0.3, 1)]); nv /= np.linalg.norm(nv)
        hmax = np.abs(nv) @ np.array([a / 2, b / 2, h / 2])
        N.append(nv); D.append(hmax * rng.uniform(0.72, 0.92)); mats.append('frac')
    N = np.array(N, float); D = np.array(D, float)
    c = Cell(N, D, mats, polyhedron(N, D), 'brick', seed=float(rng.uniform(0, 99)))
    c.frac_as = lambda f, co: 'brick'
    set_brick_uv(rng, c)
    return c


def set_brick_uv(rng, c):
    """Stretcher faces map onto one real brick of the scan; ends, beds and breaks onto its middle."""
    r = int(rng.integers(0, len(BRICK_ROWS) - 1)); kk = int(rng.integers(0, 12))
    v0 = 1 - BRICK_ROWS[r + 1] / 2048; v1 = 1 - BRICK_ROWS[r] / 2048
    u0 = ((BRICK_PHASE[r] + kk * BRICK_PER) % 2048) / 2048
    umid = u0 + BRICK_PER / 2048 / 2; vmid = (v0 + v1) / 2

    def fn(f, k_, key, co, uvl):
        nn = f.normal
        ax = max(range(3), key=lambda i: abs(nn[i]))
        for lp in f.loops:
            p = co[lp.vert.index] + c.center
            if ax == 1 and key == 'brick' and k_ < 6:          # stretcher face of the brick: the scan's brick
                uu = umid + p[0] / BRICK_TU * 0.95; vv = vmid + p[2] / BRICK_TV * 0.9
            else:                                               # ends, beds, breaks: fired clay
                f.material_index = MI['brickx']
                a_, b_ = [(1, 2), (0, 2), (0, 1)][ax]
                uu = p[a_] / 0.45 + umid * 7; vv = p[b_] / 0.45 + vmid * 7
            lp[uvl].uv = (uu, vv)
        return True
    c.uvmode = fn


def crumb_cell(rng, s, mat='frac'):
    for _ in range(30):
        N, D = [], []
        sc = np.array([1.0, rng.uniform(0.5, 0.95), rng.uniform(0.25, 0.6)])
        for i in range(int(rng.integers(9, 15))):
            nv = rng.normal(size=3) / sc; nv /= np.linalg.norm(nv)
            N.append(nv); D.append(s / 2 * np.sqrt((nv ** 2) @ (sc ** 2)) * rng.uniform(0.6, 1.0))
        N = np.array(N); D = np.array(D); pts = polyhedron(N, D)
        if pts is not None: break
    c = Cell(N, D, ['brickx' if mat == 'brick' else mat] * len(N), pts, 'crumb', seed=float(rng.uniform(0, 99)))
    return c


# =============================================================================================== bars and profiles
def tube_bm(points, r, sides=7, mat='rust', vt=0.3):
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    P = [Vector(p) for p in points]; T = []
    for i in range(len(P)):
        t = P[1] - P[0] if i == 0 else (P[-1] - P[-2] if i == len(P) - 1 else (P[i + 1] - P[i]).normalized() + (P[i] - P[i - 1]).normalized())
        T.append(t.normalized())
    ref = Vector((0, 0, 1)) if abs(T[0].z) < 0.9 else Vector((1, 0, 0))
    nrm = T[0].cross(ref).normalized(); rings = []; vacc = [0.0]
    ou = float(np.random.default_rng(len(points) * 7 + int(P[0].x * 1000) % 97).uniform(0, 1))
    for i, p in enumerate(P):
        if i: nrm = (nrm - T[i] * nrm.dot(T[i])).normalized(); vacc.append(vacc[-1] + (P[i] - P[i - 1]).length)
        bi = T[i].cross(nrm)
        rr = r * (0.7 if i == len(P) - 1 else 1.0)                     # snapped end necks down
        rings.append([bm.verts.new(p + (nrm * math.cos(2 * math.pi * k / sides) + bi * math.sin(2 * math.pi * k / sides)) * rr) for k in range(sides)])
    for i in range(len(rings) - 1):
        for k in range(sides):
            k2 = (k + 1) % sides
            f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k])); f.material_index = MI[mat]
            for lp, uv in zip(f.loops, ((k / sides * 0.1, vacc[i] / vt), ((k + 1) / sides * 0.1, vacc[i] / vt),
                                        ((k + 1) / sides * 0.1, vacc[i + 1] / vt), (k / sides * 0.1, vacc[i + 1] / vt))):
                lp[uvl].uv = (uv[0] + ou, uv[1])
    for ring, rev in ((rings[0], True), (rings[-1], False)):
        f = bm.faces.new(list(reversed(ring)) if rev else ring); f.material_index = MI[mat]
        for lp in f.loops: lp[uvl].uv = (ou, 0.5)
    bm.normal_update()
    return bm


def bent_bar(rng, start, d, length, surf, r):
    """A snapped bar: straight out of the break a few cm, one smooth bend (mostly downward), then straight; it
    doesn't pass under the fines (lies on them) or the floor. Points every ~1.2 cm."""
    d = d.normalized(); p = start.copy(); pts = [p.copy()]
    s0 = min(length, rng.uniform(0.03, 0.08)); n0 = max(2, int(s0 / 0.02))
    for _ in range(n0): p = p + d * (s0 / n0); pts.append(p.copy())
    rem = length - s0
    if rem > 0.02:
        side = Vector(rng.normal(size=3)); side -= d * side.dot(d)
        tgt = (Vector((0, 0, -1)) * rng.uniform(0.3, 1.0) + side.normalized() * rng.uniform(0.2, 1.0)).normalized()
        ax = d.cross(tgt)
        if ax.length < 1e-4: ax = Vector((1, 0, 0))
        ax.normalize(); ang = math.radians(rng.uniform(12, 75)); R = rng.uniform(0.03, 0.09)
        arc = min(rem, R * ang); n1 = max(3, int(arc / 0.012))
        for _ in range(n1):
            d = (Matrix.Rotation(ang / n1, 3, ax) @ d).normalized(); p = p + d * (arc / n1); pts.append(p.copy())
        rem -= arc
        n2 = max(1, int(rem / 0.03))
        for _ in range(n2):
            d = (d + Vector((0, 0, -0.05))).normalized(); p = p + d * (rem / n2); pts.append(p.copy())
    for q in pts[2:]:
        s = surf(q.x, q.y) + r * 0.5
        if q.z < s: q.z = s
        q.z = max(q.z, r)
    return pts


def rest_path(xy, surf, r, win=6):
    """Heights for a stiff bar/section laid along xy points over the heap: it rests on the high points and bridges
    small hollows (running max, smoothed, never under the surface)."""
    s = np.array([surf(x, y) for x, y in xy]) + r
    pad = np.pad(s, win, mode='edge')
    mx = np.array([pad[i:i + 2 * win + 1].max() for i in range(len(s))])
    k = np.exp(-np.linspace(-2, 2, 2 * win + 1) ** 2); k /= k.sum()
    sm = np.convolve(np.pad(mx, win, mode='edge'), k, 'valid')
    out = np.maximum(s, sm - 0.004)
    for _ in range(3): out = np.maximum(s, np.convolve(np.pad(out, 3, mode='edge'), np.ones(7) / 7, 'valid'))
    return out


def profile_bm(path, prof, mat, scale_u=0.7, roll=None):
    """Sweep a 2D profile [(a, b)] along a polyline: the steel window section."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    P = [Vector(p) for p in path]; rings = []; vacc = [0.0]
    for i, p in enumerate(P):
        t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
        if i: vacc.append(vacc[-1] + (P[i] - P[i - 1]).length)
        a = Vector((0, 0, 1)) - t * t.z
        if a.length < 1e-3: a = Vector((1, 0, 0)) - t * t.x
        a.normalize(); b = t.cross(a)
        if roll is not None:
            ang = roll[i]; a, b = a * math.cos(ang) + b * math.sin(ang), b * math.cos(ang) - a * math.sin(ang)
        rings.append([bm.verts.new(p + a * pa + b * pb) for pa, pb in prof])
    n = len(prof); per = [0.0]
    for k in range(n): per.append(per[-1] + math.hypot(prof[(k + 1) % n][0] - prof[k][0], prof[(k + 1) % n][1] - prof[k][1]))
    for i in range(len(rings) - 1):
        for k in range(n):
            k2 = (k + 1) % n
            f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k])); f.material_index = MI[mat]
            for lp, uv in zip(f.loops, ((per[k], vacc[i]), (per[k + 1], vacc[i]), (per[k + 1], vacc[i + 1]), (per[k], vacc[i + 1]))):
                lp[uvl].uv = (uv[0] / scale_u, uv[1] / scale_u)
    for ring, rev in ((rings[0], True), (rings[-1], False)):
        f = bm.faces.new(list(reversed(ring)) if rev else ring); f.material_index = MI[mat]
        for lp in f.loops: lp[uvl].uv = (0.2, 0.2)
    bm.normal_update()
    return bm


# =============================================================================================== objects
def to_object(bm, name, angle=50.0, smooth=True):
    bm.normal_update()
    lim = math.cos(math.radians(angle))
    sharp = [e for e in bm.edges if len(e.link_faces) == 2 and
             (e.link_faces[0].material_index != e.link_faces[1].material_index or
              e.link_faces[0].normal.dot(e.link_faces[1].normal) < lim)]
    for f in bm.faces: f.smooth = smooth
    if sharp: bmesh.ops.split_edges(bm, edges=sharp)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for k in MATS: me.materials.append(K._mats[k])
    for v in me.vertices:
        if v.co.z < 0: v.co.z = 0.0
    me.update()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


def proxy_object(c, name):
    bm = hull_bm(c.pts)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


def rot(rx, ry, rz):
    return (Matrix.Rotation(math.radians(rz), 4, 'Z') @ Matrix.Rotation(math.radians(ry), 4, 'Y') @
            Matrix.Rotation(math.radians(rx), 4, 'X'))


# =============================================================================================== the pieces
def core_h(x, y, lumpy=1.0):
    """The core of crushed stuff the pieces land on: peak behind centre, ~30-38 degree flanks, lumpy (the lumps
    catch the pieces like the buried rubble would)."""
    r = np.sqrt(((x - 0.02) / 0.9) ** 2 + ((y - 0.05) / 0.62) ** 2)
    base = 0.44 * np.clip(1 - r, 0, None) ** 1.3
    if np.ndim(x) == 0:
        lumps = 0.045 * noise.noise(Vector((float(x) * 6.5, float(y) * 6.5, 0.7)))
    else:
        lumps = 0.045 * np.vectorize(lambda a, b: noise.noise(Vector((a * 6.5, b * 6.5, 0.7))))(x, y)
    return np.clip(base + lumpy * lumps * np.clip(base / 0.12, 0, 1), 0, None)


def make_pieces(rng):
    def slab(a, b, t, nseeds, cluster=None):
        N, D = outline_planes(rng, a / 2, b / 2, int(rng.integers(7, 10)))
        N += [np.array([0, 0, 1.0]), np.array([0, 0, -1.0])]; D += [t / 2, t / 2]
        mats = ['frac'] * (len(N) - 2) + ['terr', 'cream']
        seeds = []
        while len(seeds) < nseeds:
            p = np.array([rng.uniform(-a / 2, a / 2), rng.uniform(-b / 2, b / 2), rng.uniform(-1, 1) * t * 1.1])
            if cluster is not None and rng.random() < 0.5: p[:2] = cluster + rng.normal(0, 0.14, 2)
            if (p[0] / (a / 2)) ** 2 + (p[1] / (b / 2)) ** 2 > 0.85: continue
            if seeds and min(np.linalg.norm(p[:2] - s[:2]) for s in seeds) < 0.13: continue
            seeds.append(p)
        cs = voronoi_cells(rng, N, D, mats, seeds, 'slab', t=t)
        for c in cs:
            zt, zb = t / 2 - c.center[2], -t / 2 - c.center[2]
            c.lost_finish = False

            def fa(f, co, zt=zt, zb=zb, c=c):
                z = np.mean([co[v.index][2] for v in f.verts])
                if z > zt - 0.02: return 'frac' if c.lost_finish else 'terr'     # the terrazzo tile in section
                if z < zb + 0.012: return 'cream'                                # plaster + paint under the slab
                return 'frac'
            c.frac_as = fa
            c.bar_off = rng.uniform(0, 0.15, 2)
            c.rebar = slab_rebar(rng, c, t)
        return cs

    slabA = slab(1.55, 1.15, 0.14, 11, cluster=np.array([0.25, -0.1]))
    slabB = slab(1.05, 0.8, 0.13, 6)
    for c in slabB:                                           # some of B lost its terrazzo: the mortar bed shows
        if rng.random() < 0.5:
            c.mats = ['frac' if m == 'terr' else m for m in c.mats]; c.lost_finish = True
    # exterior wall: 22 cm buff brick, pale green plaster inside; breaks run mostly along joints
    a, h, t = 1.35, 0.95, 0.22
    N, D = outline_planes(rng, a / 2, h / 2, 8, rmin=0.85)
    N = [np.array([n[0], n[2], n[1]]) for n in N]                  # outline in the x-z plane
    N += [np.array([0, 1.0, 0]), np.array([0, -1.0, 0])]; D += [t / 2, t / 2]
    mats = ['frac'] * (len(N) - 2) + ['green', 'brick']
    seeds = [np.array([(xi - 1.5) * 0.36 + rng.normal(0, 0.06), rng.uniform(-0.4, 0.4) * t,
                       (zi - 1) * 0.32 + rng.normal(0, 0.04)]) for zi in range(3) for xi in range(4)]
    wall = voronoi_cells(rng, N, D, mats, seeds, 'wall', t=t)
    for c in wall:
        yb = t / 2 - c.center[1]
        c.frac_as = (lambda f, co, yb=yb: 'frac' if np.mean([co[v.index][1] for v in f.verts]) > yb - 0.022 else 'brick')
        c.uvmode = wall_uv(c)
    # a broken length of the edge beam (plastered three sides) with its cage out of both ends
    bw, bh, bl = 0.25, 0.32, 0.62
    N = [np.array(v, float) for v in ((0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
    D = [bw / 2, bw / 2, bh / 2, bh / 2]; mats = ['cream', 'cream', 'frac', 'cream']
    for sg in (1, -1):
        for _ in range(2):
            nv = np.array([sg, rng.uniform(-0.5, 0.5), rng.uniform(-0.6, 0.6)]); nv /= np.linalg.norm(nv)
            N.append(nv); D.append(bl / 2 * rng.uniform(0.75, 1.0) * abs(nv[0])); mats.append('frac')
    beam = Cell(N, D, mats, polyhedron(np.array(N), np.array(D)), 'beam', seed=3.0)
    for yy in (-1, 1):
        for zz in (-1, 1):
            p = np.array([0, yy * (bw / 2 - 0.04), zz * (bh / 2 - 0.04)]) - beam.center
            for sg in (1, -1):
                if rng.random() < 0.85:
                    s = 0.0
                    while np.all(beam.N @ (p + np.array([sg * s, 0, 0])) <= beam.D) and s < 1: s += 0.005
                    beam.rebar.append((p + np.array([sg * (s - 0.03), 0, 0]), np.array([sg, 0, 0.0]), rng.uniform(0.12, 0.36)))
    # medium chunks: blocks of column / beam broken up
    chunks = []
    for blk in range(2):
        dims = np.array([0.6, 0.48, 0.34])
        bN, bD = outline_planes(rng, dims[0] / 2, dims[1] / 2, 7, rmin=0.75, tiltmax=0.5)
        bN += [np.array([0.1, 0.05, 1.0]) / 1.006, np.array([-0.05, 0.1, -1.0]) / 1.006]; bD += [dims[2] / 2, dims[2] / 2]
        mats = ['frac'] * 7 + ['cream' if blk == 0 else 'frac', 'frac']
        seeds = [rng.uniform(-dims / 2, dims / 2) for _ in range(12)]
        chunks += voronoi_cells(rng, bN, bD, mats, seeds, 'chunk', min_vol=1.5e-4)
    bricks = [brick_cell(rng, f) for f in rng.choice([1.0, 0.8, 0.62, 0.5, 0.38], 36, p=[0.2, 0.2, 0.25, 0.2, 0.15])]
    crumbs = [crumb_cell(rng, rng.uniform(0.025, 0.08), 'frac' if rng.random() < 0.72 else 'brick') for _ in range(120)]
    flakes = []
    for i in range(28):                                       # plaster flakes, painted cream or green on one side
        s = rng.uniform(0.05, 0.17); th = rng.uniform(0.011, 0.018)
        N, D = outline_planes(rng, s / 2, s / 2 * rng.uniform(0.5, 0.9), int(rng.integers(5, 8)), rmin=0.7)
        N += [np.array([0, 0, 1.0]), np.array([0, 0, -1.0])]; D += [th / 2, th / 2]
        mats = ['frac'] * (len(N) - 2) + ['cream' if rng.random() < 0.55 else 'green', 'frac']
        pts = polyhedron(np.array(N), np.array(D))
        if pts is None: continue
        flakes.append(Cell(N, D, mats, pts, 'flake', seed=float(rng.uniform(0, 99)), bend=rng.uniform(-3, 3)))
    return slabA, slabB, wall, beam, chunks, bricks, crumbs, flakes


def wall_uv(c):
    """Wall faces in wall coordinates so the brick courses stay level across the outer face and the breaks."""
    def fn(f, k, key, co, uvl):
        if key != 'brick': return False
        nn = f.normal; ax = max(range(3), key=lambda i: abs(nn[i]))
        for lp in f.loops:
            p = co[lp.vert.index] + c.center
            if ax == 1: lp[uvl].uv = (p[0] / BRICK_TU + 0.13, p[2] / BRICK_TV + 0.31)   # wall face: the scan's courses
            else:                                                          # breaks through the brickwork: fired clay
                f.material_index = MI['brickx']
                a_, b_ = [(1, 2), (0, 2), (0, 1)][ax]
                lp[uvl].uv = (p[a_] / 0.45, p[b_] / 0.45)
        return True
    return fn


def simulate(rng, groups, passive=()):
    """Bullet: the pieces fall onto the core, the floor and the pieces already settled (passive) and come to rest
    on each other."""
    sc = bpy.context.scene
    bpy.ops.rigidbody.world_add()
    rw = sc.rigidbody_world; rw.substeps_per_frame = 12; rw.solver_iterations = 30
    xs = np.arange(X0, X1 + 1e-6, 0.03); ys = np.arange(Y0, Y1 + 1e-6, 0.03)
    XX, YY = np.meshgrid(xs, ys); ZZ = core_h(XX, YY)
    me = bpy.data.meshes.new('core'); nx = len(xs)
    vs = [(float(x), float(y), float(z)) for x, y, z in zip(XX.ravel(), YY.ravel(), ZZ.ravel())]
    fs = [(j * nx + i, j * nx + i + 1, (j + 1) * nx + i + 1, (j + 1) * nx + i) for j in range(len(ys) - 1) for i in range(nx - 1)]
    me.from_pydata(vs, [], fs); core = bpy.data.objects.new('core', me); sc.collection.objects.link(core)
    bpy.ops.mesh.primitive_plane_add(size=12); floor = bpy.context.active_object
    for o, shape in ((core, 'MESH'), (floor, 'BOX')):
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.rigidbody.object_add(); o.rigid_body.type = 'PASSIVE'; o.rigid_body.collision_shape = shape
        o.rigid_body.friction = 1.0; o.rigid_body.restitution = 0.0
    for c in passive:
        ob = proxy_object(c, 'pp_%s' % c.kind); ob.matrix_world = c.M
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
        bpy.ops.rigidbody.object_add(); ob.rigid_body.type = 'PASSIVE'; ob.rigid_body.collision_shape = 'CONVEX_HULL'
        ob.rigid_body.friction = 1.0; ob.rigid_body.collision_margin = 0.001
        floor_extra = getattr(simulate, 'extra', []); floor_extra.append(ob); simulate.extra = floor_extra
    items = []
    for cells, place in groups:
        for i, c in enumerate(cells):
            ob = proxy_object(c, 'px_%s_%d' % (c.kind, len(items)))
            ob.matrix_world = place(i, c)
            bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
            bpy.ops.rigidbody.object_add()
            rb = ob.rigid_body; rb.collision_shape = 'CONVEX_HULL'; rb.mass = max(0.05, c.vol * 2200)
            rb.friction = 1.0; rb.restitution = 0.0; rb.linear_damping = 0.55; rb.angular_damping = 0.85
            rb.use_deactivation = True
            rb.collision_margin = 0.001
            items.append((c, ob))
    F = 200
    sc.frame_start = 1; sc.frame_end = F; rw.point_cache.frame_start = 1; rw.point_cache.frame_end = F
    for f in range(1, F + 1): sc.frame_set(f)
    deps = bpy.context.evaluated_depsgraph_get()
    for c, ob in items: c.M = ob.evaluated_get(deps).matrix_world.copy()
    for o in [core, floor] + [ob for _, ob in items] + getattr(simulate, 'extra', []): bpy.data.objects.remove(o)
    simulate.extra = []
    try: bpy.ops.rigidbody.world_remove()
    except Exception: pass
    sc.frame_set(1)


class Support:
    """Height of what's already there (the lumpy core and the settled pieces' hulls) for placing drops clear of it."""
    def __init__(self, cells):
        bm = bmesh.new()
        for c in cells:
            hb = hull_bm(c.pts); hb.transform(c.M)
            tmp = bpy.data.meshes.new('tmp'); hb.to_mesh(tmp); bm.from_mesh(tmp); bpy.data.meshes.remove(tmp); hb.free()
        self.bvh = BVHTree.FromBMesh(bm) if len(bm.verts) else None
        bm.free()

    def __call__(self, x, y):
        z = float(core_h(x, y))
        if self.bvh is not None:
            hit = self.bvh.ray_cast(Vector((x, y, 4.0)), Vector((0, 0, -1)), 5.0)
            if hit[0] is not None: z = max(z, hit[0].z)
        return z


def clear_lift(sup, Ms_cells, gap=0.025):
    """How far to raise a group (list of (matrix, cell)) so every hull point is `gap` above the support."""
    need = 0.0
    for M, c in Ms_cells:
        for p in c.pts:
            w = M @ Vector(p); need = max(need, sup(w.x, w.y) + gap - w.z)
    return need


def drop_pieces(rng):
    slabA, slabB, wall, beam, chunks, bricks, crumbs, flakes = make_pieces(rng)
    cache = '/tmp/rl_sim_%d.npy' % SEED
    allc = slabA + slabB + wall + [beam] + chunks + bricks + crumbs + flakes
    if os.environ.get('RL_SIMCACHE') and os.path.exists(cache):
        Ms = np.load(cache)
        for c, m in zip(allc, Ms): c.M = Matrix(m.tolist())
    else:
        rd = np.random.default_rng(SEED + 1)
        settled = []

        def out(c): t = c.M.translation; return abs(t.x) > DX - 0.2 or abs(t.y) > DY - 0.18

        def assembly(cells, origin, R, spread=1.03, extra=0.04):
            """A slab or wall section coming down in one piece (already cracked): placed clear of what's there."""
            sup = Support(settled)
            Ms = [(Matrix.Translation(origin) @ R @ Matrix.Translation(Vector(c.center) * spread), c) for c in cells]
            lift = clear_lift(sup, Ms) + extra
            Ms = {id(c): Matrix.Translation((0, 0, lift)) @ M for M, c in Ms}
            return (cells, lambda i, c: Ms[id(c)])

        def scatter(cells, cx, cy, sx, sy, hmin=0.05, hmax=0.2):
            """Loose pieces dropped from just above the heap, clear of it and of each other."""
            sup = Support(settled); placed = []; Ms = {}
            for c in cells:
                r = c.size * 0.55
                x, y = float(np.clip(rd.normal(cx, sx), -0.85, 0.85)), float(np.clip(rd.normal(cy, sy), -0.55, 0.6))
                R = rot(*rd.uniform(-180, 180, 3))
                M = Matrix.Translation((x, y, 0)) @ R
                z = clear_lift(sup, [(M, c)], 0.02) + rd.uniform(hmin, hmax)
                for (px, py, pz, pr) in placed:
                    dxy = math.hypot(px - x, py - y)
                    if dxy < pr + r: z = max(z, pz + math.sqrt((pr + r) ** 2 - dxy ** 2) + 0.01)
                placed.append((x, y, z, r))
                Ms[id(c)] = Matrix.Translation((0, 0, z)) @ M
            return (cells, lambda i, c: Ms[id(c)])

        def stage(groups):
            nonlocal settled
            simulate(rd, groups, passive=settled)
            new = [c for g in groups for c in g[0]]
            redo = [c for c in new if out(c)]
            settled += [c for c in new if not out(c)]
            return redo
        r1 = stage([assembly(slabA, Vector((-0.15, 0.05, 0.0)), rot(-14, 9, 18))])
        r1 += stage([assembly(wall, Vector((0.3, 0.2, 0.0)), rot(64, 0, -12), 1.04)])
        r1 += stage([assembly(slabB, Vector((0.42, -0.08, 0.0)), rot(12, -14, -40))])
        K.log('strays of the big sections, dropped again:', len(r1))
        r2 = stage([scatter(r1 + [beam], 0.0, 0.05, 0.22, 0.14, 0.03, 0.08)])
        r2 += stage([scatter(chunks, 0.0, 0.05, 0.3, 0.2)])
        r2 += stage([scatter(bricks + r2, 0.1, 0.0, 0.36, 0.24)])
        stage([scatter(flakes, 0.0, -0.05, 0.4, 0.27), ])
        stage([scatter(crumbs, 0.0, 0.0, 0.42, 0.28, 0.02, 0.12)])
        big_out = [c for c in allc if out(c) and c.kind in ('slab', 'wall', 'beam')]
        if big_out:
            K.log('moving', len(big_out), 'big strays back onto the heap')
            settled = [c for c in settled if c not in big_out]
            sup = Support(settled); Ms = {}
            for c in big_out:
                t = c.M.translation; x, y = t.x * 0.55, t.y * 0.55
                M = Matrix.Translation((x - t.x, y - t.y, 0)) @ c.M
                Ms[id(c)] = Matrix.Translation((0, 0, clear_lift(sup, [(M, c)], 0.03) + 0.03)) @ M
            stage([(big_out, lambda i, c: Ms[id(c)])])
        np.save(cache, np.array([np.array(c.M) for c in allc]))
    keep = []
    for c in allc:
        t = c.M.translation
        if abs(t.x) > DX - 0.14 or abs(t.y) > DY - 0.12:
            if c.kind in ('crumb', 'flake', 'brick', 'chunk'): continue
            K.log('warning: big piece out of bounds', c.kind, tuple(round(v, 2) for v in t))
        ztop = max((c.M @ Vector(p)).z for p in c.pts)
        if ztop > 0.9 and c.kind in ('crumb', 'flake', 'brick', 'chunk'): continue     # keep the crown under 0.9 m
        keep.append(c)
    K.log('kept', len(keep), 'of', len(allc))
    return keep


def hires(rng, cells):
    pieces = []
    for c in cells:
        if c.kind in ('slab', 'beam'):
            bm = cell_mesh(rng, c, L=0.022, Lflat=0.09, amp=0.016, famp=0.0045, chip=0.013, chipw=0.03)
        elif c.kind == 'wall':
            bm = cell_mesh(rng, c, L=0.025, Lflat=0.09, amp=0.008, famp=0.004, chip=0.012, chipw=0.03, wallmode=True)
        elif c.kind == 'chunk':
            bm = cell_mesh(rng, c, L=max(0.02, c.size / 9), Lflat=0.08, amp=min(0.014, c.size * 0.07), famp=0.004,
                           chip=min(0.01, c.size * 0.05), chipw=0.025)
        elif c.kind == 'brick':
            bm = cell_mesh(rng, c, L=0.02, Lflat=0.07, amp=0.004, famp=0.0025, chip=0.004, chipw=0.012)
        elif c.kind == 'flake':
            bm = cell_mesh(rng, c, L=0.03, Lflat=0.035, amp=0.002, famp=0.0015, chip=0.003, chipw=0.01)
            for v in bm.verts: v.co.z += c.bend * (v.co.x ** 2 + 0.5 * v.co.y ** 2)
        else:
            bm = cell_mesh(rng, c, L=1.0, Lflat=1.0, amp=0, famp=0, chip=0)
        bm.transform(c.M)
        pieces.append((c, bm))
    return pieces


# =============================================================================================== fines
def grid():
    nx, ny = int(round((X1 - X0) / GRES)) + 1, int(round((Y1 - Y0) / GRES)) + 1
    return X0 + np.arange(nx) * GRES, Y0 + np.arange(ny) * GRES


def raster(pieces, sel=None, step=1):
    gx, gy = grid()
    bm_all = bmesh.new()
    for c, bm in pieces:
        if sel and not sel(c): continue
        tmp = bpy.data.meshes.new('tmp'); bm.to_mesh(tmp); bm_all.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    bvh = BVHTree.FromBMesh(bm_all)
    H = np.zeros((len(gy), len(gx)), np.float32)
    for j in range(0, len(gy), step):
        for i in range(0, len(gx), step):
            hit = bvh.ray_cast(Vector((gx[i], gy[j], 3.0)), Vector((0, 0, -1)), 4.0)
            if hit[0] is not None: H[j:j + step, i:i + step] = hit[0].z
    bm_all.free()
    return H


def talus(F, ang=34.0, it=160):
    """Relax a height field to the angle of repose (material slides to lower neighbours, mass conserved)."""
    lim = math.tan(math.radians(ang)) * GRES
    F = F.copy()
    for _ in range(it):
        mv = np.zeros_like(F)
        for ax, sh in ((0, 1), (0, -1), (1, 1), (1, -1)):
            nb = np.roll(F, sh, ax)
            ex = np.clip(F - nb - lim, 0, None) * 0.12
            mv -= ex; mv += np.roll(ex, -sh, ax)
        F = np.maximum(F + mv, 0)
    return F


def tiled(img, tile_m, ppm, shape, rng):
    """A scan tiled at its real scale over an array of `shape` at ppm pixels per metre, randomly offset."""
    n = max(8, int(round(tile_m * ppm)))
    a = np.asarray(Image.fromarray(np.uint8(np.clip(img, 0, 1) * 255)).resize((n, n), Image.LANCZOS), np.float32) / 255
    ry, rx = int(rng.integers(0, n)), int(rng.integers(0, n))
    reps = (shape[0] // n + 2, shape[1] // n + 2) + ((1,) if a.ndim == 3 else ())
    t = np.tile(a, reps)
    return t[ry:ry + shape[0], rx:rx + shape[1]]


def up(a, shape):
    """Resample a grid array to a texture shape (rows top = +y)."""
    lo, hi = float(a.min()), float(a.max())
    im = Image.fromarray(((a[::-1] - lo) / max(hi - lo, 1e-9)).astype(np.float32), 'F').resize((shape[1], shape[0]), Image.BILINEAR)
    return np.asarray(im, np.float32) * (hi - lo) + lo


def make_fines(rng, P, B):
    gx, gy = grid(); XX, YY = np.meshgrid(gx, gy)
    C = core_h(XX, YY, 0.7)
    E = np.clip(P - C, 0, None)
    G = C + gauss(E, 8) * 0.72 + 0.012
    F0 = np.maximum(np.maximum(C * 0.97, G * (P > 0.001) + C * (P <= 0.001)), 0)
    F0 = np.maximum(F0, gauss(F0, 5) * 0.9)
    F = np.maximum(talus(F0), C * 0.97)
    nmask = fnoise(rng, F.shape[1], 2.2, F.shape[0])
    F = np.maximum(F - 0.003 - 0.012 * nmask * (F < 0.04), 0)               # break the toe into lobes
    re = np.sqrt((XX / (DX - 0.07)) ** 2 + (YY / (DY - 0.07)) ** 2)
    F = F * np.clip((1 - re) / 0.12, 0, 1) ** 1.5
    under = (P > F + 0.004).astype(np.float32)
    contact = np.clip(gauss(under, 2.5) * 2.5, 0, 1) * (1 - under)
    gyy, gxx = np.gradient(F, GRES)
    slope = np.hypot(gxx, gyy)
    n1 = fnoise(rng, F.shape[1], 2.0, F.shape[0]); n2 = fnoise(rng, F.shape[1], 2.4, F.shape[0])
    n3 = fnoise(rng, F.shape[1], 1.8, F.shape[0])
    w_coarse = np.clip(np.clip((F - 0.02) / 0.08, 0, 1) * (0.25 + 0.75 * n2) + contact * 0.45, 0, 1)
    w_powder = np.clip(np.clip(1 - F / 0.035, 0, 1) * 0.9 + np.clip(0.35 - slope, 0, 1) * 1.2 * (n1 - 0.35), 0, 1)
    w_brick = np.clip(gauss(B, 4) * 1.6, 0, 1) * np.clip((n3 - 0.35) * 3, 0, 1) * 0.85
    # geometry relief from the same scans with the same weights
    disps = [scan('concrete_debris', 'disp', 512, True), scan('rubble', 'disp', 512, True),
             scan('brick_gravel', 'disp', 512, True), scan('moon_dusted_04', 'disp', 512, True)]
    tiles = [0.9, 1.1, 0.7, 1.6]
    rs = [np.random.default_rng(SEED + 11 + i) for i in range(4)]
    dl = [tiled(d, t, 1 / GRES, F.shape, r) for d, t, r in zip(disps, tiles, rs)]
    dsp = dl[0]
    for d, w in ((dl[1], w_coarse), (dl[2], w_brick), (dl[3], w_powder)): dsp = dsp * (1 - w) + d * w
    amp = 0.022 * np.clip(F / 0.06, 0.1, 1)
    Ff = np.where(F > 0.0012, F + amp * (dsp - 0.5) * (1 - 0.6 * w_powder), 0)
    Ff = np.maximum(Ff, np.where(F > 0.0012, 0.0012, 0))
    # ---- the texture (unique, top-down over the heap)
    Wt = 2048; Ht = int(round(Wt * (Y1 - Y0) / (X1 - X0))); ppm = Wt / (X1 - X0); sh = (Ht, Wt)
    rs = [np.random.default_rng(SEED + 11 + i) for i in range(4)]       # same offsets as the relief
    names = ['concrete_debris', 'rubble', 'brick_gravel', 'moon_dusted_04']
    grades = [dict(sat=0.5, gain=0.92), dict(sat=0.55, gain=0.95), dict(sat=0.45, gain=0.85, lift=0.02),
              dict(sat=0.5, gain=1.12, tint=(1.0, 0.99, 0.96))]
    cols = [tiled(grade(scan(nm, 'diff'), **g), t * 1.0, ppm, sh, r) for nm, g, t, r in zip(names, grades, tiles, rs)]
    rs = [np.random.default_rng(SEED + 11 + i) for i in range(4)]
    nrms = [tiled(scan(nm, 'nor_gl'), t, ppm, sh, r) for nm, t, r in zip(names, tiles, rs)]
    W = [up(w, sh) for w in (w_coarse, w_brick, w_powder)]
    alb = cols[0]; nrm = nrms[0]
    for c_, n_, w in zip(cols[1:], nrms[1:], W):
        alb = alb * (1 - w[..., None]) + c_ * w[..., None]
        nrm = mix_nrm([nrm, n_], [1 - w, w])
    alb = alb * 0.8 + cols[3] * 0.2                                   # everything under a film of the same powder
    # height-field AO (pieces and fines) and contact darkening
    S = np.maximum(Ff, P)
    ao = np.zeros_like(S)
    for ang in np.linspace(0, 2 * math.pi, 8, endpoint=False):
        best = np.zeros_like(S)
        for r in (2, 4, 7, 12):
            dx, dy = int(round(math.cos(ang) * r)), int(round(math.sin(ang) * r))
            nb = np.roll(np.roll(S, dy, 0), dx, 1)
            best = np.maximum(best, (nb - S) / (r * GRES))
        ao += 1 - best / np.sqrt(1 + best ** 2)
    ao /= 8
    aot = up(np.clip(ao, 0, 1), sh) ** 1.4
    alb = alb * (0.62 + 0.38 * aot[..., None])
    alb = np.clip(alb, 0.03, 0.92)
    save(alb, 'fines.jpg', 87)
    Image.fromarray(np.uint8(np.clip(nrm, 0, 1) * 255 + 0.5)).resize((1024, Ht // 2), Image.LANCZOS).save(os.path.join(TEX, 'fines_n.jpg'), quality=86)
    # ---- the dust decal: thin powder and grit spreading past the heap
    Wd = 1024; Hd = int(round(Wd * DY / DX)); ppd = Wd / (2 * DX); shd = (Hd, Wd)
    i0, i1 = int(round((-DX - X0) / GRES)), int(round((DX - X0) / GRES)) + 1
    j0, j1 = int(round((-DY - Y0) / GRES)), int(round((DY - Y0) / GRES)) + 1
    cover = (Ff > 0.0012).astype(np.float32)[j0:j1, i0:i1]
    spread = np.clip(gauss(cover, 7) * 1.8, 0, 1)
    far = np.clip(gauss(cover, 16) * 2.0, 0, 1)
    nd = fnoise(rng, spread.shape[1], 1.6, spread.shape[0]); nd2 = fnoise(rng, spread.shape[1], 1.0, spread.shape[0])
    a_grid = np.clip(spread * 1.1 + (nd - 0.5) * 0.8 + (nd2 - 0.5) * 0.5 * (1 - cover), 0, 1)
    A = up(a_grid, shd)
    rr = np.random.default_rng(SEED + 5)
    dcol = tiled(grade(scan('moon_dusted_04', 'diff'), sat=0.5, gain=1.12, tint=(1.0, 0.99, 0.96)), 1.6, ppd, shd, rr)
    grit = tiled(grade(scan('rubble', 'diff'), sat=0.5, gain=0.95), 1.1, ppd, shd, rr)
    gl = lum(tiled(scan('rubble', 'diff'), 1.1, ppd, shd, np.random.default_rng(SEED + 5)))
    nf = up(fnoise(rng, spread.shape[1], 1.2, spread.shape[0]), shd)
    speck = ((gl - gauss(gl, 3)) > 0.07).astype(np.float32) * (up(far, shd) * nf > 0.22)
    alpha = np.maximum(np.clip((A - 0.48) * 6 + 0.45, 0, 1) * (A > 0.3), speck)
    col = dcol * (1 - speck[..., None]) + grit * speck[..., None]
    col = col * (0.75 + 0.25 * np.clip(up(far, shd), 0, 1)[..., None])
    save(np.dstack([col, alpha]), 'dust.png')
    save(tiled(scan('moon_dusted_04', 'nor_gl'), 1.6, ppd, shd, np.random.default_rng(SEED + 5)), 'dust_n.jpg', 80)
    return Ff, w_powder


def sampler(H):
    gx, gy = grid()
    def f(x, y):
        fx = (x - X0) / GRES; fy = (y - Y0) / GRES
        i = int(min(max(fx, 0), len(gx) - 2)); j = int(min(max(fy, 0), len(gy) - 2))
        tx = min(max(fx - i, 0), 1); ty = min(max(fy - j, 0), 1)
        return float(H[j, i] * (1 - tx) * (1 - ty) + H[j, i + 1] * tx * (1 - ty) + H[j + 1, i] * (1 - tx) * ty + H[j + 1, i + 1] * tx * ty)
    return f


def fines_mesh(Ff, P, step=0.017):
    f = sampler(Ff); fp = sampler(P)
    xs = np.arange(-DX + 0.04, DX - 0.04 + 1e-6, step); ys = np.arange(-DY + 0.04, DY - 0.04 + 1e-6, step)
    nx = len(xs)
    Z = np.array([[f(x, y) for x in xs] for y in ys]); PP = np.array([[fp(x, y) for x in xs] for y in ys])
    hid = (PP > Z + 0.05)
    hid2 = hid.copy()                                          # keep a band of 4 cm under the edge of every piece
    for _ in range(3):
        hid2 = hid2 & np.roll(hid2, 1, 0) & np.roll(hid2, -1, 0) & np.roll(hid2, 1, 1) & np.roll(hid2, -1, 1)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    vid = {}
    def V(j, i):
        if (j, i) not in vid:
            z = Z[j, i] if Z[j, i] > 0.0012 else 0.0008
            vid[(j, i)] = bm.verts.new((xs[i], ys[j], z))
        return vid[(j, i)]
    for j in range(len(ys) - 1):
        for i in range(nx - 1):
            q = Z[j:j + 2, i:i + 2]
            if q.max() <= 0.0012: continue
            vs = [V(j, i), V(j, i + 1), V(j + 1, i + 1), V(j + 1, i)]
            if abs(Z[j, i] - Z[j + 1, i + 1]) < abs(Z[j, i + 1] - Z[j + 1, i]):
                tris = ((vs[0], vs[1], vs[2]), (vs[0], vs[2], vs[3]))
            else:
                tris = ((vs[0], vs[1], vs[3]), (vs[1], vs[2], vs[3]))
            for t in tris:
                fc = bm.faces.new(t); fc.material_index = MI['fines']; fc.smooth = True
                for lp in fc.loops:
                    co = lp.vert.co; lp[uvl].uv = ((co.x - X0) / (X1 - X0), (co.y - Y0) / (Y1 - Y0))
    return bm


def decal_bm():
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    vs = [bm.verts.new((x, y, 0.0015)) for x, y in ((-DX, -DY), (DX, -DY), (DX, DY), (-DX, DY))]
    f = bm.faces.new(vs); f.material_index = MI['dust']
    for lp, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): lp[uvl].uv = uv
    return bm


# =============================================================================================== build
def build():
    global FRACD, BIGD
    FRACD = np.load('/tmp/rl_fracdisp.npy'); BIGD = np.load('/tmp/rl_bigdisp.npy')
    rng = np.random.default_rng(SEED)
    K.start(); setup_materials()
    cells = drop_pieces(rng)
    pieces = hires(np.random.default_rng(SEED + 2), cells)
    top = max(max(v.co.z for v in bm.verts) for c, bm in pieces)
    K.log('pieces', len(pieces), 'top', round(top, 3))
    P = raster(pieces)
    B = raster(pieces, lambda c: c.kind in ('brick', 'wall') or (c.kind == 'crumb' and c.mats[0] == 'brickx'), step=2)
    B = (B >= P - 0.01) & (B > 0)
    Ff, w_powder = make_fines(rng, P, B.astype(np.float32))
    setup_heap_materials()
    surf_f = sampler(Ff); surf_s = sampler(np.maximum(Ff, P))
    # rebar out of the breaks
    bars = []
    for c, bm in pieces:
        R3 = c.M.to_3x3(); big = getattr(c, 'kind', '') == 'beam'
        for st, d, L in c.rebar:
            r = 0.007 if big else 0.0052
            if (R3 @ Vector(d)).z > 0.35: L = min(L, 0.07)
            pts = bent_bar(rng, c.M @ Vector(st), R3 @ Vector(d), L, surf_f, r)
            bars.append(tube_bm(pts, r, 7))
    # two loose bars and a length of conduit lying over the heap
    for k, (x, y, th, L, r, mat) in enumerate(((-0.6, -0.4, 0.35, 0.8, 0.0055, 'rust'), (0.25, 0.5, -0.25, 0.7, 0.0055, 'rust'),
                                                (0.45, -0.45, 2.6, 0.85, 0.010, 'rust'))):
        n = int(L / 0.02); xy = []; ang = th; p = np.array([x, y]) - L / 2 * np.array([math.cos(th), math.sin(th)])
        kinks = set(rng.choice(np.arange(8, n - 8), 2, replace=False))
        for i in range(n):
            if i in kinks: ang += rng.uniform(-0.5, 0.5)
            ang += 0.006 if k == 2 else 0.0
            p = p + 0.02 * np.array([math.cos(ang), math.sin(ang)]); xy.append(p.copy())
        z = rest_path(xy, surf_s, r, win=14)
        bars.append(tube_bm([(a, b, zz) for (a, b), zz in zip(xy, z)], r, 7 if k < 2 else 9, mat))
    # a twisted corner of a steel window frame (T section 35 x 35 x 4 mm), painted grey-green
    prof = [(-0.0175, 0.0), (0.0175, 0.0), (0.0175, 0.004), (0.002, 0.004), (0.002, 0.035), (-0.002, 0.035),
            (-0.002, 0.004), (-0.0175, 0.004)]
    pts = []; p = np.array([-0.45, -0.52]); ang = 0.35
    for i in range(36):
        if i == 22: ang += math.pi / 2 * 0.82                    # the frame corner, sprung open
        ang += 0.012 if i < 14 else (0.04 if i < 22 else -0.01)
        p = p + 0.02 * np.array([math.cos(ang), math.sin(ang)]); pts.append(p.copy())
    h = np.array([surf_s(a, b) for a, b in pts]) + 0.003
    z = np.zeros(len(pts))
    for i0, i1 in ((0, 23), (22, len(pts))):                     # two stiff straight legs either side of the corner
        t = np.arange(i1 - i0, dtype=float); hh = h[i0:i1]
        bb, aa = np.polyfit(t, hh, 1); line = aa + bb * t
        z[i0:i1] = line + max(0.0, float((hh - line).max()))
    roll = [0.25] * len(pts)
    frame = profile_bm([(a, b, zz) for (a, b), zz in zip(pts, z)], prof, 'paint', roll=roll)
    # objects; dust on up-facing faces and at the fines line
    obs = []
    o3 = Vector((3.1, 7.7, 1.3))
    for c, bm in pieces:
        for f in bm.faces:
            if f.material_index not in DUSTV: continue
            cc = f.calc_center_median()
            th = 0.45 + 0.3 * noise.noise(cc * 6 + o3)
            near = cc.z < surf_f(cc.x, cc.y) + 0.018 + 0.012 * noise.noise(cc * 14 + o3)
            if f.normal.z > th or near: f.material_index = DUSTV[f.material_index]
    pob = [to_object(bm, 'p%d' % i, angle=72 if c.kind != 'crumb' else 25) for i, (c, bm) in enumerate(pieces)]
    bob = [to_object(bm, 'bar%d' % i, angle=80) for i, bm in enumerate(bars)] + [to_object(frame, 'frame', angle=60)]
    pieces_ob = join(pob, 'pieces'); bars_ob = join(bob, 'steel')
    fines = to_object(fines_mesh(Ff, P), 'fines', angle=89)
    decal = to_object(decal_bm(), 'dust', angle=89, smooth=False)
    # AO from the pieces on each other and from the fines, into the vertex colours (fines carry theirs in the texture)
    bpy.ops.mesh.primitive_plane_add(size=8); floor = bpy.context.active_object
    decal.hide_render = True
    K.bake_ao([pieces_ob, bars_ob], samples=24, distance=0.22, strength=0.75)
    bpy.data.objects.remove(floor); decal.hide_render = False
    for o in (fines, decal):
        cl = o.data.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        cl.data.foreach_set('color', [1.0] * (4 * len(o.data.loops)))
    size = K.finish(NAME, [fines, pieces_ob, bars_ob, decal])
    K.log('glb MB', round(os.path.getsize(os.path.join(K.OUT, NAME + '.glb')) / 1e6, 2))
    return size


def join(obs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.join(); ob = bpy.context.active_object; ob.name = name
    return ob


# =============================================================================================== review
def render_views(views=('three', 'close'), spp=64, res=(1000, 750)):
    """Cycles pictures of the exported .glb, lit like a dim flat with daylight from a blown-out window on the left.
    Vertex colours go through a 2.2 power, as the engine multiplies the sRGB texel by the stored value."""
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        nt = m.node_tree
        for l in list(nt.links):
            if l.from_node.type in ('VERTEX_COLOR', 'COLOR_ATTRIBUTE') or 'Color Attribute' in l.from_node.name:
                g = nt.nodes.new('ShaderNodeGamma'); g.inputs['Gamma'].default_value = 2.2
                nt.links.new(l.from_socket, g.inputs['Color']); nt.links.new(g.outputs['Color'], l.to_socket)
    sc = bpy.context.scene
    sc.cycles.samples = spp; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('sky'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.5, 0.52, 0.55, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.12
    # floor (terrazzo scan, dusty) and a back wall (pale green plaster scan)
    def tex_plane(size, loc, rotv, img, tile):
        bpy.ops.mesh.primitive_plane_add(size=size, location=loc, rotation=rotv); o = bpy.context.active_object
        m = bpy.data.materials.new('env'); m.use_nodes = True; nt = m.node_tree
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(TEX, img))
        tc = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping')
        mp.inputs['Scale'].default_value = (size / tile, size / tile, 1)
        nt.links.new(tc.outputs['UV'], mp.inputs['Vector']); nt.links.new(mp.outputs['Vector'], t.inputs['Vector'])
        bs = nt.nodes['Principled BSDF']; nt.links.new(t.outputs['Color'], bs.inputs['Base Color'])
        bs.inputs['Roughness'].default_value = 0.9
        o.data.materials.append(m)
    tex_plane(9, (0, 0, -0.001), (0, 0, 0), 'terr_d.jpg', 2.7)
    tex_plane(9, (0, 1.6, 2.0), (math.radians(90), 0, 0), 'green.jpg', 1.3)
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.6; ld.energy = 900
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-3.0, -1.2, 1.7); lo.rotation_euler = (Vector((0.2, 0, 0.3)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    ld2 = bpy.data.lights.new('bounce', 'AREA'); ld2.size = 3; ld2.energy = 90
    lo2 = bpy.data.objects.new('bounce', ld2); sc.collection.objects.link(lo2)
    lo2.location = (1.5, -3.0, 2.2); lo2.rotation_euler = (Vector((0, 0, 0.3)) - lo2.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    out = []
    for v in views:
        if v == 'three': loc, tgt, lens = (1.9, -3.0, 1.75), (0.0, 0.0, 0.3), 40
        elif v == 'front': loc, tgt, lens = (0.0, -3.4, 1.1), (0.0, 0.0, 0.32), 40
        elif v == 'close': loc, tgt, lens = (-0.55, -1.45, 0.75), (-0.15, -0.2, 0.25), 32
        else: loc, tgt, lens = (-2.6, 1.9, 1.5), (0, 0, 0.3), 40
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        p = '/tmp/rl_%s.png' % v
        sc.render.filepath = p; bpy.ops.render.render(write_still=True); out.append(p)
    return out


def review(shots):
    W, H = 2000, 1500
    sheet = Image.new('RGB', (W, H), (22, 22, 22)); dr = ImageDraw.Draw(sheet)
    a = Image.open(shots[0]).convert('RGB').resize((1000, 750)); sheet.paste(a, (0, 0))
    b = Image.open(shots[1]).convert('RGB').resize((1000, 750)); sheet.paste(b, (0, 750))
    dr.text((8, 6), 'furn_war_rubble_large (Cycles, exported .glb, vertex colours as the engine applies them)', fill=(240, 240, 240))
    dr.text((8, 756), 'close: slab fracture, rebar, terrazzo + cream soffit, bricks, fines', fill=(240, 240, 240))
    sw = [('gravel_concrete', 'diff', 'gravel_concrete (fracture faces)'), ('concrete_debris', 'diff', 'concrete_debris (fracture, fines)'),
          ('terrazzo_tiles', 'diff', 'terrazzo_tiles (floor finish, regraded)'), ('peeling_painted_wall', 'diff', 'peeling_painted_wall (soffit, -> cream)'),
          ('blue_plaster_weathered', 'diff', 'blue_plaster_weathered (wall, -> pale green)'), ('yellow_brick', 'diff', 'yellow_brick (bricks, wall)'),
          ('rubble', 'diff', 'rubble (fines)'), ('moon_dusted_04', 'diff', 'moon_dusted_04 (dust)'), ('brick_gravel', 'diff', 'brick_gravel (brick grit)'),
          ('rust_coarse_01', 'diff', 'rust_coarse_01 (rebar)'), ('rusty_painted_metal', 'diff', 'rusty_painted_metal (frame, regraded)'),
          ('broken_wall', 'disp', 'broken_wall disp (fracture relief)')]
    cw = 250
    for i, (asset, kind, label) in enumerate(sw):
        im = Image.open(os.path.join(CC0, asset, '2k', f'{asset}_{kind}_2k.jpg')).convert('RGB')
        im = im.crop((0, 0, 1024, 1024)).resize((cw - 6, cw - 6))
        x = 1000 + (i % 4) * cw + 3; y = (i // 4) * (cw + 18) + 3
        sheet.paste(im, (x, y)); dr.text((x + 2, y + cw - 4), label, fill=(230, 230, 230))
    refs = ['rubble', 'concrete_debris', 'gravel_concrete', 'yellow_brick']
    y0 = 3 * (cw + 18) + 10
    for i, asset in enumerate(refs):
        p = os.path.join(CC0, asset, 'preview.png')
        if not os.path.exists(p): continue
        im = Image.open(p).convert('RGB'); im.thumbnail((cw - 6, cw - 6))
        x = 1000 + i * cw + 3; sheet.paste(im, (x, y0)); dr.text((x + 2, y0 + im.size[1] + 2), asset + ' ref', fill=(230, 230, 230))
    # a texture crop of the exported fines composite
    im = Image.open(os.path.join(TEX, 'fines.jpg')).convert('RGB')
    im = im.crop((700, 400, 1340, 880)).resize((480, 360))
    sheet.paste(im, (1003, y0 + 270)); dr.text((1005, y0 + 635), 'fines.jpg crop (composite of the scans above, exported)', fill=(230, 230, 230))
    im = Image.open(os.path.join(TEX, 'dust.png')).convert('RGBA')
    bg = Image.new('RGBA', im.size, (90, 85, 80, 255)); bg.alpha_composite(im)
    bg = bg.convert('RGB').crop((0, 0, 700, 520)).resize((480, 357))
    sheet.paste(bg, (1500, y0 + 270)); dr.text((1502, y0 + 635), 'dust.png decal corner (alpha over grey)', fill=(230, 230, 230))
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    sheet.save(REVIEW, quality=90)
    K.log('review', REVIEW)


if __name__ == '__main__':
    if os.environ.get('RL_REVIEW'):
        review(render_views(spp=int(os.environ.get('RL_SPP', '64'))))
        sys.exit(0)
    if os.environ.get('RL_TEX') or not os.path.exists(os.path.join(TEX, 'frac.jpg')) or not os.path.exists('/tmp/rl_fracdisp.npy'):
        make_textures()
    build()
    if not os.environ.get('RL_NOREVIEW'):
        review(render_views(spp=int(os.environ.get('RL_SPP', '64'))))
