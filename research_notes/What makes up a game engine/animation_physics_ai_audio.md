# Simulation subsystems of in-house game engines: animation, physics/collision, AI/navigation, audio, networking

How these notes mark evidence:
- **[read]** means the page itself was fetched and read.
- **[snippet]** means the claim comes only from a search-result summary or secondary coverage. Treat it as second-hand.
- Several primary PDFs could not be parsed in this environment: GDC 2014 GTA V audio slides, Game AI Pro 2 ch. 34 on TLOU's human AI, and Orkin's F.E.A.R. slides. What those PDFs contain is listed under Gaps, not filled in from memory.

The reader's engine: custom C#/raylib, procedural animation, an AABB physics world with simple rigid bodies, stationary enemy AI, code-generated SFX, single-player story game.

---

## Animation: what a real engine's animation system consists of, what is in-house vs licensed, and named examples

### Takeaway
At the top end, studios still build the core animation runtime in-house. That runtime covers clip playback, blending, state machines and, more recently, motion matching. They license or adopt narrow pieces such as physics-driven behaviour (Euphoria in Rockstar's RAGE) and compression (ACL). Motion matching went from a Ubisoft GDC 2016 talk (For Honor) to a shipped Naughty Dog system in The Last of Us Part II (2020). Naughty Dog's own talk describes adopting it as a risky, at-the-time "experimental" bet.

### Cited Findings
- **Motion matching origin:** Simon Clavet (Ubisoft Montreal) presented "Motion Matching and The Road to Next-Gen Animation" at GDC 2016 (Programming track). [GDC Vault](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road) [snippet; the Vault page is login-gated]
- **How it works:** instead of hand-authored transitions between clips, the system searches the mocap database each frame and jumps to the best-matching frame. [Game Watch (JP) coverage](https://game.watch.impress.co.jp/docs/news/749136.html) [snippet]
- **Problem it solved (For Honor):** hand-built transitions can't cover every combination of walk, run, stop and turn. The older workaround of correcting clips in code caused foot sliding. [Game Watch](https://game.watch.impress.co.jp/docs/news/749136.html) [snippet]
- **Data and cost:**
  - The For Honor team filled gaps in the data with regular, reportedly about weekly, mocap sessions. [CGWorld (JP)](https://cgworld.jp/feature/1604-gdc2016-03-2.html) [snippet]
  - The method needs large datasets and substantial CPU for the search. [Game Watch](https://game.watch.impress.co.jp/docs/news/749136.html) [snippet]
- **Lineage:** motion matching was introduced by Büttner and Clavet in 2015 as a greedy approximation of Motion Fields (Lee et al. 2010), then advanced for For Honor. [arXiv 2510.22632](https://arxiv.org/pdf/2510.22632v1) [snippet]
- **Source conflict:** a forum post credits the GDC 2016 talk to Kristjan Zadziuk. [ResetEra](https://www.resetera.com/threads/motion-matching-the-cutting-edge-technique-powering-the-last-of-us-2.49388/) The GDC Vault listing names Clavet, so treat the forum post as unreliable.
- **Naughty Dog at GDC 2021:**
  - "Motion Matching in The Last of Us Part II" was given by Michal Mach (Lead Animator) and Maksym Zhuravlov (Principal Gameplay Animator). It describes adopting "a pretty experimental animation system" and a project arc from enthusiasm through frustration to fear, before shipping animation that was widely praised. [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021) [read]; [GDC Vault](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last)
  - A companion talk, "Bringing Allies to Life in The Last of Us Part II" (Mach and Bryan Collinsworth, game designer), covers "principles, systems, and technology" for responsive companion performance, behaviour and combat. Examples include the museum scene and exploration with Lev and Yara. [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021) [read]
  - This pairing is an example of animation and AI being designed together.
- **TLOU2 motion matching extended to animals:** co-director Anthony Newman called it an "incredible next-gen leap" and mentioned dogs and horses in mocap to gather the data. [GameSpot](https://www.gamespot.com/articles/the-last-of-us-2-has-a-cool-improvement-you-might-/1100-6470118/) [snippet]
- **Euphoria in RAGE (Rockstar):**
  - GTA IV was the first Rockstar game to use NaturalMotion's Euphoria. Red Dead Redemption was the second. [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software)) [snippet]
  - A Rockstar technology director said Euphoria is used mainly to enhance physics-based reactions of humans and animals, and that it was "really evolved" for RDR2. He also said Euphoria is only part of the system and that Rockstar "radically overhauled" its entire animation system outside it. [Wccftech](https://wccftech.com/rockstar-euphoria-evolved-rdr2/) [snippet; secondary report of an interview]
  - Euphoria is built on "Dynamic Motion Synthesis", meaning characters driven by simulation rather than canned clips. Max Payne 3 also used it with RAGE. [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software)) [snippet]
  - Licensing ended in 2017 when NaturalMotion moved to mobile. [Wikipedia: Euphoria](https://en.wikipedia.org/wiki/Euphoria_(software)) [snippet] So Euphoria is now effectively Rockstar-internal tech, not available middleware.
- **Animation compression as a distinct subsystem:**
  - The open-source Animation Compression Library (ACL, Nicholas Frechette) is a C++11 header-only library. Its README states that "Animation compression is a fundamental aspect of modern video game engines." [ACL GitHub](https://github.com/nfrechette/acl) [read]
  - Its stated priorities, in order, are: minimal artifacts, then fast decompression, then small memory.
  - It ships as a plugin with recent Unreal Engine 5 releases. The README's version string looked garbled, so no exact version is given here.
  - The README did not name its specific algorithms.
- **Physics-driven ragdolls blended with animation (middleware side):**
  - Jolt supports ragdolls with hard keying (kinematic bodies) and soft keying (velocities set on dynamic bodies).
  - Constraint motors can drive a ragdoll toward an animated pose.
  - A high-detail skeleton can be mapped to a low-detail one.
  - [Jolt GitHub](https://github.com/jrouwe/JoltPhysics) [read]

### Inferences
- **The full stack in a big engine.** Inferred from the sources above plus the general shape of the talks, not individually sourced:
  - skeletal clip playback and compression
  - a blend and state layer
  - a selection layer (state machines, or motion matching over a mocap database)
  - procedural and IK correction
  - physics-driven reaction (ragdoll, powered ragdoll, Euphoria-style)
  - separate facial and cinematic paths
- **Motion matching is data-bound.** It needs a large mocap library (weekly shoots at Ubisoft, dog and horse mocap at Naughty Dog) and CPU for search. It does not fit an engine whose animation is procedural and which has no mocap database. The relevant lessons for the reader are the goal (no hand-authored transitions, no foot sliding) and the "pick the pose that best matches the desired future trajectory" framing. A small procedural system can borrow both.
- **The Euphoria pattern maps onto the reader's setup.** In that pattern, animation drives a physics skeleton, and physics overrides it on impacts. A cheap version for an AABB world is a pose-driven spring toward the target pose plus impulse on hit. The reader's engine has no articulated bodies, so a true ragdoll would need new joint constraints.
- **Animation compression doesn't apply here.** It only matters with large sampled clip libraries. A procedural-animation engine can skip it entirely.

### Gaps
No primary source was fetched for these, so they are left unanswered rather than filled from memory:
- blend trees and state-machine design details in any named in-house engine
- additive and layered animation
- foot-placement and hand IK in a named game
- root motion vs capsule-driven movement trade-offs
- facial animation pipelines
- cinematics and sequencers
- The contents of Naughty Dog's motion matching talk itself (search parameters, trajectory features). Only the listing and press coverage were seen.
- Breath of the Wild's animation tech. Nothing found.

---

## Physics and collision: components, middleware landscape, determinism

### Takeaway
Physics is the subsystem first-party studios most often license or adopt rather than write. Nintendo used Havok for Breath of the Wild (secondary sources). Guerrilla replaced an unnamed commercial engine with Jolt for Horizon Forbidden West. Jolt began as a hobby project by Guerrilla's own Jorrit Rouwé and is open source under MIT. Studios then build game-specific layers on top, such as BotW's "chemistry engine" and TotK's fuse-built vehicles.

### Cited Findings
- **Guerrilla's move to Jolt:**
  - Guerrilla moved from a commercial physics engine, which the page leaves unnamed, to Jolt for Horizon Forbidden West.
  - The old engine created bottlenecks when streaming in data and when interacting with the multithreaded game-object update.
  - Switching saved memory and executable size, let them double the simulation frequency, and reduced CPU time.
  - Jolt's design highlights are a lock-free broadphase (built for streaming and multithreaded updates) and a lock-free algorithm for building simulation islands.
  - The page confirms only Horizon Forbidden West as a shipped user.
  - [Guerrilla: Architecting Jolt Physics for Horizon Forbidden West](https://www.guerrilla-games.com/read/architecting-jolt-physics-for-horizon-forbidden-west) [read]
- **Jolt as a reference feature list for a modern physics engine** [Jolt GitHub](https://github.com/jrouwe/JoltPhysics) [read]:
  - **Shapes:** sphere, box, capsule, tapered capsule, cylinder, tapered cylinder, convex hull, plane, compound, triangle mesh, and height field (terrain).
  - **Queries:** broadphase-only tests, rays, shape-vs-shape tests, and shape casts.
  - **Two character-controller models:**
    - A rigid-body character moves during the physics step and gives the most accurate interaction with dynamic bodies.
    - A "virtual" character uses collision queries outside the physics step, giving more control but less accurate interaction with dynamic bodies.
  - **Vehicles:** wheeled, tracked, and motorcycles.
  - **Soft bodies:** edge, bend, Cosserat rod and volume constraints, tethers, pressure.
  - **Determinism:** the README claims "the simulation runs deterministically", so replicating the simulation to a remote client only requires replicating its inputs. It defines the limits in a separate section that wasn't read.
  - **Threading and loading:**
    - Background threads can prepare body batches without locking.
    - Queries can run alongside the simulation.
    - Bodies don't auto-wake on creation, and removing one doesn't wake its neighbours, which avoids load spikes.
  - **Shipped users named in the README:** Horizon Forbidden West and Death Stranding 2: On the Beach.
  - **Engine integrations:** Godot, a Source Engine VPhysics replacement, and Unreal plugins.
- Jolt was born as a personal hobby project of Rouwé, a lead game-tech engineer at Guerrilla. It was presented at GDC 2022. [GDC news](https://gdconf.com/news/horizon-forbidden-west-gdc-session-covers-studios-switch-open-source-physics-engine) [snippet]
- **Breath of the Wild physics:**
  - At GDC 2017, technical director Takuhiro Dohta said the team licensed Havok after in-house tech reached its limits. Sources describe it as a modified Havok. [Tom's Guide](https://www.tomsguide.com/us/zelda-breath-wild-design,news-24586.html); [GamesBeat](https://gamesbeat.com/the-legend-of-zelda-breath-of-the-wild-makes-chemistry-just-as-important-as-physics/); [Wikipedia: BotW](https://en.wikipedia.org/wiki/The_Legend_of_Zelda:_Breath_of_the_Wild) [snippet; press coverage, not Nintendo's slides]
  - Dohta also described a separate in-house **"chemistry engine"**: a rule-based state calculator for elements such as fire, ice and wind. Physics calculates how things move, and chemistry calculates how they change each other's state. "Every object and element" is joined by the two engines. [GamesBeat](https://gamesbeat.com/the-legend-of-zelda-breath-of-the-wild-makes-chemistry-just-as-important-as-physics/) [snippet]
  - Different outlets disagree on the exact rule list.
- **Tears of the Kingdom gameplay physics (GDC 2024 panel and follow-up interviews):** speakers were Dohta, lead physics programmer Takahiro Takayama and Junya Osada. [Game Developer](https://gamedeveloper.com/programming/how-nintendo-did-the-impossible-with-tears-of-the-kingdom-s-physics-system) [read]
  - Every object is physics-driven, and mass and volume are computed from shape.
  - The team **dropped kinematic rigid-body control** for hand-animated objects. Those objects had effectively infinite mass and "broke" physics, so everything became simulated.
  - A fused wheel is three rigid bodies (wheel, motor, shaft). Torque passes through the shaft and friction drives the vehicle. Suspension comes from range-limit constraints on the shaft and motor.
  - Water drag uses the object's projected area along its velocity, not uniform velocity decay, because the resulting bounce felt better.
  - Boards and plates were made thicker than real ones so they are readable and easy to control.
  - The article describes this physics system as built in-house and does not mention Havok.

### Inferences
- **The real-engine split:**
  - middleware or adopted core: broadphase, narrowphase, solver, shapes, queries
  - in-house game layer: character controller tuning, gameplay rule systems (BotW chemistry), vehicles built from constraints, streaming and threading integration
  - Guerrilla's reasons for switching (streaming bottlenecks, threading fit) are integration problems, not math problems.
- **Fit with the reader's engine.** An AABB world with simple rigid bodies is the "virtual character" model in Jolt's terms: queries outside a physics step give full control. That is the right choice for a single-player story game where movement feel matters more than dynamic-body interaction.
- **Cheap ideas from TotK:**
  - Make everything simulated, with no infinite-mass kinematic pushers, or handle pushers explicitly.
  - Use shape-derived mass.
  - Use projected-area drag.
  - Tune sizes for readability, not realism.
- **A state-rule layer like BotW's chemistry is separable from physics.** It can be added to a story game without a physics upgrade.
- **Determinism.** Jolt's selling point is that replicating inputs is enough. The reader's engine already gets determinism from fixed 1/60 s steps and seeded randomness, which is the same principle used for replays rather than networking.

### Gaps
- Primary confirmation (Nintendo slides or credits) of Havok in BotW, and whether TotK uses Havok. The one TotK source read does not say.
- Which commercial engine Guerrilla replaced. Unnamed in the primary source.
- Jolt's specific broadphase structure (the page says only "lock-free") and its narrowphase algorithms.
- Destruction systems, ragdoll authoring in named first-party games, and PhysX's first-party footprint. Not researched.
- Exact determinism caveats (cross-platform floating point). The README section wasn't read.

---

## AI and navigation: navmesh, perception, decision architectures, coordination, animation integration

### Takeaway
Navmesh generation is commonly built on, or modelled after, the open-source Recast/Detour. Decision-making is where studios differ most:
- Halo 2: a hierarchical behaviour DAG with prioritised lists, impulses and stimulus behaviours
- F.E.A.R.: GOAP, with a 3-state FSM and an A* planner over actions
- Guerrilla (Killzone 2 through Horizon): an in-house HTN planner, now described as doing Prolog-like backtracking compiled to generated C++

### Cited Findings
- **Recast and Detour** (Zlib licence, dependency-free C++98) [Recast GitHub](https://github.com/recastnavigation/recastnavigation) [read]
  - **Recast builds a navmesh in four steps:**
    1. rasterise input triangles into voxels
    2. filter out voxels agents can't traverse
    3. group walkable voxels into regions
    4. re-triangulate those regions into navigation polygons
  - Tiled navmeshes support re-baking, larger worlds and hierarchical planning.
  - **Detour:** runtime pathfinding and queries.
  - **DetourTileCache:** streaming for open worlds.
  - **DetourCrowd:** movement, avoidance and crowds.
  - **DebugUtils:** navigation debug drawing.
  - The README says it powers navigation in Unity, Unreal, Godot, O3DE and "countless AAA and indie games". It names no specific games.
- **Halo 2 (Bungie), Damian Isla's GDC 2005 paper** [Game Developer: Handling Complexity in the Halo 2 AI](https://www.gamedeveloper.com/programming/gdc-2005-proceeding-handling-complexity-in-the-i-halo-2-i-ai) [read]
  - The AI is a hierarchical FSM implemented as a behaviour DAG, so behaviours can be shared, with about 50 core behaviours.
  - **Relevancy tests:** these are mostly binary rather than float "desire" values, which keeps large lists tunable.
  - **Selection schemes:**
    - prioritised list (the most common; higher-priority siblings can interrupt)
    - sequential
    - looping
    - probabilistic
    - one-off
  - **Impulses:** lightweight references that re-rank a behaviour, e.g. "player in vehicle" outranking fighting. They are also used as a contained escape hatch for hacks.
  - **Behaviour tags:** bitvectors that prune the tree by actor state.
  - **Stimulus behaviours:** events such as "actor died" insert a temporary impulse into the tree for about 1–2 s.
  - **Per-character customisation:** character-specific behaviours are inserted at preprocessing time.
  - **Memory:** per-behaviour, per-object and per-object-per-behaviour.
  - **Perception "props":** perceived object info that can diverge from the truth, so the AI can be fooled.
  - "The AI has to run at 30Hz or more."
- **F.E.A.R. (Monolith), Jeff Orkin's GDC 2006 talk "Three States and a Plan":**
  - The FSM has only three states (Goto, Animate, UseSmartObject), and A* plans sequences of actions as well as paths.
  - [GDC Vault](https://gdcvault.com/play/1013394/Three-States-and-a-Plan); slides mirrored at [UW-Madison](https://pages.cs.wisc.edu/~dyer/cs540/handouts/gdc2006_orkin_jeff_fear.pdf) [snippet; PDF not parsed]
  - A later GDC Vault session revisits GOAP ten years on. [GDC Vault](https://gdcvault.com/play/1022020/Goal-Oriented-Action-Planning-Ten) [snippet]
- **Guerrilla HTN** [Guerrilla: HTN Planning in Decima](https://guerrilla-games.com/read/htn-planning-in-decima) [read]
  - HTN planning "drives the NPC's high-level decisions" in Decima.
  - The implementation does backtracking over preconditions "similar to Prolog", is realised in generated C++, and has in-game debugging of decompositions.
  - It was presented by Principal AI Programmer Tim Johan Verweij at the AI and Games Conference 2024 (Goldsmiths).
  - Verweij worked on Killzone, Horizon Zero Dawn and Horizon Forbidden West. He joined in 2006 after an MSc thesis on Killzone 2's multiplayer bot AI.
- **Older Guerrilla sources:**
  - A 2007 Killzone 2 slide deck describes a hierarchically layered multiplayer bot system. [Guerrilla PDF: VUA07 Verweij](https://www.guerrilla-games.com/media/News/Files/VUA07_Verweij_Hierarchically-Layered-MP-Bot_System.pdf) [snippet; not parsed]
  - Horizon Zero Dawn's AI system "is called a hierarchical task network planner". [Game Developer: Behind the AI of Horizon Zero Dawn, part 1](https://gamedeveloper.com/design/behind-the-ai-of-horizon-zero-dawn-part-1-) [snippet; secondary, AI and Games]
- **Naughty Dog: AI and animation designed together.** The GDC 2021 allies talk was co-presented by the lead animator and a game designer and covers companion performance, behaviour and combat as one problem. [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2021) [read]
- **Naughty Dog: human-enemy AI chapter.** A Game AI Pro 2 chapter, "Human Enemy AI in The Last of Us", exists. [Game AI Pro 2, ch. 34](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter34_Human_Enemy_AI_in_The_Last_of_Us.pdf) The PDF couldn't be parsed here, so its contents are a gap.

### Inferences
- **What these sources say about the architecture choice:**
  - **Planners (GOAP, HTN):** pay off when NPCs must improvise multi-step tactics in open spaces.
  - **Prioritised behaviour trees with event-driven stimuli (Halo 2):** cheap, debuggable, and enough for authored encounters.
- **For stationary enemies in a story game:**
  - A Halo-2-style small prioritised list with binary relevancy, plus stimulus events (heard noise, saw player, ally died), is the right ceiling.
  - Planning and navmesh are unnecessary until enemies move.
  - "Props" (perceived state that can be wrong) are a cheap way to get fair, foolable perception.
- **When enemies ever move**, Recast's voxelise-and-polygonise pipeline is the standard reference. The reader's existing flow-field bot is a valid alternative for many agents sharing one goal.
- **F.E.A.R.'s three states** (Goto, Animate, UseSmartObject) show how thin the action layer can be when decision logic lives elsewhere.

### Gaps
- Utility AI in a named shipped first-party game. Not researched; no source fetched.
- Perception systems in detail (vision cones, hearing propagation) beyond Halo 2's props.
- The contents of TLOU's Game AI Pro chapter: perception, skills, exposure maps, combat coordination.
- Horizon's machine-herd group coordination and Killzone's HTN domain specifics. The HTN page gives none, and the slides weren't parsed.
- Animation–AI integration details (e.g. how planners request animations) beyond the talk listings.

---

## Audio: engines, middleware, mixing, spatialisation, procedural audio

### Takeaway
Big first-party studios with long-lived engines often keep a fully in-house audio engine. Rockstar's RAGE Audio, presented at GDC 2014 for GTA V, includes its own real-time synthesis toolkit. Many other studios integrate Wwise or FMOD. Audiokinetic itself says its main competition is in-house solutions, not other vendors. Primary technical detail on RAGE Audio could not be read here, because the slides PDF didn't parse.

### Cited Findings
- **The GTA V talk:** "The Sound of Grand Theft Auto V" was given by Rockstar North audio programmer Alastair MacGregor at GDC 2014. It covers the major audio features, real-time synthesis and DSP. [GDC Vault](https://gdcvault.com/play/1021165/The-Sound-of-Grand-Theft); [GDC Vault 1020587](https://www.gdcvault.com/play/1020587/contactUs) [snippet]
- **City acoustics lineage:** the talk covered the technologies and processes used to recreate a realistic city, and said its acoustic modelling evolved from Red Dead Redemption and earlier Rockstar titles. [Game Developer](https://gamedeveloper.com/audio/video-crafting-the-sound-of-i-grand-theft-auto-v-i-) [read; a short write-up with an embedded video, little technical detail]
- **RAGE Audio design goals (per the slides):**
  - cross-platform consistency
  - scalability
  - high performance
  - memory efficiency
  - predictable streaming
  - Core features: modular asset design, **voice virtualisation**, and flexible routing.
  - [Slides, unofficial mirror](https://gta.com.ua/img/news/sound-of-gta5-gdc2014.pdf) [snippet; the mirror's text wasn't parsed, so this is a search summary of an unofficial copy]
- **Procedural audio:** GTA V's team used **AMP**, a custom synthesis toolkit built into the engine, described as similar to Pure Data or Max, to define the behaviour of procedural audio assets. [Splice blog](https://splice.com/blog/?p=16269) [snippet; secondary]
- **Breath of the Wild:** the lead sound engineer (Junya Osada) was on the TotK physics panel. [Game Developer](https://gamedeveloper.com/programming/how-nintendo-did-the-impossible-with-tears-of-the-kingdom-s-physics-system) [read; no audio detail in the article]
- **Middleware landscape (vendor-published, self-reported):**
  - Audiokinetic says Wwise has an open API that integrates into in-house engines, and that its main "competition" is in-house and built-in solutions. [GamingBolt interview](https://gamingbolt.com/?p=220057) [snippet]
  - Microsoft's FASA Studio prototyped Shadowrun on an in-house sound engine, then selected Wwise. [Audiokinetic blog](https://www.audiokinetic.com/en/blog/fasa-studio-selects-wwise-to-create-next-gen-audio-for-shadowrun) [snippet]
  - An Ensemble Studios developer reported replacing their sound engine with Wwise in roughly 3–4 weeks, saying the rest of the team didn't notice. [Audiokinetic blog: integrating Wwise into your pipeline](https://blog.audiokinetic.com/integrating-wwise-into-your-pipeline/) [snippet]
  - Larian (an independent studio) had built its own tooling before adopting Wwise. [Audiokinetic blog](https://www.audiokinetic.com/en/blog/larian-studios-selects-wwise-for-the-future/) [snippet]

### Inferences
- **Typical audio-engine anatomy.** Inferred from the RAGE Audio goal list plus standard middleware concepts; only the RAGE items are sourced:
  - voice management and virtualisation (many logical sounds, few real voices)
  - a routing and submix graph (buses, ducking)
  - streaming
  - 3D positioning
  - environmental modelling (occlusion, reverb zones)
  - an authoring layer that lets designers define sound behaviour as data (RAGE's "modular assets", AMP's Pd/Max-like graphs)
- **The reader's code-generated SFX are a tiny version of AMP-style procedural audio.** The next steps along the RAGE path are:
  - voice limiting/virtualisation, so dozens of triggers don't clip
  - a few submix buses (SFX, voice, music) with ducking under dialogue
  - distance attenuation plus simple occlusion via a ray against the AABB world

  All three are cheap. Middleware isn't needed at this scale.

### Gaps
- The contents of the GTA V slides:
  - voice counts
  - procedural vehicle and engine audio
  - occlusion and propagation method
  - ambient zones
  - interactive radio and music
  - conversation system
- All RDR2 audio talks. Not searched.
- Wwise and FMOD specifics (bus hierarchy, aux sends for reverb zones, RTPCs, states, switches, interactive music). The Wwise docs returned HTTP 403, and FMOD wasn't fetched.
- Which current first-party titles use Wwise or FMOD vs in-house. Vendor case studies found were mostly not first-party.
- 3D spatialisation and HRTF in named first-party engines.

---

## Networking (brief): replication models, prediction, rollback

### Takeaway
There are three classic models:
- **Deterministic lockstep:** send only inputs. Used by Doom and RTS games, and requires determinism.
- **Authoritative client/server:** Quake.
- **Client-side prediction with rewind-and-replay correction:** QuakeWorld, later Overwatch.

A single-player story game like the reader's needs none of this. Its deterministic, input-recorded simulation is the same property lockstep and replays rely on.

### Cited Findings
- **The three models, from Glenn Fiedler's overview** [Gaffer On Games](https://gafferongames.com/post/what_every_programmer_needs_to_know_about_game_networking/) [read]
  - **Peer-to-peer lockstep:** every machine runs the same deterministic simulation and exchanges only commands. This persists in RTS games such as Age of Empires and StarCraft because unit counts make sending state impractical. Every turn waits for the most-lagged player, and late join is hard. Doom used lockstep and played poorly over modems.
  - **Client/server:** Quake moved to an authoritative server, with clients sending inputs and displaying interpolated updates.
  - **Client-side prediction:** QuakeWorld added it. On a server correction, the client rewinds to the corrected state and replays its buffered inputs.
- **Overwatch** [GDC Vault: 'Overwatch' Gameplay Architecture and Netcode](https://gdcvault.com/play/1024001)
  - Tim Ford (Blizzard) presented "'Overwatch' Gameplay Architecture and Netcode" at GDC 2017, built on an ECS. [snippet; listing only]
  - Third-party summaries claim only 3 of roughly 46 client systems (movement, weapon, state script) handle gameplay netcode, and that abilities and projectiles are predicted by default, with rollback-and-replay on misprediction. [Edgegap](https://edgegap.com/blog/game-backend-deep-dive-overwatch-2016-netcode-architecture-rollback) [snippet; unverified secondary]
- **Determinism makes input replication sufficient.** Jolt claims deterministic simulation, so replicating to a remote client needs only the inputs. [Jolt GitHub](https://github.com/jrouwe/JoltPhysics) [read]

### Inferences
- **For the reader: skip networking.** The existing replay system (all input through `Input`, all time and randomness through `Clock`, fixed 1/60 s steps) is the single-player analogue of lockstep. It is the one networking-adjacent property worth protecting.

### Gaps
- Fighting-game rollback (GGPO) and other primary rollback sources. Not fetched.
- Primary confirmation of Overwatch's system counts.
- Network replication in any first-party story game. Not researched, and largely irrelevant.
