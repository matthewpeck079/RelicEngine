# furn_war_scorch_wall: the soot left on a plastered wall above where something burned (a doorway, or a sofa against the
# wall). A 2.4 x 2.4 m panel, visible face -y, its bottom edge on the top of the burn source (a 1.0-1.1 m wide opening).
#
# Round 2 rebuild: every visible tone comes from photographs; noise only steers blend masks.
#   - plume outline: a real soot plume photographed in Poly Haven's burnt_warehouse HDRI (rectified crop, lighting
#     fitted out; its lobed, cumulus-like flank used for both sides at different scales), filled into a soft field
#   - rising tongues and the break-up of the cut edge: ambientCG Leaking004 (a run stain used upside down: dense on
#     the lintel, streaks rising), Leaking008 (a rising stain's soft tongues), Leaking001 (streaky flanks); the engine
#     cuts alpha < 0.45, so the edge is those stains' crumbs over the outline, with a brown heat-stained fringe inside
#   - grain in the soot: Poly Haven burned_ground_01 (needles filtered out) and Leaking008's colour mottling; wall
#     texture showing through the thin soot: Poly Haven painted_plaster_wall
#   - heat damage in the hottest part: worn_plaster_wall's own peeled-paint patches (bared plaster, scorch rim), larger
#     the hotter; peeling_painted_wall's crack network as crazing; worn_cracked_plaster's relief as blistering
#   - curled paint flakes as geometry on the peel edges, faced with the sooted paint scan, backed with PaintedPlaster006
# Noise (fbm) only steers blend masks (where the heat zone frays, which copy of a scan shows).
# Run: /home/claude/bvenv/bin/python Art/hq/build_scorch_wall.py
#   HQ_TEX_ONLY=1 makes only the textures (+ /tmp/sw/flat_check.jpg); HQ_PREVIEW_ONLY=1 renders previews of the .glb and the review sheet
#   (HQ_REVIEW_ONLY=1: only the sheet).
import os, sys, math, random, glob
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageFilter
import hq_kit as K

NAME = 'furn_war_scorch_wall'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'scorch_wall')
CC0 = '/home/claude/cc0/assets'
N = 2048                 # decal texture, 2.4 m -> 853 px/m
W = H = 2.4
PX = W / N
THR = 0.45               # engine alpha cut
Y_FRONT = -0.003         # decal face (the back face sits at y = 0, on the wall)
FLAKE_OUT = 0.0068       # flakes rise at most this far off the decal face -> ~1 cm overall
BITS_M = 0.25            # metres of scan covered by one 512 px half of the bits texture
random.seed(7)


# ---------------------------------------------------------------- scan loading / sampling
def scan(asset, kind, mode='L'):
    pats = {'diff': '*_diff_*.jpg', 'nor': '*_nor_gl_*.jpg', 'disp': '*_disp_*.jpg',
            'Color': '*_Color.jpg', 'Opacity': '*_Opacity.jpg', 'NormalGL': '*_NormalGL.jpg'}
    fs = sorted(glob.glob(os.path.join(CC0, asset, '*', pats[kind])), key=lambda p: ('2k' not in p.lower(), p))
    if not fs: raise FileNotFoundError(f'{asset} {kind}: run python3 /home/claude/cc0/cc0.py get {asset}')
    return np.asarray(Image.open(fs[0]).convert(mode), np.float32) / 255.0


def sample(img, col, row, wrap=False, wrap_rows=None):
    """Bilinear sample of img (h, w[, c]) at float pixel coords (col, row). wrap: columns tile (and rows, unless
    wrap_rows=False: then rows clamp, for decal scans whose top and bottom must not meet)."""
    h, w = img.shape[:2]
    wr = wrap if wrap_rows is None else wrap_rows
    col = np.mod(col, w) if wrap else np.clip(col, 0, w - 1.001)
    row = np.mod(row, h) if wr else np.clip(row, 0, h - 1.001)
    c0 = np.floor(col).astype(np.int64); r0 = np.floor(row).astype(np.int64)
    if wrap: c0 %= w
    if wr: r0 %= h
    fc = (col - c0).astype(np.float32); fr = (row - r0).astype(np.float32)
    c1 = (c0 + 1) % w if wrap else np.minimum(c0 + 1, w - 1)
    r1 = (r0 + 1) % h if wr else np.minimum(r0 + 1, h - 1)
    if img.ndim == 3: fc = fc[..., None]; fr = fr[..., None]
    a = img[r0, c0] * (1 - fc) + img[r0, c1] * fc
    b = img[r1, c0] * (1 - fc) + img[r1, c1] * fc
    return a * (1 - fr) + b * fr


def blur(a, sigma):
    n0, n1 = a.shape
    ky = np.fft.fftfreq(n0)[:, None]; kx = np.fft.rfftfreq(n1)[None, :]
    g = np.exp(-2 * (math.pi * sigma) ** 2 * (kx * kx + ky * ky))
    return np.fft.irfft2(np.fft.rfft2(a) * g, s=a.shape).astype(np.float32)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def lum(rgb):
    return rgb[..., 0] * 0.2126 + rgb[..., 1] * 0.7152 + rgb[..., 2] * 0.0722


_grids = {}


def vnoise(x, y, seed):
    if seed not in _grids: _grids[seed] = np.random.default_rng(1000 + seed).random((256, 256)).astype(np.float32)
    g = _grids[seed]
    xf = np.floor(x); yf = np.floor(y); fx = (x - xf).astype(np.float32); fy = (y - yf).astype(np.float32)
    xi = xf.astype(np.int64) & 255; yi = yf.astype(np.int64) & 255; xj = (xi + 1) & 255; yj = (yi + 1) & 255
    u = fx * fx * (3 - 2 * fx); v = fy * fy * (3 - 2 * fy)
    a = g[yi, xi] + (g[yi, xj] - g[yi, xi]) * u; b = g[yj, xi] + (g[yj, xj] - g[yj, xi]) * u
    return (a + (b - a) * v) * 2 - 1


