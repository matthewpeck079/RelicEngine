-- PISTOL (server): every character spawns with a CZ 75 B in a thigh holster.
-- The server owns the ammo and the hits. Clients ask:
--   "state", n (0 holstered / 1 in hand / 2 aiming), aimDir   -> mirrored on the character as NetGunState / NetAimDir
--   "fire", muzzle, dir                                        -> checked (rate, ammo, reloading, muzzle near the
--                                                                 shooter), raycast here, damage applied, effects relayed
--   "reload"                                                   -> timed here; the magazine is topped up when it's done
-- and it tells them: "ammo" (to the shooter), "hit" (hit marker to the shooter), "fx" / "reload" (to everyone).
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local ServerStorage = game:GetService("ServerStorage")

local Weapons = ReplicatedStorage:WaitForChild("Weapons")
local Config = require(Weapons:WaitForChild("Config"))
local WeaponConfig = require(Weapons:WaitForChild("WeaponConfig"))
local Event = Net.event("Pistol")
local Registry = require(Weapons:WaitForChild("Registry"))
local WEAPON = Registry.get(Registry.Default)
local template = ServerStorage:WaitForChild("Weapons"):WaitForChild(WEAPON.Template)

local state = {} -- [player] = { ammo, reserve, lastFire, reloadUntil, lastState, stateCount, stateWindow }

local function holsterPart(leg, gunCF)
	-- a leather sleeve over the holstered gun's slide, barrel and trigger guard (the grip stays out to draw by), sized
	-- from the CZ75 mesh in its Frame's space, and a band round the thigh that holds it on. Both stay on the leg when
	-- the gun is drawn.
	local toLeg = gunCF:VectorToObjectSpace(leg.Position - gunCF.Position)
	local inward = if toLeg.X >= 0 then 1 else -1
	local sleeve = Instance.new("Part")
	sleeve.Name = "Holster"
	sleeve.Size = Vector3.new(0.25, 0.44, 0.63)
	sleeve.CFrame = gunCF * CFrame.new(0.03 * inward, 0.1, -0.165) -- thicker on the leg side, so it sits against the thigh
	sleeve.Color = Color3.fromRGB(46, 34, 26)
	local band = Instance.new("Part")
	band.Name = "HolsterStrap"
	band.Size = Vector3.new(0.07, leg.Size.X + 0.03, leg.Size.Z + 0.03)
	local y = leg.CFrame:PointToObjectSpace(sleeve.Position).Y
	band.CFrame = leg.CFrame * CFrame.new(0, y, 0) * CFrame.Angles(0, 0, math.rad(90)) -- part X runs up the leg
	band.Color = Color3.fromRGB(36, 28, 22)
	local ring = Instance.new("SpecialMesh") -- an elliptical ring that follows the thigh, not a square slab
	ring.MeshType = Enum.MeshType.Cylinder
	ring.Parent = band
	for _, p in { sleeve, band } do
		p.Material = Enum.Material.Leather
		p.CanCollide, p.CanQuery, p.CanTouch = false, false, false
		p.Massless = true
		local w = Instance.new("WeldConstraint")
		w.Part0, w.Part1 = leg, p
		w.Parent = p
		p.Parent = leg.Parent
	end
end

-- where a slung long gun sits on the back: behind the upper torso, barrel up, tilted across the shoulder blades
local LONG_SLING = CFrame.new(-0.396, 0.276, 0.778) * CFrame.Angles(math.rad(90), 0, math.rad(38))

local function equipModel(char, id, cfg)
	local W = Registry.get(id)
	local t = ServerStorage.Weapons:FindFirstChild(W.Template)
	if not t then
		return
	end
	local gun = t:Clone()
	for _, p in gun:GetDescendants() do
		if p:IsA("BasePart") then
			p.Anchored = false
		end
	end
	local frame = gun:WaitForChild("Frame")
	local carry
	local w = Instance.new("Weld")
	w.Name = "GunWeld"
	if W.Slot == "LongGun" then
		local torso = char:WaitForChild("UpperTorso", 10)
		if not torso then gun:Destroy() return end
		w.Part0 = torso
		w.C0 = LONG_SLING
	else
		local leg = char:WaitForChild("RightUpperLeg", 10)
		if not leg then gun:Destroy() return end
		w.Part0 = leg
		w.C0 = cfg.HolsterGrip(leg)
		holsterPart(leg, leg.CFrame * w.C0 * frame.HolsterPoint.CFrame:Inverse())
	end
	w.Part1 = frame
	w.C1 = frame.HolsterPoint.CFrame
	w.Parent = frame
	gun:SetAttribute("WeaponId", id)
	gun:SetAttribute("Slot", W.Slot)
	-- put the whole gun where the carry weld will hold it before it goes in (the template sits at the origin)
	gun:PivotTo(w.Part0.CFrame * w.C0 * w.C1:Inverse() * frame.CFrame:Inverse() * gun:GetPivot())
	gun.Parent = char
