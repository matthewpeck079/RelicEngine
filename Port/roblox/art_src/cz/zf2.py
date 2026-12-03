import bpy, bmesh
from mathutils.bvhtree import BVHTree
S = 0.88 / 1413.5; K = 0.88 / 206
dg = bpy.context.evaluated_depsgraph_get()
ob = bpy.data.objects["CZ_Frame"]; bm = bmesh.new(); bm.from_object(ob, dg); bm.transform(ob.matrix_world)
bmesh.ops.triangulate(bm, faces=bm.faces); bm.faces.ensure_lookup_table()
t = BVHTree.FromBMesh(bm)
seen = set()
for fa in bm.faces:
    c = fa.calc_center_median(); va = set(v.index for v in fa.verts)
    for _, _, j, _ in t.find_nearest_range(c, 0.001):
        if j is None or j == fa.index: continue
        fb = bm.faces[j]
        if va & set(v.index for v in fb.verts): continue
        if fa.normal.dot(fb.normal) > 0.999:
            k = (round(1469.5 - (-c.y + 0.44) / S, -1), round(175 + (0.23 - c.z) / S, -1), round(c.x / K, 1), tuple(round(x, 1) for x in fa.normal))
            if k not in seen: seen.add(k); print("[zf] u v xmm n", k)
