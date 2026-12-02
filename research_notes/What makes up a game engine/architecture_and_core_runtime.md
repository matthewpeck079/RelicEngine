# Architecture and Core Runtime Layers of First-Party Game Engines

Scope note: these notes cover the layering and the base runtime (platform layer, core systems, concurrency, game loop, gameplay foundations). Rendering, the asset pipeline, animation, physics, AI, audio and tooling are covered by other researchers and appear here only where they affect the architecture.

Source status:
- **Read in full:** the Naughty Dog fibers slides (Gyrling, GDC 2015), using the speaker's public PDF copy. I extracted the text locally and quote slide titles below.
- **Not read** (compressed PDFs that WebFetch could not parse): Bitsquid's "Behind the Scenes" deck, Gregory's GDC 2009 state-scripting slides, Gregory's "Game Object Systems" excerpt, and Rouwe's Killzone slides. Claims about their content come from GDC Vault abstracts, search snippets or secondary write-ups, and are marked that way.

## 1. What is the standard layered architecture of a game engine (Gregory's runtime engine architecture), and what does each layer contain?

### Takeaway
The standard reference is Jason Gregory's "Runtime Engine Architecture" figure in *Game Engine Architecture*. It stacks about 15 subsystems from the hardware up:
- target hardware, device drivers and OS
- third-party SDKs
- a platform independence layer
- core systems
- resources
- the feature subsystems (low-level renderer, scene graph/culling, VFX, front end, profiling/debugging, collision/physics, skeletal animation, input devices, audio, online multiplayer)
- gameplay foundations
- game-specific code at the top

Lower layers are generally more foundational. Measured real engines do not keep the layers strictly separate, and the Core is the hub everything couples to.

