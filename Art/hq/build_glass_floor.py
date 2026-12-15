# furn_war_glass_floor (round 2b): window glass blown in onto the floor under a blown-out steel window (window side at
# +y, the fan spreading toward -y). Two 4 mm float-glass panes are fractured the way annealed glass breaks (radial
# cracks from the loaded point, stepped concentric cracks, branching, slightly wavy edges); the pieces are thrown into a
# fan: big ones drop near the wall, small ones fly further, some broke again on landing and lie together with hairline
# gaps, others shattered into a spray of chips and little cubes. A torn length of the old painted steel sash (Z-section
# with its welded corner, the far end bent up and ripped) lies on the glass with shards still stuck in its linseed
# putty; loose daggers lean against it and against each other. The engine has no transparency, so the glass reads by
# its edges (pale aqua green, bright rims baked in), a light film of scanned dust, and a baked reflection of a real
# steel-framed window (HDRI) over a dim grey-green body. A thin alpha-cut dust/grit decal from scans gathers along it.
# Scans (CC0 via /home/claude/cc0/cc0.py): abandoned_tiled_room (HDRI: the window reflected in the glass and the edge
# light), sand_01 (dust film), green_metal_rust + rust_coarse_01 (painted steel and its rust), Plaster001 (putty,
# plaster crumbs), dirt_floor + concrete_debris (floor decal).
# Run: /home/claude/bvenv/bin/python Art/hq/build_glass_floor.py           (build)
#      /home/claude/bvenv/bin/python Art/hq/build_glass_floor.py review    (renders + side-by-side, separate run)
import os, sys, math, random, subprocess
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import bpy
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from mathutils import Vector, Matrix

NAME = 'furn_war_glass_floor'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'glass_floor')
CC0 = '/home/claude/cc0'
A = os.path.join(CC0, 'assets')
W, D = 2.0, 1.5
WIN_Y = D / 2
DECAL_Z = 0.001                       # the grit decal floats 1 mm up (no z-fight with the floor it lies on)
rng = random.Random(5309)

SCANS = {'abandoned_tiled_room': ('2k', 'abandoned_tiled_room/abandoned_tiled_room_2k.hdr'),
         'sand_01': ('1k', 'sand_01/1k/sand_01_diff_1k.jpg'),
         'green_metal_rust': ('1k', 'green_metal_rust/1k/green_metal_rust_diff_1k.jpg'),
         'rust_coarse_01': ('1k', 'rust_coarse_01/1k/rust_coarse_01_diff_1k.jpg'),
         'Plaster001': ('1k', 'Plaster001/1K-JPG/Plaster001_1K-JPG_Color.jpg'),
         'dirt_floor': ('2k', 'dirt_floor/2k/dirt_floor_diff_2k.jpg'),
         'concrete_debris': ('2k', 'concrete_debris/2k/concrete_debris_diff_2k.jpg')}


def scan(rel):
    return os.path.join(A, rel)


def ensure_scans():
    for a, (res, f) in SCANS.items():
        for attempt in range(3):
            if os.path.exists(scan(f)): break
            subprocess.run(['python3', os.path.join(CC0, 'cc0.py'), 'get', a, res])


def load(rel, size=None):
    im = Image.open(scan(rel)).convert('RGB')
    if size: im = im.resize(size, Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0


def save_jpg(a, p, q=90):
    Image.fromarray(np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)).save(p, quality=q)


def blur(a, r):
    """Gaussian blur of a float array (2D or HxWxC) through PIL (8-bit is plenty for masks)."""
    if a.ndim == 2:
        im = Image.fromarray(np.clip(a * 255, 0, 255).astype(np.uint8))
        return np.asarray(im.filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255.0
    return np.stack([blur(a[..., c], r) for c in range(a.shape[2])], -1)


def mask_noise(shape, scale, seed):
    """Smooth periodic noise in 0..1, used only as a MASK (where dust settles, where paint chipped), never visible."""
    r = np.random.default_rng(seed)
    h, w = shape
    wn = r.standard_normal((h, w))
    fy = np.fft.fftfreq(h)[:, None]; fx = np.fft.fftfreq(w)[None, :]
    k = np.exp(-(fx ** 2 + fy ** 2) * scale ** 2 * 2.0)
    o = np.real(np.fft.ifft2(np.fft.fft2(wn) * k)); o -= o.min(); o /= max(o.max(), 1e-9)
    return o.astype(np.float32)


def read_hdr(rel):
    im = bpy.data.images.load(scan(rel))
    w, h = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1, :, :3]
    bpy.data.images.remove(im)
    return a


def sample_eq(hdr, az, el):
    """Bilinear sample of an equirect image at azimuth / elevation (radians) arrays."""
    h, w, _ = hdr.shape
    x = (az / (2 * math.pi) + 0.5) * w - 0.5
    y = (0.5 - el / math.pi) * h - 0.5
    x0 = np.floor(x).astype(int); y0 = np.clip(np.floor(y).astype(int), 0, h - 2)
    fx = (x - np.floor(x))[..., None]; fy = np.clip(y - y0, 0, 1)[..., None]
    x0 %= w; x1 = (x0 + 1) % w
    return ((hdr[y0, x0] * (1 - fx) + hdr[y0, x1] * fx) * (1 - fy) + (hdr[y0 + 1, x0] * (1 - fx) + hdr[y0 + 1, x1] * fx) * fy)


def tile_sample(img, u_m, v_m, metres):
    """Sample a (tileable) scan at metric coordinates, one tile = metres."""
    h, w = img.shape[:2]
    return img[(v_m / metres * h).astype(int) % h, (u_m / metres * w).astype(int) % w]


# The reflection plate of the glass texture: u spans AZ_SPAN of the room around AZ0 (the HDRI's steel window), v spans
# EL_SPAN up from EL0. Azimuth 0 = world +y (the window wall, behind the glass as the player sees it).
AZ0, AZ_SPAN = math.radians(35), math.radians(105)
EL0, EL_SPAN = math.radians(-14), math.radians(78)

# ---------------------------------------------------------------- steel sash section (local y across, z = glass normal)
# A hot-rolled Z-section like the 1970s steel windows: leg A under the glass edge (the rebate the glass beds on), leg B
# the rebate side the putty is pressed against, leg C the outer lip. Listed clockwise seen from +x (outward quads).
PROF = [(-0.008, -0.004), (-0.008, 0.018), (-0.026, 0.018), (-0.026, 0.022), (-0.004, 0.022), (-0.004, 0.0),
        (0.014, 0.0), (0.014, -0.004)]
L_MAIN, L_STUB, X_KINK = 0.80, 0.21, 0.60
GLASS_Z0, GLASS_T = 0.0009, 0.0040


def prof_per(prof):
    per = [0.0]
    for k in range(1, len(prof) + 1): per.append(per[-1] + math.dist(prof[k - 1], prof[k % len(prof)]))
    return per


PER = prof_per(PROF)
PERIM = PER[-1]


