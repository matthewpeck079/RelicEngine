-- VAULT AND CLAMBER (client, part of ClimbController)
-- Uncharted-style moves over low obstacles on foot, so a run through a level never stops dead at a low wall:
--   VAULT    about waist high and thin with room behind it: a hand on the top, the legs swing over, and you come
--            down on the far side still running at the speed you came in ("Nate will not break his stride").
--   CLAMBER  up to about chest high, something you can stand on: hands on the top, pull up, knee up, stand.
-- Up to GameSettings.Movement.AutoClamberHeight it happens just by running / walking into it; up to ClamberHeight a
-- jump press at it does it (instead of a jump that bumps into it). Any solid part counts, not only "rock" / "shiny
-- ledge": nothing here takes you higher than a plain jump would.
-- The body follows a keyed path (the HumanoidRootPart is moved while the Humanoid platform-stands), the limbs play
-- the "vault" / "clamber" clips from ClimbAnimations (relayed through the server like every climbing clip, so other
-- players see them), and the planted hands go flat on the top with the shared arm IK (Shared.Rig).
--
-- ClimbController calls: jumpPressed(now, fromState) on a jump press / a Jumping state, auto(now, dt) every frame on
-- foot, step(now, dt, realDt) while busy(), hands() once the clip is on the joints, tick(now) every frame.
-- Tunables: ClimbConfig "vaulting / clambering"; the two heights in GameSettings.Movement.

local ReplicatedStorage = game:GetService("ReplicatedStorage")
local Shared = ReplicatedStorage:WaitForChild("Shared")
local Rig = require(Shared:WaitForChild("Rig"))
local MoveInput = require(Shared:WaitForChild("MoveInput"))
local Attr = require(Shared:WaitForChild("Names")).Attr

local UP = Vector3.yAxis
local HS = Enum.HumanoidStateType
local clamp, max, min, sqrt, rad, abs = math.clamp, math.max, math.min, math.sqrt, math.rad, math.abs

local Vault = {}

-- piecewise cubic Hermite through keys { t, p, m } (value p, slope m per second): the value and slope at t
local function sample(keys, t)
	local n = #keys
	if t <= keys[1].t then
		return keys[1].p, keys[1].m
	elseif t >= keys[n].t then
		return keys[n].p, keys[n].m
	end
	local i = 1
	while i < n - 1 and keys[i + 1].t < t do
		i += 1
	end
	local a, b = keys[i], keys[i + 1]
	local h = b.t - a.t
	local s = (t - a.t) / h
	local s2, s3 = s * s, s * s * s
	local p = (2 * s3 - 3 * s2 + 1) * a.p + (s3 - 2 * s2 + s) * h * a.m + (3 * s2 - 2 * s3) * b.p + (s3 - s2) * h * b.m
	local d = ((6 * s2 - 6 * s) * a.p + (3 * s2 - 4 * s + 1) * h * a.m + (6 * s - 6 * s2) * b.p + (3 * s2 - 2 * s) * h * b.m) / h
	return p, d
end

-- no overshoot between keys: a slope never points against its segment, or runs past 3x the segment's average
local function tame(keys)
	for i = 1, #keys - 1 do
		local a, b = keys[i], keys[i + 1]
		local avg = (b.p - a.p) / (b.t - a.t)
		for _, k in { a, b } do
			if abs(avg) < 1e-5 or k.m * avg < 0 then
				k.m = 0
			elseif abs(k.m) > 3 * abs(avg) then
				k.m = 3 * avg
			end
		end
	end
	return keys
end

local function key(t, p, m)
	return { t = t, p = p, m = m }
end

