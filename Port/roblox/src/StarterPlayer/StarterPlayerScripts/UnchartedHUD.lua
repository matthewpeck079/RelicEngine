--!strict
-- UNCHARTED 1 HUD (client)
-- Drake's Fortune has almost no HUD, and that restraint is the design:
--   * NO health bar. Damage drains the colour out of the world (a ColourCorrection grade) and brings a dark red
--     vignette in from the edges of the screen; stay out of fire and the colour bleeds back, exactly as U1 does.
--   * Bottom right: the drawn sidearm, the rounds in the magazine as a big number, the reserve beside it, and up to
--     four Mk-NDI grenades as pips. White type, soft black shadow, no panels or borders.
--   * Bottom centre: one-line contextual prompts ("TAKE COVER", "BLIND FIRE"), set as the character's Prompt
--     attribute by whichever system wants one.
--   * The aim reticle lives on the camera script (ShoulderCamera), because it tracks the real aim point.
-- Ammo and the grenade count arrive as attributes on the PistolClient script, so no two client scripts need to
-- talk to each other directly.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local Lighting = game:GetService("Lighting")
local TweenService = game:GetService("TweenService")

local lp = Players.LocalPlayer
local playerGui = lp:WaitForChild("PlayerGui")
local pistol = script.Parent:WaitForChild("PistolClient")

local WHITE = Color3.fromRGB(244, 241, 233)
local AMBER = Color3.fromRGB(226, 188, 126)
local DIM = Color3.fromRGB(170, 166, 156)
local RED = Color3.fromRGB(96, 18, 14)

local HUD_FONT = Font.new("rbxasset://fonts/families/Oswald.json", Enum.FontWeight.Medium)
local HUD_FONT_LIGHT = Font.new("rbxasset://fonts/families/Oswald.json", Enum.FontWeight.Regular)

local gui = Instance.new("ScreenGui")
gui.Name = "UnchartedHUD"
gui.ResetOnSpawn = false
gui.IgnoreGuiInset = true
gui.DisplayOrder = 8
gui.ZIndexBehavior = Enum.ZIndexBehavior.Sibling
gui.Parent = playerGui

local function make(class: string, props: { [string]: any }, parent: Instance?): any
	local o = Instance.new(class)
	for k, v in props do
		(o :: any)[k] = v
	end
	o.Parent = parent or gui
	return o
end
local function label(props: { [string]: any }, parent: Instance?): TextLabel
	props.BackgroundTransparency = 1
	props.TextColor3 = props.TextColor3 or WHITE
	return make("TextLabel", props, parent)
end

------------------------------------------------------------------------------------------------ damage grade + vignette
-- One ColorCorrection per client. Saturation to -1 reads as the world losing its colour, U1's health language.
local grade = Lighting:FindFirstChild("U1HealthGrade") :: ColorCorrectionEffect?
if not grade then
	grade = Instance.new("ColorCorrectionEffect")
	grade.Name = "U1HealthGrade"
	grade.Parent = Lighting
end

local vignette = make("Frame", {
	Name = "Vignette",
	Size = UDim2.fromScale(1, 1),
	BackgroundTransparency = 1,
	ZIndex = 1,
})
-- four edge gradients: opaque at the screen edge, clear toward the middle
local edges = {}
local function edge(name: string, size: UDim2, pos: UDim2, rotation: number, anchor: Vector2)
	local f = make("Frame", {
		Name = name,
		Size = size,
		Position = pos,
		AnchorPoint = anchor,
		BackgroundColor3 = RED,
		BorderSizePixel = 0,
		BackgroundTransparency = 1,
		ZIndex = 1,
	}, vignette)
	make("UIGradient", {
		Rotation = rotation,
		Transparency = NumberSequence.new({
			NumberSequenceKeypoint.new(0, 0),
			NumberSequenceKeypoint.new(1, 1),
		}),
	}, f)
	table.insert(edges, f)
	return f
end
edge("Top", UDim2.fromScale(1, 0.26), UDim2.fromScale(0, 0), 90, Vector2.new(0, 0))
edge("Bottom", UDim2.fromScale(1, 0.30), UDim2.fromScale(0, 1), 270, Vector2.new(0, 1))
edge("Left", UDim2.fromScale(0.20, 1), UDim2.fromScale(0, 0), 0, Vector2.new(0, 0))
edge("Right", UDim2.fromScale(0.20, 1), UDim2.fromScale(1, 0), 180, Vector2.new(1, 0))

