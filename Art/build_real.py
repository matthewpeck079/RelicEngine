# Relic Engine: swaps the hand-made placeholder art for real scans from Fab. Run (from the project folder):
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art\build_real.py
# Set RELIC_ONLY=crate,rock_a (model names, or "textures") to redo just those.
#
# Reads only Art/downloads/fab (the files downloaded from Fab; list, links and licences in
# research_notes/real_assets_fab.md). Nothing in those files is run; zips are unpacked into Art/downloads/fab/_unzipped.
# Each model keeps its old name and its old size box, so levels need no edits:
#   "box"    props, rocks, ruins, the log, the banana: stretched to exactly the old model's box (the game stretches
#            them to each level box anyway), long side turned to match the old model's long side.
#   "ground" plants drawn by radius (ferns, bushes): scaled evenly to the old footprint, standing on the ground.
# Only the colour picture is kept (the game lights models itself), shrunk to 1024 px; plants get their see-through
# mask in its alpha and a "Leaves_" material name so the engine sways them and lights them from behind.
# Also copies the four Fab surface textures over Content/Textures/{ground,rock,stone,bark}(_normal).jpg.
# Running build_assets.py for all models afterwards puts the old ones back: run this again after it.
import bpy, bmesh, math, os, sys, zipfile
import numpy as np
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(ART, "downloads", "fab")
WORK = os.path.join(SRC, "_unzipped")
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
TEXOUT = os.path.normpath(os.path.join(ART, "..", "Content", "Textures"))
ONLY = [s for s in os.environ.get("RELIC_ONLY", "").split(",") if s]

def log(*a): print("[real]", *a); sys.stdout.flush()

