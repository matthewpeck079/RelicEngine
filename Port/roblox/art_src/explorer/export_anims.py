# Export the explorer with his mocap clips baked in, as named glTF animations (Roblox's importer may bring them in as
# animation clips on the model). Run: blender -b explorer_new.blend --python export_anims.py -- <UAL glb> <out glb>
import bpy, sys
args = sys.argv[sys.argv.index("--") + 1:]
UAL, OUT = args[0], args[1]
KEEP = {"Idle_Loop": "idle", "Walk_Formal_Loop": "walk", "Jog_Fwd_Loop": "jog", "Sprint_Loop": "sprint",
        "Jump_Start": "jump_start", "Jump_Loop": "jump", "Jump_Land": "land", "Pistol_Idle_Loop": "pistol_idle",
        "Pistol_Aim_Neutral": "pistol_aim", "Pistol_Shoot": "pistol_shoot", "Pistol_Reload": "pistol_reload",
        "Roll": "roll", "Death01": "death"}
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=UAL)
for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
for a in list(bpy.data.actions):
    if a.name in KEEP: a.name = KEEP[a.name]; a.use_fake_user = True
    else: bpy.data.actions.remove(a)
ad = rig.animation_data or rig.animation_data_create()
# one NLA strip per action so the exporter writes each as its own animation
for a in bpy.data.actions:
    tr = ad.nla_tracks.new(); tr.name = a.name
    st = tr.strips.new(a.name, int(a.frame_range[0]), a)
ad.action = None
bpy.ops.object.select_all(action="DESELECT")
for o in bpy.data.objects:
    if o.type in ("ARMATURE", "MESH"): o.select_set(True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_animations=True,
                          export_animation_mode="NLA_TRACKS", export_force_sampling=True, export_skins=True,
                          export_apply=True, export_yup=True, export_def_bones=False)
import os
print("[anims] wrote", OUT, os.path.getsize(OUT) // 1024, "KB", "clips", len(bpy.data.actions))
