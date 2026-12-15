# furn_war_crack_wall: blast / structural damage on a plastered, painted brick wall (wall decal, 2.2 m wide x 2.4 m
# high, face towards -y, the front plane is the wall's face). Round 2: every surface comes from photo scans.
#   hidden brickwork  Poly Haven yellow_brick (yellow-brown stock brick, 6.8 cm courses) laid under the whole panel; the
#                     cracks are routed along ITS mortar joints, so they stair-step exactly where the exposed brick shows
#                     the joints to be, wandering inside the plaster along the crack lines of worn_cracked_plaster.
#   plaster loss      outline thresholded from the real fracture terraces of damaged_plaster's displacement (a real
#                     plaster-on-brick wall that has lost its plaster), weighted by a blast zone, with the fine crumble of
#                     rough_plaster_broken. Layers as a real Tehran wall: paint (ambientCG PaintedPlaster017, graded to
#                     the level's plaster colour cfc6b4), white gypsum skim (ambientCG Plaster001), sandy base coat
#                     (rough_plasterbrick_05), brick and mortar ~20-26 mm behind the face, gypsum left in the joints.
#   paint flaking     the paint/no-paint shapes of cracked_concrete_wall (chips along wide cracks, flakes round the loss)
#   loose flakes      real thin geometry: pieces of paint + plaster still hanging from the loss's edge, hinged and
#                     curled outwards, their outlines cut from cracked_concrete_wall's flake shapes; their footprint is
#                     still part of the loss behind them (with a contact shadow).
#   dust              gypsum dust (Plaster001 colour) on up-facing ledges in the loss and a speckled fall of dust down the
#                     paint below it to the floor line (speckle = a real plaster grain).
# Procedural noise only as masks between scans. Outside the damage the albedo alpha is 0 (cut out).
# Run: /home/claude/bvenv/bin/python Art/hq/build_crack_wall.py
#      CW_PREVIEW_ONLY=1 ...  renders the previews + review sheet from the exported .glb
import os, sys, math, heapq
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
import bpy, bmesh
from mathutils import Vector

NAME = 'furn_war_crack_wall'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'crack_wall')
os.makedirs(TEX, exist_ok=True)
CC0 = '/home/claude/cc0/assets'
REVIEW = '/mnt/project-files/relic_shop/hq/review'
W, H = 2.2, 2.4                  # panel (x right, z up), metres
HX, HZ = 1.22, 1.02              # centre of the main plaster loss
COURSE_M = 0.068                 # one brick course
DPX = 1250.0                     # damage canvas pixels per metre
CWp, CHp = 2048, 1536            # damage canvas
CX0, CZ0 = HX - CWp / DPX / 2, HZ - CHp / DPX / 2
NP = 2048                        # panel texture
STEP = 7                         # heightfield grid step (canvas px)
PLASTER = np.array([0xcf, 0xc6, 0xb4], np.float32) / 255     # build_city's PLASTER (sRGB): the walls this sits on
TAU = 2 * math.pi
F32 = np.float32


# ------------------------------------------------------------------ helpers
def scan(n, s, gray=False, res='2k'):
    for p in (f'{CC0}/{n}/{res}/{n}_{s}_{res}.jpg', f'{CC0}/{n}/{res.upper()}-JPG/{n}_{res.upper()}-JPG_{s}.jpg'):
        if os.path.exists(p):
            im = Image.open(p).convert('L' if gray else 'RGB')
            return np.asarray(im).astype(F32) / 255
    raise FileNotFoundError(n + ' ' + s)


def blur(img, sigma):
    if img.ndim == 3:
        return np.stack([blur(img[..., c], sigma) for c in range(img.shape[2])], -1)
    fy = np.fft.fftfreq(img.shape[0])[:, None]; fx = np.fft.rfftfreq(img.shape[1])[None, :]
    k = np.exp(-2 * (np.pi * sigma) ** 2 * (fx ** 2 + fy ** 2))
    return np.fft.irfft2(np.fft.rfft2(img) * k, s=img.shape).astype(F32)


def ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def rank(a):
    f = a.ravel(); o = np.argsort(f, kind='stable'); r = np.empty(f.size, F32); r[o] = np.linspace(0, 1, f.size, dtype=F32)
    return r.reshape(a.shape)


def morph(mask, size, op):
    im = Image.fromarray((mask * 255).astype(np.uint8))
    im = im.filter(ImageFilter.MaxFilter(size) if op == 'dil' else ImageFilter.MinFilter(size))
    return np.asarray(im) > 127


def opening(m, s): return morph(morph(m, s, 'ero'), s, 'dil')
def closing(m, s): return morph(morph(m, s, 'dil'), s, 'ero')


def gclose(a, size):
    """grey closing of a 0..1 image (fills thin dark lines such as brick joints)."""
    im = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    im = im.filter(ImageFilter.MaxFilter(size)).filter(ImageFilter.MinFilter(size))
    return np.asarray(im).astype(F32) / 255


def sample(arr, X, Z, tile, off=(0.0, 0.0)):
    """bilinear, wrapping: a tileable scan laid on the wall at tile metres per repeat."""
    n = arr.shape[0]
    u = np.mod(X / tile + off[0], 1.0) * n - 0.5
    v = np.mod(-Z / tile + off[1], 1.0) * n - 0.5
    i0 = np.floor(v).astype(np.int32); j0 = np.floor(u).astype(np.int32)
    fv = (v - i0).astype(F32); fu = (u - j0).astype(F32)
    i0 %= n; j0 %= n; i1 = (i0 + 1) % n; j1 = (j0 + 1) % n
    if arr.ndim == 3: fv = fv[..., None]; fu = fu[..., None]
    return ((arr[i0, j0] * (1 - fu) + arr[i0, j1] * fu) * (1 - fv) +
            (arr[i1, j0] * (1 - fu) + arr[i1, j1] * fu) * fv).astype(F32)


def lowfreq(shape, sigma, seed):
    w = np.random.default_rng(seed).standard_normal(shape).astype(F32)
    o = blur(w, sigma); o -= o.mean(); return o / (o.std() + 1e-9)


def label(mask):
    """connected regions (4-neighbour); small arrays only."""
    h, w = mask.shape; BIG = h * w
    lab = np.where(mask, np.arange(h * w).reshape(h, w), BIG)
    for _ in range(2000):
        m = lab.copy()
        m[1:, :] = np.minimum(m[1:, :], lab[:-1, :]); m[:-1, :] = np.minimum(m[:-1, :], lab[1:, :])
        m[:, 1:] = np.minimum(m[:, 1:], lab[:, :-1]); m[:, :-1] = np.minimum(m[:, :-1], lab[:, 1:])
        m = np.where(mask, m, BIG)
        f = m.ravel()
        for _ in range(4):
            ok = f < BIG; g = f.copy(); g[ok] = f[f[ok]]; f = g
        m = f.reshape(h, w)
        if np.array_equal(m, lab): break
        lab = m
    return lab


def normal_map(h, px_m, strength=1.0):
    gy, gx = np.gradient(h)
    nx = -gx / px_m * strength; ny = gy / px_m * strength; nz = np.ones_like(h)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / l, ny / l, nz / l], -1).astype(F32)


