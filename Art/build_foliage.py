# Relic Engine: real jungle foliage, made the way games make it. Run with:
#   blender --background --factory-startup --python build_foliage.py
# (or any Python with the "bpy" package).
#
# 1. Downloads real plant scans from Poly Haven (CC0) once, into Art/polyhaven_cache.
# 2. Bakes "foliage cards": renders the scanned plants from above and from the side, flat color with a
#    see-through background, into one 2x2 picture, Art/cards/foliage_atlas.png. (Set RELIC_REBAKE=1 to redo it.)
# 3. Builds the bushes the way AAA games do: a few dozen of those cards (alpha-cut, double-sided planes)
#    arranged in a dome, with the vertex normals pointed out from the bush's
#    middle ("spherical normals") so the whole clump is lit like one soft, rounded mass instead of a
#    pile of flat planes, and darker low down and inside (painted into the vertex colors).
# 4. Exports single scanned plants too (the "fern" decor), thinned down for the game.
# Everything goes to ../Content/Models. Leaf materials are named "Leaves..." so the engine lets them
# flutter in the wind and lights them from behind; card materials say "Card" so it keeps their normals.
import bpy, bmesh, json, math, os, random, sys, urllib.request
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
CACHE = os.path.join(ART, "polyhaven_cache")
SCANS = ["anthurium_botany_01", "calathea_orbifolia_01", "fern_02"]

def log(*a): print("[foliage]", *a); sys.stdout.flush()

def fetch(asset):
    """The asset's 1k glTF (mesh + diffuse picture) from Poly Haven, downloaded once."""
    folder = os.path.join(CACHE, asset)
    gltf = os.path.join(folder, asset + ".gltf")
    if os.path.exists(gltf): return gltf
    os.makedirs(os.path.join(folder, "textures"), exist_ok=True)
    req = lambda u: urllib.request.urlopen(urllib.request.Request(u, headers={"User-Agent": "RelicEngine"})).read()
    files = json.loads(req("https://api.polyhaven.com/files/" + asset))["gltf"]["1k"]["gltf"]
    open(gltf, "wb").write(req(files["url"]))
    for rel, info in files["include"].items():
        open(os.path.join(folder, rel), "wb").write(req(info["url"]))
    log("downloaded", asset)
    return gltf

def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes): bpy.data.meshes.remove(m)

# Every scanned plant variant, by name, as a mesh standing on its own origin.
parts = {}
materials = {}

def leaf_material(asset):
    """Just the scan's color picture (the game lights it itself), named so the engine knows it's leaves."""
    if asset in materials: return materials[asset]
    m = bpy.data.materials.new("Leaves_" + asset)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(os.path.join(CACHE, asset, "textures", f"{asset}_diff_1k.jpg"))
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.8
    materials[asset] = m
    return m

def load_scans():
    for asset in SCANS:
        gltf = fetch(asset)
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=gltf)
        for o in set(bpy.data.objects) - before:
            if o.type != 'MESH': continue
            me = o.data.copy()
            me.transform(o.matrix_world)
            # Stand it on its own origin: centered, its lowest point at 0.
            xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
            me.transform(Matrix.Translation(Vector((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs)))))
            me.materials.clear(); me.materials.append(leaf_material(asset))
            parts[o.name.replace("_LOD0", "")] = me
        for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o, do_unlink=True)
    log("scanned plants:", ", ".join(sorted(parts)))

def build(name, pieces, keep, tall=1.0):
    """pieces: (part, x, y, turn degrees, scale). keep: how much of the scan's detail to keep (0-1).
    tall: stretch upward (the scans are low, spreading plants; a bush wants a bit more height)."""
    objs = []
    for part, x, y, turn, s in pieces:
        me = parts[part].copy()
        o = bpy.data.objects.new(name + "_" + part, me)
        bpy.context.scene.collection.objects.link(o)
        o.matrix_world = (Matrix.Translation(Vector((x, y, 0))) @ Matrix.Diagonal((1.0, 1.0, tall, 1.0))
                          @ Matrix.Rotation(math.radians(turn), 4, 'Z') @ Matrix.Scale(s, 4))
        objs.append(o)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if keep < 1.0:
        mod = ob.modifiers.new("thin", 'DECIMATE'); mod.ratio = keep
        bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in ob.data.polygons: p.use_smooth = True
    path = os.path.join(OUT, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True,
                              export_image_format='JPEG')
    log("exported", path, len(ob.data.polygons), "faces")
    return ob


import numpy as np

ATLAS = os.path.join(ART, "cards", "foliage_atlas.png")
CELLS = ["anthurium_top", "calathea_top", "fern_top", "anthurium_side"]   # 2x2, left to right, top to bottom

