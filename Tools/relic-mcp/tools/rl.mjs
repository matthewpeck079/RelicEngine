// Learning bots (Tools/relic-rl): EA SEED-style curiosity playtesting agents trained on a level with PPO. They're
// paid for reaching places rarely reached, so they push into every corner, and report sequence breaks (standing where
// the map tool says nobody can get), stuck spots, deaths and exits, each with a recording that replays exactly.
// Training runs in the background on the AI drive (RELIC_AI_HOME, default H:\RelicEngineAI) with its own copy of the
// game, so it never locks the build and keeps going if this server stops.
import { spawn, spawnSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const HOME = process.env.RELIC_AI_HOME || "H:\\RelicEngineAI";
const PY = path.join(HOME, "venv", "Scripts", "python.exe");
const RUNS = path.join(HOME, "runs");

function need() {
  if (!fs.existsSync(PY)) throw new Error(`no learning tools at ${HOME} (expected ${PY}); set RELIC_AI_HOME if they're somewhere else`);
}
const readJson = (f) => { try { return JSON.parse(fs.readFileSync(f, "utf8")); } catch { return null; } };
function runDir(name) {
  need();
  if (name) {
    if (!/^[A-Za-z0-9_.-]+$/.test(name)) throw new Error(`"${name}" isn't a run name`);
    const d = path.join(RUNS, name);
    if (!fs.existsSync(d)) throw new Error(`no run ${name} in ${RUNS}`);
    return d;
  }
  const runs = fs.existsSync(RUNS) ? fs.readdirSync(RUNS).filter((r) => fs.existsSync(path.join(RUNS, r, "config.json"))) : [];
  if (!runs.length) throw new Error("no training runs yet: rl_train first");
  return path.join(RUNS, runs.sort((a, b) => fs.statSync(path.join(RUNS, b)).mtimeMs - fs.statSync(path.join(RUNS, a)).mtimeMs)[0]);
}
function statusText(dir) {
  const s = readJson(path.join(dir, "status.json"));
  const log = fs.existsSync(path.join(dir, "train.log")) ? fs.readFileSync(path.join(dir, "train.log"), "utf8").trim().split(/\r?\n/).slice(-12).join("\n") : "";
  if (!s) return `${path.basename(dir)}: starting (no status yet)${log ? "\nlog:\n" + log : ""}`;
  const f = Object.entries(s.findings ?? {}).map(([k, v]) => `${v} ${k}`).join(", ") || "none yet";
  return `${path.basename(dir)} (${s.level}): ${s.state.toUpperCase()}${s.error ? " - " + s.error : ""}\n` +
    `  ${s.steps?.toLocaleString?.() ?? s.steps} steps of ${s.target_steps?.toLocaleString?.() ?? "?"} in ${s.elapsed_min} min (${s.steps_per_s} steps/s, ${s.envs} games)\n` +
    `  reached ${s.cells_reached} cells of 1 m; ${s.deaths} deaths; findings: ${f}\n` +
    `  recent episodes: mean reward ${s.episodes_recent_mean_reward}, mean length ${s.episodes_recent_mean_length} steps; updated ${s.updated}` +
    (s.state === "failed" && log ? `\nlog:\n${log}` : "");
}

export default [
  {
    name: "rl_train",
    description: "Train learning bots on a level in the background (EA-style curiosity playtesting agents, PPO). They're rewarded for reaching places rarely reached, so they push everywhere, and they report sequence breaks (standing where the map says nobody can get), stuck spots, deaths and exits, each saved as an exactly-replayable recording. Uses a copy of the current build on the AI drive, so it never locks the game build. minutes (default 30) or steps; envs = games in parallel (default 6). Check with rl_status, results with rl_report.",
    inputSchema: { type: "object", required: ["level"], properties: {
      level: { type: "string" }, minutes: { type: "number" }, steps: { type: "integer" }, envs: { type: "integer" },
      name: { type: "string", description: "run name (default <level>_<time>)" }, resume: { type: "string", description: "continue this run's training" } } },
    async run(a, ctx) {
      need();
      if (!/^[A-Za-z0-9_-]+\.json$/.test(a.level)) throw new Error(`"${a.level}" isn't a level file name`);
      if (!fs.existsSync(path.join(ctx.root, "Content", "Levels", a.level))) throw new Error(`no level ${a.level}`);
      const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 16);
      const name = a.resume ?? a.name ?? `${a.level.replace(/\.json$/, "")}_${stamp}`;
      if (!/^[A-Za-z0-9_.-]+$/.test(name)) throw new Error(`"${name}" isn't a run name`);
      const dir = path.join(RUNS, name), game = path.join(dir, "game");
      if (!a.resume) {
        if (fs.existsSync(dir)) throw new Error(`run ${name} already exists`);
        await ctx.buildGame();
        fs.cpSync(path.join(ctx.root, "bin", "Debug", "net8.0"), game, { recursive: true });
      } else if (!fs.existsSync(game)) throw new Error(`no run ${name} to resume`);
      fs.rmSync(path.join(dir, "STOP"), { force: true });
      const out = fs.openSync(path.join(dir, "train.log"), "a");
      const args = [path.join(ctx.root, "Tools", "relic-rl", "train.py"), "--game-dir", game, "--level", a.level, "--run-dir", dir,
        "--envs", String(Math.max(1, Math.min(12, a.envs ?? 6))), "--minutes", String(a.steps ? 0 : (a.minutes ?? 30)),
        ...(a.steps ? ["--steps", String(a.steps)] : ["--steps", "100000000"]), ...(a.resume ? ["--resume"] : [])];
      const child = spawn(PY, args, { cwd: path.join(ctx.root, "Tools", "relic-rl"), detached: true, windowsHide: true, stdio: ["ignore", out, out] });
      child.unref();
      fs.writeFileSync(path.join(dir, "pid.txt"), String(child.pid));
      return { text: `Training ${a.level} as run "${name}" (pid ${child.pid}) in ${dir}\n${a.steps ? `${a.steps} steps` : `${a.minutes ?? 30} minutes`}, ${a.envs ?? 6} games in parallel. It keeps going on its own; rl_status for progress, rl_stop to end it early.` };
    },
  },
  {
    name: "rl_status",
    description: "How a training run is going (the latest if run is left out): steps, speed, cells reached, deaths, findings so far, mean reward; with the coverage heatmap.",
    inputSchema: { type: "object", properties: { run: { type: "string" } } },
    attachDefault: 1,
    async run(a) {
      const dir = runDir(a.run);
      const heat = path.join(dir, "heatmap.png");
      return { text: statusText(dir), images: fs.existsSync(heat) ? [heat] : [] };
    },
  },
  {
    name: "rl_report",
    description: "What the learning bots found in a run: the heatmap of where they got to (sequence breaks, stuck spots, deaths and exits marked) and every finding with its position and the recording that shows it (rl_replay plays one).",
    inputSchema: { type: "object", properties: { run: { type: "string" } } },
    attachDefault: 1,
    async run(a, ctx) {
      const dir = runDir(a.run);
      const r = spawnSyncText(PY, [path.join(ctx.root, "Tools", "relic-rl", "report.py"), dir, readJson(path.join(dir, "config.json"))?.level ?? ""]);
      const md = fs.existsSync(path.join(dir, "findings.md")) ? fs.readFileSync(path.join(dir, "findings.md"), "utf8") : "(no findings yet)";
      return { text: `${statusText(dir)}\n\n${md}${r ? "\n" + r : ""}`, images: [path.join(dir, "heatmap.png")].filter((f) => fs.existsSync(f)) };
    },
  },
  {
    name: "rl_replay",
    description: "Play a recording a learning bot saved, with that run's own copy of the game (so it replays exactly): last picture, the last 3 s as a motion strip, trace, events and report. show: true opens it in a window to watch instead.",
    inputSchema: { type: "object", required: ["recording"], properties: { run: { type: "string" }, recording: { type: "string", description: "file name in the run's recordings folder, or a full path inside the run" }, show: { type: "boolean" } } },
    attachDefault: 2,
    async run(a, ctx) {
      const dir = runDir(a.run);
      const rec = path.resolve(path.join(dir, "recordings"), a.recording);
      if (!rec.startsWith(dir + path.sep) || !fs.existsSync(rec)) throw new Error(`no recording ${a.recording} in ${dir}`);
      const exe = path.join(dir, "game", "RelicEngine.exe");
      if (a.show) {
        spawn(exe, ["--replay", rec, "--show"], { cwd: path.dirname(exe), detached: true, stdio: "ignore" }).unref();
        return { text: `Playing ${path.basename(rec)} in a window.` };
      }
      const out = path.join(dir, "replays", path.basename(rec, ".relicrec"));
      fs.rmSync(out, { recursive: true, force: true });
      const r = await ctx.run(exe, ["--replay", rec, "--out", out], { cwd: path.dirname(exe), timeoutSec: 600 });
      const rep = fs.existsSync(path.join(out, "replay_report.txt")) ? fs.readFileSync(path.join(out, "replay_report.txt"), "utf8") : "(no report)";
      const pics = fs.existsSync(out) ? fs.readdirSync(out).filter((f) => f.endsWith(".png")).map((f) => path.join(out, f)) : [];
      return { text: `exit ${r.code}\n${rep.trim()}`, images: pics, isError: r.code !== 0 };
    },
  },
  {
    name: "rl_stop",
    description: "End a training run early (cleanly: it saves the model, coverage and findings first).",
    inputSchema: { type: "object", properties: { run: { type: "string" } } },
    async run(a) {
      const dir = runDir(a.run);
      fs.writeFileSync(path.join(dir, "STOP"), "stop");
      for (let i = 0; i < 60; i++) {
        const s = readJson(path.join(dir, "status.json"));
        if (s && ["stopped", "finished", "failed"].includes(s.state)) return { text: statusText(dir) };
        await new Promise((r) => setTimeout(r, 2000));
      }
      return { text: `asked ${path.basename(dir)} to stop; it finishes its current batch first.\n${statusText(dir)}` };
    },
  },
  {
    name: "rl_runs",
    description: "Every training run on the AI drive with its state and results so far.",
    inputSchema: { type: "object", properties: {} },
    async run() {
      need();
      const runs = fs.existsSync(RUNS) ? fs.readdirSync(RUNS).filter((r) => fs.existsSync(path.join(RUNS, r, "config.json"))) : [];
      return { text: runs.length ? runs.map((r) => statusText(path.join(RUNS, r))).join("\n\n") : `no runs yet in ${RUNS}` };
    },
  },
];

function spawnSyncText(exe, args) {
  const r = spawnSync(exe, args, { encoding: "utf8", windowsHide: true, timeout: 120000 });
  return r.status === 0 ? "" : `(report: ${(r.stderr || r.stdout || "").trim().split(/\r?\n/).slice(-3).join(" ")})`;
}
