# Cheap, worn furniture for the slum flat you start in (matthew: the posh Persian rug, chandelier, classical sofa set
# and china cabinet don't belong in a desert slum flat). Modelled here from boxes and tubes with generated worn textures
# (no download), each written over the Poly Haven piece it replaces under the same name, so Art/build_city.py places
# it exactly where the old one stood:
#   Content/Models/furn_<name>.glb   standing on z = 0, centred on its footprint, its front facing -y (Blender)
#   Content/Models/furniture.json    only these pieces' sizes change [x, y up, z]; every other entry is kept
#
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art/build_cheap_furniture.py
#
# Sizes are game metres (the flat's pieces are drawn a tenth over real size: Art/build_furniture.py SCALE). Rook's sofa
# keeps its exact size (2.45 x 0.876 x 0.724, the seat at 0.42 where the pillows sit), so the intro, the crash and the
# pillows don't move. The bedroom pieces keep their footprints (the tight_spaces route runs past the nightstand).
import bpy, bmesh, json, math, os, random, sys, traceback

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Content', 'Models')
TEX = 256


def log(*a): print('[relic]', *a, flush=True)


# ---- generated textures: a base colour with noise, wear and stains (deterministic per name) ----
def noise_grid(rng, n):
    g = [[rng.random() for _ in range(n + 1)] for _ in range(n + 1)]
    def at(u, v):
        x, y = u * n, v * n; i, j = int(x) % n, int(y) % n; fx, fy = x - int(x), y - int(y)
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        a = g[j][i] + (g[j][i + 1] - g[j][i]) * fx; b = g[j + 1][i] + (g[j + 1][i + 1] - g[j + 1][i]) * fx
        return a + (b - a) * fy
    return at


