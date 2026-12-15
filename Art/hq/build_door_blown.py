# furn_war_door_blown: a 1970s flat door blown off its hinges by the rocket strike, lying on the hall floor.
# Round 2 (Art/hq/STYLE.md): every surface from CC0 photo scans (cached by /home/claude/cc0/cc0.py):
#   paint      ambientCG PaintedWood008A / 008B / 008C  - the same board photographed painted, worn and bare; its blue
#              paint layer repainted faded cream (luminance kept, hue swapped; the cream measured off Poly Haven's
#              painted_wooden_cabinet scan) and a geometry-driven mask picks between the three, so chips are photo chips
#   wood       ambientCG PaintedWood007C (bare pale pine) for the freshly split and torn wood
#   frame      ambientCG Door001 (a photographed old painted door, repainted cream): its worn batten is the jamb chunk
#   metal      ambientCG Metal009 (brushed aluminium) dulled with Metal015: the long backplate and lever;
#              Metal038 (worn steel): hinges, screws, key slot
#   rubble     Poly Haven rubble (lumps), concrete_debris (crumbs, fines decal, the dust on the door);
#              ambientCG Smear003 only as a mask breaking the dust and hand grime up
# A two-panel (fielded) door 0.86 x 2.0 x 0.04 m, split along the grain from the bottom rail up into the top panel,
# its lower panel punched through on the hinge half (torn fingers bent down into the hole, slivers fallen under it);
# the hinge half rests on the ripped-out jamb chunk (still held by the bottom hinge) and on a plaster lump, the lock
# half has sagged down onto the floor and twisted the split open. Torn hinge mortise with its screws ripped out, long
# fibres along the split, a bent lever on a sprung backplate, the loose top hinge, rubble under and around it, dust.
# Run: /home/claude/bvenv/bin/python Art/hq/build_door_blown.py   (HQ_PREVIEW=1 renders previews in the same run)
import os, sys, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import numpy as np
from PIL import Image
import bpy, bmesh
from mathutils import Vector, Matrix, noise as mnoise
from mathutils.bvhtree import BVHTree

NAME = 'furn_war_door_blown'
TEXD = 'Art/hq_textures/door_blown'
TEXA = K.path(TEXD)
CC = '/home/claude/cc0/assets'
os.makedirs(TEXA, exist_ok=True)

# ---------------------------------------------------------------- layout (door-local, lying face up, z up)
W, L, T = 0.86, 2.00, 0.040
X0, X1, Y0, Y1 = -W / 2, W / 2, -L / 2, L / 2
STILE = 0.11
PANELS = [(X0 + STILE, X1 - STILE, Y0 + 0.20, -0.09), (X0 + STILE, X1 - STILE, 0.09, Y1 - 0.12)]
PROF_X = [0.0, 0.0015, 0.003, 0.005, 0.0085, 0.012, 0.016, 0.031, 0.046]
PROF_Z = [0.0, 0.0012, 0.0022, 0.003, 0.0075, 0.0110, 0.0120, 0.0090, 0.0055]   # depth below the face
TIP_Y = 0.47                       # the split stops in the upper panel
GAP = 0.0035                       # wood lost in the split (x)
LEVER = (X1 - 0.058, 0.0)
NOTCH = (0.655, 0.805)             # top hinge torn out of the hinge edge (y range)
HINGE_B = (-0.80, -0.70)           # bottom hinge, still holding the jamb chunk
OPEN_DEG = 1.25                    # the lock half swings open about the split's tip


def h_depth(x, y):
    """Depth below the face (moulding + fielded panel); vectorised."""
    x = np.asarray(x, float); y = np.asarray(y, float)
    dep = np.zeros(np.broadcast(x, y).shape)
    for (a, b, c, d) in PANELS:
        dd = np.minimum(np.minimum(x - a, b - x), np.minimum(y - c, d - y))
        dep = np.where(dd > 0, np.interp(dd, PROF_X, PROF_Z), dep)
    return dep


# ---------------------------------------------------------------- the split line (y-monotone, x = f(y))
def crack_path():
    r = random.Random(7)
    pts = []
    x = 0.018
    y = Y0 - 0.02
    pts.append((x, y))
    rails = [(Y0 - 0.03, Y0 + 0.20), (-0.09, 0.09)]
    while y < TIP_Y:
        in_rail = any(a <= y <= b for a, b in rails)
        if in_rail:
            # cross-grain break through a rail: wood tears in stairs, long runs along the rail's grain (x) joined by
            # short cross-grain breaks; runs of uneven length, sometimes two the same way, wandering back to the line
            toward = -1 if x > 0.02 else 1
            sgn = toward if r.random() < 0.62 else -toward
            a = sgn * (r.uniform(0.004, 0.014) if r.random() < 0.55 else r.uniform(0.014, 0.034))
            n = r.choice((2, 3))
            yy = y
            for k in range(1, n + 1):          # the run along the grain: almost level, fibrous wobble
                yy += r.uniform(0.0006, 0.0018)
                pts.append((x + a * k / n, yy))
            y = yy
            x = min(max(x + a, -0.008), 0.048)
            dy = r.uniform(0.006, 0.03) if r.random() < 0.7 else r.uniform(0.03, 0.05)
            m = r.choice((1, 2, 2, 3))
            for k in range(1, m + 1):          # the short break across the grain
                pts.append((x + r.uniform(-0.0015, 0.0015), y + dy * k / m))
            y += dy
        else:
            # along the grain through a panel: nearly straight, small wander and steps over growth rings
            dy = r.uniform(0.012, 0.03)
            x += r.uniform(-0.0018, 0.0018)
            if r.random() < 0.12: x += r.uniform(-0.004, 0.004)
            x = min(max(x, 0.0), 0.04)
            y += dy
            pts.append((x, min(y, TIP_Y)))
    return pts


CRACK = crack_path()
CY = np.array([p[1] for p in CRACK]); CX = np.array([p[0] for p in CRACK])


def crack_x(y):
    return np.interp(y, CY, CX)


def gap_at(y):
    return GAP * np.clip((TIP_Y - y) / 0.12, 0.0, 1.0)


# ---------------------------------------------------------------- the panel punched through (hinge half, lower panel)
HOLE_C = (-0.165, -0.47)
HOLE_N = 96


def _hole_radii():
    """Radius at each of HOLE_N angles: an ellipse long along the grain (y), torn into long pointed fingers at the
    grain ends and short ragged steps across it."""
    r = random.Random(91)
    rad = []
    global LOBES
    LOBES = [(m, r.uniform(0.06, 0.16) / m ** 0.5, r.uniform(0, 6.283)) for m in (1, 2, 3, 5)]
    spikes = [(r.uniform(0, 2 * math.pi), r.uniform(0.012, 0.05), r.uniform(0.03, 0.09)) for _ in range(9)]
    for k in range(HOLE_N):
        a = 2 * math.pi * k / HOLE_N
        ax, ay = 0.07, 0.12
        base = 1.0 / math.sqrt((math.cos(a) / ax) ** 2 + (math.sin(a) / ay) ** 2)
        base *= 1.0 + sum(amp * math.cos(m * a + ph) for m, amp, ph in LOBES)
        along = abs(math.sin(a)) ** 3                     # 1 at the grain ends
        jag = r.uniform(-0.002, 0.002) * (0.4 + along) + along * r.uniform(-0.004, 0.018)
        for (sa, sl, sw) in spikes:                       # long torn fingers, mostly along the grain
            d = math.atan2(math.sin(a - sa), math.cos(a - sa))
            jag += sl * (0.3 + 0.7 * along) * max(0.0, 1 - abs(d) / sw)
        rad.append(base + jag)
    return rad


HOLE_R = _hole_radii()


def hole_poly(grow=0.0):
    return [(HOLE_C[0] + (HOLE_R[k] + grow) * math.cos(2 * math.pi * k / HOLE_N),
             HOLE_C[1] + (HOLE_R[k] + grow) * math.sin(2 * math.pi * k / HOLE_N)) for k in range(HOLE_N)]


def hole_dist(x, y):
    """Signed distance-ish from the hole's rim (negative inside); vectorised."""
    x = np.asarray(x, float); y = np.asarray(y, float)
    a = np.mod(np.arctan2(y - HOLE_C[1], x - HOLE_C[0]), 2 * np.pi)
    rr = np.interp(a, np.linspace(0, 2 * np.pi, HOLE_N + 1), HOLE_R + HOLE_R[:1])
    return np.hypot(x - HOLE_C[0], y - HOLE_C[1]) - rr


def side_of(x, y):
    """1 for the lock half (right of the split, below its tip), else 0."""
    return 1 if (y < TIP_Y and x > float(crack_x(y)) + float(gap_at(y)) * 0.5) else 0


# ---------------------------------------------------------------- deformation: opening, sag, rest heights
PIV = (float(crack_x(TIP_Y)), TIP_Y)


