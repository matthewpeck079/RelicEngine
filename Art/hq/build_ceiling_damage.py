# furn_war_ceiling_damage: a ragged hole where the ceiling plaster was blown down, seen from below (STYLE.md round 2).
# About 1.72 x 1.72 m. The model's TOP (z max) is the game's ceiling plane; everything hangs below it, visible faces
# face DOWN. Around the hole the plaster has sagged a few cm below the ceiling (delaminated by the blast) and tapers
# back up to 1.5 mm at its ragged outline, so it meets the game's flat ceiling paint (#ece6da).
#
# Everything you see is a CC0 photo scan (python3 /home/claude/cc0/cc0.py):
#   hole outline + slab   Poly Haven rebar_reinforced_concrete: its own spall mask is the hole (a real spall outline),
#                         its own diff/disp/normal is the exposed slab underside (aggregate, rust-filled bar grooves),
#                         and the 3D rebars are laid in its own rust grooves (found in the scan's colour)
#   ceiling paint         Poly Haven painted_plaster_wall (graded to the game's ceiling paint), going over to
#                         ambientCG PaintedPlaster006 (top coat flaking off an older coat) toward the hole
#   paint layers at break white_plaster_rough_01 (gypsum skim), PaintedPlaster003 (old pale green coat, graded),
#                         rough_plaster_broken (the gypsum-and-earth base coat) in ragged bands back from the edge;
#                         the same layers on the broken edges and the hanging plates' backs
#   cracks                Poly Haven cracked_concrete's crack network (it also cuts the hanging plates and the
#                         delaminated cells that sag at the rim)
#   soot / dust masks     dirty_concrete's own dark blotches (masks only, the colours stay the scans')
#   bars                  ambientCG Rust004 / Rust007
# Plates of plaster still hang from the rim (hinged on the paint film); their painted faces carry the texture of
# the spot they came from, so cracks and soot run on across the hinge. One bar is broken and its free end hangs.
# Run: /home/claude/bvenv/bin/python Art/hq/build_ceiling_damage.py              (textures, model, .glb, review)
#      CD_STAGE=tex | mesh | review | sheet  ... one step (mesh needs the field cache a tex run leaves)
import os, sys, math, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import bpy, bmesh
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from mathutils import Vector, Matrix

NAME = 'furn_war_ceiling_damage'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'ceiling_damage')
TREL = 'Art/hq_textures/ceiling_damage/'
CC0 = '/home/claude/cc0/assets/'
REVIEW = '/mnt/project-files/relic_shop/hq/review/' + NAME + '_vs_ref.jpg'
S = 1.72; H = S / 2            # the square
N = 2048                       # texture / field resolution over the square
PX = S / N
log = K.log
os.makedirs(TEX, exist_ok=True)
CACHE = os.path.join(TEX, '_fields.npz')     # fields for the geometry pass (deleted at the end of a full run)

# Grid convention: column i -> x = -H + (i+0.5)PX, row j -> y = -H + (j+0.5)PX. UV of a down-facing face:
# u = (x+H)/S, v = (H-y)/S, so image row 0 (v ~ 1) is y = -H and a texture is the field array as it stands.
# Tangent frame of a down face: T = +x, B = -y, N = -z (right handed), so h2n's +rows = -v holds.
ZS = -0.017          # the intact slab underside next to the hole (plaster top there); the deepest spall reaches 0
TP = 0.015           # plaster thickness at the hole


# ---------------------------------------------------------------- numpy tools (no scipy on the build machines)
def load(rel, mode='RGB'):
    return np.asarray(Image.open(CC0 + rel).convert(mode), np.float32) / 255.0


def resize(a, w, h=None, rs=Image.BILINEAR):
    h = h or w
    if a.ndim == 2:
        return np.asarray(Image.fromarray(a.astype(np.float32), 'F').resize((w, h), rs), np.float32)
    return np.stack([resize(a[..., c], w, h, rs) for c in range(a.shape[2])], -1)


def blur(a, s):
    """Gaussian blur by s pixels (FFT, periodic; pad first where the wrap would matter)."""
    if a.ndim == 3: return np.stack([blur(a[..., c], s) for c in range(a.shape[2])], -1)
    fy = np.fft.fftfreq(a.shape[0])[:, None]; fx = np.fft.rfftfreq(a.shape[1])[None, :]
    g = np.exp(-2 * (math.pi * s) ** 2 * (fx * fx + fy * fy))
    return np.fft.irfft2(np.fft.rfft2(a) * g, s=a.shape).astype(np.float32)


def pblur(a, s):
    """Blur without wrap-around (edge padded)."""
    p = int(3 * s) + 2
    if a.ndim == 3: return np.stack([pblur(a[..., c], s) for c in range(a.shape[2])], -1)
    return blur(np.pad(a, p, mode='edge'), s)[p:-p, p:-p]


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    t = t[..., None] if np.ndim(t) == 2 else t
    return a * (1 - t) + np.asarray(b, np.float32) * t


def shift_op(a, n, op):
    for _ in range(n):
        b = a.copy()
        b[1:] = op(b[1:], a[:-1]); b[:-1] = op(b[:-1], a[1:]); b[:, 1:] = op(b[:, 1:], a[:, :-1]); b[:, :-1] = op(b[:, :-1], a[:, 1:])
        a = b
    return a


def dilate(a, n): return shift_op(a, n, np.logical_or)
def erode(a, n): return shift_op(a, n, np.logical_and)


def label(mask):
    """4-connected components (min-label propagation with pointer jumping). Returns labels (0 = none), count."""
    Hh, W = mask.shape
    L = np.where(mask, np.arange(Hh * W).reshape(Hh, W) + 1, 0).astype(np.int64)
    big = Hh * W + 10
    while True:
        Lm = np.where(mask, L, big)
        n = Lm.copy()
        n[1:] = np.minimum(n[1:], Lm[:-1]); n[:-1] = np.minimum(n[:-1], Lm[1:])
        n[:, 1:] = np.minimum(n[:, 1:], Lm[:, :-1]); n[:, :-1] = np.minimum(n[:, :-1], Lm[:, 1:])
        n = np.where(mask, n, 0)
        for _ in range(6):
            flat = np.concatenate([[0], n.ravel()]); n = np.where(mask, flat[n], 0)
        if np.array_equal(n, L): break
        L = n
    u, inv = np.unique(L, return_inverse=True)
    return inv.reshape(Hh, W), len(u) - 1


def edt(feat, cap):
    """Euclidean distance (pixels) to the nearest True pixel, exact up to `cap` pixels (capped beyond)."""
    Hh, W = feat.shape
    g = np.where(feat, 0.0, 1e6).astype(np.float32)
    for j in range(1, Hh): g[j] = np.minimum(g[j], g[j - 1] + 1)
    for j in range(Hh - 2, -1, -1): g[j] = np.minimum(g[j], g[j + 1] + 1)
    g = np.minimum(g, cap + 1); g2 = g * g
    out = g2.copy()
    for s in range(1, cap + 1):
        s2 = float(s * s)
        np.minimum(out[:, s:], g2[:, :-s] + s2, out=out[:, s:])
        np.minimum(out[:, :-s], g2[:, s:] + s2, out=out[:, :-s])
    return np.sqrt(np.minimum(out, (cap + 1) ** 2))


def sdist(mask, cap_px, n_coarse=512, cap_coarse=400):
    """Signed distance in metres (+ outside the mask, - inside): exact near the edge, coarse further out."""
    n = mask.shape[0]; px = S / n
    near = np.where(mask, -edt(~mask, cap_px), edt(mask, cap_px)) * px
    lo = resize(mask.astype(np.float32), n_coarse) > 0.5
    far = np.where(lo, -edt(~lo, cap_coarse), edt(lo, cap_coarse)) * (S / n_coarse)
    far = resize(far, n, rs=Image.BICUBIC)
    return np.where(np.abs(near) < cap_px * px * 0.98, near, far).astype(np.float32)


