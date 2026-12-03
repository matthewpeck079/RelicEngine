# Export the explorer for Roblox at stud scale, and each mocap clip as a KeyframeSequence (.rbxmx) Roblox's Animator
# plays natively. Every pose is the bone's turn (and the hips' move) from its rest pose in its own frame, which is
# what Roblox's Bone.Transform is. Pistol clips carry the upper body only, so they lay over the legs' clip by priority.
# Run: blender -b explorer_new.blend --python export_roblox.py -- <UAL glb> <out dir> <height in studs>
import bpy, sys, os, json
from mathutils import Matrix

args = sys.argv[sys.argv.index("--") + 1:]
UAL, OUT, HEIGHT = args[0], args[1], float(args[2])
os.makedirs(OUT, exist_ok=True)
log = lambda *a: print("[roblox]", *a, flush=True)
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
dg = bpy.context.evaluated_depsgraph_get()
zs = [(o.matrix_world @ v.co).z for o in meshes for v in o.evaluated_get(dg).data.vertices]
S = HEIGHT / (max(zs) - min(zs))
log("scale", round(S, 4), "studs per metre")

CLIPS = {   # game name: (UAL action, priority, loop, upper body only)
    "idle": ("Idle_Loop", 0, True, False), "walk": ("Walk_Formal_Loop", 1, True, False),
    "jog": ("Jog_Fwd_Loop", 1, True, False), "sprint": ("Sprint_Loop", 1, True, False),
    "jump_start": ("Jump_Start", 2, False, False), "jump": ("Jump_Loop", 2, True, False),
    "land": ("Jump_Land", 2, False, False),
    "pistol_idle": ("Pistol_Idle_Loop", 3, True, True), "pistol_aim": ("Pistol_Aim_Neutral", 3, True, True),
}
LOWER = {"root", "DEF-hips", "DEF-thigh.L", "DEF-shin.L", "DEF-foot.L", "DEF-toe.L",
         "DEF-thigh.R", "DEF-shin.R", "DEF-foot.R", "DEF-toe.R"}

before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=UAL)
for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
sc = bpy.context.scene
FPS = sc.render.fps / sc.render.fps_base
ad = rig.animation_data or rig.animation_data_create()
parent = {b.name: (b.parent.name if b.parent else None) for b in rig.data.bones}
order = [b.name for b in rig.data.bones]

def cf_xml(name, m):
    r, t = m.to_3x3(), m.to_translation()
    v = [t.x, t.y, t.z] + [r[i][j] for i in range(3) for j in range(3)]
    tags = ["X", "Y", "Z", "R00", "R01", "R02", "R10", "R11", "R12", "R20", "R21", "R22"]
    return f'<CoordinateFrame name="{name}">' + "".join(f"<{k}>{x:.5f}</{k}>" for k, x in zip(tags, v)) + "</CoordinateFrame>"

meta = {}
ref = [0]
def nref():
    ref[0] += 1; return f"RBX{ref[0]}"

for game, (act, prio, loop, upper) in CLIPS.items():
    a = bpy.data.actions[act]
    ad.action = a
    if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    frames = list(range(f0, f1 + 1))
    poses, ankles, toes = [], {"L": [], "R": []}, {"L": [], "R": []}
    for f in frames:
        sc.frame_set(f)
        pose = {}
        for pb in rig.pose.bones:
            m = pb.matrix_basis.copy()
            m.translation = m.translation * S       # metres -> studs (the body is exported at stud scale)
            pose[pb.name] = m
        poses.append(pose)
        for s in ("L", "R"):
            ankles[s].append(rig.matrix_world @ rig.pose.bones["DEF-foot." + s].head)
            toes[s].append(rig.matrix_world @ rig.pose.bones["DEF-toe." + s].tail)
    # bones that never leave rest are left out (so another track can hold them); upper-body clips skip the legs
    moving = set()
    for b in order:
        if upper and b in LOWER: continue
        if any(not (p[b].to_quaternion().angle < 1e-4 and p[b].translation.length < 1e-4) for p in poses):
            moving.add(b)
    keep = set(moving)
    for b in list(moving):          # a kept bone's ancestors must exist as (weight 0) poses for the hierarchy
        p = parent[b]
        while p: keep.add(p); p = parent[p]
    kids = {}
    for b in order:
        if b in keep: kids.setdefault(parent[b], []).append(b)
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
           f'<Item class="KeyframeSequence" referent="{nref()}"><Properties><bool name="Loop">{"true" if loop else "false"}</bool>'
           f'<string name="Name">{game}</string><token name="Priority">{prio}</token></Properties>'
           + "".join(kfs) + "</Item></roblox>")
    path = os.path.join(OUT, f"Explorer_{game}.rbxmx")
    with open(path, "w", encoding="utf-8") as fh: fh.write(xml)
    # stride speed (in-place loops): ankle sweep (one step) over half the cycle, in studs/s
    info = {"frames": len(frames), "length": (len(frames) - 1) / FPS, "bones": len(moving)}
    if game in ("walk", "jog", "sprint"):
        reach = [max(p.y for p in ankles[s]) - min(p.y for p in ankles[s]) for s in ("L", "R")]
        info["speed"] = round(S * (sum(reach) / 2) / (info["length"] / 2), 3)
    if game == "jump_start":
        info["pushoff"] = next((i / FPS for i in range(len(frames)) if min(toes["L"][i].z, toes["R"][i].z) > 0.05), None)
    meta[game] = info
    log(game, "frames", len(frames), "bones", len(moving), info.get("speed", ""), info.get("pushoff", ""), os.path.getsize(path) // 1024, "KB")

# the body, at stud scale (applied, so the bones' rest translations are in studs too)
ad.action = None
for pb in rig.pose.bones: pb.matrix_basis.identity()
bpy.ops.object.select_all(action="DESELECT")
rig.scale = (S, S, S)
rig.select_set(True)
for o in meshes: o.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "BloxExplorerStuds.glb"), export_format="GLB", use_selection=True,
                          export_animations=False, export_skins=True, export_apply=True, export_yup=True)
with open(os.path.join(OUT, "explorer_clips.json"), "w") as fh: json.dump(meta, fh, indent=1)
log("body", os.path.getsize(os.path.join(OUT, "BloxExplorerStuds.glb")) // 1024, "KB", json.dumps(meta))
