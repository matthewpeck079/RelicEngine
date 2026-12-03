# Stack images vertically (same width) into one PNG. Run: blender -b --python compose.py -- out.png a.png b.png ...
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
rows = []
for p in a[1:]:
    im = bpy.data.images.load(p); w, h = im.size
    px = np.array(im.pixels[:], np.float32).reshape(h, w, 4)
    px[..., :3] = px[..., :3] * px[..., 3:4] + (1 - px[..., 3:4]) * 0.96; px[..., 3] = 1
    rows.append(px)
W = max(r.shape[1] for r in rows)
rows = [np.pad(r, ((0, 0), (0, W - r.shape[1]), (0, 0)), constant_values=0.96) for r in rows]
out = np.concatenate(rows[::-1], 0)          # blender rows are bottom-up: first image on top
o = bpy.data.images.new("c", W, out.shape[0], alpha=False); o.pixels[:] = out.ravel()
o.filepath_raw = a[0]; o.file_format = "PNG"; o.save(); print("[compose]", a[0])