def tile_sample(img, period, off=(0.0, 0.0), rot=0.0, n=N):
    """Sample a tileable scan over the square, one repeat per `period` metres (rotated by rot degrees)."""
    h, w = img.shape[:2]
    c = (np.arange(n, dtype=np.float32) + 0.5) * (S / n) - H
    X_, Y_ = np.meshgrid(c, c)
    ca, sa = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    u = (X_ * ca - Y_ * sa) / period + off[0]; v = (X_ * sa + Y_ * ca) / period + off[1]
    fi = (u % 1.0) * w; fj = (v % 1.0) * h
    i0 = np.floor(fi).astype(np.int64); j0 = np.floor(fj).astype(np.int64); tx = fi - i0; ty = fj - j0
    i1 = (i0 + 1) % w; j1 = (j0 + 1) % h; i0 %= w; j0 %= h
    if img.ndim == 3: tx = tx[..., None]; ty = ty[..., None]
    return (img[j0, i0] * (1 - tx) * (1 - ty) + img[j0, i1] * tx * (1 - ty) + img[j1, i0] * (1 - tx) * ty + img[j1, i1] * tx * ty).astype(np.float32)


def grade(img, mean_to, contrast=1.0, sat=1.0):
    """Move a scan's colour to a target mean, keeping its own detail (contrast scales the deviation)."""
    lum = img.mean(-1, keepdims=True)
    img = lum + (img - lum) * sat
    m = img.reshape(-1, 3).mean(0)
    mt = np.asarray(mean_to, np.float32)
    return np.clip(mt + (img - m) * contrast * (mt / np.maximum(m, 1e-3)), 0, 1)


def norm01(a):
    lo, hi = np.percentile(a, 2), np.percentile(a, 98)
    return np.clip((a - lo) / max(hi - lo, 1e-6), 0, 1).astype(np.float32)


def nload(rel):
    a = load(rel) * 2 - 1
    return a / np.linalg.norm(a, axis=-1, keepdims=True)


def nimg(nv):
    nv = nv / np.linalg.norm(nv, axis=-1, keepdims=True)
    return np.clip(nv * 0.5 + 0.5, 0, 1)


def h2n(h, px, strength=1.0):
    """Height toward the viewer (metres) -> OpenGL normal vectors (columns +u, rows -v)."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / (2 * px)
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / (2 * px)
    nv = np.stack([-dx * strength, dy * strength, np.ones_like(h)], -1)
    return nv / np.linalg.norm(nv, axis=-1, keepdims=True)


def ncombine(a, b, w=1.0):
    """Whiteout blend of two tangent-space normals (b over a, weight w)."""
    if np.ndim(w) == 2: w = w[..., None]
    out = np.concatenate([a[..., :2] + b[..., :2] * w, a[..., 2:3] * (1 + (b[..., 2:3] - 1) * w)], -1)
    return out / np.linalg.norm(out, axis=-1, keepdims=True)


def highpass_n(nv, s):
    """Drop a normal map's broad slopes (the mesh carries those)."""
    lo = blur(nv, s)
    out = nv - lo; out[..., 2] += 1.0
    return out / np.linalg.norm(out, axis=-1, keepdims=True)


def save_rgb(a, p, size=None, quality=90):
    im = Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGB')
    if size: im = im.resize(size, Image.LANCZOS)
    im.save(p, quality=quality)


cs = (np.arange(N, dtype=np.float32) + 0.5) * PX - H
X, Y = np.meshgrid(cs, cs)


def samp(A, x, y):
    """Bilinear sample of a field over the square (any resolution) at world x, y."""
    n0 = A.shape[1]; px = S / n0
    fi = (np.asarray(x, np.float64) + H) / px - 0.5; fj = (np.asarray(y, np.float64) + H) / px - 0.5
    i0 = np.clip(np.floor(fi).astype(int), 0, n0 - 2); j0 = np.clip(np.floor(fj).astype(int), 0, n0 - 2)
    tx = np.clip(fi - i0, 0, 1); ty = np.clip(fj - j0, 0, 1)
    return (A[j0, i0] * (1 - tx) * (1 - ty) + A[j0, i0 + 1] * tx * (1 - ty) +
            A[j0 + 1, i0] * (1 - tx) * ty + A[j0 + 1, i0 + 1] * tx * ty)


# ---------------------------------------------------------------- the scans placed over the square
RB = 'rebar_reinforced_concrete/2k/rebar_reinforced_concrete_'
SP = 1.45                      # one repeat of the slab scan per 1.45 m (its bars ~6 mm, ~10 cm apart)
OFF = (0.17, 0.47)             # puts the scan's big spall (with the arm it has across the tile edge) in the middle


def find_offset():
    """Centre the scan's biggest spall (it wraps round the tile edge) on the square."""
    m = resize(load(RB + 'mask_2k.jpg', 'L'), 192) < 0.5
    t = np.tile(m, (2, 2))
    lab, n = label(t)
    best = None
    for k in range(1, n + 1):
        ys, xs = np.nonzero(lab == k)
        if xs.min() == 0 or ys.min() == 0 or xs.max() == 383 or ys.max() == 383: continue
        if best is None or len(xs) > best[0]:
            best = (len(xs), (xs.min() + xs.max()) / 2 / 192, (ys.min() + ys.max()) / 2 / 192)
    return (best[1] % 1.0, best[2] % 1.0)


