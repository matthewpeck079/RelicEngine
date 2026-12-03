-- KIT NPC ANIMATOR: drives every rig tagged KitAnimator (pirates, mercenaries, garrison) with the keyframed
-- AnimationKit Idle / Walk / Run cycles, replacing Roblox's default Animate. The server converts those rigs to
-- Motor6D and tags them, so the joints replicate and can be posed per client.
local RunService = game:GetService("RunService")
local RS = game:GetService("ReplicatedStorage")
local Kit = require(RS:WaitForChild("Shared"):WaitForChild("AnimationKit"))

local tracked = {}

local function build(model: Model)
	local hum = model:FindFirstChildOfClass("Humanoid")
	local root = model:FindFirstChild("HumanoidRootPart")
	if not (hum and root) then return nil end
	local anim = model:FindFirstChild("Animate")
	if anim and anim:IsA("LocalScript") then anim:Destroy() end
	local joints = {}
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("Motor6D") then joints[d.Name] = d end
	end
	if next(joints) == nil then return nil end
	local armed = model:FindFirstChild("Pistol") ~= nil or model:FindFirstChild("Gun") ~= nil or model:FindFirstChild("Rifle") ~= nil
	local entry = { hum = hum, root = root, joints = joints, t = 0, armed = armed, model = model }
	hum.Died:Connect(function()
		entry.dead = true
		entry.clip = "Death"
		entry.t = 0
		entry.prevClip = nil
		if model then model:SetAttribute("KitClip", "Death") end
	end)
	return entry
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("Model") and d:GetAttribute("KitAnimator") == true and not tracked[d] then
			local entry = build(d)
			if entry then tracked[d] = entry end
		end
	end
end
scan()
task.spawn(function()
	while true do
		task.wait(1.5)
		scan()
		for model in pairs(tracked) do
			if not model.Parent then tracked[model] = nil end
		end
	end
end)

local function apply(entry, pose)
	for name, joint in pairs(entry.joints) do
		if pose[name] == nil then joint.Transform = CFrame.identity end
	end
	for name, ang in pose do
		local j = entry.joints[name]
		if j then
			if name == "Root" then
				j.Transform = CFrame.new(0, ang[2], 0) * CFrame.Angles(math.rad(ang[1]), 0, math.rad(ang[3]))
			else
				j.Transform = CFrame.Angles(math.rad(ang[1]), math.rad(ang[2]), math.rad(ang[3]))
			end
		end
	end
end

RunService:BindToRenderStep("KitNPCAnimator", Enum.RenderPriority.Character.Value + 50, function(dt)
	dt = math.min(dt, 0.05)
	for _, entry in pairs(tracked) do
		if entry.dead then
			entry.t += dt
			apply(entry, Kit.sample("Death", math.min(entry.t, Kit.duration("Death"))))
		elseif entry.hum.Health > 0 then
			local v = entry.root.AssemblyLinearVelocity
			local speed = Vector3.new(v.X, 0, v.Z).Magnitude
			local forced = entry.hum.Parent and entry.hum.Parent:GetAttribute("ForceKitClip")
			local autoAim = entry.model and entry.model:GetAttribute("AutoAim") == true
			local idleClip = if entry.armed and autoAim then "Aim" elseif entry.armed then "IdleCombat" else "Idle"
			local clip = if typeof(forced) == "string" and forced ~= "" then forced elseif speed < 0.6 then idleClip elseif speed < 12 then "Walk" else "Run"
			-- crossfade the previous clip into the new one instead of hard-cutting
			local prev = rawget(entry, "clip")
			if prev ~= clip then
				if prev then
					entry.prevClip = prev
					entry.prevT = entry.t
					entry.blend = 0
				end
				entry.clip = clip
				entry.t = 0
				if entry.model then entry.model:SetAttribute("KitClip", clip) end
			end
			entry.t += dt
			local pose
			if entry.prevClip then
				entry.blend = math.min(1, (entry.blend or 0) + dt / 0.15)
				local a = entry.blend * entry.blend * (3 - 2 * entry.blend)
				pose = Kit.blend(entry.prevClip, entry.prevT, clip, entry.t, a)
				if entry.blend >= 1 then entry.prevClip = nil end
			else
				pose = Kit.sample(clip, entry.t)
			end
			apply(entry, pose)
		end
	end
end)
