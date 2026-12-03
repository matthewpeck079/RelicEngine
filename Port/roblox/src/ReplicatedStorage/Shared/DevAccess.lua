--!strict
-- DEVACCESS: who gets the developer tools (dev panel, readouts, debug drawing, chapter jumps).
--   eligible(player)  could use them: in Studio everyone; in a live server only the game's owner (the place's
--                     creator, or rank 255 in the group that owns it). Everyone else never sees the build screen.
--   isDev(player)     eligible AND picked "Dev build" on the build screen shown before the title. Pick "Regular" and
--                     every dev function is off for the session - the game exactly as players get it.
-- The choice lives in the player's BuildMode attribute ("Regular" / "Dev"). Only the server sets it, it only accepts
-- "Dev" from an eligible player, and it re-checks isDev for every dev command - editing a client unlocks nothing.
local RunService = game:GetService("RunService")

local DevAccess = {}
DevAccess.ModeAttr = "BuildMode"
local cache: { [Player]: boolean } = {}

function DevAccess.eligible(player: Player): boolean
	if RunService:IsStudio() then
		return true
	end
	local c = cache[player]
	if c ~= nil then
		return c
	end
	local ok = false
	if game.CreatorType == Enum.CreatorType.User then
		ok = player.UserId == game.CreatorId
	else
		local success, rank = pcall(function()
			return player:GetRankInGroup(game.CreatorId)
		end)
		ok = success and rank >= 255
	end
	cache[player] = ok
	return ok
end

function DevAccess.isDev(player: Player): boolean
	return DevAccess.eligible(player) and player:GetAttribute(DevAccess.ModeAttr) == "Dev"
end

-- client dev scripts: wait for the build screen's choice, then answer isDev (no wait for players who can't be devs)
function DevAccess.awaitDev(player: Player): boolean
	if not DevAccess.eligible(player) then
		return false
	end
	while player.Parent and player:GetAttribute(DevAccess.ModeAttr) == nil do
		player:GetAttributeChangedSignal(DevAccess.ModeAttr):Wait()
	end
	return DevAccess.isDev(player)
end

-- server only: record the choice, once per session ("Dev" only sticks for an eligible player)
function DevAccess.setMode(player: Player, want: any)
	if player:GetAttribute(DevAccess.ModeAttr) ~= nil then
		return
	end
	player:SetAttribute(DevAccess.ModeAttr, if want == "Dev" and DevAccess.eligible(player) then "Dev" else "Regular")
end

return DevAccess
