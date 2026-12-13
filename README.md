# Relic Engine

A small custom 3D engine in C# for Uncharted-style climbing and exploring.
raylib (through the Raylib-cs package) handles the window, input and OpenGL drawing. The game ships its own
`Native/raylib.dll` (the same raylib 5.5, built for an OpenGL 4.6 context, falling back to 3.3 on older drivers) in
place of the package's 3.3-only one; rebuild it with `pwsh Native\build_raylib.ps1` (needs git and the VS C++ tools).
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
| WASD / arrows | Move (relative to the camera): a jog outdoors, a walk indoors (in the flat, under a roof), like Uncharted |
| Mouse | Look around · wheel to zoom (leave the mouse still for a moment and the camera pans gently with you as you run) |
| Shift | Sprint (indoors: a light jog) |
| Space | Jump · running at a low wall: vault over it, or up onto it if it's deep (only when you press it: running into one just stops you) · while hanging: climb up, or hop to the ledge above |
| A / D while hanging | Shimmy along the ledge |
| Space + A / D while hanging | Leap sideways to the next ledge or handhold |
| Space + S while hanging | Leap back off the wall (to a pipe, ledge or bar behind you) |
| W / S on a pipe or ladder | Climb up / slide down (Space + a direction jumps off; Space alone hops up a pipe) |
| W / S on a swing bar or rope | Build up the swing · Space lets go and flies |
| C / Ctrl | Let go (of a ledge, pipe, ladder, bar or rope) |
| C | Take or leave cover: anything waist- to head-high, or anything flagged `cover` in the level; nothing hurts you in cover |
| Ctrl | Crouch, on and off (Shift, a jump or cover stands you up) |
| Caps Lock | Careful walk, on and off |
| Right mouse (hold) | Aim over the shoulder |
| Left mouse | Shoot (hold for the rifle) |
| R | Reload |
| 1 / 2 / Tab | Pistol / Rifle / next weapon |
| Q / E | Camera over the left / right shoulder |
| F | Use things: pick up, open, read (when the prompt shows) |
| V (hold) | Look at what's worth seeing (when "Hold V to look" shows): a level thing's `lookAt` point, or a story beat's (the RPG gunner) |
| Backspace | Respawn |
| F1 / F2 | Debug info / show colliders |
| F3 | Dev menu: story testing, teleports, debugging (see below) |
| F5 | Reload the level file (edit the JSON while the game runs) |
| F6 | Next level (there is one now: the big test level) |
| Esc | Pause menu |

**How it looks:** each level opens with a fade from black and a chapter title card. A light film look (vignette,
warm grade, faint grain) sits over the picture, and cinema bars come in while a conversation plays. The HUD only
shows what matters right now: the crosshair while aiming, ammo while the gun is in use, a card when you find
treasure, key hints the first time you play. **Esc** opens the pause menu (resume, restart from checkpoint,
controls, back to the editor, quit). Sprinting, landings and grabs kick up dust. All of it can be tuned in
`GameSettings.cs` under Presentation; the HUD's look is in `Game/HudStyle.cs`.

