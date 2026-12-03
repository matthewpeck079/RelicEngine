--!strict
-- STORY: the title screen, the chapters, the cutscenes and their lines, as data. StoryClient plays it, StoryServer
-- saves where you are. Add a chapter = add an entry here + its checkpoints (tagged Checkpoint, Order + Chapter
-- attributes) + its markers in workspace.Markers. Add a cutscene = a list of shots between marker cameras.
--
-- Shot fields:
--   From, To       marker names in workspace.Markers (the camera moves From -> To over Time seconds)
--   Time           seconds
--   Ease           "InOut" (default), "Out", "Linear"
--   Fov            field of view (default 50)
--   Boat           "In": the boat motors up the river along Story.BoatPath over this shot, with the hero aboard
--   Hero           marker name: the hero stands there (facing the marker's look direction) during this shot
--   Lines          { { At = seconds into the shot, Who = speaker key, Text = "..." , Hold = seconds on screen } }
--   FadeOut        fade to black over the last N seconds of the shot
local Story = {}

-- UNCHARTED: DRAKE'S FORTUNE, rebuilt in Roblox. The title screen, chapter cards and HUD use these strings.
Story.Title = "UNCHARTED"
Story.Subtitle = "DRAKE'S FORTUNE"
Story.Tagline = "A ROBLOX REMAKE"

-- who speaks (subtitle name + colour)
Story.Cast = {
	-- UNCHARTED 1's cast (chapter 1, "Ambushed")
	Nate = { Name = "NATE", Color = Color3.fromRGB(242, 196, 120) },
	Elena = { Name = "ELENA", Color = Color3.fromRGB(150, 200, 230) },
	Sully = { Name = "SULLY", Color = Color3.fromRGB(206, 176, 120) },
	Roman = { Name = "ROMAN", Color = Color3.fromRGB(214, 110, 96) },
	-- the jungle chapter's cast (kept for its cutscenes)
	Rook = { Name = "ROOK", Color = Color3.fromRGB(242, 196, 120) },
	Marta = { Name = "MARTA (RADIO)", Color = Color3.fromRGB(150, 200, 230) },	-- the prologue's cast (an original story): Rook (above) and his old partner
	Wade = { Name = "WADE", Color = Color3.fromRGB(214, 172, 112) },
}

export type Line = { At: number, Who: string, Text: string, Hold: number? }
export type Shot = {
	From: string,
	To: string?,
	Time: number,
	Ease: string?,
	Fov: number?,
	Boat: string?,
	Hero: string?,
	Lines: { Line }?,
	FadeOut: number?,
}
export type Chapter = {
	Number: number,
	Title: string,
	Start: string, -- marker the hero starts at
	FirstCheckpoint: number,
	Lighting: string,
	Hide: { string }, -- workspace children hidden (on your screen only) during this chapter
	Intro: string?,
	Outro: string?,
}

Story.Chapters = {
	{
		-- PROLOGUE (original story). The Kazakh desert, late afternoon: Rook and his old partner Wade reach an
		-- abandoned Soviet research tower where an archaeologist spent twenty years hunting a long-dead king's
		-- tomb. The front door is chained; Rook climbs the outside - annex roof, service ladder, drainpipe - to a
		-- sixth-floor balcony and finds the map in the archive. The title is a placeholder.
		Number = 1,
		Title = "Field Station Seven",
		Start = "Pro_Start",
		FirstCheckpoint = 701,
		Lighting = "Desert",
		Hide = {},
		Intro = "Pro_Intro",
		Outro = "Pro_Outro",
	},
	{
		-- UNCHARTED 1, Chapter 1. The Pacific, night: Drake and Elena raise Sir Francis Drake's coffin onto a
		-- salvage ship, find the diary, and are ambushed by pirates. Ends with the ship hit and Sully's seaplane.
		Number = 2,
		Title = "Ambushed",
		Start = "Amb_Start",
		FirstCheckpoint = 1,
		Lighting = "OceanNight",
		Hide = {},
		Intro = "Ch1_Ambushed_Intro",
		Outro = "Ch1_Ambushed_Outro",
	},
	{
		-- the jungle chapter that was here before, now the second chapter
		Number = 3,
		Title = "The Search for El Dorado",
		Start = "Ch1_Start",
		FirstCheckpoint = 101,
		Lighting = "Jungle",
		Hide = {},
		Intro = "Ch2_Jungle_Intro",
		Outro = "Ch2_Jungle_Outro",
	},
	{
		-- UNCHARTED 1, Chapter 3. The river canyon: a German U-boat wedged under a waterfall, a chart inside
		-- pointing at the island, and Roman already on the trail.
		Number = 4,
		Title = "A Surprising Find",
		Start = "Ch3_Start",
		FirstCheckpoint = 201,
		Lighting = "Jungle",
		Hide = {},
		Intro = "Ch3_Uboat_Intro",
		Outro = "Ch3_Uboat_Outro",
	},
	{
		-- UNCHARTED 1, Chapter 4. Sully's seaplane is hit over the island and crashes in the jungle below a
		-- pirate fortress. The chapter ends at the breached gate.
		Number = 5,
		Title = "Plane-wrecked",
		Start = "Ch5_Start",
		FirstCheckpoint = 401,
		Lighting = "Jungle",
		Hide = {},
		Intro = "Ch4_Plane_Intro",
		Outro = "Ch4_Plane_Outro",
	},
	{
		-- UNCHARTED 1, Chapter 5. Sully's seaplane reaches the island and is hit; the crash site is under a
		-- pirate fortress. Fight through the breached gate, clear the courtyard, reach the keep.
		Number = 6,
		Title = "The Fortress",
		Start = "Ch5_FortStart",
		FirstCheckpoint = 501,
		Lighting = "Jungle",
		Hide = {},
		Intro = "Ch5_Fort_Intro",
		Outro = "Ch5_Fortress_Outro",
	},
	{
		-- UNCHARTED 1, Chapter 6: the crypt under the fortress. Two levers open the sealed vault door; the mural
		-- beyond points to the Drowned City.
		Number = 7,
		Title = "Unlocking the Past",
		Start = "Ch6_Start",
		FirstCheckpoint = 601,
		Lighting = "Jungle",
		Hide = {},
		Intro = "Ch6_Unlocking_Intro",
		Outro = "Ch6_Unlocking_Outro",
	},} :: { Chapter }

-- chapters listed in the menu (greyed, LOCKED) that don't exist yet - add a title here to tease one
Story.ComingSoon = {}

-- the opening quote (also used as the first shot of Ch1_Ambushed_Intro)
Story.Notes = {
	OpeningQuote = {
		Quote = "There must be a beginning of any great matter, but the continuing unto the end until it be thoroughly finished yields the true glory.",
		QuoteBy = "Sir Francis Drake, 1587",
	},
}

Story.Cutscenes = {	-- PROLOGUE: FIELD STATION SEVEN (original) -----------------------------------------------------
	Pro_Intro = {
		{
			-- the steppe, the track, the station alone in all that grass; the truck has just pulled up
			From = "Cam_Pro1", To = "Cam_Pro1b", Time = 11, Fov = 50, Hero = "Pro_Start", FadeIn = 1.6,
			Lines = {
				{ At = 2.0, Who = "Wade", Text = "There she is. Field Station Seven. Last place anybody saw the Kessler survey.", Hold = 3.8 },
				{ At = 6.2, Who = "Rook", Text = "Kessler?", Hold = 1.4 },
				{ At = 7.8, Who = "Wade", Text = "Soviet archaeologist. Twenty years out here chasing the same dead king we are. Then one winter the station just... went quiet.", Hold = 3.2 },
			},
		},
		{
			From = "Cam_Pro2", To = "Cam_Pro2b", Time = 10, Fov = 42, Hero = "Pro_Start",
			Lines = {
				{ At = 0.4, Who = "Rook", Text = "And you think he found the map.", Hold = 2.4 },
				{ At = 3.0, Who = "Wade", Text = "I think he found something worth locking up. That's close enough for me.", Hold = 3.0 },
				{ At = 6.2, Who = "Rook", Text = "You said that about Tangier.", Hold = 1.8 },
				{ At = 8.2, Who = "Wade", Text = "Tangier was a learning experience.", Hold = 1.8 },
			},
		},
		{
			From = "Cam_Pro3", To = "Cam_Pro3b", Time = 9, Fov = 48, Hero = "Pro_Start", FadeOut = 0.8,
			Lines = {
				{ At = 0.4, Who = "Wade", Text = "My knees are done climbing things, kid. The front door's all yours... or whatever way in you can find.", Hold = 3.6 },
				{ At = 4.2, Who = "Rook", Text = "Some partner.", Hold = 1.6 },
				{ At = 6.0, Who = "Wade", Text = "Senior partner. There's a difference.", Hold = 2.4 },
			},
		},
	} :: { Shot },
	Pro_Outro = {
		{
			From = "Cam_ProEnd1", To = "Cam_ProEnd1b", Time = 10, Fov = 46, Hero = "Pro_Desk",
			Lines = {
				{ At = 0.4, Who = "Rook", Text = "Wade! You're going to want to see this.", Hold = 2.4 },
				{ At = 3.0, Who = "Rook", Text = "Kessler's notes... and a map. Hand-drawn. Bearings all down the margin.", Hold = 3.2 },
				{ At = 6.6, Who = "Wade", Text = "Well, I'll be. Twenty years, and the old man got it right.", Hold = 3.0 },
			},
		},
		{
			From = "Cam_ProEnd2", To = "Cam_ProEnd2b", Time = 9.5, Fov = 38, Hero = "Pro_Desk", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Rook", Text = "There's a seal in the corner. A crown, over two horses.", Hold = 2.8 },
				{ At = 3.6, Who = "Wade", Text = "That's his mark. The king's. Roll it up careful, kid - we've got a long drive ahead of us.", Hold = 3.6 },
			},
		},
	} :: { Shot },
	-- CHAPTER 1: AMBUSHED -------------------------------------------------------------------------
	Ch1_Ambushed_Intro = {
		{
			-- opening (45 s): a slow cinematic camera gliding and panning low through the tall grass and weeds of a
			-- dark forest (Workspace.Ambushed.Forest). Around 20 s it tilts up into the weeds as the quote fades in over
			-- the shot; the attribution follows 5 s later. Walk = markers the camera's path follows; Glide = smooth
			-- spline (no footsteps); Lift = studs above the trail; WalkKeys = { seconds, progress 0..1, pan, tilt }.
			From = "Cam_Forest1", To = "Cam_Forest1b", Time = 45, Fov = 62, Fx = "Forest", FadeOut = 1.8,
			Walk = { "Cam_Forest1", "Cam_ForestVia1", "Cam_ForestVia2", "Cam_ForestVia3", "Cam_Forest1b" },
			Glide = true,
			Lift = 1.1,
			WalkKeys = {
				{ 0, 0.00, 18, 3 },     -- starts looking off to the left, in among the blades
				{ 8, 0.14, -12, 5 },    -- slow pan across to the right as it creeps forward
				{ 15, 0.27, 14, 9 },    -- and back left, past the weed stalks
				{ 20, 0.35, 4, 22 },    -- tilting up into the tall weeds (the quote fades in)
				{ 28, 0.47, -10, 27 },  -- drifting under them, looking up
				{ 35, 0.58, 6, 13 },    -- easing back down as the quote fades
				{ 41, 0.76, -6, 6 },
				{ 45, 0.86, 0, 12 },    -- arriving at the clearing, lifting toward the moonlight
			},
			Quote = "There must be a beginning of any great matter, but the continuing unto the end until it be thoroughly finished yields the true glory.",
			QuoteBy = "Sir Francis Drake, 1587",
			QuoteAt = 20,
			ByDelay = 5,
			QuoteOut = 35,
		},
		{
			From = "Cam_Amb_Wide1", To = "Cam_Amb_Wide1b", Time = 19.5, Fov = 42, FadeIn = 1.4,
			Lines = {
				{ At = 5.3, Who = "Elena", Text = "I'm here off the coast of Panama, where we just recovered what we believe to be the coffin of legendary explorer Sir Francis Drake...", Hold = 6.4 },
				{ At = 11.9, Who = "Elena", Text = "...who was buried at sea over four hundred years ago.", Hold = 5.0 },
			},
		},
		{
			From = "Cam_Amb_Deck1", To = "Cam_Amb_Deck1b", Time = 4.4, Fov = 40, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Elena", Text = "Are you sure you want to be defiling your ancestor's remains like that?", Hold = 3.8 },
			},
		},
		{
			From = "Cam_Amb_DeckRev1", To = "Cam_Amb_DeckRev1b", Time = 6.1, Fov = 40, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Nate", Text = "You make it sound so dirty.", Hold = 2.2 },
				{ At = 3.1, Who = "Nate", Text = "Besides, I thought you didn't believe me.", Hold = 2.6 },
			},
		},
		{
			From = "Cam_Amb_Deck1b", To = "Cam_Amb_Deck1", Time = 6.1, Fov = 40, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Elena", Text = "Well, I did do my research, and apparently Francis Drake didn't have any children.", Hold = 5.2 },
			},
		},
		{
			From = "Cam_Amb_Coffin1", To = "Cam_Amb_Coffin1b", Time = 5.2, Fov = 36, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Nate", Text = "Well, history can be wrong, you know.", Hold = 3.8 },
			},
		},
		{
			From = "Cam_Amb_Coffin1b", To = "Cam_Amb_Coffin1", Time = 6.6, Fov = 34, Hero = "Amb_CoffinHero", Fx = "Coffin",
			Lines = {
				{ At = 0.0, Who = "Nate", Text = "For example... you can't defile an empty coffin.", Hold = 4.6 },
			},
		},
		{
			From = "Cam_Amb_Reveal1", To = "Cam_Amb_Reveal1b", Time = 8.0, Fov = 30, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Elena", Text = "What the hell?", Hold = 2.4 },
			},
		},
		{
			From = "Cam_Amb_Reveal1b", To = "Cam_Amb_Reveal1", Time = 12.8, Fov = 32, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 7.6, Who = "Nate", Text = "You devil.", Hold = 1.6 },
				{ At = 9.6, Who = "Elena", Text = "What is it?", Hold = 1.1 },
				{ At = 10.8, Who = "Elena", Text = "Come on, hold it up.", Hold = 1.8 },
			},
		},
		{
			From = "Cam_Amb_DeckRev1b", To = "Cam_Amb_DeckRev1", Time = 4.1, Fov = 38, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.2, Who = "Nate", Text = "No, no, no, no way. The deal was for a coffin. That's it.", Hold = 3.8 },
			},
		},
		{
			From = "Cam_Amb_Deck1", To = "Cam_Amb_Deck1b", Time = 11.4, Fov = 40, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Elena", Text = "Wait a minute. If my show hadn't funded this expedition, you wouldn't have your story, Mr. Drake.", Hold = 4.4 },
				{ At = 5.4, Who = "Elena", Text = "Look, Mr. Drake, you signed a contract. I have a right to see every single thing you find.", Hold = 4.6 },
			},
		},
		{
			From = "Cam_Amb_Radio1", To = "Cam_Amb_Radio1b", Time = 19.4, Fov = 42, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Nate", Text = "Hold that thought.", Hold = 1.6 },
				{ At = 3.7, Who = "Sully", Text = "Nate... uh, we got some trouble. Hurry it up.", Hold = 3.0 },
				{ At = 6.6, Who = "Nate", Text = "Okay, okay. What's going on?", Hold = 1.8 },
				{ At = 11.2, Who = "Sully", Text = "Pirates.", Hold = 1.0 },
				{ At = 12.1, Who = "Nate", Text = "Pirates?", Hold = 1.0 },
				{ At = 13.6, Who = "Sully", Text = "Yeah, the modern kind. They don't take prisoners. At least not male prisoners.", Hold = 4.2 },
			},
		},
		{
			From = "Cam_Amb_Attack1", To = "Cam_Amb_Attack1b", Time = 18.8, Fov = 50, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Elena", Text = "Wait, what are you talking about?", Hold = 2.2 },
				{ At = 5.1, Who = "Elena", Text = "Shouldn't we call the authorities or something?", Hold = 2.4 },
				{ At = 7.2, Who = "Nate", Text = "Yeah, that'd be a great idea, but we don't exactly have a permit to be here.", Hold = 3.2 },
				{ At = 11.8, Who = "Elena", Text = "What?", Hold = 1.0 },
				{ At = 12.6, Who = "Nate", Text = "Yeah, so unless you want to end up in a Panamanian jail, we should probably handle this ourselves.", Hold = 3.4 },
				{ At = 17.2, Who = "Elena", Text = "Well, what's worse?", Hold = 1.4 },
			},
		},
		{
			From = "Cam_Amb_Gun1", To = "Cam_Amb_Gun1b", Time = 12.4, Fov = 40, Hero = "Amb_CoffinHero",
			Lines = {
				{ At = 0.0, Who = "Nate", Text = "You obviously haven't been in a Panamanian jail. Do you know how to use one of these?", Hold = 3.4 },
				{ At = 3.7, Who = "Elena", Text = "Uh, yeah. It's like a camera. You just point and shoot, right?", Hold = 3.4 },
				{ At = 8.5, Who = "Nate", Text = "Good girl.", Hold = 1.4 },
				{ At = 11.4, Who = "Nate", Text = "Here we go.", Hold = 1.0 },
			},
		},
	},
	Ch1_Ambushed_Outro = {
		{
			From = "Cam_Amb_Hit1", To = "Cam_Amb_Hit1b", Time = 8, Fov = 46, Hero = "Amb_RailHero", Fx = "Explosion",
			Lines = {
				{ At = 0.5, Who = "Nate", Text = "That was the engine room. They're not taking the box, they're sinking us.", Hold = 3.4 },
				{ At = 4.4, Who = "Elena", Text = "Then what's the plan?", Hold = 2.2 },
				{ At = 6.6, Who = "Nate", Text = "Sully. Sully is the plan.", Hold = 2 },
			},
		},
		{
			From = "Cam_Amb_Rescue1", To = "Cam_Amb_Rescue1b", Time = 10, Fov = 42, Hero = "Amb_HelmHero", FadeOut = 1.4,
			Lines = {
				{ At = 0.8, Who = "Sully", Text = "Somebody call for a ride?", Hold = 2.6 },
				{ At = 4.0, Who = "Nate", Text = "You took your time.", Hold = 2.2 },
				{ At = 6.6, Who = "Sully", Text = "I had to circle twice. The ocean looks the same everywhere, kid.", Hold = 3 },
			},
		},
	},
	-- CHAPTER 2: THE SEARCH FOR EL DORADO (the jungle chapter) -------------------------------------
	Ch2_Jungle_Intro = {
		{
			From = "Cam_Intro1", To = "Cam_Intro1b", Time = 10, Fov = 46, Hero = "Ch1_Start",
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "El goddamn Dorado.", Hold = 2.2 },
				{ At = 2.8, Who = "Nate", Text = "He was onto something big, all right. I'm telling you, Sully. This is it - this is finally it.", Hold = 3.6 },
				{ At = 6.6, Who = "Sully", Text = "Yeah... Only, we got one little problem. We're gonna have every two-bit scumbag racing us unless we cut her loose right now.", Hold = 3.4 },
			},
		},
		{
			From = "Cam_Intro2", Time = 8.5, Fov = 40, Hero = "Ch1_Start",
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "Hold on. Hold on, kid. I'm not as young as I used to be.", Hold = 3.0 },
				{ At = 3.6, Who = "Nate", Text = "You weren't too old for that little barmaid in Lima, were you?", Hold = 2.6 },
				{ At = 6.3, Who = "Sully", Text = "Well, that was different. Although I must admit, equally as strenuous.", Hold = 2.4 },
			},
		},
		{
			From = "Cam_Intro3", To = "Cam_Intro3b", Time = 9.5, Fov = 55, Hero = "Ch1_Start", FadeOut = 0.9,
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Well, hang in there, old timer. We're just about there.", Hold = 2.6 },
				{ At = 3.2, Who = "Sully", Text = "Y'know, this reminds me - I ever tell you about the time I pawned a phony 16th Century santo off on Pablo Escobar?", Hold = 3.8 },
				{ At = 7.2, Who = "Nate", Text = "Hanging on every word.", Hold = 2.0 },
			},
		},
	} :: { Shot },
	Ch2_Jungle_Outro = {
		{
			From = "Cam_End1", To = "Cam_End1b", Time = 11.5, Fov = 50, Hero = "Ch1_Altar",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "The temple must have been built around this. A statue... a gold statue.", Hold = 3.6 },
				{ At = 4.2, Who = "Sully", Text = "A huge gold statue! And look, here... these people - they're worshipping the damn thing.", Hold = 3.6 },
				{ At = 8.0, Who = "Nate", Text = "Of course. 'El Dorado' - 'the Golden Man'! Sully, it wasn't a city of gold, it was this. It was a golden idol.", Hold = 3.4 },
			},
		},
		{
			From = "Cam_End2", To = "Cam_End2b", Time = 11.5, Fov = 42, Hero = "Ch1_Altar", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Look over here - tracks. I bet the Spanish dragged it out on cut logs. Huh... we're four hundred years late for this party.", Hold = 4.2 },
				{ At = 4.8, Who = "Sully", Text = "So the trail's cold? Sonofabitch!", Hold = 2.6 },
				{ At = 7.6, Who = "Nate", Text = "Unless... we follow the tracks. The Spaniards musta made themselves a shortcut to get the treasure out.", Hold = 3.6 },
			},
		},
	} :: { Shot },
	-- CHAPTER 3: A SURPRISING FIND (the U-boat) -------------------------------------------------
	Ch3_Uboat_Intro = {
		{
			From = "Cam_Ch3_Wide1", To = "Cam_Ch3_Wide1b", Time = 8, Fov = 44,
			Lines = {
				{ At = 0.6, Who = "Sully", Text = "That's a U-boat. A German U-boat, parked in a jungle river.", Hold = 3.4 },
				{ At = 4.2, Who = "Nate", Text = "Somebody didn't want it found. Which means it was carrying something worth hiding.", Hold = 3.6 },
			},
		},
		{
			From = "Cam_Ch3_Bank1", To = "Cam_Ch3_Bank1b", Time = 7, Fov = 46, Hero = "Ch3_Start",
			Lines = {
				{ At = 0.4, Who = "Elena", Text = "It's wedged under the waterfall. How does a submarine end up in a river?", Hold = 3.4 },
				{ At = 4.0, Who = "Sully", Text = "Bad navigation. Or very good hiding.", Hold = 2.8 },
			},
		},
		{
			From = "Cam_Ch3_Sub1", To = "Cam_Ch3_Sub1b", Time = 7, Fov = 42, Hero = "Ch3_DeckHero", FadeOut = 0.8,
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "I'm going in. Keep the engine warm.", Hold = 2.6 },
				{ At = 3.2, Who = "Elena", Text = "You're not going in alone.", Hold = 2.4 },
				{ At = 5.6, Who = "Sully", Text = "Try not to wake anybody up.", Hold = 2.2 },
			},
		},
	} :: { Shot },
	Ch3_Uboat_Outro = {
		{
			From = "Cam_Ch3_Inside1", To = "Cam_Ch3_Inside1b", Time = 8, Fov = 44, Hero = "Ch3_InsideHero",
			Lines = {
				{ At = 0.5, Who = "Nate", Text = "A chart. Not the river - the island. Somebody marked a cove on the south side.", Hold = 3.6 },
				{ At = 4.4, Who = "Elena", Text = "That's where they took the statue.", Hold = 2.8 },
			},
		},
		{
			From = "Cam_Ch3_Inside2", To = "Cam_Ch3_Inside2b", Time = 8, Fov = 40, Hero = "Ch3_InsideHero", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "Then that's where we're going. And we're not the only ones.", Hold = 3.4 },
				{ At = 4.2, Who = "Nate", Text = "Roman?", Hold = 1.6 },
				{ At = 5.6, Who = "Sully", Text = "Roman. And he's bringing an army.", Hold = 2.8 },
			},
		},
	} :: { Shot },
	-- dev-only long holds for camera/framing checks (played through StoryClient's DebugCutscene hook)
	Debug_Ch4Frame1 = {
		{ From = "Cam_Ch4_Outro1", Time = 90, Fov = 42, Hero = "Ch4_TorpHero" },
	} :: { Shot },
	Debug_Ch4Frame2 = {
		{ From = "Cam_Ch4_Outro2", Time = 90, Fov = 40, Hero = "Ch4_TorpHero" },
	} :: { Shot },
	Debug_Ch5Frame1 = {
		{ From = "Cam_Ch5_Outro1", Time = 90, Fov = 44, Hero = "Ch5_CourtHero" },
	} :: { Shot },
	-- CHAPTER 4: UNWELCOME GUESTS ---------------------------------------------------------------
	Ch4_Uboat_Intro = {
		{
			From = "Cam_Ch4_Bank1", To = "Cam_Ch4_Bank1b", Time = 8, Fov = 46,
			Lines = {
				{ At = 0.6, Who = "Roman", Text = "Drake! I know you're in there. Send out the map, and the girl walks.", Hold = 3.6 },
				{ At = 4.6, Who = "Nate", Text = "Told you the waterfall was too quiet.", Hold = 2.8 },
			},
		},
		{
			From = "Cam_Ch4_Inside1", To = "Cam_Ch4_Inside1b", Time = 7, Fov = 44, Hero = "Ch4_Start",
			Lines = {
				{ At = 0.4, Who = "Elena", Text = "Mercenaries. On the bank. You said this was a dead end.", Hold = 3.2 },
				{ At = 4.0, Who = "Nate", Text = "It was. Then we found the map.", Hold = 2.6 },
				{ At = 6.2, Who = "Sully", Text = "Say the word and I'll bring the boat round.", Hold = 2.4 },
			},
		},
		{
			From = "Cam_Ch4_Bank1", To = "Cam_Ch4_Bank1b", Time = 6, Fov = 50, FadeOut = 0.9,
			Lines = {
				{ At = 0.4, Who = "Roman", Text = "Search the boat. Shoot anything that isn't the map.", Hold = 3.2 },
				{ At = 4.0, Who = "Elena", Text = "We need to move.", Hold = 2 },
			},
		},
	} :: { Shot },
	Ch4_Uboat_Outro = {
		{
			From = "Cam_Ch4_Outro1", To = "Cam_Ch4_Outro1b", Time = 8, Fov = 42, Hero = "Ch4_TorpHero",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Torpedo tube. Wide enough to swim.", Hold = 3 },
				{ At = 3.8, Who = "Elena", Text = "You first.", Hold = 2 },
				{ At = 5.8, Who = "Nate", Text = "Ladies first.", Hold = 1.6 },
			},
		},
		{
			From = "Cam_Ch4_Outro2", To = "Cam_Ch4_Outro2b", Time = 9, Fov = 40, Hero = "Ch4_TorpHero", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "I've got the boat at the stern. Move your asses.", Hold = 3.2 },
				{ At = 4.0, Who = "Elena", Text = "He's got a way with words.", Hold = 2.2 },
				{ At = 6.4, Who = "Nate", Text = "He's got a boat.", Hold = 2.2 },
			},
		},
	} :: { Shot },
	-- CHAPTER 5: THE FORTRESS -------------------------------------------------------------------
	Ch4_Plane_Intro = {
		{
			From = "Cam_Ch5_Plane1", To = "Cam_Ch5_Plane1b", Time = 8, Fov = 46,
			Lines = {
				{ At = 0.6, Who = "Sully", Text = "There's the fortress. And there's their anti-air.", Hold = 3 },
				{ At = 3.8, Who = "Nate", Text = "Then set us down before they-", Hold = 2.2 },
				{ At = 6.2, Who = "Elena", Text = "Too late!", Hold = 1.8 },
			},
		},
		{
			From = "Cam_Ch5_Wall1", To = "Cam_Ch5_Wall1b", Time = 7, Fov = 44, Hero = "Ch5_Start",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Everybody out. We'll come back for the plane.", Hold = 3 },
				{ At = 3.6, Who = "Elena", Text = "We are not going back for the plane.", Hold = 2.4 },
				{ At = 5.8, Who = "Sully", Text = "I'm still in the plane, you idiots.", Hold = 1.8 },
			},
		},
		{
			From = "Cam_Ch5_Gate1", Time = 6.5, Fov = 50, Hero = "Ch5_Start", FadeOut = 0.9,
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Gate's half open. We go in quiet, find the map room, and get out.", Hold = 3.6 },
				{ At = 4.4, Who = "Elena", Text = "Quiet. From you.", Hold = 2 },
			},
		},
	} :: { Shot },
	Ch4_Plane_Outro = {
		{
			From = "Cam_Ch5_Wall1", To = "Cam_Ch5_Wall1b", Time = 7, Fov = 46, Hero = "Ch5_Start",
			Lines = {
				{ At = 0.4, Who = "Elena", Text = "That's a lot of wall.", Hold = 2.6 },
				{ At = 3.2, Who = "Sully", Text = "I'm patched up. Try not to start the war without me.", Hold = 3.2 },
			},
		},
		{
			From = "Cam_Ch5_Gate1", Time = 6.5, Fov = 50, Hero = "Ch5_Start", FadeOut = 0.9,
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Gate's half open. We go in quiet.", Hold = 2.8 },
				{ At = 3.4, Who = "Elena", Text = "Quiet. From you.", Hold = 2 },
			},
		},
	} :: { Shot },
	Ch5_Fort_Intro = {
		{
			From = "Cam_Ch5_Gate1", Time = 7, Fov = 48, Hero = "Ch5_FortStart",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Courtyard's full of them.", Hold = 2.6 },
				{ At = 3.2, Who = "Elena", Text = "Then we do this quietly.", Hold = 2.2 },
				{ At = 5.6, Who = "Nate", Text = "You keep saying that.", Hold = 2 },
			},
		},
		{
			From = "Cam_Ch5_Court1", To = "Cam_Ch5_Outro1", Time = 7, Fov = 46, Hero = "Ch5_FortStart", FadeOut = 0.8,
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "I'll take the gate. You take the ones shooting at you.", Hold = 3.2 },
				{ At = 4.0, Who = "Elena", Text = "That's the whole plan?", Hold = 2 },
				{ At = 5.6, Who = "Nate", Text = "It's a classic.", Hold = 2 },
			},
		},
	} :: { Shot },
	Ch5_Fortress_Outro = {
		{
			From = "Cam_Ch5_Outro1", To = "Cam_Ch5_Outro1b", Time = 8, Fov = 44, Hero = "Ch5_CourtHero",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "The keep. That's where they'd keep the map.", Hold = 3 },
				{ At = 3.8, Who = "Elena", Text = "And the soldiers?", Hold = 2 },
				{ At = 5.8, Who = "Nate", Text = "They'd keep them in front of it.", Hold = 2.2 },
			},
		},
		{
			From = "Cam_Ch5_Outro2", To = "Cam_Ch5_Outro2b", Time = 8, Fov = 40, Hero = "Ch5_CourtHero", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "I'm patched up. What did I miss?", Hold = 2.6 },
				{ At = 2.8, Who = "Elena", Text = "A fortress. A lot of guns.", Hold = 2.4 },
				{ At = 5.4, Who = "Sully", Text = "So, Tuesday.", Hold = 2.2 },
			},
		},
	} :: { Shot },
	-- CHAPTER 6: UNLOCKING THE PAST --------------------------------------------------------------
	Ch6_Unlocking_Intro = {
		{
			From = "Cam_Ch6_Ante1", To = "Cam_Ch6_Ante1b", Time = 8, Fov = 46,
			Lines = {
				{ At = 0.6, Who = "Sully", Text = "A Spanish crypt under a pirate fort. Because of course there is.", Hold = 3.4 },
				{ At = 4.2, Who = "Nate", Text = "Look at the carvings. This isn't a storeroom - it's a map.", Hold = 2.8 },
				{ At = 6.8, Who = "Elena", Text = "Then somebody didn't want it read.", Hold = 2 },
			},
		},
		{
			From = "Cam_Ch6_Door1", To = "Cam_Ch6_Door1b", Time = 7, Fov = 44, Hero = "Ch6_Start",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "Two levers, one door. Subtle.", Hold = 2.6 },
				{ At = 3.2, Who = "Elena", Text = "Can you read it?", Hold = 2 },
				{ At = 5.2, Who = "Nate", Text = "I can pull it.", Hold = 2 },
			},
		},
	} :: { Shot },
	Ch6_Unlocking_Outro = {
		{
			From = "Cam_Ch6_Vault1", To = "Cam_Ch6_Vault1b", Time = 8, Fov = 44, Hero = "Ch6_VaultHero",
			Lines = {
				{ At = 0.4, Who = "Nate", Text = "El Dorado. Not a city - a vault. And this says where they took it.", Hold = 3.6 },
				{ At = 4.2, Who = "Elena", Text = "The Drowned City.", Hold = 2.4 },
			},
		},
		{
			From = "Cam_Ch6_Vault2", To = "Cam_Ch6_Vault2b", Time = 8, Fov = 40, Hero = "Ch6_VaultHero", FadeOut = 1.4,
			Lines = {
				{ At = 0.4, Who = "Sully", Text = "Then we're going to need a boat.", Hold = 2.8 },
				{ At = 3.4, Who = "Nate", Text = "And a lot of ammo.", Hold = 2.4 },
				{ At = 6.0, Who = "Elena", Text = "And a better plan.", Hold = 2 },
			},
		},
	} :: { Shot },
}

