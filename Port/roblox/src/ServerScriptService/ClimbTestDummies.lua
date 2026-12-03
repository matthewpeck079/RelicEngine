-- Practice enemies for ledge pull-downs: a dummy stands on every part tagged "DummySpawn" (it faces the way the
-- part faces) and comes back a few seconds after it dies. Delete this script and the markers to remove them.
local Players = game:GetService("Players")
local CollectionService = game:GetService("CollectionService")

local RESPAWN = 4

local function spawnAt(marker)
	if not marker:IsDescendantOf(workspace) then
		return
	end
	local ok, model = pcall(function()
		local desc = Instance.new("HumanoidDescription")
		desc.HeadColor = Color3.fromRGB(204, 170, 140)
		desc.LeftArmColor = desc.HeadColor
		desc.RightArmColor = desc.HeadColor
		desc.TorsoColor = Color3.fromRGB(120, 40, 36)
		desc.LeftLegColor = Color3.fromRGB(52, 54, 62)
		desc.RightLegColor = desc.LeftLegColor
		return Players:CreateHumanoidModelFromDescription(desc, Enum.HumanoidRigType.R15)
	end)
	if not ok or not model then
		warn("ClimbTestDummies: couldn't build a dummy:", model)
		return
	end
	model.Name = "LedgeDummy"
	local hum = model:FindFirstChildOfClass("Humanoid")
	local hrp = model:FindFirstChild("HumanoidRootPart")
	hum.DisplayDistanceType = Enum.HumanoidDisplayDistanceType.None
	local top = marker.Position.Y + marker.Size.Y / 2
	local look = marker.CFrame.LookVector
	local pos = Vector3.new(marker.Position.X, top + hum.HipHeight + hrp.Size.Y / 2, marker.Position.Z)
	model:PivotTo(CFrame.lookAt(pos, pos + Vector3.new(look.X, 0, look.Z)))
	model.Parent = marker.Parent
	hum.Died:Connect(function()
		task.wait(RESPAWN)
		model:Destroy()
		spawnAt(marker)
	end)
end

for _, m in CollectionService:GetTagged("DummySpawn") do
	task.spawn(spawnAt, m)
end
CollectionService:GetInstanceAddedSignal("DummySpawn"):Connect(spawnAt)
