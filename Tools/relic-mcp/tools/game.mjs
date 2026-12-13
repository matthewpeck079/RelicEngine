// The game used for testing: checks, scenarios (scripted tests with pictures), bots, replays, profiling.
// Every run builds first, so a stale binary never answers.
import fs from "node:fs";
import path from "node:path";
import { levelPath } from "../lib.mjs";

const SCENARIO_LANG = `Script language (one command a line, # comment; seconds and meters):
  level test_level.json | at x y z | at spawn | at tag hull | face x z | camera <deg round player: 0 behind, 180 front> <pitch> <dist> | camera free
  hold forward back left right run jump drop aim fire reload interact (or any GameActions name) | release <action|all> | press jump
  wait 0.5 | waitfor grounded 3 (state, max seconds) | shot name | record name every 3 [full] [frames] (frames: also each one full size in name/f0000.png...; the film tool makes a GIF) | trace name | stop | events name
  get player.Position | expect player.State == Hanging | expect player.Position.Y ~ 2.3 0.1 | expect count.Enemy == 0 | waituntil player.State == Grounded 3
  debugdraw on|off | set JumpVelocity 8.2 | lighting Desert (a look from Game/LightingLooks.cs, swapped in mid-level) | ambience jungle|sea|none
  shaders reload [typo] (rebuild the once-per-run shaders, as the live window does after a code update; typo: each gets a GLSL typo, so the run fails)
Values (probe_names lists them): player.State/Position/Velocity.hlength/Health, game.LevelFile, camera.Yaw, level.Name, settings.X, clock.Now, count.<Type>.
Movement is camera-relative: use "camera 0" so forward = the way the player faces.`;

const files = (dir, re) => (fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => re.test(f)).map((f) => path.join(dir, f)) : []);
const readIf = (p) => (fs.existsSync(p) ? fs.readFileSync(p, "utf8") : "");
const lastLines = (s, n) => s.split(/\r?\n/).filter((l) => l.trim()).slice(-n).join("\n");

export async function inFolder(ctx, out, args, { timeoutSec = 600, env } = {}) {
  ctx.progress?.(0, 2, "building the game");
  await ctx.buildGame();
  fs.rmSync(out, { recursive: true, force: true });
  ctx.progress?.(1, 2, `running ${args.slice(0, 2).join(" ")}`);
  const r = await ctx.game(args, { timeoutSec, env });
  const reports = files(out, /report\.txt$|^profile\.txt$/).map((p) => `== ${path.basename(p)}\n${readIf(p)}`);
  const listing = fs.existsSync(out) ? fs.readdirSync(out).join(", ") : "(no output folder)";
  return { r, reports, listing, images: files(out, /\.png$/i) };
}