def texture(name, base, kind):
    """kind: fabric (weave, faded patches, stains), laminate (faint grain, chipped brown edges), plastic (grime in
    streaks), metal (scratched paint, rust spots)."""
    rng = random.Random('cheap ' + name)
    big, mid, fine = noise_grid(rng, 3), noise_grid(rng, 9), noise_grid(rng, 40)
    stains = [(rng.random(), rng.random(), 0.05 + rng.random() * 0.12) for _ in range(5)]
    px = []
    for j in range(TEX):
        v = j / TEX
        for i in range(TEX):
            u = i / TEX
            c = list(base)
            k = 1.0 + (big(u, v) - 0.5) * 0.18 + (mid(u, v) - 0.5) * 0.1
            if kind == 'fabric':
                k = 1.0 + (big(u, v) - 0.5) * 0.08                                     # (no big blotches: they read as wood grain)
                k *= 0.93 + 0.07 * ((i // 2 + j // 2) % 2) + (fine(u, v) - 0.5) * 0.12
                fade = max(0.0, big(u * 1.7, v * 1.7) - 0.62) * 1.6                   # sun-faded, rubbed patches
                c = [x + (0.62 - x) * fade * 0.5 for x in c]
            elif kind == 'laminate':
                k *= 1.0 + (mid(u * 0.3, v * 6.0) - 0.5) * 0.12                       # a printed grain
                edge = min(u, v, 1 - u, 1 - v)
                if edge < 0.035 and fine(u * 2, v * 2) > 0.6:                          # chipped edges: the chipboard shows
                    c = [0.36, 0.25, 0.15]; k = 0.9 + fine(u, v) * 0.2
            elif kind == 'plastic':
                k *= 1.0 - max(0.0, mid(u * 0.4, v * 3) - 0.55) * 0.5                  # grime run down it
            elif kind == 'metal':
                if fine(u * 3, v * 0.4) > 0.9: c = [0.55, 0.55, 0.53]                  # scratches through the paint
                if mid(u * 2, v * 2) > 0.8: c = [0.33, 0.18, 0.09]; k = 0.8 + fine(u, v) * 0.3   # rust
            for sx, sy, r in stains:
                d = math.hypot(u - sx, v - sy)
                if d < r and kind in ('fabric', 'laminate', 'plastic'): k *= 0.82 + 0.18 * (d / r) ** 2
            px += [min(1.0, x * k) for x in c] + [1.0]
    img = bpy.data.images.new('tex_' + name, TEX, TEX)
    img.pixels = px
    img.pack()
    return img


_mats = {}
def material(name, base, kind, rough=0.85, metal=0.0):
    key = name
    if key in _mats: return _mats[key]
    m = bpy.data.materials.new(name); m.use_nodes = True
    bsdf = m.node_tree.nodes['Principled BSDF']
    t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = texture(name, base, kind)
    m.node_tree.links.new(t.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = rough; bsdf.inputs['Metallic'].default_value = metal
    _mats[key] = m
    return m


def plain(name, rgb, rough=0.6, metal=0.0, emit=0.0):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    bsdf = m.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (*rgb, 1); bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    if emit: bsdf.inputs['Emission Color'].default_value = (*rgb, 1); bsdf.inputs['Emission Strength'].default_value = emit
    _mats[name] = m
    return m


# ---- shapes ----
parts = []
def cube(x0, x1, y0, y1, z0, z1, mat, sag=0.0, tilt=0.0):
    """A box; sag pulls its top's middle down (a worn cushion), tilt leans its top toward +y (a back cushion)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        x, y, z = v.co
        v.co = ((x + 0.5) * (x1 - x0) + x0, (y + 0.5) * (y1 - y0) + y0, (z + 0.5) * (z1 - z0) + z0)
        if z > 0: v.co.y += tilt
    if sag:
        bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if all(v.co.z > z1 - 1e-4 for v in e.verts)], cuts=3, use_grid_fill=True)
        cx, cy, hx, hy = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2
        for v in bm.verts:
            if v.co.z > z1 - 1e-4:
                v.co.z -= sag * max(0.0, 1 - ((v.co.x - cx) / hx) ** 2) * max(0.0, 1 - ((v.co.y - cy) / hy) ** 2)
    me = bpy.data.meshes.new('p'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('p', me); bpy.context.collection.objects.link(ob); ob.data.materials.append(mat)
    parts.append(ob)
    return ob


def tube(a, b, r, mat, seg=8, r2=None):
    (ax, ay, az), (bx, by, bz) = a, b
    d = math.dist(a, b)
    bpy.ops.mesh.primitive_cone_add(vertices=seg, radius1=r, radius2=r if r2 is None else r2, depth=d,
                                    location=((ax + bx) / 2, (ay + by) / 2, (az + bz) / 2))
    ob = bpy.context.active_object
    dx, dy, dz = bx - ax, by - ay, bz - az
    ob.rotation_euler = (0, math.acos(max(-1, min(1, dz / d))), math.atan2(dy, dx))
    ob.data.materials.append(mat); parts.append(ob)
    return ob


def finish(name, size=None):
    """Join the parts, UV them (each face its own square: laminate grain and chips follow the edges), centre on the
    footprint, export, and return the size [x, y up, z] (size forces an exact one: the model is fitted to it anyway)."""
    global parts
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(parts) > 1: bpy.ops.object.join()
    ob = bpy.context.active_object
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.reset()
    bpy.ops.object.mode_set(mode='OBJECT')
    me = ob.data
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    cx, cy, z0 = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs)
    me.transform(__import__('mathutils').Matrix.Translation((-cx, -cy, -z0)))
    ob.name = 'furn_' + name
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, ob.name + '.glb'), export_format='GLB', use_selection=True,
                              export_apply=True, export_yup=True, export_image_format='JPEG')
    got = [round(max(v) - min(v), 3) for v in (xs, zs, ys)]
    log(f'furn_{name}: {len(me.polygons)} faces, size {got}' + (f' (fitted to {size})' if size else ''))
    bpy.data.objects.remove(ob, do_unlink=True)
    parts = []
    return size or got


# ---- the pieces ----
def sofa(name, w, d, h, seat, fabric, seats=3, legs='metal'):
    """A boxy foam sofa: a frame on stubby legs, sagging seat cushions, back cushions slumped forward, square arms."""
    leg = plain('leg_' + legs, (0.12, 0.11, 0.1) if legs == 'metal' else (0.28, 0.2, 0.13), 0.5, 0.6 if legs == 'metal' else 0)
    arm, base = 0.17, 0.09
    y0, y1 = -d / 2, d / 2
    for x in (-w / 2 + 0.06, w / 2 - 0.06):
        for y in (y0 + 0.07, y1 - 0.07): cube(x - 0.025, x + 0.025, y - 0.025, y + 0.025, 0, base, leg)
    cube(-w / 2, w / 2, y0 + 0.02, y1, base, seat - 0.12, fabric)                                 # the frame
    cube(-w / 2, w / 2, y1 - 0.2, y1, seat - 0.12, h, fabric)                                     # the back board
    for x in (-w / 2, w / 2 - arm): cube(x, x + arm, y0, y1, base, seat + 0.2, fabric, sag=0.015)   # the arms
    cw = (w - 2 * arm) / seats
    for i in range(seats):                                                                        # seat cushions, worn hollow
        x = -w / 2 + arm + i * cw
        cube(x + 0.006, x + cw - 0.006, y0, y1 - 0.2, seat - 0.12, seat, fabric, sag=0.035 + 0.02 * (i == seats // 2))
        cube(x + 0.01, x + cw - 0.01, y1 - 0.34, y1 - 0.2, seat, h - 0.05, fabric, sag=0.0, tilt=0.02)   # back cushions


def plastic_chair(name, colour):
    """The white plastic garden chair every flat has: a moulded seat and slatted back, splayed legs, arms."""
    p = material('plastic_' + name, colour, 'plastic', 0.55)
    w, d, seat, h = 0.6, 0.58, 0.45, 0.86
    cube(-w / 2, w / 2, -d / 2, d / 2 - 0.04, seat - 0.035, seat, p, sag=0.02)                    # the seat
    for i in range(5):                                                                            # the back's slats
        x = -w / 2 + 0.05 + i * (w - 0.1) / 4.6
        cube(x, x + 0.07, d / 2 - 0.06, d / 2 - 0.025, seat, h - 0.08, p, tilt=0.06)
    cube(-w / 2 + 0.02, w / 2 - 0.02, d / 2 - 0.06, d / 2 - 0.02, h - 0.1, h, p, tilt=0.06)         # its top rail
    for sx in (-1, 1):
        cube(sx * w / 2 - 0.03, sx * w / 2 + 0.03, -d / 2 + 0.03, d / 2 - 0.03, seat + 0.17, seat + 0.2, p)   # arms
        tube((sx * w / 2, -d / 2 + 0.05, seat + 0.18), (sx * w / 2, -d / 2 + 0.05, seat), 0.018, p)
        for sy in (-1, 1):
            tube((sx * (w / 2 - 0.04), sy * (d / 2 - 0.08), seat - 0.03), (sx * (w / 2 + 0.01), sy * (d / 2 - 0.02), 0), 0.03, p, 6, 0.022)


def cupboard(name, w, d, h, doors=2, drawers=0, colour=(0.82, 0.78, 0.7), legs=True, ajar=False):
    """Chipboard with a laminate face: a carcass, plain doors (one hanging off true), drawers, cheap bar handles."""
    lam = material('lam_' + name, colour, 'laminate', 0.6)
    edge = plain('chipboard', (0.36, 0.26, 0.16), 0.9)
    handle = plain('handle', (0.6, 0.6, 0.58), 0.35, 0.8)
    z0 = 0.06 if legs else 0.0
    if legs:
        for x in (-w / 2 + 0.04, w / 2 - 0.04):
            for y in (-d / 2 + 0.04, d / 2 - 0.04): cube(x - 0.02, x + 0.02, y - 0.02, y + 0.02, 0, z0, handle)
    cube(-w / 2, w / 2, -d / 2 + 0.02, d / 2, z0, h, lam)                                          # the carcass
    cube(-w / 2 + 0.01, w / 2 - 0.01, -d / 2 + 0.019, -d / 2 + 0.021, z0 + 0.01, h - 0.01, edge)   # the gaps between fronts
    dz = 0.0
    for i in range(drawers):                                                                       # drawers from the bottom
        zb = z0 + 0.02 + i * 0.22
        cube(-w / 2 + 0.02, w / 2 - 0.02, -d / 2, -d / 2 + 0.02, zb, zb + 0.2, lam)
        cube(-0.08, 0.08, -d / 2 - 0.025, -d / 2, zb + 0.09, zb + 0.11, handle)
        dz = zb + 0.22 - z0
    if doors:
        dw = (w - 0.04) / doors
        for i in range(doors):
            x = -w / 2 + 0.02 + i * dw
            off = 0.03 if (ajar and i == doors - 1) else 0.0                                       # a hinge gone: it sags open
            cube(x + 0.004, x + dw - 0.004, -d / 2 - off, -d / 2 + 0.02 - off, z0 + dz + 0.02, h - 0.02 - off * 0.5, lam)
            hx = x + dw - 0.05 if i % 2 == 0 else x + 0.04
            cube(hx - 0.01, hx + 0.01, -d / 2 - 0.025 - off, -d / 2 - off, z0 + dz + (h - z0 - dz) * 0.45, z0 + dz + (h - z0 - dz) * 0.6, handle)


def metal_bed(name, w, d, h_mat):
    """A painted steel tube bed, a thin foam mattress on it, a crumpled blanket and a flat pillow."""
    steel = material('steel_bed', (0.24, 0.3, 0.32), 'metal', 0.5, 0.3)
    for x in (-w / 2 + 0.03, w / 2 - 0.03):
        for y, top in ((-d / 2 + 0.03, 0.62), (d / 2 - 0.03, 0.95)):
            tube((x, y, 0), (x, y, top), 0.022, steel)
    for y, top in ((-d / 2 + 0.03, 0.62), (d / 2 - 0.03, 0.95)):                                 # the foot and head rails
        for z in (top - 0.02, top - 0.2, 0.32): tube((-w / 2 + 0.03, y, z), (w / 2 - 0.03, y, z), 0.016, steel)
    for x in (-w / 2 + 0.03, w / 2 - 0.03): tube((x, -d / 2 + 0.03, 0.32), (x, d / 2 - 0.03, 0.32), 0.02, steel)
    mat = material('mattress', (0.7, 0.66, 0.55), 'fabric')
    blanket = material('blanket', (0.5, 0.36, 0.18), 'fabric')
    cube(-w / 2 + 0.05, w / 2 - 0.05, -d / 2 + 0.06, d / 2 - 0.06, 0.32, h_mat, mat, sag=0.03)
    cube(-w / 2 + 0.02, w / 2 - 0.02, -d / 2 + 0.03, d / 2 - 0.55, h_mat - 0.01, h_mat + 0.05, blanket, sag=-0.03)
    cube(-w / 2 + 0.15, w / 2 - 0.15, d / 2 - 0.45, d / 2 - 0.12, h_mat, h_mat + 0.09, material('pillow', (0.78, 0.76, 0.7), 'fabric'), sag=-0.03)


def bulb(name):
    """A bare bulb on its flex under a cheap plastic cone shade, hung from a round rose."""
    white = plain('rose', (0.85, 0.83, 0.78), 0.6)
    flex = plain('flex', (0.08, 0.08, 0.08), 0.6)
    shade = material('shade', (0.86, 0.82, 0.7), 'plastic', 0.5)
    cube(-0.05, 0.05, -0.05, 0.05, 0.71, 0.75, white)                                              # the ceiling rose
    tube((0, 0, 0.71), (0, 0, 0.26), 0.005, flex, 6)
    tube((0, 0, 0.28), (0, 0, 0.12), 0.18, shade, 16, 0.035)                                        # the cone shade
    tube((0, 0, 0.27), (0, 0, 0.21), 0.017, plain('holder', (0.2, 0.18, 0.16), 0.5), 8)             # the bulb holder
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.04, segments=12, ring_count=8, location=(0, 0, 0.17))
    ob = bpy.context.active_object; ob.data.materials.append(plain('bulb', (1.0, 0.9, 0.7), 0.2, 0, 4.0)); parts.append(ob)


def low_table(name, w, d, h):
    """A cheap low table: a laminate top gone at the corners, thin black steel legs, a shelf under it."""
    lam = material('lam_' + name, (0.5, 0.36, 0.24), 'laminate', 0.5)
    leg = plain('leg_metal', (0.12, 0.11, 0.1), 0.5, 0.6)
    cube(-w / 2, w / 2, -d / 2, d / 2, h - 0.03, h, lam)
    cube(-w / 2 + 0.06, w / 2 - 0.06, -d / 2 + 0.06, d / 2 - 0.06, 0.12, 0.14, lam)
    for x in (-w / 2 + 0.04, w / 2 - 0.04):
        for y in (-d / 2 + 0.04, d / 2 - 0.04): cube(x - 0.015, x + 0.015, y - 0.015, y + 0.015, 0, h - 0.03, leg)


def plain_mirror(name):
    """A plain mirror tile in a thin plastic frame, the silvering gone at one corner."""
    frame = plain('mirror_frame', (0.8, 0.77, 0.7), 0.5)
    cube(-0.24, 0.24, 0, 0.02, 0, 0.66, frame)
    cube(-0.22, 0.22, -0.003, 0.0, 0.02, 0.64, plain('mirror_glass', (0.62, 0.66, 0.66), 0.08, 0.9))
    cube(0.12, 0.22, -0.004, -0.003, 0.02, 0.12, plain('mirror_spot', (0.3, 0.3, 0.28), 0.6))


def radio(name):
    """A battered transistor radio and a plastic flower in a jar: what stands on a cheap cabinet."""
    case = material('radio', (0.3, 0.22, 0.16), 'plastic', 0.5)
    cube(-0.16, 0.16, -0.05, 0.05, 0, 0.18, case)
    cube(-0.13, 0.02, -0.052, -0.05, 0.03, 0.15, plain('grille', (0.55, 0.53, 0.5), 0.4, 0.7))
    tube((0.12, 0.0, 0.18), (0.2, 0.02, 0.5), 0.004, plain('aerial', (0.7, 0.7, 0.7), 0.3, 0.9), 6)
    tube((0.45, 0, 0), (0.45, 0, 0.16), 0.045, plain('jar', (0.75, 0.8, 0.72), 0.2), 10)
    tube((0.45, 0, 0.14), (0.47, 0, 0.36), 0.006, plain('stem', (0.2, 0.45, 0.2), 0.6), 6)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.04, segments=8, ring_count=6, location=(0.47, 0, 0.37))
    ob = bpy.context.active_object; ob.data.materials.append(plain('flower', (0.85, 0.2, 0.25), 0.6)); parts.append(ob)


def print_image(name, kind):
    """An original faded picture: 'hills' (a sun-bleached print of hills under a pale sky) or 'poster' (a cheap
    sun-faded poster: a big orange sun over stripes and a dark block of text lines)."""
    rng = random.Random('print ' + name)
    hill = noise_grid(rng, 4)
    px = []
    for j in range(TEX):
        v = j / TEX
        for i in range(TEX):
            u = i / TEX
            if kind == 'hills':
                h = 0.35 + hill(u, 0.3) * 0.25
                c = (0.55 + 0.25 * v, 0.62 + 0.2 * v, 0.66 + 0.15 * v) if v > h else (0.45 + 0.15 * v, 0.48 + 0.1 * v, 0.32)
                if math.hypot(u - 0.72, v - 0.78) < 0.07: c = (0.9, 0.85, 0.65)
            else:
                c = (0.86, 0.82, 0.72)
                if math.hypot(u - 0.5, v - 0.68) < 0.2: c = (0.86, 0.5, 0.28)
                if 0.38 < v < 0.5 and int(v * 40) % 2 == 0: c = (0.3, 0.42, 0.5)
                if v < 0.3 and 0.12 < u < 0.88 and int(v * 50) % 3 == 0: c = (0.25, 0.22, 0.2)
            fade = 0.35 + 0.1 * hill(u * 3, v * 3)                                                   # bleached by years of sun
            px += [x + (0.85 - x) * fade for x in c] + [1.0]
    img = bpy.data.images.new('print_' + name, TEX, TEX); img.pixels = px; img.pack()
    m = bpy.data.materials.new('print_' + name); m.use_nodes = True
    t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = img
    m.node_tree.links.new(t.outputs['Color'], m.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
    return m


def cheap_frame(name, w, h):
    """A thin plain pine frame with a faded print behind no glass, hung on the wall (front at -y)."""
    wood = plain('pine', (0.55, 0.42, 0.28), 0.8)
    cube(-w / 2, w / 2, 0, 0.02, 0, h, wood)
    cube(-w / 2 + 0.03, w / 2 - 0.03, -0.002, 0.0, 0.03, h - 0.03, print_image(name, 'hills'))


def poster(name, w, h):
    """A cheap paper poster stuck up with tape, a corner come away from the wall."""
    cube(-w / 2, w / 2, 0, 0.003, 0, h, print_image(name, 'poster'))
    tape = plain('tape', (0.8, 0.76, 0.6), 0.5)
    for x, z in ((-w / 2, h - 0.02), (w / 2, h - 0.02), (-w / 2, 0.02)):
        cube(x - 0.03, x + 0.03, -0.001, 0.0, z - 0.012, z + 0.012, tape)
    cube(w / 2 - 0.1, w / 2, -0.03, -0.0, 0, 0.1, print_image(name, 'poster'), tilt=0.02)          # the peeled corner


def tv_stand(name, w, d, h):
    """A cheap laminate TV stand: an open shelf for the tapes under the old TV, a cupboard either side."""
    cupboard(name, w, d, h, doors=0, colour=(0.4, 0.3, 0.22))
    lam = material('lam_' + name, (0.4, 0.3, 0.22), 'laminate', 0.6)
    cube(-w / 2 + 0.03, w / 2 - 0.03, -d / 2 - 0.004, -d / 2 + 0.02, 0.06 + 0.03, h - 0.03, plain('shelf_dark', (0.08, 0.07, 0.06), 0.9))
    for x in (-w / 2 + 0.02, w / 2 - 0.42): cube(x, x + 0.4, -d / 2 - 0.02, -d / 2, 0.08, h - 0.02, lam)


def cheap_table(name, w, d, h):
    """A plain table: a laminate top with a plastic cloth over it, square steel legs."""
    leg = plain('leg_metal', (0.12, 0.11, 0.1), 0.5, 0.6)
    cube(-w / 2, w / 2, -d / 2, d / 2, h - 0.03, h, material('lam_' + name, (0.78, 0.74, 0.66), 'laminate', 0.5))
    cloth = material('oilcloth', (0.62, 0.3, 0.26), 'plastic', 0.35)
    cube(-w / 2 - 0.04, w / 2 + 0.04, -d / 2 - 0.04, d / 2 + 0.04, h, h + 0.004, cloth)
    for sx in (-1, 1): cube(sx * (w / 2 + 0.035), sx * (w / 2 + 0.04), -d / 2 - 0.04, d / 2 + 0.04, h - 0.15, h + 0.004, cloth)
    for x in (-w / 2 + 0.04, w / 2 - 0.04):
        for y in (-d / 2 + 0.04, d / 2 - 0.04): cube(x - 0.02, x + 0.02, y - 0.02, y + 0.02, 0, h - 0.03, leg)


try:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    path = os.path.join(OUT, 'furniture.json')
    sizes = json.load(open(path))
    keep = sizes['furn_sofa'], sizes['furn_nightstand'], sizes['furn_commode'], sizes['furn_wardrobe'], sizes['furn_bed']
    w, h, d = sizes['furn_sofa']
    # Rook's sofa: a sagging foam three-seater in faded maroon cloth, exactly the old one's size.
    sofa('sofa', w, d, h, 0.42, material('sofa_fabric', (0.4, 0.2, 0.18), 'fabric')); sizes['furn_sofa'] = finish('sofa', [w, h, d])
    # One "armchair" a worn single seat in a different, greyer fabric; the other a plastic chair (mismatched).
    sofa('armchair', 0.9, 0.82, 0.86, 0.42, material('armchair_fabric', (0.34, 0.37, 0.33), 'fabric'), seats=1, legs='wood')
    sizes['furn_armchair'] = finish('armchair')
    plastic_chair('plastic_chair', (0.84, 0.82, 0.76)); sizes['furn_plastic_chair'] = finish('plastic_chair')
    plastic_chair('plastic_chair_green', (0.24, 0.44, 0.3)); sizes['furn_plastic_chair_green'] = finish('plastic_chair_green')
    # The rest of the living room: a low table where the carved one stood (the tea glasses, magazines and note stay on
    # its top), a laminate cupboard for the china cabinet, a shoe cabinet for the console, a radio for the candlesticks,
    # a plain mirror, and a bare bulb under a plastic shade for the chandelier.
    low_table('coffee_table', 1.45, 1.45, 0.46); sizes['furn_coffee_table'] = finish('coffee_table')
    cupboard('china_cabinet', 1.3, 0.48, 1.9, doors=2, drawers=1, ajar=True); sizes['furn_china_cabinet'] = finish('china_cabinet')
    cupboard('console', 1.1, 0.36, 0.82, doors=2, colour=(0.62, 0.5, 0.38)); sizes['furn_console'] = finish('console')
    radio('candlesticks'); sizes['furn_candlesticks'] = finish('candlesticks')
    plain_mirror('mirror'); sizes['furn_mirror'] = finish('mirror')
    bulb('chandelier'); sizes['furn_chandelier'] = finish('chandelier')
    # The bedroom: same footprints as the carved set it replaces.
    bw, bh, bd = sizes['furn_bed']; metal_bed('bed', bw, bd, 0.5); sizes['furn_bed'] = finish('bed', [bw, 0.95, bd])
    nw, nh, nd = sizes['furn_nightstand']; cupboard('nightstand', nw, nd, 0.6, doors=1, drawers=1, colour=(0.62, 0.5, 0.38))
    sizes['furn_nightstand'] = finish('nightstand', [nw, 0.6, nd])
    cw, ch, cd = sizes['furn_commode']; cupboard('commode', cw, cd, 0.9, doors=0, drawers=4); sizes['furn_commode'] = finish('commode', [cw, 0.9, cd])
    ww, wh, wd = sizes['furn_wardrobe']; cupboard('wardrobe', ww, wd, 2.1, doors=2, colour=(0.62, 0.5, 0.38), ajar=True)
    sizes['furn_wardrobe'] = finish('wardrobe', [ww, 2.1, wd])
    # The last of the posh pieces: plain frames and a taped poster for the gilt ones, a laminate TV stand under the old
    # TV, a plain table with an oilcloth for the round wooden one (same height: the bowl and fruit stay on it).
    cheap_frame('picture', 0.6, 0.46); sizes['furn_picture'] = finish('picture')
    poster('picture2', 0.62, 0.86); sizes['furn_picture2'] = finish('picture2')
    tv_stand('tv_cabinet', 2.0, 0.45, 0.6); sizes['furn_tv_cabinet'] = finish('tv_cabinet')   # (2 m: the photo and the cassette player stand at its ends)
    cheap_table('dining_table', 1.0, 0.9, 0.78); sizes['furn_dining_table'] = finish('dining_table')
    assert sizes['furn_sofa'] == keep[0], 'the sofa must keep its exact size'
    with open(path, 'w') as f: json.dump(sizes, f, indent=1)
    log('DONE')
except Exception:
    traceback.print_exc()
    log('FAILED')
    sys.exit(1)
