-- LAYER SHIP (server): the Chapter 1 hull and cabin get L1-L4 layer passes.
-- Cabin: window frames/sills, door hinges/handle, roof trim, funnel bands, mast spreaders, radar support/dish.
-- Hull: porthole rings/glass along both sides, rivets and a painted waterline stripe. Everything is welded to the
-- part it decorates and is non-collidable, so the ship geometry and cover behaviour are unchanged.
local LAYER_NAMES = { "L1_Base", "L2_Surface", "L3_Gear", "L4_Detail" }
local TRIM = Color3.fromRGB(92, 96, 94)
local DARK = Color3.fromRGB(28, 30, 32)
local RUST = Color3.fromRGB(108, 62, 42)
local BRASS = Color3.fromRGB(150, 124, 72)
local GLASS = Color3.fromRGB(44, 78, 96)
local WOOD = Color3.fromRGB(96, 72, 46)

local function build(folder: Folder)
	if folder:GetAttribute("BlenderLayers") == true then return end
	local layers = {}
	for _, name in ipairs(LAYER_NAMES) do
		local old = folder:FindFirstChild(name)
		if old then old:Destroy() end
		local f = Instance.new("Folder")
		f.Name = name
		f.Parent = folder
		layers[name] = f
	end
	local count = 0
	local function add(layer: string, parent: BasePart, name: string, size: Vector3, offset: CFrame, color: Color3, material: Enum.Material, transparency: number?)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = parent.CFrame * offset
		p.Color = color
		p.Material = material
		p.Transparency = transparency or 0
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
	end

	if folder.Name == "Cabin" then
		for _, w in ipairs(folder:GetChildren()) do
			if w:IsA("BasePart") and (w.Name == "Window" or w.Name == "UpperWindow") then
				local s = w.Size
				add("L2_Surface", w, "Frame_Top", Vector3.new(s.X + 0.24, 0.12, 0.06), CFrame.new(0, s.Y * 0.5 + 0.06, 0), TRIM, Enum.Material.Metal)
				add("L2_Surface", w, "Frame_Bottom", Vector3.new(s.X + 0.24, 0.12, 0.06), CFrame.new(0, -s.Y * 0.5 - 0.06, 0), TRIM, Enum.Material.Metal)
				add("L2_Surface", w, "Frame_L", Vector3.new(0.12, s.Y + 0.24, 0.06), CFrame.new(-s.X * 0.5 - 0.06, 0, 0), TRIM, Enum.Material.Metal)
				add("L2_Surface", w, "Frame_R", Vector3.new(0.12, s.Y + 0.24, 0.06), CFrame.new(s.X * 0.5 + 0.06, 0, 0), TRIM, Enum.Material.Metal)
				if w.Name == "Window" then
					add("L4_Detail", w, "Sill", Vector3.new(s.X + 0.4, 0.1, 0.22), CFrame.new(0, -s.Y * 0.5 - 0.16, 0.06), WOOD, Enum.Material.Wood)
				end
			end
		end
		local door = folder:FindFirstChild("Door")
		if door and door:IsA("BasePart") then
			add("L3_Gear", door, "Hinge_T", Vector3.new(0.1, 0.3, 0.22), CFrame.new(0, 1.7, -1.35), BRASS, Enum.Material.Metal)
			add("L3_Gear", door, "Hinge_B", Vector3.new(0.1, 0.3, 0.22), CFrame.new(0, -1.7, -1.35), BRASS, Enum.Material.Metal)
			add("L4_Detail", door, "Handle", Vector3.new(0.1, 0.1, 0.34), CFrame.new(0, 0.1, 1.1), BRASS, Enum.Material.Metal)
		end
		local roof = folder:FindFirstChild("Roof")
		if roof and roof:IsA("BasePart") then
			local s = roof.Size
			add("L2_Surface", roof, "Roof_Trim_F", Vector3.new(s.X + 0.4, 0.16, 0.16), CFrame.new(0, 0.28, -s.Z * 0.5), TRIM, Enum.Material.Metal)
			add("L2_Surface", roof, "Roof_Trim_B", Vector3.new(s.X + 0.4, 0.16, 0.16), CFrame.new(0, 0.28, s.Z * 0.5), TRIM, Enum.Material.Metal)
			add("L2_Surface", roof, "Roof_Trim_L", Vector3.new(0.16, 0.16, s.Z), CFrame.new(-s.X * 0.5, 0.28, 0), TRIM, Enum.Material.Metal)
			add("L2_Surface", roof, "Roof_Trim_R", Vector3.new(0.16, 0.16, s.Z), CFrame.new(s.X * 0.5, 0.28, 0), TRIM, Enum.Material.Metal)
		end
		local funnel = folder:FindFirstChild("Funnel")
		if funnel and funnel:IsA("BasePart") then
			local s = funnel.Size
			add("L3_Gear", funnel, "Band_Low", Vector3.new(s.X + 0.2, 0.3, s.Z + 0.2), CFrame.new(0, -1.5, 0), RUST, Enum.Material.CorrodedMetal)
			add("L3_Gear", funnel, "Band_High", Vector3.new(s.X + 0.2, 0.3, s.Z + 0.2), CFrame.new(0, 1.5, 0), RUST, Enum.Material.CorrodedMetal)
		end
		local mast = folder:FindFirstChild("Mast")
		if mast and mast:IsA("BasePart") then
			add("L3_Gear", mast, "Spreader_Low", Vector3.new(3.2, 0.14, 0.14), CFrame.new(0, -5, 0), DARK, Enum.Material.Metal)
			add("L3_Gear", mast, "Spreader_High", Vector3.new(2.4, 0.14, 0.14), CFrame.new(0, 5, 0), DARK, Enum.Material.Metal)
		end
		local radar = folder:FindFirstChild("Radar")
		if radar and radar:IsA("BasePart") then
			add("L4_Detail", radar, "Radar_Post", Vector3.new(0.3, 1.8, 0.3), CFrame.new(0, -1.05, 0), DARK, Enum.Material.Metal)
			add("L4_Detail", radar, "Radar_Dish", Vector3.new(7.0, 1.8, 0.14), CFrame.new(0, 1.1, 0), TRIM, Enum.Material.Metal)
		end
	elseif folder.Name == "Hull" then
		local hull = folder:FindFirstChild("Hull")
		if hull and hull:IsA("BasePart") then
			for _, x in ipairs({ -45, -30, -15, 0, 15, 30 }) do
				for _, z in ipairs({ -1, 1 }) do
					add("L3_Gear", hull, "Porthole_Ring_" .. x .. "_" .. z, Vector3.new(1.8, 1.8, 0.08), CFrame.new(x, 1.2, z * 15.06), DARK, Enum.Material.Metal)
					add("L4_Detail", hull, "Porthole_Glass_" .. x .. "_" .. z, Vector3.new(1.2, 1.2, 0.12), CFrame.new(x, 1.2, z * 15.12), GLASS, Enum.Material.Glass, 0.35)
				end
			end
			for _, z in ipairs({ -1, 1 }) do
				for i = 1, 11 do
					local x = -50 + (i - 1) * 10
					add("L4_Detail", hull, "Rivet_" .. z .. "_" .. i, Vector3.new(0.1, 0.1, 0.06), CFrame.new(x, 5.6, z * 15.04), TRIM, Enum.Material.Metal)
				end
				add("L4_Detail", hull, "Waterline_Stripe_" .. z, Vector3.new(116, 0.12, 0.06), CFrame.new(0, 3.1, z * 15.56), RUST, Enum.Material.CorrodedMetal)
			end
		end
	end

	folder:SetAttribute("BlenderLayers", true)
	folder:SetAttribute("LayerModel", folder.Name .. "_Layered")
	folder:SetAttribute("LayerParts", count)
end

local function scan()
	local amb = workspace:FindFirstChild("Ambushed")
	if not amb then return end
	for _, name in ipairs({ "Hull", "Cabin" }) do
		local f = amb:FindFirstChild(name)
		if f and f:IsA("Folder") then build(f) end
	end
end
scan()
task.spawn(function()
	while true do
		task.wait(5)
		scan()
	end
end)

