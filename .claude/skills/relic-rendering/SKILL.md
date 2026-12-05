---
name: relic-rendering
description: How Relic Engine draws a frame and how to change drawing without breaking it - the draw order (Core/Scene.cs, Game/GameScene.cs, LevelDrawing), the lighting engine (LightEngine, WorldLighting, ModelShading, LightingLooks), shadows, PostProcess, Sky, Water, TerrainRenderer, FoliageRenderer, NatureRenderer, DecorRenderer, ModelLibrary, the GLSL kept as C# strings, Raylib-cs 7.0.1 / raylib 5.5 gotchas, the 16.7 ms budget and how to prove a change with pictures and a profile. Use when you add or change anything you can see - a visual effect, glow, particle, material or surface texture, a placed light, sky, fog, water, shadows, bloom or tone mapping, a new decor shape or model drawing - when something renders black, flickers, z-fights, vanishes in the editor or in background runs, or when frame time or GC allocation goes up. Use it before touching any shader string or any Rlgl call, even for a "small" tweak. Not for gameplay code style and C# conventions (relic-csharp), scenarios, baselines and the check scripts in general (relic-testing), player movement and camera feel (relic-player), guns and shot effects as gameplay (relic-combat), level layout and level JSON editing (relic-levels), skinned characters, mocap and FullBody (relic-characters), story beats (relic-story), sound (relic-audio), or modelling and exporting in Blender (the Blender / game-asset skills).
---

# Rendering in Relic Engine

> **Early work in progress.** The renderer and the game's look are a first draft, nowhere near done. This skill
> describes how drawing works today so a change lands cleanly. It isn't a finished design to protect: rework or
> replace any of it when the task calls for it.

Relic Engine is a custom C# engine on Raylib-cs 7.0.1 with its own native `Native\raylib.dll` (raylib 5.5 built for
an OpenGL 4.6 context; rebuild with `pwsh Native\build_raylib.ps1`). It is not Unity and has no material editor:
every shader is a GLSL string inside a C# class. Read `CODEMAP.md` for what each file holds; this skill holds the
rules the code doesn't spell out.

Before a rendering change, run `tips_search` (relic MCP) or grep `docs/pragmatic-game-developer-tips.md` for the
matching tip: culling, rasterization and MSAA, the grass tip (instancing), "Why GTA 6 runs at 30 FPS" parts 1 and 2
(GPU and CPU budgets), the Red Dead lighting tip, the Obra Dinn dithering tip. Use their C# (Relic Engine) setup.

## The frame, in order

`EngineApp.Frame` runs Update, then fixed physics steps, then `Scene.Draw(alpha)`. In a background run it draws into
`EngineApp.Instance.Target` (a render texture) instead of the window. `Scene.Draw` calls, in order:

1. `BeginWorldPass` - GameScene: the sun's shadow map (`LightEngine.RenderShadowsCached`, or `RenderShadows` when
   `GameSettings.ShadowCache` is off), then `PostProcess.Begin` (the world goes into an HDR picture with depth).
2. `DrawBackground` - `Sky.Draw` (a full-screen 2D quad, before `BeginMode3D`).
3. `BeginMode3D`, then `DrawWorld3D` - `Surfaces.Bind`, `LightEngine.BeginFrame`, `WorldLighting.Begin` (from here
   the batched shapes use the world shader), then level boxes (`LevelDrawing.DrawColliders`), physics props, terrain,
   solid decor, the foliage layer, ambience.
4. Every entity's `Draw3D(alpha)`, wrapped by `BeforeEntityDraw`/`AfterEntityDraw` (the player's body fade). Water,
   the player, enemies, shot effects are entities.
5. `DrawTransparent3D` - `WorldLighting.End`, then see-through decor (sunbeams, waterfalls, glass, light glows) and
   ambience's transparent bits. Anything blended goes here, after everything solid.
6. `EndMode3D`, then `EndWorldPass` - `PostProcess.End` (AO, sun shafts, bloom, tone map and grade, FXAA, out to the
   screen or Target), then `HudStyle.FilmLook`.
7. `DebugDraw.DrawOver`, entities' `DrawUi`, then `DrawHud` (2D, never post-processed).

The shadow pass calls the same draw methods again with the sun's camera and `lighting: null`
(`DrawStaticShadowCasters` / `DrawDynamicShadowCasters` in GameScene.cs). The editor has its own copy of this order in
`Editor/EditorScene.View.cs` (uncached shadows), and palette pictures in `Editor/EditorThumbnails.cs`. A new renderer
that should show in the editor must be called there too.

