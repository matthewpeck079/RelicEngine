--!strict
-- FOLIAGE: ferns, tall grass and broad leaves bend away from anyone walking through them, then spring back with a
-- little wobble, and every blade sways in the breeze on its own beat. Purely visual, so it runs on each player's own
-- machine.
--
-- The plants are the rigged Blender kits (Shared.PropKit: FernR, GrassR, BroadleafR), tagged Foliage. Every frond /
-- blade group is two bones (base -> mid, mid -> tip). A body near a frond bends its base bone away and down, and the
-- tip bone bends a bit more so the frond curves. Each frond is a damped spring, so it overshoots and settles.
--
-- Wind: each blade leans downwind and back with its own phase and speed, plus a quick flutter, and the tip bends more
-- than the base, so a clump ripples instead of rocking as one piece. The clump itself only leans a little.
--
-- Cheap by design: plants beyond GameSettings.Foliage.ActiveRange don't move at all; between BladeSwayRange and
-- ActiveRange only the clump sways (one bone); further than FullRateRange they update every other frame.
local CollectionService = game:GetService("CollectionService")
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local RunService = game:GetService("RunService")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local PropKit = require(Shared:WaitForChild("PropKit"))
local S = require(ReplicatedStorage:WaitForChild("GameSettings")).Foliage

local CELL = 32
local DOWN = Vector3.new(0, -1, 0)

type Limb = {
	a: Bone,
	b: Bone?,
	restA: CFrame,
	restB: CFrame?,
	base: Vector3,
	tip: Vector3,
	x: Vector3, -- bend from bodies, as a rotation vector (axis * radians), world space
	v: Vector3,
	windAxis: Vector3, -- turning about this leans the blade downwind
	phase: number, -- this blade's own place in the gusts
	rate: number, -- and its own speed
}
type Plant = {
	model: Model,
	root: Bone,
	restRoot: CFrame,
	base: Vector3,
	radius: number,
	height: number,
	reach: number,
	bend: number,
	limbs: { Limb },
	awake: boolean,
	blades: boolean, -- its blades are swaying one by one (in BladeSwayRange)
	phase: number,
	cell: Vector2int16,
}

local plants: { [Model]: Plant } = {}
local grid: { [number]: { [Model]: Plant } } = {}
local active: { Plant } = {}

local wind = S.WindDirection.Unit

local function key(c: Vector2int16): number
	return c.X * 65536 + c.Y
end

local function cellOf(p: Vector3): Vector2int16
	return Vector2int16.new(math.floor(p.X / CELL), math.floor(p.Z / CELL))
end

local function flat(v: Vector3): Vector3
	return Vector3.new(v.X, 0, v.Z)
end

-- a repeatable 0..1 from a position (so a blade keeps its own phase every time it streams in)
local function hash01(p: Vector3, salt: number): number
	local h = math.sin(p.X * 12.9898 + p.Y * 78.233 + p.Z * 37.719 + salt * 4.1) * 43758.5453
	return h - math.floor(h)
end

local function add(model: Instance)
	if not model:IsA("Model") or plants[model] then
		return
	end
	local part = model:FindFirstChildWhichIsA("MeshPart")
	local root = part and part:FindFirstChild("Root")
	if not (part and root and root:IsA("Bone")) then
		return
	end
	local kit = PropKit.Kits[model:GetAttribute(Names.Attr.Kit) :: string]
	local fol = kit and kit.Foliage or { Reach = 3, Bend = 1 }
	local scale = model:GetScale()
	root.Transform = CFrame.identity
	local base = root.WorldPosition
	local limbs: { Limb } = {}
	local radius, height = 1, 1
	for i, a in root:GetChildren() do
		if not a:IsA("Bone") then
			continue
		end
		a.Transform = CFrame.identity
		local b = a:FindFirstChildWhichIsA("Bone")
		if b then
			b.Transform = CFrame.identity
		end
		local pa = a.WorldPosition
		local pb = if b then b.WorldPosition else pa + Vector3.new(0, 1, 0)
		local tip = pb + (pb - pa) -- the b bone is as long as the a bone
		radius = math.max(radius, flat(tip - base).Magnitude, flat(pb - base).Magnitude)
		height = math.max(height, tip.Y - base.Y, pb.Y - base.Y)
		local r = tip - pa
		local wa = r:Cross(wind)
		if wa.Magnitude < 1e-3 then
			wa = Vector3.yAxis:Cross(wind)
		end
		table.insert(limbs, {
			a = a,
			b = b,
			restA = a.WorldCFrame,
			restB = if b then b.WorldCFrame else nil,
			base = pa,
			tip = tip,
			x = Vector3.zero,
			v = Vector3.zero,
			windAxis = wa.Unit,
			phase = hash01(tip, i) * 2 * math.pi,
			rate = 0.75 + 0.55 * hash01(pa, i + 7),
		})
	end
	local c = cellOf(base)
	local p: Plant = {
		model = model,
		root = root,
		restRoot = root.WorldCFrame,
		base = base,
		radius = radius,
		height = height,
		reach = fol.Reach * scale,
		bend = fol.Bend,
		limbs = limbs,
		awake = false,
		blades = false,
		phase = (base.X * 0.37 + base.Z * 0.61) % (2 * math.pi),
		cell = c,
	}
	plants[model] = p
	local k = key(c)
	grid[k] = grid[k] or {}
	grid[k][model] = p
