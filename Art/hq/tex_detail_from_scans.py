# Detail maps for the engine's material classes, built from real CC0 photo scans (Round 2 of Art/hq/STYLE.md).
#
# The engine lays each map over every surface of its class, world-projected (triplanar), and multiplies the
# surface's flat colour by (detail / 128). So each map here is a seamless 1024 px sRGB JPG whose per-channel average
# is 128 with no colour cast: the scan's large-scale colour is divided out (each channel over its own wrap-around
# low-pass mean), its local colour is partly kept, and its contrast is set so the flat colours still read.
#
# Sources (all CC0, fetched with /home/claude/cc0/cc0.py, listed in Art/hq/detail_sources.txt). Where the bump map
# (Content/Textures/bump) has structure you can see (brick courses, wood grain, tread plate, road cracks, carpet tufts),
# the detail map is the SAME scan's diffuse, framed the same, and Game/Bumps.cs lays both at the same scale: colour and
# relief then line up exactly (a joint is dark where it is also recessed). The rest keep their own scans and scale.
#   brick    Poly Haven brick_wall_02 (= bump)        1.5 m tile: 20 courses of 75 mm (65 mm brick + 10 mm bed joint)
#   plaster  Poly Haven painted_plaster_wall + grey_plaster (grime)       3 m, only what is under ~15 cm
#   concrete Poly Haven concrete_floor_02 (= bump)    2 m, even all over (no marks that show the repeat)
#   wood     Poly Haven oak_veneer_01 (= bump)        0.9 m, not stretched
#   tile     Poly Haven terrazzo_tiles (grout grid removed) + concrete_floor_worn_001 (scuffs)   2 m
#   fabric   ambientCG Fabric039                                          1 m
#   metal    Poly Haven metal_plate (= bump)          1.4 m, its big rust blotches divided out (they showed as a repeat)
#   asphalt  Poly Haven asphalt_02 (= bump)           3 m, big patches divided out; the cracks match the bump's
#   carpet   Poly Haven dirty_carpet (= bump)         1 m, plain worn low pile: its yellow fleck stripes taken out
# The engine also breaks up the repeat of plaster and asphalt (ModelShading detailAt).
# No synthetic noise is used anywhere: every visible pixel comes from a scan; masks come from the scans themselves.
#
# Run: python3 Art/hq/tex_detail_from_scans.py [name ...]     (deterministic; numpy + PIL)
import os, sys, glob, subprocess
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT_DIR = os.path.join(ROOT, 'Content', 'Textures', 'detail')
PREVIEW_DIR = '/mnt/project-files/relic_shop/hq'
CC0 = '/home/claude/cc0/cc0.py'
ASSETS = '/home/claude/cc0/assets'
N = 1024


# ---------------------------------------------------------------- loading
def scan_path(asset, kind='diff'):
    """Path of a 2k scan map (Poly Haven *_diff_2k / ambientCG *_Color), fetching it if missing."""
    pats = {
        'diff': [f'{ASSETS}/{asset}/2k/{asset}_diff_2k.*', f'{ASSETS}/{asset}/2K-JPG/{asset}_2K-JPG_Color.jpg'],
        'disp': [f'{ASSETS}/{asset}/2k/{asset}_disp_2k.*', f'{ASSETS}/{asset}/2K-JPG/{asset}_2K-JPG_Displacement.jpg'],
        'ao': [f'{ASSETS}/{asset}/2k/{asset}_ao_2k.*'],
    }[kind]
    for attempt in range(2):
        for p in pats:
            g = sorted(glob.glob(p))
            if g:
                return g[0]
        if attempt == 0:
            subprocess.run([sys.executable, CC0, 'get', asset, '2k'], check=True, stdout=subprocess.DEVNULL)
    raise FileNotFoundError(f'{asset} {kind}')


def load(asset, kind='diff'):
    im = Image.open(scan_path(asset, kind))
    if kind == 'diff':
        return np.asarray(im.convert('RGB'), dtype=np.float32)
    return np.asarray(im.convert('L'), dtype=np.float32) / 255.0


