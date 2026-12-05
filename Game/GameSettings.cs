namespace RelicEngine.Game;

/// <summary>
/// Every tunable number in one place. Systems read from here instead of
/// hard-coding values, so tweaking the feel of the game is a one-file job.
/// </summary>
public static class GameSettings
{
    // ---------- Window ----------
    public static int WindowWidth = 1280;
    public static int WindowHeight = 720;
    public const string WindowTitle = "Relic Engine";
    public static int TargetFps = 144;
    public static float FixedTimestep = 1f / 120f;
    public static bool VSync = true;
    public static bool Msaa = true;

    // ---------- Levels ----------
    public const string LevelFolder = "Content/Levels";
    public const string StartLevel = "test_level.json";   // the one big test level (Art/gen_test_level.py); the story levels were removed
    public static readonly string[] Levels = { "test_level.json" }; // F6 cycles through these
    public static float KillPlaneY = -25f;
    public static float OverboardDepth = 1.0f;         // respawn once your feet sink this far below the water

    // ---------- Ocean & atmosphere ----------
    public static float WaveHeightScale = 1.0f;        // 0 = flat calm, 2 = rough seas
    public static float WaterNearSize = 160f;          // meters of animated water around the origin
    public static int WaterNearResolution = 200;
    public static float WaterFarSize = 3000f;          // flat water out to the horizon
    public static float FogStart = 40f;
    public static float FogEnd = 320f;
    public static readonly System.Numerics.Vector3 SunDirection = new(0.45f, 0.75f, 0.35f);
    public static float SurfaceDetailStrength = 0.9f;  // how strongly photo textures show (0 = flat colors, 1 = full)
    public static float SurfaceBumpStrength = 1.0f;    // how deep their bumps look (0 = flat, 2 = exaggerated)

    // ---------- Rocks ----------
    public static float RockSink = 0.4f;               // rock models go this much of their height into the ground (they're round underneath)
    public static float RockWiden = 1.12f;             // ...and are drawn this much wider than their box, so its corners stay hidden
    public static float GrassSway = 0.12f;             // how far plants bend in the breeze (see ModelLibrary.Sway)
    public static float FernSway = 0.07f;
    public static float BushSway = 0.04f;
    public static float LeafFlutter = 0.022f;          // tree and plant leaves quivering (meters)
    public static float LianaSway = 0.12f;             // vines swinging gently between trees (meters at the middle)

    // ---------- Lighting engine (LightEngine.cs, PostProcess.cs) ----------
    public static int ShadowMapSize = 2048;            // sun shadow map, texels square (4096 = sharper, slower)
    public static float ShadowRange = 80f;             // meters across, centered on the player; past it, no shadows
    public static float ShadowSoftness = 1.7f;         // shadow edge softness, in shadow-map texels
    public static bool ShadowCache = true;             // cache the static shadow casters (off: everything every frame, as the editor does)
    public static float ShadowRefreshDistance = 6f;    // the cached static shadows are redrawn once you're this far (m) from their centre...
    public static int ShadowRefreshFrames = 4;         // ...spread over this many frames (no spike)
    public static float AoRadius = 0.9f;               // ambient occlusion reach (meters)
    public static float BloomMix = 0.08f;              // the mip-chain bloom mixed in (times the level's Bloom): no threshold, everything glows a little, bright things most
    public static float ToneMapper = 1f;               // 1 = AgX (Blender's curve: highlights go to white, not neon), 0 = the old ACES fit
    public static float AgxGain = 1.3f;                 // AgX exposure trim, to match the ACES brightness
    public static float AgxPower = 1.25f;              // AgX look: contrast punch (1 = the flat base curve)
    public static float AgxSaturation = 1.05f;         // AgX look: colour back after the base curve's desaturation
    public static bool PostProcessing = true;         // AO, bloom, sun shafts, tone mapping, FXAA (F3 menu)
    public static float CharacterRim = 0.12f;          // soft edge light on people so they read against the scenery (0.35 washed the figure out to a pale ghost)

    // ---------- Foliage (painted bushes, ferns, grass: see Foliage.cs) ----------
    public static float FoliageCellSize = 16f;         // plants are grouped in squares this big to skip the ones out of view
    public static float FoliagePushRadius = 1.1f;      // leaves this close to the player are pushed aside
    public static float FoliageFadeFraction = 0.2f;    // plants dissolve away over the last fifth of their draw distance
    public static float FoliageNearFadeGone = 0.6f;    // plants nearer the camera than this (m) are dissolved away entirely...
    public static float FoliageNearFadeWhole = 1.8f;   // ...and whole again from this far (the camera backing into a bush sees past it)
    public static float FoliageSeeThroughRadius = 0.9f; // plants within this (m) of the line from the camera to the player dissolve, so you never lose sight of yourself (0 = off)
    // Foliage physics: every plant is a damped spring (bend = meters sideways per meter up)
    public static float FoliageStiffness = 42f;        // how hard it springs back upright (tall plants: less)
    public static float FoliageDampingRatio = 0.22f;   // below 1 it overshoots and wobbles before settling
    public static float FoliageMaxBend = 0.85f;        // the furthest a plant leans
    public static float FoliagePushForce = 22f;        // a body walking into a plant pushes it aside this hard
    public static float FoliageDrag = 2.2f;            // ...and drags it along the way it's going
    public static float FoliageShotKick = 2.4f;        // a shot flying through or landing next to it
    public static float FoliageGustForce = 3.5f;       // wind gusts sweeping across in waves
    public static float FoliageGustSpeed = 7f;         // how fast a gust front travels (m/s)
    public static float FoliageGustReach = 45f;        // gusts are simulated this far round the camera
    public static float FoliageGustGapMin = 6f;        // seconds between gusts
    public static float FoliageGustGapMax = 14f;

