// The game-dev tip docs (docs/*.md): CLAUDE.md says to check them before any work.
import fs from "node:fs";
import path from "node:path";

const cache = new Map();   // file -> { mtime, tips: [{ title, start, text }] }

function tipsOf(file) {
  const mtime = fs.statSync(file).mtimeMs;
  const hit = cache.get(file);
  if (hit?.mtime === mtime) return hit.tips;
  const lines = fs.readFileSync(file, "utf8").split(/\r?\n/);
  const tips = [];
  let cur = null;
  lines.forEach((l, i) => {
    if (/^#{1,3} /.test(l) && !/^### /.test(l)) { if (cur) cur.end = i; cur = null; return; }
    if (/^### /.test(l)) { if (cur) cur.end = i; cur = { title: l.slice(4).trim(), line: i + 1, end: lines.length }; tips.push(cur); }
  });
  for (const t of tips) t.text = lines.slice(t.line - 1, t.end).join("\n");
  cache.set(file, { mtime, tips });
  return tips;
}

/** The tip with its C# (Relic Engine) part kept and the Godot/Roblox parts dropped. */
function csharpOnly(text) {
  const parts = text.split(/(?=^\*{0,2}#*\s*\**(?:Godot|Roblox|C# \(Relic Engine\))[^\n]*$)/m);
  return parts.filter((p) => !/^\*{0,2}#*\s*\**(Godot|Roblox)/.test(p)).join("");
}

const docs = (ctx) => fs.readdirSync(path.join(ctx.root, "docs")).filter((f) => f.endsWith(".md")).map((f) => path.join(ctx.root, "docs", f));

export default [
  {
    name: "tips_search",
    description: "Search the game-dev tip docs (docs/*.md: rendering, AI and pathfinding, physics, procedural generation, puzzle design, UI, movement feel, combat, cameras, level design, juice and audio, playtesting...). Every word of the query must appear in a tip (title or body); title hits rank first. Returns whole tips with only their C# (Relic Engine) setup (all: true keeps Godot/Roblox too).",
    inputSchema: { type: "object", required: ["query"], properties: { query: { type: "string" }, max: { type: "integer", description: "tips to return in full (default 5)" }, all: { type: "boolean" } } },
    async run(a, ctx) {
      const words = a.query.toLowerCase().split(/\s+/).filter(Boolean);
      const found = [];
      for (const f of docs(ctx)) for (const t of tipsOf(f)) {
        const title = t.title.toLowerCase(), body = t.text.toLowerCase();
        if (!words.every((w) => body.includes(w))) continue;
        found.push({ f, t, score: words.filter((w) => title.includes(w)).length * 10 + words.reduce((n, w) => n + Math.min(5, body.split(w).length - 1), 0) });
      }
      found.sort((p, q) => q.score - p.score);
      const max = a.max ?? 5;
      const full = found.slice(0, max).map(({ f, t }) => `===== ${path.basename(f)}:${t.line}  ${t.title}\n${(a.all ? t.text : csharpOnly(t.text)).slice(0, 12000)}`);
      const rest = found.slice(max, max + 40).map(({ f, t }) => `  ${path.basename(f)}:${t.line}  ${t.title}`);
      return { text: `${found.length} tips match "${a.query}".\n\n${full.join("\n\n")}${rest.length ? `\n\nAlso matching:\n${rest.join("\n")}` : ""}` };
    },
  },
  {
    name: "tips_list",
    description: "Every tip title (### heading) in the tip docs with its line, optionally only titles containing a filter.",
    inputSchema: { type: "object", properties: { filter: { type: "string" }, doc: { type: "string", description: "only this doc (file name substring)" } } },
    async run(a, ctx) {
      const out = [];
      for (const f of docs(ctx).filter((f) => !a.doc || path.basename(f).includes(a.doc))) {
        const tips = tipsOf(f).filter((t) => !a.filter || t.title.toLowerCase().includes(a.filter.toLowerCase()));
        out.push(`== ${path.basename(f)} (${tips.length})`, ...tips.map((t) => `  ${t.line}: ${t.title}`));
      }
      return { text: out.join("\n") };
    },
  },
];
