// Feel auto-tuner: say what a move should measure (airtime, peak height, distance, top speed, or any `get`
// value) and search GameSettings numbers until a scenario measures that. Background runs are deterministic, so
// the same values always measure the same. Never edits GameSettings.cs: the result says what to apply.
import fs from "node:fs";
import path from "node:path";

const SETTINGS = /^\s*public\s+static\s+(float|int|double)\s+(\w+)\s*=\s*(-?[\d.]+)f?\s*;/;
const TRACE = /peak (-?[\d.]+) m above the start, airborne ([\d.]+)s, moved ([\d.]+) m across, top speed ([\d.]+) m\/s, ended (-?[\d.]+) m up/;
const METRICS = ["peak", "airtime", "distance", "top_speed", "ended"];

function currentSettings(ctx) {
  const map = {};
  for (const l of fs.readFileSync(path.join(ctx.root, "Game", "GameSettings.cs"), "utf8").split(/\r?\n/)) {
    const m = l.match(SETTINGS);
    if (m) map[m[2]] = { type: m[1], value: Number(m[3]) };
  }
  return map;
}

function scenarioFile(ctx, name) {
  ctx.safeName(name);
  const f = path.join(ctx.root, "Art", "scenarios", `${name}.txt`);
  if (!fs.existsSync(f)) throw new Error(`no scenario Art/scenarios/${name}.txt`);
  return f;
}

/** Numbers a scenario report holds: each trace's summary (first trace unprefixed, others as name.metric) and every `get X = n`. */
function measure(report) {
  const out = {};
  let first = true;
  const lines = report.split(/\r?\n/);
  for (let i = 0; i < lines.length; i++) {
    const t = lines[i].match(/trace (\S+?)\.csv:/);
    const s = lines[i + 1]?.match(TRACE);
    if (t && s) {
      const vals = s.slice(1).map(Number);
      METRICS.forEach((k, j) => { out[`${t[1]}.${k}`] = vals[j]; if (first) out[k] = vals[j]; });
      first = false;
    }
    const g = lines[i].match(/ get (\S+) = (-?[\d.]+)\b/);
    if (g) out[`get:${g[1]}`] = Number(g[2]);
  }
  return out;
}

const fmt = (v) => (Number.isInteger(v) ? String(v) : v.toFixed(4).replace(/0+$/, "").replace(/\.$/, ""));

async function runOnce(ctx, scenario, set, n) {
  const out = path.join(ctx.scratch, "feel", `${path.basename(scenario, ".txt")}_${process.pid}_${n}`);
  fs.rmSync(out, { recursive: true, force: true });
  const exe = path.join(ctx.root, "bin", "Debug", "net8.0", "RelicEngine.exe");
  const args = ["--scenario", scenario, "--out", out, ...Object.entries(set).flatMap(([k, v]) => ["--set", `${k}=${fmt(v)}`])];
  const r = await ctx.run(exe, args, { timeoutSec: 300 });
  const rep = path.join(out, "scenario_report.txt");
  const report = fs.existsSync(rep) ? fs.readFileSync(rep, "utf8") : "";
  fs.rmSync(out, { recursive: true, force: true });
  if (!report) throw new Error(`the scenario didn't run (exit ${r.code}): ${(r.stderr || r.stdout).slice(-800)}`);
  return { metrics: measure(report), errors: report.split(/\r?\n/).filter((l) => l.startsWith("ERROR")) };
}

