# The AKM's steel mesh split into islands; prints the small ones under the receiver (trigger, guard) in Frame studs.
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import akkit as ak
from mathutils import Matrix, Vector
rig, body, gun = ak.setup()
o = next(g for g in gun if g.name.startswith("AK_Steel"))
M = Matrix(o["model_mw"])
me = o.data
P = [ak.GUN_SCALE * (ak.A @ (M @ v.co)) for v in me.vertices]
par = list(range(len(P)))
def find(i):
    while par[i] != i:
        par[i] = par[par[i]]; i = par[i]
    return i
for e in me.edges:
    a, b = find(e.vertices[0]), find(e.vertices[1])
    if a != b: par[a] = b
isl = {}
for i in range(len(P)): isl.setdefault(find(i), []).append(i)
for k, vs in isl.items():
    lo = Vector((min(P[i].x for i in vs), min(P[i].y for i in vs), min(P[i].z for i in vs)))
    hi = Vector((max(P[i].x for i in vs), max(P[i].y for i in vs), max(P[i].z for i in vs)))
    if hi.z > 0.05 and lo.z < 0.4 and lo.y < 0.0 and hi.y < 0.06 and (hi - lo).length < 0.4:
        print("[isl] n=%4d  x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f" % (len(vs), lo.x, hi.x, lo.y, hi.y, lo.z, hi.z))
