---
name: relic-levels
description: How to build, change and check Relic Engine levels without losing work or breaking tests. Covers the level JSON (Game/Level.cs, LevelLoader), which script or tool owns each file in Content/Levels, the generator scripts (Art/gen_test_level.py and others), the relic MCP level tools (level_read, level_query, level_edit, level_map, level_lint, level_sweep, level_list, pacing, wiring), the editor (palette, reach ruler, Check, map), `--map` reachability, placed things (PointKinds rows, touch actions, crumbling and scripted events, surfaces, lookAt points), and proving a change with a scenario, level_lint and the flow bot. Use it whenever you touch anything under Content/Levels or a level generator script, place or move boxes, zones, glints, treasure, ammo, guards, ledges or decor, add a new kind of placed thing or touch action, ask "can the player reach this?", lay out a climb or a tutorial space, or read a map report or lint finding. Also use it before your first level_edit call in a session. Not for C# conventions in general (relic-csharp), scenario, baseline and check.ps1 mechanics (relic-testing), lighting, looks and surface shaders (relic-rendering), movement and climbing code or feel numbers (relic-player), guards, enemy types and guns (relic-combat), character models and animation (relic-characters), chapters, cutscenes, barks, hints and lines (relic-story), or sounds (relic-audio).
---

# Relic levels

> **Early work in progress.** The levels and level tools are a first draft, nowhere near done. This skill describes
> how they work today so a change lands cleanly. It isn't a finished design to protect: rework or replace any of it
> when the task calls for it.

Levels are data. Almost every level change is a JSON or generator edit, not a code edit. The main risks are
editing a file that a script will regenerate over the top of you, moving something a scenario stands on, and
believing a reach check that only guesses. This skill is about avoiding those three.

Read first, as CLAUDE.md says: `docs/adding-things.md` (where each kind of thing goes), the field comments in
`Game/Level.cs` (the real list of JSON fields), and the README's level editor section. For file maps use
`CODEMAP.md` or `dotnet run -- --wiring <Name>` (MCP `wiring`). This skill doesn't copy any of that.

## 1. Find out who owns the file before you change it

Every level's first `//` lines say where it came from. `level_read` prints them, or just read the top of the
file. On main today, `level_list` shows four levels:

| File | Owner | Change it by |
|---|---|---|
| `test_level.json` | `Art/gen_test_level.py` | editing the script, then rerunning it |
| `story_test.json` | `Art/gen_story_test_level.py` | editing the script, then rerunning it |
| `prologue.json` | `Art/port_roblox_level.py` (our own changes go in `Art/port_prologue_edits.py`) | editing the converter or the edits file, then rerunning it |
| `climb_moves.json` | written by hand for the `climb_*` scenarios | `level_edit`, or a careful text edit |

`GameSettings.StartLevel` is `test_level.json`. `Content/story.json` chapters point at `prologue.json`. The
README still calls test_level "the only level". That's out of date, so trust `level_list`.

**The script always wins.** A rerun overwrites the whole JSON, so any `level_edit`, editor save or hand edit to a
generated file is lost the next time anyone runs its script. Rules:

- **Generated file:** change the script. You may `level_edit` the JSON to try an idea quickly, but you must then
  put the change into the script before you stop. `level_edit` warns you when the header names an `Art/*.py`
  script or says a rerun overwrites it, and names the script. Hand-made files like `climb_moves.json` get no warning.
- **Hand-made file:** use `level_edit` for adds, removes and sets. It backs the old file up to `LevelBackups/`
  first, re-reads the result to make sure it still parses, and puts `//` comments back where they were. A
  comment sitting on a line you changed or removed is dropped (it reports which ones, and the backup still has
  them). Fixing a single number with the Edit tool is fine too.
- **Never save a hand-commented or generated file from the editor.** `LevelLoader.ToJson` writes a fresh
  `// Made with the Relic level editor` header. It drops every other comment and every value that equals its
  default. Editor saves suit levels that the editor made.