end

local function remove(model: Instance)
	local p = plants[model :: Model]
	if not p then
		return
	end
	plants[model :: Model] = nil
	local g = grid[key(p.cell)]
	if g then
		g[model :: Model] = nil
	end
end

local function tryAdd(model: Instance)
	add(model)
	if not plants[model :: Model] then
		-- streamed in a moment before its bones: try again shortly
		task.delay(0.5, add, model)
	end
end

for _, m in CollectionService:GetTagged(Names.Tag.Foliage) do
	tryAdd(m)
end
CollectionService:GetInstanceAddedSignal(Names.Tag.Foliage):Connect(tryAdd)
CollectionService:GetInstanceRemovedSignal(Names.Tag.Foliage):Connect(remove)

-- who pushes plants: every character near the camera (players, and NPCs tagged Target)
local pushers: { Vector3 } = {}
local function gatherPushers(cam: Vector3)
	table.clear(pushers)
	local function consider(char: Instance?)
		if not char then
			return
		end
		local hrp = char:FindFirstChild("HumanoidRootPart")
		local hum = char:FindFirstChildOfClass("Humanoid")
		if hrp and hrp:IsA("BasePart") and hum and (hrp.Position - cam).Magnitude < S.ActiveRange + 10 then
			-- the feet: plants are pushed from the ground up
			table.insert(pushers, hrp.Position - Vector3.new(0, hum.HipHeight + hrp.Size.Y / 2, 0))
		end
	end
	for _, pl in Players:GetPlayers() do
		consider(pl.Character)
	end
	for _, t in CollectionService:GetTagged(Names.Tag.Target) do
		consider(t)
	end
end

local lastScan = -1
local function scan(cam: Vector3)
	table.clear(active)
	local c = cellOf(cam)
	local n = math.ceil(S.ActiveRange / CELL)
	local r2 = S.ActiveRange * S.ActiveRange
	for i = -n, n do
		for j = -n, n do
			local g = grid[key(Vector2int16.new(c.X + i, c.Y + j))]
			if g then
				for _, p in g do
					local d = p.base - cam
					if d.X * d.X + d.Z * d.Z < r2 then
						table.insert(active, p)
					end
				end
			end
		end
	end
end

-- closest point to q on segment a-b, flattened (plants are pushed sideways)
local function closest(q: Vector3, a: Vector3, b: Vector3): Vector3
	local ab = flat(b - a)
	local len2 = ab:Dot(ab)
	if len2 < 1e-6 then
		return a
	end
	local t = math.clamp(flat(q - a):Dot(ab) / len2, 0, 1)
	return a + (b - a) * t
end

local function pose(L: Limb, rot: Vector3)
	local ang = rot.Magnitude
	if ang > 1e-5 then
		local axis = rot / ang
		L.a.Transform = CFrame.fromAxisAngle(L.restA:VectorToObjectSpace(axis), ang)
		if L.b and L.restB then
			L.b.Transform = CFrame.fromAxisAngle(L.restB:VectorToObjectSpace(axis), ang * S.TipBend)
		end
	else
		L.a.Transform = CFrame.identity
		if L.b then
			L.b.Transform = CFrame.identity
		end
	end
