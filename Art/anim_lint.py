# Animation lint: scores clips for what makes motion read as fake. Run with:
#   blender --background --factory-startup --python anim_lint.py -- <file.glb|.fbx|.bvh> [clip ...] [--loop]
# For each clip (every action in the file, or the ones named) it reports:
#   foot slide    planted feet (low and slow) that still slide, cm per contact (real: ~0)
#   penetration   how far a foot goes below the ground, cm
#   joint range   the worst joint turn against its rest, against a human range (same table as Game/FullBody.cs)
#   jerk          the largest sudden change in acceleration of the hips and hands (smooth motion keeps it low)
#   balance       standing clips: how far the body's centre of mass strays outside the feet, cm
#   loop seam     looping clips: the pose and speed jump between the last frame and the first
# Bones are found by Rigify (DEF-...), Mixamo (mixamorig:...) or UE (pelvis, foot_l...) names.
import bpy, math, os, sys
from mathutils import Vector

def log(*a): print("[lint]", *a); sys.stdout.flush()

ALIASES = {
    "hips": ["DEF-hips", "mixamorig:Hips", "pelvis", "Hips"],
    "foot.L": ["DEF-foot.L", "mixamorig:LeftFoot", "foot_l", "LeftFoot"], "foot.R": ["DEF-foot.R", "mixamorig:RightFoot", "foot_r", "RightFoot"],
    "toe.L": ["DEF-toe.L", "mixamorig:LeftToeBase", "ball_l", "LeftToeBase"], "toe.R": ["DEF-toe.R", "mixamorig:RightToeBase", "ball_r", "RightToeBase"],
    "hand.L": ["DEF-hand.L", "mixamorig:LeftHand", "hand_l", "LeftHand"], "hand.R": ["DEF-hand.R", "mixamorig:RightHand", "hand_r", "RightHand"],
}
# Rough segment masses (share of body weight) for the centre of mass, by name fragments.
MASS = [("spine", 0.43 / 3), ("hips", 0.14), ("head", 0.07), ("neck", 0.01), ("upper_arm", 0.028), ("forearm", 0.016),
        ("hand", 0.006), ("thigh", 0.10), ("shin", 0.047), ("foot", 0.015)]

def limit(name):
    n = name.lower()
    if "spine" in n: return 45
    if "neck" in n: return 45
    if "head" in n: return 50
    if "shoulder" in n or "clavicle" in n: return 35
    if "upper_arm" in n or "upperarm" in n or "arm" == n[-3:]: return 175
    if "forearm" in n or "lowerarm" in n: return 155
    if "hand" in n: return 85
    if "f_" in n or "thumb" in n or "index" in n or "pinky" in n or "ring" in n or "middle" in n: return 110
    if "thigh" in n or "upleg" in n: return 140
    if "shin" in n or "calf" in n or n.endswith("leg"): return 155
    if "foot" in n: return 60
    if "toe" in n or "ball" in n: return 70
    return 360

def find(arm, key):
    for n in ALIASES[key]:
        if n in arm.pose.bones: return arm.pose.bones[n]
    return None

