# A new, original explorer for Bloxcharted, built on Quaternius' CC0 mannequin (the same 53-bone skeleton the mocap
# was captured on, so the clips play on him as made). Clothes are shells cut from the body by skin weights and pushed
# out along the normals, so they carry the body's own weights and bend exactly with it.
# Run: blender -b --factory-startup --python build_explorer.py -- <UAL glb> <out dir>
import bpy, bmesh, sys, os, math
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = args[0], args[1]
VARIANT = args[2] if len(args) > 2 else "rook"   # "rook" (the player) or "wade" (his older partner)
WADE = VARIANT == "wade"
os.makedirs(OUT, exist_ok=True)

for o in list(bpy.data.objects): bpy.data.objects.remove(o)
bpy.ops.import_scene.gltf(filepath=SRC)
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
body = bpy.data.objects["Mannequin"]
for o in list(bpy.data.objects):
    if o.type == "MESH" and o is not body: bpy.data.objects.remove(o)
# rest pose only (no action on the rig while building)
rig.animation_data_clear() if rig.animation_data else None
for pb in rig.pose.bones: pb.matrix_basis.identity()
bpy.context.view_layer.update()

W = body.matrix_world
names = [g.name for g in body.vertex_groups]
def dominant(v):
    best, bw = None, 0.0
    for g in v.groups:
        if g.weight > bw: best, bw = names[g.group], g.weight
    return best

def bone_head(n): return rig.matrix_world @ rig.data.bones[n].head_local
def bone_tail(n): return rig.matrix_world @ rig.data.bones[n].tail_local
def along(p, n):   # 0 at the bone's head, 1 at its tail
    h, t = bone_head(n), bone_tail(n)
    d = t - h
    return (p - h).dot(d) / d.length_squared

zs = [(W @ v.co).z for v in body.data.vertices]
HEIGHT = max(zs) - min(zs)
hips_z = bone_head("DEF-hips").z
BELT_Z = hips_z + 0.06            # the waistline: shirt tucked in above, jeans below
head_h = bone_head("DEF-head")
log = lambda *a: print("[explorer]", *a, flush=True)
log("height", round(HEIGHT, 3), "hips", round(hips_z, 3))

SHIRT_BONES = {"DEF-spine.001", "DEF-spine.002", "DEF-spine.003", "DEF-shoulder.L", "DEF-shoulder.R",
               "DEF-upper_arm.L", "DEF-upper_arm.R", "DEF-hips", "DEF-neck"}
def region(v):
    p = W @ v.co
    b = dominant(v)
    if b is None: return "skin"
    if b in ("DEF-foot.L", "DEF-foot.R", "DEF-toe.L", "DEF-toe.R"): return "boots"
    if b in ("DEF-shin.L", "DEF-shin.R"):
        return "boots" if along(p, b) > 0.72 else "jeans"
    if b in ("DEF-thigh.L", "DEF-thigh.R"): return "jeans"
    if b in ("DEF-forearm.L", "DEF-forearm.R"):
        # Rook's sleeves are rolled to just below the elbow; Wade keeps his down to the wrist
        return "shirt" if along(p, b) < (0.92 if WADE else 0.28) else "skin"
    if b == "DEF-neck":
        return "shirt" if p.z < bone_head("DEF-neck").z + 0.02 else "skin"   # open collar
    if b in SHIRT_BONES:
        return "shirt" if p.z > BELT_Z else "jeans"
    if b == "DEF-head":
        back = (p - head_h)
        if WADE and p.z > head_h.z - 0.05 and (
                (back.y < -0.02 and p.z < head_h.z + 0.07)                                    # jaw, chin, upper lip line
                or (abs(p.x) > 0.055 and back.y < 0.035 and p.z < head_h.z + 0.125)):        # up the cheeks into sideburns
            return "beard"   # a full beard, joined to the hair at the sideburns
        if p.z > head_h.z + 0.10 and (back.y > -0.05 or p.z > head_h.z + 0.185): return "hair"   # hairline well up the forehead
        if back.y > 0.03 and p.z > head_h.z + 0.02: return "hair"
        return "skin"
    return "skin"

vreg = [region(v) for v in body.data.vertices]

def shell(name, keep, push, rim, color, roughness=0.9, smooth=0):
    """Duplicate the body, keep the faces whose vertices are all in `keep`, push them out along the normals."""
    me = body.data.copy()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.matrix_world = body.matrix_world
    ob.parent = rig
    ob.matrix_parent_inverse = body.matrix_parent_inverse.copy()
    mod = ob.modifiers.new("Armature", "ARMATURE"); mod.object = rig
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    gone = [f for f in bm.faces if not all(vreg[v.index] in keep for v in f.verts)]
    bmesh.ops.delete(bm, geom=gone, context="FACES")
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    # cloth doesn't follow the mannequin's plate seams and knee balls: relax the shell first (open edges stay put)
    inner = [v for v in bm.verts if not v.is_boundary]
    for _ in range(smooth):
        bmesh.ops.smooth_vert(bm, verts=inner, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update()
    for v in bm.verts: v.co += v.normal * push
    bm.to_mesh(me); bm.free()
    if rim > 0:
        s = ob.modifiers.new("Rim", "SOLIDIFY"); s.thickness = rim; s.offset = -1; s.use_rim = True
        bpy.context.view_layer.objects.active = ob
        ob.modifiers.move(1, 0)   # thicken before the armature deforms it
    m = bpy.data.materials.new(name + "_Mat"); m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1); bsdf.inputs["Roughness"].default_value = roughness
    me.materials.clear(); me.materials.append(m)
    log(name, "faces", len(me.polygons))
    return ob