def make_material_textures():
    os.makedirs(TEX, exist_ok=True)
    hdr = read_hdr(SCANS['abandoned_tiled_room'][1])
    sand = load(SCANS['sand_01'][1])
    dirt = load(SCANS['dirt_floor'][1], (1024, 1024))
    # ---- glass top: a dim grey-green body (the floor seen through 4 mm of green float glass) with the room and its
    # bright steel-framed window reflected in it, under a light film of real dust (sand_01) and dirt grains
    N = 2048
    v, u = np.mgrid[0:N, 0:N].astype(np.float32) / N
    az = AZ0 + (u - 0.5) * AZ_SPAN
    el = EL0 + (1 - v) * EL_SPAN                       # image top = high in the room
    refl = sample_eq(hdr, az, el)
    refl = 1.0 - np.exp(-blur(refl, 2.5) * 0.18)      # room dark, window bright; a little softened by the dust
    lum = refl.mean(-1, keepdims=True)
    refl = lum + (refl - lum) * 0.3                    # the HDRI's warm cast mostly removed
    # the body: the grey floor grit (concrete_debris scan) seen through 4 mm of green float glass, darkened
    cdb = load(SCANS['concrete_debris'][1], (1024, 1024)).mean(-1)
    thr = tile_sample(cdb[..., None], u * 1.0 + 0.2, v * 1.0 + 0.6, 0.7)
    body = (0.55 * thr + 0.22) * np.array([0.40, 0.48, 0.44], np.float32)
    col = body * (1 - 0.45 * lum) + refl * np.array([0.40, 0.45, 0.43], np.float32)
    sl = tile_sample(sand, u * 1.0, v * 1.0, 0.55).mean(-1)          # dust: 1 uv = 1 m, sand tile 0.55 m
    dl = tile_sample(dirt, u, v, 0.8).mean(-1)
    spk = np.clip((dl - blur(dl, 2)) * 6.0, 0, 1)
    # where the film of dust lies thicker: the real dust pattern of the dirt_floor scan's roughness, smoothed
    drf = np.asarray(Image.open(scan('dirt_floor/2k/dirt_floor_rough_2k.jpg')).convert('L').resize((1024, 1024))).astype(np.float32) / 255
    film = blur(tile_sample(drf[..., None], u * 1.0 + 0.3, v * 1.0 + 0.1, 0.9)[..., 0], 6)
    film = np.clip((film - np.quantile(film, 0.25)) / (np.quantile(film, 0.95) - np.quantile(film, 0.25)), 0, 1)
    amt = np.clip(0.12 + 0.36 * film + 0.50 * spk * (0.5 + film), 0, 0.75)
    dustc = (0.48 * sl[..., None] + 0.24) * np.array([1.0, 0.98, 0.94], np.float32)
    col = col * (1 - amt[..., None]) + dustc * amt[..., None]
    save_jpg(np.clip(col, 0.05, 0.74), os.path.join(TEX, 'glass.jpg'))
    # ---- edge strip (u along the perimeter, tiling; v 0.05-0.55 the 4 mm side, 0.55-0.95 the bright rim): the aqua
    # green of float glass seen through its thickness, light and dark along it from a ring of the same room
    M, H = 1024, 128
    vv, uu = np.mgrid[0:H, 0:M].astype(np.float32)
    vtex = 1 - (vv + 0.5) / H
    ring = sample_eq(hdr, (uu / M - 0.5) * 2 * math.pi, np.radians(5 + 30 * vtex)).mean(-1)
    ring = 1.0 - np.exp(-ring * 0.5)
    b = np.clip((ring - np.quantile(ring, 0.1)) / (np.quantile(ring, 0.97) - np.quantile(ring, 0.1) + 1e-6), 0, 1)
    side = np.clip((vtex - 0.05) / 0.5, 0, 1)[..., None]
    rim = np.clip((vtex - 0.55) / 0.4, 0, 1)[..., None]
    dark = np.array([0.16, 0.27, 0.23], np.float32); mid = np.array([0.36, 0.53, 0.46], np.float32)
    hi = np.array([0.84, 0.91, 0.87], np.float32)
    ecol = dark * (1 - side) + mid * side
    ecol = ecol * (1 - rim) + hi * rim
    ecol = ecol * (0.55 + 0.6 * b[..., None])
    sl2 = tile_sample(sand, uu / M * 0.4, vv / H * 0.05, 0.55).mean(-1)[..., None]
    ecol = ecol * 0.88 + 0.12 * (0.5 * sl2 + 0.25)
    save_jpg(np.clip(ecol, 0.10, 0.95), os.path.join(TEX, 'edge.jpg'))
    # ---- painted steel: u = metres along the member (1 m), v top half the main member's section perimeter, bottom
    # half the corner stub's. Faded green paint (scan) chipped to rust (scan) along the arrises, at the weld and the
    # torn end; dust (scan) on the faces that look up.
    gm = load(SCANS['green_metal_rust'][1]); rs = load(SCANS['rust_coarse_01'][1])
    gmn = np.asarray(Image.open(scan('green_metal_rust/1k/green_metal_rust_nor_gl_1k.jpg')).convert('RGB')).astype(np.float32) / 255
    rsn = np.asarray(Image.open(scan('rust_coarse_01/1k/rust_coarse_01_nor_gl_1k.jpg')).convert('RGB')).astype(np.float32) / 255
    SW, SH = 2048, 1024
    vv, uu = np.mgrid[0:SH, 0:SW].astype(np.float32)
    um = (uu + 0.5) / SW                                # metres along
    vt = 1 - (vv + 0.5) / SH                            # texture v (0 = bottom of image)
    stub = vt < 0.5
    pm = np.where(stub, vt / 0.5, (vt - 0.5) / 0.5) * PERIM      # metres around the section
    paint = tile_sample(gm, um + stub * 0.37, pm + stub * 0.21, 0.5)
    pl = paint.mean(-1, keepdims=True)
    paint = (pl + (paint - pl) * 0.62) * 0.92 + 0.07           # sun-faded, chalky
    rust = tile_sample(rs, um * 1.3 + 0.1, pm * 1.3, 0.5) * 0.92
    corner = np.zeros_like(pm)
    for k in range(len(PROF)):
        d = np.abs(pm - PER[k]); d = np.minimum(d, PERIM - d)
        corner = np.maximum(corner, np.exp(-(d / 0.0018) ** 2))
    Lc = np.where(stub, L_STUB, L_MAIN)
    ends = np.maximum(np.exp(-np.minimum(um, 1 - um) / 0.03), np.exp(-np.abs(um - Lc) / 0.045))
    mn = mask_noise((SH, SW), 9, 21); mb = mask_noise((SH, SW), 40, 22)
    rm = np.clip((0.55 * corner * np.clip((mb - 0.45) * 4, 0, 1) + 0.75 * ends + 0.30 * mb - 0.62 + 0.6 * (mn - 0.5)) * 3.5, 0, 1)
    scol = paint * (1 - rm[..., None]) + rust * rm[..., None]
    up = np.zeros_like(pm)                               # faces whose outward normal has +z (toward the room ceiling)
    for k in range(len(PROF)):
        (y0, z0), (y1, z1) = PROF[k], PROF[(k + 1) % len(PROF)]
        ln = math.hypot(y1 - y0, z1 - z0); nz = (y1 - y0) / ln      # clockwise list: outward = (-dz, dy)
        if nz > 0.5: up = np.where((pm >= PER[k]) & (pm < PER[k + 1]), 1.0, up)
    dmask = np.clip(up * (0.08 + 0.45 * np.clip((mn - 0.4) * 2, 0, 1)) + 0.04, 0, 0.6)[..., None]
    sd = tile_sample(sand, um, pm, 0.55).mean(-1)[..., None]
    scol = scol * (1 - dmask) + (0.5 * sd + 0.22) * dmask
    save_jpg(np.clip(scol, 0.04, 0.85), os.path.join(TEX, 'steel.jpg'))
    sn = tile_sample(gmn, um + stub * 0.37, pm + stub * 0.21, 0.5) * (1 - rm[..., None]) + \
        tile_sample(rsn, um * 1.3 + 0.1, pm * 1.3, 0.5) * rm[..., None]
    save_jpg(sn, os.path.join(TEX, 'steel_n.jpg'))
    # ---- plaster crumbs: the scan (dusted down a touch); linseed putty: the same scan in old putty's beige-grey
    pl = load(SCANS['Plaster001'][1])
    pll = pl.mean(-1, keepdims=True)
    save_jpg(np.clip(pl * 0.86, 0, 0.86), os.path.join(TEX, 'plaster.jpg'))
    putty = (pll - pll.mean()) * 2.0 + np.array([0.60, 0.57, 0.49], np.float32)
    save_jpg(np.clip(putty, 0.1, 0.8), os.path.join(TEX, 'putty.jpg'))
    Image.open(scan('Plaster001/1K-JPG/Plaster001_1K-JPG_NormalGL.jpg')).save(os.path.join(TEX, 'plaster_n.jpg'), quality=90)
    K.log('material textures written')


# ---------------------------------------------------------------- fracture (pane coordinates: x across, z up, metres)
class Warp:
    """A smooth displacement field: every crack curves and wanders the same way for both pieces it separates."""
    def __init__(self, r, waves):
        self.w = []
        for amp, lam, n in waves:
            for _ in range(n):
                a = r.uniform(0, 2 * math.pi); k = 2 * math.pi / (lam * r.uniform(0.7, 1.4))
                self.w.append((amp * r.uniform(0.5, 1.0), k * math.cos(a), k * math.sin(a), r.uniform(0, 6.3), r.uniform(0, 6.3)))

    def __call__(self, x, y):
        dx = dy = 0.0
        for amp, kx, ky, p1, p2 in self.w:
            s = kx * x + ky * y
            dx += amp * math.sin(s + p1); dy += amp * math.sin(s + p2)
        return x + dx, y + dy


def clip_rect(poly, x0, x1, y0, y1):
    def lerp(p, q, t): return (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t)
    for ax, val, lo in ((0, x0, False), (0, x1, True), (1, y0, False), (1, y1, True)):
        if not poly: return []
        def ins(p): return p[ax] <= val if lo else p[ax] >= val
        out = []
        for i in range(len(poly)):
            p, q = poly[i - 1], poly[i]
            ip, iq = ins(p), ins(q)
            if iq:
                if not ip: out.append(lerp(p, q, (val - p[ax]) / ((q[ax] - p[ax]) or 1e-12)))
                out.append(q)
            elif ip: out.append(lerp(p, q, (val - p[ax]) / ((q[ax] - p[ax]) or 1e-12)))
        poly = out
    return poly


def area(p):
    return 0.5 * sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in range(len(p)))


def centroid(p):
    a = area(p)
    if abs(a) < 1e-12: return (sum(q[0] for q in p) / len(p), sum(q[1] for q in p) / len(p))
    cx = cy = 0.0
    for i in range(len(p)):
        x0, y0 = p[i - 1]; x1, y1 = p[i]; c = x0 * y1 - x1 * y0
        cx += (x0 + x1) * c; cy += (y0 + y1) * c
    return (cx / (6 * a), cy / (6 * a))


def dedupe(p, eps=0.0008):
    out = []
    for q in p:
        if not out or math.dist(out[-1], q) > eps: out.append(q)
    while len(out) > 3 and math.dist(out[0], out[-1]) <= eps: out.pop()
    return out


def split_radial(cell, tm):
    thA, thB, iA, iB, oA, oB = cell
    f = (tm - thA) / (thB - thA)
    im, om = iA + (iB - iA) * f, oA + (oB - oA) * f
    return [(thA, tm, iA, im, oA, om), (tm, thB, im, iB, om, oB)]


def split_ring(cell, fa, fb):
    thA, thB, iA, iB, oA, oB = cell
    mA, mB = iA + (oA - iA) * fa, iB + (oB - iB) * fb
    return [(thA, thB, iA, iB, mA, mB), (thA, thB, mA, mB, oA, oB)]


def cell_size(q):
    return (q[1] - q[0]) * (q[4] + q[5] - q[2] - q[3]) * (q[2] + q[3] + q[4] + q[5])


