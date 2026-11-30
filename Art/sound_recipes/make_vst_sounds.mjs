// Makes every game sound by playing synths in our own VST host (Tools/SoundLab), on the invisible desktop like the
// relic MCP's sound_render: FabFilter One (tuned thumps, glides, chirps) and UADx PolyMAX (keyboard plucks, bells,
// pads), then Saturn 2 / Pro-Q 3 / Pro-R 2 / Pro-L 2. Tonal and warm on purpose: little noise, soft high end.
//   node Art/sound_recipes/make_vst_sounds.mjs [filter]    -> Art/shots/sound_lab/vs3_<sound>[_n].wav
// Then install each with the MCP: sound_install { sound: "step", from: ["vs3_step"] }.
// Specs are also written to Art/sound_recipes/specs/. Waves keyboards render silence in this host: not used.
import fs from "fs";
import path from "path";
import { execFileSync } from "child_process";
import { fileURLToPath } from "url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const lab = path.join(root, "Art/shots/sound_lab");
const specs = path.join(root, "Art/sound_recipes/specs");
const exe = path.join(root, "Tools/SoundLab/bin/Debug/net8.0/SoundLab.exe");
const hidden = path.join(root, "Tools/relic-mcp/hidden-run.ps1");
const only = process.argv[2] ?? "";
fs.mkdirSync(lab, { recursive: true });
fs.mkdirSync(specs, { recursive: true });

// ---------------------------------------------------------------- plugins
const ms = (s) => `${(s * 1000).toFixed(2)} ms`;
const note = (pitch, start, length, velocity) => ({ pitch, start, length, velocity });

const ONE = {
  "Wave Form": "Triangle", "Pitch": "0.000 notes", "Scale": 0.3333, "Pulse Width": 0, "Pulse Width Mod": 0, "Cutoff": "1000.000 Hz",
  "Peak": 0.15, "Attack": "0.000 ms", "Decay": "60.00 ms", "Sustain": 0, "Release": "40.00 ms", "Hold": 0, "MG Type": "Triangle",
  "MG Wave Form": 0.5, "MG Frequency": 0.2, "Oscillator MG": 0, "Filter MG": 0, "Oscillator EG": 0, "Oscillator EG Type": 0,
  "Filter EG": 0.35, "Filter EG Type": 0, "Portamento": 0, "Noise": 0, "NoiseType": "Pink", "Volume": "0.00 dB",
  "Filter Kbd Track": 0.4, "Filter Velocity": 0.4, "Polyphony": "Poly", "Sync Mode": 0, "Velocity Sensitivity": 0.7,
};
const one = (p, automation) => ({ plugin: "FabFilter One", params: { ...ONE, ...p }, ...(automation ? { automation } : {}) });
// PolyMAX: shapes are a 0..1 dial (0 triangle, 0.25 saw, 0.5 square); bipolar dials sit at 0.5 for zero.
const POLY = {
  "Polyphony": "POLY", "Master Volume": "47", "Osc 1 Shape": 0, "Osc 1 Volume": "80", "Osc 1 Coarse Tune": "0", "Osc 1 Fine Tune": "0.00",
  "Osc 1 FM Amount": "0", "Osc 2 Shape": 0, "Osc 2 Volume": "0", "Osc 2 Coarse Tune": "12", "Osc 2 Fine Tune": "0.00", "Osc 2 Sync": "0.00",
  "Noise Volume": "0", "Filter Mode": "LP", "Filter Cutoff Freq": "3.00 k", "Filter Resonance": "0", "Filter Env Amt": "0", "Filter Key Follow": "0%",
  "Filter LFO Amt": 0.5, "Pitch Mod": 0.5, "Osc1 Shape Mod": 0.5, "Osc2 Shape Mod": 0.5, "Osc1 FM Mod": "0.00", "Osc2 Sync Mod": "0.00", "Mod Wheel Amt": 0,
  "Amp Env Attack": ".001", "Amp Env Decay": "0.40", "Amp Env Sustain": "0%", "Amp Env Release": "0.30", "Amp Env Velocity": "60%",
  "Filter Env Attack": ".001", "Filter Env Decay": "0.20", "Filter Env Sustain": "0%", "Filter Env Velocity": "50%",
  "Glide Rate": "0", "Mod FX Enable": "OFF", "Space FX Amount": "0",
};
const poly = (p) => ({ plugin: "uaudio_polymax", params: { ...POLY, ...p } });
const sat = (drive, input = 0) => ({ plugin: "FabFilter Saturn 2", params: { "Input Gain": `${input.toFixed(2)} dB`, "Band 1 Style": "Warm Tape", "Band 1 Drive": `${drive.toFixed(1)}%`, "Band 1 Mix": "100%", "Mix": "100%", "Band 1 Feedback Amount": "0.000 %" } });
/** Pro-Q 3 bands: [shape, Hz, gain dB, Q]; the rest of bands 1-5 are switched off. */
const eq = (...bands) => {
  const params = {};
  for (let i = 1; i <= 5; i++) {
    const b = bands[i - 1];
    params[`Band ${i} Used`] = b ? "Used" : "Unused";
    if (!b) continue;
    params[`Band ${i} Shape`] = b[0];
    params[`Band ${i} Frequency`] = `${b[1]} Hz`;
    params[`Band ${i} Dynamic Range`] = "0.00 dB";
    if (b[0] === "Bell") { params[`Band ${i} Gain`] = `${b[2].toFixed(2)} dB`; params[`Band ${i} Q`] = (b[3] ?? 1).toFixed(3); }
  }
  return { plugin: "FabFilter Pro-Q 3", params };
};
/** Pro-L 2 late in a chain: shaves the attack so the body sits louder (its latency is compensated by the host). */
const lim = (gain) => ({ plugin: "FabFilter Pro-L 2", params: { "Gain": `${gain.toFixed(2)} dB`, "Style": "Aggressive", "Lookahead": "5.000 ms", "Attack": "0.000 ms", "Release": "10.0 ms", "Output Level": "-0.50 dBTP", "True Peak Limiting": "Off", "Unity Gain": "Off" } });
const verb = (space, mix, distance, predelay = 0) => ({ plugin: "FabFilter Pro-R 2", params: {
  "Space": space < 1 ? ms(space) : `${space.toFixed(3)} sec`, "Mix": `${mix.toFixed(1)}%`, "Distance": `${distance.toFixed(1)}%`, "Predelay": ms(predelay) } });

