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
    "pistol_reload": "Pistol_Reload",   # an upper-body layer while reloading (FullBody.Draw reload:), timed to the reload
    "crouch_idle": "Crouch_Idle_Loop", "crouch_walk": "Crouch_Fwd_Loop",   # Ctrl's crouch (FullBody.CrouchGait)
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

def taubin(bm, verts, iters, lam=0.5, mu=-0.53):
    """Smooth without shrinking (Taubin): a step toward the neighbours' middle, then a slightly bigger one back."""
    for _ in range(iters):
        for k in (lam, mu):
            mid = {v: sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges)
                   for v in verts if v.link_edges}
            for v, m in mid.items(): v.co += (m - v.co) * k

def fix_hair(meshes):
    """The hair was the mannequin's faces above a hairline, pushed out 16 mm and 10 mm thick: a helmet. Its edge
    jumped 10 cm at the temples and zigzagged at the back of the sides (flaps down onto the neck), two holes at the
    back of the sides showed the scalp, and the edge was a blunt 2.6 cm rim. It is made again from the scalp under it
    (the skin is whole there): cut along a smooth hairline (LINE: high on the forehead, short sideburns, low at the
    nape), smoothed, and stood off the scalp 12 mm, tapering to 2 mm at its edge so the edge lies on the scalp.
    Not under a hat (Wade's hair meets his beard)."""
    import bmesh
    by = {o.name: o for o in meshes}
    hair, skin = by.get("Explorer_Hair"), by.get("Explorer_Skin")
    if not hair or not skin or "Explorer_HatCrown" in by: return
    hz = next(o for o in bpy.data.objects if o.type == 'ARMATURE').data.bones["DEF-head"].head_local.z
    heads = [v.co for v in skin.data.vertices if v.co.z > hz + 0.03]
    c = sum((p.xy for p in heads), Vector((0, 0))) / len(heads)
    # the hairline's height over the head bone, by the angle round the head from the front middle (both sides alike):
    # the forehead, the temples a little higher, down to short sideburns where the ears would be, round to the nape
    LINE = ((0, 0.206), (35, 0.198), (60, 0.178), (80, 0.135), (95, 0.08), (108, 0.09), (135, 0.07), (180, 0.048))
    def line(p):
        d = p.xy - c
        a = math.degrees(math.atan2(abs(d.x), -d.y))
        for (a0, z0), (a1, z1) in zip(LINE, LINE[1:]):
            if a <= a1:
                t = (a - a0) / (a1 - a0); t = t * t * (3 - 2 * t)
                return hz + z0 + (z1 - z0) * t
        return hz + LINE[-1][1]
    bm = bmesh.new(); bm.from_mesh(skin.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.co.z < hz - 0.02 for v in f.verts)], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # cut along the line: split each edge where it crosses, then each face between its two cuts; drop what's below
    s = {v: v.co.z - line(v.co) for v in bm.verts}
    cut = set()
    for e in list(bm.edges):
        a, b = e.verts
        if (s[a] < 0) != (s[b] < 0):
            _, nv = bmesh.utils.edge_split(e, a, s[a] / (s[a] - s[b]))
            s[nv] = 0.0; cut.add(nv)
    for f in list(bm.faces):
        on = [v for v in f.verts if v in cut]
        if len(on) == 2 and not any(e for e in on[0].link_edges if e.other_vert(on[0]) is on[1]):
            bmesh.utils.face_split(f, on[0], on[1])
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if sum(s[v] for v in f.verts) < 0], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # only the piece on the head (a loose bit of the hands or the neck would be the wrong colour)
    parts, seen = [], set()
    for v in bm.verts:
        if v in seen: continue
        stack, part = [v], []
        seen.add(v)
        while stack:
            u = stack.pop(); part.append(u)
            for e in u.link_edges:
                w = e.other_vert(u)
                if w not in seen: seen.add(w); stack.append(w)
        parts.append(part)
    top = max(parts, key=lambda p: max(u.co.z for u in p))
    bmesh.ops.delete(bm, geom=[u for p in parts if p is not top for u in p], context="VERTS")
    taubin(bm, [v for v in bm.verts if not v.is_boundary], 4)
    bm.normal_update()
    from mathutils.kdtree import KDTree
    edge = [v for v in bm.verts if v.is_boundary]
    kd = KDTree(len(edge))
    for i, v in enumerate(edge): kd.insert(v.co, i)
    kd.balance()
    outward = {v: v.normal * (0.002 + 0.010 * min(1.0, kd.find(v.co)[2] / 0.035)) for v in bm.verts}
    for v, d in outward.items(): v.co += d
    me = hair.data
    # the skin's weights come with it, by group number: the hair object's groups become the skin's, in order (first:
    # removing a group clears its weights)
    for g in list(hair.vertex_groups): hair.vertex_groups.remove(g)
    for g in skin.vertex_groups: hair.vertex_groups.new(name=g.name)
    bm.to_mesh(me); bm.free(); me.update()
    assert any(v.groups for v in me.vertices), "the hair lost its weights"
    log("hair made again from the scalp:", len(me.vertices), "vertices; its line cut through", len(cut), "edges")

def smooth_weights(o, iters, f, groups=None, keep=None):
    """Blur the skin weights over the mesh (each vertex toward its neighbours', `iters` times): where the mannequin's
    plates met, the weights jumped from one bone to the next and the surface tore or folded when it bent. With
    `groups`, only those groups are blurred, and each vertex keeps its share of them; `keep(i)` False leaves i alone."""
    me = o.data
    names = [g.name for g in o.vertex_groups]
    W = [{names[g.group]: g.weight for g in v.groups} for v in me.vertices]
    nbr = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices; nbr[a].append(b); nbr[b].append(a)
    inn = (lambda n: True) if groups is None else (lambda n: n in groups)
    sel = [i for i, w in enumerate(W) if nbr[i] and (keep is None or keep(i)) and any(inn(n) for n in w)]
    for _ in range(iters):
        new = {}
        for i in sel:
            own = {n: x for n, x in W[i].items() if inn(n)}
            acc = {}
            for j in nbr[i]:
                for n, x in W[j].items():
                    if inn(n): acc[n] = acc.get(n, 0.0) + x / len(nbr[i])
            sa, so = sum(acc.values()), sum(own.values())
            mix = {n: own.get(n, 0.0) * (1 - f) + (acc.get(n, 0.0) / sa * so if sa else 0.0) * f
                   for n in set(own) | set(acc)}
            new[i] = {**{n: x for n, x in W[i].items() if not inn(n)}, **mix}
        for i, w in new.items(): W[i] = w
    for i in sel:
        for g in list(me.vertices[i].groups): o.vertex_groups[g.group].remove([i])
        for n, x in W[i].items():
            if x > 0.002: o.vertex_groups[n].add([i], x, "REPLACE")
    return len(sel)

def flush_shirt(shirt):
    """The shirt stood 14 mm off the body with folds where the mannequin's plates met (a crumple on the left
    shoulder, a fold under the chest that split open as he moved). Smoothed without shrinking, then drawn 4 mm in
    toward the body (none of the body is left under it) away from its open edges, which stay where they meet the
    skin (the collar, the cuffs, the hem); and its weights blurred so it bends in one piece."""
    import bmesh
    from mathutils.kdtree import KDTree
    bm = bmesh.new(); bm.from_mesh(shirt.data)
    # where the plates met the surface folds back on itself (an S-shaped pleat under the chest): the middle strip
    # faces into the body. Weld each of its upper points down onto the point below it so the pleat closes flat.
    # torso only: measured from the nearest bone instead, the shoulders and collar folded shut too (sleeves came away)
    def inward(f):
        c = f.calc_center_median(); r = Vector((c.x, c.y, 0))
        return abs(c.x) < 0.18 and 1.0 < c.z < 1.38 and r.length > 1e-4 and f.normal.dot(r.normalized()) < -0.3
    def pleats():
        return [f for f in bm.faces if inward(f)]
    welded = 0
    for _ in range(4):
        bad = pleats()
        if not bad: break
        pv = {v for f in bad for v in f.verts}; tmap, used = {}, set()
        for v in sorted(pv, key=lambda v: -v.co.z):
            if v in used: continue
            below = [e.other_vert(v) for e in v.link_edges if e.other_vert(v) in pv and e.other_vert(v) not in tmap
                     and v.co.z - e.other_vert(v).co.z > 0.5 * e.calc_length()]
            if below:
                u = min(below, key=lambda u: u.co.z); tmap[v] = u; used.add(u)
        if not tmap: break
        bmesh.ops.weld_verts(bm, targetmap=tmap); welded += len(tmap)
    for f in pleats():  # the last few small inward faces (a couple of cm² each) shrink to a point
        if f.is_valid: bmesh.ops.pointmerge(bm, verts=list(f.verts), merge_co=f.calc_center_median())
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)
    print("[roblox body] shirt pleats closed:", welded, "points welded,", len(pleats()), "inward faces left")
    edge = [v for v in bm.verts if v.is_boundary]
    kd = KDTree(len(edge))
    for i, v in enumerate(edge): kd.insert(v.co, i)
    kd.balance()
    # the collar (fit_collar made it round and even) is left as it is: smoothing near it made it jagged again
    rig = next(m.object for m in shirt.modifiers if m.type == 'ARMATURE')
    nb = rig.data.bones["DEF-neck"].head_local.z
    neck = [v.co.copy() for v in edge if v.co.z > nb - 0.1]
    near_collar = lambda v: any((v.co - c).length < 0.015 for c in neck)
    inner = [v for v in bm.verts if not v.is_boundary and not near_collar(v)]
    # the welded seams left ragged ridges on the torso (one across the chest under the pecs): find the points standing
    # 3.5 mm off their neighbours' middle and smooth them and a ring round them hard (without shrinking: plain
    # smoothing drew the sleeves into tubes), then the whole shirt gently. The arms (out at the sides) are left be.
    ironed = set()
    mid = lambda v: sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges)
    torso = [v for v in inner if abs(v.co.x) < 0.24]
    for _ in range(3):
        rough = {v for v in torso if v.link_edges and (v.co - mid(v)).length > 0.0035}
        if not rough: break
        rough |= {e.other_vert(v) for v in rough for e in v.link_edges
                  if not e.other_vert(v).is_boundary and abs(e.other_vert(v).co.x) < 0.24}
        ironed |= rough
        taubin(bm, list(rough), 10)
    taubin(bm, inner, 8)
    bm.normal_update()
    for v in inner:
        d = kd.find(v.co)[2]
        v.co -= v.normal * 0.004 * min(1.0, d / 0.04)
    hung = drape_torso(bm, shirt, edge)
    bm.to_mesh(shirt.data); bm.free(); shirt.data.update()
    log("shirt hangs straight down from the chest:", hung, "vertices let out")
    n = smooth_weights(shirt, 8, 0.5)
    log("shirt drawn in flush and smoothed (", len(ironed), "ragged vertices ironed );", n, "vertices' weights blurred")

