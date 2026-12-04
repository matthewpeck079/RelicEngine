# The source side of a side-by-side: a character's blend, or a mocap file's own mannequin, standing in one frame of a
# clip, filmed from the front, both sides, behind and the face, in plain light with Blender's Standard view (a
# material's colour shows as its design sRGB value where the light is 1).
#   blender -b --factory-startup --python render_body_source.py -- <out dir> <blend|glb> <clip> <frame> [prefix] [clip glb]
# (a blend without the clip takes it from [clip glb], the mocap file, by bone name)
# Writes <prefix>front.png, side_l.png, side_r.png, back.png, face.png (480x540; the face 480x480).
import bpy, math, os, sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out, path, clip, frame = args[0], args[1], args[2], int(args[3])
prefix = args[4] if len(args) > 4 else ""
os.makedirs(out, exist_ok=True)
if path.endswith(".blend"):
    bpy.ops.wm.open_mainfile(filepath=path)
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
sc = bpy.context.scene
rig = next(o for o in sc.objects if o.type == 'ARMATURE')
for o in sc.objects:
    if o.type in ('LIGHT', 'CAMERA'): bpy.data.objects.remove(o)
if clip == "*": clip = bpy.data.actions[0].name   # a file with one clip (Mesh2Motion's)
if clip not in bpy.data.actions:   # a body blend: the clip comes from the mocap file (same bone names)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=args[5])
    for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
ad = rig.animation_data or rig.animation_data_create()
for t in ad.nla_tracks: t.mute = True
ad.action = bpy.data.actions[clip]
if hasattr(ad, "action_slot") and ad.action.slots: ad.action_slot = ad.action.slots[0]
sc.frame_set(frame)
bpy.context.view_layer.update()
W = rig.matrix_world
pb = rig.pose.bones
bone = lambda *names: next(pb[n] for n in names if n in pb)   # Quaternius / Rigify names, or Mesh2Motion's
head = W @ bone("DEF-head", "head", "Head").head
hips = W @ bone("DEF-hips", "pelvis").head
feet = min((W @ bone(f"DEF-foot.{s}", f"foot_{s.lower()}").head).z for s in "LR")
sc.render.engine = 'BLENDER_EEVEE'
sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'; sc.view_settings.exposure = 0
if sc.world is None: sc.world = bpy.data.worlds.new("w")
sc.world.use_nodes = True
bg = next(n for n in sc.world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs[0].default_value = (0.3, 0.32, 0.36, 1); bg.inputs[1].default_value = 1.0
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 1.0; sun.data.angle = 0.2
bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 0, feet - 0.1))
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
fwd = (W.to_quaternion() @ Vector((0, -1, 0))).normalized()   # the body faces -Y
left = Vector((0, 0, 1)).cross(fwd).normalized()
def shoot(name, look_from, target, dist, lens, size):
    sc.render.resolution_x, sc.render.resolution_y = size
    cam.data.lens = lens
    d = look_from.normalized()
    cam.location = target + d * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    # the sun from over the camera's left shoulder, high
    sd = (d + left.cross(d) * 0 + Vector((0, 0, 1.2)) + d.cross(Vector((0, 0, 1))) * 0.5).normalized()
    sun.rotation_euler = (-sd).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, prefix + name + ".png")
    bpy.ops.render.render(write_still=True)
mid = Vector((hips.x, hips.y, (head.z + feet) / 2))
up = Vector((0, 0, 0.18))
shoot("front", fwd + up, mid, 3.6, 50, (480, 540))
shoot("side_l", left + up, mid, 3.6, 50, (480, 540))
shoot("side_r", -left + up, mid, 3.6, 50, (480, 540))
shoot("back", -fwd + up, mid, 3.6, 50, (480, 540))
shoot("face", fwd + Vector((0, 0, 0.05)), head + Vector((0, 0, 0.08)), 0.9, 50, (480, 480))
print("rendered", prefix, clip, frame, "to", out)
