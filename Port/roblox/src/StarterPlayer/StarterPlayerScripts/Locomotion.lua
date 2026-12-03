-- LOCOMOTION (client)
-- Walking, running and stepping for the shoulder camera, where the character always faces where the camera looks.
-- Roblox's default walk only steps forward, so this drives the legs, hips, torso and arms itself, for every
-- character on this client (other players are read from their movement, nothing extra goes over the network):
--   * walk / jog / sprint cycles that step in any direction: forward, backward, sideways and diagonals. The hips
--     turn part of the way into the direction of travel while the chest stays on the camera.
--   * turning on the spot steps the feet round instead of spinning on them: the legs stay planted while the body
--     turns, then a foot lifts and steps round (alternating feet while you keep turning).
-- Every motion is keyframed: 8 key poses per walk / run cycle (contact, down, passing, up for each foot) and 9 per
-- turning step (shift, lift, carry, plant, settle), joined with Catmull-Rom splines so every frame is a smooth
-- in-between. Arms, chest and head follow through on springs, so they lag and settle a little behind the body.
-- JUMPS AND LANDINGS are animated here too: the push off the ground, a tuck (standing jump) or a stride (running
-- leap) through the air, legs reaching down for the ground on the way down, a pedal / windmill on a long fall, and a
-- landing that sinks through the knees and hips in proportion to how hard you came down, then springs back up.
-- MOMENTUM: the local player speeds up into a run and brakes to a stop instead of starting and stopping instantly,
-- and the body sells it - leaning into a start, sitting back on a stop, banking into turns. The animation does the
-- work of making movement feel heavy and alive, not the speed.
-- Idle and climbing keep their own animations; this blends over them and back out again.
-- Joint angles are degrees {pitch, yaw, roll} with the same conventions as ClimbAnimations.
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
-- movement speeds come from ReplicatedStorage.GameSettings, so the animations always match how fast you really move
local Settings = require(game:GetService("ReplicatedStorage"):WaitForChild("GameSettings"))
local MoveInput = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MoveInput"))

local CFG = {
	MinSpeed = 0.8, FullSpeed = 3.5, -- the gait blends in between these speeds (studs/s)
	BlendIn = 9, BlendOut = 6,
	WalkSpeed = Settings.Movement.WalkSpeed, RunSpeed = Settings.Movement.RunSpeed, SprintSpeed = Settings.Movement.SprintSpeed, -- speeds the walk / jog / sprint looks are tuned for
	CycleWalk = 4.4, CycleRun = 8.6, CycleSprint = 10.4, -- studs travelled per full cycle (two steps)
	HipTurnShare = 0.55, HipTurnMax = 32, -- how far the hips turn into the direction of travel
	BackAngle = 105, -- moving further than this from straight ahead steps backwards
	TurnStepAngle = 32, -- how far the body can twist over planted feet before a foot steps round
	TurnStepMax = 75, -- the feet are dragged round past this
	TurnSettleAngle = 6, TurnSettleDelay = 0.12, -- a leftover twist this big gets stepped out once turning stops
	TurnOvershoot = 10, -- steps land a little ahead while you keep turning
	StepTime = 0.34, StepTimeFast = 0.19, -- one turning step, slow turn / fast turn
	-- follow-through: how quickly each upper-body joint catches up with its pose (lower = more drag)
	Follow = { Waist = 18, Neck = 11, RightShoulder = 20, LeftShoulder = 20, RightElbow = 16, LeftElbow = 16, RightWrist = 12, LeftWrist = 12 },
	-- ARMS hang and swing like pendulums from the shoulders, each with the opposite leg. Numbers are healthy-adult
	-- walking averages from 3D gait analysis (Epworth Hospital study, PMC6935151, Table 2): shoulder 16.7 deg
	-- forward to 7.7 deg back (mean 4.3), arm 6.4 deg out from the side, elbow 0 to 27 deg (mean 12), wrist 5.6 deg
	-- back. Swing grows a little with speed (arm swing amplitude rises with walking speed), but the arms stay down.
	-- RULE: the arms stay down at the sides at every speed. The elbows only bend a little more as the pace picks up
	-- (about 20-40 deg at a jog, more as each arm swings forward) so the arms look loose rather than stiff.
	Arm = {
		ShoulderMean = 4.3, ShoulderSwing = 12.2, ShoulderSwingFast = 15, -- half the forward-back range
		Abduction = 6.4, AbductionSwing = 1.5,
		ElbowMean = 12.5, ElbowMeanFast = 28, ElbowSwing = 12, -- walking / jogging bend, more as the arm comes forward
		Wrist = -5.6, WristSwing = 2,
		Lag = 0.04, -- cycles the arm trails its leg (passive pendulum)
		SpringComp = 1.15, -- makes up for the follow-through spring trimming the swing
	},
}

---------------------------------------------------------------- keyframes
-- Leg keys: 8 evenly spaced poses starting at that leg's heel strike:
--   contact, down (weight loads), passing, up (push), toe-off, lift, passing (swing), reach.
-- swing: -1 back .. 1 forward (times the stride), flex: extra hip lift (deg), knee: bend (deg),
-- stance: 1 = foot held flat on the ground, ankle: toes up (+) / pointed (-) on top of that.
local WALK_LEG = {
	swing = { 1.00, 0.62, 0.05, -0.55, -1.00, -0.62, 0.05, 0.70 },
	flex = { 0, 0, 0, 0, 0, 4, 10, 6 },
	knee = { 4, 16, 9, 6, 20, 38, 40, 14 },
	stance = { 1, 1, 1, 1, 0.7, 0, 0, 0.3 },
	ankle = { 14, 2, 0, -6, -14, 24, 14, 12 }, -- toes up as the foot leaves: the long shoe clears the floor
}
local RUN_LEG = {
	swing = { 0.85, 0.40, -0.10, -0.62, -1.00, -0.55, 0.20, 0.80 },
	flex = { 0, 0, 0, 0, 2, 6, 12, 8 },
	knee = { 14, 32, 22, 12, 30, 72, 68, 32 },
	stance = { 1, 1, 1, 0.6, 0.1, 0, 0, 0.2 },
	ankle = { 6, 0, -4, -12, -22, 14, 22, 12 },
}
-- Body keys over the whole cycle (0 = right heel strike, 0.5 = left heel strike).
-- bob: up / down (studs), roll: hip drop onto the stance leg (deg), sway: pelvis over the stance foot (studs),
-- lean: extra forward lean on each push (deg).
local WALK_BODY = {
	bob = { -0.02, -0.08, 0.00, 0.06, -0.02, -0.08, 0.00, 0.06 },
	roll = { 0, 1, 0.6, 0, 0, -1, -0.6, 0 },
	sway = { 0, 0.02, 0.025, 0.015, 0, -0.02, -0.025, -0.015 },
	lean = { 0, 0.6, 0, -0.4, 0, 0.6, 0, -0.4 },
}
local RUN_BODY = {
	bob = { -0.06, -0.14, -0.06, 0.08, -0.06, -0.14, -0.06, 0.08 },
	roll = { 0, 1.2, 0.6, -0.2, 0, -1.2, -0.6, 0.2 },
	sway = { 0, 0.012, 0.012, 0.004, 0, -0.012, -0.012, -0.004 },
	lean = { 0, 1.5, 0.5, -1, 0, 1.5, 0.5, -1 },
}
-- One step while turning on the spot, keyed over the step: weight shifts off the foot, it lifts, carries round,
-- plants, and the body settles onto it.
local TURN_STEP = {
	lift = { 0, 0, 0.35, 0.9, 1, 0.72, 0.32, 0.04, 0 }, -- how high the stepping foot is
	turn = { 0, 0.02, 0.1, 0.3, 0.55, 0.78, 0.93, 0.99, 1 }, -- how far round it has come
	shift = { 0, 0.06, 0.1, 0.1, 0.09, 0.07, 0.04, 0.01, 0 }, -- pelvis over the planted foot (studs)
	dip = { 0, 0.03, 0.02, 0, 0, 0, 0.02, 0.05, 0 }, -- body sinks as the weight comes off and lands again
}

