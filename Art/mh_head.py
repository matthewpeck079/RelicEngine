# The MakeHuman base mesh (CC0, Art/makehuman/, see LICENSE.ASSETS.md there) as a grown man's head: the body
# group of base.obj with its targets applied, in Blender's axes and metres. face_kit puts it on the bodies.
import os, math
from mathutils import Vector, Matrix

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "makehuman")

# Each look's targets and how much of each (macrodetails: a young adult man of average build, a little muscle).
LOOKS = {
    "explorer": {"caucasian-male-young": 1.0, "universal-male-young-maxmuscle-averageweight": 0.4,
                 "head-square": 0.6, "chin-width-incr": 0.7, "chin-prominent-incr": 0.5, "chin-bones-incr": 0.7,
                 "r-cheek-bones-incr": 0.7, "l-cheek-bones-incr": 0.7, "nose-scale-vert-decr": 0.2, "nose-point-width-decr": 0.15,
                 "nose-nostrils-width-incr": 0.2, "nose-flaring-incr": 0.15, "nose-volume-incr": 0.1,
                 "eyebrows-trans-down": 0.3, "r-eye-height2-incr": 1.0, "l-eye-height2-incr": 1.0, "mouth-lowerlip-volume-incr": 0.25, "mouth-lowerlip-height-incr": 0.15,
                 "mouth-cupidsbow-incr": 0.3, "mouth-scale-horiz-decr": 0.15},
}


def _textured(mat, img):
    """The material's colour and alpha from img (its own colour is in the picture)."""
    nt = mat.node_tree
    bs = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img; tex.interpolation = 'Linear'
    nt.links.new(tex.outputs["Color"], bs.inputs["Base Color"]); nt.links.new(tex.outputs["Alpha"], bs.inputs["Alpha"])
    bs.inputs["Roughness"].default_value = 0.55


def _target(name):
    for d in (HERE, os.path.join(HERE, "targets")):
        p = os.path.join(d, name + ".target")
        if os.path.exists(p): return p
    raise FileNotFoundError(name)


ASSETS = os.path.join(HERE, "assets")   # MakeHuman's CC0 system assets (hair, brows, lashes, skin), see CREDITS.md


def fit_proxy(rel, vs):
    """A MakeHuman proxy (Art/makehuman/assets/<rel>.mhclo + .obj) fitted to the base mesh's verts vs (MakeHuman's own
    axes and units, targets applied): its verts in those axes, its uvs, and its faces as [(vert, uv), ...]."""
    stem = os.path.join(ASSETS, rel)
    scale, refs, on = {}, [], False
    with open(stem + ".mhclo") as f:
        for line in f:
            w = line.split()
            if not w or w[0].startswith("#"): continue
            if w[0] in ("x_scale", "y_scale", "z_scale"):
                a, b, den = int(w[1]), int(w[2]), float(w[3]); k = "xyz".index(w[0][0])
                scale[k] = abs(vs[a][k] - vs[b][k]) / den
            elif w[0] == "verts": on = True
            elif on and (w[0][0].isdigit() or w[0][0] == "-"):
                if len(w) >= 9: refs.append(([int(x) for x in w[:3]], [float(x) for x in w[3:6]], [float(x) for x in w[6:9]]))
                elif len(w) == 1: refs.append(([int(w[0])] * 3, [1.0, 0.0, 0.0], [0.0, 0.0, 0.0]))
            elif on and refs: on = False   # (a word after the rows ends them; short04 has "material" before them)
    pts = [[sum(wt[j] * vs[ix[j]][k] for j in range(3)) + off[k] * scale.get(k, 1.0) for k in range(3)] for ix, wt, off in refs]
    uv, faces = [], []
    with open(stem + ".obj") as f:
        for line in f:
            if line.startswith("vt "): uv.append(tuple(float(a) for a in line.split()[1:3]))
            elif line.startswith("f "):
                faces.append([(int(c.split("/")[0]) - 1, int(c.split("/")[1]) - 1) for c in line.split()[1:]])
    return pts, uv, faces


