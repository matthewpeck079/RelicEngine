---
name: relic-story
description: Adds and changes the story layer of Relic Engine, the custom C# engine (not Unity). Covers story beats, trigger zones (say, bark, hint, checkpoint, endChapter, goToLevel, event), subtitles and dialogue lines, chapters and cutscenes in Content/story.json, the story save and Continue, NPCs like WadeNpc, scripted moments (Crumbling events, RescuePlane, RpgAmbush, the LoadingScene and LauncherScene flow) and Hud text. It also covers checking the story across levels with story_lint, exporting lines for voice with lines_export, reading beats with story_events and the pacing tool, and proving all of it with a scenario. Use when the user asks to add or change a line of dialogue, a subtitle, a bark, a control hint, a cutscene, a chapter, a checkpoint, a story trigger or zone, an NPC beat, a scripted set piece, the save, New game or Continue, a voice script or lines.csv, or asks whether the story still hangs together. Load it before touching Game/Story.cs, Game/StoryTriggers.cs, Game/Hud.cs or Content/story.json, even for a one-line text change, because line ids, save keys and generated levels have traps the docs don't mention. Not for general C# conventions (relic-csharp), scenario and baseline mechanics (relic-testing), how the HUD is drawn (relic-rendering), player movement and states (relic-player), guns and enemies (relic-combat), level geometry and generators (relic-levels), NPC bodies, rigs and mocap (relic-characters), or barks' sounds and music (relic-audio).
---

# Relic story layer

> **Early work in progress.** The story layer and its content are a first draft, nowhere near done. This skill
> describes how it works today so a change lands cleanly. It isn't a finished design to protect: rework or replace any
> of it when the task calls for it.

This is a story game. When asked for a story thing, add exactly that one thing: a line, a beat, a checkpoint, a
cutscene. Don't build objectives, counters, rewards or a loop around it. `docs/adding-things.md` already has the
one-row recipes (story line, cutscene line/bark/hint, chapter, cutscene, touch action, scripted event, scripted
entity). Follow it. This skill holds what that doc doesn't say: which mechanism to pick, what breaks saves and ids,
and how to prove it.

Find the code with `dotnet run -- --wiring <Name>` (or the `wiring` MCP tool) and CODEMAP.md. Don't hand-copy file
maps from here.

## What is current (main, today)

Main tracks four levels in `Content/Levels`:

- **`prologue.json` is the story's level.** `Content/story.json` (cast, chapters, cutscenes, barks, hints) holds one
  chapter, and that chapter's level is `prologue.json`. The launcher's NEW GAME starts it through
  `StoryDirector.StartChapter(1, ...)`, and `story_lint` treats the first chapter as the start.
  - It's written by `Art/port_roblox_level.py` (converted from the Roblox world), and `Art/port_prologue_edits.py`
    changes it on top: it adds, moves and removes zones and markers.
  - **Change its story zones in those scripts, never in the JSON**, because a rerun overwrites the file.
  - It's being reworked right now, and even its start marker has changed. Read story.json, the level and
    `story_events prologue.json` fresh every time, and never quote its markers, coordinates or plot from memory.
  - When the edits script drops zones, story.json barks or hints can end up unused; `story_lint` lists them.
- **`story_test.json`** is written by `Art/gen_story_test_level.py`. It holds the prologue's markers and zones and
  the scripted events' pieces, by the Roblox names. It's the quick test bed for zones and Crumbling events
  (`Art/scenarios/story_events.txt`).
- **`test_level.json`** is the mechanics test bed, written by `Art/gen_test_level.py`. `GameSettings.StartLevel`
  and the F6 `Levels` order point at it, and the launcher falls back to it when story.json has no chapter 1. Its
  `say` zones are measuring-range signs, not story.
- **`climb_moves.json`** is hand-written, for the climb scenarios. It has no story.
- The boat, jungle and temple story levels are gone (restore point: commit `efc9c9b`). Don't recreate them unless
  asked. `RescuePlane`, `RpgAmbush` and `EnemyWaveDirector` still compile, but `GameScene` only spawns them on a
  level with water and their data. No current level has `rescuePlane`, `rpgAmbush` or `enemyWaves`.

## Pick the mechanism (decision guide)

| You want | Use | Not |
|---|---|---|
| A one-off line when the player walks somewhere | zone `"say"` on a box/decor (several rows = a conversation; `"Name: words"` names the speaker) | a new C# entity |
| A line when a level opens | level `startSubtitle` | a zone at the spawn |
| Banter between named cast while the player keeps control | zone `"bark": "<id>"` + `barks` in story.json | a long `say` |
| A control hint (key cap + text) | zone `"hint": "<id>"` + `hints` in story.json | `say` with key names |
| A camera-driven scene with controls off | a `cutscenes` entry in story.json, played as a chapter's `intro`/`outro` | a scripted entity |
| A respawn + autosave point | zone `"checkpoint": true` with `"order"` | anything custom |
| Moving to the next **chapter** | zone `"endChapter": true` whose `tag` matches the chapter's `end` | `goToLevel` |
| Jumping to another level (no chapter logic) | zone `"goToLevel"` (+ `"cutsceneText"` for the black LoadingScene card) | |
| A set piece that plays out over time (rockfall, beam, slipping hold) | a timeline in `Game/Crumbling.Events.cs` + zone `"event"` | an Update loop in a new class |
| Something that moves through the world on its own (plane, boat, NPC walking a route) | a new entity copied from `RescuePlane`/`RpgAmbush`/`WadeNpc`, implementing `IStoryDebug` | |
| A beat keyed to a zone that other code reacts to | `triggers.Fired += t => { if (t.Tag == ...) ... }` in `GameScene.Load` (see the enemy waves wiring) | polling the player's position |

