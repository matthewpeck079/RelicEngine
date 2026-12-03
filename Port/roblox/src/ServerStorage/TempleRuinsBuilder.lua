-- TEMPLE RUINS BUILDER (edit-time only): the giant ruined temple that fills the canyon after the courtyard
-- (checkpoint 105), and the climb through it. Everything it makes is in workspace.Jungle.TempleRuins, so running a
-- step again replaces that step's work and deleting the folder removes the lot. From the command bar:
--   local B = require(game.ServerStorage.TempleRuinsBuilder)
--   B.structure()   -- walls, floors, rubble, ledges, the slide out the back, checkpoint 105.5 (+ their skins)
--   B.events()      -- the four scripted-event models and their copies in ServerStorage.EventTemplates
--   B.dress()       -- vines, plants, the tree in the hall
-- The way through (x runs east, the way the trail goes):
--   door (choked with fallen blocks: climb over; the facing above it breaks off, a column comes down across the hall and
--   the door is buried behind you - TempleRockfall)
--   -> mound -> four ledges up the cross wall W1 -> along its top (the pier at its end gives way and the roof beam it
--   carried drops across the gap as a bridge - TempleBeamFall) -> gallery G -> ledges across the face of the terrace U
--   (T2 crumbles; the parapet above comes down behind you - TempleLedgeFall) -> terrace top, checkpoint 105.5
--   -> through the breach into the second hall (described where it is built) and out down the mud slide.
-- Numbers the climb depends on (GameSettings / ClimbConfig): a jump from the ground catches a ledge up to 9.7 above
-- your feet, ledge to ledge is 3-5.2 up or 1.8-7 sideways, a block up to 4.4 high is clambered, 40+ degrees slides.
-- A step of 1.5-2 is a trap: too high to walk up, too low to clamber (2.05+). Keep walked-on joins flush.
local CollectionService = game:GetService("CollectionService")
local ServerStorage = game:GetService("ServerStorage")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local K = require(ServerStorage.DressKit)
local PK = require(ReplicatedStorage.Shared.PropKit)
local Names = require(ReplicatedStorage.Shared.Names)
local Attr, Tag = Names.Attr, Names.Tag

local M = Enum.Material
local STONE = Color3.fromRGB(98, 95, 84) -- bare blocks: close to the skins' stone, so an unskinned top or end doesn't read as a dark hole
local PALE = Color3.fromRGB(104, 99, 86)
local MUD = Color3.fromRGB(92, 74, 56)
local F = 3 -- the hall floor

local B = {}

local function root()
	local r = workspace.Jungle:FindFirstChild("TempleRuins")
	if not r then
		r = Instance.new("Folder")
		r.Name = "TempleRuins"
		r.Parent = workspace.Jungle
	end
	return r
end

local function box(parent, name, x0, x1, y0, y1, z0, z1, mat, color, opts)
	local cf = CFrame.new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
	if opts and opts.flip then
		cf *= CFrame.Angles(0, math.pi, 0) -- carved side to the east
	end
	return K.part(parent, name, Vector3.new(x1 - x0, y1 - y0, z1 - z0), cf, mat or M.Limestone, color or STONE, opts)
end

