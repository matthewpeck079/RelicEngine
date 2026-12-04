# The Roblox game's characters on their full skeleton, with Relic's mocap clips, the guns' fitted grips and the guns
# themselves. Run (from Art/):
#   blender -b --factory-startup --python build_roblox_body.py -- explorer      -> Content/Models/explorer_full.glb
#   blender -b --factory-startup --python build_roblox_body.py -- wade          -> Content/Models/wade_full.glb
#   blender -b --factory-startup --python build_roblox_body.py -- guns          -> Content/Models/Guns/*.glb
# Sources (Port/roblox/art_src): explorer/out/explorer_new.blend (the Explorer) and explorer_wade.blend (Wade), both
# already on Quaternius' 53-bone skeleton (fingers included) with their own weights; the AKM (ak2/out/akm.blend) and
# the CZ 75 (cz/out/cz75.blend); the grips fitted in Blender for the Roblox game: explorer/akgrip/fit23.json (both
# hands on the AKM) and explorer/grip/fit3.json (the right hand on the CZ). Every clip is Quaternius' Universal
# Animation Library (CC0, Art/mocap/quaternius) or Mesh2Motion's rifle-idle (CC0), as the Roblox game played them.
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
        b = eb.new(name); b.parent = h; b.use_connect = False; b.use_deform = False
        b.head = Vector((0, 0, 0)); b.tail = Vector((0, 0.05, 0))
        b.matrix = m
        log(name, "at", tuple(round(x, 3) for x in b.head))
    bpy.ops.object.mode_set(mode='OBJECT')
    return fit_ak["pose"], fit_cz["pose"]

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
        rings = [(r, es, sum((v.co for v in r), Vector()) / len(r)) for r, es in edge_loops(bm)]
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
            bmesh.ops.remove_doubles(bm, verts=list(set(ra) | set(rb)), dist=1e-5)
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
            bmesh.ops.remove_doubles(bm, verts=list(set(a) | set(b)), dist=1e-5)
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
    log("clips", " ".join(made))
    for a in list(bpy.data.actions):
        if a.name not in CLIPS and a.name != "rifle_aim": bpy.data.actions.remove(a)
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
