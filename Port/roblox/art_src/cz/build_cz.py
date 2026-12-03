# CZ 75 for Roblox, built against "CZ 75.jpg" (Land68, CC0, Wikimedia), the left side mirrored so the muzzle points right.
# Every part's side outline is sampled from the photo's silhouette; cross-sections use real CZ 75 widths (mm * K).
# Units: studs in the CZ75 Frame space (+X right, +Y up, -Z muzzle). Size: the game's existing 0.88-stud pistol.
# Left-side controls (slide stop, safety, mag release) sit at -X. Run: blender -b --python build_cz.py -- <cz_ref.png> <out>
import bpy, math, json, sys, os
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from refkit import *
import refkit

REF, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
img = bpy.data.images.load(REF); W, H = img.size
M = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[::-1, :, 3] >= 0.5
S = 0.88 / 1413.5                 # studs per pixel (photo u 56..1469.5 = the game pistol's 0.88 studs)
K = 0.88 / 206.0                  # studs per real mm (CZ 75: 206 mm long)
init(M, S, K, lambda u: -0.44 + (1469.5 - u) * S, lambda v: 0.23 + (175 - v) * S)
V_BORE = 140

# ---------- slide (moves on SlideWeld) ----------
sl, slcut = comp("slide")
# rear: 24 mm, its lower edge runs ~2 mm down inside the frame rails; from 67 mm behind the muzzle a block 1.5 mm
# wider whose seam drops to 17.5 mm below the top; ahead of the dust cover the nose, its lower half standing proud
sprof = colprof(178, 1004, 66, 170, 8, 7) + colprof(1010, 1198, 66, 199, 6, 3) + colprof(1204, 1468, 66, 296, 6, 3)
col_loft(sl, sprof, lambda u: 24 * K if u < 1007 else 25.5 * K, sec_rbox(0.55, 0.08, 5))
col_loft(sl, colprof(1212, 1464, 171, 296, 6, 3), lambda u: 26.5 * K, sec_rbox(0.15, 0.3, 4))
for u in range(250, 452, 13):                                  # 16 rear serrations, both sides, 0.8 mm deep
    for s in (1, -1):
        pbox(slcut, u, u + 5, 70, 160, s * 11.2 * K, s * 14 * K)
pbox(slcut, 700, 890, 60, 126, -2 * K, 14 * K)                 # ejection port, right side over the chamber
cyl(slcut, V(0, Yv(V_BORE), Z(1455)), V(0, Yv(V_BORE), Z(1480)), 7.6 * K, 24)        # bushing round the barrel crown
br, brcut = comp("barrel")                                     # barrel: crown just inside the slide face, chamber hood in the port
cyl(br, V(0, Yv(V_BORE), Z(1250)), V(0, Yv(V_BORE), Z(1465)), 7 * K, 24)
cyl(brcut, V(0, Yv(V_BORE), Z(1380)), V(0, Yv(V_BORE), Z(1480)), 4.5 * K, 16)
pbox(br, 704, 886, 77, 140, -7 * K, 7 * K)
cyl(slcut, V(0, Yv(250), Z(1446)), V(0, Yv(250), Z(1480)), 3.6 * K, 12)              # recoil guide rod tunnel
fs, _ = comp("frontsight")
col_loft(fs, colprof(1362, 1430, 30, 84, 3, 1), lambda u: 3.5 * K, sec_rbox(0.3, 0.05))
rs, rscut = comp("rearsight")
col_loft(rs, colprof(268, 336, 10, 84, 3, 3), lambda u: 13 * K, sec_rbox(0.2, 0.05))
pbox(rscut, 260, 345, 8, 30, -1.6 * K, 1.6 * K)                # sight notch

# ---------- frame: upper with the dust cover, tang, grip frame, trigger guard, trigger, safety, mag release ----------
fr, frcut = comp("frame")
def guard_top(u):                       # the frame's underside inside the trigger guard: one smooth arc (the photo's
    k = (u - 820) / (604 - 820) if u < 820 else (u - 820) / 70    # trigger and backdrop shadow break the sampled edge)
    return 342 + (22 if u < 820 else 20) * k * k
