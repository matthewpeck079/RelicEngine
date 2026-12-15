# furn_war_burnt_armchair: what is left of an upholstered bergere armchair after a flat fire (Art/hq/STYLE.md, round 2).
#
# Starts from Poly Haven's scanned ArmChair_01 (a carved Louis-style tub bergere). Its carved show-wood frame is kept
# and charred; all its upholstery is burnt away except low remnants of its own grey cloth that were tacked to the seat
# rail and the left arm, which a cloth simulation lets slump and hang from their tack lines over the charred wood.
# The hidden frame that the upholstery covered (seat rails, back stiles, back rail, the tub rail under the crest) is
# swept along lines measured off the scan, eroded by the fire and checked across the grain by real notches; the back
# seat rail burnt through and dropped. The right arm burnt through at the post and the arm rail and fell to the floor
# (a rigid-body drop). The seat's double-cone coil springs fell through when the webbing burnt and stand, lean and lie
# in the ash under the seat, with the sagging edge wire across them; three sinuous springs hang across the back, one
# torn loose. All springs are round wire tubes. Ash fell through onto the floor under and around it, with chunks of
# charcoal from the burnt rails.
#
# Surfaces all come from CC0 scans (python3 /home/claude/cc0/cc0.py): ArmChair_01's own lacquered wood and grey cloth;
# mud_cracked_dry_03's crack network (scaled to the 8-20 mm alligator checks of charred hardwood, stretched along the
# grain), toned by pine_bark's relief and burned_ground_01's crumb, for the black glassy char; sand_01 + burned_ground_01 for the ash; Rust004 / Rust007 / Rust009 for fire-scaled,
# rusting spring steel. Noise is used only as masks between scans. Frame, cloth and ash are baked (Cycles) into their
# own atlases with the geometry's AO, upward faces (ash) and height (less char near the floor), in
# Art/hq_textures/burnt_armchair/.
#
# Run: HQ_THREADS=1 /home/claude/bvenv/bin/python Art/hq/build_burnt_armchair.py          (build + bake + export)
#      STAGE=geo  ...                                                                    (geometry + clay check only)
#      PREVIEW=1 /home/claude/bvenv/bin/python Art/hq/build_burnt_armchair.py             (previews of the export)
import os, sys, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hq_kit as K
import bpy, bmesh
import numpy as np
from PIL import Image
from mathutils import Vector, Matrix, noise
from mathutils.bvhtree import BVHTree

NAME = 'furn_war_burnt_armchair'
TEXD = os.path.join(K.ROOT, 'Art', 'hq_textures', 'burnt_armchair')
CC0 = '/home/claude/cc0/assets/'
CHAIR = CC0 + 'ArmChair_01/2k/ArmChair_01_2k.gltf'
STAGE = os.environ.get('STAGE', 'all')
WORK = os.environ.get('BA_WORK', '/tmp/ba')
os.makedirs(TEXD, exist_ok=True); os.makedirs(WORK, exist_ok=True)
CHAR_U, CHAR_V = 0.09, 0.17      # metres per repeat of the swept members' UVs across / along the grain
CHAR_K = 0.62                    # the char scan read 1/CHAR_K larger than that (alligator checks of 1-3 cm)
SRC_M = 2.077                    # metres per unit of the scan's UVs (measured)
random.seed(11)


# ----------------------------------------------------------------------------------------------- small helpers
def nz(p, s=1.0, seed=0.0):
    return noise.noise(Vector((p[0] * s + seed * 7.13, p[1] * s - seed * 3.71, p[2] * s + seed * 1.37)))


def sm(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0))); return t * t * (3 - 2 * t)


def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    return ob


def catmull(pts, step, closed=False):
    """Resample a polyline through pts (Catmull-Rom) at about step metres."""
    P = [Vector(p) for p in pts]
    P = ([P[-1]] + P + [P[0], P[1]]) if closed else ([P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]])
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        n = max(2, int((p2 - p1).length / step))
        for k in range(n):
            t = k / n
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                              (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(out[0].copy() if closed else P[-2])
    return out


def frames(pts, up=None):
    """Parallel-transport frames (tangent, side, up) along a polyline; with up, the section's up follows that vector."""
    out = []
    t0 = (pts[1] - pts[0]).normalized()
    ref = Vector(up) if up is not None else (Vector((0, 0, 1)) if abs(t0.z) < 0.85 else Vector((1, 0, 0)))
    n = t0.cross(ref).normalized()
    for i in range(len(pts)):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if up is not None:
            b = (Vector(up) - t * Vector(up).dot(t)).normalized(); n = b.cross(t)
        else:
            n = (n - t * n.dot(t)).normalized(); b = t.cross(n)
        out.append((t, n, b))
    return out


class Tubes:
    """Swept members in one bmesh with a 'cuv' UV (u around, v along, in repeats of the surface scan)."""
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new('cuv')

    def sweep(self, pts, section, up=None, ends=('cap', 'cap'), uscale=(1 / CHAR_U, 1 / CHAR_V), seed=0.0, fr=None):
        """section(i, s, L) -> list of (side, up) offsets. ends: 'cap', 'burnt' (a tapered charcoal point) or None."""
        bm = self.bm
        fr = fr or frames(pts, up)
        ss = [0.0]
        for i in range(1, len(pts)): ss.append(ss[-1] + (pts[i] - pts[i - 1]).length)
        L = ss[-1]
        rings = []
        for i, p in enumerate(pts):
            t, n1, b1 = fr[i]
            rings.append([bm.verts.new(p + n1 * a + b1 * b) for a, b in section(i, ss[i], L)])
        nk = len(rings[0])
        per = []
        for r in rings:
            acc = [0.0]
            for k in range(nk): acc.append(acc[-1] + (r[(k + 1) % nk].co - r[k].co).length)
            per.append(acc)
        for i in range(len(rings) - 1):
            for k in range(nk):
                k2 = (k + 1) % nk
                f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]))
                f.smooth = True
                for l, (ii, kk) in zip(f.loops, ((i, k), (i, k + 1), (i + 1, k + 1), (i + 1, k))):
                    l[self.uv].uv = (seed * 0.37 + per[ii][kk] * uscale[0], seed * 0.61 + ss[ii] * uscale[1])
        for e, ring in ((0, rings[0]), (1, rings[-1])):
            if ends[e] is None: continue
            d = (pts[0] - pts[1]).normalized() if e == 0 else (pts[-1] - pts[-2]).normalized()
            burnt_cap(bm, self.uv, ring if e == 1 else list(reversed(ring)), d, ends[e] == 'burnt', seed + e, uscale)
        return rings


def burnt_cap(bm, uvl, ring, d, burnt, seed, uscale, length=None):
    """Close an open ring of verts (ordered so the cap faces d). burnt: a charcoal point: shrinking jagged rings and a
    tip pushed out along d, the way a member burnt through tapers to a split, checked point."""
    ctr = sum((v.co for v in ring), Vector()) / len(ring)
    rad = sum((v.co - ctr).length for v in ring) / len(ring)
    L = length if length is not None else rad * 2.2
    cur = ring
    rnd = random.Random(int(seed * 1000) + 7)
    steps = ((0.72, 0.18), (0.45, 0.42), (0.22, 0.7)) if burnt else ()
    base = [v.co.copy() for v in ring]

    def uvs(f):
        for l in f.loops:
            q = l.vert.co
            l[uvl].uv = ((q.x + q.y * 0.7) * uscale[0], (q.z + q.y * 0.3) * uscale[1])
    for sc, push in steps:
        nxt = []
        tilt = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * 0.25
        for j in range(len(cur)):
            q = base[j] - ctr
            jag = 1.0 + 0.5 * (rnd.random() - 0.5)
            p = ctr + q * sc * jag + d * L * push * (0.55 + 0.9 * rnd.random()) + tilt * rad * push
            nxt.append(bm.verts.new(p))
        for j in range(len(cur)):
            j2 = (j + 1) % len(cur)
            f = bm.faces.new((cur[j], cur[j2], nxt[j2], nxt[j])); f.smooth = True; uvs(f)
        cur = nxt
    try:
        f = bm.faces.new(cur)
    except ValueError:
        return
    f.normal_update()
    if f.normal.dot(d) < 0: f.normal_flip()
    res = bmesh.ops.poke(bm, faces=[f])
    for v in res['verts']: v.co += d * L * (0.25 + 0.3 * rnd.random()) * (1.0 if burnt else 0.03)
    for ff in res['faces']:
        ff.smooth = burnt; uvs(ff)


def rail_section(w, h, seed, erode=0.16, sides=12, top_burn=0.22, crack_every=(0.016, 0.04), char_loss=None):
    """A charred rail's cross-section: a rounded rectangle eaten unevenly by the fire (the side facing up, +b, most),
    with transverse checks: every few cm a notch round part of the girth, where the char cracked across the grain.
    char_loss(s, L) -> extra 0..1 shrink along the length (where the rail burnt thinnest)."""
    rnd = random.Random(int(seed * 1000) + 1)
    cracks = []
    s = rnd.uniform(0.0, crack_every[1])
    while s < 4.0:
        cracks.append((s, rnd.uniform(0, 2 * math.pi), rnd.uniform(1.2, 2 * math.pi), rnd.uniform(0.08, 0.2),
                       rnd.uniform(0.003, 0.0055)))
        s += rnd.uniform(*crack_every)

    def f(i, s, L):
        loss = char_loss(s, L) if char_loss else 0.0
        out = []
        for k in range(sides):
            a = 2 * math.pi * k / sides
            ca, sa = math.cos(a), math.sin(a)
            e = 5.0
            x = math.copysign(abs(ca) ** (2 / e), ca) * w / 2
            y = math.copysign(abs(sa) ** (2 / e), sa) * h / 2
            ero = 1 - erode * (0.5 + 0.5 * noise.noise(Vector((s * 9.0, ca * 1.3, sa * 1.3 + seed))))
            ero -= top_burn * max(0.0, sa) * (0.6 + 0.4 * noise.noise(Vector((s * 5.0, 3.1, seed))))
            ero -= 0.06 * abs(noise.noise(Vector((s * 37.0, ca * 2.5, sa * 2.5 + seed * 2))))
            for cs, a0, span, depth, width in cracks:
                ds = abs(s - cs)
                if ds > width: continue
                da = (a - a0) % (2 * math.pi)
                if da > span: continue
                ero -= depth * (1 - ds / width) * sm(0.0, 0.6, min(da, span - da))
            ero *= 1 - loss
            out.append((x * max(ero, 0.15), y * max(ero, 0.15)))
        return out
    return f