-- AIR: degrees, same conventions as the gait (hip + = leg forward, knee value = bend, ankle + = toes up,
-- shoulder + = arm forward, elbow + = bend). A standing jump keeps the arms low, out for balance; a running leap throws
-- one up to head height (never straight overhead).
local AIR = {
	BlendIn = 14, BlendOut = 9,
	TuckHip = 40, TuckKnee = 62, -- standing jump: knees come up at the top of the rise
	-- running leap, matched to Uncharted 4 gameplay stills of Nate mid-leap: the lead knee driven up and bent, the back
	-- leg stretched down behind, the arm opposite the lead leg thrown up to about head height with the elbow bent (fist
	-- by the head, not straight overhead), the other arm out to the side for balance
	StrideHip = 85, StrideKnee = 95, -- lead thigh up and forward (knee about hip high), knee bent...
	TrailHip = -16, TrailKnee = 22, -- ...the other leg stretched down behind, nearly straight (not folded up)
	StrideArmUp = 128, StrideArmUpElbow = 85, StrideArmUpOut = 36, -- the arm opposite the lead leg: up and out beside the head,
	-- elbow bent (fist by the side of the head, not in front of the face)
	StrideArmOut = 58, StrideArmOutForward = 18, -- the other arm: out to the side
	ReachHip = 12, ReachKnee = 14, -- falling: legs reach down for the ground
	ArmForward = 26, ArmOut = 22, ElbowBend = 36,
	-- dropping off a height (falling faster than a jump lands), like Nate stepping off the tower in Uncharted 4: arms
	-- thrown out wide, elbows bent, hands up about shoulder height for balance
	DropArmOut = 62, DropArmForward = 18, DropElbow = 60, DropFrom = 30, DropOver = 18,
	FlailAfter = 0.8, -- falling longer than this, the legs pedal and the arms windmill
	LandSpeedMin = 14, LandSpeedMax = 75, -- fall speeds (studs/s) for the softest .. hardest landing
	LandDrop = 0.85, LandKnee = 72, LandHip = 46, LandLean = 16, LandTime = 0.42,
}
-- how a landing sinks and recovers: fast compress, slower spring back up
local LAND_CURVE = { 0, 0.8, 1, 0.82, 0.5, 0.22, 0.06, 0 }
-- MOVE: how quickly the local player's movement builds and fades (per second)
local MOVE = {
	TapDistance = Settings.Movement.TapDistance or 0, TapTime = 1.5, -- a tap carries this far (given up after TapTime if something's in the way)
	-- Uncharted 4 weight: the stick asks, the body answers with mass. Linear-feeling acceleration/deceleration is
	-- slower than a shooter, and the heading swings into the new direction instead of snapping onto it.
	Accel = 4.5, Decel = 6.5, -- speeding up / braking
	AirSteer = 0.35, -- in the air (a fall): you keep your momentum and the stick only nudges it, this much of the run per second
	-- turning while moving: where you're heading swings round at most this fast (degrees/s) - quick at a walk, a wider
	-- arc at a full run - and a hard turn gives up some speed while it comes round
	TurnRateSlow = 240, TurnRateFast = 150, TurnSpeedLoss = 0.3,
	-- reversing (more than PlantAngle degrees from where you're going): plant, stop, then push off the other way,
	-- instead of swinging round in a U at speed
	PlantAngle = 110, PlantDecel = 6,
	-- like Uncharted: a light stick tilt walks, full tilt runs; on keyboard Ctrl toggles the walk
	WalkFraction = Settings.Movement.WalkSpeed / Settings.Movement.RunSpeed, -- the walk as a share of the run
	-- like Uncharted 2's idle-to-run: starting off away from where you face, you turn first (about a quarter of a
	-- second) with a small step, then push off into the run
	TurnFirstDot = 0.55, TurnFirstCreep = 0.07,
	-- a heavy landing (GameSettings): stop dead, then the run comes back as you come up out of the crouch
	HeavyLandSpeed = Settings.Movement.HeavyLandSpeed or 45, HeavyLandTime = Settings.Movement.HeavyLandTime or 0.5,
}

local JOINTS = {
	"Root", "Waist", "Neck", "RightShoulder", "LeftShoulder", "RightElbow", "LeftElbow", "RightWrist", "LeftWrist",
	"RightHip", "LeftHip", "RightKnee", "LeftKnee", "RightAnkle", "LeftAnkle",
}
local IS_JOINT = {}
for _, n in JOINTS do
	IS_JOINT[n] = true
end

local rad, deg, sin, abs, clamp, exp, max, floor = math.rad, math.deg, math.sin, math.abs, math.clamp, math.exp, math.max, math.floor
local TAU = math.pi * 2
local Air = Enum.Material.Air
local HS = Enum.HumanoidStateType

local MathUtil = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("MathUtil"))
local lerp, approach, wrap = MathUtil.lerp, MathUtil.approach, MathUtil.wrap
local function yawOf(cf)
	local l = cf.LookVector
	return math.atan2(-l.X, -l.Z)
end
local function ang(x, y, z)
	return CFrame.Angles(rad(x), rad(y), rad(z))
end

-- Catmull-Rom key splines (shared)
local cat, cyc, seq = MathUtil.cat, MathUtil.cyc, MathUtil.seq

local player = Players.LocalPlayer
local states = setmetatable({}, { __mode = "k" })

---------------------------------------------------------------- pistol
-- The pistol layer (low ready, aiming, hip fire, reload, recoil, two-handed arm IK) lives in the GunPose module.
local RS = game:GetService("ReplicatedStorage")
local GunPose = require(script:WaitForChild("GunPose"))

