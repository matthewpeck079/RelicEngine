# Retarget an animation (Mixamo .fbx, or a .glb/.fbx on another humanoid skeleton) onto the explorer's skeleton, for
# Relic Engine's clip player (Game/AnimationClips.cs). Run with:
#   blender --background --factory-startup --python retarget_clip.py -- <source.fbx|.glb> <clip name> [out folder]
# The clip name is what plays it: idle, walk, run (one stride cycle), jump, fall. Writes <out folder>/<name>.glb
# (default ../Content/Animations); check it with:  RelicEngine.exe --clips
#
# How: the game rebuilds every joint from bone directions with its own bone lengths, so only directions carry over.
# Each frame, the source's joint positions give every bone's direction; each bone's turn from its rest pose gives the
# side axes (the way the head faces, the way elbows and knees bend). Proportions don't matter, nor do bone rolls.
# The source may face any way: it's turned to face the explorer's way from its rest pose. Root motion is kept here
# and taken out by the game.
#
# Skeletons it knows (by bone names, any "prefix:" stripped): Mixamo, and the explorer's own (a round trip, to test).
# For another skeleton, add its names to MAPS below.
import bpy, math, os, runpy, sys, traceback
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
C = runpy.run_path(os.path.join(ART, "build_clips.py"), run_name="build_clips")
E = C["E"]
S = E["S"]
HIP_Y, HIP_HALF, THIGH, SHIN = E["HIP_Y"], E["HIP_HALF"], E["THIGH"], E["SHIN"]
SPINE, SHOULDER_HALF, UPPER_ARM, FOREARM = E["SPINE"], E["SHOULDER_HALF"], E["UPPER_ARM"], E["FOREARM"]
UP, FWD, RIGHT = C["UP"], C["FWD"], C["RIGHT"]
ANKLE_Z = 0.085 * S   # where the game's rig stands an ankle above the ground (CharacterRig.AnkleY)

def log(*a): print("[retarget]", *a); sys.stdout.flush()

# Joint -> (source bone, "head" or "tail"). Bones for side axes: the bone whose turn says which way that part faces.
MAPS = {
    "mixamo": dict(
        pelvis=("Hips", "head"), neck=("Neck", "head"), head=("Head", "head"), head_top=("Head", "tail"),
        hip_R=("RightUpLeg", "head"), knee_R=("RightLeg", "head"), ankle_R=("RightFoot", "head"), toe_R=("RightToeBase", "head"),
        hip_L=("LeftUpLeg", "head"), knee_L=("LeftLeg", "head"), ankle_L=("LeftFoot", "head"), toe_L=("LeftToeBase", "head"),
        sh_R=("RightArm", "head"), el_R=("RightForeArm", "head"), wr_R=("RightHand", "head"),
        sh_L=("LeftArm", "head"), el_L=("LeftForeArm", "head"), wr_L=("LeftHand", "head"),
        turn_hips="Hips", turn_spine="Spine2", turn_head="Head",
        turn_arm_R="RightArm", turn_arm_L="LeftArm", turn_leg_R="RightUpLeg", turn_leg_L="LeftUpLeg"),
    # Mesh2Motion's human (github.com/mesh2motion/mesh2motion-app, CC0): Unreal-style names.
    "mesh2motion": dict(
        pelvis=("pelvis", "head"), neck=("neck_01", "head"), head=("head", "head"), head_top=("head_leaf", "head"),
        hip_R=("thigh_r", "head"), knee_R=("calf_r", "head"), ankle_R=("foot_r", "head"), toe_R=("ball_r", "head"),
        hip_L=("thigh_l", "head"), knee_L=("calf_l", "head"), ankle_L=("foot_l", "head"), toe_L=("ball_l", "head"),
        sh_R=("upperarm_r", "head"), el_R=("lowerarm_r", "head"), wr_R=("hand_r", "head"),
        sh_L=("upperarm_l", "head"), el_L=("lowerarm_l", "head"), wr_L=("hand_l", "head"),
        turn_hips="pelvis", turn_spine="spine_03", turn_head="head",
        turn_arm_R="upperarm_r", turn_arm_L="upperarm_l", turn_leg_R="thigh_r", turn_leg_L="thigh_l"),
    # CMU Graphics Lab motion capture as BVH (Bruce Hahne's conversion, github.com/una-dinosauria/cmu-mocap).
    "cmu": dict(
        pelvis=("Hips", "head"), neck=("Neck", "head"), head=("Head", "head"), head_top=("Head", "tail"),
        hip_R=("RightUpLeg", "head"), knee_R=("RightLeg", "head"), ankle_R=("RightFoot", "head"), toe_R=("RightToeBase", "head"),
        hip_L=("LeftUpLeg", "head"), knee_L=("LeftLeg", "head"), ankle_L=("LeftFoot", "head"), toe_L=("LeftToeBase", "head"),
        sh_R=("RightArm", "head"), el_R=("RightForeArm", "head"), wr_R=("RightHand", "head"),
        sh_L=("LeftArm", "head"), el_L=("LeftForeArm", "head"), wr_L=("LeftHand", "head"),
        turn_hips="Hips", turn_spine="Spine1", turn_head="Head",
        turn_arm_R="RightArm", turn_arm_L="LeftArm", turn_leg_R="RightUpLeg", turn_leg_L="LeftUpLeg"),
    "explorer": dict(
        pelvis=("hips", "head"), neck=("head", "head"), head=("head", "head"), head_top=("head", "tail"),
        hip_R=("thigh_R", "head"), knee_R=("shin_R", "head"), ankle_R=("foot_R", "head"), toe_R=("foot_R", "tail"),
        hip_L=("thigh_L", "head"), knee_L=("shin_L", "head"), ankle_L=("foot_L", "head"), toe_L=("foot_L", "tail"),
        sh_R=("upperarm_R", "head"), el_R=("forearm_R", "head"), wr_R=("forearm_R", "tail"),
        sh_L=("upperarm_L", "head"), el_L=("forearm_L", "head"), wr_L=("forearm_L", "tail"),
        turn_hips="hips", turn_spine="spine", turn_head="head",
        turn_arm_R="upperarm_R", turn_arm_L="upperarm_L", turn_leg_R="thigh_R", turn_leg_L="thigh_L"),
}
# Explorer forearms reach past the wrist (their tail is 0.1 m on): that's fine, only directions are used.

