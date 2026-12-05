// Compiler-accurate C# tools (Tools/RelicRoslyn): the game's code loaded into Roslyn the way the real build compiles it
// (same reference assemblies, source generators, global usings, InternalsVisibleTo), kept loaded between calls, and
// refreshed from disk before each one. Exact where text search guesses: partial classes (EditorScene.*.cs),
// overloads, same names in different types, writes vs reads, and renames that check they don't break the build.
import { spawn } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

let helper = null;   // { child, buf, waiting }
let built = false;

async function exe(ctx) {
  const dir = path.join(ctx.root, "Tools", "RelicRoslyn");
  // Built into a folder named after its sources' newest change: a helper another MCP server is still running (an older
  // build) then never locks this one out (rebuilding over a running RelicRoslyn.exe failed "being used by another process").
  const stamp = Math.max(...fs.readdirSync(dir).filter((f) => /\.(cs|csproj)$/.test(f)).map((f) => fs.statSync(path.join(dir, f)).mtimeMs)).toString(36);
  const outDir = path.join(dir, "bin", "Release", `b${stamp}`);
  const out = path.join(outDir, "RelicRoslyn.exe");
  if (!built) {
    if (helper) { helper.child.kill(); helper = null; }
    const r = fs.existsSync(out) ? { code: 0 }
      : await ctx.run("dotnet", ["build", path.join(dir, "RelicRoslyn.csproj"), "-c", "Release", "-nologo", "-v", "q", `-p:OutDir=${outDir}${path.sep}`], { timeoutSec: 600 });
    if (r.code !== 0) throw new Error("the C# code tools didn't build:\n" + (r.stdout + r.stderr).split(/\r?\n/).filter((l) => / error /.test(l)).slice(0, 8).join("\n"));
    built = true;
  }
  return out;
}

async function call(ctx, cmd, args = [], timeoutSec = 180) {
  const file = await exe(ctx);
  if (!helper || helper.child.exitCode !== null) {
    const child = spawn(file, ["serve"], { cwd: ctx.root, stdio: ["pipe", "pipe", "pipe"], windowsHide: true });
    helper = { child, buf: "", waiting: null, err: "" };
    const h = helper;
    child.stdout.on("data", (d) => {
      h.buf += d;
      let i;
      while ((i = h.buf.indexOf("\n")) >= 0) {
        const line = h.buf.slice(0, i).trim();
        h.buf = h.buf.slice(i + 1);
        if (line && h.waiting) { const w = h.waiting; h.waiting = null; w.resolve(line); }
      }
    });
    child.stderr.on("data", (d) => { h.err = (h.err + d).slice(-2000); });
    child.on("exit", () => { if (h.waiting) { const w = h.waiting; h.waiting = null; w.reject(new Error("the C# code tools stopped: " + h.err.trim())); } if (helper === h) helper = null; });
  }
  const h = helper;
  const line = await new Promise((resolve, reject) => {
    const t = setTimeout(() => { h.waiting = null; h.child.kill(); reject(new Error(`no answer within ${timeoutSec} s`)); }, timeoutSec * 1000);
    h.waiting = { resolve: (l) => { clearTimeout(t); resolve(l); }, reject: (e) => { clearTimeout(t); reject(e); } };
    h.child.stdin.write(JSON.stringify({ cmd, args }) + "\n");
  });
  const r = JSON.parse(line);
  if (!r.ok) {
    const c = r.candidates?.length ? "\n" + r.candidates.map((x) => `  ${x.symbol} [${x.kind}] ${x.at}`).join("\n") : "";
    throw new Error(r.error + c);
  }
  return r;
}

const took = (r) => `(${r.ms} ms${r.loaded ? ", loaded the code" : ""})`;
const Q = { type: "string", description: "a symbol (Member, Type.Member, Namespace.Type.Member) or a place: File.cs:line[:col]" };
const PREFER = "Compiler-accurate: prefer it over code_symbol/code_search for C# symbols.";

