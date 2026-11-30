// Claude plays the game: a live, turn-based session (Editor/PlaySession.cs). The game waits between turns, so
// there's no rush; each turn returns the player's state, what happened, a picture and what's around. Every
// session is recorded and replays exactly (watch it: dotnet run -- --replay <file> --show).
import { spawn } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const MARKER = "@@PLAY ";
const IDLE_MINUTES = 30;
let session = null;   // { child, folder, level, replies, waiting, stderr, idle }

const rel = (ctx, p) => path.relative(ctx.root, p).replaceAll("\\", "/");

function kill(s) {
  if (!s || s.child.exitCode !== null) return;
  try { spawn("taskkill", ["/PID", String(s.child.pid), "/T", "/F"], { windowsHide: true }); } catch { }
}

function touch() {
  clearTimeout(session?.idle);
  if (session) session.idle = setTimeout(() => { kill(session); session = null; }, IDLE_MINUTES * 60000);
}

/** The next reply line from the game, or an error if it exits or takes too long. */
function nextReply(s, timeoutSec) {
  if (s.replies.length) return Promise.resolve(s.replies.shift());
  return new Promise((resolve, reject) => {
    const t = setTimeout(() => { s.waiting = null; reject(new Error(`the game didn't answer within ${timeoutSec} s (a long wait, or it's stuck); it's still running, try play_turn again or play_end`)); }, timeoutSec * 1000);
    s.waiting = { resolve: (r) => { clearTimeout(t); resolve(r); }, reject: (e) => { clearTimeout(t); reject(e); } };
  });
}

function describe(ctx, r) {
  const p = r.player;
  const lines = [
    `turn ${r.turn} - frame ${r.frame}, ${r.time} s - ${r.level}${r.ended ? " - SESSION ENDED" : ""}`,
    p ? `player: ${p.state}${p.dead ? " (DEAD)" : ""} at ${p.position}, speed ${p.speed} m/s (vertical ${p.vertical_speed}), health ${p.health}${p.sprinting ? ", sprinting" : ""}${p.weapon ? `; gun ${p.weapon}` : ""}; facing ${p.facing}; camera heading ${p.camera_heading}°` : "player: (none)",
  ];
  if (r.log?.length) lines.push("what you did:", ...r.log.map((l) => "  " + l.trim()));
  if (r.events?.length) lines.push(`what happened (${r.events.length}${r.events_more ? ` + ${r.events_more} more` : ""}):`, ...r.events.map((e) => "  " + e.trim()));
  if (r.around?.length) lines.push("around you (nearest first; directions are from where the camera looks):", ...r.around.map((a) => "  " + a));
  if (r.first_cheat_frame != null) lines.push(`note: test-mode command at frame ${r.first_cheat_frame}; the recording replays exactly only up to there`);
  if (r.recording) lines.push(`recording: ${rel(ctx, r.recording)}  (watch: dotnet run -- --replay ${rel(ctx, r.recording)} --show)`);
  return lines.join("\n");
}

const HOW = `Commands (one per line; the game only moves while they run):
  hold forward back left right run jump drop aim fire reload interact look | release <action|all> | press jump | press weapon2 (1 pistol, 2 rifle)  (movement is camera-relative)
  wait 0.5 | waitfor grounded 3 | waituntil player.State == Hanging 3 | look 90 [down] (degrees right; negative = left) | look at x z (turn toward)
  shooting: hold aim, then look at x y z (crosshair on the point; enemies list theirs), press fire
  shot name | record name every 3 + stop (motion strip) | trace name + stop | get <probe> | expect <probe> == <value> | debugdraw on|off
  test mode only: at x y z | at spawn | at tag <name> | face x z | camera <deg> <pitch> <dist> | set Name value | level file.json`;

