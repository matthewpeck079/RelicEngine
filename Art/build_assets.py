# Relic Engine jungle assets. Run with:
#   blender --background --factory-startup --python build_assets.py
# Builds every model from code (meshes + painted vertex colors) and exports .glb files
# to ../Content/Models, plus a preview render to Art/preview.png.
import bpy, bmesh, math, os, random, sys, traceback
from mathutils import Vector, noise

ART = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
os.makedirs(OUT, exist_ok=True)

def log(*a):
    print("[relic]", *a); sys.stdout.flush()

# ---------------------------------------------------------------- helpers
def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)

def lerp(a, b, t): return a + (b - a) * t
def lerpc(a, b, t): return tuple(lerp(a[i], b[i], t) for i in range(3))
def shade(c, f): return tuple(max(0.0, min(1.0, x * f)) for x in c)
def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0))); return t * t * (3 - 2 * t)
def hexc(h):
    h = h.lstrip('#'); c = tuple(int(h[i:i+2], 16) / 255.0 for i in (0, 2, 4))
    return tuple(x ** 2.2 for x in c)   # sRGB -> linear for vertex colors

# Two materials, both painted by vertex colors. The engine reads the names: parts whose material
# name contains "Leaf" never get a photo texture, everything else can (bark, stone...).
SOLID, LEAVES = 0, 1
_materials = {}
def vcol_material(name="VertexColor"):
    if name in _materials: return _materials[name]
    m = bpy.data.materials.new(name)
    try: m.use_nodes = True
    except Exception: pass
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
    nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    _materials[name] = m
    return m

class Builder:
    """Collects verts/faces with a color per vertex, then makes one object.
    Set b.mat = LEAVES before adding leaves; everything else is SOLID."""
    def __init__(self, mat=SOLID): self.verts, self.faces, self.cols, self.mats = [], [], [], []; self.mat = mat
    def v(self, co, col):
        self.verts.append(Vector(co)); self.cols.append(col); return len(self.verts) - 1
    def f(self, *idx): self.faces.append(idx); self.mats.append(self.mat)
    def build(self, name, smooth_shade=True, recalc_normals=False):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in self.verts], [], self.faces)
        me.materials.append(vcol_material("VertexColor"))
        me.materials.append(vcol_material("Leaves"))
        me.polygons.foreach_set("material_index", self.mats)
        me.validate(); me.update()
        if recalc_normals:          # closed shapes built by hand: make every face point outward
            bm = bmesh.new(); bm.from_mesh(me)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
            bm.to_mesh(me); bm.free(); me.update()
        attr = me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='POINT')
        for i, c in enumerate(self.cols):
            attr.data[i].color = (c[0], c[1], c[2], 1.0)
        try:
            me.color_attributes.active_color = attr
            me.color_attributes.render_color_index = me.color_attributes.active_color_index
        except Exception: pass
        for p in me.polygons: p.use_smooth = smooth_shade
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

def export(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, ob.name + ".glb")
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True)
    try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
    except TypeError: bpy.ops.export_scene.gltf(**kw)
    log("exported", path, len(ob.data.vertices), "verts")

# ---------------------------------------------------------------- rocks
STONE_A, STONE_B = hexc("#8A8472"), hexc("#6E6A5A")
MOSS_A, MOSS_B = hexc("#55702E"), hexc("#3F5728")
DIRT = hexc("#4A3F2C")

