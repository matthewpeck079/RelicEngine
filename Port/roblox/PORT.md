# Porting the Roblox game into Relic Engine

The user's Roblox game (third-person story adventure: the Explorer climbing temple ruins and jungle, an AK
and a CZ75, scripted collapses, chapters, NPC companions) is being ported into Relic Engine. Several Claude
sessions work in parallel, each on one slice in its own worktree. This file is the shared brief.

## What is here

| Path | What |
|---|---|
| `src/` | Every live Roblox script, byte-exact (`<Service>/<...>/<Name>.lua`). `MANIFEST.tsv` lists class, name, size, checksum; `pwsh Port\roblox\verify_src.ps1` checks them. Archived/backup/dev scripts were left out on purpose. |
| `world/*.tsv` | Every part of each top-level Workspace model (position, rotation, size, material, colour, mesh ids, tags, attributes) plus attachments, lights, sounds, prompts. `world/_scene.txt`: lighting, sky, atmosphere, terrain. |
| `art_src/` | Blender sources made for the Roblox game: the Explorer character (`explorer/out/explorer_new.blend`, `explorer_wade.blend`), the AK (`ak/`, `ak2/`) and CZ75 (`cz/`), the grip fitting (`explorer/fit_ak2.py`, `explorer/akgrip/fit23.json` is the final AK grip), export scripts (`export_*.py`), and `MocapBody.lua` mirrors. |

Roblox axes: y up, studs (1 stud ≈ 0.28 m in this game's scale; check against the Explorer's height before
trusting it). Roblox CFrame looks down −Z.

## Rules every slice follows

- **Port into what Relic already has.** Relic already has climbing (`Game/PlayerTraversal.cs`,
  `Game/PlayerVault.cs`, `Game/LedgeLips.cs`), the camera (`Core/ThirdPersonCamera.cs`), the full-skeleton mocap
  body (`Game/FullBody.cs`, `Game/CharacterRig*.cs`), guns (`Game/GunModels.cs`, `Game/PlayerShooting.cs`), enemies,
  story triggers (`Game/StoryTriggers.cs`), crumbling (`Game/Crumbling.cs`), foliage, HUD. Read `CODEMAP.md`,
  `README.md` and `docs/adding-things.md` first. Port only the behaviour Relic lacks; never build a second
  parallel system.
- Follow `CLAUDE.md` (tip docs, `check.ps1`, a scenario per feature, `Input`/`Clock` only) and the user's global
  animation recipe (real mocap on the full skeleton, no procedural correction layers, film side-by-side GIFs).
- **No Roblox Studio access.** Work from these files only. Never call `save_place`.
- No copyrighted or ripped assets. The story is original; the king stays unnamed; Wade is white.
- Name things by what they do; don't carry over names like `UnchartedHUD` or `Bloxcharted`.
- It's a story game: add what the Roblox game has, don't build a gameplay loop around it.
- Shared wiring files (`Game/GameScene.cs`, `Game/Player.cs`, `Game/GameSettings.cs`, `Program.cs`,
  `CODEMAP.md`) will be edited by several slices. Keep those edits small and list every one in your final report;
  merges are done by the coordinating session with the user's say-so.
- Before calling the slice done: `pwsh Art\check.ps1` passes, your scenario(s) are accepted, and you have looked
  at shots of the result.

## Slices (first wave)

| Slice | Roblox sources | Owns in Relic |
|---|---|---|
| Levels | `world/`, `src/ServerStorage/TempleRuinsBuilder.lua`, `Trail*.lua`, `DressKit.lua`, `src/ServerScriptService/Layer*.lua`, `PropBuilder`, `PropGrounding`, `ReplicatedStorage/Shared/PropKit.lua`, `Markers.lua` | A converter (`Art/` or `Tools/`), `Content/Levels/*`, level models in `Content/Models` |
| Climb and vault | `StarterPlayerScripts/ClimbController*`, `ServerScriptService/ClimbActions.lua`, `ClimbReplication.lua` | `PlayerTraversal.cs`, `PlayerVault.cs`, `LedgeLips.cs` |
| Move, camera, cover | `Locomotion.lua`, `ShoulderCamera*`, `CoverController.lua`, `Shared/MoveInput.lua`, `TouchButtons.lua` | `ThirdPersonCamera.cs`, cover code, movement in `Player.cs` |
| Body and guns | `MocapBody.lua`, `Locomotion/GunPose.lua`, `PistolClient.lua`, `ServerScriptService/Pistol.lua`, `Weapons/*`, `Grenade*`, `Shared/AnimationKit.lua`, `Rig.lua`, `Kit*Animator.lua`, `DressExplorer.lua`, `art_src/` | `FullBody.cs`, `CharacterRig*.cs`, `GunModels.cs`, `PlayerShooting.cs`, `Art/build_explorer_full.py` |
| Story | `ReplicatedStorage/Story.lua`, `StoryClient.lua`, `StoryServer.lua`, `Checkpoints.lua`, `PrologueWade.lua`, `ScriptedEvents*`, `EventKit.lua`, `Chapter6Levers.lua` | `StoryTriggers.cs`, `Crumbling.cs`, new story/dialogue/save files |
| Look and HUD | `JungleAtmosphere.lua`, `FoliageController.lua`, `UnchartedHUD.lua`, `LoadingCover.lua`, `world/_scene.txt` | `Hud*.cs`, `Foliage.cs`, `Ambience.cs`, `WorldLighting.cs`, `PostProcess.cs` |

Second wave, after the first is merged: the chapter fights and encounters (`Chapter1Fight`, `Chapter2Jungle`,
`Chapter4Fight`, `Chapter5Fight`, `LayerNPCs`, `KitNPCCombat`), then playing the whole game through.
