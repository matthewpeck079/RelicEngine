# furn_war_sandbags: a hasty sandbag wall piled in front of a shop window, about 2.0 m long, 0.6 m deep, 1.0 m high.
#
# Round 2 rebuild (STYLE.md "Round 2"). Every bag is the same kind of sack: faded jute hessian (Poly Haven scan
# hessian_230, the fill showing through its open weave from the gravelly_sand scan), some of it caked with dried mud
# (brown_mud_dry), and two newer replacement sacks of the closer hessian_380 weave (also the neck twine). Each sack is
# a flat two-layer cloth (sewn end, then a gathered and tied neck or a loose flap) filled by Blender's cloth pressure
# with a hydrostatic sand weight and dropped on the floor, so it slumps into its own pillow; then the wall is laid
# course by course on a height grid: each pillow's underside is conformed to the course below (bridging the hollows,
# sagging into them, ears drooping over edges), the bags below are flattened where it bears on them, and neighbours
# in a course are squeezed flat against each other. Courses alternate stretchers (two rows) and headers, the wall
# narrowing a little as it rises. The weave's scale, rotation and offset differ per bag. One bottom bag at the front
# is torn and half empty, its sand spilt in a heap. Dirt follows the shape (vertex colours): Cycles AO, per-bag tone,
# warmer jute where no dust settles, damp dirt wicking up from the floor, grime in the creases, street splash; a
# dust/damp-dirt/spilt-sand decal round the base driven by where the bags actually touch the floor.
#
# Run:      /home/claude/bvenv/bin/python Art/hq/build_sandbags.py             (simulates, caches, builds the .glb)
# Previews: SB_PREVIEW=1 [SB_VIEWS=front,three,side,close SB_SPP=64] /home/claude/bvenv/bin/python Art/hq/build_sandbags.py
# The cloth simulation is cached in SB_CACHE (default /tmp/sandbags_sim_v4.npz); SB_RESIM=1 forces it again.
import os, sys, math, random, json, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import numpy as np
from PIL import Image, ImageFilter
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

NAME = 'furn_war_sandbags'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'sandbags')
CC0 = '/home/claude/cc0/assets'
CACHE = os.environ.get('SB_CACHE', '/tmp/sandbags_sim_v4.npz')
NX, NY = 30, 15                 # cloth grid of one sack layer (along, across)
FRAMES = 60
COURSES = 8
JUTE_TILE = 0.28                # metres per repeat of the hessian_230 scan (about 3.3 mm thread pitch)
FINE_TILE = 0.20                # hessian_380 (replacement sacks)
TORN = (0, 0, 2)                # (course, row, index in row) of the torn bag
REPL = {(2, 1, 1), (5, 0, 2)}   # newer replacement sacks (hessian_380)


# ================================================================ the sacks
def sack(spec):
    """Two-layer cloth sack in its own frame: x along the sack from the sewn end (x = 0) to the open end (x = L),
    y across, z through. Returns verts, faces, face layer (0 top, 1 bottom), flat (x, y) per vertex, the pressure and
    shrink weights per vertex."""
    L, W, body, kind, h0 = spec['L'], spec['W'], spec['body'], spec['kind'], spec['h0']
    V, flat, pw, sw = [], [], [], []
    top, bot = {}, {}
    neck = body + 0.03
    for j in range(NY + 1):
        for i in range(NX + 1):
            x = L * i / NX; y = W * (j / NY - 0.5)
            edge = i in (0, NX) or j in (0, NY)
            ux = x / body
            f = math.sin(math.pi * ux) ** 0.35 if 0 < ux < 1 else 0.0
            f *= math.sin(math.pi * j / NY) ** 0.5
            z = 0.5 * h0 * f + 0.002
            yy = y
            if kind == 'tied' and x > body:     # pre-gather the neck and the ear a little
                t = min(1.0, (x - body) / 0.05)
                yy = y * (1 - 0.55 * t)
            p = 1.0 if x <= body + 1e-6 else 0.0
            s = max(0.0, 1.0 - abs(x - neck) / 0.035) if kind == 'tied' else 0.0
            vt = len(V); V.append((x, yy, 0.0 if edge else z)); flat.append((x, y)); pw.append(p); sw.append(s)
            top[i, j] = vt
            if edge:
                bot[i, j] = vt
            else:
                bot[i, j] = len(V); V.append((x, yy, -z)); flat.append((x, y)); pw.append(p); sw.append(s)
    F, lay = [], []
    for j in range(NY):
        for i in range(NX):
            F.append((top[i, j], top[i + 1, j], top[i + 1, j + 1], top[i, j + 1])); lay.append(0)
            F.append((bot[i, j + 1], bot[i + 1, j + 1], bot[i + 1, j], bot[i, j])); lay.append(1)
    return np.array(V), F, lay, np.array(flat), np.array(pw), np.array(sw)


