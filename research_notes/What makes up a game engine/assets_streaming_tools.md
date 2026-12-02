# Content side of in-house game engines: asset pipeline, resource management, world streaming, tools/editors

Scope note: these notes cover how shipped first-party engines turn source assets into runtime data, how that data is loaded and streamed, and what editors and tools studios build. Reader context: a custom C# engine on raylib that loads raw .glb/.jpg/JSON at runtime, loads a whole level at once, and has a basic in-house level editor. Sources are marked **[primary]** (studio/engine author's own slides, blog or talk abstract), **[translation]** (translation of a primary talk), **[secondary]** (press or third-party write-up) or **[community]** (modder reverse-engineering). Items taken only from search-result summaries, without the page being fetched, are marked **(search summary)**.

## 1. Asset pipeline / "cooking": what happens between a source asset and the runtime format?

### Takeaway
Every engine studied separates *source* data (DCC files, human-readable text) from *compiled* data (platform-specific binary blobs). A data compiler or asset build system sits between them. At AAA scale it becomes a cached, distributed, dependency-tracked build of millions of assets, often compiling each asset only when something asks for it. None of the engines studied ship raw source files.

### Cited Findings
- **Bitsquid/Stingray (Niklas Frykholm, 2012) [primary]:** a resource is "a piece of data identified by its name and type". Tools write human-readable, JSON-like source files, and a *data compiler* turns each into a "platform specific optimized binary blob". — [Frykholm, "Read my lips: No more loading screens", Game Developer reprint of #AltDevBlogADay](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)
- Bitsquid lets each content type's compiler decide how to split a resource into a memory-resident blob and an optional streaming blob. For example, video keeps headers resident and streams frames, voice keeps the first ~100 ms resident so playback starts immediately, and a hypothetical megatexture would keep its lowest mip resident. — [Frykholm 2012](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)
- **Bitsquid platform variants [primary] (search summary):** when compiling for PS3, only a resource's PS3-specific variants go into the compiled data. Language and other custom properties are resolved at runtime instead. — [Bitsquid blog, "Platform specific resources", Dec 2011](https://bitsquid.blogspot.com/2011/12/platform-specific-resources.html?m=0)
- **Ubisoft Montreal, Far Cry 5 / Dunia (Rémi Quenin, GDC 2018) [primary, talk abstract and Q&A]:** the talk covers the data pipeline "from edition to optimized runtime asset". Production tools use a *just-in-time* approach in which an asset is binarized only when requested. The build system processes "millions (yes, millions) of assets" with "millions of dependencies" and uses caching, distributed builds and process isolation. Far Cry 5 has almost 3x the data of Far Cry 4. Dunia derives from CryEngine, but most of that code has since been rewritten. — [GDC Speaker Q&A: Building the data pipeline for Far Cry 5](https://www.gamedeveloper.com/production/gdc-speaker-q-a-building-the-data-pipeline-for-ubisoft-s-i-far-cry-5-i-)
- **Naughty Dog "DC" data compiler (Dan Liebgold) [primary slides, community-hosted] (search summary):** the GDC 2008 talk "Adventures in Data Compilation" (Uncharted: Drake's Fortune) describes DC, a Scheme-based (Lisp) data-definition language. A DC definition, for example a player start, compiles to engine-loadable binary data *plus a matching C++ header* that tells the engine how to read it. Per Liebgold's RacketCon 2013 talk, The Last of Us (PS3) had ~6,000 DC files and ~120 MB of DC source, and DC was by then built on Racket. A later Naughty Dog engine talk cites slow build times as a cost of Scheme. — [Adventures in Data Compilation (slides)](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182); [Liebgold, Racket on the PlayStation 3, RacketCon 2013](https://www.sambuz.com/doc/racket-on-the-playstation-3-it-s-not-what-you-think-ppt-presentation-955187)
- **Guerrilla / Decima, Horizon Forbidden West (David Marcelis, 2023) [primary, talk page]:** the asset database and content loading were redesigned to "scale to millions of files". Content is streamed from a single server, and metadata for all assets is kept in memory, so the editor, game and tools stay responsive and "work on the game without reading any files". — [Guerrilla, "Scaling Tools for Millions of Assets for Horizon Forbidden West"](https://www.guerrilla-games.com/read/scaling-tools-for-millions-of-assets-for-horizon-forbidden-west); [GDC Vault listing](https://gdcvault.com/play/1028848/Scaling-Tools-for-Millions-of)
- **Guerrilla, "Streaming the World of Horizon Zero Dawn" (Jan-Jaap; dated 21 March 2023, the "GDC 2023" label is from a search summary) [primary, talk page]:** this talk explicitly treats the asset pipeline as part of streaming. Topics are the asset pipeline, low-level and high-level streaming, memory management and scheduling. The speaker spent 12 years on Decima's loading/streaming, allocators and "asset conversion pipeline". The 107-page slide PDF exists, but I could not extract its text (see Gaps). — [Guerrilla talk page](https://www.guerrilla-games.com/read/Streaming-the-World-of-Horizon-Zero-Dawn)
- **Nintendo, Breath of the Wild (CEDEC 2017, Project Management talk) [translation]:**
  - Packaged assets used a difference table, so artists uploaded only changed resources.
  - The main ROM was built every 5 minutes, with debug builds more often.
  - Local resource loading and copying only the executable sped up iteration.
  - LOD creation was automated, and model and texture sizes were validated automatically.
  - Havok physics data was authored only through DCC plugins, with checks to keep unsafe physics data out of the ROM.
  - Model, rig and animation data were re-exported automatically when tools were upgraded.
  - A dedicated launcher synced Maya preferences and ran automatic tool tests for every artist.
  - Map-screen textures (2,344 screens) were procedurally generated every night.

  — [Matt Walker's translation of Nintendo's CEDEC 2017 BotW talks (gist)](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **Nintendo sound pipeline (CEDEC 2017) [translation]:** "AssetBinder" was the sound asset manager. It offered search, filtering, single and batch volume edits, automatic conversion and version control. — [CEDEC 2017 translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **Insomniac (Mike Acton, PAX Dev 2012) [primary slides]:** asset management is listed with these sub-problems: JSON format ("ease of edit"), file-backed storage, auto version upgrades, multiple asset versions, an NTFS change tracker, edits from third-party tools, a build manager ("No choice = automate"), build times, live tracking, personal asset branches, and "runtime linking" affecting iteration time and disc layout. — [Acton, "Rebooting the Insomniac Tools", PAX Dev 2012](https://www.slideshare.net/slideshow/rebooting-the-insomniac-tools-pax-dev12/14254544)
- **Remedy Northlight [primary, session listing] (search summary):** a GDC session describes a live-editable pipeline that converts OpenUSD scenes into Northlight's runtime format for world building. — [GDC schedule: Real-Time World Editing Technology at Remedy](https://schedule.gdconf.com/session/real-time-world-editing-technology-at-remedy/899582)
- **Texture compression in practice:** Horizon Zero Dawn's WorldData maps are "mostly BC7 compressed", at about 0.5–2 m per texel. — [van Muijden, GPU-Based Procedural Placement in HZD, GDC 2017 slides](https://www.slideshare.net/guerrillagames/gpubased-procedural-placement-in-horizon-zero-dawn)

### Inferences
- The common shape is: source file (DCC/JSON/text) → per-type compiler or converter → platform blob, plus a dependency graph and a cache keyed on inputs. The scale varies (Bitsquid's per-type compilers, Ubisoft's JIT distributed build, Guerrilla's server-backed database), but the separation is the same.
- Two strategies coexist. Some engines compile everything offline (BotW's 5-minute ROM builds). Others compile on demand and cache (Ubisoft's JIT binarization; Guerrilla's single content server). On-demand compilation keeps iteration fast without giving up an optimized shipped format.
- For a C# + raylib engine that loads raw .glb/.jpg/JSON, the smallest step in this direction is an offline "cook" step. It would convert .jpg/.png to GPU-ready compressed textures (BCn/DDS or KTX2) with mips, convert .glb to a pre-indexed vertex/index blob, and convert level JSON to binary. Results would be cached by a content hash of the source plus the converter version, and raw loading kept as the editor/dev path. This is my synthesis, not a cited recommendation.
- Naughty Dog's DC, which generates data plus a C++ header, is the precedent for generating C# types and binary layout from one schema. Frostbite also has a talk on data schemas (see Q5).

### Gaps
- I found no public primary write-up of Bungie's, Frostbite's or Insomniac's mesh optimisation steps (vertex cache/overdraw optimisation, meshlet building) in their cookers. The Far Cry 5 abstract names caching and distribution but gives no build times or machine counts.
- I could not read the text of Guerrilla's 2023 streaming slides (PDF is image/compressed-font based, and the PPTX exceeds fetch size). It likely holds the best primary detail on Decima's asset conversion and on-disk format.
- I found no primary source detailing ASTC use in a first-party console engine. ASTC is mainly a mobile/Switch format, and BC formats are standard on PC/Xbox/PlayStation (general knowledge, not sourced here).

## 2. Resource management at runtime: managers, handles, IDs, archives, load-in-place, async I/O, budgets

### Takeaway
Shipped engines group compiled resources into load units (packages, bundles, archives) that are read in a few large sequential reads on background threads. Resources are referred to by stable IDs (hashed paths or GUIDs), and data is laid out so it can be used in place or with a cheap pointer fix-up. Streaming policy (caching, eviction) is usually owned by each subsystem rather than a single generic manager.

### Cited Findings
- **Bitsquid packages and bundles [primary]:**
  - Resources are grouped into packages, which load and unload as a unit, and gameplay code decides when.
  - A package can cover a whole small game, one level, or one map section.
  - For release, each package becomes a *bundle*: all its compiled resources concatenated and stream-compressed, read in one go. Frykholm calls this "crucial for optic media".
  - Packages "are always loaded in the background". Gameplay code polls each frame for completion and decides whether to stall, show a loading screen or keep playing.

  — [Frykholm 2012](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)
- **Bitsquid streaming bundles [primary]:**
  - Streaming blobs go into a separate, uncompressed "stream bundle" next to the ordinary bundle. It is designed for random access (ideally on HDD, not optical), and the offset and size of each resource's streaming data are stored in the ordinary bundle.
  - When a bundle loads, the engine opens the matching stream bundle and keeps the file handle open; systems then read from it asynchronously.
  - The engine provides *no* general cache or eviction policy. Each streaming system (video, texture, sound) manages its own.

  — [Frykholm 2012](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)
- **Bitsquid resource identity [primary]:** the 2014 post compares paths, GUIDs, names and path+GUID:
  - GUIDs survive renames but are unreadable. Copied files create duplicate IDs, non-code formats need sidecar metadata, and a broken reference gives no clue what it pointed to.
  - Conclusion: "In the Bitsquid engine we refer to resources by path". Paths are canonical and project-root-relative so they can be hashed, and a Dependency Checker tool patches references on rename.
  - Platform and locale variants use file-name extensions, for example `rose.fr.dds`.

  — [Bitsquid, "What Is In a Name?", June 2014](https://bitsquid.blogspot.com/2014/06/what-is-in-name.html)
- **RAGE (GTA V / RDR2) archives [community] (search summary, none of these pages fetched):**
  - Assets ship in RPF ("RAGE Package File") archives, which are encrypted and versioned. The rage-rpf parser distinguishes generations including RPF7 (GTA V) and V8 (RDR2).
  - Resource entries carry an "RSC7" header, and binary entries are decrypted and then deflate-decompressed.
  - Typed resource files include `.ytd` (texture dictionary), `.yft` (fragment models) and `.ymt` (metadata).
  - Resource versions are not interchangeable between GTA V Legacy (Gen8) and Enhanced (Gen9) builds.

  This is reverse-engineered detail, not Rockstar-published. — [rage-rpf crate source (docs.rs)](https://docs.rs/crate/rage-rpf/0.3.0/source/src/archive.rs); [rage-rpf 0.2.0 source](https://docs.rs/crate/rage-rpf/0.2.0/source/src/archive.rs); [OpenIV changelog](https://games.softpedia.com/progChangelog/GTA-IV-Open-IV-Changelog-31476.html); [RageOpenV](https://www.gta5-mods.com/fr/tools/rageopenv)
- **Load-in-place / zero-fixup formats [community/library] (search summary):** two standard techniques exist.
  1. Store pointers as relative offsets, plus a *fix-up list* the loader walks to patch them into real pointers.
  2. Use *self-relative pointers*, so the blob can be memory-mapped and used with no fix-up. The Zmeya C++ library takes this approach; its only requirement is that all data sits packed in one memory region, and it cites Niklas Gray's "The Blob and I" as background.

  An alternative for object graphs is a two-pass load: spawn objects, then relink references by saved IDs.

  — [Zmeya (GitHub)](https://github.com/SergeyMakeev/Zmeya); [gamedev.net: asset format and loading schemes](https://gamedev.net/forums/topic/624190-asset-format-and-loading-schemes/4936016/)
- **Decima memory/streaming [primary, talk page]:** Guerrilla's streaming talk lists "memory management" and "scheduling" as core topics next to low-level and high-level streaming, but the public page gives no details. — [Guerrilla talk page](https://www.guerrilla-games.com/read/Streaming-the-World-of-Horizon-Zero-Dawn)
- **Memory budget as a hard constraint (Insomniac, Spider-Man) [secondary quoting primary]:** Elan Ruskin said the Fisk Tower interior is "too big to hold in memory at the same time as Manhattan", so "we use some careful camerawork to hide the swap". The city depopulates while the interior loads during a ~30-second scripted transition. — [Kotaku, quoting Ruskin's GDC 2019 talk](https://kotaku.com/insomniac-reveals-one-of-the-camera-tricks-that-makes-s-1834246823)
- **BotW build/version matching [translation]:** executables and resource versions were matched at download time, and developers could choose among several ROMs to recover from bad builds. — [CEDEC 2017 translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)

### Inferences
- "Resource manager" in shipped engines is less a single cache of `Load<T>(path)` calls with refcounts and more a set of load units (package/bundle/archive), stable IDs, and per-system streamers with their own budgets. Bitsquid states this design choice explicitly.
- For a C# engine, the load-in-place idea maps to blittable structs and `Span<T>`/`MemoryMarshal.Cast` over a single read buffer, with offsets instead of object references. Textures and meshes can then be uploaded straight from the read buffer without per-element parsing. This is my synthesis.
- The Spider-Man Fisk Tower anecdote shows that memory budgets shape level and camera design. When content doesn't fit, studios hide the swap with design rather than raise the budget.

### Gaps
- I could not retrieve the text of Jason Gregory's *Game Engine Architecture* resource-manager chapter. Searches only returned third-party summaries, so no claim is made here about its contents.
- No primary Rockstar description of RAGE's runtime streaming, resource paging or memory layout exists publicly (as far as I found). Only modder reverse-engineering, which I did not verify in depth (for example, how RSC7 virtual/physical sections are rebased).
- I found no primary numbers for per-category memory budgets (texture pool sizes and similar) from a named first-party engine.

## 3. World streaming for open worlds: partitioning, what streams, prioritisation, procedural placement

### Takeaway
The retrieved sources describe worlds cut into spatial sections: Decima's tiles, some defined by streaming groups (from a search summary of Guerrilla's visibility deck), and Horizon's WorldData "streamed in sections around the player". Bitsquid instead uses designer-defined packages. Memory limits force hard swaps, such as Spider-Man's Fisk Tower interior. The most data-efficient engines don't stream placed objects at all: they stream compact 2D "world data" maps and generate vegetation, rocks and props at runtime on the GPU (Horizon), or generate them offline with Houdini (Far Cry 5).

### Cited Findings
- **Bitsquid [primary]:** streaming strategy is left to the designer. Typical choices are one package per stage in a linear game, per map section in an open world, or per encounter for random encounters. Frykholm notes this puts "a greater responsibility" on designers. — [Frykholm 2012](https://gamedeveloper.com/programming/in-depth-read-my-lips---no-more-loading-screens)
- **Decima, Horizon Zero Dawn: world partition [primary slides] (search summary):** Guerrilla's visibility deck describes the world as split into tiles, with some "tiles" defined by streaming groups rather than by space. — [Guerrilla, Decima Engine: Visibility in Horizon Zero Dawn (slides)](https://www.slideshare.net/guerrillagames/decima-engine-visibility-in-horizon-zero-dawn)
- **Decima procedural placement (Jaap van Muijden, GDC 2017) [primary slides]:**
  - **Scope and cost:** placement covers vegetation, rocks, effects, pickups, gameplay elements and wildlife. It handles 500+ asset types and ~100,000 placed objects around the player, at ~250 µs average GPU time.
  - **WorldData:** a set of 2D maps "streamed in sections around the player", at ~4 MB/km² (~32 bits per m²), mostly BC7. They cover height layers, placement maps (trees, bushes, pickups), topology maps (roads, water), erosion/variance maps and ecotope maps. The maps are seeded by WorldMachine or Houdini and are hand-paintable in the in-game editor.
  - **Artist workflow:** artists build node-graph "logic networks" that combine maps into density maps. For example, valid trees = tree map × object, water and road masks. Footprints control spacing: large trees ~6 m apart, undergrowth ~1 m.
  - **GPU pipeline:** graphs are flattened, compiled and merged, cutting active layers from several thousand to several hundred. A compute pass writes a 64×64 density texture per block (128 m blocks for trees, 32 m for grass). Ordered-dithering point generation takes ~10 µs and placement ~7 µs, with deterministic RNG from pattern/point IDs, and results are copied to the CPU in one batch.
  - **Collision and frame budget:** collisions between layers are resolved by "layered dithering", which avoids GPU read-back stalls. The shipped build was capped at 4 emits per frame.
  - **Why runtime instead of baked:** offline baking had long bake times and slow iteration. Real-time generation "removed bakes entirely and reduced the stored and streamed data". Placement is "deterministic and locally stable", so a terrain edit doesn't re-dress the whole world.
  - **Team size:** about one person built the ecotopes and about three made the nature assets.

  — [van Muijden, GPU-Based Procedural Placement in HZD (slides)](https://www.slideshare.net/guerrillagames/gpubased-procedural-placement-in-horizon-zero-dawn); [Guerrilla PDF](https://www.guerrilla-games.com/media/News/Files/GDC2017_VanMuijden_GPUBasedProceduralPlacementInHorizonZeroDawn.pdf); [GDC Vault](https://www.gdcvault.com/play/1024120/GPU-Based-Run-Time-Procedural)
- **Far Cry 5 (Étienne Carrier, GDC 2018) [primary abstract + PlayStation Blog by the speaker; secondary coverage] (search summary, pages not fetched):** Ubisoft's procedural tech-art team built Houdini tools to fill ~100 km² of wilderness whose terrain kept changing during production. Per the summaries, the tools covered fresh-water networks, power lines, sands, cliffs and cliff rocks, biomes, terrain texturing, fog density maps and the world map, and a vegetation system placed each species in its own type of environment. — [GDC Vault: Procedural World Generation of Far Cry 5](https://gdcvault.com/play/1025557/Procedural-World-Generation-of-Far); [PlayStation Blog](https://blog.playstation.com/2018/03/22/the-procedural-world-generation-of-far-cry-5/); [80.lv](https://80.lv/articles/houdini-procedural-world-generation-of-far-cry-5/); [SideFX talk page](https://www.sidefx.com/learn/talks/procedural-world-generation-far-cry-5/)
- **Far Cry 5 vegetation (secondary) (search summary):** producer Darryl Long reportedly said most of the game's vegetation was built by a procedural algorithm following set rules. — [GamesBeat: Ubisoft Winnipeg's Darryl Long](https://gamesbeat.com/ubisoft-winnipeg-guides-ubisofts-use-of-ai-and-cloud-computing-to-make-bigger-better-games/)
- **Marvel's Spider-Man (Insomniac, GDC 2019):**
  - **Talk abstract [primary] (search summary; the Vault page hit a login limit):** Elan Ruskin's "A Technical Postmortem" covers "rapidly growing asset count" and "adapting rendering, streaming, and lighting to build a New York City that fits on a Blu-Ray". — [GDC Vault 1026496](https://gdcvault.com/play/1026496)
  - **Topics [secondary]:** a write-up lists the topics: frame breakdown, building Manhattan, streaming, fitting on the Blu-ray, and filling the streets. — [80.lv](https://80.lv/articles/the-gdc-talk-on-building-marvel-spider-man-s-world/)
  - **Open-world pipeline [primary, GDC preview] (search summary):** David Santiago's companion talk covers how each procedural system in the open-world pipeline was designed to support iteration and dependencies. — [GDC news preview](https://gdconf.com/news/swing-gdc-and-learn-about-making-marvels-spider-man-top-bottom); [Game Developer video: Procedurally creating Manhattan](https://gamedeveloper.com/programming/video-procedurally-creating-manhattan-for-i-marvel-s-spider-man-i-)
  - **World scale [primary, talk abstract]:** Spider-Man's world is "roughly six times the size" of Sunset Overdrive's. — [GDC Vault: Tools for Marvel's Spider-Man](https://gdcvault.com/play/1026080/Tools-for-Marvel-s-Spider)
- **Breath of the Wild [translation]:**
  - **UI map (not world streaming):** the in-game *map screen* (UI talk) was split into 120 dynamically loaded sections with 4 zoom levels. This says nothing about how the 3D world itself is partitioned.
  - **Field level design:** player heat maps showed paths were too concentrated, which led to the "gravity" approach of placing landmarks of varying visibility. Designers used three sizes of "triangle" terrain to hide or reveal areas.
  - **Death data:** a "Game Over View" plotted where players died most, and auto-saves were added in response.

  — [CEDEC 2017 translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **BotW map collaboration [secondary transcript] (search summary):** the team "had to make all new tools to allow for a large team to collaborate on a single map". — [amara.org transcript, "How Nintendo Solved Zelda's Open World Problem"](https://amara.org/subtitles/eB3GnQWpxx4M/en/1/download/How%20Nintendo%20Solved%20Zeldas%20Open%20World%20Problem.en.txt)
- **Frostbite [primary, news page] (search summary):** at GDC 2023, Frostbite presented a "Terrain Procedural Framework" (Julien Keable, Frostbite Terrain Tools lead). — [Frostbite presents at GDC 2023](https://ea.com/frostbite/news/frostbite-presents-at-gdc-2023)

### Inferences
- Partitioning approaches seen: a spatial grid (Horizon's 128 m/32 m placement blocks and WorldData sections; Decima tiles per a search summary); grid plus logical "streaming groups" (Decima, search summary); and designer-chosen packages (Bitsquid). Data with very different resolution needs (terrain maps vs. placed props vs. interiors) gets different granularity.
- No retrieved source describes how streaming requests are prioritised. The only concrete evidence is *hard set-piece swaps* hidden by design (the Fisk Tower camera) and Horizon's cap of 4 placement emits per frame.
- For a story game that currently loads a whole level at once, the cited precedent supports a modest step: Bitsquid-style "packages per section" loaded on a background thread and polled each frame. That gives loading-screen-free transitions without building a full open-world tile streamer. This is my synthesis, aligned with Frykholm's "per stage for linear games".
- Procedural placement (Horizon runtime GPU; Far Cry 5 offline Houdini) is chiefly a *data-size and iteration* tool. It replaces thousands of hand-placed instances with paintable maps plus rules, and stays deterministic so edits don't reshuffle the world.

### Gaps
- **Spider-Man tile figures:** search results reported Spider-Man's Manhattan as ~800 tiles of 128 m × 128 m that load ahead of and unload behind the player, attributed to Insomniac's chief architect. I could not open a page that states this (Kotaku's article does not; the stevivor page returned 403), so treat the numbers as unverified.
- **Unverified or missing on other engines:** I found no primary public material on RAGE's world streaming for GTA V/RDR2, or on Ubisoft Anvil's (Assassin's Creed) streaming grid. Nintendo's BotW/TotK engine-level streaming (as opposed to the UI map) was not described in sources I could read.
- **Decima details:** the per-system streaming priorities, I/O scheduling and what streams separately (audio, AI, physics) are in the 2023 slides I could not extract.

## 4. Tools and editors: what in-house editors provide, and how they connect to the runtime

### Takeaway
In-house editors centre on a world editor that shares code with the running game, hot reload or live preview into the running game, an asset database/browser, and specialised editors (UI layout, sound, cinematics). Architectures vary: Insomniac used a local HTTP tools server with a browser UI (2012) and later rewrote the tools in C++ around immutable data; Guerrilla used a database and server that keep all asset metadata in memory; Nintendo tied task and bug tracking into the "Zelda Editor" itself.

### Cited Findings
- **Insomniac, Mike Acton, PAX Dev 2012 [primary slides]:**
  - **UI:** HTML5/JS in Chrome with jQuery.
  - **Tools server:** a RESTful API ("Everything HTTP"), moving from local to global services, built on mongoose (an embedded web server) and MongoDB for asset queries.
  - **Tracked problems:** Perforce integration, simultaneous edits, universal undo, and maintenance/analysis.
  - **Principles:** "Problem first" and "What's the real problem?"

  — [Acton, Rebooting the Insomniac Tools](https://www.slideshare.net/slideshow/rebooting-the-insomniac-tools-pax-dev12/14254544)
- **Insomniac browser tools [primary abstracts] (search summary):** a 2014 talk says Insomniac "has been making AAA console games with an in-house suite of browser-based tools for the last few years". Its new engine combined "traditional engine programming with web application technology… with a focus on the user experience". Chris Edwards explained the migration of the dev tools to the web in Game Developer magazine (January 2013). — [Making console games in the browser (slides)](https://es.slideshare.net/cellperformance/making-console-games-in-the-browser); [GDC Vault 1015459](https://gdcvault.com/play/1015459/It-Stinks-and-I-Don); [GDM January 2013](https://media.gdcvault.com/GD_Mag_Archives/GDM_January_2013.pdf)
- **Insomniac, Ronald Pieket, GDC 2019 [primary abstract]:** during Spider-Man development, Insomniac "completely rewrote their production tools in C++" and replaced the whole tools stack without slowing production, to cope with the data load. The design uses *implicit sharing*, which avoids deep copies and mutex locks in multithreaded tools, and *immutable objects* ("An immutable object is never modified"; edits produce new objects). An "edit loop" built on immutable data provides undo and Perforce handling. — [GDC Vault: Tools for Marvel's Spider-Man: Editing with Immutable Data](https://gdcvault.com/play/1026080/Tools-for-Marvel-s-Spider)
- **Guerrilla / Decima [primary]:**
  - **Asset metadata:** metadata for all assets is held in memory and streamed from a single server, so editor and tools are responsive at millions of assets. — [Scaling Tools for Millions of Assets](https://www.guerrilla-games.com/read/scaling-tools-for-millions-of-assets-for-horizon-forbidden-west)
  - **In-game editing:** WorldData maps are painted in the in-game editor. A debug interpreter lets artists step through density calculations and inspect active placement layers *in-game*. — [van Muijden slides](https://www.slideshare.net/guerrillagames/gpubased-procedural-placement-in-horizon-zero-dawn)
- **Nintendo, BotW (CEDEC 2017) [translation]:**
  - **Zelda Editor:** the core project tool. Tasks were attached to data inside it, in-world signs linked to specs and meeting notes, and bug tracking was merged with task management.
  - **Hot reload** let data be fixed on the fly.
  - **In-game bug reports** captured player coordinates, scene switches, and event and dungeon state.
  - **ZELDA_ERROR:** a function that made problems visible, placed in about 6,000 spots throughout the game.
  - **LayoutEditor:** an extension of an in-house tool. Designers previewed UI over the *running game* without programmers, changing the loop from "create → check in viewer → build → check in game" to "create → preview in game → implement".
  - **SLink:** lets sound designers click an actor in-game, open its sound table and test sounds.
  - **Jenkins:** placed ambient sound emitters by rule (for example, birdsong only around large trees) and updated task statuses on ROM builds. The translation separately gives "manual submissions 52%, Jenkins 48%" without clearly saying what was counted.

  — [CEDEC 2017 translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **Frostbite [primary, news/listings] (search summary):** Ludovic Chabant's GDC 2019 "9 Things Learned While Building Frostbite's Cinematic Tools" covers a shared cinematic toolset across Dragon Age, FIFA and Battlefield. — [EA Frostbite news](https://ea.com/frostbite/news/9-things-learned-while-building-frostbites-cinematic-tools); [GDC Vault](https://www.gdcvault.com/play/1025811/Tools-Tutorial-Day-9-Things)
- **Our Machinery (Niklas Gray, Feb 2018) [primary]:** the "Document Model" (save/revert, undo/redo, window layout) is a set of trade-offs:
  - **Save models:** per-asset save, project-level save, or automatic persistence.
  - **Undo:** a single project-wide undo stack keeps dependent assets consistent but can undo work in closed documents. Per-asset stacks are more intuitive but make cross-asset edits hard to undo.
  - **Version control** is file-by-file, so editors must detect inconsistencies across assets.
  - **Collaborative editing** needs per-user undo stacks.

  — [The Document Model and The Machinery (archive)](https://ruby0x1.github.io/machinery_blog_archive/post/the-document-model-and-the-machinery)
- **Remedy Northlight [primary listing] (search summary):** the GDC session covers real-time world editing and OpenUSD integration into Remedy's data pipelines for world building. — [GDC schedule](https://schedule.gdconf.com/session/real-time-world-editing-technology-at-remedy/899582)

### Inferences
- Tool/runtime architectures seen:
  - **In-process editor sharing the engine** (Decima's in-game editor and debug interpreter; BotW's preview-over-running-game).
  - **Separate tools process talking to tools server/game over a network protocol** (Insomniac's HTTP/REST tools server with a browser UI).
  - **Native tools rewritten for scale around an immutable data model** (Insomniac 2019).
- The common goal is shortening the edit → see-in-game loop: hot reload, in-game preview and in-game painting.
- Immutable data with structural sharing (Insomniac) is the published route to cheap undo, thread-safe tools and clean source-control integration. For a C# editor this maps to immutable records with `with` expressions or persistent collections (my synthesis).
- Nintendo's approach of putting task/bug data *inside* the editor and placing error markers in-world is a low-tech, high-value idea for small teams.

### Gaps
- No primary public detail was found on Naughty Dog's world editor, Frostbite's FrostEd architecture or its live-edit/"hot reload to console" mechanism, Ubisoft's editors for Anvil/Dunia/Snowdrop, or Rockstar's tools.
- No primary source found on visual-scripting systems in these engines (beyond Naughty Dog's Scheme-based state scripts mentioned in search summaries) or on animation-tool architecture.

## 5. Data-driven design and version control for large teams

### Takeaway
Large teams make content data-driven through explicit data definition languages or formats (Naughty Dog's DC, Insomniac's JSON with auto-upgrades). Binary assets go in centralized version control with exclusive locks on unmergeable files. Perforce is the usual choice per vendor and third-party pages, and Insomniac's slides confirm Perforce integration, but no other named studio's VCS was confirmed. Tools add version upgrades, personal branches and builds that upload only changes.

### Cited Findings
- **Naughty Dog DC [primary slides] (search summary):** data definition in a Lisp dialect generates both binary data and C++ headers. The appeal cited is that Lisp is easy to parse and lets data definition and runtime code mix freely. Uncharted 2's state scripting was also based on PLT Scheme. — [Adventures in Data Compilation](https://www.slideshare.net/slideshow/adventures-in-data-compilation/6925182); [Uncharted 2 state-based scripting (slides)](https://www.slideshare.net/slideshow/statebased-scripting-in-uncharted-2-among-thieves/7093984)
- **Insomniac [primary slides]:** JSON asset format chosen for ease of editing, file-backed storage, automatic version upgrades for old asset versions, an NTFS file-change tracker, handling of edits made outside the tools, Perforce integration, simultaneous-edit handling, and personal asset branches. — [Acton 2012](https://www.slideshare.net/slideshow/rebooting-the-insomniac-tools-pax-dev12/14254544)
- **Insomniac 2019 [primary abstract]:** the immutable-data edit loop provides undo *and Perforce handling*. — [GDC Vault 1026080](https://gdcvault.com/play/1026080/Tools-for-Marvel-s-Spider)
- **Guerrilla [primary]:** David Marcelis's remit covers "source control, build systems, packaging, and tools". The Forbidden West redesign streams all content from a single server. — [Scaling Tools for Millions of Assets](https://www.guerrilla-games.com/read/scaling-tools-for-millions-of-assets-for-horizon-forbidden-west)
- **Nintendo [translation]:** builds upload only changed resources (difference table); executable and resource versions are matched; several ROMs are selectable for rollback; build errors are routed to specific people; and hardware smoke tests run on every build. — [CEDEC 2017 translation](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **Perforce exclusive checkout [vendor/secondary] (search summary; which claim comes from which link was not verified):** Perforce's model lets one person own a binary file at a time because binaries cannot be merged. Perforce claims to be used by "19/20 of the top AAA game development studios" (vendor claim). Git LFS locking is described as weaker. — [Anchorpoint: Git vs Perforce](https://anchorpoint.app/blog/git-vs-perforce-for-game-development); [Perforce: scalable version control for game development](https://www.perforce.com/fr/node/187); [Assembla: Lore vs Perforce](https://get.assembla.com/blog/lore-vs-perforce/)
- **Bitsquid on renames and merges [primary]:** a rename tool that patches references can break during distributed merges, a version-control hazard of path-based IDs. — [What Is In a Name?](https://bitsquid.blogspot.com/2014/06/what-is-in-name.html)

### Inferences
- Text-based, mergeable source formats (Bitsquid's JSON-like sources, Insomniac's JSON, Naughty Dog's DC) for *authored data*, plus locking for *binary DCC files*, is the recurring split. A JSON-level-file engine is already on the mergeable side for levels. The usual missing pieces are a schema/version field with automatic upgrade on load (Insomniac) and a reference-integrity check on rename (Bitsquid's Dependency Checker).
- Version control and build integration (Nintendo's difference tables and 5-minute ROMs; Insomniac's Perforce-aware edit loop) is treated as part of the tools, not a separate concern.

### Gaps
- **Frostbite data schemas:** Ludovic Chabant's GDC 2018 talk "A Tale of Three Data Schemas" is about how schema design solved production problems on Frostbite games, per a search listing. The page returned 404, so its content is unknown. — [Frostbite news (search listing)](https://frostbite.com/frostbite/news/a-tale-of-three-data-schemas)
- No primary source confirmed which VCS Insomniac, Guerrilla, Naughty Dog, Rockstar or Ubisoft use, beyond Insomniac's slides naming Perforce integration and Insomniac's 2019 abstract naming Perforce handling. Branching strategies (mainline vs. release branches, stream depots) of named first-party studios were not found in primary sources.
