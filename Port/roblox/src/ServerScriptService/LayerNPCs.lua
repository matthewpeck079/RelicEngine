-- LAYER NPCS (server): every KitAnimator rig (pirates, mercenaries, garrison) gets the same four-layer build as Drake.
-- L2 cloth, L3 webbing/gear, L4 face and hands. Parts are welded to the rig's own MeshParts, so the layered detail
-- deforms with the Motor6D skeleton instead of floating. Idempotent per model via the BlenderLayers attribute.
local Players = game:GetService("Players")

local LAYER_NAMES = { "L1_Skin", "L2_Clothing", "L3_Gear", "L4_Detail" }

local function paletteFor(model: Model)
	local folder = model.Parent and model.Parent.Name or ""
	local name = string.lower(model.Name)
	if string.find(name, "merc") or folder == "Mercenaries" then
		return { cloth = Color3.fromRGB(44, 46, 42), cloth2 = Color3.fromRGB(62, 66, 58), gear = Color3.fromRGB(32, 34, 32), strap = Color3.fromRGB(26, 28, 26), metal = Color3.fromRGB(96, 98, 94), skin = Color3.fromRGB(150, 112, 84) }
	elseif folder == "Garrison" then
		return { cloth = Color3.fromRGB(104, 90, 62), cloth2 = Color3.fromRGB(86, 74, 52), gear = Color3.fromRGB(70, 58, 40), strap = Color3.fromRGB(58, 48, 34), metal = Color3.fromRGB(128, 118, 92), skin = Color3.fromRGB(172, 132, 98) }
	end
	return { cloth = Color3.fromRGB(78, 58, 40), cloth2 = Color3.fromRGB(98, 76, 52), gear = Color3.fromRGB(54, 40, 28), strap = Color3.fromRGB(42, 32, 22), metal = Color3.fromRGB(118, 110, 90), skin = Color3.fromRGB(166, 124, 90) }
end

