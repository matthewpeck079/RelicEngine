# Skin weights of the Explorer_Skin vertices right under the face features (Explorer_Face, all on DEF-head).
import bpy
from collections import defaultdict
from mathutils.kdtree import KDTree
skin = bpy.data.objects["Explorer_Skin"]
face = bpy.data.objects["Explorer_Face"]
fv = [face.matrix_world @ v.co for v in face.data.vertices]
kd = KDTree(len(skin.data.vertices))
for v in skin.data.vertices: kd.insert(skin.matrix_world @ v.co, v.index)
kd.balance()
names = {g.index: g.name for g in skin.vertex_groups}
acc, seen = defaultdict(float), set()
for p in fv[::3]:
    for co, i, d in kd.find_n(p, 3):
        if i in seen: continue
        seen.add(i)
        for g in skin.data.vertices[i].groups:
            if g.weight > 0.01: acc[names[g.group]] += g.weight
print("[fw] skin verts under the face:", len(seen), {k: round(w / len(seen), 2) for k, w in sorted(acc.items(), key=lambda x: -x[1])})