-- control hints: shown once, the first time you walk into a HintZone part with that Hint id.
-- Keys: what to press, per input (Keyboard / Gamepad / Touch). Text: what it does.
Story.Hints = {
	Move = { Keys = { Keyboard = "W A S D", Gamepad = "LEFT STICK", Touch = "THUMBSTICK" }, Text = "Move. Follow the trail east into the ruins." },
	Vault = { Keys = { Keyboard = "RUN", Gamepad = "RUN", Touch = "RUN" }, Text = "Run at low walls to vault straight over them." },
	Clamber = { Keys = { Keyboard = "SPACE", Gamepad = "A", Touch = "JUMP" }, Text = "Jump at a chest-high block to climb onto it." },
	Climb = { Keys = { Keyboard = "SPACE", Gamepad = "A", Touch = "JUMP" }, Text = "Pale, chipped edges can be grabbed. Jump at one to hang from it." },
	ClimbUp = { Keys = { Keyboard = "W + SPACE", Gamepad = "STICK + A", Touch = "STICK + JUMP" }, Text = "Lean toward the next edge and jump to reach it. C lets go." },
	Gap = { Keys = { Keyboard = "SPACE", Gamepad = "A", Touch = "JUMP" }, Text = "Jump the gap at a run. Fall short and you'll grab the far edge." },
	Slide = { Keys = { Keyboard = "A / D", Gamepad = "LEFT STICK", Touch = "THUMBSTICK" }, Text = "Steer down the slide. Jump to leap off it." },
	Cover = { Keys = { Keyboard = "SPACE", Gamepad = "A", Touch = "COVER" }, Text = "Press Space at a crate to take cover. Aim to pop out; fire without aiming to blind fire." },
	Aim = { Keys = { Keyboard = "RIGHT MOUSE", Gamepad = "L2", Touch = "AIM" }, Text = "Aim. Shots land where the reticle's dot is." },
	Fire = { Keys = { Keyboard = "LEFT MOUSE", Gamepad = "R2", Touch = "FIRE" }, Text = "Fire. Reload with R when the magazine runs dry." },
	Reload = { Keys = { Keyboard = "R", Gamepad = "Y", Touch = "RELOAD" }, Text = "Reload. If the magazine is empty the slide locks back first." },
}

