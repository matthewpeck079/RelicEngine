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
    def face_toward(self, idx, out):
        """Add a face, wound so its front side faces `out` (so it shows with backface culling)."""
        pts = [self.verts[i] for i in idx]
        n = Vector((0.0, 0.0, 0.0))
        for k in range(len(pts)):
            a, c = pts[k], pts[(k + 1) % len(pts)]
            n.x += (a.y - c.y) * (a.z + c.z); n.y += (a.z - c.z) * (a.x + c.x); n.z += (a.x - c.x) * (a.y + c.y)
        if n.dot(out) < 0: idx = list(reversed(idx))
        self.f(*idx)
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

LICHEN = hexc("#B8B27A")

def rock(name, seed, scale, layered=False):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=5, radius=1.0)
    off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
    rng = random.Random(seed)
    # Chipped faces: slice the lump with a dozen planes so it has flat broken sides and sharp edges.
    cuts = [(random_dir(rng), rng.uniform(0.62, 0.86)) for _ in range(12)]
    for v in bm.verts:
        p = v.co.copy()
        d = 1.0 + 0.30 * noise.fractal(p * 1.2 + off, 1.0, 2.0, 4) + 0.06 * noise.noise(p * 6.0 + off)
        crack = 1.0 - abs(noise.noise(p * 2.2 + off * 3))         # thin deep cracks where the noise crosses zero
        d -= 0.07 * crack ** 12
        q = p * d
        for n, o in cuts:
            over = q.dot(n) - o
            if over > 0: q -= n * over * 0.9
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
        # Dark in cracks and hollows, pale on sharp edges (how far the corner sits from its neighbours, along its normal).
        nb = [e.other_vert(v).co for e in v.link_edges]
        cav = (sum(nb, Vector()) / len(nb) - p).dot(n) / max(0.001, sum((q - p).length for q in nb) / len(nb))
        grain = noise.noise(p * 2.5 + off) * 0.5 + 0.5
        streak = noise.noise(Vector((p.x * 0.8, p.y * 0.8, p.z * 5.0)) + off) * 0.5 + 0.5
        c = lerpc(STONE_A, STONE_B, grain * 0.7 + streak * 0.3)
        c = shade(c, 0.8 + 0.35 * (noise.noise(p * 9.0 + off) * 0.5 + 0.5))      # speckle
        c = shade(c, 1.0 - 0.65 * smooth(0.0, 0.35, cav) + 0.25 * smooth(0.0, 0.3, -cav))
        c = lerpc(c, LICHEN, 0.5 * smooth(0.68, 0.78,noise.noise(p * 7.0 + off * 5) * 0.5 + 0.5))   # pale lichen spots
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

def tube(b, points, radii, segs, colfn, up=None):
    """A tapered tube through points (list of Vectors). Pass `up` for long bendy paths (rails)
    so the tube doesn't twist."""
    rings = []
    for i, p in enumerate(points):
        d = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        a = up.cross(d) if up is not None else Vector((0, 0, 0))
        a = a.normalized() if a.length > 1e-5 else d.orthogonal().normalized()
        c = d.cross(a).normalized()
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
BARK_PALE = hexc("#8C8270")          # lichen on the bark
CROWN_GREENS = [hexc(h) for h in ("#2E5222", "#3A6026", "#466C2A", "#2A4A1E", "#527730", "#34592A", "#5E7A34")]

def fin(b, base_dir, r0, height, reach, thick, seed, colfn):
    """A buttress root: a thin, rounded plank running from up the trunk down into the ground,
    like the big rainforest trees have. Built from tall thin oval slices, so its top edge is rounded,
    and its foot goes below the ground so it never ends in mid-air."""
    N, S = 10, 10
    rings = []
    for i in range(N + 1):
        s = i / N
        sweep = 0.28 * s * s                                  # the fin curls round a little as it goes out
        d = (base_dir * math.cos(sweep) + Vector((-base_dir.y, base_dir.x, 0)) * math.sin(sweep)).normalized()
        sd = Vector((-d.y, d.x, 0))
        x = r0 * 0.7 + s * (reach - r0 * 0.7)
        ztop = height * (1 - s) ** 2.1 + 0.08 * (1 - s)
        zbot = -0.45
        mid = d * x + sd * (0.12 * math.sin(s * 3.1 + seed)) + Vector((0, 0, (ztop + zbot) * 0.5))
        half_h = (ztop - zbot) * 0.5
        th = thick * (1 - 0.7 * s) * 0.5 + 0.03
        ring = []
        for k in range(S):
            a = k / S * math.tau
            # A tall, thin oval, a little fuller at the top so the edge reads as rounded wood.
            p = mid + sd * (math.cos(a) * th * (1.0 + 0.4 * max(0.0, math.sin(a)))) + Vector((0, 0, math.sin(a) * half_h))
            ring.append(b.v(p, colfn(p, s, a)))
        rings.append(ring)
    for i in range(N):
        for k in range(S):
            b.f(rings[i][k], rings[i][(k + 1) % S], rings[i + 1][(k + 1) % S], rings[i + 1][k])

def crown_cluster(b, rng, c, R, flat, count, leaf_len):
    """A dome of leaves round c: thick on the outside, darker inside, the top fuller than the bottom."""
    for i in range(count):
        d = random_dir(rng)
        d.z = d.z * 0.85 + 0.25 if d.z > 0 else d.z * 0.45
        r = R * (rng.random() ** 0.33)
        p = c + Vector((d.x * r, d.y * r, d.z * r * flat))
        out = (p - c); out = out.normalized() if out.length > 1e-4 else Vector((0, 0, 1))
        dirv = (out + Vector((rng.uniform(-.5, .5), rng.uniform(-.5, .5), -0.35))).normalized()
        nrm = dirv.cross(Vector((0, 0, 1))).cross(dirv)
        if nrm.length < 1e-4: nrm = Vector((0, 0, 1))
        depth = r / R
        top = 0.5 + 0.5 * max(-1.0, min(1.0, d.z))
        col = rng.choice(CROWN_GREENS)
        if rng.random() < 0.06: col = lerpc(col, hexc("#8A8A3A"), 0.5)          # an old yellowing leaf here and there
        col = shade(col, lerp(0.5, 1.05, depth) * lerp(0.8, 1.08, top))
        leaf(b, p, dirv, nrm.normalized(), rng.uniform(0.75, 1.15) * leaf_len, rng.uniform(0.16, 0.26) * leaf_len, col)