def fields():
    """Hole, distances, slab depth, crack cells, bar grooves, sag, outline. Returns a dict (cached for the mesh pass)."""
    F = {}
    off = OFF; F['off'] = np.array(off)
    m = tile_sample(load(RB + 'mask_2k.jpg', 'L'), SP, off)
    raw = m < 0.5
    # The plaster broke out along the slab scan's spall outline and, where that runs on too far, along the crack
    # network (cracked_concrete): the hole is the spall inside the crack cells whose middle lies in a ragged oval.
    S5 = 512
    c5 = (np.arange(S5) + 0.5) * (S / S5) - H
    X5, Y5 = np.meshgrid(c5, c5)
    cd = load('cracked_concrete/2k/cracked_concrete_disp_2k.jpg', 'L')
    lo = tile_sample(cd, 1.15, off=(0.31, 0.17), rot=12, n=S5)
    mu = pblur(lo, 2.5); var = pblur((lo - mu) ** 2, 2.5)            # the slabs between its cracks are smooth
    interior = erode((np.sqrt(np.maximum(var, 0)) < 0.014) & ~dilate(pblur(lo, 1.0) < 0.45, 1), 2)
    lab, n = label(interior)
    sizes = np.bincount(lab.ravel()); sizes[0] = 0
    lab[(sizes < 60)[lab]] = 0
    lab = np.unique(lab, return_inverse=True)[1].reshape(lab.shape)
    for _ in range(60):                                # grow the cells over the cracks (a Voronoi where they're open)
        z = lab == 0
        if not z.any(): break
        for sh in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nb = np.roll(lab, sh, (0, 1)); lab = np.where(z & (nb > 0), nb, lab); z = lab == 0
    # cells where the scan's cracks are too faint to close are split (Voronoi round spread seeds, its edges
    # wobbled by the scan's own height so they don't run straight)
    rngc = np.random.default_rng(3)
    wobc = norm01(pblur(lo, 4.0)) - 0.5
    sizes = np.bincount(lab.ravel())
    nxt = lab.max() + 1
    for k in range(1, len(sizes)):
        if sizes[k] < 5000: continue
        ys, xs = np.nonzero(lab == k)
        m = int(round(sizes[k] / 3500.0))
        idx = [int(rngc.integers(len(xs)))]
        for _ in range(m - 1):                         # farthest point seeds
            d2 = np.min([(xs - xs[i]) ** 2 + (ys - ys[i]) ** 2 for i in idx], 0)
            idx.append(int(np.argmax(d2)))
        dd = []
        for i in idx:
            sh = rngc.integers(0, S5, 2)
            dd.append(np.sqrt((xs - xs[i]) ** 2 + (ys - ys[i]) ** 2) / S5 * S + 0.07 * np.roll(wobc, tuple(sh), (0, 1))[ys, xs])
        dd = np.stack(dd)
        a = np.argmin(dd, 0)
        for q in range(1, m):
            lab[ys[a == q], xs[a == q]] = nxt; nxt += 1
    F['CELLS'] = lab
    EC, EA, EB = (-0.06, 0.02), 0.50, 0.40
    ell = ((X5 - EC[0]) / EA) ** 2 + ((Y5 - EC[1]) / EB) ** 2
    cin = np.zeros(lab.max() + 1, bool)
    for k in range(1, lab.max() + 1):
        sel = lab == k
        if sel.any() and ell[sel].mean() < 1.0: cin[k] = True
    region = cin[lab] & (ell < 1.35)
    r5 = (resize(raw.astype(np.float32), S5) > 0.5) & region
    r5 = dilate(erode(r5, 1), 1)                       # drop the scan's hairline crack strokes
    lab2, n2 = label(r5)
    sizes = np.bincount(lab2.ravel()); sizes[0] = 0
    main = int(np.argmax(sizes))
    keep = lab2 == main
    for k in range(1, n2 + 1):
        if k != main and sizes[k] * (S / S5) ** 2 > 0.0012: keep |= lab2 == k
    hole = raw & (resize(dilate(keep, 1).astype(np.float32), N) > 0.5)
    # open/close: no hairs, no pinholes under ~1 cm
    hole = pblur(hole.astype(np.float32), 3.0) > 0.5
    lo = resize(hole.astype(np.float32), 1024) > 0.5
    lo = erode(dilate(lo, 3), 3); lo = dilate(erode(lo, 3), 3)
    hole = pblur(resize(lo.astype(np.float32), N), 2.0) > 0.5
    F['HS'] = pblur(hole.astype(np.float32), 1.5)
    F['HOLE'] = hole
    lab5, n5 = label(resize(hole.astype(np.float32), S5) > 0.5)
    sz = np.bincount(lab5.ravel()); sz[0] = 0
    F['MAIN'] = resize((lab5 == int(np.argmax(sz))).astype(np.float32), N) > 0.5
    F['DIST'] = D = sdist(hole, 60)
    log('hole %.3f m2 (main %.3f), %d pieces' % (hole.sum() * PX * PX, (F['MAIN'] & hole).sum() * PX * PX, n5))
    # slab depth: the scan's own height (its spalls are its low places). z of the concrete face (0 = model top).
    disp = tile_sample(load(RB + 'disp_2k.jpg', 'L'), SP, off)
    dep = np.clip((0.70 - pblur(disp, 1.2)) / 0.46, 0, 1)          # 0 at paint level .. 1 at the deepest
    zc = ZS + 0.003 + (-ZS - 0.003) * dep ** 0.9
    zc = np.where(D > 0, ZS + 0.003, zc)
    F['ZC'] = zc.astype(np.float32)
    # the scan's rust-filled bar grooves
    dif = tile_sample(load(RB + 'diff_2k.jpg'), SP, off)
    lum = dif.mean(-1)
    F['BARS'] = (lum < 0.22) & (dif[..., 0] > dif[..., 2] * 1.25) & (D < 0.0)
    F['CDISP'] = tile_sample(cd, 1.15, off=(0.31, 0.17), rot=12)
    # delaminated cells at the rim sag a few mm (each its own drop): field at 512
    rng = np.random.default_rng(11)
    D5 = resize(D, S5)
    sag = np.zeros((S5, S5), np.float32)
    for k in np.unique(lab[(D5 > 0) & (D5 < 0.07)]):
        if k == 0 or rng.random() < 0.35: continue
        sel = lab == k
        drop = rng.uniform(0.002, 0.007)
        sag = np.where(sel, drop * smooth(0.16, 0.0, D5), sag)
    F['SAG'] = sag
    # outline of the plaster patch: a ragged line ~0.4-0.6 m out from the break, following crack cells
    big = norm01(pblur(tile_sample(load('dirty_concrete/2k/dirty_concrete_disp_2k.jpg', 'L'), 2.4, off=(0.2, 0.6), n=S5), 18))
    reach = 0.27 + 0.16 * big
    cellreach = np.zeros_like(reach)
    for k in np.unique(lab):
        if k == 0: continue
        sel = lab == k; cellreach[sel] = (D5[sel] - reach[sel]).mean()
    inside = (D5 - reach < 0) & ((cellreach < 0.03) | (D5 - reach < -0.05))
    edge = (np.abs(X5) < H - 0.012) & (np.abs(Y5) < H - 0.012)
    inside &= edge
    labo, no = label(inside)
    sz = np.bincount(labo.ravel()); sz[0] = 0
    inside = labo == int(np.argmax(sz))
    labh, nh = label(~inside)                          # fill pinholes
    for k in range(1, nh + 1):
        sel = labh == k
        if not (sel[0].any() or sel[-1].any() or sel[:, 0].any() or sel[:, -1].any()): inside |= sel
    F['KF'] = pblur(resize(inside.astype(np.float32), N), 2.0)          # 0.5 = the outline
    KD = edt(~inside, 200) * (S / S5)                                   # distance in from the outline
    F['KD'] = resize(KD.astype(np.float32), N)
    inside2 = resize(inside.astype(np.float32), 1024) > 0.5                 # signed: + inside the patch
    F['KS'] = resize(((edt(~inside2, 24) - edt(inside2, 24)) * (S / 1024)).astype(np.float32), N)
    return F


