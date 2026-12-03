-- TEMPLE WALKWAY (server timeline): the stone walkway over the second hall's pit gives way span by span from the end
-- you stepped on, a little slower than you run - don't stop. (A span that has let go is debris: you fall through it.)
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }
local HEAD_START = 0.55 -- seconds before the first span goes
local PER_STUD = 0.058 -- then the break travels a stud this often (about 17 studs/s: a run just keeps ahead, a sprint gains)

function E.Run(ctx)
	local spans, mid = T.named(ctx.Model, "Span")
	local from = ctx.Trigger.Position
	ctx:Beat("crack")
	ctx:Sound(T.SFX.Creak, from, { Volume = 1.4, Pitch = 0.8 })
	ctx:Sound(T.SFX.Rumble, mid, { Volume = 1, Duration = 4 })
	ctx:Shake(0.5, 2.6, mid, 90)
	ctx:Dust(from, 3, 8, { grit = 10, life = 2 })
	ctx:Beat("falling")
	ctx:Fracture(spans, {
		delay = function(p)
			return HEAD_START + math.max(0, p.Position.X - from.X) * PER_STUD
		end,
		spin = 1, crumbleChance = 1, crumbleAfter = { 0.5, 0.9 }, crumble = { maxSize = 2, burst = 5 },
	})
	ctx:Wait(2.6)
	local pit = Vector3.new(mid.X, 5, mid.Z)
	ctx:Sound(T.SFX.Impact, pit, { Volume = 1.4, Pitch = 0.7 })
	ctx:Dust(pit, 8, 16, { grit = 16, life = 4 })
	ctx:Wait(2)
	ctx:Beat("gone")
end

E.Reset = T.restore

return E