    // ---------- Ambience (levels with "ambience": "jungle" or "sea") ----------
    public static float AmbienceRadius = 24f;          // it all happens within this far of the camera
    public static int AmbienceLeaves = 70;             // leaves spinning down out of the canopy
    public static int AmbienceButterflies = 6;
    public static int AmbienceWisps = 18;              // low wisps of mist
    public static float AmbienceWispAlpha = 0.17f;
    public static int AmbienceMotes = 45;              // pollen hanging in the air
    public static int AmbienceFireflies = 60;          // blinking glow-bugs low over the floor round the camera
    public static float AmbienceFireflyHeight = 0.7f;  // ...this high over the ground under the camera (m)
    public static float AmbienceFireflySize = 0.06f;   // (m) how big each glow is
    public static float AmbienceFirstFlock = 7f;       // seconds until the first birds fly over
    public static float AmbienceFlockGapMin = 20f;     // then a flock every this many seconds or so
    public static float AmbienceFlockGapMax = 38f;
    public static float AmbienceBirdSpeed = 10f;
    public static int AmbienceGulls = 6;              // "ambience": "sea": gulls circling high over the boat

    // ---------- Player body ----------
    public static float PlayerRadius = 0.35f;
    public static float PlayerHeight = 1.8f;

    // ---------- Movement ----------
    // Roblox port: 1 stud = 1/2.8 m (the Roblox avatar is 5 studs = 1.8 m).
    public static float WalkSpeed = 6.07f;           // the normal pace: a jog, 17 studs/s in the Roblox game
    public static float SlowWalkSpeed = 1.79f;       // Ctrl toggles a careful walk (the Roblox walk, 5 studs/s)
    public static float TapDistance = 0f;            // off. Above 0, a tap of a move key carries you at least this far, never over an edge (the Roblox game: 3.57 m; here a 0.1 s tap then ran 3.9 m: no small steps)...
    public static float TapTime = 1.5f;              // ...given up after this long (something in the way)
    public static float RunSpeed = 7.8f;             // Shift: sprint
    // Real momentum (the user: "you take longer to slow down... you start at a slight step and start jogging"; 60 and 60
    // snapped to the jog in 0.08 s and stopped in 0.12 s): a strong first push that tapers, 0.43 s to the jog, 0.61 s to the sprint
    // (14.2 took 0.62 s / 0.9 s and read as wading next to a third-person shooter; 22 got there in 0.34 s but the feet
    // skated on the push-off, 1.2 m/s toe slide after a reversal; Art/scenarios/move_response.txt)...
    public static float GroundAcceleration = 18f;      // m/s² off the mark...
    public static float AccelerationFalloff = 1.2f;    // ...less this much per m/s you're already going
    public static float GroundDeceleration = 13.5f;    // letting go: 0.45 s and 1.4 m from the jog, 0.58 s and 2.3 m from the sprint, 0.13 s from the walk
    public static float EdgeBrake = 60f;               // ...but a drop ahead with the keys let go stops you this hard, short of it
    public static float AirAcceleration = 30f;         // steering in the air (m/s²), apart from the ground's push (so jumps aren't locked in)
    public static float TurnSpeedSlow = 900f;          // degrees/s the run direction can swing when moving slowly...
    public static float TurnSpeedFast = 380f;          // ...and at full run speed, so fast turns become arcs
    public static float TurnRate = 680f;               // degrees/s the body turns at most, on the spot or running (a half turn in about 0.26 s)
    public static float PivotAngle = 130f;            // reversing more sharply than this at speed brakes to a stop first...
    public static float PivotDeceleration = 22f;       // ...this hard (0.28 s to shed the jog), then pushes off the other way: back at the jog in 0.78 s (17.3: 1.02 s)
    public static float AirControl = 0.5f;             // a standing jump drifts up to this fraction of the ground pace: you can steer, never jump further
    public static float AirDrag = 0.3f;                // m/s² of horizontal speed lost in the air with no input (keep the momentum)
    public static float RunJumpBoost = 1.25f;          // running jumps launch forward this much faster (keeps the 6.3 m running jump now there's no apex hang)
    public static float FallGravityMultiplier = 1.35f; // heavier on the way down: snappier arcs, same jump height
    public static float StepHeight = 0.4f;             // low steps are walked up without jumping
    // ---------- Vaulting (Game/PlayerVault.cs; the Roblox game's ClimbConfig, 2.8 studs per meter) ----------
    public static float AutoClamberHeight = 0.91f;     // walking / running into something up to this high (above a step) goes over or onto it...
    public static float ClamberHeight = 1.57f;         // ...and jump pressed at it, up to this (chest high)
    public static float VaultMaxDepth = 0.86f;         // no deeper than this: over it; deeper: clamber up onto it
    public static float ClamberMinDepth = 0.39f;       // narrower than this there's nowhere to stand on it
    public static float VaultFaceDot = 0.6f;           // only fairly head-on (about 53 degrees or less off straight at it)
    public static float VaultReach = 0.86f;            // jump pressed: it's looked for this far ahead of the body's middle...
    public static float VaultReachPerSpeed = 0.07f;    // ...plus this much per m/s you're moving
    public static float AutoReachWalk = 0.57f; // walking / running into one starts this far from its face
    public static float AutoReachRun = 1.04f;        // ...and this far at a run
    public static float AutoRunSpeed = 3.2f;           // "running": faster than this (m/s)
    public static float AutoPushTime = 0.12f;          // at a walk you push into it this long first (brushing past a low wall doesn't climb it)
    public static float AutoMinPush = 0.35f;           // how far the stick has to be pushed toward it
    public static float VaultMinSpeed = 2.5f;  // m/s across: you keep the speed you came in with, within these
    public static float VaultMaxSpeed = 8.6f;        // ...at most this
    public static float VaultClear = 0.64f;            // the body's middle goes this far over the top on the way over
    public static float VaultGravity = 53.6f;          // m/s²: how snappy the hop up and the drop down are
    public static float VaultLandOut = 0.36f; // you come down this far past the far side (+ per m/s)
    public static float VaultLandOutPerSpeed = 0.04f; // ...plus this much per m/s
    public static float VaultMaxDrop = 2.5f;           // the far side may be this much lower; more, or no ground, and you vault into a fall
    public static float ClamberTimeLow = 0.55f;  // seconds: a just-too-high-to-step one .. a chest-high one
    public static float ClamberTimeHigh = 0.92f;     // ...to a chest-high one
    public static float ClamberStandIn = 0.46f;        // you end up standing this far onto the top
    public static float LandingSoftSpeed = 12f;        // landing faster than this (m/s down) staggers you (9 made every hop off a 1 m box a hard landing)...
    public static float LandingHardSpeed = 18f;        // ...the most at this speed
    public static float LandingMinTime = 0.12f;
    public static float LandingMaxTime = 0.25f;        // (0.45 and a crawl at 0.35 speed made every big drop feel heavy)
    public static float LandingSpeedFactor = 0.7f;     // move speed while staggering
    public static float TurnSharpness = 22f;           // how quickly the body turns to face where it's going (16 lagged behind the view)
    public static float LeanAmount = 0.16f;            // how far the body tips into speeding up / slowing down (meters at the head)
    public static float JumpVelocity = 8.3f;      // about a 1.0 m hop off flat ground with JumpGravity (9.0 gave 1.17 m: "too high")
    public static float JumpGravity = -30f;       // gravity during a jump from the ground: snappier (0.54 s in the air, was 0.64 at -22); leaps, hops and falls keep Gravity
    public static float JumpCarry = 1.27f;        // jumps from the ground launch forward this much faster, so the lower, quicker arc still carries as far as before (jog ~3.7 m, sprint ~6.4 m)
    public static float Gravity = -22f;
    public static float MaxFallSpeed = -40f;
    public static float GroundStickVelocity = -2f;
    public static float CoyoteTime = 0.12f;       // can still jump this long after walking off an edge
    public static float ApexFloat = 1f;           // below 1, gravity weakens near the top of a jump: a hang (0.6 felt floaty; same height and reach without it)
    public static float ApexBand = 1.6f;          // ...while rising or falling slower than this (m/s)
    public static float LedgeAssist = 9f;         // mid-jump, the body is drawn toward a ledge it's about to grab (m/s²)
    public static float LedgeAssistRange = 1.4f;  // ...from this far out
    public static float RollSpeed = 3f;           // landing hard while moving faster than this: roll and keep going (no stagger)
    public static float JumpBufferTime = 0.12f;   // jump pressed this early before landing still counts

