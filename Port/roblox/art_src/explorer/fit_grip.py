# Fit the explorer's right hand round the CZ 75's grip (the UAL pistol fist is a loose fist for a fatter gun).
#  1. Move the gun in the hand (its turn stays: the bore is on the aim line) so the palm, the thumb's base and the
#     fingers' first bones rest on the grip without sinking in.
#  2. Curl each gripping finger joint by joint, from the knuckle out, until that bone touches the grip.
#  3. The index lies along the frame above the trigger guard; the thumb along the frame's left side.
# Writes <out>.json: { "move": [x,y,z] (Frame studs, the gun's move in the hand), "rel": [12], "pose": {bone: quat} }.
# Run: blender -b explorer_new.blend --python fit_grip.py -- <UAL glb> <out prefix> <rel 12>
import bpy, sys, os, json, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index("--") + 1:]
UAL, OUT, REL = args[0], args[1], [float(x) for x in args[2].split(",")]
rig, body, gun, S = gk.setup(UAL)
gk.place(rig, gun, REL, S)
log = lambda *a: print("[fit]", *a, flush=True)

# the gun in Frame coords (studs)
dg = bpy.context.evaluated_depsgraph_get()
verts, polys = [], []
for o in gun:
    me = o.evaluated_get(dg).to_mesh()
    M = Matrix(o["model_mw"])
    base = len(verts)
    verts += [gk.GUN_SCALE * (gk.A @ (M @ v.co)) for v in me.vertices]
    polys += [[base + i for i in p.vertices] for p in me.polygons]
    o.evaluated_get(dg).to_mesh_clear()
bvh = BVHTree.FromPolygons(verts, polys)
def sd(p):
    loc, n, i, d = bvh.find_nearest(p)
    return d if (p - loc).dot(n) >= 0 else -d

F = lambda p: gk.to_frame(rig, REL, S, p)
def seg(name):
    a, b = gk.bone_seg(rig, name)
    return F(a), F(b)
RAD = {}
for f in gk.FINGERS:
    for i in (1, 2, 3):
        n = f"DEF-{f}.0{i}.R"
        RAD[n] = gk.finger_radius(rig, body, n) * S
def cap_gap(name, t=Vector(), n=7):
    a, b = seg(name)
    return min(sd(a + (b - a) * (k / (n - 1)) - t) for k in range(n)) - RAD[name]
palm = [F(p) for p in gk.body_verts(rig, body, "DEF-hand.R")]
def palm_gap(t):
    return min(sd(p - t) for p in palm)

# 1. the gun's move in the hand
CONTACT = ["DEF-f_middle.01.R", "DEF-f_ring.01.R", "DEF-f_pinky.01.R", "DEF-thumb.01.R"]
caps = {n: seg(n) for n in CONTACT}
def cost(t):
    gaps = [palm_gap(t)]
    for n, (a, b) in caps.items():
        gaps.append(min(sd(a + (b - a) * (k / 6) - t) for k in range(7)) - RAD[n])
    pen = sum(min(0, g) ** 2 for g in gaps)
    gap = sum(max(0, g) ** 2 for g in gaps)
    return 200 * pen + gap, gaps
best = (1e9, Vector(), None)
for step, span in ((0.01, 0.12), (0.003, 0.015), (0.001, 0.004)):
    c0 = best[1].copy()
    k = int(round(span / step))
    for i in range(-k, k + 1):
        for j in range(-k, k + 1):
            for l in range(-k, k + 1):
                t = c0 + Vector((i, j, l)) * step
                c, g = cost(t)
                if c < best[0]: best = (c, t, g)
