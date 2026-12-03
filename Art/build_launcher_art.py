# The launcher's hero picture: the explorer in his idle pose, lit warm from the front and cool from behind,
# on a see-through background. Writes Content/Textures/launcher_hero.png.
#   blender --background --factory-startup --python Art/build_launcher_art.py [-- <out.png> [frame]]
import bpy, math, os, sys
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else os.path.join(ROOT, "Content", "Textures", "launcher_hero.png")
FRAME_AT = float(args[1]) if len(args) > 1 else 0.35   # how far into the idle clip (0..1)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "Content", "Models", "explorer_full.glb"))
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
# Only the skinned body: the file also holds a 2 m helper cube that would throw the framing off.
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]
for o in bpy.data.objects:
    if o.type == 'MESH' and o not in meshes: o.hide_render = True

# Pose him from the idle clip (never the rest pose).
idle = next(a for a in bpy.data.actions if a.name.split("|")[-1].lower() == "idle")
ad = arm.animation_data or arm.animation_data_create()
for t in list(ad.nla_tracks): ad.nla_tracks.remove(t)
ad.action = idle
if hasattr(ad, "action_slot") and getattr(idle, "slots", None) and len(idle.slots): ad.action_slot = idle.slots[0]
f0, f1 = idle.frame_range
scene = bpy.context.scene
scene.frame_set(int(round(f0 + (f1 - f0) * FRAME_AT)))
bpy.context.view_layer.update()

# Frame him: bounds of the posed body.
pts = []
dg = bpy.context.evaluated_depsgraph_get()
for m in meshes:
    ev = m.evaluated_get(dg)
    me = ev.to_mesh()
    pts += [m.matrix_world @ v.co for v in me.vertices]
    ev.to_mesh_clear()
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
centre = (lo + hi) / 2
height = hi.z - lo.z
print(f"[hero] bounds {lo} .. {hi}, height {height:.2f}")

# The face points down -Y in Blender (glTF +Z forward). A three-quarter view from his left-front, a little low.
yaw = math.radians(28)
dist = height * 1.16 / (2 * math.tan(math.atan(18 / 70)))   # 70 mm on a portrait frame: he fills ~92% of its height
cam_target = Vector((centre.x, centre.y, lo.z + height * 0.5))
cam_pos = cam_target + Vector((math.sin(yaw) * dist, -math.cos(yaw) * dist, -height * 0.06))
cam_data = bpy.data.cameras.new("cam"); cam_data.lens = 70
cam = bpy.data.objects.new("cam", cam_data); scene.collection.objects.link(cam)
cam.location = cam_pos
cam.rotation_euler = (cam_target - cam_pos).to_track_quat('-Z', 'Y').to_euler()
scene.camera = cam

def light(name, kind, energy, colour, pos, size=1.0):
    d = bpy.data.lights.new(name, kind); d.energy = energy; d.color = colour
    if kind == 'AREA': d.size = size
    o = bpy.data.objects.new(name, d); scene.collection.objects.link(o)
    o.location = pos
    o.rotation_euler = (cam_target - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()

c = cam_target
light("key", 'AREA', 260, (1.0, 0.78, 0.52), (c.x + 2.2, c.y - 2.0, c.z + 1.6), 1.6)    # warm sun, front-left of frame
light("rim", 'AREA', 420, (0.45, 0.68, 1.0), (c.x - 1.8, c.y + 2.2, c.z + 1.2), 1.0)    # cool rim from behind
light("fill", 'AREA', 40, (0.85, 0.75, 0.65), (c.x - 2.5, c.y - 2.5, c.z), 3.0)         # soft fill, keeps the shadow side readable

world = bpy.data.worlds.new("w"); scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.04, 0.035, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.6

scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items.keys() else 'BLENDER_EEVEE_NEXT'
scene.render.film_transparent = True
scene.render.resolution_x, scene.render.resolution_y = 900, 1400
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.view_settings.view_transform = 'AgX' if 'AgX' in [i.identifier for i in scene.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Filmic'
scene.view_settings.look = 'None'
scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print(f"[hero] wrote {OUT}")