// ---------------------------------------------------------------- running the lab
function run(args, timeout = 180) {
  const rep = path.join(lab, `gen_report_${process.pid}.json`);
  fs.rmSync(rep, { force: true });
  try {
    execFileSync("pwsh", ["-NoProfile", "-File", hidden, "-Exe", exe, "-ArgsJson", JSON.stringify([...args, "--report", rep]), "-Done", rep, "-Timeout", String(timeout)], { stdio: ["ignore", "ignore", "pipe"] });
  } catch (e) { if (!fs.existsSync(rep)) throw new Error(`lab stopped without a report: ${e.stderr ?? e.message}`); }
  const r = JSON.parse(fs.readFileSync(rep, "utf8"));
  fs.rmSync(rep, { force: true });
  if (!r.ok) throw new Error(r.error);
  return r.result;
}
function show(name, s) {
  console.log(`${name.padEnd(20)} ${s.seconds}s  peak ${s.peak_db} dB  rms ${s.rms_db} dB  crest ${s.crest_db}  until ${s.audible_until_s}s  ${s.energy_low_mid_high}${s.warnings?.length ? "  WARN " + s.warnings.join("; ") : ""}`);
}
function render(name, spec) {
  if (!name.includes(only)) return;
  const out = path.join(lab, `${name}.wav`);
  const file = path.join(specs, `${name}.render.json`);
  fs.writeFileSync(file, JSON.stringify({ ...spec, out, png: out.replace(/\.wav$/, ".png") }, null, 2));
  show(name, run(["render", file]).stats);
}
/** Sums finished VST renders (the lab's sample mixer: gain and summing only). */
function mix(name, length, parts, peak) {
  if (!name.includes(only)) return;
  const recipe = { length, channels: 1, layers: parts.map(([f, amp]) => ({ osc: "sample", file: path.join(lab, `${f}.wav`), speed: 1, amp })), fx: [{ type: "normalize", peak }] };
  const file = path.join(specs, `${name}.mix.json`);
  fs.writeFileSync(file, JSON.stringify(recipe, null, 2));
  show(name, run(["synth", file, path.join(lab, `${name}.wav`)])[0].stats);
}
const hit1 = (notes, length, tail, normalize, chain, fadeOut = 0.04) => ({ notes, length, tail, mono: true, normalize, fx: [{ type: "fade", in: 0, out: fadeOut }], chain });

