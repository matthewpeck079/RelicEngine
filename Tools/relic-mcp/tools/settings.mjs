// Every tunable number in Game/GameSettings.cs: list them, change one in place.
import fs from "node:fs";
import path from "node:path";

const FIELD = /^(\s*)public\s+(static\s+readonly|static|const)\s+([\w.<>\[\]?]+)\s+(\w+)\s*=\s*(.+?);(\s*\/\/\s*(.*))?$/;

function parse(file) {
  let section = "(top)";
  return fs.readFileSync(file, "utf8").split(/\r?\n/).map((l, i) => {
    const s = l.match(/\/\/\s*-{3,}\s*(.+?)\s*-{3,}/);
    if (s) { section = s[1]; return null; }
    const m = l.match(FIELD);
    return m && { line: i + 1, section, kind: m[2], type: m[3], name: m[4], value: m[5], comment: m[7] ?? "" };
  }).filter(Boolean);
}

export default [
  {
    name: "settings_list",
    description: "Every setting in Game/GameSettings.cs grouped by section (Window, Movement, Camera, Traversal, ...): name, type, value, comment. Filter by section and/or name (substrings). Any non-const one can also be tried at run time with 'set Name Value' in a scenario.",
    inputSchema: { type: "object", properties: { section: { type: "string" }, name: { type: "string" } } },
    async run(a, ctx) {
      const all = parse(path.join(ctx.root, "Game", "GameSettings.cs"));
      const has = (s, f) => !f || s.toLowerCase().includes(f.toLowerCase());
      const sel = all.filter((f) => has(f.section, a.section) && has(f.name, a.name));
      const out = [];
      let sec = null;
      for (const f of sel) {
        if (f.section !== sec) { sec = f.section; out.push(`== ${sec}`); }
        out.push(`  ${f.name} = ${f.value}  (${f.type}${f.kind !== "static" ? ", " + f.kind : ""}, line ${f.line})${f.comment ? "  // " + f.comment : ""}`);
      }
      const sections = [...new Set(all.map((f) => f.section))];
      return { text: `${sel.length} of ${all.length} settings.\n${out.join("\n")}${sel.length ? "" : `\nSections: ${sections.join(", ")}`}` };
    },
  },
  {
    name: "settings_set",
    description: "Change one setting's value in Game/GameSettings.cs in place (keeps its comment). Numbers, bools and strings only; const/readonly ones are refused. Write floats like 8.2 (the f is added).",
    inputSchema: { type: "object", required: ["name", "value"], properties: { name: { type: "string" }, value: { type: ["string", "number", "boolean"] } } },
    async run(a, ctx) {
      const file = path.join(ctx.root, "Game", "GameSettings.cs");
      const f = parse(file).find((x) => x.name === a.name);
      if (!f) throw new Error(`No setting called ${a.name}`);
      if (f.kind !== "static") throw new Error(`${a.name} is ${f.kind}: change it with code_edit if you mean it`);
      let v = String(a.value).trim();
      if (f.type === "float" || f.type === "double") { if (!/^-?\d+(\.\d+)?$/.test(v.replace(/f$/, ""))) throw new Error(`${v} isn't a number`); v = v.replace(/f$/, "") + (f.type === "float" ? "f" : ""); }
      else if (f.type === "int") { if (!/^-?\d+$/.test(v)) throw new Error(`${v} isn't a whole number`); }
      else if (f.type === "bool") { if (!/^(true|false)$/.test(v)) throw new Error("bool must be true or false"); }
      else if (f.type === "string") v = JSON.stringify(v.replace(/^"|"$/g, ""));
      else throw new Error(`${a.name} is a ${f.type}: change it with code_edit`);
      const text = fs.readFileSync(file, "utf8");
      const lines = text.split(/\r?\n/), nl = text.includes("\r\n") ? "\r\n" : "\n";
      const l = lines[f.line - 1];
      const at = l.indexOf("=", l.indexOf(f.name)) + 1, end = l.indexOf(";", at);
      lines[f.line - 1] = l.slice(0, at) + " " + v + l.slice(end);
      fs.writeFileSync(file, lines.join(nl));
      return { text: `${a.name}: ${f.value} -> ${v} (Game/GameSettings.cs:${f.line}). Rebuild to use it; or try values without editing: scenario 'set ${a.name} <value>'.` };
    },
  },
];
