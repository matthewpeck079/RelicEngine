# The Roblox game's characters on their full skeleton, with Relic's mocap clips, the guns' fitted grips and the guns
# themselves. Run (from Art/):
#   blender -b --factory-startup --python build_roblox_body.py -- explorer      -> Content/Models/explorer_full.glb
#   blender -b --factory-startup --python build_roblox_body.py -- wade          -> Content/Models/wade_full.glb
#   blender -b --factory-startup --python build_roblox_body.py -- guns          -> Content/Models/Guns/*.glb
# Sources (Port/roblox/art_src): explorer/out/explorer_new.blend (the Explorer) and explorer_wade.blend (Wade), both
# already on Quaternius' 53-bone skeleton (fingers included) with their own weights; the AKM (ak2/out/akm.blend) and
# the CZ 75 (cz/out/cz75.blend); the grips fitted in Blender for the Roblox game: explorer/akgrip/fit23.json (both
# hands on the AKM) and explorer/grip/fit3.json (the right hand on the CZ). Every clip is Quaternius' Universal
# Animation Library (CC0, Art/mocap/quaternius) or Mesh2Motion's (CC0: rifle-idle, as the Roblox game played it;
# strafe-left for the cover side-steps; walk-backwards for walk_back; ledge-hang, ledge-climb-up, climb-ladder,
# climb-pipe, climb-wall, rope-hang and rope-swing for climbing) or Universal Animation Library 2's (CC0: ClimbUp_1m_RM
# as clamber_up). Where each climbing clip grips goes to <body>_climb.json.
# One clip is NOT mocap: ledge_shimmy_right / ledge_shimmy_left (hand over hand along a ledge) is authored on the mocap
# ledge_hang, not captured (shimmy_poses): none of our mocap has a shimmy.
#
# How (the user's animation recipe):
# - The skeleton was fitted into the body for the Roblox game (same bones, same rest frames as the source), so each
#   clip's bone turns copy over one for one; the hips (and root) also take their move.
# - The rifle stance is Mesh2Motion's rifle-idle copied bone for bone (build_crew_full.copy_clip), the left wrist
#   bent by two-bone IK to where the source's sits from its right hand.
# - The neck is pulled back in the stances (the Roblox game's neckfix: the source bows the head at the gun).
# - Fingers on the guns are the fitted grips, every frame: nothing hand-placed.
# - Each gun's place in each hand (fit "rel": the gun's Frame in the DEF-hand bone's space) becomes a bone under that
#   hand (gun_rifle.R, gun_rifle.L, gun_pistol.R) whose frame is the gun's own (Game/GunModels' gun space: the back
#   end on the bore at the origin, barrel +Z, up +Y). FullBody reads them: the gun sits where the fit put it.
import bpy, json, math, os, sys, traceback
from mathutils import Matrix, Vector, Quaternion

ART = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(ART, ".."))
SRC = os.path.join(ROOT, "Port", "roblox", "art_src")
EXP = os.path.join(SRC, "explorer")
MODELS = os.path.join(ROOT, "Content", "Models")
# The mocap isn't in git: a worktree (.claude/worktrees/<name>) reads the main checkout's.
MOCAP = next(p for p in (os.path.join(ART, "mocap"), os.path.join(ROOT, "..", "..", "..", "Art", "mocap"))
             if os.path.exists(os.path.join(p, "mesh2motion", "rifle-idle.glb")))
UAL = next(os.path.join(d, f) for d, _, fs in os.walk(os.path.join(MOCAP, "quaternius"))
           for f in fs if f == "AnimationLibrary_Godot_Standard.glb")
RIFLE_SRC = os.path.join(MOCAP, "mesh2motion", "rifle-idle.glb")
S = 2.7277                      # studs per metre on this body (the Roblox game's: 5.07 studs tall)
AK = dict(blend=os.path.join(SRC, "ak2", "out", "akm.blend"), swap=os.path.join(SRC, "ak2", "swap_akm.lua"), scale=0.855,
          parts={"ak_body": ["AK_Steel", "AK_Wood", "AK_Grip"], "ak_mag": ["Magazine"], "ak_bolt": ["Slide"]})
CZ = dict(blend=os.path.join(SRC, "cz", "out", "cz75.blend"), swap=os.path.join(SRC, "cz", "swap_cz.lua"), scale=0.62,
          parts={"pistol_frame": ["CZ_Frame", "Grips", "Hammer", "SlideStop"], "pistol_mag": ["Magazine"], "pistol_slide": ["Slide"]})
A = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))   # gun model (Blender) -> Frame coords: (x, -z, y)
G = Matrix.Diagonal((-1, 1, -1, 1))   # Frame (Roblox: -Z forward, X right) -> gun space (+Z forward, X left)
RIFLE_BUTT = Vector((0, -0.03, 1.33)) * 0.855   # Frame studs: the butt plate's middle (MocapBody.lua RIFLE_BUTT)

CLIPS = {   # game name: Quaternius action (the Roblox game's MocapBody set)
    "idle": "Idle_Loop", "walk": "Walk_Formal_Loop", "jog": "Jog_Fwd_Loop", "sprint": "Sprint_Loop",
    "jump_start": "Jump_Start", "jump": "Jump_Loop", "land": "Jump_Land",
    "pistol_aim": "Pistol_Aim_Neutral",
}
SUPPORT_SLIDE = 0.052   # m the AK sits further back in the left hand than fit23: the palm under the handguard's middle
SUPPORT_TURN = 42.0     # degrees the left hand turns on its palm off fit23's (what the arm's natural line needed in game)
MOVES = {"root", "DEF-hips"}   # bones whose clip move is kept (everything else only turns)

def log(*a): print("[roblox body]", *a, flush=True)

def display_colours():
    """Relic's model shader uses a material's flat colour as a display (sRGB) colour, as raylib loads it; Blender
    writes it linear (the Explorer's shirt came out near black). Store each flat colour as its sRGB value."""
    def srgb(c): return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055
    for m in bpy.data.materials:
        if not m.use_nodes: continue
        for n in m.node_tree.nodes:
            if n.type == 'BSDF_PRINCIPLED' and not n.inputs["Base Color"].is_linked:
                c = n.inputs["Base Color"].default_value
                n.inputs["Base Color"].default_value = (srgb(c[0]), srgb(c[1]), srgb(c[2]), c[3])

def frame_matrix(rel12):
    """A fit's rel (the gun's Frame in a hand bone's space: studs, row-major 3x3) as a metre matrix."""
    x, y, z, *r = rel12
    return Matrix(((r[0], r[1], r[2], x / S), (r[3], r[4], r[5], y / S), (r[6], r[7], r[8], z / S), (0, 0, 0, 1)))

