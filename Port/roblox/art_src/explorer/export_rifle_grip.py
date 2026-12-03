# The explorer's rifle hold for Roblox: Mesh2Motion's rifle-idle (CC0) copied bone for bone onto the explorer's
# Quaternius skeleton (Relic Engine's build_crew_full.copy_clip, the user-approved recipe), the left arm bent by
# two-bone IK so the left wrist sits where the source's does from its right hand (the recipe's support hand), then
# exported like the pistol stances: upper body only, a looped KeyframeSequence (export_roblox.py's format).
# Run: blender -b explorer_new.blend --python export_rifle_grip.py -- <out dir> <fit_ak json>
# (export_rifle.py plus the fingers closed round the AKM, fit_ak.py: both hands, every frame)
import bpy, sys, os, math, json
from mathutils import Matrix, Vector, Quaternion

OUT = sys.argv[sys.argv.index("--") + 1]
GRIP = json.load(open(sys.argv[sys.argv.index("--") + 2]))["pose"]
ART = r"C:\Users\mpeck\Downloads\RelicEngine\Art"
sys.path.insert(0, ART)
import build_crew_full as bcf
SRC = os.path.join(ART, "mocap", "mesh2motion", "rifle-idle.glb")
log = lambda *a: print("[rifle]", *a, flush=True)

rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
sc = bpy.context.scene
act, n = bcf.copy_clip(rig, SRC, "rifle_hold")
log("copied", n, "frames onto", rig.name)

# the support hand: where the source's left wrist is from its right hand, frame by frame
src_objs = bcf.imported(SRC)
src = next(o for o in src_objs if o.type == "ARMATURE")
sact = src.animation_data.action
f0, f1 = (int(round(x)) for x in sact.frame_range)
offs = []
for f in range(f0, f1 + 1):
    sc.frame_set(f)
    W = src.matrix_world
    offs.append((W @ src.pose.bones["hand_l"].head) - (W @ src.pose.bones["hand_r"].head))
src.animation_data.action = None
for o in src_objs: bpy.data.objects.remove(o)
bpy.data.actions.remove(sact)

rig.animation_data.action = act
if hasattr(rig.animation_data, "action_slot") and act.slots: rig.animation_data.action_slot = act.slots[0]
W, Wi = rig.matrix_world, rig.matrix_world.inverted()
up, fore, hand = (rig.pose.bones[k] for k in ("DEF-upper_arm.L", "DEF-forearm.L", "DEF-hand.L"))
moved = []
for i in range(n):
    sc.frame_set(i)
    tgt = W @ rig.pose.bones["DEF-hand.R"].head + offs[min(i, len(offs) - 1)]
    a, b, c = W @ up.head, W @ fore.head, W @ hand.head
    rots = {p: (W @ p.matrix).to_quaternion() for p in (up, fore, hand)}
    L1, L2 = (b - a).length, (c - b).length
    d = min(max((tgt - a).length, abs(L1 - L2) + 1e-4), L1 + L2 - 1e-4)
    u = (tgt - a).normalized()
    pole = (b - a) - u * (b - a).dot(u); pole.normalize()
    cos_a = (L1 * L1 + d * d - L2 * L2) / (2 * L1 * d)
    b2 = a + u * (L1 * cos_a) + pole * (L1 * math.sqrt(max(0.0, 1 - cos_a * cos_a)))
    c2 = a + u * d
    q1 = (b - a).rotation_difference(b2 - a)
    q2 = (q1 @ (c - b)).rotation_difference(c2 - b2)
    for p, head, rot in ((up, a, q1 @ rots[up]), (fore, b2, q2 @ q1 @ rots[fore]), (hand, c2, rots[hand])):
        p.matrix = Wi @ Matrix.LocRotScale(head, rot, None)
        bpy.context.view_layer.update()
        p.keyframe_insert("rotation_quaternion", frame=i)
    moved.append((c - c2).length)
log("support hand moved up to", round(max(moved), 3), "m onto the source's grip; hands apart",
    round(offs[0].length, 3), "m")

