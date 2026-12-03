# The source for the guns' grips: the Roblox game's own fit, in Blender, filmed close up on both hands, to hold the
# game's hands against (the animation recipe: check the hands up close against the source before looking in game).
#   blender -b <Port/roblox/art_src/explorer/akgrip/clip23/explorer_rifle.blend> --python render_grip_source.py -- rifle <out dir>
#   blender -b <Port/roblox/art_src/explorer/out/explorer_new.blend> --python render_grip_source.py -- pistol <out dir>
# Places the gun exactly as the fit did (akkit / gripkit: the gun's Frame in the hand bone's space), with the fitted
# fingers, and renders the hands from the right, the left, above and below.
import bpy, json, math, os, sys
from mathutils import Matrix, Vector, Quaternion

ART = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(ART, "..", "Port", "roblox", "art_src")
EXP = os.path.join(SRC, "explorer")
sys.path.insert(0, ART)
import build_roblox_body as B   # its paths, scale and gun tables (main() only runs from the command line)

which, out = sys.argv[sys.argv.index("--") + 1:][:2]
os.makedirs(out, exist_ok=True)
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
ad = rig.animation_data or rig.animation_data_create()
if which == "rifle":
    fit = json.load(open(os.path.join(EXP, "akgrip", "fit23.json")))
    act, rel, gun, scale = bpy.data.actions["rifle_hold"], fit["rel"]["R"], B.AK, B.AK["scale"]
else:
    fit = json.load(open(os.path.join(EXP, "grip", "fit3.json")))
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=B.UAL)
    for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
    act, rel, gun, scale = bpy.data.actions["Pistol_Aim_Neutral"], fit["rel"], B.CZ, B.CZ["scale"]
ad.action = act
if hasattr(ad, "action_slot") and act.slots: ad.action_slot = act.slots[0]
bpy.context.scene.frame_set(int(act.frame_range[0]))
basis = {pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones}
ad.action = None
for pb in rig.pose.bones: pb.matrix_basis = basis[pb.name]
for n, q in fit["pose"].items():
    pb = rig.pose.bones[n]; pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion(q)
bpy.context.view_layer.update()
objs = B.load_gun(gun)
model = {o: o.matrix_world.copy() for o in objs.values()}
W = rig.matrix_world
sc = bpy.context.scene
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam)
cam.data.lens = 50; sc.camera = cam
for d, e in ((Vector((1, 0.4, 0.3)), 3.0), (Vector((-1, 0.4, 0.3)), 3.0), (Vector((-0.2, 0.3, 1)), 2.0)):
    L = bpy.data.objects.new("l", bpy.data.lights.new("l", 'SUN')); sc.collection.objects.link(L)
    L.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); L.data.energy = e
if sc.world is None: sc.world = bpy.data.worlds.new("w")
sc.world.color = (0.35, 0.35, 0.38)
sc.render.engine = 'BLENDER_EEVEE'
sc.render.resolution_x, sc.render.resolution_y = 640, 480
# Each hand with the gun where its own fit put it (the game holds the gun in both at once).
for side in (("R", "L") if which == "rifle" else ("R",)):
    r = rel[side] if isinstance(rel, dict) else rel
    M = W @ rig.pose.bones["DEF-hand." + side].matrix @ B.frame_matrix(r) @ Matrix.Diagonal((scale / B.S,) * 3 + (1,)) @ B.A
    for o, m in model.items(): o.matrix_world = M @ m
    bpy.context.view_layer.update()
    pb = rig.pose.bones
    fist = sum((W @ pb[f"DEF-f_{f}.01.{side}"].head for f in ("index", "middle", "ring", "pinky")), Vector()) / 4
    out_x = -1 if side == "R" else 1   # the body faces -Y: its right is -X
    for name, d in (("out", Vector((out_x, -0.3, 0.2))), ("in", Vector((-out_x, -0.3, 0.2))),
                    ("above", Vector((0, -0.2, 1))), ("below", Vector((0, -0.2, -1)))):
        d.normalize()
        cam.location = fist + d * float(os.environ.get("GRIP_DIST", "0.32"))
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(out, f"source_{which}_{side}_{name}.png")
        bpy.ops.render.render(write_still=True)
print("[grip source] rendered", which, "to", out, flush=True)