Why `endChapter` and not `goToLevel` between chapters: `goToLevel` builds a plain `GameScene`. It never goes through
`StoryDirector.StartChapter`, so there's no intro cutscene, no chapter card, and `StoryState.Playing` doesn't
match, so **nothing autosaves** in the next level.

## Lines and subtitles

- All on-screen story text goes through `Hud`. Each subtitle is logged by `StoryLog.Add` as event
  `story`/`log`/`Subtitle: "..."`. The `pacing` tool and the F3 Log tab read exactly that. Text drawn any other way
  is invisible to them.
- Pick the right `Hud` call:
  - `Hud.Say` replaces whatever is up. It's for notices; with `seconds` given, story lines don't wait for it.
  - `Hud.SayWhenFree` queues until the current line has been readable. Zones use it.
  - `Hud.SayIfFree` drops the line if anything is showing or waiting. It's for "right now only" shouts.
  - `Hud.SayLines` is a conversation, one row per line.
- Speaker split (`Hud.Split`): the text before the first colon is the speaker only if it's 24 characters or fewer,
  has no digits and is at most 3 words. "Note 2: ..." is therefore narration. story.json lines instead use `who`
  (a cast key), and `Story.Say` turns that into the cast's `name`.
- Cutscene `lines` must be in order of `at`. `StoryDirector.UpdateCutscene` walks them in sequence, so a line listed
  out of order waits for the one before it. Keep `at` below the shot's `time`.
- A level conversation over about 6 lines, or a line over 110 characters, gets flagged by `story_lint`. Split it,
  because players read about 15 characters a second.
- Tips worth applying (`tips_search` MCP, or grep `docs/inbound-shovel-tips.md` headings):
  - "Teach without a tutorial" and "Tutorials that teach in context (and only once)": that's what `hint` zones do.
    Show a hint once, right where it's first needed, and never call a level "Tutorial".
  - "Checkpoints, restarts and runbacks": put a checkpoint before each hard stretch, and avoid long runbacks.
  - "Auto mode, skip-seen-text mode and a history log": the lesson is to key lines by id, never by text. That's why
    the ids below exist.
  - "Narrative, horror and presentation notes": stagger reveals, and name characters so players can tell them apart.

## Line ids, voice and lines.csv

- Every line needs a stable id. Level lines use `sayId`/`startSubtitleId`/`cutsceneTextId`, and story.json lines use
  `id`. Voice files and translations are keyed by them. An id never changes when the text changes.
- `lines_export` always rewrites `Art/story/lines.csv`. With `assign_ids` it also writes ids into the level files
  and story.json, with backups in `LevelBackups/`. Run it only when asked, or when a new line must get an id, because
  it edits shared files.
- **Trap: the story levels are generated.** `prologue.json`, `story_test.json` and `test_level.json` are written by
  Python scripts, and none of those scripts writes `sayId` today. Ids that `assign_ids` puts into their JSON are wiped
  the next time the script runs. The tool warns and names the script for these files (for `prologue.json` that's
  `port_roblox_level.py`, with our changes in `port_prologue_edits.py`). Put a level line's text and its id in the script, then rerun
  it (see relic-levels). story.json and the hand-written `climb_moves.json` keep their ids.
- Copying a trigger copies its id. Two triggers with one id is a `story_lint` PROBLEM, so give the copy a new id.

## Keeping saves compatible

The save is `StorySave` (`Saves/story_save.json` next to the exe). Rules, each from the code:

1. **A new field must also be copied in `StoryState.Clean`.** `Clean` builds a fresh `StorySave` field by field, so a
   field you add but don't copy there is silently dropped on every read.
2. Never rename or retype a field. Unknown JSON fields are ignored, so a rename just loses the data.
   `Version` is written but never checked, and no migration code exists. If you need one, write it in `Clean`.
3. **Chapter numbers and checkpoint `order` values are save keys.** `Save.Chapter` must exist in story.json or
   `Clean` resets it to 1. `Save.Checkpoint` is an `order`. Continue finds the zone with that order, and if none
   exists it silently starts at the chapter's `start` marker. `Done` is keyed by the chapter number as a string. So
   add new checkpoints with fresh order numbers (gaps are fine), and never renumber the existing ones.
4. There are two checkpoint ideas. `StoryState.SetCheckpoint` is the in-memory respawn position for a level file,
   set by any checkpoint zone. `Save.Checkpoint` is the furthest `order`. It only moves forward, and only while
   `StoryState.Playing == Chapter.Number`, which is set only by `StoryDirector.StartChapter` (New game / Continue).
   Editor test-play and `level X` scenarios never write the save. That's deliberate.
