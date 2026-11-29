// Self-check for levelfile.mjs: every level survives a rewrite with all its comments in place, and an edit only
// loses the comments on the line it changed.   node Tools/relic-mcp/levelfile.test.mjs
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { readLevel, writeLevel } from "./levelfile.mjs";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "relic-levelfile-"));
let failed = 0;
const ok = (cond, msg) => { console.log(`${cond ? "PASS" : "FAIL"}  ${msg}`); if (!cond) failed++; };
const commentLines = (f) => fs.readFileSync(f, "utf8").split(/\r?\n/).filter((l) => l.includes("//")).map((l) => l.slice(l.indexOf("//")).trim());

for (const name of fs.readdirSync(path.join(root, "Content", "Levels")).filter((f) => f.endsWith(".json"))) {
  const src = path.join(root, "Content", "Levels", name), copy = path.join(tmp, name);
  fs.copyFileSync(src, copy);
  const before = readLevel(copy);
  const lost = writeLevel(copy, before);
  const after = readLevel(copy);
  ok(lost.length === 0 && JSON.stringify(after.data) === JSON.stringify(before.data), `${name}: rewrite keeps the data and all comments (${lost.length} lost)`);
  ok(JSON.stringify(commentLines(copy)) === JSON.stringify(commentLines(src)), `${name}: the ${commentLines(src).length} comments are all there, in the same order`);
  // the comment above the first box must still be right above it
  const lines = fs.readFileSync(copy, "utf8").split(/\r?\n/);
  const firstBox = lines.findIndex((l) => /^\s*\{.*"position"/.test(l));
  const srcLines = fs.readFileSync(src, "utf8").split(/\r?\n/);
  const srcFirstBox = srcLines.findIndex((l) => /^\s*\{.*"position"/.test(l));
  if (firstBox > 0 && /^\s*\/\//.test(srcLines[srcFirstBox - 1])) ok(lines[firstBox - 1].trim() === srcLines[srcFirstBox - 1].trim(), `${name}: "${srcLines[srcFirstBox - 1].trim()}" still sits above the first box`);
}

// an edit: change the first box, which has a comment above it; the comment must stay right above it
const t = path.join(tmp, "test_level.json");
const lv = readLevel(t);
const before = commentLines(t).length;
lv.data.boxes[0].color = "#123456";
const lost = writeLevel(t, lv);
ok(lost.length === 0 && commentLines(t).length === before, `edit: all ${before} comments kept (${lost.length} lost)`);
ok(fs.readFileSync(t, "utf8").split(/\r?\n/).some((l, i, a) => l.trim() === "// Ground" && a[i + 1].includes("#123456")), "edit: the comment stays right above the box that was edited");
ok(readLevel(t).data.boxes[0].color === "#123456", "edit: the change is saved");

fs.rmSync(tmp, { recursive: true, force: true });
console.log(failed ? `${failed} failed` : "all passed");
process.exit(failed ? 1 : 0);
