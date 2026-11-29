// Reading, searching and editing the project's code.
import fs from "node:fs";
import path from "node:path";
import { walk, rel, globRe, readLines } from "../lib.mjs";

const TEXT_EXT = /\.(cs|py|ps1|md|json|txt|glsl|fs|vs|csproj|bat|mjs|js)$/i;
const MEMBER = /^\s*(?:\[[^\]]*\]\s*)*((?:public|private|protected|internal|static|readonly|const|override|virtual|abstract|sealed|async|unsafe|partial|extern|new|required)\s+)+[\w<>\[\],.?() ]+?\s+(\w+)\s*(\(|=|;|\{|=>)/;
const TYPE = /^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|protected|internal|static|sealed|abstract|partial|readonly|unsafe|file)\s+)*(class|struct|record struct|record|interface|enum)\s+(\w+)/;

function files(ctx, glob) {
  const re = glob ? globRe(glob) : null;
  return walk(ctx.root, ctx.root).filter((f) => TEXT_EXT.test(f) && (!re || re.test(rel(ctx.root, f))));
}

function outlineOf(file) {
  const out = [];
  readLines(file).forEach((line, i) => {
    let m;
    if (/^\s*namespace\s+([\w.]+)/.test(line)) out.push(`${i + 1}: namespace ${line.match(/namespace\s+([\w.]+)/)[1]}`);
    else if ((m = line.match(TYPE))) out.push(`${i + 1}: ${m[1]} ${m[2]}`);
    else if ((m = line.match(MEMBER)) && !/^\s*(return|if|else|var|new)\b/.test(line)) out.push(`${i + 1}:   ${line.trim().replace(/\s*(\{|=>).*$/, "").slice(0, 140)}`);
  });
  return out;
}