def wire_section(r, sides=6):
    ring = [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)]
    return lambda i, s, L: ring


def boundary_loops(edges):
    """Order boundary edges into closed vertex loops."""
    adj = {}
    for e in edges:
        a, b = e.verts; adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    loops, used = [], set()
    for start in adj:
        if start in used: continue
        loop = [start]; used.add(start); prev, cur = None, start
        while True:
            nxt = [v for v in adj[cur] if v is not prev and v not in used]
            if not nxt:
                break
            prev, cur = cur, nxt[0]; loop.append(cur); used.add(cur)
        if len(loop) > 2: loops.append(loop)
    return loops


def ash_h(x, y):
    """Height of the ash on the floor at x, y: a low heap where the seat burnt out above, thinning out round it."""
    r = math.sqrt((x / 0.36) ** 2 + ((y + 0.01) / 0.31) ** 2)
    h = 0.034 * (1 - sm(0.15, 1.15, r)) + 0.005 * (1 - sm(0.9, 1.9, r))
    h *= 0.75 + 0.5 * (0.5 + 0.5 * noise.noise(Vector((x * 6.0, y * 6.0, 0.3))))
    h += 0.004 * noise.noise(Vector((x * 22.0, y * 22.0, 1.7))) * (1 - sm(0.5, 1.6, r))
    return max(h, 0.0008)


# ----------------------------------------------------------------------------------------------- the scanned chair
def import_chair():
    """The scan split into its show-wood frame and its cloth (by the albedo under each face: lacquer vs grey cloth)."""
    bpy.ops.import_scene.gltf(filepath=CHAIR)
    ob = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
    ob.data.transform(ob.matrix_world); ob.matrix_world = Matrix.Identity(4)
    for o in list(bpy.context.scene.objects):
        if o is not ob: bpy.data.objects.remove(o)
    ob.data.uv_layers[0].name = 'src'
    img = np.asarray(Image.open(CC0 + 'ArmChair_01/2k/textures/Armchair_01_diff_2k.jpg').convert('L')).astype(np.float32) / 255
    H, W = img.shape
    samp = lambda u, v: img[int(np.clip(1 - v % 1, 0, .9999) * H), int(np.clip(u % 1, 0, .9999) * W)]
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    ul = bm.loops.layers.uv['src']
    bm.faces.ensure_lookup_table()
    fi = set()
    for f in bm.faces:
        us = [l[ul].uv for l in f.loops]; c = sum(us, Vector((0, 0))) / len(us)
        if np.median([samp(*c)] + [samp(*(c * 0.5 + u * 0.5)) for u in us]) > 0.45: fi.add(f.index)
    wood = bm.copy(); cloth = bm.copy(); bm.free()
    wood.faces.ensure_lookup_table(); cloth.faces.ensure_lookup_table()
    bmesh.ops.delete(wood, geom=[f for f in wood.faces if f.index in fi], context='FACES')
    bmesh.ops.delete(cloth, geom=[f for f in cloth.faces if f.index not in fi], context='FACES')
    # the dark piping on the arm pads reads as lacquer: small 'wood' islands up there are dropped
    seen = set(); drop = []
    for f in wood.faces:
        if f in seen: continue
        st = [f]; comp = []; seen.add(f)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        c = sum((g.calc_center_median() for g in comp), Vector()) / len(comp)
        if len(comp) < 6 or (len(comp) < 30 and 0.55 < c.z < 0.75): drop += comp
    bmesh.ops.delete(wood, geom=drop, context='FACES')
    bpy.data.objects.remove(ob)
    K.log('scan split: wood faces', len(wood.faces), 'cloth faces', len(cloth.faces))
    return wood, cloth


def measured_crest(wood):
    """Centre line of the show-wood arm rail + crest, measured off the scan in slices: right side (x > 0) from the
    arm front, up the crest to the middle."""
    P = [v.co.copy() for v in wood.verts]
    side = []
    for y in np.arange(-0.215, 0.05, 0.03):
        q = [p for p in P if p.x > 0.25 and abs(p.y - y) < 0.016 and 0.55 < p.z < 0.72]
        if len(q) > 3: side.append(sum(q, Vector()) / len(q))
    for z in np.arange(0.68, 0.95, 0.03):
        q = [p for p in P if p.x > 0.12 and abs(p.z - z) < 0.016 and p.y > 0.06]
        if len(q) > 3: side.append(sum(q, Vector()) / len(q))
    for x in np.arange(0.22, 0.0, -0.05):
        q = [p for p in P if abs(p.x - x) < 0.02 and p.z > 0.92 and p.y > 0.25]
        if len(q) > 3: side.append(sum(q, Vector()) / len(q))
    q = [p for p in P if abs(p.x) < 0.02 and p.z > 0.92 and p.y > 0.25]
    side.append(Vector((0.0, sum(p.y for p in q) / len(q), sum(p.z for p in q) / len(q))))
    return side


def hidden_rail_line(crest):
    """The tub rail the crest show-wood is fixed on: under and inside it."""
    out = []
    for p in crest:
        d = (Vector((0, 0.1, 0.2)) - p).normalized()
        out.append(p + d * 0.033)
    return out


def close_wood(wood_ob):
    """The scan's show-wood is an open skin where the cloth met it: give it its thickness (solidify inwards)."""
    md = wood_ob.modifiers.new('solid', 'SOLIDIFY')
    md.thickness = 0.011; md.offset = -1.0; md.use_rim = True; md.use_even_offset = False; md.use_quality_normals = True
    K.apply_all([wood_ob])
    me = wood_ob.data
    cuv = me.uv_layers.new(name='cuv')
    for d, sd in zip(cuv.data, me.uv_layers['src'].data):
        d.uv = (sd.uv.x * SRC_M / CHAR_U, sd.uv.y * SRC_M / CHAR_V)
    at = me.attributes.new('scan', 'FLOAT', 'POINT'); at.data.foreach_set('value', [1.0] * len(me.vertices))


