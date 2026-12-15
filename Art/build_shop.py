# The corner shop's furniture (matthew: "The shop looks ai bro fix it"; "make sure this uses as much computing power on
# blender to make HIGH QUALITY MODELS"). The shop under the start block (Art/build_city.py store()) was boxes in flat
# colours: rainbow goods, a chessboard floor. Here every piece is modelled properly and textured from
# Art/shop_textures (Art/make_shop_textures.py): printed goods with Persian on them, enamel shelving, terrazzo, tiles.
#
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python Art/build_shop.py
#   (add  -- render  after it for Cycles pictures of the pieces in Art/shop_textures/render_*.png, all cores)
#
# Writes Content/Models/furn_shop_<name>.glb (standing on z = 0, centred on its footprint, its front facing -y, as
# every furniture model) and their sizes into Content/Models/furniture.json (the rest kept). store() places them.
#
# Detail: the goods are real geometry (a can is a cylinder, a bottle is turned, a packet a box with its print), ~400 to
# a gondola. Bevelled edges on the fixtures. Surface relief (pegboard holes, ribs on tins, grout, grain, the jute's
# weave) goes in normal maps, which the engine reads per material (Game/ModelLibrary.cs) rather than in millions of
# triangles: the game keeps its frame budget (docs: 30 FPS part 1). Every material's part of a model stays under 65k
# vertices (raylib's 16-bit indices). Fixed seeds: a rerun builds the same shop.
#
# Round 2, war (the lead: "the shop itself must look like it is in a war zone, and look as good in the game as in
# Blender"; Art/hq/STYLE.md "Round 2"): after the pieces are built, war_pass() places them all where store() puts them,
# in a shell of the room, and bakes Cycles ambient occlusion into their vertex colours (contact shadows, crevices, the
# floor dark round every foot; the engine multiplies its albedo by them), times soot rising near the shuttered front and
# grime low down. Each face then takes the dusty variant of its texture by its normal: _t thick dust where it faces the
# ceiling with nothing over it, _m under a shelf, _w a film elsewhere (Art/make_shop_textures.py war, from CC0 scans).
# The blast's own damage is modelled in the pieces: goods gone from the shelves, leaning on each other or lying on their
# sides where there's room, more on the floor (floor_mess) lying the way things land; crazed fridge glass with holes
# punched in it and its crumbs; a dented freezer; a sweet jar knocked over; wall tiles chipped and fallen; a dirty,
# scuffed, cracked floor. Footprints, origins and facings stay as round 1 (the level places them by position):
# furniture.json is not rewritten (SHOP_WRITE_SIZES=1 does), the sizes are printed against it instead.
import bpy, bmesh, json, math, os, random, sys, traceback
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get('SHOP_OUT', os.path.join(HERE, '..', 'Content', 'Models'))   # (SHOP_OUT: elsewhere, to try)
TEXD = os.path.join(HERE, 'shop_textures')
RENDER = 'render' in sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else False
VERT_LIMIT = 65000


def log(*a): print('[shop]', *a, flush=True)


# ---------------------------------------------------------------- the atlas's cells
CELLS = {}
for ln in open(os.path.join(TEXD, 'atlas.txt'), encoding='utf-8'):
    n, cx, cy = ln.split(); CELLS[n] = (int(cx), int(cy))
G8, PAD = 8, 3.0 / 2048


def cell(name, su0=0.0, sv0=0.0, su1=1.0, sv1=1.0):
    """The UV rect (u0, v0, u1, v1) of part of an atlas cell; su, sv in the cell's own picture, (0, 0) its top left."""
    cx, cy = CELLS[name]
    u0, u1 = (cx + su0) / G8, (cx + su1) / G8
    vt, vb = 1 - (cy + sv0) / G8, 1 - (cy + sv1) / G8
    return (u0 + PAD, vb + PAD, u1 - PAD, vt - PAD)


def sign_rect(px0, py0, px1, py1):
    """Part of signs.png in its 2048-px drawing's pixels (top left origin)."""
    return (px0 / 2048, 1 - py1 / 2048, px1 / 2048, 1 - py0 / 2048)


# ---------------------------------------------------------------- materials
MATS = {'atlas': ('atlas.png', 'atlas_n.png', 0.55), 'steel': ('steel.png', 'steel_n.png', 0.45),
        'peg': ('pegboard.png', 'pegboard_n.png', 0.7), 'wood': ('wood.png', 'wood_n.png', 0.6),
        'formica': ('formica.png', None, 0.4), 'terr': ('terrazzo.png', 'terrazzo_n.png', 0.5),
        'tile': ('walltile.png', 'walltile_n.png', 0.2), 'signs': ('signs.png', None, 0.8)}
for _k in (2, 3, 4): MATS['atlas%d' % _k] = MATS['atlas']   # a piece with more goods than one primitive holds
# round 2: the war variants (Art/shop_textures/war, Art/make_shop_textures.py war); VARIANT: base -> (w, m, t, k) where
# the m and t pictures hold k x k repeats of the base (their faces' UVs are divided by k)
MATS.update({'atlas_w': ('war/atlas_w.jpg', 'atlas_n.png', 0.6), 'atlas_m': ('war/atlas_m.jpg', 'atlas_n.png', 0.75),
             'atlas_t': ('war/atlas_t.jpg', 'atlas_n.png', 0.85),
             'steel_w': ('war/steel_w.jpg', 'steel_n.png', 0.5), 'steel_m': ('war/steel_m.jpg', 'war/steel_m_n.png', 0.7),
             'steel_t': ('war/steel_t.jpg', 'war/steel_t_n.png', 0.85), 'peg_w': ('war/pegboard_w.jpg', 'pegboard_n.png', 0.7),
             'wood_w': ('war/wood_w.jpg', 'wood_n.png', 0.65), 'wood_m': ('war/wood_m.jpg', 'war/wood_m_n.png', 0.75),
             'wood_t': ('war/wood_t.jpg', 'war/wood_t_n.png', 0.85), 'formica_w': ('war/formica_w.jpg', None, 0.45),
             'formica_m': ('war/formica_m.jpg', None, 0.7), 'formica_t': ('war/formica_t.jpg', None, 0.85),
             'terr_war': ('war/terr_war.jpg', 'war/terr_war_n.png', 0.6), 'tile_war': ('war/tile_war.jpg', 'war/tile_war_n.png', 0.3),
             'signs_w': ('war/signs_w.jpg', None, 0.8), 'glass': ('war/glass_craze.jpg', 'war/glass_craze_n.png', 0.15)})
VARIANT = {'atlas': ('atlas_w', 'atlas_m', 'atlas_t', 1), 'steel': ('steel_w', 'steel_m', 'steel_t', 4),
           'peg': ('peg_w', 'peg_w', 'peg_w', 1), 'wood': ('wood_w', 'wood_m', 'wood_t', 2),
           'formica': ('formica_w', 'formica_m', 'formica_t', 2), 'terr': ('terr_war',) * 3 + (1,),
           'tile': ('tile_war',) * 3 + (1,), 'signs': ('signs_w',) * 3 + (1,)}
CORNERS = 60000                                              # corners per primitive at most (vertices are fewer)
_made = {}


def material(key):
    if key in _made: return _made[key]
    alb, nrm, rough = MATS[key]
    m = bpy.data.materials.new('shop_' + key); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(TEXD, alb), check_existing=True)
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = rough
    if nrm:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = bpy.data.images.load(os.path.join(TEXD, nrm), check_existing=True)
        tn.image.colorspace_settings.name = 'Non-Color'
        nm = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    _made[key] = m
    return m


# ---------------------------------------------------------------- a mesh built face by face, with its own UVs
FACES = ('-y', '+y', '-x', '+x', '+z', '-z')


class Mesh:
    def __init__(self):
        self.v, self.f, self.uv, self.mat, self.smooth = [], [], [], [], []
        self.dead = set()                                   # faces taken out again (goods the blast threw off)

    def gbox(self, x0, x1, y0, y1, z0, z1, mat, rect, cell, M=None, skip=(), smooth=False):
        """A box whose faces are grids of cells about `cell` across (to dent or shade), each face's UVs the rect."""
        def grid(o, du, dv, lu, lv):
            nu, nv = max(1, math.ceil(lu / cell)), max(1, math.ceil(lv / cell))
            u0, v0, u1, v1 = rect
            for j in range(nv):
                for i in range(nu):
                    ps = []
                    uvs = []
                    for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                        ps.append(tuple(o[k] + du[k] * a / nu + dv[k] * b / nv for k in range(3)))
                        uvs.append((u0 + (u1 - u0) * a / nu, v0 + (v1 - v0) * b / nv))
                    self.face(ps, uvs, mat, smooth, M)
        X, Y, Z = x1 - x0, y1 - y0, z1 - z0
        F = {'-y': ((x0, y0, z0), (X, 0, 0), (0, 0, Z), X, Z), '+y': ((x1, y1, z0), (-X, 0, 0), (0, 0, Z), X, Z),
             '-x': ((x0, y1, z0), (0, -Y, 0), (0, 0, Z), Y, Z), '+x': ((x1, y0, z0), (0, Y, 0), (0, 0, Z), Y, Z),
             '+z': ((x0, y0, z1), (X, 0, 0), (0, Y, 0), X, Y), '-z': ((x0, y1, z0), (X, 0, 0), (0, -Y, 0), X, Y)}
        for k in FACES:
            if k not in skip: grid(*F[k])

    def face(self, pts, uvs, mat, smooth=False, M=None):
        b = len(self.v)
        for p in pts:
            p = Vector(p)
            self.v.append(tuple(M @ p) if M is not None else tuple(p))
        self.f.append(tuple(range(b, b + len(pts)))); self.uv.append(list(uvs)); self.mat.append(mat); self.smooth.append(smooth)

    def box(self, x0, x1, y0, y1, z0, z1, mat, uv=('tile', 0.6), M=None, skip=()):
        """uv: ('tile', metres) world-tiling; or a dict face -> rect (keys of FACES and 'default'); or a rect for all."""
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

    def cyl(self, r, z0, z1, side, top, bottom, mat, seg=12, M=None, r1=None, u_turns=1.0):
        """A cylinder round z (r at the bottom, r1 at the top); side's u wraps round it u_turns times."""
        r1 = r if r1 is None else r1
        u0, v0, u1, v1 = side
        ang = [2 * math.pi * i / seg for i in range(seg + 1)]
        for i in range(seg):
            a, b = ang[i], ang[i + 1]
            ua = u0 + (u1 - u0) * ((i / seg * u_turns) % 1.0); ub = ua + (u1 - u0) * (u_turns / seg)
            if ub > u1 + 1e-6: ua, ub = u0, u0 + (u1 - u0) * (u_turns / seg)
            self.face([(r * math.cos(a), r * math.sin(a), z0), (r * math.cos(b), r * math.sin(b), z0),
                       (r1 * math.cos(b), r1 * math.sin(b), z1), (r1 * math.cos(a), r1 * math.sin(a), z1)],
                      [(ua, v0), (ub, v0), (ub, v1), (ua, v1)], mat, True, M)
        for rect, z, rr, rev in ((top, z1, r1, False), (bottom, z0, r, True)):
            if rect is None: continue
            cu, cv, hu, hv = (rect[0] + rect[2]) / 2, (rect[1] + rect[3]) / 2, (rect[2] - rect[0]) / 2, (rect[3] - rect[1]) / 2
            idx = range(seg - 1, -1, -1) if rev else range(seg)
            self.face([(rr * math.cos(ang[i]), rr * math.sin(ang[i]), z) for i in idx],
                      [(cu + hu * math.cos(ang[i]), cv + hv * math.sin(ang[i])) for i in idx], mat, False, M)

    def turned(self, profile, bands, mat, seg=10, M=None, cap=None):
        """A turned shape (a bottle, a jar): profile [(r, z)] bottom to top; bands [(z0, z1, rect)] pick each ring's UVs."""
        ang = [2 * math.pi * i / seg for i in range(seg + 1)]
        for j in range(len(profile) - 1):
            (ra, za), (rb, zb) = profile[j], profile[j + 1]
            zm = (za + zb) / 2
            z0, z1, rect = next((b for b in bands if b[0] <= zm <= b[1]), bands[-1])
            u0, v0, u1, v1 = rect
            va = v0 + (v1 - v0) * max(0, min(1, (za - z0) / max(z1 - z0, 1e-6)))
            vb = v0 + (v1 - v0) * max(0, min(1, (zb - z0) / max(z1 - z0, 1e-6)))
            for i in range(seg):
                a, b = ang[i], ang[i + 1]
                ua, ub = u0 + (u1 - u0) * i / seg, u0 + (u1 - u0) * (i + 1) / seg
                self.face([(ra * math.cos(a), ra * math.sin(a), za), (ra * math.cos(b), ra * math.sin(b), za),
                           (rb * math.cos(b), rb * math.sin(b), zb), (rb * math.cos(a), rb * math.sin(a), zb)],
                          [(ua, va), (ub, va), (ub, vb), (ua, vb)], mat, True, M)
        r, z = profile[-1]
        if cap and r > 1e-4:
            cu, cv, hu, hv = (cap[0] + cap[2]) / 2, (cap[1] + cap[3]) / 2, (cap[2] - cap[0]) / 2, (cap[3] - cap[1]) / 2
            self.face([(r * math.cos(ang[i]), r * math.sin(ang[i]), z) for i in range(seg)],
                      [(cu + hu * math.cos(ang[i]), cv + hv * math.sin(ang[i])) for i in range(seg)], mat, False, M)

    def blob(self, rx, ry, rz, rect, mat, seg=8, rings=6, M=None, rng=None, lumpy=0.0, flat=0.0):
        """A rounded lump (fruit, a potato, a chunk of plaster): a UV sphere, squashed, a little uneven."""
        u0, v0, u1, v1 = rect
        jit = {}
        def pt(i, j):
            th = math.pi * j / rings; ph = 2 * math.pi * (i % seg) / seg
            k = 1.0
            if lumpy and rng is not None and 0 < j < rings:
                key = (i % seg, j)
                if key not in jit: jit[key] = 1 + rng.uniform(-lumpy, lumpy)
                k = jit[key]
            z = -math.cos(th) * rz
            if flat and z < -rz * (1 - flat): z = -rz * (1 - flat)
            return (math.sin(th) * math.cos(ph) * rx * k, math.sin(th) * math.sin(ph) * ry * k, z + rz)
        for j in range(rings):
            for i in range(seg):
                ps = [pt(i, j), pt(i + 1, j), pt(i + 1, j + 1), pt(i, j + 1)]
                uvs = [(u0 + (u1 - u0) * i / seg, v0 + (v1 - v0) * j / rings), (u0 + (u1 - u0) * (i + 1) / seg, v0 + (v1 - v0) * j / rings),
                       (u0 + (u1 - u0) * (i + 1) / seg, v0 + (v1 - v0) * (j + 1) / rings), (u0 + (u1 - u0) * i / seg, v0 + (v1 - v0) * (j + 1) / rings)]
                if j == 0: ps, uvs = [ps[0], ps[2], ps[3]], [uvs[0], uvs[2], uvs[3]]
                elif j == rings - 1: ps, uvs = ps[:3], uvs[:3]
                self.face(ps, uvs, mat, True, M)

    def build(self, name, bevel=0.0, harden=False):
        if self.dead:                                       # drop the faces taken out (their vertices stay unused)
            keep = [i for i in range(len(self.f)) if i not in self.dead]
            self.f = [self.f[i] for i in keep]; self.uv = [self.uv[i] for i in keep]
            self.mat = [self.mat[i] for i in keep]; self.smooth = [self.smooth[i] for i in keep]; self.dead = set()
            used = sorted({j for f in self.f for j in f}); remap = {j: k for k, j in enumerate(used)}
            self.v = [self.v[j] for j in used]; self.f = [tuple(remap[j] for j in f) for f in self.f]
        mats = sorted(set(self.mat), key=list(MATS).index)
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        uvl = me.uv_layers.new(name='UVMap')
        li = 0
        for p, uvs in zip(me.polygons, self.uv):
            for k, loop in enumerate(p.loop_indices): uvl.data[loop].uv = uvs[k]
        for m in mats: me.materials.append(material(m))
        me.polygons.foreach_set('material_index', [mats.index(m) for m in self.mat])
        me.polygons.foreach_set('use_smooth', self.smooth)
        me.validate(); me.update()
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        if bevel:
            bm = bmesh.new(); bm.from_mesh(me)
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
            bm.to_mesh(me); bm.free()
            md = ob.modifiers.new('bevel', 'BEVEL'); md.width = bevel; md.segments = 2; md.limit_method = 'ANGLE'
            md.angle_limit = math.radians(40); md.harden_normals = harden
        return ob


