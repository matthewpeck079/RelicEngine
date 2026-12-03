# The Roblox port's rock props, built from code (nothing downloaded), for the PropBuilder kits the Prologue places:
#   rbx_boulder_a      BoulderA, "mossy boulder, ~16 x 5 x 12" studs: one broad, low, chipped slab of slate
#   rbx_rock_cluster   RockCluster, "a knot of mossy, weathered rocks, ~4.5 x 1.8 x 4": four rocks huddled together
# Each is built at its kit's own proportions (metres at 0.36 m/stud), so the level's box only scales it evenly.
# Low-poly and flat-shaded, painted with vertex colours: the kits' stone and moss colours (PropKit.lua), sand-dusted
# at the foot for the desert. Run:
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art/build_port_rocks.py
import bpy, bmesh, math, os, random, sys, traceback
from mathutils import Vector, noise

ART = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
S = 0.36


def log(*a):
    print("[relic]", *a); sys.stdout.flush()


def lin(r, g, b): return tuple((c / 255.0) ** 2.2 for c in (r, g, b))      # sRGB -> linear vertex colours
def lerpc(a, b, t): return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def shade(c, f): return tuple(max(0.0, min(1.0, x * f)) for x in c)
def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0))); return t * t * (3 - 2 * t)


STONE = {"BoulderA": lin(104, 104, 96), "RockCluster": lin(108, 106, 96)}
STONE_DARK = lin(72, 70, 64)
MOSS = lin(70, 102, 42)
SAND = lin(196, 170, 124)


def random_dir(rng):
    while True:
        v = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
        if 0.05 < v.length <= 1: return v.normalized()


def lump(seed, half, subdiv=2, cuts=9):
    """A chipped rock: an icosphere roughened by noise, sliced flat by a few planes, flat bottom. half = (x, y, z) m."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    rng = random.Random(seed)
    off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
    planes = [(random_dir(rng), rng.uniform(0.6, 0.85)) for _ in range(cuts)]
    for v in bm.verts:
        p = v.co.copy()
        q = p * (1.0 + 0.22 * noise.fractal(p * 1.3 + off, 1.0, 2.0, 3))
        for n, o in planes:
            over = q.dot(n) - o
            if over > 0: q -= n * over * 0.92
        q.z = max(q.z, -0.3)                              # the broad flat underside it sits on (no undercut to float on)
        v.co = Vector((q.x * half[0], q.y * half[1], q.z * half[2]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    return bm


def paint_and_build(name, kit, lumps, size):
    """Join the lumps, stand them on z = 0 inside `size` (x, y, z m), paint per face, export."""
    verts, faces, cols = [], [], []
    for bm in lumps:
        bm.normal_update()
        base = len(verts)
        for v in bm.verts: verts.append(v.co.copy())
        for f in bm.faces: faces.append([base + v.index for v in f.verts])
        bm.free()
    lo = Vector((min(p.x for p in verts), min(p.y for p in verts), min(p.z for p in verts)))
    hi = Vector((max(p.x for p in verts), max(p.y for p in verts), max(p.z for p in verts)))
    mid = (lo + hi) * 0.5
    k = [size[i] / (hi[i] - lo[i]) for i in range(3)]
    verts = [Vector(((p.x - mid.x) * k[0], (p.y - mid.y) * k[1], (p.z - lo.z) * k[2])) for p in verts]

    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in verts], [], faces)
    me.validate(); me.update()
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me); bm.free(); me.update()

    # One colour per face corner (flat, low-poly): stone with darker grain, moss on the up-facing tops, sand at the foot.
    rng = random.Random(len(name))
    attr = me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='CORNER')
    height = size[2]
    for poly in me.polygons:
        c0 = poly.center; n = poly.normal
        grain = noise.noise(c0 * 2.1 + Vector((3.0, 1.0, 7.0))) * 0.5 + 0.5
        c = lerpc(STONE[kit], STONE_DARK, 0.55 * grain)
        c = shade(c, 0.9 + 0.2 * rng.random())                            # facet to facet, a little
        mossy = smooth(0.75, 1.0, n.z + 0.45 * noise.noise(c0 * 1.6))         # desert: moss only in patches on the tops
        c = lerpc(c, MOSS, 0.45 * mossy)
        c = lerpc(c, SAND, 0.75 * (1.0 - smooth(0.0, 0.3, c0.z / height)))   # drifted sand round the base
        for li in poly.loop_indices: attr.data[li].color = (c[0], c[1], c[2], 1.0)
    me.color_attributes.active_color = attr
    for p in me.polygons: p.use_smooth = False

    m = bpy.data.materials.get("VertexColor") or bpy.data.materials.new("VertexColor")
    nt = m.node_tree
    if nt is not None and not any(nd.type == 'VERTEX_COLOR' for nd in nt.nodes):
        bsdf = next(nd for nd in nt.nodes if nd.type == 'BSDF_PRINCIPLED')
        vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
        nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
    me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True,
                              export_vertex_color='ACTIVE')
    log("exported", path, len(me.polygons), "faces", [round(v, 2) for v in size])


try:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    # Blender: x width, y depth, z up. The kits' sizes are W x H x D studs; Relic's x/z become Blender x/-y.
    paint_and_build("rbx_boulder_a", "BoulderA", [lump(11, (1.0, 0.75, 0.4), subdiv=3, cuts=12)],
                    (16 * S, 12 * S, 5 * S))
    cluster = []
    for seed, (cx, cy), h, r in ((21, (0.0, 0.0), 1.0, 0.95), (22, (1.05, 0.45), 0.62, 0.6),
                                 (23, (-0.85, 0.75), 0.5, 0.5), (24, (0.55, -0.95), 0.38, 0.42)):
        bm = lump(seed, (r, r * 0.85, h * 0.55), subdiv=2, cuts=7)
        for v in bm.verts: v.co += Vector((cx, cy, 0.0))
        cluster.append(bm)
    paint_and_build("rbx_rock_cluster", "RockCluster", cluster, (4.5 * S, 4 * S, 1.8 * S))
    log("DONE")
except Exception:
    traceback.print_exc()
    log("FAILED")
