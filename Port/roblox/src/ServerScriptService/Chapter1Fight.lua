-- CHAPTER 1 FIGHT (server): the pirate assault on the cargo ship.
-- The deck starts empty. Pirates arrive in the speedboats one boat at a time, motoring in slowly from open water and
-- parking alongside the hull. From the boats they shoot up at the deck; any crew still alive five minutes after their
-- boat parks climb the hull, come over the rail and fight from cover on the cargo deck. Clearing every boat's crew
-- opens the bow and the chapter's outro. The ChapterEnd trigger is inert until then.
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ServerStorage = game:GetService("ServerStorage")
local RunService = game:GetService("RunService")
local TweenService = game:GetService("TweenService")
local Debris = game:GetService("Debris")

local Shared = ReplicatedStorage:WaitForChild("Shared")
local Names = require(Shared:WaitForChild("Names"))
local RigJoints = require(Shared:WaitForChild("RigJoints"))
local Attr = Names.Attr

local AMB = workspace:WaitForChild("Ambushed")
local END_TRIGGER = AMB:WaitForChild("Amb_End")
local END_CHAPTER = END_TRIGGER:GetAttribute(Attr.Chapter)
END_TRIGGER:SetAttribute(Attr.Chapter, nil) -- locked until the deck is clear

local FIRE_SOUND = 74125264456927
local TRACER = Color3.fromRGB(255, 214, 150)
local DAMAGE = 5
local SPREAD = 5.5
local PIRATE_HEALTH = 70
local WALK = 9

-- speedboat assault
local APPROACH_TIME = 38   -- seconds for a boat to motor in from open water
local APPROACH_DIST = 320  -- how far out the boats start
local BOAT_STAGGER = 22    -- seconds between boats setting off
local FIRST_BOAT = 3       -- seconds after the fight starts before the first boat sets off
local PARK_TIME = 300      -- five minutes alongside before the crew boards
local DECK_Y = 16.6
local SHIP_CENTRE = Vector3.new(2, 0, -3000)
-- the deck rectangle the boarders climb onto (x along the ship, z across it)
local DECK_MIN, DECK_MAX = Vector2.new(-57, -3015.5), Vector2.new(62, -2984.5)
-- cover posts the boarders take once they are over the rail
local POSTS = {
	Vector3.new(52, 16.6, -3006), Vector3.new(46, 16.6, -2994), Vector3.new(40, 16.6, -3006),
	Vector3.new(34, 16.6, -2994), Vector3.new(28, 16.6, -3006), Vector3.new(22, 16.6, -2994),
}

-- ammo dropped by a dead pirate: a small glowing box that hands rounds to the first player who touches it
local function dropAmmo(at: Vector3, amount: number)
	local core = Instance.new("Part")
	core.Name = "AmmoDrop"
	core.Size = Vector3.new(0.9, 0.5, 0.6)
	core.Material = Enum.Material.Metal
	core.Color = Color3.fromRGB(74, 66, 46)
	core.CFrame = CFrame.new(at + Vector3.new(0, 0.6, 0))
	core.Anchored = true
	core.CanCollide = false
	core.Parent = workspace
	local glow = Instance.new("Part")
	glow.Name = "AmmoGlow"
	glow.Shape = Enum.PartType.Ball
	glow.Size = Vector3.new(0.25, 0.25, 0.25)
	glow.Material = Enum.Material.Neon
	glow.Color = Color3.fromRGB(255, 206, 120)
	glow.Anchored = true
	glow.CanCollide = false
	glow.CFrame = core.CFrame * CFrame.new(0, 0.35, 0)
	glow.Parent = core
	local light = Instance.new("PointLight")
	light.Brightness = 2
	light.Range = 9
	light.Color = Color3.fromRGB(255, 200, 120)
	light.Parent = glow
	local owner = Instance.new("ObjectValue")
	owner.Name = "ForPlayer"
	owner.Parent = core
	core.Touched:Connect(function(hit)
		if not core.Parent then return end
		local model = hit:FindFirstAncestorOfClass("Model")
		local plr = model and Players:GetPlayerFromCharacter(model)
		if not plr or (owner.Value and owner.Value ~= plr) then return end
		local admin = ServerStorage:FindFirstChild("WeaponsAdmin")
		if admin and admin:IsA("BindableFunction") then
			local ok = admin:Invoke("grant", plr, amount)
			if ok then
				core:Destroy()
			end
		end
	end)
	Debris:AddItem(core, 30)
end

