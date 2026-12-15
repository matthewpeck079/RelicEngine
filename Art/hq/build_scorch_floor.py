# furn_war_scorch_floor: the burn mark left on an indoor floor where a fire (a wooden chair and a sack of clothes) burned
# itself out after the rocket strike. A 2.2 m cut-out decal: a brown scorched fringe that breaks up into spots at its
# edge, a black crazed char layer inside it, and pale grey flaky ash gathered in the middle as real low heaps; a few
# charred bits of the chair and two burnt cloth scraps lie in and on the ash, sunk into it, ash banked against them.
#
# Round 2: every visible surface comes from CC0 photo scans (python3 /home/claude/cc0/cc0.py, /home/claude/cc0/assets):
#   burned_ground_01 (Poly Haven)      char colour and crumbs, the outline's blotches, the char normal map
#   mud_cracked_dry_03, mud_cracked_dry_riverbed_002 (Poly Haven)  the crazing: their real crack networks
#   flour + macro_flour (Poly Haven)   the ash body: powder colour (greyed) and its flaky relief
#   moon_dusted_01 (Poly Haven)        the fine grain of the soot film in the brown fringe
#   Leaking001/003/004/005 (ambientCG) real stain masks that break the fringe's outline into runs and spots
#   rough_wood + pine_bark (Poly Haven)  charred wood: grain from the wood, alligator plates from the bark
#   hessian_230, denim_fabric (Poly Haven)  the burnt cloth scraps
# Procedural noise is only used as blend masks and to deform shapes.
# Run: /home/claude/bvenv/bin/python Art/hq/build_scorch_floor.py [--tex | --geo | --review | --noreview]
import os, sys, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFont
import hq_kit as K
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

NAME = 'furn_war_scorch_floor'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'scorch_floor')
os.makedirs(TEX, exist_ok=True)
CC = '/home/claude/cc0/assets'
REVIEW = '/mnt/project-files/relic_shop/hq/review/%s_vs_ref.jpg' % NAME
SIZE = 2.2
HALF = SIZE / 2
ZD = 0.002                # decal base height above the floor
N = 2048                  # decal texture size
NH = 512                  # height-field / alpha raster


def rel(n): return os.path.join('Art', 'hq_textures', 'scorch_floor', n)


# ------------------------------------------------------------------------------------------------ image helpers
def load(p, size=None, gray=False):
    im = Image.open(os.path.join(CC, p)).convert('L' if gray else 'RGB')
    if size and im.size != (size, size): im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255.0


def sample(img, u, v):
    """Bilinear, wrapping sample of img (H, W[, C]) at texel coords u (x) and v (y) given in pixels."""
    H, W = img.shape[:2]
    x0 = np.floor(u).astype(np.int64); y0 = np.floor(v).astype(np.int64)
    fx = (u - x0)[..., None] if img.ndim == 3 else u - x0
    fy = (v - y0)[..., None] if img.ndim == 3 else v - y0
    x0 %= W; y0 %= H; x1 = (x0 + 1) % W; y1 = (y0 + 1) % H
    a = img[y0, x0] * (1 - fx) + img[y0, x1] * fx
    b = img[y1, x0] * (1 - fx) + img[y1, x1] * fx
    return (a * (1 - fy) + b * fy).astype(np.float32)


def blur(a, sigma):
    if a.ndim == 3: return np.dstack([blur(a[..., i], sigma) for i in range(a.shape[2])])
    fy = np.fft.fftfreq(a.shape[0])[:, None]; fx = np.fft.fftfreq(a.shape[1])[None, :]
    k = np.exp(-2 * (math.pi ** 2) * sigma * sigma * (fx * fx + fy * fy))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k)).astype(np.float32)


def vnoise(n, c, rng):
    g = rng.random((c, c)).astype(np.float32)
    x = np.arange(n) * c / n; i0 = np.floor(x).astype(int); f = x - i0; s = f * f * (3 - 2 * f)
    i1 = (i0 + 1) % c; i0 %= c
    r = g[:, i0] * (1 - s) + g[:, i1] * s
    return r[i0] * (1 - s)[:, None] + r[i1] * s[:, None]


def fbm(n, c, oct, rng):
    o = np.zeros((n, n), np.float32); a = 1; t = 0
    for k in range(oct):
        o += a * vnoise(n, min(n, c * 2 ** k), rng); t += a; a *= 0.5
    return o / t


def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def lum(c): return c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722


def lerp(a, b, t):
    if np.ndim(t) == 2 and (np.ndim(a) == 3 or np.ndim(b) == 3 or np.ndim(a) == 1 or np.ndim(b) == 1): t = t[..., None]
    return a * (1 - t) + b * t


def zn(a): return (a - a.mean()) / (a.std() + 1e-6)


def nmap_rgb(img): return img * 2 - 1


def nblend(a, b, wb=1.0):
    x = a[..., 0] + wb * b[..., 0]; y = a[..., 1] + wb * b[..., 1]; z = a[..., 2] * (1 + (b[..., 2] - 1) * wb)
    n = np.dstack([x, y, np.maximum(z, 0.05)]); return n / np.linalg.norm(n, axis=2, keepdims=True)


def nscale(n, s):
    m = np.dstack([n[..., 0] * s, n[..., 1] * s, n[..., 2]]); return m / np.linalg.norm(m, axis=2, keepdims=True)


def nnorm(n): return n / np.linalg.norm(n, axis=2, keepdims=True)


def h2n(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    n = np.dstack([-strength * dx, strength * dy, np.ones_like(h)])   # image rows go down: +y green up
    return n / np.linalg.norm(n, axis=2, keepdims=True)


def rot_uv(X, Y, ang, scale, ox, oy):
    a = math.radians(ang); ca, sa = math.cos(a), math.sin(a)
    return ((X * ca + Y * sa) + ox) * scale, ((-X * sa + Y * ca) + oy) * scale


def save_rgb(a, n, q=90):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(TEX, n), quality=q)


def save_n(n, name, q=92):
    save_rgb(n * 0.5 + 0.5, name, q)


