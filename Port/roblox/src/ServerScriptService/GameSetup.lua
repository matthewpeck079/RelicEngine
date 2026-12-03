-- GAME SETUP (server): applies the world-level numbers from ReplicatedStorage.GameSettings - gravity, jump height,
-- health - so they live in the same one place as everything else.
local Players = game:GetService("Players")
local StarterPlayer = game:GetService("StarterPlayer")
local Settings = require(game:GetService("ReplicatedStorage"):WaitForChild("GameSettings"))
local M = Settings.Movement

workspace.Gravity = M.Gravity
-- a jump flies under M.JumpGravity, not the world's gravity (ClimbController holds the difference off with a force), so
-- the Humanoid's own push is set to exactly the speed that arc takes off at: JumpHeight high under JumpGravity
local humanoidJumpHeight = M.JumpHeight * (M.JumpGravity or M.Gravity) / M.Gravity
StarterPlayer.CharacterUseJumpPower = false
StarterPlayer.CharacterJumpHeight = humanoidJumpHeight
StarterPlayer.CharacterMaxSlopeAngle = M.MaxSlopeAngle or 89

local function onCharacter(char)
	local hum = char:WaitForChild("Humanoid", 10)
	if hum then
		hum.UseJumpPower = false
		hum.JumpHeight = humanoidJumpHeight
		hum.MaxSlopeAngle = M.MaxSlopeAngle or 89
		hum.MaxHealth = M.MaxHealth
		hum.Health = M.MaxHealth
		-- UNCHARTED 1 health: no bar, no pickups - a few seconds out of the line of fire and Drake recovers.
		-- (The HUD reads Health directly: the screen desaturates while it's down and bleeds colour back as it climbs.)
		local lastHurt = os.clock()
		hum.HealthChanged:Connect(function(h)
			if h > 0 and h < hum.MaxHealth then
				lastHurt = os.clock()
			end
		end)
		task.spawn(function()
			while hum.Parent and hum.Health > 0 do
				task.wait(0.2)
				if os.clock() - lastHurt >= (M.HealthRegenDelay or 3.5) and hum.Health < hum.MaxHealth then
					hum.Health = math.min(hum.MaxHealth, hum.Health + (M.HealthRegenRate or 26) * 0.2)
					lastHurt = os.clock() - (M.HealthRegenDelay or 3.5) -- keep regenerating until full
				end
			end
		end)
	end
end
local function onPlayer(plr)
	plr.CharacterAdded:Connect(onCharacter)
	if plr.Character then
		task.spawn(onCharacter, plr.Character)
	end
end
for _, p in Players:GetPlayers() do
	onPlayer(p)
end
Players.PlayerAdded:Connect(onPlayer)
