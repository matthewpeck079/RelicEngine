---
name: relic-characters
description: How characters, skeletons, mocap clips and character/gun models work in Relic Engine's own code and Blender pipeline, and how to change them cleanly. All of it is early work in progress. It covers Game/FullBody.cs (the live full-skeleton body), the legacy 13-bone CharacterRig / SkinnedBody / AnimationClips path, ragdoll hand-off, the climbing clips, GunModels, ModelLibrary, Art/build_roblox_body.py and the other Art build scripts, GLB inspection, and the relic MCP tools anim_catalog, anim_strip, anim_lint, anim_watch, anim_poses, anim_rig, model_inspect, model_list, model_render, model_build and blender_run. Use it whenever the task touches the player's, Wade's or the crew's body or animation in this repo. Typical triggers are "add a clip/move", "the feet slide", "the hands look wrong on the gun", "rebuild the explorer", "new character/NPC body", "why does he play the wrong clip", a GIF or close-up check against the source, or editing anything in Game/FullBody.cs, PlayerClimbBody.cs, CharacterRig*.cs, SkinnedBody.cs, AnimationClips.cs, Ragdoll.cs, GunModels.cs, ModelLibrary.cs or Art/build_*body*.py. Load it before you start, even if the change looks small, because several tools here look only at the old body and will mislead you. Not for these - C# style and build rules (relic-csharp), scenarios, baselines and check scripts (relic-testing), shaders, lighting and the look (relic-rendering), movement states, camera and controls (relic-player), damage, enemy AI and weapons stats (relic-combat), level layout (relic-levels), story and cutscenes (relic-story) and sound (relic-audio). For animation fundamentals use the global game-animation skill. For general modelling, rigging, export or mesh QA in Blender use blender-character-rigging, blender-export-pipelines, game-asset-modeling or blender-asset-qa.
---

# Relic characters: bodies, clips and models in this repo

> **Early work in progress.** The bodies, clips and models are a first draft, nowhere near done. This skill describes
> how they work today so a change lands cleanly. It isn't a finished design to protect: rework or replace any of it
> when the task calls for it. The animation recipe is the user's direction for how to make motion, not a sign the
> motion is finished.

**First, the recipe.** The user's approved animation recipe is in `~/.claude/CLAUDE.md` (the "Character
animation" section), with its full history in the memory file `animation-recipe.md`. Fundamentals are in the global
`game-animation` skill, and the recipe overrides it. Don't restate either of them, and never work around them. This skill
only says where each step of the recipe lives in this repo, and which traps are waiting there.

Read `CODEMAP.md` for the file map, and read each file's header comment before you edit it. Those headers are the
real documentation. Some of them are stale (see the last section).

## The one thing to get right: there are two bodies

| | **Live body (what you see)** | **Legacy 13-bone rig (still running)** |
|---|---|---|
| Code | `Game/FullBody.cs` (`FullBody.For(name)`) | `Game/CharacterRig.cs` + `CharacterRigClips.cs`, `Game/SkinnedBody.cs`, `Game/AnimationClips.cs` |
| Skeleton | Quaternius' 53 Rigify bones (`DEF-hips`, `DEF-spine.001`..`.003`, fingers, toes) plus gun bones | 13 `RigBone`s (`hips`, `spine`, `upperarm_R`...) |
| Clips | baked inside the model: `Content/Models/explorer_full.glb`, `wade_full.glb`, `crew_full.glb` | separate files in `Content/Animations/*.glb` (plus `CMU/`, `Demo/`) |
| Switch | `GameSettings.FullSkeleton` (on) | always posed. It is what you see only if the full model is missing |
| Built by | `Art/build_roblox_body.py` (explorer, Wade, guns), `Art/build_crew_full.py` (crew) | `Art/retarget_clip.py`, `Art/build_clips.py`, `Art/mocap_clips.py` |

The rig keeps running underneath the full body. `Player.Draw3D` animates it every frame. The full body follows the rig
(`FullBody.DrawPosed`) whenever code or physics owns the pose: bars, the vault, death, and an enemy's ragdoll, flinch
or getting up. So a change to `CharacterRig` can still show on screen through `DrawPosed`. A clip change, though,
almost always means the full body.

Who draws what:
- **Player:** `Player.BodyModel = "explorer_full"`. On the ground and in the air it uses `FullBody.Draw`. Climbing goes
  through `Player.DrawClimb` (`Game/PlayerClimbBody.cs`), which calls `FullBody.DrawAt`. Everything else is `DrawPosed`.
- **Wade:** `Game/WadeNpc.cs` uses `FullBody.DrawClip` with `PlayerGait` on `wade_full`, falling back to `explorer_full`.
- **Crew:** `Enemy.Draw3D` uses `FullBody.DrawClip` with `CrewGait` on `crew_full`. Physics poses go through `DrawPosed`.

