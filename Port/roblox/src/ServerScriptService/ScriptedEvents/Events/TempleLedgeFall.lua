-- TEMPLE LEDGE FALL (server timeline): hanging from the crumbling hold on the terrace face (its trigger is
-- RequireClimbing), the parapet above the hold you just left comes down past you into the hall.
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }

function E.Run(ctx)
	local stones, at = T.named(ctx.Model, "Loose")
	ctx:Beat("crack")
	ctx:Sound(T.SFX.Creak, at, { Volume = 1.3, Pitch = 0.8 })
	ctx:Shake(0.45, 0.8, at, 70)
	ctx:Dust(at, 3, 8, { grit = 10, life = 2 })
	ctx:Wait(0.3)
	ctx:Beat("falling")
	ctx:Sound(T.SFX.Crumble, at, { Volume = 1.4 })
	T.rain(ctx, stones, Vector3.new(-7, 0, 0), 0.9)
	ctx:Wait(0.5)
	ctx:Shake(0.6, 1.2, at, 70)
	ctx:Wait(1.1)
	local floor = Vector3.new(at.X - 6, 4, at.Z)
	ctx:Sound(T.SFX.Impact, floor, { Volume = 1.2, Pitch = 0.8 })
	ctx:Dust(floor, 6, 12, { grit = 14, life = 4 })
	ctx:Wait(2)
	ctx:Beat("settled")
end

E.Reset = T.restore

return E