# name, source, mode, old box in game coordinates (min xyz, max xyz; y is up). Source is a file, or zip:member,
# then optionally: "#part" only the parts whose name (or a parent's) contains part; "@k" the k-th model (0 = left)
# of a pack modelled side by side; "*2" two copies stacked (a tall column); "~N" cut down to about N triangles.
# Modes: "box" stretched to the old box; "ground" plants, even scale to the old footprint; "tree" even scale to the
# old height, standing on its trunk's foot (trees are drawn rooted: origin = ground, scaled by their top).
MODELS = [
    ("crate",         "wooden_crate_ulehaj3fa_mid.glb",          "box", (-0.52, 0.00, -0.52), (0.52, 1.00, 0.52)),
    ("barrel",        "rusty_metal_barrel_ui1maewga_mid.glb",    "box", (-0.48, 0.00, -0.48), (0.49, 1.00, 0.49)),
    ("gas_tank",      "gas_cylinder_vk1qadtfa_mid.glb",          "box", (-0.28, 0.00, -0.28), (0.27, 1.00, 0.27)),
    ("rock_a",        "mossy_forest_boulder_wfstchwaw_mid.glb",  "box", (-1.34, 0.00, -0.88), (0.97, 1.80, 1.24)),
    ("rock_b",        "mossy_boulder_rgvwd_mid.glb",             "box", (-1.78, 0.00, -1.29), (1.67, 0.82, 1.16)),
    ("rock_c",        "mossy_boulder_ulldfii_mid.glb",           "box", (-0.82, 0.00, -0.84), (0.99, 1.63, 0.92)),
    ("carved_block",  "chapel_pillar_sbovu_mid.glb",             "box", (-1.30, 0.01, -0.79), (1.29, 1.80, 0.80)),
    ("rubble",        "ancient_temple_stones_tixjegefa_mid.glb", "box", (-0.68, -0.15, -0.74), (0.74, 0.73, 0.73)),
    ("pillar",        "stone_pillar_selvf_mid.glb*2",            "box", (-0.50, 0.00, -0.50), (0.49, 6.03, 0.50)),
    ("pillar_broken", "stone_pillar_selvf_mid.glb",              "box", (-0.50, 0.00, -0.50), (0.49, 3.48, 0.49)),
    ("plant_banana",  "banana_tree.glb",                         "box", (-1.63, -0.02, -1.66), (2.16, 1.20, 1.74)),
    ("fallen_log",    "mossy_tree_log_rdeu3_mid.glb",            "box", (-9.05, -0.65, -0.62), (9.43, 0.65, 0.68)),
    ("bush_a",        "taro_sjlkg_mid.zip:VarA_LOD1+VarB_LOD1+VarC_LOD1+VarD_LOD1+VarE_LOD1", "ground", (-1.26, 0.00, -1.23), (1.27, 1.45, 1.18)),
    ("bush_b",        "taro_sjli7_mid.zip:VarA_LOD1+VarB_LOD1+VarC_LOD1+VarE_LOD1+VarF_LOD1", "ground", (-1.16, 0.00, -1.22), (1.32, 1.30, 1.29)),
    ("bush_c",        "taro_sjlkg_mid.zip:VarF_LOD1+VarA_LOD1+VarE_LOD1+VarC_LOD1", "ground", (-1.05, 0.00, -1.11), (1.19, 1.24, 1.06)),
    ("plant_anthurium",   "taro_sjli7_mid.zip:VarD_LOD0+VarB_LOD1+VarC_LOD1", "ground", (-0.38, 0.00, -0.29), (0.38, 0.47, 0.28)),
    ("plant_fern_real",   "fern_sbsly_mid.zip:VarA_LOD0+VarB_LOD0+VarD_LOD0+VarE_LOD0", "ground", (-0.49, 0.00, -0.45), (0.50, 0.43, 0.44)),
    ("plant_fern_real_b", "fern_rmasg_mid.zip:VarA_LOD0+VarB_LOD0+VarC_LOD0+VarD_LOD0", "ground", (-0.44, 0.00, -0.38), (0.43, 0.35, 0.39)),
    ("plant_fern",    "fern_sbsly_mid.zip:VarC_LOD0+VarF_LOD0+VarG_LOD0+VarH_LOD0", "ground", (-1.10, 0.00, -0.94), (1.15, 0.47, 1.14)),
    ("plant_bush",    "bird_of_paradise_wfypeifha_mid.zip:VarA_LOD1", "ground", (-1.13, 0.00, -1.20), (0.93, 1.38, 1.31)),
    ("plant_grass",   "grass_clumps_qmbr2_mid.zip:VarA_LOD0+VarB_LOD0+VarC_LOD0", "box", (-0.52, 0.00, -0.59), (0.77, 0.84, 0.59)),
    ("tree_a",        "lowpoly_tree_scan_pack_3_black_walnutdead_tree.glb#bigTree", "tree", (-9.80, -0.44, -11.23), (9.63, 20.91, 9.13)),
    ("tree_b",        "palm_tree_pack.glb~20000",              "tree", (-12.81, -0.44, -10.06), (11.70, 16.24, 12.45)),
    ("tree_c",        "rigged_animated_cinematic_quality_tree_3.glb~30000", "tree", (-8.24, -0.44, -6.91), (7.95, 16.86, 5.90)),
    ("tree_d",        "rigged_animated_cinematic_quality_tree_3.glb~30000", "tree", (-10.96, -0.44, -9.25), (9.34, 21.64, 10.07)),
    # Tried and left out: Large Fallen Tree as fallen_log (a thin branch), Leather Fern / Tropical Palm as ferns and
    # bushes (far sparser than the card bushes they replaced).
]
# game surface name -> Fab texture-set zip
# (The Ancient Temple Wall set was tried for "stone": its brick courses showed as stripes on temple floors, since
# surfaces are projected from above too; Rough Stone Wall is even.)
TEXTURES = {"ground": "jungle_floor_wdjkeed_2k.zip", "rock": "mossy_rock_sgvkfjxk_2k.zip",
            "stone": "rough_stone_wall_uc2nbiiew_2k.zip", "bark": "banyan_bark_tfhjaeju_2k.zip"}
TEX_SIZE = 1024

def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for d in list(coll):
            if d.users == 0: coll.remove(d)

def unzip(name):
    """Unpacks a Fab zip once into its own folder (data only) and returns that folder."""
    folder = os.path.join(WORK, os.path.splitext(name)[0])
    if not os.path.isdir(folder):
        with zipfile.ZipFile(os.path.join(SRC, name)) as z:
            for m in z.namelist():   # refuse paths that would land outside the folder
                if os.path.isabs(m) or ".." in m.replace("\\", "/").split("/"): raise ValueError("bad zip member " + m)
            z.extractall(folder)
    return folder

def picture(folder, suffix):
    return next(os.path.join(folder, f) for f in sorted(os.listdir(folder)) if f.endswith(suffix) and "Billboard" not in f)