export default [
  {
    name: "code_search",
    description: "Search the project's text files (C#, Python, PowerShell, Markdown, JSON, scenario scripts, shaders) for a regex or literal. Skips bin/obj/.git/build/Art/shots. Returns file:line: text.",
    inputSchema: { type: "object", required: ["pattern"], properties: {
      pattern: { type: "string" }, literal: { type: "boolean", description: "Treat pattern as plain text" },
      glob: { type: "string", description: 'Filter paths, e.g. "Game/*.cs" or "**/*Enemy*"' },
      ignore_case: { type: "boolean" }, context: { type: "integer", description: "Lines of context around each hit" },
      max: { type: "integer", description: "Max hits (default 200)" } } },
    async run(a, ctx) {
      const src = a.literal ? a.pattern.replace(/[.*+?^${}()|[\]\\]/g, "\\$&") : a.pattern;
      const re = new RegExp(src, a.ignore_case ? "i" : "");
      const max = a.max ?? 200, c = a.context ?? 0, out = [];
      let hits = 0;
      for (const f of files(ctx, a.glob)) {
        if (fs.statSync(f).size > 2_000_000) continue;
        const lines = readLines(f);
        for (let i = 0; i < lines.length && hits < max; i++) {
          if (!re.test(lines[i])) continue;
          hits++;
          if (c) { out.push(`-- ${rel(ctx.root, f)}:${i + 1}`); for (let k = Math.max(0, i - c); k <= Math.min(lines.length - 1, i + c); k++) out.push(`${k + 1}${k === i ? ":" : "-"} ${lines[k]}`); }
          else out.push(`${rel(ctx.root, f)}:${i + 1}: ${lines[i].trim().slice(0, 300)}`);
        }
        if (hits >= max) break;
      }
      return { text: (out.join("\n") || "No matches.") + (hits >= max ? `\n(stopped at ${max} hits)` : "") };
    },
  },
  {
    name: "code_read",
    description: "Read a project file with line numbers, optionally a line range.",
    inputSchema: { type: "object", required: ["file"], properties: { file: { type: "string" }, from: { type: "integer" }, to: { type: "integer" } } },
    async run(a, ctx) {
      const lines = readLines(ctx.inRoot(a.file));
      const from = Math.max(1, a.from ?? 1), to = Math.min(lines.length, a.to ?? Math.min(lines.length, from + 1999));
      return { text: `${a.file} (${lines.length} lines, showing ${from}-${to})\n` + lines.slice(from - 1, to).map((l, i) => `${String(from + i).padStart(5)}  ${l}`).join("\n") };
    },
  },
  {
    name: "code_outline",
    description: "Outline of a C# file or folder: namespaces, types and members with line numbers.",
    inputSchema: { type: "object", required: ["path"], properties: { path: { type: "string", description: "A .cs file or a folder like Game" } } },
    async run(a, ctx) {
      const p = ctx.inRoot(a.path);
      const list = fs.statSync(p).isDirectory() ? walk(p, ctx.root).filter((f) => f.endsWith(".cs")).sort() : [p];
      return { text: list.map((f) => `== ${rel(ctx.root, f)}\n${outlineOf(f).join("\n")}`).join("\n\n") };
    },
  },
  {
    name: "code_symbol",
    description: "Where a C# symbol (type, method, field, enum value) is declared and every place it is used.",
    inputSchema: { type: "object", required: ["name"], properties: { name: { type: "string" }, max: { type: "integer" } } },
    async run(a, ctx) {
      if (!/^\w+$/.test(a.name)) throw new Error("name must be a single identifier");
      const word = new RegExp(`\\b${a.name}\\b`);
      const decl = new RegExp(`(class|struct|record|interface|enum)\\s+${a.name}\\b|\\b${a.name}\\s*(\\(|=[^=>]|;|\\{|=>)|^\\s*${a.name}\\s*(,|=|$|//)`);
      const decls = [], refs = [];
      for (const f of walk(ctx.root, ctx.root).filter((f) => f.endsWith(".cs"))) {
        readLines(f).forEach((l, i) => {
          if (!word.test(l)) return;
          const s = `${rel(ctx.root, f)}:${i + 1}: ${l.trim().slice(0, 200)}`;
          if (decl.test(l) && (TYPE.test(l) || MEMBER.test(l) || /^\s*\w+\s*(,|=|$|\/\/)/.test(l))) decls.push(s); else refs.push(s);
        });
      }
      const max = a.max ?? 300;
      return { text: `Declared:\n${decls.join("\n") || "  (not found)"}\n\nUsed (${refs.length}):\n${refs.slice(0, max).join("\n")}${refs.length > max ? `\n... ${refs.length - max} more` : ""}` };
    },
  },
  {
    name: "code_edit",
    description: "Replace an exact piece of text in a file. old must match exactly (whitespace too) and be unique unless replace_all. Returns the changed lines.",
    inputSchema: { type: "object", required: ["file", "old", "new"], properties: { file: { type: "string" }, old: { type: "string" }, new: { type: "string" }, replace_all: { type: "boolean" } } },
    async run(a, ctx) {
      const p = ctx.inRoot(a.file);
      let text = fs.readFileSync(p, "utf8");
      // Files here use CRLF on Windows; let callers write \n.
      const crlf = text.includes("\r\n");
      const norm = (s) => (crlf ? s.replace(/\r?\n/g, "\r\n") : s);
      const oldS = norm(a.old), newS = norm(a.new);
      const count = text.split(oldS).length - 1;
      if (count === 0) throw new Error("old text not found in " + a.file);
      if (count > 1 && !a.replace_all) throw new Error(`old text is in ${a.file} ${count} times: add more context or set replace_all`);
      const at = text.indexOf(oldS);
      text = a.replace_all ? text.split(oldS).join(newS) : text.slice(0, at) + newS + text.slice(at + oldS.length);
      fs.writeFileSync(p, text);
      const line = text.slice(0, at).split("\n").length;
      const diff = [...a.old.split(/\r?\n/).map((l) => "- " + l), ...a.new.split(/\r?\n/).map((l) => "+ " + l)];
      return { text: `Edited ${a.file} at line ${line}${count > 1 ? ` (${count} places)` : ""}:\n${diff.slice(0, 80).join("\n")}` };
    },
  },
  {
    name: "code_write",
    description: "Create a file in the project, or overwrite one with overwrite:true. Refuses bin/obj/.git.",
    inputSchema: { type: "object", required: ["file", "content"], properties: { file: { type: "string" }, content: { type: "string" }, overwrite: { type: "boolean" } } },
    async run(a, ctx) {
      const p = ctx.inRoot(a.file);
      if (rel(ctx.root, p).split("/").some((s) => ["bin", "obj", ".git"].includes(s))) throw new Error("won't write into bin/obj/.git");
      if (fs.existsSync(p) && !a.overwrite) throw new Error(`${a.file} exists: pass overwrite:true to replace it`);
      fs.mkdirSync(path.dirname(p), { recursive: true });
      fs.writeFileSync(p, a.content);
      return { text: `Wrote ${a.file} (${a.content.split("\n").length} lines)` };
    },
  },
  {
    name: "code_map",
    description: "The code layout: every .cs file under Core, Game, Editor (or a given folder) with its types and the first /// <summary> line.",
    inputSchema: { type: "object", properties: { folder: { type: "string" } } },
    async run(a, ctx) {
      const dirs = a.folder ? [a.folder] : ["Core", "Game", "Editor"];
      const out = [];
      for (const d of dirs) {
        out.push(`== ${d}/`);
        for (const f of walk(ctx.inRoot(d), ctx.root).filter((f) => f.endsWith(".cs")).sort()) {
          const lines = readLines(f);
          const types = lines.map((l) => l.match(TYPE)).filter(Boolean).map((m) => m[2]);
          const si = lines.findIndex((l) => /\/\/\/\s*<summary>/.test(l));
          let sum = "";
          if (si >= 0) sum = (lines[si].replace(/.*<summary>/, "").replace(/<\/summary>.*/, "").trim() || lines[si + 1]?.replace(/^\s*\/\/\/\s?/, "").trim() || "").replace(/<[^>]+>/g, "");
          out.push(`  ${rel(ctx.root, f)} (${lines.length})  [${[...new Set(types)].join(", ")}]${sum ? "  " + sum.slice(0, 160) : ""}`);
        }
      }
      return { text: out.join("\n") };
    },
  },
];