-- treasures: hidden pieces you can find. The popup shows the name and how many of the chapter's you have.
Story.Treasures = {
	{ Id = "ch1_bead", Chapter = 3, Name = "Silver Mosaic Inca Earring" },
	{ Id = "ch1_whistle", Chapter = 3, Name = "Jeweled Silver Monkey" },
	{ Id = "ch1_mirror", Chapter = 3, Name = "Decorated Gold Ring" },
	{ Id = "ch1_pin", Chapter = 3, Name = "Silver Llama" },
	{ Id = "ch1_spool", Chapter = 3, Name = "Golden Inca Cup" },
	{ Id = "ch2_turtle", Chapter = 3, Name = "Silver Turtle" },
}

function Story.treasure(id: string): { Id: string, Chapter: number, Name: string }?
	for _, t in Story.Treasures do
		if t.Id == id then return t end
	end
	return nil
end

-- the title screen: slow drifting shots of the jungle, a fade between each, looping
Story.TitleShots = {
	{ From = "Cam_Title1", To = "Cam_Title1b" },
	{ From = "Cam_Title2", To = "Cam_Title2b" },
	{ From = "Cam_Title3", To = "Cam_Title3b" },
}
Story.TitleShotTime = 12
-- where your character waits while the title is up (so the jungle around the title cameras is loaded)
Story.TitleHold = "Jungle_Hold"