def Mt(x=0.0, y=0.0, z=0.0, rz=0.0, rx=0.0, ry=0.0):
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X')


# ---------------------------------------------------------------- the goods (each built standing on z = 0, its front -y)
CAN = {'can_tomato': (0.05, 0.115), 'can_tuna': (0.043, 0.048), 'can_beans': (0.037, 0.11), 'can_peas': (0.037, 0.11),
       'can_compote': (0.042, 0.12), 'can_milk': (0.064, 0.16), 'tin_oil': (0.095, 0.2)}
BOX = {'box_tea': (0.16, 0.07, 0.23), 'box_sugar': (0.2, 0.1, 0.13), 'box_soap_pw': (0.22, 0.075, 0.3),
       'box_soap_pw2': (0.15, 0.055, 0.21), 'pk_biscuit': (0.065, 0.05, 0.2), 'pk_wafer': (0.12, 0.03, 0.08),
       'pk_macaroni': (0.13, 0.06, 0.22), 'box_matches': (0.11, 0.055, 0.07), 'box_soap': (0.09, 0.045, 0.06),
       'box_salt': (0.1, 0.06, 0.16), 'bag_rice': (0.14, 0.07, 0.22), 'bag_lentil': (0.12, 0.06, 0.18),
       'tin_oil2': (0.235, 0.235, 0.34), 'card_a': (0.4, 0.3, 0.3), 'card_b': (0.45, 0.32, 0.28)}
BOTTLE = {'btl_cola': ('glass_green', 0.029, 0.21), 'btl_orange': ('glass_clear', 0.029, 0.21),
          'btl_doogh': ('glass_clear', 0.034, 0.25), 'btl_malt': ('glass_brown', 0.03, 0.22)}
JAR = {'jar_pickle': (0.05, 0.15, 'cucumber'), 'jar_jam': (0.042, 0.12, 'pomegranate')}


CIG = (0.054, 0.022, 0.085)


def size_of(kind):
    if kind == 'cig': return CIG
    if kind in CAN: r, h = CAN[kind]; return 2 * r, 2 * r, h
    if kind in BOX: return BOX[kind]
    if kind in BOTTLE: _, r, h = BOTTLE[kind]; return 2 * r, 2 * r, h
    if kind in JAR: r, h, _ = JAR[kind]; return 2 * r, 2 * r, h * 1.12
    raise KeyError(kind)


LOG = []      # every good built: its mesh, kind, transform, faces and where it stands (round 2: the blast moves them)
CTX = {}      # set by fill_row round each good: the shelf, its run, the row


def good(m, kind, M, rng):
    """One of the goods, at M (its own frame: centred on x, y, standing on z = 0, its print to -y)."""
    f0 = len(m.f)
    _good(m, kind, M, rng)
    LOG.append(dict(m=m, kind=kind, M=M.copy(), f0=f0, f1=len(m.f), ctx=dict(CTX)))
    return LOG[-1]


def _good(m, kind, M, rng):
    if kind in CAN:
        r, h = CAN[kind]
        seg = 16 if r > 0.06 else 12
        m.cyl(r, 0, h, cell(kind, 0, 0.0, 1, 1), cell('tin_top'), None, 'atlas', seg, M, u_turns=1.0)
    elif kind in BOX:
        w, d, h = BOX[kind]
        c = cell(kind)
        if kind.startswith('card'):
            uv = {'-y': c, '+y': c, '-x': cell(kind, 0.1, 0.4, 0.9, 1), '+x': cell(kind, 0.1, 0.4, 0.9, 1), '+z': cell('cardboard'), '-z': cell('cardboard')}
        elif kind == 'tin_oil2':
            uv = {'-y': c, '+y': c, '-x': c, '+x': c, '+z': cell('tin_top'), '-z': cell('tin_top')}
        else:
            side = cell(kind, 0.0, 0.0, 0.22, 1.0)
            uv = {'-y': c, '+y': c, '-x': side, '+x': side, '+z': cell(kind, 0.1, 0.02, 0.9, 0.18), '-z': cell(kind, 0.1, 0.02, 0.9, 0.18)}
        m.box(-w / 2, w / 2, -d / 2, d / 2, 0, h, 'atlas', uv, M)
    elif kind in BOTTLE:
        glass, r, h = BOTTLE[kind]
        prof = [(r * 0.92, 0), (r, h * 0.03), (r, h * 0.55), (r * 0.9, h * 0.66), (r * 0.42, h * 0.82), (r * 0.36, h * 0.93), (r * 0.42, h * 0.95), (r * 0.4, h)]
        g = cell(glass)
        m.turned(prof, [(h * 0.12, h * 0.5, cell(kind, 0, 0.05, 1, 0.95)), (0, h * 2, g)], 'atlas', 10, M, cap=cell('cap_red'))
    elif kind in JAR:
        r, h, inside = JAR[kind]
        prof = [(r * 0.94, 0), (r, 0.01), (r, h * 0.85), (r * 0.82, h * 0.95), (r * 0.82, h)]
        m.turned(prof, [(h * 0.2, h * 0.7, cell(kind, 0, 0.1, 1, 0.9)), (0, h * 2, cell(inside))], 'atlas', 12, M)
        m.cyl(r * 0.86, h, h * 1.12, cell('tin_top'), cell('tin_top'), None, 'atlas', 12, M)


def fill_row(m, rng, a0, a1, front, depth, z, kinds, side, full=0.65, stack_h=None, along='x', tip=0.04):
    """Goods along a shelf from a0 to a1 (along x or y), faced to the shelf's front edge (front, with side -1/+1 the way
    the front faces), each product in a run of facings with rows behind; gaps where they've sold out or been knocked."""
    a = a0 + 0.01
    face_rot = {('x', -1): 0.0, ('x', 1): math.pi, ('y', -1): -math.pi / 2, ('y', 1): math.pi / 2}[(along, side)]
    shelf = (id(m), round(front, 4), side, along, round(z, 4), round(a0, 4))
    while a < a1 - 0.05:
        kind = rng.choice(kinds)
        w, d, h = size_of(kind)
        run = rng.randint(1, 5) if w < 0.12 else rng.randint(1, 3)
        if rng.random() > full:                                    # an empty stretch: sold out, or it's on the floor
            a += rng.uniform(0.08, 0.35); continue
        rows = max(1, min(int(depth / (d + 0.008)), 4))
        for k in range(run):
            if a + w > a1: break
            for row in range(rows):
                if row == 0 and rng.random() < 0.12: continue      # the front one's gone: the next behind it shows
                if row > 0 and rng.random() < 0.25: continue
                off = (d / 2 + 0.005 + row * (d + 0.006)) + rng.uniform(0, 0.012)
                c = a + w / 2 + rng.uniform(-0.004, 0.004)
                rot = face_rot + rng.uniform(-tip, tip)
                if along == 'x': M = Mt(c, front - side * off, z, rot)
                else: M = Mt(front - side * off, c, z, rot)
                fell = False
                if rng.random() < 0.03 and kind in BOX and h > w:       # one toppled onto its back
                    M = M @ Mt(0, 0, d / 2, 0, -math.pi / 2) @ Mt(0, -d / 2, 0); fell = True
                CTX.clear(); CTX.update(shelf=shelf, row=row, a=c, a0=a0, a1=a1, along=along, side=side, fell=fell,
                                        top=(stack_h or 0.3))
                base = good(m, kind, M, rng)
                if stack_h and kind in CAN and h * 2 < stack_h and rng.random() < 0.6:
                    CTX.update(on=len(LOG) - 1, fell=True)
                    good(m, kind, M @ Mt(0, 0, h + 0.001, rng.uniform(-0.2, 0.2)), rng)
                    base['ctx']['under'] = True
                CTX.clear()
            a += w + 0.006
        a += rng.uniform(0.0, 0.03)


LOW = ['box_soap_pw', 'bag_rice', 'box_sugar', 'tin_oil', 'box_soap_pw2']
MID = ['box_tea', 'pk_macaroni', 'box_salt', 'bag_lentil', 'bag_rice', 'box_sugar', 'pk_biscuit']
EYE = ['can_tomato', 'can_tuna', 'can_beans', 'can_peas', 'can_compote', 'jar_pickle', 'jar_jam', 'can_milk']
TOP = ['pk_biscuit', 'pk_wafer', 'box_matches', 'box_soap', 'pk_wafer', 'box_tea']


