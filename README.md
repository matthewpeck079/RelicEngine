# Relic Engine

A small custom 3D engine in C# for Uncharted-style climbing and exploring.
raylib (through the Raylib-cs package) handles the window, input and OpenGL drawing.
The game loop, scenes, physics, camera, character controller and level loading are all code in this project.

## Run it

1. Install the **.NET 8 SDK** (or newer): https://dotnet.microsoft.com/download
2. Open a terminal in this folder and run:

   ```
   dotnet run
   ```

   The first build downloads Raylib-cs from NuGet automatically.
   You can also open `RelicEngine.csproj` in Visual Studio or Rider and press Run.

### Make an .exe

Double-click **`build-exe.bat`**. It creates `build\RelicEngine.exe`, a standalone exe that
doesn't need .NET installed to play. Keep the `Content` folder next to it, because that's where the levels are.

## Controls

| Key | Action |
|---|---|
| WASD / arrows | Move (relative to the camera) |
| Mouse | Look around · wheel to zoom |
| Shift | Run |
| Space | Jump · while hanging: climb up, or hop to the ledge above |
| A / D while hanging | Shimmy along the ledge |
| C / Ctrl | Let go of a ledge |
| Right mouse (hold) | Aim over the shoulder |
| Left mouse | Shoot (hold for the rifle) |
| R | Reload |
| 1 / 2 / Q | Pistol / Rifle / next weapon |
| E | Pick up a hidden collectible (when the prompt shows) |
| Backspace | Respawn |
| F1 / F2 | Debug info / show colliders |
| F3 | Dev menu: story testing, teleports, debugging (see below) |
| F5 | Reload the level file (edit the JSON while the game runs) |
| F6 | Next level (boat at sea / jungle / test ruins) |
| Esc | Free the mouse (click to recapture) |

Climbable edges have a **yellow rim**. Jump at one while facing it and you grab it automatically.

## Project layout

```
Core/                   the engine (knows nothing about this specific game)
  EngineApp.cs          window + main loop (fixed-step physics, interpolated rendering)
  Scene.cs              Scene and Entity base classes
  Input.cs              action-based input (bind keys to names)
  Physics.cs            AABB boxes, move-and-slide, raycasts
  ThirdPersonCamera.cs  orbit camera that pulls in when a wall is in the way
  MathUtil.cs           helpers
Game/                   the game built on the engine
  GameSettings.cs       every tunable number in one place
  GameActions.cs        every input action name and its keys
  Level.cs              JSON level format + loader
  Player.cs             run / jump / grab / shimmy / climb / hop / drop
  PlayerShooting.cs     aim, fire (hitscan), reload, switch weapons
  Weapons.cs            the weapon table: add a gun by adding an entry
  ShootingTarget.cs     shootable practice targets
  ShotEffects.cs        tracers, muzzle flash, impact sparks
  Treasure.cs           collectible
  TreasureGlint.cs      hidden collectible: a tiny golden glow on the ground
  Water.cs              animated ocean (wave shader, sun glints, whitecaps, horizon haze)
  EnemyTypes.cs         the enemy table: add a kind of enemy by adding an entry
  Enemy.cs              enemy crew: shoots from its boat, dives, swims, climbs aboard, fights hand-to-hand
  EnemyBoat.cs          enemy speedboat that brings a crew in and leaves when it's empty
  EnemyWaveDirector.cs  sends a boat every 2 minutes and shows the combat HUD
  DecorRenderer.cs      scenery: boxes, cylinders, cones, ropes, the coffin, bushes, ferns, grass, sunbeams
  NatureRenderer.cs     jungle look: mossy boulders, trees (roots, moss, canopies, vines), ruins, carvings,
                        undergrowth, leaf litter, pebbles, sunbeams with dust, waterfalls, flowing water
  WorldLighting.cs      per-level sunlight, shade and distance fog; skips drawing what's behind you or in the fog
  ModelLibrary.cs       loads the Blender models (Content/Models/*.glb); ModelSets says which model is used for what
  Surfaces.cs           photo textures (ground, rock, stone, bark) laid over boxes and models
  RpgAmbush.cs          story: the scripted RPG boat; its rocket hit cuts to the cutscene
  RescuePlane.cs        story: the pilot's seaplane flying in and landing
  LoadingScene.cs       stand-in cutscene: black "Temporary" screen with a spinning ring, then the next level
  Hud.cs                shared subtitles and "Press E" prompts
  DebugMenu.cs          F3 dev menu panel (tabs, buttons, toggles, choices); GameScene builds its tabs
  DevTools.cs           dev settings that last across levels, the story event log, IStoryDebug
  GameScene.cs          loads a level, draws the world and the HUD
Content/Levels/         level files (copied next to the .exe on build)
Content/Models/         Blender models (.glb)
Content/Textures/       photo textures from Poly Haven (CC0, free for any use), 2048x2048: <name>.jpg + <name>_normal.jpg
Art/
  build_assets.py       Blender script that builds every model and exports the .glb files
  gen_jungle.py         writes jungle_level.json (python gen_jungle.py ../Content/Levels/jungle_level.json)
  previews/             a rendered picture of each model
```

