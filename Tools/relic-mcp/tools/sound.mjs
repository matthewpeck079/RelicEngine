// The sound lab (Tools/SoundLab): make sounds from nothing, run them through your own VST3 plugins with our
// own host, look at them, and put them in the game. Nothing here opens an audio device, so nothing is ever heard;
// plugins are only opened if they're in Tools/SoundLab/licensed.txt, and always on an invisible desktop.
import fs from "node:fs";
import path from "node:path";

const rel = (ctx, p) => path.relative(ctx.root, p).replaceAll("\\", "/");

const RECIPE = `Recipe (JSON): { length: s, channels: 1|2, seed, variants: N (writes name_0..N-1, like the game's variants), vary: {pitch: semitones, length: 0.1},
  layers: [ { osc: sine|saw|square|pulse|triangle|noise|pink|brown|fm|pluck|sample, start: s, length: s,
              freq: 440 | [[t, hz], ...] (a sweep), amp: 0.8 | [[t, v], ...], env: {a, d, s, r, curve} | [[t, v], ...],
              filter: {type: lowpass|highpass|bandpass|notch, freq: hz | [[t, hz]...], q}, pan: -1..1 | curve (stereo),
              detune: cents, unison: N, spread: cents, pw (pulse width), fm: {ratio, index}, damp (pluck 0..1),
              file + speed (sample: a .wav path), vibrato: {rate, cents}, tremolo: {rate, depth} } ],
  fx: [ {type: gain db | normalize peak | drive amount mix | bitcrush bits rate | lowpass/highpass/bandpass/notch freq q |
         delay time feedback mix | reverb size damp mix | reverse | fade in out | trim db start | pitch semitones} ] }`;

const SPEC = `Render spec (JSON): { input: "file.wav" | {synth: <recipe>} (leave out for an instrument), notes: [{pitch: 60 | "C4", start: s, length: s, velocity: 0..1 or 1..127}],
  length: s, tail: s (default 2, for reverb tails), rate, block, mono: bool, normalize: peak, bits: 16|24|32, fx: [built-in fx after the chain],
  chain: [ { plugin: "ValhallaRoom", class: (for shells), preset: "x.vstpreset", bypass: bool, save_preset: "x.vstpreset",
             params: { "decay": "4.0 s" (as the plugin shows it) | 0.35 (a JSON number = normalized 0..1) | "plain:440" },
             automation: { "HiCut": [[t, value], ...] } } ] }
Paths in a spec are relative to the project folder.`;

let built = false;
async function lab(ctx) {
  const exe = path.join(ctx.root, "Tools", "SoundLab", "bin", "Debug", "net8.0", "SoundLab.exe");
  if (!built) {
    const r = await ctx.run("dotnet", ["build", path.join(ctx.root, "Tools", "SoundLab", "SoundLab.csproj"), "-nologo", "-v", "q"], { timeoutSec: 300 });
    if (r.code !== 0) throw new Error("the sound lab didn't build:\n" + (r.stdout + r.stderr).split(/\r?\n/).filter((l) => / error /.test(l)).slice(0, 8).join("\n"));
    built = true;
  }
  return exe;
}

/** Runs a lab command and returns its JSON report. Plugin commands go on the invisible desktop. */
async function runLab(ctx, args, { hidden = false, timeoutSec = 300 } = {}) {
  const exe = await lab(ctx);
  fs.mkdirSync(ctx.scratch, { recursive: true });
  const report = path.join(ctx.scratch, `lab_${process.pid}_${Date.now()}.json`);
  fs.rmSync(report, { force: true });
  const r = hidden
    ? await ctx.runHidden(exe, [...args, "--report", report], { done: report, timeoutSec, cwd: ctx.root })
    : await ctx.run(exe, [...args, "--report", report], { timeoutSec, cwd: ctx.root });
  if (!fs.existsSync(report)) {
    throw new Error(`the lab stopped without a report (exit ${r.code}${r.timedOut ? ", timed out" : ""}): a plugin may have crashed or be waiting on a dialog.\n${(r.stderr || "").trim()}`);
  }
  const rep = JSON.parse(fs.readFileSync(report, "utf8"));
  fs.rmSync(report, { force: true });
  if (!rep.ok) throw new Error(rep.error);
  return rep.result;
}

