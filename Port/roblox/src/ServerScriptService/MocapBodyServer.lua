-- MOCAP BODY (server): every character wears the explorer's mocap body (ServerStorage.MocapExplorer: an original
-- explorer on Quaternius' CC0 53-bone skeleton, with three spine bones, collarbones, fingers and toes). The body is
-- welded to the HumanoidRootPart with its feet on the ground; the R15 parts stay underneath, invisible, for physics,
-- hit boxes and everything welded to them (the guns, the holster). StarterPlayerScripts.MocapBody animates it.
local Players = game:GetService("Players")
local ServerStorage = game:GetService("ServerStorage")

local template = ServerStorage:WaitForChild("MocapExplorer")
local R15 = {
	"Head", "UpperTorso", "LowerTorso", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm",
	"RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot",
}

local function dress(char: Model)
	if char:FindFirstChild("MocapBody") then return end
	local hrp = char:WaitForChild("HumanoidRootPart", 10) :: BasePart?
	local hum = char:WaitForChild("Humanoid", 10) :: Humanoid?
	if not (hrp and hum) or char.Parent == nil then return end
	for _, n in R15 do
		if not char:WaitForChild(n, 10) then return end
	end
	local body = template:Clone()
	body.Name = "MocapBody"
	local root = body:FindFirstChild("RootPart") :: BasePart
	-- the lowest point of the body in its rest pose, below the root part: that goes on the ground
	local low = math.huge
	for _, p in body:GetChildren() do
		if p:IsA("MeshPart") then low = math.min(low, p.Position.Y - p.Size.Y / 2) end
	end
	local feet = low - root.Position.Y
	for _, p in body:GetDescendants() do
		if p:IsA("BasePart") then
			p.Anchored = false
			p.CanCollide, p.CanQuery, p.CanTouch, p.Massless = false, false, false, true
		end
	end
	local ground = hrp.CFrame * CFrame.new(0, -(hum.HipHeight + hrp.Size.Y / 2), 0)
	body:PivotTo(body:GetPivot() * root.CFrame:Inverse() * ground * CFrame.new(0, -feet, 0))
	local weld = Instance.new("Weld")
	weld.Name = "MocapWeld"
	weld.Part0, weld.Part1 = hrp, root
	weld.C0 = hrp.CFrame:ToObjectSpace(root.CFrame)
	weld.Parent = root
	body.Parent = char
	-- the old body goes invisible (its joints keep moving: MocapBody keeps them on the new body's bones)
	for _, n in R15 do
		local p = char:FindFirstChild(n)
		if p and p:IsA("BasePart") then p.Transparency = 1 end
		local face = p and p:FindFirstChildOfClass("Decal")
		if face then face.Transparency = 1 end
	end
	local harness = char:FindFirstChild("Harness")
	if harness then
		for _, p in harness:GetDescendants() do
			if p:IsA("BasePart") then p.Transparency = 1 end
		end
	end
	for _, f in char:GetChildren() do   -- the old body's layered dressing, if a dresser added any
		if f:IsA("Folder") and f.Name:match("^L%d_") then
			for _, p in f:GetDescendants() do
				if p:IsA("BasePart") then p.Transparency = 1 end
			end
		end
	end
end

local function watch(plr: Player)
	plr.CharacterAdded:Connect(function(char) task.defer(dress, char) end)
	if plr.Character then task.defer(dress, plr.Character) end
end
Players.PlayerAdded:Connect(watch)
for _, plr in Players:GetPlayers() do watch(plr) end