def fbm(x, y, seed, oct=4):
    s = 0; amp = 1.0; tot = 0; f = 1.0
    for o in range(oct):
        s = s + amp * vnoise(x * f + 17.3 * o, y * f - 9.1 * o, seed + o); tot += amp; amp *= 0.5; f *= 2.03
    return s / tot


def to_normal_img(nx, ny):
    nz = np.ones_like(nx)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    n = np.stack([nx / l, ny / l, nz / l], -1)
    return Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).clip(0, 255).astype(np.uint8), 'RGB')


def char_luma():
    """burned_ground_01 luminance with its bright pine needles opened out (min then max filter), as a ratio ~1."""
    d = Image.open(glob.glob(os.path.join(CC0, 'burned_ground_01', '2k', '*_diff_2k.jpg'))[0]).convert('L')
    o = d.filter(ImageFilter.MinFilter(9)).filter(ImageFilter.MaxFilter(9))
    a = np.asarray(o, np.float32) / 255.0
    a = 0.6 * a + 0.4 * blur(a, 1.2)
    return a / (blur(a, 120) + 1e-3)


_hdr = {}


def hdr_view(yaw, pitch, fov, size=700):
    """Rectified view into Poly Haven's burnt_warehouse HDRI (an equirectangular photo of a burnt-out hall whose
    plastered walls are fire-blackened, blistered and stained by soot plumes). Returns linear RGB."""
    if 'a' not in _hdr:
        import bpy
        img = bpy.data.images.load(os.path.join(CC0, 'burnt_warehouse', 'burnt_warehouse_2k.hdr'), check_existing=True)
        w, h = img.size
        _hdr['a'] = np.array(img.pixels[:], np.float32).reshape(h, w, 4)[::-1, :, :3].copy()
    a = _hdr['a']; h, w = a.shape[:2]
    f = 0.5 * size / math.tan(math.radians(fov) / 2)
    xs, ys = np.meshgrid(np.arange(size) - size / 2 + 0.5, np.arange(size) - size / 2 + 0.5)
    d = np.stack([xs, -ys, np.full_like(xs, f)], -1); d /= np.linalg.norm(d, axis=-1, keepdims=True)
    cp, sp = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
    y2 = d[..., 1] * cp + d[..., 2] * sp; z2 = -d[..., 1] * sp + d[..., 2] * cp; x2 = d[..., 0]
    cy, sy = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    x3 = x2 * cy + z2 * sy; z3 = -x2 * sy + z2 * cy
    lon = np.arctan2(x3, z3); lat = np.arcsin(np.clip(y2, -1, 1))
    return sample(a, (lon / (2 * math.pi) + 0.5) * w, (0.5 - lat / math.pi) * h, wrap=True, wrap_rows=False)


def flat_log_lum(v, keep=None):
    """log luminance with the room's lighting (a smooth quadratic fitted over `keep`) taken out."""
    L = np.log(lum(v) + 1e-3)
    n = L.shape[0]
    ys, xs = np.mgrid[0:n, 0:n] / float(n)
    A = np.stack([np.ones_like(xs), xs, ys, xs * xs, ys * ys, xs * ys], -1)
    sel = np.ones_like(L, bool) if keep is None else keep
    coef = np.linalg.lstsq(A[sel], L[sel], rcond=None)[0]
    return (L - A @ coef).astype(np.float32)


def soot_patch():
    """The outline of a real soot plume: the warehouse's dark patch beside its doorway (lobed, cumulus-like top),
    and its inside shading; the outline as a soft inside-field (1 inside, 0 outside, its 0.5 contour on the photographed outline). The patch is filled
    downward column by column so only its top and side outline matter."""
    v = hdr_view(4.0, 8.0, 34.0)
    n = v.shape[0]
    xs = np.mgrid[0:n, 0:n][1]
    R = flat_log_lum(v, xs < 0.75 * n)
    m = (-blur(R, 5) > 0.16).astype(np.float32)
    m[:, 505:] = 0; m[:, :200] = 0; m[430:] = 0                       # the patch only (not the door frame)
    fill = np.maximum.accumulate(m, axis=0)
    fill[400:] = np.maximum(fill[400:], fill[399:400])
    dark = np.clip(-blur(R, 4) / 0.6, -1, 1)                       # its own shading: + darker soot, - lighter
    return np.clip(blur(fill, 5), 0, 1), dark