def save_rgba(rgb, alpha, name):
    a = np.clip(alpha, 0, 1)
    rgb = np.where((a < 0.2)[..., None], blur(rgb, 6), rgb)
    out = np.dstack([np.clip(rgb, 0, 1), a])
    Image.fromarray((out * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(TEX, name), optimize=True)


_CLEAN = {}


def burned_clean():
    """burned_ground_01 with its dry pine needles removed (found by straw colour / brightness, filled from shifted
    copies of the surrounding char crumbs), in colour and normal map."""
    if 'd' in _CLEAN: return _CLEAN['d'], _CLEAN['n']
    d = load('burned_ground_01/2k/burned_ground_01_diff_2k.jpg')
    nr = load('burned_ground_01/2k/burned_ground_01_nor_gl_2k.jpg')
    bump = load('burned_ground_01/2k/burned_ground_01_bump_2k.jpg', gray=True)
    chroma = d.max(2) - d.min(2); L = lum(d)
    m = np.clip(ss(0.07, 0.14, chroma) * ss(0.16, 0.26, L) + ss(0.55, 0.75, bump) * ss(0.2, 0.3, L), 0, 1)
    m = np.clip(blur(m, 1.5) * 2.5, 0, 1)
    keep = 1 - m
    dc, nc, rem = d * keep[..., None], nr * keep[..., None], m.copy()
    for (oy, ox) in ((311, 157), (-523, 391), (733, -269), (-97, -811), (419, 613), (-677, -433), (887, 59), (171, -977)):
        kk = np.roll(keep, (oy, ox), (0, 1)); w = (rem * kk)[..., None]
        dc += np.roll(d, (oy, ox), (0, 1)) * w; nc += np.roll(nr, (oy, ox), (0, 1)) * w
        rem = rem * (1 - kk)
    num = blur(dc, 6); den = blur(1 - rem, 6)[..., None] + 1e-4
    dc += num / den * rem[..., None]; nc += blur(nc, 6) / den * rem[..., None]
    _CLEAN['d'], _CLEAN['n'] = dc.astype(np.float32), nc.astype(np.float32)
    return _CLEAN['d'], _CLEAN['n']


# ------------------------------------------------------------------------------------------------ layout
# x right, y away from the viewer, metres, angles in degrees. What's left of a wooden chair and a sack of clothes.
# wood: (kind, cx, cy, ang, L, W, T, burnt_end0, burnt_end1, seed)
WOOD = [
    ('plank', -0.06, 0.05, 21, 0.41, 0.086, 0.018, True, True, 11),      # seat board, burnt down at both ends
    ('spindle', 0.23, -0.11, 157, 0.34, 0.034, 0.034, True, False, 12),  # chair leg, its foot end still whole
    ('plank', 0.15, 0.24, -38, 0.19, 0.052, 0.015, True, True, 13),      # back slat stub
    ('plank', -0.31, -0.17, 63, 0.13, 0.044, 0.013, True, True, 14),     # small burnt stub
]
# a rail that fell across the seat board: one end on the ash, resting on the board: (cx, cy, ang, L, W, T, seed)
CROSS = (-0.07, 0.01, 66, 0.30, 0.036, 0.016, 15)
# charcoal lumps: (cx, cy, size)
CHUNKS = [(0.05, 0.14, 0.046), (-0.20, 0.17, 0.026), (0.32, 0.07, 0.052), (0.07, -0.24, 0.022), (-0.37, 0.03, 0.04),
          (-0.02, -0.33, 0.019), (0.33, 0.30, 0.024), (-0.15, 0.36, 0.021), (0.42, -0.18, 0.017), (0.11, 0.03, 0.016),
          (-0.27, -0.33, 0.015), (0.24, 0.45, 0.014)]
# burnt cloth: (cx, cy, ang, w, h, atlas cell 0 hessian / 1 denim)
CLOTH = [(-0.24, 0.20, 24, 0.27, 0.20, 0), (0.30, -0.27, -61, 0.14, 0.10, 1)]
# ash heaps: (cx, cy, rx, ry, ang, height)
HEAPS = [(0.03, 0.04, 0.36, 0.25, 22, 0.0125), (-0.27, 0.22, 0.19, 0.13, -30, 0.0055), (0.27, -0.14, 0.17, 0.11, 40, 0.005),
         (0.12, 0.33, 0.12, 0.09, 5, 0.0035), (-0.20, -0.25, 0.11, 0.08, 70, 0.003)]
# where the burning stuff spread: (centre, radii, angle) of each lobe of the burn
# the burn: one main area (centre, radii, angle) with two tongues where burning stuff rolled, all overlapping
SEEDS = [((0.02, 0.02), (0.88, 0.84), 22), ((-0.44, 0.42), (0.50, 0.42), -30), ((0.44, -0.46), (0.50, 0.38), 18)]


def world_grid(n):
    c = (np.arange(n, dtype=np.float32) + 0.5) / n
    X = -HALF + c * SIZE
    Y = HALF - c * SIZE          # image row 0 is the far edge (+y)
    return np.meshgrid(X, Y)


def local(X, Y, cx, cy, ang):
    a = math.radians(ang); ca, sa = math.cos(a), math.sin(a)
    dx, dy = X - cx, Y - cy
    return dx * ca + dy * sa, -dx * sa + dy * ca


def sd_box(X, Y, cx, cy, ang, hx, hy):
    lx, ly = local(X, Y, cx, cy, ang)
    qx = np.abs(lx) - hx; qy = np.abs(ly) - hy
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0)


_BD = {}


def blotch(X, Y, sigma, rep, ox, oy):
    """Large blotches of the burned-ground scan (its displacement, blurred), z-normalised: a mask, never a surface."""
    if 'b' not in _BD:
        bd = load('burned_ground_01/2k/burned_ground_01_disp_2k.jpg', gray=True)
        _BD['b'] = np.asarray(Image.fromarray((bd * 255).astype(np.uint8)).resize((512, 512)), np.float32) / 255
    return zn(sample(blur(_BD['b'], sigma), (X + HALF + ox) * 512 / rep, (HALF - Y + oy) * 512 / rep))


def warp(X, Y, k):
    wx = k * blotch(X, Y, 9, 2.4, 0.4, 0.9) + k * 0.35 * blotch(X, Y, 4, 1.1, 0.2, 0.6)
    wy = k * blotch(X, Y, 9, 2.4, 1.5, 0.1) + k * 0.35 * blotch(X, Y, 4, 1.1, 0.9, 0.3)
    return X + wx, Y + wy


def burn_field(X, Y):
    """How hard each spot burned, 0..1. The space is warped by the burned-ground scan's large blotches before the
    falloff is measured, so the outline wanders like a real burn instead of following ellipses."""
    Xw, Yw = warp(X, Y, 0.085)
    P = np.ones_like(X)
    for (c, r, ang) in SEEDS:
        lx, ly = local(Xw, Yw, c[0], c[1], ang)
        q = np.hypot(lx / r[0], ly / r[1])
        P *= 1 - ss(1.04, 0.2, q) ** 1.3
    B = (1 - P) * (1 + 0.16 * blotch(X, Y, 6, 1.6, 0.7, 0.3) + 0.08 * blotch(X, Y, 2.5, 0.9, 0.1, 0.5))
    B *= ss(1.1, 0.97, np.maximum(np.abs(X), np.abs(Y)))
    return np.clip(B, 0, 1)


def sample_world(H, x, y):
    n = H.shape[0]
    return float(sample(H, np.array([(x + HALF) / SIZE * n - 0.5]), np.array([(HALF - y) / SIZE * n - 0.5]))[0])


