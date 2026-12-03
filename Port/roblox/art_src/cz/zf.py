import bpy, bmesh
from mathutils.bvhtree import BVHTree
S = 0.88 / 1413.5
dg = bpy.context.evaluated_depsgraph_get()
def tree(n):
    ob = bpy.data.objects[n]; bm = bmesh.new(); bm.from_object(ob, dg); bm.transform(ob.matrix_world)
    bmesh.ops.triangulate(bm, faces=bm.faces); bm.faces.ensure_lookup_table(); return bm, BVHTree.FromBMesh(bm)
a, ta = tree("CZ_Frame"); b, tb = tree("Slide")
seen = set()
for fa in a.faces:
    c = fa.calc_center_median()
    hit = tb.find_nearest(c, 0.001)
    if hit[0] is not None and fa.normal.dot(hit[1]) > 0.99:
        u = round(1469.5 - (-c.y + 0.44) / S, -1); v = round(175 + (0.23 - c.z) / S, -1)
        k = (u, v, tuple(round(x, 1) for x in fa.normal))
        if k not in seen: seen.add(k); print("[zf] u", u, "v", v, "n", k[2])