## Where shaders live, and how they get the light

- No shader files. Each lives as `const string` GLSL (`#version 330`) in: `WorldLighting` (boxes, terrain, batched
  shapes), `ModelShading` in ModelLibrary.cs (every .glb), `FoliageShading` in Foliage.cs (instanced; it reuses
  `ModelShading.FragmentShader`), `Water`, `Sky`, `PostProcess` (one `Pass` per step), `NatureRenderer`'s waterfall,
  the shadow `ShadowMap` copy pass.
- Shared GLSL is pasted in by string: `Surfaces.Glsl` (photo textures, `applySurface`, `applyMist`) then
  `LightEngine.Glsl` (`sunShadow`, `lightUp`). A lit shader must declare `sunDir`, `sunColor`, `ambientColor` and
  `cameraPos` before pasting `LightEngine.Glsl`, call `lightUp(albedo, pos, normal, translucent, gloss)`, and call
  `LightEngine.Register(shader)` once (and `Unregister` before `UnloadShader`). Registered shaders get the shadow map,
  bounce light, specular and the 16 nearest point lights every frame from `LightEngine.BeginFrame`. Skip any of this
  and the new thing ignores shadows and torches and looks pasted on.
- Fog: lit shaders mix to `fogColor` between `fogStart`/`fogEnd` from the level's `LightingData`; `Water.SetLook`
  takes the same numbers so far water fades like the land. Match it in any new world shader or things float.
- Texture units: 0 is raylib's `texture0`; `Surfaces` owns 1-8; the shadow map is unit 9 (`LightEngine.ShadowUnit`).
  Bind your own textures elsewhere, and put `Rlgl.ActiveTextureSlot(0)` back afterwards.
- Hot reload: shader edits are code edits. The live window (`build\RelicLive.exe`) reloads the level after a code
  update, which rebuilds the per-level shaders (`WorldLighting`, `Sky`, `Water`, `PostProcess` are made in
  `GameScene.Load`/`SetUpLook`). `ModelShading.Shader`, `FoliageShading.Shader`, the waterfall shader and the shadow
  copy shader are made lazily once per run, so an edit to those only shows after a restart. A scenario or `shots`
  run is a fresh process, so it always shows the current code.
- A GLSL mistake doesn't throw. raylib only logs a shader warning and the thing draws wrong or not at all. Always
  look at a picture after editing a shader string.

## Decision guide

- **A new look for a whole level** (sun, fog, sky colours, exposure, bloom): data, not code. Edit the level's
  `lighting` block, or add a named look to `LightingLooks` (picked by a level's `look`, switched mid-level by
  `GameScene.SetLook`; scenarios can test one with `lighting <Name>`). `Tests/LookTests.cs` checks every look.
- **A new placed light**: decor shaped `torch`, `lantern` or `light` (`LightEngine.IsLight`), with colour,
  `intensity`, `radius`, `flicker`. Only the 16 nearest the camera light anything (`LightEngine.MaxLights`, matched
  by the `[16]` arrays in `LightEngine.Glsl`; change both together). Don't add a second light system.
- **A new material on boxes or models**: a `Surface` row in `Surfaces` (photo texture + normal map, credited in
  CREDITS.md), chosen by `WorldLighting.SetSurface` / `ModelShading.SetSurface`. Leaves never take a surface.
  Gloss per surface is picked inside the fragment shaders (`surface == 3 ? ...`).
- **A new kind of scenery with no collision**: a decor shape - a case in `DecorRenderer.DrawItem` (and
  `ComputeBounds` so it culls, `IsTransparent` if it blends), drawing helpers in `NatureRenderer`. Then follow
  `docs/adding-things.md` "Every time" so the editor knows it.
- **A placed Blender model**: drop the .glb in `Content/Models` and draw it through `ModelLibrary` (`DrawFitted`,
  `DrawToHeight`, `DrawToRadius`, `DrawAtScale`). Never `LoadModel` yourself: ModelLibrary caches, swaps in
  `ModelShading`, adds mipmaps, reads leaf materials from the .glb names ("leaf"/"leaves", "card"), and `Preload` /
  `UsedBy` load it before the first frame. A model drawn by a name `UsedBy` doesn't list loads mid-frame (a hitch):
  add it there.
- **Many copies of one mesh** (plants, debris): instance like `FoliageRenderer` (`DrawMeshInstanced` with a reused
  `Matrix4x4[]` buffer, cell culling, a per-instance shader attribute at `ShaderLocationIndex.MatrixModel`, and a
  fallback when `FoliageShading.InstancingOk` is false).
