# A city kit, built from code (Blender, nothing downloaded): a Tehran street of the 1970s-80s and the buildings that
# line it, made of real shapes, in flat colours per material (no textures). Every piece tiles: lay street segments
# end to end and stand buildings wall to wall along them to build a city.
#
#   city_street          30 m of street: two-lane asphalt with a dashed centre line, kerbs, the jub (open water
#                        channel) each side with slab crossings, sidewalks with plane trees in pits and street lamps.
#                        16 m wide; the building line is at x = +-8. Its ends match, so segments tile.
#   city_block_parking   eight storeys over an open parking floor on columns, travertine front, balconies, a shell hit
#                        in its top corner and rubble under it (the Prologue's building).
#   city_block_shops     nine storeys over a row of shops: roller shutters (some up), blank signboards, balconies.
#                        Its fifth storey is a furnished flat you can walk round, out to its balcony, with a stairwell
#                        down to the first storey, where rubble blocks the last flight to the ground floor.
#   city_block_flat      the one you start in: a big ten-storey corner block, 20 x 20 m, two flats a floor off a
#                        corridor with a lift; its fifth storey's south flat is real rooms with real furniture.
#   city_block_shops_b   eleven storeys over shops, no balconies, brick front with stone bands, shell-hit corner.
#   city_block_tower     a narrow twelve-storey block over shops, pale stone front, balconies.
#   city_block_ruin      eight storeys whose top front has come down: open floors, hanging slabs, a rubble heap.
#
# Each building's front faces Blender +y (Relic -z); a level turns it to face its street. Content/Models/city_kit.json
# lists every piece's size (Relic x, y up, z), where its front face is (`front`, Blender y from the middle) and its
# collision boxes (Blender metres from the middle of its footprint, z up from its base); Art/port_prologue_edits.py
# lays the Prologue's street out from it. Run:
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art/build_city.py
import bpy, bmesh, json, math, os, random, sys, traceback
from mathutils import Matrix, Vector

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Content", "Models"))


def lin(h): return tuple((int(h[i:i + 2], 16) / 255.0) ** 2.2 for i in (0, 2, 4))


STONE, BRICK, PLASTER, CONCRETE = lin('ddd0b6'), lin('a9725a'), lin('cfc6b4'), lin('9d978c')
BRICK_PALE, BRICK_DARK = lin('b98a68'), lin('8e5a44')
BROKEN, METAL, SHUTTER, TANK, COOLER, REBAR = lin('8a8276'), lin('3b3936'), lin('8e8c86'), lin('6f8597'), lin('c9c6bc'), lin('6a3c24')
ROOMCARD = lin('16181a')   # the card just inside a window the game turns into a fake room (material 10: ModelShading interiorRoom)
ASPHALT, LINE, KERB, PAVING, JUB = lin('4a4a4c'), lin('d8d4c8'), lin('c8c4b8'), lin('b9b1a2'), lin('7d776c')
BARK, LEAF, LEAF_B = lin('7a6a58'), lin('6b7d45'), lin('5c7040')
SIGNS = [lin(h) for h in ('3d6b4a', '3a5a7a', '8a3a32', 'c9a23a', '5a4a6a')]


def log(*a):
    print("[relic]", *a); sys.stdout.flush()


# ---------------------------------------------------------------- shapes
def link(me, name="piece"):
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    return o


def box(x0, x1, y0, y1, z0, z1):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    me = bpy.data.meshes.new("box"); bm.to_mesh(me); bm.free()
    return link(me)


def hull(points):
    """A convex solid through the given points."""
    bm = bmesh.new()
    for p in points: bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts)
    me = bpy.data.meshes.new("hull"); bm.to_mesh(me); bm.free()
    return link(me)


def lump(c, s, rng, n=18, squash=0.8):
    """A lumpy ball: random directions, the radius knocked about."""
    pts = []
    for _ in range(n):
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1) * squash)).normalized()
        pts.append(Vector(c) + d * s * rng.uniform(0.7, 1.0))
    return hull(pts)


def bar(p0, p1, r, sides=6):
    """A round bar (a prism of `sides`) from p0 to p1."""
    p0, p1 = Vector(p0), Vector(p1)
    d = (p1 - p0).normalized()
    a = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
    b = d.cross(a)
    ring = [a * math.cos(2 * math.pi * i / sides) * r + b * math.sin(2 * math.pi * i / sides) * r for i in range(sides)]
    return hull([p0 + o for o in ring] + [p1 + o for o in ring])


def revolve(profile, segs=32):
    """A solid of revolution about the z axis: profile = [(radius, z), ...] bottom to top, a last radius 0 closes it."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        if r < 1e-6: rings.append([bm.verts.new((0, 0, z))]); continue
        rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / segs), r * math.sin(2 * math.pi * i / segs), z)) for i in range(segs)])
    bm.faces.new(list(reversed(rings[0])))
    for a, b in zip(rings, rings[1:]):
        if len(b) == 1:
            for i in range(segs): bm.faces.new((a[i], a[(i + 1) % segs], b[0]))
        else:
            for i in range(segs): bm.faces.new((a[i], a[(i + 1) % segs], b[(i + 1) % segs], b[i]))
    if len(rings[-1]) > 1: bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("rev"); bm.to_mesh(me); bm.free()
    return link(me)


def place(o, loc, rot=(0, 0, 0)):
    o.location = loc; o.rotation_euler = rot
    bpy.context.view_layer.update()
    o.data.transform(o.matrix_world); o.matrix_world = o.matrix_world.Identity(4)
    return o


def cut(target, cutters):
    """target minus every cutter (exact boolean), cutters deleted."""
    if not cutters: return target
    col = bpy.data.collections.new("cutters"); bpy.context.scene.collection.children.link(col)
    for c in cutters:
        for uc in list(c.users_collection): uc.objects.unlink(c)
        col.objects.link(c)
    m = target.modifiers.new("cut", 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.operand_type = 'COLLECTION'
    m.collection = col; m.solver = 'EXACT'
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(target.evaluated_get(dg))
    target.modifiers.clear(); target.data = me
    for c in cutters: bpy.data.objects.remove(c, do_unlink=True)
    bpy.data.collections.remove(col)
    return target


def prism(poly, axis, lo, hi):
    """A solid: the outline poly swept from lo to hi along axis ('y': poly is (x, z) points; 'z': (x, y) points)."""
    bm = bmesh.new()
    def at(u, v, w): return (u, w, v) if axis == 'y' else (u, v, w)
    bot = [bm.verts.new(at(u, v, lo)) for u, v in poly]
    top = [bm.verts.new(at(u, v, hi)) for u, v in poly]
    bm.faces.new(bot); bm.faces.new(list(reversed(top)))
    for i in range(len(poly)):
        j = (i + 1) % len(poly)
        bm.faces.new((bot[i], bot[j], top[j], top[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("prism"); bm.to_mesh(me); bm.free()
    return link(me)


def jag_ring(points, rng, amp, step=0.4):
    """A closed outline through points, broken: a point every ~step along each side, pushed across it by up to amp."""
    out = []
    for i in range(len(points)):
        a, b = Vector(points[i]), Vector(points[(i + 1) % len(points)])
        d = b - a
        k = max(1, round(d.length / step))
        nrm = Vector((-d.y, d.x)).normalized()
        for s in range(k):
            p = a + d * ((s + (rng.uniform(-0.3, 0.3) if s else 0.0)) / k) + nrm * rng.uniform(-amp, amp)
            out.append((p.x, p.y))
    return out


def jag_oval(cu, cv, ru, rv, rng, amp, n=56):
    """A ragged oval: n points round it, each a little in or out (more in than out: bites), now and then a deep notch."""
    out = []
    for i in range(n):
        t = 2 * math.pi * (i + rng.uniform(-0.35, 0.35)) / n
        r = 1.0 + rng.uniform(-amp, amp * 0.5) - (rng.uniform(0.1, 0.25) if rng.random() < 0.15 else 0.0)
        out.append((cu + ru * r * math.cos(t), cv + rv * r * math.sin(t)))
    return out


def inside(poly, u, v):
    """Is (u, v) inside the outline poly (even-odd)."""
    hit = False
    for i in range(len(poly)):
        (u0, v0), (u1, v1) = poly[i], poly[i - 1]
        if (v0 > v) != (v1 > v) and u < u0 + (v - v0) * (u1 - u0) / (v1 - v0): hit = not hit
    return hit


def broken_solid(regs, voxel=0.3, amp=0.5, seed=7):
    """The boxes regs (x0, x1, y0, y1, z0, z1) as one closed solid, its every face broken up (voxel remesh, then pushed in and
    out by a cell noise: concrete breaks in facets, not planes). One cutter for both sides of a break, so they meet exactly."""
    objs = [box(*r) for r in regs]
    o = objs[0]
    if len(objs) > 1:
        col = bpy.data.collections.new("u"); bpy.context.scene.collection.children.link(col)
        for c in objs[1:]:
            for uc in list(c.users_collection): uc.objects.unlink(c)
            col.objects.link(c)
        m = o.modifiers.new("u", 'BOOLEAN'); m.operation = 'UNION'; m.operand_type = 'COLLECTION'; m.collection = col; m.solver = 'EXACT'
    r = o.modifiers.new("r", 'REMESH'); r.mode = 'VOXEL'; r.voxel_size = voxel
    tex = bpy.data.textures.new("crack", 'VORONOI'); tex.noise_scale = 0.9; tex.distance_metric = 'DISTANCE'
    tex.noise_intensity = 1.0
    d = o.modifiers.new("d", 'DISPLACE'); d.texture = tex; d.strength = amp; d.mid_level = 0.5; d.texture_coords = 'GLOBAL'
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear(); o.data = me
    if len(objs) > 1:
        for c in objs[1:]: bpy.data.objects.remove(c, do_unlink=True)
        bpy.data.collections.remove(col)
    bm = bmesh.new(); bm.from_mesh(me)
    bad = sum(1 for e in bm.edges if not e.is_manifold); bm.free()
    log("broken solid", len(me.polygons), "faces,", bad, "non-manifold edges")
    return o


def bvh_of(objs):
    """One BVH of objs' faces in world space (None if they have none)."""
    from mathutils.bvhtree import BVHTree
    vs, ps = [], []
    for o in objs:
        mw, n = o.matrix_world, len(vs)
        vs += [mw @ v.co for v in o.data.vertices]
        ps += [[n + i for i in p.vertices] for p in o.data.polygons]
    return BVHTree.FromPolygons(vs, ps) if ps else None


def islands_of(me):
    """me's loose parts: a list of vertex index lists."""
    parent = list(range(len(me.vertices)))
    def find(i):
        while parent[i] != i: parent[i] = parent[parent[i]]; i = parent[i]
        return i
    for e in me.edges:
        a, b = find(e.vertices[0]), find(e.vertices[1])
        if a != b: parent[a] = b
    out = {}
    for i in range(len(me.vertices)): out.setdefault(find(i), []).append(i)
    return list(out.values())


def take_verts(o, idx, copy_idx=()):
    """Removes vertices idx (and their faces) from o; returns those of them in copy_idx as an object of their own first
    (None if copy_idx is empty)."""
    sel, keep = set(idx), set(copy_idx)
    k = None
    if keep:
        me = o.data.copy()
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in keep], context='VERTS'); bm.to_mesh(me); bm.free()
        k = bpy.data.objects.new(o.name + '_bit', me); k.matrix_world = o.matrix_world.copy()
        bpy.context.scene.collection.objects.link(k)
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index in sel], context='VERTS'); bm.to_mesh(o.data); bm.free()
    return k


def bounds_touch(a, b, m=0.0):
    return all(a[0][i] <= b[1][i] + m and a[1][i] >= b[0][i] - m for i in range(3))


# Each colour's material, for the game's bump maps (Game/Bumps.cs): written into the vertex alpha as 255 - id.
# 1 brick, 2 plaster, 3 concrete, 4 wood, 5 tile, 6 fabric, 7 metal, 8 asphalt, 9 carpet; other colours stay flat.
_MAT_HEX = {1: 'a9725a b98a68 8e5a44', 2: 'ddd0b6 cfc6b4 e4ddd0 efe9de ece6da 8e957a',
            3: '9d978c 8a8276 c8c4b8 b9b1a2 7d776c d8d4c8 b4aea2 ddd4c2 8f897e 868076', 4: '8a6a4a 5a4232 4a3426 2e2016',
            5: 'd8ccb4 a49882 b9ad97', 6: '5d6b78 d8d2c4 7a2e2a 5e2220 3e4a3c a3a08a 8f8c78',
            7: '3b3936 8e8c86 6f8597 c9c6bc 6a3c24 8c9096 e6e6e2 b08a48', 8: '4a4a4c', 9: '6e4a44 9c8f7a', 10: '16181a'}
_MAT_OF = [(lin(h), i) for i, hs in _MAT_HEX.items() for h in hs.split()]


def mat_alpha(c):
    """The alpha that carries colour c's material: the nearest listed colour within a shade (colours can be varied a little)."""
    best, bid = 0.03, 0
    for k, i in _MAT_OF:
        d = max(abs(k[0] - c[0]), abs(k[1] - c[1]), abs(k[2] - c[2]))
        if d < best: best, bid = d, i
    return (255 - bid) / 255.0 if bid else 1.0


def paint_faces(o, rule):
    me = o.data
    attr = me.color_attributes.get("Col") or me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='CORNER')
    for p in me.polygons:
        c = rule(p.center, p.normal)
        a = mat_alpha(c)
        for li in p.loop_indices: attr.data[li].color = (*c, a)


def paint_blank(o, colour):
    """Faces a boolean made carry no colour yet (the cutters had none): give them `colour`."""
    attr = o.data.color_attributes["Col"]
    for p in o.data.polygons:
        if sum(attr.data[p.loop_indices[0]].color[:3]) < 1e-4:
            for li in p.loop_indices: attr.data[li].color = (*colour, mat_alpha(colour))


class Piece:
    """One kit model being built: its parts (object, colour or None if painted already) and its collision boxes."""

    def __init__(self, name, seed):
        self.name, self.rng = name, random.Random(seed)
        self.parts, self.boxes = [], []
        self.front = 0.0
        self.inside = None           # (x, y, floor z) to stand at in its open flat, and the way to face
        self.look = (0.0, 1.0)
        self.furniture = []          # real furniture: [model, x, y, z, face x, face y, solid] (big_flat)
        self.things = []             # level things: {'box': [x0, x1, y0, y1, z0, z1] or 'light': [x, y, z], ...fields} (big_flat)

    def add(self, o, colour=None):
        self.parts.append((o, colour)); return o

    def solid(self, x0, x1, y0, y1, z0, z1):
        self.boxes.append([x0, x1, y0, y1, z0, z1])

    def carve(self, *r):
        """Empties r (x0, x1, y0, y1, z0, z1) of collision: every box overlapping it is split round it."""
        out = []
        for b in self.boxes:
            if any(b[2 * i] >= r[2 * i + 1] or b[2 * i + 1] <= r[2 * i] for i in range(3)): out.append(b); continue
            b = list(b)
            for i in range(3):                 # slice off what lies outside r on each axis, then narrow to r's span
                lo, hi = 2 * i, 2 * i + 1
                if b[lo] < r[lo]: out.append(b[:hi] + [r[lo]] + b[hi + 1:]); b[lo] = r[lo]
                if b[hi] > r[hi]: out.append(b[:lo] + [r[hi]] + b[lo + 1:]); b[hi] = r[hi]
        self.boxes = out

    def split_out(self, cutters, suffix, thing, regs=(), whole=()):
        """What of the model lies in the cutters (closed solids, used up) comes out of it, cut along their surfaces, into a
        model of its own, '<name>_<suffix>', placed as a level thing (thing's fields). The model left has the same break in
        it, so before the thing goes nothing shows where it will. regs (boxes x0, x1, y0, y1, z0, z1): their collision,
        and every thing, light and piece of furniture standing in them, goes too (north_blast: the tower's corner)."""
        def over(lo, hi, r): return all(lo[i] < r[2 * i + 1] - 1e-4 and hi[i] > r[2 * i] + 1e-4 for i in range(3))
        def bnd(o):
            vs = [o.matrix_world @ v.co for v in o.data.vertices]
            return [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]
        def boolean(o, cutter, op):
            m = o.modifiers.new("b", 'BOOLEAN'); m.operation = op; m.object = cutter; m.solver = 'EXACT'
            dg = bpy.context.evaluated_depsgraph_get()
            me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
            o.modifiers.clear(); o.data = me
        pieces, regions = list(whole), []
        for cutter in cutters:
            clo, chi = bnd(cutter)
            reg = [clo[0], chi[0], clo[1], chi[1], clo[2], chi[2]]
            out = 0
            for o, _ in self.parts:   # (a part at a time: one mesh of overlapping parts breaks the exact solver)
                if not len(o.data.vertices) or not over(*bnd(o), reg): continue
                k = o.copy(); k.data = o.data.copy(); bpy.context.scene.collection.objects.link(k)
                boolean(k, cutter, 'INTERSECT')
                if not len(k.data.polygons): bpy.data.objects.remove(k, do_unlink=True); continue
                boolean(o, cutter, 'DIFFERENCE')
                for q in (k, o):
                    if 'Col' in q.data.color_attributes: paint_blank(q, CONCRETE)
                pieces.append(k); out += len(k.data.polygons)
            log(suffix, 'cutter', len(cutter.data.polygons), 'faces:', out, 'faces out')
            bpy.data.objects.remove(cutter, do_unlink=True)
            regions.append(reg)
        if regions and pieces:
            near = ([min(r[2 * i] for r in regions) - 1.5 for i in range(3)], [max(r[2 * i + 1] for r in regions) + 1.5 for i in range(3)])
            pieces += self.loose_after_cut(pieces, near, suffix)
            self.cut_out = getattr(self, 'cut_out', {}); self.cut_out[suffix] = (bvh_of(pieces), near)
        for r in regs: self.carve(*r)
        def gone(b): return any(over([b[0], b[2], b[4]], [b[1], b[3], b[5]], r) and b[5] > r[4] + 0.05 for r in regs)
        def blown(t): return str(t.get('group', '')).startswith('NorthFlatRocket.') and t['group'] != 'NorthFlatRocket.After'
        self.things = [t for t in self.things if not ('box' in t and gone(t['box']) and not blown(t))   # (the blast's own pieces go first)
                       and not ('light' in t and gone([t['light'][0]] * 2 + [t['light'][1]] * 2 + [t['light'][2]] * 2))]
        self.furniture = [fu for fu in self.furniture if not gone([fu[1], fu[1], fu[2], fu[2], fu[3], fu[3] + 0.5])]
        if not pieces: return
        bpy.ops.object.select_all(action='DESELECT')
        for o in pieces: o.select_set(True)
        bpy.context.view_layer.objects.active = pieces[0]
        bpy.ops.object.join()
        ob = bpy.context.active_object; ob.name = self.name + '_' + suffix
        me = ob.data
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        self.things.append(dict(box=[min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)], model=ob.name, **thing))
        for p in me.polygons: p.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))
        me.color_attributes.active_color = me.color_attributes["Col"]
        mt = bpy.data.materials.new("VertexColor"); nt = mt.node_tree
        bsdf = next(nd for nd in nt.nodes if nd.type == 'BSDF_PRINCIPLED')
        vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
        nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
        me.materials.clear(); me.materials.append(mt)
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, ob.name + ".glb"), export_format='GLB', use_selection=True,
                                  export_apply=True, export_yup=True, export_vertex_color='ACTIVE')
        log("exported", ob.name, len(me.polygons), "faces")
        bpy.data.objects.remove(ob, do_unlink=True)

    def loose_after_cut(self, pieces, near, suffix, reach=0.03, big=4.0):
        """After a cut: the bits of the model near it (an air conditioner, a lamp, a sign, a rail, a shelf) that no longer
        touch, through whatever they touch, anything big that stays. Those touching what was cut out go with it (returned,
        for pieces); the rest touch nothing at all and are dropped. (The user: "fix the floating stuff that's supposed to
        be on walls".)"""
        from mathutils.bvhtree import BVHTree
        units = []                                         # [part, vertex indices, bounds, bvh, sample points]
        for o, _ in self.parts:
            me = o.data
            if not len(me.vertices): continue
            wv = [o.matrix_world @ v.co for v in me.vertices]
            if not bounds_touch(([min(v[i] for v in wv) for i in range(3)], [max(v[i] for v in wv) for i in range(3)]), near): continue
            isl = islands_of(me)
            which = {}
            for n, idx in enumerate(isl):
                for i in idx: which[i] = n
            polys = [[] for _ in isl]
            for p in me.polygons: polys[which[p.vertices[0]]].append(list(p.vertices))
            for n, idx in enumerate(isl):
                if not polys[n]: continue
                pv = [wv[i] for i in idx]
                b = ([min(v[i] for v in pv) for i in range(3)], [max(v[i] for v in pv) for i in range(3)])
                remap = {i: j for j, i in enumerate(idx)}
                bvh = BVHTree.FromPolygons(pv, [[remap[i] for i in p] for p in polys[n]])
                units.append([o, idx, b, bvh, pv[::max(1, len(pv) // 60)]])
        def held(u):                                       # big, or reaching out of the neighbourhood: stays for sure
            lo, hi = u[2]
            return max(hi[i] - lo[i] for i in range(3)) >= big or any(lo[i] < near[0][i] or hi[i] > near[1][i] for i in range(3))
        def touching(u, w):
            if not bounds_touch(u[2], w[2], reach): return False
            return any(w[3].find_nearest(p, reach)[0] is not None for p in u[4]) or any(u[3].find_nearest(p, reach)[0] is not None for p in w[4])
        anchored = {i for i, u in enumerate(units) if held(u)}
        todo = list(anchored)
        small = [i for i in range(len(units)) if i not in anchored]
        while todo:                                        # spread from what stays through what touches it
            a = todo.pop()
            for i in small:
                if i not in anchored and touching(units[i], units[a]): anchored.add(i); todo.append(i)
        loose = [i for i in small if i not in anchored]
        gone = bvh_of(pieces)
        going, seen = set(), set()
        for i in loose:                                    # a loose cluster goes with the cut if any of it touches the cut
            if i in seen: continue
            cluster, todo = {i}, [i]
            while todo:
                a = todo.pop()
                for j in loose:
                    if j not in cluster and touching(units[j], units[a]): cluster.add(j); todo.append(j)
            seen |= cluster
            # (one touching nothing even of the cut was never held by it, a pane in its frame: it stays as it was)
            if gone and any(gone.find_nearest(p, reach)[0] is not None for j in cluster for p in units[j][4]): going |= cluster
        out, per_part = [], {}
        for i in going: per_part.setdefault(units[i][0], []).extend(units[i][1])
        for o, go in per_part.items(): out.append(take_verts(o, go, go))
        log(suffix, 'loose bits after the cut:', len(going), 'go with it,', len(loose) - len(going), 'were never held by it,', len(units), 'looked at')
        return out

    def drop_unheld(self, sizes, reach=0.06):
        """After the cuts: soot, cracks and chips (thin marks an event leaves) and furniture near them that would hang in the
        air, nothing behind them, are dropped; such furniture is thrown by the blast instead."""
        near = [self.cut_out[s][1] for s in self.cut_out]
        def in_near(b): return any(bounds_touch(([b[0], b[2], b[4]], [b[1], b[3], b[5]]), n) for n in near)
        stays = [o for o, _ in self.parts if len(o.data.vertices)]
        walls = []                                         # what stays of the level's own visible boxes (a party wall built as boxes)
        for t in self.things:
            b, g = t.get('box'), str(t.get('group', ''))
            if b and not t.get('hidden') and 'model' not in t and in_near(b) and min(b[1] - b[0], b[3] - b[2], b[5] - b[4]) > 0.05 \
                    and not (g.startswith('NorthFlatRocket.') or g.startswith('FlatBoom.')): walls.append(box(*b))
        main = bvh_of(stays + walls)
        for w in walls: bpy.data.objects.remove(w, do_unlink=True)
        def held(bvh, b, thin=False, reach=reach):
            if bvh is None: return False
            c = Vector(((b[0] + b[1]) / 2, (b[2] + b[3]) / 2, (b[4] + b[5]) / 2))
            if thin: return bvh.find_nearest(c, reach)[0] is not None
            pts = [c] + [Vector((b[0] if i == 0 else b[1] if i == 1 else c.x, b[2] if i == 2 else b[3] if i == 3 else c.y,
                                 b[4] if i == 4 else b[5] if i == 5 else c.z)) for i in range(6)]
            return any(bvh.find_nearest(p, reach)[0] is not None for p in pts)
        dropped = 0
        kept = []
        for t in self.things:
            b = t.get('box')
            after = b and str(t.get('group', '')).endswith('.After')
            mark = after and 'model' not in t and min(b[1] - b[0], b[3] - b[2], b[5] - b[4]) <= 0.05
            rebar = after and t.get('model') == 'rubble_rebar'      # (sticking out of a slab the plug took: in mid air)
            if (mark and in_near(b) and not held(main, b, thin=True)) or (rebar and in_near(b) and not held(main, b, reach=0.15)):
                dropped += 1; continue
            kept.append(t)
        self.things = kept
        thrown = 0
        def fbox(e):
            name, x, y, z, fx, fy, s = e
            w, h, d = sizes[name]
            hw, hd = (w / 2, d / 2) if fy else (d / 2, w / 2)
            return [x - hw, x + hw, y - hd, y + hd, z, z + h]
        # (only the north flat's side of the party wall: nothing of yours is cut; a bowl on a table is held by the table)
        maybe = [e for e in self.furniture if e[1] > 0.06 and in_near(fbox(e)) and not e[0].startswith('furn_war_')]   # (war marks: placed after, war_zone)
        firm = [e for e in maybe if held(main, fbox(e), reach=0.12)]
        grew = True
        while grew:
            grew = False
            for e in maybe:
                if e not in firm and any(bounds_touch(([fbox(e)[0], fbox(e)[2], fbox(e)[4]], [fbox(e)[1], fbox(e)[3], fbox(e)[5]]),
                                                      ([fbox(q)[0], fbox(q)[2], fbox(q)[4]], [fbox(q)[1], fbox(q)[3], fbox(q)[5]]), 0.02) for q in firm):
                    firm.append(e); grew = True
        for e in maybe:
            if e in firm: continue
            name, x, y, z, fx, fy, s = e
            b = fbox(e)
            self.furniture.remove(e)                       # held by nothing that stays: thrown by the blast (seen till then)
            turn = {(1, 0): 0, (0, 1): 1, (-1, 0): 2, (0, -1): 3}[(round(fx), round(fy))]
            self.things.append(dict(box=b, color='#5A4232', group='NorthFlatRocket.Hurl', solid=False, model=name, turn=turn))
            thrown += 1
        log('nothing left hanging:', dropped, 'marks dropped,', thrown, 'pieces of furniture thrown')

    def finish(self, kit):
        for o, colour in self.parts:
            if colour is not None: paint_faces(o, lambda c, n, col=colour: col)
        self.parts = [(o, None) for o, _ in self.parts]
        if getattr(self, 'chunk', None):
            vs = [o.matrix_world @ v.co for o, _ in self.parts for v in o.data.vertices]
            lo, hi = [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]
            # what the blast takes, first (it goes before the corner does), then the corner over it
            for o, colour in self.plug_whole:
                if colour is not None: paint_faces(o, lambda c, n, col=colour: col)
            self.split_out([make() for make in self.plugs], 'plug', self.plug_thing, whole=[o for o, _ in self.plug_whole])
            self.split_out([broken_solid(self.chunk, amp=0.9)], 'chunk', self.chunk_thing, self.chunk)
            self.things += getattr(self, 'late_things', [])
            self.drop_unheld(json.load(open(FURNITURE)))
            # (two 1 mm specks at the old corners, under the ground: the model keeps its bounds, so the level's fit of it,
            # and so everywhere it stands, doesn't move when the corner comes out of it)
            for p in (lo, tuple(hi)):                    # (the top one up where the roof was: 1 mm, never seen)
                me = bpy.data.meshes.new('speck'); me.from_pydata([p, (p[0], p[1], p[2] + 0.001 * (1 if p is lo else -1)),(p[0], p[1] + 0.001 * (1 if p is lo else -1), p[2])], [], [(0, 1, 2)])
                sp = bpy.data.objects.new('speck', me); bpy.context.scene.collection.objects.link(sp)
                paint_faces(sp, lambda c, n: CONCRETE); self.parts.append((sp, None))
        bpy.ops.object.select_all(action='DESELECT')
        for o, _ in self.parts: o.select_set(True)
        bpy.context.view_layer.objects.active = self.parts[0][0]
        bpy.ops.object.join()
        ob = bpy.context.active_object; ob.name = self.name
        me = ob.data
        # Stand it on z = 0, centred on its footprint: the level fits the model's bounds to its box.
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        cx, cy, z0 = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs)
        me.transform(__import__('mathutils').Matrix.Translation((-cx, -cy, -z0)))
        for b in self.boxes:
            b[0] -= cx; b[1] -= cx; b[2] -= cy; b[3] -= cy; b[4] -= z0; b[5] -= z0
        for p in me.polygons: p.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))
        me.color_attributes.active_color = me.color_attributes["Col"]
        m = bpy.data.materials.new("VertexColor"); nt = m.node_tree
        bsdf = next(nd for nd in nt.nodes if nd.type == 'BSDF_PRINCIPLED')
        vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
        nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
        me.materials.clear(); me.materials.append(m)
        size = (max(xs) - min(xs), max(zs) - min(zs), max(ys) - min(ys))
        # raylib reads 16-bit indices: a mesh over 65535 vertices draws as garbage (the start block passed it with its
        # shop), so it goes out as several meshes of at most 12000 faces (about 40000 vertices) in the one model.
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
        bpy.context.tool_settings.mesh_select_mode = (False, False, True)   # (faces: picking a face's vertices pulls in its neighbours)
        while len(ob.data.polygons) > 12000:
            n = len(ob.data.polygons)
            for p in ob.data.polygons: p.select = p.index >= n - 12000
            bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
        pieces = list(bpy.context.selected_objects)
        path = os.path.join(OUT, self.name + ".glb")
        bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True,
                                  export_vertex_color='ACTIVE')
        kit[self.name] = dict(size=[round(v, 3) for v in size], front=round(self.front - cy, 3),
                              boxes=[[round(v, 3) for v in b] for b in self.boxes])
        if self.inside:
            kit[self.name]['inside'] = [round(self.inside[0] - cx, 3), round(self.inside[1] - cy, 3), round(self.inside[2] - z0, 3)]
            kit[self.name]['look'] = list(self.look)
        if self.furniture:
            kit[self.name]['furniture'] = [[n, round(x - cx, 3), round(y - cy, 3), round(z - z0, 3), fx, fy, s] for n, x, y, z, fx, fy, s in self.furniture]
        if self.things:
            def moved(t):
                t = dict(t)
                if 'box' in t: t['box'] = [round(v - o, 3) for v, o in zip(t['box'], (cx, cx, cy, cy, z0, z0))]
                if 'light' in t: t['light'] = [round(v - o, 3) for v, o in zip(t['light'], (cx, cy, z0))]
                return t
            kit[self.name]['things'] = [moved(t) for t in self.things]
        log("exported", path, sum(len(o.data.polygons) for o in pieces), "faces in", len(pieces), "meshes, size", [round(v, 3) for v in size], len(self.boxes), "boxes")
        for o in pieces: bpy.data.objects.remove(o, do_unlink=True)


