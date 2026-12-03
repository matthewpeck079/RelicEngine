--!strict
-- LOADING COVER: runs before anything else on the client. It replaces Roblox's default loading screen with
-- plain black (plus a faint spinner bottom-right) so the world never flashes on screen between the loading
-- screen and the boot logos. It hands off invisibly once StoryClient's own black screen exists.
local ReplicatedFirst = game:GetService("ReplicatedFirst")
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local TweenService = game:GetService("TweenService")

local pg = Players.LocalPlayer:WaitForChild("PlayerGui")
local cover = Instance.new("ScreenGui")
cover.Name = "LoadingCover"
cover.IgnoreGuiInset = true
cover.ResetOnSpawn = false
cover.DisplayOrder = 1000
cover.Parent = pg
local black = Instance.new("Frame")
black.Size = UDim2.fromScale(1, 1)
black.BackgroundColor3 = Color3.new(0, 0, 0)
black.BorderSizePixel = 0
black.Parent = cover
ReplicatedFirst:RemoveDefaultLoadingScreen()

-- a small, dim spinning arc so a slow load doesn't look frozen
local spin = Instance.new("Frame")
spin.AnchorPoint = Vector2.new(1, 1)
spin.Position = UDim2.new(1, -40, 1, -40)
spin.Size = UDim2.fromOffset(18, 18)
spin.BackgroundTransparency = 1
spin.Parent = black
local corner = Instance.new("UICorner")
corner.CornerRadius = UDim.new(1, 0)
corner.Parent = spin
local stroke = Instance.new("UIStroke")
stroke.Thickness = 2
stroke.Color = Color3.fromRGB(200, 190, 170)
stroke.Transparency = 1
stroke.Parent = spin
local grad = Instance.new("UIGradient")
grad.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0), NumberSequenceKeypoint.new(0.5, 0.2), NumberSequenceKeypoint.new(0.501, 1), NumberSequenceKeypoint.new(1, 1) })
grad.Parent = stroke
-- only show the spinner if loading takes more than a moment
task.delay(1.5, function()
	if cover.Parent then
		TweenService:Create(stroke, TweenInfo.new(0.6), { Transparency = 0.5 }):Play()
	end
end)
local spinConn = RunService.RenderStepped:Connect(function(dt)
	spin.Rotation = (spin.Rotation + dt * 300) % 360
end)

if not game:IsLoaded() then game.Loaded:Wait() end

-- wait for the story UI's black screen (or give up after 30 s so a broken load never traps the player)
local t0 = os.clock()
local story: Instance? = nil
while os.clock() - t0 < 30 do
	story = pg:FindFirstChild("Story")
	if story and story:FindFirstChild("Fade") then break end
	task.wait(0.05)
end
-- one more frame so StoryClient's black is drawn underneath, then fade the cover (black over black = seamless)
RunService.RenderStepped:Wait()
spinConn:Disconnect()
local tw = TweenService:Create(black, TweenInfo.new(0.5, Enum.EasingStyle.Sine), { BackgroundTransparency = 1 })
TweenService:Create(stroke, TweenInfo.new(0.3), { Transparency = 1 }):Play()
tw:Play()
tw.Completed:Wait()
cover:Destroy()
