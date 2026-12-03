-- MOCAP BODY (client): plays the explorer's motion-capture clips on his 53-bone body (MocapBodyServer puts it on
-- every character), for every character on this client, the way Locomotion does.
--   * On foot: idle, walk, jog and sprint (Quaternius' Universal Animation Library, CC0) blended by speed on one
--     shared cycle, each clip at the speed it was captured at, so the planted foot stays put. Jumps start at the
--     push-off frame; the landing plays its first 30% only (no squat); ground <-> air cross-fades in 0.15 s.
--   * Gun drawn: the mocap pistol stance over the legs' clip (the stance clips carry the upper body only); a long gun
--     gets the mocap rifle hold instead, the rifle laid in the fists (grip in the right, handguard toward the left).
--     Aiming, the body bends toward the camera's pitch: the chest takes 40%, the arms the rest.
--   * The invisible R15 body underneath is put on the new body's bones every frame, so the guns, the holster and
--     the hit boxes stay with what you see.
--   * Climbing, cover, slides, actions and death have no mocap yet: there the new body's bones follow the R15
--     joints the existing systems animate, so nothing those systems do is lost.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr

local lp = Players.LocalPlayer

local ANIM = {   -- uploaded KeyframeSequences, made from the UAL clips by Blender (export_roblox.py)
	idle = 109689263141887, walk = 122082378035325, jog = 122158673978102, sprint = 102568934862376,
	jump_start = 102821051062838, jump = 76029012776463, land = 105445246394350,
	-- the stances with the mocap's forward neck pulled back in the clip (neckfix.py): pistol 14 -> 7 degrees off the
	-- chest's line, rifle 42 -> 10
	-- and the right hand closed round the CZ 75's grip (fit_grip.py: the UAL fist is a loose one for a fatter gun)
	pistol_idle = 122895746759303, pistol_aim = 84051434921357,
	rifle_hold = 125653367029275,   -- Mesh2Motion's rifle-idle (CC0) on this skeleton, support hand by IK, both hands'
	-- fingers closed round the AKM (export_rifle_grip.py, fit_ak.py)
}
-- a rifle in the fists: the pistol grip in the right, the line from it to the handguard through the left (Frame space)
-- (the AK is a real AKM at the explorer's size: 2.48 studs, scaled 0.855 from the model it was built as)
-- (each is where that fist's knuckles sit on the gun, fitted in Blender against the AKM's mesh by fit_ak.py)
local RIFLE_GRIP = Vector3.new(0.1175, -0.1341, 0.3732)   -- right knuckles on the grip's right side, the index up at the trigger
local RIFLE_FORE = Vector3.new(0.023, -0.0529, -0.3085)   -- left knuckles on the handguard's right (it goes there by IK)
local BLADE = math.rad(30)       -- a rifle shooter's chest turned right so the left shoulder comes forward
local RIFLE_KICK_T, RIFLE_CLIMB, RIFLE_PUSH = 0.06, math.rad(3.5), 0.06   -- recoil: decay (s), muzzle climb, push back
local LOW_READY = math.rad(35)   -- a drawn rifle's muzzle below level
-- a fist's place: its four root knuckles (rigid on the hand, so closing the fingers never moves the gun)
local FIST = { "DEF-f_index.01.", "DEF-f_middle.01.", "DEF-f_ring.01.", "DEF-f_pinky.01." }
-- the speed (studs/s) each stride clip was captured at: how fast its planted toe slides back, measured by playing
-- the clip alone on this body (walk 2.87, jog 15.69). The sprint is barely on the ground to measure: Relic Engine's
-- 7.05 m/s for the same clip, at 2.7277 studs/m. (The game's run, 17 studs/s, is the jog played as made.)
local GAIT = { { "idle", 0 }, { "walk", 2.87 }, { "jog", 15.69 }, { "sprint", 19.23 } }
local MADE = {}
for _, g in GAIT do MADE[g[1]] = g[2] end
local PUSHOFF = 0.25      -- s into jump_start when the feet leave the ground
local LAND_PART = 0.25    -- of the landing clip played: the impact, not the squat
local LAND_WEIGHT = 0.45  -- and only that much of it over the strides: in full its first frames drop the hips 44 cm
local FADE = 0.15         -- s, ground <-> air and in / out of the stance
local AIM_CHEST = 0.4     -- share of the aim pitch the chest takes (the arms take the rest)

-- each R15 part: the bone whose turn it takes, and the bone whose head is its joint with its parent
local MAP = {
	LowerTorso = { "DEF-hips", "DEF-hips" }, UpperTorso = { "DEF-spine.003", "DEF-spine.001" },
	Head = { "DEF-head", "DEF-neck" },
	LeftUpperArm = { "DEF-upper_arm.L", "DEF-upper_arm.L" }, LeftLowerArm = { "DEF-forearm.L", "DEF-forearm.L" },
	LeftHand = { "DEF-hand.L", "DEF-hand.L" }, RightUpperArm = { "DEF-upper_arm.R", "DEF-upper_arm.R" },
	RightLowerArm = { "DEF-forearm.R", "DEF-forearm.R" }, RightHand = { "DEF-hand.R", "DEF-hand.R" },
	LeftUpperLeg = { "DEF-thigh.L", "DEF-thigh.L" }, LeftLowerLeg = { "DEF-shin.L", "DEF-shin.L" },
	LeftFoot = { "DEF-foot.L", "DEF-foot.L" }, RightUpperLeg = { "DEF-thigh.R", "DEF-thigh.R" },
	RightLowerLeg = { "DEF-shin.R", "DEF-shin.R" }, RightFoot = { "DEF-foot.R", "DEF-foot.R" },
}
local JOINTS = {   -- parent first
	{ "Root", "LowerTorso" }, { "Waist", "UpperTorso" }, { "Neck", "Head" },
	{ "LeftShoulder", "LeftUpperArm" }, { "LeftElbow", "LeftLowerArm" }, { "LeftWrist", "LeftHand" },
	{ "RightShoulder", "RightUpperArm" }, { "RightElbow", "RightLowerArm" }, { "RightWrist", "RightHand" },
	{ "LeftHip", "LeftUpperLeg" }, { "LeftKnee", "LeftLowerLeg" }, { "LeftAnkle", "LeftFoot" },
	{ "RightHip", "RightUpperLeg" }, { "RightKnee", "RightLowerLeg" }, { "RightAnkle", "RightFoot" },
}
local ROT_BONE = {}   -- bone -> R15 part whose turn it takes when the R15 rig leads
for part, m in MAP do ROT_BONE[m[1]] = part end

local bodies = {}   -- [character] = state

local function approach(x, target, rate, dt)
	if x < target then return math.min(target, x + rate * dt) end
	return math.max(target, x - rate * dt)
end

local function bind(char: Model)
	if bodies[char] then return end
	local hrp = char:WaitForChild("HumanoidRootPart", 10) :: BasePart?
	local hum = char:WaitForChild("Humanoid", 10) :: Humanoid?
	local body = char:WaitForChild("MocapBody", 15) :: Model?
	if not (hrp and hum and body) or bodies[char] then return end
	local root = body:WaitForChild("RootPart", 5) :: BasePart?
	local weld = root and root:WaitForChild("MocapWeld", 5) :: Weld?
	if not (root and weld) then return end
	local bones, order = {}, {}
	local function collect(inst)
		for _, c in inst:GetChildren() do
			if c:IsA("Bone") then bones[c.Name] = c; table.insert(order, c); collect(c) end
		end
	end
	collect(root)
	local motors, parts = {}, {}
	for _, j in JOINTS do
		local p = char:WaitForChild(j[2], 5)
		local m = p and p:FindFirstChild(j[1])
		if not (m and m:IsA("Motor6D") and bones[MAP[j[2]][1]]) then return end
		motors[j[2]], parts[j[2]] = m, p
	end
	-- rest poses, in the HumanoidRootPart's space: the R15 parts from their joints (arms raised to a T, the new
	-- body's rest pose) and the bones from the weld, so the two line up limb for limb
	local restP = { HumanoidRootPart = CFrame.identity }
	for _, j in JOINTS do
		local m = motors[j[2]]
		restP[j[2]] = restP[m.Part0.Name] * m.C0 * m.C1:Inverse()
	end
	local zAxis = restP.UpperTorso.ZVector
	for side, angle in { Left = -math.pi / 2, Right = math.pi / 2 } do
		local pivot = (restP[side .. "UpperArm"] * motors[side .. "UpperArm"].C1).Position
		local turn = CFrame.new(pivot) * CFrame.fromAxisAngle(zAxis, angle) * CFrame.new(-pivot)
		for _, n in { "UpperArm", "LowerArm", "Hand" } do restP[side .. n] = turn * restP[side .. n] end
	end
	local toHrp = weld.C0 * weld.C1:Inverse()
	local offset = {}   -- part -> its turn relative to its bone's (rotation only)
	local function restOf(b)   -- the bone's rest pose (its CFrame up the chain, no Transforms; WorldCFrame has them)
		local chain, x = {}, b
		while x:IsA("Bone") do table.insert(chain, 1, x); x = x.Parent end
		local cf = toHrp
		for _, bb in chain do cf = cf * bb.CFrame end
		return cf
	end
	for part, m in MAP do
		offset[part] = (restOf(bones[m[1]]).Rotation):Inverse() * restP[part].Rotation
	end
	-- a local Animator: every client animates every body itself (nothing to replicate, nothing to fight over)
	local ac = body:FindFirstChildOfClass("AnimationController") or Instance.new("AnimationController", body)
	for _, a in ac:GetChildren() do if a:IsA("Animator") then a:Destroy() end end
	local animator = Instance.new("Animator")
	animator.Parent = ac
	local tracks = {}
	for name, id in ANIM do
		local a = Instance.new("Animation")
		a.AnimationId = "rbxassetid://" .. id
		tracks[name] = animator:LoadAnimation(a)
	end
	local st = {
		char = char, hrp = hrp, hum = hum, body = body, root = root, bones = bones, order = order, motors = motors,
		parts = parts, offset = offset, tracks = tracks, weights = {}, phase = 0, air = false, airT = 0, jumped = false,
		landT = -1, mocap = true,
	}
	-- the eyes and brows are rigid meshes motored to the RootPart: each frame they follow the head bone from their rest
	-- place on it (otherwise they stay where the head is in the rest pose while the animated head moves away)
	local head = bones["DEF-head"]
	if head then
		local headRest = toHrp:Inverse() * restOf(head)   -- in the RootPart's space
		st.face = {}
		for _, p in body:GetChildren() do
			local m = (p.Name == "Eye" or p.Name == "Brow") and p:FindFirstChildOfClass("Motor6D")
			if m and m.Part0 == root then
				table.insert(st.face, { motor = m, onHead = headRest:Inverse() * m.C0 })
			end
		end
	end
	for name, t in tracks do
		st.weights[name] = 0
		t.Looped = (name == "idle" or name == "walk" or name == "jog" or name == "sprint" or name == "jump"
			or name == "pistol_idle" or name == "pistol_aim" or name == "rifle_hold")
		t:Play(0, 0.0001, 1)
	end
	for _, n in { "walk", "jog", "sprint" } do tracks[n]:AdjustSpeed(0) end   -- these run on the shared cycle
	bodies[char] = st
	char.Destroying:Connect(function() bodies[char] = nil end)
	char.AncestryChanged:Connect(function(_, parent) if not parent then bodies[char] = nil end end)
end

local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude

-- the clips: pick and blend them for this frame
local function animate(st, dt)
	local char, hrp, hum, tr, w = st.char, st.hrp, st.hum, st.tracks, st.weights
	local isLocal = char == lp.Character
	local v = hrp.AssemblyLinearVelocity
	local speed = Vector3.new(v.X, 0, v.Z).Magnitude
	params.FilterDescendantsInstances = { char }
	local down = hum.HipHeight + hrp.Size.Y / 2 + 0.6
	local ground = workspace:Raycast(hrp.Position, Vector3.new(0, -down, 0), params) ~= nil
	local air = not ground and (st.air or math.abs(v.Y) > 2)
	local target = {}
	for name in tr do target[name] = 0 end
	if air then
		if not st.air then   -- just left the ground: a jump starts at its push-off, a fall goes straight to the loop
			st.jumped = v.Y > 4
			st.airT = 0
			if st.jumped then tr.jump_start.TimePosition = PUSHOFF; tr.jump_start:Play(FADE, 1, 1); tr.jump_start.TimePosition = PUSHOFF end
		end
		st.airT += dt
		local intoLoop = (not st.jumped) or st.airT > tr.jump_start.Length - PUSHOFF - FADE
		target[intoLoop and "jump" or "jump_start"] = 1
	else
		if st.air then   -- touchdown: the first part of the landing, then back to the strides
			st.landT = 0
			tr.land:Play(0.05, 1, 1); tr.land.TimePosition = 0
		end
		local landing = st.landT >= 0 and st.landT < tr.land.Length * LAND_PART
		if st.landT >= 0 then st.landT += dt end
		-- the strides by speed, on one cycle
		local lo, hi, t = 1, 1, 0
		for i = 1, #GAIT - 1 do
			if speed >= GAIT[i][2] then lo, hi = i, i + 1 end
		end
		if hi <= #GAIT then
			t = math.clamp((speed - GAIT[lo][2]) / (GAIT[hi][2] - GAIT[lo][2]), 0, 1)
		else
			hi, t = lo, 0
		end
		local blend = {}
		blend[GAIT[lo][1]] = (blend[GAIT[lo][1]] or 0) + (1 - t)
		blend[GAIT[hi][1]] = (blend[GAIT[hi][1]] or 0) + t
		local rate, made = 0, 0
		for name, wt in blend do
			if name ~= "idle" and tr[name].Length > 0 then rate += wt / tr[name].Length; made += wt * MADE[name] end
		end
		if made > 0 then st.phase = (st.phase + dt * rate * speed / made) % 1 end
		for _, n in { "walk", "jog", "sprint" } do tr[n].TimePosition = st.phase * tr[n].Length end
		for name, wt in blend do target[name] = landing and wt * (1 - LAND_WEIGHT) or wt end
		target.land = landing and LAND_WEIGHT or 0
	end
	st.air = air
	-- the gun: the stance over the upper body (only on foot)
	local gun = (isLocal and char:GetAttribute(Attr.GunState)) or char:GetAttribute(Attr.NetGunState) or 0
	local wid = char:GetAttribute(Attr.Weapon)
	local model = wid and char:FindFirstChild(wid)
	st.long = model ~= nil and model:GetAttribute("Slot") == "LongGun" and gun >= 1
	st.gunModel = model
	target.pistol_idle = (gun == 1 and not st.long) and 1 or 0
	target.pistol_aim = (gun >= 2 and not st.long) and 1 or 0
	target.rifle_hold = st.long and 1 or 0
	for name, t in tr do
		local goal = target[name]
		local cur = approach(w[name], goal, 1 / FADE, dt)
		if (name == "walk" or name == "jog" or name == "sprint" or name == "idle") and not air and w.land == 0 then
			cur = goal   -- the strides blend by speed directly (their phases already match)
		end
		w[name] = cur
		t:AdjustWeight(math.max(cur, 0.0001), 0)
	end
	return gun, isLocal
end

local function aimOf(st, isLocal)
	local dir = isLocal and workspace.CurrentCamera.CFrame.LookVector
		or (st.char:GetAttribute(Attr.NetAimDir) :: Vector3?) or st.hrp.CFrame.LookVector
	return dir.Unit
end

-- aiming: bend toward the aim's pitch, the chest 40%, the arms the rest (after the clips have posed the bones).
-- A rifle's chest bends the same; its arms are placed by shoulderRifle instead.
local function aimBend(st, isLocal, chestOnly)
	local pitch = math.asin(math.clamp(aimOf(st, isLocal).Y, -1, 1))
	local right = st.hrp.CFrame.RightVector
	local function bend(name, angle)
		local b = st.bones[name]
		local axis = b.TransformedWorldCFrame:VectorToObjectSpace(right)
		b.Transform = b.Transform * CFrame.fromAxisAngle(axis, angle)
	end
	bend("DEF-spine.003", pitch * AIM_CHEST)
	if chestOnly then return end
	bend("DEF-upper_arm.L", pitch * (1 - AIM_CHEST))
	bend("DEF-upper_arm.R", pitch * (1 - AIM_CHEST))
end

-- bone helpers: turn a bone (and so everything below it) by a world rotation about its own head
local function turnBone(b: Bone, q: CFrame)
	local W = b.TransformedWorldCFrame
	local PC = W * b.Transform:Inverse()
	b.Transform = PC:Inverse() * (CFrame.new(W.Position) * q * W.Rotation)
end
local function fromTo(a: Vector3, b: Vector3): CFrame
	local axis, c = a:Cross(b), a:Dot(b)
	local s = axis.Magnitude
	if s < 1e-6 then
		if c > 0 then return CFrame.identity end
		local p = math.abs(a.X) < 0.9 and Vector3.xAxis or Vector3.yAxis
		return CFrame.fromAxisAngle(a:Cross(p).Unit, math.pi)
	end
	return CFrame.fromAxisAngle(axis / s, math.atan2(s, c))
end
-- two-bone IK on an arm: the wrist (the hand bone's head) onto target, the elbow toward pole
local function reach(st, side, target: Vector3, pole: Vector3)
	local up, fore, hand = st.bones["DEF-upper_arm." .. side], st.bones["DEF-forearm." .. side], st.bones["DEF-hand." .. side]
	local a, b, c = up.TransformedWorldCFrame.Position, fore.TransformedWorldCFrame.Position, hand.TransformedWorldCFrame.Position
	local l1, l2 = (b - a).Magnitude, (c - b).Magnitude
	local to = target - a
	local d = math.clamp(to.Magnitude, math.abs(l1 - l2) + 1e-3, l1 + l2 - 1e-3)
	local u = to.Unit
	local pv = pole - u * pole:Dot(u)
	pv = if pv.Magnitude > 1e-4 then pv.Unit else -Vector3.yAxis
	local cosA = math.clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1)
	local b2 = a + u * (l1 * cosA) + pv * (l1 * math.sqrt(1 - cosA * cosA))
	turnBone(up, fromTo((b - a).Unit, (b2 - a).Unit))
	local bNow, cNow = fore.TransformedWorldCFrame.Position, hand.TransformedWorldCFrame.Position
	turnBone(fore, fromTo((cNow - bNow).Unit, (a + u * d - bNow).Unit))
end

-- the R15 rig onto the bones (mocap leads)
local function r15FromBones(st)
	local desired = { HumanoidRootPart = st.hrp.CFrame }
	for _, j in JOINTS do
		local part = j[2]
		local m = st.motors[part]
		local rb, jb = st.bones[MAP[part][1]], st.bones[MAP[part][2]]
		local rot = rb.TransformedWorldCFrame.Rotation * st.offset[part]
		local joint = jb.TransformedWorldCFrame.Position
		local cf = CFrame.new(joint - rot:VectorToWorldSpace(m.C1.Position)) * rot
		desired[part] = cf
		m.Transform = m.C0:Inverse() * desired[m.Part0.Name]:Inverse() * cf * m.C1
	end
	st.desired = desired
end

-- a rifle drawn: its pistol grip in the right fist and the line from the grip to the handguard through the left fist
-- (the gun hangs off the R15 right hand, which r15FromBones has just put on the mocap hand)
local function fistOf(st, side)
	local sum, n = Vector3.zero, 0
	for _, f in FIST do
		local b = st.bones[f .. side]
		if b then sum += b.TransformedWorldCFrame.Position; n += 1 end
	end
	return n > 0 and sum / n or nil
end
local function basis(d: Vector3, fallback: Vector3): CFrame   -- -Z along d, up as near world up as d allows
	local up = Vector3.yAxis - d * d.Y
	up = if up.Magnitude > 1e-3 then up.Unit else fallback
	return CFrame.fromMatrix(Vector3.zero, d:Cross(up), up, -d)
end
-- the gun's grip-to-handguard line, laid along the line between the fists: tilted 20 degrees in the right hand from the
-- old one so the pistol grip runs along the fist. The left hand keeps its turn from the old line.
local RIFLE_LINE = Vector3.new(0.0518, 0.6839, -0.7277).Unit
local RIFLE_LINE_L = Vector3.new(0, 0.14, -0.97).Unit
-- where the rifle is when its grip is in the right fist and its grip-to-handguard line runs through the left
local function rifleInFists(st, rF: Vector3, lF: Vector3, line: Vector3?): CFrame
	return CFrame.new(rF) * basis((lF - rF).Unit, st.hrp.CFrame.LookVector) * basis(line or RIFLE_LINE, Vector3.zAxis):Inverse()
		* CFrame.new(-RIFLE_GRIP)
end
local function placeRifle(st)
	local gun = st.long and st.gunModel
	local frame = gun and gun.Parent == st.char and gun:FindFirstChild("Frame")
	local w = frame and frame:FindFirstChild("GunWeld") :: Weld?
	local hand = st.parts.RightHand
	if not (w and w.Part0 == hand and st.desired and st.desired.RightHand and st.rifleRel) then return end
	-- rigid in the right hand, where shoulderRifle laid it (the left hand steadies it, it doesn't steer it)
	local hw = st.bones["DEF-hand.R"].TransformedWorldCFrame
	w.C0 = st.desired.RightHand:Inverse() * hw * st.rifleRel * w.C1
end

-- a rifle aimed (Relic Engine's ShoulderRifle): the stock in the right shoulder's pocket, the bore along the aim.
-- The mocap is a low carry, so each fist keeps its place on the gun (moved with it) and the arms reach there by
-- two-bone IK, the right elbow down and out behind the grip, the left under the handguard.
local SHOULDER_FRONT = 0.38
local RIFLE_BUTT = Vector3.new(0, -0.03, 1.33) * 0.855   -- the buttplate's middle, in the gun's Frame space
local function shoulderRifle(st, aim: Vector3)
	-- bladed: the chest turns right (shared by the upper spine), the neck turns back so the head still faces ahead
	local yaw = CFrame.fromAxisAngle(Vector3.yAxis, -BLADE / 2)
	turnBone(st.bones["DEF-spine.002"], yaw)
	turnBone(st.bones["DEF-spine.003"], yaw)
	turnBone(st.bones["DEF-neck"], CFrame.fromAxisAngle(Vector3.yAxis, BLADE))
	local rF, lF = fistOf(st, "R"), fistOf(st, "L")
	if not (rF and lF) or (lF - rF).Magnitude < 0.05 then return end
	local carry = rifleInFists(st, rF, lF)
	st.rifleRel = st.bones["DEF-hand.R"].TransformedWorldCFrame:Inverse() * carry
	local shR = st.bones["DEF-upper_arm.R"].TransformedWorldCFrame.Position
	local chest = st.bones["DEF-spine.003"].TransformedWorldCFrame.Position
	local inward = chest - shR
	inward = Vector3.new(inward.X, 0, inward.Z)
	inward = if inward.Magnitude > 1e-3 then inward.Unit else Vector3.zero
	-- on the shoulder's front, not in its joint (the body's surface there is 0.38 studs ahead of it, measured in Blender)
	local shL = st.bones["DEF-upper_arm.L"].TransformedWorldCFrame.Position
	local fwd = Vector3.yAxis:Cross(Vector3.new(shR.X - shL.X, 0, shR.Z - shL.Z))
	fwd = if fwd.Magnitude > 1e-3 then fwd.Unit else st.hrp.CFrame.LookVector
	local pocket = shR + inward * 0.12 - Vector3.yAxis * 0.1 + fwd * SHOULDER_FRONT
	-- each shot: the stock driven back into the shoulder and the muzzle climbing, springing back (60 ms)
	local shotAt = st.char:GetAttribute(Attr.ShotAt)
	local since = if type(shotAt) == "number" then os.clock() - shotAt else 99
	local kick = if since >= 0 and since < 0.5 then math.exp(-since / RIFLE_KICK_T) else 0
	if kick > 0.01 then
		local side = aim:Cross(Vector3.yAxis)
		if side.Magnitude > 1e-3 then aim = CFrame.fromAxisAngle(side.Unit, RIFLE_CLIMB * kick):VectorToWorldSpace(aim) end
		pocket -= aim * RIFLE_PUSH * kick
	end
	local R = basis(aim, st.hrp.CFrame.LookVector)
	local aimed = CFrame.new(pocket) * R * CFrame.new(-RIFLE_BUTT)
	local move = aimed.Rotation * carry.Rotation:Inverse()
	local moveL = aimed.Rotation * rifleInFists(st, rF, lF, RIFLE_LINE_L).Rotation:Inverse()
	local right = aim:Cross(Vector3.yAxis)
	right = if right.Magnitude > 1e-3 then right.Unit else st.hrp.CFrame.RightVector
	for _, s in { { "R", rF, right - aim * 0.6 - Vector3.yAxis * 0.35 }, { "L", lF, -Vector3.yAxis - right * 0.4 } } do
		local side, fist, pole = s[1], s[2], s[3]
		local hand = st.bones["DEF-hand." .. side]
		local hw = hand.TransformedWorldCFrame
		-- the right fist keeps its spot on the gun; the left goes onto the handguard
		local hold = if side == "R" then aimed * carry:PointToObjectSpace(fist) else aimed * RIFLE_FORE
		local mv = if side == "R" then move else moveL
		local wrist = hold - mv:VectorToWorldSpace(fist - hw.Position)
		reach(st, side, wrist, pole)
		local now = hand.TransformedWorldCFrame
		turnBone(hand, (mv * hw.Rotation) * now.Rotation:Inverse())   -- the hand turned with the gun
	end
end

-- the bones onto the R15 rig (the existing systems lead: climbing, cover, actions, death)
local function bonesFromR15(st)
	for name, t in st.tracks do st.weights[name] = 0; t:AdjustWeight(0.0001, 0) end
	for _, b in st.order do
		local parentCf = b.Parent:IsA("Bone") and (b.Parent :: Bone).TransformedWorldCFrame or (b.Parent :: BasePart).CFrame
		local rest = parentCf * b.CFrame
		local part = ROT_BONE[b.Name]
		if part then
			local p = st.parts[part]
			local rot = p.CFrame.Rotation * st.offset[part]:Inverse()
			local pos = rest.Position
			if b.Name == "DEF-hips" then pos = (p.CFrame * st.motors.LowerTorso.C1).Position end
			b.Transform = rest:Inverse() * (CFrame.new(pos) * rot)
		else
			b.Transform = CFrame.identity
		end
	end
end

local function special(st)   -- states with no mocap yet: the existing systems animate the R15 rig and lead
	local char = st.char
	return char:GetAttribute(Attr.Climbing) == true or char:GetAttribute(Attr.InCover) == true
		or char:GetAttribute(Attr.Sliding) == true or char:GetAttribute("KitActionCurrent") ~= nil
		or st.hum.Health <= 0 or st.hum.PlatformStand or st.hum.Sit
end

-- mocap leads: before physics. The clips have just posed the bones; the R15 joints go onto them after every other
-- script's PreSimulation writes (deferred), so the guns and holster welded to the R15 parts move with the body.
local function followAll()
	for _, st in bodies do
		if st.mocap and st.hrp.Parent then r15FromBones(st) end
	end
end
RunService.PreSimulation:Connect(function(dt)
	for char, st in bodies do
		if not (char.Parent and st.hrp.Parent and st.body.Parent) then bodies[char] = nil; continue end
		st.mocap = not special(st)
		if st.mocap then
			local gun, isLocal = animate(st, dt)
			if gun >= 2 and st.long then
				aimBend(st, isLocal, true)
				shoulderRifle(st, aimOf(st, isLocal))
			elseif gun >= 2 then
				aimBend(st, isLocal)
			elseif st.long then
				-- drawn, not aimed: the low ready, shouldered with the muzzle down at the ground ahead (the mocap carry
				-- holds it against the chest where the left hand can't reach the handguard)
				local f = st.hrp.CFrame.LookVector
				f = Vector3.new(f.X, 0, f.Z).Unit
				shoulderRifle(st, (f * math.cos(LOW_READY) - Vector3.yAxis * math.sin(LOW_READY)).Unit)
			end
		end
	end
	task.defer(followAll)
end)

-- the R15 rig leads: after everything has posed it (cover and actions pose it as late as the render step)
RunService:BindToRenderStep("MocapBody", Enum.RenderPriority.Character.Value + 300, function()
	for char, st in bodies do
		if char.Parent and not st.mocap then bonesFromR15(st) end
		-- after PistolClient's render step (which puts every gun back on its hand grip), before physics moves it
		if char.Parent and st.mocap then placeRifle(st) end
		if char.Parent and st.face then
			local headNow = st.root.CFrame:Inverse() * st.bones["DEF-head"].TransformedWorldCFrame
			for _, f in st.face do f.motor.C0 = headNow * f.onHead end
		end
	end
end)

local function watch(plr: Player)
	plr.CharacterAdded:Connect(function(c) task.spawn(bind, c) end)
	if plr.Character then task.spawn(bind, plr.Character) end
end
Players.PlayerAdded:Connect(watch)
for _, plr in Players:GetPlayers() do watch(plr) end
