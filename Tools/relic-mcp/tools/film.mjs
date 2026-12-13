// Film a move: run a scenario whose "record <take> every N frames" lines save full-size frames, then put the takes
// side by side in one labelled, looping GIF (the animation recipe's side-on / from-behind / source comparison).
// Node stdlib only: a small PNG reader (8-bit RGB/RGBA, what raylib's ExportImage writes) and a GIF writer ported from
// Art/make_gif.py (median-cut palette, LZW), which needs Blender's Python to load PNGs.
import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";
import { inFolder } from "./game.mjs";

// ---------------------------------------------------------------- PNG in

export function readPng(buf) {
  if (buf.readUInt32BE(0) !== 0x89504e47) throw new Error("not a PNG");
  let pos = 8, w = 0, h = 0, bpp = 3;
  const idat = [];
  while (pos < buf.length) {
    const len = buf.readUInt32BE(pos), type = buf.toString("latin1", pos + 4, pos + 8), data = buf.subarray(pos + 8, pos + 8 + len);
    if (type === "IHDR") {
      w = data.readUInt32BE(0); h = data.readUInt32BE(4);
      if (data[8] !== 8 || (data[9] !== 2 && data[9] !== 6) || data[12] !== 0) throw new Error("PNG isn't 8-bit RGB/RGBA, non-interlaced");
      bpp = data[9] === 6 ? 4 : 3;
    } else if (type === "IDAT") idat.push(data);
    else if (type === "IEND") break;
    pos += 12 + len;
  }
  const stride = w * bpp, raw = zlib.inflateSync(Buffer.concat(idat)), px = new Uint8Array(h * stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], src = y * (stride + 1) + 1, o = y * stride;
    for (let x = 0; x < stride; x++) {
      const a = x >= bpp ? px[o + x - bpp] : 0, b = y ? px[o + x - stride] : 0, c = x >= bpp && y ? px[o + x - stride - bpp] : 0;
      let v = raw[src + x];
      if (f === 1) v += a;
      else if (f === 2) v += b;
      else if (f === 3) v += (a + b) >> 1;
      else if (f === 4) { const p = a + b - c, pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }
      px[o + x] = v & 255;
    }
  }
  if (bpp === 3) return { w, h, px };
  const rgb = new Uint8Array(w * h * 3);   // the game's frames are opaque: alpha dropped
  for (let i = 0; i < w * h; i++) { rgb[i * 3] = px[i * 4]; rgb[i * 3 + 1] = px[i * 4 + 1]; rgb[i * 3 + 2] = px[i * 4 + 2]; }
  return { w, h, px: rgb };
}

// ---------------------------------------------------------------- pictures

function resize(img, w, h) {
  // shortcut: nearest neighbour, as make_gif.py; box-filter if scaled-down GIFs shimmer
  if (img.w === w && img.h === h) return img;
  const px = new Uint8Array(w * h * 3);
  for (let y = 0; y < h; y++) {
    const sy = Math.min(Math.floor((y + 0.5) * img.h / h), img.h - 1);
    for (let x = 0; x < w; x++) {
      const s = (sy * img.w + Math.min(Math.floor((x + 0.5) * img.w / w), img.w - 1)) * 3, d = (y * w + x) * 3;
      px[d] = img.px[s]; px[d + 1] = img.px[s + 1]; px[d + 2] = img.px[s + 2];
    }
  }
  return { w, h, px };
}

// 5x7 font from make_gif.py: 7 rows per glyph, each a base-32 digit whose 5 bits are the pixels, left = high bit.
const FONT_CHARS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -_.,:/()+";
const FONT_ROWS = ("EHHVHHH UHHUHHU EHGGGHE SIHHHIS VGGUGGV VGGUGGG EHGNHHF HHHVHHH E44444E 72222IC " +
  "HIKOKIH GGGGGGV HRLLHHH HHPLJHH EHHHHHE UHHUGGG EHHHLID UHHUKIH FGGE11U V444444 " +
  "HHHHHHE HHHHHA4 HHHLLLA HHA4AHH HHA4444 V1248GV EHJLPHE 4C4444E EH1248V V2421HE " +
  "26AIV22 VGU11HE 68GUHHE V124888 EHHEHHE EHHF12C 0000000 000V000 000000V 00000CC " +
  "0000C48 0CC0CC0 01248G0 2488842 8422248 044V440").split(" ");

