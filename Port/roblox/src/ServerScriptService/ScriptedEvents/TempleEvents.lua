-- TEMPLE EVENTS: what the four temple set pieces (Events.Temple*) share. Their models are built by
-- ServerStorage.TempleRuinsBuilder (B.events), which also keeps the copy that Reset puts back.
-- All four are Persistent (what fell stays fallen while you climb on); a respawn puts them back.
local ServerStorage = game:GetService("ServerStorage")
local TweenService = game:GetService("TweenService")

local T = {}
T.SFX = { Rumble = 9112775181, Groan = 9116638811, Creak = 9116638438, Collapse = 9114224675, Crumble = 9113218938, Impact = 9113805612 }
local rng = Random.new()

-- every piece of the event's model with this name, and the middle of them
function T.named(model, name)
	local list, sum = {}, Vector3.zero
	for _, c in model:GetChildren() do
		if c.Name == name and c:IsA("BasePart") then
			table.insert(list, c)
			sum += c.Position
		end
	end
	return list, if #list > 0 then sum / #list else model:GetPivot().Position
end

-- Reset: the model back as it was built
function T.restore(ctx)
	for _, c in ctx.Model:GetChildren() do
		if c ~= ctx.Trigger then
			c:Destroy()
		end
	end
	for _, c in ServerStorage.EventTemplates[ctx.Model.Name]:GetChildren() do
		c:Clone().Parent = ctx.Model
	end
end

-- an anchored piece drops to cf, speeding up as it goes (ctx:Tween eases out: right for settling, wrong for falling)
function T.fall(part, cf, t)
	local tw = TweenService:Create(part, TweenInfo.new(t, Enum.EasingStyle.Quad, Enum.EasingDirection.In), { CFrame = cf })
	tw:Play()
	tw.Completed:Wait()
end

-- loose stones come away over `spread` seconds, thrown `kick`, and smash on whatever they hit
-- (debris passes through characters, so it can rain past a climber without knocking them off)
function T.rain(ctx, stones, kick, spread)
	ctx:Fracture(stones, {
		delay = function()
			return rng:NextNumber(0, spread)
		end,
		kick = function()
			return kick * rng:NextNumber(0.5, 1) + Vector3.new(0, 0, rng:NextNumber(-3, 3))
		end,
		spin = 2, impact = 18, minCrumbleVolume = 1, crumbleChance = 1, crumbleAfter = { 1.6, 2.4 },
		crumble = { maxSize = 1.5, burst = 7, life = 12 },
	})
end

return T
