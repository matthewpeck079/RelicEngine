# furn_war_debris_floor: the floor-scatter layer after the rocket strike (Art/hq/STYLE.md, Round 2).
# 3.0 m x 3.0 m, under 2 cm of drift plus the larger pieces. The blast pushed the dust against the back wall (+y): it lies
# thickest along that side, reaches forward in uneven tongues and thins out to loose grit and then nothing.
#  - The dust and fines are one alpha-cutout decal whose colour, relief and broken edge come from CC0 photo scans
#    (Poly Haven concrete_debris, rubble, dirt_floor): the scans' displacement and AO decide which grains survive at
#    the thin edge (the engine discards alpha < 0.45), so the edge breaks along real grain shapes.
#  - On it lie real low pieces, each textured from scans: fist-size concrete chunks and crumbs (gravel_concrete faces,
#    rock_embedded_concrete fractures and relief), aggregate pebbles (the scanned stones of Poly Haven
#    namaqualand_stones_01, decimated and each stretched/turned differently), ceiling plaster plates broken where they
#    landed and loose flakes (ambientCG PaintedPlaster012, Poly Haven painted_plaster_wall / blue_plaster_weathered over
#    plastered_wall_02), curled paint chips, a torn page and three scraps (ambientCG Paper003 / Paper002 / Paper004)
#    and two door-frame splinters (raw_plank_wall).
#  - Heavy pieces stand on the floor with the dust settled round them (fines gathered and darker at the contact line);
#    light flakes, chips and paper lie on top of the dust.
# Scans come from /home/claude/cc0 (python3 /home/claude/cc0/cc0.py get <asset> [res]); procedural noise is used only
# as masks that blend between scans. Run: /home/claude/bvenv/bin/python Art/hq/build_debris_floor.py [--keep-tex]
import os, sys, math, glob
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageFilter
import hq_kit as K
import bpy, bmesh
from mathutils import Matrix, Vector

NAME = 'furn_war_debris_floor'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'debris_floor')
CC0 = '/home/claude/cc0/assets'
SIZE = 3.0
HALF = SIZE / 2
SEED = 4471
DN = 2048                       # decal texture: 3 m -> 683 px/m
DH = 0.017                      # drift height at its thickest (against the wall)


# ------------------------------------------------------------------------------------------------- scans & helpers
def scan(asset, kind, res='2k', _tried=False):
    """Path of a cached CC0 scan map: kind diff / nor_gl / disp / ao (Poly Haven names; ambientCG mapped)."""
    ph = glob.glob(f'{CC0}/{asset}/{res}/{asset}_{kind}_{res}.jpg')
    if ph: return ph[0]
    acg = {'diff': 'Color', 'nor_gl': 'NormalGL', 'disp': 'Displacement', 'ao': 'AmbientOcclusion'}[kind]
    g = glob.glob(f'{CC0}/{asset}/{res.upper()}-JPG/*_{acg}.jpg')
    if g: return g[0]
    if _tried: raise FileNotFoundError(f'{asset} {kind} {res}')
    os.system(f'python3 /home/claude/cc0/cc0.py get {asset} {res} > /dev/null')
    return scan(asset, kind, res, True)


def load(p, size=None, crop=None, mode='RGB'):
    im = Image.open(p).convert(mode)
    if crop: im = im.crop(crop)
    if size: im = im.resize((size, size) if isinstance(size, int) else size, Image.LANCZOS)
    return np.asarray(im).astype(np.float32)


def _freq(n):
    fy = np.fft.fftfreq(n)[:, None]; fx = np.fft.fftfreq(n)[None, :]
    return np.sqrt(fx * fx + fy * fy)


def band(rng, n, wl):
    """Periodic smooth noise, features ~wl px (mean 0, std 1). Used only as a blend mask."""
    F = np.exp(-(_freq(n) * wl) ** 2 * 2.0)
    a = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((n, n))) * F)).astype(np.float32)
    a -= a.mean(); return a / (a.std() + 1e-9)


def blur(a, wl):
    F = np.exp(-(_freq(a.shape[0]) * wl) ** 2 * 2.0)
    if a.ndim == 3: F = F[..., None]; return np.real(np.fft.ifft2(np.fft.fft2(a, axes=(0, 1)) * F, axes=(0, 1))).astype(np.float32)
    return np.real(np.fft.ifft2(np.fft.fft2(a) * F)).astype(np.float32)


def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def z(a):
    return (a - a.mean()) / (a.std() + 1e-6)


def rot_normals(n, k):
    """np.rot90 an OpenGL normal map (H, W, 3 in 0..255) k times and turn its vectors with it."""
    n = np.rot90(n, k).copy()
    x, y = n[..., 0] - 127.5, n[..., 1] - 127.5
    for _ in range(k % 4): x, y = -y, x
    n[..., 0], n[..., 1] = x + 127.5, y + 127.5
    return n


def tile_layer(maps, k, off):
    """Lay scan maps (already resized to one tile) over the decal grid: rotated k*90 deg and offset (rows, cols)."""
    out = []
    for name, a in maps:
        a = rot_normals(a, k) if name == 'nor' else np.rot90(a, k)
        tp = a.shape[0]
        r = (np.arange(DN) + off[0]) % tp; c = (np.arange(DN) + off[1]) % tp
        out.append(a[r[:, None], c[None, :]])
    return out


def scan_tiles(asset, tile_m):
    tp = int(round(DN * tile_m / SIZE))
    return [('col', load(scan(asset, 'diff'), tp)), ('nor', load(scan(asset, 'nor_gl'), tp)),
            ('h', load(scan(asset, 'disp'), tp, mode='L')), ('ao', load(scan(asset, 'ao'), tp, mode='L'))]


def two_way(asset, tile_m, rng, mask_wl):
    """A scan laid twice (different rotation/offset) and joined along a height-led seam, so the tiling never shows."""
    maps = scan_tiles(asset, tile_m); tp = maps[0][1].shape[0]
    A = tile_layer(maps, 0, rng.integers(0, tp, 2))
    B = tile_layer(maps, int(rng.integers(1, 4)), rng.integers(0, tp, 2))
    m = band(rng, DN, mask_wl)
    w = sstep(-0.12, 0.12, (z(A[2]) - z(B[2])) * 0.35 + 1.4 * m)
    return [a * w[..., None] + b * (1 - w[..., None]) if a.ndim == 3 else a * w + b * (1 - w) for a, b in zip(A, B)]


# --------------------------------------------------------------------------------------------- the density field
_F = {}


