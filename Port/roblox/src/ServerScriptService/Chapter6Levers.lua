-- CHAPTER 6 LEVERS (server): two wall levers open the sealed vault door in the crypt. E / L1 near a lever.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local TweenService = game:GetService("TweenService")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local Attr = Names.Attr

local ROOT = workspace:WaitForChild("Chapter6")
local door = ROOT.Crypt:WaitForChild("VaultDoor")
local END = ROOT:WaitForChild("Ch6_End")
END:SetAttribute(Attr.Chapter, nil)

local levers = {
	{ base = ROOT.Props:WaitForChild("LeverBase1"), handle = ROOT.Props:WaitForChild("LeverHandle1"), on = false, rest = ROOT.Props.LeverHandle1.CFrame },
	{ base = ROOT.Props:WaitForChild("LeverBase2"), handle = ROOT.Props:WaitForChild("LeverHandle2"), on = false, rest = ROOT.Props.LeverHandle2.CFrame },
}
local opened = false
local promptToken = 0

local function activePlayer(): (Player?, Model?, BasePart?)
	for _, p in ipairs(Players:GetPlayers()) do
		local ch = p.Character
		local cp = p:GetAttribute(Attr.Checkpoint)
		if ch and (cp == 601 or cp == 602) and p:GetAttribute(Attr.InCutscene) ~= true then
			local root = ch:FindFirstChild("HumanoidRootPart")
			if root then return p, ch, root end
		end
	end
	return nil
end

local function nearestLever(pos: Vector3): (table?, number)
	local best, bestD = nil, 6.5
	for i, l in levers do
		if not l.on then
			local d = (l.base.Position - pos).Magnitude
			if d < bestD then best, bestD = l, d end
		end
	end
	return best
end

local function setPrompt(ch: Model?, text: string?, key: string?)
	if not ch then return end
	if ch:GetAttribute(Attr.Prompt) ~= text then
		ch:SetAttribute(Attr.Prompt, text)
		ch:SetAttribute(Attr.PromptKey, key)
	end
end

local function openDoor()
	if opened then return end
	opened = true
	script:SetAttribute("Opened", true)
	-- slide the slab down into the floor
	local target = door.CFrame * CFrame.new(0, -8.8, 0)
	TweenService:Create(door, TweenInfo.new(2.6, Enum.EasingStyle.Quart, Enum.EasingDirection.InOut), { CFrame = target }):Play()
	task.delay(2.2, function()
		door.CanCollide = false
		END:SetAttribute(Attr.Chapter, 6)
		for _, p in ipairs(Players:GetPlayers()) do
			local ch = p.Character
			local cp = p:GetAttribute(Attr.Checkpoint)
			if ch and (cp == 601 or cp == 602) then
				setPrompt(ch, "THE VAULT IS OPEN", "W")
			end
		end
	end)
end

local function pull(l)
	if l.on or opened then return end
	l.on = true
	script:SetAttribute("L1", levers[1].on)
	script:SetAttribute("L2", levers[2].on)
	local goal = l.rest * CFrame.Angles(math.rad(55), 0, 0)
	TweenService:Create(l.handle, TweenInfo.new(0.45, Enum.EasingStyle.Quart), { CFrame = goal }):Play()
	if levers[1].on and levers[2].on then
		task.delay(0.4, openDoor)
	end
end

-- ProximityPrompts per lever: the prompt is drawn on each client, the server only receives the activation
for i, l in levers do
	local prompt = Instance.new("ProximityPrompt")
	prompt.Name = "LeverPrompt" .. i
	prompt.ActionText = "Pull Lever"
	prompt.ObjectText = "Sealed Vault"
	prompt.KeyboardKeyCode = Enum.KeyCode.E
	prompt.GamepadKeyCode = Enum.KeyCode.ButtonX
	prompt.MaxActivationDistance = 6
	prompt.RequiresLineOfSight = false
	prompt.HoldDuration = 0
	prompt.Parent = l.base
	prompt.Triggered:Connect(function(player)
		if opened or l.on then
			return
		end
		pull(l)
		prompt.Enabled = false
	end)
	-- fallback for clients where the prompt key is eaten: walking into the lever pulls it too
	l.base.Touched:Connect(function(hit)
		if opened or l.on then
			return
		end
		local ch = hit:FindFirstAncestorOfClass("Model")
		local plr = ch and Players:GetPlayerFromCharacter(ch)
		if plr then
			pull(l)
			prompt.Enabled = false
		end
	end)
end

-- watchdog: whichever order the two prompt callbacks arrive in, both flags set always opens the door
task.spawn(function()
	while not opened do
		task.wait(0.25)
		if levers[1].on and levers[2].on then
			openDoor()
		end
	end
end)

-- dev hook: ForceOpen both levers
script:GetAttributeChangedSignal("ForceOpen"):Connect(function()
	if script:GetAttribute("ForceOpen") ~= true then return end
	script:SetAttribute("ForceOpen", nil)
	for _, l in levers do
		if not l.on then pull(l) end
	end
end)
