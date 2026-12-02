# The enemy crew on a full skeleton: Quaternius' mannequin (CC0, Universal Animation Library) with its own clips,
# plus Mesh2Motion's rifle and climbing clips copied onto it. Run with:
#   blender --background --factory-startup --python build_crew_full.py
# Writes ../Content/Models/crew_full.glb, drawn by Game/FullBody.cs for every Enemy (GameSettings.FullSkeleton).
#
# The mannequin already stands on the clips' own skeleton, so Quaternius' clips need nothing. Mesh2Motion's skeleton
# is the same layout under other names; each of its bones' turns from rest is copied onto the matching bone
# (first turned the least way onto the source's rest direction), the hips also take its place, and a loop's drift
# comes out. The recipe: the user-approved full-skeleton animation recipe (build_explorer_full.py).
import bpy, glob, os, sys, traceback
from mathutils import Vector, Quaternion, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.normpath(os.path.join(ART, "..", "Content", "Models"))
SRC = glob.glob(os.path.join(ART, "mocap", "quaternius", "**", "AnimationLibrary_Godot_Standard.glb"), recursive=True)[0]
M2M = os.path.join(ART, "mocap", "mesh2motion")
KEEP = {"Jump_Loop": "jump", "Swim_Fwd_Loop": "swim"}                    # Quaternius action: game name
COPY = {"rifle-idle": "rifle_idle", "rifle-walk": "rifle_walk", "rifle-run": "rifle_run", "climb-wall": "climb"}
NAMES = {"pelvis": "DEF-hips", "spine_01": "DEF-spine.001", "spine_02": "DEF-spine.002", "spine_03": "DEF-spine.003",
         "neck_01": "DEF-neck", "head": "DEF-head"}
for s, S in (("l", "L"), ("r", "R")):
    NAMES.update({f"clavicle_{s}": f"DEF-shoulder.{S}", f"upperarm_{s}": f"DEF-upper_arm.{S}",
                  f"lowerarm_{s}": f"DEF-forearm.{S}", f"hand_{s}": f"DEF-hand.{S}", f"thigh_{s}": f"DEF-thigh.{S}",
                  f"calf_{s}": f"DEF-shin.{S}", f"foot_{s}": f"DEF-foot.{S}", f"ball_{s}": f"DEF-toe.{S}"})
    for f in ("index", "middle", "ring", "pinky"):
        for n in (1, 2, 3): NAMES[f"{f}_0{n}_{s}"] = f"DEF-f_{f}.0{n}.{S}"
    for n in (1, 2, 3): NAMES[f"thumb_0{n}_{s}"] = f"DEF-thumb.0{n}.{S}"
AS_TURN = {n for n in NAMES.values() if "foot" in n or "toe" in n}   # feet copy the turn only (see build_explorer_full.py)

def log(*a): print("[crew]", *a); sys.stdout.flush()

def imported(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    return [o for o in bpy.data.objects if o not in before]

def world_rot(arm, m): return (arm.matrix_world @ m).to_quaternion()

def copy_clip(rig, path, game):
    objs = imported(path)
    src = next(o for o in objs if o.type == 'ARMATURE')
    act = src.animation_data.action
    f0, f1 = (int(round(x)) for x in act.frame_range)
    pairs = [(s, t) for s, t in NAMES.items() if s in src.pose.bones and t in rig.pose.bones]
    order = sorted(pairs, key=lambda p: len(rig.pose.bones[p[1]].parent_recursive))
    rest_turn = {}
    for s, t in pairs:
        sb, tb = src.data.bones[s], rig.data.bones[t]
        rs, rt = world_rot(src, sb.matrix_local), world_rot(rig, tb.matrix_local)
        ds, dt = rs @ Vector((0, 1, 0)), rt @ Vector((0, 1, 0))
        turn = Quaternion() if t in AS_TURN else dt.rotation_difference(ds)
        rest_turn[t] = (rs.inverted(), turn @ rt)
    rig.animation_data_create()
    new = bpy.data.actions.new(game)
    rig.animation_data.action = new
    # A loop's drift (the hips' travel from first frame to last) comes out, or it would jump back at every loop.
    sc = bpy.context.scene
    src_hips = lambda f: (sc.frame_set(f), src.matrix_world @ src.pose.bones["pelvis"].head)[1]
    drift = src_hips(f1) - src_hips(f0)
    n = max(1, f1 - f0)
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        for pb in rig.pose.bones:
            pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
        bpy.context.view_layer.update()
        for s, t in order:
            spb, tpb = src.pose.bones[s], rig.pose.bones[t]
            inv_rest, aimed = rest_turn[t]
            rot = world_rot(src, spb.matrix) @ inv_rest @ aimed
            head = (src.matrix_world @ spb.head - drift * ((f - f0) / n)) if t == "DEF-hips" else (rig.matrix_world @ tpb.head)
            tpb.matrix = rig.matrix_world.inverted() @ Matrix.LocRotScale(head, rot, None)
            bpy.context.view_layer.update()
            tpb.keyframe_insert("rotation_quaternion", frame=f - f0)
            if t == "DEF-hips": tpb.keyframe_insert("location", frame=f - f0)
    rig.animation_data.action = None
    for o in objs: bpy.data.objects.remove(o)
    bpy.data.actions.remove(act)
    return new, n + 1

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = imported(SRC)
    rig = next(o for o in objs if o.type == 'ARMATURE')
    body = next(o for o in objs if o.type == 'MESH' and o.parent == rig)
    for o in objs:
        if o not in (rig, body): bpy.data.objects.remove(o)
    # The game tints the body in each crew member's outfit colour: a white body takes it as is (Quaternius' orange
    # turned a green outfit brown); the purple joints go dark grey.
    for slot in body.material_slots:
        bsdf = next((n for n in slot.material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None) if slot.material else None
        if bsdf: bsdf.inputs['Base Color'].default_value = (1, 1, 1, 1) if slot.material.name == "M_Main" else (0.12, 0.12, 0.12, 1)
    if rig.animation_data:   # the importer stacks every clip on the rig: only ours go out
        for t in list(rig.animation_data.nla_tracks): rig.animation_data.nla_tracks.remove(t)
        rig.animation_data.action = None
    keep = []
    for a in list(bpy.data.actions):
        if a.name in KEEP: a.name = KEEP[a.name]; keep.append((a, int(round(a.frame_range[1] - a.frame_range[0])) + 1))
        else: bpy.data.actions.remove(a)
    for src, game in COPY.items():
        keep.append(copy_clip(rig, os.path.join(M2M, src + ".glb"), game))
    rig.animation_data_create()
    for a, n in keep:
        a.use_fake_user = True
        tr = rig.animation_data.nla_tracks.new(); tr.name = a.name
        tr.strips.new(a.name, int(a.frame_range[0]), a)
    rig.animation_data.action = None
    log("clips", " ".join(f"{a.name}({n})" for a, n in keep), "bones", len(rig.data.bones))
    out = os.path.join(MODELS, "crew_full.glb")
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_skins=True)
    log("wrote", out, os.path.getsize(out) // 1024, "KB")

if __name__ == "__main__":   # build_explorer_full.py borrows copy_clip for the explorer's rifle hold
    try:
        main()
    except Exception:
        traceback.print_exc(); sys.exit(1)