-- feet stay out of the ground: wherever the pose would push a shoe into the floor under it (the toe at the end of a
-- stopping step, a heel on a slope, a foot just after a vault), the leg lifts it out onto it, keeping its own shape
-- (Rig.nudgeLimb). The floor is found straight under each foot; slopes are followed by its surface normal.
local Rig = require(RS:WaitForChild("Shared"):WaitForChild("Rig"))
local FOOT_SINK_OK = 0.02 -- studs a shoe may sit in the floor before it's lifted (the shoe's own rounded edge)
local FOOT_LIFT_MAX = 0.35 -- never more than this (a foot over a step edge isn't hauled up onto it)
-- SLOPES: each foot goes up or down by how far the slope is above or below the ground under you where that foot is, and
-- the hips come down by what the lower foot needs plus SLOPE_BEND (so no leg is ever pulled straight): a smooth function
-- of the pose and the slope, so the legs move as smoothly as the walk itself. Nothing at all on flat ground.
local SLOPE_BEND, SLOPE_DROP_FOLLOW, SLOPE_BLEND_RATE, SLOPE_DROP_MAX = 0.08, 10, 5, 0.6
-- the lift (not the ankle pivot, which works at any speed) only standing - on a slope, at the end of a stop: lifting a
-- nearly straight leg's foot even a little takes a big bend of the knee, which on the move would only jerk the knees.
-- Full up to FOOT_FULL_SPEED (studs/s), gone by FOOT_OFF_SPEED
local FOOT_FULL_SPEED, FOOT_OFF_SPEED = 0.6, 2.5
local FOOT_LIFT_RATE = 1.0 -- studs/s a foot's lift out of the floor can change
local FOOT_JOINT_RATE = math.rad(240) -- and the hip / knee doing it turn no faster than this (a nearly straight leg bends a
-- lot to lift its foot even a little, so this, not the lift, is what keeps it gentle)
local footParams = RaycastParams.new()
footParams.FilterType = Enum.RaycastFilterType.Exclude
local function groundFeet(char, st, hrp, dt)
	local rootJ = st.joints.Root
	if not (rootJ and rootJ.Parent) then
		return
	end
	local v = hrp.AssemblyLinearVelocity
	local x = clamp((FOOT_OFF_SPEED - Vector3.new(v.X, 0, v.Z).Magnitude) / (FOOT_OFF_SPEED - FOOT_FULL_SPEED), 0, 1)
	local strength = x * x * (3 - 2 * x)
	st.footLift = st.footLift or {}
	local fx = workspace:FindFirstChild("ClimbEffects")
	footParams.FilterDescendantsInstances = if fx then { char, fx } else { char }
	local ltCF = Rig.through(hrp.CFrame, rootJ)
	-- slopes (see SLOPE_BEND): the slope under you, each foot's height above / below the ground under you there, the hips
	local under = workspace:Raycast(hrp.Position, Vector3.new(0, -6, 0), footParams)
	local onSlope = under ~= nil and under.Normal.Y > 0.8 and under.Normal.Y < 0.9995
	st.slopeW = (st.slopeW or 0) + clamp((if onSlope then 1 else 0) - (st.slopeW or 0), -SLOPE_BLEND_RATE * dt, SLOPE_BLEND_RATE * dt)
	if onSlope then
		st.slopeN, st.slopeH = under.Normal, under.Position
	end
	local slopeOff = {}
	local pre = {}
	if st.slopeW > 0.001 and st.slopeN then
		local n, h = st.slopeN, st.slopeH
		local function gY(p)
			return h.Y - (n.X * (p.X - h.X) + n.Z * (p.Z - h.Z)) / n.Y
		end
		local y0 = gY(hrp.Position)
		local lowest = 0
		for _, side in { "Right", "Left" } do
			local hip, knee, ankle = st.joints[side .. "Hip"], st.joints[side .. "Knee"], st.joints[side .. "Ankle"]
			if hip and knee and ankle and hip.Parent and knee.Parent and ankle.Parent then
				local c0h, c1h = Rig.jointFrame(hip)
				local c0k, c1k = Rig.jointFrame(knee)
				local c0a, c1a = Rig.jointFrame(ankle)
				local fp = (ltCF * c0h * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse() * c0a * ankle.Transform * c1a:Inverse()).Position
				slopeOff[side] = (gY(fp) - y0) * st.slopeW
				lowest = math.min(lowest, slopeOff[side])
			end
		end
		local want = math.min(-lowest + SLOPE_BEND * st.slopeW, SLOPE_DROP_MAX)
		st.slopeDrop = (st.slopeDrop or 0) + (want - (st.slopeDrop or 0)) * (1 - math.exp(-SLOPE_DROP_FOLLOW * dt))
	else
		st.slopeDrop = (st.slopeDrop or 0) * math.exp(-SLOPE_DROP_FOLLOW * dt)
	end
	local drop = st.slopeDrop or 0
	if drop > 0.001 then
		pre[rootJ] = rootJ.Transform
		rootJ.Transform = CFrame.new(0, -drop, 0) * rootJ.Transform
		ltCF = Rig.through(hrp.CFrame, rootJ)
		for _, side in { "Right", "Left" } do
			local hip, knee, ankle = st.joints[side .. "Hip"], st.joints[side .. "Knee"], st.joints[side .. "Ankle"]
			if hip and knee and ankle and hip.Parent and knee.Parent and ankle.Parent then
				local c0h, c1h = Rig.jointFrame(hip)
				local c0k, c1k = Rig.jointFrame(knee)
				local c0a, c1a = Rig.jointFrame(ankle)
				local hipCF = ltCF * c0h
				local fp = (hipCF * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse() * c0a * ankle.Transform * c1a:Inverse()).Position
				pre[hip], pre[knee] = hip.Transform, knee.Transform
				Rig.nudgeLimb(hipCF, hip, knee, fp, fp + Vector3.new(0, drop + (slopeOff[side] or 0), 0), 1)
			end
		end
		-- (what we wrote, so next frame's base is still the Animator's pose, not this fed back in)
		for j, p in pre do
			local c = st.cache[j]
			if not c then
				c = { B = p }
				st.cache[j] = c
			end
			if c.W ~= p then
				c.B = p
			end
			c.W = j.Transform
		end
		st.dirty = true
	end
	local step = FOOT_LIFT_RATE * dt
	for _, side in { "Right", "Left" } do
		local hip, knee, ankle = st.joints[side .. "Hip"], st.joints[side .. "Knee"], st.joints[side .. "Ankle"]
		local foot = char:FindFirstChild(side .. "Foot")
		if hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
			local c0h, c1h = Rig.jointFrame(hip)
			local c0k, c1k = Rig.jointFrame(knee)
			local c0a, c1a = Rig.jointFrame(ankle)
			local hipCF = ltCF * c0h
			local function fk()
				return hipCF * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse() * c0a * ankle.Transform * c1a:Inverse()
			end
			local footCF = fk()
			local hit = workspace:Raycast(footCF.Position + Vector3.new(0, 1.2, 0), Vector3.new(0, -2.6, 0), footParams)
			if hit and hit.Normal.Y < 0.8 then
				hit = nil
			end
			local hs = foot.Size * 0.5
			local function sinkOf(cf)
				local n, h = hit.Normal, hit.Position
				local sink = 0
				for sx = -1, 1, 2 do
					for sy = -1, 1, 2 do
						for sz = -1, 1, 2 do
							local p = cf * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z)
							sink = max(sink, h.Y - (n.X * (p.X - h.X) + n.Z * (p.Z - h.Z)) / n.Y - p.Y)
						end
					end
				end
				return sink
			end
			-- first the foot pivots at the ankle (any speed: a toe pushing off, a heel coming down) - no jerk, only the ankle
			local preA = ankle.Transform
			if hit then
				local n, h = hit.Normal, hit.Position
				local shinCF = hipCF * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse()
				Rig.levelFoot(shinCF, ankle, foot, function(p)
					return h.Y - (n.X * (p.X - h.X) + n.Z * (p.Z - h.Z)) / n.Y
				end, FOOT_SINK_OK, math.rad(35))
				if ankle.Transform ~= preA then
					local c = st.cache[ankle]
					if not c then
						c = { B = preA }
						st.cache[ankle] = c
					end
					if c.W ~= preA then
						c.B = preA
					end
					c.W = ankle.Transform
					st.dirty = true
				end
				footCF = fk()
			end
			local sink0 = if hit then sinkOf(footCF) else 0
			-- how far this foot is lifted glides there (FOOT_LIFT_RATE): a foot sitting in a slope or at the end of a stop
			-- comes up out of it, but the toe's moment in the floor as it pushes off isn't chased with a jerk of the knee
			local want = math.clamp(sink0 - FOOT_SINK_OK, 0, FOOT_LIFT_MAX) * strength
			local cur = st.footLift[side] or 0
			cur += math.clamp(want - cur, -step, step)
			st.footLift[side] = cur
			if cur <= 0.003 and st.footShown then
				st.footShown[hip], st.footShown[knee] = nil, nil
			end
			if cur > 0.003 then
				local pre = { [hip] = hip.Transform, [knee] = knee.Transform }
				for _ = 1, 3 do
					-- (a few passes: lifting the foot tips it a little, as the knee bends and the leg swings)
					local need = if hit then cur - (sink0 - sinkOf(footCF)) else cur - (footCF.Position.Y - fk().Position.Y)
					if need < 0.003 then
						break
					end
					local f = fk()
					Rig.nudgeLimb(hipCF, hip, knee, f.Position, f.Position + Vector3.new(0, need, 0), 1)
					if not hit then
						break
					end
					footCF = fk()
				end
				-- the speed limit, against what this leg showed last frame
				st.footShown = st.footShown or {}
				for _, j in { hip, knee } do
					local last = st.footShown[j] or pre[j] -- (just starting: last frame showed the pose as it was)
					if last then
						local axis, ang = (last:Inverse() * j.Transform):ToAxisAngle()
						local capA = FOOT_JOINT_RATE * dt
						if ang > capA then
							j.Transform = last * CFrame.fromAxisAngle(axis, capA)
						end
					end
					st.footShown[j] = j.Transform
				end
				-- (a joint this layer didn't write this frame holds the Animator's pose, so that's its base)
				for _, j in { hip, knee } do
					local c = st.cache[j]
					if not c then
						c = { B = pre[j] }
						st.cache[j] = c
					end
					if c.W ~= pre[j] then
						c.B = pre[j]
					end
					c.W = j.Transform
				end
				st.dirty = true
			end
		end
	end
end

local function getState(char)
	local st = states[char]
	if st and st.joints.Root and st.joints.Root.Parent and st.joints.RightHip.Parent and st.joints.LeftHip.Parent then
		return st
	end
	st = st or {
		phase = 0, moveW = 0, runT = 0, sprintT = 0, hipYaw = 0, hipTarget = 0, dx = 0, dz = 1,
		turnRate = 0, settle = 0, lastLeg = 0, lastStepAt = 0, cache = {}, pose = {}, follow = {}, dirty = false,
		airPose = {}, airW = 0, accF = 0, accS = 0,
	}
	st.joints = {}
	for _, d in char:GetDescendants() do
		if (d:IsA("Motor6D") or d:IsA("AnimationConstraint")) and IS_JOINT[d.Name] then
			st.joints[d.Name] = d
		end
	end
	if not (st.joints.Root and st.joints.RightHip and st.joints.LeftHip) then
		return nil
	end
	states[char] = st
	return st
end

-- what the Animator posed this frame (never our own last write fed back in)
local function baseOf(st, j)
	local c = st.cache[j]
	local cur = j.Transform
	if c and c.W == cur then
		return c.B
	end
	return cur
end
local function write(st, j, base, cf)
	j.Transform = cf
	local c = st.cache[j]
	if not c then
		c = {}
		st.cache[j] = c
	end
	c.B, c.W = base, j.Transform
end

---------------------------------------------------------------- gait pose
-- dirAmp (0..1) shrinks the stride while the direction of travel swings round (e.g. forwards to backwards),
-- so the legs pass smoothly through a short step instead of snapping to the new direction
local function buildGait(st, mx, mz, dirAmp)
	local pose, phase = st.pose, st.phase
	local runT, sprintT = st.runT, st.sprintT
	local function legKey(ch, q)
		return lerp(cyc(WALK_LEG[ch], q), cyc(RUN_LEG[ch], q), runT)
	end
	local function bodyKey(ch)
		return lerp(cyc(WALK_BODY[ch], phase), cyc(RUN_BODY[ch], phase), runT)
	end

	-- hips turn part of the way into the direction of travel; backwards uses the mirrored angle
	local a = deg(math.atan2(mx, mz)) -- 0 = ahead, +90 = right
	local la = if abs(a) > CFG.BackAngle then deg(wrap(rad(a - 180))) else a
	st.hipTarget = clamp(la * CFG.HipTurnShare, -CFG.HipTurnMax, CFG.HipTurnMax) * dirAmp
	local h = st.hipYaw
	-- travel direction as the hips see it
	local lx, lz = sin(rad(a - h)) * dirAmp, math.cos(rad(a - h)) * dirAmp
	mx *= dirAmp
	mz *= dirAmp

	local leanPulse = bodyKey("lean")
	local lean = (lerp(3, 9, runT) + 11 * sprintT) * (0.55 + 0.45 * max(mz, 0)) + leanPulse
	local roll = -mx * lerp(2, 6, runT) + bodyKey("roll")
	local bob = bodyKey("bob") * (1 + 0.4 * sprintT) - 0.04 * sprintT
	local sway = bodyKey("sway")
	local twist = lerp(5, 9, runT) * legKey("swing", phase) * lz

	pose.Root = CFrame.new(sway, bob, 0) * CFrame.Angles(0, rad(-h + twist), 0) * CFrame.Angles(rad(-lean), 0, rad(roll))
	-- the chest undoes the hip turn and part of each push (a little wave up the spine)
	pose.Waist = ang(-lerp(1, 4, runT) + leanPulse * 0.5, h - twist * 1.6, -roll * 0.5)
	pose.Neck = ang(lean * 0.6 + lerp(1, 4, runT) - leanPulse * 0.3, twist * 0.6, -roll * 0.4)

	local A = lerp(26, 36, runT) + 6 * sprintT
	local As = lerp(14, 20, runT)
	local ARM = CFG.Arm
	local Aa = (lerp(ARM.ShoulderSwing, ARM.ShoulderSwingFast, runT) + 9 * sprintT) * (0.4 + 0.6 * abs(lz)) * ARM.SpringComp
	local elbowMean = lerp(ARM.ElbowMean, ARM.ElbowMeanFast, runT) + 5 * sprintT
	for i = 1, 2 do
		local side = if i == 1 then 1 else -1
		local pre = if i == 1 then "Right" else "Left"
		local q = phase + (if i == 1 then 0 else 0.5)
		local swing, flex, kneeK, stance, ankleK = legKey("swing", q), legKey("flex", q), legKey("knee", q), legKey("stance", q), legKey("ankle", q)
		stance = clamp(stance, 0, 1)
		local hipX = A * swing * lz + flex * (0.45 + 0.55 * max(lz, 0))
		local hipZ = As * swing * lx + side * (1.5 + 1.5 * (1 - stance))
		local knee = -(kneeK + 8 * sprintT * (1 - stance))
		-- keep the planted foot flat (pelvis lean + hip + knee + ankle = 0); heel-strike going forwards,
		-- toe-first going backwards, roll off the toes, toes up through the swing
		local flat = lean - hipX - knee
		local ankle = flat * stance + ankleK * lz + 5 * (1 - stance) * (1 - abs(lz))
		pose[pre .. "Hip"] = ang(hipX, 0, hipZ)
		pose[pre .. "Knee"] = ang(knee, 0, 0)
		pose[pre .. "Ankle"] = ang(ankle, 0, 0)
		-- this arm hangs and swings with the opposite leg, trailing it a little like a pendulum
		local armSwing = clamp(legKey("swing", q + 0.5 - ARM.Lag), -1, 1)
		pose[pre .. "Shoulder"] = ang(ARM.ShoulderMean + Aa * armSwing, 0, side * (ARM.Abduction - ARM.AbductionSwing * armSwing))
		pose[pre .. "Elbow"] = ang(max(0, elbowMean + ARM.ElbowSwing * armSwing), 0, 0)
		pose[pre .. "Wrist"] = ang(ARM.Wrist + ARM.WristSwing * armSwing, 0, 0)
	end
end

---------------------------------------------------------------- air pose
local function buildAir(st, vy)
	local a = st.air
	local P = st.airPose
	local t = if a then a.t else 0.3
	local stride = if a then a.stride else 0
	local lead = if a then a.lead else 1
	local push = clamp(1 - t / 0.13, 0, 1) -- legs still extending off the ground
	local rising = clamp(vy / 25, 0, 1)
	local reach = clamp(-vy / 32, 0, 1) -- reaching down for the ground
	local tuck = clamp(t / 0.17, 0, 1) * (1 - reach) * (1 - push * 0.7)
	local flail = clamp((t - AIR.FlailAfter) / 0.5, 0, 1) * clamp((-vy - 40) / 25, 0, 1)
	-- a real drop (faster than any jump lands): running off an edge or a leap that carries on down, not a hop coming down
	local drop = clamp((-vy - AIR.DropFrom) / AIR.DropOver, 0, 1)
	local w = t * 7.5
	local lean = lerp(4, 13, stride) * (1 - reach * 0.6) + 4 * rising
	P.Root = CFrame.new(0, -0.12 * tuck * (1 - stride), 0) * CFrame.Angles(rad(-lean), 0, 0)
	P.Waist = ang(-2 + 4 * reach, 0, 0)
	P.Neck = ang(lean * 0.55 - 5 * reach, 0, 0) -- eyes stay on where you're going
	for i = 1, 2 do
		local side = if i == 1 then 1 else -1
		local pre = if i == 1 then "Right" else "Left"
		local isLead = lead == side
		-- standing jump: both knees come up, then reach down
		local hipS = AIR.TuckHip * tuck + AIR.ReachHip * reach + (if isLead then 7 else -3) * tuck
		local kneeS = AIR.TuckKnee * tuck + AIR.ReachKnee * reach + (if isLead then 0 else 10) * tuck
		-- running leap: lead knee up and forward, the other trailing, both come under you for the landing
		local hipR = if isLead then lerp(AIR.StrideHip, 24, reach) else lerp(AIR.TrailHip, 6, reach)
		local kneeR = if isLead then lerp(AIR.StrideKnee, 18, reach) else lerp(AIR.TrailKnee, 28, reach)
		local hip, knee = lerp(hipS, hipR, stride), lerp(kneeS, kneeR, stride)
		-- push-off: legs straightening, toes pointed
		hip = lerp(hip, if isLead then 20 * stride else -10 * stride, push)
		knee = lerp(knee, 6 + 12 * stride, push)
		-- a long fall: the legs pedal
		local ph = if isLead then 0 else math.pi
		hip += flail * 24 * sin(w + ph)
		knee += flail * (18 + 16 * sin(w + 1 + ph))
		P[pre .. "Hip"] = ang(hip, 0, side * (2 + 3 * tuck))
		P[pre .. "Knee"] = ang(-knee, 0, 0)
		P[pre .. "Ankle"] = ang(lerp(-12, 8, reach) - 16 * push, 0, 0)
		-- arms: swing forward with the push, open out for balance, opposite the legs in a stride; windmill on a long fall
		-- in a leap the arms come down toward the landing as you drop (reach)
		local fwd = lerp(AIR.ArmForward * (0.6 + 0.4 * rising), lerp(if isLead then AIR.StrideArmOutForward else AIR.StrideArmUp, 30, reach), stride)
		local wind = flail * 42 * sin(w * 1.3 + (if side == 1 then 0 else math.pi))
		fwd = lerp(fwd, 32, push * 0.6)
		local out = AIR.ArmOut * (0.45 + 0.55 * reach) * (1 - push * 0.5) + flail * 26
		out = lerp(out, if isLead then lerp(AIR.StrideArmOut, 35, reach) else lerp(AIR.StrideArmUpOut, 20, reach), stride)
		out = lerp(out, AIR.DropArmOut, drop)
		fwd = lerp(fwd, AIR.DropArmForward, drop) + wind
		P[pre .. "Shoulder"] = ang(fwd, 0, side * out)
		local elbow = AIR.ElbowBend * (0.7 + 0.3 * tuck) + flail * 16
		elbow = lerp(elbow, if isLead then 30 else lerp(AIR.StrideArmUpElbow, 40, reach), stride)
		elbow = lerp(elbow, AIR.DropElbow, drop)
		P[pre .. "Elbow"] = ang(elbow, 0, 0)
		P[pre .. "Wrist"] = ang(-6, 0, 0)
	end
end

---------------------------------------------------------------- per character
local function release(st)
	if st.dirty then
		for _, j in st.joints do
			if j.Parent then
				local c = st.cache[j]
				if c and c.W == j.Transform then
					j.Transform = c.B
				end
			end
		end
		st.dirty = false
	end
	table.clear(st.follow)
end

local function stepChar(char, dt, now)
	local hum = char:FindFirstChildOfClass("Humanoid")
	local hrp = char:FindFirstChild("HumanoidRootPart")
	if not (hum and hrp) or hum.RigType ~= Enum.HumanoidRigType.R15 then
		return
	end
	local st = getState(char)
	if not st then
		return
	end
	local cf = hrp.CFrame
	local rootYaw = yawOf(cf)
	local hs = hum:GetState()
	local active = hum.Health > 0
		and char:GetAttribute(Attr.Climbing) ~= true
		and (char:GetAttribute(Attr.ClimbPose) or "") == ""
		and not hum.Sit
		and hs ~= HS.Swimming and hs ~= HS.PlatformStanding and hs ~= HS.Dead and hs ~= HS.Ragdoll and hs ~= HS.Physics
	if not active then
		st.moveW, st.lowerYaw, st.step, st.lastYaw = 0, nil, nil, rootYaw
		st.air, st.airW, st.land, st.lastFlatV = nil, 0, nil, nil
		st.gunW, st.aimW, st.relW = 0, 0, 0
		st.swivelR, st.swivelL = nil, nil
		release(st)
		return
	end

	local v = hrp.AssemblyLinearVelocity
	local flatV = Vector3.new(v.X, 0, v.Z)
	local speed = flatV.Magnitude
	local grounded
	if char == player.Character then
		grounded = hum.FloorMaterial ~= Air
	else
		grounded = abs(v.Y) < 3 and hs ~= HS.Freefall and hs ~= HS.Jumping
	end

	-- direction of travel relative to where the body faces (x = right, z = ahead), smoothed
	local fwd = Vector3.new(cf.LookVector.X, 0, cf.LookVector.Z)
	local right = Vector3.new(cf.RightVector.X, 0, cf.RightVector.Z)
	if speed > 0.3 then
		local k = 1 - exp(-9 * dt)
		st.dx += (flatV:Dot(right) / speed - st.dx) * k
		st.dz += (flatV:Dot(fwd) / speed - st.dz) * k
	end
	-- acceleration along and across the body: lean into starts, sit back on stops, bank into turns
	if st.lastFlatV and dt > 0 then
		local acc = (flatV - st.lastFlatV) / dt
		st.accF = approach(st.accF, if grounded then clamp(acc:Dot(fwd), -80, 80) else 0, 7, dt)
		st.accS = approach(st.accS, if grounded then clamp(acc:Dot(right), -80, 80) else 0, 7, dt)
	end
	st.lastFlatV = flatV
	-- in the air: how long, how fast you left, which leg was leading; touching down starts a landing
	if not grounded then
		if not st.air then
			local sw = lerp(cyc(WALK_LEG.swing, st.phase), cyc(RUN_LEG.swing, st.phase), st.runT)
			st.air = { t = 0, stride = clamp((speed - 5) / 7, 0, 1) * clamp(st.moveW * 1.5, 0, 1), lead = if sw >= 0 then 1 else -1, vy = v.Y }
		end
		st.air.t += dt
		st.air.vy = v.Y
	elseif st.air then
		local impact = -st.air.vy
		if st.air.t > 0.12 and impact > 6 then
			st.land = { t = 0, hard = 0.18 + 0.82 * clamp((impact - AIR.LandSpeedMin) / (AIR.LandSpeedMax - AIR.LandSpeedMin), 0, 1) }
		end
		st.air = nil
	end
	st.airW = approach(st.airW, if st.air and st.air.t > 0.03 then 1 else 0, if st.air then AIR.BlendIn else AIR.BlendOut, dt)

	local dm = math.sqrt(st.dx * st.dx + st.dz * st.dz)
	local mx = if dm > 1e-3 then st.dx / dm else 0
	local mz = if dm > 1e-3 then st.dz / dm else 1
	local dirAmp = clamp(dm / 0.6, 0, 1)
	dirAmp = dirAmp * dirAmp * (3 - 2 * dirAmp)

	local target = if grounded then clamp((speed - CFG.MinSpeed) / (CFG.FullSpeed - CFG.MinSpeed), 0, 1) else 0
	if st.moveW < 0.02 and target > 0 then
		st.phase = 0.52 -- start each walk with the right foot coming off the ground
	end
	st.moveW = approach(st.moveW, target, if target > st.moveW then CFG.BlendIn else CFG.BlendOut, dt)
	st.runT = approach(st.runT, clamp((speed - CFG.WalkSpeed) / (CFG.RunSpeed - CFG.WalkSpeed), 0, 1), 6, dt)
	st.sprintT = approach(st.sprintT, clamp((speed - CFG.RunSpeed) / (CFG.SprintSpeed - CFG.RunSpeed), 0, 1), 6, dt)
	local moveW = st.moveW
	if moveW > 0.001 then
		if grounded then
			local cycle = lerp(CFG.CycleWalk, CFG.CycleRun, st.runT) + (CFG.CycleSprint - CFG.CycleRun) * st.sprintT
			st.phase = (st.phase + speed * dt / cycle) % 1
		end
		buildGait(st, mx, mz, dirAmp)
		st.hipYaw = approach(st.hipYaw, if target > 0.05 then st.hipTarget else 0, 6, dt)
	else
		st.hipYaw = 0
	end

	-- turning on the spot: the feet stay planted while the body turns, then step round
	local tw = (1 - moveW) * (if grounded then 1 else 0)
	local rate = if st.lastYaw then wrap(rootYaw - st.lastYaw) / max(dt, 1e-3) else 0
	st.lastYaw = rootYaw
	st.turnRate = approach(st.turnRate, rate, 10, dt)
	local diff, lift, liftLeg, shift, dip = 0, 0, 0, 0, 0
	if tw > 0.05 then
		if not st.lowerYaw then
			st.lowerYaw = rootYaw
		end
		diff = wrap(st.lowerYaw - rootYaw)
		local maxD = rad(CFG.TurnStepMax)
		if abs(diff) > maxD then
			diff = math.sign(diff) * maxD
			st.lowerYaw = wrap(rootYaw + diff)
		end
		if not st.step then
			if abs(diff) > rad(CFG.TurnSettleAngle) and abs(st.turnRate) < rad(25) then
				st.settle += dt
			else
				st.settle = 0
			end
			if abs(diff) > rad(CFG.TurnStepAngle) or st.settle > CFG.TurnSettleDelay then
				local turnSign = -math.sign(diff) -- +1: the body has turned left of the feet
				local leg = if turnSign > 0 then -1 else 1 -- lead with the foot on the turning side
				if leg == st.lastLeg and now - st.lastStepAt < 0.5 then
					leg = -leg
				end
				local fast = clamp(abs(st.turnRate) / rad(360), 0, 1)
				st.step = {
					from = st.lowerYaw,
					over = if abs(st.turnRate) > rad(40) then rad(CFG.TurnOvershoot) * turnSign else 0,
					t = 0,
					dur = lerp(CFG.StepTime, CFG.StepTimeFast, fast),
					leg = leg,
				}
				st.settle = 0
			end
		end
		local step = st.step
		if step then
			step.t += dt
			local u = clamp(step.t / step.dur, 0, 1)
			st.lowerYaw = step.from + wrap(rootYaw + step.over - step.from) * seq(TURN_STEP.turn, u)
			lift, liftLeg = max(0, seq(TURN_STEP.lift, u)), step.leg
			shift, dip = seq(TURN_STEP.shift, u), max(0, seq(TURN_STEP.dip, u))
			if u >= 1 then
				st.step, st.lastLeg, st.lastStepAt = nil, step.leg, now
			end
		end
		diff = wrap(st.lowerYaw - rootYaw)
	else
		st.lowerYaw, st.step, st.settle = nil, nil, 0
	end

	-- air pose, landing and acceleration layers
	local airW = st.airW
	if airW > 0.001 then
		buildAir(st, v.Y)
	end
	local land = 0
	if st.land then
		st.land.t += dt
		local u = st.land.t / (AIR.LandTime * (0.7 + 0.8 * st.land.hard))
		if u >= 1 then
			st.land = nil
		else
			land = max(0, seq(LAND_CURVE, u)) * st.land.hard
		end
	end
	local gw = moveW * (1 - airW)
	local accLean = clamp(st.accF * 0.3, -9, 11) * gw
	local bank = clamp(-st.accS * 0.2, -10, 10) * gw

	-- the pistol (GunPose): how far the gun is out / aimed / reloading, and where the aim is
	local gp = GunPose.update(char, st, cf, now, dt, char == player.Character)
	local gunW = gp.gunW

	-- write: gait blended over the Animator's pose, the air pose over that, turning and landing layers on top,
	-- the pistol layer, then follow-through
	local using = gunW > 0.001 or gw > 0.001 or airW > 0.001 or land > 0.001 or (tw > 0.05 and (abs(diff) > 1e-3 or lift > 0 or dip > 0))
	if not using then
		release(st)
		if grounded and char == player.Character then
			groundFeet(char, st, hrp, dt)
		end
		return
	end
	local pose = st.pose
	local k = tw
	local dipBend = clamp(dip / 0.05, 0, 1) * k -- the standing leg gives a little as the weight lands
	local layered = land > 0.001 or abs(accLean) > 0.05 or abs(bank) > 0.05
	local outs, bases = st.outs or {}, st.bases or {}
	st.outs, st.bases = outs, bases
	table.clear(outs)
	table.clear(bases)
	for name, j in st.joints do
		if j.Parent then
			local base = baseOf(st, j)
			local out = base
			local p = pose[name]
			if p and gw > 0.001 then
				out = base:Lerp(p, gw)
			end
			local ap = st.airPose[name]
			if ap and airW > 0.001 then
				out = out:Lerp(ap, airW)
			end
			if k > 0.05 then
				if name == "Root" then
					out = CFrame.new(-liftLeg * shift * k, -(dip + 0.03 * lift) * k, 0) * CFrame.Angles(0, diff * 0.5 * k, 0) * out
				elseif name == "Waist" then
					out = CFrame.Angles(0, -diff * 0.5 * k, 0) * ang(0, 0, liftLeg * 2 * lift * k) * out
				else
					local side = if string.sub(name, 1, 5) == "Right" then 1 else -1
					local stepping = liftLeg == side
					local l = if stepping then lift * k else 0
					local b = if liftLeg ~= 0 and not stepping then dipBend else 0
					local part = string.sub(name, if side == 1 then 6 else 5)
					if part == "Hip" then
						out = CFrame.Angles(0, diff * 0.5 * k, 0) * ang(12 * l + 5 * b, 0, side * 3 * l) * out
					elseif part == "Knee" then
						out = ang(-26 * l - 10 * b, 0, 0) * out
					elseif part == "Ankle" then
						out = ang(12 * l + 5 * b, 0, 0) * out
					end
				end
			end
			if layered then
				if name == "Root" then
					out = CFrame.new(0, -AIR.LandDrop * land, 0) * CFrame.Angles(rad(-(AIR.LandLean * land + accLean)), 0, rad(bank)) * out
				elseif name == "Waist" then
					out = ang(5 * land - accLean * 0.25, 0, -bank * 0.3) * out
				elseif name == "Neck" then
					out = ang(-10 * land + accLean * 0.4, 0, -bank * 0.3) * out
				else
					local side = if string.sub(name, 1, 5) == "Right" then 1 else -1
					local part = string.sub(name, if side == 1 then 6 else 5)
					if part == "Hip" then
						out = ang(AIR.LandHip * land, 0, side * 3 * land) * out
					elseif part == "Knee" then
						out = ang(-AIR.LandKnee * land, 0, 0) * out
					elseif part == "Ankle" then
						out = ang((AIR.LandKnee - AIR.LandHip + AIR.LandLean) * land * 0.9 + accLean * 0.7, 0, 0) * out
					elseif part == "Shoulder" then
						out = ang(22 * land - accLean * 0.6, 0, side * 10 * land) * out
					elseif part == "Elbow" then
						out = ang(24 * land, 0, 0) * out
					end
				end
			end
			outs[name], bases[name] = out, base
		end
	end
	GunPose.spine(st, outs, gp, rootYaw)
	local function finish(name, out, rate)
		rate = rate or CFG.Follow[name]
		if rate then
			local prev = st.follow[name]
			if prev then
				out = prev:Lerp(out, 1 - exp(-rate * dt))
			end
			st.follow[name] = out
		end
		write(st, st.joints[name], bases[name], out)
		return out
	end
	-- the spine first, so the arms are solved from where the chest really ends up
	local done = {}
	for _, name in { "Root", "Waist", "Neck" } do
		if outs[name] then
			done[name] = finish(name, outs[name])
		end
	end
	local armW = GunPose.arms(char, st, outs, done, hrp, cf, gp, now, dt, gw)
	for name, out in outs do
		if not done[name] then
			local rate = CFG.Follow[name]
			local aw = armW and armW[name]
			if rate and aw then
				rate = lerp(rate, GunPose.GUN.ArmFollow, aw)
			end
			finish(name, out, rate)
		end
	end
	if grounded and char == player.Character then
		groundFeet(char, st, hrp, dt)
	end
	st.dirty = true
end

-- on Stepped: after the Animator, and always before every PreSimulation handler - so the climbing / vaulting layer
-- (ClimbController, on PreSimulation) always goes on top of this and has the last word, whichever script started
-- first (handlers on one signal run newest-first, so on the same signal the order would change from session to session)
RunService.Stepped:Connect(function(_, dt)
	dt = math.min(dt, 1 / 15)
	local now = os.clock()
	for _, p in Players:GetPlayers() do
		local char = p.Character
		if char then
			stepChar(char, dt, now)
		end
	end
end)

---------------------------------------------------------------- momentum (local player)
-- Movement builds up and fades instead of snapping: the stick sets where you want to go, and the move the
-- humanoid gets eases toward it (quicker to stop than to start, hardly any steering in the air), so starts,
-- stops and turns have weight for the animation layers above to show.
local Controls = nil
task.spawn(function()
	Controls = MoveInput.controls() -- Shared.MoveInput finds the PlayerModule's controls, wherever the place keeps them
end)
local moveVec = Vector3.zero
local tap = nil :: any -- the move you set off on: { from = where, dir = which way, at = when the stick was last held }
local walkToggled = false
local fallPeak, wasAir, heavyT, heavyDur = 0, false, 0, 1 -- (a heavy landing: the hardest fall speed, and how long left)
game:GetService("ContextActionService"):BindAction("UC_WalkToggle", function(_, state)
	if state == Enum.UserInputState.Begin then
		walkToggled = not walkToggled
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.KeyCode.LeftControl)
RunService:BindToRenderStep("MovementMomentum", Enum.RenderPriority.Input.Value + 1, function(dt)
	local char = player.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	if not (hum and Controls) or hum.Health <= 0 then
		return
	end
	if char:GetAttribute(Attr.Climbing) == true or hum.Sit then
		moveVec = Vector3.zero
		return
	end
	local raw = MoveInput.vector()
	local dbg = script:GetAttribute("DebugStick") -- testing: a stick held in this direction (x right, z back)
	if typeof(dbg) == "Vector3" then
		raw = dbg
	end
	local look = workspace.CurrentCamera.CFrame.LookVector
	local f = Vector3.new(look.X, 0, look.Z)
	f = if f.Magnitude > 1e-3 then f.Unit else Vector3.new(0, 0, -1)
	local r = Vector3.new(-f.Z, 0, f.X)
	local want = r * raw.X - f * raw.Z
	if want.Magnitude > 0.05 and MoveInput.analog() then
		want = want.Unit -- analog pace is already carried by Humanoid.WalkSpeed (ShoulderCamera); don't scale it twice
	end
	if want.Magnitude > 1 then
		want = want.Unit
	end
	if (walkToggled or script:GetAttribute("DebugWalk") == true) and want.Magnitude > MOVE.WalkFraction then
		want = want.Unit * MOVE.WalkFraction
	end
	-- a tap carries: once you set off you go at least MOVE.TapDistance, even if the stick is let go straight away.
	-- Not while aiming, not in the air, and never on over an edge (the ground 2.5 studs ahead must be there)
	local tapRoot = char:FindFirstChild("HumanoidRootPart")
	if raw.Magnitude > 0.1 and want.Magnitude > 0.05 then
		tap = tap or { from = tapRoot and tapRoot.Position }
		tap.dir, tap.at = want, os.clock()
	elseif tap then
		local carry = false
		if tapRoot and tap.from and os.clock() - tap.at < MOVE.TapTime and hum.FloorMaterial ~= Air and (char:GetAttribute(Attr.GunState) or 0) < 2
			and ((tapRoot.Position - tap.from) * Vector3.new(1, 0, 1)).Magnitude < MOVE.TapDistance then
			local rp = RaycastParams.new()
			rp.FilterDescendantsInstances = { char }
			carry = workspace:Raycast(tapRoot.Position + tap.dir.Unit * 2.5, Vector3.new(0, -8, 0), rp) ~= nil
		end
		if carry then
			want = tap.dir
		else
			tap = nil
		end
	end
	local h = math.min(dt, 1 / 20)
	-- a heavy landing: falling fast enough, touching down stops you dead; you get going again over HeavyLandTime
	local hrpNow = char:FindFirstChild("HumanoidRootPart")
	local airNow = hum.FloorMaterial == Air
	if airNow and hrpNow then
		fallPeak = math.max(fallPeak, -hrpNow.AssemblyLinearVelocity.Y)
	elseif wasAir then
		if fallPeak >= MOVE.HeavyLandSpeed then
			local hard = math.clamp((fallPeak - MOVE.HeavyLandSpeed) / math.max(AIR.LandSpeedMax - MOVE.HeavyLandSpeed, 1), 0, 1)
			heavyDur = MOVE.HeavyLandTime * (0.6 + 0.4 * hard)
			heavyT = heavyDur
			moveVec = Vector3.zero
			char:SetAttribute(Attr.HeavyLanding, os.clock() + heavyDur)
		end
		fallPeak = 0
	end
	if not airNow then
		fallPeak = 0
	end
	wasAir = airNow
	if char:GetAttribute(Attr.Sliding) == true then
		-- sliding down ground too steep to stand on (ClimbController drives it): keep up with the slide's own speed, so
		-- the Humanoid faces down the slope and at the bottom the run carries on from it instead of stopping dead
		local hrp = char:FindFirstChild("HumanoidRootPart")
		if hrp then
			local v = hrp.AssemblyLinearVelocity
			moveVec = Vector3.new(v.X, 0, v.Z) / math.max(hum.WalkSpeed, 1)
			if moveVec.Magnitude > 1 then
				moveVec = moveVec.Unit
			end
		end
		hum:Move(moveVec, false)
		return
	end
	if hum.FloorMaterial == Air then
		-- in the air you keep your momentum: letting go doesn't brake you, the stick only nudges you (a jump's own arc,
		-- in ClimbController, does the same for jumps); landing, the run carries on from whatever speed you come down with
		local hrp = char:FindFirstChild("HumanoidRootPart")
		local vel = moveVec
		if hrp then
			local v = hrp.AssemblyLinearVelocity
			vel = Vector3.new(v.X, 0, v.Z) / math.max(hum.WalkSpeed, 1)
		end
		local d = if want.Magnitude < 0.05 then Vector3.zero else want - vel
		local maxD = MOVE.AirSteer * h
		moveVec = vel + (if d.Magnitude > maxD then d.Unit * maxD else d)
	elseif want.Magnitude < 0.05 then
		moveVec *= math.exp(-MOVE.Decel * h) -- let go: brake to a stop
	else
		-- starting off to the side or behind: turn into it first with a small step, then go (not while aiming:
		-- then you keep your back to the camera and side-step / back up instead)
		local hrp = char:FindFirstChild("HumanoidRootPart")
		if hrp and moveVec.Magnitude < 0.3 and (char:GetAttribute(Attr.GunState) or 0) < 2 then
			local look = hrp.CFrame.LookVector
			local face = Vector3.new(look.X, 0, look.Z)
			if face.Magnitude > 1e-3 and want.Unit:Dot(face.Unit) < MOVE.TurnFirstDot then
				want = want.Unit * math.min(want.Magnitude, MOVE.TurnFirstCreep)
			end
		end
		local cur, wantDir, wantMag = moveVec.Magnitude, want.Unit, want.Magnitude
		if cur < 0.12 then
			-- setting off: straight off the way you push, building up speed
			moveVec = wantDir * (cur + (wantMag - cur) * (1 - math.exp(-MOVE.Accel * h)))
		else
			local curDir = moveVec.Unit
			local angle = math.acos(math.clamp(curDir:Dot(wantDir), -1, 1))
			if angle > math.rad(MOVE.PlantAngle) then
				-- reversing at speed: plant and stop first (the momentum carries you on a little), then push off
				moveVec = curDir * (cur * math.exp(-MOVE.PlantDecel * h))
			else
				-- momentum: the heading swings round toward the stick at a limited rate (a wider arc the faster you go)...
				local turnRate = math.rad(MOVE.TurnRateSlow + (MOVE.TurnRateFast - MOVE.TurnRateSlow) * math.clamp(cur, 0, 1))
				local step = math.min(angle, turnRate * h)
				local newDir = wantDir
				if angle - step > 1e-4 then
					local axis = curDir:Cross(wantDir)
					newDir = if axis.Magnitude > 1e-6 then CFrame.fromAxisAngle(axis.Unit, step) * curDir else wantDir
				end
				-- ...and the speed builds toward what the stick asks, giving a little up while a hard turn comes round
				local turning = math.clamp((angle - step) / math.rad(90), 0, 1)
				local target = wantMag * (1 - MOVE.TurnSpeedLoss * turning)
				local k = if target > cur then MOVE.Accel else MOVE.Decel
				moveVec = newDir * (cur + (target - cur) * (1 - math.exp(-k * h)))
			end
		end
	end
	if want.Magnitude < 0.05 and moveVec.Magnitude < 0.03 then
		moveVec = Vector3.zero
	end
	if heavyT > 0 then
		-- coming up out of a heavy landing: how fast you may go comes back as you rise (and no jumping out of it)
		hum.Jump = false
		heavyT -= h
		local u = math.clamp(1 - heavyT / heavyDur, 0, 1)
		local cap = u * u * (3 - 2 * u)
		if moveVec.Magnitude > cap then
			moveVec = if cap > 1e-3 then moveVec.Unit * cap else Vector3.zero
		end
	end
	hum:Move(moveVec, false)
end)