- Run a generator from `Art/` the way its header shows (`python gen_test_level.py ../Content/Levels/test_level.json`).
  Any Python 3 will do. The default output path is relative to `Art/`.

Each generator has helpers: `box(x0, x1, y0, y1, z0, z1, color, tag, **extra)` takes min/max corners,
`zone(...)` makes an invisible subtitle trigger (`once=False`), `stripe(...)` paints a ground mark, `section(...)`
writes a comment above the next box, and `surface_below(...)` sets a glint on whatever is under it. Use them, and
keep the file's layout (in test_level, each mechanic sits in its compass zone, labelled with its size).

## 2. Don't move what the scenarios stand on

Scenarios hard-code coordinates and counts. For example, `Art/scenarios/treasure_pickup.txt` stands at
`25 0.05 110.6` and expects `count.TreasureGlint == 10`. One more glint in test_level fails it. Many movement
and camera scenarios run in test_level's "Middle", which the generator keeps unchanged on purpose.

- Add new test pieces on empty ground, in the right compass zone. Don't move, resize or reorder existing pieces
  unless that is the point of the change.
- Before you change a level, list the scenarios that load it: grep `^level <file>` in `Art/scenarios/*.txt`.
  Rerun them afterwards. If pictures moved because you meant them to, look at them, then re-accept the
  baseline (see relic-testing).
- Give every box a scenario might need a clear `tag`. A scenario can then use `at tag <tag>`, which stands the
  player on the first box with that tag, so it doesn't break when coordinates shift.

## 3. Format gotchas (each of these has cost time)

- **Position means different things.** A box's `position` is its centre and `size` is its full extent. A decor
  `"model"` is placed by its bottom middle, a `"waterfall"` by its top middle, and cylinders and cones by their
  base centre (`DecorData.Bounds`). Foliage rows are `[x, y, z, size, yaw]`. `tileMap.cells` rows are
  `[x, z, height, material]`.
- **Collision is axis-aligned.** `turn` (quarter turns) turns only the model inside its box. A rotated
  shape has to be built from several boxes.
- **Misspelled keys are silently ignored.** Loading matches names case-insensitively and skips anything it
  doesn't know, so `"climable": true` does nothing and an editor save then deletes it. Check every key
  against `Game/Level.cs`. `level_read` lists each box's extra keys, which makes typos easy to spot.
- **An unknown `surface` falls back to the style's default** (rock→rock, ruin→stone, tree→bark, otherwise
  none), with no warning. The valid names are ground, rock, stone, bark and none (`Game/Surfaces.cs`).
- **`once` defaults to true.** A sign that should repeat needs `"once": false`, as the generator's `zone()` does.
- **Trigger zones** are `"hidden": true, "solid": false` boxes with a behaviour. Only what is in
  `ThingData.HasBehavior` turns a thing into a zone: say, checkpoint, goToLevel, collapse, bark, hint,
  endChapter, kill, event. Touching counts within `GameSettings.TriggerPadding` (0.15 m). Exit and checkpoint
  zones need floor inside them at body height, or nobody can set them off (`level_lint` kind `zone`).
- **`lookAt` is not a behaviour.** `LookPoints` reads it only from **boxes** (decor with `lookAt` does
  nothing). The player has to stand inside that box. Put it on the same hidden zone as a `say` line, as the
  tower lookout does.
- **Climbable walls grow lips.** `LedgeLips` adds hand-hold lips to climbable things, and a tall climbable wall
  gets one every 1.5 m. For a grab height that is exact, build a plain wall with a thin climbable cap. This is
  the test level's `climb-<h>` / `climb-<h>-cap` pattern.
- **Glints sit on the surface.** `level_lint` allows them 0.25 m of gap and treasure 3 m. Set glint heights
  with `surface_below` rather than guessing.
