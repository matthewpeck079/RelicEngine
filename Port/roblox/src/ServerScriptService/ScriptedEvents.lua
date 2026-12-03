-- SCRIPTED EVENTS (server)
-- How a scripted event works:
--   1. TRIGGER: a part tagged "EventTrigger" with attribute Event = "<module name>". When a player's character is
--      inside its box (and, with RequireGrounded, actually standing on the trigger's model; with RequireClimbing,
--      hanging from a ledge) the event starts.
--      One run at a time; the trigger's attributes show the state: State = Ready / Running / Done, Beat = last beat.
--   2. EVENT: a ModuleScript in this script's Events folder returning
--        { Cooldown = seconds, Run = function(ctx) ... end, Reset = function(ctx) ... end, Idle = function(ctx) ... end }
--      Run is a plain timeline - do a thing, ctx:Wait(0.6), do the next thing - in its own thread.
--      Idle (optional) runs while the event is waiting to be set off (creaks, ambience); loop while ctx:Active().
--   3. CONTEXT (ctx): what a timeline gets to work with
--        ctx.Model / ctx.Trigger / ctx.Players          the trigger's model, the trigger part, who set it off
--        ctx:Wait(t)   ctx:WaitUntil(fn, timeout)        ctx:Beat(name)  (marks progress, shown on the trigger)
--        ctx:Shake(amount, duration, center, radius)    camera shake for everyone near `center`
--        ctx:Dust(position, size, count, opts)          dust burst; opts: rise, life, speed, grit, color, grow
--        ctx:Sound(id, where, opts)                     one-shot or looped 3D sound at a position/part
--        ctx:Tween(instance, time, props)               tween anything (decal transparency, sound volume...)
--        ctx:Detach(part, addVelocity, spin)            break a piece's "Hold" weld and turn it into debris
--        ctx:BreakOff(part, velocity, spin)             same, but sets the velocity outright
--        ctx:Crumble(part, opts)                        smash a piece into smaller fragments (keeps its motion)
--        ctx:Fracture(parts, opts)                      a timed break-up sweeping across a structure
--        ctx:PlayersInside(part)  ctx:Banner(text)
--        ctx:Client(step, arg)   calls <step>(arg) in ReplicatedStorage.ScriptedEvents.Client.<event> on every
--                                client - for visuals each machine runs itself (a whole building toppling)
--        ctx:Emit(emitter, n)    burst an existing particle emitter on every client
--   4. RESET: once a run is over (plus Cooldown) and nobody is inside the trigger, Reset puts the world back,
--      usually by cloning ServerStorage.EventTemplates.<name>. Debris the event made is cleared automatically.
--      A player respawning (e.g. at a checkpoint) also gets finished events reset first, so a retry is fair.
--      Persistent = true: never reset on the cooldown (what happened stays happened); ResetOnRespawn(player)
--      decides whether that player's respawn brings it back (e.g. only players who haven't got past it yet).
-- Building conventions for breakable models: every piece is welded to the structure with a WeldConstraint named
-- "Hold"; sub-parts that should stay with their piece (a sign on a door) use welds named "Attach".
-- Collision groups: "Debris" never collides with "Characters" (every player character is put in that group), so
-- falling junk can't knock anyone off a wall.
local Net = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Net"))
local Attr = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Attr
local Tag = require(game:GetService("ReplicatedStorage"):WaitForChild("Shared"):WaitForChild("Names")).Tag
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local CollectionService = game:GetService("CollectionService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local Debris = game:GetService("Debris")
local PhysicsService = game:GetService("PhysicsService")
local TweenService = game:GetService("TweenService")

local FX = Net.event("EventFX")
local eventsFolder = script:WaitForChild("Events")

local DEBRIS, CHARACTERS = "Debris", "Characters"
for _, g in { DEBRIS, CHARACTERS } do
	if not PhysicsService:IsCollisionGroupRegistered(g) then
		PhysicsService:RegisterCollisionGroup(g)
	end
end
PhysicsService:CollisionGroupSetCollidable(DEBRIS, CHARACTERS, false)

local GRIT = "rbxassetid://86632009930413"
local SMOKE = "rbxasset://textures/particles/smoke_main.dds"
local FRAGMENT_BUDGET = 500
local liveFragments = 0
local rng = Random.new()

local fxRoot = workspace:FindFirstChild("EventFX")
if not fxRoot then
	fxRoot = Instance.new("Folder")
	fxRoot.Name = "EventFX"
	fxRoot.Parent = workspace
end

local runs = {} -- [trigger] = { finishedAt = time, cooldown, persistent }
local pending = {} -- [trigger] = { [player] = true }: respawned while it was running
local idleTokens = {}

local function inside(box, pos)
	local p = box.CFrame:PointToObjectSpace(pos)
	local h = box.Size / 2
	return math.abs(p.X) <= h.X and math.abs(p.Y) <= h.Y and math.abs(p.Z) <= h.Z
end

local rayParams = RaycastParams.new()
rayParams.FilterType = Enum.RaycastFilterType.Include

local function standingOn(char, model)
	local hrp = char:FindFirstChild("HumanoidRootPart")
	if not hrp or not model then
		return false
	end
	rayParams.FilterDescendantsInstances = { model }
	return workspace:Raycast(hrp.Position, Vector3.new(0, -5, 0), rayParams) ~= nil
end

-- climbing poses that mean "hanging from a ledge" (the server sees them through ClimbReplication)
local HANGING = {
	catch = true, hang = true, shimmy = true, corner = true, reachside = true, reachup = true,
	climbup = true, climbdown = true, climbside = true, hangaim = true, struggle = true,
}
local function hanging(char)
	return char ~= nil and HANGING[char:GetAttribute(Attr.ClimbPose) or ""] == true
end

local function playersInside(box)
	local list = {}
	for _, plr in Players:GetPlayers() do
		local char = plr.Character
		local hrp = char and char:FindFirstChild("HumanoidRootPart")
		local hum = char and char:FindFirstChildOfClass("Humanoid")
		if hrp and hum and hum.Health > 0 and inside(box, hrp.Position) then
			table.insert(list, plr)
		end
	end
	return list
end

local function randomUnit()
	return Vector3.new(rng:NextNumber(-1, 1), rng:NextNumber(-1, 1), rng:NextNumber(-1, 1)).Unit
end

-- sub-parts "Attach"-welded to a piece (indexed once per model)
local attachIndex = setmetatable({}, { __mode = "k" })
local function attachedTo(part)
	local model = part:FindFirstAncestorOfClass("Model") or part.Parent
	if not model then
		return {}
	end
	local idx = attachIndex[model]
	if not idx then
		idx = {}
		for _, w in model:GetDescendants() do
			if w:IsA("WeldConstraint") and w.Name == "Attach" and w.Part0 and w.Part1 then
				idx[w.Part1] = idx[w.Part1] or {}
				table.insert(idx[w.Part1], w.Part0)
			end
		end
		attachIndex[model] = idx
	end
	return idx[part] or {}
end

-- splits a box into smaller boxes along its longest side until every piece is under maxSize
local function splitBox(size, cf, maxSize, out, depth)
	local longest = math.max(size.X, size.Y, size.Z)
	if longest <= maxSize or depth > 5 then
		table.insert(out, { size = size, cf = cf })
		return
	end
	local axis = if longest == size.X then Vector3.xAxis elseif longest == size.Y then Vector3.yAxis else Vector3.zAxis
	local L = longest
	local a = L * rng:NextNumber(0.3, 0.7)
	local b = L - a
	local keep = size - axis * L
	splitBox(keep + axis * a, cf * CFrame.new(axis * (-L / 2 + a / 2)), maxSize, out, depth + 1)
	splitBox(keep + axis * b, cf * CFrame.new(axis * (L / 2 - b / 2)), maxSize, out, depth + 1)
end

local function debrisFolder(trigger)
	local name = tostring(trigger:GetAttribute(Attr.Event) or "Event")
	local f = fxRoot:FindFirstChild(name)
	if not f then
		f = Instance.new("Folder")
		f.Name = name
		f.Parent = fxRoot
	end
	return f
end

local function newContext(trigger, players)
	local ctx = { Trigger = trigger, Model = trigger:FindFirstAncestorOfClass("Model"), Players = players }
	ctx.DebrisFolder = debrisFolder(trigger)
	function ctx:Wait(t)
		task.wait(t)
	end
	function ctx:WaitUntil(check, timeout)
		local t0 = os.clock()
		while true do
			local r = check()
			if r then
				return r
			end
			if timeout and os.clock() - t0 >= timeout then
				return nil
			end
			RunService.Heartbeat:Wait()
		end
	end
	function ctx:Beat(name)
		trigger:SetAttribute(Attr.Beat, name)
	end
	function ctx:Shake(amount, duration, center, radius)
		FX:FireAllClients("shake", amount, duration, center or trigger.Position, radius or 150)
	end
	function ctx:Banner(text)
		FX:FireAllClients("banner", text)
	end
	function ctx:PlayersInside(box)
		return playersInside(box or trigger)
	end
	function ctx:Tween(inst, time, props, style)
		local tw = TweenService:Create(inst, TweenInfo.new(time, style or Enum.EasingStyle.Quad, Enum.EasingDirection.Out), props)
		tw:Play()
		return tw
	end
	function ctx:Sound(id, where, opts)
		opts = opts or {}
		local holder = where
		if typeof(where) == "Vector3" then
			holder = Instance.new("Part")
			holder.Anchored, holder.CanCollide, holder.CanQuery, holder.CanTouch, holder.Transparency = true, false, false, false, 1
			holder.Size = Vector3.one
			holder.Position = where
			holder.Parent = ctx.DebrisFolder
		end
		local s = Instance.new("Sound")
		s.SoundId = "rbxassetid://" .. tostring(id)
		s.Volume = opts.Volume or 1
		s.PlaybackSpeed = opts.Pitch or 1
		s.Looped = opts.Looped or false
		s.RollOffMode = Enum.RollOffMode.InverseTapered
		s.RollOffMinDistance = opts.Near or 12
		s.RollOffMaxDistance = opts.Far or 250
		s.Parent = holder
		if opts.Start then
			s.TimePosition = opts.Start
		end
		s:Play()
		if not s.Looped then
			Debris:AddItem(if holder ~= where then holder else s, opts.Duration or 15)
		end
		return s
	end
	function ctx:Dust(position, size, count, opts)
		FX:FireAllClients("dust", position, size, count, opts)
	end
	function ctx:Emit(emitter, count)
		FX:FireAllClients("emit", emitter, count)
	end
	function ctx:Client(step, arg)
		FX:FireAllClients("event", trigger:GetAttribute(Attr.Event), step, arg)
	end
	function ctx:Detach(part, addVelocity, spin)
		if not (part and part.Parent) then
			return nil
		end
		local v0, w0 = part.AssemblyLinearVelocity, part.AssemblyAngularVelocity
		for _, w in part:GetChildren() do
			if w:IsA("WeldConstraint") and w.Name == "Hold" then
				w:Destroy()
			end
		end
		local group = { part }
		for _, sub in attachedTo(part) do
			if sub.Parent then
				table.insert(group, sub)
			end
		end
		for _, p in group do
			p.Anchored = false
			p.CollisionGroup = DEBRIS
		end
		pcall(function() part:SetNetworkOwner(nil) end)
		part.AssemblyLinearVelocity = v0 + (addVelocity or Vector3.zero)
		if spin then
			part.AssemblyAngularVelocity = w0 + randomUnit() * 3 * spin
		end
		return part
	end
	function ctx:BreakOff(part, velocity, spin)
		if ctx:Detach(part) then
			part.AssemblyLinearVelocity = velocity or Vector3.zero
			part.AssemblyAngularVelocity = randomUnit() * 3 * (spin or 1)
		end
	end
	function ctx:Crumble(part, opts)
		if not (part and part.Parent) or part:GetAttribute(Attr.Crumbled) then
			return
		end
		opts = opts or {}
		part:SetAttribute(Attr.Crumbled, true)
		local cells = {}
		splitBox(part.Size, CFrame.identity, opts.maxSize or 2.5, cells, 0)
		if #cells < 2 or liveFragments + #cells > FRAGMENT_BUDGET then
			return -- too small to break, or too much junk flying already: it just falls whole
		end
		local cf, v, w = part.CFrame, part.AssemblyLinearVelocity, part.AssemblyAngularVelocity
		local center = part.Position
		for _, sub in attachedTo(part) do
			ctx:Detach(sub)
		end
		for _, c in cells do
			local wedge = rng:NextNumber() < (opts.wedges or 0.35)
			local f = Instance.new(if wedge then "WedgePart" else "Part")
			f.Size = Vector3.new(math.max(0.2, c.size.X * 0.96), math.max(0.2, c.size.Y * 0.96), math.max(0.2, c.size.Z * 0.96))
			f.CFrame = cf * c.cf * (if wedge then CFrame.Angles(math.pi * rng:NextInteger(0, 1), math.pi * rng:NextInteger(0, 1), 0) else CFrame.identity)
			f.Material = part.Material
			f.MaterialVariant = part.MaterialVariant
			local k = rng:NextNumber(0.88, 1.08)
			f.Color = Color3.new(math.min(1, part.Color.R * k), math.min(1, part.Color.G * k), math.min(1, part.Color.B * k))
			f.TopSurface, f.BottomSurface = Enum.SurfaceType.Smooth, Enum.SurfaceType.Smooth
			f.CollisionGroup = DEBRIS
			f.Parent = ctx.DebrisFolder
			local r = f.Position - center
			local out = if r.Magnitude > 0.01 then r.Unit else randomUnit()
			f.AssemblyLinearVelocity = v + w:Cross(r) + (out + randomUnit() * 0.5) * (opts.burst or 5) * rng:NextNumber(0.5, 1)
			f.AssemblyAngularVelocity = w + randomUnit() * (opts.spin or 4)
			liveFragments += 1
			f.Destroying:Once(function()
				liveFragments -= 1
			end)
			Debris:AddItem(f, opts.life or 14)
		end
		if opts.dust ~= false then
			ctx:Dust(center, math.clamp(part.Size.Magnitude * 0.45, 2, 9), 6, { grit = 8, life = 3 })
		end
		part:Destroy()
	end
	function ctx:Fracture(parts, opts)
		opts = opts or {}
		for _, p in parts do
			local d = if opts.delay then opts.delay(p) else 0
			task.delay(math.max(0, d), function()
				if not p.Parent then
					return
				end
				if opts.remove and opts.remove(p) then
					p:Destroy()
					return
				end
				ctx:Detach(p, if opts.kick then opts.kick(p) else nil, opts.spin or 1.5)
				local big = p.Size.X * p.Size.Y * p.Size.Z >= (opts.minCrumbleVolume or 3)
				if not big then
					return
				end
				if rng:NextNumber() < (opts.crumbleChance or 0.8) then
					local cr = opts.crumbleAfter or { 0.3, 1 }
					task.delay(rng:NextNumber(cr[1], cr[2]), function()
						ctx:Crumble(p, opts.crumble)
					end)
				end
				if opts.impact then
					local conn
					conn = p.Touched:Connect(function(hit)
						if not p.Parent then
							conn:Disconnect()
							return
						end
						if hit.CollisionGroup == DEBRIS or hit.CollisionGroup == CHARACTERS then
							return
						end
						if (p.AssemblyLinearVelocity - hit.AssemblyLinearVelocity).Magnitude >= opts.impact then
							conn:Disconnect()
							ctx:Crumble(p, opts.crumble)
						end
					end)
				end
			end)
		end
	end
	return ctx
end

local function moduleFor(trigger)
	local m = eventsFolder:FindFirstChild(trigger:GetAttribute(Attr.Event) or "")
	return m and require(m)
end

-- a player respawning resets a finished event unless the event says that player doesn't need it
-- (e.g. they're already past it); persistent events never reset on a timer
local function wantsReset(trigger, plr)
	local mod = moduleFor(trigger)
	return not (mod and mod.ResetOnRespawn) or mod.ResetOnRespawn(plr)
end

local function needsRebuild(trigger)
	for plr in pending[trigger] or {} do
		if plr.Parent and wantsReset(trigger, plr) then
			return true
		end
	end
	return false
end

local function startIdle(trigger)
	local mod = moduleFor(trigger)
	if not (mod and mod.Idle) then
		return
	end
	local token = {}
	idleTokens[trigger] = token
	local ctx = newContext(trigger, {})
	function ctx:Active()
		return idleTokens[trigger] == token and trigger:GetAttribute(Attr.State) == "Ready" and trigger.Parent ~= nil
	end
	task.spawn(function()
		local ok, err = pcall(mod.Idle, ctx)
		if not ok then
			warn("[ScriptedEvents] idle of", trigger:GetAttribute(Attr.Event), "failed:", err)
		end
	end)
end

local function reset(trigger)
	local mod = moduleFor(trigger)
	debrisFolder(trigger):ClearAllChildren()
	if mod and mod.Reset then
		local ok, err = pcall(mod.Reset, newContext(trigger, {}))
		if not ok then
			warn("[ScriptedEvents] reset of", trigger:GetAttribute(Attr.Event), "failed:", err)
		end
	end
	runs[trigger] = nil
	pending[trigger] = nil
	trigger:SetAttribute(Attr.Beat, "")
	trigger:SetAttribute(Attr.State, "Ready")
	startIdle(trigger)
end

local function start(trigger, players)
	local mod = moduleFor(trigger)
	if not mod then
		return
	end
	idleTokens[trigger] = nil
	pending[trigger] = {}
	trigger:SetAttribute(Attr.State, "Running")
	local names = {}
	for _, p in players do
		table.insert(names, p.Name)
	end
	print("[ScriptedEvents]", trigger:GetAttribute(Attr.Event), "started by", table.concat(names, ", "))
	task.spawn(function()
		local ok, err = pcall(mod.Run, newContext(trigger, players))
		if not ok then
			warn("[ScriptedEvents]", trigger:GetAttribute(Attr.Event), "failed:", err)
		end
		trigger:SetAttribute(Attr.State, "Done")
		runs[trigger] = { finishedAt = os.clock(), cooldown = mod.Cooldown or 3, persistent = mod.Persistent }
	end)
end

local function setup(trigger)
	if trigger:GetAttribute(Attr.State) ~= "Ready" then
		trigger:SetAttribute(Attr.State, "Ready")
	end
	startIdle(trigger)
end
for _, t in CollectionService:GetTagged(Tag.EventTrigger) do
	setup(t)
end
CollectionService:GetInstanceAddedSignal("EventTrigger"):Connect(setup)

-- watch the triggers
RunService.Heartbeat:Connect(function()
	for _, trigger in CollectionService:GetTagged(Tag.EventTrigger) do
		local state = trigger:GetAttribute(Attr.State)
		if state == "Ready" then
			local inZone = playersInside(trigger)
			if #inZone > 0 then
				local model = trigger:FindFirstAncestorOfClass("Model")
				local landed = {}
				for _, p in inZone do
					local grounded = not trigger:GetAttribute(Attr.RequireGrounded) or standingOn(p.Character, model)
					local climbing = not trigger:GetAttribute(Attr.RequireClimbing) or hanging(p.Character)
					if grounded and climbing then
						table.insert(landed, p)
					end
				end
				if #landed > 0 then
					start(trigger, landed)
				end
			end
		elseif state == "Done" then
			local run = runs[trigger]
			if run and os.clock() - run.finishedAt >= run.cooldown and #playersInside(trigger) == 0 then
				if not run.persistent or needsRebuild(trigger) then
					reset(trigger)
				end
			end
		end
	end
end)

-- characters go in their own collision group so debris passes through them
local function tagCharacter(char)
	local function set(d)
		if d:IsA("BasePart") then
			d.CollisionGroup = CHARACTERS
		end
	end
	for _, d in char:GetDescendants() do
		set(d)
	end
	char.DescendantAdded:Connect(set)
end

-- a respawn (falling, a checkpoint) puts finished events back first so the retry is fair
local function onPlayer(plr)
	if plr.Character then
		tagCharacter(plr.Character)
	end
	plr.CharacterAdded:Connect(function(char)
		tagCharacter(char)
		for _, trigger in CollectionService:GetTagged(Tag.EventTrigger) do
			local state = trigger:GetAttribute(Attr.State)
			if state == "Running" then
				pending[trigger] = pending[trigger] or {}
				pending[trigger][plr] = true
			elseif state == "Done" and wantsReset(trigger, plr) and #playersInside(trigger) == 0 then
				reset(trigger)
			end
		end
	end)
end
for _, p in Players:GetPlayers() do
	onPlayer(p)
end
Players.PlayerAdded:Connect(onPlayer)
