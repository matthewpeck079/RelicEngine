# The explorer on a full skeleton (Quaternius' 53-bone Rigify skeleton: three spine bones, neck, collarbones,
# hands, toes) with motion-capture clips played as made. Run with:
#   blender --background --factory-startup --python build_explorer_full.py
# Reads ../Content/Models/explorer.glb (13 bones, from build_explorer.py) and Quaternius' Universal Animation
# Library (CC0, Art/mocap/quaternius). Writes ../Content/Models/explorer_full.glb, drawn by Game/FullBody.cs when
# GameSettings.FullSkeleton is on.
#
# How: the Quaternius skeleton is fitted into the explorer's body (each bone moved onto the explorer's joints, its
# twist kept), the explorer's skin weights are split along the new bones (the one spine bone into three, the
# forearm into forearm and hand...), and every clip is copied bone for bone: each bone takes the world turn of the
# same bone in the source, so it points exactly where the mocap points it.
import bpy, glob, math, os, runpy, sys, traceback
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
SRC = glob.glob(os.path.join(ART, "mocap", "quaternius", "**", "AnimationLibrary_Godot_Standard.glb"), recursive=True)
CLIPS = {   # game name: Quaternius action
    # walk: the upright one (Walk_Loop is a hunched, head-down, bent-knee shuffle on the mannequin itself).
    "idle": "Idle_Loop", "walk": "Walk_Formal_Loop", "jog": "Jog_Fwd_Loop", "sprint": "Sprint_Loop",
    "jump_start": "Jump_Start", "jump": "Jump_Loop", "land": "Jump_Land",
    "pistol_aim": "Pistol_Aim_Neutral",   # the upper body's two-handed pistol stance, laid over the legs' clip
    "rifle_aim": "rifle_hold",            # the AK's: Mesh2Motion's rifle-idle, copied onto the Quaternius skeleton first
    "gun_walk": "rifle_walk_src",         # the legs with a gun out: a crouched, rolling gun walk and run (the plain walk
    "gun_run": "rifle_run_src",           # played 2.3 times too fast under a still gun looked goofy)
}
COPIED = {"rifle_hold": "rifle-idle", "rifle_walk_src": "rifle-walk", "rifle_run_src": "rifle-run"}   # Quaternius has no
# rifle: these come from Art/mocap/mesh2motion (build_crew_full.copy_clip)
# Feet keep the source's own rest angle, so they copy its turn from rest rather than its exact angle: Quaternius'
# foot slopes down from a high ankle, the explorer's boot is flat under a low one, and pointing the boot like the
# source's foot sank its toes 4 cm into the ground.
AS_TURN = ("DEF-foot.L", "DEF-toe.L", "DEF-foot.R", "DEF-toe.R",
           # The collarbones too: the explorer's lie at another angle from the mannequin's, and copying the exact angle
           # swung them 20-30 degrees up standing (54 aiming), carrying the shoulder joints off the body.
           "DEF-shoulder.L", "DEF-shoulder.R")
# The Survival Character's (Epic) finger bones -> Quaternius'.
FINGERS = {}
for s, S in (("l", "L"), ("r", "R")):
    for f in ("index", "middle", "ring", "pinky"):
        for n in (1, 2, 3): FINGERS[f"{f}_0{n}_{s}"] = f"DEF-f_{f}.0{n}.{S}"
    for n in (1, 2, 3): FINGERS[f"thumb_0{n}_{s}"] = f"DEF-thumb.0{n}.{S}"

TWO_HANDED = {"pistol_aim", "rifle_aim"}

def support_hand(f_rig, q_rig, f0, f1):
    """A two-handed grip: the explorer's arms aren't the mannequin's length, so the same arm turns left his left hand
    short of the right, open under it. Bend the left arm (two-bone IK, the elbow kept on its side) until the left
    wrist sits where the mannequin's does from its right hand; the left hand keeps its turn, so it wraps the fist."""
    sc = bpy.context.scene
    for pb in f_rig.pose.bones:
        for c in pb.constraints: c.mute = True
    W, Wi = f_rig.matrix_world, f_rig.matrix_world.inverted()
    up, fore, hand = (f_rig.pose.bones[n] for n in ("DEF-upper_arm.L", "DEF-forearm.L", "DEF-hand.L"))
    moved = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        qd = (q_rig.matrix_world @ q_rig.pose.bones["DEF-hand.L"].head) - (q_rig.matrix_world @ q_rig.pose.bones["DEF-hand.R"].head)
        tgt = W @ f_rig.pose.bones["DEF-hand.R"].head + qd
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
            p.keyframe_insert("rotation_quaternion", frame=f)
        moved.append((c - c2).length)
    for pb in f_rig.pose.bones:
        for c in pb.constraints: c.mute = False
    log("support hand moved", round(max(moved), 3), "m onto the grip")