def fracture_pane(PW, PH, c, seed):
    """Radial + stepped concentric fracture. A cell is (thA, thB, inA, inB, outA, outB): between two radial cracks at
    angles thA..thB and two concentric crack segments whose radii run linearly from the A side to the B side."""
    r = random.Random(seed)
    bendk = [(r.uniform(-0.06, 0.06), r.uniform(3, 9), r.choice((-3, -2, 2, 3)), r.uniform(0, 6.3)) for _ in range(3)]
    warp = Warp(r, ((0.006, 0.12, 4), (0.0025, 0.045, 4), (0.0007, 0.02, 3)))
    Rmax = max(math.hypot(c[0] - x, c[1] - y) for x in (0, PW) for y in (0, PH)) + 0.02
    ths, t = [], r.uniform(0, 2 * math.pi)
    t0 = t
    while t < t0 + 2 * math.pi - math.radians(9):
        ths.append(t); t += math.radians(r.choice((r.uniform(7, 16), r.uniform(14, 30), r.uniform(25, 42))))
    ths.append(t0 + 2 * math.pi)
    cells = []
    for i in range(len(ths) - 1):
        thA, thB = ths[i], ths[i + 1]
        ra = rb = r.uniform(0.008, 0.02)
        rings = [(ra, rb)]
        while min(ra, rb) < Rmax:
            g = r.uniform(1.28, 1.95) if min(ra, rb) < 0.25 else r.uniform(1.35, 2.4)
            base = min(ra, rb) * g
            ra = max(ra + 0.004, base * r.uniform(0.82, 1.18)); rb = max(rb + 0.004, base * r.uniform(0.82, 1.18))
            rings.append((ra, rb))
        width = thB - thA
        branch = (width > math.radians(20) and r.random() < 0.7)
        kb = r.randint(1, max(1, len(rings) - 2)); tm = thA + width * r.uniform(0.35, 0.65)
        for k in range(len(rings) - 1):
            (iA, iB), (oA, oB) = rings[k], rings[k + 1]
            cell = (thA, thB, iA, iB, oA, oB)
            cells += split_radial(cell, tm) if (branch and k >= kb) else [cell]

    def P(th, rr):
        b = sum(a * math.sin(f * rr + g * th + ph) for a, f, g, ph in bendk) * min(rr / 0.25, 1.0)
        return warp(c[0] + rr * math.cos(th + b), c[1] + rr * math.sin(th + b))

    def outline(cell):
        thA, thB, iA, iB, oA, oB = cell
        def rin(th): return iA + (iB - iA) * (th - thA) / (thB - thA)
        def rout(th): return oA + (oB - oA) * (th - thA) / (thB - thA)
        pts = []
        n = max(2, int(0.5 * (iA + iB) * (thB - thA) / 0.011) + 1)
        pts += [P(thA + (thB - thA) * j / n, rin(thA + (thB - thA) * j / n)) for j in range(n)]
        n = max(1, int((oB - iB) / 0.011) + 1)
        pts += [P(thB, iB + (oB - iB) * j / n) for j in range(n)]
        n = max(2, int(0.5 * (oA + oB) * (thB - thA) / 0.011) + 1)
        pts += [P(thB - (thB - thA) * j / n, rout(thB - (thB - thA) * j / n)) for j in range(n)]
        n = max(1, int((oA - iA) / 0.011) + 1)
        pts += [P(thA, oA - (oA - iA) * j / n) for j in range(n)]
        return pts

    pieces = []
    def emit(cell, group, kind):
        p = dedupe(clip_rect(outline(cell), 0, PW, 0, PH))
        if len(p) < 3: return
        a = area(p)
        if a < 0: p = p[::-1]; a = -a
        if a < 2e-6: return
        edge = any(q[0] <= 1e-6 or q[0] >= PW - 1e-6 or q[1] <= 1e-6 or q[1] >= PH - 1e-6 for q in p)
        pieces.append(dict(poly=p, area=a, group=group, kind=kind, border=edge))

    gid = 0
    for cell in cells:
        thA, thB, iA, iB, oA, oB = cell
        est = 0.5 * (((oA + oB) / 2) ** 2 - ((iA + iB) / 2) ** 2) * (thB - thA)
        gid += 1
        roll = r.random()
        if est > 0.004 and roll < 0.55:
            parts = [cell]                                # broke again on landing: parts that stay together
            for _ in range(r.randint(1, 3)):
                parts.sort(key=lambda q: -cell_size(q))
                big = parts.pop(0)
                parts += split_radial(big, big[0] + (big[1] - big[0]) * r.uniform(0.3, 0.7)) if r.random() < 0.5 \
                    else split_ring(big, r.uniform(0.3, 0.7), r.uniform(0.3, 0.7))
            for q in parts: emit(q, gid, 'group')
        elif 0.0006 < est < 0.012 and roll > 0.80:
            parts = [cell]                                # shattered on landing: a spray of small bits
            for _ in range(r.randint(3, 8)):
                parts.sort(key=lambda q: -cell_size(q))
                big = parts.pop(0)
                parts += split_radial(big, big[0] + (big[1] - big[0]) * r.uniform(0.25, 0.75)) if r.random() < 0.5 \
                    else split_ring(big, r.uniform(0.2, 0.8), r.uniform(0.2, 0.8))
            for q in parts: emit(q, gid, 'spray')
        else:
            emit(cell, gid, 'single')
    return pieces


# ---------------------------------------------------------------- the floor: height map of what is already there
CELL = 0.0025
GX, GY = int(round(W / CELL)), int(round(D / CELL))
hmap = np.zeros((GY, GX), np.float32)            # row = y index from -D/2, col = x from -W/2
_hr = np.random.default_rng(77)
_g = _hr.random((GY, GX)) < 0.012                 # sand grains under the glass: 0.3-1 mm
hmap[_g] = _hr.uniform(0.0003, 0.001, _g.sum())


def footprint(pts):
    """Cells under a polygon (world xy): (j0, i0, mask)."""
    xs = [(p[0] + W / 2) / CELL for p in pts]; ys = [(p[1] + D / 2) / CELL for p in pts]
    i0, i1 = max(0, int(min(xs)) - 1), min(GX, int(max(xs)) + 2)
    j0, j1 = max(0, int(min(ys)) - 1), min(GY, int(max(ys)) + 2)
    if i1 <= i0 or j1 <= j0: return None
    im = Image.new('L', (i1 - i0, j1 - j0), 0)
    ImageDraw.Draw(im).polygon([(x - i0, y - j0) for x, y in zip(xs, ys)], fill=1, outline=1)
    m = np.asarray(im).astype(bool)
    return (j0, i0, m) if m.any() else None


def fp_xyh(fp):
    j0, i0, m = fp
    jj, ii = np.nonzero(m)
    return (i0 + ii + 0.5) * CELL - W / 2, (j0 + jj + 0.5) * CELL - D / 2, hmap[j0 + jj, i0 + ii], (j0 + jj, i0 + ii)


_SL = np.linspace(-1, 1, 13)


def rest_plane(pts, max_slope=0.40):
    """The lowest plane z = a x + b y + c the piece can rest on over what's under it (grid search over slopes)."""
    fp = footprint(pts)
    if fp is None: return None
    x, y, h, _ = fp_xyh(fp)
    if len(h) > 1500:
        s = np.random.default_rng(len(h)).choice(len(h), 1500, replace=False); x, y, h = x[s], y[s], h[s]
    mx, my = x.mean(), y.mean(); xc, yc = x - mx, y - my
    best = (1e9, 0.0, 0.0)
    for span in (max_slope, max_slope / 6, max_slope / 36):
        a0, b0 = best[1], best[2]
        for a in a0 + _SL * span:
            bs = b0 + _SL * span
            cm = ((h - a * xc)[None, :] - bs[:, None] * yc[None, :]).max(1)
            k = int(np.argmin(cm))
            if cm[k] < best[0] - 1e-9: best = (float(cm[k]), float(a), float(bs[k]))
    c, a, b = best
    return a, b, c - a * mx - b * my, fp


def lowest_c(fp, a, b):
    x, y, h, _ = fp_xyh(fp)
    return float((h - a * x - b * y).max())


def stamp(fp, a, b, c, top):
    x, y, h, (jj, ii) = fp_xyh(fp)
    hmap[jj, ii] = np.maximum(h, a * x + b * y + c + top)


def inside(pts, m=0.012):
    return all(-W / 2 + m < p[0] < W / 2 - m and -D / 2 + m < p[1] < D / 2 - m for p in pts)


# ---------------------------------------------------------------- mesh accumulation
MATS = ['glass', 'edge', 'putty', 'plaster', 'steel', 'dust']
V, F, FUV, FM, FS, FC = [], [], [], [], [], []


def addv(p):
    V.append(tuple(p)); return len(V) - 1


def addf(idx, uvs, mat, smooth, col):
    F.append(tuple(idx)); FUV.append(list(uvs)); FM.append(MATS.index(mat)); FS.append(smooth)
    FC.append(list(col) if isinstance(col, (list, tuple)) else [col] * len(idx))


def plane_frame(a, b, c):
    n = Vector((-a, -b, 1.0)).normalized()
    def at(x, y, h): return Vector((x, y, a * x + b * y + c)) + n * h
    return n, at


def ccw(p):
    return p if area(p) > 0 else p[::-1]


