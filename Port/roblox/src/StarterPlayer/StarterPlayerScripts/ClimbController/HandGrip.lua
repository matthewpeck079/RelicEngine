-- HAND GRIP: hands on ledges, for every climbing character (other players' hands grip too).
-- After the climb clip pose is on, any hand that's at an edge is pulled exactly onto it with the shared arm IK
-- (Shared.Rig) and turned to hold it: palm pressing down on the top, fingers reaching over toward the wall. Hands a
-- clip moves away from the edge (reaching, letting go, leaping) fade out of the grip and follow the clip.
--   HandGrip.gripHands(char, jointsByName, state, dt, shim?, pin?, kind?, airborne?, fly?)   run after the clip pose
--     each frame
--     pin = { side = 1 right / -1 left, point = a point on the edge }: that hand grips there and stays (peeking)
--     kind = the climb pose: in STEADY ones (catch, hang) a hand on an edge holds on however the body swings under it;
--       a leap pose before take-off pushes off the hold it's on
--     airborne = in the flight of a leap: the hands are off the wall (they don't snatch at holds flying past)
--     fly = { point, normal, lead = 1 / -1 / 0, only? }: in the flight of a leap across or up, the hold you're flying
--       to - both hands reach for it (the leading one first) and arrive gripping it, instead of the arms swinging out.
--       With only = 1 / -1 just that hand reaches for it (reaching for the next hold before a leap)
--   HandGrip.LEAPS                                            the leap poses (airborne once the body's flying)
-- Test hook: DebugGrip = true on ClimbController writes GripTarget / GripWeight / GripShoulder / GripPath (fly / edge /
-- none, the carry and the pose) for each hand onto the character every frame.
--   HandGrip.KINDS                                            climb poses the hands grip in
--   HandGrip.gripWristOffset / gripLift / handLength / GRIP_SPREAD   grip geometry (ClimbController uses it to size the hang)
local RS = game:GetService("ReplicatedStorage")
local Rig = require(RS:WaitForChild("Shared"):WaitForChild("Rig"))
local MathUtil = require(RS:WaitForChild("Shared"):WaitForChild("MathUtil"))
local jointFrame, through = Rig.jointFrame, Rig.through
local approach = MathUtil.approach
local rad, clamp, exp = math.rad, math.clamp, math.exp
local UP = Vector3.yAxis

local HandGrip = {}
local gripLift, handLength

-- half the hand's thickness (palm to back of the hand)
function HandGrip.gripLift(hand)
	return math.clamp(hand.Size.X * 0.5, 0.08, 0.4)
end
gripLift = HandGrip.gripLift
-- Ledge grip shape: the fingers lean GRIP_TILT degrees from straight up over the lip toward the wall, and the palm
-- rests on the corner GRIP_CONTACT of the way from the wrist to the fingertips (hooked over, like a real hang).
local GRIP_TILT, GRIP_CONTACT = 55, 0.72
-- gripping hands sit this far outside the shoulders (plus whatever sideways reach the clip adds, e.g. shimmying)
local GRIP_SPREAD = 0.2
HandGrip.GRIP_SPREAD = GRIP_SPREAD
-- reaching for the hold you're leaping to: each hand aims this far to its side of where you'll hang from it, and
-- moves there no faster than FLY_MAX_SPEED (studs/s)
local FLY_SPREAD, FLY_MAX_SPEED = 0.3, 22
-- however the hands are being moved (flying to the next hold, an elbow going straight as a reach runs out, the clip
-- snapping to its next pose), no arm joint turns faster than a real arm swings: this many degrees a second
local ARM_MAX_RATE = 1400
-- on a hold narrower than the grip (a rock), a hand that would be off its end sits this far in from the end
local NARROW_INSET = 0.22
-- wrist to fingertips
function HandGrip.handLength(hand, wristJ)
	local _, c1 = jointFrame(wristJ)
	return hand.Size.Y * 0.5 + math.abs(c1.Position.Y)
end
handLength = HandGrip.handLength
-- where the wrist ends up relative to the lip for that grip: distance out from the wall face, height above the top
function HandGrip.gripWristOffset(hand, wristJ)
	local p = math.rad(GRIP_TILT)
	local kl, half = GRIP_CONTACT * handLength(hand, wristJ), gripLift(hand)
	return (math.sin(p) * kl + math.cos(p) * half) * 0.978 + 0.03, -math.cos(p) * kl + math.sin(p) * half + 0.02
end

-- After the clip pose is on, any hand that's at an edge is pulled exactly onto it with two-bone arm IK and turned to
-- hold it: palm pressing down on the top, fingers reaching over it toward the wall (tipped up against the wall when
-- the hold is too shallow for the whole hand). Hands a clip moves away from the edge (reaching, letting go, leaping)
-- fade out of the grip and follow the clip. Runs for every climbing character, so other players' hands grip too.
HandGrip.KINDS = {
	hang = true, shimmy = true, catch = true, reachside = true, reachup = true, corner = true, climbup = true,
	climbdown = true, climbside = true, hangaim = true, struggle = true, takedown = true, mantle = true,
	leapup = true, leapside = true, hop = true, leapdown = true, drop = true,
}
HandGrip.LEAPS = { leapup = true, leapside = true, leapdown = true, eject = true }
-- poses where the hands simply hold on: the body swinging under them after a catch mustn't pry them off
local STEADY = { catch = true, hang = true, struggle = true }
local gripParams = RaycastParams.new()
gripParams.FilterType = Enum.RaycastFilterType.Exclude
gripParams.RespectCanCollide = true

-- the edge in front of a hand: the lip point level with the hand, the wall normal, and how deep the top is.
-- Probes at several heights and keeps the front-most lip, so a thin plank or rock isn't missed for the wall behind it.
local function edgeNear(wrist, look)
	local best, bestDist, bestN, bestDepth, bestPart = nil, math.huge, nil, nil, nil
	for _, dy in { 0.25, 0.05, -0.15, -0.35, -0.55 } do
		local face = workspace:Raycast(wrist - look * 0.9 + UP * dy, look * 2.4, gripParams)
		if face and math.abs(face.Normal.Y) < 0.4 and face.Distance < bestDist then
			local n = Vector3.new(face.Normal.X, 0, face.Normal.Z).Unit
			local top = workspace:Raycast(face.Position - n * 0.15 + UP * 1.0, -UP * 1.8, gripParams)
			if top and top.Normal.Y > 0.7 and top.Position.Y > face.Position.Y - 0.05 and math.abs(top.Position.Y - wrist.Y) < 1.6 then
				local edge = Vector3.new(face.Position.X, top.Position.Y, face.Position.Z)
				local back = workspace:Raycast(edge + UP * 0.08 + n * 0.05, -n * 2, gripParams)
				best, bestDist, bestN, bestDepth, bestPart = edge, face.Distance, n, if back then back.Distance - 0.05 else 2, top.Instance
			end
		end
	end
	return best, bestN, bestDepth, bestPart
end

-- shim (while shimmying): { phase = hand-over-hand cycle, dir = 1 right / -1 left, stride = studs per cycle }
function HandGrip.gripHands(char, byName, state, dt, shim, pin, kind, airborne, fly)
	local hrp = char:FindFirstChild("HumanoidRootPart")
	local lt = char:FindFirstChild("LowerTorso")
	local rootJ = lt and lt:FindFirstChild("Root")
	local waist = byName.Waist
	if not (hrp and rootJ and waist and waist.Parent) then
		return
	end
	local fx = workspace:FindFirstChild("ClimbEffects")
	gripParams.FilterDescendantsInstances = if fx then { char, fx } else { char }
	local ltCF = through(hrp.CFrame, rootJ)
	local ut = through(ltCF, waist)
	local bodyBoxes = Rig.torsoBoxes(char, ut, ltCF)
	local look = Vector3.new(hrp.CFrame.LookVector.X, 0, hrp.CFrame.LookVector.Z).Unit
	local right = Vector3.new(hrp.CFrame.RightVector.X, 0, hrp.CFrame.RightVector.Z).Unit
	for i = 1, 2 do
		local side = if i == 1 then "Right" else "Left"
		local s = if i == 1 then 1 else -1
		local sh, el, wr = byName[side .. "Shoulder"], byName[side .. "Elbow"], byName[side .. "Wrist"]
		local hand = char:FindFirstChild(side .. "Hand")
		if sh and el and wr and hand and sh.Parent and el.Parent and wr.Parent then
			local c0s, c1s = jointFrame(sh)
			local c0e, c1e = jointFrame(el)
			local c0w, c1w = jointFrame(wr)
			local shoulderCF = ut * c0s
			-- where the clip put this hand
			local uaClip = shoulderCF * sh.Transform * c1s:Inverse()
			local wristClip = (uaClip * c0e * el.Transform * c1e:Inverse() * c0w).Position
			local hs = state[side]
			if not hs then
				hs = { w = 0 }
				state[side] = hs
			end
			-- where along the edge this hand goes: just outside the shoulder, plus any quick sideways reach in the clip
			local S0 = shoulderCF.Position
			local clipLat = (wristClip - S0):Dot(right)
			hs.latRef = if hs.latRef then hs.latRef + (clipLat - hs.latRef) * (1 - math.exp(-2.5 * dt)) else clipLat
			local home = s * GRIP_SPREAD
			local wantLat = home + (clipLat - hs.latRef)
			local lift = 0
			local pinned = pin ~= nil and pin.side == s
			if pinned then
				-- reaching out to a set spot on the edge (leaning round cover): planted there, however the body hangs
				hs.plant, hs.from = nil, nil
				wantLat = (pin.point - S0):Dot(right)
				hs.lat = wantLat
			elseif shim then
				-- hand over hand: each hand stays planted on the edge while the body pulls along under it, then lets go
				-- and reaches half a stride ahead (leading hand at 0-0.25 of the cycle, the other at 0.5-0.75; both hold
				-- and pull in between)
				local q = shim.phase % 1
				local u
				if s == shim.dir then
					u = if q < 0.25 then q / 0.25 else nil
				else
					u = if q >= 0.5 and q < 0.75 then (q - 0.5) / 0.25 else nil
				end
				if not hs.plant then
					hs.plant = S0 + right * (hs.lat or home)
				end
				if u then
					hs.from = hs.from or hs.plant
					local fromLat = (hs.from - S0):Dot(right)
					local toLat = home + shim.dir * shim.stride * 0.5
					local k = u * u * (3 - 2 * u)
					wantLat = fromLat + (toLat - fromLat) * k
					lift = math.sin(math.pi * u)
					hs.plant = S0 + right * wantLat
				else
					hs.from = nil
					wantLat = (hs.plant - S0):Dot(right)
				end
				-- never stretch past what the arm can do
				wantLat = math.clamp(wantLat, home - 1.0, home + 1.0)
				hs.lat = wantLat
			else
				hs.plant, hs.from = nil, nil
				hs.lat = if hs.lat then hs.lat + (wantLat - hs.lat) * (1 - math.exp(-10 * dt)) else wantLat
			end
			local want = 0
			local probe = wristClip + right * (hs.lat - clipLat)
			local edge, n, depth = nil, nil, nil
			local flyThis = if fly and (fly.only == nil or fly.only == s) then fly else nil
			if flyThis then
				-- in the air on a leap: reach for the hold you're flying to, gripping-shape already (the leading hand
				-- gets there first); the arms come in as the body arrives, so the catch lands with the hands on it
				local fn = flyThis.normal
				local len, half = handLength(hand, wr), gripLift(hand)
				local p = rad(GRIP_TILT)
				local d = (-fn * 0.978 - right * s * 0.208).Unit
				hs.F = UP * math.cos(p) + d * math.sin(p)
				hs.P = -UP * math.sin(p) + d * math.cos(p)
				local goal = flyThis.point + right * (s * FLY_SPREAD) - hs.F * (GRIP_CONTACT * len) - hs.P * half + fn * 0.03 + UP * 0.02
				-- dropping to a hold below, the hands stay up above the head and meet it as the body comes down to it
				goal = Vector3.new(goal.X, math.max(goal.Y, S0.Y + 1.1), goal.Z)

				-- a critically damped spring: the hand sets off smoothly (no snap) and settles without overshoot; the
				-- leading hand is the quicker
				local w0 = if flyThis.lead == 0 then 13 elseif s == flyThis.lead then 16 else 10
				hs.ft = hs.ft or hs.target or wristClip
				hs.fv = hs.fv or Vector3.zero
				local steps = math.max(1, math.ceil(dt * 240))
				local h = dt / steps
				for _ = 1, steps do
					hs.fv += ((goal - hs.ft) * (w0 * w0) - hs.fv * (2 * w0)) * h
					if hs.fv.Magnitude > FLY_MAX_SPEED then
						hs.fv = hs.fv.Unit * FLY_MAX_SPEED -- a long reach glides over rather than whipping out
					end
					hs.ft += hs.fv * h
				end
				hs.target, hs.n, hs.flew = hs.ft, fn, true
				hs.last, hs.lastPart, hs.lastLocal, hs.lastRaw = hs.ft, nil, nil, nil
				-- in a real flight: where along the hold this hand is, so it takes hold right there when you land (not
				-- off the end). Only reaching (still on the old hold), it goes back to its place on that if you stop
				if flyThis.only == nil then
					hs.lat, hs.latRef = (hs.ft - S0):Dot(right), clipLat
				end
				hs.plant, hs.from, hs.ref = nil, nil, nil
				want = 1
			else
				edge, n, depth = edgeNear(probe, look)
				if edge and not edgeNear(probe + right * s * NARROW_INSET, look) then
					-- right by the end of the hold: the hand sits NARROW_INSET in from the end, exactly as when the probe
					-- is past it (below), so it doesn't jump as the probe crosses the end
					local on, off = 0, NARROW_INSET -- outward from the probe: still on the hold / past its end
					for _ = 1, 5 do
						local mid = (on + off) * 0.5
						if edgeNear(probe + right * s * mid, look) then
							on = mid
						else
							off = mid
						end
					end
					local e2, n2, d2 = edgeNear(probe - right * s * (NARROW_INSET - on), look)
					if e2 then
						edge, n, depth = e2, n2, d2
					end
				end
			end
			if not edge and not flyThis then
				-- a hold narrower than that (a rock): the hand goes just inside the end of it. The end is found
				-- exactly, so the hand stays put while the body breathes and sways (stepping in by fixed amounts made
				-- the hands hop back and forth along a rock)
				local onAt = nil
				for k = 0.3, 2.4, 0.3 do
					if edgeNear(probe - right * s * k, look) then
						onAt = k
						break
					end
				end
				if onAt then
					local off = onAt - 0.3 -- off the hold here, on it at onAt
					for _ = 1, 5 do
						local mid = (off + onAt) * 0.5
						if edgeNear(probe - right * s * mid, look) then
							onAt = mid
						else
							off = mid
						end
					end
					edge, n, depth = edgeNear(probe - right * s * (onAt + NARROW_INSET), look)
					if not edge then
						edge, n, depth = edgeNear(probe - right * s * onAt, look)
					end
				end
			end
			if edge and not flyThis then
				local _, _, _, part = edgeNear(edge + n * 0.2 + UP * 0.1, -n)
				if hs.part and part ~= hs.part and hs.part.Parent and hs.edge then
					local back = (hs.edge - probe):Dot(right)
					if math.abs(back) < 0.6 then
						local e4, n4, d4, p4 = edgeNear(probe + right * back, look)
						if e4 and p4 == hs.part then
							edge, n, depth, part = e4, n4, d4, p4
						end
					end
				end
				hs.part, hs.edge = part, edge
			end
			if edge then
				local half = gripLift(hand)
				local len = handLength(hand, wr)
				-- fingers hooked over the lip toward the wall, palm near the fingertips resting on the corner;
				-- a deep top lets them lie a little flatter
				local p = math.rad(GRIP_TILT + math.clamp((depth - len) * 20, 0, 15))
				local d = (-n * 0.978 - right * s * 0.208).Unit -- fingers turned in a little
				hs.F = UP * math.cos(p) + d * math.sin(p)
				hs.P = -UP * math.sin(p) + d * math.cos(p)
				hs.target = edge - hs.F * (GRIP_CONTACT * len) - hs.P * half + n * 0.03 + UP * 0.02
					+ (UP * 0.15 + n * 0.12) * lift -- a reaching hand comes just up and off the lip
				hs.n = n
				-- just landed from a leap: where the hand flew to and where it grips differ a little; ease that out
				local raw = hs.target
				if hs.flew then
					hs.carry = (hs.ft or hs.target) - hs.target
					hs.flew, hs.ft, hs.fv = nil, nil, nil
				elseif hs.lastRaw and hs.w > 0.05 then
					-- the grip point itself moving over in one go (onto the next hold across a narrow gap, or the hold's
					-- end found afresh): the hand slides over rather than jumping there. Compared grip point to grip point,
					-- without the slide still being eased out - counting that easing as a fresh jump re-added it every
					-- frame, so a big slide (the catch after a leap) never finished and the hands hung in the air short of
					-- the ledge. Last frame's grip is taken where its hold is now, so a moving hold doesn't count as a jump
					local was = if hs.lastPart and hs.lastPart.Parent and hs.lastLocal then hs.lastPart.CFrame * hs.lastLocal else hs.lastRaw
					local jump = was - raw
					if jump.Magnitude > 0.12 then
						hs.carry = (hs.carry or Vector3.zero) + jump
					end
				end
				if hs.carry then
					hs.target += hs.carry
					hs.carry *= exp(-18 * dt)
					if hs.carry.Magnitude < 0.005 then
						hs.carry = nil
					end
				end
				hs.last, hs.lastRaw = hs.target, raw
				hs.lastPart = hs.part
				hs.lastLocal = if hs.part then hs.part.CFrame:PointToObjectSpace(raw) else nil
				-- Hold on while the clip keeps this hand steady near the edge. A hand the clip swings away quickly (the
				-- shimmy reach, a leap, letting go) lets go; so does an arm that isn't raised (pointing a gun while hanging).
				local off = wristClip - hs.target
				local offP = Vector3.new(off:Dot(n), off.Y, 0) -- out from the wall / up; sliding along the edge is fine
				hs.ref = if hs.ref then hs.ref:Lerp(offP, 1 - math.exp(-2.5 * dt)) else offP
				local moving = (offP - hs.ref).Magnitude
				local armUp = (wristClip - shoulderCF.Position).Unit.Y
				want = (1 - math.clamp((moving - 0.3) / 0.5, 0, 1))
					* math.clamp((armUp - 0.3) / 0.3, 0, 1)
					* (if offP.Magnitude < 2.4 then 1 else 0)
				if shim or pinned then
					want = 1 -- the hands are moved here while shimmying / reaching
				elseif (STEADY[kind] or (HandGrip.LEAPS[kind] and not airborne)) and armUp > 0.3 and offP.Magnitude < 3.2 then
					want = 1 -- hanging on (the swing after a catch moves the body, not the grip), or pushing off for a leap
				end
			end
			if not edge and not flyThis and (STEADY[kind] or shim) and hs.target and hs.w > 0.3 then
				want = 1 -- hanging on (or shimmying) and the probe missed the hold this frame: the hand stays where it holds
			end
			if airborne and not fly then
				want = 0
			end
			hs.w = approach(hs.w, want, 14, dt)
			if hs.w > 0.01 and hs.target then
				-- arm IK (Shared.Rig, the same solver as the gun poses): the hand palm-down on the hold, the elbow on its
				-- real hinge, swung out and back from the wall - never through the body - and gliding, not popping
				local xH = if s == 1 then -hs.P else hs.P
				local yH = -hs.F
				local handRot = CFrame.fromMatrix(Vector3.zero, xH, yH, xH:Cross(yH))
				local handCF = CFrame.new(hs.target - handRot * c1w.Position) * handRot
				local pole = right * s + hs.n * 0.6 - UP * 0.3
				local tS, tE, tW, _, sw = Rig.solveArm(shoulderCF, sh, el, wr, handCF, pole, bodyBoxes, 0.03)
				hs.swivel = Rig.easeSwivel(hs.swivel, sw, dt)
				if math.abs(hs.swivel - sw) > 0.5 then
					tS, tE, tW = Rig.solveArm(shoulderCF, sh, el, wr, handCF, pole, bodyBoxes, 0.03, hs.swivel)
				end
				-- eased at both ends, so an arm going onto (or off) the hold doesn't jerk into motion
				local w = hs.w * hs.w * (3 - 2 * hs.w)
				if script.Parent:GetAttribute("DebugGrip") then
					char:SetAttribute("GripTarget" .. side, hs.target)
					char:SetAttribute("GripWeight" .. side, w)
					char:SetAttribute("GripShoulder" .. side, shoulderCF.Position)
					char:SetAttribute("GripPath" .. side, string.format("%s%s carry %.2f kind %s", if flyThis then "fly" elseif edge then "edge" else "none", if hs.flew then "+flew" else "", hs.carry and hs.carry.Magnitude or 0, tostring(kind)))
				end
				sh.Transform = sh.Transform:Lerp(tS, w)
				el.Transform = el.Transform:Lerp(tE, w)
				wr.Transform = wr.Transform:Lerp(tW, w)
			end
			-- the speed limit (ARM_MAX_RATE), against what this arm did last frame; picks up afresh after a break
			local now = os.clock()
			local cap = math.rad(ARM_MAX_RATE) * dt
			hs.cap = hs.cap or {}
			local fresh = hs.capT ~= nil and now - hs.capT < 0.15 and not script.Parent:GetAttribute("DebugNoArmCap")
			for key, j in { s = sh, e = el, w = wr } do
				local prev = hs.cap[key]
				if fresh and prev then
					local axis, ang = (prev:Inverse() * j.Transform):ToAxisAngle()
					if ang > cap then
						j.Transform = prev * CFrame.fromAxisAngle(axis, cap)
					end
				end
				hs.cap[key] = j.Transform
			end
			hs.capT = now
		end
	end
end

return HandGrip
