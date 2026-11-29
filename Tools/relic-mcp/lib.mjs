// Small helpers shared by the tool modules.
import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";

export const SKIP_DIRS = new Set(["bin", "obj", ".git", "build", "node_modules", ".vs", "LevelBackups", "__pycache__"]);

/** Every file under dir (absolute paths), skipping build output and Art/shots. */
export function walk(dir, root, out = []) {
  let entries;
  try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return out; }
  for (const e of entries) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) {
      if (SKIP_DIRS.has(e.name)) continue;
      const rel = path.relative(root, p).replace(/\\/g, "/");
      if (rel === "Art/shots" || rel === "Art/baselines") continue;
      walk(p, root, out);
    } else out.push(p);
  }
  return out;
}

export const rel = (root, p) => path.relative(root, p).replace(/\\/g, "/");

/** A glob like "Game/*.cs" or "**\/*Enemy*.cs" as a RegExp over root-relative paths. */
export function globRe(glob) {
  let s = "";
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i];
    if (c === "*" && glob[i + 1] === "*") { s += ".*"; i++; if (glob[i + 1] === "/") i++; }
    else if (c === "*") s += "[^/]*";
    else if (c === "?") s += "[^/]";
    else if (c === "{") s += "(";
    else if (c === "}") s += ")";
    else if (c === ",") s += "|";
    else s += c.replace(/[.+^$()|[\]\\]/g, "\\$&");
  }
  return new RegExp("^" + s + "$", "i");
}

export function readLines(file) { return fs.readFileSync(file, "utf8").split(/\r?\n/); }

/** A simple CSV line split that understands "quoted, fields". */
export function csvSplit(line) {
  const out = []; let cur = "", q = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) { if (c === '"') { if (line[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += c; }
    else if (c === '"') q = true;
    else if (c === ",") { out.push(cur); cur = ""; }
    else cur += c;
  }
  out.push(cur);
  return out;
}

// ---------------------------------------------------------------- PNG writer (RGB, 8-bit)

const CRC = new Int32Array(256).map((_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c; });
function crc32(buf) { let c = -1; for (const b of buf) c = CRC[(c ^ b) & 255] ^ (c >>> 8); return (c ^ -1) >>> 0; }
function chunk(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
}
/** rgb: Uint8Array of width*height*3. */
export function writePng(file, width, height, rgb) {
  const raw = Buffer.alloc((width * 3 + 1) * height);
  for (let y = 0; y < height; y++) {
    raw[y * (width * 3 + 1)] = 0;
    Buffer.from(rgb.buffer, rgb.byteOffset + y * width * 3, width * 3).copy(raw, y * (width * 3 + 1) + 1);
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0); ihdr.writeUInt32BE(height, 4); ihdr[8] = 8; ihdr[9] = 2;
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", ihdr), chunk("IDAT", zlib.deflateSync(raw)), chunk("IEND", Buffer.alloc(0))]));
}

/** Level file name -> absolute path in Content/Levels (only plain names). */
export function levelPath(ctx, level) {
  const name = String(level ?? "").replace(/\.json$/i, "");
  ctx.safeName(name);
  const p = path.join(ctx.root, "Content", "Levels", name + ".json");
  if (!fs.existsSync(p)) throw new Error(`No level ${name}.json in Content/Levels`);
  return p;
}