def short(name): return name.split(":")[-1]

class Source:
    def __init__(self, arm):
        self.arm = arm
        names = {short(b.name): b.name for b in arm.pose.bones}
        self.map = next((m for m in MAPS.values() if all(v[0] in names for k, v in m.items() if not k.startswith("turn_"))
                         and all(m[k] in names for k in m if k.startswith("turn_"))), None)
        if self.map is None:
            raise RuntimeError("unknown skeleton (bones: %s): add its names to MAPS" % ", ".join(sorted(names)))
        self.names = names
        mw = arm.matrix_world
        self.mw, self.mrot = mw, mw.to_quaternion().to_matrix()
        # Rest: facing, size and where it stands.
        rest = lambda k: mw @ getattr(self.bone(k).bone, self.map[k][1] + "_local")
        right = rest("hip_R") - rest("hip_L"); right.z = 0
        fwd = UP.cross(right.normalized())
        self.face = self.turn_onto(fwd, FWD)   # the source's forward onto the explorer's (-Y)
        # Sized by leg length and stood on the ankles: a straight leg in the source is a straight leg on the explorer,
        # and every knee bends as far as the animator bent it. (Sized by hip height instead, a skeleton with shorter
        # legs for its hips - Mesh2Motion's - stood the explorer low, knees bent 40 degrees.)
        leg = (rest("knee_R") - rest("hip_R")).length + (rest("ankle_R") - rest("knee_R")).length
        self.scale = (THIGH + SHIN) / max(1e-4, leg)
        hips = (rest("hip_R") + rest("hip_L")) / 2
        self.origin = Vector((hips.x, hips.y, min(rest("ankle_R").z, rest("ankle_L").z) - ANKLE_Z / self.scale))

    @staticmethod
    def turn_onto(a, b):
        ang = math.atan2(a.cross(b).z, a.dot(b))
        return Matrix.Rotation(ang, 3, 'Z')

    def bone(self, key):
        return self.arm.pose.bones[self.names[self.map[key][0]]]

    def joint(self, key):
        pb = self.bone(key)
        p = self.mw @ (pb.head if self.map[key][1] == "head" else pb.tail)
        return self.face @ ((p - self.origin) * self.scale)

    def turn(self, key):
        """A bone's turn from its rest pose, world axes, explorer-facing."""
        pb = self.arm.pose.bones[self.names[self.map[key]]]
        d = self.mrot @ pb.matrix.to_3x3().normalized() @ (self.mrot @ pb.bone.matrix_local.to_3x3().normalized()).inverted()
        return self.face @ d @ self.face.transposed()

