# The explorer (the player character) for Relic Engine. Run with:
#   blender --background --factory-startup --python build_explorer.py
# Builds the body, clothes, face, hair and gear from code, paints vertex colours, adds a skeleton
# whose joints match Game/CharacterRig.cs, weights every vertex to it, and exports
# ../Content/Models/explorer.glb plus preview renders in previews/explorer_*.png.
#
# Reference board: field shirt with flap chest pockets and sleeves rolled to the elbow, khaki
# cargo trousers with thigh pockets, worn lace-up work boots on a welt sole, a leather messenger
# satchel across the body, a pancake holster on the right hip, short tousled dark hair and stubble.
# Faces -Y in Blender (+Z in the game); the character's right side is -X.
import bpy, bmesh, math, os, random, sys, traceback
from mathutils import Vector, Matrix, noise

ART = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
PREV = os.path.join(ART, "previews")
PS1 = "--ps1" in sys.argv                # the low-poly, stiff-limbed copy for the PS1 look (see build_ps1.py)
if PS1: OUT = os.path.join(OUT, "ps1")
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
random.seed(7)

def log(*a): print("[explorer]", *a); sys.stdout.flush()

# ---------------------------------------------------------------- proportions (match CharacterRig.cs)
HEIGHT = 1.8
S = HEIGHT / 1.73
HIP_Y, HIP_HALF, THIGH, SHIN = 0.92 * S, 0.10 * S, 0.43 * S, 0.43 * S
SPINE, SHOULDER_HALF, UPPER_ARM, FOREARM = 0.48 * S, 0.19 * S, 0.29 * S, 0.27 * S
NECK, HEAD_R = 0.03 * S, 0.105 * S
ARM_SPREAD = math.radians(17)            # bind pose: arms down and a little out (A-pose)

PELVIS = Vector((0, 0, HIP_Y))
CHEST = PELVIS + Vector((0, 0, SPINE))
NECK_P = CHEST + Vector((0, 0, 0.03 * S))
HEAD_C = NECK_P + Vector((0, 0, NECK + HEAD_R))

def side_joints(sx):
    """sx = -1 for the character's right (-X), +1 for the left."""
    sh = CHEST + Vector((sx * SHOULDER_HALF, 0, -0.02 * S))
    d = Vector((sx * math.sin(ARM_SPREAD), 0, -math.cos(ARM_SPREAD)))
    el = sh + d * UPPER_ARM
    wr = el + d * FOREARM
    hip = PELVIS + Vector((sx * HIP_HALF, 0, 0))
    knee = hip - Vector((0, 0, THIGH))
    ankle = knee - Vector((0, 0, SHIN))
    toe = ankle + Vector((0, -0.16 * S, -0.03))
    return dict(sh=sh, el=el, wr=wr, arm=d, hip=hip, knee=knee, ankle=ankle, toe=toe)

J = {-1: side_joints(-1), 1: side_joints(1)}
SIDE = {-1: "R", 1: "L"}

# ---------------------------------------------------------------- colours (sRGB in, linear out)
def hexc(h):
    h = h.lstrip('#'); return tuple((int(h[i:i+2], 16) / 255.0) for i in (0, 2, 4))
def lin(c): return tuple(max(0.0, x) ** 2.2 for x in c)
def mix(a, b, t): return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def shade(c, f): return tuple(min(1.0, x * f) for x in c)
def vary(c, p, amount=0.06, scale=18.0):
    n = noise.noise(Vector(p) * scale) * amount
    return tuple(min(1.0, max(0.0, x * (1 + n))) for x in c)

SKIN = hexc("#C6966E"); SKIN_RED = hexc("#C48466"); STUBBLE = hexc("#5A4434")
HAIR = hexc("#34241A"); BROW = hexc("#2A1C14"); LIPS = hexc("#A8665A")
SHIRT = hexc("#6C6E4A"); SHIRT_DARK = hexc("#56593B"); SHIRT_LIGHT = hexc("#7E8058"); BUTTON = hexc("#C8BEA0")
TROUSER = hexc("#9C8460"); TROUSER_DARK = hexc("#7E6A4C")
BELT = hexc("#462E1C"); BRASS = hexc("#AA8746")
BOOT = hexc("#5C3A24"); BOOT_SCUFF = hexc("#8A5C3C"); SOLE = hexc("#281E18"); LACE = hexc("#96784E")
BAG = hexc("#784E2C"); BAG_FLAP = hexc("#64401F"); STRAP = hexc("#5A3C24")
HOLSTER = hexc("#2C2420"); GUNMETAL = hexc("#2D2D30")
EYE_WHITE = hexc("#E2DCD0"); IRIS = hexc("#3A2A1E")

# ---------------------------------------------------------------- mesh builder with weights
class Builder:
    def __init__(self):
        self.verts, self.cols, self.wts, self.faces, self.smooth = [], [], [], [], []
        self.uv = {}       # PS1 only: where a corner sits on the painted face picture (the rest use a white pixel)
    def v(self, p, col, w):
        self.verts.append(Vector(p)); self.cols.append(col); self.wts.append(w); return len(self.verts) - 1
    def f(self, idx, smooth=True):
        self.faces.append(tuple(idx)); self.smooth.append(smooth)

B = Builder()

def blend(a, b, t):
    """Weights: all a at t<=0, all b at t>=1."""
    t = max(0.0, min(1.0, t)); t = t * t * (3 - 2 * t)
    if t <= 0: return {a: 1.0}
    if t >= 1: return {b: 1.0}
    return {a: 1 - t, b: t}

def frame_for(t, ref):
    """Two axes across a tube: a (toward ref) and b, for tangent t."""
    a = ref - t * ref.dot(t)
    if a.length < 1e-5:
        a = Vector((1, 0, 0)) - t * t.x
    a.normalize()
    b = t.cross(a); b.normalize()
    return a, b

