-- Server side of the climbing extras (requests come from ClimbController through ClimbActionEvent):
--   "piton", position, normal   -> a piton spike appears in a PitonWall part for everyone (removed after a while)
--   "crumble", part             -> a hold with the Crumble attribute shakes for that many seconds, falls, comes back later
--   "takedown", model           -> an NPC standing over a climbing player's hands gets pulled off the ledge
-- Every request is checked against where the player actually is; players can't be pulled, only NPCs.
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local RunService = game:GetService("RunService")
local Debris = game:GetService("Debris")
local TweenService = game:GetService("TweenService")

local event = Net.event("ClimbAction")

local PITON_LIFETIME = 10
local CRUMBLE_RESPAWN = 6
local MIN_GAP = 0.15

local crumbling = {}

local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude

local function characterOf(player)
	local ch = player.Character
	local hrp = ch and ch:FindFirstChild("HumanoidRootPart")
	local hum = ch and ch:FindFirstChildOfClass("Humanoid")
	if hrp and hum and hum.Health > 0 then
		return ch, hrp
	end
	return nil, nil
end

local function folder()
	local f = workspace:FindFirstChild("ClimbEffects")
	if not f then
		f = Instance.new("Folder")
		f.Name = "ClimbEffects"
		f.Parent = workspace
	end
	return f
end

local function dust(cf, color)
	local p = Instance.new("Part")
	p.Anchored, p.CanCollide, p.CanQuery, p.CanTouch = true, false, false, false
	p.Transparency = 1
	p.Size = Vector3.one * 0.2
	p.CFrame = cf
	local e = Instance.new("ParticleEmitter")
	e.Color = ColorSequence.new(color)
	e.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.25), NumberSequenceKeypoint.new(1, 0.9) })
	e.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.3), NumberSequenceKeypoint.new(1, 1) })
	e.Lifetime = NumberRange.new(0.4, 0.8)
	e.Speed = NumberRange.new(2, 5)
	e.SpreadAngle = Vector2.new(60, 60)
	e.Acceleration = Vector3.new(0, -6, 0)
	e.Rate = 0
	e.Parent = p
	p.Parent = folder()
	e:Emit(14)
	Debris:AddItem(p, 1.5)
end

local function placePiton(player, pos, normal)
	if typeof(pos) ~= "Vector3" or typeof(normal) ~= "Vector3" then
		return
	end
	local ch, hrp = characterOf(player)
	if not hrp or (hrp.Position - pos).Magnitude > 9 then
		return
	end
	normal = Vector3.new(normal.X, 0, normal.Z)
	if normal.Magnitude < 0.5 then
		return
	end
	normal = normal.Unit
	params.FilterDescendantsInstances = { ch, folder() }
	local hit = workspace:Raycast(pos + normal * 0.6, -normal * 1.4, params)
	if not (hit and hit.Instance:GetAttribute(Attr.PitonWall)) then
		return
	end
	local spike = Instance.new("Part")
	spike.Name = "Piton"
	spike.Anchored, spike.CanCollide, spike.CanQuery, spike.CanTouch = true, false, false, false
	spike.Size = Vector3.new(0.16, 0.16, 0.75)
	spike.Material = Enum.Material.Metal
	spike.Color = Color3.fromRGB(70, 72, 78)
	spike.CFrame = CFrame.lookAt(hit.Position + normal * 0.2, hit.Position + normal * 2)
	local ring = Instance.new("Part")
	ring.Name = "Ring"
	ring.Shape = Enum.PartType.Cylinder
	ring.Anchored, ring.CanCollide, ring.CanQuery, ring.CanTouch = true, false, false, false
	ring.Size = Vector3.new(0.08, 0.42, 0.42)
	ring.Material = Enum.Material.Metal
	ring.Color = Color3.fromRGB(150, 150, 156)
	ring.CFrame = spike.CFrame * CFrame.new(0, -0.12, -0.32) * CFrame.Angles(0, 0, math.pi / 2)
	ring.Parent = spike
	spike.Parent = folder()
	dust(CFrame.new(hit.Position + normal * 0.1), Color3.fromRGB(200, 188, 160))
	Debris:AddItem(spike, PITON_LIFETIME)
end

