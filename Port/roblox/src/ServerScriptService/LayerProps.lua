-- LAYER PROPS (server): the Chapter 1 hero props get the same L1-L4 treatment as the characters and guns.
-- Coffin: stone base/side panels/plinth, gold bands/bosses/lock plates, rune plates, hinges and rivets.
-- HogWild: keel/spinner/float struts, fuselage panels/windows/wing stripes, exhausts/hub/antenna, rivets/pitot.
-- Detail parts are welded to the structural part they sit on, so the cutscene lid tween still carries its layers.
local LAYER_NAMES = { "L1_Base", "L2_Surface", "L3_Gear", "L4_Detail" }
local STONE = Color3.fromRGB(122, 118, 106)
local STONE_DARK = Color3.fromRGB(96, 92, 82)
local GOLD = Color3.fromRGB(158, 128, 66)
local IRON = Color3.fromRGB(60, 58, 54)
local ROPE = Color3.fromRGB(70, 58, 40)
local PLANE = Color3.fromRGB(214, 204, 180)
local RED = Color3.fromRGB(160, 58, 44)
local GLASS = Color3.fromRGB(30, 42, 54)
local METAL = Color3.fromRGB(90, 92, 96)

local function makeLayers(model: Model)
	local layers = {}
	for _, name in ipairs(LAYER_NAMES) do
		local old = model:FindFirstChild(name)
		if old then old:Destroy() end
		local f = Instance.new("Folder")
		f.Name = name
		f.Parent = model
		layers[name] = f
	end
	return layers
end

local function makeAdder(model: Model, layers)
	local count = 0
	local function add(layer: string, parent: BasePart, name: string, size: Vector3, pos: Vector3, color: Color3, material: Enum.Material, transparency: number?)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = model:GetPivot() * CFrame.new(pos)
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
	return add, function() return count end
end

