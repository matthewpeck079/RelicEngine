-- CLIMB ANIMATIONS
-- Keyframed clips for the climbing system, played straight onto the R15 joints (no uploaded assets needed).
-- Each key gives joint rotations in degrees {x, y, z} (CFrame.Angles order) plus optional root motion:
--   root = { x, y, z (studs, in hang space: x along the wall, y up, z out from the wall), pitch, roll, yaw (degrees) }
--   pitch/roll/yaw swing the whole body around the hands, like a pendulum.
-- Joints a key doesn't mention keep the previous key's value; `reset = true` starts the key from the base hang pose.
-- Keys are joined with cubic splines; clips authored for the right side are mirrored for the left (dir = -1).

local Anim = {}

local JOINTS = {
	"RightShoulder", "LeftShoulder", "RightElbow", "LeftElbow", "RightWrist", "LeftWrist",
	"RightHip", "LeftHip", "RightKnee", "LeftKnee", "RightAnkle", "LeftAnkle", "Waist", "Neck",
}
Anim.JOINTS = JOINTS

local MIRROR = {}
for _, j in JOINTS do
	if string.sub(j, 1, 5) == "Right" then
		MIRROR[j] = "Left" .. string.sub(j, 6)
	elseif string.sub(j, 1, 4) == "Left" then
		MIRROR[j] = "Right" .. string.sub(j, 5)
	else
		MIRROR[j] = j
	end
end

local ROOT = { "x", "y", "z", "pitch", "roll", "yaw" }

-- the base hang: arms overhead gripping the edge, legs hanging loose against the wall
local BASE = {
	RightShoulder = { 163, 0, 9 }, LeftShoulder = { 163, 0, -9 },
	RightElbow = { 12, 0, 0 }, LeftElbow = { 12, 0, 0 },
	RightWrist = { -15, 0, 0 }, LeftWrist = { -15, 0, 0 },
	Waist = { 4, 0, 0 }, Neck = { 22, 0, 0 },
	RightHip = { 14, 0, 3 }, LeftHip = { 8, 0, -3 },
	RightKnee = { -22, 0, 0 }, LeftKnee = { -34, 0, 0 },
	RightAnkle = { 20, 0, 0 }, LeftAnkle = { 20, 0, 0 },
}

-- the pose most moves land in (arms stretched up, legs swinging under)
local CATCH = {
	RightShoulder = { 172, 0, 14 }, LeftShoulder = { 172, 0, -14 }, RightElbow = { 2, 0, 0 }, LeftElbow = { 2, 0, 0 },
	Waist = { -6, 0, 0 }, Neck = { 30, 0, 0 }, RightHip = { -10, 0, 4 }, LeftHip = { 0, 0, -4 },
	RightKnee = { -10, 0, 0 }, LeftKnee = { -18, 0, 0 }, RightAnkle = { 30, 0, 0 }, LeftAnkle = { 30, 0, 0 },
}

-- hands gripping a pipe in front, right hand high (and the mirror image, left hand high)
local POLE_A = {
	RightShoulder = { 156, 0, -14 }, RightElbow = { 34, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 112, 0, 14 }, LeftElbow = { 72, 0, 0 }, LeftWrist = { -10, 0, 0 },
	Waist = { 8, 0, 0 }, Neck = { 18, 0, 0 }, RightHip = { 62, 0, -8 }, RightKnee = { -84, 0, 0 }, LeftHip = { 26, 0, 8 }, LeftKnee = { -48, 0, 0 },
	RightAnkle = { 10, 0, 0 }, LeftAnkle = { 10, 0, 0 },
}
local POLE_B = {
	RightShoulder = { 112, 0, -14 }, RightElbow = { 72, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 156, 0, 14 }, LeftElbow = { 34, 0, 0 }, LeftWrist = { -10, 0, 0 },
	Waist = { 8, 0, 0 }, Neck = { 18, 0, 0 }, RightHip = { 26, 0, -8 }, RightKnee = { -48, 0, 0 }, LeftHip = { 62, 0, 8 }, LeftKnee = { -84, 0, 0 },
	RightAnkle = { 10, 0, 0 }, LeftAnkle = { 10, 0, 0 },
}
-- hands on the rails of a ladder, feet on the rungs
local LADDER_A = {
	RightShoulder = { 150, 0, 6 }, RightElbow = { 40, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 108, 0, -6 }, LeftElbow = { 72, 0, 0 }, LeftWrist = { -10, 0, 0 },
	Waist = { 6, 0, 0 }, Neck = { 16, 0, 0 }, RightHip = { 72, 0, 2 }, RightKnee = { -98, 0, 0 }, LeftHip = { 22, 0, -2 }, LeftKnee = { -40, 0, 0 },
	RightAnkle = { 0, 0, 0 }, LeftAnkle = { 0, 0, 0 },
}
local LADDER_B = {
	RightShoulder = { 108, 0, 6 }, RightElbow = { 72, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 150, 0, -6 }, LeftElbow = { 40, 0, 0 }, LeftWrist = { -10, 0, 0 },
	Waist = { 6, 0, 0 }, Neck = { 16, 0, 0 }, RightHip = { 22, 0, 2 }, RightKnee = { -40, 0, 0 }, LeftHip = { 72, 0, -2 }, LeftKnee = { -98, 0, 0 },
	RightAnkle = { 0, 0, 0 }, LeftAnkle = { 0, 0, 0 },
}
local LADDER_MID = {
	RightShoulder = { 132, 0, 6 }, RightElbow = { 52, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 124, 0, -6 }, LeftElbow = { 58, 0, 0 }, LeftWrist = { -10, 0, 0 },
	Waist = { 6, 0, 0 }, Neck = { 16, 0, 0 }, RightHip = { 50, 0, 2 }, RightKnee = { -72, 0, 0 }, LeftHip = { 34, 0, -2 }, LeftKnee = { -56, 0, 0 },
	RightAnkle = { 0, 0, 0 }, LeftAnkle = { 0, 0, 0 },
}
-- both hands up the rope, legs hanging
local ROPE_A = {
	RightShoulder = { 176, 0, -6 }, RightElbow = { 12, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 160, 0, 6 }, LeftElbow = { 36, 0, 0 }, LeftWrist = { 0, 0, 0 },
	Waist = { 2, 0, 0 }, Neck = { 22, 0, 0 }, RightHip = { 30, 0, 4 }, RightKnee = { -42, 0, 0 }, LeftHip = { 12, 0, -4 }, LeftKnee = { -62, 0, 0 },
	RightAnkle = { 20, 0, 0 }, LeftAnkle = { 20, 0, 0 },
}

local function key(t, pose, extra)
	local k = { t = t }
	for n, v in pose or {} do
		k[n] = v
	end
	for n, v in extra or {} do
		k[n] = v
	end
	return k
end