def heights():
    """Ash height field (m, NH x NH) and every piece's resting height. Heaps of ash, a thin bed in the burnt core, the
    pieces sunk into it, ash banked against their sides and kept below their undersides."""
    X, Y = world_grid(NH)
    bd = load('burned_ground_01/2k/burned_ground_01_disp_2k.jpg', gray=True)
    fl = load('macro_flour/2k/macro_flour_disp_2k.jpg', gray=True)
    d1 = zn(sample(bd, (X + HALF) * 2048 / 1.6, (HALF - Y) * 2048 / 1.6))
    d2 = zn(sample(fl, (X + HALF) * 2048 / 0.9, (HALF - Y) * 2048 / 0.9))
    B = burn_field(X, Y)
    H = 0.0014 * ss(0.72, 0.95, B) * np.clip(0.7 + 0.45 * d1, 0, 1.8)
    Mh = blotch(X, Y, 7, 1.4, 0.7, 0.2)
    lump = np.clip(blotch(X, Y, 1.0, 0.45, 0.3, 0.8), -1.5, 2.5)          # cm-sized lumps and clods in the ash
    Xh, Yh = warp(X + 0.3, Y - 0.2, 0.07)
    Xh, Yh = Xh - 0.3, Yh + 0.2
    for (cx, cy, rx, ry, ang, h) in HEAPS:
        lx, ly = local(Xh, Yh, cx, cy, ang)
        d = np.hypot(lx / rx, ly / ry) * (1 + 0.28 * np.clip(Mh, -2, 2) + 0.10 * np.clip(d1, -2, 2))
        prof = np.clip(1 - d * d, 0, 1) ** 1.3
        H = np.maximum(H, h * 1.15 * prof * np.clip(0.8 + 0.18 * d1 + 0.08 * d2, 0.4, 1.3) + 0.0016 * prof ** 0.5 * lump)
    H0 = H.copy()
    rest = {}
    for k, (kind, cx, cy, ang, L, W, T, *_r) in enumerate(WOOD):
        rest[('w', k)] = sample_world(H0, cx, cy) * 0.5
    for k, (cx, cy, s) in enumerate(CHUNKS):
        rest[('c', k)] = sample_world(H0, cx, cy) * 0.45
    # the rail: low end on the ash, crossing the seat board's top
    ccx, ccy, cang, cL, cW, cT, _ = CROSS
    p0 = WOOD[0]
    a0, a1 = math.radians(p0[3]), math.radians(cang)
    A = np.array([[math.cos(a1), -math.cos(a0)], [math.sin(a1), -math.sin(a0)]])
    s = float(np.linalg.solve(A, np.array([p0[1] - ccx, p0[2] - ccy]))[0])
    ex, ey = ccx - cL / 2 * math.cos(a1), ccy - cL / 2 * math.sin(a1)
    he = sample_world(H0, ex, ey) * 0.6
    hc = rest[('w', 0)] + p0[6] * 0.93
    tilt = math.atan2(hc - he, s + cL / 2)
    rest['cross'] = (he, tilt)
    vary = np.clip(0.6 + 0.4 * d1 + 0.15 * d2, 0.2, 1.4)
    for k, (kind, cx, cy, ang, L, W, T, *_r) in enumerate(WOOD):
        b = rest[('w', k)]
        d = sd_box(X, Y, cx, cy, ang, L / 2 * 0.97, W / 2 * 0.9)
        w = 0.016 + 0.012 * np.clip(0.5 + 0.3 * d1, 0, 1)
        H = np.maximum(H, (b + T * 0.42 * vary) * np.exp(-np.maximum(d, 0) / w) * (d > 0))
        H = np.where(d < 0.001, np.minimum(H, b + 0.0003), H)
    for k, (cx, cy, s_) in enumerate(CHUNKS):
        b = rest[('c', k)]
        d = np.hypot(X - cx, Y - cy) - s_ * 0.45
        H = np.maximum(H, (b + s_ * 0.25 * vary) * np.exp(-np.maximum(d, 0) / 0.012) * (d > 0))
        H = np.where(d < 0, np.minimum(H, b + 0.0003), H)
    lx, ly = local(X, Y, ccx, ccy, cang)
    inside = (np.abs(lx) < cL / 2) & (np.abs(ly) < cW / 2 + 0.003)
    H = np.where(inside, np.minimum(H, he + (lx + cL / 2) * math.tan(tilt) + 0.0002), H)
    H = blur(H, 0.9)                                                   # no stair-steps at the clamps
    return np.clip(H, 0, 0.02).astype(np.float32), rest