# ---------------------------------------------------------------- buildings
ONLY = os.environ.get('RELIC_ONLY') or None   # build just this piece (the rest of city_kit.json kept)


def building(kit, name, width, depth, floors, ground='shops', front=STONE, sides=BRICK, balconies=True, bays=3,
             damage=None, seed=1, storey=3.6, open_floor=None, real=False, balcony_bays=None, open_bay=None,
             partition=None):
    """A tall Tehran apartment block. width along the street (x), depth back from it (y); its front faces +y.
    ground: 'parking' (open, on columns, lobby at the back) or 'shops' (a row of shuttered shops).
    damage: None, 'corner' (a shell hit in the top front corner) or 'collapse' (the top front come down).
    open_floor: a storey (0 = the first over the ground floor) furnished as a flat you can walk round, out to its
    balcony: its walls, rooms and furniture collide; the kit records where to stand in it ('inside', 'look').
    real: that flat is the start flat (big_flat): a building corridor and lift, two flats a floor, real furniture.
    balcony_bays: which bays have balconies (default the middle one); open_bay: the open flat's balcony bay.
    partition: where the stairwell's front stands, from the back wall (0) to the front (1)."""
    if ONLY and name != ONLY: return
    pc = Piece(name, seed)
    rng = pc.rng
    X0, X1 = -width / 2 + 0.15, width / 2 - 0.15            # the walls (the cornice reaches the full width)
    Y1 = depth / 2 - (1.15 if balconies else 0.15)          # the front wall; balconies reach the full depth
    Y0 = -depth / 2 + 0.15
    pc.front = Y1
    WALL = 0.3
    G = 3.0 if ground == 'parking' else 3.6
    up = floors                                             # storeys over the ground floor
    ROOF = G + storey * up
    def fz(k): return G + storey * k                        # floor k's slab bottom over the ground floor
    sk = storey / 3.6                                       # openings grow with taller storeys
    bay_w = (X1 - X0) / bays
    centres = [X0 + bay_w * (i + 0.5) for i in range(bays)]
    mid = bays // 2 if (balconies and bays % 2 == 1) else None
    partition = PARTITION if partition is None else partition
    balc = sorted(balcony_bays) if balcony_bays is not None else ([mid] if mid is not None else [])
    open_bay = mid if open_bay is None else open_bay

    # The shell: walls round the upper floors (and the ground floor, unless it's parking), its openings cut.
    z_base = G if ground == 'parking' else 0.0
    shell = box(X0, X1, Y0, Y1, z_base, ROOF)
    cuts = [box(X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL, z_base + (0.3 if ground == 'parking' else 0.0), ROOF - 0.25)]
    windows = []
    # The real start block's first storey, north half: the flat you fall into is yours again, the right way round (big_flat
    # moves it across the party wall, not mirrored), so its window and balcony door sit where yours do, moved across.
    ndx = north_dx(X0, WALL) if real and open_floor is not None and open_bay is not None else None
    for k in range(up):
        f = fz(k) + 0.3
        if ndx is not None and k == 1:
            x, w = centres[0] + ndx, min(1.6, bay_w - 1.0)                                                  # its window
            cuts.append(box(x - w / 2, x + w / 2, Y1 - 0.5, Y1 + 0.5, f + 0.9 * sk, f + 2.4 * sk)); windows.append((x, f + 0.9 * sk, w, 1.5 * sk))
            x = centres[open_bay] + ndx                                                                       # its balcony door
            cuts.append(box(x - 1.3, x + 1.3, Y1 - 0.5, Y1 + 0.5, f, f + 2.4 * sk))
        for i, x in enumerate(centres):
            if ndx is not None and k == 1 and x > 0:
                pass                                   # (the front's north half on this storey: above)
            elif i in balc:
                cuts.append(box(x - 1.3, x + 1.3, Y1 - 0.5, Y1 + 0.5, f, f + 2.4 * sk))                 # balcony doors
            else:
                w = min(1.6, bay_w - 1.0)
                cuts.append(box(x - w / 2, x + w / 2, Y1 - 0.5, Y1 + 0.5, f + 0.9 * sk, f + 2.4 * sk)); windows.append((x, f + 0.9 * sk, w, 1.5 * sk))
            cuts.append(box(x - 0.7, x + 0.7, Y0 - 0.5, Y0 + 0.5, f + 0.9 * sk, f + 2.3 * sk))
        for sx in (-1, 1):
            if rng.random() < 0.6: cuts.append(box(sx * X1 - 0.5, sx * X1 + 0.5, -1.0, 0.0, f + 1.2 * sk, f + 2.2 * sk))
    shops = []
    if ground == 'shops':
        n = max(2, round((X1 - X0) / 4.2))
        sw = (X1 - X0) / n
        for i in range(n):
            x = X0 + sw * (i + 0.5)
            if i == n - 1 and n > 2:          # the block's own entrance in the last bay: a door, not a shop
                cuts.append(box(x - 0.6, x + 0.6, Y1 - 0.5, Y1 + 0.5, 0.0, 2.4)); continue
            cuts.append(box(x - sw / 2 + 0.35, x + sw / 2 - 0.35, Y1 - 0.5, Y1 + 0.5, 0.0, 2.9)); shops.append((x, sw - 0.7))
    cut(shell, cuts)
    parts = [shell]
    hole = stair_hole(X0, X1, Y0, Y1, WALL, partition) if open_floor is not None else None
    for k in range(1, up + (0 if ground == 'parking' else 1)):
        z = fz(k)
        if z >= ROOF - 0.5: continue
        if hole and k <= open_floor:   # the stairwell from the open flat down through the floors below it
            hx0, hx1, hy0, hy1 = hole
            for x0, x1, y0, y1 in ((X0 + WALL, hx0, Y0 + WALL, Y1 - WALL), (hx1, X1 - WALL, Y0 + WALL, Y1 - WALL),
                                   (hx0, hx1, hy1, Y1 - WALL)):
                parts.append(box(x0, x1, y0, y1, z, z + 0.3))
                if real and k >= 2 and x0 < NORTH_HOLE[1] and x1 > NORTH_HOLE[0]:   # the rocket's way down (big_flat)
                    # broken out raggedly (the flat's own floor, storey 4, whole till it goes: north_blast's plug)
                    ring = jag_ring([(NORTH_HOLE[0], NORTH_HOLE[2]), (NORTH_HOLE[1], NORTH_HOLE[2]), (NORTH_HOLE[1], NORTH_HOLE[3]), (NORTH_HOLE[0], NORTH_HOLE[3])], random.Random(40 + k), 0.2)
                    if k == 4: pc.floor_ring = ring
                    else: cut(parts[-1], [prism(ring, 'z', z - 0.1, z + 0.4)])
        else:
            parts.append(box(X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL, z, z + 0.3))
    if ground != 'parking':
        parts.append(box(X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL, G, G + 0.3))                  # over the ground floor
        if real and hole: cut(parts[-1], [box(*hole, G - 0.1, G + 0.4)])                        # (the stairs on down to the store)
    # The stepped cornice and the parapet.
    parts.append(box(X0 - 0.1, X1 + 0.1, Y0 - 0.1, Y1 + 0.1, ROOF, ROOF + 0.25))
    parts.append(box(-width / 2, width / 2, -depth / 2, Y1 + 0.15, ROOF + 0.25, ROOF + 0.45))
    for x0, x1, y0, y1 in ((-width / 2, width / 2, -depth / 2, -depth / 2 + 0.2), (-width / 2, width / 2, Y1 - 0.05, Y1 + 0.15),
                           (-width / 2, -width / 2 + 0.2, -depth / 2, Y1 + 0.15), (width / 2 - 0.2, width / 2, -depth / 2, Y1 + 0.15)):
        parts.append(box(x0, x1, y0, y1, ROOF + 0.45, ROOF + 1.3))
    parts.append(box(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, G, G + 0.3))                       # the band over the ground floor
    if front is BRICK or front is BRICK_PALE:                                                       # stone bands on a brick front
        for k in range(1, up):
            parts.append(box(X0 - 0.04, X1 + 0.04, Y1 - 0.02, Y1 + 0.05, fz(k) + 0.05, fz(k) + 0.22))

    def shell_paint(c, n):
        if n.y > 0.7 and c.y > Y1 - 0.06: return front
        if (abs(n.x) > 0.7 and abs(c.x) > X1 - 0.05) or (n.y < -0.7 and c.y < Y0 + 0.05): return sides
        if n.z < -0.7: return CONCRETE
        if n.z > 0.7 and c.z > ROOF - 0.01: return PLASTER
        return PLASTER
    for o in parts: paint_faces(o, shell_paint)
    if damage:   # (one mesh for the shell hit's boolean)
        bpy.ops.object.select_all(action='DESELECT')
        for o in parts: o.select_set(True)
        bpy.context.view_layer.objects.active = parts[0]
        bpy.ops.object.join()
        struct = bpy.context.active_object
        pc.add(struct)
    else:        # kept apart: joined, its walls, floors and cornice overlap, and the rocket's exact booleans (split_out)
        struct = parts[0]   # dropped whole walls from that, the tower's ends left open like a doll's house
        for o in parts: pc.add(o)
    pc.shell = struct   # (big_flat's rocket cuts its front open)

    # Window surrounds, sills, shutter boxes and shutters (some down).
    for x, z0, w, h in windows:
        trim = STONE if front is not STONE else lin('e8dcc4')
        pc.add(box(x - w / 2 - 0.18, x + w / 2 + 0.18, Y1, Y1 + 0.08, z0 + h, z0 + h + 0.18), trim)
        pc.add(box(x - w / 2 - 0.25, x + w / 2 + 0.25, Y1 - 0.05, Y1 + 0.14, z0 - 0.12, z0), trim)
        for s in (-1, 1):
            pc.add(box(x + s * (w / 2 + 0.09) - 0.09, x + s * (w / 2 + 0.09) + 0.09, Y1, Y1 + 0.08, z0, z0 + h), trim)
        pc.add(box(x - w / 2, x + w / 2, Y1 - WALL + 0.02, Y1 - 0.06, z0 + h - 0.25, z0 + h), SHUTTER)
        drop = rng.choice((0.0, 0.0, 0.35, 0.6, 0.9))
        if real and open_floor is not None and abs(x - 7.3875) < 0.1 and abs(z0 - (fz(open_floor) + 0.3 + 0.9 * sk)) < 0.05:
            drop = 0.0   # the north flat's living-room window stays up: the RPG helicopter is seen through it (Crumbling.Helicopter.cs)
        if drop:
            pc.add(box(x - w / 2 + 0.02, x + w / 2 - 0.02, Y1 - 0.2, Y1 - 0.16, z0 + h - 0.25 - drop * (h - 0.25), z0 + h - 0.25), SHUTTER)
        # A fake room behind it (the game draws a room into this card): not in a block you can enter or that breaks
        # open, nor on a floor that's a real open flat.
        if not real and not damage and not (open_floor is not None and abs(z0 - (fz(open_floor) + 0.3 + 0.9 * sk)) < 0.05):
            pc.add(box(x - w / 2, x + w / 2, Y1 - WALL - 0.03, Y1 - WALL - 0.01, z0, z0 + h), ROOMCARD)

    slabs = [(centres[b], k) for b in balc for k in range(up)]
    if ndx is not None:   # (the first storey's north balcony moves with its flat's balcony door)
        slabs = [(x, k) for x, k in slabs if not (k == 1 and x > 0)] + [(centres[open_bay] + ndx, 1)]
    for x, k in slabs:
        f = fz(k) + 0.3
        pc.add(box(x - 1.8, x + 1.8, Y1, depth / 2 - 0.1, f - 0.2, f), CONCRETE)
        pc.add(box(x - 1.85, x + 1.85, depth / 2 - 0.1, depth / 2, f - 0.22, f + 0.02), front if front is STONE else STONE)
        top = f + 1.0
        rail = [(x - 1.75, Y1 + 0.05), (x - 1.75, depth / 2 - 0.15), (x + 1.75, depth / 2 - 0.15), (x + 1.75, Y1 + 0.05)]
        for (ax, ay), (bx, by) in zip(rail, rail[1:]):
            pc.add(bar((ax, ay, top), (bx, by, top), 0.03), METAL)
            pc.add(bar((ax, ay, f + 0.12), (bx, by, f + 0.12), 0.02), METAL)
            nb = max(1, int(math.hypot(bx - ax, by - ay) / 0.14))
            for i in range(nb + 1):
                t = i / nb
                pc.add(bar((ax + (bx - ax) * t, ay + (by - ay) * t, f), (ax + (bx - ax) * t, ay + (by - ay) * t, top), 0.012, 4), METAL)
    for b in balc:
        x = centres[b]
        # (the start block's open floor has two flats, the north one yours mirrored: its balcony is open too; on the first
        # storey the north flat is yours moved across, its balcony off the bay: below)
        if open_floor is None or (b != open_bay and not (real and abs(x + centres[open_bay]) < 1e-6)):
            pc.solid(x - 1.85, x + 1.85, Y1, depth / 2, G, ROOF + 1.3)
        else:   # a balcony off a flat you can walk in: stand on it, the railing holds you in, the balcony over it is the roof
            # (the open floor's; on the real block also the first storey's two flats and storey 2's open south flat, whose
            # balcony doors big_flat opens: one solid column under the open floor was an invisible wall in their doorways)
            walk = sorted({open_floor} | ({1, 2} if b == open_bay else ({1} if ndx is None else set()))) if real else [open_floor]
            z = G
            for k in walk:
                f = fz(k) + 0.3
                pc.solid(x - 1.85, x + 1.85, Y1, depth / 2, z, f)
                pc.solid(x - 1.85, x - 1.7, Y1, depth / 2, f, f + 1.05)
                pc.solid(x + 1.7, x + 1.85, Y1, depth / 2, f, f + 1.05)
                pc.solid(x - 1.85, x + 1.85, depth / 2 - 0.2, depth / 2, f, f + 1.05)
                z = fz(k + 1) + 0.1
            if walk[-1] < up - 1: pc.solid(x - 1.85, x + 1.85, Y1, depth / 2, z, ROOF + 1.3)
    if ndx is not None:   # the first storey's north balcony, off the bay (its flat moved across): stand on it, railed in
        x, f = centres[open_bay] + ndx, fz(1) + 0.3
        pc.solid(x - 1.85, x + 1.85, Y1, depth / 2, G, f)
        pc.solid(x - 1.85, x - 1.7, Y1, depth / 2, f, f + 1.05)
        pc.solid(x + 1.7, x + 1.85, Y1, depth / 2, f, f + 1.05)
        pc.solid(x - 1.85, x + 1.85, depth / 2 - 0.2, depth / 2, f, f + 1.05)
        pc.solid(x - 1.85, x + 1.85, Y1, depth / 2, fz(2) + 0.1, ROOF + 1.3)

    # The ground floor.
    if ground == 'parking':
        cols = [(cx, cy) for cx in (X0 + 0.25, -width / 6, width / 6, X1 - 0.25) for cy in (Y0 + 0.25, (Y0 + Y1) / 2, Y1 - 0.25)]
        lobby = (width / 2 * 0.15, X1, Y0, Y0 + (Y1 - Y0) * 0.35)
        for cx, cy in cols:
            if lobby[0] - 0.3 < cx and cy < lobby[3] + 0.3: continue
            pc.add(box(cx - 0.25, cx + 0.25, cy - 0.25, cy + 0.25, 0.0, G), CONCRETE); pc.solid(cx - 0.25, cx + 0.25, cy - 0.25, cy + 0.25, 0.0, G)
        lb = box(lobby[0], lobby[1], lobby[2], lobby[3], 0.0, G)
        dx = lobby[0] + 1.6
        cut(lb, [box(lobby[0] + 0.3, lobby[1] - 0.3, lobby[2] + 0.3, lobby[3] - 0.3, -0.1, G - 0.1), box(dx, dx + 1.1, lobby[3] - 0.5, lobby[3] + 0.3, 0.0, 2.2)])
        paint_faces(lb, lambda c, n: sides if abs(n.x) > 0.7 or abs(n.y) > 0.7 else CONCRETE)
        pc.add(lb); pc.solid(*lobby, 0.0, G)
        pc.add(box(dx - 0.2, dx + 1.3, lobby[3], lobby[3] + 0.8, 2.3, 2.42), CONCRETE)
        pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, G, ROOF + 1.3)
    elif open_floor is None:
        pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, 0.0, ROOF + 1.3)
    else:
        door_x = centres[open_bay] if open_bay is not None else None
        if real:
            big_flat(pc, open_floor, fz, X0, X1, Y0, Y1, WALL, ROOF, up, door_x, partition)
            store(pc, fz, X0, X1, Y0, Y1, WALL, G, partition, shops, sw)
            war_zone(pc, fz, X0, X1, Y0, Y1, WALL, G, partition)
        else: flat(pc, open_floor, fz, X0, X1, Y0, Y1, WALL, ROOF, up, door_x)
    for si, (x, w) in enumerate(shops):
        # A roller shutter (ridged), up, half up or down; the shop's dark recess behind; a blank signboard above.
        drop = rng.choice((1.0, 1.0, 0.55, 0.0))
        if real: drop = 0.62 if si == 2 else 1.0   # the store behind (store()): shuttered, one half up onto the street
        h = 2.9 * drop
        if h > 0.05:
            pc.add(box(x - w / 2, x + w / 2, Y1 - 0.12, Y1 - 0.08, 2.9 - h, 2.9), SHUTTER)
            for j in range(int(h / 0.14)):
                z = 2.9 - 0.07 - j * 0.14
                pc.add(box(x - w / 2, x + w / 2, Y1 - 0.08, Y1 - 0.06, z - 0.02, z + 0.02), lin('7e7c76'))
        pc.add(box(x - w / 2 - 0.05, x + w / 2 + 0.05, Y1 - 0.25, Y1 - 0.05, 2.9, 3.15), SHUTTER)          # the shutter's box
        pc.add(box(x - w / 2 - 0.2, x + w / 2 + 0.2, Y1, Y1 + 0.16, 3.1, 3.55), rng.choice(SIGNS))         # signboard
        if not real: pc.add(box(x - w / 2 + 0.1, x + w / 2 - 0.1, Y1 - 3.5, Y1 - 3.3, 0.0, 2.9), lin('3e3a34'))   # back of the shop
    # The roof: a stair head, tanks, coolers, a dish.
    hx0 = -1.8 if width > 11 else -1.4
    head = box(hx0, hx0 + 3.6, Y0 + 1.6, Y0 + 4.8, ROOF, ROOF + 3.0)
    cut(head, [box(hx0 + 0.3, hx0 + 3.3, Y0 + 1.9, Y0 + 4.5, ROOF + 0.25, ROOF + 2.75), box(hx0 + 1.2, hx0 + 2.1, Y0 + 4.4, Y0 + 5.1, ROOF + 0.25, ROOF + 2.35)])
    paint_faces(head, lambda c, n: PLASTER)
    pc.add(head); pc.add(box(hx0 - 0.1, hx0 + 3.7, Y0 + 1.5, Y0 + 4.9, ROOF + 3.0, ROOF + 3.2), CONCRETE)
    pc.solid(hx0 - 0.1, hx0 + 3.7, Y0 + 1.5, Y0 + 4.9, ROOF, ROOF + 3.2)
    z = ROOF + 3.2
    for x in (hx0 + 0.9, hx0 + 2.7):
        if rng.random() < 0.8:
            pc.add(place(revolve([(0.5, 0.0), (0.5, 1.0), (0.38, 1.25), (0.1, 1.45), (0.0, 1.5)], 24), (x, Y0 + 3.2, z)), TANK)
    for _ in range(rng.choice((1, 2, 3))):
        x, y = rng.uniform(X0 + 1.2, X1 - 1.2), rng.uniform(Y0 + 6.0, Y1 - 1.2)
        if Y0 + 6.0 > Y1 - 1.2: y = Y1 - 1.2
        cl = box(x - 0.45, x + 0.45, y - 0.45, y + 0.45, ROOF + 0.45, ROOF + 1.25)
        slots = []
        for side in (-1, 1):
            for i in range(5):
                u = -0.3 + 0.15 * i
                slots.append(box(x + u - 0.035, x + u + 0.035, y + side * 0.45 - 0.03, y + side * 0.45 + 0.03, ROOF + 0.6, ROOF + 1.1))
                slots.append(box(x + side * 0.45 - 0.03, x + side * 0.45 + 0.03, y + u - 0.035, y + u + 0.035, ROOF + 0.6, ROOF + 1.1))
        cut(cl, slots); paint_faces(cl, lambda c_, n: COOLER); pc.add(cl)
        pc.add(box(x - 0.2, x + 0.2, y - 0.2, y + 0.2, ROOF + 1.25, ROOF + 1.6), COOLER)
    if rng.random() < 0.7:
        dx_, dy_ = X0 + 0.9, Y0 + 0.9
        pc.add(bar((dx_, dy_, ROOF + 0.45), (dx_, dy_, ROOF + 1.6), 0.04), METAL)
        dish = revolve([(0.04, 0.0), (0.3, 0.03), (0.5, 0.09), (0.6, 0.14), (0.6, 0.17), (0.0, 0.05)], 24)
        pc.add(place(dish, (dx_, dy_ + 0.1, ROOF + 1.6), (math.radians(-55), 0, math.radians(rng.uniform(-30, 30)))), SHUTTER)

    # Damage.
    if damage:
        if damage == 'corner':
            c = (X1, Y1, ROOF - 1.0)
            lumps = [lump(c, 2.7, rng), lump((X1 - 2.3, Y1 + 0.1, ROOF + 0.4), 1.7, rng), lump((X1, Y1 - 2.8, ROOF + 0.5), 1.7, rng)]
            heap = (X1 - 2.2, Y1 - 2.0, 1.4)
        else:
            lumps = [lump((x, Y1 + 0.4, ROOF - 1.0 + rng.uniform(-0.6, 0.6)), 3.2, rng, squash=0.7) for x in (X0 + 2.0, 0.0, X1 - 2.2)]
            lumps.append(lump((X1 - 1.0, Y1 - 2.5, ROOF - 3.5), 2.4, rng))
            heap = (0.0, Y1 + 0.2, 2.2)
        hit = [o for o, _ in pc.parts if o is not struct and in_box(o, lumps)]
        for o in hit:
            pc.parts.remove(next(p for p in pc.parts if p[0] is o)); bpy.data.objects.remove(o, do_unlink=True)
        cut(struct, lumps)
        paint_blank(struct, BROKEN)
        for z in [fz(k) + 0.15 for k in range(up)][-2:] + [ROOF - 0.1]:
            for _ in range(6):
                x, y = (rng.uniform(X1 - 2.6, X1 - 0.3), rng.uniform(Y1 - 3.0, Y1 - 0.3)) if damage == 'corner' else (rng.uniform(X0 + 0.5, X1 - 0.5), Y1 - rng.uniform(0.2, 1.2))
                end = (max(min(x + rng.uniform(-0.5, 0.5), X1 - 0.05), X0 + 0.05), min(y + rng.uniform(0.1, 0.6), Y1 + 0.9), z + rng.uniform(-0.6, 0.2))
                pc.add(bar((x, y, z), end, 0.014, 4), REBAR)
        hx, hy, hr = heap
        for _ in range(45 if damage == 'collapse' else 35):
            cx, cy = hx + rng.uniform(-hr * 1.6, hr * 1.6), hy + rng.uniform(-hr, hr * 0.4)
            cx = max(min(cx, width / 2 - 0.6), -width / 2 + 0.6); cy = max(min(cy, depth / 2 - 0.6), -depth / 2 + 0.6)
            s = rng.uniform(0.25, 0.65)
            hz = max(0.0, hr * 0.55 - math.hypot((cx - hx) / 1.6, cy - hy) * 0.5)
            pc.add(hull([(cx + rng.uniform(-s, s), cy + rng.uniform(-s, s), hz + rng.uniform(0, s * 0.8)) for _ in range(9)]),
                   rng.choice((BROKEN, CONCRETE, front)))
    pc.finish(kit)


RUG, RUG_EDGE, SOFA, WOOD, WOOD_DARK, BED = lin('6e4a44'), lin('9c8f7a'), lin('5d6b78'), lin('8a6a4a'), lin('5a4232'), lin('d8d2c4')   # (rugs: thin faded synthetic, not Persian red and gold)


# Room for the player and the camera behind them: 3.6 m storeys (3.3 m clear), 1-1.4 m wide doorways 2.4 m high, and
# a stairwell 3.6 m wide (two 1.75 m flights) with a 1 m landing at each floor.
SW = 1.8                          # the stairwell's inner half-width (it stands at the back, in the middle)
LANDING, RUN, STEPS = 1.0, 0.28, 10   # a half-turn stair: two flights of 10 steps per storey (18 cm risers)
DOOR_H = 2.4
PARTITION = 0.5                   # where the flat's partition stands, from the back wall (0) to the front (1)


def stair_hole(X0, X1, Y0, Y1, WALL, partition=PARTITION):
    """Where the floors under the open flat are cut for the stairwell (x0, x1, y0, y1): all of it but the front landing."""
    ym = Y0 + (Y1 - Y0) * partition
    return (-SW, SW, Y0 + WALL, ym - 0.06 - LANDING)


def stairwell(pc, k, fz, F0, f, c, iy0, ym, breach=None, to_ground=False):
    """The stairs from the open flat (storey k) down to the first storey: on each storey a flight down the left half to
    a landing at the back, a flight back down the right half to the next floor's landing at the front, a wall between
    the flights; the flats' doors on the landings below are shut. At the bottom, where the flight down to the ground
    floor starts, the stairwell has come down: a heap of rubble and broken slabs blocks the way. breach: (x0, x1, z0, z1)
    a hole knocked through its front wall (into the room the rocket drops you in: big_flat). to_ground: the start block,
    whose last flight is clear (the way down to the store on its ground floor: store())."""
    yl1 = ym - 0.06                     # the stairwell's front wall (the landings' front edge)
    yl0 = yl1 - LANDING                 # the landings' back edge, where the first flight starts down
    yb = yl0 - STEPS * RUN              # the back landing's front edge
    for x0, x1 in ((-SW - 0.15, -SW), (SW, SW + 0.15)):                               # its walls below the flat
        pc.add(box(x0, x1, iy0, ym + 0.06, F0, f), PLASTER)
    front = pc.add(box(-SW - 0.15, SW + 0.15, ym - 0.06, ym + 0.06, F0, f), PLASTER)
    breach = [breach] if breach and not isinstance(breach[0], (tuple, list)) else (breach or [])
    if breach: cut(front, [box(b[0], b[1], ym - 0.2, ym + 0.2, b[2], b[3]) for b in breach])
    pc.add(box(-0.05, 0.05, yb, yl0, F0, c), PLASTER); pc.solid(-0.05, 0.05, yb, yl0, F0, c)
    for j in range(1, k + 1):
        top_j, low = fz(j) + 0.3, fz(j - 1) + 0.3
        rise = (top_j - low) / (2 * STEPS)
        pc.solid(-SW, SW, yl0, yl1, top_j - 0.3, top_j)                                # landing (the floor slab draws it)
        for i in range(1, STEPS + 1):
            t = top_j - rise * i                                                      # down the left half, to the back
            pc.add(box(-SW, -0.05, yl0 - RUN * i, yl0 - RUN * (i - 1), t - 0.22, t), CONCRETE)
            pc.solid(-SW, -0.05, yl0 - RUN * i, yl0 - RUN * (i - 1), t - 0.22, t)
        mid = top_j - rise * STEPS
        pc.add(box(-SW, SW, iy0, yb, mid - 0.3, mid), CONCRETE); pc.solid(-SW, SW, iy0, yb, mid - 0.3, mid)
        for i in range(1, STEPS + 1):
            t = mid - rise * i                                                        # and back down the right half
            pc.add(box(0.05, SW, yb + RUN * (i - 1), yb + RUN * i, t - 0.22, t), CONCRETE)
            pc.solid(0.05, SW, yb + RUN * (i - 1), yb + RUN * i, t - 0.22, t)
        if any(abs(b[2] - low) < 0.01 and b[0] < 0.68 and b[1] > -0.68 for b in breach): continue   # an open doorway there instead
        pc.add(box(-0.6, 0.6, yl1 - 0.03, yl1, low, low + DOOR_H), WOOD_DARK)            # a shut flat door on that landing
        pc.add(box(-0.68, 0.68, yl1 - 0.05, yl1, low + DOOR_H, low + DOOR_H + 0.08), WOOD_DARK)
        pc.add(box(0.44, 0.5, yl1 - 0.06, yl1 - 0.03, low + 1.0, low + 1.04), METAL)  # its handle
    # A railing on the flat's landing, over the flight below it on the right.
    pc.add(bar((0.05, yl0 - 0.03, f + 1.0), (SW, yl0 - 0.03, f + 1.0), 0.03), METAL)
    for x in (0.1, 0.75, SW - 0.05):
        pc.add(bar((x, yl0 - 0.03, f), (x, yl0 - 0.03, f + 1.0), 0.02, 4), METAL)
    pc.solid(0.05, SW, yl0 - 0.06, yl0, f, f + 1.05)
    # The bottom: the flight down to the ground floor (the left half) is buried, rubble spilling onto the landing.
    rng = pc.rng
    heap0 = len(pc.parts)
    for _ in range(40):
        x, y = rng.uniform(-SW + 0.15, -0.2), rng.uniform(iy0 + 0.2, yl1 - 0.2)
        h = 1.25 * (0.55 + 0.45 * (yl1 - y) / (yl1 - iy0)) * rng.uniform(0.5, 1.0)  # piled higher towards the back
        s = rng.uniform(0.18, 0.45)
        pc.add(hull([(x + rng.uniform(-s, s), y + rng.uniform(-s, s), F0 + rng.uniform(0, h)) for _ in range(9)]),
               rng.choice((BROKEN, CONCRETE, PLASTER)))
    heap1 = len(pc.parts)
    for _ in range(8):
        x, y, s = rng.uniform(0.15, 0.9), rng.uniform(yl0 + 0.05, yl1 - 0.1), rng.uniform(0.08, 0.2)
        pc.add(hull([(x + rng.uniform(-s, s), y + rng.uniform(-s, s), F0 + rng.uniform(0, s)) for _ in range(7)]), BROKEN)
    heap2 = len(pc.parts)
    for y, tilt in ((yl0 - 0.9, 28), (yb + 0.6, -22)):                                # broken slabs and steps, tipped up
        pc.add(place(box(-0.65, 0.65, -0.45, 0.45, -0.1, 0.1), (-0.72, y, F0 + 0.75), (math.radians(tilt), math.radians(12), 0)), CONCRETE)
    pc.add(bar((-SW + 0.1, iy0 + 0.4, F0 + 0.2), (-0.2, yl1 - 0.4, F0 + 1.1), 0.12, 4), CONCRETE)   # a fallen beam
    for _ in range(5):
        x, y = rng.uniform(-1.1, -0.4), rng.uniform(yb, yl0)
        pc.add(bar((x, y, F0 + 0.9), (x + rng.uniform(-0.3, 0.3), y + rng.uniform(-0.4, 0.4), F0 + 1.5), 0.014, 4), REBAR)
    if to_ground:   # (made and dropped, so the piece's dice run as before: the blast's pieces after this stay put)
        for o, _ in pc.parts[heap0:heap1] + pc.parts[heap2:]: bpy.data.objects.remove(o, do_unlink=True)
        pc.parts[:] = pc.parts[:heap0] + pc.parts[heap1:heap2]
    else:
        pc.solid(-SW, -0.05, iy0, yl1, F0, F0 + 1.3)


