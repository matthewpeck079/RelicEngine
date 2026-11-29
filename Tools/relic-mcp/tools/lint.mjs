// Visual-mistake checks straight from a level file (no game needed), and a picture sweep for looking it over.
// Collision boxes are axis-aligned in this engine ("turn" only turns a box's model within it), so every check
// works on the boxes as they collide: position = centre, size = full extents.
import fs from "node:fs";
import path from "node:path";
import { levelPath } from "../lib.mjs";
import { readLevel } from "../levelfile.mjs";

const v3 = (a) => (Array.isArray(a) && a.length >= 3 ? a.map(Number) : null);
const f2 = (n) => (Math.round(n * 100) / 100).toFixed(2).replace(/\.00$/, "");
const at = (x, y, z) => `${f2(x)} ${f2(y)} ${f2(z)}`;

function boxesOf(data) {
  return (data.boxes ?? []).map((b, i) => {
    const p = v3(b.position) ?? [0, 0, 0], s = v3(b.size) ?? [0, 0, 0];
    return {
      i, b, p, s, solid: b.solid !== false, hidden: !!b.hidden, climbable: !!b.climbable,
      min: [p[0] - s[0] / 2, p[1] - s[1] / 2, p[2] - s[2] / 2], max: [p[0] + s[0] / 2, p[1] + s[1] / 2, p[2] + s[2] / 2],
      name: b.tag || b.model || b.style || "box",
      plain: !b.model && !["rock", "tree", "pipe", "ladder", "bar", "rope"].includes(b.style),   // drawn as a flat-faced box
    };
  });
}

const overlapXZ = (a, b) => Math.max(0, Math.min(a.max[0], b.max[0]) - Math.max(a.min[0], b.min[0])) * Math.max(0, Math.min(a.max[2], b.max[2]) - Math.max(a.min[2], b.min[2]));
const insideXZ = (bx, x, z, pad = 0) => x >= bx.min[0] - pad && x <= bx.max[0] + pad && z >= bx.min[2] - pad && z <= bx.max[2] + pad;
const inside = (bx, q, pad = 0) => q[0] > bx.min[0] + pad && q[0] < bx.max[0] - pad && q[1] > bx.min[1] + pad && q[1] < bx.max[1] - pad && q[2] > bx.min[2] + pad && q[2] < bx.max[2] - pad;

/** The highest solid top under a point (at or below y + tol), or null. */
function supportUnder(solids, x, y, z, tol = 0.05) {
  let best = null;
  for (const s of solids) if (insideXZ(s, x, z) && s.max[1] <= y + tol && (best === null || s.max[1] > best.max[1])) best = s;
  return best;
}