### Cited Findings
- *Game Engine Architecture* is now in a 4th edition split into two volumes. Volume I is "Foundations and Core Engine Systems", which Routledge lists with a 2026 copyright, and a two-volume set exists. — [Routledge Vol. I](https://www.routledge.com/Game-Engine-Architecture-Volume-I-Foundations-and-Core-Engine-Systems/Gregory/p/book/9781032443089); [Routledge two-volume set](https://www.routledge.com/Game-Engine-Architecture-Two-Volume-Set/Gregory/p/book/9781041162605)
- Ullmann et al. take 15 subsystems from Gregory's "Runtime Engine Architecture" and add a 16th (World Editor). They describe each as follows:
  - **Third-party SDKs (SDK):** "enables interfacing with DirectX, OpenGL, Vulkan, Havok, PhysX, STL, etc."
  - **Platform Independence Layer (PLA):** "manages platform detection, graphics wrappers, file systems, and threading."
  - **Core Systems (COR):** "manages engine start-up and shut-down, contains libraries for math, memory allocation, etc."
  - **Resources (RES):** "manages the loading and caching of game assets, such as 3D models, textures, fonts, etc."
  - **Low-Level Renderer (LLR):** "manages cameras, textures, materials, shaders, fonts, and general drawing tasks."
  - **Scene graph/culling (SGC):** "spatial hash, occlusion, and level of detail (LOD)."
  - **Visual Effects (VFX):** "light mapping, dynamic shadows, particles, decals."
  - **Front End (FES):** "GUI, menus, heads-up display (HUD), and full-motion video playback."
  - **Profiling and Debugging (DEB):** "performance stats, debugging via in-game menus or console."
  - **Collision and Physics (PHY):** "forces and constraints, rigid bodies, ray/shape casting."
  - **Skeletal Animation (SKA):** "animation state tree, inverse kinematics (IK), and mesh rendering."
  - **Human Interface Devices (HID):** "game-specific input interfaces, physical I/O devices."
  - **Audio (AUD):** "audio playback and effects."
  - **Online Multiplayer (OMP):** "match-making and game state replication."
  - **Gameplay Foundations (GMP):** "the game object model, scripting system and event/messaging system."
  - The World Editor was added because Gregory says "all commercial game engines have some kind of world editor tool." It is not in his runtime diagram.
  — [Ullmann et al., "An Exploratory Approach for Game Engine Architecture Recovery" (arXiv 2303.02429)](https://arxiv.org/html/2303.02429v1)
- Unverified search-snippet text, which I did not see in the fetched page, attributes two lines to Gregory. The diagram lays out the runtime subsystems in multiple layers of abstraction, with the bottom layer talking to hardware and OS. The platform layer sits atop hardware, drivers, OS and third-party software and shields the rest of the engine from most knowledge of the platform. — search summary of [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1) and related papers
- Papers disagree on the count (15 vs 16 subsystems), depending on whether the World Editor is included. — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1); [Ullmann thesis (SyDRA)](https://assets.ptidej.net/Publications/Documents/Thesis+of+Gabriel+Ullmann.doc.pdf)
- Coupling studies of open engines find Core, Low-Level Renderer and Resource Manager most central. The LLR, PLA and Resource Manager are frequently coupled to the Core (from search summaries of these papers). — [ICEC 2023 "Visualising Game Engine Subsystem Coupling Patterns"](https://assets.ptidej.net/Publications/Documents/ICEC23.doc.pdf); [EMSE 2024 "Consensus in Game Engine Architectures"](https://letaiw.github.io/pubs/EMSE2024.pdf)

### Inferences
- The diagram is best read as a dependency order, not a strict API stack.
- For a C#/raylib engine, raylib sits in the "third-party SDK" box and also does part of the platform layer's job (window, GL context, input polling, audio device, file loading). The engine's own wrappers are its platform independence layer. In Relic Engine these are the `Input` and `Clock` classes that all game code must go through (project CLAUDE.md).

### Gaps
- Gregory's itemised box contents could not be quoted from the book itself in this session. The arXiv descriptions above are the paper's paraphrase, so the full list should be checked against §1.6 of the book. Examples of the Core Systems box from the book: assertions, memory allocation, math, strings and hashed string IDs, debug printing/logging, parsers, profiling, engine config, RNG, RTTI/reflection/serialization, object handles, async file I/O.

## 2. Platform abstraction layer: what does it abstract, and why do console studios need it?

### Takeaway
The platform layer wraps everything that differs per target:
- platform detection and primitive types
- file system
- threading and fibers
- timers
- networking transport
- the graphics API
- in practice, also input devices and OS virtual memory

Console studios need it because each console has its own thread, fiber, memory and GPU primitives. A console generation change forces deep engine restructuring that the layer keeps away from gameplay code.

### Cited Findings
- PLA "manages platform detection, graphics wrappers, file systems, and threading." — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1)
- A lecture deck summarising Gregory (secondary) says the platform independence layer wraps target-specific operations such as file systems and networking. — [Scribd "Module 2" lecture summary](https://www.scribd.com/document/691409397/Module-2)
- In Urho3D, macOS compatibility code for the PLA was found inside the ThirdParty folder. — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1)
- **Naughty Dog, PS3 to PS4.** These are concrete platform-specific primitives that sit under the job system. — [Gyrling slides, speaker's public copy](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)
  - Fiber switching is explicit: "sceFiberSwitch on PS4". "Other operating systems have similar functionality."
  - The tagged heap uses 2 MiB blocks because "2 MiB is a 'Large Page' on PS4 -> 1 TLB entry."
  - Memory lifetimes are tracked "for both Onion(CPU) and Garlic(GPU) memory!", PS4's two memory buses.
- On Windows, fibers are in the SDK. Other platforms implement them with `longjmp` or stack-switching assembly. — [Our Machinery: Fiber based job system (2017)](https://ruby0x1.github.io/machinery_blog_archive/post/fiber-based-job-system)
- Bungie: "modern console architectures have heterogeneous, multi-core designs with very different performance and memory characteristics." This drove the move to fine-grained task and data parallelism. — [GDC Vault: Multithreading the Entire Destiny Engine](https://gdcvault.com/play/1022164/Multithreading)
- Guerrilla: on PS3, SPUs were too limited for typical entity logic, so all entity logic ran on one thread. PS4 moved to "entity as a job." — [Guerrilla Games: Killzone Shadow Fall: Threading the Entity Update on PS4](https://www.guerrilla-games.com/read/killzone-shadow-fall-threading-the-entityupdate-on-ps4)
- Bitsquid's `PageAllocator` "wraps OS virtual memory, requesting pages on demand." — [Bitsquid: Custom memory allocation in C++](http://bitsquid.blogspot.com/2010/09/custom-memory-allocation-in-c.html)

### Inferences
- Each console has its own (NDA) graphics, file, thread and memory APIs. Without one wrapper layer, every system above would carry platform branches. The specific console API names are general industry knowledge and were not verified here.
- For a PC-only C# engine, the valuable part is the discipline rather than portability: OS and raylib calls for input, time, files and randomness stay behind a few engine classes. That discipline is also what makes deterministic replays possible.

### Gaps
- I found no first-party source listing a specific in-house engine's platform-layer API surface (e.g. RAGE, Decima). Console SDK details are under NDA.

## 3. Core systems: allocators, containers, math, strings/hashed IDs, logging/assertions, reflection/serialization

### Takeaway
First-party engines route memory through explicit allocators rather than the global heap:
- **Bitsquid:** heap, pool, frame/arena and page allocators, each tracked per subsystem.
- **Naughty Dog PS3:** single/double/triple-frame linear allocators.
- **Naughty Dog PS4:** a tagged 2 MiB-block heap with per-thread blocks and bulk free by tag.

These keep allocation cheap and give per-subsystem budgets and leak detection. Gregory's core layer also includes math, strings/hashed IDs, assertions/logging, config and reflection/serialization.

### Cited Findings
- **Naughty Dog memory (primary slides):** — [Gyrling slides, speaker's public copy](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)
  - **PS3:** "Linear allocators", described as a "Contiguous block of memory + offset in block." You "Free" everything by setting the offset to 0. "Single/Double/Triple frame" variants rotate blocks at frame start, which "Works great when you process ONE frame at a time."
  - **Problem once frames overlapped:** "Every programmer was solving the same problem … often incorrectly." Many linear allocators "sized for worst case" wasted "100-200 MiB of wasted memory".
  - **Tagged Heap:** a "Block based allocator", "Block size of 2 MiB", "Each block is owned by a tag (uint64_t)", "No 'Free(ptr)' interface", "Free all blocks associated with a specific tag."
  - **All allocators use the tagged heap:** "99% of all of our allocations are less than 2MiB". Each allocator keeps "one 2 MiB block per worker thread", giving "No locks required for 99.9% of memory allocations."
  - **Named lifetimes:** Single Game Logic Stage (scratch), Double Game Logic Stage (low-priority ray casts), Game To Render (object instance arrays), Game To GPU (skinning matrices), Render To GPU (command buffers).
- **Bitsquid/Stingray allocator design (primary blog):** — [Bitsquid: Custom memory allocation in C++](http://bitsquid.blogspot.com/2010/09/custom-memory-allocation-in-c.html)
  - Allocation is allowed only through `Allocator` objects. `malloc`/`new` trigger `assert(false)`. The interface is virtual (`allocate(size, align)`, `deallocate`, `allocated_size`). Containers take an `Allocator &`.
  - **Types:** HeapAllocator (dlmalloc), PoolAllocator (fixed-size blocks, no headers), FrameAllocator (pointer bump, free all at once), PageAllocator (OS virtual memory). Allocators can be backed by other allocators.
  - **ProxyAllocator("sound", …)** tracks per-subsystem usage for budgets. Debug data has its own heap excluded from the "real game" budget. TraceAllocator records stack traces for suspect allocators.
  - **Leak checks:** the destructor asserts zero outstanding allocations, and shutdown order is fixed.
- Our Machinery's job system preallocates all memory at boot with fixed-size ring buffers, so there are no runtime allocations. — [Our Machinery](https://ruby0x1.github.io/machinery_blog_archive/post/fiber-based-job-system)
- Core systems (arXiv paraphrase of Gregory): "engine start-up and shut-down, … libraries for math, memory allocation, etc." A secondary lecture summary lists assertions, memory management and math libraries. — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1); [Scribd lecture summary](https://www.scribd.com/document/691409397/Module-2)
- **Data-oriented design** (Mike Acton, Insomniac, CppCon 2014). Key points via secondary summaries:
  - The transformation of data is the only purpose of any program.
  - "If you have different data, you have a different problem."
  - Design around the hardware (cache) and the real data, not abstractions.
  — [isocpp.org listing](https://isocpp.org/blog/2015/01/cppcon-2014-data-oriented-design-and-c-mike-acton); [ACCU Overload "Revisiting Data-Oriented Design"](https://accu.org/journals/overload/30/167/teodorescu)
- **Data definition and compilation:** Naughty Dog's DC tool (Dan Liebgold, GDC 2008 "Adventures in Data Compilation") says "DC will be built in Scheme," following GOAL. — [SlideShare](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182)

### Inferences
- In C# the GC replaces malloc, but the same ideas apply:
  - object pools
  - per-frame scratch buffers (`Span<T>`, `stackalloc`, reused arrays)
  - struct arrays instead of object graphs
  - zero allocations in the steady-state frame, so the GC does not run mid-level
- Naughty Dog's lesson is cheap to copy. Name allocation lifetimes after pipeline stages ("lives until the render stage is done") rather than after systems.
- A data-driven visual scripting engine such as Frostbite's Schematics implies a reflected type/data schema underneath. This is not confirmed by a source.

### Gaps
- No primary source fetched for hashed string IDs (Gregory's `SID`), logging/assert channels, or a named engine's reflection system. The Frostbite blog post "A tale of three data schemas" returned 404.
- No per-subsystem memory budget figures for a named shipped game were found, other than ND's "100-200 MiB" waste figure.

## 4. Concurrency: job systems, fibers, task graphs, frame pipelining

### Takeaway
Since the PS4/Xbox One generation, in-house engines moved from "one thread per system" to job systems. Nearly all work, gameplay included, becomes small jobs on one worker thread per core:
- Naughty Dog: fibers
- Bungie (Destiny): a job graph
- Guerrilla (Killzone): entity-as-a-job

Naughty Dog's frame-centric pipeline runs game logic, render logic and GPU execution for three different frames at once. Each frame is a data packet (FrameParams) passed through the stages.

### Cited Findings
- **Naughty Dog, *The Last of Us Remastered* at 60 fps on PS4 (Gyrling, GDC 2015; primary slides):** — [Gyrling slides, speaker's public copy](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf); [GDC Vault session](https://gdcvault.com/play/1022187/Parallelizing-the-Naughty-Dog-Engin)
  - **PS3 background:** "Single threaded engine (30Hz)", "Game logic followed by command buffer setup", "SPUs were used as worker threads", "Very little gameplay code ran on SPUs."
  - **Job system:**
    - "6 worker threads", "Each one is locked to a CPU core".
    - "A thread is the execution unit, the fiber is the context".
    - "Atomic counters used for synchronization".
    - "160 fibers (128 x 64 KiB stack, 32 x 512 KiB stack)".
    - "3 job queues (Low/Normal/High priority)", "No job stealing."
  - **Waiting:** a waiting job goes into a wait list tied to its counter and a new fiber picks up the next job. A finishing job decrements its counter and wakes waiters. `ndjob::WaitForCounter(counter, 0)` is the "Only way of synchronizing jobs."
  - **Scale:** "~800-1000 jobs per frame in 'The Last of Us: Remastered'".
  - **"Everything is a job":** game object updates, animation and joint blending, ray casts, command buffer generation.
    - The exception is "I/O threads" (sockets, file I/O, system calls). These are "Implemented like interrupt handlers (Read data, post new job)".
  - **Design goals:** "Jobs can yield to other jobs in the middle of execution", for example "Player update with kick and wait for ray casts". "Performance was secondary to ease-of-use of the API."
  - **Cons:** OS mutexes and semaphores cannot be used because fibers migrate between threads. "Atomic spin locks are used almost everywhere", with a "Special job mutex" that sleeps the job for longer holds.
    - Pitfall: fiber-unsafe TLS caching under Clang. The workaround was a separate .cpp file for TLS access.
  - **Comparison:** TBB "requires every job to execute until completion". "A fiber-based job system has none of these issues."
  - **Port timeline:**
    - Initial port (everything that ran on SPUs became a job): 132 ms per frame.
    - After jobifying game object updates and command buffers: 55 ms.
    - Then 25 ms on the CPU critical path, with "Lots of idle time on CPU cores."
    - "~100 ms worth of work" per frame was spread over "6 cores", so a 16.66 ms frame was "theoretically possible."
  - **Frame pipelining:** "Run game and render logic at the same time BUT processing different frames!"
    - The "Engine pipeline – Feed forward" diagram has Game Logic, Render Logic and GPU Exec at 16.66 ms each, on frames N, N-1 and N-2.
    - "Each stage is running completely independent", "No synchronization required", "Very few locks needed".
    - Result: the old design took 25 ms and the "New Design 15.5 ms!!! Ship it!"
  - **FrameParams:**
    - A frame is "A piece of data that is processed and ultimately displayed on screen … NOT a length of time."
    - One FrameParams instance per displayed frame carries the frame number, delta time, camera position, skinning matrices, list of meshes to render, and start/end timestamps for the Game, Render, GPU and Flip stages.
    - "No locks needed as each stage works on a unique instance." `HasFrameCompleted(frameNumber)` gates memory reuse.
    - "We have 16 FrameParams that we rotate between."
- **How an ND-style fiber job system is built:** Our Machinery's design is "almost identical" to Gyrling's.
  - `run_jobs` plus an atomic counter, then `wait_for_counter`. Sleeping fibers are resumed when their counter hits the target.
  - It is configured with worker count, fiber count and fiber stack size.
  - Under 300 lines. A spin-lock queue was used after a lock-free MPMC attempt failed.
  — [Our Machinery](https://ruby0x1.github.io/machinery_blog_archive/post/fiber-based-job-system). Open-source re-implementation: [FiberTaskingLib](https://github.com/RichieSams/FiberTaskingLib)
- **Bungie, Destiny (GDC 2015).** Per a fan-forum summary, the talk describes turning almost every part of the engine into a job graph, with only limited thread-based preemption. — [GDC Vault abstract](https://gdcvault.com/play/1022164/Multithreading); [destiny.bungie.org forum (secondary)](https://destiny.bungie.org/forum/index.php?id=127003). The same-day renderer talk assumes knowledge of "task-based parallelism concepts, job managers and synchronization primitives." — [Tatarchuk GDC 2015 slides](https://advances.realtimerendering.com/destiny/gdc_2015/Tatarchuk_GDC_2015__Destiny_Renderer_web.pdf)
- **Guerrilla, Killzone Shadow Fall (Jorrit Rouwe):** PS3 ran all entity logic on one thread. PS4 used "entity as a job", with rules entities must follow, checked at runtime. Race conditions were "surprisingly few" and easy to catch. — [Guerrilla Games](https://www.guerrilla-games.com/read/killzone-shadow-fall-threading-the-entityupdate-on-ps4)
  - Unverified search snippets of the slides add:
    - The entity update sits between a global phase (AI, physics) and a barrier before VFX/drawing.
    - Dependencies make the update order explicit.
    - The goal was gameplay code written "as if single threaded".
    - Up to 60 characters at 30 FPS.
    - A separate demo postmortem cites ~1000 jobs per frame.
    — [Rouwe slides PDF](https://www.guerrilla-games.com/media/News/Files/Rouwe_Jorrit_Threading_Entity_Update.pdf); [Valient postmortem PDF](https://www.guerrilla-games.com/media/News/Files/Valient_Killzone_Shadow_Fall_Demo_Postmortem.pdf)
  - Conflict: one snippet said PS3 entities ran as fibers. Guerrilla's own article says single thread, and the article is preferred.
- **ECS and parallelism (secondary account of Tim Ford, Overwatch):** if systems had declared which components they read and write (strict tuples) from the start, a scheduler could have run them in parallel safely. — [Edgegap](https://edgegap.com/blog/game-backend-deep-dive-overwatch-2016-netcode-architecture-rollback)
- Other primary threading talks, listed but not read:
  - Valve, "Dragged Kicking and Screaming: Source Multicore" (GDC 2007)
  - van Waveren, "id Tech 5 Challenges"
  - Preshing, "How Ubisoft Develops Games for Multicore"
  - Bentley, "Infamous Second Son Engine Postmortem"
  — [curated list gist](https://gist.github.com/didito/200739b4880ce85d79279f58622cf3cd)

### Inferences
- The shared pattern:
  - one worker per core
  - every piece of work as a job with counters or dependencies
  - per-frame data packets so that stages never share mutable state
  - frame N's game logic overlapping frame N-1's render submission
- The cost is latency (ND's pipeline is up to three frames deep) and memory lifetimes that must be tracked by frame.
- For a raylib story game, OpenGL calls must stay on the main thread. The cheap wins:
  - Make the sim step produce an immutable render list, a FrameParams-like packet. That makes a later game/render split possible.
  - Use parallel-for over struct arrays inside the sim, with fixed output slots so determinism is kept.
- A fiber scheduler is not justified at this scale. ND itself was CPU-bound at about 100 ms of work per frame.

### Gaps
- No primary write-up found of RAGE, Frostbite, Snowdrop, Northlight or Nintendo's internal job/threading models.

## 5. The game loop and time: fixed vs variable timestep, determinism

### Takeaway
Engines that need prediction, replays or networking run the simulation at a fixed tick (Overwatch: a mandatory 60 Hz), separate from rendering. They use an accumulator, interpolate rendering between ticks, and cap catch-up ticks to avoid the "spiral of death." Naughty Dog's pipelined engine treats delta time as per-frame data carried in FrameParams.

### Cited Findings
- **"Fix Your Timestep!" (Fiedler):** — [Glenn Fiedler](https://gafferongames.com/post/fix_your_timestep/)
  - With variable dt, behaviour depends on dt. It is "utterly unrealistic to expect your simulation to correctly handle _any_ delta time."
  - A semi-fixed step (capped dt, subdivided) is bounded but not exactly reproducible.
  - The accumulator takes whole fixed steps and carries the remainder, which keeps the simulation deterministic at any display rate.
  - Rendering interpolates between the previous and current state with `alpha = accumulator / dt`.
  - If the sim cannot keep up, you get the "spiral of death." The fix is headroom or clamping the number of steps per frame.
- **Overwatch (secondary account of Ford, GDC 2017):** — [Edgegap](https://edgegap.com/blog/game-backend-deep-dive-overwatch-2016-netcode-architecture-rollback)
  - The simulation runs at a mandatory 60 Hz even when rendering drops to 30 fps, so there are two ticks per rendered frame. A fixed rate is required for determinism.
  - Command frames are 16 ms (7 ms in tournament mode).
  - A misprediction is fixed by rolling back to the server snapshot and replaying buffered inputs.
  - A server that falls behind risks a "death spiral."
- **Naughty Dog:** with overlapped frames, "Which delta time should I use?" became a recurring bug. Delta time and frame number now travel in FrameParams. The PS3 engine ran at 30 Hz. — [Gyrling slides](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)

### Inferences
- Relic Engine already enforces this pattern: fixed 1/60 s frames, seeded randomness, all input and time through `Input`/`Clock`, and exact replays. The remaining standard piece is render interpolation when the display rate is not 60 Hz.

### Gaps
- No primary statement found of a single-player first-party engine's gameplay timestep policy (fixed or variable dt in ND's game logic).

## 6. Gameplay foundation: object models, ECS vs hierarchies, messaging, world representation, scripting, hot reload

### Takeaway
In-house engines take one of two approaches:
- **Component/object entities with strong scripting layers:** Naughty Dog's state scripts in Scheme/Racket, and Frostbite's Schematics visual scripting.
- **Strict data-oriented ECS:** Overwatch.

ECS gives decoupling and parallelism at the cost of a long period of settling the rules. Guerrilla took a middle path: object-style entities updated as jobs under runtime-checked rules.

### Cited Findings
- **Overwatch ECS (Tim Ford, GDC 2017).** The talk is about how the game uses "a cutting-edge Entity Component System (ECS) architecture to create a rich variety of gameplay." — [GDC Vault](https://gdcvault.com/play/1024001)
  - Per a secondary account:
    - Entities are IDs, components are pure data, and systems hold all logic.
    - About 46 client systems and 103 component types. Only 3 systems (movement, weapon, state script) handle gameplay netcode.
    - Singleton components hold one-off state, e.g. queued surface-impact requests processed once per frame. Side effects are kept at one call site.
    - Settling the rules took about 1.5 years, and code violating them was the main bug source.
    - The stated goal was a "pit of success."
    — [Edgegap](https://edgegap.com/blog/game-backend-deep-dive-overwatch-2016-netcode-architecture-rollback); fan translation: [juejin.cn](https://juejin.cn/post/6844903635864780813)
- **Naughty Dog state scripting (Jason Gregory, GDC 2009)**, per search snippets of his slides (PDF not read directly):
  - The agenda covers the game object model, state script syntax, case studies and implementation. It also covers the "Charter" world editor and state scripts made of states, variables and event handlers.
  - The script system began as the in-game cinematics (IGC) system on Uncharted 1 and became general gameplay scripting.
  - Data definition and runtime script are both based on PLT Scheme.
  — [Gregory slides, gameenginebook.com](https://www.gameenginebook.com/resources/gdc09-statescripting-uncharted2.pdf); [Naughty Dog blog](https://naughtydog.com/blog/naughty_dog_at_gdc_2009)
  - A Gamasutra preview called it a "highly flexible, object-oriented, finite state machine based scripting environment." — [Game Developer](https://www.gamedeveloper.com/game-platforms/previewing-gdc-2009-inside-the-programming-track)
  - Secondhand: a Racket developer is quoted saying Naughty Dog is "still using Racket," used "extensively for The Last of Us." — [Racket users list, 2013](https://lists.racket-lang.org/users/archive/2013-June/058334.html)
- **Naughty Dog's job system and gameplay:** "Example: Player update with kick and wait for ray casts". "Extremely easy to jobify existing gameplay updates", and "Deep call stacks are no problem." Fibers let ordinary object-update code be parallel without an ECS rewrite. — [Gyrling slides](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)
- Gameplay Foundations per Gregory's diagram: "the game object model, scripting system and event/messaging system." — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1)
- **Frostbite:** EA describes Schematics as "the data-driven visual scripting engine used to build gameplay." — [EA job posting via Hitmarker](https://hitmarker.net/jobs/electronic-arts-software-engineer-frostbite-schematics-869288)
- **Guerrilla:** entities follow rules, update as jobs, and the rules are checked at runtime. — [Guerrilla Games](https://www.guerrilla-games.com/read/killzone-shadow-fall-threading-the-entityupdate-on-ps4)

### Inferences
- Two approaches ship AAA games:
  - (a) object/component entities plus a designer-facing state-machine scripting language (Naughty Dog). This fits a narrative game.
  - (b) strict ECS for high-entity, networked, deterministic games (Overwatch).
- For Relic Engine, a deterministic single-player story game, (a) maps more naturally: state-scripted story beats plus an event system. Ford's experience (1.5 years to settle the rules, and rule-breaking code as the main bug source) argues against adopting ECS piecemeal.

### Gaps
- No primary source fetched for Decima, Snowdrop, Northlight or RAGE scripting systems.
- Bitsquid/Stingray used Lua for gameplay (widely reported). Its "Behind the Scenes" deck ([KTH PDF](https://www.kth.se/social/upload/5289cb3ff276542440dd668c/bitsquid-behind-the-scenes.pdf)) could not be read to confirm this.
- Hot reload: no primary first-party source found in this session.
- World/level representation and streaming are left to the streaming researcher.

## 7. Where do in-house engines draw the line between "engine" and "game" code?

### Takeaway
In Gregory's diagram the line sits between gameplay foundations (generic object model, scripting, messaging) and game-specific subsystems. In studio practice it is drawn through data and scripting: behaviour moves into scripts and data definitions.

### Cited Findings
- Gregory's diagram puts Gameplay Foundations (object model, scripting, event/messaging) as the top engine-side layer, below game-specific code. — [arXiv 2303.02429](https://arxiv.org/html/2303.02429v1)
- Naughty Dog writes gameplay logic as Scheme-based state scripts and defines data in DC, a Scheme data compiler. — [Gregory GDC09 slides](https://www.gameenginebook.com/resources/gdc09-statescripting-uncharted2.pdf) (via snippets); [Liebgold GDC08](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182)
- Frostbite builds gameplay in data-driven visual scripting (Schematics). — [EA job posting](https://hitmarker.net/jobs/electronic-arts-software-engineer-frostbite-schematics-869288)
- Overwatch confines netcode to 3 of about 46 systems, an internal boundary drawn by the ECS. — [Edgegap](https://edgegap.com/blog/game-backend-deep-dive-overwatch-2016-netcode-architecture-rollback)
- Naughty Dog's job system API was designed for gameplay programmers: "Easy to use API for gameplay programmers", "No memory management for the user." — [Gyrling slides](http://www.swedishcoding.com/wp-content/uploads/2015/03/parallelizing_the_naughty_dog_engine_using_fibers.pdf)

### Inferences
- Moving behaviour into scripts and data keeps the native runtime generic.
- First-party engines are built for one studio's genre, so the line is pragmatic. Naughty Dog's state scripts began as a cinematics tool and became the gameplay language.
- A workable test: would the next game reuse this unchanged? If yes, it belongs in the engine layer.

### Gaps
- Gregory's own definition (an engine as distinct from a game via "data-driven architecture", ch. 1) could not be retrieved verbatim.
- No primary sources on how RAGE, id Tech, Nintendo or Northlight split engine and game code or teams.
