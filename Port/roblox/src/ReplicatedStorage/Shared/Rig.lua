--!strict
-- RIG: the one shared copy of the character joint maths and arm IK. Used by Locomotion (gun poses) and
-- ClimbController (hands gripping ledges), for every R15 character, Motor6D or AnimationConstraint joints.
--
--   Rig.jointFrame(joint)                 -> C0, C1 (the joint's frames on its two parts)
--   Rig.through(cf0, joint, transform?)   -> where Part1 sits given Part0 at cf0 (Transform defaults to the live one)
--   Rig.rotOnly(cf), Rig.boneRot(...)     -> rotation helpers
--   Rig.armLength(shoulder, elbow, wrist) -> shoulder-to-wrist length of the bones, straight
--   Rig.solveArm(...)                     -> arm IK: Transforms for shoulder, elbow, wrist (see below)
--   Rig.easeSwivel(cur, target, dt)       -> glide an elbow's swivel instead of popping
--   Rig.torsoBoxes(char, utCF, ltCF)      -> the chest / hip boxes arms must stay out of
--   Rig.nudgeLimb(baseCF, j1, j2, H, to, hinge?) -> move a point on a limb a little, keeping the limb's shape (see below)
--   Rig.levelFoot(shinCF, ankle, foot, floorAt, tol, maxAngle) -> pivot a foot at the ankle out of the floor (see below)
local Rig = {}

local clamp, abs, rad = math.clamp, math.abs, math.rad

function Rig.jointFrame(j: any): (CFrame, CFrame)
	if j:IsA("Motor6D") then
		return j.C0, j.C1
	end
	return j.Attachment0.CFrame, j.Attachment1.CFrame
end
local jointFrame = Rig.jointFrame

-- a foot whose toe (or heel) would be in the floor pivots at the ankle to bring it up onto it - the way a foot rolls
-- onto its toes or settles onto its heel - never so far that the other end goes in instead. Only the ankle turns, and
-- only as much as the end is in, so it never jerks the leg. shinCF: the lower leg's CFrame; floorAt(p): the floor's
-- height under world point p (math.huge-free: return -math.huge where there's no floor); tol: how far in is fine.
function Rig.levelFoot(shinCF: CFrame, ankle: any, foot: BasePart, floorAt: (Vector3) -> number, tol: number, maxAngle: number)
	local c0, c1 = jointFrame(ankle)
	local hs = foot.Size * 0.5
	for _ = 1, 2 do
		local footCF = shinCF * c0 * ankle.Transform * c1:Inverse()
		local pivot = (footCF * c1).Position
		local fwd = footCF.LookVector
		local toe, heel, toeL, heelL = -math.huge, -math.huge, 0.2, 0.2
		for sx = -1, 1, 2 do
			for sy = -1, 1, 2 do
				for sz = -1, 1, 2 do
					local p = footCF * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z)
					local s = floorAt(p) - p.Y
					local along = abs((p - pivot):Dot(fwd))
					if sz < 0 then
						if s > toe then
							toe, toeL = s, math.max(along, 0.2)
						end
					elseif s > heel then
						heel, heelL = s, math.max(along, 0.2)
					end
				end
			end
		end
		local ang = 0
		if toe > tol and toe >= heel then
			-- toes up, but not past where the heel would go in
			ang = math.asin(clamp((toe - tol) / toeL, 0, 1))
			ang = math.min(ang, math.asin(clamp((tol - heel) / heelL, 0, 1)))
		elseif heel > tol then
			ang = -math.asin(clamp((heel - tol) / heelL, 0, 1))
			ang = math.max(ang, -math.asin(clamp((tol - toe) / toeL, 0, 1)))
		end
		ang = clamp(ang, -maxAngle, maxAngle)
		if abs(ang) < 1e-3 then
			break
		end
		local R = CFrame.new(pivot) * CFrame.fromAxisAngle(footCF.RightVector, ang) * CFrame.new(-pivot)
		ankle.Transform = c0:Inverse() * shinCF:Inverse() * (R * footCF) * c1
	end
end

-- move the end of a limb (j1 - j2: shoulder-elbow or hip-knee, with whatever hangs off j2) so the point `H` on it goes
-- to `target`, keeping the limb's own shape: the middle joint bends / opens just enough, then the limb swings from the
-- top joint. No re-solve, so nothing in it rolls or twists round - right for small corrections on top of a clip's
-- pose (an arm kept out of a wall, a shoe kept out of the floor). baseCF: j1's joint frame in the world (Part0 * C0)
-- hinge (a knee: 1): the middle joint bends about its own X axis, opening the limb as the angle grows - steady even for
-- a straight leg, where the bend's plane can't be told from the bones
function Rig.nudgeLimb(baseCF: CFrame, j1: any, j2: any, H: Vector3, target: Vector3, hinge: number?)
	local c0a, c1a = jointFrame(j1)
	local c0b, c1b = jointFrame(j2)
	local upperCF = baseCF * j1.Transform * c1a:Inverse()
	local midCF = upperCF * c0b
	local lowerCF = midCF * j2.Transform * c1b:Inverse()
	local S, E = baseCF.Position, midCF.Position
	local u, v = S - E, H - E
	local L1, L2 = u.Magnitude, v.Magnitude
	local axis = u:Cross(v)
	if L1 > 1e-3 and L2 > 1e-3 and (hinge or axis.Magnitude > 1e-4) then
		-- the bend for the new reach, against the bend for the current one worked out the same way (so a limb that's
		-- already as straight as it goes isn't bent just because the reach is clamped)
		local lo, hi = abs(L1 - L2) + 1e-3, L1 + L2 - 1e-3
		local function bendFor(d)
			d = clamp(d, lo, hi)
			return math.acos(clamp((L1 * L1 + L2 * L2 - d * d) / (2 * L1 * L2), -1, 1))
		end
		local cur = bendFor((H - S).Magnitude)
		local want = bendFor((target - S).Magnitude)
		if hinge then
			local local_ = lowerCF:PointToObjectSpace(H)
			j2.Transform = CFrame.Angles(hinge * (want - cur), 0, 0) * j2.Transform
			lowerCF = midCF * j2.Transform * c1b:Inverse()
			H = lowerCF * local_
		else
			local R = CFrame.new(E) * CFrame.fromAxisAngle(axis.Unit, want - cur) * CFrame.new(-E)
			lowerCF = R * lowerCF
			H = R * H
			j2.Transform = midCF:Inverse() * lowerCF * c1b
		end
	end
	local h0, h1 = H - S, target - S
	local ax = h0:Cross(h1)
	if ax.Magnitude > 1e-6 then
		local ang = math.acos(clamp(h0.Unit:Dot(h1.Unit), -1, 1))
		local R = CFrame.new(S) * CFrame.fromAxisAngle(ax.Unit, ang) * CFrame.new(-S)
		j1.Transform = baseCF:Inverse() * (R * upperCF) * c1a
	end
end

function Rig.through(cf0: CFrame, j: any, t: CFrame?): CFrame
	local c0, c1 = jointFrame(j)
	return cf0 * c0 * (t or j.Transform) * c1:Inverse()
end

function Rig.rotOnly(cf: CFrame): CFrame
	return cf - cf.Position
end
local rotOnly = Rig.rotOnly

-- rotation laying a bone (joint-to-joint line `bone`, a reference axis `hinge`, in the part's space) along world `dir`,
-- with the reference axis toward world `hingeW`
function Rig.boneRot(bone: Vector3, hinge: Vector3, dir: Vector3, hingeW: Vector3): CFrame
	local yL = -bone.Unit
	local xL = hinge - yL * hinge:Dot(yL)
	xL = if xL.Magnitude > 1e-3 then xL.Unit else yL:Cross(Vector3.zAxis).Unit
	local yW = -dir
	local xW = hingeW - yW * hingeW:Dot(yW)
	xW = if xW.Magnitude > 1e-3 then xW.Unit else yW:Cross(Vector3.zAxis).Unit
	return CFrame.fromMatrix(Vector3.zero, xW, yW, xW:Cross(yW)) * CFrame.fromMatrix(Vector3.zero, xL, yL, xL:Cross(yL)):Inverse()
end
local boneRot = Rig.boneRot

function Rig.armLength(sh: any, el: any, wr: any): number
	local _, c1s = jointFrame(sh)
	local c0e, c1e = jointFrame(el)
	local c0w = jointFrame(wr)
	return (c0e.Position - c1s.Position).Magnitude + (c0w.Position - c1e.Position).Magnitude
end

-- the chest and hips as boxes { CFrame, half size } (pass the torso CFrames you've posed this frame)
function Rig.torsoBoxes(char: Model, utCF: CFrame, ltCF: CFrame): { any }
	local ut = char:FindFirstChild("UpperTorso") :: BasePart?
	local lt = char:FindFirstChild("LowerTorso") :: BasePart?
	local boxes = {}
	if ut then
		table.insert(boxes, { utCF, ut.Size * 0.5 })
	end
	if lt then
		table.insert(boxes, { ltCF, lt.Size * 0.5 })
	end
	return boxes
end

-- elbow swivel directions tried, nearest the wanted one first (degrees round the shoulder-wrist line)
local AVOID_ANGLES = { 0 }
for a = 10, 180, 10 do
	table.insert(AVOID_ANGLES, a)
	if a < 180 then
		table.insert(AVOID_ANGLES, -a)
	end
end
local ELBOW_MAX = rad(150)

-- Arm IK on the rig's real joints. The elbow only ever bends on its own hinge (no twist), forward, never past
-- straight: it folds just enough that shoulder-to-wrist matches the distance to the target. Then the whole arm swings
-- round the shoulder so the wrist lands on the target with the elbow pointing toward `pole` - or, with `boxes`
-- ({ CFrame, half size }), the nearest swivel that keeps the elbow and forearm out of them. `fixedSwivel` (degrees)
-- skips the search. `handCF` is where the HAND should be (world); the wrist joint follows from it.
-- `bendBack`: a leg (hip, knee, ankle, foot) - the knee folds the other way, toward the back of the thigh.
-- `maxFold` (radians): how far the middle joint may fold (default 150 degrees; a knee can tuck further).
-- Returns the three Transforms, how deep the arm still is in the boxes, and the swivel used.
function Rig.solveArm(shoulderCF: CFrame, sh: any, el: any, wr: any, handCF: CFrame, pole: Vector3, boxes: { any }?, margin: number?, fixedSwivel: number?, bendBack: boolean?, maxFold: number?): (CFrame, CFrame, CFrame, number, number)
	local mg = margin or 0.03
	local FOLD = maxFold or ELBOW_MAX
	local c0s, c1s = jointFrame(sh)
	local c0e, c1e = jointFrame(el)
	local c0w, c1w = jointFrame(wr)
	local c1eInv = c1e:Inverse()
	local Ps = c1s.Position -- the shoulder joint, in the upper arm's space
	local function wristAt(phi: number): Vector3
		return (c0e * CFrame.Angles(phi, 0, 0) * c1eInv * c0w).Position
	end
	-- which way round the hinge is "folding" (brings the hand toward the front of the upper arm, -Z)
	local sgn = if (wristAt(0.4).Z < wristAt(-0.4).Z) ~= (bendBack == true) then 1 else -1
	local function reach(phi: number): number
		return (wristAt(sgn * phi) - Ps).Magnitude
	end
	local S = shoulderCF.Position
	local D = (handCF * c1w).Position - S
	local dist = D.Magnitude
	local dHat = if dist > 1e-3 then D.Unit else -Vector3.yAxis
	local phi
	if dist >= reach(0) then
		phi = 0
	elseif dist <= reach(FOLD) then
		phi = FOLD
	else
		local lo, hi = 0, FOLD
		for _ = 1, 14 do
			local m = (lo + hi) * 0.5
			if reach(m) > dist then
				lo = m
			else
				hi = m
			end
		end
		phi = (lo + hi) * 0.5
	end
	local tE = CFrame.Angles(sgn * phi, 0, 0)
	local v = wristAt(sgn * phi) - Ps -- shoulder -> wrist, upper-arm space
	local vHat = v.Unit
	local eL = c0e.Position - Ps -- shoulder -> elbow, upper-arm space
	-- the way the elbow sticks out from the shoulder-wrist line, measured at a small bend at least: as the arm goes
	-- straight this direction stays put instead of vanishing and flipping to a fallback (that flipped the whole arm
	-- over in one frame whenever a reach went out of range)
	local vRef = (wristAt(sgn * math.max(phi, 0.3)) - Ps).Unit
	local ePerp = eL - vRef * eL:Dot(vRef)
	if ePerp.Magnitude < 0.02 then
		ePerp = if bendBack then -Vector3.zAxis else Vector3.zAxis -- straight: the back of the arm / the front of the knee
		ePerp = ePerp - vHat * ePerp:Dot(vHat)
	end
	local lowerLocal = c0e * tE * c1eInv -- the lower arm, in the upper arm's space
	local wristLocal = lowerLocal * c0w
	local rS = rotOnly(shoulderCF):Inverse()
	local pp0 = pole - dHat * pole:Dot(dHat)
	if pp0.Magnitude < 1e-3 then
		pp0 = dHat:Cross(Vector3.xAxis)
	end
	pp0 = pp0.Unit
	local q = dHat:Cross(pp0)
	local function armAt(deg: number): (CFrame, CFrame)
		local th = rad(deg)
		local R = boneRot(v, ePerp, dHat, pp0 * math.cos(th) + q * math.sin(th))
		return CFrame.new(S) * R * CFrame.new(-Ps), R
	end
	local function depth(upperCF: CFrame): number
		local E = (upperCF * c0e).Position
		local lowerP = (upperCF * lowerLocal).Position
		local pen = 0
		for _, b in (boxes :: { any }) do
			local bcf, h = b[1], b[2]
			for _, pt in { E, lowerP, (E + lowerP) * 0.5 } do
				local lp = bcf:PointToObjectSpace(pt)
				local dx, dy, dz = h.X + mg - abs(lp.X), h.Y + mg - abs(lp.Y), h.Z + mg - abs(lp.Z)
				if dx > 0 and dy > 0 and dz > 0 then
					pen += math.min(dx, dy, dz)
				end
			end
		end
		return pen
	end
	local swivel = 0
	local upperCF, R
	local best = 0
	if fixedSwivel then
		swivel = fixedSwivel
		upperCF, R = armAt(swivel)
		best = if boxes then depth(upperCF) else 0
	elseif boxes and #boxes > 0 then
		best = math.huge
		for _, deg in AVOID_ANGLES do
			local ucf, r = armAt(deg)
			local pen = depth(ucf)
			if pen < best - 1e-4 then
				best, swivel, upperCF, R = pen, deg, ucf, r
			end
			if pen <= 0 then
				break
			end
		end
	else
		upperCF, R = armAt(0)
	end
	local tS = rS * R * rotOnly(c1s)
	local wristCF = upperCF * wristLocal
	local tW = rotOnly(wristCF):Inverse() * rotOnly(handCF) * rotOnly(c1w)
	return tS, tE, tW, best, swivel
end

-- ease an elbow's swivel toward where the solver wants it, so the elbow glides instead of popping
function Rig.easeSwivel(cur: number?, target: number, dt: number): number
	if not cur then
		return target
	end
	local d = (target - cur + 180) % 360 - 180
	local n = cur + d * (1 - math.exp(-12 * dt))
	return (n + 180) % 360 - 180
end

return Rig