def keep_connected(mask, near=13):
    """Drop soot islands that float free of the plume: grow the body up from the lintel row through the mask (on a
    4x coarser grid, so gaps under ~4 px are bridged), then keep only mask pixels within ~near px of it."""
    g = mask.reshape(N // 4, 4, N // 4, 4).any(axis=(1, 3))
    rec = np.zeros_like(g); rec[-1] = g[-1]
    while True:
        nr = rec.copy()
        nr[1:] |= rec[:-1]; nr[:-1] |= rec[1:]; nr[:, 1:] |= rec[:, :-1]; nr[:, :-1] |= rec[:, 1:]
        nr &= g
        if (nr == rec).all(): break
        rec = nr
    body = np.repeat(np.repeat(rec, 4, 0), 4, 1) & mask
    near_ = np.asarray(Image.fromarray((body * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(near))) > 0
    return mask & near_


def opn(asset, q=92):
    o = scan(asset, 'Opacity')
    return np.clip(o / np.percentile(o, q), 0, 1)


def make_decal():
    c = (np.arange(N, dtype=np.float32) + 0.5) * PX
    X = np.broadcast_to(c[None, :] - W / 2, (N, N)).astype(np.float32)
    Z = np.broadcast_to(H - c[:, None], (N, N)).astype(np.float32)          # 0 at the lintel, 2.4 at the top

    # plume coordinates: a fan widening from the opening (u = -1..1 across the soot body), axis wandering a little
    xc = 0.04 * np.sin(1.1 * Z + 0.4) * smooth(0.0, 1.2, Z) + 0.02
    hw = 0.60 + 0.38 * Z - 0.04 * Z * Z
    u = (X - xc) / hw
    au = np.abs(u)

    # the outline and the inside shading: the real soot plume from the burnt warehouse, its left flank for the left
    # side and (re-placed, rescaled) for the right, blended across the middle where both are solid
    F, Fd = soot_patch()
    wl = smooth(0.25, -0.25, u)
    cl, rl = 480 + u * 200, 50 + (2.4 - Z) / 1.6 * 340
    cr, rr = 480 - u * 175, 80 + (2.4 - Z) / 1.6 * 300                    # right flank: same flank, other scale/height
    P = sample(F, cl, rl) * wl + sample(F, cr, rr) * (1 - wl)
    P *= smooth(1.22, 0.98, au)
    side = smooth(1.15, 0.7, au)

    # photographed stains laid in the plume (columns follow x, fanning a little; rows follow height): Leaking004 (a run
    # stain used upside down: dense on the lintel, streaks rising) and Leaking008 (a rising stain's soft tongues)
    # break the outline into rising tongues and crumbs; Leaking001's streaky middle band roughens the flanks
    xe = (X - xc) / (1 + 0.28 * Z)
    o4 = opn('Leaking004'); h4, w4 = o4.shape
    c4_, r4_ = 700 + xe * 520, Z / 2.3 * (h4 - 1) * 0.93
    S4 = sample(o4, c4_, r4_, wrap=True, wrap_rows=False)
    S4b = sample(blur(o4, 4), c4_, r4_, wrap=True, wrap_rows=False)
    o8 = opn('Leaking008', 97); h8, w8 = o8.shape
    S8 = sample(blur(o8, 2), 900 + xe * 560, (1 - np.clip(Z / 2.5, 0, 1)) * (h8 - 1), wrap=True, wrap_rows=False)
    o1 = blur(opn('Leaking001'), 2.5); h1, w1 = o1.shape
    Sf = sample(o1, 1200 + xe * 600 * np.sign(u), 0.3 * h1 + Z / 2.4 * 0.4 * h1, wrap=True, wrap_rows=False)
    # char speckle from Poly Haven burned_ground_01 (needles filtered out): grain in the soot and crumbs at its edge
    cl_ = char_luma(); hc = cl_.shape[0] / 1.0
    G = sample(cl_, (X + 1.2) * hc, (2.4 - Z) * hc, wrap=True)
    G = G - blur(G, 25)

    # density: a fan dense over the opening, thinning upward, its top shaped by the photographed plume outline
    zt = 2.35 * (1 - 0.28 * u * u)
    base = smooth(1.25, 0.2, au) * smooth(zt, 0.5 * zt, Z) ** 0.8
    lintel = np.exp(-Z / 0.10) * smooth(1.1, 0.85, au)
    hot = np.exp(-Z / 0.65) * smooth(1.0, 0.3, au)
    body = (0.56 * base + 0.40 * P) * (0.8 + 0.2 * smooth(2.3, 0.6, Z)) + 0.28 * hot + 0.3 * lintel
    e = smooth(0.45, 1.0, au)                                               # flanks: the stains decide the edge
    pert = ((0.18 + 0.12 * e) * (S8 - 0.35) + (0.12 + 0.08 * e) * (S4b - 0.3) + 0.05 * (S4 - S4b)
            + 0.10 * e * (Sf - Sf.mean()) + 0.04 * G)
    fall = smooth(1.45, 1.0, au)
    # beside the opening the soot only starts a little above its head (it rolled out and up, not down the jambs)
    fall = fall * (1 - (1 - smooth(0.0, 0.28, Z)) * smooth(0.5, 0.62, np.abs(X - 0.02)))
    D = np.clip((body + pert) * fall, 0, 1)
    thin = 0.72 + 0.28 * np.exp(-Z / 0.9)                                   # the deposit thins with height
    Dt = np.clip((body * 1.05 * thin + 0.25 * blur(pert, 6) + 0.0 * G) * fall, 0, 1)   # tone: calm inside

    alpha = keep_connected(D > THR)
    Dt = np.where(alpha, np.maximum(Dt, THR), Dt)

    t = smooth(THR, 0.92, Dt) ** 0.8
    stops = [(0.0, (132, 122, 107)), (0.12, (117, 104, 88)), (0.32, (98, 90, 82)), (0.6, (70, 66, 62)),
             (0.84, (45, 42, 39)), (1.0, (32, 30, 28))]
    ks = [s_[0] for s_ in stops]
    col = np.stack([np.interp(t, ks, [s_[1][k] for s_ in stops]) for k in range(3)], -1).astype(np.float32)

    # photographed mottling: the stain's own colour, the burnt wall, and the plaster showing through thin soot
    pw = lum(scan('painted_plaster_wall', 'diff', 'RGB')); sp_ = pw.shape[0] / 1.8
    Pl = sample(pw, (X + 1.2) * sp_, (2.4 - Z) * sp_, wrap=True); Pl = Pl / (blur(Pl, 90) + 1e-3)
    c8 = lum(scan('Leaking008', 'Color', 'RGB'))
    l8 = sample(c8, 900 + (X + 1.2) / 2.4 * 1100, (1 - np.clip(Z / 2.6, 0, 1)) * (c8.shape[0] - 1), wrap=True, wrap_rows=False)
    l8 = l8 / (blur(l8, 40) + 1e-3)
    mid = smooth(0.0, 0.35, t) * smooth(1.0, 0.65, t)
    f = 1 + 0.4 * (l8 - 1) * (0.3 + 0.7 * mid) + 0.25 * G * (0.3 + 0.7 * mid) + 0.9 * (Pl - 1) * (1 - 0.7 * t)
    col *= np.clip(f, 0.65, 1.4)[..., None]

    # heat damage in the hottest part. Peeled patches: worn_plaster_wall's own peeled-paint patches (picked out by
    # their brown bared plaster against the grey paint), larger the hotter it got. Crazing: peeling_painted_wall's
    # crack network (from its paint colour), two differently placed copies.
    heat = smooth(1.0, 0.1, np.hypot((X - xc) / 0.72, (Z - 0.1) / 0.95)) * \
        smooth(-0.5, 0.3, fbm(X * 2.4, Z * 2.4 + 3, 31, 3) + 0.25) * side
    wd = scan('worn_plaster_wall', 'diff', 'RGB')
    wl_ = lum(wd) * 255
    wf = blur((wd[..., 0] - wd[..., 2]) * 255, 3) + 0.6 * (blur(wl_, 120) - blur(wl_, 3))   # brown and darker than the paint
    hwp = wd.shape[0] / 1.5                                                 # 1.5 m of wall per scan tile
    wc_, wr_ = 600 + (X - xc) * hwp, (2.4 - Z + 0.35) * hwp
    wsg = np.where(np.mod(wc_, 2600) > 1300, -1.0, 1.0).astype(np.float32)   # mirrored stretches flip the normal's x
    wc_ = 1300 - np.abs(np.mod(wc_, 2600) - 1300)                           # mirrored inside cols 0-1300: its pilaster stays out
    Fw = sample(wf, wc_, wr_, wrap=True)
    pthr = 50 - 15 * heat
    peel = (Fw > pthr) & (heat > 0.12)
    peel_d = (Fw - pthr) / 8.0
    pd = scan('peeling_painted_wall', 'diff', 'RGB')
    red = (pd[..., 0] - (pd[..., 1] + pd[..., 2]) / 2) * 255
    ex = smooth(42, 30, red)
    hp = pd.shape[0] / 1.1
    pc1, pr1 = (X + 0.7) * hp, (2.4 - Z) * hp
    pc2, pr2 = (Z + 0.31) * hp * 0.93, (X + 1.9) * hp * 0.93                 # second copy turned 90 degrees
    cm = smooth(-0.25, 0.25, fbm(X * 1.6 + 7, Z * 1.6, 21, 3))
    E = sample(ex, pc1, pr1, wrap=True) * (1 - cm) + sample(ex, pc2, pr2, wrap=True) * cm
    crack = (E > 0.5) & (heat > 0.06) & ~peel
    # the bared plaster: the scan's own patch colour, faded toward grey, lighter than the soot (the paint carried
    # most of the soot away with it), a tan scorch rim where the paint edge was
    pcol = sample(wd, wc_, wr_, wrap=True) * 255
    pg = lum(pcol)[..., None]
    pcol = pcol * 0.35 + pg * 0.65
    pcol = pcol / (blur(pg[..., 0], 60)[..., None] + 1) * 128 + np.array([4, 2, 0], np.float32)
    pcol *= np.clip(0.95 - 0.25 * t - 0.15 * heat + 0.25 * (Pl - 1), 0.45, 1.05)[..., None]
    rim = smooth(0.9, 0.0, peel_d) * peel
    pcol = pcol * (1 - 0.3 * rim[..., None]) + np.array([96, 74, 50], np.float32) * 0.3 * rim[..., None]
    col = np.where(crack[..., None], col * (0.82 + 0.1 * (1 - t))[..., None], col)
    col = np.where(peel[..., None], pcol, col)
    alpha |= peel

    # blistering in the core: worn_cracked_plaster's raised cells catch a little light through the soot
    bd = lum(scan('worn_cracked_plaster', 'diff', 'RGB')); hb = bd.shape[0] / 0.45
    B = sample(bd, (X + 0.3) * hb, (2.4 - Z) * hb, wrap=True); B = B / (blur(B, 40) + 1e-3)
    blis = smooth(0.35, 0.8, heat) * ~peel
    col *= np.clip(1 + 0.35 * (B - 1) * blis, 0.7, 1.3)[..., None]

    col = np.clip(col, 22, 232)
    col = np.where(alpha[..., None], col, np.array([132, 122, 107], np.float32))
    rgba = np.dstack([col.astype(np.uint8), (alpha * 255).astype(np.uint8)])
    Image.fromarray(rgba, 'RGBA').save(os.path.join(TEX, 'scorch.png'), optimize=True)

    # normal: plaster grain everywhere (weak), crazed/peeled paint relief in the heat zone, blisters in the core
    def nrm(asset, cc, rr, key='nor'):
        n = scan(asset, key, 'RGB') * 2 - 1
        return sample(n[..., 0], cc, rr, wrap=True), sample(n[..., 1], cc, rr, wrap=True)
    ax, ay = nrm('painted_plaster_wall', (X + 1.2) * sp_, (2.4 - Z) * sp_)
    bx1, by1 = nrm('peeling_painted_wall', pc1, pr1)
    bx2, by2 = nrm('peeling_painted_wall', pc2, pr2)
    bx2, by2 = -by2, bx2                                                     # second copy is turned: turn its normals
    bx = bx1 * (1 - cm) + bx2 * cm; by = by1 * (1 - cm) + by2 * cm
    cx_, cy_ = nrm('worn_cracked_plaster', (X + 0.3) * hb, (2.4 - Z) * hb)
    wp = smooth(0.02, 0.3, heat)
    wx, wy = nrm('worn_plaster_wall', wc_, wr_)
    wx = wx * wsg
    pk = blur(peel.astype(np.float32), 1.5)
    nx = ax * 0.6 + bx * 1.0 * wp + cx_ * 1.1 * blis + wx * 1.6 * pk
    ny = ay * 0.6 + by * 1.0 * wp + cy_ * 1.1 * blis + wy * 1.6 * pk
    to_normal_img(nx, ny).save(os.path.join(TEX, 'scorch_n.jpg'), quality=92)
    K.log('decal: alpha %.1f%%, peel %.2f%%, crack %.2f%%' % (alpha.mean() * 100, peel.mean() * 100, crack.mean() * 100))
    return alpha, peel, peel_d.astype(np.float32), heat
# ---------------------------------------------------------------- flakes: placed on spall edges, textured from scans
def pick_flakes(spall, spall_d, reg, count=8):
    e = spall & ~(np.roll(spall, 1, 0) & np.roll(spall, -1, 0) & np.roll(spall, 1, 1) & np.roll(spall, -1, 1))
    e &= reg > 0.45
    rr, cc = np.nonzero(e)
    r = random.Random(23)
    idx = list(range(len(rr))); r.shuffle(idx)
    gy, gx = np.gradient(blur(spall_d.astype(np.float32), 3))
    out = []
    for i in idx:
        x = (cc[i] + 0.5) * PX - W / 2; z = H - (rr[i] + 0.5) * PX
        if any((x - f['p'][0]) ** 2 + (z - f['p'][1]) ** 2 < 0.085 ** 2 for f in out): continue
        # direction into the patch (spall_d grows inward): image rows run down, z up
        dx, dz = gx[rr[i], cc[i]], -gy[rr[i], cc[i]]
        l = math.hypot(dx, dz)
        if l < 1e-6: continue
        dx, dz = dx / l, dz / l
        a = r.uniform(-0.5, 0.5); dx, dz = dx * math.cos(a) - dz * math.sin(a), dx * math.sin(a) + dz * math.cos(a)
        out.append(dict(p=(x, z), d=(dx, dz), w=r.uniform(0.016, 0.042), l=r.uniform(0.022, 0.055),
                        lift=math.radians(r.uniform(5, 20)), curl=math.radians(r.uniform(120, 290)),
                        fold=r.random() < 0.3, seed=len(out)))
        if len(out) >= count: break
    K.log('flakes', len(out))
    return out


def make_bits():
    """1024 x 512: left half a flake's face (peeling_painted_wall's paint, blackened as the soot around it),
    right half its back (PaintedPlaster006: old cream paint and plaster)."""
    out = np.zeros((512, 1024, 3), np.float32); nx = np.zeros((512, 1024), np.float32); ny = np.zeros_like(nx)
    for k, (asset, x0, y0, tile) in enumerate((('peeling_painted_wall', 300, 150, 1.1), ('PaintedPlaster006', 520, 180, 1.5))):
        if k == 0:
            c = scan(asset, 'diff', 'RGB'); n = scan(asset, 'nor', 'RGB') * 2 - 1
        else:
            c = scan(asset, 'Color', 'RGB'); n = scan(asset, 'NormalGL', 'RGB') * 2 - 1
        sc = c.shape[0] / tile
        g = (np.arange(512, dtype=np.float32) + 0.5) / 512 * BITS_M * sc
        cc, rr = np.meshgrid(g + x0, g + y0)
        col = sample(c, cc, rr, wrap=True) * 255
        if k == 0:
            l = lum(col)[..., None]
            col = (l * 0.8 + col * 0.2) * 0.30 + np.array([8, 7, 6], np.float32)
        else:
            col = col * 0.55 + np.array([70, 62, 54], np.float32) * 0.25           # the underside: old paint, smoke-dulled
        out[:, k * 512:(k + 1) * 512] = col
        nx[:, k * 512:(k + 1) * 512] = sample(n[..., 0], cc, rr, wrap=True)
        ny[:, k * 512:(k + 1) * 512] = sample(n[..., 1], cc, rr, wrap=True)
    Image.fromarray(np.clip(out, 20, 230).astype(np.uint8), 'RGB').save(os.path.join(TEX, 'bits.jpg'), quality=92)
    to_normal_img(nx, ny).save(os.path.join(TEX, 'bits_n.jpg'), quality=92)


def flat_check(alpha_path, out):
    """2D check: the decal cut at 0.45 over the PaintedPlaster012 scan (no lighting)."""
    d = np.asarray(Image.open(alpha_path), np.float32)
    wall = scan('PaintedPlaster012', 'Color', 'RGB') * 255
    s = wall.shape[0] / 1.5
    g = (np.arange(N, dtype=np.float32) + 0.5) * PX * s
    cc, rr = np.meshgrid(g, g)
    wl = sample(wall, cc, rr, wrap=True) * 1.12
    a = (d[..., 3] > 0.45 * 255)[..., None]
    img = np.where(a, d[..., :3], wl)
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).save(out, quality=88)


# ---------------------------------------------------------------- geometry
def build_panel(alpha):
    """Front and back faces over the cells the cutout uses (64 x 64 grid, trimmed to the plume)."""
    G = 64; b = N // G
    occ = alpha.reshape(G, b, G, b).any(axis=(1, 3))[::-1]            # occ[iz, ix], iz up
    o = occ.copy()
    o[1:] |= occ[:-1]; o[:-1] |= occ[1:]; o[:, 1:] |= occ[:, :-1]; o[:, :-1] |= occ[:, 1:]
    o[0, 0] = o[0, -1] = o[-1, 0] = o[-1, -1] = True        # corner cells keep the full 2.4 x 2.4 m bounds
    m = K.Mesh(); cols = []
    for side, y in ((0, Y_FRONT), (1, 0.0)):
        vid = {}
        def v(i, j):
            if (i, j) not in vid:
                vid[(i, j)] = len(m.v); m.v.append((i * W / G - W / 2, y, j * H / G)); cols.append(1.0)
            return vid[(i, j)]
        for iz in range(G):
            for ix in range(G):
                if not o[iz, ix]: continue
                q = [v(ix, iz), v(ix + 1, iz), v(ix + 1, iz + 1), v(ix, iz + 1)]
                uv = [(ix / G, iz / G), ((ix + 1) / G, iz / G), ((ix + 1) / G, (iz + 1) / G), (ix / G, (iz + 1) / G)]
                if side: q, uv = q[::-1], uv[::-1]
                m.f.append(tuple(q)); m.uv.append(uv); m.mat.append('scorch'); m.smooth.append(True)
    return m, cols


def bits_uv(region, ox, oz, a, b):
    """Bits texture UV of local (a, b) metres from an origin inside a half: 'top' (paint face) | 'under' (its back)."""
    u0 = 0.0 if region == 'top' else 0.5
    return (u0 + 0.5 * (ox + a) / BITS_M, (oz + b) / BITS_M)


def build_flakes(m, cols, flakes):
    """Each flake: hinged at the spall edge, lifts off at a shallow angle, the free end rolls back (back face out);
    some are torn loose and folded right over. Torn outline: per-row width and offset jitter."""
    nu = 5
    for fl in flakes:
        r = random.Random(fl['seed'] + 3000)
        hx, hz = fl['p']; dx, dz = fl['d']; Wf, L, Phi = fl['w'], fl['l'], fl['curl']
        tx, tz = -dz, dx
        S = 160; ss = np.linspace(0, 1, S)
        lift = fl['lift']; R = r.uniform(0.0018, 0.0028)
        s0 = max(0.15, 1 - (Phi - lift) * R / L)
        for _ in range(40):
            tt = np.clip((ss - s0) / (1 - s0), 0, 1)
            phi = lift + (Phi - lift) * tt ** 1.3
            along = np.concatenate([[0], np.cumsum(np.cos(phi[:-1]) * L / (S - 1))])
            out = np.concatenate([[0], np.cumsum(np.sin(phi[:-1]) * L / (S - 1))])
            if out.max() <= FLAKE_OUT - 0.0009: break
            lift *= 0.85; s0 = min(s0 + 0.02, 0.9)
        if fl['fold']:
            Phi = math.radians(r.uniform(176, 186)); R = r.uniform(0.0012, 0.002)
            s0 = min(0.6, Phi * R / L)
            tt = np.clip(ss / s0, 0, 1)
            phi = Phi * (tt * tt * (3 - 2 * tt))
            along = np.concatenate([[0], np.cumsum(np.cos(phi[:-1]) * L / (S - 1))])
            out = np.concatenate([[0], np.cumsum(np.sin(phi[:-1]) * L / (S - 1))])
            out = np.maximum(out, 0.0006)
        out = np.maximum(out, 0) * min(1.0, (FLAKE_OUT - 0.0009) / max(out.max(), 1e-6))
        ang = np.concatenate([[0], np.cumsum(np.full(S - 1, r.uniform(-0.3, 0.3) / S))])
        cup = r.uniform(0.0003, 0.0012)
        ox, oz = r.uniform(Wf * 0.7, BITS_M - Wf * 0.7), r.uniform(0.002, BITS_M - L - 0.002)
        oxu, ozu = r.uniform(Wf * 0.7, BITS_M - Wf * 0.7), r.uniform(0.002, BITS_M - L - 0.002)
        if fl['fold']: ts = list(np.linspace(0, s0, 8)) + list(np.linspace(s0, 1, 5)[1:])
        else: ts = list(np.linspace(0, s0, 4)[:-1]) + list(np.linspace(s0, 1, 9))
        nt = len(ts)
        wj = [r.uniform(0.55, 1.2) for _ in range(nt)]               # torn edge: rows vary in width ...
        sh = [r.uniform(-0.18, 0.18) for _ in range(nt)]             # ... and shift sideways
        wj[-1] *= r.uniform(0.2, 0.6)                                # ragged, narrowing free end
        for side in (0, 1):
            base = len(m.v); grid = []
            for jt in range(nt):
                t = ts[jt]; si = int(round(t * (S - 1)))
                wt = Wf * (1 - 0.35 * t ** 2) * wj[jt]
                ca, sa = math.cos(ang[si]), math.sin(ang[si])
                ddx, ddz = dx * ca - dz * sa, dx * sa + dz * ca
                for iu in range(nu):
                    u = iu / (nu - 1) - 0.5
                    o = min(out[si] + cup * (2 * u) ** 2 * (0.3 + t) + 0.00025, FLAKE_OUT)
                    al = along[si]
                    if side:
                        o -= 0.00028 * math.cos(phi[si]); al += 0.00028 * math.sin(phi[si])
                    x = hx + ddx * al + tx * (u + sh[jt]) * wt
                    z = hz + ddz * al + tz * (u + sh[jt]) * wt
                    m.v.append((x, Y_FRONT - o, z))
                    cols.append(0.62 + 0.38 * min(1.0, t * 2.5) if side == 0 else 0.66 + 0.16 * t)
                    a, b = u * wt, L * t
                    grid.append(bits_uv('top', ox, oz, a, b) if side == 0 else bits_uv('under', oxu, ozu, a, b))
            for jt in range(nt - 1):
                for iu in range(nu - 1):
                    i0 = jt * nu + iu
                    q = [i0, i0 + 1, i0 + nu + 1, i0 + nu]
                    if side == 1: q = q[::-1]
                    m.f.append(tuple(base + i for i in q)); m.uv.append([grid[i] for i in q])
                    m.mat.append('bits'); m.smooth.append(True)
    return m


def orient_faces(ob, want_neg_y_mask):
    import bmesh
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    flip = [f for f, want in zip(bm.faces, want_neg_y_mask) if want is not None and ((f.normal.y < 0) != want)]
    bmesh.ops.reverse_faces(bm, faces=flip, flip_multires=False)
    bm.to_mesh(me); bm.free(); me.update()


def fix_flakes(ob, start, count):
    """Per flake side: its hinge quad must face -y for the face side, +y for the back; flip that side when not."""
    import bmesh
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    per_side = 11 * 4
    flip = []
    for s in range(count // per_side):
        fs = [bm.faces[start + s * per_side + i] for i in range(per_side)]
        if (fs[0].normal.y < 0) != (s % 2 == 0): flip += fs
    bmesh.ops.reverse_faces(bm, faces=flip)
    bm.to_mesh(me); bm.free(); me.update()


def set_colors(ob, cols):
    me = ob.data
    ca = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    li = [0] * len(me.loops); me.loops.foreach_get('vertex_index', li)
    data = []
    for v in li:
        c = cols[v]; data += [c, c, c, 1.0]
    ca.data.foreach_set('color', data)
    me.color_attributes.active_color = ca


# ---------------------------------------------------------------- previews
def wall_preview(out, samples=48):
    """The exported decal on a plain painted wall (PaintedPlaster012 scan) over a dark burnt doorway (not exported)."""
    import bpy
    from mathutils import Vector
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene
    sc.cycles.samples = samples
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = 900, 900
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('sky'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.6, 0.62, 0.68, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.6
    wc = glob.glob(os.path.join(CC0, 'PaintedPlaster012', '*', '*_Color.jpg'))[0]
    wn = glob.glob(os.path.join(CC0, 'PaintedPlaster012', '*', '*_NormalGL.jpg'))[0]
    wm = bpy.data.materials.new('wall'); wm.use_nodes = True; nt = wm.node_tree; b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(wc)
    mp = nt.nodes.new('ShaderNodeMapping'); tc = nt.nodes.new('ShaderNodeTexCoord')
    mp.inputs['Scale'].default_value = (5 / 1.5, 5 / 1.5, 1)
    nt.links.new(tc.outputs['UV'], mp.inputs['Vector']); nt.links.new(mp.outputs['Vector'], t.inputs['Vector'])
    br = nt.nodes.new('ShaderNodeBrightContrast'); br.inputs['Bright'].default_value = 0.08
    nt.links.new(t.outputs['Color'], br.inputs['Color']); nt.links.new(br.outputs['Color'], b.inputs['Base Color'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(wn); tn.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(mp.outputs['Vector'], tn.inputs['Vector'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = 0.9
    dark = bpy.data.materials.new('dark'); dark.use_nodes = True
    dark.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.012, 0.011, 0.01, 1)
    ymax = max((o.matrix_world @ v.co).y for o in sc.objects if o.type == 'MESH' for v in o.data.vertices)
    yb = ymax + 0.0004                                  # the wall: right behind the decal's back face
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, yb, 0.4), rotation=(math.radians(90), 0, 0))
    o = bpy.context.active_object; o.scale = (5.0, 5.0, 1); o.data.materials.append(wm)
    bpy.ops.object.transform_apply(scale=True)
    # the doorway: a dark recess, 1.0 m wide, its head on the decal's bottom edge
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0.0, yb + 0.25, -1.05))
    d = bpy.context.active_object; d.scale = (1.0, 0.5, 2.1); d.data.materials.append(dark)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0.0, yb - 0.01, -1.05))
    hole = bpy.context.active_object; hole.scale = (1.0, 0.04, 2.1)
    md = o.modifiers.new('cut', 'BOOLEAN'); md.object = hole; md.operation = 'DIFFERENCE'
    hole.hide_render = True
    ld = bpy.data.lights.new('key', 'AREA'); ld.energy = 650; ld.size = 3
    lo = bpy.data.objects.new('key', ld); sc.collection.objects.link(lo)
    lo.location = (-2.6, -4.0, 3.2); lo.rotation_euler = (math.radians(58), 0, math.radians(-33))
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    paths = []
    for tag, loc, tgt, lens in (('wall', (0.35, -5.2, 0.5), (0, 0, 0.75), 35), ('close', (0.22, -1.0, 0.45), (0.05, 0, 0.32), 35),
                                  ('side', (0.75, -0.5, 0.42), (0.0, 0, 0.3), 40)):
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        p = out.replace('.png', '_%s.png' % tag); sc.render.filepath = p
        bpy.ops.render.render(write_still=True); paths.append(p)
    K.log('wall previews', paths)


