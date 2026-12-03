# Where are AK_Steel's z-fighting tris, open edges and non-manifold edges? Prints clusters in Roblox Frame space.
import bpy, bmesh, sys
from collections import Counter
from mathutils.bvhtree import BVHTree
name = sys.argv[sys.argv.index("--") + 1]
ob = bpy.data.objects[name]
me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces)
bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
R = lambda v: (round(v.x, 2), round(v.z, 2), round(-v.y, 2))
verts = [v.co.copy() for v in bm.verts]
tris = [[v.index for v in f.verts] for f in bm.faces]
norms = [f.normal.copy() for f in bm.faces]
bvh = BVHTree.FromPolygons(verts, tris, epsilon=0.0)
zf = Counter()
for ti, f in enumerate(bm.faces):
    c = f.calc_center_median()
    for _, _, tj, _ in bvh.find_nearest_range(c, 0.001):
        if tj is None or tj == ti or set(tris[ti]) & set(tris[tj]): continue
        if norms[ti].dot(norms[tj]) > 0.999: zf[R(c)] += 1
print("[loc] zfight", sorted(zf.items())[:60])
print("[loc] boundary", Counter(R((e.verts[0].co + e.verts[1].co) / 2) for e in bm.edges if len(e.link_faces) == 1).most_common(40))
print("[loc] nonmanifold", Counter(R((e.verts[0].co + e.verts[1].co) / 2) for e in bm.edges if len(e.link_faces) > 2).most_common(20))
print("[loc] wire", [R(e.verts[0].co) for e in bm.edges if not e.link_faces])
