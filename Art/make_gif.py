"""make_gif.py - PNG frame sequences -> one side-by-side animated GIF (numpy only: no PIL, no ffmpeg).

Run with Blender's bundled Python:
  blender.exe -b --factory-startup --python Art/make_gif.py -- out.gif [--fps 20] [--scale 0.5]
      [--label "text"]... <dir-or-glob> [<dir-or-glob> ...]
  blender.exe -b --factory-startup --python Art/make_gif.py -- --selftest
Each input (a folder of *.png in name order, or a glob) is one column, left to right; frame i of every
column plays together and a shorter column holds its last frame. Columns are scaled to the tallest
one's height, then --scale applies to the whole picture. --label n names column n (top-left).
"""
import glob, os, struct, sys, tempfile, traceback
import numpy as np

# 5x7 font: 7 rows per glyph, each row one base-32 digit whose 5 bits are the pixels, left = high bit.
FONT_CHARS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -_.,:/()+"
FONT_ROWS = ("EHHVHHH UHHUHHU EHGGGHE SIHHHIS VGGUGGV VGGUGGG EHGNHHF HHHVHHH E44444E 72222IC "
             "HIKOKIH GGGGGGV HRLLHHH HHPLJHH EHHHHHE UHHUGGG EHHHLID UHHUKIH FGGE11U V444444 "
             "HHHHHHE HHHHHA4 HHHLLLA HHA4AHH HHA4444 V1248GV EHJLPHE 4C4444E EH1248V V2421HE "
             "26AIV22 VGU11HE 68GUHHE V124888 EHHEHHE EHHF12C 0000000 000V000 000000V 00000CC "
             "0000C48 0CC0CC0 01248G0 2488842 8422248 044V440").split()
assert len(FONT_CHARS) == len(FONT_ROWS)
FONT = dict(zip(FONT_CHARS, FONT_ROWS))


def text_mask(text, s):
    m = np.zeros((7, 6 * len(text)), bool)
    for i, ch in enumerate(text.upper()):
        for r, d in enumerate(FONT.get(ch, FONT[' '])):  # unknown characters draw as a space
            v = int(d, 32)
            m[r, 6 * i:6 * i + 5] = [(v >> (4 - b)) & 1 for b in range(5)]
    return m.repeat(s, 0).repeat(s, 1)


def draw_label(img, text, x, y, s):
    """White text with a 1-pixel black outline, clipped to img (a view of one column)."""
    m = np.pad(text_mask(text, s), 1)
    o = m.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            o |= np.roll(np.roll(m, dy, 0), dx, 1)
    h, w = min(m.shape[0], img.shape[0] - y), min(m.shape[1], img.shape[1] - x)
    if h <= 0 or w <= 0:
        return
    region = img[y:y + h, x:x + w]
    region[o[:h, :w]] = 0
    region[m[:h, :w]] = 255


def load_png(path):
    import bpy
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    linear = img.is_float or img.colorspace_settings.name != 'sRGB'  # float buffers (16-bit PNG) are linear
    bpy.data.images.remove(img)
    px = px.reshape(h, w, 4)[::-1]  # Blender rows are bottom-up
    rgb = px[..., :3] * px[..., 3:]  # straight alpha over black
    if linear:
        rgb = np.clip(rgb, 0, None)
        rgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - 0.055)
    return (np.clip(rgb, 0, 1) * 255 + 0.5).astype(np.uint8)


def resize(a, h, w):
    # shortcut: nearest neighbour; switch to box filtering if downscaled GIFs shimmer too much
    ys = np.minimum(((np.arange(h) + 0.5) * a.shape[0] / h).astype(int), a.shape[0] - 1)
    xs = np.minimum(((np.arange(w) + 0.5) * a.shape[1] / w).astype(int), a.shape[1] - 1)
    return a[ys][:, xs]


