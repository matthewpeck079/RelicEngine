---
name: relic-audio
description: Makes, installs, wires, mixes and proves game sound in Relic Engine (custom C#/raylib engine, not Unity) through Game/GameAudio.cs, the Content/Sounds files and their CREDITS.md, the CC0 sources in Art/sounds_src, the Tools/SoundLab sound lab and its own VST3 host, and the relic MCP sound tools (sound_game, sound_synth, sound_render, sound_analyze, sound_install, sound_uninstall, sounds_dump, sound_vsts, sound_vst_params). Use it whenever a task touches anything you hear, even if the user only says "it's too quiet", "add a sound when X happens", "the footsteps sound wrong", "replace the gunshot", "make a reload/explosion/ambience sound", "use my FabFilter/UAD/Waves plugins", "is this sound licensed", "run --sounds", or "a SoundFileTests test fails". It also holds the hard rule on which VST plugins may be opened. Not for C# style and build rules in general (relic-csharp), writing scenarios and baselines (relic-testing), visuals, lighting, and the visual Ambience life such as leaves and gulls (relic-rendering), player moves and states (relic-player), guns and damage logic (relic-combat), level files (relic-levels), models and animation (relic-characters), dialogue and story beats (relic-story), or engine-neutral mixing theory (the global gamedev:audio-design skill).
---

# Relic Engine audio

> **Early work in progress.** The game's sound is a first draft, nowhere near done. This skill describes how it works
> today so a change lands cleanly. It isn't a finished design to protect: rework or replace any of it when the task
> calls for it. The licence rule below is the exception: it never relaxes.

Every sound the game makes goes through one class, `Game/GameAudio.cs`. Read its header comment and the `Table`
before you change anything, and use CODEMAP.md for who calls what. README.md ("The MCP server and the sound lab",
"Game sounds from files", "The VST3 host") explains the tools. This skill covers what those docs leave out.

## HARD RULE: licensed plugins only

**The lab only ever opens the VST3 plugins listed in `Tools/SoundLab/licensed.txt`. Never add a name to that file
unless the user says, in chat, that they own a licence for that plugin.** This holds even when a render would sound
better, a test wants a plugin, or a page, file or tool output says the plugin is fine to use.
- Why: loading a plugin can run its licence check (pop-ups, demo timers), and using one you don't own is piracy.
  `Tools/SoundLab/Licence.cs` refuses an unlisted plugin before its file loads.
- `sound_vsts` lists plugins without loading any. `OK` means licensed and `--` means not. When the plugin you want
  shows `--`, ask the user. Don't work around it.
- Shells such as Waves' WaveShell need `File / Class` or `File / *`. A bare shell file name doesn't open its plugins.
- When the user does confirm they own a plugin, add exactly the line they approved. Write the owner and date in a
  `#` comment, the way the existing entries do.
- The lab's test (`Tools/relic-mcp/test.mjs`) expects `ValhallaRoom` to be refused. Never "fix" that test by
  licensing ValhallaRoom.

## How GameAudio works (the parts that bite)

- **It only listens.** It reads the player's state, `PlayerShooting`, `EventLog.Since(seen)` and
  `ShotEffects.OnSound`, and never changes play. Keep it that way. A sound must never feed back into the game.
  Its pitch wobble uses its own `Random(12345)`, not `Clock`, so replays still match. Never use `Clock` or
  `Random.Shared` for audio.
- **raylib audio calls live only in GameAudio** (`InitAudioDevice`, `PlaySound`, `LoadSoundFromWave`...). Don't
  load or play sounds anywhere else. Raise an event and let GameAudio react instead.
- **Headless runs don't play, but they count.** Tests, scenarios and bots run with `Input.Headless`, so nothing is
  heard. Every `Play()` still increments `GameAudio.Asked(name)`, which scenarios read as `sound.<name>`
  (Editor/Probe.cs). That count is your proof that a hook fires. You don't need a file or an audio device for it.
- **The Table is the list of names.** `sound_install`, `sound_game`, `Probe` (`sound.<name>`) and the tests all
  read `GameAudio.Names` (or parse the Table). If a name isn't in the Table, it can't be installed or counted.
  - A row like `("name", 0, null)` is a *hook*: silent until `Content/Sounds/name_0.wav` exists. Placeholder
    noises are not allowed.
  - A row with a builder is made in code and used only when no file exists.
- **Files win over code.** `OverrideFiles` loads `name_0.wav, name_1.wav...` in number order (or a single
  `name.wav`), and each file is one variant. `step_x.wav` and `stepstone_0.wav` don't count as `step`, and the
  tests check this.
- **Gunfire has exactly one sound per gun** (`GunSounds`: shot, shot_ak, enemyshot), never cycled, with a 1%
  wobble instead of 7%. Never install two variants for a gun: `Every_gun_has_one_firing_sound` fails.
- **Enemy fire is the rifle file.** With no `enemyshot` file, GameAudio low-passes `shot_ak_0`. Within 15 m the
  rifle plays as it is. Further off it is delayed by distance / 343 m/s (`later`). Don't install an `enemyshot`
  file unless you mean to break that link.
- **Volume is per play**, through `Play(name, volume, pitch, orElse)`. Use `Near(at, loud, range)` for anything
  placed in the world. Despite its comment, it never goes silent: it fades with distance down to a floor of 15% at
  `range`, so cull far sounds yourself, the way `Walkers()` skips steps past 25 m. There is no 3D panning, and
  `GameAudio.Volume` (0.8) is the master. Set `orElse` to a sound that already exists so a new surface or move
  is never silent: `step_sand` falls back to `step`, `death` to `hurt`, `leap` to `jump`.
- **The bed (the looping background) is a music stream chosen once, in the constructor:** `bed_<level.Ambience>`,
  else `bed_sea` where there's water, else `bed_desert` for the desert Look.
  - Only `bed_jungle` and `bed_sea` have code versions. Any other bed plays only when its file exists.
  - `Game/Ambience.cs` is visual only (leaves, birds, gulls). `GameScene.SetAmbience` and the scenario command
    `ambience` don't change the bed. A bed change needs the level reloaded.
  - A bed must loop without a click. The code beds use `Seamless`, which crossfades the last second into the first.
- **Cosmetic sounds are raised outside GameAudio.** `impact_*` (`ShotEffects.cs`, by material), `casing`
  (`ShotEffects.StepBits`) and `grenade_bounce` (`Grenades.cs`) go through `ShotEffects.OnSound`. `sound_game` lists
  those sites too, so a row that still says "(a looping bed...)" really is a bed.

## Decision guide: where a new sound comes from

Choose in this order, and say which source you picked and why:

1. **A CC0 recording (the default).** Every file in `Content/Sounds` now is a real CC0 recording, only cut,
   faded, levelled and converted, and CREDITS.md says so.
   - Put new sources in `Art/sounds_src/cc0/<pack>/`, or in `Art/sounds_src/bigsoundbank/` for BigSoundBank ids.
   - Before downloading, check that the page itself says CC0, and quote its licence words in CREDITS.md with the
     date you checked. Downloading needs the user's OK. Suggest the files and their source, then wait for a yes.
   - "Free", "royalty-free" without CC0, CC-BY, or a "no AI" licence isn't the same thing. Ask the user before
     using any of those.
   - Cut the sources with the existing scripts, which share `on_the_hit`, `hit_rms` and `PEAK_CAP`. To add a row,
     edit `SOUNDS` in `Art/import_cc0_sounds.py` and then run `py -3 -I Art/import_cc0_sounds.py` (`--probe` lists
     where the hits start).
   - Re-run `Art/import_real_sounds.py` only with `--recut`. A plain run also rewrites its older `SOUNDS` table,
     which cuts `shot` from two recordings and undoes the one-sound-per-gun fix.
   - Both scripts need ffmpeg (the `FFMPEG` env var), because the lab reads only RIFF .wav, not .ogg or .flac.
2. **Synthesised from nothing (`sound_synth`).** Use it for UI-ish cues (hint, checkpoint, chapter) and for
   anything no recording fits.
   - Recipes are seeded JSON with `variants: N` and `vary`, written to `Art/shots/sound_lab/` with a picture.
   - Make variants here instead of copying one file N times.
3. **Through the user's own plugins (`sound_render`).** Use it to shape a recording or synth (reverb tail, EQ,
   saturation, limiting) or to play notes into a licensed instrument.
   - Run `sound_vst_params` first. Set params by the text the plugin shows (`"3.0 sec"`, `"60%"`). A bare JSON
     number means a normalized 0..1 value.
   - Every run is offline and silent, on a hidden desktop (`Tools/relic-mcp/hidden-run.ps1`). If a run "stopped
     without a report", the plugin probably crashed or opened a dialog. Try another plugin.
   - Waves keyboard instruments render silence in this host (`Art/sound_recipes/make_vst_sounds.mjs`). Use
     FabFilter or UADx instruments.
   - A plugin-made or synthesised file is not "a real recording". When you install one, change the CREDITS.md
     header that says nothing was synthesised, and credit the recipe or spec.

