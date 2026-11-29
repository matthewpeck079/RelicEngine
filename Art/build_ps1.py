# The PS1 look's art for Relic Engine. Run with:
#   blender --background --factory-startup --python build_ps1.py
#   blender --background --factory-startup --python build_explorer.py -- --ps1     (the player)
# Takes every finished model in ../Content/Models and makes a low-poly copy in ../Content/Models/ps1:
# a few hundred flat-shaded triangles, one flat colour a face, a handful of big leaves instead of
# thousands, pictures shrunk to 128 px. Also paints the 64x64 dithered surface textures into
# ../Content/Textures/ps1. The game uses the ps1 folders when GameSettings.Ps1Look is on; the
# originals are never touched. A picture of every low-poly model goes to previews/ps1_models.png.
import bpy, bmesh, glob, math, os, random, sys
import numpy as np
from mathutils import Vector

ART = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
TEXTURES = os.path.normpath(os.path.join(ART, "..", "Content", "Textures", "ps1"))
OUT = os.path.join(MODELS, "ps1")

def log(*a): print("[ps1]", *a); sys.stdout.flush()

# Triangles for the solid part and for the leaves of each model (first name that matches wins).
BUDGETS = [
    ("boat_hull", 700, 0), ("boat_wheelhouse", 260, 0), ("boat_crane", 160, 0), ("boat_mast", 90, 0),
    ("tree", 500, 1150), ("bush", 0, 260), ("plant_anthurium", 0, 220), ("plant_fern_real", 0, 200),
    ("plant_bush", 0, 160), ("plant_banana", 0, 200), ("plant", 0, 110), ("rock", 480, 0), ("pillar", 110, 0), ("barrel", 160, 0),
    ("crate", 150, 0), ("carved_block", 70, 0), ("rubble", 90, 0), ("gas_tank", 70, 0), ("", 150, 150),
]

def budget_for(name):
    return next((s, l) for key, s, l in BUDGETS if name.startswith(key))

# ---------------------------------------------------------------- low-poly pass
def has_image(mat):
    return bool(mat and mat.node_tree and any(n.type == 'TEX_IMAGE' and n.image for n in mat.node_tree.nodes))

def leaf_slots(me):
    """Material slots that are loose painted leaves (not pictures on a scanned plant)."""
    return {i for i, m in enumerate(me.materials) if m and ("Leaf" in m.name or "Leaves" in m.name) and not has_image(m)}

def tris(me, slots=None, inside=True):
    return sum(len(p.vertices) - 2 for p in me.polygons if slots is None or (p.material_index in slots) == inside)

def thin_leaves(me, budget, seed):
    """Keep a few leaves and make them bigger: a PS1 tree is a handful of large leaves, not thousands."""
    slots = leaf_slots(me)
    if not slots or tris(me, slots) <= budget: return
    bm = bmesh.new(); bm.from_mesh(me)
    faces = [f for f in bm.faces if f.material_index in slots]
    seen, islands = set(), []
    for f in faces:
        if f in seen: continue
        seen.add(f); stack, island = [f], []
        while stack:
            g = stack.pop(); island.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h not in seen and h.material_index in slots: seen.add(h); stack.append(h)
        islands.append(island)
    total = sum(len(f.verts) - 2 for f in faces)
    keep_n = max(3, int(len(islands) * budget / total))
    if keep_n < len(islands):
        random.Random(seed).shuffle(islands)
        grow = min(math.sqrt(len(islands) / keep_n), 3.5)     # cover about the same area with fewer leaves
        for island in islands[:keep_n]:
            verts = {v for f in island for v in f.verts}
            c = sum((v.co for v in verts), Vector()) / len(verts)
            for v in verts: v.co = c + (v.co - c) * grow
        bmesh.ops.delete(bm, geom=[f for island in islands[keep_n:] for f in island], context='FACES')
    bm.to_mesh(me); bm.free(); me.update()