# ------------------------------------------------------------------------------------------------ textures
def make_decal():
    X, Y = world_grid(N)
    B = burn_field(X, Y)
    rng = np.random.default_rng(9)
    # --- scans, sampled in world space
    bdiff, bnor = burned_clean(); bnor = nmap_rgb(bnor)
    bdisp = load('burned_ground_01/2k/burned_ground_01_disp_2k.jpg', gray=True)
    U, V = (X + HALF) * 2048 / 1.6, (HALF - Y) * 2048 / 1.6
    char_src = sample(bdiff, U, V); dispn = zn(sample(bdisp, U, V)); cnor = sample(bnor, U, V)
    fine = zn(sample(bdisp, U * 2.3 + 311, V * 2.3 + 97))
    # soot film grain: moon_dusted_01
    md = load('moon_dusted_01/2k/moon_dusted_01_diff_2k.jpg'); mdn = nmap_rgb(load('moon_dusted_01/2k/moon_dusted_01_nor_gl_2k.jpg'))
    mu, mv = rot_uv(X, Y, 31, 2048 / 1.1, 0.3, 0.7)
    dust = zn(lum(sample(md, mu, mv))); dust_n = sample(mdn, mu, mv)
    # crazing: two real crack networks, blended by a large mask so neither repeat shows
    c1d = load('mud_cracked_dry_03/2k/mud_cracked_dry_03_disp_2k.jpg', gray=True)
    c1n = nmap_rgb(load('mud_cracked_dry_03/2k/mud_cracked_dry_03_nor_gl_2k.jpg'))
    c2d = load('mud_cracked_dry_riverbed_002/2k/mud_cracked_dry_riverbed_002_disp_2k.jpg', gray=True)
    c2n = nmap_rgb(load('mud_cracked_dry_riverbed_002/2k/mud_cracked_dry_riverbed_002_nor_gl_2k.jpg'))
    u1, v1 = rot_uv(X, Y, 17, 2048 / 0.24, 0.11, 0.53)
    u2, v2 = rot_uv(X, Y, -52, 2048 / 0.30, 0.71, 0.29)
    h1 = sample(c1d, u1, v1); h2 = sample(c2d, u2, v2)
    k1 = ss(0.35, 0.65, fbm(N, 3, 3, rng))                                # blend mask between the two scans
    cr1 = ss(np.percentile(h1, 9), np.percentile(h1, 2), h1)            # low in the scan = the crack
    cr2 = ss(np.percentile(h2, 8), np.percentile(h2, 2), h2)
    crack = lerp(cr2, cr1, k1)
    plate = lerp(zn(blur(h2, 3)), zn(blur(h1, 3)), k1)                   # plate tops (a touch of sheen)
    crn = nnorm(lerp(sample(c2n, u2, v2), sample(c1n, u1, v1), k1))
    # ash: flour powder greyed, macro_flour flaky relief
    fd = load('flour/2k/flour_diff_2k.jpg'); fln = nmap_rgb(load('macro_flour/2k/macro_flour_nor_gl_2k.jpg'))
    fdisp = load('macro_flour/2k/macro_flour_disp_2k.jpg', gray=True)
    fu, fv = rot_uv(X, Y, -11, 2048 / 0.7, 0.4, 0.2)
    flu = zn(lum(sample(fd, fu, fv)))
    gu, gv = rot_uv(X, Y, 23, 2048 / 0.26, 0.1, 0.9)
    flake = zn(sample(fdisp, gu, gv)); flake_n = sample(fln, gu, gv)
    # --- real stain masks round the rim: runs and spots in the fringe
    S = np.zeros_like(B)
    strips = [load(f'{nm}/1K-JPG/{nm}_1K-JPG_Opacity.jpg', gray=True) for nm in ('Leaking001', 'Leaking003', 'Leaking004', 'Leaking005')]
    for k in range(13):
        th0 = 2 * math.pi * k / 13 + rng.uniform(-0.2, 0.2)
        st = strips[k % 4]
        wdt, hgt = rng.uniform(0.45, 0.8), rng.uniform(0.25, 0.45)
        rc = rng.uniform(0.6, 0.85)
        ox, oy = math.cos(th0), math.sin(th0); tx, ty = -oy, ox
        lx = (X - ox * rc) * tx + (Y - oy * rc) * ty
        ly = (X - ox * rc) * ox + (Y - oy * rc) * oy
        u = (lx / wdt + 0.5 + rng.random()) * st.shape[1]
        v = np.clip(ly / hgt, 0, 1) * (st.shape[0] - 2)
        m = ss(0.5, 0.35, np.abs(lx / wdt)) * ss(-0.05, 0.05, ly) * ss(1.0, 0.8, ly / hgt)
        S = np.maximum(S, sample(st, u, v) * m)
    S = blur(S, 1.5)
    # --- edge field: burn + stains + scan structure; the engine cuts at 0.45. Toward the outside the scan detail
    #     gets a bigger say, so the fringe breaks up into spots rather than ending on a line.
    band = ss(0.03, 0.22, B) * ss(0.6, 0.3, B)
    E = B + band * (0.18 * (S - 0.2) + 0.05 * np.clip(dispn, -2.5, 2.5) + 0.06 * fine + 0.035 * np.clip(dust, -2.5, 2.5))
    alpha = ss(0.155, 0.19, E)
    # --- brown scorch film: light tan smoke at the rim, toasted brown, then black
    sc = np.clip(ss(0.16, 0.72, E + 0.06 * (S - 0.3) * band + 0.03 * fine * band), 0, 1)
    tan = np.array([0.50, 0.44, 0.36], np.float32); brown = np.array([0.30, 0.20, 0.13], np.float32)
    dark = np.array([0.105, 0.080, 0.064], np.float32)
    col = lerp(lerp(tan, brown, ss(0.0, 0.45, sc)), dark, ss(0.35, 1.0, sc) ** 0.9)
    col = col * (1 + 0.07 * np.clip(dust, -2.5, 2.5))[..., None]
    # --- char: the burned-ground scan, desaturated and dark, crazed by the crack scans
    cl = lum(char_src)
    lo, hi = np.percentile(cl, 2), np.percentile(cl, 99.7)
    cln = np.clip((cl - lo) / (hi - lo), 0, 1)
    char = np.clip(lerp(np.dstack([cl, cl, cl]), char_src, 0.25) * 0.55, 0.035, 1)
    Mw = blotch(X, Y, 14, 3.0, 1.3, 0.4)                               # where the brown band runs wide or narrow
    Bc = B + 0.07 * np.clip(Mw, -2, 2) - 0.04 * np.clip(Y, -1, 1)      # smoke rolled further toward the far side
    cm = ss(0.6, 0.80, Bc + 0.08 * np.clip(dispn, -2, 2))
    craze = ss(0.42, 0.62, Bc) * ss(1.0, 0.86, B) * ss(-0.6, 0.5, blotch(X, Y, 8, 1.7, 0.2, 1.1))  # crust, in patches
    char = char * (1 + 0.10 * craze * np.clip(plate, -1, 2))[..., None]
    char = char * (1 - 0.45 * crack * craze)[..., None]
    col = lerp(col, char, cm)
    # crazing also through the brown film close to the char, the cracks opening onto darker scorch
    col = col * (1 - 0.35 * crack * ss(0.36, 0.5, Bc) * (1 - cm))[..., None]
    # --- ash: on the heaps and as a thin film in the core, with the char crumbs mixed in where it's thin
    H, rest = heights()
    Hb = np.asarray(Image.fromarray(H).resize((N, N), Image.BILINEAR), np.float32)
    ashc = (0.50 + 0.06 * np.clip(flu, -2.5, 2.5) + 0.06 * np.clip(flake, -2.5, 2.5) + 0.08 * ss(0.8, 2.2, flake))[..., None] * np.array([1.02, 1.0, 0.965])
    ashc = lerp(ashc, ashc * 0.45, ss(0.55, 0.15, cln) * (1 - ss(0.004, 0.01, Hb)) * 0.8)                   # dark crumbs of the char scan in it
    am = ss(0.0016, 0.005, Hb + 0.0009 * flake)
    film = ss(0.9, 0.99, B) * ss(0.7, 1.9, dispn + 0.6 * flake) * 0.7
    am = np.clip(np.maximum(am, film), 0, 1)
    thick = ss(0.003, 0.011, Hb)
    ashc = ashc * (0.84 + 0.26 * thick)[..., None]                        # deeper ash paler (dried white on top)
    col = lerp(col, ashc, am)
    # blast dust over everything, lifting the darks a touch
    col = col * 0.94 + np.array([0.03, 0.029, 0.027])
    # --- normal map
    n_film = nscale(dust_n, 0.6)
    n_char = nblend(nscale(cnor, 1.0), nscale(crn, 0.9), 1.0)
    n_char = nnorm(lerp(cnor, n_char, craze))
    n = nnorm(lerp(n_film, n_char, cm))
    n = nnorm(lerp(n, nblend(n, nscale(crn, 0.7), 1.0), ss(0.36, 0.5, Bc) * (1 - cm)))
    n = nnorm(lerp(n, nscale(flake_n, 1.3), am))
    n = nblend(n, h2n(Hb / (SIZE / N), 1.0), 0.9)
    save_rgba(col, alpha, 'decal.png')
    save_n(n, 'decal_n.jpg')
    np.save(os.path.join(TEX, 'height.npy'), H)
    Image.fromarray((alpha * 255).astype(np.uint8)).resize((NH, NH), Image.BILINEAR).save(os.path.join(TEX, 'alpha_small.png'))
    K.log('decal: alpha cover %.2f' % (alpha > 0.45).mean())