-- the quick white/red blink when a round actually lands on you
local hitFlash = make("Frame", {
	Name = "HitFlash",
	Size = UDim2.fromScale(1, 1),
	BackgroundColor3 = Color3.fromRGB(255, 232, 224),
	BorderSizePixel = 0,
	BackgroundTransparency = 1,
	ZIndex = 2,
})

----------------------------------------------------------------------------------------------- ammo / grenades (bottom right)
local plate = make("Frame", {
	Name = "Ammo",
	AnchorPoint = Vector2.new(1, 1),
	Position = UDim2.new(1, -38, 1, -30),
	Size = UDim2.fromOffset(272, 132),
	BackgroundTransparency = 1,
	ZIndex = 5,
})

local weaponName = label({
	Name = "WeaponName",
	AnchorPoint = Vector2.new(1, 0),
	Position = UDim2.new(1, 0, 0, 0),
	Size = UDim2.fromOffset(272, 20),
	FontFace = HUD_FONT_LIGHT,
	TextSize = 17,
	TextXAlignment = Enum.TextXAlignment.Right,
	TextColor3 = DIM,
	TextTransparency = 1,
	Text = "",
	ZIndex = 6,
}, plate)

-- grenades: four pips in a row above the rounds, the way U1 counts the Mk-NDI
local grenadeRow = make("Frame", {
	Name = "Grenades",
	AnchorPoint = Vector2.new(1, 0),
	Position = UDim2.new(1, 0, 0, 24),
	Size = UDim2.fromOffset(104, 18),
	BackgroundTransparency = 1,
	ZIndex = 6,
}, plate)
local pips = {}
for i = 1, 4 do
	local pip = make("Frame", {
		Name = "Grenade" .. i,
		AnchorPoint = Vector2.new(1, 0),
		Position = UDim2.new(1, -(i - 1) * 22, 0, 0),
		Size = UDim2.fromOffset(10, 16),
		BackgroundColor3 = WHITE,
		BackgroundTransparency = 1,
		BorderSizePixel = 0,
		ZIndex = 6,
	}, grenadeRow)
	make("UICorner", { CornerRadius = UDim.new(0, 3) }, pip)
	local stroke = make("UIStroke", { Color = WHITE, Thickness = 1, Transparency = 1 }, pip)
	table.insert(pips, { frame = pip, stroke = stroke })
end
local grenadeLabel = label({
	Name = "GrenadeCount",
	AnchorPoint = Vector2.new(1, 0),
	Position = UDim2.new(1, -92, 0, 25),
	Size = UDim2.fromOffset(24, 16),
	FontFace = HUD_FONT,
	TextSize = 14,
	TextXAlignment = Enum.TextXAlignment.Right,
	TextColor3 = DIM,
	Text = "",
	TextTransparency = 1,
	ZIndex = 6,
}, plate)

-- the sidearm silhouette: slide, frame, grip, trigger guard, drawn from plain frames
local icon = make("Frame", {
	Name = "WeaponIcon",
	AnchorPoint = Vector2.new(0, 1),
	Position = UDim2.new(0, 0, 1, -2),
	Size = UDim2.fromOffset(92, 44),
	BackgroundTransparency = 1,
	ZIndex = 6,
}, plate)
local function iconBar(size: UDim2, pos: UDim2, rot: number?, transparency: number?)
	local b = make("Frame", {
		Size = size,
		Position = pos,
		Rotation = rot or 0,
		BackgroundColor3 = WHITE,
		BackgroundTransparency = transparency or 0.15,
		BorderSizePixel = 0,
		ZIndex = 6,
	}, icon)
	make("UICorner", { CornerRadius = UDim.new(0, 2) }, b)
	return b
end
iconBar(UDim2.fromOffset(66, 9), UDim2.fromOffset(2, 14)) -- slide
iconBar(UDim2.fromOffset(54, 7), UDim2.fromOffset(8, 23)) -- frame
iconBar(UDim2.fromOffset(15, 22), UDim2.fromOffset(10, 28), 14) -- grip
iconBar(UDim2.fromOffset(9, 3), UDim2.fromOffset(62, 12)) -- muzzle
local guard = iconBar(UDim2.fromOffset(18, 2), UDim2.fromOffset(24, 31), 0, 0.55)

