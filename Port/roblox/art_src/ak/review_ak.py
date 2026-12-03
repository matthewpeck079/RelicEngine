# Close-up review renders of ak47.blend: workbench, material colours, cavity on (small details read by their edges).
# Run: blender -b ak47.blend --python review_ak.py -- <out prefix>
import bpy, sys, math
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type = "STUDIO", "MATERIAL"
sh.show_cavity, sh.cavity_type = True, "BOTH"
sh.show_specular_highlight = True
sc.world = sc.world or bpy.data.worlds.new("W")
sc.render.film_transparent = False
sh.background_type = "VIEWPORT"
sh.background_color = (0.55, 0.53, 0.5)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(cam)
sc.camera = cam
VIEWS = {   # name: (camera position, look-at, lens mm, resolution)  Blender space: muzzle +Y, up +Z, right +X
    "right": ((3.2, 0.05, 0.05), (0, 0.05, 0.0), 50, (1600, 700)),
    "left": ((-3.2, 0.05, 0.05), (0, 0.05, 0.0), 50, (1600, 700)),
    "receiver": ((0.75, -0.35, 0.35), (0.0, 0.0, 0.05), 50, (1400, 1000)),
    "front": ((0.55, 1.95, 0.35), (0.0, 1.25, 0.2), 50, (1400, 1000)),
    "rear": ((-0.6, -1.9, 0.25), (0.0, -1.0, -0.05), 50, (1400, 1000)),
}
for name, (pos, at, lens, res) in VIEWS.items():
    cam.location = Vector(pos)
    cam.rotation_euler = (Vector(at) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = f"{out}_{name}.png"
    bpy.ops.render.render(write_still=True)
    print("[review]", sc.render.filepath)
