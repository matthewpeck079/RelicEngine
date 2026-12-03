-- LAYER BOATS (server): the three Chapter 1 pirate boats get a layered hull/engine build.
-- L1_Base keel/transom/gunwales/bow post, L2_Surface hull and deck planks/console/seat, L3_Gear motor cowl,
-- prop shaft/blade, fuel tank, cleats, nav-light housing and tiller, L4_Detail rivets, rope coil, registration
-- plates and bow eye. Every part is welded to the boat part it belongs to and is non-collidable.
local LAYER_NAMES = { "L1_Base", "L2_Surface", "L3_Gear", "L4_Detail" }
local WOOD = Color3.fromRGB(56, 50, 44)
local WOOD_DARK = Color3.fromRGB(42, 37, 32)
local WOOD_LIGHT = Color3.fromRGB(74, 64, 54)
local METAL = Color3.fromRGB(70, 72, 76)
local DARK = Color3.fromRGB(24, 24, 26)
local RED = Color3.fromRGB(150, 52, 42)
local ROPE = Color3.fromRGB(84, 70, 50)
local CREAM = Color3.fromRGB(196, 184, 154)

local function buildBoat(model: Model)
	local hull = model:FindFirstChild("Hull") :: BasePart?
	local motor = model:FindFirstChild("Motor") :: BasePart?
	local console = model:FindFirstChild("Console") :: BasePart?
	local nav = model:FindFirstChild("NavLight") :: BasePart?
	if not (hull and motor and console and nav) then return end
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
	local pivot = model:GetPivot()
	local function add(layer: string, parent: BasePart, name: string, size: Vector3, cf: CFrame, color: Color3, material: Enum.Material)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = cf
		p.Color = color
		p.Material = material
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
	local function at(x: number, y: number, z: number): CFrame
		return pivot * CFrame.new(x, y, z)
	end

	-- L1 base
	add("L1_Base", hull, "Keel", Vector3.new(14, 0.2, 0.4), at(-0.4, -2.75, 0), WOOD_DARK, Enum.Material.WoodPlanks)
	add("L1_Base", hull, "Transom", Vector3.new(0.3, 2.4, 4.6), at(7.2, -1.2, 0), WOOD, Enum.Material.WoodPlanks)
	add("L1_Base", hull, "Gunwale_L", Vector3.new(15, 0.16, 0.18), at(-0.4, -0.35, -2.55), WOOD_LIGHT, Enum.Material.WoodPlanks)
	add("L1_Base", hull, "Gunwale_R", Vector3.new(15, 0.16, 0.18), at(-0.4, -0.35, 2.55), WOOD_LIGHT, Enum.Material.WoodPlanks)
	add("L1_Base", hull, "Bow_Post", Vector3.new(0.25, 2.2, 0.25), at(-8, -0.4, 0), WOOD, Enum.Material.WoodPlanks)

	-- L2 surface
	for _, z in ipairs({ -1, 1 }) do
		for i = 1, 3 do
			add("L2_Surface", hull, "Hull_Plank_" .. (z < 0 and "L" or "R") .. i, Vector3.new(13, 0.16, 0.06), at(-0.4, -2.0 + (i - 1) * 0.5, z * 2.52), WOOD_LIGHT, Enum.Material.WoodPlanks)
		end
	end
	for i = 1, 3 do
		add("L2_Surface", hull, "Deck_Plank" .. i, Vector3.new(3.0, 0.06, 4.2), at(-4 + (i - 1) * 3, -0.38, 0), WOOD_DARK, Enum.Material.WoodPlanks)
	end
	add("L2_Surface", console, "Console_Panel", Vector3.new(2.2, 0.08, 1.8), console.CFrame * CFrame.new(0, 0.85, 0), DARK, Enum.Material.Metal)
	add("L2_Surface", hull, "Seat", Vector3.new(1.6, 0.2, 1.6), at(-4.5, -0.6, 0), DARK, Enum.Material.Leather)

	-- L3 gear
	add("L3_Gear", motor, "Motor_Cowl", Vector3.new(1.8, 0.8, 1.8), motor.CFrame * CFrame.new(0, 0.9, 0), METAL, Enum.Material.Metal)
	add("L3_Gear", hull, "Prop_Shaft", Vector3.new(0.18, 1.6, 0.18), at(8.1, -1.6, 0), METAL, Enum.Material.Metal)
	add("L3_Gear", hull, "Prop_Blade", Vector3.new(0.08, 0.5, 0.8), at(8.4, -2.1, 0), METAL, Enum.Material.Metal)
	add("L3_Gear", hull, "Fuel_Tank", Vector3.new(0.8, 1.0, 0.8), at(4.0, -0.7, 1.2), RED, Enum.Material.SmoothPlastic)
	for _, x in ipairs({ -6, 1 }) do
		for _, z in ipairs({ -2.2, 2.2 }) do
			add("L3_Gear", hull, "Cleat_" .. x .. "_" .. z, Vector3.new(0.3, 0.15, 0.15), at(x, -0.2, z), METAL, Enum.Material.Metal)
		end
	end
	add("L3_Gear", nav, "Nav_Housing", Vector3.new(0.4, 0.2, 0.4), nav.CFrame * CFrame.new(0, -0.15, 0), METAL, Enum.Material.Metal)
	add("L3_Gear", hull, "Tiller", Vector3.new(0.1, 0.1, 1.4), at(5.6, -0.1, 0), METAL, Enum.Material.Metal)

	-- L4 detail
	for _, z in ipairs({ -1, 1 }) do
		for i = 1, 6 do
			add("L4_Detail", hull, "Rivet_" .. (z < 0 and "L" or "R") .. i, Vector3.new(0.06, 0.06, 0.03), at(-6 + (i - 1) * 2, -0.32, z * 2.56), METAL, Enum.Material.Metal)
		end
		add("L4_Detail", hull, "Registration_" .. (z < 0 and "L" or "R"), Vector3.new(1.2, 0.4, 0.03), at(-4, -1.2, z * 2.53), CREAM, Enum.Material.SmoothPlastic)
	end
	add("L4_Detail", hull, "Rope_Coil", Vector3.new(0.08, 0.6, 0.6), at(2, -0.3, 1.6), ROPE, Enum.Material.Fabric)
	add("L4_Detail", hull, "Bow_Eye", Vector3.new(0.2, 0.2, 0.2), at(-8.2, -0.3, 0), METAL, Enum.Material.Metal)
	for i = 1, 2 do
		add("L4_Detail", motor, "Motor_Bolt" .. i, Vector3.new(0.12, 0.12, 0.12), motor.CFrame * CFrame.new((i == 1 and -0.6 or 0.6), 0.4, 0.9), METAL, Enum.Material.Metal)
	end

	model:SetAttribute("BlenderLayers", true)
	model:SetAttribute("LayerModel", "PirateBoat_Layered")
	model:SetAttribute("LayerParts", count)
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("Model") and string.match(d.Name, "PirateBoat") and d:GetAttribute("BlenderLayers") ~= true then
			buildBoat(d)
		end
	end
end
scan()
task.spawn(function()
	while true do
		task.wait(5)
		scan()
	end
end)

