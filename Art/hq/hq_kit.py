# Shared toolkit for the high-detail prologue models (Art/hq/build_<name>.py; the style sheet is Art/hq/STYLE.md).
# Every model script does:
#
#   import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import hq_kit as K
#   K.start()                                     # empty scene, 1 thread unless HQ_THREADS says otherwise
#   K.material('plaster', alb='Art/hq_textures/<name>/plaster.png', nrm='.../plaster_n.png', rough=0.8)
#   m = K.Mesh(); m.box(...); ob = m.build('part', bevel=0.004)     # or any bpy / bmesh / modifiers you like
#   K.bake_ao([ob, ...])                          # optional: Cycles ambient occlusion into the vertex colours
#   size = K.finish('furn_war_<name>', [ob, ...]) # join, centre on the footprint, check limits, export the .glb
#   K.preview('furn_war_<name>')                  # Cycles picture of the exported model (to see it as the game will)
#
# Run with the pip bpy: /home/claude/bvenv/bin/python Art/hq/build_<name>.py   (Blender 5.2 --background --python works too)
# Models stand on z = 0, centred on their footprint, front facing -y (Blender), metres. The engine reads each material's
# base colour image and normal map (Game/ModelLibrary.cs), and the vertex colours, which multiply the colour. Raylib
# indexes with 16 bits: each material's part of a model holds at most 65k vertices (finish() splits and checks).
import bpy, bmesh, json, math, os, random, sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Content', 'Models')
SIZES = os.path.join(HERE, 'sizes')
PREVIEWS = os.environ.get('HQ_PREVIEWS', '/mnt/project-files/relic_shop/hq')
VERT_LIMIT = 65000
CORNERS = 60000
_mats = {}


def log(*a): print('[hq]', *a, flush=True)


def start():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _mats.clear()
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    n = int(os.environ.get('HQ_THREADS', '1'))
    sc.render.threads_mode = 'FIXED'; sc.render.threads = max(1, n)


def path(p):
    return p if os.path.isabs(p) else os.path.join(ROOT, p)


def material(key, alb=None, nrm=None, rough=0.7, color=(0.8, 0.8, 0.8, 1.0), metal=0.0, cutout=False):
    """A material: an albedo image (sRGB; RGBA with cutout=True keeps the alpha: the engine cuts below 0.45), an
    optional normal map (OpenGL, +y up), or a plain colour. Returns the bpy material; Mesh faces name it by key."""
    m = bpy.data.materials.new('hq_' + key); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal
    if alb:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(path(alb), check_existing=True)
        nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
        if cutout:
            nt.links.new(t.outputs['Alpha'], b.inputs['Alpha'])
            try: m.blend_method = 'CLIP'
            except Exception: pass
    else:
        b.inputs['Base Color'].default_value = color
    if nrm:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(path(nrm), check_existing=True)
        tn.image.colorspace_settings.name = 'Non-Color'
        nm = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    m['hq_key'] = key
    _mats[key] = m
    return m


FACES = ('-y', '+y', '-x', '+x', '+z', '-z')


