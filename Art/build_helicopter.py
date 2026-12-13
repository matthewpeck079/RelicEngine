# The RPG helicopter (Game/Crumbling.Helicopter.cs: the north flat's rocket is fired from its door) and the RPG launcher
# its gunman holds, built from primitives. A generic utility helicopter, not any real type: a cabin with both side
# doors open, a glazed nose, a tail boom with fin and stabiliser, skids. Writes Content/Models/:
#   heli_body.glb        origin on the ground under the rotor mast, nose toward -Y in Blender (+Z in the game)
#   heli_rotor.glb       the main rotor, origin at its hub (game: spins about +Y; the hub sits at HUB in the body)
#   heli_tail_rotor.glb  the tail rotor, origin at its hub (game: spins about +X; at TAIL in the body)
#   rpg.glb              the launcher (no rocket in it): tube along -Y (game +Z), origin at the grip, muzzle 0.62 m forward
#   blender --background --factory-startup --python Art/build_helicopter.py
# Game/Crumbling.Helicopter.cs has HUB, TAIL, DOOR and the launcher's MUZZLE numbers: change them together.
import bpy, bmesh, math, os, sys, traceback
from mathutils import Vector

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Content", "Models"))

def log(*a): print("[heli]", *a); sys.stdout.flush()

MATS = {}
def mat(name, rgb, rough=0.5, metal=0.0):
    if name in MATS: return MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    MATS[name] = m
    return m

PAINT = lambda: mat("Heli_Paint", (0.07, 0.085, 0.07), 0.55)      # dark olive grey, no markings
BELLY = lambda: mat("Heli_Belly", (0.11, 0.115, 0.11), 0.6)
BLACK = lambda: mat("Heli_Black", (0.02, 0.02, 0.022), 0.5)
GLASS = lambda: mat("Heli_Glass", (0.03, 0.045, 0.06), 0.08, 0.6)
METAL = lambda: mat("Heli_Metal", (0.22, 0.22, 0.23), 0.35, 0.9)
FLOOR = lambda: mat("Heli_Floor", (0.04, 0.04, 0.04), 0.8)
TUBE = lambda: mat("Rpg_Tube", (0.16, 0.18, 0.1), 0.6)
WOOD = lambda: mat("Rpg_Wood", (0.33, 0.16, 0.06), 0.55)

