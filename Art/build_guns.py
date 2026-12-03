# The player's and the crew's guns as real models, each moving piece its own file so the game can work it: a CZ 75
# pistol (slide, frame, trigger, magazine; from a downloaded CC-BY model, see pistol()) and an AK-pattern rifle (body, bolt carrier with its charging handle, trigger,
# magazine). The trigger guards are open loops a finger goes through. Run with:
#   blender --background --factory-startup --python build_guns.py
# Writes ../Content/Models/Guns/<gun>_<part>.glb, drawn by Game/GunModels.cs. Gun space (what GunModels' numbers
# are in): the back of the bore line at the origin, the barrel along +forward, up +up; in Blender forward is -Y and
# up +Z (glTF: +Z and +Y). Sizes in metres; the pistol is 0.206 m long, the rifle 0.88 m.
import bpy, bmesh, math, os, sys, traceback
from mathutils import Matrix, Vector

ART = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models", "Guns_old"))   # the game's guns are now the Roblox AKM and CZ 75 (build_roblox_body.py -- guns)
os.makedirs(OUT, exist_ok=True)

def log(*a): print("[guns]", *a); sys.stdout.flush()

MATS = {}
def mat(name, rgb, rough=0.5, metal=0.0):
    if name in MATS: return MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    MATS[name] = m
    return m

STEEL = lambda: mat("Gun_Steel", (0.09, 0.09, 0.10), 0.35, 0.8)
BLACK = lambda: mat("Gun_Black", (0.035, 0.035, 0.04), 0.6)
POLY = lambda: mat("Gun_Polymer", (0.06, 0.06, 0.065), 0.7)
WOOD = lambda: mat("Gun_Wood", (0.36, 0.17, 0.07), 0.55)
BAKE = lambda: mat("Gun_Bakelite", (0.22, 0.09, 0.04), 0.5)
BRIGHT = lambda: mat("Gun_Bright", (0.32, 0.32, 0.34), 0.25, 1.0)

def P(f, x, z): return Vector((x, -f, z))   # gun space (forward, side (+ = left), up) -> Blender

def hexa(parts, name, corners, m, bevel=0.0015, segs=2):
    """A six-sided block from its 8 corners: back face (4, going round) then front face (4, same order)."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    v = [bm.verts.new(c) for c in corners]
    for f in ((0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)):
        bm.faces.new([v[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    o.data.materials.append(m)
    if bevel > 0:
        b = o.modifiers.new("bevel", 'BEVEL'); b.width = bevel; b.segments = segs; b.limit_method = 'ANGLE'
    parts.append(o)
    return o

def box(parts, name, f0, f1, x0, x1, z0, z1, m, bevel=0.0015, segs=2):
    """An axis-aligned block: forward f0..f1, side x0..x1, up z0..z1."""
    c = [P(f0, x0, z0), P(f0, x1, z0), P(f0, x1, z1), P(f0, x0, z1),
         P(f1, x0, z0), P(f1, x1, z0), P(f1, x1, z1), P(f1, x0, z1)]
    return hexa(parts, name, c, m, bevel, segs)

def slab(parts, name, back_top, back_bot, front_top, front_bot, half_back, half_front, m, bevel=0.0015, segs=2):
    """A block from four (forward, up) corners on its side outline and its half-widths at back and front."""
    (f0t, z0t), (f0b, z0b), (f1t, z1t), (f1b, z1b) = back_top, back_bot, front_top, front_bot
    c = [P(f0b, -half_back, z0b), P(f0b, half_back, z0b), P(f0t, half_back, z0t), P(f0t, -half_back, z0t),
         P(f1b, -half_front, z1b), P(f1b, half_front, z1b), P(f1t, half_front, z1t), P(f1t, -half_front, z1t)]
    return hexa(parts, name, c, m, bevel, segs)

def tube(parts, name, f0, f1, r, m, z=0.0, x=0.0, verts=16):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=f1 - f0,
                                        location=P((f0 + f1) / 2, x, z), rotation=(math.pi / 2, 0, 0))
    o = bpy.context.active_object; o.name = name; o.data.materials.append(m)
    parts.append(o)
    return o

def export(parts, gun, part):
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = f"{gun}_{part}"
    path = os.path.join(OUT, f"{gun}_{part}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True,
                              export_yup=True, export_animations=False, export_skins=False)
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    log(f"{gun}_{part}: {tris} faces before bevel, {os.path.getsize(path) // 1024} KB")
    bpy.data.objects.remove(o)

CZ75 = os.path.join(ART, "downloads", "sketchfab", "cz75", "cz_75_classic_and_modern_editions.glb")
CZ75_PARTS = {   # the download's pieces (the classic edition: its "<name> low_cz75_0" meshes) -> the game's parts
    "slide": ["sighting_device"],
    "frame": ["base", "barrel", "hammer", "safety", "slide_stop", "realiser"],
    "trigger": ["trigger"],
    "mag": ["empty magazine"],
}

def pistol():
    """The CZ 75 from "Cz 75 classic and modern editions" by e.belous (Sketchfab, CC Attribution 4.0, credited in
    Art/downloads/sketchfab/CREDITS.md): the classic edition, blued steel and wooden grips, already modelled in
    pieces. Moved into gun space (the back of the slide on the bore line at the origin), sized to the real 206 mm,
    and written out as the game's four parts. Logs where the grip and the trigger's face are (GunModels' numbers)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=CZ75)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = {}
    for o in new:
        if o.type == 'MESH' and o.name.endswith(" low_cz75_0"):
            meshes[o.name[:-len(" low_cz75_0")]] = o
    missing = [n for ns in CZ75_PARTS.values() for n in ns if n not in meshes]
    if missing: raise RuntimeError("not in the download: %s" % missing)
    for o in meshes.values():                      # bake the importer's node transforms into the meshes
        o.data.transform(o.matrix_world)
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
    for o in new:
        if o not in meshes.values(): bpy.data.objects.remove(o)
    def bounds(objs):
        pts = [v.co for o in objs for v in o.data.vertices]
        return (Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))),
                Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))
    blo, bhi = bounds([meshes["barrel"]])
    slo, shi = bounds([meshes["sighting_device"]])
    alo, ahi = bounds(list(meshes.values()))
    origin = Vector(((blo.x + bhi.x) / 2, shi.y, (blo.z + bhi.z) / 2))   # back of the slide, on the bore line
    s = 0.206 / (ahi.y - alo.y)                                             # the real CZ 75's overall length
    for o in meshes.values():
        o.data.transform(Matrix.Diagonal((s, s, s, 1)) @ Matrix.Translation(-origin))
    def gun(p): return (-p.y, p.z)                                          # Blender -> (forward, up)
    muzzle = max(-v.co.y for v in meshes["barrel"].data.vertices)
    mag = [gun(v.co) for v in meshes["empty magazine"].data.vertices]
    grip = (sum(f for f, _ in mag) / len(mag), sum(z for _, z in mag) / len(mag))
    trig = [gun(v.co) for v in meshes["trigger"].data.vertices]
    tz = sum(z for _, z in trig) / len(trig)
    face = max(f for f, z in trig if abs(z - tz) < 0.004)
    log("pistol: scale %.3f, muzzle %.3f m ahead, grip middle %.3f ahead %.3f down, trigger face %.3f ahead %.3f down"
        % (s, muzzle, grip[0], -grip[1], face, -tz))
    for part, names in CZ75_PARTS.items():
        export([meshes[n] for n in names], "pistol", part)