def w_open(y):
    t = min(max((TIP_Y - y) / 0.35, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def z_plane(x, y):
    # the intact door: hinge edge on the jamb chunk (z 0.031), the top lock corner on a crumb; gentle blast warp
    return 0.031 - 0.022 * (x - X0) / W + 0.0025 * math.sin(math.pi * (y - Y0) / L) - 0.002 * (y - Y0) / L


def z_sag(x, y):
    # the lock half lying on the floor: lock edge down, split edge propped a few mm on its own crumbs
    xc = float(crack_x(y))
    t = min(max((x - xc) / (X1 - xc), 0.0), 1.0)
    return 0.0055 * (1 - t) + 0.0004 * t + 0.0012 * max(0.0, (y - Y0) / L - 0.3)


def deform(p, side):
    x, y, z = p
    if side:
        w = w_open(y)
        a = math.radians(OPEN_DEG) * w
        dx, dy = x - PIV[0], y - PIV[1]
        x2 = PIV[0] + dx * math.cos(a) - dy * math.sin(a)
        y2 = PIV[1] + dx * math.sin(a) + dy * math.cos(a)
        zo = z_plane(x, y) * (1 - w) + z_sag(x, y) * w
        return (x2, y2, z + zo)
    return (x, y, z + z_plane(x, y))


# ---------------------------------------------------------------- textures (scans + masks)
def load(p, size=None, mode='RGB'):
    im = Image.open(p).convert(mode)
    if size: im = im.resize(size, Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0


def save_jpg(a, name, q=88):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(TEXA, name), quality=q)
    return TEXD + '/' + name


def noise2(h, w, beta, seed, fmin=2.0):
    """Band-limited noise for masks only."""
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * h; fx = np.fft.rfftfreq(w)[None, :] * w
    f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1
    amp = 1.0 / np.maximum(f, fmin) ** beta
    ph = rng.normal(size=f.shape) + 1j * rng.normal(size=f.shape)
    n = np.fft.irfft2(amp * ph, s=(h, w))
    n -= n.mean(); n /= (n.std() + 1e-9)
    return n.astype(np.float32)


def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


CREAM = np.array([0.765, 0.700, 0.545], np.float32)   # faded cream: the Poly Haven painted_wooden_cabinet scan's
                                                       # paint (0.81 0.80 0.76) aged warmer and a shade darker


def to_cream(img, paint=None, gain=1.7):
    """Repaint a photographed paint layer cream: keep the scan's own light/dark detail (brush marks, grain under the
    paint, dirt), swap its hue. paint: 0..1 mask of where the photo shows paint (elsewhere the photo is kept)."""
    L = img @ np.array([0.30, 0.59, 0.11], np.float32)
    w = np.ones_like(L) if paint is None else paint
    m = float((L * w).sum() / (w.sum() + 1e-6))
    rel = 1.0 + gain * (L / m - 1.0)
    out = CREAM[None, None, :] * rel[..., None]
    out = np.clip(out, 0.02, 0.95)
    if paint is None: return out
    return img * (1 - paint[..., None]) + out * paint[..., None]


def blue_paint(img):
    return np.clip((img[..., 2] - img[..., 0]) * 9.0 - 0.15, 0, 1)


def tex_door():
    H, Wd = 2048, 1024
    PX = 1024                                  # source pixels per metre (each 2k scan read as 1 m of board)
    srcs = {}
    for k in 'ABC':
        base = f'{CC}/PaintedWood008{k}/2K-JPG/PaintedWood008{k}_2K-JPG_'
        srcs[k] = (load(base + 'Color.jpg', (PX, PX)), load(base + 'NormalGL.jpg', (PX, PX)) * 2 - 1)
    bl = blue_paint(srcs['B'][0])
    srcs['A'] = (to_cream(srcs['A'][0], None, 1.15), srcs['A'][1])
    srcs['B'] = (to_cream(srcs['B'][0], bl, 1.25), srcs['B'][1])
    BB = bl                                   # where B is still paint
    fresh = load(f'{CC}/PaintedWood007C/2K-JPG/PaintedWood007C_2K-JPG_Color.jpg', (PX, PX))
    fresh = fresh * 0.75 + fresh.mean(-1, keepdims=True) * 0.25        # split pine, a little greyed by dust
    fines = load(f'{CC}/concrete_debris/2k/concrete_debris_diff_2k.jpg', (PX, PX))
    fines_h = load(f'{CC}/concrete_debris/2k/concrete_debris_disp_2k.jpg', (PX, PX), 'L')
    smear = load(f'{CC}/Smear003/2K-JPG/Smear003_2K-JPG_Color.jpg', (PX, PX), 'L')
    jj, ii = np.meshgrid(np.arange(Wd), np.arange(H))
    x = X0 + (jj + 0.5) / Wd * W
    y = Y1 - (ii + 0.5) / H * L
    # members: stiles (vertical grain, full height), rails (horizontal grain), panels (vertical grain)
    stile = (x < X0 + STILE) | (x > X1 - STILE)
    inpanel = np.zeros_like(stile)
    for (a, b, c, d) in PANELS: inpanel |= (x > a) & (x < b) & (y > c) & (y < d)
    rail = ~stile & ~inpanel
    vert = ~rail
    # each member from its own region of the scan (no two alike)
    off = np.zeros((H, Wd, 2), np.float32)
    off[x < X0 + STILE] = (130, 610); off[x > X1 - STILE] = (520, 40)
    for k, (a, b, c, d) in enumerate(PANELS):
        m = (x > a) & (x < b) & (y > c) & (y < d) & ~stile; off[m] = (300 + 260 * k, 870 - 400 * k)
    for k, (c, d) in enumerate([(Y0, Y0 + 0.2), (-0.09, 0.09), (Y1 - 0.12, Y1)]):
        m = rail & (y >= c - 0.001) & (y <= d + 0.001); off[m] = (70 + 330 * k, 450 + 210 * k)
    u = np.where(vert, y * PX + off[..., 0], x * PX + off[..., 0])
    v = np.where(vert, x * PX + off[..., 1], -y * PX + off[..., 1])
    ui = np.mod(np.floor(u).astype(int), PX); vi = np.mod(np.floor(v).astype(int), PX)

    def samp(img):
        return img[vi, ui]

    def samp_n(nm):
        n = nm[vi, ui]
        out = n.copy()
        # transposed sampling on vertical-grain members: tangent x <- -source y, tangent y <- -source x
        out[..., 0] = np.where(vert, -n[..., 1], n[..., 0])
        out[..., 1] = np.where(vert, -n[..., 0], n[..., 1])
        return out
    A, An = samp(srcs['A'][0]), samp_n(srcs['A'][1])
    B, Bn = samp(srcs['B'][0]), samp_n(srcs['B'][1])
    C, Cn = samp(srcs['C'][0]), samp_n(srcs['C'][1])
    Fr = samp(fresh)
    # world-aligned samplers for the dust layers (not per member: dust doesn't follow the grain)
    wu = np.mod(np.floor((x - X0) * PX * 0.9 + 211).astype(int), PX); wv = np.mod(np.floor((y - Y0) * PX * 0.9 + 77).astype(int), PX)
    Fi = fines[wv, wu]; Fh = fines_h[wv, wu]
    su = np.mod(np.floor((x - X0) * PX * 0.55).astype(int), PX); sv = np.mod(np.floor((y - Y0) * PX * 0.55 + 400).astype(int), PX)
    Sm = smear[sv, su]; Sm = (Sm - Sm.mean()) / (Sm.std() + 1e-6)
    # ---- wear mask: geometry first (outer arrises, moulding arrises, around the lever), noise only breaks it up
    d_out = np.minimum(np.minimum(x - X0, X1 - x), np.minimum(y - Y0, Y1 - y))
    # edges wear unevenly: the lock edge and the bottom take the knocks, the hinge edge and top far less
    d_out_w = np.minimum(np.minimum((x - X0) / 0.55, (X1 - x) / 1.15), np.minimum((y - Y0) / 1.0, (Y1 - y) / 0.6))
    d_rect = np.full((H, Wd), 9.0, np.float32)
    for (a, b, c, d) in PANELS:
        dd = np.minimum(np.minimum(x - a, b - x), np.minimum(y - c, d - y))
        d_rect = np.minimum(d_rect, np.abs(dd)); d_rect = np.minimum(d_rect, np.abs(dd - 0.046))
    d_lever = np.hypot(x - LEVER[0], (y - LEVER[1] + 0.04) * 0.6)
    n_lo = noise2(H, Wd, 1.6, 1, 3.0); n_hi = noise2(H, Wd, 1.0, 2, 12.0)
    edge = np.exp(-d_out_w / 0.013) * 1.1 + np.exp(-d_rect / 0.004) * 0.6
    hand = np.exp(-(d_lever / 0.09) ** 2) * 0.55
    wear = edge + hand + 0.18 * n_lo + 0.22 * n_hi * (0.4 + edge)
    # B carries its own photographed wear; where B shows wood (not paint) the chip is a real photo chip
    bpaint = samp(BB[..., None])[..., 0]
    tB = sstep(0.36, 0.5, wear)
    tC = sstep(0.95, 1.05, wear + 0.25 * (1 - bpaint))
    alb = A * (1 - tB[..., None]) + B * tB[..., None]
    alb = alb * (1 - tC[..., None]) + C * tC[..., None]
    nrm = An * (1 - tB[..., None]) + Bn * tB[..., None]
    nrm = nrm * (1 - tC[..., None]) + Cn * tC[..., None]
    # grime: member joints, moulding coves, hand grime round the lever (greasy brown-grey on cream)
    joint = np.zeros((H, Wd), np.float32)
    for xx in (X0 + STILE, X1 - STILE): joint = np.maximum(joint, np.exp(-np.abs(x - xx) / 0.0012) * ~inpanel)
    for yy in (Y0 + 0.2, -0.09, 0.09, Y1 - 0.12):
        joint = np.maximum(joint, np.exp(-np.abs(y - yy) / 0.0012) * (rail & ~stile))
    dep = h_depth(x, y)
    cove = np.exp(-((d_rect - 0.012) / 0.004) ** 2) * (dep > 0.004)
    grime = np.clip(hand / 0.55 * (0.7 + 0.3 * Sm), 0, 1.2)
    # years of shoes and mops along the bottom rail, fading up the door; dirt in the panel corners
    kick = np.exp(-(y - Y0) / 0.16) * (0.75 + 0.35 * Sm) + 0.25 * np.exp(-(y - Y0) / 0.6)
    grime = grime + np.clip(kick, 0, 1.1) * 0.8
    alb *= (1 - 0.38 * joint - 0.12 * cove)[..., None]
    alb = alb * (1 - 0.22 * grime[..., None]) + np.array([0.30, 0.26, 0.20]) * 0.22 * grime[..., None]
    # the split: paint sheared off in a jagged band along it, fresh pale wood under
    xc = crack_x(y); dcr = np.abs(x - xc) - gap_at(y) * 0.5
    band = (y < TIP_Y + 0.004) & (dcr < 0.0028 + 0.0022 * np.clip(n_hi, -1, 2)) & (dcr > -0.0005)
    alb = np.where(band[..., None], Fr * 0.85 + 0.04, alb)
    # the punched panel: paint cracked off in a ragged ring round the hole, bruised wood beyond it
    hd = hole_dist(x, y)
    ring = (hd > -0.002) & (hd < 0.004 + 0.004 * np.clip(n_hi + 0.3, 0, 2.5))
    alb = np.where(ring[..., None], Fr * 0.8 + 0.03, alb)
    bruise = np.exp(-np.clip(hd, 0, None) / 0.03) * (hd > 0)
    alb *= (1 - 0.10 * bruise)[..., None]
    near_notch = (x < X0 + 0.028 + 0.008 * n_hi) & (y > NOTCH[0] - 0.012) & (y < NOTCH[1] + 0.012)
    alb = np.where(near_notch[..., None], Fr * 0.85 + 0.03, alb)
    # ---- dust from the blast: the crushed-concrete scan, settled in the low coves and on the flat panels, rubbed
    # off the arrises; the smear scan and the fines' own height map break it up (no cloud noise)
    base = 0.08 + 6.0 * dep + 0.30 * cove + 0.08 * Sm + 0.25 * bruise
    gran = sstep(0.4, 0.8, Fh + 0.15 * Sm)                           # real particle shapes
    dust_m = base + 0.28 * gran
    dust_m -= 0.30 * np.exp(-d_out / 0.006) + 0.15 * hand / 0.55
    dust_m = np.clip(dust_m, 0, 0.62)
    dcol = Fi * 0.55 + Fi.mean(-1, keepdims=True) * 0.45            # fines, greyed
    dcol = dcol * 1.05 + 0.02
    alb = alb * (1 - dust_m[..., None]) + dcol * dust_m[..., None]
    nrm[..., :2] *= (1 - 0.5 * dust_m)[..., None]
    nrm[..., 2] = np.sqrt(np.clip(1 - nrm[..., 0] ** 2 - nrm[..., 1] ** 2, 0.05, 1))
    alb = np.clip(alb, 0.03, 0.92)
    a = save_jpg(alb, 'door_face.jpg'); n = save_jpg(nrm * 0.5 + 0.5, 'door_face_n.jpg', 92)
    return a, n


def tex_tiles():
    out = {}

    def pair(src, key, size=1024, tint=None, fn=None, cext='Color.jpg', next_='NormalGL.jpg'):
        c = load(src + cext, (size, size)); n = load(src + next_, (size, size))
        if tint is not None: c = np.clip(c * tint, 0, 1)
        if fn is not None: c = fn(c)
        out[key] = (save_jpg(c, key + '.jpg'), save_jpg(n, key + '_n.jpg', 92))
    pair(f'{CC}/PaintedWood008B/2K-JPG/PaintedWood008B_2K-JPG_', 'paint_edge', fn=lambda c: to_cream(c, blue_paint(c)))
    pair(f'{CC}/PaintedWood007C/2K-JPG/PaintedWood007C_2K-JPG_', 'wood',
         fn=lambda c: np.clip((c * 0.8 + c.mean(-1, keepdims=True) * 0.2) * np.array([1.0, 0.97, 0.92]), 0, 1))
    # broken plaster / concrete lumps: Poly Haven rubble (photographed broken stone and plaster), greyed and darkened a
    # little so they read as plaster-and-concrete rubble rather than limestone
    pair(f'{CC}/rubble/2k/rubble_', 'plaster', 1024, fn=lambda c: np.clip(c * 0.6 + c.mean(-1, keepdims=True) * 0.3, 0, 1),
         cext='diff_2k.jpg', next_='nor_gl_2k.jpg')
    pair(f'{CC}/concrete_debris/2k/concrete_debris_', 'concrete', 1024, fn=lambda c: np.clip(c * 0.95, 0, 1),
         cext='diff_2k.jpg', next_='nor_gl_2k.jpg')
    pair(f'{CC}/Metal038/2K-JPG/Metal038_2K-JPG_', 'steel', 512)
    # the lever and its long backplate: 1970s anodised aluminium (Metal009, brushed aluminium) dulled with the
    # tarnished-steel scan Metal015 where hands and dust have worked on it
    al = load(f'{CC}/Metal009/1K-JPG/Metal009_1K-JPG_Color.jpg', (512, 512))
    tn = load(f'{CC}/Metal015/1K-JPG/Metal015_1K-JPG_Color.jpg', (512, 512))
    tl = tn.mean(-1)
    m = sstep(0.38, 0.55, tl * 0.6 + 0.4 * (1 - al.mean(-1)))
    c = al * 0.82 * (1 - 0.6 * m[..., None]) + tn * 0.95 * 0.6 * m[..., None]
    # blast dust caught on it: the crushed-concrete scan where its own height map says particles sit
    fi = load(f'{CC}/concrete_debris/2k/concrete_debris_diff_2k.jpg', (512, 512))
    fh = load(f'{CC}/concrete_debris/2k/concrete_debris_disp_2k.jpg', (512, 512), 'L')
    dm = 0.18 + 0.45 * sstep(0.45, 0.8, fh)
    c = c * (1 - dm[..., None]) + (fi * 0.6 + fi.mean(-1, keepdims=True) * 0.4 + 0.05) * dm[..., None]
    nn = load(f'{CC}/Metal009/1K-JPG/Metal009_1K-JPG_NormalGL.jpg', (512, 512))
    out['alu'] = (save_jpg(np.clip(c, 0, 1), 'alu.jpg'), save_jpg(nn, 'alu_n.jpg', 92))
    # the jamb: Door001's photographed door, used whole (UVs pick its worn batten), its paint repainted cream
    d = f'{CC}/Door001/2K-JPG/Door001_2K-JPG_'
    fc = load(d + 'Color.jpg')
    pm = np.clip((fc[..., 0] - fc[..., 2] - 0.08) * 6.0, 0, 1) * np.clip((fc.mean(-1) - 0.18) * 6, 0, 1)
    out['frame'] = (save_jpg(to_cream(fc, pm, 1.4), 'frame.jpg'), save_jpg(load(d + 'NormalGL.jpg'), 'frame_n.jpg', 92))
    # floor fines decals: the crushed-concrete scan itself, cut out where its own height map says there are particles,
    # thinning out from a drift line along one long side (the door's edge it was pushed from): edges break up along
    # real grain outlines. Four different drifts in a 2x2 atlas so no two decals repeat.
    S = 1024; h = S // 2
    p = load(f'{CC}/concrete_debris/2k/concrete_debris_diff_2k.jpg', (S, S))
    g = load(f'{CC}/concrete_debris/2k/concrete_debris_disp_2k.jpg', (S, S), 'L')
    gg = (g - g.mean()) / (g.std() + 1e-6)
    al = np.zeros((S, S), np.float32)
    for c in range(4):
        yy, xx = np.mgrid[0:h, 0:h] / (h - 1)
        n = noise2(h, h, 1.8, 20 + c, 2.0)
        dens = np.exp(-xx / (0.28 + 0.08 * c)) * sstep(0.0, 0.18, yy) * sstep(0.0, 0.18, 1 - yy) + 0.35 * n * np.exp(-xx / 0.5)
        oy, ox = (c // 2) * h, (c % 2) * h
        al[oy:oy + h, ox:ox + h] = (dens * 1.6 + 0.5 * gg[oy:oy + h, ox:ox + h]) > 0.95
    rgba = np.dstack([np.clip(p * 0.8 + p.mean(-1, keepdims=True) * 0.12, 0, 1), al])
    Image.fromarray((rgba * 255).astype(np.uint8), 'RGBA').save(os.path.join(TEXA, 'dust_decal.png'))
    out['dust'] = (TEXD + '/dust_decal.png', None)
    return out


# ---------------------------------------------------------------- mesh helpers
def mk_obj(name, bm, mats):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for k in mats: me.materials.append(K._mats[k])
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


def sharpen(ob, angle=32):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for f in bm.faces: f.smooth = True
    for e in bm.edges:
        if not e.is_manifold or e.calc_face_angle(0) > math.radians(angle): e.smooth = False
    bm.to_mesh(ob.data); bm.free()


def box_uv(bm, uvl, scale, faces):
    """Box projection by face normal; grain along y on x-facing faces (the split walls)."""
    for f in faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            c = lp.vert.co
            uv = (c.y, c.z) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.y, c.x))
            lp[uvl].uv = (uv[0] / scale, uv[1] / scale)


def tube(bm, uvl, path, rad, seg=8, flat=1.0, mat=0, cap=True, uvs=0.1, twist=0.0):
    """A swept section (ellipse squashed by flat) along a polyline with per-point radius."""
    pts = [Vector(p) for p in path]
    rings = []
    up = Vector((0, 0, 1))
    acc = 0.0
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = up - t * up.dot(t)
        if a.length < 1e-4: a = Vector((1, 0, 0)) - t * t.x
        a.normalize(); b = t.cross(a)
        if i: acc += (p - pts[i - 1]).length
        r = rad[i] if isinstance(rad, (list, tuple)) else rad
        ring = []
        for k in range(seg):
            th = 2 * math.pi * k / seg + twist * i
            ring.append(bm.verts.new(p + (a * math.sin(th) * flat + b * math.cos(th)) * r))
        rings.append((ring, acc))
    for i in range(len(rings) - 1):
        r0, a0 = rings[i]; r1, a1 = rings[i + 1]
        for k in range(seg):
            f = bm.faces.new((r0[k], r0[(k + 1) % seg], r1[(k + 1) % seg], r1[k])); f.material_index = mat
            for lp, (uu, vv) in zip(f.loops, ((a0, k), (a0, k + 1), (a1, k + 1), (a1, k))):
                lp[uvl].uv = (uu / uvs, vv / seg * 0.12)
    if cap:
        for idx, (ring, _) in ((0, rings[0]), (1, rings[-1])):
            try:
                f = bm.faces.new(ring if idx else list(reversed(ring))); f.material_index = mat
                for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / uvs, lp.vert.co.y / uvs)
            except ValueError: pass


