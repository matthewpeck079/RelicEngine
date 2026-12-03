-- Tunables for Uncharted-style climbing. Distances in studs, times in seconds.
-- The main numbers come from ReplicatedStorage.GameSettings (Settings.Climbing).
local Settings = require(game:GetService("ReplicatedStorage"):WaitForChild("GameSettings"))
local CL = Settings.Climbing
local M = Settings.Movement
return {
	-- what can be climbed -------------------------------------------------------
	-- ONLY parts with these names can be grabbed (case / spaces / underscores ignored):
	--   "rock"        stones sticking out of a wall
	--   "shiny ledge" any ledge meant to be climbed - marked with a white chipped streak over the grab edge
	-- Pipes (tag ClimbPole), ladders (tag ClimbLadder), rope anchors (tag RopeAnchor) and piton walls
	-- (attribute PitonWall) are their own mechanics and keep working through their markers.
	ClimbableNames = CL.ClimbableNames,

	-- ledge detection --------------------------------------------------------
	TopProbeDistances = { 0.6, 1.0, 1.4, 1.8, 2.3 }, -- how far ahead of the body to look for a ledge top
	FaceProbeDrop = 0.3, -- the wall face is checked this far below the top
	LipClearance = 0.6, -- empty space needed above an edge for the hands
	LipDepth = 0.45, -- ...and this deep onto the top (thinner holds are ignored)
	GrabWindowAbove = 0.7, -- reach above the hands while jumping
	GrabWindowBelow = 1.6, -- how far below the hands a ledge can still be caught while falling
	MinLedgeAboveRoot = 0.4,
	RisingExtraBelow = 2.0, -- while jumping up, edges this much lower can be caught (climb straight onto low walls)
	HangOut = 1.05, -- body distance from the wall face
	BodyRadius = 0.8, -- free space the body needs at a hang spot

	-- moving on the wall --------------------------------------------------------
	ShimmySpeed = CL.ShimmySpeed * 0.8, -- average studs/s along a ledge (heavier, more deliberate hand-over-hand)
	ShimmyAccel = 6,
	ShimmyStepsPerStud = 1.4,
	ShimmyStepTolerance = 0.9, -- ledges may step up or down this much while shimmying
	CornerProbe = 1.3,
	CornerTime = 0.32,
	HangFollowRate = 12,
	-- aiming from a hang: which hand holds on is chosen once, from where the camera points, and kept
	HangAimSwitch = 0.35, -- swap hands only when the aim is this far across to the other side (0 = straight out from the wall)
	HangAimSwitchHold = 0.5, -- seconds a hand stays chosen before it can swap again
	HangAimWallClear = 1.0, -- aim hits on (or within this of) the wall you hang from are aimed past, not into
	-- peeking (like Drake / Chloe shooting from a hang): aim toward the wall you hang on (at enemies behind your cover)
	-- and the holding hand slides out along the hold toward the edge you aim past, the arm locks straight up to it and
	-- the body hangs right under it, turned side-on toward the shot so the gun arm reaches out past the edge. Legs hang
	-- loose. Stop aiming and you're back in cover
	PeekForward = 0.3, -- how much the aim has to point at the wall to peek (0 = along it, 1 = straight at it)
	PeekSwitch = 0.1, -- while peeking, the other hand takes over once the aim is this far across to the other side
	PeekSwing = 4, -- degrees the locked holding arm angles out from straight up (the body hangs right under the hand)
	PeekLean = 4, -- degrees the body leans with it (the head stays level and the legs hang straight down)
	PeekTurn = 35, -- extra degrees the body turns side-on toward the shot (on top of the hang-aim pose's own turn)
	PeekReach = 1.2, -- how far the holding hand slides out toward the edge you peek round (as far as the hold goes)
	PeekShoulderOut = 0.6, -- how far out from the edge the holding shoulder hangs: about right under the gripping wrist, so the arm runs straight up
	PeekRate = 5, -- how fast it swings out (1/s)
	GrabTime = 0.14,
	StickThreshold = 0.45,

	-- jumps from a hang ---------------------------------------------------------
	JumpUpMin = 1.2,
	JumpUpReach = 5.2,
	SideJumpMin = 1.8,
	SideJumpReach = 7,
	SideJumpShimmyFirst = 2.0, -- a hold that carries on at least this far the way you're going gets shimmied along, not leapt off
	SideJumpRise = 2.6,
	SideJumpDrop = 2.6,
	MantleTime = 0.8,
	MantleForward = 1.3,
	StandClearance = Vector3.new(1.8, 4.6, 1.8),
	EjectOut = 22, -- kick off the wall (jump while pushing away / down)
	EjectReach = 13, -- a hold this far behind you, facing you, makes pull-back + jump a kick-off to it (not a leap down)
	EjectUp = 38,
	EjectCarryTime = 0.45, -- how long the backward push is held against air control
	RegrabDelay = 0.3,
	DropRegrabDelay = 0.2,
	ShakeOffPush = 6, -- studs/s you're thrown out from the wall when it gives way under you (Attr.LetGo)
	ShakeOffRegrab = 1.2, -- seconds before you can catch anything after that (so not the lower holds of the same wall)
	SameLedgeBlock = 0.6, -- after letting go, the same ledge can't be re-caught for this long
	JumpDebounce = 0.28,

	-- animation -------------------------------------------------------------
	PoseBlendRate = 9, -- how fast the climb animation blends in / out over the normal Animate script
	ShimmyStride = 0.8, -- studs travelled per hand-over-hand cycle (each hand moves once per cycle)
	-- one cycle: leading hand reaches (0-0.25), both hands pull the body along (0.25-0.5), other hand catches up
	-- (0.5-0.75), pull again (0.75-1)
	ShimmyGlide = 0.24, -- body speed while a hand is reaching, as a share of the average (the rest goes into the pulls)
	ShimmyPullLead = 0.12, -- the body follows its target a little late, so its pulls are started this much early
	EdgeMargin = 0.55, -- shimmying stops this far from the end of a ledge so the leading hand stays on it
	LeapAnticipation = 0.14, -- wind-up before a leap leaves the wall: the body loads the other way first...
	LeapLoad = 0.2, -- ...this far (a counter-swing before a leap sideways, a dip before leaping up, a lift before a drop)
	-- leaps (side, up, down, and the kick-off turn to a hold behind) are real jumps: a push off the hold, then free flight
	-- under one constant gravity - slowing on the way up, speeding up on the way down. How high and how long follow from
	-- where the hold is. The hands catch it while the body is still moving: that swings the body round the hands and the
	-- arms give, then it settles
	LeapGravity = 38, -- studs/s² during a leap: a human-scale fall (real life is about 27 at this scale), a little snappier
	LeapPush = 0.07, -- seconds the push off the hold takes to get up to speed
	LeapHopPerStud = 0.1, -- how high a leap rises for each stud it covers sideways: a flat lunge (about 22 degrees)...
	LeapHopMin = 0.25, -- ...at least this (a drop still starts with a little hop up)...
	LeapHopMax = 1.6, -- ...at most this
	LeapUpOvershoot = 0.05, -- leaping up: the jump tops out about this far above the hold (the push adds a little), so the hands meet it as you stop rising
	CatchSwingCarry = 0.85, -- how much of the speed you catch a hold with (from a leap or a jump) swings the body
	CatchDipCarry = 0.8, -- ...and how much of the drop the arms soak up
	SwingMaxSpeed = 16, -- speeds above this count as this much for the catch
	SwingFrequency = 5.2, -- the hanging body's swing (rad/s): about one swing a second
	SwingDamping = 0.26, -- how quickly it settles (0 = forever, 1 = no overshoot)
	SwingMaxRoll = 0.5, -- radians the body swings sideways at most
	SwingMaxOut = 0.3, -- ...away from the wall
	SwingMaxIn = 0.1, -- ...toward the wall (the feet are there)
	DipFrequency = 9, -- the arms giving under a hard catch and pulling back up (rad/s)
	DipDamping = 0.7,
	DipMax = 0.4, -- studs the arms give at most
	ChainDelay = 0.08, -- a jump pressed during a move (mid-leap) happens once the hands have held the next hold this long
	EjectAnticipation = 0.12, -- crouch against the wall before a kick-off

	-- feet on the wall vs. legs dangling ------------------------------------------
	BraceProbeDown = 1.8, -- the wall is looked for this far below the body...
	BraceProbeReach = 1.9, -- ...and this far in front of it; found = feet braced on the wall, not found = free hang
	BraceBlendRate = 8,

	-- short climbs between close holds (stick up / down / sideways, no jump) -------
	StepMin = 1.2,
	StepMax = 3.0,
	StepTime = 0.55,
	StepDownTime = 0.5,
	StepSideMin = 1.3,
	StepSideMax = 2.8,
	StepSideRise = 1.0,
	StepSideTime = 0.52,
	StickHoldTime = 0.18, -- hold up / down this long before climbing (pull-ups onto a top use it too)
	-- holding a direction climbs that way: shimmying, stepping across small gaps, and - once you've reached toward a
	-- hold further off for AutoLeapTime - leaping to it. HOLDING JUMP is the fast way: you leap straight to the next
	-- hold the stick points at (no reaching first), one after another while it's held, and shimmy faster on a long ledge
	AutoLeapTime = 0.35, -- seconds of reaching toward a hold before you leap to it on your own
	FastShimmy = 2, -- shimmy speed while jump is held (times the normal speed)
	FastClimb = 1.35, -- ...and every climbing move (steps, leaps, pull-ups) plays this much faster while it's held
	-- which hold a leap goes to: every climbable part in reach is scored by distance, times a penalty for how far off
	-- the stick's direction it is - so pushing right picks the rock level with you, not the nearer one up and to the side
	LeapAimCone = 60, -- degrees off the stick's direction a hold can be and still be leapt to
	LeapAimWeight = 3, -- how much being off the stick's direction counts against a hold (0 = nearest wins)
	LeapMinDistance = 1.5, -- holds closer than this to your hands are reached by shimmying / stepping, not leaping

	-- jump + down: leap down to a hold below (kick off instead if there isn't one) --
	LeapDownMin = 1.2,
	LeapDownReach = 5.5,

	-- jump assist: jumps from the ground are steered onto a ledge in front ----------
	AssistReach = CL.JumpAssistReach, -- how far ahead to look for a ledge when you jump (across gaps too)
	GroundJumpReach = CL.JumpUpReach, -- the highest ledge a jump from the ground catches (above the feet you jumped from)
	AssistExtraHeight = CL.JumpAssistExtraHeight, -- a jump goes up to this much higher than normal, exactly as high as the raised hands need to reach the edge
	AssistDropMax = 4, -- across a gap, edges this far below you still get a jump that carries you to them
	AssistMaxSpeed = 24,
	JumpGravity = M.JumpGravity, -- a jump's arc (GameSettings.Movement)
	JumpFallGravity = M.JumpFallGravity or M.JumpGravity, -- ...and on its way down (heavier, so it doesn't float)
	JumpHeight = M.JumpHeight, -- how high a jump goes under JumpGravity (the Humanoid's own JumpHeight is scaled to match)
	RunJumpBoost = M.RunJumpBoost, RunJumpMinSpeed = 10, RunJumpMaxSpeed = 22, -- no jump flies faster than this (a sprint eases down to it as it leaves the ground)
	-- in the air a jump keeps the speed it took off with (momentum): letting go doesn't brake it, the stick only nudges it
	JumpAirAccel = 12, -- studs/s²: how hard the stick can steer / slow a jump in the air
	JumpAirDrift = 5, -- studs/s: how fast the stick can drift a standing jump
	JumpPushTime = 0.12, -- seconds: a running jump's push-off lunge builds up over this (not an instant jump in speed)
 -- a running jump's forward lunge (studs/s)
	JumpArcMaxFall = 32, -- falling faster than this (studs/s) after a jump, full gravity takes over again

	-- pipes (tag a part ClimbPole) and ladders (tag a part ClimbLadder) -------------
	PoleGap = 0.95, -- body distance from the pipe surface
	LadderGap = 1.0, -- body distance from the ladder face
	PoleGrabReach = 2.2,
	PoleClimbSpeed = 5,
	PoleDownSpeed = 7,
	PoleTurnSpeed = 2.4, -- radians per second when circling a pipe
	PoleStride = 1.7, -- studs per hand-over-hand cycle on a pipe
	LadderStride = 1.3,
	PoleTopClear = 1.6, -- body stops this far below the top of a pipe / ladder
	PoleBottomClear = 3.1, -- ...and this far above its bottom (standing height)
	PoleHop = 1.8, -- jump + up shins up this far
	PoleSideJump = 20,
	PoleSideJumpUp = 30,

	-- vaulting / clambering on foot (the Vault module) ------------------------------
	-- Low obstacles are hopped over or climbed onto without stopping. Any solid part counts, not only climbables:
	-- nothing here takes you higher than a plain jump would. Heights are the obstacle's top above your feet.
	AutoClamberHeight = M.AutoClamberHeight, -- up to this: just run / walk into it
	ClamberHeight = M.ClamberHeight, -- up to this: press jump at it
	VaultMinHeight = 2.05, -- lower than this the Humanoid simply steps up it
	VaultMaxDepth = 2.4, -- thicker than this you climb onto it instead of going over
	VaultDepthScan = 3.6, -- how far onto the top is looked at
	ClamberMinDepth = 1.1, -- narrower than this there's nowhere to stand on it
	VaultFaceDot = 0.6, -- only fairly head-on (about 53 degrees or less off straight at it)
	VaultKneeProbes = { 0.7, 1.5 }, -- heights (above the feet) looked along for something in front
	VaultReach = 2.4, -- a jump press looks this far ahead of the body centre...
	VaultReachPerSpeed = 0.07, -- ...plus this much per stud/s you're moving
	AutoReachWalk = 1.6, -- running / walking into one: it starts this close to the face at a walk (far enough out that the
	-- humanoid's own step-up can't pop you over a knee-high wall first)...
	AutoReachRun = 2.9, -- ...and this far out at a run (about 1 m), so you don't break stride and the knees are up before the edge
	AutoRunSpeed = 9, -- "at a run": faster than this (studs/s)
	AutoPushTime = 0.12, -- at a walk you push into it this long first (brushing past a low wall doesn't climb it)
	AutoMinPush = 0.35, -- how far the stick has to be pushed toward it
	VaultMinSpeed = 7, VaultMaxSpeed = 24, -- studs/s across: you keep the speed you came in with
	VaultBodyHalf = 0.55, -- the body's half depth (where it is when it's right up against the face)
	VaultClear = 1.8, -- the body centre goes this far above the top on the way over (hips well over it, knees tucked just clear)
	VaultRiseGravity = 150, VaultFallGravity = 150, -- how snappy the hop up and the drop down are (studs/s²)
	VaultLandOut = 1.0, VaultLandOutPerSpeed = 0.04, -- you come down this far past the far side (+ per stud/s)
	VaultMaxDrop = 7, -- the far side may be this much lower than where you started; more, and you vault into a fall
	VaultTilt = 12, VaultLean = 8, -- degrees: the body rolls a little onto the planted hand and pitches forward over it
	-- (Uncharted 4's vault leans over the hand with the knees tucked - not a seated lean-back)
	VaultSpeedMemory = 30, -- studs/s²: how quickly the speed you were running at is forgotten (a vault right after you slow keeps it)
	VaultHandOut = 0.5, -- the planted hand goes this far out to the side of the body's line
	ClamberFootIn = 0.95, ClamberFootOut = 0.35, ClamberFootLift = 0.9, -- clamber: where the right foot plants on the top
	-- (past the edge, out to the side) and how far above it the foot arrives from
	VaultBlendIn = 0.16, VaultBlendOut = 0.2, -- seconds: the run crossfades into a vault / clamber and back out of it
	VaultHandLift = 1.0, -- a planted hand arrives from (and leaves to) this far above its spot
	VaultHandYaw = 75, -- degrees the vault hand's fingers turn in from straight ahead (a speed-vault plant: the body swings past it without folding the wrist back)
	ClamberHandYaw = 20, -- degrees a clamber hand's fingers turn in
	VaultArmMaxRate = 1500, -- degrees/s: during a vault / clamber no arm joint swings faster than this (as a real arm)
	RollDistance = M.RollDistance or 9, RollTime = M.RollTime or 0.72, -- the roll (GameSettings.Movement)
	RollMinDistance = 2.5, -- no roll into a wall: less room than this and the press does nothing
	WallKeepReach = 3, -- studs ahead a wall is looked for, to keep the hands and feet out of it on foot...
	WallKeepGap = 0.04, -- ...and how far off its face they stay
	RollBlendIn = 0.17, -- seconds from the run into the roll's tuck (a vault's is VaultBlendIn)
	-- sliding down ground too steep to stand on (GameSettings.Movement)
	SlideGravity = M.SlideGravity or 60, SlideFriction = M.SlideFriction or 0.3, SlideMaxSpeed = M.SlideMaxSpeed or 26,
	SlideSteer = M.SlideSteer or 8,
	SlideSteerAccel = 30, -- studs/s² the stick changes your speed across the slope
	SlideGrace = 0.12, -- seconds the slope can go missing under you (a seam, a bump) before the slide ends
	SlideWallY = 0.26, -- steeper than ~75° is a wall, not a slope: no sliding on it
	SlideCrouch = 0.4, -- studs the body comes down (the Humanoid's HipHeight) - knees bent, low
	SlideFootReach = 1.2, -- studs a foot may be moved to plant it on the slope
	SlideFootTilt = 100, -- degrees a shoe may be turned about the ankle (off the clip's) to lie along the slope (a safety limit)
	SlideBlend = 0, -- seconds the body crossfades into the slide (0: the legs' rate cap below eases it in instead)
	SlideFootAhead = 0, -- studs further down the slope the shoes go on the steepest slopes (from 40° to 60°+)
	SlideHoldRate = 10, -- 1/s: how quickly a drift off the slide's height over the slope is taken back...
	SlideHoldMax = 12, -- ...at most this fast (studs/s)
	SlideEndAhead = 1.0, -- studs: the slide hands over to the run once the ground this far ahead is ground you can stand on
	SlideLegMaxRate = 1500, -- degrees/s: while sliding, and going into / out of it, no leg joint swings faster than this...
	SlideLegCapTime = 0.4, -- ...(and for this long, in seconds, after it ends)
	SlideFootTurnRate = 30, -- how quickly (1/s) a planted shoe turns to a change of ground (the slope onto the flat at its foot)
	RollDip = 0.55, -- (unused by the roll now: it's set down on the floor by its lowest point - see Vault.step)
	RollBank = 28, -- degrees the body banks through the roll, so it goes over the right shoulder
	RollContactGap = 0.02, -- studs between the floor and whatever part of you is touching it as you roll
	VaultKeepOut = 0.04, -- studs: during a vault / clamber a hand or forearm that would go into the thing is kept this far out of it
	HandBendMax = 100, -- degrees a planted hand's wrist can bend back; past that the heel lifts and the hand rocks onto its fingers
	VaultHandUp = 0.3, -- the hand's centre sits this far above the top (palm flat on it, the glove not sunk into it)
	ClamberTimeLow = 0.55, ClamberTimeHigh = 0.92, -- seconds: a just-too-high-to-step one .. a chest-high one
	ClamberBodyHalf = 0.6,
	ClamberPullBelow = 0.75, -- chest high: the hop gets the body centre this far below the top, hands on it
	ClamberHipsOver = 1.4, -- ...then the hips come up over the edge (body centre this far above the top - high enough that the
	-- right knee comes up onto the top, not through the edge)
	ClamberKneeIn = 0.5, ClamberKneel = 0.62, -- kneeling on the top: this far in, body centre at this share of standing
	ClamberStandIn = 1.3, -- you end up standing this far onto the top
	ClamberLean = 45, -- degrees the chest pitches forward over the top as the hips come up (Uncharted's mantle: chest down over the
	-- hands, hips high - so the knee comes up over the edge and the hands can still reach the top)
	ClamberHandSpread = 0.85, ClamberHandIn = 0.55, -- each hand this far out from the body's line -- hands planted wide and well onto the top, so the shoulders pass
	-- over them as you press up (not right through them, which flipped the arms)
	VaultJumpLockMax = 4, -- a jump press that became a vault: no jump until the button's let go (or this long)
	VaultNominalTime = 0.46, ClamberNominalTime = 0.62, -- other players' clients play the clips over this long

	-- rope swing (tag a part RopeAnchor; E / L1 in the air) -------------------------
	RopeRange = CL.RopeRange,
	RopeMinRise = 4, -- the anchor must be at least this far above you
	RopeMinLength = 5,
	RopeMaxLength = 36,
	RopePumpAccel = 28, -- swing force from the stick
	RopeClimbSpeed = 6, -- R / F (D-pad up / down) climb up and slide down the rope
	RopeGroundClear = 3.5,
	RopeJumpUp = 26,
	RopeJumpForward = 6,
	RopeJumpBoost = 1.1,
	RopeQueueTime = 0.9, -- ROPE pressed on the ground (or a moment early in the air): throw it as soon as you can, for this long
	RopeRegrabDelay = 0.08,

	-- pitons (set attribute PitonWall = true on a part; E / L1 facing it) -----------
	PitonReach = 1.4,
	PitonJumpUp = 46, -- jump up from a hold below a piton wall / off a piton
	PitonSideJump = 16,

	-- crumbling holds (attribute Crumble = seconds it lasts) ------------------------
	CrumbleBlock = 2, -- the part can't be grabbed for this long after it gives way

	-- pulling enemies off ledges (F / X while one stands above your hands) ---------
	TakedownRange = 3.5,
}