def lint(arm, act, looped, say=True):
    sc = bpy.context.scene
    arm.animation_data.action = act
    if getattr(act, "slots", None) and arm.animation_data.action_slot is None: arm.animation_data.action_slot = act.slots[0]
    f0, f1 = (int(round(x)) for x in act.frame_range)
    fps = sc.render.fps / sc.render.fps_base
    W = arm.matrix_world
    feet = [b for b in (find(arm, "foot.L"), find(arm, "foot.R"), find(arm, "toe.L"), find(arm, "toe.R")) if b]
    tracked = [b for b in (find(arm, "hips"), find(arm, "hand.L"), find(arm, "hand.R")) if b]
    masses = [(pb, m) for pb in arm.pose.bones for frag, m in MASS if frag in pb.name.lower() and not pb.name.lower().startswith(("org", "mch"))]
    frames, worst_joint, worst_name = [], 0.0, ""
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        pos = {pb.name: W @ pb.head for pb in feet + tracked}
        com = sum(((W @ ((pb.head + pb.tail) / 2)) * m for pb, m in masses), Vector()) / max(1e-6, sum(m for _, m in masses))
        frames.append((pos, com))
        for pb in arm.pose.bones:
            if pb.parent is None: continue
            lim = limit(pb.name)
            if lim >= 360: continue
            now = pb.parent.matrix.to_quaternion().inverted() @ pb.matrix.to_quaternion()
            rest = pb.parent.bone.matrix_local.to_quaternion().inverted() @ pb.bone.matrix_local.to_quaternion()
            d = now @ rest.inverted()
            deg = math.degrees(2 * math.acos(min(1.0, abs(d.w))))
            if deg - lim > worst_joint: worst_joint, worst_name = deg - lim, f"{pb.name} {deg:.0f}deg (frame {f})"
    ground = min(p.z for pos, _ in frames for n, p in pos.items() if any(n == b.name for b in feet)) if feet else 0.0
    # The ground: the lowest any foot joint goes, unless the clip stands on z = 0 (then that).
    ground = 0.0 if abs(ground) < 0.12 else ground
    # Foot slide: a joint within 4 cm of its lowest and moving under 0.5 m/s is "planted"; its horizontal drift then.
    slide = 0.0
    for b in feet:
        low = min(pos[b.name].z for pos, _ in frames)
        run = None
        for i in range(1, len(frames)):
            a, c = frames[i - 1][0][b.name], frames[i][0][b.name]
            speed = (c - a).length * fps
            if c.z < low + 0.04 and speed < 0.5:
                run = run if run is not None else a
                slide = max(slide, (Vector((c.x, c.y)) - Vector((run.x, run.y))).length)
            else: run = None
    pen = max(0.0, max((ground - pos[b.name].z) for pos, _ in frames for b in feet) if feet else 0.0)
    # Jerk: third derivative of position, m/s^3 (the hips of a real walk stay well under ~200).
    jerk = 0.0
    for b in tracked:
        p = [fr[0][b.name] for fr in frames]
        for i in range(3, len(p)):
            j = (p[i] - 3 * p[i - 1] + 3 * p[i - 2] - p[i - 3]) * fps ** 3
            jerk = max(jerk, j.length)
    # Balance (only meaningful standing still): the centre of mass's ground point against the feet's box.
    bal = 0.0
    hips = find(arm, "hips")
    if hips and feet:
        travel = (frames[-1][0][hips.name] - frames[0][0][hips.name]).length
        for pos, com in frames:
            xs = [pos[b.name].x for b in feet]; ys = [pos[b.name].y for b in feet]
            dx = max(min(xs) - com.x, 0, com.x - max(xs)); dy = max(min(ys) - com.y, 0, com.y - max(ys))
            bal = max(bal, math.hypot(dx, dy))
        if travel > 0.3: bal = -1   # moving clip: balance is dynamic, not scored
    seam = ""
    if looped and len(frames) > 2:
        jump = max((frames[-1][0][n] - frames[0][0][n]).length for n in frames[0][0])
        v_end = max(((frames[-1][0][n] - frames[-2][0][n]) - (frames[1][0][n] - frames[0][0][n])).length * fps for n in frames[0][0])
        seam = f"  loop seam: pose jump {jump*100:.1f} cm, speed jump {v_end:.2f} m/s"
    if say: log(f"{act.name}: {f1 - f0 + 1} frames at {fps:g} fps | foot slide {slide*100:.1f} cm | below ground {pen*100:.1f} cm | "
        f"worst joint {'+%.0f past range: %s' % (worst_joint, worst_name) if worst_joint > 0 else 'in range'} | "
        f"jerk {jerk:.0f} m/s^3 | balance {'n/a (moving)' if bal < 0 else '%.1f cm outside feet' % (bal*100)}{seam}")
    # Ground speed: the hips' travel, or for an in-place clip how fast a planted toe slides back (the treadmill).
    secs = max(1e-6, (f1 - f0) / fps)
    travel = (Vector((frames[-1][0][hips.name].x, frames[-1][0][hips.name].y)) - Vector((frames[0][0][hips.name].x, frames[0][0][hips.name].y))).length / secs if hips else 0.0
    toes = [b for b in feet if "toe" in b.name.lower() or "ball" in b.name.lower()] or feet
    tread = []
    for i in range(1, len(frames)):
        low = min(toes, key=lambda b: frames[i][0][b.name].z)
        a, c = frames[i - 1][0][low.name], frames[i][0][low.name]
        tread.append(Vector((c.x - a.x, c.y - a.y)).length * fps)
    tread = sorted(tread)[len(tread) // 2] if tread else 0.0
    return dict(slide=slide, pen=pen, joint=worst_joint, joint_at=worst_name, jerk=jerk, balance=bal,
                frames=f1 - f0 + 1, fps=fps, seconds=secs, speed=max(travel, tread), travels=travel > tread)

def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    looped = "--loop" in args
    args = [a for a in args if a != "--loop"]
    path, names = args[0], args[1:]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ext = os.path.splitext(path)[1].lower()
    if ext == ".bvh": bpy.ops.import_anim.bvh(filepath=path, update_scene_fps=True)
    elif ext == ".fbx": bpy.ops.import_scene.fbx(filepath=path)
    else: bpy.ops.import_scene.gltf(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    arm.animation_data_create()
    for t in list(arm.animation_data.nla_tracks): arm.animation_data.nla_tracks.remove(t)
    acts = [a for a in bpy.data.actions if not names or a.name in names]
    for a in acts: lint(arm, a, looped or "loop" in a.name.lower())

if __name__ == "__main__": main()   # Art/anim_catalog.py imports lint()