-- rounds: the big magazine count, the reserve small beside its baseline
local ammoLabel = label({
	Name = "Rounds",
	AnchorPoint = Vector2.new(1, 1),
	Position = UDim2.new(1, -2, 1, -20),
	Size = UDim2.fromOffset(190, 62),
	FontFace = HUD_FONT,
	TextSize = 56,
	TextXAlignment = Enum.TextXAlignment.Right,
	Text = "",
	TextStrokeColor3 = Color3.new(0, 0, 0),
	TextStrokeTransparency = 0.55,
	ZIndex = 6,
}, plate)
local reserveLabel = label({
	Name = "Reserve",
	AnchorPoint = Vector2.new(1, 1),
	Position = UDim2.new(1, 0, 1, 0),
	Size = UDim2.fromOffset(190, 22),
	FontFace = HUD_FONT_LIGHT,
	TextSize = 19,
	TextXAlignment = Enum.TextXAlignment.Right,
	TextColor3 = DIM,
	Text = "",
	TextStrokeColor3 = Color3.new(0, 0, 0),
	TextStrokeTransparency = 0.7,
	ZIndex = 6,
}, plate)

---------------------------------------------------------------------------------------------- contextual prompt (bottom centre)
local promptBox = make("Frame", {
	Name = "Prompt",
	AnchorPoint = Vector2.new(0.5, 1),
	Position = UDim2.new(0.5, 0, 1, -112),
	Size = UDim2.fromOffset(560, 34),
	BackgroundTransparency = 1,
	Visible = false,
	ZIndex = 5,
})
local promptKey = label({
	Name = "Key",
	AnchorPoint = Vector2.new(1, 0.5),
	Position = UDim2.new(0.5, -8, 0.5, 0),
	Size = UDim2.fromOffset(120, 22),
	FontFace = HUD_FONT,
	TextSize = 16,
	TextXAlignment = Enum.TextXAlignment.Right,
	TextColor3 = AMBER,
	TextStrokeTransparency = 0.6,
	ZIndex = 6,
}, promptBox)
local promptText = label({
	Name = "Text",
	AnchorPoint = Vector2.new(0, 0.5),
	Position = UDim2.new(0.5, 8, 0.5, 0),
	Size = UDim2.fromOffset(300, 22),
	FontFace = HUD_FONT,
	TextSize = 16,
	TextXAlignment = Enum.TextXAlignment.Left,
	TextStrokeTransparency = 0.6,
	ZIndex = 6,
}, promptBox)

local function inputKind(): string
	local t = game:GetService("UserInputService"):GetLastInputType()
	if t == Enum.UserInputType.Touch then
		return "Touch"
	elseif string.find(t.Name, "Gamepad", 1, true) then
		return "Gamepad"
	end
	return "Keyboard"
end

--------------------------------------------------------------------------------------------------- live state
local ammo, reserve, grenades = 0, 0, 0
local weapon = ""
-- U1 keeps its HUD out of the way: ammo only shows while aiming/firing/reloading or just after a change, then goes
local lastHudChange, lastGunState = 0, 0
local nameShownAt = -10
local ammoPulse = 0
local lastAmmo = -1
local hurt, flash = 0, 0
local boundHumanoid: Humanoid? = nil
local previousHealth = 0

local function refreshAmmo()
	lastHudChange = os.clock()
	lastAmmo = ammo
	ammoLabel.Text = string.format("%d", ammo)
	reserveLabel.Text = string.format("/  %d", reserve)
	if ammo <= 4 then
		ammoLabel.TextColor3 = Color3.fromRGB(232, 108, 92)
	else
		ammoLabel.TextColor3 = WHITE
	end
	ammoPulse = 1
end

local function refreshWeaponName()
	weaponName.Text = string.upper(weapon)
	weaponName.TextTransparency = 0
	nameShownAt = os.clock()
end

local function refreshGrenades()
	for i, pip in pips do
		local on = i <= grenades
		pip.frame.BackgroundTransparency = if on then 0.05 else 1
		pip.stroke.Transparency = if on then 0.1 else 0.55
	end
	grenadeLabel.Text = if grenades > 0 then string.format("%d", grenades) else ""
	grenadeLabel.TextTransparency = if grenades > 0 then 0.25 else 1
end

local function readPistol()
	ammo = pistol:GetAttribute("Ammo") or 0
	reserve = pistol:GetAttribute("Reserve") or 0
	local name = pistol:GetAttribute("WeaponName")
	if type(name) == "string" and name ~= weapon then
		weapon = name
		refreshWeaponName()
	end
	local g = pistol:GetAttribute("Grenades")
	if type(g) == "number" and g ~= grenades then
		grenades = math.clamp(math.floor(g), 0, 4)
		refreshGrenades()
	end
	if ammo ~= lastAmmo then
		refreshAmmo()
	end
end
readPistol()
refreshGrenades()

pistol:GetAttributeChangedSignal("Ammo"):Connect(readPistol)
pistol:GetAttributeChangedSignal("Reserve"):Connect(readPistol)
pistol:GetAttributeChangedSignal("Grenades"):Connect(readPistol)
pistol:GetAttributeChangedSignal("WeaponName"):Connect(readPistol)