# ---------------------------------------------------------------- seamless helpers
def resize_wrap(a, h, w):
    """Lanczos-resize a tileable image to h x w without edge seams (pads by wrapping first)."""
    H, W = a.shape[:2]
    py, px = max(8, H // 8), max(8, W // 8)
    big = np.pad(a, ((py, py), (px, px)) + ((0, 0),) * (a.ndim - 2), mode='wrap')
    sy, sx = h / H, w / W
    th, tw = int(round(big.shape[0] * sy)), int(round(big.shape[1] * sx))
    chans = [big] if a.ndim == 2 else [big[..., c] for c in range(a.shape[2])]
    out = []
    for ch in chans:
        r = np.asarray(Image.fromarray(ch.astype(np.float32), 'F').resize((tw, th), Image.LANCZOS), dtype=np.float32)
        oy, ox = int(round(py * sy)), int(round(px * sx))
        out.append(r[oy:oy + h, ox:ox + w])
    return out[0] if a.ndim == 2 else np.stack(out, -1)


def tile_to_square(a, nx, ny, n=N):
    """Lay nx x ny copies of a tileable scan into one n x n tile (each copy resized to its cell)."""
    cw, ch = n / nx, n / ny
    # resize one copy to the cell (cells may be fractional: resize the whole repeated block instead)
    block = np.tile(a, (ny, nx) + (1,) * (a.ndim - 2))
    return resize_wrap(block, n, n)


def blur_wrap(a, sigma):
    """Gaussian blur with wrap-around (FFT), per channel."""
    h, w = a.shape[:2]
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None, :]
    g = np.exp(-2 * (np.pi * sigma) ** 2 * (fx * fx + fy * fy))
    if a.ndim == 2:
        return np.fft.irfft2(np.fft.rfft2(a) * g, s=(h, w)).astype(np.float32)
    return np.stack([np.fft.irfft2(np.fft.rfft2(a[..., c]) * g, s=(h, w)) for c in range(a.shape[2])], -1).astype(np.float32)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- detail conversion
LUM = np.array([0.2126, 0.7152, 0.0722], np.float32)


def to_ratio(rgb, sigma):
    """Divide each channel by its wrap-around low-pass mean: large-scale colour casts and shading go, the scan's
    own structure (relative light/dark and local colour) stays. Returns a ratio image around 1.0."""
    lo = blur_wrap(rgb, sigma)
    return rgb / np.maximum(lo, 1.0)


def finish(ratio, contrast, chroma, lum='rec709', chroma_limit=0.15, highlights=1.0, shadows=1.0, even=0.0):
    """ratio -> mean-128 detail map. contrast = target std of log luminance; chroma = how much local colour stays
    (soft-limited to +-chroma_limit so a weak channel's noise can't turn into colour speckle). lum='geo' takes the
    geometric mean of the channel ratios as brightness (a hue change, e.g. rust on paint, then reads as a hue change,
    not as a bright spot). highlights < 1 compresses the parts brighter than average (keeps the darks); shadows < 1
    the darker ones (a few very dark pieces, like burnt bricks, are what the eye picks out as a repeat). even (0-1)
    evens out where in the tile the detail is busy (divides by the local contrast, ~25 % of a tile across): a scan whose
    marks bunch in one corner otherwise shows that corner again on every tile."""
    r = np.maximum(ratio, 1e-3)
    if lum == 'geo':
        y = np.exp(np.log(r).mean(-1, keepdims=True))
    else:
        y = np.maximum((r * LUM).sum(-1, keepdims=True), 1e-3)
    logy = np.log(y)
    logy -= logy.mean()
    if even > 0:
        local = np.sqrt(blur_wrap(logy[..., 0] ** 2, ratio.shape[0] * 0.12))[..., None]
        logy = logy / np.maximum(local / local.mean(), 0.25) ** even
        logy -= logy.mean()
    logy = np.where(logy > 0, logy * highlights, logy * shadows)
    logy -= logy.mean()
    s = logy.std()
    gain = contrast / s if s > 1e-6 else 1.0
    y2 = np.exp(logy * gain)
    col = r / y                                   # per-channel colour ratio around 1
    col = 1.0 + chroma_limit * np.tanh((col - 1.0) * chroma / chroma_limit)
    return normalise_means(y2 * col * 128.0)


def normalise_means(d):
    """Rescale each channel to mean 128; repeated because clipping to 0..255 shifts the mean."""
    for _ in range(8):
        m = np.clip(d, 0, 255).mean(axis=(0, 1))
        d = d * (128.0 / m)
    return np.clip(d, 0, 255)


# ---------------------------------------------------------------- the maps
def brick():
    # brick_wall_02, the bump's own scan: 20 courses and ~7 bricks a row. Laid at 1.5 m (Bumps.Scale) a course is
    # 75 mm and a brick ~212 mm long: real 215 x 65 mm brick with 10 mm joints. Light mortar against darker brick, some
    # brick-to-brick colour; the few burnt-black bricks are lifted so they don't mark the repeat.
    rgb = tile_to_square(load('brick_wall_02'), 1, 1)
    r = to_ratio(rgb, 140)
    return finish(r, 0.20, 0.45, chroma_limit=0.12, shadows=0.6)