Climbable edges have a **yellow rim**. Jump at one while facing it and you grab it automatically; a jump that's
nearly there is drawn onto the ledge (jump assist). Running jumps are long and floaty, and a hard landing at speed
rolls out instead of stumbling. All of it is tuned in `GameSettings.cs` (Movement, Traversal and Camera).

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
  PlayerTraversal.cs    leaps off ledges, pipes and ladders, swing bars and ropes
  PlayerClimbBody.cs    the climbing mocap in each climbing state (hang, shimmy, pull-up, ladder, pipe, rope, clamber)
  Crumbling.cs          crumbling ledges and collapse groups (scripted climbing moments)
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
  Ambience.cs           life around the camera: falling leaves, butterflies, birds overhead, mist wisps, pollen; gulls at sea
  LightEngine.cs        the lighting engine: sun shadow map, sky + bounce, placed lights, highlights (shared GLSL)
  PostProcess.cs        ambient occlusion, sun shafts, bloom, filmic tone mapping, FXAA
  Foliage.cs            the foliage system: kinds, the level's layer, instanced drawing, plant physics
  WorldLighting.cs      per-level sunlight, shade, distance fog and ground mist; skips drawing what's behind you or in the fog
  ModelLibrary.cs       loads the Blender models (Content/Models/*.glb); ModelSets says which model is used for what;
                        plants sway in the wind and leaves quiver (in the model shader)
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
Content/Textures/       photo textures (Megascans from Fab, see CREDITS.md), 2048x2048: <name>.jpg + <name>_normal.jpg
Art/
  build_assets.py       Blender script that builds every model and exports the .glb files
  scenarios/            scripts for `dotnet run -- --scenario Art\scenarios\<name>.txt`: put the player somewhere,
                        hold the camera, press keys, and save pictures and motion strips (frames in a grid, with
                        times) into Art/shots/<name>. Commands are listed at the top of Editor/ScenarioRunner.cs.
                        Background runs (scenarios, --shots, --selftest) are replays: fixed 1/60 s frames and seeded
                        chance (Core/Clock.cs), so the same script gives the same pictures every time.
  fuzz.ps1              `pwsh Art\fuzz.ps1` lets a bot play every level with random inputs (fast, in the background),
                        checking every frame that the player never gets inside walls, flies off, falls forever or
                        hits an error. A broken rule saves the run: `dotnet run -- --replay <file>` replays it exactly.
                        One level: `dotnet run -- --fuzz test_level.json --seed 4 --seconds 300`.
  scenarios.ps1         `pwsh Art\scenarios.ps1` runs every scenario and compares its pictures, traces and reports
                        with Art/baselines (differences drawn in red in Art/shots/<name>/diff); `-Accept` makes
                        this run the new baselines. `dotnet run -- --diff <before> <after>` compares any two folders.
  (map)                 `dotnet run -- --map test_level.json` saves Art/shots/map_test_level: a plan from above
                        with coordinates, heights, events and where the player can get to (standing on the rim of a top counts, as in the game: the body is held up while any of it is over it) (walk / jump / ledge grab
                        / can't), plus a report: the editor's level check, which exits, checkpoints and treasure
                        can be reached, unreachable areas with coordinates, and the jump distances. See Editor/MapTool.cs.
  (models)              `dotnet run -- --models Art\shots\models` saves every model lit from four sides on a 1 m
                        grid, with its size and triangle count (models.txt lists them all).
  look.ps1              `pwsh Art\look.ps1` builds the game and takes pictures of every level, a 3x close-up
                        of the player and the pose sheet into Art/shots/latest
  gen_test_level.py     writes test_level.json, the one level (python gen_test_level.py ../Content/Levels/test_level.json)
  previews/             a rendered picture of each model
```

## Building on top of it

- **Change how it feels:** edit `GameSettings.cs` (jump height, speeds, grab range, camera).
- **Make a level:** copy `test_level.json` and add boxes (`position`, `size`, `color`, `climbable`) and `treasures`.
  Then set `StartLevel` in `GameSettings.cs` to the new file name. Press F5 in-game to reload after editing.
- **Add a new kind of object:** make a class that extends `Entity` and override `Update`, `FixedUpdate`, `Draw3D` or `DrawUi`.
  Then `Add(...)` it in a scene. Recipes for each kind of thing (pickups are one row in `Game/PointKinds.cs`):
  `docs/adding-things.md`.
- **Ocean levels:** set `"waterLevel"` in a level file. Colors come from `waterDeepColor`, `waterShallowColor`,
  `skyColor` (horizon) and `skyTopColor`. Wave height, fog distance and sun direction are in `GameSettings.cs`.
  Falling in the water respawns you.
- **Scenery:** the `decor` list draws boxes, cylinders and cones with no collision (crate straps, gas tanks,
  islands). Add `"hazy": true` to fade far-off things into the horizon.
- **Thin colliders:** add `"blocksCamera": false` to railings and poles so the camera doesn't snap in behind them.
- **Physics props:** add `"dynamic": true` to a box (the editor's Physics tick box, or its "Physics crates" item) and
  it's a real rigid body (`Core/RigidBodies.cs`, `Game/PhysicsProps.cs`): it falls, tumbles, stacks and settles,
  the player shoves it by walking into it (and stands on it), bullets knock it. `"mass"` in kg (default from its
  size, `PropDensity`), `"physicsShape": "sphere"` to make it roll. Bodies are oriented boxes and spheres, solved
  with sequential impulses and friction, two substeps a frame, and go to sleep once they settle (a resting pile
  costs nothing). Deterministic like the rest: replays and scenarios repeat exactly. Tuning: `PushSpeed`,
  `PushForce`, `ShotImpulse`, `PropFriction`, `PropBounce` in `GameSettings.cs`. The test level's camp crates and barrels
  are physics props (`Art/scenarios/physics_props.txt`).
- **Enemy boats:** an ocean level's `enemyWaves` sets when the first boat comes, the time between boats,
  how long a crew has before they swim over to board, crew size, enemy type, and the `lanes` boats travel
  (from far out at sea to a stop near your boat). Enemy stats (health, damage, accuracy, speed) are in
  `EnemyTypes.cs`. Their shots can be blocked by cover. They never glint at you while you're hidden (they hold
  aim and fire soon after you show), only `EnemyMaxShooters` glint at once, and a shot goes where you were when its
  glint began, so a sidestep dodges it. With `GuardPerception` on, guards start unaware and must see you (sight
  cone, amber light filling, red when alerted) or hear a shot, blast or death nearby (a level can set
  `"guardPerception": true/false` for itself). Encounters: guards with `"group": "x"` stand idle until a zone with
  `"encounter": "x"` fires, and the last one down logs `encounter_clear` (`Content/Levels/encounter.json`). You have no health bar: the screen edges go red as you
  get hurt, and health comes back if you stay out of fire for a few seconds.
- **The story levels** (the salvage boat, the jungle, the temple) were removed on 2026-11-30; they're in git at
  commit efc9c9b if they're ever wanted back. Every system they used (enemy boat waves, the RPG ambush and sinking,
  the rescue plane, look points, story lines) still works on any level.
- **Jungle pieces:** a box with `"style": "rock"` draws as a mossy boulder, `"style": "tree"` as a tree (the box is
  the trunk; make it thin and tall), `"style": "ruin"` as old mossy stonework with block seams. Decor shapes `bush`,
  `fern`, `grass`, `lightshaft` and `waterfall` fill in the undergrowth, sunbeams and falling water.
- **3D models (Blender):** rocks, trees and plants are real models in `Content/Models`. To rebuild them after
  editing `Art/build_assets.py`, run (in a terminal, in the Art folder):
  `"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --factory-startup --python build_assets.py`
  Boxes with `"style": "rock"` get a rock model stretched to fit, `"style": "tree"` a tree as tall as the box, and the
  `bush`, `fern` and `grass` decor use the plant models. If a model file is missing, the old shapes are drawn instead.
  Set `RELIC_ONLY=tree_a,tree_b` (comma-separated model names) before running it to rebuild just those models.
- **Lighting engine** (`Game/LightEngine.cs`, `Game/PostProcess.cs`): every lit shader (level boxes and terrain,
  Blender models, instanced foliage) shares one lighting function, so everything is lit the same way:
  - *Sun shadows*: a 2048² shadow map drawn from the sun every frame over 80 m round the player, moved in whole
    texels (no crawling edges), soft (rotated Poisson-disc filtering), normal-offset (no self-shadowing acne).
    Trees, rocks, ruins, foliage, the player: everything casts and receives. Bending plants bend their shadows.
  - *Sky and bounce*: hemisphere ambient, sky light from above and warmer light bounced up off the ground
    (`bounceColor`), so undersides aren't flat black.
  - *Leaves* let sunlight through from behind; *highlights* glint on stone, rock and glossy leaves (`specular`).
  - *Placed lights*: Torch (flickering firelight with a flame), Lantern (steady glow) and Fill light (invisible, any
    color) in the Nature tab. Each has a reach, color, brightness and flicker. The 16 nearest the camera light the
    scene, fading smoothly to nothing at their reach. The jungle's temple chamber is lit by torches.
  - *Post-processing* (the game; L in the editor shows it too): ambient occlusion from the depth (corners, the ground
    under rocks, between plants), sun shafts streaming past trees when you look toward the sun, bloom, filmic ACES
    tone mapping with exposure, saturation, contrast and a cool-shadow / warm-light split tone, then FXAA.
  - The level's `lighting` block sets it per level: `shadows`, `bounceColor`, `specular`, `exposure`, `bloom`,
    `sunShafts`, `ambientOcclusion`, `saturation`, `contrast` (all in the editor's level settings).
    Quality: the Lighting numbers in `GameSettings`. Every part can be switched off in the F3 menu.
- **Foliage system** (`Game/Foliage.cs`, editor: `Editor/EditorScene.Foliage.cs`): bushes, ferns, broad leaves and
  grass are a painted layer, the way open-world games do it, not one-by-one scenery.
  - *Kinds* are a table, `FoliageTypes.All`: models to pick from, size range, spacing, wind sway, draw distance,
    how far it bends when the player pushes through. Add a kind by adding a row.
  - *In the level* it's `"foliage": { "bush": [[x, y, z, size, yaw], ...], "grass": [...] }`.
  - *Drawing* is instanced: every model is drawn once a frame for all its plants (the jungle's ~650 plants take
    about 7 draw calls), in 16 m cells skipped when out of view, dissolving away with distance instead of popping,
    swaying from the root, and parting round the player as they walk through.
  - *Physics*: every plant is a damped spring. The player and enemies bend plants aside as they walk through
    (harder the faster they go), gusts of wind sweep across the level in waves, shots rustle the bushes they fly
    through and kick the ones next to where they hit, heavy landings shake everything round you; then each plant
    wobbles back upright and goes to sleep. The bend is a shear in the plant's instance matrix, so its shadow bends
    too. Tuning: the Foliage physics numbers in `GameSettings`; `FoliageRenderer.Impulse` for your own blasts.
  - *The Foliage tool* (4): pick kinds (several = a mix), a brush size (`[` `]`), how thick (sparse / normal / thick),
    then drag. Plants land on top of whatever is there (never in water or on thin ledges) and keep their spacing.
    Erase (X, or hold Ctrl) takes them away. "Make N plants foliage" turns an old level's bush, fern and grass
    scenery into foliage. Ctrl+Z undoes a stroke. The F3 menu can switch foliage off.
- **Real art from Fab** (`Art/build_real.py`, run it like `build_assets.py`; the player: `Art/build_real_character.py`):
  every model and surface texture is a scan or model from Fab, downloaded into `Art/downloads/fab` (not in git) and
  converted keeping each model's name and size box, so levels didn't change. Listings, licences and what became what:
  `research_notes/real_assets_fab.md`; credits (the boat is CC-BY): `CREDITS.md`. The old hand-made models are in
  `Art/downloads/backup_before_fab`. Running `build_assets.py` or `build_foliage.py` for every model puts hand-made
  ones back: run `build_real.py` after them. Only `boat_crane` is still hand-made.
- **Bushes and plants:** each bush (`bush_a`, `bush_b`, `bush_c`), fern and grass model is a clump of several
  Megascans plant variants (Taro, Fern, Grass Clumps) with the see-through mask in the colour picture's alpha.
  In the model shader, see-through parts of a picture are cut out, leaves glow when the sun is behind them
  (`Leaves...` material names; `Leaves...Card` keeps hand-set card normals, from `Art/build_foliage.py`).
- **Trees:** scanned trees (`tree_a` a black walnut, `tree_b` a palm, `tree_c`/`tree_d` a leaning broadleaf); a tree
  box picks one at random. Each model's origin is the foot of its trunk.
- **Ruins and props:** give any box `"model": "pillar"` (or `pillar_broken`, `carved_block`, `rubble`, `crate`,
  `barrel`, `gas_tank`, `boat_wheelhouse`) and that model is stretched to fill the box instead. Models are turned
  around at random for variety; `"flip": false` (or `true`) fixes which way they face.
- **The salvage boat** is the Fab "Trawler" (CC-BY, Romain Ferre) at 1.1x real size, cut into `boat_hull`,
  `boat_wheelhouse` and `boat_mast` in the level's own coordinates, plus the hand-made `boat_crane` on the fore deck.
  The level's boxes (deck 1.44 m aft / 1.69 m fore, bulwarks, the wheelhouse, ladders) are hidden collision. For a prop with no collision use decor
  `{ "shape": "model", "model": "barrel", "position": [x, y, z], "size": [w, h, d] }` (position = bottom center).
- **Textures:** boxes and models get a photo texture by what they're made of: `"surface": "ground"`, `"rock"`,
  `"stone"`, `"bark"` or `"none"`. Without it, rocks get rock, ruins get stone and trees get bark. The texture adds
  detail on top of the box's own `color`, so colors still decide the look. Strength: `SurfaceDetailStrength` in
  GameSettings, bump depth: `SurfaceBumpStrength`. Each texture has a color picture and a bump map
  (`rock.jpg` + `rock_normal.jpg`, OpenGL-style normals). To add one, put both in `Content/Textures` and list it in `Surfaces.cs`.
  They're Megascans scans from Fab: Jungle Floor, Mossy Rock, Rough Stone Wall, Banyan Bark (`Art/build_real.py`).
- **Rocks** (`"style": "rock"`) are drawn sunk into what they sit on (`RockSink`, they're round underneath) and a bit
  wider than their box (`RockWiden`), so they sit solidly and the box's corners never stick out. Collision is still the box.
- **Lighting:** add a `"lighting"` block to a level (sun direction/color/strength, ambient color, fog start/end)
  to get sun and shade on everything plus distance haze in the sky color. Levels without it stay flat-colored.
- **More detail decor:** `glyphs` (carved relief panels on walls), `liana` (a vine sagging between two points),
  `groundcover` (leaf litter), `pebbles`, and `flow` (streaks moving along a stream's surface).
- **Streams and rivers:** give the level a `waterLevel` a little below the ground, leave a gap in the ground boxes
  with a stream-bed box underneath, and set `"waveScale"` small (e.g. 0.06) so the water lies calm.
- **The levels** in `Content/Levels`: `prologue.json` (the story's chapter 1, where NEW GAME starts; built by
  `Art/port_roblox_level.py` with our changes in `Art/port_prologue_edits.py`), `story_test.json` (zones and scripted
  events, `Art/gen_story_test_level.py`), `climb_moves.json` (hand-written, for the climb scenarios) and the test level.
  Each file's first comment lines name what writes it; change that script, not the JSON.
- **The test level** (`test_level.json`, written by `Art/gen_test_level.py`, the start level in `GameSettings`): every
  mechanic in one place, each piece labelled with its size. The old Test Ruins in the middle (spawn, stepped cliff, ledge wall,
  floating platforms); east, a measuring range (gaps 1-8 m, walls 0.5-2 m, climbable walls 1.5-4 m); north, a
  climbing course (ledge column, side leaps, an overhanging ledge, pipe, ladder, back leap, crumbling ledges, swing
  bar, rope, a broken stair); west, a walled combat range with three guards and cover; south, a pool, a camp of
  physics props, a foliage patch, glints, a log to vault and a tower to look at. Signposts at the edge of the
  middle point the way.
- **Atmosphere** (in a level's `lighting` block, all off when left out): `groundCalm` (0-1, tones down busy ground
  textures), `moss` (0-1, big soft moss and damp-earth patches over the ground), `mist` (0-1, low mist lying on the
  ground, drifting), `mistHeight`, `mistFloor`, `mistColor`. All of them are in the editor's level settings too.
- **Ambience:** `"ambience": "jungle"` on a level adds life around the camera: leaves spinning down out of the canopy,
  butterflies over the plants, a flock of birds crossing the sky now and then, wisps of mist and pollen in the air,
  fireflies blinking low over the floor.
  `"ambience": "sea"` is just gulls, circling high over the player's spawn (the boat) on long glides.
  `"ambienceOff": [[x0, y0, z0, x1, y1, z1]]` lists boxes (indoors) where it all stops while the camera is inside.
  Counts and timings are in `GameSettings` (Ambience section); the F3 menu can turn it off.
- **Looks (per-area lighting):** `"look": "Desert"` (or `Place`) puts a named look over a level's sky, sun, fog, grade and
  water at load (Game/LightingLooks.cs, with how each Roblox number was converted). `GameScene.SetLook` swaps one
  mid-level; in a scenario, `lighting Desert`. `ambience jungle` (or `sea`, `none`) in a scenario switches the ambience. `shaders reload` rebuilds the
  shaders made once per run, as the live window does after a code update (`shaders reload typo` breaks each one, to
  prove a GLSL mistake fails the run: Game/ShaderCheck.cs).
- **Wind:** grass, ferns and bushes sway (rooted at the ground, gusting), leaves on every tree and plant quiver, and
  vines (`liana`) swing gently, with leaves along them and strands hanging off. Strengths are in `GameSettings` (Wind).
- **Ground patches:** a flat `cylinder` with `"outline": false` (paths, wet patches, foam) is drawn with a soft, uneven
  edge, and opaque ones take the ground texture, so a row of them reads as one winding dirt path.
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

## The live window (RelicLive.exe)

`build-exe.bat` also makes `build\RelicLive.exe`: play the game while Claude works on it, and watch each change land.
It starts the game from the project under `dotnet watch` (a second window shows the build log), so:

- **Code edits** hot-reload into the running game; an edit .NET can't patch in restarts it by itself.
- **Levels, models and assets** written to `Content/` (a rebaked level, a rebuilt model, something placed) are copied
  in and the level reloads round you: you stay where you stand.
- A note in the top right corner says what changed and when.

From the project folder, `dotnet watch run -- --live` does the same (Game/LiveReload.cs).

## The level editor (RelicEditor.exe)

`build-exe.bat` makes `build\RelicEditor.exe` next to the game. It's the same engine, so what you see is
exactly what you'll play. Press Help in the editor for a one-page guide.

- **Look around:** hold the right mouse button and move the mouse; fly with WASD (Q down, E up, Shift faster).
- **Add things (like Mario Maker):** click a picture in the Add panel, then click in the world to put it
  there. Keep clicking to place more; right-click or Esc stops. Grass, bushes, big leaves, leaf litter and
  pebbles can be painted by dragging. Tabs: Build, Models (every .glb in Content/Models), Nature, Decor,
  Story (player start, event zone, enemy, treasure, ammo, targets, boats, plane, collapse), Kits and Climb.
- **New level:** pick a world to start from (Empty, Jungle clearing, Island at sea, Ancient ruins).
- **Look** (level settings, top): the whole level's mood in one click: Jungle day, Sunny sea, Golden
  evening, Misty morning, Stormy, Night. Tweak any color under it afterwards.
- **Kits** are ready-made groups: climbing wall, stairs, rope bridge, ruin doorway, jungle corner, crate
  stack, treasure nook, checkpoint arch, level exit. After placing, each piece can be changed on its own.
- **Polish:** the view glides when you zoom, turn it with the buttons or fly to something; the selected thing has
  pulsing corner brackets; placing pops and deleting puffs; pop-ups and dialogs grow in; the red tab pill slides
  and a new tab's pictures rise into place; the mouse cursor shows what a click will do; the window title shows
  the level's name with a * while there are unsaved changes. It's all in `Editor/EditorScene.Polish.cs` and the
  "polish" part of `EditorUi.cs`.
- **Find:** type in the Find box at the right of the bar (or press Ctrl+F or /) to search every tab at once
  ("rock", "ledge", "crate"...). Drag a result in like any picture; Enter picks the best match.
- **Tools:** Select (1), Place (2), Erase (3). Shift-click or drag a box to select several. Ctrl+C / Ctrl+V,
  Ctrl+D copies in place, Alt + drag drags off a copy, R turns, F flies to it, Delete removes.
- **Reach ruler:** while you place, move or pick a solid thing, a measuring stick beside it shows how high its top
  is above the ground next to it, and whether the player can walk up (green), jump up (green), jump-grab-and-climb
  (orange) or can't get up at all (red, e.g. "too high to jump: turn on Climb"). It uses the jump and climbing
  numbers in `GameSettings.cs`, so it stays right if you change them.
- **Draw (the map):** brushes Ground, Higher, Lower, Level (flattens everything to the height where the stroke
  started), Smooth (softens lumps and pits), Wall and Remove; sizes 1, 2, 3, 5 and 7 squares (the big ones are
  round; `[` and `]` change the size). Quick strokes leave no gaps. The drawn ground is only rebuilt when the map
  itself changes, so moving things around on a big drawn map stays smooth.
- **Climb tab (Uncharted-style climbing):** Ledge, Handhold, Crumbling ledge, Giving-way ledge, Drainpipe, Ladder,
  Swing bar and Rope swing. They're ordinary blocks with a look (`"style": "pipe"`, `"ladder"`, `"bar"`, `"rope"`),
  so they can be moved, sized, turned and copied like anything else. Build routes by mixing them: leap sideways
  between handholds, leap back off a wall onto a pipe, swing from a bar to a ledge.
- **Crumbling and collapses (scripted climbing moments):** click any solid block and pick, under "When the player
  climbs on it": *Crumbles after* (it holds you, creaking, then falls just after you jump off or climb past it),
  or *Gives way* (it shakes as soon as you're on it and falls a moment later, taking you with it if you're still
  hanging there). *In a collapse* puts it in a named group (e.g. "tower"): everything in the group shakes, then
  falls apart top first, when something with the **Collapse** event (Story tab, or the event on any ledge) is
  touched. Falling pieces leave the world (you drop if you're hanging on one), tumble, break up in dust and leave
  rubble. In level files: `"crumble": "after" | "hold"`, `"crumbleDelay"`, `"group"` and `"collapse"`.
  The **Crumbling climb** kit is a ready-made set piece. In the game, the F3 menu's Story tab can set off any
  collapse and put everything back to try the climb again. Timings are in `GameSettings.cs` (Crumbling).
- **Conversations:** a Message can have several lines (Add a line in its bubble, or Shift+Enter while typing).
  They play one after another; a line that starts with a name and a colon (`Sully: Look at this!`) shows who's
  talking. In the level file they're one `say` string with a line break between lines. The level's opening
  subtitle works the same way.
- **Properties instead of special pieces:** anything can be made Solid, Climbable or Invisible (the three
  quick switches on the right), turned, recoloured, given a model or texture. Under "When the player touches
  it" anything can show a subtitle, set a checkpoint or go to another level, once or every time. A touched
  thing's subtitle never cuts off one still being read: it waits until the line on screen has been up long
  enough to read (and any conversation is over).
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
- **Bringing back unsaved work:** if the editor closes (or crashes) before you save, the next time that level
  is opened the editor offers the unsaved changes back. Undo returns to the saved level; saying no keeps the
  copy in LevelBackups as `unsaved_<level>_<time>.json`.
- **Pictures without a window:** `RelicEditor.exe --shots <folder>` saves a set of editor screenshots and
  quits; `RelicEngine.exe --play test_level.json --shots <folder>` does the same for the game.
  `RELIC_SHOT_SPOTS="x,y,z,yaw,pitch;..."` takes the game pictures from those spots instead (yaw 0 = north, 90 = east).
- **Replays (bug reports):** every play session is recorded. Press **F9** in the game to save it to `Recordings/`
  (next to the .exe); a crash saves one too. `dotnet run -- --replay Recordings\<file>.relicrec` plays it back
  exactly, frame for frame, and saves the last picture, the last 3 s as a strip and a trace, and a report;
  add `--show` to watch it in a window instead. Recordings carry the level they started in, so unsaved editor
  work replays too. Same build, same machine: same result.
- **Check everything:** `pwsh Art\check.ps1 -Fast` (build + unit tests, ~15 s), `pwsh Art\check.ps1` (+ scenarios
  against baselines, a fuzz of every level, the map check, ~1 min), `pwsh Art\check.ps1 -Full` (+ the self-test,
  build-exe's release exes, and every level played in build\RelicEngine.exe, ~2 min). Exit code 1 if anything failed.
- **Tuning without rebuilding:** every number in GameSettings can be changed by name: `--set JumpVelocity=8.2` on any
  run, or `set JumpVelocity 8.2` in a scenario. `pwsh Art\sweep.ps1 -Scenario jump -Name JumpVelocity -Values 7,7.5,8`
  runs a scenario at each value and lists what happened side by side. Put the value you like into GameSettings.cs.
- **Scenarios as tests:** `expect player.State == Hanging`, `expect player.Position.Y ~ 2.3 0.1`, `expect count.Enemy == 0`,
  `waituntil ...`, `get ...` (any value by name: see Editor/Probe.cs). A failed expect fails the scenario. Example:
  Art/scenarios/movement_checks.txt.
- **Seeing inside:** `--debugdraw` (or `debugdraw on` in a scenario, or the F3 menu) draws rays, boxes, states and
  reasons over the picture: the player's body and state, ledges in reach and why one wasn't grabbed, enemies' lines of
  fire, shots, story zones. Any system can add its own with `DebugDraw.Line/Ray/Box/Text` (Core/DebugDraw.cs).
  The event log (Core/EventLog.cs) records arrivals, state changes, damage, shots, zones and story lines for every
  entity: `events name` in a scenario writes it out; replays and the fuzz bot put it in their reports.
- **Jump to a moment:** `dotnet run -- --replay <file> --scenario <script> --until <frame>` plays a recording up to
  that frame exactly, then runs the script from there (example: Art/scenarios/moment/look_around.txt).
- **Finding your way round the code:** CODEMAP.md (regenerated by check.ps1) lists every file, its types, what it
  reads and what uses it. `dotnet run -- --wiring Glints` shows every place a kind of thing is wired in, by layer,
  and which usual layers it's missing from: the checklist for adding a new kind of thing.
- **Flow-field bot:** `dotnet run -- --fuzz test_level.json --flowbot` plays a level purposefully, the way the rats
  find the player in docs/pragmatic-game-developer-tips.md: one flow field from all the targets (treasure, glints,
  ammo, then unexplored ground, then the exits) over the map tool's places to stand and the moves the player can
  make; the bot follows the arrows, jumping and grabbing ledges, and steers round enemies. Its report lists the goals
  it reached and the moves the map allows that it couldn't make. `pwsh Art\fuzz.ps1 -FlowBot` does every level.
- **Profiler:** `dotnet run -- --profile test_level.json` lets the flow-field bot play with every look on and times
  every part of a frame (Core/Profiler.cs): Art/shots/profile_<level>/profile.txt, worst parts and worst frames.
  It also reports the garbage collector (allocation per frame, pause time, gen0/1/2 collections; each worst frame
  shows its GC pause) and the `load:` parts. A level's assets load before its first frame (`GameScene.PreloadAssets`),
  with the surface textures decoded on worker threads (`Surfaces.BeginLoad`), so nothing loads in the middle of play.
  Note the profiler's own bot builds a flow field, so its allocation and frame 1 include the bot's work.
- **Coverage:** `pwsh Art\coverage.ps1` runs every check under coverage and lists the code nothing ever runs
  (Art/shots/coverage/coverage.txt). It uses dotnet-coverage, a local tool (dotnet-tools.json).
- **Tests:** `dotnet test Tests` runs the fast tests (physics, the player's moves, every level file, recordings)
  in a few seconds, with no window.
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
- **C#, compiler-accurate** (`Tools/RelicRoslyn`: the code loaded into Roslyn exactly as `RelicEngine.csproj` and
  `Tests/` build it, kept loaded and refreshed from disk before each call): `cs_definition`, `cs_references` (writes
  marked), `cs_callers` (and callees), `cs_implementations`, `cs_rename` (preview, or apply; refuses renames that would
  break the build), `cs_diagnostics` (the same errors and warnings as `dotnet build`, without building),
  `cs_stacktrace` (a crash's frames to file:line, lambdas and iterators included), `cs_unused`, `cs_symbols`. Exact
  where text search guesses: partial classes (`EditorScene.*.cs`), overloads, same names in different types.
- **Levels:** `level_list`, `level_read`, `level_query`, `level_edit` (old version saved to LevelBackups/ first; every `//` comment stays where it was),
  `level_map` (a top-down map as text with coordinates, and as a picture coloured by height).
- **What happens:** `events_read`, `trace_read` (scenario CSVs), `story_events` (everything a level triggers),
  `ai_read` (enemy table, states, transitions), `player_states`.
- **Tuning and tips:** `settings_list`, `settings_set` (GameSettings.cs), `tips_search`, `tips_list` (docs/).
- **Models and animation:** `model_list`, `model_inspect` (reads .glb files: meshes, triangles, bones, animations),
  `model_build` (the Art/build_*.py scripts), `model_render` (Blender pictures from any side), `blender_run` (any bpy
  script, headless), `anim_rig` (the procedural rig: motions, bones, posing code), `anim_poses`, `anim_watch` (a move such as a run or a running jump, played by the game and filmed from the side as a motion strip with a state timeline; GameSettings numbers can be changed for the run to compare).
- **Claude plays the game:** `play_start`, `play_turn`, `play_end`: a live session of a level, a turn at a time (the game waits between turns). Each turn returns the player's state, what happened, a picture and what's around (ledges with their heights, story zones, treasure, enemies, each with its distance and direction from the camera). Every session is recorded and replays exactly (`dotnet run -- --replay <file> --show` to watch it). Play mode allows only what a player can do; test mode also allows teleports and settings. To shoot: `hold aim`, then `look at x y z` puts the crosshair on a point (each enemy in the list gives its own), then `press fire`; the player line shows the gun and its ammo. See `Editor/PlaySession.cs`.
- **The game, for testing:** `check`, `unit_tests`, `scenario` (inline or saved, with baselines), `scenarios_all`,
  `bot`, `profile`, `replay`, `shots`, `sounds_dump`, `wiring`, `probe_names`, `film` (a scenario's
  `record <take> every N frames` takes side by side in one labelled GIF, plus optional source columns).
- **Sound lab:** `sound_game` (every game sound and where it's played), `sound_synth` (a sound from nothing: oscillators,
  noise, FM, plucks, samples, sweeps, envelopes, filters, effects; seeded), `sound_vsts`, `sound_vst_params`,
  `sound_render` (through your own VST3 plugins), `sound_analyze` (numbers + waveform/spectrogram picture),
  `sound_install` / `sound_uninstall`.

- **Feel tuning:** `feel_measure` (what a scenario with a trace measures: peak height, airtime, distance, top speed,
  any `get` value) and `feel_tune` (targets such as `{airtime: 0.75}` and setting ranges such as
  `{JumpVelocity: [6, 10]}`: a coarse sweep, then a narrowing search, several runs at once; runs are deterministic, so
  the winner repeats). It never edits GameSettings.cs: apply the winner with `settings_set`.
- **Level mistakes:** `level_lint` reads a level file and finds boxes hanging in the air (nothing they touch leads to
  the ground), zero sizes, duplicates, faces in the same place (flicker), models swallowed by boxes, treasure and glints
  buried or floating, the start inside or above something, and exit/checkpoint zones nobody can stand in. `level_sweep`
  takes the game's own pictures from spots spread over the level's floor, each looking toward the middle.
- **Pacing:** `pacing` turns a played run (the flow-field bot by default, or a play session, F9 save or bot run with
  `from`) into a picture of what each second is (dying, combat, climbing, dialogue, running, quiet), an intensity line
  and beats, plus the longest calm stretch and subtitles that go before they can be read (~15 characters a second, with
  the HUD's own timings).
- **Protocol:** long tools (check, scenarios_all, bot, profile, feel_tune, model_build, pacing) send progress
  notifications when the client asks; the project's files are readable as resources (`relic://levels/...`,
  `relic://docs/CLAUDE.md`, `relic://tips/...`, `relic://scenarios/...`, `relic://play-notes/...`); and four prompts
  set out this project's workflows: `new-feature`, `tune-move`, `playtest-level`, `new-level`.
- **Learning bots:** `rl_train`, `rl_status`, `rl_report`, `rl_replay`, `rl_stop`, `rl_runs` (see below).
- **Replays you can trust:** recordings keep the game's state twice a frame (after the update and after physics: the player, others, the event log, the camera; `Scene.StateHash`, `Core/Recorder.cs` format version 2), so every replay checks itself and `replay_report.txt` says "Replay check: EXACT" or names the FIRST frame, step and part where play went differently, and whether a changed setting, a different build, or a real determinism bug did it. `replay_verify` runs that check (`twice: true` also compares two runs; `set` tries a setting against a recorded run). Old recordings still play, unchecked.
- **The story:** `story_lint` checks the story across every level as one thing (how levels lead into each other, every line, speakers that look misspelt, overlapping story zones, cutscene text that never shows or is the engine's "Temporary" placeholder, story zones the map says players can't reach, line ids). `lines_export` writes `Art/story/lines.csv`: every line with a stable id (`sayId` / `cutsceneTextId` / `startSubtitleId` / the RPG ambush's `loadingTextId` in the level files; `assign_ids` gives them, one level at a time with `level`), speaker, text and reading time: the voice script and the source for translation.
Every tool can attach up to 6 of its pictures (`attach`). `node Tools/relic-mcp/test.mjs` tests the server end to end
through JSON-RPC (`--quick` for the file tools only).

**Learning bots** (`Tools/relic-rl`, the way EA SEED's playtesting agents work): PPO agents (stable-baselines3) with a
count-based curiosity reward, so reaching a 1 m spot pays 1/√(times it's been reached) and they push into every corner.
`dotnet run -- --gym <level.json>` (`Editor/GymSession.cs`) is the game as their environment: driven a step at a time,
with the camera still following but nothing drawn (`GameScene.DrawWorld`; about 120 steps a second per game, even in
the jungle), sensing walls, ledges above, drops ahead, the nearest ledge and whether the map tool says the spot can be
reached. Half the episodes start from somewhere a bot has already stood, mostly rarely reached places (Go-Explore
style), so they push outward instead of re-walking the start; the start is in the recording. Every episode is a
recording; episodes with a finding (standing where the map says nobody can get, stuck, an exit) are saved and replay
exactly (`rl_replay`). Training runs in the background on the AI drive (`RELIC_AI_HOME`, default `H:\RelicEngineAI`:
the Python environment with PyTorch, the runs and a copy of the game for each, so the build is never locked) and
writes `status.json`, `heatmap.png`, `findings.md` and `recordings/` there. `Tools/relic-rl/verify_replay.py` checks
a saved episode replays to the same spot.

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