def make_char():
    """Charred wood, tileable 1024: rough_wood grain darkened, alligator plates and cracks from the pine bark scan."""
    rw = load('rough_wood/2k/rough_wood_diff_2k.jpg', 1024)
    rwn = nmap_rgb(load('rough_wood/2k/rough_wood_nor_gl_2k.jpg', 1024))
    pb = load('pine_bark/1k/pine_bark_diff_1k.jpg', 1024)
    pbd = load('pine_bark/1k/pine_bark_disp_1k.jpg', 1024, gray=True)
    pbn = nmap_rgb(load('pine_bark/1k/pine_bark_nor_gl_1k.jpg', 1024))
    yy, xx = np.mgrid[0:1024, 0:1024].astype(np.float32)
    pbd2 = sample(pbd, xx * 2, yy * 2); pbl = lum(sample(pb, xx * 2, yy * 2)); pbn2 = sample(pbn, xx * 2, yy * 2)
    plate = np.clip((pbd2 - np.percentile(pbd2, 5)) / (np.percentile(pbd2, 97) - np.percentile(pbd2, 5)), 0, 1)
    pl = np.clip((pbl - pbl.min()) / (np.percentile(pbl, 99) - pbl.min()), 0, 1)
    grain = zn(lum(rw))
    v = 0.020 + 0.11 * plate ** 1.9 * (0.75 + 0.25 * pl) + 0.010 * grain
    v = np.clip(v, 0.022, 0.17)
    col = np.dstack([v * 1.04, v * 0.98, v * 0.93])
    col = lerp(col, np.array([0.19, 0.185, 0.18]), ss(0.85, 1.0, plate) * 0.3)
    col = lerp(col, rw * np.array([0.32, 0.22, 0.15]), ss(0.8, 2.5, -grain) * 0.15)
    n = nblend(nscale(pbn2, 2.4), nscale(rwn, 0.8), 1.0)
    save_rgb(col, 'char.jpg'); save_n(n, 'char_n.jpg')
    core = rw * np.array([0.55, 0.40, 0.28]) * 0.85 + 0.02
    r = np.hypot(xx / 1023 - 0.5, yy / 1023 - 0.5) * 2
    edge = ss(0.25, 0.75, r + 0.25 * (fbm(1024, 4, 4, np.random.default_rng(3)) - 0.5))
    core = lerp(core, col, edge)
    save_rgb(np.asarray(Image.fromarray((np.clip(core, 0, 1) * 255).astype(np.uint8)).resize((512, 512)), np.float32) / 255, 'core.jpg')


