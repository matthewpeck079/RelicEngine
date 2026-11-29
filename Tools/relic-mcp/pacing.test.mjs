// Self-check for pacing (tools/pacing.mjs): a made-up event log with one of each thing in it.
//   node Tools/relic-mcp/pacing.test.mjs
import { analyse } from "./tools/pacing.mjs";

let failed = 0;
const ok = (c, m) => { console.log(`${c ? "PASS" : "FAIL"}  ${m}`); if (!c) failed++; };
const ev = (t, source, kind, detail = "") => ({ t, source, kind, detail });
const events = [
  ev(0, "story", "log", "Loaded 'X' (x.json)"),
  ev(0.1, "story", "log", "Subtitle: 'Hi.'"),                                           // short single line: fine
  ev(2, "Player#1", "state", "Grounded -> Airborne at 0 0 0"),
  ev(2.6, "Player#1", "state", "Airborne -> Grounded at 0 0 6"),
  ev(3, "Player#1", "state", "Grounded -> Hanging at 0 1 7"),
  ev(5.2, "Player#1", "state", "Hanging -> ClimbingUp at 0 1 7"),
  ev(5.8, "Player#1", "state", "ClimbingUp -> Grounded at 0 3 8"),
  ev(9, "Enemy#4", "shot", "at the player"),
  ev(9.5, "Player#1", "hurt", "10"),
  ev(12, "story", "log", "Subtitle: 'A very long line that nobody could possibly read in the half second it gets on screen.'"),
  ev(12.5, "story", "log", "Subtitle: 'Next.'"),
  ev(20, "Player#1", "died", "fell"), ev(21, "Player#1", "respawned", "at 0 0 0"),
  ev(23, "Player#1", "picked up", "glint"),
  ev(33, "Player#1", "state", "Grounded -> Airborne at 0 0 0"), ev(34.6, "Player#1", "state", "Airborne -> Grounded at 0 0 9"),
  ev(40, "Player#1", "state", "Grounded -> Airborne at 0 0 9"),
];
const a = analyse(events, { subtitleTime: 5 });
ok(a.secs === 40, `40 seconds (${a.secs})`);
ok(a.timeline[3] === "climbing" && a.timeline[4] === "climbing", "seconds 3-4 are climbing");
ok(a.timeline[9] === "combat", "second 9 is combat");
ok(a.timeline[20] === "dying", "second 20 is dying");
ok(a.timeline[0] === "dialogue", "second 0 is dialogue (a subtitle is up)");
ok(a.timeline[2] === "dialogue", "second 2 is dialogue: a subtitle up outranks running");
ok(a.timeline[33] === "running", "second 33 is running (airborne)");
ok(a.timeline[30] === "quiet", "second 30 is quiet");
ok(a.subs.length === 3 && a.subs[1].shown < a.subs[1].needed && a.subs[0].shown >= a.subs[0].needed, "the long line replaced after 0.5 s is flagged, the short one isn't");
ok(a.beats.some((b) => b.kind === "treasure") && a.beats.some((b) => b.kind === "death"), "treasure and death are beats");
ok(a.quietest.from === 24 && a.quietest.to === 40, `longest calm stretch 24-40 (running counts as calm) (${a.quietest.from}-${a.quietest.to})`);
console.log(failed ? `${failed} failed` : "all passed");
process.exit(failed ? 1 : 0);
