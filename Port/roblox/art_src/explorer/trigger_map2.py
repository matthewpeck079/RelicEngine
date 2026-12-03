# ASCII side map (z across, y down) of the AKM's centre slice round the trigger, in Frame studs, to find the trigger.
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import akkit as ak
from mathutils import Matrix
rig, body, gun = ak.setup()
pts = []
for o in gun:
    M = Matrix(o["model_mw"])
    tag = o.name[3] if o.name.startswith("AK_") else o.name[0]
    for v in o.data.vertices:
        p = ak.GUN_SCALE * (ak.A @ (M @ v.co))
        if abs(p.x) < 0.03 and -0.16 < p.y < 0.12 and 0.05 < p.z < 0.45: pts.append((p, tag))
Z0, Z1, Y0, Y1, D = 0.05, 0.45, 0.12, -0.16, 0.007
rows = []
for yi in range(int((Y0 - Y1) / D)):
    y = Y0 - yi * D
    row = ""
    for zi in range(int((Z1 - Z0) / D)):
        z = Z0 + zi * D
        hit = [t for p, t in pts if z <= p.z < z + D and y - D < p.y <= y]
        row += hit[0] if hit else "."
    rows.append("%+.2f %s" % (y, row))
print("[map] z from %.2f to %.2f, step %.2f (S=steel W=wood G=grip M=mag)" % (Z0, Z1, D))
for r in rows: print("[map]", r)