def bromeliad(b, rng, at):
    """A small air plant sitting on a branch: a rosette of stiff leaves, reddish in the middle."""
    for k in range(9):
        a = k / 9 * math.tau + rng.uniform(-0.2, 0.2)
        dirv = Vector((math.cos(a) * 0.7, math.sin(a) * 0.7, 0.75)).normalized()
        col = lerpc(hexc("#4E6E2A"), hexc("#8A3A2A"), rng.uniform(0.0, 0.5))
        leaf(b, at, dirv, Vector((0, 0, 1)).cross(dirv).cross(dirv).normalized() * -1, rng.uniform(0.35, 0.55), 0.07, col, droop=0.35)

def tree(name, seed, height, kind="kapok"):
    """A rainforest tree. kind:
       kapok - tall and straight, big buttress fins, a broad crown on a few thick limbs
       fig   - a strangler fig: shorter, a braided trunk, a wide low crown, aerial roots hanging to the ground
       slim  - a slender mid-canopy tree, leaning, with a smaller crown in two tiers"""
    rng = random.Random(seed)
    b = Builder()
    off = Vector((seed * 1.7, seed * 2.3, 0))
    lean = {"kapok": 0.25, "fig": 0.15, "slim": 0.9}[kind]
    base_r = {"kapok": 0.62, "fig": 0.75, "slim": 0.48}[kind]
    crown = {"kapok": 1.15, "fig": 1.35, "slim": 0.8}[kind]
    def bark(p, t, ang):
        streak = noise.noise(Vector((p.x * 7, p.y * 7, p.z * 0.35)) + off) * 0.5 + 0.5
        c = lerpc(BARK_A, BARK_B, streak)
        lichen = smooth(0.35, 0.6, noise.noise(Vector((p.x * 2.5, p.y * 2.5, p.z * 1.2)) + off * 2) * 0.5 + 0.5)
        c = lerpc(c, BARK_PALE, lichen * 0.45)
        moss = smooth(0.45, 0.0, p.z / height) * smooth(-0.4, 0.5, math.cos(ang - 1.0))
        moss = max(moss, 0.6 * smooth(0.55, 0.8, noise.noise(Vector((p.x * 1.5, p.y * 1.5, p.z * 0.6)) - off) * 0.5 + 0.5))
        return lerpc(c, lerpc(MOSS_A, MOSS_B, streak), moss * 0.75)

    # ---- trunk: a gentle S-curve, thick at the foot
    n = 22
    pts, radii = [], []
    top_t = {"kapok": 0.78, "fig": 0.62, "slim": 0.82}[kind]
    for i in range(n + 1):
        t = i / n * top_t
        bend = Vector((lean * t * t * height * 0.1 + 0.25 * math.sin(t * 3 + seed),
                       0.2 * math.sin(t * 2.2 + seed * 2), t * height))
        pts.append(bend)
        radii.append(base_r * (1 - 0.5 * t / top_t) * (1 + 0.8 * math.exp(-t * 12)))
    trunk_pts = list(pts)
    if kind == "fig":
        # Strangler fig: the trunk is several stems twisted together.
        for k in range(4):
            a0 = k / 4 * math.tau
            sp = [p + Vector((math.cos(a0 + p.z * 0.35) * 0.45, math.sin(a0 + p.z * 0.35) * 0.45, 0)) for p in pts]
            tube(b, sp, [r * 0.55 for r in radii], 10, bark)
        tube(b, pts, [r * 0.7 for r in radii], 12, bark)
    else:
        tube(b, pts, radii, 16, bark)

    def root_col(p, t, ang):
        streak = noise.noise(Vector((p.x * 5, p.y * 5, p.z * 2)) + off) * 0.5 + 0.5
        c = lerpc(shade(BARK_A, 0.92), BARK_B, streak * 0.8)
        return lerpc(c, MOSS_B, smooth(0.8, 0.0, p.z) * 0.5)

    # ---- buttress fins and surface roots, all running into the ground
    fins = {"kapok": rng.randint(5, 6), "fig": 3, "slim": rng.randint(3, 4)}[kind]
    for k in range(fins):
        a = k / fins * math.tau + rng.uniform(-0.35, 0.35)
        d = Vector((math.cos(a), math.sin(a), 0))
        hb = {"kapok": rng.uniform(2.6, 4.2), "fig": rng.uniform(1.2, 2.0), "slim": rng.uniform(0.9, 1.5)}[kind]
        reach = {"kapok": rng.uniform(2.0, 3.4), "fig": rng.uniform(1.6, 2.4), "slim": rng.uniform(0.9, 1.5)}[kind]
        fin(b, d, radii[0], hb, reach, {"kapok": 0.32, "fig": 0.36, "slim": 0.2}[kind], seed + k, root_col)
    for k in range(rng.randint(3, 5)):
        a = rng.uniform(0, math.tau)
        d = Vector((math.cos(a), math.sin(a), 0))
        L = rng.uniform(1.8, 3.6)
        rpts = [d * (radii[0] * 0.6 + L * t) + Vector((0.2 * math.sin(t * 4 + k), 0.2 * math.cos(t * 3 + k), 0.3 * (1 - t) ** 2 - 0.3 * t))
                for t in [i / 6 for i in range(7)]]
        tube(b, rpts, [0.2 * (1 - t * 0.85) for t in [i / 6 for i in range(7)]], 7, root_col)

    # ---- limbs: thick ones from the top of the trunk curving up and out, smaller ones off them
    clusters = []
    perches = []
    tip = trunk_pts[-1]
    limbs = {"kapok": rng.randint(5, 6), "fig": rng.randint(6, 7), "slim": 4}[kind]
    for k in range(limbs):
        a = k / limbs * math.tau + rng.uniform(-0.4, 0.4)
        if kind == "slim":
            start = trunk_pts[int(len(trunk_pts) * rng.uniform(0.6, 0.95))]
        else:
            start = trunk_pts[-1 - rng.randint(0, 3)]
        out = Vector((math.cos(a), math.sin(a), 0))
        L = rng.uniform(4.0, 6.5) * crown
        rise = rng.uniform(0.5, 0.9) * (0.7 if kind == "fig" else 1.0)
        lp = [start + out * (L * t) + Vector((0, 0, L * rise * math.sin(t * 1.4) * (1.1 - 0.3 * t))) for t in [i / 5 for i in range(6)]]
        r0 = radii[-1] * 0.75
        tube(b, lp, [r0 * (1 - 0.8 * i / 5) for i in range(6)], 8, bark)
        clusters.append((lp[-1] + Vector((0, 0, 0.4)), rng.uniform(2.6, 3.4) * crown))
        perches.append(lp[2])
        for j in range(rng.randint(2, 3)):
            s0 = lp[rng.randint(2, 4)]
            a2 = a + rng.uniform(-1.1, 1.1)
            o2 = Vector((math.cos(a2), math.sin(a2), 0))
            L2 = L * rng.uniform(0.35, 0.55)
            e2 = s0 + o2 * L2 + Vector((0, 0, L2 * rng.uniform(0.3, 0.6)))
            tube(b, [s0, (s0 + e2) * 0.5 + Vector((0, 0, 0.3)), e2], [r0 * 0.35, r0 * 0.22, r0 * 0.1], 6, bark)
            clusters.append((e2 + Vector((0, 0, 0.3)), rng.uniform(2.0, 2.8) * crown))
    clusters.append((tip + Vector((0, 0, 1.4 * crown)), 3.0 * crown))
    if kind == "slim":   # a lower tier of leaves partway up
        for k in range(3):
            p = trunk_pts[int(len(trunk_pts) * rng.uniform(0.45, 0.6))]
            a = rng.uniform(0, math.tau)
            e = p + Vector((math.cos(a) * 2.2, math.sin(a) * 2.2, 1.0))
            tube(b, [p, e], [0.14, 0.05], 6, bark)
            clusters.append((e, 1.9))

    # ---- moss pads and air plants on the limbs
    for p in perches[:rng.randint(2, 4)]:
        bromeliad(b, rng, p + Vector((0, 0, 0.15)))

    b.mat = LEAVES   # leaves and vines from here on
    for c, R in clusters:
        crown_cluster(b, rng, c, R, 0.62 if kind != "slim" else 0.7, int(115 * R), 0.95 if kind != "slim" else 0.8)

    # ---- vines hanging from the limbs, swinging in a curve, with leaves along them
    for k in range(rng.randint(3, 5)):
        c, R = rng.choice(clusters)
        top = c + Vector((rng.uniform(-R, R) * 0.7, rng.uniform(-R, R) * 0.7, -0.6))
        L = rng.uniform(height * 0.25, height * 0.55)
        ph = rng.uniform(0, math.tau)
        vpts = [top + Vector((0.35 * math.sin(i * 0.6 + ph) * (i / 10), 0.25 * math.cos(i * 0.5 + ph) * (i / 10), -L * i / 10)) for i in range(11)]
        tube(b, vpts, [0.035] * 11, 4, lambda p, t, a: lerpc(hexc("#3A5224"), hexc("#5C6438"), t))
        for i in range(2, 11):
            if rng.random() < 0.7:
                a = rng.uniform(0, math.tau)
                dirv = Vector((math.cos(a), math.sin(a), -0.6)).normalized()
                leaf(b, vpts[i], dirv, dirv.cross(Vector((0, 0, 1))).cross(dirv).normalized(), rng.uniform(0.18, 0.3), 0.07,
                     rng.choice(CROWN_GREENS[1:5]))

    # ---- fig: aerial roots hanging all the way down to the ground (bark, they don't flutter)
    if kind == "fig":
        b.mat = SOLID
        for k in range(rng.randint(5, 7)):
            c, R = rng.choice(clusters)
            top = c + Vector((rng.uniform(-R, R) * 0.6, rng.uniform(-R, R) * 0.6, -0.8))
            bottom = Vector((top.x * 0.92, top.y * 0.92, -0.3))
            vp = [top.lerp(bottom, i / 10) + Vector((0.1 * math.sin(i * 1.3 + k), 0.1 * math.cos(i * 1.1 + k), 0)) for i in range(11)]
            tube(b, vp, [0.07 + 0.06 * (i / 10) for i in range(11)], 6, bark)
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

