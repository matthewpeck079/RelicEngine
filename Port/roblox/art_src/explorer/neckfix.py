# Mocap cleanup (game-animation skill, §4: "the neck too far forward: pull the neck back"), done in the clip itself:
# per frame, the neck bone turns part of the way back toward the chest's own line, and the head keeps its world turn,
# so the head sits back over the shoulders while the gaze stays where the mocap had it.
import bpy
from mathutils import Matrix

PULL = 0.5   # share of the neck's lean off the chest's line taken out

def lean(rig):
    """The neck's angle off the chest's line, in degrees (for the log)."""
    W3 = rig.matrix_world.to_3x3()
    pb = rig.pose.bones
    n = (W3 @ (pb["DEF-neck"].tail - pb["DEF-neck"].head)).normalized()
    c = (W3 @ (pb["DEF-spine.003"].tail - pb["DEF-spine.003"].head)).normalized()
    return n.angle(c) * 57.2958

def pull_neck(rig, k=PULL):
    """Call after the frame is set; changes the pose (matrix_basis) for this frame only."""
    W = rig.matrix_world
    pb = rig.pose.bones
    neck, head, chest = pb["DEF-neck"], pb["DEF-head"], pb["DEF-spine.003"]
    n = (W.to_3x3() @ (neck.tail - neck.head)).normalized()
    c = (W.to_3x3() @ (chest.tail - chest.head)).normalized()
    q = n.rotation_difference(n.lerp(c, k).normalized())
    head_rot = (W @ head.matrix).to_quaternion()
    nw = W @ neck.matrix
    neck.matrix = W.inverted() @ Matrix.LocRotScale(nw.to_translation(), q @ nw.to_quaternion(), None)
    bpy.context.view_layer.update()
    hw = W @ head.matrix
    head.matrix = W.inverted() @ Matrix.LocRotScale(hw.to_translation(), head_rot, None)
    bpy.context.view_layer.update()