// ---------------------------------------------------------------- footsteps: soft tuned "tup" (dirt) and a brighter "tik" (stone), heel then toe
[55, 57, 53, 58, 56, 54].forEach((p, i) => {
  const toe = 0.035 + (i % 3) * 0.007;
  render(`vs3_step_${i}`, hit1([note(p, 0, 0.04, 0.95), note(p + 5, toe, 0.03, 0.55)], 0.1, 0.22, 0.8,
    [one({ "Cutoff": "900.000 Hz", "Decay": "45.00 ms", "Release": "30.00 ms", "Oscillator EG": 0.18, "Noise": "-20.00 dB" }),
      sat(15), eq(["Low Cut", 70], ["Bell", 200, 2, 1], ["High Cut", 4500]), verb(0.35, 6, 25)]));
});
[64, 66, 62, 67].forEach((p, i) => {
  render(`vs3_stepstone_${i}`, hit1([note(p, 0, 0.03, 1), note(p + 7, 0.03 + i * 0.004, 0.02, 0.5)], 0.08, 0.25, 0.95,
    [one({ "Cutoff": "2200.000 Hz", "Peak": 0.35, "Decay": "30.00 ms", "Release": "25.00 ms", "Oscillator EG": 0.12, "Filter EG": 0.3, "Noise": "-22.00 dB", "NoiseType": "White" }),
      eq(["Low Cut", 150], ["High Cut", 8000]), verb(0.5, 9, 25)]));
});

// ---------------------------------------------------------------- movement
// jump: a rising glide (mono One, overlapping notes slide up)
[[60, 67], [62, 69]].forEach(([a, b], i) =>
  render(`vs3_jump_${i}`, hit1([note(a, 0, 0.08, 0.9), note(b, 0.06, 0.12, 0.9)], 0.2, 0.25, 0.22,
    [one({ "Polyphony": "Mono", "Portamento": "70.00 ms", "Attack": "3.000 ms", "Decay": "160.0 ms", "Release": "60.00 ms", "Cutoff": "2500.000 Hz", "Filter EG": 0.2 }),
      eq(["Low Cut", 150], ["High Cut", 6000]), verb(0.4, 8, 25)])));
// climb: "hup-hup", two rising keyboard plucks
[[60, 67], [62, 69]].forEach(([a, b], i) =>
  render(`vs3_climb_${i}`, hit1([note(a, 0, 0.1, 0.8), note(b, 0.16, 0.12, 0.95)], 0.3, 0.3, 0.3,
    [poly({ "Osc 2 Shape": 0.5, "Osc 2 Volume": "25", "Filter Cutoff Freq": "1.50 k", "Filter Env Amt": "30", "Filter Env Decay": "0.12", "Amp Env Decay": "0.18", "Amp Env Release": "0.10" }),
      eq(["Low Cut", 150], ["High Cut", 7000]), verb(0.4, 8, 25)])));
// grab: a short muted clavinet-style pluck with a quiet octave
[55, 57, 53].forEach((p, i) =>
  render(`vs3_grab_${i}`, hit1([note(p, 0, 0.06, 1), note(p + 12, 0.004, 0.05, 0.45)], 0.1, 0.25, 0.9,
    [poly({ "Osc 1 Shape": 0.5, "Filter Cutoff Freq": "900", "Filter Resonance": "30", "Filter Env Amt": "45", "Filter Env Decay": "0.06", "Amp Env Decay": "0.10", "Amp Env Release": "0.05" }),
      eq(["Low Cut", 120], ["High Cut", 7000]), verb(0.4, 6, 25)])));

// ---------------------------------------------------------------- impacts
[33, 31].forEach((p, i) =>
  render(`vs3_land_${i}`, hit1([note(p, 0, 0.08, 1), note(p + 12, 0.012, 0.04, 0.4)], 0.12, 0.3, 0.8,
    [one({ "Cutoff": "500.000 Hz", "Decay": "130.0 ms", "Release": "60.00 ms", "Oscillator EG": 0.35, "Filter EG": 0.4, "Noise": "-18.00 dB", "Peak": 0.1 }),
      sat(30), eq(["Low Cut", 40], ["Bell", 100, 3, 1], ["High Cut", 3500]), verb(0.4, 6, 25), lim(10)])));
[50, 52, 48].forEach((p, i) =>
  render(`vs3_hit_${i}`, hit1([note(p, 0, 0.06, 1)], 0.1, 0.25, 0.95,
    [one({ "Wave Form": "Square", "Cutoff": "1000.000 Hz", "Peak": 0.25, "Decay": "100.0 ms", "Release": "50.00 ms", "Oscillator EG": 0.45, "Filter EG": 0.5, "Noise": "-16.00 dB" }),
      sat(40, 6), eq(["Low Cut", 60], ["Bell", 150, 3, 1], ["High Cut", 6000]), verb(0.3, 5, 20), lim(24)])));