# ---------------------------------------------------------------- textures
def textures(F):
    D = F['DIST']; AD = np.abs(D)
    ang = np.arctan2(Y, X)
    # scan-driven masks (the scans' own heights, smoothed): band widths, zones, soot blotches
    pdisp = norm01(pblur(tile_sample(load('peeling_painted_wall/2k/peeling_painted_wall_disp_2k.jpg', 'L'), 0.9, (0.1, 0.3)), 3))
    wdisp = norm01(pblur(tile_sample(load('white_plaster_rough_01/2k/white_plaster_rough_01_disp_2k.jpg', 'L'), 1.3, (0.4, 0.2), 33), 3))
    bdisp = norm01(pblur(tile_sample(load('rough_plaster_broken/2k/rough_plaster_broken_disp_2k.jpg', 'L'), 1.2, (0.7, 0.1), -17), 4))
    dirty = load('dirty_concrete/2k/dirty_concrete_diff_2k.jpg').mean(-1)
    blot = 1 - norm01(pblur(tile_sample(dirty, 1.6, (0.55, 0.25), 71), 4))          # its dark blotches
    blot2 = 1 - norm01(pblur(tile_sample(dirty, 0.9, (0.15, 0.75), -40), 5))
    # ---- paint: painted_plaster_wall graded to the game's ceiling paint ...
    pw = tile_sample(load('painted_plaster_wall/2k/painted_plaster_wall_diff_2k.jpg'), 1.7, (0.13, 0.71))
    col = grade(pw, (0.905, 0.878, 0.832), contrast=1.25, sat=0.55)
    # ... going over toward the hole to PaintedPlaster006 (white top coat flaking off a pinkish older coat)
    p6 = tile_sample(load('PaintedPlaster006/2K-JPG/PaintedPlaster006_2K-JPG_Color.jpg'), 1.05, (0.37, 0.12), 8)
    flake = grade(p6, (0.86, 0.835, 0.79), contrast=1.0, sat=0.75)
    zone = smooth(0.24, 0.07, AD + 0.08 * (blot2 - 0.5)) * smooth(0.0, 0.1, F['KD'])
    col = mix(col, flake, zone)
    # ---- the layers at the break (outside the hole): base coat | gypsum skim | old green coat | top coat
    base = grade(tile_sample(load('rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg'), 0.8, (0.2, 0.5)),
                 (0.66, 0.61, 0.53), 1.05, 0.55)
    skim = grade(tile_sample(load('white_plaster_rough_01/2k/white_plaster_rough_01_diff_2k.jpg'), 0.8, (0.6, 0.4), 21),
                 (0.83, 0.82, 0.78), 1.0, 0.25)
    old = grade(tile_sample(load('PaintedPlaster003/2K-JPG/PaintedPlaster003_2K-JPG_Color.jpg'), 0.9, (0.1, 0.8), -9),
                (0.66, 0.71, 0.64), 0.9, 0.22)
    # the base coat band is the slab scan's own grey rim round its spalls (where its paint is gone, not red)
    sd = tile_sample(load(RB + 'diff_2k.jpg'), SP, F['off'])
    red = (sd[..., 0] - sd[..., 1]) / np.maximum(sd[..., 0], 0.05)
    out = D > 0
    b1 = out & (pblur(red, 1.0) < 0.17) & (D < 0.05)
    b1 = (pblur(b1.astype(np.float32), 1.0) > 0.5) | (out & (D < 0.0025))
    D1 = edt(b1 | F['HOLE'], 48) * PX                     # distance out from the base coat
    w2 = 0.0015 + 0.011 * smooth(0.25, 0.85, wdisp)
    w3 = w2 + 0.028 * smooth(0.45, 0.9, bdisp) * smooth(0.2, 0.6, pdisp)
    b2 = out & (D1 < w2) | b1; b3 = out & (D1 < w3) | b2
    base = mix(base, grade(sd, (0.62, 0.59, 0.54), 1.0, 0.5), 0.6)
    sb = lambda m: pblur(m.astype(np.float32), 0.7)
    col = mix(col, old, sb(b3)); col = mix(col, skim, sb(b2)); col = mix(col, base, sb(b1))
    # ---- cracks (cracked_concrete's network) near the break, and the paint's own craquelure (peeling_painted_wall)
    crk = smooth(0.405, 0.37, pblur(F['CDISP'], 0.6)) * smooth(0.36, 0.03, AD + 0.12 * (blot - 0.5)) * 0.8 * smooth(0.0, 0.08, F['KD'])
    pp = load('peeling_painted_wall/2k/peeling_painted_wall_disp_2k.jpg', 'L')
    craq = smooth(0.42, 0.30, tile_sample(pp, 0.9, (0.1, 0.3))) * smooth(0.16, 0.02, AD) * 0.7
    # ---- soot: densest at the break, in the scan's own blotches, a little more toward the blast side
    side = 1 + 0.15 * np.cos(ang + 0.6)
    fade = smooth(0.0, 0.12, F['KD'])
    soot = np.clip(smooth(0.34, 0.0, AD) ** 1.5 * (0.7 + 0.45 * blot) * side, 0, 1) * fade
    soot = soot * np.where(D < 0, 0.55, 1.0)
    F['SOOT'] = soot
    sootc = np.array([0.205, 0.195, 0.185])
    col = mix(col, col * 0.5 + sootc * 0.5, np.clip(soot * 0.75, 0, 1))
    col = mix(col, sootc, np.clip((soot - 0.45) * 0.9, 0, 0.45))
    # concrete dust settles on the broken layers (light grey film), some dust spread out over the paint
    col = mix(col, (0.63, 0.61, 0.58), 0.18 * smooth(0.12, 0.0, AD) * (0.5 + blot2))
    col = col * (1 - 0.55 * crk[..., None]) + sootc * 0.25 * crk[..., None]
    col = col * (1 - 0.35 * craq[..., None])
    # toward the outline the paint goes over to the game's own flat ceiling colour (#ece6da), so the edge melts in
    col = mix(col, (0.925, 0.902, 0.855), 0.8 * smooth(0.10, 0.0, F['KD']))
    save_rgb(col, os.path.join(TEX, 'plaster.jpg'), quality=88)
    # normals: the scans' own, the steps between the layers, the crack grooves
    npw = tile_sample(nload('painted_plaster_wall/2k/painted_plaster_wall_nor_gl_2k.jpg'), 1.7, (0.13, 0.71))
    np6 = tile_sample(nload('PaintedPlaster006/2K-JPG/PaintedPlaster006_2K-JPG_NormalGL.jpg'), 1.05, (0.37, 0.12), 8)
    nbs = tile_sample(nload('rough_plaster_broken/2k/rough_plaster_broken_nor_gl_2k.jpg'), 0.8, (0.2, 0.5))
    nv = mix(npw, np6, zone)
    nv = mix(nv, np.array([0.0, 0.0, 1.0]), 0.8 * smooth(0.10, 0.0, F['KD']))
    nv = mix(nv, nbs, sb(b1))
    step = -(0.0012 * sb(b3) + 0.0035 * sb(b2) + 0.006 * sb(b1)) - 0.0008 * crk - 0.0002 * craq
    nv = ncombine(nv, h2n(step, PX), 1.0)
    save_rgb(nimg(nv), os.path.join(TEX, 'plaster_n.jpg'), quality=88)
    # ---- the slab: the scan itself, sooted toward the middle, plaster dust where it meets the rim
    cdif = tile_sample(load(RB + 'diff_2k.jpg'), SP, F['off'])
    dk = (cdif.mean(-1) < 0.24) & (cdif[..., 0] > cdif[..., 2] * 1.2)
    run = dk.copy()
    for sh in range(1, 9): run &= np.roll(dk, sh, 1) | np.roll(dk, -sh, 1)          # long along x: the bars
    horiz = dilate(dk & dilate(run, 2), 2)
    cross = dilate(dk & ~horiz, 2)
    rep = mix(np.roll(cdif, 14, 1), np.roll(cdif, -14, 1), 0.5)
    rep2 = mix(np.roll(cdif, 30, 1), np.roll(cdif, -30, 1), 0.5)
    cdif = mix(cdif, np.where(np.roll(cross, 14, 1)[..., None] | np.roll(cross, -14, 1)[..., None], rep2, rep), pblur(cross.astype(np.float32), 1.0))
    F['BARS'] = F['BARS'] & ~cross
    cm = cdif[F['HOLE']].mean(0)
    cdif = grade(cdif, cm * np.array([1.08, 1.12, 1.15]), 1.0, 0.7)
    cc = mix(cdif, cdif * np.array([0.6, 0.58, 0.56]), np.clip(soot * 0.3, 0, 0.3))
    cc = mix(cc, (0.64, 0.62, 0.58), 0.22 * smooth(-0.03, 0.0, D))
    save_rgb(cc, os.path.join(TEX, 'concrete.jpg'), quality=88)
    ncon = highpass_n(tile_sample(nload(RB + 'nor_gl_2k.jpg'), SP, F['off']), 8)
    save_rgb(nimg(ncon), os.path.join(TEX, 'concrete_n.jpg'), quality=88)
    # ---- bars: Rust004 (dark scale) with Rust007's orange where Rust004's own height is low
    r4 = load('Rust004/2K-JPG/Rust004_2K-JPG_Color.jpg'); r7 = load('Rust007/2K-JPG/Rust007_2K-JPG_Color.jpg')
    r4d = load('Rust004/2K-JPG/Rust004_2K-JPG_Displacement.jpg', 'L')
    rc = mix(grade(r4, (0.17, 0.115, 0.08), 1.2, 0.8), grade(r7, (0.33, 0.20, 0.11), 1.0, 0.8), smooth(0.45, 0.3, blur(r4d, 6)) * 0.6)
    save_rgb(resize(rc, 1024), os.path.join(TEX, 'rebar.jpg'))
    save_rgb(nimg(resize(nload('Rust004/2K-JPG/Rust004_2K-JPG_NormalGL.jpg'), 1024)), os.path.join(TEX, 'rebar_n.jpg'))
    # ---- backs of the plates (the base coat that lay on the slab, concrete dust on it)
    bk = grade(load('rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg'), (0.55, 0.53, 0.49), 1.1, 0.45)
    bk = mix(bk, (0.52, 0.51, 0.49), 0.2)
    save_rgb(resize(bk, 1024), os.path.join(TEX, 'pback.jpg'))
    save_rgb(nimg(resize(nload('rough_plaster_broken/2k/rough_plaster_broken_nor_gl_2k.jpg'), 1024)), os.path.join(TEX, 'pback_n.jpg'))
    # ---- broken edges: a strip 0.30 m long x 0.025 m thick (rows: top = slab side, bottom = paint side)
    EW, EH = 1024, 256
    def strip(rel, period_x, oy, mean, con=1.0, sat=0.4, nrm=False):
        img = nload(rel) if nrm else load(rel)
        h, w = img.shape[:2]
        sx = int(w * 0.30 / period_x); sy = max(4, int(h * 0.025 / period_x))
        y0 = int(oy * (h - sy))
        crop = resize(img[y0:y0 + sy, :sx], EW, EH)
        return crop if nrm else grade(crop, mean, con, sat)
    e_base = strip('rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg', 0.8, 0.3, (0.64, 0.59, 0.51), 1.1, 0.55)
    e_skim = strip('white_plaster_rough_01/2k/white_plaster_rough_01_diff_2k.jpg', 0.8, 0.6, (0.82, 0.81, 0.77), 1.0, 0.25)
    e_old = strip('PaintedPlaster003/2K-JPG/PaintedPlaster003_2K-JPG_Color.jpg', 0.9, 0.5, (0.64, 0.69, 0.62), 0.9, 0.25)
    e_top = strip('painted_plaster_wall/2k/painted_plaster_wall_diff_2k.jpg', 1.7, 0.4, (0.88, 0.855, 0.81), 1.2, 0.5)
    wob = resize(load('rough_plaster_broken/2k/rough_plaster_broken_disp_2k.jpg', 'L')[700:701, :], EW, 1)[0]
    wob = norm01(wob[None, :])[0]
    rows = (np.arange(EH) + 0.5) / EH                       # 0 = top (slab side) .. 1 = bottom (paint)
    t = 1 - rows[:, None]                                   # height above the paint face, 0..1 of the thickness
    e = e_base.copy()
    e = mix(e, e_skim, smooth(0.30 + 0.06 * wob, 0.27 + 0.06 * wob, t))
    e = mix(e, e_old, smooth(0.075 + 0.02 * wob, 0.06 + 0.02 * wob, t))
    e = mix(e, e_top, smooth(0.035, 0.025, t))
    e = e * (0.82 + 0.18 * smooth(1.0, 0.75, t))[..., None]            # the slab side a little darker (dust, shade)
    save_rgb(e, os.path.join(TEX, 'edge.jpg'))
    en = strip('rough_plaster_broken/2k/rough_plaster_broken_nor_gl_2k.jpg', 0.8, 0.3, None, nrm=True)
    save_rgb(nimg(en), os.path.join(TEX, 'edge_n.jpg'))
    for old_f in ('concrete.png', 'concrete_n.png', 'plaster.png', 'plaster_n.png', 'plates.png', 'plates_n.png', 'rebar.png', 'rebar_n.png'):
        p = os.path.join(TEX, old_f)
        if os.path.exists(p): os.remove(p)
    log('textures written')



