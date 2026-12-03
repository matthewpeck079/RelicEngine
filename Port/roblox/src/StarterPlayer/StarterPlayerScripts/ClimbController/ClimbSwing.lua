--!strict
-- CLIMB SWING: after a catch (a leap arriving, or a jump or fall onto a hold) the body swings round the hands -
-- sideways (roll) and away from the wall (pitch) - and the arms give (dip), driven by the speed the hold was caught
-- with, settling like a pendulum. ClimbController owns one for the local player.
--   s.start(v, grip, n, t, hangDown)  caught the hold at grip (wall normal n, along-wall tangent t) moving at v
--   s.step(dt, grip, n, t)            advance it, every frame while hanging (the grip can move: shimmying)
--   s.apply(cf)                       a hang target with the swing on it: turned about the grip (so the hands stay
--                                     on the hold), plus the arms' give
--   s.reset()                         stop it;  s.on  it's swinging
-- Tuned by ClimbConfig: CatchSwingCarry, CatchDipCarry, SwingMaxSpeed, SwingFrequency, SwingDamping, SwingMaxRoll,
-- SwingMaxOut, SwingMaxIn, DipFrequency, DipDamping, DipMax.
local UP = Vector3.yAxis

local ClimbSwing = {}

-- one damped spring step, stopped at its limits
local function springStep(x: number, v: number, w: number, z: number, lo: number, hi: number, h: number): (number, number)
	v += (-w * w * x - 2 * z * w * v) * h
	x += v * h
	if x < lo then
		x = lo
		if v < 0 then
			v = 0
		end
	elseif x > hi then
		x = hi
		if v > 0 then
			v = 0
		end
	end
	return x, v
end

function ClimbSwing.new(C: any)
	local s = {
		on = false,
		roll = 0, rollV = 0, pitch = 0, pitchV = 0, dip = 0, dipV = 0,
		pivot = Vector3.zero, n = Vector3.xAxis, t = Vector3.zAxis,
	}

	function s.reset()
		s.on = false
		s.roll, s.rollV, s.pitch, s.pitchV, s.dip, s.dipV = 0, 0, 0, 0, 0, 0
	end

	function s.start(v: Vector3, grip: Vector3, n: Vector3, t: Vector3, hangDown: number)
		local m = v.Magnitude
		if m > C.SwingMaxSpeed then
			v = v * (C.SwingMaxSpeed / m)
		end
		local L = hangDown + 0.4 -- grip to the body's middle
		s.reset()
		s.on = true
		s.rollV = v:Dot(t) / L * C.CatchSwingCarry
		s.pitchV = v:Dot(n) / L * C.CatchSwingCarry
		s.dipV = v.Y * C.CatchDipCarry
		s.pivot, s.n, s.t = grip, n, t
	end

	function s.step(dt: number, grip: Vector3, n: Vector3, t: Vector3)
		if not s.on then
			return
		end
		s.pivot, s.n, s.t = grip, n, t
		local steps = math.max(1, math.ceil(dt * 120))
		local h = dt / steps
		for _ = 1, steps do
			s.roll, s.rollV = springStep(s.roll, s.rollV, C.SwingFrequency, C.SwingDamping, -C.SwingMaxRoll, C.SwingMaxRoll, h)
			s.pitch, s.pitchV = springStep(s.pitch, s.pitchV, C.SwingFrequency, C.SwingDamping, -C.SwingMaxIn, C.SwingMaxOut, h)
			s.dip, s.dipV = springStep(s.dip, s.dipV, C.DipFrequency, C.DipDamping, -C.DipMax, C.DipMax * 0.5, h)
		end
		if math.abs(s.roll) + math.abs(s.pitch) + math.abs(s.dip) < 2e-3
			and math.abs(s.rollV) + math.abs(s.pitchV) + math.abs(s.dipV) < 2e-2 then
			s.reset()
		end
	end

	function s.apply(cf: CFrame): CFrame
		if not s.on then
			return cf
		end
		local p, n, t = s.pivot, s.n, s.t
		-- +roll swings the body toward +t; turning about t by +angle swings it into the wall, so "away" is the other way
		local away = if CFrame.fromAxisAngle(t, 0.1):VectorToWorldSpace(-UP):Dot(n) > 0 then 1 else -1
		local rot = CFrame.fromAxisAngle(n, s.roll) * CFrame.fromAxisAngle(t, s.pitch * away)
		return (CFrame.new(p) * rot * CFrame.new(-p) * cf) + UP * s.dip
	end

	return s
end

return ClimbSwing
