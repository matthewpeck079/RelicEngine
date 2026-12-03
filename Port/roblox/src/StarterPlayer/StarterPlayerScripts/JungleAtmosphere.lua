--!strict
-- JUNGLE ATMOSPHERE: the life in the air around you in the jungle, on your own screen only.
--   motes      dust and pollen drifting in the light
--   fireflies  blinking glow-bugs low over the floor
--   butterflies a few flitting around you, wings beating
-- Everything is built here once and follows the camera, so it costs the same wherever you are. It all switches off
-- outside GameSettings.Atmosphere.Region and whenever the jungle isn't in the world (chapter 2, the title's city).
-- The waterfall, the river mist and the ground mist are fixed in the world instead (workspace.Jungle.Detail).
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local RunService = game:GetService("RunService")

local S = require(ReplicatedStorage:WaitForChild("GameSettings"))
local A = S.Atmosphere

local camera = workspace.CurrentCamera
local folder = Instance.new("Folder")
folder.Name = "LocalAtmosphere"
folder.Parent = camera -- client-only, and never streamed

local function volume(name: string, size: Vector3): BasePart
	local p = Instance.new("Part")
	p.Name = name
	p.Anchored = true
	p.CanCollide = false
	p.CanQuery = false
	p.CanTouch = false
	p.CastShadow = false
	p.Transparency = 1
	p.Size = size
	p.Parent = folder
	return p
end

-- MOTES
local moteBox = volume("Motes", A.Motes.Box)
local motes = Instance.new("ParticleEmitter")
motes.Texture = A.Puff
motes.Shape = Enum.ParticleEmitterShape.Box
motes.ShapeStyle = Enum.ParticleEmitterShapeStyle.Volume
motes.Rate = A.Motes.Rate
motes.Lifetime = A.Motes.Lifetime
motes.Speed = NumberRange.new(0.05, 0.25)
motes.SpreadAngle = Vector2.new(180, 180)
motes.Acceleration = Vector3.new(0.05, 0.02, 0.03)
motes.Drag = 0.6
motes.Size = NumberSequence.new(A.Motes.Size)
motes.Transparency = NumberSequence.new({
	NumberSequenceKeypoint.new(0, 1),
	NumberSequenceKeypoint.new(0.25, 0.35),
	NumberSequenceKeypoint.new(0.75, 0.45),
	NumberSequenceKeypoint.new(1, 1),
})
motes.Color = ColorSequence.new(A.Motes.Color)
motes.LightEmission = 1
motes.LightInfluence = 0.2
motes.Brightness = A.Motes.Brightness
motes.Parent = moteBox

-- FIREFLIES: each one blinks a few times in its life
local flyBox = volume("Fireflies", A.Fireflies.Box)
local flies = Instance.new("ParticleEmitter")
flies.Texture = A.Puff
flies.Shape = Enum.ParticleEmitterShape.Box
flies.ShapeStyle = Enum.ParticleEmitterShapeStyle.Volume
flies.Rate = A.Fireflies.Rate
flies.Lifetime = A.Fireflies.Lifetime
flies.Speed = NumberRange.new(0.3, 0.9)
flies.SpreadAngle = Vector2.new(180, 60)
flies.Drag = 0.8
flies.Acceleration = Vector3.new(0, 0.08, 0)
flies.Size = NumberSequence.new(A.Fireflies.Size)
flies.Transparency = NumberSequence.new({
	NumberSequenceKeypoint.new(0, 1),
	NumberSequenceKeypoint.new(0.08, 0.05),
	NumberSequenceKeypoint.new(0.2, 0.95),
	NumberSequenceKeypoint.new(0.38, 1),
	NumberSequenceKeypoint.new(0.46, 0.1),
	NumberSequenceKeypoint.new(0.58, 0.95),
	NumberSequenceKeypoint.new(0.74, 1),
	NumberSequenceKeypoint.new(0.82, 0.15),
	NumberSequenceKeypoint.new(1, 1),
})
flies.Color = ColorSequence.new(A.Fireflies.Color)
flies.LightEmission = 1
flies.LightInfluence = 0
flies.Brightness = A.Fireflies.Brightness
flies.Parent = flyBox

-- BUTTERFLIES
type Fly = {
	model: Model,
	body: BasePart,
	wings: { { part: BasePart, rest: CFrame, side: number } },
	pos: Vector3,
	vel: Vector3,
	target: Vector3,
	phase: number,
	groundY: number,
	retarget: number,
}
local master = ReplicatedStorage:WaitForChild("ClientKits"):WaitForChild("Butterfly") :: Model
local rng = Random.new()
local groundParams = RaycastParams.new()
groundParams.FilterType = Enum.RaycastFilterType.Exclude
groundParams.FilterDescendantsInstances = { folder }
groundParams.RespectCanCollide = true

local function groundBelow(p: Vector3): number?
	local hit = workspace:Raycast(p + Vector3.new(0, 30, 0), Vector3.new(0, -90, 0), groundParams)
	return if hit then hit.Position.Y else nil
end