def emit_glass(pts, uvpts, a, b, c, t, shade, chamfer=True, bottom=False, uvoff=(0, 0), rim=1.0, glint=False, vrow=(0.05, 0.55, 0.95)):
    """A glass piece on its rest plane: flat top (glass), a smooth side strip rising to a ~1 mm chamfer (edge)."""
    n, at = plane_frame(a, b, c)
    N = len(pts)
    cx = sum(p[0] for p in pts) / N; cy = sum(p[1] for p in pts) / N
    ins = []                                         # inward offset along the bisector, its width wandering
    ph = rng.uniform(0, 6.3); fr = rng.randint(2, 6)
    for i in range(N):
        p0, p1, p2 = pts[i - 1], pts[i], pts[(i + 1) % N]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1 = math.hypot(*e1) or 1e-9; l2 = math.hypot(*e2) or 1e-9
        n1 = (-e1[1] / l1, e1[0] / l1); n2 = (-e2[1] / l2, e2[0] / l2)
        bx, by = n1[0] + n2[0], n1[1] + n2[1]; bl = math.hypot(bx, by) or 1e-9
        cosh = max(0.45, (bx * n1[0] + by * n1[1]) / bl)
        d = (0.0018 * (0.5 + 0.5 * math.sin(fr * i / N * 2 * math.pi + ph)) + 0.0014) * rim if chamfer else 0.0
        d = min(d, 0.22 * math.hypot(p1[0] - cx, p1[1] - cy))
        ins.append((p1[0] + bx / bl * d / cosh, p1[1] + by / bl * d / cosh, d))
    rows = []
    for k in range(3):
        row = []
        for i in range(N + 1):
            j = i % N
            if k == 0: q = at(pts[j][0], pts[j][1], 0.0)
            elif k == 1: q = at(pts[j][0], pts[j][1], t - min(0.0011, ins[j][2] * 0.45))
            else: q = at(ins[j][0], ins[j][1], t)
            row.append(addv(q))
        rows.append(row)
    per = [0.0]
    for i in range(1, N + 1): per.append(per[-1] + math.dist(pts[i - 1], pts[i % N]))
    u0 = rng.random()
    for k in range(2):
        for i in range(N):
            us = (u0 + per[i] * 7.5, u0 + per[i + 1] * 7.5)
            addf([rows[k][i], rows[k][i + 1], rows[k + 1][i + 1], rows[k + 1][i]],
                 [(us[0], vrow[k]), (us[1], vrow[k]), (us[1], vrow[k + 1]), (us[0], vrow[k + 1])], 'edge', True, shade)
    top = [addv(at(q[0], q[1], t)) for q in ins]
    if glint:                                        # a chip: its top shows the bright rim band of the edge strip
        gu, gv = rng.random(), rng.uniform(0.62, 0.9)
        addf(top, [(gu + (p[0] - cx) * 3, gv + (p[1] - cy) * 3) for p in ins], 'edge', False, shade)
        return n
    uv = [(uvpts[i][0] + uvoff[0], uvpts[i][1] + uvoff[1]) for i in range(N)]
    addf(top, uv, 'glass', False, shade)
    if bottom:
        bot = [addv(at(p[0], p[1], 0.0)) for p in pts]
        addf(bot[::-1], uv[::-1], 'glass', False, shade * 0.8)
    return n


CAM = Vector((0.0, -3.0, 1.7))


def reflect_uv(n, ctr, ext):
    """Where in glass.jpg (laid out as the room seen in the glass) the camera sees this piece's reflection."""
    v = (Vector((ctr[0], ctr[1], 0.0)) - CAM).normalized()
    rr = v - 2 * v.dot(n) * n
    az = math.atan2(rr.x, rr.y); el = math.asin(max(-1, min(1, rr.z)))
    u = 0.5 + az / AZ_SPAN
    vv = 1 - (el - EL0) / EL_SPAN
    m = min(0.45, ext * 0.5 + 0.02)
    return min(max(u, m), 1 - m), min(max(vv, m), 1 - m)


# ---------------------------------------------------------------- debris: plaster / putty crumbs, putty strips, bead
_ico_cache = {}


def icosphere(sub):
    if sub in _ico_cache: return _ico_cache[sub]
    import bmesh
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    vs = [tuple(v.co) for v in bm.verts]; fs = [tuple(v.index for v in f.verts) for f in bm.faces]
    bm.free(); _ico_cache[sub] = (vs, fs)
    return vs, fs