def srgb(r, g, b):   # sRGB 0-255 -> linear, for the material colours
    f = lambda c: (c / 255) / 12.92 if c / 255 <= 0.04045 else ((c / 255 + 0.055) / 1.055) ** 2.4
    return (f(r), f(g), f(b))

SKIN, SHIRT, DENIM, BOOT, HAIR, BELT = srgb(214, 160, 122), srgb(62, 96, 58), srgb(58, 78, 108), srgb(104, 70, 44), srgb(52, 36, 26), srgb(64, 42, 28)
if WADE:   # fair skin, khaki field shirt, olive trousers, dark boots, grey hair and beard
    SKIN, SHIRT, DENIM, BOOT, HAIR, BELT = srgb(236, 196, 166), srgb(178, 152, 106), srgb(94, 92, 66), srgb(58, 44, 34), srgb(156, 152, 146), srgb(52, 38, 28)

shirt = shell("Explorer_Shirt", {"shirt"}, 0.014, 0.006, SHIRT, smooth=4)   # smoothing pulls in: push a bit further
jeans = shell("Explorer_Jeans", {"jeans"}, 0.012, 0.005, DENIM, smooth=4)
boots = shell("Explorer_Boots", {"boots"}, 0.014, 0.008, BOOT, 0.7)
hair = shell("Explorer_Hair", {"hair"}, 0.016, 0.010, HAIR, 0.8)
if WADE:
    shell("Explorer_Beard", {"beard"}, 0.009, 0.008, HAIR, 0.95, smooth=1)

# the belt: a band of the jeans' top 5 cm, pushed a little further out
bm = bmesh.new(); bm.from_mesh(jeans.data); bm.verts.ensure_lookup_table()
JW = jeans.matrix_world
gone = [f for f in bm.faces if not all(BELT_Z - 0.055 < (JW @ v.co).z for v in f.verts)]
bmesh.ops.delete(bm, geom=gone, context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.normal_update()
for v in bm.verts: v.co += v.normal * 0.006
belt_me = bpy.data.meshes.new("Explorer_Belt"); bm.to_mesh(belt_me); bm.free()
belt = bpy.data.objects.new("Explorer_Belt", belt_me); bpy.context.collection.objects.link(belt)
belt.matrix_world = jeans.matrix_world; belt.parent = rig; belt.matrix_parent_inverse = jeans.matrix_parent_inverse.copy()
for g in jeans.vertex_groups: belt.vertex_groups.new(name=g.name)
# copy weights by vertex position (the band's verts came from the jeans in order, so rebuild by nearest)
from mathutils.kdtree import KDTree
kd = KDTree(len(jeans.data.vertices))
for i, v in enumerate(jeans.data.vertices): kd.insert(v.co, i)
kd.balance()
for v in belt.data.vertices:
    _, i, _ = kd.find(v.co)
    for g in jeans.data.vertices[i].groups:
        belt.vertex_groups[g.group].add([v.index], g.weight, "REPLACE")
bm2 = belt.modifiers.new("Armature", "ARMATURE"); bm2.object = rig
s = belt.modifiers.new("Rim", "SOLIDIFY"); s.thickness = 0.012; s.offset = 0; belt.modifiers.move(1, 0)
mb = bpy.data.materials.new("Explorer_Belt_Mat"); mb.use_nodes = True
mb.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*BELT, 1)
belt.data.materials.append(mb)

# the body keeps only what shows: face, neck, forearms and hands
bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
covered = [f for f in bm.faces if all(vreg[v.index] in ("shirt", "jeans", "boots") for v in f.verts)]
bmesh.ops.delete(bm, geom=covered, context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.to_mesh(body.data); bm.free()
ms = bpy.data.materials.new("Explorer_Skin_Mat"); ms.use_nodes = True
ms.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*SKIN, 1)
ms.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6
body.data.materials.clear(); body.data.materials.append(ms)
for p in body.data.polygons: p.material_index = 0
body.name = "Explorer_Skin"

# eyes and brows, skinned rigidly to the head: found from the face's front-most points
head_verts = [W @ v.co for v, r in zip(body.data.vertices, [0] * len(body.data.vertices))]
def add_feature(name, loc, size, color):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=8, radius=1, location=loc)
    ob = bpy.context.active_object; ob.name = name; ob.scale = size
    bpy.ops.object.transform_apply(scale=True)
    g = ob.vertex_groups.new(name="DEF-head"); g.add(list(range(len(ob.data.vertices))), 1.0, "REPLACE")
    ob.parent = rig; ob.matrix_parent_inverse = rig.matrix_world.inverted()
    a = ob.modifiers.new("Armature", "ARMATURE"); a.object = rig
    m = bpy.data.materials.new(name + "_Mat"); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*color, 1)
    ob.data.materials.append(m)
    return ob