def fallen_log(name, seed, length=18.0, r0=0.55):
    """A big rainforest trunk lying along x: lumpy and tapering, a flared root end, a snapped top end
    with pale splintered wood, moss and ferny green along its top."""
    rng = random.Random(seed); b = Builder(); off = Vector((seed * 1.3, seed * 2.1, seed * 0.7))
    rings, segs = 72, 28
    def radius(t, ang):
        r = r0 * (1.0 - 0.28 * t) + 0.12 * max(0.0, 0.12 - t) / 0.12 * (0.6 + 0.4 * abs(math.sin(ang * 2.5)))   # root flare
        r *= 1.0 + 0.07 * noise.noise(Vector((t * 9, math.cos(ang) * 1.5, math.sin(ang) * 1.5)) + off)
        r *= 1.0 - 0.035 * abs(math.sin(ang * 7 + t * 4))                                                       # long bark ridges
        return r
    def col(p, t, ang):
        g = noise.noise(Vector((p.x * 0.6, p.y * 9, p.z * 9)) + off) * 0.5 + 0.5
        k = lerpc(BARK_A, BARK_B, g)
        k = lerpc(k, shade(BARK_B, 0.55), smooth(0.6, 0.95, abs(math.sin(ang * 7 + t * 4))))                   # dark in the cracks
        up = math.sin(ang)                                                                                      # 1 = the top of the log
        m = smooth(0.45, 0.95, up + 0.45 * noise.noise(p * 0.9 + off))
        k = lerpc(k, lerpc(MOSS_A, MOSS_B, g), m * 0.6)
        k = lerpc(k, BARK_PALE, smooth(0.55, 0.85, noise.noise(p * 2.2 + off * 2) * 0.5 + 0.5) * 0.35 * (1 - m))  # lichen
        return lerpc(k, shade(BARK_B, 0.5), smooth(-0.2, -0.8, up) * 0.6)                                     # damp underside
    # the tube, built by hand (radius varies round the ring)
    first = len(b.verts)
    for i in range(rings):
        t = i / (rings - 1)
        x = (t - 0.5) * length
        sag = 0.04 * math.sin(math.pi * t)
        for s in range(segs):
            ang = s / segs * math.tau
            r = radius(t, ang)
            p = Vector((x, math.cos(ang) * r, math.sin(ang) * r + sag))
            b.v(p, col(p, t, ang))
    for i in range(rings - 1):
        for s in range(segs):
            a, c = first + i * segs + s, first + i * segs + (s + 1) % segs
            b.f(a, c, c + segs, a + segs)
    # ends: the root end closed dark, the snapped end jagged with pale splintered heartwood
    for end, sign in ((0, -1), (rings - 1, 1)):
        rim = [first + end * segs + s for s in range(segs)]
        cx = (end / (rings - 1) - 0.5) * length
        inner = []
        for s in range(segs):
            rp = b.verts[rim[s]]
            jag = rng.uniform(0.05, 0.45) if sign > 0 else 0.05
            inner.append(b.v((rp.x + sign * jag, rp.y * 0.82, rp.z * 0.82 + 0.03), lerpc(hexc("#B59A6E"), BARK_B, 0.25) if sign > 0 else shade(BARK_B, 0.6)))
        cen = b.v((cx + sign * (0.2 if sign > 0 else 0.0), 0, 0.06), hexc("#C4A878") if sign > 0 else shade(BARK_B, 0.5))
        for s in range(segs):
            s2 = (s + 1) % segs
            if sign > 0: b.f(rim[s], inner[s], inner[s2], rim[s2]); b.f(inner[s], cen, inner[s2])
            else: b.f(rim[s], rim[s2], inner[s2], inner[s]); b.f(inner[s], inner[s2], cen)
    return b.build(name, recalc_normals=True)

