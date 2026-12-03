--!strict
-- TRAIL DATA (edit-time only): the jungle trail from the courtyard to the temple, as data. The terrain for it is
-- generated from this (ServerStorage.TrailBuilder); change a point and run the builder again to reshape the valley.
--   Lower  the trail from the courtyard to the foot of the escarpment (x, ground height, z)
--   Upper  the trail from the top of the escarpment down to the temple stairs
--   Divide the escarpment line: x of the cliff between the two (ground west of it follows Lower, east of it Upper)
--   Creek  the stream the trail wades through: centreline, water level, half-width
--   Beats  places along the trail where the valley pinches in (so the way through is the obstacle, not around it)
--   Clearing  the open, flat ground the temple stands in
local T = {}

T.Region = { Min = Vector3.new(4384, -16, -232), Max = Vector3.new(5088, 104, 208) }
-- old canyon terrain is kept west of BlendFrom and fully replaced east of BlendTo (smooth between)
T.BlendFrom = 4388
T.BlendTo = 4448

T.Lower = {
	Vector3.new(4340, 2, -3),
	Vector3.new(4395, 2, -4),
	Vector3.new(4440, 2, -14),
	Vector3.new(4482, 2, -45),
	Vector3.new(4515, 1.5, -88),
	Vector3.new(4556, 0.2, -112),
	Vector3.new(4605, 1.5, -108),
	Vector3.new(4642, 3, -80),
	Vector3.new(4664, 4, -48),
	Vector3.new(4676, 5, -8),
	Vector3.new(4692, 6, 32),
	Vector3.new(4722, 7, 64),
	Vector3.new(4762, 8, 90),
	Vector3.new(4775, 8, 90), -- the foot of the climb
}
T.Upper = {
	Vector3.new(4790, 22, 90),
	Vector3.new(4818, 22, 82),
	Vector3.new(4848, 20, 100),
	Vector3.new(4880, 15, 90),
	Vector3.new(4890, 10, 58),
	Vector3.new(4882, 6, 28),
	Vector3.new(4900, 3, 10),
	Vector3.new(4916, 2.2, 5.7),
}
T.Divide = 4784
T.Wall = { FaceX = 4777, Back = 4800, Z0 = 74, Z1 = 106, Top = 22, Base = 8 }

T.Creek = {
	Points = { Vector3.new(4532, 0, -170), Vector3.new(4549, 0, -140), Vector3.new(4557, 0, -112), Vector3.new(4552, 0, -86), Vector3.new(4566, 0, -60) },
	Level = -0.35,
	Half = 6,
}

T.Beats = {
	{ Name = "Creek", At = Vector3.new(4556, 0.2, -112), Span = 18, Width = 14, Steep = 0.6 },
	{ Name = "FallenTree", At = Vector3.new(4653, 3.5, -64), Span = 24, Width = 9, Steep = 2.4 },
	{ Name = "Escarpment", At = Vector3.new(4752, 8, 86), Span = 26, Width = 15, Steep = 1.4 },
}

T.Clearing = { Center = Vector3.new(4950, 2.2, 6), Flat = 42, Edge = 66 }
-- raised ground: the hill the temple's hall is dug into (it must cover the hall's roof)
T.Mounds = {
	{ Center = Vector3.new(5022, 9, 6), Flat = 31, Edge = 47 },
}
-- where the terrain is dug out after it's written (the passage and the hall under the hill, and their light shafts)
T.Carve = {
	-- the stair passage: the whole slot inside the platform, then stepping down under the hill with its ceiling
	{ Min = Vector3.new(4956, -16, 0.2), Max = Vector3.new(4989, 13.5, 11.2) },
	{ Min = Vector3.new(4989, -16, 0.2), Max = Vector3.new(4992, 1.3, 11.2) },
	{ Min = Vector3.new(4992, -16, 0.2), Max = Vector3.new(4995, -0.7, 11.2) },
	{ Min = Vector3.new(4995, -16, 0.2), Max = Vector3.new(4999.5, -2.7, 11.2) },
	{ Min = Vector3.new(4997, -16, -17.5), Max = Vector3.new(5045, 3.2, 29.5) },
}
T.Shafts = { Vector3.new(5015, 0, -6), Vector3.new(5027, 0, 18), Vector3.new(5029.5, 0, 6) }

-- how far the temple was moved east to make room for the trail (the builder already applied it)
T.TempleShift = Vector3.new(560, 0, 0)
return T