    // ---------- Climbing (ledges) ----------
    public static float LedgeGrabMinHeight = 1.0f;      // ledge top relative to feet: caught from chest high (the body drops into the hang)...
    public static float LedgeGrabMaxHeight = 2.4f;      // ...to 0.22 over the hang's hands (a standing jump reaches a top about 3.5 m up, as the levels were built for)
    public static float LedgeGrabReach = 0.65f;         // how far in front of the body we probe
    public static float LedgeGrabMaxUpwardSpeed = 2.5f; // only grab near the top of a jump or when falling
    public static float HangHandHeight = 2.18f;         // the lip above the feet while hanging (the ledge_hang clip's, from its root)
    public static float PoleHandHeight = 1.7f;          // pipes and ladders: their hand height for grabbing, the top and the reach off it
    public static float SwingHandHeight = 2.09f;        // bars and ropes: the upper hand above the feet (the rope clips')
    // The hang and its moves are the Roblox game's ClimbConfig (Port/roblox), studs turned into meters at 2.8 studs
    // per meter (its 5-stud avatar is this 1.8 m body). Seconds and degrees are as they were.
    public static float LedgeEdgeMargin = 0.2f;         // how close to a ledge's end you can shimmy (the leading hand stays on it)
    public static float ShimmySpeed = 0.327f;           // along a ledge: the ledge_shimmy clips' own pace (0.30 m a 0.917 s cycle), hand over hand
    public static float ShimmyAcceleration = 2.1f;      // shimmying eases in and out
    public static float ShimmyStepTolerance = 0.32f;    // shimmying carries on onto the next hold if its top is within this
    public static float StickThreshold = 0.45f;         // how far the stick is pushed before a climbing move counts it
    public static float GrabSnapTime = 0.14f;           // the body glides into the hang instead of teleporting
    public static float ClimbUpTime = 1.4f;             // hanging: up onto the top, playing ledge_climb_up from...
    public static float ClimbUpClipStart = 0.1f;        // ...here (s; the hands set)...
    public static float ClimbUpClipEnd = 2.65f;         // ...to here (standing; its last 0.8 s is stillness), 1.8x as made
    public static float ClimbHoldTime = 0.18f;          // hanging, holding up this long climbs (on top, or to a hold above)
    public static float ClimbUpInset = 0.11f;           // how far onto the ledge you end up
    public static float LedgeRegrabCooldown = 0.2f;     // after a drop
    public static float RegrabDelay = 0.3f;             // after a kick-off
    public static float LedgeDropPush = 0.71f;          // a drop lets go out from the wall at this speed (m/s)
    public static float LedgeHopRegrabDelay = 0.1f;
    public static float LedgeLostRegrabDelay = 0.12f;   // a ledge crumbled under the hands: grab the next one after this
    public static float SameLedgeBlock = 0.6f;          // after letting go, the same hold can't be caught again for this long
    public static float ShakeOffPush = 2.14f;           // the wall gives way (Player.ShakeOff): thrown out at this speed...
    public static float ShakeOffRegrab = 1.2f;          // ...and nothing can be caught for this long
    public static float CornerProbe = 0.46f;            // shimmying into a wall this close ahead turns the inside corner onto it
    public static float CornerTime = 0.32f;          // seconds a corner turn takes

