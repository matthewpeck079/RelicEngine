-- TRAIL BUILDER (edit-time only): turns ServerStorage.TrailData into terrain - the winding valley from the courtyard
-- to the temple. Run from the command bar (or a plugin), in steps so Studio never freezes:
--   local TB = require(game.ServerStorage.TrailBuilder)
--   local ctx = TB.prepare(require(game.ServerStorage.TrailData))  -- samples the old canyon edge, builds the curves
--   TB.heights(ctx)                                                 -- the ground height of every 4-stud column
--   TB.write(ctx)                                                   -- writes the terrain (ground, mud path, creek water)
-- Ground height comes from the trail: flat and muddy on the trail, rolling forest floor beside it, rising into hills
-- further out. West of TrailData.Divide the ground follows the lower trail, east of it the upper one, so between them
-- stands the escarpment. Beats pinch the valley in, the creek cuts its own little valley, the clearing is flat.
local TB = {}
local CELL = 4

-- Roblox's smooth terrain puts a column's surface half a voxel above (bottom + occupancy x size), so occupancies
-- are worked out from the wanted height less this
local SURFACE = CELL / 2
-- (a water voxel's surface has no such lift: liquid occupancy is simply the filled fraction from its bottom)

local function smooth(t: number): number
	t = math.clamp(t, 0, 1)
	return t * t * (3 - 2 * t)
end
local function lerp(a: number, b: number, t: number): number
	return a + (b - a) * t
end
local function fbm(x: number, z: number, seed: number): number
	local s, a, f = 0, 1, 1
	for i = 1, 4 do
		s += math.noise(x * f, z * f, seed + i * 7.31) * a
		a *= 0.5
		f *= 2.03
	end
	return s
end
TB.fbm = fbm
TB.smooth = smooth

-- points every `step` studs along a Catmull-Rom curve through pts (y = ground height on the trail)
function TB.curve(pts: { Vector3 }, step: number): { Vector3 }
	local out = {}
	local n = #pts
	for i = 1, n - 1 do
		local p0, p1, p2, p3 = pts[math.max(1, i - 1)], pts[i], pts[i + 1], pts[math.min(n, i + 2)]
		local len = (Vector3.new(p2.X, 0, p2.Z) - Vector3.new(p1.X, 0, p1.Z)).Magnitude
		local k = math.max(2, math.ceil(len / step))
		for j = 0, k - 1 do
			local t = j / k
			local t2, t3 = t * t, t * t * t
			table.insert(out, 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
		end
	end
	table.insert(out, pts[n])
	return out
end

-- nearest distance to a curve, and the trail height there (blended between nearby legs, so a hillside between two
-- legs of a switchback is a slope, not a step)
local function query(S: { Vector3 }, x: number, z: number): (number, number, Vector3)
	local dmin, imin = math.huge, 1
	local dd = table.create(#S, 0)
	for i, p in S do
		local dx, dz = p.X - x, p.Z - z
		local d = math.sqrt(dx * dx + dz * dz)
		dd[i] = d
		if d < dmin then dmin, imin = d, i end
	end
	local sw, sy, lim = 0, 0, dmin + 36
	for i, p in S do
		local d = dd[i]
		if d < lim then
			local w = math.exp(-(d - dmin) / 6)
			sw += w
			sy += w * p.Y
		end
	end
	return dmin, sy / sw, S[imin]
end
TB.query = query

local function nearest(S: { Vector3 }, x: number, z: number): number
	local dmin = math.huge
	for _, p in S do
		local dx, dz = p.X - x, p.Z - z
		local d = dx * dx + dz * dz
		if d < dmin then dmin = d end
	end
	return math.sqrt(dmin)
end
TB.nearest = nearest

function TB.prepare(T)
	local R = T.Region
	local ctx = {
		T = T,
		L = TB.curve(T.Lower, 1.5),
		U = TB.curve(T.Upper, 1.5),
		C = TB.curve(T.Creek.Points, 1.5),
		nx = math.floor((R.Max.X - R.Min.X) / CELL),
		nz = math.floor((R.Max.Z - R.Min.Z) / CELL),
		ny = math.floor((R.Max.Y - R.Min.Y) / CELL),
		old = {},
	}
	-- the old canyon's ground in the blend strip (kept west of BlendFrom, faded out by BlendTo)
	local rp = RaycastParams.new()
	rp.FilterType = Enum.RaycastFilterType.Include
	rp.FilterDescendantsInstances = { workspace.Terrain }
	for ix = 0, ctx.nx - 1 do
		local x = R.Min.X + CELL * ix + CELL / 2
		if x > T.BlendTo then break end
		ctx.old[ix] = {}
		for iz = 0, ctx.nz - 1 do
			local z = R.Min.Z + CELL * iz + CELL / 2
			local hit = workspace:Raycast(Vector3.new(x, R.Max.Y + 60, z), Vector3.new(0, -(R.Max.Y - R.Min.Y + 120), 0), rp)
			ctx.old[ix][iz] = hit and hit.Position.Y or false
		end
	end
	return ctx
end

function TB.divide(T, z: number): number
	local w = T.Wall
	local mid = (w.Z0 + w.Z1) / 2
	local off = math.abs(z - mid) - (w.Z1 - w.Z0) / 2
	if off <= 0 then return T.Divide end
	return T.Divide + 7 * fbm(z / 45, 0.5, 5) * smooth(off / 20)
end

-- ground height and what kind of ground it is, at one point
function TB.ground(ctx, x: number, z: number)
	local T = ctx.T
	local lower = x < TB.divide(T, z)
	local d, yt, near = query(if lower then ctx.L else ctx.U, x, z)
	local n1 = fbm(x / 58, z / 58, 11)
	local n2 = fbm(x / 13, z / 13, 37)
	local h
	if d < 3.5 then
		h = yt - 0.35 + 0.12 * n2
	elseif d < 10 then
		h = yt - 0.35 + smooth((d - 3.5) / 6.5) * (0.95 + 0.5 * n2)
	else
		-- rolling forest floor beside the trail, then hills (about 40 degrees at most, so they can be walked
		-- partway up but not over), with mounds and hollows all through it
		local rise = (d - 10) * 0.12 + math.max(0, d - 38) ^ 1.22 * 0.3
		h = yt + 0.6 + rise + (n1 * 7 + n2 * 1.1) * math.min(1, (d - 10) / 26)
	end
	for _, b in T.Beats do
		local q = (Vector3.new(near.X, 0, near.Z) - Vector3.new(b.At.X, 0, b.At.Z)).Magnitude
		if q < b.Span and d > b.Width then
			h += smooth(1 - q / b.Span) * (d - b.Width) * b.Steep
		end
	end
	local K = T.Creek
	local dc = nearest(ctx.C, x, z)
	if dc < 46 then
		local valley = K.Level + 0.55 + math.max(0, dc - K.Half) * 0.42 + n1 * 1.5 * smooth((dc - K.Half) / 20)
		h = math.min(h, lerp(h, valley, smooth((46 - dc) / 16)))
		if dc < K.Half then
			-- the bed: deep enough that the voxel the water sits in holds no ground at all (this place's terrain keeps
			-- water and ground in separate voxels, so water in a voxel with any ground in it would just vanish)
			h = math.min(h, K.Level - 1.75 - 0.25 * (1 - (dc / K.Half) ^ 2) + 0.05 * n2)
		elseif dc < K.Half + 4 then
			h = math.min(h, K.Level + (dc - K.Half) * 0.3 + 0.05)
		end
	end
	local C = T.Clearing
	local r = (Vector3.new(x, 0, z) - Vector3.new(C.Center.X, 0, C.Center.Z)).Magnitude
	if r < C.Edge then
		h = lerp(h, C.Center.Y + 0.25 * n2, smooth((C.Edge - r) / (C.Edge - C.Flat)))
	end
	for _, M in T.Mounds or {} do
		local rm = (Vector3.new(x, 0, z) - Vector3.new(M.Center.X, 0, M.Center.Z)).Magnitude
		if rm < M.Edge then
			h = math.max(h, lerp(h, M.Center.Y + 1.2 * n1, smooth((M.Edge - rm) / (M.Edge - M.Flat))))
		end
	end
	local R = T.Region
	local e = math.min(R.Max.X - x, z - R.Min.Z, R.Max.Z - z)
	if e < 44 then
		h = lerp(h, math.max(h, 58 + n1 * 8), smooth(1 - e / 44))
	end
	return h, d, dc, r
end

function TB.heights(ctx)
	local T = ctx.T
	local R = T.Region
	ctx.H, ctx.D, ctx.DC, ctx.RC = {}, {}, {}, {}
	for ix = 0, ctx.nx - 1 do
		local x = R.Min.X + CELL * ix + CELL / 2
		local H, D, DC, RC = {}, {}, {}, {}
		local t = smooth((x - T.BlendFrom) / (T.BlendTo - T.BlendFrom))
		for iz = 0, ctx.nz - 1 do
			local z = R.Min.Z + CELL * iz + CELL / 2
			local h, d, dc, r = TB.ground(ctx, x, z)
			local old = ctx.old[ix] and ctx.old[ix][iz]
			-- the old canyon only lives on beside the trail: on and near the trail the new ground always wins, so the
			-- canyon's old dead-end wall can never stand across the way on
			if old then h = lerp(old, h, math.max(t, 1 - smooth((d - 10) / 14))) end
			H[iz] = math.clamp(h, R.Min.Y + 2, 60 + 6 * fbm(x / 70, z / 70, 3))
			D[iz], DC[iz], RC[iz] = d, dc, r
		end
		ctx.H[ix], ctx.D[ix], ctx.DC[ix], ctx.RC[ix] = H, D, DC, RC
		if ix % 8 == 7 then task.wait() end
	end
end

function TB.material(ctx, ix: number, iz: number)
	local T = ctx.T
	local R = T.Region
	local H = ctx.H
	local h = H[ix][iz]
	local hx0 = (H[ix - 1] or H[ix])[iz]
	local hx1 = (H[ix + 1] or H[ix])[iz]
	local hz0 = H[ix][iz - 1] or h
	local hz1 = H[ix][iz + 1] or h
	local g = math.sqrt(((hx1 - hx0) / (2 * CELL)) ^ 2 + ((hz1 - hz0) / (2 * CELL)) ^ 2)
	local x = R.Min.X + CELL * ix + CELL / 2
	local z = R.Min.Z + CELL * iz + CELL / 2
	local d, dc, r = ctx.D[ix][iz], ctx.DC[ix][iz], ctx.RC[ix][iz]
	local n2 = fbm(x / 13, z / 13, 37)
	local n3 = fbm(x / 30, z / 30, 71)
	local water = dc < T.Creek.Half and h < T.Creek.Level - 1.6
	local top
	if water then
		top = if n2 > 0.1 then Enum.Material.Mud else Enum.Material.Pebble
	elseif g > 1.45 or (g > 0.8 and fbm(x / 22, z / 22, 91) > 0.38) then
		top = Enum.Material.Rock -- cliffs, and the odd outcrop on a steep bank
	elseif r < T.Clearing.Flat - 6 then
		top = if n3 > 0.18 then Enum.Material.Ground elseif n2 > 0.3 then Enum.Material.Mud else Enum.Material.LeafyGrass
	elseif d < 2.8 + 0.9 * n2 then
		top = Enum.Material.Mud
	elseif d < 4.2 + 0.8 * n2 or (g > 1.2 and n3 < 0) then
		top = Enum.Material.Ground
	elseif d < 20 or n3 > 0.12 then
		top = Enum.Material.LeafyGrass
	else
		top = Enum.Material.Grass
	end
	return h, top, g, water
end

function TB.write(ctx, fromX: number?, toX: number?)
	local T = ctx.T
	local R = T.Region
	local SLAB = 8
	local a = fromX or 0
	local b = toX or ctx.nx - 1
	for s0 = a, b, SLAB do
		local s1 = math.min(b, s0 + SLAB - 1)
		local mats, occ, liq = {}, {}, {}
		for ix = s0, s1 do
			local mx, ox, lx = {}, {}, {}
			for iy = 0, ctx.ny - 1 do
				mx[iy + 1], ox[iy + 1], lx[iy + 1] = {}, {}, {}
			end
			for iz = 0, ctx.nz - 1 do
				local h, top, g, water = TB.material(ctx, ix, iz)
				local deep = if g > 1.45 then Enum.Material.Rock else Enum.Material.Ground
				for iy = 0, ctx.ny - 1 do
					local y0 = R.Min.Y + CELL * iy
					local o = math.clamp((h - SURFACE - y0) / CELL, 0, 1)
					if water and y0 < T.Creek.Level and y0 + CELL > T.Creek.Level then o = 0 end
					mx[iy + 1][iz + 1] = if o <= 0 then Enum.Material.Air elseif y0 + CELL * 2 >= h then top else deep
					ox[iy + 1][iz + 1] = o
					lx[iy + 1][iz + 1] = if water and y0 < T.Creek.Level then math.clamp((T.Creek.Level - y0) / CELL, 0, 1) else 0
				end
			end
			mats[ix - s0 + 1], occ[ix - s0 + 1], liq[ix - s0 + 1] = mx, ox, lx
		end
		local region = Region3.new(
			Vector3.new(R.Min.X + CELL * s0, R.Min.Y, R.Min.Z),
			Vector3.new(R.Min.X + CELL * (s1 + 1), R.Min.Y + CELL * ctx.ny, R.Min.Z + CELL * ctx.nz)
		)
		workspace.Terrain:WriteVoxelChannels(region, CELL, {
			SolidMaterial = mats,
			SolidOccupancy = occ,
			LiquidOccupancy = liq,
		})
		task.wait()
	end
end

-- digs out T.Carve boxes and the light shafts (run after write: writing the terrain fills them back in)
function TB.carve(T)
	local t = workspace.Terrain
	for _, b in T.Carve or {} do
		t:FillBlock(CFrame.new((b.Min + b.Max) / 2), b.Max - b.Min, Enum.Material.Air)
	end
	for _, s in T.Shafts or {} do
		t:FillBlock(CFrame.new(s.X, 50, s.Z), Vector3.new(8.2, 96, 8.2), Enum.Material.Air) -- up through the hill to the sky
	end
end

-- ground height of the built terrain under a point (for placing things), nil over a hole
function TB.groundAt(x: number, z: number, top: number?): (number?, Vector3?, Enum.Material?)
	local rp = RaycastParams.new()
	rp.FilterType = Enum.RaycastFilterType.Include
	rp.FilterDescendantsInstances = { workspace.Terrain }
	local hit = workspace:Raycast(Vector3.new(x, top or 160, z), Vector3.new(0, -260, 0), rp)
	if not hit then return nil end
	return hit.Position.Y, hit.Normal, hit.Material
end

return TB
