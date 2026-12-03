# Mocap catalogue: every real clip we have, so new moves come from real motion (the animation recipe), not hand keys.
#   blender --background --factory-startup --python anim_catalog.py -- list
#       -> Art/mocap/catalog.json + Art/mocap/CATALOG.md: per clip its source file, seconds, loop, ground speed
#          (hips travel, or an in-place clip's planted-toe slide) and anim_lint's scores.
#   blender --background --factory-startup --python anim_catalog.py -- sheet <file> <action> <out.png> [tiles] [side|front|back]
#       -> one side-on strip of the clip on its own skeleton, tiles evenly through it, a ground line at 0.
import bpy, glob, importlib.util, json, math, os, sys
from mathutils import Vector

ART = os.path.dirname(os.path.abspath(__file__))
MOCAP = os.path.join(ART, "mocap")
spec = importlib.util.spec_from_file_location("anim_lint", os.path.join(ART, "anim_lint.py"))
L = importlib.util.module_from_spec(spec); spec.loader.exec_module(L)

def log(*a): print("[catalog]", *a); sys.stdout.flush()

def sources():
    out = glob.glob(os.path.join(MOCAP, "quaternius", "**", "AnimationLibrary_Godot_Standard.glb"), recursive=True)
    out += glob.glob(os.path.join(MOCAP, "quaternius", "**", "Unreal-Godot", "UAL2_Standard.glb"), recursive=True)
    out += sorted(f for f in glob.glob(os.path.join(MOCAP, "mesh2motion", "*.glb"))
                  if os.path.basename(f) not in ("rest-pose.glb", "skeleton.glb"))
    return out

def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    arm.animation_data_create()
    for t in list(arm.animation_data.nla_tracks): arm.animation_data.nla_tracks.remove(t)
    return arm

def listing():
    rows = []
    for path in sources():
        arm = load(path)
        rel = os.path.relpath(path, ART).replace("\\", "/")
        for act in list(bpy.data.actions):
            try:
                r = L.lint(arm, act, "loop" in act.name.lower(), say=False)
            except Exception as e:   # a clip on bones lint can't find (no feet): still list it
                log("skip lint", act.name, e); r = {}
            rows.append(dict(source=rel, clip=act.name, seconds=round(r.get("seconds", 0), 2), frames=r.get("frames", 0),
                             loop="loop" in act.name.lower(), speed=round(r.get("speed", 0), 2), travels=bool(r.get("travels")),
                             slide_cm=round(r.get("slide", 0) * 100, 1), below_cm=round(r.get("pen", 0) * 100, 1),
                             joint_over=round(r.get("joint", 0)), joint_at=r.get("joint_at", ""), jerk=round(r.get("jerk", 0))))
        log(rel, len(bpy.data.actions), "clips")
    with open(os.path.join(MOCAP, "catalog.json"), "w") as f: json.dump(rows, f, indent=1)
    md = ["# Mocap catalogue (made by Art/anim_catalog.py)", "",
          "speed: m/s on the ground (hips travel, or the planted toe's slide for in-place clips). Lint: foot slide and "
          "below-ground in cm, joint degrees past a human range, jerk m/s^3 (hips and hands).", "",
          "| source | clip | s | loop | speed | slide | below | joint | jerk |", "|---|---|---|---|---|---|---|---|---|"]
    for r in rows:
        md.append(f"| {os.path.basename(r['source'])} | {r['clip']} | {r['seconds']} | {'yes' if r['loop'] else ''} | {r['speed']} | "
                  f"{r['slide_cm']} | {r['below_cm']} | {('+%d %s' % (r['joint_over'], r['joint_at'].split(' ')[0])) if r['joint_over'] > 0 else ''} | {r['jerk']} |")
    with open(os.path.join(MOCAP, "CATALOG.md"), "w", encoding="utf-8") as f: f.write("\n".join(md) + "\n")
    log("wrote", len(rows), "clips to Art/mocap/catalog.json and CATALOG.md")

def sheet(path, name, out, tiles=8, view="side"):
    import numpy as np
    arm = load(path)
    act = bpy.data.actions.get(name)
    if act is None: raise SystemExit(f"no clip {name} in {path}: " + ", ".join(a.name for a in bpy.data.actions))
    arm.animation_data.action = act
    if getattr(act, "slots", None) and arm.animation_data.action_slot is None: arm.animation_data.action_slot = act.slots[0]
    sc = bpy.context.scene
    f0, f1 = (int(round(x)) for x in act.frame_range)
    fps = sc.render.fps / sc.render.fps_base
    # A clip file without a skinned body (Mesh2Motion's hold a loose icosphere): a stick on every bone instead.
    skinned = [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]
    if not skinned:
        for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o)
        for pb in arm.pose.bones:
            if pb.parent is None: continue   # the root runs from the floor to the hips
            bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.025, depth=1)
            c = bpy.context.object
            c.scale.z = pb.bone.length                                   # along the bone (its Y), centred head to tail
            c.parent = arm; c.parent_type = 'BONE'; c.parent_bone = pb.name
            c.rotation_euler = (math.pi / 2, 0, 0); c.location = (0, -pb.bone.length / 2, 0)   # bone children sit at the tail
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    ground = bpy.context.object
    mat = bpy.data.materials.new("ground"); mat.diffuse_color = (0.35, 0.35, 0.38, 1); ground.data.materials.append(mat)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.4
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.render.resolution_x = 360; sc.render.resolution_y = 480
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
    sc.world = sc.world or bpy.data.worlds.new("w"); sc.world.color = (0.03, 0.03, 0.04); sc.render.film_transparent = False
    hips = L.find(arm, "hips")
    yaw = {"side": 90, "front": 0, "back": 180}[view]
    tmp = os.path.join(os.path.dirname(out), "_tile.png")
    strip, times = [], []
    for i in range(tiles):
        f = f0 + round((f1 - f0) * i / max(1, tiles - 1))
        sc.frame_set(f)
        h = arm.matrix_world @ hips.head if hips else Vector()
        # glTF characters face -Y in Blender: side = from their left (+X), front = from -Y.
        a = math.radians(yaw)
        d = Vector((math.sin(a), -math.cos(a), 0))
        tilt = math.radians(8)   # a touch from above, so the ground shows as a band and feet through it show
        cam.location = Vector((h.x, h.y, 0.95)) + d * 6 * math.cos(tilt) + Vector((0, 0, 6 * math.sin(tilt)))
        cam.rotation_euler = (math.pi / 2 - tilt, 0, math.atan2(d.x, -d.y))   # looks along -d, at the hips
        sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(tmp)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)
        px[:, :2] = (0.1, 0.1, 0.1, 1)   # a dark seam between tiles
        strip.append(px); bpy.data.images.remove(img)
        times.append(f"{(f - f0) / fps:.2f}s")
    whole = np.concatenate(strip, axis=1)
    im = bpy.data.images.new("strip", whole.shape[1], whole.shape[0], alpha=True)
    im.pixels = whole.ravel(); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
    os.remove(tmp)
    log(f"wrote {out}: {name}, {tiles} tiles at " + ", ".join(times) + f" ({view}, frames {f0}-{f1} at {fps:g} fps)")

def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args or args[0] == "list": listing()
    elif args[0] == "sheet":
        sheet(os.path.abspath(args[1]), args[2], os.path.abspath(args[3]), int(args[4]) if len(args) > 4 else 8, args[5] if len(args) > 5 else "side")
    else: raise SystemExit("anim_catalog.py -- list | sheet <file> <action> <out.png> [tiles] [side|front|back]")

if __name__ == "__main__": main()
