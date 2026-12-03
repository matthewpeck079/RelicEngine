# The right hand's anatomical axes in the AK's Frame space, as placed in play: knuckle row (index -> pinky root),
# hand axis (wrist -> middle root), palm normal (out of the palm). Run like ak_probe.py with <relR 12>.
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gripkit as gk, akkit as ak
from mathutils import Vector
rel = [float(x) for x in sys.argv[sys.argv.index("--") + 1].split(",")]
rig, body, gun = ak.setup()
for side in ("R",):
    F = lambda p: ak.to_frame(rig, side, rel, p)
    w = F(rig.matrix_world @ rig.pose.bones["DEF-hand." + side].head)
    i1, m1, p1 = (F(gk.bone_seg(rig, f"DEF-{f}.01.{side}")[0]) for f in ("f_index", "f_middle", "f_pinky"))
    k = (p1 - i1).normalized()
    f = (m1 - w).normalized()
    n = k.cross(f).normalized()
    tip = F(gk.bone_seg(rig, f"DEF-f_middle.03.{side}")[1])
    if (tip - m1).dot(n) < 0: n = -n          # out of the palm = the side the fingers curl to
    r = lambda v: tuple(round(x, 3) for x in v)
    print("[axes] wrist", r(w), "knuckles", r(i1), r(m1), r(p1))
    print("[axes] knuckle row", r(k), " hand axis", r(f), " palm normal", r(n))