    // ---------- Climbing: steps and leaps between holds (Game/PlayerTraversal.cs; ClimbConfig) ----------
    public static float StepMin = 0.43f;          // a hold this far above / below is climbed to without a jump...
    public static float StepMax = 1.07f;             // ...up to this
    public static float StepTime = 0.55f;     // ...taking this long up / down
    public static float StepDownTime = 0.5f;         // ...a step down
    public static float StepSideMin = 0.46f;   // a hold this far to the side (past the end of this one)...
    public static float StepSideMax = 1.0f;          // ...up to this
    public static float StepSideRise = 0.36f;// ...and up to this much higher or lower is stepped across to
    public static float StepSideTime = 0.52f;        // ...taking this long
    public static float WallClimbRate = 1.8f;          // a hold right above or below within one wall_climb cycle (0.998 m) is climbed to hand over hand, the clip this much faster...
    public static float WallClimbStretch = 1.35f;      // ...its climb stretched or squashed to the gap by up to this (0.74-1.35 m)
    public static float AutoLeapTime = 0.35f;           // reaching toward a hold further off this long leaps to it on its own
    public static float JumpUpMin = 0.43f;    // jump + up: a hold this far above
    public static float JumpUpReach = 1.86f;         // ...up to this
    public static float LeapDownMin = 0.43f; // jump + down: a hold this far below
    public static float LeapDownReach = 1.96f;       // ...up to this
    public static float SideJumpMin = 0.64f;  // jump + sideways: a hold this far along the wall...
    public static float SideJumpReach = 2.5f;        // ...up to this
    public static float SideJumpRise = 0.93f; // ...up to this much higher or lower
    public static float SideJumpDrop = 0.93f;        // ...or lower
    public static float SideJumpShimmyFirst = 0.71f;    // a ledge carrying on this far the way you push is shimmied, not leapt off
    public static float CornerLeapReach = 2.5f;      // round a corner onto the next face: hands this far apart going round it (along, then across)
    public static float CornerLeapView = 0.8f;       // hanging with a hold round an outside corner, the camera turns this much toward it (0.8: ~39 deg)
    public static float LeapMinDistance = 0.54f;        // closer holds are shimmied or stepped to
    public static float LeapAimCone = 60f;              // degrees off the stick a hold can be and still be leapt to
    public static float LeapAimWeight = 3f;             // how much being off the stick counts against a hold (0 = nearest wins)
    public static float LeapGravity = 13.6f;            // m/s²: a leap is a real jump under this, landing on the hold
    public static float LeapPush = 0.07f;               // seconds the push off the hold takes to reach full speed
    public static float LeapHopPerMeter = 0.1f;         // a leap rises this much per meter it goes sideways...
    public static float LeapHopMin = 0.09f;     // ...at least / at most this (m)
    public static float LeapHopMax = 0.57f;          // ...at most this
    public static float LeapUpOvershoot = 0.02f;        // leaping up tops out this far over the hold, so the hands meet it as you stop rising
    public static float LeapAnticipation = 0.14f;       // the wind-up before a leap leaves the wall...
    public static float LeapLoad = 0.07f;               // ...loading this far the other way first
    public static float ChainDelay = 0.08f;             // jump held: the next leap goes once the hands have held this long
    public static float FastShimmy = 2f;                // jump held: shimmy this much faster...
    public static float FastClimb = 1.35f;              // ...and every climbing move plays this much faster
    public static float EjectReach = 4.64f;             // jump + away: a hold this far behind you, facing you, is leapt to (turning round)...
    public static float EjectOut = 7.86f;           // ...otherwise you kick off the wall: out and up (m/s; about 1.3 m high)
    public static float EjectUp = 7.6f;              // ...and up (m/s; about 1.3 m high)
    public static float EjectAnticipation = 0.12f;      // the crouch against the wall before a kick-off
    public static float EjectCarryTime = 0.45f;         // the kick-off's arc is fixed (no steering) for this long

