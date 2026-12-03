# Summarise the Quaternius UAL glb: meshes, armature, actions. Run: blender -b --factory-startup --python inspect_ual.py -- <glb>
import bpy, sys
path = sys.argv[sys.argv.index("--") + 1]
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
bpy.ops.import_scene.gltf(filepath=path)
for o in bpy.data.objects:
    if o.type == "MESH":
        d = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
        dims = [round(x, 3) for x in o.dimensions]
        print("MESH", o.name, "verts", len(o.data.vertices), "tris~", sum(len(p.vertices) - 2 for p in o.data.polygons),
              "dims", dims, "groups", len(o.vertex_groups), "mats", [m.name for m in o.data.materials if m])
    elif o.type == "ARMATURE":
        print("ARMATURE", o.name, "bones", len(o.data.bones))
        print("BONES", " ".join(b.name for b in o.data.bones))
acts = sorted(bpy.data.actions, key=lambda a: a.name)
print("ACTIONS", len(acts))
print(" | ".join(f"{a.name}:{int(a.frame_range[0])}-{int(a.frame_range[1])}" for a in acts))
print("FPS", bpy.context.scene.render.fps)