local piratesFolder = workspace:FindFirstChild("Pirates")
if not piratesFolder then
	piratesFolder = Instance.new("Folder")
	piratesFolder.Name = "Pirates"
	piratesFolder.Parent = workspace
end

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Exclude
rayParams.FilterDescendantsInstances = { piratesFolder }

local template: Model? = nil
local animateTemplate: LocalScript? = nil

local function buildTemplate(): Model
	local desc = Instance.new("HumanoidDescription")
	desc.HeadColor = Color3.fromRGB(176, 128, 92)
	desc.TorsoColor = Color3.fromRGB(54, 62, 52)
	desc.LeftArmColor = Color3.fromRGB(176, 128, 92)
	desc.RightArmColor = Color3.fromRGB(176, 128, 92)
	desc.LeftLegColor = Color3.fromRGB(48, 44, 38)
	desc.RightLegColor = Color3.fromRGB(48, 44, 38)
	local model = Players:CreateHumanoidModelFromDescription(desc, Enum.HumanoidRigType.R15)
	model.Name = "PirateRig"
	for _, c in ipairs(model:GetChildren()) do
		if c:IsA("Accessory") or c:IsA("Clothing") or c:IsA("Shirt") or c:IsA("Pants") then
			c:Destroy()
		end
	end
	local head = model:FindFirstChild("Head") :: BasePart?
	local hand = model:FindFirstChild("RightHand") :: BasePart?
	if head then
		local bandana = Instance.new("Part")
		bandana.Name = "Bandana"
		bandana.Size = Vector3.new(1.36, 0.4, 1.36)
		bandana.Color = Color3.fromRGB(96, 36, 30)
		bandana.Material = Enum.Material.Fabric
		bandana.CanCollide, bandana.CanQuery, bandana.CanTouch = false, false, false
		bandana.Massless = true
		bandana.CFrame = head.CFrame * CFrame.new(0, 0.42, 0.02)
		local w = Instance.new("WeldConstraint")
		w.Part0 = head
		w.Part1 = bandana
		w.Parent = bandana
		bandana.Parent = model
	end
	if hand then
		local gun = Instance.new("Part")
		gun.Name = "Pistol"
		gun.Size = Vector3.new(0.28, 0.28, 1.1)
		gun.Color = Color3.fromRGB(32, 32, 34)
		gun.Material = Enum.Material.Metal
		gun.CanCollide, gun.CanQuery, gun.CanTouch = false, false, false
		gun.Massless = true
		gun.CFrame = hand.CFrame * CFrame.new(0, -0.35, -0.45) * CFrame.Angles(math.rad(90), 0, 0)
		local w = Instance.new("WeldConstraint")
		w.Part0 = hand
		w.Part1 = gun
		w.Parent = gun
		gun.Parent = model
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	if hum then
		hum.MaxHealth = PIRATE_HEALTH
		hum.Health = PIRATE_HEALTH
		hum.WalkSpeed = WALK
		hum.BreakJointsOnDeath = true
		hum.DisplayDistanceType = Enum.HumanoidDisplayDistanceType.None
		hum.AutoRotate = true
	end
	RigJoints.toMotor6D(model)
	model:SetAttribute("KitAnimator", true)
	return model
end

-- one template, made on the server as soon as a player is around to supply the default Animate script
local function ensureTemplate()
	if template then return end
	template = buildTemplate()
	for _, p in ipairs(Players:GetPlayers()) do
		local ch = p.Character
		local anim = ch and ch:FindFirstChild("Animate")
		if anim and anim:IsA("LocalScript") then
			animateTemplate = anim
			break
		end
	end
	template.Parent = ServerStorage
end

local function dressPirate(model: Model, index: number)
	local bc = model:FindFirstChildOfClass("BodyColors")
	if not bc then
		bc = Instance.new("BodyColors")
		bc.Parent = model
	end
	local shirt = Color3.fromRGB(54 + (index % 3) * 12, 62, 52)
	local skin = Color3.fromRGB(160 + (index % 4) * 8, 116 + (index % 3) * 6, 82)
	bc.HeadColor3 = skin
	bc.LeftArmColor3 = skin
	bc.RightArmColor3 = skin
	bc.TorsoColor3 = shirt
	bc.LeftLegColor3 = Color3.fromRGB(48, 44, 38)
	bc.RightLegColor3 = Color3.fromRGB(45, 41, 36)
end

type Pirate = {
	model: Model,
	hum: Humanoid,
	root: BasePart,
	head: BasePart,
	post: Vector3,
	state: string,
	nextPeek: number,
	peekAt: number,
	peekSide: number,
	nextShot: number,
	alive: boolean,
	mode: string?,
	boat: any?,
	slot: Vector3?,
	hipOffset: number?,
	burstEnd: number?,
}

