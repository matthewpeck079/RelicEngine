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
const log = (...a) => process.stderr.write("[relic-mcp] " + a.join(" ") + "\n");
const ANSI = /\x1b\[[0-9;?]*[A-Za-z]/g;

// ---------------------------------------------------------------- ctx: what every tool gets

function run(exe, args = [], { cwd = root, env, timeoutSec = 600, input } = {}) {
  return new Promise((resolve) => {
    let child;
    try {
      child = spawn(exe, args, { cwd, env: { ...process.env, ...env }, windowsHide: true, stdio: ["pipe", "pipe", "pipe"] });
    } catch (e) { resolve({ code: -1, stdout: "", stderr: String(e.message), timedOut: false }); return; }
    let out = "", err = "", timedOut = false;
    child.stdout.on("data", (d) => (out += d));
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
  async buildGame() {
    const r = await run("dotnet", ["build", "RelicEngine.csproj", "-nologo", "-v", "q"], { timeoutSec: 300 });
    if (r.code !== 0) {
      const errs = (r.stdout + r.stderr).split(/\r?\n/).filter((l) => / error |error MSB|being used by another process/.test(l)).slice(0, 12);
      throw new Error("Build failed (is the game or editor running from bin\\? it locks the files):\n" + (errs.join("\n") || (r.stdout + r.stderr).slice(-3000)));
    }
  },
  game: (args, opts) => run("dotnet", ["run", "--project", "RelicEngine.csproj", "--no-build", "--", ...args], opts),
};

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
  s.properties.attach = { type: "integer", minimum: 0, maximum: 6, description: "Attach this many of the result's pictures inline (default 0: paths only)." };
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
  const n = Math.min(6, Math.max(0, Number(args?.attach) || 0));
  for (const p of images.slice(0, n)) {
    try { content.push({ type: "image", mimeType: "image/png", data: fs.readFileSync(p).toString("base64") }); }
    catch (e) { content[0].text += `\n(couldn't attach ${p}: ${e.message})`; }
  }
  return { content, isError: !!r.isError };
}

// ---------------------------------------------------------------- JSON-RPC

const send = (msg) => process.stdout.write(JSON.stringify({ jsonrpc: "2.0", ...msg }) + "\n");
let queue = Promise.resolve();   // one tool at a time: builds and game runs would trip over each other

async function handle(msg) {
  const { id, method, params } = msg;
  switch (method) {
    case "initialize":
      return send({ id, result: { protocolVersion: params?.protocolVersion ?? "2025-06-18", capabilities: { tools: {} }, serverInfo: { name: "relic", version: "1.0.0" } } });
    case "ping": return send({ id, result: {} });
    case "tools/list":
      return send({ id, result: { tools: [...tools.values()].map((t) => ({ name: t.name, description: t.description, inputSchema: schemaOf(t) })) } });
    case "tools/call":
      queue = queue.then(async () => send({ id, result: await callTool(params?.name, params?.arguments) }));
      return;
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