/** White text with a black outline at (x, y), s pixels per font pixel, clipped to the box [x, xEnd) of img. */
function drawLabel(img, text, x, y, s, xEnd) {
  const cols = 6 * text.length * s, rows = 7 * s;
  const on = (cx, cy) => {   // font pixel under (cx, cy) in label space
    if (cx < 0 || cy < 0 || cx >= cols || cy >= rows) return false;
    const i = Math.floor(cx / s / 6), col = Math.floor(cx / s) % 6, row = Math.floor(cy / s);
    if (col === 5) return false;
    const k = FONT_CHARS.indexOf(text[i].toUpperCase());
    return (parseInt(FONT_ROWS[k < 0 ? 36 : k][row], 32) >> (4 - col)) & 1;
  };
  for (let cy = -1; cy <= rows; cy++)
    for (let cx = -1; cx <= cols; cx++) {
      const px = x + cx, py = y + cy;
      if (px < x - 1 || px >= xEnd || px < 0 || py < 0 || py >= img.h) continue;
      let v = -1;
      if (on(cx, cy)) v = 255;
      else for (let dy = -1; dy <= 1 && v < 0; dy++) for (let dx = -1; dx <= 1; dx++) if (on(cx + dx, cy + dy)) { v = 0; break; }
      if (v >= 0) img.px.fill(v, (py * img.w + px) * 3, (py * img.w + px) * 3 + 3);
    }
}

// ---------------------------------------------------------------- GIF out

function medianCut(sample, n) {
  // sample: flat RGB; boxes of pixel indices, the widest split at its median until there are n
  const range = (b) => {
    const lo = [255, 255, 255], hi = [0, 0, 0];
    for (const i of b) for (let c = 0; c < 3; c++) { const v = sample[i * 3 + c]; if (v < lo[c]) lo[c] = v; if (v > hi[c]) hi[c] = v; }
    const d = [hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]], ch = d.indexOf(Math.max(...d));
    return { r: d[ch], ch };
  };
  const boxes = [Array.from({ length: sample.length / 3 }, (_, i) => i)], ranges = [range(boxes[0])];
  while (boxes.length < n) {
    let i = 0;
    for (let k = 1; k < ranges.length; k++) if (ranges[k].r > ranges[i].r) i = k;
    if (ranges[i].r === 0) break;   // every box is one colour
    const [b] = boxes.splice(i, 1), [{ ch }] = ranges.splice(i, 1);
    b.sort((p, q) => sample[p * 3 + ch] - sample[q * 3 + ch]);
    for (const half of [b.slice(0, b.length >> 1), b.slice(b.length >> 1)]) { boxes.push(half); ranges.push(half.length > 1 ? range(half) : { r: 0, ch: 0 }); }
  }
  return boxes.map((b) => [0, 1, 2].map((c) => Math.round(b.reduce((s, i) => s + sample[i * 3 + c], 0) / b.length)));
}

export function lzwEncode(ix, mcs = 8) {
  const clear = 1 << mcs, eoi = clear + 1, out = [];
  let acc = 0, nacc = 0, table = new Map(), next = eoi + 1, size = mcs + 1;
  const put = (code) => { acc |= code << nacc; nacc += size; while (nacc >= 8) { out.push(acc & 255); acc >>>= 8; nacc -= 8; } };
  put(clear);
  let prefix = ix[0];
  for (let k = 1; k < ix.length; k++) {
    const b = ix[k], key = prefix << 8 | b, code = table.get(key);
    if (code !== undefined) { prefix = code; continue; }
    put(prefix);
    if (next < 4096) {
      table.set(key, next++);
      if (next > 1 << size && size < 12) size++;   // the decoder grows one code later than we add
    } else { put(clear); table = new Map(); next = eoi + 1; size = mcs + 1; }
    prefix = b;
  }
  put(prefix);
  put(eoi);
  if (nacc) out.push(acc & 255);
  return Uint8Array.from(out);
}