export default [
  {
    name: "feel_measure",
    description: "Run a scenario (with a trace, e.g. jump) and return what it measures: peak (m above the start), airtime (s), distance (m across), top_speed (m/s), ended (m up), per trace, plus every `get X` value. set: GameSettings numbers for this run only, {Name: value}.",
    inputSchema: { type: "object", required: ["scenario"], properties: { scenario: { type: "string" }, set: { type: "object" } } },
    async run(a, ctx) {
      const f = scenarioFile(ctx, a.scenario);
      await ctx.buildGame();
      const r = await runOnce(ctx, f, a.set ?? {}, 0);
      const keys = Object.keys(r.metrics);
      return { text: `${a.scenario}${a.set ? " with " + JSON.stringify(a.set) : ""}:\n` + (keys.length ? keys.map((k) => `  ${k} = ${r.metrics[k]}`).join("\n") : "  (nothing measured: the scenario needs a trace/stop pair or get lines)") + (r.errors.length ? "\n" + r.errors.join("\n") : ""), isError: r.errors.length > 0 || !keys.length };
    },
  },
  {
    name: "feel_tune",
    description: "Search GameSettings numbers until a scenario measures what you want: targets {airtime: 0.7, peak: 1.4, distance: 6, top_speed: 9} (names from feel_measure, incl. get:X and trace.metric), params {JumpVelocity: [6, 10], Gravity: [-30, -15]} (ranges to search), weights optional per target. A coarse sweep of each number, then a narrowing search, minimizing the relative error; runs are deterministic, so results repeat. Never edits GameSettings.cs: apply the winner with settings_set. budget = most runs (default 30), parallel = runs at once (default 3).",
    inputSchema: {
      type: "object", required: ["scenario", "targets", "params"],
      properties: { scenario: { type: "string" }, targets: { type: "object" }, params: { type: "object" }, weights: { type: "object" }, budget: { type: "integer" }, parallel: { type: "integer" } },
    },
    async run(a, ctx) {
      const f = scenarioFile(ctx, a.scenario);
      const settings = currentSettings(ctx);
      const names = Object.keys(a.params);
      if (!names.length) throw new Error("params: give at least one setting with a [low, high] range");
      for (const n of names) {
        if (!settings[n]) throw new Error(`${n} isn't a number setting in GameSettings.cs (settings_list shows them)`);
        const r = a.params[n];
        if (!Array.isArray(r) || r.length !== 2 || !(r[0] < r[1])) throw new Error(`${n}: give a range [low, high] with low < high`);
      }
      const targets = Object.entries(a.targets);
      if (!targets.length) throw new Error("targets: give at least one, e.g. {airtime: 0.7}");
      const budget = Math.max(names.length * 3 + 1, Math.min(200, a.budget ?? 30));
      const parallel = Math.max(1, Math.min(6, a.parallel ?? 3));
      await ctx.buildGame();

      const toValue = (n, x) => { const [lo, hi] = a.params[n]; const v = lo + (hi - lo) * x; return settings[n].type === "int" ? Math.round(v) : Math.round(v * 10000) / 10000; };
      const toX = (n, v) => { const [lo, hi] = a.params[n]; return Math.min(1, Math.max(0, (v - lo) / (hi - lo))); };
      const runs = [], cache = new Map();
      let count = 0;
      const error = (m) => {
        let e = 0;
        for (const [k, want] of targets) {
          if (!(k in m)) return Infinity;
          const w = a.weights?.[k] ?? 1;
          e += w * ((m[k] - want) / (Math.abs(want) > 1e-6 ? want : 1)) ** 2;
        }
        return Math.sqrt(e);
      };
      async function evalMany(xs) {
        const todo = [];
        const results = xs.map((x) => {
          const vals = Object.fromEntries(names.map((n, i) => [n, toValue(n, x[i])]));
          const key = JSON.stringify(vals);
          if (!cache.has(key) && count < budget) { count++; const p = { vals, key, n: count }; cache.set(key, p); todo.push(p); }
          return key;
        });
        for (let i = 0; i < todo.length; i += parallel) {
          await Promise.all(todo.slice(i, i + parallel).map(async (p) => {
            const r = await runOnce(ctx, f, p.vals, p.n);
            p.metrics = r.metrics; p.err = error(r.metrics); p.errors = r.errors;
            runs.push(p);
            ctx.progress?.(runs.length, budget, `run ${runs.length}: ${JSON.stringify(p.vals)} -> error ${p.err.toFixed(3)}`);
          }));
        }
        return results.map((k) => cache.get(k)).filter((p) => p && p.err !== undefined);
      }
      const best = () => runs.reduce((b, r) => (r.err < b.err ? r : b), runs[0]);

      // start where the game is now (if inside the range), then a coarse sweep of each setting with the others held
      let x = names.map((n) => toX(n, settings[n].value));
      await evalMany([x]);
      for (let i = 0; i < names.length && count < budget; i++) {
        const b = best();
        const xb = names.map((n) => toX(n, b.vals[n]));
        await evalMany([0, 0.25, 0.5, 0.75, 1].map((v) => xb.map((xi, j) => (j === i ? v : xi))));
      }
      // narrowing coordinate search around the best
      let step = 0.125;
      while (count < budget && step > 0.002) {
        const b = best();
        const xb = names.map((n) => toX(n, b.vals[n]));
        const cands = [];
        names.forEach((_, i) => { for (const s of [-step, step]) { const c = [...xb]; c[i] = Math.min(1, Math.max(0, c[i] + s)); cands.push(c); } });
        const before = b.err;
        await evalMany(cands);
        if (!(best().err < before - 1e-9)) step /= 2;
      }

      const w = best();
      if (!w || !Number.isFinite(w.err)) {
        const seen = runs[0]?.metrics ? Object.keys(runs[0].metrics).join(", ") : "nothing";
        return { text: `No run measured every target. The scenario measures: ${seen}.`, isError: true };
      }
      const col = (s, n) => String(s).padEnd(n);
      const table = [col("#", 4) + names.map((n) => col(n, 14)).join("") + targets.map(([k]) => col(k, 12)).join("") + "error",
        ...runs.map((r, i) => col(i + 1, 4) + names.map((n) => col(fmt(r.vals[n]), 14)).join("") + targets.map(([k]) => col(r.metrics[k] ?? "-", 12)).join("") + (Number.isFinite(r.err) ? r.err.toFixed(4) : "-") + (r === w ? "  <- best" : ""))];
      const close = targets.map(([k, want]) => `  ${k}: wanted ${want}, got ${w.metrics[k]} (${(((w.metrics[k] - want) / (want || 1)) * 100).toFixed(1)}%)`);
      const now = names.map((n) => `${n} ${fmt(settings[n].value)} -> ${fmt(w.vals[n])}`).join(", ");
      const edges = names.filter((n) => { const x = toX(n, w.vals[n]); return x <= 0.001 || x >= 0.999; });
      return {
        text: `Best after ${runs.length} runs (error ${w.err.toFixed(4)}): ${now}\n${close.join("\n")}` +
          (edges.length ? `\nnote: ${edges.join(", ")} ended at the edge of its range; a wider range may do better` : "") +
          `\nTo apply: settings_set ${names.map((n) => `${n}=${fmt(w.vals[n])}`).join(", ")} (then run the scenario and accept its baseline)\n\n${table.join("\n")}`,
      };
    },
  },
];
