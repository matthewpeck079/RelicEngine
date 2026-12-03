# How far the body's front surface is in front of the right shoulder joint (DEF-upper_arm.R head), in studs, on the
# rifle_hold pose: where the rifle's pocket must be for the stock to sit on the body instead of in it.
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import akkit as ak
from mathutils import Vector
from mathutils.bvhtree import BVHTree
rig, body, gun = ak.setup()
dg = bpy.context.evaluated_depsgraph_get()
trees = [BVHTree.FromObject(o, dg) for o in body]   # each in the object's own space
mws = [o.matrix_world for o in body]
P = lambda n: rig.matrix_world @ rig.pose.bones[n].head
shR, shL = P("DEF-upper_arm.R"), P("DEF-upper_arm.L")
right = shR - shL; right.z = 0; right.normalize()      # Blender: Z up
fwd = Vector((0, 0, 1)).cross(right)                     # up x right = forward
# which way is the front? the hand bones are in front of the shoulders in this pose
if (P("DEF-hand.R") - shR).dot(fwd) < 0: fwd = -fwd
S = ak.S
for inn, down in ((0.12, 0.10), (0.12, 0.20), (0.06, 0.10), (0.20, 0.10), (0.12, 0.0)):
    o = shR - right * (inn / S) - Vector((0, 0, down / S))
    best = None
    for t, mw in zip(trees, mws):
        inv = mw.inverted()
        start = o + fwd * 1.0
        loc, n, i, d = t.ray_cast(inv @ start, (inv.to_3x3() @ -fwd).normalized(), 2.0)
        if loc is not None:
            ahead = ((mw @ loc) - o).dot(fwd) * S
            best = ahead if best is None else max(best, ahead)
    print("[chest] in %.2f down %.2f: front surface %s studs ahead" % (inn, down, "miss" if best is None else "%.3f" % best))