fprof = [(u, 197 if u > 1004 else t, guard_top(u) if u < 890 else b - (5 if u > 1190 else 0)) for u, t, b in colprof(604, 1210, 155, 368, 6, 1)]
col_loft(fr, colprof(206, 598, 155, 335, 6, 3) + fprof, lambda u: 26 * K, sec_rbox(0.06, 0.35, 4))   # flat-topped rail walls
col_loft(fr, colprof(185, 202, 157, 214, 3, 1), lambda u: 25 * K, sec_rbox(0.25, 0.35, 4))   # rear ears either side of the hammer
tg, _ = comp("tang")
col_loft(tg, colprof(100, 206, 244, 334, 4, 3), lerpw(100, 12 * K, 206, 22 * K), sec_rbox(0.6, 0.6, 4))
gf, gfcut = comp("gripframe")
gprof = rowprof(330, 942, 56, 598, 8, 3)
row_loft(gf, gprof, lambda v: 25.4 * K, sec_rbox(0.55, 0.55, 4), extra_top=318)
for v, l, r in gprof[12:-2:2]:                                 # backstrap ribs: horizontal grooves across the rear
    if v > 460:
        box(gfcut, V(-15 * K, Yv(v + 3), Z(l) - 1.0 * K), V(15 * K, Yv(v - 3), Z(l) + 1.0))
ct, _ = comp("controls")
GUARD = [(600, 518), (620, 525), (640, 533), (660, 538), (680, 541), (710, 542), (740, 540), (770, 534), (800, 523),
         (820, 513), (840, 501), (860, 485), (872, 470), (882, 450), (887, 430), (888, 410), (887, 390), (883, 370), (878, 342)]
sweep_px(ct, [(u, v + 2) for u, v in GUARD], 11 * K, 20)
sweep_px(ct, [(712, 352), (710, 390), (710, 410), (712, 430), (718, 450), (730, 470), (752, 490), (778, 506)],
         7 * K, [34, 31, 27, 23, 20, 18, 16, 12])
loft(ct, [[V(x, Yv(v), Z(u)) for u, v in ellipse_px(345, 226, 96, 40, 20)] for x in (-12.2 * K, -14.6 * K)])   # safety
cyl(ct, V(-12 * K, Yv(475), Z(510)), V(-15.4 * K, Yv(475), Z(510)), 3.2 * K, 16)                              # mag release
for u, v in [(190, 268), (690, 290), (300, 300)]:              # pins: hammer, trigger, sear
    for s in (1, -1):
        cyl(ct, V(s * 12.2 * K, Yv(v), Z(u)), V(s * 13.8 * K, Yv(v), Z(u)), 1.6 * K, 10)

# ---------- hammer (pivots on HammerWeld; the photo shows it cocked) ----------
hm, _ = comp("hammer")
col_loft(hm, colprof(86, 182, 92, 166, 3, 3), lambda u: 7 * K, sec_rbox(0.3, 0.3))
pbox(hm, 181, 211, 107, 209, -3.1 * K, 3.1 * K)
HAMMER_PIVOT = (198, 200)

# ---------- grips (black plastic): one body round the grip frame, 34 mm over the panels, checkered ----------
gr, grcut = comp("grips")
pprof = []
for v, l, r in rowprof(332, 938, 56, 598, 14, 3):
    front = 482 + (352 - 482) * (v - 332) / (938 - 332)
    pprof.append((v, l + 34, min(r - 24, front)))
row_loft(gr, pprof, lambda v: 34 * K, sec_rbox(0.35, 0.35, 4))
# checkering: a field of small raised pyramids (cut checkering's diamonds) on the flat of each panel only, so the
# rounded edges stay smooth; added geometry, no boolean (a groove grid booleaned into the curved loft left slivers)
INSET = 48
def flat(v):                                                    # the panel's flat (u0, u1) at photo row v
    for (va, la, ra), (vb, lb, rb) in zip(pprof, pprof[1:]):
        if va <= v <= vb:
            t = (v - va) / (vb - va)
            return la + (lb - la) * t + INSET, ra + (rb - ra) * t - INSET
    return None
