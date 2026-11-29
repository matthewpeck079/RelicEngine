# Real-time atmosphere (fog, sky, god rays) and water shading for a GLSL 330 forward renderer

Context: Relic Engine (Raylib-cs, OpenGL 3.3 core, no compute). Today it has a full-screen procedural sky (gradient, sun disc, fbm clouds), linear distance fog, a screen-space sun-shaft post pass, an ocean drawn as a sine-displaced grid with fresnel and foam, and a jungle river. Target: a modern AAA adventure look at 60 fps (16.7 ms).

Note on costs: unless a source is cited, every ms figure below is an engineering estimate (in Inferences), not a measurement. Assumed hardware is a mid-range desktop GPU (GTX 1060 / RX 580 class) at 1920x1080, about 2.07 M pixels.

---

## Fog: exponential height fog, sun inscattering, sky-coloured fog, aerial perspective, and applying it the same way to opaque, transparent and sky

### Takeaway
Replace linear fog with Inigo Quilez's analytic exponential height fog, ideally two layers like Unreal. Colour it with a sun-direction lobe and make its far colour come from the sky. Put it in one shared GLSL include that the opaque, transparent, water and sky shaders all call with the same world-space ray. That way every surface fogs identically, and it costs only a few ALU ops per pixel.

### Cited Findings
- Basic exponential fog: `fogAmount = 1.0 - exp(-t*b)`; `finalColor = mix(pixelColor, fogColor, 1.0-exp(-distance*b))`. — [Inigo Quilez, Better Fog](https://iquilezles.org/articles/fog/)
- Sun-direction inscattering: `sunAmount = max(dot(rd, lig), 0.0)`, then `fogColor = mix(vec3(0.5,0.6,0.7) /*blue*/, vec3(1.0,0.9,0.7) /*yellow*/, pow(sunAmount, 8.0))`. The fog turns warm when looking toward the sun. — [IQ, Better Fog](https://iquilezles.org/articles/fog/)
- Height fog with density `d(y) = a·e^(-b·y)`, integrated analytically along the ray (origin `ro`, direction `rd`, length `t`): `fogAmount = (a/b) * exp(-ro.y*b) * (1.0-exp(-t*rd.y*b))/rd.y`. IQ notes that part of the expression is constant for the frame. — [IQ, Better Fog](https://iquilezles.org/articles/fog/)
- Separate extinction and inscattering coefficients per RGB channel: `extColor = exp(-distance*be)`, `insColor = exp(-distance*bi)`, `finalColor = pixelColor*(1.0-extColor) + fogColor*insColor`. IQ's snippet is missing a comma, so fix it when porting. — [IQ, Better Fog](https://iquilezles.org/articles/fog/)
- Unreal Exponential Height Fog parameters:
  - Fog Density, and Height Falloff (a smaller value gives a softer transition).
  - A Second Fog Layer with its own density, falloff and height offset.
  - Fog Inscattering Color and Fog Max Opacity.
  - Start Distance; End Distance, where accumulation stops in the XY plane; and Fog Cutoff Distance, beyond which nothing is fogged. Cutoff is useful for skyboxes that already have fog baked in.
  - Directional Inscattering: an exponent that sets the cone width, a start distance and a colour, driven by the sun light.
  - Inscattering Color Cubemap, so distant fog matches the sky. It replaces the colour and disables directional inscattering. Related settings are "Fully Directional" and "Non-Directional Inscattering Color Distance": past the latter, only the cubemap's average colour is used.
  - Sky Light capture inscattering.
  - Source: [Unreal docs, Exponential Height Fog](https://dev.epicgames.com/documentation/en-us/unreal-engine/exponential-height-fog-in-unreal-engine)
- Unreal's height fog costs about the same as two layers of constant-density height fog. Start Distance is the main optimisation: the fog is a full-screen quad drawn with depth testing, so pixels in the fog-free zone are culled, and a far start distance "can reduce cost by 50% or more". — [Unreal docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/exponential-height-fog-in-unreal-engine)
- Unreal Volumetric Fog (froxel based) has a Scattering Distribution (HG g: near 0 is isotropic and needed for visible side shafts, near 0.9 is forward), Albedo, Extinction Scale and View Distance. It "cannot fully match" Exponential Height Fog, and it ignores Start Distance, Max Opacity and Cutoff in the same way. — [Unreal docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/exponential-height-fog-in-unreal-engine)
- Sky Atmosphere can drive height fog: enable "Support Sky Atmosphere Affecting Height Fog" and set the Fog Inscattering and Directional Inscattering colours to black so the sky supplies the colour. The contribution is additive. — [Unreal docs, Sky Atmosphere](https://dev.epicgames.com/documentation/unreal-engine/sky-atmosphere-component-in-unreal-engine)
- Unreal's aerial perspective is stored in a froxel 3D LUT and applied to both opaque and transparent meshes. — [Unreal docs, Sky Atmosphere](https://dev.epicgames.com/documentation/unreal-engine/sky-atmosphere-component-in-unreal-engine)
- A WebGL (no compute) port of Hillaire's method computes aerial perspective as a screen-resolution 2D render target driven by scene depth, not a 3D froxel texture. It stores inscatter in RGB and transmittance in alpha, and composites with `color * a + rgb`. It has to regenerate every frame when the camera moves. — [Maxime Heckel, On Rendering the Sky, Sunsets, and Planets](https://blog.maximeheckel.com/posts/on-rendering-the-sky-sunsets-and-planets/)

### Inferences
- **Recommended fog model.** Write one `fog.glsl` include with `vec3 applyFog(vec3 col, vec3 camPos, vec3 worldPos)` built as follows.
  - Optical depth: `od = sum over 2 layers of (a_i/b_i)*exp(-(camPos.y-h_i)*b_i)*(1-exp(-dist*rd.y*b_i))/rd.y`, with a guard for when `abs(rd.y)` is small (see the gotchas below).
  - Transmittance: `T = max(exp(-od), 1-maxOpacity)`.
  - Inscatter colour: `ambientFogColor(rd) + sunColor*pow(max(dot(rd,sunDir),0), dirExp)*dirStrength`, where `ambientFogColor(rd)` is the sky shader's own horizon colour for that view direction. Sampling a small sky texture works too. This is what makes fog read as "aerial perspective" and not grey.
  - Result: `col*T + inscatter*(1-T)`.
  - Start distance: subtract `startDist` from `dist`, clamped to 0, before integrating.
- **The `rd.y ≈ 0` gotcha.** The `(1-exp(-t*rd.y*b))/rd.y` term is 0/0 for horizontal rays. Use the limit `t` when `abs(t*rd.y*b) < 1e-4`, or the Taylor form `t*(1 - 0.5*x)` with `x = t*rd.y*b`. Without this guard you get NaN or black horizon lines.
- **Precision.** Compute `exp(-(camPos.y-h)*b)` once per frame on the CPU and pass it as a uniform, as IQ notes. Use metres and world space, not view space, so height stays consistent.
- **Applying it consistently.**
  - Opaque, forward pass: apply the fog at the end of every lit shader. Don't use a separate full-screen pass, because a forward renderer already has `worldPos` per fragment and it avoids needing a depth reconstruction.
  - Transparent (alpha-blended): apply fog to the surface colour before blending. For additive particles, multiply the emitted colour by `T` instead of mixing toward the fog colour, otherwise they glow in the fog.
  - Water: fog the final water colour using the water surface position.
  - Sky: for the sky pixel, take `dist` to a fixed far distance, for example 20-50 km, or treat the sky as already containing the atmosphere and apply only the low "ground fog" layer near the horizon. Otherwise the horizon seam (distant terrain vs sky) shows. The usual practice is to make fog-at-far-distance equal sky-at-horizon, so mountains dissolve into the sky.
- **Cost.** About 2 `exp` plus about 30 ALU per layer per pixel. At 1080p with overdraw that is well under 0.1 ms. This is effectively free compared with texture-heavy work.
- **Optional volumetric fog (froxel).** This is not feasible as compute, but a froxel volume can be built with fragment shaders: render into the layers of a 3D texture (`glFramebufferTextureLayer`, one draw per slice, for example 160x90x64). Each texel samples the shadow map plus HG phase, then a second "integrate along Z" pass walks the slices. It is feasible, but roughly a 1-2 ms engineering project. For a story game, analytic height fog plus the god-ray pass below is likely enough.

### Gaps
- Wronski's AC4 volumetric fog talk (SIGGRAPH 2014) was fetched but the PDF text couldn't be extracted, so there are no verified froxel resolutions or timings.
- No primary source was found on how Unreal applies ExponentialHeightFog to translucency. It is believed to be per-vertex or per-pixel in the translucent material, but that is unverified.

---

## Sky: analytic models (Preetham, Hosek-Wilkie) vs Bruneton/Hillaire LUTs in GLSL 330, cheap 2D cloud layers, and sun disc limb darkening

### Takeaway
Hillaire's 2020 LUT method runs without compute: every LUT can be a fragment-shader pass into a small render target, as a WebGL port shows, and it gives physically based sunsets and aerial perspective that is consistent with the fog. For a stylised story game, a cheaper option is to keep the current procedural gradient but drive its colours from a tiny 2D sky-view LUT, or from a hand-tuned gradient keyed on sun elevation. Either way, the sky colour should feed the fog.

### Cited Findings
- Hillaire's "A Scalable and Production Ready Sky and Atmosphere Rendering Technique" (EGSR 2020) is used in Unreal Engine. The reference implementation (D3D11) includes the LUT ray-marcher (`RenderSkyRayMarching.hlsl`), a path tracer for ground truth, and Bruneton's 2017 precomputed model for comparison. It is MIT-licensed. — [sebh/UnrealEngineSkyAtmosphere](https://github.com/sebh/UnrealEngineSkyAtmosphere)
- The method scales "from mobile to high end PCs" by setting LUT resolution and sample count, and runs on devices from an iPhone 6s up. — summarised via search from [Hillaire SIGGRAPH 2020 slides](https://blog.selfshadow.com/publications/s2020-shading-course/hillaire/s2020_pbs_hillaire_slides.pdf) and [EGSR paper](https://diglib7.eg.org/bitstream/handle/10.1111/cgf14050/v39i4pp013-022.pdf). Neither PDF could be text-extracted here.
- Unreal's LUT set:
  - TransmittanceLUT: remaining sun illuminance at a point.
  - MultipleScatteringLUT.
  - FastSkyViewLUT: a latitude/longitude texture of ray-marched sky luminance around the viewpoint, applied only to sky pixels. Its size is set by the cvars `r.SkyAtmosphere.FastSkyLUT.Width` / `.Height`.
  - AerialPerspectiveLUT: froxels, a 3D texture whose memory grows quickly with size.
  - DistanceSkyLightLUT.
  - "LUTs exist so the sky doesn't need per-pixel ray marching at high resolutions."
  - Source: [Unreal docs, Sky Atmosphere](https://dev.epicgames.com/documentation/unreal-engine/sky-atmosphere-component-in-unreal-engine)
- WebGL fragment-shader implementation details:
  - Transmittance LUT is 250x64: x maps view zenith cosine mu from -1 to 1, y maps radius from the ground to the top of the atmosphere, and it stores `exp(-tau)`.
  - The sky-view LUT is parameterised by azimuth relative to the sun and elevation with a quadratic mapping, which puts more resolution near the horizon and avoids "blinking".
  - Rayleigh β = (0.0058, 0.0135, 0.0331) /km with phase `3/(16π)(1+mu²)`.
  - Mie scattering β = 0.003, scale height 1.2 km, with a Cornette-Shanks-style phase.
  - Ozone absorption = (0.00065, 0.00188, 0.00008).
  - Output goes through ACES tonemapping and then gamma 1/2.2.
  - Multi-scattering was skipped. The author saw some banding and flicker, and says compute "would have been great" but isn't required.
  - Source: [Maxime Heckel](https://blog.maximeheckel.com/posts/on-rendering-the-sky-sunsets-and-planets/)
- FlightGear's HDR pipeline ships a GLSL fragment shader, `atmos-sky-view.frag`, that implements Hillaire's sky-view LUT. This is a real fragment-shader-only production port. — [FlightGear fgdata](https://git.nayala.duckdns.org/fly/fgdata/src/commit/760db3ba6d7fa4b858dc06feedca848e5b8b88ac/Shaders/HDR/atmos-sky-view.frag). The file couldn't be fetched because of a TLS error.
- Frostbite (Hillaire 2016) reported sky and aerial perspective rendering at 0.42 ms on Xbox One at 720p. This is the earlier Bruneton-style approach. — [Frostbite 2016 course notes](https://media.contentapi.ea.com/content/dam/eacom/frostbite/files/s2016_pbs_frostbite_sky_clouds.pdf), figure from a search summary and not verified in the PDF.

### Inferences
- **Feasibility in GLSL 330.** All of Hillaire's LUTs can be built with fragment shaders.
  - Transmittance LUT, about 256x64 RGBA16F, is a full-screen-quad pass. It only depends on atmosphere parameters, so build it once, or again when they change.
  - Multi-scattering LUT, about 32x32: in the paper it is a compute pass with a 64-direction integral per texel. As a fragment pass, loop over 64 directions in-shader. It is tiny, so even 64 x 20 steps per texel is fine, and it only needs rebuilding when parameters change.
  - Sky-view LUT, about 192x108 RGBA16F: rebuild every frame (or when the sun or camera height changes) with about 30 ray-march steps per texel. That is about 20k texels x 30 steps, which is negligible (<0.05 ms est.).
  - Sky pixels then do one bilinear fetch plus the sun disc.
  - Aerial perspective, 32x32x32 3D texture: render into each layer of a `GL_TEXTURE_3D` with `glFramebufferTextureLayer` (32 draws). Alternatively use Heckel's per-pixel 2D approach, but at half or quarter resolution, because full-res per-pixel marching is the expensive part.
  - The LUT sizes and step counts above come from memory of the paper and need checking against it. Heckel's 250x64 transmittance LUT corroborates the order of magnitude.
- **Per-pixel analytic models.** Preetham (1999) and Hosek-Wilkie (2012) are cheap closed-form sky-dome formulas, about 50-100 ALU per pixel, with no LUTs.
  - Downsides: they only describe the sky as seen from the ground (no aerial perspective, no altitude), Preetham's sunsets are known to be poor, and Hosek-Wilkie needs its coefficient tables (about 9 coefficients x 3 channels, fitted per turbidity and albedo) uploaded as uniforms, interpolated on the CPU per sun elevation.
  - They are feasible per-pixel at any resolution (<0.1 ms), but they don't give fog matching for free.
  - These claims are from general knowledge; no source was fetched in this session.
- **Recommendation for Relic.** Story game, jungle/boat, PS1-cartoony leanings in memory: an artist-controllable sky is better than a physically correct one.
  - A pragmatic upgrade is to keep the gradient sky, but make zenith, horizon and sun-glow colours curves keyed on sun elevation, and feed the same horizon colour and sun lobe into the fog include (see the fog section).
  - Implement Hillaire only if dynamic time of day or flying altitude matters.
- **Cheap 2D cloud layers.** Project the view ray onto a plane at cloud height, for example `uv = rd.xz / max(rd.y, 0.05) * scale`. Then sample 2-4 octaves of fbm noise from a tileable noise texture, which is much cheaper than ALU noise, and scroll it with wind.
  - Light it by sampling the noise again offset toward the sun (one or two taps) for a cheap "silver lining" and self-shadow.
  - Fade by `smoothstep(0, 0.1, rd.y)` toward the horizon and blend toward the fog colour.
  - Cost is about 4-8 texture fetches per sky pixel, roughly <0.2 ms at 1080p. Using textures instead of procedural ALU fbm is the main saving over the current shader.
- **Sun disc and limb darkening.**
  - Disc: `smoothstep(cos(r_outer), cos(r_inner), dot(rd, sunDir))`, with the angular radius about 0.27° real; games often exaggerate to 1-2°.
  - Limb darkening: with `mu = sqrt(1 - (angle/radius)²)` across the disc, multiply by `1 - u*(1 - mu)` with u ≈ 0.6, or the 5th-order Neckel-Labs polynomial used in Bruneton and Hillaire demos.
  - Multiply the disc by the transmittance toward the sun so it reddens at sunset, and keep it HDR (>1) so bloom and god rays pick it up.
  - Neither formula was verified against a source in this session.

### Gaps
- The exact LUT resolutions, sample counts and console/PC timings from Hillaire 2020 are unverified: the PDFs couldn't be extracted (403 or compressed) and Unreal's docs don't give defaults.
- IQ's cloud/sky article and the Hosek-Wilkie paper were not fetched, so their specific formulas aren't cited here.

---

## God rays / light shafts: screen-space radial blur vs raymarched shadow-map volumetrics, and how forward renderers do it without compute

### Takeaway
Keep the screen-space radial blur (Mitchell, GPU Gems 3 ch.13). It is cheap and fits a sun-dominant outdoor game, but it needs an occlusion pre-pass, a guard band, and a fade as the sun leaves the screen or goes behind the camera. The physically better upgrade is a half-resolution ray march through the sun's shadow map with per-pixel dither or jitter and a bilateral or bilinear upsample. It is memory-bound by shadow-map fetches, so budget it carefully.

### Cited Findings
- GPU Gems 3 ch.13 (Mitchell) works like this:
  - March from each pixel toward the light's screen position for NUM_SAMPLES steps: `deltaTexCoord *= 1.0/NUM_SAMPLES * Density`.
  - Each sample is scaled: `sample *= illuminationDecay * Weight; illuminationDecay *= Decay;`, and the output is `color * Exposure`.
  - Occluders are rendered black and untextured in a pre-pass, with the bright light/sky behind them, and the result is blended additively.
  - The source can be downsampled (bilinear is sufficient), and sampling can run at lower resolution with stochastic offsets to break up regular patterns.
  - Source: [GPU Gems 3 ch.13](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)
- Known artefacts of the radial blur:
  - As the light goes off-screen toward 90°, sample separation blows up. Fixes: clamp the light position to a guard band or fade the effect.
  - Flicker at screen borders because shafts come from outside the visible samples. Fix: render an extended region.
  - Background shafts appear in front of foreground objects when the light is near.
  - Streaks from textured occluders. Fix: the occlusion pre-pass, or lower texture contrast.
  - Source: [GPU Gems 3 ch.13](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)
- NVIDIA's GDC 2016 volumetric scattering work upsamples the accumulated inscatter and adds it to the scene. At half resolution, plain bilinear looked better than bilateral, whose hard edges were worse than a slight blur. At quarter resolution bilateral became preferable. — [NVIDIA, Fast Flexible Physically-Based Volumetric Light Scattering (GDC 2016 notes)](https://developer.download.nvidia.com/gameworks/events/GDC2016/Fast%20Flexible%20Physically-Based%20Volumetric%20Light%20Scattering%20-%20Notes.pdf)
- A developer on the Unreal forum reported that shadow-map ray-marched light scattering is memory-bound (shadow-map fetches every step, with random reads causing cache stalls), "under 5 or 6 ms" on console, and "not free". This is anecdotal. — [Unreal forums](https://forums.unrealengine.com/t/first-pass-realtime-volumetric-light-scattering/37403)
- three-good-godrays (a WebGL library, so no compute) ray-marches the shadow map. It offers step-count quality control, quarter-resolution rendering, a bilateral blur, and an "adaptive steps" mode that ties step count to the shadow-map texel size. — [three-good-godrays d.ts](https://cdn.jsdelivr.net/npm/three-good-godrays@0.12.0/build/three-good-godrays.d.ts)
- In Unreal, visible side-on shafts need a near-isotropic phase (g ≈ 0). Strongly forward g ≈ 0.9 concentrates them toward the sun. — [Unreal docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/exponential-height-fog-in-unreal-engine)

### Inferences
- **Improving the existing radial pass.** This is the cheapest win.
  1. Build the occlusion mask from the depth buffer, not a re-render: `mask = (depth == far) ? skyLuminance * sunDiscGlow : 0`, at half or quarter resolution.
  2. Use 32-64 samples with a per-pixel blue-noise or interleaved-gradient-noise start offset, then a small blur. This removes banding.
  3. Multiply by `saturate(dot(camForward, sunDir))` and a screen-edge fade.
  4. Tint by sun colour and modulate by fog density, so shafts appear more in hazy scenes.
  - Cost at quarter res (480x270, about 130k px) x 48 taps is about 6 M fetches, roughly 0.1-0.2 ms plus the upsample.
- **Raymarched shadow-map shafts.** This is the "AAA without compute" path (estimates).
  - At half res (960x540, about 0.5 M px), march from the camera to `min(sceneDepth, maxDist)` in 16-32 steps.
  - Each step samples the sun's cascaded shadow map (one hardware PCF tap via `sampler2DShadow`) and accumulates `T * phaseHG(g) * sunColor * shadow * σs * dt`, using the same density function as the analytic height fog.
  - Jitter the start by blue or IGN noise, plus a frame index if TAA exists. If there is no TAA, use a 4x4 Bayer pattern followed by a depth-aware blur.
  - Upsample bilinearly (half res) or bilaterally (quarter res), following NVIDIA.
  - About 0.5 M px x 24 steps is about 12 M shadow fetches. On a mid GPU expect about 0.7-1.5 ms, dominated by shadow-map cache misses.
  - Halve the steps by limiting `maxDist` to the shadow cascade range (beyond it, use analytic fog only).
- **Consistency with fog.** The ray-marched inscatter should replace the directional-lobe term of the analytic fog within the march distance, otherwise the sun lobe is double-counted. Beyond it, fall back to the analytic term.
- **Jungle specifics.** Canopy gaps are the classic god-ray shot. The shadow-map march gives correct shafts from leaves even when the sun is off-screen, which the radial blur can't do. That is the main reason to upgrade for the jungle level. The boat/ocean level is fine with radial blur.

### Gaps
- No trustworthy published ms numbers were found for half-res shadow-map marching in a forward renderer on PC. Measure with `--profile`.
- Frostbite 2015 "Physically Based and Unified Volumetric Rendering" (Hillaire) wasn't fetched. It is a compute froxel design, so it isn't directly portable.

---

## Water: waves (Gerstner vs sum of sines), detail normals, Fresnel, refraction and depth absorption, reflections, foam, rivers with flow maps

### Takeaway
Upgrade the ocean to four to eight Gerstner waves in the vertex shader with analytic normals, plus two scrolling detail normal or derivative maps in the fragment shader. Then add a "scene colour + depth copy" pass before drawing water. That enables refraction, Beer-Lambert depth colour and shore fade, depth-intersection foam, and soft edges. Reflections should be sky-only (from the sky shader or LUT) plus optional SSR. Rivers use the two-phase flow-map technique with derivative maps. All of this is fragment and vertex work in GLSL 330.

### Cited Findings
- GPU Gems 1 ch.1 (Finch):
  - Each wave has wavelength L, amplitude A, speed S and direction D, with `w = 2π/L` and phase `φ = S·2π/L`. (The extracted text dropped π; the formula is standard.)
  - An exponentiated-sine variant raises an offset sine to power k to sharpen crests.
  - Gerstner waves add lateral displacement with steepness Q. Q=0 is a sine, and `Q_i = 1/(w_i A_i)` is the sharpest crest.
  - Artist-normalised: `Q_i = Q/(w_i A_i × numWaves)`, and `Σ Q_i w_i A_i ≤ 1` avoids loops.
  - Tangent, binormal and normal have closed forms that are "quite efficient to compute".
  - The chapter uses 4 geometric waves plus about 15 texture-space waves rendered into a 256x256 normal map, at "negligible" fill cost.
  - Wavelengths are picked randomly between 0.5x and 2x a median, with amplitude/wavelength held constant and directions within an angle of the wind.
  - Waves are attenuated by mesh edge length to avoid aliasing (full at 4x edge length, zero at 2x).
  - Source: [GPU Gems 1 ch.1](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models)
- Depth-based water colour and refraction (Catlike Coding):
  - Water depth along the view is `backgroundDepth(linear, from the depth texture) - surfaceDepth`, and `fogFactor = exp2(-density * depthDifference)`, then `lerp(waterFogColor, backgroundColor, fogFactor)`.
  - Refraction offsets the grabbed-colour UV by `tangentNormal.xy * strength`, corrected for aspect ratio and scaled by `saturate(depthDifference)` so it fades near contact.
  - If the offset sample lands in front of the water (negative depth difference), revert to the un-offset UV. This avoids foreground objects bleeding into the refraction.
  - Source: [Catlike Coding, Looking Through Water](https://catlikecoding.com/unity/tutorials/flow/looking-through-water/)
- Flow maps (the Valve/Portal 2 technique, as tutorialised by Catlike):
  - Two UV phases offset by 0.5: `progress = frac(time + phaseOffset)`.
  - Triangle-wave weights `1 - abs(1 - 2*progress)` that sum to 1.
  - Per-pixel time offset from low-frequency noise in the flow map's alpha, which hides synchronised pulsing.
  - A per-phase UV "jump" (≤0.25, ideally 0.2-0.25) to stop visible sliding.
  - Tiling is applied after the flow displacement.
  - Flow strength and speed are scaled separately.
  - Derivative maps are preferred over normal maps for blending, giving `normalize(float3(-(dhA.xy + dhB.xy), 1))`, with wave height scaled by flow speed stored in the B channel.
  - Source: [Catlike Coding, Texture Distortion](https://catlikecoding.com/unity/tutorials/flow/texture-distortion/)
- Sea of Thieves (SIGGRAPH 2018):
  - The ocean is an FFT (Tessendorf) simulation.
  - Colour comes from scattering approximations blending deep and subsurface tones by view angle, sun direction and a wave-peak mask from FFT chop.
  - Foam generation is modulated by sea state (calm, normal, stormy), with foam where objects intersect, via depth comparisons in a camera-centred window.
  - Secondary sources say they did not use PBR shading for water.
  - Source: [Ang et al., The Technical Art of Sea of Thieves](https://history.siggraph.org/wp-content/uploads/2022/09/2018-Talks-Ang_The-Technical-Art-of-Sea-of-Thieves.pdf) (via a search summary)
- Naughty Dog's water (GDC 2012, Gonzalez-Ochoa) has three systems: non-LOD meshes for rivers, lakes and puddles; hierarchical LOD with displacement for oceans; and particle-based skinning. It uses a flow shader and bump-jittered normals with refraction and depth-based colouring. Uncharted 4 rapids used wave particles (Yuksel et al. 2007), described as cheap and stackable. — [GDC Vault, Water Technology of Uncharted](https://gdcvault.com/play/1015517/Water-Technology-of); [Technical Art of Uncharted 4](https://advances.realtimerendering.com/other/2016/naughty_dog) (via a search summary)

### Inferences
- **Waves.**
  - Sum of sines with analytic derivative normals is cheapest and fine for calm or stylised water. Gerstner gives the sharp crests and flat troughs that read as "ocean".
  - Use 4-8 Gerstner waves in the vertex shader. Compute the normal analytically from the same sum, not from neighbour vertices.
  - Keep `Σ Q_i w_i A_i ≤ 1`.
  - Give the CPU the same function (C#) so the boat buoyancy samples identical heights. Use the same `Clock` time to keep replays deterministic, since the project rules route time through `Clock`.
  - Gotcha: Gerstner displaces xz, so a C# height query at (x,z) needs 2-3 fixed-point iterations to invert the horizontal offset.
  - Cost: 8 waves x about 20 ALU per vertex on a 256x256 grid (65k verts) is trivial. Fragment cost dominates.
- **Detail normals.** Use two or three tileable normal or derivative maps scrolling in different directions at different scales. Blend derivatives by summing, like the flow-map formula, rather than averaging normals. Fade the detail with distance, or bias the mip, to avoid shimmer. That is about 2-3 fetches per pixel.
- **Fresnel.** Schlick: `F = F0 + (1-F0)*pow(1 - saturate(dot(N,V)), 5)` with F0 = 0.02 for water. Use the detail normal but clamp `dot(N,V)` to avoid sparkly black at grazing angles. Many games bias F toward 1 at distance so far water mirrors the sky.
- **Scene colour and depth copy (required for refraction, absorption and foam).**
  - After opaque and before water/transparent, blit the colour attachment to a second texture with `glBlitFramebuffer`, or render opaque into an FBO with a depth texture attachment and sample that.
  - In Raylib-cs: create a RenderTexture with a depth *texture*, not a renderbuffer. Stock `LoadRenderTexture` uses a depth renderbuffer, so you need a custom FBO via rlgl `rlLoadTextureDepth(w,h,false)`.
  - A 1080p RGBA8 blit is about 8 MB copy, about 0.05-0.1 ms.
  - Sample at `gl_FragCoord.xy / screenSize`, then linearise depth: `z = near*far/(far - d*(far-near))` for a [0,1] depth texture.
- **Absorption and shore.**
  - Per-channel Beer-Lambert: `T = exp(-absorb.rgb * waterDepth)`, with absorb for example (0.45, 0.09, 0.06)/m-ish so red dies first. These are illustrative values to tune.
  - `refracted = sceneCol*T + scatterColor*(1-T)`.
  - Shore fade: `alpha = saturate(waterDepth / fadeDist)`.
  - Using view-ray depth vs vertical depth: the view-ray difference exaggerates at grazing angles, so for shore effects reconstruct world positions and use vertical depth `surface.y - bottom.y`.
- **Reflections, cheapest first.**
  1. Sky-only: sample the sky function or sky-view LUT with `reflect(-V,N)`, plus the sun specular (GGX or Blinn with a high exponent, HDR so bloom catches it). About free. For the open ocean this is most of the look.
  2. SSR: ray-march the copied depth in screen space (16-32 steps plus 4 binary-refine steps), fall back to sky where it misses or leaves the screen, and fade at the edges. It catches boats and shore trees. About 0.5-1.5 ms at 1080p full res on water pixels, roughly half with half-res. Artefacts: missing off-screen objects and holes behind foreground objects.
  3. Planar reflection: re-render the scene mirrored with a clip plane (`gl_ClipDistance` is in GL 3.3) into a half-res target. This is exact but doubles draw cost. It is only viable for one flat water height, such as a river or lake, and a wavy ocean breaks the planar assumption. Offset the UV by normal.xy.
  - For Relic: sky plus sun everywhere, SSR optional, and planar only if a mirror-calm pool is a story beat.
- **Foam.**
  - (a) Crest foam: in Gerstner, use the Jacobian or the sum of `Q_i w_i A_i sin(...)`, or simply height above a threshold, as a mask, multiplied by a scrolling foam texture.
  - (b) Shoreline and intersection foam: `1 - saturate(waterDepth / foamDist)`, multiplied by noise and thresholded (`step(noise, mask)`) so it breaks into blobs rather than a clean band. Animate it with time. This is the Sea of Thieves "depth comparison" idea, and it also gives foam around the boat hull and rocks for free.
  - (c) Distance fade, so foam texture doesn't alias.
- **Rivers.**
  - Author a flow map (RG = direction, B = speed, A = noise) painted in the editor or derived from the river spline tangent.
  - Use the two-phase blend with jump, plus derivative maps for normals.
  - Apply the same refraction, absorption and foam code. Raise foam where speed is high, or near rocks via intersection depth.
  - Cost: 2 phases x (1 flow fetch + 2 detail fetches) is about 5 fetches.
- **Fog on water.** Apply the shared `applyFog` after the water shading. For underwater sight lines, the absorption already acts as fog.
- **Estimated total water cost at 1080p**, with water covering about 50% of the screen: vertex negligible, fragment about 12-15 fetches plus about 150 ALU, roughly 0.5-1 ms without SSR and about 1.5-2.5 ms with SSR.

### Gaps
- The Valve "Water Flow in Portal 2" slides (Vlachos, SIGGRAPH 2010) were downloaded but couldn't be rendered or extracted. The flow-map mechanics above come from Catlike's tutorial, not Valve's primary deck. Valve-specific numbers (cycle length, flow-map resolution, Houdini authoring) are unverified.
- Assassin's Creed IV water was not researched (no source found or fetched).
- No measured SSR or planar-reflection timings were found for GL 3.3 forward renderers. The ms numbers are estimates and should be verified with `--profile`.
- Uncharted and Sea of Thieves details are from search summaries of the talks, not the primary PDFs.
