// Self-check for the film tool's picture code (tools/film.mjs): PNG reading through every row filter, the GIF
// writer read back by a small independent decoder, and the take list.
//   node Tools/relic-mcp/film.test.mjs
import zlib from "node:zlib";
import { readPng, encodeGif, lzwEncode, takes } from "./tools/film.mjs";

let failed = 0;
const ok = (c, m) => { console.log(`${c ? "PASS" : "FAIL"}  ${m}`); if (!c) failed++; };
let seed = 1;
const rand = () => (seed = (seed * 1103515245 + 12345) >>> 0) >>> 16 & 255;   // fixed, so runs are the same

// A PNG whose rows use filters 0-4 in turn, written here the way the spec says, read back by readPng.
function png(w, h, bpp, px) {
  const stride = w * bpp, raw = Buffer.alloc(h * (stride + 1));
  for (let y = 0; y < h; y++) {
    const f = y % 5;
    raw[y * (stride + 1)] = f;
    for (let x = 0; x < stride; x++) {
      const at = (yy, xx) => (yy < 0 || xx < 0 ? 0 : px[yy * stride + xx]);
      const a = at(y, x - bpp), b = at(y - 1, x), c = at(y - 1, x - bpp), p = a + b - c;
      const pred = [0, a, b, (a + b) >> 1, Math.abs(p - a) <= Math.abs(p - b) && Math.abs(p - a) <= Math.abs(p - c) ? a : Math.abs(p - b) <= Math.abs(p - c) ? b : c][f];
      raw[y * (stride + 1) + 1 + x] = (px[y * stride + x] - pred) & 255;
    }
  }
  const chunk = (type, data) => { const len = Buffer.alloc(4); len.writeUInt32BE(data.length); return Buffer.concat([len, Buffer.from(type), data, Buffer.alloc(4)]); };   // CRC not checked
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = bpp === 4 ? 6 : 2;
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunk("IHDR", ihdr), chunk("IDAT", zlib.deflateSync(raw)), chunk("IEND", Buffer.alloc(0))]);
}
for (const bpp of [3, 4]) {
  const w = 7, h = 11, px = Uint8Array.from({ length: w * h * bpp }, rand);
  const got = readPng(png(w, h, bpp, px));
  ok(got.w === w && got.h === h && got.px.every((v, i) => v === px[Math.floor(i / 3) * bpp + i % 3]), `readPng undoes filters 0-4 (${bpp === 4 ? "RGBA" : "RGB"})`);
}

// GIF: an independent LZW decoder and reader (global palette only, as encodeGif writes).
function lzwDecode(data, mcs = 8) {
  const clear = 1 << mcs, eoi = clear + 1, out = [];
  let pos = 0, acc = 0, nacc = 0, size = mcs + 1, table = null, prev = null;
  for (;;) {
    while (nacc < size) { acc |= data[pos++] << nacc; nacc += 8; }
    const code = acc & ((1 << size) - 1);
    acc >>>= size; nacc -= size;
    if (code === clear) { table = Array.from({ length: clear }, (_, i) => [i]).concat([[], []]); size = mcs + 1; prev = null; continue; }
    if (code === eoi) return Uint8Array.from(out);
    if (!(code < table.length || (code === table.length && prev))) throw new Error("bad LZW code");
    const entry = code < table.length ? table[code] : [...prev, prev[0]];
    out.push(...entry);
    if (prev) { if (table.length < 4096) table.push([...prev, entry[0]]); if (table.length === 1 << size && size < 12) size++; }
    prev = entry;
  }
}
function readGif(buf) {
  if (buf.toString("latin1", 0, 6) !== "GIF89a") throw new Error("no GIF89a header");
  let pos = 13 + 768;
  const frames = [], delays = [];
  while (buf[pos] !== 0x3b) {
    const image = buf[pos] === 0x2c;
    if (buf[pos] === 0x21 && buf[pos + 1] === 0xf9) delays.push(buf.readUInt16LE(pos + 4));
    const mcs = image ? buf[pos + 10] : 0;
    pos += image ? 11 : 2;
    const blob = [];
    while (buf[pos]) { blob.push(...buf.subarray(pos + 1, pos + 1 + buf[pos])); pos += 1 + buf[pos]; }
    pos++;
    if (image) frames.push(lzwDecode(blob, mcs));
  }
  return { w: buf.readUInt16LE(6), h: buf.readUInt16LE(8), frames, delays };
}

const frames = [0, 1, 2].map((k) => ({ w: 32, h: 24, px: Uint8Array.from({ length: 32 * 24 * 3 }, (_, i) => [(i / 3 % 32) * 8, Math.floor(i / 96) * 10, k * 100][i % 3]) }));
const g = encodeGif(frames, 5);
const back = readGif(g.gif);
ok(back.w === 32 && back.h === 24 && back.frames.length === 3 && back.delays.every((d) => d === 5), "GIF header, frame count and delays read back");
ok(back.frames.every((f, k) => f.length === g.indices[k].length && f.every((v, i) => v === g.indices[k][i])), "GIF frames decode to the indices written");
const worst = Math.max(...frames.flatMap((f, k) => Array.from(g.indices[k], (ix, i) => Math.max(...[0, 1, 2].map((c) => Math.abs(g.palette[ix][c] - f.px[i * 3 + c]))))));
ok(worst <= 24, `palette colours stay close to the picture (worst channel off by ${worst})`);
ok(Buffer.compare(g.gif, encodeGif(frames, 5).gif) === 0, "the same frames give the same bytes");

// Noise fills the 4096-code table many times over (resets); a long run grows codes to 12 bits.
const noise = Uint8Array.from({ length: 190000 }, (_, i) => (i < 90000 ? rand() : 0));
ok(Buffer.compare(Buffer.from(lzwDecode(lzwEncode(noise))), Buffer.from(noise)) === 0, "LZW round trip through table resets and 12-bit codes");

const t = takes("level x\nrecord side every 3 frames  # a take\nrecord strip every 2\nRECORD behind every 2 full frames\nrecord frames every 4\n");
ok(JSON.stringify(t) === JSON.stringify([{ name: "side", every: 3 }, { name: "behind", every: 2 }]), "takes: only record lines with frames after the name, in order");

console.log(failed ? `${failed} FAILED` : "all passed");
process.exit(failed ? 1 : 0);
