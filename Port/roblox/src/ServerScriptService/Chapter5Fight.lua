-- CHAPTER 5 FIGHT (server): the fortress courtyard garrison. Three riflemen hold the yard; clear them and the
-- keep door opens for the closing cutscene.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ServerStorage = game:GetService("ServerStorage")
local RunService = game:GetService("RunService")
local Debris = game:GetService("Debris")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local RigJoints = require(Shared:WaitForChild("RigJoints"))
local Attr = Names.Attr

local ROOT = workspace:WaitForChild("Chapter5")
local END_TRIGGER = ROOT:WaitForChild("Ch5_End")
END_TRIGGER:SetAttribute(Attr.Chapter, nil)

local DAMAGE = 7
local HEALTH = 90
local folder = workspace:FindFirstChild("Garrison")
if not folder then
	folder = Instance.new("Folder")
	folder.Name = "Garrison"
	folder.Parent = workspace
end

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Exclude
rayParams.FilterDescendantsInstances = { folder }

local template: Model? = nil
local function ensureTemplate()
	if template then return end
	local desc = Instance.new("HumanoidDescription")
	desc.HeadColor = Color3.fromRGB(120, 92, 70)
	desc.TorsoColor = Color3.fromRGB(52, 48, 42)
	desc.LeftArmColor = Color3.fromRGB(52, 48, 42)
	desc.RightArmColor = Color3.fromRGB(52, 48, 42)
	desc.LeftLegColor = Color3.fromRGB(40, 42, 40)
	desc.RightLegColor = Color3.fromRGB(40, 42, 40)
	local model = Players:CreateHumanoidModelFromDescription(desc, Enum.HumanoidRigType.R15)
	model.Name = "GarrisonRig"
	for _, c in ipairs(model:GetChildren()) do
		if c:IsA("Accessory") or c:IsA("Clothing") then c:Destroy() end
	end
	local head = model:FindFirstChild("Head")
	if head then
		local cap = Instance.new("Part")
		cap.Name = "Cap"
		cap.Size = Vector3.new(1.3, 0.42, 1.3)
		cap.Color = Color3.fromRGB(70, 58, 42)
		cap.Material = Enum.Material.Fabric
		cap.CanCollide, cap.CanQuery, cap.CanTouch = false, false, false
		cap.Massless = true
		cap.CFrame = head.CFrame * CFrame.new(0, 0.38, 0.02)
		local w = Instance.new("WeldConstraint")
		w.Part0 = head
		w.Part1 = cap
		w.Parent = cap
		cap.Parent = model
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	if hum then
		hum.MaxHealth = HEALTH
		hum.Health = HEALTH
		hum.WalkSpeed = 0
		hum.BreakJointsOnDeath = true
		hum.DisplayDistanceType = Enum.HumanoidDisplayDistanceType.None
	end
	RigJoints.toMotor6D(model)
	model:SetAttribute("KitAnimator", true)
	template = model
	template.Parent = ServerStorage
end

type Guard = { model: Model, hum: Humanoid, head: BasePart, nextShot: number, alive: boolean }
local guards: { Guard } = {}
local activePlayer: Player? = nil
local started, cleared = false, false

local function target(): (Model?, Humanoid?, BasePart?)
	local p = activePlayer
	local ch = p and p.Character
	local hum = ch and ch:FindFirstChildOfClass("Humanoid")
	local root = ch and ch:FindFirstChild("HumanoidRootPart")
	if hum and root and hum.Health > 0 then return ch, hum, root end
	return nil
end

local function spawnGuard(at: Vector3, look: Vector3, i: number)
	ensureTemplate()
	if not template then return end
	local model = template:Clone()
	model.Name = "Garrison"
	model.Parent = folder
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("BasePart") then d.Anchored = false end
	end
	model:PivotTo(CFrame.lookAt(at, look))
	local hum = model:FindFirstChildOfClass("Humanoid")
	local head = model:FindFirstChild("Head")
	local root = model:FindFirstChild("HumanoidRootPart")
	if not (hum and head and root) then model:Destroy() return end
	model.PrimaryPart = root
	local g: Guard = { model = model, hum = hum, head = head, nextShot = os.clock() + 1.2 + i * 0.4, alive = true }
	hum.Died:Connect(function()
		g.alive = false
		local at2 = root.Position
		task.delay(6, function() if model.Parent then model:Destroy() end end)
		-- ammo drop
		task.delay(0.6, function()
			local core = Instance.new("Part")
			core.Name = "AmmoDrop"
			core.Size = Vector3.new(0.8, 0.45, 0.55)
			core.Material = Enum.Material.Metal
			core.Color = Color3.fromRGB(80, 70, 48)
			core.CFrame = CFrame.new(at2 + Vector3.new(0, 0.8, 0))
			core.Anchored = true
			core.CanCollide = false
			core.Parent = workspace
			local glow = Instance.new("Part")
			glow.Shape = Enum.PartType.Ball
			glow.Size = Vector3.new(0.22, 0.22, 0.22)
			glow.Material = Enum.Material.Neon
			glow.Color = Color3.fromRGB(255, 206, 120)
			glow.Anchored = true
			glow.CanCollide = false
			glow.CFrame = core.CFrame * CFrame.new(0, 0.3, 0)
			glow.Parent = core
			local l = Instance.new("PointLight")
			l.Brightness = 1.6
			l.Range = 8
			l.Color = Color3.fromRGB(255, 200, 120)
			l.Parent = glow
			core.Touched:Connect(function(hit)
				if not core.Parent then return end
				local m = hit:FindFirstAncestorOfClass("Model")
				local plr = m and Players:GetPlayerFromCharacter(m)
				if not plr then return end
				local admin = ServerStorage:FindFirstChild("WeaponsAdmin")
				if admin and admin:IsA("BindableFunction") and admin:Invoke("grant", plr, 8) then
					core:Destroy()
				end
			end)
			Debris:AddItem(core, 30)
		end)
	end)
	table.insert(guards, g)