# ---------------------------------------------------------------- the pieces
def gondola(name, seed, crooked=None):
    """A double-sided run of shelving (5.2 x 0.9 x 1.55): kick plates, uprights every 1.3 m with pegboard between,
    end panels, four shelves a side with their ticket lips, goods both sides; crooked = a (side, level) knocked askew."""
    rng = random.Random(seed)
    L, D, H = 5.2, 0.9, 1.55
    hx, hy = L / 2, D / 2
    st, gd = Mesh(), Mesh()
    st.box(-hx + 0.02, hx - 0.02, -hy + 0.03, hy - 0.03, 0, 0.1, 'steel', ('tile', 0.25))           # plinth
    for x in [-hx + 0.03 + i * 1.3 for i in range(5)]:
        x = max(-hx + 0.02, min(hx - 0.06, x))
        st.box(x, x + 0.04, -0.02, 0.02, 0.1, H, 'steel', ('tile', 0.25))                          # uprights
    st.box(-hx + 0.02, hx - 0.02, -0.006, 0.006, 0.1, H - 0.05, 'peg', ('tile', 0.5))              # pegboard back
    st.box(-hx + 0.02, hx - 0.02, -0.03, 0.03, H - 0.05, H, 'steel', ('tile', 0.25))                # top rail
    for x0 in (-hx, hx - 0.025):
        st.box(x0, x0 + 0.025, -hy, hy, 0, H, 'steel', ('tile', 0.25))                              # end panels
    levels = (0.1, 0.48, 0.86, 1.24)
    for side in (-1, 1):
        for li, z in enumerate(levels):
            tilt = 0.0
            if crooked == (side, li): tilt = 0.09
            y_in, y_out = (0.02, hy - 0.01) if side == 1 else (-0.02, -hy + 0.01)   # y_out: the shelf's front edge
            M = Mt(0, 0, z, 0, tilt * side) if tilt else None
            if li:                                                                                  # shelf sheet + lip
                st.box(-hx + 0.03, hx - 0.03, min(y_in, y_out), max(y_in, y_out), z - 0.018, z, 'steel', ('tile', 0.25), M)
            ly = (y_out, y_out + 0.012) if side == 1 else (y_out - 0.012, y_out)
            st.box(-hx + 0.03, hx - 0.03, ly[0], ly[1], z - 0.045, z + 0.01, 'steel', ('tile', 0.25), M)
            # paper price tickets slipped into the lip
            xt = -hx + 0.1
            while xt < hx - 0.15:
                if rng.random() < 0.7:
                    yf = ly[1] + 0.001 if side == 1 else ly[0] - 0.001
                    tw = rng.uniform(0.05, 0.08)
                    st.box(xt, xt + tw, min(yf, yf + side * 0.001), max(yf, yf + side * 0.001), z - 0.038, z - 0.006, 'atlas', cell('paper'), M)
                xt += rng.uniform(0.18, 0.45)
            # goods: the front edge of the goods is just inside the lip
            front = y_out - side * 0.01
            depth = hy - 0.05
            kinds = (LOW, MID, EYE, TOP)[li]
            if tilt:
                # its goods slid to the low end, a few gone over the edge (they're on the floor)
                fill_row(gd, rng, -hx + 0.05, hx - 0.05, front, depth, z + 0.012, kinds, side, full=0.35, along='x', tip=0.3)
            else:
                fill_row(gd, rng, -hx + 0.05, hx - 0.05, front, depth, z + (0.0 if li == 0 else 0.001) + 0.1 * (li == 0) * 0, kinds, side,
                         full=rng.uniform(0.5, 0.75), stack_h=(levels[li + 1] - z - 0.05) if li < 3 else 0.25, along='x')
    # on top: cartons of stock, a few (it's a small shop: the stock lives where it fits)
    x = -hx + 0.2
    while x < hx - 0.6:
        if rng.random() < 0.45:
            k = rng.choice(('card_a', 'card_b'))
            good(gd, k, Mt(x + 0.22, rng.uniform(-0.05, 0.05), H, rng.choice((0, math.pi)) + rng.uniform(-0.08, 0.08)), rng)
        x += rng.uniform(0.5, 1.1)
    knock(gd, random.Random(seed + 500), gone=0.12, act=0.6)                     # round 2: the blast
    return [st.build(name + '_st', bevel=0.004), gd.build(name + '_gd')]


def wall_shelf(name, L, seed):
    """Wooden shelves against a wall (L x 0.45, five shelves to 2.1 m): uprights every ~1 m, a painted back, the heavy
    goods low (sacks of rice, tins of oil, washing powder), cartons stacked on top."""
    rng = random.Random(seed)
    D, H = 0.45, 2.1
    hx = L / 2
    st, gd = Mesh(), Mesh()
    y0, y1 = -D / 2, D / 2
    st.box(-hx, hx, y1 - 0.015, y1, 0, H, 'wood', ('tile', 0.6))                                   # the back
    n = max(2, round(L / 1.0))
    xs = [-hx + i * (L - 0.03) / n for i in range(n + 1)]
    for x in xs: st.box(x, x + 0.03, y0, y1 - 0.015, 0, H + 0.03, 'wood', ('tile', 0.6))
    st.box(-hx, hx, y0 + 0.02, y1, 0, 0.1, 'wood', ('tile', 0.6))                                   # kick
    levels = (0.1, 0.5, 0.9, 1.3, 1.7)
    for z in levels[1:] + (H,):
        st.box(-hx, hx, y0, y1 - 0.015, z - 0.025, z, 'wood', ('tile', 0.6))
        st.box(-hx, hx, y0 - 0.004, y0, z - 0.05, z, 'wood', ('tile', 0.6))                         # the edge strip
    for li, z in enumerate(levels):
        kinds = (['tin_oil2', 'box_soap_pw', 'bag_rice', 'tin_oil'], LOW, MID, EYE, TOP)[li]
        for i in range(n):
            a0, a1 = xs[i] + 0.03, xs[i + 1]
            fill_row(gd, rng, a0, a1, y0 + 0.01, D - 0.06, z, kinds, -1, full=rng.uniform(0.45, 0.8),
                     stack_h=0.36 if li < 4 else 0.3, along='x')
    x = -hx + 0.1
    while x < hx - 0.5:                                                                            # cartons on top
        if rng.random() < 0.7:
            k = rng.choice(('card_a', 'card_b'))
            w = BOX[k][0]
            good(gd, k, Mt(x + w / 2, 0.0, H + 0.03, rng.uniform(-0.06, 0.06)), rng)
            if rng.random() < 0.4: good(gd, k, Mt(x + w / 2 + rng.uniform(-0.03, 0.03), 0.0, H + 0.03 + BOX[k][2], rng.uniform(-0.1, 0.1)), rng)
            x += w + rng.uniform(0.02, 0.3)
        else: x += rng.uniform(0.3, 0.8)
    knock(gd, random.Random(seed + 500), gone=0.1, act=0.55)                     # round 2: the blast
    return [st.build(name + '_st', bevel=0.003), gd.build(name + '_gd')]


def fridges(name):
    """Three upright drinks coolers in a bank (3.15 x 0.8 x 2.05): white enamel, aluminium-framed doors whose glass the
    blast crazed (two doors' glass hanging in its frames, the middle one's gone), the power off so they're dark inside; bottles on wire shelves; an advert
    across the top."""
    rng = random.Random(31)
    rw = random.Random(1031)                                                       # round 2's own dice
    L, D, H = 3.15, 0.8, 2.05
    hx, hy = L / 2, D / 2
    st, gd, gl = Mesh(), Mesh(), Mesh()
    en = cell('enamel'); al = cell('aluminium'); dk = cell('dark'); ch = cell('chrome')
    w = L / 3
    real_st = st
    for k in range(3):
        st = real_st
        x0 = -hx + k * w; x1 = x0 + w
        st.box(x0, x1, -hy + 0.06, hy, 0, 0.15, 'atlas', en)                                       # base
        st.box(x0, x1, -hy + 0.06, hy, 1.8, H, 'atlas', en)                                        # head
        st.box(x0, x0 + 0.04, -hy + 0.06, hy, 0.15, 1.8, 'atlas', en); st.box(x1 - 0.04, x1, -hy + 0.06, hy, 0.15, 1.8, 'atlas', en)
        st.box(x0 + 0.04, x1 - 0.04, hy - 0.04, hy, 0.15, 1.8, 'atlas', en)                       # back
        st.box(x0 + 0.04, x1 - 0.04, hy - 0.045, hy - 0.04, 0.15, 1.8, 'atlas', dk)               # the dark inside
        st.box(x0 + 0.04, x0 + 0.045, -hy + 0.08, hy - 0.04, 0.15, 1.8, 'atlas', dk); st.box(x1 - 0.045, x1 - 0.04, -hy + 0.08, hy - 0.04, 0.15, 1.8, 'atlas', dk)
        st.box(x0 + 0.04, x1 - 0.04, -hy + 0.08, hy - 0.04, 1.795, 1.8, 'atlas', dk)
        # the advert panel across the head (the soda poster's print)
        st.box(x0 + 0.03, x1 - 0.03, -hy + 0.055, -hy + 0.06, 1.84, 2.0, 'signs', {'-y': sign_rect(40, 1560, 990, 1780), 'default': None})
        # door: an aluminium frame, the glass gone; a few shards still in the frame
        fy = -hy + 0.03
        for bx in ((x0 + 0.02, x0 + 0.07, 0.15, 1.8), (x1 - 0.07, x1 - 0.02, 0.15, 1.8), (x0 + 0.02, x1 - 0.02, 0.15, 0.22), (x0 + 0.02, x1 - 0.02, 1.73, 1.8)):
            st.box(bx[0], bx[1], fy - 0.02, fy + 0.02, bx[2], bx[3], 'atlas', al)
        st.box(x1 - 0.12, x1 - 0.1, fy - 0.07, fy - 0.02, 0.8, 1.25, 'atlas', ch)                # handle
        st.box(x0 + 0.045, x1 - 0.045, -hy + 0.08, hy - 0.045, 0.15, 0.22, 'atlas', dk)           # the cabinet's floor
        if k != 1:                                                                                 # round 2: crazed glass
            glass_pane(gl, gd, rw, x0 + 0.07, x1 - 0.07, 0.22, 1.73, fy, mirror=(k == 2))
        else:
            glass_crumbs(gd, rw, x0 + 0.07, x1 - 0.07, -hy + 0.09, -hy + 0.3, 0.22, 140)
            glass_crumbs(gd, rw, x0 + 0.07, x1 - 0.07, fy - 0.012, fy + 0.012, 0.22, 25)
        st = Mesh()                                       # round 1's big shards go: tempered glass leaves crumbs, not daggers
        for _ in range(rng.randint(2, 5)):                                                         # shards
            side = rng.choice(('l', 'r', 'b', 't'))
            if side in 'lr':
                xe = x0 + 0.07 if side == 'l' else x1 - 0.07; zc = rng.uniform(0.3, 1.6); s = rng.uniform(0.04, 0.12)
                d = 1 if side == 'l' else -1
                st.face([(xe, fy, zc - s), (xe + d * rng.uniform(0.03, 0.12), fy, zc + rng.uniform(-0.03, 0.03)), (xe, fy, zc + s)], [(0, 0), (1, 0), (0, 1)] and [(cell('glass_clear')[0], cell('glass_clear')[1]), (cell('glass_clear')[2], cell('glass_clear')[1]), (cell('glass_clear')[0], cell('glass_clear')[3])], 'atlas')
            else:
                ze = 0.22 if side == 'b' else 1.73; xc = rng.uniform(x0 + 0.12, x1 - 0.12); s = rng.uniform(0.04, 0.12)
                d = 1 if side == 'b' else -1
                g = cell('glass_clear')
                st.face([(xc - s, fy, ze), (xc + s, fy, ze), (xc + rng.uniform(-0.03, 0.03), fy, ze + d * rng.uniform(0.04, 0.16))], [(g[0], g[1]), (g[2], g[1]), (g[0], g[3])], 'atlas')
        st = real_st
        # wire shelves and bottles
        for zi, z in enumerate((0.22, 0.62, 1.02, 1.42)):
            if zi: st.box(x0 + 0.045, x1 - 0.045, -hy + 0.1, hy - 0.05, z - 0.008, z, 'atlas', ch)
            kinds = rng.choice((['btl_cola'], ['btl_orange'], ['btl_doogh'], ['btl_malt'], ['btl_cola', 'btl_orange']))
            fill_row(gd, rng, x0 + 0.05, x1 - 0.05, -hy + 0.1, D - 0.18, z, kinds, -1, full=rng.uniform(0.3, 0.7), along='x', tip=0.05)
    st = real_st
    st.box(-hx, hx, -hy + 0.06, -hy + 0.065, 0.0, 0.15, 'atlas', cell('rubber'))                 # kick grille
    knock(gd, random.Random(1131), gone=0.15, act=0.6)
    return [st.build(name + '_st', bevel=0.006), gd.build(name + '_gd'), gl.build(name + '_gl')]