## Tools: which body each one sees

Several tools only show the legacy body. Using them to judge the full body is the most common way to waste a session.

| Tool | Sees | Use it for |
|---|---|---|
| `--clips` (`AnimationClips.Report`) | `Content/Animations` only | legacy clips. It **never** lists `explorer_full`'s clips |
| `--poses` / MCP `anim_poses` (`PoseSheetScene`) | the rig on `SkinnedBody("explorer")` | the rig's coded poses only. It is **not** the full body |
| MCP `anim_rig` | `CharacterRig.cs` source | the rig's motions and bone names |
| `--models` (`ModelViewerScene`) | `explorer` plus `ModelLibrary.Available()`, which skips every `*_full` | props. Character bodies don't show here |
| MCP `model_list` / `model_inspect` | any `.glb` | a full body's clip names, durations, bones (`gun_rifle.R`...) and materials, with no Blender |
| MCP `model_render` | any `.glb` in its rest pose, in Blender | checking a mesh after a rebuild |
| MCP `anim_strip` | a catalogue clip, or `source: "Content/Models/explorer_full.glb"` | a baked clip filmed in Blender, next to the source clip |
| MCP `anim_lint` | any model's clips (foot slide, below ground, joint range, jerk, loop seam) | lint the **source** first, then the bake (`model: "explorer_full"`) |
| MCP `anim_catalog` | every clip in `Art/mocap` (`catalog.json`, `CATALOG.md`) | choosing a new move from real mocap |
| MCP `anim_watch` | the real game, full body included | quick motion strips of presets or your own scenario lines (it defaults to `test_level.json`) |
| Scenarios + `player.full.*` probes | the real game | proof. Use `probe_names` to see what can be read |

## Building models

- **Explorer, Wade and the guns:** `Art/build_roblox_body.py -- explorer | wade | guns`. It writes
  `Content/Models/explorer_full.glb` / `wade_full.glb`, beside each body `<body>_grip.json` (finger-to-gun gaps) and
  `<body>_climb.json` (where each climbing clip grips), and `Content/Models/Guns/*.glb` plus `guns.json`. It runs from
  `Art/`. Through the MCP use `blender_run` with `script: "build_roblox_body.py", args: ["explorer"]`, because
  `model_build` doesn't know this script.
- **Crew:** `Art/build_crew_full.py` writes `crew_full.glb`. It runs through `blender_run` the same way.
- **Its sources** (according to the script header) are the Roblox game's blends under `Port/roblox/art_src`, plus
  `Art/mocap/` (Quaternius UAL1/UAL2, Mesh2Motion, CMU, 100STYLE: see `Art/mocap/SOURCES.md`). The mocap is not
  in git. A worktree build reads the main checkout's mocap (the `MOCAP` lookup in the script).
- **Don't run these by mistake:**
  - `Art/build_explorer_full.py` now writes `explorer_fab_full.glb` (the old Fab-body player).
  - `Art/build_guns.py` writes `Content/Models/Guns_old`.
  - MCP `model_build` with `which: "explorer"` runs `Art/build_explorer.py`, which **overwrites the 13-bone
    `Content/Models/explorer.glb`**. Other code reads that file: the `SkinnedBody` fallback, `AnimationClips`' bind
    pose, `--poses`, the editor's spawn preview and the model viewer. Don't rebuild it unless the task is that body.
- Builds should give the same result every time. A Python `set` once made the boots change by up to 8 mm between
  builds (commit 669a6a6). Keep anything that merges or welds in a fixed order, or every rebuild moves the baselines.
- A rebuilt body changes pixels in many scenarios. Expect baseline churn, look at every changed picture, and only
  then accept (relic-testing).

## Decision guide

### Adding a clip to the player (and Wade)
1. **Pick it from real mocap.** Use `anim_catalog` (by speed and lint), then `anim_strip` to look at it on its own
   skeleton. Then `anim_lint` the source: if the source itself has the flaw, no amount of fitting will fix it.
   Don't offer the user a menu of sources.
2. **Bake it in `Art/build_roblox_body.py`.** How depends on the source:
   - Quaternius UAL1: add a row to `CLIPS` (game name to action name).
   - A climb from Mesh2Motion or UAL2: add it to `CLIMBS` (and to `TRAVELS` if the clip carries the body).
   - Another Mesh2Motion clip: copy it like `walk_back` and the side-steps (`strafe_poses`, `bake`, `made_speed`).
   - Then add its name to the keep-list just before the export (`for a in list(bpy.data.actions)`). **Any action not
     on that list is deleted before export without a word.**
3. **The game name is the glTF animation name.** `FullBody.Add` looks clips up by name and silently does nothing if the
   name is missing. A typo means the clip simply never plays. Check with `model_inspect`.