local pirates: { Pirate } = {}
local activePlayer: Player? = nil
local wave = 0
local fighting = false
local finished = false
local lastHitAt: { [Humanoid]: number } = {}

local function playerCharacter(): (Player?, Model?, Humanoid?, BasePart?)
	local p = activePlayer
	if not p then return nil end
	local ch = p.Character
	local hum = ch and ch:FindFirstChildOfClass("Humanoid")
	local root = ch and ch:FindFirstChild("HumanoidRootPart")
	if hum and root and hum.Health > 0 then
		return p, ch, hum, root
	end
	return p
end

local function clearPrompt()
	local p = activePlayer
	local ch = p and p.Character
	if ch then
		if ch:GetAttribute(Attr.Prompt) == "GET TO THE BOW" then
			ch:SetAttribute(Attr.Prompt, nil)
			ch:SetAttribute(Attr.PromptKey, nil)
		end
	end
end

local function spawnPirate(spawnPos: Vector3, post: Vector3, index: number)
	ensureTemplate()
	if not template then return end
	local model = template:Clone()
	dressPirate(model, index)
	model.Name = "Pirate"
	model.Parent = piratesFolder
	for _, d in ipairs(model:GetDescendants()) do
		if d:IsA("BasePart") then
			d.Anchored = false
		end
	end
	model:PivotTo(CFrame.lookAt(spawnPos, Vector3.new(spawnPos.X - 6, spawnPos.Y, spawnPos.Z)))
	if animateTemplate then
		local a = animateTemplate:Clone()
		a.Parent = model
	end
	local hum = model:FindFirstChildOfClass("Humanoid")
	local root = model:FindFirstChild("HumanoidRootPart")
	local head = model:FindFirstChild("Head")
	if not (hum and root and head) then
		model:Destroy()
		return
	end
	hum.WalkSpeed = WALK
	hum.MaxHealth = PIRATE_HEALTH
	hum.Health = PIRATE_HEALTH
	model.PrimaryPart = root
	local pirate: Pirate = {
		model = model,
		hum = hum,
		root = root :: BasePart,
		head = head :: BasePart,
		post = post,
		state = "hold",
		nextPeek = os.clock() + 1.2 + index * 0.4,
		peekAt = 0,
		peekSide = if index % 2 == 0 then 1 else -1,
		nextShot = 0,
		alive = true,
	}
	hum.Died:Connect(function()
		for _, d in ipairs(model:GetDescendants()) do
			if d:IsA("BasePart") then d.Anchored = false end
		end
		pirate.alive = false
		pirate.model:SetAttribute("Dead", true)
		local at = root.Position
		task.delay(0.7, function()
			dropAmmo(at, 10)
		end)
		task.delay(5, function()
			if pirate.model.Parent then pirate.model:Destroy() end
		end)
	end)
	table.insert(pirates, pirate)
	return pirate
end