def counter(name, LX):
    """The counter, built where it stands (store() places it unturned): an L of varnished boards with a speckled laminate
    top and an aluminium edge, the till, a dial scale facing the customer, an abacus, jars of sweets, a phone, the
    receipt spike; behind it, shelves of paper bags."""
    rng = random.Random(41)
    cx0, cx1, cy0, cy1 = 2.4, 3.0, 3.4, 7.8
    st, gd = Mesh(), Mesh()
    T = 1.0
    st.box(cx0, cx1, cy0, cy1, 0.08, 0.95, 'wood', ('tile', 0.6), skip=('+x',))                    # the main run
    st.box(cx1, LX, cy0, cy0 + 0.6, 0.08, 0.95, 'wood', ('tile', 0.6), skip=('-x',))               # its return
    st.box(cx0 + 0.04, cx1, cy0 + 0.04, cy1 - 0.04, 0.0, 0.08, 'atlas', cell('rubber'))            # kick (dark)
    st.box(cx1, LX, cy0 + 0.04, cy0 + 0.56, 0.0, 0.08, 'atlas', cell('rubber'))
    for x0, x1, y0, y1 in ((cx0 - 0.05, cx1 + 0.05, cy0 - 0.05, cy1 + 0.05), (cx1 + 0.05, LX, cy0 - 0.05, cy0 + 0.65)):
        st.box(x0, x1, y0, y1, 0.95, T - 0.006, 'formica', ('tile', 0.5))
        st.box(x0 - 0.004, x1, y0 - 0.004, y1 + 0.004, T - 0.006, T, 'atlas', cell('aluminium'), skip=('+z', '-z'))
        st.box(x0, x1, y0, y1, T - 0.006, T, 'formica', {'+z': (0.0, 0.0, (x1 - x0) / 0.5, (y1 - y0) / 0.5), 'default': None})
    for z in (0.35, 0.65):                                                                         # shelves behind
        st.box(cx1 - 0.02, cx1 + 0.35, cy0 + 0.6, cy1 - 0.05, z, z + 0.02, 'wood', ('tile', 0.6))
    for y in (4.2, 4.6, 5.0, 6.0, 6.5, 7.2):
        for z in (0.37, 0.67):
            if rng.random() < 0.6:
                gd.box(cx1 + 0.02, cx1 + 0.3, y, y + rng.uniform(0.2, 0.35), z, z + rng.uniform(0.05, 0.2), 'atlas', cell('cardboard') if rng.random() < 0.6 else cell('paper'))
    # the till
    till = Mt(2.75, 5.4, T)
    gd.box(-0.2, 0.2, -0.22, 0.22, 0.0, 0.1, 'atlas', cell('rubber'), till)
    gd.face([(-0.2, -0.22, 0.1), (-0.2, 0.22, 0.1), (0.05, 0.22, 0.22), (0.05, -0.22, 0.22)], [(cell('till')[0], cell('till')[1]), (cell('till')[2], cell('till')[1]), (cell('till')[2], cell('till')[3]), (cell('till')[0], cell('till')[3])], 'atlas', False, till)
    gd.box(0.05, 0.2, -0.22, 0.22, 0.1, 0.22, 'atlas', cell('rubber'), till)
    gd.box(-0.05, 0.12, -0.12, 0.12, 0.22, 0.32, 'atlas', cell('rubber'), till)                   # its display
    gd.box(-0.051, -0.05, -0.1, 0.1, 0.24, 0.3, 'atlas', cell('dark'), till)
    # the dial scale, its face to the customer (-x)
    sc = Mt(2.7, 4.35, T)
    gd.box(-0.16, 0.16, -0.14, 0.14, 0.0, 0.08, 'atlas', cell('enamel'), sc)
    gd.box(-0.03, 0.06, -0.12, 0.12, 0.08, 0.32, 'atlas', cell('enamel'), sc)
    gd.cyl(0.11, 0.0, 0.03, cell('chrome'), cell('scale_dial'), None, 'atlas', 24, sc @ Mt(-0.03, 0, 0.21, 0, 0, -math.pi / 2))
    gd.cyl(0.16, 0.0, 0.015, cell('chrome'), cell('chrome'), cell('chrome'), 'atlas', 24, sc @ Mt(0.0, 0, 0.32))   # the pan
    # an abacus (chortkeh): a wooden frame, rods, beads
    ab = Mt(2.7, 6.25, T, math.radians(8))
    gd.box(-0.16, 0.16, -0.12, 0.12, 0.0, 0.015, 'wood', ('tile', 0.6), ab)
    for y in (-0.12, 0.105):
        gd.box(-0.16, 0.16, y, y + 0.015, 0.015, 0.05, 'wood', ('tile', 0.6), ab)
    for i in range(9):
        x = -0.13 + i * 0.0325
        gd.box(x - 0.002, x + 0.002, -0.105, 0.105, 0.03, 0.034, 'atlas', cell('chrome'), ab)
        for b in range(10):
            yb = -0.095 + b * 0.012 + (0.06 if b >= rng.randint(3, 9) else 0)
            gd.blob(0.011, 0.0055, 0.011, cell('crate_red') if b in (4, 5) else cell('enamel'), 'atlas', 6, 4, ab @ Mt(x, yb, 0.021))
    # sweets in glass jars on the return
    for k, x in enumerate((3.3, 3.62, 3.94)):
        J = Mt(x, 3.68, T)
        if k == 1:                                     # round 2: knocked over, rolled along, its lid off, sweets out
            J = Mt(4.42, 3.74, T + 0.1, math.radians(-14), 0, math.pi / 2) @ Mt(0, 0, -0.13)
            gd.cyl(0.075, 0.0, 0.03, cell('crate_green'), cell('crate_green'), cell('crate_green'), 'atlas', 14, Mt(4.8, 3.56, T, 0.4))
            rs = random.Random(1041)
            for _ in range(46):
                a, rr = rs.uniform(-1.2, 1.4), abs(rs.gauss(0, 0.16)) + 0.05
                sx, sy = 4.6 + math.cos(a) * rr * 1.4, 3.74 + math.sin(a) * rr * 0.8
                if not (3.38 < sy < 4.02 and 3.1 < sx < 5.85): continue
                c = rs.choice(('crate_red', 'crate_green', 'orange', 'tomato', 'cap_red', 'enamel'))
                gd.blob(0.009, 0.007, 0.0045, cell(c), 'atlas', 6, 4, Mt(sx, sy, T, rs.uniform(0, 6.28)), rs, 0.1)
        gd.turned([(0.09, 0), (0.1, 0.02), (0.1, 0.2), (0.07, 0.24), (0.07, 0.26)], [(0, 0.3, cell('sweets'))], 'atlas', 14, J)
        if k != 1: gd.cyl(0.075, 0.26, 0.29, cell('crate_red'), cell('crate_red'), None, 'atlas', 14, J)
    # the phone: a black dial telephone
    ph = Mt(2.72, 7.45, T, math.radians(-20))
    gd.box(-0.1, 0.1, -0.11, 0.11, 0.0, 0.06, 'atlas', cell('rubber'), ph)
    gd.face([(-0.1, -0.11, 0.06), (0.1, -0.11, 0.06), (0.08, -0.07, 0.11), (-0.08, -0.07, 0.11)], [cell('rubber')[:2], cell('rubber')[2:3] + cell('rubber')[1:2], cell('rubber')[2:], cell('rubber')[0:1] + cell('rubber')[3:4]], 'atlas', False, ph)
    gd.cyl(0.055, 0.0, 0.006, cell('chrome'), cell('enamel'), None, 'atlas', 16, ph @ Mt(0, -0.06, 0.085, 0, math.radians(-30)))
    gd.box(-0.12, 0.12, 0.02, 0.06, 0.1, 0.14, 'atlas', cell('rubber'), ph)                         # handset
    for xs in (-0.12, 0.12):
        gd.box(xs - 0.03, xs + 0.03, -0.0, 0.08, 0.08, 0.15, 'atlas', cell('rubber'), ph)
    # the receipt spike, a few slips on it; a folded newspaper
    gd.cyl(0.035, 0.0, 0.01, cell('rubber'), cell('rubber'), None, 'atlas', 10, Mt(2.55, 5.95, T))
    gd.cyl(0.002, 0.01, 0.16, cell('chrome'), None, None, 'atlas', 6, Mt(2.55, 5.95, T))
    for k in range(4):
        gd.box(-0.04, 0.04, -0.03, 0.03, 0.02 + k * 0.01, 0.022 + k * 0.01, 'atlas', cell('paper'), Mt(2.55, 5.95, T, rng.uniform(0, 3)))
    gd.box(-0.18, 0.18, -0.13, 0.13, 0.0, 0.012, 'atlas', cell('paper'), Mt(2.82, 4.95, T, math.radians(12)))
    return [st.build(name + '_st', bevel=0.004), gd.build(name + '_gd')]


def cig_gantry(name):
    """The cigarettes on the wall behind the counter (3.4 x 0.25 x 1.1): four shelves of packs, cartons on top."""
    rng = random.Random(51)
    L, D, H = 3.4, 0.25, 1.1
    hx = L / 2
    st, gd = Mesh(), Mesh()
    st.box(-hx, hx, D / 2 - 0.012, D / 2, 0, H, 'wood', ('tile', 0.6))
    for x in (-hx, -hx / 3, hx / 3, hx - 0.025): st.box(x, x + 0.025, -D / 2, D / 2, 0, H, 'wood', ('tile', 0.6))
    for z in (0.0, 0.35, 0.7, 1.05):
        st.box(-hx, hx, -D / 2, D / 2 - 0.012, z, z + 0.02, 'wood', ('tile', 0.6))
        if z > 1: continue
        x = -hx + 0.03
        brands = ['cig_red', 'cig_blue', 'cig_brown', 'cig_green']
        while x < hx - 0.07:
            b = rng.choice(brands); n = rng.randint(3, 8)
            for k in range(n):
                if x > hx - 0.07: break
                if rng.random() < 0.82:
                    for row in range(rng.randint(1, 3)):
                        M = Mt(x + 0.028, -D / 2 + 0.04 + row * 0.024, z + 0.02, rng.uniform(-0.05, 0.05))
                        LOG.append(dict(m=gd, kind='cig', M=M.copy(), f0=len(gd.f), f1=len(gd.f) + 6,
                                        ctx=dict(shelf=(id(gd), z), row=row, a=x + 0.028, a0=-hx + 0.025, a1=hx - 0.025, along='x', side=-1, fell=False)))
                        gd.box(-0.027, 0.027, -0.011, 0.011, 0, 0.085, 'atlas',
                               {'-y': cell(b, 0, 0, 0.5, 1), '+y': cell(b, 0, 0, 0.5, 1), '-x': cell(b, 0.5, 0, 0.62, 1), '+x': cell(b, 0.5, 0, 0.62, 1),
                                '+z': cell(b, 0.05, 0.02, 0.45, 0.2), '-z': cell(b, 0.05, 0.02, 0.45, 0.2)}, M)
                x += 0.06
            x += rng.uniform(0.0, 0.05)
    knock(gd, random.Random(1051), gone=0.12, act=0.5)
    return [st.build(name + '_st', bevel=0.003), gd.build(name + '_gd')]


def fruit_stand(name):
    """A two-step wooden stand of crates by the shutters (3.0 x 1.1 x 0.85): oranges, pomegranates, apples, potatoes,
    onions heaped in crates, some fruit gone soft and some rolled off."""
    rng = random.Random(61)
    L, D = 3.0, 1.1
    hx, hy = L / 2, D / 2
    st, gd = Mesh(), Mesh()
    steps = ((hy - 0.55, hy, 0.55), (-hy, -hy + 0.55, 0.3))
    for y0, y1, h in steps:
        st.box(-hx, hx, y0, y1, 0, h, 'wood', ('tile', 0.6))
    produce = [('orange', 0.04, 0.04, 0.038), ('pomegranate', 0.048, 0.048, 0.045), ('apple_red', 0.038, 0.038, 0.035),
               ('apple_green', 0.037, 0.037, 0.035), ('potato', 0.045, 0.032, 0.03), ('onion', 0.04, 0.04, 0.04),
               ('tomato', 0.035, 0.035, 0.03), ('eggplant', 0.035, 0.035, 0.09)]
    for y0, y1, h in steps:
        for c in range(5):
            x0 = -hx + 0.03 + c * 0.594; x1 = x0 + 0.56
            ca, cb = y0 + 0.02, y1 - 0.02
            # a crate: slatted sides
            for zs in (0.0, 0.055, 0.11):
                st.box(x0, x1, ca, ca + 0.012, h + zs, h + zs + 0.045, 'wood', ('tile', 0.6))
                st.box(x0, x1, cb - 0.012, cb, h + zs, h + zs + 0.045, 'wood', ('tile', 0.6))
            st.box(x0, x0 + 0.015, ca, cb, h, h + 0.17, 'wood', ('tile', 0.6)); st.box(x1 - 0.015, x1, ca, cb, h, h + 0.17, 'wood', ('tile', 0.6))
            st.box(x0, x1, ca, cb, h, h + 0.01, 'wood', ('tile', 0.6))
            kind, rx, ry, rz = rng.choice(produce)
            if kind == 'eggplant':
                kind, rx, ry, rz = 'eggplant', 0.035, 0.035, 0.035
                pass
            # heaped: rows packed, a mound
            nx, ny = int((x1 - x0 - 0.04) / (rx * 2)), int((cb - ca - 0.04) / (ry * 2))
            for layer in range(3):
                for i in range(nx - layer):
                    for j in range(ny - layer):
                        if rng.random() < (0.97 if layer == 0 else (0.75 if layer == 1 else 0.45)):
                            px = x0 + 0.02 + rx + (i + layer * 0.5) * rx * 2 + rng.uniform(-0.006, 0.006)
                            py = ca + 0.02 + ry + (j + layer * 0.5) * ry * 2 + rng.uniform(-0.006, 0.006)
                            pz = h + 0.01 + layer * rz * 1.4 + rng.uniform(0, 0.01)
                            s = rng.uniform(0.88, 1.12)
                            gd.blob(rx * s, ry * s, rz * s, cell(kind), 'atlas', 7, 5, Mt(px, py, pz, rng.uniform(0, 6.28), rng.uniform(-0.3, 0.3)), rng, 0.08)
    return [st.build(name + '_st', bevel=0.003), gd.build(name + '_gd')]


