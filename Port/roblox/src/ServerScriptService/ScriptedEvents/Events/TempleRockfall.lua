-- TEMPLE ROCKFALL (server timeline): the temple's door comes down around you. Its trigger is the top of the blocks
-- choking the door. Nothing here is made on the spot: every piece that falls is part of the building until it breaks
-- off (built by ServerStorage.TempleRuinsBuilder, B.events), and falls as a real physics body.
--   groan     the wall above the door groans, dust comes out of its joints, the shaking builds
--   wall      the masonry facing inside, above the door (Loose), breaks off block by block from a crack at its foot
--             outwards, tumbles into the hall and smashes on what it hits
--   column    the column by the door (Drum on Drum) goes over as one, and RELEASE of the way down its drums are let
--             go with the speed they had: they hit the floor, come apart and lie where they stop
--   sealing   once nobody is left in the doorway (DoorZone; it waits up to SEAL_WAIT seconds, then gives up), the three
--             carved blocks of the course over the door (Plug) are torn out and drop into the doorway (their Rest):
--             no way back. These three are moved, not simulated - the door has to end up shut.
-- Falling pieces are in the Debris group (they pass through characters, as in every event); the drums turn solid
-- again once they have settled.
local RunService = game:GetService("RunService")
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }
local SEAL_WAIT = 12
local TOPPLE_TIME = 1.5 -- seconds a full fall to the floor would take
local RELEASE = math.rad(55) -- how far over it is when the drums are let go
local SETTLE = 4 -- seconds after that the drums are fixed where they lie
local UP = Vector3.yAxis
local rng = Random.new()

local function byHeight(a, b)
	return a.Position.Y < b.Position.Y
end

-- the drums go over about the column's foot toward dir, slowly then fast, then fly on by themselves
local function topple(drums, dir)
	local radius = drums[1].Size.Y / 2
	local foot = drums[1].Position - UP * drums[1].Size.X / 2
	local side = UP:Cross(dir).Unit
	local along = {}
	for i, d in drums do
		along[i] = d.Position.Y - foot.Y
		d.CanCollide = false
	end
	local t0 = os.clock()
	local a, u = 0, 0
	while a < RELEASE do
		u = (os.clock() - t0) / TOPPLE_TIME
		a = math.min(RELEASE, (math.pi / 2) * u ^ 2.4)
		local axis = UP * math.cos(a) + dir * math.sin(a)
		for i, d in drums do
			d.CFrame = CFrame.fromMatrix(foot + axis * along[i] + UP * radius * math.sin(a), axis, side)
		end
		RunService.Heartbeat:Wait()
	end
	local rate = (math.pi / 2) * 2.4 * u ^ 1.4 / TOPPLE_TIME -- radians a second at that moment
	local heading = dir * math.cos(a) - UP * math.sin(a)
	for i, d in drums do
		d.CollisionGroup = "Debris"
		d.CanCollide = true
		d.Anchored = false
		pcall(function()
			d:SetNetworkOwner(nil)
		end)
		d.AssemblyLinearVelocity = heading * along[i] * rate
		d.AssemblyAngularVelocity = side * rate
	end
	return foot
end