def make_cloth():
    """2-cell atlas (RGBA 1024 x 512): left a hessian sack fragment, right a denim scrap; burnt in from the edges and
    through holes along the burned-ground scan's blotches, toasted brown, charred black, a thin grey ash rim."""
    hs = load('hessian_230/2k/hessian_230_diff_2k.jpg', 512); hn = nmap_rgb(load('hessian_230/2k/hessian_230_nor_gl_2k.jpg', 512))
    dn = load('denim_fabric/1k/denim_fabric_diff_1k.jpg', 768); dnn = nmap_rgb(load('denim_fabric/1k/denim_fabric_nor_gl_1k.jpg', 768))
    bd = load('burned_ground_01/2k/burned_ground_01_disp_2k.jpg', 1024, gray=True)
    bcl = lum(np.asarray(Image.fromarray((burned_clean()[0] * 255).astype(np.uint8)).resize((1024, 1024)), np.float32) / 255)
    col = np.zeros((512, 1024, 3), np.float32); alpha = np.zeros((512, 1024), np.float32); nrm = np.zeros((512, 1024, 3), np.float32)
    yy, xx = np.mgrid[0:512, 0:512].astype(np.float32) / 511
    rng = np.random.default_rng(21)
    for cell in range(2):
        c0 = cell * 512
        base = hs if cell == 0 else dn[100:612, 200:712]          # the whole hessian scan: ~5 mm weave on the scrap
        bn = hn if cell == 0 else dnn[100:612, 200:712]
        if cell == 0: base = base * 0.62
        else: base = lerp(lum(base)[..., None] * np.ones(3), base, 0.4) * 0.62      # sooted, faded denim
        ang = rng.uniform(0, 2 * math.pi)
        grad = (xx - 0.5) * math.cos(ang) + (yy - 0.5) * math.sin(ang)
        box = np.maximum(np.abs(xx - 0.5), np.abs(yy - 0.5)) * 2
        m = zn(bd[cell * 300:cell * 300 + 512, 100:612]) * 0.16 + zn(blur(bd[512:1024, cell * 400:cell * 400 + 512], 8)) * 0.20
        b = 0.40 + 0.35 * box ** 1.6 + 0.9 * ss(0.6, 0.98, box) + 0.40 * grad + 1.3 * m + (0.07 if cell == 0 else 0.03)
        border = np.minimum.reduce([xx, 1 - xx, yy, 1 - yy])
        cl = bcl[c0 // 2:c0 // 2 + 512, 200:712]
        charc = lerp(np.array([0.05, 0.046, 0.043]), np.array([0.22, 0.215, 0.21]), np.clip((cl - 0.05) * 2.5, 0, 1))
        c = lerp(base, base * np.array([0.62, 0.46, 0.30]), ss(0.30, 0.50, b))
        c = lerp(c, np.array([0.15, 0.09, 0.055]) * (0.7 + 0.6 * lum(base))[..., None], ss(0.48, 0.60, b))
        c = lerp(c, charc, ss(0.58, 0.68, b))
        c = lerp(c, np.array([0.42, 0.41, 0.39]) * (0.8 + 0.4 * cl)[..., None], ss(0.74, 0.80, b) * 0.6)
        c = c * 0.92 + 0.025
        a = ss(0.85, 0.79, b) * ss(0.0, 0.06, border)
        col[:, c0:c0 + 512] = c; alpha[:, c0:c0 + 512] = a; nrm[:, c0:c0 + 512] = bn
    save_rgba(col, alpha, 'cloth.png'); save_n(nnorm(nrm), 'cloth_n.jpg')


# ------------------------------------------------------------------------------------------------ geometry
def make_obj(name, verts, faces, uvs, mat, smooth=True):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        for k, li in enumerate(p.loop_indices): uvl.data[li].uv = uvs[p.index][k]
    me.materials.append(K._mats[mat])
    me.polygons.foreach_set('use_smooth', [smooth] * len(me.polygons))
    me.validate(); me.update()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    return o


class Acc:
    def __init__(self, mat): self.v, self.f, self.uv, self.mat = [], [], [], mat

    def add(self, verts, faces, uvs):
        b = len(self.v); self.v += list(verts); self.f += [tuple(i + b for i in f) for f in faces]; self.uv += uvs

    def build(self, name, smooth=True):
        return make_obj(name, self.v, self.f, self.uv, self.mat, smooth)


def decal_mesh():
    H = np.load(os.path.join(TEX, 'height.npy'))
    al = np.asarray(Image.open(os.path.join(TEX, 'alpha_small.png')), np.float32) / 255
    alb = blur(al, 3.0)
    G = 264
    cs = np.arange(G + 1) / G
    UU, VV = np.meshgrid(cs, cs)
    Hg = sample(H, UU * NH - 0.5, (1 - VV) * NH - 0.5)
    Ag = sample(alb, UU * NH - 0.5, (1 - VV) * NH - 0.5)
    Am = sample(alb, (UU[:-1, :-1] + 0.5 / G) * NH - 0.5, (1 - VV[:-1, :-1] - 0.5 / G) * NH - 0.5)
    keep = np.maximum.reduce([Ag[:-1, :-1], Ag[1:, :-1], Ag[:-1, 1:], Ag[1:, 1:], Am]) > 0.03
    verts, uvv, idx, faces, fuv = [], [], {}, [], []
    def vid(i, j):
        if (i, j) not in idx:
            idx[(i, j)] = len(verts)
            verts.append((-HALF + cs[i] * SIZE, -HALF + cs[j] * SIZE, ZD + float(Hg[j, i]))); uvv.append((cs[i], cs[j]))
        return idx[(i, j)]
    for j in range(G):
        for i in range(G):
            if keep[j, i]:
                f = (vid(i, j), vid(i + 1, j), vid(i + 1, j + 1), vid(i, j + 1))
                faces.append(f); fuv.append([uvv[k] for k in f])
    return make_obj('decal', verts, faces, fuv, 'scorch', smooth=True)


def tube(rng, L, prof_fn, ring_fn, nseg, sides, uv_scale, ends):
    """A lying piece of rings along local x; burnt ends ragged and thinned. Returns verts, sides+uvs, caps+uvs."""
    S = sides + 1
    verts, uv = [], []
    jag = rng.random((nseg + 1, sides)) - 0.5
    ph = rng.random(6) * 10
    u0, v0 = rng.random(), rng.random()
    for i in range(nseg + 1):
        t = i / nseg; x = (t - 0.5) * L
        k = prof_fn(t)
        for j in range(S):
            y, z = ring_fn(t, j % sides)
            a = 2 * math.pi * (j % sides) / sides
            erode = 1 - 0.12 * (0.5 + 0.5 * math.sin(t * 23 + ph[0] + a * 2)) * (0.5 + 0.5 * math.sin(t * 7 + ph[1]))
            e2 = 1 + 0.07 * jag[i, j % sides]
            xx = x
            for end, tt in ((0, t), (1, 1 - t)):
                if ends[end] and tt < 0.22:
                    f = tt / 0.22
                    e2 *= 0.66 + 0.34 * f ** 0.7 + 0.35 * jag[i, j % sides] * (1 - f)
                    xx += (0.016 * math.sin(a * 2 + ph[2 + end]) + 0.009 * math.sin(a * 5 + ph[4]) + 0.014 * jag[i, j % sides]) * (1 - f) * (1 if end == 0 else -1)
            verts.append((xx, y * k * erode * e2, z * k * erode * e2 if z > 0 else z * k * e2))
            uv.append((j / sides * 0.35 + u0, x / uv_scale + v0))
    faces, fuvs = [], []
    for i in range(nseg):
        for j in range(sides):
            a = i * S + j; f = (a, a + 1, a + 1 + S, a + S)
            faces.append(f); fuvs.append([uv[q] for q in f])
    caps, cuvs = [], []
    for end, i in ((0, 0), (1, nseg)):
        ring = [i * S + j for j in range(sides)]
        cx = sum(verts[q][0] for q in ring) / sides
        cy = sum(verts[q][1] for q in ring) / sides; cz = sum(verts[q][2] for q in ring) / sides
        ci = len(verts); verts.append((cx + (-0.006 if end == 0 else 0.006) * rng.random(), cy, cz))
        ys = [verts[q][1] for q in ring]; zs = [verts[q][2] for q in ring]
        span = max(1e-4, max(ys) - min(ys), max(zs) - min(zs))
        cu = lambda q: (0.5 + (verts[q][1] - cy) / span, 0.5 + (verts[q][2] - cz) / span)
        for j in range(sides):
            a, b = ring[j], ring[(j + 1) % sides]
            f = (b, a, ci) if end == 0 else (a, b, ci)
            caps.append(f); cuvs.append([cu(q) if q != ci else (0.5, 0.5) for q in f])
    return verts, faces, fuvs, caps, cuvs


def place(verts, cx, cy, ang, z0, tilt=0.0, tilt_x=0.0, bend=0.0, L=1.0):
    a = math.radians(ang); ca, sa = math.cos(a), math.sin(a)
    zmin = min(v[2] for v in verts)
    out = []
    for (x, y, z) in verts:
        y = y + bend * (1 - (2 * x / L) ** 2)
        z = z - zmin
        if tilt: z += (x - tilt_x) * math.tan(tilt)
        out.append((cx + x * ca - y * sa, cy + x * sa + y * ca, z + z0))
    return out


def add_caps(acc_cap, v, c, cu):
    used = sorted({q for ff in c for q in ff}); m = {q: i for i, q in enumerate(used)}
    acc_cap.add([v[q] for q in used], [tuple(m[q] for q in ff) for ff in c], cu)


def plank(acc_side, acc_cap, rng, cx, cy, ang, L, W, T, b0, b1, z0, tilt=0.0, tilt_x=0.0):
    sides = 20
    def ring(t, j):
        a = 2 * math.pi * j / sides
        c, s = math.cos(a), math.sin(a)
        return W / 2 * math.copysign(abs(c) ** 0.45, c), T / 2 * math.copysign(abs(s) ** 0.45, s)
    warp = rng.uniform(-0.15, 0.15)
    prof = lambda t: 1 + 0.06 * math.sin(t * 9 + warp * 20) + warp * 0.2 * (t - 0.5)
    v, f, fu, c, cu = tube(rng, L, prof, ring, max(10, int(L / 0.011)), sides, 0.30, (b0, b1))
    v = place(v, cx, cy, ang, z0, tilt, tilt_x, bend=rng.uniform(-0.006, 0.006), L=L)
    acc_side.add(v, f, fu); add_caps(acc_cap, v, c, cu)


def spindle(acc_side, acc_cap, rng, cx, cy, ang, L, D, z0):
    sides = 16
    def ring(t, j):
        a = 2 * math.pi * j / sides
        return D / 2 * math.cos(a), D / 2 * math.sin(a)
    def prof(t):
        p = 0.80 + 0.20 * math.cos((t - 0.35) * 2.0)
        p += 0.10 * math.exp(-((t - 0.78) / 0.025) ** 2) - 0.07 * math.exp(-((t - 0.83) / 0.02) ** 2)
        return p
    v, f, fu, c, cu = tube(rng, L, prof, ring, int(L / 0.008), sides, 0.30, (True, False))
    v = place(v, cx, cy, ang, z0, L=L)
    acc_side.add(v, f, fu); add_caps(acc_cap, v, c, cu)


def chunk(acc, rng, cx, cy, s, z0):
    """A charcoal lump: a subdivided box, wobbled, then cut by a few fracture planes into flat broken facets."""
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=3, use_grid_fill=True)
    sx, sy, sz = s * rng.uniform(0.75, 1.35), s * rng.uniform(0.5, 0.9), s * rng.uniform(0.35, 0.6)
    ph = rng.random(6) * 10
    planes = []
    for _ in range(int(rng.integers(2, 5))):
        nv = Vector(rng.normal(size=3)).normalized(); planes.append((nv, rng.uniform(0.22, 0.42)))
    for vv in bm.verts:
        for nv, dd in planes:
            p = vv.co.dot(nv)
            if p > dd: vv.co = vv.co - nv * (p - dd)
        x, y, z = vv.co
        n = 1 + 0.10 * math.sin(9 * x + ph[0]) * math.sin(8 * y + ph[1]) + 0.07 * math.sin(13 * z + 6 * x + ph[2])
        vv.co = Vector((x * sx * n, y * sy * n, z * sz * n))
    verts = [tuple(vv.co) for vv in bm.verts]
    faces = [tuple(vv.index for vv in f.verts) for f in bm.faces]
    bm.free()
    verts = place(verts, cx, cy, rng.uniform(0, 360), z0, tilt=math.radians(rng.uniform(-10, 10)))
    zmin = min(v[2] for v in verts); verts = [(x, y, z - zmin + z0) for (x, y, z) in verts]
    sc = 0.30; o = rng.random(2)
    uvs = []
    for f in faces:
        p = [Vector(verts[q]) for q in f]
        nrm = (p[1] - p[0]).cross(p[2] - p[0])
        ax = max(range(3), key=lambda i: abs(nrm[i]))
        uvs.append([((q[1] if ax == 0 else q[0]) / sc + o[0], (q[1] if ax == 2 else q[2]) / sc + o[1]) for q in p])
    acc.add(verts, faces, uvs)