local function pickSpot(around: Vector3, ahead: Vector3?): Vector3
	local B = A.Butterflies
	for _ = 1, 6 do
		local off = Vector3.new(rng:NextNumber(-1, 1), 0, rng:NextNumber(-1, 1)) * B.Range
		if ahead then
			off += Vector3.new(ahead.X, 0, ahead.Z).Unit * B.Range * 0.6
		end
		local p = around + off
		local g = groundBelow(Vector3.new(p.X, around.Y, p.Z))
		if g then
			return Vector3.new(p.X, g + rng:NextNumber(B.Height.Min, B.Height.Max), p.Z)
		end
	end
	return around + Vector3.new(0, 2, 0)
end

local flyList: { Fly } = {}
local function spawnFly(i: number)
	local m = master:Clone()
	local pivot = m:GetPivot()
	local body = m:FindFirstChild("Butterfly_Body") :: BasePart
	local wings = {}
	local colour = A.Butterflies.Colours[(i - 1) % #A.Butterflies.Colours + 1]
	for _, d in m:GetDescendants() do
		if d:IsA("BasePart") and d.Name ~= "Butterfly_Body" then
			local side = if string.find(d.Name, "WingL") then -1 else 1
			table.insert(wings, { part = d, rest = pivot:ToObjectSpace(d.CFrame), side = side })
			if not string.find(d.Name, "Edge") then
				d.Color = colour
			end
		end
	end
	m.Parent = folder
	local f: Fly = {
		model = m, body = body, wings = wings, pos = Vector3.zero, vel = Vector3.zero, target = Vector3.zero,
		phase = rng:NextNumber(0, math.pi * 2), groundY = 0, retarget = 0,
	}
	flyList[i] = f
	return f
end
for i = 1, A.Butterflies.Count do
	spawnFly(i)
end

local function inBox(p: Vector3, B: { Min: Vector3, Max: Vector3 }): boolean
	return p.X > B.Min.X and p.X < B.Max.X and p.Y > B.Min.Y and p.Y < B.Max.Y and p.Z > B.Min.Z and p.Z < B.Max.Z
end
local function inJungle(p: Vector3): boolean
	if workspace:FindFirstChild("Jungle") == nil or not inBox(p, A.Region) then
		return false
	end
	for _, B in A.Indoors or {} do
		if inBox(p, B) then
			return false
		end
	end
	return true
end

local active = false
local function setActive(on: boolean)
	if on == active then
		return
	end
	active = on
	motes.Enabled = on
	flies.Enabled = on
	for _, f in flyList do
		f.model.Parent = if on then folder else nil
		if on then
			local c = camera.CFrame.Position
			f.pos = pickSpot(c, camera.CFrame.LookVector)
			f.target = pickSpot(c)
			f.vel = Vector3.zero
		end
	end
	if not on then
		motes:Clear()
		flies:Clear()
	end
end
setActive(true)
setActive(false)

local groundTimer = 0
local flyGround = 0
RunService.RenderStepped:Connect(function(dt)
	camera = workspace.CurrentCamera
	local c = camera.CFrame.Position
	setActive(inJungle(c))
	if not active then
		return
	end
	moteBox.CFrame = CFrame.new(c)
	groundTimer -= dt
	if groundTimer <= 0 then
		groundTimer = 0.4
		flyGround = groundBelow(c) or (c.Y - 4)
	end
	flyBox.CFrame = CFrame.new(c.X, flyGround + A.Fireflies.Height, c.Z)

	local B = A.Butterflies
	local now = os.clock()
	for _, f in flyList do
		-- wander: head for a target near you, jitter like a real flutter, pick a new spot now and then
		f.retarget -= dt
		local toCam = f.pos - c
		if toCam.Magnitude > B.Range * 1.6 then
			f.pos = pickSpot(c, camera.CFrame.LookVector)
			f.target = pickSpot(c)
			f.vel = Vector3.zero
		end
		if f.retarget <= 0 or (f.target - f.pos).Magnitude < 1.5 then
			f.retarget = rng:NextNumber(2.5, 6)
			f.target = pickSpot(c)
		end
		local want = (f.target - f.pos)
		if want.Magnitude > 0.01 then
			want = want.Unit * B.Speed
		end
		local jitter = Vector3.new(
			math.noise(now * 1.7, f.phase, 0),
			math.noise(now * 2.3, f.phase, 5) * 1.6,
			math.noise(now * 1.9, f.phase, 9)
		) * B.Speed * 1.4
		f.vel = f.vel:Lerp(want + jitter, math.min(1, dt * 3))
		f.pos += f.vel * dt
		local flap = math.sin(now * B.FlapRate * math.pi * 2 + f.phase)
		local bob = flap * 0.06
		local flat = Vector3.new(f.vel.X, 0, f.vel.Z)
		local facing = if flat.Magnitude > 0.05 then CFrame.lookAt(f.pos, f.pos + flat) else CFrame.new(f.pos)
		local bodyCF = facing * CFrame.new(0, bob, 0) * CFrame.Angles(math.rad(-12), 0, 0)
		f.body.CFrame = bodyCF
		local angle = math.rad(15 + 55 * (flap * 0.5 + 0.5))
		for _, w in f.wings do
			w.part.CFrame = bodyCF * CFrame.Angles(0, 0, angle * w.side) * w.rest
		end
	end
end)