def cut_member(bm, uvl, region, co, no, burnt_piece=True, burnt_rest=True, seed=0):
    """Cut the faces of region by a plane (normal no points into the piece side), cap both cut ends; return the
    faces on the +no side."""
    co, no = Vector(co), Vector(no).normalized()
    faces = [f for f in bm.faces if region(f.calc_center_median())]
    verts = list({v for f in faces for v in f.verts}); edges = list({e for f in faces for e in f.edges})
    res = bmesh.ops.bisect_plane(bm, geom=verts + edges + faces, plane_co=co, plane_no=no, dist=1e-6)
    ce = [e for e in res['geom_cut'] if isinstance(e, bmesh.types.BMEdge)]
    bmesh.ops.split_edges(bm, edges=ce)
    bnd = [e for e in bm.edges if e.is_boundary and all(abs((v.co - co).dot(no)) < 1e-4 for v in e.verts)
           and region(sum((v.co for v in e.verts), Vector()) / 2)]
    loops = boundary_loops(bnd)
    for loop in loops:
        c = sum((v.co for v in loop), Vector()) / len(loop)
        # which side this loop's faces are on
        f = loop[0].link_faces[0]
        side = 1 if (f.calc_center_median() - co).dot(no) > 0 else -1
        d = -no * side
        # order the loop so the cap faces d (out of the member)
        a, b, cc = loop[0].co, loop[len(loop) // 3].co, loop[2 * len(loop) // 3].co
        if (b - a).cross(cc - a).dot(d) < 0: loop = list(reversed(loop))
        big = max(loops, key=lambda l: sum((v.co - c).length for v in l)) is loop or len(loops) < 3
        burnt = (burnt_piece if side > 0 else burnt_rest) and big
        burnt_cap(bm, uvl, loop, d, burnt, seed + len(loop) * 0.01 + side, (1 / CHAR_U, 1 / CHAR_V),
                  length=random.uniform(0.02, 0.04))
    piece = [f for f in bm.faces if region(f.calc_center_median()) and (f.calc_center_median() - co).dot(no) > 0]
    K.log('cut: loops', len(loops), 'piece faces', len(piece))
    return piece


# ----------------------------------------------------------------------------------------------- hidden frame
def hidden_frame(crest, rail):
    """Seat rails, back stiles, the lower back rail and the tub rail under the crest, charred and checked.
    Returns (rails bmesh-object, the right arm rail object that falls with the arm, attach points for springs)."""
    T = Tubes(); TA = Tubes()
    # tub rail under the crest: left side whole, over the top, right side to the break; the right arm part separate
    left = [Vector((-p.x, p.y, p.z)) for p in rail]
    right_rev = list(reversed(rail))            # from the middle down the right side to the arm front
    brk = next(i for i, p in enumerate(rail) if p.y > 0.11)           # rail index where the right arm burnt through
    seg_left = catmull(left + right_rev[1:len(rail) - brk], 0.006)
    T.sweep(seg_left, rail_section(0.022, 0.027, 1.0, char_loss=lambda s, L: 0.25 * sm(L - 0.08, L, s)),
            ends=('cap', 'burnt'), seed=1)
    seg_arm = catmull(rail[:brk - 1], 0.006)
    TA.sweep(seg_arm, rail_section(0.022, 0.026, 2.0, char_loss=lambda s, L: 0.3 * sm(L - 0.06, L, s)),
             ends=('cap', 'burnt'), seed=2)
    # back stiles, rising from the back legs and leaning back to the crest
    for sx in (-1, 1):
        top = min(rail, key=lambda p: abs(p.z - 0.86))
        pts = [Vector((0.287 * sx, 0.305, 0.24)), Vector((0.297 * sx, 0.338, 0.40)), Vector((0.307 * sx, 0.36, 0.58)),
               Vector((0.31 * sx, 0.36, 0.74)), Vector((top.x * sx * 0.97, top.y + 0.01, top.z - 0.01))]
        loss = (lambda s, L: 0.35 * sm(0.3, 0.5, s / L) * (1 - sm(0.5, 0.7, s / L))) if sx > 0 else None
        line = catmull(pts, 0.006)
        if sx < 0:
            # the left stile burnt through low down, by the burning seat: a stub on the leg, the rest hangs from the crest
            lo = [p for p in line if p.z < 0.315]; hi = [p for p in line if p.z > 0.385]
            T.sweep(lo, rail_section(0.03, 0.034, 3.5, char_loss=lambda s, L: 0.3 * sm(0.0, L, s)), ends=('cap', 'burnt'), seed=3.5)
            T.sweep(hi, rail_section(0.03, 0.034, 2.0, char_loss=lambda s, L: 0.35 * (1 - sm(0.0, 0.12, s))), ends=('burnt', 'cap'), seed=2.5)
        else:
            T.sweep(line, rail_section(0.03, 0.034, 3.0 + sx, char_loss=loss), seed=3 + sx)
    # seat rails: front and both sides (inside the scan's show-wood band), the back one burnt through
    zr = 0.228
    front = [Vector((-0.345, -0.292, zr)), Vector((-0.17, -0.305, zr)), Vector((0.0, -0.31, zr)),
             Vector((0.17, -0.305, zr)), Vector((0.345, -0.292, zr))]
    T.sweep(catmull(front, 0.006), rail_section(0.024, 0.06, 5.0, top_burn=0.3), up=(0, 0, 1), seed=5)
    for sx in (-1, 1):
        side = [Vector((0.352 * sx, -0.27, zr)), Vector((0.368 * sx, -0.1, zr)), Vector((0.36 * sx, 0.08, zr)),
                Vector((0.33 * sx, 0.22, zr)), Vector((0.295 * sx, 0.285, zr))]
        T.sweep(catmull(side, 0.006), rail_section(0.024, 0.058, 6.0 + sx, top_burn=0.3), up=(0, 0, 1), seed=6 + sx)
    # back seat rail: the left half hangs on as a burnt stub, the right half tore from the stub and dropped,
    # its free end on the floor
    zb = 0.235
    stub = [Vector((-0.27, 0.30, zb)), Vector((-0.15, 0.307, zb - 0.004)), Vector((-0.02, 0.305, zb - 0.014))]
    T.sweep(catmull(stub, 0.006), rail_section(0.024, 0.055, 8.0, top_burn=0.35,
                                               char_loss=lambda s, L: 0.45 * sm(L * 0.5, L, s)),
            up=(0, 0, 1), ends=('cap', 'burnt'), seed=8)
    fallen_end = Vector((0.035, 0.258, ash_h(0.035, 0.258) + 0.006))
    drop = [Vector((0.27, 0.30, zb)), (Vector((0.27, 0.30, zb)) * 0.55 + fallen_end * 0.45) + Vector((0, 0.004, -0.012)),
            fallen_end]
    T.sweep(catmull(drop, 0.006), rail_section(0.022, 0.05, 9.0, top_burn=0.4,
                                               char_loss=lambda s, L: 0.4 * sm(L * 0.55, L, s)),
            ends=('cap', 'burnt'), seed=9)
    # lower back rail across the back, behind the back springs
    zl = 0.425
    low = [Vector((-0.30, 0.352, zl)), Vector((-0.16, 0.383, zl)), Vector((0.0, 0.392, zl + 0.003)),
           Vector((0.16, 0.383, zl)), Vector((0.30, 0.352, zl))]
    T.sweep(catmull(low, 0.006), rail_section(0.024, 0.045, 10.0, top_burn=0.3), up=(0, 0, 1), seed=10)
    # charcoal: pieces of the burnt-out middle of the back rail and of the tub rail, in the ash
    chunks = [(-0.06, 0.24, 28, 0.06), (0.13, 0.12, -40, 0.045), (-0.17, -0.05, 75, 0.035), (0.21, -0.2, 10, 0.05),
              (-0.33, 0.42, 60, 0.04), (0.42, 0.18, -15, 0.03), (-0.02, -0.43, 100, 0.028), (0.06, 0.05, 140, 0.022)]
    for k, (x, y, rz, ln) in enumerate(chunks):
        a = math.radians(rz); d = Vector((math.cos(a), math.sin(a), random.uniform(-0.1, 0.1)))
        w = random.uniform(0.016, 0.026); h = w * random.uniform(0.6, 0.9)
        c = Vector((x, y, ash_h(x, y) + h * 0.3))
        pts = catmull([c - d * ln / 2, c + d * ln / 2 + Vector((0, 0, random.uniform(-0.004, 0.004)))], 0.005)
        T.sweep(pts, rail_section(w, h, 20.0 + k, erode=0.3, top_burn=0.15), up=(0, 0, 1),
                ends=('burnt', 'burnt'), seed=20 + k)
    rails = new_obj('rails', T.bm)
    armrail = new_obj('armrail', TA.bm)
    return rails, armrail, low, stub, front


# ----------------------------------------------------------------------------------------------- springs
def coil(S, base, top, re=0.045, rm=0.027, turns=5.5, seed=0, wr=0.0019):
    """A double-cone seat coil (annealed by the fire: uneven turns) from its base centre to its top centre."""
    rnd = random.Random(seed)
    axis = top - base; H = axis.length; az = axis.normalized()
    ax = az.cross(Vector((0.3, 0.7, 0.1)).normalized()).normalized(); ay = az.cross(ax)
    n = int(turns * 34)
    jit = [1 + rnd.uniform(-0.09, 0.09) for _ in range(int(turns) + 3)]
    ph = rnd.uniform(0, 2 * math.pi)
    t0 = 0.75 / turns
    pts = []
    for i in range(n + 1):
        t = i / n
        z = sm(t0, 1 - t0, t) * 0.85 + 0.15 * min(1, max(0, (t - t0) / (1 - 2 * t0)))
        z = min(1.0, max(0.0, z))
        r = rm + (re - rm) * abs(2 * z - 1) ** 1.5
        k = t * turns; j = int(k); r *= jit[j] + (jit[j + 1] - jit[j]) * (k - j)
        a = ph + 2 * math.pi * turns * t
        # a lean of the soft upper turns
        bend = 0.25 * H * z * z
        pts.append(base + ax * (r * math.cos(a) + bend * 0.15) + ay * (r * math.sin(a)) + az * (z * H))
    S.sweep(pts, wire_section(wr), ends=('cap', 'cap'), uscale=(4.0, 6.0), seed=seed)
    return pts


def sinuous(S, bot, top, sag, x_axis=Vector((1, 0, 0)), W=0.056, rb=0.0085, seed=0, broken=False, hang=None, stretch=1.0):
    """A sinuous (no-sag) spring: round wire bent in a flat zigzag of U-bends, from bot to top, its belly sagging
    by sag (a vector). hang: a list of centre-line points instead (a torn-loose spring hanging from its top)."""
    rnd = random.Random(seed)
    if hang:
        cl = catmull(hang, 0.004)
    else:
        mid = (bot + top) / 2 + sag
        cl = catmull([bot, bot * 0.7 + mid * 0.3 + sag * 0.35, mid, top * 0.7 + mid * 0.3 + sag * 0.35, top], 0.004)
    ss = [0.0]
    for i in range(1, len(cl)): ss.append(ss[-1] + (cl[i] - cl[i - 1]).length)
    L = ss[-1]

    def at(s):
        s = min(max(s, 0), L - 1e-6)
        i = max(0, min(len(ss) - 2, int(np.searchsorted(ss, s)) - 1))
        while ss[i + 1] < s: i += 1
        f = (s - ss[i]) / max(ss[i + 1] - ss[i], 1e-9)
        p = cl[i].lerp(cl[i + 1], f)
        t = (cl[i + 1] - cl[i]).normalized()
        side = (x_axis - t * x_axis.dot(t)).normalized()
        return p, t, side, t.cross(side)
    pitch = 2.08 * rb
    pts2 = []                      # (lateral, along, out of plane)
    k = 0; sk = rb
    while sk < L - rb:
        sg = 1 if k % 2 == 0 else -1
        st = math.sin(math.pi * min(1, sk / L)) ** 2          # the annealed wire pulled out longest in the belly
        cx = sg * (W / 2 - rb) * (1 - 0.3 * st * stretch) * (1 + rnd.uniform(-0.08, 0.08))
        for j in range(13):
            a = -math.pi / 2 + math.pi * j / 12
            pts2.append((cx + sg * rb * math.cos(a), sk + rb * math.sin(a),
                         0.003 * math.sin(k * 0.9 + seed) + 0.004 * st * rnd.uniform(-1, 1) * stretch))
        sk += pitch * (1 + 0.28 * st * stretch) * rnd.uniform(0.96, 1.05); k += 1
    # the U-bends alternate sides; consecutive bends are joined by the straight bars between their ends
    pts = []
    for (a, s, o) in pts2:
        p, t, side, nrm = at(s)
        pts.append(p + side * a + nrm * o)
    if broken:
        pts = pts[: int(len(pts) * 0.985)]
    S.sweep(pts, wire_section(0.0018), ends=('cap', 'cap'), uscale=(4.0, 6.0), seed=seed)
    return cl


def clip(S, p, d, seed):
    """A sheet-steel spring clip nailed to a rail, as a short flat strip."""
    side = Vector((1, 0, 0))
    pts = [p - d * 0.012, p + d * 0.012]
    S.sweep(pts, lambda i, s, L: [(-0.009, -0.002), (0.009, -0.002), (0.009, 0.002), (-0.009, 0.002)],
            up=d.cross(side).normalized() if abs(d.dot(side)) < 0.9 else None, uscale=(4.0, 6.0), seed=seed)


def springs(rail, low):
    """Seat coils fallen into the ash with their edge wire; three sinuous springs across the back."""
    S = Tubes()
    # perimeter coils hold up the edge wire; the front ones lean on the front rail, the back ones are squashed
    tops = {}
    plan = [  # name, base (x, y), top (x, y, z) or None (free), fallen
        ('fl', (-0.2, -0.135), (-0.24, -0.268, 0.262)), ('fc', (0.025, -0.175), (-0.01, -0.276, 0.25)),
        ('fr', (0.19, -0.125), (0.235, -0.27, 0.258)),
        ('ml', (-0.25, 0.03), (-0.245, -0.012, 0.215)), ('mr', (0.22, -0.01), (0.262, 0.03, 0.18)),
        ('bl', (-0.185, 0.185), (-0.222, 0.172, 0.15)), ('bc', (0.04, 0.19), (0.0, 0.205, 0.128)),
        ('mc', (-0.03, 0.03), (0.06, 0.06, 0.135))]
    for k, (nm, b, t) in enumerate(plan):
        base = Vector((b[0], b[1], ash_h(*b) - 0.004))
        top = Vector(t)
        pts = coil(S, base, top, re=random.uniform(0.042, 0.048), rm=random.uniform(0.024, 0.03),
                   turns=random.choice((5.0, 5.5, 6.0)), seed=100 + k)
        tops[nm] = top
    # the back right coil fell on its side when the rail under it went
    base = Vector((0.24, 0.2, 0.0)); top = base + Vector((-0.05, 0.13, 0.0))
    lie = coil(S, base + Vector((0, 0, 0.046 + ash_h(0.24, 0.2) - 0.006)), top + Vector((0, 0, 0.05 + ash_h(0.2, 0.32) - 0.006)),
               re=0.045, rm=0.027, turns=5.5, seed=120)
    tops['br'] = Vector((0.21, 0.22, 0.095))
    # one rolled out through the gap where the back rail burnt through, and lies behind the chair
    b0 = Vector((-0.06, 0.43, 0.0)); b1 = b0 + Vector((0.12, 0.07, 0.0))
    coil(S, b0 + Vector((0, 0, 0.045 + ash_h(b0.x, b0.y) - 0.004)), b1 + Vector((0, 0, 0.043 + ash_h(b1.x, b1.y) - 0.004)),
         re=0.044, rm=0.026, turns=5.0, seed=121)
    # edge wire through the perimeter tops (outer side of each top turn)
    ring = ['fl', 'fc', 'fr', 'mr', 'br', 'bc', 'bl', 'ml']
    wp = []
    for nm in ring:
        p = tops[nm].copy(); o = Vector((p.x, p.y + 0.04, 0)).normalized() * 0.042
        wp.append(p + o + Vector((0, 0, 0.002)))
    wire = catmull(wp, 0.005, closed=True)
    # let it sag between its supports
    for i, p in enumerate(wire):
        dmin = min((p - q).length for q in wp)
        p.z -= 0.035 * sm(0.0, 0.12, dmin)
    S.sweep(wire, wire_section(0.0024), ends=(None, None), uscale=(4.0, 6.0), seed=130)
    # back: three sinuous springs from the lower back rail to the tub rail under the crest; the right one tore loose
    for k, x in enumerate((-0.13, 0.0, 0.135)):
        q = min(rail, key=lambda p: abs(abs(p.x) - abs(x)) + 10 * (p.z < 0.85))
        top = Vector((x, q.y - 0.02, q.z - 0.012))
        bot = Vector((x, 0.365 - 0.0006 * x, 0.452))
        if k < 2:
            # the heat took the temper out of the wire: the middle one sags further and has twisted on its clips
            xa = Vector((1, 0.0, 0.0)) if k == 0 else Vector((1, 0.45, 0.1)).normalized()
            sinuous(S, bot, top, Vector((0.02 - 0.05 * k, -0.11 - 0.05 * k, -0.05 - 0.03 * k)), x_axis=xa, seed=200 + k, stretch=0.8 + 0.5 * k)
            clip(S, bot + Vector((0, 0.004, -0.004)), (top - bot).normalized(), 210 + k)
        else:
            hang = [top, top + Vector((0.004, -0.05, -0.12)), top + Vector((0.02, -0.12, -0.3)),
                    top + Vector((0.04, -0.17, -0.45)), top + Vector((0.07, -0.2, -0.56)), top + Vector((0.11, -0.19, -0.61))]
            sinuous(S, None, None, None, seed=202, broken=True, hang=hang)
        clip(S, top + Vector((0, 0.006, 0.004)), (top - bot).normalized(), 220 + k)
    return new_obj('springs', S.bm)


# ----------------------------------------------------------------------------------------------- the right arm falls
def break_arm(wood_ob, armrail, crest):
    """The right arm post burnt through above the seat rail and the arm rail where it climbs to the crest: cut the
    show-wood there, cap the ends as charcoal points and return the freed piece (with its hidden rail) as an object."""
    bm = bmesh.new(); bm.from_mesh(wood_ob.data)
    uvl = bm.loops.layers.uv['cuv']
    PP, PN = Vector((0.37, -0.24, 0.395)), Vector((0.12, 0.05, 1.0)).normalized()
    cut_member(bm, uvl, lambda c: c.x > 0.25 and c.y < -0.1 and 0.3 < c.z < 0.5, PP, PN, seed=31)
    i = next(i for i, p in enumerate(crest) if p.y > 0.1)
    AP = crest[i - 1].lerp(crest[i], 0.5)
    AN = (crest[i - 2] - crest[i + 1]).normalized()
    cut_member(bm, uvl, lambda c: c.x > 0.22 and -0.05 < c.y < 0.25 and 0.55 < c.z < 0.85, AP, AN, seed=32)
    inpiece = lambda c: c.x > 0.22 and c.z > 0.3 and (c - PP).dot(PN) > 0 and (c - AP).dot(AN) > 0 and c.y < AP.y + 0.05
    # connected faces of the piece only (the cut separated it)
    seed_faces = [f for f in bm.faces if inpiece(f.calc_center_median())]
    piece = set(); st = list(seed_faces)
    piece.update(st)
    while st:
        g = st.pop()
        for e in g.edges:
            for h in e.link_faces:
                if h not in piece and inpiece(h.calc_center_median()): piece.add(h); st.append(h)
    pb = bm.copy(); pb.faces.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    idx = {f.index for f in piece}
    bmesh.ops.delete(pb, geom=[f for f in pb.faces if f.index not in idx], context='FACES')
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index in idx], context='FACES')
    bm.to_mesh(wood_ob.data); bm.free()
    arm = new_obj('arm', pb)
    K.log('arm piece faces', len(arm.data.polygons))
    return arm