/** frames: [{ w, h, px RGB }] all the same size; delay in centiseconds. Returns { gif, palette, indices } (the last two for tests). */
export function encodeGif(frames, delay) {
  const { w, h } = frames[0], step = Math.max(1, Math.floor(frames.length * w * h / 300000));   // palette from ~300k sampled pixels
  const sample = [];
  for (const f of frames) for (let i = 0; i < w * h; i += step) sample.push(f.px[i * 3], f.px[i * 3 + 1], f.px[i * 3 + 2]);
  const pal = [...medianCut(Uint8Array.from(sample), 254), [0, 0, 0], [255, 255, 255]];   // exact black and white for labels
  while (pal.length < 256) pal.push([0, 0, 0]);
  const cache = new Int16Array(32768).fill(-1);   // nearest colour per 5-5-5 cell: 256 tries per cell, not per pixel
  const nearest = (r, g, b) => {
    const key = (r >> 3) << 10 | (g >> 3) << 5 | b >> 3;
    if (cache[key] < 0) {
      const cr = (r & ~7) + 4, cg = (g & ~7) + 4, cb = (b & ~7) + 4;
      let best = 0, bd = Infinity;
      for (let i = 0; i < 256; i++) { const d = (pal[i][0] - cr) ** 2 + (pal[i][1] - cg) ** 2 + (pal[i][2] - cb) ** 2; if (d < bd) { bd = d; best = i; } }
      cache[key] = best;
    }
    return cache[key];
  };
  const chunks = [Buffer.from("GIF89a"), Buffer.from([w & 255, w >> 8, h & 255, h >> 8, 0xf7, 0, 0]), Buffer.from(pal.flat()),
    Buffer.from([0x21, 0xff, 0x0b, ...Buffer.from("NETSCAPE2.0"), 3, 1, 0, 0, 0])];   // loop forever
  const indices = [];
  for (const f of frames) {
    const ix = new Uint8Array(w * h);
    for (let i = 0; i < w * h; i++) {
      const r = f.px[i * 3], g = f.px[i * 3 + 1], b = f.px[i * 3 + 2];
      ix[i] = r === 255 && g === 255 && b === 255 ? 255 : r === 0 && g === 0 && b === 0 ? 254 : nearest(r, g, b);
    }
    indices.push(ix);
    chunks.push(Buffer.from([0x21, 0xf9, 4, 0, delay & 255, delay >> 8, 0, 0, 0x2c, 0, 0, 0, 0, w & 255, w >> 8, h & 255, h >> 8, 0, 8]));
    const data = lzwEncode(ix);
    for (let s = 0; s < data.length; s += 255) { const part = data.subarray(s, s + 255); chunks.push(Buffer.from([part.length]), Buffer.from(part)); }
    chunks.push(Buffer.from([0]));
  }
  chunks.push(Buffer.from([0x3b]));
  return { gif: Buffer.concat(chunks), palette: pal, indices };
}

// ---------------------------------------------------------------- columns side by side

/**
 * columns: [{ label, files: [png paths in order], fps }]. GIF frame i shows each column at time i/fps0 (fps0: the
 * first column's), so columns at other rates (a source clip at 24 fps) keep real time; a column that runs out holds
 * its last frame. Columns are scaled to the tallest one's height, then scale applies to the whole picture.
 */
export function filmGif(columns, { scale = 1, delay } = {}) {
  const fps0 = columns[0].fps, cache = new Map();
  const load = (f) => { if (!cache.has(f)) cache.set(f, readPng(fs.readFileSync(f))); return cache.get(f); };
  const firsts = columns.map((c) => load(c.files[0]));
  const H = Math.max(...firsts.map((f) => f.h));
  const widths = firsts.map((f) => Math.round(f.w * H / f.h)), W = widths.reduce((a, b) => a + b, 0);
  const x0 = [0]; for (const cw of widths) x0.push(x0[x0.length - 1] + cw);
  const n = Math.max(...columns.map((c) => Math.ceil(c.files.length * fps0 / c.fps)));
  const oh = Math.max(1, Math.round(H * scale)), ow = Math.max(1, Math.round(W * scale)), s = Math.max(1, Math.floor(oh / 240));
  const frames = [];
  for (let i = 0; i < n; i++) {
    const f = { w: W, h: H, px: new Uint8Array(W * H * 3) };
    columns.forEach((c, k) => {
      const img = resize(load(c.files[Math.min(Math.floor(i * c.fps / fps0 + 1e-6), c.files.length - 1)]), widths[k], H);   // a crop that changed size mid-take still fits
      for (let y = 0; y < H; y++) f.px.set(img.px.subarray(y * widths[k] * 3, (y + 1) * widths[k] * 3), (y * W + x0[k]) * 3);
    });
    const out = resize(f, ow, oh);
    columns.forEach((c, k) => drawLabel(out, c.label, Math.round(x0[k] * ow / W) + 3, 3, s, Math.round(x0[k + 1] * ow / W)));
    frames.push(out);
  }
  const d = delay ?? Math.max(2, Math.round(100 / fps0));   // centiseconds; browsers slow anything under 2
  return { ...encodeGif(frames, d), frames: n, width: ow, height: oh, delay: d };
}

// ---------------------------------------------------------------- the tool

/** The script's "record <name> ... frames" lines, in order: the takes. */
export function takes(script) {
  return script.split(/\r?\n/).map((l) => l.split("#")[0].trim().split(/\s+/))
    .filter((w) => w[0]?.toLowerCase() === "record" && w.length > 2 && w.slice(2).includes("frames"))
    .map((w) => { const e = w.indexOf("every"); return { name: w[1], every: e > 0 ? Math.max(1, parseInt(w[e + 1], 10) || 3) : 3 }; });
}

