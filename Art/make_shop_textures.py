# The corner shop's textures (matthew: "The shop looks ai bro fix it"). Plain Python with Pillow (built with libraqm,
# for the Persian) and numpy, no Blender: writes Art/shop_textures/*.png, which Art/build_shop.py (Blender) puts on the
# shop's models.
#
#   py -m pip install pillow numpy        (Pillow's Windows wheels shape Persian text out of the box)
#   py Art/make_shop_textures.py
#
# What reads as "made by a computer" in the old shop: rainbow boxes, a chessboard floor, nothing printed on anything. A
# real neighbourhood baqali in 1980s Tehran: goods in two-colour print with Persian on them (made-up brands, real words),
# offset printing a little off register, faded where the sun reached, dusty on top, price tickets written by hand;
# mosaic-chip terrazzo floor tiles, a band of white glazed tiles, shelving in chipped enamel paint, the "no credit given"
# sign over the till and a coupon notice taped up. Everything deterministic (fixed seeds), so a rerun gives the same files.
#
#   atlas.png / atlas_n.png      2048 px: 8 x 8 cells of 256 px, the labels, prints and plain surfaces (fruit, glass, tin)
#   steel / pegboard / wood / formica / terrazzo / walltile (+ _n)    tiling surfaces (repeat), with normal maps
#   signs.png                    1024 px: the hand-painted sign, the coupon notice, a calendar, an advert, a soda poster
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'shop_textures')
FONT_DIRS = ['/usr/share/fonts/truetype/noto', 'C:/Windows/Fonts', os.path.join(HERE, 'fonts')]


def font(name, size):
    """A font with Persian in it: Noto Naskh / Kufi Arabic (OFL), else Windows' Tahoma (it has Persian)."""
    for d in FONT_DIRS:
        for n in (name, 'tahoma.ttf' if 'Bold' not in name else 'tahomabd.ttf'):
            p = os.path.join(d, n)
            if os.path.exists(p):
                return ImageFont.truetype(p, size, layout_engine=ImageFont.Layout.RAQM)
    sys.exit(f'no font with Persian: {name} (apt install fonts-noto-core, or put it in Art/fonts)')


NASKH, NASKH_B, KUFI_B, SANS_B = 'NotoNaskhArabic-Regular.ttf', 'NotoNaskhArabic-Bold.ttf', 'NotoKufiArabic-Bold.ttf', 'NotoSansArabic-Bold.ttf'
FA = str.maketrans('0123456789', '۰۱۲۳۴۵۶۷۸۹')
def fa(s): return str(s).translate(FA)


# ---------------------------------------------------------------- noise (tiling: shaped white noise through an FFT)
def tnoise(rng, n, scale, power=2.0):
    """Tiling noise in 0..1, size n, features about n/scale px across."""
    w = rng.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None]; fx = np.fft.fftfreq(n)[None, :]
    f = np.sqrt(fx * fx + fy * fy) * n / scale
    filt = 1.0 / (1.0 + f ** power)
    r = np.real(np.fft.ifft2(np.fft.fft2(w) * filt))
    r -= r.min(); r /= max(r.max(), 1e-9)
    return r


