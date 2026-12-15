# furn_war_cables_hanging: electrical cables and a broken light fitting hanging from a rocket-damaged ceiling.
# Top (z = 1.4) is the ceiling plane; the model is placed with its base 1.4 m below the ceiling.
#
# Round 2 (STYLE.md): every surface is a CC0 scan from /home/claude/cc0 (Poly Haven / ambientCG):
#   ceiling paint + bare gypsum   ceiling_interior (graded to the block's cream paint where painted)
#   brick jack-arch vault         damaged_plaster (brick with plaster remnants: a Tehran "tirche" ceiling)
#   soot                          burned_ground_01 (straw filtered out), only as a darkening layer
#   cable sheaths / cores         modular_electric_cables (its scanned grey PVC, graded to white / black / colours)
#   steel joist flange            ambientCG Rust004
#   lamp holder + pull chain      pull_chain_light_socket (scanned model, a chunk broken off its plate)
#   bulb                          lightbulb_01 (scanned model, glass envelope smashed to a jagged collar)
# Procedural noise only drives masks (where paint flaked, where soot spread, the ragged outline).
# The cables are a position-based rope simulation: inextensible, with bending memory from a rest shape that has
# kinks where they were bent in their chases, pinned in the hole or in torn chases, colliding with the ceiling and
# each other, settling under gravity.
# Run: /home/claude/bvenv/bin/python Art/hq/build_cables_hanging.py            (build + export)
#      /home/claude/bvenv/bin/python Art/hq/build_cables_hanging.py preview    (Cycles views, separate run)
import os, sys, math, random, shutil
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import bpy, bmesh
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from mathutils import Vector, Matrix

NAME = 'furn_war_cables_hanging'
TEX = os.path.join(K.ROOT, 'Art', 'hq_textures', 'cables_hanging')
CC = '/home/claude/cc0/assets/'
CEIL = 1.4
C = np.array([0.02, 0.02])          # hole centre (xy)
random.seed(11)


def angnoise(seed, terms=10, amp=1.0, kmin=2):
    r = random.Random(seed)
    cs = [(k, amp * r.uniform(0.3, 1.0) / k ** 0.9, r.uniform(0, 6.283)) for k in range(kmin, kmin + terms)]
    return lambda th: sum(a * np.sin(k * th + p) for k, a, p in cs)


# ------------------------------------------------------------------ the shape of the damage (shared by mesh, texture, sim)
_hn = angnoise(101, 12, 0.16); _wn = angnoise(102, 8, 1.0); _sn = angnoise(103, 6, 1.0)
_on = angnoise(104, 14, 0.07)
CRACKS = [0.55, 1.9, 2.75, 4.1, 5.35]                       # radial crack angles: the sheet steps across them
_cro = random.Random(105); CROFF = [_cro.uniform(-0.006, 0.006) for _ in CRACKS]


def r_hole(th):      # the open hole (cables come out of it)
    th = np.asarray(th, dtype=np.float64)
    e = 1.0 / np.sqrt((np.cos(th) / 0.175) ** 2 + (np.sin(th) / 0.125) ** 2)
    return e * (1 + _hn(th))


def r_ring(th):      # outer edge of the broken plaster pieces = inner edge of the intact (sagging) sheet
    th = np.asarray(th, dtype=np.float64)
    return r_hole(th) + 0.075 + 0.03 * _wn(th)


def r_out(th):       # the mesh's outer edge (the texture's alpha cuts the visible outline inside it)
    th = np.asarray(th, dtype=np.float64)
    return 1.0 / np.sqrt((np.cos(th) / 0.575) ** 2 + (np.sin(th) / 0.365) ** 2) * (1 + _on(th) * 0.3)


def sag(th):         # how far the sheet hangs down at its inner edge, with steps across the radial cracks
    th = np.asarray(th, dtype=np.float64) % (2 * math.pi)
    s = 0.030 + 0.008 * _sn(th)
    for a, o in zip(CRACKS, CROFF):
        s = s + np.where(th > a, o, 0.0)
    s = s - sum(CROFF) * th / (2 * math.pi)                  # keep it continuous through 2*pi
    return np.clip(s, 0.021, 0.05)


def z_sheet(x, y):
    dx, dy = np.asarray(x) - C[0], np.asarray(y) - C[1]
    th = np.arctan2(dy, dx); r = np.hypot(dx, dy)
    rc, ro = r_ring(th), r_out(th)
    t = np.clip((r - rc) / (ro - rc), 0, 1)
    return CEIL - 0.0035 - sag(th) * (1 - t) ** 2.2


def z_ceiling(x, y):
    """What a cable can't rise above: the vault in the hole, the broken pieces' underside, the sheet outside."""
    dx, dy = np.asarray(x) - C[0], np.asarray(y) - C[1]
    th = np.arctan2(dy, dx); r = np.hypot(dx, dy)
    zs = z_sheet(x, y)
    return np.where(r < r_hole(th), CEIL - 0.001, np.where(r < r_ring(th), CEIL - 0.004 - sag(th), zs))


CHASES = {'A': [(0.46, -0.18), (0.33, -0.15), (0.21, -0.12)], 'G': [(-0.47, 0.15), (-0.35, 0.12), (-0.19, 0.08)]}


# ------------------------------------------------------------------ textures from scans
def load(p, mode='RGB'):
    return np.asarray(Image.open(CC + p).convert(mode), dtype=np.float32) / 255.0


def fbm(h, w, beta=2.0, seed=0):
    r = np.random.default_rng(seed)
    f = np.fft.rfft2(r.standard_normal((h, w)))
    fy = np.fft.fftfreq(h)[:, None]; fx = np.fft.rfftfreq(w)[None, :]
    k = np.sqrt(fx * fx + fy * fy); k[0, 0] = 1
    f /= k ** (beta / 2); f[0, 0] = 0
    n = np.fft.irfft2(f, s=(h, w))
    return (n - n.min()) / (n.max() - n.min())


def tiled(img, X, Y, tile_m, off=(0.0, 0.0)):
    """Sample a (tileable) scan at world coordinates X, Y (metres) with tile_m metres per repeat (bilinear)."""
    h, w = img.shape[:2]
    u = ((X + off[0]) / tile_m) % 1.0 * w; v = ((-(Y + off[1])) / tile_m) % 1.0 * h
    u0 = np.floor(u).astype(int); v0 = np.floor(v).astype(int); fu = (u - u0)[..., None]; fv = (v - v0)[..., None]
    u1 = (u0 + 1) % w; v1 = (v0 + 1) % h; u0 %= w; v0 %= h
    return (img[v0, u0] * (1 - fu) * (1 - fv) + img[v0, u1] * fu * (1 - fv) + img[v1, u0] * (1 - fu) * fv + img[v1, u1] * fu * fv)


def nmix(a, b, m):
    """Blend two OpenGL normal maps (0..1 encoded) by mask m, renormalised."""
    va = a * 2 - 1; vb = b * 2 - 1
    v = va * (1 - m[..., None]) + vb * m[..., None]
    v /= np.linalg.norm(v, axis=2, keepdims=True) + 1e-6
    return v * 0.5 + 0.5


def save(a, name, q=90, alpha=None, folder=None):
    a8 = (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
    p = os.path.join(folder or TEX, name)
    if alpha is not None:
        Image.fromarray(np.dstack([a8, (np.clip(alpha, 0, 1) * 255).astype(np.uint8)])).save(p, optimize=True)
    else:
        Image.fromarray(a8).save(p, quality=q)


def seg_dist(X, Y, pts):
    d = np.full(X.shape, 1e9)
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        vx, vy = x1 - x0, y1 - y0; L2 = vx * vx + vy * vy
        t = np.clip(((X - x0) * vx + (Y - y0) * vy) / L2, 0, 1)
        d = np.minimum(d, np.hypot(X - x0 - t * vx, Y - y0 - t * vy))
    return d


def smooth(a, r):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), np.float32) / 255


def grade_paint(bare, mean):
    """The block's cream emulsion: the ceiling scan graded (its own relief and blotches kept, contrast eased)."""
    return np.array([0.80, 0.775, 0.715]) * (1 + 0.75 * (bare / mean - 1))


CX0, CX1, CY0, CY1 = -0.60, 0.60, -0.38, 0.38       # ceiling texture covers this rectangle (world metres)