class Mesh:
    """A mesh built face by face with its own UVs (the shop's builder). Faces name materials by key."""
    def __init__(self):
        self.v, self.f, self.uv, self.mat, self.smooth = [], [], [], [], []

    def face(self, pts, uvs, mat, smooth=False, M=None):
        b = len(self.v)
        for p in pts:
            p = Vector(p)
            self.v.append(tuple(M @ p) if M is not None else tuple(p))
        self.f.append(tuple(range(b, b + len(pts)))); self.uv.append(list(uvs)); self.mat.append(mat); self.smooth.append(smooth)

    def box(self, x0, x1, y0, y1, z0, z1, mat, uv=('tile', 1.0), M=None, skip=()):
        """uv: ('tile', metres per repeat) world tiling; a dict face -> (u0, v0, u1, v1) (keys FACES, 'default'); or one rect."""
        C = {'-y': [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
             '+y': [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
             '-x': [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
             '+x': [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)],
             '+z': [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
             '-z': [(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)]}
        proj = {'-y': lambda p: (p[0], p[2]), '+y': lambda p: (-p[0], p[2]), '-x': lambda p: (-p[1], p[2]),
                '+x': lambda p: (p[1], p[2]), '+z': lambda p: (p[0], p[1]), '-z': lambda p: (p[0], -p[1])}
        for k in FACES:
            if k in skip: continue
            pts = C[k]
            if isinstance(uv, tuple) and uv and uv[0] == 'tile':
                s = uv[1]; uvs = [(proj[k](p)[0] / s, proj[k](p)[1] / s) for p in pts]
            else:
                r = uv.get(k, uv.get('default')) if isinstance(uv, dict) else uv
                if r is None: continue
                u0, v0, u1, v1 = r
                uvs = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
            self.face(pts, uvs, mat, False, M)

    def cyl(self, r, z0, z1, mat, seg=16, M=None, r1=None, side=(0, 0, 1, 1), top=None, bottom=None):
        r1 = r if r1 is None else r1
        u0, v0, u1, v1 = side
        ang = [2 * math.pi * i / seg for i in range(seg + 1)]
        for i in range(seg):
            a, b = ang[i], ang[i + 1]
            ua, ub = u0 + (u1 - u0) * i / seg, u0 + (u1 - u0) * (i + 1) / seg
            self.face([(r * math.cos(a), r * math.sin(a), z0), (r * math.cos(b), r * math.sin(b), z0),
                       (r1 * math.cos(b), r1 * math.sin(b), z1), (r1 * math.cos(a), r1 * math.sin(a), z1)],
                      [(ua, v0), (ub, v0), (ub, v1), (ua, v1)], mat, True, M)
        for rect, z, rr, rev in ((top, z1, r1, False), (bottom, z0, r, True)):
            if rect is None: continue
            cu, cv, hu, hv = (rect[0] + rect[2]) / 2, (rect[1] + rect[3]) / 2, (rect[2] - rect[0]) / 2, (rect[3] - rect[1]) / 2
            idx = range(seg - 1, -1, -1) if rev else range(seg)
            self.face([(rr * math.cos(ang[i]), rr * math.sin(ang[i]), z) for i in idx],
                      [(cu + hu * math.cos(ang[i]), cv + hv * math.sin(ang[i])) for i in idx], mat, False, M)

    def build(self, name, bevel=0.0, segments=2):
        keys = list(dict.fromkeys(self.mat))
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        uvl = me.uv_layers.new(name='UVMap')
        for p, uvs in zip(me.polygons, self.uv):
            for k, loop in enumerate(p.loop_indices): uvl.data[loop].uv = uvs[k]
        for k in keys: me.materials.append(_mats[k])
        me.polygons.foreach_set('material_index', [keys.index(m) for m in self.mat])
        me.polygons.foreach_set('use_smooth', self.smooth)
        me.validate(); me.update()
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        if bevel:
            bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.to_mesh(me); bm.free()
            md = ob.modifiers.new('bevel', 'BEVEL'); md.width = bevel; md.segments = segments; md.limit_method = 'ANGLE'
            md.angle_limit = math.radians(40)
        return ob


def Mt(x=0.0, y=0.0, z=0.0, rz=0.0, rx=0.0, ry=0.0):
    """A transform: rotate about x, then y, then z (degrees), then move."""
    return (Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rz), 4, 'Z') @
            Matrix.Rotation(math.radians(ry), 4, 'Y') @ Matrix.Rotation(math.radians(rx), 4, 'X'))


def apply_all(obs):
    for o in obs:
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        for md in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=md.name)


def bake_ao(obs, samples=64, distance=0.5, strength=0.85):
    """Cycles ambient occlusion of the objects (on each other: put them where they'll be) into a vertex colour layer
    'Col' (white = open). Subdivide big flat faces first if you want AO across them. strength 0..1 how dark it reads."""
    apply_all(obs)
    sc = bpy.context.scene
    sc.cycles.samples = samples
    w = bpy.context.scene.world or bpy.data.worlds.new('w'); sc.world = w
    try: w.light_settings.distance = distance
    except Exception: pass
    for o in obs:
        me = o.data
        if 'Col' not in me.color_attributes: me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        me.color_attributes.active_color = me.color_attributes['Col']
        # Cycles bakes into an image-less target only with an active image node or vertex colours: vertex colours
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        sc.render.bake.target = 'VERTEX_COLORS'
        bpy.ops.object.bake(type='AO')
        col = me.color_attributes['Col']
        for d in col.data:
            a = d.color[0]
            v = 1.0 - strength * (1.0 - a)
            d.color = (v, v, v, 1.0)
    log('baked AO on', ', '.join(o.name for o in obs))


def vert_count(ob):
    deps = bpy.context.evaluated_depsgraph_get()
    me = ob.evaluated_get(deps).to_mesh()
    uvl = me.uv_layers.active.data if me.uv_layers.active else None
    per = {}
    for p in me.polygons:
        s = per.setdefault(p.material_index, set())
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index; u = uvl[li].uv if uvl else (0, 0)
            s.add((vi, round(u[0], 5), round(u[1], 5), None if p.use_smooth else p.index))
    return {me.materials[k].name if k < len(me.materials) and me.materials[k] else k: len(v) for k, v in per.items()}


