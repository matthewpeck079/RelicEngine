-- TEMPLE LEDGE SLIP (server timeline): the hold you are hanging from (RequireClimbing) tears loose and scrapes DROP
-- studs down the wall with you on it, then jams. From down there the last hold is in reach; from up top it isn't.
-- DROP must match the builder: the hold starts at 42.5 and the next one is at 33 (a leap may drop 2.6 at most).
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }
local DROP = 7

function E.Run(ctx)
	local ledge = ctx.Model:FindFirstChild("shiny ledge")
	if not ledge then
		return
	end
	local jam = ledge.CFrame - Vector3.new(0, DROP, 0)
	ctx:Beat("crack")
	ctx:Sound(T.SFX.Creak, ledge, { Volume = 1.4, Pitch = 0.9 })
	ctx:Shake(0.4, 0.7, ledge.Position, 60)
	ctx:Dust(ledge.Position, 3, 8, { grit = 10, life = 2 })
	ctx:Wait(0.6)
	ctx:Beat("slipping")
	ctx:Sound(T.SFX.Crumble, ledge, { Volume = 1.3 })
	T.fall(ledge, jam, 0.45)
	ctx:Shake(0.9, 0.7, jam.Position, 70)
	ctx:Sound(T.SFX.Impact, jam.Position, { Volume = 1.5, Pitch = 0.9 })
	ctx:Dust(jam.Position, 4, 12, { grit = 14, life = 3 })
	ctx:Wait(2)
	ctx:Beat("held")
end

E.Reset = T.restore

return E
