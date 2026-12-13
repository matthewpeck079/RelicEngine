"""The rubble's pool of pieces (Game/Rubble.cs draws them): one .glb per kind, each holding several variants as separate
meshes, all generated here from seeds, no downloads.

  rubble_chunk     jagged broken concrete or stone: a lumpy convex hull, subdivided and pushed in and out
  rubble_flake     thin broken plaster, a jagged plate
  rubble_brick     a brick with chipped corners and edges
  rubble_splinter  splintered wood, long and tapering to ragged points
  rubble_rebar     a bent steel bar
  rubble_heap      a dust heap: a low lumpy mound with chunks lying in and on it

Every variant is centred on its own middle with its longest side 1 m, so the game
scales it to the box or bit it stands for. Vertex colours are near-white shading (the game tints them by the box's own
colour); vertex alpha carries the bump material (Game/Bumps.cs: 255 - id; 1 brick, 2 plaster, 3 concrete, 4 wood,
7 metal), so the pieces get the same normal maps and wear as the city.

Run: blender -b --factory-startup --python Art/build_rubble.py
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', 'Content', 'Models')
BRICK, PLASTER, CONCRETE, WOOD, METAL = 1, 2, 3, 4, 7


def log(*a):
    print('[rubble]', *a); sys.stdout.flush()


def clear():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes): bpy.data.meshes.remove(m)


def hull(bm, pts):
    vs = [bm.verts.new(p) for p in pts]
    res = bmesh.ops.convex_hull(bm, input=vs)
    junk = list({g for g in res['geom_interior'] + res['geom_unused'] if isinstance(g, bmesh.types.BMVert) and g.is_valid})
    if junk: bmesh.ops.delete(bm, geom=junk, context='VERTS')


def jag(bm, rng, amount, cuts=1):
    """Breaks a smooth hull up: every edge split, the new points pushed in or out along the surface's normal."""
    old = set(bm.verts)
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=cuts, use_grid_fill=True)
    bm.normal_update()
    for v in bm.verts:
        if v not in old: v.co += v.normal * rng.uniform(-amount, amount * 0.4)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))


def fracture(bm, rng, cuts):
    """Broken faces: the lump sliced flat by a few random planes (what a break leaves), each hole closed."""
    for _ in range(cuts):
        n = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
        far = max(v.co.dot(n) for v in bm.verts)
        res = bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=n * far * rng.uniform(0.45, 0.8),
                                     plane_no=n, clear_outer=True)
        edges = [e for e in res['geom_cut'] if isinstance(e, bmesh.types.BMEdge) and e.is_valid]
        if edges:
            try: bmesh.ops.edgeloop_fill(bm, edges=edges)
            except RuntimeError: bmesh.ops.holes_fill(bm, edges=list(bm.edges), sides=0)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))


def lump(rng, radii, n=18, rough=0.35):
    pts = []
    for _ in range(n):
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
        r = rng.uniform(1.0 - rough, 1.0)
        pts.append(Vector((d.x * radii[0], d.y * radii[1], d.z * radii[2])) * r)
    return pts


def normalise(bm):
    """Longest side 1 m, centred on its middle (the game fits each variant's own box)."""
    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)])
    hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)])
    s = 1.0 / max(hi - lo)
    mid = (lo + hi) / 2
    for v in bm.verts:
        v.co = (v.co - mid) * s


def paint(bm, rng, mat, base=(0.86, 1.0), dark_low=0.0):
    """Per face: a shade near white (broken faces never quite alike), darker low down for a heap; alpha = material."""
    lay = bm.loops.layers.color.new('Col')
    zs = [v.co.z for v in bm.verts]
    z0, z1 = min(zs), max(zs)
    a = (255 - mat) / 255.0
    for f in bm.faces:
        k = rng.uniform(*base)
        for l in f.loops:
            h = (l.vert.co.z - z0) / max(z1 - z0, 1e-6)
            s = k * (1.0 - dark_low * (1.0 - h) ** 2)
            l[lay] = (s, s, s, a)