def finish(name, obs, write_size=True):
    """Apply modifiers, join, centre on the footprint (z min = 0), split any material past 60k corners into copies,
    check every primitive is under 65k vertices, export Content/Models/<name>.glb. Returns its size [x, z up, y]."""
    apply_all(obs)
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    ob = bpy.context.active_object
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    cx, cy, z0 = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs)
    me.transform(Matrix.Translation((-cx, -cy, -z0)))
    ob.matrix_world = Matrix.Identity(4)
    ob.name = name
    # split: a material whose faces pass CORNERS loops moves the rest to copies of it
    slots = [s.material for s in ob.material_slots]
    idx = [0] * len(me.polygons); me.polygons.foreach_get('material_index', idx)
    used, part_of, copies = {}, {}, {}
    for i, p in enumerate(me.polygons):
        base = slots[idx[i]]
        part = part_of.get(idx[i], 0)
        used[(idx[i], part)] = used.get((idx[i], part), 0) + p.loop_total
        if used[(idx[i], part)] > CORNERS:
            part += 1; part_of[idx[i]] = part; used[(idx[i], part)] = p.loop_total
        if part:
            key = (idx[i], part)
            if key not in copies:
                cm = base.copy(); cm.name = base.name + '_%d' % (part + 1); me.materials.append(cm)
                copies[key] = len(me.materials) - 1
            idx[i] = copies[key]
    me.polygons.foreach_set('material_index', idx); me.update()
    counts = vert_count(ob)
    for k, n in counts.items():
        if n > VERT_LIMIT: raise RuntimeError(f'{name}: {k} has {n} vertices (over {VERT_LIMIT})')
    has_col = len(me.color_attributes) > 0
    kw = dict(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', use_selection=True, export_apply=True,
              export_yup=True, export_image_format='AUTO')
    try:
        bpy.ops.export_scene.gltf(**kw, export_vertex_color='ACTIVE' if has_col else 'NONE')
    except TypeError:
        bpy.ops.export_scene.gltf(**kw, export_colors=has_col)
    size = [round(max(xs) - min(xs), 4), round(max(zs) - min(zs), 4), round(max(ys) - min(ys), 4)]
    if write_size:
        os.makedirs(SIZES, exist_ok=True)
        json.dump({name: size}, open(os.path.join(SIZES, name + '.json'), 'w'))
    log(f'{name}: {len(me.polygons)} faces, verts {counts}, size {size}, vertex colours {has_col}')
    return size


def preview(name, out=None, views=('front', 'three'), samples=48, res=(960, 720), floor=True):
    """Cycles pictures of the exported Content/Models/<name>.glb under a soft sky and a key light, on a grey floor."""
    os.makedirs(PREVIEWS, exist_ok=True)
    start()
    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT, name + '.glb'))
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    mn = Vector((1e9,) * 3); mx = Vector((-1e9,) * 3)
    for o in obs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
    ctr = (mn + mx) / 2; rad = max((mx - mn).length / 2, 0.05)
    sc = bpy.context.scene
    sc.cycles.samples = samples
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = 'AgX' if 'AgX' in [i.identifier for i in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Filmic'
    w = bpy.data.worlds.new('sky'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.55, 0.6, 0.7, 1); w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.6
    if floor:
        bpy.ops.mesh.primitive_plane_add(size=rad * 12, location=(ctr.x, ctr.y, mn.z - 0.001))
        fm = bpy.data.materials.new('floor'); fm.use_nodes = True
        fm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.35, 0.33, 0.3, 1)
        bpy.context.active_object.data.materials.append(fm)
    ld = bpy.data.lights.new('key', 'AREA'); ld.energy = 400 * rad * rad + 80; ld.size = rad * 2
    lo = bpy.data.objects.new('key', ld); sc.collection.objects.link(lo)
    lo.location = ctr + Vector((-rad * 2.5, -rad * 3, rad * 3.5)); lo.rotation_euler = (math.radians(45), 0, math.radians(-40))
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    dirs = {'front': Vector((0, -1, 0.25)), 'three': Vector((0.7, -0.9, 0.6)), 'top': Vector((0.05, -0.3, 1)),
            'back': Vector((0, 1, 0.25)), 'side': Vector((1, 0, 0.25))}
    paths = []
    for v in views:
        d = dirs[v].normalized()
        cam.location = ctr + d * rad * 3.2
        cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
        p = out or os.path.join(PREVIEWS, f'{name}_{v}.png')
        if out and len(views) > 1: p = out.replace('.png', f'_{v}.png')
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        paths.append(p)
    log('previews', paths)
    return paths
