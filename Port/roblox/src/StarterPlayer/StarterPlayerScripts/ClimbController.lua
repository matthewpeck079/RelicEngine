-- UNCHARTED-STYLE CLIMBING (client)
-- LEDGES: jump at a wall to catch any edge within reach of the hands (jumps are steered onto ledges in front).
--   * left / right: shimmy hand-over-hand, round inside corners and round a building's outside corners (not round
--     the end of a rock onto its side), reach across small gaps
--   * up / down (no jump): climb between close holds; up at a top you can stand on pulls you up onto it
--   * HOLD A DIRECTION and you climb that way: past the end of a hold you reach toward the next one in reach, and
--     after a moment (AutoLeapTime) leap to it - sideways, up or down. Away from the wall stays a jump.
--   * HOLD JUMP to go fast: you leap straight to the next hold the stick points at, chaining from hold to hold while
--     it's held, and shimmy at double speed along a long ledge (a press counts the moment the button goes down)
--   * jump + up: pull up, leap to a higher hold, or hop.  jump + left / right: leap to the next hold that way
--   * which hold a leap goes to: the nearest one most in line with the stick (LeapAimCone / LeapAimWeight), so
--     pushing right takes the rock level with you and up-right the one up and to the side
--   * jump + down: leap down to a hold below, or kick off backwards if there isn't one - or if there's a hold
--     facing you across the gap behind (EjectReach): then it's always the kick-off, Uncharted-style
--   * C / Ctrl / B: let go (you can catch a ledge below on the way down)
--   * feet brace on the wall when there's wall below the hands, legs dangle on overhangs
--   * hold aim (RMB / L2) to hang one-handed and point the free arm where the camera aims
--   * F / X: pull an enemy standing above your hands off the ledge
-- PIPES (tag ClimbPole) and LADDERS (tag ClimbLadder): up / down climbs, left / right circles a pipe, jump to
--   leap off, up at the top climbs onto the ledge or floor above. Walk into a ladder to get on it.
-- ROPES (tag RopeAnchor): E / L1 (ROPE on touch) in the air throws a rope to the anchor in view; pressed on the
--   ground near one it jumps and throws as soon as you're off the ground (so it's one tap on a phone). Stick swings, R / F (D-pad)
--   climbs up / slides down, jump lets go with a boost, C / B or E lets go.
-- PITONS (attribute PitonWall = true): E / L1 in the air facing the wall stabs a piton to hang from;
--   jump up off it and stab again higher.
-- CRUMBLING HOLDS (attribute Crumble = seconds): they shake and give way, move off them quickly.
-- Animation: keyframed clips in ClimbAnimations blended onto the joints every frame, with pendulum root motion.
-- Clip changes go through ClimbPoseEvent so other players see them; ClimbActionEvent runs the server-side parts.
-- Give a part the attribute NoClimb = true to make it ungrabbable. All numbers are in ClimbConfig.
-- Test hooks (attributes on this script): DebugMove (the stick), DebugJump, DebugDrop, DebugAnimSpeed, DebugPull,
-- DebugReel, DebugUse, DebugTrace (true: the DebugState attribute shows the hang state every frame). Holding jump:
-- ReplicatedStorage.Shared.MoveInput's DebugJumpHeld.

local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local UserInputService = game:GetService("UserInputService")
local ContextActionService = game:GetService("ContextActionService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local CollectionService = game:GetService("CollectionService")

local C = require(script:WaitForChild("ClimbConfig"))
local Anim = require(script:WaitForChild("ClimbAnimations"))
local Prompts = require(script:WaitForChild("ClimbPrompts"))
local TB = require(script.Parent:WaitForChild("TouchButtons")) -- on-screen buttons for phones / tablets
local poseEvent = Net.event("ClimbPose")
local actionEvent = Net.event("ClimbAction")
local player = Players.LocalPlayer
local cameraScript = script.Parent:WaitForChild("ShoulderCamera", 5)

-- the movement stick: Shared.MoveInput finds the PlayerModule's controls, wherever the place keeps them
local MoveInput = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MoveInput"))
local controls = MoveInput.controls()

local UP = Vector3.yAxis
local rad, clamp, exp = math.rad, math.clamp, math.exp
local Begin = Enum.UserInputState.Begin

local MathUtil = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MathUtil"))
local approach = MathUtil.approach

local function flat(v)
	local f = Vector3.new(v.X, 0, v.Z)
	if f.Magnitude < 1e-3 then
		return nil
	end
	return f.Unit
end

-- shortest rotation taking unit vector a onto unit vector b
local function rotBetween(a, b)
	local c = a:Cross(b)
	local d = clamp(a:Dot(b), -1, 1)
	if c.Magnitude < 1e-4 then
		return if d > 0 then CFrame.identity else CFrame.fromAxisAngle(Vector3.xAxis, math.pi)
	end
	return CFrame.fromAxisAngle(c.Unit, math.acos(d))
end

local function isClimbProp(inst)
	return CollectionService:HasTag(inst, "ClimbPole") or CollectionService:HasTag(inst, "ClimbLadder")
end

---------------------------------------------------------------- queries
local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude
params.RespectCanCollide = true
params.IgnoreWater = true
local overlap = OverlapParams.new()
overlap.FilterType = Enum.RaycastFilterType.Exclude
overlap.RespectCanCollide = true
local npcOverlap = OverlapParams.new()
npcOverlap.FilterType = Enum.RaycastFilterType.Exclude
npcOverlap.RespectCanCollide = false

local function refreshFilter()
	local list = {}
	for _, p in Players:GetPlayers() do
		if p.Character then
			table.insert(list, p.Character)
		end
	end
	params.FilterDescendantsInstances = list
	overlap.FilterDescendantsInstances = list
	npcOverlap.FilterDescendantsInstances = list
end

-- Only parts named in ClimbConfig.ClimbableNames can be grabbed ("rock", "shiny ledge"). Case, spaces and
-- underscores don't matter, so "ShinyLedge" or "Shiny_Ledge" count too.
local function normName(s)
	return string.lower((string.gsub(s, "[%s_%-]", "")))
end
local CLIMBABLE = {}
for _, n in C.ClimbableNames do
	CLIMBABLE[normName(n)] = true
end
local function isClimbable(part)
	return CLIMBABLE[normName(part.Name)] == true and not part:GetAttribute(Attr.NoClimb) and not part:GetAttribute(Attr.Crumbled)
end

-- Look for a grabbable edge in front of `base` (only X/Z used) along horizontal `dir`, with its top between minY and maxY.
-- Returns { point = edge point on the wall face, normal = flat wall normal, part, y } or nil.
local function findLedge(base, dir, minY, maxY)
	if maxY - minY < 0.05 then
		return nil
	end
	for _, d in C.TopProbeDistances do
		local p = base + dir * d
		local top = workspace:Raycast(Vector3.new(p.X, maxY + 0.4, p.Z), Vector3.new(0, -(maxY + 0.4 - minY), 0), params)
		if top and top.Normal.Y > 0.75 and not top.Instance:GetAttribute(Attr.NoClimb) and not top.Instance:GetAttribute(Attr.Crumbled) and not isClimbProp(top.Instance) then
			local y = top.Position.Y
			local faceFrom = Vector3.new(base.X, y - C.FaceProbeDrop, base.Z)
			local face = workspace:Raycast(faceFrom, dir * (d + 0.5), params)
			if face and math.abs(face.Normal.Y) < 0.4 then
				local n = flat(face.Normal)
				local faceDist = (face.Position - faceFrom):Dot(dir)
				if n and faceDist <= d + 0.05 and n:Dot(dir) < -0.5 then
					-- room for the hands: nothing just above the lip
					local lip = workspace:Raycast(faceFrom + UP * (C.FaceProbeDrop + C.LipClearance), dir * (faceDist + C.LipDepth), params)
					if not lip then
						-- the part right at the grab edge decides: it must be a "rock" or a "shiny ledge"
						local at = face.Position - n * 0.15
						local edge = workspace:Raycast(Vector3.new(at.X, y + C.LipClearance, at.Z), Vector3.new(0, -(C.LipClearance + 0.6), 0), params)
						if edge and edge.Normal.Y > 0.75 and isClimbable(edge.Instance) then
							local ey = edge.Position.Y
							local point = Vector3.new(face.Position.X, ey, face.Position.Z)
							local pcf = edge.Instance.CFrame
							return { point = point, normal = n, part = edge.Instance, y = ey, partCF = pcf, localPoint = pcf:PointToObjectSpace(point), localNormal = pcf:VectorToObjectSpace(n) }
						end
					end
				end
			end
		end
	end
	return nil
end

---------------------------------------------------------------- state
local character, humanoid, root, joints, jointByName
local hangDown, grabReach = nil, nil -- root below the edge while hanging / how high above the root the hands can catch an edge
local mode = nil -- nil (on foot / in the air), "ledge", "pole" (pipes and ladders) or "rope"
local climbing = false
local ledge, pole, rope = nil, nil, nil
local move = nil
-- the swing after a catch (ClimbSwing): round the hands and the arms giving, settling like a pendulum
local Swing = require(script:WaitForChild("ClimbSwing")).new(C)
local targetCF = nil
local attach, alignPos, alignOri
local regrabAt, blockPart, blockUntil = 0, nil, 0
local shimmyVel, shimmyPhase, polePhase = 0, 0, 0
local reachDir, reachUp, vHold, stepHand = 0, false, 0, 1
local jumpQueued, lastJump = false, 0
-- moveEndedAt: when the last move finished · jumpPending: a jump pressed during a move, waiting for it to end ·
-- jumpWasHeld / jumpHoldStart: the jump button last frame / when it went down · climbSince: when this climb began ·
-- reachT: how long you've been reaching toward a hold in reach (then you leap to it) · reachSide: the way you're
-- reaching off the end of a hold (1 / -1; 0 = not) · reachTo: the hold you're reaching for (the reaching hand goes
-- toward it) · presses: jump presses counted so far (MoveInput.jumpPresses)
local flow = { moveEndedAt = 0, jumpPending = false, jumpWasHeld = false, jumpHoldStart = 0, climbSince = 0, reachT = 0, presses = 0, reachSide = 0, reachTo = nil :: any, vault = nil :: any, arc = nil :: any, xfade = nil :: any, shown = nil :: any, shownFor = nil :: any, wasBusy = false }
local ejectVel, ejectUntil = Vector3.zero, 0
local assist = nil
local crumble = nil
local hangAim, aimSide, aimW, aimPoint = false, 1, 0, Vector3.zero
-- aiming from a hang: sideAt = when the hand was last chosen · w = how far out round the edge of your cover you've
-- reached (0-1) · rig = the rig's measurements for it · roll = how far the body leans hanging from one arm (radians)
local peek = { sideAt = 0, w = 0, rig = nil :: any, roll = 0 }
local motionCF -- the clip's root motion as a CFrame (defined with applyTarget)
local braced, braceW = false, 0
local airPoseUntil = 0
local targets = { rope = nil, piton = nil, takedown = nil, lastScan = 0 }
local readStick, worldMove -- input helpers, defined further down

local animPlayer = Anim.newPlayer()
local poseKind, poseDir, poseProgress, poseWeight = "", 1, 0, 0
local jointCF, braceCF = {}, {}
local rootMotion = { x = 0, y = 0, z = 0, pitch = 0, roll = 0, yaw = 0 }

-- kinds where the legs brace against the wall (when there is wall below)
local BRACE_KINDS = { hang = true, shimmy = true, reachside = true, reachup = true, hangaim = true, pitonhang = true, corner = true }
-- how long the progress-driven clips take, so other players can play them in step
local DRIVEN_TIME = { mantle = C.MantleTime, climbup = C.StepTime, climbdown = C.StepDownTime, climbside = C.StepSideTime, vault = C.VaultNominalTime, clamber = C.ClamberNominalTime, roll = C.RollTime }

-- a ledge on something that moves (a sinking building): keep the grip on the same spot of the part
local function track(l)
	local part = l.part
	if l.localPoint and part and part.Parent then
		local cf = part.CFrame
		if cf ~= l.partCF then
			l.partCF = cf
			l.point = cf * l.localPoint
			l.y = l.point.Y
			local n = flat(cf:VectorToWorldSpace(l.localNormal))
			if n then
				l.normal = n
			end
		end
	end
	return l
end

local function hangCF(l)
	track(l)
	local pos = l.point + l.normal * C.HangOut - UP * hangDown
	return CFrame.lookAt(pos, pos - l.normal)
end

local function tangentOf(l)
	return CFrame.lookAt(Vector3.zero, -l.normal).RightVector
end

