# furn_war_bullet_wall: a wall decal of a burst of rifle fire on a painted plaster wall (round 2: from photo scans).
# Panel 2.0 m wide x 1.6 m high x 5 mm, visible face -y, back plane on the wall. Only the damage is opaque (albedo
# alpha cutout); the game's own painted wall shows everywhere else.
#   ~40 strikes: a dense, uneven core of a burst with stragglers round it. Every strike is built from real outlines:
#   - the paint + skim spall: a real flake-off patch cut from the worn_plaster_wall scan (its own ragged edge and
#     satellite flakes; also PaintedPlaster009/015's flakes), each strike a different patch, rotated and scaled;
#     inside it broken lime plaster
#     (ambientCG Plaster003);
#   - the crater bowl: a real chip scar from the hacked_concrete scan (chiselled concrete), down into the grey sand
#     render (grey_plaster_02 and rough_plaster_03 scans), darker as it deepens;
#   - the big strikes break through to brick: damaged_plaster's real broken-out brick, graded to the block's ochre;
#   - a ragged dark hole in most (a small hacked_concrete scar, dark);
#   - plaster dust run down the wall below: real streak runs from ambientCG Leaking decals' opacity, faded down.
# Depth is real geometry (craters sink behind the front plane, holes reach the wall) plus the scans' normal maps;
# AO and dust on upward-facing crater walls are baked into the albedo. Strikes are packed in one RGBA atlas.
# Run: /home/claude/bvenv/bin/python Art/hq/build_bullet_wall.py
#      FAST=1 ...          paint only + a quick 2D composite (no Blender export), for iterating
#      PREVIEW_ONLY=1 ...  Cycles renders of the exported .glb + the review sheet
import os, sys, math, glob
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw
import hq_kit as K

NAME = 'furn_war_bullet_wall'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'bullet_wall')
CC0 = '/home/claude/cc0/assets'
W, H, T = 2.0, 1.6, 0.001           # panel width (x), height (z), thickness (y): back plane on the wall
YF = -T / 2                         # front plane (the paint surface level)
# The craters' real depth (up to 12 mm) drives the normal map and the baked shading. The geometry keeps only a
# sliver of it (GEO): a decal can't sink into the game's wall, and any rim standing proud of the wall throws its
# shadow outward onto the paint, the wrong way round, so the strikes read as stuck-on flakes.
TV = 0.012
DMAX = TV - 0.0005                  # deepest point (holes)
GEO = (T * 0.7) / TV                # geometry depth per crater depth
ATW = 2048
GUT = 6
CELL = 0.0017                       # mesh grid cell (m)
TRIS = 16000
DENS = float(os.environ.get('BW_DENS', '1400'))   # atlas pixels per metre
rng = np.random.default_rng(20261214)


# ---------------------------------------------------------------- helpers
def box1(a, r, axis):
    if r < 1: return a
    pad = [(0, 0)] * a.ndim; pad[axis] = (r + 1, r)
    c = np.cumsum(np.pad(a, pad, mode='edge'), axis=axis)
    n = a.shape[axis]
    return (np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis) - np.take(c, np.arange(0, n), axis=axis)) / (2 * r + 1)


def blur(a, r):
    r = int(round(r))
    if r < 1: return a
    for _ in range(3): a = box1(box1(a, r, 0), r, 1)
    return a


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def lum(c):
    return c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722


def grade(c, tint, amount, gain=1.0):
    """keep a scan's own light/dark detail, move its hue towards tint (luminance-preserving)."""
    L = lum(c)[..., None]
    t = np.asarray(tint, np.float32); t = t / lum(t[None])[0]
    return np.clip((c * (1 - amount) + L * t * amount) * gain, 0, 1)


def label(m):
    """connected components (8-neighbour) of a boolean image: labels 0..n, 0 = background."""
    h, w = m.shape
    lab = np.where(m, np.arange(1, h * w + 1).reshape(h, w), 0)
    while True:
        p = np.pad(lab, 1)
        nb = np.maximum.reduce([p[1 + dy:1 + dy + h, 1 + dx:1 + dx + w] for dy in (-1, 0, 1) for dx in (-1, 0, 1)])
        new = np.where(m, nb, 0)
        new = np.where(m, new.ravel()[np.clip(new - 1, 0, None)].reshape(h, w), 0)   # jump: a label's own label
        new = np.maximum(new, np.where(m, nb, 0))
        if (new == lab).all(): break
        lab = new
    _, inv = np.unique(lab, return_inverse=True)
    return inv.reshape(h, w)


def dilate(m, r):
    return blur(m.astype(np.float32), r) > 0.02


def erode(m, r):
    return blur(m.astype(np.float32), r) > 0.98