def rifle():
    b = []
    box(b, "butt_plate", 0.0, 0.012, -0.022, 0.022, -0.158, -0.032, STEEL())
    slab(b, "stock", (0.012, -0.032), (0.012, -0.158), (0.255, 0.004), (0.255, -0.056), 0.021, 0.016, WOOD(), 0.004)
    box(b, "receiver", 0.25, 0.52, -0.0165, 0.0165, -0.045, 0.022, STEEL(), 0.002)
    box(b, "dust_cover", 0.262, 0.505, -0.0135, 0.0135, 0.020, 0.032, STEEL(), 0.004)
    box(b, "port", 0.37, 0.47, -0.0169, -0.0160, -0.004, 0.016, BLACK(), 0.0004)         # ejection port, right side
    box(b, "rear_sight", 0.505, 0.55, -0.010, 0.010, 0.020, 0.040, STEEL())
    slab(b, "grip", (0.275, -0.045), (0.250, -0.142), (0.312, -0.045), (0.287, -0.142), 0.0145, 0.0145, BAKE(), 0.004)
    box(b, "guard_front", 0.349, 0.356, -0.005, 0.005, -0.072, -0.044, STEEL())
    slab(b, "guard_bottom", (0.296, -0.066), (0.296, -0.072), (0.356, -0.066), (0.356, -0.072), 0.005, 0.005, STEEL())
    box(b, "lower_guard", 0.52, 0.70, -0.022, 0.022, -0.050, -0.004, WOOD(), 0.008)
    box(b, "upper_guard", 0.555, 0.70, -0.015, 0.015, 0.004, 0.033, WOOD(), 0.007)
    box(b, "gas_block", 0.70, 0.73, -0.012, 0.012, -0.012, 0.030, STEEL())
    tube(b, "barrel", 0.52, 0.845, 0.0105, STEEL())
    box(b, "front_sight", 0.79, 0.82, -0.009, 0.009, -0.012, 0.046, STEEL())
    tube(b, "brake", 0.84, 0.88, 0.0135, STEEL())
    export(b, "ak", "body")
    # Bolt carrier and charging handle: they ride back 10 cm on each shot (right side).
    k = []
    box(k, "carrier", 0.372, 0.468, -0.0178, -0.0158, -0.004, 0.016, BRIGHT(), 0.0006)
    box(k, "handle_stalk", 0.452, 0.466, -0.031, -0.017, 0.0, 0.010, BRIGHT(), 0.001)
    box(k, "handle_knob", 0.449, 0.470, -0.038, -0.030, -0.004, 0.014, BRIGHT(), 0.003)
    export(k, "ak", "bolt")
    t = []
    slab(t, "trigger", (0.316, -0.045), (0.320, -0.064), (0.322, -0.045), (0.326, -0.064), 0.003, 0.003, STEEL(), 0.001)
    export(t, "ak", "trigger")
    # The curved magazine, in three segments down and forward.
    m = []
    w = 0.012
    segs = [((0.360, -0.045), (0.405, -0.045)), ((0.378, -0.10), (0.424, -0.098)), ((0.408, -0.152), (0.456, -0.146)),
            ((0.452, -0.198), (0.500, -0.188))]
    for i in range(3):
        (b0, f0), (b1, f1) = segs[i], segs[i + 1]
        c = [P(b0[0], -w, b0[1]), P(b0[0], w, b0[1]), P(f0[0], w, f0[1]), P(f0[0], -w, f0[1]),
             P(b1[0], -w, b1[1]), P(b1[0], w, b1[1]), P(f1[0], w, f1[1]), P(f1[0], -w, f1[1])]
        hexa(m, "mag%d" % i, c, STEEL(), 0.002)
    export(m, "ak", "mag")

try:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pistol()
    rifle()
except Exception:
    traceback.print_exc(); sys.exit(1)