def hand_bone(epic_name):
    """Where an Epic hand-area weight goes on the full skeleton (None: not the hand's)."""
    s = "L" if epic_name.endswith("_l") else "R" if epic_name.endswith("_r") else None
    if s is None: return None
    if epic_name in FINGERS: return FINGERS[epic_name]
    if epic_name.startswith(("hand_", "index_meta", "middle_meta", "ring_meta", "pinky_meta")): return f"DEF-hand.{s}"
    if epic_name.startswith("lowerarm"): return f"DEF-forearm.{s}"
    return None
ELBOW = 0.04  # metres either side of the elbow over which the sleeve turns from upper arm to forearm
BLEND = 0.03  # metres either side of a new joint over which the split skin weights cross-fade

def log(*a): print("[full]", *a); sys.stdout.flush()

def imported(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    return [o for o in bpy.data.objects if o not in before]

def smooth(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    exp = imported(os.path.join(MODELS, "explorer.glb"))
    e_rig = next(o for o in exp if o.type == 'ARMATURE')
    body = next(o for o in exp if o.type == 'MESH' and o.parent == e_rig)
    for o in exp:
        if o not in (e_rig, body): bpy.data.objects.remove(o)
    src = imported(SRC[0])
    q_rig = next(o for o in src if o.type == 'ARMATURE')
    for o in src:
        if o is not q_rig: bpy.data.objects.remove(o)
    crew = runpy.run_path(os.path.join(ART, "build_crew_full.py"), run_name="crew")
    for name, m2m in COPIED.items():   # onto the unscaled source skeleton, before it is sized
        crew["copy_clip"](q_rig, os.path.join(ART, "mocap", "mesh2motion", m2m + ".glb"), name)
    fps = bpy.context.scene.render.fps
    log("source fps", fps, "actions", len(bpy.data.actions))

    E = {b.name: (e_rig.matrix_world @ b.head_local, e_rig.matrix_world @ b.tail_local) for b in e_rig.data.bones}
    Q = {b.name: (q_rig.matrix_world @ b.head_local, q_rig.matrix_world @ b.tail_local) for b in q_rig.data.bones}

    # Size the source like the explorer by leg length; stand it so its ankles are where the explorer's are.
    e_leg = (E["thigh_L"][0] - E["shin_L"][1]).length
    q_leg = (Q["DEF-thigh.L"][0] - Q["DEF-shin.L"][1]).length
    r = e_leg / q_leg
    q_rig.scale = (r, r, r)
    q_rig.location.z = E["shin_L"][1].z - Q["DEF-shin.L"][1].z * r
    log("scale", round(r, 3), "lift", round(q_rig.location.z, 3))

    # The explorer's toes: the front of the vertices its foot moves.
    gi = body.vertex_groups["foot_L"].index
    front = min((body.matrix_world @ v.co).y for v in body.data.vertices
                if any(g.group == gi and g.weight > 0.5 for g in v.groups))
    ankle_L, ankle_R = E["shin_L"][1], E["shin_R"][1]
    def ball(a): return Vector((a.x, a.y + 0.62 * (front - a.y), 0.03))
    def toe(a): return Vector((a.x, front, 0.02))
    # The fingers: the explorer's body is the Fab Survival Character, whose own (Epic) skeleton has finger bones and
    # weights that build_real_character.py merged into the forearm. Pose it onto the explorer exactly as that script
    # does and keep the hands: where its finger joints are, and each hand vertex's finger weights.
    RC = runpy.run_path(os.path.join(ART, "build_real_character.py"), run_name="real_character")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(RC["FAB"], "survival_character.fbx"))
    fab = [o for o in bpy.data.objects if o not in before]
    epic = next(o for o in fab if o.type == 'ARMATURE')
    RC["pose_onto"](epic, {n: E[n][0] for n in E})
    ej = {pb.name: (epic.matrix_world @ pb.head, epic.matrix_world @ pb.tail) for pb in epic.pose.bones}
    hands_src = [o for o in fab if o.type == 'MESH' and o.name in ("Body3", "Gloves")]
    for o in hands_src: RC["bake"](o)
    for o in fab:
        if o not in hands_src: bpy.data.objects.remove(o)
    hip = E["hips"][0]; neck = E["head"][0]
    sp = [hip.lerp(neck, t) for t in (0.17, 0.42, 0.70, 1.0)]   # Quaternius' own spine split
    wrist_L, wrist_R = E["forearm_L"][1], E["forearm_R"][1]
    hand = lambda w, f: w + (w - E[f][0]).normalized() * 0.09
    place = {   # full bone: (head, tail) on the explorer
        "DEF-hips": (hip, hip + Vector((0, 0, 0.1))),
        "DEF-spine.001": (sp[0], sp[1]), "DEF-spine.002": (sp[1], sp[2]), "DEF-spine.003": (sp[2], sp[3]),
        "DEF-neck": (neck, neck + Vector((0, 0, 0.09))), "DEF-head": (neck + Vector((0, 0, 0.09)), neck + Vector((0, 0, 0.3))),
        "DEF-shoulder.L": (Vector((0.02, 0, sp[3].z - 0.03)), E["upperarm_L"][0]),
        "DEF-shoulder.R": (Vector((-0.02, 0, sp[3].z - 0.03)), E["upperarm_R"][0]),
        "DEF-upper_arm.L": E["upperarm_L"], "DEF-forearm.L": E["forearm_L"], "DEF-hand.L": (wrist_L, hand(wrist_L, "forearm_L")),
        "DEF-upper_arm.R": E["upperarm_R"], "DEF-forearm.R": E["forearm_R"], "DEF-hand.R": (wrist_R, hand(wrist_R, "forearm_R")),
        "DEF-thigh.L": E["thigh_L"], "DEF-shin.L": E["shin_L"], "DEF-foot.L": (ankle_L, ball(ankle_L)), "DEF-toe.L": (ball(ankle_L), toe(ankle_L)),
        "DEF-thigh.R": E["thigh_R"], "DEF-shin.R": E["shin_R"], "DEF-foot.R": (ankle_R, ball(ankle_R)), "DEF-toe.R": (ball(ankle_R), toe(ankle_R)),
    }
    # A finger bone runs from its knuckle to the next one (an FBX bone's own tail points wherever its axes did: the
    # Epic bones lay across the fingers, and the grip came out mangled); the last segment carries on as far again.
    for epic_name, full_name in FINGERS.items():
        if epic_name not in ej: continue
        n = int(epic_name.split("_")[1])
        head = ej[epic_name][0]
        nxt = epic_name.replace(f"_0{n}_", f"_0{n + 1}_")
        if nxt in ej: tail = ej[nxt][0]
        else:
            prev = epic_name.replace(f"_0{n}_", f"_0{n - 1}_")
            tail = head + (head - ej[prev][0]) * 0.8 if prev in ej else ej[epic_name][1]
        place[full_name] = (head, tail)
    log("finger bones", sum(1 for n in FINGERS.values() if n in place), "of", len(FINGERS))

    # The full skeleton: a copy of the source's, fingers left out (the explorer's hands are one piece).
    bpy.ops.object.select_all(action='DESELECT')
    q_rig.select_set(True); bpy.context.view_layer.objects.active = q_rig
    bpy.ops.object.duplicate()
    f_rig = bpy.context.active_object
    f_rig.name = f_rig.data.name = "explorer_rig"
    f_rig.animation_data_clear()
    f_rig.scale = (1, 1, 1); f_rig.location = (0, 0, 0)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = f_rig.data.edit_bones
    for b in list(eb):
        if b.name not in place and b.name != "root": eb.remove(b)
    q_frames = {b.name: (q_rig.matrix_world.to_3x3() @ b.matrix_local.to_3x3()).normalized() for b in q_rig.data.bones}
    # Which way each palm faces (the plane through wrist, index and pinky knuckles), on both skeletons: a hand or
    # finger turned only the least way onto the explorer's direction kept the mannequin's palm facing, and the
    # explorer's palms rest facing elsewhere, so every finger of the pistol grip came out twisted.
    def palm(j, hand, index, pinky): return (j(index) - j(hand)).cross(j(pinky) - j(hand)).normalized()
    palms = {}
    for s, S in (("l", "L"), ("r", "R")):
        if f"index_01_{s}" in ej and f"pinky_01_{s}" in ej:
            palms[S] = (palm(lambda n: Q[n][0], f"DEF-hand.{S}", f"DEF-f_index.01.{S}", f"DEF-f_pinky.01.{S}"),
                        palm(lambda n: ej[n][0], f"hand_{s}", f"index_01_{s}", f"pinky_01_{s}"))
    def frame(d, up):
        x = d.normalized(); z = (up - x * up.dot(x)).normalized(); return Matrix((x, z.cross(x), z)).transposed()
    for name, (h, t) in place.items():
        b = eb[name]
        q_dir = (Q[name][1] - Q[name][0]).normalized()
        if name in AS_TURN: t = h + q_dir * (Q[name][1] - Q[name][0]).length * r
        b.head, b.tail = h, t
        side = name[-1]
        if side in palms and ("forearm" in name or "hand" in name or "f_" in name or "thumb" in name):
            qp, ep = palms[side]
            turn = (frame((t - h), ep) @ frame(q_dir, qp).transposed()).to_quaternion()
        else:
            turn = q_dir.rotation_difference((t - h).normalized())
        b.align_roll(turn @ (q_frames[name] @ Vector((0, 0, 1))))
    eb["root"].head, eb["root"].tail = Vector((0, 0, 0)), Vector((0, -0.3, 0))
    for b in eb: b.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    log("full skeleton", len(f_rig.data.bones), "bones")

    # Skin: the explorer's weights, each old bone's split along the new bones that replace it.
    chains = {
        "hips": ["DEF-hips"], "spine": ["DEF-spine.001", "DEF-spine.002", "DEF-spine.003"], "head": ["DEF-neck", "DEF-head"],
        "upperarm_L": ["DEF-upper_arm.L"], "forearm_L": ["DEF-forearm.L", "DEF-hand.L"],
        "upperarm_R": ["DEF-upper_arm.R"], "forearm_R": ["DEF-forearm.R", "DEF-hand.R"],
        "thigh_L": ["DEF-thigh.L"], "shin_L": ["DEF-shin.L"], "foot_L": ["DEF-foot.L", "DEF-toe.L"],
        "thigh_R": ["DEF-thigh.R"], "shin_R": ["DEF-shin.R"], "foot_R": ["DEF-foot.R", "DEF-toe.R"],
    }
    old = {g.index: g.name for g in body.vertex_groups}
    new = {n: body.vertex_groups.new(name=n) for c in chains.values() for n in c}
    for v in body.data.vertices:
        p = body.matrix_world @ v.co
        for g in list(v.groups):
            if g.group not in old or g.weight <= 0: continue
            chain = chains[old[g.group]]
            # where along the chain the vertex is, by its nearest point on each bone
            joints = [place[chain[0]][0]] + [place[c][1] for c in chain]
            best, s, run = 1e9, 0.0, 0.0
            for i in range(len(chain)):
                a, b = joints[i], joints[i + 1]
                ab = b - a; L = ab.length
                t = max(0.0, min(1.0, (p - a).dot(ab) / (L * L))) if L > 1e-6 else 0.0
                d = (a + ab * t - p).length
                if d < best: best, s = d, run + t * L
                run += L
            bounds, run = [], 0.0
            for i in range(len(chain) - 1):
                run += (joints[i + 1] - joints[i]).length
                bounds.append(run)
            for i, n in enumerate(chain):
                lo = smooth(bounds[i - 1] - BLEND, bounds[i - 1] + BLEND, s) if i > 0 else 1.0
                hi = smooth(bounds[i] - BLEND, bounds[i] + BLEND, s) if i < len(bounds) else 0.0
                w = g.weight * (lo - hi)
                if w > 1e-4: new[n].add([v.index], w, 'ADD')
    # The hands: each vertex the forearm moved takes the hand and finger weights of the Fab body's nearest vertex
    # (same pose, same place), so the fingers can curl round a grip.
    from mathutils.kdtree import KDTree
    src_pts, src_w = [], []
    for o in hands_src:
        names = {g.index: g.name for g in o.vertex_groups}
        for v in o.data.vertices:
            w = {}
            for g in v.groups:
                b = hand_bone(names.get(g.group, ""))
                if b and g.weight > 0: w[b] = w.get(b, 0.0) + g.weight
            if any("hand" in b or "f_" in b or "thumb" in b for b in w):
                src_pts.append(o.matrix_world @ v.co); src_w.append(w)
    tree = KDTree(len(src_pts))
    for i, p in enumerate(src_pts): tree.insert(p, i)
    tree.balance()
    for b in {b for w in src_w for b in w}:
        if b not in new: new[b] = body.vertex_groups.new(name=b)
    moved, far = 0, []
    for v in body.data.vertices:
        wf = sum(g.weight for g in v.groups if old.get(g.group, "").startswith("forearm"))
        if wf <= 0: continue
        p, i, dist = tree.find(body.matrix_world @ v.co)
        if i is None or dist > 0.02:
            far.append(dist if i is not None else -1); continue
        w = src_w[i]; total = sum(w.values())
        side = "L" if any(old.get(g.group) == "forearm_L" for g in v.groups) else "R"
        for n in (f"DEF-forearm.{side}", f"DEF-hand.{side}"): new[n].remove([v.index])
        for b, x in w.items(): new[b].add([v.index], wf * x / total, 'ADD')
        moved += 1
    far.sort()
    log("hand vertices given finger weights:", moved, "; forearm vertices left:", len(far),
        "nearest source at", [round(x, 3) for x in far[:: max(1, len(far) // 8)]])
    for o in hands_src: bpy.data.objects.remove(o)
    # The elbows: the Fab body's sleeves blended upper arm into forearm over 22 cm, centred 4 cm above the joint, so
    # the arm bent along a long curve starting in the upper arm (a rubber hose, in every version). Split each such
    # vertex's arm weight across the joint itself instead, cross-fading over ELBOW either side of it.
    fixed = 0
    for S in "LR":
        e, wr = place[f"DEF-forearm.{S}"]
        sh = place[f"DEF-upper_arm.{S}"][0]
        along = (wr - e).normalized()
        gu, gf = new[f"DEF-upper_arm.{S}"], new[f"DEF-forearm.{S}"]
        for v in body.data.vertices:
            w = {g.group: g.weight for g in v.groups}
            wu, wf = w.get(gu.index, 0.0), w.get(gf.index, 0.0)
            if wu <= 0 or wf <= 0: continue
            s = (body.matrix_world @ v.co - e).dot(along)
            share = smooth(-ELBOW, ELBOW, s)
            gu.add([v.index], (wu + wf) * (1 - share), 'REPLACE')
            gf.add([v.index], (wu + wf) * share, 'REPLACE')
            fixed += 1
    log("elbow vertices re-split at the joint:", fixed)
    for i in sorted(old, reverse=True): body.vertex_groups.remove(body.vertex_groups[old[i]])
    mw = body.matrix_world.copy()
    body.parent = f_rig; body.matrix_world = mw
    for m in body.modifiers:
        if m.type == 'ARMATURE': m.object = f_rig
    bpy.data.objects.remove(e_rig)

    # Clips: every bone takes its source bone's world turn; the hips also its place.
    bpy.context.view_layer.objects.active = f_rig
    bpy.ops.object.mode_set(mode='POSE')
    for pb in f_rig.pose.bones:
        c = pb.constraints.new('COPY_ROTATION'); c.target = q_rig; c.subtarget = pb.name
        if pb.name in ("DEF-hips", "root"):
            c = pb.constraints.new('COPY_LOCATION'); c.target = q_rig; c.subtarget = pb.name
    bpy.ops.object.mode_set(mode='OBJECT')
    q_rig.animation_data_create()
    f_rig.animation_data_create()
    made = []
    for game, src_name in CLIPS.items():
        act = bpy.data.actions.get(src_name)
        if act is None: log("missing", src_name); continue
        q_rig.animation_data.action = act
        f0, f1 = (int(round(x)) for x in act.frame_range)
        bpy.context.view_layer.objects.active = f_rig
        bpy.ops.object.select_all(action='DESELECT'); f_rig.select_set(True)
        bpy.ops.object.mode_set(mode='POSE')
        bpy.ops.pose.select_all(action='SELECT')
        f_rig.animation_data.action = None
        bpy.ops.nla.bake(frame_start=f0, frame_end=f1, only_selected=False, visual_keying=True,
                         clear_constraints=False, use_current_action=False, bake_types={'POSE'})
        bpy.ops.object.mode_set(mode='OBJECT')
        baked = f_rig.animation_data.action
        baked.name = game; baked.use_fake_user = True
        if game in TWO_HANDED: support_hand(f_rig, q_rig, f0, f1)
        track = f_rig.animation_data.nla_tracks.new(); track.name = game
        track.strips.new(game, f0, baked)
        f_rig.animation_data.action = None
        made.append(f"{game}({f1 - f0 + 1})")
    log("clips", " ".join(made))
    for pb in f_rig.pose.bones:
        for c in list(pb.constraints): pb.constraints.remove(c)
    bpy.data.objects.remove(q_rig)
    for a in list(bpy.data.actions):
        if a.name not in CLIPS: bpy.data.actions.remove(a)

    out = os.path.join(MODELS, "explorer_fab_full.glb")   # the player is now the Roblox Explorer (build_roblox_body.py writes explorer_full.glb)
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_skins=True, export_apply=False)
    log("wrote", out, os.path.getsize(out) // 1024, "KB")

try:
    main()
except Exception:
    traceback.print_exc(); sys.exit(1)
