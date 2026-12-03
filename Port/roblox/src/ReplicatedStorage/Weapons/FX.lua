-- Gun effects, run on every client for every gun: muzzle flash, tracer, impacts by surface, brass, slide / hammer
-- cycling with last-shot hold-open, magazine drop and insert, and sounds. Everything here is local and cosmetic.
-- Each gun has a profile (by its WeaponId): the AKM's flash is bigger and vents up and right out of its slant
-- brake, it throws long lacquered steel cases hard and forward, its report is deeper; the CZ 75's is a short bright
-- pop with 9 mm brass. Timing: flash 40-50 ms, light 50 ms, smoke wisps 0.6-1.6 s, tracer at ~800 studs/s.
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Debris = game:GetService("Debris")
local TweenService = game:GetService("TweenService")
local Config = require(script.Parent:WaitForChild("Config"))
local Registry = require(script.Parent:WaitForChild("Registry"))

local FX = {}
local rng = Random.new()
local SMOKE = "rbxasset://textures/particles/smoke_main.dds"
local SPARK = "rbxasset://textures/particles/sparkles_main.dds"
local FLASH_STAR = "rbxassetid://117607017235669"    -- baked in Blender (fx/gen_flash.py): 2x2 end-on bursts
local FLASH_BEAM = { "rbxassetid://124505753056021", "rbxassetid://132237454752133" }   -- side-on flames (fx/gen_plume_beam.py)
local holes = {}
local bits = {}          -- chips, splinters and shards in the air (capped)

local PROFILE = {
	CZ75 = {
		star = 0.45, plume = 0.5, vent = false, light = { 2.5, 9 }, smoke = 2,
		case = { len = 0.055, dia = 0.03, color = Color3.fromRGB(205, 162, 78), mat = Enum.Material.Metal, speed = { 6, 9 }, fwd = -0.15 },
		tracer = { len = 1.6, width = 0.03, speed = 750 },
		report = { { "Fire", 1, 1 } },
	},
	AK47 = {
		star = 0.8, plume = 1.0, vent = true, light = { 3, 12 }, smoke = 3,
		-- 7.62x39 steel cases, lacquered grey-green; the AK throws them hard, a little forward
		case = { len = 0.15, dia = 0.05, color = Color3.fromRGB(112, 104, 78), mat = Enum.Material.SmoothPlastic, speed = { 10, 14 }, fwd = 0.35 },
		tracer = { len = 3.2, width = 0.04, speed = 900 },
		-- deeper and longer than the pistol: both takes layered and pitched down
		report = { { "Fire", 1, 0.8 }, { "FireAlt", 0.7, 0.62 } },
	},
}
local function profileOf(gun)
	local id = gun and gun:GetAttribute("WeaponId")
	if not id and gun then id = gun.Name end
	return PROFILE[id] or PROFILE.CZ75, id
end

local function folder()
	local f = workspace:FindFirstChild("LocalDebris")
	if not f then
		f = Instance.new("Folder")
		f.Name = "LocalDebris"
		f.Parent = workspace
	end
	return f
end

local function holder(pos)
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch, p.Transparency = true, false, false, false, 1
	p.Size = Vector3.one * 0.2
	p.Position = pos
	p.Parent = folder()
	return p
end

function FX.sound(id, where, volume, pitch, far)
	local h = where
	if typeof(where) == "Vector3" then
		h = holder(where)
		Debris:AddItem(h, 4)
	end
	local s = Instance.new("Sound")
	s.SoundId = "rbxassetid://" .. tostring(id)
	s.Volume = volume or 1
	s.PlaybackSpeed = (pitch or 1) * rng:NextNumber(0.96, 1.04)
	s.RollOffMode = Enum.RollOffMode.InverseTapered
	s.RollOffMinDistance = 8
	s.RollOffMaxDistance = far or 300
	s.Parent = h
	s:Play()
	Debris:AddItem(s, 4)
	return s
end