# ---------------------------------------------------------------- the salvage boat
# Built in the game's own coordinates (x right, y up, z toward the bow) so every part lines up
# with the level's collision boxes. E() turns game coordinates into Blender ones (z up).
def E(x, y, z): return Vector((x, -z, y))

def epiece(b, c, h, seed, colfn, radius=0.03, **kw):
    """piece() with center and half-size given in game coordinates."""
    piece(b, E(*c), (h[0], h[2], h[1]), radius, seed, colfn, **kw)

def ecol(fn):
    """Color function written in game coordinates (x, y, z)."""
    return lambda p, n, crevice: fn(p.x, p.z, -p.y, crevice)

def torus(b, center, axis, R, r, col, segs=20, tsegs=8):
    """A ring around `axis` (Blender coords): tires, life rings, porthole rims."""
    axis = axis.normalized(); e1 = axis.orthogonal().normalized(); e2 = axis.cross(e1).normalized()
    grid = []
    for i in range(segs):
        u = i / segs * math.tau
        ring_dir = e1 * math.cos(u) + e2 * math.sin(u)
        row = []
        for j in range(tsegs):
            v = j / tsegs * math.tau
            p = center + ring_dir * (R + r * math.cos(v)) + axis * (r * math.sin(v))
            row.append(b.v(p, col(u, v)))
        grid.append(row)
    for i in range(segs):
        for j in range(tsegs):
            i2, j2 = (i + 1) % segs, (j + 1) % tsegs
            idx = [grid[i][j], grid[i2][j], grid[i2][j2], grid[i][j2]]
            u = (i + 0.5) / segs * math.tau
            mid = center + (e1 * math.cos(u) + e2 * math.sin(u)) * R
            face_c = sum((b.verts[k] for k in idx), Vector()) / 4
            b.face_toward(idx, face_c - mid)

def disk(b, center, normal, radius, col, segs=18):
    normal = normal.normalized(); e1 = normal.orthogonal().normalized(); e2 = normal.cross(e1)
    c = b.v(center, col)
    ring = [b.v(center + (e1 * math.cos(i / segs * math.tau) + e2 * math.sin(i / segs * math.tau)) * radius, col) for i in range(segs)]
    for i in range(segs): b.face_toward([c, ring[i], ring[(i + 1) % segs]], normal)

def boat_w(z):
    """Half-width of the deck at z: full beam aft, a curved bow from z = 10 to the stem at z = 18."""
    if z >= 18.0: return 0.0
    if z > 10.0:
        u = (z - 10.0) / 8.0
        return 5.0 * max(0.0, 1.0 - u ** 2.2) ** 0.6
    if z < -13.4:
        t = 1.0 - (z + 14.0) / 0.6
        return 5.0 - 0.5 * t * t
    return 5.0

def boat_keel(z):
    return -1.5 + (1.3 * ((z - 8.0) / 10.0) ** 2 if z > 8.0 else 0.0)

HULL_TOP, HULL_STRIPE, HULL_BOOT = hexc("#6E3B2C"), hexc("#D8D2C4"), hexc("#1E1F1E")
ANTIFOUL, ALGAE, RUST, RUST_DARK = hexc("#5C2A22"), hexc("#4A5236"), hexc("#8A4A22"), hexc("#4A2A18")
DECK, DECK_WORN, DECK_GAP = hexc("#626E6C"), hexc("#8A8F8A"), hexc("#22272A")    # weathered grey-green deck paint
RAIL_POST, RAIL = hexc("#E0DCD0"), hexc("#B5523F")
WHITE_PAINT, GLASS, FRAME = hexc("#E6E2D8"), hexc("#1C262C"), hexc("#3A4248")
HULL_LEVELS = [(-1.50, "bottom"), (-1.42, "bottom"), (-1.30, "bottom"), (-1.10, "bottom"), (-0.85, "bottom"),
               (-0.55, "bottom"), (-0.20, "bottom"), (0.10, "bottom"), (0.102, "boot"), (0.35, "boot"),
               (0.352, "top"), (0.40, "top"), (0.90, "weld"), (1.30, "top"), (1.62, "top"), (1.622, "stripe"),
               (1.78, "stripe"), (1.782, "top"), (2.0, "top"), (2.2, "top")]
SCUPPERS = [-12.5 + 3.0 * i for i in range(9)]

def hull_col(band, x, y, z):
    off = Vector((3.1, 7.7, 1.3))
    n1 = noise.noise(Vector((x * 0.6, y * 0.8, z * 0.6)) + off) * 0.5 + 0.5
    if band == "bottom":
        c = lerpc(ANTIFOUL, ALGAE, smooth(-0.7, 0.05, y) * (0.4 + 0.4 * n1))
    elif band == "boot": c = HULL_BOOT
    elif band == "stripe": c = HULL_STRIPE
    else:
        panel = math.floor((z + 14.0) / 2.4)
        c = shade(HULL_TOP, 0.93 + 0.1 * ((panel * 7919) % 13) / 13.0)
        if band == "weld": c = shade(c, 0.8)
    if band in ("top", "weld", "stripe"):
        streak = 0.0
        for zs in SCUPPERS:
            streak = max(streak, math.exp(-((z - zs) / 0.22) ** 2))
        streak *= smooth(0.2, 2.1, y) * (0.55 + 0.45 * (noise.noise(Vector((z * 5.0, y * 0.6, x)) + off) * 0.5 + 0.5))
        c = lerpc(c, RUST, min(1.0, streak) * 0.75)
        c = lerpc(c, RUST_DARK, smooth(0.62, 0.85, noise.noise(Vector((x, y * 2.0, z)) * 1.6 + off)) * 0.4)
    return shade(c, 0.86 + 0.22 * n1)