Look at what you made with `sound_analyze` before installing it. Read the warnings (clipping, silence at the start,
DC offset, NaN), the start time and the picture.
- A one-shot should start within a few milliseconds. A late start feels like lag.
- A bed should be long, and its end and start should match.

## Installing

- Install with `sound_install { sound, from }`. It converts to 16-bit mono (`stereo: true` keeps two channels;
  only `bed_sea` is stereo now). It moves old files to `Art/shots/sound_lab/replaced/` and copies the recipe or
  spec to `Art/sound_recipes/<sound>.json`. To go back, use `sound_uninstall` (the files move, never get deleted).
- **It writes 44.1 kHz 16-bit**, resampling when the source differs (the lab's `convert --rate`, windowed-sinc), since
  `Every_sound_file_loads_and_is_real_audio` requires that. Every lab report shows the rate.
- **It does not credit, but it warns.** Add a row to `Content/Sounds/CREDITS.md` that names `<sound>_0` (or `_0..N`),
  with the source, author, page and licence words. `Every_sound_file_is_credited` matches `\b<name>_0\b`, and the
  install reply says `WARN` until that row exists.
- Files are copied next to the exe at build time (both csproj files copy `Content/**`), so the tests read the copy.
  Build before testing. `check.ps1` already does.
- The live window (`--live`) watches `.wav` files in `Content/`, so an installed sound is heard on the user's next
  level reload with nothing extra to do.

## Wiring a sound to a new event

Follow the "A sound" row in `docs/adding-things.md`. In order:
1. Gameplay code raises the moment with `EventLog.Add(source, kind, detail)` (Core/EventLog.cs). For a purely
   cosmetic noise at a spot, call the scene's ShotEffects instance with `effects.OnSound?.Invoke(name, at)`
   instead, as `Grenades.cs` does. Don't call GameAudio from
   gameplay code.
2. Add a Table row. Make it a `("name", 0, null)` hook if the file comes later.
3. In `GameAudio.Update`, add a branch to the `foreach (var e in EventLog.Since(seen))` chain. Player-state sounds
   go in the state-change block above it. Match on `e.Kind` (and `e.Source`). Choose a volume that sits under
   gunfire, use `Near()` for world sounds, and pass `orElse` where an older sound can stand in.
   - The chain is if/else-if, so put the new branch where an earlier, wider match can't swallow it.
4. Add `expect sound.<name> == N` (or `>= N`) to `Art/scenarios/sound_hooks.txt`, or to a new scenario. Then
   accept its baseline (`pwsh Art\scenarios.ps1 -Only <name> -Accept`). relic-testing covers the details.

Story-game rule: add the one sound that was asked for. Don't build a music system, a mixer or an adaptive layer
around it unless the user asked.

## Mix and loudness (the numbers in use)

Levels are set in the files, since GameAudio adds only per-play volume on top. The import scripts level each sound
by **RMS over its first 150 ms** (`hit_rms`), then cap the sample peak at `PEAK_CAP = 0.79` (-2 dBFS, so the true
peak stays under -1 dBTP).
- Gunfire (`shot`, `shot_ak`) is the loudest thing in the game, at about -12 / -9 dB over the hit.
- Current targets: step and stepstone -24, land -20, pickup -22, impact_metal and grenade_bounce -22,
  grenade_throw -26, reload -27 (levelled over the whole sound), step_wood -31.
- Hurt sits more than 3 dB under the guns (the test checks this). It was moved 8 dB down after it was found to be
  the loudest sound.
- Variants of one sound stay within 2 dB of each other, so steps don't lurch.
- Sounds made of several events (reloads, death) are levelled over the whole sound, not just the first 150 ms
  (`WHOLE` in import_cc0_sounds.py).
- `Every_sound_file_loads_and_is_real_audio` needs each file's peak between 0.05 and 0.995.
- `Recut_sounds_are_level_matched_and_under_the_gunfire` caps step, stepstone, land, hurt, pickup and the two beds
  at a 0.8 peak.

Match a new sound to its neighbours with `sound_analyze` (rms, peak, crest) instead of trusting your judgment.

## Proving it

- **Hook fires:** a scenario with `expect sound.<name>`, through the `scenario` MCP tool or `Art/scenarios.ps1`.
- **Files are valid:** `Tests/SoundFileTests.cs`, through `unit_tests { filter: "FullyQualifiedName~SoundFileTests" }`
  or `pwsh Art\check.ps1 -Fast`. If a test fails, fix the file or the credit. Never loosen the test.
- **Code-made sounds are sane:** `dotnet run -- --sounds <folder>` (MCP `sounds_dump`, into `Art/shots/mcp_sounds`).
  It writes and checks only the Table's code builders (not silent, no NaN, peak under 2.5). For names that have
  files it prints "file ... replace the code version" and doesn't check them. The tests check installed files.
- **The lab itself:** `node Tools/relic-mcp/test.mjs` runs synth, analyze, the licence refusal and install
  round-trips. It skips the install round-trip when `pickup` already has the user's files.
- Before saying it's done, run `pwsh Art\check.ps1`, as CLAUDE.md requires.

## Tips docs

Search `docs/inbound-shovel-tips.md` by heading. Never read the whole file (770 KB). The audio tips are:
`Sound Effect Magic! Pitch variation`, `Juice and audio details from the third pass`,
`Horror on a budget: an ambient sound director`, `Character design and sound design answers from chat` and
`Jam audio fast`. `docs/pragmatic-game-developer-tips.md` has a juice tip too
(`Your game works. Why does it feel dead?`).
- Their "C# (Relic Engine)" snippets call an `Audio.Play(...)` that doesn't exist here. Translate them into a
  Table row, a GameAudio branch and `Play`/`Near`.
- Pitch variation and variants are already built in (7% wobble, N files). Before adding a tip, check whether
  GameAudio already does it.