-- the shot's report for this gun (its layers, each with a little pitch and volume variation per shot)
function FX.report(gun)
	local p, id = profileOf(gun)
	local W = id and Registry.Weapons[id]
	local sounds = (W and W.Sounds) or Config.Sounds
	local at = gun and gun:FindFirstChild("Frame")
	for _, layer in p.report do
		local sid = sounds[layer[1]]
		if sid then FX.sound(sid, at, layer[2] * rng:NextNumber(0.92, 1.0), layer[3], 500) end
	end
end

local function att(gun, name)
	local f = gun and gun:FindFirstChild("Frame")
	return f and f:FindFirstChild(name)
end

function FX.muzzlePos(gun)
	local a = att(gun, "Muzzle")
	return a and a.WorldPosition
end

local function burst(parent, props, n)
	local e = Instance.new("ParticleEmitter")
	e.Rate = 0
	for k, v in props do e[k] = v end
	e.Parent = parent
	e:Emit(n or 1)
	return e
end

-- muzzle flash: an end-on star and a side-on flame tongue along the bore (both 2x2 flipbooks), the AKM's brake
-- jet up and right, a light flash, then smoke that builds up with sustained fire
local heat = setmetatable({}, { __mode = "k" })   -- per gun: recent shots, cooling off at 2.5 a second
function FX.flash(gun)
	local a = att(gun, "Muzzle")
	if not a then
		return
	end
	local p = profileOf(gun)
	local cf = a.WorldCFrame
	local bore = cf.XVector                                  -- the attachments' X runs along the barrel
	local h = holder(cf.Position)
	h.CFrame = CFrame.lookAt(cf.Position, cf.Position + bore)
	local flip = { FlipbookLayout = Enum.ParticleFlipbookLayout.Grid2x2, FlipbookMode = Enum.ParticleFlipbookMode.Random }
	local function common(t)
		for k, v in flip do t[k] = v end
		t.LightEmission, t.LightInfluence, t.Brightness = 1, 0, 2
		t.ZOffset = 0.3
		return t
	end
	burst(h, common({
		Texture = FLASH_STAR, Size = NumberSequence.new(p.star, p.star * 0.7), Lifetime = NumberRange.new(0.035, 0.05),
		Rotation = NumberRange.new(0, 360), Speed = NumberRange.new(0), Transparency = NumberSequence.new(0, 0.6),
	}))
	-- the tongue, side-on: a camera-facing Beam from the crown along the bore (a Beam keeps its texture on the line
	-- between its two ends at any angle; a particle sprite stood up and ignored the barrel)
	local function flame(dir, len, width)
		local a0, a1 = Instance.new("Attachment"), Instance.new("Attachment")
		a0.Parent, a1.Parent = h, h
		a0.WorldPosition, a1.WorldPosition = cf.Position, cf.Position + dir * len
		local b = Instance.new("Beam")
		b.Attachment0, b.Attachment1 = a0, a1
		b.Texture = FLASH_BEAM[rng:NextInteger(1, #FLASH_BEAM)]
		b.TextureMode = Enum.TextureMode.Stretch
		b.FaceCamera = true
		b.Width0, b.Width1 = width, width
		b.LightEmission, b.LightInfluence, b.Brightness = 1, 0, 2
		b.Segments = 1
		b.Parent = h
		Debris:AddItem(b, rng:NextNumber(0.035, 0.05))
	end
	flame(bore, p.plume, p.plume * 0.55)
	if p.vent then   -- AKM slant brake: gas out of the top right
		flame((bore * 0.25 + cf.YVector * 0.85 + cf.ZVector * 0.45).Unit, p.plume * 0.45, p.plume * 0.3)
	end
	local light = Instance.new("PointLight")
	light.Color = Color3.fromRGB(255, 186, 110)
	light.Brightness = p.light[1]
	light.Range = p.light[2]
	light.Shadows = false
	light.Parent = h
	TweenService:Create(light, TweenInfo.new(0.05), { Brightness = 0 }):Play()
	-- smoke: a quick puff at the crown, plus slower wisps that grow with sustained fire (the barrel heating)
	local now = os.clock()
	local hk = heat[gun] or { v = 0, t = now }
	hk.v = math.max(0, hk.v - (now - hk.t) * 2.5) + 1
	hk.t = now
	heat[gun] = hk
	burst(h, {
		Texture = SMOKE, Color = ColorSequence.new(Color3.fromRGB(205, 200, 192)),
		Size = NumberSequence.new(0.15, 0.6 * p.star / 0.75), Transparency = NumberSequence.new(0.5, 1),
		Lifetime = NumberRange.new(0.35, 0.7), Speed = NumberRange.new(2, 4), SpreadAngle = Vector2.new(18, 18),
		EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, 1.5, 0), Drag = 4,
	}, p.smoke)
	if hk.v > 2.5 then
		burst(h, {
			Texture = SMOKE, Color = ColorSequence.new(Color3.fromRGB(190, 186, 180)),
			Size = NumberSequence.new(0.2, 1.1), Transparency = NumberSequence.new(0.72, 1),
			Lifetime = NumberRange.new(1, 1.6), Speed = NumberRange.new(0.2, 0.6), SpreadAngle = Vector2.new(30, 30),
			EmissionDirection = Enum.NormalId.Top, Acceleration = Vector3.new(0, 1.2, 0), Drag = 1,
			RotSpeed = NumberRange.new(-40, 40), Rotation = NumberRange.new(0, 360),
		}, math.min(3, math.floor(hk.v / 2.5)))
	end
	Debris:AddItem(h, 1.8)
end

-- tracer: a short hot streak that travels from the muzzle to the hit (a full-length line just blinks)
function FX.tracer(from, to, gun)
	local d = to - from
	local dist = d.Magnitude
	if dist < 1 then
		return
	end
	local p = profileOf(gun).tracer
	local len = math.min(p.len, dist)
	local s = Instance.new("Part")
	s.Anchored, s.CanCollide, s.CanQuery, s.CanTouch = true, false, false, false
	s.Material = Enum.Material.Neon
	s.Color = Color3.fromRGB(255, 214, 150)
	s.CastShadow = false
	s.Size = Vector3.new(p.width, p.width, len)
	local dir = d / dist
	s.CFrame = CFrame.lookAt(from + dir * (len / 2), to)
	s.Transparency = 0.15
	s.Parent = folder()
	local time = math.max(0.03, (dist - len) / p.speed)
	TweenService:Create(s, TweenInfo.new(time, Enum.EasingStyle.Linear), { CFrame = CFrame.lookAt(to - dir * (len / 2), to + dir) }):Play()
	Debris:AddItem(s, time + 0.02)
end

-- what a round does to each surface
local M = Enum.Material
local SOFT = { [M.Sand] = Color3.fromRGB(206, 186, 142), [M.Ground] = Color3.fromRGB(122, 98, 72),
	[M.Mud] = Color3.fromRGB(92, 74, 56), [M.Grass] = Color3.fromRGB(104, 112, 70), [M.LeafyGrass] = Color3.fromRGB(96, 108, 64),
	[M.Snow] = Color3.fromRGB(236, 240, 245), [M.Salt] = Color3.fromRGB(226, 222, 214) }
local METAL = { [M.Metal] = true, [M.DiamondPlate] = true, [M.CorrodedMetal] = true, [M.Foil] = true }
local WOOD = { [M.Wood] = true, [M.WoodPlanks] = true }
local GLASS = { [M.Glass] = true, [M.Ice] = true, [M.Glacier] = true }

local function fling(pos, normal, n, size, color, material, life, speed, transparency)
	for _ = 1, n do
		if #bits > 60 then
			local old = table.remove(bits, 1)
			if old.Parent then old:Destroy() end
		end
		local b = Instance.new("Part")
		b.Size = size * rng:NextNumber(0.7, 1.3)
		b.Color, b.Material = color, material
		b.Transparency = transparency or 0
		b.CanQuery, b.CanTouch, b.CastShadow = false, false, false
		b.CollisionGroup = "Debris"
		b.CFrame = CFrame.new(pos + normal * 0.08) * CFrame.Angles(rng:NextNumber(0, 6.3), rng:NextNumber(0, 6.3), rng:NextNumber(0, 6.3))
		b.Parent = folder()
		local out = (normal + Vector3.new(rng:NextNumber(-0.6, 0.6), rng:NextNumber(0, 0.8), rng:NextNumber(-0.6, 0.6))).Unit
		b.AssemblyLinearVelocity = out * rng:NextNumber(speed * 0.6, speed)
		b.AssemblyAngularVelocity = Vector3.new(rng:NextNumber(-25, 25), rng:NextNumber(-25, 25), rng:NextNumber(-25, 25))
		table.insert(bits, b)
		Debris:AddItem(b, life)
	end
end

local function hole(pos, normal, inst, s, col)
	local hl = Instance.new("Part")
	hl.Shape = Enum.PartType.Cylinder
	hl.CanCollide, hl.CanQuery, hl.CanTouch = false, false, false
	hl.CastShadow = false
	hl.Material = Enum.Material.SmoothPlastic
	hl.Color = Color3.fromRGB(26, 24, 22)
	hl.Size = Vector3.new(0.02, s, s)
	hl.CFrame = CFrame.lookAt(pos + normal * 0.011, pos + normal * 2) * CFrame.Angles(0, math.rad(90), 0)
	local ring = hl:Clone()
	ring.Size = Vector3.new(0.012, s * 2.2, s * 2.2)
	ring.Color = col:Lerp(Color3.new(1, 1, 1), 0.2)
	ring.Transparency = 0.35
	ring.CFrame = CFrame.lookAt(pos + normal * 0.006, pos + normal * 2) * CFrame.Angles(0, math.rad(90), 0)
	-- stuck onto what was hit, so they move with it (a falling building takes its bullet holes along)
	for _, x in { hl, ring } do
		x.Anchored = false
		x.Massless = true
		local w = Instance.new("WeldConstraint")
		w.Part0, w.Part1 = x, inst
		w.Parent = x
		x.Parent = folder()
		table.insert(holes, x)
		Debris:AddItem(x, 25)
	end
	while #holes > 120 do
		local old = table.remove(holes, 1)
		if old.Parent then old:Destroy() end
	end
end

-- sparks + dust + a bullet hole where a round lands, each surface its own way; characters get a dark puff
function FX.impact(pos, normal, material, inst)
	if not (pos and normal) then
		return
	end
	local model = inst and inst.Parent and inst:FindFirstAncestorOfClass("Model")
	local isChar = model and model:FindFirstChildOfClass("Humanoid") ~= nil
	local h = holder(pos + normal * 0.05)
	h.CFrame = CFrame.lookAt(h.Position, h.Position + normal)
	local base = if inst and inst:IsA("BasePart") and inst ~= workspace.Terrain then inst.Color else Color3.fromRGB(150, 140, 126)
	local function dust(col, n, size, speed, up)
		burst(h, {
			Texture = SMOKE, Color = ColorSequence.new(col), Size = NumberSequence.new(size * 0.2, size),
			Transparency = NumberSequence.new(0.35, 1), Lifetime = NumberRange.new(0.5, 1.1), Speed = NumberRange.new(speed * 0.5, speed),
			SpreadAngle = Vector2.new(25, 25), EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, up or -4, 0),
			Drag = 3, Rotation = NumberRange.new(0, 360),
		}, n)
	end
	local function sparks(n, speed)
		burst(h, {
			Texture = SPARK, LightEmission = 1, Color = ColorSequence.new(Color3.fromRGB(255, 205, 130)),
			Size = NumberSequence.new(0.12, 0), Lifetime = NumberRange.new(0.08, 0.25), Speed = NumberRange.new(speed * 0.5, speed),
			SpreadAngle = Vector2.new(55, 55), EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, -40, 0),
		}, n)
	end
	if isChar then
		dust(Color3.fromRGB(150, 140, 130), 2, 0.8, 3)
		burst(h, {   -- a small dark puff, gone in a third of a second
			Texture = SMOKE, Color = ColorSequence.new(Color3.fromRGB(96, 22, 20)), Size = NumberSequence.new(0.15, 0.6),
			Transparency = NumberSequence.new(0.35, 1), Lifetime = NumberRange.new(0.2, 0.35), Speed = NumberRange.new(1.5, 3),
			SpreadAngle = Vector2.new(30, 30), EmissionDirection = Enum.NormalId.Front, Drag = 5,
		}, 3)
		Debris:AddItem(h, 1)
		return
	end
	local isWater = material == M.Water
	local soft = SOFT[material]
	if isWater then
		burst(h, {
			Texture = SMOKE, Color = ColorSequence.new(Color3.fromRGB(225, 235, 240)), Size = NumberSequence.new(0.2, 0.7),
			Transparency = NumberSequence.new(0.2, 1), Lifetime = NumberRange.new(0.4, 0.7), Speed = NumberRange.new(8, 14),
			SpreadAngle = Vector2.new(12, 12), EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, -60, 0),
		}, 8)
	elseif soft then
		-- a spurt of soil thrown up out of the hole, then a low cloud; no hole in loose ground
		burst(h, {
			Texture = SMOKE, Color = ColorSequence.new(soft), Size = NumberSequence.new(0.25, 0.5),
			Transparency = NumberSequence.new(0.1, 1), Lifetime = NumberRange.new(0.4, 0.75), Speed = NumberRange.new(9, 16),
			SpreadAngle = Vector2.new(14, 14), EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, -55, 0),
		}, 7)
		dust(soft, 4, 1.4, 3, -1)
		fling(pos, normal, 3, Vector3.new(0.05, 0.05, 0.05), soft, Enum.Material.Sand, 1.2, 12)
	elseif METAL[material] then
		sparks(rng:NextInteger(10, 16), 26)
		local l = Instance.new("PointLight")
		l.Color, l.Brightness, l.Range, l.Shadows = Color3.fromRGB(255, 200, 140), 4, 6, false
		l.Parent = h
		TweenService:Create(l, TweenInfo.new(0.05), { Brightness = 0 }):Play()
		dust(base:Lerp(Color3.fromRGB(200, 196, 188), 0.6), 2, 0.6, 3)
		if inst and inst:IsA("BasePart") and inst.Transparency < 0.9 then hole(pos, normal, inst, rng:NextNumber(0.07, 0.1), base) end
	elseif WOOD[material] then
		dust(base:Lerp(Color3.fromRGB(150, 120, 90), 0.5), 4, 1, 4)
		fling(pos, normal, rng:NextInteger(3, 5), Vector3.new(0.02, 0.02, 0.14), base:Lerp(Color3.fromRGB(196, 160, 110), 0.5), Enum.Material.Wood, 1.6, 14)
		if inst and inst:IsA("BasePart") and inst.Transparency < 0.9 then hole(pos, normal, inst, rng:NextNumber(0.1, 0.14), base) end
	elseif GLASS[material] then
		fling(pos, normal, rng:NextInteger(4, 6), Vector3.new(0.07, 0.01, 0.05), Color3.fromRGB(200, 225, 235), Enum.Material.Glass, 1.4, 10, 0.4)
		sparks(4, 12)
		if inst and inst:IsA("BasePart") and inst.Transparency < 0.9 then hole(pos, normal, inst, rng:NextNumber(0.1, 0.14), base) end
	else
		-- stone, concrete, brick, plaster: a dust cloud the surface's colour, chips knocked out, a few sparks
		local col = base:Lerp(Color3.fromRGB(200, 196, 188), 0.5)
		dust(col, 5, 1.1, 5)
		fling(pos, normal, rng:NextInteger(3, 4), Vector3.new(0.05, 0.04, 0.06), base, if inst and inst:IsA("BasePart") then inst.Material else Enum.Material.Concrete, 1.5, 13)
		sparks(rng:NextInteger(2, 4), 18)
		if inst and inst:IsA("BasePart") and inst ~= workspace.Terrain and inst.Transparency < 0.9 then hole(pos, normal, inst, rng:NextNumber(0.1, 0.15), col) end
	end
	if not isWater then
		local metal = METAL[material] == true
		FX.sound(if rng:NextNumber() < 0.5 then Config.Sounds.Impact else Config.Sounds.ImpactAlt, pos, 0.55, if metal then 1.35 elseif soft then 0.8 else nil, 120)
	end
	Debris:AddItem(h, 1.6)