function E.Run(ctx)
	local model = ctx.Model
	local facing, wall = T.named(model, "Loose")
	local plugs = T.named(model, "Plug")
	local drums = T.named(model, "Drum")
	table.sort(plugs, byHeight)
	table.sort(drums, byHeight)
	local zone = model:FindFirstChild("DoorZone")
	local fall = model:FindFirstChild("Fall")
	local door = ctx.Trigger.Position

	ctx:Beat("groan")
	ctx:Sound(T.SFX.Groan, wall, { Volume = 1.5, Pitch = 0.7, Duration = 8 })
	local rumble = ctx:Sound(T.SFX.Rumble, door, { Volume = 0.2, Looped = true, Far = 200 })
	ctx:Tween(rumble, 1.5, { Volume = 1.1 })
	ctx:Shake(0.3, 2.4, door, 100)
	for _ = 1, 4 do -- dust out of the joints of the blocks that are about to go
		local b = facing[rng:NextInteger(1, math.max(1, #facing))]
		if b then
			ctx:Dust(b.Position + Vector3.new(b.Size.X / 2, 0, 0), 2.5, 6, { grit = 8, life = 2, rise = -8 })
		end
		ctx:Wait(0.2)
	end

	ctx:Beat("wall")
	local crack = Vector3.new(wall.X, math.huge, wall.Z)
	for _, b in facing do
		crack = Vector3.new(crack.X, math.min(crack.Y, b.Position.Y), crack.Z)
	end
	ctx:Sound(T.SFX.Crumble, wall, { Volume = 1.6 })
	ctx:Shake(0.7, 1.6, wall, 110)
	ctx:Fracture(facing, {
		delay = function(b)
			return (b.Position - crack).Magnitude * 0.05 + rng:NextNumber(0, 0.1)
		end,
		kick = function()
			return Vector3.new(rng:NextNumber(5, 12), rng:NextNumber(0, 3), rng:NextNumber(-3, 3))
		end,
		spin = 2, impact = 18, minCrumbleVolume = 1, crumbleChance = 1, crumbleAfter = { 1.8, 2.6 },
		-- (pieces this size: all 24 blocks break up inside ScriptedEvents' fragment budget, and the rubble lies a while)
		crumble = { maxSize = 1.8, burst = 6, life = 45 },
	})
	ctx:Wait(1.3)
	local floor = Vector3.new(wall.X + 8, 4, wall.Z)
	ctx:Shake(0.9, 0.9, floor, 110)
	ctx:Sound(T.SFX.Impact, floor, { Volume = 1.6, Pitch = 0.8 })
	ctx:Dust(floor, 8, 16, { grit = 18, life = 4, speed = 7 })
	ctx:Wait(0.3)

	if #drums > 0 and fall then
		ctx:Beat("column")
		local dir = fall.Value
		local length = #drums * drums[1].Size.X
		ctx:Sound(T.SFX.Creak, drums[1], { Volume = 1.6, Pitch = 0.6 })
		ctx:Dust(drums[1].Position, 4, 10, { grit = 12 })
		local foot = topple(drums, dir)
		ctx:Wait(0.3) -- the rest of the way down
		local mid = foot + dir * length / 2
		ctx:Shake(1.3, 1.2, mid, 130)
		ctx:Sound(T.SFX.Impact, mid, { Volume = 2, Pitch = 0.6 })
		ctx:Sound(T.SFX.Collapse, mid, { Volume = 1, Duration = 8 })
		for i = 0, 3 do
			ctx:Dust(foot + dir * length * (i + 0.5) / 4 + UP * 2, 7, 12, { grit = 14, life = 4, speed = 6 })
		end
		task.delay(SETTLE, function()
			for _, d in drums do
				if d.Parent then -- (a reset may have put the column back up meanwhile)
					d.Anchored = true
					d.CollisionGroup = "Default"
				end
			end
		end)
		ctx:Wait(0.5)
	end

	ctx:Beat("waiting for the doorway to clear")
	local clear = zone ~= nil and ctx:WaitUntil(function()
		return #ctx:PlayersInside(zone) == 0
	end, SEAL_WAIT)
	if clear then
		ctx:Beat("sealing")
		ctx:Sound(T.SFX.Groan, wall, { Volume = 1.4, Pitch = 0.9 })
		for i, p in plugs do
			local rest = p:FindFirstChild("Rest")
			if rest then
				ctx:Dust(p.Position, 3, 8, { grit = 10, life = 2 }) -- torn out of its bed
				p.CanCollide = false
				T.fall(p, rest.Value, 0.5 + 0.06 * i)
				p.CanCollide = true
				ctx:Shake(1, 0.7, p.Position, 110)
				ctx:Sound(T.SFX.Impact, p.Position, { Volume = 1.8, Pitch = 0.75 - 0.05 * i })
				ctx:Dust(p.Position, 6, 12, { grit = 14, life = 3.5, speed = 8 })
				ctx:Wait(0.12)
			end
		end
		ctx:Dust(door + Vector3.new(8, -6, 0), 10, 26, { life = 6, speed = 10, grit = 20 }) -- the cloud that rolls into the hall
	end
	ctx:Tween(rumble, 2, { Volume = 0 })
	ctx:Wait(2.2)
	rumble:Destroy()
	ctx:Beat(if clear then "sealed" else "settled")
end

E.Reset = T.restore

return E