end

local function shoot(g: Guard)
	local ch, hum, root = target()
	if not (ch and hum and root) then return end
	local p = Players:GetPlayerFromCharacter(ch)
	if p and p:GetAttribute(Attr.InCutscene) == true then return end
	local now = os.clock()
	if now < g.nextShot then return end
	g.nextShot = now + 1.1
	local origin = g.head.Position
	local aim = root.Position + Vector3.new(0, 0.3, 0)
	local dir = (aim - origin)
	if dir.Magnitude < 4 then return end
	dir = dir.Unit
	local yaw = math.rad((math.random() - 0.5) * 9)
	local pitch = math.rad((math.random() - 0.5) * 6)
	dir = (CFrame.Angles(0, yaw, 0) * CFrame.Angles(pitch, 0, 0) * dir).Unit
	rayParams.FilterDescendantsInstances = { folder, workspace:FindFirstChild("LocalDebris") }
	local hit = workspace:Raycast(origin, dir * 240, rayParams)
	local stop = if hit then hit.Position else origin + dir * 240
	local tracer = Instance.new("Part")
	tracer.Anchored = true
	tracer.CanCollide, tracer.CanQuery, tracer.CanTouch = false, false, false
	tracer.Material = Enum.Material.Neon
	tracer.Color = Color3.fromRGB(255, 214, 150)
	tracer.Transparency = 0.3
	tracer.Size = Vector3.new(0.07, 0.07, (stop - origin).Magnitude)
	tracer.CFrame = CFrame.lookAt(origin + (stop - origin) * 0.5, stop)
	tracer.Parent = workspace
	Debris:AddItem(tracer, 0.06)
	local light = Instance.new("PointLight")
	light.Brightness = 3
	light.Range = 8
	light.Color = Color3.fromRGB(255, 200, 120)
	light.Parent = g.head
	Debris:AddItem(light, 0.05)
	if hit and ch then
		local m = hit.Instance:FindFirstAncestorOfClass("Model")
		if m == ch and (not p or p:GetAttribute(Attr.InCutscene) ~= true) then hum:TakeDamage(DAMAGE) end
	end
end

local function alive(): number
	local n = 0
	for _, g in ipairs(guards) do if g.alive and g.model.Parent then n += 1 end end
	return n
end

local function clear()
	if cleared then return end
	cleared = true
	END_TRIGGER:SetAttribute(Attr.Chapter, 5)
	local p = activePlayer
	local ch = p and p.Character
	if ch then
		ch:SetAttribute(Attr.Prompt, "GET TO THE KEEP")
		ch:SetAttribute(Attr.PromptKey, "W")
	end
end

local function begin(p: Player)
	if started then return end
	started = true
	activePlayer = p
	spawnGuard(Vector3.new(7985, 3, 55), Vector3.new(8000, 3, 40), 1)
	spawnGuard(Vector3.new(8015, 3, 66), Vector3.new(8000, 3, 40), 2)
	spawnGuard(Vector3.new(8000, 3, 82), Vector3.new(8000, 3, 55), 3)
	local events = ServerStorage:FindFirstChild("CourseEvents")
	local setCp = events and events:FindFirstChild("SetCheckpoint")
	if setCp and setCp:IsA("BindableEvent") then setCp:Fire(p, 502) end
end

local function watch(p: Player)
	task.spawn(function()
		while p.Parent and not started do
			task.wait(0.5)
			local cp = p:GetAttribute(Attr.Checkpoint)
			if cp == 501 or cp == 502 then
				local ch = p.Character
				local hum = ch and ch:FindFirstChildOfClass("Humanoid")
				if hum and hum.Health > 0 and p:GetAttribute(Attr.InCutscene) ~= true then
					task.wait(1.2)
					if not started then begin(p) end
					break
				end
			end
		end
	end)
end
for _, p in ipairs(Players:GetPlayers()) do watch(p) end
Players.PlayerAdded:Connect(watch)

RunService.Heartbeat:Connect(function()
	if not started or cleared then return end
	local p = activePlayer
	if p and p:GetAttribute(Attr.InCutscene) == true then return end
	for _, g in ipairs(guards) do
		if g.alive and g.model.Parent then shoot(g) end
	end
	if alive() == 0 then clear() end
end)

script:GetAttributeChangedSignal("ForceStart"):Connect(function()
	if script:GetAttribute("ForceStart") ~= true then return end
	script:SetAttribute("ForceStart", nil)
	local p = Players:GetPlayers()[1]
	if p then begin(p) end
end)
script:GetAttributeChangedSignal("KillAll"):Connect(function()
	if script:GetAttribute("KillAll") ~= true then return end
	script:SetAttribute("KillAll", nil)
	for _, g in ipairs(guards) do if g.alive then g.hum.Health = 0 end end
end)