# ---------------------------------------------------------------- scans
class Scan:
    """a photo scan: diff (sRGB), OpenGL normal, displacement; physical width of the map in metres."""
    def __init__(self, name, width, res='2k'):
        if os.path.isdir(os.path.join(CC0, name, res)):
            f = os.path.join(CC0, name, res, name + '_%s_' + res + '.jpg')
            files = (f % 'diff', f % 'nor_gl', f % 'disp')
        else:                                                # ambientCG layout: <name>/1K-JPG/<name>_1K-JPG_Color.jpg
            d = sorted(glob.glob(os.path.join(CC0, name, '*-JPG')))[0]
            b = os.path.join(d, name + '_' + os.path.basename(d) + '_%s.jpg')
            files = (b % 'Color', b % 'NormalGL', b % 'Displacement')
        self.name = name
        self.diff = Image.open(files[0]).convert('RGB')
        self.nor = Image.open(files[1]).convert('RGB')
        self.disp = Image.open(files[2]).convert('L')
        self.n = self.diff.size[0]
        self.ppm = self.n / width
        self.used = []

    def pick(self, size_px, score=None):
        """a crop centre (scan px) away from earlier picks (no two strikes show the same piece of a scan); score
        (optional) rates a window of the scan's small diff."""
        best, bs = None, -1e9
        half = min(size_px / 2 + 4, self.n / 2 - 1)
        if score is not None and not hasattr(self, 'small'):
            self.small = np.asarray(self.diff.resize((256, 256), Image.BOX)).astype(np.float32) / 255
        for _ in range(60 if score is None else 160):
            c = rng.uniform(half, self.n - half, 2)
            far = min([math.hypot(c[0] - u, c[1] - v) for u, v in self.used] + [1e9])
            s = min(far / (size_px + 1), 1.0) + rng.uniform(0, 0.1)
            if score is not None:
                k = 256 / self.n; r_ = max(1, int(size_px * k / 2)); x, y = int(c[0] * k), int(c[1] * k)
                s += 2.0 * score(self.small[max(y - r_, 0):y + r_, max(x - r_, 0):x + r_])
            if s > bs: best, bs = c, s
        self.used.append(tuple(best))
        return best

    def crop(self, shape, flip=False, score=None):
        """diff (0..1), normal (-1..1, OpenGL), disp (0..1) of a fresh window, resampled to shape at DENS."""
        h, w = shape
        k = self.ppm / DENS
        c = self.pick(max(h, w) * k, score)
        x0, y0 = c[0] - w * k / 2, c[1] - h * k / 2
        box = (x0, y0, x0 + w * k, y0 + h * k)
        out = []
        for im in (self.diff, self.nor, self.disp):
            r = im.transform((w, h), Image.EXTENT, box, Image.BICUBIC)
            if flip: r = r.transpose(Image.FLIP_LEFT_RIGHT)
            out.append(np.asarray(r).astype(np.float32) / 255)
        d, n, hh = out
        n = n * 2 - 1
        if flip: n[..., 0] *= -1
        return d, n, hh