T = best[1]
log("move %s  gaps(mm) palm/mid/ring/pinky/thumb: %s" % (tuple(round(x, 4) for x in T), [round(g / S * 1000, 1) for g in best[2]]))
# from here the hand is moved by -T in Frame space instead of the gun by +T: REL' = REL * T(T)
R = Matrix(((REL[3], REL[4], REL[5]), (REL[6], REL[7], REL[8]), (REL[9], REL[10], REL[11])))
tr = Vector(REL[:3]) + R @ T
REL2 = [tr.x, tr.y, tr.z] + REL[3:]
F = lambda p: gk.to_frame(rig, REL2, S, p)
gk.place(rig, gun, REL2, S)

# 2./3. joint by joint: turn about the bone's own hinge (local X; spread is local Z) to the angle that touches
def rotate(pb, axis, ang):
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = pb.rotation_quaternion @ Quaternion(axis, ang)
    bpy.context.view_layer.update()
def bend(name):
    pb = rig.pose.bones[name]
    a = (rig.matrix_world @ pb.parent.matrix).to_3x3() @ Vector((0, 1, 0))
    b = (rig.matrix_world @ pb.matrix).to_3x3() @ Vector((0, 1, 0))
    return math.degrees(a.angle(b))
def touch(name, axis=Vector((1, 0, 0)), lo=-40, hi=70, check=None, limit=(0, 105)):
    """turn the bone about axis to where its capsule (and its children's) just touch the gun, inside the joint's range"""
    pb = rig.pose.bones[name]
    q0 = pb.rotation_quaternion.copy() if pb.rotation_mode == "QUATERNION" else pb.matrix_basis.to_quaternion()
    pb.rotation_mode = "QUATERNION"
    check = check or [name]
    best = None
    for d in range(lo, hi + 1):
        pb.rotation_quaternion = q0 @ Quaternion(axis, math.radians(d))
        bpy.context.view_layer.update()
        if not (limit[0] <= bend(name) <= limit[1]): continue
        g = min(cap_gap(n) for n in check)
        score = abs(g) + (10 * -g if g < 0 else 0)   # touching; sinking in costs ten times a gap
        if best is None or score < best[0]: best = (score, d, g)
    pb.rotation_quaternion = q0 @ Quaternion(axis, math.radians(best[1]))
    bpy.context.view_layer.update()
    log("%-18s turn %+3d deg  bend %5.1f  gap %+.1f mm" % (name, best[1], bend(name), best[2] / S * 1000))

def chain(f): return [f"DEF-{f}.0{i}.R" for i in (1, 2, 3)]
def score(g): return abs(g) + (10 * -g if g < 0 else 0)
def touch_pair(n2, n3, lim2=(0, 110), lim3=(5, 80)):
    """the middle and end joints together: both bones touching, the end joint bending about half the middle's
    (how real finger joints move together), nothing sunk in"""
    p2, p3 = rig.pose.bones[n2], rig.pose.bones[n3]
    for p in (p2, p3): p.rotation_mode = "QUATERNION"
    q2, q3 = p2.rotation_quaternion.copy(), p3.rotation_quaternion.copy()
    X = Vector((1, 0, 0))
    best = None
    for d2 in range(-60, 61, 3):
        p2.rotation_quaternion = q2 @ Quaternion(X, math.radians(d2)); bpy.context.view_layer.update()
        b2 = bend(n2)
        if not (lim2[0] <= b2 <= lim2[1]): continue
        for d3 in range(-60, 61, 3):
            p3.rotation_quaternion = q3 @ Quaternion(X, math.radians(d3)); bpy.context.view_layer.update()
            b3 = bend(n3)
            if not (lim3[0] <= b3 <= lim3[1]): continue
            g2, g3 = cap_gap(n2), cap_gap(n3)
            s = score(g2) + score(g3) + 0.0001 * abs(b3 - 0.55 * b2)
            if best is None or s < best[0]: best = (s, d2, d3, g2, g3)
        p3.rotation_quaternion = q3
    p2.rotation_quaternion = q2 @ Quaternion(X, math.radians(best[1]))
    p3.rotation_quaternion = q3 @ Quaternion(X, math.radians(best[2]))
    bpy.context.view_layer.update()
    log("%-18s + .03  turns %+d %+d  bends %.0f %.0f  gaps %+.1f %+.1f mm" % (n2, best[1], best[2], bend(n2), bend(n3), best[3] / S * 1000, best[4] / S * 1000))