def field():
    """D: how much dust/fines lies where (a blend mask over the 3 m square; image rows top = +y, cols = +x).
    The blast pushed the drift against the back wall (+y): thick along that side, reaching forward in uneven tongues
    and thinning out to nothing towards the front and both ends."""
    if _F: return _F
    rng = np.random.default_rng(SEED)
    row, col = np.mgrid[0:DN, 0:DN].astype(np.float32)
    u = (col + 0.5) / DN; v = 1 - (row + 0.5) / DN
    big = band(rng, DN, 420); mid = band(rng, DN, 140); low = band(rng, DN, 700); fine = band(rng, DN, 45)
    wu = u + 0.07 * band(rng, DN, 520); wv = v + 0.09 * band(rng, DN, 380)
    # reach of the drift from the back wall varies along it (1D noise along u)
    r1 = np.random.default_rng(SEED + 9)
    xs = np.linspace(0, 1, 9); ys = r1.uniform(0.17, 0.32, 9); ys[2] = 0.40; ys[6] = 0.13
    reach = np.interp(wu, xs, ys) * (1 + 0.15 * low)
    d = np.clip(1.0 - wv, 0, None)
    D = 1.45 * np.exp(-d / np.maximum(reach, 0.05))
    for (pu, pv, su, sv, a, ang) in ((0.24, 0.62, 0.06, 0.17, 0.32, 12), (0.57, 0.66, 0.045, 0.15, 0.28, -18),
                                     (0.80, 0.72, 0.05, 0.11, 0.22, 25), (0.40, 0.50, 0.035, 0.09, 0.16, 30)):
        t = math.radians(ang); du = wu - pu; dv = wv - pv
        x1 = du * math.cos(t) - dv * math.sin(t); y1 = du * math.sin(t) + dv * math.cos(t)
        D += a * np.exp(-(x1 ** 2 / (2 * su ** 2) + y1 ** 2 / (2 * sv ** 2)))       # tongues thrown forward
    D *= 1 + 0.17 * big + 0.12 * mid + 0.05 * fine
    # thin out along the two ends, unevenly (more on the right)
    lat = np.minimum(wu / 0.16, (1 - wu) / 0.28)
    D *= sstep(0.0, 1.0, lat + 0.25 * big)
    # never a ruler-straight boundary at the square's edges
    b = np.minimum(np.minimum(u, 1 - u), 1 - v)
    D *= sstep(0.004, 0.05, b + 0.015 * mid)
    D *= sstep(0.0, 0.12, v + 0.03 * big)
    _F.update(D=np.clip(D, 0, None).astype(np.float32))
    return _F


def px(x, y):
    return (int(np.clip((HALF - y) / SIZE * DN, 0, DN - 1)), int(np.clip((x + HALF) / SIZE * DN, 0, DN - 1)))


def dens(x, y):
    r, c = px(x, y); return float(field()['D'][r, c])


def dust_z(x, y):
    """Top of the visible dust at (x, y) (0 where the decal is cut away: the floor)."""
    f = field(); r, c = px(x, y)
    if 'ts' not in f or f['alpha'][r, c] < 0.45: return 0.0
    return 0.0015 + DH * float(f['ts'][r, c])


# --------------------------------------------------------------------------------------------- piece placement
def sample_xy(rng, power, floor=0.02, margin=0.08, taken=None, gap=0.0):
    for _ in range(4000):
        x, y = rng.uniform(-HALF + margin, HALF - margin, 2)
        p = min(1.0, dens(x, y) / 1.25) ** power
        if dens(x, y) < 0.09 or rng.random() > p * 0.98 + floor: continue
        if taken and any((x - a) ** 2 + (y - b) ** 2 < (gap + r) ** 2 for a, b, r in taken): continue
        return float(x), float(y)
    return 0.0, 0.0


def plan():
    """Where the big pieces go, decided before the textures so the dust can gather round them."""
    rng = np.random.default_rng(SEED + 20)
    P = {'chunks': [], 'plates': [], 'foot': []}
    taken = []
    for k in range(13):                                              # fist-size concrete (5-11 cm)
        s = rng.uniform(0.045, 0.068) if k > 3 else rng.uniform(0.07, 0.09)
        x, y = sample_xy(rng, 2.3, taken=taken, gap=0.06)
        taken.append((x, y, s / 2)); P['chunks'].append((x, y, s)); P['foot'].append((x, y, s * 0.42, 1.0))
    for k in range(9):                                               # ceiling plaster plates, broken on landing
        s = rng.uniform(0.07, 0.14)
        x, y = sample_xy(rng, 1.4, taken=taken, gap=0.03)
        taken.append((x, y, s / 2)); P['plates'].append((x, y, s)); P['foot'].append((x, y, s * 0.5, 0.3))
    P['paper'] = (0.30, -0.12, 23.0)                                 # torn page (x, y, rz)
    P['scraps'] = [(-0.62, 0.30, -40.0, 0.085, 0.11, 1), (0.85, 0.42, 71.0, 0.06, 0.075, 2),
                   (-0.18, -0.38, 12.0, 0.05, 0.065, 3)]                   # x, y, rz, w, h, atlas quadrant
    P['foot'].append((0.30, -0.12, 0.13, 0.15))
    P['splinter'] = [(-0.12, 0.62, 64.0, 0.27, 0.026, 0.013, 21), (0.86, 0.10, -20.0, 0.15, 0.016, 0.009, 23)]
    P['taken'] = taken
    return P


