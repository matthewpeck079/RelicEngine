-- LAYER CRATES (server): every crate in the place becomes a layered prop build.
-- L1_Base corner posts/skids, L2_Surface raised planks on all faces, L3_Gear iron bands/brackets/latch/hinges,
-- L4_Detail stencil, nails and a rope handle. Parts are welded to the crate, massless and non-collidable, so the
-- crate's cover collision and CanQuery behaviour are untouched.
local LAYER_NAMES = { "L1_Base", "L2_Surface", "L3_Gear", "L4_Detail" }
local IRON = Color3.fromRGB(62, 58, 52)
local ROPE = Color3.fromRGB(76, 62, 44)
local CREAM = Color3.fromRGB(196, 184, 154)

local function buildCrate(part: BasePart)
	if part:GetAttribute("BlenderLayers") == true then return end
	local size = part.Size
	if size.X < 1 or size.Y < 1 or size.Z < 1 then return end
	local layers = {}
	for _, name in ipairs(LAYER_NAMES) do
		local old = part:FindFirstChild(name)
		if old then old:Destroy() end
		local f = Instance.new("Folder")
		f.Name = name
		f.Parent = part
		layers[name] = f
	end
	local count = 0
	local base = part.Color
	local plank = base:Lerp(Color3.new(0, 0, 0), 0.12)
	local plankLight = base:Lerp(Color3.new(1, 1, 1), 0.08)
	local function add(layer: string, name: string, s: Vector3, offset: CFrame, color: Color3, material: Enum.Material)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = s
		p.CFrame = part.CFrame * offset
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
		w.Part0 = part
		w.Part1 = p
		w.Parent = p
		count += 1
	end

	local sx, sy, sz = size.X, size.Y, size.Z
	-- L1 structural posts and skids
	for _, x in ipairs({ -1, 1 }) do
		for _, z in ipairs({ -1, 1 }) do
			add("L1_Base", "Post_" .. (x > 0 and "R" or "L") .. (z > 0 and "B" or "F"), Vector3.new(sx * 0.12, sy * 0.96, sz * 0.12), CFrame.new(x * (sx * 0.5 - sx * 0.06), 0, z * (sz * 0.5 - sz * 0.06)), plank, Enum.Material.WoodPlanks)
		end
		add("L1_Base", "Skid_" .. (x > 0 and "R" or "L"), Vector3.new(sx * 0.2, 0.12, sz * 0.9), CFrame.new(x * sx * 0.3, -sy * 0.5 - 0.08, 0), plank, Enum.Material.WoodPlanks)
	end

	-- L2 raised planks on the four faces and the lid
	for _, z in ipairs({ -1, 1 }) do
		for i = 1, 2 do
			local y = (i == 1 and -0.22 or 0.18) * sy
			add("L2_Surface", "Plank_" .. (z < 0 and "F" or "B") .. i, Vector3.new(sx * 0.9, sy * 0.16, 0.07), CFrame.new(0, y, z * (sz * 0.5 + 0.035)), plankLight, Enum.Material.WoodPlanks)
		end
	end
	for _, x in ipairs({ -1, 1 }) do
		for i = 1, 2 do
			local y = (i == 1 and -0.22 or 0.18) * sy
			add("L2_Surface", "Plank_" .. (x < 0 and "L" or "R") .. i, Vector3.new(0.07, sy * 0.16, sz * 0.9), CFrame.new(x * (sx * 0.5 + 0.035), y, 0), plankLight, Enum.Material.WoodPlanks)
		end
	end
	for i = 1, 2 do
		add("L2_Surface", "Plank_Top" .. i, Vector3.new(sx * 0.22, 0.07, sz * 0.9), CFrame.new((i == 1 and -0.28 or 0.28) * sx, sy * 0.5 + 0.035, 0), plankLight, Enum.Material.WoodPlanks)
	end

	-- L3 iron bands, corner brackets, latch and hinges
	for _, z in ipairs({ -1, 1 }) do
		add("L3_Gear", "Band_" .. (z < 0 and "F" or "B"), Vector3.new(sx + 0.08, sy * 0.12, 0.05), CFrame.new(0, 0, z * (sz * 0.5 + 0.06)), IRON, Enum.Material.Metal)
	end
	for _, x in ipairs({ -1, 1 }) do
		add("L3_Gear", "Band_" .. (x < 0 and "L" or "R"), Vector3.new(0.05, sy * 0.12, sz + 0.08), CFrame.new(x * (sx * 0.5 + 0.06), 0, 0), IRON, Enum.Material.Metal)
	end
	for _, x in ipairs({ -1, 1 }) do
		for _, z in ipairs({ -1, 1 }) do
			add("L3_Gear", "Bracket_" .. (x > 0 and "R" or "L") .. (z > 0 and "B" or "F"), Vector3.new(0.16, 0.16, 0.16), CFrame.new(x * (sx * 0.5 + 0.02), -sy * 0.4, z * (sz * 0.5 + 0.02)), IRON, Enum.Material.Metal)
		end
	end
	add("L3_Gear", "Latch", Vector3.new(sx * 0.12, sy * 0.16, 0.06), CFrame.new(0, sy * 0.1, -(sz * 0.5 + 0.08)), IRON, Enum.Material.Metal)
	for _, x in ipairs({ -1, 1 }) do
		add("L3_Gear", "Hinge_" .. (x > 0 and "R" or "L"), Vector3.new(sx * 0.12, sy * 0.07, 0.05), CFrame.new(x * sx * 0.3, sy * 0.2, sz * 0.5 + 0.08), IRON, Enum.Material.Metal)
	end

	-- L4 stencil, nails and rope handle
	add("L4_Detail", "Stencil", Vector3.new(sx * 0.28, sy * 0.3, 0.02), CFrame.new(0, sy * 0.18, -(sz * 0.5 + 0.1)), CREAM, Enum.Material.SmoothPlastic)
	for _, x in ipairs({ -1, 1 }) do
		for _, y in ipairs({ -1, 1 }) do
			add("L4_Detail", "Nail_" .. (x > 0 and "R" or "L") .. (y > 0 and "T" or "B"), Vector3.new(0.07, 0.07, 0.03), CFrame.new(x * sx * 0.36, y * sy * 0.36, -(sz * 0.5 + 0.1)), IRON, Enum.Material.Metal)
		end
	end
	add("L4_Detail", "Rope_Handle", Vector3.new(0.08, sy * 0.18, sz * 0.2), CFrame.new(sx * 0.5 + 0.1, 0, 0), ROPE, Enum.Material.Fabric)
	add("L4_Detail", "Label", Vector3.new(sx * 0.18, sy * 0.08, 0.02), CFrame.new(0, -sy * 0.3, -(sz * 0.5 + 0.1)), CREAM, Enum.Material.SmoothPlastic)

	part:SetAttribute("BlenderLayers", true)
	part:SetAttribute("LayerModel", "Crate_Layered")
	part:SetAttribute("LayerParts", count)
end

local function scan()
	for _, d in ipairs(workspace:GetDescendants()) do
		if d:IsA("BasePart") and string.match(d.Name, "Crate") and d:GetAttribute("BlenderLayers") ~= true then
			buildCrate(d)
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