end

-- a spent case flicked out of the ejection port to the right (9 mm brass from the pistol, long lacquered steel
-- 7.62x39 from the AK, thrown harder and a little forward), with a wisp of gas from the port
function FX.casing(gun)
	local a = att(gun, "Ejection")
	if not a then
		return
	end
	local p = profileOf(gun).case
	local cf = a.WorldCFrame
	local c = Instance.new("Part")
	c.Shape = Enum.PartType.Cylinder
	c.Size = Vector3.new(p.len, p.dia, p.dia)
	c.Material = p.mat
	c.Color = p.color
	c.CFrame = cf * CFrame.Angles(0, math.rad(90), 0)
	c.CanQuery, c.CanTouch = false, true
	c.CollisionGroup = "Debris"
	c.CastShadow = false
	c.Parent = folder()
	c.AssemblyLinearVelocity = cf.ZVector * rng:NextNumber(p.speed[1], p.speed[2]) + cf.YVector * rng:NextNumber(4, 7)
		+ cf.XVector * (p.fwd * p.speed[1] + rng:NextNumber(-1, 1))
	c.AssemblyAngularVelocity = Vector3.new(rng:NextNumber(-30, 30), rng:NextNumber(-30, 30), rng:NextNumber(-30, 30))
	local played = false
	c.Touched:Connect(function()
		if not played then
			played = true
			FX.sound(Config.Sounds.Casing, c.Position, 0.25, rng:NextNumber(1.05, 1.25) * (if p.len > 0.12 then 0.85 else 1), 40)
		end
	end)
	Debris:AddItem(c, 3)
	local h = holder(cf.Position)
	h.CFrame = CFrame.lookAt(cf.Position, cf.Position + cf.ZVector)
	burst(h, {
		Texture = SMOKE, Color = ColorSequence.new(Color3.fromRGB(200, 196, 190)), Size = NumberSequence.new(0.08, 0.35),
		Transparency = NumberSequence.new(0.6, 1), Lifetime = NumberRange.new(0.3, 0.5), Speed = NumberRange.new(1, 2),
		EmissionDirection = Enum.NormalId.Front, Acceleration = Vector3.new(0, 1, 0),
	}, 1)
	Debris:AddItem(h, 0.8)