4. **Rebuild both `explorer` and `wade`.** `Tests/RobloxBodyTests.cs` expects both bodies to carry every clip
   FullBody plays, so add the new name to its list.
5. **Play it from `FullBody`.** Clips play as made: no correction layer, and no hand-placed bones. Pace comes from the
   clip itself:
   - Gait: `MadeSpeed` measures each clip's planted-toe speed at load. The numbers in the `PlayerGait` / `GunGait`
     tables only choose which clips show at a speed.
   - Steps: `StepPace` / `SideStepSpeed` move the body by the clip's pace at each moment.
   - Gait clips are lined up with `MidStance` and `FootDown`, so blended feet fall together. A new gait clip gets
     this for free, provided it has `DEF-toe.L/R`.
6. **Prove it.** Write a scenario with `expect player.full.clip == <name>`, `toeSlideAvg` (planted-foot slide) and
   `maxOver` (worst joint past its range). The existing examples are `Art/scenarios/full_skeleton.txt`,
   `cover_take.txt`, `climb_clips.txt` and `roblox_body_guns.txt`. Then make the GIFs (below).

A clip for the **crew** goes in `Art/build_crew_full.py` instead (`KEEP` for Quaternius clips, `COPY` for Mesh2Motion
ones), and plays through `CrewGait` or a named loop in `DrawClip`.

### A new character
- **Same skeleton (Quaternius / Rigify `DEF-` names):** export `<name>_full.glb` and draw it with `FullBody.For("<name>_full")`.
  `Load` needs every bone in `RigNames` (13 `DEF-` bones), or it returns **null without saying why** and the caller
  falls back silently. It throws if `DEF-hand.L/R` or `DEF-spine.001` is missing. Without `DEF-toe.L/R` there is no
  made speed, so gait pace breaks. Copy how `WadeNpc` does it: `DrawClip` with `PlayerGait`, plus a fallback model.
- **A body already on the clips' skeleton** (the crew mannequin, Wade) needs no fitting: add a `LOOKS` entry in
  `build_roblox_body.py`, as Wade has.
- **A body on another skeleton:** follow the recipe's fit-and-skin steps in a new Art script modelled on
  `build_roblox_body.py`. Never squash clips onto the 13-bone rig.
- **Film it on the player's moves** with the scenario line `body <name>_full` (`Art/scenarios/wade_body.txt`).
- **Step the body once per frame.** `Player.Draw3D` and `WadeNpc` both guard against `Draw3D` running twice a frame:
  the shadow pass, then the screen. Without the guard every clip plays at double speed and the feet skate.
  `Enemy.Draw3D` has no guard and steps by `Clock.Delta` on every call. That's correct today, because only the player
  is drawn in the shadow pass (`GameScene.DrawDynamicShadowCasters`). If a body is ever added there, give it the
  same once-per-`Clock.Frame` guard first.
- **Physics never reads the drawn pose.** An enemy's ragdoll is built from `simRig`, which is posed in `Update` and
  never by drawing, so replays stay exact. `FullBody.DrawPosed` then follows the rig. Keep it that way: don't build
  physics from `FullBody`'s bones, because drawing isn't deterministic.

### Changing a model and rebuilding it
1. Edit the build script, not the `.glb`. Hand edits are lost at the next build.
2. Rebuild through `blender_run`. Read its log lines:
   - `[roblox body] rest frames vs the source's: worst N deg`
   - each clip's made speed
   - `clips ...` (check the new clip is listed)
3. Check the result with `model_inspect` (clips, bones, materials) and `model_render` (the mesh), then in game.
   - The live window reloads anything written to `Content/` by itself.
   - Flat colours must be stored as sRGB (`display_colours`), or a shirt comes out near black.
   - The crew's main material stays white, because the game tints it with the outfit colour.

### Hands and guns
- **Where each gun sits in the hand is a bone.** `gun_rifle.R`, `gun_rifle.L` and `gun_pistol.R` sit under the hand
  bones, baked from the Roblox grip fits, and `FullBody` reads them (`GunInHand`). To move a grip, change the fit or
  `SUPPORT_SLIDE` / `SUPPORT_TURN` in the build. Never add a runtime offset. Commit e157e43 moved one into the bone
  for exactly this reason.
- **Gun space** (the contract between `GunModels`, `guns.json` and the gun bones) is: the back end on the bore at the
  origin, the barrel along +Z, up along +Y, in metres. If any of the three changes, the others must change with it.
- **Runtime rifle hold:** `ShoulderFitted`, using two-bone IK (`Reach`). Fingers come from the fit, and the trigger
  finger comes from `TriggerFinger`.
- **Joint limits:** `CheckJoints`, `ClampJoints` and `Wrists`. `ForearmTwistShare` gives most of the hand's roll to the
  forearm. The clamp is a safety net, not a tool for tuning a pose. A large `maxOver` means the cause is upstream.