# ------------------------------------------------------------------------------------------------- the dust decal
def make_dust(P):
    f = field(); D = f['D']; rng = np.random.default_rng(SEED + 1)
    K.log('dust: laying scans')
    cdc, cdn, cdh, cda = two_way('concrete_debris', 0.5, rng, 260)       # crushed concrete fines, grains < 2 cm
    rbc, rbn, rbh, rba = two_way('rubble', 0.32, rng, 300)                # flat broken pieces, the dense corner
    dfc, dfn, dfh, dfa = two_way('dirt_floor', 1.3, rng, 340)             # the thin settled film
    # the film takes the concrete fines' colour (dirt_floor is orange earth): keep its pattern, swap its colour
    m_cd, s_cd = cdc.reshape(-1, 3).mean(0), cdc.reshape(-1, 3).std(0)
    lum = dfc.mean(2, keepdims=True)
    dfc = ((lum - lum.mean()) / (lum.std() + 1e-6)) * s_cd.mean() * 0.8 + m_cd * 1.05
    dfc = 0.85 * dfc + 0.15 * ((cdc - m_cd) * 0.5 + m_cd * 1.05)
    hcd, hrb, hdf = z(cdh), z(rbh), z(dfh)
    # fines gather (and shade darker) at the foot of every heavy piece
    row, col = np.mgrid[0:DN, 0:DN]
    gather = np.zeros((DN, DN), np.float32); contact = np.ones((DN, DN), np.float32)
    r2 = np.random.default_rng(SEED + 5)
    for (x, y, r, wgt) in P['foot']:
        R = int((r * 2.6 + 0.04) / SIZE * DN); rr, cc = px(x, y)
        r0, r1, c0, c1 = max(0, rr - R), min(DN, rr + R), max(0, cc - R), min(DN, cc + R)
        d = np.sqrt((row[r0:r1, c0:c1] - rr) ** 2 + (col[r0:r1, c0:c1] - cc) ** 2) * SIZE / DN
        rp = r * r2.uniform(0.85, 1.2)
        gather[r0:r1, c0:c1] += wgt * 0.55 * np.exp(-((d - rp) / (0.45 * rp + 0.012)) ** 2)
        contact[r0:r1, c0:c1] *= 1 - wgt * 0.2 * np.exp(-np.maximum(d - 0.7 * rp, 0) / (0.05 * rp + 0.002))
    brk = sstep(-1.0, 1.0, 0.7 * hcd + 0.8 * band(rng, DN, 12))          # break the rings along the scan's grains
    gather *= 0.35 + 0.65 * brk
    contact = 1 - (1 - contact) * (0.3 + 0.7 * brk)
    D2 = D + gather * sstep(0.04, 0.3, D + gather)
    # layer weights: film where thin, fines where it lies thicker, rubble pieces in the corner pile
    n1, n2 = band(rng, DN, 90), band(rng, DN, 160)
    grain = sstep(0.5, 1.0, hcd)                                          # the concrete scan's grain bodies
    w_cd = np.maximum(sstep(0.55, 0.9, D2 + 0.12 * n2 + 0.10 * (hcd - hdf)), grain * sstep(0.15, 0.45, D2))
    w_rb = sstep(1.05, 1.3, D2 + 0.18 * n1 + 0.10 * hrb) * w_cd * 0.65
    col = dfc * (1 - w_cd[..., None]) + cdc * w_cd[..., None]
    col = col * (1 - w_rb[..., None]) + (rbc * 0.92 + m_cd * 0.08) * w_rb[..., None]
    ao = (dfa * (1 - w_cd) + cda * w_cd) * (1 - w_rb) + rba * w_rb
    col *= (0.78 + 0.22 * ao / 255)[..., None]
    cm = col.reshape(-1, 3).mean(0)
    col = (cm + (col - cm) * 1.35) * contact[..., None] * 0.86
    # the broken edge: grains whose tops stand highest in the scans survive furthest out; cavities go first
    # grains: tops of the concrete_debris pebbles; film: blotches of the dirt_floor scan's relief
    a_grain = sstep(0.42, 0.48, D2 + 0.17 * (0.8 * hcd + 0.3 * z(cda))) * sstep(0.12, 0.3, D2 + 0.05 * hcd)
    a_film = sstep(0.42, 0.48, D2 * 1.08 + 0.2 * z(blur(hdf, 5)) + 0.06 * hdf - 0.22)
    a_rub = sstep(0.42, 0.48, D2 * 0.9 + 0.2 * hrb - 0.05) * sstep(0.35, 0.6, D2)     # flat fragments of the rubble scan
    alpha = np.maximum(np.maximum(a_grain, a_film), a_rub)
    a8 = Image.fromarray((alpha * 255).astype(np.uint8), 'L')
    a8 = a8.filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MaxFilter(3))           # drop 1-2 px specks
    alpha = np.asarray(a8).astype(np.float32) / 255
    # relief: the scans' normals, softened in the thin film
    nor = (dfn * (1 - w_cd[..., None]) + cdn * w_cd[..., None]) * (1 - w_rb[..., None]) + rbn * w_rb[..., None]
    nv = (nor - 127.5) / 127.5
    flat = 0.35 + 0.45 * w_cd + 0.2 * w_rb
    nv[..., 0] *= flat; nv[..., 1] *= flat
    nv /= np.linalg.norm(nv, axis=2, keepdims=True)
    # drift thickness for the mesh
    ts = np.clip(blur(sstep(0.45, 1.3, D2) * (alpha > 0.5), 26), 0, 1)
    f.update(alpha=alpha, ts=ts)
    # colour where alpha is 0: the surrounding colour smeared out (no fringe when filtered, packs small)
    a3 = alpha[..., None]
    bg = blur(col * a3, 30) / np.maximum(blur(alpha, 30)[..., None], 1e-3)
    col = np.clip(np.where(a3 > 0.01, col, bg), 42, 222)
    os.makedirs(TEX, exist_ok=True)
    rgba = Image.fromarray(np.dstack([col.astype(np.uint8), (alpha * 255).astype(np.uint8)]), 'RGBA')
    rgba.quantize(256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE).save(
        os.path.join(TEX, 'dust.png'), optimize=True)          # 256-colour palette: the glb stays small
    Image.fromarray(((nv * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8), 'RGB').save(
        os.path.join(TEX, 'dust_n.jpg'), quality=88)
    np.savez_compressed(os.path.join(TEX, '_field.npz'), f=np.stack([alpha > 0.5, ts]).astype(np.float16))
    K.log('dust decal written')


# --------------------------------------------------------------------------------------------- piece textures
def dust_tile(n):
    """Settled fine dust for the pieces: the dirt_floor scan's grain carrying the concrete_debris fines' colour."""
    lum = load(scan('dirt_floor', 'diff'), n * 2)[:n, :n].mean(2, keepdims=True)
    cd = load(scan('concrete_debris', 'diff'), 256).reshape(-1, 3)
    return (lum - lum.mean()) / (lum.std() + 1e-6) * cd.std(0).mean() * 0.7 + cd.mean(0) * 1.08


def dusted(col, nor, rng, cover, n):
    m = sstep(-0.4, 0.9, band(rng, n, n / 6) * 0.7 + band(rng, n, 4) * 0.6 + cover * 1.4) * min(0.85, cover + 0.15)
    col = col * (1 - m[..., None]) + dust_tile(n) * m[..., None]
    nv = nor - 127.5; nv[..., :2] *= (1 - 0.6 * m[..., None]); return col, nv + 127.5


def atlas(name, quads, rng, n=1024):
    """2 x 2 atlas from scans, quads in order top-left, top-right, bottom-left, bottom-right (UV quadrants 0..3):
    (asset, res, crop, tint) or ('dust', i, cover) = quad i under a dust film."""
    h = n // 2
    C = np.zeros((n, n, 3), np.float32); N = np.zeros((n, n, 3), np.float32)
    got = []
    for i, q in enumerate(quads):
        if q[0] == 'dust':
            c, nr = dusted(got[q[1]][0], got[q[1]][1], rng, q[2], h)
        else:
            a, res, crop, tint = q
            c = load(scan(a, 'diff', res), h, crop); nr = load(scan(a, 'nor_gl', res), h, crop)
            if tint is not None: c = c * np.array(tint, np.float32)
        got.append((c, nr))
        r0, c0 = (i // 2) * h, (i % 2) * h
        C[r0:r0 + h, c0:c0 + h] = c; N[r0:r0 + h, c0:c0 + h] = nr
    return C, N


def save_pair(name, C, N):
    Image.fromarray(np.clip(C, 40, 225).astype(np.uint8)).save(os.path.join(TEX, name + '.jpg'), quality=88)
    Image.fromarray(np.clip(N, 0, 255).astype(np.uint8)).save(os.path.join(TEX, name + '_n.jpg'), quality=88)


def make_piece_textures():
    rng = np.random.default_rng(SEED + 2)
    # concrete: formwork faces (gravel_concrete, ~1 m crop), fractures (rock_embedded_concrete), each also dusted
    save_pair('concrete', *atlas('concrete', [('gravel_concrete', '2k', (0, 0, 1024, 1024), None), ('dust', 0, 0.6),
                                              ('rock_embedded_concrete', '2k', (512, 512, 1536, 1536), (1.1, 1.1, 1.16)),
                                              ('dust', 2, 0.6)], rng))
    # pebbles: the namaqualand_stones_01 scan's own texture (its UVs come with the scanned stones), toned to river
    # gravel from the concrete's aggregate and dusted
    pc = load(f'{CC0}/namaqualand_stones_01/2k/textures/namaqualand_stones_01_diff_2k.jpg', 1024)
    pn = load(f'{CC0}/namaqualand_stones_01/2k/textures/namaqualand_stones_01_nor_gl_2k.jpg', 1024)
    lum = pc.mean(2, keepdims=True); pc = lum + (pc - lum) * 0.55
    pc, pn = dusted(pc * 0.95, pn, rng, 0.35, 1024)
    save_pair('pebble', pc, pn)
    C, N = atlas('plaster', [('PaintedPlaster012', '2k', (0, 0, 512, 512), (1.05, 1.05, 1.03)),
                             ('painted_plaster_wall', '2k', (600, 600, 1112, 1112), None),
                             ('blue_plaster_weathered', '2k', (300, 900, 812, 1412), (1.0, 0.95, 0.93)),
                             ('plastered_wall_02', '2k', (1200, 1300, 1712, 1812), None)], rng)
    q = C[512:, :512]; ql = q.mean(2, keepdims=True); C[512:, :512] = ql + (q - ql) * 0.4   # faded blue-grey
    for (r0, c0) in ((0, 0), (0, 512), (512, 0)):                    # the paint fell through the dust cloud
        C[r0:r0 + 512, c0:c0 + 512], N[r0:r0 + 512, c0:c0 + 512] = dusted(
            C[r0:r0 + 512, c0:c0 + 512], N[r0:r0 + 512, c0:c0 + 512], rng, 0.2, 512)
    save_pair('plaster', C, N)
    # paper atlas: the torn page (Paper003, crumpled white, aged), a grey newsprint scrap (Paper002), a kraft bag
    # scrap (Paper004) and a second, dirtier piece of the page; dust settled over the half lying in the drift
    C, N = atlas('paper', [('Paper003', '1k', None, (0.72, 0.68, 0.60)), ('Paper002', '1k', None, (0.88, 0.86, 0.83)),
                           ('Paper004', '1k', None, (0.92, 0.9, 0.88)), ('Paper003', '1k', None, (0.86, 0.82, 0.74))], rng)
    row = np.mgrid[0:1024, 0:1024][0] % 512 / 512.0
    cover = 0.3 + 0.40 * sstep(0.3, 1.0, row + 0.25 * band(rng, 1024, 160))
    m = sstep(-0.2, 0.8, band(rng, 1024, 120) * 0.6 + band(rng, 1024, 4) * 0.5 + cover * 1.5) * cover
    C = C * (1 - m[..., None]) + dust_tile(1024) * 0.98 * m[..., None]
    save_pair('paper', C, N)
    # wood: one plank of the raw_plank_wall scan, grain along u
    box = (140, 170, 1340, 250)
    wc = load(scan('raw_plank_wall', 'diff'), (1024, 256), box); wl = wc.mean(2, keepdims=True)
    wc = (wl + (wc - wl) * 0.6) * 0.85                               # old painted-over frame wood, greyed
    wn = load(scan('raw_plank_wall', 'nor_gl'), (1024, 256), box)
    m = sstep(-0.3, 0.9, band(rng, 1024, 60)[:256] * 0.6 + band(rng, 1024, 3)[:256] * 0.6 + 0.5) * 0.55
    wc = wc * (1 - m[..., None]) + dust_tile(1024)[:256] * m[..., None]
    save_pair('wood', wc, wn)
    K.log('piece textures written')


# --------------------------------------------------------------------------------------------- geometry helpers
class Acc:
    """Collects the pieces of one material: shared vertices per piece, per-loop UVs."""
    def __init__(self, mat):
        self.mat = mat; self.v = []; self.f = []; self.uv = []

    def add_bm(self, bm, uvfn):
        b = len(self.v)
        bm.verts.index_update()
        self.v += [tuple(v.co) for v in bm.verts]
        for fc in bm.faces:
            self.f.append(tuple(b + v.index for v in fc.verts)); self.uv.append(uvfn(fc))

    def build(self, name, sharp=40):
        me = bpy.data.meshes.new(name); me.from_pydata(self.v, [], self.f)
        uvl = me.uv_layers.new(name='UVMap')
        uvl.data.foreach_set('uv', [c for uvs in self.uv for u in uvs for c in u])
        me.materials.append(K._mats[self.mat])
        me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
        me.validate(); me.update()
        if sharp: me.set_sharp_from_angle(angle=math.radians(sharp))
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        K.log(f'{name}: {len(me.vertices)} verts, {len(me.polygons)} faces')
        return ob


def quv(q, a, b):
    """(a, b) in 0..1 inside atlas quadrant q (0 top-left .. 3 bottom-right), kept off the quadrant's border."""
    u0, v0 = (q % 2) * 0.5, 0.5 - (q // 2) * 0.5
    return (u0 + 0.015 + 0.47 * min(max(a, 0.0), 1.0), v0 + 0.015 + 0.47 * min(max(b, 0.0), 1.0))


_disp = {}


def disp_img(asset):
    if asset not in _disp: _disp[asset] = load(scan(asset, 'disp', '1k'), 512, mode='L') / 255.0 - 0.5
    return _disp[asset]


def disp_at(img, p, n, scale, off):
    ax = max(range(3), key=lambda k: abs(n[k])); a, b = [(1, 2), (0, 2), (0, 1)][ax]
    s = img.shape[0]
    return float(img[int((p[b] / scale + off[1]) * s) % s, int((p[a] / scale + off[0]) * s) % s])


def refine(bm, emax):
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for _ in range(4):
        long = [e for e in bm.edges if e.calc_length() > emax]
        if not long: break
        bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])


def roughen(bm, fr, rng, asset, amp_frac, amp_flat, scale=0.25):
    img = disp_img(asset); off = rng.random(2); big = rng.random(2)
    bm.normal_update()
    mv = []
    for v in bm.verts:
        isf = any(fc[fr] for fc in v.link_faces); n = v.normal
        h = disp_at(img, v.co, n, scale, off) + 0.8 * disp_at(img, v.co, n, scale * 3.6, big)
        mv.append(n * h * (amp_frac if isf else amp_flat))
    for v, m in zip(bm.verts, mv): v.co += m
    bm.normal_update()


def cut(bm, fr, old, co, no, keep_inner=True):
    """Bisect and cap: the cap faces are fractures (fr = 1)."""
    for fc in bm.faces: fc[old] = 1
    r = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no,
                               clear_outer=keep_inner, clear_inner=not keep_inner)
    e = [g for g in r['geom_cut'] if isinstance(g, bmesh.types.BMEdge)]
    if e:
        bmesh.ops.holes_fill(bm, edges=e, sides=0)
        for fc in bm.faces:
            if fc[old] == 0: fc[fr] = 1