- **A short-lived visual effect** (spark, puff, flash, glow): an entity, or a list inside an existing one like
  `ShotEffects` / `Dust`, drawn in `Draw3D`; anything additive in the transparent pattern below. Gameplay-feel hits
  go through `Juice`. Randomness from `Clock.Cosmetic` only.
- **A full-screen effect** (a grade, a blur, a new post step): a `PostProcess.Pass` inside `End`, switchable from F3
  like the others (`DevTools` flags), reading the level's `LightingData`. Screen overlays drawn after post (vignette,
  damage edges) are plain 2D in the HUD stage, never a second render target.
- **A new tunable look number**: a field in `GameSettings` (so `--set` and scenario `set` can sweep it). If it only
  changes looks, add it to `Tunables.LooksOnly` so recordings don't carry it.

## Raylib-cs 7.0.1 / raylib 5.5 gotchas

- `using static Raylib_cs.Raylib;` everywhere; low-level GL state is `Rlgl.*`.
- **Batching.** Shapes (`DrawCube`, `DrawSphereEx`, `DrawCylinderEx`, `DrawRectangle`...) are queued, not drawn.
  Changing a uniform, depth mask, culling or blend mid-stream applies to everything still queued. Call
  `Rlgl.DrawRenderBatchActive()` before changing state, and again before putting it back - see
  `WorldLighting.SetSurface` and `DecorRenderer.DrawLightGlow`. `DrawMesh` / `DrawModel` draw at once.
- **Uniforms stick to the shader program** until changed, across frames and across every caller. Whatever you set
  for one draw (`ModelShading.SetWind`, `SetGlass`, `SetBodyFade`, `SetViewFades`, `SetRim`, a surface) put back
  right after, the way `ModelLibrary.Draw` and `GameScene.AfterEntityDraw` do, or the next model, the shadow pass or
  the editor inherits it.
- Cache uniform locations once (`GetShaderLocation` is a string lookup; the `-2` sentinel pattern in `ModelShading`)
  and only resend values that changed. A uniform the GLSL compiler optimised away has location -1, and raylib
  silently skips setting it - a "my uniform does nothing" bug is usually an unused or misspelt name.
- `LoadShaderFromMemory(null, fs)` uses raylib's default vertex shader (`Sky`, the shadow copy). Write your own VS
  when you need world positions or normals; raylib feeds `vertexPosition`, `vertexTexCoord`, `vertexNormal`,
  `vertexColor`, `mvp`, `matModel`, `matNormal` by those names. Batched shapes are already in world space, so
  `WorldLighting`'s VS uses `vertexPosition` as the world position and makes normals from `dFdx`/`dFdy`.
- `Color`: the codebase writes `new Color((byte)r, (byte)g, (byte)b, (byte)a)`. Raylib-cs 7 also has an `int`
  and a `float` constructor; the float one takes 0..1 and clamps, so `new Color(200f, ...)` is white. Use bytes.
- raylib 5.5 renamed the readiness checks: `IsShaderValid`, `IsModelValid` (no `IsShaderReady`).
- Render textures are upside down: draw them with a negative source height (`PostProcess.DrawFull`).
- Inside a render texture use `Rlgl.GetFramebufferWidth/Height()` or the target's size, not `GetScreenWidth()`
  (`GameScene.DrawBackground`, `PostProcess.EnsureSize` honours `EngineApp.Instance.Target`).
- After drawing into a texture of your own, call `LightEngine.ResumeOuterTarget()` - not plain `EndTextureMode()` -
  or the rest of the frame goes to the window instead of the post-process picture or the screenshot target.
- `Rlgl.TextureParameters` ignores depth-compare parameters; `ShadowMap` sets them through `opengl32.dll` directly
  (Windows only, noted as a shortcut in the code).
- `DisableBackfaceCulling` / `DisableDepthMask` / `BeginBlendMode` must be paired with their enable/end in the same
  method. Models draw one part at a time through `DrawMesh` with the material's shader - set
  `model.Materials[i].Shader`, which is why the project allows unsafe code.
- Blender's vertex colours arrive linear; `ModelShading`'s fragment shader converts them (`pow(..., 1/2.2)`).

The transparent pattern, used by every glow in the game:

```csharp
Rlgl.DrawRenderBatchActive();
Rlgl.DisableDepthMask();
BeginBlendMode(BlendMode.Additive);
// ... DrawSphereEx / DrawCylinderEx with low alpha ...
EndBlendMode();          // flushes the batch
Rlgl.EnableDepthMask();
```

## Pitfalls that break background runs and replays

