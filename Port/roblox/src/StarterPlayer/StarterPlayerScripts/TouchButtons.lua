-- TOUCH BUTTONS (phones and tablets)
-- On-screen buttons in the same style as the Uncharted prompts, arranged in an arc around Roblox's jump button.
-- Only shown while the player is using touch. The camera and climbing scripts both add their buttons here.
--   TB.add(id, { label = "AIM", slot = 3, onPress = fn, onRelease = fn? })
--   TB.show(id, visible, label?, highlight?)   -- highlight = cream fill, for the action that's available right now
--   TB.setActive(id, on)                       -- toggled look (aim / run switched on)
--   TB.isTouch()                               -- true while the player is on touch controls
-- Set the attribute ForceTouch = true on this module (the player's copy) to see the buttons on a PC for testing.
local Players = game:GetService("Players")
local UserInputService = game:GetService("UserInputService")
local RunService = game:GetService("RunService")

local TB = {}

local FONT = Font.new("rbxasset://fonts/families/GothamSSm.json", Enum.FontWeight.Medium)
local CREAM = Color3.fromRGB(238, 232, 218)
local INK = Color3.fromRGB(56, 56, 54)
local DARK = Color3.fromRGB(14, 14, 16)

-- where each slot sits, measured from the jump button's centre in jump-button sizes: { x, y, size }
local SLOTS = {
	[1] = { -1.3, 0.05, 0.82 }, -- left of jump: the action you can do right now (rope, piton, pull down, let go)
	[2] = { 0, -1.3, 0.78 }, -- above jump: drop
	[3] = { -1.12, -1.12, 0.7 }, -- up-left: aim
	[4] = { -2.42, 0.18, 0.6 }, -- far left: run (on the ground) / slide down (on a rope)
	[5] = { 0.18, -2.38, 0.5 }, -- top: swap shoulder
	[6] = { -2.28, -0.92, 0.6 }, -- climb up (on a rope)
	[7] = { -1.02, -2.3, 0.5 }, -- draw / holster the pistol
	[8] = { -0.25, 1.45, 0.58 }, -- below jump: take / leave cover
}

local buttons = {}
local gui, holder
local pressed = {}

local function lastIsTouch()
	return UserInputService:GetLastInputType() == Enum.UserInputType.Touch
end

function TB.isTouch()
	if script:GetAttribute("ForceTouch") then
		return true
	end
	if not UserInputService.TouchEnabled then
		return false
	end
	-- tablets with a keyboard / pad: follow whatever was used last
	if UserInputService.KeyboardEnabled or UserInputService.GamepadEnabled then
		return lastIsTouch()
	end
	return true
end

local function ensureGui()
	if gui and gui.Parent then
		return
	end
	gui = Instance.new("ScreenGui")
	gui.Name = "ClimbTouchButtons"
	gui.ResetOnSpawn = false
	gui.DisplayOrder = 4
	gui.Parent = Players.LocalPlayer:WaitForChild("PlayerGui")
	holder = Instance.new("Frame")
	holder.Name = "Buttons"
	holder.BackgroundTransparency = 1
	holder.Size = UDim2.fromScale(1, 1)
	holder.Parent = gui
end

-- same maths Roblox's TouchJump module uses to place the jump button
local function jumpCentre()
	local size = gui.AbsoluteSize
	local minAxis = math.min(size.X, size.Y)
	local small = minAxis <= 500
	local s = if small then 70 else 120
	local x = size.X - (s * 1.5 - 10) + s / 2
	local y = if small then size.Y - s - 20 + s / 2 else size.Y - s * 1.75 + s / 2
	return x, y, s
end

local function layout(b)
	local cx, cy, s = jumpCentre()
	local slot = SLOTS[b.slot] or SLOTS[1]
	local d = math.floor(s * slot[3])
	b.button.Size = UDim2.fromOffset(d, d)
	b.button.Position = UDim2.fromOffset(cx + slot[1] * s, cy + slot[2] * s)
	local n = utf8.len(b.label) or #b.label
	b.text.TextSize = math.max(10, math.floor(d * (if n <= 1 then 0.4 elseif n > 3 then 0.2 else 0.26)))
end

local function paint(b)
	local filled = b.highlight or b.active or pressed[b.id] ~= nil
	b.button.BackgroundColor3 = if filled then CREAM else DARK
	b.button.BackgroundTransparency = if pressed[b.id] then 0 elseif filled then 0.08 else 0.45
	b.text.TextColor3 = if filled then INK else CREAM
	b.stroke.Transparency = if filled then 0.6 else 0.1
end

function TB.add(id, def)
	ensureGui()
	if buttons[id] then
		buttons[id].button:Destroy()
	end
	local btn = Instance.new("TextButton")
	btn.Name = id
	btn.AutoButtonColor = false
	btn.Text = ""
	btn.AnchorPoint = Vector2.new(0.5, 0.5)
	btn.Visible = false
	local c = Instance.new("UICorner")
	c.CornerRadius = UDim.new(1, 0)
	c.Parent = btn
	local st = Instance.new("UIStroke")
	st.ApplyStrokeMode = Enum.ApplyStrokeMode.Border
	st.Color = CREAM
	st.Thickness = 2
	st.Parent = btn
	local t = Instance.new("TextLabel")
	t.BackgroundTransparency = 1
	t.Size = UDim2.fromScale(1, 1)
	t.FontFace = FONT
	t.Text = def.label or id
	t.Parent = btn
	btn.Parent = holder
	local b = { id = id, button = btn, text = t, stroke = st, label = def.label or id, slot = def.slot or 1, def = def, visible = false, highlight = false, active = false }
	buttons[id] = b
	btn.InputBegan:Connect(function(input)
		if input.UserInputState ~= Enum.UserInputState.Begin then
			return
		end
		if input.UserInputType ~= Enum.UserInputType.Touch and input.UserInputType ~= Enum.UserInputType.MouseButton1 then
			return
		end
		pressed[id] = input
		paint(b)
		if def.onPress then
			task.spawn(def.onPress)
		end
	end)
	layout(b)
	paint(b)
	return b
end

-- a finger lifted anywhere ends the press (it may have slid off the button)
UserInputService.InputEnded:Connect(function(input)
	for id, inp in pressed do
		if inp == input then
			pressed[id] = nil
			local b = buttons[id]
			if b then
				paint(b)
				if b.def.onRelease then
					task.spawn(b.def.onRelease)
				end
			end
		end
	end
end)

function TB.show(id, visible, label, highlight)
	local b = buttons[id]
	if not b then
		return
	end
	visible = visible == true
	if label and label ~= b.label then
		b.label = label
		b.text.Text = label
		layout(b)
	end
	if (highlight == true) ~= b.highlight then
		b.highlight = highlight == true
		paint(b)
	end
	if visible ~= b.visible then
		b.visible = visible
		if not visible and pressed[id] then
			pressed[id] = nil
			paint(b)
			if b.def.onRelease then
				task.spawn(b.def.onRelease)
			end
		end
	end
end

function TB.setActive(id, on)
	local b = buttons[id]
	if b and b.active ~= (on == true) then
		b.active = on == true
		paint(b)
	end
end

-- show / hide everything with the input mode, and keep the arc lined up with the jump button
local lastSize = nil
RunService.RenderStepped:Connect(function()
	if not (gui and gui.Parent) then
		return
	end
	local touch = TB.isTouch()
	holder.Visible = touch
	if not touch then
		return
	end
	if gui.AbsoluteSize ~= lastSize then
		lastSize = gui.AbsoluteSize
		for _, b in buttons do
			layout(b)
		end
	end
	for _, b in buttons do
		b.button.Visible = b.visible
	end
end)

return TB