-- the white shine streak (band + texture) is welded onto the hold, so it falls and hides with it
local function setDecor(part, hidden, saved)
	for _, d in part:GetDescendants() do
		if d:IsA("BasePart") or d:IsA("Decal") then
			if hidden then
				saved[d] = d.Transparency
				d.Transparency = 1
			elseif saved[d] ~= nil then
				d.Transparency = saved[d]
			end
		end
	end
end

local function crumble(player, part)
	if typeof(part) ~= "Instance" or not part:IsA("BasePart") or not part:IsDescendantOf(workspace) then
		return
	end
	local dur = part:GetAttribute(Attr.Crumble)
	if type(dur) ~= "number" or crumbling[part] or part:GetAttribute(Attr.Crumbled) then
		return
	end
	local _, hrp = characterOf(player)
	if not hrp or (hrp.Position - part.Position).Magnitude > 12 then
		return
	end
	crumbling[part] = true
	part:SetAttribute(Attr.Crumbling, true)
	local home = part.CFrame
	local transparency = part.Transparency
	local decor = {}
	local t0 = os.clock()
	local conn
	conn = RunService.Heartbeat:Connect(function()
		local t = os.clock() - t0
		if not part.Parent then
			conn:Disconnect()
			crumbling[part] = nil
			return
		end
		if t < dur then
			-- shake harder and harder
			local amp = 0.03 + 0.09 * (t / dur)
			part.CFrame = home * CFrame.new((math.random() - 0.5) * amp * 2, (math.random() - 0.5) * amp * 2, 0)
				* CFrame.Angles(0, 0, (math.random() - 0.5) * amp)
			return
		end
		conn:Disconnect()
		-- give way: drop it, then hide it until it grows back
		part.CFrame = home
		part:SetAttribute(Attr.Crumbled, true)
		part.CanCollide = false
		part.Anchored = false
		dust(home, Color3.fromRGB(150, 120, 96))
		task.delay(0.9, function()
			if not part.Parent then
				return
			end
			part.Anchored = true
			part.Transparency = 1
			setDecor(part, true, decor)
			part.CanQuery = false
			part.CFrame = home
		end)
		task.delay(CRUMBLE_RESPAWN, function()
			if not part.Parent then
				return
			end
			part.Anchored = true
			part.CFrame = home
			part.CanQuery = true
			part.CanCollide = true
			part:SetAttribute(Attr.Crumbled, nil)
			part:SetAttribute(Attr.Crumbling, nil)
			setDecor(part, false, decor)
			TweenService:Create(part, TweenInfo.new(0.5), { Transparency = transparency }):Play()
			crumbling[part] = nil
		end)
	end)
end

local function takedown(player, model)
	if typeof(model) ~= "Instance" or not model:IsA("Model") or Players:GetPlayerFromCharacter(model) then
		return
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	local troot = model:FindFirstChild("HumanoidRootPart")
	if not (hum and troot and hum.Health > 0) or model:GetAttribute(Attr.BeingPulled) then
		return
	end
	local ch, hrp = characterOf(player)
	if not hrp or (ch:GetAttribute(Attr.ClimbPose) or "") == "" then
		return
	end
	if (hrp.Position - troot.Position).Magnitude > 9 or troot.Position.Y < hrp.Position.Y then
		return
	end
	model:SetAttribute(Attr.BeingPulled, true)
	-- matches the yank in the takedown clip
	task.delay(0.32, function()
		if not (troot.Parent and hrp.Parent) then
			return
		end
		pcall(function()
			troot:SetNetworkOwner(nil)
		end)
		hum.PlatformStand = true
		local out = Vector3.new(hrp.Position.X - troot.Position.X, 0, hrp.Position.Z - troot.Position.Z)
		out = if out.Magnitude > 0.05 then out.Unit else -troot.CFrame.LookVector
		troot.AssemblyLinearVelocity = out * 16 + Vector3.new(0, 6, 0)
		troot.AssemblyAngularVelocity = out:Cross(Vector3.yAxis) * -9
		task.delay(1.5, function()
			if hum.Parent then
				hum.Health = 0
			end
		end)
	end)
end

event.OnServerEvent:Connect(function(player, action, a, b)
	if type(action) ~= "string" or not Net.allow(player, "climb:" .. action, MIN_GAP) then
		return
	end
	if action == "piton" then
		placePiton(player, a, b)
	elseif action == "crumble" then
		crumble(player, a)
	elseif action == "takedown" then
		takedown(player, a)
	end
end)