def make_textures():
    if os.path.isdir(TEX): shutil.rmtree(TEX)
    os.makedirs(TEX)
    W, H = 2048, 1298
    pxm = W / (CX1 - CX0)
    xs = CX0 + (np.arange(W) + 0.5) / pxm; ys = CY1 - (np.arange(H) + 0.5) / pxm
    X, Y = np.meshgrid(xs, ys)
    dx, dy = X - C[0], Y - C[1]; TH = np.arctan2(dy, dx); R = np.hypot(dx, dy)
    d_ring = R - r_ring(TH)

    ci = load('ceiling_interior/2k/ceiling_interior_diff_2k.jpg'); ci_n = load('ceiling_interior/2k/ceiling_interior_nor_gl_2k.jpg')
    dp = load('damaged_plaster/2k/damaged_plaster_diff_2k.jpg'); dp_n = load('damaged_plaster/2k/damaged_plaster_nor_gl_2k.jpg')
    bg = Image.open(CC + 'burned_ground_01/2k/burned_ground_01_diff_2k.jpg').convert('L').filter(ImageFilter.MinFilter(7))
    bg = np.asarray(bg.filter(ImageFilter.GaussianBlur(2)), np.float32) / 255
    bg = (bg - bg.min()) / (bg.max() - bg.min())

    # ceiling_interior: bare gypsum as scanned; the cream emulsion = the same scan graded
    bare = tiled(ci, X, Y, 1.25)
    mean = ci.reshape(-1, 3).mean(0)
    paint = grade_paint(bare, mean)
    nrm = tiled(ci_n, X, Y, 1.25)
    # paint flaking off around the hole, crisp flake edges (mask from noise and distance, the surfaces from scans)
    fl = fbm(H, W, 2.3, 1)
    flake = ((fl * 0.55 + np.clip(1 - d_ring / 0.19, 0, 1) * 0.65) > 0.72).astype(np.float32)
    flake = smooth(flake, 0.7)
    lip = np.clip(smooth(flake, 2.5) - flake, 0, 1)          # shadowed edge of the paint film
    alb = paint * (1 - flake[..., None]) + bare * 0.93 * flake[..., None]
    alb *= (1 - 0.35 * lip[..., None])
    # chases: grooves the cables were plastered into, ripped open; the groove shows the brick/mortar scan
    groove = np.zeros_like(X)
    for k, pts in CHASES.items():
        gp = [(x, y) for x, y in pts] + [tuple(C + (np.array(pts[-1]) - C) * 0.5)]
        g = seg_dist(X, Y, gp)
        wob = 0.008 * (fbm(H, W, 2.0, 7 if k == 'A' else 8) - 0.5)
        groove = np.maximum(groove, np.clip((0.017 + wob - g) / 0.004, 0, 1))
    groove = smooth(groove, 1.0)
    grv = tiled(dp, X, Y, 1.5, (0.3, 0.1)) * 0.62
    alb = alb * (1 - groove[..., None]) + grv * groove[..., None]
    gs = smooth(groove, 3) * 6.0                              # groove walls in the normal map (from the mask's slope)
    gx = (np.roll(gs, -1, 1) - np.roll(gs, 1, 1)); gy = (np.roll(gs, -1, 0) - np.roll(gs, 1, 0))
    gn = np.dstack([gx, -gy, np.ones_like(gx)]); gn /= np.linalg.norm(gn, axis=2, keepdims=True)
    nrm = nmix(nrm, gn * 0.5 + 0.5, np.clip(groove * 1.5 + np.abs(gx) * 2, 0, 1))
    nrm = nmix(nrm, tiled(dp_n, X, Y, 1.5, (0.3, 0.1)), groove * 0.8)
    alb *= (1 - 0.3 * np.clip(smooth(groove, 4) - groove, 0, 1)[..., None])
    # radial cracks from the hole out across the sheet
    cr = Image.new('L', (W, H), 0); cd = ImageDraw.Draw(cr)
    rr = random.Random(9)
    def px(x, y): return ((x - CX0) * pxm, (CY1 - y) * pxm)
    for a in CRACKS + [rr.uniform(0, 6.28) for _ in range(4)]:
        x, y = C[0] + float(r_ring(a)) * math.cos(a), C[1] + float(r_ring(a)) * math.sin(a)
        L = rr.uniform(0.12, 0.33); pts = [px(x, y)]; b = a
        for _ in range(int(L / 0.006)):
            b += rr.gauss(0, 0.22); x += 0.006 * math.cos(b); y += 0.006 * math.sin(b); pts.append(px(x, y))
        cd.line(pts, fill=255, width=2)
    crk = np.asarray(cr, np.float32) / 255
    alb *= (1 - 0.45 * smooth(crk, 0.6)[..., None])
    cs = smooth(crk, 1.5) * 3
    cx_ = np.roll(cs, -1, 1) - np.roll(cs, 1, 1); cy_ = np.roll(cs, -1, 0) - np.roll(cs, 1, 0)
    cn = np.dstack([-cx_, cy_, np.ones_like(cx_)]); cn /= np.linalg.norm(cn, axis=2, keepdims=True)
    nrm = nmix(nrm, cn * 0.5 + 0.5, np.clip(smooth(crk, 1.5) * 3, 0, 1))
    # soot: smoke out of the hole, spreading in plumes, heavier toward +x (where it drifted)
    plume = fbm(H, W, 2.0, 3)
    reach = 0.07 + 0.12 * plume + 0.05 * np.clip(np.cos(TH - 0.3), 0, 1)
    soot = np.clip(1 - np.maximum(d_ring + 0.05, 0) / reach, 0, 1) ** 1.3
    soot *= 0.55 + 0.45 * fbm(H, W, 1.6, 4)
    soot = np.clip(soot * 1.15, 0, 0.92)
    sootc = tiled(np.dstack([bg] * 3), X, Y, 1.0) * np.array([0.13, 0.12, 0.11]) + 0.03
    alb = alb * (1 - soot[..., None]) + sootc * soot[..., None]
    # the visible outline of the patch: ragged, cut with alpha (the room's own ceiling shows outside it)
    rho = np.sqrt((X / 0.52) ** 2 + (Y / 0.335) ** 2)
    alpha = ((rho + 0.22 * (fbm(H, W, 2.2, 5) - 0.5) + 0.05 * (fbm(H, W, 1.0, 6) - 0.5)) < 1.0).astype(np.float32)
    alpha = np.maximum(alpha, (d_ring < 0.12).astype(np.float32))
    alb = np.clip(alb, 0.03, 0.9)
    save(alb, 'ceiling.png', alpha=alpha)
    save(nrm, 'ceiling_n.jpg')

    # bare gypsum (broken edges and the pieces' backs): the scan as is, a little lighter
    save(np.clip(ci[:1024, :1024] * 1.12, 0, 0.9), 'plaster.jpg')
    save(ci_n[:1024, :1024], 'plaster_n.jpg')
    # the vault above the plaster: brick with plaster remnants, sooted (seen in the hole); covers the hole's box
    V = 1024; vx = np.linspace(-0.32, 0.36, V); vy = np.linspace(0.30, -0.26, V)
    VX, VY = np.meshgrid(vx, vy)
    vault = tiled(dp, VX, VY, 1.5, (0.6, 0.35))
    vr = np.hypot(VX - C[0], VY - C[1])
    vs = np.clip(0.55 + 0.45 * fbm(V, V, 1.8, 12) - vr * 0.6, 0.2, 0.95)
    vsc = tiled(np.dstack([bg] * 3), VX, VY, 1.0, (0.4, 0.2)) * np.array([0.11, 0.10, 0.09]) + 0.025
    vault = vault * 0.8 * (1 - vs[..., None]) + vsc * vs[..., None]
    save(np.clip(vault, 0.025, 0.9), 'vault.jpg')
    save(tiled(dp_n, VX, VY, 1.5, (0.6, 0.35)), 'vault_n.jpg')
    # the steel joist's bottom flange: rust scan, sooted
    rs = load('Rust004/2K-JPG/Rust004_2K-JPG_Color.jpg')[:1024, :1024] * 0.55
    save(rs, 'rust.jpg'); save(load('Rust004/2K-JPG/Rust004_2K-JPG_NormalGL.jpg')[:1024, :1024], 'rust_n.jpg')

    # cable sheaths: a clean field of the scanned grey PVC (modular_electric_cables), mirrored into a seamless tile
    # (x along the cable: 0.456 m per repeat; y around: 0.342 m per repeat)
    mc = Image.open(CC + 'modular_electric_cables/2k/textures/modular_electric_cables_diff_2k.jpg').convert('RGB')
    mn = Image.open(CC + 'modular_electric_cables/2k/textures/modular_electric_cables_nor_gl_2k.jpg').convert('RGB')
    box = (240, 1300, 880, 1780)
    def mirror4(im, is_n=False):
        a = np.asarray(im, np.float32) / 255
        if is_n:
            fx = a[:, ::-1].copy(); fx[..., 0] = 1 - fx[..., 0]
            top = np.hstack([a, fx]); fy = top[::-1].copy(); fy[..., 1] = 1 - fy[..., 1]
        else:
            top = np.hstack([a, a[:, ::-1]]); fy = top[::-1]
        return np.vstack([top, fy])
    def rs_(a, size): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).resize(size, Image.LANCZOS), np.float32) / 255
    pvc = rs_(mirror4(mc.crop(box)), (1024, 768)); pvn = rs_(mirror4(mn.crop(box), True), (1024, 768))
    rel = pvc / pvc.reshape(-1, 3).mean(0)                    # the scan's own scuffs and scratches, mean 1
    ci_m = ci.reshape(-1, 3).mean(0)                          # blast dust: the gypsum scan itself, graded grey-beige
    dust = rs_(ci, (1024, 768)) / ci_m * np.array([0.66, 0.63, 0.58])
    df = fbm(768, 1024, 1.5, 21)[..., None]
    for nm, col, dd in (('pvc_grey', (0.42, 0.42, 0.41), 0.20), ('pvc_white', (0.78, 0.77, 0.74), 0.13),
                        ('pvc_black', (0.075, 0.075, 0.08), 0.32), ('conduit', (0.55, 0.54, 0.52), 0.18)):
        a = np.array(col) * (1 + 0.8 * (rel - 1))
        k = dd * (0.25 + 1.6 * df ** 1.6)
        save(np.clip(a * (1 - k) + dust * k, 0.03, 0.9), nm + '.jpg')
    save(pvn, 'pvc_n.jpg')
    # single-core insulation: four rows (red, blue, yellow/green, black), x along (0.456 m), the same scan graded
    rows = []
    small = rs_(pvc, (512, 128)); relS = small / small.reshape(-1, 3).mean(0)
    dust = rs_(dust, (512, 128))
    vv = (np.arange(128) / 128)[:, None, None]
    for col in ((0.52, 0.09, 0.06), (0.10, 0.20, 0.45), None, (0.07, 0.07, 0.075)):
        if col is None:
            stripe = (((vv * 2) % 1.0) > 0.55).astype(np.float32)
            base = np.array([0.70, 0.60, 0.12]) * (1 - stripe) + np.array([0.12, 0.42, 0.16]) * stripe
        else:
            base = np.array(col)
        rows.append(base * (1 + 0.7 * (relS - 1)) * 0.9 + dust * 0.08)
    save(np.clip(np.vstack(rows), 0.03, 0.9), 'cores.jpg')
    # bare copper: ambientCG Metal035 (scanned copper), dulled and tarnished a little; 512 px is plenty for wire ends
    cu = load('Metal035/1K-JPG/Metal035_1K-JPG_Color.jpg'); lum = cu.mean(2, keepdims=True)
    cu = cu * 0.8 * (1 - 0.25 * (1 - lum / lum.mean()))
    save(np.asarray(Image.fromarray((np.clip(cu, 0, 1) * 255).astype(np.uint8)).resize((512, 512), Image.LANCZOS)) / 255.0, 'copper.jpg')
    save(np.asarray(Image.open(CC + 'Metal035/1K-JPG/Metal035_1K-JPG_NormalGL.jpg').convert('RGB').resize((512, 512))) / 255.0, 'copper_n.jpg')
    # scanned models' own textures (copied, JPEG as published)
    for f in ('pull_chain_light_socket/1k/textures/pull_chain_light_socket_diff_1k.jpg',
              'pull_chain_light_socket/1k/textures/pull_chain_light_socket_nor_gl_1k.jpg',
              'lightbulb_01/1k/textures/lightbulb_01_diff_1k.jpg', 'lightbulb_01/1k/textures/lightbulb_01_nor_gl_1k.jpg',
              'modular_electric_cables/1k/textures/modular_electric_cables_boxes_diff_1k.jpg',
              'modular_electric_cables/1k/textures/modular_electric_cables_boxes_nor_gl_1k.jpg'):
        im = Image.open(CC + f).convert('RGB')                     # small props: 512 px keeps the .glb small
        im.resize((512, 512), Image.LANCZOS).save(os.path.join(TEX, os.path.basename(f)), quality=90)


