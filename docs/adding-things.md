# Adding things: where each kind of thing goes

Recipes for Claude. Find the kind of thing you're adding, touch exactly the places listed, then prove it with a
scenario (`Art/scenarios/<name>.txt` with `expect` lines, accepted with `pwsh Art\scenarios.ps1 -Only <name> -Accept`).
If what you're adding isn't here, copy its nearest neighbour: `dotnet run -- --wiring <Name>` lists every place a
kind of thing is wired in. When you add a new recipe, add it here.

Most things are one row in a table. Only placeable things and touch actions touch more than one file.

## One row in a table

| Adding | Where | Then |
|---|---|---|
| A tunable number or switch | a `public static` field in `Game/GameSettings.cs`, in its section, with a `//` comment | `--set`, scenario `set` and CODEMAP pick it up by themselves (the F3 menu doesn't: add it to `Game/DebugMenu.cs` only if asked) |
| A kind of enemy | a definition plus `All` in `Game/EnemyTypes.cs` | levels pick it by name (`"enemyType"`, guard `"type"`) |
| A gun | an entry plus `Loadout` in `Game/Weapons.cs` | no code |
| A kind of foliage | a row in `FoliageTypes.All` (`Game/Foliage.cs`) | the editor's Foliage tool lists it |
| An animation clip (the body you see) | Bake it into the full body in `Art/build_roblox_body.py`: a row in `CLIPS` (Quaternius) or `CLIMBS` (climbs), and its name on the keep-list just before the export (anything not on it is dropped without a word); rebuild `explorer` and `wade` | Play it from `Game/FullBody.cs` by its glTF name (a wrong name never plays, silently); add the name to `Tests/RobloxBodyTests.cs`; prove it with `expect player.full.clip == <name>` (the `relic-characters` skill has the details) |
| An animation clip (legacy 13-bone rig) | `Content/Animations/<idle\|walk\|run\|jump\|fall>.glb` on the explorer's skeleton: retarget a Mixamo clip with `Art/retarget_clip.py`, or key one in code like `Art/build_clips.py` | `RelicEngine.exe --clips` checks it; the rig plays it in place of the coded pose (`Game/CharacterRigClips.cs`); a new motion name goes in `ApplyClips`' switch |
| A model | export `Content/Models/<name>.glb` (MCP `model_build`); variants of a kind go in `ModelSets` (`Game/ModelLibrary.cs`) | boxes and decor use it with `"model": "<name>"`; the Models palette tab lists it |
| A field on a level, box or decor | a property on `LevelData` / `ThingData` / `BoxData` / `DecorData` (`Game/Level.cs`) | the inspector shows it by itself; give it a friendly name in `Labels` in `Editor/Inspector.cs` |
| A locked door or gate and its key (story flags) | on the level's use things: `"sets": "<flag>"` on what unlocks it (a key, a fuse box), `"needs": "<flag>"` (and optional `"lockedSay"`) on the locked one (`Game/Interactables.cs`) | no code; a locked press says its line and rattles (`sound.rattle`); flags are `StoryState.Flags`, kept through a death and saved; `Art/scenarios/locked_door.txt` |
| A held E action / a thing he carries back into place | on a use thing: `"hold": true` (Hold E, a filling bar); add `"carry": "<decor tag>"`, `"carryFrom": [x, floorY, z, yaw, tilt]` (where it lies first) and `"carryStands": [pickX, pickZ, putX, putZ]`, plus `"sets": "<flag>"` so it happens once (`Game/Interactables.Carry.cs`) | no code; he walks over, plays `pick_up`/`walk_carry` (mocap baked in `Art/build_roblox_body.py`'s `CARRY`) and it ends exactly where the decor sits in the level; written by the level's generator (`Art/port_prologue_edits.py` `pillows_on_floor`); `Art/scenarios/pillows_put_back.txt` |
| A story gate ("the line / door only after the talk") | on a level zone (non-solid box or decor): `"sets": "<flag>"` sets it when the zone fires; `"needs": "<flag>"` makes the zone wait (fires once the flag is set, `Game/StoryTriggers.cs`); a door's `"needs"` takes the same flag; an encounter's last kill sets `<group>_clear` (an exit locked until the fight is won) | no code; scenarios read `flag.<name>`; `Art/scenarios/story_flags.txt`, `Art/scenarios/encounter_gate.txt` |
| A camera framing for an area (close in a corridor, back in a fight room) | on a level zone (non-solid box): `"camera": [distance m, focus height m, resting pitch degrees]` (height and pitch optional; `Game/CameraZones.cs`) | no code; eased in on entering, out on leaving (`ThirdPersonCamera.Zone*`); walls still pull it in; scenarios read `camera.ZoneBlend` / `camera.CurrentDistance`; `Art/scenarios/camera_zone.txt` |
| A camera shot that shows a threat or the goal (no cutscene) | on a level zone: `"cameraShot": "<marker>"` (a name in the level's `markers`; `Game/CameraZones.cs`) | no code; the first walk in swings the view there for `CameraShotTime` while he keeps control, the mouse takes it back; logs `camera_shot`; `Art/scenarios/camera_shot.txt` |
| An input action | a name plus a binding in `Game/GameActions.cs` | read it only through `Input` |
| A sound | listen for an `EventLog` event in `Game/GameAudio.cs` (it only listens, never changes play); or make one in the sound lab and `sound_install` it | |
| A story line | the text goes in the level (`say`, `startSubtitle`...) with an id in its `...Id` field | MCP `lines_export` rewrites `Art/story/lines.csv`; `story_lint` checks it |
| A cutscene line, bark or control hint | `Content/story.json` (`cutscenes`, `barks`, `hints`), each line with an `id` | a zone uses a bark or hint with `"bark"` / `"hint"`, or plays a cutscene mid-chapter with `"cutscene"` (once a session; its markers must be in that level); a hint's `until` (action or player state, `|` between several) keeps it up until done, `stuckAfter`/`stuckText` show it once more to a player stuck in its zone, `then` teaches another hint once it's done (a hint that comes while another, a cutscene or the chapter card is up waits its turn); `story_lint` checks ids, speakers, timings and every name |
| A chapter | a row in `Content/story.json` `chapters` (level, start marker, end zone tag, first checkpoint, intro, outro) | its level needs the `markers` the cutscenes name, checkpoint zones with `order`, and an `endChapter` zone; `story_lint` checks them all |
| An objective line ("what now", top left) | the chapter's `objective` (its opening line) and `objectives` [{ `zone`, `text` }] in `Content/story.json` | a zone whose `tag` is listed moves it on, never back (any story zone: bark, checkpoint...); saved and kept through a death; `story_lint` checks the tags; `Art/scenarios/objective_line.txt` |
| A fight beat (quiet, a fight, the calm after) | level `guards` with a `group`, a zone with `encounter`: that group (wakes them), and an `objectives` entry { `encounter`: group, `text`, optional `sets` (flag), `bark` (after-fight lines) } in `Content/story.json`; the Prologue's is `street_fight()` in `Art/port_prologue_edits.py`; a reinforcement wave is a guard in the same group with `"wakeWhen": "<group>:<n>"` (the zone leaves it idle; it wakes once n or fewer of the rest stand, logging `encounter_wave`); a guard with `"drops": "ammo"` leaves an ammo box where it falls | the group all down moves the objective on (Game/Story.cs CheckEncounters); `story_lint` checks a guard has the group; put a checkpoint just before it; `Art/scenarios/street_fight.txt` |
| A cutscene | a list of shots in `Content/story.json` `cutscenes` (`from`/`to` markers, `time`, `fov`, `hero`, `fadeIn`/`fadeOut`, `lines`) | markers are the level's `markers` list (name, position, look); prove it with a scenario that `shot`s each shot (`Art/scenarios/story_chapter.txt`); no code for the camera: the view glides from play into the first shot (`CutsceneEntryTime`) and from the last shot back into play (`CutsceneBlendTime`), and cuts instead when the two views are over `CutsceneBlendMaxDistance` apart or a wall is between (`Art/scenarios/cutscene_entry.txt`, `cutscene_handoff.txt`) |
| A game-feel hit | a method in `Game/Juice.cs` (hit-stop, shake), called from where it happens | |
| An Options row (pause menu, saved in `Saves/prefs.json`) | a `GameSettings` field (above), then a row (label, name, step, min, max; step 0 = a switch) appended at the END of `Prefs.Rows` in `Game/Prefs.cs` (scenarios reach rows by counting presses); a setting that only changes looks also goes in `Tunables.LooksOnly` | no menu code: the page lists the rows, clamps and saves (real game runs only); prove it by driving the menu like `Art/scenarios/options_comfort.txt` (Screen shake, Damage flash, Under-fire darkening, Vignette, Film grain) |

## A pickup (something placed at one point: treasure, hidden treasure, ammo...)

1. A `List<float[]>` on `LevelData` (`Game/Level.cs`), with a comment saying what it is.
2. A value in the `Kind` enum (`Editor/EditorItems.cs`) named exactly like the row's `Id`.
3. A row in `PointKinds.All` (`Game/PointKinds.cs`): label, map word, field, palette text, inspector note, color,
   pick box, whether it counts as treasure, and how to spawn it. Treasure rows spawn before the gun exists, so
   their `PointSpawn.Shooting` is null; non-treasure rows spawn after the placed enemies and get the gun.
4. The `Entity` it spawns (copy `Game/AmmoPickup.cs`): read `Clock`/`Input`, `EventLog.Add` what happens, and
   use `Juice` for the feel.

That's all for the C# side. The palette tile, outliner, inspector, move, copy and paste, duplicate, delete, the
editor's map, the `--map` tool, the flow bot and the game's spawning all come from the table, and
`Tests/PointKindsTests.cs` checks the row is wired in. An optional nicer editor marker goes in the `switch (k.Id)` in
`Editor/EditorScene.View.cs`. Without one, it's drawn as its pick box in its color.

Outside C#, the relic MCP's JSON readers list point kinds by name. Add the new field to `Tools/relic-mcp/tools/level.mjs`
(the `level_read` points list and `level_map` markers) and, if it sits on the ground, to `Tools/relic-mcp/tools/lint.mjs`
(the buried and floating check).

## A touch action (what a box or decor does when the player touches it)

1. A property on `ThingData` (`Game/Level.cs`). The inspector shows it by itself.
2. Add it to `ThingData.HasBehavior` (same file) so the thing becomes a trigger zone.
3. `Game/StoryTriggers.cs`: a few words in `What` (debug drawing and the event log) and the action itself in `Fire`.
   `Fire` runs say, collapse, checkpoint, then go-to-level; put the new one where its order makes sense.
4. Optional: list it in `Editor/MapTool.cs` `Targets` if the map report should check it can be reached.
5. Optional, and only if asked: give it its own button in the editor's event bubble. That means `EventKind`, `EventOf`,
   `EventName`, `EventColor`, `EventSentence` in `Editor/EditorItems.cs`, the options list, `SetEvent` and the
   label text in `Editor/EditorScene.Panels.cs`. Without it, it's set from the inspector.

## A scripted event (a collapse that plays out as a timeline: a rockfall, a beam that becomes a bridge)

1. A timeline in `Game/Crumbling.Events.cs`: an `IEnumerator<float>` that does a thing, `yield return`s the seconds
   to wait, then does the next (`Beat`, `Shake`, `Dust`, `Fracture` = break off and fall, `Move` = carry it somewhere
   and keep it solid, riders included). Add its name to `StartEvent`'s switch and `EventNames`, and to `EVENTS` in
   `Tools/relic-mcp/tools/story.mjs` (story_lint checks zones against it).
2. In the level: its pieces are boxes with `"group": "<Event>.<Piece>"`; the zone that sets it off has
   `"event": "<Event>"` (and `"when": "hanging"` or `"standing"` if it waits for that).
3. A property for scenarios (`public string <Name> => BeatOf("<Event>")`) and a stall in
   `Art/gen_story_test_level.py`, then a section in `Art/scenarios/story_events.txt` that expects its last beat.

## A new kind of entity that isn't placed at one point (a boat, a plane, a scripted moment)

Copy the nearest one (`RescuePlane`, `RpgAmbush`, `EnemyWaveDirector`) using `--wiring <Name>`: its data class on
`LevelData`, its spawn in `GameScene.Load`, its `Kind`, and every `case Kind.X` in `Editor/EditorItems.cs`. Implement
`IStoryDebug` so the F3 menu can jump its beats.

## Every time

- `pwsh Art\check.ps1 -Fast` after each edit, plain `pwsh Art\check.ps1` before calling it done.
- Game code reads time and dice only from `Clock` and input only from `Input`, or replays stop matching.
- Spawn order in `GameScene.Load` is update order: a new entity goes at the end of its group, never in the middle,
  or existing baselines move.
- It's a story game: add the thing asked for, not a loop around it.