# ---------------------------------------------------------------- geometry
def plaster_uv(x, y): return ((x + H) / S, (H - y) / S)


def snap(p, field, target=0.5, maxmove=0.007, h=0.002):
    """Move a point onto the field's `target` iso-line (Newton steps along the gradient), at most maxmove."""
    x0, y0 = p
    x, y = x0, y0
    for _ in range(4):
        f = samp(field, x, y) - target
        gx = (samp(field, x + h, y) - samp(field, x - h, y)) / (2 * h)
        gy = (samp(field, x, y + h) - samp(field, x, y - h)) / (2 * h)
        g2 = gx * gx + gy * gy
        if g2 < 1e-6: break
        x -= f * gx / g2; y -= f * gy / g2
    d = math.hypot(x - x0, y - y0)
    if d > maxmove: x, y = x0 + (x - x0) * maxmove / d, y0 + (y - y0) * maxmove / d
    return x, y


def grid_region(cell, inc):
    """Faces (normal -z) of a cell grid over the square where inc[j, i]; returns bmesh, vert grid map."""
    n = inc.shape[0]
    bm = bmesh.new()
    vid = {}
    def V(i, j):
        k = (i, j)
        if k not in vid: vid[k] = bm.verts.new((-H + i * cell, -H + j * cell, 0.0))
        return vid[k]
    for j, i in zip(*np.nonzero(inc)):
        bm.faces.new((V(i, j), V(i, j + 1), V(i + 1, j + 1), V(i + 1, j)))      # clockwise from above: normal -z
    bm.verts.ensure_lookup_table()
    return bm


def boundary_loops(bm):
    """Arc length along each open boundary loop -> {vert: s}, and loop lengths {vert: L}."""
    arc, length = {}, {}
    bedges = [e for e in bm.edges if e.is_boundary]
    nb = {}
    for e in bedges:
        a, b = e.verts
        nb.setdefault(a, []).append(b); nb.setdefault(b, []).append(a)
    seen = set()
    for v0 in nb:
        if v0 in seen: continue
        loop = [v0]; seen.add(v0); prev = None; cur = v0
        while True:
            nxt = [w for w in nb[cur] if w is not prev and w not in seen]
            if not nxt: break
            prev, cur = cur, nxt[0]; loop.append(cur); seen.add(cur)
        s = 0.0
        for k, v in enumerate(loop):
            if k: s += (v.co - loop[k - 1].co).length
            arc[v] = s
        L = s + (loop[0].co - loop[-1].co).length
        for v in loop: length[v] = L
    return arc, length


def solid_from_grid(bm, z_top, z_bot, xy_top=None, keep_top=False):
    """Extrude the -z grid region down: old boundary verts stay on top (z_top), the new region goes to z_bot.
    Returns (bottom faces, top faces, wall faces, {new vert: old vert})."""
    faces = list(bm.faces)
    old_b = [v for v in bm.verts if v.is_boundary]
    res = bmesh.ops.extrude_face_region(bm, geom=faces, use_keep_orig=True)
    if not keep_top: bmesh.ops.delete(bm, geom=faces, context='FACES')
    newv = [g for g in res['geom'] if isinstance(g, bmesh.types.BMVert)]
    newf = set(g for g in res['geom'] if isinstance(g, bmesh.types.BMFace))
    newset = set(newv)
    pair = {}
    for v in newv:
        for e in v.link_edges:
            o = e.other_vert(v)
            if o not in newset and abs(o.co.x - v.co.x) < 1e-7 and abs(o.co.y - v.co.y) < 1e-7: pair[v] = o
    for v in bm.verts:
        x, y = v.co.x, v.co.y
        if v in newset: v.co.z = z_bot(x, y)
    for v in old_b:
        x, y = v.co.x, v.co.y
        v.co.z = z_top(x, y)
        if xy_top: v.co.x, v.co.y = xy_top(x, y)
    top = [f for f in bm.faces if f not in newf and all(v not in newset for v in f.verts)]
    walls = [f for f in bm.faces if f not in newf and f not in top]
    if keep_top:
        for v in bm.verts:
            if v not in newset and not v.is_boundary: v.co.z = z_top(v.co.x, v.co.y)
        bmesh.ops.reverse_faces(bm, faces=top)
    return list(newf), top, walls, pair


def wall_uvs(bm, uvl, walls, pair, arc, length, thick_ref=0.025):
    inv = {o: w for w, o in pair.items()}
    for f in walls:
        us = []
        for l in f.loops:
            v = l.vert; top = v if v in arc else pair.get(v)
            us.append(arc.get(top, 0.0) if top is not None else 0.0)
        L = max((length.get(l.vert, 0) for l in f.loops if l.vert in length), default=0)
        if L and max(us) - min(us) > L / 2: us = [u + L if u < L / 2 else u for u in us]
        tops = [l.vert for l in f.loops if l.vert in arc]
        for l, u in zip(f.loops, us):
            v = l.vert
            if v in arc:
                t = (v.co.z - inv[v].co.z) if v in inv else thick_ref
                l[uvl].uv = (u / 0.30, min(1.0, max(0.05, t / thick_ref)))
            else:
                l[uvl].uv = (u / 0.30, 0.0)


def to_object(bm, name, mats, face_mat):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for k in mats: me.materials.append(K._mats[k])
    me.polygons.foreach_set('material_index', face_mat)
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.validate(); me.update()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


def build_plaster(F):
    """The surviving plaster round the hole: painted face, sag, broken edges with their layers."""
    c = 0.0095
    n = int(math.ceil(S / c))
    cc = -H + (np.arange(n) + 0.5) * c
    CX, CY = np.meshgrid(cc, cc)
    inc = (samp(F['HS'], CX, CY) < 0.5) & (samp(F['KF'], CX, CY) > 0.5)
    bm = grid_region(c, inc)
    hs, kf = F['HS'], F['KF']
    for v in [v for v in bm.verts if v.is_boundary]:
        x, y = v.co.x, v.co.y
        dh = abs(samp(F['DIST'], x, y)); dk = abs(samp(F['KS'], x, y))
        v.co.x, v.co.y = snap((x, y), F['DIST'], 0.0, 0.012) if dh < dk else snap((x, y), F['KS'], 0.0, 0.012)
    D, KD, SAG, ZC = F['DIST'], F['KD'], F['SAG'], F['ZC']
    def lift(x, y): return smooth(0.15, 0.02, samp(D, x, y)) * smooth(0.0, 0.06, samp(KD, x, y))
    def thick(x, y): return 0.0004 + (TP - 0.0004) * lift(x, y)        # only the broken edge shows the thickness
    def z_bot(x, y): return ZS * lift(x, y) - thick(x, y) - samp(SAG, x, y)
    jit = norm01(pblur(tile_sample(load('rough_plaster_broken/2k/rough_plaster_broken_disp_2k.jpg', 'L'), 0.5, (0.3, 0.6), n=512), 2))
    def z_top(x, y):
        if samp(D, x, y) < 0.01: return min(float(samp(ZC, x, y)) + 0.004, -0.0006)   # into the slab at the break
        return ZS * lift(x, y)
    def xy_top(x, y):
        if samp(D, x, y) > 0.01: return x, y
        # the break slants: the paint face reaches further into the hole than the back of the plaster
        h = 0.002
        gx = (samp(hs, x + h, y) - samp(hs, x - h, y)); gy = (samp(hs, x, y + h) - samp(hs, x, y - h))
        g = math.hypot(gx, gy) + 1e-9
        a = 0.002 + 0.010 * samp(jit, x, y)
        return x - gx / g * a, y - gy / g * a
    bot, top, walls, pair = solid_from_grid(bm, z_top, z_bot, xy_top)
    flat = [f for f in walls if max(v.co.z for v in f.verts) - min(v.co.z for v in f.verts) < 0.0015]
    bmesh.ops.delete(bm, geom=flat, context='FACES')          # the outline lies flush: no edge there
    fs = set(flat); walls = [f for f in walls if f not in fs]
    pair = {k: v for k, v in pair.items() if v.is_valid and k.is_valid}
    uvl = bm.loops.layers.uv.new('UVMap')
    for f in bot:
        for l in f.loops: l[uvl].uv = plaster_uv(l.vert.co.x, l.vert.co.y)
    arc, length = boundary_loops(bm)
    wall_uvs(bm, uvl, walls, pair, arc, length)
    bm.faces.ensure_lookup_table()
    bset = set(bot)
    mat = [0 if f in bset else 1 for f in bm.faces]
    return to_object(bm, 'plaster', ['plaster', 'edge'], mat)