end

local function weld(gun, name)
	local f = gun and gun:FindFirstChild("Frame")
	return f and f:FindFirstChild(name)
end

-- slide runs back and slams forward (or stays locked back on the last round); the hammer is thrown back with it
function FX.cycle(gun, holdOpen)
	local sw, hw = weld(gun, "SlideWeld"), weld(gun, "HammerWeld")
	if not sw then
		return
	end
	local rest = sw:GetAttribute(Attr.Rest)
	local travel = gun:GetAttribute(Attr.SlideTravel) or 0.24
	local back = gun:GetAttribute(Attr.SlideBack) or Vector3.new(-1, 0, 0)
	local function off(t)
		return CFrame.new(back * t) * rest
	end
	local token = {}
	gun:SetAttribute(Attr.CycleToken, tostring(token))
	local id = tostring(token)
	sw.C0 = off(travel)
	if hw then
		hw.C0 = hw:GetAttribute(Attr.Rest) * CFrame.Angles(0, 0, math.rad(18))
	end
	if holdOpen then
		gun:SetAttribute(Attr.SlideLocked, true)
		return
	end
	task.delay(0.045, function()
		if gun:GetAttribute(Attr.CycleToken) == id and not gun:GetAttribute(Attr.SlideLocked) then
			sw.C0 = off(travel * 0.35)
		end
	end)
	task.delay(0.07, function()
		if gun:GetAttribute(Attr.CycleToken) == id and not gun:GetAttribute(Attr.SlideLocked) then
			sw.C0 = rest
			if hw then
				hw.C0 = hw:GetAttribute(Attr.Rest) * CFrame.Angles(0, 0, math.rad(8)) -- cocked (single action)
			end
		end
	end)
