// The story as one thing across every level: how the levels lead into each other, every line that's said or shown,
// who says it, and whether players can get to it. story_lint checks it; lines_export writes lines.csv (one row per
// spoken line with a stable id: the voice script and the source for translation).
import fs from "node:fs";
import path from "node:path";
import { readLevel, writeLevel, parseLevelText } from "../levelfile.mjs";

const READ_CPS = 15;   // characters a second a player reads (the same speed pacing uses)
const levelsDir = (ctx) => path.join(ctx.root, "Content", "Levels");
const allLevels = (ctx) => fs.readdirSync(levelsDir(ctx)).filter((f) => f.endsWith(".json")).sort();

/** The game's start level and level order: Content/game.json, else GameSettings' defaults. */
function gameConfig(ctx) {
  const gj = path.join(ctx.root, "Content", "game.json");
  if (fs.existsSync(gj)) { const c = JSON.parse(fs.readFileSync(gj, "utf8")); return { start: c.startLevel ?? c.StartLevel, order: c.levels ?? c.Levels ?? [], from: "Content/game.json" }; }
  const gs = fs.readFileSync(path.join(ctx.root, "Game", "GameSettings.cs"), "utf8");
  return { start: gs.match(/StartLevel\s*=\s*"([^"]+)"/)?.[1], order: [...(gs.match(/Levels\s*=\s*\{([^}]*)\}/)?.[1] ?? "").matchAll(/"([^"]+)"/g)].map((m) => m[1]), from: "GameSettings defaults (no Content/game.json)" };
}