def bake_cards():
    """Render each plant flat-colored on a see-through background, then pack them into the atlas.
    The colors are bled out into the see-through parts so mipmaps don't get dark fringes."""
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 16
    scene.cycles.device = 'CPU'
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.view_settings.view_transform = 'Standard'
    flat = {}
    for asset, m in materials.items():
        e = m.copy(); e.name = "bake_" + asset
        nt = e.node_tree
        tex = next(n for n in nt.nodes if n.type == 'TEX_IMAGE')
        out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        em = nt.nodes.new("ShaderNodeEmission")
        nt.links.new(tex.outputs["Color"], em.inputs["Color"])
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
        flat[m.name] = e
    cam = bpy.data.objects.new("CardCam", bpy.data.cameras.new("CardCam"))
    scene.collection.objects.link(cam); scene.camera = cam
    cam.data.type = 'ORTHO'
    shots = {"anthurium_top": ("anthurium_botany_01_a", "top"), "calathea_top": ("calathea_orbifolia_01_a", "top"),
             "fern_top": ("fern_02_b", "top"), "anthurium_side": ("anthurium_botany_01_b", "side")}
    os.makedirs(os.path.join(ART, "cards"), exist_ok=True)
    for name in CELLS:
        part, view = shots[name]
        me = parts[part].copy()
        me.materials[0] = flat[me.materials[0].name]
        o = bpy.data.objects.new("card_" + name, me); scene.collection.objects.link(o)
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        c = Vector(((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, (min(zs) + max(zs)) / 2))
        if view == "top":
            cam.location = Vector((c.x, c.y, max(zs) + 5)); cam.rotation_euler = (0, 0, 0)
            cam.data.ortho_scale = max(max(xs) - min(xs), max(ys) - min(ys)) * 1.02
        else:
            cam.location = Vector((c.x, min(ys) - 5, c.z)); cam.rotation_euler = (math.radians(90), 0, 0)
            cam.data.ortho_scale = max(max(xs) - min(xs), max(zs) - min(zs)) * 1.02
        scene.render.filepath = os.path.join(ART, "cards", name + ".png")
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(o, do_unlink=True)
        log("baked card", name)
    # Pack into the atlas (Blender images are bottom-up: row 0 of the atlas is the bottom).
    atlas = np.zeros((1024, 1024, 4), dtype=np.float32)
    for i, name in enumerate(CELLS):
        img = bpy.data.images.load(os.path.join(ART, "cards", name + ".png"))
        px = np.array(img.pixels[:], dtype=np.float32).reshape(512, 512, 4)
        col, row = i % 2, i // 2
        atlas[(1 - row) * 512:(2 - row) * 512, col * 512:(col + 1) * 512] = px
        bpy.data.images.remove(img)
    # Bleed: spread each leaf's color outward into the see-through area, a few pixels per step.
    rgb, a = atlas[..., :3].copy(), atlas[..., 3].copy()
    known = a > 0.5
    for _ in range(24):
        acc = np.zeros_like(rgb); cnt = np.zeros(a.shape, dtype=np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)):
            k = np.roll(np.roll(known, dy, 0), dx, 1)
            acc += np.roll(np.roll(rgb, dy, 0), dx, 1) * k[..., None]; cnt += k
        grow = (~known) & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][:, None]
        known = known | grow
    rgb[~known] = rgb[known].mean(axis=0)
    out = np.dstack([rgb, a])
    img = bpy.data.images.new("foliage_atlas", 1024, 1024, alpha=True)
    img.pixels = out.ravel().tolist()
    img.filepath_raw = ATLAS; img.file_format = 'PNG'; img.save()
    log("atlas", ATLAS)

def card_material():
    m = bpy.data.materials.new("LeavesCard")
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(ATLAS)
    vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    try: m.blend_method = 'CLIP'
    except Exception: pass
    return m

