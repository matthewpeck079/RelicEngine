-- PISTOL (client): the CZ 75 B.
--   Aim: RMB / L2 (the shoulder camera's aim)   Fire: LMB / R2   Reload: R / Y (Triangle)
--   Draw / holster: 1 / D-pad left (touch: GUN). Aiming, shooting or reloading also draws it.
--   Once it's out it stays out, held down at the low ready like a cop, until you holster it (or grab a ledge).
--   With the gun out your back stays to the camera and you move at a walk (the camera script reads GunState).
--   Firing without aiming fires from the hip: the gun comes up to chest height, no zoom, wide spread.
-- Like Uncharted 3 / 4: aimed shots go exactly where the reticle's dot is, and recoil kicks the DOT (it bounces inside
-- the reticle and settles back) instead of jerking the camera. Hits show a small X over the enemy; it turns orange on
-- a kill, and a headshot kill gets an orange burst.
--   While hanging from a ledge you can aim and shoot one-handed with the free hand.
-- The server owns ammo and hits; this script predicts locally so it feels instant, plays every effect, and sets the
-- character attributes the Locomotion script poses the arms from:
--   GunState (0 holstered, 1 low ready, 2 aiming)  AimDir  GunHand  ShotAt  ReloadAt  ReloadDur  ReloadEmpty
-- (other players' state arrives as NetGunState / NetAimDir; their ShotAt / ReloadAt are set here from the effects).
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local ContextActionService = game:GetService("ContextActionService")
local UserInputService = game:GetService("UserInputService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local TweenService = game:GetService("TweenService")

local Weapons = ReplicatedStorage:WaitForChild("Weapons")
local WeaponConfig = require(Weapons:WaitForChild("WeaponConfig"))
local Config = WeaponConfig.forWeapon("CZ75")
local Registry = require(Weapons:WaitForChild("Registry"))
local FX = require(Weapons:WaitForChild("FX"))
local Event = Net.event("Pistol")
local player = Players.LocalPlayer
local camScript = script.Parent:WaitForChild("ShoulderCamera")
local TB = require(script.Parent:WaitForChild("TouchButtons"))

local currentSlot, weaponId = 1, "CZ75"
local ammo, reserve = Config.MagSize + 1, Config.Reserve
local inFlight = 0
local reloadUntil = 0
local lastShot, lastAction, hipUntil = 0, -100, 0
local bloom = 0
local state = 0
local drawn = false
local sentState, sentDir, sentAt = -1, Vector3.zero, 0
local shotSerial = 0
-- the reticle dot: where the gun is really pointing, in degrees off the camera's centre (x right, y up), on a spring
local dotX, dotY, dotVX, dotVY = 0, 0, 0, 0
local DOT_W = 15 -- spring speed: how fast the dot settles back after a kick
local DOT_MAX = 3.2 -- degrees: it never leaves the reticle
local reloadToken = 0
local triggerHeld = false
local lastBlind = 0
local rng = Random.new()

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Exclude

---------------------------------------------------------------- HUD
local gui = Instance.new("ScreenGui")
gui.Name = "PistolHUD"
gui.ResetOnSpawn = false
gui.IgnoreGuiInset = true
gui.DisplayOrder = 6
gui.Parent = player:WaitForChild("PlayerGui")

-- The UNCHARTED 1 HUD (StarterPlayerScripts.UnchartedHUD) owns the ammo plate, grenades and damage feedback.
-- This script only publishes what it knows, as attributes another client script can read without coupling:
--   Ammo, Reserve, WeaponName, Grenades, Reloading (on this script)
local publishedAmmo, publishedReserve, publishedName, publishedReload = -1, -1, "", false
local function publish()
	local reloading = os.clock() < reloadUntil
	if publishedAmmo ~= ammo then
		publishedAmmo = ammo
		script:SetAttribute("Ammo", ammo)
	end
	if publishedReserve ~= reserve then
		publishedReserve = reserve
		script:SetAttribute("Reserve", reserve)
	end
	local label = string.format("%d  %s", currentSlot, Config.Name)
	if publishedName ~= label then
		publishedName = label
		script:SetAttribute("WeaponName", label)
	end
	if publishedReload ~= reloading then
		publishedReload = reloading
		script:SetAttribute("Reloading", reloading)
	end
end
if script:GetAttribute("Grenades") == nil then
	script:SetAttribute("Grenades", 0) -- grenades arrive with the Mk-NDI system; the HUD reads this
end
local function publishNow()
	publishedAmmo, publishedReserve, publishedName, publishedReload = -2, -2, "", false
	publish()
end
-- hit markers: a small X over whoever you hit; orange when it kills, an orange burst for a headshot kill
local markers = {}
local ORANGE = Color3.fromRGB(255, 146, 38)
local function makeMarker(kind)
	local m = Instance.new("Frame")
	m.AnchorPoint = Vector2.new(0.5, 0.5)
	m.Size = UDim2.fromOffset(40, 40)
	m.BackgroundTransparency = 1
	local bars = {}
	local n = if kind == "burst" then 8 else 4
	for i = 1, n do
		local ang = (i - 1) * (360 / n) + (if kind == "burst" then 0 else 45)
		local r = math.rad(ang)
		local b = Instance.new("Frame")
		b.AnchorPoint = Vector2.new(0.5, 0.5)
		b.Size = if kind == "burst" then UDim2.fromOffset(9, 2) else UDim2.fromOffset(8, 2)
		local dist = if kind == "burst" then 11 else 7
		b.Position = UDim2.new(0.5, math.cos(r) * dist, 0.5, math.sin(r) * dist)
		b.Rotation = ang
		b.BorderSizePixel = 0
		b.BackgroundColor3 = if kind == "hit" then Color3.new(1, 1, 1) else ORANGE
		local s = Instance.new("UIStroke")
		s.Color = Color3.new(0, 0, 0)
		s.Transparency = 0.6
		s.Parent = b
		b.Parent = m
		table.insert(bars, b)
	end
	m.Parent = gui
	return m, bars
end
local function showHit(headshot, killed, pos)
	if typeof(pos) ~= "Vector3" then
		return
	end
	local kind = if killed and headshot then "burst" elseif killed then "kill" else "hit"
	local m, bars = makeMarker(kind)
	table.insert(markers, { frame = m, bars = bars, pos = pos, born = os.clock(), life = if killed then 0.75 else 0.4 })
	if kind == "burst" then
		-- the inner X as well
		local m2, bars2 = makeMarker("kill")
		table.insert(markers, { frame = m2, bars = bars2, pos = pos, born = os.clock(), life = 0.75 })
	end
end
local function updateMarkers()
	local cam = workspace.CurrentCamera
	local now = os.clock()
	for i = #markers, 1, -1 do
		local mk = markers[i]
		local t = (now - mk.born) / mk.life
		if t >= 1 then
			mk.frame:Destroy()
			table.remove(markers, i)
		else
			local sp, on = cam:WorldToViewportPoint(mk.pos)
			mk.frame.Visible = on
			mk.frame.Position = UDim2.fromOffset(sp.X, sp.Y)
			local pop = 1 + 0.35 * math.max(0, 1 - t * 6) -- a quick pop as it appears
			mk.frame.Size = UDim2.fromOffset(40 * pop, 40 * pop)
			local fade = math.clamp((t - 0.55) / 0.45, 0, 1)
			for _, b in mk.bars do
				b.BackgroundTransparency = fade
			end
		end
	end
end

---------------------------------------------------------------- helpers
local function charParts()
	local char = player.Character
	local hum = char and char:FindFirstChildOfClass("Humanoid")
	local head = char and char:FindFirstChild("Head")
	return char, hum, head
end

local function gunOf(char)
	local _, model = Registry.equipped(char)
	return model
end

-- where a slung long gun sits on the back (must match the server's Long Sling)
local LONG_SLING = CFrame.new(-0.396, 0.276, 0.778) * CFrame.Angles(math.rad(90), 0, math.rad(38))

local function weaponModels(char)
	local list = {}
	for _, c in ipairs(char:GetChildren()) do
		if c:IsA("Model") then
			local frame = c:FindFirstChild("Frame")
			if frame and frame:FindFirstChild("GunWeld") then
				table.insert(list, c)
			end
		end
	end
	return list
end

-- every gun the character carries: the active one goes to the hand, the rest stay holstered / slung
local function placeGunModel(char, gun, inHand, handName)
	local frame = gun:FindFirstChild("Frame")
	local w = frame and frame:FindFirstChild("GunWeld")
	if not w then
		return
	end
	if inHand then
		local hand = char:FindFirstChild(handName .. "Hand")
		if hand and w.Part0 ~= hand then
			w.Part0 = hand
			w.C0 = Config.HandGrip
			w.C1 = frame.Grip.CFrame
		elseif hand and w.Part0 == hand then
			w.C0 = Config.HandGrip
		end
	else
		local slot = gun:GetAttribute("Slot")
		if slot == nil then
			slot = Registry.get(gun:GetAttribute("WeaponId")).Slot
		end
		if slot == "LongGun" then
			local torso = char:FindFirstChild("UpperTorso")
			if torso and w.Part0 ~= torso then
				w.Part0 = torso
				w.C0 = LONG_SLING
				w.C1 = frame.HolsterPoint.CFrame
			end
		else
			local leg = char:FindFirstChild("RightUpperLeg")
			if leg and w.Part0 ~= leg then
				local cfg = WeaponConfig.forWeapon(gun:GetAttribute("WeaponId") or "CZ75")
				w.Part0 = leg
				w.C0 = cfg.HolsterGrip(leg)
				w.C1 = frame.HolsterPoint.CFrame
			end
		end
	end
end

local function placeGuns(char, inHand, handName)
	local active = char:GetAttribute(Attr.Weapon)
	for _, gun in ipairs(weaponModels(char)) do
		local isActive = gun:GetAttribute("WeaponId") == active
		placeGunModel(char, gun, isActive and inHand, handName)
	end
end

-- what the reticle is on (no spread)
local function aimPoint(char)
	local cam = workspace.CurrentCamera
	local cf = cam.CFrame
	rayParams.FilterDescendantsInstances = { char, workspace:FindFirstChild("LocalDebris") }
	local hit = workspace:Raycast(cf.Position, cf.LookVector * Config.Range, rayParams)
	return if hit then hit.Position else cf.Position + cf.LookVector * Config.Range
end

local function climbingNoAim(char)
	return char:GetAttribute(Attr.Climbing) == true and char:GetAttribute(Attr.HangAim) ~= true
end

---------------------------------------------------------------- reload
local function reloadFX(char, gun, empty, dur)
	reloadToken += 1
	local token = reloadToken
	local function alive()
		return gun.Parent and char.Parent
	end
	FX.sound(Config.Sounds.Reload, gun:FindFirstChild("Frame"), 0.8, 1.15, 90)
	local held
	task.delay(dur * 0.16, function()
		if alive() then FX.magOut(gun) end
	end)
	task.delay(dur * 0.36, function()
		if alive() then held = FX.magInHand(gun, char:FindFirstChild("LeftHand")) end
	end)
	task.delay(dur * 0.62, function()
		if held then held:Destroy() end
		if alive() then FX.magIn(gun) end
	end)
	if empty then
		task.delay(dur * 0.84, function()
			if alive() then
				FX.slideForward(gun)
				FX.sound(Config.Sounds.Slide, gun:FindFirstChild("Frame"), 0.7, 1.1, 60)
			end
		end)
	end
	task.delay(dur + 0.05, function()
		if held and held.Parent then held:Destroy() end
		if alive() then FX.magIn(gun) end
	end)
end

local function reload()
	local char, hum = charParts()
	local gun = gunOf(char)
	local now = os.clock()
	if not (gun and hum) or hum.Health <= 0 or now < reloadUntil or reserve <= 0 or ammo >= Config.MagSize + 1 or climbingNoAim(char) or char:GetAttribute(Attr.Climbing) then
		return
	end
	local empty = ammo == 0
	local dur = if empty then Config.ReloadEmptyTime else Config.ReloadTime
	drawn = true
	reloadUntil = now + dur
	lastAction = now
	char:SetAttribute(Attr.ReloadAt, now)
	char:SetAttribute(Attr.ReloadDur, dur)
	char:SetAttribute(Attr.ReloadEmpty, empty)
	Event:FireServer("reload")
	reloadFX(char, gun, empty, dur)
	local token = reloadToken
	local cfg = Config
	task.delay(dur, function()
		if token == reloadToken and os.clock() >= reloadUntil - 0.01 then
			local cap = if empty then cfg.MagSize else cfg.MagSize + 1
			local take = math.min(reserve, cap - ammo)
			ammo += take
			reserve -= take
		end
	end)
end

---------------------------------------------------------------- firing
local function fire()
	local char, hum, head = charParts()
	local gun = gunOf(char)
	local now = os.clock()
	if not (gun and hum and head) or hum.Health <= 0 or climbingNoAim(char) or hum.Sit then
		return
	end
	if now - lastShot < Config.FireInterval or now < reloadUntil then
		return
	end
	local aimed = state == 2 and camScript:GetAttribute(Attr.AimInput) == true
	drawn = true
	if state == 0 then
		-- holstered: draw first, the shot goes off once the gun is up
		hipUntil = now + Config.HipFireHold
		lastAction = now
		task.delay(0.16, function()
			if os.clock() - lastShot >= Config.FireInterval then
				fire()
			end
		end)
		return
	end
	if not aimed then
		hipUntil = now + Config.HipFireHold
	end
	if ammo <= 0 then
		FX.sound(Config.Sounds.Dry, gun:FindFirstChild("Frame"), 0.6, nil, 40)
		lastShot = now
		if reserve > 0 then
			reload()
		end
		return
	end
	ammo -= 1
	inFlight += 1
	lastShot, lastAction = now, now
	-- the shot: from the reticle with this shot's spread, then from the muzzle to whatever that ray is on
	local v = char:FindFirstChild("HumanoidRootPart") and char.HumanoidRootPart.AssemblyLinearVelocity or Vector3.zero
	-- aimed: straight down the dot (only walking adds a little wobble). From the hip: a wide random cone.
	local spread = if aimed then Vector3.new(v.X, 0, v.Z).Magnitude * Config.SpreadMoving * 1.6 else Config.SpreadHip + bloom * 1.25
	bloom = math.min(bloom + Config.SpreadPerShot * 1.15, Config.SpreadMax)
	local cam = workspace.CurrentCamera.CFrame
	if aimed then
		cam = cam * CFrame.Angles(0, -math.rad(dotX), 0) * CFrame.Angles(math.rad(dotY), 0, 0)
	end
	local a, r = rng:NextNumber(0, math.pi * 2), math.rad(spread) * math.sqrt(rng:NextNumber())
	local look = (cam * CFrame.Angles(math.sin(a) * r, math.cos(a) * r, 0)).LookVector
	rayParams.FilterDescendantsInstances = { char, workspace:FindFirstChild("LocalDebris") }
	local camHit = workspace:Raycast(cam.Position, look * Config.Range, rayParams)
	local target = if camHit then camHit.Position else cam.Position + look * Config.Range
	local muzzle = FX.muzzlePos(gun) or head.Position
	local dir = target - muzzle
	if dir:Dot(look) <= 0 or dir.Magnitude < 0.5 then
		dir = look
	end
	dir = dir.Unit
	local hit = workspace:Raycast(muzzle, dir * Config.Range, rayParams)
	local origin = muzzle
	if char:GetAttribute(Attr.HangAim) == true and hit and (hit.Position - muzzle).Magnitude < 4
		and (not camHit or (camHit.Position - muzzle).Magnitude > (hit.Position - muzzle).Magnitude + 1) then
		-- peeking round cover from a hang: fire along the reticle's line from beside the head
		origin = cam.Position + look * math.max(0, (head.Position - cam.Position):Dot(look))
		dir = look
		hit = workspace:Raycast(origin, dir * Config.Range, rayParams)
	end
	local hitPos = if hit then hit.Position else origin + dir * Config.Range
	-- effects
	FX.flash(gun)
	FX.tracer(muzzle + dir * 0.4, hitPos, gun)
	if hit then
		FX.impact(hit.Position, hit.Normal, hit.Material, hit.Instance)
	end
	FX.casing(gun)
	FX.cycle(gun, ammo == 0)
	FX.report(gun)
	shotSerial += 1
	-- recoil kicks the reticle dot up (and a little sideways); the next shot goes where the dot is
	local peak = math.exp(1) * DOT_W
	dotVY += Config.RecoilPitch * 1.65 * peak
	dotVX += rng:NextNumber(-1, 1) * Config.RecoilYaw * 1.3 * peak
	camScript:SetAttribute(Attr.RecoilImpulse, Vector3.new(math.rad(0.62 * Config.RecoilPitch / 1.9), math.rad(rng:NextNumber(-1, 1) * 0.14 * Config.RecoilYaw / 0.6), shotSerial))
	char:SetAttribute(Attr.ShotAt, now)
	if char:GetAttribute(Attr.InCover) == true and char:GetAttribute(Attr.HipFire) == true and now - lastBlind > 0.7 then
		lastBlind = now
		char:SetAttribute("KitAction", "CoverBlindFire")
	end
	Event:FireServer("fire", origin, dir)
	if ammo == 0 and reserve > 0 then
		task.delay(0.4, reload)
	end
end

---------------------------------------------------------------- input
-- the trigger is read straight from the mouse as well: long guns keep firing while it is held
UserInputService.InputBegan:Connect(function(input)
	if input.UserInputType == Enum.UserInputType.MouseButton1 then
		triggerHeld = true
	end
end)
UserInputService.InputEnded:Connect(function(input)
	if input.UserInputType == Enum.UserInputType.MouseButton1 then
		triggerHeld = false
	end
end)

ContextActionService:BindActionAtPriority("UC_Fire", function(_, inputState)
	if inputState == Enum.UserInputState.Begin then
		triggerHeld = true
		local char = player.Character
		if char and not climbingNoAim(char) then
			fire()
			return Enum.ContextActionResult.Sink
		end
	elseif inputState == Enum.UserInputState.End then
		triggerHeld = false
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.UserInputType.MouseButton1, Enum.KeyCode.ButtonR2)
ContextActionService:BindActionAtPriority("UC_Reload", function(_, inputState)
	if inputState == Enum.UserInputState.Begin then
		reload()
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.KeyCode.R, Enum.KeyCode.ButtonY)
local function toggleDraw()
	local char = player.Character
	if not char or (char:GetAttribute(Attr.Climbing) == true and char:GetAttribute(Attr.HangAim) ~= true) then
		return
	end
	if os.clock() < reloadUntil then
		return -- finish the reload first
	end
	drawn = not drawn
	lastAction = os.clock()
	local gun = gunOf(char)
	local frame = gun and gun:FindFirstChild("Frame")
	if frame then
		FX.sound(Config.Sounds.Slide, frame, 0.25, 0.75, 30) -- leather / metal as it comes out or goes in
	end
end
ContextActionService:BindActionAtPriority("UC_Holster", function(_, inputState)
	if inputState == Enum.UserInputState.Begin then
		toggleDraw()
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.KeyCode.One, Enum.KeyCode.DPadLeft)
-- two-weapon carry: 2 / D-pad right swaps the CZ for the PM-9mm. Each keeps its own magazine and reserve.
ContextActionService:BindActionAtPriority("UC_SwapWeapon", function(_, inputState)
	if inputState == Enum.UserInputState.Begin then
		local char = player.Character
		if char and char:GetAttribute(Attr.Climbing) ~= true and player:GetAttribute(Attr.InCutscene) ~= true then
			Event:FireServer("swap")
		end
	end
	return Enum.ContextActionResult.Pass
end, false, Enum.ContextActionPriority.Medium.Value, Enum.KeyCode.Two, Enum.KeyCode.DPadRight)
TB.add("gun", { label = "GUN", slot = 7, onPress = toggleDraw })
script:GetAttributeChangedSignal("DebugDraw"):Connect(function()
	local v = script:GetAttribute("DebugDraw")
	if v ~= nil then
		script:SetAttribute("DebugDraw", nil)
		drawn = v == true
	end
end)
TB.add("fire", { label = "FIRE", slot = 4, onPress = fire })
TB.add("reload", { label = "RELOAD", slot = 6, onPress = reload })

-- testing hooks
script:GetAttributeChangedSignal("DebugFire"):Connect(function()
	if script:GetAttribute("DebugFire") then
		script:SetAttribute("DebugFire", nil)
		fire()
	end
end)
script:GetAttributeChangedSignal("DebugReload"):Connect(function()
	if script:GetAttribute("DebugReload") then
		script:SetAttribute("DebugReload", nil)
		reload()
	end
end)

---------------------------------------------------------------- server messages
Event.OnClientEvent:Connect(function(kind, a, b, c, d, e, f, g)
	if kind == "slot" then
		currentSlot = math.clamp(tonumber(a) or 1, 1, 2)
		weaponId = if type(b) == "string" then b else "CZ75"
		Config = WeaponConfig.forWeapon(weaponId)
		ammo, reserve = tonumber(c) or 0, tonumber(d) or 0
		inFlight, reloadUntil, bloom, lastShot = 0, 0, 0, 0
		drawn = true
		publishNow()
		return
	elseif kind == "ammo" then
		if type(d) == "number" and d ~= currentSlot then
			return -- a late message for the other slot
		end
		if c == "shot" then
			inFlight = math.max(0, inFlight - 1)
		elseif c == "spawn" then
			inFlight = 0
			reloadUntil = 0
		end
		if os.clock() >= reloadUntil then
			ammo = math.max(0, a - inFlight)
		end
		reserve = b
	elseif kind == "hit" then
		showHit(a, b, c)
	elseif kind == "fx" then
		local shooter = a
		if shooter == player then
			return
		end
		local char = shooter.Character
		local gun = gunOf(char)
		local muzzle = (gun and FX.muzzlePos(gun)) or b
		if gun then
			FX.flash(gun)
			FX.casing(gun)
			FX.cycle(gun, g == true)
			FX.report(gun)
		end
		FX.tracer(muzzle, c, gun)
		if d then
			FX.impact(c, d, e, f)
		end
		if char then
			char:SetAttribute(Attr.ShotAt, os.clock())
		end
	elseif kind == "reload" then
		local who, empty = a, b
		if who == player then
			return
		end
		local char = who.Character
		local gun = gunOf(char)
		if char and gun then
			local dur = if empty then Config.ReloadEmptyTime else Config.ReloadTime
			char:SetAttribute(Attr.ReloadAt, os.clock())
			char:SetAttribute(Attr.ReloadDur, dur)
			char:SetAttribute(Attr.ReloadEmpty, empty)
			reloadFX(char, gun, empty, dur)
		end
	end
end)

player.CharacterAdded:Connect(function()
	triggerHeld = false
	currentSlot, weaponId = 1, "CZ75"
	Config = WeaponConfig.forWeapon("CZ75")
	ammo, reserve, inFlight, reloadUntil, bloom, state, hipUntil, lastAction = Config.MagSize + 1, Config.Reserve, 0, 0, 0, 0, 0, -100
	drawn = false
	sentState = -1
end)

---------------------------------------------------------------- every frame
RunService:BindToRenderStep("PistolClient", Enum.RenderPriority.Camera.Value + 5, function(dt)
	local now = os.clock()
	local char, hum, head = charParts()
	bloom = math.max(0, bloom - Config.SpreadRecover * dt)
	if now - lastShot > 1.2 then
		inFlight = 0
	end
	if char and hum and head and hum.Health > 0 then
		local climbing = char:GetAttribute(Attr.Climbing) == true
		local hangAim = char:GetAttribute(Attr.HangAim) == true
		local aimHeld = camScript:GetAttribute(Attr.AimInput) == true
		local want
		if climbing and not hangAim then
			want = 0
			drawn = false -- grabbing a ledge puts the gun away
		elseif (aimHeld and (not climbing or hangAim)) or now < hipUntil then
			want = 2
			if not climbing then
				drawn = true
			end
		elseif not climbing and (drawn or now < reloadUntil) then
			want = 1
		else
			want = 0
		end
		state = want
		local P = aimPoint(char)
		local dir = (P - head.Position)
		dir = if dir.Magnitude > 0.1 then dir.Unit else workspace.CurrentCamera.CFrame.LookVector
		local hand = if hangAim and climbing then (if char:GetAttribute(Attr.AimSide) == -1 then "Left" else "Right") else "Right"
		char:SetAttribute(Attr.GunState, state)
		char:SetAttribute(Attr.HipFire, state == 2 and not aimHeld)
		char:SetAttribute(Attr.AimDir, dir)
		char:SetAttribute(Attr.GunHand, hand)
		placeGuns(char, state > 0, hand)
		-- long guns are full auto: hold the trigger and keep firing
		if Config.Auto and triggerHeld and state == 2 and not aimHeld then
			fire()
		end
		if state ~= sentState or (state == 2 and now - sentAt > 0.1 and dir:Dot(sentDir) < 0.9985) or (state ~= 0 and now - sentAt > 1) then
			Event:FireServer("state", state, dir)
			sentState, sentDir, sentAt = state, dir, now
		end
		-- HUD signals
		publish()
		TB.show("fire", not climbing or hangAim)
		TB.show("gun", not climbing)
		TB.setActive("gun", drawn)
		TB.show("reload", not climbing and reserve > 0 and ammo < Config.MagSize + 1)
	else
		state = 0
	end
	camScript:SetAttribute(Attr.ReticleBloom, bloom * 9)
	-- the dot: critically damped spring back to the centre, kept inside the reticle
	local ax = -DOT_W * DOT_W * dotX - 2 * DOT_W * dotVX
	local ay = -DOT_W * DOT_W * dotY - 2 * DOT_W * dotVY
	dotVX += ax * dt
	dotVY += ay * dt
	dotX += dotVX * dt
	dotY += dotVY * dt
	local dm = math.sqrt(dotX * dotX + dotY * dotY)
	if dm > DOT_MAX then
		dotX, dotY = dotX / dm * DOT_MAX, dotY / dm * DOT_MAX
		dotVX, dotVY = dotVX * 0.5, dotVY * 0.5
	end
	camScript:SetAttribute(Attr.ReticleDot, Vector2.new(dotX, dotY))
	updateMarkers()
	-- everyone else's gun: in hand while their state says so, otherwise holstered
	for _, p in Players:GetPlayers() do
		if p ~= player and p.Character then
			local ch = p.Character
			local st = ch:GetAttribute(Attr.NetGunState) or 0
			local hangLeft = ch:GetAttribute(Attr.ClimbPose) == "hangaim" and ch:GetAttribute(Attr.ClimbPoseDir) == -1
			placeGuns(ch, st > 0, if hangLeft then "Left" else "Right")
		end
	end
end)
