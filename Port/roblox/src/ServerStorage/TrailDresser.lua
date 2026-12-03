-- TRAIL DRESSER (edit-time only): fills the jungle valley (ServerStorage.TrailData / TrailBuilder) with the Blender
-- prop kits. Each layer is data: which kit, how many, how far from the trail, how steep the ground may be, its size
-- range, and its footprint (nothing else is placed inside it, so no plant sits on a log or a rock). Big and solid things
-- go first, plants last. Everything stands on the terrain itself, upright (rocks and logs follow the slope).
--   local D = require(game.ServerStorage.TrailDresser)
--   D.run(ctx, D.Layers, "Trees")  -- one layer group per call, so Studio never freezes
local D = {}

D.Layers = {
	Trees = {
		{ Kit = "AncientTree", Folder = "Ancient", Count = 8, MinD = 17, MaxD = 70, Slope = 0.45, Scale = { 0.8, 1.05 }, Foot = 10, Space = 34, Solid = true },
		{ Kit = "TreeA", Folder = "Trees", Count = 85, MinD = 11, MaxD = 130, Slope = 0.8, Scale = { 0.8, 1.25 }, Foot = 4, Space = 15, Solid = true },
		{ Kit = "PalmB", Folder = "Trees", Count = 60, MinD = 8, MaxD = 120, Slope = 0.85, Scale = { 0.7, 1.1 }, Foot = 2.5, Space = 10, Solid = true },
	},
	Stone = {
		{ Kit = "RuinWallBroken", Folder = "Ruins", Count = 12, MinD = 8, MaxD = 34, Slope = 0.35, Scale = { 0.9, 1.25 }, Foot = 6.5, Space = 12, Solid = true, Near = "Upper" },
		{ Kit = "Monolith", Folder = "Ruins", Count = 5, MinD = 8, MaxD = 30, Slope = 0.3, Scale = { 0.9, 1.3 }, Foot = 4, Space = 14, Solid = true, Near = "Upper" },
		{ Kit = "ColumnRoots", Folder = "Ruins", Count = 4, MinD = 10, MaxD = 34, Slope = 0.3, Scale = { 0.9, 1.1 }, Foot = 4, Space = 16, Solid = true, Near = "Upper" },
		{ Kit = "RubblePile", Folder = "Ruins", Count = 10, MinD = 6, MaxD = 34, Slope = 0.4, Scale = { 0.8, 1.3 }, Foot = 4, Space = 8, Solid = true, Tilt = true },
		{ Kit = "BoulderA", Folder = "Rocks", Count = 12, MinD = 9, MaxD = 60, Slope = 0.6, Scale = { 0.45, 0.9 }, Foot = 5.5, Space = 12, Solid = true, Tilt = true },
		{ Kit = "LogMossy", Folder = "Clutter", Count = 16, MinD = 7, MaxD = 50, Slope = 0.35, Scale = { 1.2, 1.9 }, Foot = 7, Space = 12, Solid = true, Tilt = true },
		{ Kit = "RockCluster", Folder = "Clutter", Count = 45, MinD = 4.5, MaxD = 70, Slope = 0.9, Scale = { 0.9, 1.8 }, Foot = 2.2, Space = 5, Solid = true, Tilt = true },
		{ Kit = "RootTangle", Folder = "Clutter", Count = 22, MinD = 5, MaxD = 40, Slope = 0.5, Scale = { 0.9, 1.4 }, Foot = 0, Space = 7, Tilt = true },
	},
	Plants = {
		{ Kit = "BroadleafR", Folder = "Plants", Count = 75, MinD = 4.5, MaxD = 70, Slope = 0.9, Scale = { 0.8, 1.3 }, Foot = 0, Space = 3.5, Clump = 0.0 },
		{ Kit = "PalmSmall", Folder = "Clutter", Count = 40, MinD = 5, MaxD = 60, Slope = 0.9, Scale = { 0.9, 1.6 }, Foot = 0, Space = 3, Clump = 0.0 },
		{ Kit = "FlowerBush", Folder = "Clutter", Count = 40, MinD = 4, MaxD = 50, Slope = 0.8, Scale = { 0.8, 1.3 }, Foot = 0, Space = 2.5, Clump = 0.15 },
		{ Kit = "FernA", Folder = "Plants", Count = 55, MinD = 4, MaxD = 70, Slope = 1.0, Scale = { 0.8, 1.3 }, Foot = 0, Space = 2.5, Clump = 0.1 },
		{ Kit = "FernR", Folder = "Plants", Count = 170, MinD = 3.6, MaxD = 80, Slope = 1.0, Scale = { 0.8, 1.35 }, Foot = 0, Space = 2.2, Clump = 0.05 },
		{ Kit = "GrassR", Folder = "Plants", Count = 360, MinD = 3.2, MaxD = 80, Slope = 0.95, Scale = { 0.75, 1.25 }, Foot = 0, Space = 1.6, Clump = -0.05 },
	},
}

local function smooth(t: number): number
	t = math.clamp(t, 0, 1)
	return t * t * (3 - 2 * t)
end

