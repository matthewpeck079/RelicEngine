# AKM for Roblox, built against the Armemuseum side photo (references/akm_side.png, CC BY-SA 4.0, reference only).
# Every part's side outline is sampled from the photo's silhouette (column or row slices); its cross-section uses
# real AKM widths. Units: Roblox studs in the AK47 Frame space (+X right, +Y up, -Z muzzle); B() maps to Blender.
# Scale: the photo's 1934 px butt-to-muzzle = 2.904 studs (the game's existing AK length, so hand attachments fit).
# Run: blender -b --python build_akm.py -- <ref.png> <out dir>
import bpy, bmesh, math, json, sys, os
import numpy as np
from mathutils import Vector

REF, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
img = bpy.data.images.load(REF)
W, H = img.size
M = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 3] >= 0.6   # top-down silhouette

S = 2.904 / 1934.0            # studs per pixel
K = 2.904 / 880.0             # studs per real millimetre
U_TIP, V_BORE = 1995.5, 187.5
Z = lambda u: -1.548 + (U_TIP - u) * S
Yv = lambda v: 0.155 + (V_BORE - v) * S
V = lambda x, y, z: Vector((x, y, z))
X_ = V(1, 0, 0)
B = lambda p: Vector((p.x, -p.z, p.y))


# ---------- silhouette sampling ----------
def smooth(a, k):
    if k <= 1 or len(a) < k: return np.asarray(a, float)
    p = np.pad(np.asarray(a, float), (k // 2, k // 2), mode="edge")
    return np.convolve(p, np.ones(k) / k, mode="valid")

def colprof(u0, u1, v0, v1, step=4, k=3):
    us, tp, bt = [], [], []
    for u in list(range(u0, u1, step)) + [u1]:
        idx = np.where(M[v0:v1 + 1, u])[0]
        if len(idx): us.append(u + 0.5); tp.append(v0 + idx[0]); bt.append(v0 + idx[-1] + 1)
    return list(zip(us, smooth(tp, k), smooth(bt, k)))

def rowprof(v0, v1, u0, u1, step=4, k=3):
    vs, lf, rt = [], [], []
    for v in list(range(v0, v1, step)) + [v1]:
        idx = np.where(M[v, u0:u1 + 1])[0]
        if len(idx): vs.append(v + 0.5); lf.append(u0 + idx[0]); rt.append(u0 + idx[-1] + 1)
    return list(zip(vs, smooth(lf, k), smooth(rt, k)))


# ---------- sections (offsets in the section plane: a = across (X), b = along the slice's other axis) ----------
def sec_super(n=2.0, count=20):
    def f(ha, hb):
        out = []
        for i in range(count):
            t = 2 * math.pi * i / count
            c, s = math.cos(t), math.sin(t)
            out.append((math.copysign(abs(c) ** (2 / n), c) * ha, math.copysign(abs(s) ** (2 / n), s) * hb))
        return out
    return f

def sec_rbox(rt_k=0.5, rb_k=0.15, seg=4):
    """Rounded box; corner radii as fractions of the half-width (top, bottom)."""
    def f(ha, hb):
        rt = min(rt_k * ha, hb * 0.95, ha * 0.98); rb = min(rb_k * ha, hb * 0.95, ha * 0.98)
        pts = []
        for cx, cy, r, a0 in [(ha - rt, hb - rt, rt, 0), (-ha + rt, hb - rt, rt, 90), (-ha + rb, -hb + rb, rb, 180), (ha - rb, -hb + rb, rb, 270)]:
            for j in range(seg + 1):
                a = math.radians(a0 + 90 * j / seg)
                pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
        return pts
    return f

def loft(bm, rings):
    vs = [[bm.verts.new(B(p)) for p in r] for r in rings]
    n = len(rings[0])
    for a, b in zip(vs, vs[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bm.faces.new(list(reversed(vs[0]))); bm.faces.new(vs[-1])

def col_loft(bm, prof, width, sec, x0=0.0, ext=None, grow=0.0):
    """Side outline from column slices; width(u) in studs. ext=(du_front, du_back) adds end rings past the photo."""
    rings = []
    for u, t, b in prof:
        yc, hh = (Yv(t) + Yv(b)) / 2, (Yv(t) - Yv(b)) / 2 + grow
        rings.append([V(x0 + a, yc + c, Z(u)) for a, c in sec(width(u) / 2, max(hh, 1e-4))])
    loft(bm, rings)

def row_loft(bm, prof, width, sec, extra_top=None):
    rings = []
    for v, l, r in prof:
        zc, hd = (Z(l) + Z(r)) / 2, abs(Z(l) - Z(r)) / 2
        rings.append([V(a, Yv(v), zc - c) for a, c in sec(width(v) / 2, max(hd, 1e-4))])
    if extra_top is not None:   # carry the top section up into the receiver (hidden overlap, no gap)
        v, l, r = prof[0]
        zc, hd = (Z(l) + Z(r)) / 2, abs(Z(l) - Z(r)) / 2
        rings.insert(0, [V(a, Yv(extra_top), zc - c) for a, c in sec(width(v) / 2, hd)])
    loft(bm, rings)

def perp(a):
    h = X_ if abs(a.dot(X_)) < 0.9 else V(0, 1, 0)
    u = a.cross(h).normalized()
    return u, a.cross(u).normalized()

def cyl(bm, p0, p1, r, seg=16, r1=None):
    a = (p1 - p0).normalized(); u, w = perp(a)
    ring = lambda c, rr: [c + u * (rr * math.cos(2 * math.pi * i / seg)) + w * (rr * math.sin(2 * math.pi * i / seg)) for i in range(seg)]
    loft(bm, [ring(p0, r), ring(p1, r1 or r)])

def box(bm, lo, hi):
    c, h = (lo + hi) / 2, (hi - lo) / 2
    r = lambda z: [V(c.x + h.x, c.y + h.y, z), V(c.x - h.x, c.y + h.y, z), V(c.x - h.x, c.y - h.y, z), V(c.x + h.x, c.y - h.y, z)]
    loft(bm, [r(c.z - h.z), r(c.z + h.z)])

def pbox(bm, u0, u1, v0, v1, x0, x1):          # box given in photo pixels (u, v) and studs (x)
    box(bm, V(x0, Yv(v1), Z(u1)), V(x1, Yv(v0), Z(u0)))

def sweep_px(bm, pts_uv, w, t_px, x=0.0):      # a strip along a photo path: w studs across, t_px pixels thick (or one per point)
    P = [V(x, Yv(v), Z(u)) for u, v in pts_uv]
    rings = []
    for i, p in enumerate(P):
        tan = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
        nrm = X_.cross(tan).normalized()
        h = (t_px[i] if isinstance(t_px, (list, tuple)) else t_px) * S / 2
        rings.append([p + X_ * (w / 2) + nrm * h, p - X_ * (w / 2) + nrm * h, p - X_ * (w / 2) - nrm * h, p + X_ * (w / 2) - nrm * h])
    loft(bm, rings)

def lerpw(u0, w0, u1, w1):
    return lambda u: w0 + (w1 - w0) * min(1, max(0, (u - u0) / (u1 - u0)))


# ---------- components ----------
comps = {}
def comp(name):
    comps[name] = (bmesh.new(), bmesh.new()); return comps[name]

# stock (wood): photo outline, 34 mm at the receiver widening to 42 mm at the butt, oval-ish section
st, _ = comp("stock")
col_loft(st, colprof(70, 584, 140, 420, 8, 3) [:-2] + colprof(574, 592, 140, 288, 4, 1), lerpw(70, 42 * K, 592, 33 * K), sec_super(2.7, 20))
bp, _ = comp("buttplate")
col_loft(bp, colprof(61, 74, 140, 420, 2, 1), lambda u: 44 * K, sec_super(2.7, 20))

# receiver: lower body (boxy) + dust cover (rounded top, a little wider: the seam line reads on the side)
rc, rcut = comp("receiver")
col_loft(rc, colprof(586, 1150, 140, 268, 8, 3), lambda u: 32 * K, sec_rbox(0.2, 0.15))
dc, dcut = comp("dustcover")
col_loft(dc, colprof(598, 1062, 110, 153, 7, 3), lambda u: 33.5 * K, sec_rbox(0.95, 0.05, 5))
# ejection port, right side, photo u 940..1076, v 124..156 (the cover's cut a pixel bigger: no coplanar walls)
pbox(rcut, 940, 1076, 124, 156, 0.035, 0.12)
pbox(dcut, 938, 1078, 124, 156, 0.031, 0.12)
stadium = sec_rbox(1.0, 1.0, 5)                 # a pressed slot with rounded ends
for s in (1, -1):          # magazine-guide slot above the mag well: crisp, 19 x 7 mm, 1.5 mm deep (photo u 962, v 218)
    zc, yc = Z(962), Yv(218)
    loft(rcut, [[V(s * x, yc + b, zc + a) for b, a in stadium(3.5 * K, 9.5 * K)] for x in (14.5 * K, 20 * K)])
dc2, _ = comp("coverdetail")   # dust cover: transverse ribs on top (rear half), the side stiffening rib, recoil-spring button
for u in range(628, 720, 18):
    col_loft(dc2, colprof(u, u + 4, 108, 139, 4, 1), lambda u: 35 * K, sec_rbox(0.95, 0.05, 3), grow=1.0 * K)
for s in (1, -1):
    pbox(dc2, 625, 765, 154, 159, s * 16.4 * K, s * 17.6 * K)
cyl(dc2, V(0, Yv(145), Z(602)), V(0, Yv(145), Z(590)), 4 * K, 12)

# rear sight block, one-piece leaf with its slider, and the gas-tube lock lever on the right
rs, rscut = comp("rearsight")
col_loft(rs, colprof(1060, 1238, 98, 153, 6, 3), lambda u: 28 * K, sec_rbox(0.25, 0.1))
col_loft(rs, colprof(1064, 1236, 78, 101, 6, 1), lambda u: 14 * K, sec_rbox(0.2, 0.1))
pbox(rs, 1118, 1134, 86, 101, -9 * K, 9 * K)                            # range slider
pbox(rscut, 1064, 1080, 78, 92, -3 * K, 3 * K)                          # rear sight notch
pbox(rs, 1170, 1195, 108, 136, 13.5 * K, 16.5 * K)                      # gas tube lock lever

# handguards (wood): lower with the AKM palm swells (rear half bulges ~5 mm a side), upper over the gas tube
lh, _ = comp("lowerhg")
def lower_w(u):
    t = min(1, max(0, (u - 1145) / 335))
    return (50 + 10 * math.exp(-((t - 0.33) / 0.2) ** 2) - 3 * t) * K
col_loft(lh, colprof(1140, 1480, 153, 262, 7, 3), lower_w, sec_rbox(0.55, 0.45, 5))
uh, _ = comp("upperhg")
col_loft(uh, colprof(1238, 1478, 98, 152, 7, 3), lambda u: 31 * K, sec_super(2.4, 22))
rt, _ = comp("retainers")
col_loft(rt, colprof(1474, 1492, 98, 242, 4, 1), lambda u: 52 * K, sec_rbox(0.5, 0.45, 5))       # front retainer band
col_loft(rt, colprof(1130, 1152, 150, 264, 4, 1), lambda u: 53 * K, sec_rbox(0.4, 0.4, 5))       # rear ferrule

# gas tube (with vents), gas block, bayonet lug, barrel, cleaning rod
gt, gtcut = comp("gastube")
col_loft(gt, colprof(1478, 1655, 108, 160, 8, 3), lambda u: 17 * K, sec_super(2.0, 16))
for u in (1530, 1556, 1582):
    for s in (1, -1):
        cyl(gtcut, V(s * 3 * K, Yv(124), Z(u)), V(s * 12 * K, Yv(124), Z(u)), 4 * S, 10)
gb, _ = comp("gasblock")
col_loft(gb, colprof(1648, 1716, 110, 208, 5, 3), lambda u: 22 * K, sec_rbox(0.3, 0.15))
col_loft(gb, colprof(1660, 1722, 204, 230, 6, 1), lambda u: 12 * K, sec_rbox(0.1, 0.1))
br, _ = comp("barrel")
rb = (200.5 - 174.5) / 2 * S
cyl(br, V(0, Yv(189.5), Z(1150)), V(0, 0.155, Z(1940)), 15 * S, 24, r1=rb)   # the barrel is thicker toward the receiver
cyl(br, V(0, Yv(221), Z(1486)), V(0, Yv(216), Z(1880)), 5.0 * S, 10)

# front sight: tower + ears with the post slot and the window, ring round the barrel
fs, fscut = comp("frontsight")
col_loft(fs, colprof(1866, 1926, 126, 224, 4, 1), lambda u: 20 * K, sec_rbox(0.2, 0.3))      # base + tower
for s in (1, -1):                                                       # two thin hood ears, open at the top
    col_loft(fs, colprof(1870, 1922, 78, 132, 4, 1), lambda u: 2.6 * K, sec_rbox(0.3, 0.1), x0=s * 7.5 * K)
cyl(fscut, V(-0.1, Yv(145), Z(1898)), V(0.1, Yv(145), Z(1898)), 4.5 * K, 16)   # round adjusting hole through the tower
cyl(fs, V(0, Yv(96), Z(1896)), V(0, Yv(130), Z(1896)), 1.6 * K, 8)     # post, between the ears

# muzzle brake: the photo outline (its slant included), bore cut through
mb, mbcut = comp("brake")
col_loft(mb, colprof(1922, 1995, 160, 212, 5, 1), lambda u: 15 * K, sec_super(2.0, 20))
cyl(mbcut, V(0, 0.155, Z(1930)), V(0, 0.155, Z(2010)), 3.5 * K, 16)

# trigger guard, trigger, mag catch, selector lever (right side)
ct, _ = comp("controls")
sweep_px(ct, [(731, 298), (737, 314), (748, 325), (763, 329), (800, 329), (835, 328), (845, 322), (848, 305), (849, 264)], 13 * K, 10)
sweep_px(ct, [(765, 263), (767, 279), (771, 292), (778, 302), (786, 309), (794, 313)], 6 * K, [12, 11, 10, 8, 6, 4])
pbox(ct, 851, 893, 258, 312, -6 * K, 6 * K)
sweep_px(ct, [(874, 308), (874, 325), (875, 340)], 7 * K, 6)
# selector: a stamped plate standing ~2.5 mm proud, angled up toward the front, finger tab bent out at the front
sel = [(722, 184), (918, 158), (930, 160), (931, 180), (921, 181), (919, 170), (724, 204)]
rings = []
for u, v in sel:
    tilt = 0.6 * K * (u - 722) / 209                                     # front end leans out a little
    rings.append((u, v, tilt))
loft(ct, [[V(x + t, Yv(v), Z(u)) for u, v, t in rings] for x in (16 * K, 18.6 * K)])
pbox(ct, 918, 931, 160, 181, 18 * K, 21 * K)                             # finger tab
cyl(ct, V(15.5 * K, Yv(193), Z(712)), V(19.5 * K, Yv(193), Z(712)), 7 * K, 20)   # pivot boss, 14 mm
cyl(ct, V(19.5 * K, Yv(193), Z(712)), V(20.5 * K, Yv(193), Z(712)), 4.5 * K, 12, r1=3.5 * K)
# rear sling swivel under the stock toe
sweep_px(ct, [(150, 372), (156, 390), (185, 392), (192, 378)], 8 * K, 5)
# rivets and pins (photo positions, both sides): low domed heads in the receiver's own black
for u, v, r in [(612, 181, 2.8), (667, 207, 2.8), (944, 195, 2.2), (970, 195, 2.2), (1010, 220, 2.8), (1116, 181, 2.8),
                (882, 206, 2.4), (880, 231, 2.4)]:
    for s in (1, -1):
        loft(ct, [[V(s * x, Yv(v), Z(u)) + V(0, math.sin(2 * math.pi * i / 8), math.cos(2 * math.pi * i / 8)) * (rr * K)
                   for i in range(8)] for x, rr in [(15.0 * K, r), (16.4 * K, r), (16.9 * K, r * 0.75), (17.2 * K, r * 0.3)]])

# magazine: photo outline row by row, 27 mm wide, ribbed sides
mg, _ = comp("magazine")
mprof = rowprof(266, 621, 895, 1228, 6, 3)
row_loft(mg, mprof, lambda v: 27 * K, sec_rbox(0.35, 0.35, 4), extra_top=246)
body = mprof[2:-9]
for off in (-0.33, -0.11, 0.11, 0.33):    # four raised ribs following the curve, both sides (1 mm proud, 2.5 mm wide)
    for s in (1, -1):
        rings = []
        for v, l, r in body:
            zc = (Z(l) + Z(r)) / 2 + off * abs(Z(l) - Z(r))
            x = s * 13.5 * K
            rings.append([V(x + s * dx, Yv(v), zc + dz) for dx, dz in [(1.0 * K, 1.25 * K), (1.0 * K, -1.25 * K), (-0.8 * K, -1.25 * K), (-0.8 * K, 1.25 * K)]])
        loft(mg, rings)
rings = []                                # raised spine down the back edge
for v, l, r in mprof[1:-6]:
    zb = max(Z(l), Z(r))
    rings.append([V(dx, Yv(v), zb + dz) for dx, dz in [(4 * K, 1.2 * K), (-4 * K, 1.2 * K), (-4 * K, -1.5 * K), (4 * K, -1.5 * K)]])
loft(mg, rings)

# pistol grip (bakelite): photo outline row by row; flat sides (30 x 45 mm), raised border round an inset panel
gr, grcut = comp("grip")
gprof = rowprof(270, 482, 560, 736, 6, 3)
row_loft(gr, gprof, lambda v: (30 - 3 * (v - 270) / 212) * K, sec_rbox(0.45, 0.45, 4), extra_top=258)
for s in (1, -1):
    rings = []
    for v, l, r in gprof[4:-5]:
        zc, hd = (Z(l) + Z(r)) / 2, abs(Z(l) - Z(r)) / 2 - 4 * K
        w = (30 - 3 * (v - 270) / 212) / 2 * K
        rings.append([V(s * x, Yv(v), zc + c) for x, c in [(w - 0.8 * K, hd), (w - 0.8 * K, -hd), (w + 1, -hd), (w + 1, hd)]])
    loft(grcut, rings)

# bolt carrier + J-shaped charging handle (the Slide: runs back SlideTravel on each shot)
sl, _ = comp("slide")
pbox(sl, 900, 1090, 126, 150, -0.02, 0.027)
pbox(sl, 1072, 1086, 134, 148, 0.025, 0.066)                                      # arm out through the port
ku, kv = perp(X_)
loft(sl, [[V(x, Yv(141), Z(1078)) + ku * (r * math.cos(2 * math.pi * i / 16)) + kv * (r * math.sin(2 * math.pi * i / 16)) for i in range(16)]
          for x, r in [(0.062, 5.5 * K), (0.108, 5.5 * K), (0.115, 4.6 * K), (0.119, 2.5 * K)]])
KNOB = V(0.11, Yv(141), Z(1078))


# ---------- objects, cuts, bevels ----------
dg = bpy.context.evaluated_depsgraph_get
BEVEL = {"stock": 0.006, "receiver": 0.002, "dustcover": 0.002, "rearsight": 0.002, "lowerhg": 0.005,
         "upperhg": 0.004, "retainers": 0.002, "gasblock": 0.002, "frontsight": 0.0015, "magazine": 0.002,
         "grip": 0.004, "slide": 0.0}
def mkobj(name, bm):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me)
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob); return ob
def bake(ob):
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg()))
    ob.modifiers.clear(); ob.data = me
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
objs = {}
for name, (bm, cbm) in comps.items():
    ob = mkobj(name, bm)
    cutter = None
    if len(cbm.faces):
        cutter = mkobj(name + "_cut", cbm)
        m = ob.modifiers.new("cut", "BOOLEAN"); m.operation, m.solver, m.object = "DIFFERENCE", "EXACT", cutter
        m.use_self = True; m.use_hole_tolerant = True
    if BEVEL.get(name):
        bv = ob.modifiers.new("Bevel", "BEVEL")
        bv.width, bv.segments, bv.limit_method, bv.angle_limit = BEVEL[name], 2, "ANGLE", math.radians(35)
        bv.use_clamp_overlap, bv.miter_outer = True, "MITER_ARC"
    if ob.modifiers: bake(ob)
    if cutter: bpy.data.objects.remove(cutter)
    objs[name] = ob
    print("[akm] part", name, "tris", sum(len(p.vertices) - 2 for p in ob.data.polygons))