# the face's front: the head vertices with the smallest y (the mannequin faces -Y)
hv = [W @ v.co for v in bpy.data.objects["Explorer_Skin"].data.vertices]
face = [p for p in hv if abs(p.z - (head_h.z + 0.09)) < 0.02 and abs(p.x) < 0.06]
front_y = min(p.y for p in face) if face else head_h.y - 0.1
log("face front y", round(front_y, 3), "head y", round(head_h.y, 3))
EYE_Z = head_h.z + 0.12   # halfway between chin and crown
for side in (-1, 1):
    x = 0.032 * side
    near = [p for p in hv if p.y < head_h.y and abs(p.x - x) < 0.015 and abs(p.z - EYE_Z) < 0.015]   # front half only
    y = (min(p.y for p in near) if near else front_y) - 0.002   # the face is at -Y: just outside its surface
    add_feature("Explorer_Eye" + ("L" if side > 0 else "R"), (x, y, EYE_Z), (0.012, 0.005, 0.008), srgb(34, 28, 24))
    add_feature("Explorer_Brow" + ("L" if side > 0 else "R"), (x * 1.05, y - 0.002, EYE_Z + 0.021), (0.019, 0.005, 0.0045), HAIR)

# join the small head features into one object (fewer parts in Roblox)
feats = [o for o in bpy.data.objects if o.name.startswith(("Explorer_Eye", "Explorer_Brow"))]
bpy.ops.object.select_all(action="DESELECT")
for o in feats: o.select_set(True)
bpy.context.view_layer.objects.active = feats[0]
bpy.ops.object.join(); bpy.context.active_object.name = "Explorer_Face"

if WADE:
    # the bush hat: a felt crown over the top of the head, and a round brim, both riding the head bone
    FELT = srgb(128, 100, 66)
    crown_z = head_h.z + 0.15
    vreg_hat = ["hat" if (W @ v.co).z > crown_z else "-" for v in body.data.vertices]
    saved = vreg[:]
    vreg[:] = vreg_hat
    crown = shell("Explorer_HatCrown", {"hat"}, 0.034, 0.012, FELT, 0.95, smooth=2)
    vreg[:] = saved
    centre = (head_h.x, head_h.y + 0.005, crown_z + 0.01)
    bm = bmesh.new()
    ring_out, ring_in, seg = 0.175, 0.085, 32
    outer = [bm.verts.new((centre[0] + ring_out * math.cos(a), centre[1] + ring_out * math.sin(a) * 1.08, centre[2])) for a in [i / seg * math.tau for i in range(seg)]]
    inner = [bm.verts.new((centre[0] + ring_in * math.cos(a), centre[1] + ring_in * math.sin(a) * 1.15, centre[2] + 0.004)) for a in [i / seg * math.tau for i in range(seg)]]
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((outer[i], outer[j], inner[j], inner[i]))
    brim_me = bpy.data.meshes.new("Explorer_HatBrim"); bm.to_mesh(brim_me); bm.free()
    brim = bpy.data.objects.new("Explorer_HatBrim", brim_me); bpy.context.collection.objects.link(brim)
    g = brim.vertex_groups.new(name="DEF-head"); g.add(list(range(len(brim_me.vertices))), 1.0, "REPLACE")
    brim.parent = rig; brim.matrix_parent_inverse = rig.matrix_world.inverted()
    sol = brim.modifiers.new("Thick", "SOLIDIFY"); sol.thickness = 0.012
    arm = brim.modifiers.new("Armature", "ARMATURE"); arm.object = rig
    mh = bpy.data.materials.new("Explorer_HatBrim_Mat"); mh.use_nodes = True
    mh.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*FELT, 1)
    brim_me.materials.append(mh)
    bpy.data.objects.remove(bpy.data.objects["Explorer_Hair"])   # under the hat: grey shows at the sides and back
    # (the body has been trimmed since `saved` was made, so its vertex numbers no longer match: pick the hair again)
    vreg_hair = ["hair" if region(v) == "hair" and (W @ v.co).z < crown_z + 0.01 else "-" for v in body.data.vertices]
    vreg[:] = vreg_hair
    shell("Explorer_Hair", {"hair"}, 0.016, 0.010, HAIR, 0.8)
    vreg[:] = saved
name = f"explorer_{VARIANT}.blend" if WADE else "explorer_new.blend"
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, name))
log("saved", os.path.join(OUT, name))
for o in bpy.data.objects:
    if o.type == "MESH":
        dg = bpy.context.evaluated_depsgraph_get()
        e = o.evaluated_get(dg); tris = sum(len(p.vertices) - 2 for p in e.data.polygons)
        log("MESH", o.name, "tris", tris)