def sacks(name):
    """Three jute sacks, their necks rolled down: rice, lentils, split peas heaped inside, a tin scoop in one; sewn
    seams, slumped (1.2 x 0.6 x ~0.55)."""
    rng = random.Random(71)
    m, gd = Mesh(), Mesh()
    for k, (cx, cy, fill) in enumerate(((-0.33, 0.0, 'rice'), (0.33, 0.02, 'lentils'), (0.0, -0.05, 'rice'))):
        if k == 2: continue
        R0, Hh = 0.27, 0.48
        seg, rings = 28, 14
        rad = lambda a, t: R0 * (1 + 0.07 * math.sin(3 * a + k) + 0.04 * math.sin(7 * a + 2 * k)) * (0.9 + 0.12 * math.sin(math.pi * t) - 0.06 * t)
        pts = {}
        for j in range(rings + 1):
            t = j / rings
            for i in range(seg):
                a = 2 * math.pi * i / seg
                rr = rad(a, t) * (1 + rng.uniform(-0.02, 0.02))
                z = Hh * t
                if j == rings: rr *= 1.06
                pts[(i, j)] = (cx + rr * math.cos(a), cy + rr * math.sin(a) * 0.85, z)
        jt = cell('jute')
        for j in range(rings):
            for i in range(seg):
                ps = [pts[(i, j)], pts[((i + 1) % seg, j)], pts[((i + 1) % seg, j + 1)], pts[(i, j + 1)]]
                u0 = jt[0] + (jt[2] - jt[0]) * i / seg; u1 = jt[0] + (jt[2] - jt[0]) * (i + 1) / seg
                v0 = jt[1] + (jt[3] - jt[1]) * j / rings; v1 = jt[1] + (jt[3] - jt[1]) * (j + 1) / rings
                m.face(ps, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], 'atlas', True)
        # the rolled neck: a fat torus round the top
        tr, tR = 0.04, None
        for i in range(seg):
            for q in range(6):
                def ring_pt(ii, qq):
                    a = 2 * math.pi * ii / seg; b = 2 * math.pi * qq / 6
                    x, y, z = pts[(ii % seg, rings)]
                    dx, dy = math.cos(a), math.sin(a) * 0.85
                    return (x + dx * tr * (1 + math.cos(b)), y + dy * tr * (1 + math.cos(b)), z + tr * math.sin(b))
                ps = [ring_pt(i, q), ring_pt(i + 1, q), ring_pt(i + 1, q + 1), ring_pt(i, q + 1)]
                u0 = jt[0] + (jt[2] - jt[0]) * i / seg; u1 = jt[0] + (jt[2] - jt[0]) * (i + 1) / seg
                m.face(ps, [(u0, jt[1]), (u1, jt[1]), (u1, jt[1] + 0.01), (u0, jt[1] + 0.01)], 'atlas', True)
        # the heap inside: a low dome
        fz = Hh - 0.04
        fc = cell(fill)
        dome = Mesh()
        for j in range(5):
            for i in range(seg):
                def dp(ii, jj):
                    a = 2 * math.pi * ii / seg; t = 1 - jj / 5
                    x, y, _ = pts[(ii % seg, rings)]
                    px, py = cx + (x - cx) * t, cy + (y - cy) * t
                    return (px, py, fz + 0.08 * (1 - t * t) + rng.uniform(0, 0.004))
                ps = [dp(i, j), dp(i + 1, j), dp(i + 1, j + 1), dp(i, j + 1)]
                uvs = [((p[0] - cx) * 1.5 + 0.5, (p[1] - cy) * 1.5 + 0.5) for p in ps]
                uvs = [(fc[0] + (fc[2] - fc[0]) * max(0, min(1, u)), fc[1] + (fc[3] - fc[1]) * max(0, min(1, v))) for u, v in uvs]
                gd.face(ps, uvs, 'atlas', True)
        if k == 0:                                                                                     # the scoop
            S = Mt(cx + 0.05, cy, fz + 0.06, 0.6, 0, math.radians(25))
            gd.cyl(0.05, 0.0, 0.14, cell('aluminium'), None, cell('aluminium'), 'atlas', 14, S @ Mt(0, 0, 0, 0, math.pi / 2))
            gd.cyl(0.012, 0.0, 0.1, cell('wood' if False else 'aluminium'), cell('aluminium'), None, 'atlas', 8, S @ Mt(0, 0, 0, 0, -math.pi / 2))
    # the third: tied shut, slumped against the others
    t = Mesh()
    gd.blob(0.25, 0.2, 0.22, cell('jute'), 'atlas', 20, 12, Mt(0.0, 0.05, 0.0, 0.3, 0.1), rng, 0.06, flat=0.3)
    return [m.build(name + '_st'), gd.build(name + '_gd')]


def freezer(name):
    """A chest freezer (1.8 x 0.85 x 0.88): white enamel gone yellow and rusty at the foot, a lid with an aluminium
    edge, egg trays stacked on it."""
    rng = random.Random(81)
    L, D, H = 1.8, 0.85, 0.88
    hx, hy = L / 2, D / 2
    st, gd = Mesh(), Mesh()
    b0 = len(st.f)                                    # round 2: the body and lid in 4 cm cells, dented by what hit them
    st.gbox(-hx, hx, -hy, hy, 0.05, 0.84, 'atlas', cell('enamel'), 0.04, smooth=True)
    b1 = len(st.f)
    st.box(-hx + 0.05, hx - 0.05, -hy + 0.05, hy - 0.05, 0.0, 0.05, 'atlas', cell('rubber'))
    l0 = len(st.f)
    st.gbox(-hx - 0.01, hx + 0.01, -hy - 0.01, hy + 0.01, 0.84, H, 'atlas', cell('enamel'), 0.04, smooth=True)
    l1 = len(st.f)
    rw = random.Random(1081)
    dent(st, b0, b1, (0.45, -hy, 0.43), (0, -1, 0), 0.21, 0.045, rw)             # the front, stove in low
    dent(st, b0, b1, (0.36, -hy, 0.5), (0, -1, 0), 0.09, 0.012, rw)
    dent(st, b0, b1, (hx, 0.12, 0.3), (1, 0, 0), 0.16, 0.022, rw)               # its end, a glancing knock
    dent(st, l0, l1, (-0.02, -0.12, H), (0, 0, 1), 0.17, 0.02, rw)             # the lid, where a lump of plaster landed
    st.box(-hx - 0.012, hx + 0.012, -hy - 0.012, hy + 0.012, 0.835, 0.85, 'atlas', cell('aluminium'), skip=('+z', '-z'))
    st.box(-0.15, 0.15, -hy - 0.03, -hy - 0.01, 0.78, 0.84, 'atlas', cell('chrome'))
    st.box(-hx + 0.15, -hx + 0.45, -hy - 0.001, -hy, 0.5, 0.62, 'atlas', cell('btl_cola', 0.05, 0.5, 0.45, 0.68))   # a maker's plate
    for k in range(rng.randint(2, 4)):
        gd.box(-0.15, 0.15, -0.15, 0.15, 0, 0.05, 'atlas', {'+z': cell('eggs'), 'default': cell('cardboard')}, Mt(0.35, 0.05, H + k * 0.05, rng.uniform(-0.1, 0.1)))
    good(gd, 'card_b', Mt(-0.45, 0.0, H, 0.1), rng)
    return [st.build(name + '_st', bevel=0.012, harden=True), gd.build(name + '_gd')]   # smooth over the dents, flat elsewhere


def bread_rack(name):
    """A wooden bread rack (1.2 x 0.5 x 1.5): sheets of lavash in stacks, sangak folded over the rails."""
    rng = random.Random(91)
    L, D, H = 1.2, 0.5, 1.5
    hx, hy = L / 2, D / 2
    st, gd = Mesh(), Mesh()
    for x in (-hx, hx - 0.04):
        for y in (-hy, hy - 0.04): st.box(x, x + 0.04, y, y + 0.04, 0, H, 'wood', ('tile', 0.6))
    for z in (0.4, 0.8, 1.2):
        st.box(-hx, hx, -hy, hy, z - 0.02, z, 'wood', ('tile', 0.6))
        for k, x in enumerate((-0.4, 0.0, 0.4)):
            if rng.random() < 0.8:
                if (k + int(z * 10)) % 2:
                    for s in range(rng.randint(3, 10)):                                            # lavash stack
                        gd.box(-0.17, 0.17, -0.2, 0.2, s * 0.006, s * 0.006 + 0.004, 'atlas', cell('lavash'), Mt(x, 0, z, rng.uniform(-0.15, 0.15)))
                else:                                                                              # sangak, folded
                    M = Mt(x, 0, z, rng.uniform(-0.1, 0.1))
                    sg = cell('sangak')
                    for p in range(8):
                        t0, t1 = p / 8, (p + 1) / 8
                        def arcp(t, yy):
                            a = math.pi * t
                            return (-0.15 + 0.3 * t, yy, 0.005 + 0.06 * math.sin(a))
                        gd.face([arcp(t0, -0.22), arcp(t1, -0.22), arcp(t1, 0.22), arcp(t0, 0.22)], [(sg[0] + (sg[2] - sg[0]) * t0, sg[1]), (sg[0] + (sg[2] - sg[0]) * t1, sg[1]), (sg[0] + (sg[2] - sg[0]) * t1, sg[3]), (sg[0] + (sg[2] - sg[0]) * t0, sg[3])], 'atlas', True, M)
    return [st.build(name + '_st', bevel=0.004), gd.build(name + '_gd')]