5. A save that exists but can't be read sets `canWrite = false` for the session, so a broken file is never
   overwritten. Keep that behaviour.
6. Background runs (scenarios, replays, bots) save to memory through the same code. Only `Tests/StorySaveTests.cs`
   touches a real file (`StoryState.UseFile = true` plus a temp `SavePath`, restored in `finally`). If you change how
   the save is written or read, extend that test.
7. Barks and hints play once per process (`spokenBarks`/`shownHints` are static and not saved). Continue or
   "Quit and Continue" won't replay them. A scenario can't hear the same bark twice.

## NPCs and scripted entities

- `WadeNpc` is hard-wired to one level: it spawns only if the level has a `Pro_WadeTruck` marker, and walks
  between fixed `Pro_*` markers on `Stage` changes. For a new NPC, copy the pattern: a static `For(level, ...)` that
  returns null when its markers are missing, spawned from `StoryDirector.Begin`, logging `EventLog.Add("<Name>", ...)`
  on every change, with a `Stage` property for scenarios. Bodies and animation follow the mocap recipe. That's
  relic-characters.
- A new scripted entity spawns in `GameScene.Load` **at the end of its group**. Spawn order is update order, and
  inserting in the middle moves every baseline. Implement `IStoryDebug` (`Game/DevTools.cs`) so F3's Story tab and
  scenario `debug <Title>: <action>` can jump its beats.
- New Crumbling event: add its name in three places (the `StartEvent` switch, `Crumbling.EventNames`, and `EVENTS`
  in `Tools/relic-mcp/tools/story.mjs`), add a `BeatOf` property, and add a stall in `Art/gen_story_test_level.py`.
- Read time and randomness only through `Clock`, and input only through `Input`. Log every beat with `EventLog.Add`
  so `events_read`, `pacing` and replays can see it.

## Event log sources (for expects and events_read)

| Source / kind | From |
|---|---|
| `story` / `log` | `StoryLog.Add`: subtitles (`Subtitle: "..."`), checkpoints, level changes, missing markers/barks |
| `Story` / `chapter begins`, `line`, `cutscene`, `cutscene ended`, `cutscene skipped`, `bark`, `hint`, `autosaved`, `chapter finished` | `StoryDirector` |
| `zone` / `triggered` | `StoryTriggers.Fire` (its `What` text) |
| `Event` / `started` | `Crumbling.StartEvent` |
| `Wade` / `walks to`, `back at the truck` | `WadeNpc` |

`events_read` with `source: "story"` matches both `story` and `Story` (case-insensitive substring).

## Checking across levels

- `story_events` (level): everything one level triggers, in file order. Read it before editing a level's story.
- `story_lint` checks the level flow, every line, ids, and story.json against its levels (markers, checkpoint
  orders, end tag, cutscene timing, bark/hint ids, unknown events). Use `skip_map: true` for a quick pass.
  Without it, the tool **builds the game and runs `--map`** on every level in the story. That's slow and touches the
  shared `bin`, so avoid it while other agents are building. A "PROBLEM" line fails the tool; "check" lines are
  advice. Fix the problems, and don't explain them away.
- `pacing` (level or `from`): what a run is made of second by second, plus subtitles that vanish before they can be
  read. The flow bot doesn't read like a person. For real pacing, use `from` with an F9 recording or a play session.

## Proving it (every story change ships with a scenario)

Copy `Art/scenarios/story_chapter.txt` (full chapter flow) or `Art/scenarios/story_events.txt` (events and zones),
then accept the baseline with `pwsh Art\scenarios.ps1 -Only <name> -Accept`.

- **Start right.** A save, Continue, chapter card or intro needs `launcher` as the first line, then `press confirm`
  and `waituntil scene.type == GameScene 3`. Only that path sets `StoryState.Playing`. Zones, barks, hints and
  events can start with `level story_test.json` (or the chapter's level) and `at x y z`.
- Probe roots: `game.`, `hud.`, `scene.`, `level.`. List names with the `probe_names` MCP tool.
  - Story: `game.TestStory.Cutscene`, `.Shot`, `.Card` (spaces read as `_`), `.Hint`, `.Autosaving`,
    `.SaveChapter`, `.SaveCheckpoint`, `.SaveUnlocked`, `.WadeStage`.
  - Events: `game.TestCrumbling.<Beat>`.
  - Lines: `hud.Subtitle`, `hud.Subtitle.Length > 0`.
- Drive beats with `debug Story: Quit and Continue` / `debug Story: Finish the chapter`. Skip a cutscene with two
  `press confirm`.
- End with `events <name>` so the beat order is on disk, then read it with `events_read`.
- Then `pwsh Art\check.ps1 -Fast` after each edit, and plain `pwsh Art\check.ps1` before saying it's done. If the
  save code changed, `unit_tests` must pass `StorySaveTests`.
- Run `story_lint` (with `skip_map` at least) after any line, id, chapter or zone change.