def convex_hull(pts):
    pts = sorted(set((round(p[0], 6), round(p[1], 6)) for p in pts))
    if len(pts) < 3: return pts
    def cr(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for q in pts:
        while len(lo) >= 2 and cr(lo[-2], lo[-1], q) <= 0: lo.pop()
        lo.append(q)
    for q in reversed(pts):
        while len(up) >= 2 and cr(up[-2], up[-1], q) <= 0: up.pop()
        up.append(q)
    return lo[:-1] + up[:-1]


def lump(cx, cy, size, mat, r):
    """A crumb of plaster or putty: a lumpy, flattened, unique blob resting on what's under it."""
    vs, fs = icosphere(1 if size < 0.012 else 2)
    sq = r.uniform(0.45, 0.8); ax = r.uniform(0.75, 1.3); rz = r.uniform(0, 6.3)
    k = [(r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(0, 6.3)) for _ in range(4)]
    pts = []
    for (x, y, z) in vs:
        d = 1 + sum(0.18 * math.sin(3.1 * (a * x + b * y + cc * z) + ph) for a, b, cc, ph in k) + r.uniform(-0.06, 0.06)
        px, py, pz = x * d * size * 0.5 * ax, y * d * size * 0.5 / ax, z * d * size * 0.5 * sq
        pts.append((px * math.cos(rz) - py * math.sin(rz), px * math.sin(rz) + py * math.cos(rz), pz))
    zmin = min(p[2] for p in pts)
    pts = [(p[0], p[1], max(p[2], zmin * 0.55)) for p in pts]      # flattened underside where it lies
    zmin = min(p[2] for p in pts); zmax = max(p[2] for p in pts)
    hullp = convex_hull([(cx + p[0], cy + p[1]) for p in pts])
    rp = rest_plane(hullp, 0.3)
    if rp is None: return
    a, b, c, fp = rp
    sink = 0.0008 * r.random()
    uo = (r.random(), r.random()); us = r.uniform(5, 9)
    idx = [addv((cx + p[0], cy + p[1], a * (cx + p[0]) + b * (cy + p[1]) + c + (p[2] - zmin) - sink)) for p in pts]
    for f in fs:
        uvs = [(uo[0] + (pts[i][0] + pts[i][2] * 0.7) * us, uo[1] + (pts[i][1] + pts[i][2] * 0.3) * us) for i in f]
        cols = [0.6 + 0.4 * min(1, (pts[i][2] - zmin) / ((zmax - zmin) * 0.7 + 1e-6)) for i in f]
        addf([idx[i] for i in f], uvs, mat, True, cols)
    stamp(fp, a, b, c, (zmax - zmin) * 0.8)




# ---------------------------------------------------------------- local meshes (the frame assembly, in its own axes)
class LM:
    def __init__(self): self.v = []; self.f = []

    def addv(self, p): self.v.append(Vector(p)); return len(self.v) - 1

    def addf(self, idx, uvs, mat, smooth=False, col=1.0): self.f.append((list(idx), list(uvs), mat, smooth, col))

    def commit(self, T):
        base = len(V); f0 = len(F)
        for p in self.v: V.append(tuple(T(p)))
        for idx, uvs, mat, sm, col in self.f: addf([base + i for i in idx], uvs, mat, sm, col)
        return range(f0, len(F))


def sweep(lm, prof, x0, x1, nseg, mat, uvf, end_a=None, end_b=None, deform=None, col=1.0, endcol=0.75, swap=False):
    """Sweep a clockwise (y, z) profile along local x from x0 to x1 (swap: along local y, profile y -> local x).
    end_a / end_b: per-profile-vertex offsets of the two ends (mitres, ragged tears). uvf(along, per) -> uv."""
    P = len(prof); end_a = end_a or [0.0] * P; end_b = end_b or [0.0] * P
    per = prof_per(prof)
    xs = [[x0 + end_a[k] + (x1 + end_b[k] - x0 - end_a[k]) * s / nseg for k in range(P)] for s in range(nseg + 1)]
    ids = []
    for s in range(nseg + 1):
        row = []
        for k, (py, pz) in enumerate(prof):
            p = (py, xs[s][k], pz) if swap else (xs[s][k], py, pz)
            row.append(lm.addv(deform(p) if deform else p))
        ids.append(row)
    fl = (lambda q: q[::-1]) if swap else (lambda q: q)       # swapping x and y mirrors: flip the winding back
    for s in range(nseg):
        for k in range(P):
            k2 = (k + 1) % P
            q = [ids[s][k], ids[s + 1][k], ids[s + 1][k2], ids[s][k2]]
            uv = [uvf(xs[s][k], per[k]), uvf(xs[s + 1][k], per[k]), uvf(xs[s + 1][k2], per[k + 1]), uvf(xs[s][k2], per[k + 1])]
            lm.addf(fl(q), fl(uv), mat, False, col)
    for s, rev in ((0, False), (nseg, True)):
        ring = ids[s][::-1] if rev else ids[s]
        uv = [(uvf(xs[s][k], 0)[0] + prof[k][0] * 0.6, uvf(xs[s][k], 0)[1] + prof[k][1] * 0.6) for k in range(P)]
        if rev: uv = uv[::-1]
        lm.addf(fl(ring), fl(uv), mat, False, endcol)
    return ids


def crack(p, q, r, amp=0.035, step=0.006):
    """A crack line from p to q (not including q): nearly straight, gently curved and wavy like annealed glass."""
    L = math.dist(p, q); n = max(2, int(L / step))
    nx, ny = -(q[1] - p[1]) / L, (q[0] - p[0]) / L
    w = [(r.uniform(-1, 1) * amp * L, r.uniform(0.7, 1.6)), (r.uniform(-1, 1) * amp * L * 0.3, r.uniform(3, 6)),
         (r.uniform(-1, 1) * 0.0004, r.uniform(9, 15))]
    out = []
    for i in range(n):
        t = i / n
        o = sum(a * math.sin(math.pi * f * t) for a, f in w) * (1 if i else 0)
        out.append((p[0] + (q[0] - p[0]) * t + nx * o, p[1] + (q[1] - p[1]) * t + ny * o))
    return out


def plane_through(P0, P1, P2):
    n = (P1 - P0).cross(P2 - P0).normalized()
    if n.z < 0: n = -n
    a, b = -n.x / n.z, -n.y / n.z
    return a, b, P0.z - a * P0.x - b * P0.y


def hmap_at(x, y):
    i = int((x + W / 2) / CELL); j = int((y + D / 2) / CELL)
    if 0 <= i < GX and 0 <= j < GY: return float(hmap[j, i])
    return 0.0


def stamp_faces(frange):
    for f in frange:
        pts = [V[i] for i in F[f]]
        fp = footprint([(p[0], p[1]) for p in pts])
        if fp is None: continue
        x, y, h, (jj, ii) = fp_xyh(fp)
        hmap[jj, ii] = np.maximum(h, max(p[2] for p in pts))


# ---------------------------------------------------------------- the steel sash piece with its putty and stuck glass
def frame_deform(p):
    x, y, z = p
    if x > X_KINK:                                      # the free end bent up, out and twisted by the blast
        dx = x - X_KINK
        z += 0.55 * dx * dx + 0.02 * dx
        y -= 0.30 * dx * dx
        a = 1.1 * dx * dx / 0.04
        yc, zc = 0.0, 0.009
        y, z = yc + (y - yc) * math.cos(a) - (z - zc) * math.sin(a), zc + (y - yc) * math.sin(a) + (z - zc) * math.cos(a)
    return (x, y, z)


def build_frame(cx, cy, yaw):
    r = random.Random(4471)
    lm = LM()
    uv_main = lambda x, per: (x, 0.5 + 0.5 * per / PERIM)
    uv_stub = lambda x, per: (x, 0.5 * per / PERIM)
    P = len(PROF)
    # main member along +x from the welded mitre (plane x = y) to a ragged tear, the stub along +y from the same mitre
    tear = [r.uniform(-0.03, 0.012) for _ in range(P)]
    sweep(lm, PROF, 0.0, L_MAIN, 40, 'steel', uv_main, end_a=[p[0] for p in PROF], end_b=tear, deform=frame_deform)
    tear2 = [r.uniform(-0.02, 0.01) for _ in range(P)]
    sweep(lm, PROF, 0.0, L_STUB, 10, 'steel', uv_stub, end_a=[p[0] for p in PROF], end_b=tear2, swap=True)
    # linseed putty: the fillet over the glass edge, cracked into runs with gaps where it fell out; bedding under
    fil = lambda r_: [(-0.004, GLASS_Z0 + GLASS_T), (-0.004, 0.0165 + r_.uniform(-0.001, 0.0008)),
                      (0.0035, 0.0088 + r_.uniform(-0.0006, 0.0006)), (0.0105 + r_.uniform(-0.0015, 0.001), GLASS_Z0 + GLASS_T)]
    bed = [(-0.004, 0.0), (-0.004, GLASS_Z0 + 0.0001), (0.0115, GLASS_Z0 - 0.0001), (0.012, 0.0)]
    uv_p = lambda x, per: (x * 6.0, per * 6.0)
    runs_main = [(0.0, 0.118), (0.121, 0.205), (0.236, 0.352), (0.398, 0.492), (0.520, 0.585)]
    for i, (xa, xb) in enumerate(runs_main):
        pr = fil(r)
        ea = [p[0] for p in pr] if i == 0 else [r.uniform(-0.003, 0.003) for _ in pr]
        sweep(lm, pr, xa, xb, max(3, int((xb - xa) / 0.012)), 'putty', uv_p, end_a=ea,
              end_b=[r.uniform(-0.004, 0.002) for _ in pr], deform=frame_deform, col=0.95, endcol=0.8)
    for i, (ya, yb) in enumerate([(0.0, 0.128), (0.133, 0.195)]):
        pr = fil(r)
        ea = [p[0] for p in pr] if i == 0 else [r.uniform(-0.003, 0.003) for _ in pr]
        sweep(lm, pr, ya, yb, max(3, int((yb - ya) / 0.012)), 'putty', uv_p, end_a=ea,
              end_b=[r.uniform(-0.004, 0.002) for _ in pr], swap=True, col=0.95, endcol=0.8)
    sweep(lm, bed, 0.0, 0.62, 30, 'putty', uv_p, end_a=[p[0] for p in bed], end_b=[r.uniform(-0.01, 0.0) for _ in bed],
          deform=frame_deform, col=0.85)
    sweep(lm, bed, 0.0, 0.20, 8, 'putty', uv_p, end_a=[p[0] for p in bed], end_b=[r.uniform(-0.01, 0.0) for _ in bed],
          swap=True, col=0.85)
    # the glass still held: the pane's cut edges sit in the putty (straight), the rest broke away
    e = -0.0012
    c1 = crack((0.118, e), (0.071, 0.062), r)
    S = []
    S.append([(e, e), (0.118, e)] + c1 + crack((0.071, 0.062), (e, 0.128), r))
    S.append([(0.1207, e), (0.196, e)] + crack((0.196, e), (0.150, 0.041), r) + crack((0.150, 0.041), (0.0717, 0.0627), r)
             + [(p[0] + 0.0006, p[1] + 0.0004) for p in c1[::-1][:-1]])
    S.append([(0.252, e), (0.338, e)] + crack((0.338, e), (0.312, 0.071), r) + crack((0.312, 0.071), (0.297, 0.172), r, 0.02)
             + crack((0.297, 0.172), (0.264, 0.052), r) + crack((0.264, 0.052), (0.252, e), r))
    S.append([(0.408, e), (0.483, e)] + crack((0.483, e), (0.468, 0.028), r) + crack((0.468, 0.028), (0.428, 0.047), r)
             + crack((0.428, 0.047), (0.408, e), r))
    S.append([(e, 0.192), (e, 0.135)] + crack((e, 0.135), (0.036, 0.151), r) + crack((0.036, 0.151), (0.061, 0.178), r)
             + crack((0.061, 0.178), (e, 0.192), r))
    S = [dedupe(s) for s in S]
    # rest: try tilts about the member axis, keep the one with the lowest centre of mass (it settles there)
    R0 = Matrix.Rotation(yaw, 3, 'Z')
    samples = [Vector(p) for p in lm.v] + [Vector((x, y, GLASS_Z0)) for s in S for (x, y) in s]
    best = None
    for tilt in np.radians(np.arange(-14, 14.1, 1.0)):
        R = R0 @ Matrix.Rotation(float(tilt), 3, 'X')
        ws = [R @ p for p in samples]
        dz = max(hmap_at(cx + w.x, cy + w.y) - w.z for w in ws)
        com = sum(w.z for w in ws[:len(lm.v)]) / len(lm.v) + dz
        if best is None or com < best[0]: best = (com, R, dz)
    _, R, dz = best
    ws = [R @ p for p in samples]
    k = int(np.argmax([hmap_at(cx + w.x, cy + w.y) - w.z for w in ws]))
    K.log('frame support: sample %d of %d (local %s), floor height there %.3f' % (k, len(samples), tuple(round(c, 3) for c in samples[k]),
          hmap_at(cx + ws[k].x, cy + ws[k].y)))
    off = Vector((cx, cy, dz + 0.0002))
    T = lambda p: R @ Vector(p) + off
    fr = lm.commit(T)
    # stuck shards on the glazing plane
    P0, P1, P2 = T((0, 0, GLASS_Z0)), T((1, 0, GLASS_Z0)), T((0, 1, GLASS_Z0))
    a, b, c = plane_through(P0, P1, P2)
    n = Vector((-a, -b, 1)).normalized()
    f0 = len(F)
    for s in S:
        wp = [(T((x, y, GLASS_Z0)).x, T((x, y, GLASS_Z0)).y) for (x, y) in s]
        uvp = list(s)
        if area(wp) < 0: wp = wp[::-1]; uvp = uvp[::-1]
        ctr = centroid(wp)
        tu, tv = reflect_uv(n, ctr, math.sqrt(abs(area(wp))) * 1.1)
        cu = centroid(uvp)
        emit_glass(wp, uvp, a, b, c, GLASS_T, 0.93, bottom=True, uvoff=(tu - cu[0], tv - cu[1]))
    stamp_faces(range(fr.start, len(F)))
    K.log('frame placed: tilt %.1f deg, raised %.3f' % (math.degrees(math.atan2((R @ Vector((0, 1, 0))).z, 1)), dz))
    return T, R


# ---------------------------------------------------------------- loose putty strips (fell out of the rebate)
def build_putty_strip(r, cx, cy, rot):
    a, b = r.uniform(0.008, 0.012), r.uniform(0.008, 0.013)
    prof = [(-a / 2, 0.0), (-a / 2 + 0.0008, b), (a / 2 - a * 0.1, b * 0.25), (a / 2, 0.0)]
    L = r.uniform(0.03, 0.09)
    lm = LM()
    ph = r.uniform(0, 6.3); bend = r.uniform(-0.006, 0.006)
    sweep(lm, prof, -L / 2, L / 2, max(3, int(L / 0.012)), 'putty', lambda x, per: (x * 6 + ph, per * 6),
          end_a=[r.uniform(-0.004, 0.004) for _ in prof], end_b=[r.uniform(-0.004, 0.004) for _ in prof],
          deform=lambda p: (p[0], p[1] + bend * math.cos(math.pi * p[0] / L), p[2]), col=0.95, endcol=0.8)
    flip = r.random() < 0.4                              # some landed upside down / on their side
    Rm = Matrix.Rotation(rot, 3, 'Z') @ Matrix.Rotation(math.pi if flip else r.uniform(-0.3, 0.3), 3, 'X')
    ws = [Rm @ p for p in lm.v]
    hull = convex_hull([(cx + w.x, cy + w.y) for w in ws])
    if not inside(hull): return
    dz = max(hmap_at(cx + w.x, cy + w.y) - w.z for w in ws)
    off = Vector((cx, cy, dz - 0.0005))
    fr = lm.commit(lambda p: Rm @ Vector(p) + off)
    stamp_faces(fr)


# ---------------------------------------------------------------- leaning shards
def lean(poly, B, ang, r, tmax=58, tmin=6, t=0.004, roll=0.0):
    """A shard stood on its broad end at B, leaning toward ang, let fall until it meets what's there. Returns True if it
    came to rest leaning (not flat)."""
    pa = principal(poly)[0]; c0 = centroid(poly)
    ca, sa = math.cos(-pa), math.sin(-pa)
    loc = [((p[0] - c0[0]) * ca - (p[1] - c0[1]) * sa, (p[0] - c0[0]) * sa + (p[1] - c0[1]) * ca) for p in poly]
    us = [p[0] for p in loc]; u0, u1 = min(us), max(us)
    def width(sel): vs = [p[1] for p in loc if sel(p[0])]; return (max(vs) - min(vs)) if vs else 0
    if width(lambda u: u > u1 - 0.2 * (u1 - u0)) > width(lambda u: u < u0 + 0.2 * (u1 - u0)):
        loc = [(-p[0], -p[1]) for p in loc]; u0, u1 = -u1, -u0
    loc = [(p[0] - u0, p[1]) for p in loc]
    base = [p[1] for p in loc if p[0] < 0.15 * (u1 - u0)]
    vm = (max(base) + min(base)) / 2 if base else 0
    loc = [(p[0], p[1] - vm) for p in loc]
    d = (math.cos(ang), math.sin(ang)); pd = (-d[1], d[0])
    zB = hmap_at(*B)
    prev = None; hit = False
    for th in np.radians(np.arange(tmax, tmin - 0.1, -1.5)):
        ct, st = math.cos(th), math.sin(th)
        def wp(u, v): return (B[0] + d[0] * u * ct + pd[0] * v, B[1] + d[1] * u * ct + pd[1] * v, zB + u * st + v * roll)
        pts = [wp(*p) for p in loc]
        xy = [(p[0], p[1]) for p in pts]
        if not inside(xy): return False
        a, b, c = plane_through(Vector(wp(0, 0)), Vector(wp(1, 0)), Vector(wp(0, 1)))
        fp = footprint(xy)
        if fp is None: return False
        x, y, h, _ = fp_xyh(fp)
        along = (x - B[0]) * d[0] + (y - B[1]) * d[1]
        if (((h - (a * x + b * y + c)) > 0.0004) & (along > 0.014 * ct + 0.004)).any():
            hit = True; break
        prev = (th, xy, a, b, c, fp)
    if not hit or prev is None or prev[0] >= math.radians(tmax) - 1e-6: return False
    th, xy, a, b, c, fp = prev
    uvp = list(poly)
    if area(xy) < 0: xy = xy[::-1]; uvp = uvp[::-1]
    n = Vector((-a, -b, 1)).normalized()
    tu, tv = reflect_uv(n, centroid(xy), 0.05)
    cu = centroid(uvp)
    emit_glass(xy, uvp, a, b, c + 0.0002, t, r.uniform(0.9, 1.0), bottom=True, uvoff=(tu - cu[0], tv - cu[1]))
    stamp(fp, a, b, c, t + 0.0003)
    return True


# ---------------------------------------------------------------- scatter
def fan_xy(x0, d, spread):
    th = rng.gauss(0, spread)
    return x0 + d * math.tan(max(-1.1, min(1.1, th))), WIN_Y - 0.035 - d


def principal(p):
    xs = np.array([q[0] for q in p]); ys = np.array([q[1] for q in p])
    C = np.cov(np.stack([xs - xs.mean(), ys - ys.mean()]))
    w, v = np.linalg.eigh(C)
    return math.atan2(v[1, 1], v[0, 1]), math.sqrt(max(w[1], 1e-12) / max(w[0], 1e-12)), math.sqrt(max(w[1], 0))


def place_group(g, attempts=6):
    kind = g[0]['kind']
    gpoly = [q for p in g for q in p['poly']]
    gc = centroid(convex_hull(gpoly))
    garea = sum(p['area'] for p in g)
    small = max(0.0, min(1.0, (0.07 - math.sqrt(garea)) / 0.06))
    hfrac = gc[1] / g[0]['PH']
    for attempt in range(attempts):
        d = 0.06 + rng.expovariate(1 / (0.36 + 0.55 * small + 0.22 * hfrac)) * (0.75 ** attempt)
        gx, gy = fan_xy(g[0]['x_off'] + gc[0], min(d, 1.38), 0.42 + 0.30 * small)
        rot = rng.uniform(0, 2 * math.pi); flip = rng.random() < 0.5
        ok = True; placed = []
        fs = -1 if flip else 1
        for p in g:
            pc = centroid(p['poly'])
            if kind == 'group':
                jit = (rng.uniform(-0.002, 0.002), rng.uniform(-0.002, 0.002)); prot = rng.gauss(0, 0.04); sp = 1.05
            elif kind == 'spray':
                jit = (rng.gauss(0, 0.06), rng.gauss(0, 0.06)); prot = rng.uniform(0, 6.3); sp = 1.6
            else:
                jit = (0, 0); prot = 0.0; sp = 1.0
            loc = []
            for (x, z) in p['poly']:
                lx, ly = fs * (x - pc[0]), z - pc[1]
                lx, ly = lx * math.cos(prot) - ly * math.sin(prot), lx * math.sin(prot) + ly * math.cos(prot)
                lx += fs * (pc[0] - gc[0]) * sp; ly += (pc[1] - gc[1]) * sp
                loc.append((gx + lx * math.cos(rot) - ly * math.sin(rot) + jit[0],
                            gy + lx * math.sin(rot) + ly * math.cos(rot) + jit[1]))
            if not inside(loc): ok = False; break
            placed.append((p, loc))
        if ok and attempt < attempts - 1:               # glass spreads out; it doesn't heap up more than ~1 cm
            fp = footprint(convex_hull([q for _, l in placed for q in l]))
            if fp is not None and np.quantile(fp_xyh(fp)[2], 0.85) > 0.008: ok = False
        if ok: break
    if not ok: return 0
    guv = None; nn = 0
    gshade = rng.uniform(0.80, 1.0)
    for p, loc in placed:
        pshade = gshade * rng.uniform(0.93, 1.0)
        uvp = [(fs * x, z) for (x, z) in p['poly']]
        if flip: loc = loc[::-1]; uvp = uvp[::-1]
        rp = rest_plane(loc)
        if rp is None: continue
        a, b, c, fp = rp
        t = rng.uniform(0.0036, 0.0043)
        n = Vector((-a, -b, 1)).normalized()
        pc = centroid(loc)
        if kind == 'group':
            if guv is None:
                tu, tv = reflect_uv(Vector((0, 0, 1)), (gx, gy), math.sqrt(garea) * 1.1)
                guv = (tu - fs * gc[0], tv - gc[1])
            tu, tv = reflect_uv(n, pc, 0.0); tu0, tv0 = reflect_uv(Vector((0, 0, 1)), pc, 0.0)
            off = (guv[0] + 0.3 * (tu - tu0), guv[1] + 0.3 * (tv - tv0))
        else:
            tu, tv = reflect_uv(n, pc, math.sqrt(p['area']) * 1.1)
            cu = centroid(uvp)
            off = (tu - cu[0] + rng.uniform(-0.03, 0.03), tv - cu[1] + rng.uniform(-0.03, 0.03))
        steep = abs(a) + abs(b) > 0.12
        emit_glass(loc, uvp, a, b, c + 0.0002, t, pshade, chamfer=p['area'] > 0.00008,
                   bottom=steep, uvoff=off, rim=1.0 if p['area'] > 0.0006 else 0.6)
        stamp(fp, a, b, c, t + 0.0003)
        nn += 1
    return nn


def build_scene():
    PW, PH = 0.52, 1.0
    panes = [(-0.565, fracture_pane(PW, PH, (0.31, 0.57), 811)), (0.045, fracture_pane(PW, PH, (0.22, 0.46), 2213))]
    pieces = []
    for x_off, ps in panes:
        for p in ps:
            if p['border'] and p['area'] > 0.006 and rng.random() < 0.6: continue     # still held in the frame
            if p['area'] > 0.022: continue                                              # the big ones stayed in the sash
            if rng.random() < 0.22: continue                                            # fell outside / elsewhere
            p['x_off'] = x_off; p['PH'] = PH
            pieces.append(p)
    K.log('pieces after fracture', len(pieces))
    # debris that came down first: plaster and putty crumbs, putty strips
    r2 = random.Random(91)
    for k in range(80):
        d = 0.03 + r2.expovariate(1 / 0.28)
        x, y = fan_xy(r2.uniform(-0.6, 0.6), min(d, 1.3), 0.45)
        size = r2.choice((r2.uniform(0.003, 0.008), r2.uniform(0.005, 0.012), r2.uniform(0.009, 0.019)))
        if inside([(x - size, y - size), (x + size, y + size)]):
            lump(x, y, size, 'plaster' if r2.random() < 0.6 else 'putty', r2)
    for k in range(7):
        x, y = fan_xy(r2.uniform(-0.55, 0.55), 0.05 + r2.expovariate(1 / 0.22), 0.4)
        if inside([(x - 0.06, y - 0.06), (x + 0.06, y + 0.06)]): build_putty_strip(r2, x, y, r2.uniform(0, 6.3))
    groups = {}
    for p in pieces: groups.setdefault(p['group'], []).append(p)
    glist = list(groups.values())
    rng.shuffle(glist)
    glist.sort(key=lambda g: -sum(q['area'] for q in g) * rng.uniform(0.3, 1.0))
    # the longest single daggers are kept back to lean against the frame and each other
    singles = [g for g in glist if len(g) == 1 and 0.0012 < g[0]['area'] < 0.02]
    daggers = sorted(singles, key=lambda g: -principal(g[0]['poly'])[1] * math.sqrt(g[0]['area']))[:12]
    glist = [g for g in glist if not any(g is q for q in daggers)]
    nglass = 0
    for g in glist: nglass += place_group(g)                    # the glass came down first
    K.log('pre-frame hmap: q99 %.4f max %.4f, cells > 2 cm: %d' % (np.quantile(hmap[hmap > 0.0012], 0.99), hmap.max(), (hmap > 0.02).sum()))
    T, R = build_frame(-0.20, 0.36, math.radians(-9))          # then the torn sash fell onto it
    K.log('glass pieces placed', nglass)
    # leaning daggers: against the frame's outer lip, on its stuck glass, then against each other
    fwd = R @ Vector((0, 1, 0)); along = R @ Vector((1, 0, 0))
    nlean = 0
    for i, g in enumerate(daggers):
        poly = g[0]['poly']
        for attempt in range(8):
            if i < 6:                                  # behind the frame (its outer lip side), leaning toward +glass
                s = rng.uniform(0.05, 0.62); off = rng.uniform(0.07, 0.15)
                o = T((s, -0.026, 0.0))
                B = (o.x - fwd.x * off, o.y - fwd.y * off); ang = math.atan2(fwd.y, fwd.x) + rng.gauss(0, 0.35)
            elif i < 7:                                # in front, onto the shards still in the putty
                s = rng.uniform(0.05, 0.45); off = rng.uniform(0.22, 0.30)
                o = T((s, 0.0, 0.0))
                B = (o.x + fwd.x * off, o.y + fwd.y * off); ang = math.atan2(-fwd.y, -fwd.x) + rng.gauss(0, 0.35)
            else:                                      # out in the fan, onto the piles and the leaning ones
                B = fan_xy(rng.uniform(-0.5, 0.5), rng.uniform(0.25, 0.7), 0.3); ang = rng.uniform(0, 2 * math.pi)
            if lean(poly, B, ang, rng, roll=rng.uniform(-0.15, 0.15)): nlean += 1; break
        else:
            place_group(g)
    K.log('leaning shards', nlean)
    # glitter: chips and small cubes flung everywhere, thickest near the wall
    nchip = 0
    for k in range(1700):
        d = 0.02 + rng.expovariate(1 / 0.48)
        x, y = fan_xy(rng.uniform(-0.62, 0.62), min(d, 1.4), 0.55)
        cube = rng.random() < 0.22
        if cube:
            size = rng.uniform(0.0035, 0.0065); nv = rng.choice((4, 4, 5)); el = rng.uniform(1.0, 1.4)
        else:
            size = rng.choice((rng.uniform(0.0015, 0.004), rng.uniform(0.003, 0.008), rng.uniform(0.006, 0.013)))
            nv = rng.choice((3, 3, 4, 4, 5)); el = rng.uniform(1.0, 2.8)
        base = rng.uniform(0, 6.3)
        pts = []
        for i in range(nv):
            ang = 2 * math.pi * (i + rng.uniform(-0.25, 0.25)) / nv
            rr = size * 0.5 * rng.uniform(0.55 if cube else 0.4, 1.0)
            px, py = rr * math.cos(ang) * el, rr * math.sin(ang)
            pts.append((x + px * math.cos(base) - py * math.sin(base), y + px * math.sin(base) + py * math.cos(base)))
        pts = ccw(convex_hull(pts))
        if len(pts) < 3 or not inside(pts): continue
        rp = rest_plane(pts, 0.5)
        if rp is None: continue
        a, b, c, fp = rp
        if a * x + b * y + c > 0.0025 and rng.random() < 0.85: continue     # most chips skid off onto the floor
        a += rng.uniform(-0.15, 0.15); b += rng.uniform(-0.15, 0.15)
        c = lowest_c(fp, a, b)
        t = rng.uniform(0.0036, 0.0042) if cube else rng.uniform(0.0015, 0.0035)
        n = Vector((-a, -b, 1)).normalized()
        tu, tv = reflect_uv(n, (x, y), 0.01)
        emit_glass(pts, [(p[0] - x, p[1] - y) for p in pts], a, b, c, t, rng.uniform(0.7, 1.0), chamfer=cube,
                   uvoff=(tu, tv), rim=0.5, glint=rng.random() < 0.8, vrow=(0.45, 0.7, 0.92))
        stamp(fp, a, b, c, t)
        nchip += 1
    K.log('chips', nchip)


# ---------------------------------------------------------------- the dust / grit decal (after the layout)
def make_decal():
    S, T = 2048, 1536
    dirt = load('dirt_floor/2k/dirt_floor_diff_2k.jpg')
    conc = load('concrete_debris/2k/concrete_debris_diff_2k.jpg')
    ddis = np.asarray(Image.open(scan('dirt_floor/2k/dirt_floor_disp_2k.jpg')).convert('L')).astype(np.float32) / 255
    cdis = np.asarray(Image.open(scan('concrete_debris/2k/concrete_debris_disp_2k.jpg')).convert('L')).astype(np.float32) / 255
    dn = np.asarray(Image.open(scan('dirt_floor/2k/dirt_floor_nor_gl_2k.jpg')).convert('RGB')).astype(np.float32) / 255
    cn = np.asarray(Image.open(scan('concrete_debris/2k/concrete_debris_nor_gl_2k.jpg')).convert('RGB')).astype(np.float32) / 255
    yy, xx = np.mgrid[0:T, 0:S].astype(np.float32)
    X = (xx + 0.5) / S * W - W / 2; Y = D / 2 - (yy + 0.5) / T * D            # image top = +y (window side)

    def tile(img, metres, ox, oy):
        h, w = img.shape[:2]
        u = ((X + ox) / metres * w).astype(int) % w; v = ((oy - Y) / metres * h).astype(int) % h
        return img[v, u]
    # dirt_floor at 1.4 m a tile (fine powder), concrete_debris at 0.7 m (grit, crumbs of brick and plaster)
    dcol, ccol = tile(dirt, 1.4, 0.3, 0.1), tile(conc, 0.7, 0.13, 0.4)
    dd, cd = tile(ddis, 1.4, 0.3, 0.1), tile(cdis, 0.7, 0.13, 0.4)
    dnn, cnn = tile(dn, 1.4, 0.3, 0.1), tile(cn, 0.7, 0.13, 0.4)
    dl = dcol.mean(-1, keepdims=True)
    dgrey = dl * np.array([1.0, 0.96, 0.89], np.float32) * 0.80 + dcol * 0.12          # orange dirt toned to grey dust
    # density: the blown-in fan (thick under the window), broken up by a mask, plus fines gathered along every piece
    dist = WIN_Y - Y
    lateral = np.abs(X) / (0.62 + 0.5 * dist)
    fan = np.exp(-dist / 0.5) * np.exp(-lateral ** 2 * 1.6)
    m1 = mask_noise((T, S), 70, 5); m2 = mask_noise((T, S), 18, 6)
    dens = fan * (0.35 + 0.9 * m1) + 0.12 * fan * m2
    hm = (hmap > 0.0012).astype(np.float32)[::-1]            # what lies on the floor (rows: top = +y)
    hmi = np.asarray(Image.fromarray((hm * 255).astype(np.uint8)).resize((S, T), Image.NEAREST)).astype(np.float32) / 255
    halo = np.clip(blur(hmi, 7) * 1.6 - hmi * 0.2, 0, 1) * (0.25 + 0.75 * m2)
    dens = dens + 0.5 * halo
    edge = np.minimum(np.minimum(X + W / 2, W / 2 - X), np.minimum(Y + D / 2, D / 2 - Y))
    dens = dens * np.clip((edge - 0.015 - 0.10 * m1) / 0.12, 0, 1)     # no straight cut at the footprint
    grain = 0.55 * cd + 0.45 * dd
    grain = (grain - grain.mean()) / (grain.std() + 1e-6)
    a = (dens - 0.42 + 0.16 * grain) > 0
    wc = (np.clip((dens - 0.35) * 2.2 + 0.25 * grain, 0, 1) * 0.75)[..., None]
    col = dgrey * (1 - wc) + ccol * 0.92 * wc
    # glass glitter in the powder: pale green grains where the grit scan has its high points
    gl = (cd > np.quantile(cd, 0.995)) & (np.random.default_rng(3).random((T, S)) < np.clip(dens, 0, 1) * 0.9)
    col = np.where(gl[..., None], np.array([0.55, 0.66, 0.60], np.float32), col)
    a = a | gl
    col = col * (0.82 + 0.18 * np.clip(grain[..., None] * 0.5 + 0.5, 0, 1))
    col = np.clip(col, 0.04, 0.85)
    af = a.astype(np.float32)
    fill = blur(col * af[..., None], 3) / np.maximum(blur(af, 3)[..., None], 0.02)   # colour bleed under the cut
    col = np.where(a[..., None], col, np.clip(fill, 0, 1))
    rgba = np.concatenate([col, af[..., None]], -1)
    Image.fromarray(np.clip(rgba * 255 + 0.5, 0, 255).astype(np.uint8), 'RGBA').save(os.path.join(TEX, 'dust.png'), optimize=True)
    save_jpg(dnn * (1 - wc) + cnn * wc, os.path.join(TEX, 'dust_n.jpg'), 88)
    K.log('decal written, coverage %.2f' % a.mean())


# ---------------------------------------------------------------- main
def build_mesh():
    me = bpy.data.meshes.new('glass_floor')
    me.from_pydata(V, [], F)
    uvl = me.uv_layers.new(name='UVMap')
    col = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    uvl.data.foreach_set('uv', [c for f in FUV for uv in f for c in uv])
    col.data.foreach_set('color', [x for f in FC for cc in f for x in (cc, cc, cc, 1.0)])
    for k in MATS: me.materials.append(K._mats[k])
    me.polygons.foreach_set('material_index', FM)
    me.polygons.foreach_set('use_smooth', FS)
    me.update()
    ob = bpy.data.objects.new('glass_floor', me); bpy.context.collection.objects.link(ob)
    return ob



def vertex_ao():
    """Occlusion from the height map of everything that lies there (crevices, contact lines, under the frame)."""
    Vn = np.array(V, np.float32)
    ao = np.zeros(len(V), np.float32)
    dirs = [(math.cos(a), math.sin(a)) for a in np.linspace(0, 2 * math.pi, 8, endpoint=False)]
    for rad in (0.006, 0.016, 0.035):
        for dx, dy in dirs:
            i = np.clip(((Vn[:, 0] + dx * rad + W / 2) / CELL).astype(int), 0, GX - 1)
            j = np.clip(((Vn[:, 1] + dy * rad + D / 2) / CELL).astype(int), 0, GY - 1)
            ao += np.clip((hmap[j, i] - Vn[:, 2]) / rad, 0, 1)
    return ao / 24.0


def main():
    ensure_scans()
    K.start()
    make_material_textures()
    K.material('glass', alb=os.path.join(TEX, 'glass.jpg'), rough=0.05)
    K.material('edge', alb=os.path.join(TEX, 'edge.jpg'), rough=0.15)
    K.material('putty', alb=os.path.join(TEX, 'putty.jpg'), nrm=os.path.join(TEX, 'plaster_n.jpg'), rough=0.85)
    K.material('plaster', alb=os.path.join(TEX, 'plaster.jpg'), nrm=os.path.join(TEX, 'plaster_n.jpg'), rough=0.9)
    K.material('steel', alb=os.path.join(TEX, 'steel.jpg'), nrm=os.path.join(TEX, 'steel_n.jpg'), rough=0.6)
    build_scene()
    make_decal()
    K.material('dust', alb=os.path.join(TEX, 'dust.png'), nrm=os.path.join(TEX, 'dust_n.jpg'), rough=0.95, cutout=True)
    ao = vertex_ao()
    strength = {MATS.index('glass'): 0.3, MATS.index('edge'): 0.3, MATS.index('putty'): 0.8,
                MATS.index('plaster'): 0.8, MATS.index('steel'): 0.85}
    for fi, idx in enumerate(F):
        s = strength.get(FM[fi], 0.0)
        FC[fi] = [cc * (1 - s * min(1.0, float(ao[vi]) * 1.3)) for cc, vi in zip(FC[fi], idx)]
    z0 = float(min(v[2] for v in V))
    vs = [addv((-W / 2, -D / 2, z0 + DECAL_Z)), addv((W / 2, -D / 2, z0 + DECAL_Z)),
          addv((W / 2, D / 2, z0 + DECAL_Z)), addv((-W / 2, D / 2, z0 + DECAL_Z))]
    addf(vs, [(0, 0), (1, 0), (1, 1), (0, 1)], 'dust', False, 1.0)
    ob = build_mesh()
    size = K.finish(NAME, [ob])        # z = 0 is the floor the glass rests on; the decal is 1 mm above it
    for f in ('glass.png', 'glass_n.png', 'edge.png', 'wood.jpg', 'wood_n.jpg'):     # older rounds' textures
        if os.path.exists(os.path.join(TEX, f)): os.remove(os.path.join(TEX, f))
    return size


# ---------------------------------------------------------------- review: renders of the exported model vs the scans
REVIEW = '/mnt/project-files/relic_shop/hq/review'


def render_views():
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene
    fast = os.environ.get('GF_FAST')
    sc.cycles.samples = 24 if fast else 64
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = (800, 600) if fast else (1200, 900)
    try: sc.view_settings.view_transform = 'AgX'
    except Exception: pass
    w = bpy.data.worlds.new('room'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.42, 0.42, 0.42, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.18
    # floor: a plain dull grey-beige (the level's own floor is under it in game)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, -0.0003))
    fm = bpy.data.materials.new('floor'); fm.use_nodes = True
    fl = os.path.join(A, 'dirty_concrete/1k/dirty_concrete_diff_1k.jpg')
    if not os.path.exists(fl): subprocess.run(['python3', os.path.join(CC0, 'cc0.py'), 'get', 'dirty_concrete', '1k'])
    bs = fm.node_tree.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 0.9
    if os.path.exists(fl):
        tx = fm.node_tree.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(fl)
        mp = fm.node_tree.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (4, 4, 4)
        tc = fm.node_tree.nodes.new('ShaderNodeTexCoord')
        fm.node_tree.links.new(tc.outputs['UV'], mp.inputs['Vector']); fm.node_tree.links.new(mp.outputs['Vector'], tx.inputs['Vector'])
        hs = fm.node_tree.nodes.new('ShaderNodeHueSaturation'); hs.inputs['Saturation'].default_value = 0.4
        hs.inputs['Value'].default_value = 0.85
        fm.node_tree.links.new(tx.outputs['Color'], hs.inputs['Color']); fm.node_tree.links.new(hs.outputs['Color'], bs.inputs['Base Color'])
    bpy.context.active_object.data.materials.append(fm)
    # the blown-out window: a big soft area light high on the +y wall, a little cool
    ld = bpy.data.lights.new('window', 'AREA'); ld.shape = 'RECTANGLE'; ld.size = 1.4; ld.size_y = 1.1
    ld.energy = 150; ld.color = (0.92, 0.96, 1.0)
    lo = bpy.data.objects.new('window', ld); sc.collection.objects.link(lo)
    lo.location = (0.0, 1.9, 1.5); lo.rotation_euler = (Vector((0, -0.2, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    out = []
    for nm, loc, tgt, lens in (('stand', (0.75, -1.55, 1.50), (-0.02, 0.12, 0.0), 32),
                               ('low', (0.48, -0.30, 0.34), (-0.12, 0.36, 0.02), 30),
                               ('frame', (0.10, -0.05, 0.55), (-0.15, 0.40, 0.0), 35),
                               ('top', (0.0, -0.35, 2.6), (0.0, 0.0, 0.0), 30)):
        if nm in ('frame', 'top') and not fast: continue
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(K.PREVIEWS, f'{NAME}_{nm}.png'); sc.render.filepath = p
        bpy.ops.render.render(write_still=True); out.append(p)
    return out


def review():
    os.makedirs(REVIEW, exist_ok=True)
    shots = render_views()
    font = ImageFont.load_default()
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 18)
    except Exception: pass
    L = Image.new('RGB', (1200, 1800), (20, 20, 20))
    for i, p in enumerate(shots[:2]): L.paste(Image.open(p).convert('RGB').resize((1200, 900)), (0, i * 900))
    d = ImageDraw.Draw(L); d.text((10, 8), NAME + ' (Cycles render of the exported glb, window light from +y)', fill=(240, 240, 240), font=font)
    tiles = [('green_metal_rust/1k/green_metal_rust_diff_1k.jpg', 'green_metal_rust diff (sash paint)'),
             ('rust_coarse_01/1k/rust_coarse_01_diff_1k.jpg', 'rust_coarse_01 diff (chipped rust)'),
             ('Plaster001/1K-JPG/Plaster001_1K-JPG_Color.jpg', 'Plaster001 (putty, crumbs)'),
             ('sand_01/1k/sand_01_diff_1k.jpg', 'sand_01 diff (dust on the glass)'),
             ('dirt_floor/2k/dirt_floor_diff_2k.jpg', 'dirt_floor diff (floor dust)'),
             ('concrete_debris/2k/concrete_debris_diff_2k.jpg', 'concrete_debris diff (grit)'),
             ('green_metal_rust/preview.png', 'green_metal_rust ref'), ('rust_coarse_01/preview.png', 'rust_coarse_01 ref')]
    Rp = Image.new('RGB', (1200, 1800), (24, 24, 24)); d = ImageDraw.Draw(Rp)
    for k, (f, lab) in enumerate(tiles):
        x, y = (k % 3) * 400, (k // 3) * 440
        try:
            im = Image.open(os.path.join(A, f)).convert('RGB'); im = im.crop((0, 0, min(im.size), min(im.size))).resize((396, 396))
            Rp.paste(im, (x + 2, y + 2))
        except Exception as e: K.log('tile missing', f, e)
        d.text((x + 6, y + 402), lab, fill=(230, 230, 230), font=font)
    hdr = read_hdr(SCANS['abandoned_tiled_room'][1])
    h, w = hdr.shape[:2]
    crop = hdr[int(h * 0.22):int(h * 0.60), int(w * 0.50):int(w * 0.72)]
    crop = (np.clip(1 - np.exp(-crop * 0.30), 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)
    Rp.paste(Image.fromarray(crop).resize((396, 396)), (802, 882))
    d.text((806, 1284), 'abandoned_tiled_room HDRI (window in the glass)', fill=(230, 230, 230), font=font)
    out = Image.new('RGB', (2400, 1800)); out.paste(L, (0, 0)); out.paste(Rp, (1200, 0))
    p = os.path.join(REVIEW, NAME + '_vs_ref.jpg'); out.save(p, quality=88)
    K.log('review', p)


if __name__ == '__main__':
    if 'review' in sys.argv: review()
    elif 'quick' in sys.argv: os.environ['GF_FAST'] = '1'; render_views()
    else: main()
