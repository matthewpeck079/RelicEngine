// End-to-end test of the MCP server through JSON-RPC, the way a client uses it.
//   node Tools/relic-mcp/test.mjs          everything (minutes: builds, runs the game)
//   node Tools/relic-mcp/test.mjs --quick  only the tools that read files (seconds)
import { spawn } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "..", "..");
const quick = process.argv.includes("--quick");
const started = Date.now();
const server = spawn(process.execPath, [path.join(here, "server.mjs")], { stdio: ["pipe", "pipe", "inherit"] });

let buf = "", nextId = 1;
const waiting = new Map();
server.stdout.on("data", (d) => {
  buf += d;
  let i;
  while ((i = buf.indexOf("\n")) >= 0) {
    const line = buf.slice(0, i); buf = buf.slice(i + 1);
    let msg;
    try { msg = JSON.parse(line); } catch { console.log("NOT JSON ON STDOUT:", line); failed++; continue; }
    waiting.get(msg.id)?.(msg); waiting.delete(msg.id);
  }
});
const rpc = (method, params) => new Promise((res) => { const id = nextId++; waiting.set(id, res); server.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n"); });

let failed = 0, passed = 0;
async function call(name, args, check, { expectError = false } = {}) {
  const t = Date.now();
  const msg = await rpc("tools/call", { name, arguments: args });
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
await call("level_list", {}, has("jungle_level.json"));
await call("level_read", { level: "jungle_level.json" }, has("Searching for El Dorado", "spawn:", "glints:"));
await call("level_query", { level: "jungle_level", where: { checkpoint: true } }, has("boxes["));
await call("level_map", { level: "jungle_level.json", attach: 1 }, (t, r) => (t.includes("S") && r.content.some((c) => c.type === "image") && fs.existsSync(path.join(root, "Art/shots/mcp_map_jungle_level.png"))) || "no map/png");
await call("level_map", { level: "boat_level.json", cell: 1 }, has("~"));
await call("story_events", { level: "jungle_level.json" }, has("checkpoint"));
const csv = fs.readdirSync(path.join(root, "Art/shots/glint_rock_grab")).find((f) => f.endsWith("_events.csv"));
await call("events_read", { path: `Art/shots/glint_rock_grab/${csv}` }, has("kinds:", "state"));
await call("events_read", { path: "glint_rock_grab", kind: "state" }, has("events"));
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

// ---- code_edit / code_write round trip in scratch area inside the root
const tmpCode = "Tools/relic-mcp/mcp_selftest.tmp.txt";
await call("code_write", { file: tmpCode, content: "alpha\nbeta\n" }, has("Wrote"));
await call("code_write", { file: tmpCode, content: "x" }, has("overwrite"), { expectError: true });
await call("code_edit", { file: tmpCode, old: "beta", new: "gamma" }, has("+ gamma"));
await call("code_read", { file: tmpCode }, has("gamma"));
fs.rmSync(path.join(root, tmpCode));

if (!quick) {
  await call("blender_run", { code: "import bpy\nprint('BLENDER', bpy.app.version_string)" }, has("BLENDER"));
  await call("check", { level: "fast" }, has("PASS"));
  await call("scenario", { name: "jump" }, has("scenario jump: exit 0"));
  await call("scenario", { script: "level test_level.json\nat spawn\nwait 0.2\nexpect player.Position.Y > 9999\n" }, has("Failures:"), { expectError: true });
  await call("scenario", { script: "level test_level.json\nat spawn\nwait 0.2\nshot look\nexpect player.State == Grounded\n", save_as: "mcp_selftest", accept: true }, has("Accepted as the baseline"));
  await call("scenario", { script: "x", save_as: "mcp_selftest" }, has("overwrite"), { expectError: true });
  await call("scenario", { name: "mcp_selftest" }, has("Same as the baseline"));
  for (const p of ["Art/scenarios/mcp_selftest.txt", "Art/baselines/mcp_selftest", "Art/shots/mcp_selftest", "Art/shots/mcp_inline"]) fs.rmSync(path.join(root, p), { recursive: true, force: true });
  await call("bot", { level: "test_level", seconds: 5 }, has("exit 0"));
  await call("unit_tests", {}, has("Passed!"));
  // the game may be changing while this runs (its look, its camera), so "same" and "CHANGED" are both fine: it has to run and say which
  await call("scenarios_all", { only: "jump" }, (t) => /(same|CHANGED)\s+jump/.test(t) || "no verdict for jump", { expectError: null });
  await call("shots", { level: "test_level" }, has(".png"));
  await call("profile", { level: "test_level", seconds: 4 }, has("ms"));
  const rec = ["Art/shots/flowbot_jungle/run.relicrec", "Art/shots/flowbot_boat_level/run.relicrec"].find((f) => fs.existsSync(path.join(root, f)));
  if (rec) await call("replay", { file: rec }, has("replay")); else console.log("SKIP  replay: no recording in Art/shots");
  await call("anim_watch", { move: "running_jump" }, (t) => /Grounded -> Airborne/.test(t) && /airborne 0\.\d+s/.test(t) && t.includes("anim.png") || "no jump in the strip");
  await call("anim_watch", { moves: "hold left\nwait 0.5", set: { JumpVelocity: 8 } }, has("set JumpVelocity 8", "anim.png"));
  await call("probe_names", {}, has("player"));
  // model_build is left out on purpose: it rewrites the real models in Content/Models.
  await call("wiring", { names: ["Glints"] }, has("Glints"));

  // ---- sound lab (builds Tools/SoundLab; never opens an audio device)
  await call("sound_game", {}, has("step", "pickup", "made in code"));
  const recipe = { length: 0.3, variants: 2, vary: { pitch: 1 }, layers: [{ osc: "sine", freq: [[0, 880], [0.2, 1320]], env: { a: 0.002, d: 0.25, s: 0 } }, { osc: "noise", amp: 0.2, env: { a: 0.001, d: 0.05, s: 0 }, filter: { type: "highpass", freq: 3000 } }], fx: [{ type: "normalize", peak: 0.8 }] };
  await call("sound_synth", { name: "mcp_selftest_chime", recipe }, has("mcp_selftest_chime_0.wav", "mcp_selftest_chime_1.wav", "peak -1.9 dB"));
  await call("sound_synth", { name: "mcp_selftest_bad", recipe: { layers: [{ osc: "kazoo" }] } }, has("unknown osc"), { expectError: true });
  await call("sound_analyze", { file: "Art/shots/sound_lab/mcp_selftest_chime_0.wav" }, has("brightness", "0.3s"));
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