export default [
  {
    name: "cs_definition",
    description: `Where a C# symbol is declared (every part of a partial class), its kind and its /// summary. ${PREFER}`,
    inputSchema: { type: "object", required: ["symbol"], properties: { symbol: Q } },
    async run(a, ctx) {
      const r = await call(ctx, "definition", [a.symbol]);
      return { text: r.result.map((s) => `${s.symbol} [${s.kind}]${s.doc ? "\n  " + s.doc : ""}\n${s.declared.map((d) => `  ${d.at}  ${d.text}`).join("\n")}`).join("\n") + " " + took(r) };
    },
  },
  {
    name: "cs_references",
    description: `Every place a C# symbol is used, by file, with the line, marked W where it's written (assigned, ++, ref/out). Overloads count together. include_tests also searches Tests/. ${PREFER}`,
    inputSchema: { type: "object", required: ["symbol"], properties: { symbol: Q, include_tests: { type: "boolean" }, max: { type: "integer", description: "most lines to show (default 200)" } } },
    async run(a, ctx) {
      const r = await call(ctx, "references", [a.symbol, ...(a.include_tests ? ["--include-tests"] : [])]);
      const res = r.result, max = a.max ?? 200;
      let shown = 0;
      const out = [`${res.symbol.join(", ")}: ${res.total} references in ${res.files.length} files (declared ${res.declared.join(", ")}) ${took(r)}`];
      for (const f of res.files) {
        out.push(`${f.file} (${f.count})`);
        for (const l of f.lines) { if (shown++ >= max) break; out.push(`  ${String(l.line).padStart(5)}${l.write ? " W" : "  "}  ${l.text}`); }
      }
      if (shown > max) out.push(`... ${res.total - max} more (raise max)`);
      return { text: out.join("\n") };
    },
  },
  {
    name: "cs_callers",
    description: `Who calls a C# method (or uses a property), and with depth > 1 who calls them, as a tree with the calling lines. ${PREFER} Also cs_callees: what a method calls.`,
    inputSchema: { type: "object", required: ["symbol"], properties: { symbol: Q, depth: { type: "integer", description: "1-4 (default 1)" }, callees: { type: "boolean", description: "list what it calls instead" } } },
    async run(a, ctx) {
      if (a.callees) {
        const r = await call(ctx, "callees", [a.symbol]);
        return { text: r.result.map((s) => `${s.symbol} calls ${took(r)}\n  in the game's code:\n${s.ours.map((c) => `    ${c.callee} [${c.kind}] x${c.count} (first at ${c.first})`).join("\n") || "    (nothing)"}\n  library:\n${s.library.map((c) => `    ${c.callee} x${c.count}`).join("\n") || "    (nothing)"}`).join("\n") };
      }
      const r = await call(ctx, "callers", [a.symbol, "--depth", String(a.depth ?? 1)]);
      const tree = (list, pad) => list.map((c) => `${pad}${c.caller} [${c.kind}]\n${c.calls.map((x) => `${pad}    ${x.at}  ${x.text}`).join("\n")}${c.callers?.length ? "\n" + tree(c.callers, pad + "  ") : ""}`).join("\n");
      return { text: r.result.map((s) => `${s.symbol} is called by: ${took(r)}\n${tree(s.callers, "  ") || "  (nobody in the game's code or tests)"}`).join("\n") };
    },
  },
  {
    name: "cs_implementations",
    description: `For a type: every class deriving from it (all levels) or implementing it; for a member: its overrides and implementations. ${PREFER}`,
    inputSchema: { type: "object", required: ["symbol"], properties: { symbol: Q } },
    async run(a, ctx) {
      const r = await call(ctx, "implementations", [a.symbol]);
      return { text: r.result.map((s) => `${s.symbol}: ${s.count} ${took(r)}\n${s.implementations.map((i) => `  ${i.symbol} [${i.kind}] ${i.at}`).join("\n") || "  (none)"}`).join("\n") };
    },
  },
  {
    name: "cs_rename",
    description: "Rename a C# symbol everywhere it's used (engine and tests; overloads together), the way the compiler sees it. By default only a preview (every changed line, before and after, and any compile errors the rename would cause); apply: true writes the files (keeping their line endings and BOM), and refuses if it would add compile errors unless force: true.",
    inputSchema: { type: "object", required: ["symbol", "new_name"], properties: { symbol: Q, new_name: { type: "string" }, apply: { type: "boolean" }, force: { type: "boolean" } } },
    async run(a, ctx) {
      const r = await call(ctx, "rename", [a.symbol, a.new_name, ...(a.apply ? ["--apply"] : []), ...(a.force ? ["--force"] : [])]);
      const res = r.result;
      for (const f of res.files) { const p = ctx.inRoot(f.file); if (!fs.existsSync(p)) throw new Error(`rename touched ${f.file}, which isn't in the project`); }
      const head = res.refused ? `REFUSED: ${res.refused}` : res.applied ? `APPLIED: ${res.symbol} -> ${res.newName}` : `PREVIEW (nothing written): ${res.symbol} -> ${res.newName}`;
      return {
        text: `${head}; ${res.filesChanged ?? res.files.length} files, ${res.edits ?? "?"} edits ${took(r)}` +
          (res.newErrors?.length ? `\nwould add compile errors:\n${res.newErrors.map((e) => "  " + e).join("\n")}` : "") +
          "\n" + res.files.map((f) => `${f.file} (${f.edits})\n${f.lines.map((l) => `  ${l.line}: ${l.before}\n  ${" ".repeat(String(l.line).length)}→ ${l.after}`).join("\n")}`).join("\n"),
        isError: !!res.refused,
      };
    },
  },
  {
    name: "cs_diagnostics",
    description: "Compile errors and warnings for the game (or tests: true) without running a build: the same reference assemblies, generators and settings as RelicEngine.csproj, so it matches dotnet build. Fast after the first call. warnings: true lists every warning.",
    inputSchema: { type: "object", properties: { tests: { type: "boolean" }, warnings: { type: "boolean" } } },
    async run(a, ctx) {
      const r = await call(ctx, "diagnostics", [...(a.tests ? ["--tests"] : []), ...(a.warnings ? ["--warnings"] : [])]);
      const d = r.result;
      return {
        text: `${d.project}: ${d.errors} errors, ${d.warnings} warnings ${took(r)}` +
          (d.error_list.length ? "\n" + d.error_list.map((e) => `  ERROR ${e.id} ${e.at}: ${e.message}`).join("\n") : "") +
          (d.warning_list?.length ? "\n" + d.warning_list.map((e) => `  warning ${e.id} ${e.at}: ${e.message}`).join("\n") : d.warning_ids.length ? "\n" + d.warning_ids.map((w) => `  ${w.id} x${w.count} (e.g. ${w.at}: ${w.example})`).join("\n") : "") +
          (d.notes?.length ? "\nnotes: " + d.notes.join("; ") : ""),
        isError: d.errors > 0,
      };
    },
  },
  {
    name: "cs_stacktrace",
    description: "Map a .NET stack trace (from a crash, a test failure, an ERROR in a report) to the game's source: each frame's method with file:line, including lambdas, iterators and async methods (<Run>d__7, <>c.<Analyse>b__12_0), nested types and top-level Program.",
    inputSchema: { type: "object", required: ["trace"], properties: { trace: { type: "string" } } },
    async run(a, ctx) {
      const r = await call(ctx, "stacktrace", [a.trace]);
      return { text: r.result.map((f) => f.ours ? `${f.declared}${f.lambda_or_async ? " (inside: lambda/iterator/async)" : ""}  ${f.text}\n    ${f.frame}${f.line_in_trace ? `  [trace says ${f.line_in_trace}]` : ""}` : `  (library) ${f.frame}`).join("\n") + ` ${took(r)}` };
    },
  },
  {
    name: "cs_unused",
    description: "Private and internal types and members nothing uses (in the game, its tests, or by name in scenario scripts, which read values through reflection). Members of the types probes start from (game, player, camera, settings) are marked 'check'. Public API is left out.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const r = await call(ctx, "unused", [], 300);
      return { text: `${r.result.count} unused ${took(r)} - ${r.result.note}\n` + r.result.unused.map((u) => `  ${u.at}  ${u.symbol} [${u.kind}]${u.confidence.startsWith("check") ? " CHECK: " + u.confidence : ""}`).join("\n") };
    },
  },
  {
    name: "cs_symbols",
    description: `Find C# types and members by (part of) a name: exact, prefix, contains, CamelHumps ('PS' -> PlaySession, PlayerState), or letters in order. With kind, file:line and the /// summary. ${PREFER}`,
    inputSchema: { type: "object", required: ["query"], properties: { query: { type: "string" } } },
    async run(a, ctx) {
      const r = await call(ctx, "symbols", [a.query]);
      return { text: r.result.map((s) => `  ${s.at}  ${s.symbol} [${s.kind}]${s.doc ? " - " + s.doc.slice(0, 120) : ""}`).join("\n") + ` ${took(r)}` };
    },
  },
];
