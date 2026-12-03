-- Swap ServerStorage.Weapons.CZ75's old meshes for the CZ 75 built against the reference photo (cz_parts.json).
-- Keeps the Frame (now invisible: its attachments and welds are the gun's contract) and reuses SlideWeld and MagWeld;
-- adds HammerWeld (FX.cycle throws the hammer back on it). The importer turns meshes 180 degrees about Y: turned back.
local ASSET = 112631155502920
local DATA = {   -- centre in Frame space (from Blender), colour, material
	CZ_Frame = { Vector3.new(-0.00341748, -0.00268483, 0.08062257), Color3.fromRGB(36, 36, 39), Enum.Material.Metal },
	Grips = { Vector3.new(0.00000000, -0.05669261, 0.29689610), Color3.fromRGB(20, 20, 22), Enum.Material.SmoothPlastic },
	Hammer = { Vector3.new(0.00000000, 0.24182880, 0.38132298), Color3.fromRGB(30, 30, 33), Enum.Material.Metal },
	Slide = { Vector3.new(0.00000000, 0.24182880, -0.03782101), Color3.fromRGB(32, 32, 35), Enum.Material.Metal },
	Magazine = { Vector3.new(0.00000000, -0.07770428, 0.28762645), Color3.fromRGB(50, 50, 54), Enum.Material.Metal },
	SlideStop = { Vector3.new(-0.05895146, 0.21195191, 0.09514561), Color3.fromRGB(28, 28, 30), Enum.Material.Metal },
}
local ATT = { Muzzle = Vector3.new(0.00000, 0.25179, -0.44000), Ejection = Vector3.new(0.04500, 0.27669, -0.02008),
	MagBase = Vector3.new(0.00000, -0.27739, 0.30677) }
local PIVOT = Vector3.new(0.00000, 0.21444, 0.35160)     -- hammer pin
local TRAVEL = 0.137                               -- 32 mm of slide travel at this gun's scale (was 0.2268)

local SS = game:GetService("ServerStorage")
local cz = SS.Weapons.CZ75
local frame = cz.Frame
if not SS:FindFirstChild("CZ75_Backup") then
	local b = cz:Clone(); b.Name = "CZ75_Backup"; b.Parent = SS
end
local m = game:GetService("InsertService"):LoadAsset(ASSET)
local made = {}
for _, p in m:GetDescendants() do
	local d = p:IsA("MeshPart") and DATA[p.Name]
	if d then
		local q = p:Clone()
		q.CFrame = frame.CFrame * CFrame.new(d[1]) * CFrame.Angles(0, math.pi, 0)
		q.Color, q.Material = d[2], d[3]
		q.Anchored, q.CanCollide, q.CanQuery, q.CanTouch, q.Massless = frame.Anchored, false, false, false, true
		q.CollisionFidelity, q.RenderFidelity = Enum.CollisionFidelity.Box, Enum.RenderFidelity.Precise
		made[p.Name] = q
	end
end
m:Destroy()
for n in DATA do assert(made[n], "missing mesh " .. n) end
for _, n in { "Slide", "Magazine", "SlideStop", "RecoilGuide", "CZ_Frame", "Grips", "Hammer" } do
	local o = cz:FindFirstChild(n)
	if o then o:Destroy() end
end
local old = frame:FindFirstChild("HammerWeld")
if old then old:Destroy() end
for n, q in made do
	q.Parent = cz
	if n == "CZ_Frame" or n == "Grips" or n == "SlideStop" then
		local w = Instance.new("WeldConstraint"); w.Name = n .. "Weld"; w.Part0, w.Part1 = frame, q; w.Parent = q
	end
end
local mw, sw = frame.MagWeld, frame.SlideWeld
mw.Part1, mw.C0, mw.C1 = made.Magazine, frame.CFrame:ToObjectSpace(made.Magazine.CFrame), CFrame.new()
sw.Part1, sw.C0, sw.C1 = made.Slide, frame.CFrame:ToObjectSpace(made.Slide.CFrame), CFrame.new()
sw:SetAttribute("Rest", sw.C0)
-- hammer: pivot frame's Z = the gun's +X, so FX's Angles(0, 0, a) swings the spur back; the model is cocked (Rest * 8 deg)
local P = CFrame.fromMatrix(PIVOT, Vector3.new(0, 0, -1), Vector3.new(0, 1, 0))
local hw = Instance.new("Weld"); hw.Name = "HammerWeld"
hw.Part0, hw.Part1 = frame, made.Hammer
hw.C1 = frame.CFrame:ToObjectSpace(made.Hammer.CFrame):Inverse() * P
hw.C0 = P
hw:SetAttribute("Rest", P * CFrame.Angles(0, 0, math.rad(-8)))
hw.Parent = frame
for n, pos in ATT do frame[n].Position = pos end
cz:SetAttribute("SlideTravel", TRAVEL)
frame.Transparency = 1
local names = {}
for _, c in cz:GetChildren() do table.insert(names, c.Name) end
return table.concat(names, ", ")
