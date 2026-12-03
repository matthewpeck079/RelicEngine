import bpy
MM = 205.9 / 0.8793774247169495
dg = bpy.context.evaluated_depsgraph_get()
o = bpy.data.objects['CZ_Frame']; e = o.evaluated_get(dg); m = e.to_mesh(); mw = o.matrix_world
vs = [mw @ v.co for v in m.vertices]; m.calc_loop_triangles()
out = []
for zmm in [-15, -40]:
    z = zmm / MM; pts = []
    for t in m.loop_triangles:
        a, b, c = (vs[i] for i in t.vertices)
        for p, q in ((a, b), (b, c), (c, a)):
            if (p.z - z) * (q.z - z) < 0:
                k = (z - p.z) / (q.z - p.z); pts.append(p.lerp(q, k))
    out.append(f"== frame horizontal z={zmm} ==")
    for yy in sorted(set(round((0.44 - p.y) * MM) for p in pts)):
        bb = [p.x * MM for p in pts if round((0.44 - p.y) * MM) == yy]
        out.append(f"  from-muzzle={yy:4d} x {min(bb):6.1f}..{max(bb):6.1f}")
open(r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\cz\crit\sections3.txt", "w").write("\n".join(out))