def normal_from_height(h, strength):
    """A tangent-space normal map (OpenGL: green up) from a height field 0..1 (wraps at the edges)."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    n = np.dstack([-dx, dy, np.ones_like(h)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return Image.fromarray(((n * 0.5 + 0.5) * 255).clip(0, 255).astype(np.uint8), 'RGB')


def to_img(a):
    return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8), 'RGB')


def hexc(h): h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
def arr(c): return np.array(hexc(c) if isinstance(c, str) else c, float) / 255.0


def save(img, name):
    img.save(os.path.join(OUT, name), optimize=True)
    print('[shop tex]', name, img.size, flush=True)


# ---------------------------------------------------------------- tiling surfaces
def steel(n=1024):
    """Shelving enamel: a pale grey-green paint, orange peel, worn to grey primer and rusty steel at chips and scrapes."""
    rng = np.random.default_rng(11)
    base = arr('a9b4a2')
    peel = tnoise(rng, n, 180, 1.6); big = tnoise(rng, n, 4, 2.2); mid = tnoise(rng, n, 24, 2.0)
    chips = tnoise(rng, n, 40, 2.6)
    col = base[None, None, :] * (0.93 + 0.1 * big[..., None] + 0.04 * (peel[..., None] - 0.5))
    grime = np.clip((mid - 0.55) * 2.2, 0, 1)[..., None]
    col = col * (1 - 0.28 * grime) + arr('5d564a') * 0.28 * grime
    chip = chips > 0.86
    primer = (chips > 0.83) & ~chip
    col[primer] = arr('8d8c84') * (0.9 + 0.2 * big[primer][:, None])
    col[chip] = arr('5a3a24') * (0.75 + 0.5 * mid[chip][:, None])            # rust where the paint's off
    # scratches: thin bright lines, mostly along (handled goods slide along shelves)
    img = to_img(col); d = ImageDraw.Draw(img); r = random.Random(5)
    for _ in range(140):
        x, y = r.uniform(0, n), r.uniform(0, n); L = r.uniform(20, 160); a = r.gauss(0, 0.15)
        for ox in (-n, 0, n):
            d.line([(x + ox, y), (x + ox + L * math.cos(a), y + L * math.sin(a))], fill=(150, 150, 142), width=1)
    h = 0.5 * peel * 0.15 + 0.4 * np.where(chip, -0.8, 0.0) + np.where(primer, -0.3, 0.0)
    h = np.array(Image.fromarray(((h - h.min()) / (np.ptp(h) + 1e-9) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2)), float) / 255
    save(img, 'steel.png'); save(normal_from_height(h, 6.0), 'steel_n.png')


def pegboard(n=512):
    """Perforated hardboard backing (25 mm holes pitch, one tile = 0.5 m), painted the same green-grey, grubby."""
    rng = np.random.default_rng(12)
    k = 20; p = n / k
    yy, xx = np.mgrid[0:n, 0:n]
    dx = (xx % p) - p / 2; dy = (yy % p) - p / 2
    hole = np.hypot(dx, dy) < p * 0.17
    big = tnoise(rng, n, 3, 2.2); fine = tnoise(rng, n, 120, 1.4)
    col = arr('9aa596')[None, None, :] * (0.88 + 0.16 * big[..., None] + 0.05 * (fine[..., None] - 0.5))
    col[hole] = arr('1c1a17')
    h = np.where(hole, 0.0, 1.0)
    h = np.array(Image.fromarray((h * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.0)), float) / 255
    save(to_img(col), 'pegboard.png'); save(normal_from_height(h, 3.0), 'pegboard_n.png')


def wood(n=1024):
    """Planks of cheap pine under old brown varnish (the counter's front, the bread rack, the fruit stand): grain along v,
    four boards to the tile (one tile = 0.6 m), kicked and scuffed low down, the varnish worn pale at the edges."""
    rng = np.random.default_rng(13)
    yy, xx = np.mgrid[0:n, 0:n].astype(float)
    boards = 4; bw = n / boards
    b = (xx // bw).astype(int)
    warp = tnoise(rng, n, 1.5, 2.6) * 30 + tnoise(rng, n, 5, 2.4) * 4
    grain = np.zeros((n, n))
    for i in range(boards):
        r = random.Random(i * 7 + 1)
        ph = r.uniform(0, 6.28); f = r.uniform(0.16, 0.26)
        m = b == i
        grain[m] = (np.sin((xx[m] + warp[m]) * f + ph + 0.002 * yy[m]) * 0.5 + 0.5)
    grain = grain ** 6                                                         # thin dark lines of late wood
    streak = tnoise(rng, n, 60, 1.6)
    streak = np.repeat(streak[:1, :], n, axis=0) * 0.6 + tnoise(rng, n, 8, 2.0) * 0.4   # long streaks down each board
    fine = tnoise(rng, n, 200, 1.2) * 0.5 + streak * 0.5
    knots = tnoise(rng, n, 10, 3.0) > 0.9
    tone = np.array([0.0, 0.03, -0.04, 0.02])[b]
    base = arr('6b4528')
    col = base[None, None, :] * (0.95 + tone[..., None] - 0.25 * grain[..., None] + 0.22 * (fine[..., None] - 0.5))
    col[knots] *= 0.55
    seam = (xx % bw) < 2.5
    col[seam] = arr('22160c')
    wear = np.clip((tnoise(rng, n, 14, 2.0) - 0.62) * 3, 0, 1)[..., None]
    col = col * (1 - 0.5 * wear) + arr('a68a63') * 0.5 * wear                 # varnish rubbed through
    h = 0.3 * grain + 0.1 * fine - np.where(seam, 0.6, 0.0)
    h = (h - h.min()) / (np.ptp(h) + 1e-9)
    save(to_img(col), 'wood.png'); save(normal_from_height(h, 3.0), 'wood_n.png')


def formica(n=512):
    """The counter top: a pale speckled laminate, worn grey through the pattern where the money and the goods go across."""
    rng = np.random.default_rng(14)
    speck = rng.random((n, n))
    big = tnoise(rng, n, 3, 2.0)
    col = arr('d9cfb8')[None, None, :] * (0.95 + 0.08 * big[..., None])
    col[speck > 0.985] = arr('8a7a62'); col[speck < 0.012] = arr('5e6a6a')
    wear = np.clip((tnoise(rng, n, 5, 2.4) - 0.6) * 2.5, 0, 1)[..., None]
    col = col * (1 - 0.35 * wear) + arr('b5ab98') * 0.35 * wear
    save(to_img(col), 'formica.png')


def terrazzo(n=1024):
    """Mosaic-chip terrazzo tiles (Tehran's 'mozaik'), 40 cm, two to a tile of the texture (0.8 m): marble chips in grey
    cement, dark grout, a few tiles cracked or off-shade, scuffed paths, grime along the grout."""
    rng = np.random.default_rng(15); r = random.Random(15)
    s = n // 2
    img = Image.new('RGB', (n, n)); d = ImageDraw.Draw(img)
    cement = [hexc('b9b2a3'), hexc('aea898'), hexc('c1b9a8'), hexc('b3ab9a')]
    for ty in range(2):
        for tx in range(2):
            c = cement[ty * 2 + tx]
            d.rectangle([tx * s, ty * s, tx * s + s - 1, ty * s + s - 1], fill=c)
    chipcols = [hexc(h) for h in ('e8e2d4', 'd6cdb8', '8b8378', '5d564d', '9b6e4c', 'c7a27a', 'efe9dd', '3f3a35', 'a99a86')]
    for _ in range(9000):
        x, y = r.uniform(0, n), r.uniform(0, n); rad = r.choice((1.5, 2, 2.5, 3, 4, 5, 7, 9))
        pts = [(x + rad * math.cos(a) * r.uniform(0.6, 1.3), y + rad * math.sin(a) * r.uniform(0.6, 1.3)) for a in np.linspace(0, 6.28, r.randint(4, 7), endpoint=False)]
        d.polygon(pts, fill=r.choice(chipcols))
    a = np.array(img, float) / 255
    yy, xx = np.mgrid[0:n, 0:n]
    grout = ((xx % s) < 3) | ((xx % s) > s - 3) | ((yy % s) < 3) | ((yy % s) > s - 3)
    near = ((xx % s) < 14) | ((xx % s) > s - 14) | ((yy % s) < 14) | ((yy % s) > s - 14)
    a[grout] = arr('4a453d')
    grime = tnoise(rng, n, 10, 1.8)
    a *= (0.86 + 0.14 * grime[..., None])
    a[near & ~grout] *= 0.9
    scuff = np.clip((tnoise(rng, n, 3, 2.4) - 0.45) * 1.5, 0, 1)[..., None]
    a = a * (1 - 0.2 * scuff) + arr('8c857a') * 0.2 * scuff                   # worn paths, dull
    img = to_img(a); d = ImageDraw.Draw(img)
    for _ in range(3):                                                         # cracks
        x, y = r.uniform(30, n - 30), r.uniform(30, n - 30); pts = [(x, y)]
        for _ in range(12):
            x += r.uniform(-14, 14); y += r.uniform(-14, 14); pts.append((x, y))
        d.line(pts, fill=(60, 55, 48), width=1)
    h = np.where(grout, 0.0, 1.0)
    h = np.array(Image.fromarray((h * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.5)), float) / 255
    h = h * 0.9 + 0.1 * tnoise(rng, n, 300, 1.0)
    save(img, 'terrazzo.png'); save(normal_from_height(h, 2.5), 'terrazzo_n.png')


def walltile(n=512):
    """The waist-high band of glazed tiles: 15 cm, off-white, four to the tile of the texture (0.6 m), grey grout gone
    dirty, the odd one cracked or a different white, chipped corners."""
    rng = np.random.default_rng(16); r = random.Random(16)
    k = 4; s = n // k
    a = np.zeros((n, n, 3))
    for j in range(k):
        for i in range(k):
            c = arr(r.choice(('e9e5da', 'e6e2d6', 'ece8de', 'dfdacb', 'e9e5da')))
            a[j * s:(j + 1) * s, i * s:(i + 1) * s] = c
    big = tnoise(rng, n, 2, 2.0); fine = tnoise(rng, n, 60, 1.5)
    a *= (0.92 + 0.1 * big[..., None] + 0.03 * fine[..., None])
    yy, xx = np.mgrid[0:n, 0:n]
    grout = ((xx % s) < 2) | ((xx % s) > s - 3) | ((yy % s) < 2) | ((yy % s) > s - 3)
    a[grout] = arr('8e877a') * (0.8 + 0.3 * fine[grout][:, None])
    dirt = np.clip((yy / n) ** 3, 0, 1)[..., None] * 0.0
    img = to_img(a * (1 - dirt)); d = ImageDraw.Draw(img)
    for _ in range(2):
        x, y = r.uniform(10, n - 10), r.uniform(10, n - 10); pts = [(x, y)]
        for _ in range(8): x += r.uniform(-10, 10); y += r.uniform(-10, 10); pts.append((x, y))
        d.line(pts, fill=(120, 116, 106), width=1)
    h = np.where(grout, 0.0, 1.0)
    h = np.array(Image.fromarray((h * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2.0)), float) / 255
    save(img, 'walltile.png'); save(normal_from_height(h, 3.0), 'walltile_n.png')


# ---------------------------------------------------------------- the atlas: labels, prints and plain surfaces
S = 512          # a cell drawn at 2x, scaled down to 256 for the 2048 atlas
GRID = 8

# Made-up brands in plain Persian words (none of them a real brand of the time), the product named as on real packets.
LABELS = {
    # name: (kind, background, ink, second ink, brand, product, line under, picture)
    'can_tomato':   ('can', 'b8322a', 'f4e7c8', '2f6b2a', 'ستاره', 'رب گوجه فرنگی', 'وزن خالص ۸۰۰ گرم', 'tomato'),
    'can_tuna':     ('can', 'eef0ea', '1f4f8a', 'c43c2c', 'نسیم', 'کنسرو ماهی تن', 'در روغن گیاهی', 'fish'),
    'can_beans':    ('can', 'e4c23a', '2d5a2a', 'a8321e', 'کوهسار', 'خوراک لوبیا', 'با سس گوجه فرنگی', 'beans'),
    'can_peas':     ('can', '3f7a3a', 'f2ecd2', 'e2c13a', 'البرز', 'نخود فرنگی', 'کنسرو سبزیجات', 'peas'),
    'can_compote':  ('can', 'e88a2c', 'fbf2dc', '7a2a1a', 'زرین', 'کمپوت گیلاس', 'شیرین و خوشمزه', 'cherry'),
    'can_milk':     ('can', 'f2f0e8', '2a5aa0', 'e0b030', 'مینو', 'شیر خشک', 'مخصوص خانواده', 'drop'),
    'box_tea':      ('box', 'a8241e', 'e8c56a', 'f6ead0', 'آفتاب', 'چای ایرانی', 'معطر و خوش رنگ  ۵۰۰ گرم', 'cup'),
    'box_sugar':    ('box', 'f4f2ec', '2b58a8', 'c8302a', 'مینو', 'قند', 'یک کیلوگرم', 'cubes'),
    'box_soap_pw':  ('box', 'f08a24', '1d4e9a', 'ffffff', 'پرستو', 'پودر لباسشویی', 'سفید کننده قوی', 'bubbles'),
    'box_soap_pw2': ('box', '2a66b8', 'ffffff', 'e8d03a', 'زرین', 'پودر رختشویی', 'برای شستشوی دستی', 'bubbles'),
    'pk_biscuit':   ('box', 'e8c43a', '6a3a1e', 'c43a2a', 'بهار', 'بیسکویت', 'ساقه طلایی', 'wheat'),
    'pk_wafer':     ('box', 'e89ab4', '5a2a1e', 'f6ecd8', 'شادی', 'ویفر کاکائویی', 'تازه و ترد', 'star'),
    'pk_macaroni':  ('box', 'f2d24a', '1f468e', 'c42e26', 'البرز', 'ماکارونی', 'از بهترین گندم', 'wheat'),
    'box_matches':  ('box', 'c42a22', 'f2d43a', '1a1a1a', 'ستاره', 'کبریت', 'ایمنی', 'star'),
    'box_soap':     ('box', '5fa05a', 'ffffff', '2a4a2a', 'یاس', 'صابون', 'معطر  ۱۲۰ گرم', 'flower'),
    'box_salt':     ('box', 'f4f4ee', '2a4f9a', '2a4f9a', 'دریا', 'نمک', 'تصفیه شده', 'drop'),
    'bag_rice':     ('bag', 'efe9d6', '2a6a32', 'c8302a', 'شالیزار', 'برنج', 'دانه بلند  ۱۰ کیلو', 'wheat'),
    'bag_lentil':   ('bag', 'e0904a', '5a2a12', 'f4ead0', 'کوهسار', 'عدس', 'درجه یک', 'beans'),
    'cig_red':      ('cig', 'f4f0e6', 'b42a24', 'c8a24a', 'پرواز', 'سیگار', 'بیست نخ', 'band'),
    'cig_blue':     ('cig', 'f4f0e6', '1f3f84', 'b8b8b0', 'کاروان', 'سیگار', 'بیست نخ', 'band'),
    'cig_brown':    ('cig', '6a3e22', 'e2c06a', 'f4e8cc', 'سپیده', 'سیگار', 'بیست نخ', 'band'),
    'cig_green':    ('cig', 'e8e4d4', '2a6a3a', 'b42a24', 'گلشن', 'سیگار', 'بیست نخ', 'band'),
    'btl_cola':     ('bottle', 'c42a26', 'ffffff', 'f2d23a', 'شادی', 'نوشابه', 'نوشابه گازدار', 'wave'),
    'btl_orange':   ('bottle', 'f08a1e', 'ffffff', '1f4f8a', 'شادی', 'نوشابه پرتقالی', 'گازدار', 'wave'),
    'btl_doogh':    ('bottle', 'f4f4ec', '2a7a3a', 'c43a2a', 'مینو', 'دوغ', 'گازدار با نعناع', 'leaf'),
    'btl_malt':     ('bottle', '1e2a56', 'e8c56a', 'ffffff', 'زرین', 'ماءالشعیر', 'بدون الکل', 'wheat'),
    'tin_oil':      ('tin', 'ecd03a', '2a6a2a', 'c42e26', 'زرین', 'روغن نباتی جامد', 'خالص  ۵ کیلوگرم', 'sun'),
    'tin_oil2':     ('tin', '2f7a3a', 'f2e4a0', 'ffffff', 'آفتاب', 'روغن مایع', 'گیاهی  ۱۶ لیتر', 'sun'),
    'jar_pickle':   ('jar', 'f2eedc', '2a6a32', 'c4302a', 'بهار', 'ترشی مخلوط', 'خانگی', 'leaf'),
    'jar_jam':      ('jar', 'f6ecd0', '8a1e2a', '2a5a2a', 'شادی', 'مربای آلبالو', 'خالص', 'cherry'),
    'card_a':       ('carton', 'a5804f', '2a2018', '8a2a1e', 'زرین', 'روغن نباتی', 'شکستنی  این طرف بالا', 'arrows'),
    'card_b':       ('carton', '9c7a4c', '1e1a18', '1e1a18', 'شادی', 'نوشابه  ۲۴ عدد', 'حمل با احتیاط', 'arrows'),
}
SWATCHES = ['tin_top', 'aluminium', 'glass_green', 'glass_brown', 'glass_clear', 'cap_red', 'orange', 'pomegranate',
            'apple_red', 'apple_green', 'potato', 'onion', 'tomato', 'eggplant', 'cucumber', 'sangak', 'lavash', 'jute',
            'rice', 'lentils', 'rubber', 'enamel', 'chrome', 'dark', 'crate_red', 'crate_green', 'paper', 'cardboard',
            'scale_dial', 'till', 'sweets', 'eggs']
ORDER = list(LABELS) + SWATCHES
assert len(ORDER) <= GRID * GRID, len(ORDER)


def cell_of(name):
    i = ORDER.index(name)
    return i % GRID, i // GRID


def shape_picture(d, kind, cx, cy, s, ink, ink2, r):
    """The packet's picture, flat in the inks it's printed in (period offset print: two or three colours, no shading)."""
    if kind == 'tomato':
        for ox, oy, rr in ((-0.35, 0.1, 0.55), (0.35, 0.15, 0.45), (0, -0.15, 0.6)):
            d.ellipse([cx + (ox - rr) * s, cy + (oy - rr) * s * 0.9, cx + (ox + rr) * s, cy + (oy + rr) * s * 0.9], fill=ink, outline=ink2, width=max(2, int(s * 0.04)))
        d.polygon([(cx, cy - 0.7 * s), (cx - 0.25 * s, cy - 0.95 * s), (cx + 0.05 * s, cy - 0.8 * s), (cx + 0.3 * s, cy - 1.0 * s)], fill=ink2)
    elif kind == 'fish':
        d.ellipse([cx - 0.8 * s, cy - 0.32 * s, cx + 0.45 * s, cy + 0.32 * s], fill=ink)
        d.polygon([(cx + 0.35 * s, cy), (cx + 0.85 * s, cy - 0.38 * s), (cx + 0.85 * s, cy + 0.38 * s)], fill=ink)
        d.ellipse([cx - 0.6 * s, cy - 0.1 * s, cx - 0.48 * s, cy + 0.02 * s], fill=ink2)
    elif kind in ('beans', 'peas'):
        for i in range(9):
            a = i * 0.7; rr = 0.45 * s * (0.4 + 0.6 * (i % 3) / 2)
            x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr * 0.7
            d.ellipse([x - 0.18 * s, y - 0.12 * s, x + 0.18 * s, y + 0.12 * s] if kind == 'beans' else [x - 0.15 * s, y - 0.15 * s, x + 0.15 * s, y + 0.15 * s], fill=ink2 if kind == 'beans' else ink, outline=ink, width=2)
    elif kind == 'cherry':
        for ox in (-0.3, 0.3):
            d.ellipse([cx + (ox - 0.3) * s, cy - 0.1 * s, cx + (ox + 0.3) * s, cy + 0.5 * s], fill=ink2)
            d.line([(cx + ox * s, cy), (cx, cy - 0.7 * s)], fill=(60, 90, 40), width=max(2, int(s * 0.05)))
    elif kind == 'drop':
        d.polygon([(cx, cy - 0.8 * s), (cx - 0.45 * s, cy + 0.1 * s), (cx + 0.45 * s, cy + 0.1 * s)], fill=ink)
        d.ellipse([cx - 0.45 * s, cy - 0.25 * s, cx + 0.45 * s, cy + 0.6 * s], fill=ink)
    elif kind == 'cup':
        d.rectangle([cx - 0.45 * s, cy - 0.3 * s, cx + 0.35 * s, cy + 0.45 * s], fill=ink)
        d.arc([cx + 0.2 * s, cy - 0.15 * s, cx + 0.65 * s, cy + 0.3 * s], -90, 90, fill=ink, width=max(3, int(s * 0.08)))
        d.ellipse([cx - 0.75 * s, cy + 0.38 * s, cx + 0.65 * s, cy + 0.6 * s], outline=ink, width=max(2, int(s * 0.05)))
        for k in (-0.2, 0.05):
            d.arc([cx + (k - 0.1) * s, cy - 0.9 * s, cx + (k + 0.1) * s, cy - 0.4 * s], 100, 260, fill=ink, width=max(2, int(s * 0.04)))
    elif kind == 'cubes':
        for ox, oy in ((-0.35, 0.2), (0.15, 0.2), (-0.1, -0.25)):
            d.rectangle([cx + ox * s, cy + oy * s, cx + (ox + 0.42) * s, cy + (oy + 0.42) * s], fill=(255, 255, 255), outline=ink, width=max(2, int(s * 0.04)))
    elif kind == 'bubbles':
        for i in range(7):
            rr = s * r.uniform(0.12, 0.32); x = cx + r.uniform(-0.7, 0.7) * s; y = cy + r.uniform(-0.5, 0.5) * s
            d.ellipse([x - rr, y - rr, x + rr, y + rr], outline=ink2, width=max(2, int(s * 0.05)))
    elif kind == 'wheat':
        for k in (-0.25, 0, 0.25):
            d.line([(cx + k * s, cy + 0.8 * s), (cx + k * 0.4 * s, cy - 0.6 * s)], fill=ink, width=max(2, int(s * 0.04)))
            for t in np.linspace(0.35, 0.95, 6):                     # grains leaning out from the stalk, alternate sides
                x = cx + k * s + (k * 0.4 - k) * s * t; y = cy + 0.8 * s - 1.4 * s * t
                for side in (-1, 1):
                    g = 0.075 * s
                    d.polygon([(x, y), (x + side * g * 1.4, y - g * 0.6), (x + side * g * 1.1, y - g * 1.9), (x + side * g * 0.2, y - g * 1.2)], fill=ink)
    elif kind == 'star':
        pts = [(cx + math.cos(a) * s * (0.8 if i % 2 == 0 else 0.35), cy + math.sin(a) * s * (0.8 if i % 2 == 0 else 0.35)) for i, a in enumerate(np.linspace(-math.pi / 2, 1.5 * math.pi, 10, endpoint=False))]
        d.polygon(pts, fill=ink2)
    elif kind == 'flower':
        for a in np.linspace(0, 6.28, 6, endpoint=False):
            x, y = cx + math.cos(a) * 0.38 * s, cy + math.sin(a) * 0.38 * s
            d.ellipse([x - 0.28 * s, y - 0.28 * s, x + 0.28 * s, y + 0.28 * s], fill=ink)
        d.ellipse([cx - 0.2 * s, cy - 0.2 * s, cx + 0.2 * s, cy + 0.2 * s], fill=(240, 200, 60))
    elif kind == 'sun':
        d.ellipse([cx - 0.4 * s, cy - 0.4 * s, cx + 0.4 * s, cy + 0.4 * s], fill=ink2)
        for a in np.linspace(0, 6.28, 12, endpoint=False):
            d.line([(cx + math.cos(a) * 0.5 * s, cy + math.sin(a) * 0.5 * s), (cx + math.cos(a) * 0.85 * s, cy + math.sin(a) * 0.85 * s)], fill=ink2, width=max(3, int(s * 0.07)))
    elif kind == 'leaf':
        d.ellipse([cx - 0.3 * s, cy - 0.7 * s, cx + 0.3 * s, cy + 0.6 * s], fill=ink)
        d.line([(cx, cy - 0.6 * s), (cx, cy + 0.8 * s)], fill=ink2, width=max(2, int(s * 0.04)))
    elif kind == 'wave':
        for k in range(3):
            pts = [(cx + (t - 0.5) * 2.2 * s, cy + (k - 1) * 0.3 * s + math.sin(t * 6.28) * 0.12 * s) for t in np.linspace(0, 1, 30)]
            d.line(pts, fill=ink2 if k == 1 else ink, width=max(3, int(s * 0.08)))


def text_fit(d, xy, txt, fname, size, fill, maxw, anchor='mm'):
    """Persian text, shrunk until it fits maxw."""
    while size > 8:
        f = font(fname, size)
        b = d.textbbox((0, 0), txt, font=f, anchor=anchor)
        if b[2] - b[0] <= maxw: break
        size = int(size * 0.9)
    d.text(xy, txt, font=f, fill=fill, anchor=anchor)


def wear(img, r, rng, sun=0.0, dust=0.0, creases=0, scuffs=0):
    a = np.asarray(img, float) / 255
    n = a.shape[0]
    if sun:                                                       # faded toward a pale yellowed grey
        a = a * (1 - sun) + (a.mean(axis=2, keepdims=True) * 0.6 + np.array([0.33, 0.31, 0.27])) * sun
    g = tnoise(rng, n, 30, 1.5)
    a *= (0.94 + 0.08 * g[..., None])
    if dust:
        yy = np.linspace(1, 0, n)[:, None, None]
        a = a * (1 - dust * yy ** 2 * 0.6) + np.array([0.55, 0.52, 0.47]) * dust * yy ** 2 * 0.6
    img = to_img(a)
    ov = Image.new('RGBA', (n, n), (0, 0, 0, 0)); d = ImageDraw.Draw(ov)
    for _ in range(creases):                                      # a fold: a faint pale line with a shadow beside it
        x = r.uniform(0.1, 0.9) * n; dx = r.uniform(-30, 30)
        d.line([(x, 0), (x + dx, n)], fill=(255, 255, 250, 38), width=3)
        d.line([(x + 3, 0), (x + dx + 3, n)], fill=(0, 0, 0, 22), width=2)
    for _ in range(scuffs):
        x, y = r.uniform(0, n), r.uniform(0, n); w = r.uniform(10, 50)
        d.line([(x, y), (x + w, y + r.uniform(-6, 6))], fill=(235, 230, 220, 60), width=r.randint(1, 3))
    img.paste(ov, (0, 0), ov)
    return img


def label_cell(name, spec, r, rng):
    kind, bg, ink, ink2, brand, product, line, pic = spec
    bgc, inkc, ink2c = hexc(bg), hexc(ink), hexc(ink2)
    img = Image.new('RGB', (S, S), bgc); d = ImageDraw.Draw(img)
    off = r.choice((-3, -2, 2, 3))                                # the second ink a hair off register
    if kind in ('can', 'jar', 'bottle'):
        # a wrap-round label: bands at top and bottom, the brand in a cartouche, the picture, repeated twice round
        d.rectangle([0, 0, S, 46], fill=inkc); d.rectangle([0, S - 46, S, S], fill=inkc)
        d.rectangle([0, 52, S, 60], fill=ink2c); d.rectangle([0, S - 60, S, S - 52], fill=ink2c)
        for half in (0, 1):
            cx = S * (0.25 + 0.5 * half)
            shape_picture(d, pic, cx + off, S * 0.36, S * 0.13, inkc, ink2c, r)
            d.rounded_rectangle([cx - S * 0.22, S * 0.53, cx + S * 0.22, S * 0.66], 14, fill=inkc)
            text_fit(d, (cx, S * 0.595), brand, KUFI_B, 46, bgc, S * 0.4)
            text_fit(d, (cx, S * 0.74), product, NASKH_B, 44, inkc, S * 0.46)
            text_fit(d, (cx, S * 0.835), line, NASKH, 28, ink2c if ink2 != bg else inkc, S * 0.46)
    elif kind == 'cig':
        # a pack: the left half its face, the right half its side; a band round the top, the brand in Kufi
        d.rectangle([0, 0, S, S * 0.28], fill=inkc)
        d.polygon([(0, S * 0.28), (S, S * 0.28), (S, S * 0.36), (0, S * 0.32)], fill=ink2c)
        for cx in (S * 0.25, S * 0.75):
            text_fit(d, (cx, S * 0.15), brand, KUFI_B, 70, bgc, S * 0.44)
            d.ellipse([cx - 52, S * 0.5 - 52, cx + 52, S * 0.5 + 52], outline=inkc, width=6)
            shape_picture(d, 'star', cx + off, S * 0.5, 36, inkc, inkc, r)
            text_fit(d, (cx, S * 0.72), product, NASKH_B, 40, inkc, S * 0.42)
            text_fit(d, (cx, S * 0.82), line, NASKH, 30, inkc, S * 0.42)
            text_fit(d, (cx, S * 0.92), 'استعمال دخانیات مضر است', NASKH, 20, (60, 50, 40), S * 0.44)
    elif kind == 'tin':
        d.rectangle([0, 0, S, S], fill=bgc)
        d.rectangle([24, 24, S - 24, S - 24], outline=inkc, width=10)
        shape_picture(d, pic, S * 0.5 + off, S * 0.33, S * 0.17, inkc, ink2c, r)
        d.rectangle([24, S * 0.55, S - 24, S * 0.72], fill=inkc)
        text_fit(d, (S * 0.5, S * 0.635), brand, KUFI_B, 86, bgc, S * 0.8)
        text_fit(d, (S * 0.5, S * 0.8), product, NASKH_B, 56, inkc, S * 0.86)
        text_fit(d, (S * 0.5, S * 0.9), line, NASKH, 34, inkc, S * 0.86)
    elif kind == 'carton':
        d.rectangle([0, 0, S, S], fill=bgc)
        stamp = Image.new('RGBA', (S, S), (0, 0, 0, 0)); sd = ImageDraw.Draw(stamp)
        ink_a = (*inkc, 205)
        sd.rectangle([40, 40, S - 40, S * 0.45], outline=ink_a, width=8)
        text_fit(sd, (S * 0.5, S * 0.2), brand, KUFI_B, 90, ink_a, S * 0.7)
        text_fit(sd, (S * 0.5, S * 0.35), product, NASKH_B, 54, ink_a, S * 0.74)
        for k in (0.36, 0.5, 0.64):                                # this way up: arrows
            x = S * k; sd.polygon([(x, S * 0.55), (x - 26, S * 0.62), (x + 26, S * 0.62)], fill=ink_a); sd.rectangle([x - 8, S * 0.62, x + 8, S * 0.7], fill=ink_a)
        text_fit(sd, (S * 0.5, S * 0.8), line, NASKH_B, 44, (*hexc(ink2), 205), S * 0.8)
        stamp = stamp.rotate(r.uniform(-2.5, 2.5), resample=Image.BICUBIC)
        img.paste(stamp, (0, 0), stamp)
        a = np.asarray(img, float) / 255                          # corrugation stripes, a little
        a *= (0.97 + 0.03 * np.sin(np.arange(S) * 0.6))[None, :, None]
        img = to_img(a)
    else:  # box, bag: a front with the picture big
        d.rectangle([0, 0, S, S * 0.2], fill=inkc)
        text_fit(d, (S * 0.5, S * 0.1), brand, KUFI_B, 70, bgc, S * 0.8)
        d.rectangle([0, S * 0.2, S, S * 0.23], fill=ink2c)
        shape_picture(d, pic, S * 0.5 + off, S * 0.47, S * 0.2, inkc, ink2c, r)
        d.rounded_rectangle([S * 0.08, S * 0.68, S * 0.92, S * 0.84], 18, fill=inkc)
        text_fit(d, (S * 0.5, S * 0.76), product, NASKH_B, 66, bgc, S * 0.8)
        text_fit(d, (S * 0.5, S * 0.92), line, NASKH, 38, inkc, S * 0.86)
    sun = r.choice((0.0, 0.08, 0.15, 0.25)) if kind != 'carton' else 0.1
    return wear(img, r, rng, sun=sun, dust=0.25 if kind in ('tin', 'carton', 'jar') else 0.1,
                creases=3 if kind in ('box', 'bag', 'carton') else 0, scuffs=6)


def swatch_cell(name, r, rng):
    n = S
    g = tnoise(rng, n, 16, 1.8); f = tnoise(rng, n, 120, 1.2)
    def flat(c, k=0.12, kf=0.08):
        return to_img(arr(c)[None, None, :] * (1 - k / 2 + k * g[..., None] + kf * (f[..., None] - 0.5)))
    simple = {'aluminium': 'b8bab6', 'glass_green': '2c5a3a', 'glass_brown': '4a2a14', 'glass_clear': 'a9c2bc',
              'cap_red': 'b42a24', 'orange': 'e8841e', 'pomegranate': '8e1a22', 'apple_red': 'a82a26', 'apple_green': '9ab040',
              'potato': 'a9865a', 'tomato': 'c22e1e', 'eggplant': '3a1a34', 'cucumber': '3e6a2a', 'rubber': '1e1e1c',
              'enamel': 'e8e6de', 'chrome': 'c6c8c6', 'dark': '15130f', 'crate_red': '9a2a22', 'crate_green': '2e5a3e',
              'paper': 'ece6d4', 'cardboard': 'a5804f', 'rice': 'efe8d6', 'lentils': 'd0742e'}
    if name in simple:
        img = flat(simple[name], 0.18 if name in ('potato', 'pomegranate', 'apple_red', 'orange') else 0.1)
        if name == 'orange':                                      # peel pores
            a = np.asarray(img, float) / 255; a *= (0.93 + 0.07 * (rng.random((n, n)) > 0.7))[..., None]; img = to_img(a)
        if name in ('apple_red', 'apple_green'):                  # streaks
            a = np.asarray(img, float) / 255; st = tnoise(rng, n, 30, 1.0); a *= (0.85 + 0.25 * st[:, :1])[..., None] ** 0.5; img = to_img(a)
        if name == 'potato':
            d = ImageDraw.Draw(img)
            for _ in range(40): x, y = r.uniform(0, n), r.uniform(0, n); d.ellipse([x - 4, y - 3, x + 4, y + 3], fill=(110, 82, 50))
        if name in ('rice', 'lentils'):
            img = Image.new('RGB', (n, n), (180, 170, 150) if name == 'rice' else (140, 70, 30)); d = ImageDraw.Draw(img)
            for _ in range(5000):
                x, y = r.uniform(0, n), r.uniform(0, n)
                if name == 'rice':
                    a = r.uniform(0, 3.14); L = 9
                    d.line([(x, y), (x + L * math.cos(a), y + L * math.sin(a))], fill=tuple(r.randint(220, 245) - k for k in (0, 4, 16)), width=4)
                else:
                    d.ellipse([x - 5, y - 5, x + 5, y + 5], fill=(r.randint(190, 220), r.randint(100, 125), 40))
        if name in ('glass_green', 'glass_brown', 'glass_clear'):  # a highlight down the bottle
            a = np.asarray(img, float) / 255; xs = np.linspace(0, 1, n)
            a += (np.exp(-((xs - 0.3) ** 2) / 0.002) * 0.35)[None, :, None]; img = to_img(a)
        if name == 'chrome':
            a = np.asarray(img, float) / 255; a *= (0.7 + 0.5 * np.linspace(0, 1, n) ** 2)[:, None, None]; img = to_img(a)
        return img
    if name == 'tin_top':
        img = flat('a4a6a2'); d = ImageDraw.Draw(img)
        for k in (0.46, 0.4, 0.3): d.ellipse([n * (0.5 - k), n * (0.5 - k), n * (0.5 + k), n * (0.5 + k)], outline=(130, 132, 128), width=6)
        return img
    if name == 'onion':
        img = flat('b07a3a', 0.15); a = np.asarray(img, float) / 255
        a *= (0.85 + 0.15 * np.sin(np.linspace(0, 40, n)))[None, :, None]; return to_img(a)
    if name == 'sangak':                                          # flat bread baked on pebbles: browned dimples
        img = flat('c99858', 0.2); d = ImageDraw.Draw(img)
        for _ in range(260): x, y = r.uniform(0, n), r.uniform(0, n); rr = r.uniform(6, 14); d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=(r.randint(110, 150), r.randint(70, 95), 40))
        return img.filter(ImageFilter.GaussianBlur(2))
    if name == 'lavash':
        img = flat('e2cfa2', 0.1); d = ImageDraw.Draw(img)
        for _ in range(120): x, y = r.uniform(0, n), r.uniform(0, n); rr = r.uniform(3, 9); d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=(r.randint(150, 190), r.randint(110, 140), 70))
        return img.filter(ImageFilter.GaussianBlur(1.5))
    if name == 'jute':                                            # sacking: a coarse weave
        yy, xx = np.mgrid[0:n, 0:n]
        w = (np.sin(xx * 0.55) * np.sin(yy * 0.55) * 0.5 + 0.5)
        a = arr('b39a6a')[None, None, :] * (0.75 + 0.3 * w[..., None] + 0.1 * (f[..., None] - 0.5))
        return to_img(a)
    if name == 'scale_dial':                                      # a shop scale's dial: white face, Persian numerals
        img = Image.new('RGB', (n, n), (236, 232, 220)); d = ImageDraw.Draw(img)
        d.ellipse([20, 20, n - 20, n - 20], fill=(242, 240, 232), outline=(40, 40, 40), width=8)
        fnt = font(NASKH_B, 34)
        for k in range(10):
            a = math.radians(-90 + k * 36)
            d.line([(n / 2 + math.cos(a) * 200, n / 2 + math.sin(a) * 200), (n / 2 + math.cos(a) * 226, n / 2 + math.sin(a) * 226)], fill=(30, 30, 30), width=5)
            d.text((n / 2 + math.cos(a) * 165, n / 2 + math.sin(a) * 165), fa(k), font=fnt, fill=(30, 30, 30), anchor='mm')
        for k in range(50):
            a = math.radians(-90 + k * 7.2)
            d.line([(n / 2 + math.cos(a) * 212, n / 2 + math.sin(a) * 212), (n / 2 + math.cos(a) * 226, n / 2 + math.sin(a) * 226)], fill=(60, 60, 60), width=2)
        d.line([(n / 2, n / 2), (n / 2 + 150 * math.cos(-1.2), n / 2 + 150 * math.sin(-1.2))], fill=(170, 30, 25), width=6)
        text_fit(d, (n / 2, n * 0.66), 'کیلوگرم', NASKH, 34, (40, 40, 40), 200)
        return img
    if name == 'till':
        img = flat('3a3c38'); d = ImageDraw.Draw(img)
        for j in range(6):
            for i in range(8):
                x, y = 40 + i * 56, 120 + j * 56
                d.rounded_rectangle([x, y, x + 44, y + 44], 6, fill=(200, 196, 184) if (i + j) % 5 else (180, 60, 40))
        d.rectangle([40, 24, n - 40, 90], fill=(20, 26, 22))
        return img
    if name == 'sweets':                                          # wrapped boiled sweets in a jar
        img = Image.new('RGB', (n, n), (120, 100, 80)); d = ImageDraw.Draw(img)
        for _ in range(500):
            x, y = r.uniform(0, n), r.uniform(0, n)
            c = r.choice(((200, 40, 40), (240, 200, 40), (40, 140, 60), (240, 240, 230), (220, 110, 30), (90, 50, 140)))
            d.ellipse([x - 16, y - 10, x + 16, y + 10], fill=c); d.polygon([(x - 16, y), (x - 26, y - 8), (x - 26, y + 8)], fill=c); d.polygon([(x + 16, y), (x + 26, y - 8), (x + 26, y + 8)], fill=c)
        return img
    if name == 'eggs':
        img = flat('b9a582', 0.1); d = ImageDraw.Draw(img)
        for j in range(5):
            for i in range(5):
                x, y = 52 + i * 102, 52 + j * 102
                d.ellipse([x - 38, y - 44, x + 38, y + 44], fill=r.choice(((236, 222, 200), (222, 196, 160), (240, 232, 214))))
        return img
    raise KeyError(name)


def atlas():
    r = random.Random(17); rng = np.random.default_rng(17)
    big = Image.new('RGB', (S * GRID, S * GRID), (128, 128, 128))
    hgt = np.zeros((S * GRID, S * GRID))
    for name in ORDER:
        cx, cy = cell_of(name)
        img = label_cell(name, LABELS[name], r, rng) if name in LABELS else swatch_cell(name, r, rng)
        big.paste(img, (cx * S, cy * S))
        lum = np.asarray(img.convert('L'), float) / 255
        h = lum * 0.15                                            # ink sits a hair proud; then each surface's own relief
        if name in LABELS and LABELS[name][0] in ('can', 'tin'):
            h += 0.25 * (np.sin(np.arange(S) * 0.12) * 0.5 + 0.5)[:, None]   # the tin's ribs
        if name in LABELS and LABELS[name][0] == 'carton':
            h += 0.2 * (np.sin(np.arange(S) * 0.6) * 0.5 + 0.5)[None, :]
        if name == 'jute':
            yy, xx = np.mgrid[0:S, 0:S]; h += 0.6 * (np.sin(xx * 0.55) * np.sin(yy * 0.55) * 0.5 + 0.5)
        if name in ('orange', 'sangak', 'lavash', 'potato'):
            h += 0.3 * np.asarray(img.convert('L').filter(ImageFilter.GaussianBlur(2)), float) / 255
        hgt[cy * S:(cy + 1) * S, cx * S:(cx + 1) * S] = h
    out = big.resize((S * GRID // 2,) * 2, Image.LANCZOS)
    save(out, 'atlas.png')
    hi = Image.fromarray((np.clip(hgt, 0, 1) * 255).astype(np.uint8)).resize((S * GRID // 2,) * 2, Image.LANCZOS)
    save(normal_from_height(np.asarray(hi, float) / 255, 2.0), 'atlas_n.png')
    # where each cell is, for build_shop.py
    with open(os.path.join(OUT, 'atlas.txt'), 'w', encoding='utf-8') as fh:
        for name in ORDER:
            cx, cy = cell_of(name); fh.write(f'{name} {cx} {cy}\n')


# ---------------------------------------------------------------- signs and paper on the walls (1024: 4 x 2 slots of 256 x 512, two wide ones)
def signs():
    r = random.Random(19); rng = np.random.default_rng(19)
    W = 2048; img = Image.new('RGB', (W, W), (200, 190, 170)); d = ImageDraw.Draw(img)
    # 1. top half: the hand-painted sign over the till, on a board: "no credit given, even to you" (a joke every shop had)
    d.rectangle([0, 0, W, 512], fill=hexc('ece4cc'))
    d.rectangle([12, 12, W - 12, 500], outline=hexc('7a1e1a'), width=14)
    text_fit(d, (W / 2, 190), 'نسیه داده نمی‌شود', NASKH_B, 220, hexc('9a1e1a'), W * 0.86)
    text_fit(d, (W / 2, 400), 'حتی به شما', NASKH_B, 120, hexc('1e2a4a'), W * 0.5)
    # 2. the coupon notice: typed and stamped (1024 x 1024, left of the lower half)
    d.rectangle([0, 512, 1024, 1536], fill=hexc('efe9d8'))
    text_fit(d, (512, 610), 'اطلاعیه', NASKH_B, 90, (30, 30, 30), 600)
    lines = ['توزیع قند و شکر و روغن', 'با کوپن شماره ۱۲', 'از روز شنبه', 'هر نفر یک کیلو قند', 'نیم کیلو شکر', 'ارائه دفترچه الزامی است']
    for k, ln in enumerate(lines):
        text_fit(d, (512, 740 + k * 105), ln, NASKH, 62, (40, 38, 36), 900)
    stamp = Image.new('RGBA', (300, 300), (0, 0, 0, 0)); sd = ImageDraw.Draw(stamp)
    sd.ellipse([10, 10, 290, 290], outline=(60, 70, 150, 170), width=10); text_fit(sd, (150, 150), 'تعاونی محل', NASKH_B, 52, (60, 70, 150, 170), 240)
    stamp = stamp.rotate(-14, resample=Image.BICUBIC); img.paste(stamp, (650, 1200), stamp)
    # 3. a calendar (right of the lower half, top): a mountain print over a month
    d.rectangle([1024, 512, 2048, 1536], fill=hexc('f2eee2'))
    d.rectangle([1064, 552, 2008, 1040], fill=hexc('6f8fb0'))
    d.polygon([(1064, 1040), (1300, 700), (1450, 860), (1640, 620), (2008, 1000), (2008, 1040)], fill=hexc('5a5a62'))
    d.polygon([(1580, 690), (1640, 620), (1700, 690), (1660, 680), (1620, 700)], fill=(240, 240, 240))
    d.rectangle([1064, 980, 2008, 1040], fill=hexc('4f6a3a'))
    text_fit(d, (1536, 1090), 'فروردین', NASKH_B, 70, (160, 30, 30), 500)
    fnt = font(NASKH, 40)
    for k in range(31):
        i, j = 6 - k % 7, k // 7
        d.text((1120 + i * 132, 1170 + j * 72), fa(k + 1), font=fnt, fill=(170, 30, 30) if i == 0 else (40, 40, 40), anchor='mm')
    # 4. the bottom quarter: a soda advert (left) and a hand-written price list (right)
    d.rectangle([0, 1536, 1024, 2048], fill=hexc('c42a26'))
    shape_picture(d, 'wave', 512, 1860, 320, (255, 255, 255), hexc('f2d23a'), r)
    text_fit(d, (512, 1660), 'نوشابه شادی', KUFI_B, 120, (255, 255, 255), 900)
    text_fit(d, (512, 1990), 'خنک بنوشید', NASKH_B, 60, hexc('f2d23a'), 700)
    d.rectangle([1024, 1536, 2048, 2048], fill=hexc('e8e2cc'))
    prices = [('قند', 45), ('شکر', 40), ('برنج', 120), ('روغن', 210), ('چای', 380), ('نان', 5)]
    for k, (item, p) in enumerate(prices):
        y = 1600 + k * 72
        text_fit(d, (1900, y), item, NASKH, 52, (30, 40, 90), 300, anchor='rm')
        text_fit(d, (1200, y), fa(p) + ' ریال', NASKH, 52, (30, 40, 90), 300, anchor='lm')
        d.line([(1420, y + 18), (1680, y + 18)], fill=(120, 120, 140), width=2)
    img = wear(img, r, rng, sun=0.12, dust=0.1, creases=6, scuffs=20)
    save(img.resize((1024, 1024), Image.LANCZOS), 'signs.png')


# ================================================================ round 2: the shop after the blast (war)
# STYLE.md "Round 2: real materials, real weight": the same surfaces as above after the blast shook the block and it was
# left in a hurry: grey plaster dust settled out of the air, heavy on whatever faces the ceiling, a film elsewhere; grit;
# scuffed and tracked-in dirt on the floor; chipped, cracked and fallen wall tiles; crazed fridge glass. Every visible
# surface comes from a CC0 photo scan (python3 /home/claude/cc0/cc0.py, Poly Haven / ambientCG); the FFT noise above is
# used only as a mask saying where one scan shows over another. Writes Art/shop_textures/war/ (Art/build_shop.py picks a
# face's variant by its normal: _t open to the ceiling, _m under a shelf, _w the rest; vertex colours carry AO and soot).
#
#   python3 Art/make_shop_textures.py war        (after the base textures; needs the scans in /home/claude/cc0/assets)
#
# Scans: moon_dusted_02 (the dust itself), sand_01 (grit), dirt_floor (tracked-in dirt), concrete_floor_worn_001 (scuffs),
# cracked_concrete (cracks in the terrazzo and tiles), rough_plaster_broken (the outline of chipped glaze, the mortar bed of
# a fallen tile), Plaster001 (the tile's biscuit under the glaze), mud_cracked_dry_03 (the cell network of crazed tempered
# glass), Smear003 (smears on the glass), abandoned_tiled_room (HDRI: what the glass reflects).
CC0 = os.environ.get('CC0_ASSETS', '/home/claude/cc0/assets')
WAR = os.path.join(OUT, 'war')
SCANS = {'dust': 'moon_dusted_02/2k/moon_dusted_02_diff_2k.jpg', 'dust_h': 'moon_dusted_02/2k/moon_dusted_02_disp_2k.jpg',
         'dust_n': 'moon_dusted_02/2k/moon_dusted_02_nor_gl_2k.jpg', 'grit': 'sand_01/2k/sand_01_diff_2k.jpg',
         'dirt': 'dirt_floor/2k/dirt_floor_diff_2k.jpg', 'scuff': 'concrete_floor_worn_001/2k/concrete_floor_worn_001_diff_2k.jpg',
         'crack': 'cracked_concrete/2k/cracked_concrete_ao_2k.jpg', 'crack_d': 'cracked_concrete/2k/cracked_concrete_disp_2k.jpg',
         'broken': 'rough_plaster_broken/2k/rough_plaster_broken_disp_2k.jpg', 'mortar': 'rough_plaster_broken/2k/rough_plaster_broken_diff_2k.jpg',
         'biscuit': 'Plaster001/2K-JPG/Plaster001_2K-JPG_Color.jpg', 'mud_ao': 'mud_cracked_dry_03/2k/mud_cracked_dry_03_ao_2k.jpg',
         'mud_n': 'mud_cracked_dry_03/2k/mud_cracked_dry_03_nor_gl_2k.jpg', 'smear': 'Smear003/2K-JPG/Smear003_2K-JPG_Color.jpg',
         'hdri': 'abandoned_tiled_room/abandoned_tiled_room_1k.hdr', 'swipe': 'Smear005/2K-JPG/Smear005_2K-JPG_Color.jpg',
         'streak': 'Leaking005/1K-JPG/Leaking005_1K-JPG_Opacity.jpg', 'soot': 'burned_ground_01/2k/burned_ground_01_diff_2k.jpg'}
_scan_cache = {}


def scan(key, size=None, gray=False):
    """A scan as floats 0..1 (sRGB as stored), resized to size (w, h); fetched with cc0.py if it isn't cached yet."""
    rel = SCANS[key]
    p = os.path.join(CC0, rel)
    if not os.path.exists(p):
        import subprocess
        res = '1k' if '_1k' in rel or '1K-' in rel else '2k'
        subprocess.run([sys.executable, '/home/claude/cc0/cc0.py', 'get', rel.split('/')[0], res], check=True)
    ck = (key, size, gray)
    if ck not in _scan_cache:
        im = Image.open(p).convert('L' if gray else 'RGB')
        if size: im = im.resize(size, Image.LANCZOS)
        _scan_cache[ck] = np.asarray(im, np.float32) / 255.0
    return _scan_cache[ck]


def lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)
def smooth(a, e0, e1): t = np.clip((a - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
def load(name): return np.asarray(Image.open(os.path.join(OUT, name)).convert('RGB'), np.float32) / 255.0
def blur(a, r): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), np.float32) / 255.0


def save_war(a, name, q=90):
    os.makedirs(WAR, exist_ok=True)
    im = Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGB')
    if name.endswith('.jpg'): im.save(os.path.join(WAR, name), quality=q, optimize=True)
    else: im.save(os.path.join(WAR, name), optimize=True)
    print('[shop tex war]', name, im.size, flush=True)


def dust_colour(n):
    """Blast dust: the moon_dusted_02 scan (a grey powder) lifted to the pale grey of crushed plaster and concrete."""
    d = scan('dust', (n, n))
    L = d.mean(axis=2, keepdims=True)
    d = L + 0.45 * (d - L)                                    # half its brown-grey tint: crushed plaster is greyer
    d = 0.64 * d / max(float(L.mean()), 1e-3)                 # its own grain kept, its level lifted
    d = d * np.array([1.0, 0.99, 0.975], np.float32)          # a touch warm (lime plaster), not blue
    return np.clip(d, 0, 1)


def grit_mask(n, rng):
    """Little dark grains in the dust: the darkest specks of the sand_01 scan."""
    g = scan('grit', (n, n), gray=True)
    loc = blur(np.dstack([g] * 3), 6)[..., 0]
    return smooth(loc - g, 0.06, 0.16)


def swipes(n, rng):
    """Where the dust was wiped or brushed off (a sleeve, a hand, a box dragged): the streaks of the Smear005 scan."""
    s = scan('swipe', (n, n), gray=True)
    s = np.roll(np.roll(s, int(rng.integers(0, n)), 0), int(rng.integers(0, n)), 1)
    if rng.random() < 0.5: s = s.T.copy()
    return smooth(s, 0.15, 0.6)


def dusted(base, cover, n, rng, grit=0.0, wipe=0.0):
    """base (sRGB) under dust: blended in linear light by cover (0..1); a few grains where it's thick; wiped streaks."""
    d = dust_colour(n)
    if wipe: cover = cover * (1 - wipe * swipes(n, rng))
    c = cover[..., None]
    out = lin(base) * (1 - c) + lin(d) * c
    if grit:
        gm = grit_mask(n, rng)[..., None] * smooth(cover, 0.3, 0.7)[..., None] * grit
        out = out * (1 - 0.55 * gm)
    return srgb(out)


def cover_mask(n, rng, lo, hi, scale=3.0):
    """Where the dust lies thicker: the scan's own height (lumps of powder) mixed with a soft tiling mask."""
    h = scan('dust_h', (n, n), gray=True)
    h = (h - h.mean()) / (h.std() + 1e-6)
    m = tnoise(rng, n, scale, 2.2); f = tnoise(rng, n, scale * 6, 1.8)
    m = (m - m.mean()) / (m.std() + 1e-6); f = (f - f.mean()) / (f.std() + 1e-6)
    t = 1 / (1 + np.exp(-(0.7 * m + 0.45 * f + 0.45 * h)))    # 0..1: drifts, finer patches, the powder's own lumps
    return lo + (hi - lo) * t


def tiled(a, k, out=None):
    """k x k copies of a tiling picture, resized to out px."""
    t = np.tile(a, (k, k, 1))
    if out and t.shape[0] != out:
        t = np.asarray(Image.fromarray((np.clip(t, 0, 1) * 255).astype(np.uint8)).resize((out, out), Image.LANCZOS), np.float32) / 255.0
    return t


def flatten_normal(nrm, amount):
    """Dust fills relief: the normal map pulled toward flat by amount (0..1 per pixel)."""
    v = nrm * 2 - 1
    v[..., :2] *= (1 - amount)[..., None]
    v /= np.linalg.norm(v, axis=2, keepdims=True) + 1e-6
    return v * 0.5 + 0.5


def add_normal(nrm, det, k):
    """Add a detail normal map's slopes (strength k) to nrm (both OpenGL, 0..1)."""
    a = nrm * 2 - 1; b = det * 2 - 1
    a[..., :2] += b[..., :2] * k
    a[..., 2] = np.maximum(a[..., 2], 0.2)
    a /= np.linalg.norm(a, axis=2, keepdims=True) + 1e-6
    return a * 0.5 + 0.5


def height_normal(h, strength):
    return np.asarray(normal_from_height(h, strength), np.float32) / 255.0


# ---- the tiling surfaces: _w (a film of dust, everywhere), _m (settled, under a shelf), _t (thick, open to the ceiling)
TILING = {'steel': ('steel.png', 'steel_n.png', 4), 'wood': ('wood.png', 'wood_n.png', 2),
          'formica': ('formica.png', None, 2), 'pegboard': ('pegboard.png', 'pegboard_n.png', 1)}


def war_tiling():
    for key, (alb, nrm, k) in TILING.items():
        rng = np.random.default_rng(sum(map(ord, key)) + 7)
        base = load(alb); n = base.shape[0]
        # _w: same tiling as the original, a film of dust and a little grime (the darker specks of dirt_floor)
        cw = cover_mask(n, rng, 0.06, 0.2, 2.0)
        w = dusted(base, cw, n, rng)
        dirt = scan('dirt', (n, n), gray=True); dl = blur(np.dstack([dirt] * 3), 8)[..., 0]
        w = srgb(lin(w) * (1 - 0.25 * smooth(dl - dirt, 0.02, 0.12)[..., None]))
        save_war(w, key + '_w.jpg')
        if key == 'pegboard': continue
        # _m and _t: k x k copies (1 to 1.2 m before the dust repeats), dust settled thick
        N = min(2048, n * k)
        bk = tiled(base, k, N)
        for v, (lo, hi, gr) in {'m': (0.22, 0.58, 0.5), 't': (0.42, 0.88, 1.0)}.items():
            c = cover_mask(N, rng, lo, hi, 3.0 * k)
            save_war(dusted(bk, c, N, rng, grit=gr, wipe=0.7 if v == 't' else 0.4), f'{key}_{v}.jpg')
            if nrm:
                nk = tiled(load(nrm), k, N)
                nn = add_normal(flatten_normal(nk, c * 0.85), scan('dust_n', (N, N)), 0.25 * c[..., None].mean())
                save_war(nn, f'{key}_{v}_n.png')


def war_atlas():
    """The printed goods: a film of dust on their sides (_w), settled (_m), thick on what faced the ceiling (_t)."""
    rng = np.random.default_rng(23)
    base = load('atlas.png'); n = base.shape[0]
    for v, (lo, hi, gr) in {'w': (0.05, 0.2, 0.0), 'm': (0.22, 0.55, 0.15), 't': (0.45, 0.85, 0.3)}.items():
        c = cover_mask(n, rng, lo, hi, 6.0)
        save_war(dusted(base, c, n, rng, grit=gr, wipe=0.3 if v != 'w' else 0.0), f'atlas_{v}.jpg', 92)


def war_signs():
    rng = np.random.default_rng(29)
    base = load('signs.png'); n = base.shape[0]
    c = cover_mask(n, rng, 0.05, 0.18, 3.0)
    save_war(dusted(base, c, n, rng), 'signs_w.jpg', 92)


def rot_normal(nm, k):
    """np.rot90 of a normal map (k quarter turns anticlockwise) with its vectors turned with it (OpenGL: green up)."""
    r = np.rot90(nm, k).copy()
    v = r * 2 - 1
    for _ in range(k % 4):
        v = np.dstack([-v[..., 1], v[..., 0], v[..., 2]])
    return v * 0.5 + 0.5


def crop(a, rng, size):
    """A random size x size window of a picture (wrapping: the scans tile)."""
    H, W = a.shape[:2]
    y, x = int(rng.integers(0, H)), int(rng.integers(0, W))
    a2 = np.roll(np.roll(a, -y, 0), -x, 1)
    return a2[:size, :size].copy()


def crack_lines(a, thr=0.12, soft=0.08):
    """Thin dark lines of a scan's AO (the cracks) as a 0..1 mask."""
    loc = blur(np.dstack([a] * 3), 5)[..., 0]
    return smooth(loc - a, thr, thr + soft)


def war_floor():
    """terr_war.jpg: 16 floor tiles of 40 cm (4 x 4, 512 px each) from the four terrazzo tiles, each turned, each with its
    own tracked-in dirt (dirt_floor), scuffs (concrete_floor_worn_001), dust and grit; three cracked (cracked_concrete)."""
    rng = np.random.default_rng(37)
    T = load('terrazzo.png'); TN = load('terrazzo_n.png')
    out = np.zeros((2048, 2048, 3), np.float32); outn = np.zeros_like(out)
    dirt = scan('dirt'); scuff = scan('scuff', None, True); crk = scan('crack', None, True); crd = scan('crack_d', None, True)
    dustc = dust_colour(2048)
    cracked = {3, 9, 14}
    for v in range(16):
        q = v % 4; k = (v // 4 + v) % 4
        qx, qy = (q % 2) * 512, (q // 2) * 512
        a = np.rot90(T[qy:qy + 512, qx:qx + 512], k).copy()
        nm = rot_normal(TN[qy:qy + 512, qx:qx + 512], k)
        al = lin(a)
        # tracked-in dirt: dirt_floor's own colour where its darker patches are, over the whole tile a little
        dc = crop(dirt, rng, 512); dL = dc.mean(axis=2)
        dm = 0.18 + 0.5 * smooth(blur(np.dstack([dL] * 3), 14)[..., 0].mean() - dL + 0.02, 0.0, 0.12)
        al = al * (1 - 0.35 * dm[..., None]) + lin(dc) * 0.35 * dm[..., None] * 0.8
        # scuffs: the dark marks of a worn concrete floor
        sc = crop(scuff, rng, 512); sl = blur(np.dstack([sc] * 3), 10)[..., 0]
        al = al * (1 - 0.45 * smooth(sl - sc, 0.03, 0.12)[..., None])
        # dust and grit, in drifts
        c = cover_mask(512, rng, 0.08, 0.42, 1.6) * (0.6 + 0.4 * rng.random())
        dd = crop(dustc, rng, 512)
        al = al * (1 - c[..., None]) + lin(dd) * c[..., None]
        g = crop(grit_mask(2048, rng), rng, 512)
        al = al * (1 - 0.5 * g[..., None] * (0.4 + c[..., None]))
        h = np.zeros((512, 512), np.float32)
        if v in cracked:
            cl = crack_lines(crop(crk, rng, 512), 0.1, 0.1)
            al = al * (1 - 0.75 * cl[..., None])
            h -= cl * 0.6
        a = srgb(al)
        nm = add_normal(flatten_normal(nm, c * 0.7), height_normal(h, 3.0), 1.0)
        y0, x0 = (v // 4) * 512, (v % 4) * 512
        out[y0:y0 + 512, x0:x0 + 512] = a; outn[y0:y0 + 512, x0:x0 + 512] = nm
    save_war(out, 'terr_war.jpg'); save_war(outn, 'terr_war_n.png')


def war_walltile():
    """tile_war.jpg: 8 runs of wall tiles, each 0.6 m wide and 1.2 m high (512 x 1024 px, 4 x 8 tiles of 15 cm), side by
    side; Art/build_shop.py gives each 0.6 m of a band one of them at random. Glaze chipped at corners and edges (outline:
    rough_plaster_broken's flaking, the biscuit under it: Plaster001), hairline cracks (cracked_concrete), a fallen tile's
    mortar bed (rough_plaster_broken), grime up from the floor (dirt_floor), a film of dust."""
    rng = np.random.default_rng(41)
    T = load('walltile.png'); TN = load('walltile_n.png')
    W, H = 4096, 1024
    base = np.tile(T, (2, 8, 1)); bn = np.tile(TN, (2, 8, 1))
    al = lin(base); hgt = np.zeros((H, W), np.float32)
    broken = scan('broken', None, True); mortar = scan('mortar'); biscuit = scan('biscuit'); crk = scan('crack', None, True)
    ts = 128
    yy, xx = np.mgrid[0:ts, 0:ts].astype(np.float32)
    for ty in range(H // ts):
        for tx in range(W // ts):
            y0, x0 = ty * ts, tx * ts
            sl = (slice(y0, y0 + ts), slice(x0, x0 + ts))
            r = rng.random()
            low = ty >= 6                                          # the two rows nearest the floor take more knocks
            if r < 0.012 + 0.02 * low:                             # fallen off: its mortar bed, combed
                bed = lin(crop(mortar, rng, ts)) * 0.8
                bm = np.ones((ts, ts), np.float32)
                edge = crop(broken, rng, ts)
                bm *= smooth(np.minimum(np.minimum(xx, ts - 1 - xx), np.minimum(yy, ts - 1 - yy)) + 6 * (edge - 0.5), 1.0, 3.0)
                al[sl] = al[sl] * (1 - bm[..., None]) + bed * bm[..., None]
                hgt[sl] -= 0.7 * bm
                continue
            if r < 0.22 + 0.15 * low:                              # a chip off a corner or an edge
                for _ in range(1 + int(rng.random() < 0.3)):
                    cx, cy = rng.choice([0, ts - 1]), rng.choice([0, ts - 1])
                    if rng.random() < 0.4:                         # along an edge instead
                        if rng.random() < 0.5: cx = rng.uniform(20, ts - 20)
                        else: cy = rng.uniform(20, ts - 20)
                    rad = rng.uniform(7, 26) * (1.3 if low else 1.0)
                    d = np.hypot(xx - cx, yy - cy)
                    edge = crop(broken, rng, ts)
                    m = smooth(1 - d / rad + 0.55 * (edge - 0.5), 0.0, 0.08)
                    bis = lin(crop(biscuit, rng, ts)) * np.array([0.92, 0.9, 0.85], np.float32)
                    rim = np.clip(smooth(1 - d / (rad * 1.12) + 0.55 * (edge - 0.5), 0.0, 0.08) - m, 0, 1)
                    al[sl] = al[sl] * (1 - m[..., None]) + bis * m[..., None]
                    al[sl] *= (1 - 0.45 * rim[..., None])
                    hgt[sl] -= 0.35 * m
            if rng.random() < 0.07:                                # a hairline crack through the glaze
                cl = crack_lines(crop(crk, rng, ts), 0.09, 0.08)
                al[sl] *= (1 - 0.6 * cl[..., None]); hgt[sl] -= 0.15 * cl
    # grime: dirt_floor's colour, rising from the floor (mop line, kicks), patchy
    dirt = scan('dirt', (W, W))[:H]
    dl = dirt.mean(axis=2)
    up = np.linspace(0, 1, H, dtype=np.float32)[:, None]            # 0 at the top of the band, 1 at the floor
    gm = smooth(up, 0.72, 1.0) * (0.45 + 0.55 * smooth(blur(np.dstack([dl] * 3), 20)[..., 0] - dl + 0.05, 0.0, 0.1))
    al = al * (1 - 0.5 * gm[..., None]) + lin(dirt) * 0.3 * gm[..., None]
    a = srgb(al)
    c = cover_mask(W, rng, 0.04, 0.16, 6.0)[:H]
    dd = dust_colour(W)[:H]
    a = srgb(lin(a) * (1 - c[..., None]) + lin(dd) * c[..., None])
    nm = add_normal(bn, height_normal(blur(np.dstack([hgt * 0.5 + 0.5] * 3), 0.8)[..., 0], 6.0), 1.0)
    save_war(a, 'tile_war.jpg'); save_war(nm, 'tile_war_n.png')


def read_hdr(p):
    """A Radiance .hdr (RLE) as float RGB."""
    f = open(p, 'rb'); data = f.read(); f.close()
    i = data.index(b'\n\n') + 2
    j = data.index(b'\n', i); res = data[i:j].split(); h, w = int(res[1]), int(res[3]); pos = j + 1
    img = np.zeros((h, w, 4), np.uint8)
    for y in range(h):
        pos += 4                                                    # 2 2 hi lo
        for c in range(4):
            x = 0
            while x < w:
                n = data[pos]; pos += 1
                if n > 128:
                    n -= 128; img[y, x:x + n, c] = data[pos]; pos += 1
                else:
                    img[y, x:x + n, c] = np.frombuffer(data[pos:pos + n], np.uint8); pos += n
                x += n
    e = img[..., 3].astype(np.float32)
    return img[..., :3].astype(np.float32) * (2.0 ** (e - 136))[..., None]


def war_glass():
    """glass_craze.jpg (+ _n): a drinks cooler's tempered glass door after the blast: crazed into the little cells
    tempered glass breaks into, still held in its frame (the engine draws no transparency: crazed glass is milky anyway).
    The cells: the crack network of mud_cracked_dry_03 scaled down to 1-3 cm, finest round the blow; what it reflects:
    abandoned_tiled_room (HDRI), blurred; smears: Smear003; dust settled along the bottom."""
    rng = np.random.default_rng(53)
    W, H = 1024, 1664                                               # 0.91 x 1.51 m of glass
    mud = scan('mud_ao', None, True); mudn = scan('mud_n')
    def layer(sz):                                                  # the scan shrunk to sz px a repeat, drawn at 2x and
        S = 2                                                       # brought down (antialiased hairlines)
        a = np.asarray(Image.fromarray((mud * 255).astype(np.uint8)).resize((sz * S, sz * S), Image.LANCZOS), np.float32) / 255
        nn = np.asarray(Image.fromarray((mudn * 255).astype(np.uint8)).resize((sz, sz), Image.LANCZOS), np.float32) / 255
        A = np.tile(a, (H * S // (sz * S) + 2, W * S // (sz * S) + 2))[:H * S, :W * S]
        L = crack_lines(A, 0.08, 0.1)
        L = np.asarray(Image.fromarray((L * 255).astype(np.uint8)).resize((W, H), Image.LANCZOS), np.float32) / 255
        N = np.tile(nn, (H // sz + 2, W // sz + 2, 1))[:H, :W]
        return L, N
    fine, nf = layer(40)                                            # cells ~1 cm, as tempered glass crazes
    coarse, nc = layer(120)                                         # and the longer cracks it runs along, ~3 cm
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ix, iy = 0.68 * W, 0.36 * H                                     # where it was hit
    d = np.hypot(xx - ix, yy - iy) / W
    near = np.exp(-d / 0.22)[..., None]
    lines = np.maximum(fine * (0.6 + 0.4 * near[..., 0]), coarse * 0.85)  # crazed all over, brightest round the blow
    # the body: a dark green-grey glass over a dark cabinet, the room reflected (HDRI, blurred), brighter where crazed
    hdr = read_hdr(os.path.join(CC0, SCANS['hdri']))
    hh, hw = hdr.shape[:2]
    ref = hdr[int(hh * 0.3):int(hh * 0.62), int(hw * 0.1):int(hw * 0.45)]
    ref = ref / (1 + ref)                                           # Reinhard
    ref = np.asarray(Image.fromarray((np.clip(ref, 0, 1) * 255).astype(np.uint8)).resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(18)), np.float32) / 255
    body = np.array([0.035, 0.045, 0.045], np.float32) + 0.22 * lin(ref)
    milky = 0.05 * blur(np.dstack([lines] * 3), 2.5)              # light scattered round the cracks
    facet = 0.55 + 0.9 * np.clip((nf[..., 0] - 0.5) * 2 + (nf[..., 1] - 0.5), -0.5, 0.5)[..., None]
    col = body * facet + milky + lines[..., None] * np.array([0.42, 0.45, 0.44], np.float32) * (0.5 + 0.5 * near)  # each cell tilted its own way
    sm = scan('smear', (W, W)); sm = np.vstack([sm, sm])[:H]
    col = col + 0.08 * lin(sm)
    c = (smooth(yy / H, 0.75, 1.0) * 0.5 + 0.08)[..., None] * cover_mask(W, rng, 0.4, 1.0, 4.0)[np.arange(H) % W][..., None]
    col = col * (1 - c) + lin(dust_colour(W)[np.arange(H) % W]) * c
    save_war(srgb(col), 'glass_craze.jpg', 92)
    nm = add_normal(np.dstack([np.full((H, W), 0.5), np.full((H, W), 0.5), np.ones((H, W))]).astype(np.float32),
                    nf * near + nc * (1 - near), 0.35)
    nm = add_normal(nm, height_normal(1 - blur(np.dstack([lines] * 3), 0.7)[..., 0], 2.0), 1.0)
    save_war(nm, 'glass_craze_n.png')


def war_masks():
    """Grey masks Art/build_shop.py samples per vertex (soot, the floor's dirt): mask_streak (Leaking005's streaks, the
    way smoke stains run on a wall), mask_soot (burned_ground_01's charred patches), mask_dirt (dirt_floor's blotches)."""
    os.makedirs(WAR, exist_ok=True)
    st = scan('streak', (512, 256), True)
    Image.fromarray((np.clip(st, 0, 1) * 255).astype(np.uint8), 'L').save(os.path.join(WAR, 'mask_streak.png'))
    so = scan('soot', (512, 512), True); so = smooth(so.mean() - so + 0.1, 0.0, 0.3)
    Image.fromarray((so * 255).astype(np.uint8), 'L').save(os.path.join(WAR, 'mask_soot.png'))
    di = scan('dirt', (512, 512), True); di = blur(np.dstack([di] * 3), 3)[..., 0]
    di = smooth(di.mean() - di + 0.06, 0.0, 0.16)
    Image.fromarray((di * 255).astype(np.uint8), 'L').save(os.path.join(WAR, 'mask_dirt.png'))
    print('[shop tex war] masks', flush=True)


def war():
    for f in (war_tiling, war_atlas, war_signs, war_floor, war_walltile, war_glass, war_masks):
        if len(sys.argv) <= 2 or f.__name__ in sys.argv[2:]: f()


def main():
    os.makedirs(OUT, exist_ok=True)
    only = sys.argv[1:]
    if only[:1] == ['war']:
        war(); return
    for f in (steel, pegboard, wood, formica, terrazzo, walltile, atlas, signs):
        if not only or f.__name__ in only: f()


if __name__ == '__main__':
    main()