GROUPS = {
    "AK_Steel": (["receiver", "dustcover", "coverdetail", "rearsight", "retainers", "gastube", "gasblock", "barrel", "frontsight",
                  "brake", "controls", "buttplate"], (0.045, 0.045, 0.05)),
    "AK_Wood": (["stock", "lowerhg", "upperhg"], (0.42, 0.13, 0.04)),
    "AK_Grip": (["grip"], (0.38, 0.12, 0.04)),
    "Magazine": (["magazine"], (0.11, 0.115, 0.125)),
    "Slide": (["slide"], (0.12, 0.12, 0.13)),
}
final = {}
for g, (parts, col) in GROUPS.items():
    obs = [objs[p] for p in parts]
    with bpy.context.temp_override(active_object=obs[0], selected_editable_objects=obs, object=obs[0]):
        if len(obs) > 1: bpy.ops.object.join()
    ob = obs[0]; ob.name = ob.data.name = g
    ob.data.shade_smooth()
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for e in bm.edges:
        if e.is_manifold and e.calc_face_angle(0) > math.radians(40): e.smooth = False
    bm.to_mesh(ob.data); bm.free()
    wn_ = ob.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL"); wn_.mode, wn_.keep_sharp, wn_.weight = "FACE_AREA", True, 50
    ob.data.materials.clear()
    mat = bpy.data.materials.new("M_" + g); mat.diffuse_color = (*col, 1); mat.use_nodes = True
    p = mat.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Metallic"].default_value = 0.0 if g in ("AK_Wood", "AK_Grip") else 0.85
    p.inputs["Roughness"].default_value = 0.5
    ob.data.materials.append(mat)
    try:
        bpy.context.view_layer.objects.active = ob
        for o in bpy.context.view_layer.objects: o.select_set(o == ob)
        bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
        bpy.ops.object.mode_set(mode="OBJECT")
    except Exception as ex:
        print("[akm] uv failed", g, ex)
    final[g] = ob

