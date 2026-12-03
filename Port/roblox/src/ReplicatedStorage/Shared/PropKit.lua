--!strict
-- PROP KITS: every model the world is dressed with (the Blender kits). One entry per kit, one line per layer.
--
-- A kit is modelled in Blender as layers (trunk, roots, canopy, leaves, vines...). Each layer is its own mesh, so each
-- gets its own triangle budget, and they come into Studio together as one Model whose pivot is the model's base.
-- The masters live in ServerStorage.PropKits. Every copy in the world is a clone, so every copy shares the same
-- uploaded meshes: a mesh is downloaded and held in memory once however many trees use it.
--
-- To add a kit: build it in Blender (one object per layer, named <Kit>_<Layer>), upload it, put the Model in
-- ServerStorage.PropKits named <Kit>, add an entry below, then run PropKit.prepareMasters() once (or start the game).
-- To place one: drop any part in the world, tag it PropSpot and give it a Kit attribute (KitScale optional);
-- PropBuilder builds the kit there when the game starts. Or call PropKit.place from a script.
--
-- Layer options:
--   Material, Color   how it looks
--   Solid             true: you collide with it and raycasts (camera, climbing, bullets) hit it.
--                     false: no collision at all, raycasts pass through, no touch events (foliage, vines, moss)
--   Fidelity          collision shape for solid layers: "Box" (cheapest), "Hull" (convex wrap), "Default" (detailed)
--   Shadow            casts a shadow (leave off for thin bits: vines, moss, small fronds)
--   Reflectance       wet / polished sheen (0..1)
-- Kit options:
--   Sink              studs the base is pushed into the ground so it never floats on a slope
--   Far               show a low-detail stand-in when it's streamed out (big things you see from far away)
--   Foliage           a rigged plant: FoliageController bends it. Reach = how close (studs) a body has to come,
--                     Bend = how far it gives (1 = GameSettings.Foliage.MaxBend)
--   Fits              a SKIN kit: the detailed look of a plain gameplay part (ruin wall, cliff face, temple...). Fits is
--                     the part size it was modelled for; PropKit.dress(part, kit) lays it over a part, stretched per
--                     axis to that part's real size. The part keeps doing collision and climbing (skins are never
--                     solid), so the level plays exactly the same with or without its skins.
--   Pad               studs a skin is grown past its part on every side, so its chipped, uneven surface sits
--                     outside the plain part instead of sinking into it
--   Hang              "Wall": hangs off a wall or trunk (vines) - kept against one, never pulled down to the ground;
--                     "Water": floats (the boat) - left where it is
--   Bury              studs of its base it may sink into a slope so that no edge of it hovers (default: 0.8 x the
--                     radius of its base, at most 12). A spot steeper than that is no place for it (see PropKit.ground)
--   Turn              a skin modelled in a different orientation from its part (e.g. a column modelled standing up,
--                     laid over a Cylinder part whose length runs along its X): the turn from the part to the kit
local Names = require(script.Parent:WaitForChild("Names"))

local PropKit = {}

export type Layer = { Material: Enum.Material, Color: Color3, Solid: boolean?, Fidelity: string?, Shadow: boolean?, Reflectance: number? }
export type Kit = {
	Layers: { [string]: Layer },
	Sink: number?,
	Far: boolean?,
	Foliage: { Reach: number, Bend: number }?,
	Fits: Vector3?,
	Pad: number?,
	Turn: CFrame?,
	Hang: string?,
	Bury: number?,
}

local M = Enum.Material
local rgb = Color3.fromRGB

