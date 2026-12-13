"""The street's trees and the desert's boulders, from Poly Haven's CC0 scans (Art/downloads/polyhaven, credited there and
in CREDITS.md), cut down to a game's budget:

  street_tree.glb       jacaranda_tree: 3.9 M triangles -> about 45 k. The trunk and branches decimated, one leaf in
                        eight kept (each made bigger, so the crown stays as full) and each leaf cut to a few triangles.
                        Scaled to a 7.5 m street tree, its crown pulled in to 70 % so it stays over the pavement.
  street_boulder_a.glb  namaqualand_boulder_02, decimated to about 4 k triangles.
  street_boulder_b.glb  namaqualand_boulder_04, the same.

The levels place them (port_prologue_edits.py: trees in the street's pits; port_roblox_level.py KIT_MODELS: the Roblox
boulders), fitted to the size each placement gives. Run: blender -b --python Art/build_street_nature.py
"""
import bpy, bmesh, os, random
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'downloads', 'polyhaven')
OUT = os.path.normpath(os.path.join(HERE, '..', 'Content', 'Models'))


def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, name, name + '_1k.gltf'))
    obs = [o for o in bpy.data.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return o


def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)


def decimate(o, ratio):
    m = o.modifiers.new('dec', 'DECIMATE'); m.ratio = ratio
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=m.name)


def export(o, name):
    # The scans' vertex colours are data (the game would multiply them in and darken the bark to black), and their
    # leaves are real geometry, so no alpha: ModelShading throws away pixels under 0.45 alpha.
    for a in list(o.data.color_attributes): o.data.color_attributes.remove(a)
    for m in o.data.materials:
        for node in m.node_tree.nodes if m.use_nodes else ():
            if node.type == 'BSDF_PRINCIPLED':
                for link in list(node.inputs['Alpha'].links): m.node_tree.links.remove(link)
                node.inputs['Alpha'].default_value = 1.0
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
    path = os.path.join(OUT, name + '.glb')
    bpy.ops.export_scene.gltf(filepath=path, use_selection=True, export_format='GLB', export_image_format='JPEG',
                              export_jpeg_quality=85, export_normals=True, export_apply=True)
    print(f'[nature] {name}: {tris(o)} triangles, size {tuple(round(d, 2) for d in o.dimensions)}', flush=True)


def fill_leaf_background(m):
    """The leaf picture is leaves on black. Cut down to a few triangles, each leaf covers some of that black, and the
    mipmaps blend it in, so the crowns drew near-black. Grow the leaves' colour out over the black instead."""
    import numpy as np
    node = next(n for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image and 'diff' in n.image.name)
    img = node.image
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    rgb = px[:, :, :3]
    keep = rgb.max(axis=2) > 0.06
    mean = rgb[keep].mean(axis=0)
    # The black between leaves becomes the leaves' own average green, a touch darker (what shows between leaves).
    # (Growing each leaf's colour outward was tried: it smeared the yellow and brown tips into patches.)
    out = np.where(keep[:, :, None], rgb, mean * 0.88)
    px[:, :, :3] = out
    img.pixels[:] = px.ravel()
    path = os.path.join(os.environ.get('TEMP', HERE), 'street_tree_leaves_filled.png')
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    node.image = bpy.data.images.load(path)  # (the exporter wrote the imported original, whatever the pixels said)


def tree():
    o = load('jacaranda_tree')
    print(f'[nature] jacaranda_tree: {tris(o)} triangles', flush=True)
    names = [m.name for m in o.data.materials]
    leaf_i = next(i for i, n in enumerate(names) if 'leaves' in n)
    # Split the leaves off: thin them out and simplify them on their own, so the wood's decimation can't eat them.
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT')
    o.active_material_index = leaf_i; bpy.ops.object.material_slot_select(); bpy.ops.mesh.separate(type='SELECTED')
    bpy.ops.object.mode_set(mode='OBJECT')
    leaves = next(x for x in bpy.data.objects if x.type == 'MESH' and x is not o)
    bm = bmesh.new(); bm.from_mesh(leaves.data)
    rng, seen, drop = random.Random(7), set(), []
    for f in bm.faces:
        if f.index in seen: continue
        isl, stack = [], [f]; seen.add(f.index)
        while stack:
            g = stack.pop(); isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen: seen.add(h.index); stack.append(h)
        if rng.random() < 11 / 12: drop.extend(isl); continue
        vs = list({v for g in isl for v in g.verts})
        c = sum((v.co for v in vs), Vector()) / len(vs)
        for v in vs: v.co = c + (v.co - c) * 2.3     # a bigger leaf in the gap
    bmesh.ops.delete(bm, geom=list(set(drop)), context='FACES')
    bm.to_mesh(leaves.data); bm.free()
    decimate(leaves, 0.15)
    # The trunk on its own, kept rounder than the twigs (one decimation for both shrank the trunk to a stick).
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT')
    o.active_material_index = next(i for i, m in enumerate(o.data.materials) if 'trunk' in m.name)
    bpy.ops.object.material_slot_select(); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    trunk = next(x for x in bpy.data.objects if x.type == 'MESH' and x not in (o, leaves))
    decimate(trunk, 0.04)
    decimate(o, 0.008)                      # the branches
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); leaves.select_set(True); trunk.select_set(True)
    bpy.context.view_layer.objects.active = o; bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    for m in o.data.materials:              # ModelLibrary treats a material named leaves as foliage (lit through, sways)
        if 'leaves' in m.name:
            m.name = 'leaves'
            fill_leaf_background(m)
    # 7.5 m tall, the crown pulled in to 70 % across, standing on the origin.
    s = 7.5 / o.dimensions.z
    o.scale = (s * 0.7, s * 0.7, s)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    lo = min((o.matrix_world @ v.co).z for v in o.data.vertices)
    for v in o.data.vertices: v.co.z -= lo
    export(o, 'street_tree')


def boulder(src, name):
    o = load(src)
    decimate(o, 4000 / max(tris(o), 1))
    lo = min(v.co.z for v in o.data.vertices)
    for v in o.data.vertices: v.co.z -= lo
    export(o, name)


tree()
boulder('namaqualand_boulder_02', 'street_boulder_a')
boulder('namaqualand_boulder_04', 'street_boulder_b')
print('[nature] DONE', flush=True)