def review():
    """Side-by-side for the art review: Cycles renders of the exported decal (left), the scans it is built from
    (right), labelled. Writes <PREVIEWS>/review/furn_war_scorch_wall_vs_ref.jpg."""
    from PIL import ImageDraw, ImageFont
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 22)
    except Exception: font = ImageFont.load_default()
    def label(im, text):
        d = ImageDraw.Draw(im); d.rectangle([0, im.height - 32, im.width, im.height], fill=(20, 20, 20))
        d.text((8, im.height - 29), text, fill=(240, 220, 120), font=font); return im
    def fit(p, w, h):
        im = Image.open(p).convert('RGB') if isinstance(p, str) else p
        im = im.copy(); im.thumbnail((w * 4, h * 4))
        s = max(w / im.width, h / im.height); im = im.resize((max(w, int(im.width * s)), max(h, int(im.height * s))), Image.LANCZOS)
        x0 = (im.width - w) // 2; y0 = (im.height - h) // 2
        return im.crop((x0, y0, x0 + w, y0 + h))
    def tm(v):
        v = v / np.percentile(v, 98)
        return Image.fromarray((np.clip(v, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))
    def asset(a, kind):
        pats = {'diff': '*_diff_2k.jpg', 'Color': '*_Color.jpg', 'Opacity': '*_Opacity.jpg'}
        return sorted(glob.glob(os.path.join(CC0, a, '*', pats[kind])), key=lambda p: ('2K' not in p and '2k' not in p, p))[0]
    W_, H_ = 2400, 1360
    sheet = Image.new('RGB', (W_, H_), (24, 24, 24))
    pv = K.PREVIEWS
    sheet.paste(label(fit(os.path.join(pv, NAME + '_wall.png'), 900, 900), 'furn_war_scorch_wall (Cycles, exported glb) over a doorway'), (0, 0))
    sheet.paste(label(fit(os.path.join(pv, NAME + '_close.png'), 450, 450), 'close: peeled + blistered core'), (0, 905))
    sheet.paste(label(fit(os.path.join(pv, NAME + '_side.png'), 445, 450), 'grazing: curled paint flakes'), (455, 905))
    x0 = 910; cw, ch = 370, 330
    tiles = [
        (tm(hdr_view(4.0, 8.0, 34.0)), 'burnt_warehouse HDRI: plume outline'),
        (tm(hdr_view(66.0, -6.0, 26.0)), 'burnt_warehouse: blistered sooted wall'),
        (tm(hdr_view(-2.0, 12.0, 30.0)), 'burnt_warehouse: soot on plaster'),
        (asset('Leaking004', 'Opacity'), 'Leaking004 (tongues, flipped)'),
        (asset('Leaking008', 'Color'), 'Leaking008 (rising tongues)'),
        (asset('Leaking001', 'Opacity'), 'Leaking001 (flank streaks)'),
        (asset('burned_ground_01', 'diff'), 'burned_ground_01 (char grain)'),
        (asset('worn_plaster_wall', 'diff'), 'worn_plaster_wall (peeled patches)'),
        (asset('peeling_painted_wall', 'diff'), 'peeling_painted_wall (crazing)'),
        (asset('worn_cracked_plaster', 'diff'), 'worn_cracked_plaster (blisters)'),
        (asset('painted_plaster_wall', 'diff'), 'painted_plaster_wall (plaster grain)'),
        (asset('PaintedPlaster006', 'Color'), 'PaintedPlaster006 (flake backs)'),
    ]
    for i, (im, t_) in enumerate(tiles):
        r, c = divmod(i, 4)
        sheet.paste(label(fit(im, cw, ch), t_), (x0 + c * (cw + 3), r * (ch + 3)))
    tex = Image.open(os.path.join(TEX, 'scorch.png'))
    bg = Image.new('RGBA', tex.size, (198, 192, 178, 255)); bg.alpha_composite(tex)
    sheet.paste(label(fit(bg.convert('RGB'), 1491, 1360 - 3 * (ch + 3) - 2), 'albedo + alpha cut (0.45) over a flat pale wall'), (x0, 3 * (ch + 3)))
    out = os.path.join(K.PREVIEWS, 'review', NAME + '_vs_ref.jpg')
    os.makedirs(os.path.dirname(out), exist_ok=True)
    sheet.save(out, quality=90)
    K.log('review', out)


def main():
    os.makedirs(TEX, exist_ok=True); os.makedirs('/tmp/sw', exist_ok=True)
    if os.environ.get('HQ_PREVIEW_ONLY'):
        wall_preview(os.path.join(K.PREVIEWS, NAME + '.png'))
        review()
        return
    if os.environ.get('HQ_REVIEW_ONLY'):
        review()
        return
    alpha, peel, peel_d, heat = make_decal()
    make_bits()
    flat_check(os.path.join(TEX, 'scorch.png'), '/tmp/sw/flat_check.jpg')
    if os.environ.get('HQ_TEX_ONLY'): return
    flakes = pick_flakes(peel, peel_d, heat)
    K.start()
    K.material('scorch', alb=os.path.join(TEX, 'scorch.png'), nrm=os.path.join(TEX, 'scorch_n.jpg'), rough=0.92, cutout=True)
    K.material('bits', alb=os.path.join(TEX, 'bits.jpg'), nrm=os.path.join(TEX, 'bits_n.jpg'), rough=0.88)
    m, cols = build_panel(alpha)
    npanel = len(m.f)
    build_flakes(m, cols, flakes)
    nflake = len(m.f) - npanel
    want = [m.v[m.f[i][0]][1] < -0.001 if i < npanel else None for i in range(len(m.f))]
    ob = m.build('scorch')
    orient_faces(ob, want)
    fix_flakes(ob, npanel, nflake)
    set_colors(ob, cols)
    K.finish(NAME, [ob])


if __name__ == '__main__':
    main()