-- room for the body at the hang spot (optionally ignoring one part, e.g. the pipe you're climbing off)
local function hangClear(l, ignore)
	local pos = l.point + l.normal * C.HangOut - UP * hangDown
	for _, p in workspace:GetPartBoundsInRadius(pos, C.BodyRadius, overlap) do
		if p ~= ignore then
			return false
		end
	end
	return true
end

-- the feet would be in the ground while hanging here (a low wall: climb onto it instead)
local function feetBlocked(l)
	local hangPos = l.point + l.normal * C.HangOut - UP * hangDown
	return workspace:Raycast(hangPos + UP * 1.5, -UP * (humanoid.HipHeight + root.Size.Y * 0.5 + 1.7), params) ~= nil
end

-- wall under the hands for the feet to push on?
local function wallBelow(cf)
	local hit = workspace:Raycast(cf.Position - UP * C.BraceProbeDown, cf.LookVector * C.BraceProbeReach, params)
	return hit ~= nil and math.abs(hit.Normal.Y) < 0.5
end

-- joint helpers (Motor6D or AnimationConstraint): the joint's frames on Part0 / Part1, and Part1's world CFrame
-- joint maths and arm IK: the one shared copy (ReplicatedStorage.Shared.Rig), also used by the gun poses
local Rig = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Rig"))
local jointFrame, through, rotOnly, boneRot = Rig.jointFrame, Rig.through, Rig.rotOnly, Rig.boneRot
-- hands gripping ledges (grip shape, edge finding, arm IK onto the hold) live in the HandGrip module
local HandGrip = require(script:WaitForChild("HandGrip"))
local gripWristOffset, GRIP_SPREAD = HandGrip.gripWristOffset, HandGrip.GRIP_SPREAD

-- how far below the edge the root hangs: worked out from the real joint positions so the hands land right on the
-- lip whatever the avatar's proportions (shoulder height, arm length, hand size). Also returns the grab reach
-- (how high above the root a jump can catch an edge), which never drops below the original size-based reach.
local function measureHangDown()
	local legacy = 3.1
	do
		local ut = character:FindFirstChild("UpperTorso")
		local ua, la, h = character:FindFirstChild("RightUpperArm"), character:FindFirstChild("RightLowerArm"), character:FindFirstChild("RightHand")
		if ut and ua and la and h then
			legacy = (ut.Position.Y - root.Position.Y) + ut.Size.Y * 0.4 + (ua.Size.Y + la.Size.Y + h.Size.Y * 0.5) * 0.95
		end
	end
	local lt = character:FindFirstChild("LowerTorso")
	local rootJ = lt and lt:FindFirstChild("Root")
	local byName = jointByName or {}
	local waist, sh, el, wr = byName.Waist, byName.RightShoulder, byName.RightElbow, byName.RightWrist
	local hand = character:FindFirstChild("RightHand")
	if rootJ and waist and sh and el and wr and hand then
		local I = CFrame.identity
		local ut = through(through(I, rootJ, I), waist, I)
		local c0s, c1s = jointFrame(sh)
		local c0e, c1e = jointFrame(el)
		local c0w = jointFrame(wr)
		local shoulderUp = (ut * c0s).Position.Y
		local reach = (c0e.Position - c1s.Position).Magnitude + (c0w.Position - c1e.Position).Magnitude
		local out, dy = gripWristOffset(hand, wr)
		local horiz2 = (C.HangOut - out) ^ 2 + GRIP_SPREAD ^ 2
		-- arms a little short of straight, so a hand can still reach along the edge
		local up = math.sqrt(math.max((reach * 0.8) ^ 2 - horiz2, 0.25))
		local hang = shoulderUp + up - dy
		return hang, math.max(legacy, hang)
	end
	return legacy, legacy
end

-- avatars use either classic Motor6Ds or the newer AnimationConstraints; both expose Transform
local function cacheJoints(char)
	local t, byName = {}, {}
	for _, d in char:GetDescendants() do
		if (d:IsA("Motor6D") or d:IsA("AnimationConstraint")) and table.find(Anim.JOINTS, d.Name) then
			t[d] = d.Name
			byName[d.Name] = d
		end
	end
	return t, byName
end

local function applyJoints(js, pose, weight)
	for j, name in js do
		local cf = pose[name]
		if cf and j.Parent then
			j.Transform = j.Transform:Lerp(cf, weight)
		end
	end
end

-- legs braced on the wall, stepping along while shimmying. Staggered like Nate on a wall in Uncharted 4: one knee
-- drawn up with that foot high on the wall, the other leg lower and longer (not both feet side by side on one step)
local function bracedLegs(out, phase, moving)
	local s = math.sin(phase * math.pi * 2) * moving
	local c = math.cos(phase * math.pi * 2) * moving
	out.RightHip = CFrame.Angles(rad(74 + 12 * s), 0, rad(8 + 6 * c))
	out.LeftHip = CFrame.Angles(rad(42 - 12 * s), 0, rad(-8 + 6 * c))
	out.RightKnee = CFrame.Angles(rad(-88 - 14 * s), 0, 0)
	out.LeftKnee = CFrame.Angles(rad(-40 + 14 * s), 0, 0)
	out.RightAnkle = CFrame.Angles(rad(0), 0, 0)
	out.LeftAnkle = CFrame.Angles(rad(-12), 0, 0)
end

-- switch clip (and tell the server so other players see it). force restarts a one-shot that's already playing.
-- to (optional): the hold a leap or a reach goes for - sent along so other players see the hands reach for it
local function setPose(kind, dir, force, to)
	dir = dir or 1
	if kind == "" then
		if poseKind ~= "" then
			poseKind = ""
			poseEvent:FireServer("", 1)
		end
		return
	end
	if kind == poseKind and dir == poseDir and not force then
		return
	end
	poseKind, poseDir = kind, dir
	animPlayer:play(kind, dir, force)
	poseEvent:FireServer(kind, dir, to and to.point, to and to.normal)
end

local function setHangAim(on)
	if hangAim == on then
		return
	end
	hangAim = on
	if character then
		character:SetAttribute(Attr.HangAim, on)
	end
end

---------------------------------------------------------------- rope helpers
local K = Enum.KeyCode
-- where the piton prompt floats (a local attachment moved onto the spot you can stab)
local pitonMarker = Instance.new("Attachment")
pitonMarker.Name = "ClimbPitonPrompt"
pitonMarker.Parent = workspace.Terrain

local function anchorAttachment(anchor)
	local a = anchor:FindFirstChild("ClimbRopeAnchorAttachment")
	if not a then
		a = Instance.new("Attachment")
		a.Name = "ClimbRopeAnchorAttachment"
		a.Parent = anchor
	end
	return a
end

local function handAttachment(char)
	local hand = char:FindFirstChild("RightHand")
	if not hand then
		return nil
	end
	local a = hand:FindFirstChild("ClimbRopeHandAttachment")
	if not a then
		a = Instance.new("Attachment")
		a.Name = "ClimbRopeHandAttachment"
		a.Position = Vector3.new(0, -hand.Size.Y * 0.3, 0)
		a.Parent = hand
	end
	return a
end

local function makeRopeBeam(a0, a1, parent)
	local b = Instance.new("Beam")
	b.Name = "ClimbRopeBeam"
	b.Attachment0 = a0
	b.Attachment1 = a1
	b.Width0, b.Width1 = 0.16, 0.16
	b.FaceCamera = true
	b.Segments = 1
	b.LightInfluence = 1
	b.Color = ColorSequence.new(Color3.fromRGB(128, 98, 62))
	b.Parent = parent
	return b
end

---------------------------------------------------------------- hang control
local function ensureAligns()
	if attach and attach.Parent == root then
		return
	end
	attach = Instance.new("Attachment")
	attach.Name = "ClimbAttachment"
	attach.Parent = root
	alignPos = Instance.new("AlignPosition")
	alignPos.Name = "ClimbAlignPosition"
	alignPos.Mode = Enum.PositionAlignmentMode.OneAttachment
	alignPos.Attachment0 = attach
	alignPos.RigidityEnabled = true
	alignPos.Enabled = false
	alignPos.Parent = root
	alignOri = Instance.new("AlignOrientation")
	alignOri.Name = "ClimbAlignOrientation"
	alignOri.Mode = Enum.OrientationAlignmentMode.OneAttachment
	alignOri.Attachment0 = attach
	alignOri.RigidityEnabled = true
	alignOri.MaxTorque = 1e7
	alignOri.Responsiveness = 22
	alignOri.Enabled = false
	alignOri.Parent = root
end

local function setTarget(cf)
	targetCF = cf
end

-- push the hang target (plus the clip's pendulum root motion around the hands) into the constraints
-- the clip's root motion as an offset from the hang target: swings the body about the hands (hangDown above the root)
function motionCF()
	local r = rootMotion
	local hd = hangDown or 3
	local pitch, z = r.pitch, r.z
	if mode == "ledge" then
		-- braced feet damp the swing; a free hang swings more
		pitch *= 1.5 - 1.1 * braceW
		z += 0.08 * braceW
	end
	return CFrame.new(0, hd, 0) * CFrame.Angles(rad(pitch), rad(r.yaw), rad(r.roll)) * CFrame.new(r.x, r.y - hd, z)
end

local function applyTarget()
	if not (climbing and alignPos and targetCF) or mode == "rope" then
		return
	end
	local cf = Swing.apply(targetCF) * motionCF()
	alignPos.Position = cf.Position
	alignOri.CFrame = cf.Rotation
end

local function startMove(toCF, dur, arc, done, progress)
	if Swing.on and targetCF then
		targetCF = Swing.apply(targetCF)
		Swing.reset()
	end
	move = { from = targetCF, to = toCF, t = 0, dur = dur, arc = arc or 0, done = done, progress = progress }
	flow.reachSide = 0
end

-- a leap to toCF as a real jump: the push off the hold (LeapPush seconds, speeding up to the launch velocity), then free
-- flight under LeapGravity. The top of the jump: LeapHopPerStud of the distance across (LeapHopMin-LeapHopMax), or just
-- above the hold when leaping up to it. The launch velocity is the one that lands exactly on the hold.
-- Returns the flight time; done(arrivalVelocity) when the hands get there
local function startFlight(toCF, done)
	startMove(toCF, 1, 0, done)
	local m = move
	local d = toCF.Position - m.from.Position
	local across = Vector3.new(d.X, 0, d.Z).Magnitude
	local g = C.LeapGravity
	local top = math.max(math.clamp(C.LeapHopPerStud * across, C.LeapHopMin, C.LeapHopMax), d.Y + C.LeapUpOvershoot)
	local T = math.sqrt(2 * top / g) + math.sqrt(2 * (top - d.Y) / g)
	local tp = C.LeapPush
	m.ballistic, m.g, m.tp, m.T, m.dur = true, g, tp, T, tp + T
	m.v0 = (d + UP * (0.5 * g * T * T)) / (T + tp / 2)
	return T
end

local function stepMove(dt)
	move.t += dt
	local a = clamp(move.t / move.dur, 0, 1)
	local e = a * a * (3 - 2 * a)
	if move.ballistic then
		-- the push: speeding up evenly to the launch velocity; then free flight under gravity
		local t = math.min(move.t, move.dur)
		local p
		if t < move.tp then
			p = move.from.Position + move.v0 * (0.5 * t * t / move.tp)
		else
			local f = t - move.tp
			p = move.from.Position + move.v0 * (move.tp / 2 + f) - UP * (0.5 * move.g * f * f)
		end
		setTarget(CFrame.new(p) * move.from.Rotation:Lerp(move.to.Rotation, e))
	else
		setTarget(move.from:Lerp(move.to, e) + UP * (math.sin(a * math.pi) * move.arc))
	end
	if move.progress then
		poseProgress = move.progress(a)
	end
	if a >= 1 then
		local m = move
		move = nil
		flow.moveEndedAt = os.clock()
		if m.done then
			if m.ballistic then
				-- the velocity it arrives with: launch velocity less what gravity took off it
				m.done(m.v0 - UP * (m.g * m.T))
			else
				m.done()
			end
		end
	end
end

local reelUp, reelDown = false, false
local dropAction, reelAction -- defined below

local function bindDrop()
	ContextActionService:BindActionAtPriority("UC_Drop", dropAction, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.C, Enum.KeyCode.LeftControl, Enum.KeyCode.ButtonB)
	ContextActionService:SetTitle("UC_Drop", "DROP")
end

-- afterPose: nil = stop climb animation, "keep" = leave the current clip running, or a clip to play in the air
local function release(vel, blockCurrent, delay, newState, afterPose, afterDir)
	Swing.reset()
	flow.jumpPending = false
	if alignPos then
		alignPos.Enabled = false
		alignOri.Enabled = false
		alignOri.RigidityEnabled = true
	end
	if blockCurrent then
		local part = (ledge and ledge.part) or (pole and pole.part)
		if part then
			blockPart, blockUntil = part, os.clock() + C.SameLedgeBlock
		end
	end
	if rope then
		rope.constraint:Destroy()
		rope.force:Destroy()
		rope.beam:Destroy()
		rope = nil
	end
	mode, climbing, ledge, pole, move = nil, false, nil, nil, nil
	shimmyVel, reachDir, reachUp, vHold = 0, 0, false, 0
	crumble = nil
	setHangAim(false)
	regrabAt = os.clock() + (delay or C.RegrabDelay)
	if humanoid then
		humanoid.PlatformStand = false
		humanoid.Jump = false
		humanoid:ChangeState(newState or Enum.HumanoidStateType.Freefall)
	end
	if root then
		root.AssemblyLinearVelocity = vel
		root.AssemblyAngularVelocity = Vector3.zero
	end
	if character then
		character:SetAttribute(Attr.Climbing, false)
		character:SetAttribute(Attr.ClimbFollow, nil)
	end
	ContextActionService:UnbindAction("UC_Drop")
	ContextActionService:UnbindAction("UC_Reel")
	reelUp, reelDown = false, false
	if afterPose == "keep" then
		airPoseUntil = os.clock() + 0.65
	elseif afterPose then
		setPose(afterPose, afterDir or 1, true)
		local clip = Anim.CLIPS[afterPose]
		airPoseUntil = os.clock() + (if clip then clip.length else 0.4)
	else
		setPose("")
	end
end

local function releaseRope(jumping)
	local v = root.AssemblyLinearVelocity
	if jumping then
		local fwd = flat(v) or flat(root.CFrame.LookVector) or Vector3.zero
		v = Vector3.new(v.X * C.RopeJumpBoost, math.max(v.Y, 0) + C.RopeJumpUp, v.Z * C.RopeJumpBoost) + fwd * C.RopeJumpForward
	end
	release(v, false, C.RopeRegrabDelay, nil, "drop")
end

local function dropNow()
	if mode == "rope" then
		releaseRope(false)
	elseif mode == "pole" then
		release(Vector3.zero, true, C.DropRegrabDelay, nil, "drop")
	elseif ledge then
		release(ledge.normal * 2, true, C.DropRegrabDelay, nil, "drop")
	end
end

-- the wall gives way under you (Attr.LetGo, e.g. Building 5 dropping away): the grip tears loose and you fall,
-- flailing ("slip" into the looping "fall") until you land, die or catch something
local function shakeOff()
	if mode == "rope" then
		releaseRope(false)
		return
	end
	local push = if ledge then ledge.normal * C.ShakeOffPush else Vector3.zero
	release(push, true, C.ShakeOffRegrab, nil, "slip")
	airPoseUntil = math.huge
end

function dropAction(_, inputState)
	if inputState == Begin and climbing and not move then
		dropNow()
	end
	return Enum.ContextActionResult.Sink
end

function reelAction(_, inputState, input)
	local down = inputState == Begin
	if inputState == Enum.UserInputState.Change then
		return Enum.ContextActionResult.Sink
	end
	if input.KeyCode == Enum.KeyCode.R or input.KeyCode == Enum.KeyCode.DPadUp then
		reelUp = down
	else
		reelDown = down
	end
	return Enum.ContextActionResult.Sink
end

local function beginClimb(l, pose)
	ensureAligns()
	mode, climbing, ledge, pole = "ledge", true, l, nil
	assist = nil
	local caughtAt = root.AssemblyLinearVelocity
	Swing.reset()
	flow.jumpPending = false
	flow.climbSince = os.clock()
	setTarget(root.CFrame)
	alignOri.RigidityEnabled = true
	applyTarget()
	alignPos.Enabled = true
	alignOri.Enabled = true
	humanoid.PlatformStand = true
	root.AssemblyLinearVelocity = Vector3.zero
	character:SetAttribute(Attr.Climbing, true)
	bindDrop()
	startMove(hangCF(l), C.GrabTime, 0)
	setPose(pose or "catch", 1, true)
	if ledge and hangDown then
		Swing.start(caughtAt, ledge.point, ledge.normal, tangentOf(ledge), hangDown)
	end
end

local function turnTo(l, dir)
	ledge = l
	startMove(hangCF(l), C.CornerTime, 0)
	setPose("corner", dir, true)
end

-- wind up against the wall, then fly to the new hold and catch it
local function leapTo(l, kind, dir)
	if not kind then
		-- the clip from where the hold is: mostly up, mostly down, or across
		local du, dv = (l.point - ledge.point):Dot(tangentOf(ledge)), l.y - ledge.y
		if dv > math.abs(du) then
			kind, dir = "leapup", 1
		elseif -dv > math.abs(du) then
			kind, dir = "leapdown", 1
		else
			kind, dir = "leapside", if du >= 0 then 1 else -1
		end
	end
	shimmyVel, reachDir, reachUp = 0, 0, false
	setPose(kind, dir, true, l)
	-- the wind-up loads against the jump: a counter-swing before a leap sideways, a dip before leaping up, a lift before
	-- a drop - and a touch in toward the wall
	local away = hangCF(l).Position - targetCF.Position
	local load = if away.Magnitude > 0.01 then -away.Unit * C.LeapLoad else Vector3.zero
	local inward = if ledge then -ledge.normal * 0.05 else Vector3.zero
	startMove(targetCF + load + inward, C.LeapAnticipation, 0, function()
		mode, ledge, pole = "ledge", l, nil
		local T = startFlight(hangCF(l), function(arrival)
			setPose("catch", dir, true)
			if hangDown then
				Swing.start(arrival, l.point, l.normal, tangentOf(l), hangDown)
			end
		end)
		-- the rest of the leap clip keeps time with this jump: the reach for the hold lands when the hands do
		local clip = Anim.CLIPS[kind]
		if clip and clip.length > C.LeapAnticipation then
			animPlayer:setSpeed((clip.length - C.LeapAnticipation) / (C.LeapPush + T))
		end
	end)
	move.leapTo = l -- the hold this wind-up leaps to (a hand already reaching for it keeps reaching)
end

-- a short climb to a close hold, hands alternating
local function stepTo(l, kind, dir, dur)
	shimmyVel, reachDir, reachUp = 0, 0, false
	ledge = l
	poseProgress = 0
	setPose(kind, dir, true, l)
	startMove(hangCF(l), dur, 0, nil, function(a)
		return a
	end)
end

local function nextHand()
	stepHand = -stepHand
	return stepHand
end

-- kick off backwards (from a ledge, pipe or ladder): crouch against the wall, then push away
local function kickOff(n)
	setPose("eject", 1, true)
	startMove(targetCF, C.EjectAnticipation, 0, function()
		local pos = root.Position
		release(n * C.EjectOut + UP * C.EjectUp, true, C.RegrabDelay, nil, "keep")
		root.CFrame = CFrame.lookAt(pos, pos + n)
		ejectVel, ejectUntil = n * C.EjectOut, os.clock() + C.EjectCarryTime
	end)
end

-- one shimmy step; returns false when blocked
local function shimmy(step)
	local t = tangentOf(ledge)
	local sgn = math.sign(step)
	local dirMove = t * sgn
	local lo, hi = ledge.y - C.ShimmyStepTolerance, ledge.y + C.ShimmyStepTolerance
	-- inside corner: another wall right beside us along the ledge
	local chest = ledge.point + ledge.normal * C.HangOut - UP * 0.4
	local side = workspace:Raycast(chest, dirMove * C.CornerProbe, params)
	if side and math.abs(side.Normal.Y) < 0.4 then
		local n2 = flat(side.Normal)
		if n2 and n2:Dot(dirMove) < -0.5 then
			local l2 = findLedge(chest, -n2, lo, hi)
			if l2 and hangClear(l2) then
				turnTo(l2, sgn)
				return true
			end
			return false
		end
	end
	-- straight along the ledge (keeping the leading hand on it, not hanging off the end)
	local newPoint = ledge.point + dirMove * math.abs(step)
	local l = findLedge(newPoint + ledge.normal * 1.2, -ledge.normal, lo, hi)
	local hand = l and findLedge(newPoint + dirMove * C.EdgeMargin + ledge.normal * 1.2, -ledge.normal, lo, hi)
	if l and hand and l.normal:Dot(ledge.normal) > 0.8 and hangClear(l) then
		ledge = l
		return true
	end
	-- outside corner: wrap round the end of the ledge - where it carries on round the corner (a ledge round a
	-- building), with the wall going on down under it - never onto the little side face of a rock or a bar
	local l3 = findLedge(ledge.point + dirMove * 1.4 - ledge.normal * 0.6, -dirMove, lo, hi)
	if l3 and l3.normal:Dot(dirMove) > 0.6 and hangClear(l3) then
		local under = workspace:Raycast(l3.point + l3.normal * 0.5 - UP * 1.2, -l3.normal * 1.5, params)
		local carriesOn = findLedge(l3.point - ledge.normal * 1.0 + l3.normal * 1.2, -l3.normal, lo, hi)
		if under and under.Normal:Dot(l3.normal) > 0.7 and carriesOn then
			turnTo(l3, sgn)
			return true
		end
	end
	return false
end

local function findUpLedge()
	local t = tangentOf(ledge)
	for _, off in { 0, 0.9, -0.9, 1.8, -1.8 } do
		local l = findLedge(ledge.point + t * off + ledge.normal * 1.2, -ledge.normal, ledge.y + C.JumpUpMin, ledge.y + C.JumpUpReach)
		if l and hangClear(l) then
			return l
		end
	end
	return nil
end

local function findDownLedge()
	local t = tangentOf(ledge)
	for _, off in { 0, 0.9, -0.9, 1.8, -1.8 } do
		local l = findLedge(ledge.point + t * off + ledge.normal * 1.2, -ledge.normal, ledge.y - C.LeapDownReach, ledge.y - C.LeapDownMin)
		if l and l.normal:Dot(ledge.normal) > 0.7 and hangClear(l) and not feetBlocked(l) then
			return l
		end
	end
	return nil
end

-- the best other hold to leap to with the stick pushed (a = along the wall, + right; v = up): every climbable part in
-- reach (the oval of SideJumpReach / JumpUpReach / LeapDownReach, plus anything level enough for a leap across:
-- SideJumpRise / SideJumpDrop) - scored by how near it is and how well it lines
-- up with the stick (LeapAimCone / LeapAimWeight). So pushing right takes the rock level with you rather than the nearer
-- one up and to the side; pushing up-right takes that one. Small rocks between ray samples can't be missed this way.
local function findLeapToward(a, v)
	local dir = Vector2.new(a, v)
	if dir.Magnitude < 0.2 then
		return nil
	end
	dir = dir.Unit
	local t, n, c = tangentOf(ledge), ledge.normal, ledge.point
	local minCos = math.cos(math.rad(C.LeapAimCone))
	local list = {}
	for _, p in workspace:GetPartBoundsInRadius(c, C.SideJumpReach + 1, npcOverlap) do
		if p ~= ledge.part and isClimbable(p) then
			-- where it sits on the wall: its extent along the wall and its height, from its box
			local cf, h = p.CFrame, p.Size / 2
			local u0, u1, y0, y1 = math.huge, -math.huge, math.huge, -math.huge
			for i = 0, 7 do
				local w = cf:PointToWorldSpace(Vector3.new(if i % 2 == 0 then -h.X else h.X, if i % 4 < 2 then -h.Y else h.Y, if i < 4 then -h.Z else h.Z)) - c
				local u = w:Dot(t)
				u0, u1, y0, y1 = math.min(u0, u), math.max(u1, u), math.min(y0, w.Y), math.max(y1, w.Y)
			end
			local dv = c.Y + y1 - ledge.y
			local m = math.min(0.2, (u1 - u0) / 2)
			-- where to land on it: the end nearest you, or (a long hold) where the stick's line meets it
			local cols = { math.clamp(0, u0 + m, u1 - m) }
			if math.abs(dir.Y) > 0.2 then
				table.insert(cols, math.clamp(dv * dir.X / dir.Y, u0 + m, u1 - m))
			end
			local reachV = if dv > 0 then C.JumpUpReach else C.LeapDownReach
			for _, u in cols do
				local d = math.sqrt(u * u + dv * dv)
				-- in reach: inside the oval of the up / down / sideways reaches, or level enough for a leap across
				local inReach = (u / C.SideJumpReach) ^ 2 + (dv / reachV) ^ 2 <= 1
					or (math.abs(u) <= C.SideJumpReach and dv <= C.SideJumpRise and dv >= -C.SideJumpDrop)
				if d >= C.LeapMinDistance and inReach then
					local cos = (u * dir.X + dv * dir.Y) / d
					if cos >= minCos then
						table.insert(list, { u = u, lo = c.Y + y0 - 0.2, hi = c.Y + y1 + 0.2, score = d * (1 + C.LeapAimWeight * (1 - cos)) })
					end
				end
			end
		end
	end
	table.sort(list, function(x, y)
		return x.score < y.score
	end)
	for _, e in list do
		local l = findLedge(c + t * e.u + n * 1.2, -n, e.lo, e.hi)
		if l and l.part ~= ledge.part and l.normal:Dot(n) > 0.7 and hangClear(l) and (l.y > ledge.y - 0.5 or not feetBlocked(l)) then
			return l
		end
	end
	return nil
end

-- where holding a direction takes you: nothing while the hold simply carries on that way (you shimmy along it),
-- otherwise the next hold in reach
local function findSideLedge(s, vertical, leapAnyway)
	local t = tangentOf(ledge) * s
	if not leapAnyway and findLedge(ledge.point + t * C.SideJumpShimmyFirst + ledge.normal * 1.2, -ledge.normal, ledge.y - C.ShimmyStepTolerance, ledge.y + C.ShimmyStepTolerance) then
		return nil -- the hold you're on carries on that way for a couple of studs or more: shimmy along it
	end
	return findLeapToward(s, vertical)
end

-- a close hold above (vert = 1), below (vert = -1) or beside across a small gap (vert = 0, side = sign)
local function findStepLedge(along, vert)
	local t = tangentOf(ledge)
	if vert ~= 0 then
		local lo, hi
		if vert > 0 then
			lo, hi = ledge.y + C.StepMin, ledge.y + C.StepMax
		else
			lo, hi = ledge.y - C.StepMax, ledge.y - C.StepMin
		end
		local offs = if along > 0.3 then { 0.9, 1.8, 0, -0.9 } elseif along < -0.3 then { -0.9, -1.8, 0, 0.9 } else { 0, 0.9, -0.9, 1.8, -1.8 }
		for _, off in offs do
			local l = findLedge(ledge.point + t * off + ledge.normal * 1.2, -ledge.normal, lo, hi)
			if l and l.normal:Dot(ledge.normal) > 0.7 and hangClear(l) and not feetBlocked(l) then
				return l
			end
		end
		return nil
	end
	local s = if along >= 0 then 1 else -1
	for off = C.StepSideMin, C.StepSideMax, 0.4 do
		local l = findLedge(ledge.point + t * (s * off) + ledge.normal * 1.2, -ledge.normal, ledge.y - C.StepSideRise, ledge.y + C.StepSideRise)
		if l and l.normal:Dot(ledge.normal) > 0.7 and hangClear(l) and not feetBlocked(l) then
			return l
		end
	end
	return nil
end

-- pull up onto the top of `l` (default: the current ledge) if there's somewhere to stand
local function tryMantle(l)
	l = l or ledge
	local n = l.normal
	local top = l.point - n * C.MantleForward
	local floor = workspace:Raycast(top + UP * 1.0, -UP * 1.6, params)
	if not floor or floor.Normal.Y < 0.75 or math.abs(floor.Position.Y - l.y) > 0.6 then
		return false
	end
	local standPos = Vector3.new(top.X, floor.Position.Y + humanoid.HipHeight + root.Size.Y / 2, top.Z)
	if #workspace:GetPartBoundsInBox(CFrame.new(standPos + UP * 0.3), C.StandClearance, overlap) > 0 then
		return false
	end
	mode, ledge, pole = "ledge", l, nil
	shimmyVel, reachDir, reachUp = 0, 0, false
	local facing = CFrame.lookAt(Vector3.zero, -n).Rotation
	local mid = CFrame.new(l.point + n * (C.HangOut * 0.6) + UP * (root.Size.Y * 0.5 + 0.3)) * facing
	local fin = CFrame.new(standPos) * facing
	poseProgress = 0
	setPose("mantle", 1, true)
	startMove(mid, C.MantleTime * 0.5, 0, function()
		startMove(fin, C.MantleTime * 0.5, 0, function()
			release(Vector3.zero, false, 0.35, Enum.HumanoidStateType.Running)
		end, function(a)
			return 0.5 + a * 0.5
		end)
	end, function(a)
		return a * 0.5
	end)
	return true
end

---------------------------------------------------------------- pitons
local function pitonWallAbove()
	local from = ledge.point + ledge.normal * 0.6 + UP * 1.5
	local hit = workspace:Raycast(from, -ledge.normal * 2.4, params)
	return hit ~= nil and hit.Instance:GetAttribute(Attr.PitonWall) == true
end

local function findPitonSpot()
	if not hangDown then
		return nil
	end
	local look = flat(root.CFrame.LookVector)
	if not look then
		return nil
	end
	local from = root.Position + UP * (hangDown - 0.4)
	local hit = workspace:Raycast(from, look * (C.HangOut + C.PitonReach), params)
	if hit and hit.Instance:GetAttribute(Attr.PitonWall) and math.abs(hit.Normal.Y) < 0.3 then
		local n = flat(hit.Normal)
		if n and n:Dot(look) < -0.5 then
			local l = { point = hit.Position, normal = n, part = hit.Instance, y = hit.Position.Y, piton = true }
			if hangClear(l) then
				return l
			end
		end
	end
	return nil
end

local function stabPiton(l)
	beginClimb(l, "pitonstab")
	actionEvent:FireServer("piton", l.point, l.normal)
end

---------------------------------------------------------------- pipes and ladders
-- geometry of a pipe / ladder part: its vertical axis, centre, half length and thickness
local function poleInfo(part, kind)
	local cf, s = part.CFrame, part.Size
	local axes = { { cf.XVector, s.X }, { cf.YVector, s.Y }, { cf.ZVector, s.Z } }
	if kind == "pole" then
		local best = 1
		for i = 2, 3 do
			if axes[i][2] > axes[best][2] then
				best = i
			end
		end
		local axis = axes[best][1]
		if axis.Y < 0 then
			axis = -axis
		end
		if axis.Y < 0.85 then
			return nil
		end
		local r = math.huge
		for i = 1, 3 do
			if i ~= best then
				r = math.min(r, axes[i][2] / 2)
			end
		end
		return { kind = "pole", part = part, center = cf.Position, axis = axis, half = axes[best][2] / 2, radius = r }
	end
	local vi = 1
	for i = 2, 3 do
		if math.abs(axes[i][1].Y) > math.abs(axes[vi][1].Y) then
			vi = i
		end
	end
	local axis = axes[vi][1]
	if axis.Y < 0 then
		axis = -axis
	end
	if axis.Y < 0.85 then
		return nil
	end
	local rem = {}
	for i = 1, 3 do
		if i ~= vi then
			table.insert(rem, i)
		end
	end
	local ti, wi = rem[1], rem[2]
	if axes[ti][2] > axes[wi][2] then
		ti, wi = wi, ti
	end
	return {
		kind = "ladder", part = part, center = cf.Position, axis = axis, half = axes[vi][2] / 2,
		thin = axes[ti][2] / 2, normalAxis = axes[ti][1], width = axes[wi][2] / 2, widthAxis = axes[wi][1],
	}
end

local function poleCF(s)
	local p = pole
	local c = p.center + p.axis * (s or p.s)
	if p.kind == "pole" then
		local out = Vector3.new(math.cos(p.angle), 0, math.sin(p.angle))
		local pos = c + out * (p.radius + C.PoleGap)
		return CFrame.lookAt(pos, pos - out)
	end
	local pos = c + p.normal * (p.thin + C.LadderGap)
	return CFrame.lookAt(pos, pos - p.normal)
end

-- a pipe / ladder within reach of `rp`, roughly in one of `dirs` (or right beside us)
local function findPole(rp, dirs, now)
	local best, bestD = nil, math.huge
	for _, tag in { "ClimbPole", "ClimbLadder" } do
		for _, part in CollectionService:GetTagged(tag) do
			if part:IsA("BasePart") and part:IsDescendantOf(workspace) and not (part == blockPart and now < blockUntil) then
				local info = poleInfo(part, if tag == "ClimbPole" then "pole" else "ladder")
				if info then
					local rel = rp - info.center
					local s = rel:Dot(info.axis)
					local sMin, sMax = -info.half + C.PoleBottomClear, info.half - C.PoleTopClear
					if s >= sMin - 0.5 and s <= sMax + 1.0 then
						local radial = rel - info.axis * s
						local d, surf, toward
						if info.kind == "pole" then
							d, surf, toward = radial.Magnitude, info.radius, flat(-radial)
							info.angle = math.atan2(radial.Z, radial.X)
						else
							local sgn = if rel:Dot(info.normalAxis) >= 0 then 1 else -1
							info.normal = flat(info.normalAxis * sgn)
							d, surf = rel:Dot(info.normalAxis) * sgn, info.thin
							toward = info.normal and -info.normal
							if math.abs(rel:Dot(info.widthAxis)) > info.width + 0.6 then
								d = math.huge
							end
						end
						if toward and d > surf and d - surf < C.PoleGrabReach then
							local facing = d - surf < 1.0
							for _, dir in dirs do
								if toward:Dot(dir) > 0.3 then
									facing = true
								end
							end
							if facing and d < bestD then
								info.s = clamp(s, sMin, sMax)
								best, bestD = info, d
							end
						end
					end
				end
			end
		end
	end
	return best
end

local function beginPole(info)
	ensureAligns()
	pole = info
	pole.vel = 0
	mode, climbing, ledge = "pole", true, nil
	assist = nil
	setTarget(root.CFrame)
	alignOri.RigidityEnabled = true
	alignPos.Enabled = true
	alignOri.Enabled = true
	humanoid.PlatformStand = true
	root.AssemblyLinearVelocity = Vector3.zero
	character:SetAttribute(Attr.Climbing, true)
	bindDrop()
	startMove(poleCF(), C.GrabTime, 0)
	setPose(pole.kind .. "idle", 1, true)
end

-- up at the top of a pipe / ladder: climb onto the floor above, or grab a ledge within reach
local function poleTopExit()
	local p = pole
	if p.kind == "ladder" then
		local topY = p.center.Y + p.half
		local pt = p.center + p.normal * p.thin
		if tryMantle({ point = Vector3.new(pt.X, topY, pt.Z), normal = p.normal, part = p.part, y = topY }) then
			return true
		end
	end
	local rp = root.Position
	local handY = rp.Y + (grabReach or hangDown)
	local dirs = {}
	local face = flat(root.CFrame.LookVector)
	if face then
		table.insert(dirs, face)
	end
	for i = 0, 7 do
		local a = i * math.pi / 4
		table.insert(dirs, Vector3.new(math.cos(a), 0, math.sin(a)))
	end
	for _, d in dirs do
		local l = findLedge(rp, d, handY - 1.4, handY + 1.6)
		if l and l.part ~= p.part and tryMantle(l) then
			return true
		end
		if l and l.part ~= p.part and hangClear(l, p.part) then
			mode, ledge, pole = "ledge", l, nil
			setPose("leapup", 1, true)
			startMove(hangCF(l), 0.3, 0.35, function()
				setPose("catch", 1, true)
			end)
			return true
		end
	end
	return false
end

---------------------------------------------------------------- ropes
local function attachRope(anchor)
	ensureAligns()
	local rp = root.Position
	local len = (anchor.Position - rp).Magnitude
	if len > C.RopeRange + 2 then
		return
	end
	local aAtt = anchorAttachment(anchor)
	local rc = Instance.new("RopeConstraint")
	rc.Name = "ClimbRope"
	rc.Attachment0 = attach
	rc.Attachment1 = aAtt
	rc.Length = clamp(len, C.RopeMinLength, C.RopeMaxLength)
	rc.Visible = false
	rc.Parent = root
	local vf = Instance.new("VectorForce")
	vf.Name = "ClimbRopePump"
	vf.Attachment0 = attach
	vf.RelativeTo = Enum.ActuatorRelativeTo.World
	vf.ApplyAtCenterOfMass = true
	vf.Force = Vector3.zero
	vf.Parent = root
	local hAtt = handAttachment(character)
	local beam = makeRopeBeam(aAtt, hAtt or attach, root)
	rope = { anchor = anchor, att = aAtt, constraint = rc, force = vf, beam = beam }
	mode, climbing, ledge, pole, move = "rope", true, nil, nil, nil
	assist = nil
	jumpQueued = false -- a jump pressed on the way up (double tap) mustn't let go of the rope the moment it catches
	ejectUntil = 0
	humanoid.PlatformStand = true
	alignPos.Enabled = false
	alignOri.RigidityEnabled = false
	alignOri.CFrame = root.CFrame.Rotation
	alignOri.Enabled = true
	character:SetAttribute(Attr.Climbing, true)
	character:SetAttribute(Attr.ClimbFollow, false)
	bindDrop()
	ContextActionService:BindActionAtPriority("UC_Reel", reelAction, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.R, Enum.KeyCode.F, Enum.KeyCode.DPadUp, Enum.KeyCode.DPadDown)
	setPose("rope", 1, true)
end

local function ropeStep(now, dt)
	if not rope.anchor:IsDescendantOf(workspace) then
		releaseRope(false)
		return
	end
	local rp = root.Position
	local upv = rope.att.WorldPosition - rp
	if upv.Magnitude < 0.1 then
		return
	end
	upv = upv.Unit
	local wm = worldMove(readStick())
	local pump = wm - upv * wm:Dot(upv)
	rope.force.Force = pump * root.AssemblyMass * C.RopePumpAccel
	-- climb up / slide down the rope
	local reel = (if reelUp then 1 else 0) - (if reelDown then 1 else 0)
	local dbg = script:GetAttribute("DebugReel")
	if type(dbg) == "number" then
		reel = dbg
	end
	if reel ~= 0 then
		local L = rope.constraint.Length - reel * C.RopeClimbSpeed * dt
		if reel < 0 and workspace:Raycast(rp, -UP * C.RopeGroundClear, params) then
			L = rope.constraint.Length
		end
		rope.constraint.Length = clamp(L, C.RopeMinLength, C.RopeMaxLength)
	end
	-- hang along the rope, facing where the camera looks
	local cam = workspace.CurrentCamera
	local fwd = flat(cam.CFrame.LookVector) or flat(root.CFrame.LookVector) or Vector3.zAxis
	local look = fwd - upv * fwd:Dot(upv)
	if look.Magnitude > 0.05 then
		alignOri.CFrame = CFrame.lookAt(Vector3.zero, look.Unit, upv)
	end
	if jumpQueued then
		jumpQueued = false
		releaseRope(true)
		return
	end
	setPose("rope", 1)
end

local function findRopeAnchor(minRise)
	local rp = root.Position
	local look = workspace.CurrentCamera.CFrame.LookVector
	local face = flat(root.CFrame.LookVector) or Vector3.zero
	local best, bestScore = nil, math.huge
	for _, a in CollectionService:GetTagged("RopeAnchor") do
		if a:IsA("BasePart") and a:IsDescendantOf(workspace) then
			local d = a.Position - rp
			local dist = d.Magnitude
			if dist <= C.RopeRange and d.Y > (minRise or C.RopeMinRise) then
				-- in view of the camera, or ahead of where you're facing / jumping
				local facing = math.max(d.Unit:Dot(look), (flat(d) or Vector3.zero):Dot(face) * 0.8)
				if facing > 0.2 and not workspace:Raycast(rp, d - d.Unit * 0.9, params) then
					local score = dist * (1.5 - facing)
					if score < bestScore then
						best, bestScore = a, score
					end
				end
			end
		end
	end
	return best
end

---------------------------------------------------------------- takedowns
local function findTakedownTarget()
	local hands = ledge.point + UP * 1.5 - ledge.normal * 0.8
	for _, p in workspace:GetPartBoundsInRadius(hands, C.TakedownRange, npcOverlap) do
		local m = p:FindFirstAncestorOfClass("Model")
		local h = m and m:FindFirstChildOfClass("Humanoid")
		if h and h.Health > 0 and not Players:GetPlayerFromCharacter(m) and not m:GetAttribute(Attr.BeingPulled) then
			local hrp = m:FindFirstChild("HumanoidRootPart")
			if hrp and hrp.Position.Y > ledge.y + 0.5 then
				return m
			end
		end
	end
	return nil
end

local function doTakedown()
	local m = targets.takedown
	if not m or move or mode ~= "ledge" then
		return
	end
	targets.takedown = nil
	setHangAim(false)
	setPose("takedown", 1, true)
	actionEvent:FireServer("takedown", m)
	-- hold still on the ledge while the clip plays
	startMove(targetCF, Anim.CLIPS.takedown.length, 0)
end

---------------------------------------------------------------- input
function readStick()
	local dbg = script:GetAttribute("DebugMove")
	if typeof(dbg) == "Vector3" then
		return dbg
	end
	if controls then
		return controls:GetMoveVector()
	end
	-- fallback: rebuild a camera-relative stick from the humanoid's move direction
	local md = humanoid and humanoid.MoveDirection or Vector3.zero
	local cam = workspace.CurrentCamera
	local f = flat(cam.CFrame.LookVector) or Vector3.zAxis
	local r = flat(cam.CFrame.RightVector) or Vector3.xAxis
	return Vector3.new(md:Dot(r), 0, -md:Dot(f))
end

function worldMove(mv)
	local cam = workspace.CurrentCamera
	local f = flat(cam.CFrame.LookVector) or Vector3.zAxis
	local r = flat(cam.CFrame.RightVector) or Vector3.xAxis
	return r * mv.X - f * mv.Z
end

UserInputService.JumpRequest:Connect(function()
	if climbing and not MoveInput.jumpTracked() and os.clock() - lastJump > C.JumpDebounce then
		jumpQueued = true
		lastJump = os.clock()
	end
end)

local function airborne()
	if not humanoid then
		return false
	end
	local st = humanoid:GetState()
	return st == Enum.HumanoidStateType.Jumping or st == Enum.HumanoidStateType.Freefall
end

-- E / L1: rope, piton, or let go of the rope
local ropeQueued = nil -- time until which a ROPE press is still waiting to throw
local function doUse()
	if mode == "rope" then
		releaseRope(false)
		return
	end
	if climbing or not root then
		return
	end
	if targets.rope and airborne() then
		attachRope(targets.rope)
	elseif targets.piton then
		stabPiton(targets.piton)
	elseif targets.rope and humanoid then
		-- on the ground: jump at it, and the rope goes the moment you're in the air
		ropeQueued = os.clock() + C.RopeQueueTime
		humanoid:ChangeState(Enum.HumanoidStateType.Jumping)
	elseif airborne() then
		-- pressed a moment before it came in reach: throw as soon as it does
		ropeQueued = os.clock() + C.RopeQueueTime * 0.5
	end
end

local useBound, pullBound = false, false
local function useAction(_, inputState)
	if inputState == Begin then
		doUse()
	end
	return Enum.ContextActionResult.Sink
end
local function pullAction(_, inputState)
	if inputState == Begin then
		doTakedown()
	end
	return Enum.ContextActionResult.Sink
end

local function bindUse(on, title)
	if on ~= useBound then
		useBound = on
		if on then
			ContextActionService:BindActionAtPriority("UC_Use", useAction, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.E, Enum.KeyCode.ButtonL1)
		else
			ContextActionService:UnbindAction("UC_Use")
		end
	end
	if on then
		ContextActionService:SetTitle("UC_Use", title)
	end
end

local function bindPull(on)
	if on == pullBound then
		return
	end
	pullBound = on
	if on then
		ContextActionService:BindActionAtPriority("UC_Pull", pullAction, false, Enum.ContextActionPriority.High.Value, Enum.KeyCode.F, Enum.KeyCode.ButtonX)
		ContextActionService:SetTitle("UC_Pull", "PULL")
	else
		ContextActionService:UnbindAction("UC_Pull")
	end
end

-- touch buttons (phones / tablets): the action you can do right now, drop, and rope climbing
TB.add("climbUse", { label = "ROPE", slot = 1, onPress = function()
	doUse()
end })
TB.add("climbPull", { label = "PULL", slot = 1, onPress = function()
	doTakedown()
end })
TB.add("climbDrop", { label = "DROP", slot = 2, onPress = function()
	if climbing and not move then
		dropNow()
	end
end })
TB.add("ropeUp", { label = "\u{25B2}", slot = 6, onPress = function()
	reelUp = true
end, onRelease = function()
	reelUp = false
end })
TB.add("ropeDown", { label = "\u{25BC}", slot = 4, onPress = function()
	reelDown = true
end, onRelease = function()
	reelDown = false
end })

local function updateTargets(now)
	local air = airborne()
	targets.rope, targets.piton = nil, nil
	if not climbing then
		-- a throw that's waiting (ROPE pressed on the ground) takes any anchor above you, not just well above
		targets.rope = findRopeAnchor(if ropeQueued then 0.5 else nil)
		if air and now >= regrabAt - 0.2 then
			targets.piton = findPitonSpot()
		end
	end
	if mode == "ledge" and not move and ledge and not ledge.piton then
		if now - targets.lastScan > 0.15 then
			targets.lastScan = now
			targets.takedown = findTakedownTarget()
		end
	else
		targets.takedown = nil
	end

	-- a ROPE press that's waiting: throw the moment you're airborne with an anchor in reach
	if ropeQueued then
		if now > ropeQueued or climbing or mode == "rope" then
			ropeQueued = nil
		elseif targets.rope and air then
			ropeQueued = nil
			attachRope(targets.rope)
		end
	end

	-- input for whatever can be done right now (ROPE shows whenever an anchor is in reach, on the ground too:
	-- pressing it there jumps and throws)
	local useOn, useTitle = true, nil
	if mode == "rope" then
		useTitle = "LET GO"
	elseif targets.piton then
		useTitle = "PITON"
	elseif targets.rope then
		useTitle = "ROPE"
	else
		useOn = false
	end
	bindUse(useOn, useTitle)
	bindPull(targets.takedown ~= nil)
	TB.show("climbUse", useOn, useTitle, mode ~= "rope")
	TB.show("climbPull", targets.takedown ~= nil, nil, true)
	TB.show("climbDrop", climbing and not move and mode ~= "rope")
	TB.show("ropeUp", mode == "rope")
	TB.show("ropeDown", mode == "rope")
	if character and character:GetAttribute(Attr.ClimbMode) ~= mode then
		character:SetAttribute(Attr.ClimbMode, mode)
	end

	-- Uncharted-style prompt: one small button, floating on the thing you can use (nothing while you're on a rope)
	local shown, kbd, padKey, dim, offset = nil, K.E, K.ButtonL1, false, nil
	if targets.takedown then
		shown = targets.takedown:FindFirstChild("Head") or targets.takedown.PrimaryPart
		kbd, padKey, offset = K.F, K.ButtonX, Vector3.new(0, 1.4, 0)
	elseif targets.piton then
		pitonMarker.WorldPosition = targets.piton.point + targets.piton.normal * 0.35
		shown = pitonMarker
	elseif targets.rope and mode ~= "rope" then
		shown, dim = targets.rope, not air
	end
	Prompts.hideWorldExcept(shown)
	if shown then
		Prompts.world(shown, kbd, padKey, true, dim, offset)
	end
	-- Uncharted-style hints listing the controls that apply right now (right of screen centre)
	local hint = {}
	if mode == "rope" then
		hint = {
			{ kbd = K.Space, pad = K.ButtonA, text = "Jump off" },
			{ kbd = { K.R, K.F }, pad = { K.DPadUp, K.DPadDown }, text = "Climb up / down" },
		}
	elseif targets.takedown then
		hint = { { kbd = K.F, pad = K.ButtonX, text = "Pull down" } }
	elseif targets.piton then
		hint = { { kbd = K.E, pad = K.ButtonL1, text = "Piton" } }
	elseif targets.rope and air then
		hint = { { kbd = K.E, pad = K.ButtonL1, text = "Throw rope" } }
	end
	Prompts.hints(hint)

	-- debug hooks for testing
	if script:GetAttribute("DebugUse") then
		script:SetAttribute("DebugUse", nil)
		doUse()
	end
	if script:GetAttribute("DebugPull") then
		script:SetAttribute("DebugPull", nil)
		doTakedown()
	end
end

---------------------------------------------------------------- jumps
-- a hold across the gap behind you, facing you (the sign across an alley): something to kick off to
local function ledgeBehind()
	local n = ledge.normal
	-- the nearest hold across the gap: first one about level with the hands or a bit below, then anything in reach
	for _, band in { { -4, 1.5 }, { -7, 3 } } do
		for d = 1.5, C.EjectReach, 0.75 do
			local l = findLedge(ledge.point + n * d, n, ledge.y + band[1], ledge.y + band[2])
			if l and l.normal:Dot(n) < -0.7 and hangClear(l) then
				return l
			end
		end
	end
	return nil
end

local function doJump(along, vertical, wm)
	local n = ledge.normal
	if vertical < -C.StickThreshold or wm:Dot(n) > 0.6 then
		local behind = ledgeBehind()
		if behind then
			-- kick off and turn in the air onto the hold across the gap (Uncharted's wall eject)
			leapTo(behind, "eject", 1)
			return
		end
		if vertical < -C.StickThreshold then
			local d = findLeapToward(along, vertical) or findDownLedge()
			if d then
				leapTo(d)
				return
			end
		end
		kickOff(n)
		return
	end
	if math.abs(along) > C.StickThreshold and math.abs(along) > vertical then
		local s = math.sign(along)
		local l = findLeapToward(along, vertical)
		if l then
			leapTo(l)
			return
		end
		if not ledge.piton and findLedge(ledge.point + tangentOf(ledge) * s * C.SideJumpShimmyFirst + ledge.normal * 1.2, -ledge.normal, ledge.y - C.ShimmyStepTolerance, ledge.y + C.ShimmyStepTolerance) then
			return -- nothing to leap to, but the ledge goes on that way: keep shimmying (faster while jump is held)
		end
		if ledge.piton then
			-- free jump sideways off the piton: stab another one in the air
			release(tangentOf(ledge) * s * C.PitonSideJump + UP * C.PitonJumpUp * 0.75 - n * 0.5, true, 0.12, nil, "leapside", s)
			return
		end
	end
	if not ledge.piton and tryMantle() then
		return
	end
	local up = (if vertical > C.StickThreshold then findLeapToward(along, vertical) else nil) or findUpLedge()
	if up then
		leapTo(up, if up.y > ledge.y + 0.5 then nil else "leapup", 1)
		return
	end
	if ledge.piton or pitonWallAbove() then
		-- leap straight up the piton wall; stab a piton in the air (E / L1)
		release(UP * C.PitonJumpUp - n * 0.5, true, 0.12, nil, "leapup")
		return
	end
	-- nothing in reach: hop in place (crouch, spring up, drop back onto the grip)
	local here = hangCF(ledge)
	setPose("hop", 1, true)
	startMove(here, 0.08, 0, function()
		startMove(here + UP * 0.6, 0.1, 0, function()
			startMove(here, 0.18, 0)
		end)
	end)
end

local function poleJump(along, vertical, wm, sMax)
	local p = pole
	local out = if p.kind == "pole" then flat(root.Position - p.center) else p.normal
	out = out or -flat(root.CFrame.LookVector)
	if vertical < -C.StickThreshold or wm:Dot(out) > 0.6 then
		kickOff(out)
		return
	end
	if math.abs(along) > C.StickThreshold then
		local s = math.sign(along)
		local side = root.CFrame.RightVector * s
		local pos = root.Position
		release(side * C.PoleSideJump + UP * C.PoleSideJumpUp + out * 3, true, 0.15, nil, "leapside", s)
		root.CFrame = CFrame.lookAt(pos, pos + side)
		return
	end
	if p.s >= sMax - 0.05 and poleTopExit() then
		return
	end
	-- shin up a bit faster
	local target = math.min(p.s + C.PoleHop, sMax)
	polePhase += (target - p.s) / (if p.kind == "ladder" then C.LadderStride else C.PoleStride)
	p.s = target
	setPose(p.kind, 1)
	startMove(poleCF(), 0.26, 0)
end

---------------------------------------------------------------- per-step logic
local function startAssist()
	if climbing or not (root and humanoid) or os.clock() < ejectUntil or (flow.vault and flow.vault.busy()) then
		return
	end
	-- the jump's arc: human-scale gravity (C.JumpGravity) instead of the world's, so it's a long Uncharted leap rather
	-- than a quick hop (airTick holds the difference off until you land or fall fast); same apex as JumpHeight
	-- (the Humanoid's own push comes after this, so airTick caps the take-off speed at arc.vy for the first moment)
	-- feet: where you stood the frame before you left the ground (by the time this runs the push may already have lifted
	-- you a frame's worth - a lot at a low frame rate)
	local fresh = flow.groundT ~= nil and os.clock() - flow.groundT < 0.25
	local y0 = if fresh then flow.groundY else root.Position.Y
	flow.arc = { t = os.clock(), vy = math.sqrt(2 * C.JumpGravity * C.JumpHeight), feet = y0 - (humanoid.HipHeight + root.Size.Y * 0.5) }
	do
		-- at a run the leap lunges forward and keeps that speed to the landing (a committed Uncharted leap)
		local v = root.AssemblyLinearVelocity
		local hv = Vector3.new(v.X, 0, v.Z)
		flow.arc.hv = hv -- the momentum the jump carries
		if hv.Magnitude > C.RunJumpMinSpeed then
			flow.arc.lunge = hv.Unit * math.min(hv.Magnitude * C.RunJumpBoost, C.RunJumpMaxSpeed) - hv
		end
	end
	if not hangDown then
		hangDown, grabReach = measureHangDown()
	end
	local rp = root.Position
	local mvw = worldMove(readStick())
	local base = if mvw.Magnitude > 0.3 then flat(mvw) else flat(root.CFrame.LookVector)
	if not base then
		return
	end
	local g = C.JumpGravity -- what the jump's arc feels (see above)
	local natural = C.JumpHeight -- a plain jump's height under the arc's gravity
	local maxY = math.min(rp.Y + natural + C.AssistExtraHeight + grabReach + C.GrabWindowAbove, flow.arc.feet + C.GroundJumpReach)
	local now = os.clock()
	local best, bestScore = nil, math.huge
	for _, ang in { 0, 22, -22 } do
		local dir = CFrame.Angles(0, rad(ang), 0):VectorToWorldSpace(base)
		for k = 0, C.AssistReach, 0.75 do
			-- close by, only edges above the waist; across a gap, edges down to a few studs below you too
			local minY = if k >= 2.5 then rp.Y - C.AssistDropMax else rp.Y + 1.2
			local l = findLedge(rp + dir * k, dir, minY, maxY)
			if l then
				if not (l.part == blockPart and now < blockUntil) then
					local hp = l.point + l.normal * C.HangOut
					local score = Vector3.new(hp.X - rp.X, 0, hp.Z - rp.Z).Magnitude + math.abs(ang) * 0.05
					if score < bestScore then
						best, bestScore = l, score
					end
				end
				break
			end
		end
	end
	if not best then
		return
	end
	local hp = best.point + best.normal * C.HangOut
	-- jump height needed for the hands to reach the edge at the top of the jump
	local needH = best.y - grabReach - rp.Y - C.GrabWindowAbove * 0.5
	local vy = nil
	if needH > natural then
		if needH > natural + C.AssistExtraHeight then
			return
		end
		vy = math.sqrt(2 * g * needH)
	end
	-- when do the raised hands come level with the edge? near the top of the jump for a high one, on the way
	-- down for one across a gap that's lower than your hands - the jump carries you over in exactly that time
	local v0 = vy or math.sqrt(2 * g * math.max(natural, 0.5))
	local below = (rp.Y + grabReach) - (best.y - C.GrabWindowAbove * 0.5)
	local tReach = if below > 0 then (v0 + math.sqrt(v0 * v0 + 2 * g * below)) / g * 0.92 else v0 / g * 0.9
	if below > 0 and below < C.GrabWindowBelow + C.RisingExtraBelow - 0.4 then
		-- a low hold (about head height): get there on the way up and catch it rising, rather than arriving just as
		-- the feet come down on the ground
		tReach = v0 / g * 0.5
	end
	local horiz = Vector3.new(hp.X - rp.X, 0, hp.Z - rp.Z)
	assist = {
		target = hp,
		-- never slower than the jump would fly anyway: a ledge ahead doesn't put the brakes on in the air (you get to
		-- the wall a little early and the hands take the edge as you come level with it)
		speed = math.clamp(horiz.Magnitude / math.max(tReach, 0.2), math.min(flow.arc.hv.Magnitude, C.RunJumpMaxSpeed), C.AssistMaxSpeed),
		vy = vy,
		startT = now,
		untilT = now + tReach + 0.5,
	}
	if vy and flow.arc then
		flow.arc.vy = vy -- a higher jump for the ledge: the arc takes off that fast
	end
	if flow.arc then
		flow.arc.lunge = nil -- the assist steers this jump onto the ledge
	end
end

local function tryGrab(now, dt)
	if now < regrabAt then
		return
	end
	-- only while jumping or falling (FloorMaterial lags a couple of studs behind a jump, so use the state)
	if not airborne() then
		return
	end
	if not hangDown then
		hangDown, grabReach = measureHangDown()
	end
	local v = root.AssemblyLinearVelocity
	local rp = root.Position
	local handY = rp.Y + grabReach
	-- while rising, also accept edges at chest height (jumping at a wall you can climb straight onto)
	local below = C.GrabWindowBelow + (if v.Y > 0 then C.RisingExtraBelow else 0)
	local minY = math.max(handY - below + math.min(v.Y, 0) * dt, rp.Y + C.MinLedgeAboveRoot)
	local maxY = handY + C.GrabWindowAbove
	if flow.arc then
		maxY = math.min(maxY, flow.arc.feet + C.GroundJumpReach) -- jumping from the ground: nothing over 3.5 m up (Uncharted)
	end
	local dirs = {}
	local look = flat(root.CFrame.LookVector)
	if look then
		table.insert(dirs, look)
	end
	local wm = worldMove(readStick())
	if wm.Magnitude > 0.3 then
		table.insert(dirs, flat(wm))
	end
	local fv = flat(v)
	if fv and Vector3.new(v.X, 0, v.Z).Magnitude > 6 then
		table.insert(dirs, fv)
	end
	for _, dir in dirs do
		local l = findLedge(rp, dir, minY, maxY)
		if l and not (l.part == blockPart and now < blockUntil) then
			if feetBlocked(l) then
				-- low wall: no room to hang, so climb straight up onto it (or don't grab at all)
				beginClimb(l)
				move = nil
				if not tryMantle() then
					release(v, false, 0.4)
				end
				return
			elseif hangClear(l) then
				beginClimb(l)
				return
			end
		end
	end
	local p = findPole(rp, dirs, now)
	if p then
		beginPole(p)
	end
end

-- walking into a ladder gets you on it
local function tryLadderWalk(now)
	if now < regrabAt or humanoid.FloorMaterial == Enum.Material.Air then
		return
	end
	local md = humanoid.MoveDirection
	if md.Magnitude < 0.5 then
		return
	end
	local rp = root.Position
	for _, part in CollectionService:GetTagged("ClimbLadder") do
		if part:IsA("BasePart") and (part.Position - rp).Magnitude < part.Size.Magnitude / 2 + 3 and not (part == blockPart and now < blockUntil) then
			local info = poleInfo(part, "ladder")
			if info then
				local rel = rp - info.center
				local sgn = if rel:Dot(info.normalAxis) >= 0 then 1 else -1
				local n = flat(info.normalAxis * sgn)
				local dist = rel:Dot(info.normalAxis) * sgn - info.thin
				if n and dist > 0 and dist < C.LadderGap + 0.8 and math.abs(rel:Dot(info.widthAxis)) < info.width + 0.3 and md:Dot(-n) > 0.6 then
					info.normal = n
					info.s = clamp(rel:Dot(info.axis), -info.half + C.PoleBottomClear, info.half - C.PoleTopClear)
					beginPole(info)
					return
				end
			end
		end
	end
end

local function computeAimPoint()
	local cf = workspace.CurrentCamera.CFrame
	local dir = cf.LookVector * 400
	local hit = workspace:Raycast(cf.Position, dir, params)
	return if hit then hit.Position else cf.Position + dir
end

-- where the free arm points while aiming from a hang: what the camera aims at, except the wall you're hanging on
-- (aiming along it would bend the arm back into it) or something right in front of the camera
local function hangAimPoint()
	local cf = workspace.CurrentCamera.CFrame
	local p = computeAimPoint()
	if ledge and (math.abs((p - ledge.point):Dot(ledge.normal)) < C.HangAimWallClear or (p - cf.Position).Magnitude < 6) then
		return cf.Position + cf.LookVector * 300
	end
	return p
end

-- peeking round the edge of your cover from a hang -----------------------------------------------------------
local Rig = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Rig"))
local PeekHandGrip = require(script:WaitForChild("HandGrip"))

-- the right shoulder in root space (rest pose), the arm's reach (shoulder to wrist) and where a gripping wrist sits
-- relative to the lip (out from the wall, up from the top)
local function measurePeekRig()
	local lt = character and character:FindFirstChild("LowerTorso")
	local rootJ = lt and lt:FindFirstChild("Root")
	local by = jointByName
	local hand = character and character:FindFirstChild("RightHand")
	if not (rootJ and by and by.Waist and by.RightShoulder and by.RightElbow and by.RightWrist and hand) then
		return nil
	end
	local r0, r1 = Rig.jointFrame(rootJ)
	local w0, w1 = Rig.jointFrame(by.Waist)
	local s0, s1 = Rig.jointFrame(by.RightShoulder)
	local e0, e1 = Rig.jointFrame(by.RightElbow)
	local x0, x1 = Rig.jointFrame(by.RightWrist)
	local arm = (s1.Position - e0.Position).Magnitude + (e1.Position - x0.Position).Magnitude
	local wo, wu = PeekHandGrip.gripWristOffset(hand, by.RightWrist)
	return { rootJ = rootJ, arm = arm, wristOut = wo, wristUp = wu }
end

-- the holding shoulder (1 right / -1 left) in root space, in the pose the body is in now (the hang-aim clip twists
-- the waist, which carries the shoulder round)
local function peekShoulderLocal(side)
	local rootJ, waist = peek.rig.rootJ, jointByName.Waist
	local sh = jointByName[if side == 1 then "RightShoulder" else "LeftShoulder"]
	local r0, r1 = Rig.jointFrame(rootJ)
	local w0, w1 = Rig.jointFrame(waist)
	local s0 = Rig.jointFrame(sh)
	return (r0 * rootJ.Transform * r1:Inverse() * w0 * waist.Transform * w1:Inverse() * s0).Position
end

-- where the holding hand grips while peeking: past the middle of the hang toward the edge you peek round, as far
-- as the hold goes
local function peekGripPoint()
	local t = tangentOf(ledge)
	local want = aimSide * C.PeekReach
	local p = ledge.part
	if p then
		local lt = p.CFrame:VectorToObjectSpace(t)
		local half = math.abs(lt.X) * p.Size.X * 0.5 + math.abs(lt.Y) * p.Size.Y * 0.5 + math.abs(lt.Z) * p.Size.Z * 0.5
		local c = (ledge.point - p.Position):Dot(t)
		want = math.clamp(want, -half - c + 0.25, half - c - 0.25)
	end
	return ledge.point + t * want
end

-- the hang target while peeking: hanging from that one hand at full stretch, the body swung out round the edge
-- toward the aim side and rolled so the arm (overhead in the clip) runs straight up to the grip
local function peekCF(cf)
	if peek.w < 0.001 or not ledge or not peek.rig then
		return cf
	end
	local n, t = ledge.normal, tangentOf(ledge)
	local hold = -aimSide -- the holding hand's side
	local th = math.rad(C.PeekSwing)
	local lean = math.rad(C.PeekLean)
	local arm = peek.rig.arm * 0.998 -- reaching out: the arm locked all but straight
	-- from the gripping wrist (where it sits on the lip) to the shoulder: out from the wall, then down and round
	local W = peekGripPoint() + n * peek.rig.wristOut + UP * peek.rig.wristUp
	local outD = math.clamp(C.PeekShoulderOut - peek.rig.wristOut, 0, arm * 0.7)
	local inPlane = math.sqrt(math.max(arm * arm - outD * outD, 0.01))
	local shoulder = W + n * outD + (-UP * math.cos(th) + t * (aimSide * math.sin(th))) * inPlane
	local s = if CFrame.fromAxisAngle(n, lean):VectorToWorldSpace(UP):Dot(t) * hold >= 0 then 1 else -1
	local rot = CFrame.fromAxisAngle(n, lean * s) * cf.Rotation * CFrame.Angles(0, math.rad(C.PeekTurn) * -aimSide, 0)
	peek.roll = lean * s
	local root = shoulder - rot:VectorToWorldSpace(peekShoulderLocal(hold))
	local w = peek.w * peek.w * (3 - 2 * peek.w)
	return cf:Lerp(CFrame.new(root) * rot * motionCF():Inverse(), w)
end

local function climbStep(now, dt)
	-- on something that moves (the sinking, leaning building): the grip moves with it before anything is worked out
	-- from it, or shimmying along it loses the part's motion every frame and the hands slide back along the hold
	track(ledge)
	local mv = readStick()
	local wm = worldMove(mv)
	local t = tangentOf(ledge)
	local along = wm:Dot(t)
	local vertical = -mv.Z

	-- crumbling holds: they shake for a moment and then give way
	local part = ledge.part
	if part and not ledge.piton and part:GetAttribute(Attr.Crumble) then
		if not crumble or crumble.part ~= part then
			crumble = { part = part, t0 = now, dur = tonumber(part:GetAttribute(Attr.Crumble)) or 1.2 }
			actionEvent:FireServer("crumble", part)
		elseif now - crumble.t0 >= crumble.dur then
			release(ledge.normal * 2, true, 0.35, nil, "drop")
			blockPart, blockUntil = part, now + C.CrumbleBlock
			return
		end
	else
		crumble = nil
	end

	-- aiming from the hang: one hand on the ledge, the other pointed where the camera aims
	local wasAiming = hangAim
	setHangAim(cameraScript ~= nil and cameraScript:GetAttribute(Attr.AimInput) == true)
	if hangAim then
		jumpQueued = false
		shimmyVel = 0
		aimPoint = hangAimPoint()
		-- the hand that shoots: chosen from where the camera points when you start aiming (right unless clearly to the
		-- left), then kept - anything roughly out from the wall is fine with either hand. It only swaps when you aim well
		-- across to the other side, and not twice in a row, so the body and gun don't flip about while you aim
		local look = flat(workspace.CurrentCamera.CFrame.LookVector) or -ledge.normal
		local across = look:Dot(t)
		-- aiming at the wall itself means at enemies behind your cover: peek round its edge on the aim side.
		-- Then a small turn across is enough to pick the other edge
		local peeking = look:Dot(-ledge.normal) > C.PeekForward
		local switchAt = if peeking then C.PeekSwitch else C.HangAimSwitch
		local side = aimSide
		if not wasAiming then
			side = if across < -switchAt then -1 else 1
			peek.sideAt = now
			peek.w = 0
		elseif now - peek.sideAt > C.HangAimSwitchHold and across * aimSide < -switchAt then
			side = -aimSide
		end
		if side ~= aimSide then
			peek.w = 0 -- swing back in and out the other side
		end
		peek.w = approach(peek.w, if peeking then 1 else 0, C.PeekRate, dt)
		if side ~= aimSide then
			aimSide, peek.sideAt = side, now
			aimW = 0 -- the new arm eases up onto the target
		end
		character:SetAttribute(Attr.AimSide, aimSide)
		setPose("hangaim", aimSide)
		braced = peek.w < 0.5 and wallBelow(hangCF(ledge))
		setTarget(targetCF:Lerp(peekCF(hangCF(ledge)), 1 - exp(-C.HangFollowRate * dt)))
		return
	end
	peek.w = 0

	if jumpQueued then
		jumpQueued = false
		doJump(along, vertical, wm)
		return
	end

	-- HOLDING JUMP (held down since you got on this wall): leap straight to the next hold the stick points at, again as
	-- soon as the hands are on it
	local fast = flow.jumpWasHeld and flow.jumpHoldStart >= flow.climbSince
	if fast and not ledge.piton and now - flow.moveEndedAt >= C.ChainDelay and math.max(math.abs(along), math.abs(vertical)) > C.StickThreshold then
		local l = findLeapToward(along, vertical)
		if l then
			vHold, flow.reachT = 0, 0
			leapTo(l)
			return
		end
		-- no other hold that way: leap along the one you're on, as far as it goes (a side leap's reach at most), so a long
		-- ledge is crossed in bounds to its end instead of hand over hand. Under SideJumpMin left of it, you shimmy
		if math.abs(along) > C.StickThreshold and math.abs(along) >= math.abs(vertical) then
			local s = math.sign(along)
			local dirMove = t * s
			local lo, hi = ledge.y - C.ShimmyStepTolerance, ledge.y + C.ShimmyStepTolerance
			for d = C.SideJumpReach, C.SideJumpMin, -0.5 do
				local p = ledge.point + dirMove * d
				local h = findLedge(p + ledge.normal * 1.2, -ledge.normal, lo, hi)
				-- (the leading hand has to land on it too, as when shimmying: not hanging off the end)
				if h and h.normal:Dot(ledge.normal) > 0.8 and hangClear(h)
					and findLedge(p + dirMove * C.EdgeMargin + ledge.normal * 1.2, -ledge.normal, lo, hi) then
					vHold, flow.reachT = 0, 0
					leapTo(h, "leapside", s)
					return
				end
			end
		end
	end

	local want = 0
	local reaching = false
	reachDir, reachUp = 0, false
	flow.reachTo = nil
	if not ledge.piton then
		if math.abs(vertical) > 0.6 and math.abs(vertical) > math.abs(along) * 1.2 then
			-- up / down: climb between close holds; up at a standable top pulls up onto it
			vHold += dt
			if vHold >= C.StickHoldTime then
				if vertical > 0 then
					if tryMantle() then
						vHold = 0
						return
					end
					local l = findStepLedge(along, 1)
					if l then
						vHold = 0
						stepTo(l, "climbup", nextHand(), C.StepTime)
						return
					end
					-- a hold higher up, in leaping reach: reach for it, then leap
					local up = findLeapToward(along, vertical) or findUpLedge()
					reachUp = up ~= nil
					flow.reachTo = up
					if up then
						reaching = true
						flow.reachT += dt
						if flow.reachT >= C.AutoLeapTime then
							vHold, flow.reachT = 0, 0
							leapTo(up)
							return
						end
					end
				else
					local l = findStepLedge(along, -1)
					if l then
						vHold = 0
						stepTo(l, "climbdown", nextHand(), C.StepDownTime)
						return
					end
					-- a hold further down in reach: after a moment, drop down to it
					local d = findLeapToward(along, vertical) or findDownLedge()
					if d then
						reaching = true
						flow.reachT += dt
						if flow.reachT >= C.AutoLeapTime then
							vHold, flow.reachT = 0, 0
							leapTo(d)
							return
						end
					end
				end
			end
		else
			vHold = 0
			if math.abs(along) > C.StickThreshold and math.abs(along) >= math.abs(vertical) * 0.6 then
				want = math.sign(along) * math.min(1, math.abs(along))
			end
		end
	end
	-- at the end of a hold, reaching for the next one: stay reaching while the stick keeps pushing that way. No tiny
	-- shimmy steps in between - they flicked the pose between reaching, shimmying and hanging (the arms jerking in and
	-- out) and restarted the reach
	if flow.reachSide ~= 0 and math.sign(want) ~= flow.reachSide then
		flow.reachSide = 0
	end
	local pace = if fast then C.FastShimmy else 1
	shimmyVel = if flow.reachSide ~= 0 then 0 else approach(shimmyVel, want * C.ShimmySpeed * pace, C.ShimmyAccel * pace, dt)
	if math.abs(shimmyVel) > 0.05 or flow.reachSide ~= 0 then
		-- hand over hand, on a steady beat: a hand reaches while the body barely moves, then both hands pull and the
		-- body slides along under them (the pull's share of the travel is a raised-cosine pulse; averages to 1)
		local q = ((shimmyPhase + C.ShimmyPullLead) % 0.5) / 0.5 -- 0-0.5 reaching, 0.5-1 pulling
		local pull = if q >= 0.5 then 2 * (1 - math.cos(2 * math.pi * (q - 0.5) * 2)) else 0
		local step = shimmyVel * dt * (C.ShimmyGlide + (1 - C.ShimmyGlide) * pull)
		if flow.reachSide == 0 and shimmy(step) then
			shimmyPhase += math.abs(shimmyVel) * dt / C.ShimmyStride
		else
			shimmyVel = 0
			if want ~= 0 then
				local s = math.sign(want)
				-- a small gap: reach across to the next hold; a big one: reach toward it, and after a moment leap
				local l = findStepLedge(s, 0)
				if l then
					stepTo(l, "climbside", s, C.StepSideTime)
					return
				end
				local target = findSideLedge(s, vertical)
				flow.reachSide = if target then s else 0
				if target then
					reachDir = s
					flow.reachTo = target
					reaching = true
					flow.reachT += dt
					if flow.reachT >= C.AutoLeapTime then
						flow.reachT = 0
						leapTo(target)
						return
					end
				end
			end
		end
	end
	if not reaching then
		flow.reachT = 0
	end
	if script:GetAttribute("DebugTrace") then
		local lp = if ledge.part then ledge.part.CFrame:PointToObjectSpace(ledge.point) else Vector3.zero
		script:SetAttribute("DebugState", string.format("part %s local (%.2f,%.2f,%.2f) along %.2f vert %.2f want %.2f shimmyVel %.2f reaching %s reachT %.2f fast %s move %s",
			ledge.part and ledge.part.Name or "?", lp.X, lp.Y, lp.Z, along, vertical, want, shimmyVel, tostring(reaching), flow.reachT, tostring(fast), tostring(move ~= nil)))
	end
	if move then
		return
	end
	braced = wallBelow(hangCF(ledge))
	if math.abs(shimmyVel) > 0.3 then
		setPose("shimmy", if shimmyVel > 0 then 1 else -1)
	elseif crumble and now - crumble.t0 > 0.15 then
		setPose("struggle", 1)
	elseif reachDir ~= 0 then
		setPose("reachside", reachDir, nil, flow.reachTo)
	elseif reachUp then
		setPose("reachup", 1, nil, flow.reachTo)
	elseif not animPlayer:isBusy() then
		setPose(if ledge.piton then "pitonhang" else "hang", 1)
	end
	setTarget(targetCF:Lerp(hangCF(ledge), 1 - exp(-C.HangFollowRate * dt)))
end

local function poleStep(now, dt)
	local p = pole
	local mv = readStick()
	local wm = worldMove(mv)
	local vertical = -mv.Z
	local right = root.CFrame.RightVector
	local along = wm:Dot(right)
	local sMin, sMax = -p.half + C.PoleBottomClear, p.half - C.PoleTopClear
	if jumpQueued then
		jumpQueued = false
		poleJump(along, vertical, wm, sMax)
		return
	end
	local want = 0
	if math.abs(vertical) > C.StickThreshold and math.abs(vertical) >= math.abs(along) * 0.7 then
		want = if vertical > 0 then C.PoleClimbSpeed * math.min(1, vertical) else -C.PoleDownSpeed * math.min(1, -vertical)
	end
	p.vel = approach(p.vel, want, 14, dt)
	local s = p.s + p.vel * dt
	if s >= sMax then
		s = sMax
		if vertical > 0.5 and poleTopExit() then
			return
		end
		p.vel = math.min(p.vel, 0)
	elseif s <= sMin then
		s = sMin
		if vertical < -0.5 and workspace:Raycast(root.Position, -UP * (humanoid.HipHeight + root.Size.Y * 0.5 + 0.8), params) then
			-- reached the ground: step off
			release(Vector3.zero, true, 0.5, Enum.HumanoidStateType.Running)
			return
		end
		p.vel = math.max(p.vel, 0)
	end
	local stride = if p.kind == "ladder" then C.LadderStride else C.PoleStride
	polePhase += (s - p.s) / stride
	p.s = s
	local turning = false
	if p.kind == "pole" and want == 0 and math.abs(along) > C.StickThreshold then
		-- circle the pipe (unless something is in the way)
		local tangentDir = Vector3.new(-math.sin(p.angle), 0, math.cos(p.angle))
		local sgn = if tangentDir:Dot(right) >= 0 then 1 else -1
		local oldAngle = p.angle
		p.angle += along * C.PoleTurnSpeed * dt * sgn
		if #workspace:GetPartBoundsInRadius(poleCF().Position, C.BodyRadius * 0.85, overlap) > 0 then
			p.angle = oldAngle
		else
			turning = true
			polePhase += math.abs(along) * dt * 0.8
		end
	end
	if math.abs(p.vel) > 0.4 or turning then
		setPose(p.kind, 1)
	else
		setPose(p.kind .. "idle", 1)
	end
	setTarget(targetCF:Lerp(poleCF(), 1 - exp(-C.HangFollowRate * dt)))
end

local function climbTick(now, dt)
	if script:GetAttribute("DebugJump") then
		script:SetAttribute("DebugJump", nil)
		jumpQueued = true
	end
	-- whatever is giving way sets LetGo every frame, so a move already under way finishes first (and a leap
	-- that gets you off the falling wall in time saves you)
	if character and character:GetAttribute(Attr.LetGo) then
		character:SetAttribute(Attr.LetGo, nil)
		if not move then
			shakeOff()
			return
		end
	end
	if script:GetAttribute("DebugDrop") then
		script:SetAttribute("DebugDrop", nil)
		if not move then
			dropNow()
			return
		end
	end
	if Swing.on then
		if mode == "ledge" and ledge then
			Swing.step(dt, ledge.point, ledge.normal, tangentOf(ledge))
		else
			Swing.reset()
		end
	end
	if move then
		setHangAim(false)
		-- a jump pressed mid-move (mid-leap) isn't lost: it goes as soon as the hands are on the next hold
		if jumpQueued then
			flow.jumpPending = true
		end
		jumpQueued = false
		stepMove(dt)
		return
	end
	if flow.jumpPending and now - flow.moveEndedAt >= C.ChainDelay then
		jumpQueued = true
		flow.jumpPending = false
	end
	if mode == "ledge" then
		climbStep(now, dt)
	elseif mode == "pole" then
		poleStep(now, dt)
	elseif mode == "rope" then
		ropeStep(now, dt)
	end
end

local function airTick(now, dt)
	-- a jump's arc: hold off the part of the world's gravity a jump shouldn't feel (C.JumpGravity) until you land or are
	-- falling fast - a long drop after a jump falls at full speed. An upward force does it (ArcForce on the root), so the
	-- arc is the same at any frame rate.
	local arc = flow.arc
	local vf = flow.arcForce
	if arc then
		local v = root.AssemblyLinearVelocity
		local age = now - arc.t
		-- landed: by the Humanoid's state (FloorMaterial still reads the floor for the first couple of studs of a jump)
		if (not airborne() and age > 0.1) or v.Y < -C.JumpArcMaxFall or age > 3 or root.Anchored then
			flow.arc = nil
		else
			if not (vf and vf.Parent == root) then
				local att = root:FindFirstChild("ArcAttachment") or Instance.new("Attachment")
				att.Name = "ArcAttachment"
				att.Parent = root
				vf = root:FindFirstChild("ArcForce") or Instance.new("VectorForce")
				vf.Name = "ArcForce"
				vf.Attachment0 = att
				vf.RelativeTo = Enum.ActuatorRelativeTo.World
				vf.ApplyAtCenterOfMass = true
				vf.Parent = root
				flow.arcForce = vf
			end
			-- up at JumpGravity, down quicker (JumpFallGravity) so it comes down with weight - except a jump being steered
			-- onto a ledge, whose timing was worked out under JumpGravity
			local gArc = if v.Y < 0 and not assist then C.JumpFallGravity else C.JumpGravity
			vf.Force = UP * (root.AssemblyMass * (workspace.Gravity - gArc))
			vf.Enabled = true
			local vy = v.Y
			if age < 0.15 then
				-- the take-off: the Humanoid pushes off at the arc's speed (GameSetup scales its JumpHeight), but the first frame
				-- flies under full gravity before the force is on - make that up (and an assisted jump takes off faster)
				vy = math.max(vy, arc.vy - C.JumpGravity * age)
			end
			-- momentum: the jump carries the speed it took off with. Letting go of the stick doesn't brake it; the stick only
			-- nudges it (JumpAirAccel - a little steering, a little slowing if you pull back, like Uncharted) and drifts a
			-- standing jump a little (JumpAirDrift). A running jump's push-off lunge builds up over the take-off.
			local hNow = Vector3.new(v.X, 0, v.Z)
			-- (a jump the assist is steering onto a ledge goes where the assist sends it; once that lets go it carries on
			-- from there)
			local h = if assist then hNow else (arc.hv or hNow)
			if age > 0.1 and hNow.Magnitude < h.Magnitude * 0.4 then
				h, arc.lunge = hNow, nil -- hit something: don't keep driving into it
			end
			if arc.lunge then
				local u = math.clamp(age / C.JumpPushTime, 0, 1)
				h += arc.lunge * (u - (arc.lungeU or 0))
				arc.lungeU = u
			end
			local mv = if assist then Vector3.zero else worldMove(readStick())
			if mv.Magnitude > 0.05 then
				local want = mv.Unit * math.max(h.Magnitude, C.JumpAirDrift * math.min(mv.Magnitude, 1))
				local d = want - h
				local maxD = C.JumpAirAccel * dt
				h += if d.Magnitude > maxD then d.Unit * maxD else d
			end
			arc.hv = h
			flow.steerWant = h -- held through the physics steps too, so the Humanoid's own air control can't brake it
			root.AssemblyLinearVelocity = Vector3.new(h.X, vy, h.Z)
		end
	end
	if not flow.arc and vf and vf.Enabled then
		vf.Enabled = false
	end
	-- kick-off: keep the backward push going against air control for a moment
	if now < ejectUntil then
		if humanoid.FloorMaterial == Enum.Material.Air then
			local v = root.AssemblyLinearVelocity
			root.AssemblyLinearVelocity = Vector3.new(ejectVel.X, v.Y, ejectVel.Z)
		else
			ejectUntil = 0
		end
	end
	-- jump assist: steer the jump onto the ledge it's aimed at
	if assist then
		if now > assist.untilT or (not airborne() and now - assist.startT > 0.15) then
			assist = nil
		else
			local rp = root.Position
			local v = root.AssemblyLinearVelocity
			local vy = v.Y
			if assist.vy and now - assist.startT < 0.12 and vy > 0 and vy < assist.vy then
				vy = assist.vy
			end
			local rem = Vector3.new(assist.target.X - rp.X, 0, assist.target.Z - rp.Z)
			local h = Vector3.zero
			if rem.Magnitude > 0.25 then
				h = rem.Unit * math.min(assist.speed, rem.Magnitude / math.max(dt, 1 / 120))
			end
			root.AssemblyLinearVelocity = Vector3.new(h.X, vy, h.Z)
			flow.steerWant = h
		end
	end
	tryGrab(now, dt)
	-- the steering above holds through the physics steps between frames too (a planar LinearVelocity, AirSteer), so a
	-- standing jump at a ledge across a gap still gets there at a low frame rate instead of the Humanoid braking it
	local sw = flow.steerWant
	flow.steerWant = nil
	local lv = flow.steer
	if sw and not climbing then
		if not (lv and lv.Parent == root) then
			local att = root:FindFirstChild("ArcAttachment") or Instance.new("Attachment")
			att.Name = "ArcAttachment"
			att.Parent = root
			lv = root:FindFirstChild("AirSteer") or Instance.new("LinearVelocity")
			lv.Name = "AirSteer"
			lv.Attachment0 = att
			lv.RelativeTo = Enum.ActuatorRelativeTo.World
			lv.VelocityConstraintMode = Enum.VelocityConstraintMode.Plane
			lv.PrimaryTangentAxis = Vector3.xAxis
			lv.SecondaryTangentAxis = Vector3.zAxis
			lv.Parent = root
			flow.steer = lv
		end
		lv.MaxForce = root.AssemblyMass * 400
		lv.PlaneVelocity = Vector2.new(sw.X, sw.Z)
		lv.Enabled = true
	elseif lv and lv.Enabled then
		lv.Enabled = false
	end
	if not climbing then
		tryLadderWalk(now)
	end
	-- airborne clips (kick-off, drop, leaps off things) end when they finish or the feet touch down
	if not climbing and poseKind ~= "" and poseKind ~= "slide" then
		local landed = humanoid.FloorMaterial ~= Enum.Material.Air and animPlayer:elapsed() > 0.25
		if now > airPoseUntil or landed then
			setPose("")
			airPoseUntil = 0
		end
	end
end

-- point the free arm at what the camera aims at
local function aimArm(dt)
	aimW = approach(aimW, if hangAim then 1 else 0, 12, dt)
	if aimW < 0.01 or not jointByName then
		return
	end
	local side = if aimSide == 1 then "Right" else "Left"
	local sh = jointByName[side .. "Shoulder"]
	if not (sh and sh.Parent) then
		return
	end
	local frame
	if sh:IsA("Motor6D") then
		if not sh.Part0 then
			return
		end
		frame = sh.Part0.CFrame * sh.C0
	else
		if not sh.Attachment0 then
			return
		end
		frame = sh.Attachment0.WorldCFrame
	end
	local d = aimPoint - frame.Position
	if d.Magnitude < 0.5 then
		return
	end
	sh.Transform = sh.Transform:Lerp(rotBetween(Vector3.new(0, -1, 0), frame:VectorToObjectSpace(d.Unit)), aimW)
	for _, n in { "Elbow", "Wrist" } do
		local j = jointByName[side .. n]
		if j and j.Parent then
			j.Transform = j.Transform:Lerp(CFrame.identity, aimW)
		end
	end
end

---------------------------------------------------------------- hands gripping the edge
-- see the HandGrip module: after the clip pose is on, hands at an edge are pulled onto it with arm IK
local GRIP_KINDS, gripHands = HandGrip.KINDS, HandGrip.gripHands
local STEP_KINDS = { climbup = true, climbdown = true, climbside = true } -- short climbs to a close hold
local gripState = {}

---------------------------------------------------------------- characters
local others = {}

local function nearestAnchor(pos)
	local best, bd = nil, C.RopeRange + 8
	for _, a in CollectionService:GetTagged("RopeAnchor") do
		if a:IsA("BasePart") then
			local d = (a.Position - pos).Magnitude
			if d < bd then
				best, bd = a, d
			end
		end
	end
	return best
end

local function watchOther(ch)
	if others[ch] then
		return
	end
	local o = { joints = {}, player = Anim.newPlayer(), weight = 0, phase = 0, braceW = 0, j = {}, r = {}, legs = {}, grip = {} }
	others[ch] = o
	local function onChange()
		local kind = ch:GetAttribute(Attr.ClimbPose) or ""
		if kind ~= "" then
			o.player:play(kind, ch:GetAttribute(Attr.ClimbPoseDir) or 1, true)
		end
	end
	o.conn = ch:GetAttributeChangedSignal(Attr.ClimbPoseT):Connect(onChange)
	onChange()
end

local function updateOther(ch, o, dt)
	local kind = ch:GetAttribute(Attr.ClimbPose) or ""
	o.weight = approach(o.weight, if kind ~= "" then 1 else 0, C.PoseBlendRate, dt)
	local hrp = ch:FindFirstChild("HumanoidRootPart")
	-- rope drawn from their hand to the anchor
	if kind == "rope" and hrp then
		if not o.beam then
			local anchor = nearestAnchor(hrp.Position)
			local h = handAttachment(ch)
			if anchor and h then
				o.beam = makeRopeBeam(anchorAttachment(anchor), h, h)
			end
		end
	elseif o.beam then
		o.beam:Destroy()
		o.beam = nil
	end
	if o.weight <= 0.01 then
		o.player:clear()
		return
	end
	if next(o.joints) == nil then
		o.joints, o.byName = cacheJoints(ch)
	end
	if hrp then
		local v = hrp.AssemblyLinearVelocity
		if kind == "shimmy" then
			-- same steady beat as their own client (they're moving along the ledge)
			o.phase += if math.abs(v:Dot(hrp.CFrame.RightVector)) > 0.2 then C.ShimmySpeed / C.ShimmyStride * dt else 0
		elseif kind == "pole" then
			o.phase += v.Y * dt / C.PoleStride
		elseif kind == "ladder" then
			o.phase += v.Y * dt / C.LadderStride
		end
	end
	local prog = 0
	if DRIVEN_TIME[kind] then
		prog = clamp((workspace:GetServerTimeNow() - (ch:GetAttribute(Attr.ClimbPoseT) or 0)) / DRIVEN_TIME[kind], 0, 1)
	end
	if o.player:update(dt, o.phase, prog, o.j, o.r) then
		-- feet on the wall if there's wall below them
		local want = 0
		if BRACE_KINDS[kind] and hrp and wallBelow(hrp.CFrame) then
			want = 1
		end
		o.braceW = approach(o.braceW, want, C.BraceBlendRate, dt)
		if o.braceW > 0.01 then
			bracedLegs(o.legs, o.phase, if kind == "shimmy" then 1 else 0)
			for name, cf in o.legs do
				o.j[name] = o.j[name]:Lerp(cf, o.braceW)
			end
		end
		applyJoints(o.joints, o.j, o.weight)
		if GRIP_KINDS[kind] and o.byName and o.weight > 0.5 then
			-- their hands reach for the hold they're leaping or reaching to, like your own (the server passes it on)
			local dir = ch:GetAttribute(Attr.ClimbPoseDir) or 1
			local airborne = hrp ~= nil and HandGrip.LEAPS[kind] == true and hrp.AssemblyLinearVelocity.Magnitude > 5
			local to, toN = ch:GetAttribute(Attr.ClimbPoseTo), ch:GetAttribute(Attr.ClimbPoseToN)
			local fly = nil
			if typeof(to) == "Vector3" and typeof(toN) == "Vector3" then
				local lead = if kind == "leapside" or STEP_KINDS[kind] then dir else 0
				local leadHand = if lead == 1 then o.grip.Right elseif lead == -1 then o.grip.Left else nil
				if STEP_KINDS[kind] and ch:GetAttribute(Attr.ClimbPoseT) and workspace:GetServerTimeNow() - ch:GetAttribute(Attr.ClimbPoseT) < (DRIVEN_TIME[kind] or 0.4) then
					fly = { point = to, normal = toN, lead = lead }
				elseif HandGrip.LEAPS[kind] and (airborne or (leadHand and leadHand.flew)) then
					fly = { point = to, normal = toN, lead = lead, only = if airborne then nil else lead }
				elseif kind == "reachside" or kind == "reachup" then
					local side = if kind == "reachside" then dir else 1
					fly = { point = to, normal = toN, lead = side, only = side }
				end
			end
			gripHands(ch, o.byName, o.grip, dt, if kind == "shimmy" then { phase = o.phase, dir = dir, stride = C.ShimmyStride } else nil,
				nil, kind, airborne, fly)
		end
	end
end

local function onCharacter(char)
	character = char
	humanoid = char:WaitForChild("Humanoid")
	root = char:WaitForChild("HumanoidRootPart")
	char:WaitForChild("UpperTorso", 5)
	char:WaitForChild("RightHand", 5)
	task.wait()
	joints, jointByName = cacheJoints(char)
	peek.rig = measurePeekRig()
	hangDown, grabReach = measureHangDown()
	mode, climbing, ledge, pole, rope, move, attach = nil, false, nil, nil, nil, nil, nil
	assist, crumble = nil, nil
	hangAim = false
	poseKind, poseWeight = "", 0
	airPoseUntil = 0
	Swing.reset()
	flow.jumpPending = false
	animPlayer:clear()
	refreshFilter()
	char:SetAttribute(Attr.Climbing, false)
	char:SetAttribute(Attr.HangAim, false)
	-- Roblox's built-in ladder climbing would grab walls with holds on them (they look like rungs to it)
	humanoid:SetStateEnabled(Enum.HumanoidStateType.Climbing, false)
	humanoid.StateChanged:Connect(function(_, new)
		-- a jump at a low wall becomes a vault / clamber (Vault); otherwise it's steered onto a ledge in reach
		if new == Enum.HumanoidStateType.Jumping and not climbing and not (flow.vault and flow.vault.jumpPressed(os.clock(), true)) then
			startAssist()
		end
	end)
end
player.CharacterAdded:Connect(onCharacter)
if player.Character then
	task.spawn(onCharacter, player.Character)
end
local function watchPlayer(p)
	if p == player then
		return
	end
	p.CharacterAdded:Connect(function(ch)
		task.defer(refreshFilter)
		watchOther(ch)
	end)
	if p.Character then
		watchOther(p.Character)
	end
end
for _, p in Players:GetPlayers() do
	watchPlayer(p)
end
Players.PlayerAdded:Connect(watchPlayer)
Players.PlayerRemoving:Connect(function()
	task.defer(refreshFilter)
end)

---------------------------------------------------------------- vaulting and clambering on foot (the Vault module)
flow.vault = require(script:WaitForChild("Vault")).new({
	C = C,
	params = params,
	overlap = overlap,
	get = function()
		return character, humanoid, root, jointByName
	end,
	setPose = setPose,
	climbing = function()
		return climbing or mode ~= nil
	end,
})

-- the roll (Uncharted 1: circle while moving): C, or B on a gamepad. While hanging the same keys drop you (UC_Drop is
-- bound over this then); standing still, or with nowhere to roll to, the press does nothing
ContextActionService:BindActionAtPriority("UC_Roll", function(_, inputState)
	if inputState == Begin and not climbing and flow.vault and flow.vault.roll() then
		return Enum.ContextActionResult.Sink
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.KeyCode.C, Enum.KeyCode.ButtonB)
-- testing: setting DebugRoll (true) on this script rolls, as the button would
script:GetAttributeChangedSignal("DebugRoll"):Connect(function()
	if script:GetAttribute("DebugRoll") == true and not climbing and flow.vault then
		flow.vault.roll()
	end
end)

---------------------------------------------------------------- feet just after a vault / clamber
-- for a moment after one, the clip fading out and the run's first steps can point a toe into what you came down on:
-- the feet pivot at the ankle onto it (Shared.Rig's levelFoot), on the pose as it's drawn
local feetParams = RaycastParams.new()
feetParams.FilterType = Enum.RaycastFilterType.Exclude
local function levelFeetAfterMove()
	local lt = character:FindFirstChild("LowerTorso")
	local rootJ = jointByName.Root or (lt and lt:FindFirstChild("Root"))
	if not rootJ then
		return
	end
	feetParams.FilterDescendantsInstances = { character }
	local ltCF = Rig.through(root.CFrame, rootJ)
	for _, side in { "Right", "Left" } do
		local hip, knee, ankle = jointByName[side .. "Hip"], jointByName[side .. "Knee"], jointByName[side .. "Ankle"]
		local foot = character:FindFirstChild(side .. "Foot")
		if hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
			local c0h, c1h = Rig.jointFrame(hip)
			local c0k, c1k = Rig.jointFrame(knee)
			local c0a = Rig.jointFrame(ankle)
			local shinCF = ltCF * c0h * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse()
			local hit = workspace:Raycast((shinCF * c0a).Position + Vector3.new(0, 0.8, 0), Vector3.new(0, -2.4, 0), feetParams)
			if hit and hit.Normal.Y > 0.8 then
				local n, h = hit.Normal, hit.Position
				Rig.levelFoot(shinCF, ankle, foot, function(p)
					return h.Y - (n.X * (p.X - h.X) + n.Z * (p.Z - h.Z)) / n.Y
				end, 0.02, math.rad(35))
			end
		end
	end
end

---------------------------------------------------------------- sliding
-- Ground too steep to stand on (over the Humanoid's MaxSlopeAngle - GameSettings.Movement.MaxSlopeAngle): you slide
-- down it. Uncharted's character is a capsule the controls drive, and it slides off what it can't stand on (Christian
-- McIntosh, GDC 2010); its levels keep walkable ground under 35° and build nothing between 30° and 45° (Emilia Schatz,
-- 80.lv). Facing down the slope, crouched (the Humanoid's HipHeight lowered, the feet planted on it), picking up speed
-- (SlideGravity against SlideFriction, up to SlideMaxSpeed), the stick steering a little across it. The speed is held
-- through the physics steps (the planar AirSteer velocity, in airTick), and Locomotion's momentum keeps up with it, so at
-- the bottom the run carries on from it - and off an edge you fly on with it.
local slideParams = RaycastParams.new()
slideParams.FilterType = Enum.RaycastFilterType.Exclude

-- what's under you: the slope (too steep to stand on), or ground you can stand on ("walkable"), or nothing / a wall
local function steepUnder()
	slideParams.FilterDescendantsInstances = { character }
	local hip = flow.slideHip or humanoid.HipHeight
	local hit = workspace:Raycast(root.Position, Vector3.new(0, -(hip + root.Size.Y * 0.5 + 1.5), 0), slideParams)
	if hit then
		-- a prop (log, rock, roots - anything in a Props folder) is never a slope to slide down: its rounded collision
		-- under your feet as you push against it would start a slide and snag you on it
		if hit.Instance:FindFirstAncestor("Props") then
			return nil, true
		end
		if hit.Normal.Y >= math.cos(math.rad(humanoid.MaxSlopeAngle)) then
			return nil, true
		elseif hit.Normal.Y > C.SlideWallY then
			-- a real slope goes on down: a stud further down it is the same slope (not the slanted end of a step or a
			-- bevelled edge, which would "slide" you back the way you came)
			local n = hit.Normal
			local dh = Vector3.new(n.X, 0, n.Z).Unit
			local on = workspace:Raycast(root.Position + dh, Vector3.new(0, -(hip + root.Size.Y * 0.5 + 3), 0), slideParams)
			if on and on.Normal:Dot(n) > 0.9 then
				return hit, false
			end
		end
	end
	return nil, false
end

local function endSlide()
	if not flow.slide then
		return
	end
	flow.slide = nil
	if character then
		character:SetAttribute(Attr.Sliding, nil)
	end
	if poseKind == "slide" then
		setPose("")
	end
end

local function slideTick(now, dt)
	local s = flow.slide
	local state = humanoid:GetState()
	local onGround = humanoid.FloorMaterial ~= Enum.Material.Air and state ~= Enum.HumanoidStateType.Jumping
		and state ~= Enum.HumanoidStateType.Freefall
	local hit, walkable = nil, false
	if onGround and not flow.arc then
		hit, walkable = steepUnder()
	end
	if s and walkable then
		endSlide() -- at the bottom: onto ground you can stand on, the run carries on from here
		return
	end
	if hit then
		local n = hit.Normal
		local dh = Vector3.new(n.X, 0, n.Z).Unit
		local ahead = workspace:Raycast(root.Position + dh * C.SlideEndAhead, Vector3.new(0, -((flow.slideHip or humanoid.HipHeight) + root.Size.Y * 0.5 + 2), 0), slideParams)
		if ahead and ahead.Normal.Y >= math.cos(math.rad(humanoid.MaxSlopeAngle)) then
			-- the flat at its foot is a stride ahead: the run takes over (and the feet go onto it) from here - and no
			-- slide starts this close to the bottom
			if s then
				endSlide()
			end
			return
		end
	end
	if hit then
		if not s then
			s = {}
			flow.slide = s
			flow.slideHip = flow.slideHip or humanoid.HipHeight
			character:SetAttribute(Attr.Sliding, true)
			setPose("slide")
		end
		s.seen, s.n = now, hit.Normal
	elseif s and (flow.arc or now - s.seen > C.SlideGrace) then
		endSlide() -- off the bottom (the run takes over), off an edge (into the air) or jumping off it
		return
	end
	if not s then
		return
	end
	-- jumping off it (Uncharted lets you leap out of a slide): the Humanoid won't jump off ground too steep to stand on
	-- by itself, so the jump is started here - and its arc (startAssist) carries the slide's speed with it
	local presses = MoveInput.jumpPresses()
	if s.presses ~= nil and presses ~= s.presses then
		endSlide()
		humanoid:ChangeState(Enum.HumanoidStateType.Jumping)
		return
	end
	s.presses = presses
	local n = s.n
	local down = (Vector3.new(0, -1, 0) + n * n.Y).Unit -- straight down the slope
	local across = n:Cross(down) -- level, along the slope
	-- the slide's own speed down the slope and across it, kept from frame to frame (what the body is doing after a
	-- physics step isn't it: the Humanoid's hip spring soaks up the drop, and fed back that would brake it to a crawl)
	local v = root.AssemblyLinearVelocity
	if not s.speed then
		-- coming onto it: the speed you bring, down the slope and across it, carries on (running off the top onto it, the
		-- run's speed goes on down it - not just the part of it already going down)
		local dh = Vector3.new(down.X, 0, down.Z)
		s.speed = math.max(v:Dot(down), Vector3.new(v.X, 0, v.Z):Dot(dh.Unit) / dh.Magnitude, 0)
		s.side, s.t = v:Dot(across), now
	elseif now - s.t > 0.2 then
		-- held up (a wall, a rock): going much slower than the slide is moving you - it goes on from what you're doing
		local dh = Vector3.new(down.X, 0, down.Z)
		local got = Vector3.new(v.X, 0, v.Z):Dot(dh.Unit) / dh.Magnitude
		if s.speed > 4 and got < s.speed * 0.5 then
			s.speed = math.max(got, 0)
		end
		local gotSide = math.abs(v:Dot(across))
		s.side = math.clamp(s.side, -gotSide - 1, gotSide + 1)
	end
	local sinT = math.sqrt(math.max(0, 1 - n.Y * n.Y))
	s.speed = math.clamp(s.speed + C.SlideGravity * (sinT - C.SlideFriction * n.Y) * dt, 0, C.SlideMaxSpeed)
	local wantSide = math.clamp(worldMove(readStick()):Dot(across), -1, 1) * C.SlideSteer
	local maxD = C.SlideSteerAccel * dt
	s.side += math.clamp(wantSide - s.side, -maxD, maxD)
	local vel = down * s.speed + across * s.side
	-- along the slope, held at the height the Humanoid's hip spring wants over it (the root's centre HipHeight + half
	-- the root above the ground straight under it): going along it the height doesn't change, and whatever has drifted
	-- is taken back gently - so the spring has nothing to fight and the body doesn't bob (nor the legs with it)
	local want = humanoid.HipHeight + root.Size.Y * 0.5
	local under = workspace:Raycast(root.Position, Vector3.new(0, -(want + 2), 0), slideParams)
	if under then
		vel += Vector3.new(0, math.clamp((want - (root.Position.Y - under.Position.Y)) * C.SlideHoldRate, -C.SlideHoldMax, C.SlideHoldMax), 0)
	end
	-- still going over the lip at the top (the back of you over the ground you came off): not pressed down into it, or
	-- it drags you to a stop - the run's speed carries you off it, and you drop onto the slope
	local dh = Vector3.new(down.X, 0, down.Z).Unit
	local lip = workspace:Raycast(root.Position - dh * (root.Size.Z * 0.5 + 0.1), Vector3.new(0, -((flow.slideHip or humanoid.HipHeight) + root.Size.Y * 0.5 + 0.4), 0), slideParams)
	if lip and lip.Normal.Y >= math.cos(math.rad(humanoid.MaxSlopeAngle)) then
		vel = Vector3.new(vel.X, math.min(v.Y, 0), vel.Z)
	end
	root.AssemblyLinearVelocity = vel
	flow.steerWant = Vector3.new(vel.X, 0, vel.Z)
end

-- the feet on the slope: each shoe set flat on the surface under it - its sole on it, turned to lie along it (keeping
-- the way the clip points it), the leg reaching it (Rig.nudgeLimb: the knee bends / opens, the hip swings) and the
-- ankle turned so the shoe lies exactly so. One solve from the clip's pose each frame, eased in by w.
local function slideFeet(w, dt)
	flow.slideFootN = flow.slideFootN or {}
	local lt = character:FindFirstChild("LowerTorso")
	local rootJ = jointByName.Root or (lt and lt:FindFirstChild("Root"))
	if not rootJ then
		return
	end
	feetParams.FilterDescendantsInstances = { character }
	local ltCF = Rig.through(root.CFrame, rootJ)
	for _, side in { "Right", "Left" } do
		local hip, knee, ankle = jointByName[side .. "Hip"], jointByName[side .. "Knee"], jointByName[side .. "Ankle"]
		local foot = character:FindFirstChild(side .. "Foot")
		if hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
			local c0h, c1h = Rig.jointFrame(hip)
			local c0k, c1k = Rig.jointFrame(knee)
			local c0a, c1a = Rig.jointFrame(ankle)
			local base = ltCF * c0h
			local function shin()
				return base * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse()
			end
			local hs = foot.Size * 0.5
			local fcf = shin() * c0a * ankle.Transform * c1a:Inverse()
			local sole = fcf * Vector3.new(0, -hs.Y, 0)
			local hit = workspace:Raycast(sole + Vector3.new(0, 2, 0), Vector3.new(0, -2 - C.SlideFootReach - 0.5, 0), feetParams)
			if hit and hit.Normal.Y > C.SlideWallY then
				local was = flow.slideFootN[side]
				local n = if was then was:Lerp(hit.Normal, 1 - math.exp(-C.SlideFootTurnRate * dt)).Unit else hit.Normal
				flow.slideFootN[side] = n
				local h = hit.Position
				-- on a steeper slope the shoe goes a little further down it (the leg straighter: a knee folded right up
				-- would put the shin into the slope rising behind)
				local steep = math.clamp((math.deg(math.acos(math.clamp(n.Y, -1, 1))) - 40) / 20, 0, 1)
				local dh = Vector3.new(n.X, 0, n.Z)
				if dh.Magnitude > 1e-3 then
					sole += dh.Unit * (C.SlideFootAhead * steep * w)
				end
				-- where the sole goes: straight down / up onto the surface (within reach), a hair above it
				local floorY = h.Y - (n.X * (sole.X - h.X) + n.Z * (sole.Z - h.Z)) / n.Y
				local dy = math.clamp(floorY - sole.Y, -C.SlideFootReach, C.SlideFootReach)
				local onIt = sole + Vector3.new(0, dy, 0) + n * 0.03
				-- how it lies: along the surface, pointing the way the clip points it
				local fwd = fcf.LookVector - n * fcf.LookVector:Dot(n)
				if fwd.Magnitude < 1e-3 then
					fwd = fcf.UpVector - n * fcf.UpVector:Dot(n)
				end
				fwd = fwd.Unit
				local target = CFrame.fromMatrix(onIt + n * hs.Y, fwd:Cross(n), n, -fwd)
				target = fcf:Lerp(target, w)
				-- the leg brings the ankle to where it is on the shoe set so...
				local ankleNow = (shin() * c0a).Position
				local ankleThen = (target * c1a).Position
				if (ankleThen - ankleNow).Magnitude > 1e-3 then
					Rig.nudgeLimb(base, hip, knee, ankleNow, ankleThen, 1)
				end
				-- ...and the ankle turns the shoe to lie so (at most SlideFootTilt off the clip's own ankle)
				local sh = shin()
				local want = Rig.rotOnly(c0a:Inverse() * sh:Inverse() * target * c1a)
				local axis, ang = (Rig.rotOnly(ankle.Transform):Inverse() * want):ToAxisAngle()
				local cap = math.rad(C.SlideFootTilt)
				if ang > cap then
					want = Rig.rotOnly(ankle.Transform) * CFrame.fromAxisAngle(axis, cap)
				end
				ankle.Transform = want
			end
		end
	end
end

-- every frame (from finalPose): the crouch eases in and out with the slide (the Humanoid's own HipHeight, so the body
-- really comes down and other players see it), and while sliding the feet go onto the slope
local function slidePose(dt)
	if flow.slideHum ~= humanoid then
		flow.slideHum, flow.slide, flow.slideHip, flow.slideW = humanoid, nil, nil, 0
	end
	local on = flow.slide ~= nil
	flow.slideW = approach(flow.slideW or 0, if on then 1 else 0, C.PoseBlendRate, dt)
	local w = flow.slideW
	if flow.slideHip then
		if w <= 0.001 and not on then
			humanoid.HipHeight = flow.slideHip
			flow.slideHip = nil
		else
			local crouch = script:GetAttribute("DebugSlideCrouch") -- (testing: another crouch depth)
			crouch = if type(crouch) == "number" then crouch else C.SlideCrouch
			humanoid.HipHeight = flow.slideHip - crouch * w * w * (3 - 2 * w)
		end
	end
	if w > 0.01 and character and root and jointByName and (on or humanoid.FloorMaterial ~= Enum.Material.Air) then
		slideFeet(w, dt)
	elseif flow.slideFootN then
		table.clear(flow.slideFootN)
	end
end

-- last of all (after the crossfades): no part of a shoe in the ground while sliding or easing in / out of it - tipped
-- about the ankle so the toe or heel comes out (Rig.levelFoot), then whatever's still in lifted out by the leg.
-- Each corner looks for the ground right under it, so a shoe across the bend at the foot of a slope (heel on the
-- slope, toe on the flat) comes out of both.
local function slideFeetOut(dt)
	local lt = character:FindFirstChild("LowerTorso")
	local rootJ = jointByName.Root or (lt and lt:FindFirstChild("Root"))
	if not rootJ then
		return
	end
	feetParams.FilterDescendantsInstances = { character }
	-- the ground under a point, where it is now and where this frame's movement takes it along (the pose is drawn after
	-- the physics step: sliding fast past the bend at the foot of a slope, a shoe set on the slope would otherwise end
	-- up in the flat ground ahead)
	local v = root.AssemblyLinearVelocity
	local ahead = Vector3.new(v.X, 0, v.Z) * dt
	-- well into a slide, each point is judged where the whole step - down as well as along - takes it (sliding into the
	-- bend at the foot of the slope the shoes then come up onto the flat in time); easing in or out, where it is now
	local predict = flow.slide ~= nil and (flow.slideW or 0) >= 0.99
	local function floorAt(p)
		if predict then
			local r = workspace:Raycast(p + ahead + Vector3.new(0, 1.5 + v.Y * dt, 0), Vector3.new(0, -3, 0), feetParams)
			return if r and r.Normal.Y > C.SlideWallY then r.Position.Y - v.Y * dt else -math.huge
		end
		local y = -math.huge
		for _, q in { p, p + ahead } do
			local r = workspace:Raycast(q + Vector3.new(0, 1.5, 0), Vector3.new(0, -3, 0), feetParams)
			if r and r.Normal.Y > C.SlideWallY then
				y = math.max(y, r.Position.Y)
			end
		end
		return y
	end
	local ltCF = Rig.through(root.CFrame, rootJ)
	for _, side in { "Right", "Left" } do
		local hip, knee, ankle = jointByName[side .. "Hip"], jointByName[side .. "Knee"], jointByName[side .. "Ankle"]
		local foot = character:FindFirstChild(side .. "Foot")
		if hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
			local c0h, c1h = Rig.jointFrame(hip)
			local c0k, c1k = Rig.jointFrame(knee)
			local c0a, c1a = Rig.jointFrame(ankle)
			local base = ltCF * c0h
			local function shin()
				return base * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse()
			end
			local hs = foot.Size * 0.5
			local function depth()
				local fcf = shin() * c0a * ankle.Transform * c1a:Inverse()
				local d = 0
				for _, sx in { -0.8, 0.8 } do
					for _, sz in { -0.9, 0.9 } do
						local p = fcf * Vector3.new(sx * hs.X, -hs.Y, sz * hs.Z)
						d = math.max(d, floorAt(p) - p.Y)
					end
				end
				return d, fcf
			end
			local d = depth()
			if d > 0.02 then
				Rig.levelFoot(shin(), ankle, foot, floorAt, 0.02, math.rad(40))
				local d2, fcf = depth()
				if d2 > 0.02 then
					local H = fcf.Position
					Rig.nudgeLimb(base, hip, knee, H, H + Vector3.new(0, math.min(d2, C.SlideFootReach), 0), 1)
				end
			end
		end
	end
end

---------------------------------------------------------------- off the wall
-- On foot up against a wall (running into it, standing at it): the run's swinging hands and striding feet don't go
-- into it. Uncharted's body is a capsule the controls drive - it stops at the wall - and the limbs stay on this side of
-- it. A hand or foot (with its forearm / shin) that would be (once drawn: the physics step carries the body on first)
-- inside the wall ahead is moved back out along its face, the limb keeping its own shape (Rig.nudgeLimb).
local wallParams = RaycastParams.new()
wallParams.FilterType = Enum.RaycastFilterType.Exclude

local function keepOffWall(dt)
	local lt = character:FindFirstChild("LowerTorso")
	local rootJ = jointByName.Root or (lt and lt:FindFirstChild("Root"))
	local waist = jointByName.Waist
	if not (rootJ and waist and waist.Parent) then
		return
	end
	wallParams.FilterDescendantsInstances = { character }
	local fwd = Vector3.new(root.CFrame.LookVector.X, 0, root.CFrame.LookVector.Z)
	if fwd.Magnitude < 1e-3 then
		return
	end
	fwd = fwd.Unit
	-- the walls just ahead (chest, hips and shin high): each one a box to keep out of
	local walls = {}
	for _, h in { 1.0, -0.4, -2.0 } do
		local hit = workspace:Raycast(root.Position + Vector3.new(0, h, 0), fwd * C.WallKeepReach, wallParams)
		if hit and math.abs(hit.Normal.Y) < 0.5 and hit.Instance:IsA("BasePart") and not table.find(walls, hit.Instance) then
			table.insert(walls, hit.Instance)
		end
	end
	if #walls == 0 then
		return
	end
	local v = root.AssemblyLinearVelocity
	local shift = Vector3.new(v.X, 0, v.Z) * dt
	local M = C.WallKeepGap
	-- each wall's face toward you: the side of it you're standing off (never its far side - a hand that's gone
	-- right through a thin wall comes back to this side of it, not out of the other)
	local faces = {}
	for _, w in walls do
		local lr = w.CFrame:PointToObjectSpace(root.Position)
		local hs = w.Size * 0.5
		if math.abs(lr.X) - hs.X >= math.abs(lr.Z) - hs.Z then
			local s = if lr.X >= 0 then 1 else -1
			table.insert(faces, { w = w, hs = hs, axis = "X", s = s, n = w.CFrame.RightVector * s })
		else
			local s = if lr.Z >= 0 then 1 else -1
			table.insert(faces, { w = w, hs = hs, axis = "Z", s = s, n = -w.CFrame.LookVector * s })
		end
	end
	-- how far a point is past a wall's face toward you (+ the gap), within the face's height and width, and the way out
	local function outOf(p)
		p += shift
		local best, dir = 0, nil
		for _, f in faces do
			local l = f.w.CFrame:PointToObjectSpace(p)
			local hs = f.hs
			local d, across
			if f.axis == "X" then
				d, across = hs.X + M - l.X * f.s, hs.Z + M - math.abs(l.Z)
			else
				d, across = hs.Z + M - l.Z * f.s, hs.X + M - math.abs(l.X)
			end
			if d > 0 and across > 0 and hs.Y + M - math.abs(l.Y) > 0 and d > best then
				best, dir = d, f.n
			end
		end
		return best, dir
	end
	local ltCF = Rig.through(root.CFrame, rootJ)
	local ut = Rig.through(ltCF, waist)
	-- the chest and head first: leaning into a run, they'd pass the face the feet have stopped at - the upper body
	-- straightens up about the waist just enough (then the arms below are kept off it from there)
	local utPart, head = character:FindFirstChild("UpperTorso"), character:FindFirstChild("Head")
	if utPart and head then
		local headRel = utPart.CFrame:ToObjectSpace(head.CFrame)
		for _ = 1, 2 do
			local deepest = 0
			for _, pc in { { ut, utPart.Size }, { ut * headRel, head.Size } } do
				local hs = pc[2] * 0.5
				for sx = -1, 1, 2 do
					for sy = -1, 1, 2 do
						for sz = -1, 1, 2 do
							deepest = math.max(deepest, (outOf(pc[1] * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z))))
						end
					end
				end
			end
			if deepest < 0.005 then
				break
			end
			-- (tipped back about the waist: the top of the head is about two studs above it)
			waist.Transform = waist.Transform * CFrame.Angles(math.asin(math.clamp(deepest / 2, 0, 0.5)), 0, 0)
			ut = Rig.through(ltCF, waist)
		end
	end
	local limbs = {
		{ "RightShoulder", "RightElbow", "RightHand", "RightLowerArm", ut, nil },
		{ "LeftShoulder", "LeftElbow", "LeftHand", "LeftLowerArm", ut, nil },
		{ "RightHip", "RightKnee", "RightFoot", "RightLowerLeg", ltCF, 1 },
		{ "LeftHip", "LeftKnee", "LeftFoot", "LeftLowerLeg", ltCF, 1 },
	}
	for _, L in limbs do
		local j1, j2 = jointByName[L[1]], jointByName[L[2]]
		local endPart, midPart = character:FindFirstChild(L[3]), character:FindFirstChild(L[4])
		if j1 and j2 and endPart and midPart and j1.Parent and j2.Parent then
			local c0a, c1a = Rig.jointFrame(j1)
			local c0b, c1b = Rig.jointFrame(j2)
			local base = L[5] * c0a
			for _ = 1, 2 do
				local upperCF = base * j1.Transform * c1a:Inverse()
				local lowerCF = upperCF * c0b * j2.Transform * c1b:Inverse()
				-- the end part hangs off the lower part as drawn last frame (wrist / ankle turns are small next to this)
				local endCF = lowerCF * midPart.CFrame:ToObjectSpace(endPart.CFrame)
				local deepest, out = 0, nil
				for _, pc in { { endCF, endPart.Size }, { lowerCF, midPart.Size } } do
					local hs = pc[2] * 0.5
					for sx = -1, 1, 2 do
						for sy = -1, 1, 2 do
							for sz = -1, 1, 2 do
								local d, dir = outOf(pc[1] * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z))
								if d > deepest then
									deepest, out = d, dir
								end
							end
						end
					end
				end
				if deepest < 0.005 or not out then
					break
				end
				Rig.nudgeLimb(base, j1, j2, endCF.Position, endCF.Position + out * deepest, L[6])
			end
		end
	end
end

---------------------------------------------------------------- main loop (before physics, after the Animator)
-- vault / clamber in and out: crossfade what you SEE from the last pose shown (the run) into the move, and from the
-- move's last pose back into the run, so no limb snaps on the frame a move starts or ends. Runs after everything
-- has posed the joints this frame (the run, the climb clips), on the joints as they'll be drawn - at the end of the
-- main loop, before the physics step: this rig's joints are AnimationConstraints, which only the physics step poses,
-- so anything written to them after it (PostSimulation) never shows.
local function finalPose(dt)
	if not joints then
		return
	end
	if flow.shownFor ~= joints then
		flow.shownFor, flow.shown, flow.xfade, flow.wasBusy = joints, nil, nil, false
	end
	-- the slide's crouch and planted feet go on first, so the crossfade below covers them too
	if humanoid then
		slidePose(dt)
	end
	local busy = flow.vault ~= nil and flow.vault.busy()
	if busy ~= flow.wasBusy and flow.shown then
		-- (a roll's blend-in is a little longer: from a run into the tuck the whole body changes, arms and all)
		local blendIn = if poseKind == "roll" then C.RollBlendIn else C.VaultBlendIn
		flow.xfade = { from = table.clone(flow.shown), t = 0, dur = if busy then blendIn else C.VaultBlendOut }
	end
	flow.wasBusy = busy
	-- into a slide the same way: from what you last saw (the run) into what's posed now (out of it, the clip fades
	-- and the feet ease off the slope with it - a snapshot of the slide's shoes, laid down the slope, would dig into the
	-- flat at its foot)
	local sliding = flow.slide ~= nil
	if sliding and not flow.wasSliding and flow.shown and not busy then
		local blend = script:GetAttribute("DebugSlideBlend") -- (testing: another crossfade time)
		blend = if type(blend) == "number" then blend else C.SlideBlend
		flow.xfade = { from = table.clone(flow.shown), t = 0, dur = math.max(blend, 1e-3) }
		flow.slideXfadeUntil = os.clock() + blend + 0.05
	end
	if sliding ~= (flow.wasSliding == true) then
		flow.slideCapUntil = os.clock() + C.SlideLegCapTime
	end
	flow.wasSliding = sliding
	local xf = flow.xfade
	if xf then
		xf.t += dt
		local u = math.clamp(xf.t / xf.dur, 0, 1)
		local w = u * u * (3 - 2 * u)
		for j, cf in xf.from do
			if j.Parent then
				j.Transform = cf:Lerp(j.Transform, w)
			end
		end
		if u >= 1 then
			flow.xfade = nil
		end
	end
	if busy then
		-- no arm joint swings faster than a real arm can (the hands thrown up from the bottom of a running arm swing onto
		-- the top would otherwise go round in a frame or two) - then the arms are kept out of the thing
		if flow.shown then
			local cap = math.rad(C.VaultArmMaxRate) * dt
			for j, last in flow.shown do
				-- (in a roll the legs too: going down into it they're pushed out of the floor while they fold)
				local limb = j.Name:find("Shoulder") or j.Name:find("Elbow") or j.Name:find("Wrist")
					or (poseKind == "roll" and (j.Name:find("Hip") or j.Name:find("Knee") or j.Name:find("Ankle")))
				if j.Parent and limb then
					local axis, ang = (last:Inverse() * j.Transform):ToAxisAngle()
					if ang > cap then
						j.Transform = last * CFrame.fromAxisAngle(axis, cap)
					end
				end
			end
		end
		flow.vault.keepArms() -- (after the crossfade, which would otherwise swing them back in)
		if poseKind == "roll" and character and root and jointByName then
			-- going down into a roll the hips drop while the legs are still coming out of the stride: no shoe goes into
			-- the floor on the way
			slideFeetOut(dt)
		end
		flow.feetUntil = os.clock() + 0.4
	elseif ((flow.slideW or 0) > 0.01 or os.clock() < (flow.slideXfadeUntil or 0)) and character and root and jointByName then
		-- (sliding: the shoes are seen to below, after the legs' rate cap)
	elseif flow.feetUntil and os.clock() < flow.feetUntil and character and root and jointByName then
		levelFeetAfterMove()
	end
	-- on foot at a wall: hands and feet on this side of it
	if not busy and not climbing and not flow.slide and character and root and jointByName then
		keepOffWall(dt)
	end
	-- the shoes out of the ground while sliding or easing in / out of it
	if not busy and ((flow.slideW or 0) > 0.01 or os.clock() < (flow.slideCapUntil or 0)) and character and root and jointByName
		and humanoid.FloorMaterial ~= Enum.Material.Air then
		slideFeetOut(dt)
	end
	-- sliding, and going into / out of it: no leg joint swings faster than a leg can (the run's stride, the slide's
	-- crouch and the shoes being set on the slope all change at once)
	if flow.shown and not busy and ((flow.slideW or 0) > 0.01 or os.clock() < (flow.slideCapUntil or 0)) then
		local cap = math.rad(C.SlideLegMaxRate) * dt
		for j, last in flow.shown do
			if j.Parent and (j.Name:find("Hip") or j.Name:find("Knee") or j.Name:find("Ankle")) then
				local axis, ang = (last:Inverse() * j.Transform):ToAxisAngle()
				if ang > cap then
					j.Transform = last * CFrame.fromAxisAngle(axis, cap)
				end
			end
		end
	end
	local shown = flow.shown or {}
	flow.shown = shown
	for j in joints do
		if j.Parent then
			shown[j] = j.Transform
		end
	end
end

RunService.PreSimulation:Connect(function(dt)
	dt = math.min(dt, 1 / 20)
	local now = os.clock()
	local realDt = dt
	-- DebugAnimSpeed (attribute on this script) slows climbing moves + clips down for inspecting them
	local speed = script:GetAttribute("DebugAnimSpeed")
	if type(speed) == "number" then
		dt *= speed
	end
	-- holding jump on a wall: the whole climb goes quicker (C.FastClimb), rock to rock without the pauses
	if climbing and MoveInput.jumpHeld() then
		dt *= C.FastClimb
	end
	-- the jump button: a press is the moment it goes down; holding it is fast mode (climbStep)
	local held, presses = MoveInput.jumpHeld(), MoveInput.jumpPresses()
	if presses ~= flow.presses or (held and not flow.jumpWasHeld and not MoveInput.jumpTracked()) then
		flow.jumpHoldStart = now
		if climbing and MoveInput.jumpTracked() and now - lastJump > C.JumpDebounce then
			jumpQueued = true
			lastJump = now
		elseif not climbing and presses ~= flow.presses then
			flow.vault.jumpPressed(now, false) -- on foot at a low wall: vault over / clamber onto it instead of jumping
		end
	end
	flow.presses = presses
	flow.jumpWasHeld = held
	if root and root.Parent and humanoid and joints then
		if humanoid.Health <= 0 then
			endSlide()
			flow.arc = nil
			if flow.arcForce then
				flow.arcForce.Enabled = false
			end
			if flow.steer then
				flow.steer.Enabled = false
			end
			if climbing then
				release(Vector3.zero, false, 1)
			end
		elseif climbing then
			endSlide()
			flow.arc = nil
			if flow.arcForce then
				flow.arcForce.Enabled = false
			end
			if flow.steer then
				flow.steer.Enabled = false
			end
			climbTick(now, dt)
		else
			if humanoid.FloorMaterial ~= Enum.Material.Air and humanoid:GetState() ~= Enum.HumanoidStateType.Jumping then
				flow.groundY, flow.groundT = root.Position.Y, now -- where a jump takes off from (startAssist)
			end
			if not flow.vault.busy() and not flow.slide then
				flow.vault.auto(now, realDt) -- running / walking into a low obstacle goes over / onto it
			end
			if flow.vault.busy() then
				if flow.steer and flow.steer.Enabled then
					flow.steer.Enabled = false -- the vault moves the body itself
				end
				if flow.arcForce and flow.arcForce.Enabled then
					flow.arcForce.Enabled = false
				end
				flow.vault.step(now, dt, realDt)
				poseProgress = flow.vault.clipU
			else
				slideTick(now, realDt)
				airTick(now, realDt)
			end
		end
		flow.vault.tick(now)
		updateTargets(now)

		-- a vault / clamber is quick (under a second): its pose goes on at full weight at once, or the run's legs
		-- (still blending out) swing the feet through the top before the knees come up
		poseWeight = if flow.vault and flow.vault.busy() then 1 else approach(poseWeight, if poseKind ~= "" then 1 else 0, C.PoseBlendRate, realDt)
		local phase = if mode == "pole" then polePhase else shimmyPhase
		if poseWeight > 0.01 then
			if animPlayer:update(dt, phase, poseProgress, jointCF, rootMotion) then
				braceW = approach(braceW, if braced and mode == "ledge" and BRACE_KINDS[poseKind] then 1 else 0, C.BraceBlendRate, realDt)
				if braceW > 0.01 then
					bracedLegs(braceCF, shimmyPhase, math.min(1, math.abs(shimmyVel) / C.ShimmySpeed))
					for name, cf in braceCF do
						jointCF[name] = jointCF[name]:Lerp(cf, braceW)
					end
				end
				applyJoints(joints, jointCF, poseWeight)
				-- hanging from one arm round a corner: the body leans a little, but the head stays level and the legs
				-- hang loose straight down (not bent up toward the wall)
				if hangAim and peek.w > 0.01 then
					local w = peek.w * peek.w * (3 - 2 * peek.w) * poseWeight
					local level = CFrame.Angles(0, 0, -peek.roll * w)
					local legs = CFrame.Angles(math.rad(-16) * w, 0, 0) * level
					for _, hn in { "RightHip", "LeftHip" } do
						local j = jointByName[hn]
						if j and j.Parent then
							j.Transform = legs * j.Transform
						end
					end
					local neck = jointByName.Neck
					if neck and neck.Parent then
						neck.Transform = level * neck.Transform
					end
				end
			end
		else
			animPlayer:clear()
			braceW = 0
			for k in rootMotion do
				rootMotion[k] = 0
			end
		end
		aimArm(realDt)
		flow.vault.hands() -- vaulting / clambering: the planted hands flat on the top
		-- hands at an edge hold onto it
		if poseWeight > 0.5 and GRIP_KINDS[poseKind] then
			-- where the hands reach: in the air on a leap they're off the wall (not snatching at holds flying past) and
			-- reach for the hold you're flying to, arriving on it; winding up for a leap, a hand already reaching for
			-- that hold keeps reaching (the other pushes off); reaching for the next hold, that arm stretches toward it
			local fly = nil
			local leapKind = poseKind == "leapside" or poseKind == "leapup" or poseKind == "leapdown"
			if move and ledge and not move.ballistic and STEP_KINDS[poseKind] then
				-- a short climb to a close hold: the hands go hand over hand onto it (the leading one first) rather
				-- than letting go and swinging while the body moves past holds
				fly = { point = ledge.point, normal = ledge.normal, lead = poseDir }
			elseif move and leapKind and (move.ballistic or move.leapTo) then
				local to = if move.ballistic then ledge else move.leapTo
				local lead = if poseKind == "leapside" then poseDir else 0
				local leadHand = if lead == 1 then gripState.Right elseif lead == -1 then gripState.Left else nil
				if to and (move.ballistic or (leadHand and leadHand.flew)) then
					fly = { point = to.point, normal = to.normal, lead = lead, only = if move.ballistic then nil else lead }
				end
			elseif flow.reachTo and (poseKind == "reachside" or poseKind == "reachup") then
				local side = if poseKind == "reachside" then poseDir else 1
				fly = { point = flow.reachTo.point, normal = flow.reachTo.normal, lead = side, only = side }
			end
			gripHands(character, jointByName, gripState, realDt, if poseKind == "shimmy" then { phase = shimmyPhase, dir = poseDir, stride = C.ShimmyStride } else nil,
				-- peeking: the holding hand stays planted where it reached to
				if hangAim and peek.w > 0.02 and ledge then { side = -aimSide, point = peekGripPoint() } else nil,
				poseKind, move ~= nil and move.ballistic == true, fly)
		else
			table.clear(gripState)
		end
		applyTarget()
		finalPose(realDt)
	end

	-- everyone else plays the clips the server relays
	for ch, o in others do
		if not ch.Parent then
			if o.conn then
				o.conn:Disconnect()
			end
			if o.beam then
				o.beam:Destroy()
			end
			others[ch] = nil
		else
			updateOther(ch, o, realDt)
		end
	end
end)