def to_object(bm, name):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def chunk(rng):
    bm = bmesh.new()
    hull(bm, lump(rng, (1.0, rng.uniform(0.55, 0.9), rng.uniform(0.45, 0.85)), n=rng.randint(16, 26), rough=0.3))
    fracture(bm, rng, rng.randint(2, 4))
    normalise(bm)
    return bm


def flake(rng):
    bm = bmesh.new()
    hull(bm, lump(rng, (1.0, rng.uniform(0.6, 1.0), rng.uniform(0.08, 0.14)), n=rng.randint(12, 18), rough=0.35))
    fracture(bm, rng, 2)
    normalise(bm)
    return bm


def brick(rng):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * 1.0, v.co.y * 0.48, v.co.z * 0.3))
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.025, segments=1, affect='EDGES')
    # chipped: a corner or two knocked off, the edges nicked
    for _ in range(rng.randint(1, 3)):
        c = Vector((rng.choice((-0.5, 0.5)), rng.choice((-0.24, 0.24)), rng.choice((-0.15, 0.15))))
        n = (c + Vector((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1)))).normalized()
        cut = c - n * rng.uniform(0.06, 0.14)
        res = bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=cut, plane_no=n, clear_outer=True)
        edges = [e for e in res['geom_cut'] if isinstance(e, bmesh.types.BMEdge)]
        if edges: bmesh.ops.edgeloop_fill(bm, edges=edges)
    for v in bm.verts: v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * 0.008
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    normalise(bm)
    return bm


def splinter(rng):
    bm = bmesh.new()
    pts = []
    for i in range(22):
        x = rng.uniform(-1.0, 1.0)
        r = (0.03 + 0.13 * (1 - x * x) ** 0.7) * rng.uniform(0.6, 1.2)
        a = rng.uniform(0, math.tau)
        pts.append(Vector((x, math.cos(a) * r, math.sin(a) * r * 0.6)))
    pts += [Vector((1.0 + rng.uniform(0, 0.15), rng.uniform(-0.03, 0.03), 0.0)), Vector((-1.0 - rng.uniform(0, 0.2), rng.uniform(-0.04, 0.04), 0.0))]
    hull(bm, pts)
    jag(bm, rng, 0.03)
    normalise(bm)
    return bm


