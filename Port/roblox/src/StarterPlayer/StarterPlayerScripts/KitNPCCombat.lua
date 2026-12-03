-- KIT NPC COMBAT (client): armed, stationary KitAnimator NPCs within 70 studs of the local player aim with the
-- AnimationKit Aim loop instead of the generic combat idle. KitNPCAnimator reads the AutoAim attribute and blends
-- into Aim; moving or distant NPCs clear it and return to Walk/Run/IdleCombat.
local Players = game:GetService("Players")
local player = Players.LocalPlayer

local function tick()
	local c = player.Character
	local root = c and c:FindFirstChild("HumanoidRootPart")
	if not root then return end
	for _, m in ipairs(workspace:GetDescendants()) do
		if m:IsA("Model") and m:GetAttribute("KitAnimator") == true then
			local hum = m:FindFirstChildOfClass("Humanoid")
			local nroot = m:FindFirstChild("HumanoidRootPart")
			local armed = m:FindFirstChild("Pistol") ~= nil or m:FindFirstChild("Gun") ~= nil or m:FindFirstChild("Rifle") ~= nil
			if hum and nroot and hum.Health > 0 then
				local dist = (nroot.Position - root.Position).Magnitude
				local speed = Vector3.new(nroot.AssemblyLinearVelocity.X, 0, nroot.AssemblyLinearVelocity.Z).Magnitude
				m:SetAttribute("AutoAim", armed and dist < 70 and speed < 1.5)
			end
		end
	end
end

tick()
task.spawn(function()
	while true do
		task.wait(0.5)
		tick()
	end
end)