for f in ("f_middle", "f_ring", "f_pinky"):
    c = chain(f)
    touch(c[0], check=[c[0]], lo=-10, hi=40, limit=(0, 110))   # the knuckle closes from the clip's bend, barely opens
    touch_pair(c[1], c[2])
# index along the frame above the guard: nearly straight, its root spread in until it lies on the frame's side
ix = chain("f_index")
for n, target in ((ix[1], 12), (ix[2], 8)):   # the middle and end joints opened to a resting finger's bend
    pb = rig.pose.bones[n]
    pb.rotation_mode = "QUATERNION"
    q0 = pb.rotation_quaternion.copy()
    def at(d):
        pb.rotation_quaternion = q0 @ Quaternion(Vector((1, 0, 0)), math.radians(d)); bpy.context.view_layer.update()
        return abs(bend(n) - target)
    d = min(range(-80, 21), key=at)
    at(d)
    log("%-18s turn %+3d deg  bend %.1f" % (n, d, bend(n)))
touch(ix[0], axis=Vector((0, 0, 1)), lo=-35, hi=35, check=ix, limit=(0, 60))
touch(ix[0], check=ix, lo=-25, hi=25, limit=(0, 60))
# thumb along the frame's left side
th = chain("thumb")
# its root turned (both ways) so the thumb points forward along the frame below the slide and rests on it
p1 = rig.pose.bones[th[0]]
p1.rotation_mode = "QUATERNION"
q1 = p1.rotation_quaternion.copy()
best = None
for dx in range(-45, 46, 3):
    for dz in range(-45, 46, 3):
        p1.rotation_quaternion = q1 @ Quaternion(Vector((1, 0, 0)), math.radians(dx)) @ Quaternion(Vector((0, 0, 1)), math.radians(dz))
        bpy.context.view_layer.update()
        a, b = seg(th[2])
        fwd = (b - a).normalized().dot(Vector((0, 0, -1)))       # the thumb's end toward the muzzle
        top = max(seg(n)[1].y for n in th)                        # nothing above the slide's bottom edge
        g = [cap_gap(n) for n in th]
        s = sum(score(x) for x in g[1:]) + 10 * max(0, -g[0]) + 0.01 * (1 - fwd) + 10 * max(0, top - 0.14)
        if best is None or s < best[0]: best = (s, dx, dz, g, fwd)
p1.rotation_quaternion = q1 @ Quaternion(Vector((1, 0, 0)), math.radians(best[1])) @ Quaternion(Vector((0, 0, 1)), math.radians(best[2]))
bpy.context.view_layer.update()
log("thumb root turns %+d %+d  forward %.2f  gaps %s" % (best[1], best[2], best[4], [round(x / S * 1000, 1) for x in best[3]]))
touch_pair(th[1], th[2], lim2=(0, 60), lim3=(0, 70))

log("final gaps (mm):")
for f in gk.FINGERS:
    log("  ", f, [round(cap_gap(n) / S * 1000, 1) for n in chain(f)], "bends", [round(bend(n)) for n in chain(f)])
log("  palm", round(min(sd(F(p) - Vector()) for p in [x for x in gk.body_verts(rig, body, "DEF-hand.R")]) / S * 1000, 1))
pose = {}
for f in gk.FINGERS:
    for n in chain(f):
        pb = rig.pose.bones[n]
        q = pb.rotation_quaternion if pb.rotation_mode == "QUATERNION" else pb.matrix_basis.to_quaternion()
        pose[n] = list(q)
json.dump({"move": list(T), "rel": REL2, "pose": pose}, open(OUT + ".json", "w"), indent=1)
log("wrote", OUT + ".json", "REL2", ",".join("%.6f" % x for x in REL2))