- **Scripted events need three lists to agree.** An `"event"` name has to be in `Crumbling.EventNames`, in the
  `StartEvent` switch, and in `EVENTS` in `Tools/relic-mcp/tools/story.mjs`. An unknown name doesn't fail. It
  only logs `No scripted event "<name>"`. Event pieces are boxes with `"group": "<Event>.<Piece>"`. Plain
  collapses use `crumble` (`"after"` or `"hold"`), `crumbleDelay`, `group`, and a zone with `collapse`.
- **`level_edit` indexes shift.** After an add or remove, run `level_query` again before the next edit. Within
  one call, sets and adds run first and removes run highest index first.
- **The game reads the copy next to the exe.** `Content/**` is copied on build (PreserveNewest), and the live
  window copies changes in by itself. The MCP `level_*` tools read `Content/Levels` directly. If the game shows
  your old level, the copy wasn't updated yet.

## 4. Seeing a level

- `level_read <file>`: header, spawn, counts, bounds, tags, every box with behaviour or extras, guards, lights.
  Start here.
- `level_query`: find things by `tag` (substring), `style`, `model`, `where: {climbable: true}`, `text`, `region`
  `[x1,z1,x2,z2]`, or `near` plus `radius`. It returns `boxes[i]` paths ready for `level_edit`.
- `level_map`: a text height grid plus `Art/shots/mcp_map_<level>.png`. Use `region` on big levels (prologue is
  1.2 MB). Its `E` marker covers only say, checkpoint, goToLevel, collapse and cutsceneText. Zones with `event`,
  `bark`, `hint`, `kill` or `endChapter` don't show, so find those with `level_query where`.
- **The two maps face different ways.** In `level_map`, x runs left→right and z grows downward. In
  `--map`'s `map.png`, north (+Z) is up and **+X is to the left**, as in the editor. Check the axis labels before
  reading a direction off either one.
- `level_sweep`: the game's own pictures from spread-out floor spots. It builds the game first.
- `story_events`: everything a level's zones set off.

## 5. Can the player get there?

There are three tools, from rough to solid:

1. **Editor reach ruler** (`EditorScene.ReachFor`). While you place something, it shows walk up / jump up /
   jump-grab-climb / too high, using GameSettings (`StepHeight`, `JumpReach`, `LedgeGrabMaxHeight`). Anything
   above jump height has to be `climbable`.
2. **`dotnet run -- --map <level.json>`** (`Editor/MapTool.cs`). It writes `Art/shots/map_<level>/map.png` and
   `map_report.txt`: the editor's Check, yes/NO for each exit, checkpoint, story zone, collapse or event zone and
   point pickup, the biggest unreachable areas, and the jump table. It is **optimistic**: it assumes a run-up
   and checks nothing in the way of a jump. Red is surely unreachable, while green, yellow and orange mean
   "probably". Poles, swings, ropes and crumbling floors aren't counted. It looks only at boxes, so decor
   zones aren't listed.
3. **Flow bot** (MCP `bot` with `flowbot: true`, or `--fuzz <level> --flowbot`). It really plays to every goal
   and lists the moves the map allows that it couldn't make. Those are your real reach bugs.

What proves a doubtful spot is a scenario that walks or climbs there and `expect`s it.

`pwsh Art\check.ps1` fails a level's map check only on a `PROBLEM` line, `REACH:` (nothing to stand on at the
start), `NO   exit` or `NO   checkpoint`. **Unreachable treasure and story zones don't fail it.** Read the report
yourself. `Tests/LevelTests.cs` also requires, for every level, floor under the start, a start that isn't inside
anything, every `model` and `goToLevel` file present, and a save that loads back the same.

## 6. Adding a new kind of thing

Follow `docs/adding-things.md` exactly. These notes cover what trips people up there:

- **Something placed at one point** (a pickup): a `List<float[]>` on `LevelData`, a `Kind` value named like the
  row's `Id` (`Editor/EditorItems.cs`), a row in `PointKinds.All`, and its Entity. **Row order is spawn
  order**, and spawn order is update order, so add the row at the end or baselines move. The MCP tools **don't
  read the table**: `level.mjs` (level_read and level_map) and `lint.mjs` hard-code `glints`, `treasures`,
  `ammoPickups`. Add the new field to both, or the tools won't see it. `Tests/PointKindsTests.cs` checks the C#
  wiring.
- **A field on a box, decor or level:** a property in `Game/Level.cs` with a comment. The inspector shows it by
  itself. Give it a friendly name in `Labels` (`Editor/Inspector.cs`). If it's a behaviour, add it to
  `HasBehavior` too.
- **A touch action:** the `ThingData` property, `HasBehavior`, `What` and `Fire` in `Game/StoryTriggers.cs`
  (`Fire`'s order matters), and optionally `MapTool.Targets` so the map report checks it can be reached. If the
  map should mark it, add it to `isEvent` in `level.mjs` too.
- **A scripted event:** the three lists in section 3, a stall in `Art/gen_story_test_level.py`, and a section
  in `Art/scenarios/story_events.txt`.
- **Anything else:** run `--wiring <NearestNeighbour>` and copy every layer it lists.
- It's a story game. Add the one thing you were asked for, not a loop around it (CLAUDE.md).

## 7. Proving a level change

In this order:

1. `level_lint <file>`. Fix every PROBLEM. Read each "check" and decide whether it's meant: climbable ledges may
   hang free, and the ground often lines up and flickers on purpose.
2. Reachability: `--map`, then the flow bot (section 5).
3. A scenario in `Art/scenarios/<name>.txt` that stands where the change is (`at tag ...` or coordinates), does
   the move, and `expect`s the result (`player.State`, `count.<Entity>`, a zone's effect through `events`).
   Plus `shot`s you've actually looked at. Accept its baseline (relic-testing has the mechanics).
4. Rerun every scenario that loads the level (section 2), then `pwsh Art\check.ps1`. Check.ps1 fuzzes and
   flow-bots every level and runs the map check on each.
5. For pacing in a story space, `pacing <level>`. The bot doesn't read like a person, so use a play session
   (`play_start`/`play_turn`/`play_end`) or an F9 recording passed as `from` for real pacing. The MCP prompt
   `playtest-level` walks through the whole playtest.

## 8. Design tips worth applying here

CLAUDE.md requires the tip docs. For level work, grep these headings (or use MCP `tips_search`) and use the
**C# (Relic Engine)** set-up, adapted to real classes. Teaching lives in the level itself: `say` zones, story.json
hints and `lookAt`. Don't build a tutorial system.

- `docs/inbound-shovel-tips.md`: "Teach without a tutorial: let the level do the talking", "Tutorials that teach
  in context (and only once)", "Keep players oriented: landmarks, breadcrumbs and paths that point the right
  way", "Choosing structure: level select vs Metroidvania, the lock-and-key flowchart, set pieces and secrets",
  "Level hazards with a warning beat: plague pits, crumbling platforms, grasping roots, laser lanterns",
  "Climbing games, risk paths and difficulty you opt into in the world", "Level design rules: build your own
  guidelines (the Mega Man method)", "Level and puzzle notes from the second pass", "Puzzles: build a
  contradiction, give the information, and give tools many uses", "THE SNAIL SWARM THEORY! Placing decoration".
- `docs/sharper-games-tips.md`: "Using Animations to Help New Players: legal-move ripple", "Nobody In My Game
  Uses This: the fun option vs the intended option".

In practice: give every crumbling or giving-way hold a warning beat (creak, dust) before it goes. Mark grab
points with one look throughout a level. Put a landmark in view at every fork. Lay out measuring pieces at the
real numbers from the map report's jump table, not at numbers from memory.