end

local function equip(plr, char)
	local leg = char:WaitForChild("RightUpperLeg", 10)
	local hum = char:WaitForChild("Humanoid", 10)
	if not (leg and hum) then
		return
	end
	-- clear any earlier copies of the loadout
	for _, id in ipairs(Registry.Loadout) do
		local old = char:FindFirstChild(Registry.get(id).Template)
		if old then old:Destroy() end
	end
	char:SetAttribute(Attr.NetGunState, 0)
	local slots = {}
	for i, id in ipairs(Registry.Loadout) do
		local cfg = WeaponConfig.forWeapon(id)
		slots[i] = { id = id, cfg = cfg, ammo = cfg.MagSize + 1, reserve = cfg.Reserve }
		equipModel(char, id, cfg)
	end
	state[plr] = { slots = slots, slot = 1, lastFire = 0, reloadUntil = 0, stateCount = 0, stateWindow = 0 }
	char:SetAttribute(Attr.Weapon, slots[1].id)
	Event:FireClient(plr, "slot", 1, slots[1].id, slots[1].ammo, slots[1].reserve)
end

local params = RaycastParams.new()
params.FilterType = Enum.RaycastFilterType.Exclude

local function damageFor(part, dmg)
	local n = part.Name
	if n == "Head" or (part.Parent and part.Parent:IsA("Accessory")) then
		return dmg.Head, true
	elseif n == "UpperTorso" or n == "LowerTorso" or n == "HumanoidRootPart" or n == "Torso" then
		return dmg.Body, false
	end
	return dmg.Limb, false
end

local isVec = Net.isVector