def layout():
    """The wall's bags in laying order: a list of specs (course, row, index, sack sizes, pose, kind, fill)."""
    r = random.Random(4217)
    bags = []
    for k in range(COURSES):
        header = k % 2 == 1
        load = 1.0 - k / (COURSES - 1)          # lower courses carry more weight: flatter, wider
        if not header:
            for row in (0, 1):
                y0 = (-0.15 + 0.01 * k) if row == 0 else (0.15 - 0.008 * k)
                n = 4
                xs = [-0.67, -0.225, 0.225, 0.67]
                off = r.uniform(-0.04, 0.04) + (0.08 if (row + k // 2) % 2 else -0.06)
                ltr = (k // 2 + row) % 2 == 0       # laying direction along the row
                order = list(range(n)) if ltr else list(range(n))[::-1]
                for idx in order:
                    xc = xs[idx] + off * (0.5 if idx in (0, n - 1) else 1.0)
                    last = idx == order[-1]
                    first = idx == order[0]
                    d = 1.0 if ltr else -1.0           # open end points along the laying direction
                    kind = 'tied' if last else 'flap'
                    W = r.uniform(0.37, 0.42); body = r.uniform(0.50, 0.56)
                    L = body + (r.uniform(0.10, 0.14) if kind == 'tied' else r.uniform(0.12, 0.18))
                    if first and r.random() < 0.6: d = -d; kind = 'tied'   # sewn end inwards, neck at the wall end
                    bags.append(dict(k=k, row=row, idx=idx, header=False, L=L, W=W, body=body, kind=kind,
                                     h0=r.uniform(0.10, 0.12), cx=xc + r.uniform(-0.025, 0.025), cy=y0 + r.uniform(-0.02, 0.02),
                                     yaw=(0.0 if d > 0 else 180.0) + r.uniform(-6, 6), load=load,
                                     seed=r.randrange(1 << 30)))
        else:
            n = 7
            ltr = (k // 2) % 2 == 0
            order = list(range(n)) if ltr else list(range(n))[::-1]
            sp = r.uniform(0.245, 0.26)
            for idx in order:
                xc = (idx - 3) * sp + r.uniform(-0.025, 0.025) * (1.6 if k == COURSES - 1 else 1)
                W = r.uniform(0.37, 0.41); body = r.uniform(0.47, 0.53)
                kind = 'tied' if r.random() < 0.3 else 'flap'
                L = body + (r.uniform(0.09, 0.12) if kind == 'tied' else r.uniform(0.10, 0.15))
                flip = r.random() < 0.25                # a few laid the other way round
                bags.append(dict(k=k, row=0, idx=idx, header=True, L=L, W=W, body=body, kind=kind,
                                 h0=r.uniform(0.10, 0.12), cx=xc, cy=r.uniform(-0.03, 0.03),
                                 yaw=(90 if not flip else -90) + r.uniform(-6, 6) * (2 if k == COURSES - 1 else 1), load=load,
                                 seed=r.randrange(1 << 30)))
    for b in bags:
        b['torn'] = (b['k'], b['row'], b['idx']) == TORN
        b['repl'] = (b['k'], b['row'], b['idx']) in REPL
        rr = random.Random(b['seed'])
        b['U'] = (13.0 + 4.0 * (1 - b['load'])) * rr.uniform(0.85, 1.15)
        b['fill'] = rr.uniform(0.86, 1.0)
        if b['torn']:
            b['U'] *= 0.5; b['fill'] = 0.55; b['kind'] = 'flap'
        b['bend'] = rr.uniform(0.08, 0.3)
        b['squash'] = 0.9 + 0.1 * (1 - b['load']) ** 0.7     # weight of the courses above
    return bags


def place_matrix(b):
    """Sack frame -> world: the filled body centred on (cx, cy), the sack's x along the yaw direction."""
    a = math.radians(b['yaw'])
    return (Matrix.Translation((b['cx'], b['cy'], 0)) @ Matrix.Rotation(a, 4, 'Z') @
            Matrix.Translation((-b['body'] / 2, 0, 0)))


def simulate(bags):
    """Each sack filled by cloth pressure (with a hydrostatic sand weight) and dropped on the floor on its own, so it
    slumps into its own pillow: flat contact patch, bulging sides, ears and neck or flap lying where they fell."""
    K.start()
    sc = bpy.context.scene
    sc.frame_start = 1; sc.frame_end = FRAMES
    bpy.ops.mesh.primitive_plane_add(size=4)
    fl = bpy.context.active_object; fl.name = 'floor'; fl.modifiers.new('col', 'COLLISION')
    fl.collision.cloth_friction = 12; fl.collision.thickness_outer = 0.002
    coll = bpy.data.collections.new('floor'); sc.collection.children.link(coll); coll.objects.link(fl)
    out = []
    t0 = time.time()
    for n, b in enumerate(bags):
        V, F, lay, flat, pw, sw = sack(b)
        V = V.copy(); V[:, 2] += 0.5 * b['h0'] + 0.02
        me = bpy.data.meshes.new('sack'); me.from_pydata([tuple(v) for v in V], [], F); me.update()
        ob = bpy.data.objects.new('sack', me); sc.collection.objects.link(ob)
        gp = ob.vertex_groups.new(name='pressure'); gs = ob.vertex_groups.new(name='shrink')
        for i, (p, s_) in enumerate(zip(pw, sw)):
            if p > 0: gp.add([i], float(p), 'REPLACE')
            if s_ > 0: gs.add([i], float(s_), 'REPLACE')
        cl = ob.modifiers.new('cloth', 'CLOTH'); st = cl.settings
        st.quality = 8; st.mass = 0.3; st.air_damping = 2.0
        st.tension_stiffness = 70; st.compression_stiffness = 6; st.shear_stiffness = 12
        st.bending_stiffness = b['bend']
        st.use_pressure = True; st.uniform_pressure_force = b['U']; st.use_pressure_volume = True
        st.target_volume = b['fill'] * 0.25 * b['body'] * b['W'] ** 2
        st.pressure_factor = 1.0; st.fluid_density = 1.15; st.vertex_group_pressure = 'pressure'
        if b['kind'] == 'tied':
            st.vertex_group_shrink = 'shrink'; st.shrink_min = 0.0; st.shrink_max = 0.72
        cs = cl.collision_settings
        cs.distance_min = 0.0035; cs.collision_quality = 3; cs.friction = 10; cs.collection = coll
        cs.use_self_collision = True; cs.self_distance_min = 0.003
        cl.point_cache.frame_start = 1; cl.point_cache.frame_end = FRAMES
        for f in range(1, FRAMES + 1): sc.frame_set(f)
        dg = bpy.context.evaluated_depsgraph_get()
        eo = ob.evaluated_get(dg); em = eo.to_mesh()
        P = np.array([tuple(v.co) for v in em.vertices])
        eo.to_mesh_clear()
        bpy.data.objects.remove(ob)
        if not np.isfinite(P).all() or np.ptp(P, 0).max() > 1.0:
            raise RuntimeError('bag %d exploded' % n)
        P[:, 2] -= P[:, 2].min()
        out.append(P)
        K.log('sim %d/%d course %d row %d idx %d %s: height %.3f  (%.0fs)' % (
            n + 1, len(bags), b['k'], b['row'], b['idx'], b['kind'], P[:, 2].max(), time.time() - t0))
        sc.frame_set(1)
    return out


def sim_cached(bags):
    """The settled sack shapes (own frame, resting on z = 0), from the cache when the sacks match."""
    keys = ('L', 'W', 'body', 'kind', 'h0', 'U', 'fill', 'bend')
    key = json.dumps([[b[k] for k in keys] for b in bags] + [NX, NY, FRAMES])
    if os.path.exists(CACHE) and not os.environ.get('SB_RESIM'):
        d = np.load(CACHE, allow_pickle=False)
        if str(d['key']) == key:
            K.log('simulation from cache', CACHE)
            return [d['p%d' % i] for i in range(len(bags))]
    Ps = simulate(bags)
    np.savez(CACHE, key=np.array(key), **{'p%d' % i: p for i, p in enumerate(Ps)})
    return Ps


# ================================================================ laying the wall (conform each pillow to the course below)
GX0, GY0, GC = -1.5, -0.8, 0.01            # height grid origin and cell (m)
GW, GH = 300, 160


def gblur(a, sig):
    """Separable Gaussian blur of a grid (sigma in metres)."""
    s = sig / GC; r = int(3 * s) + 1
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / s) ** 2); k /= k.sum()
    a = np.apply_along_axis(lambda v: np.convolve(np.pad(v, r, mode='edge'), k, 'valid'), 0, a)
    return np.apply_along_axis(lambda v: np.convolve(np.pad(v, r, mode='edge'), k, 'valid'), 1, a)


def gsample(G, xy):
    u = (xy[:, 0] - GX0) / GC; v = (xy[:, 1] - GY0) / GC
    u = np.clip(u, 0, GW - 1.001); v = np.clip(v, 0, GH - 1.001)
    i = u.astype(int); j = v.astype(int); fu = u - i; fv = v - j
    return (G[j, i] * (1 - fu) * (1 - fv) + G[j, i + 1] * fu * (1 - fv) + G[j + 1, i] * (1 - fu) * fv +
            G[j + 1, i + 1] * fu * fv)


def quad_points(P, F, n=4):
    """Points spread over every face (bilinear in each quad) for rasterising onto the grid."""
    Fa = np.array(F)
    A, B, C, D = P[Fa[:, 0]], P[Fa[:, 1]], P[Fa[:, 2]], P[Fa[:, 3]]
    out = []
    for s in np.linspace(0, 1, n):
        for t in np.linspace(0, 1, n):
            out.append(A * (1 - s) * (1 - t) + B * s * (1 - t) + C * s * t + D * (1 - s) * t)
    return np.concatenate(out)


def raster(G, pts, mode):
    i = np.clip(((pts[:, 0] - GX0) / GC).astype(int), 0, GW - 1)
    j = np.clip(((pts[:, 1] - GY0) / GC).astype(int), 0, GH - 1)
    if mode == 'max': np.maximum.at(G, (j, i), pts[:, 2])
    else: np.add.at(G, (j, i), 1.0)


def softclip(z, top, w):
    """z pushed below top with a soft knee of width w (sand flattening under a load)."""
    over = z - (top - w)
    return np.where(over > 0, top - w + w * np.tanh(over / w), z)


def lay_wall(bags, Ps):
    """World positions of every bag: each settled pillow is turned and moved into place, its underside conformed to
    the course below (bridging the hollows, sagging into them), the bags below flattened where it bears on them, and
    neighbours in a course squeezed flat against each other."""
    H = np.zeros((GH, GW))
    W = []                                         # world positions so far
    hh = []                                        # own height of each vertex above its contact patch
    info = []
    for n, (b, P0) in enumerate(zip(bags, Ps)):
        V, F, lay, flat, pw, sw = sack(b)
        # the sack may have slid or turned a little as it fell: put its body back where it was meant to lie
        P0 = P0.copy()
        bw = pw > 0
        Q = P0[bw, :2] - P0[bw, :2].mean(0); Qf = flat[bw] - flat[bw].mean(0)
        U_, _, Vt = np.linalg.svd(Qf.T @ Q)
        R = (U_ @ Vt).T                            # best rotation flat -> settled (2x2)
        if np.linalg.det(R) < 0: R[:, 1] *= -1
        P0[:, :2] = (P0[:, :2] - P0[bw, :2].mean(0)) @ R + flat[bw].mean(0)
        M = np.array(place_matrix(b))
        h = P0[:, 2].copy()
        xy = (np.c_[P0[:, :2], np.zeros(len(P0)), np.ones(len(P0))] @ M.T)[:, :2]
        if n == 0 or bags[n - 1]['k'] != b['k']:
            Hc = H.copy()                          # support: the courses below only
            S1 = gblur(Hc, 0.012)
        Sr = gsample(Hc, xy); s1 = gsample(S1, xy)
        # a filled sack is not a cloth draped over what is below: its underside takes the shape of the support (the
        # sand runs into the hollows and gaps, nothing is left bridging), while its top stays a flattish pillow on
        # the plane the sack as a whole rests on
        hb = h[bw]
        hmax = max(np.percentile(hb, 98) if len(hb) else h.max(), 1e-3)
        t = np.clip(h / hmax, 0, 1)
        base0 = np.maximum(s1, Sr - 0.018)
        body = (h > 0.35 * hmax) & bw
        lo = bw & (t < 0.3)                         # underside of the filled body: where it rests
        if lo.sum() > 10:
            A_ = np.c_[xy[lo], np.ones(lo.sum())]
            zz = base0[lo]
            wt = np.ones(lo.sum())
            for _ in range(3):                      # robust plane: the high points carry it, holes don't drag it down
                cf = np.linalg.lstsq(A_ * wt[:, None], zz * wt, rcond=None)[0]
                r_ = zz - A_ @ cf
                wt = np.where(r_ < 0, 0.35, 1.0)
            cf[:2] = np.clip(cf[:2], -0.12, 0.12)   # a sack lies nearly level
            plane = np.c_[xy, np.ones(len(xy))] @ cf
            plane += np.percentile(base0[lo] - np.c_[xy[lo], np.ones(lo.sum())] @ cf, 60)
        else:
            plane = np.full(len(xy), np.median(base0))
        droop = np.where(bw, 0.03, 0.07)            # the body hardly overhangs; an ear or flap over an edge droops
        under = np.maximum(base0, plane - droop)
        under = np.minimum(under, plane + 0.025)    # a hump below pushes into the sack (the sack below flattens too)
        cap = hmax * (0.8 if b['k'] == COURSES - 1 else 0.88)
        hf = softclip(h * b['squash'], cap, 0.035)   # the crown pressed flat (by the courses above, or patted down)
        w = sstep(0.12, 0.65, t) * bw
        z = (under + h * b['squash']) * (1 - w) + np.maximum(plane + hf, under + h * 0.35) * w
        Pw = np.c_[xy, z]
        # the bags below flatten where this one's body bears on them
        mask = np.zeros((GH, GW)); raster(mask, quad_points(np.c_[xy, z], F)[::3] if False else np.c_[xy[body], z[body]], 'add')
        mask = np.clip(gblur((mask > 0).astype(float), 0.02) * 1.6 - 0.3, 0, 1)
        G0 = np.maximum(S1, Hc - 0.018)
        for m_, Wm in enumerate(W):
            if bags[m_]['k'] >= b['k']: continue
            mk = gsample(mask, Wm[:, :2])
            if mk.max() <= 0: continue
            top = gsample(G0, Wm[:, :2]) + 0.004
            Wm[:, 2] = Wm[:, 2] * (1 - mk) + softclip(Wm[:, 2], top, 0.012) * mk
        W.append(Pw); hh.append(h); info.append((F, body))
        if n == len(bags) - 1 or bags[n + 1]['k'] != b['k']:
            # course done: neighbours squeezed against each other, then the course goes into the height grid
            idx = [i for i in range(len(bags)) if bags[i]['k'] == b['k']]
            for a_ in idx:
                for c_ in idx:
                    if a_ >= c_: continue
                    A, C = W[a_], W[c_]
                    ca = A[info[a_][1]][:, :2].mean(0); cc = C[info[c_][1]][:, :2].mean(0)
                    d = cc - ca; dist = np.linalg.norm(d)
                    if dist > 0.62: continue
                    nrm = d / dist
                    ea = (A[info[a_][1]][:, :2] - ca) @ nrm; ec = (C[info[c_][1]][:, :2] - cc) @ -nrm
                    if ea.max() + ec.max() < dist: continue
                    rr = random.Random(a_ * 977 + c_)
                    mid = ca + nrm * (dist * ea.max() / (ea.max() + ec.max()) + rr.uniform(-0.008, 0.008))
                    for X, sgn, hv in ((A, 1, hh[a_]), (C, -1, hh[c_])):
                        dd = (X[:, :2] - mid) @ (nrm * sgn)
                        lim = softclip(dd, 0.004, 0.015)
                        wgt = np.clip(hv / 0.03, 0, 1)            # flaps and ears pass under, the body is squeezed
                        X[:, :2] += np.outer((lim - dd) * wgt, nrm * sgn)
                        # squeezed sand goes up a little
                        X[:, 2] += np.clip(dd - lim, 0, 0.03) * 0.25 * wgt * np.clip(hv / 0.08, 0, 1)
            for i in idx:
                raster(H, quad_points(W[i], info[i][0]), 'max')
            K.log('course %d laid: top %.3f' % (b['k'], max(W[i][:, 2].max() for i in idx)))
    return W


# ================================================================ textures (from the scans; noise only as masks)
def img(p, size=None, mode='RGB'):
    im = Image.open(os.path.join(CC0, p)).convert(mode)
    if size: im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0


def periodic_noise(n, scale, seed):
    """Tileable smooth noise in 0..1 (white noise low-passed in Fourier space: it wraps), used only as a mask."""
    rs = np.random.RandomState(seed)
    f = np.fft.fft2(rs.randn(n, n))
    fx = np.fft.fftfreq(n)[:, None]; fy = np.fft.fftfreq(n)[None, :]
    r = np.sqrt(fx * fx + fy * fy) * n
    f *= np.exp(-(r / scale) ** 2)
    a = np.real(np.fft.ifft2(f))
    a = (a - a.mean()) / (a.std() + 1e-9)
    return np.clip(0.5 + 0.18 * a, 0, 1)


def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def save(a, name, q=90):
    a = np.clip(a, 0, 1)
    im = Image.fromarray((a * 255 + 0.5).astype(np.uint8))
    p = os.path.join(TEX, name)
    if name.endswith('.jpg'): im.save(p, quality=q, subsampling=0)
    else: im.save(p, optimize=True)
    return p


def lum(a): return (a[..., 0] * 0.3 + a[..., 1] * 0.59 + a[..., 2] * 0.11)[..., None]


def make_textures():
    os.makedirs(TEX, exist_ok=True)
    for f in os.listdir(TEX):
        if f.endswith('.png') or f.endswith('.jpg'): os.remove(os.path.join(TEX, f))
    N = 1024
    sand = img('sand_01/2k/sand_01_diff_2k.jpg', N)
    sand_n = img('sand_01/2k/sand_01_nor_gl_2k.jpg', N)
    # --- old jute (hessian_230): the dark gaps of the scan's open weave get the fill showing through
    j = img('hessian_230/2k/hessian_230_diff_2k.jpg', N)
    jm = img('hessian_230/2k/hessian_230_mask_2k.jpg', N, 'L')[..., None]      # white = thread
    jn = img('hessian_230/2k/hessian_230_nor_gl_2k.jpg', N)
    fill = np.roll(img('gravelly_sand/2k/gravelly_sand_diff_2k.jpg', N), (300, 500), (0, 1))
    fill = fill * 0.55 + lum(fill) * 0.45
    fill = (fill * 0.7 + j.mean((0, 1)) * 0.3) * 0.86 * np.array([1.05, 1.0, 0.93])                         # sand packed against the weave
    gap = 1 - sstep(0.12, 0.55, jm)
    base = j * (1 - gap * 0.85) + fill * gap * 0.85
    # sun-faded and dust-greyed: the whole wall has stood in the street for weeks
    grey = lum(base)
    dusty = base * 0.8 + grey * 0.2
    dusty = (dusty * 0.78 + np.array([0.72, 0.66, 0.56]) * 0.22) * 1.06          # sun-bleached, dust in the weave
    blot = periodic_noise(N, 3.0, 11)[..., None]                                 # broad faded patches
    old = dusty * (0.93 + 0.14 * blot)
    save(old, 'jute.jpg'); save(jn, 'jute_n.jpg')
    # --- the same jute caked with dried mud (bottom courses and the odd bag dragged through the street)
    mud = img('brown_mud_dry/2k/brown_mud_dry_diff_2k.jpg', N)
    mud_n = img('brown_mud_dry/2k/brown_mud_dry_nor_gl_2k.jpg', N)
    m1 = periodic_noise(N, 4.0, 23)[..., None]; m2 = periodic_noise(N, 14.0, 29)[..., None]
    ml = 1 - lum(mud) / lum(mud).mean() * 0.5                                    # the mud scan's own dark clods
    stain = sstep(0.4, 0.75, m1 * 0.85 + m2 * 0.2) * 0.8                          # soaked-in dirt, soft
    caked = sstep(0.62, 0.75, m1 * 0.5 + m2 * 0.25 + ml[..., :1] * 0.45 + gap * 0.1) * 0.75
    mudc = mud * 0.82 + lum(mud) * 0.18
    dirty = old * 0.97 * (1 - stain * (1 - np.array([0.82, 0.78, 0.74])))
    dirty = dirty * (1 - caked) + mudc * 0.92 * caked
    save(dirty, 'jute_dirty.jpg')
    dn = jn * (1 - caked * 0.6) + mud_n * caked * 0.6
    save(dn, 'jute_dirty_n.jpg')
    # --- newer replacement sacks (hessian_380: closer weave, less faded)
    h = img('hessian_380/2k/hessian_380_diff_2k.jpg', N)
    hn = img('hessian_380/2k/hessian_380_nor_gl_2k.jpg', N)
    g = lum(h)
    new = (h * 0.72 + g * 0.28) * 0.97 * (0.95 + 0.1 * periodic_noise(N, 3.0, 31)[..., None])
    save(new, 'jute_new.jpg'); save(hn, 'jute_new_n.jpg')
    # --- spilt fill (sand_01, a little greyer: dug sand and earth)
    gs = img('gravelly_sand/2k/gravelly_sand_diff_2k.jpg', N)
    gsn = img('gravelly_sand/2k/gravelly_sand_nor_gl_2k.jpg', N)
    s1 = img('sand_01/2k/sand_01_diff_2k.jpg', N)
    sp = (gs * 0.55 + lum(gs) * 0.45) * 0.6 + s1 * 0.4                          # dug sand, sun-dried and dusty:
    sp = sp * np.array([1.0, 0.97, 0.91]) * 1.0                                  # paler where it has dried out
    save(sp, 'sand.jpg'); save(gsn, 'sand_n.jpg')
    K.log('textures written to', TEX)


def make_decal(Ps, bags, pf, ext):
    """The dust, grit and spilt sand round the foot of the wall: one unique RGBA image over the decal plane (the
    engine cuts below alpha 0.45), driven by where the bags actually touch the floor."""
    x0, x1, y0, y1 = [float(v) for v in ext]
    W, H = 2048, int(2048 * (y1 - y0) / (x1 - x0))
    ppm = W / (x1 - x0)
    # contact footprint: bag vertices within 1.5 cm of the floor
    foot = Image.new('L', (W, H), 0)
    from PIL import ImageDraw
    dr = ImageDraw.Draw(foot)
    for P in Ps:
        c = P[P[:, 2] < 0.015]
        for x, y, z in c:
            u = (x - x0) * ppm; v = (y1 - y) * ppm
            dr.ellipse((u - 8, v - 8, u + 8, v + 8), fill=255)
    F = np.asarray(foot).astype(np.float32) / 255

    def blur(a, r):
        im = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
        return np.asarray(im.filter(ImageFilter.GaussianBlur(float(r)))).astype(np.float32) / 255
    near = np.clip(blur(F, 0.03 * ppm) * 2.5, 0, 1)        # damp ring hugging the bags
    mid = np.clip(blur(F, 0.10 * ppm) * 2.2, 0, 1)
    far = np.clip(blur(F, 0.22 * ppm) * 2.0, 0, 1)
    yy, xx = np.mgrid[0:H, 0:W]
    wx = x0 + xx / ppm; wy = y1 - yy / ppm
    # the spilt sand: the heap's own footprint (from its height grid) with sand under its toe, and a halo of grains
    # and crumbs round it, thrown furthest along the boot kicks
    ph = pf['h']; px0, px1, py0, py1 = pf['ext']; pc = pf['cell']
    pi = np.clip(((wx - px0) / pc).astype(int), 0, ph.shape[1] - 1); pj = np.clip(((wy - py0) / pc).astype(int), 0, ph.shape[0] - 1)
    inside = (wx > px0) & (wx < px1) & (wy > py0) & (wy < py1)
    Fp = ((ph[pj, pi] > 0.0006) & inside).astype(np.float32)
    under = np.clip(blur(Fp, 0.004 * ppm) * 2.2 - 0.3, 0, 1)
    halo = np.clip(blur(Fp, 0.03 * ppm) * 2.0, 0, 1) * 0.7 + np.clip(blur(Fp, 0.09 * ppm) * 2.0, 0, 1) * 0.35
    spray = np.zeros_like(halo)
    for kx, ky, ang, ln in pf['kicks']:
        a_ = math.radians(ang); dx_ = wx - kx; dy_ = wy - ky
        along = dx_ * math.cos(a_) + dy_ * math.sin(a_); across = -dx_ * math.sin(a_) + dy_ * math.cos(a_)
        r_ = np.hypot(dx_, dy_) + 1e-4
        spray = np.maximum(spray, (along > -0.01) * np.exp(-r_ / (ln * 0.6)) * np.exp(-(across / (0.05 + 0.45 * np.maximum(along, 0))) ** 2))
    rs = np.random.RandomState(5)

    def tile(p, s, offs=(0, 0)):
        a = img(p)                                           # 2k scan, s metres per repeat
        n = a.shape[0]
        ix = ((wx / s * n).astype(int) + offs[0]) % n; iy = ((wy / s * n).astype(int) + offs[1]) % n
        return a[iy, ix]
    grit = tile('sand_01/2k/sand_01_diff_2k.jpg', 1.4, (310, 90))
    grit_n = tile('sand_01/2k/sand_01_nor_gl_2k.jpg', 1.4, (310, 90))
    mud = tile('brown_mud_dry/2k/brown_mud_dry_diff_2k.jpg', 1.1, (700, 1200))
    def up(n, f, mode=Image.BICUBIC):
        return np.asarray(Image.fromarray((rs.rand(max(1, H // f), max(1, W // f)) * 255).astype(np.uint8))
                          .resize((W, H), mode)).astype(np.float32) / 255
    n1 = up(0, 8); n2 = up(0, 40)
    g2 = up(0, 2, Image.NEAREST); g4 = up(0, 4, Image.NEAREST)          # grit grains of ~3 and ~6 mm
    dust = lum(grit) * 0.55 + grit * 0.25 + np.array([0.50, 0.47, 0.42]) * 0.2   # street dust: greyer than the sand
    col = dust * 0.72 * (0.9 + 0.18 * n2[..., None])
    wet = np.clip(near * 1.3 - 0.25 + (n1 - 0.5) * 0.35, 0, 1)[..., None]        # damp dark dirt at the contact
    col = col * (1 - wet * 0.5) * (1 - wet * np.array([0.0, 0.06, 0.16]))
    gs = tile('gravelly_sand/2k/gravelly_sand_diff_2k.jpg', 0.3, (0, 0))
    gsl = lum(gs)[..., 0]
    gdet = gsl - blur(gsl, 0.006 * ppm)                                          # the sand scan's own grains
    grains = np.clip(halo * 0.8 + spray * 1.15, 0, 1.2)
    grains = ((grains + gdet * 3.0 + (g2 - 0.5) * 0.45) > 0.78).astype(np.float32)
    spill = np.maximum(under, grains)
    muddy = np.clip((mid * 0.9 + n2 * 0.6 - 0.95) * 2.0, 0, 1)[..., None] * (1 - spill[..., None])
    col = col * (1 - muddy * 0.5) + mud * 0.7 * muddy * 0.5
    st = np.asarray(Image.open(os.path.join(TEX, 'sand.jpg')).convert('RGB')).astype(np.float32) / 255
    n_ = st.shape[0]                                       # the pile's own texture, laid the same way (0.3 m repeat)
    sandc = st[((1 - (wy / 0.3) % 1) * n_).astype(int) % n_, ((wx / 0.3 % 1) * n_).astype(int) % n_]
    col = col * (1 - spill[..., None]) + sandc * spill[..., None]
    col = col * (0.94 + 0.12 * g2[..., None])                                 # grain-to-grain value
    gl = lum(grit)[..., 0]
    detail = gl - blur(gl, 0.012 * ppm)                                         # the scan's own grains and clods
    cover = far * 0.62 + mid * 0.7 + spill * 1.5 + (n2 - 0.5) * 0.3
    a = cover + detail * 2.2 + (g4 - 0.5) * 0.12
    a = np.where(a > 0.62, 1.0, 0.0)
    rgba = np.concatenate([col, a[..., None]], -1)
    save(rgba, 'floor_dust.png')
    nn = grit_n * 0.6 + np.array([0.5, 0.5, 1.0]) * 0.4
    save(nn, 'floor_dust_n.jpg')
    return W, H


# ================================================================ geometry
def vnoise(P, s, seed):
    """Smooth value noise at world points (for masks): trilinear over a hashed lattice of cell size s."""
    q = P / s; i = np.floor(q).astype(np.int64); f = q - i
    f = f * f * (3 - 2 * f)

    def h(a, b, c):
        n = (a * 73856093) ^ (b * 19349663) ^ (c * 83492791) ^ (seed * 2654435761)
        n = (n ^ (n >> 13)) * 1274126177
        return ((n ^ (n >> 16)) & 0xffff) / 65535.0
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * h(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz)
    return out


def bag_mesh(b, P):
    V, F, lay, flat, pw, sw = sack(b)
    rr = random.Random(b['seed'] + 7)
    mat = 'jute_new' if b['repl'] else ('jute_dirty' if (b['k'] == 0 or b['torn'] or rr.random() < 0.18) else 'jute')
    tile = (FINE_TILE if b['repl'] else JUTE_TILE) * rr.uniform(0.86, 1.16)
    a = math.radians(rr.uniform(-7, 7) + rr.choice((0, 0, 90, 180)))
    ca, sa = math.cos(a), math.sin(a)
    ou, ov = rr.random() * 10, rr.random() * 10
    stretch = rr.uniform(0.94, 1.06)
    uv = np.stack([(flat[:, 0] * ca - flat[:, 1] * sa) / tile * stretch + ou,
                   (flat[:, 0] * sa + flat[:, 1] * ca) / tile / stretch + ov], 1)
    keep = np.ones(len(F), bool)
    me = bpy.data.meshes.new('bag')
    me.from_pydata([tuple(p) for p in P], [], F)
    uvl = me.uv_layers.new(name='UVMap')
    li = np.zeros(len(me.loops), np.int64); me.loops.foreach_get('vertex_index', li)
    uvl.data.foreach_set('uv', uv[li].ravel())
    me.materials.append(K._mats[mat])
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.validate(); me.update()
    bm = bmesh.new(); bm.from_mesh(me)
    if b['torn']:
        # a ragged rip through the street-side face: the cloth round it cut finer, torn along a noisy line, its
        # frayed edge lifted and curled a little
        ctr = P.mean(0)
        hc = np.array([ctr[0] + 0.03, 0, 0.05])
        bm.faces.ensure_lookup_table()
        near = [f for f in bm.faces if abs(f.calc_center_median().x - hc[0]) < 0.17 and
                f.calc_center_median().y < ctr[1] - 0.02 and f.calc_center_median().z < 0.12]
        edges = list({e for f in near for e in f.edges})
        bmesh.ops.subdivide_edges(bm, edges=edges, cuts=3, use_grid_fill=True)
        bm.faces.ensure_lookup_table()
        Pc = np.array([tuple(f.calc_center_median()) for f in bm.faces])
        ex = (Pc[:, 0] - hc[0]) / 0.095; ez = (Pc[:, 2] - hc[2]) / 0.03
        ex = ex + (Pc[:, 2] - hc[2]) * 3.0                                      # the tear runs on a slant
        d = np.sqrt(ex * ex + ez * ez) + (vnoise(Pc, 0.022, 3) - 0.5) * 0.8 + (vnoise(Pc, 0.006, 4) - 0.5) * 0.18
        front = Pc[:, 1] < ctr[1] - 0.03
        cut = (d < 1.0) & front
        # no specks: a face is torn out only with most of its neighbours
        for _ in range(2):
            nb = np.array([sum(cut[g.index] for e in f.edges for g in e.link_faces if g is not f) for f in bm.faces])
            cut = cut & (nb >= 2) | (~cut & (nb >= 3) & front & (d < 1.4))
        dead = [f for f, c in zip(bm.faces, cut) if c]
        b['hole_c'] = Pc[cut].mean(0).tolist() if cut.any() else hc.tolist()
        bmesh.ops.delete(bm, geom=dead, context='FACES_ONLY')
        rs = random.Random(5)
        bm.normal_update(); bm.verts.ensure_lookup_table()
        for v in bm.verts:
            if v.is_boundary and v.link_faces:
                nrm = v.normal
                k_ = rs.random()
                v.co += nrm * (0.002 + 0.007 * k_) + Vector((0, 0, -0.004 * k_))
        b['hole'] = []
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('bag', me); bpy.context.collection.objects.link(ob)
    ob['bag'] = b['k'] * 100 + b['row'] * 10 + b['idx']
    return ob, (V, F, flat, sw)


def twine(P, sw, seed):
    """Two turns of jute twine round a tied neck, from the settled neck ring."""
    ring = P[sw > 0.55]
    if len(ring) < 6: return None
    c = ring.mean(0); Q = ring - c
    w, vec = np.linalg.eigh(Q.T @ Q)
    ax = vec[:, 0]; e1 = vec[:, 2]; e2 = np.cross(ax, e1)
    r = np.sqrt(((Q - np.outer(Q @ ax, ax)) ** 2).sum(1)).mean() * 0.92 + 0.004
    rr = random.Random(seed)
    m = K.Mesh(); seg, sides, turns = 20, 4, 2
    rc = 0.0028
    pts = []
    for i in range(seg * turns + 1):
        t = 2 * math.pi * i / seg
        o = (i / (seg * turns) - 0.5) * 0.012
        rad = r * (1 + 0.04 * math.sin(3 * t + rr.random()))
        pts.append(c + e1 * rad * math.cos(t) + e2 * rad * math.sin(t) + ax * o)
    for i in range(len(pts) - 1):
        p0, p1 = pts[i], pts[i + 1]
        tg = (p1 - p0); tg /= np.linalg.norm(tg)
        n0 = np.cross(tg, ax); n0 /= np.linalg.norm(n0); b0 = np.cross(tg, n0)
        for k in range(sides):
            a0 = 2 * math.pi * k / sides; a1 = 2 * math.pi * (k + 1) / sides
            q = [p0 + rc * (n0 * math.cos(a0) + b0 * math.sin(a0)), p1 + rc * (n0 * math.cos(a0) + b0 * math.sin(a0)),
                 p1 + rc * (n0 * math.cos(a1) + b0 * math.sin(a1)), p0 + rc * (n0 * math.cos(a1) + b0 * math.sin(a1))]
            m.face([tuple(x) for x in q], [(i * 0.06, k / sides * 0.03), ((i + 1) * 0.06, k / sides * 0.03),
                                          ((i + 1) * 0.06, (k + 1) / sides * 0.03), (i * 0.06, (k + 1) / sides * 0.03)],
                   'jute_new', True)
    ob = m.build('twine')
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.to_mesh(ob.data); bm.free()
    return ob


def sand_inside(P, F, hc):
    """The sand you see through the rip: the torn bag's surface round the hole pulled 1.5-2.5 cm in."""
    ctr = P.mean(0)
    Pc = np.array(hc)
    sel = [i for i, f in enumerate(F) if np.linalg.norm((P[list(f)].mean(0) - Pc) * [1, 1, 1.6]) < 0.17
           and P[list(f)].mean(0)[1] < ctr[1]]
    m = K.Mesh()
    for i in sel:
        q = []
        for v in F[i]:
            p = P[v]; d = ctr - p; d[2] *= 0.4
            q.append(tuple(p + d / (np.linalg.norm(d) + 1e-9) * 0.02 - np.array([0, 0, 0.008])))
        m.face(q, [(p[0] / 0.3, p[2] / 0.3) for p in q], 'sand', True)
    ob = m.build('sand_in')
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(ob.data); bm.free()
    return ob



def fblur(a, r):
    """Gaussian blur of a grid (sigma in cells) through the FFT."""
    fy = np.fft.fftfreq(a.shape[0])[:, None]; fx = np.fft.fftfreq(a.shape[1])[None, :]
    return np.real(np.fft.ifft2(np.fft.fft2(a) * np.exp(-2 * (np.pi * r) ** 2 * (fx * fx + fy * fy))))

def sand_ca(ceil, src, crit, cell, stop_h, kicks=(), seed=17, max_batches=4000):
    """Sandpile relaxation on a height grid: grains dropped at the source cells (weights src) topple to their 8
    neighbours wherever the slope is steeper than the cell's angle of repose (crit = tan), under a ceiling (the
    underside of the sacks: sand cannot go into the bag, it banks up under its bulge). Stops when the heap at the
    source reaches stop_h (the rip's lower lip: no more sand can run out)."""
    rs = np.random.RandomState(seed)
    H, W = ceil.shape
    h = np.zeros((H, W))
    open_ = ceil > 0.004
    dirs = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]
    dist = [cell * math.hypot(a, b) for a, b in dirs]
    p = (src / src.sum()).ravel()
    smask = src > src.max() * 0.3
    def relax(n):
        nonlocal h
        for _ in range(n):
            out = np.zeros_like(h); inc = np.zeros_like(h)
            room = np.maximum(ceil - 0.002 - h, 0) * 0.12           # sand only goes where there is room under a sack
            for (dy, dx), d in zip(dirs, dist):
                nb = np.roll(np.roll(h, dy, 0), dx, 1)          # value of the neighbour at -d
                onb = np.roll(np.roll(room, dy, 0), dx, 1)
                ex = h - nb - crit * d
                f = np.where(ex > 0, np.minimum(ex * 0.09, onb), 0.0)
                out += f
                inc += np.roll(np.roll(f, -dy, 0), -dx, 1)
            h = h - out + inc
            h = np.minimum(h, np.maximum(ceil - 0.002, 0)); h[~open_] = 0
    for bi in range(max_batches):
        idx = rs.choice(H * W, 40, p=p)
        np.add.at(h.ravel(), idx, 0.0025 * rs.uniform(0.5, 1.5, 40))
        relax(6)
        if bi % 50 == 49:
            relax(30)
            if np.percentile(h[smask], 90) >= stop_h: break
    for (cy, cx, ang, length, vol, n) in kicks:               # sand kicked out of the heap: a spray of lumps and
        for k in range(n):                                       # grains, most falling short, a few flung further
            d = min(rs.exponential(0.12), 0.35) * length / cell
            a = math.radians(ang + rs.normal(0, 22))
            px = cx + math.cos(a) * d; py = cy + math.sin(a) * d
            r = rs.uniform(0.6, 2.2) * (1 - 0.5 * d * cell / length)
            i0, i1 = int(max(px - 4 * r, 0)), int(min(px + 4 * r + 1, W)); j0, j1 = int(max(py - 4 * r, 0)), int(min(py + 4 * r + 1, H))
            if i1 <= i0 or j1 <= j0: continue
            yy, xx = np.mgrid[j0:j1, i0:i1]
            g = np.exp(-(((xx - px) ** 2 + (yy - py) ** 2) / (r * r)))
            h[j0:j1, i0:i1] += np.where(open_[j0:j1, i0:i1], g, 0) * vol * rs.uniform(0.3, 1.4) * (1 - 0.6 * d * cell / length)
        relax(6)
    relax(120)
    return h


PILE_CELL = 0.004


def pile_field(bags, W, hole):
    """The spilt sand as a height grid: the underside of the bottom courses is the ceiling (sand banks up under the
    bulge of the sacks, never into them), the grains pour from the rip's lower edge and slump at their angle of repose
    (which varies cell to cell: damp clumps stand steeper) until the heap reaches the lip of the rip; then a few boot
    kicks spray lumps of it out over the floor."""
    ti = [i for i, b in enumerate(bags) if b['torn']][0]
    P = W[ti]; hx = hole[0]
    sel = (abs(P[:, 0] - hx) < 0.05) & (P[:, 2] > 0.02) & (P[:, 2] < 0.08)
    yf = P[sel, 1].min()
    cell = PILE_CELL
    x0, x1, y0, y1 = hx - 0.38, hx + 0.38, yf - 0.42, yf + 0.12
    Wd, Hd = int((x1 - x0) / cell), int((y1 - y0) / cell)
    ceil = np.full((Hd, Wd), 1.0)
    for b, Pw in zip(bags, W):
        if b['k'] > 1: continue
        F = sack(b)[1]
        q = quad_points(Pw, F, 6)
        i = ((q[:, 0] - x0) / cell).astype(int); j = ((q[:, 1] - y0) / cell).astype(int)
        ok = (i >= 0) & (i < Wd) & (j >= 0) & (j < Hd)
        np.minimum.at(ceil, (j[ok], i[ok]), q[ok, 2])
    yy, xx = np.mgrid[0:Hd, 0:Wd]
    wx = x0 + (xx + 0.5) * cell; wy = y0 + (yy + 0.5) * cell
    src = np.exp(-(((wx - hx) / 0.085) ** 2 + ((wy - (yf - 0.004)) / 0.014) ** 2)) * (ceil > 0.05)
    rs = np.random.RandomState(3)
    n = fblur(rs.randn(Hd, Wd), 9); n = (n - n.mean()) / n.std()
    n2 = fblur(rs.randn(Hd, Wd), 1.5); n2 = (n2 - n2.mean()) / n2.std()
    crit = np.clip(0.72 + 0.16 * n + 0.1 * n2, 0.45, 1.05)
    cy = lambda y: (y - y0) / cell; cx = lambda x: (x - x0) / cell
    kicks = [(cy(yf - 0.07), cx(hx + 0.05), -40, 0.30, 0.005, 26), (cy(yf - 0.07), cx(hx - 0.08), -130, 0.2, 0.004, 18),
             (cy(yf - 0.10), cx(hx - 0.01), -88, 0.16, 0.0035, 10)]
    h = sand_ca(ceil, src, crit, cell, 0.07, kicks)
    K.log('sand pile: %.2f l, top %.3f m, %d cells' % (h.sum() * cell * cell * 1000, h.max(), (h > 0.0006).sum()))
    return dict(h=h, ext=(x0, x1, y0, y1), cell=cell, kicks=[(x0 + k[1] * cell, y0 + k[0] * cell, k[2], k[3]) for k in kicks],
                src=(hx, yf - 0.012))


def sand_pile(pf):
    """The heap as a mesh: the height grid with the grain relief of the gravelly_sand scan's own displacement on it."""
    h = pf['h'].copy(); x0, x1, y0, y1 = pf['ext']; c = pf['cell']
    Hd, Wd = h.shape
    disp = img('gravelly_sand/2k/gravelly_sand_disp_2k.jpg', None, 'L')
    n = disp.shape[0]
    yy, xx = np.mgrid[0:Hd, 0:Wd]
    wx = x0 + xx * c; wy = y0 + yy * c
    d = disp[((wy / 0.3) % 1 * n).astype(int) % n, ((wx / 0.3) % 1 * n).astype(int) % n]
    h = h + (d - d.mean()) * 0.004 * sstep(0.0008, 0.008, h)
    live = h > 0.0006
    keep = live.copy()
    keep[:-1, :] |= live[1:, :]; keep[1:, :] |= live[:-1, :]; keep[:, :-1] |= live[:, 1:]; keep[:, 1:] |= live[:, :-1]
    vid = -np.ones((Hd, Wd), int)
    V = []
    for j, i in zip(*np.nonzero(keep)):
        vid[j, i] = len(V); V.append((wx[j, i], wy[j, i], max(h[j, i], 0.0) - 0.0006))
    Fq = []
    for j in range(Hd - 1):
        for i in range(Wd - 1):
            q = (vid[j, i], vid[j, i + 1], vid[j + 1, i + 1], vid[j + 1, i])
            if min(q) < 0: continue
            if not (live[j, i] or live[j, i + 1] or live[j + 1, i + 1] or live[j + 1, i]): continue
            Fq.append(q)
    me = bpy.data.meshes.new('sand_pile'); me.from_pydata(V, [], Fq)
    uvl = me.uv_layers.new(name='UVMap')
    li = np.zeros(len(me.loops), np.int64); me.loops.foreach_get('vertex_index', li)
    Va = np.array(V)
    uvl.data.foreach_set('uv', (Va[li, :2] / 0.3).ravel())
    me.materials.append(K._mats['sand'])
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.validate(); me.update()
    ob = bpy.data.objects.new('sand_pile', me); bpy.context.collection.objects.link(ob)
    return ob


def decal_plane(ext):
    x0, x1, y0, y1 = ext
    m = K.Mesh()
    nx, ny = 24, 12
    for j in range(ny):
        for i in range(nx):
            u0, u1, v0, v1 = i / nx, (i + 1) / nx, j / ny, (j + 1) / ny
            X = lambda u: x0 + (x1 - x0) * u; Y = lambda v: y0 + (y1 - y0) * v
            m.face([(X(u0), Y(v0), 0.003), (X(u1), Y(v0), 0.003), (X(u1), Y(v1), 0.003), (X(u0), Y(v1), 0.003)],
                   [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], 'floor_dust')
    return m.build('floor_dust')


def bake_ao(obs, samples=48, distance=0.15, strength=0.55):
    """Cycles AO into the vertex colours 'Col' (as hq_kit.bake_ao, with my own strength and a log of the result)."""
    K.apply_all(obs)
    sc = bpy.context.scene
    sc.cycles.samples = samples
    w = sc.world or bpy.data.worlds.new('w'); sc.world = w
    w.light_settings.distance = distance
    allv = []
    for o in obs:
        me = o.data
        if 'Col' not in me.color_attributes: me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        me.color_attributes.active_color = me.color_attributes['Col']
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        sc.render.bake.target = 'VERTEX_COLORS'
        bpy.ops.object.bake(type='AO')
        col = me.color_attributes['Col']
        c = np.zeros(len(col.data) * 4); col.data.foreach_get('color', c); c = c.reshape(-1, 4)
        ao = c[:, 0]; allv.append(ao)
        v = 1.0 - strength * (1.0 - ao)
        c[:, 0] = c[:, 1] = c[:, 2] = v; c[:, 3] = 1
        col.data.foreach_set('color', c.ravel())
    a = np.concatenate(allv); a = a[a > 0.05]                 # (faces pressed on the floor or a bag read 0)
    K.log('AO baked: percentiles 5/50/95 = %.2f %.2f %.2f' % tuple(np.percentile(a, [5, 50, 95])))


def dirt_colours(obs, bags_of):
    """Multiply the baked AO with what follows the shape: per-bag tone, warmer jute where no dust settles (the
    texture is the dusty state), damp dirt wicking up from the floor, grime in the creases and street splash."""
    allm = []
    for ob in obs:
        me = ob.data
        col = me.color_attributes['Col']
        n = len(me.loops)
        li = np.zeros(n, np.int64); me.loops.foreach_get('vertex_index', li)
        co = np.zeros(len(me.vertices) * 3); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
        me.calc_normals_split() if hasattr(me, 'calc_normals_split') else None
        nr = np.zeros(n * 3); me.corner_normals.foreach_get('vector', nr) if hasattr(me, 'corner_normals') else me.loops.foreach_get('normal', nr)
        nr = nr.reshape(-1, 3)
        c = np.zeros(n * 4); col.data.foreach_get('color', c); c = c.reshape(-1, 4)
        P = co[li]
        ao = c[:, 0:1].copy()
        b = bags_of.get(ob.name)
        tone = np.ones(3)
        if b is not None:
            rr = random.Random(b['seed'] + 99)
            v = rr.choice((rr.uniform(0.76, 0.86), rr.uniform(0.84, 0.95), rr.uniform(0.9, 1.0), rr.uniform(0.92, 1.0)))
            wm = rr.uniform(0.0, 1.0)                                     # how much it has weathered to grey
            tone = np.array([v, v * (0.95 + 0.04 * wm), v * (0.86 + 0.12 * wm)])
        up = np.clip(nr[:, 2], 0, 1)[:, None]
        dusty = sstep(0.35, 0.85, up) * (0.6 + 0.4 * vnoise(P, 0.07, 5)[:, None])
        warm = np.array([1.0, 0.95, 0.88]) * (1 - dusty) + dusty                     # side and under: no dust
        hz = 0.035 + 0.06 * vnoise(P, 0.08, 7) + 0.02 * vnoise(P, 0.025, 8)          # wicking line height
        zc = np.maximum(P[:, 2], 0)
        damp = (sstep(hz + 0.015, hz - 0.015, zc) * 0.75 + np.exp(-zc / 0.015) * 0.25)[:, None]
        dampc = 1 - damp * (1 - np.array([0.62, 0.56, 0.50]))
        splash = sstep(0.32, 0.0, P[:, 2])[:, None] * sstep(-0.2, -0.7, nr[:, 1])[:, None] * \
            sstep(0.55, 0.75, vnoise(P, 0.03, 9))[:, None]
        splashc = 1 - splash * 0.25 * np.array([1.0, 1.05, 1.15])
        crease = np.clip((0.75 - ao) * 1.4, 0, 1)
        creasec = 1 - crease * np.array([0.08, 0.12, 0.18])                          # dirt collects in the creases
        out = ao * tone * warm * dampc * splashc * creasec
        if 'sand' in ob.name or 'twine' in ob.name:
            out = (ao * (0.55 if 'sand_in' in ob.name else 1.0)) if 'sand' in ob.name else ao * tone * warm * 0.9
        c[:, :3] = np.clip(out, 0.2, 1); c[:, 3] = 1
        col.data.foreach_set('color', c.ravel()); allm.append(c[:, 0])
    K.log('vertex colour R percentiles 5/50/95 = %.2f %.2f %.2f' % tuple(np.percentile(np.concatenate(allm), [5, 50, 95])))


def build():
    bags = layout()
    Ps = lay_wall(bags, sim_cached(bags))
    make_textures()
    K.start()
    T = lambda n: os.path.join(TEX, n)
    K.material('jute', alb=T('jute.jpg'), nrm=T('jute_n.jpg'), rough=0.95)
    K.material('jute_dirty', alb=T('jute_dirty.jpg'), nrm=T('jute_dirty_n.jpg'), rough=0.95)
    K.material('jute_new', alb=T('jute_new.jpg'), nrm=T('jute_new_n.jpg'), rough=0.9)
    K.material('sand', alb=T('sand.jpg'), nrm=T('sand_n.jpg'), rough=1.0)
    obs, bags_of = [], {}
    torn = None
    for b, P in zip(bags, Ps):
        ob, (V, F, flat, sw) = bag_mesh(b, P)
        obs.append(ob); bags_of[ob.name] = b
        if b['kind'] == 'tied':
            tw = twine(P, sw, b['seed'])
            if tw: obs.append(tw); bags_of[tw.name] = b
        if b['torn']:
            torn = (b, P, F)
    b, P, F = torn
    si = sand_inside(P, F, b['hole_c']); obs.append(si)
    pf = pile_field(bags, Ps, b['hole_c'])
    pile = sand_pile(pf); obs.append(pile)
    allP = np.concatenate(Ps)
    ext = (allP[:, 0].min() - 0.14, allP[:, 0].max() + 0.14, allP[:, 1].min() - 0.32, allP[:, 1].max() + 0.1)
    make_decal(Ps, bags, pf, ext)
    K.material('floor_dust', alb=T('floor_dust.png'), nrm=T('floor_dust_n.jpg'), rough=1.0, cutout=True)
    dec = decal_plane(ext)
    # AO from the bags on each other and on the floor
    bpy.ops.mesh.primitive_plane_add(size=8); floor = bpy.context.active_object
    bake_ao(obs)
    bpy.data.objects.remove(floor)
    dirt_colours(obs, bags_of)
    me = dec.data; cl = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    cl.data.foreach_set('color', [1.0] * (4 * len(me.loops)))
    size = K.finish(NAME, obs + [dec])
    return size


def render_previews():
    """Cycles pictures of the exported .glb as hq_kit.preview takes them, except that the vertex colours go through
    a 2.2 power first: the engine multiplies the sRGB texel by the stored (linear) value, so this shows the dirt and
    AO as dark as they will be in the game. Then a close look at the foot of the wall and the torn bag."""
    views = tuple(os.environ.get('SB_VIEWS', 'front,three').split(','))
    spp = int(os.environ.get('SB_SPP', '64'))
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        nt = m.node_tree
        for l in list(nt.links):
            if l.from_node.type == 'VERTEX_COLOR':
                g = nt.nodes.new('ShaderNodeGamma'); g.inputs['Gamma'].default_value = 2.2
                nt.links.new(l.from_socket, g.inputs['Color']); nt.links.new(g.outputs['Color'], l.to_socket)
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    mn = Vector((1e9,) * 3); mx = Vector((-1e9,) * 3)
    for o in obs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
    ctr = (mn + mx) / 2; rad = max((mx - mn).length / 2, 0.05)
    sc = bpy.context.scene
    sc.cycles.samples = spp; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 1000, 750
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('sky'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.55, 0.6, 0.7, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.6
    bpy.ops.mesh.primitive_plane_add(size=rad * 12, location=(ctr.x, ctr.y, mn.z - 0.001))
    fm = bpy.data.materials.new('floor'); fm.use_nodes = True
    fm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.35, 0.33, 0.3, 1)
    bpy.context.active_object.data.materials.append(fm)
    ld = bpy.data.lights.new('key', 'AREA'); ld.energy = 400 * rad * rad + 80; ld.size = rad * 2
    lo = bpy.data.objects.new('key', ld); sc.collection.objects.link(lo)
    lo.location = ctr + Vector((-rad * 2.5, -rad * 3, rad * 3.5)); lo.rotation_euler = (math.radians(45), 0, math.radians(-40))
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    dirs = {'front': Vector((0, -1, 0.25)), 'three': Vector((0.7, -0.9, 0.6)), 'side': Vector((1, 0, 0.25)),
            'back': Vector((0, 1, 0.25))}
    out = []
    for v in views:
        if v == 'close':
            tgt = Vector((0.15, -0.25, 0.22))
            cam.location = tgt + Vector((-0.45, -1.05, 0.35)); cam.data.lens = 45
            cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler()
        else:
            d = dirs[v].normalized(); cam.data.lens = 50
            cam.location = ctr + d * rad * 2.6
            cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(K.PREVIEWS, '%s_%s.png' % (NAME, v))
        bpy.ops.render.render(write_still=True)
        out.append(sc.render.filepath)
    K.log('previews', out)
    return out


if __name__ == '__main__':
    if os.environ.get('SB_SIMONLY'):
        bags = layout(); W = lay_wall(bags, sim_cached(bags))
        np.savez('/tmp/sb_wall.npz', *W)
    elif os.environ.get('SB_PREVIEW'):
        render_previews()
    else:
        build()
