# PBR surface shading and foliage shading for a GLSL 330 forward renderer (Relic Engine)

Context assumed: Raylib-cs, OpenGL 3.3 core, forward rendering, one directional sun with a shadow map, a few point lights, vertex-coloured procedural models, triplanar-textured ground/rock/stone with normal maps, ~2,700 instanced foliage cards/models, ~100 trees. No compute shaders, no G-buffer.

Source-quality note: Filament's documentation and Ben Golus's example repo were read directly this session. Several other primary sources (Unreal blog, Golus's Medium articles, the Frostbite translucency talk) returned 403/404 or image-only slides; where code below comes from memory of those sources rather than a fetched page, it is marked **(recalled, not re-verified this session)**.

---

## 1. Direct-lighting BRDF: GGX + Smith height-correlated + Schlick; Lambert vs Burley; roughness remap; energy conservation

### Takeaway
Use Filament's "standard model" exactly: GGX/Trowbridge-Reitz NDF, Smith-GGX height-correlated visibility, Schlick Fresnel, **Lambert** diffuse (Burley is not worth its cost and is not energy-conserving as written), with perceptual roughness squared to get alpha and a minimum-roughness clamp. For a sun + a few point lights in fp32 desktop GLSL this costs on the order of a few dozen ALU ops per light, which is negligible next to texture fetches.

### Cited Findings
- GGX NDF (Filament Listing 1): `float a = NoH * roughness; float k = roughness / (1.0 - NoH * NoH + a * a); return k * k * (1.0 / PI);` — [Filament PBR doc](https://google.github.io/filament/main/filament.html)
- Half-precision-safe GGX (Listing 2) computes `1 - NoH^2` as `dot(NxH, NxH)` with `vec3 NxH = cross(n, h);` (Lagrange's identity, n and h unit vectors). This avoids catastrophic cancellation of `1 - NoH*NoH` when NoH is close to 1 (the highlight centre). — [Filament](https://google.github.io/filament/main/filament.html)
- Smith-GGX height-correlated visibility (Listing 3): `float a2 = a*a; float GGXV = NoL * sqrt(NoV*NoV*(1.0-a2)+a2); float GGXL = NoV * sqrt(NoL*NoL*(1.0-a2)+a2); return 0.5 / (GGXV + GGXL);` Note this returns V = G/(4·NoL·NoV), so the specular lobe is simply `D * V * F` (no extra division). — [Filament](https://google.github.io/filament/main/filament.html)
- Fast variant (Listing 4) removes both sqrt: `GGXV = NoL * (NoV*(1.0-a)+a)` (and symmetric GGXL); Filament calls it "mathematically wrong" but adequate for mobile. — [Filament](https://google.github.io/filament/main/filament.html)
- Schlick Fresnel (Listing 5): `return f0 + (vec3(f90) - f0) * pow(1.0 - u, 5.0);` where u = LoH (direct light); scalar f90=1 form: `float f = pow(1.0 - u, 5.0); return f + f0 * (1.0 - f);` — [Filament](https://google.github.io/filament/main/filament.html)
- Lambert diffuse is `1/PI`. Burley: `f90 = 0.5 + 2.0*roughness*LoH*LoH; lightScatter = F_Schlick(NoL,1,f90); viewScatter = F_Schlick(NoV,1,f90); return lightScatter*viewScatter*(1/PI);` Filament judged Burley's retro-reflection quality gain not worth the extra cost by default, and notes "the Disney diffuse BRDF is not energy conserving as expressed here." — [Filament](https://google.github.io/filament/main/filament.html)
- Roughness remapping: alpha = perceptualRoughness². Filament clamps roughness ("we must clamp the roughness to 0.089") so 1/roughness⁴ stays representable in fp16. — [Filament](https://google.github.io/filament/main/filament.html)
- Dielectric f0 from a 0–1 "reflectance" parameter: `f0 = 0.16 * reflectance * reflectance * (1.0 - metallic) + baseColor * metallic;` default reflectance 0.5 (= 4% f0) "if you cannot find a proper value". — [Filament](https://google.github.io/filament/main/filament.html)
- Diffuse colour = baseColor·(1−metallic) (metals have no diffuse) — standard metallic workflow per [Filament](https://google.github.io/filament/main/filament.html).
- Multiple-scattering energy compensation: `vec3 energyCompensation = 1.0 + f0 * (1.0 / dfg.y - 1.0); Fr *= energyCompensation;` (from Lagarde/Golubev; needs the DFG LUT's `dfg.y`). Filament states the analytic DFG approximations (Karis14, Narkowicz14) "are not compatible with the energy compensation term". — [Filament](https://google.github.io/filament/main/filament.html)
- Punctual light distance falloff (Karis 2013 windowed inverse-square, as in Filament): `float factor = distanceSquare * lightInvRadius * lightInvRadius; float smoothFactor = max(1.0 - factor * factor, 0.0); return (smoothFactor * smoothFactor) / max(distanceSquare, 1e-4);` Punctual lights treated as 1 cm spheres. — [Filament](https://google.github.io/filament/main/filament.html)

### Reference GLSL 330 (assembled from the Filament listings above)
```glsl
const float PI = 3.14159265359;
float D_GGX(float NoH, float a, vec3 n, vec3 h) {
    vec3 NxH = cross(n, h);                 // 1 - NoH^2, precision-safe
    float k = a / (dot(NxH, NxH) + NoH*NoH*a*a);
    return k * k * (1.0 / PI);
}
float V_SmithGGXCorrelated(float NoV, float NoL, float a) {
    float a2 = a * a;
    float GGXL = NoV * sqrt(NoL * NoL * (1.0 - a2) + a2);
    float GGXV = NoL * sqrt(NoV * NoV * (1.0 - a2) + a2);
    return 0.5 / (GGXV + GGXL);
}
vec3 F_Schlick(float u, vec3 f0) { float f = pow(1.0 - u, 5.0); return f + f0 * (1.0 - f); }

vec3 shadeLight(vec3 n, vec3 v, vec3 l, vec3 lightRadiance,
                vec3 baseColor, float metallic, float perceptualRough, float reflectance) {
    vec3  h   = normalize(v + l);
    float NoV = abs(dot(n, v)) + 1e-5;      // Filament's guard against NoV=0 artifacts
    float NoL = clamp(dot(n, l), 0.0, 1.0);
    float NoH = clamp(dot(n, h), 0.0, 1.0);
    float LoH = clamp(dot(l, h), 0.0, 1.0);
    float pr  = clamp(perceptualRough, 0.045, 1.0);   // see Inferences re: clamp value
    float a   = pr * pr;
    vec3  f0  = 0.16 * reflectance * reflectance * (1.0 - metallic) + baseColor * metallic;
    vec3  Fr  = D_GGX(NoH, a, n, h) * V_SmithGGXCorrelated(NoV, NoL, a) * F_Schlick(LoH, f0);
    vec3  Fd  = baseColor * (1.0 - metallic) * (1.0 / PI);
    return (Fd + Fr) * lightRadiance * NoL;  // lightRadiance includes shadow & attenuation
}
```

### Inferences
- For Relic Engine's vertex-coloured models, most surfaces are dielectric: metallic=0, reflectance=0.5, and only roughness varies (per-vertex or per-material). That collapses f0 to a constant 0.04 and makes the BRDF very cheap.
- On desktop fp32, the 0.089 clamp is fp16-motivated; a smaller floor (~0.045, which I believe Filament uses on desktop builds — not verified this session) keeps very glossy wet stone possible while avoiding sub-pixel "fireflies". Clamp regardless, because roughness→0 with a punctual light gives an infinitely thin highlight that aliases badly.
- Energy compensation without the DFG LUT: since Filament says the analytic DFG approximations aren't compatible with its formula, either (a) skip multiscatter compensation (the loss is mostly visible on rough metals, rare in a jungle scene), or (b) bake Filament's 2D DFG LUT offline into a small RG16F texture (e.g. 64×64 or 128×128) and sample it once per pixel — one extra fetch, then you get both correct split-sum ambient specular and energy compensation. (b) is cheap and fully GLSL 330 compatible (LUT generated on CPU at startup or shipped as a file).
- Per-light cost estimate (inference from op counts in the listings): GGX ~8 ops, correlated Smith 2 sqrt + ~8 ops, Schlick ~5 ops, normalize(v+l) 1 rsqrt; roughly 30–40 ALU per light. With 1 sun + ≤4 point lights this is under ~200 ALU per pixel, cheap on any GPU from the GL 3.3 era onward; the shadow-map PCF taps will cost more than the BRDF.
- Skip point lights per pixel with a distance check (`if (distanceSquare > radius²) continue;`) — the Filament windowed falloff reaches exactly zero at the radius, which makes this branch correct.

### Gaps
- Could not read Karis's SIGGRAPH 2013 UE4 course notes or "Moving Frostbite to PBR" directly this session; Frostbite's use of a renormalised Disney diffuse (energy-normalised Burley) is from memory and not re-verified. Filament's position (Lambert by default) is verified.
- No measured ms timings for the BRDF on specific GPUs were found; costs above are op-count estimates.

---

## 2. Ambient / indirect without IBL probes

### Takeaway
Replace flat ambient with (a) L1 or L2 spherical-harmonics irradiance projected on the CPU from the procedural sky (plus a ground bounce colour), for diffuse, and (b) for specular, sample the procedural sky colour in the reflection direction (or a roughness-blurred SH approximation) and weight it with Karis's analytic EnvBRDFApprox, then apply Lagarde specular occlusion from AO and Filament's horizon occlusion. This is ~20–40 ALU per pixel and fixes the "everything looks flat in shadow" look that dominates outdoor scenes where most pixels are lit by sky, not sun.

### Cited Findings
- Hemisphere ambient as used in Crysis's low-spec path: `lerp(cAmbient * 0.5f, cAmbient, saturate(vNormal.z * 0.5f + 0.5f))` (z-up). — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- SH irradiance: "only 4 or 9 coefficients (i.e.: 2 or 3 bands) are enough" for the cosine lobe; 2 bands can be evaluated as "a single (4×4) matrix-by-vector multiply"; the 9-term version includes terms like `sphericalHarmonics[6] * (3.0 * n.z * n.z - 1.0)`. Filament's shader comment: "We can use only the first 2 bands for better performance." — [Filament](https://google.github.io/filament/main/filament.html)
- Specular occlusion from AO (Lagarde): `return clamp(pow(NoV + ao, exp2(-16.0 * roughness - 1.0)) - 1.0 + ao, 0.0, 1.0);` — returns AO unchanged for rough surfaces, weaker occlusion at normal incidence and stronger at grazing for smooth ones. — [Filament](https://google.github.io/filament/main/filament.html)
- Horizon specular occlusion: `float horizon = min(1.0 + dot(r, n), 1.0); indirectSpecular *= horizon * horizon;` — kills reflections pointing below the surface (common with normal maps). — [Filament](https://google.github.io/filament/main/filament.html)
- Karis's analytic environment BRDF (replacement for the split-sum DFG LUT, built for UE4's BRDF/roughness mapping): `c0 = (-1, -0.0275, -0.572, 0.022)`, `c1 = (1, 0.0425, 1.04, -0.04)`, plus a 2-component non-metal variant equivalent to `EnvBRDFApprox(0.04, Roughness, NoV)`. — [Karis, "Physically Based Shading on Mobile" (UE blog, 2014)](https://www.unrealengine.com/en-US/blog/physically-based-shading-on-mobile) (page itself returned 403; constants confirmed via search snippet). A Unity forum thread notes these fits are tied to Unreal's BRDF/roughness mapping. — [Unity discussions](https://discussions.unity.com/t/better-environment-brdf-approximation/826997)
- Filament notes Karis14 is based on Lazarov13 and cites Narkowicz14 as another analytic approximation; neither is compatible with its multiscatter energy compensation. — [Filament](https://google.github.io/filament/main/filament.html)

### Reference GLSL 330
```glsl
// Full function body (recalled, not re-verified this session; constants match the cited snippet)
vec3 EnvBRDFApprox(vec3 specColor, float roughness, float NoV) {
    const vec4 c0 = vec4(-1.0, -0.0275, -0.572, 0.022);
    const vec4 c1 = vec4( 1.0,  0.0425,  1.04, -0.04);
    vec4 r = roughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28 * NoV)) * r.x + r.y;
    vec2 AB = vec2(-1.04, 1.04) * a004 + r.zw;
    return specColor * AB.x + AB.y;
}
uniform vec4 uSH[9];   // L2 irradiance coefficients (premultiplied by band constants, include 1/PI)
vec3 irradianceSH(vec3 n) {           // order must match the CPU projection's basis
    return max(uSH[0].rgb
      + uSH[1].rgb*n.y + uSH[2].rgb*n.z + uSH[3].rgb*n.x
      + uSH[4].rgb*(n.y*n.x) + uSH[5].rgb*(n.y*n.z) + uSH[6].rgb*(3.0*n.z*n.z - 1.0)
      + uSH[7].rgb*(n.z*n.x) + uSH[8].rgb*(n.x*n.x - n.y*n.y), 0.0);
}
// ambient:
// vec3 diffAmb = irradianceSH(n) * diffuseColor * ao;
// vec3 r = reflect(-v, n);
// vec3 specAmb = skyRadiance(r, roughness) * EnvBRDFApprox(f0, perceptualRough, NoV)
//              * specOcclusion(NoV, ao, a) * horizon^2;
```

### Inferences
- How to get SH without probes: on the CPU (once per time-of-day change), evaluate the same procedural sky function the sky dome uses over a few hundred to a few thousand directions on the sphere (lower hemisphere = ground/bounce colour, e.g. albedo of jungle floor × sun irradiance × ~0.3), project onto 9 SH basis functions, convolve with the cosine lobe (band factors π, 2π/3, π/4) and upload 9 vec3 uniforms. Zero GPU cost besides the 9-term evaluation (~15 MADs).
- L1 (4 coefficients) already captures the dominant sky-above/ground-below gradient and sun-side bias; L2 adds sky-horizon brightening and a clearer colour split. For a jungle under canopy, L1 + good AO is probably indistinguishable from L2; L2 is cheap enough to just use.
- "Sky radiance at r, blurred by roughness" without a cubemap: options in increasing cost (all inference): (1) lerp between the analytic sky colour at r (sharp) and `irradianceSH(r)` (fully rough) by roughness; (2) bake the procedural sky to a small cubemap once on the CPU/GPU via render-to-texture with mips (GL 3.3 supports `glGenerateMipmap` on cubemaps and `textureLod`), then `textureLod(sky, r, roughness*maxMip)` — not true GGX prefiltering but far better than nothing. In a jungle the "sky" seen in reflections is mostly canopy, so darkening specular ambient with AO / a canopy-occlusion term matters more than reflection accuracy.
- Improvement vs flat ambient (qualitative, inference): flat ambient makes shaded sides of rocks/trees identical in colour regardless of facing; SH gives blue-ish up-facing and green/brown down-facing tints, which reads as "grounded" and is one of the cheapest large visual wins. Specular ambient with Fresnel (EnvBRDFApprox) adds the grazing-angle sheen on wet rock and leaves that flat ambient lacks entirely.
- Ambient must be multiplied by AO (vertex-colour AO on procedural models, baked AO in textures); specular occlusion keeps glossy rock crevices from glowing.

### Gaps
- No quantitative (perceptual/metric) comparison of flat vs hemisphere vs SH ambient was found.
- Could not fetch the Unreal blog page to verify every line of the EnvBRDFApprox body; c0/c1 are confirmed by the search snippet only.

---

## 3. Triplanar mapping with normal maps (Golus), blend sharpness, sample cost, height blending

### Takeaway
Use Golus's "Whiteout" (or RNM) triplanar normal blend: sample each axis's tangent-space normal, flip X by the axis sign so negative faces aren't mirrored, combine with the swizzled world normal, swizzle back (zyx / xzy / xyz), weight, sum, normalize. Blend weights = |N|^k normalised (k≈4). It costs 3× the fetches of planar mapping (albedo+normal+maybe roughness = 6–9 fetches); recover most of that by skipping axes with near-zero weight, or consider biplanar mapping (2 axes).

### Cited Findings
- Golus's example repo contains separate shaders for Naive, GPU Gems 3, UDN, Whiteout, RNM, Swizzle, reconstructed tangents/bitangents and derivative cotangent approaches — i.e. he compares all common methods. — [bgolus/Normal-Mapping-for-a-Triplanar-Shader](https://github.com/bgolus/Normal-Mapping-for-a-Triplanar-Shader)
- Whiteout shader structure (read from repo): blend weights = abs(worldNormal) raised to the 4th power, normalised with `triblend /= max(dot(triblend, half3(1,1,1)), 0.0001);`; UVs: X uses zy, Y uses xz, Z uses xy of world position; per-axis sign from the world normal flips the U coordinate (when `TRIPLANAR_CORRECT_PROJECTED_U` is defined) and the tangent normal's X; Whiteout = tangent XY added to world normal's swizzled XY, tangent Z multiplied by the world normal's component on that axis; swizzle back zyx, xzy, xyz; weight, sum, normalize. — [TriplanarWhiteout.shader](https://raw.githubusercontent.com/bgolus/Normal-Mapping-for-a-Triplanar-Shader/master/TriplanarWhiteout.shader)
- RNM version: `axisSign = worldNormal < 0 ? -1 : 1`, flips U and tangent X, blends with `blend_rnm`, then multiplies the result Z by the sign before swizzling back. — [TriplanarRNM.shader](https://raw.githubusercontent.com/bgolus/Normal-Mapping-for-a-Triplanar-Shader/master/TriplanarRNM.shader)
- Golus's article says the common naive "solution" is to just use the mesh tangents (which is wrong because the projections' tangent frames are unrelated to the mesh's). — [Golus, Medium](https://bgolus.medium.com/normal-mapping-for-a-triplanar-shader-10bf39dca05a) (via search snippet; page 403)
- RNM is described on the Self Shadow forum as a perfect fit for triplanar: swizzle vertex normals to match the normal map, blend, swizzle back. — [Self Shadow "Blending in Detail" discussion](https://discourse.selfshadow.com/t/blending-in-detail/21?page=3)

### Reference GLSL 330 (port of the Whiteout structure; world-space, no mesh tangents needed)
```glsl
vec3 triplanarNormalWhiteout(sampler2D nrm, vec3 wp, vec3 wn, float scale, out vec3 w) {
    w = pow(abs(wn), vec3(4.0));
    w /= max(dot(w, vec3(1.0)), 1e-4);
    vec3 s = sign(wn); s = mix(vec3(1.0), s, abs(s));      // avoid sign(0)=0
    vec2 uvX = wp.zy * scale; uvX.x *= s.x;
    vec2 uvY = wp.xz * scale; uvY.x *= s.y;
    vec2 uvZ = wp.xy * scale; uvZ.x *= -s.z;               // check handedness against your textures
    vec3 tX = texture(nrm, uvX).xyz * 2.0 - 1.0; tX.x *= s.x;
    vec3 tY = texture(nrm, uvY).xyz * 2.0 - 1.0; tY.x *= s.y;
    vec3 tZ = texture(nrm, uvZ).xyz * 2.0 - 1.0; tZ.x *= -s.z;
    // Whiteout: add XY, multiply Z with the world normal's axis component
    tX = vec3(tX.xy + wn.zy, abs(tX.z) * wn.x);
    tY = vec3(tY.xy + wn.xz, abs(tY.z) * wn.y);
    tZ = vec3(tZ.xy + wn.xy, abs(tZ.z) * wn.z);
    return normalize(tX.zyx * w.x + tY.xzy * w.y + tZ.xyz * w.z);
}
```
(The exact sign on the Z axis UV depends on the engine's handedness; verify with a debug texture showing an arrow or text on all six faces of a cube — any mirrored face shows up immediately.)

### Inferences
- Blend sharpness: exponent 4 (Golus) is a good default; higher (8) narrows the smeared transition band but makes the seam more visible on curved rock; a "height-aware" transition (below) hides it better than a high exponent.
- Cost: 3 projections × (albedo + normal [+ ORM]) = 6–9 texture fetches vs 2–3 for UV mapping. On ground the up axis dominates; a dynamic branch `if (w.x > 0.01) {...}` per axis skips fetches over most pixels (coherent branches are cheap; need `textureGrad` with precomputed derivatives inside branches, or compute UV derivatives outside the branch, to keep mip selection correct — derivatives inside non-uniform control flow are undefined in GLSL).
- Biplanar mapping (Inigo Quilez, iquilezles.org "biplanar mapping") uses only the two dominant axes with manual `textureGrad` — 2 fetches per texture instead of 3; I did not fetch the article this session, so treat specifics as unverified.
- Height-based material blending (e.g. moss on top of stone, mud into grass): standard formula (popularised in "Advanced Terrain Texture Splatting", Mishkinis, Gamasutra 2013 — not fetched this session):
  ```glsl
  vec2 heightBlend(float h1, float a1, float h2, float a2, float depth) {
      float ma = max(h1 + a1, h2 + a2) - depth;      // depth ~0.1–0.2
      float b1 = max(h1 + a1 - ma, 0.0);
      float b2 = max(h2 + a2 - ma, 0.0);
      return vec2(b1, b2) / (b1 + b2);
  }
  ```
  Store height in the albedo alpha (or normal map B channel if using 2-channel normals) so it costs no extra fetch. The same trick applied to the triplanar weights (w_i *= height_i, renormalise) makes the axis transition follow rock cracks instead of a smooth smear.
- Use world-normal-up mask (`smoothstep(0.6, 0.9, wn.y)`) on top of height blending to put moss/dirt on up-facing rock — cheap and very "AAA jungle".
- Texture tiling: use large-scale macro variation (a second low-frequency sample of the same albedo at 1/8 scale, or a noise multiply) to break repetition; costs 1–2 fetches.

### Gaps
- The Medium article's text (with Golus's cost discussion and explicit recommendation between Whiteout and RNM) could not be fetched (403). My recollection is that he considers Whiteout and RNM both good, with RNM marginally more correct and Whiteout cheaper — unverified this session.
- No authoritative benchmark numbers for triplanar vs planar on GL 3.3-class GPUs were found.

---

## 4. Foliage shading: two-sided, translucency, AO, specular, wind, alpha, shadows

### Takeaway
For ~2,700 cards plus ~100 trees: (1) flip the normal for back faces with `gl_FrontFacing`; (2) add a cheap translucency term (Crysis wrapped back-diffuse and/or Frostbite's view-dependent back-light) tinted by a leaf colour; (3) vertex-colour AO (Crysis puts it in vertex alpha); (4) low, broad specular; (5) Crysis-style vertex wind: main bend + detail flutter driven by vertex colours and smoothed triangle waves; (6) alpha-to-coverage with MSAA (with Golus's mip-alpha preservation and fwidth sharpening) instead of plain alpha test, or a hashed/dithered fade for distance; (7) cast shadows only from trees and larger foliage, with an alpha-tested shadow shader.

### Cited Findings
- Crysis wind, main bending: bend factor `fBF = vPos.z * fBendScale; fBF += 1.0; fBF *= fBF;` then `vNewPos.xy += vWind.xy * fBF;` and length preservation `vPos.xyz = normalize(vNewPos.xyz) * fLength;` (keeps motion on a sphere around the mesh centre, limits stretching). Wind computed per instance, summing directional and omni sources like lights. — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- Crysis detail bending vertex-colour layout: Red = edge stiffness (edge flutter along the normal's xy), Green = per-leaf phase offset, Blue = overall leaf stiffness (up/down on z), Alpha = precomputed AO. — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- Waves: four triangle waves at frequencies 1.975, 0.793, 0.375, 0.193; `SmoothCurve(x) = x*x*(3-2x)`, `TriangleWave(x) = abs(frac(x+0.5)*2-1)`, `SmoothTriangleWave = SmoothCurve(TriangleWave(x))` (cheaper than sin); phase includes object phase `dot(worldPos.xyz, 1)`. — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- Crysis shading: foliage double-sided; leaves alpha-tested, grass alpha-blended and shaded per vertex because of fill rate; front = Lambert + Phong spec (gloss map), back = translucency term tinted by back-diffuse colour and a painted subsurface/thickness map; back wrapped diffuse `fLdotNBack = saturate(dot(-N, L) * 0.6 + 0.4)`; leaf specular noted as "not isotropic" in reality. — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- Crysis originally had no alpha-to-coverage hardware and used a post-process depth-edge smoother instead; later added A2C support. — [GPU Gems 3 ch.16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis)
- Filament's wrapped-diffuse subsurface for cloth: `diffuse *= saturate((dot(n, light.l) + 0.5) / 2.25); Fd *= saturate(subsurfaceColor + NoL);` with w=0.5 fixed (the energy-conserving wrap form is (NoL+w)/(1+w)²). — [Filament](https://google.github.io/filament/main/filament.html)
- Frostbite translucency (Barré-Brisebois & Bouchard, GDC 2011, Battlefield 3): a fast, scalable translucency approximation; the final term modulates a view-dependent back-light response by local thickness and light attenuation plus a small ambient offset. — [Colin Barré-Brisebois blog](https://colinbarrebrisebois.com/2011/03/07/gdc-2011-approximating-translucency-for-a-fast-cheap-and-convincing-subsurface-scattering-look/); [SlideShare deck](https://es.slideshare.net/colinbb/colin-barrebrisebois-gdc-2011-approximating-translucency-for-a-fast-cheap-and-convincing-subsurfacescattering-look-7170855). Code (recalled, not re-verified this session):
  ```glsl
  vec3  ltLight = L + N * ltDistortion;                         // distortion ~0.2–0.5
  float ltDot   = pow(clamp(dot(V, -ltLight), 0.0, 1.0), ltPower) * ltScale;
  vec3  lt      = lightAtten * (ltDot + ltAmbient) * thickness; // thickness: 1 - leaf density/vertex col
  color        += albedo * lightColor * lt;
  ```
- Alpha-to-coverage maps fragment alpha to the MSAA coverage mask; Golus: great for anti-aliasing alpha test, "not so much for replacing an alpha blend". — [Golus, "Anti-aliased Alpha Test: The Esoteric Alpha To Coverage"](https://bgolus.medium.com/anti-aliased-alpha-test-the-esoteric-alpha-to-coverage-8b177335ae4f) (via search snippet)
- Golus's mip fix scales alpha by something like `1.0 + lod * 0.25` so alpha-tested foliage doesn't thin out at distance. — [lisyarus, "Exploring ways to mipmap alpha-tested textures"](https://lisyarus.github.io/blog/posts/exploring-ways-to-mipmap-alpha-tested-textures.html); also a Golus-style fwidth sharpening around the cutoff is quoted in [Dolphin issue 11626](https://bugs.dolphin-emu.org/issues/11626)
- Hashed alpha testing (Wyman & McGuire, NVIDIA 2017): stochastic alpha threshold from a stable world/object-space hash; addresses alpha-tested geometry disappearing with distance because coarse mips make most fragments fail the test. — [NVIDIA research](https://research.nvidia.com/labs/rtr/publication/wyman2017hashed); [paper PDF](https://research.nvidia.com/sites/default/files/pubs/2017-02_Hashed-Alpha-Testing/Wyman2017Hashed.pdf)
- Ghost of Tsushima grass (Wohllaib, GDC 2021): GPU-generated individual blades with procedural appearance/animation, clumping; a third-party reimplementation reports blades perpendicular to the camera are widened in view space as suggested in the talk; a secondary summary cites ~83,000 blades at ~2.5 ms (secondary figure). — [GDC Vault](https://gdcvault.com/play/1027214/contactUs); [GodotGrass](https://github.com/2Retr0/GodotGrass)

### Reference GLSL 330
```glsl
// Golus A2C helper (recalled from the article; mip formula consistent with the lisyarus summary)
float calcMipLevel(vec2 texel) {                  // texel = uv * textureSize
    vec2 dx = dFdx(texel), dy = dFdy(texel);
    return max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
}
// in leaf fragment shader, with glEnable(GL_SAMPLE_ALPHA_TO_COVERAGE) and MSAA on:
// a *= 1.0 + calcMipLevel(uv * vec2(textureSize(tex,0))) * 0.25;
// a  = (a - cutoff) / max(fwidth(a), 1e-4) + 0.5;     // sharpen to ~1px transition
// without MSAA fall back to: if (a < cutoff) discard;

// two-sided normal + translucency
vec3 n = normalize(vNormal); if (!gl_FrontFacing) n = -n;
float NoL     = max(dot(n, L), 0.0);
float backWrap= clamp(dot(-n, L) * 0.6 + 0.4, 0.0, 1.0);        // Crysis back term
float vBack   = pow(clamp(dot(V, -(L + n * 0.3)), 0.0, 1.0), 4.0); // Frostbite-style view term
vec3  trans   = leafTransColor * (backWrap * 0.3 + vBack) * thickness * sunShadow;
```

### Inferences
- Two-sided + normals: for cards, also bend card normals toward a "canopy sphere" normal (normal = normalize(vertexPos − crownCentre), blended with the face normal) at mesh-build time — standard trick that removes the flat "card" look; this is a mesh/tool change in the procedural generator, not a shader cost.
- Translucency must use the sun shadow term (shadow sampled at the leaf); otherwise interior leaves glow. Bias the shadow lookup so leaves don't self-shadow their own back-lighting into black.
- Specular on leaves: use roughness ~0.5–0.7, f0 0.04 (waxy jungle leaves look good slightly glossier, ~0.4). Apply specular only on the lit front side. Cheap and adds the AAA "wet tropical" sheen.
- Vertex-colour AO: multiply ambient (SH) and optionally direct by AO; additionally darken by height in the crown (vertices closer to trunk/inside = darker) computed at generation time.
- Wind cost: main bend ~10 ALU + 1 normalize, detail bend ~20 ALU per vertex — trivial for 2,700 instanced cards. Use `Clock`-driven time uniform (project rule: no raylib time) so replays stay deterministic. Also transform normals with the bend (or accept unmodified normals; Crysis bends positions only, and the error is invisible at moderate amplitude).
- Shadow pass gotcha: the depth-only shadow shader for foliage must also apply the same wind displacement (or shadows visibly detach) and alpha test via `discard` (A2C doesn't apply to a non-MSAA shadow map). `discard` disables early-Z for those draws; 2,700 cards in the shadow map at full res can easily cost more than the main pass. Mitigations: don't let small ground cards cast shadows (they receive only); trees and big plants cast; use a lower-detail shadow LOD (fewer cards, or opaque proxy mesh) for distant trees.
- Main-pass gotcha: alpha-tested/A2C foliage with `discard` also breaks early-Z; overdraw in dense jungle is the main foliage cost. Options: depth pre-pass for foliage only (draw foliage depth with alpha test, then shade with `GL_EQUAL` depth test and no discard) — doubles vertex work but shades each pixel once; worthwhile when fragment shaders are heavy (PBR + translucency + shadows).
- Distance fade: dithered/hashed fade (`if (alpha*fade < hash(worldPos)) discard;`) over a band avoids popping when culling or switching LOD; without TAA it shows as a stipple, so keep the band narrow or rely on A2C (A2C converts the fade to MSAA coverage, i.e. a smooth fade with 4× MSAA giving 5 levels).
- Raylib-cs specifics (inference): MSAA is the `FLAG_MSAA_4X_HINT` window flag; for offscreen render textures, raylib's `LoadRenderTexture` isn't multisampled, so A2C only works when rendering straight to the MSAA backbuffer or to a custom multisampled FBO created via raw GL. `GL_SAMPLE_ALPHA_TO_COVERAGE` isn't wrapped by rlgl; it would need a raw `glEnable(0x809E)` P/Invoke into the GL context (or an rlgl addition).

### Gaps
- Horizon Zero Dawn vegetation talks (Guerrilla GDC 2018 "Between Tech and Art" / foliage) were not fetched; nothing cited from them.
- Ghost of Tsushima's actual grass shading/translucency/normal details are behind GDC Vault; only secondary summaries were found.
- Frostbite translucency code is from memory; the slides are images and the GPU Pro 2 article was not accessible.
- No primary per-technique ms numbers for foliage shadow casting on GL 3.3 hardware were found.

---

## 5. Common gotchas: linear vs sRGB, normalisation, half-vector precision, exposure

### Takeaway
All lighting must happen in linear space: decode sRGB albedo textures and sRGB-authored vertex colours to linear before shading, keep normal/roughness/AO data linear, tonemap HDR then encode to sRGB once at the end. Renormalise every interpolated vector per pixel, guard NoV, use the cross-product GGX form if precision ever matters, and drive brightness with a single exposure value (EV100) rather than tweaking light intensities per scene.

### Cited Findings
- Filament: light colours are linear RGB (sRGB only in tools UI); the sRGB OECF is applied for display and values "should remain linear if passed to the renderer for shading." — [Filament](https://google.github.io/filament/main/filament.html)
- Exposure: `EV100 = log2((aperture*aperture)/shutterSpeed * 100.0/sensitivity)` and `exposure = 1.0 / (pow(2.0, ev100) * 1.2)`; "the exposure factor can be pre-computed on the CPU". — [Filament](https://google.github.io/filament/main/filament.html)
- NoV guard `abs(dot(n,v)) + 1e-5` and precision-safe GGX via `cross(n,h)` — [Filament](https://google.github.io/filament/main/filament.html)
- Linear vs gamma blending changes A2C/blend results visibly (Golus, in the A2C thread). — [Unity discussions](https://discussions.unity.com/t/anti-aliased-alpha-test-the-esoteric-alpha-to-coverage/674016)

### Inferences
- Raylib textures load as plain RGBA8 (UNORM, not `GL_SRGB8_ALPHA8`) and the default framebuffer isn't sRGB, so the engine must: `albedo = pow(texture(...).rgb, vec3(2.2))` (or the exact piecewise sRGB decode), and at the end `out = pow(tonemap(hdr*exposure), vec3(1.0/2.2))`. Alternatives: upload albedo as `GL_SRGB8_ALPHA8` (hardware decode before filtering — more correct mips/filtering) and enable `GL_FRAMEBUFFER_SRGB` — requires raw GL calls beyond rlgl. Never sRGB-decode normal maps, roughness, AO, height, or the wind/AO vertex-colour channels.
- Vertex colours authored by eye in Python/Blender procedural generators are effectively sRGB; decode in the vertex shader (`pow(c, 2.2)`) or convert at generation time and store linear (8-bit linear colour bands in darks; prefer decoding in shader). Data channels in vertex colour (Crysis-style R/G/B/A wind + AO) must stay linear.
- Lighting with values above 1 requires an HDR target (RGBA16F render texture) before tonemapping; without it, sun + sky + specular clip. If staying LDR, at least apply the tonemap inside the forward shader (per-object tonemapping is fine for forward if there's no post-blend of lit transparents).
- Tonemapper: use a filmic curve (ACES fit, AgX, or Khronos PBR Neutral) rather than clamp — none of these were researched/verified in this session; listed as common practice.
- Normalise after interpolation: `n = normalize(vNormal)`, recompute `v = normalize(camPos - worldPos)` per pixel (not interpolated from vertices), and normalise the final triplanar/normal-mapped normal. Instanced foliage with non-uniform scale needs the normal matrix (inverse-transpose) or the normals skew.
- Geometric specular aliasing: normal-mapped glossy rock and leaf specular shimmer without TAA. A cheap fix (inference; Filament lists "geometric AA" only as a TODO): increase roughness by screen-space normal variance, e.g. `float var = dot(dFdx(n),dFdx(n)) + dot(dFdy(n),dFdy(n)); a2 = clamp(a2 + min(2.0*var, 0.18), 0.0, 1.0);` (Kaplanyan/Tokuyoshi-style; constants unverified this session). Also bake "Toksvig"-style roughness into normal-map mips offline.
- Shadow map gotchas for foliage: use normal-offset bias plus slope-scaled bias; two-sided leaves should flip the offset normal by facing.

### Gaps
- No direct source fetched for Raylib's texture/framebuffer colour-space defaults; statements about Raylib are inferences from its API (UNORM formats, no sRGB flags exposed) and should be checked in Raylib-cs source.
- Specular AA formulation constants (Kaplanyan 2016 / Tokuyoshi & Kaplanyan 2019) were not verified this session.