Scenarios, shots, fuzz, profile and the self-test run in a hidden window at fixed 1/60 s frames with
`Input.Headless = true`, and scenario baselines compare pictures pixel for pixel.

- **Drawing must never change play.** Learning bots skip drawing (`GameScene.DrawWorld = false`), and fuzz,
  `--replay` with pictures and a scenario fast-forwarding a recording turn off shadows, foliage, ambience and
  post-processing. Advance animation time in `Update`/`FixedUpdate` (as `Water.Update` does), never in `Draw3D`.
- **Time and dice.** Animate from `Clock.Now`, roll from `Clock.Cosmetic`. Never `GetTime()`, `GetFrameTime()`,
  `Environment.TickCount` or `Random.Shared` in drawing code: pictures stop repeating and baselines fail at random.
  Film grain is already forced off when `Input.Headless` is set; any new noise that moves per frame should do the same.
- **Load before the first frame.** GPU uploads must happen on the main thread (the GL context's thread): decode on a
  `Task` like `Surfaces.BeginLoad` if you must, upload on the main thread, and preload in `GameScene.PreloadAssets`.
- **Settings read once.** `ShadowMapSize` is read when the shadow map is first made (`shadow ??= ...`), so `--set` on
  it only works from the command line at start; `FilmLook` is `readonly`. Don't promise live tuning of those.
- **Static shadow cache.** `RenderShadowsCached` only redraws static casters when the player moves
  `ShadowRefreshDistance`, the sun turns, or the collider/draw-only counts change. Something you add that moves must
  be drawn in `DrawDynamicShadowCasters`, or its shadow freezes. Draw code that culls should use `Culling.InView`,
  which knows about `Culling.Box` during the shadow pass.

## Budget and per-frame allocation

The budget is 16.7 ms a frame (60 fps). `Core/Profiler` times named scopes and the garbage collector:

```csharp
using (Profiler.Measure("draw: my thing")) myThing.Draw(...);
```

It costs nothing when off. Run `dotnet run -- --profile prologue.json` (any level in `Content/Levels`; or the `profile` MCP tool with
`level`), and read `Art\shots\profile_<level>\profile.txt`. It shows the average and worst frame, KB allocated a frame,
GC pauses, every part's share, and the worst frames. Times are CPU time. A high
"frame: present (waits for the GPU)" means the GPU is the cost (too many pixels, passes or draw calls), not your C#.

- Allocate nothing per frame in draw code: no LINQ, `new[] {...}`, lambdas that capture, string building, or
  `List` growth in `Draw3D`. Keep buffers as fields and reuse them (`FoliageRenderer.buffer`,
  `LightEngine.posBuf`). The profile's "allocates ... KB a frame" line catches this; GC pauses are this engine's hitches.
- Cull before drawing (`Culling.InView` against a bounds sphere worked out at load, and the fog distance
  `GameScene.DrawDistance`). Work out geometry once at load (as `DecorRenderer`'s constructor does), not per frame.
- Compare a profile before and after any change that adds draws, passes or shadow casters.

## Seeing the result

Never call a visual change done without looking at it, and look before the user does.

- **Scenario `shot`:** a script in `Art/scenarios/*.txt` with `level`, `at`, `camera 180 0.25 3` (degrees round the
  player, pitch, distance), then `shot name`. `lighting <Look>`, `ambience jungle|sea|none`, `set Name Value` and
  `debugdraw on` help. Run it with the `scenario` MCP tool or `dotnet run -- --scenario <script>`. Every feature
  ships with one (see relic-testing for baselines).
- **Level pictures:** the `shots` MCP tool (`spots: "x,y,z,yaw,pitch;..."` for exact views), or `pwsh Art\look.ps1`
  for every level plus a 3x blow-up round the player and the pose sheet (it runs a build first).
- **Models in the game's own shader:** `dotnet run -- --models <folder> [--only name]` (every model lit with
  `ModelShading`, four sides, on a 1 m grid). The `model_render` MCP tool renders the .glb in Blender instead: good
  for the mesh, not for how the game lights it. `model_inspect` reads the .glb (materials, alpha, triangle counts).
- **What changed:** `dotnet run -- --diff <before> <after>` between two picture folders.
- **Live:** in the game, F3's Debug tab toggles shadows, point lights, specular, AO, bloom, sun shafts, tone mapping,
  wind, foliage and ambience (`DevTools`) - the fastest way to find which stage a bug lives in.
- Then the project's checks as usual: `pwsh Art\check.ps1 -Fast` after every edit, the full check before calling it
  done (the `check` MCP tool does the same).
