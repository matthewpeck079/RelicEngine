# Silhouette gate: render the model side-on, framed exactly like the reference photo, and compare with its mask.
# Prints whole-gun IoU, per-region IoU, and the pixel deltas; writes a diff overlay (red = model only, blue = photo only).
# Run: blender -b akm.blend --python gate_iou.py -- <ref.png> <out dir>
import bpy, sys, os, numpy as np
from mathutils import Vector
REF, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
S = 2.904 / 1934.0
Z = lambda u: -1.548 + (1995.5 - u) * S
Yv = lambda v: 0.155 + (187.5 - v) * S
ref = bpy.data.images.load(REF); W, H = ref.size
mask = np.array(ref.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 3] >= 0.6
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type, sh.single_color = "FLAT", "SINGLE", (1, 1, 1)
sh.background_type, sh.background_color = "VIEWPORT", (0, 0, 0)
sh.show_cavity = sh.show_shadows = sh.show_specular_highlight = False
sc.view_settings.view_transform = "Standard"
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
sc.render.filter_size = 0.0
cam = bpy.data.objects.new("gatecam", bpy.data.cameras.new("gatecam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type, cam.data.ortho_scale = "ORTHO", W * S
zc, yc = Z(W / 2), Yv(H / 2)
cam.location = Vector((6, -zc, yc))
cam.rotation_euler = Vector((-1, 0, 0)).to_track_quat("-Z", "Y").to_euler()
cam.data.clip_end = 20
sc.render.filepath = os.path.join(OUT, "gate_render.png")
bpy.ops.render.render(write_still=True)
r = bpy.data.images.load(sc.render.filepath)
mod = np.array(r.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0] > 0.5
def iou(a, b): return (a & b).sum() / max(1, (a | b).sum())
print("[gate] IoU whole %.3f  model px %d  photo px %d" % (iou(mod, mask), mod.sum(), mask.sum()))
REG = {"stock": (61, 600, 130, 420), "receiver": (588, 1150, 100, 268), "grip": (555, 740, 268, 490),
       "trigger": (735, 895, 258, 340), "magazine": (895, 1230, 262, 625), "sight+handguards": (1060, 1490, 75, 266),
       "gas+barrel": (1478, 1866, 100, 232), "front sight+brake": (1866, 1996, 75, 226)}
for k, (u0, u1, v0, v1) in REG.items():
    a, b = mod[v0:v1, u0:u1], mask[v0:v1, u0:u1]
    ex, mi = (a & ~b), (~a & b)
    def where(m):
        if not m.any(): return "-"
        vv, uu = np.nonzero(m); return "u%d v%d" % (u0 + int(np.median(uu)), v0 + int(np.median(vv)))
    print("[gate] %-18s IoU %.3f  model-only %5d px (at %s)  photo-only %5d px (at %s)" % (k, iou(a, b), ex.sum(), where(ex), mi.sum(), where(mi)))
diff = np.zeros((H, W, 4), np.float32); diff[..., 3] = 1
both = mod & mask; diff[both] = (0.55, 0.55, 0.55, 1); diff[mod & ~mask] = (1, 0.1, 0.1, 1); diff[~mod & mask] = (0.2, 0.5, 1, 1)
o = bpy.data.images.new("diff", W, H, alpha=True); o.pixels[:] = diff[::-1].ravel()
o.filepath_raw = os.path.join(OUT, "gate_diff.png"); o.file_format = "PNG"; o.save()
print("[gate] diff", o.filepath_raw)