def boat_hull(name, seed=1):
    b = Builder()
    zs = [-14.0 + 0.25 * i for i in range(129)]          # -14 .. 18
    inside = Vector((0.0, 0.9, 4.0))                     # a point inside the hull, for facing faces outward
    sections = []
    for z in zs:
        w, yk = boat_w(z), boat_keel(z)
        right, left = [], []
        for (ym, band) in HULL_LEVELS:
            y = yk + (ym + 1.5) / 1.6 * (0.1 - yk) if ym <= 0.1 else ym
            h = max(0.0, min(1.0, (y - yk) / max(0.4 - yk, 1e-3)))
            x = w * (1.0 - (1.0 - h) ** 2.2)
            right.append(b.v(E(x, y, z), hull_col(band, x, y, z)))
            left.append(b.v(E(-x, y, z), hull_col(band, -x, y, z)))
        sections.append((z, w, right, left))
    for i in range(len(sections) - 1):
        for side in (2, 3):
            ra, rb = sections[i][side], sections[i + 1][side]
            for j in range(len(HULL_LEVELS) - 1):
                idx = [ra[j], ra[j + 1], rb[j + 1], rb[j]]
                fc = sum((b.verts[k] for k in idx), Vector()) / 4
                b.face_toward(idx, fc - E(*inside))
    # transom (flat stern)
    z0, w0, r0, l0 = sections[0]
    ctr = b.v(E(0.0, 0.4, z0), shade(HULL_TOP, 0.9))
    ring = r0 + list(reversed(l0))
    for k in range(len(ring)):
        b.face_toward([ctr, ring[k], ring[(k + 1) % len(ring)]], E(0, 0, -1))
    # gunwale cap (white top) and its inner face down to the deck
    cap_prev = None
    for (z, w, right, left) in sections:
        wi = max(w - 0.12, 0.0)
        row = {}
        for sgn in (1, -1):
            row[sgn] = (b.v(E(sgn * w, 2.2, z), shade(HULL_STRIPE, 0.92)), b.v(E(sgn * wi, 2.2, z), shade(HULL_STRIPE, 0.85)),
                        b.v(E(sgn * wi, 2.2, z), shade(HULL_TOP, 0.8)), b.v(E(sgn * wi, 2.1, z), shade(HULL_TOP, 0.7)))
        if cap_prev:
            for sgn in (1, -1):
                a, c = cap_prev[sgn], row[sgn]
                b.face_toward([a[0], a[1], c[1], c[0]], E(0, 1, 0))
                b.face_toward([a[2], a[3], c[3], c[2]], E(-sgn, 0, 0))
        cap_prev = row
    # deck: steel plates following the hull lines, with dark gaps between them
    under = []
    for z in zs:
        hw = max(boat_w(z) - 0.12, 0.0)
        under.append((b.v(E(-hw, 2.095, z), DECK_GAP), b.v(E(hw, 2.095, z), DECK_GAP)))
    for i in range(len(under) - 1):
        b.face_toward([under[i][0], under[i][1], under[i + 1][1], under[i + 1][0]], E(0, 1, 0))
    rows = [-13.95 + 1.2 * i for i in range(27)]
    cols = 8
    off = Vector((5.5, 2.2, 9.1))
    for r in range(len(rows) - 1):
        z0, z1 = rows[r], rows[r + 1]
        if boat_w(z1) - 0.12 < 0.25: break
        for cidx in range(cols):
            u0, u1 = -1 + 2 * cidx / cols, -1 + 2 * (cidx + 1) / cols
            plate_shade = 0.9 + 0.16 * (((r * 31 + cidx * 17) * 7919) % 11) / 11.0
            n = 6
            grid = []
            for a in range(n + 1):
                zz = lerp(z0 + 0.012, z1 - 0.012, a / n)
                hw = max(boat_w(zz) - 0.12, 0.0)
                row = []
                for c2 in range(n + 1):
                    uu = lerp(u0, u1, c2 / n)
                    xx = uu * hw + (0.012 if c2 == 0 else -0.012 if c2 == n else 0.0)
                    col = shade(DECK, plate_shade)
                    col = lerpc(col, DECK_WORN, smooth(1.4, 0.2, abs(xx)) * 0.35)                    # worn walkway
                    spot = noise.noise(Vector((xx, zz, 0)) * 0.9 + off) * 0.5 + 0.5
                    col = lerpc(col, RUST, smooth(0.62, 0.82, spot) * 0.55)                            # rust patches
                    col = lerpc(col, RUST_DARK, smooth(4.0, 4.7, abs(xx)) * 0.5)                          # grime by the gunwale
                    streak = noise.noise(Vector((xx * 3.0, zz * 0.25, 7.0)) + off) * 0.5 + 0.5
                    col = shade(col, 0.86 + 0.22 * streak)                                               # long grime streaks fore and aft
                    col = shade(col, 0.95 + 0.1 * (noise.noise(Vector((xx, zz, 3.0)) * 6.0 + off) * 0.5 + 0.5))   # fine paint variation
                    if a in (0, n) or c2 in (0, n): col = shade(col, 0.82)
                    row.append(b.v(E(xx, 2.1, zz), col))
                grid.append(row)
            for a in range(n):
                for c2 in range(n):
                    b.face_toward([grid[a][c2], grid[a][c2 + 1], grid[a + 1][c2 + 1], grid[a + 1][c2]], E(0, 1, 0))
    # railings: posts plus a top and middle rail following the deck edge round the bow
    up = E(0, 1, 0)
    path = []
    z = -13.6
    while boat_w(z) - 0.35 > 0.35:
        path.append((boat_w(z) - 0.35, z)); z += 0.5 if z < 9.5 else 0.2
    zend = path[-1][1]
    right_side = [E(x, 0, zz) for (x, zz) in path]
    rail_xz = [Vector((v.x, v.y, 0)) for v in right_side] + [Vector((-v.x, v.y, 0)) for v in reversed(right_side)]
    for (h, r, colr) in ((3.1, 0.05, RAIL), (2.65, 0.03, RAIL)):
        pts = [Vector((v.x, v.y, h)) for v in rail_xz]
        tube(b, pts, [r] * len(pts), 8, lambda p, t, a, c=colr: shade(c, 0.85 + 0.2 * (noise.noise(p * 3.0) * 0.5 + 0.5)), up=up)
    posts = [-13.6 + 2.72 * k for k in range(9)]                # same spacing as the old rail posts
    zz = posts[-1] + 1.3
    while zz < zend: posts.append(zz); zz += 1.3
    post_points = []
    for zp in posts:
        hw = boat_w(zp) - 0.35
        for sgn in (1, -1): post_points.append(E(sgn * hw, 0, zp))
    post_points.append(E(0, 0, zend + 0.05))
    for pp in post_points:
        tube(b, [Vector((pp.x, pp.y, 2.1)), Vector((pp.x, pp.y, 3.15))], [0.05, 0.045], 8, lambda p, t, a: RAIL_POST)
    # tyre fenders hanging over the side on short ropes
    tyre = lambda u, v: shade(hexc("#1B1B1B"), 0.8 + 0.4 * (0.5 + 0.5 * math.cos(v * 2)))
    for zf in (-9.5, -4.0, 4.2, 7.5):
        for sgn in (1, -1):
            torus(b, E(sgn * 5.13, 1.2, zf), E(1, 0, 0), 0.32, 0.12, tyre)
            tube(b, [E(sgn * 5.1, 1.5, zf), E(sgn * 5.06, 2.0, zf), E(sgn * 4.95, 2.22, zf)], [0.022] * 3, 5,
                 lambda p, t, a: hexc("#A88A58"))
    # portholes under the wheelhouse
    rim = lambda u, v: hexc("#C9B27A")
    for zp in (-12.8, -11.4, -10.0):
        for sgn in (1, -1):
            torus(b, E(sgn * 5.03, 1.15, zp), E(1, 0, 0), 0.17, 0.035, rim, segs=16, tsegs=6)
            disk(b, E(sgn * 5.012, 1.15, zp), E(sgn, 0, 0), 0.17, GLASS)
    # anchors at the bow
    for sgn in (1, -1):
        zc = 15.0
        x = boat_w(zc) + 0.07
        dark = lambda p, n, c: lerpc(hexc("#2E2E30"), RUST, 0.25 + 0.4 * (noise.noise(p * 4.0) * 0.5 + 0.5))
        torus(b, E(sgn * (boat_w(zc) + 0.02), 1.85, zc), E(1, 0, 0), 0.22, 0.05, lambda u, v: hexc("#3A3A3C"), segs=16, tsegs=6)
        epiece(b, (sgn * x, 1.25, zc), (0.06, 0.45, 0.06), 3, dark, chip=0.0, cuts=2)              # shank
        epiece(b, (sgn * x, 1.62, zc), (0.06, 0.05, 0.32), 4, dark, chip=0.0, cuts=2)              # stock
        epiece(b, (sgn * x, 0.82, zc), (0.06, 0.06, 0.42), 5, dark, chip=0.0, cuts=2)              # crown
        epiece(b, (sgn * x, 0.95, zc - 0.42), (0.06, 0.16, 0.07), 6, dark, chip=0.0, cuts=2)       # flukes
        epiece(b, (sgn * x, 0.95, zc + 0.42), (0.06, 0.16, 0.07), 7, dark, chip=0.0, cuts=2)
    return b.build(name)