local CLIPS = {
	-- idle hang: breathing, legs drifting like a pendulum, head glancing around, a re-grip with the right hand
	hang = { length = 3.2, loop = true, fade = 0.2, keys = {
		{ t = 0, Neck = { 22, -6, 0 } },
		{ t = 0.8, Waist = { 6, 0, 1 }, Neck = { 20, 0, 0 }, RightHip = { 10, 0, 5 }, LeftHip = { 12, 0, -1 }, RightKnee = { -26, 0, 0 }, LeftKnee = { -30, 0, 0 }, root = { pitch = -0.8 } },
		{ t = 1.6, Waist = { 4, 0, 0 }, Neck = { 24, 8, 0 }, RightHip = { 16, 0, 2 }, LeftHip = { 6, 0, -5 }, RightKnee = { -20, 0, 0 }, LeftKnee = { -36, 0, 0 }, root = { pitch = -1.6 } },
		{ t = 2.2, RightShoulder = { 157, 0, 11 }, RightElbow = { 26, 0, 0 }, RightWrist = { -2, 0, 0 }, Waist = { 5, 0, -1 }, root = { pitch = -0.6 } },
		{ t = 2.5, RightShoulder = { 163, 0, 9 }, RightElbow = { 12, 0, 0 }, RightWrist = { -15, 0, 0 } },
	} },

	-- hand-over-hand to the right (mirrored for left). Driven by distance travelled, one cycle per stride.
	shimmy = { length = 1.0, loop = true, phaseDriven = true, fade = 0.15, keys = {
		-- the body sinks a touch while a hand lets go (weight on one arm) and swings sideways under the hands
		{ t = 0, Neck = { 20, -12, 0 }, root = { y = -0.02 } },
		-- leading hand lets go and reaches out, body lags behind
		{ t = 0.25, RightShoulder = { 150, 0, 34 }, RightElbow = { 24, 0, 0 }, RightWrist = { 4, 0, 0 }, LeftShoulder = { 166, 0, -4 }, LeftElbow = { 30, 0, 0 }, Waist = { 4, 0, -7 }, Neck = { 20, -16, 0 }, RightHip = { 8, 0, -6 }, LeftHip = { 16, 0, -10 }, RightKnee = { -34, 0, 0 }, LeftKnee = { -16, 0, 0 }, root = { roll = -3, y = -0.07 } },
		-- leading hand plants and pulls, trailing hand lets go and comes across, body swings through
		{ t = 0.5, RightShoulder = { 160, 0, 18 }, RightElbow = { 28, 0, 0 }, RightWrist = { -15, 0, 0 }, LeftShoulder = { 152, 0, 4 }, LeftElbow = { 26, 0, 0 }, LeftWrist = { 4, 0, 0 }, Waist = { 5, 0, 6 }, Neck = { 22, -8, 0 }, RightHip = { 18, 0, 9 }, LeftHip = { 6, 0, 3 }, RightKnee = { -16, 0, 0 }, LeftKnee = { -40, 0, 0 }, root = { roll = 3.5, y = -0.02 } },
		-- trailing hand plants
		{ t = 0.75, RightShoulder = { 163, 0, 14 }, RightElbow = { 14, 0, 0 }, LeftShoulder = { 162, 0, -6 }, LeftElbow = { 10, 0, 0 }, LeftWrist = { -15, 0, 0 }, Waist = { 4, 0, 1 }, Neck = { 20, -12, 0 }, RightHip = { 12, 0, 4 }, LeftHip = { 10, 0, -2 }, RightKnee = { -26, 0, 0 }, LeftKnee = { -28, 0, 0 }, root = { roll = 1, y = -0.07 } },
	} },

	-- landing on a hold: arms absorb, legs swing out and back, body swings away from the wall and settles
	catch = { length = 0.55, next = "hang", fade = 0.06, keys = {
		key(0, CATCH),
		{ t = 0.12, RightShoulder = { 166, 0, 12 }, LeftShoulder = { 166, 0, -12 }, RightElbow = { 38, 0, 0 }, LeftElbow = { 38, 0, 0 }, Waist = { 10, 0, 0 }, Neck = { 14, 0, 0 }, RightHip = { 38, 0, 4 }, LeftHip = { 30, 0, -4 }, RightKnee = { -48, 0, 0 }, LeftKnee = { -56, 0, 0 }, RightAnkle = { 10, 0, 0 }, LeftAnkle = { 10, 0, 0 }, root = { pitch = -12, y = -0.12 } },
		{ t = 0.3, RightShoulder = { 164, 0, 10 }, LeftShoulder = { 164, 0, -10 }, RightElbow = { 16, 0, 0 }, LeftElbow = { 16, 0, 0 }, Waist = { 2, 0, 0 }, Neck = { 22, 0, 0 }, RightHip = { -6, 0, 3 }, LeftHip = { -2, 0, -3 }, RightKnee = { -14, 0, 0 }, LeftKnee = { -22, 0, 0 }, RightAnkle = { 24, 0, 0 }, LeftAnkle = { 24, 0, 0 }, root = { pitch = 3, y = 0 } },
		{ t = 0.45, RightHip = { 18, 0, 3 }, LeftHip = { 12, 0, -3 }, RightKnee = { -26, 0, 0 }, LeftKnee = { -34, 0, 0 }, root = { pitch = -2 } },
		{ t = 0.55, reset = true, Neck = { 22, -6, 0 } },
	} },

	-- leap to a hold above: wind up (pull in, feet planted on the wall), launch fully stretched, reach
	leapup = { length = 0.48, next = "catch", fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.1, RightShoulder = { 150, 0, 16 }, LeftShoulder = { 150, 0, -16 }, RightElbow = { 70, 0, 0 }, LeftElbow = { 70, 0, 0 }, Waist = { 10, 0, 0 }, Neck = { 30, 0, 0 }, RightHip = { 60, 0, 3 }, LeftHip = { 48, 0, -3 }, RightKnee = { -95, 0, 0 }, LeftKnee = { -85, 0, 0 }, RightAnkle = { 5, 0, 0 }, LeftAnkle = { 5, 0, 0 }, root = { pitch = 5 } },
		{ t = 0.22, RightShoulder = { 176, 0, 12 }, LeftShoulder = { 176, 0, -12 }, RightElbow = { 0, 0, 0 }, LeftElbow = { 0, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { -8, 0, 0 }, Neck = { 34, 0, 0 }, RightHip = { -14, 0, 4 }, LeftHip = { -4, 0, -4 }, RightKnee = { -8, 0, 0 }, LeftKnee = { -20, 0, 0 }, RightAnkle = { 35, 0, 0 }, LeftAnkle = { 35, 0, 0 }, root = { pitch = 0 } },
		{ t = 0.4, RightShoulder = { 172, 0, 14 }, LeftShoulder = { 170, 0, -14 }, Waist = { -4, 0, 0 }, RightHip = { 4, 0, 4 }, LeftHip = { 10, 0, -4 }, RightKnee = { -24, 0, 0 }, LeftKnee = { -40, 0, 0 }, RightAnkle = { 28, 0, 0 }, LeftAnkle = { 28, 0, 0 } },
		key(0.48, CATCH, { RightWrist = { -15, 0, 0 }, LeftWrist = { -15, 0, 0 } }),
	} },

	-- leap sideways to the right (mirrored for left): lean away and push off, then the leading arm reaches up and across
	-- for the next hold while the other stays up by the head (no arms flung out wide), and both take the hold
	leapside = { length = 0.54, next = "catch", fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.1, RightShoulder = { 158, 0, 4 }, LeftShoulder = { 154, 0, -12 }, RightElbow = { 45, 0, 0 }, LeftElbow = { 55, 0, 0 }, Waist = { 8, 0, -8 }, Neck = { 22, -22, 0 }, RightHip = { 40, 0, -8 }, LeftHip = { 52, 0, -14 }, RightKnee = { -80, 0, 0 }, LeftKnee = { -92, 0, 0 }, root = { roll = -6, y = 0.1 } },
		{ t = 0.26, RightShoulder = { 142, 0, 46 }, RightElbow = { 10, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 150, 0, 12 }, LeftElbow = { 30, 0, 0 }, LeftWrist = { -10, 0, 0 }, Waist = { -4, 0, 8 }, Neck = { 20, -24, 0 }, RightHip = { -6, 0, 14 }, LeftHip = { 6, 0, 6 }, RightKnee = { -12, 0, 0 }, LeftKnee = { -30, 0, 0 }, RightAnkle = { 30, 0, 0 }, LeftAnkle = { 30, 0, 0 }, root = { roll = 8, y = 0 } },
		{ t = 0.44, RightShoulder = { 154, 0, 22 }, RightElbow = { 6, 0, 0 }, LeftShoulder = { 158, 0, 2 }, LeftElbow = { 14, 0, 0 }, Waist = { -2, 0, 4 }, Neck = { 26, -10, 0 }, RightHip = { 8, 0, 8 }, LeftHip = { 14, 0, 0 }, RightKnee = { -20, 0, 0 }, LeftKnee = { -36, 0, 0 }, root = { roll = 4 } },
		key(0.54, CATCH, { RightWrist = { -15, 0, 0 }, LeftWrist = { -15, 0, 0 }, root = { roll = 0 } }),
	} },

	-- nothing in reach: a little bunny hop on the spot
	hop = { length = 0.36, next = "hang", fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.08, RightShoulder = { 155, 0, 14 }, LeftShoulder = { 155, 0, -14 }, RightElbow = { 55, 0, 0 }, LeftElbow = { 55, 0, 0 }, Waist = { 8, 0, 0 }, RightHip = { 45, 0, 3 }, LeftHip = { 40, 0, -3 }, RightKnee = { -70, 0, 0 }, LeftKnee = { -75, 0, 0 } },
		key(0.18, CATCH),
		{ t = 0.28, RightElbow = { 30, 0, 0 }, LeftElbow = { 30, 0, 0 }, RightHip = { 28, 0, 3 }, LeftHip = { 22, 0, -3 }, RightKnee = { -40, 0, 0 }, LeftKnee = { -46, 0, 0 }, root = { pitch = -5 } },
		{ t = 0.36, reset = true, Neck = { 22, -6, 0 } },
	} },

	-- dead end with a hold in leaping range: stretch the leading arm toward it
	reachside = { length = 1.4, loop = true, fade = 0.18, keys = {
		{ t = 0, RightShoulder = { 112, 0, 68 }, RightElbow = { 4, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 166, 0, -14 }, LeftElbow = { 10, 0, 0 }, Waist = { 4, 0, 6 }, Neck = { 16, -30, 0 }, RightHip = { 10, 0, 10 }, LeftHip = { 10, 0, 2 }, root = { roll = 3 } },
		{ t = 0.7, RightShoulder = { 108, 0, 74 }, RightElbow = { 0, 0, 0 }, Waist = { 4, 0, 8 }, Neck = { 14, -34, 0 }, RightHip = { 6, 0, 14 }, root = { roll = 4 } },
	} },

	-- swinging round a corner to the right (mirrored for left)
	corner = { length = 0.32, next = "hang", fade = 0.06, keys = {
		{ t = 0 },
		{ t = 0.14, RightShoulder = { 150, 0, 30 }, RightElbow = { 6, 0, 0 }, LeftShoulder = { 166, 0, -2 }, LeftElbow = { 26, 0, 0 }, Waist = { 4, -14, 4 }, Neck = { 20, -20, 0 }, RightHip = { 16, 0, 10 }, LeftHip = { 12, 0, 4 }, root = { roll = 4 } },
		{ t = 0.32, reset = true, Neck = { 22, -6, 0 } },
	} },

	-- pulling up onto the top. Driven by the climb's progress (0..1), not by time.
	mantle = { length = 1.0, driven = true, fade = 0.08, keys = {
		{ t = 0 },
		{ t = 0.25, RightShoulder = { 95, 0, 24 }, LeftShoulder = { 95, 0, -24 }, RightElbow = { 100, 0, 0 }, LeftElbow = { 100, 0, 0 }, RightWrist = { -40, 0, 0 }, LeftWrist = { -40, 0, 0 }, Waist = { 20, 0, 0 }, Neck = { 12, 0, 0 }, RightHip = { 40, 0, 3 }, LeftHip = { 30, 0, -3 }, RightKnee = { -70, 0, 0 }, LeftKnee = { -60, 0, 0 } },
		-- palms pressing down on the top, right knee coming up onto it
		{ t = 0.5, RightShoulder = { 24, 0, 24 }, LeftShoulder = { 24, 0, -24 }, RightElbow = { 38, 0, 0 }, LeftElbow = { 38, 0, 0 }, RightWrist = { -55, 0, 0 }, LeftWrist = { -55, 0, 0 }, Waist = { 30, 0, 0 }, Neck = { 0, 0, 0 }, RightHip = { 95, 0, 6 }, RightKnee = { -120, 0, 0 }, LeftHip = { 10, 0, -3 }, LeftKnee = { -30, 0, 0 }, RightAnkle = { 0, 0, 0 } },
		-- arms locked out, stepping up
		{ t = 0.75, RightShoulder = { 8, 0, 18 }, LeftShoulder = { 8, 0, -18 }, RightElbow = { 12, 0, 0 }, LeftElbow = { 12, 0, 0 }, RightWrist = { -30, 0, 0 }, LeftWrist = { -30, 0, 0 }, Waist = { 22, 0, 0 }, Neck = { -4, 0, 0 }, RightHip = { 70, 0, 4 }, RightKnee = { -80, 0, 0 }, LeftHip = { 40, 0, -3 }, LeftKnee = { -70, 0, 0 }, LeftAnkle = { 0, 0, 0 } },
		{ t = 1.0, RightShoulder = { 8, 0, 6 }, LeftShoulder = { 8, 0, -6 }, RightElbow = { 12, 0, 0 }, LeftElbow = { 12, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { 4, 0, 0 }, Neck = { 0, 0, 0 }, RightHip = { 6, 0, 0 }, LeftHip = { 2, 0, 0 }, RightKnee = { -8, 0, 0 }, LeftKnee = { -4, 0, 0 }, RightAnkle = { 0, 0, 0 }, LeftAnkle = { 0, 0, 0 } },
	} },

	-- kick off the wall: crouch with feet planted, explode out arms wide, tuck for the landing
	eject = { length = 0.72, fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.12, RightShoulder = { 150, 0, 12 }, LeftShoulder = { 150, 0, -12 }, RightElbow = { 80, 0, 0 }, LeftElbow = { 80, 0, 0 }, Waist = { 14, 0, 0 }, Neck = { 20, 0, 0 }, RightHip = { 90, 0, 4 }, LeftHip = { 85, 0, -4 }, RightKnee = { -115, 0, 0 }, LeftKnee = { -110, 0, 0 }, RightAnkle = { 0, 0, 0 }, LeftAnkle = { 0, 0, 0 }, root = { z = -0.15, y = 0.1, pitch = 4 } },
		{ t = 0.26, RightShoulder = { 25, 0, 70 }, LeftShoulder = { 25, 0, -70 }, RightElbow = { 10, 0, 0 }, LeftElbow = { 10, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { -12, 0, 0 }, Neck = { -8, 0, 0 }, RightHip = { -20, 0, 6 }, LeftHip = { -30, 0, -6 }, RightKnee = { -20, 0, 0 }, LeftKnee = { -10, 0, 0 }, RightAnkle = { 20, 0, 0 }, LeftAnkle = { 20, 0, 0 }, root = { z = 0, y = 0, pitch = 0 } },
		{ t = 0.5, RightShoulder = { 35, 0, 35 }, LeftShoulder = { 35, 0, -35 }, RightElbow = { 40, 0, 0 }, LeftElbow = { 40, 0, 0 }, Waist = { 10, 0, 0 }, Neck = { 6, 0, 0 }, RightHip = { 50, 0, 4 }, LeftHip = { 45, 0, -4 }, RightKnee = { -70, 0, 0 }, LeftKnee = { -65, 0, 0 } },
		{ t = 0.72, RightShoulder = { 20, 0, 20 }, LeftShoulder = { 20, 0, -20 }, RightElbow = { 25, 0, 0 }, LeftElbow = { 25, 0, 0 }, Waist = { 6, 0, 0 }, Neck = { 0, 0, 0 }, RightHip = { 30, 0, 2 }, LeftHip = { 26, 0, -2 }, RightKnee = { -40, 0, 0 }, LeftKnee = { -38, 0, 0 } },
	} },

	-- jump down to a hold below: small pull-up, let go, drop with the arms up, catch
	leapdown = { length = 0.42, next = "catch", fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.07, RightShoulder = { 158, 0, 10 }, LeftShoulder = { 158, 0, -10 }, RightElbow = { 48, 0, 0 }, LeftElbow = { 48, 0, 0 }, RightHip = { 30, 0, 3 }, LeftHip = { 22, 0, -3 }, RightKnee = { -50, 0, 0 }, LeftKnee = { -42, 0, 0 }, root = { y = 0.1 } },
		{ t = 0.16, RightShoulder = { 176, 0, 18 }, LeftShoulder = { 176, 0, -18 }, RightElbow = { 4, 0, 0 }, LeftElbow = { 4, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { -6, 0, 0 }, Neck = { -8, 0, 0 }, RightHip = { -6, 0, 4 }, LeftHip = { 2, 0, -4 }, RightKnee = { -6, 0, 0 }, LeftKnee = { -14, 0, 0 }, RightAnkle = { 32, 0, 0 }, LeftAnkle = { 32, 0, 0 }, root = { y = 0 } },
		{ t = 0.34, RightShoulder = { 172, 0, 14 }, LeftShoulder = { 172, 0, -14 }, RightElbow = { 2, 0, 0 }, LeftElbow = { 2, 0, 0 }, Neck = { 26, 0, 0 }, RightHip = { 4, 0, 4 }, LeftHip = { 10, 0, -4 }, RightKnee = { -18, 0, 0 }, LeftKnee = { -30, 0, 0 } },
		key(0.42, CATCH, { RightWrist = { -15, 0, 0 }, LeftWrist = { -15, 0, 0 } }),
	} },

	-- short climbs between close holds (driven by the move's progress). Authored right hand first; mirrored for left.
	climbup = { length = 1, driven = true, fade = 0.06, keys = {
		{ t = 0 },
		{ t = 0.32, RightShoulder = { 179, 0, 6 }, RightElbow = { 0, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 148, 0, -12 }, LeftElbow = { 52, 0, 0 }, Waist = { 8, 0, -3 }, Neck = { 36, 0, 0 }, RightHip = { 58, 0, 4 }, RightKnee = { -88, 0, 0 }, LeftHip = { 12, 0, -3 }, LeftKnee = { -26, 0, 0 }, root = { y = -0.35 } },
		{ t = 0.62, RightShoulder = { 150, 0, 12 }, RightElbow = { 48, 0, 0 }, RightWrist = { -15, 0, 0 }, LeftShoulder = { 179, 0, -6 }, LeftElbow = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { 8, 0, 3 }, Neck = { 30, 0, 0 }, RightHip = { 20, 0, 3 }, RightKnee = { -40, 0, 0 }, LeftHip = { 55, 0, -4 }, LeftKnee = { -85, 0, 0 }, root = { y = -0.15 } },
		{ t = 1, reset = true, Neck = { 22, -6, 0 } },
	} },
	climbdown = { length = 1, driven = true, fade = 0.06, keys = {
		{ t = 0 },
		{ t = 0.35, RightShoulder = { 148, 0, 16 }, RightElbow = { 62, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 170, 0, -8 }, LeftElbow = { 6, 0, 0 }, Neck = { 6, 0, 0 }, Waist = { 6, 0, 2 }, RightHip = { -4, 0, 4 }, RightKnee = { -10, 0, 0 }, LeftHip = { 32, 0, -3 }, LeftKnee = { -58, 0, 0 }, root = { y = 0.3 } },
		{ t = 0.66, RightShoulder = { 170, 0, 8 }, RightElbow = { 6, 0, 0 }, RightWrist = { -15, 0, 0 }, LeftShoulder = { 148, 0, -16 }, LeftElbow = { 62, 0, 0 }, LeftWrist = { 0, 0, 0 }, Neck = { 12, 0, 0 }, Waist = { 6, 0, -2 }, RightHip = { 32, 0, 3 }, RightKnee = { -58, 0, 0 }, LeftHip = { -4, 0, -4 }, LeftKnee = { -10, 0, 0 }, root = { y = 0.15 } },
		{ t = 1, reset = true, Neck = { 22, -6, 0 } },
	} },
	climbside = { length = 1, driven = true, fade = 0.06, keys = {
		{ t = 0 },
		{ t = 0.3, RightShoulder = { 140, 0, 46 }, RightElbow = { 10, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 166, 0, -4 }, LeftElbow = { 36, 0, 0 }, Waist = { 4, 0, -8 }, Neck = { 20, -26, 0 }, RightHip = { 10, 0, 18 }, LeftHip = { 20, 0, -2 }, RightKnee = { -20, 0, 0 }, LeftKnee = { -42, 0, 0 }, root = { roll = -5 } },
		{ t = 0.65, RightShoulder = { 162, 0, 14 }, RightElbow = { 26, 0, 0 }, RightWrist = { -15, 0, 0 }, LeftShoulder = { 150, 0, 12 }, LeftElbow = { 30, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { 5, 0, 6 }, Neck = { 22, -10, 0 }, RightHip = { 16, 0, 8 }, LeftHip = { 6, 0, 4 }, RightKnee = { -24, 0, 0 }, LeftKnee = { -30, 0, 0 }, root = { roll = 4 } },
		{ t = 1, reset = true, Neck = { 22, -6, 0 } },
	} },

	-- a hold above is in leaping range: reach up toward it
	reachup = { length = 1.4, loop = true, fade = 0.18, keys = {
		{ t = 0, RightShoulder = { 179, 0, 4 }, RightElbow = { 0, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 158, 0, -10 }, LeftElbow = { 24, 0, 0 }, Waist = { -4, 0, 0 }, Neck = { 40, 0, 0 }, RightHip = { 8, 0, 4 }, LeftHip = { 16, 0, -3 }, root = { y = -0.05 } },
		{ t = 0.7, RightShoulder = { 178, 0, 8 }, Neck = { 42, 5, 0 }, RightHip = { 4, 0, 5 }, LeftHip = { 20, 0, -3 } },
	} },

	-- pipes: hand over hand, driven by the distance climbed (plays backwards going down)
	pole = { length = 1, loop = true, phaseDriven = true, fade = 0.12, keys = { key(0, POLE_A), key(0.5, POLE_B) } },
	poleidle = { length = 2.4, loop = true, fade = 0.15, keys = {
		key(0, POLE_A),
		key(1.2, POLE_A, { Waist = { 10, 0, 0 }, Neck = { 20, 6, 0 }, RightHip = { 58, 0, -8 }, LeftHip = { 30, 0, 8 } }),
	} },
	-- ladders: same idea, hands on the rails
	ladder = { length = 1, loop = true, phaseDriven = true, fade = 0.12, keys = { key(0, LADDER_A), key(0.5, LADDER_B) } },
	ladderidle = { length = 2.4, loop = true, fade = 0.15, keys = {
		key(0, LADDER_MID),
		key(1.2, LADDER_MID, { Waist = { 8, 0, 0 }, Neck = { 18, 6, 0 } }),
	} },

	-- swinging on a rope (the body itself is tilted along the rope by the controller)
	rope = { length = 2.0, loop = true, fade = 0.1, keys = {
		key(0, ROPE_A),
		key(1.0, ROPE_A, { RightHip = { 18, 0, 4 }, LeftHip = { 26, 0, -4 }, RightKnee = { -52, 0, 0 }, LeftKnee = { -46, 0, 0 }, Neck = { 24, 4, 0 } }),
	} },

	-- driving a piton into the rock (wind up, stab), then hanging off it one-handed
	pitonstab = { length = 0.32, next = "pitonhang", fade = 0.05, keys = {
		{ t = 0, RightShoulder = { 130, 0, 40 }, RightElbow = { 80, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftShoulder = { 120, 0, -30 }, LeftElbow = { 40, 0, 0 }, Neck = { 28, -10, 0 }, RightHip = { 30, 0, 6 }, LeftHip = { 20, 0, -6 }, RightKnee = { -50, 0, 0 }, LeftKnee = { -40, 0, 0 } },
		{ t = 0.12, RightShoulder = { 176, 0, 6 }, RightElbow = { 2, 0, 0 }, LeftShoulder = { 90, 0, -40 }, LeftElbow = { 30, 0, 0 }, root = { y = -0.15, x = -0.3 } },
		{ t = 0.32, RightShoulder = { 172, 0, 2 }, RightElbow = { 10, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 70, 0, -45 }, LeftElbow = { 30, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { 6, 8, -4 }, Neck = { 20, 10, 0 }, RightHip = { 16, 0, 6 }, LeftHip = { 8, 0, -8 }, RightKnee = { -26, 0, 0 }, LeftKnee = { -36, 0, 0 }, root = { y = 0, x = -0.45, roll = 3 } },
	} },
	pitonhang = { length = 2.6, loop = true, fade = 0.15, keys = {
		{ t = 0, RightShoulder = { 172, 0, 2 }, RightElbow = { 10, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 70, 0, -45 }, LeftElbow = { 30, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { 6, 8, -4 }, Neck = { 20, 10, 0 }, RightHip = { 16, 0, 6 }, LeftHip = { 8, 0, -8 }, RightKnee = { -26, 0, 0 }, LeftKnee = { -36, 0, 0 }, root = { x = -0.45, roll = 3 } },
		{ t = 1.3, LeftShoulder = { 78, 0, -40 }, Waist = { 6, 10, -3 }, Neck = { 24, 14, 0 }, RightHip = { 20, 0, 4 }, LeftHip = { 12, 0, -6 }, root = { x = -0.45, roll = 4, pitch = -1 } },
	} },

	-- the hold is crumbling: scrabbling for grip, legs kicking
	struggle = { length = 0.6, loop = true, fade = 0.1, keys = {
		{ t = 0, RightShoulder = { 168, 0, 14 }, RightElbow = { 30, 0, 0 }, LeftShoulder = { 160, 0, -6 }, LeftElbow = { 10, 0, 0 }, RightHip = { 40, 0, 4 }, RightKnee = { -70, 0, 0 }, LeftHip = { -8, 0, -4 }, LeftKnee = { -10, 0, 0 }, Neck = { 30, -8, 0 }, root = { roll = -2, y = -0.05 } },
		{ t = 0.3, RightShoulder = { 160, 0, 6 }, RightElbow = { 10, 0, 0 }, LeftShoulder = { 168, 0, -14 }, LeftElbow = { 30, 0, 0 }, RightHip = { -8, 0, 4 }, RightKnee = { -10, 0, 0 }, LeftHip = { 40, 0, -4 }, LeftKnee = { -70, 0, 0 }, Neck = { 30, 8, 0 }, root = { roll = 2, y = -0.12 } },
	} },

	-- reach over the edge, grab whoever is standing there, and yank them down past you
	takedown = { length = 0.75, next = "hang", fade = 0.05, keys = {
		{ t = 0 },
		{ t = 0.14, RightShoulder = { 178, 0, 10 }, RightElbow = { 0, 0, 0 }, RightWrist = { 20, 0, 0 }, LeftShoulder = { 165, 0, -8 }, Neck = { 40, 0, 0 }, RightHip = { 40, 0, 3 }, LeftHip = { 30, 0, -3 }, RightKnee = { -70, 0, 0 }, LeftKnee = { -60, 0, 0 }, root = { y = 0.25 } },
		{ t = 0.3, RightShoulder = { 176, 0, 14 }, RightElbow = { 30, 0, 0 }, root = { y = 0.3 } },
		{ t = 0.5, RightShoulder = { 120, 0, 50 }, RightElbow = { 70, 0, 0 }, Waist = { 14, -10, 10 }, Neck = { 10, -20, 0 }, RightHip = { 10, 0, 10 }, LeftHip = { 20, 0, -4 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -40, 0, 0 }, root = { pitch = -10, y = -0.15, roll = -4 } },
		{ t = 0.75, reset = true, Neck = { 22, -6, 0 } },
	} },

	-- hanging one-handed while aiming. Authored aiming to the right (the right arm is pointed at the target by
	-- the controller), mirrored when aiming left. The body turns about the holding hand.
	hangaim = { length = 2.4, loop = true, fade = 0.25, keys = {
		{ t = 0, LeftShoulder = { 170, 0, 6 }, LeftElbow = { 8, 0, 0 }, LeftWrist = { -12, 0, 0 }, RightShoulder = { 90, 0, 30 }, RightElbow = { 0, 0, 0 }, RightWrist = { 0, 0, 0 }, Waist = { 4, -18, -3 }, Neck = { 12, -16, 0 }, RightHip = { 22, 0, 10 }, LeftHip = { 8, 0, -2 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -24, 0, 0 }, root = { x = -0.4, yaw = -32 } },
		{ t = 1.2, Waist = { 5, -20, -3 }, RightHip = { 18, 0, 12 }, LeftHip = { 12, 0, -2 }, RightKnee = { -34, 0, 0 }, LeftKnee = { -28, 0, 0 }, root = { x = -0.4, yaw = -34, pitch = -1 } },
	} },

	-- letting go: arms stay up a moment, then flail out as you fall
	-- the wall gives way under you: the grip tears loose (arms jerk up, eyes go down), arms fling out...
	slip = { length = 0.4, fade = 0.04, next = "fall", keys = {
		{ t = 0 },
		{ t = 0.1, RightShoulder = { 178, 0, 8 }, LeftShoulder = { 178, 0, -8 }, RightElbow = { 0, 0, 0 }, LeftElbow = { 0, 0, 0 }, RightWrist = { 20, 0, 0 }, LeftWrist = { 20, 0, 0 }, Waist = { -10, 0, 0 }, Neck = { -24, 0, 0 }, RightHip = { -4, 0, 3 }, LeftHip = { -2, 0, -3 }, RightKnee = { -6, 0, 0 }, LeftKnee = { -8, 0, 0 } },
		{ t = 0.4, RightShoulder = { 140, 0, 55 }, LeftShoulder = { 120, 0, -62 }, RightElbow = { 25, 0, 0 }, LeftElbow = { 32, 0, 0 }, RightWrist = { 10, 0, 0 }, LeftWrist = { -5, 0, 0 }, Waist = { -14, 4, 0 }, Neck = { -28, 0, 0 }, RightHip = { 6, 0, 6 }, LeftHip = { 0, 0, -7 }, RightKnee = { -16, 0, 0 }, LeftKnee = { -12, 0, 0 }, RightAnkle = { 15, 0, 0 }, LeftAnkle = { 12, 0, 0 } },
	} },
	-- ...and you fall: arms reaching and grabbing at the air above you, back arched, looking down at what's coming.
	-- The legs just hang loose, trailing a little - no kicking
	fall = { length = 1.6, fade = 0.2, loop = true, keys = {
		{ t = 0, RightShoulder = { 150, 0, 50 }, LeftShoulder = { 112, 0, -70 }, RightElbow = { 30, 0, 0 }, LeftElbow = { 20, 0, 0 }, RightWrist = { 15, 0, 0 }, LeftWrist = { -10, 0, 0 }, Waist = { -14, 5, 0 }, Neck = { -26, -4, 0 }, RightHip = { 6, 0, 7 }, LeftHip = { -2, 0, -8 }, RightKnee = { -18, 0, 0 }, LeftKnee = { -10, 0, 0 }, RightAnkle = { 15, 0, 0 }, LeftAnkle = { 12, 0, 0 } },
		{ t = 0.55, RightShoulder = { 118, 0, 72 }, LeftShoulder = { 152, 0, -46 }, RightElbow = { 18, 0, 0 }, LeftElbow = { 36, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 15, 0, 0 }, Waist = { -11, -2, 0 }, Neck = { -23, 2, 0 }, RightHip = { 1, 0, 8 }, LeftHip = { 5, 0, -6 }, RightKnee = { -12, 0, 0 }, LeftKnee = { -20, 0, 0 }, RightAnkle = { 12, 0, 0 }, LeftAnkle = { 16, 0, 0 } },
		{ t = 1.1, RightShoulder = { 132, 0, 62 }, LeftShoulder = { 128, 0, -64 }, RightElbow = { 26, 0, 0 }, LeftElbow = { 24, 0, 0 }, RightWrist = { -8, 0, 0 }, LeftWrist = { 5, 0, 0 }, Waist = { -15, -5, 0 }, Neck = { -27, 4, 0 }, RightHip = { 4, 0, 6 }, LeftHip = { 1, 0, -9 }, RightKnee = { -15, 0, 0 }, LeftKnee = { -14, 0, 0 }, RightAnkle = { 14, 0, 0 }, LeftAnkle = { 14, 0, 0 } },
	} },
	drop = { length = 0.45, fade = 0.04, keys = {
		{ t = 0 },
		{ t = 0.15, RightShoulder = { 172, 0, 22 }, LeftShoulder = { 172, 0, -22 }, RightElbow = { 6, 0, 0 }, LeftElbow = { 6, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { -4, 0, 0 }, Neck = { -12, 0, 0 }, RightHip = { -4, 0, 4 }, LeftHip = { 4, 0, -4 }, RightKnee = { -6, 0, 0 }, LeftKnee = { -14, 0, 0 } },
		{ t = 0.45, RightShoulder = { 120, 0, 40 }, LeftShoulder = { 120, 0, -40 }, RightElbow = { 20, 0, 0 }, LeftElbow = { 20, 0, 0 }, Neck = { -16, 0, 0 }, RightHip = { 20, 0, 4 }, LeftHip = { 14, 0, -4 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -36, 0, 0 } },
	} },
	-- ON FOOT (the Vault module), both driven by the move's progress (0..1), not by time.
	-- VAULT over waist-high cover, after Uncharted 4's running vault (sandbags / crates in the obstacle-course
	-- footage): 0 taking off, the legs already folding and both arms reaching out for the top, 0.18 diving at it with both hands reaching for the top and the knees snapping up, 0.42 over it - the
	-- right hand planted, the torso pitched forward over it, both knees pulled up to the chest, the left arm out
	-- front for balance - 0.66 the legs unfolding for the far side, 0.86 the right foot reaching for the ground, 1 back into the run
	vault = { length = 1.0, driven = true, fade = 0.06, keys = {
		{ t = 0, RightShoulder = { 85, 0, 10 }, LeftShoulder = { 75, 0, -10 }, RightElbow = { 25, 0, 0 }, LeftElbow = { 30, 0, 0 }, RightWrist = { -20, 0, 0 }, LeftWrist = { -10, 0, 0 },
			Waist = { -8, 0, 0 }, Neck = { 8, 0, 0 }, RightHip = { 30, 0, 3 }, LeftHip = { -10, 0, -3 }, RightKnee = { -100, 0, 0 }, LeftKnee = { -60, 0, 0 }, RightAnkle = { 30, 0, 0 }, LeftAnkle = { 0, 0, 0 } },
		{ t = 0.18, RightShoulder = { 55, 0, 10 }, RightElbow = { 15, 0, 0 }, RightWrist = { -40, 0, 0 }, LeftShoulder = { 55, 0, -14 }, LeftElbow = { 20, 0, 0 }, LeftWrist = { -30, 0, 0 },
			Waist = { -24, 4, 0 }, Neck = { 22, -2, 0 }, RightHip = { 105, 0, -4 }, LeftHip = { 95, 0, -8 }, RightKnee = { -130, 0, 0 }, LeftKnee = { -120, 0, 0 }, RightAnkle = { 35, 0, 0 }, LeftAnkle = { 30, 0, 0 } },
		{ t = 0.42, RightShoulder = { 30, 0, 18 }, RightElbow = { 10, 0, 0 }, RightWrist = { -60, 0, 0 }, LeftShoulder = { 50, 0, -24 }, LeftElbow = { 25, 0, 0 }, LeftWrist = { -15, 0, 0 },
			Waist = { -32, 8, -4 }, Neck = { 28, -6, 2 }, RightHip = { 112, 0, -10 }, LeftHip = { 106, 0, -18 }, RightKnee = { -132, 0, 0 }, LeftKnee = { -126, 0, 0 }, RightAnkle = { 30, 0, 0 }, LeftAnkle = { 30, 0, 0 } },
		{ t = 0.66, RightShoulder = { 20, 0, 22 }, RightElbow = { 15, 0, 0 }, RightWrist = { -40, 0, 0 }, LeftShoulder = { 45, 0, -28 }, LeftElbow = { 30, 0, 0 }, LeftWrist = { -10, 0, 0 },
			Waist = { -20, 5, -2 }, Neck = { 18, -4, 2 }, RightHip = { 60, 0, -6 }, LeftHip = { 45, 0, -10 }, RightKnee = { -55, 0, 0 }, LeftKnee = { -75, 0, 0 }, RightAnkle = { 12, 0, 0 }, LeftAnkle = { 5, 0, 0 } },
		{ t = 0.86, RightShoulder = { -5, 0, 14 }, RightElbow = { 30, 0, 0 }, RightWrist = { -10, 0, 0 }, LeftShoulder = { 30, 0, -18 }, LeftElbow = { 40, 0, 0 }, LeftWrist = { -5, 0, 0 },
			Waist = { -14, 0, 0 }, Neck = { 12, 0, 0 }, RightHip = { 35, 0, 2 }, LeftHip = { 25, 0, -4 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -65, 0, 0 }, RightAnkle = { 15, 0, 0 }, LeftAnkle = { -5, 0, 0 } },
		{ t = 1, RightShoulder = { -15, 0, 8 }, LeftShoulder = { 22, 0, -8 }, RightElbow = { 30, 0, 0 }, LeftElbow = { 40, 0, 0 }, RightWrist = { -5, 0, 0 }, LeftWrist = { -5, 0, 0 },
			Waist = { -8, 0, 0 }, Neck = { 8, 0, 0 }, RightHip = { 5, 0, 2 }, LeftHip = { 30, 0, -2 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -60, 0, 0 }, RightAnkle = { 0, 0, 0 }, LeftAnkle = { 5, 0, 0 } },
	} },
	-- CLAMBER onto something chest high: 0 reaching up for the top, 0.3 hands on it with a hop (feet scrabbling at the face),
	-- 0.55 pressing up over the edge with the right knee coming up, 0.75 the right foot up on it, arms locked out, the
	-- left leg still hanging over the edge, 0.82 its foot kicking up behind, 0.88 the left knee stepping up over the edge as you rise, 1 standing
	-- (a waist-high one starts at about 0.18)
	clamber = { length = 1.0, driven = true, fade = 0.06, keys = {
		{ t = 0, RightShoulder = { 95, 0, 14 }, LeftShoulder = { 95, 0, -14 }, RightElbow = { 40, 0, 0 }, LeftElbow = { 40, 0, 0 }, RightWrist = { -25, 0, 0 }, LeftWrist = { -25, 0, 0 },
			Waist = { -4, 0, 0 }, Neck = { 14, 0, 0 }, RightHip = { 20, 0, 3 }, LeftHip = { 5, 0, -3 }, RightKnee = { -30, 0, 0 }, LeftKnee = { -15, 0, 0 }, RightAnkle = { 5, 0, 0 }, LeftAnkle = { -5, 0, 0 } },
		{ t = 0.3, RightShoulder = { 100, 0, 22 }, LeftShoulder = { 100, 0, -22 }, RightElbow = { 95, 0, 0 }, LeftElbow = { 95, 0, 0 }, RightWrist = { -45, 0, 0 }, LeftWrist = { -45, 0, 0 },
			Waist = { -10, 0, 0 }, Neck = { 18, 0, 0 }, RightHip = { 15, 0, 4 }, LeftHip = { 5, 0, -4 }, RightKnee = { -80, 0, 0 }, LeftKnee = { -55, 0, 0 }, RightAnkle = { -10, 0, 0 }, LeftAnkle = { -10, 0, 0 } },
		-- 0.47: still pulling up with the legs under you - the right knee only comes up once the hips are near the top
		{ t = 0.47, RightShoulder = { 56, 0, 22 }, LeftShoulder = { 56, 0, -22 }, RightElbow = { 61, 0, 0 }, LeftElbow = { 61, 0, 0 }, RightWrist = { -55, 0, 0 }, LeftWrist = { -55, 0, 0 },
			Waist = { -18, 0, 0 }, Neck = { 25, 0, 0 }, RightHip = { 32, 0, 5 }, LeftHip = { 12, 0, -4 }, RightKnee = { -100, 0, 0 }, LeftKnee = { -48, 0, 0 }, RightAnkle = { -5, 0, 0 }, LeftAnkle = { -16, 0, 0 } },
		{ t = 0.55, RightShoulder = { 35, 0, 22 }, LeftShoulder = { 35, 0, -22 }, RightElbow = { 45, 0, 0 }, LeftElbow = { 45, 0, 0 }, RightWrist = { -60, 0, 0 }, LeftWrist = { -60, 0, 0 },
			Waist = { -22, 0, 0 }, Neck = { 28, 0, 0 }, RightHip = { 108, 0, 6 }, LeftHip = { 20, 0, -4 }, RightKnee = { -145, 0, 0 }, LeftKnee = { -45, 0, 0 }, RightAnkle = { 30, 0, 0 }, LeftAnkle = { -20, 0, 0 } },
		{ t = 0.75, RightShoulder = { 5, 0, 18 }, LeftShoulder = { 5, 0, -18 }, RightElbow = { 15, 0, 0 }, LeftElbow = { 15, 0, 0 }, RightWrist = { -45, 0, 0 }, LeftWrist = { -45, 0, 0 },
			Waist = { -16, 0, 0 }, Neck = { 20, 0, 0 }, RightHip = { 105, 0, 4 }, LeftHip = { -20, 0, -3 }, RightKnee = { -146, 0, 0 }, LeftKnee = { -35, 0, 0 }, RightAnkle = { 35, 0, 0 }, LeftAnkle = { -50, 0, 0 } },
		{ t = 0.82, RightShoulder = { 3, 0, 14 }, LeftShoulder = { 3, 0, -14 }, RightElbow = { 17, 0, 0 }, LeftElbow = { 17, 0, 0 }, RightWrist = { -30, 0, 0 }, LeftWrist = { -30, 0, 0 },
			Waist = { -12, 0, 0 }, Neck = { 15, 0, 0 }, RightHip = { 75, 0, 3 }, LeftHip = { -5, 0, -3 }, RightKnee = { -108, 0, 0 }, LeftKnee = { -115, 0, 0 }, RightAnkle = { 25, 0, 0 }, LeftAnkle = { 0, 0, 0 } },
		{ t = 0.88, RightShoulder = { 0, 0, 10 }, LeftShoulder = { 0, 0, -10 }, RightElbow = { 20, 0, 0 }, LeftElbow = { 20, 0, 0 }, RightWrist = { -15, 0, 0 }, LeftWrist = { -15, 0, 0 },
			Waist = { -8, 0, 0 }, Neck = { 10, 0, 0 }, RightHip = { 40, 0, 2 }, LeftHip = { 62, 0, -2 }, RightKnee = { -50, 0, 0 }, LeftKnee = { -110, 0, 0 }, RightAnkle = { 5, 0, 0 }, LeftAnkle = { 46, 0, 0 } }, -- (the left foot comes down level: hip + knee + ankle ~ 0)
		{ t = 1, RightShoulder = { 4, 0, 6 }, LeftShoulder = { 4, 0, -6 }, RightElbow = { 14, 0, 0 }, LeftElbow = { 14, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 },
			Waist = { -2, 0, 0 }, Neck = { 4, 0, 0 }, RightHip = { 6, 0, 1 }, LeftHip = { 3, 0, -1 }, RightKnee = { -10, 0, 0 }, LeftKnee = { -6, 0, 0 }, RightAnkle = { 2, 0, 0 }, LeftAnkle = { 2, 0, 0 } },
	} },
	-- ROLL (Uncharted 1's circle-while-moving roll): crouching into it, diving forward with the hands reaching for the
	-- ground, tucked tight on the back (chin down, knees to the chest) as you go over, coming over onto your feet and
	-- rising out of it ready to run. The body's turn head over heels is the move's own (Vault's tilt); this is the shape
	-- of the body through it. Driven by the move's progress (0..1)
	roll = { length = 1.0, driven = true, fade = 0.06, keys = {
		{ t = 0, RightShoulder = { 70, 0, 12 }, LeftShoulder = { 70, 0, -12 }, RightElbow = { 35, 0, 0 }, LeftElbow = { 35, 0, 0 },
			Waist = { -15, 0, 0 }, Neck = { -10, 0, 0 }, RightHip = { 45, 0, 3 }, LeftHip = { 35, 0, -3 }, RightKnee = { -60, 0, 0 }, LeftKnee = { -50, 0, 0 },
			RightAnkle = { 15, 0, 0 }, LeftAnkle = { 15, 0, 0 } },
		{ t = 0.18, RightShoulder = { 80, 0, 18 }, LeftShoulder = { 80, 0, -18 }, RightElbow = { 45, 0, 0 }, LeftElbow = { 45, 0, 0 },
			Waist = { -45, 0, 0 }, Neck = { -45, 0, 0 }, RightHip = { 70, 0, 4 }, LeftHip = { 55, 0, -4 }, RightKnee = { -80, 0, 0 }, LeftKnee = { -70, 0, 0 },
			RightAnkle = { -10, 0, 0 }, LeftAnkle = { -10, 0, 0 } },
		{ t = 0.45, RightShoulder = { 45, 0, 25 }, LeftShoulder = { 45, 0, -25 }, RightElbow = { 110, 0, 0 }, LeftElbow = { 110, 0, 0 },
			Waist = { -65, 0, 0 }, Neck = { -60, 0, 0 }, RightHip = { 120, 0, 5 }, LeftHip = { 115, 0, -5 }, RightKnee = { -140, 0, 0 }, LeftKnee = { -135, 0, 0 },
			RightAnkle = { 10, 0, 0 }, LeftAnkle = { 10, 0, 0 } },
		{ t = 0.7, RightShoulder = { 40, 0, 20 }, LeftShoulder = { 40, 0, -20 }, RightElbow = { 80, 0, 0 }, LeftElbow = { 80, 0, 0 },
			Waist = { -50, 0, 0 }, Neck = { -35, 0, 0 }, RightHip = { 105, 0, 4 }, LeftHip = { 90, 0, -4 }, RightKnee = { -130, 0, 0 }, LeftKnee = { -115, 0, 0 },
			RightAnkle = { 25, 0, 0 }, LeftAnkle = { 25, 0, 0 } },
		{ t = 0.88, RightShoulder = { 25, 0, 15 }, LeftShoulder = { 25, 0, -15 }, RightElbow = { 40, 0, 0 }, LeftElbow = { 40, 0, 0 },
			Waist = { -20, 0, 0 }, Neck = { -5, 0, 0 }, RightHip = { 55, 0, 3 }, LeftHip = { 40, 0, -3 }, RightKnee = { -70, 0, 0 }, LeftKnee = { -55, 0, 0 },
			RightAnkle = { 15, 0, 0 }, LeftAnkle = { 15, 0, 0 } },
		{ t = 1, RightShoulder = { 10, 0, 8 }, LeftShoulder = { 10, 0, -8 }, RightElbow = { 25, 0, 0 }, LeftElbow = { 25, 0, 0 }, RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 },
			Waist = { -6, 0, 0 }, Neck = { 2, 0, 0 }, RightHip = { 18, 0, 1 }, LeftHip = { 8, 0, -1 }, RightKnee = { -25, 0, 0 }, LeftKnee = { -15, 0, 0 },
			RightAnkle = { 5, 0, 0 }, LeftAnkle = { 5, 0, 0 } },
	} },
	-- SLIDE down ground too steep to stand on: facing down it, knees well bent, the feet about under the hips (the slope
	-- rises close behind you and falls away ahead, so a foot further out couldn't reach it), the left a little ahead,
	-- the upper body turned a little side-on, arms out for balance, eyes down the slope. The arms ride the bumps a
	-- little. (The controller lowers the body and plants the feet on the slope.)
	slide = { length = 1.2, loop = true, fade = 0.15, keys = {
		{ t = 0, RightShoulder = { 32, 0, 62 }, LeftShoulder = { 40, 0, -70 }, RightElbow = { 30, 0, 0 }, LeftElbow = { 22, 0, 0 },
			RightWrist = { 0, 0, 0 }, LeftWrist = { 0, 0, 0 }, Waist = { -10, 14, 0 }, Neck = { -10, -12, 0 },
			RightHip = { 55, 0, 6 }, LeftHip = { 40, 0, -8 }, RightKnee = { -115, 0, 0 }, LeftKnee = { -75, 0, 0 },
			RightAnkle = { 20, 0, 0 }, LeftAnkle = { -15, 0, 0 } },
		{ t = 0.6, RightShoulder = { 38, 0, 70 }, LeftShoulder = { 33, 0, -62 }, RightElbow = { 24, 0, 0 }, LeftElbow = { 30, 0, 0 },
			Waist = { -8, 12, -3 }, Neck = { -9, -10, 2 },
			RightHip = { 57, 0, 6 }, LeftHip = { 38, 0, -8 }, RightKnee = { -118, 0, 0 }, LeftKnee = { -72, 0, 0 } },
	} },
}
Anim.CLIPS = CLIPS

---------------------------------------------------------------- preprocessing: fill keys + spline tangents
for _, clip in CLIPS do
	local frames, prev = {}, nil
	for _, k in clip.keys do
		local src = if k.reset then nil else prev
		local f = { t = k.t, j = {}, r = {} }
		for _, jn in JOINTS do
			local v = k[jn] or (src and src.j[jn]) or BASE[jn]
			f.j[jn] = { v[1], v[2], v[3] }
		end
		for _, rn in ROOT do
			f.r[rn] = (k.root and k.root[rn]) or (src and src.r[rn]) or 0
		end
		table.insert(frames, f)
		prev = f
	end
	if clip.loop then
		table.insert(frames, { t = clip.length, j = frames[1].j, r = frames[1].r })
	end
	local n = #frames
	for i, f in frames do
		local pf, nf, tp, tn
		if clip.loop then
			pf = if i == 1 then frames[n - 1] else frames[i - 1]
			nf = if i == n then frames[2] else frames[i + 1]
			tp = if i == 1 then frames[n - 1].t - clip.length else pf.t
			tn = if i == n then frames[2].t + clip.length else nf.t
		else
			pf, nf = frames[math.max(i - 1, 1)], frames[math.min(i + 1, n)]
			tp, tn = pf.t, nf.t
		end
		local flatEnd = not clip.loop and (i == 1 or i == n)
		local span = tn - tp
		f.mj, f.mr = {}, {}
		for _, jn in JOINTS do
			local m = { 0, 0, 0 }
			if not flatEnd and span > 1e-4 then
				for c = 1, 3 do
					m[c] = (nf.j[jn][c] - pf.j[jn][c]) / span
				end
			end
			f.mj[jn] = m
		end
		for _, rn in ROOT do
			f.mr[rn] = if (not flatEnd and span > 1e-4) then (nf.r[rn] - pf.r[rn]) / span else 0
		end
	end
	clip.frames = frames
end

---------------------------------------------------------------- sampling
local rad = math.rad

local function herm(p0, m0, p1, m1, h, s)
	local s2 = s * s
	local s3 = s2 * s
	return (2 * s3 - 3 * s2 + 1) * p0 + (s3 - 2 * s2 + s) * h * m0 + (-2 * s3 + 3 * s2) * p1 + (s3 - s2) * h * m1
end

-- writes joint CFrames into outJ (by joint name) and root motion numbers into outR
function Anim.sample(name, t, dir, outJ, outR)
	local clip = CLIPS[name]
	local fr = clip.frames
	if clip.loop then
		t = t % clip.length
	else
		t = math.clamp(t, 0, clip.length)
	end
	local i = 1
	while i < #fr - 1 and fr[i + 1].t < t do
		i += 1
	end
	local a, b = fr[i], fr[math.min(i + 1, #fr)]
	local h = b.t - a.t
	local s = if h > 1e-4 then math.clamp((t - a.t) / h, 0, 1) else 0
	local mirror = dir == -1
	for _, jn in JOINTS do
		local pa, pb, ma, mb = a.j[jn], b.j[jn], a.mj[jn], b.mj[jn]
		local x = herm(pa[1], ma[1], pb[1], mb[1], h, s)
		local y = herm(pa[2], ma[2], pb[2], mb[2], h, s)
		local z = herm(pa[3], ma[3], pb[3], mb[3], h, s)
		if mirror then
			outJ[MIRROR[jn]] = CFrame.Angles(rad(x), rad(-y), rad(-z))
		else
			outJ[jn] = CFrame.Angles(rad(x), rad(y), rad(z))
		end
	end
	for _, rn in ROOT do
		local v = herm(a.r[rn], a.mr[rn], b.r[rn], b.mr[rn], h, s)
		if mirror and (rn == "x" or rn == "roll" or rn == "yaw") then
			v = -v
		end
		outR[rn] = v
	end
end

---------------------------------------------------------------- player: crossfades between clips
local Player = {}
Player.__index = Player

function Anim.newPlayer()
	return setmetatable({ layers = {}, current = nil, tmpJ = {}, tmpR = {} }, Player)
end

function Player:play(name, dir, force)
	local clip = CLIPS[name]
	if not clip then
		return
	end
	dir = dir or 1
	local cur = self.current
	if cur and cur.name == name and cur.dir == dir and not force then
		return
	end
	local layer = { name = name, clip = clip, dir = dir, t = 0, weight = if #self.layers == 0 then 1 else 0 }
	table.insert(self.layers, layer)
	if #self.layers > 6 then
		table.remove(self.layers, 1)
		self.layers[1].weight = 1
	end
	self.current = layer
end

-- play the current clip faster or slower from here on (1 = as authored)
function Player:setSpeed(speed)
	if self.current then
		self.current.speed = speed
	end
end

-- a one-shot clip is still running
function Player:isBusy()
	local c = self.current
	return c ~= nil and not c.clip.loop and not c.clip.driven and c.t < c.clip.length
end

-- a one-shot clip with nothing after it has finished
function Player:isDone()
	local c = self.current
	return c ~= nil and not c.clip.loop and not c.clip.driven and c.clip.next == nil and c.t >= c.clip.length
end

function Player:elapsed()
	return if self.current then self.current.t else 0
end

function Player:clear()
	table.clear(self.layers)
	self.current = nil
end

-- advances every layer and writes the blended pose; returns false if nothing is playing
function Player:update(dt, phase, progress, outJ, outR)
	if #self.layers == 0 then
		return false
	end
	for _, l in self.layers do
		if l.clip.driven then
			l.t = (progress or 0) * l.clip.length
		elseif l.clip.phaseDriven then
			l.t = ((phase or 0) % 1) * l.clip.length
		else
			l.t += dt * (l.speed or 1)
		end
	end
	local cur = self.current
	-- the newest clip fades in over the older ones; once it's fully in, the ones under it are dropped
	cur.weight = math.min(1, cur.weight + dt / math.max(cur.clip.fade, 1e-3))
	if cur.weight >= 1 and #self.layers > 1 then
		table.clear(self.layers)
		self.layers[1] = cur
	end
	if cur and cur.clip.next and not cur.clip.loop and not cur.clip.driven and cur.t >= cur.clip.length then
		self:play(cur.clip.next, cur.dir, true)
	end
	local first = true
	for _, l in self.layers do
		Anim.sample(l.name, l.t, l.dir, self.tmpJ, self.tmpR)
		if first then
			for k, v in self.tmpJ do
				outJ[k] = v
			end
			for k, v in self.tmpR do
				outR[k] = v
			end
			first = false
		else
			local w = l.weight
			for k, v in self.tmpJ do
				outJ[k] = outJ[k]:Lerp(v, w)
			end
			for k, v in self.tmpR do
				outR[k] = outR[k] + (v - outR[k]) * w
			end
		end
	end
	return not first
end

return Anim