export function lint(data) {
  const boxes = boxesOf(data);
  const solids = boxes.filter((b) => b.solid);
  const visible = solids.filter((b) => !b.hidden);
  const floor = Math.min(...boxes.map((b) => b.min[1]), 0);
  const water = typeof data.waterLevel === "number" ? data.waterLevel : null;
  const out = [];
  const add = (kind, severity, what, where, why) => out.push({ kind, severity, what, where, why });

  // sizes and duplicates
  const seen = new Map();
  for (const b of boxes) {
    if (b.s.some((v) => !(v > 0))) add("bad size", "problem", `box #${b.i} ${b.name}: size ${b.s.join(" ")}`, at(...b.p), "a size of zero or less can't be drawn or collided with");
    const key = [...b.p, ...b.s].map((v) => v.toFixed(2)).join(",");
    if (seen.has(key)) add("duplicate", "problem", `box #${b.i} ${b.name} is the same as #${seen.get(key)}`, at(...b.p), "two identical boxes: double collision and flickering faces");
    else seen.set(key, b.i);
  }

  // floating solids: boxes that touch nothing which leads down to the ground. Things set into a wall, a bridge of
  // slabs resting on each other, a wall beside a floor: all held up through what they touch.
  const grounded = new Set(), gapOf = new Map();
  for (const b of visible) {
    if (b.min[1] <= floor + 0.05 || (water !== null && b.min[1] <= water + 0.3)) { grounded.add(b); continue; }
    let support = null;
    for (const s of solids) if (s !== b && overlapXZ(s, b) > 0 && s.max[1] <= b.min[1] + 0.05 && (!support || s.max[1] > support.max[1])) support = s;
    const gap = support ? b.min[1] - support.max[1] : b.min[1] - floor;
    if (gap <= 0.3) grounded.add(b); else gapOf.set(b, { gap, support });
  }
  const touch = (a, c, pad = 0.05) => [0, 1, 2].every((k) => a.min[k] <= c.max[k] + pad && c.min[k] <= a.max[k] + pad);
  const held = new Set(grounded), queue = [...grounded];
  while (queue.length) {
    const a = queue.pop();
    for (const c of visible) if (!held.has(c) && touch(a, c)) { held.add(c); queue.push(c); }
  }
  for (const b of visible) {
    if (held.has(b)) continue;
    const { gap, support } = gapOf.get(b);
    add("floating", b.climbable ? "check" : "problem", `box #${b.i} ${b.name} (${b.s.map(f2).join(" x ")})`, at(b.p[0], b.min[1], b.p[2]),
      `it touches nothing that leads to the ground; its bottom is ${f2(gap)} m above ${support ? `#${support.i} ${support.name}` : "the lowest floor"}${b.climbable ? " (a climbable ledge can hang free: check it's meant)" : ""}`);
  }

  // coplanar faces of flat boxes overlapping: they flicker (z-fighting)
  const flat = visible.filter((b) => b.plain);
  for (let x = 0; x < flat.length; x++) for (let y = x + 1; y < flat.length; y++) {
    const a = flat[x], c = flat[y];
    if (Math.abs(a.max[1] - c.max[1]) < 0.003 && overlapXZ(a, c) > 0.01 && !(a.min[1] >= c.max[1] || c.min[1] >= a.max[1]))
      add("z-fighting", "check", `tops of #${a.i} ${a.name} and #${c.i} ${c.name} at the same height overlap ${f2(overlapXZ(a, c))} m²`, at(a.p[0], a.max[1], a.p[2]), "two faces in the same place flicker; raise one by a centimetre");
    for (const [axis, o1, o2] of [[0, 1, 2], [2, 0, 1]]) for (const side of ["min", "max"]) {
      if (Math.abs(a[side][axis] - c[side][axis]) > 0.003) continue;
      const area = Math.max(0, Math.min(a.max[o1], c.max[o1]) - Math.max(a.min[o1], c.min[o1])) * Math.max(0, Math.min(a.max[o2], c.max[o2]) - Math.max(a.min[o2], c.min[o2]));
      if (area > 0.05) add("z-fighting", "check", `${side === "min" ? "-" : "+"}${"xyz"[axis]} sides of #${a.i} ${a.name} and #${c.i} ${c.name} line up, overlapping ${f2(area)} m²`, at(a[side][0] ?? a.p[0], a.p[1], a.p[2]), "two faces in the same place flicker; move one by a centimetre");
    }
  }

  // scenery models swallowed by solid boxes
  for (const [i, d] of (data.decor ?? []).entries()) {
    if (!["model", "box"].includes(d.shape)) continue;
    const p = v3(d.position), s = v3(d.size);
    if (!p || !s) continue;
    const min = [p[0] - s[0] / 2, p[1], p[2] - s[2] / 2], max = [p[0] + s[0] / 2, p[1] + s[1], p[2] + s[2] / 2];   // decor position = bottom centre
    const eater = visible.find((b) => b.min.every((v, k) => v <= min[k] + 0.01) && b.max.every((v, k) => v >= max[k] - 0.01));
    if (eater) add("hidden decor", "problem", `decor #${i} ${d.model ?? d.shape}`, at(...p), `it's entirely inside #${eater.i} ${eater.name}, so it can't be seen`);
  }

  // treasure and glints: buried, or floating
  const points = [...(data.treasures ?? []).map((q) => ["treasure", q, 3.0]), ...(data.glints ?? []).map((q) => ["glint", q, 0.25])];
  for (const [kind, q, maxGap] of points.map(([k, q, g]) => [k, v3(q), g]).filter(([, q]) => q)) {
    const inSolid = visible.find((b) => inside(b, q, 0.05));
    if (inSolid) { add("buried", "problem", `${kind} at ${at(...q)}`, at(...q), `it's inside #${inSolid.i} ${inSolid.name}: nobody can reach or see it`); continue; }
    const s = supportUnder(solids, q[0], q[1], q[2], 0.15);
    const gap = s ? q[1] - s.max[1] : q[1] - floor;
    if (gap > maxGap) add("floating", kind === "glint" ? "problem" : "check", `${kind} at ${at(...q)}`, at(...q), `${f2(gap)} m above ${s ? `#${s.i} ${s.name}` : "the lowest floor"}${kind === "glint" ? " (glints sit on the surface)" : ""}`);
  }

  // the start
  const sp = v3(data.playerSpawn);
  if (sp) {
    const body = [sp[0], sp[1] + 0.9, sp[2]];
    const blocker = solids.find((b) => inside(b, body, 0.02));
    if (blocker) add("spawn", "problem", "the player start", at(...sp), `the player's body would be inside #${blocker.i} ${blocker.name}`);
    const s = supportUnder(solids, sp[0], sp[1], sp[2], 0.2);
    if (!s || sp[1] - s.max[1] > 0.5) add("spawn", "check", "the player start", at(...sp), s ? `${f2(sp[1] - s.max[1])} m above #${s.i} ${s.name}: the player drops at the start` : "nothing solid under it");
  }

  // exits and checkpoints you can't stand in (non-solid zones need somewhere to stand inside them)
  for (const z of boxes.filter((b) => !b.solid && (b.b.goToLevel || b.b.checkpoint))) {
    const standable = solids.some((s) => s !== z && overlapXZ(s, z) > 0.04 && s.max[1] >= z.min[1] - 1.8 && s.max[1] <= z.max[1]);
    if (!standable) add("zone", "problem", `${z.b.goToLevel ? `exit to ${z.b.goToLevel}` : "checkpoint"} zone #${z.i} ${z.name}`, at(...z.p), "no floor under or in it at a height where the player's body would touch it");
  }
  return out;
}

/** Spread spots for pictures: the floor (lowest place to stand with head room, above water) at points on a grid over the level, plus the start. */
function sweepSpots(data, count) {
  const boxes = boxesOf(data).filter((b) => b.solid && !b.hidden && Math.min(b.s[0], b.s[2]) >= 1.5 && b.b.style !== "tree");
  if (!boxes.length) return [];
  const x0 = Math.min(...boxes.map((b) => b.min[0])), x1 = Math.max(...boxes.map((b) => b.max[0]));
  const z0 = Math.min(...boxes.map((b) => b.min[2])), z1 = Math.max(...boxes.map((b) => b.max[2]));
  const cx = (x0 + x1) / 2, cz = (z0 + z1) / 2;
  const all = boxesOf(data).filter((b) => b.solid);
  const cands = [];
  const k = Math.ceil(Math.sqrt(count * 3));
  for (let i = 0; i < k; i++) for (let j = 0; j < k; j++) {
    // the inner 70%: a level's outer edge is usually backdrop (cliffs and walls round it), not where you play
    const x = x0 + (x1 - x0) * (0.15 + 0.7 * (i + 0.5) / k), z = z0 + (z1 - z0) * (0.15 + 0.7 * (j + 0.5) / k);
    const water = typeof data.waterLevel === "number" ? data.waterLevel : -Infinity;
    const tops = boxes.filter((b) => insideXZ(b, x, z, -0.5) && b.max[1] > water + 0.1).map((b) => b.max[1]).sort((a, b) => a - b);   // lowest first: the floor you walk on, not cliff tops
    const top = tops.find((t) => !all.some((b) => insideXZ(b, x, z) && b.min[1] < t + 2 && b.max[1] > t + 0.05));   // head room
    if (top !== undefined) cands.push([x, top, z]);
  }
  const sp = v3(data.playerSpawn);
  const picked = sp ? [sp] : [];
  while (picked.length < count && cands.length) {   // farthest-point: each next spot as far from the others as it can be
    let bi = 0, bd = -1;
    cands.forEach((c, i) => { const d = Math.min(...picked.map((p) => Math.hypot(p[0] - c[0], p[2] - c[2])), Infinity); if (d > bd) { bd = d; bi = i; } });
    picked.push(cands.splice(bi, 1)[0]);
  }
  return picked.map(([x, y, z]) => {
    const yaw = Math.hypot(cx - x, cz - z) < 1 ? 0 : (Math.atan2(cx - x, cz - z) * 180) / Math.PI;   // look toward the middle
    return [x, y + 0.05, z, (yaw + 360) % 360, 0.35];
  });
}

export default [
  {
    name: "level_lint",
    description: "Check a level file for visual and placement mistakes, without running the game: floating solid boxes (gap under them), boxes of zero size, duplicate boxes, flickering faces (two box faces in the same place), scenery models swallowed by boxes, treasure/glints buried in solids or floating, the start inside or above something, exit/checkpoint zones nobody can stand in. Each finding: kind, problem or check, what, where (x y z), why. Boxes collide axis-aligned ('turn' only turns a model inside its box).",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, kind: { type: "string", description: "only this kind of finding" } } },
    async run(a, ctx) {
      const file = levelPath(ctx, a.level);
      const { data } = readLevel(file);
      let found = lint(data);
      if (a.kind) found = found.filter((f) => f.kind === a.kind);
      if (!found.length) return { text: `${path.basename(file)}: no mistakes found (${(data.boxes ?? []).length} boxes, ${(data.decor ?? []).length} decor).` };
      const kinds = [...new Set(found.map((f) => f.kind))];
      const lines = [`${path.basename(file)}: ${found.filter((f) => f.severity === "problem").length} problems, ${found.filter((f) => f.severity === "check").length} to check`];
      for (const k of kinds) {
        const fs_ = found.filter((f) => f.kind === k).sort((x, y) => (x.severity === "problem" ? 0 : 1) - (y.severity === "problem" ? 0 : 1));
        lines.push(`\n== ${k} (${fs_.length})`);
        for (const f of fs_.slice(0, 40)) lines.push(`  ${f.severity === "problem" ? "PROBLEM" : "check  "} ${f.what} at ${f.where}: ${f.why}`);
        if (fs_.length > 40) lines.push(`  ... ${fs_.length - 40} more (kind: "${k}" lists only these)`);
      }
      return { text: lines.join("\n") };
    },
  },
  {
    name: "level_sweep",
    description: "Pictures from spots spread evenly over a level (the start first, then places on the floor, as far apart as possible), each looking toward the middle, taken by the game itself, so you can look the level over for mistakes. count = how many (default 6, max 16).",
    attachDefault: 3,
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, count: { type: "integer" } } },
    async run(a, ctx) {
      const file = levelPath(ctx, a.level);
      const lv = path.basename(file);
      const spots = sweepSpots(readLevel(file).data, Math.max(1, Math.min(16, a.count ?? 6)));
      if (!spots.length) throw new Error("no places to stand found in this level");
      await ctx.buildGame();
      const out = path.join(ctx.root, "Art", "shots", `mcp_sweep_${path.basename(lv, ".json")}`);
      fs.rmSync(out, { recursive: true, force: true });
      const env = { RELIC_SHOT_SPOTS: spots.map((s) => s.map((v) => v.toFixed(2)).join(",")).join(";") };
      const r = await ctx.game(["--play", lv, "--shots", out], { timeoutSec: 600, env });
      const images = fs.existsSync(out) ? fs.readdirSync(out).filter((f) => /_spot\d+\.png$/.test(f)).sort((x, y) => +x.match(/spot(\d+)/)[1] - +y.match(/spot(\d+)/)[1]).map((f) => path.join(out, f)) : [];
      const list = spots.map((s, i) => `  spot ${i + 1}: feet at ${at(s[0], s[1], s[2])}, looking toward heading ${s[3].toFixed(0)}°${i === 0 ? " (the start)" : ""}`);
      return { text: `exit ${r.code}, ${images.length} of ${spots.length} pictures\n${list.join("\n")}${r.code ? "\n" + (r.stderr || r.stdout).slice(-1500) : ""}`, images, isError: r.code !== 0 || !images.length };
    },
  },
];
