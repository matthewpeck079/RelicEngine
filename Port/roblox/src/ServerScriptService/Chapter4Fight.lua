-- CHAPTER 4 FIGHT (server): Roman's mercenaries board the U-boat. Three of them hold the corridor; clear them
-- and the torpedo-room hatch opens for the escape. Studio-only test hook: ForceStart.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ServerStorage = game:GetService("ServerStorage")
local RunService = game:GetService("RunService")
local Debris = game:GetService("Debris")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local RigJoints = require(Shared:WaitForChild("RigJoints"))
local Net = require(Shared:WaitForChild("Net"))
local Attr = Names.Attr

local ROOT = workspace:WaitForChild("Chapter3")
local END_TRIGGER = ROOT:WaitForChild("Ch4_End")
END_TRIGGER:SetAttribute(Attr.Chapter, nil)

local FIRE_SOUND = 74125264456927
local DAMAGE = 6
local SPREAD = 5
local HEALTH = 80

local folder = workspace:FindFirstChild("Mercenaries")
if not folder then
	folder = Instance.new("Folder")
	folder.Name = "Mercenaries"
	folder.Parent = workspace
end

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Exclude
rayParams.FilterDescendantsInstances = { folder }

local template: Model? = nil
local animateTemplate: LocalScript? = nil

local function buildTemplate(): Model
	local desc = Instance.new("HumanoidDescription")
	desc.HeadColor = Color3.fromRGB(120, 92, 70)
	desc.TorsoColor = Color3.fromRGB(34, 36, 36)
	desc.LeftArmColor = Color3.fromRGB(34, 36, 36)
	desc.RightArmColor = Color3.fromRGB(34, 36, 36)
	desc.LeftLegColor = Color3.fromRGB(40, 42, 40)
	desc.RightLegColor = Color3.fromRGB(40, 42, 40)
	local model = Players:CreateHumanoidModelFromDescription(desc, Enum.HumanoidRigType.R15)
	model.Name = "MercRig"
	for _, c in ipairs(model:GetChildren()) do
		if c:IsA("Accessory") or c:IsA("Clothing") then c:Destroy() end
	end
	local head = model:FindFirstChild("Head")
	if head then
		local cap = Instance.new("Part")
		cap.Name = "Balaclava"
		cap.Size = Vector3.new(1.3, 0.48, 1.3)
		cap.Color = Color3.fromRGB(28, 30, 30)
		cap.Material = Enum.Material.Fabric
		cap.CanCollide, cap.CanQuery, cap.CanTouch = false, false, false
		cap.Massless = true
		cap.CFrame = head.CFrame * CFrame.new(0, 0.38, 0.03)
		local w = Instance.new("WeldConstraint")
		w.Part0 = head
		w.Part1 = cap
		w.Parent = cap
		cap.Parent = model
	end
	local hand = model:FindFirstChild("RightHand")
	if hand then
		local gun = Instance.new("Part")
		gun.Name = "Pistol"
		gun.Size = Vector3.new(0.28, 0.28, 1.1)
		gun.Color = Color3.fromRGB(26, 26, 28)
		gun.Material = Enum.Material.Metal
		gun.CanCollide, gun.CanQuery, gun.CanTouch = false, false, false
		gun.Massless = true
		gun.CFrame = hand.CFrame * CFrame.new(0, -0.35, -0.45) * CFrame.Angles(math.rad(90), 0, 0)
		local w = Instance.new("WeldConstraint")
		w.Part0 = hand
		w.Part1 = gun
		w.Parent = gun
		gun.Parent = model
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	if hum then
		hum.MaxHealth = HEALTH
		hum.Health = HEALTH
		hum.WalkSpeed = 8
		hum.BreakJointsOnDeath = true
		hum.DisplayDistanceType = Enum.HumanoidDisplayDistanceType.None
	end
	RigJoints.toMotor6D(model)
	model:SetAttribute("KitAnimator", true)
	return model
end

local function ensureTemplate()
	if template then return end
	template = buildTemplate()
	for _, p in ipairs(Players:GetPlayers()) do
		local ch = p.Character
		local anim = ch and ch:FindFirstChild("Animate")
		if anim and anim:IsA("LocalScript") then
			animateTemplate = anim
			break
		end
	end
	template.Parent = ServerStorage
end

type Merc = {
	model: Model,
	hum: Humanoid,
	root: BasePart,
	head: BasePart,
	post: Vector3,
	state: string,
	peekAt: number,
	nextPeek: number,
	nextShot: number,
	alive: boolean,
}