local function shoot(pirate: Pirate)
	local p, ch, hum, target = playerCharacter()
	if not (p and ch and hum and target) then return end
	if p:GetAttribute(Attr.InCutscene) == true then return end
	local now = os.clock()
	if now < pirate.nextShot then return end
	pirate.nextShot = now + 0.42
	pirate.model:SetAttribute("Shots", (pirate.model:GetAttribute("Shots") or 0) + 1)
	local origin = pirate.head.Position
	local aim = target.Position + Vector3.new(0, 0.3, 0)
	local dir = (aim - origin)
	if dir.Magnitude < 4 then return end
	dir = dir.Unit
	-- a cone of fire, so cover and distance matter
	local yaw = math.rad((math.random() - 0.5) * 2 * SPREAD)
	local pitch = math.rad((math.random() - 0.5) * 2 * SPREAD * 0.7)
	dir = (CFrame.Angles(0, yaw, 0) * CFrame.Angles(pitch, 0, 0) * dir).Unit
	rayParams.FilterDescendantsInstances = { piratesFolder, workspace:FindFirstChild("LocalDebris") }
	local hit = workspace:Raycast(origin, dir * 300, rayParams)
	local stop = if hit then hit.Position else origin + dir * 300
	-- tracer
	local len = (stop - origin).Magnitude
	local tracer = Instance.new("Part")
	tracer.Name = "EnemyTracer"
	tracer.Anchored = true
	tracer.CanCollide, tracer.CanQuery, tracer.CanTouch = false, false, false
	tracer.Material = Enum.Material.Neon
	tracer.Color = TRACER
	tracer.Transparency = 0.25
	tracer.Size = Vector3.new(0.08, 0.08, len)
	tracer.CFrame = CFrame.lookAt(origin + (stop - origin) * 0.5, stop)
	tracer.Parent = workspace
	Debris:AddItem(tracer, 0.06)
	-- muzzle flash
	local flash = Instance.new("Part")
	flash.Shape = Enum.PartType.Ball
	flash.Anchored = true
	flash.CanCollide, flash.CanQuery, flash.CanTouch = false, false, false
	flash.Material = Enum.Material.Neon
	flash.Color = Color3.fromRGB(255, 214, 140)
	flash.Size = Vector3.new(0.45, 0.45, 0.45)
	flash.CFrame = CFrame.new(origin)
	flash.Parent = workspace
	Debris:AddItem(flash, 0.05)
	if not flash:FindFirstChildOfClass("PointLight") then
		local l = Instance.new("PointLight")
		l.Brightness = 3
		l.Range = 10
		l.Color = Color3.fromRGB(255, 200, 120)
		l.Parent = flash
	end
	local s = Instance.new("Sound")
	s.SoundId = "rbxassetid://" .. FIRE_SOUND
	s.Volume = 0.55
	s.RollOffMaxDistance = 140
	s.RollOffMode = Enum.RollOffMode.InverseTapered
	s.Parent = pirate.head
	s:Play()
	Debris:AddItem(s, 1.5)
	if hit and ch then
		local model = hit.Instance:FindFirstAncestorOfClass("Model")
		if model == ch and p:GetAttribute(Attr.InCutscene) ~= true then
			hum:TakeDamage(DAMAGE)
		end
	end
end

local function updatePirate(pirate: Pirate, now: number)
	if not pirate.alive or not pirate.model.Parent then return end
	local p, ch, hum, target = playerCharacter()
	if not (p and target) then
		pirate.hum:MoveTo(pirate.post)
		return
	end
	local playerRoot = target.Position
	local myRoot = pirate.root.Position
	local dist = (playerRoot - myRoot).Magnitude
	local inCutscene = p:GetAttribute(Attr.InCutscene) == true

	if inCutscene then
		pirate.hum:MoveTo(pirate.post)
		return
	end

	local state = pirate.state
	if pirate.model:GetAttribute("State") ~= state then
		pirate.model:SetAttribute("State", state)
	end
	if state == "spawn" then
		pirate.hum:MoveTo(pirate.post)
		if (myRoot - pirate.post).Magnitude < 3.5 then
			pirate.state = "hold"
			pirate.nextPeek = now + 1.2 + math.random() * 1.4
		end
		return
	end

	if state == "hold" then
		-- face the player, wait for the next peek; if they hang too far back, press forward
		pirate.hum:MoveTo(pirate.post)
		if (myRoot - pirate.post).Magnitude < 3.5 then
			pirate.root.CFrame = CFrame.lookAt(pirate.root.Position, Vector3.new(playerRoot.X, pirate.root.Position.Y, playerRoot.Z))
		end
		if dist > 52 then
			local close = playerRoot + (myRoot - playerRoot).Unit * 24
			pirate.state = "press"
			pirate.peekAt = now
			pirate.hum:MoveTo(close)
		elseif now >= pirate.nextPeek then
			local side = if playerRoot.Z > pirate.post.Z then 1 else -1
			pirate.peekSide = side
			pirate.state = "peek"
			pirate.peekAt = now
			pirate.hum:MoveTo(pirate.post + Vector3.new(0, 0, side * 2.6))
		end
		return
	end

	if state == "press" then
		if dist <= 30 or now - pirate.peekAt > 5 then
			pirate.state = "hold"
			pirate.nextPeek = now + 0.8
		else
			local close = playerRoot + (myRoot - playerRoot).Unit * 22
			pirate.hum:MoveTo(close)
		end
		return
	end

	if state == "peek" then
		local elapsed = now - pirate.peekAt
		pirate.root.CFrame = CFrame.lookAt(pirate.root.Position, Vector3.new(playerRoot.X, pirate.root.Position.Y, playerRoot.Z))
		if elapsed > 0.55 then
			-- only fire with a clear line to the player
			local dir = (playerRoot + Vector3.new(0, 0.4, 0) - pirate.head.Position).Unit
			rayParams.FilterDescendantsInstances = { piratesFolder, workspace:FindFirstChild("LocalDebris") }
			local los = workspace:Raycast(pirate.head.Position, dir * 300, rayParams)
			pirate.model:SetAttribute("LOS", if los then los.Instance:GetFullName() else "none")
			if los and ch and los.Instance:IsDescendantOf(ch) then
				shoot(pirate)
			end
		end
		if elapsed > 1.9 then
			pirate.state = "hold"
			pirate.hum:MoveTo(pirate.post)
			pirate.nextPeek = now + 1.8 + math.random() * 1.8
		end
	end
