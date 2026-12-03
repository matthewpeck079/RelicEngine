-- Relays each player's climbing animation so everyone else can play it.
-- The client sends a clip name + side (1 = right, -1 = left) when it changes - with leaps and reaches also the hold
-- they go for (its grip point and wall normal) - the server checks it and stores it on the character. Other clients
-- restart the clip whenever ClimbPoseT changes, and their hands reach for that hold.
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")

local event = Net.event("ClimbPose")
local VALID = {
	[""] = true, hang = true, shimmy = true, catch = true, leapup = true, leapside = true, hop = true,
	corner = true, reachside = true, mantle = true, eject = true, drop = true, leapdown = true,
	climbup = true, climbdown = true, climbside = true, reachup = true, pole = true, poleidle = true,
	ladder = true, ladderidle = true, rope = true, pitonstab = true, pitonhang = true, struggle = true,
	takedown = true, hangaim = true, slip = true, fall = true,
	vault = true, clamber = true, -- on foot (ClimbController's Vault module)
}
local MIN_GAP = 0.05

local lastApplied = {}
local pending = {}

local MAX_TO = 16 -- a leap's hold is never further than this from the character

local function finite(v)
	return v.X == v.X and v.Y == v.Y and v.Z == v.Z and math.abs(v.X) < 1e6 and math.abs(v.Y) < 1e6 and math.abs(v.Z) < 1e6
end

local function apply(player, pose, dir, to, toN)
	local character = player.Character
	if not character then
		return
	end
	local root = character:FindFirstChild("HumanoidRootPart")
	local ok = typeof(to) == "Vector3" and typeof(toN) == "Vector3" and finite(to) and finite(toN)
		and root ~= nil and (to - root.Position).Magnitude <= MAX_TO and math.abs(toN.Magnitude - 1) < 0.05
	character:SetAttribute(Attr.ClimbPoseTo, if ok then to else nil)
	character:SetAttribute(Attr.ClimbPoseToN, if ok then toN else nil)
	character:SetAttribute(Attr.ClimbPoseDir, dir)
	character:SetAttribute(Attr.ClimbPose, pose)
	character:SetAttribute(Attr.ClimbPoseT, workspace:GetServerTimeNow())
	lastApplied[player] = os.clock()
end

event.OnServerEvent:Connect(function(player, pose, dir, to, toN)
	if type(pose) ~= "string" or not VALID[pose] then
		return
	end
	if dir ~= 1 and dir ~= -1 then
		dir = 1
	end
	local since = os.clock() - (lastApplied[player] or 0)
	if since >= MIN_GAP then
		apply(player, pose, dir, to, toN)
		return
	end
	-- too soon: keep only the newest clip and apply it once the gap has passed
	local first = pending[player] == nil
	pending[player] = { pose, dir, to, toN }
	if first then
		task.delay(MIN_GAP - since, function()
			local latest = pending[player]
			pending[player] = nil
			if latest and player.Parent then
				apply(player, latest[1], latest[2], latest[3], latest[4])
			end
		end)
	end
end)

Players.PlayerRemoving:Connect(function(player)
	lastApplied[player] = nil
	pending[player] = nil
end)