local function buildCoffin(model: Model)
	local base = model:FindFirstChild("Base") :: BasePart?
	local lid = model:FindFirstChild("Lid") :: BasePart?
	if not (base and lid) then return end
	local layers = makeLayers(model)
	local add, count = makeAdder(model, layers)

	-- L1 stone structure
	add("L1_Base", base, "Plinth", Vector3.new(5.8, 0.25, 2.4), Vector3.new(0, -1.4, 0), STONE_DARK, Enum.Material.Limestone)
	add("L1_Base", base, "Corner_Post_RF", Vector3.new(0.35, 1.8, 0.35), Vector3.new(2.65, 0.7, -0.95), STONE_DARK, Enum.Material.Limestone)
	add("L1_Base", base, "Corner_Post_RB", Vector3.new(0.35, 1.8, 0.35), Vector3.new(2.65, 0.7, 0.95), STONE_DARK, Enum.Material.Limestone)
	add("L1_Base", base, "Corner_Post_LF", Vector3.new(0.35, 1.8, 0.35), Vector3.new(-2.65, 0.7, -0.95), STONE_DARK, Enum.Material.Limestone)
	add("L1_Base", base, "Corner_Post_LB", Vector3.new(0.35, 1.8, 0.35), Vector3.new(-2.65, 0.7, 0.95), STONE_DARK, Enum.Material.Limestone)

	-- L2 carved surface
	add("L2_Surface", base, "Side_Panel_R", Vector3.new(0.06, 1.8, 1.7), Vector3.new(2.82, -0.2, 0), STONE, Enum.Material.Limestone)
	add("L2_Surface", base, "Side_Panel_L", Vector3.new(0.06, 1.8, 1.7), Vector3.new(-2.82, -0.2, 0), STONE, Enum.Material.Limestone)
	add("L2_Surface", lid, "Lid_Rim", Vector3.new(5.9, 0.05, 2.4), Vector3.new(0, 1.35, 0), STONE_DARK, Enum.Material.Limestone)
	add("L2_Surface", lid, "Lid_Inset", Vector3.new(5.4, 0.03, 2.0), Vector3.new(0, 1.37, 0), STONE, Enum.Material.Limestone)

	-- L3 gold and iron fittings
	add("L3_Gear", lid, "Boss_RF", Vector3.new(0.32, 0.32, 0.32), Vector3.new(2.7, 1.16, -1.1), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Boss_RB", Vector3.new(0.32, 0.32, 0.32), Vector3.new(2.7, 1.16, 1.1), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Boss_LF", Vector3.new(0.32, 0.32, 0.32), Vector3.new(-2.7, 1.16, -1.1), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Boss_LB", Vector3.new(0.32, 0.32, 0.32), Vector3.new(-2.7, 1.16, 1.1), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Lock_Plate_F", Vector3.new(0.9, 0.55, 0.08), Vector3.new(0, 0.98, -1.22), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Lock_Plate_B", Vector3.new(0.9, 0.55, 0.08), Vector3.new(0, 0.98, 1.22), GOLD, Enum.Material.Metal)
	add("L3_Gear", lid, "Hinge_R", Vector3.new(0.5, 0.14, 0.12), Vector3.new(2.15, 1.15, 1.22), IRON, Enum.Material.Metal)
	add("L3_Gear", lid, "Hinge_L", Vector3.new(0.5, 0.14, 0.12), Vector3.new(-2.15, 1.15, 1.22), IRON, Enum.Material.Metal)
	add("L3_Gear", base, "Rope_Handle_R", Vector3.new(0.12, 0.5, 0.5), Vector3.new(2.88, 0.1, 0), ROPE, Enum.Material.Fabric)
	add("L3_Gear", base, "Rope_Handle_L", Vector3.new(0.12, 0.5, 0.5), Vector3.new(-2.88, 0.1, 0), ROPE, Enum.Material.Fabric)

	-- L4 rune/carving detail
	add("L4_Detail", lid, "Rune_Center", Vector3.new(2.2, 0.04, 1.1), Vector3.new(0, 1.38, 0), GOLD, Enum.Material.Metal)
	add("L4_Detail", lid, "Rune_Left", Vector3.new(1.4, 0.04, 0.8), Vector3.new(-1.9, 1.38, 0), GOLD, Enum.Material.Metal)
	add("L4_Detail", lid, "Rune_Right", Vector3.new(1.4, 0.04, 0.8), Vector3.new(1.9, 1.38, 0), GOLD, Enum.Material.Metal)
	for i = 1, 6 do
		local x = -2.4 + (i - 1) * 0.96
		add("L4_Detail", lid, "Rivet_F" .. i, Vector3.new(0.07, 0.07, 0.04), Vector3.new(x, 1.38, -1.12), GOLD, Enum.Material.Metal)
		add("L4_Detail", lid, "Rivet_B" .. i, Vector3.new(0.07, 0.07, 0.04), Vector3.new(x, 1.38, 1.12), GOLD, Enum.Material.Metal)
	end
	for i = 1, 3 do
		add("L4_Detail", base, "Crack_" .. i, Vector3.new(0.04, 0.5 + i * 0.2, 0.04), Vector3.new(2.84, -0.4 + i * 0.2, -0.6 + i * 0.5), IRON, Enum.Material.Slate)
	end
	model:SetAttribute("BlenderLayers", true)
	model:SetAttribute("LayerModel", "Coffin_Layered")
	model:SetAttribute("LayerParts", count())
end

local function buildHogWild(model: Model)
	local fuselage = model:FindFirstChild("Fuselage") :: BasePart?
	local wingL = model:FindFirstChild("WingL") :: BasePart?
	local wingR = model:FindFirstChild("WingR") :: BasePart?
	local tail = model:FindFirstChild("Tail") :: BasePart?
	local prop = model:FindFirstChild("Prop") :: BasePart?
	if not (fuselage and wingL and wingR and tail and prop) then return end
	local layers = makeLayers(model)
	local add, count = makeAdder(model, layers)

	-- L1 airframe
	add("L1_Base", fuselage, "Keel", Vector3.new(12, 0.25, 0.5), Vector3.new(-0.07, -2.05, 0), METAL, Enum.Material.Metal)
	add("L1_Base", fuselage, "Spinner", Vector3.new(0.5, 0.5, 0.5), Vector3.new(13.15, -0.2, 0), METAL, Enum.Material.Metal)
	add("L1_Base", fuselage, "Float_Strut_L", Vector3.new(0.18, 2.6, 0.18), Vector3.new(-0.07, -2.2, -3), METAL, Enum.Material.Metal)
	add("L1_Base", fuselage, "Float_Strut_R", Vector3.new(0.18, 2.6, 0.18), Vector3.new(-0.07, -2.2, 3), METAL, Enum.Material.Metal)

	-- L2 skin and glass
	for i = 1, 3 do
		local x = -4 + (i - 1) * 4
		add("L2_Surface", fuselage, "Panel_L" .. i, Vector3.new(5, 0.06, 0.03), Vector3.new(x, 0.1, -2.02), STONE_DARK, Enum.Material.Metal)
		add("L2_Surface", fuselage, "Panel_R" .. i, Vector3.new(5, 0.06, 0.03), Vector3.new(x, 0.1, 2.02), STONE_DARK, Enum.Material.Metal)
	end
	add("L2_Surface", fuselage, "Cabin_Window_L", Vector3.new(2.4, 0.9, 0.05), Vector3.new(2.5, 0.6, -2.02), GLASS, Enum.Material.Glass, 0.45)
	add("L2_Surface", fuselage, "Cabin_Window_R", Vector3.new(2.4, 0.9, 0.05), Vector3.new(2.5, 0.6, 2.02), GLASS, Enum.Material.Glass, 0.45)
	add("L2_Surface", fuselage, "Cockpit_Glass", Vector3.new(2.6, 1.0, 3.2), Vector3.new(6.5, 0.8, 0), GLASS, Enum.Material.Glass, 0.5)
	add("L2_Surface", wingL, "Wing_Stripe_L", Vector3.new(24, 0.04, 0.4), Vector3.new(-0.07, 1.37, -14), RED, Enum.Material.SmoothPlastic)
	add("L2_Surface", wingR, "Wing_Stripe_R", Vector3.new(24, 0.04, 0.4), Vector3.new(-0.07, 1.37, 14), RED, Enum.Material.SmoothPlastic)
	add("L2_Surface", tail, "Tail_Stripe", Vector3.new(0.52, 4.0, 0.2), Vector3.new(-10.07, 2.2, 0), RED, Enum.Material.SmoothPlastic)

	-- L3 gear
	add("L3_Gear", fuselage, "Exhaust_L", Vector3.new(1.4, 0.18, 0.18), Vector3.new(8.4, -1.2, -1.1), METAL, Enum.Material.Metal)
	add("L3_Gear", fuselage, "Exhaust_R", Vector3.new(1.4, 0.18, 0.18), Vector3.new(8.4, -1.2, 1.1), METAL, Enum.Material.Metal)
	add("L3_Gear", prop, "Prop_Hub", Vector3.new(0.35, 0.35, 0.35), Vector3.new(13.05, -0.2, 0), METAL, Enum.Material.Metal)
	add("L3_Gear", fuselage, "Antenna", Vector3.new(0.04, 1.8, 0.04), Vector3.new(-6, 3.2, 0), IRON, Enum.Material.Metal)
	add("L3_Gear", fuselage, "Door_Handle", Vector3.new(0.3, 0.06, 0.06), Vector3.new(1.5, 0.2, -2.05), METAL, Enum.Material.Metal)
	add("L3_Gear", fuselage, "Float_Rail_L", Vector3.new(12, 0.1, 0.1), Vector3.new(-0.07, -3.3, -3), METAL, Enum.Material.Metal)
	add("L3_Gear", fuselage, "Float_Rail_R", Vector3.new(12, 0.1, 0.1), Vector3.new(-0.07, -3.3, 3), METAL, Enum.Material.Metal)

	-- L4 rivets and small fittings
	for i = 1, 6 do
		local x = -7 + (i - 1) * 2.8
		add("L4_Detail", fuselage, "Rivet_L" .. i, Vector3.new(0.06, 0.06, 0.03), Vector3.new(x, -0.2, -2.02), METAL, Enum.Material.Metal)
		add("L4_Detail", fuselage, "Rivet_R" .. i, Vector3.new(0.06, 0.06, 0.03), Vector3.new(x, -0.2, 2.02), METAL, Enum.Material.Metal)
	end
	for i = 1, 5 do
		local z = -20 + (i - 1) * 2.5
		add("L4_Detail", wingL, "Wing_Rivet_L" .. i, Vector3.new(0.06, 0.06, 0.03), Vector3.new(-0.07, 1.36, z), METAL, Enum.Material.Metal)
		add("L4_Detail", wingR, "Wing_Rivet_R" .. i, Vector3.new(0.06, 0.06, 0.03), Vector3.new(-0.07, 1.36, -z), METAL, Enum.Material.Metal)
	end
	add("L4_Detail", fuselage, "Pitot_Tube", Vector3.new(0.8, 0.04, 0.04), Vector3.new(10.5, -0.2, -2.1), METAL, Enum.Material.Metal)
	add("L4_Detail", fuselage, "Fuel_Cap", Vector3.new(0.3, 0.05, 0.3), Vector3.new(0, 1.8, 0), METAL, Enum.Material.Metal)
	model:SetAttribute("BlenderLayers", true)
	model:SetAttribute("LayerModel", "HogWild_Layered")
	model:SetAttribute("LayerParts", count())
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("Model") and d:GetAttribute("BlenderLayers") ~= true then
			if d.Name == "Coffin" then
				buildCoffin(d)
			elseif d.Name == "HogWild" then
				buildHogWild(d)
			end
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