def drape_torso(bm, shirt, edge, bins=48):
    """A shirt hangs from the chest; it doesn't tuck in under the pecs and in at the waist like the body does (that
    read as a bust and a wasp waist). Round the torso, each point between the hem and the widest point of the chest
    is let out to at least the straight line from the hem up to that widest point."""
    import math
    spine = {g.index for g in shirt.vertex_groups if g.name.startswith(("DEF-spine", "DEF-hips"))}
    dl = bm.verts.layers.deform.active
    torso = [v for v in bm.verts if sum(w for g, w in v[dl].items() if g in spine) > 0.5]
    hem = min(v.co.z for v in edge if abs(v.co.x) < 0.2)
    cy = sum(v.co.y for v in torso) / len(torso)
    polar = lambda v: (math.atan2(v.co.y - cy, v.co.x), Vector((v.co.x, v.co.y - cy)).length)
    slot = lambda a: int((a + math.pi) / (2 * math.pi) * bins) % bins
    # cloth bridges hollows: the groove between the pecs (and down the spine) is let out to each slice's convex outline
    from mathutils.geometry import convex_hull_2d, intersect_line_line_2d
    rig = next(m.object for m in shirt.modifiers if m.type == 'ARMATURE')
    o = Vector((0.0, cy)); top_z = rig.data.bones["DEF-neck"].head_local.z - 0.015   # up to the collar
    bridged = 0
    for k in range(int((top_z - hem) / 0.01) + 1):
        z0 = hem + 0.01 + k * 0.01
        sl = [v for v in torso if z0 - 0.02 < v.co.z < z0 + 0.02]
        if len(sl) < 6: continue
        pts = [v.co.xy for v in sl]; hull = [pts[i] for i in convex_hull_2d(pts)]
        for v in sl:
            if v.is_boundary or not (z0 - 0.005 < v.co.z <= z0 + 0.005): continue
            d = v.co.xy - o
            if d.length < 1e-4: continue
            hits = [intersect_line_line_2d(o, o + d.normalized() * 1.0, hull[i], hull[i - 1]) for i in range(len(hull))]
            hits = [h for h in hits if h is not None]
            if not hits: continue
            r = max((h - o).length for h in hits)
            if d.length < r - 0.001:
                p = o + d.normalized() * min(r, d.length + 0.015); v.co.x, v.co.y = p.x, p.y; bridged += 1
    top, low = {}, {}
    for v in torso:
        a, r = polar(v); b = slot(a)
        if 1.18 < v.co.z < 1.36 and r > top.get(b, (0, 0))[0]: top[b] = (r, v.co.z)
        if v.co.z < hem + 0.03: low.setdefault(b, []).append(r)
    n = 0
    for v in torso:
        a, r = polar(v); b = slot(a)
        if b not in top or b not in low or v.is_boundary: continue
        (rt, zt), rh = top[b], sum(low[b]) / len(low[b])
        if not hem + 0.01 < v.co.z < zt: continue
        want = rh + (rt - rh) * (v.co.z - hem) / (zt - hem)
        want = r + (want - r) * min(1.0, max(0.0, (abs(math.cos(a)) - 0.3) / 0.5))   # the sides; the belly stays
        if r < want - 1e-5:
            k = want / r; v.co.x *= k; v.co.y = cy + (v.co.y - cy) * k; n += 1
    return f"{bridged} over hollows, {n} down from the chest"

def sink_skin(skin, shirt, rig, clear=0.012):
    """Skin left a few mm under the shirt below the collar (round the collarbones) shaded the shirt with speckles
    (its shadow) once the shirt was drawn in flush. Up to the collar, any skin within `clear` under the shirt's
    outside is sunk that far under it, along its own normal (the neck in the collar's opening is above it)."""
    from mathutils.bvhtree import BVHTree
    nb = rig.data.bones["DEF-neck"].head_local.z
    tree = BVHTree.FromPolygons([v.co for v in shirt.data.vertices], [p.vertices for p in shirt.data.polygons])
    sunk = 0
    for v in skin.data.vertices:
        if not (nb - 0.25 < v.co.z < nb + 0.03) or abs(v.co.x) > 0.17: continue   # the torso, not the arms at the cuffs
        loc, n, _, d = tree.find_nearest(v.co, clear)
        if loc is None: continue
        depth = (loc - v.co).dot(n)   # how far under the shirt's outside, along its normal
        if depth < clear:
            v.co -= v.normal * (clear - depth); sunk += 1
    skin.data.update()
    log("skin sunk under the shirt below the collar:", sunk, "vertices")

ARM = {f"DEF-{b}.{s}" for b in ("shoulder", "upper_arm", "forearm", "hand") for s in "LR"}

