# Build an AKM for Roblox, in the existing AK47 model's Frame space (1 Blender unit = 1 stud).
# Every coordinate below is Roblox Frame space: +X right, +Y up, -Z toward the muzzle. B() converts to Blender
# (x, -z, y), so the GLB (exported Y-up) comes back into Roblox with the same axes.
# Output meshes (one Roblox MeshPart each, coloured in Studio): AK_Steel, AK_Worn, AK_Wood, AK_Grip, Magazine, Slide.
# Run: blender -b --python build_ak.py -- <out dir>
import bpy, bmesh, math, json, sys, os
from mathutils import Vector

OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
V = lambda x, y, z: Vector((x, y, z))
X, Y, Z = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)
B = lambda p: Vector((p.x, -p.z, p.y))
R = lambda b: Vector((b.x, b.z, -b.y))
BORE = 0.155


# ---------- geometry helpers (all in Roblox space) ----------
def ring(c, u, v, a, b, n=2.0, count=16, mod=None):
    pts = []
    for i in range(count):
        t = 2 * math.pi * i / count
        cs, sn = math.cos(t), math.sin(t)
        x = math.copysign(abs(cs) ** (2 / n), cs) * a
        y = math.copysign(abs(sn) ** (2 / n), sn) * b
        if mod: x, y = mod(i, x, y)
        pts.append(c + u * x + v * y)
    return pts

def rect(c, u, v, a, b):
    return [c + u * a + v * b, c - u * a + v * b, c - u * a - v * b, c + u * a - v * b]

