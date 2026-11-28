namespace RelicEngine.Game;

/// <summary>
/// Every tunable number in one place. Systems read from here instead of
/// hard-coding values, so tweaking the feel of the game is a one-file job.
/// </summary>
public static class GameSettings
{
    // ---------- Window ----------
    public const int WindowWidth = 1280;
    public const int WindowHeight = 720;
    public const string WindowTitle = "Relic Engine";
    public const int TargetFps = 144;
    public const float FixedTimestep = 1f / 120f;
    public const bool VSync = true;
    public const bool Msaa = true;

    // ---------- Levels ----------
    public const string LevelFolder = "Content/Levels";
    public const string StartLevel = "boat_level.json";
    public static readonly string[] Levels = { "boat_level.json", "jungle_level.json", "test_level.json" }; // F6 cycles through these
    public const float KillPlaneY = -25f;
    public const float OverboardDepth = 1.0f;         // respawn once your feet sink this far below the water

    // ---------- Ocean & atmosphere ----------
    public const float WaveHeightScale = 1.0f;        // 0 = flat calm, 2 = rough seas
    public const float WaterNearSize = 160f;          // meters of animated water around the origin
    public const int WaterNearResolution = 200;
    public const float WaterFarSize = 3000f;          // flat water out to the horizon
    public const float FogStart = 40f;
    public const float FogEnd = 320f;
    public static readonly System.Numerics.Vector3 SunDirection = new(0.45f, 0.75f, 0.35f);
    public const float SurfaceDetailStrength = 0.9f;  // how strongly photo textures show (0 = flat colors, 1 = full)
    public const float SurfaceBumpStrength = 1.0f;    // how deep their bumps look (0 = flat, 2 = exaggerated)

    // ---------- Player body ----------
    public const float PlayerRadius = 0.35f;
    public const float PlayerHeight = 1.8f;

    // ---------- Movement ----------
    public const float WalkSpeed = 4.5f;
    public const float RunSpeed = 8f;
    public const float GroundAcceleration = 30f;      // speeding up
    public const float GroundDeceleration = 40f;      // slowing down / stopping (a bit quicker than speeding up)
    public const float TurnSpeedSlow = 900f;          // degrees/s the run direction can swing when moving slowly...
    public const float TurnSpeedFast = 380f;          // ...and at full run speed, so fast turns become arcs
    public const float PivotAngle = 130f;             // reversing more sharply than this at speed skids to a stop first
    public const float PivotDeceleration = 55f;
    public const float AirControl = 0.35f;            // fraction of ground acceleration while airborne
    public const float AirDrag = 0.6f;                // m/s² of horizontal speed lost in the air with no input
    public const float RunJumpBoost = 1.08f;          // running jumps carry a little extra speed
    public const float FallGravityMultiplier = 1.35f; // heavier on the way down: snappier arcs, same jump height
    public const float StepHeight = 0.4f;             // low steps are walked up without jumping
    public const float LandingSoftSpeed = 9f;         // landing faster than this (m/s down) staggers you...
    public const float LandingHardSpeed = 18f;        // ...the most at this speed
    public const float LandingMinTime = 0.12f;
    public const float LandingMaxTime = 0.45f;
    public const float LandingSpeedFactor = 0.35f;    // move speed while staggering
    public const float TurnSharpness = 16f;           // how quickly the body turns to face where it's going
    public const float LeanAmount = 0.16f;            // how far the body tips into speeding up / slowing down (meters at the head)
    public const float JumpVelocity = 7.5f;      // ~1.3 m jump height with the gravity below
    public const float Gravity = -22f;
    public const float MaxFallSpeed = -40f;
    public const float GroundStickVelocity = -2f;
    public const float CoyoteTime = 0.12f;       // can still jump this long after walking off an edge
    public const float JumpBufferTime = 0.12f;   // jump pressed this early before landing still counts

    // ---------- Climbing (ledges) ----------
    public const float LedgeGrabMinHeight = 1.0f;      // ledge top relative to feet
    public const float LedgeGrabMaxHeight = 2.3f;
    public const float LedgeGrabReach = 0.65f;         // how far in front of the body we probe
    public const float LedgeGrabMaxUpwardSpeed = 2.5f; // only grab near the top of a jump or when falling
    public const float HangHandHeight = 1.7f;          // hands above feet while hanging
    public const float LedgeEdgeMargin = 0.25f;        // how close to a ledge's end you can shimmy
    public const float ShimmySpeed = 2.2f;
    public const float ShimmyAcceleration = 12f;       // shimmying eases in and out
    public const float GrabSnapTime = 0.12f;           // the body glides into the hang instead of teleporting
    public const float ClimbUpTime = 0.45f;
    public const float ClimbUpInset = 0.15f;           // how far onto the ledge you end up
    public const float LedgeRegrabCooldown = 0.35f;
    public const float LedgeJumpUpVelocity = 8f;       // hop straight up from a hang to the ledge above
    public const float LedgeHopRegrabDelay = 0.1f;

    // ---------- Ledge lips (the stone edge sticking out of a climbable wall that you hang from) ----------
    public const float LipDepth = 0.3f;        // how far a lip sticks out of its wall
    public const float LipHeight = 0.25f;
    public const float LipSpacing = 1.5f;      // tall climbable walls get a row of lips this far apart (one hop)
    public const float LipClearBelow = 2.0f;   // a lip needs this much open air under it, so it's never at chest height
    public const float LipMinLength = 0.9f;    // shorter bits of open face don't get a lip
    public const float LipPreference = 0.3f;   // a lip wins over the bare wall top when both are in reach

