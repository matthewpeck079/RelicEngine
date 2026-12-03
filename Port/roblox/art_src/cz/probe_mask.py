# Print mask runs at chosen columns/rows. Run: blender -b --python probe_mask.py -- <cz_ref.png>
import bpy, sys
import numpy as np
img = bpy.data.images.load(sys.argv[sys.argv.index("--") + 1]); W, H = img.size
M = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[::-1, :, 3] >= 0.5
def runs(a):
    v = np.where(a)[0]
    if not len(v): return []
    br = np.where(np.diff(v) > 1)[0]
    return [(int(x), int(y)) for x, y in zip(np.r_[v[0], v[br + 1]], np.r_[v[br], v[-1]])]
for u in list(range(540, 911, 20)): print("col", u, [r for r in runs(M[:, u]) if r[1] > 300])
for v in list(range(330, 560, 20)): print("row", v, runs(M[v, :]))
for u in (60, 90, 120, 150, 180, 200, 220, 240): print("rear col", u, runs(M[:, u]))
for u in (1190, 1200, 1210, 1220, 1300, 1440, 1460, 1466): print("front col", u, runs(M[:, u]))