def build_slab(F):
    """The exposed slab underside over the hole (its height from the scan), tucked under the plaster rim."""
    c = 0.0065
    n = int(math.ceil(S / c))
    cc = -H + (np.arange(n) + 0.5) * c
    CX, CY = np.meshgrid(cc, cc)
    inc = samp(F['DIST'], CX, CY) < 0.022
    bm = grid_region(c, inc)
    uvl = bm.loops.layers.uv.new('UVMap')
    for v in bm.verts: v.co.z = float(samp(F['ZC'], v.co.x, v.co.y))
    for f in bm.faces:
        for l in f.loops: l[uvl].uv = plaster_uv(l.vert.co.x, l.vert.co.y)
    return to_object(bm, 'slab', ['concrete'], [0] * len(bm.faces))


def tube(bm, uvl, pts, r, rng, cap_end=False, tex=0.15):
    """A bar along pts (Nx3), 10 sides, parallel-transported frames, slight wobble of the radius (rolled ribs)."""
    pts = [Vector(p) for p in pts]
    seg = 10
    t0 = (pts[1] - pts[0]).normalized()
    nrm = t0.cross(Vector((0, 0, 1)))
    if nrm.length < 1e-3: nrm = t0.cross(Vector((1, 0, 0)))
    nrm.normalize()
    rings = []; s = 0.0; ph = rng.uniform(0, 6.28)
    for k, p in enumerate(pts):
        if k: s += (p - pts[k - 1]).length
        t = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
        nrm = (nrm - t * nrm.dot(t)).normalized()
        bnm = t.cross(nrm)
        rr = r * (1 + 0.06 * math.sin(s / 0.011 * 6.28 + ph))
        ring = []
        for q in range(seg + 1):
            a = 2 * math.pi * q / seg
            ring.append((bm.verts.new(p + (nrm * math.cos(a) + bnm * math.sin(a)) * rr), q / seg, s))
        rings.append(ring)
    for k in range(len(rings) - 1):
        for q in range(seg):
            a, b, c, d = rings[k][q], rings[k][q + 1], rings[k + 1][q + 1], rings[k + 1][q]
            f = bm.faces.new((a[0], b[0], c[0], d[0]))
            for l, src in zip(f.loops, (a, b, c, d)): l[uvl].uv = (src[1] * 2 * math.pi * r / tex, src[2] / tex)
    if cap_end:
        ring = rings[-1]
        f = bm.faces.new([ring[q][0] for q in range(seg)])
        for l in f.loops: l[uvl].uv = (0.5 + (l.vert.co - pts[-1]).x / tex, 0.5 + (l.vert.co - pts[-1]).y / tex)


def find_bars(F):
    """Lines of the slab scan's rust grooves inside the main hole: [(axis, coord, a0, a1, z), ...] (axis 0 = along x)."""
    B = F['BARS'] & F['MAIN']
    out = []
    for axis in (0, 1):
        A = B if axis == 0 else B.T                    # rows of A run along the bar
        cnt = A.sum(1).astype(np.float32)
        cnt = np.convolve(cnt, np.ones(5) / 5, 'same')
        js = []
        for j in np.argsort(-cnt):
            if cnt[j] * PX < 0.05: break
            if all(abs(j - k) > 0.05 / PX for k in js): js.append(j)
        for j in js:
            band = A[max(0, j - 5):j + 6].any(0)
            cols = np.nonzero(band)[0]
            if len(cols) < 10: continue
            # runs with gaps under 5 cm
            runs = []; st = cols[0]; pv = cols[0]
            for cidx in cols[1:]:
                if (cidx - pv) * PX > 0.05: runs.append((st, pv)); st = cidx
                pv = cidx
            runs.append((st, pv))
            runs = [r_ for r_ in runs if (r_[1] - r_[0]) * PX > 0.04]
            if not runs: continue
            rows = np.nonzero(A[max(0, j - 5):j + 6].any(1))[0] + max(0, j - 5)
            w = A[max(0, j - 5):j + 6].sum(1); jc = (np.arange(max(0, j - 5), max(0, j - 5) + len(w)) * w).sum() / max(w.sum(), 1)
            coord = -H + (jc + 0.5) * PX
            a0 = -H + (runs[0][0] + 0.5) * PX; a1 = -H + (runs[-1][1] + 0.5) * PX
            # depth: the slab face along its visible runs
            zs = []
            for r0, r1 in runs:
                for cidx in range(r0, r1 + 1, 3):
                    x, y = (-H + (cidx + 0.5) * PX, coord) if axis == 0 else (coord, -H + (cidx + 0.5) * PX)
                    zs.append(samp(F['ZC'], x, y))
            out.append((axis, coord, a0, a1, float(np.median(zs)), [((-H + (r0 + .5) * PX), (-H + (r1 + .5) * PX)) for r0, r1 in runs]))
    return out


def build_bars(F, rng):
    bars = find_bars(F)
    log('bars found:', [(b[0], round(b[1], 3), round(b[3] - b[2], 2)) for b in bars])
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    D = F['DIST']
    # the broken bar: the longest run along x, at its deepest point
    cand = [b for b in bars if b[0] == 0]
    brk = max(cand, key=lambda b: max(r1 - r0 for r0, r1 in b[5])) if cand else None
    hang = None
    for b in bars:
        axis, coord, a0, a1, zm, runs = b
        r = rng.uniform(0.0036, 0.0046)
        zb = min(zm - 0.15 * r, -r - 0.001)
        lo, hi = a0 - 0.05, a1 + 0.05
        def P(a, dz=0.0):
            w = 0.0012 * math.sin(a * 23 + coord * 50)
            return (a, coord + w, zb + dz) if axis == 0 else (coord + w, a, zb + dz)
        if b is brk:
            r0, r1 = max(runs, key=lambda q: q[1] - q[0])
            ak = r0 + 0.35 * (r1 - r0)                  # the kink, in the deepest stretch
            sgn = 1 if (r1 - ak) > (ak - r0) else -1
            pts = [P(a) for a in np.arange(lo if sgn > 0 else hi, ak, 0.02 * sgn)] + [P(ak)]
            # the free end bends down over ~6 cm and hangs ~22 cm, drifting a little sideways
            px, py, pz = P(ak); d = Vector((sgn, 0, 0)) if axis == 0 else Vector((0, sgn, 0))
            side = Vector((0, 1, 0)) if axis == 0 else Vector((1, 0, 0))
            cur = Vector((px, py, pz)); dirn = d.copy(); free = []
            L = 0.24; ds = 0.01; s_ = 0.0
            while s_ < L:
                s_ += ds
                pitch = min(1.15, s_ / 0.07 * 1.15) if s_ < 0.07 else 1.15 - 0.25 * (s_ - 0.07) / (L - 0.07)
                dirn = (d * math.cos(pitch) + Vector((0, 0, -1)) * math.sin(pitch) + side * 0.12 * math.sin(s_ * 9)).normalized()
                cur = cur + dirn * ds; free.append(tuple(cur))
            tube(bm, uvl, pts + free, r, rng, cap_end=True)
            hang = (ak, coord, axis)
            # the rest of that bar, beyond the broken-out length, stays in the slab
            rest0 = ak + sgn * (L * 0.9)
            ptsr = [P(a) for a in np.arange(rest0, hi if sgn > 0 else lo, 0.02 * sgn)]
            if len(ptsr) > 2: tube(bm, uvl, ptsr, r, rng)
            continue
        # a bar whose cover is gone bows down a little between its ends
        sag = rng.uniform(0.0, 0.006) if max(r1 - r0 for r0, r1 in runs) > 0.25 else 0.0
        pts = []
        for a in np.arange(lo, hi + 0.001, 0.02):
            t = (a - lo) / (hi - lo)
            pts.append(P(a, -sag * math.sin(math.pi * t)))
        tube(bm, uvl, pts, r, rng)
    return to_object(bm, 'bars', ['rebar'], [0] * len(bm.faces)), hang