def drape(acc, bvh, rng, cx, cy, ang, w, h, cell, n=26):
    """A cloth scrap dropped from above: each grid point raycast down onto the ash and the wood, then relaxed so the
    cloth bridges the gaps between what holds it up instead of following every dip; edges curl a little."""
    a = math.radians(ang); ca, sa = math.cos(a), math.sin(a)
    ph = rng.random(4) * 6
    P = np.zeros((n + 1, n + 1, 3)); Z = np.zeros((n + 1, n + 1))
    for j in range(n + 1):
        for i in range(n + 1):
            s, t = i / n, j / n
            lx = (s - 0.5) * w + 0.004 * math.sin(t * 9 + ph[0]); ly = (t - 0.5) * h + 0.004 * math.sin(s * 7 + ph[1])
            x, y = cx + lx * ca - ly * sa, cy + lx * sa + ly * ca
            hit = bvh.ray_cast(Vector((x, y, 0.3)), Vector((0, 0, -1)))
            P[j, i] = (x, y, 0); Z[j, i] = hit[0].z if hit[0] is not None else ZD
    Zr = Z.copy()
    for _ in range(14):                       # stiff-ish cloth: never below what it lies on, sags between supports
        Zb = Zr.copy()
        Zb[1:-1, 1:-1] = (Zr[:-2, 1:-1] + Zr[2:, 1:-1] + Zr[1:-1, :-2] + Zr[1:-1, 2:]) / 4 * 0.5 + Zr[1:-1, 1:-1] * 0.5
        Zr = np.maximum(Z, Zb - 0.0006)
    folds = [(rng.uniform(0.003, 0.007) * (w / 0.27), rng.uniform(0, math.pi), rng.uniform(-0.25, 0.25), rng.uniform(0.05, 0.1))
             for _ in range(2)]
    for j in range(n + 1):
        for i in range(n + 1):
            s, t = i / n, j / n
            e = max(abs(s - 0.5), abs(t - 0.5)) * 2
            fold = sum(fa * math.exp(-(((s - 0.5) * math.cos(fd) + (t - 0.5) * math.sin(fd) - fc) / fw) ** 2)
                       for (fa, fd, fc, fw) in folds)
            Zr[j, i] += 0.0012 + 0.003 * max(0.0, e - 0.75) ** 1.5 * (0.5 + 0.5 * math.sin(s * 11 + t * 5 + ph[2])) \
                        + 0.0008 * math.sin(s * 17 + ph[3]) * math.sin(t * 13) + fold
    P[..., 2] = Zr
    cu0 = cell * 0.5
    verts = [tuple(P[j, i]) for j in range(n + 1) for i in range(n + 1)]
    uv = [(cu0 + 0.5 * i / n, j / n) for j in range(n + 1) for i in range(n + 1)]
    faces = []
    for j in range(n):
        for i in range(n):
            q = j * (n + 1) + i; faces.append((q, q + 1, q + n + 2, q + n + 1))
    m = len(verts)
    back = [(x, y, z - 0.0005) for (x, y, z) in verts]
    acc.add(verts + back, faces + [tuple(q + m for q in reversed(f)) for f in faces],
            [[uv[q] for q in f] for f in faces] + [[uv[q] for q in reversed(f)] for f in faces])