def wall_col(x, y, z, crevice):
    """White superstructure paint with rust drips and grime."""
    off = Vector((1.7, 4.4, 2.9))
    n1 = noise.noise(Vector((x, y, z)) * 1.5 + off) * 0.5 + 0.5
    c = shade(WHITE_PAINT, 0.88 + 0.14 * n1)
    drip = smooth(0.55, 0.85, noise.noise(Vector((x * 4.0, y * 0.35, z * 4.0)) + off) * 0.5 + 0.5)
    c = lerpc(c, RUST, drip * 0.55 * smooth(4.9, 3.0, y))
    c = lerpc(c, shade(WHITE_PAINT, 0.55), smooth(2.6, 2.1, y) * 0.5)          # dirty along the deck
    if y > 4.9:                                                                 # the roof: soot from the stack, standing-water stains
        g = noise.noise(Vector((x, 0, z)) * 0.8 + off) * 0.5 + 0.5
        c = lerpc(c, hexc("#4E4A44"), smooth(0.35, 0.75, g) * 0.7)
        c = shade(c, 0.7 + 0.2 * (noise.noise(Vector((x, 0, z)) * 3.0) * 0.5 + 0.5))
    return lerpc(c, RUST_DARK, crevice * 0.5)

def boat_wheelhouse(name, seed=2):
    """Fills the wheelhouse box exactly: x -4..4, y 2.1..5.1, z -13.8..-8.2."""
    b = Builder(); wc = ecol(wall_col)
    piece(b, E(0, 3.525, -11.0), (3.85, 2.65, 1.425), 0.06, seed, wc, chip=0.02, cuts=24)                # walls (dense: the rust drips live in the vertex colours)
    piece(b, E(0, 5.025, -11.0), (4.0, 2.8, 0.075), 0.03, seed + 1, wc, chip=0.01, cuts=20)              # roof
    piece(b, E(0, 4.9, -11.0), (3.92, 2.72, 0.04), 0.01, seed + 2, ecol(lambda x, y, z, c: shade(RAIL, 0.9)), chip=0.0, cuts=4)  # trim
    glass = ecol(lambda x, y, z, c: lerpc(GLASS, hexc("#5E7480"), smooth(3.9, 4.8, y) * 0.5))
    frame = ecol(lambda x, y, z, c: FRAME)
    for xw in (-2.2, 0.0, 2.2):                                                   # front windows
        piece(b, E(xw, 4.3, -8.33), (0.82, 0.025, 0.47), 0.02, 9, frame, chip=0.0, cuts=2)
        piece(b, E(xw, 4.3, -8.30), (0.74, 0.02, 0.4), 0.01, 10, glass, chip=0.0, cuts=2)
    for sgn in (1, -1):                                                           # side windows
        for zw in (-9.3, -10.7):
            piece(b, E(sgn * 3.87, 4.25, zw), (0.025, 0.6, 0.42), 0.02, 11, frame, chip=0.0, cuts=2)
            piece(b, E(sgn * 3.9, 4.25, zw), (0.02, 0.52, 0.35), 0.01, 12, glass, chip=0.0, cuts=2)
    # port-side door with a round window and a handle
    door = ecol(lambda x, y, z, c: lerpc(shade(WHITE_PAINT, 0.8), RUST, smooth(2.6, 2.15, y) * 0.5))
    piece(b, E(-3.88, 3.1, -12.4), (0.03, 0.48, 0.98), 0.03, 13, door, chip=0.01, cuts=3)
    disk(b, E(-3.92, 3.6, -12.4), E(-1, 0, 0), 0.15, GLASS)
    torus(b, E(-3.915, 3.6, -12.4), E(1, 0, 0), 0.15, 0.025, lambda u, v: FRAME, segs=14, tsegs=5)
    piece(b, E(-3.93, 3.05, -12.05), (0.03, 0.1, 0.025), 0.01, 14, frame, chip=0.0, cuts=1)
    # life ring on the starboard wall
    ring_col = lambda u, v: hexc("#E2531E") if int(u / (math.tau / 8)) % 2 == 0 else hexc("#EEEAE0")
    torus(b, E(3.97, 3.5, -12.4), E(1, 0, 0), 0.28, 0.07, ring_col, segs=24, tsegs=8)
    # portholes at the back
    for xp in (-1.6, 1.6):
        disk(b, E(xp, 4.1, -13.67), E(0, 0, -1), 0.2, GLASS)
        torus(b, E(xp, 4.1, -13.66), E(0, 0, 1), 0.2, 0.03, lambda u, v: FRAME, segs=14, tsegs=5)
    return b.build(name)