def build_plates(F, rng, avoid):
    """Plaster plates still hinged on the rim, hanging at angles. Each is crack cells of the plaster next to the rim."""
    S5 = 512; p5 = S / S5
    main5 = resize(F['MAIN'].astype(np.float32), S5) > 0.5
    hole5 = resize(F['HOLE'].astype(np.float32), S5) > 0.5
    cells = F['CELLS']
    filled = main5.copy()                              # the main hole without the islands left in it
    labi, ni = label(~main5)
    for i in range(1, ni + 1):
        sel = labi == i
        if not (sel[0].any() or sel[-1].any() or sel[:, 0].any() or sel[:, -1].any()): filled |= sel
    rim = filled & ~erode(filled, 1)
    c5 = (np.arange(S5) + 0.5) * p5 - H
    X5, Y5 = np.meshgrid(c5, c5)
    ry, rx = np.nonzero(rim)
    cxm, cym = X5[main5].mean(), Y5[main5].mean()
    angs = np.arctan2(Y5[ry, rx] - cym, X5[ry, rx] - cxm)
    obs = []; taken = np.zeros_like(hole5)
    specs = [(0.35, 0.11, 55), (1.95, 0.10, 36), (3.35, 0.12, 64), (4.55, 0.085, 47), (5.5, 0.09, 26)]
    for k, (a0, R, deg) in enumerate(specs):
        a0 += rng.uniform(-0.2, 0.2)
        da = np.abs((angs - a0 + math.pi) % (2 * math.pi) - math.pi)
        q = int(np.argmin(da)); sx, sy = X5[ry[q], rx[q]], Y5[ry[q], rx[q]]
        if avoid and math.hypot(sx - avoid[0], sy - avoid[1]) < 0.18: continue
        dd = np.hypot(X5 - sx, Y5 - sy)
        hinge = rim & (dd < R)
        inner = dilate(hinge, 2) & hole5
        ids = np.unique(cells[inner]); ids = ids[ids > 0]
        # the cell touching the hinge most (and the next one if that is small): angular crack-bounded pieces
        ranked = sorted(ids, key=lambda i: -((cells == i) & inner).sum())
        pm = (cells == ranked[0]) & hole5 & ~taken
        if pm.sum() * p5 * p5 < 0.012 and len(ranked) > 1: pm |= (cells == ranked[1]) & hole5 & ~taken
        pm &= dd < 0.26
        pm = dilate(erode(pm, 1), 1)
        lab, nn = label(pm)
        if nn == 0: continue
        best = max(range(1, nn + 1), key=lambda i: ((lab == i) & dilate(hinge, 2)).sum())
        pm = lab == best
        lh, nh_ = label(~pm)                            # no pinholes in a plate
        for i in range(1, nh_ + 1):
            sel = lh == i
            if sel.sum() < 400: pm |= sel
        area = pm.sum() * p5 * p5
        if area < 0.006 or area > 0.05 or not (pm & dilate(hinge, 2)).any():
            continue
        taken |= dilate(pm, 3)
        pm2 = pblur(resize(pm.astype(np.float32), 1024), 1.0) > 0.5
        pm2 &= (resize(F['HOLE'].astype(np.float32), 1024) > 0.5) | (resize(filled.astype(np.float32), 1024) > 0.5)   # rim edge = the hole's edge
        pf = ((edt(~pm2, 20) - edt(pm2, 20)) * (S / 1024)).astype(np.float32)
        hy, hx = np.nonzero(hinge & dilate(pm, 2))
        hp = np.stack([X5[hy, hx], Y5[hy, hx]], 1)
        ob = plate_mesh(F, pf, hp, deg + rng.uniform(-6, 6), rng, 'plate%d' % k)
        if ob: obs.append(ob)
        log('plate %d: %.3f m2 at (%.2f, %.2f), %d deg' % (k, area, sx, sy, deg))
    return obs


def plate_mesh(F, pf, hp, deg, rng, name):
    c = 0.005
    n = int(math.ceil(S / c))
    cc = -H + (np.arange(n) + 0.5) * c
    CX, CY = np.meshgrid(cc, cc)
    inc = samp(pf, CX, CY) > 0.0
    if inc.sum() < 20: return None
    bm = grid_region(c, inc)
    for v in [v for v in bm.verts if v.is_boundary]:
        x, y = snap((v.co.x, v.co.y), pf, 0.0, 0.006)
        # crumbled break: the plaster's own grain roughens the outline by a millimetre or two
        v.co.x, v.co.y = x + rng.normal(0, 0.0009), y + rng.normal(0, 0.0009)
    zt = lambda x, y: ZS; zb = lambda x, y: ZS - TP
    bot, top, walls, pair = solid_from_grid(bm, zt, zb, keep_top=True)
    uvl = bm.loops.layers.uv.new('UVMap')
    for f in bot:
        for l in f.loops: l[uvl].uv = plaster_uv(l.vert.co.x, l.vert.co.y)
    ou, ov = rng.uniform(0, 1, 2)
    for f in top:
        for l in f.loops: l[uvl].uv = (l.vert.co.x / 0.8 + ou, l.vert.co.y / 0.8 + ov)
    # walls: arc length round the plate's outline (top verts carry it)
    topv = set(v for f in top for v in f.verts)
    loop_edges = [e for e in bm.edges if all(v in topv for v in e.verts) and any(f in walls for f in e.link_faces)]
    nb = {}
    for e in loop_edges:
        a, b = e.verts; nb.setdefault(a, []).append(b); nb.setdefault(b, []).append(a)
    arc, length = {}, {}; seen = set()
    for v0 in nb:
        if v0 in seen: continue
        loop = [v0]; seen.add(v0); prev = None; cur = v0
        while True:
            nx_ = [w for w in nb[cur] if w is not prev and w not in seen]
            if not nx_: break
            prev, cur = cur, nx_[0]; loop.append(cur); seen.add(cur)
        s_ = 0.0
        for kk, v in enumerate(loop):
            if kk: s_ += (v.co - loop[kk - 1].co).length
            arc[v] = s_
        for v in loop: length[v] = s_
    wall_uvs(bm, uvl, walls, pair, arc, length)
    # hinge: the rim line (fit through the hinge points) at the paint face; rotate the plate down about it
    m_ = hp.mean(0); u_, s_, vt = np.linalg.svd(hp - m_); a = Vector((vt[0][0], vt[0][1], 0)).normalized()
    p0 = Vector((m_[0], m_[1], ZS - TP))
    cen = Vector((0, 0, 0)); nv_ = 0
    for v in bm.verts: cen += v.co; nv_ += 1
    cen /= nv_
    rr = cen - p0; rr.z = 0
    R1 = Matrix.Rotation(math.radians(deg), 4, a); R2 = Matrix.Rotation(-math.radians(deg), 4, a)
    sgn = 1 if (R1 @ rr).z < (R2 @ rr).z else -1
    tw = Matrix.Rotation(math.radians(rng.uniform(-5, 5)), 4, rr.normalized() if rr.length > 1e-4 else Vector((0, 0, 1)))
    M = Matrix.Translation(p0) @ Matrix.Rotation(sgn * math.radians(deg), 4, a) @ tw @ Matrix.Translation(-p0)
    for v in bm.verts: v.co = M @ v.co
    bset, tset = set(bot), set(top)
    mat = [0 if f in bset else (1 if f in tset else 2) for f in bm.faces]
    return to_object(bm, name, ['plaster', 'pback', 'edge'], mat)