def nblend(a, b, t=1.0):
    n = np.stack([a[..., 0] + b[..., 0] * t, a[..., 1] + b[..., 1] * t, a[..., 2] * b[..., 2]], -1)
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F32)


def to_n(rgb): return rgb * 2 - 1


def soften(n, t):
    n = n.copy(); n[..., :2] *= t
    return (n / np.linalg.norm(n, axis=-1, keepdims=True)).astype(F32)
def u8(a): return np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)
def lum(c): return c @ np.array([0.3, 0.59, 0.11], F32)


def dijkstra(cost, a, b):
    h, w = cost.shape
    dist = np.full(h * w, np.inf); prev = np.full(h * w, -1, np.int64)
    s = a[0] * w + a[1]; t = b[0] * w + b[1]
    dist[s] = 0; pq = [(0.0, s)]
    nb = [(-1, 0, 1.0), (1, 0, 1.0), (0, -1, 1.0), (0, 1, 1.0), (-1, -1, 1.414), (-1, 1, 1.414), (1, -1, 1.414), (1, 1, 1.414)]
    cf = cost.ravel().astype(np.float64)
    while pq:
        d, u = heapq.heappop(pq)
        if u == t: break
        if d > dist[u]: continue
        r, c = divmod(u, w)
        for dr, dc, L in nb:
            rr, cc = r + dr, c + dc
            if 0 <= rr < h and 0 <= cc < w:
                v = rr * w + cc; nd = d + L * 0.5 * (cf[u] + cf[v])
                if nd < dist[v]: dist[v] = nd; prev[v] = u; heapq.heappush(pq, (nd, v))
    path = [t]
    while path[-1] != s and prev[path[-1]] >= 0: path.append(prev[path[-1]])
    return [divmod(p, w) for p in path[::-1]]


def smooth_path(pts, n=2):
    pts = np.array(pts, float)
    for _ in range(n):
        pts[1:-1] = 0.25 * pts[:-2] + 0.5 * pts[1:-1] + 0.25 * pts[2:]
    return pts


def grade(rgb, target, keep=0.55):
    """colour graded to a target mean, keeping the scan's own light/dark and a part of its own hue."""
    m = rgb.reshape(-1, 3).mean(0)
    l = lum(rgb)[..., None] / max(float(lum(m[None])[0]), 1e-4)
    return (keep * rgb * (target / m) + (1 - keep) * l * target).astype(F32)


# ------------------------------------------------------------------ coordinates
def canvas_xy():
    r, c = np.mgrid[0:CHp, 0:CWp].astype(F32)
    return CX0 + (c + 0.5) / DPX, CZ0 + CHp / DPX - (r + 0.5) / DPX


def panel_xy(n=NP):
    r, c = np.mgrid[0:n, 0:n].astype(F32)
    return (c + 0.5) * W / n, H - (r + 0.5) * H / n


def c2rc(x, z): return (CZ0 + CHp / DPX - z) * DPX, (x - CX0) * DPX
PPX, PPZ = NP / W, NP / H


# ------------------------------------------------------------------ hidden brickwork (yellow_brick)
K.log('scans: brick')
YB_DIFF = scan('yellow_brick', 'diff')
_yd = scan('yellow_brick', 'disp', True)
_yh = _yd - blur(_yd, 30)
YB_MORT = (_yh < np.percentile(_yh, 22)).astype(F32)
_rows = YB_MORT.mean(1) - YB_MORT.mean()
_ac = np.array([np.dot(_rows, np.roll(_rows, k)) for k in range(130)])
COURSE_PX = int(np.argmax(_ac[50:120]) + 50)
YB_T = YB_DIFF.shape[0] / COURSE_PX * COURSE_M          # metres per repeat of the brick scan
YB_OFF = (0.37, 0.18)
YB_DISP = np.clip((_yd - np.percentile(_yd, 6)) / (np.percentile(_yd, 94) - np.percentile(_yd, 6)), 0, 1)
YB_MSOFT = blur(YB_MORT, 1.5)
del _yd, _yh
K.log(f'brick scan: course {COURSE_PX}px -> tile {YB_T:.3f} m')

# real crack network (worn_cracked_plaster): strength of dark crack lines
_x = scan('worn_cracked_plaster', 'diff').mean(-1)
_xc = gclose(_x, 7)
XR = rank(blur(np.clip(_xc - _x, 0, None), 1.0)); del _x, _xc
XTILE, XOFF = 1.5, (0.13, 0.61)

# paint / no-paint shapes of cracked_concrete_wall (flake and chip outlines)
_cd = scan('cracked_concrete_wall', 'diff')
CEXP = blur(rank(1.5 * (_cd.max(-1) - _cd.min(-1)) + 0.8 - _cd.mean(-1)), 2.0)   # paint (low) .. bare plaster (high)
del _cd
CTILE, COFF = 1.3, (0.21, 0.37)


# ------------------------------------------------------------------ the plaster loss (canvas)
def loss_masks():
    K.log('loss masks')
    X, Z = canvas_xy()
    dp = scan('damaged_plaster', 'disp', True)
    dp = gclose(dp, 25)                                    # fill its brick joints: keep the plaster terraces
    F = rank(blur(dp - blur(dp, 140), 3.5)); del dp
    Fc = sample(F, X, Z, 1.55, (0.08, 0.52)); del F
    rb = scan('rough_plaster_broken', 'disp', True)
    R = rank(rb - blur(rb, 10)); del rb
    Rc = sample(R, X, Z, 0.55, (0.3, 0.7)); del R
    blobs = [(HX, HZ, 0.40, 0.25, -14, 1.00), (HX - 0.27, HZ + 0.17, 0.15, 0.10, 10, 0.80),
             (HX + 0.27, HZ - 0.15, 0.17, 0.11, -32, 0.85), (HX + 0.06, HZ + 0.22, 0.12, 0.07, 0, 0.75),
             (HX - 0.12, HZ - 0.20, 0.11, 0.06, 5, 0.70),
             (0.80, 1.43, 0.085, 0.06, 25, 0.80), (1.79, 0.64, 0.06, 0.04, -10, 0.72)]
    Zn = np.zeros_like(X)
    for bx, bz, sx, sz, rot, amp in blobs:
        a = math.radians(rot); dx = X - bx; dz = Z - bz
        u = (dx * math.cos(a) + dz * math.sin(a)) / sx; v = (-dx * math.sin(a) + dz * math.cos(a)) / sz
        Zn = np.maximum(Zn, amp * np.exp(-0.5 * (u * u + v * v) ** 1.25))
    lf = lowfreq(X.shape, 60, 3)
    score = 0.85 * Zn * (1 + 0.20 * lf) + 0.60 * (0.5 - Fc) + 0.12 * (0.5 - Rc)
    L1 = opening(closing(score > 0.60, 13), 11)                          # down to the brick
    L2 = opening(closing((score > 0.53) | morph(L1, 9, 'dil'), 9), 7)   # base coat bare (paint + skim gone)
    # the fine crumble of the break edges (rough_plaster_broken's own relief)
    L1 = opening((blur(L1.astype(F32), 3.0) + 0.40 * (Rc - 0.5)) > 0.5, 3)
    Rc2 = np.roll(Rc, (37, 91), (0, 1))
    L2 = opening(((blur(L2.astype(F32), 3.0) + 0.40 * (Rc2 - 0.5)) > 0.5) | morph(L1, 5, 'dil'), 3)
    small = L1[::4, ::4]
    lab = label(small)
    ids, inv, cnt = np.unique(lab.ravel(), return_inverse=True, return_counts=True)
    big = (ids < lab.size) & (cnt * 16 / DPX ** 2 > 0.005)
    keep = np.repeat(np.repeat(big[inv].reshape(small.shape), 4, 0), 4, 1)[:CHp, :CWp]
    L1 &= morph(keep, 9, 'dil')
    cexp = sample(CEXP, X, Z, CTILE, COFF)
    L3 = L2 | (morph(L2, 5, 'dil') & (Rc > 0.35)) | ((score > 0.49) & (cexp > 0.55))   # skim bare (paint gone)
    L3 = opening(L3, 3)
    # paint flaked off round it in the scan's own flake shapes
    pfl = (cexp > 1.0 - 0.40 * np.clip(blur(L3.astype(F32), 35) * 2.0, 0, 1)) & (cexp > 0.70)
    L3 = opening(L3 | pfl, 3)
    K.log('loss %.3f m2, base coat %.3f m2, skim %.3f m2' % tuple(m.sum() / DPX ** 2 for m in (L1, L2, L3)))
    return L1, L2, L3, Rc, Fc