def fragment(rng, dims, ncuts, depth=(0.12, 0.45)):
    """A broken block: a box (its faces are the original surfaces) cut by random planes (the fractures, capped)."""
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * dims[0], v.co.y * dims[1], v.co.z * dims[2]))
    fr = bm.faces.layers.int.new('frac'); old = bm.faces.layers.int.new('old')
    for _ in range(ncuts):
        n = Vector(rng.normal(size=3)).normalized()
        ext = abs(n.x) * dims[0] / 2 + abs(n.y) * dims[1] / 2 + abs(n.z) * dims[2] / 2
        cut(bm, fr, old, n * ext * (1 - rng.uniform(*depth)), n)
    bm.normal_update()
    return bm, fr


def rest_matrix(rng, bm, tilt=4.0):
    """Rotate so the piece lies on its broadest hull face (how a fragment comes to rest), spin it, tilt a little."""
    tmp = bmesh.new()
    for v in bm.verts: tmp.verts.new(v.co)
    bmesh.ops.convex_hull(tmp, input=tmp.verts[:])
    tmp.normal_update()
    fa = sorted(((f.calc_area(), f.normal.copy()) for f in tmp.faces if f.is_valid), key=lambda t: -t[0])[:3]
    tmp.free()
    w = np.array([a for a, _ in fa]) ** 2; i = int(rng.choice(len(fa), p=w / w.sum()))
    q = fa[i][1].rotation_difference(Vector((0, 0, -1)))
    return (Matrix.Rotation(math.radians(rng.uniform(-tilt, tilt)), 4, 'X') @
            Matrix.Rotation(math.radians(rng.uniform(0, 360)), 4, 'Z') @ q.to_matrix().to_4x4())


