# The player as a realistic character: the Fab "Survival Character" (Arberry, Standard License) put on the explorer's
# skeleton, so the engine drives it exactly like the modelled explorer (Game/SkinnedBody.cs, Game/CharacterRig.cs).
# Run from the project folder:
#   blender --background --factory-startup --python Art/build_real_character.py
# Reads (data only, nothing in them is run):
#   Art/downloads/backup_before_fab/Models/explorer.glb      the original explorer: its 13-bone rig and rest pose
#   Art/downloads/fab/survival_character.fbx                  the body (Epic/UE skeleton, no animations)
#   Art/downloads/fab/_unzipped/survival_character/Textures/Textures/...   its pictures (colour maps only are used)
# Writes Content/Models/explorer.glb (backs the old one up first if there's no backup yet).
#
# How: the Epic skeleton is posed so each arm and leg lies along the explorer's bones (arms 17 deg out and straight,
# legs straight down, feet forward), the mesh is baked in that pose with the Epic weights (twist bones included), then
# its weight groups are merged onto the explorer's 13 bones and it is bound to the explorer's rig unchanged.
# Only the bone heads matter to the engine (bind rotations cancel out), so those stay exactly as they were.
import bpy, math, os, shutil, sys, traceback
import numpy as np
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(ART, ".."))
FAB = os.path.join(ART, "downloads", "fab")
TEX = os.path.join(FAB, "_unzipped", "survival_character", "Textures", "Textures")
OUT = os.path.join(ROOT, "Content", "Models", "explorer.glb")
BACKUP = os.path.join(ART, "downloads", "backup_before_fab", "Models", "explorer.glb")

FOREARM = 0.27 * 1.8 / 1.73      # elbow to wrist, as build_explorer.py / CharacterRig.cs (the glb has no wrist joint)
DROP = ("Mouth1", "Eyeleash")    # inside the mouth / lashes too thin to see: not worth their triangles
TRIS = {"Body3": 6000, "Jacket": 4200, "Jeans": 1800, "Shoes": 1600, "Gloves": 1000, "Backpack": 3600,
        "Hair": 9000, "Eye": 500, "Eyebrows": 1200}          # about 29k in all

def log(*a): print("[real_character]", *a); sys.stdout.flush()

# ---------------------------------------------------------------- Epic bone -> explorer bone (weights)
DIRECT = {"pelvis": {"hips": 1}, "spine_01": {"hips": 1}, "spine_02": {"hips": .5, "spine": .5},
          "spine_03": {"spine": 1}, "spine_04": {"spine": 1}, "spine_05": {"spine": 1},
          "neck_01": {"spine": .5, "head": .5}, "neck_02": {"head": 1}, "head": {"head": 1}}
for s, S in (("l", "L"), ("r", "R")):
    DIRECT.update({"clavicle_" + s: {"spine": 1}, "upperarm_" + s: {"upperarm_" + S: 1},
                   "lowerarm_" + s: {"forearm_" + S: 1}, "hand_" + s: {"forearm_" + S: 1},
                   "thigh_" + s: {"thigh_" + S: 1}, "calf_" + s: {"shin_" + S: 1}, "foot_" + s: {"foot_" + S: 1}})

def target_of(name, parents):
    """The explorer bone(s) an Epic bone's weights go to: its own entry, else its nearest mapped ancestor's."""
    n = name
    while n is not None:
        if n in DIRECT: return DIRECT[n]
        n = parents.get(n)
    return None

# ---------------------------------------------------------------- pictures (colour only; glTF can't do UDIM)
def pixels(path, size):
    img = bpy.data.images.load(path)
    w, h = img.size
    if max(w, h) > size: img.scale(size, max(1, round(size * h / w)) if w >= h else size)
    w, h = img.size
    a = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(a)
    bpy.data.images.remove(img)
    return a.reshape(h, w, 4)

def picture(name, arr, alpha=False):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=alpha)
    if not alpha: arr = arr.copy(); arr[..., 3] = 1.0
    img.pixels.foreach_set(arr.ravel())
    return img