    // ---------- Camera ----------
    public const float CameraFov = 60f;
    public const float CameraDistance = 5f;
    public const float CameraMinDistance = 1.2f;
    public const float CameraMaxDistance = 9f;
    public const float CameraFocusHeight = 1.5f;
    public const float CameraMinPitch = -0.35f;
    public const float CameraMaxPitch = 1.25f;
    public const float MouseSensitivity = 0.0025f;
    public const float CameraZoomStep = 0.5f;
    public const float CameraCollisionPadding = 0.25f;

    // ---------- Aiming & shooting (per-weapon numbers live in Weapons.cs) ----------
    public const float AimMoveSpeed = 2.6f;
    public const float AimTurnSharpness = 25f;
    public const float AimBlendSharpness = 12f;
    public const float AimCameraDistance = 2.2f;
    public const float AimShoulderOffset = 0.65f;
    public const float AimFov = 45f;
    public const float AimRecoilMultiplier = 0.6f;    // aiming in steadies the recoil
    public const float MuzzleHeight = 1.35f;          // above the feet
    public const float MuzzleForward = 0.55f;
    public const float MuzzleRight = 0.22f;
    public const float WeaponSwitchDelay = 0.2f;
    public const float GunVisibleAfterShot = 0.6f;    // seconds the gun stays out after hip-firing
    public const float TracerLifetime = 0.06f;
    public const int ImpactSparkCount = 8;
    public const float HitMarkerTime = 0.15f;

    // ---------- Player health ----------
    public const float PlayerMaxHealth = 100f;
    public const float PlayerRegenDelay = 4f;         // seconds out of fire before health refills
    public const float PlayerRegenRate = 20f;         // health per second while refilling
    public const float DamageFlashTime = 0.3f;
    public const float DeathRestartTime = 4f;         // seconds on the "you died" screen before the level restarts

    // ---------- Enemy boats (per-level timings live in the level file's "enemyWaves") ----------
    public const float FirstEnemyBoatDelay = 10f;
    public const float EnemyBoatInterval = 120f;      // a new boat every 2 minutes
    public const float EnemyBoardingTime = 120f;      // crew still alive this long after arriving will swim over
    public const int EnemyCrewPerBoat = 3;
    public const float EnemyBoatSpeed = 11f;
    public const float EnemyBoatLeaveTime = 15f;      // seconds an empty boat spends driving off before it's removed
    public const float EnemyBannerTime = 4f;

    // ---------- Enemy movement (per-type stats live in EnemyTypes.cs) ----------
    public const float EnemyRadius = 0.35f;
    public const float EnemyHeight = 1.8f;
    public const float EnemySwimDepth = 1.45f;        // feet this far below the surface: only head and shoulders show
    public const float EnemyJumpTime = 0.7f;          // diving off their boat
    public const float EnemyClimbTime = 1.3f;         // climbing up the hull and over the railing
    public const float EnemyCorpseTime = 4f;

    // ---------- Story: the pilot's plane (its route lives in the level file's "rescuePlane") ----------
    public const float RescueDelay = 6f;              // seconds after the trigger before the plane shows up
    public const float PlaneCruiseSpeed = 45f;
    public const float PlaneMinSpeed = 1.5f;          // creeping speed for the last few meters
    public const float PlaneWaterSnapHeight = 0.6f;   // path points lower than this ride the waves
    public const float PropellerSpeed = 45f;          // radians per second
    public const float SubtitleTime = 5f;             // how long Hud.Say lines stay up
    public const float RocketSpeed = 30f;
    public const float LoadingScreenTime = 4f;        // the stand-in cutscene before the next level

    // ---------- Targets ----------
    public const float TargetDefaultHealth = 100f;
    public const float TargetRadius = 0.35f;
    public const float TargetHeight = 1.9f;

    // ---------- Pickups ----------
    public const float TreasurePickupRadius = 0.9f;

    // Hidden collectible (tiny golden glow on the ground)
    public const int GlintRayCount = 8;
    public const float GlintRayLength = 0.32f;
    public const float GlintRayWidth = 0.012f;
    public const float GlintSpinSpeed = 0.5f;      // radians per second
    public const float GlintInteractRadius = 1.2f; // how close (from the feet) to get the "Press E" prompt
    public const float AmmoPickupRadius = 1.0f;     // walk this close to an ammo box to pick it up
    public const int AmmoPickupAmount = 30;         // rounds added to every weapon
    public const float TriggerPadding = 0.15f;      // touching a thing (not just overlapping it) sets off what it does
    public const float TreasureFoundMessageTime = 3f;

    // ---------- Juice (how hits and big moments feel; see Juice.cs) ----------
    public static float ScreenShake = 1f;              // 0 turns screen shake off, 1 = normal
    public const float ShakeMaxOffset = 0.28f;         // meters the camera moves at full shake
    public const float ShakeRecovery = 1.6f;           // how fast the shake dies down (trauma per second)
    public const float HitStopHit = 2f / 60f;          // the game freezes this long when your shot lands...
    public const float HitStopKill = 5f / 60f;         // ...and this long when it takes an enemy down
    public const float KnockbackSpeed = 3.5f;          // a hit pushes an enemy on deck back this fast
    public const int KillBurstSparks = 22;             // sparks when an enemy goes down

    // ---------- Forgiveness (games cheat in the player's favour) ----------
    public const float ShotForgiveness = 0.18f;        // your shots count if they pass this close to an enemy
    public const float PlayerHurtboxShrink = 0.15f;    // enemy punches must come this much closer than they "should"
    public const float FallBackDamage = 10f;           // falling off / into the sea costs this much health...
    public const float FallBackFreeze = 0.35f;         // ...and you're put back on the last safe ground, frozen this long
    public const float SafeGroundTime = 0.25f;         // stand this long on solid, flat ground for it to count as safe

    // ---------- Debug ----------
    public const bool ShowDebugOnStart = false;
}
