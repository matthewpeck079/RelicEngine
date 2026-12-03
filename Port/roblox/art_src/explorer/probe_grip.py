# Probe: the CZ in the explorer's hand as placed in play. Prints finger joints in Frame space (to check against the
# game), palm and finger gaps to the gun, and renders close-ups.
# Run: blender -b explorer_new.blend --python probe_grip.py -- <UAL glb> <out prefix> <rel 12 comma-separated> [pose json]
import bpy, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk
from mathutils import Vector, Quaternion

args = sys.argv[sys.argv.index("--") + 1:]
UAL, OUT, REL = args[0], args[1], [float(x) for x in args[2].split(",")]
POSE = args[3] if len(args) > 3 else None
rig, body, gun, S = gk.setup(UAL)
if POSE:
    data = json.load(open(POSE))
    for name, q in data.get("pose", data).items():
        rig.pose.bones[name].rotation_mode = "QUATERNION"
        rig.pose.bones[name].rotation_quaternion = Quaternion(q)
    bpy.context.view_layer.update()
gk.place(rig, gun, REL, S)
bvh = gk.gun_bvh(gun)
print("[probe] S", round(S, 4))
for f in gk.FINGERS:
    pts = []
    for i in (1, 2, 3):
        a, b = gk.bone_seg(rig, f"DEF-{f}.0{i}.R")
        q = gk.to_frame(rig, REL, S, a)
        pts.append("(%.3f, %.3f, %.3f)" % tuple(q))
    print("[probe]", f, " ".join(pts))
for f in gk.FINGERS:
    row = []
    for i in (1, 2, 3):
        n = f"DEF-{f}.0{i}.R"
        r = gk.finger_radius(rig, body, n)
        row.append("%d r%.1fmm gap%+.1fmm" % (i, r * 1000, gk.capsule_gap(rig, bvh, n, r) * 1000))
    print("[probe] gap", f, " | ".join(row))
palm = gk.body_verts(rig, body, "DEF-hand.R")
ds = sorted(gk.signed(bvh, p) for p in palm)
print("[probe] palm verts", len(palm), "min %.1fmm  10th %.1fmm" % (ds[0] * 1000, ds[len(ds) // 10] * 1000))

# close-up renders
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type = "STUDIO", "MATERIAL"
sh.show_cavity = True
sh.background_type, sh.background_color = "VIEWPORT", (0.85, 0.85, 0.85)
sc.view_settings.view_transform = "Standard"
for o in gun:
    for s in o.material_slots:
        if s.material: s.material.diffuse_color = (0.12, 0.12, 0.13, 1)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 60
cam.data.clip_start = 0.005
H = gk.hand_world(rig) @ gk.rel_matrix(REL, S)
def W(q): return H @ (Vector(q) / S)
C = W((0, -0.03, 0.17))
views = {"left": (-0.9, 0.05, 0.1), "right": (0.9, 0.05, 0.1), "below": (0.25, -0.9, -0.2), "front": (0.3, 0.1, -0.9), "back": (-0.15, 0.35, 0.9)}
for k, off in views.items():
    cam.location = W(Vector((0, -0.03, 0.17)) + Vector(off))
    cam.rotation_euler = (C - cam.location).to_track_quat("-Z", "Y").to_euler()
    # roll so world up stays up-ish: track with Y up in world
    sc.render.resolution_x, sc.render.resolution_y = 900, 700
    sc.render.filepath = f"{OUT}_{k}.png"
    bpy.ops.render.render(write_still=True)
print("[probe] renders", OUT)
