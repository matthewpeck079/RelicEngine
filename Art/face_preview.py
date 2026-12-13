# A quick look at a body's head (Art/face_kit.py) without baking any clips: opens the body's blend, runs the same head
# steps build_roblox_body.py does, and renders the head front, three-quarter and profile with Eevee.
# Run: blender -b --factory-startup --python Art/face_preview.py -- explorer|wade [outdir]
import bpy, math, os, sys
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_roblox_body as B

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
who = args[0] if args else "explorer"
out = args[1] if len(args) > 1 else os.path.join(B.ART, "shots", "face_preview")
os.makedirs(out, exist_ok=True)
look = B.LOOKS[who]
bpy.ops.wm.open_mainfile(filepath=os.path.join(B.EXP, "out", look["blend"]))
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
B.close_nape(meshes); B.fix_hair(meshes)
if os.environ.get("RELIC_NO_FACE") != "1":
    import face_kit
    meshes = face_kit.make_head(meshes, rig, look)
skin = next(o for o in meshes if o.name == "Explorer_Skin")
if look.get("skin"):
    m = bpy.data.materials["Explorer_Skin_Mat"]; m.diffuse_color = look["skin"]
    n = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); n.inputs["Base Color"].default_value = look["skin"]
for o in meshes: print("[face preview]", o.name, len(o.data.vertices), "verts", flush=True)

sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE'
sc.render.resolution_x = sc.render.resolution_y = 640
world = bpy.data.worlds.new("w"); sc.world = world; world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.35, 0.38, 1); world.node_tree.nodes["Background"].inputs[1].default_value = 0.8
for rot, e in (((50, 0, -30), 3.5), ((60, 0, 140), 1.5)):
    l = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); l.data.energy = e
    l.rotation_euler = [math.radians(a) for a in rot]; sc.collection.objects.link(l)
    l.data.use_shadow = os.environ.get("RELIC_NO_SHADOW") != "1"
for o in meshes:   # vertex colours shown multiplied in (as the game does)
    for m in o.data.materials:
        if m and m.use_nodes and o.data.color_attributes:
            nt = m.node_tree; bs = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
            if not bs.inputs["Base Color"].is_linked:
                a = nt.nodes.new("ShaderNodeVertexColor"); mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
                mix.inputs[0].default_value = 1.0; mix.inputs[6].default_value = bs.inputs["Base Color"].default_value
                nt.links.new(a.outputs[0], mix.inputs[7]); nt.links.new(mix.outputs[2], bs.inputs["Base Color"])
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 85
head = Vector((0, -0.01, 1.70))
for name, yaw, d in (("front", 0, 0.75), ("three_quarter", 35, 0.75), ("profile", 90, 0.75), ("back", 180, 0.75), ("body", 20, 3.2), ("neck", 25, 0.55), ("eye", 20, 0.20), ("mouth", 25, 0.22)):
    a = math.radians(yaw)
    tgt = {"body": Vector((0, 0, 1.0)), "neck": Vector((0, -0.02, 1.57)), "eye": Vector((0.03, -0.09, 1.692)), "mouth": Vector((0, -0.09, 1.625))}.get(name, head)
    cam.location = tgt + Vector((math.sin(a) * -d * -1, -math.cos(a) * d, 0.03 * d))
    cam.location = tgt + Vector((d * math.sin(a), -d * math.cos(a), 0.03 * d))
    cam.rotation_euler = (math.radians(88), 0, a)
    sc.render.filepath = os.path.join(out, f"{who}_{name}.png")
    bpy.ops.render.render(write_still=True)
print("[face preview] wrote", out, flush=True)
