# Animation clips for Relic Engine's clip player (Game/AnimationClips.cs), keyed in code. Run with:
#   blender --background --factory-startup --python build_clips.py
# Rebuilds the explorer (build_explorer.py: same skeleton, same mesh), keys a clip on it and exports it as a .glb.
# Clips are keyed as joints, the way Game/CharacterRig.cs poses: a pelvis, a spine lean, and where the hands and feet
# go; two-bone IK finds the elbows and knees, and each bone's turn is worked out from the rest pose to the new one.
#
# Today it makes one demo clip, exactly 1.0 s long (it also checks raylib's 17 ms sampling: 59 frames):
#   ../Content/Animations/Demo/idle.glb   hands on hips, breathing, looking left and right
# It's in Demo/ so the game only plays it with ClipDemo on (Art/scenarios/clip_playback.txt).
import bpy, math, os, runpy, sys, traceback
from mathutils import Vector, Matrix, Quaternion

ART = os.path.dirname(os.path.abspath(__file__))
E = runpy.run_path(os.path.join(ART, "build_explorer.py"), run_name="build_explorer")
S = E["S"]
HIP_Y, HIP_HALF, THIGH, SHIN = E["HIP_Y"], E["HIP_HALF"], E["THIGH"], E["SHIN"]
SPINE, SHOULDER_HALF, UPPER_ARM, FOREARM = E["SPINE"], E["SHOULDER_HALF"], E["UPPER_ARM"], E["FOREARM"]
J = E["J"]
OUT = os.path.normpath(os.path.join(ART, "..", "Content", "Animations", "Demo"))
FPS = 30

def log(*a): print("[clips]", *a); sys.stdout.flush()

# Blender axes: up +Z, the character faces -Y, its right is -X.
UP, FWD, RIGHT = Vector((0, 0, 1)), Vector((0, -1, 0)), Vector((-1, 0, 0))

# Each bone's rest (direction, side axis): the frames SkinnedBody.BindFrames uses, in Blender axes.
def rest_frames():
    r = {"hips": (UP, RIGHT), "spine": (UP, RIGHT), "head": (UP, RIGHT)}
    for sx, s in ((-1, "R"), (1, "L")):
        j = J[sx]
        r["upperarm_" + s] = (j["el"] - j["sh"], RIGHT)
        r["forearm_" + s] = (j["el"] - j["sh"], RIGHT)
        r["thigh_" + s] = (-UP, -RIGHT)
        r["shin_" + s] = (-UP, -RIGHT)
        r["foot_" + s] = (Vector((0, -0.166, -0.03)), -RIGHT)
    return r

def basis(d, side):
    d = d.normalized(); s = (side - d * side.dot(d)).normalized()
    return Matrix((d, s, d.cross(s))).transposed()

def turn(rest, new):
    """The rotation taking a rest (direction, side) to a new one."""
    return basis(*new) @ basis(*rest).transposed()

def two_bone(a, target, l1, l2, pole):
    """Elbow / knee for a limb from a reaching for target, bending toward pole (as CharacterRig.TwoBone)."""
    d = target - a
    dist = min(max(d.length, abs(l1 - l2) + 1e-3), l1 + l2 - 1e-4)
    dirv = d.normalized()
    cos_a = max(-1.0, min(1.0, (l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist)))
    p = (pole - dirv * pole.dot(dirv)).normalized()
    mid = a + dirv * (l1 * cos_a) + p * (l1 * math.sqrt(1 - cos_a * cos_a))
    return mid, a + dirv * dist, p

