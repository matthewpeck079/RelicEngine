import bpy
from mathutils import Vector
dg = bpy.context.evaluated_depsgraph_get()
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
print("[dbg] rig", tuple(round(x, 3) for x in rig.location), tuple(round(x, 3) for x in rig.rotation_euler), tuple(round(x, 3) for x in rig.scale))
hb = rig.data.bones["DEF-head"]
print("[dbg] head bone head", tuple(round(x, 3) for x in rig.matrix_world @ hb.head_local), "tail", tuple(round(x, 3) for x in rig.matrix_world @ hb.tail_local))
for o in bpy.data.objects:
    if o.type != "MESH": continue
    e = o.evaluated_get(dg)
    pts = [e.matrix_world @ v.co for v in e.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    print("[dbg]", o.name, "parent", o.parent.name if o.parent else None, "bbox", tuple(round(x, 3) for x in lo), tuple(round(x, 3) for x in hi))
