# Shaded review renders of akm.blend: side (framed like the photo), 3/4 front, 3/4 rear, top, muzzle end.
# Run: blender -b akm.blend --python review_akm.py -- <out prefix>
import bpy, sys
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
S = 2.904 / 1934.0
Z = lambda u: -1.548 + (1995.5 - u) * S
Yv = lambda v: 0.155 + (187.5 - v) * S
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light, sh.color_type = "STUDIO", "MATERIAL"
sh.show_cavity, sh.cavity_type, sh.cavity_ridge_factor, sh.cavity_valley_factor = True, "BOTH", 1.0, 1.0
sh.show_specular_highlight = True
sh.background_type, sh.background_color = "VIEWPORT", (0.92, 0.92, 0.92)
sc.view_settings.view_transform = "Standard"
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
B = lambda x, y, z: (x, -z, y)      # Roblox frame -> Blender
shot("side", B(6, Yv(343.5), Z(1025)), B(0, Yv(343.5), Z(1025)), (2050, 687), ortho=2050 * S)
shot("top", B(0, 6, Z(1025)), B(0, 0, Z(1025)), (2050, 400), ortho=2050 * S)
shot("q_front", B(0.9, 0.45, -1.9), B(0, 0.08, -0.9), (1400, 900))
shot("q_rear", B(-0.9, 0.45, 1.6), B(0, 0.0, 0.5), (1400, 900))
shot("receiver", B(0.55, 0.2, -0.05), B(0, 0.08, 0.15), (1400, 900))
shot("end", B(0, 0.12, -4), B(0, 0.0, 0), (900, 900), ortho=0.9)
