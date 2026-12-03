-- TEMPLE SLAB SLIDE (server timeline): the floor slab in the second hall's south breach tips under you, down onto the mud
-- that has poured through the wall, and you slide out of the temple (ground steeper than MaxSlopeAngle slides).
-- Stones come off the lintel overhead as it goes.
local T = require(script.Parent.Parent:WaitForChild("TempleEvents"))

local E = { Cooldown = 2, Persistent = true }

function E.Run(ctx)
	local slab = ctx.Model:FindFirstChild("Slab")
	if not slab then
		return
	end
	local ruins = workspace.Jungle:FindFirstChild("TempleRuins")
	local ramp = ruins and ruins.Structure:FindFirstChild("Ramp")
	local angle = if ramp then math.atan2(ramp.Size.Y, ramp.Size.Z) else math.rad(46)
	-- it hinges on its inner bottom edge (its -X; its X axis points down the slide) and comes to lie on the ramp
	local hinge = slab.CFrame * CFrame.new(-slab.Size.X / 2, -slab.Size.Y / 2, 0)
	local down = hinge * CFrame.Angles(0, 0, -angle) * hinge:ToObjectSpace(slab.CFrame)
	local stones, above = T.named(ctx.Model, "Loose")

	ctx:Beat("crack")
	ctx:Sound(T.SFX.Creak, slab, { Volume = 1.4, Pitch = 0.75 })
	ctx:Shake(0.5, 0.7, slab.Position, 80)
	ctx:Dust(hinge.Position, 4, 10, { grit = 12, life = 2.5 })
	ctx:Wait(0.15) -- short: at a run you are off the end of the slab in half a second
	ctx:Beat("tipping")
	ctx:Sound(T.SFX.Groan, slab, { Volume = 1.3, Pitch = 0.9 })
	T.rain(ctx, stones, slab.CFrame.XVector * 6, 0.8)
	T.fall(slab, down, 0.7)
	ctx:Shake(1, 1.1, down.Position, 110)
	ctx:Sound(T.SFX.Impact, down.Position, { Volume = 1.6, Pitch = 0.75 })
	ctx:Sound(T.SFX.Rumble, down.Position, { Volume = 0.9, Duration = 5 })
	ctx:Dust(down.Position, 7, 16, { grit = 18, life = 4 })
	ctx:Dust(above, 3, 8, { grit = 8, life = 2.5 })
	ctx:Wait(3)
	ctx:Beat("gone")
end

E.Reset = T.restore

return E
