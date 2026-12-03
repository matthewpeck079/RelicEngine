# Finger bends (degrees between a bone's Y and its parent's Y) in the pistol clips: the UAL source on its own
# skeleton vs the explorer rig playing the same action. Run: blender -b explorer_new.blend --python fingers_src.py -- <UAL glb>
import bpy, sys
UAL = sys.argv[sys.argv.index("--") + 1]
ex = next(o for o in bpy.data.objects if o.type == "ARMATURE")
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=UAL)
src = next(o for o in set(bpy.data.objects) - before if o.type == "ARMATURE")
sc = bpy.context.scene
FING = ["thumb", "f_index", "f_middle", "f_ring", "f_pinky"]
def find(rig, f, i):
    for n in (f"DEF-{f}.0{i}.R", f"{f}.0{i}.R", f"{f}_0{i}_r"):
        if n in rig.pose.bones: return rig.pose.bones[n]
    return None
def bends(rig):
    W = rig.matrix_world.to_3x3()
    out = {}
    for f in FING:
        row = []
        for i in (1, 2, 3):
            b = find(rig, f, i)
            if b is None: row.append(None); continue
            y = (W @ (b.tail - b.head)).normalized()
            p = b.parent
            py = (W @ (p.tail - p.head)).normalized()
            row.append(round(py.angle(y) * 57.2958))
        out[f] = row
    return out
print("[fing] src bones sample", [b.name for b in src.pose.bones if "index" in b.name.lower()][:6])
for act in ("Pistol_Idle_Loop", "Pistol_Aim_Neutral"):
    a = bpy.data.actions[act]
    for rig in (src, ex):
        ad = rig.animation_data or rig.animation_data_create()
        ad.action = a
        if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
    for f in (f0, (f0 + f1) // 2):
        sc.frame_set(f)
        print("[fing]", act, f, "SRC", bends(src))
        print("[fing]", act, f, "EXP", bends(ex))
