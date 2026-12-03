# The right index onto the AKM's trigger: everything else as in <fit json>; the index's three joints searched so the
# finger lies across the trigger's front face (the trigger in the crease of its middle/end bone), resting on it, and
# nothing of the finger sunk into the gun. Writes <out>.json like fit_ak.py.
# Run: blender -b explorer_rifle.blend --python fit_trigger.py -- <fit json> <out prefix>
import bpy, sys, os, json, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk, akkit as ak
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

FIT, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
data = json.load(open(FIT))
rig, body, gun = ak.setup()
for n, q in data["pose"].items():
    rig.pose.bones[n].rotation_mode = "QUATERNION"; rig.pose.bones[n].rotation_quaternion = Quaternion(q)
bpy.context.view_layer.update()
S = ak.S
log = lambda *a: print("[trig]", *a, flush=True)
rel = data["rel"]["R"]
F = lambda p: ak.to_frame(rig, "R", rel, p)

dg = bpy.context.evaluated_depsgraph_get()
trees, trig = [], []
for o in gun:
    me = o.evaluated_get(dg).to_mesh()
    M = Matrix(o["model_mw"])
    vs = [ak.GUN_SCALE * (ak.A @ (M @ v.co)) for v in me.vertices]
    trees.append(BVHTree.FromPolygons(vs, [list(p.vertices) for p in me.polygons]))
    o.evaluated_get(dg).to_mesh_clear()
    if o.name.startswith("AK_Steel"):     # the trigger blade: the thin steel under the receiver (trigger_islands.py)
        trig = [v for v in vs if abs(v.x) < 0.009 and -0.032 < v.y < 0.038 and 0.217 < v.z < 0.265]
def sd(p):
    best = 9.0
    for t in trees:
        loc, n, i, d = t.find_nearest(p)
        if loc is None: continue
        best = min(best, d if (p - loc).dot(n) >= 0 else -d)
    return best
log("trigger verts", len(trig), "front z %.3f" % min(v.z for v in trig))

IDX = [f"DEF-f_index.0{i}.R" for i in (1, 2, 3)]
RAD = {n: gk.finger_radius(rig, body, n) * S for n in IDX}
pbs = [rig.pose.bones[n] for n in IDX]
q0 = [pb.rotation_quaternion.copy() for pb in pbs]
X, Z = Vector((1, 0, 0)), Vector((0, 0, 1))
def bend(name):
    pb = rig.pose.bones[name]
    a = (rig.matrix_world @ pb.parent.matrix).to_3x3() @ Vector((0, 1, 0))
    b = (rig.matrix_world @ pb.matrix).to_3x3() @ Vector((0, 1, 0))
    return math.degrees(a.angle(b))
def pose(mx, mz, p2, p3):
    pbs[0].rotation_quaternion = q0[0] @ Quaternion(X, math.radians(mx)) @ Quaternion(Z, math.radians(mz))
    pbs[1].rotation_quaternion = q0[1] @ Quaternion(X, math.radians(p2))
    pbs[2].rotation_quaternion = q0[2] @ Quaternion(X, math.radians(p3))
    bpy.context.view_layer.update()
def segs():
    return [(n, F(a), F(b)) for n, (a, b) in ((n, gk.bone_seg(rig, n)) for n in IDX)]
def evaluate():
    sg = segs()
    sunk, trig_gap, front = 0.0, 9.0, 0.0
    for n, a, b in sg:
        for k in range(7):
            p = a + (b - a) * (k / 6)
            g = sd(p) - RAD[n]
            if g < 0: sunk += g * g
            if n != IDX[0]:
                for v in trig[::2]:
                    d = (v - p).length - RAD[n]
                    if d < trig_gap: trig_gap, front = d, v.z - p.z   # front > 0: the finger is in front of the trigger
    return sunk, trig_gap, front
def cost(state):
    sunk, tg, front = evaluate()
    b = [bend(n) for n in IDX]
    c = 400 * sunk + 40 * tg * tg + (0 if front > 0 else 40 * front * front)
    c += 0.000002 * ((b[2] - 0.6 * b[1]) ** 2)     # end joint about 0.6 of the middle (tendon coupling)
    if b[2] > b[1] + 5 or b[1] > 105 or b[2] > 80: c += 1.0
    return c, (sunk, tg, front, b)
best = None
for mx in range(-80, 41, 6):
    for mz in range(-45, 46, 5):
        for p2 in range(-40, 81, 10):
            p3 = int(0.6 * p2)
            pose(mx, mz, p2, p3)
            c, info = cost(None)
            if best is None or c < best[0]: best = (c, (mx, mz, p2, p3), info)
log("coarse", best[1], "sunk %.2e gap %.1f mm front %.1f mm bends %s" % (best[2][0], best[2][1] / S * 1000, best[2][2] / S * 1000, [round(x) for x in best[2][3]]))
for step in (3, 1):
    s0 = best[1]
    for dx in (-2, -1, 0, 1, 2):
        for dz in (-2, -1, 0, 1, 2):
            for d2 in (-2, -1, 0, 1, 2):
                for d3 in (-2, -1, 0, 1, 2):
                    s = (s0[0] + dx * step, s0[1] + dz * step, s0[2] + d2 * step, s0[3] + d3 * step)
                    pose(*s)
                    c, info = cost(None)
                    if c < best[0]: best = (c, s, info)
pose(*best[1])
c, (sunk, tg, front, b) = cost(None)
log("final turns", best[1], "sunk %.2e  trigger gap %.1f mm  in front %.1f mm  bends %s" % (sunk, tg / S * 1000, front / S * 1000, [round(x) for x in b]))
for n, a, bb in segs():
    g = min(sd(a + (bb - a) * (k / 6)) for k in range(7)) - RAD[n]
    log("  ", n, "head", tuple(round(x, 3) for x in a), "tail", tuple(round(x, 3) for x in bb), "gap %.1f mm" % (g / S * 1000))
for n in IDX: data["pose"][n] = list(rig.pose.bones[n].rotation_quaternion)
json.dump(data, open(OUT + ".json", "w"), indent=1)
log("wrote", OUT + ".json")

