# Real-time post-processing for a GL 3.3 / GLSL 330 engine (bloom, tone mapping, grading, AA)

Context: Relic Engine (Raylib-cs). Its current chain is SSAO, threshold bloom with a separable blur, screen-space sun shafts, an ACES filmic tone map (exposure/saturation/contrast/split-tone) and FXAA, rendering to an 8-bit or float render texture. There are no compute shaders and no TAA. The target is 60 fps (16.7 ms).

Note on costs: I found almost no published millisecond figures for modern GPUs. The ms numbers below are marked as cited figures (old GPUs) or as my own estimates (Inferences). Measure them in-engine with `--profile` / GL timer queries (`GL_TIME_ELAPSED`).

## Bloom: Jimenez/CoD:AW physically based bloom vs dual-Kawase vs threshold + Gaussian; HDR target need; cost

### Takeaway
Replace threshold + separable Gaussian with the CoD:AW / learnopengl mip-chain bloom: no threshold, a 13-tap downsample with a Karis average on the first mip only, a 3x3 tent upsample with additive blend, about 5-6 mips, and a low-strength lerp (~0.04) into the HDR scene before exposure/tone map. It needs a float target (R11F_G11F_B10F is enough, and is core in GL 3.3). Dual-Kawase is the cheaper fallback and looks slightly worse. Both run on plain fragment shaders.