def crown_blobs(me, seed):
    """A tree's thousands of leaves become a few big faceted clumps, each the outline of the leaves it replaces."""
    slots = leaf_slots(me)
    bm = bmesh.new(); bm.from_mesh(me)
    faces = [f for f in bm.faces if f.material_index in slots]
    if len(faces) < 50: bm.free(); return
    layer, on_verts = None, False
    for coll, v in ((bm.loops.layers.color, False), (bm.loops.layers.float_color, False), (bm.verts.layers.color, True), (bm.verts.layers.float_color, True)):
        if len(coll): layer, on_verts = coll.active or coll[0], v; break
    def colour(f):
        return np.array(f.verts[0][layer] if on_verts else f.loops[0][layer]) if layer else np.ones(4)

    rng = np.random.default_rng(seed)
    pts = np.array([f.calc_center_median() for f in faces])
    cols = np.array([colour(f) for f in faces])
    k = int(np.clip(len(faces) // 500, 8, 14))              # a dozen-odd round clumps (80 triangles each): a lumpy outline
    centres = pts[rng.choice(len(pts), k, replace=False)]
    for _ in range(10):                                     # k-means: which clump each leaf belongs to
        owner = np.argmin(((pts[:, None] - centres[None]) ** 2).sum(-1), axis=1)
        centres = np.array([pts[owner == i].mean(0) if (owner == i).any() else centres[i] for i in range(k)])
    slot = faces[0].material_index
    bmesh.ops.delete(bm, geom=faces, context='FACES')
    for i in range(k):
        mine = pts[owner == i]
        if len(mine) < 8: continue
        tint = cols[owner == i].mean(0) * np.array([1.15, 1.15, 1.15, 1.0])
        # A round lump the size of the leaves it replaces (an outline of scattered leaves came out as a long
        # spiky crystal), a little dented so no two look the same.
        centre, spread = mine.mean(0), np.maximum(mine.std(0) * 1.85, 0.35)   # big enough that the lumps meet
        made = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)["verts"]   # 80 faces: round, not a gem
        for v in made:
            v.co = Vector(centre + np.array(v.co) * spread * rng.uniform(0.85, 1.12))
        new_faces = {f for v in made for f in v.link_faces}
        bmesh.ops.recalc_face_normals(bm, faces=list(new_faces))
        for f in new_faces:
            f.material_index = slot
            f.normal_update()
            lit = 0.72 + 0.4 * (f.normal.z * 0.5 + 0.5) + rng.uniform(-0.04, 0.04)   # light on top, shade underneath
            c = tint * np.array([lit, lit, lit, 1.0])
            if layer:
                for l in f.loops:
                    if on_verts: l.vert[layer] = c
                    else: l[layer] = c
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f.material_index in slots])
    bm.to_mesh(me); bm.free(); me.update()

def drop_small_parts(me, smallest):
    """Loose bits too small to see at this resolution (buttons, laces, stitching) just cost triangles."""
    bm = bmesh.new(); bm.from_mesh(me)
    size = max((max(v.co[i] for v in bm.verts) - min(v.co[i] for v in bm.verts)) for i in range(3))
    seen, doomed, parts = set(), [], 0
    for start in bm.verts:
        if start in seen: continue
        seen.add(start); stack, island = [start], []
        while stack:
            v = stack.pop(); island.append(v)
            for e in v.link_edges:
                o = e.other_vert(v)
                if o not in seen: seen.add(o); stack.append(o)
        parts += 1
        if max(max(v.co[i] for v in island) - min(v.co[i] for v in island) for i in range(3)) < smallest * size: doomed += island
    bmesh.ops.delete(bm, geom=doomed, context='VERTS')
    bm.to_mesh(me); bm.free(); me.update()
    log(f"  {parts} loose parts, dropped {len(doomed)} corners of tiny ones")

def apply(ob, mod):
    bpy.context.view_layer.objects.active = ob
    with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]):
        bpy.ops.object.modifier_move_to_index(modifier=mod.name, index=0)   # before the skeleton, if there is one
        bpy.ops.object.modifier_apply(modifier=mod.name)