def floor(name, W, Dp):
    """The terrazzo floor (W x Dp, 40 cm tiles), each tile one of the texture's four, turned at random so no pattern
    repeats, a few a different shade (replaced), a slab thin enough to lie on the old floor."""
    rng = random.Random(101)
    rw = random.Random(1101)
    m = Mesh()
    t = 0.4
    nx, ny = math.ceil(W / t), math.ceil(Dp / t)
    for j in range(ny):
        for i in range(nx):
            x0, y0 = -W / 2 + i * t, -Dp / 2 + j * t
            x1, y1 = min(x0 + t, W / 2), min(y0 + t, Dp / 2)
            # round 2: one of 16 dirty, scuffed tiles (three cracked) from Art/shop_textures/war/terr_war.jpg
            v = rw.randrange(16)
            u0, v0 = (v % 4) * 0.25, 1 - (v // 4 + 1) * 0.25
            fu, fv = (x1 - x0) / t * 0.25, (y1 - y0) / t * 0.25
            uvs = [(u0, v0), (u0 + fu, v0), (u0 + fu, v0 + fv), (u0, v0 + fv)]
            m.face([(x0, y0, 0.004), (x1, y0, 0.004), (x1, y1, 0.004), (x0, y1, 0.004)], uvs, 'terr_war')
    m.box(-W / 2, W / 2, -Dp / 2, Dp / 2, 0.0, 0.004, 'terr_war', ('tile', 0.8), skip=('+z',))
    return [m.build(name)]


def tile_band(name, L):
    """Glazed tiles to 1.2 m along a wall (L long, its face to -y), a darker glazed edge along the top."""
    m = Mesh()
    # round 2: every 0.6 m (4 tiles, on the grout lines) one of the eight chipped, cracked, grimy runs in tile_war.jpg
    rw = random.Random(int(L * 1000) + 7)
    k0 = math.floor(-L / 2 / 0.6)
    for k in range(k0, math.ceil(L / 2 / 0.6)):
        xa, xb = max(k * 0.6, -L / 2), min((k + 1) * 0.6, L / 2)
        if xb - xa < 1e-4: continue
        sgi = rw.randrange(8)
        ua = (sgi + (xa - k * 0.6) / 0.6) / 8; ub = (sgi + (xb - k * 0.6) / 0.6) / 8
        for j in range(8):                                                             # 15 cm rows (soot, grime)
            za, zb = j * 0.15, (j + 1) * 0.15
            m.face([(xa, -0.006, za), (xb, -0.006, za), (xb, -0.006, zb), (xa, -0.006, zb)],
                   [(ua, za / 1.2), (ub, za / 1.2), (ub, zb / 1.2), (ua, zb / 1.2)], 'tile_war')
    m.box(-L / 2, L / 2, -0.006, 0.006, 0.0, 1.2, 'tile_war', (0.5, 0.9, 0.51, 0.91), skip=('+y', '-y'))
    m.box(-L / 2 - 0.003, L / 2 + 0.003, -0.009, 0.006, 1.2, 1.24, 'atlas', cell('crate_green'), skip=('+y',))
    return [m.build(name)]


def sign(name, rect, w, h):
    """A sheet or board on the wall (w x h, its face to -y), printed with part of signs.png."""
    m = Mesh()
    m.box(-w / 2, w / 2, -0.004, 0.004, 0.0, h, 'signs', {'-y': rect, 'default': sign_rect(10, 10, 12, 12)})
    return [m.build(name)]


def floor_mess(name):
    """What the blast knocked down, built where it lies (store() places it unturned): goods off the shelves between the
    aisles (none under them), a jar smashed in its jam, glass, plaster down from the ceiling, a toppled carton."""
    rng = random.Random(111)
    gd = Mesh()
    chunks = []
    aisles = (-6.6, -3.9, -1.2)
    kinds = list(CAN) + list(BOX)[:12] + ['jar_jam', 'btl_cola']
    placed = 0
    while placed < 46:
        x, y = rng.uniform(-8.6, 0.2), rng.uniform(-2.3, 3.9)
        if any(abs(x - gx) < 0.56 for gx in aisles) and -1.85 < y < 3.45: continue
        k = rng.choice(kinds)
        if k in ('card_a', 'card_b', 'tin_oil2'): continue
        w, d, h = size_of(k)
        if k in CAN or k in BOTTLE or k in JAR:
            r = w / 2                                                                           # lying on its side
            M = Mt(x, y, 0.008 + r, rng.uniform(0, 6.28)) @ Mt(0, 0, 0, 0, 0, math.pi / 2) @ Mt(0, 0, -h / 2)
        else:
            if rng.random() < 0.5: M = Mt(x, y, 0.008, rng.uniform(0, 6.28)) @ Mt(0, 0, d / 2, -math.pi / 2) @ Mt(0, -d / 2, 0) if False else Mt(x, y, 0.008 + d / 2, rng.uniform(0, 6.28), -math.pi / 2)
            else: M = Mt(x, y, 0.008, rng.uniform(0, 6.28))
        good(gd, k, M, rng); placed += 1
    # the smashed jar: a dark red smear, glass round it
    for cx, cy, col in ((-5.25, 1.2, 'pomegranate'), (-2.6, -0.6, 'rice'), (-7.7, 2.6, 'lentils')):
        c = cell(col)
        n = 14
        pts = [(cx + math.cos(2 * math.pi * i / n) * rng.uniform(0.12, 0.3), cy + math.sin(2 * math.pi * i / n) * rng.uniform(0.1, 0.25), 0.0095) for i in range(n)]
        gd.face(pts, [(c[0] + (c[2] - c[0]) * (0.5 + 0.5 * math.cos(2 * math.pi * i / n)), c[1] + (c[3] - c[1]) * (0.5 + 0.5 * math.sin(2 * math.pi * i / n))) for i in range(n)], 'atlas')
    g = cell('glass_clear')
    for _ in range(40):
        cx, cy = rng.choice(((-5.25, 1.2), (-2.6, -0.6), (-4.6, 3.6)))
        x, y = cx + rng.gauss(0, 0.25), cy + rng.gauss(0, 0.25)
        if any(abs(x - gx) < 0.48 for gx in aisles) and -1.85 < y < 3.45: continue
        s = rng.uniform(0.01, 0.035); a = rng.uniform(0, 6.28)
        gd.face([(x + s * math.cos(a), y + s * math.sin(a), 0.01), (x + s * math.cos(a + 2.2), y + s * math.sin(a + 2.2), 0.01), (x + s * 0.7 * math.cos(a + 4.1), y + s * 0.7 * math.sin(a + 4.1), 0.01)], [(g[0], g[1]), (g[2], g[1]), (g[0], g[3])], 'atlas')
    for _ in range(30):                                                                          # plaster chunks
        x, y = rng.uniform(-5.2, -3.2) if rng.random() < 0.6 else rng.uniform(-8.5, 0.2), rng.uniform(0.5, 3.8)
        if any(abs(x - gx) < 0.5 for gx in aisles) and -1.85 < y < 3.45: continue
        s = rng.uniform(0.02, 0.09)
        b0 = len(gd.f)
        gd.blob(s, s * rng.uniform(0.6, 1.0), s * 0.5, cell('paper'), 'atlas', 6, 4, Mt(x, y, 0.004, rng.uniform(0, 6.28)), rng, 0.3, flat=0.4)
        chunks.append((b0, len(gd.f)))
    war_floor_mess(name, gd, aisles, chunks)
    return [gd.build(name)]


def stock_boxes(name, seed, n):
    """A stack of printed cartons in the stock room (n high, a little skewed)."""
    rng = random.Random(seed)
    gd = Mesh()
    k = rng.choice(('card_a', 'card_b'))
    for i in range(n):
        gd.box(-0.375, 0.375, -0.375, 0.375, 0, 0.48, 'atlas', {'-y': cell(k), '+y': cell(k), '-x': cell(k), '+x': cell(k), '+z': cell('cardboard'), '-z': cell('cardboard')},
               Mt(rng.uniform(-0.02, 0.02), rng.uniform(-0.02, 0.02), i * 0.49, rng.uniform(-0.05, 0.05)))
    return [gd.build(name)]


def bottle_crates(name):
    """Three plastic crates of empty bottles (1.05 x 0.35 x 0.6), one on two."""
    rng = random.Random(121)
    st, gd = Mesh(), Mesh()
    for (x, z) in ((-0.275, 0.0), (0.275, 0.0), (0.0, 0.31)):
        c = cell(rng.choice(('crate_green', 'crate_red')))
        M = Mt(x, 0, z, rng.uniform(-0.04, 0.04))
        st.box(-0.25, 0.25, -0.175, 0.175, 0.0, 0.02, 'atlas', c, M)
        for b in ((-0.25, -0.235, -0.175, 0.175), (0.235, 0.25, -0.175, 0.175), (-0.25, 0.25, -0.175, -0.16), (-0.25, 0.25, 0.16, 0.175)):
            st.box(b[0], b[1], b[2], b[3], 0.02, 0.29, 'atlas', c, M)
        for i in range(6):
            for j in range(4):
                if rng.random() < 0.85:
                    good(gd, rng.choice(('btl_cola', 'btl_cola', 'btl_malt')), M @ Mt(-0.2 + i * 0.08, -0.12 + j * 0.08, 0.02), rng)
    return [st.build(name + '_st', bevel=0.003), gd.build(name + '_gd')]


# ---------------------------------------------------------------- round 2: the blast's damage, built into the pieces
CLEAN = {}    # a piece's footprint as round 1 built it, where round 2 adds past it (the level places it by its middle)


def kill(e):
    """A good gone from its shelf (it's on the floor now: floor_mess)."""
    e['m'].dead.update(range(e['f0'], e['f1'])); e['dead'] = True


def move(e, L):
    """Move a good: L in its own frame (after its transform)."""
    m = e['m']; Mn = e['M'] @ L; T = Mn @ e['M'].inverted()
    seen = set()
    for i in range(e['f0'], e['f1']):
        for j in m.f[i]:
            if j not in seen:
                seen.add(j); m.v[j] = tuple(T @ Vector(m.v[j]))
    e['M'] = Mn


def tilt_about(pivot, beta):
    """Turn by beta about the line through pivot along the good's own y (its depth): leaning it left or right."""
    return Matrix.Translation(pivot) @ Matrix.Rotation(beta, 4, 'Y') @ Matrix.Translation(-Vector(pivot))


def knock(m, rng, gone=0.1, act=0.55):
    """The blast on one piece's shelves. Some goods gone (they're on the floor); then along each row, where a good has
    room beside it, it leans over onto its neighbour (or the upright) at the angle where they touch, or lies down on its
    side if the gap is longer than it is tall; the rest are left knocked a little askew, as far as their gaps allow."""
    items = [e for e in LOG if e['m'] is m and 'shelf' in e['ctx'] and not e.get('dead')]
    for e in items:
        if e['ctx'].get('on') is None and rng.random() < gone: kill(e)
    for e in items:
        on = e['ctx'].get('on')
        if on is not None and LOG[on].get('dead') and not e.get('dead'): kill(e)
    rows = {}
    for e in items:
        if not e.get('dead'): rows.setdefault((e['ctx']['shelf'], e['ctx']['row']), []).append(e)
    for es in rows.values():
        es = [e for e in es if e['ctx'].get('on') is None]
        es.sort(key=lambda e: e['ctx']['a'])
        ext = []
        for e in es:
            w, d, h = size_of(e['kind'])
            ext.append([e['ctx']['a'] - w / 2, e['ctx']['a'] + w / 2, h])
        for i, e in enumerate(es):
            c = e['ctx']
            if c.get('fell') or c.get('under') or rng.random() > act: continue
            w, d, h = size_of(e['kind'])
            lo, hi = ext[i][0], ext[i][1]
            gl = lo - (ext[i - 1][1] if i else c['a0'] + 0.005); hl = ext[i - 1][2] if i else 1.0
            gr = (ext[i + 1][0] if i + 1 < len(es) else c['a1'] - 0.005) - hi; hr = ext[i + 1][2] if i + 1 < len(es) else 1.0
            right = gr > gl if abs(gr - gl) > 0.004 else rng.random() < 0.5
            g, hn = (gr, hr) if right else (gl, hl)
            ax = Vector((e['M'][0][0], e['M'][1][0], e['M'][2][0]))      # the good's own x, in the piece
            along = Vector((1, 0, 0)) if c['along'] == 'x' else Vector((0, 1, 0))
            s = (1 if ax.dot(along) > 0 else -1) * (1 if right else -1)    # which way its own x the gap lies
            cyl = e['kind'] in CAN or e['kind'] in BOTTLE or e['kind'] in JAR
            half = w / 2
            if g >= h + 0.008 and (cyl or h > w * 1.1) and rng.random() < 0.7:   # room to lie down: it does
                move(e, tilt_about((s * half, 0, 0), s * math.pi / 2))
                if right: ext[i][1] = hi + h; ext[i][0] = hi
                else: ext[i][0] = lo - h; ext[i][1] = lo
                ext[i][2] = w
            elif g >= 0.012 and h > w * 1.25:                               # leans over till it touches
                if hn < h and math.hypot(g, hn) <= h: th = math.atan2(g, hn)
                else: th = math.asin(min(1.0, g / h))
                th = min(th, math.radians(70))
                move(e, tilt_about((s * half, 0, 0), s * th))
                if right: ext[i][1] = hi + g
                else: ext[i][0] = lo - g
            elif min(gl, gr) > 0.004 and rng.random() < 0.6:                 # askew, within its gaps
                ph = min(0.35, 2 * min(gl, gr) / max(d, 0.01)) * rng.uniform(-0.9, 0.9)
                move(e, Matrix.Rotation(ph, 4, 'Z'))


def dent(m, f0, f1, c, n, R, depth, rng):
    """Push in the vertices of faces f0..f1 round point c (on the surface whose outward normal is n): a dent R across,
    depth deep at its middle, its rim uneven (metal folds, it doesn't bowl)."""
    c, n = Vector(c), Vector(n).normalized()
    ph, ph2 = rng.uniform(0, 6.28), rng.uniform(0, 6.28)
    tangent = n.orthogonal().normalized(); bit = n.cross(tangent)
    seen = set()
    for i in range(f0, f1):
        for j in m.f[i]:
            if j in seen: continue
            seen.add(j)
            v = Vector(m.v[j]); d = v - c; dn = d.dot(n)
            if abs(dn) > 0.03: continue
            pl = d - n * dn; r = pl.length
            a = math.atan2(pl.dot(bit), pl.dot(tangent))
            Rr = R * (1 + 0.18 * math.sin(3 * a + ph) + 0.08 * math.sin(7 * a + ph2))
            if r >= Rr: continue
            t = r / Rr
            push = depth * (1 - t * t) ** 2 * (1 + 0.2 * math.sin(5 * a + ph2) * t)
            m.v[j] = tuple(v - n * push)


GLASS_CRACKED = (0.6, 0.55, 0.76, 0.72)          # a part of glass_craze.jpg thick with cracks (round the blow), for crumbs


def glass_pane(gl, gd, rng, xa, xb, za, zb, y, mirror=False):
    """A cooler door's tempered glass after the blast, in its frame: crazed (glass_craze.jpg) and held together, except
    where it fell out in crumbs, which tempered glass does chunk by chunk (a jagged edge round
    the hole, crumbling). mirror: the other door's (the blow on its other side, its lower half gone instead of a hole)."""
    cs = 0.025
    nu, nv = math.ceil((xb - xa) / cs), math.ceil((zb - za) / cs)
    ph = [rng.uniform(0, 6.28) for _ in range(4)]
    # the crumbs' outlines: a grid of 2.5 cm, its inner corners pushed about, each cell split corner to corner either
    # way, so the break runs jagged as tempered glass breaks, not in steps
    P = {}
    for j in range(nv + 1):
        for i in range(nu + 1):
            u, v = i / nu, j / nv
            if 0 < i < nu: u += rng.uniform(-0.38, 0.38) / nu
            if 0 < j < nv: v += rng.uniform(-0.38, 0.38) / nv
            P[i, j] = (u, v)
    tris = []
    for j in range(nv):
        for i in range(nu):
            a, b_, c, d = (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)
            tris += [(a, b_, c), (a, c, d)] if rng.random() < 0.5 else [(a, b_, d), (b_, c, d)]
    def p_out(u, v):
        if not mirror:                                         # a hole where it was hit, crumbling round its rim
            dx, dz = (u - 0.68) * (xb - xa), (v - 0.64) * (zb - za)
            a = math.atan2(dz, dx); r = math.hypot(dx, dz)
            R = 0.17 * (1 + 0.28 * math.sin(3 * a + ph[0]) + 0.14 * math.sin(5 * a + ph[1]) + 0.08 * math.sin(9 * a + ph[2]))
            return 1.0 if r < R else max(0.0, 1 - (r - R) / 0.05) * 0.5
        cut = 0.36 + 0.1 * math.sin(6.0 * u + ph[0]) + 0.05 * math.sin(15 * u + ph[1]) + 0.32 * max(0.0, 0.35 - u) / 0.35
        return 1.0 if v < cut else max(0.0, 1 - (v - cut) / 0.045) * 0.5
    keep = [t for t in tris if rng.random() >= p_out(sum(P[k][0] for k in t) / 3, sum(P[k][1] for k in t) / 3)]
    # what still hangs together and on the frame stays; a crumb left alone in the hole would have fallen too
    by_edge = {}
    for n_, t in enumerate(keep):
        for e in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            by_edge.setdefault(frozenset(e), []).append(n_)
    held, todo = set(), [n_ for n_, t in enumerate(keep) if any(k[0] in (0, nu) or k[1] in (0, nv) for k in t)]
    while todo:
        n_ = todo.pop()
        if n_ in held: continue
        held.add(n_); t = keep[n_]
        for e in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            todo += [m_ for m_ in by_edge[frozenset(e)] if m_ not in held]
    for n_ in sorted(held):
        uv = [P[k] for k in keep[n_]]
        pts = [(xa + (xb - xa) * u, z) for u, z in ((u, za + (zb - za) * v) for u, v in uv)]
        tuv = [((1 - u) if mirror else u, v) for u, v in uv]
        gl.face([(x, y - 0.002, z) for x, z in pts], tuv, 'glass')
        gl.face([(x, y + 0.002, z) for x, z in reversed(pts)], list(reversed(tuv)), 'glass')
    gone = range(2 * nu * nv - len(held))
    n = len(gone)
    glass_crumbs(gl, rng, xa + 0.01, xb - 0.01, y - 0.012, y + 0.012, za, min(60, n // 3 + 10))   # on the door's rail
    glass_crumbs(gl, rng, xa, xb, y + 0.05, y + 0.32, za, min(220, n))                          # in the cabinet
    glass_crumbs(gl, rng, xa - 0.05, xb + 0.05, y - 0.065, y - 0.03, 0.004, min(70, n // 2))       # on the floor


def glass_crumbs(m, rng, xa, xb, ya, yb, z, n):
    """n crumbs of tempered glass (the little 4 mm thick dice it breaks into) lying flat on z, thickest near the door."""
    g = GLASS_CRACKED
    for _ in range(n):
        x = rng.uniform(xa, xb); y = ya + (yb - ya) * min(1.0, abs(rng.gauss(0, 0.45)))
        s = rng.uniform(0.006, 0.014)
        m.box(-s / 2, s / 2, -s * 0.4, s * 0.4, 0.0, 0.004, 'glass', g, Mt(x, y, z, rng.uniform(0, 6.28)))


_shape = {}


def shape_of(kind):
    """A good's vertices standing at the origin (to find how it lies once turned)."""
    if kind not in _shape:
        t = Mesh(); _good(t, kind, Matrix.Identity(4), random.Random(0)); _shape[kind] = [Vector(v) for v in t.v]
    return _shape[kind]


def rest(kind, R):
    """Turn a good by R and set it down: (L, its footprint's radius, its height lying so)."""
    ps = [R @ v for v in shape_of(kind)]
    xs = [p.x for p in ps]; ys = [p.y for p in ps]; zs = [p.z for p in ps]
    L = Matrix.Translation((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs))) @ R
    return L, 0.5 * math.hypot(max(xs) - min(xs), max(ys) - min(ys)), max(zs) - min(zs)


def settle(m, f0, f1, z):
    """Set faces f0..f1 (one thing) down so its lowest point is at z."""
    vs = {j for i in range(f0, f1) for j in m.f[i]}
    if not vs: return
    dz = z - min(m.v[j][2] for j in vs)
    for j in vs: m.v[j] = (m.v[j][0], m.v[j][1], m.v[j][2] + dz)


def war_floor_mess(name, gd, aisles, chunks):
    """Round 2 on what fell: round 1's goods and plaster stood a few mm off the floor (down onto it now); more off the
    shelves, near the runs they fell from, lying the way things land: packets flat on a face or on their side (a few
    still upright), tins and jars on their sides rolled further, one landed on another, some fallen against the shelves'
    bottom lip at the angle where they rest on it. None under the shelving, none through another."""
    xs = [v[0] for v in gd.v]; ys = [v[1] for v in gd.v]; zs = [v[2] for v in gd.v]
    CLEAN[name] = (min(xs), max(xs), min(ys), max(ys), min(zs), max(zs))
    zf = min(zs) - 0.004                                   # the floor's top here (this model stands 8 mm up, the floor 4)
    mine = [e for e in LOG if e['m'] is gd]
    grouped = set()
    for e in mine:
        settle(gd, e['f0'], e['f1'], zf); grouped.update(range(e['f0'], e['f1']))
    for a, b in chunks:
        settle(gd, a, b, zf - 0.002); grouped.update(range(a, b))
    for i in range(len(gd.f)):                             # the smears (14-gons) and the glass, just over the floor
        if i in grouped: continue
        z = zf + (0.0006 if len(gd.f[i]) > 3 else 0.0012)
        for j in gd.f[i]: gd.v[j] = (gd.v[j][0], gd.v[j][1], z)
    rw = random.Random(1111)
    bx0, bx1, by0, by1 = CLEAN[name][0] + 0.03, CLEAN[name][1] - 0.03, CLEAN[name][2] + 0.03, CLEAN[name][3] - 0.03
    placed = []                                            # (x, y, radius, top, flat box?)
    for e in mine:
        w, d, h = size_of(e['kind']); placed.append((e['M'][0][3], e['M'][1][3], 0.5 * math.hypot(max(w, h), d), 0.2, False))
    G0, G1, LIP = -1.8, 3.4, 0.452                         # the runs' ends (y) and their bottom lip's reach from the middle

    def under(x, y, r):
        return any(abs(x - gx) < LIP + 0.005 + r for gx in aisles) and G0 - r < y < G1 + r
    def clear(x, y, r):
        return all(math.hypot(x - px, y - py) > r + pr - 0.004 for px, py, pr, _, _ in placed)
    faces = [(gx + sg * LIP, sg) for gx in aisles for sg in (-1, 1)]
    weights = [1.0, 1.0, 2.2, 1.0, 1.0, 0.8]               # gondola_b's crooked shelf faces -x: more under it
    pool = EYE * 3 + MID * 2 + TOP * 2 + ['box_soap_pw', 'bag_rice', 'box_sugar', 'box_soap_pw2', 'tin_oil']
    n, tries = 0, 0
    while n < 46 and tries < 4000:
        tries += 1
        fx, sg = rw.choices(faces, weights)[0]
        kind = rw.choice(pool)
        cyl = kind in CAN or kind in JAR or kind in BOTTLE
        dist = 0.025 + abs(rw.gauss(0, 0.28)) + (abs(rw.gauss(0, 0.45)) if cyl else 0.0)
        x, y = fx + sg * dist, rw.uniform(G0 + 0.1, G1 - 0.1)
        w, d, h = size_of(kind)
        if cyl: R = Mt(0, 0, 0, 0, 0, math.pi / 2) if rw.random() < 0.75 else Matrix.Identity(4); flat = False
        else:
            q = rw.random()
            if q < 0.62: R = Mt(0, 0, 0, 0, rw.choice((-1, 1)) * math.pi / 2); flat = True       # flat on a face
            elif q < 0.88 or h > 1.7 * min(w, d): R = Mt(0, 0, 0, 0, 0, rw.choice((-1, 1)) * math.pi / 2); flat = False   # on its side
            else: R = Matrix.Identity(4); flat = False                                             # landed upright
        L, r, top = rest(kind, R)
        if not (bx0 + r < x < bx1 - r and by0 + r < y < by1 - r) or under(x, y, r): continue
        z = zf
        if not clear(x, y, r):
            hits = [p for p in placed if math.hypot(x - p[0], y - p[1]) <= r + p[2] - 0.004]
            if not (flat and len(hits) == 1 and hits[0][4] and hits[0][2] > r * 0.95 and rw.random() < 0.5): continue
            z = zf + hits[0][3]; x, y = hits[0][0] + rw.uniform(-0.02, 0.02), hits[0][1] + rw.uniform(-0.02, 0.02)
        good(gd, kind, Mt(x, y, z, rw.uniform(0, 2 * math.pi)) @ L, rw)
        placed.append((x, y, r, z - zf + top, flat)); n += 1
    # fallen against the shelves' bottom lip (its top front edge 11 cm up): resting on it and on the floor
    k, tries = 0, 0
    lean_kinds = [kk for kk in BOX if 0.15 <= BOX[kk][2] <= 0.32 and BOX[kk][1] <= 0.08]
    while k < 8 and tries < 400:
        tries += 1
        kind = rw.choice(lean_kinds); w, d, h = BOX[kind]
        fx, sg = rw.choice(faces); y = rw.uniform(G0 + 0.15, G1 - 0.15)
        hz = 0.106                                         # the lip's top edge over the floor
        phi = None
        for deg in range(12, 80):
            p_ = math.radians(deg)
            if h * math.cos(p_) - hz / math.tan(p_) >= 0.012: phi = p_; break
        if phi is None: continue
        a = hz / math.tan(phi)
        Lf, _, _ = rest(kind, Mt(0, 0, 0, 0, -math.pi / 2))                  # lying print up, its length along y
        Lt = Matrix.Translation((0, -h / 2, 0)) @ Matrix.Rotation(phi, 4, 'X') @ Matrix.Translation((0, h / 2, 0))
        cx = fx + sg * a - sg * h / 2                      # the packet's middle before it tips: its low edge a out
        r = max(a / 2 + 0.02, w / 2)
        px = fx + sg * a / 2
        if not (bx0 < px - r and px + r < bx1) or not clear(px, y, r): continue
        good(gd, kind, Mt(cx, y, zf, sg * math.pi / 2) @ Lt @ Lf, rw)
        placed.append((px, y, r, 0.12, False)); k += 1
    log(f'{name}: {n} more goods fallen, {k} against the shelves')


# ---------------------------------------------------------------- export
def vert_count(ob):
    """Vertices per material as the exporter will write them (split where UVs or flat normals differ)."""
    deps = bpy.context.evaluated_depsgraph_get()
    me = ob.evaluated_get(deps).to_mesh()
    uvl = me.uv_layers.active.data
    per = {}
    for p in me.polygons:
        s = per.setdefault(p.material_index, set())
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index; u = uvl[li].uv
            s.add((vi, round(u[0], 5), round(u[1], 5), None if p.use_smooth else p.index))
    return {me.materials[k].name if k < len(me.materials) else k: len(v) for k, v in per.items()}


SHOWN = []

# The store's numbers (Art/build_city.py: city_block_flat, store()): inside walls x -9.55 .. LX, y ym + 0.06 .. 8.55.
IX0, LX, YM, IY1, SW = -9.55, 5.91, -4.24, 8.55, 1.8
KDOOR = (1.7, 3.0)

PIECES = [
    ('gondola_a', lambda: gondola('gondola_a', 1)),
    ('gondola_b', lambda: gondola('gondola_b', 2, crooked=(1, 2))),
    ('gondola_c', lambda: gondola('gondola_c', 3)),
    ('wall_side', lambda: wall_shelf('wall_side', round(4.0 - (YM + 0.1), 3), 4)),
    ('wall_back', lambda: wall_shelf('wall_back', round((-SW - 0.4) - (IX0 + 0.5), 3), 5)),
    ('fridges', lambda: fridges('fridges')),
    ('counter', lambda: counter('counter', LX)),
    ('cigarettes', lambda: cig_gantry('cigarettes')),
    ('fruit', lambda: fruit_stand('fruit')),
    ('sacks', lambda: sacks('sacks')),
    ('freezer', lambda: freezer('freezer')),
    ('bread', lambda: bread_rack('bread')),
    ('floor', lambda: floor('floor', round(LX - IX0, 3), round(IY1 - (YM + 0.06), 3))),
    ('tiles_side', lambda: tile_band('tiles_side', round(IY1 - (YM + 0.06), 3))),
    ('tiles_lx_a', lambda: tile_band('tiles_lx_a', round(KDOOR[0] - 0.06 - (YM + 0.06), 3))),
    ('tiles_lx_b', lambda: tile_band('tiles_lx_b', round(IY1 - (KDOOR[1] + 0.06), 3))),
    ('tiles_back_a', lambda: tile_band('tiles_back_a', round((-SW - 0.15) - IX0, 3))),
    ('tiles_back_b', lambda: tile_band('tiles_back_b', round(LX - (SW + 0.15), 3))),
    ('sign_credit', lambda: sign('sign_credit', sign_rect(0, 0, 2048, 512), 1.6, 0.4)),
    ('sign_coupon', lambda: sign('sign_coupon', sign_rect(0, 512, 1024, 1536), 0.42, 0.42)),
    ('sign_calendar', lambda: sign('sign_calendar', sign_rect(1024, 512, 2048, 1536), 0.45, 0.45)),
    ('sign_advert', lambda: sign('sign_advert', sign_rect(0, 1536, 1024, 2048), 0.9, 0.45)),
    ('sign_prices', lambda: sign('sign_prices', sign_rect(1024, 1536, 2048, 2048), 0.6, 0.3)),
    ('floor_mess', lambda: floor_mess('floor_mess')),
    ('boxes_3', lambda: stock_boxes('boxes_3', 131, 3)),
    ('boxes_2', lambda: stock_boxes('boxes_2', 132, 2)),
    ('boxes_1', lambda: stock_boxes('boxes_1', 133, 1)),
    ('crates', lambda: bottle_crates('crates')),
]


# ---------------------------------------------------------------- round 2: the pieces in the room, AO, soot, dust
# Where store() (Art/build_city.py) puts each piece: (x, y, z, fx, fy), its footprint's middle and the way it faces.
PLACE = {'gondola_a': (-6.6, 0.8, 0, 1, 0), 'gondola_b': (-3.9, 0.8, 0, 1, 0), 'gondola_c': (-1.2, 0.8, 0, 1, 0),
         'wall_side': (IX0 + 0.228, -0.07, 0, 1, 0), 'wall_back': (-5.625, YM + 0.06 + 0.24, 0, 0, 1),
         'fridges': (IX0 + 0.421, 5.875, 0, 1, 0), 'counter': (4.128, 5.6, 0, 0, -1),
         'cigarettes': (LX - 0.128, 5.7, 1.22, -1, 0), 'sign_credit': (LX - 0.004, 5.7, 2.42, -1, 0),
         'sign_prices': (LX - 0.004, 3.72, 1.32, -1, 0), 'sign_calendar': (LX - 0.004, 8.0, 1.45, -1, 0),
         'sign_coupon': (3.6, YM + 0.064, 1.45, 0, 1), 'sign_advert': (IX0 + 0.004, 8.0, 1.55, 1, 0),
         'fruit': (-7.4, 7.6, 0, 0, -1), 'sacks': (-4.9, 7.9, 0, 0, -1), 'freezer': (-2.5, 7.825, 0, 0, -1),
         'bread': (1.2, 8.15, 0, 0, -1), 'floor': ((IX0 + LX) / 2, (YM + 0.06 + IY1) / 2, 0, 0, -1),
         'tiles_side': (IX0 + 0.0075, (YM + 0.06 + IY1) / 2, 0, 1, 0),
         'tiles_lx_a': (LX - 0.0075, (YM + 0.06 + 1.64) / 2, 0, -1, 0), 'tiles_lx_b': (LX - 0.0075, (3.06 + IY1) / 2, 0, -1, 0),
         'tiles_back_a': ((IX0 - 1.95) / 2, YM + 0.0675, 0, 0, 1), 'tiles_back_b': ((1.95 + LX) / 2, YM + 0.0675, 0, 0, 1),
         'floor_mess': (-4.094, 0.746, 0.008, 0, -1),
         'boxes_3': (2.575, -9.125, 0, 0, -1), 'boxes_2': (3.375, -9.125, 0, 0, -1), 'boxes_1': (4.975, -9.125, 0, 0, -1),
         'crates': (8.125, -9.225, 0, 0, -1)}
G = 3.6
SHELL = [(IX0 - 0.3, IX0, YM, IY1 + 0.3, 0, G), (LX, LX + 0.12, YM, 1.7, 0, G), (LX, LX + 0.12, 3.0, IY1, 0, G),
         (LX, LX + 0.12, 1.7, 3.0, 2.3, G), (IX0, -1.95, YM - 0.06, YM + 0.06, 0, G), (1.95, LX, YM - 0.06, YM + 0.06, 0, G),
         (-1.95, 0.15, YM - 0.06, YM + 0.06, 0, G), (1.7, 1.95, YM - 0.06, YM + 0.06, 0, G), (IX0, LX, IY1, IY1 + 0.1, 0, G),
         (IX0, LX, YM, IY1, G - 0.012, G), (-12.0, 12.0, -12.0, 10.0, -0.02, 0.0)]   # walls, ceiling; a floor under all
LMAX = {'floor': 0.11, 'freezer': 0.2, 'sacks': 0.5, 'fruit': 0.2}            # AO needs vertices: edges split to this
DUST_UP, COVER = 0.6, 0.5                       # a face takes dust if it faces this much up; covered if something's this near over it


def placement(name):
    x, y, z, fx, fy = PLACE[name]
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.atan2(fx, -fy), 4, 'Z')


def prepare(name, obs):
    """Round 1's finish up to the centring: modifiers applied, joined, centred on its footprint (round 1's, CLEAN, where
    round 2 adds past it), standing on z = 0. Returns the object and (cx, cy, z0)."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:
        o.select_set(True); bpy.context.view_layer.objects.active = o
        for md in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=md.name)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    ob = bpy.context.active_object
    me = ob.data
    if name in CLEAN: x0, x1, y0, y1, z0, _ = CLEAN[name]
    else:
        xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
        x0, x1, y0, y1, z0 = min(xs), max(xs), min(ys), max(ys), min(zs)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    me.transform(Matrix.Translation((-cx, -cy, -z0)))
    ob.name = 'furn_shop_' + name
    return ob, (cx, cy, z0)


def split_long_edges(ob, lmax):
    """Cut edges longer than lmax (in halves, till none is): big flat faces get vertices for the AO to land on."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for _ in range(8):
        long = [e for e in bm.edges if e.calc_length() > lmax]
        if not long: break
        bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
    bm.to_mesh(ob.data); bm.free(); ob.data.update()


_masks = {}


def mask(name):
    """A war mask (Art/shop_textures/war/mask_*.png, grey, from scans) as rows of floats."""
    if name not in _masks:
        im = bpy.data.images.load(os.path.join(TEXD, 'war', 'mask_%s.png' % name), check_existing=True)
        w, h = im.size
        px = [0.0] * (w * h * 4); im.pixels.foreach_get(px)
        _masks[name] = (w, h, px[0::4])
    return _masks[name]


def sample(name, u, v):
    """Mask at (u, v) in repeats (mirrored at each repeat, so no seams), v = 0 at the picture's bottom."""
    w, h, px = _masks[name] if name in _masks else mask(name)
    def fold(t):
        t = t % 2.0
        return t if t < 1 else 2 - t
    x = min(w - 1, int(fold(u) * w)); y = min(h - 1, int(fold(v) * h))
    return px[y * w + x]


def smoothstep(a, e0, e1):
    t = max(0.0, min(1.0, (a - e0) / (e1 - e0))); return t * t * (3 - 2 * t)


def soot(p, n):
    """How sooted a point is: the smoke came in at the shuttered front (y up to 8.55) and rose; streaked as smoke-stained
    walls are (mask_streak: ambientCG Leaking005's streaks), patchy on what faces up (mask_soot: burned_ground_01)."""
    front = smoothstep(p.y, 4.4, 8.6)
    if front <= 0: return 0.0
    high = 0.3 + 0.7 * smoothstep(p.z, 0.2, 2.6)
    if abs(n.z) > 0.7: st = sample('soot', p.x / 2.3, p.y / 2.3)
    elif abs(n.x) > abs(n.y): st = sample('streak', p.y / 2.0, p.z / 3.2)
    else: st = sample('streak', p.x / 2.0, p.z / 3.2)
    return front * high * (0.25 + 0.75 * st)


TRAFFIC = [((0.9, -4.1), (1.5, 0.8)), ((1.5, 0.8), (5.8, 2.35)), ((1.5, 0.8), (2.1, 6.8)), ((1.5, 0.8), (-5.2, 1.0))]


def floor_dirt(p):
    """The floor's own dirt at a point: tracked in along the ways people walked (stairs to the back door, to the counter,
    into the aisles), blotched as dirt_floor's scan is (mask_dirt), more toward the front."""
    d = 1e9
    for (ax, ay), (bx, by) in TRAFFIC:
        vx, vy = bx - ax, by - ay; t = max(0.0, min(1.0, ((p.x - ax) * vx + (p.y - ay) * vy) / (vx * vx + vy * vy)))
        d = min(d, math.hypot(p.x - ax - t * vx, p.y - ay - t * vy))
    lane = math.exp(-(d / 0.6) ** 2)
    blot = sample('dirt', p.x / 2.6, p.y / 2.6)
    return 0.3 * lane * (0.5 + blot) + 0.22 * blot + 0.1 * smoothstep(p.y, 5.0, 8.6)


def war_pass(objs):
    """Place every piece where store() puts it, in a shell of the room; bake Cycles AO into vertex colours (times soot
    and grime); give each face its dusty texture by its normal; put the pieces back where they're exported from."""
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = int(os.environ.get('SHOP_AO_SAMPLES', '48'))
    sc.render.threads_mode = 'FIXED'; sc.render.threads = int(os.environ.get('SHOP_THREADS', '3'))
    w = sc.world or bpy.data.worlds.new('w'); sc.world = w
    try: w.light_settings.distance = 0.6
    except Exception: pass
    for name, ob in objs.items(): ob.matrix_world = placement(name)
    shell = []
    for b in SHELL:
        m = Mesh(); m.box(*b, 'steel', ('tile', 1.0)); o = m.build('shell'); shell.append(o)
    bpy.context.view_layer.update()
    for name, ob in objs.items():
        split_long_edges(ob, LMAX.get(name, 0.12))
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    for name, ob in objs.items():
        me = ob.data
        for a in list(me.color_attributes): me.color_attributes.remove(a)
        col = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        me.color_attributes.active_color = col
        bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
        sc.render.bake.target = 'VERTEX_COLORS'
        bpy.ops.object.bake(type='AO')
        Mw = ob.matrix_world; Nw = Mw.to_3x3()
        ao = [0.0] * (len(me.loops) * 4); col.data.foreach_get('color', ao)
        vert_of = [0] * len(me.loops); me.loops.foreach_get('vertex_index', vert_of)
        # per vertex: the AO averaged over its corners (one colour per vertex: the exporter doesn't split it further)
        acc = {}
        for li, vi in enumerate(vert_of): s_ = acc.setdefault(vi, [0.0, 0]); s_[0] += ao[li * 4]; s_[1] += 1
        strength = 0.85 if name == 'floor' else 0.8
        out = [0.0] * (len(me.loops) * 4)
        for p in me.polygons:
            n = (Nw @ p.normal).normalized()
            for li in p.loop_indices:
                vi = vert_of[li]; a = acc[vi][0] / acc[vi][1]
                pos = Mw @ me.vertices[vi].co
                v = 1 - strength * (1 - a)
                if name == 'floor': v *= 1 - floor_dirt(pos)
                elif name != 'floor_mess': v *= 1 - 0.14 * (1 - smoothstep(pos.z, 0.0, 0.3))      # grime low down
                k = 0.6 * soot(pos, n) if name != 'floor' else 0.4 * soot(pos, Vector((0, 0, 1)))
                out[li * 4:li * 4 + 4] = [v * (1 - k), v * (1 - 1.04 * k), v * (1 - 1.08 * k), 1.0]
        col.data.foreach_set('color', out)
        log(f'{name}: AO baked, soot and grime on {len(me.loops)} corners')
    # each face's variant by its normal; covered or not, by a ray straight up
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    for name, ob in objs.items():
        me = ob.data; Mw = ob.matrix_world; Nw = Mw.to_3x3()
        bases = [s.material['key'] if s.material and 'key' in s.material else s.material.name[5:] for s in ob.material_slots]
        uvl = me.uv_layers.active.data
        keys, idx = [], []
        for p in me.polygons:
            base = bases[p.material_index]
            var = VARIANT.get(base)
            if var is None: key = base
            else:
                n = (Nw @ p.normal).normalized()
                if n.z > DUST_UP:
                    o = Mw @ p.center + n * 0.003
                    hit = sc.ray_cast(deps, o, Vector((0, 0, 1)), distance=COVER)[0]
                    key = var[1] if hit else var[2]
                else: key = var[0]
                if key != var[0] and var[3] > 1:
                    for li in p.loop_indices: uvl[li].uv = uvl[li].uv / var[3]
            if key not in keys: keys.append(key)
            idx.append(keys.index(key))
        me.materials.clear()
        for k in keys: me.materials.append(material(k))
        me.polygons.foreach_set('material_index', idx); me.update()
    for o in shell: bpy.data.objects.remove(o, do_unlink=True)
    for ob in objs.values(): ob.matrix_world = Matrix.Identity(4)


def export(ob):
    """Split any material past CORNERS into copies, check the vertex limit, export the .glb with its vertex colours."""
    me = ob.data
    slots = [s.material for s in ob.material_slots]
    idx = [0] * len(me.polygons); me.polygons.foreach_get('material_index', idx)
    used, part_of, copies = {}, {}, {}
    for i, p in enumerate(me.polygons):
        k = idx[i]; part = part_of.get(k, 0)
        used[(k, part)] = used.get((k, part), 0) + p.loop_total
        if used[(k, part)] > CORNERS:
            part += 1; part_of[k] = part; used[(k, part)] = p.loop_total
        if part:
            if (k, part) not in copies:
                nm2 = slots[k].name + '_%d' % (part + 1); cm = bpy.data.materials.get(nm2)
                if cm is None: cm = slots[k].copy(); cm.name = nm2
                me.materials.append(cm)
                copies[(k, part)] = len(me.materials) - 1
            idx[i] = copies[(k, part)]
    me.polygons.foreach_set('material_index', idx); me.update()
    counts = vert_count(ob)
    for k, n in counts.items():
        if n > VERT_LIMIT: raise RuntimeError(f'{ob.name}: {k} has {n} vertices (over {VERT_LIMIT})')
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, ob.name + '.glb'), export_format='GLB', use_selection=True,
                              export_apply=True, export_yup=True, export_image_format='JPEG', export_jpeg_quality=88,
                              export_vertex_color='ACTIVE')
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]; zs = [v.co.z for v in me.vertices]
    size = [round(max(xs) - min(xs), 4), round(max(zs) - min(zs), 4), round(max(ys) - min(ys), 4)]
    log(f'{ob.name}: {len(me.polygons)} faces, verts {counts}, size {size}')
    return size