end

local function aliveCount(): number
	local n = 0
	for _, pr in ipairs(pirates) do
		if pr.alive and pr.model.Parent then n += 1 end
	end
	return n
end

-- ===== the speedboats =====
type Boat = {
	model: Model,
	park: CFrame,
	travel: CFrame,
	slots: { Vector3 },
	state: string,
	launchAt: number,
	t0: number,
	parkedAt: number,
	seed: number,
	wake: ParticleEmitter?,
}
local boats: { Boat } = {}
local launched = 0
local takenPosts: { [number]: boolean } = {}

local function hiddenCF(b: Boat): CFrame
	return b.travel * CFrame.new(0, -400, 0)
end

do
	local folder = AMB:WaitForChild("PirateBoats")
	local list = folder:GetChildren()
	table.sort(list, function(a, b) return a.Name < b.Name end)
	for i, m in ipairs(list) do
		if m:IsA("Model") then
			local park = m:GetPivot()
			-- crew stand where the placeholder raider figures were; hide the figures
			local slots = {}
			for _, d in ipairs(m:GetDescendants()) do
				if d:IsA("BasePart") and d.Name == "Raider" then
					local lp = park:PointToObjectSpace(d.Position)
					table.insert(slots, Vector3.new(lp.X, lp.Y - d.Size.Y / 2, lp.Z))
					d.Transparency = 1
					d.CanCollide, d.CanQuery, d.CanTouch = false, false, false
				end
			end
			if #slots == 0 then
				slots = { Vector3.new(3.3, 0.5, -0.7), Vector3.new(-2.4, 0.5, 0.9) }
			end
			-- the boat's bow is its local -X; it comes in bow-first from open water straight out from the ship
			local flat = Vector3.new(park.X - SHIP_CENTRE.X, 0, park.Z - SHIP_CENTRE.Z)
			local away = if flat.Magnitude > 1 then flat.Unit else Vector3.new(1, 0, 0)
			local startPos = park.Position + away * APPROACH_DIST
			local travel = CFrame.lookAt(startPos, park.Position) * CFrame.Angles(0, -math.pi / 2, 0)
			-- a foam wake off the outboard while she is under way
			local wake: ParticleEmitter? = nil
			local hull = m:FindFirstChild("Hull", true)
			if hull and hull:IsA("BasePart") then
				local att = Instance.new("Attachment")
				att.Name = "WakeAttachment"
				att.WorldPosition = park * Vector3.new(8.8, 0.1, 0)
				att.Parent = hull
				local pe = Instance.new("ParticleEmitter")
				pe.Name = "Wake"
				pe.Color = ColorSequence.new(Color3.fromRGB(240, 246, 248))
				pe.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 1.2), NumberSequenceKeypoint.new(1, 5) })
				pe.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.25), NumberSequenceKeypoint.new(1, 1) })
				pe.Lifetime = NumberRange.new(1.4, 2.4)
				pe.Speed = NumberRange.new(1.5, 4)
				pe.SpreadAngle = Vector2.new(35, 35)
				pe.Rate = 45
				pe.EmissionDirection = Enum.NormalId.Top
				pe.Enabled = false
				pe.Parent = att
				wake = pe
			end
			local b: Boat = {
				model = m, park = park, travel = travel, slots = slots, state = "stashed",
				launchAt = math.huge, t0 = 0, parkedAt = 0, seed = i * 1.7, wake = wake,
			}
			table.insert(boats, b)
			m:PivotTo(hiddenCF(b)) -- out of sight until the assault starts
		end
	end
end

