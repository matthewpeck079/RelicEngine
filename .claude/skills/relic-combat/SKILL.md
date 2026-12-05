---
name: relic-combat
description: How to change enemies, enemy AI and weapons in Relic Engine (custom C# engine, not Unity) without breaking replays, sounds, the self-test or the story. Covers adding an enemy type or a gun (which recipe, which table), changing what enemies do (EnemyState, guards, boat crews, the RPG ambush), tuning hit feel (Juice hit-stop and shake, flinch, stagger, ragdolls, recoil, spread), grenades, shot effects, ammo, and proving it with scenario expects and EventLog events. Use when the task touches Game/Enemy.cs, EnemyTypes, EnemyWaveDirector, EnemyBoat, RpgAmbush, Weapons, GunModels, PlayerShooting, ShotEffects, Grenades, Ragdoll, Juice or AmmoPickup, or the user says enemy, guard, crew, boat fight, AI, boss, gun, pistol, rifle, shoot, aim, recoil, headshot, grenade, ragdoll, flinch, knockdown, hit feel, juice, screen shake or hit-stop. Load it before editing any of those files, even for a "quick tweak". Not for general C# and engine rules (relic-csharp), writing and accepting scenarios in general (relic-testing), shaders and drawing (relic-rendering), player movement, cover and the camera (relic-player), level layout and the editor (relic-levels), character bodies, mocap clips and how hands hold a gun (relic-characters), story beats, barks and cutscenes (relic-story), or making sounds (relic-audio).
---

# Relic combat: enemies, AI and weapons

> **Early work in progress.** Enemies, AI and weapons are a first draft, nowhere near done. This skill describes how
> they work today so a change lands cleanly. It isn't a finished design to protect: rework or replace any of it when
> the task calls for it.

Relic Engine is a story game. Combat is there to serve a scene. Add the one enemy, gun or behaviour asked for.
Never add waves, scores, unlocks, loot or difficulty curves around it. The HUD deliberately shows only story cues
(see `EnemyWaveDirector.DrawUi`: "no counters, timers or scores on screen"). Keep it that way.

Before you start, read `docs/adding-things.md` (the recipes) and use CODEMAP.md or `--wiring <Name>` to find files.
This skill only covers what those leave out.

## First, know what exists on main right now

- **One enemy class** (`Game/Enemy.cs`) with two lives:
  - A **guard** is placed in a level's `guards` list (`GuardData`: `position`, `type`). It stands its ground and shoots,
    and only moves when a hit shoves it.
  - A **boat crewman** is spawned by `EnemyWaveDirector`. He rides an `EnemyBoat`, then dives, swims, climbs aboard and
    punches.
- **Guards live in `EnemyState.OnBoat`.** The `guard` flag is what changes their behaviour, not a separate state.
  Remember this before you add a "Standing" state or test `State == OnBoat` to mean "on a boat". Look at
  `CanStagger` and `FixedUpdate` to see how the flag splits the two.
- **Only guards get ragdoll physics.** `GameScene.Load` passes `physics: props` to guards. The director's
  `new Enemy(...)` passes none, so boat crews never flinch, stagger, get knocked down or ragdoll; they use the old
  canned fall. If a crew "doesn't react to hits", this is why. Pass `PhysicsProps` through the director to change it.
- **Of the levels on main** (`prologue.json`, where NEW GAME starts, plus `story_test.json`, `climb_moves.json` and
  `test_level.json`), **only `test_level.json` has combat**: the west combat range, with three Mercenary guards behind
  rock cover at x = -103. It's generated, so edit `Art/gen_test_level.py`, not the JSON. No level on main has
  `enemyWaves` or `rpgAmbush`. The boat fight and the RPG ambush are only exercised by the self-test, which builds a sea level from
  nothing (`Editor/SelfTest.cs`, run by `pwsh Art\check.ps1 -Full`).
- **No boss exists.** There's no melee player attack, no enemy pathfinding (crews walk straight at you with a
  ledge raycast) and no enemy grenades. `RpgAmbush`'s gunner is scripted and can't be shot (it isn't `IDamageable`).
- Get a live summary instead of rereading Enemy.cs: the MCP `ai_read` tool (`part`: types | states | boats | bot)
  lists the EnemyDefinition fields, every type's numbers, the EnemyState enum, what each state's `case` does and
  every state change with the method it's in.

## Decision guide

### "Add a new kind of enemy"
1. Is it the same behaviour with different numbers (health, accuracy, fire rate, range, speed, colours)? Then it's
   **one row**: an `EnemyDefinition` in `Game/EnemyTypes.cs`, plus its name in `All`. That's the "A kind of enemy"
   row in adding-things.md. A level picks it with guard `"type"` or `enemyWaves.enemyType`.
   - `EnemyTypes.Find` **silently falls back to Mercenary** when a name is misspelled or missing from `All`. Always
     prove the new type actually spawned. `ai_read` shows its row, and a scenario can check its health took the new
     number of shots.
2. Is it new behaviour (a sniper that relocates, a dog, a shield man)? First try it as a **new field on
   `EnemyDefinition`** read by `Enemy`'s existing state machine, with a default, so Mercenary is unchanged. Only make
   a new entity class if the states don't fit. If you do:
   - Copy the nearest neighbour with `--wiring Guards` (placed) or `--wiring EnemyWaves` / `--wiring RpgAmbush`
     (spawned by a director). Follow "A new kind of entity that isn't placed at one point" in adding-things.md.
   - Implement `IDamageable` on the entity set as the collider's `Owner`. Shots, the graze search and grenades
     all find targets that way. Keep `Solid = false` (like `Enemy`'s `"enemy"` collider) unless it should block bodies.
   - **Its class name should start with `Enemy`.** `GameAudio` plays hit, kill and enemy-aim sounds only for
     `e.Source.StartsWith("Enemy")`, and the source is `Entity.Name` = `ClassName#Id`.
   - Add a `GameScene` test property (copy `TestEnemies`, `TestEnemiesDown`...) so scenarios can see it.
3. A boss is a new entity (step 2). Search the boss tips first (below). Give every attack a visible wind-up, the way
   `Enemy.TryShoot` does.

### "Add a gun"
- One row: a `WeaponDefinition` in `Game/Weapons.cs`, plus its place in `Loadout` (the "A gun" row). Numbers come from
  the Roblox game, with studs turned into metres (× 0.357). Keep that comment style and source.
- "No code needed" is true for the numbers but not for the look. Know these limits:
  - **The model, hands, flash anchor and sound all follow `Automatic`.** `PlayerShooting` sets
    `player.GunLength = Automatic ? 0.6 : 0.3`, and `> 0.45` means draw the AK, use rifle hands and play `shot_ak`
    (GameAudio). So a semi-auto shotgun shows up as the CZ pistol. A new model needs work in `GunModels` and a
    `GunFx` profile (`ShotEffects.cs`), and the hold must follow the user's gun-hold rules (below).
  - **Only slots 1 and 2 have keys** (`GameActions.Weapon1/Weapon2`). A third gun is reachable only with
    `NextWeapon` (Q). Adding a `Weapon3` binding is the "An input action" row.
  - `Fx: null` uses the pistol's effects. `HeadDamage: 0` means no headshot bonus.
- **How hands hold a gun:** follow the user-approved rules in `~/.claude/CLAUDE.md` section 6 exactly.
  That work belongs to relic-characters.

### "Change what enemies do"
- Every write to `Enemy.State` goes through its setter, which logs `EventLog.Add(Name, "state", "A -> B at x y z")`.
  Change states only through `SetState` (it also resets `stateTimer`), so events stay complete.
- **Telegraph everything dangerous.** Each enemy shot is a wind-up (`EnemyShotWindup`, logged as `"aim"`, a muzzle
  glint, the rifle raised) and then the shot. The wind-up comes out of the gap between shots, so the fire rate doesn't
  change. New attacks need the same: a tell you can see and hear, then the hit.
- **Cover is a raycast against solid colliders** from the drawn muzzle (`Enemy.Fire`). A blocked shot is logged as
  "blocked by cover". Anything you want to count as cover must be `Solid`.
- **Hit chance is a dice roll, not ballistics.** `HitChance` is rolled on `Clock.Random`, and a miss draws a near-miss
  tracer that zips past you. Don't make enemies more accurate by aiming better; change the number.
- **Ledges:** on-deck movement raycasts ahead and stops at drops (Inbound Shovel's "Why don't enemies just walk off
  ledges? Raycasts"). Anything new that walks needs the same check.
- **Pathfinding:** there isn't any. If an enemy has to route round obstacles, read the flow-field tip ("How do
  300,000 rats find you?") and the waypoint-graph tip, and reuse the flow-field approach that `Editor/FlowBot.cs`
  already uses for the bot, instead of writing A* from scratch.
- `Enemy.Remove()` takes an enemy out with no death and no kill counted (used by `SkipToEnd`). `TakeDamage(1e6f, pos)`
  is a real kill (it fires `OnKilled` and the kill count). Pick the right one in debug actions and tests.

### "Tune hit feel"
Try numbers before you write code. Every one of these is a `GameSettings` field. Try values without saving them with
`--set Name=Value`, `set Name Value` in a scenario, or the MCP `scenario` tool's `set`. Only once a value is chosen,
write it for good with the MCP `settings_set` tool (it edits `Game/GameSettings.cs` in place):

| Feel | Settings |
|---|---|
| freeze on hit / kill | `HitStopHit`, `HitStopKill` |
| shake | `ScreenShake` (0 turns it off), `ShakeMaxOffset`, `ShakeRecovery` |
| shove and knockdown | `StaggerPerHit`, `StaggerFallSpeed`, `StaggerRecovery`, `StaggerDown*`, `StaggerGetUpTime`, `KnockbackSpeed` |
| body reaction | `RagdollHitImpulse`, `RagdollShotImpulse`, `RagdollFlinchTime`, `RagdollFlinchBlend`, `RagdollDeathTone`, `RagdollDeathFade`, `Ragdolls` |
| fairness | `ShotForgiveness` (your shots graze-hit), `PlayerHurtboxShrink`, `EnemyShotWindup`, `HitMarkerTime` |
| guns | per-gun spread, recoil and fire rate in `Weapons.cs`; `AimRecoilMultiplier`, `WeaponSwitchDelay`, `GunVisibleAfterShot` |

- **All feedback goes through `Juice`.** Add a named moment there (like `EnemyHit`, `Explosion`, `Boom`) and call it
  from where the thing happens. Don't call `HitStop` or `Shake` with magic numbers in new code. Shake grows with
  trauma squared, so small amounts stay subtle; size each hit to how much it matters (0.1 a nudge, 1 the biggest).
- The self-test checks that `Juice.HitStops` and `Juice.Shakes` go up during the boat fight. Don't bypass those
  counters.
- **Grenade numbers are `const`s in `Game/Grenades.cs`** (`Fuse`, `Radius`, `Damage`, `PerLife`, `Cooldown`), not
  settings, so `--set` and `settings_set` can't touch them. Move one into GameSettings if it needs tuning.
- Headshots are "the top 25 cm of the collider box" (`PlayerShooting.Fire`), not a head bone. When a body is down, the
  collider becomes a low 1.6 × 0.5 × 1.6 box round the ragdoll.

## Rules that keep replays exact

Scenarios and replays are frame-exact. Combat code is where that most often breaks.

- **Gameplay dice come from `Clock.Random`; visual-only dice come from `Clock.Cosmetic`.** `ShotEffects` uses only
  `Cosmetic`, so a spark count never changes the hit rolls. Drawing anything random with `Clock.Random` shifts every
  later roll, and every baseline moves.
- **Physics is built from `simRig`, never from the drawn `rig`.** `Enemy` poses `simRig` in `Update`, and ragdolls are
  created from `simRig.Pose`. The drawn `rig` is posed between steps at render alpha. Building physics from it makes
  replays drift.
- `Draw3D` must never change the simulation. Hit-stop slows drawing through `Juice.TimeScale` and the game speed
  through `GameScene`. Don't read real time.
- Spawn order in `GameScene.Load` is update order. Add new combat entities at the end of their group.

## Strings that other code depends on

EventLog `kind` strings and StoryLog lines work like an API. Grep for any of them before you rename it.

- `GameAudio` reacts to player `"fired"`, `"hurt"`, `"died"`, `"threw a grenade"`; enemy `"hurt"`, `"killed"`, `"aim"`;
  any non-player `"shot"` (with detail `"missed"` for the whiz); `"knocked down"`, `"getting up"`, `"exploded"`.
- `Editor/SelfTest.cs` waits for the StoryLog lines "Enemy boat 1 sent", "Enemy boat 1 stopped", "Boat fight over"
  and "RPG boat stopped".
- `PlayerShooting` logs `"fired"` with "hit Enemy#N [in the head]" / "hit the level" / "hit nothing". Scenarios and
  events_read filters use these.
- When you add a new event, use `EventLog.Add(Name, "<kind>", detail)`, with invariant-culture numbers in the detail
  like the existing ones. If it should make a noise, `GameAudio` listens for it (relic-audio).
- `AmmoPickup` doesn't log or use Juice, even though adding-things says a pickup should. Copy the recipe, not that
  file's gap.

## Prove it

Every change ships with a scenario in `Art/scenarios/` that uses `expect` lines, accepted with
`pwsh Art\scenarios.ps1 -Only <name> -Accept` (or the MCP `scenario` tool with `accept`). Copy the closest existing one:

| Proving | Copy |
|---|---|
| shove, knockdown, getting up | `ragdoll_stagger.txt` |
| flinch / death as physics | `ragdoll_flinch.txt`, `ragdoll_death.txt` |
| the wind-up before shots | `enemy_shot_windup.txt` |
| grenades | `grenade.txt` |
| gun looks and effects | `gun_models.txt`, `weapon_fx.txt`, `player_gun_hold.txt` |
| the enemy's rifle hold / mocap body | `enemy_rifle_hold.txt`, `full_skeleton_crew.txt` |
| the ammo / grenade HUD, sound hooks fired | `hud_fight.txt`, `sound_hooks.txt` |

Useful expects (the MCP `probe_names` tool lists everything you can read):
- `expect count.Enemy == 0` counts entities by class name. Corpses still count until `EnemyCorpseTime`, so add
  `set EnemyCorpseTime 0.5` to a kill test.
- `game.TestEnemies`, `game.TestEnemiesDown`, `game.TestEnemiesBusy`, `game.TestEnemiesWindingUp`, `game.TestKills`
  (boat kills only), `game.shooting.GrenadesLeft`, `game.effects.Explosions`, `player.Health`.
- To aim, use `press weapon1` / `weapon2`, `hold aim`, `look at x y z` (puts the crosshair on a point), then
  `press fire` or `hold fire`.
- The combat range: stand around x -97 to -75, z 0, facing -1 0. The guards are at x -103, z -8 / 0 / 8, with
  150 health each.
- End with `events <name>` and read the CSV with the MCP `events_read` tool (filter `source: "Enemy"`, `kind: "state"`,
  `"shot"`, `"hurt"`, `"killed"`...). It's the fastest way to see why a fight went the way it did.
- Boat fight or RPG changes: today only the full self-test (`pwsh Art\check.ps1 -Full`) exercises them. No scenario
  does, because no level has `enemyWaves`. If you add one (in a generator, for a scenario), drive it with
  `debug Enemy boats: <action>`. The F3 actions are "Start the fight now", "Send the next boat now", "Make them
  board now", "Defeat every enemy" and "End the boat fight".
- Run `pwsh Art\check.ps1 -Fast` after each edit and `pwsh Art\check.ps1` before calling it done (the project rule).
  For anything you can see (a reaction, a hold, an effect), look at the `shot` pictures yourself before the user does.

## Tips to search first

Use the MCP `tips_search` tool, or grep the `###` headings (inbound-shovel-tips.md is 770 KB, so never read it
whole), and apply the "C# (Relic Engine)" set-up adapted to these classes:
- Feel (Inbound Shovel): "Stealing from Fighting Games! Hit-stop", "Juice up basically anything! Screen shake",
  "A Simple Hitbox Trick! Generous hitboxes", "Juice the moments that matter...". Pragmatic: "Your game works. Why does
  it feel dead? (juice)".
- Enemies (Inbound Shovel): "Enemies that threaten fairly: explicit attacks, wind-ups and spawn tells", "Enemy
  architecture: shared components, and one small coded brain per enemy", "Prototype enemies as rectangles, and make
  every enemy an encounter", "More from the streams (second pass): enemy AI that's fun, not smart".
- Bosses (Inbound Shovel): "Boss attack design: distinct tells, counter windows...", "Boss AI that reacts to the player
  instead of rolling dice", "Bosses: damage windows, tension and no stacked frustration".
- AI and pathfinding (Pragmatic): "How do 300,000 rats find you? (A Plague Tale)", "One maze. Six pathfinding
  algorithms."; Inbound Shovel: "Goofy-but-smart pathfinding: a waypoint graph with random search".
- `Juice.cs` and `Enemy.cs` already cite the tips they use. Don't add a second hit-stop or shake system next to them.
