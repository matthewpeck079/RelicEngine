-- Tunables for the Uncharted-style shoulder camera. Distances in studs, angles in degrees.
-- Pitch curves: each row is { pitch, distance, height offset, shoulder offset }.
--   pitch < 0 = looking down, pitch > 0 = looking up. Values are blended smoothly between rows.
-- The main numbers (speeds, field of view, sensitivity, aim assist) come from ReplicatedStorage.GameSettings.
local Settings = require(game:GetService("ReplicatedStorage"):WaitForChild("GameSettings"))
local M, Cam = Settings.Movement, Settings.Camera
return {
	-- general ---------------------------------------------------------------
	PivotHeight = 1.7, -- orbit point above the HumanoidRootPart (upper chest)
	PitchMin = -68, -- Uncharted 1 lets you look well down at your feet but not straight down
	PitchMax = 52, -- and up toward ledges, never past the sky
	DefaultPitch = -6, -- resting angle the traversal camera eases back to
	-- UNCHARTED-STYLE SPEEDS, scaled to the avatar (5 studs tall = a 1.8 m adult, ~2.8 studs per metre):
	-- the thumbstick is the throttle: a light tilt walks, half a push runs, all the way sprints. Keys keep the
	-- discrete walk / run / sprint speeds, because they only ever read as fully pushed.
	WalkSpeed = M.RunSpeed, -- the run (full stick)
	SprintSpeed = M.SprintSpeed,
	SprintEnabled = M.SprintEnabled, -- Uncharted has no sprint button: the stick alone sets the pace
	SprintBlendRate = 5,
	StickSprint = M.StickSprint, -- a thumbstick pushed all the way over (gamepad or on-screen) sprints
	StickSprintPush = M.StickSprintPush, -- how far over counts as all the way (0-1)...
	StickSprintRelease = 0.85, -- ...and the sprint holds until the stick eases back under this
	SprintRampUp = 4, -- per second: about half a second from the run up to a full sprint...
	SprintRampDown = 3.5, -- ...and a little quicker back down
	-- analog throttle: the left stick's distance sets the pace instead of a walk / sprint switch
	AnalogPace = true,
	AnalogDeadzone = 0.10, -- below this the stick doesn't move you at all
	AnalogWalkSpeed = M.WalkSpeed, -- a light tilt: a careful walk (~1.4 m/s)
	AnalogRunSpeed = M.RunSpeed, -- half to three-quarter push: Drake's run (~6.4 m/s)
	AnalogSprintSpeed = M.SprintSpeed, -- all the way: running for your life
	AnalogRunPoint = 0.82, -- stick distance where the run is fully reached
	AnalogSprintPoint = 0.94, -- stick distance where the sprint starts to blend in
	AnalogExponent = 1.25, -- shapes the walk -> run ramp (higher = more of the travel near walking)

	-- exploration / traversal camera: UNCHARTED 1's default shot. Unlike the sequels it is NOT an over-the-shoulder
	-- camera: Drake sits almost dead centre, the boom is ~3.2 m (9 studs at 2.8 studs/m) behind his upper chest at
	-- ~1.6 m, and the lens is wide (65°). Looking down raises and pulls the camera back; looking up drops it in low.
	Follow = {
		Curve = {
			{ -68, 11.6, 1.35, 0.22 },
			{ -35, 10.2, 0.85, 0.26 },
			{ 0, 9.0, 0.15, 0.30 },
			{ 25, 6.4, -0.35, 0.32 },
			{ 52, 4.2, -0.55, 0.30 },
		},
		FOV = Cam.FOV,
		SprintFOV = Cam.FOV + 14, -- the view pulls wide: speed, and a little panic
		SprintExtraDistance = 1.2,
		Sensitivity = Cam.Sensitivity,
		PivotFrequency = 5.4, -- lower = looser "rubber band" on starts/stops
		PivotVerticalFrequency = 3.8, -- softer vertical follow for jumps and stairs
	},

	-- aim camera: UNCHARTED 1's aim shot. The camera snaps in over the right shoulder (~0.75 m = 2.1 studs off
	-- centre) at head height, ~2 m (5.6 studs) back, lens narrowed to 50°, Drake filling the left third. It does not
	-- auto-rotate while aiming and the aim is locked to the reticle.
	Aim = {
		Curve = {
			{ -68, 6.2, 0.30, 2.15 },
			{ 0, 5.6, -0.10, 2.10 },
			{ 52, 4.4, -0.40, 1.95 },
		},
		FOV = Cam.AimFOV,
		Sensitivity = Cam.Sensitivity * Cam.AimSensitivity,
		PivotFrequency = 18,
		PivotVerticalFrequency = 15,
		WalkSpeed = M.AimSpeed, -- aiming: a careful walk (slower than carrying the gun at the low ready)
		TurnRate = 12, -- how fast the character turns to face the aim direction
		MaxTurnSpeed = M.AimTurnSpeed, -- deg/s: the body can't whip round faster than this, however fast the camera turns
		InRate = 9,
		OutRate = 7,
	},

	-- aim assist like Uncharted 4's snap-to-target (gamepad / touch only): starting to aim with someone within the cone
	-- swings the aim onto their chest over a split second; after that the aim is all yours
	AimSnap = {
		Enabled = Cam.AimAssist,
		Cone = 9, -- degrees from the reticle
		Range = 140, -- studs
		Time = 0.22,
		Rate = 22,
	},

	-- gun out (low ready, not aiming): the character keeps his back to the camera and moves at a walk, like a cop
	-- advancing with the gun down. Backing up and side-stepping are slower than walking forward, and he turns at a
	-- human pace instead of snapping round with the camera (the feet step round as he turns).
	Gun = {
		WalkSpeed = M.GunOutSpeed, -- forward, a brisk walk (~2.1 m/s)
		SideSpeed = M.GunOutSideSpeed,
		BackSpeed = M.GunOutBackSpeed,
		TurnRate = 5.5,
		MaxTurnSpeed = M.GunOutTurnSpeed, -- deg/s
	},

	-- cover camera: UNCHARTED 1 lifts the view above the cover and tips it down, so you see Drake's back against
	-- the crate and the ground he's shooting into - never the inside of the crate the camera would otherwise be in.
	Cover = {
		Height = 1.4, -- a little extra pivot height; the cover itself is hidden from your camera, so the boom can
		--             still sit where U1 puts it: behind and a touch above Drake's back
		Distance = 5.6,
		Pitch = -8,
		Shoulder = 1.8,
		FOV = 66,
		Blend = 7,
	},

	-- climbing camera: pulls back and centres so you can read the wall
	Climb = {
		ExtraDistance = 2.0,
		Height = 0.2,
		Shoulder = 0.25,
		FOV = Cam.ClimbFOV,
		Pitch = 4, -- tilts up toward the climb
		AutoFollowDelay = 1.0,
		AutoFollowRate = 1.2,
		PivotVerticalFrequency = 6.5, -- keeps up with leaps between holds
		BlendRate = 4,
	},

	-- collision ---------------------------------------------------------------
	CollisionRadius = 0.55,
	CollisionPadding = 0.1,
	MinDistance = 0.8,
	-- whisker fan { yaw offset, pitch offset, how much of the gap is kept (0 = full pull-in, 1 = ignore) }
	Whiskers = {
		{ 18, 0, 0.6 },
		{ -18, 0, 0.6 },
		{ 36, 0, 0.82 },
		{ -36, 0, 0.82 },
		{ 0, 16, 0.7 },
		{ 0, -16, 0.7 },
	},
	WhiskerRadius = 0.4,
	WhiskerIgnoreNear = 2.2, -- whisker hits closer than this are ignored
	WhiskerInRate = 7, -- easing speed when whiskers pull the camera in
	ReturnRate = 2.4, -- easing speed when the camera pushes back out
	TurnRate = 8, -- how fast the character turns with the camera while standing still (aiming uses Aim.TurnRate)
	MoveTurnRate = 7, -- how fast the character turns to face the way it's moving

	-- auto-follow (traversal only) -----------------------------------------------
	AutoFollowDelay = 1.2, -- seconds without look input before the camera starts drifting
	AutoFollowRamp = 1.0,
	AutoFollowRate = 0.9,
	AutoFollowMaxAngle = 110, -- don't swing round if running back toward the camera
	AutoFollowMinSpeed = 3,
	AutoPitchRate = 0.6,
	LookRate = 3.2, -- how fast the camera swings onto a point of interest while LOOK is held

	-- input -----------------------------------------------------------------
	MouseRadiansPerPixel = 0.0048, -- (all look input is scaled by Settings.Camera.Sensitivity via Follow / Aim)
	StickYawRate = 3.4,
	StickPitchRate = 2.2,
	StickDeadzone = 0.14,
	StickExponent = 1.7,
	StickBoost = 1.6, -- extra turn speed after holding the stick fully over
	TouchRadiansPerPixel = 0.0075,

	-- feel ------------------------------------------------------------------
	LagFeedForward = 0.72, -- 1 = no lag while running steadily, 0 = full spring lag
	MaxHorizontalLag = 3.5,
	MaxVerticalLag = 3,
	FallTrackSpeed = 45, -- once falling faster than this (studs/s, a normal jump lands at ~50) the camera tracks the drop tightly
	FallTrackFrequency = 12,
	MaxLandingSink = 0.5, -- how far the orbit point may dip below the character on a hard landing
	ShoulderSwapFrequency = 9,
	SwayFrequency = 0.35,
	SwayIdle = 0.18, -- degrees
	SwaySprint = 0.9,
	StrideLength = 6.5,
	BobHeight = 0.07,
	BobRoll = 0.35, -- degrees
	LandMinSpeed = 18, -- fall speed (studs/s) before the landing dip kicks in
	LandMaxSpeed = 70,
	LandKick = 7,
	LandPitchKick = 35,
	LandFrequency = 11,
	LandDamping = 0.45,
	FadeStart = 2.6,
	FadeEnd = 1.2,
	FadeMax = 0.85,

	-- reticle (pixels) ----------------------------------------------------------
	ReticleSpread = 9,
	ReticleSpreadPerSpeed = 1.1,
}