def rock(name, seed, scale, layered=False):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=5, radius=1.0)
    off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
    for v in bm.verts:
        p = v.co.copy()
        d = 1.0 + 0.30 * noise.fractal(p * 1.2 + off, 1.0, 2.0, 4) + 0.06 * noise.noise(p * 6.0 + off)
        q = p * d
        if layered:   # sedimentary ledges
            q.z = lerp(q.z, round(q.z * 3.0) / 3.0, 0.45)
        v.co = Vector((q.x * scale[0], q.y * scale[1], q.z * scale[2]))
    zmin = min(v.co.z for v in bm.verts)
    floor = zmin + (scale[2] * 0.35)
    for v in bm.verts:            # flat bottom where it sits on the ground
        if v.co.z < floor: v.co.z = floor + (v.co.z - floor) * 0.08
    zmin = min(v.co.z for v in bm.verts)
    for v in bm.verts: v.co.z -= zmin
    bm.normal_update()
    height = max(v.co.z for v in bm.verts)
    b = Builder()
    index = {}
    for v in bm.verts:
        p, n = v.co, v.normal
        grain = noise.noise(p * 2.5 + off) * 0.5 + 0.5
        streak = noise.noise(Vector((p.x * 0.8, p.y * 0.8, p.z * 5.0)) + off) * 0.5 + 0.5
        c = lerpc(STONE_A, STONE_B, grain * 0.7 + streak * 0.3)
        c = shade(c, 0.8 + 0.35 * (noise.noise(p * 9.0 + off) * 0.5 + 0.5))      # speckle
        mossy = smooth(0.45, 0.85, n.z + 0.45 * noise.noise(p * 1.7 + off * 2))
        c = lerpc(c, lerpc(MOSS_A, MOSS_B, grain), mossy * 0.75)
        low = 1.0 - smooth(0.0, 0.25, p.z / max(height, 0.01))
        c = lerpc(c, DIRT, low * 0.6)
        index[v.index] = b.v(p, c)
    for fce in bm.faces: b.f(*[index[v.index] for v in fce.verts])
    bm.free()
    return b.build(name)

# ---------------------------------------------------------------- leaves
LEAF_GREENS = [hexc(h) for h in ("#2F5A23", "#3E6E2A", "#4F7F30", "#28461D", "#5C8F2E", "#36622A")]

def leaf(b, base, direction, normal, length, width, col, droop=0.25):
    """A leaf: base -> tip with a raised midrib and a drooping tip (5 verts, 4 tris)."""
    direction = direction.normalized()
    side = direction.cross(normal).normalized() * width
    mid = base + direction * (length * 0.45) + normal * (length * 0.06)
    tip = base + direction * length - normal * (length * droop)
    tipc = lerpc(col, hexc("#9AB04A"), 0.25)
    i0 = b.v(base, shade(col, 0.8)); i1 = b.v(mid + side, col); i2 = b.v(tip, tipc)
    i3 = b.v(mid - side, col); i4 = b.v(mid + normal * (length * 0.03), shade(col, 1.1))
    b.f(i0, i1, i4); b.f(i4, i1, i2); b.f(i0, i4, i3); b.f(i4, i2, i3)

def random_dir(rng):
    while True:
        v = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))
        if 0.05 < v.length <= 1: return v.normalized()

