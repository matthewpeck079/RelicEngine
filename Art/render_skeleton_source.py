# A mocap clip on its own skeleton, drawn as sticks (for files with no body, such as Mesh2Motion's): left bones blue,
# right red, the rest grey, filmed in one frame from the front, both sides, above and below (the recipe's reference).
#   blender -b --factory-startup --python render_skeleton_source.py -- <out dir> <glb> <clip|*> <frame> [prefix]
import bpy, bmesh, os, sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out, glb, clip, frame = args[0], args[1], args[2], int(args[3])
prefix = args[4] if len(args) > 4 else ""
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
sc = bpy.context.scene
rig = next(o for o in sc.objects if o.type == 'ARMATURE')
for o in list(sc.objects):
    if o.type == 'MESH': bpy.data.objects.remove(o)
act = bpy.data.actions[0] if clip == "*" else bpy.data.actions[clip]
ad = rig.animation_data or rig.animation_data_create()
for t in ad.nla_tracks: t.mute = True
ad.action = act
if hasattr(ad, "action_slot") and act.slots: ad.action_slot = act.slots[0]
sc.frame_set(frame)
bpy.context.view_layer.update()
W = rig.matrix_world
me = bpy.data.meshes.new("sticks"); ob = bpy.data.objects.new("sticks", me); sc.collection.objects.link(ob)
for name, rgb in (("L", (0.1, 0.3, 1.0)), ("R", (1.0, 0.15, 0.1)), ("C", (0.7, 0.7, 0.7))):
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1); me.materials.append(m)
bm = bmesh.new()
for pb in rig.pose.bones:
    a, b = W @ pb.head, W @ pb.tail
    if (b - a).length < 1e-5: continue
    n = pb.name.lower()
    side = 0 if n.endswith(("_l", ".l")) or "_l_" in n or "left" in n else 1 if n.endswith(("_r", ".r")) or "_r_" in n or "right" in n else 2
    hand = any(k in n for k in ("index", "middle", "ring", "pinky", "thumb", "hand"))
    r = 0.004 if hand else 0.012
    res = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=r, radius2=r * 0.6, depth=(b - a).length)
    rot = Vector((0, 0, 1)).rotation_difference((b - a).normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=rot, verts=res["verts"])
    bmesh.ops.translate(bm, vec=(a + b) / 2, verts=res["verts"])
    for f in {f for v in res["verts"] for f in v.link_faces}: f.material_index = side
bm.to_mesh(me); bm.free()
sc.render.engine = 'BLENDER_EEVEE'; sc.view_settings.view_transform = 'Standard'
sc.render.resolution_x, sc.render.resolution_y = 600, 600
w = bpy.data.worlds.new("w"); sc.world = w; w.color = (0.35, 0.37, 0.4)
sun = bpy.data.objects.new("s", bpy.data.lights.new("s", 'SUN')); sc.collection.objects.link(sun); sun.rotation_euler = (0.5, 0.3, 0.8)
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
pts = [W @ p.head for p in rig.pose.bones if "hand" in p.name.lower()]
mid = sum(pts, Vector()) / len(pts)
fwd = W.to_quaternion() @ Vector((0, -1, 0))   # these bodies face -Y in Blender
left = Vector((0, 0, 1)).cross(fwd).normalized()
for name, d in (("front", fwd + Vector((0, 0, 0.1))), ("left", left), ("right", -left), ("above", Vector((0, 0, 1)) + fwd * 0.15),
                ("below", Vector((0, 0, -1)) + fwd * 0.3)):
    d = d.normalized()
    cam.location = mid + d * 1.1
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, prefix + name + ".png")
    bpy.ops.render.render(write_still=True)
print("[skeleton source] rendered", act.name, frame, "to", out)