def texture(sub, colour, size, opacity=None, lift=1.0, tint=(1.0, 1.0, 1.0)):
    """lift < 1 brightens the darks (a power curve on the stored, display-encoded colour) so near-black clothes
    still show folds and seams in the game's light; tint warms or cools them."""
    a = pixels(os.path.join(TEX, sub, colour), size)
    if lift != 1.0 or tint != (1.0, 1.0, 1.0):
        a[..., :3] = np.clip(np.power(np.clip(a[..., :3], 0, 1), lift) * np.array(tint, np.float32), 0, 1)
    if opacity:
        o = pixels(os.path.join(TEX, sub, opacity), size)
        a[..., 3] = o[..., 0]
    return picture("explorer_" + sub.lower(), a, alpha=bool(opacity))

def body_atlas(tile=1024):
    """The 4 UDIM tiles (1001-1004) side by side in a 2x2 picture: tile t goes to column t % 2, row t // 2."""
    atlas = np.ones((tile * 2, tile * 2, 4), np.float32)
    for t in range(4):
        a = pixels(os.path.join(TEX, "Body", "Body_BaseColor.%d.png" % (1001 + t)), tile)
        r, c = t // 2, t % 2
        atlas[r * tile:(r + 1) * tile, c * tile:(c + 1) * tile] = a
    return picture("explorer_body", atlas)

