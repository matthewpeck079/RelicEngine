-- DRESS EXPLORER (server): the player model - an original explorer (mid-30s, brown hair, blue eyes, jungle-green field
-- shirt, denim jeans, work boots, a leather harness the AK-47 rides on) modelled in Blender as one triangle mesh per body
-- part: head, upper / mid / lower torso, upper arms, lower arms, hands, upper legs, lower legs, feet, plus the pieces
-- that need their own colour (hair, eyes, brows, lips, stubble, buttons, belt and buckle, harness and its metal, rolled
-- sleeve cuffs, boot soles). Each mesh is welded to the R15 part it belongs to and sized to that part, so the body bends
-- with the rig; the limbs were built between the rig's real joint positions with overlapping rounded ends, so the joints
-- don't open up. The R15 parts themselves go invisible.
-- Meshes: ServerStorage.ExplorerBody (asset 96785584497065). Source: bloxcharted_textures.blend, scene "Explorer".
-- The harness's two back loops sit where the AK hangs (Pistol's LONG_SLING on the UpperTorso).
local Players = game:GetService("Players")
local ServerStorage = game:GetService("ServerStorage")
local kit = ServerStorage:WaitForChild("ExplorerBody")
local FLIP = CFrame.Angles(0, math.pi, 0) -- Roblox's mesh import turns the meshes round