def load_gun(gun):
    with bpy.data.libraries.load(gun["blend"]) as (src, dst):
        dst.objects = [n for ps in gun["parts"].values() for n in ps]
    for o in dst.objects: bpy.context.scene.collection.objects.link(o)
    objs = {o.name: o for o in dst.objects}
    # Each part's colour as the Roblox game set it (swap_*.lua, Color3.fromRGB: sRGB), not the blend's own (the CZ's
    # slide came out 60 grey where the game had 32). Stored linear here; display_colours turns it back to that sRGB.
    import re
    lua = open(gun["swap"]).read()
    lin = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    for name, r, g, b in re.findall(r"(\w+)\s*=\s*\{\s*Vector3[^{}]*?Color3\.fromRGB\((\d+),\s*(\d+),\s*(\d+)\)", lua):
        o = objs.get(name)
        if not o or not o.active_material: continue
        bsdf = next(n for n in o.active_material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = (lin(int(r) / 255), lin(int(g) / 255), lin(int(b) / 255), 1)
    return objs

def frame_points(objs, gun, names):
    """Every vertex of these parts in the gun's Frame coords (studs)."""
    dg = bpy.context.evaluated_depsgraph_get()
    pts = []
    for n in names:
        o = objs[n]; me = o.evaluated_get(dg).to_mesh()
        M = A @ o.matrix_world
        pts += [gun["scale"] * (M @ v.co) for v in me.vertices]
        o.evaluated_get(dg).to_mesh_clear()
    return pts

def bore(objs, gun, barrel, back_z=None):
    """The gun space's origin in Frame studs: on the bore (the middle of the muzzle's end face), level with the back
    end (back_z, or the back of `barrel`'s parts); and the length to the muzzle (metres)."""
    pts = frame_points(objs, gun, barrel)
    front = min(p.z for p in pts)                       # Frame -Z is forward
    tip = [p for p in pts if p.z < front + 0.02]
    mx = sum(p.x for p in tip) / len(tip); my = (max(p.y for p in tip) + min(p.y for p in tip)) / 2
    bz = back_z if back_z is not None else max(p.z for p in pts)
    return Vector((mx, my, bz)), (bz - front) / S

def to_gun_space(origin_f):
    """Frame metres -> gun space metres."""
    return G @ Matrix.Translation(-origin_f / S)

# ------------------------------------------------------------------ the guns, in gun space
def build_guns():
    out = os.path.join(MODELS, "Guns"); os.makedirs(out, exist_ok=True)
    info = {}
    for key, gun, barrel, back in (("rifle", AK, ["AK_Steel"], RIFLE_BUTT.z), ("pistol", CZ, ["Slide"], None)):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        objs = load_gun(gun)
        display_colours()
        origin, length = bore(objs, gun, barrel, back)
        to_gun = to_gun_space(origin)
        info[key] = dict(origin=list(origin), length=length)
        log(key, "bore origin (Frame studs)", tuple(round(x, 4) for x in origin), "length", round(length, 4), "m")
        # Blender coords that the glTF exporter's Y-up turns into gun space: (gx, gy, gz) -> (gx, -gz, gy)
        yup_inv = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
        for file, names in gun["parts"].items():
            for o in bpy.data.objects: o.select_set(False)
            made = []
            for n in names:
                o = objs[n]
                dg = bpy.context.evaluated_depsgraph_get()
                me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
                me.transform(yup_inv @ to_gun @ Matrix.Diagonal((gun["scale"] / S,) * 3 + (1,)) @ A @ o.matrix_world)
                c = bpy.data.objects.new(n + "_g", me); bpy.context.scene.collection.objects.link(c)
                c.select_set(True); made.append(c)
            path = os.path.join(out, file + ".glb")
            bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True,
                                      export_animations=False, export_apply=True)
            log("wrote", path, os.path.getsize(path) // 1024, "KB")
    with open(os.path.join(out, "guns.json"), "w") as fh: json.dump(info, fh, indent=1)
    return info

# ------------------------------------------------------------------ a body
def gun_bones(rig, guns):
    """A bone under each hand per gun, its frame the gun space's frame where the fit put the gun."""
    fit_ak = json.load(open(os.path.join(EXP, "akgrip", "fit23.json")))
    fit_cz = json.load(open(os.path.join(EXP, "grip", "fit3.json")))
    places = {
        "gun_rifle.R": ("DEF-hand.R", fit_ak["rel"]["R"], guns["rifle"]["origin"]),
        "gun_rifle.L": ("DEF-hand.L", fit_ak["rel"]["L"], guns["rifle"]["origin"]),
        "gun_pistol.R": ("DEF-hand.R", fit_cz["rel"], guns["pistol"]["origin"]),
    }
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    eb = rig.data.edit_bones
    for name, (hand, rel, origin) in places.items():
        h = eb[hand]
        # gun space -> Frame metres -> hand bone -> armature
        m = h.matrix @ frame_matrix(rel) @ to_gun_space(Vector(origin)).inverted()
        if name == "gun_rifle.L":
            # The support hand under the handguard's middle, its line running on from the forearm (the user: "move
            # the gun to fit his hand better"): fit23 cups the AK at the very back of the handguard, against the
            # magazine, laid straight across it, so the elbow rode at shoulder height. The gun slides back through
            # the hand and turns about the palm's normal (the gun's up: the palm faces it) round the knuckles.
            # (A bone's matrix is the gun frame: its columns are the gun's left, up and barrel.)
            barrel, up = m.col[2].xyz.normalized(), m.col[1].xyz.normalized()
            k = sum((eb[f"DEF-f_{f}.01.L"].head for f in ("index", "middle", "ring", "pinky")), Vector()) / 4
            m = (Matrix.Translation(k) @ Matrix.Rotation(-math.radians(SUPPORT_TURN), 4, up) @ Matrix.Translation(-k)
                 @ Matrix.Translation(-barrel * SUPPORT_SLIDE) @ m)
        b = eb.new(name); b.parent = h; b.use_connect = False; b.use_deform = False
        b.head = Vector((0, 0, 0)); b.tail = Vector((0, 0.05, 0))
        b.matrix = m
        log(name, "at", tuple(round(x, 3) for x in b.head))
    bpy.ops.object.mode_set(mode='OBJECT')
    return fit_ak["pose"], fit_cz["pose"]

FINGERS = ("index", "middle", "ring", "pinky")

def fit_support(rig, meshes, guns, ak_pose, out_json):
    """The support hand's fingers fitted round the AK where gun_rifle.L now holds it (fit23's fingers were fitted at
    the back of the handguard; moved and turned, they stood up straight beside it). As fit_ak.py did for the Roblox
    game: the palm onto the handguard's underside (the gun moves along its up), then each finger curled joint by
    joint from the knuckle until that bone touches the gun, nothing sunk in; the thumb laid along the gun's left side.
    Also measures the right hand's fingers (fit23, unchanged) on the grip. Returns the finger pose; writes every
    finger bone's gap to the gun (mm) to out_json."""
    from mathutils.bvhtree import BVHTree
    objs = load_gun(AK)
    G = to_gun_space(Vector(guns["rifle"]["origin"])) @ Matrix.Diagonal((AK["scale"] / S,) * 3 + (1,)) @ A
    dg = bpy.context.evaluated_depsgraph_get()
    trees = []
    for o in objs.values():
        me = o.evaluated_get(dg).to_mesh()
        trees.append(BVHTree.FromPolygons([G @ o.matrix_world @ v.co for v in me.vertices], [list(p.vertices) for p in me.polygons]))
        o.evaluated_get(dg).to_mesh_clear()
    for o in objs.values(): bpy.data.objects.remove(o)
    def sd(p):   # signed distance to the gun, p in gun space (the parts overlap: the union is the min)
        best = 9.0
        for t in trees:
            loc, n, _, d = t.find_nearest(p)
            if loc is not None: best = min(best, d if (p - loc).dot(n) >= 0 else -d)
        return best
    W = rig.matrix_world
    pb = rig.pose.bones
    for b in pb: b.rotation_mode = 'QUATERNION'; b.matrix_basis = Matrix.Identity(4)
    for n, q in ak_pose.items():
        if n.endswith(".R"): pb[n].rotation_quaternion = Quaternion(q)
    bpy.context.view_layer.update()
    skin = next(o for o in meshes if o.name == "Explorer_Skin")
    def verts_of(bone, w=0.5):
        g = skin.vertex_groups.get(bone)
        return [skin.matrix_world @ v.co for v in skin.data.vertices if g and any(x.group == g.index and x.weight > w for x in v.groups)]
    def radius(bone):   # the finger's thickness: its skin's median distance from the bone (rest pose)
        b = rig.data.bones[bone]; a, c = W @ b.head_local, W @ b.tail_local
        ds = sorted(((v - a) - (c - a) * max(0, min(1, (v - a).dot(c - a) / (c - a).length_squared))).length for v in verts_of(bone))
        return ds[len(ds) // 2] if ds else 0.008
    def gun_inv(side): return (W @ pb["gun_rifle." + side].matrix).inverted()
    def gap(bone, side, rad):
        Gi = gun_inv(side); a, c = W @ pb[bone].head, W @ pb[bone].tail
        return min(sd(Gi @ a.lerp(c, t)) for t in (0.15, 0.35, 0.55, 0.75, 0.95)) - rad
    chains = {f: [f"DEF-f_{f}.0{i}.L" for i in (1, 2, 3)] for f in FINGERS}
    thumb = [f"DEF-thumb.0{i}.L" for i in (1, 2, 3)]
    rad = {b: radius(b) for c in list(chains.values()) + [thumb] for b in c}
    # 1. the palm onto the handguard's underside: the gun moves along its up (in the hand) until the palm's skin is 1 mm off it
    hand_vs = verts_of("DEF-hand.L", 0.6)
    w0 = W @ pb["DEF-hand.L"].head
    i0, p0 = W @ pb["DEF-f_index.01.L"].head, W @ pb["DEF-f_pinky.01.L"].head
    palm_n = -(i0 - w0).cross(p0 - w0).normalized()   # the left palm's normal (mirrored: wrist, index, pinky)
    c0 = sum(hand_vs, Vector()) / len(hand_vs)
    palm = [v for v in hand_vs if (v - c0).dot(palm_n) > 0.004]
    Gi = gun_inv("L")
    palm_gap = min(sd(Gi @ v) for v in palm)
    up = (W @ pb["gun_rifle.L"].matrix).col[1].xyz.normalized()
    shift = palm_gap - 0.001
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    eb = rig.data.edit_bones["gun_rifle.L"]
    eb.matrix = Matrix.Translation(-up * shift) @ eb.matrix   # the gun comes down onto the palm (or up off it)
    bpy.ops.object.mode_set(mode='OBJECT')
    pb = rig.pose.bones   # (the edit-mode trip makes new pose bones)
    for b in pb: b.rotation_mode = 'QUATERNION'
    bpy.context.view_layer.update()
    log("support palm was", round(palm_gap * 1000, 1), "mm off the handguard: the gun moved", round(-shift * 1000, 1), "mm along its up")
    pose = dict(ak_pose)   # the right index stays fit23's, across the trigger
    def palm_of(side):     # the palm's normal (wrist, index and pinky knuckles; mirrored for the left hand)
        w, i, p = (W @ pb[n].head for n in (f"DEF-hand.{side}", f"DEF-f_index.01.{side}", f"DEF-f_pinky.01.{side}"))
        return (i - w).cross(p - w).normalized() * (1 if side == "R" else -1)
    def curl_sign(bone, side):   # which way about the bone's X curls it toward the palm
        q0 = pb[bone].rotation_quaternion.copy(); t0 = W @ pb[bone].tail
        pb[bone].rotation_quaternion = q0 @ Quaternion(Vector((1, 0, 0)), math.radians(15)); bpy.context.view_layer.update()
        s = 1 if ((W @ pb[bone].tail) - t0).dot(palm_of(side)) > 0 else -1
        pb[bone].rotation_quaternion = q0; bpy.context.view_layer.update()
        return s
    def curl(chain, side, lo=-25, hi=115, both=False):
        """each joint from the knuckle out: curled from straight until any bone from it outward (those still
        straight) touches the gun; if one is already in it, opened until none is. The finger wraps the gun."""
        for j, bone in enumerate(chain):
            rest = chain[j:]
            s = curl_sign(bone, side)
            base = pb[bone].rotation_quaternion.copy()   # (from where the bone is: straight, or fit23's)
            def at(deg):
                pb[bone].rotation_quaternion = base @ Quaternion(Vector((1, 0, 0)), math.radians(s * deg)); bpy.context.view_layer.update()
                return min(gap(b, side, rad[b]) for b in rest)
            best = 0
            if at(0) < 0:
                for deg in range(0, lo - 1, -1):
                    if at(deg) >= 0: best = deg; break
                else: best = lo
            else:   # the nearest turn (either way: a curled fingertip may need opening to reach) that touches
                bestg, touch = 9.0, None
                for deg in (sorted(range(lo, hi + 1), key=abs) if both else range(0, hi + 1)):
                    g = at(deg)
                    if g <= 0.0005: touch = deg; break
                    if g < bestg: best, bestg = deg, g
                if touch is not None: best = touch
            at(best)
    def lay_thumb(side):
        """the thumb's base turned (about its X and Z) to lay its outer bones on the gun's left side (gun space +X),
        nothing in it; then curled onto it"""
        th = [f"DEF-thumb.0{i}.{side}" for i in (1, 2, 3)]
        best = None
        for ax in range(-60, 61, 5):
            for az in range(-60, 61, 5):
                pb[th[0]].rotation_quaternion = Quaternion(Vector((1, 0, 0)), math.radians(ax)) @ Quaternion(Vector((0, 0, 1)), math.radians(az))
                for b in th[1:]: pb[b].rotation_quaternion = Quaternion()
                bpy.context.view_layer.update()
                gs = [gap(b, side, rad[b]) for b in th]
                tip = gun_inv(side) @ (W @ pb[th[2]].tail)
                cost = sum(g * g for g in gs[1:] if g > 0) + 400 * sum(g * g for g in gs if g < 0) + (0.0004 if tip.x < 0.005 else 0)
                if best is None or cost < best[0]: best = (cost, pb[th[0]].rotation_quaternion.copy())
        pb[th[0]].rotation_quaternion = best[1]
        curl(th[1:], side, lo=-30, hi=70)
        return th
    for b in [f"DEF-{'f_' + f if f != 'thumb' else 'thumb'}.0{i}.R" for f in ("middle", "ring", "pinky", "thumb") for i in (1, 2, 3)]:
        rad[b] = radius(b)
    done = []
    for f in FINGERS:
        curl(chains[f], "L"); done += chains[f]
    done += lay_thumb("L")
    # the right hand: fit23 wraps the grip (its index across the trigger); only the fingertips and the thumb's tip,
    # which stood off the grip, are curled on from where fit23 has them
    for f in ("f_middle", "f_ring", "f_pinky", "thumb"):
        tip = [f"DEF-{f}.03.R"]
        curl(tip, "R", lo=-30, hi=60, both=True); done += tip
    for n in done: pose[n] = list(pb[n].rotation_quaternion)
    # 3. the report: every finger bone's gap to the gun (mm), both hands
    report = {"L": {}, "R": {}, "palmL": round((min(sd(gun_inv("L") @ v) for v in palm)) * 1000, 1)}
    for side in "LR":
        for f in FINGERS + ("thumb",):
            for i in (1, 2, 3):
                n = f"DEF-{'f_' + f if f != 'thumb' else 'thumb'}.0{i}.{side}"
                report[side][n] = round(gap(n, side, radius(n)) * 1000, 1)
    log("finger gaps to the AK (mm):", json.dumps(report))
    with open(out_json, "w") as fh: json.dump(report, fh, indent=1)
    for b in pb: b.matrix_basis = Matrix.Identity(4)
    return pose

def imported(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    return new

def set_action(rig, act):
    ad = rig.animation_data or rig.animation_data_create()
    ad.action = act
    if act is not None and hasattr(ad, "action_slot") and act.slots: ad.action_slot = act.slots[0]

def sample(rig, act):
    """Every frame's pose (each bone's matrix_basis) as the action plays on this rig."""
    set_action(rig, act)
    f0, f1 = (int(round(x)) for x in act.frame_range)
    sc = bpy.context.scene
    out = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        out.append({pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones})
    set_action(rig, None)
    return out

def bake(rig, game, poses, fingers=None, neck=0.0):
    """Key the poses into a new action (rotations; root and hips also move), with the fitted fingers on every frame
    and the neck pulled back by `neck` (0..1; neckfix)."""
    sys.path.insert(0, EXP)
    import neckfix
    act = bpy.data.actions.new(game); act.use_fake_user = True
    # The clips already baked sit in NLA strips: evaluated on the first update, they overwrote frame 0's pose (every
    # clip's first key was the previous clip's: a fingertip flipped 156 degrees for a frame). Off while baking.
    rig.animation_data.use_nla = False
    set_action(rig, act)
    bpy.context.view_layer.update()
    sc = bpy.context.scene
    for i, pose in enumerate(poses):
        for pb in rig.pose.bones:
            pb.rotation_mode = 'QUATERNION'
            m = pose.get(pb.name, Matrix.Identity(4))
            pb.matrix_basis = m if pb.name in MOVES else Matrix.LocRotScale(None, m.to_quaternion(), None)
            if fingers and pb.name in fingers: pb.rotation_quaternion = Quaternion(fingers[pb.name])
        bpy.context.view_layer.update()
        if neck > 0: neckfix.pull_neck(rig, neck)
        for pb in rig.pose.bones:
            pb.keyframe_insert("rotation_quaternion", frame=i)
            if pb.name in MOVES: pb.keyframe_insert("location", frame=i)
    set_action(rig, None)
    rig.animation_data.use_nla = True
    track = rig.animation_data.nla_tracks.new(); track.name = game
    track.strips.new(game, 0, act)
    return act

def rifle_poses(rig):
    """Mesh2Motion's rifle-idle copied bone for bone, the left wrist IK'd to the source's place from the right hand."""
    sys.path.insert(0, os.path.dirname(MOCAP))   # the Art folder holding the mocap (its build_crew_full finds it)
    import build_crew_full as bcf
    act, n = bcf.copy_clip(rig, RIFLE_SRC, "rifle_src")
    objs = bcf.imported(RIFLE_SRC)
    src = next(o for o in objs if o.type == "ARMATURE")
    sact = src.animation_data.action
    f0, f1 = (int(round(x)) for x in sact.frame_range)
    sc = bpy.context.scene
    offs = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f); W = src.matrix_world
        offs.append((W @ src.pose.bones["hand_l"].head) - (W @ src.pose.bones["hand_r"].head))
    src.animation_data.action = None
    for o in objs: bpy.data.objects.remove(o)
    bpy.data.actions.remove(sact)
    set_action(rig, act)
    W, Wi = rig.matrix_world, rig.matrix_world.inverted()
    up, fore, hand = (rig.pose.bones[k] for k in ("DEF-upper_arm.L", "DEF-forearm.L", "DEF-hand.L"))
    out, moved = [], []
    for i in range(n):
        sc.frame_set(i)
        tgt = W @ rig.pose.bones["DEF-hand.R"].head + offs[min(i, len(offs) - 1)]
        a, b, c = W @ up.head, W @ fore.head, W @ hand.head
        rots = {p: (W @ p.matrix).to_quaternion() for p in (up, fore, hand)}
        L1, L2 = (b - a).length, (c - b).length
        d = min(max((tgt - a).length, abs(L1 - L2) + 1e-4), L1 + L2 - 1e-4)
        u = (tgt - a).normalized()
        pole = (b - a) - u * (b - a).dot(u); pole.normalize()
        cos_a = (L1 * L1 + d * d - L2 * L2) / (2 * L1 * d)
        b2 = a + u * (L1 * cos_a) + pole * (L1 * math.sqrt(max(0.0, 1 - cos_a * cos_a)))
        c2 = a + u * d
        q1 = (b - a).rotation_difference(b2 - a)
        q2 = (q1 @ (c - b)).rotation_difference(c2 - b2)
        for p, head, rot in ((up, a, q1 @ rots[up]), (fore, b2, q2 @ q1 @ rots[fore]), (hand, c2, rots[hand])):
            p.matrix = Wi @ Matrix.LocRotScale(head, rot, None)
            bpy.context.view_layer.update()
        moved.append((c - c2).length)
        out.append({pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones})
    set_action(rig, None)
    bpy.data.actions.remove(act)
    log("rifle stance", n, "frames; support hand moved up to", round(max(moved), 3), "m onto the source's grip")
    return out

def seat_face(meshes):
    """The eyes and brows (Explorer_Face, one material each) are flat pieces in front of a curved face: at the sides
    of the head they stood 1-2 cm proud and floated off it in profile. Press every vertex straight back (+Y: the body
    faces -Y) onto the skin under it, keeping the piece's thickness, its back 1 mm inside the skin: each piece bends
    round the face and stands only ~4 mm proud, from any side (a rigid slide still left the outer ends 1 cm out)."""
    from mathutils.bvhtree import BVHTree
    face = next((o for o in meshes if o.name == "Explorer_Face"), None)
    skin = next((o for o in meshes if o.name == "Explorer_Skin"), None)
    if not face or not skin: return
    import bmesh
    bm = bmesh.new(); bm.from_mesh(face.data)   # a box's flat front would cut through the curved face between its ends
    for _ in range(4):   # halve the long edges (> 6 mm) until none are left
        long = [e for e in bm.edges if e.calc_length() > 0.006]
        if not long: break
        bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
    bm.to_mesh(face.data); bm.free()
    dg = bpy.context.evaluated_depsgraph_get()
    bvh = BVHTree.FromObject(skin.evaluated_get(dg), dg)   # object space; both sit at the origin unturned
    for mi in range(len(face.data.materials)):
        idx = {i for p in face.data.polygons if p.material_index == mi for i in p.vertices}
        if not idx: continue
        vs = [face.data.vertices[i] for i in idx]
        back = max(v.co.y for v in vs)
        moved = []
        for v in vs:
            hit = bvh.ray_cast(Vector((v.co.x, back - 0.05, v.co.z)), Vector((0, 1, 0)), 0.2)[0]
            if hit is None: continue
            to = hit.y + 0.001 - (back - v.co.y)
            moved.append(to - v.co.y); v.co.y = to
        if moved: log("face piece", face.data.materials[mi].name, "pressed back", round(min(moved) * 1000, 1), "to",
                      round(max(moved) * 1000, 1), "mm")

def close_nape(meshes):
    """The hair is the skin's faces above a hairline (build_explorer.py); at the back middle one skin vertex fell
    under the line, so the hair's edge rose 3 cm there and a V of neck showed at the nape. Drop that edge vertex onto
    the line between its two edge neighbours (before the shell is thickened)."""
    import bmesh
    hair = next((o for o in meshes if o.name == "Explorer_Hair"), None)
    if not hair: return
    bm = bmesh.new(); bm.from_mesh(hair.data)
    for v in bm.verts:
        if abs(v.co.x) > 0.005 or v.co.y < 0.08: continue   # the back middle (the body faces -Y)
        nb = [e.other_vert(v) for e in v.link_edges if e.is_boundary]
        if len(nb) == 2 and all(n.co.z < v.co.z - 0.01 for n in nb):
            to = (nb[0].co + nb[1].co) / 2 + Vector((0, 0.002, 0))
            log("nape: hair edge dropped", round((v.co.z - to.z) * 1000), "mm")
            v.co = to
    bm.to_mesh(hair.data); bm.free()

def edge_loops(bm):
    """The open edges as rings: [(verts in order, edges)]."""
    out, seen = [], set()
    for e in bm.edges:
        if not e.is_boundary or e in seen: continue
        ring, edges, v, cur = [e.verts[0]], [], e.verts[0], e
        while True:
            seen.add(cur); edges.append(cur)
            v = cur.other_vert(v)
            nxt = next((x for x in v.link_edges if x.is_boundary and x not in seen), None)
            if nxt is None: break
            ring.append(v); cur = nxt
        out.append((ring, edges))
    return out

def close_shells(meshes):
    """The clothes are shells of the skin's faces per region (build_explorer.py), and the skin under them was cut
    away. Two faults came of it (they show in the blend too):
    - each shell is strips with a ~6 mm slit between them (the body's split seams, pulled apart by the smoothing):
      pale lines round the shirt and the jeans' knees. Weld each slit's two rings together.
    - the row of faces where the jeans meet the boots was in neither, and the skin there was cut: 2-13 cm of nothing
      between the hem and the boot top (the boots looked off the shins). Carry the jeans' hems down inside the
      boots' tops."""
    import bmesh
    by = {o.name: o for o in meshes}
    boot_tops = []
    if "Explorer_Boots" in by:
        bm = bmesh.new(); bm.from_mesh(by["Explorer_Boots"].data)
        for ring, _ in edge_loops(bm):
            c = sum((v.co for v in ring), Vector()) / len(ring)
            r = sum(((v.co - c).xy.length for v in ring)) / len(ring)
            boot_tops.append((c, r, min(v.co.z for v in ring)))
        bm.free()
    for name in ("Explorer_Jeans", "Explorer_Shirt", "Explorer_Boots"):
        o = by.get(name)
        if not o: continue
        bm = bmesh.new(); bm.from_mesh(o.data); bm.normal_update()
        rings =[(r, es, sum((v.co for v in r), Vector()) / len(r)) for r, es in edge_loops(bm)]
        used, bridged, new_faces = set(), 0, []
        for i, (ra, ea, ca) in enumerate(rings):
            if i in used: continue
            # a slit (~6 mm), or two strips overlapping (up to 4 cm, one edge under the other: the layers z-fought)
            best = min(((j, (cb - ca).length) for j, (rb, eb, cb) in enumerate(rings)
                        if j != i and j not in used and len(rb) == len(ra)
                        and (cb - ca).xy.length < 0.015 and abs(cb.z - ca.z) < 0.05), key=lambda t: t[1], default=None)
            if best is None: continue
            j = best[0]; used |= {i, j}
            # weld across the slit: each vertex and its nearest on the other edge meet halfway (a bridge folded the
            # two edges, one partly under the other, into a Z, and the thickened layers crossed: dashed lines)
            rb, n = rings[j][0], len(ra)
            # one to one, round the ring: the turn and direction that pair them closest
            order = min(([rb[(k + s * t) % n] for t in range(n)] for k in range(n) for s in (1, -1)),
                        key=lambda o: sum((u.co - v.co).length for u, v in zip(o, ra)))
            for v, w in zip(ra, order):
                mid = (v.co + w.co) / 2
                v.co = mid; w.co = mid
            bmesh.ops.remove_doubles(bm, verts=list(dict.fromkeys(ra + rb)), dist=1e-5)   # in ring order: a set's order changed build to build
            bridged += 1
        # slits whose two edges have different counts: each vertex of the shorter edge meets its nearest on the
        # longer halfway; the longer's others go onto the middle of their two nearest (already met) neighbours
        for i, (ra, ea, ca) in enumerate(rings):
            if i in used: continue
            best = min(((j, (cb - ca).length) for j, (rb, eb, cb) in enumerate(rings) if j != i and j not in used
                        and 0.6 < len(rb) / len(ra) < 1.67), key=lambda t: t[1], default=None)
            if best is None or best[1] > 0.015: continue
            j = best[0]; used |= {i, j}
            a, b = (ra, rings[j][0]) if len(ra) <= len(rings[j][0]) else (rings[j][0], ra)
            met = []
            for v in a:
                w = min(b, key=lambda u: (u.co - v.co).length)
                mid = (v.co + w.co) / 2
                v.co = mid; w.co = mid.copy(); met.append(w)
            for w in b:
                if w in met: continue
                p, q = sorted(a, key=lambda u: (u.co - w.co).length)[:2]
                w.co = (p.co + q.co) / 2
            bmesh.ops.remove_doubles(bm, verts=list(dict.fromkeys(a + b)), dist=1e-5)
            bridged += 1
        left = [(len(r), round(c.z, 2)) for k, (r, _, c) in enumerate(rings) if k not in used]
        log(name, "open edges left (verts, height):", left)
        hems = 0
        if name == "Explorer_Jeans" and boot_tops:
            for i, (ring, edges, c) in enumerate(rings):
                if i in used or max(v.co.z for v in ring) > 0.4: continue
                bc, br, bz = min((b for b in boot_tops if b[2] > 0.15), key=lambda b: (b[0] - c).xy.length)
                r = sum(((v.co - c).xy.length for v in ring)) / len(ring)
                ext = bmesh.ops.extrude_edge_only(bm, edges=edges)
                for v in (g for g in ext["geom"] if isinstance(g, bmesh.types.BMVert)):
                    d = (v.co - c).xy * (0.9 * br / r)
                    v.co = Vector((bc.x + d.x, bc.y + d.y, bz - 0.03))
                new_faces += [g for g in ext["geom"] if isinstance(g, bmesh.types.BMFace)]
                hems += 1
        # the new faces face the same way as the shell beside them (the shell's thickness goes outward)
        bm.normal_update()
        for f in new_faces:
            near = [g for e in f.edges for g in e.link_faces if g is not f and g not in new_faces]
            if near and sum((g.normal for g in near), Vector()).dot(f.normal) < 0: f.normal_flip()
            f.smooth = True   # shaded with the shell (flat, each thin bridge quad lit on its own: dashed lines)
        bm.to_mesh(o.data); bm.free(); o.data.update()
        log(name, "slits welded", bridged, "hems carried into the boots", hems)

STRAFE_SRC = "strafe-left"   # Mesh2Motion (CC0): it steps to the character's right; mirrored for the left
STRAFES = ("strafe_left", "strafe_right")
BACK_SRC = "walk-backwards"   # Mesh2Motion (CC0): backing up while aiming (walk_back)

# Climbing: game name -> (source file, its clip when the file holds many). Mesh2Motion (CC0) and Quaternius' Universal
# Animation Library 2 (CC0: ClimbUp_1m_RM, a run up onto a 1 m block). All play on the spot except those in TRAVELS,
# which carry the body (travel kept: copy_clip takes a clip's first-to-last hip travel out as loop drift).
UAL2 = os.path.join(MOCAP, "quaternius", "universal_animation_library_2standard", "Universal Animation Library 2 [Standard]",
                    "Unreal-Godot", "UAL2_Standard.glb")
CLIMBS = {"ledge_hang": ("ledge-hang", None), "ledge_climb_up": ("ledge-climb-up", None), "ladder_climb": ("climb-ladder", None),
          "pipe_climb": ("climb-pipe", None), "wall_climb": ("climb-wall", None), "clamber_up": (UAL2, "ClimbUp_1m_RM"),
          "rope_hang": ("rope-hang", None), "rope_swing": ("rope-swing", None)}
TRAVELS = {"ledge_climb_up", "clamber_up"}

def pick_clip(objs, clip):
    """An imported armature playing `clip` alone (a file of many clips: the importer's NLA tracks muted)."""
    arm = next(o for o in objs if o.type == 'ARMATURE')
    if clip:
        for t in arm.animation_data.nla_tracks: t.mute = True
        set_action(arm, bpy.data.actions[clip])
    return arm

def strafe_poses(rig, src, travel=False, clip=None):
    """Mesh2Motion's side-step copied bone for bone (build_crew_full.copy_clip: each bone's turn from rest onto the
    matching bone, the feet their turn only, the hips their place, the loop's drift taken out): as made. With travel,
    the hips' first-to-last travel (the clip's real move, not a loop's drift) is put back. src: a Mesh2Motion name or
    a path; clip: which clip of a file that holds many."""
    sys.path.insert(0, os.path.dirname(MOCAP))
    import build_crew_full as bcf
    bcf.NAMES.setdefault("Head", "DEF-head")   # UAL2's head bone (Mesh2Motion's is "head")
    path = src if src.endswith(".glb") else os.path.join(MOCAP, "mesh2motion", src + ".glb")
    if clip:   # copy_clip plays the file's active clip: make it this one
        plain = bcf.imported
        bcf.imported = lambda p: (lambda objs: (pick_clip(objs, clip), objs)[1])(plain(p))
    src = clip or src
    # Sized by leg length (the recipe): copy_clip moves the hips by the source's own distances, but Mesh2Motion's legs
    # are not this body's, so the planted foot slid (34 cm across one step). Its hips' place is scaled by the ratio of
    # the two hip heights at rest (about the ground under the body), the turns kept.
    objs = imported(path)
    s_arm = pick_clip(objs, clip)
    src_hips = (s_arm.matrix_world @ s_arm.data.bones["pelvis"].head_local).z
    drift = Vector()
    if travel:
        sc = bpy.context.scene
        f0, f1 = (int(round(x)) for x in s_arm.animation_data.action.frame_range)
        at = lambda f: (sc.frame_set(f), s_arm.matrix_world @ s_arm.pose.bones["pelvis"].head)[1].copy()
        drift = at(f1) - at(f0)
    for o in objs: bpy.data.objects.remove(o)
    for a in [a for a in bpy.data.actions if a.users == 0 and (clip or a.name != src)]: bpy.data.actions.remove(a)
    ratio = (rig.matrix_world @ rig.data.bones["DEF-hips"].head_local).z / src_hips
    try:
        act, n = bcf.copy_clip(rig, path, src)
    finally:
        if clip: bcf.imported = plain
    set_action(rig, act)
    sc = bpy.context.scene
    hips = rig.pose.bones["DEF-hips"]
    poses = []
    for i in range(n):
        sc.frame_set(i)
        m = hips.matrix.copy()
        hips.matrix = Matrix.LocRotScale((m.translation + drift * (i / max(1, n - 1))) * ratio, m.to_quaternion(), None)
        bpy.context.view_layer.update()
        poses.append({pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones})
    set_action(rig, None)
    bpy.data.actions.remove(act)
    log(src, "hips scaled by", round(ratio, 3), "(this body's hip height over the source's)")
    return poses

def made_speed(rig, act):
    """A clip's speed as made: how fast its planted toe (the lower one, within 4 cm of the lowest it gets) slides
    over the ground in the clip, which plays on the spot; the body travels the other way at that speed. Returns the
    speed (m/s) and the way the body goes (the slide reversed: armature X, Y)."""
    set_action(rig, act)
    sc = bpy.context.scene
    fps = sc.render.fps / sc.render.fps_base
    f0, f1 = (int(round(x)) for x in act.frame_range)
    W = rig.matrix_world
    toes = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        toes.append({s: W @ rig.pose.bones[f"DEF-toe.{s}"].head for s in "LR"})
    set_action(rig, None)
    floor = min(t[s].z for t in toes for s in "LR")
    speeds, way = [], Vector((0, 0, 0))
    for a, b in zip(toes, toes[1:]):
        s = min("LR", key=lambda k: a[k].z)
        if a[s].z > floor + 0.04 or min("LR", key=lambda k: b[k].z) != s: continue
        d = (b[s] - a[s]).xy
        speeds.append(d.length * fps); way -= Vector((d.x, d.y, 0))
    return (sum(speeds) / len(speeds) if speeds else 0.0), way.xy.normalized()

# The shimmy along a ledge is AUTHORED on the mocap ledge_hang, not captured: none of our mocap has one. Built in
# shimmy_poses below; everything not named there is ledge_hang's own (spine, legs, breathing).
SHIMMY_REACH = 0.30   # m a hand travels along the edge per reach; one cycle (right hand, then left) moves him this far
SHIMMY_CYCLE = 22     # frames a cycle (0.917 s at 24 fps): ledge_hang's 44-frame loop holds two, so it runs underneath seamless
SHIMMY_FLIGHT = {"R": (0.0, 0.38), "L": (0.5, 0.38)}   # each hand's flight in the cycle (start, length); planted otherwise
SHIMMY_NAMES = ("ledge_shimmy_right", "ledge_shimmy_left")

def ease(s):
    """0..1 eased in and out (smootherstep), clamped."""
    s = min(1.0, max(0.0, s))
    return s * s * s * (s * (6 * s - 15) + 10)

def mirror_pose(pose):
    """A pose mirrored across the body: each .L/.R bone takes its partner's turn, flipped as Blender's mirrored paste
    does on a symmetric rig, and the hips' place mirrored."""
    out = {}
    for n, m in pose.items():
        other = n[:-2] + (".R" if n.endswith(".L") else ".L") if n.endswith((".L", ".R")) else n
        loc, q, sc_ = m.decompose()
        out[other] = Matrix.LocRotScale(Vector((-loc.x, loc.y, loc.z)), Quaternion((q.w, q.x, -q.y, -q.z)), sc_)
    return out

def shimmy_poses(rig, hang):
    """Hand over hand along a ledge to his right (-X; he faces -Y), on ledge_hang's pose and breathing. One cycle:
    the right hand lets go, lifts, travels SHIMMY_REACH on an arc and plants, fingers opening as it leaves and closing
    as it lands; the chest follows the reaching hand, the hips a little later, and the legs hang from the hips as a
    damped pendulum driven by the hips' sway (they swing late and a little past); the left hand follows the same way;
    the head looks the way he goes. The arms are straight in the hang, so the body sinks as far as the hands' spread
    needs (both arms keep the hang's own length) and two-bone IK puts each wrist on its target: a planted hand stays
    exactly where it gripped. Plays on the spot: the travel (constant, SHIMMY_REACH a cycle) is taken out of the
    hips, so a planted hand slides back at that speed and the game moves him by it. Two cycles, seamless."""
    sc = bpy.context.scene
    fps = sc.render.fps / sc.render.fps_base
    n = 2 * SHIMMY_CYCLE + 1
    pbs = rig.pose.bones
    order = sorted(pbs, key=lambda p: len(p.parent_recursive))
    rest = {p.name: p.bone.matrix_local for p in pbs}
    rel = {p.name: (rest[p.parent.name].inverted() @ rest[p.name]) if p.parent else rest[p.name] for p in pbs}
    kids = {p.name: [c.name for c in p.children_recursive] + [p.name] for p in pbs}
    fingers = {p.name for p in pbs if p.name.startswith(("DEF-f_", "DEF-thumb"))}
    ex, up, fwd = Vector((-1, 0, 0)), Vector((0, 0, 1)), Vector((0, -1, 0))
    tip = up.cross(ex)   # turning about this tips up toward ex (his right)
    d, C = SHIMMY_REACH, SHIMMY_CYCLE

    def chest_x(p):   # the chest's travel toward his right: it sets off with the right hand (which gets there first) and
        # is done before the cycle ends. Setting off later left him under the old grip as the hand landed, and the
        # wide reach jerked him up 6 cm in 4 frames.
        k = math.floor(p); return d * (k + ease((p - k - 0.02) / 0.72))
    hips_x = lambda p: chest_x(p - 0.06)   # the hips follow a little late
    def hand(s, p):
        """(travel along the edge, flight 0..1 or None) of hand s at phase p."""
        k = math.floor(p); q = p - k; a, ln = SHIMMY_FLIGHT[s]
        f = (q - a) / ln
        return d * (k + ease(f)), (f if 0 < f < 1 else None)

    # The legs: a damped pendulum (0.9 m) hung from the hips, driven by their sway, run from rest for ten cycles so
    # what is kept is its steady swing (periodic: the clip loops).
    # phi > 0: the feet trail toward his left (behind a hips' move to the right).
    g, L, damp, gain = 9.81, 0.9, 2.2, 0.6
    T, sub = C / fps, 20
    dt = 1 / (fps * sub)
    acc = lambda t: (hips_x((t + dt) / T) - 2 * hips_x(t / T) + hips_x((t - dt) / T)) / (dt * dt)
    phi, w, legs = 0.0, 0.0, {}
    for i in range(-10 * C * sub, n * sub):
        if i >= 0 and i % sub == 0: legs[i // sub] = phi
        t = i * dt
        w += (-(g / L) * math.sin(phi) - damp * w + gain * acc(t) * math.cos(phi) / L) * dt
        phi += w * dt

    set_action(rig, hang)
    sc.frame_set(0)
    wrist0 = {s: pbs[f"DEF-hand.{s}"].head.copy() for s in "LR"}
    handq0 = {s: pbs[f"DEF-hand.{s}"].matrix.to_quaternion() for s in "LR"}
    L1 = {s: (rest[f"DEF-forearm.{s}"].translation - rest[f"DEF-upper_arm.{s}"].translation).length for s in "LR"}
    L2 = {s: (rest[f"DEF-hand.{s}"].translation - rest[f"DEF-forearm.{s}"].translation).length for s in "LR"}
    def frame(f, rise_to=None):
        """Frame f's rise (what the arms need) and its pose, raised by rise_to instead when given."""
        p = f / C
        sc.frame_set(f % (2 * C))   # ledge_hang's 44-frame loop: frame 44 is frame 0
        Q = {b.name: b.matrix.to_quaternion() for b in pbs}
        basis0 = {b.name: b.matrix_basis.copy() for b in pbs}
        reach = {s: (pbs[f"DEF-hand.{s}"].head - pbs[f"DEF-upper_arm.{s}"].head).length for s in "LR"}
        hips = pbs["DEF-hips"].head + ex * hips_x(p)
        def turn(bone, q_):
            for k in kids[bone]: Q[k] = q_ @ Q[k]
        def fk(hips):
            M = {}
            for b in order:
                nm = b.name
                if not b.parent: head = b.head.copy()
                elif nm == "DEF-hips": head = hips
                else: head = M[b.parent.name] @ rel[nm].translation
                M[nm] = Matrix.LocRotScale(head, Q[nm], None)
            return M
        # the chest leads the hips: the spine leans toward the way he goes, a third at each joint
        lean = math.atan2(chest_x(p) - hips_x(p), 0.45)
        for b in ("DEF-spine.001", "DEF-spine.002", "DEF-spine.003"): turn(b, Quaternion(tip, lean / 3))
        for s in "LR": turn(f"DEF-thigh.{s}", Quaternion(tip, legs.get(f, 0.0)))
        look = -0.32   # the head turns to his right, the neck taking some
        turn("DEF-neck", Quaternion(up, look * 0.4)); turn("DEF-head", Quaternion(up, look * 0.6))
        target, flight = {}, {}
        for s in "LR":
            along, fl = hand(s, p)
            lift = math.sin(math.pi * fl) if fl is not None else 0.0
            target[s] = wrist0[s] + ex * along + up * 0.018 * lift - fwd * 0.025 * lift   # up and off the edge in flight
            flight[s] = fl
        # he hangs as low as his straight arms let him (each keeps the hang's own length): the wider the hands, the
        # higher the shoulders. A hand in flight holds nothing up, and takes his weight back smoothly as it lands.
        M = fk(hips)
        need = {}
        for s in "LR":
            S = M[f"DEF-upper_arm.{s}"].translation
            flat = (target[s] - S).xy.length
            need[s] = target[s].z - math.sqrt(max(0.0, reach[s] ** 2 - flat ** 2)) - S.z
        held = [s for s in "LR" if flight[s] is None]
        rise = max(need[s] for s in held) if held else max(need.values())
        for s in "LR":
            if flight[s] is not None and held:
                rise += (1 - math.sin(math.pi * flight[s])) * max(0.0, need[s] - rise)
        hips = hips + up * (rise if rise_to is None else rise_to)
        M = fk(hips)
        # two-bone IK: each wrist on its target, the elbow bending back off the wall and a little out (the hang's own
        # arm is straight, so its bend gave no direction: the elbow flared out sideways, a chicken wing)
        for s in "LR":
            S = M[f"DEF-upper_arm.{s}"].translation
            to = target[s] - S
            dist = min(to.length, L1[s] + L2[s] - 1e-5)
            u = to.normalized()
            pole = -fwd + Vector((0.35 if s == "L" else -0.35, 0, 0))
            v = (pole - u * pole.dot(u)).normalized()
            a = math.acos(max(-1.0, min(1.0, (L1[s] ** 2 + dist ** 2 - L2[s] ** 2) / (2 * L1[s] * dist))))
            E = S + L1[s] * (math.cos(a) * u + math.sin(a) * v)
            ua, fa, ha = f"DEF-upper_arm.{s}", f"DEF-forearm.{s}", f"DEF-hand.{s}"
            r1 = (Q[ua] @ Vector((0, 1, 0))).rotation_difference(E - S)
            Q[ua] = r1 @ Q[ua]; Q[fa] = r1 @ Q[fa]
            r2 = (Q[fa] @ Vector((0, 1, 0))).rotation_difference(S + to.normalized() * dist - E)
            Q[fa] = r2 @ Q[fa]
            Q[ha] = handq0[s]   # the hand keeps the grip's turn on the edge
        M = fk(hips - ex * d * p)   # on the spot: the travel comes out (constant: the game moves him by it)
        pose = {}
        for b in order:
            nm = b.name
            parent = M[b.parent.name] if b.parent else Matrix.Identity(4)
            pose[nm] = (parent @ rel[nm]).inverted() @ M[nm]
        for nm in fingers:   # fingers open as the hand leaves the edge and close as it lands
            s = nm[-1]
            o = 0.45 * math.sin(math.pi * flight[s]) if flight[s] is not None else 0.0   # (0.65 read as a wave)
            pose[nm] = Matrix.LocRotScale(None, basis0[nm].to_quaternion().slerp(Quaternion(), o), None)
        return rise, pose
    # The pull up as the leading hand lands came all in 4 frames (5 cm, a hop): he starts pulling a little before it is
    # needed and lets go a little after, eased round the loop, and never hangs lower than his arms allow.
    rises = [frame(f)[0] for f in range(2 * C)]
    m = len(rises)
    ahead = [max(rises[(f + k) % m] for k in range(-2, 5)) for f in range(m)]
    w = (1, 2, 3, 2, 1)
    eased = [sum(wi * ahead[(f + k - 2) % m] for k, wi in enumerate(w)) / sum(w) for f in range(m)]
    poses = [frame(f, max(rises[f % m], eased[f % m]))[1] for f in range(n)]
    set_action(rig, None)
    return poses

def shimmy_marks(rig, act, game):
    """What the game needs to move him by the planted hand: the travel a cycle, its length, the speed, when each hand
    is planted, and how still a planted wrist really is once the travel is put back (should be under 1 cm)."""
    sc = bpy.context.scene
    fps = sc.render.fps / sc.render.fps_base
    side = 1 if game.endswith("right") else -1   # the right shimmy goes -X
    ex = Vector((-side, 0, 0))
    set_action(rig, act)
    f0, f1 = (int(round(x)) for x in act.frame_range)
    world = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        back = ex * SHIMMY_REACH * (f - f0) / SHIMMY_CYCLE
        world.append({s: rig.pose.bones[f"DEF-hand.{s}"].head + back for s in "LR"})
    set_action(rig, None)
    flight = SHIMMY_FLIGHT if side == 1 else {"L": SHIMMY_FLIGHT["R"], "R": SHIMMY_FLIGHT["L"]}
    def flying(s, f):
        q = (f / SHIMMY_CYCLE) % 1; a, ln = flight[s]
        return 0 < (q - a) / ln < 1
    planted, worst = {}, 0.0
    for s in "LR":
        runs, cur = [], []
        for f in range(len(world)):
            if not flying(s, f): cur.append(f)
            elif cur: runs.append(cur); cur = []
        if cur: runs.append(cur)
        planted[s] = [[round(r[0] / fps, 3), round(r[-1] / fps, 3)] for r in runs]
        worst = max([worst] + [(world[f][s] - world[r[0]][s]).length for r in runs for f in r])
    return dict(authored="on the mocap ledge_hang, not captured", direction="right" if side == 1 else "left",
                travel_per_cycle=SHIMMY_REACH, cycle_seconds=round(SHIMMY_CYCLE / fps, 3), cycles=2,
                speed=round(SHIMMY_REACH * fps / SHIMMY_CYCLE, 3), planted_seconds=planted,
                planted_drift_cm=round(100 * worst, 2))

def climb_marks(rig, act, game):
    """Where a baked climbing clip's hands grip, from the body's root (metres; left, forward, up: the body faces -Y,
    +X is its left), for placing him on a ledge, rung or pipe. The grip is the middle finger's curl (the middle of its
    knuckle, two joints and tip): the rung or lip sits in it. On the spot loops (ladder, pipe, wall) the gripping hand
    slides down as the body climbs, so the climb is how far it slides (the lower of the two hands' downward moves each
    frame); a grab (hand) or step (foot) is where it starts sliding, its height in the climb's frame (height + the
    climb so far) one rung's."""
    set_action(rig, act)
    sc = bpy.context.scene
    fps = sc.render.fps / sc.render.fps_base
    f0, f1 = (int(round(x)) for x in act.frame_range)
    pb = rig.pose.bones
    body = lambda v: [round(v.x, 3), round(-v.y, 3), round(v.z, 3)]
    rows = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        r = {}
        for s in "LR":
            ms = [pb[f"DEF-f_middle.0{k}.{s}"] for k in (1, 2, 3)]
            pts = [m.head for m in ms] + [ms[-1].tail]
            r["g" + s] = sum(pts, Vector()) / 4
            r["f" + s] = pb[f"DEF-foot.{s}"].head.copy()
        r["hips"] = pb["DEF-hips"].head.copy()
        r["chest"] = pb["DEF-spine.003"].head.copy()
        rows.append(r)
    set_action(rig, None)
    n = len(rows)
    out = dict(frames=n, seconds=round((n - 1) / fps, 3))
    rest_ankle = rig.data.bones["DEF-foot.L"].head_local.z
    sole = lambda r: min(r["fL"].z, r["fR"].z) - rest_ankle   # the lower foot's sole
    if game == "clamber_up":   # a run up onto a block and on: it starts and ends mid-stride
        third = max(1, n // 3)
        ground, top = min(sole(r) for r in rows[:third]), min(sole(r) for r in rows[-third:])
        out.update(end_move=body(rows[-1]["hips"] - rows[0]["hips"]), ground=round(ground, 3), block_top=round(top, 3),
                   rise=round(top - ground, 3))
        return out
    if game in ("rope_hang", "rope_swing"):
        hi = max("LR", key=lambda s: rows[0]["g" + s].z)   # the upper hand
        out.update(grip={s: body(rows[0]["g" + s]) for s in "LR"}, upper_hand=hi,
                   hands_above_ankles=round(rows[0]["g" + hi].z - min(rows[0]["fL"].z, rows[0]["fR"].z), 3),
                   grip_drift_cm=round(100 * max((r["g" + hi] - rows[0]["g" + hi]).length for r in rows), 1))
        if game == "rope_swing":   # a pendulum from the upper hand: its length to the hips and how far it swings
            arm = [r["hips"] - r["g" + hi] for r in rows]
            ang = [math.degrees(math.atan2(-a.y, -a.z)) for a in arm]   # + forward of straight down
            out.update(hands_to_hips=round(sum(a.length for a in arm) / n, 3), swing_degrees=[round(min(ang), 1), round(max(ang), 1)])
        return out
    if game in ("ledge_hang", "ledge_climb_up"):
        g0 = (rows[0]["gL"] + rows[0]["gR"]) / 2
        out["grip"] = body(g0)
        # The lip the fingers lie on at the first frame: its edge under the knuckles, its top under the fingers (each
        # finger's lowest joint, less half a finger's thickness).
        set_action(rig, act); sc.frame_set(f0)
        F = [(f, s) for f in ("index", "middle", "ring", "pinky") for s in "LR"]
        top = sum(min(min(pb[f"DEF-f_{f}.0{k}.{s}"].head.z for k in (2, 3)), pb[f"DEF-f_{f}.03.{s}"].tail.z) for f, s in F) / len(F) - 0.01
        edge = sum(-pb[f"DEF-f_{f}.01.{s}"].head.y for f, s in F) / len(F)
        # How far forward his body reaches below the lip (knee, chest, a hat's brim): a wall flush under the lip cuts
        # into him by front - lip forward, so the game can stand him off it.
        dg = bpy.context.evaluated_depsgraph_get()
        front = Vector((0, -1e9, 0))
        for o in [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]:
            e = o.evaluated_get(dg); me = e.to_mesh()
            for v in me.vertices:
                p = e.matrix_world @ v.co
                if p.z < top and -p.y > front.y: front = Vector((p.x, -p.y, p.z))
            e.to_mesh_clear()
        set_action(rig, None)
        out["lip"] = [0.0, round(edge, 3), round(top, 3)]
        out["body_front"] = [round(front.x, 3), round(front.y, 3), round(front.z, 3)]   # the furthest forward, under the lip
        out["hands_apart"] = round((rows[0]["gL"] - rows[0]["gR"]).length, 3)
        out["feet"] = body((rows[0]["fL"] + rows[0]["fR"]) / 2)   # the ankles, at the first frame
        out["lip_above_ankles"] = round(top - (rows[0]["fL"].z + rows[0]["fR"].z) / 2, 3)
        out["hips_sway_cm"] = round(100 * max((r["hips"] - rows[0]["hips"]).length for r in rows), 1) if game == "ledge_hang" else None
        held = lambda s: next((i for i, r in enumerate(rows) if (r["g" + s] - rows[0]["g" + s]).length > 0.05), n)
        if game == "ledge_hang":   # how far the gripping hands wander in the loop (the source's: 0.6 cm)
            out["grip_drift_cm"] = round(100 * max((r["g" + s] - rows[0]["g" + s]).length for s in "LR" for r in rows), 1)
        else:
            del out["hips_sway_cm"]
            out["hand_leaves_seconds"] = {s: round(held(s) / fps, 3) for s in "LR"}   # 5 cm from where it gripped
        if game == "ledge_climb_up":
            end = rows[-1]
            out["end_move"] = body(end["hips"] - rows[0]["hips"])   # the hips' move, start to end (the root rises by ledge_top)
            out["ledge_top"] = round((end["fL"].z + end["fR"].z) / 2 - rest_ankle, 3)   # standing on it at the end
        return out
    def climb(keys):
        """The total climb over the clip and each frame's climb so far, from the lower downward move of `keys`."""
        so_far, up = [0.0], 0.0
        for a, b in zip(rows, rows[1:]):
            up += max(0.0, -min(b[k].z - a[k].z for k in keys)); so_far.append(up)
        return up, so_far
    up, so_far = climb(("gL", "gR"))
    rate = up / max(1, n - 1)
    def contacts(k):
        """Where hands (k "g") or feet (k "f") take hold: [seconds, side, height in the climb's frame]."""
        out_ = []
        for s in "LR":
            down = [i for i in range(1, n) if rows[i][k + s].z - rows[i - 1][k + s].z < -0.5 * rate]
            starts = [i for i in down if i - 1 not in down]
            out_ += [(i - 1, s, rows[i - 1][k + s].z + so_far[i - 1]) for i in starts]
        out_.sort()
        out_ = [g for j, g in enumerate(out_) if j == 0 or g[1] != out_[j - 1][1]]   # one pausing mid-slide is one hold
        return [[round(i / fps, 3), s, round(z, 3)] for i, s, z in out_]
    grabs = contacts("g")
    # cycles in the loop: the climb over one hand's grab to its next (a clip may hold several, as the ladder's three)
    same = sorted(b[2] - a[2] for s in "LR" for a, b in zip([g for g in grabs if g[1] == s], [g for g in grabs if g[1] == s][1:]))
    cycles = max(1, round(up / same[len(same) // 2])) if same else 1
    out.update(cycles=cycles, rise_per_cycle=round(up / cycles, 3))
    held =[rows[i]["g" + s] for i in range(1, n) for s in "LR" if rows[i]["g" + s].z - rows[i - 1]["g" + s].z < -0.5 * rate]
    grip = sum(held, Vector()) / max(1, len(held))
    mean = lambda k: sum((r[k] for r in rows), Vector()) / n
    out.update(climb_per_loop=round(up, 3), speed=round(up * fps / max(1, n - 1), 3),
               grip=body(grip), hands_apart=round(sum(abs(r["gL"].x - r["gR"].x) for r in rows) / n, 3),
               hips_behind_grip=round(mean("hips").y - grip.y, 3), chest_behind_grip=round(mean("chest").y - grip.y, 3),
               grabs=grabs, grab_gaps=[round(b[2] - a[2], 3) for a, b in zip(grabs, grabs[1:])], steps=contacts("f"))
    return out

LOOKS = {
    "explorer": dict(blend="explorer_new.blend", out="explorer_full.glb", skin=None),
    # Wade is white: a fair skin in place of the blend's tan (linear RGB).
    "wade": dict(blend="explorer_wade.blend", out="wade_full.glb", skin=(0.80, 0.52, 0.40, 1.0)),
}

def build_body(who, guns):
    look = LOOKS[who]
    bpy.ops.wm.open_mainfile(filepath=os.path.join(EXP, "out", look["blend"]))
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    assert rig.matrix_world == Matrix.Identity(4), "the rig must sit at the origin unturned"
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    close_nape(meshes)
    close_shells(meshes)
    for o in meshes:   # bake the shell thickness (Solidify) into the mesh; keep the Armature modifier
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            if m.type != 'ARMATURE': bpy.ops.object.modifier_apply(modifier=m.name)
    if look["skin"]:
        mat = bpy.data.materials["Explorer_Skin_Mat"]
        bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = look["skin"]
        mat.diffuse_color = look["skin"]
    display_colours()
    seat_face(meshes)
    ak_fingers, cz_fingers = gun_bones(rig, guns)
    ak_fingers = fit_support(rig, meshes, guns, ak_fingers, os.path.join(MODELS, look["out"].replace(".glb", "_grip.json")))

    src = imported(UAL)
    q = next(o for o in src if o.type == 'ARMATURE')
    # The rig is the source skeleton fitted into the body: report how far its rest frames are from the source's.
    worst = max((rig.data.bones[b.name].matrix_local.to_quaternion().rotation_difference(
        (q.matrix_world.to_quaternion() @ b.matrix_local.to_quaternion())).angle * 57.3)
        for b in q.data.bones if b.name in rig.data.bones)
    log("rest frames vs the source's: worst", round(worst, 1), "deg")
    for o in src: bpy.data.objects.remove(o)
    rig.animation_data_create()
    made = []
    for game, name in CLIPS.items():
        poses = sample(rig, bpy.data.actions[name])
        pistol = game == "pistol_aim"
        bake(rig, game, poses, fingers=cz_fingers if pistol else None, neck=0.5 if pistol else 0.0)
        made.append(f"{game}({len(poses)})")
    bake(rig, "rifle_aim", rifle_poses(rig), fingers=ak_fingers, neck=0.75)
    made.append("rifle_aim")
    # The slide along cover (PlayerCover): a side-step each way, played at its own pace. Each is named by the way its
    # body goes (measured from its planted toes; the body faces -Y, so +X is its left): Mesh2Motion's "strafe-left"
    # steps to the character's right.
    # Mesh2Motion's "strafe-right" slides its own planted foot 10 cm sideways each step (in the clip, even moved along
    # its own way), so the step the other way is its clean "strafe-left" mirrored across the body: each .L/.R bone
    # takes its partner's turn, flipped as Blender's mirrored paste does on a symmetric rig.
    clean = strafe_poses(rig, STRAFE_SRC)
    named = {}
    for i, poses in enumerate((clean, [mirror_pose(p) for p in clean])):
        src = (STRAFE_SRC, STRAFE_SRC + " mirrored")[i]
        act = bake(rig, f"strafe_{i}", poses)
        speed, way = made_speed(rig, act)
        game = "strafe_left" if way.x > 0 else "strafe_right"
        assert game not in named, f"both side-steps go the same way ({src})"
        named[game] = round(speed, 3)
        track = rig.animation_data.nla_tracks[f"strafe_{i}"]
        act.name = track.name = game
        log(game, f"(Mesh2Motion {src}) made at", round(speed, 3), "m/s, the body going", tuple(round(v, 2) for v in way))
        made.append(game)
    # The backward walk (backing up while aiming), copied the same way and played as made.
    act = bake(rig, "walk_back", strafe_poses(rig, BACK_SRC))
    speed, way = made_speed(rig, act)
    assert way.y > 0.9, f"walk_back should carry the body backward (+Y), it goes {tuple(way)}"
    log("walk_back (Mesh2Motion", BACK_SRC + ") made at", round(speed, 3), "m/s, the body going", tuple(round(v, 2) for v in way))
    made.append("walk_back")
    # Climbing, copied the same way and played as made; where each grips goes beside the model for the game.
    marks = {"_about": "metres from the root, [left, forward, up]; build_roblox_body.climb_marks says how each is measured"}
    for game, (src, clip) in CLIMBS.items():
        act = bake(rig, game, strafe_poses(rig, src, travel=game in TRAVELS, clip=clip))
        marks[game] = climb_marks(rig, act, game)
        log(game, "(" + (clip or src) + ")", json.dumps(marks[game]))
        made.append(game)
    # The climb-up's ends against the clips it joins: the farthest any joint sits from the hang's first pose and from
    # the idle's first pose (hips over the same spot, the root raised by the ledge top at the end), so the game knows
    # how much a cross-fade hides.
    def pose_gap(a, fa, b, fb, rise=0.0):
        pts = []
        for act, f, z in ((a, fa, rise), (b, fb, 0.0)):
            set_action(rig, act); bpy.context.scene.frame_set(f)
            h = rig.pose.bones["DEF-hips"].head
            pts.append({p.name: p.head - Vector((h.x, h.y, z)) for p in rig.pose.bones if p.name.startswith("DEF-")})
        set_action(rig, None)
        return round(100 * max((pts[0][k] - pts[1][k]).length for k in pts[0]), 1)
    up, top = bpy.data.actions["ledge_climb_up"], marks["ledge_climb_up"]["ledge_top"]
    marks["ledge_climb_up"]["first_vs_hang_cm"] = pose_gap(up, int(up.frame_range[0]), bpy.data.actions["ledge_hang"], 0)
    marks["ledge_climb_up"]["last_vs_idle_cm"] = pose_gap(up, int(up.frame_range[1]), bpy.data.actions["idle"], 0, top)
    # The shimmy: AUTHORED on the mocap ledge_hang, not captured (shimmy_poses), to his right and mirrored for the left.
    right = shimmy_poses(rig, bpy.data.actions["ledge_hang"])
    for game, poses in zip(SHIMMY_NAMES, (right, [mirror_pose(p) for p in right])):
        act = bake(rig, game, poses)
        marks[game] = shimmy_marks(rig, act, game)
        log(game, "(authored on ledge_hang, not mocap)", json.dumps(marks[game]))
        made.append(game)
    with open(os.path.join(MODELS, look["out"].replace(".glb", "_climb.json")), "w") as f: json.dump(marks, f, indent=1)
    log("clips", " ".join(made))
    for a in list(bpy.data.actions):
        if a.name not in CLIPS and a.name not in STRAFES and a.name not in CLIMBS and a.name not in SHIMMY_NAMES \
                and a.name not in ("rifle_aim", "walk_back"):
            bpy.data.actions.remove(a)
    for pb in rig.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    out = os.path.join(MODELS, look["out"])
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    for o in meshes: o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_skins=True, export_apply=False, export_yup=True)
    log("wrote", out, os.path.getsize(out) // 1024, "KB")

def main():
    who = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "explorer"
    guns_json = os.path.join(MODELS, "Guns", "guns.json")
    if who == "guns" or not os.path.exists(guns_json): guns = build_guns()
    else: guns = json.load(open(guns_json))
    if who != "guns": build_body(who, guns)

if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc(); sys.exit(1)