// hurt: a falling "ow" glide on a warm saw
[[52, 48], [53, 49]].forEach(([a, b], i) =>
  render(`vs3_hurt_${i}`, hit1([note(a, 0, 0.07, 1), note(b, 0.05, 0.22, 1)], 0.3, 0.3, 0.95,
    [one({ "Wave Form": "Sawtooth", "Polyphony": "Mono", "Portamento": "60.00 ms", "Attack": "2.000 ms", "Decay": "280.0 ms", "Release": "80.00 ms", "Cutoff": "900.000 Hz", "Filter EG": 0.45, "Peak": 0.3 }),
      sat(40, 6), eq(["Low Cut", 80], ["High Cut", 5000]), verb(0.3, 5, 20), lim(20)], 0.05)));

// ---------------------------------------------------------------- gunfire: a square "pop" diving in pitch, a little noise for the crack, then softer echoes
[46, 48, 45].forEach((p, i) => {
  const e = [0.17 + i * 0.02, 0.4 + i * 0.03, 0.72 + i * 0.02];
  render(`vs3_shot_${i}`, hit1([note(p, 0, 0.08, 1), note(p, e[0], 0.06, 0.42), note(p - 2, e[1], 0.07, 0.28), note(p - 4, e[2], 0.08, 0.17)], 1.0, 0.9, 0.95,
    [one({ "Wave Form": "Square", "Cutoff": "3500.000 Hz", "Peak": 0.1, "Decay": "140.0 ms", "Release": "80.00 ms", "Oscillator EG": 0.6, "Filter EG": 0.6, "Noise": "-4.00 dB", "NoiseType": "White", "Velocity Sensitivity": 1 }),
      sat(60), eq(["Low Cut", 50], ["Bell", 120, 5, 1], ["High Cut", 9000]), lim(18), verb(2.0, 14, 55)], 0.25));
});
for (let i = 0; i < 2; i++)
  render(`vs3_enemyshot_${i}`, { input: path.join(lab, `vs3_shot_${i}.wav`), tail: 0.6, mono: true, normalize: 0.85, fx: [{ type: "fade", in: 0, out: 0.3 }],
    chain: [eq(["Low Cut", 70], ["High Cut", 1600]), verb(2.8, 30, 80, 0.02)] });

// ---------------------------------------------------------------- pickup: a chorused keyboard bell arpeggio
render("vs3_pickup", hit1([79, 83, 86, 91].map((p, k) => note(p, k * 0.07, 0.3, 0.75 + k * 0.05)), 0.6, 1.0, 0.6,
  [poly({ "Osc 2 Volume": "35", "Osc 2 Coarse Tune": "19", "Filter Cutoff Freq": "6.00 k", "Filter Env Amt": "20", "Amp Env Decay": "0.90", "Amp Env Release": "0.60", "Mod FX Type": "CHORUS", "Mod FX Enable": "ON" }),
    eq(["Low Cut", 300], ["High Cut", 9000]), verb(1.6, 25, 35)], 0.25));