# export: upper body only (the legs' clip plays under it), each bone's turn from rest (Roblox Bone.Transform)
LOWER = {"root", "DEF-hips", "DEF-thigh.L", "DEF-shin.L", "DEF-foot.L", "DEF-toe.L",
         "DEF-thigh.R", "DEF-shin.R", "DEF-foot.R", "DEF-toe.R"}
FPS = sc.render.fps / sc.render.fps_base
parent = {bb.name: (bb.parent.name if bb.parent else None) for bb in rig.data.bones}
order = [bb.name for bb in rig.data.bones]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import neckfix   # the neck pulled back (mocap cleanup), as in every other clip
poses, before, after = [], [], []
for i in range(n):
    sc.frame_set(i)
    # the source bows the head 42 degrees off the chest's line at the gun: take three quarters of it out
    before.append(neckfix.lean(rig)); neckfix.pull_neck(rig, 0.75); after.append(neckfix.lean(rig))
    for b, q in GRIP.items():
        pb = rig.pose.bones[b]; pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion(q)
    bpy.context.view_layer.update()
    pose = {}
    for pb in rig.pose.bones:
        m = pb.matrix_basis.copy(); m.translation = Vector((0, 0, 0))   # rotations only (the clip has no hips)
        pose[pb.name] = m
    poses.append(pose)
log("neck lean off the chest: mean", round(sum(before) / len(before), 1), "->", round(sum(after) / len(after), 1), "deg")
moving = {b for b in order if b not in LOWER and any(p[b].to_quaternion().angle > 1e-4 for p in poses)}
keep = set(moving)
for b in list(moving):
    p = parent[b]
    while p: keep.add(p); p = parent[p]
kids = {}
for b in order:
    if b in keep: kids.setdefault(parent[b], []).append(b)
ref = [0]
def nref():
    ref[0] += 1; return f"RBX{ref[0]}"
def cf_xml(name, m):
    r, t = m.to_3x3(), m.to_translation()
    v = [t.x, t.y, t.z] + [r[i][j] for i in range(3) for j in range(3)]
    tags = ["X", "Y", "Z", "R00", "R01", "R02", "R10", "R11", "R12", "R20", "R21", "R22"]
    return f'<CoordinateFrame name="{name}">' + "".join(f"<{k}>{x:.5f}</{k}>" for k, x in zip(tags, v)) + "</CoordinateFrame>"
def pose_xml(b, pose):
    w = 1 if b in moving else 0
    m = pose[b] if w else Matrix.Identity(4)
    inner = "".join(pose_xml(c, pose) for c in kids.get(b, []))
    return (f'<Item class="Pose" referent="{nref()}"><Properties>{cf_xml("CFrame", m)}'
            f'<token name="EasingDirection">0</token><token name="EasingStyle">0</token>'
            f'<string name="Name">{b}</string><float name="Weight">{w}</float></Properties>{inner}</Item>')
kfs = []
for i, pose in enumerate(poses):
    body = "".join(pose_xml(c, pose) for c in kids.get(None, []))
    top = (f'<Item class="Pose" referent="{nref()}"><Properties>{cf_xml("CFrame", Matrix.Identity(4))}'
           f'<token name="EasingDirection">0</token><token name="EasingStyle">0</token>'
           f'<string name="Name">RootPart</string><float name="Weight">0</float></Properties>{body}</Item>')
    kfs.append(f'<Item class="Keyframe" referent="{nref()}"><Properties><string name="Name">Keyframe</string>'
               f'<float name="Time">{i / FPS:.5f}</float></Properties>{top}</Item>')
xml = ('<roblox xmlns:xmime="http://www.w3.org/2005/05/xmlmime" version="4">'
       f'<Item class="KeyframeSequence" referent="{nref()}"><Properties><bool name="Loop">true</bool>'
       f'<string name="Name">rifle_hold</string><token name="Priority">3</token></Properties>'
       + "".join(kfs) + "</Item></roblox>")
os.makedirs(OUT, exist_ok=True)
path = os.path.join(OUT, "Explorer_rifle_hold_grip.rbxmx")
with open(path, "w", encoding="utf-8") as fh: fh.write(xml)
log("wrote", path, n, "frames at", FPS, "fps,", len(moving), "bones,", os.path.getsize(path) // 1024, "KB")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "explorer_rifle.blend"))
