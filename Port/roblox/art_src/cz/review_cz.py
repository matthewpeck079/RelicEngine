# Shaded review renders of cz75.blend: left side, right side, 3/4 front-left, 3/4 rear-right, top, muzzle end.
# Run: blender -b cz75.blend --python review_cz.py -- <out prefix>
import bpy, sys
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type = "STUDIO", "MATERIAL"
sh.show_cavity, sh.cavity_type, sh.cavity_ridge_factor, sh.cavity_valley_factor = True, "BOTH", 1.0, 1.0
sh.show_specular_highlight = True
sh.background_type, sh.background_color = "VIEWPORT", (0.92, 0.92, 0.92)
sc.view_settings.view_transform = "Standard"
for m in bpy.data.materials:                      # brighten the blued steel a little so form reads in the review
    m.diffuse_color = tuple(min(1, c * 3.0) for c in m.diffuse_color[:3]) + (1,)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
def shot(name, pos, at, res, ortho=None, lens=50):
    cam.location = Vector(pos)
    cam.rotation_euler = (Vector(at) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.data.type = "ORTHO" if ortho else "PERSP"
    if ortho: cam.data.ortho_scale = ortho
    cam.data.lens = lens
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = f"{out}_{name}.png"
    bpy.ops.render.render(write_still=True)
    print("[review]", sc.render.filepath)
B = lambda x, y, z: (x, -z, y)
C = (0, -0.02, 0.0)
shot("left", B(-4, C[1], 0), B(0, C[1], 0), (1500, 1050), ortho=1.0)
shot("right", B(4, C[1], 0), B(0, C[1], 0), (1500, 1050), ortho=1.0)
shot("q_front", B(-0.7, 0.4, -1.2), B(0, 0.05, -0.05), (1400, 1000))
shot("q_rear", B(0.8, 0.45, 1.1), B(0, 0.0, 0.1), (1400, 1000))
shot("top", B(0, 4, 0), B(0, 0, 0), (1500, 400), ortho=1.0)
shot("end", B(0, 0.1, -4), B(0, 0.1, 0), (700, 900), ortho=0.7)