def loft(bm, rings, cap=True):
    vs = [[bm.verts.new(B(p)) for p in r] for r in rings]
    n = len(rings[0])
    for a, b in zip(vs, vs[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    if cap:
        bm.faces.new(list(reversed(vs[0])))
        bm.faces.new(vs[-1])

def perp(a):
    h = X if abs(a.dot(X)) < 0.9 else Y
    u = a.cross(h).normalized()
    return u, a.cross(u).normalized()

def cyl(bm, p0, p1, r, seg=16, r1=None):
    a = (p1 - p0).normalized()
    u, v = perp(a)
    loft(bm, [ring(p0, u, v, r, r, 2, seg), ring(p1, u, v, r1 or r, r1 or r, 2, seg)])

def box(bm, lo, hi):
    c = (lo + hi) / 2
    h = (hi - lo) / 2
    loft(bm, [rect(c - Z * h.z, X, Y, h.x, h.y), rect(c + Z * h.z, X, Y, h.x, h.y)])

def prism_x(bm, poly_zy, x0, x1):
    loft(bm, [[V(x0, y, z) for z, y in poly_zy], [V(x1, y, z) for z, y in poly_zy]])

def sweep(bm, pts, w, t, side):
    rings = []
    for i, p in enumerate(pts):
        tan = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        nrm = side.cross(tan).normalized()
        rings.append(rect(p, side, nrm, w / 2, t / 2))
    loft(bm, rings)


# ---------- components ----------
comps = {}   # name -> (bmesh, [cutter bmeshes])
def comp(name):
    comps[name] = (bmesh.new(), bmesh.new())
    return comps[name]

def mkobj(name, bm):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    return ob

# --- receiver (stamped steel box) with the ejection port and the mag-well dimples cut in
rec, cut = comp("receiver")
box(rec, V(-0.075, -0.06, -0.40), V(0.075, 0.185, 0.52))
box(cut, V(0.04, 0.095, -0.21), V(0.12, 0.20, 0.14))                  # ejection port (right side)
for s in (1, -1):                                                      # AKM magazine-guide dimples
    c = V(0, 0.058, 0.035)                                             # below the ejection port
    loft(cut, [ring(c + X * (s * 0.067), Z, Y, 0.045, 0.02, 2, 16), ring(c + X * (s * 0.09), Z, Y, 0.045, 0.02, 2, 16)])

# --- dust cover: round-topped, ribbed, with the recoil-spring button out the back
dc, _ = comp("dustcover")
def cover_ring(z, grow=0.0, top=0.282):
    pts = []
    hw = 0.077 + grow
    bot = 0.168 + grow * 2          # ribs stop just above the cover's lower edge (no coplanar faces)
    pts += [V(hw, bot, z), V(hw, 0.235, z)]
    for i in range(1, 8):
        a = math.pi * i / 8
        pts.append(V(hw * math.cos(a), 0.235 + (top + grow - 0.235) * math.sin(a), z))
    pts += [V(-hw, 0.235, z), V(-hw, bot, z)]
    return pts
loft(dc, [cover_ring(-0.22), cover_ring(0.50)])
for i in range(6):                                                     # stiffening ribs
    z = 0.14 + i * 0.055
    loft(dc, [cover_ring(z, 0.005), cover_ring(z + 0.014, 0.005)])
cyl(dc, V(0, 0.236, 0.49), V(0, 0.236, 0.535), 0.022, 12)

# --- rear sight block, leaf with notch, slider; gas-tube retainer and lock lever
rs, rcut = comp("rearsight")
box(rs, V(-0.06, 0.168, -0.40), V(0.06, 0.262, -0.22))
box(rs, V(-0.058, 0.205, -0.465), V(0.058, 0.33, -0.395))
box(rs, V(-0.03, 0.258, -0.39), V(0.03, 0.274, -0.215))               # leaf
box(rs, V(-0.042, 0.255, -0.335), V(0.042, 0.29, -0.305))             # range slider
box(rs, V(0.042, 0.266, -0.33), V(0.058, 0.284, -0.31))               # slider button
box(rcut, V(-0.008, 0.266, -0.24), V(0.008, 0.30, -0.205))            # notch
box(rs, V(0.056, 0.215, -0.445), V(0.072, 0.31, -0.425))              # gas tube lock lever
cyl(rs, V(0.066, 0.30, -0.435), V(0.088, 0.30, -0.435), 0.013, 10)

# --- barrel, front trunnion retainer, handguard retainers
bar, _ = comp("barrel")
cyl(bar, V(0, BORE, -0.38), V(0, BORE, -1.44), 0.042, 24)
cyl(bar, V(0, BORE, -1.44), V(0, BORE, -1.47), 0.036, 24)
def hg_ring(z, bot, top, hw, n=3.0, count=20, flare=0.0):
    c = V(0, (bot + top) / 2, z)
    hh = (top - bot) / 2
    return ring(c, X, Y, hw, hh, n, count, (lambda i, x, y: (x * (1 + flare * max(0.0, y / hh)), y)) if flare else None)
ret, _ = comp("retainers")
loft(ret, [hg_ring(-0.395, -0.048, 0.176, 0.104), hg_ring(-0.445, -0.048, 0.176, 0.104)])
loft(ret, [hg_ring(-0.995, 0.012, 0.18, 0.096), hg_ring(-1.035, 0.012, 0.18, 0.096)])
box(ret, V(0.08, 0.06, -1.06), V(0.094, 0.12, -1.0))                  # front retainer latch

# --- gas tube with vent holes, gas block, front sling loop
gt, gcut = comp("gastube")
cyl(gt, V(0, 0.275, -0.42), V(0, 0.275, -1.16), 0.034, 20)
cyl(gt, V(0, 0.275, -0.86), V(0, 0.275, -0.89), 0.04, 20)
for z in (-0.925, -0.96, -0.995):
    for s in (1, -1):                       # blind vents, not tunnels (a tunnel through the solid z-fights inside)
        cyl(gcut, V(s * 0.018, 0.275, z), V(s * 0.06, 0.275, z), 0.009, 10)
gb, _ = comp("gasblock")
cyl(gb, V(0, BORE, -1.15), V(0, BORE, -1.26), 0.056, 24)
cyl(gb, V(0, 0.275, -1.15), V(0, 0.275, -1.24), 0.046, 20)
box(gb, V(-0.038, BORE, -1.245), V(0.038, 0.275, -1.155))
sweep(gb, [V(-0.04, 0.12, -1.19), V(-0.1, 0.12, -1.19), V(-0.1, 0.12, -1.23), V(-0.04, 0.12, -1.23)], 0.014, 0.012, Y)

# --- front sight: barrel ring, tower, hood ears; bayonet lug; cleaning rod
fs, _ = comp("frontsight")
cyl(fs, V(0, BORE, -1.36), V(0, BORE, -1.437), 0.06, 24)
loft(fs, [rect(V(0, 0.19, -1.405), X, Z, 0.034, 0.026), rect(V(0, 0.33, -1.405), X, Z, 0.02, 0.018)])   # tapered tower
for s in (1, -1):
    lo = rect(V(s * 0.046, 0.18, -1.405), X, Z, 0.006, 0.02)        # hood ears rise out of the barrel ring
    hi = rect(V(s * 0.04, 0.365, -1.405), X, Z, 0.005, 0.017)
    loft(fs, [lo, hi])
box(fs, V(-0.022, 0.065, -1.37), V(0.022, 0.105, -1.28))              # bayonet lug
cyl(fs, V(0, 0.085, -0.98), V(0, 0.085, -1.395), 0.01, 10)            # cleaning rod
box(fs, V(-0.022, 0.065, -1.41), V(0.022, 0.11, -1.393))              # rod head

# --- slant muzzle brake with the bore cut through
mb, mcut = comp("brake")
cyl(mb, V(0, BORE, -1.435), V(0, BORE, -1.548), 0.05, 24)
cyl(mb, V(0, BORE, -1.445), V(0, BORE, -1.455), 0.054, 24)            # rear collar
n = V(0.5, 0.15, -1).normalized()
u, v = perp(n)
p0 = V(0, BORE, -1.528)
loft(mcut, [rect(p0, u, v, 0.3, 0.3), rect(p0 + n * 0.3, u, v, 0.3, 0.3)])
cyl(mcut, V(0, BORE, -1.43), V(0, BORE, -1.6), 0.021, 16)

# --- trigger guard, trigger, selector lever, sling loop + plate on the stock, buttplate
tg, _ = comp("controls")
sweep(tg, [V(0, -0.05, 0.205), V(0, -0.12, 0.207), V(0, -0.158, 0.216), V(0, -0.178, 0.234), V(0, -0.186, 0.26), V(0, -0.186, 0.32), V(0, -0.178, 0.346), V(0, -0.158, 0.366), V(0, -0.12, 0.377), V(0, -0.075, 0.38)], 0.055, 0.014, X)
sweep(tg, [V(0, -0.055, 0.258), V(0, -0.10, 0.262), V(0, -0.13, 0.276), V(0, -0.148, 0.298)], 0.022, 0.016, X)
cyl(tg, V(0.075, 0.10, 0.40), V(0.09, 0.10, 0.40), 0.032, 16)       # selector hub
prism_x(tg, [(0.40, 0.165), (0.40, 0.075), (0.20, 0.128), (0.035, 0.135), (0.035, 0.165)], 0.076, 0.086)
box(tg, V(0.078, 0.12, 0.022), V(0.104, 0.161, 0.042))               # selector finger tab
box(tg, V(-0.082, -0.09, 0.58), V(-0.072, -0.02, 0.68))                # rear sling plate
sweep(tg, [V(-0.078, -0.055, 0.60), V(-0.115, -0.055, 0.60), V(-0.115, -0.055, 0.66), V(-0.078, -0.055, 0.66)], 0.014, 0.012, Y)

# --- stock (wood) and steel buttplate with the trapdoor seam
STOCK = [(0.49, 0.19, -0.02, 0.072), (0.60, 0.185, -0.06, 0.074), (0.80, 0.165, -0.13, 0.078),
         (1.00, 0.145, -0.20, 0.083), (1.20, 0.125, -0.27, 0.088), (1.335, 0.11, -0.32, 0.09)]
st, _ = comp("stock")
loft(st, [hg_ring(z, bot, top, hw, 2.8, 24) for z, top, bot, hw in STOCK])
bp, bcut = comp("buttplate")
z, top, bot, hw = STOCK[-1]
c = (top + bot) / 2
loft(bp, [hg_ring(1.33, bot - 0.004, top + 0.004, hw + 0.003, 2.8, 24), hg_ring(1.356, bot - 0.004, top + 0.004, hw + 0.003, 2.8, 24)])
for lo, hi in [((-0.045, -0.215), (0.045, -0.209)), ((-0.045, -0.01), (0.045, -0.004)),      # trapdoor seam: bars
               ((-0.045, -0.2085), (-0.039, -0.0105)), ((0.039, -0.2085), (0.045, -0.0105))]:  # that don't overlap
    box(bcut, V(lo[0], lo[1], 1.35), V(hi[0], hi[1], 1.37))

# --- handguards (wood): lower with AKM palm flare, upper over the gas tube
LOWER = [(-0.43, -0.04, 0.168, 0.098), (-0.50, -0.04, 0.17, 0.104), (-0.58, -0.035, 0.175, 0.11),
         (-0.66, -0.03, 0.178, 0.112), (-0.76, -0.02, 0.178, 0.112), (-0.86, -0.005, 0.175, 0.106),
         (-0.94, 0.01, 0.17, 0.096), (-1.0, 0.02, 0.168, 0.09)]
lh, _ = comp("lowerhg")
loft(lh, [hg_ring(z, bot, top, hw, 3.0, 24, flare=0.07) for z, bot, top, hw in LOWER])
uh, _ = comp("upperhg")
loft(uh, [hg_ring(z, 0.205, 0.335, hw, 2.3, 20) for z, hw in [(-0.46, 0.064), (-0.5, 0.068), (-0.82, 0.068), (-0.86, 0.064)]])

# --- pistol grip (bakelite): slanted, with the long side grooves
gr, _ = comp("grip")
def grip_ring(t):
    y = -0.04 - 0.36 * t
    zc = 0.42 + 0.11 * t
    hd = 0.074 + 0.012 * t + 0.008 * math.sin(math.pi * t)
    hwg = 0.046 + 0.006 * math.sin(math.pi * t)
    def groove(i, x, yy):                       # ribs along the sides, not on the front/back strap
        if abs(x) > hwg * 0.75 and i % 2: x *= 0.93
        return x, yy
    return ring(V(0, y, zc), X, Z, hwg, hd, 3.2, 40, groove)
loft(gr, [grip_ring(t / 8) for t in range(9)])

# --- the worn bright bits: rivets, pins, screws, front sight post, mag release
wn, _ = comp("worn")
for s in (1, -1):
    for y, z in [(0.03, -0.37), (0.10, -0.37), (0.03, -0.31), (0.12, 0.48), (0.04, 0.48), (0.02, 0.22), (0.045, 0.30)]:
        cyl(wn, V(s * 0.073, y, z), V(s * 0.081, y, z), 0.011, 8)
cyl(wn, V(0.086, 0.10, 0.40), V(0.096, 0.10, 0.40), 0.016, 12)       # selector screw
cyl(wn, V(0, 0.32, -1.405), V(0, 0.355, -1.405), 0.007, 8)          # front sight post
for y in (0.06, -0.26):
    cyl(wn, V(0, y, 1.35), V(0, y, 1.363), 0.012, 10)                 # buttplate screws
cyl(wn, V(0, -0.398, 0.53), V(0, -0.408, 0.53), 0.02, 12)            # grip screw
sweep(wn, [V(0, -0.05, 0.18), V(0, -0.10, 0.18), V(0, -0.125, 0.16)], 0.045, 0.012, X)   # mag release paddle

# --- magazine: curved 30-rounder, longitudinal ribs, floorplate, rear locking lug
mg, _ = comp("magazine")
T, Bm, SAG = V(0, 0.0, 0.045), V(0, -0.66, -0.16), 0.05
chord = (Bm - T).normalized()
bulge = V(0, chord.z, -chord.y)                     # perpendicular to the chord, toward the back
if bulge.z < 0: bulge = -bulge
def mag_pt(t): return T.lerp(Bm, t) + bulge * (4 * SAG * t * (1 - t))
def mag_frame(t):
    tan = (mag_pt(min(t + 0.01, 1)) - mag_pt(max(t - 0.01, 0))).normalized()
    back = X.cross(tan).normalized()
    if back.z < 0: back = -back
    return tan, back
MAG_HW = 0.058
def mag_hd(t): return 0.10 + 0.02 * t
mag_rings = []
for i in range(13):
    t = i / 12
    tan, back = mag_frame(t)
    mag_rings.append(ring(mag_pt(t), X, back, MAG_HW, mag_hd(t), 5.0, 24))
loft(mg, mag_rings)
for s in (1, -1):
    for off in (-0.062, 0.0, 0.062):
        strips = []
        for i in range(11):
            t = 0.12 + 0.76 * i / 10
            tan, back = mag_frame(t)
            c = mag_pt(t) + back * off * (mag_hd(t) / 0.11) + X * s * (MAG_HW + 0.002)
            strips.append(rect(c, X, back, 0.006, 0.007))
        loft(mg, strips)
tan, back = mag_frame(1.0)
base = mag_pt(1.0)
loft(mg, [ring(base - tan * 0.012, X, back, MAG_HW + 0.008, mag_hd(1) + 0.012, 5.0, 24),
          ring(base + tan * 0.014, X, back, MAG_HW + 0.008, mag_hd(1) + 0.012, 5.0, 24)])
tan0, back0 = mag_frame(0.12)
lug = mag_pt(0.12) + back0 * (mag_hd(0.12) + 0.012)
box(mg, lug - V(0.03, 0.02, 0.013), lug + V(0.03, 0.02, 0.013))
MAGBASE = base + tan * 0.014

# --- bolt carrier + charging handle (the "Slide": runs back SlideTravel studs on each shot)
sl, _ = comp("slide")
box(sl, V(-0.04, 0.10, -0.25), V(0.055, 0.165, 0.25))
box(sl, V(0.055, 0.135, -0.19), V(0.10, 0.16, -0.16))
ku, kv = perp(X)
loft(sl, [ring(V(x, 0.15, -0.175), ku, kv, r, r, 2, 16) for x, r in [(0.095, 0.022), (0.148, 0.022), (0.156, 0.019), (0.161, 0.012)]])
KNOB = V(0.155, 0.152, -0.175)

# ---------- make objects, apply the cuts ----------
dg = bpy.context.evaluated_depsgraph_get
# bevel width per component, sized to the part: thin stampings (guard, trigger, selector) and tiny bits get none,
# because a bevel wider than half a part's thickness clamps into degenerate, z-fighting slivers
BEVEL = {"receiver": 0.005, "dustcover": 0.004, "rearsight": 0.003, "barrel": 0.003, "retainers": 0.004,
         "gastube": 0.0, "gasblock": 0.004, "frontsight": 0.003, "brake": 0.003, "buttplate": 0.0,
         "stock": 0.008, "lowerhg": 0.008, "upperhg": 0.006, "magazine": 0.003, "slide": 0.003}
def bake(ob):   # evaluate the modifier stack into the mesh, then weld and drop degenerate faces
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg()))
    ob.modifiers.clear()
    ob.data = me
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
objs = {}
for name, (bm, cutbm) in comps.items():
    ob = mkobj(name, bm)
    cutter = None
    if len(cutbm.verts):
        cutter = mkobj(name + "_cut", cutbm)
        m = ob.modifiers.new("cut", "BOOLEAN")
        m.operation, m.solver, m.object = "DIFFERENCE", "EXACT", cutter
        if hasattr(m, "use_self"): m.use_self = True
        if hasattr(m, "use_hole_tolerant"): m.use_hole_tolerant = True
    if BEVEL.get(name):
        bv = ob.modifiers.new("Bevel", "BEVEL")
        bv.width, bv.segments, bv.limit_method, bv.angle_limit = BEVEL[name], 2, "ANGLE", math.radians(30)
        bv.use_clamp_overlap, bv.miter_outer = True, "MITER_ARC"
    if ob.modifiers: bake(ob)
    if cutter: bpy.data.objects.remove(cutter)
    objs[name] = ob