def load(source):
    """Imports the source and returns its mesh objects plus, for zips, the folder with its pictures."""
    before = set(bpy.data.objects)
    folder = None
    if ":" in source:   # zip:VarA_LOD0+VarB_LOD0 = a clump: the first in the middle, the rest round it
        zipname, members = source.split(":")
        folder = unzip(zipname)
        members = members.split("+")
        reach = None
        for i, member in enumerate(members):
            got = set(bpy.data.objects)
            fbx = next(f for f in os.listdir(folder) if f.endswith(member + ".fbx"))
            bpy.ops.import_scene.fbx(filepath=os.path.join(folder, fbx))
            new = [o for o in set(bpy.data.objects) - got if o.type == 'MESH']
            if reach is None:
                bpy.context.view_layer.update()
                xs = [(o.matrix_world @ Vector(c)).x for o in new for c in o.bound_box]
                reach = (max(xs) - min(xs)) * 0.35
            elif new:
                turn = 2 * math.pi * (i - 1) / (len(members) - 1)
                place = Matrix.Translation((reach * math.cos(turn), reach * math.sin(turn), 0)) @ Matrix.Rotation(turn * 1.7, 4, 'Z')
                for o in new:
                    if o.parent is None or o.parent not in new: o.matrix_world = place @ o.matrix_world
    else:
        bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, source))
    meshes = [o for o in set(bpy.data.objects) - before if o.type == 'MESH']
    # The banana comes with a see-through shadow card on the ground: not part of the plant.
    meshes = [o for o in meshes if not any(s.material and "Shadow" in s.material.name for s in o.material_slots)]
    return meshes, folder

def base_picture(mat):
    """The image wired into a material's base colour (the scan's colour picture)."""
    if not mat or not mat.node_tree: return None
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf and bsdf.inputs["Base Color"].links:
        n = bsdf.inputs["Base Color"].links[0].from_node
        while n.type != 'TEX_IMAGE' and n.inputs and any(i.links for i in n.inputs):
            n = next(i for i in n.inputs if i.links).links[0].from_node
        if n.type == 'TEX_IMAGE': return n.image
    return next((n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image), None)

def shrink(img, name, alpha=None, keep_alpha=False):
    """A TEX_SIZE copy of img, packed into the .glb. See-through: alpha from another picture's red channel
    (Megascans "Opacity"), or keep_alpha to keep img's own."""
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32); img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    if alpha is not None:
        aw, ah = alpha.size
        a = np.empty(aw * ah * 4, dtype=np.float32); alpha.pixels.foreach_get(a)
        a = a.reshape(ah, aw, 4)[:, :, 0]
        if a.shape != px.shape[:2]: a = a[np.ix_(np.linspace(0, ah - 1, h).astype(int), np.linspace(0, aw - 1, w).astype(int))]
        px[:, :, 3] = a
    see_through = alpha is not None or keep_alpha
    out = bpy.data.images.new(name, w, h, alpha=see_through)
    out.pixels.foreach_set(px.ravel())
    if max(w, h) > TEX_SIZE: out.scale(TEX_SIZE, TEX_SIZE)
    out.file_format = 'PNG' if see_through else 'JPEG'
    out.pack()
    return out

def material(name, img):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if img.file_format == 'PNG':   # the engine cuts out alpha < 0.45 itself
        nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    bsdf.inputs["Roughness"].default_value = 0.85
    m.use_backface_culling = False
    return m

def merge(objs, name, solid):
    """One mesh with every part's transform baked in. The scans' stored normals don't survive this, so solid
    models get outward-facing faces again (some scan faces are wound inside out) and smooth shading up to 40°."""
    bm = bmesh.new()
    mats = []
    for o in objs:
        me = o.data.copy(); me.transform(o.matrix_world)
        offset = len(mats)
        mats += [s.material for s in o.material_slots] or [None]
        for p in me.polygons: p.material_index += offset
        bm.from_mesh(me); bpy.data.meshes.remove(me)
    if solid: bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    me.shade_smooth()
    if solid: me.set_sharp_from_angle(angle=0.7)
    for o in objs: bpy.data.objects.remove(o, do_unlink=True)
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob

def bounds(me):
    co = np.empty(len(me.vertices) * 3, dtype=np.float64); me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    return Vector(co.min(axis=0)), Vector(co.max(axis=0))

