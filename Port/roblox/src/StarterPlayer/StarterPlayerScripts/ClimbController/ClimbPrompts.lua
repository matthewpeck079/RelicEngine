-- UNCHARTED 4-STYLE BUTTON PROMPTS (matched to in-game reference screenshots)
-- Two kinds, like the game:
--   * Interact icon: a small white ring with the button inside, floating on the thing you can use (rope hook point,
--     the enemy you can pull down, the spot for a piton). No text.
--   * Hints: the controls that apply right now, listed just right of the screen centre at mid-height. Each is a
--     cream button tab with the button name in dark letters, then the action in sentence case in a flared,
--     Optima-like face (Balthazar, the closest in Roblox's font library) with a soft drop shadow. No box behind it.
-- Sizes are the reference's at 1080p and scale with the screen. On a gamepad the button names follow the controller
-- (Cross / Circle / Square / Triangle on PlayStation, A / B / X / Y otherwise).
--   Prompts.hints({ { kbd = Enum.KeyCode.E, pad = Enum.KeyCode.ButtonL1, text = "Throw rope" }, ... })
--     (kbd / pad may also be lists of keys, drawn as several tabs before one action, e.g. R / F "Climb")
--   Prompts.world(partOrAttachment, kbd, pad, visible, dim, offset)
--   Prompts.hideWorldExcept(partOrAttachment)
local Players = game:GetService("Players")
local UserInputService = game:GetService("UserInputService")
local TweenService = game:GetService("TweenService")

local P = {}
local TB = require(script.Parent.Parent:WaitForChild("TouchButtons")) -- on touch, the on-screen buttons replace the hints

local HINT_FONT = Font.new("rbxasset://fonts/families/Balthazar.json")
local KEY_FONT = Font.new("rbxasset://fonts/families/GothamSSm.json", Enum.FontWeight.Medium)
local CREAM = Color3.fromRGB(238, 232, 218)
local INK = Color3.fromRGB(56, 56, 54)
local SHADOW = Color3.fromRGB(10, 10, 12)

-- reference sizes at 1080p
local TAB_H = 34
local TAB_MIN_W = 38
local KEY_TEXT = 17
local HINT_TEXT = 22
local HINT_GAP = 14 -- tab to text
local ROW_GAP = 10
local RING = 30

local KBD_NAME = {
	[Enum.KeyCode.Space] = "Space", [Enum.KeyCode.LeftControl] = "Ctrl", [Enum.KeyCode.LeftShift] = "Shift",
	[Enum.KeyCode.MouseLeftButton] = "LMB", [Enum.KeyCode.MouseRightButton] = "RMB",
}
local PAD_NAME = {
	[Enum.KeyCode.ButtonA] = "A", [Enum.KeyCode.ButtonB] = "B", [Enum.KeyCode.ButtonX] = "X", [Enum.KeyCode.ButtonY] = "Y",
	[Enum.KeyCode.ButtonL1] = "LB", [Enum.KeyCode.ButtonR1] = "RB", [Enum.KeyCode.ButtonL2] = "LT", [Enum.KeyCode.ButtonR2] = "RT",
	[Enum.KeyCode.ButtonL3] = "LS", [Enum.KeyCode.ButtonR3] = "RS",
	[Enum.KeyCode.DPadUp] = "\u{2191}", [Enum.KeyCode.DPadDown] = "\u{2193}", [Enum.KeyCode.DPadLeft] = "\u{2190}", [Enum.KeyCode.DPadRight] = "\u{2192}",
}
local PS_NAME = {
	[Enum.KeyCode.ButtonA] = "\u{2715}", [Enum.KeyCode.ButtonB] = "\u{25CB}", [Enum.KeyCode.ButtonX] = "\u{25A1}", [Enum.KeyCode.ButtonY] = "\u{25B3}",
	[Enum.KeyCode.ButtonL1] = "L1", [Enum.KeyCode.ButtonR1] = "R1", [Enum.KeyCode.ButtonL2] = "L2", [Enum.KeyCode.ButtonR2] = "R2",
	[Enum.KeyCode.ButtonL3] = "L3", [Enum.KeyCode.ButtonR3] = "R3",
}

local function usingPad()
	return string.find(UserInputService:GetLastInputType().Name, "Gamepad") ~= nil
end

local function isPlayStation()
	local ok, img = pcall(UserInputService.GetImageForKeyCode, UserInputService, Enum.KeyCode.ButtonA)
	return ok and type(img) == "string" and (string.find(img, "PlayStation") ~= nil or string.find(img, "PS") ~= nil)
end

local function keyName(kbd, pad)
	if TB.isTouch() then
		return "" -- touch: the ring just marks the spot; the on-screen button does the action
	end
	if usingPad() and pad then
		local t = if isPlayStation() then PS_NAME else PAD_NAME
		return t[pad] or PAD_NAME[pad] or pad.Name
	end
	if KBD_NAME[kbd] then
		return KBD_NAME[kbd]
	end
	local ok, s = pcall(UserInputService.GetStringForKeyCode, UserInputService, kbd)
	if ok and s and s ~= "" and s ~= " " then
		return string.upper(s)
	end
	return kbd.Name
end

local function asList(v)
	if type(v) == "table" then
		return v
	end
	return { v }
end

local function screenScale()
	local cam = workspace.CurrentCamera
	local h = if cam then cam.ViewportSize.Y else 1080
	return math.clamp(h / 1080, 0.55, 1.6)
end

---------------------------------------------------------------- root gui
local gui
local function ensureGui()
	if gui and gui.Parent then
		return gui
	end
	gui = Instance.new("ScreenGui")
	gui.Name = "ClimbButtonPrompts"
	gui.ResetOnSpawn = false
	gui.IgnoreGuiInset = true
	gui.DisplayOrder = 6
	gui.Parent = Players.LocalPlayer:WaitForChild("PlayerGui")
	return gui
end

---------------------------------------------------------------- hints
local hintGroup, hintScale, shownKey, fadeTween = nil, nil, "", nil

local function ensureHints()
	ensureGui()
	if hintGroup and hintGroup.Parent then
		return
	end
	hintGroup = Instance.new("CanvasGroup")
	hintGroup.Name = "Hints"
	hintGroup.BackgroundTransparency = 1
	hintGroup.AnchorPoint = Vector2.new(0, 0.5)
	hintGroup.Position = UDim2.fromScale(0.6, 0.5)
	hintGroup.Size = UDim2.fromOffset(520, 200)
	hintGroup.GroupTransparency = 1
	hintGroup.Parent = gui
	hintScale = Instance.new("UIScale")
	hintScale.Parent = hintGroup
	local layout = Instance.new("UIListLayout")
	layout.FillDirection = Enum.FillDirection.Vertical
	layout.VerticalAlignment = Enum.VerticalAlignment.Center
	layout.Padding = UDim.new(0, ROW_GAP)
	layout.SortOrder = Enum.SortOrder.LayoutOrder
	layout.Parent = hintGroup
	shownKey = ""
end

local function tab(name)
	local w = math.max(TAB_MIN_W, math.floor(#name * KEY_TEXT * 0.62 + 16))
	local f = Instance.new("Frame")
	f.Name = "Tab"
	f.BackgroundColor3 = CREAM
	f.Size = UDim2.fromOffset(w, TAB_H)
	local c = Instance.new("UICorner")
	c.CornerRadius = UDim.new(0, 6)
	c.Parent = f
	local t = Instance.new("TextLabel")
	t.BackgroundTransparency = 1
	t.Size = UDim2.fromScale(1, 1)
	t.FontFace = KEY_FONT
	t.TextSize = KEY_TEXT
	t.TextColor3 = INK
	t.Text = name
	t.Parent = f
	return f
end

local function hintRow(h, order)
	local row = Instance.new("Frame")
	row.Name = "Hint"
	row.BackgroundTransparency = 1
	row.AutomaticSize = Enum.AutomaticSize.X
	row.Size = UDim2.fromOffset(0, TAB_H)
	row.LayoutOrder = order
	local layout = Instance.new("UIListLayout")
	layout.FillDirection = Enum.FillDirection.Horizontal
	layout.VerticalAlignment = Enum.VerticalAlignment.Center
	layout.Padding = UDim.new(0, 6)
	layout.SortOrder = Enum.SortOrder.LayoutOrder
	layout.Parent = row
	local kbds, pads = asList(h.kbd), asList(h.pad)
	for i, k in kbds do
		local t = tab(keyName(k, pads[i]))
		t.LayoutOrder = i
		t.Parent = row
	end
	local spacer = Instance.new("Frame")
	spacer.BackgroundTransparency = 1
	spacer.Size = UDim2.fromOffset(HINT_GAP - 6, 1)
	spacer.LayoutOrder = 50
	spacer.Parent = row
	-- the action, with a soft drop shadow behind it
	local holder = Instance.new("Frame")
	holder.Name = "Action"
	holder.BackgroundTransparency = 1
	holder.AutomaticSize = Enum.AutomaticSize.X
	holder.Size = UDim2.fromOffset(0, TAB_H)
	holder.LayoutOrder = 51
	local label = Instance.new("TextLabel")
	label.Name = "Label"
	label.BackgroundTransparency = 1
	label.AutomaticSize = Enum.AutomaticSize.X
	label.Size = UDim2.fromOffset(0, TAB_H)
	label.FontFace = HINT_FONT
	label.TextSize = HINT_TEXT
	label.TextColor3 = CREAM
	label.Text = h.text
	label.ZIndex = 2
	label.Parent = holder
	local shadow = label:Clone()
	shadow.Name = "Shadow"
	shadow.TextColor3 = SHADOW
	shadow.TextTransparency = 0.45
	shadow.Position = UDim2.fromOffset(2, 2)
	shadow.ZIndex = 1
	shadow.Parent = holder
	holder.Parent = row
	row.Parent = hintGroup
end

local function fadeTo(alpha, t)
	if fadeTween then
		fadeTween:Cancel()
	end
	fadeTween = TweenService:Create(hintGroup, TweenInfo.new(t, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), { GroupTransparency = alpha })
	fadeTween:Play()
end

-- show the controls that apply right now (empty list hides them). Cheap every frame: rebuilds only on change.
function P.hints(list)
	ensureHints()
	hintScale.Scale = screenScale()
	if TB.isTouch() then
		list = {}
	end
	local parts = { if usingPad() then "pad" else "kbd" }
	for _, h in list do
		table.insert(parts, h.text .. "/" .. tostring(h.kbd) .. "/" .. tostring(h.pad))
	end
	local key = if #list == 0 then "" else table.concat(parts, "|")
	if key == shownKey then
		return
	end
	local wasEmpty = shownKey == ""
	shownKey = key
	if key == "" then
		fadeTo(1, 0.2)
		return
	end
	for _, c in hintGroup:GetChildren() do
		if c:IsA("Frame") then
			c:Destroy()
		end
	end
	for i, h in list do
		hintRow(h, i)
	end
	if wasEmpty then
		hintGroup.GroupTransparency = 1
	end
	fadeTo(0, 0.25)
end
P.set = P.hints -- older name

---------------------------------------------------------------- interact icons on targets
local function ring(kbd, pad)
	local name = keyName(kbd, pad)
	local w = if #name <= 2 then RING else math.floor(RING * 0.5 + #name * RING * 0.3)
	local f = Instance.new("Frame")
	f.Name = "Ring"
	f.AnchorPoint = Vector2.new(0.5, 0.5)
	f.Position = UDim2.fromScale(0.5, 0.5)
	f.Size = UDim2.fromOffset(w, RING)
	f.BackgroundColor3 = SHADOW
	f.BackgroundTransparency = 0.5
	local c = Instance.new("UICorner")
	c.CornerRadius = UDim.new(1, 0)
	c.Parent = f
	local st = Instance.new("UIStroke")
	st.ApplyStrokeMode = Enum.ApplyStrokeMode.Border
	st.Color = Color3.new(1, 1, 1)
	st.Thickness = 2
	st.Parent = f
	local t = Instance.new("TextLabel")
	t.BackgroundTransparency = 1
	t.Size = UDim2.fromScale(1, 1)
	t.FontFace = KEY_FONT
	t.TextSize = math.floor(RING * 0.48)
	t.TextColor3 = Color3.new(1, 1, 1)
	t.Text = name
	t.Parent = f
	return f, w
end

local worldIcons = {}
local MAX_DISTANCE = 80

function P.world(target, kbd, pad, visible, dim, offset)
	local w = worldIcons[target]
	if not visible then
		if w then
			w.group.Visible = false
		end
		return
	end
	local mode = if TB.isTouch() then "touch" elseif usingPad() then "pad" else "kbd"
	if not (w and w.group.Parent) or w.mode ~= mode then
		if w then
			w.group:Destroy()
		end
		ensureGui()
		local g = Instance.new("CanvasGroup")
		g.Name = "InteractIcon"
		g.BackgroundTransparency = 1
		g.AnchorPoint = Vector2.new(0.5, 0.5)
		g.GroupTransparency = 1
		g.Visible = false
		local r, width = ring(kbd, pad)
		g.Size = UDim2.fromOffset(width + 6, RING + 6)
		r.Parent = g
		local s = Instance.new("UIScale")
		s.Parent = g
		g.Parent = gui
		w = { group = g, scale = s, mode = mode }
		worldIcons[target] = w
	end
	local pos = (if target:IsA("Attachment") then target.WorldPosition else target.Position) + (offset or Vector3.zero)
	local cam = workspace.CurrentCamera
	local sp, onScreen = cam:WorldToViewportPoint(pos)
	if not onScreen or (cam.CFrame.Position - pos).Magnitude > MAX_DISTANCE then
		w.group.Visible = false
		return
	end
	if not w.group.Visible then
		w.group.GroupTransparency = 1 -- quick fade in when it appears
		w.group.Visible = true
	end
	w.scale.Scale = screenScale()
	w.group.Position = UDim2.fromOffset(sp.X, sp.Y)
	local goal = if dim then 0.55 else 0
	w.group.GroupTransparency += (goal - w.group.GroupTransparency) * 0.25
end

function P.hideWorldExcept(keep)
	for target, w in worldIcons do
		if target ~= keep then
			w.group.Visible = false
		end
	end
end

return P
