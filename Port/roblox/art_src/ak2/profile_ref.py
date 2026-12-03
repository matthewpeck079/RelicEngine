# Print the mask's runs per column (every N px) so part regions come from real pixels.
# Run: blender -b --python profile_ref.py -- <ref.png> <step>
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
img = bpy.data.images.load(a[0]); W, H = img.size
al = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 3]
m = al >= 0.98
np.save(a[0][:-4] + "_mask.npy", m)
cols = np.where(m.any(0))[0]; rows = np.where(m.any(1))[0]
print("[prof] extent u", cols.min(), cols.max(), "v", rows.min(), rows.max())
def runs(col):
    v = np.where(col)[0]
    if not len(v): return []
    br = np.where(np.diff(v) > 1)[0]
    starts = np.r_[v[0], v[br + 1]]; ends = np.r_[v[br], v[-1]]
    return [(int(s), int(e)) for s, e in zip(starts, ends) if e - s >= 1]
step = int(a[1])
for u in range(int(cols.min()), int(cols.max()) + 1, step):
    print("[prof] u", u, runs(m[:, u]))
for u in range(int(cols.max()) - 12, int(cols.max()) + 1, 2):
    print("[prof] tip u", u, runs(m[:, u]))