    // ---------- Traversal: pipes, ladders, swing bars and ropes ----------
    public static float LeapLockTime = 0.45f;          // after a jump off a pipe or swing the arc is fixed (no steering) for this long
    public static float PoleSideJump = 7.1f;  // jump + sideways off a pipe or ladder (m/s); + away kicks off (EjectOut)
    public static float PoleSideJumpUp = 6f;         // ...and up
    public static float PoleGap = 0.05f;               // body to pipe / ladder
    public static float LadderClimbSpeed = 0.78f;      // up or down a ladder (m/s): the ladder_climb clip at 1.8x its 0.432
    public static float PipeClimbSpeed = 0.9f;         // up a pipe (m/s): the pipe_climb clip at 1.8x its 0.5
    public static float PoleSlideSpeed = 2.5f;         // down a pipe (a slide)
    public static float LadderRung = 0.258f;           // rung to rung (ladder_climb: the feet step half its 0.516 m a cycle)
    public static float LadderAnkleOverRung = 0.09f;   // a foot on a rung has its ankle this far over it
    public static float PoleHopVelocity = 7f;          // jump with no direction on a pipe: a quick hop up it
    public static float SwingGrabReach = 0.6f;         // hands this close to a bar or rope grab it
    public static float RopeSwingClipFrom = 0.15f;     // a rope swinging this far (radians, its sweep) plays rope_swing; less, rope_hang
    public static float SwingBodyLength = 1.1f;        // from the hands to the body's middle (the pendulum's weight)
    public static float SwingPump = 5f;                // how hard holding a direction builds up the swing
    public static float SwingDamping = 0.25f;
    public static float SwingMaxAngle = 1.25f;         // radians (about 70 degrees)
    public static float SwingLaunchForward = 2.5f;     // jumping off a swing: extra push forward...
    public static float SwingLaunchUp = 4.5f;          // ...and up, on top of the swing's own speed
    public static float SwingRegrabCooldown = 0.5f;

    // ---------- Crumbling and collapses (scripted climbing moments) ----------
    public static float CrumbleAfterDelay = 0.25f;      // "after": falls this long after the player leaves it
    public static float CrumbleHoldDelay = 1.2f;        // "hold": shakes this long once the player is on it, then falls
    public static float CollapseWarning = 0.6f;         // a collapse group rumbles this long before the first piece goes
    public static float CollapseStagger = 0.14f;        // then a piece falls every this many seconds (top first)
    public static float CrumbleGravity = -22f;
    public static float CrumbleShake = 0.06f;           // how far a shaking piece jitters (meters)
    public static int MaxDebris = 260;                  // rubble pieces lying around at most

    // ---------- Ledge lips (the stone edge sticking out of a climbable wall that you hang from) ----------
    public static float LipDepth = 0.3f;        // how far a lip sticks out of its wall
    public static float LipHeight = 0.25f;
    public static float LipSpacing = 1.5f;      // tall climbable walls get a row of lips this far apart (one hop)
    public static float LipClearBelow = 2.0f;   // a lip needs this much open air under it, so it's never at chest height
    public static float LipMinLength = 0.9f;    // shorter bits of open face don't get a lip
    public static float LipPreference = 0.3f;   // a lip wins over the bare wall top when both are in reach

