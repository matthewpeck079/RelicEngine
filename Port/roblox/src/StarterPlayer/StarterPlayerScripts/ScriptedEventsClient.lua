-- SCRIPTED EVENTS (client): plays what the server's event timelines ask for.
--   "shake" amount, duration, center, radius   camera shake (fades with distance from center), fed to ShoulderCamera
--   "banner" text                              a line of text across the screen for a few seconds
--   "dust" position, size, count, opts         a dust burst (EventKit.Dust)
--   "emit" emitter, count                      burst a particle emitter that already exists
--   "event" name, step, arg                    calls Client.<name>[step](arg, fx) - each event's own visuals
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local TweenService = game:GetService("TweenService")

local FX = Net.event("EventFX")
local camScript = script.Parent:WaitForChild("ShoulderCamera")
local player = Players.LocalPlayer
local Kit = require(ReplicatedStorage.ScriptedEvents:WaitForChild("EventKit"))
local clientEvents = ReplicatedStorage.ScriptedEvents:WaitForChild("Client")

local shakes = {}
local fx = {}
function fx.shake(amount, duration, center, radius)
	table.insert(shakes, { amount = amount, t0 = os.clock(), dur = duration, center = center, radius = radius })
end
FX.OnClientEvent:Connect(function(kind, a, b, c, d)
	if kind == "shake" then
		fx.shake(a, b, c, d)
	elseif kind == "dust" then
		Kit.Dust(a, b, c, d)
	elseif kind == "emit" then
		if typeof(a) == "Instance" and a:IsA("ParticleEmitter") then
			a:Emit(b or 10)
		end
	elseif kind == "event" then
		local m = clientEvents:FindFirstChild(tostring(a))
		if m and m:IsA("ModuleScript") then
			local ok, mod = pcall(require, m)
			if ok and type(mod) == "table" and type(mod[b]) == "function" then
				task.spawn(mod[b], c, fx)
			end
		end
	elseif kind == "banner" then
		local gui = Instance.new("ScreenGui")
		gui.Name = "EventBanner"
		gui.IgnoreGuiInset = true
		gui.DisplayOrder = 20
		local label = Instance.new("TextLabel")
		label.AnchorPoint = Vector2.new(0.5, 0.5)
		label.Position = UDim2.fromScale(0.5, 0.3)
		label.Size = UDim2.fromScale(0.6, 0.08)
		label.BackgroundTransparency = 1
		label.Text = a
		label.TextScaled = true
		label.FontFace = Font.new("rbxasset://fonts/families/Balthazar.json")
		label.TextColor3 = Color3.fromRGB(245, 240, 228)
		label.TextStrokeTransparency = 0.6
		label.TextTransparency = 1
		label.Parent = gui
		gui.Parent = player:WaitForChild("PlayerGui")
		TweenService:Create(label, TweenInfo.new(0.6), { TextTransparency = 0 }):Play()
		task.delay(3.5, function()
			TweenService:Create(label, TweenInfo.new(1), { TextTransparency = 1, TextStrokeTransparency = 1 }):Play()
			task.wait(1.1)
			gui:Destroy()
		end)
	end
end)

RunService.RenderStepped:Connect(function()
	local now = os.clock()
	local cam = workspace.CurrentCamera
	local total = 0
	for i = #shakes, 1, -1 do
		local s = shakes[i]
		local t = (now - s.t0) / s.dur
		if t >= 1 then
			table.remove(shakes, i)
		else
			local env = math.min(1, (now - s.t0) / 0.08) * (1 - t) ^ 1.5 -- snap in, ease out
			local dist = (cam.CFrame.Position - s.center).Magnitude
			local fall = 1 - math.clamp((dist - s.radius * 0.3) / (s.radius * 0.7), 0, 1)
			total += s.amount * env * fall
		end
	end
	camScript:SetAttribute(Attr.Shake, math.min(total, 1.5))
end)