def tube(b, points, radii, segs, colfn):
    """A tapered tube through points (list of Vectors)."""
    rings = []
    for i, p in enumerate(points):
        d = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        a = d.orthogonal().normalized(); c = d.cross(a).normalized()
        ring = []
        for s in range(segs):
            ang = s / segs * math.tau
            off = (a * math.cos(ang) + c * math.sin(ang)) * radii[i]
            ring.append(b.v(p + off, colfn(p + off, i / max(len(points) - 1, 1), ang)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(segs):
            b.f(rings[i][s], rings[i][(s + 1) % segs], rings[i + 1][(s + 1) % segs], rings[i + 1][s])

# ---------------------------------------------------------------- trees
BARK_A, BARK_B = hexc("#6B5640"), hexc("#4E3E2D")

def tree(name, seed, height, lean, crown):
    rng = random.Random(seed)
    b = Builder()
    off = Vector((seed * 1.7, seed * 2.3, 0))
    def bark(p, t, ang):
        streak = noise.noise(Vector((p.x * 6, p.y * 6, p.z * 0.4)) + off) * 0.5 + 0.5
        c = lerpc(BARK_A, BARK_B, streak)
        moss = smooth(0.4, 0.0, p.z / height) * smooth(-0.3, 0.6, math.cos(ang - 1.0))
        return lerpc(c, MOSS_A, moss * 0.7)
    # trunk
    n = 18
    pts, radii = [], []
    for i in range(n + 1):
        t = i / n
        bend = Vector((lean * t * t * height * 0.12 + 0.3 * math.sin(t * 3 + seed), 0.25 * math.sin(t * 2.2 + seed * 2), t * height))
        pts.append(bend)
        r = 0.55 * (1 - 0.6 * t) * (1 + 1.4 * math.exp(-t * 14))
        radii.append(r)
    tube(b, pts, radii, 14, bark)
    # buttress roots: thick curving roots running from the trunk down into the ground
    def root_col(p, t, ang):
        streak = noise.noise(Vector((p.x * 5, p.y * 5, p.z * 2)) + off) * 0.5 + 0.5
        return lerpc(shade(BARK_A, 0.9), BARK_B, streak * 0.8)
    for k in range(rng.randint(5, 7)):
        a = k / 6 * math.tau + rng.uniform(-0.3, 0.3)
        d = Vector((math.cos(a), math.sin(a), 0))
        L = rng.uniform(1.8, 3.0); H = rng.uniform(1.2, 2.2)
        rpts = [d * (0.25 + L * t) + Vector((0, 0, H * (1 - t) ** 1.6 - 0.05)) for t in [i / 7 for i in range(8)]]
        rr = [0.42 * (1 - t * 0.8) for t in [i / 7 for i in range(8)]]
        tube(b, rpts, rr, 8, root_col)
    # branches and leaf clusters
    clusters = [pts[-1] + Vector((0, 0, 0.5))]
    for k in range(rng.randint(6, 8)):
        t = rng.uniform(0.55, 0.92)
        start = pts[int(t * n)]
        a = rng.uniform(0, math.tau)
        L = rng.uniform(3.0, 5.5) * crown
        end = start + Vector((math.cos(a) * L, math.sin(a) * L, rng.uniform(1.5, 3.0)))
        mid = (start + end) * 0.5 + Vector((0, 0, 0.6))
        tube(b, [start, mid, end], [0.28, 0.17, 0.08], 7, bark)
        clusters.append(end)
        clusters.append(start.lerp(end, 0.55) + Vector((0, 0, 0.9)))
    b.mat = LEAVES   # leaves and vines from here on
    for c in clusters:
        R = rng.uniform(2.4, 3.4) * crown
        for i in range(420):
            d = random_dir(rng); d.z = abs(d.z) * 0.6 + 0.1
            r = R * (rng.random() ** 0.4)
            p = c + Vector((d.x * r, d.y * r, d.z * r * 0.55 - 0.4))
            out = (p - c); out = out.normalized() if out.length > 1e-4 else Vector((0, 0, 1))
            dirv = (out + Vector((rng.uniform(-.4, .4), rng.uniform(-.4, .4), -0.25))).normalized()
            nrm = dirv.cross(Vector((0, 0, 1))).cross(dirv)
            if nrm.length < 1e-4: nrm = Vector((0, 0, 1))
            depth = r / R
            col = shade(rng.choice(LEAF_GREENS), lerp(0.55, 1.1, depth))   # darker inside the crown
            leaf(b, p, dirv, nrm.normalized(), rng.uniform(0.55, 0.95), rng.uniform(0.14, 0.24), col)
    # a few hanging vines
    for k in range(rng.randint(3, 6)):
        c = rng.choice(clusters[1:] or clusters)
        top = c + Vector((rng.uniform(-1.5, 1.5), rng.uniform(-1.5, 1.5), -0.5))
        L = rng.uniform(height * 0.3, height * 0.6)
        vpts = [top + Vector((0.15 * math.sin(i * 0.9 + k), 0.15 * math.cos(i * 0.7), -L * i / 8)) for i in range(9)]
        tube(b, vpts, [0.03] * 9, 4, lambda p, t, a: lerpc(hexc("#3A5224"), hexc("#55603A"), t))
    return b.build(name)

# ---------------------------------------------------------------- undergrowth
def banana_plant(name, seed):
    rng = random.Random(seed); b = Builder(LEAVES)
    up = Vector((0, 0, 1))
    for k in range(7):
        a = k / 7 * math.tau + rng.uniform(-0.25, 0.25)
        d = Vector((math.cos(a), math.sin(a), 0))
        side = d.cross(up).normalized()
        stem_top = d * rng.uniform(0.25, 0.45) + up * rng.uniform(0.5, 0.9)
        tube(b, [Vector((0, 0, 0)), stem_top * 0.5 + up * 0.1, stem_top], [0.05, 0.04, 0.03], 5,
             lambda p, t, ang: hexc("#557A2A"))
        L = rng.uniform(1.2, 1.8); W = rng.uniform(0.28, 0.4)
        segs = 10; rows = []
        base_col = rng.choice(LEAF_GREENS[2:5])
        for i in range(segs + 1):
            s = i / segs
            mid = stem_top + d * (s * L) + up * (math.sin(s * math.pi * 0.75) * 0.45 - s * s * 0.55)
            w = W * (math.sin(math.pi * min(s * 1.05, 1.0)) ** 0.6)
            fold = up * (w * 0.15)
            tipc = lerpc(base_col, hexc("#A3A84A"), smooth(0.7, 1.0, s) * 0.5)
            rows.append((b.v(mid + side * w - fold, shade(tipc, 0.85)), b.v(mid + fold * 0.6, shade(tipc, 1.15)),
                         b.v(mid - side * w - fold, shade(tipc, 0.85))))
        for i in range(segs):
            l0, m0, r0 = rows[i]; l1, m1, r1 = rows[i + 1]
            b.f(l0, m0, m1, l1); b.f(m0, r0, r1, m1)
    return b.build(name)

def fern(name, seed):
    rng = random.Random(seed); b = Builder(LEAVES); up = Vector((0, 0, 1))
    for k in range(10):
        a = k / 10 * math.tau + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0)); side = d.cross(up).normalized()
        L = rng.uniform(0.9, 1.3)
        stem = [d * (s * L) + up * (math.sin(s * math.pi * 0.8) * 0.55 - s * s * 0.3) for s in [i / 20 for i in range(21)]]
        tube(b, stem, [0.009] * 21, 4, lambda p, t, ang: hexc("#4A6A26"))
        col = rng.choice(LEAF_GREENS[:4])
        for i in range(1, 20):
            s = i / 20; size = 0.26 * (1 - s) + 0.06
            p = stem[i]; fwd = (stem[i + 1] - stem[i]).normalized()
            for sgn in (1, -1):
                leaf(b, p, (side * sgn + fwd * 0.5).normalized(), up, size, size * 0.22, shade(col, rng.uniform(0.85, 1.1)), droop=0.15)
    return b.build(name)