### Cited Findings
- **Pipeline:** render HDR, then downsample progressively (halving each step), then upsample back up with a 3x3 blur at each step, then mix into HDR, then tonemap. [learnopengl Phys. Based Bloom](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **13-tap downsample weights:** centre `e*0.125`, `(a+c+g+i)*0.03125`, `(b+d+f+h)*0.0625`, `(j+k+l+m)*0.125`. With bilinear filtering this is effectively 36 texel reads. [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **Karis average (anti-firefly):** used only on the first downsample (to mip 0). Each 4-sample group is weighted by `1/(1+luma)` with `luma = RGBToLuminance(ToSRGB(col))*0.25`. It is optional, costs extra, and dims bloom slightly. [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
  - Jimenez's own description: weight samples by 1/(1+luma) and renormalise as a weighted average over each 2x2 block. [Jimenez, CoD:AW post](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
- **Upsample:** 3x3 tent (1-2-1 / 2-4-2 / 1-2-1, divided by 16), additively blended into the next larger mip with `glBlendFunc(GL_ONE, GL_ONE)`, so no copy is needed. The filter radius is in UV units, so it grows per mip (start ~0.005). [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **Tent radius:** Jimenez uses the same tent radius in UV space at every level by default and says it works well. Large radii can leave holes, but the blurred downsample makes this rare. Successive tent upsamples look Gaussian in practice. The combine is adapted from UE4: each blurred mip is added into the next level up. [Jimenez](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
- **Why no threshold:** PBR gives real HDR range, so a blurred layer at ~0.04 only makes very bright pixels bloom visibly. The whole image gets slightly softer, which can be good or bad for the art direction. Exposure is applied after bloom. [Jimenez](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
- **Format and sampling:** `GL_R11F_G11F_B10F`, linear min/mag filtering, clamp-to-edge. Use 5-6 mips and stop at 1x1. [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **Composite:** `mix(hdr, bloom, bloomStrength)` with strength ~0.04; the useful range is about 0.03-0.15. Lens dirt is an optional mask multiplied into the bloom. [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **Gotchas:**
  - **Black boxes:** a pixel that is exactly 0 (or NaN) propagates through the mips; clamp with `max(x, 0.0001)`.
  - **Viewport:** set the viewport to each mip's size before drawing to it.
  - **Soft threshold:** possible in the first downsample, but it won't look photoreal.
  - [learnopengl](https://learnopengl.com/Guest-Articles/2022/Phys.-Based-Bloom)
- **Unity HDRP:**
  - Threshold > 0 "breaks energy conservation".
  - Resolution can be Half or Quarter; Quarter is cheaper and recommended for 4K consoles.
  - High Quality Prefiltering uses 13 samples instead of 4, which costs more but reduces flicker from small bright objects like the sun.
  - Bicubic upsampling is optional and costs more.
  - Lens dirt is optional.
  - Chromatic aberration is computed after bloom.
  - [Unity HDRP Bloom docs](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Post-Processing-Bloom.html)
- **Unity URP filter modes:**
  - Gaussian: highest quality.
  - Dual: Kawase-like blur with down/upsampling; "faster than Gaussian but has worse quality" and can beat Kawase at high resolutions.
  - Kawase: fixed-size texture; faster at low resolutions, less memory.
  - [Unity URP BloomFilterMode](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.3/api/UnityEngine.Rendering.Universal.BloomFilterMode.html)
- **Dual-Kawase (Bjørge, ARM, SIGGRAPH 2015):** derived from Kawase but uses down/up passes instead of ping-ponging equal-size targets, with a constant sampling distance. The reported PSNR was 50.02 dB vs 49.78 dB for the other approach compared. It was the fastest blur in ARM's Mali-T760 tests (exact numbers are only in the slide images). [ARM slides](https://community.arm.com:443/cfs-file/__key/communityserver-blogs-components-weblogfiles/00-00-00-20-66/siggraph2015_2D00_mmg_2D00_marius_2D00_slides.pdf); [ARM notes](https://community.arm.com:443/cfs-file/__key/communityserver-blogs-components-weblogfiles/00-00-00-20-66/siggraph2015_2D00_mmg_2D00_marius_2D00_notes.pdf); [Qiita summary](https://qiita.com/UWATechnology/items/8b0eff5650d2c659c019)
- **Unreal:** Standard (Gaussian-sum, 6 sizes plus SizeScale) is for most games. FFT Convolution bloom is for cinematics/high-end. Standard "is not conservative" (it can brighten the whole image). [UE Bloom docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/bloom-in-unreal-engine)

### Inferences
- **Cost estimate (not measured):** at 1080p, starting from half resolution (960x540) with 6 mips, the chain is ~12 fullscreen-ish draws. Total pixels are ~0.69 MP across all mips, about a third of one 1080p frame. On a mid/high desktop GPU (GTX 1070 / RTX 3060 class) I'd expect ~0.2-0.5 ms total, which is likely cheaper than a full-res separable Gaussian. The first downsample (full res to half, 13 taps plus Karis) dominates.
- **GL 3.3 support (from spec knowledge, not fetched):** `GL_RGBA16F` and `GL_R11F_G11F_B10F` are core colour-renderable formats in GL 3.0+, so the scene target must be a float texture. In Raylib-cs this means creating the FBO manually with `Rlgl.LoadTexture(..., PixelFormat.UncompressedR16G16B16A16)` or raw GL. An 8-bit scene target clips at 1.0, and threshold-free bloom then does nothing useful.
- **R11F_G11F_B10F:** has no sign bit and only ~5-6 bits of mantissa. That is fine for bloom mips, but an RGBA16F main scene target is safer: SSAO/fog/water may need alpha, and the extra precision helps.
- **Sun shafts:** these can stay as a separate additive term, but should be added in linear HDR before exposure/tone map so they share the same highlight roll-off.
- **Pipeline-shared choice:** run the Karis average only on mip 0, as above, because it removes flicker from sun glints on water and wet leaves.

### Gaps
- I found no reliable published ms timings for the CoD:AW bloom or dual-Kawase on current desktop GPUs. The Jimenez post gives none, and the ARM figures are mobile-only, in images.

## Tone mapping: ACES fit vs RRT/ODT, Hable, AgX, Khronos PBR Neutral, Tony McMapface; hue skew; jungle look; exposure

### Takeaway
The Narkowicz ACES fit (likely what the engine uses now) is a per-channel luminance-only fit that over-saturates and hue-skews bright colours. Bright greens and sun-lit foliage go yellow/cyan, and fire goes orange then yellow. For a natural jungle look, AgX (polynomial fit, ~20 ALU, no LUT) is the best default. Use it with a "punchy" look via ASC-CDL, or Khronos PBR Neutral if you want asset colours to read 1:1. Tony McMapface is excellent but needs a 3D LUT texture. For exposure, use a manual EV per scene/story beat, plus optional auto exposure from a log-luminance mip chain (no compute needed) with exponential adaptation.

### Cited Findings
- **Narkowicz ACES fit:** `saturate((x*(2.51x+0.03))/(x*(2.43x+0.59)+0.14))`.
  - Input and output are linear Rec.709; gamma goes after; exposure goes before.
  - It is pre-exposed: input 1 maps to about 0.8. Multiply input by 0.6 to match the original ACES curve.
  - Max error is 0.0138.
  - The author says it is luminance-only and "over saturates brights", and points to Stephen Hill's fit (RRT+ODT matrices) for more realism.
  - Commenters note that Hill's version loses saturation in brights instead, and that real ACES uses D60/AP1, so the fit is not by-the-book ACES.
  - [Narkowicz](https://knarkowicz.wordpress.com/2016/01/06/aces-filmic-tone-mapping-curve/)
- **Khronos PBR Neutral (May 2024):**
  - Constants: `F90 = 0.04`, `Ks = 0.8 - F90 = 0.76` (start of highlight compression), `Kd = 0.15` (desaturation speed).
  - Goals: base colours reproduce exactly for channels in [0.08, 0.8] under unit white light; no hue shifts (changes stay in the plane of the colour and the white axis); continuous derivatives; analytically invertible.
  - Limits: Rec.709 input and sRGB output only; no gamut mapping.
  - [KhronosGroup/ToneMapping README](https://github.com/KhronosGroup/ToneMapping/blob/main/PBR_Neutral/README.md)
  - The sample implementation is ~13 lines of GLSL, and it is adopted by Blender 4.2, Filament, three.js, Babylon.js and others. [gamedev.net news](https://gamedev.net/news/khronos-pbr-neutral-tone-mapper-released-for-true-to-life-color-rendering-of-3d-objects-r2733); GLSL in [dmnsgn/glsl-tone-map](https://dmnsgn.github.io/glsl-tone-map)
- **AgX in real time:**
  - Godot's GLES3 `tonemap_inc.glsl` has a polynomial fit of the AgX sigmoid (made with an Excel trendline; simplified from Blender).
  - Pipeline: inset matrix, log2, clamp to a min/max EV range and normalise to [0,1], polynomial sigmoid, pow(2.4) back to linear, outset matrix.
  - [Godot tonemap_inc.glsl](https://remotebranch.eu/Stowage/godot/raw/commit/031fd66fede27a5cfc64849b6ac5a2003794cd5a/drivers/gles3/shaders/tonemap_inc.glsl)
  - The "Missing Deadlines" (iolite, Benjamin Wrensch) minimal AgX uses a 6th-order polynomial with MSE ~3.7e-6. Looks (default/golden/punchy) are applied as ASC-CDL slope/power/saturation after the sigmoid. [glsl-tone-map](https://dmnsgn.github.io/glsl-tone-map); [iolite blog](https://iolite-engine.com/blog_posts/minimal_agx_implementation); [UE5 AgX gist](https://gist.github.com/nxrighthere/eb208dae8b66dbe452af223f276e46cc)
  - Troy Sobotka's reference is an OCIO config plus LUTs. [sobotka/AgX](https://github.com/sobotka/AgX)
  - Reverse-engineering notes on Blender's AgX: [thecodecofficial AgES](https://thecodecofficial.github.io/Blog/AgES)
- **Tony McMapface (Tomasz Stachowiak):**
  - A display transform for games, "intentionally boring".
  - Adds no contrast or saturation; preserves hue except for a deliberate Bezold–Brücke shift; selectively desaturates to avoid posterisation; has no parameters.
  - Ships as a LUT plus sampling code. Its output is linear, so the sRGB OETF must be applied after.
  - The author says to use AgX if you need something "mathematically pure".
  - [h3r2tic/tony-mc-mapface](https://github.com/h3r2tic/tony-mc-mapface)
  - It is Bevy's default tonemapper, shipped as `tony_mc_mapface.ktx2`. [Bevy tonemapping source](https://doc.qu1x.dev/bevy_trackball/src/bevy_core_pipeline/tonemapping/mod.rs.html)
- **Auto exposure:**
  - Log luminance `L = 0.2125R + 0.7154G + 0.0721B`; ignore pixels below ε = 0.005.
  - Geometric average via mip downsampling is possible but "susceptible to extreme values being over-represented". A histogram is better but the article's version uses compute.
  - Adaptation: `adapted = last + (current - last) * timeCoeff`.
  - Exposure: `EV100 = log2(Lavg*S/K)` with S = 100, K = 12.5, and `exposure = 1/(9.6*Lavg)`.
  - [Bruno Opsenica, Automatic Exposure](https://bruop.github.io/exposure/)

### Inferences
- **Jungle recommendation:** use AgX (base or a mild "punchy" variant) as the default.
  - The jungle is dominated by saturated greens under hard sun, which is exactly where the Narkowicz fit's per-channel clipping shifts green to yellow and flattens leaf detail into neon.
  - AgX desaturates highlights towards white like film, so sun breaks through the canopy read naturally.
  - If AgX looks too flat or grey for the PS1-cartoony style recipe, put contrast and saturation back in the grading LUT/CDL after the tone map. Don't go back to ACES.
  - Keep ACES behind a `--set` toggle and compare with `pwsh Art\sweep.ps1` / `look.ps1` shots.
- **Uncharted 2 / Hable filmic:** an older, desaturated per-channel curve with the same hue-skew class of problem as ACES. It's not worth adding in 2026. I did not fetch a Hable source in this pass.
- **Cost:** all analytic curves (ACES, AgX polynomial, PBR Neutral) cost much less than 0.05 ms at 1080p as part of the final fullscreen pass. A 3D LUT (Tony) costs one extra texture fetch.
- **Exposure without compute:**
  - Render `log(L+ε)` into an R16F/R32F half-res target, then `glGenerateMipmap` (or a manual downsample chain) to 1x1. Read it in the tone-map shader with `textureLod(..., maxLevel)`; never read it back on the CPU.
  - Store the adapted value in a 1x1 R32F ping-pong target updated each frame, with `timeCoeff = 1 - exp(-dt*speed)`.
  - Use `Clock` dt so replays stay deterministic.
  - Clamp the EV range, and use different up/down speeds (eyes adapt faster to bright).
  - For a story game, prefer a manual EV per area/trigger (StoryTriggers) with auto exposure as gentle ±1-2 EV assistance.
  - Optionally centre-weight the average to reduce the outlier problem.

### Gaps
- I didn't retrieve the exact PBR Neutral GLSL text or the AgX polynomial coefficients from a primary page (fetches returned summaries only). Copy them from the linked glsl-tone-map / Godot files when implementing.
- I didn't fetch a Wronski or Hable primary source on hue skew; the ACES hue/saturation critique above is cited only via Narkowicz's own caveat.
- I found no source for the Tony McMapface LUT size or encoding (the repo page didn't state it). Check the shader in the repo.

## Colour grading: 3D LUT as 2D strip in GL 3.3, authoring, vignette / grain / chromatic aberration

### Takeaway
Bake every artistic grade (contrast, saturation, split-tone, lift/gamma/gain, curves) into one 32³ LUT applied after the tone map, on display-referred [0,1] values. Use either a native `GL_TEXTURE_3D` (core in GL 3.3, so no strip needed) or a 1024x32 2D strip for tool compatibility. Author it by screenshotting a scene with an identity LUT pasted in, grading it in Photoshop/Resolve/GIMP, and cropping the LUT back out. Keep vignette subtle, use grain as the dither, and keep chromatic aberration at or near zero.

### Cited Findings
- Unity's Color Grading "External" mode takes a lookup texture (used e.g. to apply Tony McMapface as a LUT). [unitycoder port](https://github.com/unitycoder/tony-mcmapface-tonemapping-unity)
- HDRP computes chromatic aberration after bloom; at very high bloom intensity, bloom can overpower it. [Unity HDRP Bloom](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Post-Processing-Bloom.html)
- **Film grain as TPDF dither:** shape uniform noise into a triangular PDF with `f(x) = x*abs(x)`. [Wronski, GPUOpen VDR Follow Up – Grain and Fine Details](https://gpuopen.com/learn/vdr-follow-up-grain-and-fine-details/)

### Inferences
- **GL 3.3 has real 3D textures** (core since GL 1.2), so a 32³ RGBA8 `GL_TEXTURE_3D` with linear filtering is simplest.
  - Sample at `(c*(N-1)+0.5)/N` to hit texel centres (half-texel offset), or the ends of the range will be off.
  - A 2D strip (32 tiles of 32x32 = 1024x32) needs two bilinear fetches plus a manual lerp on blue. Use it only if you want PNG-authored LUTs to load through Raylib's image path. The two layouts are easy to convert at load time.
  - 16³ is enough for gentle grades. Use 32³ when the grade has strong curves.
- **Order:** tone map, then LUT (on display-referred sRGB-encoded values, which is how the authoring tools see it), then vignette, grain/dither, then output.
  - The current exposure/saturation/contrast/split-tone uniforms can be baked into the LUT offline by a `--bakelut` tool, or kept as live uniforms for tuning and baked once final.
- **Tasteful defaults (opinion):**
  - Vignette: about 10-20% darkening at the corners, smooth falloff; multiply in linear, before the OETF.
  - Grain: luma-only, amplitude about 1-2/255 at mid-tones and reduced in highlights. Animate it with `Clock` (seeded) so replays match.
  - Chromatic aberration: 0 by default, or under 1 px only at the screen edges. It fights FXAA/SMAA (it creates fringes that AA then blurs) and reads as cheap.
- **Cost:** LUT, vignette and grain all go in the final pass, at well under 0.1 ms at 1080p (estimate).

### Gaps
- I didn't fetch primary docs on LUT strip layouts (Unity's 1024x32 / Unreal's 256x16) or a neutral-LUT authoring tutorial. The workflow above comes from common practice, not a cited source.

## Anti-aliasing without TAA: FXAA 3.11 vs SMAA 1x vs MSAA resolve, alpha-to-coverage, specular AA

### Takeaway
Best quality per ms without TAA:
- **MSAA 4x** on the RGBA16F scene target, with resolve via `glBlitFramebuffer`. It fixes geometry edges with no blur.
- **Alpha-to-coverage** for foliage and the alpha-tested jungle leaves, which MSAA alone does nothing for.
- **Geometric specular AA** (normal-derivative roughness widening, Kaplanyan/Tokuyoshi) in the lit shader.
- **SMAA 1x or FXAA** as a cheap post-pass for whatever remains, or for a low setting.

SMAA 1x is sharper than FXAA for a small extra cost but needs 3 passes and two lookup textures. Only screen-space roughness widening addresses specular shimmer, and post-AA cannot.

### Cited Findings
- **FXAA 3.11 cost:** NVIDIA's sample reports 0.88 ms at 1920x1080 on a GTX 460 and 0.39 ms on a GTX 560 (default presets). [NVIDIA FXAA 3.11 Sample](https://docs.nvidia.com/gameworks/content/gameworkslibrary/graphicssamples/d3d_samples/fxaa311sample.htm)
- **FXAA presets:** the header example uses `FXAA_QUALITY__PRESET 12`; 39 is "Extreme Quality" (wider search steps). The lowest digit trades performance. [NVIDIA sample](https://docs.nvidia.com/gameworks/content/gameworkslibrary/graphicssamples/d3d_samples/fxaa311sample.htm); [ReShade forum (user source)](https://reshade.me/forum/shader-presentation/7586-fxaa-for-pcmasterrace-ultra-extreme-quality-modification)
- **SMAA:**
  - An MLAA derivative with local-contrast edge detection, diagonal/corner patterns, precomputed area and search textures (provided as C headers/DDS), predicated thresholding and quality presets.
  - It ships as a single `SMAA.hlsl`, which is GLSL-compatible (GLSL support since v2.6).
  - Modes: 1x, T2x, S2x, 4x.
  - [iryoku/smaa GitHub](https://github.com/iryoku/smaa); [iryoku SMAA page](https://www.iryoku.com/smaa/)
- **Godot's AA comparison:**
  - MSAA: medium cost; 2x/4x recommended ("8x usually too demanding"); edges only, no blur.
  - MSAA does not fix alpha-scissor foliage and is ineffective on specular aliasing.
  - Alpha-to-coverage: moderate cost; fixes alpha-scissor aliasing without blur.
  - FXAA: lowest cost, moderate blur.
  - SMAA 1x: slightly above FXAA, less blur, best at 1080p or lower.
  - Neither FXAA nor SMAA helps specular aliasing.
  - The screen-space roughness limiter (specular AA) has a small cost but is far less effective than TAA against specular aliasing.
  - [Godot 3D antialiasing](https://docs.godotengine.org/en/stable/tutorials/3d/3d_antialiasing.html)
- **Roughness clamp:** Frostbite clamps roughness for analytical lights to 0.045 to reduce specular aliasing. [Filament docs](https://google.github.io/filament/Filament.md.html)
- **Geometric specular AA references:**
  - Tokuyoshi & Kaplanyan, "Stable Geometric Specular Antialiasing with Projected-Space NDF Filtering", JCGT 10(2), 2021. [JCGT PDF](https://www.jcgt.org/published/0010/02/02/paper-lowres.pdf)
  - It builds on Kaplanyan, Hill et al., "Filtering Distributions of Normals for Shading Antialiasing" (HPG 2016). [NVIDIA research](https://research.nvidia.com/publication/2016-06_filtering-distributions-normals-shading-antialiasing); [GDC 2016 slides](https://developer.download.nvidia.com/gameworks/events/GDC2016/akaplanyan_specular_aa.pdf)

### Inferences
- **MSAA in GL 3.3 (spec knowledge, not fetched):**
  - `glRenderbufferStorageMultisample(GL_RENDERBUFFER, 4, GL_RGBA16F, w, h)` plus a multisample depth renderbuffer.
  - Resolve with `glBlitFramebuffer(..., GL_COLOR_BUFFER_BIT, GL_NEAREST)` into a single-sample RGBA16F texture.
  - Raylib's `LoadRenderTexture` can't make multisample targets, so this needs raw GL calls through Rlgl/OpenGL bindings.
- **MSAA gotchas:**
  1. **HDR resolve:** a box resolve of HDR values before tone mapping makes edges against the bright sky still look aliased. Fix: tone map each sample in a custom resolve (`texelFetch` on a `sampler2DMS`, core in GL 3.2), average, then inverse tone map. Or use a cheap reversible `c/(1+max(c))` weighting.
  2. **SSAO depth:** SSAO and other depth-based passes need a single-sample depth. Resolve depth with a blit (sample 0) or a min, or run a depth prepass.
  3. **Cost:** 4x RGBA16F at 1080p is about 2.07 MP × 4 × (8 B colour + 4 B depth) ≈ 100 MB, plus a big bandwidth hit. Expect ~0.5-1.5 ms extra on a mid GPU, scene-dependent (estimate).
  4. **Alpha-to-coverage:** `glEnable(GL_SAMPLE_ALPHA_TO_COVERAGE)` only works with MSAA. Sharpen alpha in the shader with `alpha = (a - cutoff)/max(fwidth(a), 1e-4) + 0.5`, and scale mip alpha so coverage doesn't vanish at distance. This is from Ben Golus's well-known article; its page returned 403 in this pass, so treat it as uncited.
- **Specular AA:** add normal-derivative variance to roughness in the lit fragment shader. This is a common Godot/Filament-style form of Tokuyoshi-Kaplanyan; verify it against the JCGT paper.

  ```glsl
  vec3 du = dFdx(N), dv = dFdy(N);
  float variance = 0.25 * (dot(du, du) + dot(dv, dv)); // sigma^2 ≈ 0.25 per the paper
  float kernelR2 = min(2.0 * variance, 0.18);          // kappa threshold 0.18
  float a2 = clamp(alpha * alpha + kernelR2, 0.0, 1.0); // alpha = perceptualRoughness^2
  ```

  It costs a few ALU per pixel and is effectively free. It matters for wet leaves, water and polished relic metal.
- **Recommended tiers (estimates, 1080p, mid/high GPU):**

  | Tier | Setup | Approx cost |
  |---|---|---|
  | Low | FXAA preset 12-20 | ~0.1-0.2 ms |
  | Medium | SMAA 1x (luma edges, HIGH preset) | ~0.3-0.6 ms; 3 passes plus 2 small textures embedded as byte arrays |
  | High | MSAA 4x + alpha-to-coverage + specular AA, then optional FXAA/SMAA | ~1-2 ms total |

- **Where post-AA runs:** run FXAA/SMAA on the tone-mapped, gamma-encoded LDR image (FXAA expects luma in gamma space, often stored in alpha). That means before film grain and the UI, so the AA doesn't smear grain.

### Gaps
- I found no modern-GPU ms figures for SMAA 1x or for FXAA presets; the only numbers are from GTX 460/560-era GPUs. SMAA paper timings weren't on its web page.
- The JCGT PDF was not text-extractable via fetch, so the shader constants above (0.25, 0.18) come from recalled common implementations, not verified against the paper.
- The Ben Golus alpha-to-coverage article was blocked (403).

## Ordering and precision of the whole chain; dithering against banding

### Takeaway
Keep everything linear HDR in RGBA16F until the tone map:

`scene (MSAA → resolve) → SSAO applied to ambient → sun shafts / fog (additive, HDR) → bloom (mip chain from HDR) → mix bloom → exposure → tone map (AgX) → LUT grade (display-referred) → vignette → sRGB OETF → FXAA/SMAA (on gamma LDR) → grain/dither → UI`

Write the final output to an 8-bit target with triangular or blue-noise dither of about ±1 LSB, so dark jungle shade and sky gradients don't band.

### Cited Findings
- **Exposure ordering:** Jimenez applies exposure after bloom and says this is equivalent to expose → bloom → combine → tonemap. [Jimenez](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
- **Narkowicz fit:** expects linear input and output, with exposure before and gamma after. [Narkowicz](https://knarkowicz.wordpress.com/2016/01/06/aces-filmic-tone-mapping-curve/)
- **Tony McMapface:** outputs linear, so the sRGB OETF is applied afterwards. [tony-mc-mapface](https://github.com/h3r2tic/tony-mc-mapface)
- **Playdead INSIDE (GDC 2016):** dithering properly saves subtle art from banding while staying in 32-bit-per-pixel formats. They used blue noise (with TAA). [GPUOpen](https://gpuopen.com/learn/vdr-follow-up-grain-and-fine-details/); [Moments in Graphics, blue noise](https://momentsingraphics.de/BlueNoise.html); [Playdead publications](https://blog.playdead.com/articles/inside_presentations/inside_publications.html)
- **TPDF shaping:** `f(x) = x*abs(x)`. [Wronski, GPUOpen](https://gpuopen.com/learn/vdr-follow-up-grain-and-fine-details/)

### Inferences
- **Precision:** scene and bloom in RGBA16F / R11G11B10F. The tone-map output can go straight to the 8-bit backbuffer if dither is applied in the same shader before quantisation.
  - If FXAA/SMAA need a separate LDR target, make it RGBA8. Apply the dither in the last pass before the backbuffer, not before AA: AA would blur the dither away and banding would return.
  - Alternatively, apply a tiny dither before the RGBA8 AA target and again at the end.
- **Dither formula:** `rgb += (tpdf(noise) ) / 255.0` in gamma space, with `noise` from a 64x64 blue-noise texture (or interleaved gradient noise), offset per frame by a `Clock`-seeded value to stay deterministic. Without TAA, a static or slowly varying pattern is less visible than per-frame white noise.
- **sRGB:** either encode manually (`pow` / piecewise) into an RGBA8 target, or use `GL_SRGB8_ALPHA8` with `glEnable(GL_FRAMEBUFFER_SRGB)`. Don't do both, or gamma gets applied twice. Raylib's default backbuffer is not sRGB-flagged, so manual encoding is the safe path.
- **Total budget estimate for the upgraded chain (1080p, mid/high GPU):**

  | Pass | Approx cost |
  |---|---|
  | SSAO (existing) | ~0.5-1.5 ms |
  | Bloom mip chain | ~0.3-0.5 ms |
  | Sun shafts | ~0.2-0.4 ms |
  | Final tone map / grade / dither pass | ~0.1 ms |
  | SMAA 1x | ~0.5 ms |
  | MSAA 4x overhead (optional) | ~1 ms |
  | **Post total** | **about 2-4 ms of the 16.7 ms frame** |

  All figures are estimates to be confirmed with `--profile`.
- **Deterministic tooling:** add scenario `shot`s for before/after comparison and an `expect`-style check that the bloom mips contain no NaN/Inf (fireflies or black boxes).

### Gaps
- I couldn't access the INSIDE slides directly (GDC Vault login), so the noise type used by Playdead is cited only through secondary sources.
- I found no measured end-to-end cost of a comparable GL 3.3 post chain; all totals above are estimates.
