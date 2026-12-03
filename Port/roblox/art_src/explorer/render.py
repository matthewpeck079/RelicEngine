# Render the explorer blend from the front, the side and 3/4, optionally posed on a frame of a UAL action.
# Run: blender -b <blend> --python render.py -- <out prefix> [<UAL glb> <action> <frame>]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:]
prefix = args[0]
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
if len(args) >= 4:
    glb, action, frame = args[1], args[2], int(args[3])
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=glb)
    for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
    rig.animation_data_create(); rig.animation_data.action = bpy.data.actions[action]
    if hasattr(rig.animation_data, "action_slot") and bpy.data.actions[action].slots:
        rig.animation_data.action_slot = bpy.data.actions[action].slots[0]
    bpy.context.scene.frame_set(frame)
sc = bpy.context.scene
for m in bpy.data.materials:   # Workbench shows the viewport colour, not the node colour
    if m.use_nodes and "Principled BSDF" in m.node_tree.nodes:
        m.diffuse_color = m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"; sc.display.shading.color_type = "MATERIAL"
sc.display.shading.show_shadows = True; sc.display.shading.show_cavity = True
sc.render.resolution_x, sc.render.resolution_y = 700, 900
sc.world = sc.world or bpy.data.worlds.new("W")
cam_d = bpy.data.cameras.new("Cam"); cam_d.lens = 70
cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam
target = Vector((0, 0, 0.95))
for name, ang, z, dist, tz in (("front", 0, 1.0, 5.2, 0.95), ("side", 90, 1.0, 5.2, 0.95), ("three", 35, 1.2, 5.2, 0.95), ("face", 15, 1.62, 1.6, 1.6)):
    a = math.radians(ang)
    t = Vector((0, 0, tz))
    cam.location = Vector((math.sin(a) * dist, -math.cos(a) * dist, z))
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = f"{prefix}_{name}.png"
    bpy.ops.render.render(write_still=True)
print("[render] done", prefix)
