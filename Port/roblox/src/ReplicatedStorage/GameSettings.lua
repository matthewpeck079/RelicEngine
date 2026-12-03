-- GAME SETTINGS - Bloxcharted
-- The one place to tune the game. Every system reads its main numbers from here (server and client alike), so a value
-- changed here changes it everywhere: movement, the camera, the animations, climbing, the pistol, scripted events.
-- Change a value, press Play, done.
--
-- Who reads what:
--   Movement  -> ShoulderCamera (speeds, turning), Locomotion (what the walk / run animations are tuned for),
--                GameSetup (jump height, gravity, health)
--   Camera    -> ShoulderCamera
--   Climbing  -> ClimbController (via its ClimbConfig)
--   Pistol    -> PistolClient, the Pistol server script, Locomotion (via Weapons.Config)
--   Events    -> ScriptedEvents (Building 4's collapse)
--
-- SHARED BUILDING BLOCKS (ReplicatedStorage.Shared) - use these instead of writing your own copies:
--   Names     every attribute / tag name the systems signal with (Attr.GunState, Tag.Checkpoint...)
--   Net       every RemoteEvent (ReplicatedStorage.Remotes) + server checks: rate limits, input validation
--   Rig       character joint maths and arm IK (gun poses and climbing hands both use it)
--   MathUtil  lerp / approach / wrap / springs / keyframe splines
--   Markers   world positions from marker parts in workspace.Markers (no coordinates typed into scripts)
-- and ReplicatedStorage.Weapons.Registry: every weapon is one entry there.
--
-- How the systems talk to each other while playing (all names in Shared.Names):
--   Climbing, ClimbMode, ClimbPose, HangAim, AimSide   set by ClimbController
--   Weapon, GunState (0 holstered / 1 drawn / 2 aiming), AimDir, HipFire, ShotAt, ReloadAt   set by PistolClient
--   NetGunState, NetAimDir                              the server's copies, so other players see them
--   AimInput, ReticleDot, RecoilImpulse                 on the camera script, read by the gun and climbing scripts
--   Checkpoint                                          set on the player by Checkpoints
--
-- Testing: press F2 in Studio for the dev panel (target dummies, ammo, teleports to checkpoints...).
-- Scale: the avatar is 5 studs tall, about 2.8 studs per metre.
local S = {}

S.Movement = {
	RunSpeed = 17, -- W, or a thumbstick pushed most of the way: Drake's run (~6 m/s at this avatar scale; was 14, felt sluggish)
	WalkSpeed = 5, -- light stick tilt or the Ctrl walk toggle (~1.8 m/s)
	SprintSpeed = 17, -- UNCHARTED 1 has no sprint: the run is the top speed on foot (kept for the shared camera maths)
	TapDistance = 10, -- studs: a tap of the stick carries you at least this far before you stop (not past an edge)
	SprintEnabled = false, -- UNCHARTED 1: no sprint button at all - the stick's travel sets walk / run / top speed
	StickSprint = false, -- and no stick-sprint either: pushing all the way over is simply a run
	StickSprintPush = 0.95, -- how far over counts as all the way (0-1)
	JumpHeight = 3.456, -- studs (the climbing jump assist adds height on top when a ledge is in reach)
	JumpGravity = 60, -- studs/s²: what a jump's arc feels instead of the world's 196.2 - a long, human-scale leap like
	-- Uncharted's (a run carries you about 10 studs, a sprint about 15) instead of a quick hop. A long fall after it
	-- picks up full gravity again.
	JumpFallGravity = 120, -- studs/s²: the way down from a jump's top is quicker than the way up, so the jump lands with
	-- weight instead of floating down (a plain jump is in the air ~0.58 s instead of ~0.68 s; the same height)
	RunJumpBoost = 1, -- a jump leaves the ground at the speed you were running (above 1 it lunges forward faster). A run
	-- carries about 10 studs, a sprint about 13 (ClimbConfig.RunJumpMaxSpeed caps it), and a jump aimed at a ledge
	-- flies at that same speed
	Gravity = 196.2,
	MaxHealth = 100,
	-- UNCHARTED 1 health: there is no bar - the picture drains of colour as you're hit. Leave the firefight alone
	-- for a few seconds and Drake's health climbs back to full (U1's regeneration), the colour bleeding back in.
	HealthRegenDelay = 3.5, -- seconds without taking damage before it starts
	HealthRegenRate = 26, -- health per second once it starts (full from near death in ~4 s)
	-- the roll (Uncharted 1: circle while moving - C or B on a gamepad): a quick shoulder roll along the way you push
	RollDistance = 9, -- studs (~3.2 m) at most - shorter if something's in the way or the ground runs out
	RollTime = 0.72, -- seconds, down and over and back up onto your feet
	MaxSlopeAngle = 40, -- degrees: the steepest ground you can walk up. Uncharted's (Emilia Schatz, 80.lv): walkable ground is
	-- under 35°, and nothing between 30° and 45° is built, so it's never unclear - steeper than this you can't walk up
	-- ...and can't stand on either: you slide down it (Uncharted's character is a capsule the controls drive, and it slides
	-- off what it can't stand on - Christian McIntosh, GDC 2010). Crouched, arms out, picking up speed, the stick steering
	-- you a little across it; at the bottom the run carries on from the slide's speed, off an edge you fly on with it.
	SlideGravity = 60, -- studs/s² pulling you down the slope (the jump's own gravity, so it has the same weight)
	SlideFriction = 0.3, -- how much the ground holds you back (0 = ice): a 45° slope speeds you up at ~30 studs/s²
	SlideMaxSpeed = 26, -- studs/s at most
	SlideSteer = 8, -- studs/s the stick can steer you across the slope
	-- a heavy landing: coming down hard from a big drop, the body soaks it up - you stop dead where you land and can only
	-- get going again as you come back up out of the crouch. (These two are this game's own numbers: Naughty Dog hasn't
	-- published Uncharted's fall heights.) An ordinary jump lands at about 29 studs/s, well under it.
	HeavyLandSpeed = 45, -- studs/s falling: from about a 5-stud (~1.8 m) drop and up
	HeavyLandTime = 0.5, -- seconds to get going again after the hardest landing (a bit less for one just over the line)
	-- vaulting and clambering over low obstacles. Heights are the obstacle's top above your feet; you're about 5.2 tall
	-- (about 2.8 studs to a metre). Any solid part counts - it's never higher than a jump. Uncharted's own numbers
	-- (Naughty Dog lead designer Emilia Schatz, 80.lv): low cover is 0.9-1.25 m, and Nate jumps up to ledges 3.5 m
	-- or less above him; guides: "most objects at knee height Nate will automatically climb up".
	AutoClamberHeight = 2.55, -- up to ~0.9 m (just under low-cover height): just run or walk into it and you go over / onto it
	ClamberHeight = 4.4, -- up to ~1.55 m (low cover and a bit over, chest high): press jump at it
	-- gun drawn at the low ready moves exactly like holstered (RunSpeed, normal turning). These four only apply for the
	-- moment you fire from the hip without aiming: back to the camera at a combat jog
	GunOutSpeed = 13, -- forward (~4.6 m/s)
	GunOutSideSpeed = 11.5,
	GunOutBackSpeed = 9.5,
	GunOutTurnSpeed = 380, -- degrees per second, however fast the camera turns
	-- aiming: a quick aimed strafe, still slower than the gun-out jog (was 4.2)
	AimSpeed = 8, -- (~2.9 m/s)
	AimTurnSpeed = 480, -- deg/s: Drake turns with the reticle but the waist lags, as in U1
}

S.Camera = {
	FOV = 65, -- UNCHARTED 1's exploring lens
	AimFOV = 50, -- and its aim lens
	ClimbFOV = 70,
	Sensitivity = 1.0, -- look speed (mouse, stick and touch)
	AimSensitivity = 0.55, -- look speed while aiming, as a share of Sensitivity
	AimAssist = true, -- snap onto a target when you start aiming (controller / touch only), like Uncharted 4
}

S.Climbing = {
	ClimbableNames = { "rock", "shiny ledge" }, -- ONLY parts with these names can be grabbed
	ShimmySpeed = 1.6, -- studs/s along a ledge
	JumpAssistReach = 11, -- how far ahead a jump looks for a ledge to carry you to
	JumpAssistExtraHeight = 4.6, -- how much higher than a normal jump the assist may lift you
	JumpUpReach = 9.7, -- studs: the highest ledge (its top above your feet) a jump from the ground catches - Uncharted's
	-- 3.5 m (Naughty Dog: "Nathan Drake can jump up to a ledge that is at 3.5m or less above him"); you're 5.07 tall
	RopeRange = 32,
}

S.Rifle = {
	-- the long-gun slot: U1's AK-47. Thirty rounds, full auto, heavy recoil.
	Name = "AK-47",
	MagSize = 30,
	Reserve = 90,
	Damage = { Head = 70, Body = 34, Limb = 22 },
	FireInterval = 0.1,
	Range = 520,
	ReloadTime = 2.2,
	ReloadEmptyTime = 2.55,
	RecoilKick = 2.2,
	RecoilSideways = 0.9,
	HipFireSpread = 4.6,
	MovingSpread = 0.07,
	Auto = true,
}

S.Pistol2 = {
	-- the second sidearm slot (U1's PM-9mm): lighter, quicker, less punch than the CZ
	Name = "PM-9mm",
	MagSize = 12,
	Reserve = 48,
	Damage = { Head = 42, Body = 20, Limb = 14 },
	FireInterval = 0.10,
	Range = 380,
	ReloadTime = 1.3,
	ReloadEmptyTime = 1.55,
	RecoilKick = 1.5,
	RecoilSideways = 0.5,
	HipFireSpread = 2.9,
	MovingSpread = 0.06,
}

S.Pistol = {
	Name = "CZ 75 B",
	MagSize = 16, -- +1 in the chamber when reloading a mag that isn't empty
	Reserve = 64, -- spare rounds on spawn
	Damage = { Head = 55, Body = 26, Limb = 18 },
	FireInterval = 0.12, -- fastest it fires (semi-auto)
	Range = 450,
	ReloadTime = 1.45,
	ReloadEmptyTime = 1.75,
	RecoilKick = 1.9, -- degrees the reticle dot jumps per shot (the camera barely moves)
	RecoilSideways = 0.6,
	HipFireSpread = 2.4, -- degrees of random spread when shooting without aiming
	MovingSpread = 0.05, -- per stud/s while aiming on the move
}

S.Events = {
	Building5Shudder = 1.5, -- seconds Building 5 jolts after you grab one of its ledges before it starts to lean
	Building5Lean = 9.5, -- studs it leans over toward Building 6 (measured at climbing height); more would hit Building 6
	Building5LeanTime = 8, -- seconds the lean takes (eases in and out); the jump is in reach about 6 s in
	Building5Window = 22, -- seconds after the grab until it drops away: your time to get across and jump to the sign
	Building4FallDelay = 5, -- seconds Building 4 teeters with you on it before it goes over by itself
}

S.Foliage = {
	-- plants that bend when anyone walks through them (FoliageController). The rigged kits are in Shared.PropKit
	-- (FernR, GrassR, BroadleafR); each frond / blade group has two bones, the base bends first and the tip follows.
	MaxBend = 62, -- degrees a frond tips over when a body is right on it (each kit scales this with its Bend)
	TipBend = 0.65, -- the tip bone bends this much more on top of the base, so fronds curve instead of hinging
	Stiffness = 55, -- spring pull back to upright (higher = snappier)
	Damping = 7, -- lower = more wobble after you've gone past
	PushHeight = 4, -- studs above a plant's base a body still pushes it (you don't brush ferns from a ledge above)
	WindBend = 3.5, -- degrees the whole clump leans in the breeze (scaled by RootSway)
	RootSway = 0.3, -- how much of WindBend the clump as a whole sways (the blades do most of the moving)
	BladeSway = 7, -- degrees each blade / frond sways on its own, each on its own beat
	BladeFlutter = 0.35, -- a quicker, smaller flutter on top of each blade's sway (fraction of BladeSway)
	BladeSwayRange = 45, -- studs from the camera that blades sway one by one (further out only the clump sways)
	WindSpeed = 1.3, -- sway cycles per second (roughly)
	WindDirection = Vector3.new(1, 0, 0.35), -- which way the breeze blows
	ActiveRange = 70, -- studs from the camera that plants move at all (further ones stay still: nobody can tell)
	FullRateRange = 30, -- inside this they update every frame, outside it every other frame
}

S.Atmosphere = {
	-- life in the air around you in the jungle (JungleAtmosphere, on each player's own screen only). Everything here
	-- follows your camera, so it costs the same wherever you are, and it all stops outside Region or in chapter 2.
	Region = { Min = Vector3.new(3870, -20, -240), Max = Vector3.new(5090, 110, 210) },
	-- inside the temple (the passage and the hall under the hill): no butterflies or fireflies in there; the shafts
	-- have their own dust
	Indoors = {
		{ Min = Vector3.new(4956, -16, 0.2), Max = Vector3.new(5000, 13.5, 11.2) },
		{ Min = Vector3.new(4998, -16, -17), Max = Vector3.new(5045, 3, 29) },
	},
	Puff = "rbxassetid://94287418463283", -- soft round particle (motes, fireflies, mist)
	Motes = { -- dust and pollen hanging in the light shafts
		Rate = 38, Box = Vector3.new(70, 26, 70), Size = 0.16, Lifetime = NumberRange.new(6, 10),
		Color = Color3.fromRGB(255, 238, 196), Brightness = 1.4,
	},
	Fireflies = { -- blinking glow-bugs low over the floor
		Rate = 11, Box = Vector3.new(50, 6, 50), Height = 2.5, Size = 0.22, Lifetime = NumberRange.new(4, 7),
		Color = Color3.fromRGB(206, 255, 110), Brightness = 4,
	},
	Butterflies = {
		Count = 9, -- around you at once
		Range = 32, -- studs from the camera they wander in; further than 1.6x this they flit back in near you
		Speed = 4.5, -- studs a second
		FlapRate = 9, -- wingbeats a second
		Height = NumberRange.new(1.2, 5.5), -- studs above the ground
		Colours = { Color3.fromRGB(40, 112, 255), Color3.fromRGB(255, 150, 40), Color3.fromRGB(250, 236, 110), Color3.fromRGB(70, 210, 160) },
	},
}

S.Debug = {
	-- the Naughty Dog-style performance readout in the top-right corner (developers only: Studio / the owner).
	-- F3 or the dev panel toggles it while playing.
	PerfReadout = true,
	TargetFPS = 60, -- the readout's FPS turns yellow / red below this

	-- debug draw: Uncharted 4 dev-build style wireframe spheres, circles, lines and numbers over the world (F4).
	-- Developers only. Any client script can draw its own with ReplicatedStorage.Shared.DebugDraw.
	DebugDraw = true,
	DrawRange = 90, -- studs: characters, checkpoints, rope anchors
	ClimbDrawRange = 30, -- studs: white edge line on every rock / shiny ledge
	HandReach = 7, -- studs from your chest: magenta grab sphere on the ledge (the ones you could reach next)
	DrawSelf = false, -- draw your own character's sphere and numbers too
	WalkPaths = 8, -- on the ground: directions to test walking in (red = the way you push, green = where you'd really go)
	WalkPathLength = 12, -- studs: how far each walk path is tested
	CharacterAttributes = {}, -- extra character attribute names to print, e.g. an enemy AI's "State" or "Cover"
}

return S