def add_box(bm, uvl, c, size, mat, M=None, uvs=0.05):
    vs = []
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    for dz in (-hz, hz):
        for dy in (-hy, hy):
            for dx in (-hx, hx):
                p = Vector((dx, dy, dz))
                if M is not None: p = M @ p
                vs.append(bm.verts.new(Vector(c) + p))
    F = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]
    out = []
    for q in F:
        f = bm.faces.new([vs[i] for i in q]); f.material_index = mat; out.append(f)
    for f in out:
        f.normal_update(); n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            co = lp.vert.co
            uv = (co.y, co.z) if ax == 0 else ((co.x, co.z) if ax == 1 else (co.x, co.y))
            lp[uvl].uv = (uv[0] / uvs, uv[1] / uvs)
    return out


def disc(bm, uvl, c, r, h, mat, seg=20, r_top=None, uvs=0.05):
    r_top = r if r_top is None else r_top
    c = Vector(c)
    b = [bm.verts.new(c + Vector((r * math.cos(2 * math.pi * k / seg), r * math.sin(2 * math.pi * k / seg), 0))) for k in range(seg)]
    t = [bm.verts.new(c + Vector((r_top * math.cos(2 * math.pi * k / seg), r_top * math.sin(2 * math.pi * k / seg), h))) for k in range(seg)]
    fs = [bm.faces.new(t if h > 0 else list(reversed(t)))]
    for k in range(seg):
        q = (b[k], b[(k + 1) % seg], t[(k + 1) % seg], t[k])
        fs.append(bm.faces.new(q if h > 0 else tuple(reversed(q))))
    for f in fs:
        f.material_index = mat
        for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / uvs, (lp.vert.co.y + lp.vert.co.z) / uvs)
    return fs


