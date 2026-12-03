# Fit the explorer's hands round the AKM, as fit_grip.py did for the CZ 75:
#  1. move the gun against each hand (Frame studs) so the palm and the fingers' first bones rest on it, nothing sunk in;
#     MocapBody's RIFLE_GRIP / RIFLE_FORE (where each fist's knuckles go) take the move: new = old - move
#  2. curl each finger joint by joint, from the knuckle out, until that bone touches the gun
#  right hand: middle/ring/pinky round the pistol grip, index straight along the receiver, thumb round the grip
#  left hand: all four fingers curled round the handguard, the thumb on its other side
# Writes <out>.json: { "move": {R: [..], L: [..]}, "rel": {R: [12], L: [12]}, "pose": {bone: quat} }.
# Run: blender -b explorer_rifle.blend --python fit_ak.py -- <out prefix> <relR 12> <relL 12>
import bpy, sys, os, json, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk, akkit as ak
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
REL = {"R": [float(x) for x in args[1].split(",")], "L": [float(x) for x in args[2].split(",")]}
rig, body, gun = ak.setup()
S = ak.S
log = lambda *a: print("[fitak]", *a, flush=True)

# the gun in Frame coords (studs), one tree per part: the parts overlap, so the union's signed distance is the min
dg = bpy.context.evaluated_depsgraph_get()
trees = []
for o in gun:
    me = o.evaluated_get(dg).to_mesh()
    M = Matrix(o["model_mw"])
    vs = [ak.GUN_SCALE * (ak.A @ (M @ v.co)) for v in me.vertices]
    trees.append(BVHTree.FromPolygons(vs, [list(p.vertices) for p in me.polygons]))
    o.evaluated_get(dg).to_mesh_clear()
def sd(p):
    best = 9.0
    for t in trees:
        loc, n, i, d = t.find_nearest(p)
        if loc is None: continue
        best = min(best, d if (p - loc).dot(n) >= 0 else -d)
    return best

def chain(f, side): return [f"DEF-{f}.0{i}.{side}" for i in (1, 2, 3)]
def score(g): return abs(g) + (10 * -g if g < 0 else 0)   # touching; sinking in costs ten times a gap
def bend(name):
    pb = rig.pose.bones[name]
    a = (rig.matrix_world @ pb.parent.matrix).to_3x3() @ Vector((0, 1, 0))
    b = (rig.matrix_world @ pb.matrix).to_3x3() @ Vector((0, 1, 0))
    return math.degrees(a.angle(b))
X, Z = Vector((1, 0, 0)), Vector((0, 0, 1))
result = {"move": {}, "rel": {}, "pose": {}}

# MocapBody's rifle constants (Frame studs) and its basis(): -Z along d, up as near the gun's up as d allows
GRIP0 = Vector((0, -0.12, 0.47)) * 0.855
FORE0 = Vector((0, 0.02, -0.5)) * 0.855
LINE0 = Vector((0, 0.14, -0.97)).normalized()
def basis(d):
    up = Vector((0, 1, 0)) - d * d.y
    up.normalize()
    m = Matrix((d.cross(up), up, -d)).transposed()
    return m.to_4x4()
def rel_m(rel): return gk.rel_matrix(rel, 1.0)            # in studs
def rel_list(m): return [m[0][3], m[1][3], m[2][3]] + [m[i][j] for i in range(3) for j in range(3)]
def line_of(a, b):                                         # yaw about the gun's up, then pitch about its right
    return (Matrix.Rotation(b, 3, "X") @ Matrix.Rotation(a, 3, "Y") @ LINE0).normalized()
def rel_right(a, b, grip):
    """the gun in the right hand's frame for a new RIFLE_LINE (angles a, b off today's) and RIFLE_GRIP"""
    Q = basis(LINE0) @ basis(line_of(a, b)).inverted()
    return rel_m(REL["R"]) @ Matrix.Translation(GRIP0) @ Q @ Matrix.Translation(-grip), Q

# right hand: the gun's turn and place in the fist, from the hand's rigid points only (palm, the four knuckles, the
# thumb's root), so the fingers' clip curl doesn't matter yet: knuckles just off the grip, palm on it, nothing sunk in
side = "R"
# (the clip's own fist is a rifle-idle fist that doesn't fit this grip: the hand is placed by its anatomy instead,
#  palm on the grip's right panel, the knuckle row along the front strap, then the fingers are closed round it)
KN = [f"DEF-{f}.01.R" for f in ("f_index", "f_middle", "f_ring", "f_pinky")]
RADR = {n: gk.finger_radius(rig, body, n) * S for n in KN}
heads = {n: gk.bone_seg(rig, n)[0] for n in KN}
def palm_split(side):
    """the hand's vertices split into the palm's side (out of the palm = toward where the fingers curl) and the back"""
    vs = gk.body_verts(rig, body, "DEF-hand." + side)
    w = rig.matrix_world @ rig.pose.bones["DEF-hand." + side].head
    i, m, p = (gk.bone_seg(rig, f"DEF-{f}.01.{side}")[0] for f in ("f_index", "f_middle", "f_pinky"))
    n = (p - i).cross(m - w).normalized()
    if (gk.bone_seg(rig, f"DEF-f_middle.03.{side}")[1] - m).dot(n) < 0: n = -n
    c = sum(vs, Vector()) / len(vs)
    return [v for v in vs if (v - c).dot(n) > 0.004], [v for v in vs if (v - c).dot(n) <= 0.004]
