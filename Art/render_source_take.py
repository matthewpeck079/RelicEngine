# The mocap as made, on its own skeleton (the animation recipe's reference column): films clips one after another
# on the source's own mannequin, a frame every 1/fps s, from the side or behind, the camera following the hips.
#   blender -b --factory-startup --python render_source_take.py -- <out dir> <side|back> <fps> <glb>:<clip>:<seconds> ...
# A clip shorter than its seconds loops; a hold ("<glb>:<clip>:<seconds>:<frame>") stands on one frame.
import bpy, math, os, sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out, view, fps, takes = args[0], args[1], float(args[2]), args[3:]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
rigs = {}
for t in takes:
    parts = t.split(":")
    if len(parts[0]) == 1: parts = [parts[0] + ":" + parts[1]] + parts[2:]   # a drive letter
    glb = parts[0]
    if glb in rigs: continue
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb)
    new = [o for o in bpy.data.objects if o not in before]
    rig = next(o for o in new if o.type == 'ARMATURE')
    rigs[glb] = (rig, new)
    for o in new: o.hide_render = True
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
sc.render.resolution_x, sc.render.resolution_y = 480, 540
sc.render.fps = 24
if sc.world is None: sc.world = bpy.data.worlds.new("w")
sc.world.color = (0.45, 0.5, 0.55)
bpy.ops.mesh.primitive_plane_add(size=40)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 45
n = 0
for t in takes:
    parts = t.split(":")
    if len(parts[0]) == 1: parts = [parts[0] + ":" + parts[1]] + parts[2:]
    glb, clip, secs = parts[0], parts[1], float(parts[2])
    hold = int(parts[3]) if len(parts) > 3 else None
    rig, objs = rigs[glb]
    for g, (r, os_) in rigs.items():
        for o in os_: o.hide_render = r is not rig
    act = bpy.data.actions[clip]
    rig.animation_data.action = act
    if hasattr(rig.animation_data, "action_slot") and act.slots: rig.animation_data.action_slot = act.slots[0]
    f0, f1 = act.frame_range
    for i in range(int(round(secs * fps))):
        f = hold if hold is not None else f0 + ((i / fps) * 24) % max(1, (f1 - f0))
        sc.frame_set(int(f), subframe=f - int(f))
        hips = rig.matrix_world @ next(pb for pb in rig.pose.bones if "hip" in pb.name.lower() or "pelvis" in pb.name.lower()).head
        focus = Vector((hips.x, hips.y, 0.95))
        d = Vector((-1, 0, 0.12)) if view == "side" else Vector((0, 1, 0.15))   # side: from his right (Blender front is -Y), as the game's "camera 90"
        cam.location = focus + d.normalized() * 4.2
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(out, f"f{n:04d}.png"); n += 1
        bpy.ops.render.render(write_still=True)
print("[source take]", n, "frames to", out, flush=True)
