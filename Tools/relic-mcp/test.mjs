// End-to-end test of the MCP server through JSON-RPC, the way a client uses it.
//   node Tools/relic-mcp/test.mjs          everything (minutes: builds, runs the game)
//   node Tools/relic-mcp/test.mjs --quick  only the tools that read files (seconds)
import { spawn, spawnSync } from "node:child_process";
import os from "node:os";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "..", "..");
const quick = process.argv.includes("--quick");
const started = Date.now();
const require_spawn = (exe, args, cwd) => spawnSync(exe, args, { cwd, encoding: "utf8" }).stdout;
const server = spawn(process.execPath, [path.join(here, "server.mjs")], { stdio: ["pipe", "pipe", "inherit"] });

let buf = "", nextId = 1;
const notifications = [];
const waiting = new Map();
server.stdout.on("data", (d) => {
  buf += d;
  let i;
  while ((i = buf.indexOf("\n")) >= 0) {
    const line = buf.slice(0, i); buf = buf.slice(i + 1);
    let msg;
    try { msg = JSON.parse(line); } catch { console.log("NOT JSON ON STDOUT:", line); failed++; continue; }
    if (msg.method) { notifications.push(msg); continue; }   // progress notifications and the like
    waiting.get(msg.id)?.(msg); waiting.delete(msg.id);
  }
});
const rpc = (method, params) => new Promise((res) => { const id = nextId++; waiting.set(id, res); server.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n"); });

let failed = 0, passed = 0;
async function call(name, args, check, { expectError = false, progress } = {}) {
  const t = Date.now();
  const msg = await rpc("tools/call", { name, arguments: args, ...(progress ? { _meta: { progressToken: progress } } : {}) });
  const r = msg.result ?? {};
  const text = r.content?.[0]?.text ?? JSON.stringify(msg.error);
  let ok = !msg.error && (expectError === null || !!r.isError === expectError), why = ok ? "" : `isError=${r.isError} ${msg.error ? JSON.stringify(msg.error) : ""}`;
  if (ok && check) { try { const c = check(text, r); if (c !== true) { ok = false; why = c || "check failed"; } } catch (e) { ok = false; why = e.message; } }
  console.log(`${ok ? "PASS" : "FAIL"}  ${name.padEnd(16)} ${((Date.now() - t) / 1000).toFixed(1).padStart(6)}s  ${JSON.stringify(args).slice(0, 70)}${ok ? "" : `\n      ${why}\n      ${text.slice(0, 1500).replace(/\n/g, "\n      ")}`}`);
  ok ? passed++ : failed++;
  return text;
}
const has = (...words) => (text) => words.every((w) => text.includes(w)) || `missing one of ${JSON.stringify(words)}`;

const init = await rpc("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "test", version: "0" } });
console.log(init.result?.protocolVersion === "2025-06-18" ? "PASS  initialize" : (failed++, "FAIL  initialize " + JSON.stringify(init)));
server.stdin.write(JSON.stringify({ jsonrpc: "2.0", method: "notifications/initialized" }) + "\n");
const list = await rpc("tools/list", {});
const names = list.result.tools.map((t) => t.name);
console.log(`tools (${names.length}): ${names.join(", ")}`);
const bad = await rpc("nope/nothing", {});
console.log(bad.error?.code === -32601 ? "PASS  unknown method" : (failed++, "FAIL  unknown method"));

// ---- reading tools (no game)
await call("code_search", { pattern: "class Player\\b", glob: "Game/*.cs" }, has("Game/Player.cs:"));
await call("code_search", { pattern: "JumpVelocity", literal: true, context: 1, max: 3 }, has("JumpVelocity"));
await call("code_read", { file: "Game/Player.cs", from: 1, to: 5 }, has("    1  "));
await call("code_outline", { path: "Game/Player.cs" }, has("class Player"));
await call("code_symbol", { name: "PlayerState" }, has("Declared:", "enum PlayerState"));
await call("code_map", { folder: "Core" }, has("Core/Input.cs"));
await call("code_read", { file: "../outside.txt" }, has("outside the project"), { expectError: true });
await call("level_list", {}, has("test_level.json"));
await call("level_read", { level: "test_level.json" }, has("Test Level", "spawn:", "glints:"));
await call("level_query", { level: "test_level", where: { climbable: true } }, has("boxes["));
await call("level_map", { level: "test_level.json", attach: 1 }, (t, r) => (t.includes("S") && r.content.some((c) => c.type === "image") && fs.existsSync(path.join(root, "Art/shots/mcp_map_test_level.png"))) || "no map/png");
await call("level_map", { level: "test_level.json", cell: 1, region: [-25, 65, 25, 105] }, has("~"));
await call("story_events", { level: "test_level.json" }, has("Combat range", "guards["));
await call("story_events", { level: "story_test.json" }, has("markers"));
const csv = fs.readdirSync(path.join(root, "Art/shots/jump_grab")).find((f) => f.endsWith("_events.csv"));
await call("events_read", { path: `Art/shots/jump_grab/${csv}` }, has("kinds:", "state"));
await call("events_read", { path: "jump_grab", kind: "state" }, has("events"));
await call("trace_read", { path: "Art/shots/jump/running_jump.csv" }, has("peak height", "airtime"));
await call("ai_read", {}, has("EnemyDefinition", "Mercenary", "case OnBoat", "State changes"));
await call("player_states", {}, has("PlayerState", "Grounded", "Entered in"));
await call("settings_list", { section: "Movement" }, has("== Movement"));
await call("tips_search", { query: "camera" }, has("tips match", "C# (Relic Engine)"));
await call("tips_list", { filter: "jump" }, has("=="));
await call("model_list", {}, has("explorer.glb"));
await call("model_inspect", { model: "explorer" }, has("skin [0]", "triangles"));
await call("anim_rig", {}, has("CharacterMotion", "RigBone", "BoneNames"));
await call("probe_names", {}, has("player.State"));
const filmSelf = spawnSync(process.execPath, [path.join(here, "film.test.mjs")], { encoding: "utf8" });   // the film tool's PNG reader and GIF writer
console.log(filmSelf.status === 0 ? (passed++, "PASS  film.test.mjs (PNG in, GIF out)") : (failed++, "FAIL  film.test.mjs\n" + filmSelf.stdout + filmSelf.stderr));

// ---- level_edit on a throwaway copy
const tmpLevel = path.join(root, "Content/Levels/mcp_selftest.json");
fs.copyFileSync(path.join(root, "Content/Levels/test_level.json"), tmpLevel);
await call("level_edit", { level: "mcp_selftest", ops: [{ op: "set", path: "name", value: "MCP self-test" }, { op: "add", section: "boxes", item: { position: [1, 2, 3], size: [1, 1, 1], tag: "mcp" } }, { op: "set", path: "boxes[0].color", value: "#123456" }] }, has("saved mcp_selftest.json"));
await call("level_query", { level: "mcp_selftest", tag: "mcp" }, has("1 of"));
await call("level_read", { level: "mcp_selftest" }, has("MCP self-test"));
await call("level_edit", { level: "mcp_selftest", ops: [{ op: "remove", section: "boxes", index: 999 }] }, has("no boxes[999]"), { expectError: true });
fs.rmSync(tmpLevel);
for (const f of fs.readdirSync(path.join(root, "LevelBackups"))) if (f.startsWith("mcp_selftest_")) fs.rmSync(path.join(root, "LevelBackups", f));

// ---- settings_set round trip
const setFile = path.join(root, "Game/GameSettings.cs");
const before = fs.readFileSync(setFile);
await call("settings_set", { name: "FogStart", value: "41.5" }, has("-> 41.5f"));
await call("settings_list", { name: "FogStart" }, has("FogStart = 41.5f"));
fs.writeFileSync(setFile, before);
await call("settings_set", { name: "WindowTitle", value: "x" }, has("const"), { expectError: true });

// ---- level files keep every comment through a rewrite and an edit
{
  const { spawnSync } = await import("node:child_process");
  const r = spawnSync(process.execPath, [path.join(here, "levelfile.test.mjs")], { encoding: "utf8" });
  const ok = r.status === 0;
  console.log(`${ok ? "PASS" : "FAIL"}  levelfile.test.mjs (comments survive level_edit)${ok ? "" : "\n" + r.stdout}`);
  ok ? passed++ : failed++;
}

// ---- compiler-accurate C# tools (Tools/RelicRoslyn)
{
  await call("cs_references", { symbol: "GameScene.DrawWorld" }, has("Editor/GymSession.cs", " W  GameScene.DrawWorld ="));
  await call("cs_references", { symbol: "Tunables.SetPair", include_tests: true }, has("Program.cs", "Tests/TunablesTests.cs"));
  await call("cs_callers", { symbol: "MapTool.Analyse" }, has("GymSession.Attach"));
  await call("cs_callers", { symbol: "GymSession.Attach", callees: true }, has("MapTool.Analyse"));
  await call("cs_implementations", { symbol: "Entity" }, has("Player [class]", "Enemy [class]"));
  await call("cs_definition", { symbol: "Name" }, has("matches", "Entity.Name"), { expectError: true });
  await call("cs_symbols", { query: "DrawWorld" }, has("GameScene.DrawWorld [field]"));
  await call("cs_stacktrace", { trace: "at RelicEngine.Game.Player.FixedUpdate(Single dt)\n at RelicEngine.Editor.ScenarioRunner.<Run>d__7.MoveNext()\n at System.Linq.Enumerable.ToList(IEnumerable`1 source)" },
    has("Game/Player.cs:", "Editor/ScenarioRunner.cs:", "(library)"));
  // the same errors and warnings as the real build
  const real = spawnSync("dotnet", ["build", path.join(root, "RelicEngine.csproj"), "-nologo", "-v", "q", "--no-incremental", `-p:OutDir=${path.join(os.tmpdir(), "relic-roslyn-realbuild")}${path.sep}`], { cwd: root, encoding: "utf8" });   // its own output folder: a running game can't lock it
  const realErr = +(real.stdout.match(/(\d+) Error\(s\)/)?.[1] ?? -1), realWarn = +(real.stdout.match(/(\d+) Warning\(s\)/)?.[1] ?? -1);
  await call("cs_diagnostics", {}, (t) => { const m = t.match(/(\d+) errors, (\d+) warnings/); return (m && +m[1] === realErr && +m[2] === realWarn) || `cs_diagnostics says ${m?.[0]}, dotnet build says ${realErr} errors, ${realWarn} warnings`; }, { expectError: realErr > 0 });
  // a rename preview writes nothing
  const hashes = () => ["Game", "Editor", "Core", "Tests"].flatMap((d) => fs.readdirSync(path.join(root, d), { recursive: true }).filter((f) => f.endsWith(".cs") && !/\b(bin|obj)\b/.test(f)).map((f) => fs.readFileSync(path.join(root, d, f)).toString("base64").length + ":" + f)).join("|");
  const h0 = hashes();
  await call("cs_rename", { symbol: "Hud.LinesWaiting", new_name: "QueuedLines" }, has("PREVIEW (nothing written)", "Game/Hud.cs", "QueuedLines"));
  await call("cs_rename", { symbol: "Hud.LinesWaiting", new_name: "Subtitle" }, has("would add compile errors", "CS0102"));
  console.log(hashes() === h0 ? "PASS  cs_rename previews changed nothing on disk" : (failed++, "FAIL  a cs_rename preview changed files"));
  await call("cs_unused", {}, has("unused", "public members are left out"));
  // a real rename on a copy of the code: declaration and calls renamed, nothing else changed, still compiles
  const copy = path.join(os.tmpdir(), "relic-roslyn-selftest");
  fs.rmSync(copy, { recursive: true, force: true });
  for (const d of ["Core", "Game", "Editor", "Tests"]) fs.cpSync(path.join(root, d), path.join(copy, d), { recursive: true, filter: (s) => !/[\\/](bin|obj)([\\/]|$)/.test(s.slice(root.length)) });
  for (const f of ["RelicEngine.csproj", "Program.cs"]) fs.copyFileSync(path.join(root, f), path.join(copy, f));
  for (const [from, to] of [["obj/Debug/net8.0", "obj/Debug/net8.0"], ["Tests/obj/Debug/net8.0", "Tests/obj/Debug/net8.0"]]) {
    fs.mkdirSync(path.join(copy, to), { recursive: true });
    for (const f of fs.existsSync(path.join(root, from)) ? fs.readdirSync(path.join(root, from)).filter((x) => x.endsWith(".cs")) : []) fs.copyFileSync(path.join(root, from, f), path.join(copy, to, f));
  }
  fs.mkdirSync(path.join(copy, "bin/Debug/net8.0"), { recursive: true }); fs.copyFileSync(path.join(root, "bin/Debug/net8.0/Raylib-cs.dll"), path.join(copy, "bin/Debug/net8.0/Raylib-cs.dll"));
  fs.mkdirSync(path.join(copy, "Tests/bin/Debug/net8.0"), { recursive: true });
  for (const f of fs.readdirSync(path.join(root, "Tests/bin/Debug/net8.0")).filter((x) => /^xunit.*\.dll$/.test(x))) fs.copyFileSync(path.join(root, "Tests/bin/Debug/net8.0", f), path.join(copy, "Tests/bin/Debug/net8.0", f));
  // the newest helper build (code_roslyn.mjs builds each source change into its own bin/Release/b<stamp> folder)
  const rel = path.join(root, "Tools/RelicRoslyn/bin/Release");
  const exe = fs.readdirSync(rel).filter((d) => /^b/.test(d) && fs.existsSync(path.join(rel, d, "RelicRoslyn.exe")))
    .map((d) => path.join(rel, d, "RelicRoslyn.exe")).sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0];
  const target = path.join(copy, "Editor/GymSession.cs");
  const before = fs.readFileSync(target, "utf8");
  const run = (...a) => JSON.parse((require_spawn(exe, a, copy)).trim().split(/\r?\n/).pop());
  const ren = run("rename", "GymSession.Observe", "ObserveWorld", "--apply");
  const after = fs.readFileSync(target, "utf8");
  const ok = ren.ok && ren.result.applied && after.replaceAll("ObserveWorld", "Observe") === before && after.includes("ObserveWorld(") && run("diagnostics").result.errors === 0;
  console.log(ok ? "PASS  cs_rename --apply on a copy: only the name changed, line endings kept, still compiles" : (failed++, "FAIL  rename round trip: " + JSON.stringify(ren).slice(0, 400)));
  fs.rmSync(copy, { recursive: true, force: true });
}

// ---- self-checks of the level lint and the pacing analysis (made-up levels and event logs, one of each case)
for (const [file, what] of [["lint.test.mjs", "level_lint finds each kind of mistake"], ["pacing.test.mjs", "pacing classifies each second"]]) {
  const { spawnSync } = await import("node:child_process");
  const r = spawnSync(process.execPath, [path.join(here, file)], { encoding: "utf8" });
  const ok = r.status === 0;
  console.log(`${ok ? "PASS" : "FAIL"}  ${file} (${what})${ok ? "" : "\n" + r.stdout}`);
  ok ? passed++ : failed++;
}
await call("level_lint", { level: "test_level.json" }, has("platform-1", "check"));
await call("level_lint", { level: "test_level.json" }, has("0 problems"));
await call("level_lint", { level: "nope_level.json" }, null, { expectError: true });

// ---- protocol: resources, prompts
{
  const pass = (ok, what) => { console.log(`${ok ? "PASS" : "FAIL"}  ${what}`); ok ? passed++ : failed++; };
  pass(!!(init.result?.capabilities?.resources && init.result?.capabilities?.prompts), "initialize advertises resources and prompts");
  const res = (await rpc("resources/list", {})).result?.resources ?? [];
  pass(["relic://levels/test_level.json", "relic://docs/CLAUDE.md", "relic://tips/inbound-shovel-tips.md", "relic://scenarios/jump.txt"].every((u) => res.some((r) => r.uri === u)), `resources/list (${res.length}): levels, docs, tips, scenarios`);
  const rd = (await rpc("resources/read", { uri: "relic://levels/test_level.json" })).result?.contents?.[0];
  pass(rd?.mimeType === "application/json" && rd.text.includes("\"boxes\""), "resources/read gives a level's text");
  pass((await rpc("resources/read", { uri: "relic://docs/../../Program.cs" })).error?.code === -32002, "resources/read refuses anything not listed");
  const pl = (await rpc("prompts/list", {})).result?.prompts ?? [];
  pass(["new-feature", "tune-move", "playtest-level", "new-level"].every((n) => pl.some((p) => p.name === n)), "prompts/list has the four workflows");
  const pg = (await rpc("prompts/get", { name: "playtest-level", arguments: { level: "test_level.json" } })).result;
  pass(/play_start/.test(pg?.messages?.[0]?.content?.text ?? "") && /test_level\.json/.test(pg.messages[0].content.text), "prompts/get fills in the workflow");
  pass((await rpc("prompts/get", { name: "new-level", arguments: {} })).error?.code === -32602, "prompts/get wants its required arguments");
}
// ---- the story across levels, and stable line ids (only ever given in a throwaway level here)
// the start is story.json's first chapter when there is one, else game.json / GameSettings, so don't name a level
await call("story_lint", { skip_map: true }, has("Story flow (start ", ".json, from ", "lines in"));
await call("story_lint", { skip_map: true }, has("story.json: ", "chapters ("));
{
  const lv = path.join(root, "Content", "Levels", "mcp_story_selftest.json");
  const backups = () => (fs.existsSync(path.join(root, "LevelBackups")) ? fs.readdirSync(path.join(root, "LevelBackups")).filter((f) => f.startsWith("mcp_story_selftest_")) : []);
  fs.writeFileSync(lv, JSON.stringify({ name: "Story selftest", playerSpawn: [0, 0, 0], startSubtitle: "Here we are.", boxes: [
    { position: [0, -0.5, 0], size: [20, 1, 20], color: "#556644", tag: "ground" },
    { position: [3, 1, 0], size: [2, 2, 2], color: "#FFFFFF", tag: "talk", solid: false, hidden: true, say: "Sully: Look at this!\nNate: I see it." },
  ] }, null, 2));
  await call("lines_export", { assign_ids: true, level: "mcp_story_selftest.json" }, has("mcp_story_selftest.json: gave 2 id(s)"));
  // the reply previews only the first rows; the conversation's second line is in the file
  console.log(fs.readFileSync(path.join(root, "Art", "story", "lines.csv"), "utf8").includes("mcp_story_selftest.say.001-1") ? (passed++, "PASS  lines.csv has each conversation line's id") : (failed++, "FAIL  lines.csv lacks mcp_story_selftest.say.001-1"));
  const ids1 = JSON.parse(fs.readFileSync(lv, "utf8"));
  console.log(ids1.boxes[1].sayId === "mcp_story_selftest.say.001" && ids1.startSubtitleId === "mcp_story_selftest.start.001" ? (passed++, "PASS  ids written into the level") : (failed++, "FAIL  ids not written: " + JSON.stringify(ids1)));
  await call("lines_export", { assign_ids: true, level: "mcp_story_selftest.json" }, (t) => !/gave [1-9]/.test(t) || "gave ids again: they must stay put");
  ids1.boxes.push({ ...ids1.boxes[1], position: [9, 1, 0], tag: "talk-copy" });   // a copied trigger keeps its id
  fs.writeFileSync(lv, JSON.stringify(ids1, null, 2));
  await call("story_lint", { level: "mcp_story_selftest.json", skip_map: true }, has("id mcp_story_selftest.say.001 is used 2 times", "Sully 2", "Nate 2"), { expectError: true });
  fs.rmSync(lv, { force: true });
  for (const b of backups()) fs.rmSync(path.join(root, "LevelBackups", b), { force: true });
  await call("lines_export", {}, has("lines from"));   // refresh lines.csv without the throwaway level
}

// ---- code_edit / code_write round trip in scratch area inside the root
const tmpCode = "Tools/relic-mcp/mcp_selftest.tmp.txt";
await call("code_write", { file: tmpCode, content: "alpha\nbeta\n" }, has("Wrote"));
await call("code_write", { file: tmpCode, content: "x" }, has("overwrite"), { expectError: true });
await call("code_edit", { file: tmpCode, old: "beta", new: "gamma" }, has("+ gamma"));
await call("code_read", { file: tmpCode }, has("gamma"));
fs.rmSync(path.join(root, tmpCode));

if (!quick) {
  await call("blender_run", { code: "import bpy\nprint('BLENDER', bpy.app.version_string)" }, has("BLENDER"));
  const before = notifications.length;
  await call("check", { level: "fast" }, (t) => t.includes("PASS") && notifications.slice(before).filter((n) => n.method === "notifications/progress" && n.params.progressToken === "chk").length >= 3 || "no progress notifications", { progress: "chk" });
  const rising = notifications.slice(before).map((n) => n.params.progress);
  console.log(rising.every((v, i) => i === 0 || v > rising[i - 1]) ? "PASS  progress always rises" : (failed++, "FAIL  progress always rises " + rising));
  if (rising.every((v, i) => i === 0 || v > rising[i - 1])) passed++;
  // feel: measure the jump, then tune JumpVelocity to a target airtime (runs are deterministic: 0.75 s is at 8.75)
  await call("feel_measure", { scenario: "jump" }, (t) => /airtime = 0\.\d+/.test(t) && /peak = /.test(t) || "no measurements");
  await call("feel_measure", { scenario: "jump", set: { JumpVelocity: 10 } }, has("airtime = 0.62"));   // JumpGravity -30
  await call("feel_tune", { scenario: "jump", targets: { airtime: 0.62 }, params: { JumpVelocity: [6, 12] }, budget: 8 }, (t) => /airtime: wanted 0\.62, got 0\.6([0-4]\d*)? /.test(t) && t.includes("settings_set JumpVelocity=") || "didn't get close", { progress: "feel" });
  await call("feel_tune", { scenario: "jump", targets: { airtime: 0.7 }, params: { NotASetting: [0, 1] } }, has("isn't a number setting"), { expectError: true });
  // pictures spread over a level, and the pacing of a short bot run
  await call("level_sweep", { level: "test_level.json", count: 3 }, (t, r) => t.includes("3 of 3 pictures") && r.content.filter((c) => c.type === "image").length >= 1 || "no pictures");
  await call("pacing", { level: "test_level.json", seconds: 20 }, has("Pacing of the flow-field bot", "Made of:", "pacing.png"));
  await call("scenario", { name: "jump" }, has("scenario jump: exit 0"));
  await call("scenario", { script: "level test_level.json\nat spawn\nwait 0.2\nexpect player.Position.Y > 9999\n" }, has("Failures:"), { expectError: true });
  await call("scenario", { script: "level test_level.json\nat spawn\nwait 0.2\nshot look\nexpect player.State == Grounded\n", save_as: "mcp_selftest", accept: true }, has("Accepted as the baseline"));
  await call("scenario", { script: "x", save_as: "mcp_selftest" }, has("overwrite"), { expectError: true });
  await call("scenario", { name: "mcp_selftest" }, has("Same as the baseline"));
  for (const p of ["Art/scenarios/mcp_selftest.txt", "Art/baselines/mcp_selftest", "Art/shots/mcp_selftest", "Art/shots/mcp_inline"]) fs.rmSync(path.join(root, p), { recursive: true, force: true });
  // film: a column per "record <take> ... frames" line in one GIF; background runs are replays, so filming again gives the same bytes
  const gif = path.join(root, "Art/shots/film_frames/film.gif");
  await call("film", { name: "film_frames" }, (t) => (/film\.gif: \d+x\d+, 10 frames at 0\.05 s/.test(t) && t.includes("columns: side (10), behind (10)") && fs.readFileSync(gif).subarray(0, 6).toString() === "GIF89a") || "no 10-frame GIF with side and behind columns");
  const filmed = fs.readFileSync(gif);
  await call("film", { name: "film_frames" }, () => Buffer.compare(filmed, fs.readFileSync(gif)) === 0 || "filming again gave different bytes");
  await call("film", { script: "level test_level.json\nat spawn\nrecord plain every 3\nwait 0.1\nstop\n" }, has("nothing to film"), { expectError: true });
  await call("bot", { level: "test_level", seconds: 5 }, has("exit 0"));
  await call("unit_tests", {}, has("Passed!"));
  // the game may be changing while this runs (its look, its camera), so "same" and "CHANGED" are both fine: it has to run and say which
  await call("scenarios_all", { only: "jump" }, (t) => /(same|CHANGED)\s+jump/.test(t) || "no verdict for jump", { expectError: null });
  await call("shots", { level: "test_level" }, has(".png"));
  await call("profile", { level: "test_level", seconds: 4 }, has("ms"));
  const rec = ["Art/shots/flowbot_test_level/run.relicrec", "Art/shots/flowbot_test_level_1/run.relicrec"].find((f) => fs.existsSync(path.join(root, f)));
  if (rec) await call("replay", { file: rec }, has("replay")); else console.log("SKIP  replay: no recording in Art/shots");
  await call("anim_watch", { move: "running_jump" }, (t) => /Grounded -> Airborne/.test(t) && /airborne 0\.\d+s/.test(t) && t.includes("anim.png") || "no jump in the strip");
  await call("anim_watch", { moves: "hold left\nwait 0.5", set: { JumpVelocity: 8 } }, has("set JumpVelocity 8", "anim.png"));
  await call("probe_names", {}, has("player"));

  // ---- Claude plays: a live turn-based session, the way a player would (walk at the cliff, jump, grab, climb)
  await call("play_turn", { commands: "wait 1" }, has("no play session"), { expectError: true });
  await call("play_start", { level: "test_level.json" }, has("turn 0", "around you", "ledge cliff-1"));
  await call("play_turn", { commands: "hold forward run\nwait 0.35\npress jump\nwait 0.9\nrelease all" }, has("Grounded -> Airborne"));
  await call("play_turn", { commands: "hold forward\npress jump\nwaitfor grounded 3\nrelease all\nwait 0.3" }, has("-> Hanging", "ClimbingUp -> Grounded", "cliff-1: you're standing on it"));
  await call("play_turn", { commands: "at 0 5 0" }, has("isn't something a player can do"), { expectError: true });
  await call("play_turn", { commands: "look 90" }, has("look 90:", "camera heading"));
  const ended = await call("play_end", { notes: "selftest" }, has("SESSION ENDED", "recording:", "session.relicrec"));
  const playFolder = ended.match(/pictures in (Art\/shots\/play_[^\s,]+)/)?.[1];
  const recPath = ended.match(/recording: (\S+)/)?.[1];
  // the recording plays back to its end (exactness is replay_verify's job, next: a hard-coded end spot broke on every level edit)
  if (recPath) await call("replay", { file: recPath }, (t) => (/Ended at frame (\d+) of \1\b/.test(t) && t.includes("Player at")) || "didn't play to its end");
  // every frame of it checks out against the state the recording kept, and a changed setting is caught at the first jump
  if (recPath) await call("replay_verify", { file: recPath, twice: true }, has("Replay check: EXACT", "the same fingerprint both times"));
  if (recPath) await call("replay_verify", { file: recPath, set: ["JumpVelocity=9"] }, has("WENT DIFFERENTLY", "player differed", "Settings differ from the recording (JumpVelocity=9)"));
  if (playFolder) fs.rmSync(path.join(root, playFolder), { recursive: true, force: true });
  // model_build is left out on purpose: it rewrites the real models in Content/Models.

  // ---- learning bots (only where the learning tools are installed: RELIC_AI_HOME, default H:\RelicEngineAI)
  const aiHome = process.env.RELIC_AI_HOME || "H:\\RelicEngineAI";
  if (!fs.existsSync(path.join(aiHome, "venv", "Scripts", "python.exe"))) console.log(`SKIP  learning bots: no learning tools at ${aiHome}`);
  else {
    const run = `mcp_selftest_${Date.now()}`, runPath = path.join(aiHome, "runs", run);
    await call("rl_train", { level: "test_level.json", minutes: 1, envs: 2, name: run }, has("Training test_level.json"));
    let st = "";
    for (let i = 0; i < 24 && !/FINISHED|FAILED|STOPPED/.test(st); i++) { await new Promise((r) => setTimeout(r, 10000)); st = await call("rl_status", { run }, has(run)); }
    console.log(/FINISHED/.test(st) ? "PASS  rl training finished" : (failed++, "FAIL  rl training didn't finish: " + st.slice(0, 300)));
    await call("rl_report", { run }, (t) => /cells of 1 m reached/.test(t) && fs.existsSync(path.join(runPath, "heatmap.png")) || "no coverage or heatmap");
    // an episode saved the way the bots save theirs must replay exactly with the run's own copy of the game
    const v = (await import("node:child_process")).spawnSync(path.join(aiHome, "venv", "Scripts", "python.exe"), ["verify_replay.py", path.join(runPath, "game"), "test_level.json", runPath], { cwd: path.join(root, "Tools", "relic-rl"), encoding: "utf8" });
    console.log(v.status === 0 ? `PASS  ${v.stdout.trim()}` : (failed++, `FAIL  verify_replay: ${v.stdout}${v.stderr}`));
    const recs = fs.existsSync(path.join(runPath, "recordings")) ? fs.readdirSync(path.join(runPath, "recordings")) : [];
    if (recs.length) await call("rl_replay", { run, recording: recs[0] }, has("Build: the same one it was recorded with"));
    await call("rl_replay", { run, recording: "..\\..\\config.json" }, has("no recording"), { expectError: true });
    fs.rmSync(runPath, { recursive: true, force: true });
  }
  await call("wiring", { names: ["Glints"] }, has("Glints"));

  // ---- sound lab (builds Tools/SoundLab; never opens an audio device)
  await call("sound_game", {}, has("step", "pickup", "GameAudio.cs:"));   // rows say "made in code" or "REPLACED by", depending on Content/Sounds
  const recipe = { length: 0.3, variants: 2, vary: { pitch: 1 }, layers: [{ osc: "sine", freq: [[0, 880], [0.2, 1320]], env: { a: 0.002, d: 0.25, s: 0 } }, { osc: "noise", amp: 0.2, env: { a: 0.001, d: 0.05, s: 0 }, filter: { type: "highpass", freq: 3000 } }], fx: [{ type: "normalize", peak: 0.8 }] };
  await call("sound_synth", { name: "mcp_selftest_chime", recipe }, has("mcp_selftest_chime_0.wav", "mcp_selftest_chime_1.wav", "peak -1.9 dB"));
  await call("sound_synth", { name: "mcp_selftest_bad", recipe: { layers: [{ osc: "kazoo" }] } }, has("unknown osc"), { expectError: true });
  await call("sound_analyze", { file: "Art/shots/sound_lab/mcp_selftest_chime_0.wav" }, has("brightness", "0.3s"));
  // loudness meter (BS.1770): a full-scale 997 Hz sine is -3.0 LUFS, true peak 0 dBTP
  await call("sound_synth", { name: "mcp_selftest_997", recipe: { length: 3, layers: [{ osc: "sine", freq: 997, amp: 1 }] } }, has("loudness -3 LUFS"));
  // the lab resamples (sound_install always writes 44.1 kHz): a 48 kHz tone keeps its length and level
  await call("sound_synth", { name: "mcp_selftest_48k", recipe: { rate: 48000, length: 0.5, layers: [{ osc: "sine", freq: 1000, env: { a: 0.01, d: 0.01, s: 1, r: 0.01 } }], fx: [{ type: "normalize", peak: 0.5 }] } }, has("48000 Hz"));
  require_spawn(path.join(root, "Tools/SoundLab/bin/Debug/net8.0/SoundLab.exe"),
    ["convert", "Art/shots/sound_lab/mcp_selftest_48k.wav", "Art/shots/sound_lab/mcp_selftest_44k.wav", "--rate", "44100"], root);
  await call("sound_analyze", { file: "Art/shots/sound_lab/mcp_selftest_44k.wav" }, (t) => (t.includes("0.5s 44100 Hz") && /peak -6\.[0-2] dB/.test(t)) || "resample: " + t.split("\n")[0]);
  await call("sound_game", {}, has("ShotEffects.cs:", "Grenades.cs:"));   // impacts, brass and grenade bounces are found where they're raised
  await call("sound_vsts", { filter: "Valhalla" }, has("ValhallaRoom", "licence list"));
  // not in licensed.txt, so it must be refused before anything loads (this also runs the invisible-desktop path)
  await call("sound_vst_params", { plugin: "ValhallaRoom" }, has("isn't in", "licensed.txt"), { expectError: true });
  await call("sound_render", { name: "mcp_selftest_fx", spec: { input: "Art/shots/sound_lab/mcp_selftest_chime_0.wav", chain: [{ plugin: "ValhallaRoom" }] } }, has("isn't in"), { expectError: true });
  // real renders through plugins the user owns (licensed.txt): a reverb must make the sound ring on; an instrument must sound
  const until = (t) => +(t.match(/audible until ([\d.]+)s/)?.[1] ?? 0);
  await call("sound_vst_params", { plugin: "FabFilter Pro-R 2", filter: "Space" }, has("Pro-R 2", "Space"));
  await call("sound_render", { name: "mcp_selftest_fx", spec: { input: "Art/shots/sound_lab/mcp_selftest_chime_0.wav", tail: 3, chain: [{ plugin: "FabFilter Pro-R 2", params: { Space: "3.0 sec", Mix: "60%" } }] } },
    (t) => (until(t) > 1.0 && t.includes("Space = 3.000 sec")) || `reverb tail too short (${until(t)} s)`);
  await call("sound_render", { name: "mcp_selftest_synth", spec: { notes: [{ pitch: "C4", start: 0, length: 0.4 }], tail: 0.6, chain: [{ plugin: "FabFilter Twin 3" }] } },
    (t) => (!t.includes("nearly silent") && until(t) > 0.3) || "the instrument made no sound");
  await call("sound_install", { sound: "nosuch", from: ["mcp_selftest_chime"] }, has("has no sound"), { expectError: true });
  // Install round trip only on a game sound that has no files of the user's: never touches their sounds.
  const soundsDir = path.join(root, "Content/Sounds"), recipes = path.join(root, "Art/sound_recipes");
  const hadSounds = fs.existsSync(soundsDir), hadRecipes = fs.existsSync(recipes);
  const pickupFiles = hadSounds ? fs.readdirSync(soundsDir).filter((f) => /^pickup(_\d+)?\.wav$/i.test(f)) : [];
  const recipeExisted = fs.existsSync(path.join(recipes, "pickup.json"));
  if (pickupFiles.length || recipeExisted) console.log("SKIP  sound_install round trip: pickup already has the user's files");
  else {
    await call("sound_install", { sound: "pickup", from: ["mcp_selftest_chime"] }, has("Content/Sounds/pickup_0.wav", "Content/Sounds/pickup_1.wav"));
    await call("sound_game", {}, has("pickup  x1  REPLACED by Content/Sounds/pickup_0.wav, pickup_1.wav"));
    await call("sound_uninstall", { sound: "pickup" }, has("made in code again"));
    await call("sounds_dump", {}, (t) => !/file pickup/.test(t) || "pickup still replaced");
    fs.rmSync(path.join(recipes, "pickup.json"), { force: true });
  }
  if (!hadSounds && fs.existsSync(soundsDir) && !fs.readdirSync(soundsDir).length) fs.rmSync(soundsDir, { recursive: true });
  if (!hadRecipes && fs.existsSync(recipes) && !fs.readdirSync(recipes).length) fs.rmSync(recipes, { recursive: true });
  const lab = path.join(root, "Art/shots/sound_lab"), replaced = path.join(lab, "replaced");
  for (const f of fs.existsSync(lab) ? fs.readdirSync(lab) : []) if (f.startsWith("mcp_selftest") || f.startsWith("analyze_mcp_selftest")) fs.rmSync(path.join(lab, f), { force: true });
  // only the backup folders this run made, holding nothing but our own test files
  for (const d of fs.existsSync(replaced) ? fs.readdirSync(replaced) : []) {
    const dir = path.join(replaced, d);
    if (/^pickup_/.test(d) && fs.statSync(dir).mtimeMs > started && fs.readdirSync(dir).every((f) => /^pickup_\d+\.wav$/.test(f))) fs.rmSync(dir, { recursive: true });
  }
  if (fs.existsSync(replaced) && !fs.readdirSync(replaced).length) fs.rmSync(replaced, { recursive: true });
}

server.stdin.end();
console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