-- places where nothing goes (the climb, the fallen tree, the temple and its stairs, the view from the ridge)
function D.blocked(ctx, x: number, z: number, layer): boolean
	local T = ctx.T
	local W = T.Wall
	if x > W.FaceX - (if layer.Solid then 12 else 3) and x < W.FaceX + 18 and z > W.Z0 - 6 and z < W.Z1 + 6 then return true end
	-- the temple, its stairs and the walk up to them
	if x > 4905 and x < 4996 and z > -32 and z < 44 then return true end
	-- the fallen tree
	local ft = workspace.Jungle.Route:FindFirstChild("FallenTree")
	local trunk = ft and ft:FindFirstChild("FallenTrunk")
	if trunk then
		local lp = trunk.CFrame:PointToObjectSpace(Vector3.new(x, trunk.Position.Y, z))
		if math.abs(lp.X) < trunk.Size.X / 2 + (if layer.Solid then 6 else 1.5) and math.abs(lp.Z) < trunk.Size.Z / 2 + 2 then return true end
	end
	-- the ridge's view of the temple: no tall things in the way
	if layer.Kit == "TreeA" or layer.Kit == "PalmB" or layer.Kit == "AncientTree" or layer.Kit == "Monolith" or layer.Kit == "ColumnRoots" then
		local a, b = Vector3.new(4818, 0, 82), Vector3.new(4963, 0, 6)
		local ab = b - a
		local t = math.clamp((Vector3.new(x, 0, z) - a):Dot(ab) / ab:Dot(ab), 0, 1)
		local q = (a + ab * t - Vector3.new(x, 0, z)).Magnitude
		if t > 0.04 and t < 0.8 and q < (if layer.Kit == "AncientTree" then 40 else 22) then return true end
	end
	return false
end

function D.run(ctx, layers, group: string, seed: number?)
	local TB = ctx.TB
	local T = ctx.T
	local R = T.Region
	local rng = Random.new(seed or (#group * 7919))
	local PK = ctx.PK
	ctx.placed = ctx.placed or {}
	local placed = ctx.placed
	local rp = RaycastParams.new()
	rp.FilterType = Enum.RaycastFilterType.Include
	rp.FilterDescendantsInstances = { workspace.Terrain }
	rp.IgnoreWater = false
	local made = {}
	for _, layer in layers[group] do
		local folder = workspace.Jungle.Props:FindFirstChild(layer.Folder)
		local n, tries = 0, 0
		while n < layer.Count and tries < layer.Count * 60 do
			tries += 1
			local x = rng:NextNumber(math.max(R.Min.X + 6, 4380), R.Max.X - 6)
			local z = rng:NextNumber(R.Min.Z + 6, R.Max.Z - 6)
			if x < 4440 and math.abs(z) < 60 and x < 4400 then continue end
			local lower = x < TB.divide(T, z)
			local curve = if layer.Near == "Upper" then ctx.U elseif lower then ctx.L else ctx.U
			if layer.Near == "Upper" and lower then continue end
			local d = TB.nearest(curve, x, z)
			-- old canyon stretch: its own trail is the line z = -3
			if x < 4440 then d = math.min(d, math.abs(z + 3)) end
			if d < layer.MinD or d > layer.MaxD then continue end
			-- plants thin out away from the trail, and gather in patches
			if layer.Clump then
				local patch = TB.fbm(x / 24, z / 24, #layer.Kit * 13)
				if patch < layer.Clump then continue end
				if rng:NextNumber() > 1.15 - smooth((d - 20) / 60) then continue end
			end
			if D.blocked(ctx, x, z, layer) then continue end
			local hit = workspace:Raycast(Vector3.new(x, 140, z), Vector3.new(0, -200, 0), rp)
			if not hit or hit.Material == Enum.Material.Water then continue end
			if hit.Normal.Y < math.cos(math.atan(layer.Slope)) then continue end
			local s = rng:NextNumber(layer.Scale[1], layer.Scale[2])
			-- room for it: its footprint clear of everything already there, and of its own kind by Space
			local ok = true
			local foot = layer.Foot * s
			for _, o in placed do
				local dist = math.sqrt((o.x - x) ^ 2 + (o.z - z) ^ 2)
				if o.kit == layer.Kit and dist < layer.Space then ok = false break end
				if dist < foot + o.foot or (not layer.Solid and dist < o.foot) then ok = false break end
				if layer.Solid and o.solid and dist < (foot + o.foot) * 1.1 + 1 then ok = false break end
			end
			if not ok then continue end
			-- stand it on the lowest ground under its footprint (no roots hanging in the air on a slope)
			local y = hit.Position.Y
			if layer.Solid and layer.Foot > 3 then
				for k = 0, 3 do
					local a = k * math.pi / 2
					local h2 = workspace:Raycast(Vector3.new(x + math.cos(a) * foot * 0.6, 140, z + math.sin(a) * foot * 0.6), Vector3.new(0, -200, 0), rp)
					if h2 then y = math.min(y, h2.Position.Y) end
				end
			end
			local yaw = CFrame.Angles(0, rng:NextNumber(0, math.pi * 2), 0)
			local cf
			if layer.Tilt then
				local up = hit.Normal
				local fwd = (yaw.LookVector - up * yaw.LookVector:Dot(up)).Unit
				cf = CFrame.lookAt(Vector3.new(x, y, z), Vector3.new(x, y, z) + fwd, up)
			else
				cf = CFrame.new(x, y, z) * yaw
			end
			local m = PK.place(layer.Kit, cf, s, folder)
			-- never left floating: place() settles it on the ground; a spot where it can't stand without floating is skipped
			if PK.settle(m) == "unfit" then
				m:Destroy()
				continue
			end
			table.insert(placed, { x = x, z = z, foot = foot, kit = layer.Kit, solid = layer.Solid == true })
			n += 1
			if n % 20 == 0 then task.wait() end
		end
		table.insert(made, layer.Kit .. " " .. n .. "/" .. layer.Count)
	end
	return table.concat(made, ", ")
end

return D