def settle(bm, M, x, y, zbase):
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts[:])
    zmin = min(v.co.z for v in bm.verts)
    bmesh.ops.translate(bm, vec=Vector((x, y, zbase - zmin)), verts=bm.verts[:])
    bm.normal_update()


def box_uv_fn(fr, scale, size, rng, quads, ctr_of):
    """Planar UV along each face's main axis inside an atlas quadrant: (orig, frac, orig dusty, frac dusty);
    faces that look up take the dusty quadrants. The piece sits at a random spot inside the quadrant."""
    m = min(0.45, size / scale / 2 + 0.02)
    off = rng.uniform(m, 1 - m, 2)

    def fn(fc):
        n = fc.normal; f_ = bool(fc[fr]); up = n.z > 0.45
        q = quads[(1 if f_ else 0) + (2 if up else 0)]
        ax = max(range(3), key=lambda k: abs(n[k])); a, b = [(1, 2), (0, 2), (0, 1)][ax]
        c = ctr_of
        return [quv(q, off[0] + (l.vert.co[a] - c[a]) / scale, off[1] + (l.vert.co[b] - c[b]) / scale) for l in fc.loops]
    return fn


def centre(bm):
    return sum((v.co for v in bm.verts), Vector()) / max(1, len(bm.verts))


# ------------------------------------------------------------------------------------------------------ pieces
CQ = (0, 2, 1, 3)               # concrete / brick atlas: orig, frac, orig dusty, frac dusty


def build_concrete(P, rng):
    acc = Acc('concrete')
    for (x, y, s) in P['chunks']:
        dims = (s * rng.uniform(0.9, 1.25), s * rng.uniform(0.65, 0.95), s * rng.uniform(0.38, 0.6))
        bm, fr = fragment(rng, dims, int(rng.integers(8, 12)), (0.12, 0.5))
        refine(bm, s * 0.13)
        roughen(bm, fr, rng, 'rock_embedded_concrete', s * 0.1, s * 0.02)
        settle(bm, rest_matrix(rng, bm), x, y, 0.0003)
        acc.add_bm(bm, box_uv_fn(fr, 0.5, s * 1.3, rng, CQ, centre(bm)))
        bm.free()

    def crumb(x, y, s, sink):
        dims = (s * rng.uniform(0.8, 1.2), s * rng.uniform(0.55, 1.0), s * rng.uniform(0.35, 0.7))
        bm, fr = fragment(rng, dims, int(rng.integers(5, 9)), (0.15, 0.5))
        if s > 0.018:
            refine(bm, s * 0.35); roughen(bm, fr, rng, 'rock_embedded_concrete', s * 0.06, s * 0.01)
        zb = 0.0003 if sink is None else max(0.0003, dust_z(x, y) - dims[2] * sink)
        settle(bm, rest_matrix(rng, bm, tilt=10), x, y, zb)
        # a centimetre crumb would sample one dark aggregate stone of the fracture scan: small ones are dust-coated
        qs = CQ if s > 0.016 else ((1, 1, 1, 1) if rng.random() < 0.7 else (1, 3, 1, 3))
        acc.add_bm(bm, box_uv_fn(fr, 0.5, s * 1.3, rng, qs, centre(bm)))
        bm.free()
    for (cx, cy, s) in P['chunks']:                                  # spall thrown off round each chunk
        for _ in range(int(rng.integers(8, 15))):
            r = abs(rng.normal(0, 0.08)) + s * 0.6; a = rng.uniform(0, 2 * math.pi)
            x, y = float(np.clip(cx + r * math.cos(a), -1.42, 1.42)), float(np.clip(cy + r * math.sin(a), -1.42, 1.42))
            crumb(x, y, rng.uniform(0.005, 0.016), rng.uniform(0.3, 0.7))
    for _ in range(110):
        x, y = sample_xy(rng, 2.0); crumb(x, y, rng.uniform(0.014, 0.03), None)
    for _ in range(320):
        x, y = sample_xy(rng, 1.4); crumb(x, y, rng.uniform(0.005, 0.014), rng.uniform(0.3, 0.7))
    for _ in range(340):                                             # grit, also beyond the drift edges
        x, y = sample_xy(rng, 0.9, floor=0.012); crumb(x, y, rng.uniform(0.0025, 0.006), rng.uniform(0.2, 0.6))
    return acc.build('bits_concrete', sharp=55)