- **Grip probes:** `player.full.gripErr`, `gripTurn`, `palmUpL`, `palmLeftR`, `supportAlong`, `wristBendL`,
  `triggerReach`, `reachShortL/R`.

## Checking it: show it, don't tell it

1. **Look at the source alone first.**
   - `anim_strip`, or `Art/render_source_take.py` (the mocap on its own mannequin, side or behind, writing `fNNNN.png`).
   - `Art/render_skeleton_source.py` for sources with no mesh, such as Mesh2Motion (its `seq` mode writes `side/` and
     `back/` frame folders).
   - `Art/render_body_source.py` for a body blend in one frame.
2. **Hands up close against the source.**
   - `Art/render_grip_source.py` films the Roblox fit in Blender.
   - In game, `camera <deg> <pitch> <dist> gun` (or `hands`) frames the held gun or the fists.
   - `roblox_body_guns.txt` films both sides. `camera 90` is his right.
3. **In game.**
   - Scenario `camera`, `shot` and `record <name> every N` give one strip PNG, not frames.
   - `set ShowSkeleton true` draws joints coloured by how much of their range they use.
   - `set ShowRawClip true` draws a blue copy posed exactly as the clips made it (no aim, IK or clamp), so you can
     see where the runtime changes the motion.
   - Film each before/after take in a fresh run. A level carries state from one take into the next.
4. **GIFs:** `Art/make_gif.py` (run in Blender's Python) puts folders of PNG frames side by side, one column each,
   with `--label`. There is no scenario command for a frame sequence. A run of `shot fNNNN` / `wait` lines is the
   only way to get game frames from a scenario. To find where motion is lost, film three columns: the source, the
   bake (`anim_strip` with `source`) and the game.
5. **Regression check:** build the last commit in a scratch worktree and film the same moment there.

## Gotchas from the code and the git log

- **raylib's glTF loader holds keys.** It samples every 17 ms and holds each 24 fps key, so motion jerks and planted
  feet skate. `FullBody.Unstep` puts the in-between frames back, and `Tests/ClipSmoothTests.cs` guards it. A new
  loader path needs the same fix. Check held frames and steps per frame before blaming a clip.
- **A clip's last frame is its first again.** `Length` is `(FrameCount - 1) * FrameTime`. Loops must close, and
  `anim_lint` can check the loop seam.
- **Feet, toes and collarbones copy their turn from rest, not their exact angle,** whenever a body's rest frames
  differ from the source's (`AS_TURN` in `build_crew_full.py` and `build_explorer_full.py`). Copying the exact angle
  sank the boots 4 cm into the ground and swung the collarbones 54° up. The Roblox bodies share the source's rest
  frames, so `build_roblox_body.py` copies one for one. Check its "rest frames vs the source's" log line.
- **Cross-fades are 0.15 s (`Fade`) and joint-relative (`FadeFrom`).** Fading in world space bent fingertips 174°.
  Into or out of a climb, `Begin` starts the fade from where the last pose was drawn.
- **The jump starts at its push-off** (`JumpPushOff`, frame 5). Only about 30% of `land` plays (`LandWeight`,
  `LandTime`). The user hates the full squat.
- **Climbing numbers come from the clips.** `<body>_climb.json` holds where each clip grips, and settings such as
  `HangHandHeight` (2.18, the clip's lip height) are matched to it. Re-baking a climb clip can move these, so recheck
  `climb_clips.txt` and its siblings.
- **The ledge shimmy is authored, not mocap** (`shimmy_poses`, baked on `ledge_hang`). It's the one exception, and
  it's marked "authored" in the climb json. Don't use it as a precedent for hand-keying other moves.
- **Move at the speed a clip was made for** (within about 10-25%). A walk played 2.3x too fast under a gun looked
  "goofy". That's why `AimMoveSpeed` is 1.15, and why aiming moves at each clip's own pace (`Player.AimStepPace`).
- **The legacy clip settings** (`Clips`, `ClipSet`, `ClipBounce`, `ClipAsMade`...) only steer the 13-bone rig. They do
  nothing to the full body.

## Where the other docs are out of date (main as of now)

- The global recipe names `build_explorer_full.py` as its first use. That's history: the current player build is
  `build_roblox_body.py`.
- `docs/adding-things.md` has two clip rows. "(legacy 13-bone rig)" is the old `Content/Animations` path; use the
  "(the body you see)" row.
- The memory and `build_explorer_full.py` mention gun-walk clips (`gun_walk` / `gun_run`). `GunGait` now uses the upright `walk` / `jog` / `sprint` under the hold.
- `test_level.json` is only `anim_watch`'s default. Other levels are tracked under `Content/Levels`.
