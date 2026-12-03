-- PROLOGUE WADE (server): Wade Hollis, Rook's older partner, in the prologue at Field Station Seven. An original
-- character on the same 53-bone skeleton as the explorer, so he plays the same mocap clips (idle, walk).
--   * waits by the truck while the intro plays
--   * when someone reaches the gate he walks up to the chained front door
--   * when someone reaches the crates by the shed he goes round below the east window (he shouts up to Rook from
--     there in the closing scene)
--   * back to the truck whenever a player is sent to the chapter's start (a new run of the chapter)
-- He's anchored and moved along straight lines at his walk's captured pace; nothing collides with him.
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local Markers = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Markers"))

local WALK_SPEED = 3.4                  -- studs/s: an unhurried older man (the walk clip was captured at 2.9)
local WALK_MADE = 2.9
local IDLE, WALK = 109689263141887, 122082378035325

local folder = workspace:WaitForChild("Prologue")
local wade = game:GetService("ServerStorage"):WaitForChild("WadeHollis"):Clone()
wade.Name = "Wade"
local root = wade:WaitForChild("RootPart")
local low = math.huge
for _, p in wade:GetChildren() do
	if p:IsA("MeshPart") then low = math.min(low, p.Position.Y - p.Size.Y / 2) end
end
local feet = low - root.Position.Y   -- the root part sits this far above his soles
root.Anchored = true
wade.Parent = folder
local animator = wade:FindFirstChildOfClass("AnimationController"):FindFirstChildOfClass("Animator")
local function track(id, looped)
	local a = Instance.new("Animation")
	a.AnimationId = "rbxassetid://" .. id
	local t = animator:LoadAnimation(a)
	t.Looped = looped
	return t
end
local idle, walk = track(IDLE, true), track(WALK, true)
idle:Play(0)

local function standAt(cf: CFrame)   -- a marker at ground level: put his soles on it, facing its look
	local look = cf.LookVector * Vector3.new(1, 0, 1)
	if look.Magnitude < 1e-3 then look = Vector3.zAxis end
	root.CFrame = CFrame.lookAt(cf.Position, cf.Position + look.Unit) * CFrame.new(0, -feet, 0)
end
local moving = 0
local function walkTo(path: { string })
	moving += 1
	local me = moving
	walk:Play(0.25, 1, WALK_SPEED / WALK_MADE)
	idle:AdjustWeight(0.001, 0.25)
	for _, name in path do
		local target = Markers.position(name, root.Position)
		while me == moving do
			local here = root.Position + Vector3.new(0, feet, 0)
			local to = (target - here) * Vector3.new(1, 0, 1)
			if to.Magnitude < 0.3 then break end
			local dt = RunService.Heartbeat:Wait()
			local step = math.min(to.Magnitude, WALK_SPEED * dt)
			local pos = here + to.Unit * step
			pos = Vector3.new(pos.X, target.Y, pos.Z)
			root.CFrame = CFrame.lookAt(pos, pos + to.Unit) * CFrame.new(0, -feet, 0)
		end
	end
	if me ~= moving then return end
	walk:Stop(0.3)
	idle:AdjustWeight(1, 0.3)
	standAt(Markers.cframe(path[#path], root.CFrame))
end

local stage = 0
local function reset()
	moving += 1
	walk:Stop(0)
	idle:AdjustWeight(1, 0)
	stage = 0
	standAt(Markers.cframe("Pro_WadeTruck", root.CFrame))
end
reset()

local function anyoneNear(name: string, radius: number): boolean
	local at = Markers.position(name, Vector3.new(0, -1e6, 0))
	for _, p in Players:GetPlayers() do
		-- (not while a cutscene places the hero: the intro stands Rook 15 studs from the gate)
		local hrp = p:GetAttribute("InCutscene") ~= true and p.Character and p.Character:FindFirstChild("HumanoidRootPart")
		if hrp and ((hrp.Position - at) * Vector3.new(1, 0, 1)).Magnitude < radius and math.abs(hrp.Position.Y - at.Y) < 30 then
			return true
		end
	end
	return false
end

while true do
	task.wait(0.2)
	local starting = false
	for _, p in Players:GetPlayers() do   -- a player being put at the chapter's start (its intro) brings him back
		local hrp = p:GetAttribute("InCutscene") == true and p.Character and p.Character:FindFirstChild("HumanoidRootPart")
		if hrp and (hrp.Position - Markers.position("Pro_Start", Vector3.zero)).Magnitude < 8 then starting = true end
	end
	if stage > 0 and (starting or anyoneNear("Pro_Start", 6)) then
		reset()   -- someone is starting the chapter again
	elseif stage == 0 and anyoneNear("Pro_WadeGate", 9) then
		stage = 1
		task.spawn(walkTo, { "Pro_WadeGate", "Pro_WadeDoor" })
	elseif stage <= 1 and anyoneNear("Pro_WadeBelow", 16) then
		stage = 2
		task.spawn(walkTo, { "Pro_WadeBelow" })
	end
end
