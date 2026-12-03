-- UNCHARTED-STYLE SHOULDER CAMERA (client)
-- Modelled on Naughty Dog's published camera breakdown ("The Cameras of Uncharted 3") and Uncharted 4 framing:
--   * Yaw orbits the player; pitch slides the camera along an arc. Distance, pivot height and shoulder offset are
--     curves keyed by pitch: look down = higher and further back, look up = low and close to the ground.
--   * Collision: a sphere cast along the boom is the hard limit (the camera is never inside geometry), plus a fan of
--     horizontal and vertical "whisker" casts that ease the camera in before an obstacle actually blocks the view.
--   * Critically damped springs smooth the pivot: loose while exploring, tight while aiming.
--   * On foot the character faces the way it's moving; standing still, turning the camera turns it by the same
--     amount (the Locomotion script steps the feet round). Aiming faces where the camera looks.
--   * Aiming blends to a tight over-the-shoulder shot and the FOV narrows.
--   * Small, low-frequency handheld sway, sprint bob and a landing dip are layered on after collision.
-- Controls: mouse / right stick / touch-drag to look  ·  RMB / L2 aim  ·  Q / R3 swap shoulder  ·  Ctrl walk toggle
--   ·  a thumbstick (gamepad or on-screen) pushed all the way over sprints (Shift / L3 / RUN only when
--   CameraConfig.SprintEnabled - off, like Uncharted)
-- Hold Left Alt to free the mouse cursor. Every tunable number lives in the CameraConfig module under this script.

local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local UserInputService = game:GetService("UserInputService")
local GuiService = game:GetService("GuiService")
local ContextActionService = game:GetService("ContextActionService")

local C = require(script:WaitForChild("CameraConfig"))
local TB = require(script.Parent:WaitForChild("TouchButtons")) -- on-screen buttons for phones / tablets
local MoveInput = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MoveInput"))

local player = Players.LocalPlayer
local camera = workspace.CurrentCamera
local gameSettings = UserSettings():GetService("UserGameSettings")

local rad, deg, clamp, exp = math.rad, math.deg, math.clamp, math.exp
local TAU = math.pi * 2

---------------------------------------------------------------- helpers
local MathUtil = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MathUtil"))
local lerp, smoothstep, wrap, approach = MathUtil.lerp, MathUtil.smoothstep, MathUtil.wrap, MathUtil.approach

local critSpring = MathUtil.critSpring

-- under-damped spring for small additive kicks (landing dip)
local function kickSpring(pos, vel, omega, zeta, dt)
	vel += (-2 * zeta * omega * vel - omega * omega * pos) * dt
	return pos + vel * dt, vel
end

