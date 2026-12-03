# Export the explorer for Roblox: the rigged body (GLB, rest pose, no animation) and the mocap clips as an .rbxmx
# Folder of ModuleScripts (one per clip: per-bone local rotations relative to rest, hips translation in metres), plus
# each locomotion clip's speed measured from its planted toes and the jump's push-off frame.
# Run: blender -b explorer_new.blend --python export_explorer.py -- <UAL glb> <out dir>
import bpy, sys, os, math, json
from mathutils import Vector, Quaternion

args = sys.argv[sys.argv.index("--") + 1:]
UAL, OUT = args[0], args[1]
os.makedirs(OUT, exist_ok=True)
log = lambda *a: print("[export]", *a, flush=True)
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")

# 1. the body
bpy.ops.object.select_all(action="DESELECT")
for o in bpy.data.objects:
    if o.type in ("ARMATURE", "MESH"): o.select_set(True)
glb = os.path.join(OUT, "BloxExplorer.glb")
bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", use_selection=True, export_animations=False,
                          export_skins=True, export_apply=True, export_yup=True, export_def_bones=False)
log("body", glb, os.path.getsize(glb) // 1024, "KB")

# 2. the clips
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=UAL)
for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
CLIPS = {   # game name: UAL action. Walk_Formal is the upright walk (Walk_Loop is a hunched shuffle).
    "idle": "Idle_Loop", "walk": "Walk_Formal_Loop", "jog": "Jog_Fwd_Loop", "sprint": "Sprint_Loop",
    "jump_start": "Jump_Start", "jump": "Jump_Loop", "land": "Jump_Land",
    "pistol_idle": "Pistol_Idle_Loop", "pistol_aim": "Pistol_Aim_Neutral", "pistol_shoot": "Pistol_Shoot",
    "pistol_reload": "Pistol_Reload", "roll": "Roll", "death": "Death01",
}
sc = bpy.context.scene
FPS = sc.render.fps / sc.render.fps_base
ad = rig.animation_data or rig.animation_data_create()
bones = [pb.name for pb in rig.pose.bones]
MOVE = {"root", "DEF-hips"}

def num(x): return ("%.4f" % x).rstrip("0").rstrip(".").replace("-0", "-0") if abs(x) >= 5e-5 else "0"

def toe_world(side):
    pb = rig.pose.bones["DEF-toe." + side]
    return rig.matrix_world @ pb.tail

meta = {"fps": FPS, "bones": bones, "clips": {}}
modules = {}
for game, act in CLIPS.items():
    a = bpy.data.actions[act]
    ad.action = a
    if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    frames = list(range(f0, f1 + 1))
    q = {b: [] for b in bones}; p = {b: [] for b in MOVE}
    toes = {"L": [], "R": []}; ankles = {"L": [], "R": []}
    for f in frames:
        sc.frame_set(f)
        for pb in rig.pose.bones:
            r = pb.matrix_basis.to_quaternion().normalized()
            q[pb.name].append((r.x, r.y, r.z, r.w))
            if pb.name in MOVE:
                t = pb.matrix_basis.to_translation(); p[pb.name].append((t.x, t.y, t.z))
        for s in ("L", "R"):
            toes[s].append(toe_world(s))
            ankles[s].append(rig.matrix_world @ rig.pose.bones["DEF-foot." + s].head)
    # speed from the planted toe: in an in-place cycle the foot on the ground slides back at the walking speed
    # The treadmill: over one whole cycle, how far the foot on the ground is carried back (he faces -Y: back is +Y),
    # per second. Played at that speed, the planted foot stands still on the ground.
    # In an in-place loop each ankle sweeps from its front-most to its back-most point while planted (one step
    # length) and swings back in the air, and there are two steps per cycle: speed = step length / half the cycle.
    reach = [max(a.y for a in ankles[s]) - min(a.y for a in ankles[s]) for s in ("L", "R")]
    speed = (sum(reach) / 2) / max(1e-6, (len(frames) - 1) / FPS / 2)
    info = {"action": act, "frames": len(frames), "speed": round(speed, 3), "loop": act.endswith("_Loop")}
    if game == "jump_start":   # push-off: the first frame both toes are off the ground
        lift = next((i for i in range(len(frames)) if min(toes["L"][i].z, toes["R"][i].z) > 0.05), None)
        info["pushoff"] = lift
    meta["clips"][game] = info
    # the module: animated bones only (a bone that never leaves rest is left out: the player keeps it at rest)
    lines = ["return {", f"\tfps = {num(FPS)},", f"\tframes = {len(frames)},", "\tq = {"]
    for b in bones:
        seq = q[b]
        if all(abs(x) < 1e-4 and abs(y) < 1e-4 and abs(z) < 1e-4 for x, y, z, w in seq): continue
        if all(max(abs(seq[0][k] - s[k]) for k in range(4)) < 1e-4 for s in seq): seq = seq[:1]   # constant
        lines.append(f'\t\t["{b}"] = {{' + ",".join(num(c) for s in seq for c in s) + "},")
    lines.append("\t},"); lines.append("\tp = {")
    for b in MOVE:
        seq = p[b]
        if all(abs(c) < 1e-4 for s in seq for c in s): continue
        lines.append(f'\t\t["{b}"] = {{' + ",".join(num(c) for s in seq for c in s) + "},")
    lines.append("\t},"); lines.append("}")
    modules[game] = "\n".join(lines)
    log(game, act, "frames", len(frames), "speed", info["speed"], "pushoff", info.get("pushoff"), "chars", len(modules[game]))

idx = ["-- The explorer's mocap clips (Quaternius Universal Animation Library, CC0), exported by export_explorer.py.",
       "-- Each clip module: q[bone] = flat x,y,z,w per frame, the bone's turn from its rest pose in its own frame;",
       "-- p[bone] = flat x,y,z per frame, its move from rest in metres (multiply by the body's scale).",
       "return {", f"\tfps = {num(FPS)},", "\tclips = {"]
for g, i in meta["clips"].items():
    extra = f", pushoff = {i['pushoff']}" if i.get("pushoff") is not None else ""
    idx.append(f'\t\t{g} = {{ action = "{i["action"]}", frames = {i["frames"]}, speed = {i["speed"]}, loop = {str(i["loop"]).lower()}{extra} }},')
idx.append("\t},"); idx.append("}")

def item(cls, name, source, ref):
    return (f'<Item class="{cls}" referent="RBX{ref}"><Properties><string name="Name">{name}</string>'
            f'<ProtectedString name="Source"><![CDATA[{source}]]></ProtectedString></Properties></Item>')
xml = ['<roblox xmlns:xmime="http://www.w3.org/2005/05/xmlmime" version="4">',
       '<Item class="Folder" referent="RBX0"><Properties><string name="Name">ExplorerClips</string></Properties>',
       item("ModuleScript", "Index", "\n".join(idx), 1)]
for n, (g, src) in enumerate(modules.items()):
    xml.append(item("ModuleScript", g, src, n + 2))
xml.append("</Item></roblox>")
rbx = os.path.join(OUT, "ExplorerClips.rbxmx")
with open(rbx, "w", encoding="utf-8") as fh: fh.write("".join(xml))
log("clips", rbx, os.path.getsize(rbx) // 1024, "KB")
with open(os.path.join(OUT, "explorer_clips_meta.json"), "w") as fh: json.dump(meta, fh, indent=1)