-- piecewise-linear map from time to clip progress: { { time, progress }, ... }
local function mapTime(map, t)
	if t <= map[1][1] then
		return map[1][2]
	end
	for i = 2, #map do
		local a, b = map[i - 1], map[i]
		if t <= b[1] then
			return a[2] + (b[2] - a[2]) * (t - a[1]) / max(b[1] - a[1], 1e-4)
		end
	end
	return map[#map][2]
end

-- 0 -> 1 between a and b (eased)
local function ramp(t, a, b)
	local u = clamp((t - a) / max(b - a, 1e-4), 0, 1)
	return u * u * (3 - 2 * u)
end
-- 0 -> 1 over a..b, held, back to 0 over c..d
local function hold(t, a, b, c, d)
	return ramp(t, a, b) * (1 - ramp(t, c, d))
end

local function flat(v)
	local f = Vector3.new(v.X, 0, v.Z)
	return if f.Magnitude > 1e-3 then f.Unit else nil
end

-- ctx = { C = ClimbConfig, params = RaycastParams, overlap = OverlapParams (both leave out player characters),
--         get = function() -> character, humanoid, root, jointByName, setPose = ClimbController's setPose,
--         climbing = function() -> true while on a wall / pipe / rope }
function Vault.new(ctx)
	local C = ctx.C
	local V = { u = 0, clipU = 0 }
	local active = nil -- the move in progress
	local lock = nil -- { hum, since }: a jump press became a move, so no jump until the button is let go
	local pushT = 0 -- how long you've been pushing into a low obstacle at a walk
	local recent = 0 -- how fast you've been going just now (studs/s, fades): what a vault carries on at
	local noCollide = {} -- body parts whose collisions are off for the move (the path is checked clear beforehand)

	local function onBody(inst)
		local m = inst:FindFirstAncestorWhichIsA("Model")
		return m ~= nil and m:FindFirstChildOfClass("Humanoid") ~= nil
	end
	local function cast(o, d)
		return workspace:Raycast(o, d, ctx.params)
	end
	local function boxFree(cf, size)
		return #workspace:GetPartBoundsInBox(cf, size, ctx.overlap) == 0
	end
	-- a box along `dir`, from `back` to `fwd` studs past point p (horizontal), from y0 to y1
	local function slab(p, dir, back, fwd, y0, y1, width)
		local c = p + dir * ((fwd - back) * 0.5)
		local centre = Vector3.new(c.X, (y0 + y1) * 0.5, c.Z)
		return boxFree(CFrame.lookAt(centre, centre + dir), Vector3.new(width, y1 - y0, fwd + back))
	end

	-- what's ahead along flat unit `dir`: a plan for a vault or a clamber, or nil
	local function scan(root, humanoid, dir, speed, maxH, reach)
		local F = humanoid.HipHeight + root.Size.Y * 0.5
		local rp = root.Position
		local feet = rp.Y - F
		-- 1. a face in front, at knee height
		local front = nil
		for _, hgt in C.VaultKneeProbes do
			local hit = cast(Vector3.new(rp.X, feet + hgt, rp.Z), dir * reach)
			if hit and (not front or hit.Distance < front.Distance) then
				front = hit
			end
		end
		if not front or onBody(front.Instance) or abs(front.Normal.Y) > 0.4 then
			return nil
		end
		local n = flat(front.Normal)
		if not n or dir:Dot(-n) < C.VaultFaceDot then
			return nil -- glancing along it
		end
		local fd = front.Distance
		-- 2. how high it goes: look just past the face, higher and higher, until a look gets over it
		local clearH = nil
		local hgt = C.VaultKneeProbes[#C.VaultKneeProbes]
		while hgt < maxH + 0.6 do
			hgt += 0.3
			if not cast(Vector3.new(rp.X, feet + hgt, rp.Z), dir * (fd + 0.7)) then
				clearH = hgt
				break
			end
		end
		if not clearH then
			return nil -- a wall
		end
		-- 3. the top, straight down just past the face
		local origin = Vector3.new(rp.X, 0, rp.Z)
		local fp = origin + dir * fd
		local top = cast(Vector3.new(fp.X, feet + clearH, fp.Z) + dir * 0.3, -UP * (clearH + 0.2))
		if not top or top.Normal.Y < 0.7 or onBody(top.Instance) then
			return nil
		end
		local T = top.Position.Y
		local h = T - feet
		-- (a hair over the limit still counts: "up to 4.4" takes a 4.4 box, though the Humanoid stands a few hundredths
		-- above the floor it's on)
		if h < C.VaultMinHeight or h > maxH + 0.06 or T < front.Position.Y - 0.05 then
			return nil
		end
		-- 4. how far the top goes back
		local depth, k = 0.3, 0.6
		while k <= C.VaultDepthScan do
			local d = cast(Vector3.new(fp.X, T + 0.8, fp.Z) + dir * k, -UP * 1.3)
			if d and abs(d.Position.Y - T) < 0.4 and d.Normal.Y > 0.7 then
				depth = k
				k += 0.3
			else
				break
			end
		end
		local deep = k > C.VaultDepthScan
		depth += 0.15 -- the far edge is about here
		local plan = { dir = dir, right = dir:Cross(UP), F = F, feet = feet, T = T, h = h, fd = fd, fp = fp, depth = depth, origin = origin }
		-- VAULT: thin, nothing past it at the height you go over, somewhere to come down (or a drop)
		if not deep and depth <= C.VaultMaxDepth then
			local landX = fd + depth + C.VaultBodyHalf + C.VaultLandOut + speed * C.VaultLandOutPerSpeed
			local lp = origin + dir * landX
			if not cast(Vector3.new(fp.X, T + 0.6, fp.Z) + dir * 0.05, dir * (landX - fd + 0.6)) then
				local g = cast(Vector3.new(lp.X, T + 0.6, lp.Z), -UP * (T + 0.6 - (feet - C.VaultMaxDrop)))
				local ok = g == nil or (g.Normal.Y > 0.7 and g.Position.Y < T - 1.0 and not onBody(g.Instance))
				local landY = g and g.Position.Y
				if ok and slab(fp, dir, 0.6, depth + 0.6, T + 0.2, T + 3.4, 1.6)
					and (landY == nil or boxFree(CFrame.new(lp.X, landY + F + 0.3, lp.Z), C.StandClearance)) then
					plan.kind, plan.landX, plan.landY = "vault", landX, landY
					return plan
				end
			end
		end
		-- CLAMBER: room to stand on the top
		if depth < C.ClamberMinDepth then
			return nil
		end
		local standX = fd + min(C.ClamberStandIn, depth - 0.45)
		local sp = origin + dir * standX
		if not boxFree(CFrame.new(sp.X, T + F + 0.3, sp.Z), C.StandClearance) or not slab(fp, dir, 0.6, standX - fd, T + 0.2, T + 3.4, 1.6) then
			return nil
		end
		plan.kind, plan.standX = "clamber", standX
		return plan
	end

	local function canStart(char, humanoid, root, fromState)
		if not (char and humanoid and root and root.Parent and humanoid.Parent) or humanoid.Health <= 0 then
			return false
		end
		if ctx.climbing() or humanoid.Sit or humanoid.PlatformStand or char:GetAttribute(Attr.BeingPulled) or char:GetAttribute(Attr.Sliding)
			or (char:GetAttribute(Attr.HeavyLanding) or 0) > os.clock() then
			return false
		end
		if (char:GetAttribute(Attr.GunState) or 0) >= 2 then
			return false -- aiming
		end
		if not fromState then
			local st = humanoid:GetState()
			if humanoid.FloorMaterial == Enum.Material.Air or st == HS.Freefall or st == HS.Jumping then
				return false
			end
		end
		return true
	end

	local function finish(completed)
		local a = active
		if not a then
			return
		end
		active = nil
		for p in noCollide do
			if p.Parent then
				p.CanCollide = true
			end
		end
		table.clear(noCollide)
		local char, humanoid, root = ctx.get()
		if humanoid and humanoid.Parent and char == a.char then
			humanoid.PlatformStand = false
			if root and root.Parent and completed then
				local p = root.Position
				root.CFrame = CFrame.lookAt(p, p + a.dir)
				root.AssemblyLinearVelocity = a.exit
				root.AssemblyAngularVelocity = Vector3.zero

			end
			humanoid:ChangeState(if a.fall or not completed then HS.Freefall else HS.Running)
		end
		ctx.setPose("")
		V.u, V.clipU = 0, 0
	end

	local function begin(plan, viaJump)
		local char, humanoid, root = ctx.get()
		local dir, F, T, fd = plan.dir, plan.F, plan.T, plan.fd
		local rp = root.Position
		local vAlong = clamp(root.AssemblyLinearVelocity:Dot(dir), 0, C.VaultMaxSpeed)
		local pushing = humanoid.MoveDirection.Magnitude > 0.3
		local vh = clamp(max(vAlong, recent), C.VaultMinSpeed, C.VaultMaxSpeed)
		local y0 = rp.Y
		local a = { kind = plan.kind, char = char, dir = dir, right = plan.right, origin = plan.origin, t = 0, hands = {}, fp = plan.fp, T = T, depth = plan.depth }
		if plan.kind == "vault" then
			local x1 = max(fd - C.VaultBodyHalf, 0)
			local x2 = fd + plan.depth + C.VaultBodyHalf
			local xL = plan.landX
			local yc = max(T + C.VaultClear, y0 + 0.25)
			local t1 = max(x1 / vh, sqrt(2 * (yc - y0) / C.VaultRiseGravity))
			local t2 = max((x2 - x1) / vh, 0.06)
			local t3, yE, vyE
			if plan.landY then
				yE = plan.landY + F
				t3 = max((xL - x2) / vh, sqrt(2 * max(yc - yE, 0.05) / C.VaultFallGravity))
				vyE = 2 * (yE - yc) / t3
			else
				-- nothing to land on in reach: go over and drop into a fall
				t3 = max((xL - x2) / vh, 0.08)
				yE = yc - 0.5 * C.VaultFallGravity * t3 * t3
				vyE = -C.VaultFallGravity * t3
				a.fall = true
			end
			local D = t1 + t2 + t3
			a.D = D
			-- across: no lurch between the hop up, going over and coming down (slopes from the neighbouring segments)
			local s1, s2, s3 = x1 / t1, (x2 - x1) / t2, (xL - x2) / t3
			a.kx = tame({ key(0, 0, vAlong), key(t1, x1, (s1 + s2) * 0.5), key(t1 + t2, x2, (s2 + s3) * 0.5), key(D, xL, s3) })
			a.ky = tame({ key(0, y0, 2 * (yc - y0) / t1), key(t1, yc, 0), key(t1 + t2, yc, 0), key(D, yE, vyE) })
			a.clip = { { 0, 0 }, { t1 * 0.3, 0.18 }, { t1 + t2 * 0.5, 0.42 }, { t1 + t2 + t3 * 0.25, 0.66 }, { t1 + t2 + t3 * 0.8, 0.86 }, { D, 1 } }
			function a.tilt(t)
				local w = hold(t, t1 * 0.2, t1, t1 + t2, t1 + t2 + t3 * 0.8)
				return -C.VaultLean * w, -C.VaultTilt * w
			end
			-- the right hand on the top, just past the face and a little out to the side
			local plant = plan.fp + dir * min(0.45, plan.depth * 0.4) + plan.right * C.VaultHandOut
			a.hands.Right = { point = Vector3.new(plant.X, T, plant.Z), on = { t1 * 0.1, t1 * 0.85, t1 + t2 * 0.8, t1 + t2 + t3 * 0.6 }, yaw = C.VaultHandYaw }
			a.exit = dir * (if pushing then min(vh, recent + 2) else vh * 0.4) + (if a.fall then UP * vyE else Vector3.zero)
		else
			local h = plan.h
			local Tc = C.ClamberTimeLow + (C.ClamberTimeHigh - C.ClamberTimeLow) * clamp((h - C.VaultMinHeight) / (C.ClamberHeight - C.VaultMinHeight), 0, 1)
			local x1 = max(fd - C.ClamberBodyHalf, 0)
			local tApp = max(x1 / vh - 0.08, 0)
			local yA = T - C.ClamberPullBelow
			local yB = max(T + C.ClamberHipsOver, y0)
			local x2, y2 = fd + C.ClamberKneeIn, max(T + F * C.ClamberKneel, yB + 0.1)
			local x3, y3 = plan.standX, T + F
			local tA, tB, t2, t3
			if yA > y0 + 0.05 then
				-- chest high: hands on the top, a hop that pulls the chest up to it, the hips over, knee up, stand
				tA = tApp + 0.3 * Tc
				tB = tA + 0.3 * Tc
				t2 = tB + 0.2 * Tc
				t3 = t2 + 0.24 * Tc
				a.kx = tame({ key(0, 0, vAlong), key(tA, x1, 0.5), key(tB, x1 + 0.15, 1.5), key(t2, x2, 3), key(t3, x3, 0.5) })
				a.ky = tame({ key(0, y0, 0), key(tA, yA, (yB - y0) / tB), key(tB, yB, (y2 - yA) / (t2 - tA)), key(t2, y2, (y3 - yB) / (t3 - tB)), key(t3, y3, 0) })
				a.clip = { { 0, 0 }, { tA, 0.3 }, { tB, 0.55 }, { t2, 0.75 }, { t3, 1 } }
				a.handsOn = { tA - 0.22 * Tc, tA, t2, t2 + 0.24 * Tc }
				function a.tilt(t)
					-- the chest goes down over the top as the body comes up past the edge (leaning in sooner put the head into the face)
					return -C.ClamberLean * hold(t, tA, tA + (tB - tA) * 0.7, tB, t3), 0
				end
			else
				-- waist high or lower: a hand on it and step straight up
				tB = tApp + 0.32 * Tc
				t2 = tB + 0.3 * Tc
				t3 = t2 + 0.38 * Tc
				a.kx = tame({ key(0, 0, vAlong), key(tB, x1 + 0.15, 2), key(t2, x2, 3), key(t3, x3, 0.5) })
				a.ky = tame({ key(0, y0, 1.5 * (yB - y0) / tB), key(tB, yB, (y2 - y0) / t2), key(t2, y2, (y3 - yB) / (t3 - tB)), key(t3, y3, 0) })
				a.clip = { { 0, 0.18 }, { tB, 0.55 }, { t2, 0.75 }, { t3, 1 } }
				a.handsOn = { 0, tB * 0.8, t2, t2 + 0.24 * Tc }
				function a.tilt(t)
					return -C.ClamberLean * 0.7 * hold(t, 0, tB * 0.8, tB, t3), 0
				end
			end
			a.D = t3
			for _, s in { 1, -1 } do
				local p = plan.fp + dir * C.ClamberHandIn + plan.right * (s * C.ClamberHandSpread)
				a.hands[if s == 1 then "Right" else "Left"] = { point = Vector3.new(p.X, T, p.Z), on = a.handsOn, yaw = C.ClamberHandYaw }
			end
			-- the right foot steps up onto the top as the knee comes over and stays planted there while you stand (leg IK),
			-- so the shoe sits on the top instead of sinking into the edge; it lets go as you finish standing
			local fpR = plan.fp + dir * C.ClamberFootIn + plan.right * C.ClamberFootOut
			a.feet = { Right = { point = Vector3.new(fpR.X, T, fpR.Z), T = T, on = { tB - 0.3 * Tc, tB - 0.2 * Tc, t3 - 0.1 * Tc, t3 } } }
			a.exit = dir * (if pushing then min(vh, 6) else 0)
		end
		active = a
		V.u, V.clipU = 0, mapTime(a.clip, 0)
		for _, p in char:GetChildren() do
			if p:IsA("BasePart") and p.CanCollide then
				p.CanCollide = false
				noCollide[p] = true
			end
		end
		humanoid.Jump = false
		humanoid.PlatformStand = true
		if viaJump then
			humanoid:SetStateEnabled(HS.Jumping, false)
			lock = { hum = humanoid, since = os.clock() }
		end
		pushT = 0
		ctx.setPose(a.kind, 1, true)
		return true
	end

	function V.busy()
		return active ~= nil
	end

	function V.kind()
		return active and active.kind
	end

	-- a jump press (or the Humanoid starting a jump, fromState): a low obstacle ahead turns it into a vault / clamber
	function V.jumpPressed(now, fromState)
		if active then
			return true
		end
		local char, humanoid, root = ctx.get()
		if not canStart(char, humanoid, root, fromState) then
			return false
		end
		local md = humanoid.MoveDirection
		local dir = if md.Magnitude > 0.2 then flat(md) else flat(root.CFrame.LookVector)
		if not dir then
			return false
		end
		local v = root.AssemblyLinearVelocity
		local speed = Vector3.new(v.X, 0, v.Z).Magnitude
		local plan = scan(root, humanoid, dir, speed, C.ClamberHeight, C.VaultReach + speed * C.VaultReachPerSpeed)
		return plan ~= nil and begin(plan, true)
	end

	-- ROLL (Uncharted 1: circle while moving): a quick shoulder roll along the way you push - down, over and back up
	-- onto your feet, carrying on from it at a run if you're still pushing. Along the ground only, as far as it's clear
	-- (knee, waist and chest high) and there's ground under it, C.RollDistance at most; no room, no roll.
	function V.roll()
		if active then
			return false
		end
		local char, humanoid, root = ctx.get()
		if not canStart(char, humanoid, root, false) then
			return false
		end
		local md = humanoid.MoveDirection
		local dir = flat(md)
		if not dir or md.Magnitude < 0.3 then
			return false
		end
		local rp = root.Position
		local F = humanoid.HipHeight + root.Size.Y * 0.5
		local feet = rp.Y - F
		local L = C.RollDistance
		for _, h in { 0.7, 1.6, 2.6 } do
			local hit = cast(Vector3.new(rp.X, feet + h, rp.Z), dir * (L + 1.4))
			if hit and not onBody(hit.Instance) then
				L = min(L, hit.Distance - 1.4)
			end
		end
		-- ground all the way (no rolling off an edge into the air)
		local s = 1
		while s <= L do
			local p = rp + dir * s
			local g = cast(Vector3.new(p.X, feet + 1.2, p.Z), -UP * 2.4)
			if not g or g.Normal.Y < 0.75 or abs(g.Position.Y - feet) > 0.9 then
				L = s - 1
				break
			end
			s += 1
		end
		if L < C.RollMinDistance then
			return false
		end
		local v = root.AssemblyLinearVelocity
		local v0 = clamp(Vector3.new(v.X, 0, v.Z):Dot(dir), 0, C.VaultMaxSpeed)
		local D = C.RollTime * clamp(L / C.RollDistance, 0.7, 1)
		local y0 = rp.Y
		local origin = Vector3.new(rp.X, 0, rp.Z)
		-- (fp / T / depth: nothing to keep the arms or feet out of)
		local a = { kind = "roll", char = char, dir = dir, right = dir:Cross(UP), origin = origin, t = 0, hands = {},
			fp = origin + dir * 1e4, T = -math.huge, depth = 0, floorY = feet }
		-- the body's own parts (not hats and the like): it's these that roll on the floor
		a.body = {}
		for _, p in char:GetChildren() do
			if p:IsA("BasePart") and p ~= root and p.Transparency < 1 then
				table.insert(a.body, p)
			end
		end
		local vOut = if md.Magnitude > 0.3 then max(v0, 8) else 2
		a.D = D
		a.kx = tame({ key(0, 0, v0), key(D * 0.45, L * 0.5, L / D * 1.2), key(D, L, vOut) })
		a.ky = tame({ key(0, y0, 0), key(D * 0.45, y0 - C.RollDip, 0), key(D, y0, 0) })
		a.clip = { { 0, 0 }, { D, 1 } }
		function a.tilt(t)
			-- head over heels: once round, from the dive to coming up onto your feet - over the right shoulder (the body
			-- banked a little through the middle of it, so it rolls across the back from the shoulder to the hip, not
			-- straight down the spine)
			local u = ramp(t, D * 0.1, D * 0.78)
			return -360 * u, -C.RollBank * math.sin(math.pi * u)
		end
		a.exit = dir * vOut
		active = a
		V.u, V.clipU = 0, 0
		for _, p in char:GetChildren() do
			if p:IsA("BasePart") and p.CanCollide then
				p.CanCollide = false
				noCollide[p] = true
			end
		end
		humanoid.Jump = false
		humanoid.PlatformStand = true
		pushT = 0
		ctx.setPose("roll", 1, true)
		return true
	end

	-- every frame on foot: running / walking into something low enough does it without a press
	function V.auto(now, dt)
		if active then
			return
		end
		local char, humanoid, root = ctx.get()
		if root then
			local rv = root.AssemblyLinearVelocity
			recent = max(Vector3.new(rv.X, 0, rv.Z).Magnitude, recent - C.VaultSpeedMemory * dt)
		end
		if not canStart(char, humanoid, root, false) then
			pushT = 0
			return
		end
		local md = humanoid.MoveDirection
		local dir = flat(md)
		if not dir or md.Magnitude < C.AutoMinPush then
			pushT = 0
			return
		end
		local v = root.AssemblyLinearVelocity
		local speed = Vector3.new(v.X, 0, v.Z).Magnitude
		local running = speed > C.AutoRunSpeed
		local reach = if running then C.AutoReachRun + speed * C.VaultReachPerSpeed * 0.5 else C.AutoReachWalk
		local plan = scan(root, humanoid, dir, speed, C.AutoClamberHeight, reach)
		if not plan then
			pushT = 0
			return
		end
		pushT += dt
		if running or pushT >= C.AutoPushTime then
			begin(plan, false)
		end
	end

	-- while busy(): move the body along the path (dt may be slowed by DebugAnimSpeed; realDt is the frame's)
	function V.step(now, dt, realDt)
		local a = active
		if not a then
			return
		end
		local char, humanoid, root = ctx.get()
		if not (char and humanoid and root and root.Parent and humanoid.Health > 0) or char ~= a.char or ctx.climbing() then
			finish(false)
			return
		end
		a.t = min(a.t + dt, a.D)
		a.stepDt = realDt or dt -- (V.hands: physics carries the body on by this frame's velocity before it's drawn)
		local t = a.t
		local x, vx = sample(a.kx, t)
		local y, vy = sample(a.ky, t)
		local p = a.origin + a.dir * x
		local pos = Vector3.new(p.X, y, p.Z)
		local pitch, roll = a.tilt(t)
		local slow = if realDt and realDt > 0 then dt / realDt else 1
		local rot = CFrame.lookAt(Vector3.zero, a.dir) * CFrame.Angles(rad(pitch), 0, rad(roll))
		if a.kind == "roll" and a.body then
			-- a roll is ON the floor: the body is set down so its lowest point (the feet, the hands, the shoulder, the
			-- curled back - whatever is lowest as it turns over) just touches it. The pose as it's drawn now, turned
			-- the way it's about to be; standing that's the feet (your own height), tucked it's the ball you've curled
			-- into
			local g = cast(Vector3.new(pos.X, a.floorY + 1.2, pos.Z), -UP * 2.4)
			local floorY = if g then g.Position.Y else a.floorY
			local inv = root.CFrame:Inverse()
			local low = math.huge
			for _, part in a.body do
				if part.Parent then
					local rel = inv * part.CFrame
					local hs = part.Size * 0.5
					for sx = -1, 1, 2 do
						for sy = -1, 1, 2 do
							for sz = -1, 1, 2 do
								low = min(low, (rot * (rel * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z))).Y)
							end
						end
					end
				end
			end
			if low < math.huge then
				pos = Vector3.new(pos.X, floorY - low + C.RollContactGap, pos.Z)
				-- (held there through the physics step: no speed up or down of its own, just enough to stand off
				-- the step's gravity - this frame is drawn after it)
				vy = 0.5 * workspace.Gravity * (realDt or dt)
			end
		end
		root.CFrame = rot + pos
		if a.kind == "roll" then
			root.AssemblyLinearVelocity = a.dir * vx * slow + UP * vy
		else
			root.AssemblyLinearVelocity = (a.dir * vx + UP * vy) * slow
		end
		root.AssemblyAngularVelocity = Vector3.zero
		V.u = t / a.D
		V.clipU = mapTime(a.clip, t)
		if t >= a.D then
			finish(true)
		end
	end

	-- turn a joint from the clip pose toward the IK pose by w, always the same way round: a plain Lerp takes the
	-- short way, which swaps to the other side (a whole-hand flip in one frame) the moment the two poses are more
	-- than half a turn apart
	local function blendT(st: { [string]: any }, key: string, from: CFrame, to: CFrame, w: number): CFrame
		local axis, ang = (from:Inverse() * to):ToAxisAngle()
		local prev = st[key]
		if prev and ang > 2 and axis:Dot(prev) < 0 then
			axis, ang = -axis, 2 * math.pi - ang
		end
		st[key] = axis
		return from * CFrame.fromAxisAngle(axis, ang * w)
	end

	local nudgeLimb = Rig.nudgeLimb -- (keeps the limb's shape; see Shared.Rig)

	function V.hands()
		local a = active
		if not a then
			return
		end
		local char, _, root, byName = ctx.get()
		if not (char and root and byName) then
			return
		end
		local lt = char:FindFirstChild("LowerTorso")
		local rootJ = lt and lt:FindFirstChild("Root")
		local waist = byName.Waist
		if not (rootJ and waist and waist.Parent) then
			return
		end
		local ltCF = Rig.through(root.CFrame, rootJ)
		local ut = Rig.through(ltCF, waist)
		local boxes = Rig.torsoBoxes(char, ut, ltCF)
		local maxBend = math.rad(C.HandBendMax)
		-- this runs before the physics step, which then carries the body on by its velocity before the frame is drawn:
		-- aim the hands (and feet) where they need to be once it has, or a planted hand slides along / sinks into the top
		-- by a frame's worth of movement (a lot at a run)
		local shift = root.AssemblyLinearVelocity * (a.stepDt or 0)
		for side, hd in a.hands do
			local on = hd.on
			local w = hold(a.t, on[1], on[2], on[3], on[4])
			-- arriving / letting go the hand is lifted off the top and the arm is mostly on the IK already, so it comes
			-- down onto the top from above (and peels up off it) instead of sweeping up through the near edge
			local lift = (1 - w) * C.VaultHandLift
			-- the arm eases onto the IK as the hand arrives (from above, lifted) and back to the clip as it lets go
			local wb = w
			local sh, el, wr = byName[side .. "Shoulder"], byName[side .. "Elbow"], byName[side .. "Wrist"]
			local hand = char:FindFirstChild(side .. "Hand")
			if w > 0.01 and sh and el and wr and hand and sh.Parent and el.Parent and wr.Parent then
				local s = if side == "Right" then 1 else -1
				local c0s, c1s = Rig.jointFrame(sh)
				local c0e, c1e = Rig.jointFrame(el)
				local shoulderCF = ut * c0s
				-- palm flat on the top, fingers the way you're going, turned in a little (a vault hand a lot)
				local yaw = math.rad(hd.yaw or 0)
				local f = a.dir * math.cos(yaw) - a.right * (s * math.sin(yaw))
				local xH = if s == 1 then UP else -UP
				local yH = -f
				local handRot = CFrame.fromMatrix(Vector3.zero, xH, yH, xH:Cross(yH))
				local handCF = CFrame.new(hd.point - shift + UP * (C.VaultHandUp + lift)) * handRot
				local pole = a.right * (s * 0.8) - a.dir * 0.5
				-- the elbow's swivel (which way it points round the shoulder-hand line) glides to where the solver wants it,
				-- so the arm never flips over between two frames as the body swings past the planted hand
				local _, _, _, _, want = Rig.solveArm(shoulderCF, sh, el, wr, handCF, pole, boxes, 0.03)
				local dtS = if hd.lastT then max(a.t - hd.lastT, 0) else 0
				hd.lastT = a.t
				hd.sw = if hd.sw then Rig.easeSwivel(hd.sw, want, dtS) else want
				local tS, tE, tW = Rig.solveArm(shoulderCF, sh, el, wr, handCF, pole, nil, 0.03, hd.sw)
				-- a wrist only bends back so far: once the shoulder is well past the hand the heel comes up and the hand
				-- rocks forward onto its fingers (pivoting on the fingertips, which stay on the top) instead of folding flat back
				local tip = handCF.Position + f * (hand.Size.Y * 0.5) - UP * (hand.Size.X * 0.5)
				for _ = 1, 3 do
					local lower = shoulderCF * tS * c1s:Inverse() * c0e * tE * c1e:Inverse()
					local lu, hu = lower.UpVector, handCF.UpVector
					local over = math.acos(math.clamp(lu:Dot(hu), -1, 1)) - maxBend
					local ax = hu:Cross(lu)
					if over <= 0.005 or ax.Magnitude < 1e-4 then
						break
					end
					handCF = CFrame.new(tip) * CFrame.fromAxisAngle(ax.Unit, over) * CFrame.new(-tip) * handCF
					tS, tE, tW = Rig.solveArm(shoulderCF, sh, el, wr, handCF, pole, nil, 0.03, hd.sw)
				end
				sh.Transform = blendT(hd, "s", sh.Transform, tS, wb)
				el.Transform = blendT(hd, "e", el.Transform, tE, wb)
				wr.Transform = blendT(hd, "w", wr.Transform, tW, wb)
			end
		end
		-- a foot over the top never has its toe (or heel) in it: it pivots at the ankle onto it (the clip's step-up and
		-- its last frames, as it hands back to the run, would otherwise point a toe down into the top)
		if a.kind ~= "vault" then
			local hipLevel = ltCF
			for _, side in { "Right", "Left" } do
				local hip, knee, ankle = byName[side .. "Hip"], byName[side .. "Knee"], byName[side .. "Ankle"]
				local foot = char:FindFirstChild(side .. "Foot")
				if hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
					local c0h, c1h = Rig.jointFrame(hip)
					local c0k, c1k = Rig.jointFrame(knee)
					local shinCF = hipLevel * c0h * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse()
					Rig.levelFoot(shinCF, ankle, foot, function(p)
						p += shift
						return if (p - a.fp):Dot(a.dir) > 0.05 then a.T - shift.Y else -math.huge
					end, 0.02, math.rad(40))
				end
			end
		end
		if a.feet and not script.Parent:GetAttribute("DebugNoFootIK") then
			for side, fd in a.feet do
				local on = fd.on
				local w = hold(a.t, on[1], on[2], on[3], on[4])
				local hip, knee, ankle = byName[side .. "Hip"], byName[side .. "Knee"], byName[side .. "Ankle"]
				local foot = char:FindFirstChild(side .. "Foot")
				if w > 0.01 and hip and knee and ankle and foot and hip.Parent and knee.Parent and ankle.Parent then
					local _, c1h = Rig.jointFrame(hip)
					local c0k, c1k = Rig.jointFrame(knee)
					local c0a, c1a = Rig.jointFrame(ankle)
					local hipCF = ltCF * Rig.jointFrame(hip)
					-- where the clip puts the foot (the knee coming up to the chest, the step, the stand)...
					local clipFoot = hipCF * hip.Transform * c1h:Inverse() * c0k * knee.Transform * c1k:Inverse() * c0a * ankle.Transform * c1a:Inverse()
					-- ...lifted just enough that the shoe sits on the top instead of sinking into it, fading in as the toe comes
					-- over the face, so it's the same move with the foot kept out of the top
					local hs = foot.Size * 0.5
					local lowest, toe = math.huge, -math.huge
					for sx = -1, 1, 2 do
						for sy = -1, 1, 2 do
							for sz = -1, 1, 2 do
								local p = clipFoot * Vector3.new(sx * hs.X, sy * hs.Y, sz * hs.Z) + shift
								lowest = math.min(lowest, p.Y)
								toe = math.max(toe, (p - fd.point):Dot(a.dir) + C.ClamberFootIn)
							end
						end
					end
					local over = math.clamp((toe + 0.05) / 0.3, 0, 1)
					over = over * over * (3 - 2 * over)
					local lift = max(0, fd.T + 0.03 - lowest) * over
					local footCF = clipFoot + UP * lift
					-- only once the leg has opened out (stepping up and standing, where the shoe would sink): while the knee is
					-- tucked to the chest the clip's own leg stands, since there the knee could swing to either side of a short
					-- hip-ankle line
					local clipKnee = (hipCF * hip.Transform * c1h:Inverse() * c0k).Position
					local reachNow = ((clipFoot * c1a).Position - hipCF.Position).Magnitude
					local open = math.clamp((reachNow - 0.6) / 0.3, 0, 1)
					local wl = w * open * open * (3 - 2 * open)
					if wl > 0.01 then
						-- the knee keeps to the clip's side of the line (plus a little forward, for a leg that's nearly straight)
						local dH = (footCF * c1a).Position - hipCF.Position
						local fwd = a.right:Cross(dH.Unit)
						local pole = (clipKnee - hipCF.Position) + fwd * 0.3
						local tH, tK, tA = Rig.solveArm(hipCF, hip, knee, ankle, footCF, pole, nil, 0.03, nil, true, math.rad(165))
						hip.Transform = blendT(fd, "h", hip.Transform, tH, wl)
						knee.Transform = blendT(fd, "k", knee.Transform, tK, wl)
						ankle.Transform = blendT(fd, "a", ankle.Transform, tA, wl)
					end
				end
			end
		end
	end

	-- keep the arms out of the thing (after everything else has posed them this frame, the in-crossfade included)
	function V.keepArms()
		local a = active
		if not a then
			return
		end
		local char, _, root, byName = ctx.get()
		if not (char and root and byName) then
			return
		end
		local lt = char:FindFirstChild("LowerTorso")
		local rootJ = lt and lt:FindFirstChild("Root")
		local waist = byName.Waist
		if not (rootJ and waist and waist.Parent) then
			return
		end
		local ltCF = Rig.through(root.CFrame, rootJ)
		local ut = Rig.through(ltCF, waist)
		local shift = root.AssemblyLinearVelocity * (a.stepDt or 0)
		-- keep the arms out of the thing: the clip's arms swing forward at shoulder height as the move starts (and the
		-- body's that close to it), and a planted hand's heel can catch the top - wherever the hand or forearm would be
		-- (once drawn) inside it, move the hand out: up over the top, or back off the face, whichever is nearer (a mix at
		-- the edge, so it never jumps between the two). The arm's own shape is kept - the elbow bends or opens just enough
		-- and the arm swings from the shoulder - rather than re-solved, so nothing in it flicks round
		local M = C.VaultKeepOut
		for _, side in { "Right", "Left" } do
			local sh, el, wr = byName[side .. "Shoulder"], byName[side .. "Elbow"], byName[side .. "Wrist"]
			local hand, lowerArm = char:FindFirstChild(side .. "Hand"), char:FindFirstChild(side .. "LowerArm")
			if sh and el and wr and hand and lowerArm and sh.Parent and el.Parent and wr.Parent then
				local c0s, c1s = Rig.jointFrame(sh)
				local c0e, c1e = Rig.jointFrame(el)
				local c0w, c1w = Rig.jointFrame(wr)
				local shoulderCF = ut * c0s
				for _ = 1, 3 do
					local upperCF = shoulderCF * sh.Transform * c1s:Inverse()
					local elbowCF = upperCF * c0e
					local lowerCF = elbowCF * el.Transform * c1e:Inverse()
					local handCF = lowerCF * c0w * wr.Transform * c1w:Inverse()
					local back, up = 0, 0
					local function check(p)
						p += shift
						local al = (p - a.fp):Dot(a.dir)
						local d2 = a.T + M - p.Y
						if al > -M and al < a.depth + M and d2 > 0 then
							local d1 = al + M
							local K = 0.15
							local dmin = min(d1, d2)
							back = max(back, d1 * clamp(1 + (dmin - d1) / K, 0, 1))
							up = max(up, d2 * clamp(1 + (dmin - d2) / K, 0, 1))
						end
					end
					local hh, lh = hand.Size * 0.5, lowerArm.Size * 0.5
					for sx = -1, 1, 2 do
						for sz = -1, 1, 2 do
							check(handCF * Vector3.new(sx * hh.X, hh.Y, sz * hh.Z))
							check(handCF * Vector3.new(sx * hh.X, -hh.Y, sz * hh.Z))
							check(lowerCF * Vector3.new(sx * lh.X, -lh.Y, sz * lh.Z))
							check(lowerCF * Vector3.new(sx * lh.X, 0, sz * lh.Z))
						end
					end
					local corr = UP * up - a.dir * back
					if corr.Magnitude >= 0.005 then
						nudgeLimb(shoulderCF, sh, el, handCF.Position, handCF.Position + corr)
					else
						-- hand and forearm clear: the upper arm too (its lower half, toward the elbow, can brush the top's
						-- edge as the arm reaches) - the whole arm swings from the shoulder to take the elbow out
						local upper = char:FindFirstChild(side .. "UpperArm")
						if not upper then
							break
						end
						back, up = 0, 0
						local uh = upper.Size * 0.5
						for sx = -1, 1, 2 do
							for sz = -1, 1, 2 do
								check(upperCF * Vector3.new(sx * uh.X, -uh.Y, sz * uh.Z))
								check(upperCF * Vector3.new(sx * uh.X, 0, sz * uh.Z))
							end
						end
						corr = UP * up - a.dir * back
						if corr.Magnitude < 0.005 then
							break
						end
						nudgeLimb(shoulderCF, sh, el, elbowCF.Position, elbowCF.Position + corr)
					end
				end
			end
		end
	end

	-- every frame: give the jump back once the press that started a move is let go
	function V.tick(now)
		if lock then
			local _, humanoid = ctx.get()
			if lock.hum ~= humanoid or not lock.hum.Parent then
				lock = nil
			elseif not active and (not MoveInput.jumpHeld() or now - lock.since > C.VaultJumpLockMax) then
				lock.hum.Jump = false
				lock.hum:SetStateEnabled(HS.Jumping, true)
				lock = nil
			end
		end
	end

	function V.cancel()
		finish(false)
	end

	-- testing: the plan for a jump press right now (nil = there's nothing to vault / clamber)
	function V.peek()
		local char, humanoid, root = ctx.get()
		if not (char and humanoid and root) then
			return nil
		end
		local md = humanoid.MoveDirection
		local dir = if md.Magnitude > 0.2 then flat(md) else flat(root.CFrame.LookVector)
		local v = root.AssemblyLinearVelocity
		local speed = Vector3.new(v.X, 0, v.Z).Magnitude
		return dir and scan(root, humanoid, dir, speed, C.ClamberHeight, C.VaultReach + speed * C.VaultReachPerSpeed)
	end

	return V
end

return Vault
