--!strict
-- NET: every RemoteEvent in one place (ReplicatedStorage.Remotes), looked up by name, plus the server-side checks every
-- remote should use. A new feature that talks to the server: add its name to EVENTS, then Net.event("Name") on both
-- sides, and on the server validate with the helpers below before trusting anything the client sent.
--   Net.event(name)                       -> the RemoteEvent (the server creates it if missing; clients wait for it)
--   Net.allow(player, key, minGap)        -> false if this player did `key` less than minGap seconds ago (rate limit)
--   Net.isVector(v, maxMagnitude?)        -> a real, finite Vector3 (not NaN / huge)
--   Net.isNumber(n, min?, max?)           -> a real, finite number in range
--   Net.alive(player)                     -> character, root, humanoid if the player is alive (else nil)
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local RS = game:GetService("ReplicatedStorage")

local Net = {}

-- every remote in the game: short name -> RemoteEvent name in ReplicatedStorage.Remotes
local EVENTS: { [string]: string } = {
	ClimbPose = "ClimbPoseEvent", -- client -> server: climb clip changes (relayed to everyone as character attributes)
	ClimbAction = "ClimbActionEvent", -- client -> server: pitons, crumbling holds, ledge takedowns
	EventFX = "EventFX", -- server -> clients: scripted-event effects (shake, dust, banners)
	Pistol = "PistolEvent", -- both ways: shots, reloads, ammo, hit markers
	Dev = "DevCommand", -- client -> server: the dev panel (owner / Studio only)
	Story = "StoryEvent", -- both ways: title menu choices (new game / continue / chapter), the save, autosave notices, chapter end
}
Net.EVENTS = EVENTS

local folder: Folder
if RunService:IsServer() then
	folder = RS:FindFirstChild("Remotes") :: Folder
	if not folder then
		folder = Instance.new("Folder")
		folder.Name = "Remotes"
		folder.Parent = RS
	end
else
	folder = RS:WaitForChild("Remotes") :: Folder
end

function Net.event(name: string): RemoteEvent
	local real = EVENTS[name]
	assert(real, "[Net] unknown remote " .. tostring(name) .. " (add it to EVENTS in ReplicatedStorage.Shared.Net)")
	local ev = folder:FindFirstChild(real)
	if not ev then
		if RunService:IsServer() then
			ev = Instance.new("RemoteEvent")
			ev.Name = real
			ev.Parent = folder
		else
			ev = folder:WaitForChild(real)
		end
	end
	return ev :: RemoteEvent
end

-- per-player rate limiting
local last: { [Player]: { [string]: number } } = {}
function Net.allow(player: Player, key: string, minGap: number): boolean
	local t = last[player]
	if not t then
		t = {}
		last[player] = t
	end
	local now = os.clock()
	if now - (t[key] or -math.huge) < minGap then
		return false
	end
	t[key] = now
	return true
end
if RunService:IsServer() then
	Players.PlayerRemoving:Connect(function(p)
		last[p] = nil
	end)
end

function Net.isVector(v: any, maxMagnitude: number?): boolean
	return typeof(v) == "Vector3" and v == v and v.Magnitude < (maxMagnitude or 1e6)
end

function Net.isNumber(n: any, min: number?, max: number?): boolean
	return type(n) == "number" and n == n and n > -math.huge and n < math.huge and n >= (min or -math.huge) and n <= (max or math.huge)
end

function Net.alive(player: Player): (Model?, BasePart?, Humanoid?)
	local ch = player.Character
	local hrp = ch and ch:FindFirstChild("HumanoidRootPart") :: BasePart?
	local hum = ch and ch:FindFirstChildOfClass("Humanoid")
	if ch and hrp and hum and hum.Health > 0 then
		return ch, hrp, hum
	end
	return nil, nil, nil
end

return Net
