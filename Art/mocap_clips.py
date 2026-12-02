# Motion capture (BVH) to clips for Relic Engine's clip player (Game/AnimationClips.cs). Run with:
#   blender --background --factory-startup --python mocap_clips.py -- clips [name...]    (the game's clips, below)
#   blender --background --factory-startup --python mocap_clips.py -- measure            (100STYLE speeds, steps, strides)
# Reads the 100STYLE takes in Art/mocap/100STYLE (CC BY 4.0, "The 100STYLE Dataset - Ian Mason"): its own BVH
# reader and forward kinematics (no scene), so it can look over whole takes quickly.
import math, os, sys
from mathutils import Matrix, Vector

ART = os.path.dirname(os.path.abspath(__file__))
MOCAP = os.path.join(ART, "mocap", "100STYLE")

def log(*a): print("[mocap]", *a); sys.stdout.flush()

class Bvh:
    """A BVH take: joints (name, parent, offset, channels) and per-frame channel values. Units: metres, Y up."""
    def __init__(self, path):
        self.joints, self.frames, self.dt = [], [], 1 / 60
        with open(path) as fh: tok = fh.read().split()
        i, stack = 0, []
        while tok[i] != "MOTION":
            t = tok[i]
            if t in ("ROOT", "JOINT"):
                self.joints.append(dict(name=tok[i + 1], parent=stack[-1] if stack else -1, offset=None, channels=[], end=None))
                i += 2
            elif t == "End":
                i += 2                                   # "End Site"
                stack.append("end")
            elif t == "{":
                if stack and stack[-1] == "end": pass
                i += 1
                if not (stack and stack[-1] == "end"): stack.append(len(self.joints) - 1)
                else: stack[-1] = "endopen"
            elif t == "}":
                stack.pop(); i += 1
            elif t == "OFFSET":
                off = Vector([float(x) / 100 for x in tok[i + 1:i + 4]])
                if stack and stack[-1] == "endopen": self.joints[stack[-2]]["end"] = off
                else: self.joints[-1]["offset"] = off
                i += 4
            elif t == "CHANNELS":
                n = int(tok[i + 1]); self.joints[-1]["channels"] = tok[i + 2:i + 2 + n]; i += 2 + n
            else: i += 1
        n = int(tok[i + 2]); self.dt = float(tok[i + 5]); i += 6
        width = sum(len(j["channels"]) for j in self.joints)
        vals = [float(x) for x in tok[i:i + n * width]]
        self.frames = [vals[k * width:(k + 1) * width] for k in range(n)]
        self.index = {j["name"]: k for k, j in enumerate(self.joints)}

    def pose(self, f):
        """Global (position, rotation matrix) of every joint at frame f, metres, Y up."""
        vals, c, out = self.frames[f], 0, []
        for j in self.joints:
            pos, rot = Vector(j["offset"]), Matrix.Identity(3)
            for ch in j["channels"]:
                v = vals[c]; c += 1
                if ch == "Xposition": pos.x = v / 100
                elif ch == "Yposition": pos.y = v / 100
                elif ch == "Zposition": pos.z = v / 100
                else: rot = rot @ Matrix.Rotation(math.radians(v), 3, ch[0])
            if j["parent"] < 0: out.append((pos, rot))
            else:
                pp, pr = out[j["parent"]]
                out.append((pp + pr @ pos, pr @ rot))
        return out

    def joint(self, pose, name, tip=False):
        p, r = pose[self.index[name]]
        return p + r @ self.joints[self.index[name]]["end"] if tip else p

def flat(v): return Vector((v.x, 0.0, v.z))

def heading(b, pose):
    right = flat(b.joint(pose, "RightHip") - b.joint(pose, "LeftHip"))
    return Vector((0, 1, 0)).cross(right).normalized() * -1   # forward = right x up ... (see measure: checked by travel)