## Building on top of it

- **Change how it feels:** edit `GameSettings.cs` (jump height, speeds, grab range, camera).
- **Make a level:** copy `test_level.json` and add boxes (`position`, `size`, `color`, `climbable`) and `treasures`.
  Then set `StartLevel` in `GameSettings.cs` to the new file name. Press F5 in-game to reload after editing.
- **Add a new kind of object:** make a class that extends `Entity` and override `Update`, `FixedUpdate`, `Draw3D` or `DrawUi`.
  Then `Add(...)` it in a scene.
- **Ocean levels:** set `"waterLevel"` in a level file. Colors come from `waterDeepColor`, `waterShallowColor`,
  `skyColor` (horizon) and `skyTopColor`. Wave height, fog distance and sun direction are in `GameSettings.cs`.
  Falling in the water respawns you.
- **Scenery:** the `decor` list draws boxes, cylinders and cones with no collision (crate straps, gas tanks,
  islands). Add `"hazy": true` to fade far-off things into the horizon.
- **Thin colliders:** add `"blocksCamera": false` to railings and poles so the camera doesn't snap in behind them.
- **Enemy boats:** an ocean level's `enemyWaves` sets when the first boat comes, the time between boats,
  how long a crew has before they swim over to board, crew size, enemy type, and the `lanes` boats travel
  (from far out at sea to a stop near your boat). Enemy stats (health, damage, accuracy, speed) are in
  `EnemyTypes.cs`. Their shots can be blocked by cover. You have no health bar: the screen edges go red as you
  get hurt, and health comes back if you stay out of fire for a few seconds.
- **The boat level's story:** 6 enemy boats (`enemyWaves`, `maxBoats`), then the scripted RPG boat
  (`rpgAmbush`). The pilot's seaplane (`rescuePlane`) flies in as soon as the RPG boat stops. When the
  rocket hits, the stand-in cutscene plays and the jungle (`nextLevel`) loads. `fireDelay` sets how long
  the RPG man waits before firing (raise it to let the plane get closer first).
- **Jungle pieces:** a box with `"style": "rock"` draws as a mossy boulder, `"style": "tree"` as a tree (the box is
  the trunk; make it thin and tall), `"style": "ruin"` as old mossy stonework with block seams. Decor shapes `bush`,
  `fern`, `grass`, `lightshaft` and `waterfall` fill in the undergrowth, sunbeams and falling water.
- **3D models (Blender):** rocks, trees and plants are real models in `Content/Models`. To rebuild them after
  editing `Art/build_assets.py`, run (in a terminal, in the Art folder):
  `"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python build_assets.py`
  Boxes with `"style": "rock"` get a rock model stretched to fit, `"style": "tree"` a tree as tall as the box, and the
  `bush`, `fern` and `grass` decor use the plant models. If a model file is missing, the old shapes are drawn instead.