    // ---------- Camera ----------
    public static float CameraFov = 65f;                // degrees of view while exploring (the Roblox game's)
    public static float CameraDistance = 3.21f;         // behind the upper chest at level pitch (Roblox 9 studs); looking down pulls back, up draws in (ThirdPersonCamera.FollowCurve)
    public static float CameraMinDistance = 1.2f;
    public static float CameraMaxDistance = 9f;
    public static float CameraFocusHeight = 1.6f;       // orbit point: the upper chest
    public static float CameraFollowShoulder = 0.4f;    // m right of centre while exploring: he stands a little left, room ahead (0.107, the Roblox game's, nearly centred him)
    public static float ShoulderSwapFrequency = 9f;     // X swaps shoulder; how quickly the view slides across
    // Cover (Game/PlayerCover.cs) and its camera
    public static float CoverReach = 1.29f;             // how far ahead C looks for cover (3.6 studs)
    public static float CoverStandOff = 0.45f;          // feet this far out from the face (1.25 studs)
    public static float CoverMinTop = 0.43f;            // cover's top this far above the feet at least (waist high)...
    public static float CoverMaxTop = 2.21f;            // ...and at most (never the side of a building)
    public static float CoverSlideSpeed = 0.79f;        // A / D along it with no drawn body (FullBody.StrafeMade; drawn, the side-step clip moves him: PlayerCover)
    public static float CoverExitHold = 0.22f;          // holding away from it this long steps out
    public static float CoverCameraDistance = 2f;
    public static float CoverCameraHeight = 0.5f;       // lifted over the top...
    public static float CoverCameraPitch = 0.14f;       // ...and tipped down (8 degrees)
    public static float CoverCameraShoulder = 0.64f;
    public static float CoverFov = 66f;
    public static float ClimbFov = 70f;                 // climbing pulls back and widens to read the wall
    public static float ClimbCameraExtraDistance = 0.71f;
    public static float CameraFollowSharpness = 20f;    // how tightly the view follows sideways (lower = more lag; 12 felt floaty)
    public static float CameraFollowSharpnessUp = 9f;   // ...and up and down (4.5 left the view drifting after every step and jump)
    // (Not aiming, you turn and run where you press, like GTA; the body locked with its back to the camera, strafing at
    // 5.2 and backing up at 4.3 on the forward jog, went at the user's choice. The camera works like Uncharted's:)
    public static float CameraFollowTurn = 1.1f;        // rad/s at most the view pans with you while the mouse is left alone, by how far across it you run (none running straight at it)
    public static float CameraAutoTurnDelay = 1.2f;     // seconds after you last moved the mouse before the view follows on its own (running, or squaring up while hanging)
    public static float CameraRestPitch = 0.105f;       // the slightly-down angle (6 degrees) the view settles back to while you run with the mouse left alone...
    public static float CameraPitchSettle = 1.2f;       // ...this quickly
    public static float CameraCollisionEaseOut = 2.5f;  // how quickly the view eases back out once a wall behind it is gone...
    public static float CameraCollisionInSpeed = 15f;   // ...and how fast (m/s) it pulls in at most when one comes behind it (a snap read as a cut)
    // A wall squeezing the view: with the mouse left alone it first turns round him toward the side with room, keeping its
    // distance (like a camera operator stepping sideways); where that can't make room (a corner, a doorway, the mouse in
    // use) it pulls in over his head, never so far aside he leaves the picture, and the parts of him in the middle of the view dissolve.
    public static float CameraWallTurnDelay = 0.4f;     // seconds after the mouse last moved before it turns on its own (the soft follow's 1.2 felt late here)
    public static float CameraWallTurnRate = 2.5f;      // rad/s at most (eased; 0.1 m a frame at the usual distance)
    public static float CameraWallTurnAhead = 0.5f;     // s of his speed toward the view it looks further back for a wall, so the turn starts before the pull-in
    public static float CameraCloseLean = 0.8f;        // rad at most the view leans down toward him when a wall holds it right in (0.7 and flatter left him off screen)...
    public static float CameraCloseRise = 0.5f;        // ...and m at most it rises over his head
    public static float CameraBodyFadeWhole = 0.9f;     // parts of him (and his gun) nearer the view than this (m) start dissolving...
    public static float CameraBodyFadeGone = 0.35f;     // ...to the most at this near and nearer...
    public static float CameraBodyFadeMost = 0.7f;      // ...which is mostly see-through, never gone: in a corner he reads as a figure with the room through him (0 = off)
    public static float CameraSprintPullBack = 0.7f;    // meters further back while sprinting
    public static float CameraLookAhead = 0.08f;        // the view leads this many seconds of your running speed (0.14 drifted)...
    public static float CameraLookAheadMax = 0.7f;      // ...at most this far (m)...
    public static float CameraLookAheadSharpness = 5f;  // ...easing in and out this quickly (2.2 was lazy: the view kept sliding after you stopped)
    public static float CameraClimbLift = 0.9f;         // hanging or climbing, the view rises this much (m) to show the next ledge...
    public static float CameraClimbLiftSharpness = 3f;  // ...easing up and back down this quickly
    public static float CameraClimbTurn = 0.8f;         // radians/s the view squares up behind you while hanging
    public static float CameraSprintFov = 5f;           // degrees wider while sprinting (a sense of speed)

    // ---------- Presentation (the film look and the HUD) ----------
    public static readonly bool FilmLook = true;       // vignette, warm grade and grain over the picture
    public static float VignetteStrength = 0.85f;       // 0 = none
    public static float ColorWarmth = 0.6f;             // 0 = neutral, 1 = quite warm
    public static float FilmGrain = 0.35f;              // 0 = none
    public static float TitleCardTime = 4.5f;           // the chapter title when a level starts (seconds)
    public static float AmmoHudLinger = 3f;             // ammo stays on screen this long after the gun was last used
    public static float ControlsHintTime = 9f;          // the key hints the first time you play
    public static float CameraMinPitch = -0.91f;        // look up to 52 degrees (the camera drops in low)...
    public static float CameraMaxPitch = 1.19f;         // ...and down to 68
    public static float MouseSensitivity = 0.0025f;
    public static float MouseAcceleration = 0.35f;      // a fast flick turns up to this much further (0 = none); slow moves are exact...
    public static float MouseAccelerationSpeed = 1500f; // ...fully on at this mouse speed (pixels per second)
    public static float CameraZoomStep = 0.5f;
    public static float CameraCollisionPadding = 0.25f;

