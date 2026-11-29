// Reading how the enemies and the player decide what to do, straight from the C# (regex, so new states show up).
import fs from "node:fs";
import path from "node:path";
import { readLines } from "../lib.mjs";

const METHOD = /^\s*(?:(?:public|private|protected|internal|static|override|virtual|async|unsafe|new)\s+)*[\w<>\[\],.?]+\s+(\w+)\s*\([^;]*$/;

function enumOf(lines, name) {
  const i = lines.findIndex((l) => new RegExp(`\\benum\\s+${name}\\b`).test(l));
  if (i < 0) return [];
  const out = [];
  for (let k = i + 1; k < lines.length && !/^\s*}/.test(lines[k]); k++) {
    const m = lines[k].match(/^\s*(\w+)\s*(?:=\s*[^,]+)?,?\s*(?:\/\/\s*(.*))?$/);
    if (m && m[1] !== "{") out.push(`  ${m[1]}${m[2] ? "  // " + m[2] : ""}`);
  }
  return out;
}

/** Each "case Enum.X:" in a file with the lines under it, until the next case/default or the switch's end. */
function cases(lines, enumName, file) {
  const out = [];
  for (let i = 0; i < lines.length; i++) {
    const m = lines[i].match(new RegExp(`case\\s+${enumName}\\.(\\w+)\\s*:`));
    if (!m) continue;
    const body = [];
    for (let k = i + 1; k < lines.length && body.length < 30; k++) {
      if (/^\s*(case\s|default\s*:)/.test(lines[k]) || /^\s*}\s*$/.test(lines[k]) && lines[k].search(/\S/) < lines[i].search(/\S/)) break;
      body.push(`      ${k + 1}: ${lines[k].trim()}`);
    }
    out.push(`  ${file}:${i + 1} case ${m[1]}:`, ...body);
  }
  return out;
}

/** Every line that puts something into a state, with the method it's in. */
function transitions(lines, enumName, file) {
  const out = [];
  let method = "?";
  const re = new RegExp(`(SetState\\(\\s*${enumName}\\.(\\w+)|\\b[Ss]tate\\s*=\\s*${enumName}\\.(\\w+))`);
  lines.forEach((l, i) => {
    const mm = l.match(METHOD);
    if (mm && !/^\s*(if|while|for|foreach|switch|return|else|using|catch|lock)\b/.test(l)) method = mm[1];
    const m = l.match(re);
    if (m) out.push(`  -> ${(m[2] ?? m[3]).padEnd(12)} ${file}:${i + 1} in ${method}(): ${l.trim().slice(0, 150)}`);
  });
  return out;
}

