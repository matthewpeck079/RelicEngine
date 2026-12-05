---
name: relic-testing
description: Proves a Relic Engine change works and finds out what really happened when something goes wrong. Covers scenario scripts (Art/scenarios/*.txt with expect/waituntil), baselines and picture diffs, shot/record/trace/events/debugdraw, replays (F9, --replay, jumping into a recording with --scenario --until, replay_verify), xunit tests in Tests/, the fuzz bot and flow-field bot, the learning bots (rl_*), Claude playing the game live (play_start/play_turn/play_end), coverage, and the relic MCP tools for all of these. Use it whenever a Relic change needs proving ("does it work", "add a scenario", "ship it with a test", "is it done"), whenever check.ps1 or a scenario fails or a baseline changed, and whenever a bug needs investigating ("why did the player fall / not grab / clip through", "it broke", a crash, an F9 recording, "is this reachable", "can the player get stuck", "replay doesn't match"). Reach for it before saying anything is done. Not for writing the C# itself (relic-csharp), how things look (relic-rendering), movement, climbing and camera feel (relic-player), guns and enemies (relic-combat), building or editing levels (relic-levels), bodies, rigs and animation (relic-characters), story beats and lines (relic-story), or sound (relic-audio); use those for the change and this one to prove it.
---

# Proving and debugging Relic Engine changes

Every background run of the game is a replay: fixed 1/60 s frames, seeded chance (`Core/Clock.cs`). The same
build and script give the same pixels, the same trace, the same report. That one fact drives everything here:
a difference always means something changed, a flaky test is a determinism bug, and any moment can be played
back exactly and looked at from any angle.

CLAUDE.md and README.md already say what each tool is. This skill is about which one to pick, how to use it
without fooling yourself, and the traps. The complete scenario command list is in
`references/scenario-commands.md`. For where code lives, read CODEMAP.md rather than guessing.

**Don't touch shared state you weren't asked to.** Other agents may be working in this checkout. Never accept
baselines for scenarios you didn't change, and never "fix" a CHANGED result by re-accepting it without looking.

## Which tool for which question

| Question | Reach for | Why |
|---|---|---|
| Did my edit break the build or rules? | `check` fast (`pwsh Art\check.ps1 -Fast`) | Build + unit tests in ~15 s. After every edit. |
| Does the new feature work? | a new scenario with `expect` lines | It's the proof that ships with the feature, and it runs in every later check. |
| Did anything else change? | `check` normal / `scenarios_all` | Every scenario vs its baseline, plus fuzz, flow bot, map check. Before "done". |
| Ready to commit? | `check` full | + self-test and the real release exes. |
| Is this one rule right (maths, physics, a parser)? | an xunit test in `Tests/` | No window, milliseconds, pinpoints the line. |
| Why did the player fall / not grab / stop? | scenario with `trace` + `events` + `debugdraw on` + `record` | Trace gives state and what they stood on per frame; debugdraw shows the grab reasons. |
| The user saw a bug while playing | F9 recording → `replay`, then `replay` with `scenario` + `until` | Plays their exact run, then lets you poke at that frame. |
| Is a recording still exact / is something non-deterministic? | `replay_verify` (`twice: true`) | Names the first frame, step and part that went differently. |
| Can a player get stuck, inside walls, fall forever? | `bot` (fuzz), `pwsh Art\fuzz.ps1` | Random play with rules checked every frame; a failure saves a replay. |
| Is this place reachable? | `dotnet run -- --map <level>` then `bot` with `flowbot` | The map says what moves allow it; the flow bot tries to get there for real. |
| What can players reach that they shouldn't? | `rl_train` → `rl_report` → `rl_replay` | Curiosity bots find sequence breaks and stuck spots over minutes to hours. |
| How does it feel to actually play? | `play_start` / `play_turn` / `play_end` | You play a turn at a time, see pictures, and the session is recorded. |
| Does a number need tuning? | `feel_measure`, `feel_tune`, `pwsh Art\sweep.ps1` | Measured runs per value; then `settings_set`. |
| What code does no check run? | `pwsh Art\coverage.ps1` (`-Quick` ~1 min) | `Art/shots/coverage/coverage.txt`; a 0% file is a feature with no test. |
| What changed between two picture folders? | `dotnet run -- --diff <before> <after>` | Red-marked diffs plus the first changed line of text files. |

Prefer the relic MCP tools (`scenario`, `scenarios_all`, `check`, `unit_tests`, `bot`, `replay`, `replay_verify`,
`events_read`, `trace_read`, `probe_names`, `play_*`, `rl_*`): each builds first, so a stale binary never
answers, and they attach the pictures. They build into their own folder, `bin\Mcp` (the check scripts use
`bin\Scenarios`), so the user's live window in `bin\Debug` never locks them. Don't run two things that build the same
folder at once (a scenario run while `check.ps1` builds `bin\Scenarios`), or one fails with a locked
`RelicEngine.exe`. That's a clash, not a code fault.

## Writing a scenario that proves something

1. **Start with `level test_level.json`.** Without a `level` line the run opens `GameConfig.Current.StartLevel`
   (test_level.json today, but a `Content/game.json` from the editor's Game panel can change it), so say it outright. The test level (written by `Art/gen_test_level.py`) has every mechanic laid out with sizes; find a
   spot with `level_map`, `level_query` or `dotnet run -- --map test_level.json` and put the player there with
   `at x y z` (feet; use floor height + 0.05).
2. **Then `face`, then `camera 0`.** Movement is camera-relative. `camera 0` puts the camera behind the player,
   so `hold forward` means "the way they face". The camera stays fixed in the world after that, even when the
   player turns, so set it again after a turn. `camera 70` (side-on) is better for pictures of a jump or burst,
   but then `forward` is no longer the facing direction.
3. **Settle before you act:** `waituntil player.State == Grounded 2`. A teleport lands a frame later; acting
   mid-air makes the start of every run look wrong.
4. **Assert on outcomes, with the reason in a comment.** `expect player.State == Hanging`,
   `expect player.Position.Z ~ 47.37 0.1   # against the wall's face`. Read numbers from GameSettings where you
   can (`settings.WalkSpeed`) or comment which setting they come from, so tuning later doesn't look like a bug.
5. **Use `waituntil`, not `waitfor`, when the wait is the test.** `waitfor` that times out only logs "gave up"
   and the run still passes. `waituntil` that times out is a FAIL.
6. **Compare single values.** The expected value is one word, so compare `player.Position.Y`, not
   `player.Position`. Private fields work (`game.treasureCollected`); `count.<Class>` and `sound.<name>` count
   entities and sound requests. `probe_names` lists what's readable.
7. **Leave evidence for the next person:** a `shot` before and after the moment, `record`/`trace` round it,
   `events` at the end. They become the baseline, so a later change that moves this feature shows up as a
   picture diff, not just a number.

Worked example: proving "a jogging jump at a 2.5 m climbable wall grabs its top" (this is
`Art/scenarios/jump_grab.txt`, the pattern to copy):

```
# A jogging jump at a 2.5 m climbable wall grabs its top edge (the test level's measuring range, east).
level test_level.json
debugdraw on                 # the grab check is drawn into every picture
at 63.5 0.05 52
face 0 -1
camera 0 0.25 5              # behind: "forward" (camera-relative) is toward the wall
waituntil player.State == Grounded 2
record grab_try every 2
trace grab_try
hold forward
wait 0.6
press jump
waituntil player.State == Hanging 1.5    # FAILs if the grab never happens
stop
expect player.State == Hanging
expect player.Position.Z ~ 47.37 0.1     # hanging against the wall's face (z 47)
shot grab_end
events grab_events
```

Run it with the `scenario` tool (`script` + `save_as`, or `name` once saved), read the report and look at every
picture, fix until every expect passes, then accept (below). Scripts can also start from the launcher (first line
`launcher`, see `Art/scenarios/launcher.txt`) and set off story beats with `debug <menu title>: <action>`.

## Baselines: accepting without fooling yourself

- `Art/baselines/<name>` holds **every file** the run wrote: pictures, strips, CSVs and `scenario_report.txt`.
  The report has frame numbers and positions on every line, so a timing change shows as
  `CHANGED scenario_report.txt` even when the pictures look the same. Read the first changed line it prints.
- Picture diffs ignore differences of 6/255 or less per channel (driver noise). Anything above that is real.
  The diffs are in `Art/shots/<name>/diff` (before | after | changed pixels in red).
- **`scenarios.ps1 -Only` matches a substring:** `-Only jump -Accept` also accepts `jump_grab`, and
  `-Only climb` accepts a dozen. To accept exactly one, use the `scenario` tool with `name` and `accept: true`,
  or a name nothing else contains.
- A scenario that failed (an ERROR or any FAIL) is never accepted, by either path. Fix it first.
- Accept only changes you meant, after looking at the diff pictures. A baseline moved by someone else's work is
  theirs to accept; report it instead.
- New entities spawned in the middle of `GameScene.Load` shift update order and move unrelated baselines: add
  at the end of the group (`docs/adding-things.md`).
- Scripts in subfolders (`Art/scenarios/moment/`) are not run by `scenarios.ps1`: they're for jumping into
  recordings.

## Debugging: why did that happen?

Work from evidence, not from reading code and guessing. In order:

1. **Reproduce it as a run.** A scenario, an F9 recording, or a failed bot's `fail.relicrec`. If you can't
   reproduce it in a background run, suspect something that reads raylib input, time or `Random.Shared`
   directly instead of `Input` and `Clock`; that also breaks replays.
2. **Trace it.** `trace_read` on the CSV: state per frame, velocity, `on` (what was underfoot: `tag:`, `model:`
   or style) and keys held. Filter with `from`/`to`/`state`. Find the first frame where the state, `on` or the
   velocity stops matching what you expected; that frame is where to look.
3. **Read the events.** `events_read` with `kind`/`source`/`text` filters: state changes, damage, shots, zones,
   story lines with frame numbers. Line them up with the trace by frame.
4. **Look.** `debugdraw on` before the moment, then `record name every 1` and `camera` from the side or
   `camera ... hands`. Debug drawing shows ledges in reach and why one wasn't grabbed.
5. **Change one number and compare.** `--set Name=Value` on the run, or `set` in the script, or
   `replay_verify` with `set` to see the first frame where a setting alters a recorded run.

### Replays

- F9 in the game saves to `Recordings/` next to the exe (`bin\Debug\net8.0\Recordings` from `dotnet run`,
  `build\Recordings` from the exe). A crash saves one too.
- `replay` (or `dotnet run -- --replay <file>`) writes `end.png`, the last 3 s as `last.png` + `last.csv`,
  `events.csv` and `replay_report.txt`. `--show` watches it in a window instead.
- The report's `Replay check:` line is the truth. `EXACT` = every frame matched. `WENT DIFFERENTLY at frame N`
  names the step and part, and says whether a changed setting, a different build, or a real determinism bug did
  it. Only the last fails the run. A recording from an older build is expected to drift once the code changed.
- **Jump into a moment:** `replay` with `scenario` + `until` (`--replay <file> --scenario <script> --until <frame>`)
  plays fast to that frame, then the script drives from exactly that state; the recording's own inputs stop
  there. Use `Art/scenarios/moment/look_around.txt` or `watch_closely.txt` as starting scripts. If `until` is past
  the end, the report says so and starts from the end. Find the frame in the trace or events first.
- Learning-bot recordings must be played with `rl_replay`: it uses that run's own copy of the game, so they stay
  exact after the code moves on.

### Bots

- **Fuzz** (`bot`, or `dotnet run -- --fuzz test_level.json --seed 4 --seconds 300`): random bursts of input.
  Rules: no crash, no NaN, under 80 m/s, not inside something solid for 6+ frames, not airborne 12 s, never far
  below the respawn height. A break saves `fail.relicrec` and prints the replay command; a pass saves
  `run.relicrec`. "Pushed against something and didn't move for 8 s" notes are not failures: look, but they're
  usually walls. Change the seed to explore differently; the same seed always plays the same.
- **Flow bot** (`bot` with `flowbot: true`, `--flowbot`, `pwsh Art\fuzz.ps1 -FlowBot`): walks to every goal
  over the map tool's moves. Its report lists goals reached (`yes`/`NO`) and moves the map allows that it
  couldn't make: that's a disagreement between the map tool and the real controller, worth a scenario.
  `--goals "x y z;x y z"` adds places to reach first (the top of a climb).
- `pwsh Art\fuzz.ps1` runs every level in `Content/Levels` (seeds 1-3, 90 s); `-Only`, `-Seeds`, `-Seconds`.
- **Learning bots** need the Python tools on the AI drive (`H:\RelicEngineAI`, or `RELIC_AI_HOME`). `rl_train`
  copies the current build there and trains in the background (default 30 min, 6 games); `rl_status` while it
  runs, `rl_report` for the heatmap and findings (sequence breaks, stuck spots, deaths, exits), `rl_replay` to
  watch one, `rl_stop` to end early, `rl_runs` to list. Use it for "what did we miss?", not to prove a feature.

### Playing it yourself

`play_start` (level, optional `test_mode`) → `play_turn` with scenario commands → `play_end` with `notes`.
The game waits between turns. Play mode refuses `at face camera set level debug`; test mode allows them, but the
recording is then exact only up to the first one (the reply says which frame). A mistyped command is an error
in the reply while the rest of the turn still runs. To shoot: `hold aim`, `look at x y z`, `press fire`.
One session at a time; it ends itself after 30 idle minutes. Use it to feel a change out and find surprises,
then turn what you found into a scenario.

## Unit tests (Tests/, xunit)

- Write one when the rule can be checked without drawing: physics, a player move in a tiny world, a parser,
  a level file rule, the recorder. Scenarios are for anything that needs the real level, camera or pictures.
- `TestWorld` builds a world with no window: `new TestWorld().Floor().Box(min, max, climbable: true)
  .Spawn(feet)`, then `Hold(...)`, `TestWorld.Press(...)`, `Frame()` / `Frames(n)` / `Until(state)`.
  One `Frame()` is a 1/60 s frame: input, `Update`, two physics steps, like the engine. Its camera's yaw is 0,
  so forward is -Z.
- Tests run one at a time (`DisableTestParallelization`): input, the clock and the recorder are statics. Reset
  what you touch (`Input.FakeDown.Clear()`, `Recorder.Stop()`).
- `internal` members are visible to the tests (`InternalsVisibleTo`). `Content/` is copied next to the tests, so
  level tests read the real files; `LevelTests` checks every level in `Content/Levels` automatically.
- Name tests as sentences (`Holding_forward_walks_the_way_the_camera_looks`) and put the measured value in the
  assert message. Compare against the game's own numbers (`MapTool.Peak`, `GameSettings.*`), not copies.
- Run with `unit_tests` (`filter` passes `dotnet test --filter`, e.g. `FullyQualifiedName~PlayerTests`).

## Before you say it's done

1. `check` fast after every edit; fix failures, don't explain them away.
2. The new feature has a scenario with `expect` lines that fail without your change. Comment out the change
   or flip one expect once to see it fail if you're not sure the test can fail at all.
3. `check` normal passes. Every CHANGED baseline is one you meant, looked at, and accepted by exact name.
4. Tell the user what proves it: the scenario name, what it expects, and any picture worth seeing.