def measure(name):
    b = Bvh(os.path.join(MOCAP, name + ".bvh"))
    n = len(b.frames)
    poses = [b.pose(f) for f in range(n)]
    pel = [b.joint(p, "Hips") for p in poses]
    fwd = [heading(b, p) for p in poses]
    # Right foot's lead over the hips along the facing: one maximum per stride (the foot reaching forward).
    lead = [(b.joint(p, "RightAnkle") - pel[k]).dot(fwd[k]) for k, p in enumerate(poses)]
    peaks = [k for k in range(2, n - 2) if lead[k] >= max(lead[k - 2:k + 3]) and lead[k] > 0.05]
    peaks = [k for i, k in enumerate(peaks) if i == 0 or k - peaks[i - 1] > 12]
    rows = []
    for a, z in zip(peaks, peaks[1:]):
        if z - a > 150: continue
        travel = flat(pel[z] - pel[a])
        secs = (z - a) * b.dt
        turn = math.degrees(math.acos(max(-1, min(1, fwd[a].dot(fwd[z])))))
        along = travel.dot(fwd[a]); side = travel.dot(Vector((0, 1, 0)).cross(fwd[a]))
        rows.append((a, z, secs, travel.length / secs, along / secs, side / secs, turn))
    straight = [r for r in rows if r[6] < 6]
    log(f"{name}: {n} frames, {len(rows)} strides, {len(straight)} straight (turned < 6 deg)")
    if straight:
        sp = sorted(r[3] for r in straight); med = sp[len(sp) // 2]
        steady = [r for r in straight if abs(r[3] - med) < 0.15 * med]
        cyc = sorted(r[2] for r in steady)[len(steady) // 2]
        al = sorted(r[4] for r in steady)[len(steady) // 2]; sd = sorted(r[5] for r in steady)[len(steady) // 2]
        log(f"   speed {med:.2f} m/s (forward {al:+.2f}, sideways {sd:+.2f}), {2 / cyc:.2f} steps/s, stride {med * cyc:.2f} m per cycle, "
            f"{len(steady)} steady strides; speeds seen {sp[0]:.2f}-{sp[-1]:.2f}")

# The clips the game plays (Game/CharacterRigClips.cs), from Mesh2Motion's human animations (Art/mocap/mesh2motion,
# CC0, github.com/mesh2motion/mesh2motion-app). Each is one stride cycle (or a loop) played in place.
CLIPS = {
    "idle": "idle-subtle",
    "walk": "walk",
    "run": "jog",
    "sprint": "sprint",
    "walk_back": "walk-backwards",
    # A real jump in three parts (the game blends its arms toward the coded swing, taming jump-air's raised arm):
    "jump_start": "jump-start",   # crouch, push off, tuck: played from the push-off, as the player leaves the ground
    "jump": "jump-air",           # the flight, looped
    "land": "jump-land",          # legs reach down, the knees take the landing, standing up again
}

# CMU motion capture (Art/mocap/cmu, real capture, free for commercial use): game clip -> take. Into
# Content/Animations/CMU, which the game lays over the clips above when GameSettings.ClipSet is 1.
CMU_CLIPS = {
    "run": "78_06",       # RunningStraight, 4.8 m/s: the fastest CMU runner (102_05 is the same take again)
    "sprint": "78_06",    # ...played faster for the sprint (CMU has no sprint)
}

def cmu_cycle(path):
    """One stride cut from a CMU take: right-toe touchdown to the next (frames), and the speed it was run at (m/s at the
    explorer's leg length, 0.86 m)."""
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_anim.bvh(filepath=path, update_scene_fps=True)
    arm = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]
    pb = arm.pose.bones; W = lambda b: arm.matrix_world @ pb[b].head
    arm.data.pose_position = "REST"; bpy.context.view_layer.update()
    leg = (W("RightLeg") - W("RightUpLeg")).length + (W("RightFoot") - W("RightLeg")).length
    arm.data.pose_position = "POSE"
    act = arm.animation_data.action; f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    fps = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    z, hips = [], []
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f); z.append(W("RightToeBase").z); hips.append(W("Hips").copy())
    lo, hi = min(z), max(z); down = lo + 0.15 * (hi - lo)
    touch = [f0 + i for i in range(1, len(z)) if z[i] <= down < z[i - 1]]
    a, b = (touch[0], touch[1]) if len(touch) >= 2 else (f0, f1)
    d = hips[b - f0] - hips[a - f0]; d.z = 0
    speed = d.length * (0.86 / leg) / ((b - a) / fps)
    log(f"{os.path.basename(path)}: touchdowns {touch}, stride {a}-{b} ({(b - a) / fps:.3f} s), {speed:.2f} m/s")
    return (a, b), speed

def convert_cmu(names):
    import runpy
    R = runpy.run_path(os.path.join(ART, "retarget_clip.py"), run_name="retarget_clip")
    out = os.path.normpath(os.path.join(ART, "..", "Content", "Animations", "CMU"))
    speeds = {}
    for name in names:
        path = os.path.join(ART, "mocap", "cmu", CMU_CLIPS[name] + ".bvh")
        frames, speeds[name] = cmu_cycle(path)
        R["convert"](path, name, out, frames)
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "speeds.txt"), "w") as f:
        f.write("# The speed each stride clip was made at (m/s, explorer scale): measured from the take by mocap_clips.py\n")
        for n, s in speeds.items(): f.write(f"{n} {s:.2f}\n")

def convert_all(names):
    """Retarget each onto the explorer (Art/retarget_clip.py) into Content/Animations/<name>.glb."""
    import runpy
    R = runpy.run_path(os.path.join(ART, "retarget_clip.py"), run_name="retarget_clip")
    out = os.path.normpath(os.path.join(ART, "..", "Content", "Animations"))
    for name in names:
        src = os.path.join(ART, "mocap", "mesh2motion", CLIPS[name] + ".glb")
        log("converting", CLIPS[name], "->", name)
        R["convert"](src, name, out)

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if args and args[0] == "clips":
        convert_all(args[1:] or list(CLIPS))
    if args and args[0] == "cmu":
        convert_cmu(args[1:] or list(CMU_CLIPS))
    if args and args[0] == "measure":
        for nm in (args[1:] or ["Neutral_FW", "Neutral_FR", "Neutral_BW", "Neutral_BR", "Neutral_SW", "Neutral_SR"]):
            measure(nm)
