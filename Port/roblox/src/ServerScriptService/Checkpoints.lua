-- CHECKPOINTS (server): parts tagged "Checkpoint" with an Order attribute. Reaching one saves it (only ever moving
-- forward); after a fall you come back at the furthest one you reached. Touching the part tagged "CourseFinish"
-- clears your checkpoint for the next run (no text on screen). Scripts can also finish it: CourseEvents.Finish:Fire(player).
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local CollectionService = game:GetService("CollectionService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local FX = Net.event("EventFX")

local best = {} -- [player] = checkpoint part
local finished = {}

local function playerFrom(hit)
	local model = hit:FindFirstAncestorOfClass("Model")
	return model and Players:GetPlayerFromCharacter(model)
end

local function hook(cp)
	if not cp:IsDescendantOf(workspace) then return end -- archived courses in ServerStorage never count
	cp.Touched:Connect(function(hit)
		local plr = playerFrom(hit)
		if not plr then return end
		local cur = best[plr]
		if not cur or (cp:GetAttribute(Attr.Order) or 0) > (cur:GetAttribute(Attr.Order) or 0) then
			best[plr] = cp
			plr:SetAttribute(Attr.Checkpoint, cp:GetAttribute(Attr.Order) or 0)
		end
	end)
end
for _, cp in CollectionService:GetTagged("Checkpoint") do hook(cp) end
CollectionService:GetInstanceAddedSignal("Checkpoint"):Connect(hook)

local function hookFinish(part)
	part.Touched:Connect(function(hit)
		local plr = playerFrom(hit)
		if plr and not finished[plr] then
			finished[plr] = true
			task.delay(6, function() finished[plr] = nil best[plr] = nil plr:SetAttribute(Attr.Checkpoint, 0) end)
		end
	end)
end
for _, p in CollectionService:GetTagged("CourseFinish") do hookFinish(p) end
CollectionService:GetInstanceAddedSignal("CourseFinish"):Connect(hookFinish)

-- other server scripts finish the course for a player with ServerStorage.CourseEvents.Finish:Fire(player)
-- (Building 5's collapse does: catching the neon sign is the end of the course)
local events = game:GetService("ServerStorage"):FindFirstChild("CourseEvents") or Instance.new("Folder")
events.Name = "CourseEvents"
events.Parent = game:GetService("ServerStorage")
local finishEvent = events:FindFirstChild("Finish") or Instance.new("BindableEvent")
finishEvent.Name = "Finish"
finishEvent.Parent = events
finishEvent.Event:Connect(function(plr)
	if typeof(plr) == "Instance" and plr:IsA("Player") and plr.Parent and not finished[plr] then
		finished[plr] = true
		task.delay(6, function() finished[plr] = nil best[plr] = nil plr:SetAttribute(Attr.Checkpoint, 0) end)
	end
end)

-- the story (StoryServer) puts a player at a checkpoint directly: new game, continue, chapter select.
-- ServerStorage.CourseEvents.SetCheckpoint:Fire(player, order) - this one replaces whatever they had, forward or back.
local setEvent = events:FindFirstChild("SetCheckpoint") or Instance.new("BindableEvent")
setEvent.Name = "SetCheckpoint"
setEvent.Parent = events
setEvent.Event:Connect(function(plr, order)
	if typeof(plr) ~= "Instance" or not plr:IsA("Player") or type(order) ~= "number" then return end
	for _, cp in CollectionService:GetTagged("Checkpoint") do
		if cp:GetAttribute(Attr.Order) == order and cp:IsDescendantOf(workspace) then
			best[plr] = cp
			finished[plr] = nil
			plr:SetAttribute(Attr.Checkpoint, order)
			return
		end
	end
	warn("[Checkpoints] no checkpoint with Order " .. tostring(order))
end)

local function onPlayer(plr)
	plr.CharacterAdded:Connect(function(char)
		local cp = best[plr]
		if not cp then return end
		local hrp = char:WaitForChild("HumanoidRootPart", 5)
		task.wait()
		if hrp and cp.Parent then
			-- you come back facing along the checkpoint part's X axis (the way the trail goes on from it)
			local pos = cp.Position - Vector3.new(0, cp.Size.Y / 2 - 3, 0)
			local ahead = cp.CFrame.XVector * Vector3.new(1, 0, 1)
			if ahead.Magnitude < 0.1 then ahead = Vector3.xAxis end
			char:PivotTo(CFrame.lookAt(pos, pos + ahead.Unit))
		end
	end)
end
for _, p in Players:GetPlayers() do onPlayer(p) end
Players.PlayerAdded:Connect(onPlayer)
Players.PlayerRemoving:Connect(function(p) best[p] = nil finished[p] = nil end)
