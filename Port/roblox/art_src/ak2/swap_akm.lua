-- Swap ServerStorage.Weapons.AK47's block parts for the AKM meshes (built against the reference photo).
-- Keeps the Frame (now invisible) and all its attachments and welds; Magazine and Slide become meshes on the same welds.
-- The importer turns the model 180 degrees about Y, so each part gets that turn back.
local ASSET = 119432816249695
local DATA = {   -- centre in Frame space (from Blender), colour, material
	AK_Steel = { Vector3.new(0, 0.074667, -0.096), Color3.fromRGB(58, 58, 62), Enum.Material.Metal },
	AK_Wood = { Vector3.new(0, 0.056986, 0.283892), Color3.fromRGB(156, 70, 30), Enum.Material.Wood },
	AK_Grip = { Vector3.new(0, -0.119408, 0.474841), Color3.fromRGB(150, 62, 30), Enum.Material.SmoothPlastic },
	Magazine = { Vector3.new(0, -0.214757, -0.129973), Color3.fromRGB(80, 82, 88), Enum.Material.Metal },
	Slide = { Vector3.new(0.0495, 0.227009, -0.0472), Color3.fromRGB(96, 96, 100), Enum.Material.Metal },
}
local OLD = { "Cover", "Barrel", "Handguard", "GasTube", "Stock", "Grip", "RearSight", "FrontSight", "MuzzleBrake",
	"SlingLoopRear", "SlingLoopFront", "Magazine", "Slide", "AK_Steel", "AK_Worn", "AK_Wood", "AK_Grip" }

local SS = game:GetService("ServerStorage")
local ak = SS.Weapons.AK47
local frame = ak.Frame
if not SS:FindFirstChild("AK47_Backup_Blocks") then
	local b = ak:Clone(); b.Name = "AK47_Backup_Blocks"; b.Parent = SS
end
local backup = SS.AK47_Backup_Blocks
local ref = backup:FindFirstChild("Cover") or frame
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
frame.MagBase.Position = Vector3.new(0, -0.4967, -0.2624)     -- the floorplate of the curved mag
frame.Ejection.Position = Vector3.new(0.10, 0.2263, -0.0652)  -- the ejection port, right side
ak:SetAttribute("BlenderLayers", true)                         -- LayerWeapons: no extra block parts on this one
local names = {}
for _, c in ak:GetChildren() do table.insert(names, c.Name) end
return table.concat(names, ", ")