local function nearestFreePost(from: Vector3): Vector3
	local best, bestD = nil, math.huge
	for i, p in ipairs(POSTS) do
		local d = (p - from).Magnitude
		if not takenPosts[i] and d < bestD then best, bestD = i, d end
	end
	if best then
		takenPosts[best] = true
		return POSTS[best]
	end
	local p = POSTS[math.random(1, #POSTS)]
	return p + Vector3.new(math.random(-3, 3), 0, 0)
end

local function launchBoat(b: Boat, now: number)
	b.state = "approach"
	b.t0 = now
	b.model:PivotTo(b.travel)
	if b.wake then b.wake.Enabled = true end
	launched += 1
	script:SetAttribute("BoatsLaunched", launched)
	for i, slot in ipairs(b.slots) do
		local feet = b.travel * slot
		local pr = spawnPirate(feet + Vector3.new(0, 3, 0), POSTS[1], i)
		if pr then
			pr.mode = "boat"
			pr.boat = b
			pr.slot = slot
			pr.hipOffset = pr.hum.HipHeight + pr.root.Size.Y / 2
			pr.nextPeek = now + 2 + math.random() * 2
			pr.burstEnd = 0
			pr.root.Anchored = true
		end
	end
end

-- crew still alive when the five minutes are up go up the hull and over the rail
local function boardPirate(pr: Pirate)
	pr.mode = "board"
	task.spawn(function()
		local start = pr.root.Position
		local edge = Vector3.new(math.clamp(start.X, DECK_MIN.X, DECK_MAX.X), 0, math.clamp(start.Z, DECK_MIN.Y, DECK_MAX.Y))
		local out = Vector3.new(start.X - edge.X, 0, start.Z - edge.Z)
		out = if out.Magnitude > 0.1 then out.Unit else Vector3.new(start.X - SHIP_CENTRE.X, 0, start.Z - SHIP_CENTRE.Z).Unit
		local base = edge + out * 1.4 + Vector3.new(0, start.Y, 0)
		local top = edge + out * 1.4 + Vector3.new(0, DECK_Y + 1.2, 0)
		local over = edge - out * 3 + Vector3.new(0, DECK_Y, 0)
		local faceHull = -out
		local legs = {
			{ CFrame.lookAt(base, base + faceHull), 1.3 },
			{ CFrame.lookAt(top, top + faceHull), 2.8 },
			{ CFrame.lookAt(over, over + faceHull), 0.8 },
		}
		for _, leg in ipairs(legs) do
			if not pr.alive or not pr.model.Parent then return end
			local tw = TweenService:Create(pr.root, TweenInfo.new(leg[2], Enum.EasingStyle.Sine, Enum.EasingDirection.InOut), { CFrame = leg[1] })
			tw:Play()
			tw.Completed:Wait()
		end
		if not pr.alive or not pr.model.Parent then return end
		pr.root.Anchored = false
		pr.post = nearestFreePost(over)
		pr.mode = "deck"
		pr.state = "hold"
		pr.nextPeek = os.clock() + 1
	end)
end

local function updateBoat(b: Boat, now: number)
	if b.state == "stashed" then
		if now >= b.launchAt then launchBoat(b, now) end
		return
	end
	if b.state == "approach" then
		local t = math.clamp((now - b.t0) / APPROACH_TIME, 0, 1)
		local e = 1 - (1 - t) * (1 - t) -- eases off the throttle coming alongside
		local pos = b.travel.Position:Lerp(b.park.Position, e)
		local turn = math.clamp((t - 0.7) / 0.3, 0, 1)
		local rot = (b.travel - b.travel.Position):Lerp(b.park - b.park.Position, turn * turn * (3 - 2 * turn))
		local bob = math.sin(now * 2.2 + b.seed) * 0.22 * (1 - t * 0.6)
		local pitch = CFrame.Angles(0, 0, math.rad(-3 * (1 - t))) -- bow lifted while under power
		b.model:PivotTo(CFrame.new(pos + Vector3.new(0, bob, 0)) * rot * pitch)
		if t >= 1 then
			b.state = "parked"
			b.parkedAt = now
			if b.wake then b.wake.Enabled = false end
		end
	elseif b.state == "parked" then
		b.model:PivotTo(b.park * CFrame.new(0, math.sin(now * 1.3 + b.seed) * 0.08, 0))
		if now - b.parkedAt >= PARK_TIME then
			b.state = "boarded"
			for _, pr in ipairs(pirates) do
				if pr.boat == b and pr.mode == "boat" and pr.alive then boardPirate(pr) end
			end
		end
	end
end

-- crew aboard a boat: ride it in, then stand and shoot up at the deck in short bursts whenever they can see the player
local function updateBoatPirate(pr: Pirate, now: number)
	if not pr.alive or not pr.model.Parent then return end
	local b = pr.boat :: Boat
	local bcf = b.model:GetPivot()
	local pos = (bcf * (pr.slot :: Vector3)) + Vector3.new(0, pr.hipOffset or 3, 0)
	local p, ch, hum, target = playerCharacter()
	local face = pos - bcf.RightVector
	if b.state ~= "approach" and target then
		face = Vector3.new(target.Position.X, pos.Y, target.Position.Z)
	end
	pr.root.CFrame = CFrame.lookAt(pos, face)
	if b.state == "approach" or not (p and ch and target) then return end
	if p:GetAttribute(Attr.InCutscene) == true then return end
	if now < (pr.burstEnd or 0) then
		local dir = (target.Position + Vector3.new(0, 0.4, 0) - pr.head.Position).Unit
		rayParams.FilterDescendantsInstances = { piratesFolder, workspace:FindFirstChild("LocalDebris") }
		local los = workspace:Raycast(pr.head.Position, dir * 300, rayParams)
		if los and los.Instance:IsDescendantOf(ch) then
			shoot(pr)
		end
	elseif now >= pr.nextPeek then
		pr.burstEnd = now + 1.3
		pr.nextPeek = now + 1.3 + 2.4 + math.random() * 2.2
	end
end

-- the hull takes the hit: fire and smoke off the port bow, and the deck jumps
local function hullBreachFX()
	local at = Vector3.new(46, 10, -3012)
	local fire = Instance.new("Part")
	fire.Name = "BreachFire"
	fire.Shape = Enum.PartType.Ball
	fire.Anchored = true
	fire.CanCollide, fire.CanQuery, fire.CanTouch = false, false, false
	fire.Material = Enum.Material.Neon
	fire.Color = Color3.fromRGB(255, 130, 40)
	fire.Size = Vector3.new(3, 3, 3)
	fire.CFrame = CFrame.new(at)
	fire.Parent = workspace
	local flames = Instance.new("ParticleEmitter")
	flames.Color = ColorSequence.new({ ColorSequenceKeypoint.new(0, Color3.fromRGB(255, 220, 140)), ColorSequenceKeypoint.new(1, Color3.fromRGB(180, 50, 10)) })
	flames.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 3), NumberSequenceKeypoint.new(1, 8) })
	flames.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.1), NumberSequenceKeypoint.new(1, 1) })
	flames.Lifetime = NumberRange.new(0.4, 0.9)
	flames.Speed = NumberRange.new(4, 12)
	flames.SpreadAngle = Vector2.new(60, 60)
	flames.Rate = 46
	flames.Parent = fire
	local smoke = Instance.new("ParticleEmitter")
	smoke.Color = ColorSequence.new(Color3.fromRGB(34, 32, 30))
	smoke.Size = NumberSequence.new({ NumberSequenceKeypoint.new(0, 4), NumberSequenceKeypoint.new(1, 24) })
	smoke.Transparency = NumberSequence.new({ NumberSequenceKeypoint.new(0, 0.25), NumberSequenceKeypoint.new(1, 1) })
	smoke.Lifetime = NumberRange.new(3, 6)
	smoke.Speed = NumberRange.new(7, 16)
	smoke.SpreadAngle = Vector2.new(40, 40)
	smoke.Rate = 16
	smoke.Parent = fire
	local light = Instance.new("PointLight")
	light.Color = Color3.fromRGB(255, 140, 60)
	light.Brightness = 4
	light.Range = 40
	light.Parent = fire