# ------------------------------------------------------------------ cracks (panel space, routed along the hidden joints)
RH = 1024                                                    # routing grid
RPX, RPZ = RH / W, RH / H


def route_cost():
    X, Z = panel_xy(RH)
    m = sample(YB_MSOFT, X, Z, YB_T, YB_OFF)
    s = sample(XR, X, Z, XTILE, XOFF)
    return (1.0 + 4.5 * (1 - np.clip(m * 1.6, 0, 1)) ** 2 + 2.2 * (1 - s) ** 2).astype(np.float64)


def r2p(r, c): return ((c + 0.5) / RPX, H - (r + 0.5) / RPZ)
def p2r(x, z): return (int(np.clip(round((H - z) * RPZ - 0.5), 0, RH - 1)), int(np.clip(round(x * RPX - 0.5), 0, RH - 1)))


def route(cost, pts, pad=0.06, stay=0.0015):
    out = []
    for (x0, z0), (x1, z1) in zip(pts[:-1], pts[1:]):
        a = p2r(x0, z0); b = p2r(x1, z1)
        r0 = max(0, min(a[0], b[0]) - int(pad * RPZ)); r1 = min(RH - 1, max(a[0], b[0]) + int(pad * RPZ))
        c0 = max(0, min(a[1], b[1]) - int(pad * RPX)); c1 = min(RH - 1, max(a[1], b[1]) + int(pad * RPX))
        sub = cost[r0:r1 + 1, c0:c1 + 1].copy()
        rr, cc = np.mgrid[r0:r1 + 1, c0:c1 + 1]
        d = np.array([b[0] - a[0], b[1] - a[1]], float); L = max(np.hypot(*d), 1)
        dist = np.abs((rr - a[0]) * d[1] - (cc - a[1]) * d[0]) / L
        sub += stay * dist ** 2
        p = dijkstra(sub, (a[0] - r0, a[1] - c0), (b[0] - r0, b[1] - c0))
        q = [r2p(pr + r0, pc + c0) for pr, pc in p]
        out += q if not out else q[1:]
    return smooth_path(out, 3)


def arclen(pts): return np.r_[0, np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]


def width_profile(pts, w0, w1, r, wmid=None, taper=True):
    """crack width along its length: tapering ends, uneven in between (wide runs, near-closed stretches)."""
    s = arclen(pts); t = s / max(s[-1], 1e-6)
    base = w0 + (w1 - w0) * t if wmid is None else np.interp(t, [0, 0.5, 1], [w0, wmid, w1])
    n = np.zeros_like(s)
    for lam, a in ((0.03, 0.25), (0.08, 0.35), (0.2, 0.45), (0.5, 0.3)):
        n += a * r.normal() * np.sin(s * TAU / lam + r.uniform(0, TAU))
    w = base * np.exp(0.65 * n)
    end = np.minimum(ss(0, 0.06, s), ss(0, 0.06, s[-1] - s)) if taper else np.ones_like(s)   # ends close to a hairline
    return np.maximum(w * (0.15 + 0.85 * end), 0.00012)


def make_cracks():
    K.log('routing cracks')
    cost = route_cost()
    rc = np.random.default_rng(2718)
    cracks = []
    main_a = route(cost, [(0.13, 2.31), (0.42, 1.96), (0.80, 1.47), (1.02, 1.21)])
    main_b = route(cost, [(1.45, 0.86), (1.68, 0.62), (1.86, 0.30), (1.93, 0.09)])
    mid = route(cost, [(1.02, 1.21), (1.22, 1.02), (1.45, 0.86)], pad=0.05)
    cracks.append((main_a, width_profile(main_a, 0.0002, 0.0042, rc, 0.0018)))
    cracks.append((mid, width_profile(mid, 0.0030, 0.0030, rc, 0.0034, taper=False)))
    cracks.append((main_b, width_profile(main_b, 0.0040, 0.00015, rc, 0.0016)))
    # second big crack up to the right (the blast opened the wall in two directions)
    up = route(cost, [(1.50, 1.18), (1.70, 1.52), (1.86, 1.86), (1.97, 2.12)])
    cracks.append((up, width_profile(up, 0.0030, 0.00015, rc, 0.0011)))
    # branches off the main cracks and short radial cracks off the loss
    for src, k, ang, L, w in ((main_a, 0.30, -35, 0.30, 0.0008), (main_a, 0.62, 40, 0.22, 0.0007),
                              (main_b, 0.35, 38, 0.26, 0.0009), (main_b, 0.55, -30, 0.18, 0.0005),
                              (up, 0.40, -42, 0.20, 0.0006), (main_a, 0.82, -55, 0.14, 0.0010)):
        i = int(k * (len(src) - 1)); p0 = src[i]
        dv = src[min(i + 12, len(src) - 1)] - src[max(i - 12, 0)]; dv /= np.linalg.norm(dv) + 1e-9
        a = math.radians(ang); d2 = np.array([dv[0] * math.cos(a) - dv[1] * math.sin(a), dv[0] * math.sin(a) + dv[1] * math.cos(a)])
        mid_ = p0 + d2 * L * 0.5 + rc.normal(0, 0.02, 2); p1 = p0 + d2 * L + rc.normal(0, 0.03, 2)
        p1 = np.clip(p1, [0.06, 0.06], [W - 0.06, H - 0.06])
        br = route(cost, [tuple(p0), tuple(mid_), tuple(p1)], pad=0.04)
        wp = width_profile(br, w, 0.00012, rc); wp[:3] = np.maximum(wp[:3], w)
        cracks.append((br, wp))
    for (x0, z0, x1, z1, w) in ((0.95, 0.93, 0.76, 0.80, 0.0009), (1.10, 0.80, 1.05, 0.58, 0.0007),
                                (1.62, 1.08, 1.83, 1.12, 0.0008), (0.98, 1.10, 0.80, 1.18, 0.0006)):
        br = route(cost, [(x0, z0), (x1, z1)], pad=0.03)
        wp = width_profile(br, w, 0.00012, rc); wp[:3] = np.maximum(wp[:3], w)
        cracks.append((br, wp))
    K.log(f'{len(cracks)} cracks')
    return cracks


