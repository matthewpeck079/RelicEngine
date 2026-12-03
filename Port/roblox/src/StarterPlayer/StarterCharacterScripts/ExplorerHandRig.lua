-- HAND RIG (client, per character): a tiny post-animation pass on the wrists.
-- Animations set the Motor6D Transforms first; then, every frame before physics, this clamps each wrist to a natural
-- range (moderate bend, almost no twist) so the hands never fold back or corkscrew through the forearm.
-- It stands down while the gun or climbing systems are posing the arms (they place the hands with IK themselves).
-- Costs a couple of CFrame ops per hand per frame.
local RunService = game:GetService("RunService")
local char = script.Parent

local WRIST_BEND = math.rad(35)  -- forward/back and side bend at the wrist
local WRIST_TWIST = math.rad(12) -- roll about the forearm

local function clamp(v, lim) return math.clamp(v, -lim, lim) end

local wrists = {}
for _, side in { "Left", "Right" } do
	local hand = char:WaitForChild(side .. "Hand", 10)
	local wrist = hand and hand:WaitForChild(side .. "Wrist", 10)
	if wrist and wrist:IsA("Motor6D") then table.insert(wrists, wrist) end
end

local function armsBusy(): boolean
	local gun = char:GetAttribute("GunState")
	return (type(gun) == "number" and gun ~= 0) or char:GetAttribute("Climbing") == true
end

RunService.PreSimulation:Connect(function()
	if armsBusy() then return end
	for _, m in wrists do
		if m.Parent then
			-- R15 limb frames: Y runs down the limb (twist); X and Z are the bend axes
			local t = m.Transform
			local rx, ry, rz = t:ToEulerAnglesYXZ()
			m.Transform = CFrame.new(t.Position) * CFrame.fromEulerAnglesYXZ(clamp(rx, WRIST_BEND), clamp(ry, WRIST_TWIST), clamp(rz, WRIST_BEND))
		end
	end
end)