export default [
  {
    name: "film",
    description: `Film a move and get one side-by-side looping GIF, a column per take, labelled (the animation recipe's GIFs). Runs a scenario (name: Art/scenarios/<name>.txt, or script text) headless and deterministically; every "record <take> every N frames" line in it is a take, saved full size as Art/shots/<folder>/<take>/f0000.png... and laid left to right in script order. Movement is camera-relative, so write each take whole: reset with at/face, set its camera, record, move, stop. Side-on and from behind:
  level test_level.json
  at 30 0.05 30 | face -1 0 | camera 90 0.1 4 | record side every 3 frames | hold right | wait 1 | release all | stop
  at 30 0.05 30 | face -1 0 | camera 0 0.15 4 | record behind every 3 frames | hold forward | wait 1 | release all | stop
(one command per line; | here only to fit; under camera 90 "right" is the way they face). Copy Art/scenarios/film_frames.txt. "every 3" plays at exactly real speed (GIF delays are whole hundredths of a second: every 2 plays 11% fast). columns: extra columns from folders of PNGs, e.g. the source on its own skeleton from Art/render_skeleton_source.py's seq mode (blender_run; <out>/side and <out>/back, at Blender's scene rate, usually 24 fps): they're resampled by time to match. scale shrinks the whole GIF (whole-frame "full" takes are big). The GIF is Art/shots/<folder>/film.gif (folder: the scenario's name, or mcp_film for script text); pictures: the GIF, then each take's strip.`,
    inputSchema: { type: "object", properties: {
      name: { type: "string" }, script: { type: "string" },
      columns: { type: "array", items: { type: "object", required: ["label", "dir"], properties: { label: { type: "string" }, dir: { type: "string", description: "folder of PNGs (name order), in the project" }, fps: { type: "number", description: "default 24" } } } },
      scale: { type: "number" }, timeout: { type: "integer" } } },
    async run(a, ctx) {
      let name, file;
      if (a.script != null) { name = "mcp_film"; file = path.join(ctx.scratch, "mcp_film.txt"); fs.writeFileSync(file, a.script); }
      else {
        name = ctx.safeName(a.name ?? "");
        file = path.join(ctx.root, "Art", "scenarios", name + ".txt");
        if (!fs.existsSync(file)) throw new Error(`No Art/scenarios/${name}.txt`);
      }
      const list = takes(fs.readFileSync(file, "utf8"));
      if (!list.length) throw new Error('the script has no "record <take> every N frames" line: nothing to film');
      const extra = (a.columns ?? []).map((c) => {
        const dir = ctx.inRoot(c.dir);
        const files = fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => /\.png$/i.test(f)).sort().map((f) => path.join(dir, f)) : [];
        if (!files.length) throw new Error(`no PNGs in ${c.dir}`);
        return { label: c.label, files, fps: c.fps ?? 24 };
      });
      const out = path.join(ctx.root, "Art", "shots", name);
      const { r } = await inFolder(ctx, out, ["--scenario", file, "--out", out], { timeoutSec: a.timeout ?? 600 });
      const report = fs.existsSync(path.join(out, "scenario_report.txt")) ? fs.readFileSync(path.join(out, "scenario_report.txt"), "utf8") : "";
      const text = [`film ${name}: scenario exit ${r.code}${r.timedOut ? " (timed out)" : ""}`];
      text.push(...report.split(/\r?\n/).filter((l) => /ERROR|FAIL|strip /.test(l)).map((l) => "  " + l.trim()));
      const cols = [];
      for (const t of list) {
        const dir = path.join(out, t.name);
        const files = fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => /^f\d+\.png$/.test(f)).sort().map((f) => path.join(dir, f)) : [];
        if (!files.length) text.push(`  take ${t.name}: no frames (did the scenario reach it?)`);
        else cols.push({ label: t.name, files, fps: 60 / t.every });
      }
      if (new Set(list.map((t) => t.every)).size > 1) text.push("  NOTE: the takes use different \"every\": each keeps real time, the GIF runs at the first one's rate");
      if (!cols.length) return { text: [...text, "", report.split(/\r?\n/).slice(-30).join("\n")].join("\n"), isError: true };
      const g = filmGif([...cols, ...extra], { scale: a.scale ?? 1 });
      const gifPath = path.join(out, "film.gif");
      fs.writeFileSync(gifPath, g.gif);
      text.push(`Wrote Art/shots/${name}/film.gif: ${g.width}x${g.height}, ${g.frames} frames at ${g.delay / 100} s, ${(g.gif.length / 1024).toFixed(0)} KB; columns: ${[...cols, ...extra].map((c) => `${c.label} (${c.files.length})`).join(", ")}`);
      const strips = cols.map((c) => path.join(out, c.label + ".png")).filter((p) => fs.existsSync(p));
      return { text: text.join("\n"), images: [gifPath, ...strips], isError: r.code !== 0 || cols.length < list.length };
    },
  },
];