def plaster():
    # Painted plaster wall with grime from a second scan (grey_plaster), mixed where that scan is itself darkest.
    # Only what is smaller than ~15 cm is kept (low-pass sigma 50 px of a 3 m tile): trowel marks, pores, hairline
    # cracks, small stains. Bigger blotches came round every 3 m as a pattern on a long wall, and the shader's wear
    # (applyWear) already mottles walls at that size.
    base = to_ratio(tile_to_square(load('painted_plaster_wall'), 1, 1), 50)
    g_rgb = tile_to_square(load('grey_plaster'), 1, 1)
    grime = to_ratio(g_rgb, 50)
    gl = blur_wrap((g_rgb * LUM).sum(-1), 24)
    gl = (gl - gl.mean()) / gl.std()
    m = smoothstep(0.2, -1.4, gl)[..., None] * 0.25          # darker grime patches of the scan -> more grime
    r = base * (1 - m) + (base * grime ** 0.8) * m
    return finish(r, 0.08, 0.4, chroma_limit=0.08, even=0.8, shadows=0.55)


def concrete():
    # concrete_floor_02, the bump's own scan (2 m, = bump): even pores, pits, fine mottling and hairline cracks
    # all over, nothing that marks a tile (concrete_wall_007's board marks and patching came round every tile as a
    # pattern). Only what is under ~10 cm stays; the shader's wear and floor grime do the big stains.
    r = to_ratio(tile_to_square(load('concrete_floor_02'), 1, 1), 45)
    return finish(r, 0.10, 0.3, chroma_limit=0.06, shadows=0.8)


def wood():
    # oak_veneer_01, the bump's own scan, square and unstretched: the grain in the colour runs exactly along the
    # grain in the relief (0.9 m tile). Kept quiet; the kit's wood colour does the rest.
    rgb = tile_to_square(load('oak_veneer_01'), 1, 1)
    r = to_ratio(rgb, 60)
    return finish(r, 0.13, 0.3, chroma_limit=0.08)


def remove_grid(a, pitch, half=6, shift=24, feather=3):
    """Replace the grout bands at multiples of `pitch` (x then y) with terrazzo copied from `shift` px inside the
    tile, feathered at the band edges. Works on wrap-around coordinates so the result stays seamless."""
    h, w = a.shape[:2]
    out = a.copy()
    k = np.arange(-half - feather, half + feather + 1)
    wgt = np.clip((half + feather - np.abs(k) + 0.5) / feather, 0, 1).astype(np.float32)   # 1 in the band
    for axis in (1, 0):
        src = out.copy()
        size = w if axis == 1 else h
        for g in range(0, size, pitch):
            for kk, ww in zip(k, wgt):
                dst = (g + kk) % size
                s = (g + kk + shift) % size if kk < 0 else (g + kk - shift) % size
                if axis == 1:
                    out[:, dst] = src[:, dst] * (1 - ww) + src[:, s] * ww
                else:
                    out[dst, :] = src[dst, :] * (1 - ww) + src[s, :] * ww
    return out


def tile():
    # Terrazzo floor scan (8 x 8 tiles of 256 px at 2k). Grout grid removed (the engine draws its own grid), then
    # the whole scan is fitted to a 2 m tile: chips ~2-6 mm.
    rgb = load('terrazzo_tiles')
    rgb = remove_grid(rgb, 256)
    rgb = tile_to_square(rgb, 1, 1)
    r = to_ratio(rgb, 160) ** 0.55                            # chips kept, but quieter than the wear
    # foot-traffic scuffs and stains from a worn concrete floor scan (no grid in it), mixed in where that scan is
    # itself darkest, so the floor isn't an even speckle
    w_rgb = tile_to_square(load('concrete_floor_worn_001'), 1, 1)
    wear = to_ratio(w_rgb, 120)
    wl = blur_wrap((w_rgb * LUM).sum(-1), 10)
    wl = (wl - wl.mean()) / wl.std()
    m = 0.35 + 0.65 * smoothstep(0.5, -1.0, wl)[..., None]
    r = r * (1 - m) + r * wear ** 1.4 * m
    return finish(r, 0.15, 0.3, chroma_limit=0.08)


def fabric():
    # Slubbed plain-weave cloth (ambientCG Fabric039): 2 x 2 copies across 1 m, so the uneven yarns and the
    # melange streaks stay visible at 1024 px.
    rgb = tile_to_square(load('Fabric039'), 2, 2)
    r = to_ratio(rgb, 60)
    return finish(r, 0.15, 0.3)