def flat(pc, k, fz, X0, X1, Y0, Y1, WALL, ROOF, up, door_x):
    """Storey k as a flat: its outer walls solid but for the balcony door, a living room at the front (a cheap rug,
    sofa, low table, TV, dining table and chairs, one knocked over, plaster down off the ceiling), a bedroom and a store
    room behind a partition, and between them the stairwell down (see stairwell). Records where you stand: in the
    middle of the living room, facing the balcony."""
    f = fz(k) + 0.3                                   # the floor's top
    c = fz(k + 1) if k < up - 1 else ROOF - 0.25      # the ceiling: the next slab's underside
    ix0, ix1, iy0, iy1 = X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL
    ym = Y0 + (Y1 - Y0) * PARTITION                   # the partition between the living room and the rooms behind
    F0 = fz(0) + 0.3                                  # the first storey's floor: the stairwell's bottom
    # Solid up to the first storey's floor; from there to this floor, everything but the stairwell; over the ceiling.
    pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, 0.0, F0)
    for box_ in ((X0 - 0.06, -SW, Y0 - 0.06, Y1 + 0.06), (SW, X1 + 0.06, Y0 - 0.06, Y1 + 0.06),
                 (-SW, SW, Y0 - 0.06, iy0), (-SW, SW, ym - 0.06, Y1 + 0.06)):
        pc.solid(*box_, F0, f)
    pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, c, ROOF + 1.3)
    stairwell(pc, k, fz, F0, f, c, iy0, ym)
    pc.solid(X0 - 0.06, ix0, Y0, Y1, f, c); pc.solid(ix1, X1 + 0.06, Y0, Y1, f, c)
    pc.solid(X0, X1, Y0 - 0.06, iy0, f, c)
    if door_x is None: pc.solid(X0, X1, iy1, Y1 + 0.06, f, c)
    else:
        pc.solid(X0, door_x - 1.3, iy1, Y1 + 0.06, f, c); pc.solid(door_x + 1.3, X1, iy1, Y1 + 0.06, f, c)

    def wall(x0, x1, y0, y1, z0=None, z1=None, colour=PLASTER, solid=True):
        z0 = f if z0 is None else z0; z1 = c if z1 is None else z1
        pc.add(box(x0, x1, y0, y1, z0, z1), colour)
        if solid: pc.solid(x0, x1, y0, y1, z0, z1)

    # The partition between the living room and the rooms behind, with three doorways: the bedroom, the stairwell (the
    # flat's front door, in the middle) and the store room. The stairwell's walls run between the two rooms.
    for x0, x1 in ((ix0, -3.0), (-2.0, -0.7), (0.7, 2.0), (3.0, ix1)):
        wall(x0, x1, ym - 0.06, ym + 0.06)
    for x0, x1 in ((-3.0, -2.0), (-0.7, 0.7), (2.0, 3.0)):
        wall(x0, x1, ym - 0.06, ym + 0.06, f + DOOR_H, c, solid=False)             # door heads
        pc.add(box(x0 - 0.06, x0, ym - 0.1, ym + 0.1, f, f + DOOR_H), WOOD_DARK)     # frames
        pc.add(box(x1, x1 + 0.06, ym - 0.1, ym + 0.1, f, f + DOOR_H), WOOD_DARK)
    for x0, x1 in ((-SW - 0.15, -SW), (SW, SW + 0.15)):
        wall(x0, x1, iy0, ym - 0.06)

    # Living room. Laid out for the 12 m block's 5.05 m deep room; in a deeper one it all moves out to the room's middle.
    d =(iy1 - ym - 5.05) / 2
    n_parts, n_boxes = len(pc.parts), len(pc.boxes)
    pc.add(box(-4.3, -1.0, 0.0, 2.8, f, f + 0.012), RUG_EDGE)
    pc.add(box(-4.1, -1.2, 0.2, 2.6, f + 0.012, f + 0.02), RUG)
    sx = ix0
    pc.add(box(sx, sx + 0.9, 0.2, 2.6, f, f + 0.42), SOFA)                            # sofa: seat, back, arms
    pc.add(box(sx, sx + 0.25, 0.2, 2.6, f + 0.42, f + 0.9), SOFA)
    for y in (0.2, 2.4):
        pc.add(box(sx, sx + 0.9, y, y + 0.2, f + 0.42, f + 0.65), SOFA)
    pc.solid(sx, sx + 0.9, 0.2, 2.6, f, f + 0.9)
    pc.add(box(-3.3, -2.0, 0.8, 2.0, f + 0.38, f + 0.43), WOOD)                       # low table
    for x in (-3.22, -2.08):
        for y in (0.88, 1.92):
            pc.add(box(x - 0.03, x + 0.03, y - 0.03, y + 0.03, f, f + 0.38), WOOD)
    pc.solid(-3.3, -2.0, 0.8, 2.0, f, f + 0.43)
    pc.add(box(-1.25, -0.85, 0.6, 2.2, f, f + 0.55), WOOD_DARK)                       # TV stand and the TV on it
    pc.add(box(-1.12, -1.0, 0.85, 1.95, f + 0.55, f + 1.2), lin('202022'))
    pc.solid(-1.25, -0.85, 0.6, 2.2, f, f + 1.2)
    pc.add(box(2.0, 3.6, 0.8, 2.2, f + 0.72, f + 0.77), WOOD)                         # dining table
    for x in (2.08, 3.52):
        for y in (0.88, 2.12):
            pc.add(box(x - 0.035, x + 0.035, y - 0.035, y + 0.035, f, f + 0.72), WOOD)
    pc.solid(2.0, 3.6, 0.8, 2.2, f, f + 0.77)

    def chair(x, y, face):
        pc.add(box(x - 0.22, x + 0.22, y - 0.22, y + 0.22, f + 0.42, f + 0.46), WOOD_DARK)
        for dx in (-0.18, 0.18):
            for dy in (-0.18, 0.18):
                pc.add(box(x + dx - 0.02, x + dx + 0.02, y + dy - 0.02, y + dy + 0.02, f, f + 0.42), WOOD_DARK)
        by = y - face * 0.2
        pc.add(box(x - 0.22, x + 0.22, by - 0.02, by + 0.02, f + 0.46, f + 0.95), WOOD_DARK)
    for x in (2.4, 3.2):
        chair(x, 0.5, -1)
        if x == 2.4: chair(x, 2.5, 1)
    # The fourth chair, knocked over on its back.
    pc.add(place(hull([(dx, dy, dz) for dx in (-0.22, 0.22) for dy in (-0.22, 0.22) for dz in (0.0, 0.04)]), (3.4, 3.1, f + 0.24), (math.radians(80), 0, 0.4)), WOOD_DARK)
    pc.add(box(ix1 - 0.5, ix1, 0.5, 2.5, f, f + 0.85), WOOD)                           # sideboard
    pc.solid(ix1 - 0.5, ix1, 0.5, 2.5, f, f + 0.85)
    for _ in range(14):                                                               # plaster down off the ceiling
        x, y, s = pc.rng.uniform(-4.0, 4.5), pc.rng.uniform(-0.6, 4.0), pc.rng.uniform(0.06, 0.2)
        pc.add(hull([(x + pc.rng.uniform(-s, s), y + pc.rng.uniform(-s, s), f + pc.rng.uniform(0, s * 0.5)) for _ in range(7)]), PLASTER)
    pc.add(box(0.3, 2.3, 2.6, 3.4, c - 0.02, c), BROKEN)                              # the bare patch it came from
    for o, _ in pc.parts[n_parts:]: o.location.y += d
    for b in pc.boxes[n_boxes:]: b[2] += d; b[3] += d

    # The bedroom (left) and the store room (right).
    pc.add(box(ix0 + 0.1, ix0 + 2.0, iy0 + 0.1, iy0 + 2.3, f, f + 0.35), WOOD_DARK)   # bed frame, mattress, pillows
    pc.add(box(ix0 + 0.15, ix0 + 1.95, iy0 + 0.15, iy0 + 2.25, f + 0.35, f + 0.55), BED)
    pc.add(box(ix0 + 0.3, ix0 + 1.8, iy0 + 0.2, iy0 + 0.6, f + 0.55, f + 0.68), BED)
    pc.add(box(ix0 + 0.1, ix0 + 2.0, iy0, iy0 + 0.1, f, f + 1.0), WOOD_DARK)
    pc.solid(ix0 + 0.1, ix0 + 2.0, iy0, iy0 + 2.3, f, f + 0.68)
    pc.add(box(ix1 - 0.6, ix1, iy0 + 0.2, iy0 + 2.2, f, f + 2.1), WOOD)              # wardrobe
    pc.add(box(ix1 - 0.62, ix1 - 0.6, iy0 + 1.18, iy0 + 1.22, f + 0.2, f + 1.9), WOOD_DARK)
    pc.solid(ix1 - 0.6, ix1, iy0 + 0.2, iy0 + 2.2, f, f + 2.1)
    for i in range(3):                                                                 # boxes stacked in the store room
        pc.add(box(2.2 + i * 0.1, 2.8 + i * 0.1, iy0 + 0.3, iy0 + 0.8, f + i * 0.45, f + (i + 1) * 0.45), lin('a88a62'))
    pc.solid(2.2, 3.0, iy0 + 0.3, iy0 + 0.8, f, f + 1.35)
    pc.inside = (0.4, ym + 3.1 + d, f)    # 3.1 m out from the partition (more in a deeper flat): room behind him for the camera


FURNITURE = os.path.join(OUT, 'furniture.json')   # sizes of the real furniture (Art/build_furniture.py)
TILE, GROUT, BRASS = lin('d8ccb4'), lin('a49882'), lin('3b3936')   # (BRASS: now cheap black-painted steel, a slum flat's lamps and hooks)
DRAPE, DRAPE_FOLD = lin('a3a08a'), lin('8f8c78')   # thin faded cotton curtains (they were heavy red drapes)
# Pieces that stand on the floor and stop you; the rest sit on them, hang on walls or from the ceiling.
FLOOR_PIECES = {'furn_sofa', 'furn_armchair', 'furn_coffee_table', 'furn_side_table', 'furn_console', 'furn_tv_cabinet',
                'furn_china_cabinet', 'furn_dining_table', 'furn_dining_chair', 'furn_plastic_chair', 'furn_plastic_chair_green', 'furn_plant', 'furn_bed', 'furn_nightstand',
                'furn_wardrobe', 'furn_commode', 'furn_shelves', 'furn_suitcase'}


# What pressing E at a piece says: (prompt, line, line id).
LOOKS = {
    'furn_photo': ('look at the photo', "Somebody's family. Whoever lived here left in a hurry.", 'Flat.photo'),
    'furn_tea_set': ('look at the tea glasses', "Tea glasses still out. They didn't even clear the table.", 'Flat.tea'),
    'furn_books': ('look at the books', 'A whole encyclopaedia set. Somebody was proud of these.', 'Flat.books'),
    'furn_cassette': ('look at the cassette player', "There's still a tape in it.", 'Flat.cassette'),
    'furn_suitcase': ('look at the suitcases', 'Packed, and left behind.', 'Flat.suitcase'),
}
FLAT_NOTE = ("Leila,\nWe couldn't wait any longer. Baba has the car at the corner and they say the soldiers are two streets away.\n"
             "We left the suitcases. There was no room.\nThe key is under the pot by the door. If you come back, take the photo.\n"
             "Don't stay here.\n- Maman")
CORRIDOR = 2.2                    # the building corridor's depth, in front of the stairwell (two flats' doors on it)
# The north flat's living-room floor a rocket brings down (x0, x1, y0, y1), and the storeys' floors under it: you fall
# three storeys into the room below (big_flat). Clear of every mirrored piece of furniture (asserted there).
NORTH_HOLE = (3.0, 5.55, 3.0, 7.6)
def north_dx(X0, WALL):
    """How far big_flat moves your flat across the party wall for the first storey's north flat (the one the rocket drops
    you in): your flat's outer wall (x X0 + WALL) to the party wall's north face (x 0.06). Moved, not mirrored."""
    return 0.06 - (X0 + WALL)


PARTY_BREACH = (1.2, 4.0)         # the party wall's stretch (y0, y1) the rocket blows in (north_blast, flat_blast)
STOREY_BREACH = (0.75, 1.65)      # where the blast knocked through from that room to the stairwell's first-storey landing
TERRAZZO, LIFT, WORKTOP, FRIDGE = lin('b4aea2'), lin('8c9096'), lin('ddd4c2'), lin('e6e6e2')
# A poor desert block's floors (matthew: "Why are the floors marble if this is a desert apartment in the slums"): cheap
# ceramic (the game draws its 30 cm joints, cracks and chips: ModelShading.applyFloor), bare concrete, worn lino (the
# shader keys lino on this greenish plaster), and sand blown in along the walls.
CHEAP_TILE, BARE_FLOOR, LINO, CORRIDOR_FLOOR, GRIT = lin('b9ad97'), lin('8f897e'), lin('8e957a'), lin('868076'), lin('a8916c')


def grit(pc, along_x, at, a, b, side, z, gaps=()):
    """Sand and grit blown in along a wall face (along x at y = at, or along y at x = at; side: the room's side), in
    ragged drifts a few centimetres to 20 cm out, piled against the wall; none across a doorway. Drawn only (never solid:
    the step-up margins are millimetres)."""
    rng = random.Random(f'grit {along_x} {at:.3f} {a:.3f} {b:.3f} {z:.3f}')   # (its own dice: pc.rng's later rolls place the rubble)
    edges = [a] + [v for g in sorted(gaps) for v in g] + [b]
    for s0, s1 in zip(edges[::2], edges[1::2]):
        t = s0 + rng.uniform(0.0, 0.4)
        while t < s1 - 0.15:
            n = min(t + rng.uniform(0.35, 1.1), s1)
            pts = []
            for u in (t, (2 * t + n) / 3, (t + 2 * n) / 3, n):
                out = side * (0.004 + (rng.uniform(0.03, 0.2) if t < u < n else 0.0))
                for o, h in ((side * 0.004, rng.uniform(0.006, 0.014)), (out, 0.0)):
                    pts.append((u, at + o, z + h) if along_x else (at + o, u, z + h))
            pc.add(hull(pts), GRIT)
            t = n + rng.uniform(0.1, 0.9)