palmw, backw = palm_split("R")
palmw = palmw[::max(1, len(palmw) // 50)]
NP = len(palmw)
palmw += backw[::max(1, len(backw) // 30)]       # the back of the hand only has to stay out of the gun
log("palm-side verts", NP, "back", len(palmw) - NP)
# the pistol grip's long axis (down), from its mesh: the principal axis of its vertices
go = next(o for o in gun if o.name.startswith("AK_Grip"))
gv = [ak.GUN_SCALE * (ak.A @ (Matrix(go["model_mw"]) @ v.co)) for v in go.data.vertices]
gc = sum(gv, Vector()) / len(gv)
C3 = Matrix(((0, 0, 0), (0, 0, 0), (0, 0, 0)))
for v in gv:
    d = v - gc
    for i in range(3):
        for j in range(3): C3[i][j] += d[i] * d[j]
GAX = Vector((0, -1, 0))
for _ in range(50): GAX = (C3 @ GAX).normalized()
if GAX.y > 0: GAX = -GAX
log("grip axis (down)", tuple(round(v, 3) for v in GAX), "rake %.1f deg" % math.degrees(math.atan2(GAX.z, -GAX.y)))
def hand_pts(m):
    """the rigid hand points in Frame coords for the gun at m (gun in hand frame, studs)"""
    Hm = ak.hand_world(rig, "R")
    f = lambda p: S * ((Hm @ Matrix.Translation(Vector(m.translation) / S) @ m.to_3x3().to_4x4()).inverted() @ p)
    return {n: f(p) for n, p in heads.items()}, [f(p) for p in palmw]
steel = trees[[i for i, o in enumerate(gun) if o.name.startswith("AK_Steel")][0]]
def sd_steel(p):
    loc, n, i, d = steel.find_nearest(p)
    return d if (p - loc).dot(n) >= 0 else -d
FWD = Vector((0, -GAX.z, GAX.y))          # across the grip, toward its front strap (perpendicular to its axis)
assert FWD.z < 0
YAW, PITCH = math.radians(-10.5), math.radians(20.0)   # the tilt that wrapped the hand right (fit5): frozen
def placed(grip):
    m, _ = rel_right(YAW, PITCH, grip)
    return hand_pts(m)
def report(grip):
    hp, pp = placed(grip)
    ps = [sd(p) for p in pp]
    return ("knuckle gaps %s  palm %.1f  deepest %.1f  steel %.1f mm" % (
        [round((sd(hp[n]) - RADR[n]) / S * 1000, 1) for n in KN], min(ps[:NP]) / S * 1000, min(ps) / S * 1000,
        min(sd_steel(p) for p in pp + list(hp.values())) / S * 1000))
grip = Vector((0.0519, -0.2007, 0.3519))  # fit5's place
log("R fit5 place:", report(grip))
# the place across the grip's section, hard limits: knuckles on its right (x > 0) and in front of its centre line
def costP(g, hard=True):
    hp, pp = placed(g)
    for n in KN:
        if hard and (hp[n].x <= 0 or (hp[n] - gc).dot(FWD) <= 0): return 1e9
    ps = [sd(p) for p in pp]
    gaps = [sd(hp[n]) - RADR[n] for n in KN] + [min(ps[:NP])]
    return sum(g * g if g > 0 else 200 * g * g for g in gaps) + 200 * sum(min(0, s) ** 2 for s in ps)
side_ax = Vector((1, 0, 0))
def across(grip, k, step=0.002, hard=True):
    best = (costP(grip, hard), grip)
    for i in range(-k, k + 1):
        for j in range(-k, k + 1):
            g = grip + side_ax * (step * i) + FWD * (step * j)
            c = costP(g, hard)
            if c < best[0]: best = (c, g)
    return best
# 1. slide the hand straight up the grip (the gun point under the knuckles moves up its axis) until it meets the
#    receiver or the pinky's knuckle is back on the grip (1 cm above its bottom)
BOTTOM = min(v.y for v in gv)
for i in range(60):
    hp, pp = placed(grip)
    if hp[KN[3]].y >= BOTTOM + 0.027: break
    hp, pp = placed(grip - GAX * 0.002)
    if min(sd_steel(p) for p in pp + list(hp.values())) < 0.003: break
    grip = grip - GAX * 0.002
log("R slid up %.3f studs:" % (i * 0.002), report(grip))
# 2. nudge it across the section (a few mm at most) to take the palm out of the grip
best = across(grip, 5, hard=False)
grip = best[1]
log("R polished:", report(grip), "cost", best[0])
mR, QR = rel_right(YAW, PITCH, grip)
LINE1, GRIP1 = line_of(YAW, PITCH), grip
log("R RIFLE_GRIP %s  RIFLE_LINE %s" % (tuple(round(v, 4) for v in GRIP1), tuple(round(v, 4) for v in LINE1)))
REL["R"] = rel_list(mR)
# the left hand keeps today's turn against the gun (MocapBody turns it from a carry on the old line): REL["L"] as measured
result["line"] = list(LINE1)
pose0 = {n: list(rig.pose.bones[n].rotation_quaternion) for f in gk.FINGERS for s in "RL" for n in chain(f, s)}
json.dump({"rel": dict(REL), "pose": pose0}, open(OUT + "_placed.json", "w"), indent=1)
if os.environ.get("AK_PLACE_ONLY"): sys.exit(0)

for side in ("R", "L"):
    rel = REL[side]
    F = lambda p, rel=rel: ak.to_frame(rig, side, rel, p)
    RAD = {n: gk.finger_radius(rig, body, n) * S for f in gk.FINGERS for n in chain(f, side)}
    def seg(name):
        a, b = gk.bone_seg(rig, name)
        return F(a), F(b)
    def cap_gap(name, t=Vector()):
        a, b = seg(name)
        return min(sd(a + (b - a) * (k / 6) - t) for k in range(7)) - RAD[name]
    pw, bw = palm_split(side)
    palm = [F(p) for p in pw[::max(1, len(pw) // 50)]]
    back = [F(p) for p in bw[::max(1, len(bw) // 30)]]

    # 1. the gun's move against this hand
    contact = [chain(f, side)[0] for f in (("f_middle", "f_ring", "f_pinky", "thumb") if side == "R" else ("f_index", "f_middle", "f_ring", "f_pinky"))]
    caps = {n: seg(n) for n in contact}
    def cost(t):
        ps = [sd(p - t) for p in palm]
        gaps = [min(ps)]
        for n, (a, b) in caps.items():
            gaps.append(min(sd(a + (b - a) * (k / 6) - t) for k in range(7)) - RAD[n])
        sunk = sum(min(0, s) ** 2 for s in ps) + sum(min(0, sd(p - t)) ** 2 for p in back)
        return 200 * (sum(min(0, g) ** 2 for g in gaps) + sunk) + sum(max(0, g) ** 2 for g in gaps), gaps
    best = (1e9, Vector(), None)
    for step, span in (((0.01, 0.10), (0.003, 0.015), (0.001, 0.004)) if side == "L" else ()):   # the right hand is placed above
        c0 = best[1].copy()
        k = int(round(span / step))
        for i in range(-k, k + 1):
            for j in range(-k, k + 1):
                for l in range(-k, k + 1):
                    t = c0 + Vector((i, j, l)) * step
                    c, g = cost(t)
                    if c < best[0]: best = (c, t, g)
    if best[2] is None: best = (0, Vector(), cost(Vector())[1])
    T = best[1]
    log(side, "move %s  gaps(mm) palm+%s: %s" % (tuple(round(x, 4) for x in T), contact, [round(g / S * 1000, 1) for g in best[2]]))
    # from here the hand moves by -T in Frame space instead of the gun by +T
    R3 = Matrix(((rel[3], rel[4], rel[5]), (rel[6], rel[7], rel[8]), (rel[9], rel[10], rel[11])))
    tr = Vector(rel[:3]) + R3 @ T
    rel2 = [tr.x, tr.y, tr.z] + rel[3:]
    F = lambda p, rel=rel2: ak.to_frame(rig, side, rel, p)

    def touch(name, axis=X, lo=-40, hi=70, check=None, limit=(0, 110)):
        pb = rig.pose.bones[name]
        pb.rotation_mode = "QUATERNION"
        q0 = pb.rotation_quaternion.copy()
        check = check or [name]
        bst = None
        for d in range(lo, hi + 1):
            pb.rotation_quaternion = q0 @ Quaternion(axis, math.radians(d)); bpy.context.view_layer.update()
            if not (limit[0] <= bend(name) <= limit[1]): continue
            g = min(cap_gap(n) for n in check)
            if bst is None or score(g) < bst[0]: bst = (score(g), d, g)
        pb.rotation_quaternion = q0 @ Quaternion(axis, math.radians(bst[1])); bpy.context.view_layer.update()
        log("%-18s turn %+3d  bend %5.1f  gap %+.1f mm" % (name, bst[1], bend(name), bst[2] / S * 1000))
    def touch_pair(n2, n3, lim2=(0, 110), lim3=(5, 80)):
        p2, p3 = rig.pose.bones[n2], rig.pose.bones[n3]
        for p in (p2, p3): p.rotation_mode = "QUATERNION"
        q2, q3 = p2.rotation_quaternion.copy(), p3.rotation_quaternion.copy()
        bst = None
        for d2 in range(-60, 61, 3):
            p2.rotation_quaternion = q2 @ Quaternion(X, math.radians(d2)); bpy.context.view_layer.update()
            b2 = bend(n2)
            if not (lim2[0] <= b2 <= lim2[1]): continue
            for d3 in range(-60, 61, 3):
                p3.rotation_quaternion = q3 @ Quaternion(X, math.radians(d3)); bpy.context.view_layer.update()
                b3 = bend(n3)
                if not (lim3[0] <= b3 <= lim3[1]): continue
                if "thumb" not in n3 and b3 > b2 + 5: continue   # a finger's end joint never bends past its middle
                g2, g3 = cap_gap(n2), cap_gap(n3)
                s = score(g2) + score(g3) + 0.0001 * abs(b3 - 0.55 * b2)
                if bst is None or s < bst[0]: bst = (s, d2, d3, g2, g3)
            p3.rotation_quaternion = q3
        p2.rotation_quaternion = q2 @ Quaternion(X, math.radians(bst[1]))
        p3.rotation_quaternion = q3 @ Quaternion(X, math.radians(bst[2]))
        bpy.context.view_layer.update()
        log("%-18s + .03  bends %.0f %.0f  gaps %+.1f %+.1f mm" % (n2, bend(n2), bend(n3), bst[3] / S * 1000, bst[4] / S * 1000))

    # 2. the gripping fingers, knuckle then the outer two joints together
    for f in ("f_index", "f_middle", "f_ring", "f_pinky"):   # the right index closes on the trigger
        c = chain(f, side)
        touch(c[0], check=[c[0]], lo=-40, hi=40)
        touch_pair(c[1], c[2])
    # the thumb: its root turned (both ways) so it rests on the gun pointing forward, then its joints closed
    th = chain("thumb", side)
    p1 = rig.pose.bones[th[0]]; p1.rotation_mode = "QUATERNION"
    q1 = p1.rotation_quaternion.copy()
    bst = None
    for dx in range(-45, 46, 3):
        for dz in range(-45, 46, 3):
            p1.rotation_quaternion = q1 @ Quaternion(X, math.radians(dx)) @ Quaternion(Z, math.radians(dz))
            bpy.context.view_layer.update()
            a, b = seg(th[2])
            fwd = (b - a).normalized().dot(Vector((0, 0, -1)))
            g = [cap_gap(n) for n in th]
            s = sum(score(x) for x in g[1:]) + 10 * max(0, -g[0]) + 0.01 * (1 - fwd)
            if bst is None or s < bst[0]: bst = (s, dx, dz, g, fwd)
    p1.rotation_quaternion = q1 @ Quaternion(X, math.radians(bst[1])) @ Quaternion(Z, math.radians(bst[2]))
    bpy.context.view_layer.update()
    log("thumb root turns %+d %+d  forward %.2f" % (bst[1], bst[2], bst[4]))
    touch_pair(th[1], th[2], lim2=(0, 60), lim3=(0, 70))

    log(side, "final gaps (mm):")
    for f in gk.FINGERS:
        log("  ", f, [round(cap_gap(n) / S * 1000, 1) for n in chain(f, side)], "bends", [round(bend(n)) for n in chain(f, side)])
    pal = [F(p) for p in gk.body_verts(rig, body, "DEF-hand." + side)]
    log("   palm", round(min(sd(p) for p in pal) / S * 1000, 1))
    fist = sum((F(gk.bone_seg(rig, chain(f, side)[0])[0]) for f in ("f_index", "f_middle", "f_ring", "f_pinky")), Vector()) / 4
    log("   knuckle centroid in Frame (the new RIFLE_%s)" % ("GRIP" if side == "R" else "FORE"), tuple(round(x, 4) for x in fist))
    result["move"][side] = list(T)
    result["rel"][side] = rel2
    result["fist"] = result.get("fist", {}); result["fist"][side] = list(fist)
    for f in gk.FINGERS:
        for n in chain(f, side):
            result["pose"][n] = list(rig.pose.bones[n].rotation_quaternion)
json.dump(result, open(OUT + ".json", "w"), indent=1)
log("wrote", OUT + ".json")
