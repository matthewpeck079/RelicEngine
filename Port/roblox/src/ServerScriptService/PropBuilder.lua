--!strict
-- PROP BUILDER: builds the Blender kits (Shared.PropKit) wherever a PropSpot marker is.
-- Drop a part anywhere, tag it PropSpot, give it a Kit attribute ("TreeA", "FernR"...) and optionally KitScale.
-- When the game starts the kit is built with its base at the part's position and the part's rotation, and the
-- marker goes invisible. Markers added later (by other scripts) are built too.
local CollectionService = game:GetService("CollectionService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local PropKit = require(Shared:WaitForChild("PropKit"))

PropKit.prepareMasters()

local function build(spot: Instance)
	if not spot:IsA("BasePart") or spot:GetAttribute("Built") then
		return
	end
	local kit = spot:GetAttribute(Names.Attr.Kit)
	if type(kit) ~= "string" or not PropKit.Kits[kit] then
		warn("[PropBuilder] " .. spot:GetFullName() .. " has no valid Kit attribute")
		return
	end
	local scale = spot:GetAttribute(Names.Attr.KitScale)
	local base = spot.CFrame * CFrame.new(0, -spot.Size.Y / 2, 0) -- the marker's bottom face is the ground
	local ok, err = pcall(PropKit.place, kit, base, if type(scale) == "number" then scale else 1, spot.Parent)
	if not ok then
		warn("[PropBuilder] " .. tostring(err))
		return
	end
	spot:SetAttribute("Built", true)
	spot.Transparency = 1
	spot.CanCollide = false
	spot.CanQuery = false
	spot.CanTouch = false
end

for _, spot in CollectionService:GetTagged(Names.Tag.PropSpot) do
	build(spot)
end
CollectionService:GetInstanceAddedSignal(Names.Tag.PropSpot):Connect(build)