-- the R15 body the meshes were built on (part sizes, studs); other avatars are fitted by scaling per axis
local REF = {
	Head = Vector3.new(1.198, 1.202, 1.199), UpperTorso = Vector3.new(1.815, 1.773, 1.110), LowerTorso = Vector3.new(1.696, 0.566, 0.952),
	LeftUpperArm = Vector3.new(0.570, 1.095, 0.783), LeftLowerArm = Vector3.new(0.627, 0.948, 0.617), LeftHand = Vector3.new(0.693, 1.102, 0.744),
	RightUpperArm = Vector3.new(0.570, 1.095, 0.783), RightLowerArm = Vector3.new(0.627, 0.948, 0.617), RightHand = Vector3.new(0.693, 1.102, 0.744),
	LeftUpperLeg = Vector3.new(0.760, 1.379, 0.769), LeftLowerLeg = Vector3.new(0.742, 1.077, 0.821), LeftFoot = Vector3.new(0.836, 0.628, 1.242),
	RightUpperLeg = Vector3.new(0.760, 1.379, 0.769), RightLowerLeg = Vector3.new(0.742, 1.077, 0.821), RightFoot = Vector3.new(0.836, 0.628, 1.242),
}
-- mesh -> { body part, its centre's offset from the part's centre, its size }  (measured in Blender)
local FIT = {
	X_Belt = { "LowerTorso", Vector3.new(0.0000, 0.1400, 0.0790), Vector3.new(1.2131, 0.1800, 0.7262) },
	X_BeltBuckle = { "LowerTorso", Vector3.new(0.0000, 0.1400, -0.3041), Vector3.new(0.1700, 0.1500, 0.0300) },
	X_Buttons = { "UpperTorso", Vector3.new(0.0000, 0.0510, -0.3819), Vector3.new(0.0450, 1.0850, 0.1587) },
	X_Chest = { "UpperTorso", Vector3.new(0.0000, 0.3345, -0.0259), Vector3.new(1.8761, 1.1271, 0.8220) },
	X_Hair = { "Head", Vector3.new(0.0000, 0.2140, 0.0517), Vector3.new(1.0350, 0.8300, 0.9787) },
	X_Harness = { "UpperTorso", Vector3.new(0.0000, 0.1583, 0.0693), Vector3.new(0.9260, 1.4384, 1.0760) },
	X_HarnessMetal = { "UpperTorso", Vector3.new(0.0000, -0.0240, 0.0428), Vector3.new(0.8081, 1.3100, 1.0418) },
	X_Head = { "Head", Vector3.new(0.0000, -0.0681, -0.0203), Vector3.new(0.9489, 1.2141, 0.8732) },
	X_Hips = { "LowerTorso", Vector3.new(0.0000, -0.1650, 0.1000), Vector3.new(1.4411, 0.5900, 0.7011) },
	X_JeansDetail = { "LowerTorso", Vector3.new(0.0000, -0.1350, 0.0811), Vector3.new(0.7527, 0.3900, 0.7222) },
	X_LFoot = { "LeftFoot", Vector3.new(0.0050, 0.0480, -0.0900), Vector3.new(0.4000, 0.5700, 1.1000) },
	X_LHand = { "LeftHand", Vector3.new(-0.0965, 0.2931, 0.1080), Vector3.new(0.2559, 0.3919, 0.3152) },
	X_LLowerArm = { "LeftLowerArm", Vector3.new(-0.0042, 0.0398, 0.0400), Vector3.new(0.4384, 0.7284, 0.2705) },
	X_LLowerLeg = { "LeftLowerLeg", Vector3.new(-0.0020, 0.1267, -0.0400), Vector3.new(0.4153, 0.8388, 0.6079) },
	X_LSleeveRoll = { "LeftUpperArm", Vector3.new(0.0290, -0.1840, 0.0922), Vector3.new(0.4234, 0.3124, 0.4127) },
	X_LSole = { "LeftFoot", Vector3.new(0.0050, -0.2720, -0.0800), Vector3.new(0.4300, 0.0700, 1.1200) },
	X_LUpperArm = { "LeftUpperArm", Vector3.new(0.1268, -0.0026, 0.0401), Vector3.new(0.6572, 0.8654, 0.4905) },
	X_LUpperLeg = { "LeftUpperLeg", Vector3.new(-0.0709, -0.0273, 0.0357), Vector3.new(0.5046, 1.2094, 0.5904) },
	X_MidTorso = { "UpperTorso", Vector3.new(0.0000, -0.4990, 0.0125), Vector3.new(1.3030, 0.6200, 0.6646) },
	X_RFoot = { "RightFoot", Vector3.new(-0.0050, 0.0480, -0.0900), Vector3.new(0.4000, 0.5700, 1.1000) },
	X_RHand = { "RightHand", Vector3.new(0.0965, 0.2931, 0.1098), Vector3.new(0.2559, 0.3919, 0.3115) },
	X_RLowerArm = { "RightLowerArm", Vector3.new(0.0042, 0.0398, 0.0400), Vector3.new(0.4384, 0.7284, 0.2705) },
	X_RLowerLeg = { "RightLowerLeg", Vector3.new(0.0020, 0.1269, -0.0400), Vector3.new(0.4153, 0.8382, 0.6083) },
	X_RSleeveRoll = { "RightUpperArm", Vector3.new(-0.0290, -0.1840, 0.0922), Vector3.new(0.4234, 0.3124, 0.4127) },
	X_RSole = { "RightFoot", Vector3.new(-0.0050, -0.2720, -0.0800), Vector3.new(0.4300, 0.0700, 1.1200) },
	X_RUpperArm = { "RightUpperArm", Vector3.new(-0.1268, -0.0021, 0.0404), Vector3.new(0.6572, 0.8693, 0.4724) },
	X_RUpperLeg = { "RightUpperLeg", Vector3.new(0.0709, -0.0272, 0.0356), Vector3.new(0.5046, 1.2092, 0.5891) },
}
-- PS2-style painted textures: the head has its own cylindrical-mapped face texture, everything else shares one baked atlas
local HEAD_TEX = "rbxassetid://133955040256226"
local BODY_TEX = "rbxassetid://114751898274443"
local SKIN, SHIRT, SHIRT_DARK = Color3.fromRGB(224, 170, 132), Color3.fromRGB(92, 118, 72), Color3.fromRGB(72, 94, 56)
local DENIM, DENIM_DARK = Color3.fromRGB(70, 90, 126), Color3.fromRGB(54, 70, 100)
local LEATHER, LEATHER_DARK, BOOT = Color3.fromRGB(126, 80, 46), Color3.fromRGB(90, 58, 34), Color3.fromRGB(96, 64, 40)
local M = Enum.Material
-- mesh name (without X_ / X_R / X_L) -> colour, material, transparency
local LOOK = {
	Chest = { SHIRT, M.SmoothPlastic }, MidTorso = { SHIRT, M.SmoothPlastic }, UpperArm = { SHIRT, M.SmoothPlastic }, SleeveRoll = { SHIRT_DARK, M.SmoothPlastic },
	Buttons = { Color3.fromRGB(40, 36, 30), M.SmoothPlastic },
	Hips = { DENIM, M.SmoothPlastic }, UpperLeg = { DENIM, M.SmoothPlastic }, LowerLeg = { DENIM, M.SmoothPlastic }, JeansDetail = { DENIM_DARK, M.SmoothPlastic },
	Belt = { LEATHER_DARK, M.SmoothPlastic }, BeltBuckle = { Color3.fromRGB(176, 150, 98), M.Metal },
	Harness = { LEATHER, M.SmoothPlastic }, HarnessMetal = { Color3.fromRGB(176, 150, 98), M.Metal },
	Foot = { BOOT, M.SmoothPlastic }, Sole = { Color3.fromRGB(30, 26, 22), M.Rubber },
	LowerArm = { SKIN, M.SmoothPlastic }, Hand = { SKIN, M.SmoothPlastic }, Head = { SKIN, M.SmoothPlastic },
	Hair = { Color3.fromRGB(86, 56, 36), M.SmoothPlastic }, Brows = { Color3.fromRGB(66, 42, 26), M.SmoothPlastic },
	EyeWhites = { Color3.fromRGB(238, 234, 226), M.SmoothPlastic }, Irises = { Color3.fromRGB(64, 124, 186), M.SmoothPlastic },
	Pupils = { Color3.fromRGB(14, 14, 16), M.SmoothPlastic }, Lips = { Color3.fromRGB(150, 92, 80), M.SmoothPlastic },
	Stubble = { Color3.fromRGB(120, 92, 74), M.SmoothPlastic, 0.55 },
}
local function lookOf(name: string)
	local key = (name:gsub("^X_[RL]?", ""))
	if LOOK[key] then return LOOK[key] end
	return LOOK[(name:gsub("^X_", ""))]
