-- LAYER REMAINING (server): a final layer pass over the remaining environment, chapter and test-yard groups.
-- Each group gets L1_Base/L2_Surface/L3_Gear/L4_Detail folders and welded trim/bolts/plates on its largest visible
-- parts. Already-layered models (crates, coffin, boats, ship, characters) and markers/triggers are skipped.
local GROUPS = {
	{ path = "Workspace.Ambushed.Crane", max = 6 },
	{ path = "Workspace.Ambushed.Lights", max = 8 },
	{ path = "Workspace.Ambushed.Decks", max = 12 },
	{ path = "Workspace.Ambushed.Props", max = 6 },
	{ path = "Workspace.Chapter3.Interior", max = 12 },
	{ path = "Workspace.Chapter5.Props", max = 12 },
	{ path = "Workspace.Chapter6", max = 10 },
	{ path = "Workspace.CameraTestYard", max = 8 },
	{ path = "Workspace.ClimbPlayground", max = 8 },
	{ path = "Workspace.ClimbTestWall", max = 8 },
	{ path = "Workspace.TraversalTest", max = 7 },
}
local LAYER_NAMES = { "L1_Base", "L2_Surface", "L3_Gear", "L4_Detail" }
local BOLT = Color3.fromRGB(42, 44, 46)

local function resolve(path: string)
	local node = game
	for part in string.gmatch(path, "[^%.]+") do
		node = node:FindFirstChild(part)
		if not node then return nil end
	end
	return node
end

local function underLayered(part: Instance, group: Instance)
	local node = part
	while node and node ~= group do
		if node:GetAttribute("BlenderLayers") == true then return true end
		node = node.Parent
	end
	return false
end

local function build(group: Instance, maxParts: number)
	if group:GetAttribute("BlenderLayers") == true then return end
	local layers = {}
	for _, name in ipairs(LAYER_NAMES) do
		local old = group:FindFirstChild(name)
		if old then old:Destroy() end
		local f = Instance.new("Folder")
		f.Name = name
		f.Parent = group
		layers[name] = f
	end
	local count = 0
	local function add(layer: string, parent: BasePart, name: string, size: Vector3, offset: CFrame, color: Color3)
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = parent.CFrame * offset
		p.Color = color
		p.Material = Enum.Material.Metal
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

	local candidates = {}
	for _, d in ipairs(group:GetDescendants()) do
		if d:IsA("BasePart") and not d:GetAttribute("BlenderLayer") and not underLayered(d, group) then
			local n = string.lower(d.Name)
			if not (string.find(n, "moonpath") or string.find(n, "marker") or string.find(n, "trigger") or string.find(n, "checkpoint")) then
				table.insert(candidates, d)
			end
		end
	end
	table.sort(candidates, function(a, b)
		return (a.Size.X * a.Size.Y * a.Size.Z) > (b.Size.X * b.Size.Y * b.Size.Z)
	end)
	for i = 1, math.min(maxParts, #candidates) do
		local part = candidates[i]
		local s = part.Size
		local trim = part.Color:Lerp(Color3.fromRGB(0, 0, 0), 0.3)
		local plate = part.Color:Lerp(Color3.fromRGB(1, 1, 1), 0.12)
		add("L2_Surface", part, "Trim_Top_" .. i, Vector3.new(s.X * 0.92, 0.08, 0.08), CFrame.new(0, s.Y * 0.5, 0), trim)
		add("L2_Surface", part, "Trim_Bottom_" .. i, Vector3.new(s.X * 0.92, 0.08, 0.08), CFrame.new(0, -s.Y * 0.5, 0), trim)
		add("L2_Surface", part, "Trim_Left_" .. i, Vector3.new(0.08, s.Y * 0.9, 0.08), CFrame.new(-s.X * 0.5, 0, 0), trim)
		add("L2_Surface", part, "Trim_Right_" .. i, Vector3.new(0.08, s.Y * 0.9, 0.08), CFrame.new(s.X * 0.5, 0, 0), trim)
		add("L3_Gear", part, "Plate_" .. i, Vector3.new(s.X * 0.28, s.Y * 0.18, 0.02), CFrame.new(0, 0, -s.Z * 0.5 - 0.04), plate)
		for bx = -1, 1, 2 do
			for by = -1, 1, 2 do
				add("L4_Detail", part, "Bolt_" .. i .. "_" .. bx .. "_" .. by, Vector3.new(0.08, 0.08, 0.04), CFrame.new(bx * s.X * 0.35, by * s.Y * 0.35, -s.Z * 0.5 - 0.06), BOLT)
			end
		end
	end
	group:SetAttribute("BlenderLayers", true)
	group:SetAttribute("LayerModel", group.Name .. "_Layered")
	group:SetAttribute("LayerParts", count)
end

local function scan()
	for _, g in ipairs(GROUPS) do
		local inst = resolve(g.path)
		if inst then build(inst, g.max) end
	end
end
scan()
task.spawn(function()
	while true do
		task.wait(5)
		scan()
	end
end)

