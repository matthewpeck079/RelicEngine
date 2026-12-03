# Muzzle-flash flipbooks for Roblox ParticleEmitters (2x2 frames, 256 px each, premultiplied-looking additive art):
#   flash_star.png  - the flash seen end-on: hot core, 4-6 ragged prongs, orange rim
#   flash_plume.png - the flash seen side-on: a flame tongue pointing UP the texture (the emitter aligns it to the bore)
# Run: blender -b --python gen_flash.py -- <out dir>
import bpy, sys, os, math
import numpy as np
OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)
N = 256

def noise2(shape, scale, seed):
    r = np.random.default_rng(seed)
    g = r.random((shape[0] // scale + 2, shape[1] // scale + 2))
    y, x = np.mgrid[0:shape[0], 0:shape[1]] / scale
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = x - x0, y - y0
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a, b, c, d = g[y0, x0], g[y0, x0 + 1], g[y0 + 1, x0], g[y0 + 1, x0 + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def colorize(t):
    """t = heat 0..1 -> RGB: white core, yellow, orange, deep red at the edge."""
    stops = [(0.0, (0.55, 0.12, 0.02)), (0.35, (1.0, 0.45, 0.08)), (0.65, (1.0, 0.8, 0.35)), (1.0, (1.0, 0.98, 0.9))]
    out = np.zeros(t.shape + (3,))
    for (t0, c0), (t1, c1) in zip(stops, stops[1:]):
        m = (t >= t0) & (t <= t1)
        k = ((t - t0) / (t1 - t0))[m]
        for i in range(3): out[..., i][m] = c0[i] + (c1[i] - c0[i]) * k
    return out

def star(seed):
    r = np.random.default_rng(seed)
    y, x = (np.mgrid[0:N, 0:N] + 0.5 - N / 2) / (N / 2)
    rad, ang = np.hypot(x, y), np.arctan2(y, x)
    prongs = r.integers(4, 7)
    off = r.random() * math.tau
    lens = 0.55 + 0.4 * r.random(prongs)
    reach = np.zeros_like(rad)
    for i in range(prongs):
        a = off + i * math.tau / prongs + r.normal(0, 0.15)
        d = np.angle(np.exp(1j * (ang - a)))
        reach = np.maximum(reach, lens[i] * np.exp(-(d / 0.16) ** 2))
    reach = np.maximum(reach, 0.32)                       # the round core
    n = noise2((N, N), 18, seed + 1) * 0.35 + 0.8
    heat = np.clip(1 - rad / (reach * n + 1e-6), 0, 1) ** 1.4
    heat = np.clip(heat + 0.9 * np.exp(-(rad / 0.12) ** 2), 0, 1)
    alpha = np.clip(heat * 1.6, 0, 1)
    return colorize(heat), alpha

def plume(seed):
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:N, 0:N] + 0.5
    u = (N - y) / N                                       # 0 at the bottom (the muzzle), 1 at the top
    v = (x - N / 2) / (N / 2)
    width = 0.08 + 0.32 * np.sin(np.clip(u, 0, 1) * math.pi * 0.85) * (1 - u) ** 0.4 * (0.85 + 0.3 * r.random())
    n = noise2((N, N), 14, seed + 3)
    wobble = (noise2((N, N), 40, seed + 5) - 0.5) * 0.25 * u
    edge = np.abs(v - wobble) / (width * (0.75 + 0.5 * n) + 1e-6)
    heat = np.clip(1 - edge, 0, 1) * np.clip(1 - u / (0.85 + 0.15 * r.random()), 0, 1) ** 0.7
    heat = np.clip(heat * (0.8 + 0.4 * n), 0, 1)
    heat = np.clip(heat + 0.8 * np.exp(-((v / 0.1) ** 2 + ((u - 0.05) / 0.08) ** 2)), 0, 1)
    alpha = np.clip(heat * 1.5, 0, 1)
    return colorize(heat), alpha

def sheet(fn, name, seeds):
    img = np.zeros((N * 2, N * 2, 4), np.float32)
    for k, s in enumerate(seeds):
        rgb, a = fn(s)
        ry, rx = (k // 2) * N, (k % 2) * N
        img[ry:ry + N, rx:rx + N, :3] = rgb
        img[ry:ry + N, rx:rx + N, 3] = a
    im = bpy.data.images.new(name, N * 2, N * 2, alpha=True)
    im.pixels[:] = img[::-1].ravel()          # blender rows are bottom-up
    im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = "PNG"; im.save()
    print("[fx] wrote", im.filepath_raw)

sheet(star, "flash_star", [11, 23, 37, 41])
sheet(plume, "flash_plume", [5, 9, 13, 17])
