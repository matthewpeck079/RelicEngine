# Where do two objects' faces z-fight? Prints clusters in Roblox Frame space. Run: ... -- ObjA ObjB
import bpy, bmesh, sys
from collections import Counter
from mathutils.bvhtree import BVHTree
a, b = sys.argv[sys.argv.index("--") + 1:][:2]
dg = bpy.context.evaluated_depsgraph_get()
def tris(name):
    ob = bpy.data.objects[name]; me = ob.evaluated_get(dg).to_mesh()
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces); bm.transform(ob.matrix_world)
    return bm
A, Bm = tris(a), tris(b)
bvh = BVHTree.FromBMesh(Bm)
Bm.faces.ensure_lookup_table()
R = lambda v: (round(v.x, 3), round(v.z, 3), round(-v.y, 3))
out = Counter()
for f in A.faces:
    c = f.calc_center_median()
    for _, _, j, _ in bvh.find_nearest_range(c, 0.001):
        if j is not None and f.normal.dot(Bm.faces[j].normal) > 0.999: out[(R(c), tuple(round(x, 2) for x in f.normal))] += 1
print("[loc2]", sorted(out.items())[:40])
