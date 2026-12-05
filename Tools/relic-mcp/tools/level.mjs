// Reading, querying, editing and mapping level files straight from the JSON (no game needed).
import fs from "node:fs";
import path from "node:path";
import { levelPath, writePng } from "../lib.mjs";
import { readLevel, writeLevel, parsePath } from "../levelfile.mjs";

const GEOMETRY = new Set(["position", "size", "color", "tag", "style", "surface", "solid", "blocksCamera", "hidden", "turn", "flip", "outline", "hazy", "shape", "radius", "radiusTop", "height", "seed", "count", "points", "closed", "barnacles"]);
const isEvent = (b) => b.say || b.checkpoint || b.goToLevel || b.collapse || b.cutsceneText != null;
const r1 = (n) => Math.round(n * 100) / 100;
const fmt = (a) => (Array.isArray(a) ? "[" + a.map((n) => (typeof n === "number" ? r1(n) : n)).join(", ") + "]" : String(a));

function load(ctx, level) { const file = levelPath(ctx, level); return { file, ...readLevel(file) }; }

/** Solid boxes plus the drawn tile map as boxes, with min/max corners. */
function solids(d) {
  const list = [];
  (d.boxes ?? []).forEach((b, i) => {
    if (b.solid === false) return;
    const [x, y, z] = b.position ?? [0, 0, 0], [w, h, dd] = b.size ?? [1, 1, 1];
    list.push({ i, x0: x - w / 2, x1: x + w / 2, z0: z - dd / 2, z1: z + dd / 2, top: y + h / 2, b, tree: b.style === "tree" });
  });
  const tm = d.tileMap;
  if (tm?.cells?.length) {
    const cs = tm.cellSize ?? 2, base = tm.baseY ?? 0;
    for (const [cx, cz, h] of tm.cells) list.push({ i: -1, x0: cx * cs, x1: (cx + 1) * cs, z0: cz * cs, z1: (cz + 1) * cs, top: base + h, b: { tag: "tilemap" } });
  }
  return list;
}

function bounds(list) {
  const b = { x0: Infinity, x1: -Infinity, z0: Infinity, z1: -Infinity, y0: Infinity, y1: -Infinity };
  for (const s of list) { b.x0 = Math.min(b.x0, s.x0); b.x1 = Math.max(b.x1, s.x1); b.z0 = Math.min(b.z0, s.z0); b.z1 = Math.max(b.z1, s.z1); b.y1 = Math.max(b.y1, s.top); b.y0 = Math.min(b.y0, s.top); }
  return b;
}

function match(item, f) {
  for (const [k, v] of Object.entries(f.where ?? {})) {
    const have = item[k];
    if (v === true ? !have : String(have ?? "").toLowerCase() !== String(v).toLowerCase()) return false;
  }
  if (f.tag && !String(item.tag ?? "").toLowerCase().includes(f.tag.toLowerCase())) return false;
  if (f.style && item.style !== f.style && item.shape !== f.style) return false;
  if (f.model && item.model !== f.model) return false;
  if (f.text && !JSON.stringify(item).toLowerCase().includes(f.text.toLowerCase())) return false;
  const p = item.position;
  if (f.region && p) { const [x1, z1, x2, z2] = f.region; if (p[0] < Math.min(x1, x2) || p[0] > Math.max(x1, x2) || p[2] < Math.min(z1, z2) || p[2] > Math.max(z1, z2)) return false; }
  if (f.near && p) { const [x, , z] = f.near.length === 2 ? [f.near[0], 0, f.near[1]] : f.near; if (Math.hypot(p[0] - x, p[2] - z) > (f.radius ?? 5)) return false; }
  return true;
}

const HEIGHT_CHARS = "0123456789abcdefghijklmnopqrstuvwxyz";
function heightChar(top) { if (top < 0) return "_"; const n = Math.floor(top); return n < HEIGHT_CHARS.length ? HEIGHT_CHARS[n] : "#"; }

