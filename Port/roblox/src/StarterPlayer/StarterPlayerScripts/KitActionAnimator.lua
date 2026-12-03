--!strict
-- KIT ACTION ANIMATOR (client): plays one-shot AnimationKit clips on the local player on top of Locomotion/GunPose.
-- Trigger with a character attribute: char:SetAttribute("KitAction", "Melee") (or GrenadeThrow, CoverBlindFire,
-- Vault, Leap, Takedown, Pickup, Death...). The attribute is cleared after it is read so the same action can repeat.
-- Death plays automatically. The action writes KitActionCurrent while it is running, so other scripts can inspect it.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local RS = game:GetService("ReplicatedStorage")
local Kit = require(RS:WaitForChild("Shared"):WaitForChild("AnimationKit"))

local player = Players.LocalPlayer
local char: Model? = nil
local hum: Humanoid? = nil
local joints: { [string]: any } = {}
local clipId: string? = nil
local clipT = 0
local clipDur = 0

local function collect(c: Model)
	joints = {}
	for _, d in ipairs(c:GetDescendants()) do
		if d:IsA("Motor6D") or d:IsA("AnimationConstraint") then
			joints[d.Name] = d
		end
	end
end

local function play(id: string)
	local clip = Kit.Clips[id]
	if not clip then return end
	clipId = id
	clipT = 0
	clipDur = clip.Length
	if char then char:SetAttribute("KitActionCurrent", id) end
end

local function onActionChanged(value: any)
	if value == nil or value == "" then return end
	play(tostring(value))
	if char then char:SetAttribute("KitAction", "") end
end

local function bind(c: Model)
	char = c
	hum = c:WaitForChild("Humanoid") :: Humanoid
	collect(c)
	task.defer(function() collect(c) end)
	c:GetAttributeChangedSignal("KitAction"):Connect(function()
		onActionChanged(c:GetAttribute("KitAction"))
	end)
	hum.Died:Connect(function()
		play("Death")
	end)
end

if player.Character then bind(player.Character) end
player.CharacterAdded:Connect(bind)

local function apply(pose)
	for name, ang in pose do
		local j = joints[name]
		if j then
			if name == "Root" then
				j.Transform = CFrame.new(0, ang[2], 0) * CFrame.Angles(math.rad(ang[1]), 0, math.rad(ang[3]))
			else
				j.Transform = CFrame.Angles(math.rad(ang[1]), math.rad(ang[2]), math.rad(ang[3]))
			end
		end
	end
end

RunService:BindToRenderStep("KitActionAnimator", Enum.RenderPriority.Character.Value + 200, function(dt)
	if not (char and char.Parent and clipId) then return end
	clipT += math.min(dt, 0.05)
	if clipT >= clipDur then
		clipId = nil
		if char then char:SetAttribute("KitActionCurrent", "") end
		return
	end
	apply(Kit.sample(clipId, clipT))
end)