def decimate(ob, solid_budget, leaf_budget):
    me = ob.data
    # Flat areas first (a crate's plank is two triangles, not fifty), then collapse what's left.
    m = ob.modifiers.new("ps1_planar", 'DECIMATE')
    m.decimate_type = 'DISSOLVE'; m.angle_limit = math.radians(9); m.delimit = {'MATERIAL', 'UV'}
    apply(ob, m)
    apply(ob, ob.modifiers.new("ps1_tri", 'TRIANGULATE'))
    slots = leaf_slots(me)
    for part_slots, inside, budget in ((slots, False, solid_budget), (slots, True, leaf_budget)):
        if inside and not slots: continue
        for _ in range(5):
            now = tris(me, part_slots, inside)
            if budget <= 0 or now <= budget * 1.1: break
            group = ob.vertex_groups.new(name="ps1_part")
            verts = {v for p in me.polygons if (p.material_index in part_slots) == inside for v in p.vertices}
            group.add(list(verts), 1.0, 'REPLACE')
            m = ob.modifiers.new("ps1_collapse", 'DECIMATE')
            m.decimate_type = 'COLLAPSE'; m.vertex_group = group.name
            m.ratio = max(0.02, 1.0 - (now - budget) / len(me.polygons))   # of the whole mesh, taken from this part
            apply(ob, m)
            ob.vertex_groups.remove(ob.vertex_groups["ps1_part"])
            log("  collapse", now, "->", tris(me, part_slots, inside))

def rigid_weights(ob):
    """Each corner follows one bone only, so limbs move as stiff parts instead of stretching skin."""
    for v in ob.data.vertices:
        groups = sorted(((g.weight, g.group) for g in v.groups), reverse=True)
        if not groups: continue
        for _, g in groups[1:]: ob.vertex_groups[g].remove([v.index])
        ob.vertex_groups[groups[0][1]].add([v.index], 1.0, 'REPLACE')

def flat_faces(ob):
    """Flat facets, one flat colour a face."""
    me = ob.data
    old = me.color_attributes.active_color or (me.color_attributes[0] if len(me.color_attributes) else None)
    if old:
        if old.domain == 'POINT': src = [tuple(old.data[l.vertex_index].color) for l in me.loops]
        else: src = [tuple(d.color) for d in old.data]
        name = old.name
        me.color_attributes.remove(old)
        new = me.color_attributes.new(name=name, type='BYTE_COLOR', domain='CORNER')
        for p in me.polygons:
            ls = list(p.loop_indices)
            avg = [sum(src[i][k] for i in ls) / len(ls) for k in range(4)]
            for i in ls: new.data[i].color = avg
        me.color_attributes.active_color = new
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
    if "custom_normal" in me.attributes: me.attributes.remove(me.attributes["custom_normal"])
    for p in me.polygons: p.use_smooth = False
    me.update()

def lowpoly(ob, solid_budget, leaf_budget, rigid=False, seed=1, crown=False):
    me = ob.data
    before = tris(me)
    cards = any(m and "Card" in m.name for m in me.materials)   # foliage cards: already few, and their normals are set by hand
    if not cards:
        if not leaf_slots(me): solid_budget = solid_budget or leaf_budget   # a scanned plant is one textured mesh
        if rigid: drop_small_parts(me, 0.035)
        if crown: crown_blobs(me, seed)
        else: thin_leaves(me, leaf_budget, seed)
        decimate(ob, solid_budget, leaf_budget)
        if rigid: rigid_weights(ob)
        flat_faces(ob)
    slots = leaf_slots(me)
    log(f"{ob.name}: {before} -> {tris(me)} triangles ({tris(me, slots, False)} solid, {tris(me, slots)} leaves)" + (" (cards kept)" if cards else ""))

def shrink_images(limit=128):
    for img in bpy.data.images:
        if img.size[0] > limit or img.size[1] > limit:
            k = limit / max(img.size)
            img.scale(max(1, int(img.size[0] * k)), max(1, int(img.size[1] * k)))
            img.pack()