const labDir = (ctx) => path.join(ctx.root, "Art", "shots", "sound_lab");
const recipesDir = (ctx) => path.join(ctx.root, "Art", "sound_recipes");
const soundsDir = (ctx) => path.join(ctx.root, "Content", "Sounds");

function stats(s) {
  return `${s.seconds}s ${s.rate} Hz ${s.channels}ch, peak ${s.peak_db} dB, rms ${s.rms_db} dB, crest ${s.crest_db} dB, starts ${s.starts_at_s}s, audible until ${s.audible_until_s}s, brightness ${s.brightness_hz} Hz, energy ${s.energy_low_mid_high}${s.lufs !== undefined ? `, loudness ${s.lufs} LUFS, true peak ${s.true_peak_dbtp} dBTP` : ""}${s.warnings?.length ? "\n  WARN " + s.warnings.join("; ") : ""}`;
}

/** The game's sounds: GameAudio's Table (name, variants, how it's made) and where each is played. */
function gameSounds(ctx) {
  const src = fs.readFileSync(path.join(ctx.root, "Game", "GameAudio.cs"), "utf8");
  const lines = src.split(/\r?\n/);
  const table = [...src.matchAll(/\("([a-z_]+)",\s*(\d+),\s*([^\n]*?)\),?\s*$/gm)].map((m) => ({ name: m[1], variants: +m[2], made: m[3].trim() }));
  // Cosmetic sounds raised elsewhere through ShotEffects.OnSound, which GameAudio plays: by name, by a prefix
  // ("impact_" + material) or handed to a helper as a string ("casing").
  const game = path.join(ctx.root, "Game");
  const others = fs.readdirSync(game).filter((f) => f.endsWith(".cs") && f !== "GameAudio.cs")
    .flatMap((f) => fs.readFileSync(path.join(game, f), "utf8").split(/\r?\n/).map((l, i) => ({ f, n: i + 1, l })))
    .filter((x) => /OnSound|StepBits\(/.test(x.l));
  for (const t of table) {
    t.played = lines.map((l, i) => [l, i + 1]).filter(([l]) => l.includes(`"${t.name}"`) && /Play\(|OnStone|\?/.test(l) && !l.trim().startsWith("(\"")).map(([l, n]) => `GameAudio.cs:${n}: ${l.trim()}`);
    const prefix = t.name.includes("_") ? t.name.slice(0, t.name.indexOf("_") + 1) : null;
    for (const x of others)
      if (x.l.includes(`"${t.name}"`) || (prefix && x.l.includes(`"${prefix}" +`))) t.played.push(`${x.f}:${x.n}: ${x.l.trim()}`);
    const dir = soundsDir(ctx);
    t.files = fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => new RegExp(`^${t.name}(_\\d+)?\\.wav$`, "i").test(f)).sort((a, b) => (+(a.match(/_(\d+)\./)?.[1] ?? 0)) - (+(b.match(/_(\d+)\./)?.[1] ?? 0))) : [];
  }
  return table;
}

export default [
  {
    name: "sound_game",
    description: "The game's sounds (Game/GameAudio.cs): each name, how many variants, how it's made in code, where it's played (state changes, events), and whether files in Content/Sounds replace it. Use these names with sound_install.",
    inputSchema: { type: "object", properties: {} },
    async run(_a, ctx) {
      const t = gameSounds(ctx);
      return { text: t.map((s) => `${s.name}  x${s.variants}  ${s.files.length ? `REPLACED by Content/Sounds/${s.files.join(", ")}` : `made in code: ${s.made}`}\n${s.played.map((p) => "    " + p).join("\n") || "    (a looping bed: plays for the whole level)"}`).join("\n") };
    },
  },
  {
    name: "sound_synth",
    description: "Make a sound from nothing (no plugins): layers of oscillators, noise, FM, plucked strings or samples with pitch sweeps, envelopes, filter sweeps, then built-in effects. Writes Art/shots/sound_lab/<name>.wav (or <name>_0..N-1 with variants) plus a waveform+spectrogram picture each, and the recipe beside it. Seeded: same recipe, same sound.\n" + RECIPE,
    inputSchema: { type: "object", required: ["name", "recipe"], properties: { name: { type: "string" }, recipe: { type: "object" } } },
    async run(a, ctx) {
      ctx.safeName(a.name);
      const dir = labDir(ctx);
      fs.mkdirSync(dir, { recursive: true });
      for (const f of fs.readdirSync(dir)) if (new RegExp(`^${a.name}(_\\d+)?\\.(wav|png)$`).test(f)) fs.rmSync(path.join(dir, f));
      const recipe = path.join(dir, `${a.name}.json`);
      fs.writeFileSync(recipe, JSON.stringify(a.recipe, null, 2));
      const res = await runLab(ctx, ["synth", recipe, path.join(dir, `${a.name}.wav`)]);
      return { text: res.map((m) => `${rel(ctx, m.file)}: ${stats(m.stats)}`).join("\n") + `\nrecipe: ${rel(ctx, recipe)}`, images: res.map((m) => m.png).filter(Boolean) };
    },
  },
  {
    name: "sound_vsts",
    description: "Your VST3 plugins (found without loading any: from each plugin's moduleinfo.json or REAPER's plugin list). Shows instrument/effect, vendor, categories and whether it's in Tools/SoundLab/licensed.txt; only licensed ones can be used. Filter by text and kind.",
    inputSchema: { type: "object", properties: { filter: { type: "string" }, kind: { type: "string", enum: ["instrument", "effect"] }, licensed_only: { type: "boolean" }, refresh: { type: "boolean" } } },
    async run(a, ctx) {
      if (a.refresh) await runLab(ctx, ["scan", "--refresh"]);
      const r = await runLab(ctx, ["list", ...(a.filter ? [a.filter] : []), ...(a.kind === "instrument" ? ["--instruments"] : a.kind === "effect" ? ["--effects"] : [])]);
      const rows = r.plugins.filter((p) => !a.licensed_only || p.licensed);
      return {
        text: `${rows.length} shown (${r.licensed_count} licensed of ${r.count}); licence list: ${rel(ctx, r.licence_list)}\n` +
          rows.slice(0, 400).map((p) => `${p.licensed ? "OK " : "-- "} ${p.plugin}${p.class !== p.plugin ? ` / ${p.class}` : ""}  [${p.kind}] ${p.vendor}${p.categories ? "  " + p.categories : ""}`).join("\n") +
          (rows.length > 400 ? `\n... ${rows.length - 400} more (filter it)` : "") +
          (r.licensed_count === 0 ? "\nNo plugin is licensed yet: the user adds the ones they own to Tools/SoundLab/licensed.txt (never add names yourself unless the user tells you they own them)." : ""),
      };
    },
  },
  {
    name: "sound_vst_params",
    description: "Open one licensed VST3 (invisibly, silently) and list its parameters: name, id, current value as the plugin shows it, units, steps, default; plus instrument/effect, channels and latency. Use the names in sound_render params/automation.",
    inputSchema: { type: "object", required: ["plugin"], properties: { plugin: { type: "string" }, class: { type: "string" }, filter: { type: "string" }, all: { type: "boolean", description: "include hidden parameters" } } },
    async run(a, ctx) {
      const r = await runLab(ctx, ["params", a.plugin, ...(a.class ? ["--class", a.class] : []), ...(a.filter ? ["--filter", a.filter] : []), ...(a.all ? ["--all"] : [])], { hidden: true, timeoutSec: 90 });
      return { text: `${r.plugin} by ${r.vendor} [${r.kind}${r.categories ? ", " + r.categories : ""}], ${r.input_channels} in, latency ${r.latency_samples} samples, ${r.parameter_count} parameters (${r.shown} shown)${r.notes?.length ? "\nnotes: " + r.notes.join("; ") : ""}\n` +
        r.parameters.map((p) => `  ${p.name} [#${p.id}] = ${p.shows}${p.units ? " " + p.units : ""}  (${p.value}${p.steps ? `, ${p.steps + 1} choices` : ""}, default ${p.default}${p.flags ? ", " + p.flags : ""})`).join("\n") };
    },
  },
  {
    name: "sound_render",
    description: "Run sound through a chain of your licensed VST3 plugins with our own host, offline, invisibly and silently (no audio device): effects on a .wav or a synth recipe, notes into an instrument, parameters set by name, automation, presets in/out. Writes Art/shots/sound_lab/<name>.wav + picture and the spec beside it.\n" + SPEC,
    inputSchema: { type: "object", required: ["name", "spec"], properties: { name: { type: "string" }, spec: { type: "object" }, timeout_sec: { type: "number" } } },
    async run(a, ctx) {
      ctx.safeName(a.name);
      const dir = labDir(ctx);
      fs.mkdirSync(dir, { recursive: true });
      const spec = { ...a.spec, out: path.join(dir, `${a.name}.wav`), png: path.join(dir, `${a.name}.png`) };
      const abs = (p) => (typeof p === "string" && !path.isAbsolute(p) ? path.join(ctx.root, p) : p);
      if (typeof spec.input === "string") spec.input = ctx.inRoot(spec.input);
      spec.chain = (spec.chain ?? []).map((l) => ({ ...l, ...(l.preset ? { preset: ctx.inRoot(l.preset) } : {}), ...(l.save_preset ? { save_preset: ctx.inRoot(l.save_preset) } : {}) }));
      const file = path.join(dir, `${a.name}.render.json`);
      fs.writeFileSync(file, JSON.stringify(spec, null, 2));
      const r = await runLab(ctx, ["render", file], { hidden: true, timeoutSec: a.timeout_sec ?? 300 });
      return {
        text: `${rel(ctx, r.out)}: ${stats(r.stats)}\n` + r.chain.map((s) => s.bypassed ? `  ${s.plugin}: bypassed` : `  ${s.plugin} (${s.kind}, ${s.ms} ms, latency ${s.latency_samples})${Object.keys(s.set ?? {}).length ? ": " + Object.entries(s.set).map(([k, v]) => `${k} = ${v}`).join(", ") : ""}${s.notes?.length ? "\n    notes: " + s.notes.join("; ") : ""}`).join("\n") + `\nspec: ${rel(ctx, file)}`,
        images: [r.png].filter(Boolean),
      };
    },
  },
  {
    name: "sound_analyze",
    description: "Look at any .wav: length, peak/RMS/crest, when it starts and stops being audible, brightness, low/mid/high energy, warnings (clipping, silence at the start, DC, NaN), and a waveform + log spectrogram picture.",
    inputSchema: { type: "object", required: ["file"], properties: { file: { type: "string" } } },
    async run(a, ctx) {
      const f = ctx.inRoot(a.file);
      fs.mkdirSync(labDir(ctx), { recursive: true });
      const png = path.join(labDir(ctx), `analyze_${path.basename(f, path.extname(f))}.png`);
      const r = await runLab(ctx, ["analyze", f, "--png", png]);
      return { text: `${a.file}: ${stats(r.stats)}`, images: [png] };
    },
  },
  {
    name: "sound_install",
    description: "Put lab sounds in the game: they replace a game sound (names from sound_game) as Content/Sounds/<sound>_0..N.wav, one per variant, written as 16-bit 44.1 kHz (resampled if needed; mono unless stereo: true), and the game plays them instead of the code version. `from` = lab names or .wav paths (a lab name with variants brings all of them). The recipe/spec goes to Art/sound_recipes/ so it can be made again. Old files for that sound are moved to Art/shots/sound_lab/replaced/.",
    inputSchema: { type: "object", required: ["sound", "from"], properties: { sound: { type: "string" }, from: { type: "array", items: { type: "string" } }, stereo: { type: "boolean" } } },
    async run(a, ctx) {
      ctx.safeName(a.sound);
      const known = gameSounds(ctx);
      const target = known.find((s) => s.name === a.sound);
      if (!target) throw new Error(`the game has no sound "${a.sound}": ${known.map((s) => s.name).join(", ")} (a new sound also needs code that plays it, in Game/GameAudio.cs)`);
      const lab_ = labDir(ctx);
      const sources = [];
      for (const f of a.from) {
        if (/^[A-Za-z0-9_-]+$/.test(f)) {
          const variants = fs.existsSync(lab_) ? fs.readdirSync(lab_).filter((x) => new RegExp(`^${f}_\\d+\\.wav$`).test(x)).sort((x, y) => +x.match(/_(\d+)\./)[1] - +y.match(/_(\d+)\./)[1]) : [];
          const one = path.join(lab_, `${f}.wav`);
          if (fs.existsSync(one)) sources.push(one); else if (variants.length) sources.push(...variants.map((v) => path.join(lab_, v)));
          else throw new Error(`no lab sound "${f}" in Art/shots/sound_lab`);
          for (const ext of [".json", ".render.json"]) {
            const rec = path.join(lab_, f + ext);
            if (fs.existsSync(rec)) { fs.mkdirSync(recipesDir(ctx), { recursive: true }); fs.copyFileSync(rec, path.join(recipesDir(ctx), `${a.sound}${ext}`)); }
          }
        } else sources.push(ctx.inRoot(f));
      }
      const dir = soundsDir(ctx);
      fs.mkdirSync(dir, { recursive: true });
      const old = target.files;
      if (old.length) {
        const bak = path.join(lab_, "replaced", `${a.sound}_${new Date().toISOString().replace(/[:.]/g, "-")}`);
        fs.mkdirSync(bak, { recursive: true });
        for (const f of old) fs.renameSync(path.join(dir, f), path.join(bak, f));
      }
      const out = [];
      for (let i = 0; i < sources.length; i++) {
        const dst = path.join(dir, `${a.sound}_${i}.wav`);
        // 44.1 kHz 16-bit is what the game's files are (Tests/SoundFileTests.cs), whatever rate the source was made at
        const r = await runLab(ctx, ["convert", sources[i], dst, "--bits", "16", "--rate", "44100", ...(a.stereo ? [] : ["--mono"])]);
        out.push(`${rel(ctx, dst)} <- ${rel(ctx, sources[i])}: ${stats(r.stats)}`);
      }
      const credits = path.join(dir, "CREDITS.md");
      const credited = fs.existsSync(credits) && new RegExp(`\\b${a.sound}_0\\b`).test(fs.readFileSync(credits, "utf8"));
      const warn = credited ? "" : `\nWARN Content/Sounds/CREDITS.md has no row naming ${a.sound}_0: add one (source, author, page, licence words, or the recipe for a made sound), or SoundFileTests' Every_sound_file_is_credited fails.`;
      return { text: `${a.sound} now plays ${sources.length} file variant(s) (was ${old.length ? old.join(", ") : "made in code, " + target.variants + " variants"}):\n${out.join("\n")}\nIt's played from: ${target.played.join("; ") || "the level's bed loop"}. Rebuild/run the game to hear it.${warn}` };
    },
  },
  {
    name: "sound_uninstall",
    description: "Go back to the code-made version of a game sound: moves its Content/Sounds files to Art/shots/sound_lab/replaced/.",
    inputSchema: { type: "object", required: ["sound"], properties: { sound: { type: "string" } } },
    async run(a, ctx) {
      ctx.safeName(a.sound);
      const t = gameSounds(ctx).find((s) => s.name === a.sound);
      if (!t || !t.files.length) return { text: `${a.sound}: no files to remove; it's made in code.` };
      const bak = path.join(labDir(ctx), "replaced", `${a.sound}_${new Date().toISOString().replace(/[:.]/g, "-")}`);
      fs.mkdirSync(bak, { recursive: true });
      for (const f of t.files) fs.renameSync(path.join(soundsDir(ctx), f), path.join(bak, f));
      return { text: `${a.sound} is made in code again; its files (${t.files.join(", ")}) are in ${rel(ctx, bak)}.` };
    },
  },
];