local mercs: { Merc } = {}
local activePlayer: Player? = nil
local started = false
local cleared = false
local lastHitAt: { [Humanoid]: number } = {}

local function playerTarget(): (Model?, Humanoid?, BasePart?)
	local p = activePlayer
	local ch = p and p.Character
	local hum = ch and ch:FindFirstChildOfClass("Humanoid")
	local root = ch and ch:FindFirstChild("HumanoidRootPart")
	if hum and root and hum.Health > 0 then
		return ch, hum, root
	end
	return nil
end

local function spawnMerc(at: Vector3, post: Vector3, i: number)
	ensureTemplate()
	if not template then return end
	local model = template:Clone()
	model.Name = "Mercenary"
	model.Parent = folder
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("BasePart") then d.Anchored = false end
	end
	model:PivotTo(CFrame.lookAt(at, Vector3.new(at.X - 4, at.Y, at.Z)))
	if animateTemplate then
		local a = animateTemplate:Clone()
		a.Parent = model
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	local root = model:FindFirstChild("HumanoidRootPart")
	local head = model:FindFirstChild("Head")
	if not (hum and root and head) then
		model:Destroy()
		return
	end
	model.PrimaryPart = root
	local merc: Merc = {
		model = model,
		hum = hum,
		root = root,
		head = head,
		post = post,
		state = "hold",
		peekAt = 0,
		nextPeek = os.clock() + 1.4 + i * 0.5,
		nextShot = 0,
		alive = true,
	}
	hum.Died:Connect(function()
		merc.alive = false
		local at2 = root.Position
		task.delay(0.7, function()
			-- ammo drop (same grant path as the ship)
			local core = Instance.new("Part")
			core.Name = "AmmoDrop"
			core.Size = Vector3.new(0.8, 0.45, 0.55)
			core.Material = Enum.Material.Metal
			core.Color = Color3.fromRGB(78, 68, 46)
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
			local light = Instance.new("PointLight")
			light.Brightness = 1.6
			light.Range = 8
			light.Color = Color3.fromRGB(255, 200, 120)
			light.Parent = glow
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
		task.delay(5, function()
			if merc.model.Parent then merc.model:Destroy() end
		end)
	end)
	table.insert(mercs, merc)
end

local function shoot(merc: Merc)
	local ch, hum, target = playerTarget()
	if not (ch and hum and target) then return end
	local p = activePlayer
	if p and p:GetAttribute(Attr.InCutscene) == true then return end
	local now = os.clock()
	if now < merc.nextShot then return end
	merc.nextShot = now + 0.5
	local origin = merc.head.Position
	local aim = target.Position + Vector3.new(0, 0.2, 0)
	local dir = (aim - origin)
	if dir.Magnitude < 3 then return end
	dir = dir.Unit
	local yaw = math.rad((math.random() - 0.5) * 2 * SPREAD)
	local pitch = math.rad((math.random() - 0.5) * 2 * SPREAD * 0.7)
	dir = (CFrame.Angles(0, yaw, 0) * CFrame.Angles(pitch, 0, 0) * dir).Unit
	rayParams.FilterDescendantsInstances = { folder, workspace:FindFirstChild("LocalDebris") }
	local hit = workspace:Raycast(origin, dir * 200, rayParams)
	local stop = if hit then hit.Position else origin + dir * 200
	local len = (stop - origin).Magnitude
	local tracer = Instance.new("Part")
	tracer.Anchored = true
	tracer.CanCollide, tracer.CanQuery, tracer.CanTouch = false, false, false
	tracer.Material = Enum.Material.Neon
	tracer.Color = Color3.fromRGB(255, 214, 150)
	tracer.Transparency = 0.3
	tracer.Size = Vector3.new(0.07, 0.07, len)
	tracer.CFrame = CFrame.lookAt(origin + (stop - origin) * 0.5, stop)
	tracer.Parent = workspace
	Debris:AddItem(tracer, 0.05)
	local flash = Instance.new("PointLight")
	flash.Brightness = 3
	flash.Range = 8
	flash.Color = Color3.fromRGB(255, 200, 120)
	flash.Parent = merc.head
	Debris:AddItem(flash, 0.05)
	local s = Instance.new("Sound")
	s.SoundId = "rbxassetid://" .. FIRE_SOUND
	s.Volume = 0.5
	s.RollOffMaxDistance = 120
	s.Parent = merc.head
	s:Play()
	Debris:AddItem(s, 1.5)
	if hit and ch then
		local model = hit.Instance:FindFirstAncestorOfClass("Model")
		if model == ch and (not p or p:GetAttribute(Attr.InCutscene) ~= true) then
			hum:TakeDamage(DAMAGE)
		end
	end
end

local function updateMerc(merc: Merc, now: number)
	if not merc.alive or not merc.model.Parent then return end
	local ch, hum, target = playerTarget()
	if not (ch and target) then
		merc.hum:MoveTo(merc.post)
		return
	end
	local p = activePlayer
	local inCutscene = p and p:GetAttribute(Attr.InCutscene) == true
	if inCutscene then
		merc.hum:MoveTo(merc.post)
		return
	end
	local my = merc.root.Position
	local dist = (target.Position - my).Magnitude
	merc.root.CFrame = CFrame.lookAt(merc.root.Position, Vector3.new(target.Position.X, merc.root.Position.Y, target.Position.Z))
	local state = merc.state
	if state == "hold" then
		merc.hum:MoveTo(merc.post)
		if now >= merc.nextPeek then
			local side = if target.Position.Z > merc.post.Z then 1 else -1
			merc.state = "peek"
			merc.peekAt = now
			merc.hum:MoveTo(merc.post + Vector3.new(0, 0, side * 1.6))
		end
	elseif state == "peek" then
		local el = now - merc.peekAt
		if el > 0.4 then
			local dir = (target.Position + Vector3.new(0, 0.4, 0) - merc.head.Position).Unit
			rayParams.FilterDescendantsInstances = { folder, workspace:FindFirstChild("LocalDebris") }
			local los = workspace:Raycast(merc.head.Position, dir * 200, rayParams)
			if los and ch and los.Instance:IsDescendantOf(ch) then
				shoot(merc)
			end
		end
		if el > 1.6 then
			merc.state = "hold"
			merc.hum:MoveTo(merc.post)
			merc.nextPeek = now + 2.2 + math.random() * 1.4
		end
	end
end

local function aliveCount(): number
	local n = 0
	for _, m in ipairs(mercs) do
		if m.alive and m.model.Parent then n += 1 end
	end
	return n
end

local function clearFight()
	if cleared then return end
	cleared = true
	END_TRIGGER:SetAttribute(Attr.Chapter, 19)
	local p = activePlayer
	local ch = p and p.Character
	if ch then
		ch:SetAttribute(Attr.Prompt, "GET TO THE TORPEDO TUBE")
		ch:SetAttribute(Attr.PromptKey, "W")
	end
end

local function beginFight(p: Player)
	if started then return end
	started = true
	activePlayer = p
	spawnMerc(Vector3.new(7032, 7.8, -1.5), Vector3.new(7032, 7.8, -1.5), 1)
	spawnMerc(Vector3.new(7042, 7.8, 1.8), Vector3.new(7042, 7.8, 1.8), 2)
	spawnMerc(Vector3.new(7050, 7.8, -2), Vector3.new(7050, 7.8, -2), 3)
	-- respawn mid-corridor if the player goes down
	local events = ServerStorage:FindFirstChild("CourseEvents")
	local setCp = events and events:FindFirstChild("SetCheckpoint")
	if setCp and setCp:IsA("BindableEvent") then
		setCp:Fire(p, 1902)
	end
end

local function watch(p: Player)
	task.spawn(function()
		while p.Parent and not started do
			task.wait(0.5)
			local cp = p:GetAttribute(Attr.Checkpoint)
			if cp == 1901 or cp == 1902 then
				local ch = p.Character
				local hum = ch and ch:FindFirstChildOfClass("Humanoid")
				if hum and hum.Health > 0 and p:GetAttribute(Attr.InCutscene) ~= true then
					task.wait(1.2)
					if not started then beginFight(p) end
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
	local now = os.clock()
	for _, m in ipairs(mercs) do
		updateMerc(m, now)
	end
	if aliveCount() == 0 then
		clearFight()
	end
end)

script:GetAttributeChangedSignal("ForceStart"):Connect(function()
	if script:GetAttribute("ForceStart") ~= true then return end
	script:SetAttribute("ForceStart", nil)
	local p = Players:GetPlayers()[1]
	if p then beginFight(p) end
end)
script:GetAttributeChangedSignal("KillAll"):Connect(function()
	if script:GetAttribute("KillAll") ~= true then return end
	script:SetAttribute("KillAll", nil)
	for _, m in ipairs(mercs) do
		if m.alive then m.hum.Health = 0 end
	end
end)