// ---------------------------------------------------------------- beds (loops): pad chords swell and are silent again at the loop point; held layers end where they start
const bed = (notes, length, chain) => ({ notes, length, tail: 0, mono: true, normalize: 0.8, chain });
const pad = { "Decay": "0.000 ms", "Sustain": "0.00 dB", "Release": "0.000 ms", "Filter EG": 0, "Filter Kbd Track": 0, "Filter Velocity": 0, "Velocity Sensitivity": 0 };
const chord = (pitches, t, len, v = 0.7) => pitches.map((p) => note(p, t, len, v));
const padSynth = (p) => poly({ "Osc 1 Shape": 0.25, "Osc 1 Volume": "70", "Osc 2 Shape": 0.25, "Osc 2 Volume": "60", "Osc 2 Coarse Tune": "0", "Osc 2 Fine Tune": "0.10",
  "Filter Cutoff Freq": "1.00 k", "Amp Env Attack": "1.20", "Amp Env Sustain": "100%", "Amp Env Release": "1.40", "Amp Env Velocity": "0%", "Mod FX Type": "CHORUS", "Mod FX Enable": "ON", ...p });
{ // sea, 14 s: four warm chords that swell with four soft waves
  const L = 14;
  render("vs3_sea_pad", bed([...chord([50, 54, 57, 61], 0.3, 1.8), ...chord([55, 59, 62, 66], 3.7, 1.8), ...chord([52, 55, 59, 62], 7.1, 1.8), ...chord([45, 49, 52, 55], 10.5, 1.8)], L,
    [padSynth({}), eq(["Low Cut", 100], ["High Cut", 5000])]));
  render("vs3_sea_wash", bed([note(60, 0, L + 0.5, 1)], L, [one({ ...pad, "Wave Form": "Noise", "Noise": "0.00 dB", "Peak": 0.1 }, {
    "Cutoff": [[0, "250.000 Hz"], [1.5, "650.000 Hz"], [3.2, "260.000 Hz"], [4.9, "700.000 Hz"], [6.6, "250.000 Hz"], [8.3, "620.000 Hz"], [10, "260.000 Hz"], [11.7, "680.000 Hz"], [14, "250.000 Hz"]],
    "Volume": [[0, "-16.00 dB"], [1.5, "-3.00 dB"], [3.2, "-14.00 dB"], [4.9, "-2.00 dB"], [6.6, "-15.00 dB"], [8.3, "-3.00 dB"], [10, "-14.00 dB"], [11.7, "-2.00 dB"], [14, "-16.00 dB"]] }),
    eq(["Low Cut", 50], ["High Cut", 3000])]));
  mix("vs3_bed_sea", L, [["vs3_sea_pad", 0.45], ["vs3_sea_wash", 0.6]], 0.6);
}
{ // jungle, 16 s: two soft chords, a low breeze, and birds (One gliding chirps)
  const L = 16;
  render("vs3_jungle_pad", bed([...chord([45, 52, 55, 59, 60], 0.3, 6, 0.6), ...chord([41, 48, 52, 57], 8, 6, 0.6)], L,
    [padSynth({ "Osc 1 Shape": 0, "Osc 2 Shape": 0, "Osc 2 Coarse Tune": "12", "Osc 2 Volume": "30", "Filter Cutoff Freq": "1.50 k", "Amp Env Attack": "2.00", "Amp Env Release": "1.50" }),
      eq(["Low Cut", 90], ["High Cut", 6000])]));
  render("vs3_jungle_wind", bed([note(60, 0, L + 0.5, 1)], L, [one({ ...pad, "Wave Form": "Noise", "Noise": "0.00 dB", "Peak": 0.15 }, {
    "Cutoff": [[0, "300.000 Hz"], [3, "650.000 Hz"], [6.5, "280.000 Hz"], [9.5, "700.000 Hz"], [13, "320.000 Hz"], [16, "300.000 Hz"]],
    "Volume": [[0, "-10.00 dB"], [3, "-4.00 dB"], [6.5, "-11.00 dB"], [9.5, "-3.00 dB"], [13, "-9.00 dB"], [16, "-10.00 dB"]] }), eq(["Low Cut", 90], ["High Cut", 3000])]));
  let seed = 1200;
  const r = () => { seed = (seed * 1103515245 + 12345) % 2147483648; return seed / 2147483648; };
  const lerp = (a, b, u) => a + (b - a) * u, birds = [];
  for (let t = 0.6; t < L - 3; t += lerp(0.9, 2.2, r())) {
    const kind = Math.floor(r() * 3), base = Math.round(lerp(86, 97, r()));
    if (kind === 0) { let tt = t; for (let k = 0, n = 2 + Math.floor(r() * 3); k < n; k++) { const d = lerp(0.06, 0.15, r()); birds.push(note(base + Math.round(lerp(-5, 5, r())), +tt.toFixed(4), d + 0.012, +lerp(0.55, 0.9, r()).toFixed(3))); tt += d; } }
    else if (kind === 1) { for (let k = 0, n = 6 + Math.floor(r() * 7); k < n; k++) birds.push(note(base + Math.round(lerp(-1, 1, r())), +(t + k * 0.045).toFixed(4), 0.025, +lerp(0.4, 0.75, r()).toFixed(3))); }
    else birds.push(note(base + 5, +t.toFixed(4), 0.04, 0.7), note(base - Math.round(lerp(4, 10, r())), +(t + 0.03).toFixed(4), lerp(0.2, 0.35, r()), 0.65));
  }
  render("vs3_jungle_birds", bed(birds, L, [one({ "Cutoff": "9000.000 Hz", "Peak": 0, "Attack": "5.000 ms", "Decay": "80.00 ms", "Sustain": "-12.00 dB", "Release": "40.00 ms",
    "MG Frequency": "22.000 Hz", "Oscillator MG": 0.03, "Filter EG": 0, "Filter Kbd Track": 0, "Portamento": "25.00 ms", "Polyphony": "Mono", "Velocity Sensitivity": 0.6 }),
    eq(["Low Cut", 1200], ["High Cut", 9000]), verb(2.0, 35, 70, 0.01)]));
  mix("vs3_bed_jungle", L, [["vs3_jungle_pad", 0.3], ["vs3_jungle_wind", 0.45], ["vs3_jungle_birds", 0.5]], 0.3);
}
