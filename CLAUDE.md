# Relic Engine — notes for Claude Code

## Always use the game-dev tip docs

Before any coding, game design or game-dev work in this project, check the three tip docs in `docs/` and apply every tip that's relevant:

- `docs/pragmatic-game-developer-tips.md` covers rendering, AI and pathfinding (such as the 300,000-rats flow field), physics, procedural generation, networking and optimisation.
- `docs/sharper-games-tips.md` covers puzzle and physics-sandbox design, UI, Steam and solo-dev workflow.
- `docs/inbound-shovel-tips.md` covers movement feel, combat, bosses, enemies, cameras, level design, tutorials, juice and audio, playtesting, trailers and Steam, and livestream feedback. It's about 770 KB, so search it rather than reading it all.

Each tip has a "**How to set it up**" section with Godot, Roblox and **C# (Relic Engine)** code. Use the **C# (Relic Engine)** version here, and adapt it to this engine's real classes.

To find tips, search the headings first, then read only the matching sections. For example:

```
grep -n "^### " docs/*.md            # every tip title
grep -n -i "camera" docs/*.md        # one topic
```

## Tools for working on the game (all command-line, no window; details in README.md and CODEMAP.md)

Run from the project folder. `dotnet run -- <flags>` runs the game's own tools (Program.cs lists them all).

- **The `relic` MCP server** (`Tools/relic-mcp`, registered in `.mcp.json`) wraps all of this plus its own tools:
  code (search/read/outline/symbol/edit; for C# symbols prefer the compiler-accurate `cs_references`, `cs_callers`,
  `cs_rename`, `cs_diagnostics`, `cs_stacktrace`...), levels (read/query/edit with backups, ASCII + PNG maps), events and traces,
  AI and player state machines, GameSettings, tips search, models (GLB inspect, Blender build/render/run), animation
  rig, the game for tests (check, scenario, bots, replay, profile), and the sound lab (synth from nothing, our own VST3
  host, analyze, install into the game), and Claude playing the game live a turn at a time (`play_start`,
  `play_turn`, `play_end`; recorded, replays exactly), feel tuning (`feel_measure`, `feel_tune`), level checks
  (`level_lint`, `level_sweep`), pacing curves (`pacing`), and learning bots that explore a level for exploits and
  stuck spots (`rl_train`, `rl_status`, `rl_report`, `rl_replay`; their tools and runs live on H:\RelicEngineAI),
  replay checks (`replay_verify`: names the first frame where a replay went differently) and the story across levels
  (`story_lint`, `lines_export`).
  Prefer its tools when they fit. Test it: `node Tools/relic-mcp/test.mjs`.
- **Sound lab plugins:** only plugins listed in `Tools/SoundLab/licensed.txt` are ever opened. Never add a name to
  that file unless the user says they own a licence for it.

- **The live window** (`build\RelicLive.exe`, or `dotnet watch run -- --live`; Game/LiveReload.cs): the user plays
  while you work. Code edits hot-reload into their running game; anything written to `Content/` (a rebaked level,
  a rebuilt model, a placed asset) reloads the level round them. Nothing extra to do: just make the change.
- **Check before saying anything is done:** `pwsh Art\check.ps1 -Fast` after every edit (build + unit tests),
  `pwsh Art\check.ps1` before calling a feature done, `pwsh Art\check.ps1 -Full` before a commit (also the self-test
  and the real exes in `build\`). Exit code 1 = something failed; fix it, don't explain it away.
- **Every feature ships with a scenario that proves it:** a script in `Art/scenarios/*.txt` with `expect` lines
  (`expect player.State == Hanging`, `waituntil ...`, `expect count.Enemy == 0`); then accept its baseline with
  `pwsh Art\scenarios.ps1 -Only <name> -Accept`. Movement is camera-relative: put the camera behind (`camera 0`)
  when "forward" should mean "where the player faces".
- **Seeing what happened:** scenarios take `shot`, `record`/`stop` (motion strips), `trace` (per-frame CSV),
  `events` (everything that happened), `debugdraw on` (rays, boxes, states, grab reasons drawn over the picture).
- **Replays:** F9 in the game saves one to `build\Recordings` or `bin\...\Recordings`; `--replay <file>` plays it back
  exactly; `--replay <file> --scenario <script> --until <frame>` jumps into it and runs a script from that moment.
- **Bots:** `--fuzz <level>` (random inputs, rules checked every frame) and `--fuzz <level> --flowbot` (follows a
  flow field to every goal, the rats technique; lists moves the map allows that it couldn't make).
  `pwsh Art\fuzz.ps1 [-FlowBot]` runs them on every level.
- **Levels:** `--map <level>` (plan with coordinates and heights, what's reachable, the editor's level check).
  `--wiring <Name>` shows everywhere a kind of thing is wired in: copy that when adding a new kind.
- **Tuning:** `--set Name=Value` on any run, `set Name Value` in a scenario, `pwsh Art\sweep.ps1` to compare values.
- **Performance:** `--profile <level>` times every part of a frame (`profile.txt`). Budget 16.7 ms (60 fps).
- **Coverage:** `pwsh Art\coverage.ps1` lists which code no check ever runs.
- **Looks:** `pwsh Art\look.ps1` (pictures of every level), `--models <folder>` (every model, sizes, triangles),
  `--diff <before> <after>` (what changed between two picture folders).
- Background runs are deterministic (fixed 1/60 s frames, seeded randomness): the same run gives the same result.
  All game input goes through `Input` and all time/randomness through `Clock`; never read raylib's keys, mouse,
  time or `Random.Shared` directly in game code, or replays stop matching.

## Rules for this project

- Relic Engine is a custom C# 3D engine, not Unity. Never use the Unity API.
- It's a story game, not a gameplay-loop game. When asked to add something, add just that thing, and don't build a gameplay loop around it.
- `CODEMAP.md` and `README.md` describe the existing code. Read them before changing systems.
- **Adding anything** (a pickup, touch action, enemy, gun, setting, model, sound...): follow its recipe in
  `docs/adding-things.md`, which lists exactly which places to touch. Pickups are one row in `Game/PointKinds.cs`.