# ------------------------------------------------------------------ rope simulation (position based dynamics)
class Rope:
    def __init__(self, name, rest, r, mat, kb=0.3, kb4=0.1, pins=(0,), step=0.01, row=None, kb8=0.0, ks=0.0):
        """pins: indices held where the rest shape puts them, or a dict index -> target the pin moves to."""
        P = np.array(rest, dtype=np.float64)
        seg = np.linalg.norm(np.diff(P, axis=0), axis=1); s = np.concatenate([[0], np.cumsum(seg)])
        n = max(3, int(round(s[-1] / step)) + 1); t = np.linspace(0, s[-1], n)
        self.rest = np.stack([np.interp(t, s, P[:, i]) for i in range(3)], 1)
        self.name, self.r, self.mat, self.kb, self.kb4, self.kb8, self.row = name, r, mat, kb, kb4, kb8, row
        self.ks = ks                   # shape matching stiffness: how well it keeps the curves it was set in
        self.pins = pins if isinstance(pins, dict) else {i: None for i in pins}
        self.L = s[-1]


def simulate(ropes, colliders=(), steps=950, sub=8, iters=3, log=K.log, collide=True):
    off = []; n = 0
    for rp in ropes: off.append(n); n += len(rp.rest)
    X = np.concatenate([rp.rest for rp in ropes]); P = X.copy()
    rad = np.concatenate([np.full(len(rp.rest), rp.r) for rp in ropes])
    owner = np.concatenate([np.full(len(rp.rest), k) for k, rp in enumerate(ropes)])
    idx_in = np.concatenate([np.arange(len(rp.rest)) for rp in ropes])
    w = np.ones(n)
    pin_i, pin_a, pin_b = [], [], []
    th_i, th_p, th_l = [], [], []
    for o, rp in zip(off, ropes):
        m = len(rp.rest)
        s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(rp.rest, axis=0), axis=1))])
        for i, tgt in rp.pins.items():
            i = i % m
            pin_i.append(o + i); pin_a.append(rp.rest[i]); pin_b.append(rp.rest[i] if tgt is None else tgt); w[o + i] = 0
        for i in rp.pins:
            i = i % m
            for j in range(m):
                if abs(j - i) > 1: th_i.append(o + j); th_p.append(o + i); th_l.append(abs(s[j] - s[i]) * 1.002)
    pin_i = np.array(pin_i, int); pin_a = np.array(pin_a); pin_b = np.array(pin_b)
    th_i = np.array(th_i, int); th_p = np.array(th_p, int); th_l = np.array(th_l)

    def batches(gap, k_of):
        out = []
        for g in range(2):
            a, b, rl, kk = [], [], [], []
            for o, rp in zip(off, ropes):
                m = len(rp.rest)
                for i in range(m - gap):
                    if (i % (2 * gap)) // gap == g:
                        a.append(o + i); b.append(o + i + gap)
                        rl.append(np.linalg.norm(rp.rest[i + gap] - rp.rest[i])); kk.append(k_of(rp))
            out.append((np.array(a, int), np.array(b, int), np.array(rl), np.array(kk)))
        return out
    st = batches(1, lambda rp: 1.0)
    b2 = batches(2, lambda rp: rp.kb)
    b4 = batches(4, lambda rp: rp.kb4)
    b8 = batches(8, lambda rp: rp.kb8)
    # bending memory by local shape matching (distance constraints alone have no stiffness near straight): every
    # window of 11 particles is pulled toward its rest shape, rigidly rotated to best fit where it is now
    wi, wa = [], []
    for o, rp in zip(off, ropes):
        m = len(rp.rest); h = min(5, (m - 1) // 2)
        if rp.ks <= 0 or h < 2: continue
        for c in range(h, m - h, 2):
            wi.append(np.arange(o + c - h, o + c + h + 1)); wa.append(rp.ks)
    hw = 0
    if wi:
        hw = max(len(a) for a in wi)
        wi = [np.pad(a, (0, hw - len(a)), mode='edge') for a in wi]
        WI = np.array(wi); WA = np.array(wa)[:, None, None]
        RQ = X[WI] - X[WI].mean(1, keepdims=True)
        cnt = np.bincount(WI.ravel(), minlength=n).astype(np.float64); cnt[cnt == 0] = 1

    def shape_match():
        Xw = X[WI]; xc = Xw.mean(1, keepdims=True)
        A = np.einsum('wki,wkj->wij', Xw - xc, RQ)
        U, S_, Vt = np.linalg.svd(A)
        dt_ = np.sign(np.linalg.det(U @ Vt)); U[:, :, 2] *= dt_[:, None]
        Rm = U @ Vt
        goal = xc + np.einsum('wij,wkj->wki', Rm, RQ)
        D = np.zeros_like(X); np.add.at(D, WI.ravel(), ((goal - Xw) * WA).reshape(-1, 3))
        X[:] += D / cnt[:, None] * free[:, None]

    def solve(bs):
        for a, b, rl, kk in bs:
            if not len(a): continue
            d = X[b] - X[a]; L = np.linalg.norm(d, axis=1) + 1e-9
            ws = w[a] + w[b]; ok = ws > 0
            c = np.where(ok, (L - rl) / (L * np.where(ok, ws, 1)) * kk, 0)[:, None] * d
            X[a] += w[a][:, None] * c; X[b] -= w[b][:, None] * c

    def tether():
        if not len(th_i): return
        d = X[th_i] - X[th_p]; L = np.linalg.norm(d, axis=1) + 1e-9
        over = L > th_l
        if over.any():
            k = np.where(over, th_l / L, 1.0)[:, None]
            np.add.at(X, th_i[over], (X[th_p] + d * k - X[th_i])[over] * 0.5)

    dt = 1 / 60 / sub
    g = np.array([0, 0, -9.81]) * dt * dt
    free = (w > 0)
    for s in range(steps):
        f = min(1.0, s / (steps * 0.35)); f = f * f * (3 - 2 * f)
        damp = (0.97 if s < steps - 200 else 0.8) ** (1 / sub)
        tgt = pin_a + (pin_b - pin_a) * f
        for k in range(sub):
            V = (X - P) * damp; P = X.copy(); X += V + g * free[:, None]
            zc = None
            for it in range(iters):
                solve(st); solve(b2); solve(b4); solve(b8)
                if hw: shape_match()
                X[pin_i] = tgt
                tether(); solve(st)
                X[pin_i] = tgt
            zc = z_ceiling(X[:, 0], X[:, 1]) - rad
            X[:, 2] = np.where(free, np.minimum(X[:, 2], zc), X[:, 2])
            for cc, cr in colliders:             # the hanging box and lamp holder: cables slide round them
                d = X - cc; dl = np.linalg.norm(d, axis=1) + 1e-9; lim = cr + rad
                ins = free & (dl < lim)
                if ins.any(): X[ins] = cc + d[ins] * (lim[ins] / dl[ins])[:, None]
        if collide and s > steps * 0.25 and s % 4 == 0:
            D = X[:, None, :] - X[None, :, :]; dist = np.linalg.norm(D, axis=2) + 1e-9
            lim = rad[:, None] + rad[None, :] + 0.0005
            near = (dist < lim) & ((owner[:, None] != owner[None, :]) | (np.abs(idx_in[:, None] - idx_in[None, :]) > 3))
            np.fill_diagonal(near, False)
            if near.any():
                push = np.where(near, (lim - dist) / dist * 0.5, 0)[..., None] * D
                dx = (push.sum(1) * free[:, None]) * 0.5
                X += dx; P += dx * 0.7
    for o, rp in zip(off, ropes):
        rp.pts = X[o:o + len(rp.rest)].copy()
    errs = []
    for rp in ropes:
        d = np.linalg.norm(np.diff(rp.pts, axis=0), axis=1); r = np.linalg.norm(np.diff(rp.rest, axis=0), axis=1)
        errs.append((np.max(np.abs(d - r) / r), rp.name))
    log('sim: %d particles, worst stretch %.2f%% (%s)' % (n, max(errs)[0] * 100, max(errs)[1]))


def chaikin(P, n=1):
    for _ in range(n):
        Q = [P[0]]
        for a, b in zip(P[:-1], P[1:]): Q += [0.75 * a + 0.25 * b, 0.25 * a + 0.75 * b]
        Q.append(P[-1]); P = np.array(Q)
    return P


def resample(P, step):
    P = np.asarray(P, dtype=np.float64)
    seg = np.linalg.norm(np.diff(P, axis=0), axis=1); s = np.concatenate([[0], np.cumsum(seg)])
    n = max(2, int(math.ceil(s[-1] / step)) + 1); t = np.linspace(0, s[-1], n)
    return np.stack([np.interp(t, s, P[:, i]) for i in range(3)], 1), s[-1]


def tube(name, pts, r, mat, step=0.006, res=3, period=0.456, row=None, period_v=0.342, caps=True, radii=None):
    """A tube along pts (curve bevel -> mesh). UVs: u = metres along / period, v = metres around / period_v
    (row: the cores atlas, 4 rows)."""
    P, L = resample(pts, step)
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '3D'
    cu.bevel_depth = r; cu.bevel_resolution = res; cu.use_fill_caps = caps; cu.twist_mode = 'MINIMUM'
    sp = cu.splines.new('POLY'); sp.points.add(len(P) - 1); sp.use_smooth = True
    for k, (p, q) in enumerate(zip(sp.points, P)):
        p.co = (q[0], q[1], q[2], 1.0)
        if radii is not None: p.radius = radii(k * L / (len(P) - 1))
    cu.materials.append(K._mats[mat])
    ob = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(ob)
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.convert(target='MESH')
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    uv = me.uv_layers[0].data
    circ = 2 * math.pi * r
    for d in uv:
        u, v = d.uv
        u *= L / period; v *= circ / period_v
        if row is not None: v = (3 - row + (v % 1.0) * 0.98 + 0.01) / 4.0
        d.uv = (u, v)
    for p in me.polygons: p.use_smooth = True
    return ob


def polyline(ctrl, step=0.004, round_r=2):
    """Resampled polyline through ctrl with its corners only slightly rounded (kinks stay kinks)."""
    P, _ = resample(np.array(ctrl, dtype=np.float64), step)
    for _ in range(round_r): P[1:-1] = (P[:-2] + P[1:-1] * 2 + P[2:]) / 4
    return P


def fan(name, end, t, rows, seed, lens=(0.04, 0.09), r=0.0016):
    """Cores out of a stripped sheath end: splayed, drooping; the last 6-15 mm bare copper."""
    rr = random.Random(seed); t = Vector(t).normalized(); E = Vector(end)
    a = t.orthogonal().normalized(); b = t.cross(a).normalized()
    out = []
    for n, row in enumerate(rows):
        ph = 2 * math.pi * n / len(rows) + rr.uniform(-0.5, 0.5)
        l = a * math.cos(ph) + b * math.sin(ph)
        Li = rr.uniform(*lens); g = Vector((0, 0, -1))
        side = l * rr.uniform(0.006, 0.02); curl = l.cross(t) * rr.uniform(-0.012, 0.012)
        ctrl = [E - t * 0.012, E + t * 0.004 + l * 0.0015, E + t * Li * 0.4 + side * 0.5 + g * Li * 0.08,
                E + t * Li * 0.8 + side + curl * 0.5 + g * Li * 0.25, E + t * Li + side * 1.15 + curl + g * Li * 0.45]
        P = polyline([tuple(c) for c in ctrl], 0.002, 3)
        P, L = resample(P, 0.002)
        bare = rr.uniform(0.006, 0.015)
        cut = max(2, int(len(P) * (L - bare) / L))
        out.append(tube(f'{name}_core{n}', P[:cut + 1], r, 'cores', step=0.003, res=1, row=row))
        out.append(tube(f'{name}_cu{n}', P[cut - 1:], r * 0.45, 'copper', step=0.002, res=1))
    return out


def twin(name, pts, r, rows=(0, 1), turn=0.8):
    """Figure-8 twin flex: two cores side by side along pts, the pair twisting slowly (one turn per `turn` metres)."""
    P, L = resample(pts, 0.004)
    T = np.gradient(P, axis=0); T /= np.linalg.norm(T, axis=1, keepdims=True)
    n = np.cross(T[0], [0.0, 0.0, 1.0]); n /= np.linalg.norm(n)
    off = []
    for k in range(len(P)):
        n = n - np.dot(n, T[k]) * T[k]; n /= np.linalg.norm(n)
        ph = 2 * math.pi * (k * L / (len(P) - 1)) / turn
        off.append(n * math.cos(ph) + np.cross(T[k], n) * math.sin(ph))
    off = np.array(off) * r * 0.98
    return [tube(f'{name}_{row}', P + off * sg, r, 'cores', step=0.004, res=2, row=row) for row, sg in zip(rows, (1, -1))]


def plaster_lump(name, ctr, tg, size, seed):
    """An irregular lump of chase plaster still gripping a cable (centre ctr, long axis along the cable)."""
    rr = random.Random(seed)
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
    terms = [(Vector((rr.uniform(-1, 1), rr.uniform(-1, 1), rr.uniform(-1, 1))).normalized() * rr.uniform(2, 6),
              rr.uniform(0, 6.28), rr.uniform(0.04, 0.12)) for _ in range(9)]
    flat = Vector((rr.uniform(-1, 1), rr.uniform(-1, 1), rr.uniform(-1, 1))).normalized()
    for v in bm.verts:
        d = v.co.copy(); k = 1.0
        for kv, ph, a in terms: k += a * math.sin(kv.dot(d) + ph)
        if d.dot(flat) > 0.35: k *= 0.35 / d.dot(flat) + 0.15            # a broken flat face where it split off
        v.co = d * k
    t = Vector(tg).normalized(); a = t.orthogonal().normalized(); b = t.cross(a)
    Mr = Matrix((a * size[1], b * size[2], t * size[0])).transposed()
    for v in bm.verts: v.co = Mr @ v.co + Vector(ctr)
    bm.normal_update()
    uvl = bm.loops.layers.uv.new('UVMap')
    for f in bm.faces:
        nx, ny, nz = (abs(c) for c in f.normal)
        for l in f.loops:
            co = l.vert.co
            l[uvl].uv = (co.y / 0.3, co.z / 0.3) if nx >= max(ny, nz) else ((co.x / 0.3, co.z / 0.3) if ny >= nz else (co.x / 0.3, co.y / 0.3))
    for f in bm.faces: f.smooth = False
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    me.materials.append(K._mats['plaster'])
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


# ------------------------------------------------------------------ geometry helpers
def loose_parts(me):
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    seen, parts = set(), []
    for f in bm.faces:
        if f.index in seen: continue
        stack, comp = [f], []
        while stack:
            q = stack.pop()
            if q.index in seen: continue
            seen.add(q.index); comp.append(q.index)
            for e in q.edges:
                for h in e.link_faces:
                    if h.index not in seen: stack.append(h)
        parts.append(comp)
    bm.free()
    return parts


def delete_faces(ob, keep_fn):
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.faces.ensure_lookup_table()
    dead = [f for f in bm.faces if not keep_fn(f)]
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    bm.to_mesh(ob.data); bm.free(); ob.data.update()


def import_gltf(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    obs = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in obs if o.type == 'MESH']
    for o in meshes:
        o.data.transform(o.matrix_world); o.parent = None; o.matrix_world = Matrix.Identity(4)
    for o in obs:
        if o.type != 'MESH': bpy.data.objects.remove(o)
    return meshes


def retex(ob, mapping):
    """Swap imported materials for ours (by name substring)."""
    me = ob.data
    for i, m in enumerate(me.materials):
        for k, v in mapping.items():
            if m and k in m.name: me.materials[i] = K._mats[v]; break


# ------------------------------------------------------------------ the cables
def turtle(p0, d0, pieces, seed=0, step=0.004):
    """A cable's rest shape as a run of arcs: pieces of (length m, bend degrees, bend-plane roll degrees); a short
    piece with a big bend is a kink. Small random wander on top so no two runs are alike."""
    rr = random.Random(seed)
    p = np.array(p0, dtype=np.float64); d = np.array(d0, dtype=np.float64); d /= np.linalg.norm(d)
    up = np.array([0.0, 0.0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0.0, 0.0])
    n = np.cross(d, up); n /= np.linalg.norm(n)
    pts = [p.copy()]
    for L, bend, roll in pieces:
        roll = math.radians(roll); n = n * math.cos(roll) + np.cross(d, n) * math.sin(roll)
        k = max(1, int(L / step)); dth = math.radians(bend) / k
        for _ in range(k):
            ax = n + np.cross(d, n) * rr.gauss(0, 0.15)
            ax -= np.dot(ax, d) * d; ax /= np.linalg.norm(ax)
            d = d * math.cos(dth) + np.cross(ax, d) * math.sin(dth); d /= np.linalg.norm(d)
            n = n - np.dot(n, d) * d; n /= np.linalg.norm(n)
            p = p + d * (L / k); pts.append(p.copy())
    return np.array(pts)


def make_ropes(box_ports, box_dirs, term, pJ):
    def hp(fx, fy):          # a point up inside the hole, as fractions of the hole's radius
        th = math.atan2(fy, fx); r = math.hypot(fx, fy) * float(r_hole(th))
        return np.array([C[0] + r * math.cos(th), C[1] + r * math.sin(th), CEIL - 0.004])
    ropes = []
    dn = [0, 0, -1]
    # A: grey 3-core NYM, 10.5 mm, still plastered into its chase at the far end, ripped out down its length and
    #    hanging in a deep loop back up into the hole; a hard kink where it turned the corner into the junction box
    eA = np.array(list(CHASES['A'][0]) + [float(z_sheet(*CHASES['A'][0])) - 0.004])
    pA = hp(0.35, -0.55)
    restA = polyline(chaikin(np.array([eA, eA + [-0.16, 0.04, -0.01], eA + [-0.30, 0.06, -0.2], [0.33, -0.15, 0.72],
                                       [0.24, -0.16, 0.62], [0.16, -0.12, 0.80], pA + [0.06, -0.03, -0.25], pA]), 4))
    ropes.append(Rope('A', restA, 0.0052, 'pvc_grey', kb=0.9, kb4=0.7, kb8=0.45, pins=(0, -1), ks=0.5))
    # G: grey 9 mm from the other chase: along it toward the hole, a kink where it left the chase, sweeping bends
    #    from its old route, the stripped end hooked up
    eG = np.array(list(CHASES['G'][0]) + [float(z_sheet(*CHASES['G'][0])) - 0.0035])
    restG = turtle(eG, [1, -0.25, 0], [(0.10, 3, 0), (0.03, -75, 0), (0.22, 50, 90), (0.25, -70, 30), (0.2, 60, 60),
                                        (0.14, 130, 10)], seed=1)
    ropes.append(Rope('G', restG, 0.0045, 'pvc_grey', kb=0.85, kb4=0.6, kb8=0.4, pins=(0, 1), ks=0.55))
    # B: white 2-core flex, free, two old fold kinks and a curled end
    pB = hp(0.25, 0.55)
    restB = turtle(pB, [0.15, 0.1, -1], [(0.14, 25, 0), (0.02, 70, 160), (0.22, -30, 40), (0.02, 60, 90),
                                         (0.25, 35, 30), (0.16, 140, -30)], seed=2)
    ropes.append(Rope('B', restB, 0.0036, 'pvc_white', kb=0.7, kb4=0.45, kb8=0.25, pins=(0,), ks=0.4))
    # D: black flex, 6 mm, long, free; it came down twisted round B (one and a half turns), then its own kinks
    pD = hp(-0.05, 0.65)
    PB, LB = resample(restB, 0.004)
    sB = np.linspace(0, LB, len(PB))
    hel = []
    for k in range(len(PB)):
        if 0.06 < sB[k] < 0.42:
            tng = PB[min(k + 1, len(PB) - 1)] - PB[max(k - 1, 0)]; tng /= np.linalg.norm(tng)
            a_ = np.cross(tng, [1.0, 0, 0]); a_ /= np.linalg.norm(a_); b_ = np.cross(tng, a_)
            ph = (sB[k] - 0.06) / 0.36 * 3 * math.pi
            hel.append(PB[k] + (a_ * math.cos(ph) + b_ * math.sin(ph)) * 0.0075)
    last = hel[-1]; dl = hel[-1] - hel[-4]
    tail = turtle(last, dl, [(0.12, 50, 120), (0.02, 80, 0), (0.25, -40, 70), (0.2, 60, -20), (0.12, 90, 40)], seed=3)
    restD = polyline([pD, pD + [-0.01, 0.0, -0.04]] + hel[::4] + list(tail[3:]), 0.004, 1)
    ropes.append(Rope('D', restD, 0.003, 'pvc_black', kb=0.6, kb4=0.35, kb8=0.2, pins=(0,), ks=0.35))
    # H: a short black stub, cut off, curling out sideways (held by its first two points: it leaves the hole stiffly)
    pH = hp(0.62, -0.25)
    restH = turtle(pH, [0.3, -0.1, -1], [(0.05, 50, 0), (0.12, 60, 20)], seed=4)
    ropes.append(Rope('H', restH, 0.0028, 'pvc_black', kb=0.8, kb4=0.5, pins=(0, 1), ks=0.7))
    # E: grey corrugated conduit (how single cores are run in plaster here), broken off, stiff, hanging askew
    pE = hp(-0.55, -0.35)
    restE = polyline([pE, pE + [-0.02, -0.02, -0.08], pE + [-0.06, -0.07, -0.22], pE + [-0.07, -0.13, -0.36]])
    ropes.append(Rope('E', restE, 0.0085, 'conduit', kb=0.95, kb4=0.85, kb8=0.7, pins=(0, 1), ks=0.9))
    # J, K, L: the junction box hangs on J (taut), K loops from its side port back up into the hole, L is cut short
    for nm, p0, tgt, slack, r_, extra in (('J', pJ, box_ports[0], 1.008, 0.0042, None),
                                         ('K', hp(-0.3, -0.75), box_ports[1], 1.0, 0.0038, 'loop')):
        if extra == 'loop':
            rest = polyline(chaikin(np.array([p0, p0 + [0.0, -0.02, -0.25], tgt + [0.10, -0.06, -0.14], tgt + [0.05, -0.02, -0.03],
                                              tgt]), 4))
        else:
            rest = polyline([p0, (p0 + tgt) / 2 + np.array([0.01, 0.0, 0.0]), tgt], 0.004, 0)
            rest = p0 + (rest - p0) * (np.linalg.norm(tgt - p0) * slack / resample(rest, 0.01)[1])
        rp = Rope(nm, rest, r_, 'pvc_grey', kb=0.7, kb4=0.45, kb8=0.25, ks=0.3 if nm == 'J' else 0.45)
        dv = box_dirs[0 if nm == 'J' else 1]
        rp.pins = {0: p0, -1: tgt, -2: tgt + dv * 0.01}
        ropes.append(rp)
    restL = turtle(box_ports[2], box_dirs[2], [(0.03, 0, 0), (0.08, 40, 30), (0.1, -30, 80), (0.08, 90, 0)], seed=5)
    ropes.append(Rope('L', restL, 0.0038, 'pvc_grey', kb=0.8, kb4=0.55, kb8=0.3, pins=(0, 1, 2), ks=0.55))
    # T: the lamp's red/blue twin flex, taut (it carries the lamp) down to where its two cores split
    pT = hp(0.42, -0.55)
    split = (term[0] + term[1]) / 2 + np.array([0.0, 0.0, 0.07])
    restT = polyline([pT, (pT + split) / 2 + np.array([0.004, 0, 0]), split], 0.004, 0)
    restT = pT + (restT - pT) * (np.linalg.norm(split - pT) * 1.004 / resample(restT, 0.01)[1])
    rpT = Rope('T', restT, 0.0035, 'cores', kb=0.2, kb4=0.06, ks=0.08); rpT.pins = {0: pT, -1: split}
    ropes.append(rpT)
    return ropes


# ================================================================== build
def build():
    make_textures()
    K.start()
    T = lambda f: 'Art/hq_textures/cables_hanging/' + f
    K.material('ceiling', alb=T('ceiling.png'), nrm=T('ceiling_n.jpg'), rough=0.9, cutout=True)
    K.material('plaster', alb=T('plaster.jpg'), nrm=T('plaster_n.jpg'), rough=0.95)
    K.material('vault', alb=T('vault.jpg'), nrm=T('vault_n.jpg'), rough=0.95)
    K.material('rust', alb=T('rust.jpg'), nrm=T('rust_n.jpg'), rough=0.8, metal=0.3)
    for k in ('pvc_grey', 'pvc_white', 'pvc_black', 'conduit'):
        K.material(k, alb=T(k + '.jpg'), nrm=T('pvc_n.jpg'), rough=0.7)
    K.material('cores', alb=T('cores.jpg'), nrm=T('pvc_n.jpg'), rough=0.5)
    K.material('copper', alb=T('copper.jpg'), nrm=T('copper_n.jpg'), metal=1.0, rough=0.4)
    K.material('jbox', alb=T('modular_electric_cables_boxes_diff_1k.jpg'), nrm=T('modular_electric_cables_boxes_nor_gl_1k.jpg'), rough=0.6)
    K.material('socket', alb=T('pull_chain_light_socket_diff_1k.jpg'), nrm=T('pull_chain_light_socket_nor_gl_1k.jpg'), rough=0.4)
    K.material('bulb_base', alb=T('lightbulb_01_diff_1k.jpg'), nrm=T('lightbulb_01_nor_gl_1k.jpg'), rough=0.35, metal=0.6)
    K.material('glass', color=(0.30, 0.32, 0.31, 1), rough=0.05)
    objs = []
    cuv = lambda x, y: ((x - CX0) / (CX1 - CX0), (y - CY0) / (CY1 - CY0))

    # --- the intact but sagging sheet of ceiling plaster (only its painted underside: z can't pass 1.4 above it)
    NA, NR = 180, 20
    TH = np.linspace(0, 2 * math.pi, NA, endpoint=False)
    rc, ro = r_ring(TH), r_out(TH)
    sm = K.Mesh()
    grid = []
    for i, th in enumerate(TH):
        col = []
        for k in range(NR):
            t = (k / (NR - 1)) ** 1.6
            r = rc[i] + (ro[i] - rc[i]) * t
            x, y = C[0] + r * math.cos(th), C[1] + r * math.sin(th)
            col.append((x, y, float(z_sheet(x, y))))
        grid.append(col)
    for i in range(NA):
        j = (i + 1) % NA
        for k in range(NR - 1):
            q = [grid[i][k], grid[j][k], grid[j][k + 1], grid[i][k + 1]]          # facing down
            sm.face(q, [cuv(p[0], p[1]) for p in q], 'ceiling', True)
    # its broken inner edge: raw gypsum up to the vault
    for i in range(NA):
        j = (i + 1) % NA
        a, b = grid[i][0], grid[j][0]
        q = [a, (a[0], a[1], CEIL - 0.0005), (b[0], b[1], CEIL - 0.0005), b]
        u0, u1 = i * 0.006 / 0.4, (i + 1) * 0.006 / 0.4
        sm.face(q, [(u0, 0), (u0, (CEIL - a[2]) / 0.4), (u1, (CEIL - b[2]) / 0.4), (u1, 0)], 'plaster', False)
    objs.append(sm.build('sheet'))

    # --- the vault seen through the hole and the joist's bottom flange across it
    vm = K.Mesh()
    ring = [(C[0] + (rc[i] + 0.012) * math.cos(th), C[1] + (rc[i] + 0.012) * math.sin(th)) for i, th in enumerate(TH)]
    vuv = lambda x, y: ((x + 0.32) / 0.68, (y + 0.26) / 0.56)
    for i in range(NA):
        j = (i + 1) % NA
        q = [(C[0], C[1], CEIL), (ring[j][0], ring[j][1], CEIL), (ring[i][0], ring[i][1], CEIL)]
        vm.face(q, [vuv(p[0], p[1]) for p in q], 'vault')
    vm.box(-0.27, 0.30, 0.035, 0.105, CEIL - 0.0065, CEIL - 0.0003, 'rust', uv=('tile', 0.35), skip=('+z',))
    objs.append(vm.build('vault', bevel=0.0015))

    # --- broken plaster pieces between the hole and the sheet: some gone, most hinged down, one hanging
    rr = random.Random(21)
    cuts = [0.0]
    while cuts[-1] < 2 * math.pi - 0.45:
        cuts.append(cuts[-1] + rr.uniform(0.42, 0.95))
    cuts[-1] = 2 * math.pi
    states = ['hinge', 'gone', 'hinge', 'drop', 'hinge', 'gone', 'hinge', 'hinge', 'gone', 'hinge', 'hinge']
    for ci in range(len(cuts) - 1):
        a0, a1 = cuts[ci], cuts[ci + 1]
        stt = states[ci % len(states)]
        if stt == 'gone': continue
        n = max(4, int((a1 - a0) / 0.03))
        ths = np.linspace(a0, a1, n)
        inner = []
        for t in ths:
            r = float(r_hole(t)) + rr.uniform(-0.006, 0.006)
            inner.append((C[0] + r * math.cos(t), C[1] + r * math.sin(t)))
        outer = [(C[0] + float(r_ring(t)) * math.cos(t), C[1] + float(r_ring(t)) * math.sin(t)) for t in ths]
        def side(t):
            pts = []
            for f in (0.33, 0.66):
                r = float(r_hole(t)) * (1 - f) + float(r_ring(t)) * f
                tt = t + rr.uniform(-0.04, 0.04)
                pts.append((C[0] + r * math.cos(tt), C[1] + r * math.sin(tt)))
            return pts
        poly = outer + side(a1)[::-1] + inner[::-1] + side(a0)
        zb = CEIL - 0.004 - float(sag((a0 + a1) / 2))
        thick = 0.017 + rr.uniform(0, 0.005)
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new('UVMap')
        vb = [bm.verts.new((x, y, zb + rr.uniform(-0.002, 0.002))) for x, y in poly]
        vt = [bm.verts.new((x, y, zb + thick)) for x, y in poly]
        fb = bm.faces.new(vb[::-1]); ft = bm.faces.new(vt)
        for k in range(len(poly)):
            bm.faces.new([vb[k], vb[(k + 1) % len(poly)], vt[(k + 1) % len(poly)], vt[k]])
        bmesh.ops.triangulate(bm, faces=[fb, ft])
        bm.normal_update()
        for f in bm.faces:
            down = f.normal.z < -0.5; up = f.normal.z > 0.5
            f.material_index = 0 if down else 1
            for l in f.loops:
                co = l.vert.co
                if down: l[uvl].uv = cuv(co.x, co.y)
                elif up: l[uvl].uv = (co.x / 0.4, co.y / 0.4)
                else: l[uvl].uv = ((co.x + co.y) / 0.4, co.z / 0.4)
        me = bpy.data.meshes.new(f'piece{ci}'); bm.to_mesh(me); bm.free()
        me.materials.append(K._mats['ceiling']); me.materials.append(K._mats['plaster'])
        ob = bpy.data.objects.new(f'piece{ci}', me); bpy.context.collection.objects.link(ob)
        # hinge: about the chord of its outer edge, at the top of the piece, swinging down into the hole
        h0 = Vector((outer[0][0], outer[0][1], zb + thick)); h1 = Vector((outer[-1][0], outer[-1][1], zb + thick))
        ax = (h1 - h0).normalized()
        mid = Vector((sum(p[0] for p in inner) / len(inner), sum(p[1] for p in inner) / len(inner), h0.z))
        ang = {'hinge': rr.uniform(9, 38), 'drop': 68}[stt]
        Rm = Matrix.Rotation(math.radians(ang), 4, ax)
        if (Rm.to_3x3() @ (mid - h0)).z > 0: Rm = Matrix.Rotation(-math.radians(ang), 4, ax)
        me.transform(Matrix.Translation(h0) @ Rm @ Matrix.Translation(-h0))
        objs.append(ob)

    # --- lamp: the scanned porcelain pull-chain holder, torn off the ceiling (a chunk broken off its plate),
    #     with the scanned bulb, its envelope smashed, hanging plate-up on its two wires
    sock = import_gltf(CC + 'pull_chain_light_socket/1k/pull_chain_light_socket_1k.gltf')
    base = [o for o in sock if not o.name.endswith('_chain')][0]; chain = [o for o in sock if o.name.endswith('_chain')][0]
    for o in sock: retex(o, {'pull_chain': 'socket'})
    nv0 = len(base.data.vertices)
    cutter = bpy.data.meshes.new('cutter')
    bmc = bmesh.new(); bmesh.ops.create_icosphere(bmc, subdivisions=3, radius=0.028)
    cr_ = random.Random(31)
    for v in bmc.verts:
        v.co *= 1 + cr_.uniform(-0.18, 0.18); v.co.z *= 1.6
        v.co += Vector((0.052, 0.018, -0.006))
    bmc.to_mesh(cutter); bmc.free()
    cob = bpy.data.objects.new('cutter', cutter); bpy.context.collection.objects.link(cob)
    uvc = cutter.uv_layers.new(name='UVMap')
    for d in uvc.data: d.uv = (0.735 + cr_.uniform(-0.02, 0.02), 0.71 + cr_.uniform(-0.02, 0.02))
    cutter.materials.append(K._mats['socket'])
    bo = base.modifiers.new('break', 'BOOLEAN'); bo.operation = 'DIFFERENCE'; bo.object = cob; bo.solver = 'EXACT'
    try: bo.material_mode = 'TRANSFER'
    except Exception: pass
    K.apply_all([base]); bpy.data.objects.remove(cob)
    K.log('socket boolean: verts', nv0, '->', len(base.data.vertices))
    bulb = import_gltf(CC + 'lightbulb_01/1k/lightbulb_01_1k.gltf')[0]
    retex(bulb, {'glass': 'glass', 'base': 'bulb_base'})
    br = random.Random(41)
    spikes = [(br.uniform(0, 6.28), br.uniform(0.3, 0.6), br.uniform(0.012, 0.03)) for _ in range(4)]
    def cut_h(x, y):
        th = math.atan2(y, x); h = 0.019 + 0.003 * math.sin(th * 7 + 1)
        for a0, wdt, hh in spikes:
            dd = abs((th - a0 + math.pi) % (2 * math.pi) - math.pi)
            if dd < wdt: h = max(h, 0.019 + hh * (1 - dd / wdt) ** 0.7)
        return h
    parts = loose_parts(bulb.data)
    envelope = set(max(parts, key=len))
    fil = [p for p in parts if len(p) == 584]
    snapped = set(fil[0]) if fil else set()
    def keep(f):
        c = f.calc_center_median()
        if f.index in envelope: return c.z < cut_h(c.x, c.y)
        if f.index in snapped: return c.x > -0.004
        return True
    delete_faces(bulb, keep)
    sd = bulb.modifiers.new('solid', 'SOLIDIFY'); sd.thickness = 0.0007; sd.offset = 0
    K.apply_all([bulb])
    bulb.data.transform(Matrix.Translation((0, 0, -0.0402)) @ Matrix.Rotation(math.pi, 4, 'X'))
    lamp_parts = [base, bulb]
    LR = K.Mt(rx=11, ry=-7, rz=35)
    for o in lamp_parts: o.data.transform(LR)
    # the pull chain hangs plumb from where it leaves the holder
    top = max((v.co for v in chain.data.vertices), key=lambda c: c.z).copy()
    attach = LR @ top
    chain.data.transform(Matrix.Translation(attach) @ K.Mt(rz=35, rx=2) @ Matrix.Translation(-top))
    lamp_parts.append(chain)
    lo = min(v.co.z for o in lamp_parts for v in o.data.vertices)
    LAMP = Vector((0.115, -0.105, -lo))
    for o in lamp_parts: o.data.transform(Matrix.Translation(LAMP))
    objs += lamp_parts
    term = [np.array(LAMP + LR.to_3x3() @ Vector((sx * 0.012, 0.0, 0.002))) for sx in (-1, 1)]

    # --- junction box: the scanned grey surface box (modular_electric_cables' cable_box_3way), torn off the ceiling,
    #     its cable stubs cut away at the glands; it hangs on cable J from its top gland, K leaves its side, L its bottom
    mec = import_gltf(CC + 'modular_electric_cables/1k/modular_electric_cables_1k.gltf')
    jb = [o for o in mec if o.name.startswith('cable_box_3way')][0]
    for o in mec:
        if o is not jb: bpy.data.objects.remove(o)
    retex(jb, {'boxes': 'jbox'})
    jb.data.transform(Matrix.Translation((0.200, 0.018, -0.300)))          # its body centre to the origin
    BV = np.array([v.co[:] for v in jb.data.vertices])
    CUT = 0.057
    delete_faces(jb, lambda f: not ((abs(f.calc_center_median().x) > CUT and abs(f.calc_center_median().z) < 0.016) or
                                    (abs(f.calc_center_median().z) > CUT and abs(f.calc_center_median().x) < 0.016)))
    # a corner of the lid cracked off by the fall (the scan's own grey plastic shows on the break)
    cutter = bpy.data.meshes.new('jcut'); bmc = bmesh.new(); bmesh.ops.create_icosphere(bmc, subdivisions=3, radius=0.022)
    cr_ = random.Random(33)
    for v in bmc.verts:
        v.co *= 1 + cr_.uniform(-0.2, 0.2); v.co += Vector((-0.036, -0.040, 0.036))
    bmc.to_mesh(cutter); bmc.free()
    cob = bpy.data.objects.new('jcut', cutter); bpy.context.collection.objects.link(cob)
    uvc = cutter.uv_layers.new(name='UVMap')
    for d in uvc.data: d.uv = (0.53 + cr_.uniform(-0.01, 0.01), 0.40 + cr_.uniform(-0.01, 0.01))
    cutter.materials.append(K._mats['jbox'])
    bo = jb.modifiers.new('break', 'BOOLEAN'); bo.operation = 'DIFFERENCE'; bo.object = cob; bo.solver = 'EXACT'
    try: bo.material_mode = 'TRANSFER'
    except Exception: pass
    K.apply_all([jb]); bpy.data.objects.remove(cob)
    def port(axis, sgn):     # centre of a gland's mouth (local) and its outward direction
        i, j = (0, 2) if axis == 'x' else (2, 0)
        sel = BV[(np.abs(BV[:, i] - sgn * 0.050) < 0.003) & (np.abs(BV[:, j]) < 0.012)]
        c = sel.mean(0); c[i] = sgn * 0.050; dv = np.zeros(3); dv[i] = sgn
        return c, dv
    loc_ports = [port('z', 1), port('x', 1), port('z', -1)]
    BR = K.Mt(rz=-28, rx=9, ry=13).to_3x3()
    pJ_ = np.array([C[0] - 0.92 * float(r_hole(math.pi + 0.05)), C[1] - 0.006, CEIL - 0.004])
    top_w = pJ_ + np.array([-0.012, -0.018, -0.70])
    BOXC = top_w - np.array(BR @ Vector(loc_ports[0][0]))
    jb.data.transform(Matrix.Translation(Vector(BOXC)) @ BR.to_4x4())
    box_ports = [BOXC + np.array(BR @ Vector(c)) for c, _ in loc_ports]
    box_dirs = [np.array(BR @ Vector(d)) for _, d in loc_ports]
    objs.append(jb)
    lb = [o for o in lamp_parts if o is not chain][0]
    lbv = np.array([v.co[:] for v in lb.data.vertices])
    colliders = [(BOXC, 0.047), ((lbv.min(0) + lbv.max(0)) / 2, float(np.ptp(lbv[:, :2], axis=0).max() / 2) + 0.004)]
    K.log('box at', BOXC.round(3), 'ports', [p.round(3) for p in box_ports])

    # --- cables: rest shapes (make_ropes), pins, then the simulation
    ropes = make_ropes(box_ports, box_dirs, term, pJ_)
    simulate(ropes, colliders)
    byname = {rp.name: rp for rp in ropes}
    # the twin's two cores out of the split down to the holder's terminals, red nearly taut, blue slack
    sp = byname['T'].pts[-1]; tT = sp - byname['T'].pts[-5]; tT /= np.linalg.norm(tT)
    lamp_w = []
    for nm, tgt, slack, row, bow in (('F0', term[0], 1.01, 0, (-0.006, 0.0, 0)), ('F1', term[1], 1.12, 1, (0.02, 0.012, 0))):
        rest = polyline([sp, sp + tT * 0.012, (sp + tgt) / 2 + np.array(bow), tgt], 0.003, 1)
        rp = Rope(nm, rest, 0.0017, 'cores', kb=0.15, kb4=0.04, row=row, step=0.004)
        rp.rest = sp + (rp.rest - sp) * (np.linalg.norm(tgt - sp) * slack / rp.L)
        rp.pins = {0: sp, 1: sp + tT * 0.004, -1: tgt}
        lamp_w.append(rp)
    # cores out of the conduit's broken end: a second pass, pinned at its mouth
    pe = byname['E'].pts; mouth = pe[-1]; tE = (pe[-1] - pe[-4]); tE /= np.linalg.norm(tE)
    cores = []
    for nm, row, L_, sd_ in (('E_r', 0, 0.52, 0), ('E_b', 1, 0.36, 1), ('E_y', 2, 0.63, 2)):
        rr2 = random.Random(60 + sd_)
        start = mouth - tE * 0.01 + np.array([rr2.uniform(-0.003, 0.003), rr2.uniform(-0.003, 0.003), 0])
        # solid 1.5 mm2 cores are stiff: they keep the kinks they were bent into, they don't hang plumb
        f = L_ / 0.5
        rest = turtle(start, tE, [(0.04, 0, 0), (0.015, -rr2.uniform(40, 80), rr2.uniform(0, 360)),
                                  (0.14 * f, rr2.uniform(-35, 35), rr2.uniform(0, 360)),
                                  (0.012, rr2.uniform(50, 85), rr2.uniform(0, 360)), (0.16 * f, rr2.uniform(-40, 40), 90),
                                  (0.012, rr2.uniform(40, 80), rr2.uniform(0, 360)), (0.12 * f, rr2.uniform(30, 90), 45)],
                      seed=90 + sd_)
        cores.append(Rope(nm, rest, 0.0016, 'cores', kb=0.6, kb4=0.35, row=row, pins=(0, 1), ks=0.5))
    simulate(cores + lamp_w, colliders[:1], steps=700)
    for rp in cores:
        P2, L = resample(chaikin(rp.pts, 1), 0.004)
        cut = int(len(P2) * (L - 0.012) / L)
        objs.append(tube(rp.name, P2[:cut + 1], rp.r, 'cores', step=0.004, res=1, row=rp.row))
        objs.append(tube(rp.name + '_cu', P2[cut - 1:], rp.r * 0.45, 'copper', step=0.003, res=1))
    for rp in lamp_w:
        objs.append(tube(rp.name, chaikin(rp.pts, 1), rp.r, 'cores', step=0.003, res=1, row=rp.row))

    # tubes for the simulated cables
    rib = lambda s: 1.0 if (s / 0.0042) % 1.0 < 0.55 else 0.86
    for rp in ropes:
        P = chaikin(rp.pts, 1)
        if rp.name == 'E':
            objs.append(tube('E', P, rp.r, 'conduit', step=0.0012, res=3, radii=rib))
        elif rp.name == 'T':
            objs += twin('T', P, 0.0017, rows=(0, 1))
        else:
            wr = random.Random(sum(map(ord, rp.name))); a1, a2 = wr.uniform(0, 6.3), wr.uniform(0, 6.3)
            wob = lambda s, a1=a1, a2=a2: 1 + 0.05 * math.sin(s * 9 + a1) + 0.03 * math.sin(s * 31 + a2)   # not a perfect tube
            objs.append(tube(rp.name, P, rp.r, rp.mat, step=0.006, res=3, radii=wob))
    # stripped ends
    def end_t(P): t = P[-1] - P[-4]; return t / np.linalg.norm(t)
    objs += fan('G', byname['G'].pts[-1], end_t(byname['G'].pts), (0, 1, 2), 71, (0.05, 0.10), 0.0017)
    objs += fan('B', byname['B'].pts[-1], end_t(byname['B'].pts), (1, 0), 72, (0.03, 0.06), 0.0014)
    objs += fan('D', byname['D'].pts[-1], end_t(byname['D'].pts), (3, 1), 73, (0.06, 0.11), 0.0013)
    objs += fan('H', byname['H'].pts[-1], end_t(byname['H'].pts), (0, 1), 74, (0.02, 0.035), 0.0012)
    objs += fan('L', byname['L'].pts[-1], end_t(byname['L'].pts), (0, 1, 2), 75, (0.03, 0.07), 0.0015)
    # a lump of the chase's plaster still gripping cable A where it tore out of the groove
    PA, LA = resample(byname['A'].pts, 0.004)
    for s0, sz, seed in ((0.10, (0.055, 0.03, 0.024), 81), (0.36, (0.03, 0.022, 0.018), 82)):
        k = int(s0 / LA * (len(PA) - 1)); ctr = PA[k]; tg = PA[k + 3] - PA[k - 3]; tg /= np.linalg.norm(tg)
        objs.append(plaster_lump(f'lumpA{seed}', ctr, tg, sz, seed))
    for nm in ('A', 'B', 'D', 'G', 'E', 'J', 'K', 'T'):
        K.log(nm, 'length %.2f lowest z %.3f' % (byname[nm].L, byname[nm].pts[:, 2].min()))

    # --- AO, then dust: tops of cables and pieces keep the dusty albedo, undersides darken toward the clean colour
    K.bake_ao(objs, samples=24, distance=0.2, strength=0.8)
    under = {'jbox': 0.8, 'pvc_black': 0.62, 'pvc_grey': 0.86, 'pvc_white': 0.88, 'conduit': 0.86, 'cores': 0.8, 'plaster': 0.8}
    for o in objs:
        me = o.data
        if 'Col' not in me.color_attributes: continue
        col = me.color_attributes['Col']
        mats = [m.get('hq_key', '') if m else '' for m in me.materials]
        for p in me.polygons:
            f = under.get(mats[p.material_index] if p.material_index < len(mats) else '', 1.0)
            if f == 1.0: continue
            k = min(1.0, max(0.0, (p.normal.z + 0.1) / 0.7)); m_ = f + (1 - f) * k
            for li in p.loop_indices:
                c = col.data[li].color
                col.data[li].color = (c[0] * m_, c[1] * m_, c[2] * m_, 1.0)
    return K.finish(NAME, objs)


# ================================================================== previews (separate run): room ceiling, from below
def preview():
    K.start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(K.OUT, NAME + '.glb'))
    sc = bpy.context.scene
    sc.cycles.samples = 64
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = 900, 900
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('sky'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.5, 0.52, 0.56, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.08
    # the room's own ceiling around the patch (the same scan, the same grade), so the outline can be judged
    ci = load('ceiling_interior/2k/ceiling_interior_diff_2k.jpg')
    room = '/tmp/' + NAME + '_room_ceiling.jpg'
    save(grade_paint(ci, ci.reshape(-1, 3).mean(0)), os.path.basename(room), folder='/tmp')
    bpy.ops.mesh.primitive_plane_add(size=5, location=(0, 0, CEIL + 0.0008))
    pl = bpy.context.active_object
    m = bpy.data.materials.new('room_ceiling'); m.use_nodes = True; nt = m.node_tree
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(room)
    mp = nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (4.0, 4.0, 1)
    tc = nt.nodes.new('ShaderNodeTexCoord'); nt.links.new(tc.outputs['UV'], mp.inputs['Vector']); nt.links.new(mp.outputs['Vector'], tx.inputs['Vector'])
    nt.links.new(tx.outputs['Color'], nt.nodes['Principled BSDF'].inputs['Base Color'])
    nt.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(CC + 'ceiling_interior/2k/ceiling_interior_nor_gl_2k.jpg')
    tn.image.colorspace_settings.name = 'Non-Color'; nt.links.new(mp.outputs['Vector'], tn.inputs['Vector'])
    nmp = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs['Color'], nmp.inputs['Color'])
    nt.links.new(nmp.outputs['Normal'], nt.nodes['Principled BSDF'].inputs['Normal'])
    pl.data.materials.append(m)
    for loc, en, size in (((-2.4, -1.2, 0.5), 260, 1.4), ((1.8, 1.2, -0.6), 25, 2.0)):       # window, bounce
        ld = bpy.data.lights.new('l', 'AREA'); ld.energy = en; ld.size = size
        lo = bpy.data.objects.new('l', ld); sc.collection.objects.link(lo); lo.location = loc
        lo.rotation_euler = (Vector((0, 0, 0.9)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    shots = {'close': ((0.42, -0.62, 0.62), (-0.08, 0.0, 0.85), 40), 'below': ((0.05, -0.15, -0.55), (0.02, 0.0, 1.4), 30), 'player': ((0.9, -1.9, 0.05), (0.0, 0.0, 0.85), 38),
             'front': ((0.0, -3.2, 0.7), (0.0, 0.0, 0.7), 45)}
    want = [a for a in sys.argv[1:] if a in shots] or list(shots)
    for nm in want:
        loc, tgt, lens = shots[nm]
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(K.PREVIEWS, f'{NAME}_{nm}.png')
        bpy.ops.render.render(write_still=True)
        K.log('preview', sc.render.filepath)



def review():
    """Side-by-side for the owner: Cycles renders of the exported model (dim room, one window) | the scans used."""
    from PIL import ImageFont
    shots = [os.path.join(K.PREVIEWS, f'{NAME}_{s}.png') for s in ('player', 'close', 'front')]
    A = Image.open(shots[0]).convert('RGB')                       # 900 x 900
    B1 = Image.open(shots[1]).convert('RGB').resize((450, 450)); B2 = Image.open(shots[2]).convert('RGB').resize((450, 450))
    left = Image.new('RGB', (900, 1350), (20, 20, 20)); left.paste(A, (0, 0)); left.paste(B1, (0, 900)); left.paste(B2, (450, 900))
    def crop(p, box=None, size=(300, 300)):
        im = Image.open(CC + p).convert('RGB')
        if box: im = im.crop(box)
        return im.resize(size, Image.LANCZOS)
    tiles = [('ceiling_interior (paint, gypsum)', crop('ceiling_interior/2k/ceiling_interior_diff_2k.jpg', (0, 0, 900, 900))),
             ('damaged_plaster (vault, chases)', crop('damaged_plaster/2k/damaged_plaster_diff_2k.jpg', (500, 300, 1400, 1200))),
             ('burned_ground_01 (soot layer)', crop('burned_ground_01/2k/burned_ground_01_diff_2k.jpg', (0, 0, 900, 900))),
             ('modular_electric_cables (PVC)', crop('modular_electric_cables/2k/textures/modular_electric_cables_diff_2k.jpg', (240, 1300, 880, 1780))),
             ('modular_electric_cables (box)', crop('modular_electric_cables/2k/modular_electric_cables_2k.gltf'.replace('modular_electric_cables_2k.gltf', 'textures/modular_electric_cables_boxes_diff_2k.jpg'), (600, 600, 1500, 1500))),
             ('Metal035 (copper)', crop('Metal035/1K-JPG/Metal035_1K-JPG_Color.jpg')),
             ('pull_chain_light_socket (scan)', crop('pull_chain_light_socket/preview.png')),
             ('lightbulb_01 (scan)', crop('lightbulb_01/preview.png')),
             ('Rust004 (joist flange)', crop('Rust004/2K-JPG/Rust004_2K-JPG_Color.jpg', (0, 0, 900, 900)))]
    right = Image.new('RGB', (900, 1350), (235, 235, 235)); d = ImageDraw.Draw(right)
    try: font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', 16); big = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', 22)
    except Exception: font = big = None
    for k, (lab, im) in enumerate(tiles):
        x, y = (k % 3) * 300, 40 + (k // 3) * 340
        right.paste(im, (x, y)); d.text((x + 6, y + 304), lab, fill=(20, 20, 20), font=font)
    d.text((10, 8), 'CC0 scans used (Poly Haven / ambientCG)', fill=(0, 0, 0), font=big)
    out = Image.new('RGB', (1800, 1390), (235, 235, 235)); out.paste(left, (0, 40)); out.paste(right, (900, 40))
    d2 = ImageDraw.Draw(out); d2.text((10, 8), 'furn_war_cables_hanging: Cycles render of the exported .glb (dim room, window light)', fill=(0, 0, 0), font=big)
    dst = '/mnt/project-files/relic_shop/hq/review/' + NAME + '_vs_ref.jpg'
    os.makedirs(os.path.dirname(dst), exist_ok=True); out.save(dst, quality=88)
    K.log('review', dst)


if __name__ == '__main__':
    if 'review' in sys.argv: review()
    elif 'preview' in sys.argv: preview()
    else: build()