# ---------- report, save, export ----------
R = lambda b: Vector((b.x, b.z, -b.y))
info = {}
for g, ob in final.items():
    ev = ob.evaluated_get(dg()); me = ev.to_mesh(); me.calc_loop_triangles()
    pts = [R(ob.matrix_world @ v.co) for v in me.vertices]
    lo = V(min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))
    hi = V(max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))
    info[g] = {"tris": len(me.loop_triangles), "center": list((lo + hi) / 2), "size": list(hi - lo), "min": list(lo), "max": list(hi)}
    ev.to_mesh_clear()
base = min(mprof, key=lambda r: -r[0])
info["_attachments"] = {"MagBase": [0.0, Yv(base[0]), (Z(base[1]) + Z(base[2])) / 2], "Knob": list(KNOB),
                        "Ejection": [0.1, Yv(140), Z(1008)]}
allmin = [min(info[g]["min"][i] for g in final) for i in range(3)]
allmax = [max(info[g]["max"][i] for g in final) for i in range(3)]
info["_overall"] = {"length": allmax[2] - allmin[2], "height": allmax[1] - allmin[1], "width": allmax[0] - allmin[0],
                    "target_length": 2.904, "target_height": (621 - 80 + 1) * S}
bpy.ops.object.select_all(action="DESELECT")
for ob in final.values(): ob.select_set(True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "akm.blend"))
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "AKM_Mesh.glb"), export_format="GLB", use_selection=True, export_apply=True, export_yup=True)
with open(os.path.join(OUT, "akm_parts.json"), "w") as fh: json.dump(info, fh, indent=1)
print("[akm] tris", {g: info[g]["tris"] for g in final}, "total", sum(info[g]["tris"] for g in final))
print("[akm] overall", json.dumps(info["_overall"]))
