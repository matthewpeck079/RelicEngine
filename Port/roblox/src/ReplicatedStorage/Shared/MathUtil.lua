--!strict
-- MATHUTIL: the one shared copy of the small maths helpers every system uses (camera, locomotion, climbing, guns).
local M = {}

local exp, clamp = math.exp, math.clamp
local TAU = math.pi * 2

function M.lerp(a: any, b: any, t: number): any
	return a + (b - a) * t
end

-- frame-rate independent ease toward a target (rate = how fast, per second)
function M.approach(cur: any, target: any, rate: number, dt: number): any
	return cur + (target - cur) * (1 - exp(-rate * dt))
end

-- angle into -pi..pi
function M.wrap(a: number): number
	return (a + math.pi) % TAU - math.pi
end

function M.smoothstep(t: number): number
	t = clamp(t, 0, 1)
	return t * t * (3 - 2 * t)
end

-- exact critically damped spring step (numbers or Vector3s)
function M.critSpring(pos: any, vel: any, target: any, omega: number, dt: number): (any, any)
	local x = pos - target
	local e = exp(-omega * dt)
	local k = vel + x * omega
	return target + (x + k * dt) * e, (vel - k * (omega * dt)) * e
end

-- Catmull-Rom between keys
function M.cat(p0: number, p1: number, p2: number, p3: number, t: number): number
	local t2 = t * t
	return 0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t2 * t)
end
local cat = M.cat

-- looping keys, q in cycles
function M.cyc(keys: { number }, q: number): number
	local n = #keys
	local u = (q % 1) * n
	local i = math.floor(u)
	return cat(keys[(i - 1) % n + 1], keys[i % n + 1], keys[(i + 1) % n + 1], keys[(i + 2) % n + 1], u - i)
end

-- one-shot keys, u from 0 to 1
function M.seq(keys: { number }, u: number): number
	local n = #keys - 1
	local x = clamp(u, 0, 1) * n
	local i = math.min(math.floor(x), n - 1)
	local function k(j: number): number
		return keys[clamp(j, 0, n) + 1]
	end
	return cat(k(i - 1), k(i), k(i + 1), k(i + 2), x - i)
end

return M
