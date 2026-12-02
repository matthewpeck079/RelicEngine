# Rendering architecture of first-party (in-house) game engines

Reading note: "read" below means the page itself was fetched and read. "Search summary; source not read" means the claim comes from a search-result summary of that URL, because the full document could not be fetched (both the Doom Eternal 2020 deck and the GPU-Driven Rendering 2015 deck were too large or unreadable as PDFs). Adrian Courrèges' frame studies are third-party reverse engineering (frame captures), not studio statements. SIGGRAPH "Advances" course pages are abstracts only.

## 1. How is a modern engine renderer layered (API abstraction, command layer, render/frame graph, scene renderer)?

### Takeaway
Frostbite's own GDC 2017 slides show the standard layering. At the bottom are platform graphics APIs (D3D11, D3D12, PS4's libGNM) behind a "RenderContext" immediate API. Above that sit feature modules (meshes, terrain, sky, shadows, GI, post and so on). At the top is a "WorldRenderer" that knows every view and pass. Between the top and the modules sits the FrameGraph: a per-frame graph of passes and resources that is set up, compiled (culled, lifetimes computed, memory aliased) and then executed. Bungie's Destiny renderer is the other well-documented example, and it adds a "jobified", multithreaded extraction and submission layer.

### Cited Findings
- **Frostbite layering (read):**
  - The WorldRenderer orchestrates all rendering, knows all views and passes, and allocates render targets and buffers.
  - Below it are the shading system and feature modules: Meshes, Terrain, Sky, Undergrowth, Particles, Decals, Reflections, PBR, Shadows, GI, post-processing, volumetric FX, HDR, and game-specific features.
  - At the bottom are the RenderContext and the GFX APIs, which the 2017 diagram lists as D3D11, D3D12 and libGNM, with Metal, GLES and Mantle in parentheses.
  - [FrameGraph slides, O'Donnell, GDC 2017](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)
- **FrameGraph phases (read):**
  - Setup: each pass declares every resource it reads, writes or creates, and external resources such as the TAA history and the backbuffer are imported.
  - Compile: unreferenced passes and resources are culled, lifetimes are computed, and physical memory is allocated greedily (acquired before first use, released after last use).
  - Execute: each pass's callback runs as immediate-mode code against the RenderContext.
  - The graph is rebuilt from scratch every frame, and passes are declared with C++ lambdas.
  - A Battlefield 4 frame is described as having a few hundred passes and resources.
  - [FrameGraph slides](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite); session abstract: [GDC Vault 1024612](https://gdcvault.com/play/1024612/FrameGraph-Extensible-Rendering-Architecture-in)
- **Transient memory aliasing numbers (read):**
  - At 720p, the non-aliased layout is 147 MB. Aliased, it is 80 MB on DX12 PC, 77 MB on PS4, and 76 MB on Xbox One (32 MB ESRAM plus 44 MB DRAM).
  - At 4K on DX12 PC, it drops from 1042 MB to 472 MB, which the slides state as 570 MB saved.
  - The backend differs by platform: physical aliasing, virtual-memory aliasing, object pools, or linear allocators.
  - [FrameGraph slides](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)
- **Async compute (read):** async compute is opt-in per pass with one builder call. The graph inserts a sync point at first use of the output on the other queue and extends resource lifetimes to that point. [FrameGraph slides](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)
- **Why Frostbite built it (read):**
  - The monolithic WorldRenderer had grown from 4k to 15k source lines, with single functions over 2k lines.
  - Moving to graph-based render modules cut it from 15K to 5K source lines.
  - [FrameGraph slides](https://www.slideshare.net/DICEStudio/framegraph-extensible-rendering-architecture-in-frostbite)
- **Influence on other engines (search summary):** The Machinery and Google's Filament both cite or implement the same frame-graph idea. [The Machinery blog archive](https://ruby0x1.github.io/machinery_blog_archive/post/high-level-rendering-using-render-graphs); [Filament FrameGraph notes](https://google.github.io/filament/notes/framegraph.html)
- **Destiny renderer (search summary; source not read):**
  - Bungie's GDC 2015 talk (Tatarchuk) covers how engine data flows from game simulation to the GPU, "renderer jobification", task- and data-parallel execution, and dynamic load balancing.
  - It targeted PS4, PS3, Xbox One and Xbox 360.
  - The 2013 SIGGRAPH talk lists a data-driven pipeline, a multithreading architecture and multi-platform support as goals.
  - [Tatarchuk GDC 2015 slides](https://advances.realtimerendering.com/destiny/gdc_2015/Tatarchuk_GDC_2015__Destiny_Renderer_web.pdf); [Tatarchuk SIGGRAPH 2013](https://advances.realtimerendering.com/s2013/Tatarchuk-Destiny-SIGGRAPH2013.pdf)
- **Real API in a shipped in-house engine (third-party capture, read):** DOOM 2016 (id Tech 6) streams virtual-texture tiles with `vkCmdCopyBufferToImage` at the start of the frame, showing that the engine sits directly on Vulkan. [Courrèges, DOOM 2016 graphics study](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)

### Inferences
- The FrameGraph slides list 54 named passes for Battlefield 4, and the 720p aliasing saving works out to about 67 MB. Both figures are the fetch tool's own count and arithmetic, not numbers stated in the slides.
- **Raylib today:** raylib (rlgl) is roughly the bottom layer: an immediate GL wrapper with no explicit resource lifetimes. The nearest cheap step towards a "first-party" structure is a small list of named passes, each declaring the render targets it reads and writes, run in order each frame. That gives culling of unused passes and render-target reuse without changing the API. Aliasing, async compute and barriers only matter on D3D12, Vulkan or console APIs, so they are not relevant on OpenGL.

### Gaps
- No primary source was read for a separate low-level "command list" layer (for example, Frostbite's command buffers, or sort keys as in Bitsquid). The FrameGraph slides do not describe command lists.
- The Destiny slide text was not read, only abstracts and summaries.

## 2. Material and shader systems: permutations, material graphs, shader compilation and caching, PSO caches

### Takeaway
This is the thinnest section. Sources agree that the core problem is the combinatorial growth of shader permutations: every on/off feature roughly doubles the count. The fixes are pruning, branching or uber-shaders, runtime or deferred compilation, and distributed compile farms. Bungie built a dedicated shader pipeline for Destiny. No primary in-house source on PSO caches or material graphs was read.

### Cited Findings
- **The permutation problem (search summary; source not read):**
  - Matt Pettineo's two-part blog describes permutations as compiling the same shader code N times with different options.
  - Each added feature doubles the permutation count, and "just use branching" misses much of the nuance.
  - Part 2 covers mitigation: pruning permutations that are redundant, invalid or never used; runtime compilation; and distributed compilation on idle machines.
  - The search returned a proxy mirror of [Part 1](https://backiee.wasmer.app/https_therealmjp_github_io/posts/shader-permutations-part1) and [Part 2](https://backiee.wasmer.app/https_therealmjp_github_io/posts/shader-permutations-part2). The canonical blog appears to be therealmjp.github.io, but it was not fetched.
- **Destiny's shader pipeline (search summary; source not read):** Bungie's GDC 2017 "Destiny Shader Pipeline" talk (Tatarchuk and Tchou) built on the multithreaded renderer and reused its job load-balancing. [Destiny Shader Pipeline page](https://advances.realtimerendering.com/destiny/gdc_2017/index.html)
- **Destiny particles as node graphs (abstract, read):**
  - Destiny 2 particle systems are node graphs whose parameters are expressions.
  - An expression-to-HLSL converter plus a bytecode interpreter runs on both CPU and GPU, giving sub-second iteration.
  - This is the closest "material graph to generated shader" example found from an in-house engine.
  - [SIGGRAPH 2017 Advances course page](https://advances.realtimerendering.com/s2017/index.html)
- **Shader LOD for performance scaling (abstract, read):** Call of Duty: Infinite Warfare uses a Forward+ renderer and adds shader and model LOD to scale performance linearly. [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **Bindless shading (search summary of a third-party breakdown, not read):** Doom Eternal uses a fully bindless pipeline, so all decal textures are bound at once and indexed dynamically in the shader. [Search summary referencing the SIGGRAPH 2020 deck and a frame breakdown](https://advances.realtimerendering.com/s2020/RenderingDoomEternal.pdf)
- **Unreal, for comparison only (search summary):** Unreal's forum knowledge-base article on shader permutations exists, but was not read. [Unreal forums](https://forums.unrealengine.com/t/knowledge-base-understanding-shader-permutations/264928)

### Inferences
- **Raylib today:** raylib shaders are loaded as GLSL at runtime and the driver compiles and caches them, so there are no PSOs. In a small engine, permutations can stay manageable by using a handful of `#define` variants (skinned or static, alpha-test or not, shadowed or not) built at load time. The heavy machinery (offline compile farms, PSO pre-warm caches) exists because D3D12, Vulkan and console APIs bake the full pipeline state into compiled objects.

### Gaps
- No primary in-house source was read on PSO caches or pre-warming, material graph editors (for example Frostbite's or Decima's), or shader compile and cache pipelines.
- The Pettineo and Destiny Shader Pipeline pages were not fetched.
- Shader and PSO counts for Doom Eternal or any other title were not found.

## 3. Scene management and visibility: culling, LOD/HLOD, instancing, draw submission, multithreaded recording

### Takeaway
Shipped in-house engines do several things.
- **GPU-driven submission:** they move culling to the GPU and submit with indirect or multi-draw calls. Examples are Assassin's Creed Unity and RedLynx (2015) and Alan Wake 2 with mesh shaders (2023).
- **Hierarchical-Z occlusion:** they add occlusion culling built from the previous frame's or a coarse depth buffer.
- **Middleware:** they also use middleware; DOOM 2016 used Umbra.
- **LOD:** LOD is computed on the GPU (GTA V) or generated automatically in tools (Breath of the Wild).

### Cited Findings
- **GPU-Driven Rendering Pipelines, SIGGRAPH 2015 (abstract, read):**
  - Assassin's Creed Unity batches by material instance rather than by mesh and combines this with mesh clustering for GPU culling.
  - It adds shadow occlusion culling and precomputed back-face culling.
  - RedLynx's clean-slate design uses async compute, indirect dispatch and multidraw, so that a handful of indirect draws render hundreds of thousands of unique objects at 60 fps on consoles. Virtual texturing is integral to the design.
  - [SIGGRAPH 2015 course page](https://advances.realtimerendering.com/s2015/index.html)
- **Same talk, deck details (search summary; source not read):**
  - The GPU writes cluster lists and draw arguments into a buffer consumed by indirect draws, so there is no CPU readback.
  - It also builds a depth hierarchy for occlusion; downsampling to 512x256 cost about 100 µs on PS4.
  - The closing list names virtual texturing, two-phase occlusion culling, virtual shadow mapping and bindless textures.
  - [Haar and Aaltonen deck (PDF)](https://advances.realtimerendering.com/s2015/aaltonenhaar_siggraph2015_combined_final_footer_220dpi.pdf)
- **DOOM 2016 visibility (third-party capture, read):**
  - Umbra (middleware) does most of the culling.
  - The engine adds GPU box occlusion queries against the depth buffer, reading results back in later frames to avoid stalls.
  - The depth pre-pass draws the weapon first, then static geometry, then dynamic geometry.
  - The frame used 1331 draw calls, 132 textures and 50 render targets, in under 16 ms.
  - [Courrèges DOOM study](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- **GTA V visibility and LOD (third-party capture, read):**
  - A compute shader decides per object whether to draw it and at which LOD; on PS3 this ran on the SPUs.
  - LOD transitions use a 2x2 checkerboard dither ("alpha stippling") that a post pass later smooths.
  - The frame has about 4,155 draw calls: about 1,900 in the G-buffer pass, drawn front to back for early-Z, and about 1,000 for the shadow cascades.
  - [Courrèges GTA V study](https://www.adriancourreges.com/blog/2015/11/02/gta-v-graphics-study/)
- **Doom Eternal (search summary; source not read):**
  - id Tech 7 moved light culling to the GPU with hybrid clustered and tile binning.
  - It uses compute-shader rasterization, with geometry decals capped at 1M per level, and geometry caches.
  - [Rendering the Hellscape of Doom Eternal, SIGGRAPH 2020](https://advances.realtimerendering.com/s2020/RenderingDoomEternal.pdf)
- **Alan Wake 2, Northlight (read):**
  - The engine has a new GPU-driven pipeline built on mesh shaders.
  - Occlusion culling reaches single-pixel precision, and everything in the scene can act as an occluder.
  - Meshlets (small groups of triangles extracted from a mesh) are culled as well as whole meshes.
  - Vegetation skinning runs entirely on the GPU, processing about 300,000 bones in Cauldron Lake every frame.
  - [Remedy, How Northlight makes Alan Wake 2 shine](https://remedygames.com/article/how-northlight-makes-alan-wake-2-shine)
- **Alan Wake 2 talks and interview (search summary):** an interview says the whole geometry pipeline was rewritten, from material definition through culling and triangle rasterization. Erik Jansson's Digital Dragons 2024 talk covers GPU-driven rendering with mesh shaders. [Wccftech interview](https://wccftech.com/alan-wake-2-dev-talks-integration-of-mesh-shaders-dlss-3-5-explains-work-graphs-importance-in-future-games/); [Remedy GDC 2024 talks](https://remedygames.com/article/explore-remedys-gdc2024-talks-on-creating-alan-wake-2)
- **Tiled and clustered culling (abstract, read):** Infinity Ward's "Improved Culling for Tiled and Clustered Rendering" (Drobot) introduces Z-binning and conservative proxy culling. [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **Breath of the Wild LOD (fan translation, read):** Nintendo automated LOD creation, anticipating spec changes and retakes, and automated validation of model and texture sizes. [Fan translation of CEDEC 2017 talks (gist)](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **God of War (abstract, read):** God of War uses card clusters as LOD and shadow proxies for vegetation. [SIGGRAPH 2019 course page](https://advances.realtimerendering.com/s2019/)
- **Multithreaded submission:** Destiny's jobified renderer is described in Section 1 (search summary).

### Inferences
- In-house engines mix their own GPU culling with middleware (Umbra in id Tech 6), so "in-house" does not mean everything is written in-house.
- The 2015 to 2023 trend runs from CPU per-object draws to GPU-culled clusters in indirect draws, and then to meshlets in mesh shaders.
- **Raylib today:** the cheap steps are CPU frustum culling against bounding boxes, sorting opaque draws front to back, instancing repeated meshes (`DrawMeshInstanced`), and distance-based LOD swaps (possibly with dither fades, as GTA V does). Multi-draw-indirect and GPU culling require going below raylib to raw GL 4.3+ (rlgl exposes some of this). Mesh shaders are not available through raylib.

### Gaps
- HLOD (merged proxy meshes for distant clusters) in a specific shipped in-house engine was not sourced. God of War's card clusters are the only related example found.
- Assassin's Creed Unity cluster sizes and speedups were not readable from the deck.
- Software occlusion culling (for example Frostbite's or Killzone's CPU rasterizer) was not sourced.

## 4. Lighting: deferred vs forward(+)/clustered, shadows, global illumination in shipped in-house engines

### Takeaway
- **Deferred vs forward:** both shipped at the top end.
  - GTA V (RAGE) is classic deferred, with a five-target G-buffer.
  - id Tech 6 and 7 (DOOM 2016, Doom Eternal) and CoD: Infinite Warfare use clustered or Forward+ forward rendering. They often write a thin set of extra G-buffer outputs (normals, specular) for screen-space effects.
- **Shadows:** cascaded maps for the sun (4 cascades in GTA V) and a cached shadow atlas for local lights (DOOM 2016).
- **Global illumination:** ranges from baked probes and lightmaps (CoD: IW) to world-space voxel or volume GI (Quantum Break), sky irradiance probe grids (RDR2), and ray-traced lighting (Alan Wake 2).

### Cited Findings
- **GTA V (third-party capture, read):**
  - Deferred rendering, with a G-buffer of RGBA8 diffuse, normal, specular and irradiance targets plus depth-stencil (reversed or log Z), and 16-bit float HDR.
  - The sun uses 4 cascaded shadow maps packed into one 1024x4096 texture.
  - The environment cubemap is re-rendered every frame (six 128x128 faces) and converted to a dual-paraboloid map.
  - [Courrèges GTA V](https://www.adriancourreges.com/blog/2015/11/02/gta-v-graphics-study/)
- **DOOM 2016 (third-party capture, read):**
  - Clustered forward rendering with a 16x8 screen grid and 24 logarithmic depth slices, giving 3072 clusters. Each cluster holds up to 256 lights, 256 decals and 256 cubemaps.
  - The opaque pass also writes normals and specular to extra targets (MRT), making it a forward/deferred hybrid.
  - Shadows use an 8k x 8k atlas, and most maps are reused from earlier frames unless something moved.
  - Reflections combine SSR with a fallback to 128x128 static cubemaps; SSAO runs at half resolution.
  - [Courrèges DOOM](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- **Doom Eternal (search summary; source not read):** id Tech 7 is fully forward rendered, using hybrid clustered and tile binning on the GPU. [SIGGRAPH 2020 deck](https://advances.realtimerendering.com/s2020/RenderingDoomEternal.pdf)
- **CoD: Infinite Warfare (abstracts, read):**
  - A Forward+ renderer.
  - Precomputed indirect lighting with a light grid for dynamic objects, automatic probe placement, and spherical harmonics de-ringing, targeting 60 Hz.
  - [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **Decima (abstract, read):**
  - Horizon Zero Dawn and Death Stranding approximate spherical area lights by bending a point light's light vector.
  - They add physically based atmospheric scattering with height fog.
  - [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **Red Dead Redemption 2 (abstract, read):**
  - Rockstar's integrated atmosphere covers clouds, fog and volumetrics, plus an ambient model that approximates indirect light from the sky.
  - Scattering and transmittance come from voxelization and raymarching, shared across the main view, reflection maps and a sky irradiance probe grid.
  - The course page does not name the engine, so the "RAGE" attribution does not come from this source.
  - [SIGGRAPH 2019 course page](https://advances.realtimerendering.com/s2019/)
- **Frostbite volumetrics (abstract, read):** a physically based extinction volume unifies particles, fog and volumetric shadows (Hillaire, 2015). [SIGGRAPH 2015 course page](https://advances.realtimerendering.com/s2015/index.html)
- **Quantum Break, Northlight (abstract, read):** a voxel tree drives world-space GI and automatic specular probes, with screen-space AO, reflections and indirect light for small scales. [SIGGRAPH 2015 course page](https://advances.realtimerendering.com/s2015/index.html)
- **Quantum Break, possible conflict (search summary):** a search summary of Remedy's 2015 course notes says voxel cone tracing was rejected as too costly in favour of "global illumination volumes". This may conflict with the "voxel tree" wording in the abstract, or the two may describe the same precomputed volume structure; unresolved. [Remedy course notes](https://www.advances.realtimerendering.com/s2015/SIGGRAPH_2015_Remedy_Notes.pdf)
- **Alan Wake 2, Northlight (read):**
  - Fully ray-traced direct lighting, with improved denoising and indirect lighting developed with Nvidia, described as more robust than Control.
  - PC options include path-traced indirect lighting.
  - Transparency is rendered at three resolutions with moment-based order-independent transparency (MBOIT).
  - [Remedy article](https://remedygames.com/article/how-northlight-makes-alan-wake-2-shine)
- **Breath of the Wild (forum post only):** a ResetEra post claims BotW collects colour through light probes placed in the environment. This is an informal claim, not from Nintendo. [ResetEra thread](https://www.resetera.com/threads/zelda-breath-of-the-wild-the-technical-analysis.8197)

### Inferences
- The forward vs deferred choice is not settled. Forward and clustered rendering won where MSAA, varied materials or decals mattered (id Tech), and deferred where many cheap lights and a uniform material model mattered (RAGE). Most modern forward renderers still emit a small G-buffer for SSR and SSAO.
- **Raylib today:** the existing setup (one shadow map plus forward shading) is the "forward" family. Three cheap upgrades follow the shipped examples:
  - Cascades for the sun: several shadow maps or an atlas.
  - Caching shadow maps for static local lights, as DOOM does.
  - Baked or probe-based ambient lighting instead of flat ambient.
- A clustered light list needs SSBOs or textures (GL 4.3), which is reachable through rlgl.

### Gaps
- **No sources read for:**
  - Control's GI. Remedy's GDC 2018 Northlight talk (Aalto) was found only as a pointer: [Game Developer](https://gamedeveloper.com/programming/video-inside-the-graphics-tech-of-remedy-s-northlight-engine).
  - Decima's GI or lighting pipeline.
  - Frostbite GI (for example Enlighten or later).
  - Virtual shadow maps in any shipped in-house engine. The only mention is the "virtual shadow mapping" future-topic line in the 2015 deck summary; Unreal 5's VSMs are a comparison only and were not sourced.
- The Doom Eternal shadow approach was not read.

## 5. Texture and geometry streaming, virtual texturing, mesh shaders and meshlets

### Takeaway
- id Tech 5 (RAGE) introduced the "MegaTexture" virtual texture: a 128k x 128k virtual space backed by a physical tile cache.
- id Tech 6 kept it, with a 16k x 8k physical cache of 128x128 tiles fed by a low-resolution GPU feedback buffer.
- RedLynx built virtual texturing into its GPU-driven pipeline.
- Geometry granularity moved to clusters, then meshlets in mesh shaders (Alan Wake 2).

### Cited Findings
- **id Tech 5 (search summary of the slides):**
  - Virtual textures are described as key to id Tech 5, at a scale of 128k x 128k texels (1024 pages per side).
  - The pipeline is compute-heavy with dependent stages, which pushed the engine into parallel jobs; the slides credit the Cell processor with forcing this.
  - [van Waveren, id Tech 5 Challenges, SIGGRAPH 2009](https://www.quaddicted.com/webarchive/mrelusive.com_20170131/publications/presentations/2009_siggraph/05-JP_id_Tech_5_Challenges.pdf)
- **Later virtual texturing papers (search summary):** software implementation problems are covered in [van Waveren, Software Virtual Textures (2012)](https://www.quaddicted.com/webarchive/mrelusive.com_20170131/publications/papers/Software-Virtual-Textures.pdf), and hardware VT with trilinear and anisotropic filtering in [the SIGGRAPH 2013 course](https://www.quaddicted.com/webarchive/mrelusive.com_20170131/publications/presentations/2013_siggraph/hq_sw_hw_vts_12.pdf).
- **DOOM 2016 (third-party capture, read):**
  - The physical virtual-texture cache is 16k x 8k, split into 128x128 tiles, with a few tiles uploaded at the start of each frame.
  - The opaque pass writes a 160x120 feedback buffer that tells the streamer which pages are needed.
  - [Courrèges DOOM](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- **RedLynx (abstract, read):** virtual texturing is an integral part of the GPU-driven pipeline. [SIGGRAPH 2015 course page](https://advances.realtimerendering.com/s2015/index.html)
- **Alan Wake 2 (read):** meshlet culling and occlusion in mesh shaders, as covered in Section 3. [Remedy article](https://remedygames.com/article/how-northlight-makes-alan-wake-2-shine)
- **Alan Wake 2 hardware requirement (search summary):** the game requires mesh-shader-capable GPUs, excluding most older GPUs. [Tom's Hardware](https://www.tomshardware.com/news/alan-wake-2-requires-mesh-shaders-excluding-most-older-gpus)
- **NVIDIA mesh shading (abstract, read):** mesh shading replaces the traditional geometry stages with thread-group cooperative execution and adds amplification and work spawning. [SIGGRAPH 2019 course page](https://advances.realtimerendering.com/s2019/)

### Inferences
- Virtual texturing pays off for unique, non-tiled texturing of huge worlds. For a story game built from reusable PS1-style assets, plain texture streaming by level or area, or none at all, is the realistic path on raylib.
- Mesh shaders are not reachable through raylib or core OpenGL.

### Gaps
- Decima's streaming (Horizon Zero Dawn, Death Stranding), RAGE streaming in GTA V or RDR2, and Frostbite texture streaming were not sourced. Overlap with the assets and streaming researcher is likely.
- id Tech 7's move away from MegaTexture is widely reported but was not sourced here.

## 6. Post-processing, temporal anti-aliasing and upscaling, HDR output

### Takeaway
A typical in-house post chain, seen in both DOOM 2016 and GTA V captures, runs:
1. Velocity buffer, then TAA (or FXAA) and motion blur.
2. Luminance reduction for auto-exposure.
3. Bright-pass bloom pyramid.
4. One combined final shader: distortion, bloom, vignette, filmic tonemap (both games use Hable's Uncharted 2 curve), colour grading LUT.
5. UI composite and film grain.

Temporal techniques extend into upscaling (CoD: IW dynamic temporal upsampling, Decima checkerboard 4K on PS4 Pro). HDR display output forced Frostbite to rebuild its grading pipeline.

### Cited Findings
- **DOOM 2016 post order (third-party capture, read):**
  - Velocity is written only for dynamic objects; static velocity is derived from depth and camera motion.
  - TAA plus motion blur, with the projection shifted half a pixel every other frame.
  - Luminance is halved down to 2x2.
  - Bloom is built at quarter resolution.
  - One final shader handles heat distortion, bloom, vignette and dirt, the Uncharted 2 tonemap and colour grading.
  - The UI is drawn to a separate LDR target in about 120 unbatched draw calls and composited, then film grain is added.
  - [Courrèges DOOM](https://www.adriancourreges.com/blog/2016/09/09/doom-2016-graphics-study/)
- **GTA V post (third-party capture, read):**
  - Uses the Hable filmic tonemap and compute-shader average luminance, with eye adaptation over frames (dark-to-bright adapts faster).
  - Bloom goes down to 1/16 resolution and back up to half resolution.
  - FXAA, then a lens-distortion and chromatic aberration pass.
  - [Courrèges GTA V](https://www.adriancourreges.com/blog/2015/11/02/gta-v-graphics-study/)
- **Decima (abstract, read):** a 2-frame TAA targeting 1080p, and optimized 2160p checkerboard rendering on PS4 Pro with a "tangram" resolve. [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **CoD: IW Dynamic TAA (abstract, read):** temporal upsampling that, under load, lowers AA quality rather than resolution. It reconstructs subpixel detail, and a single-sample resampler matches bicubic quality. [SIGGRAPH 2017 course page](https://advances.realtimerendering.com/s2017/index.html)
- **Frostbite HDR output (search summary of the slides and abstract):**
  - Frostbite's legacy pipeline graded with a 3D LUT built offline and was hard-coded to SDR.
  - The rebuild moved render targets and grades to 10-bit, with a clean-sheet LUT-based grading approach supporting both HDR and SDR output.
  - [EA Frostbite page](https://www.ea.com/news/high-dynamic-range-color-grading-and-display-in-frostbite); [GDC Vault](https://gdcvault.com/play/1024253/High-Dynamic-Range-Color-Grading); [slides](https://www.slideshare.net/DICEStudio/high-dynamic-range-color-grading-and-display-in-frostbite)
- **Alan Wake 2 (read):** adding HDR meant a new approach to tonemapping. The game ships DLSS Frame Generation and Ray Reconstruction on PC. [Remedy article](https://remedygames.com/article/how-northlight-makes-alan-wake-2-shine)
- **Breath of the Wild resolution (search summary of secondary coverage of Digital Foundry):** BotW on Switch uses dynamic resolution to hold its frame rate. [Nintendo Life](https://www.nintendolife.com/news/2017/03/zelda_breath_of_the_wild_uses_dynamic_resolution_scaling_to_maintain_performance)

### Inferences
- **Raylib today:** the existing post chain maps directly onto this order. The things it most likely lacks relative to shipped engines are:
  - A velocity buffer.
  - A history buffer for TAA.
  - Auto-exposure from a luminance reduction.
  - A filmic tonemap plus LUT grade merged into one final pass.
- A pixelated PS1 look may intentionally skip TAA.

### Gaps
- No primary source was read on Decima's TAA implementation, beyond the abstract.
- Nothing was read on in-house temporal upscalers newer than 2017, for example PlayStation Spectral Super Resolution or id Tech 7's TAA upscaler.

## 7. Nintendo's in-house engines (Breath of the Wild, Tears of the Kingdom) on constrained hardware

### Takeaway
Primary rendering information is very thin. Nintendo's CEDEC 2017 talks on BotW (eight sessions) are mostly covered as design, tools and project management talks in English sources. What is verifiable:
- 30 fps with dynamic resolution: 900p docked and 720p handheld at launch, dropping to 810p and 648p in heavy scenes.
- Automated LOD generation and asset-size validation.
- A heavy reliance on art direction and tooling rather than renderer features.

No source read confirms BotW is deferred.

### Cited Findings
- **Resolution and frame rate (secondary coverage of Digital Foundry):**
  - Launch hands-on: 720p with a locked 30 fps handheld, and 900p at 30 fps docked.
  - Later analysis: the game switches between 648p/720p (Wii U and Switch handheld) and 810p/900p (docked) to hold the frame rate.
  - Switch 1 docked dynamic resolution targeted 1600x900, and the Switch 2 Editions raise that to a 2560x1440 maximum at a stable 60 fps.
  - [Search summary; Gamingbolt](https://gamingbolt.com/the-legend-of-zelda-breath-of-the-wild-runs-at-900p-720p-in-portable-mode-report); [Nintendo Everything](https://nintendoeverything.com/zelda-breath-of-the-wild-uses-dynamic-resolution-scaling/); [Nintendo Life on Switch 2](https://www.nintendolife.com/news/2025/07/zelda-botw-and-totk-are-transformative-on-switch-2-says-digital-foundry)
- **Switch 2 changes (search summary of secondary coverage):** the Switch 2 versions show thicker ambient occlusion and denser foliage. A Nintendo executive was reported as saying foliage could finally be fully rendered. [Nintendo Everything](https://nintendoeverything.com/zelda-breath-of-the-wild-and-tears-of-the-kingdom-nintendo-switch-2-frame-rate-resolution/); [GamesRadar](https://www.gamesradar.com/games/open-world/nintendo-exec-says-switch-2-runs-zelda-breath-of-the-wild-so-much-better-even-he-was-shocked-all-this-foliage-is-finally-being-able-to-get-rendered)
- **CEDEC 2017 tooling (fan translation, read):**
  - LOD creation was automated, and model and texture sizes were validated automatically.
  - Physics data was checked before reaching the ROM (Havok).
  - The world map textures were generated procedurally overnight: 120 sections, 4 zoom levels.
  - ROM builds ran about every 5 minutes, with on-hardware smoke tests.
  - [Gist](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **CEDEC 2017 lineup (search summary):** CEDEC 2017 had eight BotW sessions, including graphics. The original Japanese coverage on Game Watch and 4Gamer was not read. [Kotaku](https://kotaku.com/breath-of-the-wilds-biggest-design-secret-lots-of-tria-1819113140); [Game Watch](https://game.watch.impress.co.jp/docs/news/1078888.html)
- **Lighting (forum post only):** ResetEra claims light probes gather surface colour for indirect lighting. This is unverified. [ResetEra](https://www.resetera.com/threads/zelda-breath-of-the-wild-the-technical-analysis.8197)

### Inferences
- The verifiable Nintendo strategy for weak hardware is:
  - A 30 fps target.
  - Dynamic resolution with a small set of fixed steps.
  - Stylised art that tolerates low resolution and simple materials.
  - Automated LOD and asset budgets enforced by tools.
- This aligns well with a PS1-style raylib project, where art direction carries the look rather than renderer features.

### Gaps
- No Nintendo primary source was found on:
  - BotW or TotK renderer structure (deferred vs forward, G-buffer, shadow technique, GI or probes, foliage rendering).
  - Tears of the Kingdom-specific rendering (Ultrahand object rendering, sky islands, depths lighting).
- The CEDEC 2017 graphics session coverage in Japanese (Game Watch, 4Gamer) was not read.
- The Digital Foundry originals on Eurogamer were not read directly.