def drop_arm(arm, armrail, passive):
    """Rigid-body drop of the freed arm (with its hidden rail) onto the floor beside the chair."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, armrail): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    match_layers([arm, armrail])
    bpy.ops.object.join()
    bpy.ops.object.origin_set(type='ORIGIN_CENTER_OF_MASS', center='MEDIAN')
    sc = bpy.context.scene
    bpy.ops.rigidbody.world_add()
    rw = sc.rigidbody_world
    rw.point_cache.frame_start = 1; rw.point_cache.frame_end = 160
    rw.substeps_per_frame = 20; rw.solver_iterations = 30
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0)); floor = bpy.context.active_object
    for o in passive + [floor]:
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.rigidbody.object_add(); o.rigid_body.type = 'PASSIVE'
        o.rigid_body.collision_shape = 'MESH' if o is not floor else 'BOX'
        o.rigid_body.friction = 0.9; o.rigid_body.collision_margin = 0.001
    bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.rigidbody.object_add(); rb = arm.rigid_body
    rb.type = 'ACTIVE'; rb.collision_shape = 'CONVEX_HULL'; rb.mass = 1.2; rb.friction = 0.95; rb.restitution = 0.0
    rb.linear_damping = 0.6; rb.angular_damping = 0.8; rb.collision_margin = 0.001
    # it tipped outwards as it went
    arm.location += Vector((0.035, -0.01, 0.0))
    arm.rotation_euler = (math.radians(-6), math.radians(24), math.radians(-5))
    for f in range(1, 161): sc.frame_set(f)
    bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.visual_transform_apply()
    mw = arm.matrix_world.copy()
    for o in passive + [arm, floor]:
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.rigidbody.object_remove()
    bpy.ops.rigidbody.world_remove()
    bpy.data.objects.remove(floor)
    sc.frame_set(1)
    arm.data.transform(mw); arm.matrix_world = Matrix.Identity(4)
    # it rolled further than it would have on a floor of ash and debris: slide it back towards the chair's right
    # front leg on the floor until it would touch the chair
    bvh = BVHTree.FromObject(passive[0], bpy.context.evaluated_depsgraph_get())
    bvh2 = BVHTree.FromObject(passive[1], bpy.context.evaluated_depsgraph_get())
    c = sum((v.co for v in arm.data.vertices), Vector()) / len(arm.data.vertices)
    goal = Vector((0.5, -0.16, c.z)); step = (goal - c); n = int(step.length / 0.005) + 1; step /= n
    moved = Vector()
    for k in range(n):
        arm.data.transform(Matrix.Translation(step)); arm.data.update()
        ab = BVHTree.FromObject(arm, bpy.context.evaluated_depsgraph_get())
        if ab.overlap(bvh) or ab.overlap(bvh2):
            arm.data.transform(Matrix.Translation(-step * 3)); break
        moved += step
    zs = [v.co.z for v in arm.data.vertices]
    K.log('arm dropped: z range', round(min(zs), 3), round(max(zs), 3), 'slid', tuple(round(a, 3) for a in moved))
    # let it settle a few mm into the ash it lies on
    for v in arm.data.vertices: v.co.z -= 0.004
    return arm


def match_layers(obs):
    """Give every object the same UV layers (src, cuv) in the same order, so joins keep them."""
    for o in obs:
        me = o.data
        for nm in ('src', 'cuv'):
            if nm not in me.uv_layers: me.uv_layers.new(name=nm)
        if me.uv_layers[0].name != 'src':
            # rebuild order: copy into fresh layers
            data = {l.name: [d.uv.copy() for d in l.data] for l in me.uv_layers}
            for l in list(me.uv_layers): me.uv_layers.remove(l)
            for nm in ('src', 'cuv'):
                l = me.uv_layers.new(name=nm)
                for d, uv in zip(l.data, data.get(nm, [])): d.uv = uv


# ----------------------------------------------------------------------------------------------- cloth remnants
def remnants(cloth_ob, colliders):
    """What is left of the cloth: low on the outside panels and the front of the seat, where it was tacked to the
    seat rail, and over the left arm. The padding under it burnt out, so a cloth simulation lets it slump from its tack
    lines onto the charred frame. Stores 'edge' (distance to the burnt edge, metres) for the bake."""
    bm = bmesh.new(); bm.from_mesh(cloth_ob.data)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=2, use_grid_fill=True)
    bm.faces.ensure_lookup_table(); bm.normal_update()
    keep = set()
    for f in bm.faces:
        c = f.calc_center_median(); n = f.normal
        Ab = n.y > 0.45 and c.y > 0.28 and c.z < 0.47 + 0.08 * nz(c, 8, 1) and c.x < 0.24 + 0.1 * nz(c, 5, 9)
        Al = n.x < -0.45 and c.x < -0.3 and c.z < 0.43 + 0.08 * nz(c, 7, 2) and c.y > -0.22
        B = n.y < -0.4 and c.y < -0.24 and c.z < 0.44 + 0.05 * nz(c, 11, 2) and c.x < 0.16 + 0.08 * nz(c, 4, 8)
        C = c.x < -0.27 and 0.57 < c.z < 0.76 and -0.24 < c.y < 0.08 and nz(c, 9, 3) > -0.2 and c.y + 0.25 * nz(c, 6, 4) < 0.02
        band = c.z < 0.3 and nz(c, 10, 6) > 0.05
        hole = nz(c, 13, 5) < -0.38
        if (Ab or Al or B or C or band) and not hole: keep.add(f)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    # drop crumbs
    seen = set()
    for f in list(bm.faces):
        if f in seen or not f.is_valid: continue
        st = [f]; comp = []; seen.add(f)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        if len(comp) < 40: bmesh.ops.delete(bm, geom=comp, context='FACES')
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for f in bm.faces: f.smooth = True
    bm.to_mesh(cloth_ob.data); bm.free()
    ob = cloth_ob; ob.name = 'cloth'
    deps = bpy.context.evaluated_depsgraph_get()
    trees = [BVHTree.FromObject(o, deps) for o in colliders[:2]]
    pins = set()
    for v in ob.data.vertices:
        d = min((t.find_nearest(v.co)[3] or 9) for t in trees)
        if d < 0.008 and (v.co.z < 0.285 or v.co.z > 0.58): pins.add(v.index)
    # pieces with no tack line fell off with the rest: drop them (nothing hangs in the air)
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.verts.ensure_lookup_table()
    seen = set(); drop = []
    for v in bm.verts:
        if v in seen: continue
        st = [v]; comp = []; seen.add(v)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.link_edges:
                w = e.other_vert(g)
                if w not in seen: seen.add(w); st.append(w)
        if sum(1 for g in comp if g.index in pins) < 4: drop += comp
    bmesh.ops.delete(bm, geom=drop, context='VERTS')
    bm.to_mesh(ob.data); bm.free()
    vg = ob.vertex_groups.new(name='pin')
    pins = []
    for v in ob.data.vertices:
        d = min((t.find_nearest(v.co)[3] or 9) for t in trees)
        if d < 0.008 and (v.co.z < 0.285 or v.co.z > 0.58): pins.append(v.index)
    vg.add(pins, 1.0, 'REPLACE')
    K.log('cloth remnant verts', len(ob.data.vertices), 'pinned', len(pins))
    bpy.ops.mesh.primitive_plane_add(size=4, location=(0, 0, 0.006)); floor = bpy.context.active_object
    cols = colliders + [floor]
    for o in cols:
        m = o.modifiers.new('col', 'COLLISION')
        o.collision.thickness_outer = 0.003; o.collision.cloth_friction = 8
    md = ob.modifiers.new('cloth', 'CLOTH'); cs = md.settings
    cs.quality = 8; cs.mass = 0.25; cs.tension_stiffness = 25; cs.compression_stiffness = 25
    cs.shear_stiffness = 12; cs.bending_stiffness = 3.0; cs.air_damping = 3.0
    cs.vertex_group_mass = 'pin'; cs.pin_stiffness = 1.0
    md.collision_settings.distance_min = 0.0025; md.collision_settings.use_self_collision = False
    sc = bpy.context.scene
    md.point_cache.frame_start = 1; md.point_cache.frame_end = 70
    for f in range(1, 71): sc.frame_set(f)
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier='cloth')
    sc.frame_set(1)
    for o in cols:
        for m in [m for m in o.modifiers if m.type == 'COLLISION']: o.modifiers.remove(m)
    bpy.data.objects.remove(floor)
    # distance to the burnt edge, along the cloth
    me = ob.data
    nb = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices; L = (me.vertices[a].co - me.vertices[b].co).length
        nb[a].append((b, L)); nb[b].append((a, L))
    bm = bmesh.new(); bm.from_mesh(me)
    bnd = [v.index for v in bm.verts if v.is_boundary]; bm.free()
    import heapq
    dist = [9.0] * len(me.vertices); hq = []
    for i in bnd: dist[i] = 0.0; hq.append((0.0, i))
    heapq.heapify(hq)
    while hq:
        d, i = heapq.heappop(hq)
        if d > dist[i]: continue
        for j, L in nb[i]:
            if d + L < dist[j]: dist[j] = d + L; heapq.heappush(hq, (d + L, j))
    at = me.attributes.new('edge', 'FLOAT', 'POINT')
    at.data.foreach_set('value', dist)
    # the burnt edge shrank and curled: lift the last cm along the normal a little
    me.calc_normals_split() if hasattr(me, 'calc_normals_split') else None
    for v, d in zip(me.vertices, dist):
        if d < 0.012: v.co += v.normal * 0.003 * (1 - d / 0.012) * (0.5 + 0.5 * nz(v.co, 60, 7))
    K.log('cloth simulated; edge dist max', round(max(dist), 3))
    return ob


# ----------------------------------------------------------------------------------------------- ash
def ash_floor():
    """The ash and char that fell through, as a low heap under the seat thinning out round the chair."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('bake')
    x0, x1, y0, y1, st = -0.78, 0.78, -0.72, 0.74, 0.02
    nx, ny = int((x1 - x0) / st) + 1, int((y1 - y0) / st) + 1
    disp = np.asarray(Image.open(CC0 + 'burned_ground_01/2k/burned_ground_01_disp_2k.jpg').convert('L')).astype(np.float32) / 255
    D = disp.shape[0]

    def relief(x, y):
        u, v = (x * 1.4) % 1.0, (y * 1.4) % 1.0
        return disp[int((1 - v) * (D - 1)), int(u * (D - 1))] - 0.5
    V = []
    for i in range(nx):
        col = []
        for j in range(ny):
            x, y = x0 + i * st, y0 + j * st
            h = ash_h(x, y)
            col.append(bm.verts.new((x, y, max(0.0008, h + 0.025 * relief(x, y) * min(1.0, h / 0.012)))))
        V.append(col)
    for i in range(nx - 1):
        for j in range(ny - 1):
            f = bm.faces.new((V[i][j], V[i + 1][j], V[i + 1][j + 1], V[i][j + 1])); f.smooth = True
            for l in f.loops:
                q = l.vert.co; l[uvl].uv = ((q.x - x0) / (x1 - x0), (q.y - y0) / (y1 - y0))
    return new_obj('ash', bm)


