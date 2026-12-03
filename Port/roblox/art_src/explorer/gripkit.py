# The CZ 75 in the explorer's right hand, in Blender, placed exactly as the game places it (REL: the gun's Frame in
# the DEF-hand.R bone's space, studs, measured in play). Shared by fit_grip.py and the review renders.
import bpy, os
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

GUN_SCALE = 0.62           # the CZ is scaled to life size for the explorer in the game
CZ_BLEND = r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\cz\out\cz75.blend"
GUN_PARTS = ["CZ_Frame", "Grips", "Hammer", "Slide", "Magazine", "SlideStop"]
FINGERS = ["thumb", "f_index", "f_middle", "f_ring", "f_pinky"]
# model (cz75.blend) coords b -> Frame coords: b = (x, -z, y)
A = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))

def setup(ual, action="Pistol_Aim_Neutral", height=5.07):
    rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    body = [o for o in bpy.data.objects if o.type == "MESH"]
    dg = bpy.context.evaluated_depsgraph_get()
    zs = [(o.matrix_world @ v.co).z for o in body for v in o.evaluated_get(dg).data.vertices]
    S = height / (max(zs) - min(zs))
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=ual)
    for o in set(bpy.data.objects) - before: bpy.data.objects.remove(o)
    ad = rig.animation_data or rig.animation_data_create()
    a = bpy.data.actions[action]
    ad.action = a
    if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    bpy.context.scene.frame_set(int(a.frame_range[0]))
    # freeze this frame's pose and drop the action, so a render (which re-evaluates animation) keeps our edits
    basis = {pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones}
    ad.action = None
    for pb in rig.pose.bones:
        pb.matrix_basis = basis[pb.name]
    bpy.context.view_layer.update()
    with bpy.data.libraries.load(CZ_BLEND) as (src, dst):
        dst.objects = [n for n in src.objects if n in GUN_PARTS]
    gun = []
    for o in dst.objects:
        bpy.context.scene.collection.objects.link(o)
        o["model_mw"] = [list(r) for r in o.matrix_world]
        gun.append(o)
    return rig, body, gun, S

def rel_matrix(rel12, S):
    x, y, z, *r = rel12
    return Matrix(((r[0], r[1], r[2], x / S), (r[3], r[4], r[5], y / S), (r[6], r[7], r[8], z / S), (0, 0, 0, 1)))

def hand_world(rig):
    return rig.matrix_world @ rig.pose.bones["DEF-hand.R"].matrix

def gun_world(rig, rel12, S):
    """model coords -> world (metres)"""
    return hand_world(rig) @ rel_matrix(rel12, S) @ Matrix.Diagonal((GUN_SCALE / S,) * 3 + (1,)) @ A

def place(rig, gun, rel12, S):
    M = gun_world(rig, rel12, S)
    for o in gun:
        o.matrix_world = M @ Matrix(o["model_mw"])
    bpy.context.view_layer.update()

def to_frame(rig, rel12, S, p):
    """world point (metres) -> Frame coords (studs)"""
    return S * ((hand_world(rig) @ rel_matrix(rel12, S)).inverted() @ p)

def gun_bvh(gun):
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    for o in gun:
        me = o.evaluated_get(dg).to_mesh()
        base = len(verts)
        verts += [o.matrix_world @ v.co for v in me.vertices]
        polys += [[base + i for i in p.vertices] for p in me.polygons]
        o.evaluated_get(dg).to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys)

def signed(bvh, p):
    loc, n, i, d = bvh.find_nearest(p)
    if loc is None: return 9.0
    return d if (p - loc).dot(n) >= 0 else -d

def bone_seg(rig, name):
    pb = rig.pose.bones[name]
    W = rig.matrix_world
    return W @ pb.head, W @ pb.tail

def finger_radius(rig, body, name):
    """median distance of the body's vertices weighted mostly to this bone from the bone's segment"""
    dg = bpy.context.evaluated_depsgraph_get()
    a, b = bone_seg(rig, name)
    ds = []
    for o in body:
        g = o.vertex_groups.get(name)
        if not g: continue
        ev = o.evaluated_get(dg).data
        for v in o.data.vertices:
            w = next((e.weight for e in v.groups if e.group == g.index), 0)
            if w > 0.6:
                p = o.matrix_world @ ev.vertices[v.index].co
                t = max(0, min(1, (p - a).dot(b - a) / (b - a).length_squared))
                ds.append((p - (a + (b - a) * t)).length)
    ds.sort()
    return ds[len(ds) // 2] if ds else 0.008

def capsule_gap(rig, bvh, name, r, n=6):
    """smallest signed gap between the bone's capsule (radius r) and the gun, over n points along it"""
    a, b = bone_seg(rig, name)
    return min(signed(bvh, a + (b - a) * (i / (n - 1))) for i in range(n)) - r

def body_verts(rig, body, group, wmin=0.6):
    dg = bpy.context.evaluated_depsgraph_get()
    out = []
    for o in body:
        g = o.vertex_groups.get(group)
        if not g: continue
        ev = o.evaluated_get(dg).data
        for v in o.data.vertices:
            if next((e.weight for e in v.groups if e.group == g.index), 0) > wmin:
                out.append(o.matrix_world @ ev.vertices[v.index].co)
    return out