def smooth_arms(skin):
    """The arms' skin pinched at the wrist and creased at the elbow and armpit: the mannequin's weights cross from
    one bone to the next in a narrow band. The arm bones' weights are blurred along the arm (the fingers left be)."""
    names = [g.name for g in skin.vertex_groups]
    fingers = {i for i, v in enumerate(skin.data.vertices)
               if any(names[g.group].startswith(("DEF-f_", "DEF-thumb")) and g.weight > 0.01 for g in v.groups)}
    n = smooth_weights(skin, 6, 0.5, groups=ARM, keep=lambda i: i not in fingers)
    log("arms: weights blurred on", n, "skin vertices")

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
                        and ((cb - ca).xy.length < 0.015 and abs(cb.z - ca.z) < 0.05 or (cb - ca).length < 0.03)),
                       key=lambda t: t[1], default=None)   # (or 3 cm apart any way: the left sleeve's slit runs across the arm)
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
        # a slit inside one strip is one thin loop (the shirt's ~1 cm one across the chest under the pecs, seen
        # through from the side): zip it shut from its two far ends, each step on one side meeting the same on the other
        for i, (ra, ea, ca) in enumerate(rings):
            n = len(ra)
            if i in used or n < 6 or n % 2: continue
            a = max(range(n), key=lambda k: (ra[k].co - ra[(k + n // 2) % n].co).length)   # its ends, half a ring apart
            pairs = [(ra[(a + k) % n], ra[(a - k) % n]) for k in range(1, n // 2)]
            if max((v.co - w.co).length for v, w in pairs) > 0.02: continue   # an opening (neck, cuff), not a slit
            used.add(i)
            for v, w in pairs:
                mid = (v.co + w.co) / 2
                v.co = mid; w.co = mid.copy()
            bmesh.ops.remove_doubles(bm, verts=list(dict.fromkeys(ra)), dist=1e-5)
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

def fit_shirt(shirt, jeans, hem):
    """The shirt's last 15 cm were the mannequin's waist plates: folded, overlapping strips flaring off the waist,
    with ragged flaps at the sides, and the jeans' waistband showing between them and the belt. They are cut away
    where the shirt is clean and made again: rings round the body tapering from the shirt's outline at the cut to
    1.2 cm outside the jeans at the belt's top, its hem. Each new vertex takes the weights of the old shirt nearest it."""
    import bmesh
    from mathutils.geometry import convex_hull_2d, intersect_line_line_2d
    from mathutils.kdtree import KDTree
    cut, lvl, N = hem + 0.15, hem - 0.002, 48   # the hem hangs 3 mm over the belt's top, outside it
    me = shirt.data
    names = [g.name for g in shirt.vertex_groups]
    old = [(v.co.copy(), {names[g.group]: g.weight for g in v.groups}) for v in me.vertices if v.co.z < cut + 0.03]
    kd = KDTree(len(old))
    for i, (p, _) in enumerate(old): kd.insert(p, i)
    kd.balance()
    def outline(pts):
        return [pts[i] for i in convex_hull_2d(pts)]
    top = outline([v.co.xy for v in me.vertices if abs(v.co.z - (cut + 0.01)) < 0.012])
    hips = outline([v.co.xy for v in jeans.data.vertices if abs(v.co.z - (hem - 0.01)) < 0.012])
    c = sum(hips, Vector((0, 0))) / len(hips)
    def reach(h, d):
        for a, b in zip(h, h[1:] + h[:1]):
            x = intersect_line_line_2d(c, c + d * 2.0, a, b)
            if x: return (x - c).length
        return 0.15
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if any(v.co.z < cut for v in f.verts)], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # the cut's edge: the open loop round the waist (the biggest one low on the body)
    loops = [r for r in edge_loops(bm) if sum(v.co.z for v in r[0]) / len(r[0]) < cut + 0.08]
    edge, edge_es = max(loops, key=lambda r: len(r[0]))
    dirs = [Vector((math.sin(a), -math.cos(a))) for a in (math.tau * s / N for s in range(N))]   # from the front round
    rings = []
    zs = [cut - 0.035, cut - 0.07, cut - 0.105, lvl]
    for z in zs:
        t = (cut - z) / (cut - lvl); e = t * t * (3 - 2 * t)
        # it dips at the front as the belt does (close_waist's dip), or a strip of jeans showed between them
        rings.append([bm.verts.new((c + d * (reach(top, d) + (reach(hips, d) + 0.012 - reach(top, d)) * e)).to_3d()
                                   + Vector((0, 0, z - 0.015 * max(0.0, -d.y) ** 2 * e)))
                      for d in dirs])
    new_faces = []
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(N):
            new_faces.append(bm.faces.new((r0[i], r0[(i + 1) % N], r1[(i + 1) % N], r1[i])))
    # join the cut's edge to the first ring: each edge vertex to the ring vertex nearest its direction
    ring0 = rings[0]
    def slot(v):
        d = v.co.xy - c
        return int(round((math.atan2(d.x, -d.y) % math.tau) / math.tau * N)) % N
    ev = edge
    for a, b in zip(ev, ev[1:] + ev[:1]):
        sa, sb = slot(a), slot(b)
        if sa == sb:
            new_faces.append(bm.faces.new((a, b, ring0[sa])))
        else:
            step = 1 if (sb - sa) % N < N // 2 else -1
            k = sa
            while k != sb:
                nk = (k + step) % N
                new_faces.append(bm.faces.new((a, ring0[k], ring0[nk]) if step > 0 else (a, ring0[nk], ring0[k])))
                k = nk
            new_faces.append(bm.faces.new((a, b, ring0[sb])))
    for f in new_faces: f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    if sum(f.normal.xy.dot(f.calc_center_median().xy - c) for f in new_faces) < 0:
        for f in bm.faces: f.normal_flip()   # the whole shell faces out (its thickness goes in)
    made = [v for r in rings for v in r]
    bm.verts.index_update()
    ids = [v.index for v in made]
    bm.to_mesh(me); bm.free(); me.update()
    for i in ids:
        v = me.vertices[i]
        near = kd.find_n(v.co, 4)
        w = {}
        for _, j, dist in near:
            for n, x in old[j][1].items(): w[n] = w.get(n, 0.0) + x / len(near)
        s = sum(w.values()) or 1.0
        for n, x in w.items():
            if x / s >= 0.01: shirt.vertex_groups[n].add([i], x / s, "REPLACE")
    log("shirt below", round(cut, 3), "made again:", len(ids), "vertices, its hem at", round(lvl, 3))

def fit_collar(shirt, skin, rig):
    """The shirt's neck was the mannequin's plates' edge: a wide, square, ragged hole with tabs standing up at the
    shoulders and bare skin across their tops. The tabs are pressed down on the body, the edge moved out onto the hole's
    smooth outline, and the hole filled: rings over the shoulders closing in to a round crew neck 6 mm off the neck
    at the neck's foot (4 cm lower at the front, as a T-shirt sits), and a 1.1 cm band leaning in on the neck. Heights are a field of rays cast
    straight down onto the skin (nearest points jumped between the neck's wall and the shoulders: spikes), smoothed
    round the neck. Each new vertex takes the weights of the old shirt nearest it."""
    import bmesh
    from mathutils.geometry import convex_hull_2d, intersect_line_line_2d
    from mathutils.kdtree import KDTree
    from mathutils.bvhtree import BVHTree
    N, me = 32, shirt.data
    nb = rig.data.bones["DEF-neck"].head_local.z   # the neck's base (1.488 on the Explorer)
    neck = [v.co.xy for v in skin.data.vertices if nb + 0.052 < v.co.z < nb + 0.072 and abs(v.co.x) < 0.07]   # the column, above its flare
    neck = [neck[i] for i in convex_hull_2d(neck)]
    lo = Vector((min(p.x for p in neck), min(p.y for p in neck))); hi = Vector((max(p.x for p in neck), max(p.y for p in neck)))
    c = (lo + hi) / 2
    def reach(h, d):
        for a, b in zip(h, h[1:] + h[:1]):
            x = intersect_line_line_2d(c, c + d * 2.0, a, b)
            if x: return (x - c).length
        return 0.08
    # the neckline: round (the neck's outline is pointed at the front: a V under the chin), a slightly squared oval
    # (|x/a|^2.5 + |y/b|^2.5 = 1) just big enough to hold the neck, 6 mm off it
    P = 2.5
    ax, ay = (hi.x - lo.x) / 2, (hi.y - lo.y) / 2
    k = max((abs((p.x - c.x) / ax) ** P + abs((p.y - c.y) / ay) ** P) ** (1 / P) for p in neck)
    ax, ay = ax * k, ay * k
    oval = lambda d: (abs(d.x / ax) ** P + abs(d.y / ay) ** P) ** (-1 / P) + 0.006
    names = [g.name for g in shirt.vertex_groups]
    old = [(v.co.copy(), {names[g.group]: g.weight for g in v.groups}) for v in me.vertices if v.co.z > nb - 0.19]
    kd = KDTree(len(old))
    for i, (p, _) in enumerate(old): kd.insert(p, i)
    kd.balance()
    bm = bmesh.new(); bm.from_mesh(me)
    sk = bmesh.new(); sk.from_mesh(skin.data); tree = BVHTree.FromBMesh(sk); sk.free()
    top = nb + 0.075   # the highest a hit may be: over the neck's flare, under the jaw
    def h(xy, skin_only=True):
        """the skin's height under xy plus 8 mm (the highest hit straight down under `top`), or None: the skin is
        only whole inside the old hole"""
        z = nb + 0.15
        while True:
            hit = tree.ray_cast(Vector((xy.x, xy.y, z)), Vector((0, 0, -1)), 0.5)[0]
            if hit is None: return None
            if hit.z < top: return hit.z + 0.008
            z = hit.z - 0.0005
    # the old hole: the open loop round the neck
    edge = max((r for r, _ in edge_loops(bm) if sum(v.co.z for v in r) / len(r) > nb - 0.09
                and (sum((v.co.xy for v in r), Vector((0, 0))) / len(r) - c).length < 0.08), key=len)
    hull = [v.co.xy for v in edge]; hull = [hull[i] for i in convex_hull_2d(hull)]
    # the tabs: every shirt vertex up to 4 cm outside the hole standing above the body is pressed down onto it
    eset = set(edge)
    pressed = 0
    for v in bm.verts:
        if v in eset or v.co.z < nb - 0.09: continue
        d = v.co.xy - c
        if d.length < 1e-6 or d.length > reach(hull, d.normalized()) + 0.04: continue
        z = h(v.co.xy, skin_only=True)
        if z is not None and v.co.z > z: v.co.z = z; pressed += 1
    for v in edge:   # out onto the hole's convex outline (no zigzag doubling back), then down on the body
        d = (v.co.xy - c).normalized()
        p = c + d * reach(hull, d)
        z = h(p)
        v.co = Vector((p.x, p.y, v.co.z if z is None else min(v.co.z, z)))
    def angle(p):
        d = p.xy - c
        return math.atan2(d.x, -d.y) % math.tau
    dirs = [Vector((math.sin(a), -math.cos(a))) for a in (math.tau * s / N for s in range(N))]   # from the front round
    def on_edge(d):
        """where the ray from the neck along d crosses the cut's edge (3D)"""
        best = None
        for a, b in zip(edge, edge[1:] + edge[:1]):
            x = intersect_line_line_2d(c, c + d * 2.0, a.co.xy, b.co.xy)
            if x:
                t = (x - a.co.xy).length / max((b.co.xy - a.co.xy).length, 1e-9)
                p = a.co.lerp(b.co, t)
                if best is None or (p.xy - c).length < (best.xy - c).length: best = p
        return best if best is not None else Vector((c.x + d.x * 0.12, c.y + d.y * 0.12, nb + 0.02))
    # per ring (three over the shoulders, the neckline): from the edge's height up to the neckline's, eased, smoothed
    # round the neck, and never under the skin
    ts = (0.2, 0.45, 0.7, 1.0)
    xy, zs, floor = [], [], []
    for d in dirs:
        e = on_edge(d)
        nl = c + d * min(oval(d), (e.xy - c).length - 0.004)   # never out past the shirt's edge (it folded back over it)
        nz = nb + 0.05 - 0.04 * (0.5 - 0.5 * d.y)   # at the neck's foot, sloping smoothly 4 cm lower to the front
        xy.append([e.xy.lerp(nl, t) for t in ts])
        zs.append([e.z + (nz - e.z) * t * t * (3 - 2 * t) for t in ts])
        # (a hit over the neckline is the jaw or the nape, not the shoulders); the neckline itself stays a clean curve
        floor.append([z if z is not None and z < nz + 0.005 and t < 1 else -1.0 for z, t in zip((h(p) for p in xy[-1]), ts)])
    sm = [[sum(zs[(s + i) % N][j] for i in (-2, -1, 0, 1, 2)) / 5 if j < len(ts) - 1 else zs[s][j]
           for j in range(len(ts))] for s in range(N)]
    sm = [[max(a, b) for a, b in zip(row, fl)] for row, fl in zip(sm, floor)]
    pts = [[Vector((p.x, p.y, z)) for p, z in zip(xy[s], sm[s])] for s in range(N)]
    for s, d in enumerate(dirs):   # the band: 1.1 cm up from the neckline, leaning in on the neck (standing straight up
        pts[s].append(pts[s][-1] + Vector((-d.x * 0.003, -d.y * 0.003, 0.011)))   # it read as a mock turtleneck)
    jump = max(abs(pts[s][k].z - pts[(s + 1) % N][k].z) for s in range(N) for k in range(5))
    rings = [[bm.verts.new(pts[s][k]) for s in range(N)] for k in range(5)]
    new_faces = []
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(N):
            new_faces.append(bm.faces.new((r0[i], r0[(i + 1) % N], r1[(i + 1) % N], r1[i])))
    ring0 = rings[0]
    n_rings = len(new_faces)
    slot = lambda v: int(round(angle(v.co) / math.tau * N)) % N
    for a, b in zip(edge, edge[1:] + edge[:1]):
        sa, sb = slot(a), slot(b)
        if sa == sb:
            new_faces.append(bm.faces.new((a, b, ring0[sa])))
            continue
        step = 1 if (sb - sa) % N < N // 2 else -1
        k = sa
        while k != sb:
            nk = (k + step) % N
            new_faces.append(bm.faces.new((a, ring0[k], ring0[nk]) if step > 0 else (a, ring0[nk], ring0[k])))
            k = nk
        new_faces.append(bm.faces.new((a, b, ring0[sb])))
    # the fans from the old edge to the first ring were long thin slivers, and the pressed tabs round them crumpled:
    # it shaded as a speckled patch under the collar and notches at the back. Even the slivers out, then smooth the
    # join (the old edge, the rings over the shoulders, the shirt 3 cm round it); the neckline and band stay as made
    fans = set(new_faces[n_rings:])
    bmesh.ops.beautify_fill(bm, faces=list(fans), edges=list({e for f in fans for e in f.edges
                                                              if len(e.link_faces) == 2 and all(g in fans for g in e.link_faces)}))
    r0 = set(ring0)
    new_faces = [f for f in new_faces[:n_rings]] + [f for v in r0 for f in v.link_faces if f.is_valid]
    keep = set(rings[-1]) | set(rings[-2])
    near_edge = KDTree(len(edge))
    for i, v in enumerate(edge): near_edge.insert(v.co, i)
    near_edge.balance()
    inner_rings = {v for r in rings[:-2] for v in r}
    join = [v for v in bm.verts if v not in keep and (v in eset or v in inner_rings or
            (not v.is_boundary and near_edge.find(v.co)[2] < 0.03))]
    taubin(bm, join, 10)
    for f in new_faces: f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    if sum(f.normal.dot(f.calc_center_median() - Vector((c.x, c.y, nb - 0.19))) for f in new_faces) < 0:
        for f in bm.faces: f.normal_flip()   # the whole shell faces out (its thickness goes in)
    made = [v for r in rings for v in r]
    bm.verts.index_update()
    ids = [v.index for v in made]
    bm.to_mesh(me); bm.free(); me.update()
    for i in ids:
        v = me.vertices[i]
        near = kd.find_n(v.co, 4)
        w = {}
        for _, j, dist in near:
            for n, x in old[j][1].items(): w[n] = w.get(n, 0.0) + x / len(near)
        s = sum(w.values()) or 1.0
        for n, x in w.items():
            if x / s >= 0.01: shirt.vertex_groups[n].add([i], x / s, "REPLACE")
    # the skin's flare round the neck's foot stood through the collar: its vertices under the collar are pulled in onto
    # the neck's column (cutting them away opened holes up to the jaw), so the band hides them
    pulled = 0
    for v in skin.data.vertices:
        d = v.co.xy - c
        if not (nb - 0.09 < v.co.z < nb + 0.075) or d.length < 1e-6: continue
        d1 = d.normalized()
        if reach(neck, d1) < d.length < reach(hull, d1) + 0.01:
            p = c + d1 * reach(neck, d1)
            v.co.x, v.co.y = p.x, p.y; pulled += 1
    # the snap left facets on the neck just above the collar: smooth the neck's foot round it (the jaw left be)
    import bmesh
    sb = bmesh.new(); sb.from_mesh(skin.data)
    foot = [v for v in sb.verts if nb - 0.02 < v.co.z < nb + 0.08 and not v.is_boundary
            and (v.co.xy - c).length < reach(hull, (v.co.xy - c).normalized() if (v.co.xy - c).length > 1e-6 else Vector((1, 0))) + 0.02]
    taubin(sb, foot, 10)
    sb.to_mesh(skin.data); sb.free()
    skin.data.update()
    clear = min(tree.find_nearest(me.vertices[i].co)[3] for i in ids)
    log("skin flare under the collar pulled in onto the neck:", pulled, "vertices")
    log("collar made again:", len(ids), "vertices round a neck", round(2 * reach(neck, Vector((1, 0))), 3), "wide;",
        pressed, "tab vertices pressed down; nearest the skin", round(clear * 1000, 1), "mm; biggest step round a ring",
        round(jump * 1000, 1), "mm")
def close_waist(meshes, rig):
    """The jeans are a shell of the mannequin's faces (build_explorer.py), and a face lying across the waistline was
    in neither the shirt nor the jeans (and cut from the skin). The mannequin's pelvis plates are big, so front and
    back the jeans' top edge dropped in a V from the waist (z ~0.96) to the crotch (~0.87): an open hole under the
    shirt, seen as a folded pocket, with the belt (the jeans' top band) in shards round it. The jeans' top edge is
    carried straight up to a level waist tucked under the shirt's hem, and the belt is made again as one band round
    the hips over the join."""
    import bmesh
    from mathutils.geometry import convex_hull_2d
    by = {o.name: o for o in meshes}
    jeans, shirt, belt = by.get("Explorer_Jeans"), by.get("Explorer_Shirt"), by.get("Explorer_Belt")
    if not (jeans and shirt): return
    assert jeans.matrix_world == Matrix.Identity(4) and shirt.matrix_world == Matrix.Identity(4)
    hips = rig.matrix_world @ rig.data.bones["DEF-hips"].head_local
    bm = bmesh.new(); bm.from_mesh(shirt.data)
    hem = min((v.co.z for v in bm.verts if v.is_boundary and abs(v.co.z - hips.z) < 0.15 and abs(v.co.x) < 0.2), default=hips.z + 0.06)
    bm.free()
    top = hem + 0.02   # under the shirt by 2 cm: the shirt's hem never shows a gap when he bends
    bm = bmesh.new(); bm.from_mesh(jeans.data)
    waist = max((r for r in edge_loops(bm) if sum(v.co.z for v in r[0]) / len(r[0]) > hips.z - 0.15),
                key=lambda r: len(r[0]), default=None)
    if waist is None: bm.free(); return
    ext = bmesh.ops.extrude_edge_only(bm, edges=waist[1])   # the new verts keep their source's weights
    for v in (g for g in ext["geom"] if isinstance(g, bmesh.types.BMVert)): v.co.z = top
    for f in (g for g in ext["geom"] if isinstance(g, bmesh.types.BMFace)): f.smooth = True
    bm.normal_update()
    for f in (g for g in ext["geom"] if isinstance(g, bmesh.types.BMFace)):
        if f.normal.xy.dot((f.calc_center_median() - hips).xy) < 0: f.normal_flip()   # outward, as the shell
    low = min(v.co.z for v in waist[0])
    bm.to_mesh(jeans.data); bm.free(); jeans.data.update()
    if belt:
        # A leather belt: a strap 3.5 cm tall and 5 mm thick with rounded edges, swept round the jeans' outline 4 mm
        # off it and dipping 1.5 cm at the front (as jeans sit), a brass buckle frame and prong at the front, the
        # strap's tongue through it and on past, and five denim loops over it. It rides the hips (a belt is stiff).
        z0 = hem - 0.04
        zc, H, T, N = hem - 0.016, 0.0175, 0.0025, 64
        ring = [v.co.xy for v in jeans.data.vertices if zc - 0.03 < v.co.z < zc + 0.03]
        hull = [ring[i] for i in convex_hull_2d(ring)]
        c = sum(hull, Vector((0, 0))) / len(hull)
        edges = list(zip(hull, hull[1:] + hull[:1]))
        k0 = min(range(len(hull)), key=lambda i: hull[i].y if abs(hull[i].x) < 0.04 else 9)   # the front middle
        edges = edges[k0:] + edges[:k0]
        total = sum((b - a).length for a, b in edges)
        pts, run, i = [], 0.0, 0
        for s in range(N):   # even steps round from the front middle
            want = total * s / N
            while run + (edges[i][1] - edges[i][0]).length < want: run += (edges[i][1] - edges[i][0]).length; i += 1
            a, b = edges[i]; pts.append(a + (b - a) * ((want - run) / max((b - a).length, 1e-6)))
        nrm = []
        for s in range(N):
            d = pts[(s + 1) % N] - pts[s - 1]; o = Vector((d.y, -d.x)).normalized()
            nrm.append(o if o.dot(pts[s] - c) > 0 else -o)
        dip = lambda o: -0.015 * max(0.0, -o.y) ** 2   # lower at the front
        prof = []   # the strap's section: a rounded rectangle (out, up), 3 points round each corner
        for cx, cy, a0 in ((T, H, 0), (-T, H, 90), (-T, -H, 180), (T, -H, 270)):
            for k in range(3):
                a = math.radians(a0 + 45 * k); r = 0.0018
                prof.append((cx - math.copysign(r, cx) + r * math.cos(a), cy - math.copysign(r, cy) + r * math.sin(a)))
        bm = bmesh.new()
        rings = []
        for s in range(N):
            ctr = pts[s] + nrm[s] * (0.004 + T)
            rings.append([bm.verts.new((ctr.x + nrm[s].x * u, ctr.y + nrm[s].y * u, zc + dip(nrm[s]) + w)) for u, w in prof])
        P = len(prof)
        for s in range(N):
            r0, r1 = rings[s], rings[(s + 1) % N]
            for k in range(P):
                f = bm.faces.new((r0[k], r0[(k + 1) % P], r1[(k + 1) % P], r1[k])); f.smooth = True
        def block(ctr, tan, half, mat):   # a box in the belt's frame at a point: half sizes along (round, up, out)
            o = Vector((tan.y, -tan.x, 0.0))
            M = Matrix(((tan.x * 2 * half[0], 0, o.x * 2 * half[2], ctr.x), (tan.y * 2 * half[0], 0, o.y * 2 * half[2], ctr.y),
                        (0, 2 * half[1], 0, ctr.z), (0, 0, 0, 1)))
            g = bmesh.ops.create_cube(bm, size=1.0, matrix=M)
            for v in g["verts"]:
                for fc in v.link_faces: fc.material_index = mat; fc.smooth = False
        def frame(s, along):   # the belt's place and directions a distance round from step s (front: s = 0)
            k = (s + along / (total / N)) % N
            i0 = int(k); fr = k - i0
            p = pts[i0].lerp(pts[(i0 + 1) % N], fr); o = nrm[i0].lerp(nrm[(i0 + 1) % N], fr).normalized()
            tan = Vector((-o.y, o.x))   # round the waist (the wearer's left at the front)
            return p, o, Vector((tan.x, tan.y, 0.0))
        out = lambda p, o, d, z: Vector((p.x + o.x * d, p.y + o.y * d, z))
        # the buckle: a frame 4.6 x 5 cm of 5 mm brass bars, standing 5 mm proud of the strap, and its prong
        p, o, tan = frame(0, 0.0); zb = zc + dip(o); ob = 0.004 + 2 * T + 0.0035
        for dx, dz, hx, hz in ((0, 0.023, 0.023, 0.0025), (0, -0.023, 0.023, 0.0025), (-0.0205, 0, 0.0025, 0.0255), (0.0205, 0, 0.0025, 0.0255)):
            q = out(p, o, ob, zb + dz) + tan * dx
            block(q, tan, (hx, hz, 0.0022), 1)
        block(out(p, o, ob, zb) + tan * 0.005, tan, (0.016, 0.0012, 0.0016), 1)   # the prong, across to the strap's hole
        # the tongue: the strap's end through the buckle and on 7 cm to the wearer's left, over the strap
        for s in range(8):
            a = 0.019 + s * 0.008
            p2, o2, t2 = frame(0, a)
            block(out(p2, o2, 0.004 + 2 * T + 0.0026, zc + dip(o2)), t2, (0.0045, H * 0.94, 0.0025), 0)
        # five denim loops over the strap (two each side at the front and back, one at the back middle)
        for along in (0.075, -0.075, total * 0.3, -total * 0.3, total * 0.5):
            p3, o3, t3 = frame(0, along)
            block(out(p3, o3, 0.004 + T, zc + dip(o3)), t3, (0.006, H + 0.004, T + 0.0018), 2)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
        belt.data.clear_geometry(); bm.to_mesh(belt.data); bm.free(); belt.data.update()
        for m in list(belt.modifiers):
            if m.type == 'SOLIDIFY': belt.modifiers.remove(m)   # it has its own thickness now
        brass = bpy.data.materials.get("Explorer_Buckle_Mat") or bpy.data.materials.new("Explorer_Buckle_Mat")
        brass.use_nodes = True
        bs = next(n for n in brass.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bs.inputs["Base Color"].default_value = (0.42, 0.30, 0.12, 1); bs.inputs["Metallic"].default_value = 0.9
        bs.inputs["Roughness"].default_value = 0.35
        mats = belt.data.materials
        while len(mats) > 1: mats.pop()
        mats.append(brass); mats.append(jeans.data.materials[0])
        for g in list(belt.vertex_groups): belt.vertex_groups.remove(g)
        belt.vertex_groups.new(name="DEF-hips").add(list(range(len(belt.data.vertices))), 1.0, "REPLACE")        # the jeans' waistband under it rides the hips too (fading to the thighs' own weights 9 cm below the belt),
        # so a lifted thigh doesn't push the jeans out through the belt
        hips_g = jeans.vertex_groups.get("DEF-hips") or jeans.vertex_groups.new(name="DEF-hips")
        fade0 = z0 - 0.09   # the hip joint is just under the belt: the thigh's top swings up into it
        for v in jeans.data.vertices:
            k = min(1.0, max(0.0, (v.co.z - fade0) / (z0 - fade0)))
            if k <= 0: continue
            old = {g.group: g.weight for g in v.groups}
            s = sum(old.values()) or 1.0
            for gi, w in old.items(): jeans.vertex_groups[gi].add([v.index], w / s * (1 - k), "REPLACE")
            hips_g.add([v.index], old.get(hips_g.index, 0.0) / s * (1 - k) + k, "REPLACE")
    fit_shirt(shirt, jeans, hem)
    log("waist closed: the jeans' top edge (low point", round(low, 3), ") carried up to", round(top, 3), "under the shirt's hem",
        round(hem, 3), "; belt one band", len(belt.data.vertices) if belt else 0, "verts")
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
# Cutscene poses: UAL2's LayToIdle (CC0), lying flat on his back then getting up; its first frame is the lie
# (Story.cs: a shot's "pose": "lie").
LIE = "lie_to_idle"
# Picking things up off the floor and carrying them in both hands (Interactables' put-back: the flat's pillows), as
# made: UAL2's Farm_Harvest (CC0: a bend to the ground with both hands and up again) and Walk_Carry_Loop (CC0).
CARRY = {"pick_up": "Farm_Harvest", "walk_carry": "Walk_Carry_Loop"}
# Knocked flat by a blast (Crumbling's FlatBoom): UAL1's Death01 (CC0: staggers back and falls onto his back), as made;
# it ends lying as lie_to_idle begins (on his back, head the same way), so he gets up with that.
KNOCK = "knock_down"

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

LEAP_SRC = os.path.join(MOCAP, "cmu", "49_05.bvh")   # CMU (free for commercial use): a run, a leap off one foot, landing on the other running

def leap_arms(rig, poses, run):
    """The leap's arms are the sprint's own (`run`, its poses), over the same stretch of a stride: the right foot leaving
    the ground to the left coming down. (The take's are a dancer's: straight out to the sides at shoulder height.)"""
    toes = []
    for pose in run:
        for pb in rig.pose.bones: pb.matrix_basis = pose[pb.name]
        bpy.context.view_layer.update()
        toes.append({s: (rig.matrix_world @ rig.pose.bones["DEF-toe." + s].head).z for s in "LR"})
    for pb in rig.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    n = len(run) - 1   # (a loop: its last pose is its first)
    down = {s: [toes[i][s] < min(t[s] for t in toes) + 0.04 for i in range(n)] for s in "LR"}
    off = next(i for i in range(n) if down["R"][i] and not down["R"][(i + 1) % n])
    span = next(k for k in range(1, n) if down["L"][(off + k) % n] and not down["L"][(off + k - 1) % n])
    log("run_jump: arms from sprint poses", off, "to", off + span, "of", n)
    for i, pose in enumerate(poses):
        at = off + span * min(1.0, i / (len(poses) - 3))   # (its last two poses are past touchdown)
        a, b = run[int(at) % n], run[(int(at) + 1) % n]
        for name in pose:
            if any(k in name for k in ("shoulder", "upper_arm", "forearm", "hand")): pose[name] = a[name].lerp(b[name], at % 1.0)
    return poses

def leap_poses(rig, relaxed):
    """The flight of CMU's running leap copied onto the rig, toe-off (first pose) to touchdown (the last but two), off
    the right foot onto the left. Limbs take the source's direction, the rest its turn from rest (its spine, feet and
    head rest differently); hands and fingers, which the take hasn't, are `relaxed`'s. The game makes the arc, so the
    source's own (its travel, and its rise between the two contacts) comes out. One pose per 1/60 s of the take: the game
    plays it by how far through the air he is, not by the clock."""
    names = {"Hips": "DEF-hips", "LowerBack": "DEF-spine.001", "Spine": "DEF-spine.002", "Spine1": "DEF-spine.003",
             "Neck": "DEF-neck", "Head": "DEF-head"}
    for s, S in (("Left", "L"), ("Right", "R")):
        names.update({s + "Shoulder": "DEF-shoulder." + S, s + "Arm": "DEF-upper_arm." + S, s + "ForeArm": "DEF-forearm." + S,
                      s + "UpLeg": "DEF-thigh." + S, s + "Leg": "DEF-shin." + S, s + "Foot": "DEF-foot." + S, s + "ToeBase": "DEF-toe." + S})
    aimed = ("arm", "thigh", "shin")
    before = set(bpy.data.objects)
    bpy.ops.import_anim.bvh(filepath=LEAP_SRC)
    src = next(o for o in bpy.data.objects if o not in before)
    sc = bpy.context.scene
    f0, f1 = (int(round(x)) for x in src.animation_data.action.frame_range)
    W = src.matrix_world
    at = lambda b: (W @ src.pose.bones[b].head).copy()
    track = {}
    for f in range(f0 + 1, f1 + 1):   # (the first frame is the T-pose)
        sc.frame_set(f); track[f] = {b: at(b) for b in ("Hips", "LeftToeBase", "RightToeBase")}
    leg = lambda o, *b: sum((o.data.bones[x].head_local - o.data.bones[y].head_local).length for x, y in zip(b, b[1:]))
    ratio = leg(rig, "DEF-thigh.L", "DEF-shin.L", "DEF-foot.L") / (leg(src, "LeftUpLeg", "LeftLeg", "LeftFoot") * W.to_scale().x)
    floor = min(t[k].z for t in track.values() for k in ("LeftToeBase", "RightToeBase"))
    low = [f for f in track if min(track[f]["LeftToeBase"].z, track[f]["RightToeBase"].z) * ratio < floor * ratio + 0.05]
    off, down = max(((a, b) for a, b in zip(low, low[1:])), key=lambda p: p[1] - p[0])   # the longest time off the ground
    go = track[down]["Hips"] - track[off]["Hips"]
    face = Quaternion((0, 0, 1), -math.pi / 2 - math.atan2(go.y, go.x))   # his way becomes -Y, the body's front
    rest = {}
    for s, t in names.items():
        rs, rt = (W @ src.data.bones[s].matrix_local).to_quaternion(), (rig.matrix_world @ rig.data.bones[t].matrix_local).to_quaternion()
        # (the source's rest, facing +/-Y, turned to the rig's way: its toes tell which)
        rest[t] = (rs, rt)
    toe = src.data.bones["LeftToeBase"]; fwd = (W.to_3x3() @ (toe.head_local - src.data.bones["LeftFoot"].head_local))
    home = Quaternion((0, 0, 1), -math.pi / 2 - math.atan2(fwd.y, fwd.x))
    order = sorted(names.items(), key=lambda p: len(rig.pose.bones[p[1]].parent_recursive))
    set_action(rig, None)
    poses = []
    for f in range(off, min(down + 5, f1 + 1), 2):
        sc.frame_set(f)
        u = min(1.0, (f - off) / (down - off))
        for pb in rig.pose.bones: pb.matrix_basis = relaxed.get(pb.name, Matrix.Identity(4)) if ("hand" in pb.name or "f_" in pb.name or "thumb" in pb.name) else Matrix.Identity(4)
        bpy.context.view_layer.update()
        for s, t in order:
            rs, rt = rest[t]
            turn = face @ (W @ src.pose.bones[s].matrix).to_quaternion() @ rs.inverted() @ home.inverted()   # its turn from rest, in the rig's frame
            if any(a in t for a in aimed):
                have, want = rt @ Vector((0, 1, 0)), home @ rs @ Vector((0, 1, 0))
                turn = turn @ have.rotation_difference(want)
            tpb = rig.pose.bones[t]
            head = rig.matrix_world @ tpb.head
            if t == "DEF-hips":
                h = track[off]["Hips"].lerp(track[down]["Hips"], u)
                drop = 0.0 if f <= down else (at("Hips").z - track[down]["Hips"].z)
                rest_hip = rig.matrix_world @ rig.data.bones[t].head_local
                head = Vector((rest_hip.x, rest_hip.y, (h.z + drop - floor) * ratio))
            tpb.matrix = rig.matrix_world.inverted() @ Matrix.LocRotScale(head, turn @ rt, None)
            bpy.context.view_layer.update()
        poses.append({pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones})
        if f <= down < f + 2: landed = (rig.matrix_world @ rig.pose.bones["DEF-toe.L"].head).z
    # The landing toe comes down where a standing toe is, whatever the two bodies' ankles measure.
    rise = (rig.matrix_world @ rig.data.bones["DEF-toe.L"].head_local).z - landed
    for pose in poses:
        for pb in rig.pose.bones: pb.matrix_basis = pose[pb.name]
        bpy.context.view_layer.update()
        hips = rig.pose.bones["DEF-hips"]
        hips.matrix = Matrix.Translation((0, 0, rise)) @ hips.matrix
        bpy.context.view_layer.update()
        pose["DEF-hips"] = hips.matrix_basis.copy()
    for pb in rig.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    log("run_jump: take frames", off, "to", down, f"({(down - off) / 120:.2f} s in the air), legs x{ratio:.3f}, hips moved {rise * 100:.1f} cm")
    act = src.animation_data.action
    bpy.data.objects.remove(src); bpy.data.actions.remove(act)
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

# Asleep on the sofa (the opening cutscene, Story.cs "pose": "sleep", looped): AUTHORED on the mocap lie (lie_to_idle's
# first frame), not captured: none of our mocap sleeps. The lie as captured lay stiff as a plank, arms out, and read as
# dead or posed, not asleep (the user: "he doesnt look like hes sleeping").
SLEEP = "sleep"
SLEEP_FRAMES = 96   # one breath: 4 s at 24 fps

def sleep_poses(rig, lie, near="L"):
    """Asleep on his back, on the lie's own first frame: the head lifted as on an armrest (spine, neck and head bend
    it up, chin toward his chest) and rolled toward his `near` side, that hand resting on his belly (two-bone IK, the
    elbow out), the far arm as captured, the near knee drawn up with the foot flat; one slow breath a loop (the chest
    rises and falls, the belly hand and the head ride it). Returns SLEEP_FRAMES + 1 poses (the last is the first)."""
    sc = bpy.context.scene
    pbs = rig.pose.bones
    order = sorted(pbs, key=lambda p: len(p.parent_recursive))
    rest = {p.name: p.bone.matrix_local for p in pbs}
    rel = {p.name: (rest[p.parent.name].inverted() @ rest[p.name]) if p.parent else rest[p.name] for p in pbs}
    kids = {p.name: [c.name for c in p.children_recursive] + [p.name] for p in pbs}
    set_action(rig, lie)
    sc.frame_set(int(lie.frame_range[0]))
    Q0 = {b.name: b.matrix.to_quaternion() for b in pbs}
    heads = {b.name: b.head.copy() for b in pbs}
    set_action(rig, None)
    far = "R" if near == "L" else "L"
    up = Vector((0, 0, 1))
    along = heads["DEF-head"] - heads["DEF-hips"]; along.z = 0; along.normalize()      # toward his head
    side = heads[f"DEF-upper_arm.{near}"] - heads[f"DEF-upper_arm.{far}"]; side.z = 0; side.normalize()   # toward his near side
    lift = along.cross(up)   # turning about this tips "along" up: the head and chest rise
    knee = (-along).cross(up)  # tips the thigh (hip to knee, toward his feet) up
    L1 = {s: (rest[f"DEF-forearm.{s}"].translation - rest[f"DEF-upper_arm.{s}"].translation).length for s in "LR"}
    L2 = {s: (rest[f"DEF-hand.{s}"].translation - rest[f"DEF-forearm.{s}"].translation).length for s in "LR"}
    def basis(f, n):
        """3x3 frame: f (along the fingers), n (out of the palm), and their cross."""
        n = (n - f * n.dot(f)).normalized()
        return Matrix((f, n.cross(f), n)).transposed()
    k_ = lambda nm: nm + "." + near
    # the palm's normal from its plane, signed so that it points up out of the palm in the lie (the hand lies palm up)
    pw, pi_, pp, pm = (heads[k_(b)] for b in ("DEF-hand", "DEF-f_index.01", "DEF-f_pinky.01", "DEF-f_middle.01"))
    palm_sign = 1.0 if (pi_ - pw).cross(pp - pw).dot(up) > 0 else -1.0
    def hand_frame(M):
        w, i_, p_, m_ = (M[k_(b)].translation for b in ("DEF-hand", "DEF-f_index.01", "DEF-f_pinky.01", "DEF-f_middle.01"))
        return basis((m_ - w).normalized(), (i_ - w).cross(p_ - w).normalized() * palm_sign)

    def pose_at(i):
        Q = dict(Q0)
        def turn(bone, axis, ang):
            q_ = Quaternion(axis, ang)
            for k in kids[bone]: Q[k] = q_ @ Q[k]
        def fk():
            M = {}
            for b in order:
                nm = b.name
                head = heads[nm] if not b.parent or nm == "DEF-hips" else M[b.parent.name] @ rel[nm].translation
                M[nm] = Matrix.LocRotScale(head, Q[nm], None)
            return M
        breath = math.sin(2 * math.pi * i / SLEEP_FRAMES)   # a slow in and out
        # the chest rises on the in-breath (about 1.5 cm at the sternum)
        for b, a in (("DEF-spine.001", 0.022), ("DEF-spine.002", 0.022)): turn(b, lift, a * breath)
        # the head propped up on the armrest: the upper back, neck and head bend it up off the line of his body
        turn("DEF-spine.003", lift, 0.10); turn("DEF-neck", lift, 0.22); turn("DEF-head", lift, 0.12 - 0.01 * breath)
        # and rolled toward his near side, as a sleeper's head lolls
        roll = Quaternion(along, 0.42 if (side.cross(up)).dot(along) < 0 else -0.42)
        for k in kids["DEF-head"]: Q[k] = roll @ Q[k]
        # the near knee drawn up, the foot back flat on the cushion
        turn(f"DEF-thigh.{near}", knee, 0.62); turn(f"DEF-shin.{near}", knee, -1.15); turn(f"DEF-foot.{near}", knee, 0.5)
        M = fk()
        # the near hand rests on his belly, riding the breath; the elbow out to his side and a little down
        s = near
        S = M[f"DEF-upper_arm.{s}"].translation
        target = M["DEF-hips"].translation + along * 0.17 + up * (0.155 + 0.006 * breath) + side * 0.03
        to = target - S
        dist = min(to.length, L1[s] + L2[s] - 1e-4)
        u = to.normalized()
        pole = side - up * 0.4
        v = (pole - u * pole.dot(u)).normalized()
        a = math.acos(max(-1.0, min(1.0, (L1[s] ** 2 + dist ** 2 - L2[s] ** 2) / (2 * L1[s] * dist))))
        E = S + L1[s] * (math.cos(a) * u + math.sin(a) * v)
        ua, fa, ha = f"DEF-upper_arm.{s}", f"DEF-forearm.{s}", f"DEF-hand.{s}"
        r1 = (Q[ua] @ Vector((0, 1, 0))).rotation_difference(E - S)
        for k in kids[ua]: Q[k] = r1 @ Q[k]
        r2 = (Q[fa] @ Vector((0, 1, 0))).rotation_difference(S + u * dist - E)
        for k in kids[fa]: Q[k] = r2 @ Q[k]
        # the hand lies flat on him, by the palm plane (wrist, index and pinky knuckles; the recipe): palm down on his
        # belly, fingers across it toward his far side and a little up toward his chest
        M = fk()
        frame_ = hand_frame(M)
        want = basis((-side + along * 0.35).normalized(), -up)
        R = (want @ frame_.transposed()).to_quaternion()
        for k in kids[ha]: Q[k] = R @ Q[k]
        M = fk()
        pose = {}
        for b in order:
            nm = b.name
            parent = M[b.parent.name] if b.parent else Matrix.Identity(4)
            pose[nm] = (parent @ rel[nm]).inverted() @ M[nm]
        return pose
    return [pose_at(i % SLEEP_FRAMES) for i in range(SLEEP_FRAMES + 1)]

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

def cloth_details(by, rig):
    """The shirt and jeans were the mannequin's plates: low, faceted shells in flat colours (matthew: a real shirt
    shape with folds and a weave, "same for his denim pants"). Each is smoothed one Catmull-Clark level (its weights
    interpolate) and let out 2.5 mm so the body never shows through, with folds pushed outward only: rings round the
    elbows, drape down the shirt's last 13 cm, creases behind the knees and the jeans stacking over the boots. The jeans
    go dark indigo, worn paler (vertex colour) on the knees, thighs and seat. Then a trim mesh, skinned to whatever it
    lies on: the shirt's collar, button placket and buttons, sleeve and bottom hems; the jeans' hems, front pocket
    openings, fly, back patch pockets, yoke and side seams in mustard thread. The weave itself is the shader's
    (ModelShading applyCloth: cotton on the shirt, a denim twill on anything named jeans)."""
    import bmesh
    from mathutils.bvhtree import BVHTree
    from mathutils.kdtree import KDTree
    shirt, jeans = by.get("Explorer_Shirt"), by.get("Explorer_Jeans")
    if not (shirt and jeans): return None
    TAU = 2 * math.pi
    elbow = {s: (rig.matrix_world @ rig.data.bones[f"DEF-forearm.{s}"].head_local) for s in "LR"}
    knee = {s: (rig.matrix_world @ rig.data.bones[f"DEF-shin.{s}"].head_local) for s in "LR"}
    loops = {}
    for o in (shirt, jeans):
        bpy.context.view_layer.objects.active = o
        m = o.modifiers.new("cloth_smooth", 'SUBSURF'); m.levels = m.render_levels = 1
        m.boundary_smooth = 'PRESERVE_CORNERS'
        bpy.ops.object.modifier_move_to_index(modifier=m.name, index=0)
        bpy.ops.object.modifier_apply(modifier=m.name)
        bm = bmesh.new(); bm.from_mesh(o.data); bm.normal_update()
        moved = []
        for v in bm.verts:
            p = v.co; d = 0.0025
            if o is shirt:
                for s, e in elbow.items():
                    if (p.x - e.x) * (1 if s == "L" else -1) > -0.12 and abs(p.x) > 0.3:
                        ang = math.atan2(p.z - e.z, p.y - e.y)
                        t = math.exp(-((abs(p.x) - abs(e.x)) / 0.05) ** 2)
                        d += 0.004 * t * (0.5 + 0.5 * math.sin(abs(p.x) / 0.03 * TAU + 1.3 * math.sin(2 * ang)))
                if abs(p.x) < 0.3 and p.z < 1.12:
                    k = min(1.0, (1.12 - p.z) / 0.13); th = math.atan2(p.y, p.x)
                    d += 0.0045 * k * (0.5 + 0.5 * math.sin(9 * th + 0.7 * math.sin(3 * th)))
            else:
                s = "L" if p.x > 0 else "R"; kn = knee[s]
                th = math.atan2(p.y - kn.y, p.x - kn.x)
                back = min(1.0, max(0.0, (p.y - kn.y) / 0.04))
                d += 0.0025 * back * math.exp(-((p.z - kn.z) / 0.05) ** 2) * (0.5 + 0.5 * math.sin(p.z / 0.02 * TAU))
                if p.z < 0.36:
                    k = min(1.0, (0.36 - p.z) / 0.1)
                    d += k * (0.003 + 0.005 * (0.5 + 0.5 * math.sin(p.z / 0.028 * TAU + 1.5 * math.sin(2 * th))))
            moved.append(p + v.normal * d)
        for v, q in zip(bm.verts, moved): v.co = q
        for f in bm.faces: f.smooth = True
        bm.normal_update()
        loops[o.name] = [[v.index for v in r] for r, _ in edge_loops(bm)]
        bm.to_mesh(o.data); bm.free(); o.data.update()
    # Worn paler where denim rubs: the knees and the thighs' fronts, the seat. Display factor 0.55 (dark) to 1 (worn),
    # stored linear (the shader takes vertex colours as linear).
    attr = jeans.data.color_attributes.new("Wear", 'FLOAT_COLOR', 'POINT')
    for v in jeans.data.vertices:
        p = v.co; s = "L" if p.x > 0 else "R"; kn = knee[s]
        front = min(1.0, max(0.0, (kn.y - 0.01 - p.y) / 0.04)); behind = min(1.0, max(0.0, (p.y - 0.02) / 0.05))
        wear = max(math.exp(-((p.z - kn.z) / 0.07) ** 2 - ((p.x - kn.x) / 0.055) ** 2) * front,
                   0.55 * math.exp(-((p.z - 0.74) / 0.11) ** 2 - ((p.x - kn.x) / 0.06) ** 2) * front,
                   0.45 * behind * math.exp(-((p.z - 0.86) / 0.06) ** 2))
        f = (0.5 + 0.5 * wear) ** 2.2
        attr.data[v.index].color = (f, f, f, 1.0)
    jeans.data.color_attributes.active_color = attr
    jm = jeans.data.materials[0]
    bs = next(n for n in jm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bs.inputs["Base Color"].default_value = (0.047, 0.078, 0.171, 1)   # worn indigo (sRGB .24 .31 .45; 0.55 of it where unworn)
    jm.diffuse_color = (0.047, 0.078, 0.171, 1)

    # The trim: one mesh, each vertex skinned as the nearest point of the garment it lies on.
    def mat(name, rgb):
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.use_nodes = True; n = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
        n.inputs["Base Color"].default_value = (*rgb, 1); n.inputs["Roughness"].default_value = 0.7
        m.diffuse_color = (*rgb, 1); return m
    mats = [shirt.data.materials[0], mat("Explorer_Button_Mat", (0.08, 0.06, 0.04)), mat("Explorer_Stitch_Mat", (0.45, 0.28, 0.06)), jm]
    SHIRT, BUTTON, THREAD, DENIM = range(4)
    trees, kds = {}, {}
    for o in (shirt, jeans):
        me = o.data
        trees[o.name] = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
        kd = KDTree(len(me.vertices))
        for v in me.vertices: kd.insert(v.co, v.index)
        kd.balance(); kds[o.name] = kd
    bm = bmesh.new(); owner = []   # per new vertex: (garment, its nearest vertex)
    def vert(p, g):
        owner.append((g, kds[g.name].find(p)[1])); return bm.verts.new(p)
    def face(vs, m):
        try: f = bm.faces.new(vs); f.material_index = m; f.smooth = m != BUTTON
        except ValueError: pass
    def onto(g, p, way):   # the garment's outside under p, looking along way: (point, normal) or None
        hit = trees[g.name].ray_cast(p - way * 0.5, way)
        if hit[0] is None: return None
        n = hit[1] if hit[1].dot(way) < 0 else -hit[1]
        return hit[0], n
    def strip(g, pts, width, up, m, base=0.0008):
        """A raised band along surface points [(p, n)]: a flat top `up` off the garment, sides down into it."""
        rows = []
        for i, (p, n) in enumerate(pts):
            a, b = pts[max(i - 1, 0)][0], pts[min(i + 1, len(pts) - 1)][0]
            side = (b - a).cross(n).normalized() * (width / 2)
            rows.append([vert(p - side - n * base, g), vert(p - side + n * up, g), vert(p + side + n * up, g), vert(p + side - n * base, g)])
        for r0, r1 in zip(rows, rows[1:]):
            for k in range(3): face((r0[k], r0[k + 1], r1[k + 1], r1[k]), m)
        return len(rows)
    def stitch(g, path, way, rows=1):
        n = 0
        for off in ([0.0] if rows == 1 else [-0.0022, 0.0022]):
            pts = []
            for i in range(len(path) - 1):
                for t in range(6):
                    a = path[i].lerp(path[i + 1], t / 6)
                    if off:
                        d = (path[i + 1] - path[i]); side = d.cross(way).normalized() * off; a = a + side
                    h = onto(g, a, way)
                    if h: pts.append(h)
            h = onto(g, path[-1], way)
            if h: pts.append(h)
            if len(pts) > 1: n += strip(g, pts, 0.0016, 0.0009, THREAD)
        return n
    V = lambda x, y, z: Vector((x, y, z))
    FRONT, BACK = V(0, 1, 0), V(0, -1, 0)   # the body faces -Y: rays from the front go +Y
    # Shirt: the neckline is its topmost open ring; the hems are the others.
    sv = shirt.data.vertices
    rings = sorted(loops[shirt.name], key=lambda r: -sum(sv[i].co.z for i in r) / len(r))
    neck, hems = rings[0], rings[1:]
    c = sum((sv[i].co for i in neck), Vector()) / len(neck)
    nfront = min((sv[i].co for i in neck), key=lambda p: p.y if abs(p.x) < 0.03 else 9)
    # The placket: 2.6 cm wide, 13 cm down from the neckline's front, three buttons.
    top = nfront.z - 0.004
    for x0 in (0.0,):
        pts = [h for z in [top - 0.13 * i / 12 for i in range(13)] for h in [onto(shirt, V(x0, 0, z), FRONT)] if h]
        strip(shirt, pts, 0.026, 0.0022, SHIRT, base=0.001)
        stitch(shirt, [V(-0.011, 0, top), V(-0.011, 0, top - 0.13)], FRONT)
        stitch(shirt, [V(0.011, 0, top), V(0.011, 0, top - 0.13)], FRONT)
    for z in (top - 0.025, top - 0.065, top - 0.105):
        h = onto(shirt, V(0, 0, z), FRONT)
        if not h: continue
        p, n = h; u = n.orthogonal().normalized(); w = n.cross(u)
        ring0 = [vert(p + n * 0.0022 + (u * math.cos(a) + w * math.sin(a)) * 0.0045, shirt) for a in [TAU * k / 10 for k in range(10)]]
        ring1 = [vert(q.co + n * 0.0022, shirt) for q in ring0]
        for k in range(10): face((ring0[k], ring0[(k + 1) % 10], ring1[(k + 1) % 10], ring1[k]), BUTTON)
        face(ring1, BUTTON)
    # The collar: a turned-down band from the neckline out over the shoulders, longer to points at the front, open
    # over the placket.
    order = neck
    cps = []
    for i in order:
        p = sv[i].co; out = Vector((p.x - c.x, p.y - c.y, 0)).normalized()
        frontness = max(0.0, -out.y)
        if frontness > 0.97 and abs(p.x) < 0.013: cps.append(None); continue
        length = 0.038 + 0.03 * frontness ** 3
        tip = trees[shirt.name].find_nearest(p + out * length + V(0, 0, -0.012))
        root = p + V(0, 0, 0.008) + out * 0.002
        if tip[0] is None: cps.append(None); continue
        n = tip[1] if tip[1].dot(out) > -0.2 else -tip[1]
        cps.append((root, tip[0] + n * 0.003, n, out))
    rows = [None if q is None else [vert(q[0], shirt), vert(q[1], shirt), vert(q[1] - q[2] * 0.0025, shirt), vert(q[0] - q[3] * 0.0025, shirt)] for q in cps]
    for a, b in zip(rows, rows[1:] + rows[:1]):
        if a and b:
            for k in range(4): face((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]), SHIRT)
    # Hems on the sleeves and the shirt's bottom, the jeans' cuffs: a band 1.6-2 cm deep standing 2.2 mm proud.
    def hem(g, ring, depth, m, thread):
        me = g.data; bmh = bmesh.new(); bmh.from_mesh(me); bmh.verts.ensure_lookup_table(); bmh.normal_update()
        pts = []
        for i in ring:
            v = bmh.verts[i]
            inner = [e.other_vert(v).co - v.co for e in v.link_edges if not e.is_boundary]
            u = (sum(inner, Vector()) / max(len(inner), 1)).normalized() if inner else V(0, 0, 1)
            pts.append((v.co.copy(), v.normal.copy(), u))
        bmh.free()
        rows = [[vert(p, g), vert(p + n * 0.0022, g), vert(p + u * depth + n * 0.0022, g), vert(p + u * depth, g)] for p, n, u in pts]
        for a, b in zip(rows, rows[1:] + rows[:1]):
            for k in range(3): face((a[k], a[k + 1], b[k + 1], b[k]), m)
        if thread:
            tp = [(p + u * (depth - 0.004), n * 1.0) for p, n, u in pts]
            tp = [(p + n * 0.0022, n) for p, n in tp]
            strip(g, tp + tp[:1], 0.0016, 0.0009, THREAD)
    for r in hems: hem(shirt, r, 0.016, SHIRT, False)
    jv = jeans.data.vertices
    for r in loops[jeans.name]:
        if sum(jv[i].co.z for i in r) / len(r) < 0.4: hem(jeans, r, 0.02, DENIM, True)
    # The jeans' stitching, laid on from the front, the back and the sides.
    made = 0
    for s in (1, -1):
        arc = [V(s * (0.10 + 0.068 * (1 - math.cos(t * math.pi / 2))), 0, 0.925 - 0.085 * math.sin(t * math.pi / 2)) for t in [i / 8 for i in range(9)]]
        made += stitch(jeans, arc, FRONT, rows=2)
        # a back patch pocket: 11 x 12 cm with a point at the bottom, raised 1.5 mm, stitched round
        cx = s * 0.085
        outline = [V(cx - 0.055, 0, 0.905), V(cx + 0.055, 0, 0.905), V(cx + 0.05, 0, 0.805), V(cx, 0, 0.785), V(cx - 0.05, 0, 0.805), V(cx - 0.055, 0, 0.905)]
        pts = [h for z in [0.903 - 0.1 * i / 10 for i in range(11)] for h in [onto(jeans, V(cx, 0, z), BACK)] if h]
        strip(jeans, pts, 0.1, 0.0015, DENIM, base=0.001)
        made += stitch(jeans, outline, BACK, rows=2)
        side = V(-s, 0, 0)
        made += stitch(jeans, [V(s * 0.6, 0.0, 0.84), V(s * 0.6, 0.0, 0.26)], side)
    made += stitch(jeans, [V(-0.032, 0, 0.925), V(-0.032, 0, 0.83), V(-0.016, 0, 0.805), V(0.0, 0, 0.80)], FRONT, rows=2)
    made += stitch(jeans, [V(-0.17, 0, 0.915), V(0.0, 0, 0.875), V(0.17, 0, 0.915)], BACK, rows=2)
    bm.normal_update()
    for f in bm.faces:   # every face turned out from the cloth under it (the strips are open: no inside to recalc from)
        g = owner[f.verts[0].index][0]
        hit = trees[g.name].find_nearest(f.calc_center_median())
        if hit[0] is not None and f.normal.dot(hit[1]) < 0: f.normal_flip()
    bm.normal_update()
    me = bpy.data.meshes.new("Explorer_Trim")
    bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    trim = bpy.data.objects.new("Explorer_Trim", me)
    shirt.users_collection[0].objects.link(trim)
    trim.parent = shirt.parent; trim.matrix_world = Matrix.Identity(4)
    groups = {}
    for i, (g, j) in enumerate(owner):
        for w in g.data.vertices[j].groups:
            name = g.vertex_groups[w.group].name
            vg = groups.get(name) or trim.vertex_groups.new(name=name); groups[name] = vg
            vg.add([i], w.weight, "REPLACE")
    trim.modifiers.new("Armature", 'ARMATURE').object = rig
    log("cloth: shirt", len(shirt.data.vertices), "and jeans", len(jeans.data.vertices), "verts smoothed and folded; trim",
        len(me.vertices), "verts (", made, "stitch points )")
    return trim

LOOKS = {
    "explorer": dict(blend="explorer_new.blend", out="explorer_full.glb", skin=None),
    # Wade is white: a fair skin in place of the blend's tan (linear RGB).
    "wade": dict(blend="explorer_wade.blend", out="wade_full.glb", skin=(0.80, 0.52, 0.40, 1.0)),
    # The enemy crew (Enemy.cs draws every one): Rook's body with its own face, darker skin and hair, a white shirt the
    # game tints in each one's outfit colour (FullBody.Tinted), dark work trousers; their rifle, swim and climb clips too.
    "crew": dict(blend="explorer_new.blend", out="crew_full.glb", skin=(0.50, 0.30, 0.19, 1.0), face="crew", crew=True,
                 colours={"Explorer_Shirt_Mat": (1.0, 1.0, 1.0, 1.0), "Explorer_Jeans_Mat": (0.035, 0.035, 0.028, 1.0),
                          "Explorer_Hair_Mat": (0.012, 0.010, 0.009, 1.0)}),
}
CREW_CLIPS = {"rifle_idle": "rifle-idle", "rifle_walk": "rifle-walk", "rifle_run": "rifle-run", "climb": "climb-wall"}   # Mesh2Motion (CC0)

def build_body(who, guns):
    look = LOOKS[who]
    bpy.ops.wm.open_mainfile(filepath=os.path.join(EXP, "out", look["blend"]))
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    assert rig.matrix_world == Matrix.Identity(4), "the rig must sit at the origin unturned"
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    close_nape(meshes)
    fix_hair(meshes)
    close_shells(meshes)
    close_waist(meshes, rig)
    by = {o.name: o for o in meshes}
    if "Explorer_Shirt" in by and "Explorer_Skin" in by:
        fit_collar(by["Explorer_Shirt"], by["Explorer_Skin"], rig)
        flush_shirt(by["Explorer_Shirt"])
        sink_skin(by["Explorer_Skin"], by["Explorer_Shirt"], rig)
        smooth_arms(by["Explorer_Skin"])
    trim = cloth_details(by, rig) if who == "explorer" else None   # (Rook; Wade keeps his own clothes)
    if trim: meshes.append(trim)
    for o in meshes:   # bake the shell thickness (Solidify) into the mesh; keep the Armature modifier
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            if m.type != 'ARMATURE': bpy.ops.object.modifier_apply(modifier=m.name)
    if look["skin"]:
        mat = bpy.data.materials["Explorer_Skin_Mat"]
        bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = look["skin"]
        mat.diffuse_color = look["skin"]
    for name, col in look.get("colours", {}).items():
        mat = bpy.data.materials[name]
        bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = col
        mat.diffuse_color = col
    display_colours()
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import face_kit   # (a real head in place of the egg and its painted face)
    meshes = face_kit.make_head(meshes, rig, look)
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
        # The reload: the right hand keeps the fitted grip round the CZ, the left keeps the clip's own (it works the magazine).
        fingers = cz_fingers if pistol else {k: v for k, v in cz_fingers.items() if k.endswith(".R")} if game == "pistol_reload" else None
        bake(rig, game, poses, fingers=fingers, neck=0.5 if game in ("pistol_aim", "pistol_reload") else 0.0)
        made.append(f"{game}({len(poses)})")
    bake(rig, "run_jump", leap_arms(rig, leap_poses(rig, sample(rig, bpy.data.actions[CLIPS["jog"]])[0]), sample(rig, bpy.data.actions[CLIPS["sprint"]])))
    made.append("run_jump")
    # (UAL1, the rig's own source skeleton, as CLIPS: before strafe_poses, which clears the unused source actions)
    bake(rig, KNOCK, sample(rig, bpy.data.actions["Death01"]))
    made.append(KNOCK)
    if look.get("crew"):   # (UAL1 too: before the side-steps clear the source actions)
        bake(rig, "swim", sample(rig, bpy.data.actions["Swim_Fwd_Loop"]))
        made.append("swim")
        for game, src in CREW_CLIPS.items():
            bake(rig, game, strafe_poses(rig, src))
            made.append(game)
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
    bake(rig, LIE, strafe_poses(rig, UAL2, travel=True, clip="LayToIdle"))
    made.append(LIE)
    bake(rig, SLEEP, sleep_poses(rig, bpy.data.actions[LIE], near="L"))
    made.append(SLEEP)
    for game, clip in CARRY.items():
        act = bake(rig, game, strafe_poses(rig, UAL2, clip=clip))
        if game == "walk_carry":
            speed, way = made_speed(rig, act)
            log(game, "made at", round(speed, 3), "m/s, the body going", tuple(round(v, 2) for v in way))
        made.append(game)
    with open(os.path.join(MODELS, look["out"].replace(".glb", "_climb.json")), "w") as f: json.dump(marks, f, indent=1)
    log("clips", " ".join(made))
    for a in list(bpy.data.actions):
        if a.name not in CLIPS and a.name not in STRAFES and a.name not in CLIMBS and a.name not in SHIMMY_NAMES \
                and a.name not in ("rifle_aim", "walk_back", "run_jump", LIE, SLEEP, KNOCK, *CARRY, "swim", *CREW_CLIPS):
            bpy.data.actions.remove(a)
    for pb in rig.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    out = os.path.join(MODELS, look["out"])
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    for o in meshes: o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_skins=True, export_apply=False, export_yup=True,
                              export_vertex_color='ACTIVE')   # (the jeans' wear)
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
