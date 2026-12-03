import bpy
OUT = r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\cz\crit"
MM = 205.9 / 0.8793774247169495
dg = bpy.context.evaluated_depsgraph_get()
tris = {}
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    e = o.evaluated_get(dg); m = e.to_mesh(); mw = o.matrix_world
    vs = [mw @ v.co for v in m.vertices]; m.calc_loop_triangles()
    tris[o.name] = [tuple(vs[i] for i in t.vertices) for t in m.loop_triangles]
    e.to_mesh_clear()
def cut(name, axis, c):
    pts = []
    for tri in tris[name]:
        for p, q in ((tri[0], tri[1]), (tri[1], tri[2]), (tri[2], tri[0])):
            if (p[axis] - c) * (q[axis] - c) < 0:
                t = (c - p[axis]) / (q[axis] - p[axis]); pts.append(p.lerp(q, t))
    return pts
L = []
# trigger/guard: vertical slices across length, rows below dust cover
for s in [86, 92, 105, 110, 115, 120, 128, 133]:
    y = 0.44 - s / MM
    L.append(f"== station {s} mm (frame rows z<30) ==")
    pts = cut('CZ_Frame', 1, y)
    zs = sorted(set(round(p.z * MM) for p in pts if p.z * MM < 30))
    for z in zs:
        b = [p.x * MM for p in pts if round(p.z * MM) == z]
        L.append(f"  z={z:4d} x {min(b):6.1f}..{max(b):6.1f} w={max(b)-min(b):5.1f}")
# horizontal slices through the grip: front-to-back profile of grips (x vs y)
for zmm in [10, -10, -30, -50]:
    z = zmm / MM
    L.append(f"== horizontal z={zmm} mm: Grips x-extent by length position ==")
    pts = cut('Grips', 2, z)
    ys = sorted(set(round(p.y * MM) for p in pts))
    for yy in ys[::2]:
        b = [p.x * MM for p in pts if round(p.y * MM) == yy]
        L.append(f"  from-muzzle={(0.44*MM - yy):6.1f} x {min(b):6.1f}..{max(b):6.1f}")
open(OUT + r"\sections2.txt", "w").write("\n".join(L))