def build():
    K.start()
    K.material('scorch', alb=rel('decal.png'), nrm=rel('decal_n.jpg'), rough=0.95, cutout=True)
    K.material('charwood', alb=rel('char.jpg'), nrm=rel('char_n.jpg'), rough=0.8)
    K.material('core', alb=rel('core.jpg'), nrm=rel('char_n.jpg'), rough=0.85)
    K.material('cloth', alb=rel('cloth.png'), nrm=rel('cloth_n.jpg'), rough=0.95, cutout=True)
    H, rest = heights()
    rng = np.random.default_rng(41)
    obs = [decal_mesh()]
    side, cap, ch = Acc('charwood'), Acc('core'), Acc('charwood')
    for k, (kind, cx, cy, ang, L, W, T, b0, b1, sd) in enumerate(WOOD):
        z0 = ZD + rest[('w', k)]
        if kind == 'plank': plank(side, cap, np.random.default_rng(sd), cx, cy, ang, L, W, T, b0, b1, z0)
        else: spindle(side, cap, np.random.default_rng(sd), cx, cy, ang, L, W, z0)
    cx, cy, ang, L, W, T, sd = CROSS
    he, tilt = rest['cross']
    plank(side, cap, np.random.default_rng(sd), cx, cy, ang, L, W, T, True, True, ZD + he, tilt=tilt, tilt_x=-L / 2)
    for k, (cx, cy, s) in enumerate(CHUNKS): chunk(ch, rng, cx, cy, s, ZD + rest[('c', k)])
    obs += [side.build('charwood'), cap.build('core'), ch.build('chunks')]
    verts_all, polys_all = [], []
    for o in obs:
        me = o.data; b = len(verts_all)
        verts_all += [tuple(v.co) for v in me.vertices]; polys_all += [tuple(i + b for i in p.vertices) for p in me.polygons]
    bvh = BVHTree.FromPolygons(verts_all, polys_all)
    cl = Acc('cloth')
    for (cx, cy, ang, w, h, cell) in CLOTH: drape(cl, bvh, rng, cx, cy, ang, w, h, cell)
    obs.append(cl.build('cloth'))
    K.bake_ao(obs, samples=48, distance=0.06, strength=0.75)
    size = K.finish(NAME, obs)
    K.log('size', size)


# ------------------------------------------------------------------------------------------------ review
def render_views(out_dir):
    """The exported glb on a terrazzo floor (Poly Haven terrazzo_tiles, standing in for the block's floor) in a dim room
    lit by one window: a wide three-quarter view, a close-up and a near-top view."""
    K.start()
    sc = bpy.context.scene
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    K.material('floor', alb=os.path.join(CC, 'terrazzo_tiles/2k/terrazzo_tiles_diff_2k.jpg'),
               nrm=os.path.join(CC, 'terrazzo_tiles/2k/terrazzo_tiles_nor_gl_2k.jpg'), rough=0.6)
    K.material('wall', color=(0.55, 0.52, 0.47, 1), rough=0.9)
    m = K.Mesh(); m.box(-4, 4, -4, 4, -0.02, -0.0005, 'floor', uv=('tile', 1.2)); m.build('floor')
    m = K.Mesh(); m.box(-4, 4, 2.4, 2.5, 0, 2.8, 'wall'); m.build('wall')
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.5, 0.55, 0.62, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.12
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.8; ld.energy = 380
    ld.color = (0.95, 0.97, 1.0)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-3.0, 0.6, 1.6); lo.rotation_euler = (Vector((0, 0, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    sc.cycles.samples = 64
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.exposure = 0.0
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    views = {'wide': ((1.25, -2.05, 1.45), (0.0, 0.05, 0.0), 34, (1100, 740)),
             'close': ((0.42, -0.72, 0.40), (-0.02, 0.04, 0.0), 40, (800, 560)),
             'top': ((0.1, -0.35, 3.0), (0.0, 0.0, 0.0), 40, (800, 560))}
    only = os.environ.get('SF_VIEWS')
    paths = {}
    for k, (loc, tgt, lens, res) in views.items():
        p = os.path.join(out_dir, f'sf_{k}.png'); paths[k] = p
        if only and k not in only.split(','): continue
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.resolution_x, sc.render.resolution_y = res
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
    return paths


def review():
    tmp = '/tmp/sf'; os.makedirs(tmp, exist_ok=True)
    p = render_views(tmp)
    font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 20)
    W, Hh = 2200, 1240
    out = Image.new('RGB', (W, Hh), (26, 26, 26)); d = ImageDraw.Draw(out)
    def put(im, x, y, w, h, label):
        im = im.convert('RGB'); r = min(w / im.width, h / im.height)
        im = im.resize((int(im.width * r), int(im.height * r)), Image.LANCZOS)
        out.paste(im, (x, y)); tw = d.textlength(label, font=font)
        d.rectangle((x, y + im.height - 32, x + tw + 16, y + im.height), fill=(20, 20, 20))
        d.text((x + 8, y + im.height - 28), label, fill=(255, 235, 150), font=font)
        return im.height
    put(Image.open(p['wide']), 0, 0, 1240, 834, 'furn_war_scorch_floor (Cycles, exported glb, on a terrazzo floor)')
    put(Image.open(p['close']), 0, 840, 618, 400, 'close-up')
    put(Image.open(p['top']), 622, 840, 618, 400, 'from above')
    sw = [('burned_ground_01/2k/burned_ground_01_diff_2k.jpg', 'burned_ground_01 (char)'),
          ('mud_cracked_dry_03/2k/mud_cracked_dry_03_diff_2k.jpg', 'mud_cracked_dry_03 (crazing)'),
          ('mud_cracked_dry_riverbed_002/2k/mud_cracked_dry_riverbed_002_diff_2k.jpg', 'mud_cracked_riverbed_002'),
          ('flour/2k/flour_diff_2k.jpg', 'flour (ash body, greyed)'),
          ('macro_flour/2k/macro_flour_diff_2k.jpg', 'macro_flour (ash flakes)'),
          ('moon_dusted_01/2k/moon_dusted_01_diff_2k.jpg', 'moon_dusted_01 (soot grain)'),
          ('rough_wood/2k/rough_wood_diff_2k.jpg', 'rough_wood (wood grain)'),
          ('pine_bark/1k/pine_bark_diff_1k.jpg', 'pine_bark (char plates)'),
          ('hessian_230/2k/hessian_230_diff_2k.jpg', 'hessian_230 (sack)'),
          ('denim_fabric/1k/denim_fabric_diff_1k.jpg', 'denim_fabric'),
          ('Leaking003/1K-JPG/Leaking003_1K-JPG_Opacity.jpg', 'Leaking00x (fringe runs)'),
          ('terrazzo_tiles/2k/terrazzo_tiles_diff_2k.jpg', 'terrazzo_tiles (render floor only)')]
    cw = (W - 1250) // 3; chh = Hh // 4
    for i, (f, lab) in enumerate(sw):
        x, y = 1250 + (i % 3) * cw, (i // 3) * chh
        put(Image.open(os.path.join(CC, f)).crop((0, 0, 1024, 1024)), x + 2, y + 2, cw - 4, chh - 4, lab)
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    out.save(REVIEW, quality=88)
    K.log('review', REVIEW)


if __name__ == '__main__':
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
    if '--review' in argv:
        review()
    else:
        if '--geo' not in argv:
            make_decal(); make_char(); make_cloth()
        if '--tex' not in argv:
            build()
        if '--noreview' not in argv and '--tex' not in argv:
            review()
