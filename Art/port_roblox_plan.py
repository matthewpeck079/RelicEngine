"""Top-down plan of a Roblox level straight from its world dump, to lay beside Relic's `--map` picture.

    py Art/port_roblox_plan.py Prologue [x0 x1 z0 z1]     -> Art/shots/plan_<level>.png

Same frame as the map tool: north (+Z) up, +X to the LEFT, Relic metres (the converter's transform). Parts are
filled by the height of their top (dark low, light high); terrain is the grey-green underneath. Stdlib only.
"""
import math, os, struct, sys, zlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import port_roblox_level as conv

PX = 4.68  # pixels per metre: the map tool's own scale, so the two pictures line up


def png(path, w, h, rgb):
    raw = b''.join(b'\0' + bytes(rgb[y * w * 3:(y + 1) * w * 3]) for y in range(h))
    def chunk(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


def hull(pts):
    pts = sorted(set(pts))
    if len(pts) < 3: return pts
    def cross(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]


def main(name, box=None):
    cfg = conv.LEVELS_CFG[name]
    origin = cfg['origin']
    parts, _ = conv.read_parts(name)
    S = conv.S
    shapes = []
    for p in parts:
        if p['transparency'] >= 0.5: continue
        c = [(p['pos'][i] - origin[i]) * S for i in range(3)]
        h = [s * 0.5 * S for s in p['size']]
        R = p['rot']
        corners = []
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    v = conv.mat_apply(R, (sx * h[0], sy * h[1], sz * h[2]))
                    corners.append((c[0] + v[0], c[1] + v[1], c[2] + v[2]))
        top = max(q[1] for q in corners)
        shapes.append((top, hull([(round(q[0], 3), round(q[2], 3)) for q in corners])))
    if box is None:
        xs = [q[0] for _, poly in shapes for q in poly]; zs = [q[1] for _, poly in shapes for q in poly]
        box = (min(xs), max(xs), min(zs), max(zs))
    x0, x1, z0, z1 = box
    W, H = int((x1 - x0) * PX) + 1, int((z1 - z0) * PX) + 1
    img = bytearray([236, 228, 208] * W * H)

    def pix(x, z):    # +X to the left, +Z up
        return int((x1 - x) * PX), int((z1 - z) * PX)

    # terrain underneath
    meta, rows = conv.read_terrain(cfg['terrain'])
    for j, row in enumerate(rows):
        zz = (meta['z0'] + 4 * j - origin[2]) * S
        if not (z0 - 2 <= zz <= z1 + 2): continue
        for i, e in enumerate(row):
            xx = (meta['x0'] + 4 * i - origin[0]) * S
            if not (x0 - 2 <= xx <= x1 + 2) or e == '.' or e.startswith('n'): continue
            hgt = (float(e.split(',')[0]) - origin[1]) * S
            g = max(0, min(255, int(150 + hgt * 6)))
            px, pz = pix(xx, zz)
            for dy in range(-1, 2):
                for dx in range(-1, 2):
                    if 0 <= px + dx < W and 0 <= pz + dy < H:
                        k = ((pz + dy) * W + px + dx) * 3
                        img[k:k + 3] = bytes((g - 20, g, g - 40))
    # parts, low first so high ones draw over them
    for top, poly in sorted(shapes, key=lambda s: s[0]):
        if len(poly) < 3: continue
        P = [pix(x, z) for x, z in poly]
        ymin = max(0, min(q[1] for q in P)); ymax = min(H - 1, max(q[1] for q in P))
        shade = max(30, min(230, int(60 + top * 5)))
        col = bytes((shade, int(shade * 0.85), int(shade * 0.7)))
        for y in range(ymin, ymax + 1):
            xs = []
            for a, b in zip(P, P[1:] + P[:1]):
                if (a[1] <= y < b[1]) or (b[1] <= y < a[1]):
                    xs.append(a[0] + (y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]))
            xs.sort()
            for k in range(0, len(xs) - 1, 2):
                for x in range(max(0, int(xs[k])), min(W - 1, int(xs[k + 1])) + 1):
                    img[(y * W + x) * 3:(y * W + x) * 3 + 3] = col
            if not xs:
                for q in P:
                    if q[1] == y and 0 <= q[0] < W: img[(y * W + q[0]) * 3:(y * W + q[0]) * 3 + 3] = col
    out = os.path.join(conv.ROOT, 'Art', 'shots', f'plan_{name.lower()}.png')
    os.makedirs(os.path.dirname(out), exist_ok=True)
    png(out, W, H, img)
    print(f'{out}: {W}x{H}, x {x0:.0f}..{x1:.0f}, z {z0:.0f}..{z1:.0f} m')


if __name__ == '__main__':
    a = sys.argv[1:]
    if len(a) >= 6: PX = float(a[5])
    main(a[0] if a else 'Prologue', tuple(float(v) for v in a[1:5]) if len(a) >= 5 else None)