ck, _ = comp("checker")
SCREW_V = 650
for s in (1, -1):
    for v in range(468, 914, 15):                              # 2.2 mm pitch; columns raked with the grip (front edge)
        a, b = flat(v), flat(v + 15)
        for i in range(-12, 30):
            u = 100 + 15 * i - 0.215 * (v - 468)
            if not (max(a[0], b[0]) < u and u + 15 < min(a[1], b[1])): continue
            if abs(v + 7 - SCREW_V) < 20 and u < a[0] + 30: continue   # room for the grip screw
            c = V(0, Yv(v + 7.5), Z(u + 7.5))
            ring = lambda h: [c + V(0, dy * h * S, dz * h * S) for dy, dz in [(1, 1), (1, -1), (-1, -1), (-1, 1)]]
            loft(ck, [[p + V(s * 16.9 * K, 0, 0) for p in ring(6.3)], [p + V(s * 17.4 * K, 0, 0) for p in ring(1.5)]])
    u0, _ = flat(SCREW_V)
    cyl(gr, V(s * 16.6 * K, Yv(650), Z(u0 + 8)), V(s * 17.6 * K, Yv(650), Z(u0 + 8)), 3.2 * K, 12)  # grip screw
    cyl(gr, V(s * 16.6 * K, Yv(400), Z(360)), V(s * 17.3 * K, Yv(400), Z(360)), 5.0 * K, 20)        # medallion

# ---------- magazine (MagWeld): body inside the grip + the visible floorplate ----------
mg, _ = comp("magazine")
mprof = [(v, l + 70, l + 290) for v, l, r in rowprof(352, 936, 56, 598, 12, 3)]
row_loft(mg, mprof, lambda v: 22 * K, sec_rbox(0.3, 0.3, 3))
fp, _ = comp("floorplate")
col_loft(fp, colprof(96, 446, 932, 996, 5, 3), lambda u: 27 * K, sec_rbox(0.3, 0.5, 4))

# ---------- slide stop (left side, SlideStopWeld) ----------
ss, _ = comp("slidestop")
SS = [(516, 178), (560, 168), (604, 170), (650, 190), (700, 202), (706, 226), (694, 240), (600, 238), (540, 236), (514, 212)]
loft(ss, [[V(x, Yv(v), Z(u)) for u, v in SS] for x in (-12.6 * K, -15 * K)])
cyl(ss, V(-12 * K, Yv(220), Z(686)), V(-15.6 * K, Yv(220), Z(686)), 2.4 * K, 12)

BEVEL = {"slide": 0.0018, "barrel": 0.0008, "frame": 0.0015, "tang": 0.0015, "gripframe": 0.002, "grips": 0.002, "floorplate": 0.0015,
         "magazine": 0.0012, "hammer": 0.0008, "slidestop": 0.0006, "frontsight": 0.0005, "rearsight": 0.0006}
GROUPS = {
    "CZ_Frame": (["frame", "tang", "gripframe", "controls"], (0.040, 0.040, 0.045)),
    "Grips": (["grips", "checker"], (0.020, 0.020, 0.022)),
    "Hammer": (["hammer"], (0.036, 0.036, 0.040)),
    "Slide": (["slide", "frontsight", "rearsight", "barrel"], (0.045, 0.045, 0.050)),
    "Magazine": (["magazine", "floorplate"], (0.060, 0.060, 0.066)),
    "SlideStop": (["slidestop"], (0.036, 0.036, 0.040)),
}
info = finish(GROUPS, BEVEL, OUT, "cz75", nonmetal=("Grips",), log="[cz]")
info["_attachments"] = {"Muzzle": [0, Yv(V_BORE), Z(1469.5)], "Ejection": [0.045, Yv(100), Z(795)],
                        "MagBase": [0, Yv(990), Z(270)], "HammerPivot": [0, Yv(HAMMER_PIVOT[1]), Z(HAMMER_PIVOT[0])]}
g = [k for k in info if not k.startswith("_")]
lo = [min(info[k]["min"][i] for k in g) for i in range(3)]; hi = [max(info[k]["max"][i] for k in g) for i in range(3)]
info["_overall"] = {"length": hi[2] - lo[2], "height": hi[1] - lo[1], "width": hi[0] - lo[0],
                    "target_length": 206 * K, "target_height": 138 * K, "target_width": 35 * K}
with open(os.path.join(OUT, "cz_parts.json"), "w") as fh: json.dump(info, fh, indent=1)
print("[cz] overall", json.dumps(info["_overall"]))