--------------------------------------------------------------------------------------------------- prompt binding
local promptToken = 0
local function showPrompt(text: string?, key: string?)
	promptToken += 1
	local my = promptToken
	if not text or text == "" then
		promptBox.Visible = false
		return
	end
	promptKey.Text = key or ""
	promptKey.Visible = key ~= nil and key ~= ""
	promptText.Text = text
	promptText.Position = UDim2.new(0.5, if promptKey.Visible then 8 else -160, 0.5, 0)
	promptText.Size = UDim2.fromOffset(if promptKey.Visible then 300 else 320, 22)
	promptText.TextXAlignment = if promptKey.Visible then Enum.TextXAlignment.Left else Enum.TextXAlignment.Center
	promptBox.Visible = true
	task.delay(0.15, function()
		if my == promptToken and promptBox.Visible then
			promptText.TextTransparency = 0
			promptKey.TextTransparency = 0
		end
	end)
end

local promptConnection: RBXScriptConnection? = nil
local function bindCharacter(char: Model)
	if promptConnection then
		promptConnection:Disconnect()
		promptConnection = nil
	end
	promptConnection = char:GetAttributeChangedSignal("Prompt"):Connect(function()
		local text = char:GetAttribute("Prompt")
		local key = char:GetAttribute("PromptKey")
		showPrompt(if type(text) == "string" then text else nil, if type(key) == "string" then key else nil)
	end)
	showPrompt(nil)
end

local function bindHumanoid(h: Humanoid)
	boundHumanoid = h
	previousHealth = h.Health
	h:GetPropertyChangedSignal("Health"):Connect(function()
		local lost = previousHealth - h.Health
		previousHealth = h.Health
		if lost > 0 then
			flash = math.min(1, flash + lost / 18)
		end
	end)
end

local function onCharacter(char: Model)
	bindCharacter(char)
	local h = char:WaitForChild("Humanoid", 6)
	if h and h:IsA("Humanoid") then
		bindHumanoid(h)
	end
end
if lp.Character then
	task.spawn(onCharacter, lp.Character)
end
lp.CharacterAdded:Connect(onCharacter)
lp:GetAttributeChangedSignal("InCutscene"):Connect(function()
	if promptConnection then
		showPrompt(nil)
	end
end)

--------------------------------------------------------------------------------------------------- per-frame
RunService.RenderStepped:Connect(function(dt)
	ammoPulse = math.max(0, ammoPulse - dt * 6)

	-- health feedback: U1 drains the colour and closes a red vignette in as you're hit
	local char = lp.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	if hum and hum ~= boundHumanoid then
		bindHumanoid(hum)
	end
	local ratio = 1
	if hum then
		ratio = math.clamp(hum.Health / math.max(1, hum.MaxHealth), 0, 1)
	end
	local targetHurt = math.clamp((1 - ratio) / 0.75, 0, 1)
	hurt += (targetHurt - hurt) * math.min(1, dt * 3.5)
	flash = math.max(0, flash - dt * 2.4)
	if grade then
		grade.Saturation = -0.92 * hurt
		grade.Contrast = 0.04 + 0.12 * hurt
		grade.Brightness = -0.025 * hurt
	end
	local pulse = if hurt > 0.55 then 1 + 0.12 * math.sin(os.clock() * 5.5) else 1
	for _, f in edges do
		f.BackgroundTransparency = 1 - (0.14 + 0.52 * hurt) * pulse
	end
	hitFlash.BackgroundTransparency = 1 - flash * 0.30

	-- ammo pulse and the weapon name fading back out (U1 only names the gun for a moment)
	if ammoPulse > 0 then
		ammoLabel.TextSize = 56 + 6 * ammoPulse
	else
		ammoLabel.TextSize = 56
	end
	if weaponName.TextTransparency < 1 and os.clock() - nameShownAt > 2.2 then
		weaponName.TextTransparency = math.min(1, weaponName.TextTransparency + dt * 1.6)
	end

	-- U1's HUD is nearly invisible: show the ammo/grenade plate only while the gun is up and in use
	local gunState = char and (char:GetAttribute("GunState") or 0) or 0
	if gunState ~= lastGunState then
		lastGunState = gunState
		if gunState > 0 then
			lastHudChange = os.clock()
		end
	end
	local reloading = pistol:GetAttribute("Reloading") == true
	local showPlate = gunState == 2 or reloading or (os.clock() - lastHudChange < 2.5)
	plate.Visible = showPlate

	local inCutscene = lp:GetAttribute("InCutscene") == true
	gui.Enabled = not inCutscene
end)
