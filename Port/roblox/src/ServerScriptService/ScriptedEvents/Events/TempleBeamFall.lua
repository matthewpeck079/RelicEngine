-- TEMPLE BEAM FALL (server timeline): walking along the top of the cross wall, the pier standing at its end gives
-- way. The roof beam it carried drops - the pier's end first, then the end in the north wall tears out - and comes to
-- rest across the gap, on the wall's end and the gallery: your bridge.
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }

function E.Run(ctx)
	local beam = ctx.Model:FindFirstChild("Beam")
	local pier, mid = T.named(ctx.Model, "Pier")
	if not beam or #pier == 0 then
		return
	end
	local foot = math.huge -- where the pier stands: the beam ends up lying at that height
	for _, p in pier do
		foot = math.min(foot, p.Position.Y - p.Size.Y / 2)
	end
	-- its top ends up flush with the wall top (bedded into it), so you walk straight onto it
	-- (a hair proud of it: two tops in one plane would flicker)
	local drop = beam.Position.Y + beam.Size.Y / 2 - foot - 0.05
	local length = beam.Size.Z
	local pierEnd = beam.Position - Vector3.new(0, drop, length / 2)
	local wallEnd = beam.Position + Vector3.new(0, -drop, length / 2 - 3)
	local rest = beam.CFrame - Vector3.new(0, drop, 0)
	-- half way: the pier's end (south, the beam's -Z) is down, the other still in its socket
	local tipped = (beam.CFrame - Vector3.new(0, drop / 2, 0)) * CFrame.Angles(-math.atan2(drop, length), 0, 0)

	ctx:Beat("crack")
	ctx:Sound(T.SFX.Groan, beam, { Volume = 1.3, Pitch = 0.8 })
	ctx:Shake(0.3, 1, mid, 90)
	ctx:Dust(mid, 3, 8, { grit = 10, life = 2.5 })
	ctx:Wait(0.7)
	ctx:Beat("pier goes")
	ctx:Sound(T.SFX.Crumble, mid, { Volume = 1.4 })
	local rng = Random.new()
	ctx:Fracture(pier, {
		delay = function(p)
			return (p.Position.Y - foot) * 0.012 -- from the bottom up: it buckles
		end,
		kick = function()
			return Vector3.new(rng:NextNumber(-7, 7), 0, rng:NextNumber(0, 4))
		end,
		crumbleChance = 1, crumbleAfter = { 0.1, 0.35 }, crumble = { maxSize = 1.8, burst = 8 },
	})
	ctx:Wait(0.15)
	T.fall(beam, tipped, 0.5)
	ctx:Shake(0.8, 0.6, pierEnd, 100)
	ctx:Sound(T.SFX.Impact, pierEnd, { Volume = 1.5, Pitch = 0.85 })
	ctx:Dust(pierEnd, 5, 12, { grit = 14, life = 3 })
	ctx:Wait(0.12)
	ctx:Beat("beam down")
	T.fall(beam, rest, 0.38)
	ctx:Shake(1.1, 0.9, wallEnd, 110)
	ctx:Sound(T.SFX.Impact, wallEnd, { Volume = 1.7, Pitch = 0.7 })
	ctx:Sound(T.SFX.Collapse, wallEnd, { Volume = 0.8, Duration = 8 })
	ctx:Dust(wallEnd, 7, 16, { grit = 18, life = 4 })
	ctx:Dust(wallEnd + Vector3.new(0, drop, 4), 4, 10, { grit = 10, life = 3 }) -- the torn socket
	ctx:Wait(2)
	ctx:Beat("bridge")
end

E.Reset = T.restore

return E
