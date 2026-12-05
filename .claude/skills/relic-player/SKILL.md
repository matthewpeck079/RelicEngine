---
name: relic-player
description: How the Relic Engine player moves and how the camera follows him. Covers the PlayerState machine in Game/Player.cs and its partials (PlayerTraversal, PlayerClimbBody, PlayerVault, PlayerCover), LedgeLips, Core/Physics box collision, Core/ThirdPersonCamera, the direction the user chose ("turn and run like GTA, camera like Uncharted"; all early work in progress), the GameSettings numbers behind movement feel, and the feel_measure, feel_tune and player_states MCP tools. Use it before you touch anything about running, jumping, turning, momentum, ledge grabs, shimmying, leaps, corners, pipes, ladders, ropes, vaults, cover, coyote time or jump buffering, camera follow, wall pull-in, soft follow, look-ahead or framing. Also use it when the user says a move "feels" floaty, slippery, laggy, snappy or wrong, when you add a new move or state, when you tune a movement or camera setting, or when a climb fails on a seam or a corner. Reach for it even when the request only names a symptom ("he slides off the edge", "the camera swings on its own"). Not for - animation clips, retargeting or foot slide in the mocap itself (relic-characters); guns, aiming damage and enemies (relic-combat); building or editing levels and climbable geometry (relic-levels); scenario and baseline mechanics in general (relic-testing); C# style and engine-wide rules (relic-csharp); shaders, the body fade's look and post-processing (relic-rendering); story beats (relic-story); footstep and grab sounds (relic-audio).
---

# Relic player: movement, states and camera

> **Early work in progress.** Movement and the camera are a first draft, nowhere near done. This skill describes how
> the code works today so a change lands cleanly. It isn't a finished design to protect: rework or replace any of it
> when the task calls for it. The user's choices below are the direction, not proof the feature is finished.

The player is the thing the user feels most, and both its movement and its camera were redone at the user's request. Read
this before you change either one. For the file map, use `CODEMAP.md` (the sections for Game/Player*.cs,
Core/ThirdPersonCamera.cs and Core/Physics.cs) and `dotnet run -- --wiring <Name>`. This skill covers what those
don't: how the pieces fit, the rules the user set, and the traps already found the hard way.

## The direction the user has chosen so far

These are the user's calls about how it should feel. Build toward them, and don't quietly bring back what they
rejected. Ask before going against one.

