// Self-check for level_lint (tools/lint.mjs): a small level with one of each mistake, and a clean one.
//   node Tools/relic-mcp/lint.test.mjs
import { lint } from "./tools/lint.mjs";

let failed = 0;
const ok = (c, m) => { console.log(`${c ? "PASS" : "FAIL"}  ${m}`); if (!c) failed++; };
const ground = { position: [0, -0.5, 0], size: [40, 1, 40], tag: "ground" };
const clean = {
  playerSpawn: [0, 0, 0],
  boxes: [
    ground,
    { position: [5, 1, 0], size: [2, 2, 2], tag: "crate" },
    { position: [5, 2.5, 0], size: [1, 1, 1], tag: "on-crate" },                  // resting on the crate
    { position: [-5, 4, 0], size: [1, 8, 6], tag: "wall" },
    { position: [-4, 5, 0], size: [1, 0.5, 2], tag: "set-into-wall" },             // touches the wall: held up
    { position: [10, 2, 10], size: [2, 2, 2], solid: false, checkpoint: true, tag: "cp" },
  ],
  treasures: [[5, 4, 0]], glints: [[2, 0.02, 2]],
  decor: [{ shape: "model", model: "barrel", position: [8, 0, 8], size: [1, 1, 1] }],
};
ok(lint(clean).length === 0, `clean level: no findings (${JSON.stringify(lint(clean).map((f) => f.kind))})`);

const bad = structuredClone(clean);
bad.boxes.push(
  { position: [0, 6, 10], size: [2, 1, 2], tag: "floater" },                     // 5.5 m up, touching nothing
  { position: [0, 6, -10], size: [3, 0.2, 0.4], tag: "free-ledge", climbable: true },
  { position: [12, 1, 0], size: [0, 1, 1], tag: "flat" },                         // zero width
  { position: [5, 1, 0], size: [2, 2, 2], tag: "crate-copy" },                    // duplicate of the crate
  { position: [15, 1, 0], size: [2, 2, 2], tag: "a" }, { position: [16, 1, 0], size: [2, 2, 2], tag: "b" },   // same top height, overlapping
  { position: [10, 30, -10], size: [2, 2, 2], solid: false, goToLevel: "next.json", tag: "sky-exit" },
  { position: [0, 1, 0], size: [1, 2, 1], tag: "on-spawn" },
);
bad.treasures.push([5, 1, 0.2]);         // inside the crate
bad.glints.push([2, 1.5, 2]);             // 1.5 m in the air
bad.decor.push({ shape: "model", model: "barrel", position: [5, 0.2, 0], size: [0.5, 0.5, 0.5] });   // inside the crate
const found = lint(bad);
const has = (kind, sev, word) => found.some((f) => f.kind === kind && (!sev || f.severity === sev) && (!word || (f.what + f.why).includes(word)));
ok(has("floating", "problem", "floater"), "a box hanging in the air is a problem");
ok(has("floating", "check", "free-ledge"), "a free-hanging climbable ledge is only a check");
ok(!has("floating", null, "set-into-wall") && !has("floating", null, "on-crate"), "things resting on or set into something aren't floating");
ok(has("bad size", "problem", "flat"), "zero size");
ok(has("duplicate", "problem", "crate-copy"), "duplicate box");
ok(has("z-fighting", "check", "#"), "faces in the same place");
ok(has("buried", "problem", "treasure"), "treasure inside a crate");
ok(has("floating", "problem", "glint"), "glint in the air");
ok(has("hidden decor", "problem", "barrel"), "model swallowed by a box");
ok(has("spawn", "problem", "on-spawn"), "the start inside a box");
ok(has("zone", "problem", "sky-exit"), "an exit nobody can stand in");
ok(!has("zone", null, "cp"), "a checkpoint with floor under it is fine");
console.log(failed ? `${failed} failed` : "all passed");
process.exit(failed ? 1 : 0);