-- a hold on a west-facing wall face at x (a copy of the escarpment's, so it looks and climbs the same)
local function hold(parent, x, y, z0, z1, crumble)
	local l = workspace.Jungle.Route.Escarpment:FindFirstChild("shiny ledge"):Clone()
	local len = z1 - z0
	l.Size = Vector3.new(len, 0.7, 0.9)
	l.CFrame = CFrame.fromMatrix(Vector3.new(x - 0.4, y, (z0 + z1) / 2), Vector3.zAxis, Vector3.yAxis)
	-- (the streak is a child of Shine, and 16 long in the original: left alone it overhangs a shorter hold at both ends)
	local shine, streak = l:FindFirstChild("Shine"), l:FindFirstChild("ShineTexture", true)
	if shine then
		shine.Size = Vector3.new(len, 0.11, 0.3)
		shine.CFrame = l.CFrame * CFrame.new(0, 0.325, 0.315)
	end
	if streak then
		streak.Size = Vector3.new(len, 0.55, 0.02)
		streak.CFrame = l.CFrame * CFrame.new(0, 0.075, 0.47)
	end
	if crumble then
		l:SetAttribute(Attr.Crumble, crumble)
	end
	l.Parent = parent
	return l
end

function B.structure()
	local r = root()
	local S = K.folder(r, "Structure")
	local skins = K.folder(r, "Skins")
	local function skin(part, kit)
		PK.dress(part, kit, skins)
		return part
	end
	-- masonry cladding on a wall face (the PlatformFace skin: its part is a thin slab centred on the face, -X outwards)
	-- Kept clean: the skin's Roots layer (dark strands down the stone) is always taken off - it reads as dirt, and the
	-- vines are real props. plain also takes off the carved frieze: on walls with holds (it runs behind them) and on
	-- faces under 10 long (squeezed that far it's a smudge).
	local function face(name, pos, height, length, outward, plain)
		local p = K.part(S, name, Vector3.new(1, height, length), CFrame.fromMatrix(pos, -outward, Vector3.yAxis), M.Plastic, nil, { deco = true, transparency = 1 })
		local m = PK.dress(p, "PlatformFace", skins)
		for _, layer in m:GetChildren() do
			if layer.Name == "PlatformFace_Roots" or ((plain or length < 10) and layer.Name == "PlatformFace_Frieze") then
				layer:Destroy()
			end
		end
		return p
	end
	-- the same cladding over whole sides of a block: sides is any of E W N S (+X -X +Z -Z). Every side of a block
	-- that can be seen and has no skin of its own gets it - the wall skins have no back, bare stone shows there
	local DIR = { E = Vector3.xAxis, W = -Vector3.xAxis, N = Vector3.zAxis, S = -Vector3.zAxis }
	local function clad(part, sides, plainSides)
		for side in string.gmatch(sides, "%a") do
			local n = DIR[side]
			local deep, along = part.Size.X, part.Size.Z
			if n.Z ~= 0 then
				deep, along = along, deep
			end
			face(part.Name .. "Face" .. side, part.Position + n * deep / 2, part.Size.Y, along, n, plainSides ~= nil and string.find(plainSides, side) ~= nil)
		end
		return part
	end
	local function ledge(x, y, z0, z1, crumble)
		return hold(S, x, y, z0, z1, crumble)
	end
	local function column(name, x, z, y0, y1, d, kit)
		local p = K.part(S, name, Vector3.new(y1 - y0, d, d), CFrame.new(x, (y0 + y1) / 2, z) * CFrame.Angles(0, 0, math.rad(90)), M.Limestone, STONE, { shape = Enum.PartType.Cylinder })
		return skin(p, kit)
	end

	-- the front: two piers, the door between them, a cornice and roof comb on top
	for i, y in { { 1, 30 }, { 30, 58 } } do
		clad(skin(box(S, "FacadeS" .. i, 4378, 4384, y[1], y[2], -28, -5), "TempleWall"), "E")
		clad(skin(box(S, "FacadeN" .. i, 4378, 4384, y[1], y[2], 7, 30), "TempleWall"), "E")
	end
	clad(skin(box(S, "Lintel", 4378, 4384, 19, 31, -5, 7), "TempleLintel"), "E")
	clad(skin(box(S, "OverLintel", 4378, 4384, 31, 58, -5, 7), "TempleWall"), "E")
	skin(box(S, "Cornice", 4376, 4386, 58, 63, -29, 31, M.Cobblestone), "TempleRoof")
	skin(box(S, "Crown", 4378, 4384, 63, 69, -13, 15, M.Cobblestone), "TempleCrown")

	-- the hall: floor, side walls (they stand in the canyon's own walls), cross wall W1, gallery G, terrace U
	-- (blocks never share a visible face plane: two faces in one plane flicker. Hence the floor stopping at the facade's
	-- inner face, the sill set back a hair, the beam narrower than the wall it lands on)
	box(S, "Floor", 4384, 4420, 1, F, -17, 25, M.Cobblestone)
	box(S, "Sill", 4378.3, 4384, 1, F, -5, 7, M.Cobblestone)
	box(S, "SouthWall", 4384, 4428, 1, 50, -20, -17, M.Cobblestone)
	box(S, "NorthWall", 4384, 4428, 1, 50, 25, 28, M.Cobblestone)
	face("SouthFace", Vector3.new(4406, 26.5, -17), 47, 44, Vector3.zAxis)
	face("NorthFace", Vector3.new(4406, 26.5, 25), 47, 44, -Vector3.zAxis)
	clad(box(S, "W1", 4400, 4404, 1, 24, -17, 2, M.Cobblestone), "EN")
	face("W1Face", Vector3.new(4400, 13.5, -7.5), 21, 19, -Vector3.xAxis, true)
	ledge(4400, 13.0, -15, -5)
	ledge(4400, 16.7, -11, -1)
	ledge(4400, 20.3, -16, -7)
	ledge(4400, 23.9, -12, -3)
	box(S, "G", 4396, 4414, 21, 24, 19, 25, M.Cobblestone, PALE)
	box(S, "U", 4420, 4428, 1, 36, -17, 25, M.Cobblestone)
	face("UFace", Vector3.new(4420, 19.5, 4), 33, 42, -Vector3.xAxis, true)
	ledge(4420, 29.5, 15, 24)
	ledge(4420, 30.5, 5.5, 12, 2.5) -- gives way under you: keep moving
	ledge(4420, 33.0, -4, 2.5)
	ledge(4420, 35.9, -7, 1)

	-- the back wall with its breach, and the mud that has poured through it: the slide down to the trail
	for i, y in { { 1, 30 }, { 30, 58 } } do
		skin(box(S, "BackS" .. i, 4428, 4434, y[1], y[2], -20, -11, nil, nil, { flip = true }), "TempleWall")
		skin(box(S, "BackN" .. i, 4428, 4434, y[1], y[2], 5, 28, nil, nil, { flip = true }), "TempleWall")
	end
	clad(skin(box(S, "BackLintel", 4428, 4434, 50, 58, -11, 5, nil, nil, { flip = true }), "TempleLintel"), "W")
	clad(S.BackS2, "W") -- what stands above the terrace
	clad(S.BackN2, "W")
	skin(box(S, "BackCornice", 4426, 4436, 58, 63, -21, 29, M.Cobblestone), "TempleRoof")
	clad(box(S, "BreachFloor", 4428, 4436, 1, 36, -11, 5, M.Cobblestone), "E")

	-- THE SECOND HALL (through the breach). Its floor fell in long ago: PitKill is a KillZone over the whole pit, so a
	-- fall is fatal and the way on is all up high - the walkway (TempleWalkway drops it behind you), pier P1, a jump to
	-- the hold on pier A (checkpoint 105.7), then holds south along the east wall: the third one slips 7 studs down
	-- the wall with you on it (TempleLedgeSlip), which is what brings the last hold into reach. Drop from that onto
	-- the ledge F and go out through the south wall: the slab tips, the mud slide takes you down onto the trail.
	box(S, "SouthWall2a", 4434, 4476, 1, 50, -27, -24, M.Cobblestone)
	clad(box(S, "SouthLintel2", 4476, 4488, 38, 50, -27, -24, M.Cobblestone), "NS")
	clad(box(S, "Corner2", 4428, 4434, 1, 50, -27, -20, M.Cobblestone), "E") -- closes the slit between the two halls' south walls
	box(S, "NorthWall2", 4434, 4488, 1, 50, 20, 23, M.Cobblestone)
	face("SouthFace2", Vector3.new(4455, 25.5, -24), 49, 42, Vector3.zAxis)
	face("SouthOut2", Vector3.new(4452, 25.5, -27), 49, 48, -Vector3.zAxis)
	face("NorthFace2", Vector3.new(4461, 25.5, 20), 49, 54, -Vector3.zAxis)
	for i, y in { { 1, 27 }, { 27, 54 } } do
		skin(box(S, "EastS" .. i, 4488, 4494, y[1], y[2], -27, -2, nil, nil, { flip = true }), "TempleWall")
		skin(box(S, "EastN" .. i, 4488, 4494, y[1], y[2], -2, 23, nil, nil, { flip = true }), "TempleWall")
	end
	face("EastFace", Vector3.new(4488, 27.5, -2), 53, 44, -Vector3.xAxis, true)
	column("WalkPier", 4440, -3, 1, 35, 4, "ColumnTall")
	column("WalkPier", 4448, -3, 1, 35, 4, "ColumnTall")
	clad(box(S, "P1", 4456, 4462, 1, 36, -9, 15, M.Cobblestone), "WENS")
	clad(box(S, "PierA", 4470, 4482, 1, 36, 6, 18, M.Cobblestone), "WES", "W") -- 6 from the east wall: a standing jump reaches its hold
	ledge(4470, 35.9, 8, 16)
	ledge(4488, 41.5, 8, 16) -- 5.5 above the pier top: lower than that a standing jump isn't steered onto it
	ledge(4488, 42, -1, 5)
	ledge(4488, 33, -23, -13.5) -- only in reach from the slipped hold (TempleLedgeSlip, in B.events)
	-- F stops short of the slipping hold (z -10.5..-4) and is too far from pier A to jump to: no way round the slip
	clad(box(S, "F", 4476, 4488, 1, 24, -24, -18.5, M.Cobblestone), "NW")
	local pit = workspace.Jungle.Route.ChasmKill:Clone()
	pit.Name = "PitKill"
	pit.Size = Vector3.new(52, 20, 44)
	pit.CFrame = CFrame.new(4462, 12, -2)
	pit.Parent = S
	-- a wedge's slope runs down toward its -Z: high at F (24) inside the south wall, down to the trail (3)
	local ramp = K.part(S, "Ramp", Vector3.new(12, 21, 20), CFrame.lookAt(Vector3.new(4482, 13.5, -34), Vector3.new(4482, 13.5, -35)), M.Ground, MUD, { class = "WedgePart" })
	skin(ramp, "MudSlide")
	-- stone banks either side of the mud (the same wedge, thin and 2 taller), so the slide isn't a bare slab edge-on
	for _, x in { 4475.25, 4488.75 } do
		K.part(S, "RampBank", Vector3.new(1.5, 23.5, 22.4), CFrame.lookAt(Vector3.new(x, 14.75, -35.2), Vector3.new(x, 14.75, -36.2)), M.Cobblestone, PALE, { class = "WedgePart" })
	end

	-- fallen blocks: the choked door (D), the mound under W1's first ledge (M)
	for _, b in {
		{ "D1", 4371, 4376, 5.5, -5, 7 }, { "D2", 4376, 4381, 9, -5, 7 }, { "D3", 4381, 4386, 6.5, -4, 6 }, { "D4", 4386, 4390, 4.5, -3, 5 },
		{ "M1a", 4389, 4393, 5.5, -12, -5 }, { "M1b", 4393, 4400, 8, -15, -4 },
	} do
		skin(box(S, b[1], b[2], b[3], 1, b[4], b[5], b[6], M.Limestone, PALE), "Monolith")
	end
	local rng = Random.new(105)
	for _, s in { { 4373, 9 }, { 4370, -2 }, { 4387, -6 }, { 4391, 8 }, { 4394, 1 }, { 4397, -2 }, { 4388, 14 }, { 4407, 6 }, { 4410, -14 }, { 4416, 9 }, { 4406, 18 }, { 4417, -4 }, { 4472.5, -42 }, { 4491.5, -41 } } do -- (the last two: beside the slide's foot, not in its run-out)
		local k = rng:NextNumber(1, 1.7)
		local y = if s[1] < 4378 or s[1] > 4428 then 2 else F
		local p = K.part(S, "Rubble", Vector3.new(1.8, 1.3, 2.4) * k, CFrame.new(s[1], y + 0.65 * k - 0.15, s[2]) * CFrame.Angles(0, rng:NextNumber(0, 6.28), 0), M.Limestone, PALE)
		skin(p, "Rubble")
	end

	-- columns: two standing, a stump, one lying on the floor, drums
	-- (the tall column by the door and the one lying along the north side are one and the same: TempleRockfall's)
	column("ColumnB", 4407.5, -3, F, 22, 5, "ColumnMid")
	column("ColumnC", 4388, -13, F, 10, 5, "ColumnShort")
	for _, d in { { 4393, 5, 0.4 }, { 4386, -9, 1.9 }, { 4416, 2, 1.1 } } do
		local p = K.part(S, "Drum", Vector3.new(4, 4.6, 4.6), CFrame.new(d[1], F + 2.2, d[2]) * CFrame.Angles(0, d[3], 0), M.Limestone, STONE, { shape = Enum.PartType.Cylinder })
		skin(p, "Drum")
	end

	-- checkpoint 105.5 on the terrace (a copy of 105, facing on east)
	local cps = workspace.Jungle.Checkpoints
	local old = cps:FindFirstChild("Ch1_Checkpoint5b")
	if old then
		old:Destroy()
	end
	local cp = cps.Ch1_Checkpoint5:Clone()
	cp.Name = "Ch1_Checkpoint5b"
	cp.Size = Vector3.new(8, 8, 30)
	cp.CFrame = CFrame.new(4424, 40, -3)
	cp:SetAttribute(Attr.Order, 105.5)
	cp.Parent = cps
	old = cps:FindFirstChild("Ch1_Checkpoint5c")
	if old then
		old:Destroy()
	end
	cp = cp:Clone() -- on pier A
	cp.Name = "Ch1_Checkpoint5c"
	cp.Size = Vector3.new(8, 8, 10)
	cp.CFrame = CFrame.new(4475, 40, 12)
	cp:SetAttribute(Attr.Order, 105.7)
	cp.Parent = cps
	return #S:GetChildren() .. " parts, " .. #skins:GetChildren() .. " skins"
end

function B.events()
	local r = root()
	local E = K.folder(r, "Events")
	local templates = ServerStorage:FindFirstChild("EventTemplates")
	if not templates then
		templates = Instance.new("Folder")
		templates.Name = "EventTemplates"
		templates.Parent = ServerStorage
	end
	local rng = Random.new(7)
	local function model(name, x0, x1, y0, y1, z0, z1, need)
		local m = Instance.new("Model")
		m.Name = name
		local t = box(m, "EventTrigger", x0, x1, y0, y1, z0, z1, M.SmoothPlastic, Color3.new(1, 0, 0), { deco = true, transparency = 1 })
		t:SetAttribute(Attr.Event, name)
		if need then
			t:SetAttribute(need, true)
		end
		CollectionService:AddTag(t, Tag.EventTrigger)
		m.Parent = E
		return m
	end
	-- the copy Reset puts back (everything but the trigger)
	local function keep(m)
		local old = templates:FindFirstChild(m.Name)
		if old then
			old:Destroy()
		end
		local c = m:Clone()
		c.EventTrigger:Destroy()
		c.Parent = templates
	end
	-- a row of loose stones along z, sitting on y, x0..x1 deep
	local function stones(m, x0, x1, y, z0, z1, high)
		local z = z0
		while z < z1 - 1 do
			local w = math.min(rng:NextNumber(1.8, 3), z1 - z)
			local h = rng:NextNumber(1.5, high)
			box(m, "Loose", x0 + rng:NextNumber(0, 0.4), x1, y, y + h, z, z + w - 0.1, M.Limestone, PALE)
			z += w
		end
	end

	-- a skin that travels with its piece: under the part, unanchored and welded to it, so it follows a tween or a
	-- fall and is copied (and put back) with it
	local function ride(part, kit)
		for _, d in PK.dress(part, kit, part):GetDescendants() do
			if d:IsA("BasePart") then
				d.Anchored = false
				local w = Instance.new("WeldConstraint")
				w.Part0, w.Part1 = d, part
				w.Parent = d
			end
		end
		return part
	end
	local function value(class, name, v, parent)
		local o = Instance.new(class)
		o.Name, o.Value = name, v
		o.Parent = parent
	end

-- TempleRockfall: everything that comes down is part of the building first, and comes off it.
	--   Loose   a facing of masonry over the inner wall above the door, course by course: it breaks off block by block
	--   Plug    the three carved blocks of the course right over the door: torn out last, they drop into the doorway
	--           (Rest = where each ends up) and bury it
	--   Drum    the column by the door, drum on drum: it goes over (the model's Fall = which way) and comes apart
	--   DoorZone  the plugs only come down once nobody is in it
	local LIGHT, DARK = Color3.fromRGB(146, 142, 124), Color3.fromRGB(110, 110, 98) -- the cladding's two stones
	local m = model("TempleRockfall", 4376, 4382, 9, 19, -5, 7)
	box(m, "DoorZone", 4376, 4393, 2, 24, -9, 11, M.SmoothPlastic, nil, { deco = true, transparency = 1 })
	for row = 0, 5 do
		local y, z = 31 + row * 2.4, -6
		while z < 8 - 0.5 do
			local w = math.min(rng:NextNumber(2.6, 4.2), 8 - z)
			if 8 - (z + w) < 1.2 then
				w = 8 - z -- no slivers at the end of a course
			end
			local dark = rng:NextNumber() < 0.45
			box(m, "Loose", 4384.6, 4387 - rng:NextNumber(0, 0.25), y, y + 2.35, z, z + w - 0.08, if dark then M.Slate else M.Limestone, if dark then DARK else LIGHT)
			z += w
		end
	end
	for i, rest in {
		CFrame.new(4386.4, 8.5, 1) * CFrame.Angles(0, 0.05, -0.12),
		CFrame.new(4386.3, 12.4, 0.6) * CFrame.Angles(0, -0.08, 0.05),
		CFrame.new(4386.5, 16.5, 1.4) * CFrame.Angles(0.04, 0.1, -0.08),
	} do
		local p = K.part(m, "Plug", Vector3.new(4, 4, 11), CFrame.new(4386.5, 17 + 4 * i, 1), M.Limestone, PALE)
		value("CFrameValue", "Rest", rest, p)
		ride(p, "Monolith")
	end
	local dir = Vector3.new(0.98, 0, -0.17).Unit -- along the north side of the hall, clear of the way on
	value("Vector3Value", "Fall", dir, m)
	for i = 1, 9 do
		local d = K.part(m, "Drum", Vector3.new(3, 5, 5), CFrame.fromMatrix(Vector3.new(4390, F - 1.5 + 3 * i, 15), Vector3.yAxis, Vector3.yAxis:Cross(dir).Unit), M.Limestone, if i % 2 == 0 then DARK else LIGHT, { shape = Enum.PartType.Cylinder })
		d.CustomPhysicalProperties = PhysicalProperties.new(2.4, 1.2, 0.05, 1, 1) -- heavy and grippy: it thuds and stays, no bouncing or long rolls
		ride(d, "Drum")
	end
	keep(m)

	m = model("TempleBeamFall", 4400, 4404, 24, 31, -14, -6)
	for _, y in { { 24, 29 }, { 29, 34 }, { 34, 38 } } do
		box(m, "Pier", 4400, 4404, y[1], y[2], -1, 2, M.Cobblestone, PALE)
	end
	box(m, "Beam", 4400.2, 4403.8, 38, 40, -1, 26, M.Cobblestone, PALE)
	keep(m)

	m = model("TempleLedgeFall", 4416, 4420, 23, 35, -4, 12.5, Attr.RequireClimbing)
	stones(m, 4420, 4422.6, 36, 13, 25, 3.6)
	keep(m)

	m = model("TempleWalkway", 4436, 4440, 36, 43, -6, 0)
	for x = 4436, 4452, 4 do
		box(m, "Span", x, x + 4, 35, 36, -6, 0, M.Cobblestone, PALE)
	end
	keep(m)

	m = model("TempleLedgeSlip", 4484, 4488, 35, 43, -11, -3.5, Attr.RequireClimbing)
	for _, c in hold(m, 4488, 42.5, -10.5, -4):GetDescendants() do
		if c:IsA("BasePart") then
			c.Anchored = false -- welded to the hold, so they ride down the wall with it
		end
	end
	keep(m)

	-- the slab's X axis points down the slide (south), its top flush with F; it hinges on its -X edge
	m = model("TempleSlabSlide", 4476, 4488, 24, 31, -34, -27)
	K.part(m, "Slab", Vector3.new(10, 0.5, 12), CFrame.fromMatrix(Vector3.new(4482, 23.75, -29), -Vector3.zAxis, Vector3.yAxis), M.Cobblestone, PALE)
	for _, x in { 4477, 4480, 4483, 4485.4 } do
		box(m, "Loose", x, x + 2.5, 38 - rng:NextNumber(1.6, 3), 38, -27, -24.3, M.Limestone, PALE)
	end
	keep(m)
	return #E:GetChildren() .. " event models"
end

function B.dress()
	local r = root()
	local P = K.folder(r, "Props") -- named Props, so PropGrounding keeps everything in it on the ground / on its wall
	local rng = Random.new(2026)
	local made, dropped = 0, 0
	local function put(kit, cf, scale)
		local m = PK.place(kit, cf, scale, P)
		if PK.settle(m) == "unfit" then
			m:Destroy()
			dropped += 1
			return nil
		end
		made += 1
		return m
	end
	-- vines: { x, y of the top, z, which way the wall faces, scale }
	local X, Z = Vector3.xAxis, Vector3.zAxis
	for _, v in {
		{ 4377.7, 57, -18, -X, 1.8 }, { 4377.7, 57, 20, -X, 2 }, { 4377.7, 40, -12, -X, 1.4 }, { 4377.7, 44, 15, -X, 1.5 }, { 4377.7, 19, 1, -X, 1 },
		{ 4384.3, 50, -11, X, 1.5 }, { 4384.3, 46, 16, X, 1.4 },
		{ 4392, 48, -16.7, Z, 1.6 }, { 4411, 44, -16.7, Z, 1.5 }, { 4390, 49, 24.7, -Z, 1.6 }, { 4408, 47, 24.7, -Z, 1.5 },
		{ 4419.7, 35.5, -13, -X, 1.3 }, { 4404.3, 23.5, -8, X, 1.1 },
		{ 4434.3, 57, -15.5, X, 1.6 }, { 4434.3, 55, 16, X, 1.8 }, { 4434.3, 50, -3, X, 1.2 },
		{ 4446, 49, -27.3, -Z, 1.8 }, { 4466, 47, -27.3, -Z, 1.6 }, { 4482, 38, -27.3, -Z, 1 }, { 4491, 49, -27.3, -Z, 1.5 },
		{ 4450, 48, -23.7, Z, 1.6 }, { 4468, 45, -23.7, Z, 1.5 }, { 4446, 48, 19.7, -Z, 1.6 }, { 4466, 46, 19.7, -Z, 1.5 },
	} do
		local pos = Vector3.new(v[1], v[2], v[3])
		put("VineCurtain", CFrame.lookAt(pos, pos + v[4]), v[5])
	end
	-- plants scattered over a flat area: { kit, how many }, x0, x1, z0, z1, y
	local function scatter(list, x0, x1, z0, z1, y)
		for _, item in list do
			for _ = 1, item[2] do
				local x, z = rng:NextNumber(x0, x1), rng:NextNumber(z0, z1)
				if y == F and x > 4398 and x < 4406 and z < 4 then
					continue -- inside W1
				end
				put(item[1], CFrame.new(x, y, z) * CFrame.Angles(0, rng:NextNumber(0, 6.28), 0), rng:NextNumber(0.8, 1.3))
			end
		end
		task.wait()
	end
	scatter({ { "GrassR", 36 }, { "FernR", 22 }, { "BroadleafR", 10 }, { "FlowerBush", 6 }, { "PalmSmall", 5 }, { "RootTangle", 5 } }, 4386, 4419, -16, 24, F)
	scatter({ { "GrassR", 8 }, { "FernR", 4 }, { "PalmSmall", 2 } }, 4421.5, 4427, -16, 24, 36)
	scatter({ { "GrassR", 3 }, { "FernR", 1 } }, 4401, 4403, -16, -3, 24)
	scatter({ { "GrassR", 3 }, { "FernR", 2 } }, 4397.5, 4412.5, 20.5, 24, 24)
	scatter({ { "PalmSmall", 3 }, { "FernR", 5 }, { "GrassR", 6 } }, 4377.5, 4385, -27, 29, 63)
	scatter({ { "PalmSmall", 2 }, { "FernR", 4 }, { "GrassR", 5 } }, 4427.5, 4435, -19, 27, 63)
	for _, s in { { 4388, 22, 1.2 }, { 4417, 21, 1 }, { 4396, 4.5, 1.1 } } do
		put("RubblePile", CFrame.new(s[1], F, s[2]) * CFrame.Angles(0, rng:NextNumber(0, 6.28), 0), s[3])
	end
	-- fallen stone at the foot of the slide
	put("RubblePile", CFrame.new(4472, 3, -47) * CFrame.Angles(0, 0.7, 0), 1.2)
	put("RubblePile", CFrame.new(4493, 3, -45) * CFrame.Angles(0, 3.9, 0), 1.1)
	scatter({ { "GrassR", 5 }, { "FernR", 2 } }, 4456.5, 4461.5, -8, 14, 36)
	scatter({ { "GrassR", 4 }, { "FernR", 2 } }, 4471, 4481, 7, 17, 36)
	scatter({ { "GrassR", 3 }, { "FernR", 1 } }, 4477, 4487, -23, -19.5, 24)
	-- (no tree inside the hall: a TreeA's canopy starts at about terrace height and fills the view up there)
	return made .. " props placed, " .. dropped .. " had nowhere to stand"
end

return B