def boat_mast(name, seed=3):
    """Mast, lights, radar, aerials, searchlight and exhaust stack on the wheelhouse roof."""
    b = Builder(); up = E(0, 1, 0)
    white = lambda p, t, a: shade(WHITE_PAINT, 0.85 + 0.15 * (noise.noise(p * 2.0) * 0.5 + 0.5))
    tube(b, [E(0, 5.1, -11.5), E(0, 9.1, -11.5)], [0.13, 0.08], 12, white)                       # mast
    tube(b, [E(-1.2, 8.4, -11.5), E(1.2, 8.4, -11.5)], [0.05, 0.05], 8, white, up=up)             # crossbar
    lamp = lambda col: ecol(lambda x, y, z, c: col)
    piece(b, E(-1.22, 8.5, -11.5), (0.07, 0.07, 0.09), 0.02, 1, lamp(hexc("#C42A20")), chip=0.0, cuts=1)   # port light
    piece(b, E(1.22, 8.5, -11.5), (0.07, 0.07, 0.09), 0.02, 2, lamp(hexc("#2DA04A")), chip=0.0, cuts=1)    # starboard light
    piece(b, E(0, 9.2, -11.5), (0.07, 0.07, 0.1), 0.02, 3, lamp(hexc("#F2EEDC")), chip=0.0, cuts=1)       # masthead light
    piece(b, E(0, 7.35, -11.5), (0.35, 0.35, 0.04), 0.01, 4, ecol(wall_col), chip=0.0, cuts=2)              # radar platform
    piece(b, E(0, 7.52, -11.5), (0.06, 0.06, 0.13), 0.01, 5, lamp(FRAME), chip=0.0, cuts=1)                 # radar pivot
    piece(b, E(0, 7.7, -11.5), (0.85, 0.09, 0.07), 0.04, 6, ecol(lambda x, y, z, c: shade(WHITE_PAINT, 0.95)), chip=0.0, cuts=3)  # radar bar
    for xa in (-2.6, 2.6):                                                                          # whip aerials
        tube(b, [E(xa, 5.1, -13.2), E(xa, 7.2, -13.2)], [0.025, 0.008], 5, lambda p, t, a: hexc("#D8D8D2"))
        piece(b, E(xa, 5.15, -13.2), (0.06, 0.06, 0.05), 0.01, 7, lamp(FRAME), chip=0.0, cuts=1)
    # searchlight on a stand at the front of the roof
    tube(b, [E(0, 5.1, -8.8), E(0, 5.4, -8.8)], [0.05, 0.05], 8, lambda p, t, a: FRAME)
    tube(b, [E(0, 5.55, -9.05), E(0, 5.55, -8.6)], [0.17, 0.19], 14, lambda p, t, a: shade(WHITE_PAINT, 0.8), up=up)
    disk(b, E(0, 5.55, -8.6), E(0, 0, 1), 0.18, hexc("#FFF4C8"))
    disk(b, E(0, 5.55, -9.05), E(0, 0, -1), 0.17, shade(WHITE_PAINT, 0.7))
    # exhaust stack with soot at the top
    soot = lambda p, t, a: lerpc(hexc("#2A2A2A"), hexc("#0E0E0E"), t)
    tube(b, [E(2.8, 5.1, -13.1), E(2.8, 6.3, -13.1)], [0.2, 0.18], 14, soot)
    disk(b, E(2.8, 6.3, -13.1), E(0, 1, 0), 0.18, hexc("#050505"))
    # horn
    tube(b, [E(-0.6, 5.35, -9.0), E(-0.6, 5.35, -8.55)], [0.04, 0.12], 10, lambda p, t, a: hexc("#B8B8B0"), up=up)
    tube(b, [E(-0.6, 5.1, -9.0), E(-0.6, 5.32, -9.0)], [0.03, 0.03], 6, lambda p, t, a: FRAME)
    return b.build(name)

CRANE_PAINT = hexc("#E2E0D8")
def crane_col(x, y, z, crevice):
    off = Vector((2.2, 1.1, 6.6))
    n1 = noise.noise(Vector((x, y, z)) * 2.0 + off) * 0.5 + 0.5
    c = shade(CRANE_PAINT, 0.85 + 0.15 * n1)
    c = lerpc(c, RUST, smooth(0.6, 0.85, noise.noise(Vector((x * 3, y * 0.6, z * 3)) + off) * 0.5 + 0.5) * 0.6)
    return lerpc(c, RUST_DARK, crevice * 0.5)

