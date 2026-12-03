# Crop the reference (with a 50 px grid and labels every 100 px) so part boundaries can be read off it.
# Run: blender -b --python crop_ref.py -- <ref.png> <out.png> u0 u1 v0 v1 scale
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
img = bpy.data.images.load(a[0]); W, H = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1].copy()
rgb = px[..., :3] * px[..., 3:4] + (1 - px[..., 3:4]) * 0.92          # over light grey
u0, u1, v0, v1, k = (int(x) for x in a[2:7])
c = rgb[v0:v1, u0:u1].copy()
for u in range(u0 - u0 % 50 + 50, u1, 50):
    col = (1, 0, 0) if u % 100 == 0 else (0.2, 0.6, 1)
    c[:, u - u0] = col
for v in range(v0 - v0 % 50 + 50, v1, 50):
    col = (1, 0, 0) if v % 100 == 0 else (0.2, 0.6, 1)
    c[v - v0, :] = col
c = np.repeat(np.repeat(c, k, 0), k, 1)
h, w = c.shape[:2]
out = bpy.data.images.new("crop", w, h, alpha=False)
o = np.ones((h, w, 4), np.float32); o[..., :3] = c
out.pixels[:] = o[::-1].ravel()
out.filepath_raw = a[1]; out.file_format = "PNG"; out.save()
print("[crop] grid: red lines every 100 px, blue every 50; first red u", u0 - u0 % 100 + 100, "v", v0 - v0 % 100 + 100)
