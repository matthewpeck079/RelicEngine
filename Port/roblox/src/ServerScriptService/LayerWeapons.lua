-- LAYER WEAPONS (server): the carried AK-47 gets the same four-layer treatment as the characters. (The CZ75 is a
-- detailed mesh model now and gets none: parts sized for the old one stuck out of it.)
-- Base rails and bands, body panels/stock/handguard, gear (magazine, charging handle, controls), and L4 detail
-- (sights, serrations, ribs, muzzle ports). Every part is welded to the weapon's Frame, so it rides the GunWeld.
local Players = game:GetService("Players")

local LAYER_NAMES = { "L1_Base", "L2_Body", "L3_Gear", "L4_Detail" }
local GUNMETAL = Color3.fromRGB(52, 54, 58)
local STEEL = Color3.fromRGB(112, 114, 118)
local DARK = Color3.fromRGB(22, 22, 24)
local POLYMER = Color3.fromRGB(38, 36, 34)
local WOOD = Color3.fromRGB(92, 64, 38)

local function build(model: Model)
	local frame = model:FindFirstChild("Frame") :: BasePart?
	if not frame or not frame:FindFirstChild("GunWeld") then return end
	if model:GetAttribute("BlenderLayers") == true then return end
	if model.Name ~= "AK47" then return end -- only the AK gets layers (before any folders are made)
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
	local function put(layer: string, name: string, size: Vector3, offset: CFrame, color: Color3, material: Enum.Material?)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = frame.CFrame * offset
		p.Color = color
		p.Material = material or Enum.Material.Metal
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
		w.Part0 = frame
		w.Part1 = p
		w.Parent = p
		count += 1
	end

	if model.Name == "AK47" then
		-- L1 base
		put("L1_Base", "Receiver_Rail_R", Vector3.new(0.02, 0.04, 0.9), CFrame.new(0.17, 0.08, -0.4), STEEL)
		put("L1_Base", "Receiver_Rail_L", Vector3.new(0.02, 0.04, 0.9), CFrame.new(-0.17, 0.08, -0.4), STEEL)
		put("L1_Base", "Barrel_Band", Vector3.new(0.14, 0.14, 0.04), CFrame.new(0, 0.18, -1.35), DARK)
		-- L2 body
		put("L2_Body", "Grip_Panel_R", Vector3.new(0.02, 0.34, 0.2), CFrame.new(0.12, -0.32, 0.52), POLYMER, Enum.Material.SmoothPlastic)
		put("L2_Body", "Grip_Panel_L", Vector3.new(0.02, 0.34, 0.2), CFrame.new(-0.12, -0.32, 0.52), POLYMER, Enum.Material.SmoothPlastic)
		put("L2_Body", "Stock_Buttplate", Vector3.new(0.24, 0.36, 0.04), CFrame.new(0, -0.03, 1.58), DARK)
		for i = 1, 3 do
			put("L2_Body", "Handguard_Rib" .. i, Vector3.new(0.32, 0.04, 0.04), CFrame.new(0, -0.1, -0.68 - (i - 1) * 0.17), WOOD, Enum.Material.Wood)
		end
		-- L3 gear
		for i = 1, 3 do
			put("L3_Gear", "Mag_Rib" .. i, Vector3.new(0.26, 0.03, 0.36), CFrame.new(0, -0.3 - (i - 1) * 0.15, 0.12), STEEL)
		end
		put("L3_Gear", "Charging_Knob", Vector3.new(0.1, 0.1, 0.14), CFrame.new(0.27, 0.28, 0.25), GUNMETAL)
		put("L3_Gear", "Selector_Lever", Vector3.new(0.02, 0.04, 0.18), CFrame.new(0.18, 0.18, 0.25), STEEL)
		put("L3_Gear", "Dust_Cover_Latch", Vector3.new(0.06, 0.03, 0.08), CFrame.new(0, 0.36, 0.6), STEEL)
		-- L4 detail
		for i = 1, 3 do
			put("L4_Detail", "Cover_Rib" .. i, Vector3.new(0.28, 0.02, 0.04), CFrame.new(0, 0.36, -0.1 + (i - 1) * 0.15), STEEL)
		end
		put("L4_Detail", "Rear_Sight_Post_R", Vector3.new(0.02, 0.04, 0.03), CFrame.new(0.04, 0.46, 0.45), DARK)
		put("L4_Detail", "Rear_Sight_Post_L", Vector3.new(0.02, 0.04, 0.03), CFrame.new(-0.04, 0.46, 0.45), DARK)
		put("L4_Detail", "Front_Sight_Post", Vector3.new(0.02, 0.12, 0.02), CFrame.new(0, 0.46, -1.55), DARK)
		put("L4_Detail", "Muzzle_Port1", Vector3.new(0.1, 0.02, 0.06), CFrame.new(0, 0.22, -1.7), DARK)
		put("L4_Detail", "Muzzle_Port2", Vector3.new(0.1, 0.02, 0.06), CFrame.new(0, 0.14, -1.7), DARK)
		put("L4_Detail", "Gas_Ring1", Vector3.new(0.12, 0.12, 0.03), CFrame.new(0, 0.31, -0.6), STEEL)
		put("L4_Detail", "Gas_Ring2", Vector3.new(0.12, 0.12, 0.03), CFrame.new(0, 0.31, -1.0), STEEL)
	else
		return
	end

	model:SetAttribute("BlenderLayers", true)
	model:SetAttribute("LayerModel", "Weapon_Layered")
	model:SetAttribute("LayerParts", count)
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("Model") and d:GetAttribute("BlenderLayers") ~= true then
			local frame = d:FindFirstChild("Frame")
			if frame and frame:FindFirstChild("GunWeld") then build(d) end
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