def boat_crane(name, seed=4):
    b = Builder(); up = E(0, 1, 0); cc = ecol(crane_col)
    X, Z = 3.2, 4.0
    epiece(b, (X, 2.3, Z), (0.7, 0.2, 0.7), seed, ecol(lambda x, y, z, c: lerpc(hexc("#9AA0A3"), RUST_DARK, c * 0.6)), chip=0.03, cuts=4)
    # hazard stripes round the bottom of the column
    def col_col(p, t, a):
        y = p.z
        if y < 3.0:
            band = int((y * 6.0 + a / math.tau * 2.0)) % 2
            return hexc("#E0B020") if band == 0 else hexc("#1E1E1E")
        return crane_col(p.x, p.z, -p.y, 0.0)
    tube(b, [E(X, 2.5, Z), E(X, 3.0, Z), E(X, 6.6, Z)], [0.38, 0.37, 0.32], 18, col_col)
    epiece(b, (X, 6.85, Z), (0.45, 0.3, 0.55), seed + 1, cc, chip=0.03, cuts=4)                           # slewing housing
    tube(b, [E(X - 0.35, 6.95, Z + 0.6), E(X + 0.35, 6.95, Z + 0.6)], [0.17, 0.17], 14,
         lambda p, t, a: hexc("#3A3A38"), up=up)                                                         # winch drum
    epiece(b, (X, 7.35, 1.8), (0.25, 0.25, 2.6), seed + 2, cc, chip=0.03, cuts=8)                         # boom
    for zz in (0.2, 1.4, 2.6):                                                                            # lightening holes
        disk(b, E(X + 0.255, 7.35, zz), E(1, 0, 0), 0.12, hexc("#2A2A2A"))
        disk(b, E(X - 0.255, 7.35, zz), E(-1, 0, 0), 0.12, hexc("#2A2A2A"))
    torus(b, E(X, 7.2, -0.6), E(1, 0, 0), 0.16, 0.05, lambda u, v: hexc("#3A3A38"), segs=16, tsegs=6)     # sheave
    tube(b, [E(X, 5.7, Z - 0.2), E(X, 6.5, 3.2)], [0.11, 0.11], 10, lambda p, t, a: hexc("#4A4A48"), up=up)   # ram body
    tube(b, [E(X, 6.5, 3.2), E(X, 7.12, 2.5)], [0.06, 0.06], 8, lambda p, t, a: hexc("#C8CCD0"), up=up)    # ram rod
    tube(b, [E(X, 7.05, -0.6), E(X, 4.6, -0.6)], [0.025, 0.025], 6, lambda p, t, a: hexc("#2A2A2A"))     # cable
    epiece(b, (X, 4.45, -0.6), (0.15, 0.13, 0.15), seed + 3, ecol(lambda x, y, z, c: hexc("#E0B020")), chip=0.01, cuts=2)  # hook block
    hook = [E(X, 4.3, -0.6), E(X, 4.05, -0.6), E(X, 3.92, -0.5), E(X, 3.95, -0.38), E(X, 4.08, -0.36)]
    tube(b, hook, [0.045, 0.045, 0.042, 0.035, 0.03], 8, lambda p, t, a: hexc("#3A3A3C"), up=E(1, 0, 0))
    return b.build(name)

def gas_tank(name, seed=5):
    b = Builder(); off = Vector((seed * 2.3, 1.0, 0.0))
    yellow = hexc("#D9A520")
    def tank_col(p, t, a):
        k = shade(yellow, 0.85 + 0.2 * (noise.noise(p * 3.0 + off) * 0.5 + 0.5))
        chip = smooth(0.65, 0.8, noise.noise(p * 9.0 + off) * 0.5 + 0.5)
        k = lerpc(k, hexc("#6A6A66"), chip * 0.8)                                  # paint chipped to bare metal
        return lerpc(k, RUST_DARK, smooth(0.15, 0.0, p.z) * 0.6)                   # grime at the foot
    prof = [(0.0, 0.26), (0.03, 0.27), (0.05, 0.28), (0.78, 0.28), (0.84, 0.26), (0.89, 0.21), (0.92, 0.14), (0.935, 0.08)]
    first = len(b.verts)
    tube(b, [Vector((0, 0, y)) for y, _ in prof], [r for _, r in prof], 20, tank_col)
    rings = len(prof)
    bottom = [first + s for s in range(20)]
    top = [first + (rings - 1) * 20 + s for s in range(20)]
    cb = b.v(Vector((0, 0, 0)), shade(yellow, 0.5)); ct = b.v(Vector((0, 0, 0.935)), shade(yellow, 0.8))
    for s in range(20):
        b.f(cb, bottom[(s + 1) % 20], bottom[s]); b.f(ct, top[s], top[(s + 1) % 20])
    tube(b, [Vector((0, 0, 0.93)), Vector((0, 0, 1.0))], [0.05, 0.05], 10, lambda p, t, a: hexc("#7A7A74"))
    torus(b, Vector((0, 0, 0.99)), Vector((0, 0, 1)), 0.06, 0.012, lambda u, v: hexc("#2E6E3A"), segs=12, tsegs=5)
    return b.build(name, recalc_normals=True)

def bounds_game(ob):
    """The model's box in game coordinates (min, max)."""
    vs = [ob.matrix_world @ v.co for v in ob.data.vertices]
    g = [(v.x, v.z, -v.y) for v in vs]
    mn = [min(p[i] for p in g) for i in range(3)]; mx = [max(p[i] for p in g) for i in range(3)]
    return mn, mx

# ---------------------------------------------------------------- build everything
try:
    clear_scene()
    made = [
        rock("rock_a", 3, (1.3, 1.1, 0.95)),
        rock("rock_b", 8, (1.7, 1.2, 0.55)),
        rock("rock_c", 15, (1.0, 0.9, 1.25), layered=True),
        tree("tree_a", 21, 18.0, "kapok"),
        tree("tree_b", 34, 16.0, "fig"),
        tree("tree_c", 47, 15.0, "slim"),
        tree("tree_d", 58, 19.0, "kapok"),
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
        fallen_log("fallen_log", 77),
    ]
    boat = [boat_hull("boat_hull"), boat_wheelhouse("boat_wheelhouse"), boat_mast("boat_mast"),
            boat_crane("boat_crane"), gas_tank("gas_tank", 5)]
    made += boat
    only = [n for n in os.environ.get("RELIC_ONLY", "").split(",") if n]
    if only:
        # RELIC_ONLY=tree_a,tree_b: export (and preview) just those models, leave every other file alone.
        made = [ob for ob in made if ob.name in only]
        boat = []
    for ob in made: export(ob)

    # Where each boat part sits, in game coordinates (the level file places them with this).
    import json
    if boat:
      with open(os.path.join(ART, "boat_parts.json"), "w") as fh:
        json.dump({ob.name: bounds_game(ob) for ob in boat}, fh, indent=1)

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
    def frame(objs, direction):
        pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
        mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        center = (mn + mx) * 0.5
        r = (mx - mn).length * 0.5
        cam.location = center + direction.normalized() * r * 2.6
        cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
    meshes = [o for o in scene.objects if o.type == 'MESH']
    for ob in made:
        for other in meshes: other.hide_render = other is not ob
        frame([ob], Vector((1.6, -2.4, 1.2)))
        scene.render.filepath = os.path.join(prev_dir, ob.name + ".png")
        bpy.ops.render.render(write_still=True)
    # The whole boat, put together the way the level places it
    for other in meshes: other.hide_render = other not in boat[:4]
    scene.render.resolution_x, scene.render.resolution_y = 900, 560
    for label, d in ([] if not boat else (("boat_assembled", Vector((2.0, -1.4, 0.9))), ("boat_assembled_stern", Vector((-1.8, 2.2, 1.1))))):
        frame(boat[:4], d)
        scene.render.filepath = os.path.join(prev_dir, label + ".png")
        bpy.ops.render.render(write_still=True)
    for other in meshes: other.hide_render = False
    if not only: bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, "relic_assets.blend"))
    log("DONE")
except Exception:
    traceback.print_exc()
    log("FAILED")
