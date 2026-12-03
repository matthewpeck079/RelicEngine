# CZ 75 reference: flip so the muzzle points right (like the AK's reference), halve, and build a filled silhouette
# mask: gun = darker than the white backdrop; enclosed light specks (highlights) are filled, the trigger-guard opening
# and anything else connected to the border stays open. Writes cz_ref.png (RGBA, alpha = mask) + a column profile.
# Run: blender -b --python prep_cz.py -- <in.jpg> <out dir>
import bpy, sys, os
import numpy as np
a = sys.argv[sys.argv.index("--") + 1:]
img = bpy.data.images.load(a[0]); W, H = img.size
px = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[::-1, ::-1, :3]   # top-down, mirrored
px = px[: H // 2 * 2, : W // 2 * 2].reshape(H // 2, 2, W // 2, 2, 3).mean((1, 3))
H, W = px.shape[:2]
lum = px.mean(-1)
sat = px.max(-1) - px.min(-1)
gun = (lum < 0.38) | ((lum < 0.85) & (sat > 0.12))   # the backdrop's shadow is mid, unsaturated grey
# background = non-gun pixels connected to the image border (iterative flood fill on a boolean grid)
bg = np.zeros_like(gun)
bg[0, :] = ~gun[0, :]; bg[-1, :] = ~gun[-1, :]; bg[:, 0] = ~gun[:, 0]; bg[:, -1] = ~gun[:, -1]
free = ~gun
for _ in range(4000):
    g = bg.copy()
    g[1:, :] |= bg[:-1, :]; g[:-1, :] |= bg[1:, :]; g[:, 1:] |= bg[:, :-1]; g[:, :-1] |= bg[:, 1:]
    g &= free
    if (g == bg).all(): break
    bg = g
mask = ~bg
# big enclosed openings (the trigger guard) stay open: erode the enclosed light pixels so specks vanish, then grow the
# survivors back inside them
enc = mask & ~gun
def erode(m):
    e = m.copy()
    e[1:, :] &= m[:-1, :]; e[:-1, :] &= m[1:, :]; e[:, 1:] &= m[:, :-1]; e[:, :-1] &= m[:, 1:]
    return e
seed = enc
for _ in range(8): seed = erode(seed)
for _ in range(400):
    g = seed.copy()
    g[1:, :] |= seed[:-1, :]; g[:-1, :] |= seed[1:, :]; g[:, 1:] |= seed[:, :-1]; g[:, :-1] |= seed[:, 1:]
    g &= enc
    if (g == seed).all(): break
    seed = g
# only the trigger guard is a real opening; other survivors (the polished safety lever's glare) are metal
keep = np.zeros_like(seed); keep[430, 740] = seed[430, 740]
for _ in range(1000):
    g = keep.copy()
    g[1:, :] |= keep[:-1, :]; g[:-1, :] |= keep[1:, :]; g[:, 1:] |= keep[:, :-1]; g[:, :-1] |= keep[:, 1:]
    g &= seed
    if (g == keep).all(): break
    keep = g
assert keep.any(), "trigger guard opening not found at (430, 740)"
seed = keep
print("[cz] openings px", int(seed.sum()), "specks filled px", int((enc & ~seed).sum()))
mask &= ~seed
# the polished backstrap ribs glare white and leave short vertical gaps open to the border: fill column gaps < 30 px
for u in range(W):
    v = np.where(mask[:, u])[0]
    if len(v) < 2: continue
    for p, q in zip(v[:-1], v[1:]):
        if 1 < q - p < 30: mask[p:q, u] = True
# the soft shadow under the gun on the backdrop: mid-grey and unsaturated below the gun -> drop thin grey rims
print("[cz] size", W, H, "mask px", int(mask.sum()))
out = bpy.data.images.new("cz_ref", W, H, alpha=True)
rgba = np.ones((H, W, 4), np.float32); rgba[..., :3] = px; rgba[..., 3] = mask
out.pixels[:] = rgba[::-1].ravel()
out.filepath_raw = os.path.join(a[1], "cz_ref.png"); out.file_format = "PNG"; out.save()
mask[75:156, 245:462] = True   # slide serrations: glaring ridges open to the top border, but the slide is solid there
rgba[..., 3] = mask; out.pixels[:] = rgba[::-1].ravel(); out.save()
mv = bpy.data.images.new("cz_mask", W, H)
mrgb = np.ones((H, W, 4), np.float32); mrgb[mask, :3] = 0
mv.pixels[:] = mrgb[::-1].ravel(); mv.filepath_raw = os.path.join(a[1], "cz_mask_view.png"); mv.file_format = "PNG"; mv.save()
cols = np.where(mask.any(0))[0]; rows = np.where(mask.any(1))[0]
print("[cz] extent u", cols.min(), cols.max(), "v", rows.min(), rows.max())
def runs(col):
    v = np.where(col)[0]
    if not len(v): return []
    br = np.where(np.diff(v) > 1)[0]
    s = np.r_[v[0], v[br + 1]]; e = np.r_[v[br], v[-1]]
    return [(int(x), int(y)) for x, y in zip(s, e) if y - x >= 1]
for u in range(int(cols.min()), int(cols.max()) + 1, 25):
    print("[cz] u", u, runs(mask[:, u]))