def metal():
    # metal_plate, the bump's own scan (tread plate, 1.4 m): the raised diamonds' wear and fine rust stay, its big rust
    # blotches (a low-pass under ~10 cm) are divided out, because at one tile per 1.4 m they marked the repeat.
    rgb = tile_to_square(load('metal_plate'), 1, 1)
    r = to_ratio(rgb, 45)
    return finish(r, 0.12, 0.35, lum='geo', chroma_limit=0.08, highlights=0.6)


def asphalt():
    # asphalt_02, the bump's own scan (3 m): its aggregate. Patches larger than ~15 cm are divided out (road_damaged's
    # big light patches were what showed the repeat), and so are its long tar-filled cracks: as dark lines in the colour
    # they marked out every 3 m tile across a street. The bump keeps them as faint grooves.
    rgb = tile_to_square(load('asphalt_02'), 1, 1)
    r = to_ratio(rgb, 50)
    y = blur_wrap((r * LUM).sum(-1), 2.0)
    crack = np.clip(blur_wrap((y < 0.72).astype(np.float32), 4.0) * 3.0, 0, 1)      # the cracks and a margin round them
    out = r.copy()
    filled = crack.copy()
    for dx in (N // 3, -N // 3, N // 5, -N // 5):                                    # aggregate from beside the crack
        take = np.clip(filled - np.roll(crack, dx, axis=1), 0, 1)[..., None]
        out = out * (1 - take) + np.roll(r, dx, axis=1) * take
        filled = filled - take[..., 0]
    return finish(out, 0.13, 0.2, chroma_limit=0.06, shadows=0.75)


def carpet():
    # dirty_carpet, the bump's own scan (1 m): a plain, flattened low loop pile with dirt in it. Its two rows of
    # yellow-green flecks a tile are a pattern, not a plain carpet: those tufts take the pile from a quarter tile
    # away (same column, so the loops still line up with the bump), then the map is grey (the kit colour is the carpet's).
    rgb = tile_to_square(load('dirty_carpet'), 1, 1)
    yl = (rgb * LUM).sum(-1)
    yellow = (rgb[..., 0] + rgb[..., 1]) * 0.5 - rgb[..., 2]
    yellow = yellow - blur_wrap(yellow, 40)
    m = blur_wrap(smoothstep(6.0, 22.0, yellow), 1.5)
    m = np.clip(blur_wrap((m > 0.15).astype(np.float32), 3.0) * 1.6, 0, 1)    # whole tufts, soft edges
    src = np.roll(yl, N // 4, axis=0)
    msrc = np.roll(m, N // 4, axis=0)
    src = np.where(msrc > 0.3, np.roll(yl, -N // 4, axis=0), src)            # (never take from another stripe)
    yl = yl * (1 - m) + src * m
    r = to_ratio(np.repeat(yl[..., None], 3, -1), 60)
    return finish(r, 0.16, 0.0, shadows=0.85)


MAPS = {'brick': brick, 'plaster': plaster, 'concrete': concrete, 'wood': wood, 'tile': tile,
        'fabric': fabric, 'metal': metal, 'asphalt': asphalt, 'carpet': carpet}


def write(name, d):
    d = normalise_means(d)
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, name + '.jpg')
    Image.fromarray(np.round(d).astype(np.uint8), 'RGB').save(path, quality=92, subsampling=0)
    back = np.asarray(Image.open(path).convert('RGB'), dtype=np.float32)
    m = back.mean(axis=(0, 1))
    # seam check: mean jump across the wrap edges vs. inside the picture
    jx = np.abs(back[:, 0] - back[:, -1]).mean() / max(np.abs(back[:, 1:] - back[:, :-1]).mean(), 1e-6)
    jy = np.abs(back[0] - back[-1]).mean() / max(np.abs(back[1:] - back[:-1]).mean(), 1e-6)
    print(f'{name:9s} mean R {m[0]:.1f} G {m[1]:.1f} B {m[2]:.1f}  std {back.std():.1f}  seam x {jx:.2f} y {jy:.2f}')
    if os.path.isdir(os.path.dirname(PREVIEW_DIR)):
        os.makedirs(PREVIEW_DIR, exist_ok=True)
        t = np.tile(back.astype(np.uint8), (2, 2, 1))
        Image.fromarray(t, 'RGB').resize((1536, 1536), Image.LANCZOS).save(
            os.path.join(PREVIEW_DIR, f'detail_{name}_tiled.jpg'), quality=88)
    return m


if __name__ == '__main__':
    names = sys.argv[1:] or list(MAPS)
    for n in names:
        write(n, MAPS[n]())