def bush(name, seed):
    rng = random.Random(seed); b = Builder(LEAVES)
    lumps = [Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0.45, 0.8))) for _ in range(5)]
    for c in lumps:
        R = rng.uniform(0.45, 0.7)
        for i in range(170):
            d = random_dir(rng)
            if d.z < -0.3: d.z = -d.z * 0.3
            r = R * (rng.random() ** 0.35)
            p = c + d * r
            if p.z < 0.05: continue
            dirv = (d + Vector((rng.uniform(-.5, .5), rng.uniform(-.5, .5), -0.2))).normalized()
            nrm = dirv.cross(Vector((0, 0, 1))).cross(dirv)
            if nrm.length < 1e-4: nrm = Vector((0, 0, 1))
            col = shade(rng.choice(LEAF_GREENS), lerp(0.5, 1.1, r / R) * lerp(0.75, 1.0, min(p.z, 1.0)))
            leaf(b, p, dirv, nrm.normalized(), rng.uniform(0.2, 0.35), rng.uniform(0.06, 0.1), col, droop=0.2)
    return b.build(name)

def grass(name, seed):
    rng = random.Random(seed); b = Builder(LEAVES)
    for i in range(55):
        a = rng.uniform(0, math.tau); r = 0.45 * math.sqrt(rng.random())
        root = Vector((math.cos(a) * r, math.sin(a) * r, 0))
        lean = Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.1, 0.4) + Vector((rng.uniform(-.15, .15), rng.uniform(-.15, .15), 0))
        h = rng.uniform(0.35, 0.85); w = rng.uniform(0.02, 0.035)
        side = Vector((-lean.y, lean.x, 0)).normalized() if lean.length > 1e-4 else Vector((1, 0, 0))
        col = rng.choice([hexc("#5C8F2E"), hexc("#6E9A36"), hexc("#7FA43E"), hexc("#4F7F30")])
        prev = None
        for s in range(5):
            t = s / 4
            p = root + lean * (t * t * h) + Vector((0, 0, h * t))
            ww = w * (1 - t * 0.9)
            c = lerpc(shade(col, 0.7), lerpc(col, hexc("#B3B25A"), 0.3), t)
            pair = (b.v(p + side * ww, c), b.v(p - side * ww, c))
            if prev: b.f(prev[0], prev[1], pair[1], pair[0])
            prev = pair
    return b.build(name)

# ---------------------------------------------------------------- ruins and props
RUIN_A, RUIN_B, RUIN_DARK = hexc("#8F8A72"), hexc("#77725E"), hexc("#4F4B3C")