def material(name, img, alpha=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs["Roughness"].default_value = 0.85
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if alpha:     # hair and brow cards: the shader drops what is under 0.45
        nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    return m

# ---------------------------------------------------------------- build
def world_heads(rig):
    return {b.name: rig.matrix_world @ b.head_local for b in rig.data.bones}

def pose_onto(epic, E):
    """Pose the Epic skeleton so its limbs lie along the explorer's bones; returns the stretch per segment."""
    W = epic.matrix_world
    H = world_heads(epic)
    stretch = {}
    for b in ("lowerarm", "hand", "calf", "foot"):
        for s in "lr": epic.data.bones[b + "_" + s].inherit_scale = 'NONE'   # set directly below; no shear from the parent's stretch
    def put(bone, head, q, scale=1.0):
        rest = W @ epic.data.bones[bone].matrix_local
        rot = rest.to_3x3().normalized()
        f = Matrix.Translation(head) @ q.to_matrix().to_4x4() @ rot.to_4x4() @ Matrix.Diagonal((1, scale, 1, 1))
        f = f @ Matrix.Diagonal((*W.to_scale(), 1))        # keep the armature's own unit scale
        epic.pose.bones[bone].matrix = W.inverted() @ f
        bpy.context.view_layer.update()
    def segment(bone, child, head, tip):
        d0 = H[child] - H[bone]; d1 = tip - head
        q = d0.normalized().rotation_difference(d1.normalized())
        stretch[bone] = d1.length / d0.length
        put(bone, head, q, stretch[bone])
        return q
    for s, S in (("l", "L"), ("r", "R")):
        sh, el = E["upperarm_" + S], E["forearm_" + S]
        wr = el + (el - sh).normalized() * FOREARM
        segment("upperarm_" + s, "lowerarm_" + s, sh, el)
        q = segment("lowerarm_" + s, "hand_" + s, el, wr)
        put("hand_" + s, wr, q)
        hip, knee, ankle = E["thigh_" + S], E["shin_" + S], E["foot_" + S]
        segment("thigh_" + s, "calf_" + s, hip, knee)
        segment("calf_" + s, "foot_" + s, knee, ankle)
        fwd = H["ball_" + s] - H["foot_" + s]; fwd.z = 0
        put("foot_" + s, ankle, fwd.normalized().rotation_difference(Vector((0, -1, 0))))   # toes straight ahead
    return stretch

def bake(ob):
    """The mesh in the posed shape, in world space, unparented, with its Epic weight groups."""
    if ob.data.shape_keys: ob.shape_key_clear()
    bpy.context.view_layer.objects.active = ob
    for m in list(ob.modifiers):
        if m.type == 'ARMATURE': bpy.ops.object.modifier_apply(modifier=m.name)
        else: ob.modifiers.remove(m)
    mw = ob.matrix_world.copy()
    ob.parent = None
    ob.data.transform(mw)
    ob.matrix_world = Matrix.Identity(4)

def merge_weights(ob, parents, bones):
    old = {g.index: g.name for g in ob.vertex_groups}
    acc = [dict() for _ in ob.data.vertices]
    lost = 0.0
    for v in ob.data.vertices:
        for g in v.groups:
            if g.weight <= 0: continue
            tgt = target_of(old[g.group], parents)
            if tgt is None: lost += g.weight; continue
            for b, f in tgt.items(): acc[v.index][b] = acc[v.index].get(b, 0.0) + g.weight * f
    ob.vertex_groups.clear()
    groups = {b: ob.vertex_groups.new(name=b) for b in bones}
    unweighted = 0
    for i, w in enumerate(acc):
        if not w: unweighted += 1; w = {"spine": 1.0}
        top = sorted(w.items(), key=lambda kv: -kv[1])[:4]          # glTF / raylib: 4 bones per vertex
        t = sum(x for _, x in top)
        for b, x in top: groups[b].add([i], x / t, 'REPLACE')
    if lost > 1e-3: log("  WARNING", ob.name, "weight on bones with no explorer bone:", round(lost, 3))
    if unweighted: log("  WARNING", ob.name, unweighted, "vertices had no weight; put on spine")

def squash_soles(obs, ankle_z):
    """The shoe below the ankle is taller than the explorer's (8.6 vs 6.3 cm): squeeze it so the soles sit on z = 0."""
    low = min(v.co.z for ob in obs for v in ob.data.vertices)
    if low >= 0: return
    k = ankle_z / (ankle_z - low)
    for ob in obs:
        for v in ob.data.vertices:
            if v.co.z < ankle_z: v.co.z = ankle_z - (ankle_z - v.co.z) * k
    log("soles: lowest point", round(low, 3), "-> 0, below-ankle squeeze", round(k, 3))

def tris(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

def decimate(ob, target):
    n = tris(ob)
    if n <= target: return
    m = ob.modifiers.new("dec", 'DECIMATE'); m.ratio = target / n
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=m.name)
    log("  %-9s %6d -> %6d triangles" % (ob.name, n, tris(ob)))

def remap_body_uvs(ob):
    """UDIM tile -> its quarter of the atlas. The tile comes from each face's centre (corners sit on tile edges)."""
    uv = ob.data.uv_layers.active.data
    for p in ob.data.polygons:
        li = list(p.loop_indices)
        t = int(math.floor(sum(uv[i].uv.x for i in li) / len(li)))
        t = min(3, max(0, t))
        r, c = t // 2, t % 2
        for i in li:
            u, v = uv[i].uv
            uv[i].uv = ((u - t + c) / 2, (v + r) / 2)

def build():
    if not os.path.exists(BACKUP):
        os.makedirs(os.path.dirname(BACKUP), exist_ok=True); shutil.copy2(OUT, BACKUP); log("backed up", OUT)
    bpy.ops.wm.read_factory_settings(use_empty=True)

    # The explorer's rig, exactly as the engine knows it (from the backup, never from our own output).
    bpy.ops.import_scene.gltf(filepath=BACKUP)
    E = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    for o in [o for o in bpy.data.objects if o.type != 'ARMATURE']: bpy.data.objects.remove(o)
    for d in (bpy.data.meshes, bpy.data.materials, bpy.data.actions):   # free "explorer"/"Explorer"/"Pose"; one animation only
        for x in list(d): d.remove(x)
    E.animation_data_clear()
    for pb in E.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    bones = [b.name for b in E.data.bones]
    assert len(bones) == 13, bones
    EJ = world_heads(E)
    log("explorer rig:", E.name, {k: tuple(round(x, 3) for x in v) for k, v in EJ.items()})

    bpy.ops.import_scene.fbx(filepath=os.path.join(FAB, "survival_character.fbx"))
    epic = next(o for o in bpy.data.objects if o.type == 'ARMATURE' and o != E)
    parents = {b.name: (b.parent.name if b.parent else None) for b in epic.data.bones}
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in [o for o in meshes if o.name in DROP]: bpy.data.objects.remove(o)
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']

    stretch = pose_onto(epic, EJ)
    log("limb stretch to fit the explorer's joints:", {k: round(v, 3) for k, v in stretch.items()})
    bad = {k: v for k, v in stretch.items() if abs(v - 1) > 0.12}
    if bad: log("WARNING limbs stretched more than 12%:", bad)
    EH = world_heads(epic)   # rest heads; the posed ones are the explorer's by construction
    log("not fitted (Epic rest vs explorer): neck_01 z %.3f vs head bone z %.3f" % (EH["neck_01"].z, EJ["head"].z))

    for o in meshes: bake(o)
    bpy.data.objects.remove(epic)
    squash_soles(meshes, EJ["foot_L"].z)
    for o in meshes: merge_weights(o, parents, bones)

    # Pictures and materials (the engine keys on nothing but "leaf"/"card" in a material name; avoid those).
    log("pictures...")
    mats = {
        "Body3": material("Explorer", body_atlas()),
        # The scan's clothes are near-black, which reads as a flat silhouette in the game: lift them to a worn brown
        # leather jacket, mid-blue jeans and dark-grey kit, keeping their scanned detail.
        "Jacket": material("Explorer_Jacket", texture("Jacket", "Jacket_BaseColor.jpg", 1024, lift=0.75, tint=(1.08, 0.97, 0.86))),
        "Jeans": material("Explorer_Jeans", texture("Jeans", "Jeans_BaseColor.jpg", 1024, lift=0.85)),
        "Shoes": material("Explorer_Shoes", texture("Shoes", "Shoes_BaseColor.jpg", 512, lift=0.9)),
        "Gloves": material("Explorer_Gloves", texture("Gloves", "Gloves_BaseColor.jpg", 512, lift=0.9)),
        "Backpack": material("Explorer_Backpack", texture("Backpack", "Backpack_BaseColor.jpg", 1024, lift=0.85, tint=(1.0, 0.97, 0.9))),
        "Hair": material("Explorer_Hair", texture("HairStyle", "HairBrown_Diffuse_2.jpg", 1024, "HairBrown_Alpha.jpg"), True),
        "Eyebrows": material("Explorer_Brows", texture("Eyebrow_EyeLeashes", "Eyebrows_BaseColor.jpg", 512, "Eyebrows_Opacity.jpg"), True),
        "Eye": material("Explorer_Eyes", texture("Eye", "Eye_BaseColor.png", 256)),
    }
    remap_body_uvs(next(o for o in meshes if o.name == "Body3"))
    log("decimating...")
    for o in meshes:
        assert o.name in mats, "no material for " + o.name
        o.data.materials.clear(); o.data.materials.append(mats[o.name])
        for p in o.data.polygons: p.material_index = 0
        while len(o.data.uv_layers) > 1: o.data.uv_layers.remove(o.data.uv_layers[1])
        o.data.uv_layers[0].name = "UVMap"
        decimate(o, TRIS[o.name])

    # One object on the explorer's rig, white vertex colours (the shader multiplies by them).
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes: o.select_set(True)
    body = next(o for o in meshes if o.name == "Body3")
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    ob = body; ob.name = ob.data.name = "explorer"
    for a in list(ob.data.color_attributes): ob.data.color_attributes.remove(a)
    col = ob.data.color_attributes.new(name="Col", type='BYTE_COLOR', domain='POINT')
    col.data.foreach_set("color", [1.0] * (4 * len(ob.data.vertices)))
    ob.data.color_attributes.active_color = col
    ob.parent = E
    ob.matrix_parent_inverse = E.matrix_world.inverted()
    mod = ob.modifiers.new("Armature", 'ARMATURE'); mod.object = E

    # One rest-pose frame, so the game gets an animation to write its poses into (as build_explorer.py).
    E.animation_data_create()
    E.animation_data.action = bpy.data.actions.new("Pose")
    for pb in E.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        for f in (1, 2):
            pb.keyframe_insert("location", frame=f); pb.keyframe_insert("rotation_quaternion", frame=f)

    zs = [v.co.z for v in ob.data.vertices]
    log("explorer: %d triangles, %d vertices, height %.3f (lowest %.3f), materials %s"
        % (tris(ob), len(ob.data.vertices), max(zs), min(zs), [m.name for m in ob.data.materials]))
    assert {g.name for g in ob.vertex_groups} <= set(bones)

    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); E.select_set(True); bpy.context.view_layer.objects.active = E
    kw = dict(filepath=OUT, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
              export_skins=True, export_animations=True, export_image_format='AUTO')
    try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
    except TypeError: bpy.ops.export_scene.gltf(**kw)
    log("exported", OUT, os.path.getsize(OUT) // 1024, "KB")

if __name__ == "__main__":   # build_explorer_full.py borrows pose_onto / bake for the finger weights
    try:
        build()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
