# Side-on muzzle flame for a Roblox Beam: the flame runs along U (left = the muzzle, right = the tip), two variants.
# Run: blender -b --python gen_plume_beam.py -- <out dir>
import bpy, sys, os, math
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
OUT = sys.argv[sys.argv.index("--") + 1]
W, H = 256, 128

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
    stops = [(0.0, (0.55, 0.12, 0.02)), (0.35, (1.0, 0.45, 0.08)), (0.65, (1.0, 0.8, 0.35)), (1.0, (1.0, 0.98, 0.9))]
    out = np.zeros(t.shape + (3,))
    for (t0, c0), (t1, c1) in zip(stops, stops[1:]):
        m = (t >= t0) & (t <= t1)
        k = ((t - t0) / (t1 - t0))[m]
        for i in range(3): out[..., i][m] = c0[i] + (c1[i] - c0[i]) * k
    return out

for k, seed in enumerate((5, 13)):
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:H, 0:W] + 0.5
    u = x / W                                    # 0 at the muzzle, 1 at the tip
    v = (y - H / 2) / (H / 2)
    width = 0.12 + 0.7 * np.sin(np.clip(u, 0, 1) * math.pi * 0.8) * (1 - u) ** 0.5 * (0.85 + 0.3 * r.random())
    n = noise2((H, W), 12, seed + 3)
    wob = (noise2((H, W), 30, seed + 5) - 0.5) * 0.4 * u
    edge = np.abs(v - wob) / (width * (0.75 + 0.5 * n) + 1e-6)
    heat = np.clip(1 - edge, 0, 1) * np.clip(1 - u / (0.9 + 0.1 * r.random()), 0, 1) ** 0.7
    heat = np.clip(heat * (0.8 + 0.4 * n), 0, 1)
    heat = np.clip(heat + 0.85 * np.exp(-((v / 0.25) ** 2 + ((u - 0.04) / 0.06) ** 2)), 0, 1)
    alpha = np.clip(heat * 1.5, 0, 1)
    img = np.zeros((H, W, 4), np.float32)
    img[..., :3] = colorize(heat); img[..., 3] = alpha
    im = bpy.data.images.new(f"flash_beam_{k + 1}", W, H, alpha=True)
    im.pixels[:] = img[::-1].ravel()
    im.filepath_raw = os.path.join(OUT, f"flash_beam_{k + 1}.png"); im.file_format = "PNG"; im.save()
    print("[fx] wrote", im.filepath_raw)