    // ---------- Aiming & shooting (per-weapon numbers live in Weapons.cs) ----------
    public static float AimMoveSpeed = 1.15f;           // aiming, without the full-skeleton body (with it, each direction's clip sets the pace: Player.AimStepPace); 2.6 was a run's
    public static float AimTurnSharpness = 25f;
    public static float AimBlendSharpness = 12f;
    public static float AimCameraDistance = 2f;         // the Roblox aim shot: 5.6 studs back...
    public static float AimShoulderOffset = 0.75f;      // ...2.1 studs over the shoulder
    public static float AimFov = 50f;
    public static float AimLookSensitivity = 0.55f;     // look speed while aimed in, as a share of the normal
    public static float AimRecoilMultiplier = 0.6f;    // aiming in steadies the recoil
    public static float MuzzleHeight = 1.35f;          // above the feet
    public static float MuzzleForward = 0.55f;
    public static float MuzzleRight = 0.22f;
    public static float WeaponSwitchDelay = 0.2f;
    public static float GunVisibleAfterShot = 0.6f;    // seconds the gun stays out after hip-firing
    public static float HitMarkerTime = 0.15f;

    // ---------- Player health ----------
    public static float PlayerMaxHealth = 100f;
    public static float PlayerRegenDelay = 4f;         // seconds out of fire before health refills
    public static float PlayerRegenRate = 20f;         // health per second while refilling
    public static float DamageFlashTime = 0.3f;
    public static float DeathRestartTime = 4f;         // seconds on the "you died" screen before the level restarts

    // ---------- Enemy boats (per-level timings live in the level file's "enemyWaves") ----------
    public static float FirstEnemyBoatDelay = 10f;
    public static float EnemyBoatInterval = 120f;      // a new boat every 2 minutes
    public static float EnemyBoardingTime = 120f;      // crew still alive this long after arriving will swim over
    public static int EnemyCrewPerBoat = 3;
    public static float EnemyBoatSpeed = 11f;
    public static float EnemyBoatLeaveTime = 15f;      // seconds an empty boat spends driving off before it's removed
    public static float EnemyBannerTime = 4f;

    // ---------- Enemy movement (per-type stats live in EnemyTypes.cs) ----------
    public static float EnemyRadius = 0.35f;
    public static float EnemyHeight = 1.8f;
    public static float EnemySwimDepth = 1.45f;        // feet this far below the surface: only head and shoulders show
    public static float EnemyJumpTime = 0.7f;          // diving off their boat
    public static float EnemyClimbTime = 1.3f;         // climbing up the hull and over the railing
    public static float EnemyCorpseTime = 4f;

    // ---------- Ragdolls: characters' bodies as jointed physics (Game/Ragdoll.cs, Core/RigidBodies.cs joints) ----------
    public static bool Ragdolls = true;                 // off: the old canned fall when an enemy dies
    public static float RagdollShotImpulse = 45f;       // kg·m/s a killing shot gives the part it hits (a ~75 kg body)
    public static float RagdollHitImpulse = 20f;        // ...and a shot that doesn't kill: the flinch
    public static float RagdollFlinchTime = 0.4f;       // seconds a hit body reacts as physics (hips held, muscles pulling back to the pose)...
    public static float RagdollFlinchBlend = 0.25f;     // ...then blends back into the animation over this long
    public static float RagdollDeathTone = 0.9f;        // a dying body's muscle tone at the moment of death (0 = limp at once)...
    public static float RagdollDeathFade = 1.4f;        // ...fading to limp over this long, arms braced to break the fall
    // Staggering: a hit shoves the character (m/s); its legs step to catch it while the powered body sways. Shoves add up.
    public static float StaggerPerHit = 1.1f;           // m/s of shove from a 20-damage hit (scaled by damage)
    public static float StaggerRecovery = 3.5f;         // how fast the shove dies away (1/s): the steps catch it
    public static float StaggerLean = 0.1f;             // how far the body leans with the shove (m at the head per m/s)
    public static float StaggerFallSpeed = 2.4f;        // a shove past this (or one off an edge) knocks it down as a ragdoll (about 4 rifle hits in a row;
                                                        //   a steady burst levels off near 2.95 m/s, so above that it could never fall)...
    public static float StaggerDownTone = 0.4f;         // ...dazed: this much muscle tone at first, arms out toward the fall...
    public static float StaggerDownFade = 0.8f;         // ...fading to limp over this long...
    public static float StaggerDownTime = 1.6f;         // ...down at least this long (and come to rest) before getting up...
    public static float StaggerGetUpTime = 0.8f;        // ...then back on its feet over this long