def hexa(parts, name, c, m, bevel=0.03, segs=2):
    """A six-sided block from its 8 corners: bottom face (4, going round) then top face (4, same order)."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    v = [bm.verts.new(p) for p in c]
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

def box(parts, name, x0, x1, y0, y1, z0, z1, m, bevel=0.03):
    return hexa(parts, name, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
                              (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], m, bevel)

def section(parts, name, y0, y1, a, b, m, bevel=0.04):
    """A tapered block along y: a and b are (half width, z bottom, z top) at y0 and y1."""
    (w0, b0, t0), (w1, b1, t1) = a, b
    return hexa(parts, name, [(-w0, y0, b0), (w0, y0, b0), (w1, y1, b1), (-w1, y1, b1),
                              (-w0, y0, t0), (w0, y0, t0), (w1, y1, t1), (-w1, y1, t1)], m, bevel)

def cyl(parts, name, a, b, r0, r1, m, verts=16):
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r0, radius2=r1, depth=d.length, location=(a + b) / 2)
    o = bpy.context.active_object; o.name = name
    o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d.normalized())
    o.data.materials.append(m)
    parts.append(o)
    return o

def export(parts, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.convert(target='MESH')   # apply the bevels
    if len(parts) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name
    path = os.path.join(OUT, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True,
                              export_yup=True, export_animations=False, export_skins=False)
    log(f"{name}: {len(o.data.polygons)} faces, {len(o.data.vertices)} verts, {os.path.getsize(path) // 1024} KB")
    bpy.data.objects.remove(o)

# Blender: x across (the door side is -x), -y forward (the nose), z up. Ground under the mast at the origin.
HUB = (0.0, 0.3, 3.55)          # the main rotor's hub
TAIL = (0.32, 8.75, 2.95)       # the tail rotor's hub (on the fin's right)

def body():
    p = []
    F, R, Z0, Z1, W = -1.9, 2.3, 0.62, 2.25, 1.15       # cabin: front and back, floor and roof, half width
    box(p, "floor", -W, W, F, R, Z0 - 0.14, Z0, FLOOR(), 0.02)
    section(p, "belly", F, R, (W - 0.1, Z0 - 0.42, Z0 - 0.12), (W - 0.15, Z0 - 0.3, Z0 - 0.12), BELLY())
    box(p, "roof", -W, W, F, R, Z1, Z1 + 0.12, PAINT())
    box(p, "back", -W, W, R - 0.12, R, Z0, Z1, PAINT())
    for s in (-1, 1):   # the door frames: a post at the front and back of each open side, and a sill under it
        box(p, f"post_f{s}", s * W - 0.07, s * W + 0.07, F + 0.55, F + 0.75, Z0, Z1, PAINT(), 0.02)
        box(p, f"post_b{s}", s * W - 0.07, s * W + 0.07, R - 0.55, R - 0.12, Z0, Z1, PAINT(), 0.02)
        box(p, f"wall_b{s}", s * W - 0.05, s * W + 0.05, R - 0.55, R, Z0, Z1, PAINT(), 0.02)
        box(p, f"rail{s}", s * W - 0.04, s * W + 0.04, F + 0.75, R - 0.55, Z1 - 0.08, Z1 - 0.02, METAL(), 0.01)
    # the bench along the back wall and the pilots' seats' backs (seen through the doors)
    box(p, "bench", -W + 0.15, W - 0.15, R - 0.62, R - 0.12, Z0, Z0 + 0.45, BLACK(), 0.02)
    box(p, "bench_back", -W + 0.15, W - 0.15, R - 0.2, R - 0.12, Z0 + 0.45, Z0 + 1.1, BLACK(), 0.02)
    for s in (-1, 1): box(p, f"seat{s}", s * 0.55 - 0.25, s * 0.55 + 0.25, F + 0.2, F + 0.35, Z0, Z0 + 1.2, BLACK(), 0.03)
    # the nose: the cockpit's lower half painted, a big glazed upper half sloping down to the chin
    section(p, "chin", F - 1.55, F, (0.55, Z0 - 0.2, Z0 + 0.25), (W, Z0 - 0.42, Z0 + 0.55), PAINT(), 0.12)
    section(p, "canopy", F - 1.5, F + 0.05, (0.5, Z0 + 0.22, Z0 + 0.6), (W - 0.04, Z0 + 0.5, Z1 + 0.08), GLASS(), 0.12)
    box(p, "canopy_frame", -0.04, 0.04, F - 1.2, F + 0.05, Z1 - 0.2, Z1 + 0.1, PAINT(), 0.01)
    # engine housing over the cabin, exhausts, the mast
    section(p, "engine", F + 0.6, R + 0.9, (0.62, Z1 + 0.1, Z1 + 0.7), (0.5, Z1 + 0.1, Z1 + 0.55), PAINT(), 0.15)
    for s in (-1, 1):
        cyl(p, f"intake{s}", (s * 0.6, F + 0.75, Z1 + 0.42), (s * 0.66, F + 0.95, Z1 + 0.42), 0.17, 0.17, BLACK())
        cyl(p, f"exhaust{s}", (s * 0.4, R + 0.5, Z1 + 0.45), (s * 0.62, R + 1.15, Z1 + 0.6), 0.14, 0.17, BLACK())
    cyl(p, "mast", (HUB[0], HUB[1], Z1 + 0.6), HUB, 0.1, 0.08, METAL())
    # the tail boom, tapering up to the fin; the stabiliser; the fin; the tail skid
    section(p, "boom", R - 0.1, 8.6, (0.5, Z0 + 0.65, Z1 + 0.05), (0.16, 2.05, 2.4), PAINT(), 0.08)
    box(p, "stab", -1.1, 1.1, 6.3, 6.9, 2.05, 2.12, PAINT(), 0.02)
    hexa(p, "fin", [(-0.05, 8.2, 2.0), (0.05, 8.2, 2.0), (0.05, 9.0, 2.0), (-0.05, 9.0, 2.0),
                    (-0.04, 8.75, 3.7), (0.04, 8.75, 3.7), (0.04, 9.25, 3.75), (-0.04, 9.25, 3.75)], PAINT(), 0.02)
    cyl(p, "tail_shaft", (0.05, TAIL[1], TAIL[2]), TAIL, 0.05, 0.05, METAL(), 8)
    cyl(p, "tail_skid", (0, 8.4, 2.0), (0, 8.9, 1.55), 0.025, 0.02, METAL(), 6)
    # the skids: two long tubes, turned up at the front, on two cross tubes
    for s in (-1, 1):
        x = s * 1.25
        cyl(p, f"skid{s}", (x, -1.7, 0.05), (x, 2.4, 0.05), 0.05, 0.05, METAL(), 10)
        cyl(p, f"skid_tip{s}", (x, -1.7, 0.05), (x, -2.15, 0.3), 0.05, 0.04, METAL(), 10)
        for y in (-0.9, 1.6):
            cyl(p, f"strut{s}{y}", (x, y, 0.05), (s * 0.85, y, Z0 - 0.3), 0.045, 0.045, METAL(), 8)
    for y in (-0.9, 1.6): cyl(p, f"cross{y}", (-0.85, y, Z0 - 0.32), (0.85, y, Z0 - 0.32), 0.045, 0.045, METAL(), 8)
    # its lights: a red one under the belly, and the green and red at the stabiliser's tips
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.07, location=(0, 0.5, Z0 - 0.45)); o = bpy.context.active_object
    o.data.materials.append(mat("Heli_Beacon", (0.9, 0.08, 0.05), 0.3)); p.append(o)
    export(p, "heli_body")

def rotor():
    p = []
    cyl(p, "hub", (0, 0, -0.12), (0, 0, 0.12), 0.2, 0.16, METAL())
    for k in range(4):   # four blades, 7.2 m from the hub, a little twist and droop
        a = k * math.pi / 2
        c, s = math.cos(a), math.sin(a)
        def at(r, w, z): return (c * r - s * w, s * r + c * w, z)
        hexa(p, f"blade{k}", [at(0.25, -0.16, -0.02), at(7.2, -0.15, -0.16), at(7.2, 0.15, -0.16), at(0.25, 0.16, -0.02),
                              at(0.25, -0.16, 0.02), at(7.2, -0.15, -0.13), at(7.2, 0.15, -0.13), at(0.25, 0.16, 0.02)],
             BLACK(), 0.0)
    export(p, "heli_rotor")

def tail_rotor():
    p = []
    cyl(p, "hub", (-0.06, 0, 0), (0.06, 0, 0), 0.09, 0.07, METAL(), 10)
    for k in range(2):   # two blades turning in the y-z plane (about x)
        a = k * math.pi
        c, s = math.cos(a), math.sin(a)
        def at(r, w, x): return (x, c * r - s * w, s * r + c * w)
        hexa(p, f"blade{k}", [at(0.08, -0.07, -0.015), at(1.15, -0.06, -0.015), at(1.15, 0.06, -0.015), at(0.08, 0.07, -0.015),
                              at(0.08, -0.07, 0.015), at(1.15, -0.06, 0.015), at(1.15, 0.06, 0.015), at(0.08, 0.07, 0.015)],
             BLACK(), 0.0)
    export(p, "heli_tail_rotor")

def rpg():
    # Origin at the grip: the tube runs back 0.38 m and forward 0.62 m (the muzzle), its bore 0.06 m over the grip. The loaded
    # rocket is the game's (drawn in the muzzle until it fires: Crumbling.DrawRocket).
    p = []
    cyl(p, "tube", (0, 0.38, 0.06), (0, -0.62, 0.06), 0.042, 0.042, TUBE())
    cyl(p, "flare", (0, 0.38, 0.06), (0, 0.5, 0.06), 0.045, 0.07, TUBE())
    cyl(p, "heat_shield", (0, 0.05, 0.06), (0, -0.25, 0.06), 0.052, 0.052, WOOD())
    cyl(p, "grip", (0, 0, 0.04), (0, 0.03, -0.12), 0.022, 0.02, WOOD(), 8)
    cyl(p, "grip2", (0, -0.16, 0.04), (0, -0.14, -0.1), 0.02, 0.018, BLACK(), 8)
    box(p, "sight", -0.015, 0.015, -0.12, -0.02, 0.1, 0.16, BLACK(), 0.005)
    export(p, "rpg")

try:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body(); rotor(); tail_rotor(); rpg()
    log("DONE")
except Exception:
    traceback.print_exc()
    log("FAILED")
    sys.exit(1)