-- sound (Roblox's licensed library: Pro Sound Effects ambiences, APM music). Swap an id to change a sound.
--   Ambience   looping beds played flat (no position) while you're in a chapter that uses that set, and on the title
--   Spots      looping 3D sounds at a marker (heard near it, fading with distance)
--   TitleMusic plays under the title screen, fades out when a chapter starts
Story.Audio = {
	TitleMusic = { Id = 137345906601673, Volume = 0.4 },	Desert = {
		Ambience = {
			{ Id = 9114892930, Volume = 0.4 }, -- wind over the sand and round the tower (loops)
		},
		Spots = {},
	},
	OceanNight = {
		Ambience = {
			{ Id = 9118187543, Volume = 0.55 }, -- open water against the hull (loops)
			{ Id = 9114892930, Volume = 0.10 }, -- wind over the deck
		},
		Spots = {},
	},
	Jungle = {
		Ambience = {
			{ Id = 9112801967, Volume = 0.32 }, -- day: birds, insects (loops)
			{ Id = 9114892930, Volume = 0.12 }, -- distant birds and cicadas, under it
		},
		Spots = {
			{ Id = 9118187543, Volume = 0.7, Marker = "Ch1_BoatTo", Near = 12, Far = 110 }, -- the river at the landing
			{ Id = 9118187543, Volume = 0.4, Marker = "Creek_Sound", Near = 8, Far = 70 }, -- the creek on the trail
		},
	},
}

-- lighting per chapter (applied on your screen only; the place's own lighting is untouched)
Story.Lighting = {	-- the prologue: the Kazakh desert late in the afternoon. A low gold sun raking long shadows over the dunes, dust
	-- hanging in the air, hard contrast on the concrete.
	Desert = {
		-- a war is on: late sun through smoke and dust, colour drained a little
		ClockTime = 17.3,
		Brightness = 2.9,
		Ambient = Color3.fromRGB(108, 88, 70),
		OutdoorAmbient = Color3.fromRGB(160, 132, 104),
		ExposureCompensation = 0,
		Atmosphere = { Density = 0.42, Offset = 0.1, Color = Color3.fromRGB(204, 172, 134), Decay = Color3.fromRGB(150, 98, 62), Glare = 0.35, Haze = 2.8 },
		ColorCorrection = { Saturation = -0.08, Contrast = 0.22, Brightness = 0, TintColor = Color3.fromRGB(255, 222, 184) },
		Bloom = { Intensity = 0.45, Size = 24, Threshold = 1.8 },
		SunRays = { Intensity = 0.16, Spread = 0.7 },
	},
	-- the jungle: late-afternoon sun through the canopy, cool green shade, warm haze in the long sightlines. The grade
	-- lifts the existing leaf/stone variation without tinting it into a flat green wash.
	-- the title chart: warm lamplight on old paper, strong contrast in the relief, dark edges. The 3D map is the
	-- backdrop; the UI only darkens the bottom where the menu sits.
	TitleChart = {
		ClockTime = 17.1,
		Brightness = 2.6,
		Ambient = Color3.fromRGB(86, 62, 36),
		OutdoorAmbient = Color3.fromRGB(133, 98, 55),
		ExposureCompensation = 0.1,
		Atmosphere = { Density = 0.18, Offset = 0.18, Color = Color3.fromRGB(111, 86, 52), Decay = Color3.fromRGB(46, 31, 16), Glare = 0.1, Haze = 1.0 },
		ColorCorrection = { Saturation = -0.1, Contrast = 0.12, Brightness = 0.02, TintColor = Color3.fromRGB(255, 235, 197) },
		Bloom = { Intensity = 0.25, Size = 22, Threshold = 2.2 },
	},
	-- Chapter 1: the Pacific after midnight. Moonlight, cold blue haze, the ship's sodium worklights the only warm
	-- thing in frame. The grade keeps the night readable without turning it into day.
	OceanNight = {
		ClockTime = 0.4,
		Brightness = 1.2,
		Ambient = Color3.fromRGB(28, 36, 48),
		OutdoorAmbient = Color3.fromRGB(48, 58, 74),
		ExposureCompensation = -0.15,
		Atmosphere = { Density = 0.45, Offset = 0.12, Color = Color3.fromRGB(44, 60, 80), Decay = Color3.fromRGB(18, 26, 38), Glare = 0.3, Haze = 2.4 },
		ColorCorrection = { Saturation = -0.06, Contrast = 0.12, Brightness = 0.0, TintColor = Color3.fromRGB(214, 226, 248) },
		Bloom = { Intensity = 0.35, Size = 24, Threshold = 2.2 },
		SunRays = { Intensity = 0.06, Spread = 0.6 },
	},
	Jungle = {
		ClockTime = 16.2,
		Brightness = 2.2,
		Ambient = Color3.fromRGB(52, 60, 54),
		OutdoorAmbient = Color3.fromRGB(112, 122, 108),
		ExposureCompensation = 0,
		Atmosphere = { Density = 0.42, Offset = 0.18, Color = Color3.fromRGB(214, 207, 188), Decay = Color3.fromRGB(104, 116, 92), Glare = 0.22, Haze = 2 },
		ColorCorrection = { Saturation = 0.22, Contrast = 0.14, Brightness = 0, TintColor = Color3.fromRGB(255, 247, 228) },
		Bloom = { Intensity = 0.55, Size = 20, Threshold = 1.6 },
		SunRays = { Intensity = 0.28, Spread = 0.8 },
	},
}

function Story.chapter(n: number): Chapter?
	for _, c in Story.Chapters do
		if c.Number == n then
			return c
		end
	end
	return nil
end

-- the boat's way up the river in the opening: marker names in order (workspace.Markers). It follows a smooth curve
-- through them, so add or move a marker to change its line; the last one is where (and which way) it moors.
Story.BoatPath = { "Ch1_BoatFrom", "Ch1_BoatVia1", "Ch1_BoatVia2", "Ch1_BoatVia3", "Ch1_BoatVia4", "Ch1_BoatTo" }
-- banter while you play: walking into a BarkZone (tagged, with a Bark attribute) plays its lines once, as subtitles,
-- without taking control away. Each line stays up Hold seconds, then the next one comes.
Story.Barks = {	-- PROLOGUE
	pro_yard = {
		{ Who = "Wade", Text = "Watch your step. Nobody's been out here since the nineties.", Hold = 3.0 },
		{ Who = "Rook", Text = "Then nobody's going to mind if I break a window.", Hold = 2.6 },
	},
	pro_door = {
		{ Who = "Rook", Text = "Chained. From the inside. Somebody really didn't want visitors.", Hold = 3.0 },
		{ Who = "Wade", Text = "East side. There's a service ladder on that shaft - looks like it still goes up.", Hold = 3.2 },
	},
	pro_climb = {
		{ Who = "Wade", Text = "Easy does it. I'm not carrying you back to the truck.", Hold = 2.8 },
	},
	pro_ladder = {
		{ Who = "Wade", Text = "Six floors, kid. Don't look down.", Hold = 2.4 },
		{ Who = "Rook", Text = "Wasn't planning to.", Hold = 1.8 },
	},
	pro_pipe = {
		{ Who = "Rook", Text = "Ladder stops here. Drainpipe it is.", Hold = 2.4 },
		{ Who = "Wade", Text = "That pipe's older than you are!", Hold = 2.2 },
	},
	pro_view = {
		{ Who = "Rook", Text = "You should see the view from up here.", Hold = 2.4 },
		{ Who = "Wade", Text = "I can see it just fine from down here, thank you!", Hold = 2.6 },
	},
	pro_inside = {
		{ Who = "Rook", Text = "I'm in. Smells like old paper and bad decisions.", Hold = 2.8 },
		{ Who = "Wade", Text = "Sounds like my apartment!", Hold = 2.0 },
	},
	ch1_wall = {
		{ Who = "Sully", Text = "You really think Francis Drake came all the way up here, huh? We're an awful long way from England.", Hold = 4.0 },
	},
	ch1_cliff = {
		{ Who = "Sully", Text = "Well? Maybe you're not reading that thing right. Let me see it.", Hold = 3.2 },
		{ Who = "Nate", Text = "No, this is the place.", Hold = 2.0 },
		{ Who = "Sully", Text = "There's nothing here, Nate. Another goddamn dead end.", Hold = 3.0 },
		{ Who = "Nate", Text = "Easy, Sully. Just relax. Let's take a look around.", Hold = 2.8 },
	},
	ch1_top = {
		{ Who = "Sully", Text = "Oh, man, this is like trying to find a bride in a brothel.", Hold = 3.4 },
	},
	ch1_slide = {
		{ Who = "Sully", Text = "Find anything? Be careful up there.", Hold = 2.8 },
	},
	ch1_court = {
		{ Who = "Sully", Text = "Well, now this is more like it! What do you think this is - Incan?", Hold = 3.4 },
		{ Who = "Nate", Text = "Nah, it's older than that. Like two thousand years older.", Hold = 3.0 },
		{ Who = "Nate", Text = "Hey, there's something funny about the ground down there!", Hold = 2.8 },
		{ Who = "Sully", Text = "It's hollow. We gotta find a way to smash through this.", Hold = 3.0 },
	},
	ch1_trail = {
		{ Who = "Sully", Text = "What a warm and homey place, huh?", Hold = 2.6 },
		{ Who = "Nate", Text = "Not quite what you were expecting, huh?", Hold = 2.4 },
		{ Who = "Sully", Text = "Yeah - where's all the damn gold?", Hold = 2.6 },
	},
	ch1_creek = {
		{ Who = "Sully", Text = "Aw, don't tell me you're gonna swim in that!", Hold = 2.8 },
		{ Who = "Nate", Text = "I've been in worse! ...I am really wet.", Hold = 2.8 },
	},
	ch1_log = {
		{ Who = "Nate", Text = "Ah, this looks safe. Whoa - Uh-oh...", Hold = 2.6 },
		{ Who = "Sully", Text = "Uh, Nate... Get out of there - now!", Hold = 2.6 },
	},
	ch1_ridge = {
		{ Who = "Sully", Text = "Now it looks like we're getting somewhere.", Hold = 2.8 },
		{ Who = "Nate", Text = "After that, we better be.", Hold = 2.4 },
	},
	ch1_hall = {
		{ Who = "Sully", Text = "Oh man...", Hold = 2.0 },
		{ Who = "Nate", Text = "The temple must have been built around this.", Hold = 2.8 },
	},
	ch1_clearing = {
		{ Who = "Nate", Text = "Wait - Sully, do you hear that?", Hold = 2.4 },
		{ Who = "Sully", Text = "Uh, think we're gonna need the flashlights for this one.", Hold = 3.0 },
	},
	ch2_boulder = {
		{ Who = "Sully", Text = "Good work, kid! Uh, think we're gonna need the flashlights for this one.", Hold = 3.6 },
	},
	ch2_helmet = {
		{ Who = "Nate", Text = "No, it wasn't Drake. Check this out. Looks like the Spanish got here before he did.", Hold = 3.8 },
		{ Who = "Sully", Text = "Nate, I'm not looking for a lousy piece of tin! I'm up to my eyeballs in debt! I was really countin' on this one.", Hold = 4.2 },
		{ Who = "Nate", Text = "Too many big bar tabs in Lima, I guess?", Hold = 2.6 },
		{ Who = "Sully", Text = "That, and well, just a few bad deals.", Hold = 2.6 },
	},
	ch2_barrel = {
		{ Who = "Sully", Text = "That'll work.", Hold = 2.2 },
	},
	ch2_chain = {
		{ Who = "Sully", Text = "Here - let me do that. I'll hold it open. See if you can jam it from the other side.", Hold = 4.0 },
	},
	ch2_cart = {
		{ Who = "Nate", Text = "All right, let go. This oughta hold it. Hurry, Sully!", Hold = 3.2 },
		{ Who = "Sully", Text = "Let's hope this place has a back door, huh?", Hold = 2.8 },
	},
	ch2_brazier = {
		{ Who = "Nate", Text = "Looks like this thing is some kind of lamp, or brazier. See if you can light it.", Hold = 3.6 },
		{ Who = "Sully", Text = "So after all your bitching about the cigar, now it comes in handy, huh?", Hold = 3.6 },
	},
	ch2_lantern = {
		{ Who = "Sully", Text = "Nice! Beautiful!", Hold = 2.4 },
	},
	ch2_symbol1 = {
		{ Who = "Nate", Text = "'The order of these signs has some importance.'", Hold = 2.8 },
		{ Who = "Sully", Text = "Hey, something's happening!", Hold = 2.2 },
	},
	ch2_symbol4 = {
		{ Who = "Sully", Text = "Whoa! Pretty deep.", Hold = 2.4 },
		{ Who = "Nate", Text = "Okay - getting somewhere.", Hold = 2.4 },
	},
	ch2_symbol_wrong = {
		{ Who = "Nate", Text = "Wait - the journal shows a specific order: Square Cog, Human Figure, Spider, Angry Face.", Hold = 3.4 },
	},
	ch2_ladder = {
		{ Who = "Sully", Text = "I think there's a ladder behind all this rubble. ...Whaha, wow! Let's get goin'.", Hold = 3.4 },
	},
	ch2_brazier2 = {
		{ Who = "Sully", Text = "Let's get goin'.", Hold = 2.0 },
	},
	ch2_sluice = {
		{ Who = "Nate", Text = "Okay - getting somewhere.", Hold = 2.2 },
		{ Who = "Sully", Text = "Aw, don't tell me you're gonna swim in that!", Hold = 2.6 },
		{ Who = "Nate", Text = "I've been in worse!", Hold = 2.0 },
	},
	ch2_sullydoor = {
		{ Who = "Nate", Text = "I made it! I'm on the other side!", Hold = 2.2 },
		{ Who = "Sully", Text = "Can you get this open? ...Nice one!", Hold = 2.8 },
	},
	ch2_dualchain = {
		{ Who = "Sully", Text = "I've got this one.", Hold = 2.2 },
		{ Who = "Nate", Text = "Ah, this looks safe.", Hold = 2.2 },
	},
	ch2_walkway = {
		{ Who = "Nate", Text = "Whoa - Uh-oh... Oh no no no no NO NO!!", Hold = 2.8 },
		{ Who = "Sully", Text = "Uh, Nate... Get out of there - now!", Hold = 2.6 },
	},
	ch1_go = {
		{ Who = "Elena", Text = "Deck's clear! The bow - now, before more of them come over the rail!", Hold = 3.6 },
	},
	ch1_jump = {
		{ Who = "Elena", Text = "She's going down! The seaplane - jump, Nate, jump!", Hold = 3.2 },
	},
}

-- the score: cues that swell in when you walk into a MusicZone with that Music id (once per session). A new cue
-- cross-fades the old one out; a cutscene fades it out. Tracks are licensed Roblox audio (APM Music).
--   Id, Volume, FadeIn / FadeOut (seconds), Length = seconds before it fades out (nil: play to the end)
Story.Music = {
	ch1_climb = { Id = "rbxassetid://9046506025", Volume = 0.32, FadeIn = 3, FadeOut = 3, Length = 40 }, -- tense, building
	ch1_vista = { Id = "rbxassetid://125879950348378", Volume = 0.5, FadeIn = 0.4, FadeOut = 2 }, -- the ruins come into view
	ch1_temple = { Id = "rbxassetid://125879950348378", Volume = 0.55, FadeIn = 0.6, FadeOut = 3 }, -- the temple from the ridge
}

-- the LOOK button's prompt, per input
Story.LookKeys = { Keyboard = "T", Gamepad = "\u{2192}", Touch = "TAP" }
return Story