    // ---------- Animation clips (Content/Animations/*.glb on the explorer's skeleton: Game/AnimationClips.cs) ----------
    public static bool Clips = true;                    // off: every motion is posed by code, clips or not
    public static bool ClipDemo = false;                // play Content/Animations/Demo instead (the clip_playback scenario's test clip)
    public static float ClipBlendTime = 0.15f;          // seconds a change of motion crossfades over, when a clip is on either side
    public static float ClipIdleArms = 0.5f;            // how much the engine's own arms replace a standing clip's (Mesh2Motion's idle arms hang frozen)
    public static float ClipMoveArms = 0.8f;            // ...and a stride clip's (its arms fly out sideways): the engine's swing in step with the legs
    public static float HandTwist = 0.8f;               // radians free forearms turn about their length, palms to the thighs (the model has no wrist bone; at 0 the backs of the hands faced forward)
    public static float ClipBounce = 0.4f;              // how much of a stride clip's hip bob plays (1 = as made: the jog's hips drop 25 cm a step, up to 5 cm a frame)
    public static int ClipSet = 0;                      // 0: Content/Animations (Mesh2Motion); 1: Animations/CMU (real motion capture) laid over it
    public static float ForearmTwistShare = 0.7f;       // how much of a hand's roll the forearm takes (Game/FullBody.cs; 0 = all at the wrist)
    public static bool ShowSkeleton = false;            // debug: draw the full skeleton over the body, joints coloured by how much of their range they use
    public static bool ShowRawClip = false;             // debug: a blue copy beside him posed as the clips made it (no aiming, IK, grips or clamps)
    public static bool FullSkeleton = true;         // the explorer on a full skeleton playing mocap clips as made, on the ground and in the air (Game/FullBody.cs)
    public static bool ClipAsMade = false;             // play the clips without the foot and elbow corrections (to compare with the source)
    public static float ClipJumpAmount = 0.9f;          // how strongly the jump and landing clips play (1 = as captured; the rest is the engine's calmer pose)

    // ---------- Story: the pilot's plane (its route lives in the level file's "rescuePlane") ----------
    public static float RescueDelay = 6f;              // seconds after the trigger before the plane shows up
    public static float PlaneCruiseSpeed = 45f;
    public static float PlaneMinSpeed = 1.5f;          // creeping speed for the last few meters
    public static float PlaneWaterSnapHeight = 0.6f;   // path points lower than this ride the waves
    public static float PropellerSpeed = 45f;          // radians per second
    public static float SubtitleTime = 5f;             // how long Hud.Say lines stay up
    public static float RocketSpeed = 30f;
    public static float LoadingScreenTime = 4f;        // the stand-in cutscene before the next level


    // ---------- Pickups ----------
    public static float TreasurePickupRadius = 0.9f;

    // Hidden collectible (tiny golden glow on the ground)
    public static int GlintRayCount = 8;
    public static float GlintRayLength = 0.32f;
    public static float GlintRayWidth = 0.012f;
    public static float GlintSpinSpeed = 0.5f;      // radians per second
    public static float GlintInteractRadius = 1.2f; // how close (from the feet) to get the "Press E" prompt
    public static float AmmoPickupRadius = 1.0f;     // walk this close to an ammo box to pick it up
    public static int AmmoPickupAmount = 30;         // rounds added to every weapon
    public static float TriggerPadding = 0.15f;      // touching a thing (not just overlapping it) sets off what it does
    public static float TreasureFoundMessageTime = 3f;

    // ---------- Juice (how hits and big moments feel; see Juice.cs) ----------
    public static float ScreenShake = 1f;              // 0 turns screen shake off, 1 = normal
    public static float ShakeMaxOffset = 0.28f;         // meters the camera moves at full shake
    public static float ShakeRecovery = 1.6f;           // how fast the shake dies down (trauma per second)
    public static float HitStopHit = 2f / 60f;          // the game freezes this long when your shot lands...
    public static float HitStopKill = 5f / 60f;         // ...and this long when it takes an enemy down
    public static float KnockbackSpeed = 3.5f;          // a hit pushes an enemy on deck back this fast
    public static int KillBurstSparks = 22;             // sparks when an enemy goes down
    public static int PickupSparks = 28;                // gold sparks when you pick up treasure...
    public static float PickupZoom = 5f;                // ...the view narrows this many degrees, then eases back...
    public static float PickupHitStop = 4f / 60f;       // ...and the game holds still this long, a beat to savour it

    // ---------- Forgiveness (games cheat in the player's favour) ----------
    public static float ShotForgiveness = 0.18f;        // your shots count if they pass this close to an enemy
    public static float PlayerHurtboxShrink = 0.15f;    // enemy punches must come this much closer than they "should"
    // ---------- Physics props (dynamic boxes: Game/PhysicsProps.cs, Core/RigidBodies.cs) ----------
    public static float PropDensity = 110f;            // kg per cubic meter when a dynamic box gives no mass (a crate of odds and ends)
    public static float PropFriction = 0.6f;           // how much they grip the ground and each other (0 ice .. 1 rubber)
    public static float PropBounce = 0.12f;            // how much they bounce when they land hard (0 none .. 1 all)
    public static float PushSpeed = 1.6f;              // walking into one shoves it along at up to this (m/s)...
    public static float PushForce = 1400f;             // ...with at most this much force (N): heavy ones barely budge
    public static float ShotImpulse = 60f;             // a bullet's knock (kg·m/s): a crate jumps, a boulder doesn't care
    public static float FallBackDamage = 10f;           // falling off / into the sea costs this much health...
    public static bool FallBackCanKill = false;         // ...but never the last of it (true: enough falls in a row kill you)
    public static float FallBackFreeze = 0.35f;         // ...and you're put back on the last safe ground, frozen this long
    public static float SafeGroundTime = 0.25f;         // stand this long on solid, flat ground for it to count as safe
    public static float EnemyShotWindup = 0.45f;        // an enemy's muzzle glints this long before every shot, so you can duck

    // ---------- Debug ----------
    public static bool ShowDebugOnStart = false;
}
