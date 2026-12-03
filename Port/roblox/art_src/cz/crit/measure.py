import bpy, bmesh, math
from mathutils import Vector
OUT = r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\cz\crit"
MM = 205.9 / 0.8793774247169495
dg = bpy.context.evaluated_depsgraph_get()
objs = [o for o in bpy.data.objects if o.type == 'MESH' and o.visible_get()]
lines = ["objects: " + ", ".join(o.name for o in objs)]
tris = {}
for o in objs:
    e = o.evaluated_get(dg); m = e.to_mesh(); mw = o.matrix_world
    vs = [mw @ v.co for v in m.vertices]
    m.calc_loop_triangles()
    tris[o.name] = [(vs[t.vertices[0]], vs[t.vertices[1]], vs[t.vertices[2]]) for t in m.loop_triangles]
    e.to_mesh_clear()

def section(name, z):
    pts = []
    for a, b, c in tris[name]:
        for p, q in ((a, b), (b, c), (c, a)):
            if (p.y - z) * (q.y - z) < 0:
                t = (z - p.y) / (q.y - p.y); pts.append(p.lerp(q, t))
    return pts

# vertical: y; length: z (muzzle at -0.44); lateral: x
for z_mm in [15, 30, 45, 55, 65, 80, 100, 125, 150, 165, 180, 192, 200]:
    z = 0.44 - z_mm / MM
    lines.append(f"\n== station {z_mm} mm from muzzle ==")
    for name in tris:
        pts = section(name, z)
        if not pts: continue
        ys = [p.z for p in pts]
        lines.append(f" {name}: y {min(ys)*MM:.1f}..{max(ys)*MM:.1f} mm")
        lo = min(ys); hi = max(ys); step = 2.0 / MM
        y = hi
        while y >= lo:
            band = [p.x for p in pts if abs(p.z - y) < step / 2]
            if band:
                lines.append(f"   y={y*MM:7.1f} x {min(band)*MM:6.1f}..{max(band)*MM:6.1f} w={ (max(band)-min(band))*MM:5.1f}")
            y -= step
open(OUT + r"\sections.txt", "w").write("\n".join(lines))

# ortho renders
sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'
sc.display.shading.show_cavity = True
sc.display.shading.show_object_outline = True
sc.render.resolution_x = 1600; sc.render.resolution_y = 900
cam_data = bpy.data.cameras.new("critcam"); cam_data.type = 'ORTHO'
cam = bpy.data.objects.new("critcam", cam_data); sc.collection.objects.link(cam); sc.camera = cam
def shot(loc, rot, scale, name, rx=1600, ry=900):
    sc.render.resolution_x = rx; sc.render.resolution_y = ry
    cam.location = loc; cam.rotation_euler = rot; cam_data.ortho_scale = scale
    sc.render.filepath = OUT + "\\" + name + ".png"
    bpy.ops.render.render(write_still=True)
shot((0, 0, 3), (0, 0, math.radians(90)), 0.95, "o_top")          # looking down -y
shot((0, -3, 0.1), (math.radians(90), 0, 0), 0.7, "o_rear", 900, 1000)               # from +z (rear)
shot((0, 3, 0.1), (math.radians(90), 0, math.radians(180)), 0.7, "o_front", 900, 1000)