-- curve rows are {pitch, distance, height, shoulder}
local function sampleCurve(curve, p)
	if p <= curve[1][1] then
		local r = curve[1]
		return r[2], r[3], r[4]
	end
	for i = 1, #curve - 1 do
		local a, b = curve[i], curve[i + 1]
		if p <= b[1] then
			local t = smoothstep((p - a[1]) / (b[1] - a[1]))
			return lerp(a[2], b[2], t), lerp(a[3], b[3], t), lerp(a[4], b[4], t)
		end
	end
	local r = curve[#curve]
	return r[2], r[3], r[4]
end

---------------------------------------------------------------- state
local character, humanoid, root
local yaw, pitch = 0, rad(C.DefaultPitch)
-- gun recoil: PistolClient sets RecoilImpulse = (pitch rad, yaw rad, shot serial) on this script each shot. The kick
-- climbs in over a few frames; about half the climb settles back a moment after you stop shooting.
local recoilSerial, recoilQP, recoilQY, recoilBack, lastRecoil = 0, 0, 0, 0, -10
local wasAiming, snapPart, snapUntil = false, nil, 0
local snapParams = RaycastParams.new()
snapParams.FilterType = Enum.RaycastFilterType.Exclude
local pivotXZ, pivotXZVel = Vector3.zero, Vector3.zero
local pivotY, pivotYVel = 0, 0
local curDist = 10
local shoulder, shoulderVel, shoulderSide = 1, 0, 1
local aimBlend, sprintBlend, climbBlend, coverBlend = 0, 0, 0, 0
local aimHeld, aimToggled, sprintHeld, sprintToggled = false, false, false, false
local stickSprint, sprintRamp = false, 0 -- thumbstick all the way over / how far into the sprint's speed (0-1)
local lastLookInput = 0
local stickHeld = 0
local touchDelta = Vector2.zero
local lookTouch = nil
local dipY, dipYVel, dipP, dipPVel = 0, 0, 0, 0
local bobPhase = 0
local fallSpeed = 0
local fadeApplied = -1
local faceYaw = nil -- where the character is turning to face on foot
local wasPaused = false -- the story had the camera last frame (title screen / cutscene)

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Exclude
rayParams.RespectCanCollide = true
rayParams.IgnoreWater = true

local function refreshFilter()
	local list = {}
	for _, p in Players:GetPlayers() do
		if p.Character then
			table.insert(list, p.Character)
		end
	end
	rayParams.FilterDescendantsInstances = list
end

---------------------------------------------------------------- HUD (aim reticle)
local gui = Instance.new("ScreenGui")
gui.Name = "ShoulderCameraHUD"
gui.ResetOnSpawn = false
gui.IgnoreGuiInset = true
gui.DisplayOrder = 5
gui.Parent = player:WaitForChild("PlayerGui")

local reticle = Instance.new("Frame")
reticle.Name = "Reticle"
reticle.AnchorPoint = Vector2.new(0.5, 0.5)
reticle.Position = UDim2.fromScale(0.5, 0.5)
reticle.Size = UDim2.fromOffset(80, 80)
reticle.BackgroundTransparency = 1
reticle.Parent = gui

local strokes = {}
local function reticlePiece(size)
	local f = Instance.new("Frame")
	f.AnchorPoint = Vector2.new(0.5, 0.5)
	f.Position = UDim2.fromScale(0.5, 0.5)
	f.Size = size
	f.BorderSizePixel = 0
	f.BackgroundColor3 = Color3.new(1, 1, 1)
	f.BackgroundTransparency = 1
	local s = Instance.new("UIStroke")
	s.Color = Color3.new(0, 0, 0)
	s.Thickness = 1
	s.Transparency = 1
	s.Parent = f
	table.insert(strokes, s)
	f.Parent = reticle
	return f
end

-- UNCHARTED 1's aim reticle: a thin white ring with a centre dot and four short ticks at the cardinal points.
-- The ring is fixed; the ticks spread a little with movement / recoil bloom, exactly the read U1 gives you.
local dot = reticlePiece(UDim2.fromOffset(3, 3))
local dotCorner = Instance.new("UICorner")
dotCorner.CornerRadius = UDim.new(1, 0)
dotCorner.Parent = dot
local ring = reticlePiece(UDim2.fromOffset(46, 46))
ring.BackgroundTransparency = 1
local ringCorner = Instance.new("UICorner")
ringCorner.CornerRadius = UDim.new(1, 0)
ringCorner.Parent = ring
local ringStroke = Instance.new("UIStroke")
ringStroke.Color = Color3.new(1, 1, 1)
ringStroke.Thickness = 1.2
ringStroke.Transparency = 1
ringStroke.Parent = ring
local ticks = {}
for _, d in { Vector2.new(0, -1), Vector2.new(0, 1), Vector2.new(-1, 0), Vector2.new(1, 0) } do
	local f = reticlePiece(if d.X == 0 then UDim2.fromOffset(1, 7) else UDim2.fromOffset(7, 1))
	table.insert(ticks, { frame = f, dir = d })
end

---------------------------------------------------------------- character
local function onCharacter(char)
	character = char
	humanoid = char:WaitForChild("Humanoid")
	root = char:WaitForChild("HumanoidRootPart")
	refreshFilter()
	local _, ry = root.CFrame:ToEulerAnglesYXZ()
	yaw, pitch = ry, rad(C.DefaultPitch)
	pivotXZ, pivotXZVel = Vector3.new(root.Position.X, 0, root.Position.Z), Vector3.zero
	pivotY, pivotYVel = root.Position.Y, 0
	curDist = sampleCurve(C.Follow.Curve, C.DefaultPitch)
	aimToggled, sprintToggled = false, false
	fadeApplied = -1
	fallSpeed = 0
	faceYaw = nil
	humanoid.StateChanged:Connect(function(_, new)
		if new == Enum.HumanoidStateType.Landed then
			local impact = clamp((fallSpeed - C.LandMinSpeed) / (C.LandMaxSpeed - C.LandMinSpeed), 0, 1)
			if impact > 0 then
				dipYVel -= C.LandKick * impact
				dipPVel -= C.LandPitchKick * impact
			end
			fallSpeed = 0
		end
	end)
end

player.CharacterAdded:Connect(onCharacter)
if player.Character then
	task.spawn(onCharacter, player.Character)
end
local function watch(p)
	p.CharacterAdded:Connect(function()
		task.defer(refreshFilter)
	end)
end
for _, p in Players:GetPlayers() do
	if p ~= player then
		watch(p)
	end
end
Players.PlayerAdded:Connect(watch)
Players.PlayerRemoving:Connect(function()
	task.defer(refreshFilter)
end)

---------------------------------------------------------------- input
local Begin, Change = Enum.UserInputState.Begin, Enum.UserInputState.Change
local Touch = Enum.UserInputType.Touch

ContextActionService:BindActionAtPriority("UC_Aim", function(_, state, input)
	if input.UserInputType == Touch then
		if state == Begin then aimToggled = not aimToggled end
	elseif state ~= Change then
		aimHeld = state == Begin
	end
	return Enum.ContextActionResult.Sink
end, false, Enum.ContextActionPriority.High.Value, Enum.UserInputType.MouseButton2, Enum.KeyCode.ButtonL2)

ContextActionService:BindActionAtPriority("UC_Sprint", function(_, state, input)
	if input.UserInputType == Touch or input.KeyCode == Enum.KeyCode.ButtonL3 then
		if state == Begin then sprintToggled = not sprintToggled end
	elseif state ~= Change then
		sprintHeld = state == Begin
	end
	return Enum.ContextActionResult.Sink
end, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.LeftShift, Enum.KeyCode.ButtonL3)

ContextActionService:BindActionAtPriority("UC_Swap", function(_, state)
	if state == Begin then shoulderSide = -shoulderSide end
	return Enum.ContextActionResult.Sink
end, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.Q, Enum.KeyCode.ButtonR3)

-- touch: aim and run are toggles, swap flips the shoulder
TB.add("aim", { label = "AIM", slot = 3, onPress = function()
	aimToggled = not aimToggled
end })
TB.add("run", { label = "RUN", slot = 4, onPress = function()
	sprintToggled = not sprintToggled
end })
TB.add("swap", { label = "SWAP", slot = 5, onPress = function()
	shoulderSide = -shoulderSide
end })

-- touch look: any touch that starts on the right of the screen and isn't eaten by UI
UserInputService.InputBegan:Connect(function(input, processed)
	if input.UserInputType == Touch and not processed and not lookTouch and input.Position.X > camera.ViewportSize.X * 0.4 then
		lookTouch = input
	end
end)
UserInputService.InputChanged:Connect(function(input)
	if input == lookTouch then
		touchDelta += Vector2.new(input.Delta.X, input.Delta.Y)
	end
end)
UserInputService.InputEnded:Connect(function(input)
	if input == lookTouch then
		lookTouch = nil
	end
end)

local function readStick()
	if not UserInputService.GamepadEnabled then
		return Vector2.zero
	end
	local ok, states = pcall(UserInputService.GetGamepadState, UserInputService, Enum.UserInputType.Gamepad1)
	if not ok then
		return Vector2.zero
	end
	for _, s in states do
		if s.KeyCode == Enum.KeyCode.Thumbstick2 then
			return Vector2.new(s.Position.X, s.Position.Y)
		end
	end
	return Vector2.zero
end

local function updateMouse()
	if not UserInputService.MouseEnabled then
		return
	end
	-- the cursor is free in menus, while typing, while Left Alt is held, and on touch controls (touch laptops)
	local free = GuiService.MenuIsOpen
		or TB.isTouch()
		or UserInputService:GetFocusedTextBox() ~= nil
		or UserInputService:IsKeyDown(Enum.KeyCode.LeftAlt)
	UserInputService.MouseBehavior = if free then Enum.MouseBehavior.Default else Enum.MouseBehavior.LockCenter
	UserInputService.MouseIconEnabled = free
end

local function setCharacterFade(alpha)
	alpha = math.floor(alpha * 20 + 0.5) / 20
	if alpha == fadeApplied or not character then
		return
	end
	fadeApplied = alpha
	for _, d in character:GetDescendants() do
		if d:IsA("BasePart") or d:IsA("Decal") then
			d.LocalTransparencyModifier = alpha
		end
	end
end

---------------------------------------------------------------- per-frame camera
local function update(dt)
	dt = math.min(dt, 1 / 20)
	camera = workspace.CurrentCamera
	-- the title screen and cutscenes (StoryClient) own the camera and the mouse while this is set
	if script:GetAttribute(Attr.CameraPaused) == true then
		-- hand the character back to the story opaque: the squeeze fade must not follow it into a cutscene
		if fadeApplied ~= 0 then
			setCharacterFade(0)
		end
		wasPaused = true
		return
	end
	if not (root and root.Parent and humanoid) then
		return
	end
	if wasPaused and script:GetAttribute(Attr.CameraKeepView) == true then
		-- handed back from the pause menu: carry on from the view you had
		wasPaused = false
		script:SetAttribute(Attr.CameraKeepView, nil)
	elseif wasPaused then
		-- handed back after a cutscene: start right behind the character, the way it faces (like a fresh spawn)
		wasPaused = false
		local _, ry = root.CFrame:ToEulerAnglesYXZ()
		yaw, pitch = ry, rad(C.DefaultPitch)
		pivotXZ, pivotXZVel = Vector3.new(root.Position.X, 0, root.Position.Z), Vector3.zero
		pivotY, pivotYVel = root.Position.Y, 0
		curDist = sampleCurve(C.Follow.Curve, C.DefaultPitch)
		faceYaw = nil
	end
	camera.CameraType = Enum.CameraType.Scriptable
	updateMouse()

	local now = os.clock()
	-- CoverController asks the camera to look out from behind cover when you plant against it
	local setYaw = script:GetAttribute("SetYaw")
	if type(setYaw) == "number" then
		yaw = setYaw
		script:SetAttribute("SetYaw", nil)
	end
	local alive = humanoid.Health > 0
	local vel = root.AssemblyLinearVelocity
	local flatVel = Vector3.new(vel.X, 0, vel.Z)
	local speed = flatVel.Magnitude
	local moveDir = humanoid.MoveDirection
	local moving = moveDir.Magnitude > 0.1
	local analogMag = if MoveInput.analog() then math.clamp(MoveInput.vector().Magnitude, 0, 1) else nil
	local onGround = humanoid.FloorMaterial ~= Enum.Material.Air
	if not onGround then
		fallSpeed = math.max(fallSpeed, -vel.Y)
	end

	-- modes -------------------------------------------------------------
	local climbing = character ~= nil and character:GetAttribute(Attr.Climbing) == true
	local aimInput = aimHeld or aimToggled or script:GetAttribute("DebugAim") == true
	if script:GetAttribute(Attr.AimInput) ~= aimInput then
		script:SetAttribute(Attr.AimInput, aimInput) -- the climbing script reads this to hang one-handed and aim
	end
	-- while climbing you can only aim from a ledge hang (the climb script sets HangAim when it allows it)
	local hangAim = climbing and character:GetAttribute(Attr.HangAim) == true
	local wantAim = alive and (not climbing or hangAim) and aimInput
	local camFlatFwd = Vector3.new(-math.sin(yaw), 0, -math.cos(yaw))
	if not moving then
		sprintToggled = false
	end
	-- a thumbstick pushed all the way over sprints (from StickSprintPush until it eases back under StickSprintRelease);
	-- keys always read as all the way, so they don't count
	if C.StickSprint and MoveInput.analog() then
		local push = MoveInput.vector().Magnitude
		if push >= C.StickSprintPush then
			stickSprint = true
		elseif push < C.StickSprintRelease then
			stickSprint = false
		end
	else
		stickSprint = false
	end
	-- (the stick sprints whichever way it's pushed; the sprint button, if it's on, not back toward the camera)
	local wantSprint = alive and not wantAim and not climbing and moving
		and ((C.SprintEnabled and (sprintHeld or sprintToggled) and moveDir:Dot(camFlatFwd) > -0.2) or stickSprint)
	if script:GetAttribute("SprintInput") ~= (wantSprint == true) then
		script:SetAttribute("SprintInput", wantSprint == true) -- UnchartedMovement reads this (Shift is sunk here, so it never sees the key)
	end
	aimBlend = approach(aimBlend, if wantAim then 1 else 0, if wantAim then C.Aim.InRate else C.Aim.OutRate, dt)
	sprintBlend = approach(sprintBlend, if wantSprint and speed > 4 then 1 else 0, C.SprintBlendRate, dt)
	climbBlend = approach(climbBlend, if climbing and not wantAim then 1 else 0, C.Climb.BlendRate, dt)
	local inCover = character ~= nil and character:GetAttribute(Attr.InCover) == true
	coverBlend = approach(coverBlend, if inCover and alive and not wantAim then 1 else 0, C.Cover.Blend, dt)
	local aimT, sprintT, climbT = smoothstep(aimBlend), smoothstep(sprintBlend), smoothstep(climbBlend)
	local coverT = smoothstep(coverBlend)

	-- touch buttons: aim on foot or from a ledge hang, run on foot only
	local mode = character and character:GetAttribute(Attr.ClimbMode)
	TB.show("aim", alive and (not climbing or mode == "ledge"))
	TB.setActive("aim", aimToggled)
	TB.show("run", alive and not climbing and C.SprintEnabled == true)
	TB.setActive("run", sprintToggled)
	TB.show("swap", alive)
	if climbing and mode ~= "ledge" then
		aimToggled = false
	end

	-- gun up: aiming or firing from the hip (PistolClient's GunState 2). Drawn at the low ready (1) moves exactly like
	-- holstered: same speeds, same turning; only aiming slows you and turns your back to the camera
	local gunAimed = alive and not climbing and character ~= nil and (character:GetAttribute(Attr.GunState) or 0) >= 2
	if wantAim or gunAimed or climbing or not alive then
		sprintRamp = 0
	else
		sprintRamp = approach(sprintRamp, if wantSprint then 1 else 0, if wantSprint then C.SprintRampUp else C.SprintRampDown, dt)
	end
	local targetSpeed
	if wantAim then
		targetSpeed = C.Aim.WalkSpeed
	elseif gunAimed then
		-- a walk, slower backing up or side-stepping than going forward
		local fwdness = if moving then moveDir:Dot(camFlatFwd) else 1
		targetSpeed = if fwdness >= 0 then lerp(C.Gun.SideSpeed, C.Gun.WalkSpeed, fwdness) else lerp(C.Gun.SideSpeed, C.Gun.BackSpeed, -fwdness)
		targetSpeed = math.floor(targetSpeed * 10 + 0.5) / 10
	elseif C.AnalogPace and analogMag then
		-- Uncharted's throttle: the stick's distance sets the pace, so you can walk up to a ledge or break into
		-- a run without changing buttons. The sprint blend above still drives the camera and animation.
		local t = clamp((analogMag - C.AnalogDeadzone) / (C.AnalogRunPoint - C.AnalogDeadzone), 0, 1)
		targetSpeed = lerp(C.AnalogWalkSpeed, C.AnalogRunSpeed, t ^ C.AnalogExponent)
		if analogMag > C.AnalogSprintPoint then
			local s = smoothstep(clamp((analogMag - C.AnalogSprintPoint) / (1 - C.AnalogSprintPoint), 0, 1))
			targetSpeed = lerp(targetSpeed, C.AnalogSprintSpeed, s)
		end
	else
		-- into a sprint and back out of it over a moment, not in one step
		targetSpeed = lerp(C.WalkSpeed, C.SprintSpeed, sprintRamp)
	end
	-- UnchartedMovement, when it runs, sets the speed and turns the body itself: don't fight it for either
	local external = character ~= nil and character:GetAttribute("ExternalMovement") == true
	if humanoid.WalkSpeed ~= targetSpeed and not external then
		humanoid.WalkSpeed = targetSpeed
	end
	-- on foot this script turns the character itself (see "facing" below) - not while a vault / clamber moves the body
	-- (the Humanoid platform-stands for it)
	local onFoot = alive and not climbing and not humanoid.Sit and not humanoid.PlatformStand
	local strafe = onFoot and (wantAim or aimBlend > 0.3 or gunAimed) -- aiming or firing: back to the camera
	if humanoid.AutoRotate == onFoot then
		humanoid.AutoRotate = not onFoot
	end

	-- look input ----------------------------------------------------------
	local sens = lerp(C.Follow.Sensitivity, C.Aim.Sensitivity, aimT)
	local dYaw, dPitch = 0, 0
	if UserInputService.MouseBehavior == Enum.MouseBehavior.LockCenter then
		local md = UserInputService:GetMouseDelta()
		local ms = gameSettings.MouseSensitivity
		if not ms or ms <= 0 then ms = 1 end
		local k = C.MouseRadiansPerPixel * ms * sens
		dYaw -= md.X * k
		dPitch -= md.Y * k
	end
	local stick = readStick()
	local mag = stick.Magnitude
	if mag > C.StickDeadzone then
		local m = ((mag - C.StickDeadzone) / (1 - C.StickDeadzone)) ^ C.StickExponent
		stickHeld = if mag > 0.92 then stickHeld + dt else 0
		local boost = 1 + clamp((stickHeld - 0.25) / 0.45, 0, 1) * (C.StickBoost - 1)
		local dir = stick.Unit
		dYaw -= dir.X * m * C.StickYawRate * boost * sens * dt
		dPitch += dir.Y * m * C.StickPitchRate * sens * dt
	else
		stickHeld = 0
	end
	if touchDelta.Magnitude > 0 then
		dYaw -= touchDelta.X * C.TouchRadiansPerPixel * sens
		dPitch -= touchDelta.Y * C.TouchRadiansPerPixel * sens
		touchDelta = Vector2.zero
	end
	-- testing hook: the DebugTurn attribute (radians per second) turns the camera as if the stick were held
	local debugTurn = script:GetAttribute("DebugTurn")
	if type(debugTurn) == "number" then
		dYaw += debugTurn * dt
	end
	local debugPitch = script:GetAttribute("DebugPitch") -- radians per second, + looks up
	if type(debugPitch) == "number" then
		dPitch += debugPitch * dt
	end
	local imp = script:GetAttribute(Attr.RecoilImpulse)
	if typeof(imp) == "Vector3" and imp.Z ~= recoilSerial then
		recoilSerial = imp.Z
		recoilQP += imp.X
		recoilQY += imp.Y
		lastRecoil = now
	end
	if recoilQP ~= 0 or recoilQY ~= 0 then
		local k = 1 - exp(-32 * dt)
		local ap, ay = recoilQP * k, recoilQY * k
		recoilQP -= ap
		recoilQY -= ay
		if math.abs(recoilQP) < 1e-5 then recoilQP = 0 end
		if math.abs(recoilQY) < 1e-5 then recoilQY = 0 end
		dPitch += ap
		dYaw += ay
		recoilBack += ap -- the camera always settles all the way back: the recoil lives in the reticle dot
	end
	if recoilBack > 1e-5 and now - lastRecoil > 0.05 then
		local back = recoilBack * (1 - exp(-14 * dt))
		recoilBack -= back
		pitch -= back
	end
	if math.abs(dYaw) + math.abs(dPitch) > 1e-5 then
		lastLookInput = now
	end
	yaw = wrap(yaw + dYaw)
	pitch = clamp(pitch + dPitch, rad(C.PitchMin), rad(C.PitchMax))
	-- aim assist (gamepad / touch only): starting to aim with someone near the reticle swings the aim onto them
	if wantAim and not wasAiming and C.AimSnap.Enabled then
		local it = UserInputService:GetLastInputType()
		local pad = it == Enum.UserInputType.Touch or string.find(it.Name, "Gamepad", 1, true) ~= nil
		if pad or script:GetAttribute("DebugSnap") == true then
			local from = camera.CFrame.Position
			local look = camera.CFrame.LookVector
			local best, bestAng = nil, math.rad(C.AimSnap.Cone)
			local function consider(model)
				local hum = model:FindFirstChildOfClass("Humanoid")
				local part = model:FindFirstChild("UpperTorso") or model:FindFirstChild("Torso") or model:FindFirstChild("HumanoidRootPart")
				if hum and part and hum.Health > 0 and model ~= character then
					local d = part.Position - from
					if d.Magnitude < C.AimSnap.Range then
						local a = math.acos(math.clamp(d.Unit:Dot(look), -1, 1))
						if a < bestAng then
							local hit = workspace:Raycast(from, d, snapParams)
							if not hit or hit.Instance:IsDescendantOf(model) then
								best, bestAng = part, a
							end
						end
					end
				end
			end
			snapParams.FilterDescendantsInstances = { character, workspace:FindFirstChild("LocalDebris") }
			for _, m in workspace:GetChildren() do
				if m:IsA("Model") then
					consider(m)
				end
			end
			for _, m in game:GetService("CollectionService"):GetTagged("Target") do
				if m:IsA("Model") and m.Parent ~= workspace then
					consider(m)
				end
			end
			if best then
				snapPart, snapUntil = best, now + C.AimSnap.Time
			end
		end
	end
	wasAiming = wantAim
	if snapPart and now < snapUntil and wantAim and snapPart.Parent then
		local d = (snapPart.Position - camera.CFrame.Position).Unit
		local k = 1 - exp(-C.AimSnap.Rate * dt)
		yaw = wrap(yaw + wrap(math.atan2(-d.X, -d.Z) - yaw) * k)
		pitch = clamp(pitch + (math.asin(math.clamp(d.Y, -1, 1)) - pitch) * k, rad(C.PitchMin), rad(C.PitchMax))
	else
		snapPart = nil
	end
	-- LOOK (StoryClient sets LookAt while you hold it in a point-of-interest zone): swing the view onto the point
	local lookAt = script:GetAttribute(Attr.LookAt)
	if typeof(lookAt) == "Vector3" and alive and not wantAim then
		local d = lookAt - camera.CFrame.Position
		if d.Magnitude > 1 then
			d = d.Unit
			local k = 1 - exp(-C.LookRate * dt)
			yaw = wrap(yaw + wrap(math.atan2(-d.X, -d.Z) - yaw) * k)
			pitch = clamp(pitch + (math.asin(math.clamp(d.Y, -1, 1)) - pitch) * k, rad(C.PitchMin), rad(C.PitchMax))
			lastLookInput = now -- auto-follow waits until you let go
		end
	end

	-- traversal auto-follow: drift behind the direction of travel (never while aiming)
	local idle = now - lastLookInput
	if climbing and alive then
		-- on the wall: settle behind the character and tilt up toward the climb (not while aiming or swinging on a rope)
		if not wantAim and character:GetAttribute(Attr.ClimbFollow) ~= false and idle > C.Climb.AutoFollowDelay then
			local ramp = clamp((idle - C.Climb.AutoFollowDelay) / C.AutoFollowRamp, 0, 1)
			local f = root.CFrame.LookVector
			local diff = wrap(math.atan2(-f.X, -f.Z) - yaw)
			yaw = wrap(yaw + diff * (1 - exp(-C.Climb.AutoFollowRate * ramp * dt)))
			pitch = approach(pitch, rad(C.Climb.Pitch), C.AutoPitchRate * 1.5 * ramp, dt)
		end
	elseif not strafe and aimT < 0.05 and alive and moving and speed > C.AutoFollowMinSpeed and idle > C.AutoFollowDelay then
		local ramp = clamp((idle - C.AutoFollowDelay) / C.AutoFollowRamp, 0, 1)
		local desired = math.atan2(-moveDir.X, -moveDir.Z)
		local diff = wrap(desired - yaw)
		if math.abs(diff) < rad(C.AutoFollowMaxAngle) then
			yaw = wrap(yaw + diff * (1 - exp(-C.AutoFollowRate * ramp * dt)))
		end
		pitch = approach(pitch, rad(C.DefaultPitch), C.AutoPitchRate * ramp, dt)
	end

	-- facing: aiming -> where the camera looks; moving -> the way you're going (turning the camera doesn't
	-- swing you round); standing still -> turning the camera turns you by the same amount
	if onFoot and not external then
		local _, ry = root.CFrame:ToEulerAnglesYXZ()
		faceYaw = faceYaw or ry
		local rate
		local maxTurn = math.huge
		if strafe then
			faceYaw = yaw
			if gunAimed and not wantAim then
				rate = lerp(C.Gun.TurnRate, C.Aim.TurnRate, aimT)
				maxTurn = rad(lerp(C.Gun.MaxTurnSpeed, C.Aim.MaxTurnSpeed, aimT))
			else
				rate = lerp(C.TurnRate, C.Aim.TurnRate, aimT)
				maxTurn = rad(C.Aim.MaxTurnSpeed)
			end
		elseif moving then
			faceYaw = math.atan2(-moveDir.X, -moveDir.Z)
			rate = C.MoveTurnRate
		else
			faceYaw = wrap(faceYaw + dYaw)
			rate = C.TurnRate
		end
		local step = wrap(faceYaw - ry) * (1 - exp(-rate * dt))
		step = clamp(step, -maxTurn * dt, maxTurn * dt) -- a person can only turn so fast
		local ny = ry + step
		root.CFrame = CFrame.new(root.Position) * CFrame.Angles(0, ny, 0)
	else
		faceYaw = nil
	end

	-- pivot: critically damped springs with velocity feed-forward ------------
	local wH = lerp(C.Follow.PivotFrequency, C.Aim.PivotFrequency, aimT)
	local wV = lerp(C.Follow.PivotVerticalFrequency, C.Aim.PivotVerticalFrequency, aimT)
	wV = lerp(wV, C.Climb.PivotVerticalFrequency, climbT)
	-- soft on jumps and stairs, but a real drop is tracked tightly so the landing dip reads
	local fallT = if onGround then 0 else clamp((-vel.Y - C.FallTrackSpeed) / C.FallTrackSpeed, 0, 1)
	wV = lerp(wV, math.max(wV, C.FallTrackFrequency), fallT)
	local rp = root.Position
	local rootXZ = Vector3.new(rp.X, 0, rp.Z)
	pivotXZ, pivotXZVel = critSpring(pivotXZ, pivotXZVel, rootXZ + flatVel * (2 / wH) * C.LagFeedForward, wH, dt)
	local lagXZ = pivotXZ - rootXZ
	if lagXZ.Magnitude > C.MaxHorizontalLag then
		pivotXZ = rootXZ + lagXZ.Unit * C.MaxHorizontalLag
	end
	pivotY, pivotYVel = critSpring(pivotY, pivotYVel, rp.Y + math.min(vel.Y, 0) * (2 / wV) * fallT, wV, dt)
	if math.abs(pivotY - rp.Y) > C.MaxVerticalLag then
		pivotY = rp.Y + math.sign(pivotY - rp.Y) * C.MaxVerticalLag
	end
	-- on the ground the pivot may only sink a little below the character (the landing "weight"), never keep falling
	if onGround and pivotY < rp.Y - C.MaxLandingSink then
		pivotY = rp.Y - C.MaxLandingSink
		if pivotYVel < 0 then
			pivotYVel = 0
		end
	end

	-- framing from the pitch curves, blended follow -> aim ---------------------
	local pdeg = deg(pitch)
	local fd, fh, fs = sampleCurve(C.Follow.Curve, pdeg)
	local ad, ah, as = sampleCurve(C.Aim.Curve, pdeg)
	local dist = lerp(fd + C.Follow.SprintExtraDistance * sprintT, ad, aimT)
	local height = C.PivotHeight + lerp(fh, ah, aimT)
	local shoulderX = lerp(fs, as, aimT)
	dist += C.Climb.ExtraDistance * climbT
	height += C.Climb.Height * climbT
	shoulderX = lerp(shoulderX, C.Climb.Shoulder, climbT)
	if coverT > 0.001 then
		dist = lerp(dist, C.Cover.Distance, coverT)
		height += C.Cover.Height * coverT
		shoulderX = lerp(shoulderX, C.Cover.Shoulder, coverT)
	end
	local wantShoulder = if hangAim then (character:GetAttribute(Attr.AimSide) or 1) else shoulderSide
	shoulder, shoulderVel = critSpring(shoulder, shoulderVel, wantShoulder, C.ShoulderSwapFrequency, dt)

	local yawCF = CFrame.Angles(0, yaw, 0)
	local boomPitch = pitch + rad(C.Cover.Pitch) * coverT
	local rot = yawCF * CFrame.Angles(boomPitch, 0, 0)
	local back = -rot.LookVector
	local pivot = Vector3.new(pivotXZ.X, pivotY + height, pivotXZ.Z)

	-- collision ------------------------------------------------------------
	-- in cover the face you're pressed against is hidden on this screen and left out of the camera's casts, so the
	-- boom can sit where U1 puts it (close behind Drake's back) instead of being shoved into his head
	local coverObj = character and character:FindFirstChild("CoverObject")
	if coverObj and coverObj:IsA("ObjectValue") and coverObj.Value then
		local list = { coverObj.Value }
		for _, p in Players:GetPlayers() do
			if p.Character then
				table.insert(list, p.Character)
			end
		end
		rayParams.FilterDescendantsInstances = list
	else
		refreshFilter()
	end
	local r = C.CollisionRadius
	local side = yawCF.RightVector * (shoulderX * shoulder)
	local shoulderPoint = pivot + side
	if side.Magnitude > 0.01 then
		local hit = workspace:Spherecast(pivot, r, side, rayParams)
		if hit then
			shoulderPoint = pivot + side.Unit * math.max(hit.Distance - C.CollisionPadding, 0)
		end
	end

	local hardDist = dist
	local boomHit = workspace:Spherecast(shoulderPoint, r, back * dist, rayParams)
	if boomHit then
		hardDist = math.max(boomHit.Distance - C.CollisionPadding, C.MinDistance)
	end
	if script:GetAttribute("DebugBoom") == true then
		script:SetAttribute("BoomHit", boomHit and boomHit.Instance:GetFullName() or "none")
		script:SetAttribute("BoomFrom", shoulderPoint)
		script:SetAttribute("BoomFilter", #rayParams.FilterDescendantsInstances)
	end

	local softDist = dist
	local whiskerWeight = 1 - aimT
	if whiskerWeight > 0.01 then
		for _, w in C.Whiskers do
			local wp = clamp(pitch + rad(w[2]), rad(C.PitchMin) - 0.3, rad(C.PitchMax) + 0.3)
			local wr = yawCF * CFrame.Angles(0, rad(w[1]), 0) * CFrame.Angles(wp, 0, 0)
			local h = workspace:Spherecast(shoulderPoint, C.WhiskerRadius, -wr.LookVector * dist, rayParams)
			-- hits right beside the character (a wall you're hugging) are the hard cast's job, not the whiskers'
			if h and h.Distance > C.WhiskerIgnoreNear then
				local cand = lerp(dist, h.Distance + (dist - h.Distance) * w[3], whiskerWeight)
				if cand < softDist then
					softDist = cand
				end
			end
		end
	end

	local target = math.min(hardDist, softDist)
	if target < curDist then
		curDist = if hardDist <= softDist then target else approach(curDist, target, C.WhiskerInRate, dt)
	else
		curDist = approach(curDist, target, C.ReturnRate, dt)
	end
	curDist = math.min(curDist, hardDist)
	local camPos = shoulderPoint + back * curDist

	-- additives: small, low-frequency, applied after collision ----------------
	local swayAmp = lerp(C.SwayIdle, C.SwaySprint, sprintT) * (1 - 0.6 * aimT)
	local t = now * C.SwayFrequency
	local sYaw = math.noise(t, 11.3) * swayAmp
	local sPitch = math.noise(t, 47.9) * swayAmp * 0.8
	local sRoll = math.noise(t * 0.7, 83.1) * swayAmp * 1.2
	if onGround then
		bobPhase += speed * dt * math.pi / C.StrideLength
	end
	local bobAmt = clamp(speed / C.WalkSpeed, 0, 1.6) * (if onGround then 1 else 0) * (1 - 0.7 * aimT)
	local bobY = math.sin(bobPhase * 2) * C.BobHeight * bobAmt * (0.35 + 0.65 * sprintT)
	local bobRoll = math.sin(bobPhase) * C.BobRoll * bobAmt * sprintT
	dipY, dipYVel = kickSpring(dipY, dipYVel, C.LandFrequency, C.LandDamping, dt)
	dipP, dipPVel = kickSpring(dipP, dipPVel, C.LandFrequency, C.LandDamping, dt)

	-- scripted-event camera shake (ScriptedEventsClient sets the Shake attribute, 0..1.5)
	local shake = script:GetAttribute(Attr.Shake)
	if type(shake) == "number" and shake > 0.001 then
		local st = now * 22
		sYaw += math.noise(st, 1.7) * shake * 2.4
		sPitch += math.noise(st, 5.3) * shake * 2
		sRoll += math.noise(st, 9.1) * shake * 1.6
		camPos += Vector3.new(math.noise(st, 13.3), math.noise(st, 17.9), math.noise(st, 21.1)) * shake * 0.3
	end

	camera.CFrame = CFrame.new(camPos + Vector3.new(0, bobY + dipY, 0))
		* CFrame.Angles(0, yaw + rad(sYaw), 0)
		* CFrame.Angles(boomPitch + rad(sPitch + dipP), 0, 0)
		* CFrame.Angles(0, 0, rad(sRoll + bobRoll))
	camera.Focus = CFrame.new(pivot)
	camera.FieldOfView = lerp(lerp(lerp(lerp(C.Follow.FOV, C.Follow.SprintFOV, sprintT), C.Aim.FOV, aimT), C.Climb.FOV, climbT), C.Cover.FOV, coverT)

	-- fade the character out if the camera is squeezed right up against it
	setCharacterFade(clamp((C.FadeStart - curDist) / (C.FadeStart - C.FadeEnd), 0, 1) * C.FadeMax)

	-- reticle -------------------------------------------------------------
	local hidden = 1 - aimT
	local spread = C.ReticleSpread + speed * C.ReticleSpreadPerSpeed + (script:GetAttribute(Attr.ReticleBloom) or 0)
	dot.BackgroundTransparency = hidden
	local rd = script:GetAttribute(Attr.ReticleDot)
	if typeof(rd) == "Vector2" then
		local k = (camera.ViewportSize.Y * 0.5) / math.tan(math.rad(camera.FieldOfView) * 0.5)
		dot.Position = UDim2.new(0.5, math.tan(math.rad(rd.X)) * k, 0.5, -math.tan(math.rad(rd.Y)) * k)
	else
		dot.Position = UDim2.fromScale(0.5, 0.5)
	end
	for _, tk in ticks do
		tk.frame.BackgroundTransparency = hidden
		tk.frame.Position = UDim2.new(0.5, tk.dir.X * (23 + spread), 0.5, tk.dir.Y * (23 + spread))
	end
	ringStroke.Transparency = lerp(1, 0.35, aimT)
	dot.BackgroundTransparency = lerp(1, 0, aimT)
	for _, s in strokes do
		s.Transparency = lerp(1, 0.35, aimT)
	end

	-- expose live values for debugging/tuning
	script:SetAttribute(Attr.Distance, math.floor(curDist * 100) / 100)
	script:SetAttribute(Attr.AimBlend, math.floor(aimT * 100) / 100)
end

RunService:BindToRenderStep("UnchartedCamera", Enum.RenderPriority.Camera.Value + 1, update)
