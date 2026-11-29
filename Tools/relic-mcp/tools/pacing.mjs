// Pacing curve: what a playthrough is made of, second by second (climbing, combat, dialogue, running, quiet,
// dying), as a picture and a summary, with subtitle readability checks. Built from the event log of a played
// run: the flow-field bot by default, or any recording (a play session, an F9 save, a bot run) given in `from`.
import fs from "node:fs";
import path from "node:path";
import { csvSplit, levelPath, rel, writePng } from "../lib.mjs";

const CLIMB = new Set(["Hanging", "ClimbingUp", "OnPole", "Swinging", "WallClimb", "Shimmying", "OnLadder"]);
const KINDS = ["dying", "combat", "climbing", "dialogue", "running", "quiet"];
const COLOR = { dying: [200, 40, 40], combat: [235, 120, 30], climbing: [70, 140, 230], dialogue: [170, 90, 210], running: [80, 190, 110], quiet: [70, 70, 78] };
const WEIGHT = { dying: 1, combat: 0.9, climbing: 0.6, dialogue: 0.3, running: 0.35, quiet: 0.05 };
const READ_CPS = 15;   // characters a second a player reads comfortably

function readEvents(file) {
  const lines = fs.readFileSync(file, "utf8").split(/\r?\n/).filter((l) => l.trim());
  return lines.slice(1).map((l) => { const c = csvSplit(l); return { frame: +c[0], t: +c[1], source: c[2], kind: c[3], detail: (c[4] ?? "").replace(/^"|"$/g, "") }; });
}

function settingNumber(ctx, name, fallback) {
  const m = fs.readFileSync(path.join(ctx.root, "Game", "GameSettings.cs"), "utf8").match(new RegExp(`\\b${name}\\s*=\\s*(-?[\\d.]+)f?`));
  return m ? Number(m[1]) : fallback;
}

async function replayEvents(ctx, rec, out) {
  fs.rmSync(out, { recursive: true, force: true });
  const r = await ctx.game(["--replay", rec, "--out", out], { timeoutSec: 900 });
  const ev = path.join(out, "events.csv");
  if (!fs.existsSync(ev)) throw new Error(`replaying ${rel(ctx.root, rec)} gave no events (exit ${r.code}): ${(r.stderr || r.stdout).slice(-600)}`);
  return ev;
}

