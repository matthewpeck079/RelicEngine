-- GUN POSE: Locomotion's pistol layer, for every character on this client.
--   GunPose.update(char, st, cf, now, dt, isLocal) -> ctx   how far the gun is out / aimed / reloading, the aim direction
--   GunPose.spine(st, outs, ctx, rootYaw)                    chest and head turn toward the aim; low-ready lean
--   GunPose.arms(char, st, outs, done, hrp, cf, ctx, now, dt, gw) -> armW   two-handed arm IK onto the gun
-- Uses the shared rig maths (Shared.Rig) and helpers (Shared.MathUtil); gun numbers come from Weapons.Config.
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local RS = game:GetService("ReplicatedStorage")
local MathUtil = require(RS:WaitForChild("Shared"):WaitForChild("MathUtil"))
local lerp, approach, wrap = MathUtil.lerp, MathUtil.approach, MathUtil.wrap
local rad, deg, sin, abs, clamp, exp = math.rad, math.deg, math.sin, math.abs, math.clamp, math.exp
local TAU = math.pi * 2
local function ang(x, y, z)
	return CFrame.Angles(rad(x), rad(y), rad(z))
end

-- With the CZ 75 out the arms are solved with two-bone IK onto the gun, for every character on this client:
--   low ready: like a cop - both hands on the gun, arms angled down in front, muzzle at the ground a couple of metres
--              ahead, chest leaning in a touch
--   aiming:    both arms out, the gun at chin height in front of the right side of the face, support hand wrapped
--              round the grip; the chest and head turn and pitch toward the aim, and each shot kicks the gun up
--   reloading: the gun comes in to the chest and cants inward; the old mag drops free, the left hand fetches a fresh
--              one from the left hip, brings it up under the mag well lined up with it, pushes it in and slaps it
--              home, and on an empty gun grabs the slide over the top and racks it. The beats line up with the mag
--              drop / mag in / slide release effects.
-- Elbows never go through the body: each arm's elbow is swung round the shoulder-wrist line to the nearest spot
-- where the upper arm, elbow and forearm all stay clear of the chest and hips.
local GUN = {
	AimReach = 0.9, -- aiming: how far the gun arm reaches out (share of its straight length) - arms out, elbows soft
	HipReach = 0.8, HipDrop = 0.34, -- hip fire (shooting without aiming): gun lower, at chest height, arms less out
	Drop = -0.04, Side = 0.22, -- the aim line through the right wrist: below / right of the shoulder line's centre
	-- (the gun sits in front of the right eye, so it shows past the head from the over-the-shoulder camera)
	KickPitch = 9, KickBack = 0.12, -- recoil per shot: muzzle flip (deg) and push back (studs)
	ArmFollow = 60, -- arms track the gun this tightly
}
local GunConfig
task.spawn(function()
	local w = RS:WaitForChild("Weapons", 30)
	local c = w and w:WaitForChild("Config", 30)
	if c then
		GunConfig = require(c)
	end
end)

-- joint maths and arm IK: the one shared copy (ReplicatedStorage.Shared.Rig), also used by the climbing hands
local Registry = require(RS:WaitForChild("Weapons"):WaitForChild("Registry"))
local Rig = require(RS:WaitForChild("Shared"):WaitForChild("Rig"))
local jointFrame, through, rotOnly = Rig.jointFrame, Rig.through, Rig.rotOnly
local armLength, solveArm, easeSwivel = Rig.armLength, Rig.solveArm, Rig.easeSwivel
-- gun rotation (Frame space: X right, Y up, Z back) from a forward and an up hint
local function gunRot(fwd, upHint)
	local r = fwd:Cross(upHint)
	if r.Magnitude < 1e-3 then
		r = fwd:Cross(Vector3.zAxis)
	end
	r = r.Unit
	return CFrame.fromMatrix(Vector3.zero, r, r:Cross(fwd), -fwd)