def draw(cracks, scale, shape, to_px, extra=0.0, ss_=3):
    """coverage of the cracks (widths in metres) on a grid; extra metres added to the width (bands)."""
    im = Image.new('L', (shape[1] * ss_, shape[0] * ss_), 0); dr = ImageDraw.Draw(im)
    for pts, w in cracks:
        q = [to_px(p) for p in pts]
        for k in range(len(q) - 1):
            if w[k] <= 0: continue
            ww = (w[k] + extra) * scale * ss_
            if ww < 0.35: continue
            dr.line([(q[k][0] * ss_, q[k][1] * ss_), (q[k + 1][0] * ss_, q[k + 1][1] * ss_)], fill=255, width=max(1, int(round(ww))))
            rad = ww / 2
            dr.ellipse([q[k][0] * ss_ - rad, q[k][1] * ss_ - rad, q[k][0] * ss_ + rad, q[k][1] * ss_ + rad], fill=255)
    return np.asarray(im.resize((shape[1], shape[0]), Image.BOX)).astype(F32) / 255


def px_panel(p): return (p[0] * PPX, (H - p[1]) * PPZ)
def px_canvas(p): return ((p[0] - CX0) * DPX, (CZ0 + CHp / DPX - p[1]) * DPX)


# ------------------------------------------------------------------ flakes still hanging at the loss edge
def pick_flakes(L2):
    """hinge points on the loss's upper and side edges, each with its own real flake outline."""
    rf = np.random.default_rng(99)
    sm = blur(L2.astype(F32), 6)
    gy, gx = np.gradient(sm)
    edge = L2 & ~morph(L2, 3, 'ero')
    er, ec = np.nonzero(edge[::3, ::3]); er = er * 3; ec = ec * 3
    keep = edge[er, ec]; er, ec = er[keep], ec[keep]
    nx = gx[er, ec]; nz = -gy[er, ec]; nn = np.hypot(nx, nz) + 1e-9; nx = nx / nn; nz = nz / nn   # inward (into the loss)
    X = CX0 + (ec + 0.5) / DPX; Z = CZ0 + CHp / DPX - (er + 0.5) / DPX
    ok = (np.hypot((X - HX) / 0.55, (Z - HZ) / 0.38) < 1.0) & ((nz < -0.55) | (np.abs(nx) > 0.75))
    deep = np.array([L2[min(max(int(r - nz_ * 0.06 * DPX), 0), CHp - 1), min(max(int(c + nx_ * 0.06 * DPX), 0), CWp - 1)]
                     for r, c, nx_, nz_ in zip(er, ec, nx, nz)], bool)
    ok &= deep
    cand = np.nonzero(ok)[0]; rf.shuffle(cand)
    picks = []
    for i in cand:
        p = np.array([X[i], Z[i]])
        if all(np.linalg.norm(p - q['p']) > 0.12 for q in picks):
            picks.append({'p': p, 'n': np.array([nx[i], nz[i]]), 'top': bool(nz[i] < -0.55)})
        if len(picks) >= 6: break
    # outlines: paint islands of the flake-shape scan, 4.5-10 cm
    S = CEXP.shape[0]; ppm = S / CTILE
    shapes = []
    tries = 0
    while len(shapes) < len(picks) and tries < 600:
        tries += 1
        win = int(0.16 * ppm)
        r0 = int(rf.integers(0, S - win)); c0 = int(rf.integers(0, S - win))
        sub = CEXP[r0:r0 + win, c0:c0 + win][::2, ::2] < rf.uniform(0.32, 0.48)
        sub = opening(sub, 3)
        lab = label(sub)
        ctr = lab[sub.shape[0] // 2, sub.shape[1] // 2]
        if ctr >= lab.size: continue
        m = lab == ctr
        if m[0].any() or m[-1].any() or m[:, 0].any() or m[:, -1].any(): continue
        rr, cc = np.nonzero(m)
        ext = max(np.ptp(rr), np.ptp(cc)) * 2 / ppm
        area = m.sum() * 4 / ppm ** 2
        if not (0.045 < ext < 0.10 and area > 0.0011): continue
        shapes.append((m[rr.min():rr.max() + 1, cc.min():cc.max() + 1], 2 / ppm))
    for q, (m, pm) in zip(picks, shapes):
        q['mask'] = m; q['pm'] = pm
        q['thick'] = float(rf.choice([0.0035, 0.006, 0.010, 0.013]))
        q['a0'] = math.radians(rf.uniform(18, 32) if q['top'] else rf.uniform(10, 24))
        q['curl'] = float(rf.uniform(0.8, 2.6))
        q['uvoff'] = (float(rf.uniform(0.0, 0.5)), float(rf.uniform(0.0, 0.45)))
    picks = [q for q in picks if 'mask' in q]
    K.log(f'flakes: {len(picks)} ' + ', '.join('%.2f,%.2f' % tuple(q['p']) for q in picks))
    return picks


def flake_frame(q):
    """hinge at q['p'] on the front plane; v runs inwards (into the loss), u along the edge."""
    n = np.array([q['n'][0], 0.0, q['n'][1]]); t = np.array([-n[2], 0.0, n[0]])
    return n, t


def flake_footprint(q):
    m, pm = q['mask'], q['pm']
    n, t = flake_frame(q)
    rr, cc = np.nonzero(m)
    v = (rr + 0.5) * pm; u = (cc + 0.5 - m.shape[1] / 2) * pm
    return q['p'][0] + u * t[0] + v * n[0], q['p'][1] + u * t[2] + v * n[2]


def flake_mesh(q, idx):
    m, pm = q['mask'], q['pm']
    cell = 0.0034
    k = max(1, int(round(cell / pm)))
    h_, w_ = m.shape
    mm = np.zeros(((h_ + k - 1) // k, (w_ + k - 1) // k), bool)
    for i in range(mm.shape[0]):
        for j in range(mm.shape[1]):
            mm[i, j] = m[i * k:(i + 1) * k, j * k:(j + 1) * k].mean() > 0.45
    cs = pm * k
    bm = bmesh.new()
    vid = {}

    def V(i, j):
        if (i, j) not in vid:
            vid[(i, j)] = bm.verts.new(((j - mm.shape[1] / 2) * cs, 0.0, i * cs))   # (u, w, v)
        return vid[(i, j)]
    for i in range(mm.shape[0]):
        for j in range(mm.shape[1]):
            if mm[i, j]:
                bm.faces.new((V(i, j), V(i, j + 1), V(i + 1, j + 1), V(i + 1, j)))
    # keep only the biggest piece (cells joined at a corner only would make a bow-tie)
    bm.faces.ensure_lookup_table()
    seen, parts = set(), []
    for f in bm.faces:
        if f in seen: continue
        st, comp = [f], []
        seen.add(f)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        parts.append(comp)
    parts.sort(key=len)
    for comp in parts[:-1]:
        bmesh.ops.delete(bm, geom=comp, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    rq = np.random.default_rng(500 + idx)
    for _ in range(4):
        new = {}
        for v in bm.verts:
            if not v.is_boundary: continue
            nb = [e.other_vert(v) for e in v.link_edges if e.is_boundary]
            if len(nb) == 2: new[v] = v.co * 0.5 + (nb[0].co + nb[1].co) * 0.25
        for v, c in new.items(): v.co = c
    for v in bm.verts:
        if v.is_boundary:
            v.co.x += rq.normal(0, cs * 0.15); v.co.z += rq.normal(0, cs * 0.15)
    for f in bm.faces:
        if f.normal.y > 0: f.normal_flip()
    front = list(bm.faces)
    ext = bmesh.ops.extrude_face_region(bm, geom=front)
    nv = [g for g in ext['geom'] if isinstance(g, bmesh.types.BMVert)]
    th = q['thick']
    for v in nv: v.co.y = th * (1 + rq.normal(0, 0.12))
    bmesh.ops.delete(bm, geom=[], context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uvl = bm.loops.layers.uv.new('UVMap')
    S_U, S_V = 0.40, 0.20
    ou, ov = q['uvoff']
    for f in bm.faces:
        for l in f.loops:
            co = l.vert.co
            if f.normal.y < -0.5:            # paint face
                l[uvl].uv = (ou + (co.x + 0.06) / S_U * 0.45, 0.52 + (ov + co.z / S_V * 0.45) * 0.46)
            elif f.normal.y > 0.5:           # back: base coat that lay on the brick
                l[uvl].uv = (ou + (co.x + 0.06) / S_U * 0.45, 0.02 + (ov + co.z / S_V * 0.45) * 0.46)
            else:                            # break edge
                l[uvl].uv = (ou + (co.x + co.z * 0.7 + 0.06) / S_U * 0.45, 0.02 + (ov + co.y * 8.0) * 0.46)
    n, t = flake_frame(q)
    yv = np.array([0.0, 1.0, 0.0])
    vs = np.linspace(0, 0.2, 401); ang = q['a0'] + q['curl'] * vs
    dirs = np.cos(ang)[:, None] * n[None] - np.sin(ang)[:, None] * yv[None]
    cen = np.r_[[np.zeros(3)], np.cumsum(dirs[:-1] * (vs[1] - vs[0]), 0)]
    P = np.array([q['p'][0], 0.0, q['p'][1]])
    for v in bm.verts:
        u, w, vv = v.co.x, v.co.y, v.co.z
        i = int(np.clip(vv / 0.2 * 400, 0, 400))
        a = ang[i]
        mvec = np.cos(a) * yv + np.sin(a) * n
        v.co = Vector(P + cen[i] + u * t + w * mvec)
    me = bpy.data.meshes.new(f'flake{idx}'); bm.to_mesh(me); bm.free()
    me.materials.append(K._mats['flake'])
    for p in me.polygons: p.use_smooth = False
    ob = bpy.data.objects.new(f'flake{idx}', me); bpy.context.collection.objects.link(ob)
    return ob


# ------------------------------------------------------------------ damage canvas: colour, depth, normal
def make_damage(L1, L2, L3, Rc, cracks, flakes):
    K.log('damage canvas')
    X, Z = canvas_xy()
    gap = draw(cracks, DPX, (CHp, CWp), px_canvas)
    brick = sample(YB_DIFF, X, Z, YB_T, YB_OFF)
    bl = lum(brick)[..., None]
    buff = np.array([0.78, 0.66, 0.50], F32)
    brick = np.clip((brick * 0.62 + bl * buff / buff.mean() * 0.38) * 1.02, 0, 1)
    mort = sample(YB_MSOFT, X, Z, YB_T, YB_OFF)
    bd = sample(YB_DISP, X, Z, YB_T, YB_OFF)
    base = sample(grade(scan('rough_plasterbrick_05', 'diff'), np.array([0.66, 0.61, 0.53], F32), 0.6), X, Z, 1.0, (0.4, 0.1))
    pdh = sample(scan('rough_plasterbrick_05', 'disp', True), X, Z, 1.0, (0.4, 0.1))
    skim = sample(grade(scan('Plaster001', 'Color'), np.array([0.85, 0.83, 0.78], F32), 0.7), X, Z, 1.0, (0.2, 0.6))
    paint = sample(grade(scan('PaintedPlaster017', 'Color'), PLASTER, 0.5), X, Z, 1.2, (0.1, 0.3))
    prox = blur((~L1).astype(F32), 20)
    resid = L1 & (((mort > 0.5) & (prox + 0.3 * (Rc - 0.5) > 0.16)) | (prox + 0.45 * (Rc - 0.5) > 0.40))
    resid = opening(resid, 3)
    w1 = np.clip(blur(L1.astype(F32), 1.3), 0, 1); w2 = np.clip(blur(L2.astype(F32), 1.3), 0, 1)
    w3 = np.clip(blur(L3.astype(F32), 1.0), 0, 1); wr = np.clip(blur(resid.astype(F32), 1.3), 0, 1)
    lerp = lambda a, b, t: a + (b - a) * (t[..., None] if a.ndim == 3 else t)
    col = lerp(lerp(lerp(paint, skim, w3), base, w2), lerp(brick, base * 0.97, wr), w1)
    del brick, paint
    d1 = 0.0192 + 0.0026 * (1 - bd) + 0.0045 * np.clip(mort * 1.4 - 0.2, 0, 1)
    d2 = 0.0042 + 0.0030 * (1 - pdh) + 0.004 * ss(0.0, 0.5, blur(L1.astype(F32), 14))
    d1 = d1 + (np.minimum(d1, 0.0180 + 0.002 * (1 - pdh)) - d1) * wr
    dep = lerp(lerp(0.00045 * w3, d2, w2), d1, w1).astype(F32)
    jm = morph((mort > 0.55) & (blur(gap, 2) > 0.02), 3, 'dil')          # in the brick: only along the joints
    gap = np.where(L1, np.maximum(gap, 0.6 * (blur(gap, 6) > 0.03)) * jm, gap)
    dep += 0.0018 * gap * (~L1) + 0.0035 * gap * L1
    db = blur(dep, 1.6)
    grad = np.hypot(*np.gradient(db)) * DPX
    fw = ss(0.6, 1.5, grad) * w2
    col = lerp(col, base * 0.45 + skim * (0.42 + 0.12 * Rc[..., None]), fw)
    skl = np.clip(blur((L3 & ~L2 & morph(L2, 5, 'dil')).astype(F32), 1.0), 0, 1)
    col = lerp(col, skim * 0.96, skl)
    cav = np.clip((dep - blur(dep, 8)) / 0.008, 0, 1) * (0.4 + 0.8 * Rc)
    occ = np.clip((dep - blur(dep, 30)) / 0.012, 0, 1) * L1
    over = np.roll(blur((dep < 0.012).astype(F32), 7), int(0.010 * DPX), axis=0) * L1
    col *= (1 - 0.18 * cav ** 0.8 - 0.14 * occ - 0.16 * over)[..., None]
    fsh = np.zeros((CHp, CWp), F32)
    for q in flakes:
        fx, fz = flake_footprint(q)
        r, c = c2rc(fx, fz); r = np.clip(r.astype(int), 0, CHp - 1); c = np.clip(c.astype(int), 0, CWp - 1)
        fsh[r, c] = 1
    fsh = np.clip(blur(fsh, 9) * 1.6, 0, 1) * blur(L2.astype(F32), 3)
    col *= (1 - 0.35 * fsh)[..., None]
    up = np.clip(-np.gradient(blur(dep, 1.5), axis=0) * DPX * 1.2, 0, 1)
    low = ss(0.10, -0.25, Z - HZ)
    veil = (0.06 + 0.05 * lowfreq(X.shape, 25, 5)) * L2 + 0.14 * low * L1
    dust = np.clip(veil + 0.75 * up * L2 + 0.25 * (L3 & ~L2), 0, 0.8)
    dcol = np.array([0.80, 0.78, 0.73], F32)
    col = col * (1 - 0.55 * dust[..., None]) + dcol * 0.55 * dust[..., None]
    xd = sample(scan('worn_cracked_plaster', 'diff'), X, Z, XTILE, XOFF)
    cv = np.clip(gap * 1.3, 0, 1)[..., None]
    col = col * (1 - cv) + (xd * 0.33 + 0.10) * cv
    col = np.clip(col, 0.05, 0.93).astype(F32)
    hp = dep - blur(dep, STEP * 0.8)
    nh = normal_map(-hp, 1 / DPX, 0.9)
    bn = sample(to_n(scan('yellow_brick', 'nor_gl')), X, Z, YB_T, YB_OFF)
    pn = sample(to_n(scan('rough_plasterbrick_05', 'nor_gl')), X, Z, 1.0, (0.4, 0.1))
    an = soften(sample(to_n(scan('PaintedPlaster017', 'NormalGL')), X, Z, 1.2, (0.1, 0.3)), 0.45)
    sn = lerp(lerp(an, pn, w2), lerp(bn, pn, wr), w1)
    sn = sn / np.linalg.norm(sn, axis=-1, keepdims=True)
    nrm = nblend(nh, sn, 0.8)
    opaque = L3 | (gap > 0.08)
    return col, dep, nrm, opaque


# ------------------------------------------------------------------ panel: cracks, crazing, chips, dust below
def to_panel(a, resample=Image.BILINEAR):
    pw, ph_ = int(round(CWp / DPX * PPX)), int(round(CHp / DPX * PPZ))
    ar = np.asarray(Image.fromarray(a.astype(np.float32), 'F').resize((pw, ph_), resample))
    out = np.zeros((NP, NP), F32)
    rs = int(round((H - (CZ0 + CHp / DPX)) * PPZ)); cs = int(round(CX0 * PPX))
    ra, ca = max(0, -rs), max(0, -cs); rb, cb = min(ph_, NP - rs), min(pw, NP - cs)
    out[rs + ra:rs + rb, cs + ca:cs + cb] = ar[ra:rb, ca:cb]
    return out


def make_panel(dcol, dop, L2, cracks):
    K.log('panel canvas')
    X, Z = panel_xy()
    gap = draw(cracks, PPX, (NP, NP), px_panel)
    near = draw(cracks, PPX, (NP, NP), px_panel, extra=0.0035)
    wide = draw([(p, np.where(w > 0.0016, w, 0)) for p, w in cracks], PPX, (NP, NP), px_panel, extra=0.006)
    cexp = sample(CEXP, X, Z, CTILE, COFF)
    paint = sample(grade(scan('PaintedPlaster017', 'Color'), PLASTER, 0.5), X, Z, 1.2, (0.1, 0.3))
    skim = sample(grade(scan('Plaster001', 'Color'), np.array([0.85, 0.83, 0.78], F32), 0.7), X, Z, 1.0, (0.2, 0.6))
    chips = opening((wide > 0.3) & (cexp > 0.70) & ~(gap > 0.5), 3)
    S = sample(XR, X, Z, XTILE, XOFF)
    L2p = to_panel(L2.astype(F32)) > 0.5
    pl = np.clip(blur(L2p.astype(F32), 50), 0, None); pl /= max(pl.max(), 1e-6)
    pm = np.clip(blur(near, 25), 0, None); pm /= max(pm.max(), 1e-6)
    want = np.clip(0.07 * pl ** 1.3 + 0.05 * pm ** 1.5, 0, 0.12) * (0.5 + rank(lowfreq((NP, NP), 40, 11)))
    ridge = (((S >= np.roll(S, 1, 1)) & (S >= np.roll(S, -1, 1))) | ((S >= np.roll(S, 1, 0)) & (S >= np.roll(S, -1, 0))))
    craze = (S > 1 - want) & ridge
    craze &= blur(craze.astype(F32), 1.2) > 0.16
    src = blur(L2p.astype(F32), 6) > 0.3
    fall = np.zeros((NP, NP), F32); acc = np.zeros(NP, F32)
    for r in range(NP):
        acc = np.maximum(acc * 0.9965, src[r].astype(F32)); fall[r] = acc
    fall = blur(fall, 14) * (1 - src)
    floor = ss(0.14, 0.0, Z) * ss(0.55, 0.85, X) * ss(1.95, 1.65, X)
    dustd = np.clip(0.50 * fall * (1 + 0.5 * lowfreq((NP, NP), 30, 21)) + 0.65 * floor * (1 + 0.6 * lowfreq((NP, NP), 18, 23)), 0, 1)
    dustd *= ss(1.75, 1.45, Z)                     # (the blurs wrap round: nothing above the loss)
    grain = rank(sample(scan('rough_plasterbrick_05', 'disp', True), X, Z, 0.7, (0.6, 0.2)))
    speck = dustd ** 1.2 > grain * 0.95 + 0.03
    dcl = np.array([0.80, 0.78, 0.73], F32)
    col = paint.copy()
    col = np.where(chips[..., None], skim, col)
    k = np.clip(0.18 + 0.35 * dustd, 0, 0.5)[..., None]
    col = np.where(speck[..., None], col * (1 - k) + dcl * k, col)
    xd = sample(scan('worn_cracked_plaster', 'diff'), X, Z, XTILE, XOFF)
    col = np.where(craze[..., None], col * 0.72 + xd * 0.08, col)
    cv = np.clip(gap * 1.15, 0, 1)[..., None]
    col = col * (1 - cv) + (xd * 0.33 + 0.10) * cv
    opaque = chips | craze | speck | (gap > 0.08)
    dc = np.stack([to_panel(dcol[..., c]) for c in range(3)], -1)
    dmask = to_panel(dop.astype(F32)) > 0.5
    col = np.where(dmask[..., None], dc, col)
    opaque |= dmask
    col = np.where(opaque[..., None], np.clip(col, 0.05, 0.93), np.array([0.6, 0.58, 0.55], F32))
    hgt = -0.0016 * blur(gap, 0.7) - 0.00035 * chips - 0.00015 * craze
    nrm = normal_map(hgt, 1 / PPX, 0.8)
    an = soften(sample(to_n(scan('PaintedPlaster017', 'NormalGL')), X, Z, 1.2, (0.1, 0.3)), 0.45)
    nrm = nblend(nrm, an, 0.7)
    K.log('panel opaque %.1f%%' % (100 * opaque.mean()))
    return col, opaque, nrm


def make_flake_tex():
    """1024 x 1024: top half the paint face, bottom half the back (base coat that lay on the brick)."""
    n = 1024
    paint = grade(scan('PaintedPlaster017', 'Color'), PLASTER, 0.5)
    top = np.asarray(Image.fromarray(u8(paint[:1024, :2048])).resize((n, n // 2), Image.BILINEAR)).astype(F32) / 255
    base = grade(scan('rough_plasterbrick_05', 'diff'), np.array([0.60, 0.56, 0.49], F32), 0.6)
    bot = np.asarray(Image.fromarray(u8(base[:1024, :2048])).resize((n, n // 2), Image.BILINEAR)).astype(F32) / 255
    img = np.concatenate([top * 0.98 + 0.01, bot], 0)                      # image row 0 = v 1: top half = paint
    pn = to_n(scan('PaintedPlaster017', 'NormalGL')); bn = to_n(scan('rough_plasterbrick_05', 'nor_gl'))
    tn = np.asarray(Image.fromarray(u8(pn[:1024, :2048] * 0.5 + 0.5)).resize((n, n // 2)))
    bnn = np.asarray(Image.fromarray(u8(bn[:1024, :2048] * 0.5 + 0.5)).resize((n, n // 2)))
    return img, np.concatenate([tn, bnn], 0)


# ------------------------------------------------------------------ mesh: heightfield over the canvas, flat panel round it
def build_mesh(dep, dop):
    dg = blur(dep, STEP * 0.5)
    nr, nc = CHp // STEP + 1, CWp // STEP + 1
    verts, puv, duv = [], [], []
    for i in range(nr):
        for j in range(nc):
            r = min(i * STEP, CHp - 1); c = min(j * STEP, CWp - 1)
            x = CX0 + j * STEP / DPX; z = CZ0 + CHp / DPX - i * STEP / DPX
            d = float(dg[r, c])
            if i in (0, nr - 1) or j in (0, nc - 1) or d < 0.0008: d = 0.0
            verts.append((x, d, z)); puv.append((x / W, z / H)); duv.append((j * STEP / CWp, 1 - i * STEP / CHp))
    faces, fm = [], []
    for i in range(nr - 1):
        for j in range(nc - 1):
            a = i * nc + j
            q = (a, a + nc, a + nc + 1, a + 1)
            r0, c0 = i * STEP, j * STEP
            dmax = max(verts[k][1] for k in q)
            use_d = dmax > 0.0 or dop[r0:r0 + STEP, c0:c0 + STEP].any()
            faces.append(q); fm.append('dmg' if use_d else 'crack')
    x0, x1 = verts[0][0], verts[nc - 1][0]; z1, z0 = verts[0][2], verts[-1][2]
    for (xa, xb, za, zb) in ((0, W, z1, H), (0, W, 0, z0), (0, x0, z0, z1), (x1, W, z0, z1)):
        k = len(verts)
        for (x, z) in ((xa, za), (xb, za), (xb, zb), (xa, zb)):
            verts.append((x, 0.0, z)); puv.append((x / W, z / H)); duv.append((0, 0))
        faces.append((k, k + 1, k + 2, k + 3)); fm.append('crack')
    me = bpy.data.meshes.new('crackwall'); me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name='UVMap')
    keys = ['crack', 'dmg']
    for k in keys: me.materials.append(K._mats[k])
    for p, m in zip(me.polygons, fm):
        p.material_index = keys.index(m)
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index
            uvl.data[li].uv = duv[vi] if m == 'dmg' else puv[vi]
    me.validate(); me.update()
    bm = bmesh.new(); bm.from_mesh(me)
    for f in bm.faces:
        if f.normal.y > 0: f.normal_flip()
    flat = [f for f in bm.faces if all(abs(v.co.y) < 1e-7 for v in f.verts)]
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.2), use_dissolve_boundaries=False,
                             verts=list({v for f in flat for v in f.verts}), edges=list({e for f in flat for e in f.edges}),
                             delimit={'MATERIAL', 'UV'})
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(me); bm.free(); me.update()
    for p in me.polygons:                 # flat faces flat-shaded: their long slivers must not take the slopes' normals
        p.use_smooth = any(abs(me.vertices[v].co.y) > 1e-7 for v in p.vertices)
    ob = bpy.data.objects.new('crackwall', me); bpy.context.collection.objects.link(ob)
    return ob


# ------------------------------------------------------------------ preview: dim room, window light, plain painted wall
def wall_preview(views=('front', 'close', 'grazing')):
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    ys = []
    for o in obs:
        for v in o.data.vertices: ys.append(round((o.matrix_world @ v.co).y, 4))
    vals, cnt = np.unique(np.array(ys), return_counts=True)
    yf = float(vals[np.argmax(cnt)])                    # the flat panel = the wall's face
    x0, z0 = -W / 2, 0.0
    sc = bpy.context.scene
    sc.cycles.samples = int(os.environ.get('CW_SAMPLES', '96'))
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX'
    wd = bpy.data.worlds.new('room'); sc.world = wd; wd.use_nodes = True
    wd.node_tree.nodes['Background'].inputs['Color'].default_value = (0.42, 0.40, 0.37, 1)
    wd.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.10
    yw = yf + 0.0003
    S = 3.5
    vs = [(x0, z0), (x0 + W, z0), (x0 + W, H), (x0, H)]
    outer = [(-S, 0.0), (S, 0.0), (S, 3.0), (-S, 3.0)]
    V = [(x, yw, z) for x, z in vs + outer]
    F = [(0, 3, 2, 1), (4, 0, 1, 5), (5, 1, 2, 6), (6, 2, 3, 7), (7, 3, 0, 4)]
    me = bpy.data.meshes.new('wall'); me.from_pydata(V, [], F)
    uvl = me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        for li in p.loop_indices:
            x, _, z = V[me.loops[li].vertex_index]
            uvl.data[li].uv = ((x - x0) / W, (z - z0) / H)
    wo = bpy.data.objects.new('wall', me); sc.collection.objects.link(wo)
    wm = bpy.data.materials.new('wall'); wm.use_nodes = True; nt = wm.node_tree; bs = nt.nodes['Principled BSDF']
    lin = [((float(c) + 0.055) / 1.055) ** 2.4 for c in PLASTER]
    bs.inputs['Base Color'].default_value = (*lin, 1); bs.inputs['Roughness'].default_value = 0.9
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(TEX, 'crack.png')); t.extension = 'CLIP'
    inv_ = nt.nodes.new('ShaderNodeMath'); inv_.operation = 'SUBTRACT'; inv_.inputs[0].default_value = 1.0
    nt.links.new(t.outputs['Alpha'], inv_.inputs[1])
    thr = nt.nodes.new('ShaderNodeMath'); thr.operation = 'GREATER_THAN'; thr.inputs[1].default_value = 0.55
    nt.links.new(inv_.outputs[0], thr.inputs[0]); nt.links.new(thr.outputs[0], bs.inputs['Alpha'])
    me.materials.append(wm)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, yf - 3.95, 0.0))
    fm = bpy.data.materials.new('floor'); fm.use_nodes = True
    fm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.20, 0.18, 0.16, 1)
    bpy.context.active_object.data.materials.append(fm)
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.1; ld.size_y = 1.4; ld.energy = 260
    ld.color = (1.0, 0.96, 0.90)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = Vector((-2.6, yf - 1.6, 1.7)); lo.rotation_euler = (Vector((0.2, yf, 1.1)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    fl = bpy.data.lights.new('fill', 'AREA'); fl.size = 3; fl.energy = 35
    fo = bpy.data.objects.new('fill', fl); sc.collection.objects.link(fo)
    fo.location = Vector((1.5, yf - 4.0, 2.2)); fo.rotation_euler = (Vector((0, yf, 1.2)) - fo.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    hx = x0 + HX; hz = HZ
    out = []
    for v in views:
        if v == 'front':
            sc.render.resolution_x, sc.render.resolution_y = 800, 864
            cam.data.lens = 35; look = Vector((0, yf, 1.25)); cam.location = look + Vector((0, -3.3, 0.05))
        elif v == 'close':
            sc.render.resolution_x, sc.render.resolution_y = 960, 780
            cam.data.lens = 50; look = Vector((hx, yf, hz)); cam.location = look + Vector((0.35, -1.25, 0.15))
        else:
            sc.render.resolution_x, sc.render.resolution_y = 960, 780
            cam.data.lens = 50; look = Vector((hx - 0.05, yf, hz + 0.05)); cam.location = look + Vector((0.62, -0.50, 0.22))
        cam.rotation_euler = (look - cam.location).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(K.PREVIEWS, f'{NAME}_wall_{v}.png'); sc.render.filepath = p
        bpy.ops.render.render(write_still=True); out.append(p)
    K.log('wall previews', out)
    return out


def review(paths):
    os.makedirs(REVIEW, exist_ok=True)
    font = ImageFont.load_default()
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 22)
    except Exception: pass
    fr = Image.open(paths[0]).convert('RGB'); cl = Image.open(paths[1]).convert('RGB'); gr = Image.open(paths[2]).convert('RGB')
    LW = 1100
    fr = fr.resize((LW, int(fr.height * LW / fr.width)))
    cl = cl.resize((LW // 2, int(cl.height * (LW // 2) / cl.width))); gr = gr.resize((LW // 2, int(gr.height * (LW // 2) / gr.width)))
    left = Image.new('RGB', (LW, fr.height + cl.height), (20, 20, 20))
    left.paste(fr, (0, 0)); left.paste(cl, (0, fr.height)); left.paste(gr, (LW // 2, fr.height))
    refs = [('yellow_brick (brick)', f'{CC0}/yellow_brick/2k/yellow_brick_diff_2k.jpg'),
            ('damaged_plaster (loss outline)', f'{CC0}/damaged_plaster/2k/damaged_plaster_diff_2k.jpg'),
            ('PaintedPlaster017 (paint)', f'{CC0}/PaintedPlaster017/2K-JPG/PaintedPlaster017_2K-JPG_Color.jpg'),
            ('rough_plasterbrick_05 (base coat)', f'{CC0}/rough_plasterbrick_05/2k/rough_plasterbrick_05_diff_2k.jpg'),
            ('worn_cracked_plaster (cracks)', f'{CC0}/worn_cracked_plaster/2k/worn_cracked_plaster_diff_2k.jpg'),
            ('cracked_concrete_wall (flakes)', f'{CC0}/cracked_concrete_wall/2k/cracked_concrete_wall_diff_2k.jpg'),
            ('rough_plaster_broken (edge)', f'{CC0}/rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg'),
            ('Plaster001 (skim, dust)', f'{CC0}/Plaster001/2K-JPG/Plaster001_2K-JPG_Color.jpg')]
    tw = 420; th = left.height // 4
    right = Image.new('RGB', (tw * 2, left.height), (20, 20, 20))
    d = ImageDraw.Draw(right)
    for i, (lab, p) in enumerate(refs):
        im = Image.open(p).convert('RGB'); s = min(im.size)
        im = im.crop((0, 0, int(s * 0.6), int(s * 0.6 * th / tw))).resize((tw - 6, th - 6))
        x, y = (i % 2) * tw + 3, (i // 2) * th + 3
        right.paste(im, (x, y))
        d.rectangle([x, y, x + tw - 6, y + 28], fill=(0, 0, 0)); d.text((x + 6, y + 3), lab, fill=(255, 255, 255), font=font)
    sheet = Image.new('RGB', (left.width + right.width, left.height), (20, 20, 20))
    sheet.paste(left, (0, 0)); sheet.paste(right, (left.width, 0))
    d = ImageDraw.Draw(sheet)
    d.rectangle([0, 0, 560, 30], fill=(0, 0, 0)); d.text((8, 3), 'furn_war_crack_wall: Cycles render of the .glb', fill=(255, 255, 255), font=font)
    out = os.path.join(REVIEW, f'{NAME}_vs_ref.jpg'); sheet.save(out, quality=88)
    K.log('review', out)


if __name__ == '__main__':
    if os.environ.get('CW_PREVIEW_ONLY') == '1':
        review(wall_preview())
        sys.exit(0)
    L1, L2, L3, Rc, Fc = loss_masks()
    if os.environ.get('CW_MASKS') == '1':
        Image.fromarray(u8(L1 * 0.33 + L2 * 0.33 + L3 * 0.34)).save('/tmp/cw/masks.png'); sys.exit(0)
    cracks = make_cracks()
    flakes = pick_flakes(L2)
    dcol, dep, dnrm, dop = make_damage(L1, L2, L3, Rc, cracks, flakes)
    pcol, popq, pnrm = make_panel(dcol, dop, L2, cracks)
    T = lambda f: os.path.join(TEX, f)
    for f in os.listdir(TEX): os.remove(T(f))
    Image.fromarray(u8(dcol)).save(T('damage.jpg'), quality=90)
    Image.fromarray(u8(dnrm * 0.5 + 0.5)).save(T('damage_n.jpg'), quality=92)
    Image.fromarray(np.concatenate([u8(pcol), u8(popq.astype(F32))[..., None]], -1), 'RGBA').save(T('crack.png'), optimize=True)
    Image.fromarray(u8(pnrm * 0.5 + 0.5)).save(T('crack_n.jpg'), quality=92)
    fimg, fn = make_flake_tex()
    Image.fromarray(u8(fimg)).save(T('flake.jpg'), quality=90); Image.fromarray(fn).save(T('flake_n.jpg'), quality=92)
    del pcol, pnrm, dnrm
    if os.environ.get('CW_TEX_ONLY') == '1': sys.exit(0)
    K.start()
    K.material('crack', alb=T('crack.png'), nrm=T('crack_n.jpg'), rough=0.85, cutout=True)
    K.material('dmg', alb=T('damage.jpg'), nrm=T('damage_n.jpg'), rough=0.92)
    K.material('flake', alb=T('flake.jpg'), nrm=T('flake_n.jpg'), rough=0.9)
    obs = [build_mesh(dep, dop)] + [flake_mesh(q, i) for i, q in enumerate(flakes)]
    size = K.finish(NAME, obs)
    K.log('glb MB %.2f' % (os.path.getsize(os.path.join(K.OUT, NAME + '.glb')) / 1e6))