def render_previews():
    """Cycles pictures of the pieces, all cores: Art/shop_textures/render_<name>.png (to look at, not shipped)."""
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 96; sc.cycles.use_denoising = True
    sc.render.threads_mode = 'AUTO'
    sc.render.resolution_x, sc.render.resolution_y = 1280, 800
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.25, 0.24, 0.22, 1); w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.3
    for name, ob, _ in SHOWN:
        sc.collection.objects.link(ob)
        for o in sc.objects:
            o.hide_render = o is not ob and o.type == 'MESH'
        dims = ob.dimensions
        r = max(dims.x, dims.y, dims.z)
        cam = bpy.data.cameras.new('c'); cam.lens = 35; co = bpy.data.objects.new('c', cam); sc.collection.objects.link(co)
        co.location = (r * 0.55, -r * 1.1, dims.z * 0.6 + r * 0.35)
        d = Vector((0, 0, dims.z * 0.45)) - co.location
        co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler(); sc.camera = co
        li = bpy.data.lights.new('l', 'AREA'); li.energy = 400 * r * r; li.size = r
        lo = bpy.data.objects.new('l', li); lo.location = (-r * 0.4, -r * 0.8, r * 1.4); sc.collection.objects.link(lo)
        lo.rotation_euler = (Vector((0, 0, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(TEXD, f'render_{name}.png')
        bpy.ops.render.render(write_still=True)
        log('rendered', sc.render.filepath)
        for o in (co, lo): bpy.data.objects.remove(o, do_unlink=True)
        ob.hide_render = True


try:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    path = os.path.join(OUT, 'furniture.json')
    sizes = json.load(open(path))
    only = [a for a in (sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []) if a != 'render']
    objs = {}
    for name, make in PIECES:                         # all of them, always: each is the others' AO
        objs[name], _ = prepare(name, make())
        log('built', name)
    war_pass(objs)
    changed = {}
    for name, ob in objs.items():
        if only and name not in only: continue
        size = export(ob)
        old = sizes.get('furn_shop_' + name)
        if old and max(abs(a - b) for a, b in zip(size, old)) > 0.02: changed['furn_shop_' + name] = (old, size)
        sizes['furn_shop_' + name] = size
        if RENDER: SHOWN.append((ob.name, ob.copy(), (0, 0, 0)))
    for k, (a, b) in changed.items(): log(f'SIZE CHANGED {k}: {a} -> {b}')
    if os.environ.get('SHOP_WRITE_SIZES') == '1':
        with open(path, 'w') as f: json.dump(sizes, f, indent=1)
    if RENDER: render_previews()
    log('DONE')
except Exception:
    traceback.print_exc()
    log('FAILED')
    sys.exit(1)
