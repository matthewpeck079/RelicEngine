# Real heads for the bodies (build_roblox_body.py; Art/face_preview.py renders one alone). The Roblox body's head was a
# 183-vertex egg with painted eyes and brows; this makes a new one over the same shape and keeps who each person is:
# - the head: a fine sphere cast out onto the old head (so the hair and the hat still fit), then the face shaped on it:
#   brow ridge, eye sockets, cheekbones, nose (bridge, tip, the wings), lips with a mouth line, chin; a little colour in
#   the lips and cheeks (vertex colours). The old head's faces above the neck go.
# - the eyes: real eyeballs (white, an iris and pupil in vertex colours) set in the sockets, the skin closing round them;
#   still one material each (Explorer_EyeL/R_Mat), so the game's lids blink over them (FullBody, ModelShading eyeLid).
# - brows: strips of hair lying on the brow ridge (Explorer_BrowL/R_Mat: drawn as hair).
# - ears, shell-shaped, on the sides.
# Weights: the head from the old skin's nearest vertices (the neck's blend kept), the rest wholly on DEF-head.
# Its own dice, no sets: the same build gives the same head.
import bpy, bmesh, math, random
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

# Per person: (the defaults are Rook's). Lengths in metres.
FACES = {
    "explorer": dict(nose=1.0, nose_w=1.0, lips=1.0, brow=1.0, chin=1.0, cheek=1.0, iris=(0.11, 0.065, 0.035), lip_col=(0.83, 0.62, 0.58),
                     ear=1.0, age=0.0),
    "wade": dict(nose=1.2, nose_w=1.2, lips=0.8, brow=1.3, chin=1.1, cheek=0.8, iris=(0.30, 0.42, 0.50), lip_col=(0.90, 0.68, 0.66),
                 ear=1.1, age=1.0),
    "crew": dict(nose=1.15, nose_w=1.25, lips=1.15, brow=1.35, chin=1.25, cheek=1.2, iris=(0.10, 0.06, 0.03), lip_col=(0.85, 0.62, 0.58),
                 ear=1.0, age=0.35),
}
EZ, EX = 1.690, 0.030          # the eyes' height and half spacing (the gap between them about one eye's width)
EHW = 0.0138                   # half an eye opening's width (an adult's eye: about 2.8 cm corner to corner)
MOUTH = 0.69                   # the lips' line, as a share of eyes-to-chin (a third of nose-base-to-chin below the nose)
CHIN = 1.606                   # the chin's underside at the front, on the old head
STRETCH = 1.15                 # the face below the eyes drawn out this much (the old head's was short and round)
NECK_CUT = 1.36                # the new head and neck end here, under the shirt (all the old skin above it goes)
C = Vector((0.0, -0.008, 1.700))   # the head's middle (rays go out from here)
HEAD_BONE = "DEF-head"


def g2(dx, dz, sx, sz):
    return math.exp(-0.5 * ((dx / sx) ** 2 + (dz / sz) ** 2))


