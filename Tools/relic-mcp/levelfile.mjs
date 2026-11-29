// Level files: JSON with // comments and trailing commas (Game/Level.cs reads them that way).
import fs from "node:fs";

/** Strip comments and trailing commas outside strings, then JSON.parse. */
export function parseLevelText(text) {
  let out = "", i = 0, inStr = false;
  while (i < text.length) {
    const c = text[i];
    if (inStr) {
      out += c;
      if (c === "\\") { out += text[i + 1] ?? ""; i += 2; continue; }
      if (c === '"') inStr = false;
      i++; continue;
    }
    if (c === '"') { inStr = true; out += c; i++; continue; }
    if (c === "/" && text[i + 1] === "/") { while (i < text.length && text[i] !== "\n") i++; continue; }
    if (c === "/" && text[i + 1] === "*") { i = text.indexOf("*/", i + 2); i = i < 0 ? text.length : i + 2; continue; }
    out += c; i++;
  }
  out = out.replace(/,(\s*[\]}])/g, "$1");
  return JSON.parse(out);
}

/** Where a line's `//` comment starts (outside strings), or -1. */
function commentAt(line) {
  let inStr = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (inStr) { if (c === "\\") i++; else if (c === '"') inStr = false; continue; }
    if (c === '"') inStr = true;
    else if (c === "/" && line[i + 1] === "/") return i;
  }
  return -1;
}

const squash = (code) => code.replace(/\s+/g, "").replace(/,$/, "");

/** A line of code reduced to what it means, so the same element matches however it was spaced or ordered. */
function norm(code) {
  let s = code.trim().replace(/,$/, "").trim();
  if (/[[{]$/.test(s)) return s.replace(/\s+/g, "");          // an opening line: `"boxes": [`
  for (const t of [s, `{${s}}`]) { try { return compact(parseLevelText(t)); } catch { } }
  return s.replace(/\s+/g, "");
}

export function readLevel(file) {
  const text = fs.readFileSync(file, "utf8");
  const lines = text.split(/\r?\n/);
  const header = [];
  for (const line of lines) { if (/^\s*\/\//.test(line)) header.push(line); else if (line.trim()) break; }
  // Comments inside the body remember the line they sit on or above, so a rewrite can put them back.
  const comments = [];
  let pending = [], prev = null;
  for (const line of lines.slice(header.length)) {
    if (!line.trim()) continue;
    if (/^\s*\/\//.test(line)) { pending.push(line.trim()); continue; }
    const at = commentAt(line);
    const code = at >= 0 ? line.slice(0, at) : line;
    if (!code.trim()) continue;
    comments.push({ key: norm(code), raw: squash(code), prev, above: pending, trailing: at >= 0 ? line.slice(at).trim() : null });
    prev = norm(code);
    pending = [];
  }
  const tail = pending;   // comments after the last line of code
  const innerComments = comments.reduce((n, c) => n + c.above.length + (c.trailing ? 1 : 0), 0) + tail.length;
  return { data: parseLevelText(text), header, comments: comments.filter((c) => c.above.length || c.trailing), tail, innerComments, crlf: text.includes("\r\n") };
}

function compact(v) {
  if (Array.isArray(v)) return "[" + v.map(compact).join(", ") + "]";
  if (v && typeof v === "object") return "{" + Object.entries(v).map(([k, x]) => JSON.stringify(k) + ": " + compact(x)).join(", ") + "}";
  return JSON.stringify(v);
}

/** The editor's style: one top-level key per line, one array element (a box, a decor piece) per line. */
function render(v, ind, depth) {
  const c = compact(v);
  if (depth >= 2 || c.length <= 200 || v === null || typeof v !== "object") return c;
  const pad = " ".repeat(ind + 2);
  if (Array.isArray(v)) return "[\n" + v.map((x) => pad + render(x, ind + 2, depth + 1)).join(",\n") + "\n" + " ".repeat(ind) + "]";
  return "{\n" + Object.entries(v).map(([k, x]) => pad + JSON.stringify(k) + ": " + render(x, ind + 2, depth + 1)).join(",\n") + "\n" + " ".repeat(ind) + "}";
}

/**
 * Writes the level in the editor's style, putting each comment back on or above the line it was with (matched by
 * what that line means, in the original order). Returns the comments whose line is gone (an edited or removed element).
 */
export function writeLevel(file, { data, header, comments = [], tail = [], crlf }) {
  const nl = crlf ? "\r\n" : "\n";
  const body = render(data, 0, 0).split("\n");
  const keys = body.map(norm), squashed = body.map(squash);
  const above = body.map(() => []), trailing = body.map(() => null);
  const lost = [];
  let from = 0;
  for (const c of comments) {
    let i = keys.indexOf(c.key, from);
    // a line the source spread over several lines and the writer put on one: the writer's line starts with it
    // ...or the other way round: the source started an object on one line that the writer opens on its own line
    const starts = (j) => (c.raw.length >= 3 && squashed[j].startsWith(c.raw)) || (/[[{]$/.test(squashed[j]) && squashed[j].length >= 4 && c.raw.startsWith(squashed[j]));
    if (i < 0) for (let j = from; j < body.length && i < 0; j++) if (starts(j)) i = j;
    if (i < 0) i = keys.indexOf(c.key);   // moved earlier: still better beside its line than lost
    // its own line was edited: keep it where it was, right after the line that came before it
    if (i < 0 && c.above.length && c.prev != null) { const p = keys.indexOf(c.prev, Math.max(0, from - 1)); if (p >= 0 && p + 1 < body.length) { i = p + 1; c.trailing = null; } }
    if (i < 0) { lost.push(...c.above, ...(c.trailing ? [c.trailing] : [])); continue; }
    above[i].push(...c.above);
    if (c.trailing) trailing[i] = c.trailing;
    from = i + 1;
  }
  const out = [...header];
  body.forEach((line, i) => {
    const pad = line.match(/^\s*/)[0];
    for (const c of above[i]) out.push(pad + c);
    out.push(trailing[i] ? `${line} ${trailing[i]}` : line);
  });
  out.push(...tail);
  fs.writeFileSync(file, (out.join("\n") + "\n").replace(/\n/g, nl));
  return lost;
}

/** "boxes[12].position[1]" -> ["boxes", 12, "position", 1] */
export function parsePath(p) {
  const parts = [];
  for (const m of String(p).matchAll(/([^.[\]]+)|\[(\d+)\]/g)) parts.push(m[2] !== undefined ? Number(m[2]) : /^\d+$/.test(m[1]) ? Number(m[1]) : m[1]);
  if (!parts.length) throw new Error(`empty path "${p}"`);
  return parts;
}
