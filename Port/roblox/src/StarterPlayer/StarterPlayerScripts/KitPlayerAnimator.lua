-- KIT PLAYER ANIMATOR: replaces the player's standing idle with the keyframed AnimationKit Idle clip.
-- Runs after the character's normal animation step; it only takes over when the player is grounded, still, holstered,
-- not aiming and not climbing, so Locomotion keeps the walk/run and GunPose keeps the aim/reload.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local RS = game:GetService("ReplicatedStorage")
local Kit = require(RS:WaitForChild("Shared"):WaitForChild("AnimationKit"))

local player = Players.LocalPlayer
local camScript = script.Parent:WaitForChild("ShoulderCamera")

local char: Model? = nil
local hum: Humanoid? = nil
local root: BasePart? = nil
local joints: { [string]: any } = {}
local t = 0

local function bind(c: Model)
	char = c
	hum = c:WaitForChild("Humanoid") :: Humanoid
	root = c:WaitForChild("HumanoidRootPart") :: BasePart
	joints = {}
	task.defer(function()
		for _, d in ipairs(c:GetDescendants()) do
			if d:IsA("Motor6D") or d:IsA("AnimationConstraint") then
				joints[d.Name] = d
			end
		end
	end)
end
if player.Character then bind(player.Character) end
player.CharacterAdded:Connect(bind)

local function apply(pose)
	for name, ang in pose do
		local j = joints[name]
		if j then
			j.Transform = CFrame.Angles(math.rad(ang[1]), math.rad(ang[2]), math.rad(ang[3]))
		end
	end
end

RunService:BindToRenderStep("KitPlayerAnimator", Enum.RenderPriority.Character.Value + 100, function(dt)
	if not (char and hum and root and hum.Health > 0) then return end
	if player:GetAttribute("InCutscene") == true then return end
	if char:GetAttribute("Climbing") == true or hum.FloorMaterial == Enum.Material.Air then return end
	if (char:GetAttribute("GunState") or 0) ~= 0 then return end
	if camScript:GetAttribute("AimInput") == true then return end
	local v = root.AssemblyLinearVelocity
	if Vector3.new(v.X, 0, v.Z).Magnitude > 0.6 then return end
	if next(joints) == nil then
		for _, d in ipairs(char:GetDescendants()) do
			if d:IsA("Motor6D") or d:IsA("AnimationConstraint") then
				joints[d.Name] = d
			end
		end
	end
	t += dt
	apply(Kit.sample("Idle", t))
end)