def pose(pelvis, pitch, yaw, hand_r, hand_l):
    """Every bone's (head, direction, side) for one key, built like CharacterRig.Torso + Solve."""
    spine = Vector((0, -math.sin(pitch), math.cos(pitch)))
    chest = pelvis + spine * SPINE
    neck = chest + spine * (0.03 * S)
    head_side = Quaternion(UP, yaw) @ RIGHT
    out = {"hips": (pelvis, UP, RIGHT), "spine": (pelvis, spine, RIGHT), "head": (neck, spine, head_side)}
    for sx, s, hand, pole in ((-1, "R", hand_r, Vector((-1, 0.7, 0))), (1, "L", hand_l, Vector((1, 0.7, 0)))):
        sh = chest + RIGHT * (-sx * SHOULDER_HALF) - spine * (0.02 * S)
        el, wr, bend = two_bone(sh, hand, UPPER_ARM, FOREARM, pole)
        side = bend.cross(el - sh)
        out["upperarm_" + s] = (sh, el - sh, side)
        out["forearm_" + s] = (el, wr - el, side)
        hip = pelvis + RIGHT * (-sx * HIP_HALF)
        ankle = J[sx]["ankle"]                     # feet stay planted where they stand at rest
        knee, ank, kbend = two_bone(hip, ankle, THIGH, SHIN, FWD)
        kside = kbend.cross(knee - hip)
        out["thigh_" + s] = (hip, knee - hip, kside)
        out["shin_" + s] = (knee, ank - knee, kside)
        out["foot_" + s] = (ank, Vector((0, -0.166, -0.03)), kside)
    return out

def key(rig, frame, bones):
    rest = rest_frames()
    for name in ("hips", "spine", "head", "upperarm_R", "forearm_R", "upperarm_L", "forearm_L",
                 "thigh_R", "shin_R", "foot_R", "thigh_L", "shin_L", "foot_L"):   # parents first
        pb = rig.pose.bones[name]
        head, d, side = bones[name]
        rot = turn(rest[name], (d, side)) @ pb.bone.matrix_local.to_3x3()
        pb.matrix = Matrix.Translation(head) @ rot.to_4x4()
        bpy.context.view_layer.update()
        pb.keyframe_insert("location", frame=frame)
        pb.keyframe_insert("rotation_quaternion", frame=frame)

def idle(rig):
    """Hands on hips, breathing, a look left and right: 1.0 s, the last frame the same as the first."""
    for i in range(5):
        t = i / 4.0
        bob = 0.012 * S * math.cos(2 * math.tau * t)
        pelvis = Vector((0, 0, HIP_Y - 0.01 * S - bob))
        hand_r = pelvis + Vector((-0.2 * S, 0.0, 0.07 * S))
        hand_l = pelvis + Vector((0.2 * S, 0.0, 0.07 * S))
        key(rig, round(t * FPS), pose(pelvis, 0.04 + 0.025 * math.cos(math.tau * t), 0.45 * math.sin(math.tau * t), hand_r, hand_l))

def new_clip(rig, name):
    """Swap the explorer's one-frame rest "Pose" for an empty action to key `name` into."""
    old = rig.animation_data.action
    rig.animation_data.action = bpy.data.actions.new(name)
    if old: bpy.data.actions.remove(old)
    bpy.context.view_layer.objects.active = rig

def export(ob, rig, name, out=OUT):
    os.makedirs(out, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active = rig
    path = os.path.join(out, name + ".glb")
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
              export_skins=True, export_animations=True)
    try: bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE')
    except TypeError: bpy.ops.export_scene.gltf(**kw)
    log("exported", path)

if __name__ == "__main__":   # retarget_clip.py loads this file for key() and export()
    try:
        ob, rig = E["make"]()
        scene = bpy.context.scene
        scene.render.fps = FPS
        scene.frame_start, scene.frame_end = 0, FPS   # glTF times are frame / fps: key from frame 0 or the clip starts with a hold
        new_clip(rig, "idle")
        bpy.ops.object.mode_set(mode='POSE')
        idle(rig)
        bpy.ops.object.mode_set(mode='OBJECT')
        export(ob, rig, "idle")
    except Exception:
        traceback.print_exc()
        sys.exit(1)