function heightColor(t) {   // 0..1 low green -> tan -> grey -> white
  const stops = [[0, [52, 88, 44]], [0.35, [120, 130, 70]], [0.6, [150, 120, 90]], [0.85, [170, 170, 165]], [1, [245, 245, 240]]];
  for (let k = 1; k < stops.length; k++) if (t <= stops[k][0]) {
    const [a, ca] = stops[k - 1], [b, cb] = stops[k], f = (t - a) / (b - a || 1);
    return ca.map((c, i) => Math.round(c + (cb[i] - c) * f));
  }
  return stops.at(-1)[1];
}

export default [
  {
    name: "level_list",
    description: "Every level in Content/Levels: name, file size, how many boxes, decor, glints, foliage.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const dir = path.join(ctx.root, "Content", "Levels");
      const rows = fs.readdirSync(dir).filter((f) => f.endsWith(".json")).map((f) => {
        try {
          const { data: d } = readLevel(path.join(dir, f));
          const fol = Object.values(d.foliage ?? {}).reduce((n, l) => n + l.length, 0);
          return `${f.padEnd(24)} "${d.name}"  ${(fs.statSync(path.join(dir, f)).size / 1024).toFixed(0)} KB  boxes ${d.boxes?.length ?? 0}, decor ${d.decor?.length ?? 0}, glints ${d.glints?.length ?? 0}, foliage ${fol}${d.waterLevel != null ? ", water" : ""}${d.enemyWaves ? ", enemyWaves" : ""}`;
        } catch (e) { return `${f}: can't read (${e.message})`; }
      });
      return { text: rows.join("\n") };
    },
  },
  {
    name: "level_read",
    description: "A summary of a level from its JSON: name, spawn, water, lighting, counts, bounds, tags, and every box with behaviour (say, checkpoint, goToLevel, crumble, collapse, climbable, model), glints, treasure, guards, story systems.",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string", description: "e.g. test_level.json" } } },
    async run(a, ctx) {
      const { data: d, header } = load(ctx, a.level);
      const out = [];
      if (header.length) out.push(...header, "");
      out.push(`name: ${d.name}`, `spawn: ${fmt(d.playerSpawn)} yaw ${d.playerSpawnYawDegrees ?? 0}`);
      for (const k of ["startSubtitle", "skyColor", "skyTopColor", "waterLevel", "waveScale", "ambience"]) if (d[k] != null) out.push(`${k}: ${d[k]}`);
      if (d.lighting) out.push(`lighting: ${Object.entries(d.lighting).map(([k, v]) => `${k}=${fmt(v)}`).join(", ")}`);
      const counts = Object.entries(d).filter(([, v]) => Array.isArray(v)).map(([k, v]) => `${k} ${v.length}`);
      if (d.foliage) counts.push(...Object.entries(d.foliage).map(([k, v]) => `foliage.${k} ${v.length}`));
      if (d.tileMap) counts.push(`tileMap cells ${d.tileMap.cells?.length ?? 0} (cell ${d.tileMap.cellSize ?? 2} m, baseY ${d.tileMap.baseY ?? 0})`);
      out.push(`counts: ${counts.join(", ")}`);
      const b = bounds(solids(d));
      if (isFinite(b.x0)) out.push(`solid bounds: x ${r1(b.x0)}..${r1(b.x1)}, z ${r1(b.z0)}..${r1(b.z1)}, tops ${r1(b.y0)}..${r1(b.y1)}`);
      const tags = {};
      for (const x of d.boxes ?? []) tags[x.tag || "(none)"] = (tags[x.tag || "(none)"] ?? 0) + 1;
      out.push(`box tags: ${Object.entries(tags).sort((p, q) => q[1] - p[1]).map(([t, n]) => `${t} ${n}`).join(", ")}`);
      const styles = {};
      for (const x of d.boxes ?? []) styles[x.style ?? "box"] = (styles[x.style ?? "box"] ?? 0) + 1;
      out.push(`box styles: ${Object.entries(styles).map(([t, n]) => `${t} ${n}`).join(", ")}`);
      out.push("", "Boxes with behaviour or extras (index: what):");
      (d.boxes ?? []).forEach((x, i) => {
        const extra = Object.entries(x).filter(([k]) => !GEOMETRY.has(k));
        if (extra.length || x.solid === false) out.push(`  boxes[${i}] ${x.tag ? `"${x.tag}" ` : ""}at ${fmt(x.position)} size ${fmt(x.size)}${x.solid === false ? " (not solid)" : ""}${x.hidden ? " (hidden)" : ""}: ${extra.map(([k, v]) => `${k}=${typeof v === "string" ? JSON.stringify(v.length > 80 ? v.slice(0, 80) + "..." : v) : fmt(v)}`).join(", ")}`);
      });
      for (const k of ["glints", "treasures", "ammoPickups"]) if (d[k]?.length) out.push("", `${k}:`, ...d[k].map((p, i) => `  ${k}[${i}] ${fmt(p)}`));
      if (d.guards?.length) out.push("", "guards:", ...d.guards.map((g, i) => `  guards[${i}] ${g.type ?? "Mercenary"} at ${fmt(g.position)} ${JSON.stringify(g)}`));
      for (const k of ["enemyWaves", "rpgAmbush", "rescuePlane"]) if (d[k]) out.push("", `${k}: ${JSON.stringify(d[k])}`);
      const lights = (d.decor ?? []).map((x, i) => [x, i]).filter(([x]) => ["torch", "lantern", "light"].includes(x.shape));
      if (lights.length) out.push("", `lights: ${lights.length}`, ...lights.slice(0, 40).map(([x, i]) => `  decor[${i}] ${x.shape} at ${fmt(x.position)} ${x.color ?? ""}`));
      return { text: out.join("\n") };
    },
  },
  {
    name: "level_query",
    description: "Find boxes or decor in a level by tag (substring), style/shape, model, any property (where: {climbable: true, say: true, surface: 'rock'}), text anywhere in the item, inside a region [x1,z1,x2,z2], or near a point [x,z] / [x,y,z] within radius. Returns index + JSON, ready for level_edit paths like boxes[12].",
    inputSchema: { type: "object", required: ["level"], properties: {
      level: { type: "string" }, section: { type: "string", description: "boxes (default), decor, guards, glints..." },
      tag: { type: "string" }, style: { type: "string" }, model: { type: "string" }, text: { type: "string" },
      where: { type: "object", description: "property: value (true = has it at all)" },
      region: { type: "array", items: { type: "number" } }, near: { type: "array", items: { type: "number" } }, radius: { type: "number" },
      max: { type: "integer" } } },
    async run(a, ctx) {
      const { data: d } = load(ctx, a.level);
      const section = a.section ?? "boxes";
      const list = d[section];
      if (!Array.isArray(list)) throw new Error(`${a.level} has no "${section}" list (has ${Object.keys(d).filter((k) => Array.isArray(d[k])).join(", ")})`);
      const hits = [];
      list.forEach((x, i) => { const item = Array.isArray(x) ? { position: x } : x; if (match(item, a)) hits.push(`${section}[${i}] ${JSON.stringify(x)}`); });
      const max = a.max ?? 150;
      return { text: `${hits.length} of ${list.length} ${section} match.\n` + hits.slice(0, max).join("\n") + (hits.length > max ? `\n... ${hits.length - max} more (raise max)` : "") };
    },
  },
  {
    name: "level_edit",
    description: 'Edit a level JSON with a list of operations, applied in order: {op:"set", path:"boxes[12].position", value:[1,2,3]} (value null deletes the key), {op:"add", section:"boxes", item:{...}} (appends; index shown), {op:"remove", section:"boxes", index:12}. Removes go highest index first if you list several. Backs the old file up to LevelBackups/ first, keeps the header comment, writes in the editor\'s style.',
    inputSchema: { type: "object", required: ["level", "ops"], properties: { level: { type: "string" }, ops: { type: "array", items: { type: "object" } } } },
    async run(a, ctx) {
      const lv = load(ctx, a.level);
      const d = lv.data, done = [];
      const removes = a.ops.filter((o) => o.op === "remove").sort((p, q) => q.index - p.index);
      for (const o of [...a.ops.filter((o) => o.op !== "remove"), ...removes]) {
        if (o.op === "set") {
          const parts = parsePath(o.path);
          let cur = d;
          for (let k = 0; k < parts.length - 1; k++) {
            const p = parts[k];
            if (cur[p] == null) cur[p] = typeof parts[k + 1] === "number" ? [] : {};
            cur = cur[p];
            if (typeof cur !== "object") throw new Error(`${o.path}: ${p} isn't an object or list`);
          }
          const last = parts.at(-1), before = cur[last];
          if (o.value === null) delete cur[last]; else cur[last] = o.value;
          done.push(`set ${o.path}: ${JSON.stringify(before)} -> ${JSON.stringify(o.value)}`);
        } else if (o.op === "add") {
          d[o.section] ??= [];
          if (!Array.isArray(d[o.section])) throw new Error(`${o.section} isn't a list`);
          d[o.section].push(o.item);
          done.push(`added ${o.section}[${d[o.section].length - 1}] ${JSON.stringify(o.item)}`);
        } else if (o.op === "remove") {
          const list = d[o.section];
          if (!Array.isArray(list) || o.index < 0 || o.index >= list.length) throw new Error(`no ${o.section}[${o.index}]`);
          done.push(`removed ${o.section}[${o.index}] ${JSON.stringify(list.splice(o.index, 1)[0])}`);
        } else throw new Error(`unknown op ${JSON.stringify(o)}`);
      }
      const backups = path.join(ctx.root, "LevelBackups");
      fs.mkdirSync(backups, { recursive: true });
      const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19);
      const backup = path.join(backups, `${path.basename(lv.file, ".json")}_${stamp}.json`);
      fs.copyFileSync(lv.file, backup);
      const lost = writeLevel(lv.file, lv);
      const after = readLevel(lv.file);   // must still parse
      const warn = [];
      if (lost.length) warn.push(`note: ${lost.length} comment(s) were on lines this edit changed or removed, so they're gone (the backup has them): ${lost.join(" | ").slice(0, 300)}`);
      else if (lv.innerComments) warn.push(`kept all ${after.innerComments} comment(s) inside the level`);
      // any script named in the header (gen_*.py, port_roblox_level.py...) or a "rerun overwrites" line means generated
      const script = lv.header.join(" ").match(/Art\/(\w+\.py)/)?.[1];
      if (script || lv.header.some((h) => /rerun overwrites/i.test(h))) warn.push(`note: this level is generated by ${script ? "Art/" + script : "a script (see its header)"}; a rerun of it overwrites these edits, so put the change in the script too`);
      return { text: [...done, `saved ${path.basename(lv.file)} (backup ${path.relative(ctx.root, backup)})`, ...warn].join("\n") };
    },
  },
  {
    name: "level_map",
    description: "Top-down map of a level made from its JSON. Text grid: each cell shows the highest solid top in it (0-9 then a-z = meters, _ below 0, # above 35, space = nothing, ~ water) with markers S spawn, C climbable, E event (say/checkpoint/goToLevel/collapse), G glint, T treasure, X guard, A ammo, ^ tree; coordinates on the edges. Also saves a PNG colored by height to Art/shots/mcp_map_<level>.png.",
    inputSchema: { type: "object", required: ["level"], properties: {
      level: { type: "string" }, cell: { type: "number", description: "meters per text cell (default 2)" },
      region: { type: "array", items: { type: "number" }, description: "[x1, z1, x2, z2]" },
      pixels_per_meter: { type: "number", description: "PNG scale (default 4)" } } },
    async run(a, ctx) {
      const { data: d } = load(ctx, a.level);
      const S = solids(d);
      let { x0, x1, z0, z1, y0, y1 } = bounds(S);
      if (a.region) [x0, z0, x1, z1] = [Math.min(a.region[0], a.region[2]), Math.min(a.region[1], a.region[3]), Math.max(a.region[0], a.region[2]), Math.max(a.region[1], a.region[3])];
      if (!isFinite(x0)) return { text: "No solid boxes in this level." };
      const water = d.waterLevel;
      // Tree trunks are tall thin solids: they'd hide the ground's height, so they get their own mark (^).
      const ground = S.filter((s) => !s.tree), trees = S.filter((s) => s.tree);
      const topAt = (cx0, cz0, cx1, cz1) => {
        let t = -Infinity;
        for (const s of ground) if (s.x0 < cx1 && s.x1 > cx0 && s.z0 < cz1 && s.z1 > cz0 && s.top > t) t = s.top;
        return t;
      };
      // ---- text grid (north = -z at the top? the game's +z: keep z growing downward, as numbers read)
      const cs = a.cell ?? 2;
      const cols = Math.ceil((x1 - x0) / cs), rows = Math.ceil((z1 - z0) / cs);
      if (cols * rows > 40000) throw new Error(`${cols}x${rows} cells is too many: raise cell or give a region`);
      const grid = [];
      for (let r = 0; r < rows; r++) {
        const row = [];
        for (let c = 0; c < cols; c++) {
          const t = topAt(x0 + c * cs, z0 + r * cs, x0 + (c + 1) * cs, z0 + (r + 1) * cs);
          row.push(t === -Infinity ? (water != null ? "~" : " ") : water != null && t < water ? "~" : heightChar(t));
        }
        grid.push(row);
      }
      const mark = (p, ch) => { if (!p) return; const c = Math.floor((p[0] - x0) / cs), r = Math.floor((p[2] - z0) / cs); if (r >= 0 && r < rows && c >= 0 && c < cols) grid[r][c] = ch; };
      const points = [];
      for (const s of trees) mark(s.b.position, "^");
      for (const b of d.boxes ?? []) {
        if (b.climbable) mark(b.position, "C");
        if (isEvent(b)) { mark(b.position, "E"); points.push(`E ${fmt(b.position)} ${b.tag ?? ""} ${b.say ? `say "${String(b.say).slice(0, 60)}"` : ""}${b.checkpoint ? " checkpoint" : ""}${b.goToLevel ? ` -> ${b.goToLevel}` : ""}${b.collapse ? ` collapse ${b.collapse}` : ""}`); }
      }
      (d.glints ?? []).forEach((p) => { mark(p, "G"); points.push(`G ${fmt(p)}`); });
      (d.treasures ?? []).forEach((p) => { mark(p, "T"); points.push(`T ${fmt(p)}`); });
      (d.ammoPickups ?? []).forEach((p) => mark(p, "A"));
      (d.guards ?? []).forEach((g) => { mark(g.position, "X"); points.push(`X ${fmt(g.position)} ${g.type ?? ""}`); });
      mark(d.playerSpawn, "S");
      const label = (n) => String(Math.round(n)).padStart(5);
      const lines = [];
      const header = [];
      for (let c = 0; c < cols; c += 5) header.push(String(Math.round(x0 + c * cs)).padEnd(5).slice(0, 5));
      lines.push("x→   " + header.join(""));
      grid.forEach((row, r) => lines.push((r % 5 === 0 ? label(z0 + r * cs) : "     ") + " " + row.join("")));
      // ---- PNG
      const ppm = a.pixels_per_meter ?? 4;
      const W = Math.max(1, Math.round((x1 - x0) * ppm)), H = Math.max(1, Math.round((z1 - z0) * ppm));
      if (W * H > 16e6) throw new Error("picture too big: lower pixels_per_meter");
      const rgb = new Uint8Array(W * H * 3);
      const tops = new Float32Array(W * H).fill(-Infinity);
      for (const s of [...ground].sort((p, q) => p.top - q.top)) {
        const px0 = Math.max(0, Math.floor((s.x0 - x0) * ppm)), px1 = Math.min(W, Math.ceil((s.x1 - x0) * ppm));
        const pz0 = Math.max(0, Math.floor((s.z0 - z0) * ppm)), pz1 = Math.min(H, Math.ceil((s.z1 - z0) * ppm));
        for (let y = pz0; y < pz1; y++) for (let x = px0; x < px1; x++) tops[y * W + x] = s.top;
      }
      for (let k = 0; k < W * H; k++) {
        const t = tops[k];
        let col = t === -Infinity || (water != null && t < water) ? (water != null ? [40, 80, 120] : [20, 20, 24]) : heightColor((t - y0) / (y1 - y0 || 1));
        const x = k % W, y = (k / W) | 0;
        if (t !== -Infinity && x > 0 && y > 0 && (Math.abs(tops[k - 1] - t) > 0.6 || Math.abs(tops[k - W] - t) > 0.6)) col = col.map((c) => c * 0.55);   // ledges
        const wx = x0 + x / ppm, wz = z0 + y / ppm;
        if (Math.abs(wx - Math.round(wx / 10) * 10) < 0.5 / ppm || Math.abs(wz - Math.round(wz / 10) * 10) < 0.5 / ppm) col = col.map((c) => c * 0.8 + 40);   // 10 m grid
        rgb.set(col, k * 3);
      }
      const dot = (p, col, rad = 3) => {
        if (!p) return;
        const cx = Math.round((p[0] - x0) * ppm), cy = Math.round((p[2] - z0) * ppm);
        for (let y = cy - rad; y <= cy + rad; y++) for (let x = cx - rad; x <= cx + rad; x++) if (x >= 0 && y >= 0 && x < W && y < H && (x - cx) ** 2 + (y - cy) ** 2 <= rad * rad) rgb.set(col, (y * W + x) * 3);
      };
      for (const s of trees) dot(s.b.position, [20, 50, 20], Math.max(1, Math.round(Math.min(s.x1 - s.x0, s.z1 - s.z0) * ppm / 2)));
      for (const b of d.boxes ?? []) { if (b.climbable) dot(b.position, [255, 210, 40], 2); if (isEvent(b)) dot(b.position, [240, 60, 220], 3); }
      (d.glints ?? []).forEach((p) => dot(p, [255, 240, 120], 2));
      (d.treasures ?? []).forEach((p) => dot(p, [255, 180, 0], 3));
      (d.guards ?? []).forEach((g) => dot(g.position, [230, 30, 30], 3));
      dot(d.playerSpawn, [40, 160, 255], 4);
      const png = path.join(ctx.root, "Art", "shots", `mcp_map_${path.basename(a.level, ".json")}.png`);
      writePng(png, W, H, rgb);
      const legend = `Map of ${d.name}: x ${r1(x0)}..${r1(x1)} (left→right), z ${r1(z0)}..${r1(z1)} (top→bottom), ${cs} m per cell. Heights: 0-9 a-z meters, _ below 0, # over 35, ~ water${water != null ? ` (level ${water})` : ""}.\nMarkers: S spawn, C climbable, E event, G glint, T treasure, X guard, A ammo, ^ tree. PNG: ${W}x${H} px, ${ppm} px/m, blue dot spawn, magenta events, yellow climbable, red guards, dark green trees, darker edges = ledges, 10 m grid.`;
      return { text: `${legend}\n\n${lines.join("\n")}\n\nPoints:\n${points.join("\n") || "  none"}`, images: [png] };
    },
  },
];