def _check_fit(rel):
    """Self-check: on the bare base mesh a fitted proxy sits on the skin (within 1.5 cm on average), one vert per .obj
    vert. (Not on its .obj's own verts: those are authored elsewhere, the hair 9 cm up, the brows 2 cm.)"""
    vs = [[float(a) for a in l.split()[1:4]] for l in open(os.path.join(HERE, "base.obj")) if l.startswith("v ")]
    pts, _, _ = fit_proxy(rel, vs)
    own = sum(1 for l in open(os.path.join(ASSETS, rel + ".obj")) if l.startswith("v "))
    assert own == len(pts), (rel, own, len(pts))
    body, some = vs[:13380], pts[::max(1, len(pts) // 40)]
    avg = sum(min(sum((p[k] - q[k]) ** 2 for k in range(3)) for q in body) ** 0.5 for p in some) / len(some)
    assert avg < 0.15, (rel, avg)   # (decimetres)
    return avg


def face_skin(head, body_mat):
    """The head's skin: MakeHuman's young man's picture (CC0: pores, stubble, the lips' and cheeks' colour) cut to the
    head's part of it (its uvs remapped), scaled so the face's mean matches the body's skin (the neck meets it)."""
    import bpy, numpy as np
    src = bpy.data.images.load(os.path.join(ASSETS, "skins/young_caucasian_male/young_lightskinned_male_diffuse.png"))
    W, H = src.size
    a = np.array(src.pixels[:], dtype=np.float32).reshape(H, W, 4)   # (rows from the bottom, like v)
    bpy.data.images.remove(src)
    me = head.data; uvd = me.uv_layers["UVMap"].data
    uv = np.array([d.uv[:] for d in uvd], dtype=np.float64)
    x0, y0 = np.maximum(0, np.floor(uv.min(0) * (W, H)).astype(int) - 4)
    x1, y1 = np.minimum((W, H), np.ceil(uv.max(0) * (W, H)).astype(int) + 4)
    ys = np.array([me.vertices[lp.vertex_index].co.y for lp in me.loops])
    front = ys < ys.min() + 0.04   # (the face: the front 4 cm)
    px = a[np.clip((uv[front, 1] * H).astype(int), 0, H - 1), np.clip((uv[front, 0] * W).astype(int), 0, W - 1), :3].mean(0)
    bc = next(n for n in body_mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs["Base Color"].default_value
    want = np.array(bc[:3])   # (the game uses both as stored: the factor's linear numbers, the picture's sRGB ones)
    crop = a[y0:y1, x0:x1].copy()
    crop[..., :3] = np.clip(crop[..., :3] * (want / px), 0, 1)
    print("[mh head] skin picture", x1 - x0, "x", y1 - y0, "tone x", np.round(want / px, 3), flush=True)
    img = bpy.data.images.new("Explorer_FaceSkin", int(x1 - x0), int(y1 - y0))
    img.pixels[:] = crop.ravel(); img.pack()
    uv = (uv * (W, H) - (x0, y0)) / (x1 - x0, y1 - y0)
    uvd.foreach_set("uv", uv.astype(np.float32).ravel())
    mat = bpy.data.materials.new("Explorer_FaceSkin_Mat"); mat.use_nodes = True
    bs = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = img
    mat.node_tree.links.new(tex.outputs["Color"], bs.inputs["Base Color"]); bs.inputs["Roughness"].default_value = 0.55
    # Its bumps, made from the same picture (MakeHuman ships no skin normal map): darker is deeper, pores from the fine
    # detail, folds and creases from the broader shading, so the light catches the skin instead of sliding over wax.
    lum = crop[..., :3] @ np.array([0.30, 0.59, 0.11], dtype=np.float32)
    def blur(x, r):   # box blur twice (about a gaussian), r pixels each way
        for _ in range(2):
            for ax in (0, 1):
                c = np.cumsum(np.pad(x, [(r + 1, r) if k == ax else (0, 0) for k in (0, 1)], mode="edge"), axis=ax)
                x = (np.take(c, range(2 * r + 1, c.shape[ax]), axis=ax) - np.take(c, range(0, c.shape[ax] - 2 * r - 1), axis=ax)) / (2 * r + 1)
        return x
    h = 1.0 * (lum - blur(lum, 2)) + 0.6 * (blur(lum, 2) - blur(lum, 12))
    h /= max(1e-6, np.percentile(np.abs(h), 99))
    gy, gx = np.gradient(h)
    k = 1.5   # (steepness: one unit of h across a pixel is this many pixels of slope)
    n = np.dstack([-gx * k, -gy * k, np.ones_like(h)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    nm = np.dstack([n * 0.5 + 0.5, np.ones_like(h)]).astype(np.float32)
    nimg = bpy.data.images.new("Explorer_FaceSkin_Normal", int(x1 - x0), int(y1 - y0))
    nimg.colorspace_settings.name = "Non-Color"
    nimg.pixels[:] = nm.ravel(); nimg.pack()
    nt = mat.node_tree.nodes.new("ShaderNodeTexImage"); nt.image = nimg
    nn = mat.node_tree.nodes.new("ShaderNodeNormalMap")
    mat.node_tree.links.new(nt.outputs["Color"], nn.inputs["Color"]); mat.node_tree.links.new(nn.outputs["Normal"], bs.inputs["Normal"])
    return mat


def load(look="explorer"):
    """(verts, faces, eyes, raw verts, face uvs): body verts in metres (Blender: z up, the face toward -y), body faces (indices into
    verts), and each eye's (centre, radius) from the base mesh's eye helpers, left (+x) first."""
    vs, vt, faces, groups, gvt, cur = [], [], [], {}, {}, None
    with open(os.path.join(HERE, "base.obj")) as f:
        for line in f:
            if line.startswith("v "):
                vs.append([float(a) for a in line.split()[1:4]])
            elif line.startswith("g "):
                cur = line.split()[1]
            elif line.startswith("vt "):
                vt.append(tuple(float(a) for a in line.split()[1:3]))
            elif line.startswith("f "):
                idx = [int(a.split("/")[0]) - 1 for a in line.split()[1:]]
                groups.setdefault(cur, []).append(idx)
                gvt.setdefault(cur, []).append([int(a.split("/")[1]) - 1 for a in line.split()[1:]])
    for name, w in LOOKS[look].items():
        with open(_target(name)) as f:
            for line in f:
                if not line[:1].isdigit(): continue
                i, dx, dy, dz = line.split()
                p = vs[int(i)]; p[0] += w * float(dx); p[1] += w * float(dy); p[2] += w * float(dz)
    co = [Vector((x, -z, y)) * 0.1 for x, y, z in vs]   # MakeHuman: decimetres, y up, the face toward +z
    eyes = []
    for g in ("helper-l-eye", "helper-r-eye"):
        ids = {i for fc in groups[g] for i in fc}
        c = sum((co[i] for i in ids), Vector()) / len(ids)
        r = sum((co[i] - c).length for i in ids) / len(ids)
        eyes.append((c, r))
    eyes.sort(key=lambda e: -e[0].x)
    return co, groups["body"], eyes, vs, [[vt[i] for i in f] for f in gvt["body"]]


SCALE = 1.05     # the base mesh's head a touch bigger (the body's shoulders are broad)
ZC = 1.555       # below this the base mesh's neck is laid onto the old neck (fully by ZC - 0.035), under the collar


def make_head(meshes, rig, look, who):
    """face_kit.make_head with the base mesh's head in place of the egg: the head and neck down to the old neck, its
    eyes in the base mesh's sockets, brows, short hair grown from the scalp; weights from the old skin."""
    import bpy, bmesh
    from mathutils.bvhtree import BVHTree
    from mathutils.kdtree import KDTree
    import face_kit as F
    sm = F.smooth01
    P = F.FACES[who]
    by = {o.name: o for o in meshes}
    skin, face = by["Explorer_Skin"], by["Explorer_Face"]
    sme = skin.data
    tmp = skin.copy(); tmp.data = sme.copy(); tmp.modifiers.clear()
    for a in [a.name for a in tmp.data.attributes if 'crease' in a.name or 'sharp' in a.name]: tmp.data.attributes.remove(tmp.data.attributes[a])
    for coll in skin.users_collection: coll.objects.link(tmp)
    tmp.modifiers.new("s", 'SUBSURF').levels = 3
    bpy.context.view_layer.update()
    bvh = BVHTree.FromObject(tmp, bpy.context.evaluated_depsgraph_get())
    tmp_me = tmp.data; bpy.data.objects.remove(tmp); bpy.data.meshes.remove(tmp_me)
    kd = KDTree(len(sme.vertices))
    for v in sme.vertices: kd.insert(v.co, v.index)
    kd.balance()
    gname = {g.index: g.name for g in skin.vertex_groups}
    def neck_mid(z):
        pts = [v.co for v in sme.vertices if abs(v.co.z - z) < 0.012 and abs(v.co.x) < 0.07]
        return Vector((0.0, sum(p.y for p in pts) / len(pts), z)) if pts else None

    # The base mesh placed: its eyes on the old eye line, its neck's middle over the old neck's at ZC.
    co, faces, eyes, raw, fuv = load(who)
    mid = (eyes[0][0] + eyes[1][0]) / 2
    pts = [(c - mid) * SCALE for c in co]
    ring = [p for p in pts if abs(p.z - (ZC - F.EZ)) < 0.006 and abs(p.x) < 0.07]
    ny = sum(p.y for p in ring) / len(ring)
    shift = Vector((0, neck_mid(ZC).y - ny, F.EZ))
    pts = [p + shift for p in pts]
    eyes = [((c - mid) * SCALE + shift, r * SCALE) for c, r in eyes]
    ez, ey = eyes[0][0].z, eyes[0][0].y
    print("[mh head] eyes at", tuple(round(a, 4) for a in eyes[0][0]), "r", round(eyes[0][1], 4), "neck shift y", round(shift.y, 4), flush=True)

    keep = {i for i, p in enumerate(pts) if p.z > F.NECK_CUT - 0.02 and abs(p.x) < 0.15}
    bm = bmesh.new()
    bv = {i: bm.verts.new(pts[i]) for i in keep}
    uvl = bm.loops.layers.uv.new("UVMap")
    for f, fu in zip(faces, fuv):
        if all(i in bv for i in f):
            try: nf = bm.faces.new([bv[i] for i in f])
            except ValueError: continue
            for lp, t in zip(nf.loops, fu): lp[uvl].uv = t
    # the neck below ZC onto the old neck: out level from its middle to the old skin, blended in over 3.5 cm
    gone = []
    for v in bm.verts:
        z = v.co.z
        if z >= ZC: continue
        w = sm(ZC, ZC - 0.035, z)
        m = neck_mid(max(z, F.NECK_CUT)) or neck_mid(ZC)
        d = Vector((v.co.x, v.co.y - m.y, 0))
        if abs(v.co.x) > 0.11 and z < ZC - 0.02: gone.append(v); continue
        if d.length < 1e-4: gone.append(v); continue
        hit = bvh.ray_cast(Vector((0, m.y, z)), d.normalized(), 0.12)
        if hit[0] is None:
            if w > 0.5: gone.append(v)
            continue
        v.co = v.co.lerp(hit[0], w)
    bmesh.ops.delete(bm, geom=gone, context="VERTS")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < F.NECK_CUT], context="VERTS")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    head = F._link("Explorer_Head", bm, skin)
    head.data.materials.append(face_skin(head, sme.materials[0]))
    weights = []
    for v in head.data.vertices:
        acc, tot = {}, 0.0
        for c, idx, dist in kd.find_n(v.co, 4):
            w0 = 1.0 / max(dist, 1e-4) ** 2; tot += w0
            for g in sme.vertices[idx].groups: acc[gname[g.group]] = acc.get(gname[g.group], 0.0) + g.weight * w0
        weights.append({k: w / tot for k, w in acc.items() if w / tot > 0.002})
    F._rigged(head, rig, weights)

    # The upper lids a little higher: turned up round each eye's centre (so they stay on the ball), most at the rim,
    # fading out toward the brow. MakeHuman's own lid targets at full left them over half the iris: he looked asleep.
    def lift(p):   # (the lashes and brows ride with it)
        for ec_, er_ in eyes:
            d = p - ec_
            if d.y > 0.004 or d.z < -0.003: continue
            w = sm(er_ * 1.9, er_ * 1.05, d.length) * sm(-0.003, 0.003, d.z)
            if w > 0: p = ec_ + Matrix.Rotation(-0.06 * w, 3, 'X') @ d   # (-0.16: the iris's whole top showed, a wide stare)
        for ec_, er_ in eyes:   # the lower lids up ~1.3 mm to the iris's bottom: white showing under the iris read as a dead stare
            d = p - ec_
            if d.y > 0.004 or d.z > 0.003: continue
            w = sm(er_ * 1.9, er_ * 1.05, d.length) * sm(0.003, -0.003, d.z)
            if w > 0: p = ec_ + Matrix.Rotation(-0.30 * w, 3, 'X') @ d
        return p
    for v in head.data.vertices: v.co = lift(v.co.copy())
    head.data.update()

    def proxy(rel, name, mat, picture, tint=(1.0, 1.0, 1.0), thin=1.0, fringe=False, flat=None, upper=False, drop=0.0, lower=0.0):
        """A MakeHuman proxy (hair, brows, lashes) fitted to this head, its picture tinted (alpha to the power thin:
        fewer, finer hairs), rigid on the head. fringe: its lowest few cm at the front fade (vertex alpha), so the
        hairline breaks up into strands instead of ending in the cards' edge. flat: one colour (sRGB) for every pixel,
        the hairs only in the alpha (no dark fringe where the filtering takes in the black round them). upper: only
        the part above the eyes' middles (the lashes: the lower ones read as spikes under the eyes)."""
        _check_fit(rel)   # (asserts the fit lands on the bare base mesh's skin)
        pts, uv, pf = fit_proxy(rel, raw)
        bm = bmesh.new()
        bv = [bm.verts.new(lift((Vector((p[0], -p[2], p[1])) * 0.1 - mid) * SCALE + shift) - Vector((0, 0, drop))) for p in pts]
        uvl = bm.loops.layers.uv.new("UVMap")
        for fc in pf:
            try: f = bm.faces.new([bv[i] for i, _ in fc])
            except ValueError: continue   # (a doubled face)
            f.smooth = True
            for lp, (_, t) in zip(f.loops, fc): lp[uvl].uv = uv[t]
        if upper: bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < ez], context="FACES")
        if lower:   # the front's hairline down over the forehead (short01 sits high: a tall bare forehead), kept 2 mm off the skin
            from mathutils.bvhtree import BVHTree
            sk = BVHTree.FromPolygons([v.co.copy() for v in head.data.vertices], [tuple(q.vertices) for q in head.data.polygons])
            for v in bm.verts:
                w = sm(ey + 0.09, ey + 0.03, v.co.y) * sm(ez + 0.13, ez + 0.08, v.co.z)
                if w <= 0: continue
                v.co.z -= lower * w
                q, nq, _, _ = sk.find_nearest(v.co)
                if q is not None and (v.co - q).dot(nq) < 0.002: v.co = q + nq * 0.002
        o = F._link(name, bm, skin)
        img = bpy.data.images.load(os.path.join(ASSETS, picture))
        px = list(img.pixels[:])
        for k in range(3):
            if flat: px[k::4] = [flat[k]] * (len(px) // 4)
            else:   # (the clear pixels take the hairs' mean colour: no dark rim from the black round them)
                hairs = [c for c, a in zip(px[k::4], px[3::4]) if a > 0.5]; mean = sum(hairs) / max(1, len(hairs))
                px[k::4] = [min(1.0, (c if a > 0.3 else mean) * tint[k]) for c, a in zip(px[k::4], px[3::4])]
        if thin != 1.0: px[3::4] = [c ** thin for c in px[3::4]]
        img.pixels[:] = px; img.pack()
        mat.use_nodes = True
        _textured(mat, img)
        o.data.materials.clear(); o.data.materials.append(mat)
        if fringe:   # (at most 0.95, behind too: the game reads 0.958-0.998 as a city-kit material id; 1.0 behind
                     # blended to 0.95 across a card passed through that band and drew a pale line over his crown)
            low = fringe_low
            for v in o.data.vertices:   # (the front's lowest, each 6 mm across)
                if v.co.y <= ey + 0.07: b = round(v.co.x / 0.006); low[b] = min(low.get(b, 9.0), v.co.z)
            F._colours(o, [(1, 1, 1, 0.95 if v.co.y > ey + 0.07 else 0.95 * sm(low[round(v.co.x / 0.006)], low[round(v.co.x / 0.006)] + 0.010, v.co.z))   # (fading over more, 1-4.5 cm, cut it in a hard jagged line and opened the temples)
                           for v in o.data.vertices])
        if fringe:   # the hair's normals point out from the head (flatter light on the cards: none lit edge-on)
            c = sum((v.co for v in o.data.vertices), Vector()) / len(o.data.vertices) - Vector((0, 0, 0.03))
            o.data.normals_split_custom_set_from_vertices([(v.co - c).normalized() for v in o.data.vertices])
        F._rigged(o, rig)
        return o
    def hair_mask(p, soft=0.0, up=0.006):   # 1 where hair grows, 0 off it; soft widens the edge below the line (the skin's tint)
        yl = p.y - ey                                     # 0 at the eyes, + toward the back
        line = ez + 0.070 - 0.030 * sm(0.03, 0.08, yl) - 0.040 * sm(0.08, 0.11, yl) - 0.065 * sm(0.11, 0.16, yl)
        line -= 0.040 * sm(0.055, 0.065, abs(p.x)) * sm(0.035, 0.050, yl) * (1 - sm(0.070, 0.085, yl))   # the sideburns
        line += 0.010 * sm(0.012, 0.040, abs(p.x)) * (1 - sm(0.03, 0.06, yl))   # the temples a little higher: a man's rounded M, not a straight fringe
        ear = sm(0.060, 0.070, abs(p.x)) * sm(ez + 0.030, ez + 0.020, p.z) * sm(0.068, 0.085, yl) * (1 - sm(0.12, 0.15, yl))
        return sm(line - 0.003 - soft, line + up, p.z) * (1 - ear)

    # Colour: the lips a little darker and redder, soft-edged; a shadow of stubble round the jaw and over the lip; the
    # scalp under the hair darker and greyer, fading out just below the hairline (so the line isn't skin meeting hair).
    zm = ez - 0.0705 * SCALE
    roots = lambda p: 0.0
    fringe_low = {}
    def colour(p):
        sc = max(roots(p), sm(0.0, 1.0, hair_mask(p, 0.016)) ** 0.6 if by.get("Explorer_Hair") is not None else 0.0)
        scalp = [1 - 0.55 * sc, 1 - 0.58 * sc, 1 - 0.56 * sc]
        c = colour0(p)
        return [c[0] * scalp[0], c[1] * scalp[1], c[2] * scalp[2], 1.0]
    def colour0(p):
        if p.y > ey + 0.03: return [1, 1, 1, 1]
        ax, dz = abs(p.x), p.z - zm
        lip = sm(1.0, 0.55, (ax / 0.024) ** 2 + (dz / 0.0085) ** 2) * sm(ey - 0.0, ey - 0.02, p.y)
        c = [1 - 0.17 * lip, 1 - 0.04 * lip, 1 - 0.10 * lip]   # (the lips' colour is the skin picture's, a little less pink)
        sock = F.g2(ax - abs(eyes[0][0].x), p.z - ez, 0.016, 0.011)   # (the picture's lids are red-orange: read as sore)
        c = [c[0] * (1 - 0.12 * sock), c[1] * (1 - 0.03 * sock), c[2]]
        fore = sm(ez + 0.006, ez + 0.022, p.z) * sm(ey + 0.05, ey + 0.03, p.y)   # (the picture's forehead is paler than its stubbly cheeks: read as a pale band under the fringe)
        c = [c[0] * (1 - 0.10 * fore), c[1] * (1 - 0.13 * fore), c[2] * (1 - 0.15 * fore)]
        beard = sm(ez - 0.040, ez - 0.052, p.z) * sm(ey + 0.035, ey + 0.020, p.y) * (1 - lip)
        beard *= max(sm(0.010, 0.030, ax), sm(zm + 0.004, zm + 0.008, p.z) * sm(ez - 0.044, ez - 0.050, p.z), sm(zm - 0.010, zm - 0.016, p.z))
        k = 1 - 0.18 * beard   # (0.10: too faint to read as stubble)
        c = [c[0] * k, c[1] * k, c[2] * (k + 0.02 * beard)]
        pink = 0.65 * F.g2(ax - (abs(eyes[0][0].x) - 0.0125), p.z - (ez - 0.0008), 0.0018, 0.0016)   # the caruncle, inner corner
        c = [c[0], c[1] * (1 - 0.30 * pink), c[2] * (1 - 0.28 * pink)]
        shade = 0.04 * F.g2(ax - abs(eyes[0][0].x), p.z - ez, 0.018, 0.012)
        for ec_, er_ in eyes:   # the lash line: the lids' rims dark where they meet the eye, the upper one more
            dd = (p - ec_).length
            if dd < er_ * 1.2 and p.y < ec_.y:
                shade += (0.55 if p.z > ec_.z - 0.002 else 0.35) * sm(er_ * 1.2, er_ * 1.03, dd)
        return [v * (1 - shade) for v in c] + [1.0]
    F._colours(head, [colour(v.co) for v in head.data.vertices])
    # Hair: MakeHuman's short01 (CC0; short02 read as a helmet with a straight fringe, short04 slicked back and greasy) fitted to the head, a warmer brown. Wade keeps his cap's band from face_kit.
    hair_was = by.get("Explorer_Hair")
    parts = []
    if hair_was is not None:
        parts.append(proxy("hair/short01/short01", "Explorer_Hair", hair_was.data.materials[0], "hair/short01/short01_diffuse.png", (1.9, 1.45, 1.15), fringe=True, lower=0.015))   # (all of it dropped 7 mm: the scalp poked through on top)   # (0.95, 0.82, 0.70 read auburn once lit softer)
        meshes = [x for x in meshes if x is not hair_was]
        # The skin under the fitted hair as dark as the scalp, only near its cards: the roots' shadow under the fringe,
        # and no bare skin showing through the gaps by the temples (the drawn hair line doesn't match the cards).
        from mathutils.bvhtree import BVHTree
        hb = BVHTree.FromPolygons([v.co.copy() for v in parts[-1].data.vertices], [tuple(q.vertices) for q in parts[-1].data.polygons])
        fr = lambda p: fringe_low.get(round(p.x / 0.006)) if p.y <= ey + 0.07 else None
        def roots(p):   # under the hair (near its cards, above the brows); and a warm shadow 1.4 cm under the fringe's seen edge
            r = sm(0.014, 0.007, hb.find_nearest(p)[3]) * max(sm(ez + 0.020, ez + 0.032, p.z), sm(ey + 0.03, ey + 0.045, p.y))   # (and by the ears: bare skin showed through the gap by the sideburn as a notch)
            if p.z > ez - 0.04:   # skin the hair stands off (1-2 cm above the ear; short01's sparse front cards) is
                out = (p - Vector((0.0, ey + 0.09, ez))).normalized()   # hair-dark when straight out from it is hair
                up = (out + Vector((0, 0, 0.6))).normalized()   # (and up a little: the skin over the ear's top, under the hair's edge)
                d1, d2 = hb.ray_cast(p, out, 0.035)[3], hb.ray_cast(p, up, 0.03)[3]   # (how far: fading, a hard step read as a blotch)
                d = min(x for x in (d1, d2, 1.0) if x is not None)
                r = max(r, 1.5 * sm(0.030, 0.012, d))   # (0.9: the scalp tint, still pale beside the hair)
            lo = fr(p)
            return r if lo is None else max(r, 0.55 * sm(lo - 0.002, lo + 0.011, p.z))   # (fading over 1.5-2.5 cm greyed the whole brow and cheeks)
        head.data.color_attributes.remove(head.data.color_attributes["Col"])
        F._colours(head, [colour(v.co) for v in head.data.vertices])
        bpy.data.objects.remove(hair_was, do_unlink=True)
    # The old head goes; the new one joins the skin (smooth normals for it, the body keeps its own).
    bm = bmesh.new(); bm.from_mesh(sme)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z > F.NECK_CUT
                               and abs(f.calc_center_median().x) < 0.17], context="FACES")   # (out to the shoulders' tops: under the shirt; none poke through the collar)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(sme); bm.free()
    F._colours(skin, [(1, 1, 1, 1)] * len(sme.vertices))
    old = len(sme.vertices)
    with bpy.context.temp_override(active_object=skin, selected_editable_objects=[skin, head], object=skin):
        bpy.ops.object.join()
    if sme.has_custom_normals:
        keepn = [Vector(c.vector) for c in sme.corner_normals]
        vn = sme.vertex_normals
        sme.normals_split_custom_set([vn[sme.loops[i].vertex_index].vector if sme.loops[i].vertex_index >= old
                                      else keepn[i] for i in range(len(sme.loops))])

    mats = {m.name: m for m in face.data.materials}
    # The eyes: balls where the base mesh's are (its lids are made round them). Their colour is MakeHuman's eye photo
    # (brown_eye.png, CC0) sampled into vertex colours on a fine ball (the game's blink needs the uvs as heights): a real
    # iris with its dark ring, an off-white sclera with faint veins, the lids' shade over its top and corners. The cornea
    # bulges a little over the iris (it catches the light).
    img = bpy.data.images.load(os.path.join(HERE, "brown_eye.png"))
    W_, H_ = img.size; px = img.pixels[:]
    def tex(u, v):   # u, v in pixels, image top-left origin
        x = min(W_ - 1, max(0, int(u))); y = min(H_ - 1, max(0, H_ - 1 - int(v)))
        k = (y * W_ + x) * 4
        return px[k] ** 2.2, px[k + 1] ** 2.2, px[k + 2] ** 2.2   # (stored sRGB; vertex colours are linear)
    IRIS_A = 0.54            # the iris's edge, as an angle from the front
    LOOK = Vector((0, -math.cos(0.15), math.sin(0.15)))   # a touch up: his idle carries the head tipped down, the eyes meet you
    for (centre, r0), mname in zip(eyes, ("Explorer_EyeL_Mat", "Explorer_EyeR_Mat")):
        r = r0 * 0.97
        ebm = bmesh.new()
        bmesh.ops.create_uvsphere(ebm, u_segments=72, v_segments=56, radius=r)
        bmesh.ops.rotate(ebm, verts=ebm.verts[:], cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 4, 'X'))
        bmesh.ops.delete(ebm, geom=[v for v in ebm.verts if v.co.y > r * 0.25], context="VERTS")
        ang = {}
        for v in ebm.verts:
            a = math.acos(max(-1, min(1, v.co.normalized().dot(LOOK))))
            ang[v] = a
            v.co *= 1 + 0.07 * sm(IRIS_A + 0.08, 0.0, a)   # the cornea
        bmesh.ops.translate(ebm, verts=ebm.verts[:], vec=centre)
        o = F._link("Explorer_Eye" + ("L" if centre.x > 0 else "R"), ebm, skin)
        m = mats[mname]; o.data.materials.append(m)
        ec = []
        for v in o.data.vertices:
            d = (v.co - centre).normalized()
            a = math.acos(max(-1, min(1, d.dot(LOOK))))
            d = Matrix.Rotation(0.15, 3, 'X') @ d   # (the photo laid on round the gaze)
            rr = 118.0 * math.sin(min(a, 1.5)) / math.sin(IRIS_A)          # pixels out from the iris's middle
            phi = math.atan2(d.z, d.x)
            c = tex(296 + rr * math.cos(phi), 725 - rr * math.sin(phi))
            if a < IRIS_A + 0.02:   # the iris: the photo's, a darker brown (Rook's)
                l = 0.30 * c[0] + 0.59 * c[1] + 0.11 * c[2]          # (the photo's iris is red-brown: his is a darker, plainer brown)
                c = (l * 2.9, l * 1.75, l * 0.90)   # (lighter: reviewer #4 found the dark irises doll-like)
                c = tuple(x * (1 - 0.75 * sm(IRIS_A - 0.07, IRIS_A, a)) for x in c)   # the dark limbal ring
            else:                   # the sclera: a little grey and warm, darker toward its edges and under the upper lid
                k = 1.0 * (1 - 0.15 * sm(0.55, 1.25, a)) * (1 - 0.25 * sm(ez + 0.002, ez + 0.007, v.co.z))
                c = (c[0] * k, c[1] * k * 0.93, c[2] * k * 0.84)   # (warm: the game's sky light turned plainer whites lavender)
            ec.append((min(1.0, c[0]), min(1.0, c[1]), min(1.0, c[2]), 1))
        F._colours(o, ec)
        F._rigged(o, rig)
        if m.use_nodes:
            bs = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
            bs.inputs["Base Color"].default_value = (1, 1, 1, 1); bs.inputs["Roughness"].default_value = 0.25
        m.diffuse_color = (1, 1, 1, 1)
        parts.append(o)

    # The brows and lashes: MakeHuman's eyebrow009 and eyelashes01 (CC0), fitted; the brows a dark brown, not black.
    if hair_was is not None:
        parts.append(proxy("eyebrows/eyebrow009/eyebrow009", "Explorer_Brows", mats["Explorer_BrowL_Mat"], "eyebrows/eyebrow009/eyebrow009.png", flat=(0.24, 0.17, 0.12), thin=1.25, drop=-0.002))   # (009: the fullest; 004 and 010 fill only a thin band of the card: a pen line; 012 patchy)   # (eyebrow001 reads patchy, 009 at full alpha a bar)
        parts.append(proxy("eyelashes/eyelashes01/eyelashes01", "Explorer_Lashes", bpy.data.materials.new("Explorer_LashHair_Mat"), "eyelashes/eyelashes01/eyelashes01.png", flat=(0.12, 0.08, 0.06), thin=1.6, upper=True))
    meshes = [o for o in meshes if o is not face] + parts
    bpy.data.objects.remove(face, do_unlink=True)
    print("[mh head]", who, "skin with the base mesh's head", len(sme.vertices), "verts", flush=True)
    return meshes
