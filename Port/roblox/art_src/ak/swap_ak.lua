-- Swap ServerStorage.Weapons.AK47's block parts for the Blender AKM meshes (asset 72186082453353).
-- Keeps the Frame (now invisible) and all its attachments and welds; Magazine and Slide become meshes on the same welds.
-- The importer turns the model 180 degrees about Y, so each part gets that turn back.
local ASSET = 72186082453353
local DATA = {   -- centre in Frame space (from Blender), colour, material
	AK_Steel = { Vector3.new(-0.00805, 0.0205, -0.096), Color3.fromRGB(52, 52, 56), Enum.Material.Metal },
	AK_Worn = { Vector3.new(0.0075, -0.0265, -0.0245), Color3.fromRGB(128, 124, 116), Enum.Material.Metal },
	AK_Wood = { Vector3.new(0, 0.00894, 0.1675), Color3.fromRGB(128, 64, 34), Enum.Material.Wood },
	AK_Grip = { Vector3.new(0, -0.22, 0.481), Color3.fromRGB(74, 36, 26), Enum.Material.SmoothPlastic },
	Magazine = { Vector3.new(0, -0.37035, -0.05465), Color3.fromRGB(56, 56, 60), Enum.Material.Metal },
	Slide = { Vector3.new(0.0605, 0.136, 0), Color3.fromRGB(100, 100, 104), Enum.Material.Metal },
}
local OLD = { "Cover", "Barrel", "Handguard", "GasTube", "Stock", "Grip", "RearSight", "FrontSight", "MuzzleBrake",
	"SlingLoopRear", "SlingLoopFront", "Magazine", "Slide" }

local SS = game:GetService("ServerStorage")
local ak = SS.Weapons.AK47
local frame = ak.Frame
if not SS:FindFirstChild("AK47_Backup_Blocks") then
	local b = ak:Clone(); b.Name = "AK47_Backup_Blocks"; b.Parent = SS
end
local ref = ak:FindFirstChild("Cover") or frame
local m = game:GetService("InsertService"):LoadAsset(ASSET)
local made = {}
for _, p in m:GetDescendants() do
	local d = p:IsA("MeshPart") and DATA[p.Name]
	if d then
		local q = p:Clone()
		q.CFrame = frame.CFrame * CFrame.new(d[1]) * CFrame.Angles(0, math.pi, 0)
		q.Color, q.Material = d[2], d[3]
		q.Anchored, q.CanCollide, q.CanQuery, q.CanTouch, q.Massless = ref.Anchored, false, ref.CanQuery, ref.CanTouch, true
		q.CollisionFidelity, q.RenderFidelity = Enum.CollisionFidelity.Box, Enum.RenderFidelity.Precise
		made[p.Name] = q
	end
end
m:Destroy()
for n in DATA do assert(made[n], "missing mesh " .. n) end
for _, n in OLD do
	local o = ak:FindFirstChild(n)
	if o then o:Destroy() end
end
for n, q in made do
	q.Parent = ak
	if n ~= "Magazine" and n ~= "Slide" then
		local w = Instance.new("WeldConstraint"); w.Part0, w.Part1 = frame, q; w.Parent = q
	end
end
local mw, sw = frame.MagWeld, frame.SlideWeld
mw.Part1, mw.C0, mw.C1 = made.Magazine, frame.CFrame:ToObjectSpace(made.Magazine.CFrame), CFrame.new()
sw.Part1, sw.C0, sw.C1 = made.Slide, frame.CFrame:ToObjectSpace(made.Slide.CFrame), CFrame.new()
sw:SetAttribute("Rest", sw.C0)
frame.Transparency = 1
frame.MagBase.Position = Vector3.new(0, -0.6717, -0.1677)      -- the curved mag's floorplate
frame.Ejection.Position = Vector3.new(0.10, 0.135, -0.035)    -- the ejection port, right side
ak:SetAttribute("BlenderLayers", true)                         -- LayerWeapons: no extra block parts on this one
local names = {}
for _, c in ak:GetChildren() do table.insert(names, c.Name) end
return table.concat(names, ", ")
