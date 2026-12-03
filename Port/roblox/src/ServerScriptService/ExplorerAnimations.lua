-- Animation set for the explorer player character: Roblox's Rthro pack (idle, walk, run, jump, fall, climb), made for
-- standard R15 bodies with realistic proportions. The default Animate script reads its clips from StringValues inside it
-- and reloads them when an AnimationId changes, so this swaps them in on every spawn.
local Players = game:GetService("Players")

local ANIMS = {
	idle = { Animation1 = "rbxassetid://2510196951", Animation2 = "rbxassetid://2510197257" },
	walk = { WalkAnim = "rbxassetid://2510202577" },
	run = { RunAnim = "rbxassetid://2510198475" },
	jump = { JumpAnim = "rbxassetid://2510197830" },
	fall = { FallAnim = "rbxassetid://2510195892" },
	climb = { ClimbAnim = "rbxassetid://2510192778" },
}

local function apply(char: Model)
	local animate = char:WaitForChild("Animate", 10)
	if not animate then return end
	for state, clips in ANIMS do
		local folder = animate:WaitForChild(state, 5)
		if folder then
			for clipName, id in clips do
				local a = folder:FindFirstChild(clipName)
				if a and a:IsA("Animation") then a.AnimationId = id end
			end
		end
	end
end

local function watch(p: Player)
	p.CharacterAdded:Connect(apply)
	if p.Character then task.spawn(apply, p.Character) end
end
Players.PlayerAdded:Connect(watch)
for _, p in Players:GetPlayers() do watch(p) end
