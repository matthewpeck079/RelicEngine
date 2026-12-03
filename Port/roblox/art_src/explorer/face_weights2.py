# Which bones move the face where the eyes sit: skin weights of the body's vertices near each eye object (rest pose).
import bpy
from collections import defaultdict
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
print("[fw] meshes", [(o.name, len(o.vertex_groups), o.parent.name if o.parent else None, o.parent_bone) for o in meshes])
eyes = [o for o in meshes if "Face" in o.name]; print("[fw] face groups", [g.name for g in eyes[0].vertex_groups])
for e in eyes:
    c = e.matrix_world @ (sum((v.co for v in e.data.vertices), e.data.vertices[0].co * 0) / len(e.data.vertices))
    for o in meshes:
        if o in eyes or not o.vertex_groups: continue
        names = {g.index: g.name for g in o.vertex_groups}
        acc, n = defaultdict(float), 0
        for v in o.data.vertices:
            if ((o.matrix_world @ v.co) - c).length < 0.02:
                n += 1
                for g in v.groups:
                    if g.weight > 0.01: acc[names[g.group]] += g.weight
        if n:
            print("[fw]", e.name, "near", o.name, n, "verts:", {k: round(w / n, 2) for k, w in sorted(acc.items(), key=lambda x: -x[1])})