def scanned_stones(target_faces=110):
    """The five stones of the Poly Haven namaqualand_stones_01 scan, decimated, as (verts, faces, loop uvs) centred."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=f'{CC0}/namaqualand_stones_01/2k/namaqualand_stones_01_2k.gltf')
    new = [o for o in bpy.data.objects if o not in before]
    out = []
    for o in new:
        if o.type != 'MESH': continue
        md = o.modifiers.new('dec', 'DECIMATE'); md.ratio = min(1.0, target_faces / max(1, len(o.data.polygons)))
        deps = bpy.context.evaluated_depsgraph_get(); me = o.evaluated_get(deps).to_mesh()
        bm = bmesh.new(); bm.from_mesh(me); bm.transform(o.matrix_world)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        uvl = bm.loops.layers.uv.active
        c = centre(bm); ext = max(max(v.co[k] for v in bm.verts) - min(v.co[k] for v in bm.verts) for k in range(3))
        bm.verts.index_update()
        verts = [tuple((v.co - c) / ext) for v in bm.verts]
        faces = [tuple(v.index for v in f.verts) for f in bm.faces]
        uvs = [[tuple(l[uvl].uv) for l in f.loops] for f in bm.faces]
        out.append((verts, faces, uvs)); bm.free()
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    K.log('scanned stones:', [len(v) for v, _, _ in out])
    return out


def build_pebbles(P, rng):
    """Aggregate pebbles knocked out of the concrete: the scanned stones, each stretched, turned and sized differently."""
    acc = Acc('pebble')
    stones = scanned_stones()
    for k in range(150):
        x, y = sample_xy(rng, 1.3, floor=0.01)
        s = rng.uniform(0.008, 0.02) if k > 25 else rng.uniform(0.02, 0.038)
        verts, faces, uvs = stones[int(rng.integers(len(stones)))]
        bm = bmesh.new()
        sc = Vector((s * rng.uniform(0.75, 1.25), s * rng.uniform(0.7, 1.15), s * rng.uniform(0.6, 1.0)))
        R = Matrix.Rotation(rng.uniform(0, 6.283), 3, Vector(rng.normal(size=3)).normalized())
        vs = [bm.verts.new(R @ Vector((v[0] * sc.x, v[1] * sc.y, v[2] * sc.z))) for v in verts]
        fl = []
        for f, uv in zip(faces, uvs):
            try: fl.append((bm.faces.new([vs[i] for i in f]), uv))
            except ValueError: pass
        bm.normal_update()
        uvmap = {fc: uv for fc, uv in fl}
        sink = None if s > 0.02 else rng.uniform(0.2, 0.5)
        zb = 0.0003 if sink is None else max(0.0003, dust_z(x, y) - sc.z * sink)
        settle(bm, rest_matrix(rng, bm, tilt=8), x, y, zb)
        acc.add_bm(bm, lambda fc: uvmap.get(fc, [(0.5, 0.5)] * len(fc.verts)))
        bm.free()
    return acc.build('bits_pebble', sharp=0)


def crack_outline(rng, rx, ry, seg, nc=None):
    """A plaster piece's outline: a few straight-ish crack runs between corners, each wandering a little."""
    nc = nc or int(rng.integers(4, 8))
    angs = np.sort(rng.uniform(0, 2 * math.pi, nc))
    corners = [(math.cos(a) * rx * rng.uniform(0.7, 1.0), math.sin(a) * ry * rng.uniform(0.7, 1.0)) for a in angs]
    pts = []
    for i in range(nc):
        a, b = np.array(corners[i]), np.array(corners[(i + 1) % nc])
        L = np.linalg.norm(b - a); n = max(2, int(L / seg))
        nrm = np.array([-(b - a)[1], (b - a)[0]]) / (L + 1e-9)
        w = 0.0
        for k in range(n):
            t = k / n; w = 0.6 * w + rng.normal(0, 0.035 * L / math.sqrt(n))
            pts.append(tuple(a + (b - a) * t + nrm * w * math.sin(math.pi * t)))
    return pts


def slab(outline, thick, emax, warp):
    """Extrude an outline into a thin slab (layer 'part': 0 top, 1 side, 2 bottom), refine it, warp it."""
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, 0)) for x, y in outline]
    try:
        f0 = bm.faces.new(vs)
    except ValueError:
        bm.free(); return None, None
    part = bm.faces.layers.int.new('part')
    bm.faces.ensure_lookup_table(); f0 = bm.faces[0] if len(bm.faces) else None              # adding the layer can invalidate the python handle
    if f0 is None: bm.free(); return None, None
    bmesh.ops.triangulate(bm, faces=[f0], quad_method='BEAUTY', ngon_method='BEAUTY')
    if emax:
        for _ in range(3):
            long = [e for e in bm.edges if e.calc_length() > emax and not e.is_boundary]
            if not long: break
            bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=False)
            bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    for v in bm.verts: v.co.z = warp(v.co.x, v.co.y)
    bottoms = bm.faces[:]
    r = bmesh.ops.extrude_face_region(bm, geom=bm.faces[:], use_keep_orig=True)
    for f in bm.faces: f[part] = 1
    for g in r['geom']:
        if isinstance(g, bmesh.types.BMVert): g.co.z += thick
        elif isinstance(g, bmesh.types.BMFace): g[part] = 0
    for f in bottoms: f[part] = 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.normal_update()
    if len(bm.faces) and sum(f.normal.z * f.calc_area() for f in bm.faces if f[part] == 0) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:]); bm.normal_update()
    return bm, part


