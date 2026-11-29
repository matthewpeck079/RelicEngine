# Rendering performance for a Raylib-cs (raylib 5.x, GL 3.3 core) engine that is CPU-bound by immediate-mode draws

Source note: raylib source was read from the `master` branch on GitHub (rlgl.h, rmodels.c, rcore.c), not from a 5.x release tag. Names and behaviour may differ slightly from the Raylib-cs version this project uses (see the Gaps sections).

## 1. How rlgl immediate-mode batching works, and what forces a flush

### Takeaway
rlgl collects every DrawCube, DrawCylinder, DrawSphere and rlBegin/rlVertex call into one CPU vertex buffer of 8,192 quads (32,768 vertices) with up to 256 draw entries. It re-uploads the used part with glBufferSubData and draws it at every flush. Flushes happen when the buffer is full, when the shader or blend mode changes, and at every BeginMode3D, EndMode3D, BeginTextureMode, EndTextureMode, BeginScissorMode and EndDrawing. Because the geometry is rebuilt and transformed on the CPU every frame, and again for the shadow pass, the "batching" still costs CPU time in proportion to the vertex count.

### Cited Findings
- Defaults for GL 1.1 and 3.3: `RL_DEFAULT_BATCH_BUFFER_ELEMENTS = 8192` ("max quads per batch"; 2048 on ES2), `RL_DEFAULT_BATCH_BUFFERS = 1`, `RL_DEFAULT_BATCH_DRAWCALLS = 256`, `RL_DEFAULT_BATCH_MAX_TEXTURE_UNITS = 4` — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- `rlCheckRenderBatchLimit(vCount)` flushes with `rlDrawRenderBatch` when the vertex counter plus vCount would reach capacity (elements × 4). It saves the last draw entry's mode and texture, flushes, restores them, and returns true if it flushed. `rlVertex3f` calls it near the limit — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- `rlBegin` with the same mode as the current draw entry does not create a new draw entry. Changing mode (for example RL_LINES to RL_TRIANGLES) adds alignment vertices and a new draw entry. `rlSetTexture(id)` with a different texture also starts a new entry. When `drawCounter >= RL_DEFAULT_BATCH_DRAWCALLS` (256), the batch is flushed — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- CPU transforms: after `rlPushMatrix`, `rlTranslatef`, `rlRotatef` and `rlScalef` set `transformRequired`. `rlVertex3f` and `rlNormal3f` then multiply every vertex and normal by the matrix on the CPU. The matrix stack depth is `RL_MAX_MATRIX_STACK_SIZE` = 32 — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- `rlDrawRenderBatch` runs only if there are vertices. It uploads the used parts of the position, texcoord, normal and colour buffers with `glBufferSubData` on every flush, calls `glUseProgram(currentShaderId)` (default or custom shader), uploads MVP once per eye, then loops over draw entries, binding each entry's texture and issuing one `glDrawArrays` (lines and triangles) or `glDrawElements` (quads) per entry — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- What flushes:
  - `rlSetShader` flushes only when the shader id changes ("if (RLGL.State.currentShaderId != id)" then `rlDrawRenderBatch`).
  - `rlSetBlendMode` flushes only when the mode changes or a custom blend mode is modified.
  - `rlSetRenderBatchActive` flushes.
  - `rlEnableDepthMask`, `rlDisableDepthTest`, `rlEnableBackfaceCulling`, `rlSetCullFace`, `rlEnableScissorTest` and `rlSetLineWidth` are plain GL state calls and do **not** flush.
  - `rlSetUniform` and `rlSetUniformSampler` do not flush.
  - Source: [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- `BeginMode3D`, `EndMode3D`, `BeginTextureMode`, `EndTextureMode`, `BeginScissorMode` and `EndDrawing` each call `rlDrawRenderBatchActive()`. `BeginShaderMode`, `EndShaderMode` and `BeginBlendMode` only call `rlSetShader` or `rlSetBlendMode`, which flush only on a change — [rcore.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rcore.c)
- `rlLoadVertexBuffer(..., dynamic)` uses `GL_DYNAMIC_DRAW` when dynamic is true and `GL_STATIC_DRAW` otherwise — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- Vertex counts per primitive in rmodels.c — [rmodels.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rmodels.c):
  - `DrawCube` uses push/translate and `RL_TRIANGLES` with 36 vertices: 6 faces × 6 vertices, each with a normal.
  - `DrawCylinder` uses 6 vertices per side for the body, 3 per side for the top cap and 3 per side for the base.
  - `DrawCylinderEx` builds a basis from the axis and emits up to 12 vertices per side, including the caps.
  - `DrawSphereEx` draws a unit sphere scaled with `rlScalef(radius…)`, 6 vertices per ring×slice cell. `DrawSphere` (16×16) is 1,536 vertices per call.

### Inferences
- Arithmetic for this scene (reasoning, not measured):
  - 900 boxes × 36 vertices is about 32,400 vertices, which is roughly one full 32,768-vertex batch.
  - Every DrawSphere at default detail adds 1,536 vertices. A DrawCylinderEx with, say, 8 sides adds about 96.
  - 800 decor items made of rope chains (cylinder plus sphere per link) can therefore easily reach hundreds of thousands of vertices. That means many batch-full flushes, and every vertex is generated, CPU-transformed (because of the push matrix inside each primitive), written to a CPU array and re-uploaded.
  - The shadow pass repeats all of that work, so the cost doubles.
  - The rope spheres are probably the largest single item. Lowering their rings and slices (DrawSphereEx(pos, r, 4, 6)) or replacing the link spheres with nothing, or with a capsule end on the cylinder, is a quick win before any baking.
- Soft patches built with `rlBegin` and `rlVertex3f`/`rlColor`/`rlTexCoord` from C# cost one P/Invoke call **per vertex attribute**, which is costly in managed code. Baking them into a Mesh once removes all of that.
- Profiler attribution caveat: because EndTextureMode, EndMode3D and EndDrawing flush, the GPU submission of the immediate geometry is charged to whichever profiler section contains the flush. Part of "draw: before the world (shadow map)" may be the EndTextureMode flush of everything queued in the shadow pass, and part of "draw: decor" may land in the next section. Add an explicit `Rlgl.DrawRenderBatchActive()` at the end of each profiled section so the numbers are honest.
- Depth mask and cull changes do not flush, so GL state set in the middle of a batch takes effect at flush time for **all** queued geometry. Call `Rlgl.DrawRenderBatchActive()` before changing that state, or the state change will apply to the wrong geometry. This is easy to get wrong when adding no-depth-write decor.
- To keep geometry in one batch: group draws by shader and blend mode, avoid alternating textures (each texture change is a new draw entry), and keep one `rlBegin` mode. The 256-entry cap and the 32k-vertex cap still force flushes in a dense scene. `rlLoadRenderBatch(numBuffers, bufferElements)` plus `rlSetRenderBatchActive` can create a larger batch. That reduces the number of flushes but not the per-vertex CPU work, which is the real cost.

### Gaps
- Whether `DrawMesh` and `DrawMeshInstanced` flush the immediate batch first (they call `rlEnableShader` directly rather than `rlSetShader`) was not confirmed from source. Mixing them with immediate draws could therefore cause draw-order or state surprises. Check by reading `rlEnableShader` in the project's raylib version.
- No benchmark was found for the per-vertex CPU cost of rlgl immediate mode, or for the P/Invoke cost per `rlVertex3f` from C#.
- The source was raylib master. Check the batch defaults and flush rules against the raylib version bundled with the Raylib-cs package in `RelicEngine.csproj`.

## 2. Baking static immediate-mode geometry into meshes, and instancing

### Takeaway
Static boxes, cylinders and soft patches should be generated **once** into Mesh objects, merged per material and per spatial chunk, uploaded with `UploadMesh(ref mesh, false)` and drawn with one `DrawMesh` per chunk and material. That replaces tens of thousands of CPU-generated vertices per pass with a handful of GPU draws. raylib's `DrawMeshInstanced` creates and deletes a VBO on every call, so for the 2,700 foliage instances a persistent instance buffer is better.

### Cited Findings
- `DrawMesh` (GL 3.3 path) does all of the following on every call — [rmodels.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rmodels.c):
  - enables the shader;
  - uploads the diffuse and specular colours and the view and projection matrices;
  - computes `matModel = transform × rlGetMatrixTransform()` and the normal matrix `MatrixTranspose(MatrixInvert(matModel))` on the CPU;
  - binds each texture map;
  - binds the VAO, uploads MVP and draws with `rlDrawVertexArrayElements` or `rlDrawVertexArray`;
  - unbinds everything and restores the matrices.
- `DrawMeshInstanced` uploads the same uniforms, then `RL_CALLOC`s a temporary float16 array and fills it with `MatrixToFloatV` per instance. It then calls `rlLoadVertexBuffer(instanceTransform, instances*sizeof(float16), false)`, which creates a **new VBO on every call**. It sets 4 vec4 attributes at `SHADER_LOC_VERTEX_INSTANCETRANSFORM + i` with divisor 1, draws with `rlDrawVertexArrayElementsInstanced`, then calls `rlUnloadVertexBuffer` and frees the array — [rmodels.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rmodels.c)
- `UploadMesh(Mesh *mesh, bool dynamic)` passes `dynamic` to each `rlLoadVertexBuffer` (GL_DYNAMIC_DRAW vs GL_STATIC_DRAW). `LoadModel` uses `UploadMesh(..., false)`. `UpdateMeshBuffer(mesh, index, data, size, offset)` calls `rlUpdateVertexBuffer(mesh.vboId[index], ...)` to rewrite part of an existing buffer — [rmodels.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rmodels.c); [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- raysan5's instancing example uses the following setup — [shaders_mesh_instancing.c](https://raw.githubusercontent.com/raysan5/raylib/master/examples/shaders/shaders_mesh_instancing.c):
  - `MAX_INSTANCES 10000`, with a Matrix array of transforms;
  - the shader `glsl330/lighting_instancing.vs` plus `lighting.fs`, with `SHADER_LOC_MATRIX_MVP` set from `GetShaderLocation(shader, "mvp")`;
  - a material from `LoadMaterialDefault()` with its `.shader` replaced;
  - the call `DrawMeshInstanced(mesh, matInstances, transforms, MAX_INSTANCES)`.
- Anecdote: a raylib user who called raylib "slow" fixed it by building one terrain mesh and drawing it with a single `DrawMesh` instead of many separate draws — [Hack Club devlog](https://stardance.hackclub.com/projects/21719/devlogs/14758)
- General engine advice: merge only meshes that share a material, sort by material first; merging loses per-object frustum culling ("if 1 fence is in view, all the fences are sent"); below about 500 draw calls the draw count is probably not the bottleneck — [Babylon.js forum](https://forum.babylonjs.com/t/does-combining-meshes-and-reducing-draw-calls-always-improve-performance/58330); [Babylon.js forum](https://forum.babylonjs.com/t/different-meshes-that-share-the-same-material-batching-drawcalls/25432)

### Inferences
- Recipe for this engine:
  1. At level load, walk the static level boxes and decor and append their triangles (positions, normals, texcoords, colours as vertex colours) into a C# `List`/array per (material/shader, grid chunk of about 16–32 m).
  2. Fill a `Mesh` struct, call `Raylib.UploadMesh(ref mesh, false)`, and draw each chunk with `DrawMesh(mesh, material, Matrix4x4.Identity)` after a chunk-AABB frustum test.
  3. Keep the number of chunks in the low hundreds or fewer. At that point the per-DrawMesh uniform overhead is negligible.
  4. Ropes that sway need `UploadMesh(…, true)` plus `UpdateMeshBuffer`, or a vertex shader that bends a static mesh. Static ropes bake like everything else.
- Use the same baked chunk meshes in the shadow pass with a depth-only shader. One VAO serves both passes.
- About 100 tree and rock `DrawModel` calls cost about 100 × (MatrixInvert + uniform uploads + binds) per pass. That is tolerable, but grouping identical models into instanced draws is cheaper.
- Persistent instancing for foliage instead of `DrawMeshInstanced`, which creates and deletes a VBO every call:
  1. Create one VBO with `Rlgl.LoadVertexBuffer(ptr, bytes, true)` at startup.
  2. Bind it to the mesh VAO with `Rlgl.EnableVertexArray(mesh.VaoId)`, `Rlgl.EnableVertexBuffer(vbo)`, and for each of the four columns `Rlgl.SetVertexAttribute(loc+i, 4, RL_FLOAT, false, 64, i*16)`, `Rlgl.EnableVertexAttribute(loc+i)` and `Rlgl.SetVertexAttributeDivisor(loc+i, 1)`.
  3. Each frame, if anything moved, call `Rlgl.UpdateVertexBuffer`, then `Rlgl.DrawVertexArrayElementsInstanced(0, triCount*3, null, count)` with the shader and uniforms set manually.
  4. For static foliage the buffer is written once and never re-uploaded. This removes 2,700 × 64 bytes of matrix conversion, a VBO allocation and a VBO free on every pass, including the shadow pass.

### Gaps
- No source gave a measured speedup (ms) for converting raylib immediate primitives to baked meshes. The project's own `--profile` before/after run is the only reliable number.
- Constant name: raylib master uses `SHADER_LOC_VERTEX_INSTANCETRANSFORM`; the task text used `SHADER_LOC_VERTEX_INSTANCE_TX`. Check which name the project's Raylib-cs version uses (`ShaderLocationIndex` enum).
- The summary of the instancing example did not show the `instanceTransform` attribute lookup (`GetShaderLocationAttrib(shader, "instanceTransform")`). That is probably a summarization miss rather than a fact; read the file directly before relying on either version.

## 3. Shadow-map optimisations

### Takeaway
Treat static casters separately from dynamic ones. Render the static casters into a cached shadow map only when the light moves or the cascade origin moves past a threshold, scroll it when possible, and each frame composite only the few dynamic casters (player, enemies, swaying foliage) on top. Large engines report order-of-magnitude savings. Spread cascade updates across frames on staggered schedules rather than skipping whole frames, because skipping frames causes uneven frame times.

### Cited Findings
- Insomniac's "CSM Scrolling" (SIGGRAPH 2012) keeps static geometry in a cached shadow map, shifts it when the camera moves and renders only the newly exposed edges. It builds on Al Hastings' CSM caching and reports skipping about 70% of static geometry — [Acton, CSM Scrolling, SIGGRAPH 2012](https://advances.realtimerendering.com/s2012/insomniac/Acton-CSM_Scrolling(Siggraph2012).pdf)
- Unreal's CSM caching scrolls the cached static cascade until an overlap threshold is reached, then redraws the cached cascade entirely — [Unreal forum: CSM caching and culling](https://forums.unrealengine.com/t/csm-caching-and-objects-culling-questions/2684008)
- UE 4.26 docs report that Cached Shadow Maps took "Shadow Depths" for three shadow-casting **point lights** from 14.89 ms to 0.9 ms. This is a point-light figure, not directional CSM — [UE 4.26 Dynamic Lights](https://docs.unrealengine.com/4.26/BuildingWorlds/LightingAndShadows/LightMobility/DynamicLights)
- Unity HDRP's mixed cached mode renders static casters only on an explicit update request, while dynamic casters are rendered into their shadow maps every frame — [Unity Graphics PR 1559](https://github.com/Unity-Technologies/Graphics/pull/1559)
- CryEngine has "Cached Shadows" cascades that work well for static objects, but dynamic objects in them do not update when they move — [CryEngine 3 Cached Shadows](https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/21267738) (page body was not readable through the fetch tool; this claim comes via search summary)
- A forum discussion warns that updating shadows every other frame "would likely result in unstable framerate", because alternate frames become much more expensive — [Unreal forum: prevent shadow maps rendering every frame](https://forums.unrealengine.com/t/how-to-prevent-shadow-maps-from-rendering-every-frame/623326)
- Research on culling shadow casters that cannot affect visible receivers — [Bittner et al. 2011, Shadow Caster Culling](https://cg.tuwien.ac.at/research/publications/2011/bittner-2011-scc)

### Inferences
- Plan for this engine with one sun and a fixed or slow time of day:
  - **Static cache.** Render all static casters (baked chunk meshes, trees, rocks) into a static depth texture only when the sun direction changes by more than a small angle, or when the shadow ortho box centre moves more than N texels. Snap the centre to texel increments to avoid shimmer.
  - **Per-frame composite.** Each frame:
    1. Copy the static depth into the working shadow map. On GL 3.3 this is `glBlitFramebuffer` with `GL_DEPTH_BUFFER_BIT` and `GL_NEAREST`, or a fullscreen pass that writes `gl_FragDepth`.
    2. Draw only the dynamic casters on top.
  - **Alternative to the copy.** Sample two shadow maps (static and dynamic) in the lighting shader and take the minimum depth, which needs no copy.
  - **Expected effect.** The shadow section should drop from "all casters every frame" to "a few characters every frame plus an occasional full redraw". Hide the full redraw by doing it on a frame when nothing else is heavy, or by splitting it across chunks over several frames.
- If there are cascades, update the near cascade every frame and the far cascades on staggered frames (for example cascade 2 on even frames, cascade 3 on odd frames). Do not skip all of them on the same frame, which avoids the uneven frame times the forum post warns about.
- Cull casters to the light's ortho box. Use chunk AABBs from the baked meshes, extend the box toward the sun so casters outside the view still cast, and cull per chunk rather than per object.
- Use lower-detail casters: depth-only shader, no normals or uvs needed, fewer sphere and cylinder segments, and skip tiny decor (ropes, small patches) entirely in the shadow pass. Small casters cost a lot to draw and are barely visible in the shadow.
- Front-face culling in the shadow pass (`Rlgl.SetCullFace(RL_CULL_FACE_FRONT)`, back faces write depth) reduces acne for closed meshes. It does not flush the rlgl batch, so flush before switching (see section 1).

### Gaps
- The Cyberpunk 2077 shadow-optimisation talk (SIGGRAPH 2021, [PDF](https://history.siggraph.org/wp-content/uploads/2022/06/2021-Talks-Dybisz_Shadows-Optimizations-in-Cyberpunk-2077.pdf)) could not be read, because the PDF text did not extract. Its numbers on splitting static and dynamic updates are not included.
- The "Shadows of Cold War" talk, Far Cry vegetation talks and MJP posts were not reached in this pass.
- No source gave figures for staggered cascade updates or lower-LOD casters.

## 4. GPU-side: depth prepass, low-resolution post, fewer passes, formats, mipmaps

### Takeaway
GPU work only matters once the CPU side is fixed. Measure first (section 5). For alpha-tested foliage a depth prepass (or drawing opaque first, then foliage front-to-back) recovers early-Z that `discard` destroys. Run bloom, SSAO and similar soft effects at exactly 1/2 or 1/4 resolution with depth-aware (bilateral) upsampling. Use R11F_G11F_B10F (4 bytes per texel) rather than RGBA16F (8 bytes) for the HDR colour target when alpha isn't needed, and check that the framebuffer is complete.

### Cited Findings
- A `discard` anywhere in a fragment shader disables early-Z for that draw on most GPUs, so masked foliage loses the opaque early-Z optimisation. A prepass writes depth only for alpha-test survivors. Front-to-back ordering lets Hi-Z reject hidden fragments. Grass usually has little overdraw; trees have much more — [Cinevva: How modern engines beat foliage overdraw](https://app.cinevva.com/blog/2026-05-11-foliage-overdraw) (the blog cites Pettineo and GDC talks by Wihlidal (2016) and Sanders (2018); those talks were not checked directly)
- An Unreal developer notes that a depth prepass gives zero overdraw on opaque foliage but adds its own cost, so it must be measured per project. Another reports a big speedup from early-Z on masked materials in a foliage-heavy scene — [Unreal forum: Early Z pass performance](https://forums.unrealengine.com/t/early-z-pass-performance-breakthrough/115013)
- Unity SRP draws opaque geometry before alpha-tested geometry, because alpha-tested geometry is more expensive and can be rejected by early-Z — [Unity SRP commit](https://plastichub.unity.cn/unity-tech-cn/ScriptableRenderPipeline/commit/6a0f8b9b-2105-41a4-9d3a-a59538b44b73)
- Frictional Games runs SSAO at half resolution for a large performance gain with a small quality loss, because the result is blurred anyway. Their pipeline is 1.1 ms at 1920×1080 on an AMD HD 5870, "more than twice as fast" as normal SSAO. The upsample blends linear filtering with a depth-difference weight against the 4 nearest half-resolution pixels — [Game Developer: smooth and cheap SSAO using temporal blur](https://gamedeveloper.com/programming/generating-smooth-and-cheap-ssao-using-temporal-blur)
- Half-resolution SSAO causes halos without a depth-aware bilateral filter. Downsampling depth also improves texture cache behaviour — [GameDev.net: SSAO halo in half resolution](https://www.gamedev.net/topic/687338-ssao-halo-in-half-resolution/)
- AMD FidelityFX CACAO runs AO at half resolution with a final bilateral upsample — [GPUOpen CACAO](https://gpuopen.com/manuals/fidelityfx_sdk/fidelityfx_sdk-page_techniques_combined-adaptive-compute-ambient-occlusion/)
- Blocky artifacts appear when the effect resolution does not divide the screen resolution evenly; keep ratios at exactly 1/2 or 1/4 — [pmndrs/postprocessing #192](https://github.com/pmndrs/postprocessing/issues/192)
- Soft effects like bloom are commonly rendered at lower resolution and upscaled, and the quality loss is often hard to see — [Besenthal et al., Multi-resolution rendering](https://viscom.publications.uni-ulm.de/api/uploads/3/besenthal19multires-1.pdf)
- `R11F_G11F_B10F` (0x8C3A) is listed as colour-renderable (11/11/10 bits) in the NV_packed_float format table. On OpenGL ES 3.0 it is texture-only unless `EXT_color_buffer_float` is present — [NV_packed_float](https://skia.googlesource.com/external/github.com/KhronosGroup/OpenGL-Registry/+/master/extensions/NV/NV_packed_float.txt); [EXT_color_buffer_float](https://skia.googlesource.com/external/github.com/KhronosGroup/OpenGL-Registry/+/master/extensions/EXT/EXT_color_buffer_float.txt)

### Inferences
- Bandwidth: R11F_G11F_B10F is 32 bits per texel, half of RGBA16F's 64 bits. That halves the bandwidth of every fullscreen read and write in the post chain. It has no alpha and lower precision; blue has no sign bit and a 5-bit mantissa, which is fine for HDR colour, not for data.
- Cheap depth prepass in raylib:
  1. Draw the baked opaque chunks first. They write depth and keep early-Z.
  2. Draw foliage in a depth-only pass with the alpha-test shader.
  3. Draw foliage again with `glDepthFunc(GL_EQUAL)` (or LEQUAL) and depth writes off, using a shader **without** `discard`.
  The full shader then runs only once per visible pixel. Worth it only if GPU timing shows foliage fragment cost is high; on a CPU-bound frame it just adds draws.
- Fewer fullscreen passes: fold colour grading, vignette, fog and tonemapping into one final "uber" pass. Every extra fullscreen pass at 1080p reads and writes a full-screen buffer plus `BeginTextureMode`/`EndTextureMode` flushes.
- Run bloom down/up chains starting at 1/2 resolution. Effects that need depth (SSAO, fog shafts) at 1/2 with the 4-tap depth-weighted upsample above.

### Gaps
- No source was found that confirms in GL 3.0/3.3 core spec text that R11F_G11F_B10F is a *required* colour-renderable format. Check with `glCheckFramebufferStatus` at runtime and fall back to RGBA16F.
- No source on mipmaps for triplanar textures. The general rule is that they need mipmaps (`GenTextureMipmaps` plus trilinear or anisotropic filtering) or sampling 3 projections causes cache misses and aliasing. That rule is unverified here.
- No measured numbers for the depth-prepass win with alpha-tested foliage, and none for bilateral-upsampled bloom.

## 5. Measuring: CPU- vs GPU-bound, timers and profilers

### Takeaway
Wrap each pass in GL timer queries (core in 3.3), read them a frame or two later so nothing stalls, and compare GPU ms to the CPU ms from the project's `--profile`. If GPU time is well under CPU time, the frame is CPU-bound and section 1–2 fixes matter. Turn vsync and `SetTargetFPS` off while profiling, because `EndDrawing` waits to hit the target and swap can block. Use RenderDoc (core 3.2+ only) to count draws and inspect passes, and Nsight Graphics for GPU timings on NVIDIA.

### Cited Findings
- `glQueryCounter` and timer queries (`GL_TIME_ELAPSED`, `GL_TIMESTAMP`) come from ARB_timer_query, which is core in OpenGL 3.3 — [Khronos glQueryCounter ref page](https://registry.khronos.org/OpenGL-Refpages/gl4/html/glQueryCounter.xhtml); [ARB_timer_query spec](https://developer.download.nvidia.com/opengl/specs/GL_ARB_timer_query.txt)
- Reading a query result before `GL_QUERY_RESULT_AVAILABLE` is true turns the asynchronous query into a synchronous one, so the CPU stalls — [OpenGL wiki: Query Object / Timer Query](https://www.opengl.org/wiki/Timer_Query)
- Use a double-buffered ring: issue timestamps every frame and read the ones from a frame or more earlier. Timestamps keep ticking while the GPU is idle, whereas `GL_TIME_ELAPSED` measures GPU execution between begin and end — [Lighthouse3D: OpenGL Timer Query](https://www.lighthouse3d.com/tutorials/opengl-timer-query/)
- rlgl contains no timer-query wrapper — [rlgl.h](https://raw.githubusercontent.com/raysan5/raylib/master/src/rlgl.h)
- `EndDrawing` calls `SwapScreenBuffer()`, then, if the frame took less than the `SetTargetFPS` target, calls `WaitTime(target - frame)` and adds the wait to the frame time — [rcore.c](https://raw.githubusercontent.com/raysan5/raylib/master/src/rcore.c)
- RenderDoc supports only the OpenGL **core** profile 3.2–4.6 on Windows and Linux; compatibility-profile features are generally unsupported. Replay needs a 3.2 context with GL_ARB_vertex_attrib_binding and GL_ARB_program_interface_query — [RenderDoc OpenGL support](https://renderdoc.org/docs/behind_scenes/opengl_support.html); [RenderDoc FAQ](https://renderdoc.org/docs/getting_started/faq.html)
- Nsight Graphics has capture, debugging and profiling support for OpenGL applications (secondary source, about 2019) — [OpenGL wiki: Debugging Tools](https://www.opengl.org/wiki/Debugging_Tools)

### Inferences
- How to tell CPU-bound from GPU-bound:
  1. With vsync and the FPS cap off, compare the CPU time from `--profile` with the GPU time from timer queries for each section.
  2. Make the GPU work cheap (render at 1/4 resolution, or swap in a trivial fragment shader). If frame time barely changes, the frame is CPU-bound. The description given (shadow and decor sections at several ms each, dominated by immediate draws) points to CPU.
- Timer queries from C#: Raylib-cs doesn't expose `glGenQueries`, `glBeginQuery`, `glEndQuery`, `glQueryCounter` or `glGetQueryObjectui64v`. Load them through GLFW's `glfwGetProcAddress` (raylib links GLFW), or through `wglGetProcAddress`/opengl32 on Windows, into `delegate* unmanaged` function pointers. Keep 3–4 query sets in a ring.
- Remember the flush attribution caveat from section 1 when placing CPU and GPU markers. Put `Rlgl.DrawRenderBatchActive()` before each marker.

### Gaps
- Whether raylib 5.x on Windows creates a pure core-profile context by default (needed for RenderDoc) was not checked. raylib's GL 3.3 build requests a core profile, but confirm it with a capture.
- No official Nsight Graphics page on OpenGL support was reached.
- No details were found on how GLFW swap interval and driver frame queuing affect CPU timings in raylib.

## 6. C#/.NET specifics: allocations, struct draw items, P/Invoke

### Takeaway
Remove allocations from the render loop: no LINQ, no capturing lambdas, no boxing, and reuse arrays and lists cleared each frame. Store draw items as structs in arrays, passed by `ref`/`in`. Reduce the **number** of P/Invoke calls, rather than speeding up each one, by moving geometry into baked meshes and instance buffers; that matters more than any marshalling tweak. For very cheap native calls, `SuppressGCTransition` and blittable signatures cut the per-call transition cost.

### Cited Findings
- Microsoft: hot-path performance work in .NET "often means removing allocations"; fewer allocations mean less GC time and more predictable timing. Changing hot data structures from class to struct avoids allocations. Copies are negligible for types of 3 words or less; pass larger structs by `ref`, `in` or `ref readonly`. `Span<T>`, `stackalloc` and `readonly struct` give safe direct memory access. Measure a baseline first — [Microsoft Learn: Avoid memory allocations and data copies](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/performance/)
- Each P/Invoke switches the GC from cooperative to preemptive mode. That transition, plus an extra frame, "can lead to the setup of a P/Invoke being more expensive than the native function". `SuppressGCTransition` removes it for trivial functions: under 1 µs, no blocking, no callbacks, no exceptions. You cannot step into such calls when mixed-mode debugging — [SuppressGCTransitionAttribute docs](https://learn.microsoft.com/ar-sa/dotnet/api/system.runtime.interopservices.suppressgctransitionattribute?view=net-9.0)
- Prefer blittable types, which need no conversion, and use `[LibraryImport]` when targeting .NET 7+ — [Native interop best practices](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/best-practices); [Disabled runtime marshalling](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/disabled-marshalling)

### Inferences
- Biggest C# win: replace per-vertex `Rlgl.Vertex3f`/`Color4ub`/`TexCoord2f` calls (soft patches) and per-primitive `DrawCylinderEx`/`DrawSphereEx` calls (ropes) with baked meshes. That removes thousands to hundreds of thousands of managed-to-native transitions per pass. A few dozen `DrawMesh` calls cost little in P/Invoke terms.
- Render-loop hygiene:
  - Keep `struct DrawItem { Matrix4x4 M; int Mesh; int Material; BoundingBox Box; }` in a pre-sized `DrawItem[]` with an int count.
  - Sort with `Array.Sort(items, 0, count, comparer)` using a cached comparer or a sort key (no lambda captured each frame).
  - Iterate with `for` and `ref var it = ref items[i]` (no `foreach` over interfaces or LINQ).
  - Build instance matrix arrays into pinned or reused `float[]`/`Matrix4x4[]` buffers and pass a `Span` or pointer to `UpdateVertexBuffer`.
  - Cache shader uniform locations at load time, not with `GetShaderLocation` per frame, and avoid string-based lookups in the loop.
- Check for allocations with `GC.GetAllocatedBytesForCurrentThread()` before and after a frame in a scenario, or with dotnet-counters. The goal is 0 bytes per frame in the steady state.
- `SuppressGCTransition` would need custom bindings; Raylib-cs's own declarations can't be changed without forking. That is only worth considering for something like a self-written `glQueryCounter` binding, since the baked-mesh approach removes most calls anyway.

### Gaps
- No measured per-call P/Invoke overhead (ns) was found for Raylib-cs or in general.
- Whether `SuppressGCTransition` works with `[LibraryImport]` (as opposed to `[DllImport]`) is unconfirmed; one source suggested it is ignored without DllImport.
- Which marshalling Raylib-cs uses (DllImport vs LibraryImport, blittable structs) was not checked against the package version in this project.