def smooth01(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def unstretch(z):
    """A height on the finished head back to where the face's shapes are laid out (before the lower face is drawn out)."""
    return EZ + (z - EZ) / STRETCH if z < EZ else z


def eye_lids(ax, z):
    """An eye's opening: an almond, its upper lid's arc highest toward the nose and its lower lid's lowest toward the
    ear, the outer corner a touch lower than the inner. Returns (u: -1 inner corner .. 1 outer, height over the
    opening's middle line, the upper lid's height there, the lower lid's depth there)."""
    u = (ax - EX) / EHW
    w = max(0.0, 1 - u * u)
    zc = EZ + 0.0006 - 0.0005 * u
    up = 0.0043 * w ** 0.75 * (1 - 0.12 * u)
    lo = 0.0032 * w ** 0.85 * (1 + 0.12 * u)
    return u, z - zc, up, lo


def mouth(x, z):
    """The lips (at the layout's heights): (upper lip 0-1, lower lip 0-1, closeness to the line between them 0-1)."""
    L = EZ - CHIN
    zm = EZ - MOUTH * L                                 # the line where the lips meet
    W = 0.0235                                          # the corners: about under the pupils' inner edges
    ax = abs(x)
    q = max(0.0, 1 - (ax / W) ** 2)
    bow = -0.0006 * math.exp(-0.5 * (x / 0.0024) ** 2) + 0.0003 * math.exp(-0.5 * ((ax - 0.0055) / 0.0025) ** 2)
    top = zm + 0.0045 * q ** 0.55 + bow                # the upper lip's edge, a cupid's bow at its middle
    bot = zm - 0.0060 * q ** 0.6                         # the lower lip, fuller
    zl = zm - 0.0004 * (1 - q)                           # the line dips a little to the corners (a neutral mouth)
    up = smooth01(top + 0.0010, top - 0.0010, z) * smooth01(zl - 0.0004, zl + 0.0008, z) * smooth01(W, W - 0.004, ax)
    lw = smooth01(bot - 0.0012, bot + 0.0012, z) * smooth01(zl + 0.0004, zl - 0.0008, z) * smooth01(W, W - 0.004, ax)
    line = math.exp(-0.5 * ((z - zl) / 0.0011) ** 2) * smooth01(W + 0.003, W - 0.002, ax)
    return up, lw, line, zm, top, bot, W


def face_offset(x, z, P):
    """How far the face comes forward (-y, metres) at (x, z) over the plain head; negative goes in."""
    L = EZ - CHIN                                     # the lower face's length, eyes to chin (before it is drawn out)
    ax = abs(x)
    d = 0.0
    # A heavy brow ridge over each eye, the socket under it, the bridge of the nose between.
    d += 0.0065 * P["brow"] * g2(ax - 0.028, z - (EZ + 0.0165), 0.022, 0.0068)
    d += 0.0030 * P["brow"] * g2(x, z - (EZ + 0.016), 0.012, 0.008)               # (the glabella)
    d -= 0.0035 * g2(ax - EX, z - EZ + 0.002, 0.024, 0.016)                        # the socket's hollow
    d += 0.0022 * g2(ax - EX, z - EZ, 0.014, 0.008)                                # the lids over the eyeball
    # The opening (the eyeball behind it), a rim of lid along it, the upper lid's crease, a slight bag under it.
    u, h, up, lo = eye_lids(ax, z)
    if abs(u) < 1.15:
        open_ = smooth01(-0.0008, 0.0008, up - h) * smooth01(-0.0008, 0.0008, h + lo) * smooth01(1.02, 0.88, abs(u))
        d -= 0.0140 * open_
        side = smooth01(1.2, 0.85, abs(u))
        d += 0.0013 * side * math.exp(-0.5 * ((h - up - 0.0014) / 0.0011) ** 2)        # the upper lid's thickness
        d -= 0.0020 * side * math.exp(-0.5 * ((h - up - 0.0048) / 0.0011) ** 2)        # its crease
        d += 0.0013 * side * math.exp(-0.5 * ((h + lo + 0.0013) / 0.0012) ** 2)        # the lower lid
    # Cheekbones, the hollow under them.
    d += 0.0045 * P["cheek"] * g2(ax - 0.047, z - (EZ - 0.021), 0.013, 0.007)
    d -= 0.0025 * P["cheek"] * g2(ax - 0.047, z - (EZ - 0.048), 0.010, 0.012)
    # The nose: a narrow bridge between the eyes out to the tip, the wings beside its base.
    zb, zt = EZ + 0.006, EZ - 0.43 * L
    if zt - 0.016 < z < zb + 0.012:
        v = min(1.0, max(0.0, (zb - z) / (zb - zt)))      # 0 at the bridge, 1 at the tip
        hgt = (0.0060 + 0.0135 * v ** 1.3) * P["nose"]
        if z < zt: hgt *= max(0.0, 1.0 - ((zt - z) / 0.009) ** 2)   # under the tip: back in to the lip
        sx = (0.0042 + 0.0040 * v) * P["nose_w"]
        d += hgt * math.exp(-0.5 * (x / sx) ** 2) * smooth01(zb + 0.012, zb - 0.002, z)
    d += 0.0030 * P["nose"] * g2(ax - 0.0105 * P["nose_w"], z - (zt - 0.003), 0.0038, 0.0040)   # the wings
    d -= 0.0012 * g2(ax - 0.0185 * P["nose_w"], z - (zt - 0.001), 0.0020, 0.0055)              # their crease
    # The mouth: the philtrum (two ridges, a groove) down to a shaped upper lip, a fuller lower lip, a closed line
    # between them, small pits at the corners, the fold under the lower lip, the chin.
    lu, ll, line, zm, top, bot, W = mouth(x, z)
    phil = smooth01(zt - 0.004, zt - 0.0075, z) * smooth01(top - 0.001, top + 0.002, z)
    d += phil * (0.0009 * math.exp(-0.5 * ((ax - 0.0045) / 0.0016) ** 2) - 0.0005 * math.exp(-0.5 * (x / 0.0018) ** 2))
    d += 0.0060 * g2(x, z - (zm + 0.003), 0.024, 0.014)                            # the mouth's mass over the teeth
    d += 0.0030 * g2(x, z - (zm + 0.011), 0.015, 0.006)                            # (the upper lip's skin up to the nose: no shelf under it)
    d += 0.0025 * P["lips"] * lu * (0.6 + 0.4 * smooth01(top, zm + 0.002, z))      # the upper lip, rolling out
    d += 0.0035 * P["lips"] * ll * (0.6 + 0.4 * smooth01(bot, zm - 0.003, z))      # the lower lip
    d -= 0.0010 * line                                                             # the line (a soft one)
    d += 0.0005 * math.exp(-0.5 * ((z - top) / 0.0018) ** 2) * smooth01(W, W - 0.006, abs(x))   # the upper lip's edge, a soft ridge
    d -= 0.0013 * g2(ax - (W + 0.001), z - zm, 0.0022, 0.0028)                     # the corners
    d -= 0.0020 * g2(x, z - (bot - 0.0060), 0.013, 0.0030)                         # the fold under the lip
    d += 0.0080 * P["chin"] * g2(x, z - (EZ - 0.92 * L), 0.016, 0.011)
    # The jaw's line toward the chin.
    d += 0.0020 * P["chin"] * g2(ax - 0.040, z - (EZ - 0.88 * L), 0.012, 0.008)
    # Age: a fold from the nose's wings to the mouth's corners, bags under the eyes.
    if P["age"]:
        for t in (0.0, 0.25, 0.5, 0.75, 1.0):
            px, pz = 0.020 + 0.007 * t, (zt - 0.004) + (zm - (zt - 0.004)) * t
            d -= 0.0012 * P["age"] * g2(ax - px, z - pz, 0.0025, 0.004)
        d += 0.0012 * P["age"] * g2(ax - EX, z - (EZ - 0.014), 0.012, 0.003)
    return d


def face_colour(x, z, P):
    """A multiplier on the skin's colour: the lips a little darker and redder, their line, lashes along the lids,
    a little warmth in the cheeks, shade in the sockets."""
    lc = P["lip_col"]
    lu, ll, line, zm, top, bot, W = mouth(x, z)
    lip = max(0.85 * lu, ll)
    c = [1 + (lc[i] - 1) * lip for i in range(3)]
    c = [v * (1 - 0.15 * line) for v in c]
    warm = 0.5 * g2(abs(x) - 0.042, z - (EZ - 0.030), 0.016, 0.016)
    c = [c[0] * (1 - 0.02 * warm), c[1] * (1 - 0.08 * warm), c[2] * (1 - 0.08 * warm)]
    shade = 0.12 * g2(abs(x) - EX, z - EZ, 0.018, 0.012)
    u, h, up, lo = eye_lids(abs(x), z)
    if abs(u) < 1.1:   # lashes: a dark line along the upper lid's edge, a fainter one under the eye
        side = smooth01(1.1, 0.8, abs(u))
        shade += 0.60 * side * math.exp(-0.5 * ((h - up - 0.0006) / 0.0008) ** 2)
        shade += 0.22 * side * math.exp(-0.5 * ((h + lo + 0.0003) / 0.0006) ** 2)
    L = EZ - CHIN
    zt = EZ - 0.43 * L
    shade += 0.08 * g2(abs(x) - 0.0062, z - (zt - 0.0075), 0.0020, 0.0012)   # the nostrils, faint
    return [v * (1 - min(0.7, shade)) for v in c] + [1.0]


def beard_mask(co):
    """Wade's beard: jaw, cheeks below the cheekbones, round the mouth (the lips bare), under the chin, sideburns."""
    x, y, z = co; ax = abs(x)
    L = EZ - CHIN
    zt, zu, zl = EZ - 0.40 * L, EZ - 0.56 * L, EZ - 0.70 * L
    m = smooth01(0.020, 0.008, y)                                         # the front and sides, not behind the ears
    m *= smooth01(1.660 + 0.5 * max(0.0, ax - 0.035) + 0.003, 1.660 + 0.5 * max(0.0, ax - 0.035) - 0.003, z)   # under the cheekbones, up to the ears
    m *= smooth01(1.565, 1.578, z)                                        # down under the chin
    lips = smooth01(0.026, 0.020, ax) * smooth01(zl - 0.0075, zl - 0.0045, z) * smooth01(zu + 0.0035, zu + 0.0010, z)
    nose = smooth01(0.019, 0.014, ax) * smooth01(zt - 0.0085, zt - 0.0050, z)
    return m * (1 - lips) * (1 - nose)


def band_mask(co):
    """The hair under Wade's hat: round the back and sides, from the brim down to the nape."""
    x, y, z = co
    return smooth01(-0.015, 0.005, y) * smooth01(1.625, 1.640, z) * smooth01(1.765, 1.750, z)


def _link(name, bm, like):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    for coll in like.users_collection: coll.objects.link(o)
    o.parent = like.parent; o.matrix_parent_inverse = like.matrix_parent_inverse.copy()
    for p in me.polygons: p.use_smooth = True
    return o


def _rigged(o, rig, weights=None):
    """Skin o to the rig: weights (vertex -> {bone: w}) or all of it on the head."""
    groups = {}
    for i in range(len(o.data.vertices)):
        for name, w in (weights[i] if weights else {HEAD_BONE: 1.0}).items():
            vg = groups.get(name) or o.vertex_groups.new(name=name); groups[name] = vg
            vg.add([i], w, "REPLACE")
    o.modifiers.new("Armature", 'ARMATURE').object = rig
    assert all(v.groups for v in o.data.vertices), f"{o.name} has vertices with no weights"


def _colours(o, cols):
    a = o.data.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
    for i, c in enumerate(cols): a.data[i].color = c
    o.data.color_attributes.active_color = a


def make_head(meshes, rig, look):
    who = look.get("face") or ("wade" if "wade" in look["blend"] else "explorer")
    import mh_head
    if who in mh_head.LOOKS: return mh_head.make_head(meshes, rig, look, who)   # (a real head: the MakeHuman base mesh)
    P = FACES[who]
    by = {o.name: o for o in meshes}
    skin, face = by["Explorer_Skin"], by["Explorer_Face"]
    R = random.Random("face " + who)
    sme = skin.data
    # rays land on the old head made smooth (its Catmull-Clark surface: the old faces are 3 cm across)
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
    def cut_line(co): return NECK_CUT

    # The head: a fine sphere cast out onto the old head from its middle (the bottom left open: the neck takes over).
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=96, v_segments=72, radius=0.1)
    # the face's part three times as fine (its features are a few mm across)
    face_edges = [e for e in bm.edges if all(-v.co.normalized().y > 0.45 and -0.55 < v.co.normalized().z < 0.55 for v in e.verts)]
    bmesh.ops.subdivide_edges(bm, edges=face_edges, cuts=2, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    # and the eyes' lids and the mouth finer again (their edges are a millimetre or two)
    L = EZ - CHIN
    def fine(v):
        x, z = 0.1 * v.co.normalized().x, C.z + 0.1 * v.co.normalized().z
        return v.co.normalized().y < -0.5 and ((0.010 < abs(x) < 0.050 and abs(z - EZ) < 0.013)
                                               or (abs(x) < 0.034 and abs(z - (EZ - MOUTH * L)) < 0.016))
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if all(fine(v) for v in e.verts)], cuts=1, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    # The neck too, down inside the collar: there the rays go out level from the neck's middle at their height.
    def neck_mid(z):
        pts = [v.co for v in sme.vertices if abs(v.co.z - z) < 0.012 and abs(v.co.x) < 0.07]
        return Vector((0.0, sum(p.y for p in pts) / len(pts), z)) if pts else Vector((0.0, C.y, z))
    mids = {k: neck_mid(C.z - 0.36 * k / 20) for k in range(21)}
    gone = []
    for v in bm.verts:
        dvec = v.co.normalized()
        s = smooth01(-0.30, -0.95, dvec.z)
        if s > 0.999: gone.append(v); continue
        k = s * 20; k0 = int(k); m = mids[k0].lerp(mids[min(20, k0 + 1)], k - k0)
        origin = C.lerp(m, s)
        d = Vector((dvec.x, dvec.y, dvec.z * (1 - s)))
        if d.length < 1e-4: gone.append(v); continue
        d.normalize()
        hit = bvh.ray_cast(origin, d, 0.25 - 0.165 * smooth01(0.3, 0.6, s))   # (the neck: not out along the shoulders)
        if hit[0] is None: gone.append(v); continue
        p = hit[0]
        v.co = p
    bmesh.ops.delete(bm, geom=gone, context="VERTS")
    # keep the part above the cut, inside the collar (below it the old body stays)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < cut_line(v.co)], context="VERTS")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    for _ in range(2): bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if not v.is_boundary and v.co.z < 1.60], factor=0.5,
                                             use_axis_x=True, use_axis_y=True, use_axis_z=True)
    # The face on it: brought forward (or in) along -y, only where the head faces forward.
    for v in bm.verts:
        n = (v.co - C).normalized()
        front = smooth01(0.25, 0.65, -n.y)
        if front > 0: v.co.y -= face_offset(v.co.x, v.co.z, P) * front
    # The lower face drawn out (the old head's was short and round): below the eyes, heights spread by STRETCH, the
    # neck under the jaw moved down with it and back to where it was by the cut (under the shirt).
    zj = CHIN - 0.03
    for v in bm.verts:
        z = v.co.z
        if z < EZ: v.co.z = z + (max(z, zj) - EZ) * (STRETCH - 1) * (1.0 if z >= zj else smooth01(NECK_CUT, zj, z))
    head = _link("Explorer_Head", bm, skin)
    head.data.materials.append(sme.materials[0])
    # its weights: the old skin's nearest few vertices, nearer counting more (the neck's blend into the body kept)
    weights = []
    for v in head.data.vertices:
        acc = {}
        tot = 0.0
        for co, idx, dist in kd.find_n(v.co, 4):
            w0 = 1.0 / max(dist, 1e-4) ** 2; tot += w0
            for g in sme.vertices[idx].groups: acc[gname[g.group]] = acc.get(gname[g.group], 0.0) + g.weight * w0
        weights.append({k: w / tot for k, w in acc.items() if w / tot > 0.002})
    _rigged(head, rig, weights)
    _colours(head, [face_colour(v.co.x, unstretch(v.co.z), P) if v.co.y < 0 else [1, 1, 1, 1] for v in head.data.vertices])
    hbvh = BVHTree.FromObject(head, bpy.context.evaluated_depsgraph_get())
    def surface(x, z, depth_dir=Vector((0, 1, 0))):
        hit = hbvh.ray_cast(Vector((x, -0.3, z)), depth_dir, 0.6)
        return hit[0], hit[1]

    hair_mat = by["Explorer_Hair"].data.materials[0] if "Explorer_Hair" in by else None
    # Wade's beard and the hair under his hat were cards over the old head: grown again from the new one.
    grown = []
    for name, mask, thick in (("Explorer_Beard", beard_mask, 0.0055), ("Explorer_Hair", band_mask, 0.0040)):
        if name not in by or who != "wade": continue
        was = by[name]; mat = was.data.materials[0]
        o = head.copy(); o.data = head.data.copy()
        for coll in head.users_collection: coll.objects.link(o)
        bm = bmesh.new(); bm.from_mesh(o.data); bm.normal_update()
        m = {v: mask(Vector((v.co.x, v.co.y, unstretch(v.co.z)))) for v in bm.verts}
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if min(m[v] for v in f.verts) < 0.02], context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        jit = random.Random(name)
        for v in bm.verts:   # thick in the middle, down to the skin at its edges; a little uneven, as hair is
            v.co += v.normal * (0.0006 + thick * m[v] * (0.8 + 0.4 * jit.random()))
        bm.to_mesh(o.data); bm.free()
        o.data.materials.clear(); o.data.materials.append(mat)
        if o.data.color_attributes: o.data.color_attributes.remove(o.data.color_attributes[0])
        meshes = [x for x in meshes if x is not was]
        bpy.data.objects.remove(was, do_unlink=True)
        o.name = name
        grown.append(o)

    # The old head's faces go (any face reaching above the new head's open edge), and the new head joins the skin:
    # one mesh, its open edge bridged to the neck's.
    bm = bmesh.new(); bm.from_mesh(sme)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z > NECK_CUT
                               and abs(f.calc_center_median().x) < 0.12], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(sme); bm.free()
    _colours(skin, [(1, 1, 1, 1)] * len(sme.vertices))   # (the skin's material now shows vertex colours)
    old = len(sme.vertices)
    with bpy.context.temp_override(active_object=skin, selected_editable_objects=[skin, head], object=skin):
        bpy.ops.object.join()
    seam_ids = set()
    # The body keeps its own (custom) normals; the new head and the seam take their smooth ones.
    if sme.has_custom_normals:
        keep = [Vector(c.vector) for c in sme.corner_normals]
        vn = sme.vertex_normals
        sme.normals_split_custom_set([vn[sme.loops[i].vertex_index].vector if sme.loops[i].vertex_index >= old or sme.loops[i].vertex_index in seam_ids
                                      else keep[i] for i in range(len(sme.loops))])

    parts = list(grown)
    mats = {m.name: m for m in face.data.materials}

    # The eyes: balls in the sockets, their fronts just through the skin.
    r = 0.0118
    bm = bmesh.new()
    cols = []
    eye_objs = []
    for side, mname in ((1, "Explorer_EyeL_Mat"), (-1, "Explorer_EyeR_Mat")):
        p, _ = surface(side * EX, EZ + 0.0075)   # the upper lid: the eyeball's front just behind it
        centre = Vector((side * EX, p.y + 0.0030 + r, EZ))   # (set back: the lids close round it, a little deep-set)
        ebm = bmesh.new()
        bmesh.ops.create_uvsphere(ebm, u_segments=28, v_segments=20, radius=r)
        bmesh.ops.rotate(ebm, verts=ebm.verts[:], cent=Vector(), matrix=Matrix.Rotation(math.radians(90), 4, 'X'))   # poles fore and aft
        bmesh.ops.delete(ebm, geom=[v for v in ebm.verts if v.co.y > r * 0.25], context="VERTS")   # (only the front shows)
        look_in = Matrix.Rotation(math.radians(-3.0 * side), 4, 'Z')   # a touch toward the nose
        bmesh.ops.transform(ebm, verts=ebm.verts[:], matrix=Matrix.Translation(centre) @ look_in)
        o = _link("Explorer_Eye" + ("L" if side > 0 else "R"), ebm, skin)
        m = mats[mname]
        o.data.materials.append(m)
        ec = []
        fwd = (look_in @ Vector((0, -1, 0))).normalized()
        for v in o.data.vertices:
            a = math.acos(max(-1, min(1, (v.co - centre).normalized().dot(fwd))))
            if a < 0.20: ec.append((0.02, 0.02, 0.02, 1))
            elif a < 0.44:
                k = 0.75 + 0.25 * (a - 0.20) / 0.24
                ec.append((P["iris"][0] * k, P["iris"][1] * k, P["iris"][2] * k, 1))
            elif a < 0.47: ec.append((0.05, 0.04, 0.035, 1))   # (the dark ring round the iris)
            else:   # the white: not white (a little warm, greyer toward its edges), in the upper lid's shade at its top
                k = (0.74 - 0.10 * smooth01(0.6, 1.2, a)) * (1 - 0.35 * smooth01(EZ + 0.0015, EZ + 0.0045, v.co.z))
                ec.append((k, k * 0.95, k * 0.88, 1))
        _colours(o, ec)
        _rigged(o, rig)
        eye_objs.append(o)
        if m.use_nodes:
            bs = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
            bs.inputs["Base Color"].default_value = (1, 1, 1, 1); bs.inputs["Roughness"].default_value = 0.25
        m.diffuse_color = (1, 1, 1, 1)
    parts += eye_objs

    # The brows: a strip of hair along each brow ridge, lying on the skin, thicker toward the nose.
    for side, mname in ((1, "Explorer_BrowL_Mat"), (-1, "Explorer_BrowR_Mat")):
        bm = bmesh.new()
        rows = []
        n = 14
        for i in range(n + 1):
            t = i / n
            x = side * (0.012 + 0.040 * t)
            z = EZ + 0.0150 + 0.0030 * math.sin(math.pi * min(1.0, t * 1.25)) - 0.003 * t * t
            w = (0.0085 - 0.0045 * t) * (1.15 if P["age"] else 1.0)
            row = []
            for dz in (-w / 2, w / 2):
                p, nrm = surface(x, z + dz)
                if p is None: p, nrm = Vector((x, -0.1, z + dz)), Vector((0, -1, 0))
                row.append(bm.verts.new(p - Vector((0, 0.0004, 0))))
                row.append(bm.verts.new(p - Vector((0, 0.0004 + 0.0018 * (1 - 0.6 * t), 0))))
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for q in ((a[0], b[0], b[2], a[2]), (a[1], a[3], b[3], b[1]), (a[0], a[1], b[1], b[0]), (a[2], b[2], b[3], a[3])):
                bm.faces.new(q)
        for row in (rows[0], rows[-1]): bm.faces.new((row[0], row[2], row[3], row[1]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        o = _link("Explorer_Brow" + ("L" if side > 0 else "R"), bm, skin)
        m = mats[mname]; o.data.materials.append(m)
        if hair_mat is not None and hair_mat.use_nodes and m.use_nodes:
            hc = next(n for n in hair_mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs["Base Color"].default_value
            bs = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); bs.inputs["Base Color"].default_value = hc
            m.diffuse_color = hc
        _rigged(o, rig)
        parts.append(o)

    # The ears: shells on the sides, rim rolled, a hollow in the middle, tipped back a little.
    bm = bmesh.new()
    for side in (1, -1):
        zc = EZ - 0.020
        hit = hbvh.ray_cast(Vector((0, C.y + 0.012, zc)), Vector((side, 0, 0)), 0.3)
        hx = hit[0].x if hit[0] else side * 0.075
        e = bmesh.new()
        bmesh.ops.create_uvsphere(e, u_segments=20, v_segments=14, radius=1.0)
        s = P["ear"]
        for v in e.verts:
            x, y, z = v.co
            out = x * side                                   # +1 the ear's outer face, away from the head
            hollow = math.exp(-0.5 * ((y / 0.45) ** 2 + (z / 0.5) ** 2))
            v.co = Vector((side * (0.0045 * (out + 1.0) - (0.0045 * hollow if out > 0.3 else 0)),
                           0.019 * y * s, 0.030 * z * s))
            v.co.y += 0.004 * max(0.0, z)                    # the top swept back
        bmesh.ops.transform(e, verts=e.verts[:], matrix=Matrix.Translation(Vector((hx - side * 0.0015, C.y + 0.012, zc)))
                            @ Matrix.Rotation(math.radians(-12 * side), 4, 'Z'))
        tmp = bpy.data.meshes.new("t"); e.to_mesh(tmp); e.free(); bm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    ears = _link("Explorer_Ears", bm, skin)
    ears.data.materials.append(sme.materials[0])
    _colours(ears, [(1.0, 0.93, 0.92, 1)] * len(ears.data.vertices))
    _rigged(ears, rig)
    parts.append(ears)

    meshes = [o for o in meshes if o is not face] + parts
    bpy.data.objects.remove(face, do_unlink=True)
    print("[face kit]", who, "skin with the new head", len(sme.vertices), "verts; eyes, brows, ears made", flush=True)
    return meshes