def piece(b, center, half, radius, seed, colfn, chip=0.05, cuts=7, rot=None, break_top=0.0):
    """A worn block: a rounded box (subdivided cube) with chipped edges, added to b.
    half = half-size (x, y, z up), radius = edge rounding, chip = how deep the chips go,
    rot = optional rotation matrix, break_top = how much of the top is broken off (jagged)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=cuts, use_grid_fill=True)
    off = Vector((seed * 5.3, seed * 2.9, seed * 7.1))
    h = Vector(half)
    inner = Vector((max(h.x - radius, 0.0), max(h.y - radius, 0.0), max(h.z - radius, 0.0)))
    top = h.z
    index = {}
    for v in bm.verts:
        p = Vector((v.co.x * h.x, v.co.y * h.y, v.co.z * h.z))
        q = Vector((max(-inner.x, min(inner.x, p.x)), max(-inner.y, min(inner.y, p.y)), max(-inner.z, min(inner.z, p.z))))
        d = p - q
        n = d.normalized() if d.length > 1e-6 else Vector((0, 0, 1))
        p = q + n * radius
        # chips: deeper near edges and corners, always inward so the block stays inside its box
        edge = sum(1.0 for k in range(3) if abs(v.co[k]) > 0.85) / 3.0
        nz = noise.noise(p * 3.1 + off) * 0.5 + 0.5
        dent = chip * smooth(0.45, 0.85, nz) * (0.35 + 0.65 * edge) + chip * 0.25 * (noise.noise(p * 9.0 + off) * 0.5 + 0.5)
        p = p - n * dent
        if break_top > 0.0:
            cut = top - break_top * (0.35 + 0.65 * (noise.noise(Vector((p.x * 2.2, p.y * 2.2, 0)) + off) * 0.5 + 0.5))
            if p.z > cut: p.z = cut; dent = max(dent, chip)
        crevice = smooth(0.0, chip * 1.2 + 1e-4, dent)
        wp = (rot @ p if rot else p) + Vector(center)
        wn = (rot @ n if rot else n)
        index[v.index] = b.v(wp, colfn(wp, wn, crevice))
    for fce in bm.faces: b.f(*[index[v.index] for v in fce.verts])
    bm.free()

def stone_col(seed, base=None, moss=0.6):
    off = Vector((seed * 3.7, seed * 1.3, seed * 4.1))
    a, c = (base or RUIN_A), shade(base or RUIN_B, 0.95)
    def col(p, n, crevice):
        grain = noise.noise(p * 1.8 + off) * 0.5 + 0.5
        k = lerpc(a, c, grain)
        k = shade(k, 0.85 + 0.25 * (noise.noise(p * 7.0 + off) * 0.5 + 0.5))
        k = lerpc(k, RUIN_DARK, crevice * 0.55)                      # dark in the chips and cracks
        up = smooth(0.35, 0.85, n.z + 0.4 * noise.noise(p * 1.3 + off * 2))
        k = lerpc(k, lerpc(MOSS_A, MOSS_B, grain), up * moss)       # moss on top
        drip = smooth(0.55, 0.9, noise.noise(Vector((p.x * 3, p.y * 3, p.z * 0.4)) + off) * 0.5 + 0.5)
        k = lerpc(k, shade(k, 0.7), drip * 0.5 * (1 - up))            # rain streaks down the sides
        return k
    return col

def pillar(name, seed):
    b = Builder(); col = stone_col(seed)
    piece(b, (0, 0, 0.22), (0.5, 0.5, 0.22), 0.05, seed, col, chip=0.05)                 # base
    z = 0.44
    for i in range(3):                                                                     # drums
        piece(b, (0, 0, z + 0.85), (0.485, 0.485, 0.85), 0.06, seed + 10 + i, col, chip=0.045)
        z += 1.7
    piece(b, (0, 0, z + 0.25), (0.5, 0.5, 0.25), 0.05, seed + 20, col, chip=0.06)        # capital
    return b.build(name)

def pillar_broken(name, seed):
    b = Builder(); col = stone_col(seed, moss=0.75)
    piece(b, (0, 0, 0.22), (0.5, 0.5, 0.22), 0.05, seed, col, chip=0.06)
    piece(b, (0, 0, 0.44 + 0.85), (0.485, 0.485, 0.85), 0.06, seed + 1, col, chip=0.06)
    piece(b, (0, 0, 0.44 + 1.7 + 0.85), (0.485, 0.485, 0.85), 0.06, seed + 2, col, chip=0.08, break_top=0.7)
    return b.build(name)

def carved_block(name, seed):
    b = Builder()
    piece(b, (0, 0, 0.9), (1.3, 0.8, 0.9), 0.09, seed, stone_col(seed, base=hexc("#958F76")), chip=0.1, cuts=10)
    return b.build(name)

def rubble(name, seed):
    rng = random.Random(seed); b = Builder(); col = stone_col(seed, moss=0.7)
    from mathutils import Euler
    for i in range(7):
        hx, hy, hz = rng.uniform(0.18, 0.42), rng.uniform(0.16, 0.36), rng.uniform(0.12, 0.28)
        c = (rng.uniform(-0.55, 0.55), rng.uniform(-0.4, 0.4), hz * 0.8 + (0.25 if i >= 5 else 0.0))
        rot = Euler((rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35), rng.uniform(0, math.tau))).to_matrix()
        piece(b, c, (hx, hy, hz), 0.035, seed + i, col, chip=0.07, cuts=4, rot=rot)
    return b.build(name)

WOOD_A, WOOD_B, WOOD_DARK = hexc("#7A5E3A"), hexc("#5E4529"), hexc("#2E2216")

def wood_col(seed, along):
    """Old planks: grain runs along axis `along` (0 = x, 1 = y, 2 = z)."""
    off = Vector((seed * 2.1, seed * 3.3, seed * 1.7))
    def col(p, n, crevice):
        s = [6.0, 6.0, 6.0]; s[along] = 0.35
        grain = noise.noise(Vector((p.x * s[0], p.y * s[1], p.z * s[2])) + off) * 0.5 + 0.5
        k = lerpc(WOOD_A, WOOD_B, grain)
        k = lerpc(k, WOOD_DARK, crevice * 0.6)
        rot = smooth(0.6, 0.9, noise.noise(p * 2.0 + off) * 0.5 + 0.5)          # damp, rotting patches
        k = lerpc(k, lerpc(shade(WOOD_B, 0.6), MOSS_B, 0.35), rot * 0.6)
        return k
    return col

def crate(name, seed):
    rng = random.Random(seed); b = Builder()
    piece(b, (0, 0, 0.5), (0.46, 0.46, 0.46), 0.01, seed, lambda p, n, c: WOOD_DARK, chip=0.0, cuts=1)   # dark inside, seen through the gaps
    k = 0
    for i in range(4):                       # side planks: 4 rows on each of the 4 sides
        z = 0.06 + 0.22 * i + 0.11
        for (axis, sgn) in ((0, 1), (0, -1), (1, 1), (1, -1)):
            k += 1
            if axis == 0: c, h, along = (sgn * 0.48, 0, z), (0.02, 0.44, 0.1), 1
            else: c, h, along = (0, sgn * 0.48, z), (0.44, 0.02, 0.1), 0
            piece(b, c, h, 0.008, seed + k, wood_col(seed + k, along), chip=0.012, cuts=3)
    for i in range(4):                       # lid planks
        k += 1
        piece(b, (-0.33 + 0.22 * i, 0, 0.98), (0.1, 0.46, 0.02), 0.008, seed + k, wood_col(seed + k, 1), chip=0.012, cuts=3)
    for sx in (-1, 1):                       # corner posts
        for sy in (-1, 1):
            k += 1
            piece(b, (sx * 0.46, sy * 0.46, 0.5), (0.045, 0.045, 0.5), 0.01, seed + k, wood_col(seed + k, 2), chip=0.015, cuts=3)
    for zz in (0.04, 0.96):                  # rim battens
        for (axis, sgn) in ((0, 1), (0, -1), (1, 1), (1, -1)):
            k += 1
            if axis == 0: c, h, along = (sgn * 0.5, 0, zz), (0.02, 0.46, 0.035), 1
            else: c, h, along = (0, sgn * 0.5, zz), (0.46, 0.02, 0.035), 0
            piece(b, c, h, 0.008, seed + k, wood_col(seed + k, along), chip=0.01, cuts=3)
    return b.build(name)

def barrel(name, seed):
    b = Builder(); off = Vector((seed * 1.1, seed * 2.7, 0))
    staves, segs, rings = 16, 32, 41
    hoops = ((0.08, 0.14), (0.27, 0.33), (0.67, 0.73), (0.86, 0.92))
    def radius(t):
        r = 0.42 + 0.06 * math.sin(math.pi * t)
        if any(a <= t <= c for a, c in hoops): r += 0.012
        return r
    def col(p, t, ang):
        if any(a <= t <= c for a, c in hoops):
            rust = noise.noise(p * 8 + off) * 0.5 + 0.5
            return lerpc(hexc("#3A3530"), hexc("#7A4A2A"), rust * 0.7)
        seam = abs(math.sin(ang * staves / 2))
        g = noise.noise(Vector((p.x * 7, p.y * 7, p.z * 0.5)) + off) * 0.5 + 0.5
        k = lerpc(WOOD_A, WOOD_B, g)
        k = lerpc(WOOD_DARK, k, smooth(0.0, 0.25, seam))                       # dark joins between staves
        return lerpc(k, MOSS_B, smooth(0.3, 0.0, t) * 0.35)                       # damp near the floor
    pts = [Vector((0, 0, i / (rings - 1))) for i in range(rings)]
    first = len(b.verts)
    tube(b, pts, [radius(i / (rings - 1)) for i in range(rings)], segs, col)
    for end, z, inset in ((0, 0.0, 0.0), (rings - 1, 1.0, -0.025)):              # lids, the top one sunk in a little
        rim = [first + end * segs + s for s in range(segs)]
        k = (radius(z) - 0.03) / radius(z)
        inner = []
        for s in range(segs):              # follow the rim's own vertices so the lid lines up with it
            rp = b.verts[rim[s]]
            inner.append(b.v((rp.x * k, rp.y * k, z + inset), shade(WOOD_B, 0.85)))
        center = b.v((0, 0, z + inset), shade(WOOD_B, 0.8))
        for s in range(segs):
            s2 = (s + 1) % segs
            b.f(rim[s], rim[s2], inner[s2], inner[s])
            b.f(inner[s], inner[s2], center)
    return b.build(name, recalc_normals=True)

# ---------------------------------------------------------------- build everything
try:
    clear_scene()
    made = [
        rock("rock_a", 3, (1.3, 1.1, 0.95)),
        rock("rock_b", 8, (1.7, 1.2, 0.55)),
        rock("rock_c", 15, (1.0, 0.9, 1.25), layered=True),
        tree("tree_a", 21, 18.0, 0.2, 1.0),
        tree("tree_b", 34, 16.0, 0.8, 1.25),
        banana_plant("plant_banana", 5),
        fern("plant_fern", 9),
        bush("plant_bush", 12),
        grass("plant_grass", 4),
        pillar("pillar", 41),
        pillar_broken("pillar_broken", 47),
        carved_block("carved_block", 52),
        rubble("rubble", 58),
        crate("crate", 63),
        barrel("barrel", 70),
    ]
    for ob in made: export(ob)

    # Previews: each model on its own, framed to fit, rendered to Art/previews/<name>.png
    scene = bpy.context.scene
    prev_dir = os.path.join(ART, "previews"); os.makedirs(prev_dir, exist_ok=True)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 3.5; sun.rotation_euler = (math.radians(45), 0, math.radians(35))
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new("W"); scene.world = world
    try:
        bg = world.node_tree.nodes["Background"]
        bg.inputs[0].default_value = (0.55, 0.62, 0.5, 1); bg.inputs[1].default_value = 0.9
    except Exception: pass
    scene.render.resolution_x = scene.render.resolution_y = 420
    try: scene.render.engine = 'BLENDER_EEVEE'
    except Exception: scene.render.engine = 'BLENDER_WORKBENCH'
    for ob in made:
        for other in made: other.hide_render = other is not ob
        ob.location = (0, 0, 0)
        dims = ob.dimensions
        r = max(dims.x, dims.y, dims.z) * 0.5
        center = Vector((0, 0, dims.z * 0.45))
        cam.location = center + Vector((r * 1.6, -r * 2.4, r * 1.2))
        cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(prev_dir, ob.name + ".png")
        bpy.ops.render.render(write_still=True)
    for other in made: other.hide_render = False
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, "relic_assets.blend"))
    log("DONE")
except Exception:
    traceback.print_exc()
    log("FAILED")