end

local function dress(char: Model)
	local hum = char:WaitForChild("Humanoid", 10)
	if not hum then return end
	for part in REF do
		if not char:WaitForChild(part, 10) then return end
	end
	task.wait(0.2)
	if not char.Parent then return end
	-- the explorer replaces the avatar's own look
	for _, o in char:GetChildren() do
		if o:IsA("Accessory") or o:IsA("Clothing") or o:IsA("ShirtGraphic") or o:IsA("BodyColors") then o:Destroy() end
	end
	local head = char:FindFirstChild("Head")
	if head then
		for _, d in head:GetChildren() do if d:IsA("Decal") then d:Destroy() end end
	end
	local old = char:FindFirstChild("ExplorerBody")
	if old then old:Destroy() end
	for part in REF do
		local bp = char:FindFirstChild(part)
		if bp and bp:IsA("BasePart") then bp.Transparency = 1 end
	end
	local folder = Instance.new("Folder")
	folder.Name = "ExplorerBody"
	local count = 0
	for name, f in FIT do
		local part = char:FindFirstChild(f[1])
		local src = kit:FindFirstChild(name)
		if part and part:IsA("BasePart") and src then
			local s = part.Size / REF[f[1]]
			local m = src:Clone()
			m.Size = f[3] * s
			m.CFrame = part.CFrame * CFrame.new(f[2] * s) * FLIP
			local look = lookOf(name)
			if look then
				m.Color = look[1]
				m.Material = Enum.Material.SmoothPlastic
				m.Transparency = look[3] or 0
			end
			m.TextureID = if name == "X_Head" then HEAD_TEX else BODY_TEX
			m.Anchored = false
			m.CanCollide = false
			m.CanQuery = false
			m.CanTouch = false
			m.Massless = true
			m.CastShadow = name ~= "X_Stubble"
			local w = Instance.new("WeldConstraint")
			w.Part0 = part
			w.Part1 = m
			w.Parent = m
			m.Parent = folder
			count += 1
		end
	end
	folder.Parent = char
	char:SetAttribute("LayerModel", "Explorer_Blender")
	char:SetAttribute("BlenderLayers", true)
	char:SetAttribute("LayerParts", count)
end

local function watch(p: Player)
	p.CharacterAdded:Connect(dress)
	if p.Character then task.spawn(dress, p.Character) end
end
Players.PlayerAdded:Connect(watch)
for _, p in Players:GetPlayers() do watch(p) end
