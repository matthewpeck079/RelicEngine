# Probe: the AKM in each of the explorer's hands as placed in play. Prints finger joints in Frame space (to check
# against the game), finger and palm gaps to the gun, and renders close-ups of each hand.
# Run: blender -b explorer_rifle.blend --python ak_probe.py -- <out prefix> <relR 12> <relL 12> [pose json]
import bpy, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk, akkit as ak
from mathutils import Vector, Quaternion

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
REL = {"R": [float(x) for x in args[1].split(",")], "L": [float(x) for x in args[2].split(",")]}
POSE = args[3] if len(args) > 3 else None
rig, body, gun = ak.setup()
if POSE:
    data = json.load(open(POSE))
    for name, q in data["pose"].items():
        rig.pose.bones[name].rotation_mode = "QUATERNION"
        rig.pose.bones[name].rotation_quaternion = Quaternion(q)
    REL.update({k: v for k, v in data.get("rel", {}).items()})
    bpy.context.view_layer.update()
bvh = ak.gun_frame_bvh(gun)
def sd(p):
    loc, n, i, d = bvh.find_nearest(p)
    return d if (p - loc).dot(n) >= 0 else -d

sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type = "STUDIO", "MATERIAL"
sh.show_cavity = True
sh.background_type, sh.background_color = "VIEWPORT", (0.85, 0.85, 0.85)
sc.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
cam.data.clip_start = 0.005
sc.render.resolution_x, sc.render.resolution_y = 900, 700
VIEWS = {"R": {"centre": (0, -0.12, 0.42), "views": {"right": (0.9, 0.05, 0.05), "left": (-0.9, 0.05, 0.05), "below": (0.2, -0.9, -0.1), "front": (0.25, 0.1, -0.9)}},
         "L": {"centre": (0, 0.03, -0.40), "views": {"left": (-0.9, 0.0, 0.05), "right": (0.9, 0.0, 0.05), "below": (-0.2, -0.9, 0.1), "front": (-0.25, 0.1, -0.9)}}}
for side in ("R", "L"):
    rel = REL[side]
    ak.place(rig, side, gun, rel)
    F = lambda p: ak.to_frame(rig, side, rel, p)
    print("[akp]", side)
    for f in gk.FINGERS:
        pts, row = [], []
        for i in (1, 2, 3):
            n = f"DEF-{f}.0{i}.{side}"
            a, b = gk.bone_seg(rig, n)
            pts.append("(%.3f,%.3f,%.3f)" % tuple(F(a)))
            r = gk.finger_radius(rig, body, n) * ak.S
            fa, fb = F(a), F(b)
            g = min(sd(fa + (fb - fa) * (k / 6)) for k in range(7)) - r
            row.append("%+.1f" % (g / ak.S * 1000))
        print("[akp]  ", f, " ".join(pts), " gaps mm", row)
    palm = [F(p) for p in gk.body_verts(rig, body, "DEF-hand." + side)]
    ds = sorted(sd(p) for p in palm)
    print("[akp]   palm min %.1fmm 10th %.1fmm" % (ds[0] / ak.S * 1000, ds[len(ds) // 10] / ak.S * 1000))
    H = ak.frame_world(rig, side, rel)
    W = lambda q: H @ (Vector(q) / ak.S)
    C = W(VIEWS[side]["centre"])
    for k, off in VIEWS[side]["views"].items():
        cam.location = W(Vector(VIEWS[side]["centre"]) + Vector(off))
        fwd = (C - cam.location).normalized()       # roll: the gun's up is the picture's up
        up = (H.to_3x3() @ Vector((0, 1, 0))).normalized()
        x = fwd.cross(up).normalized(); y = x.cross(fwd)
        from mathutils import Matrix
        cam.rotation_euler = Matrix((x, y, -fwd)).transposed().to_euler()
        sc.render.filepath = f"{OUT}_{side}_{k}.png"
        bpy.ops.render.render(write_still=True)
print("[akp] renders", OUT)