function summaryAndPublic(lines, file) {
  const out = [];
  const ci = lines.findIndex((l) => /\b(class|record)\s+\w+/.test(l));
  if (ci < 0) return out;
  const sum = [];
  for (let k = ci - 1; k >= 0 && /^\s*(\/\/\/|\[)/.test(lines[k]); k--) sum.unshift(lines[k].replace(/^\s*\/\/\/\s?/, "").replace(/<\/?summary>/g, "").trim());
  out.push(`== ${file}:${ci + 1} ${lines[ci].trim()}`, ...sum.filter(Boolean).map((s) => "  " + s));
  lines.forEach((l, i) => {
    if (/^\s*public\s+(?!.*\()/.test(l) && /[;=]/.test(l) && !/\bclass\b/.test(l)) out.push(`  ${i + 1}: ${l.trim().slice(0, 160)}`);
  });
  return out;
}

const read = (ctx, f) => { const p = path.join(ctx.root, f); return fs.existsSync(p) ? readLines(p) : null; };

export default [
  {
    name: "ai_read",
    description: "How the enemies think, read from the code: the EnemyDefinition fields (with comments) and every enemy type's numbers (Game/EnemyTypes.cs), the EnemyState enum, what Enemy.cs does in each state (its Update switch cases) and every state change with the method it happens in, plus summaries and public fields of EnemyBoat, EnemyWaveDirector, RpgAmbush and the flow-field bot.",
    inputSchema: { type: "object", properties: { part: { type: "string", description: "types | states | boats | bot (default: all)" } } },
    async run(a, ctx) {
      const out = [], want = (p) => !a.part || a.part === p;
      const types = read(ctx, "Game/EnemyTypes.cs");
      if (types && want("types")) {
        const ri = types.findIndex((l) => /record\s+EnemyDefinition/.test(l));
        out.push("== EnemyDefinition (Game/EnemyTypes.cs)");
        for (let k = ri + 1; k < types.length && !/\);/.test(types[k - 1] ?? ""); k++) if (/\w/.test(types[k])) out.push("  " + types[k].trim());
        out.push("", "== Enemy types");
        types.forEach((l, i) => {
          const m = l.match(/static readonly EnemyDefinition (\w+)\s*=\s*new\(/);
          if (!m) return;
          const vals = [];
          for (let k = i + 1; k < types.length && !/^\s*\w+:.*\);\s*$/.test(types[k - 1] ?? "x"); k++) { const v = types[k].trim(); if (v) vals.push(v.replace(/,$/, "").replace(/\);$/, "")); if (/\);\s*$/.test(types[k])) break; }
          out.push(`  ${m[1]} (line ${i + 1}): ${vals.join(", ")}`);
        });
        const all = types.find((l) => /IReadOnlyList<EnemyDefinition> All/.test(l));
        if (all) out.push(`  ${all.trim()}`);
      }
      const enemy = read(ctx, "Game/Enemy.cs");
      if (enemy && want("states")) {
        const stateFile = fs.readdirSync(path.join(ctx.root, "Game")).find((f) => readLines(path.join(ctx.root, "Game", f)).some((l) => /enum\s+EnemyState\b/.test(l)));
        out.push("", `== EnemyState (Game/${stateFile})`, ...enumOf(readLines(path.join(ctx.root, "Game", stateFile)), "EnemyState"));
        out.push("", "== What an enemy does in each state (Game/Enemy.cs)", ...cases(enemy, "EnemyState", "Enemy.cs"));
        out.push("", "== State changes", ...transitions(enemy, "EnemyState", "Enemy.cs"));
        const methods = enemy.map((l, i) => [l.match(METHOD), i]).filter(([m, i]) => m && !/^\s*(if|while|for|foreach|switch|return|else)\b/.test(enemy[i])).map(([m, i]) => `${m[1]}@${i + 1}`);
        out.push("", `Enemy.cs methods: ${methods.join(", ")}`);
      }
      if (want("boats")) for (const f of ["Game/EnemyBoat.cs", "Game/EnemyWaveDirector.cs", "Game/RpgAmbush.cs", "Game/RescuePlane.cs"]) {
        const l = read(ctx, f);
        if (l) out.push("", ...summaryAndPublic(l, f), ...transitions(l, "\\w+State", f));
      }
      if (want("bot")) { const l = read(ctx, "Editor/FlowBot.cs"); if (l) out.push("", ...summaryAndPublic(l, "Editor/FlowBot.cs")); }
      return { text: out.join("\n") };
    },
  },
  {
    name: "player_states",
    description: "The player's state machine from the code: the PlayerState enum, what Player.cs does in each state (switch cases), and every place a state is entered (State = PlayerState.X) in Player.cs, PlayerTraversal.cs and any other Game file, with the method.",
    inputSchema: { type: "object", properties: { cases: { type: "boolean", description: "include each state's switch body (default true)" } } },
    async run(a, ctx) {
      const game = path.join(ctx.root, "Game");
      const files = fs.readdirSync(game).filter((f) => f.endsWith(".cs"));
      const out = [];
      for (const f of files) { const l = readLines(path.join(game, f)); if (l.some((x) => /enum\s+PlayerState\b/.test(x))) out.push(`== PlayerState (Game/${f})`, ...enumOf(l, "PlayerState")); }
      for (const f of files) {
        const l = readLines(path.join(game, f));
        const t = transitions(l, "PlayerState", f);
        if (t.length) out.push("", `== Entered in ${f}`, ...t);
      }
      if (a.cases !== false) {
        const p = readLines(path.join(game, "Player.cs"));
        out.push("", "== What the player does in each state (Player.cs)", ...cases(p, "PlayerState", "Player.cs"));
      }
      return { text: out.join("\n") };
    },
  },
];
