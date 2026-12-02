# Profiles of first-party (in-house) game engines: what is publicly known

Source-quality legend used throughout:
- **[fetched]**: I read the page itself in this session.
- **[search summary]**: the claim comes from a search-engine summary of the page; I did not open the page. Treat it as likely but unverified.
- **[second-hand]**: a fan translation, aggregator or press write-up of someone else's talk or reporting.
- **[anon-sourced]**: press reporting based on anonymous staff. It is not an on-record studio statement.

No leaked source code was used.

---

## 1. Which systems are documented as in-house, and which are licensed?

### Takeaway
None of these "in-house" engines is fully in-house. Every studio licenses or adopts some outside pieces, most often physics (Havok, Bullet, or the "commercial physics engine" Guerrilla replaced) and animation (NaturalMotion's Euphoria in RAGE). What they build themselves are the parts that set their games apart: the renderer, streaming, scripting and data languages, audio engines (RAGE Audio), job systems (Naughty Dog's fibers) and, above all, editors and pipeline tools. Guerrilla went the other way on physics: it replaced a licensed engine with its own, Jolt, and released it as open source.

### Cited Findings

**RAGE (Rockstar)**
- RAGE builds in two outside libraries: Euphoria (NaturalMotion, proprietary) for character animation and Bullet (open source) for physics. Euphoria is built into RAGE's source code. — [Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine) [search summary]; [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software)) [search summary]
- GTA IV was the first Rockstar game to use Euphoria, and Red Dead Redemption (2010) the second. For RDR, Rockstar described RAGE's built-in physics for cloth and water, plus Bullet and Euphoria for unscripted body animation on impact. — [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software)) [search summary]; [TechRadar, "Rockstar pushes in-game physics envelope"](https://techradar.com/news/gaming/rockstar-pushes-in-game-physics-envelope-597497) [search summary]
- Phil Hooker, Rockstar's director of technology, said they use Euphoria "to enhance the physics-based reactions of both humans and animals" and have "really evolved it" on Red Dead Redemption 2. — [Wccftech](https://wccftech.com/rockstar-euphoria-evolved-rdr2/) [search summary; second-hand interview]
- **Audio is in-house.** "RAGE Audio" was presented at GDC 2014 by Alastair MacGregor, Rockstar North's lead audio programmer, in "The Sound of Grand Theft Auto V". The listed design goals were cross-platform consistency, scaling to large projects, high performance, memory efficiency and predictable streaming. Core features were modular asset design, voice virtualisation and flexible routing. The talk also covered Rockstar's own mixing engine and real-time synthesis/DSP. — [MacGregor GDC 2014 slides (PDF mirror)](https://gta.com.ua/img/news/sound-of-gta5-gdc2014.pdf) [search summary of slides]; [GDC Vault listing](https://gdcvault.com/play/1021165/The-Sound-of-Grand-Theft) [search summary]
- One secondary blog says Rockstar's procedural-audio synthesis toolkit ("AMP", in the style of Pure Data or Max) was built inside their engine. — [Splice blog](https://splice.com/blog/?p=16269) [search summary; second-hand, low confidence]

**Nintendo (Zelda: Breath of the Wild / Tears of the Kingdom)**
- The BotW team licensed **Havok** for physics. The "chemistry engine" is a separate in-house system that sits beside it. — [Tom's Guide on GDC 2017 talk](https://www.tomsguide.com/us/zelda-breath-wild-design,news-24586.html) [search summary]; [GamesBeat](https://gamesbeat.com/the-legend-of-zelda-breath-of-the-wild-makes-chemistry-just-as-important-as-physics/) [search summary]
- The CEDEC 2017 talks, in Matt Walker's fan translation, say Havok was chosen as the physics engine and artists did not use the Havok environment directly. Physics data went through DCC plugins, and checks stopped unsafe physics data getting into the ROM. — [Walker's translation of CEDEC 2017 talks (gist)](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399) [fetched; second-hand translation]
- In-house tools named at CEDEC 2017 [fetched; second-hand translation, same gist]:
  - **"Zelda Editor"**: called "the kernel of project operations". It merged bug and task management, tied tasks to game data, and filed in-world bug reports that logged coordinates, scene and event/dungeon info automatically.
  - **LayoutEditor**: Nintendo's own UI tool, extended so designers place and animate screens while programmers own the logic.
  - **SLink**: click an actor in-game to open its sound table.
  - **AssetBinder**: a sound asset manager with search, batch volume, automatic conversion and versioning.
  - An artist launcher that syncs Maya settings and runs automatic tool tests.
  - A database viewer.
  - Jenkins automation.
- Houdini (licensed DCC) was used to rebuild terrain collision and ray-cast the world into voxel data, recomputed overnight. — [bilibili report on CEDEC](https://www.bilibili.com/opus/969855232393609225) [search summary; second-hand]

**Naughty Dog**
- The **DC** data/scripting language was built in **PLT Scheme**, a Lisp that was later renamed Racket. Jason Gregory's GDC 2009 slides say both script types were "based on PLT Scheme (a Lisp variant)" and give its macro system as one reason for the choice. Dan Liebgold's GDC 2008 talk "Adventures in Data Compilation" describes building DC in Scheme. — [Gregory, GDC 2009 "State-Based Scripting in Uncharted 2" (PDF)](https://www.gameenginebook.com/resources/gdc09-statescripting-uncharted2.pdf) [search summary of slides]; [Liebgold, "Adventures in Data Compilation"](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182) [search summary]
- The job system is in-house and **fiber-based**. Christian Gyrling presented it at GDC 2015 in "Parallelizing the Naughty Dog Engine Using Fibers". — [GDC Vault](https://gdcvault.com/play/1022187/Parallelizing-the-Naughty-Dog-Engin) [search summary]

**Guerrilla / Decima**
- Guerrilla **replaced "a commercial physics engine"** with its own **Jolt Physics** for Horizon Forbidden West. Jolt started as a personal hobby project and is now open source. The page does *not* name the previous engine. — [Guerrilla, "Architecting Jolt Physics for Horizon Forbidden West" (Jorrit Rouwe, 25 Jul 2022)](https://guerrilla-games.com/read/architecting-jolt-physics-for-horizon-forbidden-west) [fetched]
- Procedural vegetation placement is in-house. It has its own graph editor where artists write the placement rules, and it runs on the GPU. — [Guerrilla, "GPU-based procedural placement in Horizon Zero Dawn"](https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn) [search summary]

**id Software (id Tech)**
- id Tech uses **its own shading language**: a custom compiler translates it into each platform's shader language. — [PC Games Hardware interview with Billy Khan (German)](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/) [fetched]
- The **id Studio** level editor and the rest of the toolset were rewritten for Vulkan along with the game. — [PCGH Khan interview](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/) [fetched]

**Frostbite (EA DICE)**
- Frostbite is developed by EA DICE and has been Battlefield's engine since Battlefield: Bad Company (2008). — [Wikipedia: Frostbite](https://www.Wikipedia.org/wiki/Frostbite_3) [search summary]

**Remedy Northlight**
- Remedy describes Northlight as "a focused, state-of-the-art game engine and toolset developed by Remedy". In its framing, "Northlight" covers the engine, tools and apps, content pipelines and the team. — [Remedy, "Northlight in 2023"](https://www.remedygames.com/article/northlight-in-2023) [fetched]. That page does not list licensed middleware.

### Inferences
- The usual split is to **license what is hard and generic** (rigid-body physics, DCC tools such as Maya and Houdini, CI such as Jenkins) and **own what shapes the game's feel and the team's daily work** (scripting and data languages, editors, audio mixing, state and "chemistry" rules, renderer). Nintendo shows this well: Havok handles movement, and the chemistry rules that define BotW are its own.
- Guerrilla's Jolt shows physics moving *in-house* when the licensed engine clashes with the engine's threading and streaming model. Physics was not too hard to license; it just didn't fit.
- For a small custom C# engine, the pattern that carries over is buying or adopting physics and spending in-house effort on tools (Nintendo's "Zelda Editor" tying bugs and tasks to world data) and data or scripting.

### Gaps
- **RAGE:** no source I retrieved confirms when Bullet was first adopted, or whether RAGE still uses Bullet in RDR2/GTA VI. Origins are now covered from Wikipedia in section 3. Nothing I retrieved covers RAGE's world streaming or the RPF archive format; RPF knowledge appears to come from the modding community, so it is unofficial.
- **Decima's previous physics engine:** often assumed to be Havok, but Guerrilla's own page says only "a commercial physics engine". Not confirmed.
- **Naughty Dog's "Charter"** level/world editor: no result confirmed the name or what it does. Unverified.
- **Nintendo:** no source on whether the BotW/TotK engine is shared across EPD teams. No headcount for the engine team. The Automaton article on TotK automation was truncated when fetched.
- **id:** I found no Billy Khan or id statement explaining *why* MegaTexture was dropped (see section 2).
- **Frostbite:** no primary source listing which middleware it licenses (audio, physics, etc.).

---

## 2. What makes each engine architecturally notable (streaming, renderer, tools, scripting)?

### Takeaway
The public talks show a few recurring patterns:
- **Graph or retained-mode rendering:** Frostbite's FrameGraph.
- **Lightweight task scheduling:** Naughty Dog's fiber jobs.
- **Data and scripting languages built for designers:** Naughty Dog's Scheme-based DC and state scripts, and Snowdrop's node graphs everywhere.
- **Runtime procedural generation to save memory and bake time:** Guerrilla's GPU placement.
- **Rule-based simulation layers on top of physics:** Nintendo's chemistry engine.
- **Small, unified shader sets with tools running beside the game:** id Tech.

### Cited Findings

**Naughty Dog engine (Uncharted, The Last of Us)**
- **Fiber job system.** Gyrling's GDC 2015 talk covers the engine changes needed to run The Last of Us Remastered at 60 fps on PS4. Because the PS3 architecture was so different, large parts were rewritten and parallelised with fibers. It covers the fiber job system, a "frame-centric" engine design, memory allocation patterns and lock strategies. Fibers are described as like a partial thread with minimal overhead, and jobs can yield so other jobs run. The slides were published as a 94-page PDF. — [GDC Vault](https://gdcvault.com/play/1022187/Parallelizing-the-Naughty-Dog-Engin) [search summary]; [Naughty Dog 2015 GDC blog post](https://www.naughtydog.com/blog/2015_naughty_dog_gdc_talks_and_art_bootcamp) [search summary]
- The talk directly inspired open-source implementations such as FiberTaskingLib. — [FiberTaskingLib](https://WWW.GITHUB.COM/RichieSams/FiberTaskingLib) [search summary]
- **State scripts.** Gregory's GDC 2009 talk describes "state scripts" that extend the game object model with finite-state-machine behaviour. In one example, a gate has states locked, opening and open, and each state defines on-start, per-frame and event handlers. They were inspired by GOAL, the Lisp-like language used on Crash and Jak. — [Gregory GDC 2009 slides](https://www.gameenginebook.com/resources/gdc09-statescripting-uncharted2.pdf) [search summary]

**Guerrilla Decima (Killzone Shadow Fall, Horizon, Death Stranding)**
- **Jolt Physics** was built around two problems the old engine caused: bottlenecks when **streaming** data in, and when interacting with the **multithreaded game-object update**. The two systems described are a **lock-free broadphase** and a **lock-free simulation-island building algorithm**. Reported result: lower memory and executable size, **double the simulation frequency**, and less CPU time. — [Guerrilla, Jolt talk page](https://guerrilla-games.com/read/architecting-jolt-physics-for-horizon-forbidden-west) [fetched]
- **GPU procedural placement (Horizon Zero Dawn, GDC 2017, Jaap van Muijden)** [search summary of slides]:
  - It dynamically creates the world around the player, from an artist-facing graph editor down to GPU compute algorithms.
  - It moved from CPU to GPU because "bake times were a big problem and iteration was slow".
  - It places all vegetation: "500+ asset types, 100.000+ objects in scene, ~250µs avg busy load on GPU", with world data of "~4MB/km2".
  — [Guerrilla read page](https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn); [GDC 2017 slides PDF](https://www.guerrilla-games.com/media/News/Files/GDC2017_VanMuijden_GPUBasedProceduralPlacementInHorizonZeroDawn.pdf)

**Nintendo, Breath of the Wild**
- **Chemistry engine (GDC 2017, Fujibayashi / Takizawa / Dohta).** Technical director Takuhiro Dohta framed it this way: if a physics engine is a "rule-based movement calculator", a chemistry engine is a "rule-based state calculator". It decides what happens between elements and elements, elements and materials, and materials and materials. The stated rationale: puzzles whose solutions reference how the real world works let players solve them "instinctively". — [GamesBeat](https://gamesbeat.com/the-legend-of-zelda-breath-of-the-wild-makes-chemistry-just-as-important-as-physics/) [search summary]; [Thumbsticks](https://www.thumbsticks.com/gdc-17-breath-of-the-wild-science-lies) [search summary]
- The famous 2D "8-bit" prototype was actually running in 3D with the game's physics and chemistry engines underneath. — [Nintendo Wire](https://nintendowire.com/news/2017/03/01/breath-wild-presentation-gdc-showcases-development-ideology-weird-early-concepts/) [search summary]
- **Tools and pipeline (CEDEC 2017)** [fetched; second-hand translation]:
  - Main ROMs were built every 5 minutes. Manual submits made up 52% of builds and Jenkins 48%.
  - Smoke tests ran on hardware, and failing ROMs were pulled.
  - A `ZELDA_ERROR` mechanism surfaced data problems, about 6,000 in total. Hot reload allowed fixing data on the fly.
  - The first test play logged 617 freezes in two days, which pushed debugging earlier.
  - A "Game Over View" heat-mapped deaths, and auto-saves were added in response.
  - The map was split into 120 sections at 4 zoom levels, with textures regenerated overnight.
  - Jenkins scattered environmental sound emitters by rule, such as birds only near healthy trees.
  - Tasks were shown as in-world signs and as a field completion map.
  — [Walker translation gist](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- CEDEC 2017 had eight BotW sessions, covering graphics, sound, level design, debugging and more. — [Kotaku](https://kotaku.com/breath-of-the-wilds-biggest-design-secret-lots-of-tria-1819113140) [search summary]

**Frostbite: FrameGraph (GDC 2017, Yuriy O'Donnell)**
- FrameGraph is a rendering abstraction built on a graph of all render passes and resources, so features can be written in a "decoupled and modular way" while staying efficient. It was motivated by one engine running games from Plants vs. Zombies to Battlefield 1. It is a multi-phase, retained-mode API (setup → compile → execute). Passes are declared with C++ lambdas, so legacy code can be wrapped with minimal change. Claimed results: better extensibility, simpler async compute, automatic ESRAM aliasing and "tons" of GPU memory saved. — [SlideShare deck](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite) [search summary]; [GDC Vault](https://gdcvault.com/play/1024612/FrameGraph-Extensible-Rendering-Architecture-in) [search summary; Vault page gated]
- The talk directly inspired others' render graphs, for example The Machinery. — [Machinery blog archive](https://ruby0x1.github.io/machinery_blog_archive/post/high-level-rendering-using-render-graphs) [search summary]

**id Tech 6 / 7 (Doom 2016, Doom Eternal)**
- **id Tech 6 (Doom 2016)** [search summary; third-party frame analysis, not an id statement]:
  - Uses **virtual texturing**: 16k×8k atlases of 128×128 tiles cached by visibility.
  - Renders opaque geometry and decals with **clustered forward** shading. The frustum is split into 3072 clusters (16×8×24) with logarithmic depth slices.
  — [Adrian Courrèges, "DOOM (2016) Graphics Study"](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- The SIGGRAPH 2016 talk "The Devil is in the Details" was given by Tiago Sousa and Jean Geffroy. Sousa, formerly of Crytek, became lead renderer programmer after John Carmack left. — [DoomWiki: id Tech 6](https://www.doomwiki.org/wiki/Id_Tech_6) [search summary]
- **id Tech 7 (Doom Eternal), per lead engine programmer Billy Khan** [fetched; my translation from German]:
  - **Vulkan only.** OpenGL was dropped ("For me it was clear: OpenGL can go"), first in id Tech 6, then fully in 7.
  - **Very few shaders.** "Maybe 500 pipelines", and about five shaders produce 97% of what is on screen. Lighting and shadows share one code path.
  - **Memory.** Dedicated memory pools per system, such as a World Geometry Manager for geometry, particles and static meshes. Pools are defragmented at runtime, and the texture streamer loads the lowest mips first.
  - **Pop-in.** The aim is zero pop-in by keeping silhouettes intact across LODs.
  - **GPU.** Async compute does about 80% of the image, and GPU utilisation is about 97%. Temporal AA uses motion vectors.
  - **Tools.** Tools run at the same time as the game, so artists edit particles or materials while the world renders in another window.
  - **Philosophy.** Simple code that is easy to change, and a preference for generalists.
  — [PCGH interview](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/)
- **MegaTexture was dropped in id Tech 7.** Wikipedia lists higher texture and geometric detail "as a result of dropping the MegaTexture pipeline". DoomWiki's community analysis says the engine no longer uses megatextures and its shader pipeline is forward, not deferred. — [Wikipedia: id Tech 7](https://Www.wikipedia.org/wiki/Id_Tech_7) [search summary]; [DoomWiki: id Tech 7](https://www.doomwiki.org/wiki/Id_Tech_7) [search summary; community analysis]; [TweakTown](https://www.tweaktown.com/news/70174/doom-eternal-first-game-use-id-tech-7-engine/index.html) [search summary]

**Rockstar RAGE**
- RDR2-era RAGE added DirectX 12, physically based rendering, volumetric clouds and fog, precomputed global illumination, and a Vulkan renderer on PC. — [Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine) [search summary]
- RAGE Audio aims at "predictable streaming" and voice virtualisation, built for a large open world. — [MacGregor slides](https://gta.com.ua/img/news/sound-of-gta5-gdc2014.pdf) [search summary]

**Brief engines**
- **Snowdrop (Massive / Ubisoft):** its core is a **node-based system** that touches "all the systems of the engine, from rendering, to AI, to mission scripting and the UI". Massive's engine lead calls it a major shift from earlier tooling, where C++ programmers had to build everything. It debuted with The Division (shown at E3 2013). — [Wikipedia: Snowdrop](https://en.wikipedia.org/wiki/Snowdrop_(game_engine)) [search summary]; [Massive, "The History of Snowdrop"](https://massive.se/?p=11738) [search summary]; [MCV, GDC 2014 Rodrigo Cortes](https://mcvuk.com/?p=77365) [search summary]
- **Ubisoft Anvil:** made by Ubisoft Montreal for the first Assassin's Creed. It was named Scimitar until 2009 and AnvilNext until 2020. An upgraded version runs AC Shadows. — [Wikipedia: Ubisoft Anvil](https://www.wikipedia.org/wiki/AnvilNext) [search summary]; [Ubisoft technology page](https://ubisoft.com/en-us/company/how-we-make-games/technology) [search summary]
- **Remedy Northlight:** debuted in Quantum Break (2016) and was then used in Control, Alan Wake 2 and Control Resonant.
  - Control mixed precomputed large-scale GI with ray-traced near-field lighting, and kept shadow maps for large-area shadows.
  - In Alan Wake 2, mesh shaders let it do occlusion culling to single-pixel precision with everything as an occluder.
  — [PC Games Hardware, Northlight history](https://www.pcgameshardware.de/Control-Resonant-Spiel-75469/Specials/Northlight-Engine-Quantum-Break-Control-Alan-Wake-2-Raytracing-Pathtracing-1553696/) [search summary]; [Remedy, "How Northlight makes Alan Wake 2 shine"](https://www.remedygames.com/article/how-northlight-makes-alan-wake-2-shine) [search summary]. Remedy's 2023 post mentions OpenUSD content workflows. — [Remedy, "Northlight in 2023"](https://www.remedygames.com/article/northlight-in-2023) [fetched]
- **Bungie Tiger (Destiny):** Bungie's proprietary engine, described as a modified version of the Halo-era Blam engine. At GDC 2015, Chris Butcher gave "Lessons from the Core Engine Architecture of Destiny" ("we built games based on the Halo engine for ten years"). Natalya Tatarchuk presented Destiny's renderer at SIGGRAPH 2013 and GDC 2015. — [Shacknews](https://shacknews.com/article/137075/what-engine-destiny-2) [search summary]; [GDC Vault, Butcher](https://gdcvault.com/play/1022106/Lessons-from-the-Core-Engin) [search summary]; [Tatarchuk SIGGRAPH 2013 PDF](https://advances.realtimerendering.com/s2013/Tatarchuk-Destiny-SIGGRAPH2013.pdf) [search summary]
- **Konami Fox Engine:** proprietary. Development began with Kojima's team after MGS4 (2008), and it debuted in 2013. — [rudyfaile.com custom engines study](https://rudyfaile.com/2020/04/22/custom-game-engines-a-small-study/) [search summary; weak secondary]
- **Insomniac Engine:** proprietary, used for Ratchet & Clank and Marvel's Spider-Man. — [raysan5/custom_game_engines list](https://github.com/raysan5/custom_game_engines) [search summary; list-level only]

### Inferences
- **Render graphs** (Frostbite FrameGraph) and **fiber job systems** (Naughty Dog) are the two most-copied architectural ideas from these talks. Both have open-source re-implementations, and both answer the problem of keeping a large, multi-feature engine efficient without hand-tuning every pass or thread.
- Several engines invest in **domain-specific authoring layers** rather than raw C++:
  - Naughty Dog: Scheme DC and state scripts.
  - Snowdrop: node graphs everywhere.
  - Guerrilla: placement-rule graphs.
  - id: its own shader language.
  For a C# engine, the C# itself may serve as the scripting layer, but the lesson is that designers get a purpose-built layer.
- id's "few shaders, one lighting path" philosophy and Nintendo's "rule-based state calculator" are both about **small systems with many combinations**, which keeps the code small.

### Gaps
- I did not open the Naughty Dog fiber slides, the FrameGraph deck or Guerrilla's placement PDF. The figures above come from search summaries of them.
- Nothing retrieved on Decima's world **streaming** architecture, or on RAGE's streaming and RPF packaging.
- No primary id statement on MegaTexture's original design (id Tech 5 / Rage 2011) or why it was abandoned. A snippet linked MegaTexture to id Tech 4, which I could not verify; don't rely on it.
- **Square Enix Luminous Engine:** nothing found this session. **Fox Engine and Insomniac** are thin, list-level sources only. Fox Engine architecture, Insomniac's tools and Luminous's fate are all unverified.
- The BotW "five elements" list (fire, water, ice, wind, electricity) appeared only in a low-quality summary. Unconfirmed.

---

## 3. How long have these engines evolved, how are they shared across teams, and what lessons have studios shared publicly?

### Takeaway
These engines are long-lived:
- RAGE: GTA IV (2008) through RDR2 (2018) and beyond.
- Frostbite: since 2008.
- Decima: first release 2013, still used by Kojima Productions about ten years later.
- Bungie: "ten years" on the Halo engine before Tiger.

Sharing one engine across teams is where public lessons pile up. Frostbite is the cautionary case. A shooter engine pushed (later "offered") to RPG and sports teams brought widely reported tool and support friction, and in December 2023 EA said its teams are "free to develop on any engine they choose". Decima is the positive case: a two-studio partnership where Kojima Productions' changes flow back to Guerrilla.

### Cited Findings

**Frostbite and shared-engine lessons**
- **History.** Around Battlefield 3, EA's franchises were on separate engines. After Battlefield 4, EA announced a move away from that "fragmented development system". Patrick Söderlund chose not to force adoption by company-wide mandate; studios chose. — [Engadget, 2013](https://www.engadget.com/2013-11-19-electronic-arts-frostbite-battlefield-mass-effect.html) [search summary]; [Game Informer, Söderlund 2015](https://www.gameinformer.com/b/news/archive/2015/06/16/patrick-soderlund-explains-how-frostbite-has-changed-ea-for-the-better.aspx) [search summary]
- **Spread.** FIFA moved to Frostbite, then Madden NFL 18 (2017), NHL 22 (2021), EA Sports UFC 5 and College Football 25. EA titles that did not move include EA Sports WRC (UE4) and Respawn's games (UE5 for Jedi: Survivor, modified Source for Apex). — [Wikipedia: Frostbite](https://www.Wikipedia.org/wiki/Frostbite_3) [search summary]
- **Policy change, Dec 2023, on-record.** EA said teams "are free to develop on any engine they choose", and that "It's up to us to make Frostbite the best choice for our games". — [PC Gamer](https://pcgamer.com/ea-rebrands-frostbite-with-a-cuddly-new-hand-as-it-says-its-studios-are-now-free-to-develop-on-any-engine-they-choose) [search summary]; [TechRadar](https://techradar.com/gaming/ea-changes-up-frostbites-logo-as-its-teams-are-now-free-to-develop-on-any-engine-they-choose) [search summary]
- **On-record, former BioWare GM Aaryn Flynn:** "It was getting harder and harder to make the content that people wanted." He said Frostbite was hard to manage. — [PC Gamer](https://pcgamer.com/the-frostbite-engine-was-too-hard-to-manage-according-to-former-bioware-gm) [search summary]
- **[anon-sourced, Kotaku via secondary coverage]** Frostbite was built for linear shooters. BioWare had to build RPG basics such as UI, camera and RPG systems from scratch (Andromeda). One ex-employee called it "like an in-house engine with all the problems that entails—it's poorly documented, hacked together". Reported for Anthem:
  - simple bug fixes could take up to a week;
  - each team "hacked together their own version" of Frostbite;
  - EA prioritised Frostbite support for its highest earners (FIFA, Madden), leaving BioWare largely to fend for itself;
  - the Kotaku Anthem report drew on 19 anonymous sources.
  — [TweakTown](https://www.tweaktown.com/news/57906/dices-frostbite-play-rpgs/index.html); [TechSpot](https://www.techspot.com/news/79501-anthem-development-plagued-with-mismanagement-frostbite-challenges-says-report.html); [Kotaku original](https://kotaku.com/how-biowares-anthem-went-wrong-1833731964) (not retrieved by me); [Escapist opinion](https://www.escapistmagazine.com/ea-crippled-bioware-with-frostbite/) [all search summaries]
- **Counterpoint:** TechRadar notes that Andromeda's and Anthem's problems went well beyond the engine choice, and Kotaku's reporting also cites leadership indecision. — [TechRadar](https://techradar.com/news/new-mass-effect-could-and-should-ditch-frostbite-for-a-better-engine) [search summary]; [GamesRadar](https://gamesradar.com/anthem-reportedly-came-together-in-just-16-months-after-years-in-development-hell) [search summary]
- **Positive framing from Frostbite itself.** FrameGraph was motivated by having to serve games "from Plants vs Zombies 2 to Battlefield 1" on one engine. — [FrameGraph deck](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite) [search summary]

**Decima: sharing between two studios**
- Decima is Guerrilla's proprietary engine, first released in November 2013 (Killzone Shadow Fall). Kojima announced the partnership at PlayStation Experience 2016. Kojima Productions improved the codebase for Death Stranding's world and sent the changes back to Guerrilla, and KP shares its engine changes with the Horizon developers. Death Stranding 2 uses an improved Decima. — [Wikipedia: Decima](https://en.wikipedia.org/wiki/Decima_(game_engine)) [search summary]
- **Conflicting accounts of the name.** One source says the engine was named for marketing once Kojima chose it. Another says the name honours the Guerrilla–Kojima partnership; the commonly cited link is Dejima, the Dutch trading post in Japan. — [GamingBolt](https://gamingbolt.com/decima-engine-was-named-in-honor-of-hideo-kojima-guerrilla-games-reveals) [search summary]; [Wikipedia](https://en.wikipedia.org/wiki/Decima_(game_engine)) [search summary]
- Kojima Productions' CTO, interviewed by Automaton, explains why the studio has stayed on Decima "for nearly ten years" and calls it "irreplaceable". — [Automaton West](https://automaton-media.com/en/interviews/we-ask-kojima-productions-why-theyve-stuck-to-decima-for-nearly-ten-years-chief-technology-officer-on-what-makes-death-stranding/) [fetched, but only the headline came through]. PC Gamer's headline: the "13 year old Decima engine allows Death Stranding team to accomplish many things that would be difficult to achieve elsewhere". — [PC Gamer](https://www.pcgamer.com/games/action/13-year-old-decima-engine-allows-death-stranding-team-to-accomplish-many-things-that-would-be-difficult-to-achieve-elsewhere) [search summary]
- Jorrit Rouwe, author of Jolt, has been at Guerrilla since 2000 (Killzone series, both Horizons), which shows the continuity of the engine team. — [Guerrilla Jolt page](https://guerrilla-games.com/read/architecting-jolt-physics-for-horizon-forbidden-west) [fetched]

**Naughty Dog: continuity and rewrites**
- Naughty Dog's lineage runs from Lisp-family languages (GOOL/GOAL on Crash and Jak) to C++ with Scheme-based DC and state scripts (Uncharted), then to the fiber rewrite for PS4. — [Gregory GDC 2009](https://www.gameenginebook.com/resources/gdc09-statescripting-uncharted2.pdf) [search summary]; [Gyrling GDC 2015](https://gdcvault.com/play/1022187/Parallelizing-the-Naughty-Dog-Engin) [search summary]

**RAGE: origin and longevity** [fetched: Wikipedia, which cites Público, SD Business Journal, Polygon 2020, GameStar, 1UP, Kotaku 2016, Eurogamer]
- **Lineage:** Angel Studios' ARTS engine (MLB featuring Ken Griffey Jr. 1998, Midtown Madness 1999) led to the Angel Game Engine (AGE), first used in Midtown Madness 2 (2000). Take-Two bought Angel Studios in 2002 and renamed it Rockstar San Diego, and AGE became RAGE.
- **Why RAGE was built up:** Rockstar had mainly used Criterion's **RenderWare**. After EA acquired Criterion in 2004, Rockstar formed the **RAGE Technology Group** inside Rockstar San Diego.
- **First RAGE game:** Rockstar Games Presents Table Tennis (Xbox 360, May 2006).
- **Middleware listed:** Euphoria (animation), Bullet (physics) and Bink Video in the infobox.
- **Milestones:**
  - Max Payne 3 (2012) was the first RAGE game at 720p on both PS3 and 360, and added DX11 on PC.
  - RDR2 (2018) added PBR, volumetric clouds and fog, precomputed GI, Vulkan and DX12, and an overhauled Euphoria.
  - GTA V Enhanced (2025, PC) added ray-traced GI and AO.
  - The article says GTA VI (2026) brought engine upgrades meant as a foundation for future games and shorter development cycles; Wikipedia cites Bloomberg, Polygon and GamesIndustry.biz.
  — [Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine)
- **Streaming:** Wikipedia only cites IGN (2009) praising RAGE's "ability to handle large streaming worlds". There is no technical description. — [Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine) [fetched]
- Used from GTA IV onward across Rockstar titles, with RDR built by the RAGE team at Rockstar San Diego. — [Game*Spark (Japanese) GDC 2014 report](https://www.gamespark.jp/article/2014/04/08/47678.html) [search summary]; [TechRadar](https://techradar.com/news/gaming/rockstar-pushes-in-game-physics-envelope-597497) [search summary]

**Nintendo**
- In the BotW prototype phase, assets from earlier games (villages, NPCs, enemies, bosses) were reused. The CEDEC talks do not say whether the engine was new or shared. — [Walker translation gist](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399) [fetched; second-hand]
- For Tears of the Kingdom, Nintendo is reported to have looked at automating development processes "without losing something valuable". Details were not retrievable. — [Automaton](https://automaton-media.com/en/news/nintendo-looked-for-ways-to-automate-game-development-processes-without-losing-something-valuable-in-tears-of-the-kingdom/) [fetched, headline only]

**Remedy, Bungie, Ubisoft**
- **Remedy** moved from making one game at a time to several at once. Northlight's tech and teams are being reorganised for this, external partners contribute, and Remedy decided in 2022 to be more open about its tech internally and externally. Staff call owning the tech "highly motivating" because they decide what to focus on. — [Remedy, "Northlight in 2023"](https://www.remedygames.com/article/northlight-in-2023) [fetched]
- **Bungie** has job listings for Tools Engineers on "Tiger Engine Sharing". Reports conflict on which future Bungie projects use Tiger; one outlet says a new project may use UE5. — [Hitmarker](https://hitmarker.net/news/unannounced-bungie-game-potentially-running-on-destinys-engine-525685) [search summary]; [The Game Post](https://thegamepost.com/bungie-tiger-engine-major-upgrades-destiny-marathon-future-games/) [search summary]
- **Snowdrop**'s start date conflicts between sources: 2008, when Ubisoft acquired Massive, or 2009. Ubisoft says the node-graph design makes it easy to adapt to new ideas, and it has spread beyond Massive (for example Ubisoft's Division 2 article). — [Wikipedia: Snowdrop](https://en.wikipedia.org/wiki/Snowdrop_(game_engine)) [search summary]; [Videogamer: "in development for 5 years" (2014)](https://www.videogamer.com/?p=104326) [search summary]

### Inferences
- **An engine shared across genres needs a support model, not just code.** The on-record and anonymous Frostbite accounts agree: the problems come from mismatched genre assumptions (shooter-first features, missing RPG systems) combined with central support that is prioritised by revenue. EA's 2023 move to "choose any engine" is the company admitting a mandate-like culture was not working, even though Söderlund said in 2013 that it was not a mandate.
- **Decima's two-way model** (the partner studio pushes changes upstream) is the counterexample: two studios with an explicit partnership, rather than dozens of studios on a central team's queue.
- **Engines last 10 to 15 years** and get rewritten in place: Naughty Dog for PS4 fibers, id dropping MegaTexture and OpenGL, Bungie evolving Blam into Tiger. Plan for rewriting subsystems, not one final design.
- For a single-team story game in a custom C# engine, the relevant lessons are:
  - build tooling that ties bugs and tasks to world data (Nintendo);
  - keep the shader and lighting paths small (id);
  - adopt outside physics rather than writing it, unless it fights your threading or streaming (Guerrilla).
  The Frostbite multi-studio problems mostly do not apply at this scale.

### Gaps
- **Team sizes:** I found no primary numbers for any engine team (Frostbite central team, RAGE Technology Group, Guerrilla tech team, Nintendo EPD tech). One list gives Insomniac about 180 staff (whole studio, not engine), from a weak secondary source.
- **RAGE:** its origin and the RAGE Technology Group are covered via Wikipedia, but how the engine is shared and supported across Rockstar's many studios (North, San Diego, etc.) has no primary source.
- **Nintendo engine sharing across EPD:** no public statement found.
- **Square Enix Luminous** (FFXV; reported to have been wound down in favour of other engines): nothing retrieved. Leave it out or verify separately.
- I never retrieved the Kotaku articles themselves. All BioWare/Frostbite specifics are second-hand summaries of anonymous-source reporting.