end

function FX.slideForward(gun)
	gun:SetAttribute(Attr.SlideLocked, false)
	local sw, hw = weld(gun, "SlideWeld"), weld(gun, "HammerWeld")
	if sw then
		sw.C0 = sw:GetAttribute(Attr.Rest)
	end
	if hw then
		hw.C0 = hw:GetAttribute(Attr.Rest) * CFrame.Angles(0, 0, math.rad(8))
	end
end

local function magParts(gun)
	local list = {}
	for _, n in { "Magazine", "MagBase" } do
		for _, p in gun:GetChildren() do
			if p.Name == n and p:IsA("BasePart") then table.insert(list, p) end
		end
	end
	return list
end

-- the empty magazine drops out of the grip and clatters away
function FX.magOut(gun)
	local list = magParts(gun)
	if #list == 0 then
		return
	end
	local copy = {}
	for _, p in list do
		local c = p:Clone()
		for _, w in c:GetChildren() do if w:IsA("JointInstance") or w:IsA("WeldConstraint") then w:Destroy() end end
		c.CFrame = p.CFrame
		c.Anchored = false
		c.CanCollide = true
		c.CollisionGroup = "Debris"
		c.Massless = false
		c.Parent = folder()
		table.insert(copy, c)
		p.Transparency = 1
	end
	for i = 2, #copy do
		local w = Instance.new("WeldConstraint")
		w.Part0, w.Part1 = copy[1], copy[i]
		w.Parent = copy[i]
	end
	local down = -(list[1].CFrame.YVector)
	copy[1].AssemblyLinearVelocity = down * 6 + Vector3.new(0, -2, 0)
	copy[1].AssemblyAngularVelocity = Vector3.new(rng:NextNumber(-4, 4), rng:NextNumber(-4, 4), rng:NextNumber(-4, 4))
	for _, c in copy do Debris:AddItem(c, 8) end