def build(F):
    K.start()
    K.material('plaster', alb=TREL + 'plaster.jpg', nrm=TREL + 'plaster_n.jpg', rough=0.85)
    K.material('edge', alb=TREL + 'edge.jpg', nrm=TREL + 'edge_n.jpg', rough=0.9)
    K.material('pback', alb=TREL + 'pback.jpg', nrm=TREL + 'pback_n.jpg', rough=0.9)
    K.material('concrete', alb=TREL + 'concrete.jpg', nrm=TREL + 'concrete_n.jpg', rough=0.9)
    K.material('rebar', alb=TREL + 'rebar.jpg', nrm=TREL + 'rebar_n.jpg', rough=0.8, metal=0.0)
    rng = np.random.default_rng(7)
    obs = [build_plaster(F), build_slab(F)]
    bars, hang = build_bars(F, rng)
    obs.append(bars)
    avoid = None
    if hang:
        ak, coord, axis = hang
        avoid = (ak, coord) if axis == 0 else (coord, ak)
    obs += build_plates(F, rng, avoid)
    K.bake_ao(obs, samples=48, distance=0.12, strength=0.8)
    for o in obs:
        for v in o.data.vertices: v.co.z = min(v.co.z, -0.0004)       # nothing above the game's ceiling plane
        zs_ = [v.co.z for v in o.data.vertices]; log('%s: z %.4f .. %.4f, %d verts' % (o.name, min(zs_), max(zs_), len(zs_)))
    size = K.finish(NAME, obs)
    return size


# ---------------------------------------------------------------- review: Cycles renders of the exported .glb beside the scans
def review(spp=int(os.environ.get('CD_SPP', '64'))):
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        nt = m.node_tree
        for l in list(nt.links):
            if l.from_node.type == 'VERTEX_COLOR':        # the engine multiplies sRGB texels by the stored value
                g = nt.nodes.new('ShaderNodeGamma'); g.inputs['Gamma'].default_value = 2.2
                nt.links.new(l.from_socket, g.inputs['Color']); nt.links.new(g.outputs['Color'], l.to_socket)
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    top = max((o.matrix_world @ Vector(c)).z for o in obs for c in o.bound_box)
    sc = bpy.context.scene
    sc.cycles.samples = spp; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = (int(v) for v in os.environ.get('CD_RES', '1200x900').split('x'))
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.5, 0.48, 0.45, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.08
    def plane(name, z, col, size=7.0, rough=0.9):
        bpy.ops.mesh.primitive_plane_add(size=size, location=(0, 0, z))
        o = bpy.context.active_object; o.name = name
        m = bpy.data.materials.new(name); m.use_nodes = True
        b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = col; b.inputs['Roughness'].default_value = rough
        o.data.materials.append(m)
        return o
    plane('ceiling', top + 0.0004, (0.83, 0.79, 0.70, 1))            # the game's flat ceiling paint, #ece6da
    plane('floor', top - 2.75, (0.22, 0.2, 0.18, 1))
    for x, rz in ((-3.0, 0), (3.0, 0)):                              # two side walls so light bounces like a room
        bpy.ops.mesh.primitive_plane_add(size=7, location=(x, 0, top - 1.4), rotation=(0, math.radians(90), 0))
        m = bpy.data.materials.new('wall'); m.use_nodes = True
        m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.55, 0.52, 0.46, 1)
        bpy.context.active_object.data.materials.append(m)
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.2; ld.energy = 260
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-2.9, -0.6, top - 1.25); lo.rotation_euler = (0, math.radians(-75), math.radians(10))
    ld2 = bpy.data.lights.new('bounce', 'AREA'); ld2.size = 3.0; ld2.energy = 25
    lo2 = bpy.data.objects.new('bounce', ld2); sc.collection.objects.link(lo2)
    lo2.location = (0.5, -0.5, top - 2.6); lo2.rotation_euler = (0, 0, 0)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    shots = {'wide': ((0.9, -2.1, top - 1.7), (0.0, 0.0, top - 0.05), 38),
             'close': ((0.65, -0.75, top - 0.75), (0.25, 0.1, top - 0.08), 28),
             'up': ((0.05, -0.15, top - 1.75), (0.0, 0.0, top), 24)}
    out = {}
    only = os.environ.get('CD_SHOTS')
    for k, (loc, tgt, lens) in shots.items():
        if only and k not in only.split(','):
            out[k] = os.path.join(K.PREVIEWS, '%s_%s.png' % (NAME, k)); continue
        cam.location = Vector(loc); cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(K.PREVIEWS, '%s_%s.png' % (NAME, k))
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        out[k] = p
    sheet(out)


def sheet(shots):
    W, Hh = 2400, 1650
    im = Image.new('RGB', (W, Hh), (24, 24, 24))
    d = ImageDraw.Draw(im)
    try: f = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 22); fb = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', 26)
    except Exception: f = fb = ImageFont.load_default()
    a = Image.open(shots['wide']).convert('RGB').resize((1440, 1080), Image.LANCZOS); im.paste(a, (0, 40))
    b = Image.open(shots['close']).convert('RGB').resize((720, 540), Image.LANCZOS); im.paste(b, (0, 1120))
    c = Image.open(shots['up']).convert('RGB').resize((720, 540), Image.LANCZOS); im.paste(c, (720, 1120))
    d.text((10, 8), 'Cycles render of the exported .glb (dim room, window left, flat #ece6da ceiling round it)', font=fb, fill=(240, 240, 240))
    d.text((10, 1092), 'close on the rim and hanging plates', font=f, fill=(220, 220, 220))
    d.text((730, 1092), 'straight up: the patch against the game ceiling', font=f, fill=(220, 220, 220))
    sw = [('rebar_reinforced_concrete/2k/rebar_reinforced_concrete_diff_2k.jpg', 'rebar_reinforced_concrete (Poly Haven): slab, hole outline, bar grooves', (300, 500, 1100, 1300)),
          ('painted_plaster_wall/2k/painted_plaster_wall_diff_2k.jpg', 'painted_plaster_wall (PH): ceiling paint', (0, 0, 800, 800)),
          ('PaintedPlaster006/2K-JPG/PaintedPlaster006_2K-JPG_Color.jpg', 'PaintedPlaster006 (ambientCG): flaking coats', (0, 0, 900, 900)),
          ('rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg', 'rough_plaster_broken (PH): base coat, edges, backs', (200, 200, 1000, 1000)),
          ('white_plaster_rough_01/2k/white_plaster_rough_01_diff_2k.jpg', 'white_plaster_rough_01 (PH): gypsum skim', (0, 0, 800, 800)),
          ('PaintedPlaster003/2K-JPG/PaintedPlaster003_2K-JPG_Color.jpg', 'PaintedPlaster003 (aCG): old coat (graded pale)', (0, 0, 800, 800)),
          ('cracked_concrete/2k/cracked_concrete_disp_2k.jpg', 'cracked_concrete (PH): crack network, plate cells', (0, 0, 1200, 1200)),
          ('dirty_concrete/2k/dirty_concrete_diff_2k.jpg', 'dirty_concrete (PH): soot blotch mask', (0, 0, 1200, 1200)),
          ('Rust004/2K-JPG/Rust004_2K-JPG_Color.jpg', 'Rust004 / Rust007 (aCG): bars', (0, 0, 800, 800))]
    x0, y0, cw, ch = 1460, 40, 300, 300
    d.text((x0, 8), 'scans used (crops of the diff/disp maps)', font=fb, fill=(240, 240, 240))
    small = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 15) if f is not ImageFont.load_default() else f
    for k, (rel, lab, box) in enumerate(sw):
        i, j = k % 3, k // 3
        t = Image.open(CC0 + rel).convert('RGB').crop(box).resize((cw - 10, ch - 50), Image.LANCZOS)
        im.paste(t, (x0 + i * cw, y0 + j * (ch + 20)))
        words = lab.split(' '); line = ''; yy = y0 + j * (ch + 20) + ch - 46
        for wd in words:
            if d.textlength(line + wd, font=small) > cw - 14:
                d.text((x0 + i * cw, yy), line, font=small, fill=(220, 220, 220)); yy += 17; line = ''
            line += wd + ' '
        d.text((x0 + i * cw, yy), line, font=small, fill=(220, 220, 220))
    os.makedirs(os.path.dirname(REVIEW), exist_ok=True)
    im.save(REVIEW, quality=88)
    log('review', REVIEW)

if __name__ == '__main__':
    stage = os.environ.get('CD_STAGE', 'all')
    if stage in ('tex', 'all'):
        F = fields(); textures(F)
        np.savez_compressed(CACHE, **{k: v for k, v in F.items()})
    if stage in ('mesh', 'all'):
        F = dict(np.load(CACHE))
        size = build(F)
        log('size', size, 'glb %.1f MB' % (os.path.getsize(os.path.join(K.OUT, NAME + '.glb')) / 1e6))
    if stage in ('review', 'all'):
        review()
    if stage == 'sheet':
        sheet({k: os.path.join(K.PREVIEWS, '%s_%s.png' % (NAME, k)) for k in ('wide', 'close', 'up')})
    if stage == 'all' and os.path.exists(CACHE): os.remove(CACHE)
