--!strict
-- PROP GROUNDING (server): no prop is ever shown floating. When the game starts, and whenever a prop is added to a
-- Props folder later (PropBuilder spots, scripts, anything), every prop is settled with the one shared rule
-- (Shared.PropKit.settle): standing props down on the ground under ALL of their base (a slope's uphill side sinks in,
-- the downhill side never shows daylight), wall-hung ones (vines) against a wall or trunk. A prop that can't stand
-- where it was put without floating - over a drop, on ground too steep for it - is taken out, and the output says so,
-- so it can be moved in Studio.
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local PropKit = require(ReplicatedStorage:WaitForChild("Shared"):WaitForChild("PropKit"))

local function isProp(inst: Instance): boolean
	return inst:IsA("Model") and inst:GetAttribute("Kit") ~= nil and inst:FindFirstAncestor("Props") ~= nil
		and not (inst.Parent and inst.Parent:IsA("Model")) -- a whole prop, not a layer group inside one
end

local fixed, removed = 0, {}
local function settle(m: Model)
	if not m.Parent then
		return
	end
	local ok, result = pcall(PropKit.settle, m)
	if not ok then
		warn("[PropGrounding] " .. m:GetFullName() .. ": " .. tostring(result))
		return
	end
	if result == "lowered" or result == "moved" then
		fixed += 1
	elseif result == "unfit" then
		table.insert(removed, string.format("%s at (%.0f, %.0f, %.0f)", m.Name, m:GetPivot().X, m:GetPivot().Y, m:GetPivot().Z))
		m:Destroy()
	end
end

local all = {}
for _, d in workspace:GetDescendants() do
	if isProp(d) then
		table.insert(all, d)
	end
end
for i, m in all do
	settle(m)
	if i % 150 == 0 then
		task.wait()
	end
end
if fixed > 0 or #removed > 0 then
	warn(string.format("[PropGrounding] %d props were floating: %d put down on the ground, %d removed (no ground for them there): %s",
		fixed + #removed, fixed, #removed, table.concat(removed, "; ")))
end

-- props added while the game runs: settled as soon as they're in place
workspace.DescendantAdded:Connect(function(d)
	if isProp(d) then
		task.defer(function()
			local before = #removed
			settle(d :: Model)
			if #removed > before then
				warn("[PropGrounding] removed a floating prop: " .. removed[#removed])
			end
		end)
	end
end)