def build_plaster(P, rng):
    acc = Acc('plaster')

    def put(bm, part, x, y, rz, tilt, zb, paint, up, size, sc=0.25, off=None):
        m = min(0.45, size / sc / 2 + 0.02)
        off = off if off is not None else rng.uniform(m, 1 - m, 2)
        if not up: bmesh.ops.transform(bm, matrix=Matrix.Rotation(math.pi, 4, 'X'), verts=bm.verts[:])
        loc = {v: v.co.copy() for v in bm.verts}
        M = Matrix.Rotation(math.radians(rng.uniform(-tilt, tilt)), 4, 'Y') @ Matrix.Rotation(math.radians(rz), 4, 'Z')
        settle(bm, M, x, y, zb)

        def uvf(fc):
            p_ = fc[part]
            if p_ == 1:                                              # broken edge: raw plaster
                return [quv(3, off[0] + (loc[l.vert].x + loc[l.vert].y) * 0.5 / sc, 0.5 + loc[l.vert].z * 3 / sc)
                        for l in fc.loops]
            q = paint if (p_ == 0) == up else 3
            return [quv(q, off[0] + loc[l.vert].x / sc, off[1] + loc[l.vert].y / sc) for l in fc.loops]
        acc.add_bm(bm, uvf)
        bm.free()

    # ceiling plates: one slab each, cut into 2-4 pieces by the cracks it broke along, nudged apart where it landed
    for (x, y, s) in P['plates']:
        thick = rng.uniform(0.008, 0.014)
        outline = crack_outline(rng, s / 2, s / 2 * rng.uniform(0.6, 0.95), s / 9)
        cuts = [(Vector((rng.normal(0, s * 0.12), rng.normal(0, s * 0.12), 0)), Vector((math.cos(a), math.sin(a), 0)))
                for a in rng.uniform(0, math.pi, int(rng.integers(1, 3)))]
        paint = int(rng.integers(0, 3)); up = rng.random() < 0.65; rz = rng.uniform(0, 360)
        mm = s / 0.25 / 2 + 0.03; off = rng.uniform(mm, 1 - mm, 2)
        sag = rng.uniform(-0.15, 0.25)
        signs = [(a, b) for a in (1, -1) for b in ((1, -1) if len(cuts) > 1 else (0,))]
        for sg in signs:
            bm, part = slab(outline, thick, s / 7, lambda px_, py_: sag * (px_ * px_ + py_ * py_))
            if bm is None: continue
            for (co, nn), sgn in zip(cuts, sg):
                if sgn == 0: continue
                for fc in bm.faces: fc[part] += 10
                rr = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co,
                                            plane_no=nn * sgn, clear_outer=True)
                e = [g for g in rr['geom_cut'] if isinstance(g, bmesh.types.BMEdge)]
                if e: bmesh.ops.holes_fill(bm, edges=e, sides=0)
                for fc in bm.faces: fc[part] = fc[part] - 10 if fc[part] >= 10 else 1
            if len(bm.verts) < 6: bm.free(); continue
            c = centre(bm); c.z = 0
            push = c.normalized() * rng.uniform(0.004, 0.014) if c.length > 1e-4 else Vector()
            rot = Matrix.Rotation(math.radians(rng.uniform(-6, 6)), 4, 'Z')
            for v in bm.verts: v.co = (rot @ (v.co - c)) + c + push
            bm.normal_update()
            put(bm, part, x, y, rz, 2.5, max(0.0003, dust_z(x, y) - thick * 0.4), paint, up, s, off=off)
    # loose flakes on top of the dust, a few half buried
    for k in range(110):
        x, y = sample_xy(rng, 1.3, taken=P['taken'], gap=0.01)
        s = rng.uniform(0.008, 0.035) if k > 20 else rng.uniform(0.035, 0.06)
        th = rng.uniform(0.003, 0.008)
        outline = crack_outline(rng, s / 2, s / 2 * rng.uniform(0.5, 1.0), max(s / 6, 0.003), int(rng.integers(3, 6)))
        cu = rng.uniform(-2, 4)
        bm, part = slab(outline, th, s / 3 if s > 0.025 else 0, lambda px_, py_: cu * (px_ * px_ + py_ * py_))
        if bm is None: continue
        put(bm, part, x, y, rng.uniform(0, 360), 12, max(0.0003, dust_z(x, y) - th * rng.uniform(0, 0.6)),
            int(rng.integers(0, 3)), rng.random() < 0.6, s)
    # paint chips: thin, curled up at the edges
    for k in range(130):
        x, y = sample_xy(rng, 0.9, floor=0.015)
        s = rng.uniform(0.004, 0.014); cu = rng.uniform(6, 22)
        outline = crack_outline(rng, s / 2, s / 2 * rng.uniform(0.4, 0.9), max(s / 5, 0.0015), int(rng.integers(3, 6)))
        bm, part = slab(outline, 0.0006, s / 3, lambda px_, py_: cu * (px_ * px_ + 0.4 * py_ * py_))
        if bm is None: continue
        put(bm, part, x, y, rng.uniform(0, 360), 20, max(0.0002, dust_z(x, y) - 0.0004), int(rng.integers(0, 3)),
            rng.random() < 0.7, s)
    return acc.build('bits_plaster', sharp=50)


def build_paper(P, rng):
    acc = Acc('paper')

    def sheet(x, y, rz, W, Hh, nx, ny, seedk, lift, quad):
        r2 = np.random.default_rng(seedk)

        def walk(n, amp):
            w, out = 0.0, []
            for _ in range(n): w = 0.8 * w + r2.uniform(-amp, amp); out.append(w)
            return out
        wa, wb = walk(nx + 1, 0.03), walk(ny + 1, 0.025)
        tear = [Hh * (0.66 + 0.06 * math.sin(i * 0.25 + seedk) + wa[i] + r2.uniform(-0.006, 0.006)) for i in range(nx + 1)]
        side = [W * (0.88 + 0.5 * wb[j] + r2.uniform(-0.005, 0.005)) for j in range(ny + 1)]
        wc, wd = walk(nx + 1, 0.02), walk(ny + 1, 0.02)
        bot = [Hh * (0.03 + abs(wc[i]) + r2.uniform(0, 0.006)) for i in range(nx + 1)]      # torn all round
        left = [W * (0.03 + abs(wd[j]) + r2.uniform(0, 0.006)) for j in range(ny + 1)]
        folds = [(r2.uniform(0, W), r2.uniform(0, Hh), r2.uniform(0, math.pi), r2.uniform(0.08, 0.22)) for _ in range(5)]
        ca, sa = math.cos(math.radians(rz)), math.sin(math.radians(rz))
        bm = bmesh.new(); uvs = {}
        grid = []
        for j in range(ny + 1):
            rowv = []
            for i in range(nx + 1):
                fx, fy = i / nx, j / ny
                lx, ly = left[j] + fx * (side[j] - left[j]), bot[i] + fy * (tear[i] - bot[i])
                h = 0.0
                for (px_, py_, a, k) in folds:                      # creases where it was crumpled and flattened
                    d = (lx - px_) * math.sin(a) - (ly - py_) * math.cos(a)
                    h += k * max(0.0, 0.012 - abs(d)) * 0.4 + 0.0012 * math.exp(-(d / 0.01) ** 2)
                h += lift(lx / W, ly / Hh)
                wx, wy = lx - W / 2, ly - Hh / 2
                X, Y = x + wx * ca - wy * sa, y + wx * sa + wy * ca
                v = bm.verts.new((X, Y, dust_z(X, Y) + 0.0009 + h))
                uvs[(round(X, 6), round(Y, 6))] = quv(quad, lx / W, ly / Hh)
                rowv.append(v)
            grid.append(rowv)
        for j in range(ny):
            for i in range(nx):
                bm.faces.new([grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]])
        r = bmesh.ops.extrude_face_region(bm, geom=bm.faces[:], use_keep_orig=True)
        for g in r['geom']:
            if isinstance(g, bmesh.types.BMVert): g.co.z -= 0.0003
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        acc.add_bm(bm, lambda fc: [uvs.get((round(l.vert.co.x, 6), round(l.vert.co.y, 6)), (0.5, 0.5)) for l in fc.loops])
        bm.free()
    x, y, rz = P['paper']
    sheet(x, y, rz, 0.21, 0.30, 26, 36, 11, lambda u, v: 0.2 * max(0, u - 0.75) ** 2 + 0.03 * max(0, v - 0.55), 0)
    for i, (x, y, rz, W, Hh, q) in enumerate(P['scraps']):
        cu = rng.uniform(0.01, 0.04)
        sheet(x, y, rz, W, Hh, 12, 14, 12 + i, lambda u, v, cu=cu: cu * max(0, 0.35 - u) + 0.01 * max(0, v - 0.7), q)
    return acc.build('bits_paper', sharp=0)