end

local function beginEscape(p: Player)
	-- the seaplane motors alongside the bow; the pontoon is the thing to jump for
	local folder = AMB:FindFirstChild("HogWild")
	local plane = folder and (folder:FindFirstChild("HogWild") or folder:FindFirstChildWhichIsA("Model"))
	if plane then
		plane:PivotTo(CFrame.new(99, 6.5, -3000) * plane:GetPivot().Rotation)
	end
	local planeEnd = AMB:FindFirstChild("PlaneEnd")
	if planeEnd then
		planeEnd:SetAttribute(Attr.Chapter, 1)
	end
	-- respawn at the bow checkpoint if the jump falls short
	local events = ServerStorage:FindFirstChild("CourseEvents")
	local setCp = events and events:FindFirstChild("SetCheckpoint")
	if setCp and setCp:IsA("BindableEvent") then
		setCp:Fire(p, 3)
	end
	hullBreachFX()
	local ch = p.Character
	if ch then
		ch:SetAttribute(Attr.Prompt, "JUMP TO THE SEAPLANE")
		ch:SetAttribute(Attr.PromptKey, "W")
	end
	local Net = require(Shared:WaitForChild("Net"))
	Net.event("Story"):FireClient(p, "Quake", 1.4)
	Net.event("Story"):FireClient(p, "Bark", "ch1_jump")

	-- the Pacific is not swimmable: fall past the bow and you go under; Checkpoints brings you back at CP3
	task.spawn(function()
		while finished and activePlayer do
			task.wait(0.15)
			local player = activePlayer
			local char = player and player.Character
			local root = char and char:FindFirstChild("HumanoidRootPart")
			local hum = char and char:FindFirstChildOfClass("Humanoid")
			if root and hum and hum.Health > 0 and root.Position.Y < 1.2 and root.Position.X > 70 then
				hum.Health = 0
				break
			end
		end
	end)
