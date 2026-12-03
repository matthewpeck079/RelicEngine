# Render the rig's meshes at one frame from the side and the front (workbench). Run: ... -- <frame> <out prefix>
import bpy, sys
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
fr, out = int(a[0]), a[1]
sc = bpy.context.scene
sc.frame_set(fr)
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light, sc.display.shading.color_type = "STUDIO", "OBJECT"
sc.display.shading.background_type, sc.display.shading.background_color = "VIEWPORT", (0.9, 0.9, 0.9)
sc.render.resolution_x, sc.render.resolution_y = 700, 900
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
dg = bpy.context.evaluated_depsgraph_get()
pts = [o.matrix_world @ v.co for o in meshes for v in o.evaluated_get(dg).data.vertices]
mid = sum(pts, Vector()) / len(pts)
h = max(p.z for p in pts) - min(p.z for p in pts)
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type, cam.data.ortho_scale = "ORTHO", h * 1.25
for name, d in {"side": Vector((1, 0, 0)), "front": Vector((0, -1, 0)), "q": Vector((0.8, -0.8, 0.35)).normalized()}.items():
    cam.location = mid + d * 5
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = f"{out}_{name}.png"
    bpy.ops.render.render(write_still=True)
print("[pose] done", fr)