def median_cut(px, n):
    boxes, rng = [px], [int(np.ptp(px, 0).max())]
    while len(boxes) < n:
        i = int(np.argmax(rng))
        if rng[i] == 0:
            break  # every box is a single colour
        b = boxes.pop(i)
        rng.pop(i)
        b = b[np.argsort(b[:, int(np.ptp(b, 0).argmax())], kind='stable')]
        for half in (b[:len(b) // 2], b[len(b) // 2:]):
            boxes.append(half)
            rng.append(int(np.ptp(half, 0).max()) if len(half) > 1 else 0)
    return np.array([b.mean(0) for b in boxes])


def to_indices(frame, pal, chunk=1 << 15):
    p = pal.astype(np.float32)
    c2 = (p * p).sum(1)
    flat = frame.reshape(-1, 3).astype(np.float32)
    out = np.empty(len(flat), np.uint8)
    for s in range(0, len(flat), chunk):  # |x-c|^2 = |x|^2 - 2x.c + |c|^2, and |x|^2 doesn't change the argmin
        out[s:s + chunk] = np.argmin(c2 - 2 * flat[s:s + chunk] @ p.T, 1)
    return out


def lzw_encode(ix, mcs=8):
    clear, eoi = 1 << mcs, (1 << mcs) + 1
    out, acc, nacc = bytearray(), 0, 0
    table, nxt, size = {}, eoi + 1, mcs + 1

    def put(code):
        nonlocal acc, nacc
        acc |= code << nacc
        nacc += size
        while nacc >= 8:
            out.append(acc & 255)
            acc >>= 8
            nacc -= 8

    data = ix.tobytes()
    put(clear)
    prefix = data[0]
    for b in data[1:]:
        key = prefix << 8 | b
        code = table.get(key)
        if code is not None:
            prefix = code
            continue
        put(prefix)
        if nxt < 4096:
            table[key] = nxt
            nxt += 1
            if nxt > 1 << size and size < 12:  # the decoder grows one code later than we add
                size += 1
        else:
            put(clear)
            table, nxt, size = {}, eoi + 1, mcs + 1
        prefix = b
    put(prefix)
    put(eoi)
    if nacc:
        out.append(acc & 255)
    return bytes(out)


def lzw_decode(data, mcs=8):
    clear, eoi = 1 << mcs, (1 << mcs) + 1
    pos, acc, nacc, size, table, prev, out = 0, 0, 0, mcs + 1, None, None, bytearray()
    while True:
        while nacc < size:
            acc |= data[pos] << nacc
            pos += 1
            nacc += 8
        code = acc & ((1 << size) - 1)
        acc >>= size
        nacc -= size
        if code == clear:
            table, size, prev = [bytes([i]) for i in range(clear)] + [b'', b''], mcs + 1, None
            continue
        if code == eoi:
            return bytes(out)
        assert code < len(table) or (code == len(table) and prev is not None), 'bad LZW code'
        entry = table[code] if code < len(table) else prev + prev[:1]
        out += entry
        if prev is not None:
            if len(table) < 4096:
                table.append(prev + entry[:1])
            if len(table) == 1 << size and size < 12:
                size += 1
        prev = entry


def write_gif(path, frames, fps):
    h, w = frames[0].shape[:2]
    step = max(1, len(frames) * h * w // 300000)  # palette from ~300k pixels sampled over all frames
    sample = np.concatenate([f.reshape(-1, 3)[::step] for f in frames])
    pal = np.vstack([median_cut(sample, 254), [[0, 0, 0], [255, 255, 255]]])  # exact black/white for labels
    pal = np.vstack([pal, np.zeros((256 - len(pal), 3))]).round().clip(0, 255).astype(np.uint8)
    idx = [to_indices(f, pal) for f in frames]
    delay = max(2, round(100 / fps))  # centiseconds; browsers slow down anything under 2
    out = bytearray(b'GIF89a' + struct.pack('<HHBBB', w, h, 0xF7, 0, 0) + pal.tobytes())
    out += b'\x21\xff\x0bNETSCAPE2.0\x03\x01\x00\x00\x00'  # loop forever
    for ix in idx:
        out += b'\x21\xf9\x04\x00' + struct.pack('<H', delay) + b'\x00\x00'
        out += b'\x2c' + struct.pack('<HHHHB', 0, 0, w, h, 0) + b'\x08'
        data = lzw_encode(ix)
        for s in range(0, len(data), 255):
            out += bytes([len(data[s:s + 255])]) + data[s:s + 255]
        out += b'\x00'
    out += b';'
    with open(path, 'wb') as f:
        f.write(out)
    return pal, idx


def read_gif_indices(path):
    """Minimal reader for GIFs written above (global palette only): list of decoded index strings."""
    d = open(path, 'rb').read()
    assert d[:6] == b'GIF89a'
    pos, frames = 13 + 768, []
    while d[pos] != 0x3B:
        image = d[pos] == 0x2C
        mcs = d[pos + 10] if image else 0
        pos += 11 if image else 2  # image descriptor + LZW code size byte, or extension introducer + label
        blob = bytearray()
        while d[pos]:
            blob += d[pos + 1:pos + 1 + d[pos]]
            pos += 1 + d[pos]
        pos += 1
        if image:
            frames.append(lzw_decode(blob, mcs))
    return frames


def selftest():
    y, x = np.mgrid[0:32, 0:32]
    frames = [np.stack([x * 8, y * 8, np.full_like(x, k * 100)], -1).astype(np.uint8) for k in range(3)]
    path = os.path.join(tempfile.gettempdir(), 'make_gif_selftest.gif')
    _, idx = write_gif(path, frames, 10)
    got = read_gif_indices(path)
    assert len(got) == 3 and all(g == i.tobytes() for g, i in zip(got, idx)), 'GIF round trip failed'
    # random noise fills the 4096-code table many times over; a long run grows codes to 12 bits
    rnd = np.concatenate([np.random.default_rng(0).integers(0, 256, 90000), np.zeros(100000, int)])
    rnd = rnd.astype(np.uint8)
    assert lzw_decode(lzw_encode(rnd)) == rnd.tobytes(), 'LZW round trip failed'
    print('selftest ok')


def main(args):
    if '--selftest' in args:
        return selftest()
    out, fps, scale, labels, inputs, crops = None, 20.0, 1.0, [], [], {}
    it = iter(args)
    for a in it:
        if a == '--fps':
            fps = float(next(it))
        elif a == '--scale':
            scale = float(next(it))
        elif a == '--label':
            labels.append(next(it))
        elif a == '--crop':   # x,y,w,h in pixels (top-left origin) for the next column
            crops[len(inputs)] = [int(v) for v in next(it).split(',')]
        elif out is None:
            out = a
        else:
            inputs.append(a)
    if not out or not inputs:
        sys.exit(__doc__)
    cols = []
    for inp in inputs:
        paths = sorted(glob.glob(os.path.join(inp, '*.png') if os.path.isdir(inp) else inp))
        if not paths:
            sys.exit(f'make_gif: no PNGs in {inp}')
        frames_in = [load_png(p) for p in paths]
        if len(cols) in crops:
            x, y, w, h = crops[len(cols)]
            frames_in = [fr[y:y + h, x:x + w] for fr in frames_in]
        cols.append(frames_in)
    H = max(c[0].shape[0] for c in cols)
    widths = [round(c[0].shape[1] * H / c[0].shape[0]) for c in cols]
    cols = [[resize(f, H, cw) for f in c] for c, cw in zip(cols, widths)]
    W = sum(widths)
    oh, ow = max(1, round(H * scale)), max(1, round(W * scale))
    x0 = [round(x * ow / W) for x in np.cumsum([0] + widths)]
    s = max(1, oh // 240)  # label pixel size
    n = max(len(c) for c in cols)
    frames = []
    for i in range(n):
        f = resize(np.concatenate([c[min(i, len(c) - 1)] for c in cols], 1), oh, ow)
        for k, text in enumerate(labels[:len(cols)]):
            draw_label(f[:, x0[k]:x0[k + 1]], text, 2, 2, s)
        frames.append(f)
    write_gif(out, frames, fps)
    print(f'make_gif: wrote {out} ({n} frames, {ow}x{oh})')


if __name__ == '__main__':
    try:
        main(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    except Exception:
        traceback.print_exc()
        sys.exit(1)
