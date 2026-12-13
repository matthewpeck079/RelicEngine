# Scenario commands: the full list (Editor/ScenarioRunner.cs, Editor/Probe.cs)

Read from the `switch (w[0])` in `ScenarioRunner.Run`. One command a line, `#` starts a comment, the command word is
case-insensitive, seconds and meters. An `ERROR` line (unknown command, bad arguments, no player) stops the script;
a failed `expect`/`waituntil` is logged as `FAIL` and the script carries on, but the run still exits 1.

## Setting up

| Command | What it does | Notes |
|---|---|---|
| `level test_level.json` | load a level | The first `level` line is opened before the script starts (`FirstLevel`). Then 30 settle frames. Without one the run opens `GameConfig.Current.StartLevel`, (test_level.json unless a `Content/game.json` overrides it), so always name the level. |
| `launcher` | open the launcher | As the very first line the script starts in `LauncherScene` instead of a level (`StartsInLauncher`). |
| `at x y z` / `at spawn` / `at tag <name>` | teleport the player's feet, still | `tag`: on top of the first box with that tag. Waits 1 frame. Use y = floor + 0.05. |
| `face x z` | turn the player to face a direction | Doesn't move the camera. |
| `body <model>` | another full-skeleton body plays the player's moves | e.g. `body wade_full` (films a companion). |
| `camera <deg> [pitch] [dist]` | hold the camera round the player: 0 behind, 90 their left, 180 in front | The direction is fixed in the world once set, even if the player turns. Waits 20 frames to settle. Pitch is in radians (positive looks down; the camera allows -0.35 to 1.25), distance in meters. |
| `camera ... hands` / `camera ... gun` | same, but centred on the drawn fists / the held gun | Close-ups of a grip on a rung, pipe, lip, or the gun hold. |
| `camera free` | back to the normal following camera | |
| `lighting <Look>` | swap a look from `Game/LightingLooks.cs` mid-level | Waits 2 frames (shadow cache). |
| `ambience jungle\|sea\|none` | switch the ambience | |
| `set <Name> <value>` | change a GameSettings number from here on (`Game/Tunables.cs`) | Report shows `before -> after`. |
| `debug <menu title>: <action>` | run an F3 story action (`IStoryDebug`) | Starts of names are enough; the error lists what exists. |

## Input

| Command | What it does | Notes |
|---|---|---|
| `hold <action...>` | add actions to the held set | Aliases `forward back left right`; otherwise any `GameActions` constant name, any case (`run jump drop aim fire reload interact look cover grenade weapon1 weapon2 confirm`...). Adds; doesn't replace. Waits 1 frame. |
| `release <action...>` / `release all` | let go | |
| `press <action...>` | one-frame press | Waits 1 frame. |
| `look <deg> [down]` | turn the camera with fake mouse input, degrees right (and down) | Recorded like real input, so sensitivity applies. |
| `look at x z` | turn toward a point | |
| `look at x y z` | put the crosshair on a point | `hold aim` first. Logs how far off it ended. |
| `mouse dx dy frames` | raw mouse delta every frame for that many frames | Mouse acceleration applies. |
| `walkto x z [seconds]` | walk to a point as a player would: the view kept on it with the mouse, forward held (default 8 s) | Use after `camera free`. Read `walk.Reached`, `walk.Time`, `walk.StuckFrames` (under 0.5 m/s after setting off), `walk.WallFrames`, `walk.Slowest`, `walk.Mean` (example: `tight_spaces.txt`). |

Movement is camera-relative. After `camera 0`, `forward` is the way the player faces; after `camera 90`,
`forward` is toward the camera's look direction, i.e. the player's right.

## Time

| Command | What it does |
|---|---|
| `wait 0.5` | run that long |
| `waitfor <PlayerState> [max s]` | run until `player.State` is that (Grounded, Airborne, Hanging, ClimbingUp, OnPole, Swinging, Vaulting), default 5 s. **Timing out is NOT a failure**, only a log line "gave up". |
| `waituntil <probe> <op> <value> [max s]` | run until the comparison holds, default 5 s. Timing out is a `FAIL`. The 5th word is seconds, not a tolerance (`~` uses a fixed 0.05). |

## Checking

| Command | What it does |
|---|---|
| `get <probe>` | write the value into the report |
| `expect <probe> <op> <value> [tolerance]` | `== != < <= > >=` on numbers, `~` (or `~=`) "about" with tolerance (default 0.05); names, true/false and text: `==`/`!=` only, any case |

The value is a single word, so a whole vector can't be compared: use `.X` `.Y` `.Z`, `.length` or `.hlength`.

## Seeing

| Command | Writes | Notes |
|---|---|---|
| `shot name` | `name.png` | |
| `record name [every N] [full]` | starts a motion strip (default every 3rd frame), cropped round the player or whole frames | Max 72 tiles. Crop size is fixed from how tall the player is on screen when it starts. |
| `trace name` | starts `name.csv`: `time,x,y,z,vx,vy,vz,hspeed,state,on,held` every frame | Report gets a summary: state spans, peak, airtime, distance, top speed. |
| `stop` | saves the strip `name.png` and/or the trace | Then `strip.Flicker` = worst one-frame flash of that strip. A strip/trace still open at the end is saved anyway. |
| `events name` | `name.csv` (`frame,time,source,kind,detail`) of everything since the start or the last `events` | After `--replay ... --scenario`, the first one includes everything that led up to the moment. |
| `debugdraw on\|off` | rays, boxes, states and grab reasons over the pictures | Waits 1 frame so the next picture has it. |

## Probe names (Editor/Probe.cs; the `probe_names` MCP tool lists members)

Roots: `player` `game` `camera` `level` `settings` `clock` `hud` `strip` `scene`, plus `count.<ClassName>` (alive
entities of that type, e.g. `count.Enemy`, `count.TreasureGlint`) and `sound.<name>` (how many times
`GameAudio` was asked for that sound this scene; headless runs count too). Dotted paths walk fields and properties
by reflection, **private ones included, any case** (`game.treasureCollected`, `game.effects.sparks.Count`).
Vectors add `.length` and `.hlength` (across the ground). `scene.type` is the scene's class name
(`LauncherScene`, `GameScene`).