def bones_at(src):
    """The explorer's (head, direction, side) for every bone this frame, joints placed with its own lengths."""
    J = src.joint
    pelvis = (J("hip_R") + J("hip_L")) / 2   # the explorer's pelvis is the middle of its hips
    spine = (J("neck") - pelvis).normalized()
    spine_side = src.turn("turn_spine") @ RIGHT
    chest = pelvis + spine * SPINE
    neck = chest + spine * (0.03 * S)
    out = {"hips": (pelvis, src.turn("turn_hips") @ UP, J("hip_R") - J("hip_L")),
           "spine": (pelvis, spine, spine_side),
           "head": (neck, J("head_top") - J("head"), src.turn("turn_head") @ RIGHT)}
    body_right = (spine_side - spine * spine_side.dot(spine)).normalized()
    hip_axis = (J("hip_R") - J("hip_L")).normalized()
    for s, sx in (("R", -1), ("L", 1)):
        sh = chest - body_right * (sx * SHOULDER_HALF) - spine * (0.02 * S)
        up_dir = (J("el_" + s) - J("sh_" + s)).normalized()
        lo_dir = (J("wr_" + s) - J("el_" + s)).normalized()
        bend = src.turn("turn_arm_" + s) @ (-FWD)            # elbows poke backward from the rest pose
        side = bend.cross(up_dir)
        el = sh + up_dir * UPPER_ARM
        out["upperarm_" + s] = (sh, up_dir, side)
        out["forearm_" + s] = (el, lo_dir, side)
        hip = pelvis - hip_axis * (sx * HIP_HALF)
        th = (J("knee_" + s) - J("hip_" + s)).normalized()
        sn = (J("ankle_" + s) - J("knee_" + s)).normalized()
        kbend = src.turn("turn_leg_" + s) @ FWD               # knees poke forward
        kside = kbend.cross(th)
        knee = hip + th * THIGH
        ankle = knee + sn * SHIN
        out["thigh_" + s] = (hip, th, kside)
        out["shin_" + s] = (knee, sn, kside)
        out["foot_" + s] = (ankle, J("toe_" + s) - J("ankle_" + s), kside)
    return out

def main(argv):
    if len(argv) < 2:
        raise SystemExit("usage: blender --background --factory-startup --python retarget_clip.py -- <source> <name> [out folder]")
    source, name = os.path.abspath(argv[0]), argv[1].lower()
    out = os.path.abspath(argv[2]) if len(argv) > 2 else os.path.normpath(os.path.join(ART, "..", "Content", "Animations"))
    convert(source, name, out)

def convert(source, name, out, frames=None):
    """Retarget one animation file onto a freshly built explorer and export <out>/<name>.glb (mocap_clips.py batches it).
    frames: (first, last) source frames to keep (a loop cut from a longer take), or None for all of it."""
    ob, rig = E["make"]()
    before = set(bpy.data.objects)
    if source.lower().endswith(".fbx"): bpy.ops.import_scene.fbx(filepath=source)
    elif source.lower().endswith(".bvh"): bpy.ops.import_anim.bvh(filepath=source, update_scene_fps=True)   # keeps its 120 fps timing
    else: bpy.ops.import_scene.gltf(filepath=source)
    arms = [o for o in bpy.data.objects if o not in before and o.type == 'ARMATURE']
    arms = [a for a in arms if a.animation_data and a.animation_data.action] or arms
    if not arms: raise RuntimeError("no skeleton in " + source)
    src = Source(arms[0])
    act = src.arm.animation_data.action if src.arm.animation_data else None
    if act is None: raise RuntimeError("no animation on the skeleton in " + source)
    first, last = frames or tuple(int(round(f)) for f in act.frame_range)
    if source.lower().endswith(".bvh"):
        # A BVH's rest pose has the hips at the origin while its motion carries their real height: stand it on the
        # lowest its ankles go in the clip instead (from the rest pose, CMU's runner floated half a metre up).
        low = 1e9
        for f in range(first, last + 1):
            bpy.context.scene.frame_set(f)
            low = min(low, *((src.mw @ src.bone(k).head).z for k in ("ankle_R", "ankle_L")))
        src.origin.z = low - ANKLE_Z / src.scale
        # Its hips also start wherever the actor stood in the capture room; the game only takes out the drift from
        # there, so start them over the origin (else CMU's runner was drawn half a metre off the player).
        bpy.context.scene.frame_set(first)
        start = sum((src.mw @ (src.bone(k).head if src.map[k][1] == "head" else src.bone(k).tail)
                     for k in ("hip_R", "hip_L")), Vector()) / 2
        src.origin.x, src.origin.y = start.x, start.y
    log("source", os.path.basename(source), "skeleton", arms[0].name, "frames", first, "-", last,
        "at", bpy.context.scene.render.fps, "fps; scale", round(src.scale, 3))

    C["new_clip"](rig, name)
    scene = bpy.context.scene
    scene.frame_start, scene.frame_end = 0, last - first
    for f in range(first, last + 1):
        scene.frame_set(f)
        C["key"](rig, f - first, bones_at(src))   # from frame 0: glTF times are frame / fps
    # The source's own action must not ride along into the export.
    for a in list(bpy.data.actions):
        if a != rig.animation_data.action: bpy.data.actions.remove(a)
    C["export"](ob, rig, name, out)

if __name__ == "__main__":   # mocap_clips.py loads this file for convert()
    try:
        main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    except SystemExit:
        raise
    except Exception:
        traceback.print_exc()
        sys.exit(1)
