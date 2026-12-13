# Real furniture for the flat you start in (Art/build_city.py's city_block_flat): Poly Haven models (CC0,
# polyhaven.com), downloaded as glTF with 1K textures, each turned into one game model:
#   Content/Models/furn_<name>.glb   joined, standing on z = 0, centred on its footprint, its front facing -y (Blender)
#   Content/Models/furniture.json    each model's size [x, y up, z] in metres, which the level needs (decor fits a model to it)
#
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art/build_furniture.py -- <download folder>
#
# The download folder holds one folder per Poly Haven id (its .gltf, .bin and textures), as api.polyhaven.com/files/<id> lists them.
import bpy, json, math, os, sys, traceback

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Content', 'Models')
# Poly Haven id -> our name. Picked for a middle-class Tehran flat: a classical sofa set, the wedding mirror and
# candlesticks on a console, a china cabinet, a chandelier, an old CRT on a low cabinet, a dining table, a carved bedroom set.
MODELS = {
    'Sofa_01': 'sofa', 'ArmChair_01': 'armchair', 'ClassicConsole_01': 'console', 'ornate_mirror_01': 'mirror',
    'brass_candleholders': 'candlesticks', 'vintage_cabinet_01': 'china_cabinet', 'Chandelier_01': 'chandelier',
    'side_table_tall_01': 'side_table', 'gothic_coffee_table': 'coffee_table', 'Television_01': 'tv',
    'modern_wooden_cabinet': 'tv_cabinet', 'throw_pillows_01': 'pillows', 'potted_plant_02': 'plant',
    'fancy_picture_frame_01': 'picture', 'wall_clock': 'clock', 'round_wooden_table_01': 'dining_table',
    'dining_chair_02': 'dining_chair', 'GothicBed_01': 'bed', 'ClassicNightstand_01': 'nightstand',
    'GothicCommode_01': 'commode', 'GothicCabinet_01': 'wardrobe', 'painted_wooden_shelves': 'shelves',
    'ceramic_vase_01': 'vase',
    # The small things that make it lived in: tea things, the kitchen's pots, books, photos, a fan, a packed suitcase.
    'tea_set_01': 'tea_set', 'brass_pot_01': 'brass_pot', 'pot_enamel_01': 'enamel_pot', 'jug_01': 'jug',
    'wooden_bowl_01': 'bowl', 'food_pomegranate_01': 'pomegranate', 'wooden_cutting_board': 'cutting_board',
    'book_encyclopedia_set_01': 'books', 'portable_cassette_player': 'cassette', 'ceiling_fan': 'ceiling_fan',
    'standing_picture_frame_01': 'photo', 'hanging_picture_frame_02': 'picture2', 'wicker_basket_02': 'basket',
    'vintage_suitcase': 'suitcase',
}


MAX_FACES = 25000
SCALE = 1.1                      # every piece a tenth over real size, to go with the big flat's taller rooms
# Pieces whose model is off for Rook (1.84 m), as their size (Relic x, y up, z; None keeps the scaled one): Sofa_01 is
# a loveseat he can't lie on, so it's drawn out to a 3-seater whose arms take him heel to head; the round table is
# bar height, so it comes down to a dining table's 0.78 m.
RESIZE = {'sofa': (2.45, None, None), 'dining_table': (1.2, 0.78, 1.2)}


def log(*a): print('[relic]', *a, flush=True)


def convert(src, pid, name):
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    gltf = next(f for f in os.listdir(src) if f.endswith('.gltf'))
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, gltf))
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for o in bpy.data.objects:
        if o.type != 'MESH': o.select_set(False)
    # Bake every transform into the meshes, then join them into one.
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes: o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(meshes) > 1: bpy.ops.object.join()
    ob = bpy.context.active_object
    for o in list(bpy.data.objects):
        if o is not ob: bpy.data.objects.remove(o, do_unlink=True)
    # raylib meshes index with 16 bits (65k vertices): thin the heavy ones (the plant, the china cabinet, the candlesticks).
    if len(ob.data.polygons) > MAX_FACES:
        mod = ob.modifiers.new('thin', 'DECIMATE'); mod.ratio = MAX_FACES / len(ob.data.polygons)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    me = ob.data
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    cx, cy, z0 = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs)
    me.transform(__import__('mathutils').Matrix.Translation((-cx, -cy, -z0)))
    ob.name = 'furn_' + name
    path = os.path.join(OUT, ob.name + '.glb')
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_apply=True, export_yup=True,
                              export_image_format='JPEG')
    # Relic x, y up, z; scaled up (the level fits each model to its size): at real size he looked too big next to it.
    size = [round((max(v) - min(v)) * SCALE, 3) for v in (xs, zs, ys)]
    size = [s if r is None else r for s, r in zip(size, RESIZE.get(name, (None,) * 3))]
    log(f'{pid} -> {ob.name}.glb  {len(me.polygons)} faces, size {size}, {os.path.getsize(path) // 1024} KB')
    return size


try:
    src = sys.argv[sys.argv.index('--') + 1]
    sizes = {}
    for pid, name in MODELS.items():
        sizes['furn_' + name] = convert(os.path.join(src, pid), pid, name)
    with open(os.path.join(OUT, 'furniture.json'), 'w') as f:
        json.dump(sizes, f, indent=1)
    log('DONE')
except Exception:
    traceback.print_exc()
    log('FAILED')
    sys.exit(1)