def build_wood(P, rng):
    acc = Acc('wood')
    for (x, y, rz, L, W, T, seedk) in P['splinter']:
        r2 = np.random.default_rng(seedk)
        bm = bmesh.new(); N = 16

        def strip(f0, f1, w0, t0, yoff, bend, taper):
            rings = []
            for i in range(N + 1):
                g = i / N; xx = (f0 + (f1 - f0) * g) * L
                w = w0 * (1 - taper * g ** 1.5) * (1 + 0.08 * r2.uniform(-1, 1))
                t = t0 * (1 - 0.6 * taper * g ** 1.5)
                yc = yoff + bend * g ** 2 * L
                rings.append([bm.verts.new((xx, yc - w / 2, 0)), bm.verts.new((xx, yc + w / 2, 0)),
                              bm.verts.new((xx, yc + w / 2 * 0.85, t)), bm.verts.new((xx, yc - w / 2 * 0.85, t))])
            for i in range(N):
                a, b = rings[i], rings[i + 1]
                for k in range(4): bm.faces.new([a[k], b[k], b[(k + 1) % 4], a[(k + 1) % 4]])
            bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
        strip(0.0, 0.62, W, T, 0.0, 0.01, 0.15)                      # the body, broken butt at x = 0
        strip(0.55, 1.0, W * 0.55, T * 0.8, -W * 0.2, -0.05, 0.9)    # slivers split off along the grain
        strip(0.58, 0.9, W * 0.4, T * 0.6, W * 0.25, 0.07, 0.95)
        for v in bm.verts:
            if v.co.x < 1e-4: v.co.x += r2.uniform(-0.008, 0.004)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        loc = {v: v.co.copy() for v in bm.verts}
        M = Matrix.Rotation(math.radians(rz), 4, 'Z') @ Matrix.Rotation(math.radians(r2.uniform(-2, 2)), 4, 'X')
        settle(bm, M, x, y, 0.0)
        dz = max(dust_z(v.co.x, v.co.y) - 0.006 - v.co.z for v in bm.verts)      # rests on the drift, half sunk
        for v in bm.verts: v.co.z += max(dz, 0.0) + 0.0003
        bm.normal_update()

        def uvf(fc):
            n = fc.normal; out = []
            for l in fc.loops:
                p = loc[l.vert]
                if abs(n.z) > 0.6: out.append((0.05 + p.x / 1.1, 0.5 + p.y / 0.08))
                else: out.append((0.05 + p.x / 1.1, 0.2 + p.z / 0.08 + (0.45 if n.y > 0 else 0)))
            return out
        acc.add_bm(bm, uvf)
        bm.free()
    return acc.build('bits_wood', sharp=40)


# ------------------------------------------------------------------------------------------------------ the decal
G = 128


def build_dust():
    f = field(); A = f['alpha']; ts = f['ts']
    cs = DN // G
    amax = A.reshape(G, cs, G, cs).max(axis=(1, 3))
    keep = amax > 0.3
    k2 = keep.copy()
    k2[1:] |= keep[:-1]; k2[:-1] |= keep[1:]; k2[:, 1:] |= keep[:, :-1]; k2[:, :-1] |= keep[:, 1:]
    for r, c in ((0, 0), (0, G - 1), (G - 1, 0), (G - 1, G - 1)): k2[r, c] = True        # pin the 3 m footprint
    vid = {}; verts = []; faces = []

    def V(i, j):
        if (i, j) not in vid:
            x = -HALF + SIZE * i / G; y = HALF - SIZE * j / G
            r = min(DN - 1, int(j * cs)); c = min(DN - 1, int(i * cs))
            vid[(i, j)] = len(verts); verts.append((x, y, 0.0015 + DH * float(ts[r, c])))
        return vid[(i, j)]
    for j in range(G):
        for i in range(G):
            if k2[j, i]: faces.append((V(i, j + 1), V(i + 1, j + 1), V(i + 1, j), V(i, j)))
    me = bpy.data.meshes.new('dust'); me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        for li in p.loop_indices:
            x, y, _ = verts[me.loops[li].vertex_index]
            uvl.data[li].uv = ((x + HALF) / SIZE, (y + HALF) / SIZE)
    me.materials.append(K._mats['dust'])
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.validate(); me.update()
    ob = bpy.data.objects.new('dust', me); bpy.context.collection.objects.link(ob)
    K.log('dust decal: %d verts, %d faces' % (len(verts), len(faces)))
    return ob


def main():
    field()
    P = plan()
    fpath = os.path.join(TEX, '_field.npz')
    if '--keep-tex' in sys.argv and os.path.exists(fpath):
        a = np.load(fpath)['f'].astype(np.float32); field().update(alpha=a[0], ts=a[1])
    else:
        make_dust(P); make_piece_textures()
    if '--tex-only' in sys.argv: return
    K.start()
    T = lambda n: 'Art/hq_textures/debris_floor/' + n
    K.material('dust', alb=T('dust.png'), nrm=T('dust_n.jpg'), rough=0.95, cutout=True)
    for k, r in (('concrete', 0.92), ('pebble', 0.85), ('plaster', 0.9), ('paper', 0.85), ('wood', 0.8)):
        K.material(k, alb=T(k + '.jpg'), nrm=T(k + '_n.jpg'), rough=r)
    rng = np.random.default_rng(SEED + 30)
    obs = [build_dust(), build_concrete(P, rng), build_pebbles(P, rng), build_plaster(P, rng), build_paper(P, rng),
           build_wood(P, rng)]
    if '--no-ao' not in sys.argv:
        K.bake_ao(obs, samples=16, distance=0.05, strength=0.65)
        # the decal's own AO comes out black under its thin grid (cells far apart, pieces on them): its contact shading
        # is already in the albedo, so it stays white
        ca = obs[0].data.color_attributes['Col']
        ca.data.foreach_set('color', [1.0] * (4 * len(ca.data)))
    for o in obs: K.log(o.name, 'top', round(max((o.matrix_world @ v.co).z for v in o.data.vertices), 4))
    size = K.finish(NAME, obs)
    K.log('size', size)


if __name__ == '__main__':
    main()