const speakerOf = (line) => { const m = line.match(/^\s*([A-Z][\w .'-]{0,24}):\s+(.*)$/); return m ? { speaker: m[1].trim(), text: m[2] } : { speaker: "", text: line.trim() }; };
const where = (t) => (t.position ? t.position.map((v) => Number(v).toFixed(1)).join(" ") : "");

/** What the engine fills in when a level leaves the RPG ambush's nextLevel / loadingText out (Game/Level.cs). */
let defaults = null;
function rpgDefaults(root) {
  if (defaults) return defaults;
  const src = fs.readFileSync(path.join(root, "Game", "Level.cs"), "utf8");
  const cls = src.slice(src.indexOf("class RpgAmbushData"));
  return (defaults = { next: cls.match(/NextLevel\s*\{\s*get;\s*set;\s*\}\s*=\s*"([^"]*)"/)?.[1] ?? null, loading: cls.match(/LoadingText\s*\{\s*get;\s*set;\s*\}\s*=\s*"([^"]*)"/)?.[1] ?? "" });
}

/** Every line in a level: the opening subtitle, each say (one row per line of a conversation), each cutscene text. */
function linesOf(file, data, root) {
  const level = path.basename(file);
  const rows = [];
  if (data.rpgAmbush) {
    const text = data.rpgAmbush.loadingText ?? rpgDefaults(root).loading;
    rows.push({ level, kind: "cutscene", idField: ["rpgAmbush", "loadingTextId"], id: data.rpgAmbush.loadingTextId, part: 0, speaker: "", text: text.replace(/\n/g, " / "), raw: text, tag: "(RPG ambush cutscene)", where: "", once: true, placeholder: data.rpgAmbush.loadingText == null });
    const sink = data.rpgAmbush.sinkLine;   // said the moment the rocket hits, when the boat sinks playably
    if (sink) rows.push({ level, kind: "say", idField: ["rpgAmbush", "sinkLineId"], id: data.rpgAmbush.sinkLineId, part: 0, ...speakerOf(sink), raw: sink, tag: "(RPG ambush: the sinking)", where: "", once: true });
    const arrive = data.rpgAmbush.arriveLine;   // said when the RPG boat stops and aims
    if (arrive) rows.push({ level, kind: "say", idField: ["rpgAmbush", "arriveLineId"], id: data.rpgAmbush.arriveLineId, part: 0, ...speakerOf(arrive), raw: arrive, tag: "(RPG ambush: the gunner aims)", where: "", once: true });
  }
  const waves = data.enemyWaves;
  if (waves?.barks) waves.barks.split("\n").filter((l) => l.trim()).forEach((l, k, all) => rows.push({ level, kind: "say", idField: ["enemyWaves", "barksId"], id: waves.barksId, part: all.length > 1 ? k + 1 : 0, ...speakerOf(l), raw: l, tag: "(enemy boats: barks)", where: "", once: true }));   // once: not a zone touched again and again
  if (waves?.doneLine) rows.push({ level, kind: "say", idField: ["enemyWaves", "doneLineId"], id: waves.doneLineId, part: 0, ...speakerOf(waves.doneLine), raw: waves.doneLine, tag: "(enemy boats: the fight is over)", where: "", once: true });
  if (data.startSubtitle) data.startSubtitle.split("\n").forEach((l, k, all) => rows.push({ level, kind: "start", idField: ["startSubtitleId"], id: data.startSubtitleId, part: all.length > 1 ? k + 1 : 0, ...speakerOf(l), raw: l, tag: "(level start)", where: "", once: true }));
  for (const section of ["boxes", "decor"]) {
    (data[section] ?? []).forEach((t, i) => {
      if (t.say) t.say.split("\n").forEach((l, k, all) => rows.push({ level, kind: "say", idField: [section, i, "sayId"], id: t.sayId, part: all.length > 1 ? k + 1 : 0, ...speakerOf(l), raw: l, tag: t.tag || `${section}[${i}]`, where: where(t), once: t.once !== false, thing: t }));
      if (t.cutsceneText) rows.push({ level, kind: "cutscene", idField: [section, i, "cutsceneTextId"], id: t.cutsceneTextId, part: 0, speaker: "", text: t.cutsceneText.replace(/\n/g, " / "), raw: t.cutsceneText, tag: t.tag || `${section}[${i}]`, where: where(t), once: true, thing: t });
    });
  }
  return rows;
}

const storyPath = (ctx) => path.join(ctx.root, "Content", "story.json");
function readStory(ctx) {
  if (!fs.existsSync(storyPath(ctx))) return { error: "Content/story.json is missing" };
  try { return { story: parseLevelText(fs.readFileSync(storyPath(ctx), "utf8")) }; } catch (e) { return { error: `Content/story.json doesn't parse: ${e.message}` }; }
}
const own = (o, k) => o != null && k != null && Object.hasOwn(o, k);
// the scripted events the game knows (keep in step with the game's own list)
const EVENTS = ["TempleRockfall", "TempleBeamFall", "TempleLedgeFall", "TempleLedgeSlip", "TempleSlabSlide", "TempleWalkway", "Lever1", "Lever2", "NorthFlatRocket", "FlatBoom"];

/** Every line in story.json: each cutscene shot's lines and each bark, the speaker being the cast's name. */
function storyLines(story) {
  const rows = [];
  const row = (l, kind, tag, idField, newId, extra) => ({ level: "story.json", kind, idField, id: l.id, newId, part: 0, speaker: story.cast?.[l.who]?.name ?? l.who ?? "", text: String(l.text ?? ""), raw: String(l.text ?? ""), tag, where: "", once: true, line: l, ...extra });
  for (const [c, shots] of Object.entries(story.cutscenes ?? {})) (shots ?? []).forEach((s, i) => (s.lines ?? []).forEach((l, k) => rows.push(row(l, "cutscene-line", `${c} shot ${i + 1}`, ["cutscenes", c, i, k], `${c}.${i + 1}.${k + 1}`, { shot: s, next: s.lines[k + 1] }))));
  for (const [b, lines] of Object.entries(story.barks ?? {})) (lines ?? []).forEach((l, k) => rows.push(row(l, "bark", b, ["barks", b, k], `${b}.${k + 1}`)));
  return rows;
}

const fullId = (r) => (r.id ? (r.part ? `${r.id}-${r.part}` : r.id) : "");

const escapeRe = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/**
 * Puts each id into the level's text right after its line's own text ("say": "..." -> "say": "...", "sayId": "..."),
 * so the rest of the file stays exactly as it was (formatting, comments). Returns null if any place can't be found.
 */
function insertIds(text, edits) {
  const spots = [], taken = new Set();
  for (const e of edits) {
    // the RPG ambush without its own loadingText: the id goes first inside "rpgAmbush": {
    const re = e.key ? new RegExp(`"${e.key}"\\s*:\\s*${escapeRe(JSON.stringify(e.value))}${e.after ?? ""}`, "g") : /"rpgAmbush"\s*:\s*\{/g;
    let found = null;
    for (const m of text.matchAll(re)) {
      const end = m.index + m[0].length;
      if (taken.has(end) || new RegExp(`^\\s*,\\s*"${e.idKey}"`).test(text.slice(end, end + 60))) continue;
      found = end; break;
    }
    if (found == null) return null;
    taken.add(found);
    spots.push({ at: found, put: e.key ? `, "${e.idKey}": ${JSON.stringify(e.id)}` : `"${e.idKey}": ${JSON.stringify(e.id)}, ` });
  }
  let out = text;
  for (const s of spots.sort((x, y) => y.at - x.at)) out = out.slice(0, s.at) + s.put + out.slice(s.at);
  return out;
}

function readText(text) { try { return parseLevelText(text); } catch { return null; } }
// the same data, whatever order the keys are in (the id sits next to its text in the file, last in the object here)
const canon = (v) => Array.isArray(v) ? `[${v.map(canon).join(",")}]` : v && typeof v === "object" ? `{${Object.keys(v).sort().map((k) => JSON.stringify(k) + ":" + canon(v[k])).join(",")}}` : JSON.stringify(v);
const sameData = (x, y) => x != null && canon(x) === canon(y);

function levenshtein(a, b) {
  const d = Array.from({ length: a.length + 1 }, (_, i) => [i, ...Array(b.length).fill(0)]);
  for (let j = 1; j <= b.length; j++) d[0][j] = j;
  for (let i = 1; i <= a.length; i++) for (let j = 1; j <= b.length; j++) d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
  return d[a.length][b.length];
}

function boundsOf(t) {
  const p = t.position, s = t.size ?? [0, 0, 0];
  return p ? { x0: p[0] - s[0] / 2, x1: p[0] + s[0] / 2, y0: p[1] - s[1] / 2, y1: p[1] + s[1] / 2, z0: p[2] - s[2] / 2, z1: p[2] + s[2] / 2 } : null;
}
const overlap = (a, b) => a && b && a.x0 < b.x1 && b.x0 < a.x1 && a.y0 < b.y1 && b.y0 < a.y1 && a.z0 < b.z1 && b.z0 < a.z1;

export default [
  {
    name: "story_lint",
    description: "Check the story across every level as one thing: how levels lead into each other (start, goToLevel exits, missing targets, levels the story never reaches, dead ends, loops), every line said or shown (empty, too long, duplicated, speakers that look misspelt, conversations that overlap, cutscene text that can never show), whether each story zone can be reached (the map tool's reachability, which runs the game's own numbers), and the lines' ids (missing, duplicated). Also Content/story.json: each chapter's level, start/end and cutscene markers, checkpoint orders, cutscene shot timing, line speakers, overlaps and hold times, bark/hint ids used by level zones, unused entries, unknown scripted events; chapter order counts as a level exit. level: only that level's lines (the flow is always checked). skip_map: don't run the map tool (faster, no reachability).",
    inputSchema: { type: "object", properties: { level: { type: "string" }, skip_map: { type: "boolean" } } },
    async run(a, ctx) {
      const cfg = gameConfig(ctx);
      const files = allLevels(ctx);
      const data = Object.fromEntries(files.map((f) => [f, readLevel(path.join(levelsDir(ctx), f)).data]));
      const out = [], problems = [], checks = [];
      const P = (s) => problems.push("PROBLEM  " + s), C = (s) => checks.push("check    " + s);

      // ---- how the levels lead into each other
      const exits = Object.fromEntries(files.map((f) => [f, [...new Set([...(data[f].boxes ?? []), ...(data[f].decor ?? [])].map((t) => t.goToLevel).filter(Boolean))]]));
      for (const f of files) if (data[f].rpgAmbush) { const n = data[f].rpgAmbush.nextLevel ?? rpgDefaults(ctx.root).next; if (n && !exits[f].includes(n)) exits[f].push(n); }   // the RPG ambush's cutscene leads on (the engine's default when left out)
      const { story, error: storyError } = readStory(ctx);
      if (storyError) P(storyError);
      const chapters = story?.chapters ?? [];
      chapters.forEach((ch, i) => { const n = chapters[i + 1]?.level; if (exits[ch.level] && data[n] && n !== ch.level && !exits[ch.level].includes(n)) exits[ch.level].push(n); });   // the chapter order leads on too
      if (chapters[0]?.level) Object.assign(cfg, { start: chapters[0].level, from: "story.json's first chapter (New game)" });
      const chain = [], seen = new Set();
      const walk = (f, depth) => { if (!f || seen.has(f) || depth > 50) return; seen.add(f); chain.push(f); for (const n of exits[f] ?? []) walk(n, depth + 1); };
      if (!cfg.start || !data[cfg.start]) P(`the start level "${cfg.start}" (${cfg.from}) isn't in Content/Levels`); else walk(cfg.start, 0);
      out.push(`Story flow (start ${cfg.start}, from ${cfg.from}):`);
      for (const f of chain) out.push(`  ${f}${exits[f]?.length ? " -> " + exits[f].join(", ") : "   (no exit: the end?)"}`);
      for (const f of files) for (const n of exits[f]) if (!data[n]) P(`${f}: an exit goes to "${n}", which isn't a level in Content/Levels`);
      for (const f of files) if (!seen.has(f)) C(`${f} isn't reached by the story from ${cfg.start}${cfg.order.includes(f) ? " (only through the level order / F6)" : ""}`);
      for (const f of cfg.order) if (!data[f]) P(`the level order (${cfg.from}) lists "${f}", which isn't in Content/Levels`);
      const deadEnds = chain.filter((f) => !exits[f]?.length);
      if (deadEnds.length > 1) C(`more than one level in the story has no exit: ${deadEnds.join(", ")} (only the last should)`);
      for (const f of chain) for (const n of exits[f] ?? []) if (chain.indexOf(n) >= 0 && chain.indexOf(n) <= chain.indexOf(f)) C(`${f} leads back to ${n}: a loop in the story`);

      // ---- the lines
      const storyRows = story ? storyLines(story) : [];
      const rows = [...files.flatMap((f) => linesOf(f, data[f], ctx.root)), ...storyRows];
      const mine = a.level ? rows.filter((r) => r.level === a.level) : rows;
      if (a.level && !data[a.level]) throw new Error(`no level ${a.level}`);
      for (const r of mine) {
        const label = `${r.level} ${r.kind} "${r.raw.slice(0, 50)}${r.raw.length > 50 ? "..." : ""}" (${r.tag}${r.where ? " at " + r.where : ""})`;
        if (!r.text.trim()) P(`${label}: an empty line`);
        else if (r.text.length > 110) C(`${label}: ${r.text.length} characters on one subtitle line (hard to read at once; ${(r.text.length / READ_CPS).toFixed(1)} s)`);
        if (r.kind === "cutscene" && r.thing && !r.thing.goToLevel) C(`${label}: cutscene text without goToLevel is never shown`);
        if (r.placeholder) C(`${label}: the level leaves loadingText out, so players see the engine's default "${r.text}" on the cutscene screen`);
        if (r.kind === "say" && !r.once) C(`${label}: says it every time the player touches it (once: false)`);
      }
      const convo = new Map();
      for (const r of mine.filter((r) => r.kind === "say" && r.thing)) convo.set(r.thing, (convo.get(r.thing) ?? 0) + 1);   // story zones only (barks and the RPG's lines have none)
      for (const [t, n] of convo) if (n > 6) C(`${t.tag || "a story zone"}: a conversation of ${n} lines in one trigger (about ${(n * 2.5).toFixed(0)} s on screen)`);
      // the same words in more than one trigger
      const byText = new Map();
      for (const r of rows) if (r.text.trim()) byText.set(r.text.trim().toLowerCase(), [...(byText.get(r.text.trim().toLowerCase()) ?? []), r]);
      for (const [, rs] of byText) if (rs.length > 1 && (!a.level || rs.some((r) => r.level === a.level))) C(`the same line ${rs.length} times: "${rs[0].text.slice(0, 50)}" (${rs.map((r) => `${r.level} ${r.tag}`).join("; ")})`);
      // speakers: who talks, and names that look like a typo of another
      const speakers = new Map();
      for (const r of rows) if (r.speaker) speakers.set(r.speaker, (speakers.get(r.speaker) ?? 0) + 1);
      const names = [...speakers.keys()];
      for (const n of names) for (const m of names) if (n < m && (n.toLowerCase() === m.toLowerCase() || (Math.min(n.length, m.length) > 3 && levenshtein(n.toLowerCase(), m.toLowerCase()) <= 2))) C(`speakers "${n}" (${speakers.get(n)}) and "${m}" (${speakers.get(m)}) look like the same person spelt two ways`);
      // two story zones that overlap: both conversations can start at once
      for (const f of a.level ? [a.level] : files) {
        const zones = (data[f].boxes ?? []).filter((t) => t.say);
        for (let i = 0; i < zones.length; i++) for (let j = i + 1; j < zones.length; j++)
          if (overlap(boundsOf(zones[i]), boundsOf(zones[j]))) C(`${f}: story zones "${zones[i].tag}" and "${zones[j].tag}" overlap: both can start talking at once`);
      }
      // ids
      // an id belongs to one trigger (a conversation's lines share it, numbered -1, -2...): two triggers with one id clash
      const ids = new Map();
      for (const r of rows) if (r.id) { const key = `${r.level}|${r.idField.join(".")}`; const m = ids.get(r.id) ?? new Map(); m.set(key, r); ids.set(r.id, m); }
      for (const [id, m] of ids) if (m.size > 1) P(`id ${id} is used ${m.size} times (${[...m.values()].map((r) => `${r.level} ${r.tag}`).join("; ")}): copied triggers keep their id; give them new ones (lines_export assign_ids)`);
      const noId = mine.filter((r) => !r.id).length;
      if (noId) C(`${noId} of ${mine.length} lines have no id yet: lines_export with assign_ids gives them stable ones (needed for voice files and translation)`);

      // ---- story.json: its chapters against their levels, its cutscenes and lines, and the level zones that point into it
      if (story) {
        const zonesOf = (f) => [...(data[f]?.boxes ?? []), ...(data[f]?.decor ?? [])];
        const cuts = story.cutscenes ?? {}, used = { cutscene: new Set(), bark: new Set(), hint: new Set() };
        chapters.forEach((ch, i) => {
          const label = `story.json chapter ${ch.number ?? i + 1}`, lv = data[ch.level];
          for (const c of [ch.intro, ch.outro]) if (c != null) { used.cutscene.add(c); if (!own(cuts, c)) P(`${label}: cutscene "${c}" doesn't exist`); }
          if (!lv) return P(`${label}: its level "${ch.level}" isn't in Content/Levels`);
          const markers = new Set((lv.markers ?? []).map((m) => m.name));
          const marker = (name, what) => { if (name != null && !markers.has(name)) P(`${label}: ${what} marker "${name}" isn't in ${ch.level}'s markers`); };
          marker(ch.start, "start");
          if (!zonesOf(ch.level).some((t) => t.endChapter && t.tag != null && t.tag === ch.end)) P(`${label}: no box or decor in ${ch.level} has tag "${ch.end}" and endChapter: true (its end)`);
          for (const c of [ch.intro, ch.outro]) if (own(cuts, c)) (cuts[c] ?? []).forEach((s, k) => { for (const f of ["from", "to", "hero"]) marker(s[f], `${c} shot ${k + 1}'s ${f}`); });
          const cps = zonesOf(ch.level).filter((t) => t.checkpoint), orders = cps.map((t) => t.order).filter((o) => o != null);
          for (const t of cps) if (t.order == null) P(`${ch.level}: checkpoint ${t.tag ? `"${t.tag}" ` : ""}at ${where(t)} has no order`);
          for (const o of new Set(orders)) if (orders.filter((x) => x === o).length > 1) P(`${ch.level}: more than one checkpoint has order ${o}`);
          if (ch.firstCheckpoint != null && !orders.includes(ch.firstCheckpoint) && !(orders.length && ch.firstCheckpoint < Math.min(...orders)))   // below every zone's order = the chapter's start marker (Story.cs: continue there, no zone) (cps.length ? P : C)(`${label}: firstCheckpoint ${ch.firstCheckpoint} isn't any checkpoint's order in ${ch.level} (${cps.length ? orders.join(", ") : "it has no checkpoints"})`);
          for (const o of ch.objectives ?? []) {
            const what = `${label}: objective "${String(o.text ?? "").slice(0, 40)}"`;
            if (o.bark != null) { used.bark.add(o.bark); if (!own(story.barks, o.bark)) P(`${what}: bark "${o.bark}" isn't in story.json`); }
            // "encounter": that guard group all down moves it on (Story.cs CheckEncounters), so the level needs one of them
            if (o.encounter != null) { if (!(lv.guards ?? []).some((g) => g.group === o.encounter)) P(`${what} waits for guard group "${o.encounter}", but no guard in ${ch.level} has that group`); }
            else if (!zonesOf(ch.level).some((t) => t.tag != null && t.tag === o.zone)) P(`${what} waits for zone "${o.zone}", but no story zone in ${ch.level} has that tag`);
          }
        });
        for (const [c, shots] of Object.entries(cuts)) {
          if (!shots?.length) P(`story.json cutscene ${c} has no shots`);
          (shots ?? []).forEach((s, k) => { if (!(s.time > 0)) P(`story.json ${c} shot ${k + 1}: time ${s.time} (must be above 0)`); });
        }
        for (const r of storyRows) {
          const l = r.line, label = `story.json ${r.tag} "${r.raw.slice(0, 40)}${r.raw.length > 40 ? "..." : ""}"`, read = r.text.length / READ_CPS;
          if (!own(story.cast, l.who)) P(`${label}: who "${l.who}" isn't in the cast`);
          if (r.shot && l.at >= r.shot.time) P(`${label}: at ${l.at} s, but the shot lasts ${r.shot.time} s`);
          if (r.next && l.at + l.hold > r.next.at) C(`${label}: still on screen until ${+(l.at + l.hold).toFixed(2)} s when the next line starts at ${r.next.at} s`);
          if (l.hold < read) C(`${label}: hold ${l.hold} s, but reading it takes ${read.toFixed(1)} s`);
        }
        for (const f of files) for (const t of zonesOf(f)) {
          const at = `${f} ${t.tag ? `"${t.tag}"` : "a zone"} at ${where(t)}`;
          for (const k of ["bark", "hint", "cutscene"]) if (t[k] != null) { used[k].add(t[k]); if (!own(story[k + "s"], t[k])) P(`${at}: ${k} "${t[k]}" isn't in story.json`); }
          if (own(cuts, t.cutscene)) {   // a zone's cutscene plays in this level: its cameras and hero markers must be here
            const names = new Set((data[f].markers ?? []).map((m) => m.name));
            (cuts[t.cutscene] ?? []).forEach((s, k) => { for (const m of ["from", "to", "hero"]) if (s[m] != null && !names.has(s[m])) P(`${at}: cutscene ${t.cutscene} shot ${k + 1}'s ${m} marker "${s[m]}" isn't in ${f}'s markers`); });
          }
          if (t.event != null && !EVENTS.includes(t.event)) C(`${at}: event "${t.event}" isn't one the game knows (${EVENTS.join(", ")})`);
        }
        // a hint's "until": GameActions names, PlayerState names or InCover (Game/Story.cs HintDoneNow)
        const UNTIL = ["MoveForward", "MoveBack", "MoveLeft", "MoveRight", "Run", "Jump", "Drop", "Aim", "Fire", "Reload", "Weapon1", "Weapon2", "NextWeapon", "Grenade", "Interact", "Look", "Cover", "WalkToggle", "Crouch", "SwapShoulder", "ShoulderLeft", "ShoulderRight",
          "Grounded", "Airborne", "Hanging", "ClimbingUp", "OnPole", "Swinging", "Vaulting", "InCover"];
        for (const [id, h] of Object.entries(story.hints ?? {})) {
          for (const u of (h.until ?? "").split("|").map((s) => s.trim()).filter(Boolean)) if (!UNTIL.includes(u)) P(`story.json hint "${id}": until "${u}" isn't an action or player state (${UNTIL.join(", ")})`);
          if (h.stuckAfter != null && !(h.stuckAfter > 0)) P(`story.json hint "${id}": stuckAfter ${h.stuckAfter} (must be above 0)`);
          if (h.then != null) { if (!story.hints[h.then] || h.then === id) P(`story.json hint "${id}": then "${h.then}" isn't another hint`); else used.hint.add(h.then); }
        }
        for (const [k, all] of [["cutscene", cuts], ["bark", story.barks], ["hint", story.hints]]) for (const id of Object.keys(all ?? {})) if (!used[k].has(id)) C(`story.json ${k} "${id}" is never used by a chapter or a level zone`);
        out.push("", `story.json: ${chapters.length} chapters (${chapters.map((c) => c.level).join(", ")}), ${Object.keys(cuts).length} cutscenes, ${Object.keys(story.barks ?? {}).length} barks, ${Object.keys(story.hints ?? {}).length} hints, cast ${Object.keys(story.cast ?? {}).join(", ")}`);
      }

      // ---- can players get to each story zone? (the map tool, from the game's own movement numbers)
      const reach = [];
      if (!a.skip_map) {
        await ctx.buildGame();
        for (const f of a.level ? [a.level] : chain) {
          const dir = path.join(ctx.scratch, `story_map_${f.replace(/\.json$/, "")}`);
          fs.rmSync(dir, { recursive: true, force: true });
          await ctx.game(["--map", f, "--out", dir], { timeoutSec: 300 });
          const rep = fs.existsSync(path.join(dir, "map_report.txt")) ? fs.readFileSync(path.join(dir, "map_report.txt"), "utf8") : "";
          if (!rep) { C(`${f}: the map tool didn't run, so reachability isn't checked`); continue; }
          const zones = [...rep.matchAll(/^\s+(yes|NO)\s+(story zone ".*?"|exit to \S+|checkpoint|sets off collapse ".*?"|end of chapter ".*?"|sets off event ".*?") at (.*)$/gm)];
          const bad = zones.filter((m) => m[1] === "NO");
          reach.push(`  ${f}: ${zones.length - bad.length} of ${zones.length} story zones, exits and checkpoints can be reached`);
          for (const m of bad) P(`${f}: ${m[2]} at ${m[3]} can't be reached by the player (map tool)`);
          fs.rmSync(dir, { recursive: true, force: true });
        }
      }

      const sp = [...speakers.entries()].sort((x, y) => y[1] - x[1]).map(([n, c]) => `${n} ${c}`).join(", ");
      const n = (k) => mine.filter((r) => r.kind === k).length;
      const summary = [`${mine.length} lines${a.level ? ` in ${a.level}` : ` in ${new Set(rows.filter((r) => r.level !== "story.json").map((r) => r.level)).size} levels and story.json`} (${n("say")} said, ${n("start")} opening, ${n("cutscene")} cutscene, ${n("cutscene-line")} in story cutscenes, ${n("bark")} barks), about ${(mine.reduce((s, r) => s + r.text.length, 0) / READ_CPS / 60).toFixed(1)} min of reading`,
        `speakers: ${sp || "(none named: lines without \"Name:\" are narration)"}`];
      return { text: [...out, "", ...summary, ...(reach.length ? ["", "Reachability:", ...reach] : []), "", problems.length || checks.length ? `${problems.length} problems, ${checks.length} to check:` : "No problems.", ...problems, ...checks].join("\n"), isError: problems.length > 0 };
    },
  },
  {
    name: "lines_export",
    description: "Every spoken or shown line of the game in one lines.csv (Art/story/lines.csv): id, level, kind (start/say/cutscene, and story.json's cutscene-line/bark), speaker, text, characters, seconds on screen at reading speed, where it's triggered. It's the voice-acting script and the source for translation; voice files and translations are keyed by id. assign_ids: give stable ids (<level>.<kind>.<n>; one per trigger, conversation lines get -1, -2...) to lines that have none, written into the level files (sayId / cutsceneTextId / startSubtitleId; comments kept, old files backed up to LevelBackups/), and without level also to story.json's lines (<cutscene>.<shot>.<line>, <bark>.<n>). Ids, once given, never change when the text does.",
    inputSchema: { type: "object", properties: { assign_ids: { type: "boolean" }, level: { type: "string", description: "give ids in this level only (the export always covers every level)" } } },
    async run(a, ctx) {
      const files = allLevels(ctx);
      const notes = [];
      let assigned = 0;
      if (a.assign_ids) {
        const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19);
        if (a.level && !files.includes(a.level)) throw new Error(`no level ${a.level}`);
        for (const f of a.level ? [a.level] : files) {
          const file = path.join(levelsDir(ctx), f);
          const lv = readLevel(file);
          const base = f.replace(/\.json$/, "");
          const used = new Set(linesOf(f, lv.data, ctx.root).map((r) => r.id).filter(Boolean));
          const next = (kind) => { for (let n = 1; ; n++) { const id = `${base}.${kind}.${String(n).padStart(3, "0")}`; if (!used.has(id)) { used.add(id); return id; } } };
          const edits = [];   // { key, value, idKey, id, owner }: each id goes in right after its line's own text
          if (lv.data.startSubtitle && !lv.data.startSubtitleId) edits.push({ key: "startSubtitle", value: lv.data.startSubtitle, idKey: "startSubtitleId", id: next("start"), owner: lv.data });
          if (lv.data.rpgAmbush && !lv.data.rpgAmbush.loadingTextId) edits.push({ key: lv.data.rpgAmbush.loadingText != null ? "loadingText" : null, value: lv.data.rpgAmbush.loadingText, idKey: "loadingTextId", id: next("cutscene"), owner: lv.data.rpgAmbush });
          for (const section of ["boxes", "decor"]) for (const t of lv.data[section] ?? []) {
            if (t.say && !t.sayId) edits.push({ key: "say", value: t.say, idKey: "sayId", id: next("say"), owner: t });
            if (t.cutsceneText && !t.cutsceneTextId) edits.push({ key: "cutsceneText", value: t.cutsceneText, idKey: "cutsceneTextId", id: next("cutscene"), owner: t });
          }
          if (!edits.length) continue;
          fs.mkdirSync(path.join(ctx.root, "LevelBackups"), { recursive: true });
          fs.copyFileSync(file, path.join(ctx.root, "LevelBackups", `${base}_${stamp}.json`));
          const original = fs.readFileSync(file, "utf8");
          let how = "";
          const inserted = insertIds(original, edits);
          for (const e of edits) e.owner[e.idKey] = e.id;   // what the file must say afterwards
          if (inserted && sameData(readText(inserted), lv.data)) { fs.writeFileSync(file, inserted); how = "only the ids added; nothing else in the file changed"; }
          else { const lost = writeLevel(file, lv); how = `rewritten in the editor's style (an id's place couldn't be found exactly)${lost.length ? `; ${lost.length} comment(s) couldn't be kept (in the backup)` : ""}`; }
          readLevel(file);   // must still parse
          assigned += edits.length;
          notes.push(`${f}: gave ${edits.length} id(s), ${how}${lv.header.some((h) => /Art\/\w+\.py|rerun overwrites/i.test(h)) ? ` - NOTE: this level is written by ${lv.header.join(" ").match(/Art\/\w+\.py/)?.[0] ?? "a script (see its header)"}; rerunning it drops the ids unless the script writes them too` : ""}`);
        }
        const { story } = a.level ? {} : readStory(ctx);
        const lines = story ? storyLines(story) : [], usedIds = new Set(lines.map((r) => r.id).filter(Boolean));
        // each id goes right after its line's "text" (and its "hold" when that comes next); never a rewrite: story.json is laid out by hand
        const edits = lines.filter((r) => !r.id && typeof r.line.text === "string").map((r) => {
          let id = r.newId;
          for (let k = 2; usedIds.has(id); k++) id = `${r.newId}-${k}`;
          usedIds.add(id);
          return { key: "text", value: r.line.text, after: `(?:\\s*,\\s*"hold"\\s*:\\s*-?[\\d.eE+-]+)?`, idKey: "id", id, owner: r.line };
        });
        if (edits.length) {
          const inserted = insertIds(fs.readFileSync(storyPath(ctx), "utf8"), edits);
          for (const e of edits) e.owner.id = e.id;
          if (inserted && sameData(readText(inserted), story)) {
            fs.mkdirSync(path.join(ctx.root, "LevelBackups"), { recursive: true });
            fs.copyFileSync(storyPath(ctx), path.join(ctx.root, "LevelBackups", `story_${stamp}.json`));
            fs.writeFileSync(storyPath(ctx), inserted);
            assigned += edits.length;
            notes.push(`story.json: gave ${edits.length} id(s), only the ids added`);
          } else notes.push(`story.json: ${edits.length} line(s) need an id, but their place in the file couldn't be found exactly, so nothing was written (add "id" by hand)`);
        }
      }
      const rows = [...files.flatMap((f) => linesOf(f, readLevel(path.join(levelsDir(ctx), f)).data, ctx.root)), ...storyLines(readStory(ctx).story ?? {})];
      const q = (s) => /[",\n]/.test(String(s)) ? `"${String(s).replace(/"/g, '""')}"` : String(s);
      const csv = ["id,level,kind,speaker,text,chars,seconds,trigger,where", ...rows.map((r) => [fullId(r), r.level, r.kind, r.speaker, r.text, r.text.length, Math.max(1.5, r.text.length / READ_CPS).toFixed(1), r.tag, r.where].map(q).join(","))];
      const outFile = path.join(ctx.root, "Art", "story", "lines.csv");
      fs.mkdirSync(path.dirname(outFile), { recursive: true });
      fs.writeFileSync(outFile, "﻿" + csv.join("\r\n") + "\r\n");   // BOM + CRLF: opens right in Excel
      const missing = rows.filter((r) => !r.id).length;
      return { text: [`${rows.length} lines from ${files.length} levels and story.json -> Art/story/lines.csv${a.assign_ids ? `; gave ${assigned} id(s)` : ""}`, ...notes,
        missing ? `${missing} lines still have no id (lines_export assign_ids gives them)` : "every line has an id",
        "", ...csv.slice(0, 16), csv.length > 16 ? `... ${csv.length - 16} more rows` : ""].join("\n") };
    },
  },
];