export function analyse(events, { subtitleTime = 5, end } = {}) {
  const last = Math.max(end ?? 0, ...events.map((e) => e.t), 1);
  const secs = Math.ceil(last);
  const player = events.filter((e) => /^Player#/.test(e.source) && e.kind === "state").map((e) => {
    const m = e.detail.match(/(\w+) -> (\w+) at (-?[\d.]+) (-?[\d.]+) (-?[\d.]+)/);
    return m && { t: e.t, from: m[1], to: m[2], pos: [+m[3], +m[4], +m[5]] };
  }).filter(Boolean);
  // the player's state and speed over time, from its state changes (each one says where it happened)
  const stateAt = (t) => { let s = player[0]?.from ?? "Grounded"; for (const p of player) { if (p.t > t) break; s = p.to; } return s; };
  const speedAt = (t) => {
    let a = null, b = null;
    for (const p of player) { if (p.t <= t) a = p; else { b = p; break; } }
    if (!a || !b) return 0;
    const d = Math.hypot(b.pos[0] - a.pos[0], b.pos[2] - a.pos[2]);
    return d / Math.max(0.05, b.t - a.t);
  };
  // subtitles: when each shows and how long it can stay up (replaced by the next, or its own time runs out)
  const subs = events.filter((e) => /^Subtitle: /.test(e.detail)).map((e) => ({ t: e.t, text: e.detail.replace(/^Subtitle: ['"]?/, "").replace(/['"]$/, "") }));
  const lineTime = (s) => Math.min(Math.max(1.4 + s.length * 0.06, 2.2), subtitleTime + 1);
  subs.forEach((s, i) => {
    const next = subs[i + 1]?.t ?? Infinity;
    const conversation = next - s.t <= lineTime(s.text) + 0.15;   // the next line came on the conversation's clock
    s.planned = conversation ? lineTime(s.text) : Math.max(subtitleTime, lineTime(s.text));   // as Hud.Say: long lines stay up longer
    s.shown = Math.min(s.planned, next - s.t);
    s.needed = 0.3 + s.text.length / READ_CPS;
  });
  const near = (kinds, t, w = 1) => events.some((e) => kinds(e) && e.t >= t - w && e.t < t + 1 + w);
  const isCombat = (e) => ["fired", "shot", "hurt", "killed"].includes(e.kind) || (/^Enemy/.test(e.source) && e.kind === "state");
  const isDeath = (e) => e.kind === "died" || (e.kind === "respawned" && e.t > 0.5);
  const timeline = [];
  for (let s = 0; s < secs; s++) {
    const mid = s + 0.5, st = stateAt(mid);
    let kind = "quiet";
    if (near(isDeath, s, 0.5)) kind = "dying";
    else if (near(isCombat, s, 0.5)) kind = "combat";
    else if (CLIMB.has(st)) kind = "climbing";
    else if (subs.some((x) => mid >= x.t && mid < x.t + x.shown)) kind = "dialogue";
    else if (st === "Airborne" || speedAt(mid) > 1) kind = "running";
    timeline.push(kind);
  }
  const intensity = timeline.map((k, i) => { let sum = 0, n = 0; for (let j = Math.max(0, i - 1); j <= Math.min(timeline.length - 1, i + 1); j++) { sum += WEIGHT[timeline[j]]; n++; } return sum / n; });
  const beats = [
    ...subs.map((s) => ({ t: s.t, kind: "dialogue", what: `"${s.text.length > 60 ? s.text.slice(0, 57) + "..." : s.text}"` })),
    ...events.filter((e) => e.kind === "picked up").map((e) => ({ t: e.t, kind: "treasure", what: `picked up ${e.detail}`.trim() })),
    ...events.filter(isDeath).map((e) => ({ t: e.t, kind: "death", what: `${e.kind} ${e.detail}`.trim() })),
    ...events.filter((e) => /checkpoint/i.test(e.kind + e.detail) && e.kind !== "added").map((e) => ({ t: e.t, kind: "checkpoint", what: e.detail })),
    ...events.filter((e) => e.source === "story" && /^Loaded/.test(e.detail) && e.t > 0.5).map((e) => ({ t: e.t, kind: "level", what: e.detail })),
  ].sort((a, b) => a.t - b.t);
  // longest stretch of nothing but running about or standing (no climbing, combat, dialogue, beats)
  let best = { from: 0, to: 0 }, start = 0;
  for (let i = 0; i <= timeline.length; i++) {
    const calm = i < timeline.length && (timeline[i] === "quiet" || timeline[i] === "running") && !beats.some((b) => b.t >= i && b.t < i + 1);
    if (!calm) { if (i - start > best.to - best.from) best = { from: start, to: i }; start = i + 1; }
  }
  return { secs, timeline, intensity, beats, subs, quietest: best };
}

function picture(file, a) {
  const pxs = Math.max(2, Math.min(10, Math.floor(1800 / Math.max(1, a.secs))));
  const W = Math.max(300, a.secs * pxs), H = 220, band = 46, top = 60, plot = H - top - 10;
  const rgb = new Uint8Array(W * H * 3);
  const set = (x, y, c) => { if (x < 0 || y < 0 || x >= W || y >= H) return; const i = (y * W + x) * 3; rgb[i] = c[0]; rgb[i + 1] = c[1]; rgb[i + 2] = c[2]; };
  for (let i = 0; i < W * H; i++) { rgb[i * 3] = 22; rgb[i * 3 + 1] = 23; rgb[i * 3 + 2] = 28; }
  a.timeline.forEach((k, s) => { for (let x = s * pxs; x < (s + 1) * pxs; x++) for (let y = 4; y < 4 + band; y++) set(x, y, COLOR[k]); });
  for (let s = 0; s < a.secs; s += 10) for (let y = 0; y < H; y += 2) set(s * pxs, y, [60, 60, 66]);   // 10 s ticks
  for (const b of a.beats) { const x = Math.round(b.t * pxs), c = b.kind === "death" ? [255, 70, 70] : b.kind === "treasure" ? [255, 215, 80] : b.kind === "dialogue" ? [220, 170, 255] : [255, 255, 255]; for (let y = 50; y < 58; y++) { set(x, y, c); set(x + 1, y, c); } }
  for (let y = top; y < H - 10; y += 4) set(0, y, [90, 90, 96]);
  let prev = null;
  a.intensity.forEach((v, s) => {
    const x = s * pxs + Math.floor(pxs / 2), y = Math.round(top + plot - v * plot);
    if (prev) { const steps = Math.max(Math.abs(x - prev[0]), Math.abs(y - prev[1]), 1); for (let k = 0; k <= steps; k++) { const px = Math.round(prev[0] + (x - prev[0]) * k / steps), py = Math.round(prev[1] + (y - prev[1]) * k / steps); set(px, py, [240, 240, 240]); set(px, py + 1, [240, 240, 240]); } }
    prev = [x, y];
  });
  writePng(file, W, H, rgb);
}

export default [
  {
    name: "pacing",
    description: "A level's pacing, second by second: climbing, combat, dialogue, running about, quiet, dying, from a played run's event log. Picture: a coloured band per second (red dying, orange combat, blue climbing, purple dialogue, green running, grey quiet), beat ticks (purple subtitles, gold treasure, red deaths, white checkpoints/levels), an intensity line, 10 s grid. Summary: share of each, the longest calm stretch, the beats, subtitles that go before they can be read (~15 characters a second). Plays the flow-field bot for `seconds` (default 120) unless `from` gives a run: a folder with events.csv or a .relicrec (bot run, play session, F9 save), or a .relicrec/.csv path. A bot doesn't hesitate or read like a person: for human pacing use a play session or a recording of real play.",
    attachDefault: 1,
    inputSchema: { type: "object", properties: { level: { type: "string" }, seconds: { type: "number" }, from: { type: "string" } } },
    async run(a, ctx) {
      if (!a.level && !a.from) throw new Error("give a level (the bot plays it) or from (a run to read)");
      const name = a.level ? path.basename(levelPath(ctx, a.level), ".json") : path.basename(a.from).replace(/\.\w+$/, "");
      const out = path.join(ctx.root, "Art", "shots", `mcp_pacing_${name}`);
      let eventsFile, source;
      if (a.from) {
        const f = ctx.inRoot(a.from);
        if (!fs.existsSync(f)) throw new Error(`no ${a.from}`);
        await ctx.buildGame();
        if (f.endsWith(".csv")) eventsFile = f;
        else if (f.endsWith(".relicrec")) eventsFile = await replayEvents(ctx, f, path.join(out, "replay"));
        else if (fs.existsSync(path.join(f, "events.csv"))) eventsFile = path.join(f, "events.csv");
        else {
          const rec = fs.readdirSync(f).find((x) => x.endsWith(".relicrec"));
          if (!rec) throw new Error(`${a.from} has no events.csv or recording`);
          eventsFile = await replayEvents(ctx, path.join(f, rec), path.join(out, "replay"));
        }
        source = rel(ctx.root, f);
      } else {
        await ctx.buildGame();
        const lv = path.basename(levelPath(ctx, a.level));
        const secs = Math.max(10, Math.min(1800, a.seconds ?? 120));
        const bot = path.join(out, "bot");
        fs.rmSync(out, { recursive: true, force: true });
        ctx.progress?.(0, 2, `the flow-field bot plays ${lv} for ${secs} s`);
        const r = await ctx.game(["--fuzz", lv, "--flowbot", "--seconds", String(secs), "--out", bot], { timeoutSec: secs * 4 + 300 });
        const rec = ["run.relicrec", "fail.relicrec"].map((x) => path.join(bot, x)).find((x) => fs.existsSync(x));
        if (!rec) throw new Error(`the bot run saved no recording (exit ${r.code}): ${(r.stderr || r.stdout).slice(-600)}`);
        ctx.progress?.(1, 2, "replaying the run for its events");
        eventsFile = await replayEvents(ctx, rec, path.join(out, "replay"));
        source = `the flow-field bot, ${secs} s (${rel(ctx.root, rec)})`;
      }
      const events = readEvents(eventsFile);
      const an = analyse(events, { subtitleTime: settingNumber(ctx, "SubtitleTime", 5) });
      fs.mkdirSync(out, { recursive: true });
      const png = path.join(out, "pacing.png");
      picture(png, an);
      const share = KINDS.map((k) => { const n = an.timeline.filter((x) => x === k).length; return n ? `${k} ${Math.round((n / an.secs) * 100)}% (${n} s)` : null; }).filter(Boolean);
      const fmtT = (t) => `${Math.floor(t / 60)}:${String(Math.floor(t % 60)).padStart(2, "0")}`;
      const unread = an.subs.filter((s) => s.shown < s.needed);
      const lines = [
        `Pacing of ${source}: ${an.secs} s, ${events.length} events`,
        `Made of: ${share.join(", ")}`,
        `Average intensity ${(an.intensity.reduce((x, y) => x + y, 0) / Math.max(1, an.intensity.length)).toFixed(2)} (0 quiet .. 1 dying)`,
        `Longest calm stretch (nothing but running about or standing): ${an.quietest.to - an.quietest.from} s, ${fmtT(an.quietest.from)}-${fmtT(an.quietest.to)}`,
        `Beats (${an.beats.length}):`, ...an.beats.slice(0, 40).map((b) => `  ${fmtT(b.t)}  ${b.kind}: ${b.what}`),
        unread.length ? `Subtitles that go before they can be read (${unread.length}):` : "Every subtitle stays up long enough to read.",
        ...unread.map((s) => `  ${fmtT(s.t)}  ${s.shown.toFixed(1)} s on screen, needs ~${s.needed.toFixed(1)} s (${s.text.length} characters): "${s.text.slice(0, 70)}"`),
        `Events: ${rel(ctx.root, eventsFile)}`,
      ];
      return { text: lines.join("\n"), images: [png] };
    },
  },
];
