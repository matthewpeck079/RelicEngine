// Relic Engine MCP server: stdio JSON-RPC 2.0 (one JSON message per line), Node stdlib only.
// Tools live in tools/*.mjs; each exports default [{ name, description, inputSchema, run(args, ctx) }].
// stdout carries only JSON-RPC; everything else goes to stderr.
import { spawn } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import readline from "node:readline";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "..", "..");
const gameDir = path.join(root, "bin", "Mcp");
const log = (...a) => process.stderr.write("[relic-mcp] " + a.join(" ") + "\n");
const ANSI = /\x1b\[[0-9;?]*[A-Za-z]/g;

// ---------------------------------------------------------------- ctx: what every tool gets

function run(exe, args = [], { cwd = root, env, timeoutSec = 600, input, onLine } = {}) {
  return new Promise((resolve) => {
    let child;
    try {
      child = spawn(exe, args, { cwd, env: { ...process.env, ...env }, windowsHide: true, stdio: ["pipe", "pipe", "pipe"] });
    } catch (e) { resolve({ code: -1, stdout: "", stderr: String(e.message), timedOut: false }); return; }
    let out = "", err = "", timedOut = false, partial = "";
    child.stdout.on("data", (d) => {
      out += d;
      if (!onLine) return;
      partial += d;   // onLine: each whole line as it comes (progress for long runs)
      let i;
      while ((i = partial.indexOf("\n")) >= 0) { const l = partial.slice(0, i).replace(ANSI, "").trim(); partial = partial.slice(i + 1); if (l) try { onLine(l); } catch { } }
    });
    child.stderr.on("data", (d) => (err += d));
    const timer = setTimeout(() => {
      timedOut = true;
      // child.kill() wouldn't reach the game exe that "dotnet run" starts: end the whole tree.
      spawn("taskkill", ["/PID", String(child.pid), "/T", "/F"], { windowsHide: true, stdio: "ignore" });
    }, timeoutSec * 1000);
    child.on("error", (e) => (err += String(e.message)));
    child.on("close", (code) => {
      clearTimeout(timer);
      resolve({ code: code ?? -1, stdout: out.replace(ANSI, ""), stderr: err.replace(ANSI, ""), timedOut });
    });
    if (input != null) child.stdin.end(input); else child.stdin.end();
  });
}

const scratch = path.join(os.tmpdir(), "relic-mcp");
fs.mkdirSync(scratch, { recursive: true });

const ctx = {
  root,
  scratch,
  run,
  pwsh: (script, args = [], opts) => run("pwsh", ["-NoProfile", "-File", script, ...args], opts),
  runHidden: (exe, args = [], { done = "", timeoutSec = 120, cwd } = {}) =>
    run("pwsh", ["-NoProfile", "-File", path.join(here, "hidden-run.ps1"), "-Exe", exe,
      "-ArgsJson", JSON.stringify(args), ...(done ? ["-Done", done] : []), "-Timeout", String(timeoutSec)],
      { cwd, timeoutSec: timeoutSec + 30 }),
  safeName(s) {
    if (typeof s !== "string" || !/^[A-Za-z0-9_-]+$/.test(s)) throw new Error(`"${s}" isn't a safe name (letters, digits, _ and - only)`);
    return s;
  },
  inRoot(rel) {
    const p = path.resolve(root, rel);
    if (p !== root && !p.startsWith(root + path.sep)) throw new Error(`${rel} is outside the project`);
    return p;
  },
  /** Where the tools build and run the game: its own folder (like Art\scenarios.ps1's bin\Scenarios), so the user's live
   *  window (dotnet watch, bin\Debug) or a check script never locks it. */
  gameDir,
  async buildGame() {
    const r = await run("dotnet", ["build", "RelicEngine.csproj", "-nologo", "-v", "q", `-p:OutDir=${gameDir}${path.sep}`], { timeoutSec: 300 });
    if (r.code !== 0) {
      const errs = (r.stdout + r.stderr).split(/\r?\n/).filter((l) => / error |error MSB|being used by another process/.test(l)).slice(0, 12);
      throw new Error("Build failed (is a game still running from bin\\Mcp? it locks the files):\n" + (errs.join("\n") || (r.stdout + r.stderr).slice(-3000)));
    }
  },
  game: (args, opts) => run(path.join(gameDir, "RelicEngine.exe"), args, opts),
  /** Progress for the call running now, when the client asked for it (params._meta.progressToken): always rising. */
  progress(done, total, message) {
    const p = current;
    if (!p) return;
    p.last = Math.max(Number(done) || 0, p.last + 1e-3);
    send({ method: "notifications/progress", params: { progressToken: p.token, progress: p.last, ...(total ? { total } : {}), ...(message ? { message: String(message).slice(0, 300) } : {}) } });
  },
};
let current = null;   // { token, last } for the tool call running now (calls run one at a time)

// ---------------------------------------------------------------- tools

const tools = new Map();
for (const f of fs.readdirSync(path.join(here, "tools")).filter((f) => f.endsWith(".mjs")).sort()) {
  try {
    const mod = await import(pathToFileURL(path.join(here, "tools", f)).href);
    for (const t of mod.default ?? []) tools.set(t.name, t);
  } catch (e) { log(`couldn't load tools/${f}: ${e.stack}`); }
}
log(`${tools.size} tools from ${root}`);

function schemaOf(t) {
  const s = structuredClone(t.inputSchema ?? { type: "object", properties: {} });
  s.type ??= "object";
  s.properties ??= {};
  s.properties.attach = { type: "integer", minimum: 0, maximum: 6, description: `Attach this many of the result's pictures inline (default ${t.attachDefault ?? 0}${t.attachDefault ? "" : ": paths only"}).` };
  return s;
}

const LIMIT = 60000;
function trim(text) {
  if (text.length <= LIMIT) return text;
  const head = text.slice(0, LIMIT * 0.6), tail = text.slice(-LIMIT * 0.3);
  const middle = text.slice(head.length, text.length - tail.length);
  const keep = middle.split(/\r?\n/).filter((l) => /\b(PASS|FAIL|FAILED|ERROR|CHANGED|passed|failed|summary)\b/i.test(l)).slice(0, 200);
  return `${head}\n\n... [${middle.length} chars cut; kept ${keep.length} PASS/FAIL/summary lines] ...\n${keep.join("\n")}\n...\n${tail}`;
}

async function callTool(name, args) {
  const t = tools.get(name);
  if (!t) return { content: [{ type: "text", text: `No tool called ${name}` }], isError: true };
  let r;
  try { r = (await t.run(args ?? {}, ctx)) ?? { text: "" }; }
  catch (e) { return { content: [{ type: "text", text: `${name} failed: ${e.message}` }], isError: true }; }
  const images = (r.images ?? []).map((p) => path.resolve(root, p));
  let text = r.text ?? "";
  if (images.length) text += `\n\nPictures (${images.length}):\n` + images.map((p) => "  " + p).join("\n");
  const content = [{ type: "text", text: trim(text) }];
  const n = Math.min(6, Math.max(0, Number(args?.attach ?? t.attachDefault ?? 0) || 0));   // a tool can attach its pictures by default
  for (const p of images.slice(0, n)) {
    try { content.push({ type: "image", mimeType: p.endsWith(".gif") ? "image/gif" : "image/png", data: fs.readFileSync(p).toString("base64") }); }
    catch (e) { content[0].text += `\n(couldn't attach ${p}: ${e.message})`; }
  }
  return { content, isError: !!r.isError };
}

// ---------------------------------------------------------------- JSON-RPC

function send(msg) { process.stdout.write(JSON.stringify({ jsonrpc: "2.0", ...msg }) + "\n"); }
let queue = Promise.resolve();   // one tool at a time: builds and game runs would trip over each other

// ---------------------------------------------------------------- resources: the project's own files to read

const MIME = { ".json": "application/json", ".md": "text/markdown", ".txt": "text/plain" };
function resources() {
  const list = [];
  const add = (uri, file, name, description) => { if (fs.existsSync(file)) list.push({ uri, file, name, description, mimeType: MIME[path.extname(file)] ?? "text/plain" }); };
  const dir = (d) => (fs.existsSync(d) ? fs.readdirSync(d).sort() : []);
  for (const f of dir(path.join(root, "Content", "Levels")).filter((f) => f.endsWith(".json")))
    add(`relic://levels/${f}`, path.join(root, "Content", "Levels", f), `level ${f}`, "a level file (JSON with // comments)");
  for (const [f, d] of [["CLAUDE.md", "how to work on this project"], ["README.md", "what the engine and its tools do"], ["CODEMAP.md", "every file, its types, what uses what"]])
    add(`relic://docs/${f}`, path.join(root, f), f, d);
  for (const f of dir(path.join(root, "docs")).filter((f) => /-tips\.md$/.test(f)))
    add(`relic://tips/${f}`, path.join(root, "docs", f), f, "game-dev tips with C# (Relic Engine) set-ups (large: search with tips_search)");
  for (const f of dir(path.join(root, "Art", "scenarios")).filter((f) => f.endsWith(".txt")))
    add(`relic://scenarios/${f}`, path.join(root, "Art", "scenarios", f), `scenario ${f}`, "a scenario script (a test with expects and pictures)");
  const shots = path.join(root, "Art", "shots");
  const sessions = dir(shots).filter((d) => /^play_/.test(d) && fs.existsSync(path.join(shots, d, "notes.md")))
    .map((d) => [d, fs.statSync(path.join(shots, d, "notes.md")).mtimeMs]).sort((a, b) => b[1] - a[1]).slice(0, 20);
  for (const [d] of sessions) add(`relic://play-notes/${d}`, path.join(shots, d, "notes.md"), `play notes ${d}`, "what Claude found playing (play_end notes)");
  return list;
}

// ---------------------------------------------------------------- prompts: this project's workflows

const PROMPTS = {
  "new-feature": {
    description: "Add one feature the way CLAUDE.md asks: tips first, code, a scenario that proves it, checks.",
    arguments: [{ name: "feature", description: "what to add", required: true }],
    text: (a) => `Add this to Relic Engine: ${a.feature}

It's a story game: add just this, don't build a gameplay loop round it. Steps, with the relic tools:
1. tips_search for the topic (and related words) and apply every relevant tip, using its "C# (Relic Engine)" set-up adapted to the real classes.
2. Find where it goes: code_map, code_search, code_symbol; for a new kind of thing, wiring with a similar existing kind and copy every layer it shows.
3. Make the change (code_edit / code_write). Numbers go in GameSettings (settings_list). All input through Input, time and randomness through Clock.
4. Prove it: scenario with save_as and expect lines (camera 0 when "forward" should mean where the player faces); run it until every expect passes, then accept its baseline.
5. check level fast after edits; check level normal before calling it done (scenarios_all shows any baseline it changed: accept only changes you meant).`,
  },
  "tune-move": {
    description: "Tune how a move feels to measured targets: measure, search the settings, apply, re-baseline.",
    arguments: [{ name: "move", description: "e.g. running jump, sprint, ledge grab", required: true }, { name: "feel", description: "what it should be like (numbers or words)", required: false }],
    text: (a) => `Tune the ${a.move}${a.feel ? ` so it feels: ${a.feel}` : ""}.
1. Find or write a scenario that does the move with a trace (Art/scenarios; the jump scenario is an example) and run feel_measure on it; anim_watch shows it as a motion strip.
2. Turn the feel into targets (airtime, peak, distance, top_speed, or get:<probe> values) and pick the settings that drive them (settings_list; e.g. JumpVelocity, Gravity, ApexFloat, RunSpeed) with sensible ranges.
3. feel_tune with those targets and ranges. If a setting ends at the edge of its range, widen it and run again.
4. Apply the winner with settings_set, run the scenario, look at it with anim_watch, then scenarios_all: accept the baselines the change was meant to move, investigate any other.
5. check level fast.`,
  },
  "playtest-level": {
    description: "Playtest a level yourself: lint it, play it turn by turn, read its pacing, report findings with coordinates and recordings.",
    arguments: [{ name: "level", description: "e.g. test_level.json", required: true }],
    text: (a) => `Playtest ${a.level}.
1. level_lint: note every problem (and anything to check) with coordinates.
2. play_start (play mode), then play_turn: head for the exits, checkpoints and treasure using "around you" (ledge heights, directions from the camera), climb what looks climbable, try the obvious routes and a few unobvious ones. After each turn say what you expected and what happened; anything that feels wrong (a ledge that should grab and doesn't, unclear way forward, a jump that's too tight) is a finding.
3. play_end with notes listing the findings (time, place, what happened, what you expected).
4. pacing with from = the session folder (and once with the bot for comparison); level_sweep for pictures of the rest of the level.
5. Report: findings ranked by how much they'd bother a player, each with coordinates and the recording to replay.`,
  },
  "new-level": {
    description: "Build a new level with the level tools, then check it can be played.",
    arguments: [{ name: "name", description: "file name, e.g. caves_level.json", required: true }, { name: "idea", description: "what happens in it", required: false }],
    text: (a) => `Make a new level ${a.name}${a.idea ? `: ${a.idea}` : ""}.
1. level_list and level_read a similar level; copy its settings (lighting, sky, water) as the start, with code_write to Content/Levels/${a.name}.
2. Build it with level_edit (boxes: position = centre, size = full extents; climbable for ledges; say/checkpoint/goToLevel for story zones). Keep the story beats in mind: it's a story game.
3. level_map after each big change: is every exit, checkpoint and treasure reachable from the start? Fix what isn't.
4. level_lint and fix its problems; story_events to read the level's story beats in order.
5. bot with flowbot (does it reach the goals?), a play session (play_start ... play_end), pacing, and level_sweep pictures to look it over.`,
  },
};

async function handle(msg) {
  const { id, method, params } = msg;
  switch (method) {
    case "initialize":
      return send({ id, result: { protocolVersion: params?.protocolVersion ?? "2025-06-18", capabilities: { tools: {}, resources: {}, prompts: {} }, serverInfo: { name: "relic", version: "1.1.0" } } });
    case "ping": return send({ id, result: {} });
    case "tools/list":
      return send({ id, result: { tools: [...tools.values()].map((t) => ({ name: t.name, description: t.description, inputSchema: schemaOf(t) })) } });
    case "tools/call": {
      const token = params?._meta?.progressToken;
      queue = queue.then(async () => {
        current = token !== undefined ? { token, last: 0 } : null;
        try { send({ id, result: await callTool(params?.name, params?.arguments) }); } finally { current = null; }
      });
      return;
    }
    case "resources/list":
      return send({ id, result: { resources: resources().map(({ file, ...r }) => r) } });
    case "resources/read": {
      const r = resources().find((x) => x.uri === params?.uri);   // only what the list offers: no paths from outside
      if (!r) return send({ id, error: { code: -32002, message: `Resource not found: ${params?.uri}` } });
      return send({ id, result: { contents: [{ uri: r.uri, mimeType: r.mimeType, text: fs.readFileSync(r.file, "utf8") }] } });
    }
    case "prompts/list":
      return send({ id, result: { prompts: Object.entries(PROMPTS).map(([name, p]) => ({ name, description: p.description, arguments: p.arguments })) } });
    case "prompts/get": {
      const p = PROMPTS[params?.name];
      if (!p) return send({ id, error: { code: -32602, message: `No prompt called ${params?.name}` } });
      const args = params?.arguments ?? {};
      const missing = p.arguments.filter((x) => x.required && !args[x.name]).map((x) => x.name);
      if (missing.length) return send({ id, error: { code: -32602, message: `Missing argument(s): ${missing.join(", ")}` } });
      return send({ id, result: { description: p.description, messages: [{ role: "user", content: { type: "text", text: p.text(args) } }] } });
    }
    default:
      if (id !== undefined && !method?.startsWith("notifications/")) send({ id, error: { code: -32601, message: `Method not found: ${method}` } });
  }
}

readline.createInterface({ input: process.stdin }).on("line", (line) => {
  if (!line.trim()) return;
  let msg;
  try { msg = JSON.parse(line); } catch { return send({ id: null, error: { code: -32700, message: "Parse error" } }); }
  handle(msg).catch((e) => { log(e.stack); if (msg.id !== undefined) send({ id: msg.id, error: { code: -32603, message: e.message } }); });
});
process.stdin.on("end", () => queue.finally(() => process.exit(0)));