def rebar(rng):
    """A steel bar 12 mm across (in a 1 m length) bent once or twice, with ribs where it's been rolled."""
    bm = bmesh.new()
    path, d, p = [], Vector((1, 0, 0)), Vector((0, 0, 0))
    bends = sorted(rng.uniform(0.25, 0.85) for _ in range(rng.randint(1, 2)))
    steps = 24
    for i in range(steps + 1):
        t = i / steps
        path.append(p.copy())
        for b in bends:
            if abs(t - b) < 0.5 / steps:
                d = (Matrix.Rotation(math.radians(rng.uniform(25, 75)) * rng.choice((-1, 1)), 3, rng.choice('YZ')) @ d).normalized()
        p = p + d / steps
    R, sides = 0.012, 6
    rings = []
    for i, c in enumerate(path):
        t = (path[min(i + 1, steps)] - path[max(i - 1, 0)]).normalized()
        u = t.cross(Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((0, 1, 0))).normalized()
        w = t.cross(u)
        r = R * (1.15 if i % 2 else 1.0)
        rings.append([bm.verts.new(c + (u * math.cos(k * math.tau / sides) + w * math.sin(k * math.tau / sides)) * r) for k in range(sides)])
    for a, b in zip(rings, rings[1:]):
        for k in range(sides):
            bm.faces.new((a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    normalise(bm)
    return bm


def heap(rng):
    """A low lumpy mound of dust and grit (a squashed, noise-pushed dome) with chunks lying in and on it."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=7, radius=1.0)
    off = Vector((rng.uniform(0, 50), rng.uniform(0, 50), rng.uniform(0, 50)))
    for v in bm.verts:
        z = max(v.co.z, 0.0)
        v.co.z = z * rng.uniform(0.38, 0.42)
        v.co *= 1.0 + 0.35 * noise.noise(v.co * 2.0 + off) + 0.1 * noise.noise(v.co * 6.0 + off)
        v.co.z = max(v.co.z, 0.0)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=0.002)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    dust = bm.loops.layers.color.new('Col')   # painted now: the chunks get their own shades below
    a_c = (255 - CONCRETE) / 255.0
    for f in bm.faces:
        k = rng.uniform(0.9, 1.0)
        for l in f.loops:
            h = min(1.0, l.vert.co.z / 0.4)
            s = k * (0.72 + 0.28 * h)
            l[dust] = (s, s, s, a_c)
    for i in range(rng.randint(26, 36)):
        a, r = rng.uniform(0, math.tau), rng.uniform(0, 1.0) ** 0.7
        x, y = math.cos(a) * r, math.sin(a) * r
        top = 0.4 * max(0.0, 1 - r * r) ** 0.6
        s = rng.uniform(0.1, 0.3) * (1.2 - r * 0.5)
        c = bmesh.new()
        hull(c, lump(rng, (1.0, rng.uniform(0.5, 0.9), rng.uniform(0.35, 0.7)), n=rng.randint(10, 14), rough=0.3))
        fracture(c, rng, 2)
        m = Matrix.Translation((x, y, top)) @ Matrix.Rotation(rng.uniform(0, math.tau), 4, 'Z') @ \
            Matrix.Rotation(rng.uniform(-0.6, 0.6), 4, 'X') @ Matrix.Scale(s, 4)
        bmesh.ops.transform(c, matrix=m, verts=list(c.verts))
        bmesh.ops.triangulate(c, faces=list(c.faces))
        lay = c.loops.layers.color.new('Col')
        mat = BRICK if rng.random() < 0.18 else CONCRETE
        shade = rng.uniform(0.7, 1.0)
        for f in c.faces:
            k = shade * rng.uniform(0.85, 1.0)
            for l in f.loops: l[lay] = (k, k, k, (255 - mat) / 255.0)
        me = bpy.data.meshes.new('tmp'); c.to_mesh(me); c.free()
        bm.from_mesh(me); bpy.data.meshes.remove(me)
    normalise(bm)
    return bm


KINDS = {   # name: (maker, variants, material, base shade, darker low down)
    'chunk': (chunk, 8, CONCRETE, (0.8, 1.0), 0.15),
    'flake': (flake, 5, PLASTER, (0.88, 1.0), 0.0),
    'brick': (brick, 4, BRICK, (0.85, 1.0), 0.0),
    'splinter': (splinter, 4, WOOD, (0.8, 1.0), 0.0),
    'rebar': (rebar, 5, METAL, (0.85, 1.0), 0.0),
    'heap': (heap, 6, CONCRETE, None, 0.0),
}


def build():
    os.makedirs(OUT, exist_ok=True)
    for kind, (make, count, mat, shade, low) in KINDS.items():
        clear()
        rng = random.Random(sum(map(ord, kind)) * 7919)
        objs = []
        for i in range(count):
            bm = make(rng)
            if shade is not None: paint(bm, rng, mat, shade, low)
            objs.append(to_object(bm, f'{kind}_{i}'))
        m = bpy.data.materials.new('rubble'); nt = m.node_tree
        bsdf = next(nd for nd in nt.nodes if nd.type == 'BSDF_PRINCIPLED')
        vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = 'Col'
        nt.links.new(vc.outputs['Color'], bsdf.inputs['Base Color'])
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs:
            o.data.materials.append(m)
            o.data.color_attributes.active_color = o.data.color_attributes['Col']
            o.select_set(True)
        path = os.path.join(OUT, f'rubble_{kind}.glb')
        bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True,
                                  export_vertex_color='ACTIVE')
        tris = sum(len(o.data.polygons) for o in objs)
        log(f'{kind}: {count} variants, {tris} triangles ({tris // count} each) -> {path}')
    log('DONE')


build()
