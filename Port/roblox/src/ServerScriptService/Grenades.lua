-- GRENADES (server): the Mk-NDI. Four per life, thrown with a lob, bouncing off the world, 2.3 s fuse.
-- The server owns the count and the blast; clients only ask for a throw and play the count-back.
--   ReplicatedStorage.Remotes.Grenade   ("throw", origin, direction)
--   back to the thrower:                ("count", n)
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local Debris = game:GetService("Debris")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Net = require(Shared:WaitForChild("Net"))

local Remotes = ReplicatedStorage:WaitForChild("Remotes")
local ev = Remotes:FindFirstChild("Grenade")
if not ev then
	ev = Instance.new("RemoteEvent")
	ev.Name = "Grenade"
	ev.Parent = Remotes
end

local MAX = 4
local FUSE = 2.3
local SPEED = 56
local RADIUS = 17
local DAMAGE = 95
local count = {} -- [player] = grenades left
local lastThrow = {}

local function publish(plr)
	ev:FireClient(plr, "count", count[plr] or 0)
end

local function explode(at: Vector3, thrower: Player)
	local chars = {}
	for _, part in ipairs(workspace:GetPartBoundsInRadius(at, RADIUS)) do
		local model = part:FindFirstAncestorOfClass("Model")
		local hum = model and model:FindFirstChildOfClass("Humanoid")
		if hum and hum.Health > 0 and not chars[hum] then
			chars[hum] = true
			local root = model:FindFirstChild("HumanoidRootPart")
			if root then
				local d = (root.Position - at).Magnitude
				local falloff = math.clamp(1 - d / RADIUS, 0, 1)
				local dmg = DAMAGE * falloff * falloff
				if model == (thrower.Character or false) then
					dmg *= 0.5 -- your own grenade still bites
				end
				if dmg > 1 then
					hum:TakeDamage(dmg)
				end
			end
		end
	end

	-- the blast: a bright ball, a light, smoke and a little debris, all replicated, gone in a couple of seconds
	local ball = Instance.new("Part")
	ball.Shape = Enum.PartType.Ball
	ball.Anchored = true
	ball.CanCollide, ball.CanQuery, ball.CanTouch = false, false, false
	ball.Material = Enum.Material.Neon
	ball.Color = Color3.fromRGB(255, 168, 78)
	ball.Size = Vector3.new(4, 4, 4)
	ball.CFrame = CFrame.new(at)
	ball.Parent = workspace
	local light = Instance.new("PointLight")
	light.Brightness = 14
	light.Range = 48
	light.Color = Color3.fromRGB(255, 160, 70)
	light.Parent = ball
	local smoke = Instance.new("ParticleEmitter")
	smoke.Color = ColorSequence.new(Color3.fromRGB(48, 44, 40))
	smoke.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 5), NumberSequenceKeypoint.new(1, 22) })
	smoke.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.15), NumberSequenceKeypoint.new(1, 1) })
	smoke.Lifetime = NumberRange.new(1.8, 3.2)
	smoke.Speed = NumberRange.new(12, 26)
	smoke.SpreadAngle = Vector2.new(180, 180)
	smoke.Rate = 0
	smoke.Parent = ball
	smoke:Emit(36)
	local fire = Instance.new("ParticleEmitter")
	fire.Color = ColorSequence.new(Color3.fromRGB(255, 190, 90))
	fire.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 3), NumberSequenceKeypoint.new(1, 0.4) })
	fire.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0), NumberSequenceKeypoint.new(1, 1) })
	fire.Lifetime = NumberRange.new(0.25, 0.5)
	fire.Speed = NumberRange.new(6, 16)
	fire.SpreadAngle = Vector2.new(180, 180)
	fire.Rate = 0
	fire.Parent = ball
	fire:Emit(28)
	task.delay(0.35, function()
		ball.Size = Vector3.new(16, 16, 16)
		ball.Transparency = 0.55
	end)
	task.delay(1.2, function()
		ball.Transparency = 1
		light.Enabled = false
	end)
	task.delay(3.5, function()
		ball:Destroy()
	end)
end

local function throw(plr, origin, dir)
	local now = os.clock()
	if now - (lastThrow[plr] or 0) < 0.6 then return end
	if (count[plr] or 0) <= 0 then return end
	local char = plr.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	if not (hum and hum.Health > 0) then return end
	if char:GetAttribute("Climbing") == true then return end
	lastThrow[plr] = now
	count[plr] -= 1
	publish(plr)

	local ball = Instance.new("Part")
	ball.Name = "MkNDI"
	ball.Shape = Enum.PartType.Ball
	ball.Size = Vector3.new(0.7, 0.7, 0.7)
	ball.Material = Enum.Material.Metal
	ball.Color = Color3.fromRGB(64, 74, 52)
	ball.CanCollide = true
	ball.CFrame = CFrame.new(origin)
	ball:SetAttribute("Thrower", plr.UserId)
	ball.Parent = workspace
	ball.AssemblyLinearVelocity = dir.Unit * SPEED
	ball.AssemblyAngularVelocity = Vector3.new(math.random(-8, 8), math.random(-8, 8), math.random(-8, 8))
	local fuse = Instance.new("PointLight")
	fuse.Brightness = 0.6
	fuse.Range = 4
	fuse.Color = Color3.fromRGB(255, 60, 40)
	fuse.Parent = ball

	task.delay(FUSE, function()
		if ball.Parent then
			local at = ball.Position
			ball:Destroy()
			explode(at, plr)
		end
	end)
	Debris:AddItem(ball, FUSE + 5)
end

ev.OnServerEvent:Connect(function(plr, kind, origin, dir)
	if kind ~= "throw" then return end
	if not Net.allow(plr, "grenade", 0.5) then return end
	if not (Net.isVector(origin) and Net.isVector(dir) and dir.Magnitude > 0.5) then return end
	local char = plr.Character
	local head = char and char:FindFirstChild("Head")
	if not head then return end
	if (origin - head.Position).Magnitude > 6 then return end
	throw(plr, origin, dir)
end)

local function onPlayer(plr)
	count[plr] = MAX
	plr.CharacterAdded:Connect(function()
		count[plr] = MAX
		task.defer(publish, plr)
	end)
	task.defer(publish, plr)
end
for _, p in ipairs(Players:GetPlayers()) do onPlayer(p) end
Players.PlayerAdded:Connect(onPlayer)
Players.PlayerRemoving:Connect(function(p)
	count[p] = nil
	lastThrow[p] = nil
end)