def to_blender(gmin, gmax):
    """Game (y up) box -> Blender (z up) box: game (x, y, z) is Blender (x, -z, y)."""
    return Vector((gmin[0], -gmax[2], gmin[1])), Vector((gmax[0], -gmin[2], gmax[1]))

def fit(ob, mode, gmin, gmax):
    me = ob.data
    tmin, tmax = to_blender(gmin, gmax)
    lo, hi = bounds(me)
    size, want = hi - lo, tmax - tmin
    if mode == "tree":   # even scale to the old height, the trunk's foot (lowest 3% of the tree) on the origin
        co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
        foot = co[co[:, 2] <= lo.z + 0.03 * size.z].mean(axis=0)
        s = tmax.z / size.z
        me.transform(Matrix.Scale(s, 4) @ Matrix.Translation(-Vector((foot[0], foot[1], lo.z))))
        me.update(); return
    if (size.x >= size.y) != (want.x >= want.y):   # long side the same way as the old model's
        me.transform(Matrix.Rotation(1.5707963, 4, 'Z')); lo, hi = bounds(me); size = hi - lo
    if mode == "box":
        s = Vector((want.x / size.x, want.y / size.y, want.z / size.z))
        me.transform(Matrix.Translation(tmin) @ Matrix.Diagonal(s.to_4d()) @ Matrix.Translation(-lo))
    else:   # ground: even scale to the old footprint, centred, standing on its old floor
        s = max(want.x, want.y) / max(size.x, size.y)
        centre = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
        me.transform(Matrix.Translation(Vector(((tmin.x + tmax.x) / 2, (tmin.y + tmax.y) / 2, tmin.z)))
                     @ Matrix.Scale(s, 4) @ Matrix.Translation(-centre))
    me.update()

def double_side_leaves(me):
    """The banana is drawn with back faces culled (fitted models are), so give its leaves a back side."""
    bm = bmesh.new(); bm.from_mesh(me)
    leafy = {i for i, m in enumerate(me.materials) if m and m.name.startswith("Leaves")}
    faces = [f for f in bm.faces if f.material_index in leafy]
    copy = bmesh.ops.duplicate(bm, geom=faces)["geom"]   # own vertices, so the back side gets its own normals
    bmesh.ops.reverse_faces(bm, faces=[g for g in copy if isinstance(g, bmesh.types.BMFace)])
    bm.to_mesh(me); bm.free()

def keep_named(objs, part):
    """Only the parts whose name, or a parent's, contains `part` (one tree out of a two-tree file)."""
    def names(o):
        while o: yield o.name; o = o.parent
    keep = [o for o in objs if any(part in n for n in names(o))]
    for o in objs:
        if o not in keep: bpy.data.objects.remove(o, do_unlink=True)
    return keep

def pick_from_row(ob, k):
    """A pack of models standing side by side in one mesh: split it into loose pieces, group the pieces into
    models by the gaps between them along the row (x or y, whichever it's spread along), keep the k-th one."""
    lo, hi = bounds(ob.data)
    ax = 0 if hi.x - lo.x >= hi.y - lo.y else 1
    bm = bmesh.new(); bm.from_mesh(ob.data)
    islands, seen = [], set()
    for f in bm.faces:
        if f.index in seen: continue
        stack, isl = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop(); isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen: seen.add(h.index); stack.append(h)
        xs = [v.co[ax] for g in isl for v in g.verts]
        islands.append((min(xs), max(xs), isl))
    islands.sort(key=lambda i: i[0])
    groups, reach = [], None
    for lo, hi, isl in islands:   # a new model starts where nothing so far reaches
        if reach is None or lo > reach: groups.append([]); reach = hi
        groups[-1].append(isl); reach = max(reach, hi)
    if k >= len(groups): raise RuntimeError(f"pack has {len(groups)} models along {'xy'[ax]}, asked for number {k}")
    keep = {f for isl in groups[k] for f in isl}
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    bm.to_mesh(ob.data); bm.free()
    log(f"  pack split into {len(groups)} models, kept number {k}")

def cut_down(ob, target):
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if tris <= target: return
    mod = ob.modifiers.new("cut", 'DECIMATE'); mod.ratio = target / tris
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)

