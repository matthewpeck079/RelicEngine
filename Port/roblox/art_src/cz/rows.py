import bpy, sys
import numpy as np
img = bpy.data.images.load(sys.argv[sys.argv.index("--") + 1]); W, H = img.size
M = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[::-1, :, 3] >= 0.5
out = []
for v in range(420, 961, 20):
    idx = np.where(M[v, 56:599])[0]
    out.append("%d:%d-%d" % (v, 56 + idx[0], 56 + idx[-1] + 1))
print("[rows]", " ".join(out))