# ---------------------------------------------------------------- real outlines: patch libraries from scans
class Patches:
    """connected patches of a mask derived from a scan's photo: real flake-off / chip outlines."""
    def __init__(self, name, mask, amin, amax, exclude_x=None, fill=0.33, aspect=2.6, down=4):
        self.name = name
        self.mask = mask
        hh, ww = (mask.shape[0] // down) * down, (mask.shape[1] // down) * down
        small = mask[:hh, :ww].reshape(hh // down, down, ww // down, down).mean(axis=(1, 3)) > 0.5
        lab = label(small)
        self.comps = []
        for k in range(1, lab.max() + 1):
            ys, xs = np.nonzero(lab == k)
            a = len(ys) * down * down
            if not (amin <= a <= amax): continue
            y0, y1, x0, x1 = ys.min() * down, (ys.max() + 1) * down, xs.min() * down, (xs.max() + 1) * down
            if y0 <= 4 or x0 <= 4 or y1 >= mask.shape[0] - 4 or x1 >= mask.shape[1] - 4: continue
            if exclude_x and x1 > exclude_x[0] and x0 < exclude_x[1]: continue
            bw, bh = x1 - x0, y1 - y0
            if a / (bw * bh) < fill or max(bw, bh) / min(bw, bh) > aspect: continue
            self.comps.append(dict(box=(x0, y0, x1, y1), area=a, asp=max(bw, bh) / min(bw, bh)))
        self.free = list(range(len(self.comps)))
        K.log('%s: %d usable patches' % (name, len(self.comps)))

    def take(self, size_px, angle, flip, elongated=False, sat=True, amin=0, only=None):
        """a patch mask (soft 0..1) whose longest side is size_px, rotated; with the small flakes round it (sat)."""
        cand = [only] if only is not None else \
            [i for i in self.free if (self.comps[i]['asp'] > 1.7) == elongated and self.comps[i]['area'] >= amin] \
            or self.free or list(range(len(self.comps)))
        i = cand[int(rng.integers(len(cand)))]
        if i in self.free: self.free.remove(i)
        x0, y0, x1, y1 = self.comps[i]['box']
        m = int(0.18 * max(x1 - x0, y1 - y0)) + 4
        X0, Y0 = max(x0 - m, 0), max(y0 - m, 0); X1, Y1 = min(x1 + m, self.mask.shape[1]), min(y1 + m, self.mask.shape[0])
        win = self.mask[Y0:Y1, X0:X1]
        lab = label(win)
        sizes = np.bincount(lab.ravel())
        main = np.argmax(sizes[1:]) + 1
        keep = lab == main
        if sat:                                       # satellite flakes: small pieces near the main patch
            near = dilate(keep, max(3, int(0.08 * max(win.shape))))
            for k in range(1, len(sizes)):
                if k != main and sizes[k] < 0.12 * sizes[main] and (near & (lab == k)).any(): keep |= lab == k
        im = Image.fromarray((keep * 255).astype(np.uint8))
        if flip: im = im.transpose(Image.FLIP_LEFT_RIGHT)
        im = im.rotate(angle, resample=Image.BICUBIC, expand=True)
        a = np.asarray(im) > 127
        ys, xs = np.nonzero(a)
        a = a[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
        s = size_px / max(a.shape)
        im = Image.fromarray((a * 255).astype(np.uint8)).resize((max(2, int(a.shape[1] * s)), max(2, int(a.shape[0] * s))), Image.BILINEAR)
        return np.asarray(im).astype(np.float32) / 255


def load_rgb(rel):
    return np.asarray(Image.open(os.path.join(CC0, rel)).convert('RGB')).astype(np.float32) / 255


class Library:
    """several patch sets; each take() draws a patch not used before, preferring one whose own size in its scan is
    close to the size wanted (so its edge isn't blown up from a few pixels into soft blobs)."""
    def __init__(self, sets): self.sets = sets

    def take(self, size_px, *a, **k):
        cand = [(p, i) for p in self.sets for i in p.free
                if max(p.comps[i]['box'][2] - p.comps[i]['box'][0], p.comps[i]['box'][3] - p.comps[i]['box'][1]) >= 0.75 * size_px]
        if not cand:
            cand = [(p, i) for p in self.sets for i in p.free]
            cand.sort(key=lambda q: -q[0].comps[q[1]]['area']); cand = cand[:6]
        p, i = cand[int(rng.integers(len(cand)))]
        return p.take(size_px, *a, only=i, **k)


def patch_libraries():
    # paint + skim spall outlines: real flake-off patches from three wall scans
    d = load_rgb('worn_plaster_wall/2k/worn_plaster_wall_diff_2k.jpg'); L = blur(lum(d), 2)
    worn = Patches('worn_plaster_wall flakes', L < np.percentile(L, 50) - 0.07, 600, 260000, exclude_x=(1250, 1530), fill=0.25)
    d = load_rgb('PaintedPlaster009/1K-JPG/PaintedPlaster009_1K-JPG_Color.jpg'); wm = blur(d[..., 0] - d[..., 2], 1)
    pp9 = Patches('PaintedPlaster009 flakes', wm > np.percentile(wm, 90), 150, 60000, fill=0.25, down=2)
    d = load_rgb('PaintedPlaster015/1K-JPG/PaintedPlaster015_1K-JPG_Color.jpg'); wm = blur(d[..., 0] - d[..., 2], 1)
    pp15 = Patches('PaintedPlaster015 flakes', wm > np.percentile(wm, 93), 150, 60000, fill=0.25, down=2)
    outer = Library([worn, pp9, pp15])
    # crater bowl outlines: grey chip scars in hacked_concrete's pale skin
    d = load_rgb('hacked_concrete/2k/hacked_concrete_diff_2k.jpg'); L = blur(lum(d), 1)
    inner = Patches('hacked_concrete chips', L < np.percentile(L, 40), 250, 60000, fill=0.40, aspect=2.2, down=2)
    # Leaking decals 001-005: real streak runs (opacity), for the dust run down the wall
    leaks = []
    for i in range(1, 6):
        f = glob.glob(os.path.join(CC0, 'Leaking%03d' % i, '1K-JPG', '*_Opacity.jpg'))[0]
        leaks.append(np.asarray(Image.open(f).convert('L')).astype(np.float32) / 255)
    K.log('%d Leaking streak maps' % len(leaks))
    return outer, inner, leaks


# ---------------------------------------------------------------- layout: the burst
def layout():
    r = np.random.default_rng(91127)
    c0 = np.array([0.06, 0.86])
    pts = []
    # core: the burst's dense middle, a little stretched along the climbing muzzle (lower left -> upper right)
    ang = math.radians(28)
    Rm = np.array([[math.cos(ang), -math.sin(ang)], [math.sin(ang), math.cos(ang)]])
    for _ in range(40): pts.append(('core', c0 + Rm @ (r.normal(0, 1, 2) * [0.26, 0.16])))
    for _ in range(16): pts.append(('mid', c0 + Rm @ (r.normal(0, 1, 2) * [0.50, 0.32])))
    for _ in range(7): pts.append(('stray', np.array([r.uniform(-0.85, 0.85), r.uniform(0.2, 1.45)])))
    out = []
    for grp, p in pts:
        D = float(np.clip(math.exp(r.normal(math.log(0.085), 0.40)), 0.035, 0.18))
        if grp == 'stray': D *= 0.8
        kind = 'graze' if r.random() < 0.08 else 'normal'
        mx = D * 0.7 + 0.03
        x = float(np.clip(p[0], -W / 2 + mx, W / 2 - mx)); z = float(np.clip(p[1], 0.30 + mx, H - mx))
        ok = True
        for q in out:
            dd = math.hypot(x - q['x'], z - q['z'])
            if dd < (0.30 if grp == 'core' else 0.42) * (D + q['D']):
                if dd > 0.22 * (D + q['D']) and r.random() < (0.35 if grp == 'core' else 0.1): continue    # a double tap: the two craters merge
                ok = False; break
        if not ok: continue
        out.append(dict(x=x, z=z, D=D, kind=kind, grp=grp,
                        angle=float(r.uniform(0, 360)), flip=bool(r.integers(2)),
                        brick=bool(D > 0.11 and r.random() < 0.6),
                        hole=bool(D > 0.085 or r.random() < 0.6),
                        inner=float(r.uniform(0.45, 0.72)),
                        off=(float(r.normal(0, 0.08)), float(r.normal(0, 0.08))),
                        streak=float(r.uniform(0.9, 2.8)) if r.random() < 0.40 else 0.0,
                        travel=float(r.normal(20, 25))))
    K.log('%d strikes' % len(out))
    return out


# ---------------------------------------------------------------- paint the whole panel
GW, GH = int(math.ceil(W * DENS)), int(math.ceil(H * DENS))


def to_px(x, z):
    return (x + W / 2) * DENS, (H - z) * DENS


def paint(strikes):
    outer, inner, leaks = patch_libraries()
    S = dict(skim=Scan('Plaster003', 1.0, '1k'), render=Scan('grey_plaster_02', 1.5), crumb=Scan('rough_plaster_03', 1.5),
             brick=Scan('damaged_plaster', 1.5), dust=Scan('grey_plaster', 1.5))
    depth = np.zeros((GH, GW), np.float32)
    col = np.zeros((GH, GW, 3), np.float32)
    nrm = np.zeros((GH, GW, 3), np.float32); nrm[..., 2] = 1
    alpha = np.zeros((GH, GW), np.float32)          # soft coverage: > 0.5 inside (antialiased cutout edge)
    zone = np.zeros((GH, GW), np.int8)            # 0 clear, 1 dust, 2 skim, 3 render, 4 brick, 5 hole

    def place(x, z, h, w):
        """the panel window (rows, cols slices) and the matching local slices of an h x w array centred on (x, z)."""
        cx, cy = to_px(x, z)
        r0, c0 = int(round(cy - h / 2)), int(round(cx - w / 2))
        rr0, cc0 = max(r0, 0), max(c0, 0); rr1, cc1 = min(r0 + h, GH), min(c0 + w, GW)
        return (slice(rr0, rr1), slice(cc0, cc1)), (slice(rr0 - r0, rr1 - r0), slice(cc0 - c0, cc1 - c0))

    # 1) dust runs first (the craters paint over their tops)
    for st in strikes:
        if not st['streak']: continue
        D = st['D']
        wm, lm = D * rng.uniform(0.20, 0.40), D * st['streak']
        h, w = int(lm * DENS), max(8, int(wm * DENS))
        op = leaks[int(rng.integers(len(leaks)))]
        if op.shape[0] > op.shape[1]:                        # Leaking006: one run from a point, the whole map
            x0, y0, sw, sh = 0, 0, op.shape[1], op.shape[0]
        else:                                                # 001-005: a band of runs hanging from the top edge
            sh = op.shape[0] * rng.uniform(0.32, 0.45); sw = min(w * rng.uniform(1.0, 1.6), op.shape[1] - 2)
            x0 = rng.uniform(0, op.shape[1] - sw); y0 = 0
        o = np.asarray(Image.fromarray((op * 255).astype(np.uint8)).transform((w, h), Image.EXTENT, (x0, y0, x0 + sw, y0 + sh), Image.BICUBIC)).astype(np.float32) / 255
        o = o / (np.percentile(o, 97) + 1e-3)
        o = np.clip(0.45 * o + 1.6 * (o - blur(o, max(2, w // 5))), 0, None)   # keep the separate drip lines, not the band
        yy = np.linspace(0, 1, h)[:, None]; xx = np.linspace(-1, 1, w)[None, :]
        env = (1 - yy) ** rng.uniform(1.3, 2.4) * np.exp(-(xx / rng.uniform(0.30, 0.55)) ** 2)
        dd, _, dh = S['dust'].crop((h, w))
        grain = dh - blur(dh, 2); grain /= grain.std() + 1e-4           # the dust scan's own grain breaks the runs up
        v = o * env + 0.03 * grain - rng.uniform(0.40, 0.52) - 0.30 * yy      # thins out as it runs down
        cov = np.clip(v * 6 + 0.5, 0, 1)
        a = cov > 0.02
        if (cov > 0.5).sum() < 20: continue
        c = grade(dd, (0.66, 0.64, 0.60), 0.85, 1.0)
        c = c / (lum(c).mean() + 1e-3) * 0.52 * (0.94 + 0.12 * np.clip(o, 0, 1))[..., None]
        top = st['z'] - D * 0.18
        G, L_ = place(st['x'] + D * 0.05 * rng.normal(), top - lm / 2, h, w)
        a = a[L_]; cov = cov[L_]
        free = a & (zone[G] <= 1) & (cov > alpha[G])
        col[G] = np.where(free[..., None], c[L_], col[G])
        depth[G] = np.where(free, 0.0, depth[G])
        zone[G] = np.where(free, 1, zone[G]); alpha[G] = np.where(free, cov, alpha[G])

    # 2) the strikes
    for st in strikes:
        D = st['D']; Dp = D * DENS
        el = st['kind'] == 'graze'
        om = outer.take(Dp, st['angle'] if not el else st['travel'], st['flip'], elongated=el)
        pad = int(0.15 * max(om.shape)) + 8
        om = np.pad(om, pad)
        h, w = om.shape
        sk_d, sk_n, sk_h = S['skim'].crop((h, w), flip=bool(rng.integers(2)))
        re_d, re_n, re_h = S['render'].crop((h, w), flip=bool(rng.integers(2)))
        cr_d, cr_n, cr_h = S['crumb'].crop((h, w), flip=bool(rng.integers(2)))
        crk = cr_h - blur(cr_h, 4); crk /= crk.std() + 1e-4                # crumbly render: torn edges
        fine = cr_h - blur(cr_h, 1); fine /= fine.std() + 1e-4
        # the patch outline, smoothed of its resampling steps, its edge roughened by the render scan's own grain
        osoft = blur(om, 1) + 0.09 * fine + 0.05 * crk
        ocov = np.clip((osoft - 0.5) * 5 + 0.5, 0, 1)
        O = osoft > 0.5
        ys, xs = np.nonzero(O)
        # impact point: near the patch's middle (the deepest), not exactly centred
        cy = ys.mean() + st['off'][1] * h * 0.5; cx = xs.mean() + st['off'][0] * w * 0.5
        im = inner.take(Dp * st['inner'], float(rng.uniform(0, 360)), bool(rng.integers(2)), sat=False)
        I = np.zeros((h, w), np.float32)
        iy = int(np.clip(cy - im.shape[0] / 2, 0, h - im.shape[0])); ix = int(np.clip(cx - im.shape[1] / 2, 0, w - im.shape[1]))
        I[iy:iy + im.shape[0], ix:ix + im.shape[1]] = im
        I = (blur(I, 1) + 0.13 * crk) > 0.5
        I &= erode(O, max(2, int(Dp * 0.03)))
        if I.sum() < 10: I = erode(O, max(2, int(Dp * 0.12)))
        # depths (m, behind the front plane): broken paint lip 0, skim layer ~0.6 mm, crater bowl into the render
        bowl = blur(I.astype(np.float32), max(2, int(Dp * 0.06)))
        bowl = np.clip(bowl * 1.25, 0, 1)
        d_skim = 0.0004 + 0.0005 * (1 - sk_h)
        dI0 = rng.uniform(0.0010, 0.0016)
        dI1 = min(DMAX * 0.85, 0.0025 + 0.06 * D) * (0.6 if el else 1.0)
        d_rend = dI0 + (dI1 - dI0) * bowl ** 1.3 + 0.0020 * (0.5 - cr_h) + 0.0008 * (0.5 - re_h)
        lip = O & ~erode(O, 1)
        local_d = np.where(I, np.clip(d_rend, dI0 * 0.8, DMAX), np.where(O, d_skim, 0.0))
        local_d = np.where(lip, 0.0001, local_d)
        lz = np.where(I, 3, np.where(O, 2, 0)).astype(np.int8)
        rm = smooth(0.35, 0.65, blur(cr_h, 3) + 0.25 * (0.5 - re_h))          # crumbly vs sandy render patches
        c_rend = grade(re_d, (0.60, 0.58, 0.54), 0.55, 1.05) * (1 - rm[..., None]) + grade(cr_d, (0.58, 0.56, 0.52), 0.6, 1.0) * rm[..., None]
        c_rend = c_rend / (lum(c_rend).mean() + 1e-3) * 0.38
        frac = np.clip(local_d / DMAX, 0, 1)
        c_rend = c_rend * (1 - 0.22 * frac ** 1.2 - 0.22 * bowl)[..., None]
        c_skim = grade(sk_d, (0.80, 0.77, 0.71), 0.7, 1.0)
        c_skim = c_skim / (lum(c_skim).mean() + 1e-3) * 0.50
        sk_n = sk_n * np.array([0.5, 0.5, 1.0], np.float32); sk_n /= np.linalg.norm(sk_n, axis=-1, keepdims=True)
        n_loc = np.where((lz == 3)[..., None], np.where(rm[..., None] > 0.5, cr_n, re_n), sk_n)
        c_loc = np.where((lz == 3)[..., None], c_rend, c_skim)
        if st['brick']:
            # damaged_plaster's real broken-out brick (crumbly, plaster crumbs left on), graded to the block's ochre
            b_d, b_n, b_h = S['brick'].crop((h, w), flip=bool(rng.integers(2)),
                                            score=lambda q: float(((q[..., 0] - q[..., 2]) > 0.2).mean() > 0.6) + float(((q[..., 0] - q[..., 2]) > 0.2).mean()))
            core = I & (bowl > rng.uniform(0.72, 0.85)) & ~((cr_h > np.percentile(cr_h, 80)) & (bowl < 0.92))
            cl = lum(cr_d); cl = cl / (cl.mean() + 1e-3)                      # broken brick: crumbly, not a clean face
            core &= crk > -0.4                                            # render crumbs left stuck on the brick
            c_b = grade(b_d, (0.72, 0.58, 0.40), 0.65, 0.9) * (0.45 + 0.55 * cl)[..., None] * (1 - 0.25 * frac[..., None])
            local_d = np.where(core, np.clip(dI1 + 0.0008 + 0.0030 * (0.55 - b_h), dI1, DMAX), local_d)
            c_loc = np.where(core[..., None], c_b, c_loc)
            n_loc = np.where(core[..., None], 0.25 * b_n + 0.75 * cr_n, n_loc)
            lz = np.where(core, 4, lz)
        if st['hole']:
            hm = inner.take(max(6.0, DENS * rng.uniform(0.008, 0.013) * (1.25 if D > 0.1 else 1.0)), float(rng.uniform(0, 360)), False, sat=False, amin=1500)
            HM = np.zeros((h, w), np.float32)
            hy, hx = int(np.clip(cy - hm.shape[0] / 2, 0, h - hm.shape[0])), int(np.clip(cx - hm.shape[1] / 2, 0, w - hm.shape[1]))
            HM[hy:hy + hm.shape[0], hx:hx + hm.shape[1]] = hm
            HM = blur(HM, 1) + 0.06 * fine
            hole = (HM > 0.5) & O
            hsoft = blur(HM, 2)
            local_d = np.where(hole, DMAX, local_d)
            c_hole = re_d * (0.07 + 0.16 * (1 - smooth(0.35, 0.95, hsoft)))[..., None]
            c_loc = np.where(hole[..., None], c_hole, c_loc)
            ring = (hsoft > 0.08) & ~hole & I                     # crushed, grey-dark rim straight round the hole
            c_loc = np.where(ring[..., None], c_loc * (1 - 0.35 * smooth(0.08, 0.5, hsoft))[..., None], c_loc)
            lz = np.where(hole, 5, lz)
        G, L_ = place(st['x'] + (w / 2 - cx) / DENS, st['z'] - (h / 2 - cy) / DENS, h, w)
        ld = local_d[L_]; Ol = O[L_]; oc = ocov[L_]
        Ol = oc > 0.02
        win = Ol & ((ld > depth[G]) | (zone[G] <= 2)) & ((oc >= 0.5) | (alpha[G] < oc))
        depth[G] = np.where(win, np.maximum(ld, np.where(zone[G] == 1, 0, depth[G])), depth[G])
        col[G] = np.where(win[..., None], c_loc[L_], col[G])
        nrm[G] = np.where(win[..., None], n_loc[L_], nrm[G])
        zone[G] = np.where(win, lz[L_], zone[G])
        alpha[G] = np.maximum(alpha[G], oc)

    # dust settles on the upward-facing lower walls inside each crater; crevices darken (AO into the albedo)
    occ = zone >= 2
    gz = np.gradient(blur(depth, 2), axis=0) * DENS          # rows go down: > 0 where the surface faces up
    near_hole = dilate(zone == 5, 3)
    up = smooth(0.12, 0.8, gz) * (1 - smooth(1.6, 3.0, gz)) * occ * ~near_hole
    dust_c = np.array([0.76, 0.74, 0.70], np.float32)
    col = col * (1 - 0.45 * up[..., None]) + dust_c * 0.45 * up[..., None]
    cav = np.clip((depth - blur(depth, 6) - 0.0006) / 0.003, -1, 1) * occ
    col = col * ((1 - 0.28 * np.clip(cav, 0, 1)) * (1 + 0.05 * np.clip(-cav, 0, 1)))[..., None]
    # the overhanging upper lip of each crater throws a shadow line onto the bowl just under it
    dsh = np.zeros_like(depth); dsh[3:] = depth[:-3]
    lipsh = np.clip((depth - dsh) / 0.003, 0, 1) * occ
    col = col * (1 - 0.25 * blur(lipsh, 1))[..., None]
    # light falls mostly from above (ceiling, window): the upper rim of each crater shades the bowl below it.
    # Horizon test along the light direction (from up and a little left), sun-like 40 deg over the wall.
    dpt = blur(depth, 1)
    hor = np.zeros_like(depth)
    dy, dx = -0.94, -0.34
    tan_el = math.tan(math.radians(40))
    for k in range(1, 30):
        oy, ox = int(round(k * dy)), int(round(k * dx))
        sh_ = np.full_like(dpt, 0.0)
        ys0, ys1 = max(0, -oy), GH - max(0, oy); xs0, xs1 = max(0, -ox), GW - max(0, ox)
        sh_[ys0:ys1, xs0:xs1] = dpt[ys0 + oy:ys1 + oy, xs0 + ox:xs1 + ox]
        hor = np.maximum(hor, dpt - sh_ - k / DENS * tan_el)
    shade = smooth(0.0, 0.0018, hor) * occ
    col = col * (1 - 0.42 * blur(shade, 1))[..., None]
    return dict(depth=depth, col=np.clip(col, 0.03, 0.92), nrm=nrm, alpha=alpha, zone=zone)


# ---------------------------------------------------------------- quick 2D look (FAST=1)
def quick_look(t, out):
    """the decal over a real painted-plaster scan, lit from the upper left via the normals: for fast iteration."""
    a = t['alpha'] > 0.5
    gx = np.gradient(blur(t['depth'], 1), axis=1) * DENS; gy = np.gradient(blur(t['depth'], 1), axis=0) * DENS
    n = t['nrm'].copy(); n[..., 0] += gx * 1.0; n[..., 1] -= gy * 1.0
    n /= np.linalg.norm(n, axis=-1, keepdims=True) + 1e-6
    Ld = np.array([-0.45, 0.55, 0.70]); Ld /= np.linalg.norm(Ld)
    sh = np.clip((n * Ld).sum(-1), 0, 1) * 0.75 + 0.3
    wall = Image.open(os.path.join(CC0, 'painted_plaster_wall', '2k', 'painted_plaster_wall_diff_2k.jpg')).convert('RGB').resize((GW, GH))
    wall = np.asarray(wall).astype(np.float32) / 255 * np.array([1.05, 1.0, 0.86])
    img = np.where(a[..., None], t['col'] * sh[..., None], wall * 0.92)
    img = np.clip(img, 0, 1) ** (1 / 1.15)
    Image.fromarray((img * 255).astype(np.uint8)).resize((GW // 2, GH // 2), Image.LANCZOS).save(out + '_full.jpg', quality=88)
    c0, r0 = to_px(-0.25, 1.10)
    Image.fromarray((img[int(r0):int(r0) + 900, int(c0):int(c0) + 1100] * 255).astype(np.uint8)).save(out + '_crop.jpg', quality=90)


# ---------------------------------------------------------------- islands and atlas
BLK = 8


def islands(t):
    a = blur((t['alpha'] > 0).astype(np.float32), 3) > 0.01
    bh, bw = (GH + BLK - 1) // BLK, (GW + BLK - 1) // BLK
    pad = np.zeros((bh * BLK, bw * BLK), bool); pad[:GH, :GW] = a
    occ = pad.reshape(bh, BLK, bw, BLK).any(axis=(1, 3))
    o2 = occ.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            o2 |= np.roll(np.roll(occ, dy, 0), dx, 1)
    lab = label(o2) - 1
    n = lab.max() + 1
    out = []
    for k in range(n):
        ys, xs = np.nonzero(lab == k)
        out.append(dict(k=k, r0=ys.min() * BLK, r1=min((ys.max() + 1) * BLK, GH), c0=xs.min() * BLK, c1=min((xs.max() + 1) * BLK, GW)))
    full = np.repeat(np.repeat(lab, BLK, 0), BLK, 1)[:GH, :GW]
    return out, full


def pack(isl):
    """shelf packing, tall islands first. Returns the atlas height (power of two), huge if it can't fit."""
    for c in isl: c['w'] = c['c1'] - c['c0']; c['h'] = c['r1'] - c['r0']
    if max(c['w'] for c in isl) + 2 * GUT > ATW: return 1 << 20
    x = y = GUT; row = 0
    for c in sorted(isl, key=lambda c: -c['h']):
        if x + c['w'] + GUT > ATW: x = GUT; y += row + GUT; row = 0
        c['ax'], c['ay'] = x, y
        x += c['w'] + GUT; row = max(row, c['h'])
    hgt = y + row + GUT
    ah = 256
    while ah < hgt: ah *= 2
    return ah


def build_atlas(t, isl, lab, AH):
    a = t['alpha']
    hd = -blur(t['depth'], 1)                                # the craters' full relief into the normal map
    gx = np.gradient(hd, axis=1) * DENS; gy = -np.gradient(hd, axis=0) * DENS
    n1 = t['nrm']
    nx, ny, nz = n1[..., 0] - gx, n1[..., 1] - gy, n1[..., 2]
    l = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    n = np.dstack([nx / l, ny / l, nz / l])
    n = np.where((a > 0)[..., None], n, np.array([0, 0, 1], np.float32))
    a_s = np.clip((a - 0.5) * 1.4 + 0.45, 0, 1)              # the 0.5 coverage contour lands on the engine's 0.45 cut
    a_s = np.where(a >= 0.5, np.maximum(a_s, 0.75), a_s)     # (inside stays well opaque: nothing reads translucent)
    bl = blur(t['col'] * a[..., None], 4) / np.maximum(blur(a, 4), 1e-3)[..., None]
    rgb = np.where((a > 0)[..., None], t['col'], np.where((blur(a, 4) > 1e-3)[..., None], bl, 0.6))
    alb = np.full((AH, ATW, 3), 0.6, np.float32); al = np.zeros((AH, ATW), np.float32)
    nmap = np.zeros((AH, ATW, 3), np.float32); nmap[..., 2] = 1
    for c in isl:
        sl = (slice(c['r0'], c['r1']), slice(c['c0'], c['c1']))
        mine = lab[sl] == c['k']
        y, x = c['ay'], c['ax']
        alb[y:y + c['h'], x:x + c['w']] = rgb[sl]
        al[y:y + c['h'], x:x + c['w']] = np.where(mine, a_s[sl], 0)
        nmap[y:y + c['h'], x:x + c['w']] = n[sl]
    os.makedirs(TEX, exist_ok=True)
    for f in os.listdir(TEX): os.remove(os.path.join(TEX, f))
    Image.fromarray((np.dstack([alb, al]) * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(TEX, 'bullet_wall.png'), optimize=True)
    Image.fromarray(((nmap * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8), 'RGB').save(os.path.join(TEX, 'bullet_wall_n.jpg'), quality=92)
    K.log('atlas %dx%d, opaque %.1f%%' % (ATW, AH, 100 * (al > 0.45).mean()))


# ---------------------------------------------------------------- geometry
def build_meshes(t, isl, lab, AH):
    import bpy, bmesh
    db = blur(t['depth'], 1)
    op = blur((t['alpha'] > 0).astype(np.float32), 2) > 0.01
    verts, faces, uvs = [], [], []
    for c in isl:
        x0 = c['c0'] / DENS - W / 2; x1 = c['c1'] / DENS - W / 2
        z1 = H - c['r0'] / DENS; z0 = H - c['r1'] / DENS
        nx, nz = max(2, int(round((x1 - x0) / CELL)) + 1), max(2, int(round((z1 - z0) / CELL)) + 1)
        gx = np.linspace(x0, x1, nx); gz = np.linspace(z1, z0, nz)
        pc = np.clip(((gx + W / 2) * DENS).astype(int), 0, GW - 1); pr = np.clip(((H - gz) * DENS).astype(int), 0, GH - 1)
        dg = db[np.ix_(pr, pc)]
        cc = np.clip((((gx[:-1] + gx[1:]) / 2 + W / 2) * DENS).astype(int), 0, GW - 1)
        cr = np.clip(((H - (gz[:-1] + gz[1:]) / 2) * DENS).astype(int), 0, GH - 1)
        keep = op[np.ix_(cr, cc)]                            # a cell stays if any texel under it may be opaque
        for pr2, pc2 in ((pr[:-1], pc[:-1]), (pr[1:], pc[:-1]), (pr[:-1], pc[1:]), (pr[1:], pc[1:])):
            keep |= op[np.ix_(pr2, pc2)]
        keep &= lab[np.ix_(cr, cc)] == c['k']
        used = np.zeros((nz, nx), bool)
        used[:-1, :-1] |= keep; used[1:, :-1] |= keep; used[:-1, 1:] |= keep; used[1:, 1:] |= keep
        vid = -np.ones((nz, nx), int); vid[used] = np.arange(used.sum()) + len(verts)
        jj, ii = np.nonzero(used)
        px = (gx[ii] + W / 2) * DENS - c['c0']; py = (H - gz[jj]) * DENS - c['r0']
        verts += list(zip(gx[ii], YF + GEO * dg[jj, ii], gz[jj]))
        uvs += list(zip((c['ax'] + px) / ATW, 1 - (c['ay'] + py) / AH))
        cj, ci = np.nonzero(keep)
        faces += list(zip(vid[cj, ci], vid[cj + 1, ci], vid[cj + 1, ci + 1], vid[cj, ci + 1]))
    me = bpy.data.meshes.new('strikes')
    me.from_pydata([tuple(map(float, v)) for v in verts], [], [tuple(map(int, f)) for f in faces])
    uvl = me.uv_layers.new(name='UVMap')
    lv = np.zeros(len(me.loops), int); me.loops.foreach_get('vertex_index', lv)
    uvl.data.foreach_set('uv', np.asarray(uvs, np.float32)[lv].ravel())
    me.materials.append(K._mats['bullet'])
    ob = bpy.data.objects.new('strikes', me); bpy.context.collection.objects.link(ob)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='FIXED', ngon_method='BEAUTY')
    for f in bm.faces: f.smooth = True
    bm.to_mesh(me); bm.free()
    n0 = len(me.polygons)
    md = ob.modifiers.new('dec', 'DECIMATE'); md.decimate_type = 'COLLAPSE'
    md.ratio = min(1.0, TRIS / max(n0, 1)); md.use_collapse_triangulate = True
    K.apply_all([ob])
    for v in ob.data.vertices: v.co.y = min(max(v.co.y, YF), YF + GEO * DMAX)
    # back plane on the wall: the panel's full footprint and thickness; maps to a clear atlas texel
    m2 = K.Mesh()
    cu, cv = 1.5 / ATW, 1 - 1.5 / AH
    m2.face([(W / 2, -YF, 0), (-W / 2, -YF, 0), (-W / 2, -YF, H), (W / 2, -YF, H)], [(cu, cv)] * 4, 'bullet')
    ob2 = m2.build('back')
    K.log('mesh: %d tris -> %d' % (n0, len(ob.data.polygons)))
    return [ob, ob2]


# ---------------------------------------------------------------- previews and review
def wall_scene(paint_rgb):
    """a dim interior: the decal on a painted plaster wall (real scan), soft window light from the left, a weak fill."""
    import bpy
    from mathutils import Vector
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene
    sc.cycles.samples = int(os.environ.get('BW_SAMPLES', '64')); sc.cycles.max_bounces = 4
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = -0.5
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.42, 0.40, 0.37, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.25
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, T / 2 + 0.00005, 0.8), rotation=(math.radians(90), 0, 0))
    wall = bpy.context.active_object; wall.scale = (5.4, 3.6, 1)
    me = wall.data; uvl = me.uv_layers.active
    for lp in me.loops:
        co = me.vertices[lp.vertex_index].co; uvl.data[lp.index].uv = (co.x * 5.4 / 1.8, co.y * 3.6 / 1.8)
    wm = bpy.data.materials.new('wall'); wm.use_nodes = True; nt = wm.node_tree; b = nt.nodes['Principled BSDF']
    base = os.path.join(CC0, 'painted_plaster_wall', '2k', 'painted_plaster_wall_%s_2k.jpg')
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(base % 'diff')
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = 1.0
    nt.links.new(tx.outputs['Color'], mix.inputs[6]); mix.inputs[7].default_value = paint_rgb
    nt.links.new(mix.outputs[2], b.inputs['Base Color'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(base % 'nor_gl')
    tn.image.colorspace_settings.name = 'Non-Color'
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = 0.6
    nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = 0.9
    wall.data.materials.append(wm)
    # window light: a big soft area light off to the left, raking across the wall a little
    ld = bpy.data.lights.new('window', 'AREA'); ld.energy = float(os.environ.get('BW_LIGHT', '320')); ld.shape = 'RECTANGLE'; ld.size = 1.2; ld.size_y = 1.6
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (-2.6, -1.6, 1.5)
    lo.rotation_euler = (Vector((0.0, 0, 0.9)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    lf = bpy.data.lights.new('fill', 'AREA'); lf.energy = 60; lf.size = 2.0
    fo = bpy.data.objects.new('fill', lf); sc.collection.objects.link(fo)
    fo.location = (1.5, -2.5, 1.0)
    fo.rotation_euler = (Vector((0.0, 0, 0.9)) - fo.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    return sc, cam


def render_views(paint_rgb, tag, views):
    import bpy
    from mathutils import Vector
    sc, cam = wall_scene(paint_rgb)
    paths = []
    for v, loc, tgt, lens, res in views:
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.resolution_x, sc.render.resolution_y = res
        p = os.path.join(K.PREVIEWS, f'{NAME}_{tag}{v}.png'); sc.render.filepath = p
        bpy.ops.render.render(write_still=True); paths.append(p)
    K.log('previews', paths)
    return paths


def previews():
    s = layout()
    big = sorted(s, key=lambda q: -q['D'])
    st = min(big[:4], key=lambda q: abs(q['x'] - 0.06) + abs(q['z'] - 0.86))
    cream = (0.96, 0.86, 0.66, 1.0); green = (0.56, 0.72, 0.60, 1.0)
    render_views(cream, 'wall_', [('front', (0, -2.7, 0.88), (0, 0, 0.82), 35, (1100, 880)),
                                  ('close', (st['x'] + 0.12, -0.55, st['z'] + 0.05), (st['x'], 0, st['z'] - 0.03), 50, (1000, 760))])
    render_views(green, 'green_', [('mid', (0.35, -1.25, 1.05), (0.06, 0, 0.80), 50, (1000, 760))])


def review():
    from PIL import ImageFont
    P = K.PREVIEWS
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 18)
    except Exception: font = ImageFont.load_default()
    sheet = Image.new('RGB', (2000, 1180), (28, 28, 28)); dr = ImageDraw.Draw(sheet)
    def put(im, box, text):
        x, y, w, h = box
        sheet.paste(im.convert('RGB').resize((w, h), Image.LANCZOS), (x, y))
        dr.rectangle((x, y + h - 26, x + w, y + h), fill=(20, 20, 20)); dr.text((x + 6, y + h - 23), text, fill=(235, 235, 235), font=font)
    put(Image.open(os.path.join(P, NAME + '_wall_front.png')), (0, 0, 1000, 800), 'furn_war_bullet_wall: Cycles, cream wall, window light')
    put(Image.open(os.path.join(P, NAME + '_wall_close.png')), (0, 800, 500, 380), 'close (cream)')
    put(Image.open(os.path.join(P, NAME + '_green_mid.png')), (500, 800, 500, 380), 'mid, oblique (green wall)')
    refs = [('worn_plaster_wall/2k/worn_plaster_wall_diff_2k.jpg', 'worn_plaster_wall: spall outlines'),
            ('hacked_concrete/2k/hacked_concrete_diff_2k.jpg', 'hacked_concrete: crater chip outlines'),
            ('Plaster003/1K-JPG/Plaster003_1K-JPG_Color.jpg', 'Plaster003: broken skim'),
            ('grey_plaster_02/2k/grey_plaster_02_diff_2k.jpg', 'grey_plaster_02: render'),
            ('rough_plaster_03/2k/rough_plaster_03_diff_2k.jpg', 'rough_plaster_03: crumbly render'),
            ('damaged_plaster/2k/damaged_plaster_diff_2k.jpg', 'damaged_plaster: broken-out brick'),
            ('Leaking001/1K-JPG/Leaking001_1K-JPG_Opacity.jpg', 'Leaking001 opacity: dust runs'),
            ('PaintedPlaster009/1K-JPG/PaintedPlaster009_1K-JPG_Color.jpg', 'PaintedPlaster009/015: more spall outlines')]
    for k, (f, lbl) in enumerate(refs):
        im = Image.open(os.path.join(CC0, f))
        s = im.size[0]
        im = im.crop((s // 4, s // 4, s // 4 + s // 2, s // 4 + int(s * 0.3)))
        put(im, (1000 + (k % 2) * 500, (k // 2) * 295, 500, 295), lbl)
    os.makedirs(os.path.join(P, 'review'), exist_ok=True)
    out = os.path.join(P, 'review', NAME + '_vs_ref.jpg')
    sheet.save(out, quality=88)
    K.log('review', out)


if __name__ == '__main__':
    if os.environ.get('PREVIEW_ONLY') == '1':
        previews(); review(); sys.exit(0)
    strikes = layout()
    t = paint(strikes)
    if os.environ.get('FAST') == '1':
        quick_look(t, '/tmp/bw/quick'); sys.exit(0)
    K.start()
    isl, lab = islands(t)
    AH = pack(isl)
    if AH > 2048: raise RuntimeError('atlas too tall (%d): run with a lower BW_DENS' % AH)
    K.log('%d strikes in %d islands, atlas %dx%d' % (len(strikes), len(isl), ATW, AH))
    build_atlas(t, isl, lab, AH)
    K.material('bullet', alb=os.path.join(TEX, 'bullet_wall.png'), nrm=os.path.join(TEX, 'bullet_wall_n.jpg'),
               rough=0.92, cutout=True)
    obs = build_meshes(t, isl, lab, AH)
    K.finish(NAME, obs)
