--!strict
-- NAMES: every attribute the systems use to talk to each other, in one place. Scripts write Attr.GunState instead of
-- "GunState", so a typo is an error you see straight away instead of an attribute that silently never matches.
-- Using a name that isn't listed here errors with the name, so add new signals here first.
local Names = {}

local function strict(t: { [string]: string }, what: string): { [string]: string }
	return setmetatable(t, {
		__index = function(_, k)
			error("[Names] unknown " .. what .. " name: " .. tostring(k) .. " (add it to ReplicatedStorage.Shared.Names)", 2)
		end,
	}) :: any
end

Names.Attr = strict({
	-- character: climbing (ClimbController sets them, the server copies the pose for other players)
	Climbing = "Climbing",
	ClimbMode = "ClimbMode",
	ClimbPose = "ClimbPose",
	ClimbPoseDir = "ClimbPoseDir",
	ClimbPoseT = "ClimbPoseT",
	ClimbPoseTo = "ClimbPoseTo", -- the hold a leap / reach is going for (its grip point), so others' hands reach for it
	ClimbPoseToN = "ClimbPoseToN", -- that hold's wall normal
	ClimbFollow = "ClimbFollow",
	HangAim = "HangAim",
	AimSide = "AimSide",
	BeingPulled = "BeingPulled",
	Sliding = "Sliding",
	HeavyLanding = "HeavyLanding", -- until when (os.clock) a heavy landing holds you: no jumping out of it -- sliding down ground too steep to stand on (ClimbController); the run carries the slide's speed on
	-- character: the gun (PistolClient / the Pistol server script; Net* are the server's copies for other players)
	Weapon = "Weapon",
	GunState = "GunState",
	GunHand = "GunHand",
	AimDir = "AimDir",
	HipFire = "HipFire",
	ShotAt = "ShotAt",
	ReloadAt = "ReloadAt",
	ReloadDur = "ReloadDur",
	ReloadEmpty = "ReloadEmpty",
	NetGunState = "NetGunState",
	NetAimDir = "NetAimDir",
	-- player
	Checkpoint = "Checkpoint",
	-- the camera script's (read by the gun and climbing scripts)
	AimInput = "AimInput",
	RecoilImpulse = "RecoilImpulse",
	ReticleBloom = "ReticleBloom",
	ReticleDot = "ReticleDot",
	Shake = "Shake",
	AimBlend = "AimBlend",
	Distance = "Distance",
	CameraPaused = "CameraPaused", -- on the camera script: StoryClient has the camera (title screen, cutscenes)
	CameraKeepView = "CameraKeepView", -- on the camera script: when the story hands it back, keep the old view (pause menu)
	InCutscene = "InCutscene", -- on the player: a cutscene or the title screen is up (inputs to gameplay are ignored)
	-- cover (CoverController)
	InCover = "InCover", -- on the character: planted against a cover surface
	CoverNormal = "CoverNormal", -- on the character: the cover's outward normal (Vector3)
	CoverPart = "CoverPartName", -- on the character: the name of the cover part (diagnostics)
	SetYaw = "SetYaw", -- on the camera script: swing the camera to this yaw (radians) once, when taking cover
	Prompt = "Prompt", -- on the character: the one-line HUD prompt (UnchartedHUD)
	PromptKey = "PromptKey", -- on the character: the key glyph shown before it
	CoverAim = "CoverAim", -- on the character: in cover and aiming over it
	-- world parts (holds, walls, checkpoints, markers)
	Crumble = "Crumble",
	Crumbled = "Crumbled",
	Crumbling = "Crumbling",
	PitonWall = "PitonWall",
	NoClimb = "NoClimb",
	Order = "Order",
	Length = "Length",
	-- gun model parts (slide / magazine animation)
	SlideBack = "SlideBack",
	SlideTravel = "SlideTravel",
	SlideLocked = "SlideLocked",
	Rest = "Rest",
	CycleToken = "CycleToken",
	-- scripted events
	Event = "Event",
	State = "State",
	Beat = "Beat",
	RequireGrounded = "RequireGrounded",
	LetGo = "LetGo", -- on a character: the local climber drops off whatever they hold (set by events, e.g. a building plunging)
	RequireClimbing = "RequireClimbing", -- on an EventTrigger: only goes off when a player inside is hanging from a ledge
	CollapseReason = "CollapseReason",
	-- props (PropKit / PropBuilder): a PropSpot marker says which kit to build there and how big
	Kit = "Kit",
	KitScale = "KitScale",
	Skin = "Skin", -- on a gameplay part: the detail kit PropKit.dress laid over it (the part still does collision / climbing)
	-- saving (Autosave): the chapter a checkpoint belongs to
	Chapter = "Chapter",
	Treasure = "Treasure", -- on a treasure's touch box: its id in Story.Treasures
	Hint = "Hint", -- on a hint zone: its id in Story.Hints
	Bark = "Bark", -- on a banter zone: its id in Story.Barks
	Music = "Music", -- on a music zone: its cue id in Story.Music
	Look = "Look", -- on a look zone: the world point (Vector3) the LOOK button swings the camera to
	LookAt = "LookAt", -- on the camera script: while set (Vector3), the camera swings to look at it (StoryClient's LOOK)
}, "attribute")

-- test hooks (set these on the scripts in Play to drive them; the dev panel uses them too)
Names.Debug = strict({
	DebugAim = "DebugAim",
	DebugSnap = "DebugSnap",
	DebugTurn = "DebugTurn",
	DebugStick = "DebugStick",
	DebugWalk = "DebugWalk",
	DebugDraw = "DebugDraw",
	DebugFire = "DebugFire",
	DebugReload = "DebugReload",
	DebugUse = "DebugUse",
	DebugPull = "DebugPull",
	DebugJump = "DebugJump",
	DebugDrop = "DebugDrop",
	DebugMove = "DebugMove",
	DebugReel = "DebugReel",
	DebugGrip = "DebugGrip",
	DebugAnimSpeed = "DebugAnimSpeed",
	DebugLowHold = "DebugLowHold",
	ForceTouch = "ForceTouch",
	ShowReadout = "ShowReadout", -- on the DevReadout script: the performance readout on / off
	ShowDebugDraw = "ShowDebugDraw", -- on the DevDebugDraw script: the world debug drawing on / off
}, "debug")

-- CollectionService tags
Names.Tag = strict({
	Checkpoint = "Checkpoint", -- course checkpoints (with an Order attribute)
	CourseFinish = "CourseFinish",
	Marker = "Marker", -- workspace.Markers parts
	Target = "Target", -- anything aim assist may snap to (NPCs, dummies)
	ClimbPole = "ClimbPole",
	ClimbLadder = "ClimbLadder",
	RopeAnchor = "RopeAnchor",
	EventTrigger = "EventTrigger", -- scripted-event trigger parts (ScriptedEvents)
	PropSpot = "PropSpot", -- a marker part with a Kit attribute: PropBuilder builds that kit there when the game starts
	Foliage = "Foliage", -- a rigged plant model: FoliageController bends its bones away from anyone walking through
	KillZone = "KillZone", -- touching it kills you (chasms): you come back at your last checkpoint
	ChapterEnd = "ChapterEnd", -- reaching it finishes the chapter in its Chapter attribute (StoryServer)
	Treasure = "Treasure", -- a treasure's touch box (StoryServer picks it up, StoryClient shows the popup)
	HintZone = "HintZone", -- walking into it shows a control hint once (StoryClient)
	BarkZone = "BarkZone", -- walking into it plays that bit of banter once (Rook / Marta on the radio, you keep control)
	MusicZone = "MusicZone", -- walking into it starts that music cue once (the score swells in for a climb or a view)
	LookZone = "LookZone", -- inside it, the LOOK prompt shows: hold it and the camera swings to the zone's Look point
}, "tag")

return Names