export default [
  {
    name: "play_start",
    description: "Start playing a level yourself, a turn at a time (the game waits between turns). Returns the first look: your state, a picture and what's around. Then play_turn with commands, and play_end when done (every session is recorded). One session at a time; it ends itself after " + IDLE_MINUTES + " idle minutes. test_mode also allows teleports and setting values (for setting up a test; the recording then replays exactly only up to the first of those).\n" + HOW,
    attachDefault: 1,
    inputSchema: { type: "object", required: ["level"], properties: { level: { type: "string" }, test_mode: { type: "boolean" }, seed: { type: "integer" } } },
    async run(a, ctx) {
      if (!/^[A-Za-z0-9_-]+\.json$/.test(a.level)) throw new Error(`"${a.level}" isn't a level file name (e.g. test_level.json)`);
      if (!fs.existsSync(path.join(ctx.root, "Content", "Levels", a.level))) throw new Error(`no level ${a.level} in Content/Levels`);
      if (session) { kill(session); session = null; }
      await ctx.buildGame();
      const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19);
      const folder = path.join(ctx.root, "Art", "shots", `play_${a.level.replace(/\.json$/, "")}_${stamp}`);
      const args = ["run", "--project", "RelicEngine.csproj", "--no-build", "--", "--play-session", a.level, "--out", folder,
        ...(a.test_mode ? ["--test-mode"] : []), ...(a.seed ? ["--seed", String(a.seed)] : [])];
      const child = spawn("dotnet", args, { cwd: ctx.root, stdio: ["pipe", "pipe", "pipe"], windowsHide: true });
      const s = { child, folder, level: a.level, replies: [], waiting: null, stderr: "" };
      let buf = "";
      child.stdout.on("data", (d) => {
        buf += d;
        let i;
        while ((i = buf.indexOf("\n")) >= 0) {
          const line = buf.slice(0, i).trim();
          buf = buf.slice(i + 1);
          if (!line.startsWith(MARKER)) continue;
          const r = JSON.parse(line.slice(MARKER.length));
          if (s.waiting) { const w = s.waiting; s.waiting = null; w.resolve(r); } else s.replies.push(r);
        }
      });
      child.stderr.on("data", (d) => { s.stderr = (s.stderr + d).slice(-4000); });
      child.on("exit", (code) => {
        if (s.waiting) { const w = s.waiting; s.waiting = null; w.reject(new Error(`the game stopped (exit ${code})\n${s.stderr.trim()}`)); }
        if (session === s) session = null;
      });
      session = s;
      touch();
      const first = await nextReply(s, 180);
      return { text: `Playing ${a.level}${a.test_mode ? " (test mode)" : ""}. Pictures and the recording go to ${rel(ctx, folder)}.\n\n${describe(ctx, first)}\n\n${HOW}`, images: [first.picture] };
    },
  },
  {
    name: "play_turn",
    description: "Your next turn in the running play session: commands (one per line, see play_start) run in order, then the game stops and you get what happened, a picture, and what's around. An empty turn just looks again. Errors (a refused or mistyped command) are reported and the rest of the turn still runs.",
    attachDefault: 1,
    inputSchema: { type: "object", properties: { commands: { type: "string" }, timeout_sec: { type: "number", description: "longest to wait for the turn (default 120)" } } },
    async run(a, ctx) {
      if (!session) throw new Error("no play session running: play_start first");
      const s = session;
      const lines = String(a.commands ?? "").split(/\r?\n/).filter((l) => l.trim() && l.trim() !== "end" && l.trim() !== "quit");
      s.child.stdin.write(lines.join("\n") + (lines.length ? "\n" : "") + "end\n");
      touch();
      const r = await nextReply(s, a.timeout_sec ?? 120);
      return { text: describe(ctx, r), images: [r.picture], isError: r.errors > 0 };
    },
  },
  {
    name: "play_end",
    description: "End the play session: saves the recording (replays exactly; watch it with dotnet run -- --replay <file> --show) and returns the last look and where everything is. notes = what you found, saved beside the recording as notes.md.",
    attachDefault: 1,
    inputSchema: { type: "object", properties: { notes: { type: "string" } } },
    async run(a, ctx) {
      if (!session) throw new Error("no play session running");
      const s = session;
      clearTimeout(s.idle);
      s.child.stdin.write("quit\n");
      s.child.stdin.end();
      let r;
      try { r = await nextReply(s, 60); } finally { setTimeout(() => kill(s), 5000); session = null; }
      if (a.notes) fs.writeFileSync(path.join(s.folder, "notes.md"), `# Play session: ${s.level}\n\n${a.notes}\n`);
      const pics = fs.readdirSync(s.folder).filter((f) => f.endsWith(".png")).length;
      return { text: `${describe(ctx, r)}\n\n${pics} pictures in ${rel(ctx, s.folder)}${a.notes ? ", notes in notes.md" : ""}`, images: [r.picture] };
    },
  },
];