def models():
    os.makedirs(OUT, exist_ok=True)
    for path in sorted(glob.glob(os.path.join(MODELS, "*.glb"))):
        name = os.path.splitext(os.path.basename(path))[0]
        if name == "explorer": continue        # has a skeleton: build_explorer.py --ps1 makes it
        only = [n for n in os.environ.get("RELIC_ONLY", "").split(",") if n]
        if only and name not in only: continue  # RELIC_ONLY=rock_a,rock_b: remake just those
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=path)
        solid, leaf = budget_for(name)
        obs = [o for o in bpy.data.objects if o.type == 'MESH']
        for i, ob in enumerate(obs): lowpoly(ob, solid, leaf, seed=i + 1, crown=name.startswith("tree"))
        shrink_images()
        bpy.ops.object.select_all(action='DESELECT')
        for ob in obs: ob.select_set(True)
        bpy.context.view_layer.objects.active = obs[0]
        kw = dict(filepath=os.path.join(OUT, name + ".glb"), export_format='GLB', use_selection=True, export_apply=True, export_yup=True)
        try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
        except TypeError: bpy.ops.export_scene.gltf(**kw)

# ---------------------------------------------------------------- 64x64 painted textures
N = 64
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0
DITHER = np.tile(BAYER, (N // 4, N // 4))

def tnoise(cells, rng):
    """Smooth noise 0-1 that tiles."""
    g = rng.random((cells, cells))
    xs = np.arange(N) * cells / N
    i0 = np.floor(xs).astype(int); f = xs - i0; f = f * f * (3 - 2 * f); i1 = (i0 + 1) % cells
    fy, fx = f[:, None], f[None, :]
    return (g[np.ix_(i0, i0)] * (1 - fx) + g[np.ix_(i0, i1)] * fx) * (1 - fy) + (g[np.ix_(i1, i0)] * (1 - fx) + g[np.ix_(i1, i1)] * fx) * fy

def tones(v, palette):
    """A few flat tones, with an ordered dither where one meets the next."""
    pal = np.array(palette)
    idx = np.clip(np.floor(np.clip(v, 0, 1) * (len(pal) - 1) + DITHER), 0, len(pal) - 1).astype(int)
    return pal[idx]

def save(name, rgb):
    h, w, _ = rgb.shape
    img = bpy.data.images.new(name, w, h, alpha=False)
    px = np.ones((h, w, 4), np.float32); px[..., :3] = rgb[::-1]
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = os.path.join(TEXTURES, name + ".png"); img.file_format = 'PNG'; img.save()
    log("painted", img.filepath_raw)

def textures():
    os.makedirs(TEXTURES, exist_ok=True)
    rng = np.random.default_rng(11)
    y, x = np.mgrid[0:N, 0:N]

    # Ground: soft patches of three or four tones.
    v = 0.6 * tnoise(4, rng) + 0.4 * tnoise(8, rng)
    v = (v - v.min()) / (v.max() - v.min())
    save("ground", tones(v, [(0.60, 0.66, 0.50), (0.72, 0.77, 0.58), (0.83, 0.86, 0.66), (0.95, 0.94, 0.74)]))

    # Stone: tidy blocks, each its own tone, light on the top edge and dark in the joints.
    row = y // 16; xx = (x + 16 * (row % 2)) % N; lx, ly = xx % 32, y % 16
    tone = rng.random((4, 2))[row, xx // 32] * 0.35 + 0.4
    v = tone + 0.16 * ((ly < 2) | (lx < 2)) - 0.14 * ((ly > 12) | (lx > 28))
    v = np.where((ly == 15) | (lx == 31), 0.0, v)
    save("stone", tones(v, [(0.46, 0.44, 0.42), (0.66, 0.64, 0.60), (0.80, 0.78, 0.72), (0.93, 0.91, 0.84)]))

    # Rock: lots of small angular facets, each shaded across, lit on one rim, dark cracks between them,
    # pits and pale lichen flecks. Its own random stream, so the other textures stay as they were.
    rng.random((9, 2)); rng.random(9); rng.random(9)                       # the draws the old rock made, so bark keeps its look
    r2 = np.random.default_rng(23)
    # Clean, not busy (the reference look is flat simple colour): a dozen flat facets, each its own shade with a
    # lit upper rim, joined by cracks only a shade darker. Noise, pits and flecks read as camouflage at full res.
    k = 12
    pts = r2.random((k, 2)) * N; shade = r2.random(k)
    d = np.stack([np.hypot((x - px + N / 2) % N - N / 2, (y - py + N / 2) % N - N / 2) for px, py in pts])
    order = np.argsort(d, axis=0); near = order[0]
    f1, f2 = np.take_along_axis(d, order[:1], 0)[0], np.take_along_axis(d, order[1:2], 0)[0]
    v = 0.35 + 0.4 * shade[near]
    rim = (f2 - f1 < 2.5) & (((pts[near, 1] - y + N / 2) % N - N / 2) > 0)   # the upper edge of each facet catches light
    v = np.where(rim, v + 0.2, v)
    v = np.where(f2 - f1 < 1.0, v - 0.3, v)                                  # cracks: a shade darker, not black
    save("rock", tones(v, [(0.50, 0.49, 0.48), (0.64, 0.63, 0.61), (0.77, 0.76, 0.72), (0.90, 0.88, 0.83)]))

    # Bark: wavering vertical ridges with dark grooves.
    cols = tnoise(16, rng)[0]
    v = cols[(x + np.round(1.6 * np.sin(y * 6.283 * 2 / N)).astype(int)) % N] * 0.8 + 0.2 * tnoise(4, rng)
    save("bark", tones(v, [(0.42, 0.36, 0.30), (0.62, 0.54, 0.44), (0.78, 0.69, 0.56), (0.92, 0.83, 0.68)]))

    # No bumps: PS1 surfaces are flat.
    for name in ("ground", "stone", "rock", "bark"):
        save(name + "_normal", np.tile(np.array([0.5, 0.5, 1.0]), (4, 4, 1)))

# ---------------------------------------------------------------- one picture of everything
def sheet():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    files = sorted(glob.glob(os.path.join(OUT, "*.glb")))
    per_row = 6
    for i, path in enumerate(files):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=path)
        new = [o for o in bpy.data.objects if o not in before and o.type == 'MESH']
        if not new: continue
        pts = [o.matrix_world @ Vector(c) for o in new for c in o.bound_box]
        lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        k = 1.7 / max(hi - lo)
        for o in [o for o in bpy.data.objects if o not in before and o.parent is None]:
            o.scale *= k
            o.location = o.location * k + Vector(((i % per_row) * 2.2, 0, -(i // per_row) * 2.6)) - Vector(((lo.x + hi.x) / 2 * k, (lo.y + hi.y) / 2 * k, lo.z * k))
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'; scene.display.shading.color_type = 'VERTEX'
    rows = (len(files) + per_row - 1) // per_row
    scene.render.resolution_x, scene.render.resolution_y = 1500, 300 * rows
    world = bpy.data.worlds.new("w"); scene.world = world; world.color = (0.75, 0.72, 0.65)
    cam_d = bpy.data.cameras.new("cam"); cam_d.type = 'ORTHO'; cam_d.ortho_scale = per_row * 2.2
    cam = bpy.data.objects.new("cam", cam_d); scene.collection.objects.link(cam); scene.camera = cam
    centre = Vector(((per_row - 1) * 1.1, 0, -(rows - 1) * 1.3 + 0.85))
    cam.location = centre + Vector((0, -30, 0))
    cam.rotation_euler = (math.radians(90), 0, 0)
    scene.render.filepath = os.path.join(ART, "previews", "ps1_models.png")
    bpy.ops.render.render(write_still=True)

if __name__ == "__main__":
    textures()
    models()
    sheet()