end
local function gunData(char, st)
	local _, gun = Registry.equipped(char)
	local frame = gun and gun:FindFirstChild("Frame")
	if not frame then
		return nil
	end
	local gd = st.gun
	if not gd or gd.frame ~= frame then
		local g, m, s, p = frame:FindFirstChild("Grip"), frame:FindFirstChild("MagBase"), frame:FindFirstChild("SlideRear"), frame:FindFirstChild("SupportGrip")
		if not (g and m and s and p) then
			return nil
		end
		gd = {
			frame = frame, gun = gun, grip = g.CFrame, gripPos = g.Position, magPos = m.Position, slidePos = s.Position,
			supportPos = p.Position, weld = frame:FindFirstChild("GunWeld"), travel = gun:GetAttribute(Attr.SlideTravel) or 0.22,
		}
		st.gun = gd
	end
	if not (gd.weld and gd.weld.Parent) then
		gd.weld = frame:FindFirstChild("GunWeld")
	end
	return gd
end
local function smooth(x)
	x = clamp(x, 0, 1)
	return x * x * (3 - 2 * x)
end
-- the left hand's path through a reload (u = 0..1 of the reload). Beats match PistolClient's effects: old mag drops
-- at 0.16, a fresh one appears in the hand at 0.36, it's seated at 0.62, an empty gun's slide is released at 0.84.
local RELOAD_KEYS = {
	{ 0, "grip" }, { 0.1, "grip" }, { 0.3, "pouch" }, { 0.38, "pouch" }, { 0.55, "magLow" }, { 0.62, "mag" },
	{ 0.665, "magSlap" }, { 0.7, "mag" }, { 0.86, "grip" }, { 1, "grip" },
}
local RELOAD_KEYS_EMPTY = {
	{ 0, "grip" }, { 0.1, "grip" }, { 0.3, "pouch" }, { 0.38, "pouch" }, { 0.55, "magLow" }, { 0.62, "mag" },
	{ 0.665, "magSlap" }, { 0.69, "mag" }, { 0.76, "slide" }, { 0.8, "slide" }, { 0.84, "slidePull" },
	{ 0.89, "slideOff" }, { 1, "grip" },
}
-- the gun's cant through the reload (degrees): rolled so the mag well faces the left hand coming up from the hip
local RELOAD_CANT = { { 0, 0 }, { 0.1, 45 }, { 0.68, 45 }, { 0.88, 0 }, { 1, 0 } }
local RELOAD_CANT_EMPTY = { { 0, 0 }, { 0.1, 45 }, { 0.66, 45 }, { 0.74, 15 }, { 0.9, 15 }, { 1, 0 } }
local function keyed(keys, poses, u)
	for i = 1, #keys - 1 do
		local a, b = keys[i], keys[i + 1]
		if u <= b[1] or i == #keys - 1 then
			local s = smooth((u - a[1]) / math.max(b[1] - a[1], 1e-3))
			local pa, pb = poses[a[2] ], poses[b[2] ]
			if type(pa) == "number" then
				return pa + (pb - pa) * s
			end
			return pa:Lerp(pb, s)
		end
	end
	return poses[keys[#keys][2] ]
end
local NUM = setmetatable({}, { __index = function(_, k) return k end })


local GunPose = { GUN = GUN }

function GunPose.update(char, st, cf, now, dt, isLocal)
	local gState = (if isLocal then char:GetAttribute(Attr.GunState) else char:GetAttribute(Attr.NetGunState)) or 0
	local gd = if GunConfig then gunData(char, st) else nil
	local inHand = gd ~= nil and gState > 0 and gd.weld ~= nil and gd.weld.Part0 ~= nil and string.find(gd.weld.Part0.Name, "Hand", 1, true) ~= nil
	st.gunW = approach(st.gunW or 0, if inHand then 1 else 0, if inHand then 14 else 18, dt)
	st.aimW = approach(st.aimW or 0, if inHand and gState == 2 then 1 else 0, 16, dt)
	st.hipW = approach(st.hipW or 0, if isLocal and char:GetAttribute(Attr.HipFire) == true then 1 else 0, 14, dt)
	-- blind fire from cover: gun over the top, head ducked behind it
	local blindWant = if char:GetAttribute(Attr.InCover) == true and char:GetAttribute(Attr.HipFire) == true then 1 else 0
	st.blindW = approach(st.blindW or 0, blindWant, 9, dt)
	local reloadAt = char:GetAttribute(Attr.ReloadAt)
	local reloadDur = char:GetAttribute(Attr.ReloadDur) or 1.5
	local ru = if reloadAt then (now - reloadAt) / reloadDur else 2
	st.relW = approach(st.relW or 0, if inHand and ru >= 0 and ru < 1 then 1 else 0, if ru < 1 then 14 else 8, dt)
	local gunW = if gd then st.gunW else 0
	local ad = char:GetAttribute(if isLocal then Attr.AimDir else Attr.NetAimDir)
	if typeof(ad) == "Vector3" and ad.Magnitude > 0.5 then
		st.aimDir = if st.aimDir and not isLocal then st.aimDir:Lerp(ad.Unit, 1 - exp(-14 * dt)) else ad.Unit
	end
	local aimDir = if st.aimDir and st.aimDir.Magnitude > 0.5 then st.aimDir.Unit else cf.LookVector

	return { gd = gd, gunW = gunW, ru = ru, aimDir = aimDir }
end

function GunPose.spine(st, outs, ctx, rootYaw)
	local gunW, aimDir = ctx.gunW, ctx.aimDir
	-- aiming turns the chest and head toward the shot (pitch, and any yaw the body hasn't caught up with yet)
	local aimW = st.aimW * gunW * (1 - st.relW)
	if aimW > 0.001 then
		local pitch = math.asin(clamp(aimDir.Y, -1, 1))
		local yawD = clamp(wrap(math.atan2(-aimDir.X, -aimDir.Z) - rootYaw), -1.1, 1.1)
		if outs.Waist then
			outs.Waist = CFrame.Angles(pitch * 0.5 * aimW, yawD * 0.6 * aimW, 0) * outs.Waist
		end
		if outs.Neck then
			outs.Neck = CFrame.Angles(pitch * 0.25 * aimW, yawD * 0.3 * aimW, 0) * outs.Neck
		end
	end
	local lowW = gunW * (1 - st.aimW) * (1 - st.relW)
	if lowW > 0.001 then
		if outs.Waist then
			outs.Waist = ang(-5 * lowW, 0, 0) * outs.Waist
		end
		if outs.Neck then
			outs.Neck = ang(4 * lowW, 0, 0) * outs.Neck
		end
	end
	-- blind fire: shoulders hunched, head down behind the cover while the gun goes over it
	local blindW = (st.blindW or 0) * gunW
	if blindW > 0.001 then
		if outs.Waist then
			outs.Waist = ang(-16 * blindW, 0, 0) * outs.Waist
		end
		if outs.Neck then
			outs.Neck = ang(-22 * blindW, 0, 0) * outs.Neck
		end
	end
end

function GunPose.arms(char, st, outs, done, hrp, cf, ctx, now, dt, gw)
	local gd, gunW, ru, aimDir = ctx.gd, ctx.gunW, ctx.ru, ctx.aimDir
	local armW = nil
	local J = st.joints
	if gunW > 0.001 and done.Root and done.Waist and J.RightShoulder and J.RightElbow and J.RightWrist and J.LeftShoulder and J.LeftElbow and J.LeftWrist then
		local rHand, lHand = char:FindFirstChild("RightHand"), char:FindFirstChild("LeftHand")
		local utP, ltP = char:FindFirstChild("UpperTorso"), char:FindFirstChild("LowerTorso")
		if rHand and lHand and utP and ltP and outs.RightShoulder and outs.LeftShoulder then
			local ltCF = through(hrp.CFrame, J.Root, done.Root)
			local utCF = through(ltCF, J.Waist, done.Waist)
			local shR, shL = utCF * (jointFrame(J.RightShoulder)), utCF * (jointFrame(J.LeftShoulder))
			local armLen = armLength(J.RightShoulder, J.RightElbow, J.RightWrist)
			local up = Vector3.yAxis
			local bodyF = Vector3.new(cf.LookVector.X, 0, cf.LookVector.Z).Unit
			local bodyR = Vector3.new(cf.RightVector.X, 0, cf.RightVector.Z).Unit
			local mid = (shR.Position + shL.Position) * 0.5
			local eye = mid + up * 0.9
			local grip = CFrame.new(-gd.gripPos)
			-- the chest and hips, which the arms must stay out of (padded by the arm's own thickness)
			local margin = 0.03
			local boxes = { { utCF, utP.Size * 0.5 }, { ltCF, ltP.Size * 0.5 } }
			local handInv = GunConfig.HandGrip:Inverse()
			local halfL = clamp(lHand.Size.X * 0.5, 0.08, 0.4)
			-- elbows: out and down when aiming / reloading; forward and down at the low ready, so the forearms hang in
			-- front of the body with the hands low
			local aimPoleR, aimPoleL = -up * 0.8 + bodyR * 0.7 - bodyF * 0.2, -up * 0.8 - bodyR * 0.7 - bodyF * 0.2
			local lowPoleR, lowPoleL = bodyF * 0.7 - up * 0.55 + bodyR * 0.45, bodyF * 0.7 - up * 0.55 - bodyR * 0.45
			local poleW = math.max(st.aimW, st.relW)
			local poleR, poleL = lowPoleR:Lerp(aimPoleR, poleW), lowPoleL:Lerp(aimPoleL, poleW)
			local function supportOf(F)
				local fingers = (F.LookVector * 0.55 - F.UpVector * 0.83).Unit
				return CFrame.fromMatrix(F * gd.supportPos - F.RightVector * halfL * 0.8, F.RightVector, -fingers)
			end
			-- where the gun sits: the right WRIST goes on a sphere the arm reaches at `reachK` of its length, `th` below
			-- level, `cx` right of the chest's centre, and the gun (turned `rot`) hangs from that hand
			local _, c1wR = jointFrame(J.RightWrist)
			local function gunAtWrist(th, reachK, cx, rot)
				local wc = mid + bodyR * cx
				local lat = (shR.Position - wc).Magnitude
				local R = reachK * armLen
				local rem = math.sqrt(math.max(R * R - lat * lat, 0.01))
				local Wt = wc + (bodyF * math.cos(th) - up * math.sin(th)) * rem
				local wristRel = (rot * grip * gd.grip * handInv * c1wR).Position
				return CFrame.new(Wt - wristRel) * rot * grip
			end
			-- low ready, cop style: both hands on the gun, arms angled down in front, muzzle at the ground ahead.
			-- The lowest hold where neither elbow goes into the body (long arms hold it low, short arms a bit higher).
			local function lowRotAt(th)
				local pitch = rad(32) + th * 0.45 -- the lower the hands, the more the muzzle points at the ground
				return gunRot((bodyF * math.cos(pitch) - up * math.sin(pitch)).Unit, up)
			end
			if not st.lowTh or now - (st.lowEvalAt or 0) > 0.3 then
				st.lowEvalAt = now
				local pick, pickK = rad(12), 0.95
				local found = false
				for _, deg in { 62, 55, 48, 41, 34, 27, 20 } do
					for _, kk in { 0.95, 0.9 } do
						local th = rad(deg)
						local Ft = gunAtWrist(th, kk, 0.2, lowRotAt(th))
						local _, _, _, p1 = solveArm(shR, J.RightShoulder, J.RightElbow, J.RightWrist, Ft * gd.grip * handInv, lowPoleR, boxes, margin)
						local _, _, _, p2 = solveArm(shL, J.LeftShoulder, J.LeftElbow, J.LeftWrist, supportOf(Ft), lowPoleL, boxes, margin)
						if p1 + p2 <= 0.06 then
							pick, pickK, found = th, kk, true
							break
						end
					end
					if found then
						break
					end
				end
				st.lowThTarget, st.lowK = pick, pickK
				char:SetAttribute("DebugLowHold", math.floor(deg(pick) + 0.5))
			end
			st.lowTh = approach(st.lowTh or st.lowThTarget, st.lowThTarget, 5, dt)
			local bob = 0.025 * sin(TAU * 2 * st.phase) * gw
			local Fl = CFrame.new(up * bob) * gunAtWrist(st.lowTh, st.lowK or 0.95, 0.2, lowRotAt(st.lowTh))
			-- aiming, with the recoil kick of the last shot
			local aUp = up - aimDir * aimDir:Dot(up)
			aUp = if aUp.Magnitude > 1e-3 then aUp.Unit else bodyF
			local aRight = aimDir:Cross(aUp).Unit
			local kick = 0
			local shotAt = char:GetAttribute(Attr.ShotAt)
			if shotAt then
				local t = now - shotAt
				if t >= 0 and t < 0.4 then
					kick = if t < 0.035 then t / 0.035 else exp(-(t - 0.035) * 13)
				end
			end
			-- the right wrist goes out along the aim line until the arm is GUN.AimReach of the way to straight
			local aimRot = gunRot(aimDir, aUp)
			local hipW = st.hipW or 0
			local blindW = (st.blindW or 0)
			local wc = mid + aRight * GUN.Side + aUp * (GUN.Drop - GUN.HipDrop * armLen * hipW + 0.34 * armLen * blindW)
			local o = wc - shR.Position
			local Rr = lerp(GUN.AimReach, GUN.HipReach, hipW) * armLen
			local od = o:Dot(aimDir)
			local rem = -od + math.sqrt(math.max(od * od - o:Dot(o) + Rr * Rr, 0))
			local Wa = wc + aimDir * math.max(rem, 0.3)
			local Fa = CFrame.new(Wa - (aimRot * grip * gd.grip * handInv * c1wR).Position) * aimRot * grip
			-- recoil: the muzzle flips up about the hand and the gun pushes back
			local gp = Fa * gd.gripPos
			Fa = CFrame.new(gp - aimDir * (GUN.KickBack * kick) + aUp * (0.04 * kick)) * CFrame.fromAxisAngle(aRight, rad(GUN.KickPitch) * kick) * CFrame.new(-gp) * Fa
			-- reloading: in to the chest, canted inward; bumps up when the mag is slapped home, punches forward on the rack
			local u = clamp(ru, 0, 1)
			local empty = char:GetAttribute(Attr.ReloadEmpty) == true
			local cant = keyed(if empty then RELOAD_CANT_EMPTY else RELOAD_CANT, NUM, u)
			local seat = math.max(0, 1 - abs(u - 0.655) / 0.035)
			local rack = if empty then math.max(0, 1 - abs(u - 0.83) / 0.05) else 0
			-- the gun comes in to the "workspace" in front of the chest, muzzle up and across to the left, rolled toward the
			-- left hand (placed in arm lengths, so both hands reach the mag well with the elbows clear of the body)
			local relF = (bodyF * math.cos(rad(30)) + up * math.sin(rad(30)) - bodyR * 0.35).Unit
			local relRot = CFrame.fromAxisAngle(relF, rad(cant)) * gunRot(relF, up)
			local relWrist = mid + bodyR * (0.13 * armLen) - up * (0.08 * armLen) + bodyF * (0.67 * armLen)
			local Fr = CFrame.new(relWrist + bodyF * (0.1 * rack) + up * (0.05 * seat) - (relRot * grip * gd.grip * handInv * c1wR).Position) * relRot * grip
			local F = Fl:Lerp(Fa, st.aimW):Lerp(Fr, st.relW)
			-- right hand onto the grip
			local handR = F * gd.grip * handInv
			local aS, aE, aW, _, swR = solveArm(shR, J.RightShoulder, J.RightElbow, J.RightWrist, handR, poleR, boxes, margin)
			local eased = easeSwivel(st.swivelR, swR, dt)
			st.swivelR = eased
			if math.abs(eased - swR) > 0.5 then
				aS, aE, aW = solveArm(shR, J.RightShoulder, J.RightElbow, J.RightWrist, handR, poleR, boxes, margin, eased)
			end
			outs.RightShoulder = outs.RightShoulder:Lerp(aS, gunW)
			outs.RightElbow = outs.RightElbow:Lerp(aE, gunW)
			outs.RightWrist = outs.RightWrist:Lerp(aW, gunW)
			armW = { RightShoulder = gunW, RightElbow = gunW, RightWrist = gunW }
			-- left hand: wrapped on the grip, or following the reload
			local gF, gU, gR = F.LookVector, F.UpVector, F.RightVector
			local half = clamp(lHand.Size.X * 0.5, 0.08, 0.4)
			local fingers = (gF * 0.55 - gU * 0.83).Unit
			local poses = {}
			poses.grip = supportOf(F)
			local target = poses.grip
			if st.relW > 0.001 then
				if not gd.magHand or gd.magHalf ~= half then
					gd.magHand, gd.magAxis = GunConfig.MagHand(gd.gun, half)
					gd.magHalf = half
				end
				local mh, axis = gd.magHand, gd.magAxis
				if mh then
					poses.mag = F * mh
					poses.magLow = F * CFrame.new(-axis * 0.3) * mh
					poses.magSlap = F * CFrame.new(axis * 0.04) * mh
				else
					local gFh = gF - up * gF:Dot(up)
					gFh = if gFh.Magnitude > 1e-3 then gFh.Unit else bodyF
					poses.mag = CFrame.fromMatrix(F * gd.magPos - up * (half + 0.03), up, -gFh)
					poses.magLow = poses.mag - up * 0.4
					poses.magSlap = poses.mag + up * 0.04
				end
				-- the mag pouch on the left hip: palm up and in, fingers forward, scooping the mag out
				poses.pouch = CFrame.fromMatrix(ltCF * Vector3.new(-(ltP.Size.X * 0.5 + half + 0.08), 0, -0.18), (bodyR * 0.55 + up * 0.83).Unit, -bodyF)
				-- racking: palm down over the back of the slide (locked back on an empty gun), fingers over the far side
				local rear = F * (gd.slidePos + Vector3.new(0, 0, if empty then gd.travel else 0))
				poses.slide = CFrame.fromMatrix(rear + gU * (half * 0.85) - gR * 0.05, -gU, -gR)
				poses.slidePull = poses.slide - gF * 0.12
				poses.slideOff = poses.slide - gF * 0.3 + gU * 0.3 - gR * 0.2
				target = poses.grip:Lerp(keyed(if empty then RELOAD_KEYS_EMPTY else RELOAD_KEYS, poses, u), st.relW)
			end
			local bS, bE, bW, _, swL = solveArm(shL, J.LeftShoulder, J.LeftElbow, J.LeftWrist, target, poleL, boxes, margin)
			local easedL = easeSwivel(st.swivelL, swL, dt)
			st.swivelL = easedL
			if math.abs(easedL - swL) > 0.5 then
				bS, bE, bW = solveArm(shL, J.LeftShoulder, J.LeftElbow, J.LeftWrist, target, poleL, boxes, margin, easedL)
			end
			outs.LeftShoulder = outs.LeftShoulder:Lerp(bS, gunW)
			outs.LeftElbow = outs.LeftElbow:Lerp(bE, gunW)
			outs.LeftWrist = outs.LeftWrist:Lerp(bW, gunW)
			armW.LeftShoulder, armW.LeftElbow, armW.LeftWrist = gunW, gunW, gunW
		end
	end
	return armW
end

return GunPose
