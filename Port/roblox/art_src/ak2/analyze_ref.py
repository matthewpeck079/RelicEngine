# Look at the reference photo: alpha, colour classes, the gun's pixel extent. Writes debug images.
# Run: blender -b --python analyze_ref.py -- <ref.png> <out dir>
import bpy, sys, os, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
img = bpy.data.images.load(a[0])
W, H = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1]   # top-down rows
rgb, al = px[..., :3], px[..., 3]
print("[ref] size", W, H, "alpha hist", np.histogram(al, bins=[0, .01, .25, .5, .75, .99, 1.01])[0].tolist())
lum = rgb.mean(-1)
sat = rgb.max(-1) - rgb.min(-1)
print("[ref] opaque px", int((al > .5).sum()))
# what the opaque-but-pale leftovers look like (white/grey patches)
pale = (al > .5) & (lum > 0.55) & (sat < 0.12)
print("[ref] pale opaque px", int(pale.sum()))
def save(name, arr):
    out = bpy.data.images.new(name, W, H, alpha=False)
    rgba = np.ones((H, W, 4), np.float32); rgba[..., :3] = arr[..., None] if arr.ndim == 2 else arr
    out.pixels[:] = rgba[::-1].ravel()
    out.filepath_raw = os.path.join(a[1], name + ".png"); out.file_format = "PNG"; out.save()
save("dbg_alpha", al)
save("dbg_pale", pale.astype(np.float32))