# ---------------------------------------------------------------- the door slab
def grid_coords(lo, hi, step, extra):
    v = set(np.round(np.linspace(lo, hi, int(round((hi - lo) / step)) + 1), 6))
    for e in extra:
        if lo < e < hi: v.add(round(e, 6))
    v = sorted(v)
    out = [v[0]]
    for a in v[1:]:
        if a - out[-1] > 0.0009: out.append(a)
    if out[-1] != v[-1]: out[-1] = v[-1]
    return out


def door_slab():
    ex, ey = [], []
    for (a, b, c, d) in PANELS:
        for o in PROF_X: ex += [a + o, b - o]; ey += [c + o, d - o]
    xs = grid_coords(X0, X1, 0.018, ex)
    ys = grid_coords(Y0, Y1, 0.018, ey + [Y0 + 0.2, Y1 - 0.12])
    nx, ny = len(xs), len(ys)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    top = [[bm.verts.new((x, y, T - float(h_depth(x, y)))) for x in xs] for y in ys]
    bot = [[bm.verts.new((x, y, 0.0)) for x in xs] for y in ys]

    def fuv(f, fn):
        for lp in f.loops: lp[uvl].uv = fn(lp.vert.co)
    face_uv = lambda c: ((c.x - X0) / W, (c.y - Y0) / L)
    tile_uv = lambda c: (c.y + 0.31, c.x + 0.57)
    for j in range(ny - 1):
        for i in range(nx - 1):
            f = bm.faces.new((top[j][i], top[j][i + 1], top[j + 1][i + 1], top[j + 1][i])); f.material_index = 0; fuv(f, face_uv)
            f = bm.faces.new((bot[j][i], bot[j + 1][i], bot[j + 1][i + 1], bot[j][i + 1])); f.material_index = 1; fuv(f, tile_uv)

    def wall(a0, a1, b0, b1, along):
        f = bm.faces.new((b0, b1, a1, a0)); f.material_index = 1
        for lp in f.loops:
            c = lp.vert.co; lp[uvl].uv = ((c.y if along == 'y' else c.x) + 0.13, c.z + 0.71)
    for i in range(nx - 1):
        wall(top[0][i], top[0][i + 1], bot[0][i], bot[0][i + 1], 'x')
        wall(top[-1][i + 1], top[-1][i], bot[-1][i + 1], bot[-1][i], 'x')
    for j in range(ny - 1):
        wall(top[j + 1][0], top[j][0], bot[j + 1][0], bot[j][0], 'y')
        wall(top[j][-1], top[j + 1][-1], bot[j][-1], bot[j + 1][-1], 'y')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = mk_obj('door', bm, ['paint', 'paint_edge', 'wood'])
    K.log('door grid', nx, 'x', ny)
    return ob


