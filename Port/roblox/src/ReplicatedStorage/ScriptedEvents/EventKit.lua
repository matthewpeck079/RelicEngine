-- EVENT KIT (client): local-only effects for scripted events - dust, grit, sounds and physics debris. Nothing made
-- here replicates: every player's machine runs its own copy, so big moments stay smooth and cost no network.
--   Kit.Dust(position, size, count, opts)   opts: rise, life, speed, grit, color, grow, alpha
--   Kit.Sound(id, where, opts)               where = Vector3, a part/attachment to follow, or nil for 2D
--   Kit.Break(parts, velocity, spin)         pieces of a structure become one loose physics lump here
--   Kit.Crumble(part, opts)                  smash a loose piece into fragments that keep its motion
--   Kit.Chunk(position, size, velocity)      a lump of concrete flying off something
local Debris = game:GetService("Debris")
local SoundService = game:GetService("SoundService")

local K = {}
K.GRIT = "rbxassetid://86632009930413"
K.SMOKE = "rbxasset://textures/particles/smoke_main.dds"
K.Budget = 700
local live = 0
local rng = Random.new()

function K.Folder()
	local f = workspace:FindFirstChild("LocalDebris")
	if not f then
		f = Instance.new("Folder")
		f.Name = "LocalDebris"
		f.Parent = workspace
	end
	return f
end

function K.RandomUnit()
	return Vector3.new(rng:NextNumber(-1, 1), rng:NextNumber(-1, 1), rng:NextNumber(-1, 1)).Unit
end

function K.Holder(position)
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch, p.Transparency = true, false, false, false, 1
	p.Size = Vector3.one
	p.Position = position
	p.Parent = K.Folder()
	return p
end

function K.Smoke(parent, opts)
	opts = opts or {}
	local size = opts.size or 4
	local life = opts.life or 3
	local e = Instance.new("ParticleEmitter")
	e.Texture = K.SMOKE
	e.Color = ColorSequence.new(opts.color or Color3.fromRGB(168, 160, 148))
	e.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, size * 0.5), NumberSequenceKeypoint.new(1, size * (opts.grow or 1.6)) })
	e.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, opts.alpha or 0.35), NumberSequenceKeypoint.new(0.6, 0.62), NumberSequenceKeypoint.new(1, 1) })
	e.Lifetime = NumberRange.new(life * 0.5, life)
	e.Speed = NumberRange.new(opts.speed or 3, (opts.speed or 3) * 3)
	e.SpreadAngle = Vector2.new(180, 180)
	e.Acceleration = Vector3.new(0, opts.rise or -2, 0)
	e.Drag = 2
	e.Rotation = NumberRange.new(0, 360)
	e.RotSpeed = NumberRange.new(-30, 30)
	e.Rate = opts.rate or 0
	e.Parent = parent
	return e
end

function K.Grit(parent, rate)
	local g = Instance.new("ParticleEmitter")
	g.Texture = K.GRIT
	g.Size = NumberSequence.new(0.15, 0.4)
	g.Lifetime = NumberRange.new(1, 2)
	g.Speed = NumberRange.new(5, 14)
	g.SpreadAngle = Vector2.new(70, 70)
	g.EmissionDirection = Enum.NormalId.Top
	g.Acceleration = Vector3.new(0, -70, 0)
	g.Rotation = NumberRange.new(0, 360)
	g.RotSpeed = NumberRange.new(-300, 300)
	g.Rate = rate or 0
	g.Parent = parent
	return g
end

function K.Dust(position, size, count, opts)
	opts = opts or {}
	local p = K.Holder(position)
	local life = opts.life or 3
	local e = K.Smoke(p, { size = size, life = life, color = opts.color, grow = opts.grow, alpha = opts.alpha, speed = opts.speed, rise = opts.rise })
	e:Emit(count or 12)
	if opts.grit then
		K.Grit(p):Emit(opts.grit)
	end
	Debris:AddItem(p, life + 2)
	return p
end

function K.Sound(id, where, opts)
	opts = opts or {}
	local h = where
	if typeof(where) == "Vector3" then
		h = K.Holder(where)
	elseif where == nil then
		h = SoundService
	end
	local s = Instance.new("Sound")
	s.SoundId = "rbxassetid://" .. tostring(id)
	s.Volume = opts.Volume or 1
	s.PlaybackSpeed = opts.Pitch or 1
	s.Looped = opts.Looped or false
	s.RollOffMode = Enum.RollOffMode.InverseTapered
	s.RollOffMinDistance = opts.Near or 12
	s.RollOffMaxDistance = opts.Far or 250
	s.Parent = h
	if opts.Start then
		s.TimePosition = opts.Start
	end
	s:Play()
	if not s.Looped then
		Debris:AddItem(if typeof(where) == "Vector3" then h else s, opts.Duration or 15)
	end
	return s
end

