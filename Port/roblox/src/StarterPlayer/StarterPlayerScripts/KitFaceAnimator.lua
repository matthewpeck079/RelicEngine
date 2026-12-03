--!strict
-- KIT FACE ANIMATOR (client): the local player's eyelids are skin-coloured parts sitting over the eyes.
-- They stay transparent and become visible for ~0.1 s on a 4.1 s cycle, a blink that no joint animator can reset.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local player = Players.LocalPlayer
local char: Model? = nil
local parts: { [string]: BasePart } = {}

local function addLid(d: Instance)
	if d:IsA("BasePart") and (d.Name == "Eyelid_R" or d.Name == "Eyelid_L") then
		parts[d.Name] = d
	end
end

local function collect(c: Model)
	parts = {}
	for _, d in ipairs(c:GetDescendants()) do addLid(d) end
end

local function bind(c: Model)
	char = c
	collect(c)
	c.DescendantAdded:Connect(addLid)
	task.spawn(function()
		while char == c and c.Parent do
			task.wait(1)
			collect(c)
		end
	end)
end

if player.Character then bind(player.Character) end
player.CharacterAdded:Connect(bind)

RunService:BindToRenderStep("KitFaceAnimator", Enum.RenderPriority.Character.Value + 300, function()
	if not char or char.Parent == nil then return end
	local phase = os.clock() % 4.1
	local closed = phase < 0.1
	for _, p in pairs(parts) do
		p.Transparency = if closed then 0.1 else 1
	end
end)