def build(name, source, mode, gmin, gmax):
    clear()
    source, _, budget = source.partition("~")
    source, _, stack = source.partition("*")
    source, _, which = source.partition("@")
    source, _, part = source.partition("#")
    objs, folder = load(source)
    if part: objs = keep_named(objs, part)
    leafy = folder is not None or mode == "tree" or name == "plant_banana"
    ob = merge(objs, name, solid=not leafy)
    me = ob.data
    if which: pick_from_row(ob, int(which))
    if budget: cut_down(ob, int(budget))
    if stack:   # copies on top of each other (Blender's z is up)
        lo, hi = bounds(me)
        bm = bmesh.new(); bm.from_mesh(me)
        one = list(bm.faces)
        for k in range(1, int(stack)):
            geom = bmesh.ops.duplicate(bm, geom=one)["geom"]
            bmesh.ops.translate(bm, verts=[g for g in geom if isinstance(g, bmesh.types.BMVert)], vec=(0, 0, k * (hi.z - lo.z)))
        bm.to_mesh(me); bm.free()
    if folder:   # Megascans plant: one picture set for every part
        img = shrink(bpy.data.images.load(picture(folder, "_BaseColor.jpg")), name + "_color",
                     alpha=bpy.data.images.load(picture(folder, "_Opacity.jpg")))
        m = material("Leaves_" + name, img)
        me.materials.clear(); me.materials.append(m)
    else:
        made, bare = {}, []
        for i, old in enumerate(list(me.materials)):
            if old is None: bare.append(i); continue   # a part with no material: gets the first one below
            src = base_picture(old)
            if src is None: raise RuntimeError(f"{name}: material {old.name} has no colour picture")
            if src.name not in made:
                is_leaf = leafy and src.depth == 32   # a picture with its own see-through mask: leaves
                img = shrink(src, f"{name}_{len(made)}", keep_alpha=is_leaf)
                kind = "Leaves_" if is_leaf else ("Bark_" if leafy else "Scan_")
                made[src.name] = material(f"{kind}{name}_{len(made)}", img)
            me.materials[i] = made[src.name]
        for i in bare: me.materials[i] = next(iter(made.values()))
        if name == "plant_banana": double_side_leaves(me)
    fit(ob, mode, gmin, gmax)
    # Self-check: the new model's box is the old one (box mode) or stands in the old footprint (ground mode).
    lo, hi = bounds(me); tmin, tmax = to_blender(gmin, gmax)
    if mode == "box": assert (lo - tmin).length < 1e-3 and (hi - tmax).length < 1e-3, (name, lo, hi, tmin, tmax)
    elif mode == "tree": assert abs(hi.z - tmax.z) < 1e-3 and abs(lo.z) < 1e-3, (name, lo, hi)
    else: assert abs(lo.z - tmin.z) < 1e-3 and max(hi.x - lo.x, hi.y - lo.y) <= max(tmax.x - tmin.x, tmax.y - tmin.y) + 1e-3, name
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), export_format='GLB', use_selection=True,
                              export_yup=True, export_apply=True, export_materials='EXPORT', export_image_format='AUTO',
                              export_tangents=False, export_animations=False)
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    log(f"{name}: {tris} tris, {len(me.materials)} material(s), from {source}")

# The salvage boat: the Fab "Trawler" by Romain Ferre (CC-BY 4.0: the game credits him) at 1.5x its real size (at
# true size the 13 m deck felt cramped for the fight), bow toward +z, sat in the sea with its aft deck 1.95 m up. Its parts are
# exported in the boat level's own coordinates (the level puts each at exactly its own box, so nothing stretches).
# Its rope (1.1 million of its 1.35 million triangles) is left out. The crane stays the hand-made boat_crane.
TRAWLER, TRAWLER_SCALE, TRAWLER_LIFT = "trawler.glb", 1.5, -1.5
BOAT_PARTS = [   # model, which trawler pieces (object name, material name), triangle budget
    ("boat_wheelhouse", lambda o, m: m in ("cabin_ext", "cabine", "glass", "misc_ecriture") or o.startswith("coffre roof"), 30000),
    ("boat_mast",       lambda o, m: o.startswith("mat.") or o.startswith("cable"), 10000),
    # everything else, but not its loose deck clutter (crates, buckets: the player would walk through them; the
    # level's own crates and barrels, which you can take cover behind, stand in for them)
    ("boat_hull",       lambda o, m: m != "plastique_props" or o.startswith("bouees"), 60000),
]