local function track(part, life)
	live += 1
	part.Destroying:Once(function()
		live -= 1
	end)
	Debris:AddItem(part, life)
end

function K.Break(parts, velocity, spin)
	local clones, root = {}, nil
	for _, p in parts do
		if p and p.Parent then
			local c = p:Clone()
			if c then
				for _, d in c:GetDescendants() do
					if d:IsA("WeldConstraint") or d:IsA("JointInstance") or d:IsA("Constraint") then
						d:Destroy()
					end
				end
				c.Anchored = false
				c.CollisionGroup = "Debris"
				c.CFrame = p.CFrame
				table.insert(clones, c)
				if not root or c.Size.Magnitude > root.Size.Magnitude then
					root = c
				end
			end
			p:Destroy()
		end
	end
	if not root then
		return nil
	end
	for _, c in clones do
		if c ~= root then
			local w = Instance.new("WeldConstraint")
			w.Part0, w.Part1 = c, root
			w.Parent = c
		end
		c.Parent = K.Folder()
		track(c, 25)
	end
	root.AssemblyLinearVelocity = velocity or Vector3.zero
	root.AssemblyAngularVelocity = K.RandomUnit() * 3 * (spin or 1)
	return root
end

local function splitBox(size, cf, maxSize, out, depth)
	local longest = math.max(size.X, size.Y, size.Z)
	if longest <= maxSize or depth > 5 then
		table.insert(out, { size = size, cf = cf })
		return
	end
	local axis = if longest == size.X then Vector3.xAxis elseif longest == size.Y then Vector3.yAxis else Vector3.zAxis
	local a = longest * rng:NextNumber(0.3, 0.7)
	local b = longest - a
	local keep = size - axis * longest
	splitBox(keep + axis * a, cf * CFrame.new(axis * (-longest / 2 + a / 2)), maxSize, out, depth + 1)
	splitBox(keep + axis * b, cf * CFrame.new(axis * (longest / 2 - b / 2)), maxSize, out, depth + 1)
end

function K.Crumble(part, opts)
	if not (part and part.Parent) then
		return
	end
	opts = opts or {}
	local cells = {}
	splitBox(part.Size, CFrame.identity, opts.maxSize or 2.5, cells, 0)
	if #cells < 2 or live + #cells > K.Budget then
		return
	end
	local cf, v, w, center = part.CFrame, part.AssemblyLinearVelocity, part.AssemblyAngularVelocity, part.Position
	for _, c in cells do
		local wedge = rng:NextNumber() < (opts.wedges or 0.35)
		local f = Instance.new(if wedge then "WedgePart" else "Part")
		f.Size = Vector3.new(math.max(0.2, c.size.X * 0.96), math.max(0.2, c.size.Y * 0.96), math.max(0.2, c.size.Z * 0.96))
		f.CFrame = cf * c.cf * (if wedge then CFrame.Angles(math.pi * rng:NextInteger(0, 1), math.pi * rng:NextInteger(0, 1), 0) else CFrame.identity)
		f.Material = part.Material
		local k = rng:NextNumber(0.85, 1.08)
		f.Color = Color3.new(math.min(1, part.Color.R * k), math.min(1, part.Color.G * k), math.min(1, part.Color.B * k))
		f.TopSurface, f.BottomSurface = Enum.SurfaceType.Smooth, Enum.SurfaceType.Smooth
		f.CollisionGroup = "Debris"
		f.Parent = K.Folder()
		local r = f.Position - center
		local out = if r.Magnitude > 0.01 then r.Unit else K.RandomUnit()
		f.AssemblyLinearVelocity = v + w:Cross(r) + (out + K.RandomUnit() * 0.5) * (opts.burst or 4) * rng:NextNumber(0.5, 1)
		f.AssemblyAngularVelocity = w + K.RandomUnit() * (opts.spin or 4)
		track(f, opts.life or 14)
	end
	if opts.dust ~= false then
		K.Dust(center, math.clamp(part.Size.Magnitude * 0.45, 2, 9), 6, { grit = 8, life = 3 })
	end
	part:Destroy()
end

function K.Chunk(position, size, velocity, color)
	if live >= K.Budget then
		return nil
	end
	local wedge = rng:NextNumber() < 0.4
	local f = Instance.new(if wedge then "WedgePart" else "Part")
	f.Size = size
	f.CFrame = CFrame.new(position) * CFrame.Angles(rng:NextNumber(0, 6.28), rng:NextNumber(0, 6.28), 0)
	f.Material = Enum.Material.Concrete
	f.Color = color or Color3.fromRGB(110, 104, 96)
	f.TopSurface, f.BottomSurface = Enum.SurfaceType.Smooth, Enum.SurfaceType.Smooth
	f.CollisionGroup = "Debris"
	f.Parent = K.Folder()
	f.AssemblyLinearVelocity = velocity or Vector3.zero
	f.AssemblyAngularVelocity = K.RandomUnit() * 5
	track(f, 15)
	return f
end

return K