def card_bush(name, seed, cells, n_cards, radius=1.0, height=1.15):
    """A bush made of foliage cards, lit as one rounded mass (spherical normals): a skirt of upright cards
    round the foot, then rosettes all over a dome, packed tight enough that you can't see through it."""
    import random
    rng = random.Random(seed)
    verts, faces, uvs, cols, nrms = [], [], [], [], []
    center = Vector((0, 0, height * 0.25))
    def cell_uv(cell, u, v):
        i = CELLS.index(cell); col, row = i % 2, i // 2
        return ((col + 0.02 + u * 0.96) / 2, 1 - (row + 0.02 + (1 - v) * 0.96) / 2)
    def shade_at(p):
        h = max(0.0, min(1.0, p.z / height)); d = min(1.0, (Vector((p.x, p.y, 0))).length / radius)
        k = 0.58 + 0.42 * (0.6 * h + 0.4 * d)
        tint = 1.0 + rng.uniform(-0.06, 0.06)
        return (k * tint, k * tint, k * 0.95 * tint)
    def add(p, uv, normal_hint):
        sph = (p - center).normalized()
        n = (sph * 0.8 + normal_hint * 0.2).normalized()
        verts.append(p); uvs.append(uv); cols.append(shade_at(p)); nrms.append(n)
        return len(verts) - 1
    # Cards: rosettes (top views) lying on the dome facing out, and upright side views round the foot.
    # A skirt of upright cards goes all the way round the bottom first, so the core never shows.
    skirt = 9
    for k in range(n_cards + skirt):
        cell = "anthurium_side" if k < skirt else cells[k % len(cells)]
        upright = cell.endswith("_side")
        a = rng.uniform(0, math.tau)
        if k < skirt: a = k / skirt * math.tau + rng.uniform(-0.2, 0.2)
        if upright:
            out = Vector((math.cos(a), math.sin(a), 0))
            size = rng.uniform(0.7, 1.0) * height
            base = out * rng.uniform(0.45, 0.75) * radius
            right = Vector((-out.y, out.x, 0)); up = Vector((0, 0, 1))
            lean = rng.uniform(0.25, 0.6)
            up = (up + out * lean).normalized()
            p0 = base - right * size * 0.5
            corners = [p0, p0 + right * size, p0 + right * size + up * size, p0 + up * size]
            hint = out
        else:
            el = rng.uniform(0.0, 1.25)                     # how high up the dome
            out = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
            p = Vector((out.x * radius * 0.75, out.y * radius * 0.75, height * 0.06 + out.z * height * 0.78))
            size = rng.uniform(0.55, 0.85) * radius
            nrm = (out + Vector((0, 0, 0.6))).normalized()  # rosettes face out and up
            right = nrm.cross(Vector((0, 0, 1)) if abs(nrm.z) < 0.95 else Vector((1, 0, 0))).normalized()
            right = (Matrix.Rotation(rng.uniform(0, math.tau), 3, nrm) @ right).normalized()
            fwd = nrm.cross(right).normalized()
            corners = [p - right * size * 0.5 - fwd * size * 0.5, p + right * size * 0.5 - fwd * size * 0.5,
                       p + right * size * 0.5 + fwd * size * 0.5, p - right * size * 0.5 + fwd * size * 0.5]
            hint = nrm
        # Each card is folded a little (raised middle), so it isn't a perfectly flat plane.
        mid = sum(corners, Vector()) / 4 + hint * 0.08 * size
        ids = [add(c, cell_uv(cell, u, v), hint) for c, (u, v) in zip(corners, ((0, 0), (1, 0), (1, 1), (0, 1)))]
        im = add(mid, cell_uv(cell, 0.5, 0.5), hint)
        for j in range(4):
            faces.append((ids[j], ids[(j + 1) % 4], im))
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.validate(); me.update()
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    attr = me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='POINT')
    for i, c in enumerate(cols): attr.data[i].color = (c[0], c[1], c[2], 1.0)
    try:
        me.color_attributes.active_color = attr
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
    except Exception: pass
    for p in me.polygons: p.use_smooth = True
    me.normals_split_custom_set_from_vertices([tuple(n) for n in nrms])
    me.materials.append(card_material())
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, name + ".glb")
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True, export_image_format='AUTO')
    try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
    except TypeError: bpy.ops.export_scene.gltf(**kw)
    log("exported", path, len(me.polygons), "faces")
    return ob

try:
    clear()
    os.makedirs(OUT, exist_ok=True)
    load_scans()
    if os.environ.get("RELIC_REBAKE") or not os.path.exists(ATLAS):
        bake_cards()
    # Bushes: foliage cards (cheap: a few hundred triangles each, so the jungle can have lots).
    card_bush("bush_a", 11, ["anthurium_top", "anthurium_side", "calathea_top", "anthurium_top"], 54)
    card_bush("bush_b", 23, ["calathea_top", "fern_top", "anthurium_side", "calathea_top"], 54)
    card_bush("bush_c", 37, ["fern_top", "anthurium_top", "anthurium_side", "fern_top"], 50, height=1.0)
    # Single plants (the "fern" decor): scanned plants, thinned down.
    build("plant_fern_real", [("fern_02_b", 0, 0, 0, 1.0)], 1.0)
    build("plant_fern_real_b", [("fern_02_c", 0, 0, 0, 1.0)], 1.0)
    build("plant_anthurium", [("anthurium_botany_01_b", 0, 0, 0, 1.0)], 0.4)
    log("DONE")
except Exception:
    import traceback; traceback.print_exc(); log("FAILED")