export default [
  {
    name: "check",
    description: "The project's own check (Art/check.ps1): fast = build + unit tests (~15 s, after every edit); normal = + every scenario vs its baseline, a fuzz and flow-bot run of every level, the map check (~2-3 min, before calling a feature done); full = + self-test and the release exes (~5 min, before a commit). isError when anything failed.",
    inputSchema: { type: "object", properties: { level: { type: "string", enum: ["fast", "normal", "full"] } } },
    async run(a, ctx) {
      const lv = a.level ?? "fast";
      const steps = { fast: 3, normal: 7, full: 10 }[lv] ?? 7;
      let done = 0;
      const onLine = (l) => { if (/^(PASS|FAIL)\s/.test(l)) ctx.progress?.(++done, steps, l.replace(/\s+/g, " ")); };
      const r = await ctx.pwsh(path.join(ctx.root, "Art", "check.ps1"), lv === "fast" ? ["-Fast"] : lv === "full" ? ["-Full"] : [], { timeoutSec: lv === "fast" ? 300 : 1200, onLine });
      return { text: `check ${lv}: exit ${r.code}${r.timedOut ? " (timed out)" : ""}\n${r.stdout}${r.stderr ? "\n" + lastLines(r.stderr, 20) : ""}`, isError: r.code !== 0 };
    },
  },
  {
    name: "unit_tests",
    description: "dotnet test Tests: the fast tests (physics, the player's moves, every level file, recordings). Summary and failures. filter = dotnet test --filter expression.",
    inputSchema: { type: "object", properties: { filter: { type: "string" } } },
    async run(a, ctx) {
      // its own output folder, as Art\check.ps1 does: the live window holds bin\Debug, which the test build also writes
      const r = await ctx.run("dotnet", ["test", "Tests", "-nologo", `-p:OutDir=${path.join(ctx.root, "bin", "Tests")}${path.sep}`, ...(a.filter ? ["--filter", a.filter] : [])], { timeoutSec: 600 });
      const lines = (r.stdout + r.stderr).split(/\r?\n/);
      const keep = lines.filter((l) => /Passed!|Failed!|^\s+Failed |error CS|Error Message|Assert|Expected|Actual|Stack Trace|   at /.test(l)).slice(0, 120);
      return { text: `exit ${r.code}\n${keep.join("\n") || lastLines(r.stdout, 30)}`, isError: r.code !== 0 };
    },
  },
  {
    name: "scenario",
    description: `Run a scenario: a script that plays the game headless (deterministic) and saves pictures, motion strips, traces and events; expect lines make it a test. Give name (Art/scenarios/<name>.txt), or script text (runs from a temp file; save_as saves it as Art/scenarios/<save_as>.txt, overwrite to replace). Output goes to Art/shots/<name> (cleared first). accept: make this run the baseline (Art/baselines/<name>); otherwise it's compared with the baseline if one exists. Every feature ships with one.\n${SCENARIO_LANG}`,
    inputSchema: { type: "object", properties: {
      name: { type: "string" }, script: { type: "string" }, save_as: { type: "string" }, overwrite: { type: "boolean" },
      accept: { type: "boolean" }, set: { type: "array", items: { type: "string" }, description: 'GameSettings overrides "Name=Value"' },
      debugdraw: { type: "boolean" }, timeout: { type: "integer" } } },
    async run(a, ctx) {
      let name, file;
      if (a.script != null) {
        if (a.save_as) {
          name = ctx.safeName(a.save_as);
          file = path.join(ctx.root, "Art", "scenarios", name + ".txt");
          if (fs.existsSync(file) && !a.overwrite) throw new Error(`Art/scenarios/${name}.txt exists: pass overwrite:true to replace it`);
        } else { name = "mcp_inline"; file = path.join(ctx.scratch, "mcp_inline.txt"); }
        fs.writeFileSync(file, a.script);
      } else {
        name = ctx.safeName(a.name ?? "");
        file = path.join(ctx.root, "Art", "scenarios", name + ".txt");
        if (!fs.existsSync(file)) throw new Error(`No Art/scenarios/${name}.txt (scenarios: ${fs.readdirSync(path.join(ctx.root, "Art", "scenarios")).filter((f) => f.endsWith(".txt")).map((f) => f.slice(0, -4)).join(", ")})`);
      }
      if (a.accept && name === "mcp_inline") throw new Error("accept needs a named scenario (name or save_as)");
      const out = path.join(ctx.root, "Art", "shots", name);
      const extra = [...(a.set ?? []).flatMap((s) => ["--set", s]), ...(a.debugdraw ? ["--debugdraw"] : [])];
      const { r, listing, images } = await inFolder(ctx, out, ["--scenario", file, "--out", out, ...extra], { timeoutSec: a.timeout ?? 600 });
      const report = readIf(path.join(out, "scenario_report.txt"));
      const failures = report.split(/\r?\n/).filter((l) => /ERROR|FAIL|expect.*(false|failed)|never/i.test(l));
      const text = [`scenario ${name}: exit ${r.code}${r.timedOut ? " (timed out)" : ""}`];
      if (failures.length) text.push("Failures:", ...failures.map((l) => "  " + l));
      text.push("", report || lastLines(r.stdout + r.stderr, 40), "", `Files in Art/shots/${name}: ${listing}`);
      let isError = r.code !== 0;
      if (!isError && a.accept) {
        const base = path.join(ctx.root, "Art", "baselines", name);
        fs.rmSync(base, { recursive: true, force: true });
        fs.mkdirSync(base, { recursive: true });
        for (const f of fs.readdirSync(out)) if (fs.statSync(path.join(out, f)).isFile()) fs.copyFileSync(path.join(out, f), path.join(base, f));
        text.push(`Accepted as the baseline: Art/baselines/${name}`);
      } else if (!isError && name !== "mcp_inline" && fs.existsSync(path.join(ctx.root, "Art", "baselines", name))) {
        const d = await ctx.game(["--diff", path.join(ctx.root, "Art", "baselines", name), out, "--out", path.join(out, "diff")], { timeoutSec: 120 });
        text.push("", d.code === 0 ? "Same as the baseline." : `CHANGED from the baseline (pictures in Art/shots/${name}/diff):\n${d.stdout.split(/\r?\n/).filter((l) => /^(CHANGED|NEW|MISSING)/.test(l)).join("\n")}`);
        if (d.code !== 0) images.unshift(...files(path.join(out, "diff"), /\.png$/));
      } else if (!isError && name !== "mcp_inline") text.push("", "No baseline yet: run again with accept:true once it looks right.");
      return { text: text.join("\n"), images, isError };
    },
  },
  {
    name: "scenarios_all",
    description: "Run every scenario (or those whose name contains only) and compare each with its baseline (Art/scenarios.ps1). isError when something changed or failed.",
    inputSchema: { type: "object", properties: { only: { type: "string" } } },
    async run(a, ctx) {
      await ctx.buildGame();
      const total = fs.readdirSync(path.join(ctx.root, "Art", "scenarios")).filter((f) => f.endsWith(".txt") && (!a.only || f.includes(a.only))).length;
      let done = 0;
      const onLine = (l) => { if (/^(same|CHANGED|FAILED|accepted|no baseline)/i.test(l)) ctx.progress?.(++done, total, l.replace(/\s+/g, " ")); };
      const r = await ctx.pwsh(path.join(ctx.root, "Art", "scenarios.ps1"), ["-NoBuild", ...(a.only ? ["-Only", ctx.safeName(a.only)] : [])], { timeoutSec: 1500, onLine });
      return { text: `exit ${r.code}\n${r.stdout}\n${lastLines(r.stderr, 10)}`, isError: r.code !== 0 };
    },
  },
  {
    name: "bot",
    description: "A bot plays a level headless, checking rules every frame (never inside walls, never flying off or falling forever, no errors). flowbot: follows a flow field to every goal (treasure, glints, ammo, unexplored ground, exits) and lists moves the map allows that it couldn't make. A broken rule leaves a .relicrec to replay.",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, seconds: { type: "number" }, seed: { type: "integer" }, flowbot: { type: "boolean" } } },
    async run(a, ctx) {
      levelPath(ctx, a.level);
      const lv = a.level.replace(/\.json$/, "") + ".json", seed = a.seed ?? 1;
      const out = path.join(ctx.root, "Art", "shots", `mcp_${a.flowbot ? "flowbot" : "fuzz"}_${path.basename(lv, ".json")}_${seed}`);
      const { r, reports, listing, images } = await inFolder(ctx, out, ["--fuzz", lv, "--seconds", String(a.seconds ?? 60), "--seed", String(seed), "--out", out, ...(a.flowbot ? ["--flowbot"] : [])], { timeoutSec: 900 });
      const rec = files(out, /\.relicrec$/);
      return { text: `exit ${r.code}\n${reports.join("\n") || lastLines(r.stdout + r.stderr, 40)}\nFiles: ${listing}${r.code !== 0 && rec.length ? `\nReplay it: replay tool with file ${path.relative(ctx.root, rec[0])}` : ""}`, images, isError: r.code !== 0 };
    },
  },
  {
    name: "profile",
    description: "The flow-field bot plays a level with every look on and times every part of a frame (budget 16.7 ms): worst parts and worst frames.",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, seconds: { type: "number" } } },
    async run(a, ctx) {
      levelPath(ctx, a.level);
      const lv = a.level.replace(/\.json$/, "") + ".json";
      const out = path.join(ctx.root, "Art", "shots", `mcp_profile_${path.basename(lv, ".json")}`);
      const { r, reports, listing } = await inFolder(ctx, out, ["--profile", lv, "--seconds", String(a.seconds ?? 20), "--out", out], { timeoutSec: 900 });
      return { text: `exit ${r.code}\n${reports.join("\n") || lastLines(r.stdout + r.stderr, 40)}\nFiles: ${listing}`, isError: r.code !== 0 };
    },
  },
  {
    name: "replay",
    description: "Play back a recording (.relicrec from F9, a crash, or a failed bot run) exactly, frame for frame: last picture, last 3 s strip, trace, events, report. With scenario + until: play up to that frame, then run the scenario script (name or file) from there.",
    inputSchema: { type: "object", required: ["file"], properties: { file: { type: "string" }, scenario: { type: "string" }, until: { type: "integer" } } },
    async run(a, ctx) {
      const rec = ctx.inRoot(a.file);
      if (!fs.existsSync(rec)) throw new Error(`${a.file} not found`);
      const args = ["--replay", rec];
      if (a.scenario) {
        const s = a.scenario.endsWith(".txt") ? ctx.inRoot(a.scenario) : path.join(ctx.root, "Art", "scenarios", ctx.safeName(a.scenario) + ".txt");
        args.push("--scenario", s);
        if (a.until != null) args.push("--until", String(a.until));
      }
      const out = path.join(ctx.root, "Art", "shots", "mcp_replay_" + path.basename(rec, ".relicrec").replace(/[^\w-]/g, "_"));
      args.push("--out", out);
      const { r, reports, listing, images } = await inFolder(ctx, out, args, { timeoutSec: 900 });
      return { text: `exit ${r.code}\n${reports.join("\n") || lastLines(r.stdout + r.stderr, 40)}\nFiles in ${path.relative(ctx.root, out)}: ${listing}`, images, isError: r.code !== 0 };
    },
  },
  {
    name: "replay_verify",
    description: "Is a recording still exact? Recordings keep the game's state twice a frame (after the update and after physics: player, others, event log, camera), so playing one back checks every frame and names the FIRST frame, step and part where play went differently (and whether that's a settings change, a different build, or a real determinism bug). twice: also play it a second time and compare the two runs' fingerprints (catches non-determinism even in old recordings without checks). set: settings for the replay (\"Name=Value\"), to see where a change first alters a recorded run.",
    inputSchema: { type: "object", required: ["file"], properties: { file: { type: "string" }, twice: { type: "boolean" }, set: { type: "array", items: { type: "string" } } } },
    async run(a, ctx) {
      const rec = ctx.inRoot(a.file);
      if (!fs.existsSync(rec)) throw new Error(`${a.file} not found`);
      await ctx.buildGame();
      const sets = (a.set ?? []).flatMap((s) => { if (!/^\w+=[-\w.]+$/.test(s)) throw new Error(`set "${s}" isn't Name=Value`); return ["--set", s]; });
      const once = async (n) => {
        const out = path.join(ctx.scratch, `verify_${process.pid}_${n}`);
        fs.rmSync(out, { recursive: true, force: true });
        const r = await ctx.game(["--replay", rec, "--out", out, ...sets], { timeoutSec: 900 });
        const rep = readIf(path.join(out, "replay_report.txt"));
        fs.rmSync(out, { recursive: true, force: true });
        return { code: r.code, check: rep.split(/\r?\n/).find((l) => l.startsWith("Replay check")) ?? "(no check line: the replay didn't finish)", print: rep.match(/Replay fingerprint (\w+) over (\d+)/), build: rep.split(/\r?\n/).find((l) => l.startsWith("Build:")) ?? "" };
      };
      const first = await once(1);
      const lines = [first.check, first.build, first.print ? `fingerprint ${first.print[1]} over ${first.print[2]} frames` : ""];
      let bad = /WENT DIFFERENTLY/.test(first.check) && /isn't deterministic/.test(first.check);
      if (a.twice) {
        const second = await once(2);
        const same = first.print && second.print && first.print[1] === second.print[1];
        lines.push(same ? "Played twice: the same fingerprint both times (deterministic run to run)." : `Played twice: DIFFERENT fingerprints (${first.print?.[1]} vs ${second.print?.[1]}): the game isn't deterministic from run to run.`);
        bad ||= !same;
      }
      return { text: lines.filter(Boolean).join("\n"), isError: bad };
    },
  },
  {
    name: "shots",
    description: "The game's own screenshots of a level (--play level --shots). spots: \"x,y,z,yaw,pitch;...\" to take them from those places instead (yaw 0 = north, 90 = east). debugdraw draws rays, boxes and states over it.",
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, spots: { type: "string" }, debugdraw: { type: "boolean" } } },
    async run(a, ctx) {
      levelPath(ctx, a.level);
      if (a.spots && !/^[-\d.,; ]+$/.test(a.spots)) throw new Error("spots: numbers, commas and semicolons only");
      const lv = a.level.replace(/\.json$/, "") + ".json";
      const out = path.join(ctx.root, "Art", "shots", `mcp_shots_${path.basename(lv, ".json")}`);
      const { r, listing, images } = await inFolder(ctx, out, ["--play", lv, "--shots", out, ...(a.debugdraw ? ["--debugdraw"] : [])], { timeoutSec: 600, env: a.spots ? { RELIC_SHOT_SPOTS: a.spots } : {} });
      return { text: `exit ${r.code}\nFiles: ${listing}\n${r.code ? lastLines(r.stdout + r.stderr, 30) : ""}`, images, isError: r.code !== 0 || !images.length };
    },
  },
  {
    name: "sounds_dump",
    description: "Every sound the game makes in code (Game/GameAudio.cs) written as .wav files to Art/shots/mcp_sounds, each checked (not silent, no NaN, not clipping hard).",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      await ctx.buildGame();
      const out = path.join(ctx.root, "Art", "shots", "mcp_sounds");
      const r = await ctx.game(["--sounds", out], { timeoutSec: 300 });
      return { text: `exit ${r.code} (files in Art/shots/mcp_sounds)\n${r.stdout}${r.stderr}`, isError: r.code !== 0 };
    },
  },
  {
    name: "wiring",
    description: "Every place a kind of thing is wired in, by layer (level data, loading, drawing, editor palette, inspector, self-test...), and which usual layers it's missing from: the checklist to copy when adding a new kind of thing. names: e.g. [\"Glints\"].",
    inputSchema: { type: "object", required: ["names"], properties: { names: { type: "array", items: { type: "string" } } } },
    async run(a, ctx) {
      a.names.forEach((n) => ctx.safeName(n));
      await ctx.buildGame();
      const r = await ctx.game(["--wiring", ...a.names], { timeoutSec: 120 });
      return { text: r.stdout + r.stderr, isError: r.code !== 0 };
    },
  },
  {
    name: "probe_names",
    description: "What scenario get/expect/waituntil can read (Editor/Probe.cs): the roots and how names work, plus the public fields and properties of the player and the game scene.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const lines = fs.readFileSync(path.join(ctx.root, "Editor", "Probe.cs"), "utf8").split(/\r?\n/);
      const doc = lines.filter((l) => /^\s*\/\/\//.test(l)).map((l) => l.replace(/^\s*\/\/\/\s?/, "").replace(/<\/?summary>/g, "")).filter(Boolean);
      const members = (f) => {
        const p = path.join(ctx.root, "Game", f);
        if (!fs.existsSync(p)) return [];
        return fs.readFileSync(p, "utf8").split(/\r?\n/).map((l) => l.match(/^\s*public\s+(?:static\s+)?(?:readonly\s+)?([\w<>\[\]?.]+)\s+(\w+)\s*(\{|=>|=|;)/)).filter(Boolean).map((m) => `${m[2]} (${m[1]})`);
      };
      return { text: `${doc.join("\n")}\n\nplayer.* (Game/Player.cs public; private fields work too):\n  ${members("Player.cs").join(", ")}\n\ngame.* (Game/GameScene.cs public):\n  ${members("GameScene.cs").join(", ")}\n\nsettings.*: any GameSettings field (settings_list).` };
    },
  },
];