def boat():
    taken = set()
    for name, wants, budget in BOAT_PARTS:
        clear()
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, TRAWLER))
        parts = [o for o in set(bpy.data.objects) - before if o.type == 'MESH']
        def mat(o): return o.material_slots[0].material.name if o.material_slots and o.material_slots[0].material else ""
        keep = [o for o in parts if mat(o) != "rope" and o.name not in taken and (wants is None or wants(o.name, mat(o)))]
        taken |= {o.name for o in keep}
        for o in parts:
            if o not in keep: bpy.data.objects.remove(o, do_unlink=True)
        ob = merge(keep, name, solid=True)
        cut_down(ob, budget)
        me = ob.data
        while len(me.uv_layers) > 1: me.uv_layers.remove(me.uv_layers[-1])   # raylib reads two at most; the colour uses the first
        made = {}
        for i, old in enumerate(list(me.materials)):
            src = base_picture(old)
            if src is None: continue
            if src.name not in made: made[src.name] = material(f"Scan_{name}_{len(made)}", shrink(src, f"{name}_{len(made)}"))
            me.materials[i] = made[src.name]
        for i, m in enumerate(me.materials):   # untextured bits (glass...) keep a plain material
            if m is None or not m.name.startswith("Scan_"): me.materials[i] = next(iter(made.values()))
        me.transform(Matrix.Translation((0, 0, TRAWLER_LIFT)) @ Matrix.Scale(TRAWLER_SCALE, 4))
        lo, hi = bounds(me)   # report the part's box in game coordinates, for the level
        log(f"{name}: {sum(len(p.vertices) - 2 for p in me.polygons)} tris; game box min ({lo.x:.3f}, {lo.z:.3f}, {-hi.y:.3f}) "
            f"max ({hi.x:.3f}, {hi.z:.3f}, {-lo.y:.3f})")
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), export_format='GLB', use_selection=True,
                                  export_yup=True, export_apply=True, export_materials='EXPORT', export_image_format='AUTO',
                                  export_tangents=False, export_animations=False)

def normal_is_opengl(normal_path, height_path):
    """OpenGL normals (what the engine wants) have green rising where the height rises down the picture."""
    def grey(path, ch):
        im = bpy.data.images.load(path); w, h = im.size
        px = np.empty(w * h * 4, dtype=np.float32); im.pixels.foreach_get(px)
        bpy.data.images.remove(im)
        return px.reshape(h, w, 4)[:, :, ch]   # Blender rows go bottom-up
    g = grey(normal_path, 1) - 0.5
    height = grey(height_path, 0)
    d_up = np.gradient(height, axis=0)   # rate of rise going up the picture (rows are bottom-up)
    return float((g * d_up).mean()) < 0   # OpenGL: normal leans away from the rise, so green < 0.5 where it rises upward

def textures():
    for surface, zipname in TEXTURES.items():
        folder = unzip(zipname)
        color, normal, height = (picture(folder, s) for s in ("_BaseColor.jpg", "_Normal.jpg", "_Displacement.jpg"))
        gl = normal_is_opengl(normal, height)
        for src, dst, flip in ((color, surface + ".jpg", False), (normal, surface + "_normal.jpg", not gl)):
            im = bpy.data.images.load(src)
            if im.size[0] != 2048: im.scale(2048, 2048)
            if flip:   # DirectX normal map: turn it into OpenGL by flipping green
                w, h = im.size; px = np.empty(w * h * 4, dtype=np.float32); im.pixels.foreach_get(px)
                px = px.reshape(h, w, 4); px[:, :, 1] = 1.0 - px[:, :, 1]; im.pixels.foreach_set(px.ravel())
            im.filepath_raw = os.path.join(TEXOUT, dst); im.file_format = 'JPEG'
            bpy.context.scene.render.image_settings.quality = 92
            im.save()
            bpy.data.images.remove(im)
        log(f"texture {surface}: {zipname} (normal map was {'OpenGL' if gl else 'DirectX, flipped'})")

os.makedirs(WORK, exist_ok=True)
for name, source, mode, gmin, gmax in MODELS:
    if not ONLY or name in ONLY: build(name, source, mode, gmin, gmax)
if not ONLY or "textures" in ONLY: textures()
if not ONLY or "boat" in ONLY: boat()
log("DONE")