end

local frame = 0

RunService.RenderStepped:Connect(function(dt: number)
	dt = math.min(dt, 1 / 20)
	frame += 1
	local camera = workspace.CurrentCamera
	if not camera then
		return
	end
	local cam = camera.CFrame.Position
	local now = os.clock()
	if now - lastScan > 0.25 then
		lastScan = now
		scan(cam)
	end
	gatherPushers(cam)

	local maxBend = math.rad(S.MaxBend)
	local windBend = math.rad(S.WindBend) * S.RootSway
	local bladeSway = math.rad(S.BladeSway)
	local flutter = S.BladeFlutter
	local w = 2 * math.pi * S.WindSpeed
	local full2 = S.FullRateRange * S.FullRateRange
	local blade2 = S.BladeSwayRange * S.BladeSwayRange
	local swayAxis = Vector3.yAxis:Cross(wind)

	for _, p in active do
		if not p.model.Parent then
			continue
		end
		-- is anyone close enough to touch it?
		local near = false
		for _, q in pushers do
			local d = flat(q - p.base).Magnitude
			if d < p.radius + p.reach and q.Y > p.base.Y - 2 and q.Y < p.base.Y + S.PushHeight + p.height then
				near = true
				break
			end
		end

		local dc = p.base - cam
		local d2 = dc.X * dc.X + dc.Z * dc.Z
		if d2 > full2 and not near and not p.awake and (frame % 2 == 1) then
			continue -- distant idle plants move at half rate
		end

		-- gusts: slow swells through the whole clump, different for every clump
		local gust = 0.6 + 0.4 * math.sin(now * 0.37 + p.phase * 0.5)
		p.root.Transform = CFrame.fromAxisAngle(p.restRoot:VectorToObjectSpace(swayAxis), windBend * gust * math.sin(now * w + p.phase))

		local blades = d2 < blade2
		local moving = near or p.awake
		if not blades and not moving then
			if p.blades then
				-- just left blade range: settle every blade back to upright once
				for _, L in p.limbs do
					pose(L, Vector3.zero)
				end
				p.blades = false
			end
			continue
		end
		p.blades = blades

		local settled = true
		for _, L in p.limbs do
			-- bodies: each frond a damped spring towards being pushed away from the nearest one
			if moving then
				local target = Vector3.zero
				if near then
					local best = 0
					local push = Vector3.zero
					for _, q in pushers do
						if q.Y < p.base.Y - 2 or q.Y > p.base.Y + S.PushHeight + p.height then
							continue
						end
						local c = closest(q, L.base, L.tip)
						local off = flat(c - q)
						local dist = off.Magnitude
						if dist < p.reach then
							local s = 1 - dist / p.reach
							s = s * s * (3 - 2 * s)
							if s > best then
								best = s
								-- away from the body, and down (stepped on / brushed under)
								local away = if dist > 1e-3 then off / dist else flat(L.tip - L.base).Unit
								push = away + DOWN * 0.6
							end
						end
					end
					if best > 0 then
						local axis = (L.tip - L.base):Cross(push)
						if axis.Magnitude > 1e-4 then
							target = axis.Unit * (maxBend * p.bend * best)
						end
					end
				end
				L.v += ((target - L.x) * S.Stiffness - L.v * S.Damping) * dt
				L.x += L.v * dt
				if L.x.Magnitude > 1e-4 or L.v.Magnitude > 1e-3 or target ~= Vector3.zero then
					settled = false
				end
			end
			-- wind: this blade on its own beat, leaning downwind and back, with a quick flutter on top
			local sway = 0
			if blades then
				local t = now * w * L.rate + L.phase
				sway = bladeSway * gust * (0.55 + 0.45 * math.sin(t) + flutter * math.sin(t * 2.7 + L.phase * 1.3))
			end
			pose(L, L.x + L.windAxis * sway)
		end
		if moving and settled and not near then
			for _, L in p.limbs do
				L.x, L.v = Vector3.zero, Vector3.zero
			end
			p.awake = false
		elseif moving then
			p.awake = true
		end
	end
end)
