# The AKM in the explorer's hands, in Blender, placed exactly as the game places it: REL is the gun's Frame in a
# DEF-hand bone's space (studs), measured in play. Run inside explorer\neck\explorer_rifle.blend (has rifle_hold).
# Shares gripkit's helpers; only the gun, its scale and the clip differ.
import bpy
from mathutils import Matrix, Vector
import gripkit as gk

GUN_SCALE = 0.855          # the AK is scaled to real size in the game (ScaledToReal)
AK_BLEND = r"C:\Users\mpeck\AppData\Local\Temp\claude\dcc1b22c4072dd91\c11d0ba2-4f76-40a9-ba3c-4919611b01bb\scratchpad\ak2\out\akm.blend"
GUN_PARTS = ["AK_Steel", "AK_Wood", "AK_Grip", "Magazine", "Slide"]
S = 2.7277                 # studs per metre on this body (5.07 studs tall)
A = gk.A

def setup(action="rifle_hold", frame=0):
    rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    body = [o for o in bpy.data.objects if o.type == "MESH"]
    ad = rig.animation_data or rig.animation_data_create()
    a = bpy.data.actions[action]
    ad.action = a
    if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    bpy.context.scene.frame_set(frame)
    basis = {pb.name: pb.matrix_basis.copy() for pb in rig.pose.bones}
    ad.action = None
    for pb in rig.pose.bones: pb.matrix_basis = basis[pb.name]
    bpy.context.view_layer.update()
    with bpy.data.libraries.load(AK_BLEND) as (src, dst):
        dst.objects = [n for n in src.objects if n in GUN_PARTS]
    gun = []
    for o in dst.objects:
        bpy.context.scene.collection.objects.link(o)
        o["model_mw"] = [list(r) for r in o.matrix_world]
        gun.append(o)
    return rig, body, gun

def hand_world(rig, side):
    return rig.matrix_world @ rig.pose.bones["DEF-hand." + side].matrix

def frame_world(rig, side, rel12):
    """the gun's Frame -> world (metres, unscaled axes)"""
    return hand_world(rig, side) @ gk.rel_matrix(rel12, S)

def place(rig, side, gun, rel12):
    M = frame_world(rig, side, rel12) @ Matrix.Diagonal((GUN_SCALE / S,) * 3 + (1,)) @ A
    for o in gun: o.matrix_world = M @ Matrix(o["model_mw"])
    bpy.context.view_layer.update()

def to_frame(rig, side, rel12, p):
    return S * (frame_world(rig, side, rel12).inverted() @ p)

def gun_frame_bvh(gun):
    """the gun's mesh in Frame coords (studs), independent of where it is placed"""
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    for o in gun:
        me = o.evaluated_get(dg).to_mesh()
        M = Matrix(o["model_mw"])
        base = len(verts)
        verts += [GUN_SCALE * (A @ (M @ v.co)) for v in me.vertices]
        polys += [[base + i for i in p.vertices] for p in me.polygons]
        o.evaluated_get(dg).to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys)