end

function FX.magIn(gun)
	for _, p in magParts(gun) do
		p.Transparency = 0
	end
end

-- a fresh magazine held in a hand on its way to the grip (returns the parts so the caller can remove them)
function FX.magInHand(gun, hand)
	local list = magParts(gun)
	if #list == 0 or not hand then
		return nil
	end
	local m = Instance.new("Model")
	m.Name = "HeldMag"
	local base
	for _, p in list do
		local c = p:Clone()
		for _, w in c:GetChildren() do if w:IsA("JointInstance") or w:IsA("WeldConstraint") then w:Destroy() end end
		c.Transparency = 0
		c.Anchored = false
		c.Massless = true
		c.CanCollide = false
		c.Parent = m
		base = base or c
	end
	for _, c in m:GetChildren() do
		if c ~= base then
			local w = Instance.new("WeldConstraint")
			w.Part0, w.Part1 = base, c
			w.Parent = c
		end
	end
	local frame = gun:FindFirstChild("Frame")
	local mh = Config.MagHand(gun, hand.Size.X * 0.5)
	if mh and frame then
		base.CFrame = hand.CFrame * mh:Inverse() * frame.CFrame:ToObjectSpace(list[1].CFrame)
	else
		base.CFrame = hand.CFrame * CFrame.new(0, -0.35, 0)
	end
	for _, c in m:GetChildren() do
		if c ~= base then
			c.CFrame = base.CFrame * list[1].CFrame:ToObjectSpace(list[table.find(m:GetChildren(), c) or 1].CFrame)
		end
	end
	local w = Instance.new("WeldConstraint")
	w.Part0, w.Part1 = hand, base
	w.Parent = base
	m.Parent = hand.Parent
	return m
end

return FX