def loft(rings, segs, color_fn, weight_fn, ref=Vector((0, -1, 0)), caps=(True, True), smooth=True, closed=False):
    """rings: list of (center, rb, ra[, shape(theta)->scale][, ref]). rb = radius across (b), ra = toward ref (a).
    color_fn(i, k, pos, theta) and weight_fn(i, pos) -> dict."""
    n = len(rings)
    idx = []
    keep = range(n)
    if PS1:      # a few sides and a few rings: PS1 limbs are five- or six-sided tubes
        segs = max(4, round(segs / 3))
        keep = list(range(0, n, max(1, n // 8))) if closed else sorted({round(j * (n - 1) / (min(n, 6) - 1)) for j in range(min(n, 6))})
    for i in keep:
        ring = rings[i]
        c = Vector(ring[0]); rb, ra = ring[1], ring[2]
        shape = ring[3] if len(ring) > 3 and ring[3] else None
        rref = ring[4] if len(ring) > 4 else ref
        if closed:
            t = Vector(rings[(i + 1) % n][0]) - Vector(rings[i - 1][0])
        else:
            t = Vector(rings[min(i + 1, n - 1)][0]) - Vector(rings[max(i - 1, 0)][0])
        t.normalize()
        a, b = frame_for(t, Vector(rref))
        row = []
        for k in range(segs):
            th = 2 * math.pi * k / segs
            s = shape(th, i) if shape else 1.0
            p = c + b * (math.cos(th) * rb * s) + a * (math.sin(th) * ra * s)
            row.append(B.v(p, color_fn(i, k, p, th), weight_fn(i, p)))
        idx.append(row)
    rows = len(idx)
    for i in range(rows if closed else rows - 1):
        r0, r1 = idx[i], idx[(i + 1) % rows]
        for k in range(segs):
            k1 = (k + 1) % segs
            B.f((r0[k], r0[k1], r1[k1], r1[k]), smooth)
    if not closed:
        for end, flip in ((0, True), (n - 1, False)):
            if not caps[0 if end == 0 else 1]: continue
            c = Vector(rings[end][0]); ring = idx[0 if end == 0 else -1]
            ci = B.v(c, B.cols[ring[0]], B.wts[ring[0]])
            for k in range(segs):
                k1 = (k + 1) % segs
                B.f((ci, ring[k1], ring[k]) if flip else (ci, ring[k], ring[k1]), smooth)
    return idx

def blob(center, radii, color_fn, weight, u=16, v=10, deform=None, rot=None, power=1.0):
    """An ellipsoid (power < 1 makes it a rounded box). deform(unit) -> unit; rot: Matrix(3x3)."""
    center = Vector(center)
    rows = []
    if PS1:      # chunky: the head gets 8 sides, small things 4, and buttons aren't there at all
        big = max(radii)
        if big < 0.006: return rows
        u, v = (4, 2) if u <= 8 else (8, 6) if big > 0.09 else (6, 4) if big > 0.035 else (4, 2)   # u <= 8: asked for as a small detail (hair locks)
    for j in range(v + 1):
        phi = math.pi * j / v - math.pi / 2
        row = []
        for i in range(u):
            th = 2 * math.pi * i / u
            un = Vector((math.cos(phi) * math.cos(th), math.cos(phi) * math.sin(th), math.sin(phi)))
            if deform: un = deform(un)
            q = Vector(tuple(math.copysign(abs(x) ** power, x) for x in un))
            p = Vector((q.x * radii[0], q.y * radii[1], q.z * radii[2]))
            if rot: p = rot @ p
            p = center + p
            row.append(B.v(p, color_fn(p, un), weight(p) if callable(weight) else weight))
        rows.append(row)
    for j in range(v):
        for i in range(u):
            i1 = (i + 1) % u
            B.f((rows[j][i], rows[j][i1], rows[j + 1][i1], rows[j + 1][i]))
    return rows

def box(center, size, color, weight, rot=None, smooth=False):
    if PS1 and sorted(size)[1] < 0.011: return      # laces, stitching: too thin to see
    c = Vector(center); hx, hy, hz = (s / 2 for s in size)
    corners = [Vector((x, y, z)) for z in (-hz, hz) for y in (-hy, hy) for x in (-hx, hx)]
    ids = []
    for p in corners:
        q = rot @ p if rot else p
        ids.append(B.v(c + q, color, weight))
    for f in ((0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)):
        B.f([ids[i] for i in f], smooth)

def rot_to(z_axis, y_hint=Vector((0, 0, 1))):
    """Rotation whose local Z points along z_axis (for flat things lying on a surface)."""
    z = Vector(z_axis).normalized()
    x = y_hint.cross(z)
    if x.length < 1e-5: x = Vector((1, 0, 0)).cross(z)
    x.normalize(); y = z.cross(x)
    return Matrix((x, y, z)).transposed()

const = lambda c: (lambda *a: c)

# ---------------------------------------------------------------- torso (trousers below the belt, shirt above)
# z: (half width, half depth, y centre)
TORSO = [(0.835, 0.12, 0.095, 0.012), (0.89, 0.162, 0.112, 0.016), (0.955, 0.174, 0.12, 0.012),
         (1.0, 0.168, 0.115, 0.006), (1.045, 0.158, 0.106, 0.002), (1.1, 0.156, 0.104, 0.0),
         (1.17, 0.162, 0.108, -0.004), (1.24, 0.173, 0.114, -0.008), (1.31, 0.185, 0.119, -0.01),
         (1.37, 0.195, 0.115, -0.008), (1.41, 0.19, 0.105, -0.002), (1.44, 0.165, 0.094, 0.004),
         (1.465, 0.125, 0.084, 0.008), (1.49, 0.085, 0.072, 0.012), (1.51, 0.068, 0.064, 0.014)]

def torso_at(z):
    for (z0, w0, d0, y0), (z1, w1, d1, y1) in zip(TORSO, TORSO[1:]):
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            return w0 + (w1 - w0) * t, d0 + (d1 - d0) * t, y0 + (y1 - y0) * t
    return TORSO[-1][1:]

def front_y(x, z, out=0.0):
    w, d, yc = torso_at(z)
    u = min(0.98, abs(x) / (w + 1e-6))
    return yc - (d + out) * math.sqrt(1 - u * u)

def back_y(x, z, out=0.0):
    w, d, yc = torso_at(z)
    u = min(0.98, abs(x) / (w + 1e-6))
    return yc + (d + out) * math.sqrt(1 - u * u)

def torso_weight(i, p):
    if p.z < 1.0: return {"hips": 1.0}
    return blend("hips", "spine", (p.z - 1.0) / 0.14)

def torso_color(i, k, p, th):
    if p.z < 0.99: return vary(TROUSER, p)
    # open collar: a V of skin at the throat
    if p.y < 0 and p.z > 1.43 and abs(p.x) < (p.z - 1.43) * 0.55: return vary(SKIN, p, 0.03)
    c = SHIRT
    # tucked-in blouse just above the belt, and soft side creases
    if p.z < 1.05: c = shade(c, 0.9 + 0.1 * (p.z - 0.99) / 0.06)
    c = shade(c, 1.0 - 0.06 * max(0.0, noise.noise(Vector((p.x * 9, p.y * 9, p.z * 30)))))
    return vary(c, p)

def torso_shape(th, i):
    z = TORSO[i][0]
    if 1.0 < z < 1.12: return 1.0 + 0.012 * math.sin(th * 5 + 1.3)          # gathered shirt at the waist
    return 1.0

loft([(Vector((0, yc, z)), w, d, torso_shape) for z, w, d, yc in TORSO], 24, torso_color, torso_weight)

# Neck
loft([(Vector((0, 0.014, z)), r, r * 0.95) for z, r in ((1.47, 0.07), (1.51, 0.064), (1.545, 0.06), (1.58, 0.057))],
     14, lambda i, k, p, th: vary(SKIN, p, 0.03), lambda i, p: blend("spine", "head", (p.z - 1.5) / 0.08))

# Collar: a standing band with an open front, and two collar points.
def collar():
    segs = 8 if PS1 else 22
    rows = []
    for j, (z, r) in enumerate(((1.47, 0.078), (1.51, 0.083), (1.535, 0.09))):
        row = []
        for k in range(segs + 1):
            psi = math.radians(32) + math.radians(296) * k / segs      # 0 = front; the front stays open
            p = Vector((math.sin(psi) * r, 0.014 - math.cos(psi) * r * 0.92, z))
            row.append(B.v(p, vary(SHIRT_LIGHT if j == 2 else SHIRT, p), blend("spine", "head", 0.15)))
        rows.append(row)
    for j in range(2):
        for k in range(segs):
            B.f((rows[j][k], rows[j][k + 1], rows[j + 1][k + 1], rows[j + 1][k]))
    for sx in (-1, 1):
        a = B.v((sx * 0.034, -0.074, 1.515), SHIRT, {"spine": 1.0})
        b = B.v((sx * 0.075, -0.058, 1.5), SHIRT, {"spine": 1.0})
        c = B.v((sx * 0.045, -0.092, 1.455), SHIRT_DARK, {"spine": 1.0})
        B.f((a, b, c))
collar()

# Placket, buttons and the two flap chest pockets.
def chest_details():
    zs = [] if PS1 else [1.05 + 0.01 * i for i in range(36)]
    left, right = [], []
    for z in zs:
        left.append(B.v((-0.012, front_y(0.012, z, 0.003), z), SHIRT_DARK, torso_weight(0, Vector((0, 0, z)))))
        right.append(B.v((0.012, front_y(0.012, z, 0.003), z), SHIRT_DARK, torso_weight(0, Vector((0, 0, z)))))
    for i in range(len(zs) - 1):
        B.f((left[i], right[i], right[i + 1], left[i + 1]))
    for z in (1.08, 1.15, 1.22, 1.29, 1.36):
        blob((0, front_y(0, z, 0.006), z), (0.0055, 0.003, 0.0055), const(BUTTON), torso_weight(0, Vector((0, 0, z))), 8, 5)
    for sx in (-1, 1):
        x, z = sx * 0.085, 1.285
        y = front_y(x, z, 0.004)
        n = Vector((sx * 0.35, -1, 0)).normalized()
        r = rot_to(n)
        box((x, y - 0.003, z), (0.105, 0.115, 0.012), vary(SHIRT, (x, y, z)), {"spine": 1.0}, r, smooth=False)
        box((x + n.x * 0.004, y - 0.008, z + 0.05), (0.112, 0.036, 0.012), SHIRT_DARK, {"spine": 1.0}, r)
        blob((x + n.x * 0.01, y - 0.016, z + 0.042), (0.005, 0.003, 0.005), const(BUTTON), {"spine": 1.0}, 8, 5)
        # epaulette
        box((sx * 0.13, 0.0, 1.452), (0.11, 0.04, 0.008), SHIRT_DARK, {"spine": 1.0},
            Matrix.Rotation(sx * -0.32, 3, 'Y'))
chest_details()

# Belt with loops and a brass buckle.
def belt():
    rings = []
    for k in range(32):
        th = 2 * math.pi * k / 32
        w, d, yc = torso_at(0.995)
        rings.append((Vector((math.cos(th) * (w + 0.006), yc + math.sin(th) * (d + 0.006), 0.995)), 0.006, 0.014, None, Vector((0, 0, 1))))
    loft(rings, 8, lambda i, k, p, th: vary(BELT, p, 0.08), lambda i, p: {"hips": 1.0}, closed=True)
    y = front_y(0, 0.995, 0.014)
    box((0, y - 0.004, 0.995), (0.05, 0.008, 0.036), BRASS, {"hips": 1.0})
    box((0, y - 0.009, 0.995), (0.03, 0.004, 0.02), shade(BRASS, 0.6), {"hips": 1.0})
    for x in (-0.12, -0.06, 0.06, 0.12):
        box((x, front_y(x, 0.995, 0.012), 0.995), (0.012, 0.006, 0.04), TROUSER_DARK, {"hips": 1.0})
belt()

# ---------------------------------------------------------------- arms and hands
def arm(sx):
    j = J[sx]; sh, d = j["sh"], j["arm"]; bone = SIDE[sx]
    up, fore = "upperarm_" + bone, "forearm_" + bone
    s_el = UPPER_ARM
    prof = [(-0.09, 0.03, 0.035), (-0.06, 0.058, 0.062), (-0.025, 0.07, 0.072), (0.02, 0.072, 0.073), (0.07, 0.067, 0.069), (0.15, 0.06, 0.062), (0.23, 0.056, 0.058),
            (s_el - 0.03, 0.058, 0.06), (s_el - 0.01, 0.068, 0.07), (s_el + 0.02, 0.071, 0.072), (s_el + 0.045, 0.066, 0.068),
            (s_el + 0.055, 0.05, 0.05), (s_el + 0.1, 0.047, 0.045), (s_el + 0.18, 0.04, 0.037), (s_el + FOREARM - 0.01, 0.034, 0.028)]
    def col(i, k, p, th):
        s = prof[i][0]
        if s < s_el - 0.02: return vary(shade(SHIRT, 0.96 + 0.06 * math.cos(th * 3 + s * 40)), p)
        if s < s_el + 0.05:   # the rolled cuff: light fabric with dark fold lines
            fold = 0.82 if (i % 2 == 0) else 1.0
            return vary(shade(SHIRT_LIGHT, fold), p)
        return vary(mix(SKIN, SKIN_RED, 0.15), p, 0.04)
    def wt(i, p):
        s = prof[i][0]
        if s < 0.04: return blend("spine", up, (s + 0.09) / 0.13 * 0.75 + 0.25)
        return blend(up, fore, (s - (s_el - 0.03)) / 0.07)
    def cuff_shape(th, i):
        s = prof[i][0]
        return 1.0 + (0.03 * math.sin(th * 4 + i) if s_el - 0.015 < s < s_el + 0.05 else 0.0)
    loft([(sh + d * s, rb, ra, cuff_shape) for s, rb, ra in prof], 16, col, wt, ref=Vector((0, -1, 0)))
    # deltoid: rounds the shoulder into the arm
    k = 0.86 if PS1 else 1.0      # low-poly, a full-size ball reads as a shoulder pad
    blob(sh + d * 0.01 + Vector((sx * 0.006, 0, 0.004 - (0.012 if PS1 else 0.0))), (0.07 * k, 0.072 * k, 0.066 * k), lambda p, u: vary(SHIRT, p),
         {up: 0.75, "spine": 0.25}, 16, 10)

    # Hand: palm and fingers slightly curled toward the thigh, thumb forward.
    wr = j["wr"]
    inward = Vector((-sx, 0, 0))
    pts = [(0.0, 0.03, 0.019), (0.04, 0.042, 0.021), (0.08, 0.045, 0.019), (0.105, 0.043, 0.016), (0.135, 0.038, 0.013), (0.155, 0.03, 0.011)]
    rings = []
    for s, w, th_ in pts:
        curl = max(0.0, s - 0.08) ** 1.6 * 2.2
        c = wr + d * (s - 0.01) + inward * curl
        rings.append((c, th_, w, None, Vector((0, -1, 0))))
    loft(rings, 12, lambda i, k, p, th: vary(SKIN, p, 0.04), lambda i, p: {fore: 1.0}, ref=Vector((0, -1, 0)))
    tb = wr + d * 0.025 + Vector((0, -0.03, 0)) + inward * 0.008
    loft([(tb, 0.012, 0.013), (tb + d * 0.03 + Vector((0, -0.018, 0)), 0.011, 0.011), (tb + d * 0.055 + Vector((0, -0.022, 0)) + inward * 0.01, 0.009, 0.009)],
         8, lambda i, k, p, th: vary(SKIN, p, 0.04), lambda i, p: {fore: 1.0})
    # wristwatch on the left wrist (a small story detail)
    if sx == 1:
        loft([(wr - d * 0.025, 0.036, 0.03), (wr - d * 0.01, 0.036, 0.03)], 12, const(hexc("#3A2C20")), lambda i, p: {fore: 1.0})
        blob(wr - d * 0.018 + Vector((0.032, 0, 0)), (0.004, 0.012, 0.012), const(hexc("#BFB59A")), {fore: 1.0}, 10, 6)

for sx in (-1, 1): arm(sx)

# ---------------------------------------------------------------- legs (cargo trousers)
def leg(sx):
    j = J[sx]; hip = j["hip"]; bone = SIDE[sx]
    th_b, sh_b = "thigh_" + bone, "shin_" + bone
    down = Vector((0, 0, -1))
    prof = [(-0.06, 0.1, 0.106), (0.0, 0.1, 0.108), (0.1, 0.094, 0.1), (0.2, 0.087, 0.092), (0.31, 0.077, 0.08),
            (0.4, 0.07, 0.073), (0.46, 0.069, 0.072), (0.55, 0.065, 0.068), (0.66, 0.063, 0.066), (0.74, 0.066, 0.068),
            (0.79, 0.072, 0.074), (0.825, 0.074, 0.075), (0.84, 0.07, 0.07)]
    def col(i, k, p, th):
        s = prof[i][0]
        c = TROUSER
        crease = noise.noise(Vector((p.x * 12, p.y * 12, p.z * 26)))
        if 0.36 < s < 0.5 or s > 0.72: c = shade(c, 0.93 + 0.07 * crease)     # knee and hem bunching
        return vary(shade(c, 1.0 - 0.05 * max(0.0, crease)), p)
    def wt(i, p):
        s = prof[i][0]
        if s < 0.05: return blend("hips", th_b, (s + 0.06) / 0.11)
        return blend(th_b, sh_b, (s - (THIGH - 0.05)) / 0.1)
    def bunch(th, i):
        s = prof[i][0]
        if s > 0.72: return 1.0 + 0.045 * math.sin(th * 5 + i * 2.1)
        if 0.38 < s < 0.5: return 1.0 + 0.02 * math.sin(th * 3 + 0.5)
        return 1.0
    loft([(hip + Vector((sx * 0.004 * s, 0, 0)) + down * s, rb, ra, bunch) for s, rb, ra in prof], 18, col, wt, ref=Vector((0, -1, 0)))

    # Cargo pocket on the outer thigh, with a flap and a seam down the side.
    z = hip.z - 0.24
    x = hip.x + sx * 0.088
    r = rot_to(Vector((sx, 0, 0)))
    box((x, 0.004, z), (0.13, 0.12, 0.022), vary(TROUSER, (x, 0, z)), {th_b: 1.0}, r)
    box((x + sx * 0.004, 0.004, z + 0.055), (0.035, 0.126, 0.024), TROUSER_DARK, {th_b: 1.0}, r)
    box((x + sx * 0.002, 0.004, z - 0.06), (0.012, 0.124, 0.022), shade(TROUSER, 0.88), {th_b: 1.0}, r)

    # Boot: shaft under the trouser hem, the foot, a welt sole with a heel, laces up the front.
    ank = j["ankle"]
    shaft = [(Vector((ank.x, 0.0, z_)), r_, r_ * 1.05) for z_, r_ in ((0.2, 0.06), (0.15, 0.061), (0.1, 0.06), (0.075, 0.058))]
    loft(shaft, 16, lambda i, k, p, th: vary(BOOT, p, 0.08), lambda i, p: blend("foot_" + bone, sh_b, (p.z - 0.08) / 0.06), ref=Vector((0, -1, 0)))
    fb = "foot_" + bone
    foot_pts = [(0.06, 0.045, 0.042, 0.062), (0.03, 0.05, 0.052, 0.07), (0.0, 0.052, 0.058, 0.07), (-0.04, 0.054, 0.052, 0.062),
                (-0.08, 0.055, 0.042, 0.052), (-0.12, 0.052, 0.034, 0.044), (-0.15, 0.046, 0.028, 0.038), (-0.17, 0.036, 0.022, 0.034)]
    def bcol(i, k, p, th):
        c = BOOT
        if foot_pts[i][0] < -0.12: c = mix(BOOT, BOOT_SCUFF, 0.45)       # scuffed toe
        return vary(c, p, 0.1, 30)
    loft([(Vector((ank.x, y * S, zc)), w, h) for y, w, h, zc in foot_pts], 16, bcol,
         lambda i, p: blend(sh_b, fb, 0.8 if i == 0 else 1.0), ref=Vector((0, 0, 1)))
    # sole (welt sticks out a little) and heel
    for y0, y1, w, hz in ((0.064, -0.18, 0.05, 0.02),):
        n = 3 if PS1 else 9; top, bot = [], []
        for q in range(n):
            y = y0 + (y1 - y0) * q / (n - 1)
            wq = w * (0.9 if q in (0, n - 1) else 1.0)
            top.append((B.v((ank.x - wq, y * S, hz), SOLE, {fb: 1.0}), B.v((ank.x + wq, y * S, hz), SOLE, {fb: 1.0})))
            bot.append((B.v((ank.x - wq, y * S, 0.0), SOLE, {fb: 1.0}), B.v((ank.x + wq, y * S, 0.0), SOLE, {fb: 1.0})))
        for q in range(n - 1):
            B.f((top[q][0], top[q][1], top[q + 1][1], top[q + 1][0]), False)
            B.f((bot[q][0], bot[q + 1][0], bot[q + 1][1], bot[q][1]), False)
            B.f((bot[q][0], top[q][0], top[q + 1][0], bot[q + 1][0]), False)
            B.f((bot[q][1], bot[q + 1][1], top[q + 1][1], top[q][1]), False)
        B.f((bot[0][0], bot[0][1], top[0][1], top[0][0]), False)
        B.f((bot[-1][0], top[-1][0], top[-1][1], bot[-1][1]), False)
    box((ank.x, 0.045, 0.013), (0.088, 0.06, 0.026), SOLE, {fb: 1.0})
    for q in range(5):
        y = (-0.01 - q * 0.022) * S
        zt = 0.11 - q * 0.012
        box((ank.x, y - 0.035 + q * 0.004, zt), (0.06, 0.008, 0.006), LACE, {fb: 1.0},
            Matrix.Rotation(0.35, 3, 'X'))

for sx in (-1, 1): leg(sx)

# ---------------------------------------------------------------- head, face, hair
def head():
    c = HEAD_C + Vector((0, 0.004, 0))
    def shape(u):
        x, y, z = u.x, u.y, u.z
        # jaw narrows and the chin comes forward; the back of the skull is rounder
        if z < 0:
            k = (-z) ** 1.4
            x *= 1 - 0.24 * k
            if y < 0: y *= 1 + 0.06 * k
            else: y *= 1 - 0.25 * k
        if y < -0.6 and 0.05 < z < 0.35: y *= 1.035                       # brow ridge
        if y < -0.7 and -0.05 < z < 0.25 and 0.2 < abs(x) < 0.55: y *= 0.965  # eye sockets
        if abs(x) > 0.5 and y < -0.3 and -0.35 < z < 0.1: x *= 1.04         # cheekbones
        return Vector((x, y, z))
    def col(p, u):
        cc = SKIN
        if u.y < 0.2 and u.z < -0.22 and not (abs(u.x) < 0.25 and -0.62 < u.z < -0.4 and u.y < -0.6):
            cc = mix(SKIN, STUBBLE, 0.32 + 0.1 * noise.noise(Vector(p) * 220))          # stubble on the jaw
        if abs(u.x) < 0.25 and -0.62 < u.z < -0.4 and u.y < -0.6: cc = mix(SKIN, STUBBLE, 0.22)
        if abs(u.x) > 0.45 and u.y < -0.3 and -0.2 < u.z < 0.15: cc = mix(cc, SKIN_RED, 0.25)  # sun on the cheeks
        return vary(cc, p, 0.03, 40)
    skull = blob(c, (0.081, 0.097, 0.111), col, {"head": 1.0}, 32, 22, deform=shape)
    hw = {"head": 1.0}
    if PS1:
        # The face is a painted picture (see face_image) laid flat on the front of the head, the PS1 way,
        # instead of modelled eyes and lips. Corners that aren't on the front sit in the picture's blank margin.
        for row in skull:
            for vi in row:
                p = B.verts[vi]
                if p.y < c.y - 0.03: B.uv[vi] = (0.5 + (p.x - c.x) / 0.25, 0.5 + (p.z - c.z) / 0.24)
                else: B.uv[vi] = (0.02 if p.x < c.x else 0.98, 0.02)
    # nose: bridge, tip and the wings
    loft([(c + Vector((0, -0.093, 0.022)), 0.008, 0.006), (c + Vector((0, -0.101, -0.002)), 0.009, 0.008),
          (c + Vector((0, -0.109, -0.022)), 0.012, 0.01), (c + Vector((0, -0.102, -0.033)), 0.01, 0.006)],
         10, lambda i, k, p, th: vary(mix(SKIN, SKIN_RED, 0.2), p, 0.03), lambda i, p: hw, ref=Vector((0, -1, 0)))
    for sx in (-1, 1):
        # ears
        blob(c + Vector((sx * 0.082, 0.008, 0.0)), (0.009, 0.019, 0.029), const(mix(SKIN, SKIN_RED, 0.2)), hw, 10, 6)
        if PS1: continue
        blob(c + Vector((sx * 0.011, -0.1, -0.029)), (0.0075, 0.007, 0.006), const(mix(SKIN, SKIN_RED, 0.25)), hw, 8, 5)
        # eyes, lids and brows
        e = c + Vector((sx * 0.029, -0.084, 0.012))
        blob(e, (0.0125, 0.008, 0.0085), const(EYE_WHITE), hw, 10, 6)
        blob(e + Vector((-sx * 0.001, -0.0075, 0)), (0.0062, 0.0022, 0.0062), const(IRIS), hw, 8, 5)
        box(e + Vector((0, -0.006, 0.008)), (0.026, 0.008, 0.004), mix(SKIN, STUBBLE, 0.25), hw)
        blob(c + Vector((sx * 0.034, -0.093, 0.031)), (0.019, 0.006, 0.0045), const(BROW), hw, 10, 5,
             rot=Matrix.Rotation(sx * -0.12, 3, 'Y'))
    # mouth
    if not PS1:
        blob(c + Vector((0, -0.093, -0.058)), (0.022, 0.006, 0.005), const(LIPS), hw, 10, 5)
        box(c + Vector((0, -0.099, -0.058)), (0.036, 0.003, 0.002), shade(LIPS, 0.55), hw)

    # Hair: a tousled cap following the skull, plus clumps on top swept back and to one side.
    def hairline(u):
        u = u + Vector((0, 0, 0.06 * noise.noise(u * 9)))            # never a straight edge
        if u.y < -0.45: return u.z > 0.45 - 0.14 * abs(u.x)          # forehead
        if abs(u.x) > 0.6 and u.y < 0.35: return u.z > -0.12          # temples, sideburns to the ear tops
        return u.z > -0.48                                            # back of the head
    rows = []
    u_, v_ = (12, 8) if PS1 else (48, 30)
    hc = c + Vector((0, 0.006, 0.006))
    for jj in range(v_ + 1):
        phi = math.pi * jj / v_ - math.pi / 2
        row = []
        for ii in range(u_):
            th = 2 * math.pi * ii / u_
            un = Vector((math.cos(phi) * math.cos(th), math.cos(phi) * math.sin(th), math.sin(phi)))
            inside = hairline(un)
            lift = 0.008 + 0.012 * max(0.0, un.z) + 0.005 * noise.noise(un * 7)
            p = hc + Vector((un.x * (0.083 + lift), un.y * (0.099 + lift), un.z * (0.112 + lift * 1.3)))
            row.append((B.v(p, vary(HAIR, p, 0.14, 60), {"head": 1.0}), inside))
        rows.append(row)
    for jj in range(v_):
        for ii in range(u_):
            i1 = (ii + 1) % u_
            q = (rows[jj][ii], rows[jj][i1], rows[jj + 1][i1], rows[jj + 1][ii])
            if all(x[1] for x in q): B.f([x[0] for x in q])
    rnd = random.Random(3)
    # fringe: short locks over the hairline, falling forward and to the side
    tuft = 2.6 if PS1 else 1.0      # PS1: a few of the locks, each much bigger
    for n in range(26):
        if PS1: continue            # no fringe: big locks over the forehead hide the painted eyes
        th = math.radians(-90) + rnd.uniform(-1.0, 1.0)
        phi = rnd.uniform(0.42, 0.62)
        un = Vector((math.cos(phi) * math.cos(th), math.cos(phi) * math.sin(th), math.sin(phi)))
        base = hc + Vector((un.x * 0.09, un.y * 0.106, un.z * 0.12))
        tang = Vector((0.35 * (1 if un.x > 0 else -1) * rnd.uniform(0.2, 1.0), -0.5, -0.8)).normalized()
        tang = (tang - un * tang.dot(un)).normalized()
        r = Matrix((tang.cross(un).normalized(), tang, un)).transposed()
        blob(base, (0.012 * tuft, (0.024 + rnd.uniform(0, 0.012)) * tuft, 0.005 * tuft), lambda p, u: vary(shade(HAIR, rnd.uniform(0.85, 1.15)), p, 0.12, 80),
             {"head": 1.0}, 8, 5, rot=r)
    for n in range(110):
        if PS1 and n % 8: continue
        phi = rnd.uniform(0.35, 1.45); th = rnd.uniform(0, 2 * math.pi)
        un = Vector((math.cos(phi) * math.cos(th), math.cos(phi) * math.sin(th), math.sin(phi)))
        if not hairline(un) or (un.y < -0.6 and phi < 0.7): continue
        base = hc + Vector((un.x * 0.094, un.y * 0.11, un.z * 0.128))
        sweep = Vector((0.25, 0.9, 0.35)) + Vector((rnd.uniform(-0.3, 0.3), rnd.uniform(-0.2, 0.2), 0))
        tang = (sweep - un * sweep.dot(un)).normalized()
        r = Matrix((tang.cross(un).normalized(), tang, un)).transposed()
        blob(base, (0.011 * tuft, (0.03 + rnd.uniform(0, 0.014)) * tuft, 0.0055 * tuft), lambda p, u: vary(shade(HAIR, rnd.uniform(0.85, 1.2)), p, 0.12, 80),
             {"head": 1.0}, 8, 5, rot=r)
head()

# ---------------------------------------------------------------- satchel, strap, holster
def gear():
    # Satchel on the left hip, resting against the side of the thigh.
    bc = Vector((0.25, 0.05, 0.915))
    blob(bc, (0.04, 0.125, 0.1), lambda p, u: vary(BAG, p, 0.12, 25), {"hips": 1.0}, 16, 10, power=0.35)
    blob(bc + Vector((0.012, 0, 0.022)), (0.034, 0.128, 0.084), lambda p, u: vary(BAG_FLAP, p, 0.12, 25), {"hips": 1.0}, 16, 10, power=0.3)
    for y in (-0.06, 0.06):
        box(bc + Vector((0.047, y, 0.0)), (0.004, 0.018, 0.1), STRAP, {"hips": 1.0})
        box(bc + Vector((0.05, y, -0.03)), (0.004, 0.024, 0.02), BRASS, {"hips": 1.0})
    # Strap: from the bag up across the chest, over the right shoulder, down the back to the bag.
    path = []
    for q in range(9):                      # front, rising from the left hip to the right shoulder
        t = q / 8
        x = 0.19 + (-0.14 - 0.19) * t
        z = 1.0 + (1.43 - 1.0) * t
        path.append((Vector((x, front_y(x, z, 0.008), z)), Vector((0, -1, 0))))
    path.append((Vector((-0.15, -0.02, 1.468)), Vector((0, 0, 1))))
    path.append((Vector((-0.15, 0.04, 1.462)), Vector((0, 0, 1))))
    for q in range(1, 9):                   # back, down to the bag
        t = q / 8
        x = -0.14 + (0.19 + 0.14) * t
        z = 1.43 + (1.0 - 1.43) * t
        path.append((Vector((x, back_y(x, z, 0.008), z)), Vector((0, 1, 0))))
    rings = [(p, 0.019, 0.004, None, n) for p, n in path]
    loft(rings, 4, lambda i, k, p, th: vary(STRAP, p, 0.1, 30), lambda i, p: blend("hips", "spine", (p.z - 1.0) / 0.12),
         caps=(True, True), smooth=False)
    # Holster on the right hip with the pistol grip showing.
    hc = Vector((-0.205, 0.045, 0.905))
    tilt = Matrix.Rotation(0.18, 3, 'X')
    blob(hc, (0.022, 0.06, 0.085), lambda p, u: vary(HOLSTER, p, 0.1, 30), {"hips": 1.0}, 14, 8, power=0.4, rot=tilt)
    blob(hc + Vector((-0.004, -0.008, 0.095)), (0.018, 0.024, 0.045), const(GUNMETAL), {"hips": 1.0}, 10, 6, power=0.5,
         rot=Matrix.Rotation(-0.3, 3, 'X'))
gear()

if PS1:      # cartoon proportions: a head a fifth bigger, which also lets the face read at 240 lines
    for i, w in enumerate(B.wts):
        if w.get("head", 0.0) >= 0.99: B.verts[i] = NECK_P + (B.verts[i] - NECK_P) * 1.2

def face_image():
    """The PS1 face: dot eyes, brows and a mouth on white (the skin colour comes from the vertex colours it multiplies).
    64x64 covers 25 cm across and 24 cm up, centred on the head."""
    import numpy as np
    px = np.ones((64, 64, 4), np.float32)      # row 0 = top
    eye, brow, mouth = (0.10, 0.07, 0.06), (0.24, 0.16, 0.12), (0.66, 0.38, 0.34)
    for r0, r1, c0, c1, col in ((26, 31, 22, 27, eye), (26, 31, 37, 42, eye), (21, 23, 20, 29, brow), (21, 23, 35, 44, brow), (47, 49, 27, 37, mouth)):
        px[r0:r1, c0:c1, :3] = col
    img = bpy.data.images.new("explorer_face", 64, 64, alpha=False)
    img.pixels.foreach_set(px[::-1].ravel()); img.pack()
    return img

# ---------------------------------------------------------------- build the object, skeleton and weights
def bake_ao(me, rays=40, reach=0.22):
    """Ambient occlusion per vertex, 0 (open) to 1 (shut in): rays over each vertex's hemisphere, how many hit the body
    within `reach`. Baked into the colours, so creases stay dark in any light (the engine has no screen AO on models)."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons], epsilon=0.0)
    golden = math.pi * (3 - math.sqrt(5))
    dirs = []
    for k in range(rays):                                  # even spread over a sphere, kept on the normal's side below
        z = 1 - (k + 0.5) / rays * 2; r = math.sqrt(max(0.0, 1 - z * z))
        dirs.append(Vector((math.cos(golden * k) * r, math.sin(golden * k) * r, z)))
    def side(co, n):
        start = co + n * 0.004
        hits = total = 0.0
        for d in dirs:
            c = d.dot(n)
            if c <= 0.05: continue
            total += c                                     # cosine-weighted
            loc, _, _, dist = tree.ray_cast(start, d, reach)
            if loc is not None: hits += c * (1.0 - 0.5 * dist / reach)
        return hits / total if total else 0.0
    # Some parts' normals come out flipped (overlapping pieces confuse the outward fix), so look from both sides and
    # keep the more open one: anything the camera sees has an open side; fully buried vertices are never seen.
    out = [min(side(v.co, v.normal), side(v.co, -v.normal)) for v in me.vertices]
    srt = sorted(out); log("ao percentiles 10/25/50/75/90:", [round(srt[int(len(srt) * q)], 2) for q in (0.1, 0.25, 0.5, 0.75, 0.9)])
    log("ambient occlusion baked:", len(out), "verts, mean", round(sum(out) / max(1, len(out)), 3))
    return out

def make():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    me = bpy.data.meshes.new("explorer")
    me.from_pydata([tuple(p) for p in B.verts], [], B.faces)
    me.validate(); me.update()
    for p, sm in zip(me.polygons, B.smooth): p.use_smooth = sm
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])   # every part faces outward
    bm.to_mesh(me); bm.free(); me.update()
    occ = [0.0] * len(me.vertices) if PS1 else bake_ao(me)
    attr = me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='POINT')
    for i, c in enumerate(B.cols):
        if not PS1:
            c = shade(c, 1.0 - 0.6 * occ[i])                                  # creases, armpits, under the collar and belt
            z = me.vertices[i].co.z
            mud = max(0.0, min(1.0, (0.42 - z) / 0.3)) * (0.55 + 0.45 * (noise.noise(me.vertices[i].co * 9.0) * 0.5 + 0.5))
            c = mix(c, hexc("#4A3A28"), 0.35 * mud)                            # dust and mud up the boots and trouser hems
        lc = lin(c)
        attr.data[i].color = (lc[0], lc[1], lc[2], 1.0)
    try:
        me.color_attributes.active_color = attr
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
    except Exception: pass
    mat = bpy.data.materials.new("Explorer")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"
    nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    if PS1:
        uv = me.uv_layers.new(name="UVMap")
        for l in me.loops: uv.data[l.index].uv = B.uv.get(l.vertex_index, (0.02, 0.02))
        tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = face_image(); tex.interpolation = 'Closest'
        mul = nt.nodes.new("ShaderNodeMix"); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs[0].default_value = 1.0
        nt.links.new(tex.outputs["Color"], mul.inputs[6]); nt.links.new(vc.outputs["Color"], mul.inputs[7])
        nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    me.materials.append(mat)
    ob = bpy.data.objects.new("explorer", me)
    bpy.context.scene.collection.objects.link(ob)

    # Skeleton
    arm_d = bpy.data.armatures.new("explorer_rig")
    rig = bpy.data.objects.new("explorer_rig", arm_d)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_d.edit_bones
    def bone(name, head, tail, parent=None):
        b = eb.new(name); b.head = head; b.tail = tail
        if parent: b.parent = eb[parent]
        return b
    bone("hips", PELVIS, PELVIS + Vector((0, 0, 0.12)))
    bone("spine", PELVIS + Vector((0, 0, 0.001)), CHEST, "hips")
    bone("head", NECK_P, NECK_P + Vector((0, 0, 0.26)), "spine")
    for sx in (-1, 1):
        j = J[sx]; s = SIDE[sx]
        bone("upperarm_" + s, j["sh"], j["el"], "spine")
        bone("forearm_" + s, j["el"], j["wr"] + j["arm"] * 0.1, "upperarm_" + s)
        bone("thigh_" + s, j["hip"], j["knee"], "hips")
        bone("shin_" + s, j["knee"], j["ankle"], "thigh_" + s)
        bone("foot_" + s, j["ankle"], j["toe"], "shin_" + s)
    bpy.ops.object.mode_set(mode='OBJECT')

    # Weights
    groups = {}
    for i, w in enumerate(B.wts):
        total = sum(w.values())
        for name, val in w.items():
            if name not in groups: groups[name] = ob.vertex_groups.new(name=name)
            groups[name].add([i], val / total, 'REPLACE')
    ob.parent = rig
    mod = ob.modifiers.new("Armature", 'ARMATURE'); mod.object = rig

    # One rest-pose frame, so the game gets an animation to write its poses into.
    rig.animation_data_create()
    act = bpy.data.actions.new("Pose")
    rig.animation_data.action = act
    for pb in rig.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        for f in (1, 2):
            pb.keyframe_insert("location", frame=f); pb.keyframe_insert("rotation_quaternion", frame=f)
    log("verts", len(B.verts), "faces", len(B.faces), "bones", len(arm_d.bones))
    return ob, rig

def export(ob, rig):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active = rig
    path = os.path.join(OUT, "explorer.glb")
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
              export_skins=True, export_animations=True)
    try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
    except TypeError: bpy.ops.export_scene.gltf(**kw)
    log("exported", path)

def previews():
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'VERTEX'
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 900, 1100
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("w"); scene.world = world
    world.color = (0.75, 0.72, 0.65)
    cam_d = bpy.data.cameras.new("cam"); cam_d.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cam_d); scene.collection.objects.link(cam); scene.camera = cam
    for name, ang, scale, target in (("front", 0, 2.0, 0.92), ("three_quarter", -35, 2.0, 0.92), ("side", -90, 2.0, 0.92),
                                     ("back", 180, 2.0, 0.92), ("face", -20, 0.42, 1.62)):
        cam_d.ortho_scale = scale
        a = math.radians(ang)
        d = Vector((math.sin(a), -math.cos(a), 0.0))
        cam.location = Vector((0, 0, target)) + d * 6
        cam.rotation_euler = (math.radians(90), 0, a)
        scene.render.filepath = os.path.join(PREV, "explorer_" + ("ps1_" if PS1 else "") + name + ".png")
        bpy.ops.render.render(write_still=True)
        log("preview", scene.render.filepath)

try:
    ob, rig = make()
    if PS1:
        sys.path.append(ART)
        import build_ps1
        build_ps1.rigid_weights(ob)       # the body is already built low-poly above (no collapsing: it mangles limbs), and stays smooth-shaded
        log("PS1 explorer:", build_ps1.tris(ob.data), "triangles")
    export(ob, rig)
    previews()
except Exception:
    traceback.print_exc()
    sys.exit(1)