# ----------------------------------------------------------------------------------------------- scan textures
def load(p, size=None, mode='RGB'):
    im = Image.open(CC0 + p).convert(mode)
    if size: im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0


def to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def to_srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)
def smn(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
def lum(c): return c[..., 0] * 0.2126 + c[..., 1] * 0.7152 + c[..., 2] * 0.0722
def norm01(a, lo=2, hi=98): a0, a1 = np.percentile(a, lo), np.percentile(a, hi); return np.clip((a - a0) / (a1 - a0 + 1e-6), 0, 1)


def fblur(a, r):
    """Gaussian blur that wraps (keeps a tileable scan tileable)."""
    fy = np.fft.fftfreq(a.shape[0])[:, None]; fx = np.fft.fftfreq(a.shape[1])[None, :]
    return np.real(np.fft.ifft2(np.fft.fft2(a) * np.exp(-2 * (np.pi * r) ** 2 * (fx * fx + fy * fy)))).astype(np.float32)


def save_img(name, arr, q=90):
    arr = np.clip(arr * 255 + 0.5, 0, 255).astype(np.uint8)
    im = Image.fromarray(arr)
    if name.endswith('.png'): im.save(os.path.join(TEXD, name), optimize=True)
    else: im.save(os.path.join(TEXD, name), quality=q)
    return os.path.join(TEXD, name)


def scan_textures():
    """Tileable surfaces made from the scans (masks only from noise-free scan channels)."""
    n = 1024
    # char: the crack network of mud_cracked_dry_03 (its height and AO) scaled down to the 8-20 mm alligator checks
    # of charred wood: deep black fissures between glassy charcoal plates. The plates' tone varies with pine_bark's
    # relief (burnt to different depths) and burned_ground_01's crumb (its bright dry needles masked out by colour);
    # the crowns of the plates carry a cool silvery sheen (the engine has no specular, so the gloss goes in the albedo)
    md = norm01(load('mud_cracked_dry_03/2k/mud_cracked_dry_03_disp_2k.jpg', n, 'L'))
    mao = norm01(load('mud_cracked_dry_03/2k/mud_cracked_dry_03_ao_2k.jpg', n, 'L'))
    loc = md - fblur(md, 6)
    crack = np.clip(smn(-0.02, -0.12, loc) * 0.7 + smn(0.55, 0.2, mao) * 0.6, 0, 1)
    crack = np.maximum(crack, np.clip(fblur(crack, 2.0) * 1.9 - 0.3, 0, 1))           # fissures opened wider
    bg = to_lin(load('burned_ground_01/2k/burned_ground_01_diff_2k.jpg', n))
    bl = lum(bg); sat = bg.max(-1) - bg.min(-1)
    crumb = np.clip(bl / np.median(bl), 0.55, 1.5); crumb = fblur(np.where(sat > 0.05, 1.0, crumb), 1.2)
    pb = np.roll(norm01(load('pine_bark/2k/pine_bark_disp_2k.jpg', n, 'L')), (311, 517), (0, 1))
    plate = (0.009 + 0.014 * pb ** 1.2) * crumb * (0.75 + 0.25 * md)
    crown = smn(0.0, 0.08, loc) * (1 - crack)
    v = plate * (1 - crack) + 0.0015 * crack
    sheen = crown * (0.006 + 0.012 * pb)
    save_img('char_scan.jpg', to_srgb(np.stack([v * 1.0 + sheen, v * 0.98 + sheen, v * 0.96 + sheen * 1.04], -1)))
    save_img('char_scan_n.jpg', load('mud_cracked_dry_03/2k/mud_cracked_dry_03_nor_gl_2k.jpg', n))
    save_img('char_scan_h.jpg', np.clip((0.45 + 0.55 * smn(0.1, 0.7, md)) * (1 - 0.92 * crack), 0, 1))
    from PIL import ImageFilter
    # burned_ground_01's dry needles: bright and orange against the black crumb; filled with the crumb round them
    orange = (bg[..., 0] - bg[..., 2]) / (bl + 1e-4)
    nd = (bl > np.percentile(bl, 65)) & (orange > 0.8)
    needles = np.asarray(Image.fromarray((nd * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(5))).astype(np.float32) / 255
    blur = np.asarray(Image.fromarray((to_srgb(bg) * 255).astype(np.uint8)).filter(ImageFilter.MedianFilter(15))).astype(np.float32) / 255
    crumbg = np.where((needles > 0.5)[..., None], to_lin(blur), bg)
    g = lum(crumbg); g = (g / np.median(g)) ** 1.3 * 0.028
    crumbg = crumbg / (lum(crumbg)[..., None] + 1e-5) * g[..., None]
    # burned_ground_01 as soot-black char crumb
    save_img('burnt_ground.jpg', to_srgb(g[..., None] * 0.7 + crumbg * 0.3))
    # ash: sand_01's powder body greyed to wood ash, flecked black where that crumb is darkest
    sd = to_lin(load('sand_01/2k/sand_01_diff_2k.jpg', n)); sl = norm01(lum(sd))
    a = 0.12 + 0.15 * sl
    ash = np.stack([a * 1.03, a, a * 0.95], -1)
    fleck = smn(0.1, 0.02, norm01(g))[..., None]
    ash = ash * (1 - 0.8 * fleck) + 0.016 * fleck
    save_img('ash_scan.jpg', to_srgb(ash))
    save_img('ash_scan_n.jpg', load('sand_01/2k/sand_01_nor_gl_2k.jpg', n))
    save_img('burnt_ground_n.jpg', load('burned_ground_01/2k/burned_ground_01_nor_gl_2k.jpg', n))
    # spring steel after a fire: Rust004's dark rust, Rust009's orange bloom where Rust007's tone says, black scale
    r4 = to_lin(load('Rust004/2K-JPG/Rust004_2K-JPG_Color.jpg', n))
    r9 = to_lin(load('Rust009/1K-JPG/Rust009_1K-JPG_Color.jpg', n))
    m7 = norm01(lum(to_lin(load('Rust007/1K-JPG/Rust007_1K-JPG_Color.jpg', n))))
    scale = smn(0.25, 0.65, m7)[..., None]
    bloom = smn(0.55, 0.9, norm01(lum(r9)))[..., None]
    steel = r4 * 0.55
    steel = steel * (1 - 0.35 * bloom) + r9 * 0.4 * bloom
    steel = steel * (1 - 0.8 * scale) + np.array([0.026, 0.025, 0.024]) * 0.8 * scale
    save_img('steel.jpg', to_srgb(steel))
    save_img('steel_n.jpg', load('Rust004/2K-JPG/Rust004_2K-JPG_NormalGL.jpg', n))
    K.log('scan textures written')


# ----------------------------------------------------------------------------------------------- bake shaders
class NT:
    """Tiny helper for writing shader node graphs."""
    def __init__(self, mat):
        self.nt = mat.node_tree; self.n = self.nt.nodes; self.l = self.nt.links

    def link(self, a, b):
        self.l.new(a, b)

    def val(self, v):
        if isinstance(v, (int, float)):
            nd = self.n.new('ShaderNodeValue'); nd.outputs[0].default_value = v; return nd.outputs[0]
        return v

    def img(self, path, uv, noncolor=False, scale=None):
        t = self.n.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(path, check_existing=True)
        if noncolor: t.image.colorspace_settings.name = 'Non-Color'
        if isinstance(uv, str):
            u = self.n.new('ShaderNodeUVMap'); u.uv_map = uv; src = u.outputs[0]
        else:
            src = uv
        if scale is not None: src = self.vm('MULTIPLY', src, (scale[0], scale[1], 1.0))
        self.link(src, t.inputs[0])
        return t

    def m(self, op, a, b=None, clamp=False):
        nd = self.n.new('ShaderNodeMath'); nd.operation = op; nd.use_clamp = clamp
        for k, v in enumerate((a, b)):
            if v is None: continue
            if isinstance(v, (int, float)): nd.inputs[k].default_value = v
            else: self.link(v, nd.inputs[k])
        return nd.outputs[0]

    def vm(self, op, a, b=None, sc=None):
        nd = self.n.new('ShaderNodeVectorMath'); nd.operation = op
        for k, v in enumerate((a, b)):
            if v is None: continue
            if isinstance(v, tuple): nd.inputs[k].default_value = v
            else: self.link(v, nd.inputs[k])
        if sc is not None:
            if isinstance(sc, (int, float)): nd.inputs['Scale'].default_value = sc
            else: self.link(sc, nd.inputs['Scale'])
        return nd.outputs['Value'] if op in ('DOT_PRODUCT', 'LENGTH', 'DISTANCE') else nd.outputs['Vector']

    def mix(self, f, a, b):
        """a + (b - a) * f for colours / vectors (tuples allowed for constants)."""
        d = self.vm('SUBTRACT', b, a)
        return self.vm('ADD', a, self.vm('SCALE', d, sc=f))

    def ss(self, x, e0, e1):
        nd = self.n.new('ShaderNodeMapRange'); nd.interpolation_type = 'SMOOTHSTEP'; nd.clamp = True
        self.link(x, nd.inputs['Value']); nd.inputs['From Min'].default_value = e0; nd.inputs['From Max'].default_value = e1
        return nd.outputs['Result']

    def noise(self, scale, detail=3.0, seed=0.0, coord=None):
        nd = self.n.new('ShaderNodeTexNoise'); nd.inputs['Scale'].default_value = scale
        nd.inputs['Detail'].default_value = detail
        if 'W' in nd.inputs:
            nd.noise_dimensions = '4D'; nd.inputs['W'].default_value = seed
        if coord is not None: self.link(coord, nd.inputs['Vector'])
        else: self.link(self.geo().outputs['Position'], nd.inputs['Vector'])
        return nd.outputs['Fac']

    def geo(self):
        if not hasattr(self, '_geo'): self._geo = self.n.new('ShaderNodeNewGeometry')
        return self._geo

    def xyz(self, v):
        nd = self.n.new('ShaderNodeSeparateXYZ'); self.link(v, nd.inputs[0]); return nd.outputs

    def attr(self, name):
        nd = self.n.new('ShaderNodeAttribute'); nd.attribute_name = name; nd.attribute_type = 'GEOMETRY'
        return nd.outputs['Fac']

    def ao(self, dist, samples=16):
        nd = self.n.new('ShaderNodeAmbientOcclusion'); nd.samples = samples; nd.inputs['Distance'].default_value = dist
        return nd.outputs['AO']

    def nmap(self, tex, uv, strength):
        nd = self.n.new('ShaderNodeNormalMap'); nd.uv_map = uv
        self.link(tex.outputs['Color'], nd.inputs['Color'])
        if isinstance(strength, (int, float)): nd.inputs['Strength'].default_value = strength
        else: self.link(strength, nd.inputs['Strength'])
        return nd.outputs['Normal']


def bake_mat(name):
    m = bpy.data.materials.new(name); m.use_nodes = True
    return m, NT(m), m.node_tree.nodes['Principled BSDF']


def frame_material():
    """The charred frame: char plates from pine_bark everywhere the fire reached, the scan's own lacquered wood on the
    feet (fire burns up: the floor stayed coolest), a scorched band between; wood ash on upward faces; AO baked in."""
    m, N, b = bake_mat('bake_frame')
    T = TEXD + '/'
    g = N.geo(); P = N.xyz(g.outputs['Position']); nzc = N.xyz(g.outputs['Normal'])[2]
    scan = N.attr('scan')
    sd = N.img(CC0 + 'ArmChair_01/2k/textures/Armchair_01_diff_2k.jpg', 'src')
    sn = N.img(CC0 + 'ArmChair_01/2k/textures/Armchair_01_nor_gl_2k.jpg', 'src', noncolor=True)
    cd = N.img(T + 'char_scan.jpg', 'cuv', scale=(CHAR_K, CHAR_K))
    cn = N.img(T + 'char_scan_n.jpg', 'cuv', noncolor=True)

    # the scan's own UVs are stretched on its carvings: there the plates are box-projected (grain upright)
    boxv = N.vm('MULTIPLY', g.outputs['Position'], (CHAR_K / CHAR_U, CHAR_K / CHAR_U, CHAR_K / CHAR_V))
    cdb = N.img(T + 'char_scan.jpg', boxv); cdb.projection = 'BOX'; cdb.projection_blend = 0.3
    chb = N.img(T + 'char_scan_h.jpg', boxv, noncolor=True); chb.projection = 'BOX'; chb.projection_blend = 0.3
    chr_ = N.img(T + 'char_scan_h.jpg', 'cuv', noncolor=True, scale=(CHAR_K, CHAR_K))
    ash = N.img(T + 'ash_scan.jpg', 'cuv', scale=(0.3, 0.3))
    # how burnt: the scan's wood near the floor kept some lacquer; everything else is char
    hz = N.m('ADD', P[2], N.m('MULTIPLY', N.m('SUBTRACT', N.noise(9.0, 4, 1.0), 0.5), 0.09))
    keep = N.m('MULTIPLY', scan, N.m('SUBTRACT', 1.0, N.ss(hz, 0.05, 0.16)))
    charamt = N.m('SUBTRACT', 1.0, keep)
    finish = N.vm('SCALE', sd.outputs['Color'], sc=N.m('ADD', 0.35, N.m('MULTIPLY', N.noise(14.0, 3, 2.0), 0.3)))
    scorch = N.mix(N.ss(hz, 0.06, 0.12), finish, (0.035, 0.022, 0.014))
    char = N.mix(scan, cd.outputs['Color'], cdb.outputs['Color'])
    col = N.mix(N.ss(charamt, 0.0, 0.55), finish, scorch)
    col = N.mix(N.ss(charamt, 0.45, 0.95), col, char)
    # ash settles on what faces up, thickest on the burnt-out seat level and the rails; patchy
    up = N.ss(nzc, 0.72, 0.97)
    patchy = N.ss(N.m('ADD', N.noise(7.0, 4, 3.0), N.m('MULTIPLY', N.m('SUBTRACT', ash.outputs['Color'], 0.15), 1.5)), 0.56, 0.72)
    ashamt = N.m('MULTIPLY', N.m('MULTIPLY', up, patchy), N.m('MULTIPLY', charamt, 0.38))
    col = N.mix(ashamt, col, ash.outputs['Color'])
    ao = N.ao(0.07)
    col = N.vm('SCALE', col, sc=N.m('ADD', 0.28, N.m('MULTIPLY', ao, 0.72)))
    N.link(col, b.inputs['Base Color'])
    # normal: the scan's carving where it is still lacquer + the char plates where burnt
    ns = N.nmap(sn, 'src', keep)
    hgt = N.m('ADD', N.m('MULTIPLY', N.m('SUBTRACT', 1.0, scan), N.xyz(chr_.outputs['Color'])[0]),
              N.m('MULTIPLY', scan, N.xyz(chb.outputs['Color'])[0]))
    bump = N.n.new('ShaderNodeBump'); bump.inputs['Distance'].default_value = 0.008
    N.link(N.m('MULTIPLY', hgt, charamt), bump.inputs['Height']); N.link(ns, bump.inputs['Normal'])
    bump.inputs['Strength'].default_value = 1.0
    N.link(bump.outputs['Normal'], b.inputs['Normal'])
    return m


def cloth_material():
    """The chair's own grey cloth, sooted, scorched brown towards the burnt edge, black and crumbling at it; holes
    burnt through; ash on what faces up. Emission carries the alpha for the cut-out."""
    m, N, b = bake_mat('bake_cloth')
    T = TEXD + '/'
    g = N.geo(); P = N.xyz(g.outputs['Position']); nzc = N.xyz(g.outputs['Normal'])[2]
    sd = N.img(CC0 + 'ArmChair_01/2k/textures/Armchair_01_diff_2k.jpg', 'src')
    sn = N.img(CC0 + 'ArmChair_01/2k/textures/Armchair_01_nor_gl_2k.jpg', 'src', noncolor=True)
    ash = N.img(T + 'ash_scan.jpg', 'bake', scale=(3.0, 3.0))
    e = N.attr('edge')
    # the burnt edge wanders (a noise mask on the distance) and holes burn through away from it
    e = N.m('ADD', e, N.m('MULTIPLY', N.m('SUBTRACT', N.noise(45.0, 4, 5.0), 0.5), 0.022))
    hole = N.m('MULTIPLY', N.m('SUBTRACT', N.noise(11.0, 3, 6.0), 0.31), 0.25)
    e = N.m('MINIMUM', e, hole)
    soot = N.m('ADD', 0.08, N.m('MULTIPLY', N.ss(P[2], 0.5, 0.22), 0.09))
    soot = N.m('ADD', soot, N.m('MULTIPLY', N.m('SUBTRACT', N.noise(8.0, 3, 7.0), 0.5), 0.1))
    soot = N.m('MULTIPLY', soot, N.m('ADD', 0.45, N.m('MULTIPLY', N.ss(e, 0.0, 0.06), 0.55)))   # darkest near the burn
    base = N.vm('SCALE', sd.outputs['Color'], sc=soot)
    base = N.vm('MULTIPLY', base, (1.0, 0.93, 0.82))                  # smoke tars yellow-brown
    boxv = N.vm('MULTIPLY', g.outputs['Position'], (CHAR_K / CHAR_U, CHAR_K / CHAR_U, CHAR_K / CHAR_V))
    cc = N.img(T + 'char_scan.jpg', boxv); cc.projection = 'BOX'; cc.projection_blend = 0.3
    col = N.mix(N.ss(e, 0.03, 0.012), base, (0.040, 0.025, 0.014))     # scorched brown
    col = N.mix(N.ss(e, 0.016, 0.006), col, cc.outputs['Color'])      # charred black, crazed like the frame
    up = N.m('MULTIPLY', N.ss(nzc, 0.4, 0.9), N.ss(N.noise(9.0, 3, 8.0), 0.4, 0.65))
    col = N.mix(N.m('MULTIPLY', up, 0.8), col, ash.outputs['Color'])
    col = N.vm('SCALE', col, sc=N.m('ADD', 0.3, N.m('MULTIPLY', N.ao(0.05), 0.7)))
    N.link(col, b.inputs['Base Color'])
    alpha = N.ss(e, 0.0005, 0.0025)
    N.link(alpha, b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = 1.0
    N.link(N.nmap(sn, 'src', 1.0), b.inputs['Normal'])
    return m


def ash_material():
    """Floor ash: grey wood/foam ash heaped under the seat (sand_01 ash body with burned_ground_01 crumb through it),
    black char crumb and soot towards its edges, black tarry foam residue in patches; AO from everything standing in
    it. Emission carries the alpha: a ragged edge that breaks up into the scan's dark grains."""
    m, N, b = bake_mat('bake_ash')
    T = TEXD + '/'
    g = N.geo(); P = N.xyz(g.outputs['Position'])
    xy = N.vm('MULTIPLY', g.outputs['Position'], (1.0, 1.0, 0.0))
    a1 = N.img(T + 'ash_scan.jpg', xy, scale=(3.3, 3.3))
    a2 = N.img(T + 'ash_scan.jpg', xy, scale=(1.3, 1.3))
    bg = N.img(T + 'burnt_ground.jpg', xy, scale=(1.4, 1.4))
    bn = N.img(T + 'burnt_ground_n.jpg', xy, noncolor=True, scale=(1.4, 1.4))
    bgl = N.xyz(bg.outputs['Color'])[1]
    r = N.m('SQRT', N.m('ADD', N.m('POWER', N.m('DIVIDE', P[0], 0.38), 2.0), N.m('POWER', N.m('DIVIDE', N.m('ADD', P[1], 0.01), 0.33), 2.0)))
    rn = N.m('ADD', r, N.m('ADD', N.m('MULTIPLY', N.m('SUBTRACT', N.noise(3.0, 4, 9.0), 0.5), 0.7),
                                  N.m('MULTIPLY', N.m('SUBTRACT', N.noise(11.0, 3, 13.0), 0.5), 0.3)))
    ashc = N.mix(0.45, a1.outputs['Color'], a2.outputs['Color'])
    ashc = N.mix(N.ss(bgl, 0.03, 0.012), ashc, bg.outputs['Color'])            # char crumb through the ash
    col = N.mix(N.ss(rn, 0.45, 1.05), ashc, bg.outputs['Color'])
    tar = N.m('MULTIPLY', N.ss(N.noise(7.0, 3, 10.0), 0.64, 0.7), N.ss(rn, 1.1, 0.5))
    col = N.mix(N.m('MULTIPLY', tar, 0.8), col, (0.016, 0.014, 0.013))
    col = N.vm('SCALE', col, sc=N.m('ADD', 0.4, N.m('MULTIPLY', N.ao(0.1), 0.6)))
    N.link(col, b.inputs['Base Color'])
    edge = N.m('ADD', N.m('SQRT', N.m('ADD', N.m('POWER', N.m('DIVIDE', P[0], 0.64), 2.0),
                                           N.m('POWER', N.m('DIVIDE', N.m('ADD', P[1], 0.02), 0.58), 2.0))),
                  N.m('ADD', N.m('MULTIPLY', N.m('SUBTRACT', N.noise(3.5, 4, 11.0), 0.5), 0.5),
                         N.m('MULTIPLY', N.m('SUBTRACT', N.noise(13.0, 3, 14.0), 0.5), 0.25)))
    grains = N.ss(bgl, 0.024, 0.012)                    # the scan's dark crumbs carry on past the edge, thinning out
    alpha = N.m('MAXIMUM', N.ss(edge, 0.95, 0.9), N.m('MULTIPLY', grains, N.ss(edge, 1.35, 0.95)))
    N.link(alpha, b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = 1.0
    N.link(N.nmap(bn, 'bake', 0.9), b.inputs['Normal'])
    return m


def bake(ob, mat, size, name, alpha=False, samples=12):
    """Bake mat on ob (its 'bake' UVs) to <name>.jpg (or .png with alpha) and <name>_n.jpg; returns the paths."""
    sc = bpy.context.scene
    sc.cycles.samples = samples
    try: sc.cycles.use_denoising = False
    except Exception: pass
    me = ob.data
    me.materials.clear(); me.materials.append(mat)
    me.uv_layers.active = me.uv_layers['bake']; me.uv_layers['bake'].active_render = True
    nt = mat.node_tree
    out = {}
    passes = [('col', 'DIFFUSE'), ('nrm', 'NORMAL')] + ([('alpha', 'EMIT')] if alpha else [])
    for key, kind in passes:
        img = bpy.data.images.new(f'{name}_{key}', size, size, alpha=False, float_buffer=True)
        if kind != 'DIFFUSE': img.colorspace_settings.name = 'Non-Color'
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img
        for nd in nt.nodes: nd.select = False
        tn.select = True; nt.nodes.active = tn
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
        kw = dict(type=kind, margin=8, uv_layer='bake')
        if kind == 'DIFFUSE': kw['pass_filter'] = {'COLOR'}
        if kind == 'NORMAL': kw['normal_space'] = 'TANGENT'
        bpy.ops.object.bake(**kw)
        a = np.array(img.pixels[:], np.float32).reshape(size, size, 4)[::-1, :, :3]
        out[key] = a
        nt.nodes.remove(tn)
        K.log('baked', name, key)
    col = to_srgb(out['col'])
    if alpha:
        al = (out['alpha'][..., :1] > 0.5).astype(np.float32)      # the engine cuts at 0.45: make it so here too
        paths = save_img(name + '.png', np.concatenate([col, al], -1))
    else:
        paths = save_img(name + '.jpg', col, q=88)
    npath = save_img(name + '_n.jpg', out['nrm'], q=90)
    return paths, npath


def smart_uv(ob, margin=0.004):
    me = ob.data
    if 'bake' not in me.uv_layers: me.uv_layers.new(name='bake')
    me.uv_layers.active = me.uv_layers['bake']
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=margin, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def frame_uv(frame):
    """Bake UVs for the frame: each swept member keeps its own unbroken strip (around x along, in metres), the scan's
    carved wood is smart-projected, then all islands are evened in scale and packed."""
    me = frame.data
    bk = me.uv_layers.new(name='bake'); cu = me.uv_layers['cuv']
    for d, c in zip(bk.data, cu.data): d.uv = (c.uv.x * CHAR_U, c.uv.y * CHAR_V)
    me.uv_layers.active = bk
    scan = [0.0] * len(me.vertices); me.attributes['scan'].data.foreach_get('value', scan)
    bpy.ops.object.select_all(action='DESELECT'); frame.select_set(True); bpy.context.view_layer.objects.active = frame
    bpy.context.scene.tool_settings.use_uv_select_sync = True
    bpy.ops.object.mode_set(mode='EDIT')
    bm = bmesh.from_edit_mesh(me)
    for f in bm.faces: f.select = all(scan[v.index] > 0.5 for v in f.verts)
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin=0.002)
    bpy.ops.object.mode_set(mode='OBJECT')


def only_uv(ob, keep):
    """Make the keep layer the single UV map 'UVMap' (the engine reads the first)."""
    me = ob.data
    data = [d.uv.copy() for d in me.uv_layers[keep].data]
    for l in list(me.uv_layers): me.uv_layers.remove(l)
    l = me.uv_layers.new(name='UVMap')
    for d, uv in zip(l.data, data): d.uv = uv


def white_col(ob):
    me = ob.data
    if 'Col' not in me.color_attributes: me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    c = me.color_attributes['Col']
    c.data.foreach_set('color', [1.0] * (4 * len(c.data)))


def finalise(parts):
    """Bake, swap in the engine materials, export."""
    scan_textures()
    frame_obs = [parts['wood'], parts['rails'], parts['arm']]
    match_layers(frame_obs)
    bpy.ops.object.select_all(action='DESELECT')
    for o in frame_obs: o.select_set(True)
    bpy.context.view_layer.objects.active = frame_obs[0]
    bpy.ops.object.join()
    frame = bpy.context.active_object; frame.name = 'frame'
    frame_uv(frame)
    smart_uv(parts['cloth'], 0.006)
    ash = parts['ash']
    fa, fn = bake(frame, frame_material(), 2048, 'frame')
    ca, cn = bake(parts['cloth'], cloth_material(), 1024, 'cloth', alpha=True)
    aa, an = bake(ash, ash_material(), 1024, 'ash', alpha=True, samples=16)
    # trim the ash mesh to its cut-out
    al = np.asarray(Image.open(aa))[::-1, :, 3]
    bm = bmesh.new(); bm.from_mesh(ash.data); ul = bm.loops.layers.uv['bake']
    dead = []
    for f in bm.faces:
        pts = [l[ul].uv for l in f.loops]; pts.append(sum(pts, Vector((0, 0))) / len(pts))
        if all(al[min(1023, int(p.y * 1024)), min(1023, int(p.x * 1024))] < 128 for p in pts): dead.append(f)
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    bm.to_mesh(ash.data); bm.free()
    # engine materials
    K.material('frame', alb=fa, nrm=fn, rough=0.5)   # glassy char
    K.material('cloth', alb=ca, nrm=cn, rough=0.95, cutout=True)
    K.material('ash', alb=aa, nrm=an, rough=1.0, cutout=True)
    K.material('steel', alb=TEXD + '/steel.jpg', nrm=TEXD + '/steel_n.jpg', rough=0.8)
    spr = parts['springs']
    for o, key, uv in ((frame, 'frame', 'bake'), (parts['cloth'], 'cloth', 'bake'), (ash, 'ash', 'bake'), (spr, 'steel', 'cuv')):
        o.data.materials.clear(); o.data.materials.append(K._mats[key])
        only_uv(o, uv)
    # the cloth is seen from both sides: give it a hair of thickness (both faces carry the same bake)
    md = parts['cloth'].modifiers.new('solid', 'SOLIDIFY'); md.thickness = 0.0012; md.offset = 0.0; md.use_rim = True
    K.apply_all([parts['cloth']])
    for o in (frame, parts['cloth'], ash): white_col(o)
    for o in (parts['cloth'], ash): o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons))
    # steel: AO from everything round it in its vertex colours (soot gathers where wires cross and touch)
    K.bake_ao([spr], samples=32, distance=0.05, strength=0.7)
    obs = [frame, spr, parts['cloth'], ash]
    size = K.finish(NAME, obs)
    return size


# ----------------------------------------------------------------------------------------------- build
def build():
    K.start()
    wood, cloth = import_chair()
    crest = measured_crest(wood)
    rail = hidden_rail_line(crest)
    K.log('crest centre line', len(crest), 'points', [tuple(round(c, 3) for c in p) for p in crest[::3]])
    wood_ob = new_obj('scanwood', wood)
    cloth_ob = new_obj('scancloth', cloth)
    close_wood(wood_ob)
    rails, armrail, low, stub, front = hidden_frame(crest, rail)
    spr = springs(rail, low)
    arm = break_arm(wood_ob, armrail, crest)
    arm = drop_arm(arm, armrail, [wood_ob, rails, spr])
    cloth_ob = remnants(cloth_ob, [wood_ob, rails, spr, arm])
    ash = ash_floor()
    return dict(ash=ash, wood=wood_ob, cloth=cloth_ob, rails=rails, arm=arm, springs=spr, crest=crest, rail=rail)


def clay(tag):
    """Quick workbench pictures of the geometry, to check forms before baking."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'OBJECT'
    sc.render.resolution_x, sc.render.resolution_y = 900, 700
    cam = bpy.data.objects.new('clay_cam', bpy.data.cameras.new('clay_cam')); sc.collection.objects.link(cam)
    sc.camera = cam
    cols = {'scanwood': (0.45, 0.35, 0.28, 1), 'rails': (0.6, 0.3, 0.2, 1), 'armrail': (0.6, 0.3, 0.2, 1),
            'springs': (0.3, 0.5, 0.8, 1), 'scancloth': (0.85, 0.85, 0.8, 1), 'cloth': (0.85, 0.85, 0.8, 1),
            'ash': (0.5, 0.5, 0.5, 1), 'arm': (0.7, 0.4, 0.2, 1)}
    for o in sc.objects:
        if o.type == 'MESH': o.color = cols.get(o.name, (0.6, 0.6, 0.6, 1))
    ctr = Vector((0, 0.0, 0.45))
    for n, d in (('front', (0, -1, 0.25)), ('three', (0.85, -0.9, 0.55)), ('back', (-0.6, 1, 0.5)), ('low', (0.9, -0.6, 0.12))):
        d = Vector(d).normalized(); cam.location = ctr + d * 2.4
        cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(WORK, f'clay_{tag}_{n}.png'); bpy.ops.render.render(write_still=True)
    sc.render.engine = 'CYCLES'


if __name__ == '__main__':
    if os.environ.get('PREVIEW'):
        K.preview(NAME, views=('front', 'three', 'side', 'back'), samples=96, res=(1000, 750))
    else:
        parts = build()
        if STAGE != 'geo':
            finalise(parts)
        if STAGE == 'geo':
            for o in bpy.context.scene.objects:
                if o.type == 'MESH':
                    bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
                    K.log(o.name, len(o.data.vertices), [round(min(b[i] for b in bb), 3) for i in range(3)], [round(max(b[i] for b in bb), 3) for i in range(3)])
            clay('geo')