def prism(name, poly, z0, z1):
    bm = bmesh.new(); bm.loops.layers.uv.new('UVMap')
    vb = [bm.verts.new((p[0], p[1], z0)) for p in poly]; vt = [bm.verts.new((p[0], p[1], z1)) for p in poly]
    n = len(poly)
    bm.faces.new(list(reversed(vb))); bm.faces.new(vt)
    for i in range(n):
        k = (i + 1) % n; bm.faces.new((vb[i], vb[k], vt[k], vt[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mk_obj(name, bm, ['wood'])


def crack_cutter():
    Lp = [(x, y) for x, y in CRACK]
    Rp = [(x + float(gap_at(y)), y) for x, y in CRACK]
    poly = Lp + list(reversed(Rp))
    clean = []
    for p in poly:
        if not clean or (abs(p[0] - clean[-1][0]) + abs(p[1] - clean[-1][1])) > 1e-6: clean.append(p)
    if abs(clean[0][0] - clean[-1][0]) + abs(clean[0][1] - clean[-1][1]) < 1e-6: clean.pop()
    return prism('cut_crack', clean, -0.05, T + 0.05)


def ragged_poly(cx0, cx1, cy0, cy1, r, n=18, amp=0.004):
    pts = []
    for (ax, ay, bx, by) in ((cx0, cy0, cx1, cy0), (cx1, cy0, cx1, cy1), (cx1, cy1, cx0, cy1), (cx0, cy1, cx0, cy0)):
        for k in range(n):
            t = k / n
            x = ax + (bx - ax) * t; y = ay + (by - ay) * t
            if k:
                if ax == bx: x += r.uniform(-amp, amp) * 0.5      # long sides (along the grain): small steps
                else: y += r.uniform(-amp, amp) * 1.6              # ends (across the grain): torn fibres
            pts.append((x, y))
    return pts


def notch_cutters():
    r = random.Random(21)
    obs = []
    # top hinge ripped out: a gouge in the hinge edge, deepest at the face, torn along the stile grain
    obs.append(prism('cut_notch', ragged_poly(X0 - 0.02, X0 + 0.021, NOTCH[0], NOTCH[1], r, 16, 0.006), 0.011, T + 0.03))
    obs.append(prism('cut_notch2', ragged_poly(X0 - 0.02, X0 + 0.009, NOTCH[0] + 0.02, NOTCH[1] - 0.025, r, 10, 0.004), 0.004, T + 0.03))
    # latch side: the latch tore the edge round its face plate
    obs.append(prism('cut_latch', ragged_poly(X1 - 0.012, X1 + 0.02, -0.075, 0.07, r, 12, 0.004), 0.024, T + 0.03))
    # the bottom lock corner crushed where it hit the floor
    poly = [(X1 - 0.055, Y0 - 0.02), (X1 + 0.02, Y0 - 0.02), (X1 + 0.02, Y0 + 0.07), (X1 - 0.004, Y0 + 0.052),
            (X1 - 0.011, Y0 + 0.035), (X1 - 0.02, Y0 + 0.03), (X1 - 0.026, Y0 + 0.014), (X1 - 0.041, Y0 + 0.006)]
    obs.append(prism('cut_corner', poly, 0.016, T + 0.03))
    # the lower panel punched through: a ragged hole, and from below a slightly larger pocket so the torn panel's
    # edge is a thin lip (a real panel is ~12 mm, not the full door thickness)
    obs.append(prism('cut_hole', hole_poly(0.0), -0.05, T + 0.05))
    obs.append(prism('cut_hole_pocket', hole_poly(0.014), -0.05, 0.022))
    return obs


def boolean(ob, cutters):
    for c in cutters:
        md = ob.modifiers.new('b_' + c.name, 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = c
        md.solver = 'EXACT'
        try: md.material_mode = 'TRANSFER'
        except Exception: pass
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
        bpy.ops.object.modifier_apply(modifier=md.name)
        bpy.data.objects.remove(c, do_unlink=True)


def finish_door(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    uvl = bm.loops.layers.uv.active
    names = [m.name for m in ob.data.materials]
    wi = names.index('hq_wood')
    newf = []
    for f in bm.faces:
        if names[f.material_index] not in ('hq_paint', 'hq_paint_edge'):
            f.material_index = wi; newf.append(f)
    bm.normal_update()
    box_uv(bm, uvl, 0.55, newf)
    for v in bm.verts:
        c = v.co
        v.co = Vector(deform((c.x, c.y, c.z), side_of(c.x, c.y)))
    bm.to_mesh(ob.data); bm.free()
    while len(ob.data.materials) > 3: ob.data.materials.pop()
    K.log('door faces', len(ob.data.polygons), 'wood faces', len(newf))


# ---------------------------------------------------------------- splinters: long torn fibres
def splinters(bm, uvl):
    r = random.Random(33)
    count = 0

    def one(base, direction, length, wid, thick, lift, curl, side, droop=2.0):
        nonlocal count
        d = Vector(direction).normalized()
        sd = Vector((-d.y, d.x, 0))
        path = []
        for k in range(6):
            t = k / 5
            p = Vector(base) + d * (length * t) + sd * (curl * t * t) + Vector((0, 0, lift * t ** droop))
            path.append(Vector(deform(tuple(p), side)) if side is not None else p)
        rad = [wid * (1 - 0.85 * (k / 5) ** 1.3) + 0.0003 for k in range(6)]
        tube(bm, uvl, path, rad, seg=4, flat=thick / wid, mat=0, uvs=0.25, twist=r.uniform(-0.15, 0.15))
        count += 1
    k = 0
    while k < len(CRACK) - 2:
        x, y = CRACK[k]
        if y < Y0 + 0.005 or y > TIP_Y - 0.05: k += 1; continue
        in_rail = (y < Y0 + 0.2) or (-0.09 < y < 0.09)
        for side in (0, 1):
            if r.random() < (0.55 if in_rail else 0.35):
                g = float(gap_at(y))
                bx = x + (g + 0.0006 if side else -0.0006)
                z = r.uniform(0.25, 0.95) * (T - float(h_depth(bx, y)))
                if in_rail:   # cross-grain teeth: fibres along x into the gap
                    dvec = (-1 if side else 1, r.uniform(-0.15, 0.15), 0); ln = r.uniform(0.006, 0.03)
                else:         # along the grain: slivers lying along the split
                    dvec = (r.uniform(-0.08, 0.08) + (-0.05 if side else 0.05), r.choice((-1, 1)), 0)
                    ln = r.uniform(0.02, 0.11) if r.random() < 0.6 else r.uniform(0.09, 0.2)
                one((bx, y, z), dvec, ln, r.uniform(0.0012, 0.0045), r.uniform(0.0006, 0.0018),
                    r.uniform(-0.002, 0.009), r.uniform(-0.004, 0.004), side)
        k += r.choice((1, 1, 2))
    for i in range(7):     # the bottom end of the split: a splayed fan of fibres
        side = i % 2
        x = CRACK[1][0] + (GAP + 0.0006 if side else -0.0006)
        one((x, Y0 + 0.004 + r.uniform(0, 0.02), r.uniform(0.004, T - 0.004)),
            (r.uniform(-0.6, 0.6), -1, 0), r.uniform(0.015, 0.06), r.uniform(0.0015, 0.004), 0.001,
            r.uniform(-0.002, 0.006), r.uniform(-0.006, 0.006), side)
    for i in range(16):    # torn hinge mortise: fibres ripped along the stile grain, curling up
        y = r.uniform(NOTCH[0], NOTCH[1])
        end = y < (NOTCH[0] + NOTCH[1]) / 2
        one((X0 + r.uniform(0.002, 0.02), y, T - r.uniform(0.004, 0.014)),
            (r.uniform(-0.5, -0.05), -1 if end else 1, 0), r.uniform(0.01, 0.07), r.uniform(0.0015, 0.005),
            r.uniform(0.0008, 0.002), r.uniform(0.002, 0.016), r.uniform(-0.005, 0.005), 0)
    for i in range(8):     # latch tear
        y = r.uniform(-0.07, 0.065)
        one((X1 - r.uniform(0.002, 0.01), y, T - r.uniform(0.002, 0.012)),
            (r.uniform(0.05, 0.6), r.choice((-1, 1)), 0), r.uniform(0.008, 0.04), r.uniform(0.0015, 0.004),
            0.001, r.uniform(0.0, 0.01), r.uniform(-0.004, 0.004), 1)
    for i in range(6):     # crushed corner
        one((X1 - r.uniform(0.01, 0.04), Y0 + r.uniform(0.006, 0.03), r.uniform(0.012, 0.02)),
            (r.uniform(0.2, 1.0), r.uniform(-1, -0.2), 0), r.uniform(0.01, 0.035), r.uniform(0.0015, 0.004),
            0.001, r.uniform(0.0, 0.008), r.uniform(-0.004, 0.004), 1)
    # the punched panel: torn panel fingers and fibres round the hole, pushed in and bent down into it (long ones
    # at the grain ends, short stubs across the grain)
    # clustered: torn fingers come in groups where the panel tore along the grain, bare rim elsewhere
    clus = [r.uniform(0, 2 * math.pi) for _ in range(4)]
    for i in range(12):
        c = r.choice(clus)
        a = c + r.gauss(0, 0.28)
        k = int(round(a / (2 * math.pi) * HOLE_N)) % HOLE_N
        a = 2 * math.pi * k / HOLE_N
        along = abs(math.sin(a))
        rr = HOLE_R[k] - r.uniform(0.0, 0.006)
        bx, by = HOLE_C[0] + rr * math.cos(a), HOLE_C[1] + rr * math.sin(a)
        inward = Vector((-math.cos(a), -math.sin(a), 0))
        grain = Vector((r.uniform(-0.12, 0.12), -math.copysign(1, math.sin(a)), 0))
        dvec = (inward * (0.25 + 0.5 * (1 - along)) + grain * (0.4 + 0.6 * along)).normalized()
        big = False
        ln = r.uniform(0.012, 0.045) * (0.6 + along) * (1.4 if big else 1.0)
        wid = r.uniform(0.004, 0.011) if big else r.uniform(0.0012, 0.0045)
        one((bx, by, r.uniform(0.024, T - 0.008)), tuple(dvec), ln, wid,
            r.uniform(0.0015, 0.0035) if big else r.uniform(0.0006, 0.0016),
            -r.uniform(0.004, 0.02) * (0.4 + along), r.uniform(-0.008, 0.008), 0, droop=r.uniform(1.2, 2.2))
    # what fell through: panel slivers lying on the floor under the hole
    for i in range(9):
        ang = r.uniform(-0.5, 0.5) + math.pi / 2
        bx = HOLE_C[0] + r.uniform(-0.06, 0.05); by = HOLE_C[1] + r.uniform(-0.1, 0.09)
        wid = r.uniform(0.003, 0.012)
        one((bx, by, wid * 0.25 + 0.0006), (math.cos(ang), math.sin(ang), 0), r.uniform(0.03, 0.12), wid,
            r.uniform(0.0015, 0.004), r.uniform(-0.0005, 0.004), r.uniform(-0.01, 0.01), None)
    K.log('splinters', count)


# ---------------------------------------------------------------- the punched panel's flaps: pieces of the panel still
# hanging from the hole's rim, bent down into it (painted face up, the panel's own paint and grain carried with them)
def hole_flaps():
    r = random.Random(123)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    rim = hole_poly(0.0007)        # tucked a hair into the torn wall so no dark seam shows round the flap's root
    zb = 0.022
    zt = T - float(h_depth(HOLE_C[0], HOLE_C[1]))
    floor_local = -z_plane(HOLE_C[0], HOLE_C[1]) + 0.0015
    # (start index, span in rim steps, tip reach as a fraction of the radius, bend degrees)
    specs = [(int(HOLE_N * 0.20), 15, 0.78, 62), (int(HOLE_N * 0.68), 13, 0.7, 38), (int(HOLE_N * 0.43), 9, 0.5, 24),
             (int(HOLE_N * 0.90), 7, 0.45, 50)]
    for (k0, span, reach, bend) in specs:
        ks = [(k0 + i) % HOLE_N for i in range(span + 1)]
        arc = [rim[k] for k in ks]
        amid = 2 * math.pi * (k0 + span / 2) / HOLE_N
        rmid = HOLE_R[(k0 + span // 2) % HOLE_N]
        tip = (HOLE_C[0] + math.cos(amid) * rmid * (1 - reach) + r.uniform(-0.01, 0.01),
               HOLE_C[1] + math.sin(amid) * rmid * (1 - reach) + r.uniform(-0.01, 0.01))

        def jag(a, b, n, amp):
            out = []
            dx, dy = b[0] - a[0], b[1] - a[1]; ln = math.hypot(dx, dy) + 1e-9
            px, py = -dy / ln, dx / ln
            along = abs(dy) / ln                         # torn along the grain (y): straighter
            for i in range(1, n):
                t = i / n
                j = r.uniform(-amp, amp) * (1.0 - 0.6 * along)
                out.append((a[0] + dx * t + px * j, a[1] + dy * t + py * j))
            return out
        # two pieces folded along the chord between the arc's ends: the sliver of panel beyond the chord stays in
        # the panel's plane, the rest hangs down into the hole
        flap = [arc[-1]] + jag(arc[-1], tip, 6, 0.006) + [tip] + jag(tip, arc[0], 6, 0.006) + [arc[0]]
        a3, b3 = Vector((arc[0][0], arc[0][1], zt)), Vector((arc[-1][0], arc[-1][1], zt))
        axis = (b3 - a3).normalized()
        tipv = Vector((tip[0], tip[1], zt))
        sgn = 1
        for sg in (1, -1):
            if (Matrix.Rotation(math.radians(bend) * sg, 3, axis) @ (tipv - a3)).z < 0: sgn = sg; break
        ang = math.radians(bend)
        dist = (tipv - a3 - axis * (tipv - a3).dot(axis)).length
        lim = (zt - floor_local) / max(dist, 1e-6)
        if math.sin(ang) > lim: ang = math.asin(min(lim, 1.0))
        R = Matrix.Rotation(ang * sgn, 3, axis)
        for poly, rot in ((arc, False), (flap, True)):
            if len(poly) < 3: continue
            vb = [bm.verts.new((x, y, zb)) for x, y in poly]
            vt = [bm.verts.new((x, y, zt)) for x, y in poly]
            n = len(poly)
            try:
                top = bm.faces.new(vt); bot = bm.faces.new(list(reversed(vb)))
            except ValueError:
                continue
            top.material_index = 0; bot.material_index = 1
            for lp in top.loops: lp[uvl].uv = ((lp.vert.co.x - X0) / W, (lp.vert.co.y - Y0) / L)
            sides = []
            for i in range(n):
                f = bm.faces.new((vb[i], vb[(i + 1) % n], vt[(i + 1) % n], vt[i])); f.material_index = 1; sides.append(f)
            bm.normal_update()
            box_uv(bm, uvl, 0.55, [bot] + sides)
            if rot:
                for v in vb + vt: v.co = a3 + R @ (v.co - a3)
    for v in bm.verts: v.co = Vector(deform(tuple(v.co), 0))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mk_obj('flaps', bm, ['paint', 'wood'])



# ---------------------------------------------------------------- hardware on the door (built flat, then deformed)
def hardware_door(bm, uvl):
    groups = []

    def grp(fn, side):
        before = set(bm.verts)
        fn(); groups.append(([v for v in bm.verts if v not in before], side))
    lx, ly = LEVER
    zt = T

    def lever():
        # 1970s long backplate in anodised aluminium: rounded plate, lever boss at the top, key slot below; the blast
        # tore its lower screw out so the bottom end has sprung up off the face
        y_top, y_bot, hw, cr, th = ly + 0.058, ly - 0.178, 0.0235, 0.009, 0.0032
        ring = []
        for (cx, cy, a0) in ((lx + hw - cr, y_top - cr, 0), (lx - hw + cr, y_top - cr, 90),
                             (lx - hw + cr, y_bot + cr, 180), (lx + hw - cr, y_bot + cr, 270)):
            for k in range(5):
                a = math.radians(a0 + 90 * k / 4)
                ring.append((cx, cy, math.cos(a), math.sin(a)))
        lo = [bm.verts.new((cx + cr * ca, cy + cr * sa, zt)) for cx, cy, ca, sa in ring]
        hi = [bm.verts.new((cx + (cr - 0.0013) * ca, cy + (cr - 0.0013) * sa, zt + th)) for cx, cy, ca, sa in ring]
        n = len(ring)
        fs = [bm.faces.new(hi), bm.faces.new(list(reversed(lo)))]
        for i in range(n):
            fs.append(bm.faces.new((lo[i], lo[(i + 1) % n], hi[(i + 1) % n], hi[i])))
        for f in fs:
            f.material_index = 0
            for lp in f.loops: lp[uvl].uv = ((lp.vert.co.x - lx) / 0.12 + 0.3, (lp.vert.co.y - ly) / 0.12 + 0.2)
        for v in lo + hi:                         # spring the torn lower end up off the door
            dy = (ly - 0.105) - v.co.y
            if dy > 0: v.co.z += 1.7 * dy * dy + 0.02 * dy
        zp = zt + th
        disc(bm, uvl, (lx, ly, zp - 0.0005), 0.0125, 0.0055, 0, 24, 0.0105)
        path = [(lx, ly, zp + 0.004), (lx, ly, zp + 0.017), (lx - 0.006, ly + 0.001, zp + 0.027),
                (lx - 0.022, ly + 0.004, zp + 0.029), (lx - 0.06, ly + 0.012, zp + 0.023),
                (lx - 0.095, ly + 0.022, zp + 0.015), (lx - 0.121, ly + 0.03, zp + 0.0095)]
        tube(bm, uvl, path, [0.0078, 0.0078, 0.0082, 0.0088, 0.0094, 0.0099, 0.0096], seg=12, flat=0.6, mat=0, uvs=0.06)
        # key slot (dark: steel material, sunk into the plate) and the screws
        ky = ly - 0.07
        disc(bm, uvl, (lx, ky + 0.004, zp + 0.0002), 0.0036, -0.006, 1, 10)
        add_box(bm, uvl, (lx, ky - 0.002, zp - 0.0028), (0.0028, 0.011, 0.006), 1)
        disc(bm, uvl, (lx, y_top - 0.011, zp - 0.0003), 0.0034, 0.0012, 1, 10, 0.0026)
        # the lower screw: pulled half out, bent, sticking up through its hole
        sz = zp + 1.7 * 0.06 ** 2 + 0.0012
        tube(bm, uvl, [(lx, y_bot + 0.011, zt - 0.004), (lx + 0.0008, y_bot + 0.011, sz + 0.004),
                       (lx + 0.003, y_bot + 0.0125, sz + 0.009)], [0.0016, 0.0017, 0.0017], seg=6, mat=1, uvs=0.03)
        disc(bm, uvl, (lx + 0.003, y_bot + 0.0125, sz + 0.009), 0.0035, 0.0014, 1, 10, 0.0028)
    grp(lever, 1)

    def latch():
        add_box(bm, uvl, (X1 - 0.0008, 0.0, T * 0.4), (0.0028, 0.20, 0.019), 0)
        add_box(bm, uvl, (X1 + 0.006, 0.012, T * 0.4), (0.014, 0.024, 0.011), 0)
        add_box(bm, uvl, (X1 + 0.004, -0.035, T * 0.4), (0.010, 0.012, 0.009), 1)
    grp(latch, 1)

    def hinge_leaf_door():
        y0, y1 = HINGE_B
        add_box(bm, uvl, (X0 + 0.0012, (y0 + y1) / 2, T * 0.55), (0.0032, y1 - y0, 0.030), 1)
        for k, (yy, zz) in enumerate(((NOTCH[0] + 0.025, 0.02), (NOTCH[0] + 0.07, 0.016), (NOTCH[1] - 0.03, 0.022))):
            p = [(X0 + 0.012, yy, zz - 0.012), (X0 + 0.004, yy, zz), (X0 - 0.004 - 0.003 * k, yy + 0.003, zz + 0.008)]
            tube(bm, uvl, p, [0.0018, 0.0021, 0.0021], seg=6, mat=1, uvs=0.03)
            disc(bm, uvl, p[-1], 0.0042, 0.0025, 1, 10, 0.003)
    grp(hinge_leaf_door, 0)
    return groups


def deform_groups(groups):
    for vs, side in groups:
        for v in vs: v.co = Vector(deform(tuple(v.co), side))


# ---------------------------------------------------------------- plaster lumps
def lump(bm, uvl, c, size, r, mat=0, sub=2, rough=0.35):
    """A broken plaster/concrete lump resting at c (its base at c.z), exact height size[2]."""
    sx, sy, sz = size
    res = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    vs = res['verts']
    seed = Vector((r.uniform(-50, 50), r.uniform(-50, 50), r.uniform(-50, 50)))
    rot = Matrix.Rotation(r.uniform(0, 6.283), 3, 'Z')
    cuts = [(Vector((r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(0.2, 1))).normalized(), r.uniform(0.35, 0.6))
            for _ in range(3)]
    for v in vs:
        p = v.co.copy()
        n = mnoise.noise(p * 1.4 + seed) * rough + mnoise.noise(p * 3.7 + seed) * rough * 0.45
        p = p * (1.0 + n)
        for cut, off in cuts:                # broken plane facets: angular fracture faces, not a pebble
            d = p.dot(cut) - off
            if d > 0: p -= cut * d * 0.9
        p.z = max(p.z, -0.35)
        v.co = Vector((p.x * sx / 2, p.y * sy / 2, p.z))
    zs = [v.co.z for v in vs]; z0, z1 = min(zs), max(zs)
    for v in vs:
        z = (v.co.z - z0) / max(z1 - z0, 1e-6) * sz
        v.co = Vector(c) + rot @ Vector((v.co.x, v.co.y, z))
    fs = list({f for v in vs for f in v.link_faces})
    bm.normal_update()
    for f in fs:
        f.material_index = mat; f.smooth = False
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            co = lp.vert.co
            uv = (co.y, co.z) if ax == 0 else ((co.x, co.z) if ax == 1 else (co.x, co.y))
            lp[uvl].uv = (uv[0] / 0.25 + seed.x, uv[1] / 0.25 + seed.y)
    return vs


# ---------------------------------------------------------------- the jamb chunk, its hinge, the loose top hinge
def jamb_and_hinges(bm_w, uvl_w, bm_m, uvl_m, bm_p, uvl_p):
    r = random.Random(55)
    # jamb chunk lying flat beside the hinge edge, its inner edge under the door (the door's edge rests on it)
    jx0, jx1 = X0 - 0.058, X0 + 0.024
    jy0, jy1 = HINGE_B[0] - 0.26, HINGE_B[1] + 0.31
    zt = 0.031
    nseg = 26
    ys = np.linspace(jy0, jy1, nseg)
    sec = [(jx0, 0.0), (jx1, 0.0), (jx1, zt), (jx0 + 0.026, zt), (jx0 + 0.026, zt + 0.012), (jx0, zt + 0.012)]
    rings = []
    for k, y in enumerate(ys):
        ring = []
        for s, (sx, sz) in enumerate(sec):
            jit = r.uniform(-0.035, 0.035) if k in (0, nseg - 1) else 0.0
            z = sz + (0.0008 * math.sin(k * 0.7) if sz > 0 else 0.0)
            ring.append(bm_w.verts.new((sx, float(y) + jit, z)))
        rings.append(ring)
    ns = len(sec)
    U0, U1, V0, V1 = 742 / 1024, 822 / 1024, 1 - 2000 / 2048, 1 - 1430 / 2048
    for k in range(nseg - 1):
        t0, t1 = k / (nseg - 1), (k + 1) / (nseg - 1)
        for s in range(ns):
            a, b = rings[k][s], rings[k][(s + 1) % ns]
            c, d = rings[k + 1][(s + 1) % ns], rings[k + 1][s]
            f = bm_w.faces.new((a, d, c, b)); f.material_index = 0
            uu0 = U0 + (U1 - U0) * s / ns; uu1 = U0 + (U1 - U0) * (s + 1) / ns
            for lp, uv in zip(f.loops, ((uu0, V0 + (V1 - V0) * t0), (uu0, V0 + (V1 - V0) * t1),
                                        (uu1, V0 + (V1 - V0) * t1), (uu1, V0 + (V1 - V0) * t0))):
                lp[uvl_w].uv = uv
    for idx, ring in ((0, rings[0]), (1, rings[-1])):      # broken ends: torn raw wood
        f = bm_w.faces.new(ring if idx else list(reversed(ring))); f.material_index = 1
        for lp in f.loops: lp[uvl_w].uv = (lp.vert.co.x / 0.3, lp.vert.co.z / 0.3)
    bmesh.ops.recalc_face_normals(bm_w, faces=bm_w.faces)
    # fibres at the jamb's broken ends
    for idx, ring in ((0, rings[0]), (1, rings[-1])):
        for i in range(6):
            yb = sum(v.co.y for v in ring) / ns
            base = (r.uniform(jx0 + 0.004, jx1 - 0.004), yb, r.uniform(0.004, zt - 0.004))
            dirn = -1 if idx == 0 else 1
            ln = r.uniform(0.015, 0.07)
            path = [Vector(base) + Vector((r.uniform(-0.1, 0.1) * ln * t, dirn * ln * t, 0.004 * t * t)) for t in (0, 0.25, 0.5, 0.75, 1)]
            rad = [0.003 * (1 - 0.8 * t) + 0.0003 for t in (0, 0.25, 0.5, 0.75, 1)]
            tube(bm_w, uvl_w, path, rad, seg=4, flat=0.4, mat=1, uvs=0.25)
    # the bottom hinge: knuckle at the door's edge, frame leaf wrenched down onto the jamb top, screwed
    y0, y1 = HINGE_B
    zd = z_plane(X0, (y0 + y1) / 2)
    kx, kz = X0 - 0.0035, zd + T * 0.55 + 0.016
    tube(bm_m, uvl_m, [(kx, y0 - 0.004, kz), (kx, y1 + 0.004, kz)], 0.0058, seg=12, mat=1, uvs=0.04)
    for yy in (y0 + 0.003, (y0 + y1) / 2, y1 - 0.003):
        tube(bm_m, uvl_m, [(kx, yy - 0.0006, kz), (kx, yy + 0.0006, kz)], 0.0063, seg=12, mat=1, uvs=0.04)
    leaf = [(kx - 0.002, kz - 0.002), (kx - 0.012, kz - 0.010), (jx0 + 0.030, zt + 0.0014), (jx0 + 0.006, zt + 0.0014)]
    for i in range(len(leaf) - 1):
        (ax, az), (bx, bz) = leaf[i], leaf[i + 1]
        ang = math.atan2(bz - az, bx - ax); ln = math.hypot(bx - ax, bz - az)
        add_box(bm_m, uvl_m, ((ax + bx) / 2, (y0 + y1) / 2, (az + bz) / 2), (ln + 0.002, y1 - y0, 0.0026), 1,
                Matrix.Rotation(-ang, 3, 'Y'))
    for yy in (y0 + 0.02, y1 - 0.02):
        disc(bm_m, uvl_m, (jx0 + 0.017, yy, zt + 0.0027), 0.0042, 0.0016, 1, 10, 0.0034)
    # fixings pulled out of the wall, sticking out of the jamb's back
    for yy in (jy0 + 0.09, jy1 - 0.12):
        tube(bm_m, uvl_m, [(jx0 + 0.008, yy, 0.012), (jx0 - 0.02, yy + 0.004, 0.012), (jx0 - 0.045, yy + 0.012, 0.009)],
             [0.0022, 0.0022, 0.002], seg=6, mat=1, uvs=0.03)
    # wall plaster torn off with the jamb, still stuck along its back edge
    for k in range(3):
        c = (jx0 - 0.014 - 0.008 * k, jy0 + 0.17 + 0.13 * k + r.uniform(-0.02, 0.02), 0.0)
        lump(bm_p, uvl_p, c, (r.uniform(0.04, 0.06), r.uniform(0.06, 0.1), r.uniform(0.014, 0.024)), r, mat=0, rough=0.25)
    # the loose top hinge on the floor: one leaf flat on the floor, the other propped open, bent screws
    hx, hy = X0 - 0.15, 0.92
    M1 = Matrix.Rotation(math.radians(13), 3, 'Z')
    add_box(bm_m, uvl_m, Vector((hx, hy, 0.0013)) + M1 @ Vector((-0.016, 0, 0)), (0.032, 0.10, 0.0026), 1, M1)
    tube(bm_m, uvl_m, [Vector((hx, hy, 0.0058)) + M1 @ Vector((0, -0.052, 0)), Vector((hx, hy, 0.0058)) + M1 @ Vector((0, 0.052, 0))],
         0.0058, seg=12, mat=1, uvs=0.04)
    M2 = M1 @ Matrix.Rotation(math.radians(-28), 3, 'Y')
    add_box(bm_m, uvl_m, Vector((hx, hy, 0.0058)) + M2 @ Vector((0.017, 0, 0)), (0.032, 0.10, 0.0026), 1, M2)
    for k, yy in enumerate((-0.03, 0.0, 0.03)):
        base = Vector((hx, hy, 0.0058)) + M2 @ Vector((0.022, yy, 0.0))
        bend = Vector((0.004 * (k - 1), 0.003, 0.0))
        tube(bm_m, uvl_m, [base + M2 @ Vector((0, 0, 0.002)), base + M2 @ Vector((0, 0, -0.012)) + bend,
                           base + M2 @ Vector((0.002, 0, -0.024)) + bend * 2.5], [0.0018, 0.0018, 0.0012], seg=6, mat=1, uvs=0.03)
        disc(bm_m, uvl_m, base + M2 @ Vector((0, 0, 0.0013)), 0.0042, 0.0016, 1, 10, 0.0034)
    return jy0, jy1, jx0, jx1


# ---------------------------------------------------------------- debris: supports, fines, crumbs on top
def debris(bm, uvl, door_bvh, jamb):
    r = random.Random(77)
    jy0, jy1, jx0, jx1 = jamb

    def bottom_at(x, y):
        hit = door_bvh.ray_cast(Vector((x, y, -0.5)), Vector((0, 0, 1)), 2.0)
        return hit[0].z if hit[0] is not None else None

    def top_at(x, y):
        hit = door_bvh.ray_cast(Vector((x, y, 0.6)), Vector((0, 0, -1)), 2.0)
        return hit[0] if hit[0] is not None else None
    # supports: lumps the door actually rests on (height = the door's underside there)
    sup = [(X0 + 0.035, 0.62, 0.09, 0.07, 1), (X0 + 0.06, 0.22, 0.05, 0.055, 0),
           (X1 - 0.05, 0.86, 0.045, 0.04, 0), (X1 - 0.25, 0.70, 0.04, 0.03, 1), (0.04, -0.5, 0.025, 0.04, 0),
           (-0.08, 0.2, 0.035, 0.03, 0), (0.05, -0.86, 0.03, 0.03, 1)]
    for (x, y, sx, sy, m) in sup:
        zb = bottom_at(x, y)
        if zb is None or zb < 0.003: continue
        lump(bm, uvl, (x, y, 0.0), (sx, sy, zb + 0.0012), r, mat=m, rough=0.25)
    pts = []
    pts += [(X1 + r.uniform(0.0, 0.05), Y0 + 0.05 + r.random() * 1.2) for _ in range(26)]
    pts += [(r.uniform(0.05, X1), Y0 - r.uniform(0.0, 0.05)) for _ in range(14)]
    pts += [(r.uniform(X0, X1), Y1 + r.uniform(0.0, 0.08)) for _ in range(12)]
    pts += [(X0 - r.uniform(0.0, 0.09), r.random() * 0.95) for _ in range(14)]
    pts += [(jx0 - r.uniform(0.0, 0.05), jy0 + r.random() * (jy1 - jy0)) for _ in range(10)]
    pts += [(r.uniform(-0.9, 0.9), r.uniform(-1.3, 1.3)) for _ in range(30)]
    n_floor = 0
    for (x, y) in pts:
        if X0 - 0.004 < x < X1 + 0.012 and Y0 - 0.004 < y < Y1 + 0.004: continue
        if jx0 - 0.006 < x < jx1 and jy0 - 0.04 < y < jy1 + 0.04: continue
        if abs(x - (X0 - 0.15)) < 0.04 and abs(y - 0.92) < 0.07: continue
        s = r.uniform(0.006, 0.022) if r.random() < 0.85 else r.uniform(0.025, 0.06)
        lump(bm, uvl, (x, y, 0.0), (s * r.uniform(0.8, 1.4), s * r.uniform(0.8, 1.4), s * r.uniform(0.35, 0.7)), r,
             mat=0 if r.random() < 0.7 else 1, sub=1 if s < 0.02 else 2)
        n_floor += 1
    n_top = 0
    for i in range(34):
        x = r.uniform(X0 + 0.012, X1 - 0.012); y = r.uniform(Y0 + 0.012, Y1 - 0.012)
        if abs(x - float(crack_x(y))) < 0.014 and y < TIP_Y: continue
        if abs(x - LEVER[0]) < 0.06 and -0.2 < y - LEVER[1] < 0.08: continue
        if float(hole_dist(x, y)) < 0.012: continue
        p = top_at(x, y)
        if p is None: continue
        # mostly crumbs and flat flakes of ceiling plaster; settled lower in the coves
        s = r.uniform(0.004, 0.011) if r.random() < 0.8 else r.uniform(0.014, 0.03)
        lump(bm, uvl, (p.x, p.y, p.z - 0.0008), (s * r.uniform(0.8, 1.6), s * r.uniform(0.8, 1.6), s * r.uniform(0.18, 0.4)), r,
             mat=0 if r.random() < 0.75 else 1, sub=1)
        n_top += 1
    # seen through the hole: crumbs and a broken lump on the floor under it
    for i in range(7):
        x = HOLE_C[0] + r.uniform(-0.05, 0.05); y = HOLE_C[1] + r.uniform(-0.09, 0.09)
        zb = bottom_at(x, y)
        s = r.uniform(0.006, 0.02)
        h = min(s * r.uniform(0.4, 0.7), (zb if zb else 0.02) - 0.002)
        lump(bm, uvl, (x, y, 0.0), (s * r.uniform(0.8, 1.4), s * r.uniform(0.8, 1.4), max(h, 0.003)), r, mat=1, sub=1)
    K.log('lumps floor', n_floor, 'top', n_top)


def dust_decals():
    m = K.Mesh()
    # (x, y, across, along, rz, atlas cell, flip): each strip's dense side lies against the door's edge
    spots = [(X1 + 0.002, -0.55, 0.16, 0.55, 3, 0, 1), (X1 + 0.002, 0.38, 0.12, 0.38, -5, 1, 1),
             (0.12, Y0 - 0.004, 0.13, 0.48, 92, 2, -1), (X0 - 0.002, 0.42, 0.14, 0.5, 2, 3, -1),
             (X0 - 0.07, -0.66, 0.11, 0.42, -3, 1, -1), (-0.12, Y1 + 0.004, 0.11, 0.5, 88, 0, 1)]
    for k, (x, y, sx, sy, rz, cell, fl) in enumerate(spots):
        M = K.Mt(x, y, 0.001 + 0.0003 * k, rz)
        u0, v0 = (cell % 2) * 0.5, 1 - (cell // 2) * 0.5 - 0.5
        # u runs across the strip from the dense edge (u0) outwards
        xs = (0, sx) if fl > 0 else (0, -sx)
        m.face([(xs[0], -sy / 2, 0), (xs[1], -sy / 2, 0), (xs[1], sy / 2, 0), (xs[0], sy / 2, 0)],
               [(u0, v0), (u0 + 0.5, v0), (u0 + 0.5, v0 + 0.5), (u0, v0 + 0.5)], 'dust', M=M)
    return m.build('dust')


# ---------------------------------------------------------------- build
def build():
    K.start()
    a, n = tex_door()
    tx = tex_tiles()
    K.material('paint', alb=a, nrm=n, rough=0.6)
    K.material('paint_edge', alb=tx['paint_edge'][0], nrm=tx['paint_edge'][1], rough=0.65)
    K.material('wood', alb=tx['wood'][0], nrm=tx['wood'][1], rough=0.85)
    K.material('frame', alb=tx['frame'][0], nrm=tx['frame'][1], rough=0.7)
    K.material('alu', alb=tx['alu'][0], nrm=tx['alu'][1], rough=0.5, metal=0.35)
    K.material('steel', alb=tx['steel'][0], nrm=tx['steel'][1], rough=0.55, metal=0.35)
    K.material('plaster', alb=tx['plaster'][0], nrm=tx['plaster'][1], rough=0.9)
    K.material('concrete', alb=tx['concrete'][0], nrm=tx['concrete'][1], rough=0.9)
    K.material('dust', alb=tx['dust'][0], rough=0.95, cutout=True)

    door = door_slab()
    boolean(door, [crack_cutter()] + notch_cutters())
    finish_door(door)
    sharpen(door, 30)

    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    splinters(bm, uvl)
    spl = mk_obj('splinters', bm, ['wood'])
    flp = hole_flaps(); sharpen(flp, 35)

    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    groups = hardware_door(bm, uvl)
    deform_groups(groups)
    hw = mk_obj('hardware', bm, ['alu', 'steel']); sharpen(hw, 40)

    bw = bmesh.new(); uw = bw.loops.layers.uv.new('UVMap')
    bmm = bmesh.new(); um = bmm.loops.layers.uv.new('UVMap')
    bp = bmesh.new(); up = bp.loops.layers.uv.new('UVMap')
    jamb = jamb_and_hinges(bw, uw, bmm, um, bp, up)
    jb = mk_obj('jamb', bw, ['frame', 'wood']); sharpen(jb, 35)
    hm = mk_obj('hinges', bmm, ['alu', 'steel']); sharpen(hm, 40)
    wp = mk_obj('wallplaster', bp, ['plaster'])

    bvh = BVHTree.FromObject(door, bpy.context.evaluated_depsgraph_get())
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    debris(bm, uvl, bvh, jamb)
    lumps = mk_obj('lumps', bm, ['plaster', 'concrete'])
    dd = dust_decals()

    obs = [door, spl, flp, hw, jb, hm, wp, lumps, dd]
    K.bake_ao(obs, samples=int(os.environ.get('HQ_AO', '24')), distance=0.12, strength=0.8)
    for d in dd.data.color_attributes['Col'].data: d.color = (0.97, 0.97, 0.97, 1.0)   # 4-vertex decals: no AO
    size = K.finish(NAME, obs)
    K.log('size', size)
    return size


REVIEW = '/mnt/project-files/relic_shop/hq/review/furn_war_door_blown_vs_ref.jpg'


def review_renders(spp=96):
    """Cycles renders of the exported .glb in a dim room lit by one window: vertex colours through a 2.2 power
    (the engine multiplies the sRGB texel by the stored linear value), a wide three-quarter and two close looks."""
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
    # door centre from the painted face's extent
    pts = []
    for o in obs:
        me = o.data
        for poly in me.polygons:
            mat = me.materials[poly.material_index]
            if mat and mat.name.startswith('hq_paint') and not mat.name.startswith('hq_paint_edge'):
                pts.extend(o.matrix_world @ me.vertices[i].co for i in poly.vertices[:1])
    xs = [p.x for p in pts]; ys = [p.y for p in pts]
    dc = Vector(((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, 0))
    sc = bpy.context.scene
    sc.cycles.samples = spp; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.42, 0.40, 0.37, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.12
    bpy.ops.mesh.primitive_plane_add(size=12, location=(0, 0, -0.0005))
    fm = bpy.data.materials.new('floor'); fm.use_nodes = True
    fm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.24, 0.225, 0.2, 1)
    fm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.8
    bpy.context.active_object.data.materials.append(fm)
    # the window: a big soft area light low on one side, warm-white daylight, plus a dim bounce from the other side
    ld = bpy.data.lights.new('window', 'AREA'); ld.energy = 380; ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.2
    ld.color = (1.0, 0.96, 0.9)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-2.6, 0.8, 1.5); lo.rotation_euler = (Vector((0, 0, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    lb = bpy.data.lights.new('bounce', 'AREA'); lb.energy = 90; lb.size = 3.0; lb.color = (0.9, 0.92, 1.0)
    bo = bpy.data.objects.new('bounce', lb); sc.collection.objects.link(bo)
    bo.location = (2.5, -1.5, 2.2); bo.rotation_euler = (Vector((0, 0, 0)) - bo.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    shots = [('wide', (1280, 800), dc + Vector((0, 0, 0.02)), Vector((1.25, -1.9, 1.45)), 40),
             ('hole', (640, 480), dc + Vector((HOLE_C[0] + 0.05, HOLE_C[1] + 0.05, 0.02)), Vector((0.25, -0.38, 0.42)), 50),
             ('hinge', (640, 480), dc + Vector((X1 - 0.12, -0.02, 0.03)), Vector((0.45, -0.34, 0.36)), 50),
             ('edge', (640, 480), dc + Vector((X0 + 0.01, NOTCH[0] + 0.07, 0.035)), Vector((-0.34, -0.16, 0.30)), 50)]
    out = {}
    for name, res, tgt, off, lens in shots:
        sc.render.resolution_x, sc.render.resolution_y = res
        cam.data.lens = lens; cam.location = tgt + off
        cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = '/tmp/door_review_%s.png' % name
        bpy.ops.render.render(write_still=True)
        out[name] = sc.render.filepath
    return out


def compose_review(shots):
    from PIL import ImageDraw, ImageFont
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 22)
    except Exception: font = ImageFont.load_default()
    Wc = 2200; Hc = 1280
    S = Image.new('RGB', (Wc, Hc), (24, 24, 24)); d = ImageDraw.Draw(S)

    def put(path, box, label):
        im = Image.open(path).convert('RGB'); x0, y0, x1, y1 = box
        im = im.resize((x1 - x0, y1 - y0), Image.LANCZOS) if im.size[0] / im.size[1] == (x1 - x0) / (y1 - y0) else \
            im.crop(_fit(im.size, (x1 - x0) / (y1 - y0))).resize((x1 - x0, y1 - y0), Image.LANCZOS)
        S.paste(im, (x0, y0)); d.text((x0 + 8, y1 - 30), label, fill=(255, 238, 170), font=font)
    put(shots['wide'], (0, 0, 1280, 800), 'furn_war_door_blown (Cycles, exported glb, window light)')
    put(shots['hole'], (0, 805, 425, 1124), 'punched panel')
    put(shots['hinge'], (428, 805, 853, 1124), 'split, lever on sprung backplate')
    put(shots['edge'], (856, 805, 1280, 1124), 'torn hinge edge, jamb chunk')
    A = CC
    refs = [(f'{A}/PaintedWood008A/2K-JPG/PaintedWood008A_2K-JPG_Color.jpg', 'PaintedWood008A (paint, recoloured cream)'),
            (f'{A}/PaintedWood008B/2K-JPG/PaintedWood008B_2K-JPG_Color.jpg', 'PaintedWood008B (worn: its chips)'),
            ('/home/claude/cc0/assets/painted_wooden_cabinet/preview.png', 'painted_wooden_cabinet (the cream)'),
            (f'{A}/PaintedWood007C/2K-JPG/PaintedWood007C_2K-JPG_Color.jpg', 'PaintedWood007C (split pine)'),
            (f'{A}/Door001/2K-JPG/Door001_2K-JPG_Color.jpg', 'Door001 (jamb batten)'),
            (f'{A}/Metal009/1K-JPG/Metal009_1K-JPG_Color.jpg', 'Metal009 (aluminium plate)'),
            (f'{A}/rubble/2k/rubble_diff_2k.jpg', 'rubble (lumps)'),
            (f'{A}/concrete_debris/2k/concrete_debris_diff_2k.jpg', 'concrete_debris (dust, fines)'),
            (f'{A}/Metal038/2K-JPG/Metal038_2K-JPG_Color.jpg', 'Metal038 (hinges, screws)')]
    tw, th = 300, 300
    for i, (p, lab) in enumerate(refs):
        x0 = 1290 + (i % 3) * (tw + 5); y0 = (i // 3) * (th + 5)
        put(p, (x0, y0, x0 + tw, y0 + th), lab.split(' (')[0])
        d.text((x0 + 8, y0 + 8), '(' + lab.split(' (')[1] if ' (' in lab else '', fill=(255, 238, 170), font=font)
    d.text((10, 1140), 'Left: render of the exported model. Right: the CC0 scans its surfaces come from.', fill=(220, 220, 220), font=font)
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    S.save(REVIEW, quality=88)
    K.log('review', REVIEW)


def _fit(size, aspect):
    w, h = size
    if w / h > aspect:
        nw = int(h * aspect); return ((w - nw) // 2, 0, (w - nw) // 2 + nw, h)
    nh = int(w / aspect); return (0, (h - nh) // 2, w, (h - nh) // 2 + nh)


if __name__ == '__main__':
    if not os.environ.get('HQ_REVIEW_ONLY'):
        build()
    if os.environ.get('HQ_PREVIEW'):
        K.preview(NAME, views=('three', 'top'), samples=48, res=(900, 675))
    if os.environ.get('HQ_REVIEW') or os.environ.get('HQ_REVIEW_ONLY'):
        compose_review(review_renders(int(os.environ.get('HQ_SPP', '96'))))