local BARK = rgb(96, 86, 72)
PropKit.Kits = {
	TreeA = { -- giant buttress-root jungle tree, ~73 studs tall
		Sink = 1.2, Far = true, Bury = 12,
		Layers = {
			Trunk = { Material = M.Wood, Color = BARK, Solid = true, Fidelity = "Hull", Shadow = true },
			Roots = { Material = M.Wood, Color = rgb(90, 80, 66), Solid = true, Fidelity = "Default", Shadow = true },
			Branches = { Material = M.Wood, Color = rgb(88, 78, 64), Shadow = true },
			Canopy = { Material = M.LeafyGrass, Color = rgb(46, 78, 34), Shadow = true },
			Leaves = { Material = M.Grass, Color = rgb(62, 98, 40), Shadow = true },
			Vines = { Material = M.Fabric, Color = rgb(58, 70, 36) },
			Moss = { Material = M.Grass, Color = rgb(78, 108, 44) },
		},
	},
	PalmB = { -- leaning palm, ~40 studs
		Sink = 0.4, Far = true, Bury = 6,
		Layers = {
			Trunk = { Material = M.Wood, Color = rgb(122, 108, 86), Solid = true, Fidelity = "Hull", Shadow = true },
			Crown = { Material = M.Plastic, Color = rgb(96, 104, 52), Shadow = true },
			FrondsA = { Material = M.Grass, Color = rgb(74, 112, 46), Shadow = true },
			FrondsB = { Material = M.Grass, Color = rgb(68, 104, 42), Shadow = true },
		},
	},
	AncientTree = { -- an old emergent giant, ~110 tall: plank buttresses, vine-wrapped trunk, a crown far overhead
		Sink = 0.5, Far = true, Bury = 10,
		Layers = {
			Trunk = { Material = M.Wood, Color = rgb(120, 114, 100), Solid = true, Fidelity = "Hull", Shadow = true },
			Buttress = { Material = M.Wood, Color = rgb(112, 106, 92), Solid = true, Fidelity = "Default", Shadow = true },
			Branches = { Material = M.Wood, Color = rgb(108, 100, 86), Shadow = true },
			CanopyA = { Material = M.Grass, Color = rgb(46, 80, 32), Shadow = true },
			CanopyB = { Material = M.Grass, Color = rgb(58, 92, 38), Shadow = true },
			Lianas = { Material = M.Fabric, Color = rgb(66, 78, 42) },
			Epiphytes = { Material = M.Grass, Color = rgb(84, 112, 48) },
		},
	},
	RuinWallBroken = { -- a stub of the old city wall, tall at one end, collapsed at the other, roots over the top
		Sink = 0.4,
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(140, 136, 118), Solid = true, Fidelity = "Hull", Shadow = true },
			StoneDark = { Material = M.Slate, Color = rgb(104, 104, 94), Solid = true, Fidelity = "Hull", Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(68, 98, 40) },
			Roots = { Material = M.Wood, Color = rgb(128, 118, 102), Shadow = true },
		},
	},
	RubblePile = { -- a collapsed corner: a heap of cut blocks and a broken carved beam
		Sink = 0.3,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(134, 130, 114), Solid = true, Fidelity = "Hull", Shadow = true },
			Beam = { Material = M.Limestone, Color = rgb(150, 144, 126), Solid = true, Fidelity = "Hull", Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
		},
	},
	FernA = { -- static fern clump for places nobody walks (slopes, behind trees)
		Sink = 0.2,
		Layers = {
			Fronds = { Material = M.Grass, Color = rgb(70, 120, 46) },
			Heads = { Material = M.Grass, Color = rgb(92, 120, 52) },
		},
	},
	BoulderA = { -- mossy boulder, ~16 x 5 x 12
		Sink = 0.6,
		Layers = {
			Stone = { Material = M.Slate, Color = rgb(104, 104, 96), Solid = true, Fidelity = "Hull", Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 102, 42) },
		},
	},
	BoatA = { -- wooden river launch, ~12 studs long; its pivot is the waterline (bow = the model's look direction)
		Hang = "Water",
		Layers = {
			Hull = { Material = M.WoodPlanks, Color = rgb(128, 96, 66), Solid = true, Fidelity = "Default", Shadow = true },
			Trim = { Material = M.Wood, Color = rgb(96, 72, 50), Solid = true, Fidelity = "Default", Shadow = true },
			Motor = { Material = M.Metal, Color = rgb(58, 66, 64), Shadow = true },
			Gear = { Material = M.Fabric, Color = rgb(112, 104, 74), Shadow = true },
		},
	},
	FernR = { -- rigged fern: every frond bends away when you push through
		Sink = 0.15, Foliage = { Reach = 3.4, Bend = 1 },
		Layers = { Fronds = { Material = M.Grass, Color = rgb(70, 120, 46), Shadow = true } },
	},
	GrassR = { -- rigged tall grass tuft (knee to waist high): parts around your legs
		Sink = 0.1, Foliage = { Reach = 2.6, Bend = 1.15 },
		Layers = { Blades = { Material = M.Grass, Color = rgb(98, 128, 58) } },
	},
	BroadleafR = { -- rigged broad-leaf plant: the big leaves swing aside and wobble back
		Sink = 0.1, Foliage = { Reach = 4.2, Bend = 0.8 },
		Layers = { Leaves = { Material = M.Plastic, Color = rgb(54, 100, 44), Shadow = true } },
	},

	-- GROUND CLUTTER: what fills the floor between the big plants
	RockCluster = { -- a knot of mossy, weathered rocks, ~4.5 x 1.8 x 4
		Sink = 0.3,
		Layers = {
			Stone = { Material = M.Slate, Color = rgb(108, 106, 96), Solid = true, Fidelity = "Hull", Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 102, 42) },
		},
	},
	LogMossy = { -- a fallen trunk, rotted hollow at the ends, moss along the top and shelf fungus down one side, ~10 long
		Sink = 0.35,
		Layers = {
			-- collides as a box: a clean low wall you vault or walk round (a rounded hull snagged you on its side)
			Bark = { Material = M.Wood, Color = rgb(92, 78, 62), Solid = true, Fidelity = "Box", Shadow = true },
			Inner = { Material = M.Wood, Color = rgb(52, 40, 30) },
			Moss = { Material = M.Grass, Color = rgb(72, 104, 42) },
			Fungus = { Material = M.Plastic, Color = rgb(196, 152, 92), Shadow = true },
		},
	},
	RootTangle = { -- buttress roots snaking over the ground, ~9 across
		Sink = 0.08,
		Layers = { Roots = { Material = M.Wood, Color = rgb(96, 82, 64), Shadow = true } },
	},
	FlowerBush = { -- paddle-leaved bush with hanging zig-zag bracts, ~3 tall
		Sink = 0.1,
		Layers = {
			Leaves = { Material = M.Plastic, Color = rgb(52, 98, 40), Shadow = true },
			Flowers = { Material = M.SmoothPlastic, Color = rgb(214, 74, 40) },
			Stems = { Material = M.Grass, Color = rgb(74, 98, 44) },
		},
	},
	PalmSmall = { -- a young palm, ~5 tall
		Sink = 0.2,
		Layers = {
			Trunk = { Material = M.Wood, Color = rgb(118, 100, 78), Shadow = true },
			Fronds = { Material = M.Grass, Color = rgb(78, 116, 46), Shadow = true },
		},
	},
	VineCurtain = { -- vines hanging down a wall, ~10 wide, ~14 long; its pivot is the top, its look direction is away from the wall
		Hang = "Wall",
		Layers = {
			Vines = { Material = M.Fabric, Color = rgb(60, 78, 38) },
			Leaves = { Material = M.Plastic, Color = rgb(56, 98, 42) },
		},
	},

	-- SKINS (see Fits above): the route's blocks dressed as weathered ruins
	WallA = { -- dry-stone ruin wall, ragged top, moss on the exposed stones, roots climbing over
		Fits = Vector3.new(1.6, 2.8, 18), Pad = 0.1,
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(150, 146, 128), Shadow = true },
			StoneDark = { Material = M.Slate, Color = rgb(108, 108, 96), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(74, 104, 44) },
			Roots = { Material = M.Wood, Color = rgb(92, 78, 60) },
		},
	},
	WallB = { -- the courtyard's broken wall
		Fits = Vector3.new(1.8, 3, 14), Pad = 0.1,
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(146, 142, 124), Shadow = true },
			StoneDark = { Material = M.Slate, Color = rgb(104, 106, 94), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
			Roots = { Material = M.Wood, Color = rgb(88, 76, 58) },
		},
	},
	Rubble = { -- one fallen, chipped wall stone
		Fits = Vector3.new(1.8, 1.3, 2.4), Pad = 0.14,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(140, 136, 118), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(74, 104, 44) },
		},
	},
	Monolith = { -- toppled carved stela, cracked across, a stepped-fret band on both long faces
		Fits = Vector3.new(5, 4.2, 12), Pad = 0.2,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(138, 134, 116), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(156, 150, 130), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(72, 102, 42) },
			Roots = { Material = M.Wood, Color = rgb(90, 76, 58) },
		},
	},
	-- the courtyard colonnade: stacked drums, worn rims, a carved glyph band, moss on the shaded side, vines.
	-- The columns are Cylinder parts (length along X), so the skin is turned to stand up along it.
	ColumnTall = { -- complete column with its capital (for columns ~15+ long)
		Fits = Vector3.new(3.4, 18, 3.4), Pad = 0.06, Turn = CFrame.Angles(0, 0, -math.pi / 2),
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(152, 148, 130), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(126, 124, 108), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(164, 158, 138), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(72, 102, 42) },
			Vines = { Material = M.Fabric, Color = rgb(62, 80, 38) },
		},
	},
	ColumnMid = { -- broken off, ragged top (~9-15 long)
		Fits = Vector3.new(3.4, 11, 3.4), Pad = 0.06, Turn = CFrame.Angles(0, 0, -math.pi / 2),
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(150, 146, 128), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(124, 122, 106), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(162, 156, 136), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(72, 102, 42) },
			Vines = { Material = M.Fabric, Color = rgb(62, 80, 38) },
		},
	},
	ColumnShort = { -- a stump (under ~9)
		Fits = Vector3.new(3.4, 7, 3.4), Pad = 0.06, Turn = CFrame.Angles(0, 0, -math.pi / 2),
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(148, 144, 126), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(122, 120, 104), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(160, 154, 134), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(72, 102, 42) },
			Vines = { Material = M.Fabric, Color = rgb(62, 80, 38) },
		},
	},
	ColumnRoots = { -- strangler roots coming over a column's top, spiralling down the drums and gripping the ground
		Fits = Vector3.new(3.4, 18, 3.4), Pad = 0.06, Turn = CFrame.Angles(0, 0, -math.pi / 2),
		Layers = {
			Roots = { Material = M.Wood, Color = rgb(134, 124, 108), Shadow = true },
			Strands = { Material = M.Wood, Color = rgb(120, 110, 94) },
		},
	},
	Plinth = { -- a column's stepped square base
		Fits = Vector3.new(4.6, 1.2, 4.6), Pad = 0.06,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(132, 130, 114), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
		},
	},
	Drum = { -- a fallen column drum (Cylinder part, length along X)
		Fits = Vector3.new(4, 3.3, 3.3), Pad = 0.06,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(146, 142, 124), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(160, 154, 134), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(72, 102, 42) },
		},
	},
	-- big faces are dressed through a SkinAnchor: an invisible, non-solid part sized to the face, whose -X side faces
	-- out of the rock (its local x = 0 is the surface). Turn the anchor to dress a face that looks another way.
	RockFace = { -- layered strata for a cliff face; nothing comes out past 0.5, so the climbing holds (0.9 out) stand proud
		Fits = Vector3.new(1, 29, 64),
		Layers = {
			StrataA = { Material = M.Rock, Color = rgb(118, 112, 98), Shadow = true },
			StrataB = { Material = M.Slate, Color = rgb(98, 96, 88), Shadow = true },
			StrataC = { Material = M.Rock, Color = rgb(134, 128, 112), Shadow = true },
			StrataD = { Material = M.Slate, Color = rgb(88, 88, 80), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(68, 98, 40) },
			Roots = { Material = M.Wood, Color = rgb(82, 70, 54) },
		},
	},
	RockTop = { -- the cliff's top: weathered slabs a hair proud of the surface, moss in the cracks, loose pebbles
		Fits = Vector3.new(70, 1, 64),
		Layers = {
			SlabA = { Material = M.Rock, Color = rgb(120, 114, 100) },
			SlabB = { Material = M.Slate, Color = rgb(100, 98, 90) },
			SlabC = { Material = M.Rock, Color = rgb(136, 130, 114) },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
			Pebbles = { Material = M.Slate, Color = rgb(112, 108, 98) },
		},
	},
	PlatformFace = { -- the ruin platform's front wall: ashlar courses and a carved frieze under the lip hold
		Fits = Vector3.new(1, 27, 64),
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(146, 142, 124), Shadow = true },
			StoneDark = { Material = M.Slate, Color = rgb(110, 110, 98), Shadow = true },
			Frieze = { Material = M.Limestone, Color = rgb(162, 156, 136), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
			Roots = { Material = M.Wood, Color = rgb(86, 72, 56) },
		},
	},
	MudSlide = { -- the mud chute's surface: ruts, wet runnels, sunk stones and roots on the banks, fallen leaves
		Fits = Vector3.new(64, 26.2, 26),
		Layers = {
			Mud = { Material = M.Mud, Color = rgb(92, 70, 48) },
			Wet = { Material = M.SmoothPlastic, Color = rgb(58, 42, 28), Reflectance = 0.18 },
			Stones = { Material = M.Slate, Color = rgb(104, 100, 90), Shadow = true },
			Roots = { Material = M.Wood, Color = rgb(80, 66, 50), Shadow = true },
			Debris = { Material = M.Grass, Color = rgb(104, 90, 50) },
		},
	},

	-- the temple at the end of chapter 1: every block of it dressed
	TempleWall = { -- the shrine's side walls: coursed masonry, mouldings, a carved panel with three glyph blocks
		Fits = Vector3.new(16, 26, 18), Pad = 0.05,
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(154, 148, 128), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(126, 122, 106), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(168, 160, 138), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
			Roots = { Material = M.Wood, Color = rgb(84, 70, 54) },
		},
	},
	TempleLintel = { -- over the door: fret bands and a stepped sun-disc panel
		Fits = Vector3.new(16, 12, 10.5), Pad = 0.05,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(140, 136, 118), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(170, 162, 140), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
		},
	},
	TempleRoof = { -- overhanging mouldings and a frieze of glyph panels
		Fits = Vector3.new(20, 6, 48), Pad = 0.05,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(146, 140, 122), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(118, 114, 100), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(166, 158, 136), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(68, 98, 40) },
		},
	},
	TempleCrown = { -- the top block and the openwork roof comb standing on it (the comb is skin only)
		Fits = Vector3.new(12, 6, 28), Pad = 0.05,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(148, 142, 124), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(120, 116, 102), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(166, 158, 136), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(68, 98, 40) },
		},
	},
	TempleBase = { -- the platform: coursed masonry, two apron mouldings, flagstones on the landing
		Fits = Vector3.new(49, 14, 60), Pad = 0.05,
		Layers = {
			StoneLight = { Material = M.Limestone, Color = rgb(150, 144, 126), Shadow = true },
			StoneDark = { Material = M.Limestone, Color = rgb(122, 118, 104), Shadow = true },
			Moulding = { Material = M.Limestone, Color = rgb(134, 130, 114), Shadow = true },
			Paving = { Material = M.Limestone, Color = rgb(138, 134, 118) },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
		},
	},
	TempleTier = { -- the stepped mass behind the shrine
		Fits = Vector3.new(26, 6, 44), Pad = 0.05,
		Layers = {
			Stone = { Material = M.Limestone, Color = rgb(140, 136, 118), Shadow = true },
			Moulding = { Material = M.Limestone, Color = rgb(124, 120, 106), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(68, 98, 40) },
		},
	},
	TempleGrowth = { -- the forest taking the temple back: two strangler figs rooted on the roof, their roots pouring down the
		-- walls, over the base and into the ground, a younger one splitting the base's corner (dresses the GrowthSkin anchor)
		Fits = Vector3.new(60, 60, 64),
		Layers = {
			RootsA = { Material = M.Wood, Color = rgb(138, 128, 112), Shadow = true },
			RootsB = { Material = M.Wood, Color = rgb(134, 126, 110), Shadow = true },
			StrandsA = { Material = M.Wood, Color = rgb(122, 112, 96), Shadow = true },
			StrandsB = { Material = M.Wood, Color = rgb(120, 110, 94), Shadow = true },
			Trunks = { Material = M.Wood, Color = rgb(132, 124, 108), Shadow = true },
			Branches = { Material = M.Wood, Color = rgb(118, 108, 92), Shadow = true },
			CanopyA = { Material = M.Grass, Color = rgb(50, 84, 34), Shadow = true },
			CanopyB = { Material = M.Grass, Color = rgb(62, 96, 40), Shadow = true },
			Lianas = { Material = M.Fabric, Color = rgb(70, 80, 44) },
		},
	},
	TempleStairs = { -- the 12-step flight and its stepped balustrades (dresses the StairsSkin anchor)
		Fits = Vector3.new(24, 15.2, 28),
		Layers = {
			Tread = { Material = M.Limestone, Color = rgb(146, 142, 124), Shadow = true },
			TreadDark = { Material = M.Limestone, Color = rgb(122, 118, 104), Shadow = true },
			Wall = { Material = M.Limestone, Color = rgb(134, 130, 114), Shadow = true },
			Cap = { Material = M.Limestone, Color = rgb(156, 150, 130), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 100, 42) },
		},
	},
	FallenLog = { -- the trunk lying across the gully on the trail: one long knobbly log, moss along its top, small shelf
		-- fungus on its sides, snapped branch stubs, splintered ends buried in the gully walls. A skin: the plain box part
		-- under it does the collision (low and thin enough to vault - see Route.FallenTree)
		-- modelled lying along its X; its anchor part lies along Z (the way across the gully), so it's turned onto it
		Fits = Vector3.new(30, 2.6, 2.6), Turn = CFrame.Angles(0, math.pi / 2, 0),
		Layers = {
			Bark = { Material = M.Wood, Color = rgb(88, 74, 58), Shadow = true },
			Inner = { Material = M.Wood, Color = rgb(150, 118, 82), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(70, 102, 40), Shadow = true },
			Fungus = { Material = M.SmoothPlastic, Color = rgb(196, 158, 104), Shadow = true },
			Stubs = { Material = M.Wood, Color = rgb(84, 70, 56), Shadow = true },
		},
	},
	-- inside the temple (both built to the exact size of their anchor parts, so they are never stretched)
	TempleStairway = { -- the door's passage and the stair down: corbelled ceiling stepping down, worn treads, roots in the joints
		Fits = Vector3.new(44, 42, 10),
		Layers = {
			WallDark = { Material = M.Limestone, Color = rgb(104, 100, 88), Shadow = true },
			WallLight = { Material = M.Limestone, Color = rgb(128, 122, 106), Shadow = true },
			CeilDark = { Material = M.Limestone, Color = rgb(92, 88, 78), Shadow = true },
			CeilLight = { Material = M.Limestone, Color = rgb(112, 108, 94), Shadow = true },
			Steps = { Material = M.Limestone, Color = rgb(136, 130, 112), Shadow = true },
			Trim = { Material = M.Limestone, Color = rgb(146, 140, 120), Shadow = true },
			Roots = { Material = M.Wood, Color = rgb(96, 80, 62), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(64, 92, 40) },
			Rubble = { Material = M.Slate, Color = rgb(96, 92, 82), Shadow = true },
		},
	},
	TempleHall = { -- the sealed hall under the hill: pillars, carved panels, the altar and its stele, light from three shafts
		Fits = Vector3.new(44, 16, 44),
		Layers = {
			WallDark = { Material = M.Limestone, Color = rgb(100, 96, 84), Shadow = true },
			WallLight = { Material = M.Limestone, Color = rgb(124, 118, 102), Shadow = true },
			CeilDark = { Material = M.Limestone, Color = rgb(88, 84, 74), Shadow = true },
			CeilLight = { Material = M.Limestone, Color = rgb(108, 104, 90), Shadow = true },
			Floor = { Material = M.Slate, Color = rgb(112, 108, 96), Shadow = true },
			Trim = { Material = M.Limestone, Color = rgb(142, 136, 116), Shadow = true },
			Carving = { Material = M.Limestone, Color = rgb(152, 146, 124), Shadow = true },
			Pillars = { Material = M.Limestone, Color = rgb(138, 132, 114), Shadow = true },
			Altar = { Material = M.Limestone, Color = rgb(150, 142, 120), Shadow = true },
			Gold = { Material = M.Foil, Color = rgb(214, 168, 72), Reflectance = 0.25, Shadow = true },
			Roots = { Material = M.Wood, Color = rgb(98, 82, 62), Shadow = true },
			Rubble = { Material = M.Slate, Color = rgb(100, 96, 86), Shadow = true },
			Moss = { Material = M.Grass, Color = rgb(64, 96, 40) },
		},
	},
} :: { [string]: Kit }