def big_flat(pc, k, fz, X0, X1, Y0, Y1, WALL, ROOF, up, door_x, partition):
    """Storey k of the big block you start in, as a real Tehran apartment floor. The stairs (see stairwell) come up at
    the back into a building corridor running the block's width: a lift door on its back wall, and on its front wall
    the doors of the floor's two flats, the north one locked. Yours (the south one, x < 0) opens into a hall, with a
    bathroom (door shut) in it; off it a bedroom on the left and an open kitchen on the right; in front a
    9.5 x 6 m living and dining room out to the balcony (door_x). Real furniture throughout (FURNITURE, placed by the
    level as decor: the kit records it in 'furniture')."""
    f = fz(k) + 0.3                                   # the floor's top
    c = fz(k + 1) if k < up - 1 else ROOF - 0.25      # the ceiling
    ix0, ix1, iy0, iy1 = X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL
    ym = Y0 + (Y1 - Y0) * partition                   # the stairwell's front / the corridor's back wall
    cf = ym + 0.06 + CORRIDOR                         # the corridor's front wall (the flats' side)
    fy0 = cf + 0.06                                   # the flat's back
    F0 = fz(0) + 0.3
    sk = (fz(1) - fz(0)) / 3.6                       # this block's storeys over the usual 3.6 m
    DH = DOOR_H * sk                                  # its doors as much taller
    # Solid up to the first storey's floor; from there to this floor, everything but the stairwell; over the ceiling.
    pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, 0.0, F0)
    for box_ in ((X0 - 0.06, -SW, Y0 - 0.06, Y1 + 0.06), (SW, X1 + 0.06, Y0 - 0.06, Y1 + 0.06),
                 (-SW, SW, Y0 - 0.06, iy0), (-SW, SW, ym - 0.06, Y1 + 0.06)):
        pc.solid(*box_, F0, f)
    pc.solid(X0 - 0.06, X1 + 0.06, Y0 - 0.06, Y1 + 0.06, c, ROOF + 1.3)
    f1 = fz(1) + 0.3                                  # the first storey's floor: the room the rocket drops you in
    stair_door = (-SW + 0.05, -0.35)                   # the corridor's doorway onto the stairs (in line with the flight down)
    # (the first storey is laid out as yours: its own doorway from the stairs onto its corridor, and the blast's breach)
    stairwell(pc, k, fz, F0, f, c, iy0, ym, breach=[(*STOREY_BREACH, f1, f1 + DH), (*stair_door, f1, f1 + DH)]
              + [(*stair_door, fz(j) + 0.3, fz(j) + 0.3 + DH) for j in TOWER_STOREYS], to_ground=True)
    # The outer walls, the front's only opening the balcony door.
    pc.solid(X0 - 0.06, ix0, Y0, Y1, f, c); pc.solid(ix1, X1 + 0.06, Y0, Y1, f, c)
    pc.solid(X0, X1, Y0 - 0.06, iy0, f, c)
    # (and the north flat's, mirrored: -door_x)
    pc.solid(X0, door_x - 1.3, iy1, Y1 + 0.06, f, c); pc.solid(door_x + 1.3, -door_x - 1.3, iy1, Y1 + 0.06, f, c)
    pc.solid(-door_x + 1.3, X1, iy1, Y1 + 0.06, f, c)
    # Behind the corridor either side of the stairwell (the lift shaft, a store): shut away.
    pc.solid(ix0, -SW - 0.15, iy0, ym - 0.06, f, c); pc.solid(SW + 0.15, ix1, iy0, ym - 0.06, f, c)

    def wall(x0, x1, y0, y1, z0=None, z1=None, colour=PLASTER, solid=True):
        z0 = f if z0 is None else z0; z1 = c if z1 is None else z1
        pc.add(box(x0, x1, y0, y1, z0, z1), colour)
        if solid: pc.solid(x0, x1, y0, y1, z0, z1)

    def wall_x(y, x0, x1, gaps=()):
        """A partition along x at y, with doorways (gaps: (x0, x1)), each with a head and a frame."""
        edges = [x0] + [v for g in sorted(gaps) for v in g] + [x1]
        for a, b in zip(edges[::2], edges[1::2]): wall(a, b, y - 0.06, y + 0.06)
        for a, b in gaps:
            wall(a, b, y - 0.06, y + 0.06, f + DH, c, solid=False)
            pc.add(box(a - 0.06, a, y - 0.1, y + 0.1, f, f + DH), WOOD_DARK)
            pc.add(box(b, b + 0.06, y - 0.1, y + 0.1, f, f + DH), WOOD_DARK)

    def wall_y(x, y0, y1, gaps=()):
        edges = [y0] + [v for g in sorted(gaps) for v in g] + [y1]
        for a, b in zip(edges[::2], edges[1::2]): wall(x - 0.06, x + 0.06, a, b)
        for a, b in gaps:
            wall(x - 0.06, x + 0.06, a, b, f + DH, c, solid=False)
            pc.add(box(x - 0.1, x + 0.1, a - 0.06, a, f, f + DH), WOOD_DARK)
            pc.add(box(x - 0.1, x + 0.1, b, b + 0.06, f, f + DH), WOOD_DARK)

    # The corridor: its back wall (the stairwell's doorway, the lift's door shut), its front wall with the two flats' doors.
    lift = (-4.6, -3.4)
    wall_x(ym, ix0, ix1, gaps=(stair_door, lift))
    pc.solid(*lift, ym - 0.06, ym + 0.06, f, c)
    for x0, x1 in ((lift[0], (lift[0] + lift[1]) / 2), ((lift[0] + lift[1]) / 2, lift[1])):   # two steel leaves
        pc.add(box(x0 + 0.01, x1 - 0.01, ym + 0.06, ym + 0.09, f, f + DH), LIFT)
    pc.add(box(lift[1] + 0.15, lift[1] + 0.27, ym + 0.06, ym + 0.09, f + 1.0, f + 1.25), METAL)    # its call button
    for x0, x1 in ((-SW - 0.15, -SW), (SW, SW + 0.15)):                                      # the stairwell's sides
        wall(x0, x1, iy0, ym - 0.06)
    door = (-4.25, -2.95)                              # your front door, standing open (1.3 m: room for the camera)
    ndoor = (-door[1], -door[0])                       # the north flat's door, shut (NorthDoor, below)
    wall_x(cf, ix0, ix1, gaps=(door, ndoor))
    pc.add(box(ix0, ix1, ym + 0.06, cf - 0.06, f, f + 0.004), CORRIDOR_FLOOR)
    grit(pc, True, ym + 0.06, ix0, ix1, 1, f + 0.004, (stair_door, lift)); grit(pc, True, cf - 0.06, ix0, ix1, -1, f + 0.004, (door, ndoor))
    for a, b in ((fy0, PARTY_BREACH[0]), (PARTY_BREACH[1], iy1)):   # the wall between the two flats (flat_blast builds
        wall(-0.06, 0.06, a, b, solid=False)                          # the stretch between, in blocks)
    pc.solid(-0.06, 0.06, fy0, iy1, f, c)              # (solid all along: the hole the rocket blows can't be walked through)

    # From here to the mirror below: your flat. The north flat is the same flat, mirrored across the party wall.
    marks = len(pc.parts), len(pc.boxes), len(pc.things)
    # Your flat's rooms: the bedroom (left), the bathroom and the hall, the open kitchen (right).
    front = 2.4                                        # where the back rooms end and the living room starts
    wall_y(-6.4, fy0, front, gaps=((1.15, 2.25),))       # bedroom | hall, its door near the living room
    wall_x(front, ix0, -6.34)                          # the bedroom's front wall
    bath = (-6.34, -4.42, 0.86)                        # the bathroom: x0, x1, its front
    wall_y(bath[1], fy0, bath[2] + 0.06)
    wall_x(bath[2], bath[0], bath[1] + 0.06)
    pc.solid(bath[0], bath[1] - 0.06, fy0, bath[2] - 0.06, f, c)
    pc.add(box(bath[1] + 0.06, bath[1] + 0.09, -0.7, 0.1, f, f + DH), WOOD)            # its door, shut
    pc.add(box(bath[1] + 0.09, bath[1] + 0.13, 0.0, 0.06, f + 1.0, f + 1.04), METAL)
    wall_y(-2.9, fy0, 0.0)                             # the kitchen's side wall, open over the counter's end

    # The kitchen: counters along the back and the party wall, a sink, a stove, wall cupboards, a fridge.
    kx0 = -2.84
    for x0, x1, y0, y1 in ((kx0, -0.06, fy0, fy0 + 0.6), (-0.66, -0.06, fy0 + 0.6, 1.0)):
        pc.add(box(x0, x1, y0, y1, f, f + 0.86), WOOD)
        pc.add(box(x0, x1, y0, y1, f + 0.86, f + 0.9), WORKTOP)
        pc.solid(x0, x1, y0, y1, f, f + 0.9)
    pc.add(box(-1.9, -1.25, fy0 + 0.1, fy0 + 0.5, f + 0.9, f + 0.905), lin('9ea4a8'))      # the sink
    pc.add(bar((-1.58, fy0 + 0.06, f + 0.9), (-1.58, fy0 + 0.06, f + 1.15), 0.015), METAL)
    pc.add(bar((-1.58, fy0 + 0.06, f + 1.15), (-1.58, fy0 + 0.24, f + 1.15), 0.012), METAL)
    for bx in (-0.5, -0.22):                                                                  # the stove's four burners
        for by in (-0.5, -0.22):
            pc.add(box(bx - 0.09, bx + 0.09, by - 0.09, by + 0.09, f + 0.9, f + 0.92), lin('2a2a2a'))
    pc.add(box(-0.68, -0.66, -0.66, -0.06, f + 0.1, f + 0.8), lin('3a3a3a'))                 # the oven's door
    pc.add(box(kx0, -0.06, fy0, fy0 + 0.02, f + 0.9, f + 1.5), lin('eeeae2'))                 # tiles behind the counter
    pc.add(box(kx0, -0.06, fy0, fy0 + 0.35, f + 1.5, f + 2.2), WOOD)                          # wall cupboards
    pc.add(box(-0.76, -0.06, 1.05, 1.75, f, f + 1.8), FRIDGE); pc.solid(-0.76, -0.06, 1.05, 1.75, f, f + 1.8)
    pc.add(box(-0.79, -0.76, 1.6, 1.66, f + 0.9, f + 1.5), METAL)

    # Floors: cheap ceramic through the living room and hall (the game draws its joints, cracks and chips), bare concrete
    # in the bedroom, worn lino in the kitchen (each 1 mm over the tile), a thin faded synthetic rug under the sitting area.
    pc.add(box(ix0, -0.06, fy0, iy1, f, f + 0.004), CHEAP_TILE)
    pc.add(box(ix0, -6.4, fy0, front, f + 0.004, f + 0.005), BARE_FLOOR)
    pc.add(box(-2.9, -0.06, fy0, 1.0, f + 0.004, f + 0.005), LINO)
    sit_x, sit_y = -7.2, 5.6                          # the sitting area's middle
    pc.add(box(sit_x - 1.6, sit_x + 1.6, sit_y - 1.7, sit_y + 1.7, f, f + 0.012), RUG_EDGE)
    pc.add(box(sit_x - 1.4, sit_x + 1.4, sit_y - 1.5, sit_y + 1.5, f + 0.012, f + 0.02), RUG)
    # Thin faded curtains either side of the window and the balcony door (no sheers: the kit has no see-through colour).
    for x, hw in ((-7.3875, 0.8), (door_x, 1.3)):
        pc.add(bar((x - hw - 0.6, iy1 - 0.12, f + 2.75 * sk), (x + hw + 0.6, iy1 - 0.12, f + 2.75 * sk), 0.015), BRASS)
        for side in (-1, 1):
            x0 = x + hw if side > 0 else x - hw - 0.5
            for j in range(5):
                dy = 0.03 if j % 2 else 0.0
                pc.add(box(x0 + j * 0.1, x0 + (j + 1) * 0.1, iy1 - 0.14 - dy, iy1 - 0.08 - dy, f + 0.02, f + 2.75 * sk - 0.01),
                       DRAPE if j % 2 else DRAPE_FOLD)
    for _ in range(14):                                # plaster down off the ceiling, and the bare patch it came from
        x, y, s = pc.rng.uniform(-6.0, -0.8), pc.rng.uniform(3.0, 8.0), pc.rng.uniform(0.06, 0.2)
        pc.add(hull([(x + pc.rng.uniform(-s, s), y + pc.rng.uniform(-s, s), f + pc.rng.uniform(0, s * 0.5)) for _ in range(7)]), PLASTER)
    pc.add(box(-4.6, -2.6, 5.4, 6.2, c - 0.02, c), BROKEN)

    # The furniture: (model, x, y, height over the floor, the way its front faces).
    print(f'[city] big_flat storey {k}: inside x {ix0:.3f}..{ix1:.3f}, flat y {fy0:.3f}..{iy1:.3f}, door_x {door_x:.3f}, '
          f'floor {f:.3f}, ceiling {c:.3f}', flush=True)
    sizes = json.load(open(FURNITURE))
    E, W, N, S_ = (1, 0), (-1, 0), (0, 1), (0, -1)    # facing +x, -x, +y (the balcony), -y
    sofa_w, _, sofa_d = sizes['furn_sofa']
    side_y = sofa_w / 2 + 0.05 + sizes['furn_side_table'][0] / 2   # the side tables just clear of the sofa's ends
    pieces = [
        # The sitting room (a slum flat: Art/build_cheap_furniture.py): a sagging foam sofa, a worn armchair that doesn't match
        # it and a plastic chair round a cheap low table on the rug, a bare bulb under a plastic shade over it.
        ('furn_sofa', ix0 + sofa_d / 2 + 0.02, sit_y, 0.0, E), ('furn_pillows', ix0 + 0.32, sit_y, 0.42, E),
        ('furn_armchair', sit_x, sit_y - 1.33, 0.0, N), ('furn_plastic_chair', sit_x, sit_y + 1.33, 0.0, S_),   # in off the walls: room to walk round
        ('furn_coffee_table', sit_x, sit_y, 0.0, E),
        ('furn_side_table', ix0 + 0.22, sit_y - side_y, 0.0, E), ('furn_side_table', ix0 + 0.22, sit_y + side_y, 0.0, E),
        ('furn_vase', ix0 + 0.22, sit_y + side_y, sizes['furn_side_table'][1], E),
        ('furn_chandelier', sit_x, sit_y, c - f - sizes['furn_chandelier'][1], N),
        ('furn_picture', ix0 + 0.012, sit_y, 1.45, E),
        ('furn_plant', ix0 + 0.45, iy1 - 0.45, 0.0, E),
        # The TV on its low cabinet against the bedroom's front wall, the clock over it.
        ('furn_tv_cabinet', -8.0, front + 0.32, 0.0, N), ('furn_tv', -8.0, front + 0.36, sizes['furn_tv_cabinet'][1], N),
        ('furn_clock', -8.0, front + 0.085, 2.0, N),
        # A plain mirror over a cheap shoe cabinet with a radio on it, between the window and the balcony door.
        ('furn_console', -4.9, iy1 - 0.2, 0.0, S_), ('furn_candlesticks', -4.9, iy1 - 0.2, sizes['furn_console'][1], S_),   # (clear of the armchair: a way past)
        ('furn_mirror', -4.9, iy1 - 0.015, 1.25, S_),
        # A chipped laminate cupboard on the party wall, the round table by the kitchen with plastic chairs that don't match.
        ('furn_china_cabinet', -0.33, 7.2, 0.0, W),
        ('furn_dining_table', -1.5, 4.6, 0.0, N),
        ('furn_plastic_chair', -1.5, 3.62, 0.0, N), ('furn_plastic_chair_green', -1.5, 5.58, 0.0, S_),
        ('furn_plastic_chair_green', -2.48, 4.6, 0.0, E), ('furn_plastic_chair', -0.52, 4.6, 0.0, W),
        # The bedroom, a bookcase by its door.
        ('furn_shelves', -6.65, 0.2, 0.0, W),
        ('furn_bed', -8.2, fy0 + 1.03, 0.0, N), ('furn_nightstand', -9.25, fy0 + 0.22, 0.0, N),
        ('furn_wardrobe', ix0 + 0.57, 1.2, 0.0, E), ('furn_commode', -6.76, -1.0, 0.0, W),
        # The small things: tea glasses left out, fruit on the table, the kitchen's pots, books, photos, a fan, a
        # suitcase packed and left behind.
        ('furn_tea_set', sit_x, sit_y, sizes['furn_coffee_table'][1], E),
        ('furn_bowl', -1.5, 4.6, sizes['furn_dining_table'][1], N),
        ('furn_pomegranate', -1.55, 4.58, sizes['furn_dining_table'][1] + 0.04, N), ('furn_pomegranate', -1.42, 4.66, sizes['furn_dining_table'][1] + 0.04, E),
        ('furn_cutting_board', -2.45, fy0 + 0.32, 0.9, N), ('furn_jug', -1.0, fy0 + 0.3, 0.9, N),
        ('furn_enamel_pot', -0.36, -0.5, 0.92, W), ('furn_brass_pot', -0.36, 0.55, 0.9, W),
        ('furn_books', -6.76, -1.0, sizes['furn_commode'][1], W),
        ('furn_photo', -7.1, front + 0.3, sizes['furn_tv_cabinet'][1], N), ('furn_cassette', -8.9, front + 0.35, sizes['furn_tv_cabinet'][1], N),
        ('furn_picture2', -0.08, 4.6, 1.6, W),
        ('furn_ceiling_fan', -8.2, -0.4, c - f - sizes['furn_ceiling_fan'][1], N),
        ('furn_basket', ix0 + 0.45, iy1 - 1.05, 0.0, E),   # between the plant and the side table
        ('furn_suitcase', -7.7, 0.68, 0.0, N),
        # Filling the bare walls (matthew: "still a lot of deadspace"): a plant by the dining chairs (the party wall's
        # stretch nearer the kitchen stays bare: the rocket blows it in, PARTY_BREACH), a picture between the window and
        # the console, frames either side of the TV, a picture over the floor lamp; in the bedroom a picture over the
        # bed, a print on its front wall, the laundry basket; a hall table under a mirror; fruit on the counter. (No more
        # photos or books: each is a press-E line with one id.)
        ('furn_plant', -0.45, 5.6, 0.0, W),
        ('furn_picture2', -6.05, iy1 - 0.02, 1.6, S_),   # (a picture, not a bookcase: the way past the armchair runs here)
        ('furn_picture', -9.0, front + 0.072, 1.55, N), ('furn_picture', -7.0, front + 0.072, 1.55, N),
        ('furn_picture2', ix0 + 0.02, 3.35, 1.8, E),
        ('furn_picture', -8.2, fy0 + 0.012, 1.95, N),
        ('furn_picture', -7.9, front - 0.072, 1.5, S_),
        ('furn_basket', -8.15, 2.1, 0.0, S_),
        ('furn_side_table', -5.0, 1.15, 0.0, N), ('furn_bowl', -5.0, 1.15, sizes['furn_side_table'][1], N),
        ('furn_mirror', -5.0, 0.935, 1.35, N),
        ('furn_bowl', -1.35, fy0 + 0.3, 0.9, N), ('furn_pomegranate', -1.4, fy0 + 0.28, 0.94, N), ('furn_pomegranate', -1.29, fy0 + 0.33, 0.94, E),
    ]
    pc.furniture = []
    for name, x, y, z, face in pieces:
        w, h, d = sizes[name]
        # (the level gives the solid ones their own boxes, tagged Furniture: walking into one doesn't vault it)
        pc.furniture.append([name, x, y, f + z, face[0], face[1], int(name in FLOOR_PIECES)])
        print(f'[city] piece {name} {x:.3f} {y:.3f} {z:.3f} {face[0]} {face[1]}', flush=True)   # (Art/flat_plan.py draws the plan from these)
        if name in LOOKS:   # something to look at: press E there (Interactables.cs)
            words, line, lid = LOOKS[name]
            hw, hd = (w / 2, d / 2) if face[1] else (d / 2, w / 2)
            pc.things.append(dict(box=[x - hw, x + hw, y - hd, y + hd, f + z, f + z + h], solid=False, hidden=True,
                                  tag=name, use=words, useSay=line, useSayId=lid))

    # Finishing (matthew: "the flat looking unfinished"): skirting boards along the walls, a plaster cornice under the
    # ceiling, wooden frames, a sill and casements in the window, a frame round the balcony door, fronts, seams and
    # handles on the kitchen units and a hood over the stove, a bedside lamp (always on: the bedroom was near black) and
    # lamps in the hall and kitchen on the living room's switch. Drawn only, none of it solid: the step-up margins are
    # millimetres, so 2 cm of skirting would catch him on every wall. (The ceilings' plaster comes after the copies:
    # the north flat's comes down.)
    TRIM, CORNICE, PAINT = lin('4a3426'), lin('e4ddd0'), lin('efe9de')
    def run_x(y, x0, x1, side, gaps=(), z0=None, z1=None, deep=0.015, colour=TRIM):
        """A strip along x on the wall face at y (side +1: the room is at +y), z0..z1 (default: a 10 cm skirting)."""
        z0 = f if z0 is None else z0; z1 = f + 0.1 if z1 is None else z1
        edges = [x0] + [v for g in sorted(gaps) for v in g] + [x1]
        for a, b in zip(edges[::2], edges[1::2]):
            if b - a > 0.02: pc.add(box(a, b, *sorted((y, y + side * deep)), z0, z1), colour)
    def run_y(x, y0, y1, side, gaps=(), z0=None, z1=None, deep=0.015, colour=TRIM):
        z0 = f if z0 is None else z0; z1 = f + 0.1 if z1 is None else z1
        edges = [y0] + [v for g in sorted(gaps) for v in g] + [y1]
        for a, b in zip(edges[::2], edges[1::2]):
            if b - a > 0.02: pc.add(box(*sorted((x, x + side * deep)), a, b, z0, z1), colour)
    balc = (door_x - 1.3, door_x + 1.3)
    # each wall face: (along x?, where, from, to, the room's side, its doorways)
    faces = [(True, iy1, ix0, -0.06, -1, (balc,)),                          # the front
             (False, ix0, fy0, iy1, 1, ()),                                 # the outer side (bedroom, living room)
             (False, -0.06, 1.75, iy1, -1, ()),                             # the party wall, past the fridge
             (True, fy0, ix0, -6.46, 1, ()),                                # the bedroom's back
             (True, front - 0.06, ix0, -6.34, -1, ()), (True, front + 0.06, ix0, -6.34, 1, ()),   # the bedroom's front wall
             (False, -6.46, fy0, front, -1, ((1.09, 2.31),)), (False, -6.34, 0.92, front, 1, ((1.09, 2.31),)),
             (True, 0.92, -6.34, -4.36, 1, ()),                             # the bathroom's front, in the hall
             (False, -4.36, fy0, 0.92, 1, ((-0.72, 0.12),)),                # its side, its door
             (False, -2.96, fy0, 0.0, -1, ()), (False, -2.84, fy0 + 0.6, 0.0, 1, ())]   # the kitchen's side wall
    for along_x, at, a, b, side, gaps in faces:
        run = run_x if along_x else run_y
        run(at, a, b, side, gaps)                                                       # skirting
        grit(pc, along_x, at + side * 0.015, a, b, side, f + 0.005, gaps)               # sand along it
        run(at, a, b, side, (), c - 0.07, c, 0.025, CORNICE)                          # the cornice: two steps
        run(at, a, b, side, (), c - 0.035, c, 0.055, CORNICE)
    # The window (1.6 m, from 0.9 m up) and the balcony door: architraves round them on the room's face, the window's
    # sill board, its two casements (frames, a mullion and a transom; no glass: the kit has no see-through colour).
    wx0, wx1, wz0, wz1 = -7.3875 - 0.8, -7.3875 + 0.8, f + 0.9 * sk, f + 2.4 * sk
    for x0, x1, z0, z1 in ((wx0, wx1, wz0, wz1), (balc[0], balc[1], f, f + 2.4 * sk)):
        run_x(iy1, x0 - 0.08, x0, -1, (), z0, z1 + 0.08, 0.02, PAINT)
        run_x(iy1, x1, x1 + 0.08, -1, (), z0, z1 + 0.08, 0.02, PAINT)
        run_x(iy1, x0 - 0.08, x1 + 0.08, -1, (), z1, z1 + 0.08, 0.02, PAINT)
        pc.add(box(x0, x1, iy1, iy1 + 0.03, z1 - 0.03, z1), PAINT)                    # the reveal's head lining
        for x in (x0, x1 - 0.03): pc.add(box(x, x + 0.03, iy1, iy1 + 0.2, z0, z1), PAINT)   # and its sides
    pc.add(box(wx0 - 0.12, wx1 + 0.12, iy1 - 0.07, iy1 + 0.2, wz0 - 0.03, wz0), PAINT)   # the sill
    cy0, cy1 = iy1 + 0.17, iy1 + 0.22                    # the casements, in the wall's depth
    wt = wz0 + (wz1 - wz0) * 0.68 - 0.25                 # (the shutter's box fills the top 25 cm)
    for x0, x1, z0, z1 in ((wx0, wx1, wz0, wz0 + 0.05), (wx0, wx1, wz1 - 0.3, wz1 - 0.25), (wx0, wx0 + 0.05, wz0, wz1 - 0.25),
                           (wx1 - 0.05, wx1, wz0, wz1 - 0.25), (-7.3875 - 0.03, -7.3875 + 0.03, wz0, wz1 - 0.25), (wx0, wx1, wt, wt + 0.045)):
        pc.add(box(x0, x1, cy0, cy1, z0, z1), PAINT)
    pc.add(box(balc[0], balc[1], iy1 - 0.02, iy1 + 0.25, f, f + 0.02), TRIM)              # the balcony door's threshold
    # The kitchen units: a plinth, door seams and handles on the base units, the wall cupboards' doors, a hood.
    seam, handle = lin('2e2016'), METAL
    for y, x0, x1 in ((fy0 + 0.6, kx0, -0.06),):
        pc.add(box(x0, x1, y, y + 0.01, f, f + 0.1), seam)                                 # the plinth
        for i in range(1, int((x1 - x0) / 0.6) + 1):
            xs = x0 + i * 0.6
            if xs < x1 - 0.1: pc.add(box(xs - 0.004, xs + 0.004, y, y + 0.006, f + 0.1, f + 0.84), seam)
        for i in range(int((x1 - x0) / 0.6)):
            xs = x0 + i * 0.6 + 0.3
            if not -0.7 < xs < -0.05: pc.add(box(xs - 0.08, xs + 0.08, y, y + 0.025, f + 0.76, f + 0.78), handle)
    pc.add(box(-0.67, -0.66, fy0 + 0.6, 1.0, f, f + 0.1), seam)                            # the stove side's plinth
    for i in range(1, int((-0.06 - kx0) / 0.45) + 1):                                       # the wall cupboards' doors
        xs = kx0 + i * 0.45
        if xs < -0.1: pc.add(box(xs - 0.004, xs + 0.004, fy0 + 0.35, fy0 + 0.356, f + 1.52, f + 2.18), seam)
    for i in range(int((-0.06 - kx0) / 0.45)):
        xs = kx0 + i * 0.45 + (0.39 if i % 2 == 0 else 0.06)
        pc.add(box(xs - 0.006, xs + 0.006, fy0 + 0.35, fy0 + 0.375, f + 1.54, f + 1.66), handle)
    pc.add(box(-0.66, -0.06, -0.62, -0.1, f + 1.62, f + 1.72), METAL)                      # the hood over the stove
    pc.add(box(-0.46, -0.26, -0.46, -0.26, f + 1.72, c), METAL)                              # and its flue
    # Lamps: a brass lamp with a cream shade on the nightstand (always on); a pendant in the hall and the kitchen.
    ns = f + sizes['furn_nightstand'][1]
    lx, ly = -9.25, fy0 + 0.22
    pc.add(box(lx - 0.07, lx + 0.07, ly - 0.07, ly + 0.07, ns, ns + 0.03), BRASS)
    pc.add(bar((lx, ly, ns + 0.03), (lx, ly, ns + 0.32), 0.012), BRASS)
    pc.add(hull([(lx + 0.13 * math.cos(a) * r, ly + 0.13 * math.sin(a) * r, ns + z) for a in [i * math.pi / 4 for i in range(8)]
                 for r, z in ((1.0, 0.26), (0.7, 0.46))]), lin('e8d9b4'))
    pc.things.append(dict(light=[lx, ly, ns + 0.36], color='#FFC98A', intensity=0.9, radius=3.6))
    for px, py in ((-3.66, -0.2), (-1.5, -0.4)):                                             # the hall's, the kitchen's
        pc.add(bar((px, py, c), (px, py, c - 0.45), 0.008), METAL)
        pc.add(hull([(px + 0.17 * math.cos(a) * r, py + 0.17 * math.sin(a) * r, c + z) for a in [i * math.pi / 4 for i in range(8)]
                     for r, z in ((0.35, -0.42), (1.0, -0.62))]), lin('d8cfbc'))
        pc.things.append(dict(light=[px, py, c - 0.7], color='#FFD9A0', intensity=1.1, radius=4.2, toggledBy='lights'))
    # The lived-in clutter (matthew: "still a lot of deadspace"), drawn only like the finishing: a floor lamp in the
    # living room's corner (on the switch), magazines and a paperback on the tables, a runner down the hall, coats on
    # hooks by the front door with shoes and a bag under them, mugs, a dish rack, a kettle and a mat in the kitchen, a
    # bedside rug, boxes on the wardrobe and a stack of them in the bedroom's corner.
    CARD, CLOTH, PAPER = lin('a8835a'), lin('3e4a3c'), lin('d9d2c0')
    lx, ly = ix0 + 0.25, 3.35                                                               # the floor lamp
    pc.add(hull([(lx + 0.16 * math.cos(a), ly + 0.16 * math.sin(a), f + z) for a in [i * math.pi / 4 for i in range(8)] for z in (0, 0.03)]), BRASS)
    pc.add(bar((lx, ly, f + 0.03), (lx, ly, f + 1.45), 0.014), BRASS)
    pc.add(hull([(lx + 0.24 * math.cos(a) * r, ly + 0.24 * math.sin(a) * r, f + z) for a in [i * math.pi / 4 for i in range(8)]
                 for r, z in ((1.0, 1.35), (0.65, 1.68))]), lin('e8d9b4'))
    pc.things.append(dict(light=[lx, ly, f + 1.5], color='#FFC98A', intensity=0.9, radius=4.0, toggledBy='lights'))
    ct = f + sizes['furn_coffee_table'][1]                                                  # magazines on the coffee table
    pc.add(box(sit_x - 0.72, sit_x - 0.42, sit_y - 0.62, sit_y - 0.4, ct, ct + 0.012), lin('b0463a'))
    pc.add(box(sit_x - 0.7, sit_x - 0.44, sit_y - 0.58, sit_y - 0.38, ct + 0.012, ct + 0.022), lin('3f6d8c'))
    st = f + sizes['furn_side_table'][1]                                                    # a paperback on the side table
    pc.add(box(ix0 + 0.12, ix0 + 0.3, sit_y - side_y - 0.1, sit_y - side_y + 0.03, st, st + 0.03), lin('6a7f4e'))
    pc.add(box(-3.95, -3.35, fy0 + 0.3, 0.7, f, f + 0.012), RUG_EDGE)                         # the hall's runner
    pc.add(box(-3.88, -3.42, fy0 + 0.37, 0.63, f + 0.012, f + 0.018), RUG)
    pc.add(box(-3.0, -2.96, -1.65, -0.55, f + 1.62, f + 1.72), WOOD_DARK)                     # the coat hooks' board
    for i, (y, col) in enumerate(((-1.5, lin('2f3540')), (-1.18, lin('6b4a32')), (-0.86, CLOTH))):
        pc.add(bar((-3.0, y, f + 1.68), (-3.07, y, f + 1.7), 0.008), BRASS)
        pc.add(hull([(-3.06 + dx, y + dy, f + z) for dx, dy, z in ((0, -0.1, 1.68), (0, 0.1, 1.68), (-0.14, -0.22, 0.95 + 0.1 * i),
                     (-0.14, 0.22, 0.95 + 0.1 * i), (-0.02, -0.2, 0.95 + 0.1 * i), (-0.02, 0.2, 0.95 + 0.1 * i), (-0.12, 0, 1.6))]), col)
    pc.add(box(-3.28, -2.98, -1.6, -0.6, f, f + 0.03), WOOD_DARK)                            # shoes on a rack
    for i, y in enumerate((-1.5, -1.3, -1.0, -0.8)):
        pc.add(box(-3.26, -3.0, y - 0.05, y + 0.05, f + 0.03, f + 0.1), lin('2a2420') if i % 2 else lin('5a3a26'))
    pc.add(hull([(-3.05 + dx, -0.35 + dy, f + z) for dx in (-0.12, 0.0) for dy in (-0.2, 0.2) for z in (0.0, 0.32)]), lin('4a5562'))   # a bag
    ft = f + 0.9                                                                            # the kitchen counter's top
    for x, col in ((-2.08, lin('e8e2d4')), (-1.96, lin('7a8fa6'))):                           # mugs
        pc.add(hull([(x + 0.04 * math.cos(a), fy0 + 0.42 + 0.04 * math.sin(a), ft + z) for a in [i * math.pi / 4 for i in range(8)] for z in (0, 0.1)]), col)
    pc.add(box(-1.88, -1.58, fy0 + 0.08, fy0 + 0.38, ft, ft + 0.02), METAL)                    # the dish rack and its plates
    for i in range(4):
        x = -1.84 + i * 0.065
        pc.add(box(x, x + 0.012, fy0 + 0.1, fy0 + 0.36, ft + 0.02, ft + 0.25), lin('ece8de'))
    pc.add(hull([(-0.36 + 0.1 * math.cos(a) * r, -0.3 + 0.1 * math.sin(a) * r, ft + z) for a in [i * math.pi / 4 for i in range(8)]
                 for r, z in ((1.0, 0.04), (1.0, 0.18), (0.5, 0.26))]), lin('b8bcc0'))             # the kettle, by the pot on the stove
    pc.add(box(-2.0, -1.2, fy0 + 0.66, fy0 + 1.12, f, f + 0.01), lin('6a5a46'))                # a mat at the sink
    pc.add(box(-7.36, -7.1, -1.6, -0.1, f, f + 0.012), lin('c9b48a'))                          # a rug at the bedside
    wt_ = f + sizes['furn_wardrobe'][1]                                                     # boxes on the wardrobe
    pc.add(box(ix0 + 0.1, ix0 + 0.6, 0.45, 1.0, wt_, wt_ + 0.32), CARD)
    pc.add(box(ix0 + 0.15, ix0 + 0.55, 1.1, 1.55, wt_, wt_ + 0.24), lin('9a7650'))
    pc.add(box(ix0 + 0.12, ix0 + 0.5, 1.15, 1.5, wt_ + 0.24, wt_ + 0.4), CARD)
    pc.add(box(-7.92, -7.55, 1.95, 2.32, f, f + 0.35), CARD)                                 # boxes by the bedroom's front wall
    pc.add(box(-7.89, -7.58, 1.99, 2.29, f + 0.35, f + 0.58), lin('9a7650'))

    # Things to press E at (Interactables.cs). A door is its leaf (a level box: it swings "swing" degrees about +y on its
    # "hinge" end, + = from +x round to +y here) and its handle (same tag, turns with it).
    def door_leaf(tag, x0, x1, y0, y1, words, swing, hinge, knob):
        pc.things.append(dict(box=[x0, x1, y0, y1, f, f + DH - 0.01], color='#5A4232', tag=tag, use=words, swing=swing, hinge=hinge))
        kx, ky = knob
        pc.things.append(dict(box=[kx - 0.04, kx + 0.04, ky - 0.04, ky + 0.04, f + 1.0, f + 1.06], color='#B08A48', solid=False, tag=tag))
    # Your front door stands open into the hall, flat to the bathroom's wall; it swings shut across its doorway.
    dx0, dx1 = door
    door_leaf('FrontDoor', dx0 + 0.005, dx0 + 0.05, fy0, fy0 + dx1 - dx0 - 0.04, 'close the door', -90, 'min', (dx0 + 0.07, fy0 + 1.1))
    # The bedroom's door is shut; it swings open into the bedroom.
    door_leaf('BedroomDoor', -6.4225, -6.3775, 1.16, 2.24, 'open the door', 90, 'min', (-6.32, 2.1))
    # The light switch by the kitchen, on the party wall: the chandelier over the sofas.
    pc.things.append(dict(box=[-0.09, -0.06, 4.08, 4.18, f + 1.2, f + 1.32], color='#E8E2D4', solid=False, tag='LightSwitch',
                          use='turn on the lights', toggles='lights'))
    pc.things.append(dict(light=[sit_x, sit_y, c - 0.75], color='#FFD9A0', intensity=1.6, radius=6.5, toggledBy='lights'))
    # A note left on the coffee table by the tea glasses: "note" opens it as a page to read (Hud.DrawNote).
    table_top = f + sizes['furn_coffee_table'][1]
    pc.things.append(dict(box=[sit_x + 0.36, sit_x + 0.64, sit_y + 0.2, sit_y + 0.4, table_top, table_top + 0.015], color='#EDE6D3',
                          solid=False, tag='Note_Flat', use='read the note', note=FLAT_NOTE))
    # The TV: its screen lights up, flickering blue on the room.
    tv_top = f + sizes['furn_tv_cabinet'][1]
    screen_y = front + 0.36 + sizes['furn_tv'][2] / 2
    pc.things.append(dict(box=[-8.0 - 0.33, -8.0 + 0.33, front + 0.1, screen_y, tv_top, tv_top + sizes['furn_tv'][1]], solid=False,
                          hidden=True, tag='TV', use='turn on the TV', toggles='tv', useSay='Just static. Every channel.', useSayId='Flat.tv'))
    pc.things.append(dict(box=[-8.2, -7.8, screen_y, screen_y + 0.015, tv_top + 0.1, tv_top + 0.42], color='#A8CCF0', solid=False,
                          tag='TVScreen', toggledBy='tv'))
    pc.things.append(dict(light=[-8.0, screen_y + 0.5, tv_top + 0.3], color='#8FB8FF', intensity=0.9, radius=4.0, flicker=0.25, toggledBy='tv'))

    # The north flat: everything since `marks` again, mirrored across the party wall (x -> -x). Its things get their
    # own tags and groups (a door swings every box with its tag); not the note, and its front door is its own, below.
    flip = Matrix.Scale(-1, 4, (1, 0, 0))
    hx0, hx1, hy0, hy1 = NORTH_HOLE
    # your flat alone (copied again below; its solids copied now: north_collapse's carves reorder pc.boxes)
    own = len(pc.parts), [list(b) for b in pc.boxes[marks[1]:]], len(pc.things), list(pc.furniture)
    for o, colour in pc.parts[marks[0]:]:
        me = o.data.copy(); me.transform(flip @ o.matrix_world)
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.reverse_faces(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        pc.add(link(me), colour)   # (on the floor the rocket brings down too: north_blast's plug takes it out with the floor)
    for x0, x1, y0, y1, z0, z1 in pc.boxes[marks[1]:len(pc.boxes)]:
        pc.solid(-x1, -x0, y0, y1, z0, z1)
    for t in pc.things[marks[2]:len(pc.things)]:
        if t.get('tag') in ('FrontDoor', 'Note_Flat'): continue
        t = dict(t)
        if 'box' in t: x0, x1, *rest = t['box']; t['box'] = [-x1, -x0, *rest]
        if 'light' in t: t['light'] = [-t['light'][0], *t['light'][1:]]
        if 'swing' in t: t['swing'] = -t['swing']   # (its doors' leaves run along y: the hinge end stays)
        if 'tag' in t: t['tag'] = 'North' + t['tag']
        for g in ('toggles', 'toggledBy'):
            if g in t: t[g] += '_north'
        pc.things.append(t)
    pc.furniture += [[n, -x, y, z, -fx, fy, s] for n, x, y, z, fx, fy, s in pc.furniture]
    north = {o for o, _ in pc.parts[own[0]:]}          # the north flat's own parts (the rocket's blast takes some)
    # Its front door is shut: hinged at its far end, it swings open into its hall, flat to its bathroom's wall (where
    # yours stands). Its number plate, on the corridor's side, turns with it.
    nx0, nx1 = ndoor
    door_leaf('NorthDoor', nx0 + 0.005, nx1 - 0.005, cf - 0.03, cf + 0.02, 'open the door', -90, 'max', (nx0 + 0.12, cf - 0.07))
    pc.things.append(dict(box=[nx0 + 0.08, nx0 + 0.16, cf + 0.02, cf + 0.1, f + 1.0, f + 1.06], color='#B08A48', solid=False, tag='NorthDoor'))
    pc.things.append(dict(box=[3.55, 3.65, cf - 0.045, cf - 0.03, f + 1.9, f + 2.0], color='#B08A48', solid=False, tag='NorthDoor'))
    north_collapse(pc, fz, f, c, f1, ix1, iy1, ym, DH, sizes, door_x)

    # The first storey's north flat, the one you fall into: your flat again, the right way round (matthew: not the
    # mirrored copy, "the weird flipped 2nd floor"), moved across the party wall (ndx: your outer wall to the party
    # wall's north face) and two storeys down (after north_collapse, which carves its room out of the solid building).
    # Its sofa is on the party wall, its kitchen on the outer wall, its window and balcony door moved across with it
    # (building() opens the front there on this storey). Its things are tagged "Below...". Over the rocket's shaft its
    # ceiling is open; its front door was blown in: an empty doorway onto its corridor.
    c1, dz = fz(2), f1 - f
    ndx = north_dx(X0, WALL)
    down = Matrix.Translation((ndx, 0, dz))
    for o, colour in pc.parts[marks[0]:own[0]]:
        me = o.data.copy(); me.transform(down @ o.matrix_world)
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        if max(zs) > c1 - 0.3 and min(xs) < hx1 and max(xs) > hx0 and min(ys) < hy1 and max(ys) > hy0:
            if hx0 <= min(xs) and max(xs) <= hx1 and hy0 <= min(ys) and max(ys) <= hy1: continue
            pc.add(cut(link(me), [box(hx0, hx1, hy0, hy1, c1 - 0.35, c1 + 0.1)]), colour)
            continue
        pc.add(link(me), colour)
    for x0, x1, y0, y1, z0, z1 in own[1]:
        pc.solid(x0 + ndx, x1 + ndx, y0, y1, z0 + dz, z1 + dz)
    for t in pc.things[marks[2]:own[2]]:
        if t.get('tag') in ('FrontDoor', 'Note_Flat'): continue
        t = dict(t)
        if 'box' in t: x0, x1, y0, y1, z0, z1 = t['box']; t['box'] = [x0 + ndx, x1 + ndx, y0, y1, z0 + dz, z1 + dz]
        if 'light' in t: t['light'] = [t['light'][0] + ndx, t['light'][1], t['light'][2] + dz]
        if 'tag' in t: t['tag'] = 'Below' + t['tag']
        for g in ('toggles', 'toggledBy'):
            if g in t: t[g] += '_below'
        pc.things.append(t)
    pc.furniture += [[n, x + ndx, y, z + dz, fx, fy, s] for n, x, y, z, fx, fy, s in own[3]]
    bdoor = (door[0] + ndx, door[1] + ndx)             # its front door where yours is, moved across
    for x0, x1 in ((0.06, bdoor[0]), (bdoor[1], ix1)):  # its corridor's front wall, the doorway empty
        pc.add(box(x0, x1, cf - 0.06, cf + 0.06, f1, c1), PLASTER); pc.solid(x0, x1, cf - 0.06, cf + 0.06, f1, c1)
    pc.add(box(*bdoor, cf - 0.06, cf + 0.06, f1 + DH, c1), PLASTER)
    for x0, x1 in ((bdoor[0] - 0.06, bdoor[0]), (bdoor[1], bdoor[1] + 0.06)):
        pc.add(box(x0, x1, cf - 0.1, cf + 0.1, f1, f1 + DH), WOOD_DARK)
    pc.add(box(0.06, ix1, ym + 0.06, cf - 0.06, f1, f1 + 0.004), CORRIDOR_FLOOR)
    grit(pc, True, ym + 0.06, 0.06, ix1, 1, f1 + 0.004); grit(pc, True, cf - 0.06, 0.06, ix1, -1, f1 + 0.004, (bdoor,))

    # The rest of the first storey, laid out as yours: the corridor the block's whole width (the stairs' doorway, the lift,
    # the two flats' doors) and the south flat, your flat again (not mirrored: the same rooms under yours), lived in and
    # left, its door standing open. Its things are tagged "Low...". (Carved first: the building is solid below yours.)
    pc.carve(ix0, ix1, ym + 0.06, cf - 0.06, f1, c1)
    pc.carve(ix0, -0.06, cf - 0.06, iy1, f1, c1)
    pc.carve(*stair_door, ym - 0.06, ym + 0.06, f1, f1 + DH)
    pc.carve(*door, cf - 0.06, cf + 0.06, f1, f1 + DH)
    for x0, x1 in ((ix0, stair_door[0]), (stair_door[1], -SW - 0.15), (SW + 0.15, ix1)):   # the corridor's back wall
        g = lift if x0 == ix0 else None
        for a, b in ([(x0, g[0]), (g[1], x1)] if g else [(x0, x1)]):
            pc.add(box(a, b, ym - 0.06, ym + 0.06, f1, c1), PLASTER); pc.solid(a, b, ym - 0.06, ym + 0.06, f1, c1)
    pc.add(box(*stair_door, ym - 0.06, ym + 0.06, f1 + DH, c1), PLASTER)
    pc.add(box(*lift, ym - 0.06, ym + 0.06, f1 + DH, c1), PLASTER); pc.solid(*lift, ym - 0.06, ym + 0.06, f1, c1)
    for x0, x1 in ((lift[0], (lift[0] + lift[1]) / 2), ((lift[0] + lift[1]) / 2, lift[1])):   # the lift's two steel leaves
        pc.add(box(x0 + 0.01, x1 - 0.01, ym + 0.06, ym + 0.09, f1, f1 + DH), LIFT)
    pc.add(box(lift[1] + 0.15, lift[1] + 0.27, ym + 0.06, ym + 0.09, f1 + 1.0, f1 + 1.25), METAL)
    for x0, x1 in ((ix0, door[0]), (door[1], -0.06)):  # its front wall on the south side, your door's doorway in it
        pc.add(box(x0, x1, cf - 0.06, cf + 0.06, f1, c1), PLASTER); pc.solid(x0, x1, cf - 0.06, cf + 0.06, f1, c1)
    pc.add(box(*door, cf - 0.06, cf + 0.06, f1 + DH, c1), PLASTER)
    for x0, x1 in ((door[0] - 0.06, door[0]), (door[1], door[1] + 0.06)):
        pc.add(box(x0, x1, cf - 0.1, cf + 0.1, f1, f1 + DH), WOOD_DARK)
    pc.add(box(ix0, 0.06, ym + 0.06, cf - 0.06, f1, f1 + 0.004), CORRIDOR_FLOOR)
    grit(pc, True, ym + 0.06, ix0, -0.06, 1, f1 + 0.004, (stair_door, lift)); grit(pc, True, cf - 0.06, ix0, -0.06, -1, f1 + 0.004, (door,))
    pc.add(box(-0.06, 0.06, fy0, iy1, f1, c1), PLASTER); pc.solid(-0.06, 0.06, fy0, iy1, f1, c1)   # the wall between the flats
    lift_dz = Matrix.Translation((0, 0, dz))
    for o, colour in pc.parts[marks[0]:own[0]]:
        me = o.data.copy(); me.transform(lift_dz @ o.matrix_world)
        pc.add(link(me), colour)
    for x0, x1, y0, y1, z0, z1 in own[1]:
        pc.solid(x0, x1, y0, y1, z0 + dz, z1 + dz)
    for t in pc.things[marks[2]:own[2]]:
        if t.get('tag') in ('Note_Flat', 'Pillows'): continue   # (the note and the pillows are upstairs' story)
        t = dict(t)
        if 'box' in t: x0, x1, y0, y1, z0, z1 = t['box']; t['box'] = [x0, x1, y0, y1, z0 + dz, z1 + dz]
        if 'light' in t: t['light'] = [t['light'][0], t['light'][1], t['light'][2] + dz]
        if 'tag' in t: t['tag'] = 'Low' + t['tag']
        for g in ('toggles', 'toggledBy'):
            if g in t: t[g] += '_low'
        pc.things.append(t)
    pc.furniture += [[n, x, y, z + dz, fx, fy, s] for n, x, y, z, fx, fy, s in own[3]]
    # The ceilings' plaster (finishing: the bare slab read dark brown): pale, under each of the four flats' ceilings; not
    # where the north flat's comes down (north_blast's own pieces) nor over the shaft it opens in the flat below.
    CEIL = lin('ece6da')
    for x0, x1, zc, holes in ((ix0, -0.06, c, ()), (0.06, ix1, c, ((0.3, 5.55, 3.0, iy1),)),
                              (ix0, -0.06, c1, ()), (0.06, ix1, c1, ((hx0, hx1, hy0, hy1),))):
        o = box(x0, x1, fy0, iy1, zc - 0.012, zc - 0.002)
        if holes: cut(o, [box(a, b, y0_, y1_, zc - 0.1, zc + 0.1) for a, b, y0_, y1_ in holes])
        pc.add(o, CEIL)
    north_blast(pc, fz, f, c, Y1, WALL, -door_x, sk, sizes, north, front)
    flat_blast(pc, fz, k, f, c, X0, Y1, WALL, sk, sizes, door_x, up)
    tower_floors(pc, fz, ix0, ix1, iy0, iy1, ym, cf, fy0, DH, stair_door, lift, door, ndoor, door_x, sizes)
    # The balcony doors of the flats below yours you can walk in (the shell cuts them on every storey): open onto their
    # balconies (building() keeps those clear), not walled by the solid storeys under yours.
    for bx, j in ((door_x, 1), (door_x + ndx, 1), (door_x, 2)):   # (the first storey's north one: its flat moved across)
        pc.carve(bx - 1.3, bx + 1.3, iy1, Y1 + 0.06, fz(j) + 0.3, fz(j) + 0.3 + 2.4 * sk)
    pc.inside = (-3.2, 5.6, f)


def tilted(b, hinge, axis, deg):
    """A box b (x0, x1, y0, y1, z0, z1) turned deg about the Blender axis ('x', 'y' or 'z') through hinge, as a level
    "After" piece: (the box, unturned, round where its middle went; and its "tilt"). The level is Blender (y, z, x), a
    turn of the axes, so a turn about Blender x is one about the level's z by the same angle, y the level's x, z its y."""
    m = Vector(((b[0] + b[1]) / 2, (b[2] + b[3]) / 2, (b[4] + b[5]) / 2))
    m = Vector(hinge) + Matrix.Rotation(math.radians(deg), 3, axis.upper()) @ (m - Vector(hinge))
    h = [(b[1] - b[0]) / 2, (b[3] - b[2]) / 2, (b[5] - b[4]) / 2]
    tilt = {'x': [0, 0, deg], 'y': [deg, 0, 0], 'z': [0, deg, 0]}[axis]
    return [m.x - h[0], m.x + h[0], m.y - h[1], m.y + h[1], m.z - h[2], m.z + h[2]], dict(tilt=[round(t, 2) for t in tilt])


def north_blast(pc, fz, f, c, Y1, WALL, B, sk, sizes, north, front):
    """The rocket's blast (Game/Crumbling.Events.cs RunNorthFlatRocket). It strikes the north flat's balcony door (bay
    centre x = B), so everything goes from there: the front wall round the door and the storey over it blows out in a
    ragged oval (stone into the street, plaster into the room), with the two balconies on it; the ceiling over the front
    of the room comes down out of the storey above; the furniture near the door is thrown; the bedroom wall falls.
    Pieces: level boxes grouped "NorthFlatRocket.<Facade|Inner|Balcony|Room|Hurl|Wall|Ceiling>". What it leaves
    (scorch, rebar, heaps of rubble in the flat below) is hidden until then: "NorthFlatRocket.After". north: the north
    flat's own parts; front: where its bedroom's front wall stands."""
    iy1, D = Y1 - WALL, Y1 + 1.15                     # the wall's inside face; the balconies' outer edge
    f5, door_h = c + 0.3, 2.4 * sk                    # the storey over's floor; a balcony door's height
    storey_h = fz(1) - fz(0)
    H = Vector((B, iy1 - 0.2, f + 1.2))               # where the front blows out: just inside the door
    # The rocket: in through the living room's window (bay 3, x = 3B), across the room past you (you stand in
    # NorthFlatRocketZone, it passes ~1.5 m off), into the party wall by the kitchen (PARTY_BREACH: flat_blast). One
    # blast there: it breaches the wall into your flat and vents out through the front round the balcony door.
    I = Vector((0.15, (PARTY_BREACH[0] + PARTY_BREACH[1]) / 2, f + 1.8))   # (at head height: it whips past his face)
    P = Vector((3 * B, iy1, f + 1.65 * sk))           # the window's middle, on its inside face
    aim = (P - I).normalized()
    for y in (iy1, Y1):                                # it comes in through the window, clear of its sides, sill and head
        q = I + aim * ((y - I.y) / aim.y)
        assert abs(q.x - 3 * B) < 0.7 and f + 0.9 * sk + 0.1 < q.z < f + 2.4 * sk - 0.1, f'the rocket misses the window: {q}'
    rng = random.Random(703)
    SOOT = ('#4A4038', '#62574B', '#7D7162')         # (soot, not black: the lighting darkens it)
    # Half the tower comes down after the blast (the user: "i want half the building to collapse"): the front corner over
    # the flat from the storey over it to the roof, stepped back into the block higher up. Piece.split_out cuts it out of
    # the model along a broken surface (broken_solid: faceted, jagged, never a plane) as one model of its own,
    # NorthFlatRocket.Collapse, which Crumbling drops into the street. (Each step a little over a floor: the break's dips
    # bite into the slab under it, not through it.)
    # Storey by storey, each floor broken off at its own depth (the photos: the cut face is shelves, never one plane).
    crng, TOWER_CORNER, EDGES = random.Random(705), [], []
    for k in range(5, 11):
        z0 = (f5 if k == 5 else fz(k) + 0.3) + 0.35
        z1 = fz(k + 1) + 0.65 if k < 10 else 60.0
        a, b, c3, d, e, g = (crng.uniform(-0.9, 0.9) for _ in range(6))
        TOWER_CORNER.append((1.5 + a, 10.6, -4.0 + b, 10.6, z0, z1))
        EDGES.append((k, z0 - 0.35, 1.5 + a, -4.0 + b))                  # (where this floor's slab broke: x, from y on)
        if k >= 6:
            TOWER_CORNER += [(1.5 + a, 10.6, -10.6, -4.0 + b, z0, z1), (0.2 + c3, 1.5 + a, -6.0 + d, 10.6, z0, z1)]
            EDGES[-1] = (k, z0 - 0.35, 0.2 + c3, -6.0 + d)
        if k == 6:
            TOWER_CORNER.append((-3.6 + e, 0.2 + c3, 2.0 + g, 10.6, z0, z1))
            EDGES.append((k, z0 - 0.35, -3.6 + e, 2.0 + g))
        if k >= 7:                                      # the top storeys (7, 8) and the roof go whole: the skyline drops
            TOWER_CORNER.append((-10.6, 10.6, -10.6, 10.6, z0, z1))
            EDGES.pop()                                 # (no slab edge left to hang bars from)
    pc.chunk = TOWER_CORNER
    pc.chunk_thing = dict(turn=3, group='NorthFlatRocket.Collapse', solid=False, surface='none', color='#FFFFFF')
    # What the blast takes is cut out of the model the same way, along ragged outlines (cutters made in Piece.finish), into
    # one model, NorthFlatRocket.Plug: drawn till the blast, so the tower is whole and nothing shows what will go (the
    # user: "make it so you can't tell what goes away before the explosion"). Its level pieces (Facade, Inner, Balcony,
    # Ceiling, Wall, Floor) are only collision till then, and break off as jagged rubble.
    pc.plugs, pc.plug_whole = [], []                    # (cutters, made late; and whole parts that go: (object, colour))
    pc.plug_thing = dict(turn=3, group='NorthFlatRocket.Plug', solid=False, surface='none', color='#FFFFFF')
    pc.plugs.append(lambda: prism(pc.floor_ring, 'z', fz(4) - 0.1, f + 0.3))   # the floor you fall through (building())
    MASONRY = ('Facade', 'Inner', 'Balcony', 'Ceiling', 'Wall')

    def hexc(col): return '#%02X%02X%02X' % tuple(round(max(0.0, min(1.0, v)) ** (1 / 2.2) * 255) for v in col[:3])

    def piece(b, colour, group, solid=True, **kw):
        if group in MASONRY: kw['hidden'] = True              # (the plug is what's seen of it, till it goes)
        if colour == PLASTER: kw.setdefault('style', 'wall')   # shaded by the light alone, as the kit's own walls (not a dark patch)
        t = dict(box=list(b), color=colour if isinstance(colour, str) else hexc(colour), group='NorthFlatRocket.' + group, **kw)
        if not solid: t['solid'] = False
        pc.things.append(t)

    def after(b, colour, **kw): piece(b, colour, 'After', solid=False, hidden=True, **kw)

    def hang(b, hinge, axis, deg, colour, **kw):
        """What it leaves at an angle (a slab off a broken edge, a joist, a dangling balcony): b as it stood, turned deg
        about the Blender axis through hinge (Crumbling.DrawTilted turns the box round its middle; Blender x, y, z are the
        level's z, x, y). Drawing only."""
        tb, tk = tilted(b, hinge, axis, deg)
        if colour not in (METAL, '#3E342A', '#5E5C58'): kw.setdefault('model', 'rubble_chunk')   # (broken masonry, not a box: the user)
        after(tb, colour, **tk, **kw)

    def bounds(o):
        vs = [o.matrix_world @ v.co for v in o.data.vertices]
        return [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]

    def near(lo, hi, at=H): return math.sqrt(sum(max(lo[i] - at[i], 0.0, at[i] - hi[i]) ** 2 for i in range(3)))

    # The front wall round the door, this storey and the one over: cut out of the shell and built again in blocks (two
    # layers where this flat is behind: stone outside, plaster in). Blocks in a rough oval round the door blow out.
    # The gash runs from storey 3 up through storey 6 (the user: "unrecognizable and unrecoverable"): the front wall
    # there is rebuilt in blocks too, and most of it blows out, raggedly.
    LO, HI = 3, 6
    doors = [fz(j) + 0.3 for j in range(LO, HI + 1)]  # each storey's balcony door (they stay open)
    xs = [0.25, 0.7, B - 1.3, B - 0.65, B, B + 0.65, B + 1.3, 4.45, 5.15, 5.9, 6.45]   # (short of the 3B window's frame)
    zs = []
    for fj in doors:
        zs += [fj - 0.3, fj] + [fj + door_h * i / 4 for i in (1, 2, 3, 4)] + [(fj + door_h + fj + storey_h - 0.3) / 2]
    zs.append(fz(HI + 1))
    CX0, CX1, CY0 = 0.3, 5.55, 3.0                    # the ceiling that comes down: from here to the front wall
    # The hole's outline: a ragged oval round the door, bitten and notched (never the blocks' grid). The model's own front
    # wall (windows, balconies and all) inside it is the plug; the blocks are its collision, the ones inside it blowing out.
    gash = jag_oval((xs[0] + xs[-1]) / 2, H.z + 1.6, (xs[-1] - xs[0]) / 2 - 0.25, 6.3, rng, 0.3)
    pc.plugs.append(lambda: prism(gash, 'y', iy1 - 0.03, D + 0.3))
    CEIL = jag_ring([(CX0, CY0), (CX1, CY0), (CX1, iy1 + 0.1), (CX0, iy1 + 0.1)], rng, 0.22)
    pc.plugs.append(lambda: prism(CEIL, 'z', c - 0.6, f5 + 0.02))   # (and what hangs off it)
    pc.carve(xs[0], xs[-1], iy1, Y1 + 0.06, zs[0], zs[-1])
    pc.carve(CX0, CX1, CY0, iy1, c, f5)
    stays, gone = [], set()
    for i, (x0, x1) in enumerate(zip(xs, xs[1:])):
        for j, (z0, z1) in enumerate(zip(zs, zs[1:])):
            r = (((x0 + x1) / 2 - B) / 3.9) ** 2 + (((z0 + z1) / 2 - H.z - 1.6) / 7.0) ** 2   # (how near the hole: the soot)
            goes = inside(gash, (x0 + x1) / 2, (z0 + z1) / 2)
            two = f - 1e-6 <= z0 and z1 <= f5 + 1e-6
            for y0, y1, colour, g in ([(Y1 - 0.1, Y1, STONE, 'Facade'), (iy1, Y1 - 0.1, PLASTER, 'Inner')] if two else [(iy1, Y1, STONE, 'Facade')]):
                if goes: piece([x0, x1, y0, y1, z0, z1], colour, g)
                else: pc.solid(x0, x1, y0, y1, z0, z1)
            if goes: gone.add((i, j))
            elif r < 2.4: stays.append((x0, x1, z0, z1, two, r))
    for x0, x1, z0, z1, two, r in stays:              # scorched round the hole, darkest at its edge
        k = max(0.0, 1.0 - (r - 1.0) / 1.4)
        if rng.random() > 0.3 + 0.7 * k: continue
        w, h = (x1 - x0) * rng.uniform(0.55, 1.0), (z1 - z0) * rng.uniform(0.55, 1.0)
        sx, sz = rng.uniform(x0, x1 - w), rng.uniform(z0, z1 - h)
        shade = SOOT[0] if k > 0.6 else SOOT[1] if k > 0.3 else SOOT[2]
        after([sx, sx + w, Y1, Y1 + 0.012, sz, sz + h], shade)
        if two: after([sx, sx + w, iy1 - 0.012, iy1, sz, sz + h], shade)
    # Facade slabs peeled off the gash's edges, hanging out over the street off their reinforcing: off the foot of the
    # wall over the gash (swung out from the bottom), and off its sides (swung out on their edge).
    nx, nz = len(xs) - 1, len(zs) - 1
    for i in range(nx):
        for j in range(nz):
            if (i, j) in gone: continue
            x0, x1, z0, z1 = xs[i], xs[i + 1], zs[j], zs[j + 1]
            if j > 0 and (i, j - 1) in gone and rng.random() < 0.7:          # over the gash: it hangs from its foot
                L = rng.uniform(0.6, 1.5)
                hang([x0 + 0.03, x1 - 0.03, Y1 - 0.16, Y1, z0 - L, z0], ((x0 + x1) / 2, Y1, z0), 'x', rng.uniform(18, 60), rng.choice((STONE, '#9A8E78', '#7D7162')))
                if rng.random() < 0.6: hang([x0 + 0.1, x1 - 0.1, Y1 - 0.14, Y1 - 0.02, z0 - L * 0.5 - 0.2, z0], ((x0 + x1) / 2, Y1, z0), 'x', rng.uniform(5, 25), PLASTER)
                for _ in range(2):                                              # its bars, bent down and out
                    rx = rng.uniform(x0 + 0.05, x1 - 0.05)
                    hang([rx - 0.012, rx + 0.012, Y1 - 0.15, Y1 - 0.126, z0 - rng.uniform(0.3, 0.8), z0], (rx, Y1 - 0.14, z0), 'x', rng.uniform(10, 70), REBAR, model='rubble_rebar')
            for d, hx in ((1, x1), (-1, x0)):                                  # beside the gash: it swings out on its edge
                k = i + d
                if 0 <= k < nx and (k, j) in gone and rng.random() < 0.35 and z1 - z0 > 0.5:
                    W = rng.uniform(0.4, 0.9)
                    b = [hx, hx + W, Y1 - 0.15, Y1, z0, z1] if d > 0 else [hx - W, hx, Y1 - 0.15, Y1, z0, z1]
                    hang(b, (hx, Y1, (z0 + z1) / 2), 'z', d * rng.uniform(25, 70), rng.choice((STONE, '#9A8E78')))
    # The fire went out of the openings either side too: the living rooms' windows (bay 3B) and your balcony doors (-B),
    # storeys 3 to 6, burnt out: smoke-black up the stone over each, and the shutters blown half out of their boxes.
    for fj in doors:
        for ox, ow, oz in ((3 * B, 0.8, fj + 2.4 * sk), (-B, 1.3, fj + door_h)):
            for _ in range(14):
                u = rng.random()
                x = ox + rng.gauss(0.0, ow * (0.6 + u))
                z = oz + 0.1 + u * rng.uniform(1.0, 2.6)
                w, h = rng.uniform(0.3, 0.8), rng.uniform(0.3, 0.9)
                after([x - w / 2, x + w / 2, Y1, Y1 + 0.03, z, z + h], rng.choice(SOOT))
            if ox > 0 and rng.random() < 0.8:
                a = rng.uniform(25, 70)
                hang([ox - 0.74, ox + 0.74, Y1 - 0.2, Y1 - 0.17, oz - 0.5, oz - 0.25], (ox, Y1 - 0.17, oz - 0.25), 'x', a, '#5E5C58')
    # The storeys the gash opens up over and under the flat (bare shells: nobody lived there): their floors and ceilings
    # scorched and heaped with what came down, their edges broken.
    for j in (LO, HI):
        fj, cj = fz(j) + 0.3, fz(j + 1)
        for _ in range(16):
            w, d = rng.uniform(0.5, 1.4), rng.uniform(0.4, 1.2)
            x, y = rng.uniform(0.3, 5.6 - w), rng.uniform(5.2, iy1 - d)
            if j == LO and x + w > NORTH_HOLE[0] and x < NORTH_HOLE[1] and y < NORTH_HOLE[3]: continue
            after([x, x + w, y, y + d, fj + 0.004, fj + 0.016], rng.choice(SOOT[:2]))
            after([x, x + w, y, y + d, cj - 0.016, cj - 0.004], rng.choice(SOOT[:2]))
        for _ in range(12):
            x, y = rng.uniform(0.4, 5.5), rng.uniform(iy1 - 1.6, iy1 - 0.25)
            if j == LO and NORTH_HOLE[0] - 0.2 < x < NORTH_HOLE[1] + 0.2 and y < NORTH_HOLE[3] + 0.3: continue   # (the way down)
            s, h = rng.uniform(0.15, 0.5), rng.uniform(0.1, 0.4)
            after([x - s, x + s, y - s, y + s, fj, fj + h], rng.choice(('#8A8276', '#9D978C', '#DDD0B6', '#7A7268')), model='rubble_heap')
        for _ in range(8):                                                     # the slab's broken front edge, bars out
            rx = rng.uniform(0.4, 5.5)
            hang([rx - 0.012, rx + 0.012, iy1 - 0.05, iy1 + rng.uniform(0.3, 0.7), fj - 0.15, fj - 0.126], (rx, iy1 - 0.05, fj - 0.14), 'x', -rng.uniform(15, 60), REBAR, model='rubble_rebar')

    # Their insides burnt out black (and the storey over the flat's, whose floor comes down): from the street the gash
    # reads as a hole, not a smudge on lit plaster. Charred linings at the back and sides of the opened rooms.
    CHAR = '#2E2823'
    for j in (LO, LO + 2, HI):
        fj, cj = fz(j) + 0.3 if j != LO + 2 else f5, fz(j + 1)
        for b in ((0.3, 6.4, 2.84, 2.9), (0.3, 0.36, 2.9, iy1 - 0.02), (6.34, 6.4, 2.9, iy1 - 0.02)):
            after([b[0], b[1], b[2], b[3], fj, cj], CHAR)

    # The balcony on that door and the one over it: blown off (the storey under keeps its own). Built again as pieces.
    # Beside the gash, your own balconies' stack (-B) over your flat's storey goes too (yours, that you stand on, stays).
    torn = [(B, z) for z in doors] + [(-B, z) for z in doors if z > f + 1.0]

    for bx, z in torn:                                 # (the kit's own balcony is what's seen till then: into the plug)
        pc.plugs.append(lambda bx=bx, z=z: box(bx - 1.97, bx + 1.97, Y1 + 0.002, D + 0.3, z - 0.32, z + 1.12))
    for bx, z in torn: pc.carve(bx - 1.85, bx + 1.85, Y1, D, z - 0.3, z + 1.1)
    for bx, z in torn:                                 # (this storey's you can stand on; the others are out of reach)
        solid = z == f or bx < 0                       # (beside it: as the kit's, till the blast tears it half off)
        if bx < 0:
            a = rng.uniform(25, 45)
            hang([bx - 1.8, bx + 1.8, Y1, D - 0.1, z - 0.2, z], (bx, Y1, z - 0.2), 'x', -a, CONCRETE)
            for i in range(5):
                rx = bx - 1.6 + 0.8 * i
                hang([rx - 0.015, rx + 0.015, D - 0.165, D - 0.135, z + 0.02, z + 0.97], (rx, Y1, z - 0.2), 'x', -a - rng.uniform(0, 25), METAL)
            hang([bx - 1.75, bx + 1.75, D - 0.18, D - 0.12, z + 0.97, z + 1.02], (bx, Y1, z - 0.2), 'x', -a - 10, METAL)
        for i in range(3):
            piece([bx - 1.8 + 1.2 * i, bx - 0.6 + 1.2 * i, Y1, D - 0.1, z - 0.2, z], CONCRETE, 'Balcony', solid)
        for x0, x1 in ((bx - 1.85, bx), (bx, bx + 1.85)):
            piece([x0, x1, D - 0.1, D, z - 0.22, z + 0.02], STONE, 'Balcony', solid)
            for zz in (z + 0.1, z + 0.97):
                piece([max(x0, bx - 1.75), min(x1, bx + 1.75), D - 0.18, D - 0.12, zz, zz + 0.05], METAL, 'Balcony', solid)
        for sx in (bx - 1.78, bx + 1.72):
            for zz in (z + 0.1, z + 0.97):
                piece([sx, sx + 0.06, Y1 + 0.05, D - 0.18, zz, zz + 0.05], METAL, 'Balcony', solid)
        for i in range(11):
            px = bx - 1.75 + 3.5 * i / 10
            piece([px - 0.015, px + 0.015, D - 0.165, D - 0.135, z + 0.02, z + 0.97], METAL, 'Balcony', solid)
        for sx in (bx - 1.75, bx + 1.75):
            for j in (1, 2, 3):
                by = Y1 + 0.05 + (D - 0.25 - Y1) * j / 4
                piece([sx - 0.015, sx + 0.015, by - 0.015, by + 0.015, z + 0.02, z + 0.97], METAL, 'Balcony', solid)
    # Over and under the gash, what's left of a balcony dangles off the wall: a broken piece of its slab hanging off its
    # bars, and a length of its railing.
    for z in (doors[0], doors[-1]):
        for x0, x1 in ((B - 1.7, B - 0.3), (B + 0.5, B + 1.6)):
            if rng.random() < 0.25: continue
            a = rng.uniform(50, 80)
            hang([x0, x1, Y1, Y1 + rng.uniform(0.6, 1.0), z - 0.2, z], ((x0 + x1) / 2, Y1, z - 0.2), 'x', -a, CONCRETE)
            for _ in range(3):
                rx = rng.uniform(x0, x1)
                hang([rx - 0.012, rx + 0.012, Y1, Y1 + 0.5, z - 0.12, z - 0.096], (rx, Y1, z - 0.11), 'x', -a + rng.uniform(-15, 15), REBAR, model='rubble_rebar')
        x0 = B + rng.uniform(-1.7, 0.2)
        hang([x0, x0 + 1.5, Y1 + 0.3, Y1 + 0.33, z - 1.4, z - 1.37], (x0, Y1 + 0.3, z - 0.6), 'y', rng.choice((-1, 1)) * rng.uniform(40, 70), METAL)
        hang([x0 + 0.1, x0 + 0.13, Y1 + 0.3, Y1 + 0.33, z - 1.4, z - 0.5], (x0 + 0.1, Y1 + 0.3, z - 0.5), 'x', rng.uniform(-20, 20), METAL)

    # The ceiling over the front of the room: the storey over's floor slab, in pieces; over it that storey's rooms,
    # lined (they show once it has gone), and bent rebar off the slab's broken edges (shown when it goes).
    cxs = [CX0 + (CX1 - CX0) * i / 5 for i in range(6)]
    cys = [CY0 + (iy1 - CY0) * i / 5 for i in range(6)]
    for x0, x1 in zip(cxs, cxs[1:]):
        for y0, y1 in zip(cys, cys[1:]):
            piece([x0, x1, y0, y1, c, f5], '#CFC6B4', 'Ceiling')
    top = fz(6)
    for b in ((CX0 - 0.05, CX0, CY0 - 0.05, iy1, c, top), (CX1, CX1 + 0.05, CY0 - 0.05, iy1, c, top),
              (CX0, CX1, CY0 - 0.05, CY0, c, top), (CX0, CX1, CY0, iy1, top - 0.05, top)):
        pc.add(box(*b), PLASTER)
    for _ in range(30):
        side = rng.randrange(3)                      # off the slab's broken edge, into the hole
        if side == 0: x, y, dx, dy = rng.uniform(CX0 + 0.1, CX1 - 0.1), CY0, 0, 1
        else: x, y, dx, dy = (CX0 if side == 1 else CX1), rng.uniform(CY0 + 0.1, iy1 - 0.1), (1 if side == 1 else -1), 0
        L, drop, zz = rng.uniform(0.2, 0.6), rng.uniform(0.0, 0.7), c + rng.uniform(0.08, 0.2)
        ex, ey = x + dx * L, y + dy * L
        after([min(x, ex) - 0.012, max(x, ex) + 0.012, min(y, ey) - 0.012, max(y, ey) + 0.012, zz - 0.012, zz + 0.012], '#6A3C24', model='rubble_rebar')
        if drop > 0.15: after([ex - 0.012, ex + 0.012, ey - 0.012, ey + 0.012, zz - drop, zz], '#6A3C24', model='rubble_rebar')
    # Pieces of that slab still hanging off its broken edges into the room (their low ends over head height), and the
    # storey over's joists snapped and hanging down through the hole.
    for _ in range(9):
        side = rng.randrange(3)
        L, a = rng.uniform(0.35, 0.75), rng.uniform(30, 55)   # (low ends 3.2 m up: the camera rides at 2.5-3 m and doesn't see them)
        if side == 0:
            x = rng.uniform(CX0 + 0.3, CX1 - 1.2); w = rng.uniform(0.5, 1.1)
            hang([x, x + w, CY0, CY0 + L, c, c + 0.25], (x + w / 2, CY0, c + 0.25), 'x', -a, '#8F877A')
        else:
            y = rng.uniform(CY0 + 0.3, iy1 - 1.2); w = rng.uniform(0.5, 1.1); x = CX0 if side == 1 else CX1
            b = [x, x + L, y, y + w, c, c + 0.25] if side == 1 else [x - L, x, y, y + w, c, c + 0.25]
            hang(b, (x, y + w / 2, c + 0.25), 'y', a if side == 1 else -a, '#8F877A')
    for _ in range(5):
        x = rng.uniform(CX0 + 0.4, CX1 - 0.4)
        hang([x - 0.08, x + 0.08, CY0 - 0.1, CY0 + 0.9, c + 0.05, c + 0.25], (x, CY0, c + 0.15), 'x', -rng.uniform(25, 40), '#3E342A')
    # The floor's broken edges round the way down (this storey's and the two under it): slabs hanging into the shaft.
    hx0, hx1, hy0, hy1 = NORTH_HOLE
    for k_ in (4, 3, 2):
        top = fz(k_) + 0.3
        for _ in range(4):
            side, L, a = rng.randrange(4), rng.uniform(0.4, 0.8), rng.uniform(45, 75)
            if side < 2:
                x = hx0 if side == 0 else hx1; y = rng.uniform(hy0 + 0.2, hy1 - 0.9); w = rng.uniform(0.4, 0.8)
                b = [x, x + L, y, y + w, top - 0.3, top] if side == 0 else [x - L, x, y, y + w, top - 0.3, top]
                hang(b, (x, y + w / 2, top), 'y', a if side == 0 else -a, '#857E73' if k_ < 4 else '#A89E8A')
            else:
                y = hy0 if side == 2 else hy1; x = rng.uniform(hx0 + 0.2, hx1 - 0.9); w = rng.uniform(0.4, 0.8)
                b = [x, x + w, y, y + L, top - 0.3, top] if side == 2 else [x, x + w, y - L, y, top - 0.3, top]
                hang(b, (x + w / 2, y, top), 'x', -a if side == 2 else a, '#857E73' if k_ < 4 else '#A89E8A')

    # Its rooms: what stood near the door is thrown (boxes become pieces, the rest is blown away), what hung from the
    # ceiling that comes down goes with it, and the bedroom's front wall breaks up nearest the blast.
    kept = []
    for o, colour in pc.parts:
        if o not in north: kept.append((o, colour)); continue
        lo, hi = bounds(o)
        boxy = len(o.data.vertices) == 8 and colour is not None
        if boxy and abs(lo[1] - (front - 0.06)) < 0.01 and abs(hi[1] - (front + 0.06)) < 0.01 and lo[0] > 6.0 and hi[2] > c - 0.01:
            W1 = 8.8                                   # the bedroom's front wall: all but a stub at its far end falls
            wall = jag_ring([(lo[0] - 0.02, lo[2] - 0.02), (W1, lo[2] - 0.02), (W1, hi[2] + 0.02), (lo[0] - 0.02, hi[2] + 0.02)], rng, 0.18)
            pc.plugs.append(lambda wall=wall, y0=lo[1] - 0.01, y1=hi[1] + 0.01: prism(wall, 'y', y0, y1))
            pc.carve(lo[0], W1, lo[1], hi[1], lo[2], hi[2])
            for x0, x1 in ((lo[0], (lo[0] + W1) / 2), ((lo[0] + W1) / 2, W1)):
                for j in range(5):
                    piece([x0, x1, lo[1], hi[1], lo[2] + (hi[2] - lo[2]) * j / 5, lo[2] + (hi[2] - lo[2]) * (j + 1) / 5], colour, 'Wall')
            kept.append((o, colour)); continue
        by_hit = lo[0] > 0.059 and near(lo, hi, I) < 2.2  # (the kitchen against the wall where it hits)
        if hi[2] <= f + 0.03 or (near(lo, hi) > 4.2 and not by_hit): kept.append((o, colour)); continue
        if boxy and max(hi[i] - lo[i] for i in range(3)) < 3.5:   # thrown: its collision goes with it
            piece([lo[0], hi[0], lo[1], hi[1], lo[2], hi[2]], colour, 'Room', solid=True)
            pc.carve(lo[0], hi[0], lo[1], hi[1], lo[2], hi[2])
            bpy.data.objects.remove(o, do_unlink=True)
        else: pc.plug_whole.append((o, colour))         # (blown away: seen till then, in the plug)
    pc.parts = kept
    hurled = []
    for e in list(pc.furniture):                     # its furniture near the door or where it hits: a model each, thrown
        name, x, y, z, fx, fy, s = e
        if x < 0.06 or not (f - 0.05 <= z < c) or (math.hypot(x - H.x, y - H.y) > 4.6 and math.hypot(x - I.x, y - I.y) > 3.0): continue
        w, h, d = sizes[name]
        hw, hd = (w / 2, d / 2) if fy else (d / 2, w / 2)
        turn = {(1, 0): 0, (0, 1): 1, (-1, 0): 2, (0, -1): 3}[(round(fx), round(fy))]   # as the level turns decor (port_prologue_edits)
        piece([x - hw, x + hw, y - hd, y + hd, z, z + h], '#5A4232', 'Hurl', solid=bool(s), model=name, turn=turn)
        pc.furniture.remove(e)
        hurled.append(('North' + name, x - hw, x + hw, y - hd, y + hd))
    def on_hurled(t):                                # its "look at" box goes with it
        if 'use' not in t or 'box' not in t: return False
        mx, my = (t['box'][0] + t['box'][1]) / 2, (t['box'][2] + t['box'][3]) / 2
        return any(t.get('tag') == n and x0 - 0.01 <= mx <= x1 + 0.01 and y0 - 0.01 <= my <= y1 + 0.01 for n, x0, x1, y0, y1 in hurled)
    pc.things = [t for t in pc.things if not on_hurled(t)]

    # Soot on the floor by the door and on the party wall; heaps of rubble in the flat below (round where you land, not
    # on it, and clear of the way out to its door).
    for _ in range(34):
        w, d = rng.uniform(0.4, 1.2), rng.uniform(0.3, 0.8)
        x = rng.uniform(0.3, 5.4 - w)
        y = rng.uniform(7.62, iy1 - d) if x + w > 3.0 else rng.uniform(6.0, iy1 - d)
        after([x, x + w, y, y + d, f + 0.006, f + 0.018], rng.choice(SOOT[:2]))
    for _ in range(26):
        w, h = rng.uniform(0.3, 0.8), rng.uniform(0.3, 0.9)
        y, z = rng.uniform(PARTY_BREACH[1] + 0.1, iy1 - w), rng.uniform(f + 0.6, c - h)   # (not over the breach)
        after([0.06, 0.072, y, y + w, z, z + h], rng.choice(SOOT))
    for _ in range(40):                              # the ceiling left, blackened from the hole back
        w, d = rng.uniform(0.4, 1.1), rng.uniform(0.4, 1.0)
        x, y = rng.uniform(0.1, 6.5 - w), rng.uniform(0.6, CY0 - d)
        after([x, x + w, y, y + d, c - 0.016, c - 0.004], rng.choice(SOOT[:2] if y > 1.6 else SOOT[1:]))
    f1, heaps = fz(1) + 0.3, 0
    while heaps < 30:
        x, y = rng.uniform(2.6, 6.6), rng.uniform(2.0, 8.2)
        if math.hypot(x - 3.6, y - 4.15) < 1.7 or (2.4 < x < 4.8 and y < 4.4): continue
        s, h = rng.uniform(0.15, 0.6), rng.uniform(0.1, 0.45)
        after([x - s, x + s * rng.uniform(0.6, 1.4), y - s * rng.uniform(0.6, 1.4), y + s, f1, f1 + h],
              rng.choice(('#8A8276', '#9D978C', '#CFC6B4', '#7A7268')), model='rubble_heap')
        heaps += 1

    # What came down the front: a slope of it heaped against the shop fronts under the gash, out over the sidewalk (not
    # the road: the kerb would make its foot a step too high). You can walk up it: its collision is terraces 30 cm high
    # (under StepHeight), solid once it shows (Crumbling: an "After" piece that's solid); the heaps over it are what's seen.
    # Clear of the street tree (x -1.75) and the block's door (x 7.3), and short of the old ground's lump past x 4.3.
    RUBBLE = ('#8A8276', '#9D978C', '#DDD0B6', '#7A7268', '#CFC6B4')
    # Half the tower came down on it (the corner over the flat: TOWER_CORNER), so the heap is a hill: out across the
    # sidewalk and the road, a steep cone against the front and a long low tail across the road (the photos: the storeys
    # that fall pile to a fraction of their height, half of it whole slabs), terraces 30 cm up (the first a low lip off
    # the road, under its kerb), the door kept clear.
    tops = [0.12] + [0.4 + 0.3 * i for i in range(12)]
    for i, top in enumerate(tops):
        x0, x1, y1 = -0.6 + 0.25 * i, 6.4 - 0.22 * i, 16.0 - 0.55 * i
        piece([x0, x1, Y1 + 0.06, y1, -0.6, top], '#8A8276', 'After', hidden=True)
        for _ in range(4 + i):                         # (heaps over it, a little proud: the mound you see)
            s = rng.uniform(0.45, 1.1)
            hx, hy = rng.uniform(x0 + 0.2, x1 - 0.2), rng.uniform(max(Y1 + 0.3, y1 - 1.4), y1 - 0.1)
            after([hx - s, hx + s, hy - s * 0.8, hy + s * 0.8, top - 0.3, top + rng.uniform(0.15, 0.45)], rng.choice(RUBBLE), model='rubble_heap')
        for _ in range(3):                             # whole floor slabs come down on it, broken, leaning
            w, d = rng.uniform(1.2, 2.6), rng.uniform(0.9, 1.8)
            hx, hy = rng.uniform(x0 + w / 2, max(x0 + w / 2, x1 - w / 2)), rng.uniform(max(Y1 + 0.6, y1 - 1.6), y1 - 0.4)
            hang([hx - w / 2, hx + w / 2, hy - d / 2, hy + d / 2, top, top + 0.22], (hx, hy, top + 0.1), rng.choice('xy'),
                 rng.uniform(-28, 28), rng.choice(('#9A928A', '#8A8276', STONE, '#7D7162')))
    for _ in range(24):                                # bars out of the hill
        x, y = rng.uniform(0.2, 5.4), rng.uniform(Y1 + 0.4, 14.0)
        z = max(0.2, 3.5 - (y - Y1) * 0.55)
        hang([x - 0.014, x + 0.014, y - 0.014, y + 0.014, z, z + rng.uniform(0.8, 1.6)], (x, y, z), rng.choice('xy'), rng.uniform(-60, 60), REBAR, model='rubble_rebar')
    # The break where the corner came off, storey by storey (EDGES): each floor's slab ends raggedly, bars out of it every
    # few hand-widths bent down into the gap, now and then a piece of slab hanging off them; on the storey it came down
    # onto (5, over the flat), its floors lie pancaked in a heap. (Added once the corner is cut out: they lie in it.)
    mark = len(pc.things)
    for k, zt, xc, yc in EDGES:
        y = max(yc, -9.8)
        while y < iy1 - 0.1:
            L = rng.uniform(0.3, 0.9) if rng.random() < 0.85 else rng.uniform(1.0, 1.5)
            hang([xc - 0.25, xc + L, y - 0.012, y + 0.012, zt - 0.162, zt - 0.138], (xc, y, zt - 0.15), 'y', rng.uniform(15, 65), REBAR, model='rubble_rebar')
            if rng.random() < 0.08:
                w, L2 = rng.uniform(0.7, 1.4), rng.uniform(0.8, 1.6)
                hang([xc - 0.1, xc + L2, y, y + w, zt - 0.28, zt], (xc, y + w / 2, zt), 'y', rng.uniform(25, 75), rng.choice(('#9A928A', '#8A8276', '#A39B90')))
            y += rng.uniform(0.25, 0.6)
    k5 = EDGES[0]
    for i in range(5):                                 # the corner's floors, come down flat on storey 5's
        w, d = rng.uniform(1.8, 3.2), rng.uniform(1.6, 3.0)
        x, y = rng.uniform(k5[2] + w / 2 + 0.2, 9.6 - w / 2), rng.uniform(max(k5[3], -3.5) + d / 2, iy1 - d / 2)
        z = f5 + 0.12 + i * rng.uniform(0.3, 0.55)
        hang([x - w / 2, x + w / 2, y - d / 2, y + d / 2, z, z + 0.25], (x, y, z), rng.choice('xy'), rng.uniform(-14, 14), rng.choice(('#9A928A', '#8A8276', '#A39B90', '#CFC6B4')))
    for _ in range(16):
        s = rng.uniform(0.3, 0.8)
        x, y = rng.uniform(k5[2] + 0.4, 9.4), rng.uniform(max(k5[3], -3.5), iy1 - 0.3)
        after([x - s, x + s, y - s * 0.8, y + s * 0.8, f5, f5 + rng.uniform(0.25, 0.7)], rng.choice(RUBBLE), model='rubble_heap')
    pc.late_things = pc.things[mark:]; del pc.things[mark:]
    for _ in range(90):                                # strewn out across the sidewalk and the road
        x, y = B + rng.gauss(0.0, 3.0), Y1 + 0.3 + abs(rng.gauss(0.0, 3.2))
        if not (-1.2 < x < 6.5) or abs(x + 1.75) < 0.6 and abs(y - 11.15) < 0.6: continue
        s, h = rng.uniform(0.08, 0.38), rng.uniform(0.05, 0.22)
        after([x - s, x + s, y - s, y + s, 0.0, h], rng.choice(RUBBLE), model='rubble_heap')
    for _ in range(9):                                 # whole facade slabs that came down flat, cracked across the road
        x, y = rng.uniform(-0.8, 5.6), rng.uniform(Y1 + 1.0, 14.5)
        if abs(x + 1.75) < 1.2 and abs(y - 11.15) < 1.2: continue
        w, d = rng.uniform(0.8, 1.6), rng.uniform(0.6, 1.2)
        hang([x - w / 2, x + w / 2, y - d / 2, y + d / 2, 0.0, 0.14], (x, y, 0.07), rng.choice('xy'), rng.uniform(-7, 7), rng.choice((STONE, '#9A8E78', '#7D7162')))
    for _ in range(10):                                # bars and broken railings sticking out of it
        x, y = rng.uniform(0.0, 3.6), rng.uniform(Y1 + 0.3, 10.6)
        hang([x - 0.012, x + 0.012, y - 0.012, y + 0.012, 0.5, 0.5 + rng.uniform(0.5, 1.1)], (x, y, 0.5), rng.choice('xy'), rng.uniform(-55, 55), REBAR, model='rubble_rebar')
    for _ in range(3):
        x, y = rng.uniform(0.0, 3.0), rng.uniform(Y1 + 0.5, 10.4)
        hang([x, x + 1.4, y, y + 0.03, 0.4, 0.43], (x + 0.7, y, 0.4), 'y', rng.uniform(-30, 30), METAL)
    # Where the front blows out (the hole: its smoke, the fall), where it strikes, and where it's fired from: back along
    # its line out over the street.
    src = P + aim * 40.0
    for p, tag in ((H, 'NorthFlatRocket.Hit'), (I, 'NorthFlatRocket.Impact'), (src, 'NorthFlatRocket.From')):
        pc.things.append(dict(box=[p.x - 0.15, p.x + 0.15, p.y - 0.15, p.y + 0.15, p.z - 0.15, p.z + 0.15], solid=False, hidden=True, tag=tag))


def flat_blast(pc, fz, k, f, c, X0, Y1, WALL, sk, sizes, door_x, up):
    """What the rocket next door does to your flat (north_blast: in through the north flat's window, past you, into the
    party wall by the kitchen; Game/Crumbling.Events.cs RunNorthFlatRocket -> WreckRooksFlat): one blast. The party wall
    there blows in across your living room in blocks, the fridge and the dining things are thrown, and it leaves soot,
    rubble and a broken ceiling round the breach; outside, the front round the one hole it blows (round the north flat's
    balcony door) is scorched, pocked and cracked. Pieces: level boxes grouped "FlatBoom.<Inner|Hurl>"; what it leaves:
    "FlatBoom.After" (hidden until then). The collision stays as it was (the party wall is solid all along: big_flat), so
    every route through the flat is the same before and after."""
    iy1, f5 = Y1 - WALL, c + 0.3                      # the wall's inside face; the storey over's floor
    B, door_h = -door_x, 2.4 * sk                     # the north flat's balcony door (the front's hole); its height
    W, wn = X0 * 0.75, 1.6                            # bay 0's centre (your window) and a window's width
    by0, by1 = PARTY_BREACH
    H = Vector((0.0, (by0 + by1) / 2, f + 1.8))       # where it strikes: on the party wall (north_blast's I)
    rng = random.Random(911)
    SOOT = ('#5C5248', '#766B5E', '#918678')

    def hexc(col): return col if isinstance(col, str) else '#%02X%02X%02X' % tuple(round(max(0.0, min(1.0, v)) ** (1 / 2.2) * 255) for v in col[:3])

    def piece(b, colour, group, solid=False, **kw):
        if colour == PLASTER: kw.setdefault('style', 'wall')   # (as north_blast's)
        t = dict(box=[round(v, 4) for v in b], color=hexc(colour), group='FlatBoom.' + group, **kw)
        if not solid: t['solid'] = False
        pc.things.append(t)

    def after(b, colour, **kw): piece(b, colour, 'After', hidden=True, **kw)

    def hang(b, hinge, axis, deg, colour, **kw):      # (as north_blast's)
        tb, tk = tilted(b, hinge, axis, deg)
        if colour not in (METAL, '#3E342A', '#5E5C58'): kw.setdefault('model', 'rubble_chunk')   # (broken masonry, not a box: the user)
        after(tb, colour, **tk, **kw)

    def bounds(o):
        vs = [o.matrix_world @ v.co for v in o.data.vertices]
        return [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]

    def near(lo, hi): return math.sqrt(sum(max(lo[i] - H[i], 0.0, H[i] - hi[i]) ** 2 for i in range(3)))

    # The party wall's stretch by the kitchen, in blocks (big_flat leaves it out): a rough oval round the hit blows in
    # across your flat; round it the wall is scorched on both faces, darkest at the hole's edge.
    ys = [by0 + (by1 - by0) * i / 6 for i in range(7)]
    zs = [f + (c - f) * i / 6 for i in range(7)]
    stays = []
    for y0, y1 in zip(ys, ys[1:]):
        for z0, z1 in zip(zs, zs[1:]):
            r = (((y0 + y1) / 2 - H.y) / 2.0) ** 2 + (((z0 + z1) / 2 - H.z) / 2.5) ** 2   # (most of the stretch: the flats run into one)
            if r < 1.0 + rng.uniform(-0.3, 0.25): piece([-0.06, 0.06, y0, y1, z0, z1], PLASTER, 'Inner'); continue
            pc.add(box(-0.06, 0.06, y0, y1, z0, z1), PLASTER)
            stays.append((y0, y1, z0, z1, r))
    for y0, y1, z0, z1, r in stays:
        kk = max(0.0, 1.0 - (r - 1.0) / 1.6)
        if rng.random() > 0.35 + 0.65 * kk: continue
        for _ in range(4):                            # (small overlapping smudges, not block-sized patches)
            w, h = rng.uniform(0.1, 0.3), rng.uniform(0.1, 0.3)
            sy, sz = rng.uniform(y0, y1 - w), rng.uniform(z0, z1 - h)
            shade = SOOT[0] if kk > 0.6 else SOOT[1] if kk > 0.3 else SOOT[2]
            for x0, x1 in ((-0.072, -0.06), (0.06, 0.072)): after([x0, x1, sy, sy + w, sz, sz + h], shade)

    # Your side of the wall where it hits: what stands against it, thrown (their collision with them).
    kept = []
    for o, colour in pc.parts:
        if o is pc.shell: kept.append((o, colour)); continue
        lo, hi = bounds(o)
        if hi[0] > -0.059 or hi[2] <= f + 0.05 or near(lo, hi) > 1.0 or max(hi[i] - lo[i] for i in range(3)) > 3.4:
            kept.append((o, colour)); continue
        if len(o.data.vertices) == 8 and colour is not None:
            piece([lo[0], hi[0], lo[1], hi[1], lo[2], hi[2]], colour, 'Hurl')
            pc.carve(lo[0], hi[0], lo[1], hi[1], lo[2], hi[2])
        bpy.data.objects.remove(o, do_unlink=True)
    pc.parts = kept

    # Your furniture near the breach: thrown (a model each); the sofa, its pillows and the table stay.
    stays_put = {'furn_sofa', 'furn_pillows', 'furn_coffee_table', 'furn_tea_set', 'furn_picture', 'furn_chandelier'}
    hurled = []
    for e in list(pc.furniture):
        name, x, y, z, fx, fy, s = e
        if x > -0.06 or not (f - 0.05 <= z < c) or name in stays_put or math.hypot(x - H.x, y - H.y) > 3.6: continue
        w, h, d = sizes[name]
        hw, hd = (w / 2, d / 2) if fy else (d / 2, w / 2)
        turn = {(1, 0): 0, (0, 1): 1, (-1, 0): 2, (0, -1): 3}[(round(fx), round(fy))]   # as the level turns decor (port_prologue_edits)
        piece([x - hw, x + hw, y - hd, y + hd, z, z + h], '#5A4232', 'Hurl', solid=bool(s), model=name, turn=turn)
        pc.furniture.remove(e)
        hurled.append((name, x - hw, x + hw, y - hd, y + hd))
    def on_hurled(t):                                # its "look at" box goes with it
        if 'use' not in t or 'box' not in t or 'group' in t: return False
        mx, my = (t['box'][0] + t['box'][1]) / 2, (t['box'][2] + t['box'][3]) / 2
        return any(t.get('tag') == n and x0 - 0.01 <= mx <= x1 + 0.01 and y0 - 0.01 <= my <= y1 + 0.01 for n, x0, x1, y0, y1 in hurled)
    pc.things = [t for t in pc.things if not on_hurled(t)]

    # Inside: the ceiling cracked open over the breach (bare concrete, rebar hanging), soot across the ceiling, the floor
    # and the wall round it, rubble heaped in the breach and strewn out across the room from it.
    after([-1.8, -0.06, by0 - 0.4, by1 + 0.4, c - 0.03, c - 0.012], BROKEN)
    for _ in range(18):
        x, L, drop = rng.uniform(-1.7, -0.15), rng.uniform(0.2, 0.5), rng.uniform(0.15, 0.7)
        y = rng.uniform(by0 - 0.3, by1 + 0.3)
        after([x - 0.012, x + 0.012, y - 0.012, y + 0.012, c - 0.03 - drop, c - 0.03], REBAR, model='rubble_rebar')
        if rng.random() < 0.5: after([x - L, x + 0.012, y - 0.012, y + 0.012, c - 0.045, c - 0.03], REBAR, model='rubble_rebar')
    for _ in range(45):
        w, d = rng.uniform(0.25, 0.8), rng.uniform(0.25, 0.7)
        x, y = rng.uniform(-5.0, -0.07 - w), rng.uniform(by0 - 1.6, by1 + 1.6 - d)
        after([x, x + w, y, y + d, c - 0.05, c - 0.035], rng.choice(SOOT[:2] if x > -1.6 else SOOT[1:]))   # the ceiling
    for _ in range(16):
        w, d = rng.uniform(0.4, 1.2), rng.uniform(0.3, 0.9)
        x, y = -0.1 - abs(rng.gauss(0.0, 1.4)) - w, H.y + rng.gauss(0.0, 1.4)
        after([x, x + w, y - d / 2, y + d / 2, f + 0.024, f + 0.036], rng.choice(SOOT))                         # the floor
    for _ in range(14):
        w, h = rng.uniform(0.1, 0.3), rng.uniform(0.1, 0.35)
        y, z = rng.choice((rng.uniform(by0 - 1.6, by0 - w), rng.uniform(by1, by1 + 1.6 - w))), rng.uniform(f + 0.4, c - h)
        after([-0.072, -0.06, y, y + w, z, z + h], rng.choice(SOOT[1:]))                                         # the wall
    RUBBLE = ('#8A8276', '#9D978C', '#CFC6B4', '#7A7268', '#DDD0B6')
    # The breach's foot is choked with what came down (the party wall stays solid all along: big_flat): a heap you can't
    # get over, up to 2.3 m, so the hole over it (1.6 m) is too low to get through. Its collision, solid once it shows:
    # a 35 cm skirt you can step on, then the heap's body; the heaps over them are what's seen.
    piece([-1.1, 1.1, by0 - 0.15, by1 + 0.15, f, f + 0.35], '#8A8276', 'After', hidden=True, solid=True)
    piece([-0.7, 0.7, by0 + 0.1, by1 - 0.1, f + 0.35, f + 2.3], '#8A8276', 'After', hidden=True, solid=True)
    for _ in range(14):
        y, s = rng.uniform(by0 + 0.2, by1 - 0.2), rng.uniform(0.4, 0.75)
        x = rng.uniform(-0.6, 0.6)
        after([x - s, x + s, y - s, y + s, f, f + rng.uniform(1.0, 2.45)], rng.choice(RUBBLE), model='rubble_heap')
    for _ in range(6):                               # slabs of the ceiling come down with it, leaning in the heap
        y = rng.uniform(by0 + 0.3, by1 - 1.2)
        hang([-0.9, 0.9, y, y + rng.uniform(0.7, 1.1), f + 1.2, f + 1.38], (0.0, y + 0.45, f + 1.3), rng.choice('xy'), rng.uniform(-35, 35), '#8F877A')
    # The ceiling over it caved in: pieces of the slab hanging off the crack (their low ends over head height).
    for _ in range(8):
        x, y = rng.uniform(-1.7, -0.5), rng.uniform(by0 - 0.3, by1 - 0.6)
        L, w = rng.uniform(0.6, 1.1), rng.uniform(0.5, 0.9)
        hang([x, x + w, y, y + L, c - 0.25, c], (x + w / 2, y, c), 'x', -rng.uniform(30, 55), '#8F877A')
    for _ in range(10):                              # heaped in the breach's foot, both sides
        y, s, h = rng.uniform(by0 + 0.4, by1 - 0.4), rng.uniform(0.2, 0.45), rng.uniform(0.2, 0.6)
        after([-s * rng.uniform(1.0, 2.2), s * rng.uniform(0.6, 1.4), y - s, y + s, f, f + h], rng.choice(RUBBLE), model='rubble_heap')
    heaps = 0
    while heaps < 70:                                # strewn out across the room, thinning with distance
        x, y = -0.1 - abs(rng.gauss(0.0, 2.6)), H.y + rng.gauss(0.0, 2.2)
        if x < X0 + WALL + 0.3 or not (by0 - 2.6 < y < iy1 - 0.1): continue
        s, h = rng.uniform(0.08, 0.35), rng.uniform(0.04, 0.25)
        after([x - s, min(x + s * rng.uniform(0.6, 1.4), -0.07), y - s * rng.uniform(0.6, 1.4), y + s, f, f + h], rng.choice(RUBBLE), model='rubble_heap')
        heaps += 1

    # Outside: the front round the one hole (north_blast's, round the north flat's balcony door at x = B) defaced,
    # worst round it and up from it (the smoke's stain): soot, pockmarks from the blast and cracks, on the stone between
    # the openings (not across a window or door, nor in the hole).
    G = fz(0)
    hole = (0.25, 5.9, fz(k), f5 + door_h + 0.7)      # north_blast's cut (its xs and zs)
    hz = f + 1.2                                      # the hole's heart (north_blast's H)
    openings = [hole]
    for j in range(up):
        fj = fz(j) + 0.3
        for s in (1, -1):
            openings += [(s * W - wn / 2, s * W + wn / 2, fj + 0.9 * sk, fj + 2.4 * sk), (s * door_x - 1.3, s * door_x + 1.3, fj - 0.25, fj + 2.4 * sk)]
    def clear(x0, x1, z0, z1):
        return (x0 > X0 + 0.05 and x1 < -X0 - 0.05 and z0 > G + 0.35 and z1 < fz(up) - 0.1
                and not any(a - 0.05 < x1 and x0 < b + 0.05 and lo - 0.05 < z1 and z0 < hi + 0.05 for a, b, lo, hi in openings))
    def face(x0, x1, z0, z1, colour, proud=0.03):
        if clear(x0, x1, z0, z1): after([x0, x1, Y1, Y1 + proud, z0, z1], colour)
    for _ in range(520):                             # soot: a plume up from the hole, and patches round it
        if rng.random() < 0.6:
            z = rng.uniform(hole[3] - 1.0, fz(up) - 0.5)
            x = B + rng.gauss(0.0, (1.2 + (z - hole[3]) * 0.3) * 0.5)
        else:
            x, z = B + rng.gauss(0.0, 3.5), hz + rng.gauss(0.0, 3.0)
        w, h = rng.uniform(0.3, 1.2), rng.uniform(0.3, 1.4)
        face(x - w / 2, x + w / 2, z - h / 2, z + h / 2, rng.choice(SOOT))
    for _ in range(140):                             # pockmarks: chips knocked out of the stone, thickest near the hole
        d = 2.2 + abs(rng.gauss(0.0, 3.5))
        a = rng.uniform(0.0, math.tau)
        x, z = B + math.cos(a) * d * 1.3, hz + math.sin(a) * d
        s = rng.uniform(0.06, 0.22) * (1.6 if d < 4 else 1.0)
        face(x - s, x + s, z - s * rng.uniform(0.6, 1.2), z + s * rng.uniform(0.6, 1.2), '#3A3530', 0.04)
        face(x - s * 1.5, x + s * 1.5, z - s * 1.4, z + s * 1.4, '#8A8276', 0.035)   # (its broken rim, paler)
    for _ in range(26):                              # cracks running out from the hole and up the front
        x, z = B + rng.uniform(-4.0, 4.0), rng.uniform(G + 1.0, fz(up) - 1.0)
        for _ in range(rng.randint(3, 6)):
            nx, nz = x + rng.uniform(-0.5, 0.5), z + rng.uniform(0.2, 0.7)
            face(min(x, nx) - 0.012, max(x, nx) + 0.012, min(z, nz), max(z, nz), '#2E2A26', 0.045)
            x, z = nx, nz

    # Where it strikes (the same point as north_blast's NorthFlatRocket.Impact, on this side of the wall).
    pc.things.append(dict(box=[H.x - 0.15, H.x + 0.15, H.y - 0.15, H.y + 0.15, H.z - 0.15, H.z + 0.15], solid=False, hidden=True, tag='FlatBoom.Hit'))


def north_collapse(pc, fz, f, c, f1, ix1, iy1, ym, DH, sizes, door_x):
    """The north flat's set piece (Game/Crumbling.Events.cs, NorthFlatRocket): stepping out into its living room, a
    rocket comes in through its balcony door and its floor goes, and the two storeys' floors under it: you fall three
    storeys into the first storey's flat. Its pieces are level boxes grouped "NorthFlatRocket.<Piece>" (they fall); the
    room below is open to the stairwell's first-storey landing through a breach in its wall."""
    hx0, hx1, hy0, hy1 = NORTH_HOLE
    for name, x, y, z, fx, fy, solid in pc.furniture:     # nothing left standing over the hole
        w, h, d = sizes[name]
        hw, hd = (w / 2, d / 2) if fy else (d / 2, w / 2)
        assert not (z < f + 0.3 and x - hw < hx1 and x + hw > hx0 and y - hd < hy1 and y + hd > hy0), f'{name} over the hole'
    c1 = fz(2)                                           # the room below's ceiling: the second storey's slab
    # The floors that go: this one in chunks (tiled), the two under it (concrete), and the ceiling over it in lumps.
    def chunks(z0, z1, nx, ny, colour, piece, solid=True):
        for i in range(nx):
            for j in range(ny):
                x0, y0 = hx0 + (hx1 - hx0) * i / nx, hy0 + (hy1 - hy0) * j / ny
                pc.things.append(dict(box=[x0, x0 + (hx1 - hx0) / nx, y0, y0 + (hy1 - hy0) / ny, z0, z1], color=colour,
                                      group='NorthFlatRocket.' + piece, hidden=True,   # (the model's floor is what's seen)
                                      **({} if solid else dict(solid=False))))
    chunks(fz(4), f, 2, 4, '#D8CCB4', 'Floor')
    for k in (3, 2): chunks(fz(k), fz(k) + 0.3, 2, 2, '#9D978C', 'Floor')   # (the ceiling over it: north_blast)
    # Set off standing well inside the hole (beyond a grab of its rim), as you come into the room from the hall. It
    # starts 1.2 m in from the hole's edge: he stops dead where it fires, and at the indoor walk (no slide after it, as
    # the jog had) a zone at the edge left him standing on the rim, so the floor went without him.
    pc.things.append(dict(box=[3.4, 5.15, 4.2, 5.6, f, f + 2.0], solid=False, hidden=True, tag='NorthFlatRocketZone',
                          event='NorthFlatRocket', when='standing', bark='pro_boom'))   # his lines once he's up (story.json)
    # The room below: the first storey's north flat (the shell's walls round it), lived in; open to the stairwell.
    pc.carve(0.06, ix1, ym + 0.06, iy1, f1, c1)
    pc.carve(hx0, hx1, hy0, hy1, c1, f)                  # the way down through the storeys' floors
    pc.carve(*STOREY_BREACH, ym - 0.06, ym + 0.06, f1, f1 + DH)
    # The way down drawn: broken concrete round it between the storeys (they are hollow behind), rebar off each floor's edge.
    for x0, x1, y0, y1 in ((hx0 - 0.12, hx0, hy0 - 0.12, hy1 + 0.12), (hx1, hx1 + 0.12, hy0 - 0.12, hy1 + 0.12),
                           (hx0, hx1, hy0 - 0.12, hy0), (hx0, hx1, hy1, hy1 + 0.12)):
        pc.add(box(x0, x1, y0, y1, c1, fz(4)), BROKEN)
    for k in (2, 3, 4):
        for _ in range(6):
            side = pc.rng.randrange(4)
            t = pc.rng.uniform(0.1, 0.9)
            x, y = [(hx0, hy0 + t * (hy1 - hy0)), (hx1, hy0 + t * (hy1 - hy0)), (hx0 + t * (hx1 - hx0), hy0), (hx0 + t * (hx1 - hx0), hy1)][side]
            dx, dy = [(1, 0), (-1, 0), (0, 1), (0, -1)][side]
            z = fz(k) + 0.15
            pc.add(bar((x, y, z), (x + dx * pc.rng.uniform(0.2, 0.5), y + dy * pc.rng.uniform(0.2, 0.5), z - pc.rng.uniform(0.1, 0.5)), 0.012, 4), REBAR)
    pc.add(box(-0.06, 0.06, ym + 0.06, iy1, f1, c1), PLASTER)
    pc.add(box(SW + 0.15, ix1, ym - 0.06, ym + 0.06, f1, c1), PLASTER)
    for k in range(3):                                   # the breach's broken edges, and rubble come through it
        x, s = STOREY_BREACH[0] + pc.rng.uniform(0, 0.9), pc.rng.uniform(0.1, 0.22)
        pc.add(hull([(x + pc.rng.uniform(-s, s), ym + 0.1 + pc.rng.uniform(0, s * 2), f1 + pc.rng.uniform(0, s)) for _ in range(7)]), BROKEN)
    # (its rooms and furniture: big_flat copies the flat in, after this)
    pc.things.append(dict(light=[5.5, 2.0, c1 - 0.8], color='#FFD9A0', intensity=1.4, radius=7.0))    # in the living room's clear middle, facing the balcony, the hall behind him


TOWER_STOREYS = (2, 3)   # the start block's storeys between the one you fall into (1) and yours (4): walk-in corridors


def tower_floors(pc, fz, ix0, ix1, iy0, iy1, ym, cf, fy0, DH, stair_door, lift, door, ndoor, door_x, sizes):
    """The rest of the start block's insides (the coordinator: "the bare floors seen down the stairwell: corridors, landings,
    lift lobbies and flats, furnished cheaply and varied, slum style"). Storeys 2 and 3 open off the stairs onto their
    corridors like storey 1's: the lift (3's pried half open, a card on it), the two flats' doors, paint gone to scuffs
    and stains, a meter box with wires looped off it, a bare bulb, people's things outside their doors (shoes, a mat, a
    bike, sacks, washing). Storey 2's south flat stands open: one family's whole home, cheap and crowded (mattresses on
    the floor of a curtained-off back room, cushions round the walls, a TV on a crate, a gas ring on a table, a heater).
    Storey 3's flats are locked (its south flat is the burnt shell over the gash: flat_blast). On the way down, rails
    on the flights, scrawl on the stairwell walls, the shut door on storey 0's landing dressed the same. Its own dice."""
    R = random.Random('tower floors')
    yl1 = ym - 0.06; yl0 = yl1 - LANDING; yb = yl0 - STEPS * RUN
    SHOE = [lin(h) for h in ('2a2420', '6a4a30', 'c8c0b0', '3a4a6a', '8a2a2a')]
    CLOTH = [lin(h) for h in ('b84a3a', '3a6a8a', 'd8c890', '5a7a4a', 'a87ab0', 'e0dcd0', '4a4a5a', 'c89a4a')]
    SPRAY = [lin(h) for h in ('2a2a30', '8a2a24', '2a4a7a', '3a6a3a')]
    STAIN, SACK, CRATE_C, GAS = lin('6f6656'), lin('cbb994'), lin('5f8a5a'), lin('3f6a9a')
    DADO = {2: lin('8fa596'), 3: lin('9a8e6a')}       # each storey's own cheap paint, worn to the plaster
    WOODS = {2: lin('6a3a2a'), 3: lin('3a4a5a')}       # and its flats' doors

    def solid_box(x0, x1, y0, y1, z0, z1, colour):
        pc.add(box(x0, x1, y0, y1, z0, z1), colour); pc.solid(x0, x1, y0, y1, z0, z1)

    def sack(x, y, z, s=0.28):
        pc.add(hull([(x + R.uniform(-s, s), y + R.uniform(-s, s) * 0.8, z + R.uniform(0, s * 1.6)) for _ in range(10)]
                    + [(x + s * 0.9 * math.cos(a), y + s * 0.7 * math.sin(a), z) for a in (0, 1.6, 3.2, 4.7)]), SACK if R.random() < 0.5 else lin('2a2a2a'))

    def bulb(x, y, f, c, k=0.75):
        pc.add(bar((x, y, c), (x, y, c - 0.5), 0.006, 4), METAL)
        pc.add(hull([(x + 0.04 * math.cos(a), y + 0.04 * math.sin(a), c - 0.5 - dz) for a in (0, 2.1, 4.2) for dz in (0.0, 0.09)]), lin('fff4d0'))
        pc.things.append(dict(light=[x, y, c - 0.65], color='#FFD9A0', intensity=k, radius=5.5))

    def shoes(x, y, f, n):
        for i in range(n):
            sx, sy = x + R.uniform(-0.3, 0.3), y + R.uniform(-0.12, 0.12)
            pc.add(place(box(-0.05, 0.05, -0.13, 0.13, 0, 0.07), (sx, sy, f), (0, 0, R.uniform(-0.6, 0.6))), R.choice(SHOE))

    def washing(x0, x1, y, z):
        pc.add(bar((x0, y, z), (x1, y, z - 0.08), 0.004, 4), lin('d0d0d0'))
        x = x0 + R.uniform(0.2, 0.5)
        while x < x1 - 0.5:
            w, h = R.uniform(0.3, 0.6), R.uniform(0.35, 0.8)
            zt = z - 0.08 * (x - x0) / (x1 - x0)
            pc.add(box(x, x + w, y - 0.01, y + 0.01, zt - h, zt), R.choice(CLOTH))
            x += w + R.uniform(0.08, 0.4)

    def scuffs(x0, x1, y, side, f, n):
        for _ in range(n):
            a = R.uniform(x0, x1 - 0.3); w, z = R.uniform(0.1, 0.5), f + R.uniform(0.05, 1.1)
            pc.add(box(a, a + w, y + side * 0.006, y + side * 0.008, z, z + R.uniform(0.04, 0.25)), STAIN)

    # The stairs: a rail up the outer wall of every flight, scrawl on the walls, the storey's number by each landing.
    for j in range(1, 5):
        top, low = fz(j) + 0.3, fz(j - 1) + 0.3
        mid = (top + low) / 2
        pc.add(bar((-SW + 0.05, yl0, top + 0.9), (-SW + 0.05, yb, mid + 0.9), 0.022), METAL)
        pc.add(bar((SW - 0.05, yb, mid + 0.9), (SW - 0.05, yl0, low + 0.9), 0.022), METAL)
        for _ in range(3):                                         # spray scrawl: a few strokes on a wall
            sx = R.choice((-SW + 0.004, SW - 0.004)); y, z = R.uniform(iy0 + 0.3, yl0 - 0.3), R.uniform(low + 0.9, low + 2.2)
            col = R.choice(SPRAY)
            for _ in range(R.randint(3, 6)):
                dy, dz = R.uniform(-0.35, 0.35), R.uniform(-0.25, 0.25)
                pc.add(bar((sx, y, z), (sx, y + dy, z + dz), 0.012, 4), col); y, z = y + dy, z + dz
        pc.add(box(SW - 0.012, SW - 0.002, yl0 + 0.3, yl0 + 0.62, top + 1.9, top + 2.15), lin('2a2a2a'))   # the storey's plate (strokes)
        for i in range(j):
            pc.add(box(SW - 0.016, SW - 0.012, yl0 + 0.34 + i * 0.06, yl0 + 0.37 + i * 0.06, top + 1.94, top + 2.11), lin('e8e0d0'))

    # Storey 0's landing: the shut door dressed (a mat, shoes, a plant in a tin), its own bulb.
    f0 = fz(0) + 0.3
    pc.add(box(-0.5, 0.5, yl1 - 0.55, yl1 - 0.05, f0, f0 + 0.008), lin('7a3a2a'))
    shoes(0.9, yl1 - 0.25, f0, 5)
    pc.add(bar((-1.45, yl1 - 0.3, f0), (-1.45, yl1 - 0.3, f0 + 0.28), 0.13, 8), lin('8a8a80'))
    pc.furniture.append(['furn_plant', -1.45, yl1 - 0.3, f0 + 0.28, 0, -1, 0])
    bulb(0.6, (yl0 + yl1) / 2, f0, fz(1))

    for j in TOWER_STOREYS:
        f, c = fz(j) + 0.3, fz(j + 1)
        dado, leaf = DADO[j], WOODS[j]
        # Collision: the corridor and the doorway off the landing (the building is solid there).
        pc.carve(ix0, ix1, ym + 0.06, cf - 0.06, f, c)
        pc.carve(*stair_door, ym - 0.06, ym + 0.06, f, f + DH)
        for x0, x1 in ((stair_door[0] - 0.06, stair_door[0]), (stair_door[1], stair_door[1] + 0.06)):
            pc.add(box(x0, x1, ym - 0.1, ym + 0.1, f, f + DH), WOOD_DARK)
        # Its back wall either side of the stairwell, the lift in it; its front wall, the two flats' doorways.
        for x0, x1 in ((ix0, lift[0]), (lift[1], -SW - 0.15), (SW + 0.15, ix1)):
            solid_box(x0, x1, ym - 0.06, ym + 0.06, f, c, PLASTER)
        solid_box(*lift, ym - 0.06, ym + 0.06, f, c, PLASTER)
        lm = (lift[0] + lift[1]) / 2
        gap = 0.18 if j == 3 else 0.0                            # storey 3's leaves pried apart: dark behind
        for x0, x1, dx in ((lift[0], lm, -gap), (lm, lift[1], gap)):
            pc.add(box(x0 + 0.01 + dx, x1 - 0.01 + dx, ym + 0.06, ym + 0.09, f, f + DH), LIFT)
        if gap: pc.add(box(lm - gap, lm + gap, ym + 0.055, ym + 0.06, f, f + DH), lin('0c0c0c'))
        pc.add(box(lm - 0.25, lm + 0.2, ym + 0.09, ym + 0.095, f + 1.3, f + 1.65), lin('d8cdb0'))   # a card taped on it
        pc.add(box(lift[1] + 0.15, lift[1] + 0.27, ym + 0.06, ym + 0.09, f + 1.0, f + 1.25), METAL)
        edges = [ix0, door[0], door[1], ndoor[0], ndoor[1], ix1]
        for x0, x1 in zip(edges[::2], edges[1::2]): solid_box(x0, x1, cf - 0.06, cf + 0.06, f, c, PLASTER)
        for a, b in (door, ndoor):
            pc.add(box(a, b, cf - 0.06, cf + 0.06, f + DH, c), PLASTER)
            pc.add(box(a - 0.06, a, cf - 0.1, cf + 0.1, f, f + DH), WOOD_DARK)
            pc.add(box(b, b + 0.06, cf - 0.1, cf + 0.1, f, f + DH), WOOD_DARK)
        # The doors: the north flat's shut behind a steel gate; storey 2's south door open, storey 3's padlocked.
        for a, b, shut in ((ndoor[0], ndoor[1], True), (door[0], door[1], j == 3)):
            if shut:
                solid_box(a, b, cf - 0.03, cf + 0.03, f, f + DH, leaf)
                pc.add(box(b - 0.25, b - 0.2, cf - 0.06, cf - 0.03, f + 1.0, f + 1.05), METAL)
            else:
                pc.carve(a, b, cf - 0.06, cf + 0.06, f, f + DH)
                pc.add(box(a, a + 0.04, cf + 0.06, cf + 0.06 + (b - a) - 0.05, f, f + DH - 0.02), leaf)   # swung back in
        for x in [ndoor[0] + 0.05 + i * 0.12 for i in range(11)]:          # the north door's gate, its bars
            pc.add(box(x, x + 0.02, cf - 0.11, cf - 0.09, f, f + DH - 0.05), METAL)
        for z in (f + 0.1, f + 1.1, f + DH - 0.15):
            pc.add(box(ndoor[0] + 0.02, ndoor[1] - 0.02, cf - 0.12, cf - 0.08, z, z + 0.04), METAL)
        pc.solid(ndoor[0], ndoor[1], cf - 0.12, cf - 0.06, f, f + DH)
        if j == 3:                                                        # a hasp and padlock on the south door
            pc.add(box(door[1] - 0.2, door[1] - 0.05, cf - 0.05, cf - 0.03, f + 1.1, f + 1.16), METAL)
            pc.add(box(door[1] - 0.14, door[1] - 0.08, cf - 0.08, cf - 0.05, f + 1.02, f + 1.12), lin('b08a3a'))
        # Floor, paint, stains, grit.
        pc.add(box(ix0, ix1, ym + 0.06, cf - 0.06, f, f + 0.004), CORRIDOR_FLOOR)
        grit(pc, True, ym + 0.06, ix0, ix1, 1, f + 0.004, (stair_door, lift)); grit(pc, True, cf - 0.06, ix0, ix1, -1, f + 0.004, (door, ndoor))
        for y, s, gaps in ((ym + 0.06, 1, (stair_door, lift)), (cf - 0.06, -1, (door, ndoor))):
            e = [ix0] + [v for g in sorted(gaps) for v in g] + [ix1]
            for x0, x1 in zip(e[::2], e[1::2]):
                pc.add(box(x0, x1, y + s * 0.001, y + s * 0.005, f, f + 1.25), dado)
                pc.add(box(x0, x1, y + s * 0.001, y + s * 0.006, f + 1.25, f + 1.29), lin('5a5a4a'))
                scuffs(x0, x1, y, s, f, int((x1 - x0) * 1.5))
        for _ in range(4):                                                 # damp in the ceiling
            x, y = R.uniform(ix0 + 0.5, ix1 - 1.5), R.uniform(ym + 0.3, cf - 0.6)
            pc.add(hull([(x + R.uniform(0, 1.4), y + R.uniform(0, 0.6), c - 0.003 - R.uniform(0, 0.002)) for _ in range(8)]), STAIN)
        # The meter box by the lift, its wires looped off along the ceiling.
        mx = -2.7
        pc.add(box(mx - 0.35, mx + 0.35, ym + 0.06, ym + 0.2, f + 1.6, f + 2.25), lin('8c8c84'))
        for i in range(5):
            x = mx - 0.25 + i * 0.12
            pc.add(bar((x, ym + 0.14, f + 2.25), (x + R.uniform(-0.2, 0.2), ym + 0.12, c - 0.02), 0.008, 4), lin('1a1a1a'))
        for i in range(3):
            x1 = R.uniform(ix0 + 0.5, ix1 - 0.5); y = ym + 0.1 + i * 0.05
            pc.add(bar((mx, y, c - 0.05), ((mx + x1) / 2, y, c - 0.35), 0.007, 4), lin('1a1a1a'))
            pc.add(bar(((mx + x1) / 2, y, c - 0.35), (x1, y, c - 0.05), 0.007, 4), lin('1a1a1a'))
        bulb(-1.0, (ym + cf) / 2, f, c, 0.8 if j == 2 else 0.55)
        # People's things outside their doors (along the walls: the corridor stays clear to walk).
        if j == 2:
            pc.add(box(door[0] + 0.1, door[1] - 0.1, cf - 0.6, cf - 0.08, f, f + 0.008), lin('6a5a3a'))   # a mat
            shoes((door[0] + door[1]) / 2 - 0.9, cf - 0.25, f, 6)
            pc.furniture.append(['furn_plastic_chair', -6.3, cf - 0.4, f, 0, -1, 1])
            pc.furniture.append(['furn_plant', 2.0, cf - 0.35, f, 0, -1, 1])
            for x in (6.2, 6.6, 7.1): sack(x, ym + 0.35, f)
            pc.add(bar((7.9, ym + 0.35, f), (7.9, ym + 0.35, f + 0.55), 0.15, 10), GAS); pc.solid(7.75, 8.05, ym + 0.2, ym + 0.5, f, f + 0.55)
            washing(ix0 + 0.3, ix0 + 3.2, (ym + cf) / 2 + 0.3, c - 0.35)
        else:
            # a bike against the back wall, crates stacked, sacks, a broken chair
            bx = 5.4
            for wx in (bx - 0.55, bx + 0.55):
                pc.add(bar((wx, ym + 0.2, f + 0.33), (wx, ym + 0.23, f + 0.33), 0.33, 14), lin('1a1a1a'))
            for p0, p1 in (((bx - 0.55, f + 0.33), (bx, f + 0.4)), ((bx, f + 0.4), (bx + 0.55, f + 0.33)),
                           ((bx, f + 0.4), (bx - 0.2, f + 0.85)), ((bx - 0.2, f + 0.85), (bx + 0.4, f + 0.85)),
                           ((bx + 0.4, f + 0.85), (bx + 0.55, f + 0.33)), ((bx + 0.45, f + 0.85), (bx + 0.5, f + 1.0))):
                pc.add(bar((p0[0], ym + 0.215, p0[1]), (p1[0], ym + 0.215, p1[1]), 0.016, 5), lin('8a2a24'))
            pc.solid(bx - 0.9, bx + 0.9, ym + 0.06, ym + 0.4, f, f + 1.0)
            for i, (x, z) in enumerate(((7.4, 0.0), (7.4, 0.32), (8.0, 0.0))):
                solid_box(x, x + 0.5, ym + 0.1, ym + 0.45, f + z, f + z + 0.3, CRATE_C)
            for x in (-6.0, -5.6): sack(x, cf - 0.35, f)
            pc.add(place(box(-0.22, 0.22, -0.22, 0.22, 0, 0.05), (-7.4, cf - 0.4, f + 0.2), (math.radians(70), 0, 0.5)), WOOD_DARK)
            shoes(ndoor[0] - 0.6, cf - 0.25, f, 3)
            washing(2.0, 5.0, (ym + cf) / 2 - 0.2, c - 0.3)

    # Storey 2's south flat, open: one room and a curtained-off back room, a family's whole life in it.
    j = 2
    f, c = fz(j) + 0.3, fz(j + 1)
    pc.carve(ix0, -0.06, cf + 0.06, iy1, f, c)
    solid_box(-0.06, 0.06, cf + 0.06, iy1, f, c, PLASTER)                  # the party wall
    pc.add(box(ix0, -0.06, cf + 0.06, iy1, f, f + 0.004), BARE_FLOOR)
    pc.add(box(-3.0, -0.06, cf + 0.06, cf + 1.3, f + 0.004, f + 0.005), LINO)
    pc.add(box(-7.6, -3.4, 3.4, 7.0, f + 0.004, f + 0.012), RUG_EDGE)
    pc.add(box(-7.4, -3.6, 3.6, 6.8, f + 0.012, f + 0.02), lin('7a4a3a'))
    pc.add(box(ix0, -0.06, cf + 0.06, iy1, c - 0.012, c - 0.002), lin('ddd6c8'))
    grit(pc, False, ix0, cf + 0.06, iy1, 1, f + 0.004)
    # The back room: a partition with a doorway, a sheet hung in it half drawn.
    ry, rx = 1.8, -5.0
    solid_box(ix0, -7.6, ry - 0.06, ry + 0.06, f, c, PLASTER); solid_box(-6.6, rx + 0.06, ry - 0.06, ry + 0.06, f, c, PLASTER)
    pc.add(box(-7.6, -6.6, ry - 0.06, ry + 0.06, f + DH, c), PLASTER)
    solid_box(rx - 0.06, rx + 0.06, cf + 0.06, ry, f, c, PLASTER)
    pc.add(bar((-7.6, ry + 0.1, f + DH - 0.05), (-6.6, ry + 0.1, f + DH - 0.05), 0.01, 4), METAL)
    for i in range(4):
        pc.add(box(-7.6 + i * 0.1, -7.5 + i * 0.1, ry + 0.08 + 0.03 * (i % 2), ry + 0.11 + 0.03 * (i % 2), f + 0.02, f + DH - 0.05), lin('c8b48a'))
    for i, (x, y) in enumerate(((-8.6, -0.6), (-7.0, 0.3))):                # mattresses on the floor, blankets, pillows
        pc.add(box(x - 0.45, x + 0.45, y - 0.95, y + 0.95, f, f + 0.14), lin('d8d0bc'))
        pc.add(box(x - 0.47, x + 0.47, y - 0.4, y + 0.97, f + 0.14, f + 0.19), CLOTH[i * 3 % len(CLOTH)])
        pc.add(box(x - 0.3, x + 0.3, y - 0.9, y - 0.6, f + 0.14, f + 0.24), lin('ece6d8'))
    for x, y in ((-5.7, -1.3), (-5.6, -0.6)): sack(x, y, f, 0.25)
    pc.furniture.append(['furn_suitcase', -6.0, 1.2, f, 0, 1, 1])
    washing(ix0 + 0.3, rx - 0.3, -1.6, c - 0.3)
    for i in range(5):                                                      # clothes on nails along the wall
        pc.add(box(ix0 + 0.005, ix0 + 0.03, -1.4 + i * 0.5, -1.0 + i * 0.5, f + 1.0, f + 1.7), R.choice(CLOTH))
    # The kitchen corner: a table with a gas ring and a bottle under it, a tub for washing up, water in jugs, jars.
    kx = -2.6
    pc.add(box(kx, -0.1, cf + 0.12, cf + 0.72, f + 0.74, f + 0.78), lin('c8c0a8'))
    for x in (kx + 0.05, -0.15):
        for y in (cf + 0.17, cf + 0.67): pc.add(box(x - 0.025, x + 0.025, y - 0.025, y + 0.025, f, f + 0.74), METAL)
    pc.solid(kx, -0.1, cf + 0.12, cf + 0.72, f, f + 0.78)
    pc.add(bar((-0.7, cf + 0.42, f + 0.78), (-0.7, cf + 0.42, f + 0.84), 0.14, 10), lin('2a2a2a'))
    pc.add(bar((-0.7, cf + 0.42, f), (-0.7, cf + 0.42, f + 0.5), 0.15, 10), GAS)
    pc.add(bar((-1.6, cf + 0.42, f + 0.78), (-1.6, cf + 0.42, f + 0.95), 0.22, 10), lin('3a6a9a'))
    pc.furniture.append(['furn_enamel_pot', -0.7, cf + 0.42, f + 0.84, 0, 1, 0])
    pc.furniture.append(['furn_jug', -2.3, cf + 0.4, f + 0.78, 0, 1, 0])
    for i in range(3): pc.add(bar((-2.9 + i * 0.25, cf + 0.25, f), (-2.9 + i * 0.25, cf + 0.25, f + 0.45), 0.11, 8), lin('e8e8e0'))
    pc.add(box(kx, -0.1, cf + 0.07, cf + 0.32, f + 1.5, f + 1.53), WOOD)
    for i in range(6): pc.add(bar((kx + 0.15 + i * 0.4, cf + 0.2, f + 1.53), (kx + 0.15 + i * 0.4, cf + 0.2, f + 1.7), 0.05, 6), R.choice((lin('c89a4a'), lin('8a3a2a'), lin('e0dcd0'))))
    # The room: cushions round the walls, a low table with tea out, the TV on a crate, plastic chairs, a heater.
    for x0, x1, y0, y1 in ((ix0, ix0 + 0.7, 3.0, 7.8), (ix0 + 0.7, -4.0, iy1 - 0.7, iy1)):
        pc.add(box(x0, x1, y0, y1, f, f + 0.12), lin('7a3a3a'))
        pc.add(box(x0 + 0.02, x1 - 0.02, y0 + 0.02, y1 - 0.02, f + 0.12, f + 0.16), lin('a85a3a'))
    for y in (3.4, 4.4, 5.4, 6.4, 7.3): pc.add(box(ix0, ix0 + 0.2, y - 0.35, y + 0.35, f + 0.16, f + 0.6), R.choice(CLOTH))
    pc.furniture.append(['furn_coffee_table', -6.4, 5.2, f, 1, 0, 1])
    pc.furniture.append(['furn_tea_set', -6.4, 5.2, f + sizes['furn_coffee_table'][1], 1, 0, 0])
    solid_box(-2.3, -1.5, 5.0, 5.6, f, f + 0.5, CRATE_C)
    pc.furniture.append(['furn_tv', -1.9, 5.3, f + 0.5, -1, 0, 0])
    pc.furniture.append(['furn_plastic_chair', -4.2, 4.0, f, -1, 0, 1])
    pc.furniture.append(['furn_plastic_chair_green', -4.0, 6.3, f, -1, 0, 1])
    pc.add(bar((-0.5, 3.0, f), (-0.5, 3.0, f + 0.55), 0.18, 12), lin('4a5a4a')); pc.solid(-0.7, -0.3, 2.8, 3.2, f, f + 0.55)   # the heater
    pc.add(bar((-0.5, 3.0, f + 0.55), (-0.5, 3.0, c - 0.6), 0.05, 6), METAL)
    pc.add(bar((-0.5, 3.0, c - 0.6), (-0.06, 3.0, c - 0.6), 0.05, 6), METAL)
    pc.furniture.append(['furn_picture', -0.075, 6.2, f + 1.6, -1, 0, 0])
    pc.furniture.append(['furn_plant', -0.5, iy1 - 0.45, f, -1, 0, 1])
    for side in (-1, 1):                                                    # a sheet each side of the balcony door
        x0 = door_x + 1.3 if side > 0 else door_x - 1.3 - 0.6
        pc.add(box(x0, x0 + 0.6, iy1 - 0.1, iy1 - 0.08, f + 0.1, f + 2.7), lin('b8c4c8'))
    pc.add(bar((door_x - 1.9, iy1 - 0.09, f + 2.72), (door_x + 1.9, iy1 - 0.09, f + 2.72), 0.01, 4), METAL)
    washing(-3.6, -0.6, 7.6, c - 0.35)
    bulb(-4.6, 4.8, f, c, 1.0)
    bulb(-7.0, -0.4, f, c, 0.5)


def store(pc, fz, X0, X1, Y0, Y1, WALL, G, partition, shops, sw):
    """The start block's ground floor, the way out after the rocket (matthew: "once the rpg hits and you fall, your goal is
    to slip into the alleyway, so make the bottom floor of the tower look like a convenience store"; "the alley is to hide
    from the helicopter"). The stairs come on down from the first storey (stairwell's to_ground) through a doorway into a
    corner shop: lino, three aisles of shelving, shelves up the side wall, drinks fridges, a counter with its till and
    cigarettes, fruit and sacks by the shuttered front (one shutter half up: the street, and the helicopter, past it),
    things knocked off the shelves by the blast. A door by the counter into the back (past the shop, not round it), a stock
    room behind the lobby and the stairs, whose back door stands open onto the alley along
    the block's north end (port_prologue_edits.py builds the alley). The front stays shut: its collision is the wall.
    Its own dice (the piece's run as before). Where you land after the fall, a zone moves the objective on."""
    R = random.Random(23)
    F0 = fz(0) + 0.3                                       # the first storey's floor: the stairs' last landing
    ix0, ix1, iy0, iy1 = X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL
    ym = Y0 + (Y1 - Y0) * partition                        # the stairwell's front wall: the store's back wall
    yl1 = ym - 0.06; yl0 = yl1 - LANDING; yb = yl0 - STEPS * RUN
    LX = X0 + sw * len(shops)                              # the shops' bays end here: past it the block's lobby (shut)
    sdoor, kdoor = (0.15, 1.7), (1.7, 3.0)                 # the stairs' doorway into the store; the back's, by the counter (y)
    LB = 3.0                                               # the lobby's back wall (y): behind it the stock room runs on
    bdoor = (-8.4, -7.0)                                   # the back door in the north wall (y), onto the alley
    DH = 2.3
    CARD, CEIL = lin('a8875a'), lin('ece6da')

    # Collision: the solid ground floor emptied where the rooms are; a floor under everything.
    pc.carve(ix0, LX, ym + 0.06, iy1, 0.0, G)
    pc.carve(SW + 0.15, ix1, iy0, ym - 0.06, 0.0, G)
    pc.carve(LX + 0.12, ix1, ym - 0.07, LB, 0.0, G)
    pc.carve(-SW, SW, iy0, ym - 0.06, 0.0, F0)
    pc.carve(*sdoor, ym - 0.07, ym + 0.07, 0.0, DH)
    pc.carve(LX - 0.01, LX + 0.13, *kdoor, 0.0, DH)
    pc.carve(ix1 - 0.01, X1 + 0.2, *bdoor, 0.0, DH)
    pc.solid(ix0, ix1, iy0, iy1, -0.3, 0.0)

    def solid_box(x0, x1, y0, y1, z0, z1, colour):
        pc.add(box(x0, x1, y0, y1, z0, z1), colour); pc.solid(x0, x1, y0, y1, z0, z1)

    # The last flight: down the left half from the first storey's landing to a landing at the back, back down the right
    # half to the ground floor; the stairwell's walls down to the ground, its doorway into the store.
    rise = F0 / (2 * STEPS)
    pc.solid(-SW, SW, yl0, yl1, G, F0)                     # the first storey's landing (the slab over the store draws it)
    for i in range(1, STEPS + 1):
        t = F0 - rise * i
        solid_box(-SW, -0.05, yl0 - RUN * i, yl0 - RUN * (i - 1), t - 0.22, t, CONCRETE)
    mid = F0 - rise * STEPS
    solid_box(-SW, SW, iy0, yb, mid - 0.3, mid, CONCRETE)
    for i in range(1, STEPS + 1):
        t = mid - rise * i
        solid_box(0.05, SW, yb + RUN * (i - 1), yb + RUN * i, 0.0, t, CONCRETE)   # (built up solid from the floor)
    solid_box(-0.05, 0.05, yb, yl0, 0.0, F0, PLASTER)      # the wall between the flights
    solid_box(-SW - 0.15, -SW, iy0, ym + 0.06, 0.0, F0, PLASTER)
    solid_box(SW, SW + 0.15, iy0, ym + 0.06, 0.0, F0, PLASTER)
    for x0, x1 in ((-SW - 0.15, sdoor[0]), (sdoor[1], SW + 0.15)):
        solid_box(x0, x1, ym - 0.06, ym + 0.06, 0.0, F0, PLASTER)
    pc.add(box(*sdoor, ym - 0.06, ym + 0.06, DH, F0), PLASTER)
    pc.add(bar((0.05, yb + 0.05, mid + 1.0), (SW - 0.05, yb + 0.05, mid + 1.0), 0.03), METAL)   # a rail at the turn
    pc.add(box(-SW, SW, iy0, ym - 0.06, 0.0, 0.004), CONCRETE)   # (nothing below 0: the model stands on its lowest point)
    pc.things.append(dict(light=[0.0, (iy0 + yl1) / 2, mid + 1.6], color='#FFD9A0', intensity=0.8, radius=5.0))

    # The store's walls: its back wall (the stairs' doorway), the lobby's wall (the doorway into the back), the lobby's
    # back wall (the stock room runs on behind it).
    solid_box(ix0, -SW - 0.15, ym - 0.06, ym + 0.06, 0.0, G, PLASTER)
    solid_box(SW + 0.15, LX + 0.12, ym - 0.06, ym + 0.06, 0.0, G, PLASTER)
    for x0, x1 in ((sdoor[0] - 0.06, sdoor[0]), (sdoor[1], sdoor[1] + 0.06)):   # door frames
        pc.add(box(x0, x1, ym - 0.1, ym + 0.1, 0.0, DH), WOOD_DARK)
    solid_box(LX, LX + 0.12, ym + 0.06, kdoor[0], 0.0, G, PLASTER)
    solid_box(LX, LX + 0.12, kdoor[1], iy1, 0.0, G, PLASTER)
    pc.add(box(LX, LX + 0.12, *kdoor, DH, G), PLASTER)
    for y0, y1 in ((kdoor[0] - 0.06, kdoor[0]), (kdoor[1], kdoor[1] + 0.06)):
        pc.add(box(LX - 0.04, LX + 0.16, y0, y1, 0.0, DH), WOOD_DARK)
    solid_box(LX + 0.12, ix1, LB, LB + 0.12, 0.0, G, PLASTER)

    # The ceiling: pale, strip lights (two of them out). The floor is a model (furn_shop_floor, below).
    pc.add(box(ix0, LX, ym + 0.06, iy1, G - 0.012, G - 0.002), CEIL)
    for x in (-7.5, -4.5, -1.5, 1.5, 4.0):
        for y in (-1.5, 2.0, 5.5):
            out = (x, y) in ((-4.5, 2.0), (4.0, -1.5))
            pc.add(box(x - 0.65, x + 0.65, y - 0.09, y + 0.09, G - 0.07, G - 0.012), METAL)
            pc.add(box(x - 0.6, x + 0.6, y - 0.05, y + 0.05, G - 0.09, G - 0.07), lin('9a9c98') if out else lin('fbfcf6'))
    pc.add(bar((1.5 - 0.6, 5.5, G - 0.09), (1.5 + 0.45, 5.6, G - 0.75), 0.03, 6), lin('fbfcf6'))   # one hanging by its wire
    for x, y, col, k in ((-4.5, -0.5, '#E8F0FF', 1.1), (-4.5, 5.0, '#E8F0FF', 1.1), (1.5, 2.0, '#E8F0FF', 0.9)):
        pc.things.append(dict(light=[x, y, G - 0.4], color=col, intensity=k, radius=8.0))

    # What stands in the shop: Art/build_shop.py's models (matthew: "The shop looks ai bro fix it"): shelving with printed
    # goods, the side wall's and back wall's shelves, the fridges with their glass gone, the counter and its till, scale and
    # abacus, the cigarettes behind it under the no-credit sign, fruit, sacks, a freezer and bread by the shuttered front,
    # what the blast knocked down, a terrazzo floor and tiles to the waist. Each model is placed by its footprint's middle
    # and the way its front faces (port_prologue_edits.py); the collision stays as boxes, as before.
    def shop(name, x, y, z, fx, fy):
        pc.furniture.append(['furn_shop_' + name, round(x, 4), round(y, 4), round(z, 4), fx, fy, False])
    yf = (ym + 0.06 + iy1) / 2                             # the shop floor's middle (y)
    shop('floor', (ix0 + LX) / 2, yf, 0.0, 0, -1)
    shop('tiles_side', ix0 + 0.0075, yf, 0.0, 1, 0)
    shop('tiles_lx_a', LX - 0.0075, (ym + 0.06 + kdoor[0] - 0.06) / 2, 0.0, -1, 0)
    shop('tiles_lx_b', LX - 0.0075, (kdoor[1] + 0.06 + iy1) / 2, 0.0, -1, 0)
    shop('tiles_back_a', (ix0 - SW - 0.15) / 2, ym + 0.0675, 0.0, 0, 1)
    shop('tiles_back_b', (SW + 0.15 + LX) / 2, ym + 0.0675, 0.0, 0, 1)

    # Three aisles of shelving (front to back), goods both sides; one shelf knocked crooked; what fell, between them.
    gy0, gy1 = -1.8, 3.4
    for gx, name in ((-6.6, 'gondola_a'), (-3.9, 'gondola_b'), (-1.2, 'gondola_c')):
        shop(name, gx, (gy0 + gy1) / 2, 0.0, 1, 0)
        pc.solid(gx - 0.45, gx + 0.45, gy0, gy1, 0.0, 1.55)
    shop('floor_mess', -4.094, 0.746, 0.008, 0, -1)        # (built where it lies: its middle, Art/build_shop.py's log)

    # Shelves up the side wall and along the back wall, floor to head height.
    shop('wall_side', ix0 + 0.228, (ym + 0.1 + 4.0) / 2, 0.0, 1, 0)
    pc.solid(ix0, ix0 + 0.45, ym + 0.1, 4.0, 0.0, 2.1)
    shop('wall_back', (ix0 + 0.5 - SW - 0.4) / 2, ym + 0.07 + 0.24, 0.0, 0, 1)
    pc.solid(ix0 + 0.5, -SW - 0.4, ym + 0.07, ym + 0.52, 0.0, 2.1)
    shop('sign_coupon', 3.6, ym + 0.064, 1.45, 0, 1)        # the ration-coupon notice by the back door

    # Drinks fridges along the side wall at the front, dark (no power), their glass doors gone.
    shop('fridges', ix0 + 0.421, 4.3 + 1.5 * 1.05, 0.0, 1, 0)
    pc.solid(ix0, ix0 + 0.8, 4.3, 4.3 + 3 * 1.05, 0.0, 2.05)
    shop('sign_advert', ix0 + 0.004, 8.0, 1.55, 1, 0)

    # The counter by the lobby wall, the till on it, cigarettes on the wall behind, a stool and tea glasses.
    cx0, cx1, cy0, cy1 = 2.4, 3.0, 3.4, 7.8
    shop('counter', 4.128, 5.6, 0.0, 0, -1)                 # (built where it stands: its middle, Art/build_shop.py's log)
    pc.solid(cx0 - 0.05, LX, cy0 - 0.05, cy1 + 0.05, 0.0, 1.0)
    shop('cigarettes', LX - 0.128, 5.7, 1.22, -1, 0)
    shop('sign_credit', LX - 0.004, 5.7, 2.42, -1, 0)       # "no credit given, not even to you"
    shop('sign_prices', LX - 0.004, 3.72, 1.32, -1, 0)
    shop('sign_calendar', LX - 0.004, 8.0, 1.45, -1, 0)
    pc.furniture.append(['furn_plastic_chair', 4.6, 5.8, 0.0, -1, 0, False])
    pc.furniture.append(['furn_tea_set', 2.7, 6.9, 1.0, -1, 0, False])

    # By the shuttered front: crates of fruit on a stepped stand, sacks of rice, a bread rack, a chest freezer.
    shop('fruit', -7.4, 7.6, 0.0, 0, -1)
    pc.solid(-8.9, -5.9, 7.05, 8.15, 0.0, 0.85)
    shop('sacks', -4.9, 7.9, 0.0, 0, -1)
    pc.solid(-5.5, -4.3, 7.6, 8.2, 0.0, 0.85)
    shop('freezer', -2.5, 7.825, 0.0, 0, -1)
    pc.solid(-3.4, -1.6, 7.4, 8.25, 0.0, 0.9)
    shop('bread', 1.2, 8.15, 0.0, 0, -1)
    pc.solid(0.6, 1.8, 7.9, 8.4, 0.0, 1.5)

    # The stock room: bare, cardboard boxes stacked up, a steel rack, crates of bottles; the back door open.
    for y0, y1, x0 in ((iy0, ym - 0.06, SW + 0.15), (ym - 0.06, LB, LX + 0.12)):
        pc.add(box(x0, ix1, y0, y1, 0.0, 0.004), lin('8f897e'))
        pc.add(box(x0, ix1, y0, y1, G - 0.012, G - 0.002), CEIL)
    for x0, y0, n in ((2.2, -9.5, 3), (3.0, -9.5, 2), (3.8, -9.5, 3), (4.6, -9.5, 1), (2.2, -8.6, 2), (2.2, -7.7, 1), (6.6, -9.5, 2)):
        shop('boxes_%d' % n, x0 + 0.375, y0 + 0.375, 0.0, 0, -1)
        pc.solid(x0, x0 + 0.78, y0, y0 + 0.78, 0.0, n * 0.5)
    rx0, rx1, ry0, ry1 = ix1 - 0.65, ix1, -3.6, 2.6        # a steel rack along the north wall, behind the lobby
    pc.add(box(rx0, rx1, ry0, ry1, 0.0, 0.05), METAL)
    for z in (0.05, 0.75, 1.45, 2.1):
        pc.add(box(rx0, rx1, ry0, ry1, z, z + 0.03), METAL)
    for x in (rx0, rx1 - 0.05):
        for y in (ry0, (ry0 + ry1) / 2, ry1 - 0.05):
            pc.add(box(x, x + 0.05, y, y + 0.05, 0.0, 2.15), METAL)
    for z in (0.08, 0.78, 1.48):
        y = ry0 + 0.1
        while y < ry1 - 0.2:
            w = R.uniform(0.3, 0.7)
            pc.add(box(rx0 + 0.05, rx1 - 0.05, y, min(y + w, ry1 - 0.1), z, z + R.uniform(0.25, 0.6)), R.choice((CARD, CARD, lin('c43c2c'), lin('e8e2d0'))))
            y += w + 0.04
    pc.solid(rx0, rx1, ry0, ry1, 0.0, 2.15)
    shop('crates', 8.125, -9.225, 0.0, 0, -1)                            # crates of empties
    pc.solid(7.6, 8.65, -9.4, -9.05, 0.0, 0.3)
    pc.things.append(dict(light=[6.0, -7.0, G - 0.4], color='#FFD9A0', intensity=0.9, radius=6.0))
    pc.things.append(dict(light=[7.5, 0.0, G - 0.4], color='#FFD9A0', intensity=0.7, radius=5.0))
    # The back door: a steel door swung out flat against the wall, a bulb over it (its step down: the alley's).
    cut(pc.shell, [box(ix1 - 0.1, X1 + 0.1, *bdoor, 0.0, DH)])
    pc.add(box(ix1, X1, bdoor[0] - 0.06, bdoor[0], 0.0, DH), WOOD_DARK)
    pc.add(box(ix1, X1, bdoor[1], bdoor[1] + 0.06, 0.0, DH), WOOD_DARK)
    pc.add(box(ix1, X1, *bdoor, DH, DH + 0.06), WOOD_DARK)
    pc.add(box(X1 + 0.02, X1 + 0.07, bdoor[1], bdoor[1] + 1.35, 0.02, DH - 0.03), lin('4a5a52'))
    pc.add(box(X1, X1 + 0.15, (bdoor[0] + bdoor[1]) / 2 - 0.08, (bdoor[0] + bdoor[1]) / 2 + 0.08, DH + 0.15, DH + 0.3), lin('fbfcf6'))
    pc.things.append(dict(light=[X1 + 0.4, (bdoor[0] + bdoor[1]) / 2, DH + 0.2], color='#FFE2B0', intensity=0.7, radius=5.0))

    # Where you land after the fall (the rocket's shaft in the first storey's north flat): the objective moves on to the
    # alley, and Rook says so (Content/story.json: bark "pro_landed", the objective with zone "Pro_Landed").
    f1 = fz(1) + 0.3
    hx0, hx1, hy0, hy1 = NORTH_HOLE
    pc.things.append(dict(box=[hx0, hx1, hy0, hy1, f1, f1 + 2.0], solid=False, hidden=True, tag='Pro_Landed', bark='pro_landed'))


# The war's marks along the prologue's way down (the coordinator: "make the whole route the player walks in the prologue
# look like a war zone"): Art/hq's high-detail war models (furn_war_*, sizes in FURNITURE) placed as furniture, fixed (no
# dice: a rerun places the same), sparse enough to read. The first storey's north flat (the one the rocket's shaft drops you
# in) worst: dust and chunks under the shaft, the ceiling spalled and its cables hanging by it, window glass blown in, the
# armchair burnt where it stood; its door blown out into the corridor, soot round the blast's breach to the stairs, the
# corridor's far end down (a fallen slab under the broken ceiling); on the way down cracked stairwell walls, a burst of fire
# by the first storey's landing and its spent cases, a crack and a spill of plaster in the corridors seen off the landings;
# in the shop glass from the fridges, a spalled ceiling with dust and grit under it, a batten hanging off its chain over
# an aisle, cables down, a burst of fire on the back wall (it faces the street through the shutters), spent cases by the
# back's doorway, a burn in the stock room; in the alley sandbags and spent cases by its mouth, a burnt-out fire, rubble at
# its shut end. Wall marks stand 1.5 mm off the wall (their back face), ceiling pieces 1.5 mm under the ceiling's paint,
# floor marks on the floor; the solid pieces (rubble, slab, sandbags, the armchair) stand off every way walked.
WAR_SOLID = {'furn_war_rubble_large', 'furn_war_rubble_small', 'furn_war_slab_fallen', 'furn_war_sandbags', 'furn_war_burnt_armchair'}


def war_zone(pc, fz, X0, X1, Y0, Y1, WALL, G, partition):
    sizes = json.load(open(FURNITURE))
    ix0, ix1, iy0, iy1 = X0 + WALL, X1 - WALL, Y0 + WALL, Y1 - WALL
    ym = Y0 + (Y1 - Y0) * partition                   # the stairwell's front / the corridors' back wall
    cf = ym + 0.06 + CORRIDOR                         # the corridors' front wall
    cb, cfr = ym + 0.06, cf - 0.06                    # the corridors' faces: back (faces +y), front (faces -y)
    E, W_, N, S_ = (1, 0), (-1, 0), (0, 1), (0, -1)
    OFF = 0.0015                                      # a mark's back stands this far off what holds it
    placed = []

    def put(name, x, y, z, face):
        e = ['furn_war_' + name, round(x, 4), round(y, 4), round(z, 4), face[0], face[1], int('furn_war_' + name in WAR_SOLID)]
        pc.furniture.append(e); placed.append(e)

    def on_wall(name, axis, at, side, u, zb):
        """A wall mark on the wall face at y = at (axis 'y': the wall runs along x, u is x) or x = at (axis 'x', u is y);
        side: which way the face looks (the room's side), zb: its bottom."""
        d = sizes['furn_war_' + name][2]
        off = side * (d / 2 + OFF)
        if axis == 'y': put(name, u, at + off, zb, (0, side))
        else: put(name, at + off, u, zb, (side, 0))

    def on_ceiling(name, x, y, ceil, face):
        put(name, x, y, ceil - OFF - sizes['furn_war_' + name][1], face)

    f1, c1 = fz(1) + 0.3, fz(2)                       # the first storey: its floor, its ceiling (the slab over it)
    paint = 0.012                                     # the flats' and the shop's ceiling paint hangs this far under the slab

    # The first storey's north flat (big_flat: yours moved across the party wall). The armchair burnt where it stood
    # (moved a little off the coffee table: the burnt frame is wider), the floor scorched under it.
    for e in list(pc.furniture):
        if e[0] == 'furn_armchair' and abs(e[1] - 2.41) < 0.05 and abs(e[2] - 4.27) < 0.05 and abs(e[3] - f1) < 0.05:
            pc.furniture.remove(e)
    put('scorch_floor', 2.3, 4.05, f1, E)
    put('burnt_armchair', 2.22, 3.98, f1, N)
    put('debris_floor', 4.7, 5.5, f1, S_)             # under the shaft, banked toward the front
    put('debris_floor', 7.3, 2.2, f1, E)              # blown out toward the kitchen, thinning
    put('glass_floor', 2.22, iy1 - 0.76, f1, S_)      # its window's glass, in on the floor
    on_ceiling('ceiling_damage', 6.45, 5.0, c1 - paint, N)   # the ceiling spalled off by the shaft
    on_ceiling('cables_hanging', 3.6, 2.45, c1 - paint, N)   # and its wiring torn out, hanging

    # Its corridor: the door blown out across it, soot round the breach to the stairs (STOREY_BREACH), the spalled
    # ceiling over it; the far end down: a slab of ceiling on the floor under the hole it left, cables hanging.
    put('door_blown', 8.05, (cb + cfr) / 2, f1, E)
    on_wall('scorch_wall', 'y', cb, 1, STOREY_BREACH[1] + 1.25, f1)
    on_ceiling('ceiling_damage', 3.2, (cb + cfr) / 2, c1, E)
    put('slab_fallen', -7.8, (cb + cfr) / 2, f1, N)
    on_ceiling('ceiling_damage', -7.5, (cb + cfr) / 2 + 0.05, c1, W_)
    on_ceiling('cables_hanging', -5.9, cb + 0.55, c1, S_)

    # The stairwell on the way down: a burst of fire on its wall by the first storey's landing and the spent cases on the
    # landing; cracks in its back wall over the half landings, where you turn.
    yl1 = ym - 0.06; yl0 = yl1 - LANDING
    put('casings', 0.75, (yl0 + yl1) / 2 - 0.05, f1, W_)
    on_wall('bullet_wall', 'x', -SW, 1, yl0 - 1.05, f1 + 0.75)
    on_wall('crack_wall', 'y', iy0, 1, 0.4, fz(1) + 0.3 + 2.1)          # over the half landing (storeys 2 to 1)
    on_wall('crack_wall', 'y', iy0, 1, -0.5, fz(3) + 0.3 + 2.1)         # over the half landing (storeys 4 to 3)

    # The corridors seen off the landings: storey 2's front wall cracked across from its doorway, plaster down off storey
    # 3's; your storey's (4) a crack (the street's fighting shook the block before the rocket).
    on_wall('crack_wall', 'y', cfr, -1, -0.6, fz(2) + 0.3)
    put('rubble_small', 0.7, cfr - 0.5, fz(3) + 0.3, S_)
    on_wall('crack_wall', 'y', cfr, -1, 0.6, fz(4) + 0.3)

    # The shop (store()): glass from the fridges' doors, the ceiling spalled by the stairs' doorway with dust and grit under
    # it, a batten down over the middle aisle, cables down by the counter, a burst of fire on the back wall (the street
    # through the shutters), spent cases by the doorway to the back, a burn in the stock room.
    put('glass_floor', ix0 + 0.8 + 0.76, 5.875, 0.0, E)
    on_ceiling('ceiling_damage', 0.0, -1.2, G - paint, S_)
    put('debris_floor', 0.8, -1.5, 0.0, N)
    on_ceiling('fallen_light', -5.25, 0.3, G - paint, E)
    on_ceiling('cables_hanging', 3.1, 0.6, G - paint, E)
    on_wall('bullet_wall', 'y', cb, 1, 4.88, 1.3)
    put('casings', 4.95, 1.05, 0.0, S_)
    on_wall('scorch_wall', 'x', SW + 0.15, 1, -5.65, 0.0)
    put('scorch_floor', SW + 0.15 + 0.73, -5.65, 0.0, W_)

    # The alley (port_prologue_edits.py alley(): its ground 0.13 under the shop's floor, from the block's north wall at
    # x X1 to 3.6 m across; walked down its middle): sandbags along the block's wall near its mouth, the spent cases by
    # them, a burnt-out fire against the wall, rubble at its shut west end.
    ga = -0.13
    put('sandbags', X1 + 0.05 + 0.6, 6.5, ga, E)
    put('casings', X1 + 0.05 + 0.36, 8.25, ga, E)
    put('scorch_floor', X1 + 0.05 + 0.72, -4.4, ga, W_)
    on_wall('scorch_wall', 'x', X1, 1, -4.4, ga)
    put('rubble_large', X1 + 1.75, -12.25 + 0.05 + 0.93, ga, N)
    put('rubble_small', X1 + 0.62, -9.6, ga, E)

    # Checks: each wall mark has a wall behind it, each ceiling piece a ceiling over it, each floor piece a floor under it
    # (the collision boxes), and nothing reaches into a wall.
    def solid_at(p):
        return any(b[0] <= p[0] <= b[1] and b[2] <= p[1] <= b[3] and b[4] <= p[2] <= b[5] for b in pc.boxes)
    bad = 0
    for n, x, y, z, fx, fy, s in placed:
        w, h, d = sizes[n]
        hw, hd = (w / 2, d / 2) if fy else (d / 2, w / 2)
        if d < 0.08 and h > 1.0 and 'cables' not in n and 'light' not in n:     # a wall mark: the wall 2 cm behind it
            pts = [(x - fx * (d / 2 + 0.02) + (0 if fx else u * hw * 0.9), y - fy * (d / 2 + 0.02) + (u * hd * 0.9 if fx else 0), z + v * h)
                   for u in (-1, 0, 1) for v in (0.1, 0.9)]
        elif h < 0.25 and z > 1.0 and ('ceiling' in n):                         # a ceiling piece: the slab 2 cm over it
            pts = [(x + u * hw * 0.9, y + v * hd * 0.9, z + h + paint + 0.02) for u in (-1, 1) for v in (-1, 1)]
        elif 'cables' in n or 'light' in n:
            pts = [(x, y, z + h + paint + 0.02)]
        else:                                                                   # on the floor: floor under, no wall in it
            pts = [(x + u * hw * 0.95, y + v * hd * 0.95, z - 0.03) for u in (-1, 0, 1) for v in (-1, 0, 1)]
            inside = [(x + u * hw * 0.97, y + v * hd * 0.97, z + 0.1) for u in (-1, 0, 1) for v in (-1, 0, 1)]
            hit = [p for p in inside if solid_at(p)]
            if hit and not s: log('war: CHECK', n, 'reaches into something solid at', [tuple(round(c, 2) for c in p) for p in hit][:3])
        miss = [p for p in pts if not solid_at(p)]
        if miss:
            bad += 1
            log('war: CHECK', n, (x, y, z), 'nothing holding it at', [tuple(round(c, 2) for c in p) for p in miss][:3])
        print(f'[city] war {n} {x:.3f} {y:.3f} {z:.3f} {fx} {fy} {s}', flush=True)
    log('war:', len(placed), 'pieces placed,', bad, 'with something missing behind them (see CHECK lines)')


def in_box(o, lumps):
    """Is o's middle inside any lump's bounds (a detail the blast took)?"""
    vs = o.data.vertices
    c = Vector((sum(v.co.x for v in vs), sum(v.co.y for v in vs), sum(v.co.z for v in vs))) / len(vs)
    for l in lumps:
        lv = l.data.vertices
        if all(min(v.co[i] for v in lv) - 0.2 <= c[i] <= max(v.co[i] for v in lv) + 0.2 for i in range(3)): return True
    return False


# ---------------------------------------------------------------- the street
def street(kit, length=30.0, seed=5):
    """30 m of street along y, 16 m wide, its ends matching. Road surface at z = 0.05, sidewalks at z = 0.25."""
    if ONLY and ONLY != 'city_street': return
    pc = Piece('city_street', seed)
    rng = pc.rng
    L = length / 2
    pc.add(box(-4.3, 4.3, -L, L, 0.0, 0.05), ASPHALT)
    for k in range(int(length / 6)):                                   # the dashed centre line, 3 m on, 3 m off
        y = -L + 1.5 + 6 * k
        pc.add(box(-0.06, 0.06, y, y + 3.0, 0.05, 0.056), LINE)
    for s in (-1, 1):
        # Kerb with a chamfered top edge, the jub between it and the sidewalk, slab crossings over the jub.
        x_in, x_out = s * 4.0, s * 4.3
        a, b = min(x_in, x_out), max(x_in, x_out)
        pc.add(hull([(x, y, z) for x in (a, b) for y in (-L, L) for z in (0.0,)] +
                    [(x, y, 0.25) for x in ((a + 0.04, b) if s > 0 else (a, b - 0.04)) for y in (-L, L)] +
                    [(x_in, y, 0.2) for y in (-L, L)]), KERB)
        pc.add(box(min(s * 4.3, s * 4.9), max(s * 4.3, s * 4.9), -L, L, -0.02, 0.02), JUB)      # the channel's floor
        side = box(min(s * 4.9, s * 8.0), max(s * 4.9, s * 8.0), -L, L, 0.0, 0.25)
        pits = []
        for y in (-11.25, -3.75, 3.75, 11.25):                                                   # tree pits
            pits.append(box(s * 5.7 - 0.6, s * 5.7 + 0.6, y - 0.6, y + 0.6, 0.05, 0.4))
        cut(side, pits)
        paint_faces(side, lambda c, n: PAVING)
        pc.add(side)
        for y in (-11.25, -3.75, 3.75, 11.25):
            pc.add(box(s * 5.7 - 0.6, s * 5.7 + 0.6, y - 0.6, y + 0.6, 0.0, 0.08), lin('7a6a52'))   # earth in the pit
        for y in (-7.5, 7.5):
            pc.add(box(min(s * 4.25, s * 4.95), max(s * 4.25, s * 4.95), y - 0.6, y + 0.6, 0.18, 0.25), CONCRETE)
        pc.solid(min(s * 4.0, s * 8.0), max(s * 4.0, s * 8.0), -L, L, 0.0, 0.25)
        # The trees in the pits are a scanned model of their own (street_tree.glb, Art/build_street_nature.py), placed by
        # port_prologue_edits.py; their trunks' collision stays here.
        for y in (-11.25, -3.75, 3.75, 11.25):
            tx = s * 5.7
            pc.solid(tx - 0.25, tx + 0.25, y - 0.25, y + 0.25, 0.0, 4.0)
    # Street lamps on alternate sides: a tapered pole, an arm over the road, a lamp head.
    for s, y in ((1, -7.5), (-1, 7.5)):
        px = s * 5.2
        pc.add(place(revolve([(0.14, 0.0), (0.14, 0.4), (0.09, 0.5), (0.06, 7.0), (0.0, 7.05)], 12), (px, y, 0.25)), lin('5a5c5e'))
        pc.add(bar((px, y, 6.9), (px - s * 1.8, y, 7.3), 0.045), lin('5a5c5e'))
        hx = px - s * 1.8
        pc.add(hull([(hx + dx, y + dy, 7.15 + dz) for dx in (-0.35, 0.35) for dy in (-0.16, 0.16) for dz in (0.0,)] +
                    [(hx + dx, y + dy, 7.35) for dx in (-0.3, 0.3) for dy in (-0.12, 0.12)]), lin('5a5c5e'))
        pc.add(box(hx - 0.28, hx + 0.28, y - 0.12, y + 0.12, 7.13, 7.16), lin('e8e2c8'))
        pc.solid(px - 0.15, px + 0.15, y - 0.15, y + 0.15, 0.0, 7.0)
    # A manhole cover.
    pc.add(place(revolve([(0.35, 0.0), (0.35, 0.012), (0.0, 0.012)], 16), (rng.uniform(-2, 2), rng.uniform(-L + 3, L - 3), 0.05)), lin('3c3c3c'))
    pc.finish(kit)


def build():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    kit = {}
    street(kit)
    building(kit, 'city_block_parking', 14.0, 14.0, 8, ground='parking', damage='corner', seed=7)
    building(kit, 'city_block_shops', 12.0, 12.0, 9, ground='shops', seed=11, open_floor=4)
    # The block you start in: a big corner block at the street's far end, 20 x 20 m, two flats a floor off a corridor
    # (big_flat). It reaches 8 m past the street's end; its south balcony (bay 1) is where the old block's balcony was.
    building(kit, 'city_block_flat', 20.0, 20.0, 10, storey=4.2, ground='shops', seed=11, open_floor=4, real=True, bays=4,
             balcony_bays=(1, 2), open_bay=1, partition=0.3)
    building(kit, 'city_block_shops_b', 14.0, 12.0, 11, ground='shops', front=BRICK_PALE, sides=BRICK_DARK, balconies=False, damage='corner', seed=13)
    building(kit, 'city_block_tower', 10.0, 12.0, 12, ground='shops', front=lin('e4dccb'), sides=BRICK, seed=17)
    building(kit, 'city_block_ruin', 12.0, 12.0, 8, ground='shops', front=lin('d6cbb4'), damage='collapse', seed=19)
    if ONLY: kit = {**json.load(open(os.path.join(OUT, 'city_kit.json'))), **kit}
    with open(os.path.join(OUT, 'city_kit.json'), 'w') as f:
        json.dump(kit, f, indent=1)
    log("kit:", ", ".join(f"{k} {v['size']}" for k, v in kit.items()))


try:
    build()
    log("DONE")
except Exception:
    traceback.print_exc()
    log("FAILED")
    sys.exit(1)
