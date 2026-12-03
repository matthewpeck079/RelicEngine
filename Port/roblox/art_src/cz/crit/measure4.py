import bpy
MM = 205.9 / 0.8793774247169495
dg = bpy.context.evaluated_depsgraph_get()
def cutx(name, xc):
    o = bpy.data.objects[name]; e = o.evaluated_get(dg); m = e.to_mesh(); mw = o.matrix_world
    vs = [mw @ v.co for v in m.vertices]; m.calc_loop_triangles(); pts = []
    for t in m.loop_triangles:
        a, b, c = (vs[i] for i in t.vertices)
        for p, q in ((a, b), (b, c), (c, a)):
            if (p.x - xc) * (q.x - xc) < 0:
                k = (xc - p.x) / (q.x - p.x); pts.append(p.lerp(q, k))
    return [((0.44 - p.y) * MM, p.z * MM) for p in pts]
out = []
for xc in (0.0, 0.0213):   # centre plane and 5 mm off centre
    s = cutx('Slide', xc)
    out.append(f"== slide top z along length, x={xc*MM:.1f}mm (1 mm bins) ==")
    row = []
    for L in range(20, 186, 3):
        zs = [z for (l, z) in s if abs(l - L) < 0.5]
        if zs: row.append(f"{L}:{max(zs):.2f}")
    out.append(" ".join(row))
f = cutx('CZ_Frame', 0.0)
out.append("== frame dust cover underside z (40..80 mm) ==")
out.append(" ".join(f"{L}:{min(z for (l,z) in f if abs(l-L)<0.5):.2f}" for L in range(40, 82, 2) if any(abs(l-L)<0.5 for (l,z) in f)))
out.append("== front strap: min length-from-muzzle of frame per height z ==")
row = []
for Z in range(-55, 0, 3):
    ls = [l for (l, z) in f if abs(z - Z) < 0.5 and l > 130]
    if ls: row.append(f"{Z}:{min(ls):.2f}")
out.append(" ".join(row))
open(r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\cz\crit\long.txt", "w").write("\n".join(out))