local function build(model: Model)
	if model:GetAttribute("BlenderLayers") == true then return end
	local hum = model:FindFirstChildOfClass("Humanoid")
	local head = model:FindFirstChild("Head") :: BasePart?
	local upper = model:FindFirstChild("UpperTorso") :: BasePart?
	local lower = model:FindFirstChild("LowerTorso") :: BasePart?
	local rua = model:FindFirstChild("RightUpperArm") :: BasePart?
	local lua = model:FindFirstChild("LeftUpperArm") :: BasePart?
	local rla = model:FindFirstChild("RightLowerArm") :: BasePart?
	local lla = model:FindFirstChild("LeftLowerArm") :: BasePart?
	local rh = model:FindFirstChild("RightHand") :: BasePart?
	local lh = model:FindFirstChild("LeftHand") :: BasePart?
	local rul = model:FindFirstChild("RightUpperLeg") :: BasePart?
	local lul = model:FindFirstChild("LeftUpperLeg") :: BasePart?
	local rll = model:FindFirstChild("RightLowerLeg") :: BasePart?
	local lll = model:FindFirstChild("LeftLowerLeg") :: BasePart?
	if not (hum and head and upper and lower and rua and lua and rla and lla and rh and lh and rul and lul and rll and lll) then return end
	hum.BreakJointsOnDeath = false

	local pal = paletteFor(model)
	local layers = {}
	for _, name in ipairs(LAYER_NAMES) do
		local old = model:FindFirstChild(name)
		if old then old:Destroy() end
		local f = Instance.new("Folder")
		f.Name = name
		f.Parent = model
		layers[name] = f
	end
	local count = 0
	local function put(layer, parent, name, size, offset, color, material, shape)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = parent.CFrame * offset
		p.Color = color
		p.Material = material or Enum.Material.SmoothPlastic
		p.Shape = shape or Enum.PartType.Block
		p.Anchored = false
		p.CanCollide = false
		p.CanQuery = false
		p.CanTouch = false
		p.Massless = true
		p.TopSurface = Enum.SurfaceType.Smooth
		p.BottomSurface = Enum.SurfaceType.Smooth
		p:SetAttribute("BlenderLayer", layer)
		p.Parent = layers[layer]
		local w = Instance.new("WeldConstraint")
		w.Part0 = parent
		w.Part1 = p
		w.Parent = p
		count += 1
		return p
	end

	-- L2 cloth: vest panels, sash, arm bands and boot wraps
	put("L2_Clothing", upper, "Vest_Chest", Vector3.new(2.1, 1.52, 1.1), CFrame.new(0, 0.12, 0), pal.cloth, Enum.Material.Fabric)
	put("L2_Clothing", upper, "Vest_Back", Vector3.new(2.02, 1.62, 0.22), CFrame.new(0, 0.1, 0.56), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", upper, "Vest_Trim", Vector3.new(2.12, 0.12, 1.12), CFrame.new(0, 0.86, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", lower, "Sash", Vector3.new(2.06, 0.42, 1.06), CFrame.new(0, 0.18, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", lower, "Sash_Knot", Vector3.new(0.36, 0.3, 0.3), CFrame.new(0.9, 0.2, -0.2) * CFrame.Angles(0, 0, math.rad(20)), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", rua, "Armband_R", Vector3.new(0.92, 0.24, 0.92), CFrame.new(0, 0.25, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", lua, "Armband_L", Vector3.new(0.92, 0.24, 0.92), CFrame.new(0, 0.25, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", rla, "Cuff_R", Vector3.new(0.78, 0.18, 0.78), CFrame.new(0, -0.8, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", lla, "Cuff_L", Vector3.new(0.78, 0.18, 0.78), CFrame.new(0, -0.8, 0), pal.cloth2, Enum.Material.Fabric)
	put("L2_Clothing", rll, "Boot_Wrap_R", Vector3.new(0.8, 0.3, 0.8), CFrame.new(0, -0.72, 0), pal.gear, Enum.Material.Leather)
	put("L2_Clothing", lll, "Boot_Wrap_L", Vector3.new(0.8, 0.3, 0.8), CFrame.new(0, -0.72, 0), pal.gear, Enum.Material.Leather)

	-- L1 skin: the neck and jaw forms under the cloth
	put("L1_Skin", upper, "Neck_Fill", Vector3.new(0.7, 0.28, 0.7), CFrame.new(0, 0.98, 0.02), pal.skin, Enum.Material.SmoothPlastic)
	put("L1_Skin", head, "Jaw", Vector3.new(0.9, 0.26, 0.82), CFrame.new(0, -0.42, -0.02), pal.skin, Enum.Material.SmoothPlastic)

	-- L3 gear: bandolier, belt, pouches, knife, shoulder plate
	put("L3_Gear", upper, "Bandolier", Vector3.new(0.22, 2.5, 0.16), CFrame.new(-0.28, 0.05, -0.55) * CFrame.Angles(0, 0, math.rad(-30)), pal.strap, Enum.Material.Leather)
	put("L3_Gear", upper, "Bandolier_Buckle", Vector3.new(0.28, 0.18, 0.1), CFrame.new(-0.08, 0.28, -0.6), pal.metal, Enum.Material.Metal)
	put("L3_Gear", lower, "Belt", Vector3.new(2.12, 0.26, 1.12), CFrame.new(0, 0.34, 0), pal.gear, Enum.Material.Leather)
	put("L3_Gear", lower, "Buckle", Vector3.new(0.34, 0.26, 0.1), CFrame.new(0, 0.34, -0.58), pal.metal, Enum.Material.Metal)
	put("L3_Gear", lower, "Ammo_Pouch_R", Vector3.new(0.44, 0.52, 0.3), CFrame.new(0.72, 0.16, -0.46), pal.gear, Enum.Material.Leather)
	put("L3_Gear", lower, "Ammo_Pouch_L", Vector3.new(0.44, 0.52, 0.3), CFrame.new(-0.72, 0.16, -0.46), pal.gear, Enum.Material.Leather)
	put("L3_Gear", lower, "Canteen", Vector3.new(0.42, 0.58, 0.28), CFrame.new(0.8, 0.1, 0.5), Color3.fromRGB(70, 68, 58), Enum.Material.Metal)
	put("L3_Gear", lul, "Knife_Sheath", Vector3.new(0.26, 0.9, 0.3), CFrame.new(-0.52, -0.08, 0.12), pal.gear, Enum.Material.Leather)
	put("L3_Gear", lul, "Knife_Handle", Vector3.new(0.16, 0.28, 0.16), CFrame.new(-0.52, 0.36, 0.12), Color3.fromRGB(38, 34, 30), Enum.Material.SmoothPlastic)
	put("L3_Gear", rua, "Shoulder_Plate", Vector3.new(0.96, 0.38, 0.96), CFrame.new(0, 0.58, 0), pal.gear, Enum.Material.Leather)
	put("L3_Gear", upper, "Pendant", Vector3.new(0.18, 0.24, 0.06), CFrame.new(0.24, 0.38, -0.6), pal.metal, Enum.Material.Metal, Enum.PartType.Cylinder)
	put("L3_Gear", lower, "Grenade", Vector3.new(0.22, 0.3, 0.22), CFrame.new(-0.5, 0.36, 0.55), Color3.fromRGB(58, 70, 44), Enum.Material.Metal, Enum.PartType.Cylinder)

	-- L4 detail: beard, brows, scar, earring, hair, knuckles
	put("L4_Detail", head, "Beard", Vector3.new(1.02, 0.34, 0.62), CFrame.new(0, -0.3, -0.34), Color3.fromRGB(38, 28, 20), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Moustache", Vector3.new(0.5, 0.1, 0.1), CFrame.new(0, -0.16, -0.62), Color3.fromRGB(38, 28, 20), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Brow_R", Vector3.new(0.24, 0.06, 0.08), CFrame.new(0.25, 0.2, -0.62), Color3.fromRGB(40, 30, 22), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Brow_L", Vector3.new(0.24, 0.06, 0.08), CFrame.new(-0.25, 0.2, -0.62), Color3.fromRGB(40, 30, 22), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Scar", Vector3.new(0.04, 0.3, 0.05), CFrame.new(0.55, 0.02, -0.5) * CFrame.Angles(0, 0, math.rad(20)), pal.skin, Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Hair_Tuft", Vector3.new(0.5, 0.2, 0.34), CFrame.new(0.2, 0.58, 0.4) * CFrame.Angles(math.rad(-16), 0, math.rad(12)), Color3.fromRGB(38, 28, 20), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Earring_R", Vector3.new(0.1, 0.1, 0.04), CFrame.new(0.62, -0.14, 0.02), Color3.fromRGB(190, 168, 96), Enum.Material.Metal, Enum.PartType.Cylinder)
	put("L4_Detail", head, "Ear_R", Vector3.new(0.1, 0.24, 0.18), CFrame.new(0.62, 0, 0.02), pal.skin, Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Ear_L", Vector3.new(0.1, 0.24, 0.18), CFrame.new(-0.62, 0, 0.02), pal.skin, Enum.Material.SmoothPlastic)
	put("L4_Detail", rh, "Knuckle_R", Vector3.new(0.76, 0.14, 0.5), CFrame.new(0, -0.26, -0.2), pal.skin, Enum.Material.SmoothPlastic)
	put("L4_Detail", lh, "Knuckle_L", Vector3.new(0.76, 0.14, 0.5), CFrame.new(0, -0.26, -0.2), pal.skin, Enum.Material.SmoothPlastic)

	model:SetAttribute("BlenderLayers", true)
	model:SetAttribute("LayerModel", "NPC_Layered")
	model:SetAttribute("LayerParts", count)
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("Model") and d:GetAttribute("BlenderLayers") ~= true and not Players:GetPlayerFromCharacter(d) then
			local h = d:FindFirstChildOfClass("Humanoid")
			if h and h.Health > 0 and d.Name ~= "AnimationShowcase" then build(d) end
		end
	end
end
scan()
task.spawn(function()
	while true do
		task.wait(2)
		scan()
	end
end)