end

local function finishFight()
	if finished then return end
	finished = true
	fighting = false
	for _, b in ipairs(boats) do
		if b.state == "stashed" or b.state == "approach" then
			b.state = "done"
			b.model:PivotTo(b.park)
			if b.wake then b.wake.Enabled = false end
		end
	end
	local p = activePlayer
	if p then
		beginEscape(p)
	end
end

local function beginFight(player: Player)
	if fighting or finished then return end
	activePlayer = player
	fighting = true
	local now = os.clock()
	for i, b in ipairs(boats) do
		if b.state == "stashed" then b.launchAt = now + FIRST_BOAT + (i - 1) * BOAT_STAGGER end
	end
end

-- watch the player: the fight starts a couple of seconds after the intro hands control back at checkpoint 1
local function watchPlayer(p: Player)
	task.spawn(function()
		while p.Parent and not fighting and not finished do
			task.wait(0.5)
			local ch = p.Character
			local hum = ch and ch:FindFirstChildOfClass("Humanoid")
			local root = ch and ch:FindFirstChild("HumanoidRootPart")
			local cp = p:GetAttribute(Attr.Checkpoint)
			local onShip = root and math.abs(root.Position.Z + 3000) < 90 and math.abs(root.Position.X) < 130
			if onShip and type(cp) == "number" and cp > 1 then
				-- continuing (or respawning) past the first checkpoint means the deck is already clear
				activePlayer = p
				finishFight()
				break
			end
			if cp == 1 and hum and hum.Health > 0 and p:GetAttribute(Attr.InCutscene) ~= true then
				task.wait(2)
				if not fighting and not finished then
					beginFight(p)
				end
				break
			end
		end
	end)
end

for _, p in ipairs(Players:GetPlayers()) do watchPlayer(p) end
Players.PlayerAdded:Connect(watchPlayer)

RunService.Heartbeat:Connect(function()
	if not fighting then return end
	local now = os.clock()
	for _, b in ipairs(boats) do
		updateBoat(b, now)
	end
	for _, pr in ipairs(pirates) do
		if pr.mode == "boat" then
			updateBoatPirate(pr, now)
		elseif pr.mode ~= "board" then
			updatePirate(pr, now)
		end
	end
	local p, ch, hum = playerCharacter()
	if not p or not hum then
		return
	end
	if launched >= #boats and aliveCount() == 0 then
		finishFight()
	end
end)

-- dev hooks (set these on the script in Play)
script:GetAttributeChangedSignal("ForceStart"):Connect(function()
	if script:GetAttribute("ForceStart") == true then
		script:SetAttribute("ForceStart", nil)
		local p = Players:GetPlayers()[1]
		if p then beginFight(p) end
	end
end)
script:GetAttributeChangedSignal("BoardNow"):Connect(function()
	if script:GetAttribute("BoardNow") == true then
		script:SetAttribute("BoardNow", nil)
		for _, b in ipairs(boats) do
			if b.state == "parked" then b.parkedAt = -math.huge end
		end
	end
end)
script:GetAttributeChangedSignal("KillAll"):Connect(function()
	if script:GetAttribute("KillAll") == true then
		script:SetAttribute("KillAll", nil)
		for _, pr in ipairs(pirates) do
			if pr.alive then pr.hum.Health = 0 end
		end
	end
end)
script:GetAttributeChangedSignal("ResetFight"):Connect(function()
	if script:GetAttribute("ResetFight") == true then
		script:SetAttribute("ResetFight", nil)
		for _, pr in ipairs(pirates) do
			pr.model:Destroy()
		end
		table.clear(pirates)
		table.clear(takenPosts)
		launched = 0
		for _, b in ipairs(boats) do
			b.state = "stashed"
			b.launchAt = math.huge
			if b.wake then b.wake.Enabled = false end
			b.model:PivotTo(hiddenCF(b))
		end
		wave, fighting, finished = 0, false, false
		END_TRIGGER:SetAttribute(Attr.Chapter, nil)
	end
end)
