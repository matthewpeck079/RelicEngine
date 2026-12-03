# ASCII cross-sections (x across, y down) of the AKM in Frame studs: at the handguard (left hand) and at the grip's top /
# stock wrist (right thumb). Run: blender -b explorer_rifle.blend --python section_map.py
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import akkit as ak
from mathutils import Matrix
rig, body, gun = ak.setup()
pts = []
for o in gun:
    M = Matrix(o["model_mw"])
    tag = o.name[3] if o.name.startswith("AK_") else o.name[0]
    pts += [(ak.GUN_SCALE * (ak.A @ (M @ v.co)), tag) for v in o.data.vertices]
def section(z0, z1, label, y0=0.2, y1=-0.3, x0=-0.12, x1=0.12, d=0.01):
    print("[sec] %s  z %.2f..%.2f  (x %.2f -> %.2f, step %.2f)" % (label, z0, z1, x0, x1, d))
    sel = [(p, t) for p, t in pts if z0 <= p.z <= z1]
    y = y0
    while y > y1:
        row, x = "", x0
        while x < x1:
            hit = [t for p, t in sel if x <= p.x < x + d and y - d < p.y <= y]
            row += hit[0] if hit else ("|" if abs(x) < d / 2 else ".")
            x += d
        print("[sec] %+.2f %s" % (y, row))
        y -= d
section(-0.36, -0.28, "handguard (left hand)")
section(0.38, 0.62, "grip top / stock wrist (right thumb)", y0=0.12, y1=-0.12)