**Movement is "turn and run, like GTA"** (commit d3c2f89, the user's choice).
- Not aiming, he faces where he goes and turns no faster than a person (`TurnRate` 680 deg/s).
- A reversal at speed brakes, plants, then pushes off (`PivotAngle`, `PivotDeceleration`).
- Aiming, he faces the crosshair and his legs walk on real mocap for the direction (`Player.AimStepPace`: walk,
  walk_back, strafes, diagonals blended).
- Never bring back the old locked-behind body: `FaceCamera`, strafe or backpedal speeds. The user rejected it
  because it skated sideways.

**Starts and stops have real momentum** (00b8594, the user's words: "you take longer to slow down").
- `GroundAcceleration` minus `AccelerationFalloff` per m/s gives a strong first push that tapers off.
- `GroundDeceleration` runs the speed down over steps.
- Don't snap to speed again.

**The camera works like Uncharted's** (cc06592, refined in 83a5928 and f39fa56).
- The mouse steers the view and must stay instant.
- Only after the mouse has been idle for `CameraAutoTurnDelay` (1.2 s) does `ThirdPersonCamera.SoftFollow` pan with
  him, by how far across the view he runs. It never pans when he runs straight at the camera.
- When the mouse is idle, the pitch settles to `CameraRestPitch`. He is framed a little left of centre
  (`CameraFollowShoulder`).
- Keep it tight, not floaty. The user called the old free-orbit camera, which swung on its own, "sucks".
- Any new auto-camera behaviour must be gentle and run only while the mouse is idle.

**Close to walls he must always be in frame and recognisable** (the overseer's rule).
- First choice: with the mouse idle, the view turns round him toward the side with room
  (`CameraWallTurnDelay`, `CameraWallTurnRate`, `CameraWallTurnAhead`).
- Otherwise it rises and leans in over his head (`CameraCloseLean`, `CameraCloseRise`).
- Only the parts of him in the middle of the view go mostly see-through, never fully gone (`CameraBodyFadeMost` 0.7),
  and only his and his gun's draws fade.
- It never sees through a wall.
- A sideways slide along the wall was tried (49eb704) and rejected because it put him out of frame. Don't
  reintroduce it.

The README's controls table still says the camera "swings in behind you as you run". That line is stale; the
section above is current.

## How the state machine works

`PlayerState` is the enum at the top of `Game/Player.cs`: `Grounded`, `Airborne`, `Hanging`, `ClimbingUp`, `OnPole`,
`Swinging`, `Vaulting`. Run the `player_states` MCP tool for the live list, every `State = PlayerState.X` with its
method, and each switch case.

- **`Update` reads input; `FixedUpdate` moves.**
  - `Update` runs once per frame. It reads `Input` into fields (`moveInput`, `runHeld`) and turns presses into
    one-shot flags (`jumpRequested`, `dropRequested`, `coverRequested`), and starts `jumpBufferTimer`.
  - `FixedUpdate` runs at `FixedTimestep` (1/120 s). It counts timers down, dispatches on `State`, then clears the
    one-shots, so each press is used by exactly one physics step.
  - Never read `Input` in a `FixedUpdate` path, and never read raylib directly. Replays depend on it.
- **Always change state through the `State` property.**
  - Its private setter writes a `"state"` event to `EventLog`. Event logs, `events_read`, GameAudio's sound hooks
    and replay checks all see transitions through that.
  - `StateHash` hashes `(int)player.State`, so append new enum values at the end.
- **Not every mode is a state.**
  - Cover is `Grounded` with `InCover` (the `case PlayerState.Grounded when InCover` guard).
  - A leap between holds is `Airborne` with `leapHold` set (`Leaping`). It has its own `UpdateLeapFlight`.
  - Being on a pipe, ladder, bar or rope is `OnPole` or `Swinging` with `OnFeature` set.
  - Prefer a mode inside an existing state when the body, camera and weapons should behave as in that state.
    Add an enum value only when most of the state-gated places below need to act differently.
- **Enter through one Try/Begin method.** Follow `TryGrabLedge`, `TryStartClimbUp`/`BeginClimbUp`, `BeginVault`,
  `AttachPole`, `AttachSwing`. Each one:
  - sets `Position = PreviousPosition` together. A stale `PreviousPosition` drew one frame inside the wall; see the
    comment in `TryGrabLedge`.
  - zeroes `Velocity`
  - clears `coyoteTimer` and `jumpBufferTimer`
  - sets the facing, then sets `State`
- **Leave through `LetGo` or `Release` with a cooldown** (`regrabCooldown`, `blockedLedge`/`SameLedgeBlock`).
  Otherwise the next physics step re-grabs what he just let go of.
- **Ground moves hook into `UpdateMovement`.** `TryVault` runs there, before the jump. A new move started from
  running goes in the same place, and must respect the same coyote and buffer timers as the jump. The tip doc's
  rule applies here: every jump type reads one coyote timer.

## Adding a new move or state: what to touch

`docs/adding-things.md` has no recipe for player states, so use this list. Start with
`dotnet run -- --wiring Vaulting` (the newest state) and copy every place it appears:

1. The enum in `Game/Player.cs`, appended at the end, with a one-line comment naming its file.
2. The `FixedUpdate` switch, and the `takeoff = null` line above it, which treats any state other than
   Grounded/Airborne as "no longer in a jump".
3. Exits that must still work from inside it:
   - `TakeDamage`'s death drop-outs
   - `TeleportTo`, `Respawn` and `FallBack`, which reset to `Airborne`
   - `ShakeOff`
   - `CanUseWeapons`
4. The body:
   - `BodyInput`'s `Motion` switch
   - the full-skeleton branch in `Draw3D`
   - the `DrawClimb` switch in `Game/PlayerClimbBody.cs`
   - New clips and how they are baked belong to relic-characters.
5. The camera, in `GameScene.Draw`. Each of these lines checks states by name, so decide for each one whether your
   state joins it:
   - the `SoftFollow` / `AutoTurn` choice
   - `climbing` (ClimbLift and ClimbTarget)
   - `leadVel` (LookAhead)
   - `camera.WallTurn`
6. Everything else that reads the state:
   - `GameAudio.Update` transitions (sound hooks only; relic-audio)
   - `Editor/FlowBot.cs`, which skips some states
   - `MapTool`'s reach, if the move changes how high or far he can get
7. Numbers go in `GameSettings.cs`, in their section, each with a `//` comment (see Tuning).
8. Prove it with a scenario (below), then `pwsh Art\check.ps1 -Fast` after each edit and `pwsh Art\check.ps1`
   before calling it done.

## Proving it: the scenario

Every move ships with `Art/scenarios/<name>.txt` and an accepted baseline. For more examples, read
`Art/scenarios/vault.txt`, `climb_seams.txt` and `turn_and_run.txt`. Ground moves use `level test_level.json`.
Climbing work uses `level climb_moves.json`, the hand-written climbing level that every climb_* scenario loads. It
has seams, corner towers and stone columns ready to use, so add a test fixture there before building one elsewhere.

```
level test_level.json
at -25 0.05 20
face 1 0
camera 0                      # behind him: "forward" now means where he faces
waituntil player.State == Grounded 2
trace mymove                  # per-frame CSV; feel_measure reads its summary
record mymove every 3         # motion strip
hold forward run
press jump
waitfor airborne 1            # waitfor takes any PlayerState name
waituntil player.State == Hanging 2
expect player.Position.Y ~ 0.02 0.02
release all
stop
```

- **Input is camera-relative.** `WishDirection` uses `camera.FlatBasis()` (the yaw only).
  - `camera <deg> [pitch] [dist]` is relative to his facing when the line runs: `camera 0` is behind, `camera 90`
    side-on.
  - Each `camera` line waits 20 frames to settle.
- **A scripted camera holds the view.** `camera <deg>` sets `ScriptCamera`, which pins yaw, pitch and distance.
  `SoftFollow`, `AutoTurn` and the wall turn do not run under it.
  - To test camera behaviour, set the angle with `camera ...`, then `camera free`, then drive it with
    `look <deg> [pitch]`, `look at x y z` or `mouse dx dy frames` (copy `camera_uncharted.txt`).
  - Probes: `camera.Yaw`, `camera.SinceMouse`, `camera.WallTurning`, `camera.PulledIn`, `game.bodyVisibleMin`.
- **Probe names.** `expect` and `waituntil` read any `player.*` member, private ones included (e.g.
  `player.facingYaw`, `player.Leaps`, `player.full.clip`, `player.full.toeSlideRecent`). The `probe_names` MCP tool
  lists them.
- **Use a negative check.** Make sure the new expectations fail with the old code or the setting turned off. The
  seam fix (361de65) did this: 10 new expectations failed on the old code.
- **Look at the strips before accepting** (`pwsh Art\scenarios.ps1 -Only <name> -Accept`). Movement changes shift
  run-ups, so other baselines move too. Look at each one and name them in the commit, as recent commits do.

## Tuning feel

1. **Find the number.** Use `settings_list` (section `Movement`, `Vaulting`, `Climbing`, `Traversal`, `Camera`). Every
   comment records why the value is what it is and which values were tried and rejected ("9.0 gave 1.17 m: too
   high"). Read the comment before changing the value.
2. **Try it without rebuilding.** Use `set Name Value` in a scenario, `--set Name=Value` on any run, or
   `pwsh Art\sweep.ps1` to compare values side by side.
   - `--set` only reaches non-readonly `public static` float, int and bool fields (`Game/Tunables.cs`).
   - Read settings live, the way `Player` does with `static float R => GameSettings.PlayerRadius`. A copy taken in a
     constructor or field initializer ignores `--set`.
   - The camera's numbers are copied from GameSettings onto `ThirdPersonCamera` fields every frame in
     `GameScene.Draw`. A new camera setting needs its own copy line there, or `set` will do nothing.
3. **Measure it.**
   - `feel_measure` runs a scenario and returns peak, airtime, distance, top_speed and ended for each trace, plus
     every `get X`. It needs a `trace`/`stop` pair or `get` lines, or it measures nothing.
   - `feel_tune` searches `[low, high]` ranges for targets such as `{airtime: 0.55}`.
   - Both build the game first. They never edit GameSettings.cs.
4. **Apply it** with `settings_set`. It changes only the value, so update the comment by hand to say what the old
   value did and why the new one is better. That history is how the next person avoids retrying a rejected value.
5. **Ledge reach is fixed by the levels.**
   - These numbers set what is reachable: `JumpVelocity`, `JumpGravity`, `JumpCarry`, `RunJumpBoost`, `ApexFloat`,
     `LedgeGrabMinHeight`/`LedgeGrabMaxHeight`, `HangHandHeight`.
   - `Editor/MapTool.cs` (`--map`, `level_map`), the editor's reach ruler and the flow bot all compute reach from
     them. The levels were built for a standing jump that catches a top about 3.5 m up.
   - Height is deliberately fixed: there is no jump cut, and `UpdateMovement` says "same height as always". Change
     these only on purpose, then re-run `level_lint` and the climb_* scenarios.
6. **Foot slide counts as feel.** The tip doc's "footsteps must match speed" is measured here as
   `player.full.toeSlideRecent`. A speed change that makes the feet skate is a regression, even if the numbers hit
   their targets.

## Camera rules that protect play

- **Play reads the view's yaw and pitch, never the picture.**
  - Aim, throws and shots use `camera.Forward` and `camera.PlayPosition`.
  - Movement uses `FlatBasis()`.
  - Never use `ViewForward` or `Camera.Position` for play. They include the lean over his head near walls.
  - The self-test "The camera never changes what happens in play" (Editor/SelfTest.cs) throws the same grenade with
    the view pressed into a wall and with it asked in close. The two must match to the micrometre.
- **Yaw changes are play.** Input follows the view, so anything that turns `Yaw` on its own steers him: the wall turn,
  hanging `AutoTurn`, `LookPoints`. Keep these mouse-idle-only and deterministic: use `Clock.Delta`, never wall time.
  The self-test turns the wall turn off for exactly this reason.
- **The soft follow does not steer.** Its pan is summed in `camera.AutoTurned`, and `Player.WishDirection` takes it
  back out while the same keys stay held. Before, holding a side key ran him round a 5.5 m circle, which the user found
  weird. Holding a side key, he runs straight and the view comes round behind him; changing keys re-reads the view.
  Don't add the wall turn to `AutoTurned`: backing into a corner, being steered along the wall keeps him in view
  (`camera_uncharted` fails without it).
- **`PulledIn` counts walls only.** Counting the ease back out after a pitch change as "held in" once switched
  `Forward` between two formulas and moved grenades (f39fa56).
- **The camera runs in `GameScene.Draw`, not `FixedUpdate`.** It still runs headless (`DrawWorld` off), because
  movement depends on it. Don't gate camera logic on drawing.
- **Smoothing is exponential.** Use `MathUtil.Damp(sharpness, dt)`, as the tip doc recommends, never a fixed step per
  frame. Speed caps (`CameraCollisionInSpeed`, the rise's 0.04 m a frame) exist so that a change never reads as a cut.

## Known gotchas (each one cost a commit)

- **Seams between wall boxes** (361de65). Two climbable boxes meeting flush or 0.5 mm apart left holes:
  - The fix: ledge-grab probes look 2 cm either side of the centre line, `WallUnder` casts 3 cm either side, and
    `TopCarriesOn` stops the edge margin from pulling the hang onto one box.
  - Any new probe that asks "is there wall here?" must do the same. One ray down a seam finds nothing.
  - `climb_moves.json` has a seam tower and a two-box wall top for testing this.
- **A ray that starts inside a wall reads as a drop** (a08e2d3). `DropAhead` first checks for a wall in the way.
  Without that check, every wall caused a hard brake.
- **A jump lands at its take-off pace** (00b8594). `JumpCarry` and `RunJumpBoost` are for the air only. Without the
  clamp, a sprint jump slid 5 m after landing. New launches should go through the same landing code.
- **Coasting never goes over a drop.** `CoastBrake` and `EdgeBrake` handle keys let go near an edge. Holding a
  direction still runs off the edge, on purpose.
- **Step-up margins are tiny** (`TryStepUp`). One physics step from standstill moves about 2 mm. A 5 mm margin got the
  player stuck at every step, and `Tests/PlayerTests.cs` found it.
- **Turning has a person's limit.** Setting off from a stand waits for the turn to come round past side-on. Unit tests
  that spawn facing away now turn first (2bc34a3). Expect start-up timings to shift if you touch turning.
- **A low catch climbs straight over.** A top 1.5-2.2 m up is too low to hang from: `LowCatch` lifts the hang, then
  `TryStartClimbUp(fromLow: true)` runs. If there's no room on top, there's no catch.
- **Corner leaps need wall under the landing** and a clear flight path (`FindCornerLeap`, `LeapClear`). The ordinary
  leap has no wall check.
- **`Draw3D` runs twice a frame** (the shadow pass, then the screen). Body animation steps only once per
  `Clock.Frame`, or clips play at double speed and the feet slide.

## When the user reports a feel problem

1. Reproduce it in a scenario with `trace`, `record` and `debugdraw on`. Debug drawing shows the body box, the state,
   ledges in reach and why each one wasn't grabbed ("grab: not facing it", "no room to hang").
2. If the user sent a replay (F9), use `--replay <file> --scenario <script> --until <frame>` to jump into the moment.
   Use `replay_verify` to tell a changed setting apart from a real bug.
3. Search the tips (`tips_search`, or grep `docs/inbound-shovel-tips.md`: "Movement feel: what numbers alone don't
   fix", "Camera and parallax mistakes", "Input you can trust", "Momentum platformers"). Use the C# (Relic Engine)
   version, adapted to the classes above.
4. Fix the cause in the shared code path. Don't add a special case for one level.
5. Show the result as strips, side-on and from behind, the way the animation recipe asks.
