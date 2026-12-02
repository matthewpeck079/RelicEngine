# First-party engines buy generic parts, build their tools

A first-party engine is about fifteen runtime layers on a platform wrapper. Jason Gregory's reference stack runs from hardware and third-party SDKs, through a platform-independence layer, core systems and resource management, to a set of feature subsystems: renderer, culling, VFX, front end, profiling and debugging, collision and physics, skeletal animation, input devices, audio and online. Above those sit the gameplay foundations of object model, scripting and messaging, with a world editor beside the whole stack ([Ullmann et al.](https://arxiv.org/html/2303.02429v1)). The list of boxes is not what separates RAGE, Decima, id Tech, Frostbite, Naughty Dog's engine and Nintendo's Zelda technology from a hobby engine. The difference is three things around them. First, a job system that spreads the work across every CPU core. Second, a cook-and-package pipeline between source assets and runtime data. Third, a large body of tools and production infrastructure: editors, hot reload, build farms, crash aggregation and certification handling. The studios also do not write everything themselves. They regularly license middleware, such as Havok and Bullet for physics, Euphoria for physics-driven animation and Umbra for culling. Their own effort goes into the renderer, scripting and data languages, audio and tools. Relic Engine already matches published studio practice on determinism and automated bot testing. Its self-checking replays go further than anything the sources read here describe. Two missing pieces would hurt even a PC-only release: a versioned save system and a crash report with symbols. A few more are things players or platforms expect: gamepad support, positional audio with buses, a runtime string table, and cooked, packed assets. Most of the rest of what first-party engines have exists to serve open-world scale, multi-core consoles or many-studio teams, and Relic does not need it.

## Fifteen layers, and studios routinely license the generic ones

Gregory's diagram is best read as a dependency order, not a strict stack. Studies that measure real engines find the layers bleed into each other. Core, the low-level renderer and the resource manager are the most coupled hubs ([ICEC 2023 coupling study](https://assets.ptidej.net/Publications/Documents/ICEC23.doc.pdf); [Ullmann et al.](https://arxiv.org/html/2303.02429v1)). The paper paraphrases the boxes this way:

- The platform layer "manages platform detection, graphics wrappers, file systems, and threading".
- Core systems handle "start-up and shut-down" plus math and memory allocation.
- Gameplay foundations are "the game object model, scripting system and event/messaging system".
- A world editor is added as a sixteenth box, because "all commercial game engines have some kind of world editor tool" ([arXiv 2303.02429](https://arxiv.org/html/2303.02429v1)).

The "in-house" label hides a lot of licensing. Per Wikipedia and press coverage, **RAGE builds in NaturalMotion's Euphoria for physics-driven character animation and Bullet for physics**. RAGE grew from Angel Studios' engine. Rockstar formed the RAGE Technology Group after EA bought Criterion, the maker of RenderWare, in 2004 ([Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine); [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software))). Per GDC 2017 press coverage, **Breath of the Wild licensed Havok after Nintendo's in-house physics hit its limits**. The game's defining "chemistry engine" was Nintendo's own, sitting beside Havok. It is a "rule-based state calculator" for how fire, ice and wind change things ([GamesBeat](https://gamesbeat.com/the-legend-of-zelda-breath-of-the-wild-makes-chemistry-just-as-important-as-physics/); [Tom's Guide](https://www.tomsguide.com/us/zelda-breath-wild-design,news-24586.html)). Frame captures show id Tech 6 using Umbra middleware for most of its visibility culling ([Courrèges, DOOM 2016 study](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)).

Guerrilla shows why a studio might take a licensed part back in-house. **It replaced "a commercial physics engine" with its own Jolt for Horizon Forbidden West.** The problem was fit, not difficulty: the licensed engine bottlenecked on streaming and on the multithreaded game-object update. Jolt's lock-free broadphase and island builder **doubled the simulation frequency** and cut CPU time, memory and executable size ([Guerrilla](https://guerrilla-games.com/read/architecting-jolt-physics-for-horizon-forbidden-west)). Across these engines the pattern is the same. Studios license what is generic and keep in-house what shapes the game's feel and the team's daily loop: the renderer, the scripting and data languages, audio mixing, gameplay rule systems and, above all, the editors.

These engines also live a long time and get rewritten in place:

- **RAGE** has run from Table Tennis (2006) to GTA VI ([Wikipedia: RAGE](https://en.wikipedia.org/wiki/Rockstar_Advanced_Game_Engine)).
- **Decima** has run from Killzone Shadow Fall (2013) to Death Stranding 2, and per Wikipedia, Kojima Productions sends its changes back to Guerrilla ([Wikipedia: Decima](https://en.wikipedia.org/wiki/Decima_(game_engine))).
- **Naughty Dog's engine** was rebuilt around fibers for PS4.
- **id Tech 7** dropped OpenGL, per id's lead engine programmer ([PCGH interview with Billy Khan](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/)). Per Wikipedia and community analysis, it also dropped MegaTexture ([Wikipedia: id Tech 7](https://Www.wikipedia.org/wiki/Id_Tech_7)).

Frostbite is the cautionary case. A shooter engine spread across RPG and sports teams brought widely reported friction over tools. Former BioWare GM Aaryn Flynn said on record that "it was getting harder and harder to make the content that people wanted" ([PC Gamer](https://pcgamer.com/the-frostbite-engine-was-too-hard-to-manage-according-to-former-bioware-gm)). In December 2023 EA said its teams "are free to develop on any engine they choose" ([PC Gamer](https://pcgamer.com/ea-rebrands-frostbite-with-a-cuddly-new-hand-as-it-says-its-studios-are-now-free-to-develop-on-any-engine-they-choose)). Those multi-studio problems do not apply to a one-team engine. The lesson about rewriting subsystems in place does.

## The runtime, layer by layer

### Platform, core and concurrency: everything becomes a job

The platform layer exists because each console has its own thread, fiber, memory and GPU primitives. Naughty Dog's slides name them directly ([Gyrling, GDC 2015](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)):

- Fibers switch with `sceFiberSwitch` on PS4.
- The tagged heap uses **2 MiB blocks, because that is one large page and one TLB entry**.
- Memory lifetimes are tracked separately for PS4's two memory buses, "Onion" (CPU) and "Garlic" (GPU).

Core memory goes through explicit allocators rather than the global heap. Bitsquid asserts on any `malloc` or `new`. It wraps each subsystem in a tracking proxy allocator, so every system has a budget and leaks are caught at shutdown ([Bitsquid](http://bitsquid.blogspot.com/2010/09/custom-memory-allocation-in-c.html)). Naughty Dog first used per-frame linear allocators, which wasted **100–200 MiB** once frames overlapped. It replaced them with the tagged heap, where 99.9% of allocations need no lock ([Gyrling](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)).

Concurrency changed most between console generations. The PS3 Naughty Dog engine was a "single threaded engine (30Hz)". In The Last of Us Remastered on PS4, the engine runs **6 worker threads locked to cores, 160 fibers, and roughly 800–1,000 jobs per frame**. "Everything is a job", including object updates, animation blending, ray casts and command-buffer generation. The decisive change was frame pipelining:

- Game logic, render logic and GPU execution each work on a different frame.
- Each frame's data travels in its own FrameParams packet, so the stages share no mutable state.
- The result cut the CPU frame from 25 ms to **15.5 ms** ([Gyrling](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)).

Other studios made the same move:

- **Guerrilla:** its own article says Killzone on PS3 ran all entity logic on one thread. On PS4 it switched to "entity as a job", with rules checked at runtime ([Guerrilla](https://www.guerrilla-games.com/read/killzone-shadow-fall-threading-the-entityupdate-on-ps4)).
- **Bungie:** per a secondary summary of its GDC 2015 talk, it turned almost all of Destiny's engine into a job graph ([GDC Vault](https://gdcvault.com/play/1022164/Multithreading)).

The time model under all of this is Fiedler's fixed-step accumulator with interpolated rendering ([Gaffer On Games](https://gafferongames.com/post/fix_your_timestep/)).

### Resources and streaming: cook, package, load in the background

None of the engines studied ships source files. Bitsquid describes the standard model ([Frykholm](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)):

- A resource is data "identified by its name and type".
- A data compiler turns human-readable sources into a "platform specific optimized binary blob".
- Blobs are grouped into packages, which ship as single compressed bundles. Packages are "always loaded in the background", and gameplay code checks each frame whether loading has finished.
- Each streaming system (texture, sound, video) owns its own cache policy.

At AAA scale the same separation grows much larger. At Ubisoft it is a distributed, cached, just-in-time build of "millions (yes, millions) of assets" ([Game Developer](https://www.gamedeveloper.com/production/gdc-speaker-q-a-building-the-data-pipeline-for-ubisoft-s-i-far-cry-5-i-)). At Guerrilla it is a single content server that keeps all asset metadata in memory ([Guerrilla](https://www.guerrilla-games.com/read/scaling-tools-for-millions-of-assets-for-horizon-forbidden-west)). Per a search summary of the slides, Naughty Dog's DC compiler generates both binary data and a matching C++ header from one Scheme definition ([Liebgold](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182)). Bitsquid refers to resources by hashed project-relative paths, and a dependency checker patches references when a file is renamed ([Bitsquid](https://bitsquid.blogspot.com/2014/06/what-is-in-name.html)).

Open-world streaming splits the world into spatial sections. The most data-efficient engines avoid streaming placed props at all. Horizon Zero Dawn streams 2D "WorldData" maps at about **4 MB per km²**. From those maps it places **100,000+ objects of 500+ types on the GPU, at about 250 µs of average GPU load per frame**. The placement is deterministic, so a terrain edit does not rearrange objects across the whole world ([van Muijden, GDC 2017](https://www.slideshare.net/guerrillagames/gpubased-procedural-placement-in-horizon-zero-dawn)). Memory budgets also shape design. Insomniac hid the swap into Spider-Man's Fisk Tower interior with "careful camerawork", because the interior could not share memory with Manhattan ([Kotaku](https://kotaku.com/insomniac-reveals-one-of-the-camera-tricks-that-makes-s-1834246823)).

### Rendering: layered APIs, graphs, and no single answer on lighting

Frostbite's own slides show the standard renderer layering ([O'Donnell, GDC 2017](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)):

- At the bottom, the platform graphics APIs sit behind a RenderContext.
- Above them are feature modules (meshes, terrain, sky, shadows, GI, post), coordinated by a WorldRenderer.
- Between the WorldRenderer and the modules sits the **FrameGraph**, a per-frame graph of passes and resources. It is set up, then compiled (unused work culled, lifetimes computed, memory aliased), then executed.

Memory aliasing cut a 720p frame's transient memory from **147 MB to 80 MB** on DX12, and saved **570 MB at 4K**. Moving to graph-based modules also shrank the WorldRenderer from **15K to 5K lines**.

Visibility has moved from the CPU to the GPU in steps:

- **CPU per-object draws** were the starting point.
- **GPU-culled clusters drawn indirectly** came next ([SIGGRAPH 2015](https://advances.realtimerendering.com/s2015/index.html)).
- **Meshlets in mesh shaders** are the latest step. Alan Wake 2 culls to single-pixel precision, with every object acting as an occluder ([Remedy](https://remedygames.com/article/how-northlight-makes-alan-wake-2-shine)).

The industry has not settled forward versus deferred lighting. GTA V is classic deferred, with a five-target G-buffer and **four sun shadow cascades in one 1024×4096 texture**, per frame captures ([Courrèges, GTA V](https://www.adriancourreges.com/blog/2015/11/02/gta-v-graphics-study/)). DOOM 2016 is clustered forward, with **3,072 clusters** and a cached 8k shadow atlas ([Courrèges, DOOM](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)). Id's lead engine programmer says (in translation) that Doom Eternal has "maybe 500 pipelines", and that **about five shaders draw 97% of the screen** ([PCGH](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/)).

Both captured games run nearly the same post-processing chain:

1. Velocity.
2. TAA or FXAA.
3. Luminance reduction for auto-exposure.
4. A bloom pyramid.
5. One combined pass with the Hable filmic tonemap and a colour-grading lookup table (LUT).

On weak hardware, Nintendo's documented approach leans on tools and art direction rather than renderer features. BotW holds 30 fps with dynamic resolution ([Nintendo Life](https://www.nintendolife.com/news/2017/03/zelda_breath_of_the_wild_uses_dynamic_resolution_scaling_to_maintain_performance)). Per a fan translation of its CEDEC 2017 talks, it also automated LOD generation and checked asset sizes automatically ([CEDEC translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)).

### Animation, physics, AI, audio, networking

**Animation.** Studios usually build the animation runtime in-house: clip playback, blending, state machines and, more recently, **motion matching**. Simon Clavet presented motion matching for For Honor at GDC 2016 ([GDC Vault](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)). Naughty Dog later shipped it in The Last of Us Part II, calling it "a pretty experimental animation system" when they adopted it ([Naughty Dog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021)). Motion matching depends on a large motion-capture library.

**Physics.** Middleware sets the feature bar. Jolt offers ([Jolt](https://github.com/jrouwe/JoltPhysics)):

- eleven shape types;
- ray and shape casts;
- two character-controller models: a simulated rigid body, or a "virtual" character driven by collision queries;
- vehicles and soft bodies;
- ragdolls that can be driven toward animated poses;
- deterministic simulation.

Tears of the Kingdom went further and made every object simulated. The team dropped kinematic, hand-animated objects because their effectively infinite mass "broke" physics ([Game Developer](https://gamedeveloper.com/programming/how-nintendo-did-the-impossible-with-tears-of-the-kingdom-s-physics-system)).

**AI and navigation.** Navigation is commonly built on, or modelled after, Recast's navmesh pipeline, which turns geometry into voxels and then into polygons. Detour handles path queries and crowds ([Recast](https://github.com/recastnavigation/recastnavigation)). Decision-making varies by studio:

- **Halo 2:** a prioritised behaviour DAG with binary relevancy tests, impulses and short-lived stimulus behaviours ([Isla, GDC 2005](https://www.gamedeveloper.com/programming/gdc-2005-proceeding-handling-complexity-in-the-i-halo-2-i-ai)).
- **F.E.A.R.:** three states and an A* action planner ([GDC Vault](https://gdcvault.com/play/1013394/Three-States-and-a-Plan)).
- **Decima:** an HTN planner with Prolog-like backtracking, compiled to generated C++ ([Guerrilla](https://guerrilla-games.com/read/htn-planning-in-decima)).

**Audio.** Per a search summary of the GDC 2014 slides, Rockstar's in-house **RAGE Audio** lists voice virtualisation, flexible routing and "predictable streaming" among its core features ([MacGregor slides](https://gta.com.ua/img/news/sound-of-gta5-gdc2014.pdf)). Audiokinetic says its main competition is in-house audio engines, not other vendors ([GamingBolt](https://gamingbolt.com/?p=220057)).

**Networking.** There are three classic models: lockstep, an authoritative server, and client prediction with rewind-and-replay ([Gaffer On Games](https://gafferongames.com/post/what_every_programmer_needs_to_know_about_game_networking/)). A single-player game needs none of them.

## Tools and production infrastructure: the work studios present most

Nintendo's CEDEC 2017 talks give the clearest picture of a first-party tools culture. They are known in English mainly through a fan translation ([CEDEC translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)). The tools included:

- **The "Zelda Editor"**, the "kernel of project operations". Tasks and bugs were tied to world data, and in-game bug reports logged coordinates, scene and dungeon state automatically.
- **Frequent builds:** main ROMs built about every five minutes, with smoke tests on real hardware.
- **Error reporting and hot reload:** a `ZELDA_ERROR` mechanism surfaced data problems (the translation gives a figure of about 6,000), and hot reload let the team fix data on the fly.
- **LayoutEditor**, which previewed UI over the running game.
- **SLink**, which opened an actor's sound table with one click.
- **An artist launcher** that synced every artist's Maya setup and ran tool tests.

Other studios built toward the same short edit-to-see loop:

- **Insomniac** ran its editors in a browser, against a local HTTP tools server with "peek/poke" access to game memory ([Acton, 2012](https://www.slideshare.net/slideshow/rebooting-the-insomniac-tools-pax-dev12/14254544)). Mid-production on Spider-Man, it rewrote that stack in C++ around immutable data, which gave it undo and Perforce handling ([GDC Vault](https://gdcvault.com/play/1026080/Tools-for-Marvel-s-Spider)).
- **id's** tools run alongside the game, so artists can edit materials while the world renders ([PCGH](https://www.pcgameshardware.de/Doom-Eternal-Spiel-72610/Specials/Interview-mit-Lead-Engine-Programmer-Billy-Khan-1360708/)).

Production infrastructure adds process more than new kinds of test:

- **Rare:** a test failure **turns the studio's status screens red and blocks commits until the change is rolled back**. Small suites run about every twenty minutes, and multiplayer and performance suites run overnight ([Game Developer](https://gamedeveloper.com/design/how-rare-automates-testing-for-ai-and-more-in-sea-of-thieves-part-4-of-4-)).
- **Embark:** checks that run before each commit include "thousands of tests and asset validators" and cook the game in about 15–20 minutes ([Embark](https://www.embark-studios.com/blog/game-development-at-embark-part6)).
- **Ubisoft:** client bots played The Division's missions and gathered performance data ([80.lv](https://80.lv/articles/gdc-using-ai-controlled-players-to-test-the-division/)).

Profiling comes in layers: an instrumented frame profiler such as Tracy, a sampling profiler such as Superluminal ([Superluminal](https://superluminal.eu/docs/documentation.html)), and memory tags. Unreal's memory tracker, for example, makes sure every allocation is "tracked once and only once" under a category ([Unreal LLM](https://dev.epicgames.com/documentation/en-us/unreal-engine/using-the-low-level-memory-tracker-in-unreal-engine)). For crashes, Microsoft's guidance is to ([Microsoft](https://developer.microsoft.com/en-us/games/articles/2025/11/from-crash-to-resolution-practical-guide-for-xbox-windows-developers/)):

- upload symbols for every build;
- group crashes into buckets by call-stack signature;
- give each bucket an owner;
- track crashes per monthly active user.

Naughty Dog adds scriptable analysis of crash dumps ([Naughty Dog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021)).

Shipping adds its own layer. Xbox certification requires a game to:

- survive suspend/resume and Quick Resume in every state ([XR-001](https://devdocs.xbox.com/publishing/certification/xr/xr-001));
- keep saves through user sign-in changes ([XR-052](https://devdocs.xbox.com/publishing/certification/xr/xr-052));
- keep saves working after updates ([XR-003](https://devdocs.xbox.com/publishing/certification/xr/xr-003)).

Consoles forbid JIT compilation. For custom C# engines the proven route is **.NET NativeAOT**. FNA ships its Xbox and Switch builds this way from its public master branch, lists PlayStation as in progress, and warns "Don't underestimate this step" for code that relies heavily on reflection ([FNA Appendix B](https://fna-xna.github.io/docs/appendix/Appendix-B:-FNA-on-Consoles)). Steam diffs updates in chunks of about 1 MB. Valve therefore advises packing by level or feature, keeping asset order stable, and leaving filenames and timestamps out of the data ([Steamworks](https://partner.steamgames.com/doc/sdk/uploading)).

## What Relic Engine has, and what it lacks

The table compares Relic, as found in its README, its code and the task brief, against the layers above. The last column states what is missing in practical terms.

| Layer | First-party practice | Relic Engine today | Missing |
|---|---|---|---|
| Platform | Per-console wrappers for files, threads, memory, GPU | raylib plus the `Input`/`Clock` discipline; keyboard and mouse actions in one rebindable table (`GameActions.cs`); PC only | Gamepad support, rebinding in the menus, a file/storage wrapper, suspend/resume handling, any console path |
| Core | Tracked allocators, budgets, hashed IDs, reflection | .NET GC, with GC cost per frame tracked by the profiler | Per-system memory tags (GPU textures and meshes plus the GC heap) that add up to the process total |
| Concurrency | Job system or fibers; game, render and GPU work pipelined across frames | Single-threaded simulation and render; textures decoded on worker threads (`Parallel.For`) | Not needed now. The cheap step is having the simulation output a fixed, read-only render list |
| Game loop | Fixed step, accumulator, interpolation | Fixed 1/120 s physics steps, 1/60 s replay frames, interpolated `Draw(alpha)`, seeded randomness | Nothing material |
| Resources | Cooked platform blobs, packages, background loading, stable IDs | Raw .glb, .jpg and JSON, loaded a whole level at a time in a preload phase | A cook step (compressed textures with mipmaps, pre-indexed meshes) cached by content hash; packs per chapter; a format version on level files (none found in `Content/Levels`) |
| Streaming | Spatial tiles, a streamer per system, procedural placement | Whole level loaded at once | Only background loading of the next section, if transitions must avoid loading screens |
| Rendering | Render graph, GPU culling, cascaded shadows, probes/GI, TAA, auto-exposure | Forward GL; one shadow map; view culling (`Culling.InView`); instanced foliage; post chain with bloom, sun shafts, AO and an ACES/AgX filmic tonemap at a fixed exposure per level | Sun shadow cascades, baked or probe ambient light, a named list of render passes, auto-exposure and a grading LUT if the PS1 look allows |
| Animation | Clips, blend trees, motion matching, IK, ragdoll/Euphoria | Procedural rig with two-bone IK for arms and legs; one skinned pose | Additive layers, a hit reaction like a powered ragdoll. Motion matching does not fit without motion capture |
| Physics | Licensed or adopted solver, many shapes, character controllers | Axis-aligned boxes, simple rigid bodies | Already Jolt's "virtual character" model. Rotated shapes, triangle-mesh colliders and joints would need a real solver |
| Audio | In-house engines or Wwise/FMOD: voices, buses, streaming, 3D | Code-generated SFX with file overrides and pitch variation; a streamed ambient bed; enemy shots quieter with distance | Panning or 3D position, separate buses for SFX, voice and music with ducking under dialogue, voice limiting, occlusion |
| Gameplay foundation | Object model, state scripts, event system, hot reload | Entities, player and AI state machines, an event log, JSON story data | Hot reload of level and story data into the running game (none is documented) |
| AI/navigation | Navmesh (Recast), behaviour trees, GOAP or HTN planners, perception | Enemy state machines that walk with ledge raycasts and fire with a windup; flow fields used by the bots | A navmesh or flow field for enemies only if they must route around a level; a Halo-2-style priority list with stimulus events if encounters grow |
| Networking | Lockstep, authoritative server, or rollback | None | Not needed |
| Tools/editor | World editor, live preview, asset database, specialised editors | Level editor with undo, autosave, crash recovery and a level check; the relic MCP | In-world bug notes tied to level data, an asset browser, a UI layout tool |
| Debug/profiling | Dev menus, debug draw, live connection, sampling profilers | F3 menu, debug draw, event log, teleports, frame step, `--set`; frame and GC profiler; live MCP play sessions | A sampling profiler, perf trends over time. Not checked: whether the dev menu is compiled out of shipping builds, and whether dev settings persist between runs |
| Testing | CI that blocks commits, integration maps, client bots, data validation | Scenarios with baselines; random, flow-field and learning bots; lints; coverage; self-checking replays | Commit gating, nightly long runs that watch memory, perf numbers stored per run |
| Build/ship | Cook farm, symbol upload, crash buckets, certification, AOT, localisation, patch-friendly packs | `check.ps1` tiers, release exes, a replay saved on crash, stable line IDs via `lines_export` | Versioned saves with migration, minidumps with a build ID and kept PDBs, a runtime string table and pseudo-localisation, a NativeAOT build, store upload |

The missing items fall into three groups.

**Two gaps hurt any release, even PC-only:**

- **Saves.** Relic has no persistent save system, and certification-style save compatibility needs a format version and migration from the start.
- **Crash reports.** A crash should produce a report that pairs the replay Relic already saves with a minidump, a build ID and kept symbols.

**Several gaps are player or platform expectations rather than blockers:** gamepad support, positional audio with buses and ducking, a runtime string table built on the existing line IDs, and cooked content packed for small Steam patches.

**Several gaps only matter at a scale Relic is not at:** job systems and pipelined frames, tile streaming, render graphs and GPU-driven culling, motion matching, planners and navmeshes, shader farms and distributed builds. Two examples show why:

- Naughty Dog needed fibers because it had about 100 ms of work per frame to spread over six cores ([Gyrling](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)).
- Frostbite needed a frame graph because its WorldRenderer had grown to 15K lines ([O'Donnell](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)).

Neither problem exists in Relic.

On testing, Relic is on par with published studio practice. Its random, flow-field and curiosity-driven bots match the kinds of agents Ubisoft describes ([80.lv](https://80.lv/articles/gdc-using-ai-controlled-players-to-test-the-division/)). Its replays go further than any source read here. They check a state hash every frame and name the first frame where a run diverged. Studio crash tools work from dumps and breadcrumbs ([Sentry](https://sentry.io/about/press-releases/sentry-announces-error-monitoring-for-gaming-consoles)), while Relic's input log can reproduce a crash exactly. The industry's own caution still applies: Riot's QA found that gameplay which depends on feel largely resists automation ([Riot](https://technology.riotgames.com/node/94)). The bots catch regressions, but they do not judge pacing.

Several facts about the named engines are not public, and this report does not fill them in:

- how RAGE streams its worlds (details of its RPF archives come only from modders);
- how Decima schedules streaming (Guerrilla's 2023 streaming slides could not be read);
- Nintendo's BotW/TotK renderer, and whether that engine is shared across Nintendo's EPD teams;
- Naughty Dog's world editor;
- the headcount of any engine team;
- whether Tears of the Kingdom still uses Havok. The one TotK physics source read describes the system as built in-house and does not mention Havok.

## Conclusion

The famous first-party systems answer scale problems. Fibers, frame graphs, GPU vegetation placement and HTN planners all exist because of six console cores, 15K-line renderers, open worlds measured in square kilometres and NPCs that improvise tactics. What a small team cannot skip is less glamorous: the layer between the game and the player's hardware, platform and storefront. Relic's deterministic core helps there too. Requirements such as surviving suspend/resume, loading saves from an older version and handling a controller disconnect can be written as replayable scenarios rather than tested by hand.

The licensing record points the same way. The studios that own the most technology still licensed the generic hard parts. They spent their own effort on tools and on the rules that make their game distinct, and Nintendo's chemistry engine on top of Havok is the clearest case. If Relic outgrows its box physics, adopting an existing solver follows that precedent; writing one would not. Until then, the effort that matches where first-party studios put their in-house work is the edit-to-game loop: hot reload, in-world notes tied to level data, and asset checks in the editor.
