-- GRENADES (client): G / L1 / NADE lobs an Mk-NDI along the camera, the U1 way.
-- The server owns the count (four per life) and the blast; this just asks for the throw and feeds the HUD pips,
-- which read the Grenades attribute on PistolClient.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ContextActionService = game:GetService("ContextActionService")

local Net = require(ReplicatedStorage:WaitForChild("Shared"):WaitForChild("Net"))
local ev = ReplicatedStorage:WaitForChild("Remotes"):WaitForChild("Grenade")
local player = Players.LocalPlayer
local camScript = script.Parent:WaitForChild("ShoulderCamera")
local pistol = script.Parent:WaitForChild("PistolClient")
local TB = require(script.Parent:WaitForChild("TouchButtons"))

local count = 4
local lastThrow = 0

local function publish(n)
	count = n
	pistol:SetAttribute("Grenades", n)
	TB.show("grenade", n > 0)
end

local function throw()
	local now = os.clock()
	if now - lastThrow < 0.6 or count <= 0 then return end
	if player:GetAttribute("InCutscene") == true then return end
	local char = player.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	local head = char and char:FindFirstChild("Head")
	if not (hum and head) or hum.Health <= 0 or hum.Sit then return end
	if char:GetAttribute("Climbing") == true then return end
	lastThrow = now
	char:SetAttribute("KitAction", "GrenadeThrow")
	local cam = workspace.CurrentCamera.CFrame
	local origin = head.Position + cam.LookVector * 1.2
	local dir = (cam.LookVector + Vector3.yAxis * 0.28).Unit
	ev:FireServer("throw", origin, dir)
end

ContextActionService:BindActionAtPriority("UC_Grenade", function(_, state)
	if state == Enum.UserInputState.Begin then
		throw()
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.KeyCode.G, Enum.KeyCode.ButtonL1)

TB.add("grenade", { label = "NADE", slot = 2, onPress = throw })

ev.OnClientEvent:Connect(function(kind, n)
	if kind == "count" and type(n) == "number" then
		publish(n)
	end
end)

player.CharacterAdded:Connect(function()
	lastThrow = 0
end)

publish(4)