local FIDELITY = {
	Box = Enum.CollisionFidelity.Box,
	Hull = Enum.CollisionFidelity.Hull,
	Default = Enum.CollisionFidelity.Default,
}

local function layerOf(kitName: string, part: BasePart): Layer?
	local kit = PropKit.Kits[kitName]
	local key = string.sub(part.Name, #kitName + 2) -- "TreeA_Trunk" -> "Trunk"
	return kit and kit.Layers[key] or nil
end

-- applies a kit's settings to its master model and strips what the game never uses (call in Studio or on the server)
function PropKit.prepare(model: Model, kitName: string)
	local kit = PropKit.Kits[kitName]
	assert(kit, "[PropKit] no kit called " .. kitName .. " (add it to PropKit.Kits)")
	for _, d in model:GetDescendants() do
		-- the importer's rest-pose copies and animation controller: dozens of instances per plant that nothing reads
		if d:IsA("PackageLink") or d:IsA("AnimationController") or (d:IsA("Folder") and d.Name == "InitialPoses") then
			d:Destroy()
		end
	end
	for _, d in model:GetDescendants() do
		if d:IsA("MeshPart") then
			local L = layerOf(kitName, d)
			if not L then
				warn("[PropKit] " .. kitName .. ": no layer entry for " .. d.Name)
				continue
			end
			d.Anchored = true
			d.Material = L.Material
			d.Color = L.Color
			d.CastShadow = L.Shadow == true
			d.Reflectance = L.Reflectance or 0
			d.CanCollide = L.Solid == true
			d.CanQuery = L.Solid == true
			d.CanTouch = false
			d.Massless = true
			-- non-solid layers get the cheapest shape: no collision data is built or kept for them
			pcall(function()
				d.CollisionFidelity = if L.Solid then (FIDELITY[L.Fidelity or "Hull"] or Enum.CollisionFidelity.Hull) else Enum.CollisionFidelity.Box
				d.RenderFidelity = Enum.RenderFidelity.Automatic -- fewer triangles the further away it is
			end)
		end
	end
	-- all layers stream in and out together (a canopy never shows up without its trunk). These two can only be set in
	-- Studio (not by a running game), so a running game just keeps what the masters were saved with.
	pcall(function()
		model.ModelStreamingMode = Enum.ModelStreamingMode.Atomic
		if kit.Far then
			model.LevelOfDetail = Enum.ModelLevelOfDetail.StreamingMesh -- a cheap stand-in where it's streamed out
		end
	end)
	model:SetAttribute("Kit", kitName)
end

function PropKit.prepareMasters()
	local folder = game:GetService("ServerStorage"):FindFirstChild("PropKits")
	assert(folder, "[PropKit] ServerStorage.PropKits is missing")
	for name in PropKit.Kits do
		local m = folder:FindFirstChild(name)
		if m and m:IsA("Model") then
			PropKit.prepare(m, name)
		else
			warn("[PropKit] master missing: ServerStorage.PropKits." .. name)
		end
	end
end

-------------------------------------------------------------------------------------------------- grounding
-- Nothing that stands on the ground may hover over it anywhere under its base: a tree on a slope or at a cliff's edge
-- would otherwise show daylight under the downhill side of its roots. The base is the layers that reach the ground;
-- the ground is sampled under all of it (centre and two rings out to its edge). The prop is lowered until its lowest
-- point meets the lowest ground under it, so the uphill side sinks into the slope instead. If that would bury more
-- than the kit's Bury, or any of the base is over nothing at all, the spot is unfit for it.

local function corners(p: BasePart): (Vector3, Vector3)
	local cf, s = p.CFrame, p.Size / 2
	local mn, mx = Vector3.one * math.huge, -Vector3.one * math.huge
	for _, x in { -1, 1 } do
		for _, y in { -1, 1 } do
			for _, z in { -1, 1 } do
				local w = cf:PointToWorldSpace(Vector3.new(x * s.X, y * s.Y, z * s.Z))
				mn = mn:Min(w)
				mx = mx:Max(w)
			end
		end
	end
	return mn, mx
end

-- where a prop meets the ground: the centre of its base (its pivot, flattened), the base's radius, its lowest point
function PropKit.footprint(model: Model): (Vector3, number, number)
	local boxes = {}
	local bottom = math.huge
	for _, d in model:GetDescendants() do
		if d:IsA("BasePart") then
			local mn, mx = corners(d)
			table.insert(boxes, { mn, mx })
			bottom = math.min(bottom, mn.Y)
		end
	end
	local x0, z0, x1, z1 = math.huge, math.huge, -math.huge, -math.huge
	for _, b in boxes do
		if b[1].Y < bottom + 0.6 then
			x0, z0 = math.min(x0, b[1].X), math.min(z0, b[1].Z)
			x1, z1 = math.max(x1, b[2].X), math.max(z1, b[2].Z)
		end
	end
	local p = model:GetPivot().Position
	return Vector3.new(p.X, 0, p.Z), 0.4 * math.min(x1 - x0, z1 - z0), bottom
end

-- what counts as ground under a prop: terrain, water and every solid part that isn't another prop
function PropKit.groundParams(model: Instance): RaycastParams
	local rp = RaycastParams.new()
	rp.FilterType = Enum.RaycastFilterType.Exclude
	rp.FilterDescendantsInstances = { model:FindFirstAncestor("Props") or model }
	rp.RespectCanCollide = true
	rp.IgnoreWater = false
	return rp
end

-- the ground under a disc: lowest and highest hit, how many rays hit, out of how many
function PropKit.groundUnder(centre: Vector3, radius: number, fromY: number, params: RaycastParams): (number, number, number, number)
	local lo, hi, hits, total = math.huge, -math.huge, 0, 0
	for ring = 0, 2 do
		local rr = radius * ring / 2
		local k = if ring == 0 then 1 else 8
		for i = 1, k do
			local a = (i / k) * math.pi * 2 + ring * 0.4
			total += 1
			local hit = workspace:Raycast(Vector3.new(centre.X + math.cos(a) * rr, fromY, centre.Z + math.sin(a) * rr), Vector3.new(0, -400, 0), params)
			if hit then
				hits += 1
				lo = math.min(lo, hit.Position.Y)
				hi = math.max(hi, hit.Position.Y)
			end
		end
	end
	return lo, hi, hits, total
end

-- how much of its base a kit may push into a slope
function PropKit.buryLimit(kitName: string?, radius: number): number
	local kit = kitName and PropKit.Kits[kitName]
	return (kit and kit.Bury) or math.clamp(radius * 0.8, 0.6, 12)
end

-- puts a prop down on the ground under all of its base. Returns what it did:
--   "ok" (already down), "lowered", "hangs" (a hanging kit: left alone), "unfit" (too steep or over a drop here)
function PropKit.ground(model: Model, params: RaycastParams?): (string, number)
	local kitName = model:GetAttribute("Kit")
	local kit = type(kitName) == "string" and PropKit.Kits[kitName] or nil
	if kit and (kit.Hang or kit.Fits) then
		return "hangs", 0
	end
	local centre, radius, bottom = PropKit.footprint(model)
	local lo, hi, hits, total = PropKit.groundUnder(centre, radius, bottom + 60, params or PropKit.groundParams(model))
	local tolerance = 0.12 + radius * 0.02
	local gap = bottom - lo
	if hits < total then
		return "unfit", gap -- part of it is over nothing at all
	end
	if gap <= tolerance then
		return "ok", gap
	end
	local solid = false
	for _, d in model:GetDescendants() do
		if d:IsA("BasePart") and d.CanCollide then
			solid = true
			break
		end
	end
	local embed = if solid then 0.35 else 0.1
	if hi - (lo - embed) > PropKit.buryLimit(kitName :: string?, radius) then
		return "unfit", gap
	end
	model:PivotTo(model:GetPivot() - Vector3.new(0, gap + embed, 0))
	return "lowered", gap
end

-- something hung off a wall (Hang = "Wall"): its top must be against a wall or trunk. If it isn't, it's moved onto the
-- nearest one (within 14 studs, facing away from it). Returns "ok", "moved" or "unfit" (nothing to hang it from).
local function hangParams(model: Instance): RaycastParams
	local rp = RaycastParams.new()
	rp.FilterType = Enum.RaycastFilterType.Exclude
	local props = model:FindFirstAncestor("Props")
	local list = { model }
	if props then
		for _, f in props:GetChildren() do
			if f.Name == "Clutter" or f.Name == "Plants" then table.insert(list, f) end -- not off other vines or leaves
		end
	end
	rp.FilterDescendantsInstances = list
	rp.RespectCanCollide = false
	return rp
end
local function hangsOn(cf: CFrame, rp: RaycastParams): boolean
	for _, dy in { 0.5, -1, -3 } do
		for _, dx in { -3, 0, 3 } do
			local from = cf:PointToWorldSpace(Vector3.new(dx, dy, 0.3))
			if workspace:Raycast(from, -cf.LookVector * 3.5, rp) or workspace:Raycast(from, Vector3.yAxis * 3, rp) then
				return true
			end
		end
	end
	return false
end
function PropKit.hang(model: Model): string
	local rp = hangParams(model)
	local cf = model:GetPivot()
	if hangsOn(cf, rp) then
		return "ok"
	end
	local best: RaycastResult? = nil
	for k = 0, 15 do
		local a = k * math.pi / 8
		local dir = Vector3.new(math.cos(a), 0, math.sin(a))
		for _, dy in { 0, -2 } do
			local hit = workspace:Raycast(cf.Position + Vector3.new(0, dy, 0), dir * 14, rp)
			if hit and math.abs(hit.Normal.Y) < 0.5 and (not best or hit.Distance < (best :: RaycastResult).Distance) then
				best = hit
			end
		end
	end
	if not best then
		return "unfit"
	end
	local n = Vector3.new(best.Normal.X, 0, best.Normal.Z).Unit
	local pos = Vector3.new(best.Position.X, cf.Y, best.Position.Z) + n * 0.35
	model:PivotTo(CFrame.lookAt(pos, pos + n))
	return if hangsOn(model:GetPivot(), rp) then "moved" else "unfit"
end

-- puts any placed prop where it belongs: standing ones on the ground, wall-hung ones against a wall
-- ("ok", "lowered", "moved", "unfit" = it can't be shown here without floating; "free" = left alone)
function PropKit.settle(model: Model): string
	local kitName = model:GetAttribute("Kit")
	local kit = type(kitName) == "string" and PropKit.Kits[kitName] or nil
	if not kit or kit.Fits or kit.Hang == "Water" then
		return "free"
	end
	if kit.Hang == "Wall" then
		return PropKit.hang(model)
	end
	return (PropKit.ground(model))
end

-- builds one copy: base at cf (pushed Sink studs down), scaled, parented. Server / Studio only.
function PropKit.place(kitName: string, cf: CFrame, scale: number?, parent: Instance?): Model
	local kit = PropKit.Kits[kitName]
	assert(kit, "[PropKit] no kit called " .. kitName)
	local folder = game:GetService("ServerStorage"):FindFirstChild("PropKits")
	assert(folder, "[PropKit] PropKit.place runs on the server (the masters are in ServerStorage)")
	local master = folder:FindFirstChild(kitName) :: Model
	assert(master, "[PropKit] master missing: ServerStorage.PropKits." .. kitName)
	local m = master:Clone()
	local s = scale or 1
	if math.abs(s - 1) > 1e-3 then
		m:ScaleTo(s)
	end
	m:PivotTo(cf * CFrame.new(0, -(kit.Sink or 0) * s, 0))
	if kit.Foliage then
		m:AddTag("Foliage")
	end
	m.Parent = parent or workspace
	-- never left hovering: down onto the ground under all of its base (the caller decides what to do with "unfit")
	if not kit.Hang then
		PropKit.ground(m)
	end
	return m
end

-- lays a skin kit over a gameplay part (Studio / server). The skin's layers are stretched per axis to the part's real
-- size, so one uploaded mesh dresses every wall, column or step of that shape. Re-dressing a part replaces its old skin.
function PropKit.dress(part: BasePart, kitName: string, parent: Instance?): Model
	local kit = PropKit.Kits[kitName]
	assert(kit and kit.Fits, "[PropKit] " .. kitName .. " is not a skin kit (it needs Fits)")
	local folder = game:GetService("ServerStorage"):FindFirstChild("PropKits")
	assert(folder, "[PropKit] PropKit.dress runs in Studio or on the server")
	local master = folder:FindFirstChild(kitName) :: Model
	assert(master, "[PropKit] master missing: ServerStorage.PropKits." .. kitName)
	local turn = kit.Turn or CFrame.identity
	local cf = part.CFrame * turn
	local inKit = turn:VectorToObjectSpace(part.Size)
	local pad = 2 * (kit.Pad or 0)
	local k = (Vector3.new(math.abs(inKit.X), math.abs(inKit.Y), math.abs(inKit.Z)) + Vector3.new(pad, pad, pad)) / kit.Fits
	local m = master:Clone()
	local pivot = m:GetPivot()
	for _, d in m:GetDescendants() do
		if d:IsA("BasePart") then
			local l = pivot:ToObjectSpace(d.CFrame) -- layers are modelled unrotated, so a per-axis stretch is exact
			d.Size *= k
			d.CFrame = cf * CFrame.new(l.Position * k) * l.Rotation
		end
	end
	m.WorldPivot = cf
	m.Name = part.Name
	local old = part:FindFirstChild("SkinRef")
	if old and old:IsA("ObjectValue") and old.Value then
		old.Value:Destroy()
	end
	m.Parent = parent or workspace
	part:SetAttribute(Names.Attr.Skin, kitName)
	local ref = old or Instance.new("ObjectValue")
	ref.Name = "SkinRef"
	;(ref :: ObjectValue).Value = m
	ref.Parent = part
	return m
end

return PropKit
