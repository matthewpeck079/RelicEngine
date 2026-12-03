--!strict
-- CHAPTER 2 JUNGLE (server): Uncharted 1's "The Search for El Dorado" interactive ruins, puzzles, and Sully companion.
--   1. Sully (Victor Sullivan) accompanies Nate through Chapter 2 in his layered red guayabera shirt, khakis & cigar.
--   2. Pre-Incan 3-Column Clearing: push the perched boulder off the opposite stone structure to smash the hollow
--      ground below and reveal the sunken stone stairs.
--   3. Spanish Conquistador Morion Helmet: examine the rusted tin morion helmet in the hall ("Looks like the Spanish
--      got here before he did").
--   4. Explosive Powder Barrel & Bridge Column: shoot (or trigger) the red barrel across the gap to topple the stone
--      column into a bridge.
--   5. Chain-Operated Door & Wooden Cart: pull the chain; Sully holds it open while Nate pushes the wooden cart under
--      the door (and the cart splinters as Sully ducks through).
--   6. Oil Brazier Statue & Hanging Lantern: Sully lights the ancient oil brazier with his cigar match, igniting the
--      hanging ceiling lantern; shooting/triggering the lantern drops an ember that burns away the blocked passage.
--   7. Four-Symbol Tile Puzzle: activate 1. Square Cog -> 2. Human Figure -> 3. Spider -> 4. Angry Face in order.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local TweenService = game:GetService("TweenService")
local RunService = game:GetService("RunService")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local Net = require(Shared:WaitForChild("Net"))
local Attr = Names.Attr
local storyEv = Net.event("Story")
local pistolEv = Net.event("Pistol")

local JUNGLE = workspace:WaitForChild("Jungle")
local ROUTE = JUNGLE:WaitForChild("Route")
local U1 = ROUTE:WaitForChild("U1Opening")

local function playBark(plr: Player?, id: string)
	if plr and plr.Parent then
		storyEv:FireClient(plr, "Bark", id)
	else
		for _, p in ipairs(Players:GetPlayers()) do
			storyEv:FireClient(p, "Bark", id)
		end
	end
end

-- 1. SULLY COMPANION RIG (4-layer Blender-style build: L1_Skin, L2_Clothing, L3_Gear, L4_Detail)
local sully: Model? = nil
local function buildSully(): Model
	local old = U1:FindFirstChild("SullyCompanion")
	if old then old:Destroy() end
	local desc = Instance.new("HumanoidDescription")
	desc.HeadColor = Color3.fromRGB(196, 152, 118)
	desc.TorsoColor = Color3.fromRGB(148, 52, 46)
	desc.LeftArmColor = Color3.fromRGB(196, 152, 118)
	desc.RightArmColor = Color3.fromRGB(196, 152, 118)
	desc.LeftLegColor = Color3.fromRGB(168, 150, 118)
	desc.RightLegColor = Color3.fromRGB(168, 150, 118)
	local m = Players:CreateHumanoidModelFromDescription(desc, Enum.HumanoidRigType.R15)
	m.Name = "SullyCompanion"
	for _, c in ipairs(m:GetChildren()) do
		if c:IsA("Accessory") or c:IsA("Clothing") or c:IsA("Shirt") or c:IsA("Pants") then
			c:Destroy()
		end
	end
	local hum = m:FindFirstChildOfClass("Humanoid")
	if hum then
		hum.DisplayDistanceType = Enum.HumanoidDisplayDistanceType.None
		hum.WalkSpeed = 14
		hum.MaxHealth = 1000
		hum.Health = 1000
	end
	local layers = {}
	for _, lname in ipairs({ "L1_Skin", "L2_Clothing", "L3_Gear", "L4_Detail" }) do
		local f = Instance.new("Folder")
		f.Name = lname
		f.Parent = m
		layers[lname] = f
	end
	local function put(layer: string, parent: BasePart?, name: string, size: Vector3, offset: CFrame, color: Color3, mat: Enum.Material)
		if not parent then return end
		local p = Instance.new("Part")
		p.Name = name
		p.Size = size
		p.CFrame = parent.CFrame * offset
		p.Color = color
		p.Material = mat
		p.Anchored = false
		p.CanCollide, p.CanQuery, p.CanTouch = false, false, false
		p.Massless = true
		p:SetAttribute("BlenderLayer", layer)
		p.Parent = layers[layer]
		local w = Instance.new("WeldConstraint")
		w.Part0 = parent
		w.Part1 = p
		w.Parent = p
	end
	local head = m:FindFirstChild("Head") :: BasePart?
	local upper = m:FindFirstChild("UpperTorso") :: BasePart?
	local lower = m:FindFirstChild("LowerTorso") :: BasePart?
	local rua = m:FindFirstChild("RightUpperArm") :: BasePart?
	local lua = m:FindFirstChild("LeftUpperArm") :: BasePart?
	local rll = m:FindFirstChild("RightLowerLeg") :: BasePart?
	local lll = m:FindFirstChild("LeftLowerLeg") :: BasePart?
	local SHIRT = Color3.fromRGB(148, 52, 46)
	local PATTERN = Color3.fromRGB(184, 158, 126)
	local KHAKI = Color3.fromRGB(168, 150, 118)
	local HAIR = Color3.fromRGB(142, 138, 132)
	local LEATHER = Color3.fromRGB(64, 46, 32)
	put("L1_Skin", head, "Jaw", Vector3.new(0.92, 0.26, 0.84), CFrame.new(0, -0.4, -0.02), Color3.fromRGB(196, 152, 118), Enum.Material.SmoothPlastic)
	put("L2_Clothing", upper, "Guayabera_Torso", Vector3.new(2.12, 1.62, 1.12), CFrame.new(0, 0.08, 0), SHIRT, Enum.Material.Fabric)
	put("L2_Clothing", upper, "Guayabera_StripeL", Vector3.new(0.18, 1.56, 1.14), CFrame.new(-0.48, 0.08, 0), PATTERN, Enum.Material.Fabric)
	put("L2_Clothing", upper, "Guayabera_StripeR", Vector3.new(0.18, 1.56, 1.14), CFrame.new(0.48, 0.08, 0), PATTERN, Enum.Material.Fabric)
	put("L2_Clothing", upper, "Collar", Vector3.new(1.15, 0.22, 1.05), CFrame.new(0, 0.88, 0.04), SHIRT, Enum.Material.Fabric)
	put("L2_Clothing", rua, "Sleeve_R", Vector3.new(1.06, 0.78, 1.06), CFrame.new(0, 0.22, 0), SHIRT, Enum.Material.Fabric)
	put("L2_Clothing", lua, "Sleeve_L", Vector3.new(1.06, 0.78, 1.06), CFrame.new(0, 0.22, 0), SHIRT, Enum.Material.Fabric)
	put("L2_Clothing", lower, "Khaki_Waist", Vector3.new(2.06, 0.44, 1.06), CFrame.new(0, -0.05, 0), KHAKI, Enum.Material.Fabric)
	put("L2_Clothing", rll, "Cuff_R", Vector3.new(0.84, 0.24, 0.84), CFrame.new(0, -0.68, 0), KHAKI, Enum.Material.Fabric)
	put("L2_Clothing", lll, "Cuff_L", Vector3.new(0.84, 0.24, 0.84), CFrame.new(0, -0.68, 0), KHAKI, Enum.Material.Fabric)
	put("L3_Gear", lower, "Belt", Vector3.new(2.12, 0.24, 1.12), CFrame.new(0, 0.26, 0), LEATHER, Enum.Material.Leather)
	put("L3_Gear", lower, "Holster", Vector3.new(0.32, 0.72, 0.44), CFrame.new(1.05, -0.05, 0.05), LEATHER, Enum.Material.Leather)
	put("L3_Gear", lua, "Watch", Vector3.new(0.82, 0.14, 0.82), CFrame.new(0, -0.85, 0), Color3.fromRGB(186, 156, 82), Enum.Material.Metal)
	put("L4_Detail", head, "Hair_Top", Vector3.new(1.16, 0.32, 1.18), CFrame.new(0, 0.52, 0.04), HAIR, Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Hair_Back", Vector3.new(1.14, 0.68, 0.32), CFrame.new(0, 0.12, 0.48), HAIR, Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Moustache", Vector3.new(0.56, 0.14, 0.14), CFrame.new(0, -0.18, -0.6), HAIR, Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "Cigar", Vector3.new(0.09, 0.09, 0.42), CFrame.new(0.18, -0.26, -0.76) * CFrame.Angles(math.rad(10), math.rad(-15), 0), Color3.fromRGB(92, 58, 34), Enum.Material.SmoothPlastic)
	put("L4_Detail", head, "CigarEmber", Vector3.new(0.09, 0.09, 0.06), CFrame.new(0.23, -0.28, -0.97), Color3.fromRGB(255, 110, 36), Enum.Material.Neon)
	m:SetAttribute("BlenderLayers", true)
	m:SetAttribute("LayerModel", "Sully_Layered")
	m:PivotTo(CFrame.lookAt(Vector3.new(3979, 5.2, 6.2), Vector3.new(4010, 5.2, 5)))
	m.Parent = U1
	return m
end
sully = buildSully()

-- Sully paces along the jungle trail with the player in Chapter 2
task.spawn(function()
	while true do
		task.wait(0.8)
		if sully and sully.Parent then
			local hum = sully:FindFirstChildOfClass("Humanoid")
			local root = sully:FindFirstChild("HumanoidRootPart") :: BasePart?
			if hum and root then
				for _, plr in ipairs(Players:GetPlayers()) do
					local cp = tonumber(plr:GetAttribute(Attr.Checkpoint)) or 0
					local ch = plr.Character
					local pRoot = ch and ch:FindFirstChild("HumanoidRootPart") :: BasePart?
					if cp >= 101 and cp < 200 and pRoot then
						local d = (pRoot.Position - root.Position).Magnitude
						if d > 110 and pRoot.Position.Y < 10 then
							sully:PivotTo(CFrame.new(pRoot.Position + Vector3.new(-5, 0.5, 3), pRoot.Position))
						elseif d > 12 and pRoot.Position.Y < 9 then
							hum:MoveTo(pRoot.Position + Vector3.new(-4.5, 0, 2.5))
						end
						break
					end
				end
			end
		end
	end
end)

local function makePrompt(parent: Instance, action: string, object: string, dist: number, fn: (Player) -> ())
	local old = parent:FindFirstChildOfClass("ProximityPrompt")
	if old then old:Destroy() end
	local pp = Instance.new("ProximityPrompt")
	pp.ActionText = action
	pp.ObjectText = object
	pp.KeyboardKeyCode = Enum.KeyCode.E
	pp.GamepadKeyCode = Enum.KeyCode.ButtonX
	pp.MaxActivationDistance = dist
	pp.RequiresLineOfSight = false
	pp.HoldDuration = 0
	pp.Parent = parent
	pp.Triggered:Connect(function(plr)
		pp.Enabled = false
		fn(plr)
	end)
	return pp
end

-- 2. BOULDER PUZZLE (Push down the boulder -> smashes HollowGroundSlab, reveals sunken stairs)
local boulderModel = U1:FindFirstChild("PuzzleBoulder") :: Model?
local bCore = boulderModel and boulderModel:FindFirstChild("BoulderCore") :: BasePart?
local hollowSlab = U1:FindFirstChild("HollowGroundSlab") :: BasePart?
local boulderDone = false
if bCore then
	makePrompt(bCore, "Push Boulder", "Cracked Ground Below", 10, function(plr)
		if boulderDone then return end
		boulderDone = true
		script:SetAttribute("BoulderPushed", true)
		TweenService:Create(bCore, TweenInfo.new(0.75, Enum.EasingStyle.Quad, Enum.EasingDirection.In), {
			CFrame = CFrame.new(4306, 3.4, -1.5) * CFrame.Angles(math.rad(160), 0, math.rad(110))
		}):Play()
		task.delay(0.72, function()
			if hollowSlab then
				hollowSlab.Transparency = 1
				hollowSlab.CanCollide = false
			end
			for _, cname in ipairs({ "HollowCrack1", "HollowCrack2" }) do
				local c = U1:FindFirstChild(cname) :: BasePart?
				if c then c.Transparency = 1; c.CanCollide = false end
			end
			playBark(plr, "ch2_boulder")
		end)
	end)
end

-- 3. SPANISH CONQUISTADOR MORION HELMET
local helmetModel = U1:FindFirstChild("SpanishMorionHelmet") :: Model?
local hPed = helmetModel and helmetModel:FindFirstChild("Pedestal") :: BasePart?
if hPed then
	makePrompt(hPed, "Examine Helmet", "16th Century Spanish Morion", 9, function(plr)
		script:SetAttribute("HelmetExamined", true)
		playBark(plr, "ch2_helmet")
	end)
end

-- 4. EXPLOSIVE BARREL & BRIDGE COLUMN (triggered by ProximityPrompt OR gunfire hit)
local barrelModel = U1:FindFirstChild("ExplosiveBarrel_Bridge") :: Model?
local bBody = barrelModel and barrelModel:FindFirstChild("BarrelBody") :: BasePart?
local tipCol = U1:FindFirstChild("BridgeTipColumn") :: BasePart?
local barrelBlown = false
local function blowBarrel(plr: Player?)
	if barrelBlown then return end
	barrelBlown = true
	script:SetAttribute("BarrelBlown", true)
	if barrelModel then
		for _, p in ipairs(barrelModel:GetDescendants()) do
			if p:IsA("BasePart") then p.Transparency = 1; p.CanCollide = false end
		end
	end
	if tipCol then
		TweenService:Create(tipCol, TweenInfo.new(0.85, Enum.EasingStyle.Bounce, Enum.EasingDirection.Out), {
			CFrame = CFrame.new(4364, 3.8, 1.5) * CFrame.Angles(math.rad(88), 0, math.rad(90))
		}):Play()
	end
	playBark(plr, "ch2_barrel")
end
if bBody then
	makePrompt(bBody, "Detonate Barrel", "Powder Keg & Cracked Pillar", 26, blowBarrel)
	bBody:GetAttributeChangedSignal("ShotBy"):Connect(function()
		blowBarrel(nil)
	end)
end

-- 5. CHAIN MECHANISM & WOODEN CART
local chainMech = U1:FindFirstChild("ChainMechanism") :: BasePart?
local cartModel = U1:FindFirstChild("WoodenCart") :: Model?
local cartBed = cartModel and cartModel:FindFirstChild("CartBed") :: BasePart?
if chainMech then
	makePrompt(chainMech, "Pull Chain", "Counterweighted Door", 9, function(plr)
		script:SetAttribute("ChainPulled", true)
		if sully and sully.Parent then
			sully:PivotTo(CFrame.lookAt(Vector3.new(4370.5, 4.8, -4.2), Vector3.new(4371, 4.8, -5.8)))
		end
		playBark(plr, "ch2_chain")
	end)
end
if cartBed then
	makePrompt(cartBed, "Push Cart Under Door", "Wooden Cart", 10, function(plr)
		script:SetAttribute("CartJammed", true)
		TweenService:Create(cartBed, TweenInfo.new(0.7, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), {
			CFrame = CFrame.new(4381, 4.1, -3.5)
		}):Play()
		playBark(plr, "ch2_cart")
	end)
end

-- 6. OIL BRAZIER STATUE & HANGING CEILING LANTERN
local brazierModel = U1:FindFirstChild("IncanBrazier") :: Model?
local bzCoal = brazierModel and brazierModel:FindFirstChild("BrazierCoal") :: BasePart?
local hangLantern = U1:FindFirstChild("HangingCeilingLantern") :: BasePart?
local lanternDropped = false
local function dropLantern(plr: Player?)
	if lanternDropped then return end
	lanternDropped = true
	script:SetAttribute("LanternDropped", true)
	if hangLantern then
		TweenService:Create(hangLantern, TweenInfo.new(0.6, Enum.EasingStyle.Quad, Enum.EasingDirection.In), {
			CFrame = CFrame.new(4399, 4.0, -7.5)
		}):Play()
	end
	playBark(plr, "ch2_lantern")
end
if bzCoal then
	makePrompt(bzCoal, "Light Brazier", "Incan Oil Lamp", 9, function(plr)
		script:SetAttribute("BrazierLit", true)
		bzCoal.Color = Color3.fromRGB(255, 140, 42)
		bzCoal.Material = Enum.Material.Neon
		local fire = Instance.new("Fire")
		fire.Size = 4
		fire.Heat = 6
		fire.Parent = bzCoal
		if hangLantern then
			hangLantern.Material = Enum.Material.Neon
			hangLantern.Color = Color3.fromRGB(255, 176, 68)
		end
		playBark(plr, "ch2_brazier")
	end)
end
if hangLantern then
	makePrompt(hangLantern, "Drop Burning Lantern", "Suspended Oil Lamp", 24, dropLantern)
	hangLantern:GetAttributeChangedSignal("ShotBy"):Connect(function()
		dropLantern(nil)
	end)
end

-- 7. FOUR-SYMBOL TILE PUZZLE (1. Square Cog -> 2. Human Figure -> 3. Spider -> 4. Angry Face)
local symbolStep = 0
for _, sname in ipairs({ "Symbol1_SquareCog", "Symbol2_HumanFigure", "Symbol3_Spider", "Symbol4_AngryFace" }) do
	local tile = U1:FindFirstChild(sname) :: BasePart?
	if tile then
		local order = tonumber(tile:GetAttribute("PuzzleOrder")) or 1
		local title = tostring(tile:GetAttribute("SymbolTitle") or sname)
		local pp: ProximityPrompt
		pp = makePrompt(tile, "Push Symbol Tile", title, 9, function(plr)
			if order == symbolStep + 1 then
				symbolStep = order
				script:SetAttribute("SymbolStep", symbolStep)
				TweenService:Create(tile, TweenInfo.new(0.35, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), {
					CFrame = tile.CFrame * CFrame.new(0.35, 0, 0)
				}):Play()
				if symbolStep == 1 then
					playBark(plr, "ch2_symbol1")
				elseif symbolStep == 4 then
					script:SetAttribute("SymbolsSolved", true)
					playBark(plr, "ch2_symbol4")
				end
			else
				pp.Enabled = true
				playBark(plr, "ch2_symbol_wrong")
			end
		end)
	end
end

local P2 = ROUTE:WaitForChild("U1Underground")

-- Also make ChainDoor_Slab rise when ChainMechanism is pulled, and RottenTouchwoodBarrier burn when HangingCeilingLantern drops!
local chainSlab = P2:FindFirstChild("ChainDoor_Slab") :: BasePart?
if chainMech and chainSlab then
	script:GetAttributeChangedSignal("ChainPulled"):Connect(function()
		TweenService:Create(chainSlab, TweenInfo.new(0.8, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), {
			CFrame = CFrame.new(4378, 12.2, 0)
		}):Play()
	end)
end
local touchwood = P2:FindFirstChild("RottenTouchwoodBarrier") :: BasePart?
if touchwood then
	script:GetAttributeChangedSignal("LanternDropped"):Connect(function()
		local f = Instance.new("Fire")
		f.Size = 8
		f.Parent = touchwood
		task.delay(0.8, function()
			touchwood.Transparency = 1
			touchwood.CanCollide = false
			f:Destroy()
		end)
	end)
end

-- 8. CHAMBER 2 BARREL & RUBBLE LADDER + SECOND BRAZIER
local barrel2 = P2:FindFirstChild("ExplosiveBarrel_Ladder") :: BasePart?
local rubble2 = P2:FindFirstChild("LadderRubble") :: BasePart?
local b2Done = false
local function blowLadderBarrel(plr: Player?)
	if b2Done then return end
	b2Done = true
	script:SetAttribute("LadderBarrelBlown", true)
	if barrel2 then barrel2.Transparency = 1; barrel2.CanCollide = false end
	if rubble2 then rubble2.Transparency = 1; rubble2.CanCollide = false end
	if sully and sully.Parent then
		sully:PivotTo(CFrame.lookAt(Vector3.new(4436, -6.2, 2), Vector3.new(4440, -6.2, 0)))
	end
	playBark(plr, "ch2_ladder")
end
if barrel2 then
	makePrompt(barrel2, "Detonate Barrel", "Rubble Blocking Sully's Ladder", 24, blowLadderBarrel)
	barrel2:GetAttributeChangedSignal("ShotBy"):Connect(function()
		blowLadderBarrel(nil)
	end)
end
local brazier2 = P2:FindFirstChild("Brazier2_Coal") :: BasePart?
if brazier2 then
	makePrompt(brazier2, "Light Brazier", "Chamber Door Mechanism", 9, function(plr)
		script:SetAttribute("Brazier2Lit", true)
		brazier2.Color = Color3.fromRGB(255, 140, 42)
		brazier2.Material = Enum.Material.Neon
		local f = Instance.new("Fire")
		f.Size = 4
		f.Parent = brazier2
		playBark(plr, "ch2_brazier2")
	end)
end

-- When the 4-Symbol Puzzle is solved, raise the 4 gold columns & slide CircularFloorPlanks open!
script:GetAttributeChangedSignal("SymbolStep"):Connect(function()
	local st = tonumber(script:GetAttribute("SymbolStep")) or 0
	local col = P2:FindFirstChild("RisingColumn" .. st) :: BasePart?
	if col then
		TweenService:Create(col, TweenInfo.new(0.6, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), {
			CFrame = col.CFrame + Vector3.new(0, 4.5, 0)
		}):Play()
	end
	if st == 4 then
		local planks = P2:FindFirstChild("CircularFloorPlanks") :: BasePart?
		if planks then
			TweenService:Create(planks, TweenInfo.new(0.9, Enum.EasingStyle.Quad, Enum.EasingDirection.InOut), {
				CFrame = planks.CFrame + Vector3.new(0, 0, -9.5),
				Transparency = 0.85
			}):Play()
			task.delay(0.8, function()
				planks.CanCollide = false
			end)
		end
	end
end)

-- 9. CHAMBER 4 WATER-CISTERN SLUICE BLOCK & SULLY'S BARREL DOOR + DUAL CHAINS
local waterBlock = P2:FindFirstChild("WaterSluiceBlock") :: BasePart?
local waterStream = P2:FindFirstChild("SluiceWaterStream") :: BasePart?
if waterBlock then
	makePrompt(waterBlock, "Push Stone Block", "Water Cistern Sluice", 9, function(plr)
		script:SetAttribute("SluiceOpened", true)
		TweenService:Create(waterBlock, TweenInfo.new(0.7, Enum.EasingStyle.Quad, Enum.EasingDirection.Out), {
			CFrame = waterBlock.CFrame + Vector3.new(-4.5, 0, 0)
		}):Play()
		if waterStream then waterStream.Transparency = 0.35 end
		playBark(plr, "ch2_sluice")
	end)
end

local barrel3 = P2:FindFirstChild("ExplosiveBarrel_SullyDoor") :: BasePart?
local b3Done = false
local function blowSullyDoor(plr: Player?)
	if b3Done then return end
	b3Done = true
	script:SetAttribute("SullyDoorBlown", true)
	if barrel3 then barrel3.Transparency = 1; barrel3.CanCollide = false end
	if sully and sully.Parent then
		sully:PivotTo(CFrame.lookAt(Vector3.new(4531, -2.5, 3), Vector3.new(4533.5, -2.5, 0)))
	end
	playBark(plr, "ch2_sullydoor")
end
if barrel3 then
	makePrompt(barrel3, "Detonate Barrel", "Unblock Path for Sully", 24, blowSullyDoor)
	barrel3:GetAttributeChangedSignal("ShotBy"):Connect(function()
		blowSullyDoor(nil)
	end)
end

local dualChain = P2:FindFirstChild("DualChainMechanism") :: BasePart?
if dualChain then
	makePrompt(dualChain, "Pull Chains With Sully", "Twin Counterweight Mechanism", 9, function(plr)
		script:SetAttribute("DualChainsPulled", true)
		playBark(plr, "ch2_dualchain")
	end)
end

-- 10. CHAMBER 5 COLLAPSING "CRASH BANDICOOT" WOODEN WALKWAY
local bridgeModel = P2:FindFirstChild("CollapsingWoodenWalkway") :: Model?
local bridgeRunning = false
if bridgeModel then
	local span2 = bridgeModel:FindFirstChild("WalkwaySpan2") :: BasePart?
	if span2 then
		span2.Touched:Connect(function(hit)
			if bridgeRunning then return end
			local ch = hit:FindFirstAncestorOfClass("Model")
			local plr = ch and Players:GetPlayerFromCharacter(ch)
			if not plr then return end
			bridgeRunning = true
			script:SetAttribute("WalkwayCollapsed", true)
			playBark(plr, "ch2_walkway")
			for i = 1, 7 do
				local sp = bridgeModel:FindFirstChild("WalkwaySpan" .. i) :: BasePart?
				if sp then
					local orig = sp.CFrame
					task.delay(i * 0.45, function()
						TweenService:Create(sp, TweenInfo.new(0.45, Enum.EasingStyle.Quad, Enum.EasingDirection.In), {
							CFrame = orig * CFrame.new(0, -14, 0) * CFrame.Angles(math.rad(35), 0, math.rad(15)),
							Transparency = 0.6
						}):Play()
						task.delay(0.4, function()
							sp.CanCollide = false
						end)
						-- Reset after 8 seconds so a retry is always fair
						task.delay(8, function()
							sp.CFrame = orig
							sp.Transparency = 0
							sp.CanCollide = true
							if i == 7 then bridgeRunning = false end
						end)
					end)
				end
			end
		end)
	end
end