- **Ruins and props:** give any box `"model": "pillar"` (or `pillar_broken`, `carved_block`, `rubble`, `crate`,
  `barrel`, `gas_tank`, `boat_wheelhouse`) and that model is stretched to fill the box instead. Models are turned
  around at random for variety; `"flip": false` (or `true`) fixes which way they face.
- **The salvage boat** is Blender models too (`boat_hull`, `boat_wheelhouse`, `boat_mast`, `boat_crane`), built in
  the game's own coordinates so they sit exactly on the boat level's boxes, which are now hidden collision. For a prop with no collision use decor
  `{ "shape": "model", "model": "barrel", "position": [x, y, z], "size": [w, h, d] }` (position = bottom center).
- **Textures:** boxes and models get a photo texture by what they're made of: `"surface": "ground"`, `"rock"`,
  `"stone"`, `"bark"` or `"none"`. Without it, rocks get rock, ruins get stone and trees get bark. The texture adds
  detail on top of the box's own `color`, so colors still decide the look. Strength: `SurfaceDetailStrength` in
  GameSettings, bump depth: `SurfaceBumpStrength`. Each texture has a color picture and a bump map
  (`rock.jpg` + `rock_normal.jpg`, Poly Haven's "nor_gl"). To add one, put both in `Content/Textures` and list it in `Surfaces.cs`.
- **Lighting:** add a `"lighting"` block to a level (sun direction/color/strength, ambient color, fog start/end)
  to get sun and shade on everything plus distance haze in the sky color. Levels without it stay flat-colored.
- **More detail decor:** `glyphs` (carved relief panels on walls), `liana` (a vine sagging between two points),
  `groundcover` (leaf litter), `pebbles`, and `flow` (streaks moving along a stream's surface).
- **Streams and rivers:** give the level a `waterLevel` a little below the ground, leave a gap in the ground boxes
  with a stream-bed box underneath, and set `"waveScale"` small (e.g. 0.06) so the water lies calm.
- **The jungle level** (`jungle_level.json`) follows Uncharted's "Searching for El Dorado": clearing, waterfall and
  stream, rock slabs, the overgrown wall and terrace, and the temple chamber.
- **Ropes and set dressing:** `"shape": "rope"` with a list of `points` draws a smooth rope through them
  (`"closed": true` for a loop tied around something). `"shape": "coffin"` draws the barnacle-crusted coffin.
  A box with `"hidden": true` is collision only, for things whose look comes from decor.
- **Rebind keys:** `GameActions.RegisterDefaultBindings()`.
- **Add a gun:** add a `WeaponDefinition` entry in `Weapons.cs` (damage, fire rate, magazine, spread, recoil...)
  and put it in `Loadout`.
- **Hide a collectible:** add a point to a level's `glints` list (put it right on the floor, e.g. deck height 2.1).
  It shows as a tiny golden glow with glowing rays. Walk up to it and press E to pick it up.
- **Place targets:** add `{ "position": [x, y, z], "health": 100 }` to a level's `targets` list.
- **Make something shootable:** implement `IDamageable` and set `Owner = this` on its collider (see `ShootingTarget`).

## The level editor (RelicEditor.exe)

`build-exe.bat` makes `build\RelicEditor.exe` next to the game. It's the same engine, so what you see is
exactly what you'll play. Press Help in the editor for a one-page guide.

- **Look around:** hold the right mouse button and move the mouse; fly with WASD (Q down, E up, Shift faster).
- **Add things (like Mario Maker):** click a picture in the Add panel, then click in the world to put it
  there. Keep clicking to place more; right-click or Esc stops. Grass, bushes, big leaves, leaf litter and
  pebbles can be painted by dragging. Tabs: Build, Models (every .glb in Content/Models), Nature, Decor,
  Story (player start, event zone, enemy, treasure, ammo, targets, boats, plane) and Kits.
- **New level:** pick a world to start from (Empty, Jungle clearing, Island at sea, Ancient ruins).
- **Look** (level settings, top): the whole level's mood in one click: Jungle day, Sunny sea, Golden
  evening, Misty morning, Stormy, Night. Tweak any color under it afterwards.
- **Kits** are ready-made groups: climbing wall, stairs, rope bridge, ruin doorway, jungle corner, crate
  stack, treasure nook, checkpoint arch, level exit. After placing, each piece can be changed on its own.
- **Tools:** Select (1), Place (2), Erase (3). Shift-click or drag a box to select several. Ctrl+C / Ctrl+V,
  Ctrl+D copies in place, R turns, F flies to it, Delete removes.
- **Properties instead of special pieces:** anything can be made Solid, Climbable or Invisible (the three
  quick switches on the right), turned, recoloured, given a model or texture. Under "When the player touches
  it" anything can show a subtitle, set a checkpoint or go to another level, once or every time.
  An Event zone is just an invisible, non-solid box with one of those set.
- **Level settings** (nothing selected): sky, water, sunlight and fog, opening subtitle, enemy boat waves,
  RPG boat, rescue plane.
- **Game** (top bar): the game's name, first level and level order (saved in `Content/game.json`; without
  that file the game uses its defaults).
- **Check** (top bar): lists problems (nothing under the player start, missing models or levels, boats with
  no water...) with a Show button that flies to each one.
- **Test:** Play (F5) or Play from here (Shift+F5); in the game F4 comes back to the editor.
- **Save:** Ctrl+S saves into the game's levels and the project's Content/Levels. Old versions and a
  once-a-minute autosave go to LevelBackups/. Ctrl+Z / Ctrl+Y undo and redo.
- **Pictures without a window:** `RelicEditor.exe --shots <folder>` saves a set of editor screenshots and
  quits; `RelicEngine.exe --play jungle_level.json --shots <folder>` does the same for the game.
- **Self-test:** `RelicEditor.exe --selftest <folder>` builds a level from a blank one using the Add panel
  and property switches, plays it in a hidden window, walks into every story piece (ammo, event zone,
  checkpoint, climbable block, climbing wall, level exit). Then it builds a sea level (enemy boats, RPG
  boat, rescue plane) and plays it through to the cutscene, and checks that every level in the game
  survives being saved by the editor and still plays. Results go in `selftest_report.txt` with pictures.

## The MCP server (Tools/relic-mcp) and the sound lab (Tools/SoundLab)

`Tools/relic-mcp/server.mjs` is an MCP server (Node, no packages) that gives Claude Code tools made for this game;
`.mcp.json` registers it as `relic`. Its tools read and change the project's own files directly, and start the game
only to test something:

- **Code:** `code_search`, `code_read`, `code_outline`, `code_symbol`, `code_edit`, `code_write`, `code_map`.
- **Levels:** `level_list`, `level_read`, `level_query`, `level_edit` (old version saved to LevelBackups/ first; every `//` comment stays where it was),
  `level_map` (a top-down map as text with coordinates, and as a picture coloured by height).
- **What happens:** `events_read`, `trace_read` (scenario CSVs), `story_events` (everything a level triggers),
  `ai_read` (enemy table, states, transitions), `player_states`.
- **Tuning and tips:** `settings_list`, `settings_set` (GameSettings.cs), `tips_search`, `tips_list` (docs/).
- **Models and animation:** `model_list`, `model_inspect` (reads .glb files: meshes, triangles, bones, animations),
  `model_build` (the Art/build_*.py scripts), `model_render` (Blender pictures from any side), `blender_run` (any bpy
  script, headless), `anim_rig` (the procedural rig: motions, bones, posing code), `anim_poses`, `anim_watch` (a move such as a run or a running jump, played by the game and filmed from the side as a motion strip with a state timeline; GameSettings numbers can be changed for the run to compare).
- **The game, for testing:** `check`, `unit_tests`, `scenario` (inline or saved, with baselines), `scenarios_all`,
  `bot`, `profile`, `replay`, `shots`, `sounds_dump`, `wiring`, `probe_names`.
- **Sound lab:** `sound_game` (every game sound and where it's played), `sound_synth` (a sound from nothing: oscillators,
  noise, FM, plucks, samples, sweeps, envelopes, filters, effects; seeded), `sound_vsts`, `sound_vst_params`,
  `sound_render` (through your own VST3 plugins), `sound_analyze` (numbers + waveform/spectrogram picture),
  `sound_install` / `sound_uninstall`.

Every tool can attach up to 6 of its pictures (`attach`). `node Tools/relic-mcp/test.mjs` tests the server end to end
through JSON-RPC (`--quick` for the file tools only).

**Game sounds from files:** `Content/Sounds/<name>_0.wav, <name>_1.wav, ...` (or `<name>.wav`) replace the sound
`Game/GameAudio.cs` makes in code for that name (step, jump, land, shot, pickup, bed_jungle...), one file per variant.
`sound_install` writes them and copies the recipe that made them to `Art/sound_recipes/`.

**The VST3 host** (`Tools/SoundLab/Vst3.cs`) is our own: it loads a plugin, sets parameters by name (as the plugin
shows them, e.g. `"4.0 s"`), automates them, plays notes into instruments, loads and saves .vstpresets, and processes
offline. It never opens an audio device, so nothing is ever heard, and it runs on a private Windows desktop that is
never shown (`Tools/relic-mcp/hidden-run.ps1`), so plugin windows and dialogs never appear. **It only opens plugins
listed in `Tools/SoundLab/licensed.txt`**: put in the ones you own. Finding plugins never loads any (it reads
`moduleinfo.json` or REAPER's plugin list).

## The F3 dev menu

A panel down the left side (the game keeps running next to it). Mouse or keyboard: Up/Down, Left/Right,
Enter, Tab for the next tab, F3 or Esc to close.

- **Story:** every story system shows where it's at (boat 3 of 6, next boat in 42s, RPG boat aiming...)
  with buttons to jump its beats: send the next boat, make them board, defeat every enemy, bring in /
  fire the RPG, cut to the cutscene, bring in / land the plane. Plus a test subtitle.
  A new story system shows up here by implementing `IStoryDebug` (title, status line, buttons).
- **Teleport:** level start, wherever the camera is looking, a saved spot, and every tagged place in the
  level (press a place again to go to the next box with that tag).
- **Debug:** info overlay (F1: FPS, player state, what's under the screen center: tag, style, model, surface,
  size), colliders (F2), hide HUD, game speed (paused / slow motion / fast) and step one frame, texture
  switches, copy your position or the looked-at point as `[x, y, z]` for level files, damage / death tests.
- **Level:** restart, or load any .json in Content/Levels.
- **Log:** timestamped story events and subtitles (copyable), including everything the menu itself did.

Dev settings (colliders, game speed, saved spots...) stay on across level loads.

## How the frame works

```
Update(dt)            once per frame: read input, move the camera
FixedUpdate(1/120 s)  zero or more times: physics and gameplay, so it acts the same at any FPS
Draw(alpha)           render, blending between the last two physics steps for smooth motion
```

## Ideas for next steps

- Load real 3D models and animations (`LoadModel`, `LoadModelAnimations` in raylib) in place of the capsule
- Lighting and shadows with a shader (raylib ships a basic lighting shader example)
- Gamepad support in `Input.cs` (`IsGamepadButtonDown`)
- Wall corners (shimmy around the edge of a box), rope swings, beam balancing
- Moving platforms (colliders that update each `FixedUpdate`)
- Sounds (`LoadSound` / `PlaySound`)
