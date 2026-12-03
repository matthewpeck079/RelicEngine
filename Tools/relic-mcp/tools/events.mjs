// Reading what happened (event logs and player traces the game writes) and what a level will make happen.
import fs from "node:fs";
import path from "node:path";
import { csvSplit, readLines, levelPath } from "../lib.mjs";
import { readLevel, parseLevelText } from "../levelfile.mjs";

function csvFiles(ctx, p, want) {
  const abs = ctx.inRoot(p.includes("/") || p.includes("\\") || p.endsWith(".csv") ? p : path.join("Art", "shots", p));
  if (!fs.existsSync(abs)) throw new Error(`${p} not found (give a csv file, or a folder name under Art/shots)`);
  if (!fs.statSync(abs).isDirectory()) return [abs];
  return fs.readdirSync(abs).filter((f) => f.endsWith(".csv")).map((f) => path.join(abs, f)).filter((f) => readLines(f)[0]?.startsWith(want));
}

const pad = (s, n) => String(s).padEnd(n);

export default [
  {
    name: "events_read",
    description: "Read the game's event logs (CSV frame,time,source,kind,detail: arrivals, state changes, damage, shots, zones, story lines). Give a csv path or an Art/shots folder name (reads every events csv in it). Filter by source, kind, text, time range. Counts by kind and source come first. Scenarios write one with 'events <name>'; replays and bots put events.csv in their folder.",
    inputSchema: { type: "object", required: ["path"], properties: {
      path: { type: "string" }, source: { type: "string" }, kind: { type: "string" }, text: { type: "string" },
      from: { type: "number" }, to: { type: "number" }, max: { type: "integer" } } },
    async run(a, ctx) {
      const out = [];
      for (const f of csvFiles(ctx, a.path, "frame,time,source,kind")) {
        const rows = readLines(f).slice(1).filter(Boolean).map(csvSplit).map(([frame, time, source, kind, detail]) => ({ frame: +frame, time: +time, source, kind, detail }));
        const hit = rows.filter((e) =>
          (!a.source || e.source?.toLowerCase().includes(a.source.toLowerCase())) && (!a.kind || e.kind === a.kind) &&
          (!a.text || `${e.source} ${e.kind} ${e.detail}`.toLowerCase().includes(a.text.toLowerCase())) &&
          (a.from == null || e.time >= a.from) && (a.to == null || e.time <= a.to));
        const by = (k) => Object.entries(hit.reduce((m, e) => ((m[e[k]] = (m[e[k]] ?? 0) + 1), m), {})).sort((p, q) => q[1] - p[1]).map(([n, c]) => `${c} ${n}`).join(", ");
        out.push(`== ${path.relative(ctx.root, f)}: ${hit.length} of ${rows.length} events${rows.length ? `, ${rows[0].time}s..${rows.at(-1).time}s` : ""}`);
        out.push(`kinds: ${by("kind")}`, `sources: ${by("source")}`);
        const max = a.max ?? 400;
        out.push(...hit.slice(0, max).map((e) => `${String(e.frame).padStart(6)} ${e.time.toFixed(3).padStart(8)}s  ${pad(e.source, 18)} ${pad(e.kind, 10)} ${e.detail}`));
        if (hit.length > max) out.push(`... ${hit.length - max} more`);
      }
      return { text: out.join("\n") || "No event csv files there." };
    },
  },
  {
    name: "trace_read",
    description: "Read a player trace CSV (time,x,y,z,vx,vy,vz,hspeed,state,on,held) that a scenario's 'trace' or a replay writes: summary (time in each state, peak height, airtime, distance, top speed, what was stood on) plus the rows, filtered by time range or state, every Nth row.",
    inputSchema: { type: "object", required: ["path"], properties: {
      path: { type: "string" }, from: { type: "number" }, to: { type: "number" }, state: { type: "string" },
      every: { type: "integer", description: "keep every Nth row (default: enough for ~120 rows)" } } },
    async run(a, ctx) {
      const out = [];
      for (const f of csvFiles(ctx, a.path, "time,x,y,z")) {
        const head = readLines(f)[0].split(",");
        const rows = readLines(f).slice(1).filter(Boolean).map(csvSplit).map((r) => Object.fromEntries(head.map((h, i) => [h, i < 8 ? +r[i] : r[i]])));
        if (!rows.length) { out.push(`== ${f}: empty`); continue; }
        const dt = rows.length > 1 ? rows[1].time - rows[0].time : 1 / 60;
        const states = {}, on = {};
        let peak = -Infinity, air = 0, dist = 0, top = 0;
        rows.forEach((r, i) => {
          states[r.state] = (states[r.state] ?? 0) + dt;
          if (r.on) on[r.on] = (on[r.on] ?? 0) + dt;
          peak = Math.max(peak, r.y); top = Math.max(top, r.hspeed);
          if (r.state === "Airborne") air += dt;
          if (i) dist += Math.hypot(r.x - rows[i - 1].x, r.z - rows[i - 1].z);
        });
        out.push(`== ${path.relative(ctx.root, f)}: ${rows.length} rows, ${rows[0].time}s..${rows.at(-1).time}s`,
          `states: ${Object.entries(states).map(([s, t]) => `${s} ${t.toFixed(2)}s`).join(", ")}`,
          `peak height ${peak.toFixed(2)} (rise ${(peak - rows[0].y).toFixed(2)} m), airtime ${air.toFixed(2)}s, distance ${dist.toFixed(2)} m, top speed ${top.toFixed(2)} m/s`,
          `start ${[rows[0].x, rows[0].y, rows[0].z].map((n) => n.toFixed(2)).join(" ")}, end ${[rows.at(-1).x, rows.at(-1).y, rows.at(-1).z].map((n) => n.toFixed(2)).join(" ")}`,
          `stood on: ${Object.entries(on).sort((p, q) => q[1] - p[1]).slice(0, 10).map(([s, t]) => `${s} ${t.toFixed(2)}s`).join(", ")}`);
        const sel = rows.filter((r) => (a.from == null || r.time >= a.from) && (a.to == null || r.time <= a.to) && (!a.state || r.state === a.state));
        const every = a.every ?? Math.max(1, Math.ceil(sel.length / 120));
        out.push(head.join(","), ...sel.filter((_, i) => i % every === 0).map((r) => head.map((h) => (typeof r[h] === "number" ? r[h].toFixed(3) : r[h])).join(",")));
      }
      return { text: out.join("\n") || "No trace csv files there." };
    },
  },
  {
    name: "story_events",
    description: "Everything in a level that makes something happen, read from its JSON: the opening subtitle, every box or zone that says something, sets a checkpoint, goes to a level (with cutscene text) or sets off a collapse, plays a bark or hint (story.json), ends the chapter, kills or runs a scripted event (with its event groups), crumbling pieces and collapse groups, the level's markers, enemy waves, the RPG ambush and the rescue plane. With positions, in file order.",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" } } },
    async run(a, ctx) {
      const { data: d } = readLevel(levelPath(ctx, a.level));
      let barks = {};
      try { barks = parseLevelText(fs.readFileSync(path.join(ctx.root, "Content", "story.json"), "utf8")).barks ?? {}; } catch { }   // no story.json: the bark ids still show
      const out = [`${d.name}`];
      if (d.startSubtitle) out.push(`start: subtitle "${d.startSubtitle}"`);
      const xyz = (p) => `[${(p ?? []).map((n) => +(+n).toFixed(2)).join(", ")}]`;
      if (d.markers?.length) out.push(`markers: ${d.markers.length}`, ...d.markers.map((m) => `  "${m.name}" at ${xyz(m.position)}`));
      const at = (b) => `${xyz(b.position)} size [${(b.size ?? []).join(", ")}]`;
      const groups = {};
      for (const sec of ["boxes", "decor"]) (d[sec] ?? []).forEach((b, i) => {
        const what = [];
        if (b.say) what.push(`says ${JSON.stringify(b.say)}`);
        if (b.checkpoint) what.push("checkpoint");
        if (b.order != null) what.push(`order ${b.order}`);
        if (b.bark) what.push(`bark "${b.bark}" (${Object.hasOwn(barks, b.bark) ? `${barks[b.bark]?.length ?? 0} lines` : "not in story.json"})`);
        if (b.hint) what.push(`hint "${b.hint}"`);
        if (b.endChapter) what.push("ends the chapter");
        if (b.kill) what.push("kills");
        if (b.event) what.push(`event ${b.event}${b.when ? ` when ${b.when}` : ""}`);
        if (b.goToLevel) what.push(`goes to ${b.goToLevel}${b.cutsceneText != null ? ` through cutscene ${JSON.stringify(b.cutsceneText)}` : ""}`);
        if (b.collapse) what.push(`sets off collapse "${b.collapse}"`);
        if (b.crumble) what.push(`crumble ${b.crumble}${b.crumbleDelay != null ? ` (${b.crumbleDelay}s)` : ""}`);
        if (b.group) (groups[b.group] ??= []).push(`${sec}[${i}]`);
        if (what.length) out.push(`${sec}[${i}] ${b.tag ? `"${b.tag}" ` : ""}${b.solid === false ? "zone " : ""}${at(b)}${b.once === false ? " (every time)" : ""}: ${what.join("; ")}`);
      });
      for (const [g, list] of Object.entries(groups)) out.push(`${g.includes(".") ? "event" : "collapse"} group "${g}": ${list.length} pieces (${list.slice(0, 12).join(", ")}${list.length > 12 ? "..." : ""})`);
      if (d.enemyWaves) out.push(`enemy waves: ${JSON.stringify(d.enemyWaves)}`);
      if (d.rpgAmbush) out.push(`RPG ambush: ${JSON.stringify(d.rpgAmbush)}`);
      if (d.rescuePlane) out.push(`rescue plane: ${JSON.stringify(d.rescuePlane)}`);
      if (d.guards?.length) out.push(...d.guards.map((g, i) => `guards[${i}]: ${JSON.stringify(g)}`));
      return { text: out.join("\n") };
    },
  },
];