Event.OnServerEvent:Connect(function(plr, kind, a, b)
	local st = state[plr]
	local char = plr.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	local head = char and char:FindFirstChild("Head")
	if not (st and hum and head) or hum.Health <= 0 then
		return
	end
	local now = os.clock()
	if kind == "state" then
		-- at most ~20 updates a second
		if not Net.allow(plr, "pistol:state", 0.045) or not Net.isNumber(a, 0, 2) then
			return
		end
		char:SetAttribute(Attr.NetGunState, math.clamp(math.floor(a), 0, 2))
		if isVec(b) and b.Magnitude > 0.5 then
			char:SetAttribute(Attr.NetAimDir, b.Unit)
		end
	elseif kind == "fire" then
		local slot = st.slots[st.slot]
		local cfg = slot.cfg
		if not (isVec(a) and isVec(b)) or b.Magnitude < 0.5 then
			return
		end
		if now - st.lastFire < cfg.FireInterval * 0.8 or now < st.reloadUntil - 0.05 or slot.ammo <= 0 then
			return
		end
		if (a - head.Position).Magnitude > 7 then
			return
		end
		slot.ammo -= 1
		st.lastFire = now
		local dir = b.Unit
		local ignore = { char }
		local fxf = workspace:FindFirstChild("LocalDebris")
		if fxf then table.insert(ignore, fxf) end
		params.FilterDescendantsInstances = ignore
		local hit = workspace:Raycast(a, dir * cfg.Range, params)
		local pos, normal, mat, inst = a + dir * cfg.Range, nil, nil, nil
		if hit then
			pos, normal, mat, inst = hit.Position, hit.Normal, hit.Material.Name, hit.Instance
			if inst and (inst.Name == "BarrelBody" or inst.Name == "HangingCeilingLantern" or inst.Name == "ExplosiveBarrel_Ladder" or inst.Name == "ExplosiveBarrel_SullyDoor") then
				local pp = inst:FindFirstChildOfClass("ProximityPrompt")
				if pp and pp.Enabled then
					inst:SetAttribute("ShotBy", plr.Name)
				end
			end
			local model = inst:FindFirstAncestorOfClass("Model")
			-- an accessory's handle sits in an Accessory inside the character model
			local victim = model and model:FindFirstChildOfClass("Humanoid")
			if not victim and model and model.Parent then
				local m2 = model.Parent:FindFirstAncestorOfClass("Model") or model.Parent
				victim = m2:FindFirstChildOfClass("Humanoid")
				model = if victim then m2 else model
			end
			if victim and model ~= char and victim.Health > 0 then
				local dmg, headshot = damageFor(inst, cfg.Damage)
				victim:TakeDamage(dmg)
				Event:FireClient(plr, "hit", headshot, victim.Health <= 0, hit.Position)
			end
		end
		Event:FireAllClients("fx", plr, a, pos, normal, mat, inst, slot.ammo == 0)
		Event:FireClient(plr, "ammo", slot.ammo, slot.reserve, "shot", st.slot)
	elseif kind == "reload" then
		local slot = st.slots[st.slot]
		local cfg = slot.cfg
		if now < st.reloadUntil or slot.reserve <= 0 or slot.ammo >= cfg.MagSize + 1 then
			return
		end
		local empty = slot.ammo == 0
		local dur = if empty then cfg.ReloadEmptyTime else cfg.ReloadTime
		st.reloadUntil = now + dur
		Event:FireAllClients("reload", plr, empty)
		local mySlot = st.slot
		task.delay(dur, function()
			if state[plr] ~= st or st.slot ~= mySlot then
				return
			end
			local cap = if empty then cfg.MagSize else cfg.MagSize + 1
			local take = math.min(slot.reserve, cap - slot.ammo)
			slot.ammo += take
			slot.reserve -= take
			Event:FireClient(plr, "ammo", slot.ammo, slot.reserve, nil, mySlot)
		end)
	elseif kind == "loadout" then
		-- the pause screen asks for both slots (names included) whenever it opens
		if not Net.allow(plr, "pistol:loadout", 0.2) then
			return
		end
		local list = {}
		for i, slot in st.slots do
			table.insert(list, { id = slot.id, name = slot.cfg.Name, ammo = slot.ammo, reserve = slot.reserve })
		end
		Event:FireClient(plr, "loadout", { slots = list, active = st.slot })
	elseif kind == "swap" then
		if now < st.reloadUntil then
			return
		end
		st.slot = if st.slot == 1 then 2 else 1
		local slot = st.slots[st.slot]
		char:SetAttribute(Attr.Weapon, slot.id)
		char:SetAttribute(Attr.NetGunState, 0)
		Event:FireClient(plr, "slot", st.slot, slot.id, slot.ammo, slot.reserve)
	end
end)

-- admin hook for the dev panel (server only): refill a player's ammo
local admin = game:GetService("ServerStorage"):FindFirstChild("WeaponsAdmin") or Instance.new("BindableFunction")
admin.Name = "WeaponsAdmin"
admin.Parent = game:GetService("ServerStorage")
admin.OnInvoke = function(cmd, plr, amount)
	local st = state[plr]
	if not st then return false end
	if cmd == "refill" then
		for _, slot in st.slots do
			slot.ammo, slot.reserve = slot.cfg.MagSize + 1, slot.cfg.Reserve
		end
		st.reloadUntil = 0
		local s = st.slots[st.slot]
		Event:FireClient(plr, "ammo", s.ammo, s.reserve, "spawn", st.slot)
		return true
	elseif cmd == "grant" then
		-- ammo pickups off dead pirates: rounds go into the active weapon's reserve, capped
		local s = st.slots[st.slot]
		local n = math.clamp(math.floor(tonumber(amount) or 0), 0, 60)
		s.reserve = math.min(s.reserve + n, s.cfg.Reserve * 3)
		Event:FireClient(plr, "ammo", s.ammo, s.reserve, nil, st.slot)
		return true
	end
	return false
end

local function onPlayer(plr)
	plr.CharacterAdded:Connect(function(char)
		equip(plr, char)
	end)
	if plr.Character then
		task.spawn(equip, plr, plr.Character)
	end
end
for _, p in Players:GetPlayers() do
	onPlayer(p)
end
Players.PlayerAdded:Connect(onPlayer)
Players.PlayerRemoving:Connect(function(p)
	state[p] = nil
end)