GROUPS = {   # final MeshPart: (components, colour for the review render, bevel width)
    "AK_Steel": (["receiver", "dustcover", "rearsight", "barrel", "retainers", "gastube", "gasblock", "frontsight",
                  "brake", "controls", "buttplate"], (0.035, 0.035, 0.04), 0.005),
    "AK_Worn": (["worn"], (0.25, 0.24, 0.22), 0.0),
    "AK_Wood": (["stock", "lowerhg", "upperhg"], (0.30, 0.10, 0.04), 0.008),
    "AK_Grip": (["grip"], (0.12, 0.04, 0.025), 0.0),
    "Magazine": (["magazine"], (0.05, 0.05, 0.055), 0.004),
    "Slide": (["slide"], (0.15, 0.15, 0.16), 0.004),
}
final = {}
for gname, (parts, col, bw) in GROUPS.items():
    obs = [objs[p] for p in parts]
    with bpy.context.temp_override(active_object=obs[0], selected_editable_objects=obs, object=obs[0]):
        if len(obs) > 1: bpy.ops.object.join()
    ob = obs[0]
    ob.name = ob.data.name = gname
    ob.data.shade_smooth()
    bm = bmesh.new(); bm.from_mesh(ob.data)
    sh = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > math.radians(35)]
    for e in sh: e.smooth = False
    bm.to_mesh(ob.data); bm.free()
    wn_ = ob.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
    wn_.mode, wn_.keep_sharp, wn_.weight = "FACE_AREA", True, 50
    ob.data.materials.clear()
    mat = bpy.data.materials.new("M_" + gname)
    mat.diffuse_color = (*col, 1)
    mat.use_nodes = True
    p = mat.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Metallic"].default_value = 0.0 if gname in ("AK_Wood", "AK_Grip") else 0.85
    p.inputs["Roughness"].default_value = 0.55 if gname != "AK_Worn" else 0.35
    ob.data.materials.append(mat)
    try:   # one UV set (Roblox wants one, even untextured)
        bpy.context.view_layer.objects.active = ob
        for o in bpy.context.view_layer.objects: o.select_set(o == ob)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
        bpy.ops.object.mode_set(mode="OBJECT")
    except Exception as ex:
        print("[ak] uv failed", gname, ex)
    final[gname] = ob

# ---------- report, save, export ----------
info = {}
d = dg()
for gname, ob in final.items():
    ev = ob.evaluated_get(d)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    pts = [R(ob.matrix_world @ v.co) for v in me.vertices]
    lo = V(min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))
    hi = V(max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))
    info[gname] = {"tris": len(me.loop_triangles), "min": list(lo), "max": list(hi),
                   "center": list((lo + hi) / 2), "size": list(hi - lo)}
    ev.to_mesh_clear()
info["_attachments"] = {"MagBase": list(MAGBASE), "SlideRear": list(KNOB)}
bpy.ops.object.select_all(action="DESELECT")
for ob in final.values(): ob.select_set(True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "ak47.blend"))
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "AK47_Mesh.glb"), export_format="GLB", use_selection=True,
                          export_apply=True, export_yup=True)
with open(os.path.join(OUT, "ak47_parts.json"), "w") as fh: json.dump(info, fh, indent=1)
print("[ak] " + json.dumps({k: v.get("tris") for k, v in info.items() if not k.startswith("_")}))
print("[ak] total tris", sum(v["tris"] for k, v in info.items() if not k.startswith("_")))
