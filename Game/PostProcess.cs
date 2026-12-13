using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The frame after the world is drawn (part of the lighting engine). The world is drawn into a
/// high-precision picture with its depth kept, then:
///   ambient occlusion   corners, the ground under rocks and the gaps between plants darken (from the depth, half size)
///   sun shafts          the sky behind trees and edges streams toward the camera as rays of light (half size)
///   bloom               the brightest things glow softly (quarter size, blurred twice)
///   tone mapping        filmic (ACES) with exposure, then saturation, contrast and a warm/cool split tone
///   FXAA                smooths the jagged edges (the window's own anti-aliasing doesn't reach this picture)
/// Each step reads the level's lighting block (exposure, bloom, sunShafts, ambientOcclusion...) and
/// can be switched off from the F3 menu.
/// </summary>
public sealed class PostProcess
{
    /// <summary>0..1: how much colour drains from the picture (low health, set by GameScene around End only).</summary>
    public static float Drain;
    /// <summary>The cinematic look (grade, sharpening, depth of field) for this End; GameScene sets it, the editor never does.</summary>
    public static bool Cinematic;
    /// <summary>Room shade's strength this frame (background runs: only with PostInTests, so baselines stay put).</summary>
    static float RoomShade => DevTools.RoomShade && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.RoomShade, 0f, 1f) : 0f;
    /// <summary>0..1: how much the cutscene depth of field shows (GameScene: the letterbox bars).</summary>
    public static float Focus;

    // Depth of field's blur (half size): a 16-tap golden-angle disk of the world picture.
    const string DofFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 texel;
uniform float radius;      // pixels of this (half-size) picture
out vec4 finalColor;
void main()
{
    vec3 s = vec3(0.0);
    for (int i = 0; i < 16; i++)
    {
        float r = sqrt((float(i) + 0.5) / 16.0) * radius;
        float a = float(i) * 2.39996;
        s += texture(texture0, uv + vec2(cos(a), sin(a)) * r * texel).rgb;
    }
    finalColor = vec4(s / 16.0, 1.0);
}
";

    const string FullscreenVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
out vec2 uv;
void main() { uv = vertexTexCoord; gl_Position = mvp * vec4(vertexPosition, 1.0); }
";

    const string DepthHelpers = @"
uniform float nearPlane;
uniform float farPlane;
uniform float tanHalfFov;
uniform float aspect;
float linearDepth(float d) { float z = d * 2.0 - 1.0; return 2.0 * nearPlane * farPlane / (farPlane + nearPlane - z * (farPlane - nearPlane)); }
vec3 viewPos(sampler2D depth, vec2 p)
{
    float z = linearDepth(texture(depth, p).r);
    vec2 ndc = p * 2.0 - 1.0;
    return vec3(ndc.x * tanHalfFov * aspect * z, ndc.y * tanHalfFov * z, -z);
}
";

    // Ambient occlusion: how much of the hemisphere above each pixel is blocked by nearby geometry.
    const string AoFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;   // depth
uniform float radius;         // meters
uniform float wideRadius;     // meters; 0 = no room shade
out vec4 finalColor;
" + DepthHelpers + @"
void main()
{
    float d = texture(texture0, uv).r;
    if (d >= 0.99999) { finalColor = vec4(1.0); return; }
    vec3 p = viewPos(texture0, uv);
    vec3 n = normalize(cross(dFdx(p), dFdy(p)));
    float screenR = radius / (max(-p.z, 0.1) * tanHalfFov * 2.0);
    float spin = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) * 6.2831;
    float occl = 0.0;
    const int N = 12;
    for (int i = 0; i < N; i++)
    {
        float t = (float(i) + 0.5) / float(N);
        float a = spin + float(i) * 2.39996;
        vec2 o = vec2(cos(a) / aspect, sin(a)) * screenR * t;
        vec3 s = viewPos(texture0, uv + o);
        vec3 v = s - p;
        float dist = length(v);
        float facing = dot(v, n) / max(dist, 0.0001);
        occl += max(facing - 0.1, 0.0) * (1.0 - smoothstep(radius * 0.5, radius * 1.4, dist));
    }
    float wide = 1.0;
    if (wideRadius > 0.0)
    {
        // Room shade (green): the same test over a room-sized reach, fewer samples. Corners where walls meet the
        // ceiling or floor, and the floor under a sofa, gather the most; flat open floor none.
        float wr = wideRadius / (max(-p.z, 0.1) * tanHalfFov * 2.0);
        float w = 0.0;
        const int M = 8;
        for (int i = 0; i < M; i++)
        {
            float t = (float(i) + 0.5) / float(M);
            float a = spin * 1.7 + float(i) * 2.39996;
            vec3 v = viewPos(texture0, uv + vec2(cos(a) / aspect, sin(a)) * wr * sqrt(t)) - p;
            float dist = length(v);
            w += max(dot(v, n) / max(dist, 0.0001) - 0.15, 0.0) * (1.0 - smoothstep(wideRadius * 0.6, wideRadius * 1.3, dist));
        }
        wide = clamp(1.0 - w / float(M) * 1.6, 0.0, 1.0);
    }
    finalColor = vec4(clamp(1.0 - occl / float(N) * 1.8, 0.0, 1.0), wide, 0.0, 1.0);
}
";

    // Reflections' source: this frame's world (linear HDR, before the grade) with each pixel's distance in alpha, kept
    // for the next frame's shaders to march their reflected rays through (ModelShading.Reflect). Pixel for pixel, no flip.
    const string KeepFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;   // the world picture
uniform sampler2D depthIn;
uniform vec2 res;
out vec4 finalColor;
" + DepthHelpers + @"
void main()
{
    vec2 p = gl_FragCoord.xy / res;
    finalColor = vec4(texture(texture0, p).rgb, linearDepth(texture(depthIn, p).r));
}
";
    // Light through dust (half size): walk the view ray to what the pixel shows, and at each step ask the sun's shadow
    // map whether the sun reaches that bit of air; lit dust scatters light toward the eye (most when looking toward the
    // sun). Where a wall or the blast hole cuts the sun off, the air goes dark: beams. Out: r = light scattered.
    const string VolumeFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;   // depth
uniform sampler2DShadow shadowMap;
uniform mat4 lightVP;
uniform vec3 camPos, camRight, camUp, camFwd, sunDir;
uniform float density;        // dust per meter
uniform float reach;          // meters marched at most
uniform vec2 billows;         // x: how lumpy the dust is (0: even, the air's own), y: the clock it drifts on
out vec4 finalColor;
" + DepthHelpers + @"
float vHash(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vNoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(vHash(i), vHash(i + vec2(1, 0)), u.x), mix(vHash(i + vec2(0, 1)), vHash(i + vec2(1, 1)), u.x), u.y);
}
void main()
{
    vec2 ndc = uv * 2.0 - 1.0;
    vec3 dir = normalize(camFwd + camRight * ndc.x * tanHalfFov * aspect + camUp * ndc.y * tanHalfFov);
    float dist = min(linearDepth(texture(texture0, uv).r) / max(dot(dir, camFwd), 0.05), reach);
    const int N = 28;
    float step = dist / float(N);
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    float lit = 0.0;
    for (int i = 0; i < N; i++)
    {
        vec3 p = camPos + dir * step * (float(i) + jitter);
        vec4 l = lightVP * vec4(p, 1.0);
        vec3 c = l.xyz / l.w * 0.5 + 0.5;
        float s = (c.x <= 0.0 || c.x >= 1.0 || c.y <= 0.0 || c.y >= 1.0 || c.z >= 1.0) ? 1.0 : texture(shadowMap, vec3(c.xy, c.z - 0.0006));
        // drifting clumps in the beams (the dust the rocket left): denser and thinner air as it rolls past
        if (billows.x > 0.0) s *= mix(1.0, 0.25 + 1.5 * vNoise(p.xz * 0.18 + p.y * 0.07 + vec2(billows.y * 0.06, billows.y * 0.025)), billows.x);
        lit += s;
    }
    // Henyey-Greenstein, g = 0.55: dust throws most of its light onward, so beams glow looking toward the sun.
    float cosA = dot(dir, normalize(sunDir));
    float phase = (1.0 - 0.3025) / pow(1.0 + 0.3025 - 1.1 * cosA, 1.5) * 0.25;
    float amount = 1.0 - exp(-density * step * lit);
    finalColor = vec4(amount * phase, 0.0, 0.0, 1.0);
}
";
    // Sun shafts: march from each pixel toward the sun, adding up the sky that shows along the way.
    const string RaysFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;   // depth
uniform vec2 sunUv;
uniform float aspect;
out vec4 finalColor;
void main()
{
    vec2 delta = (sunUv - uv) / 48.0;
    // Start each ray a different fraction of a step along (interleaved gradient noise, Jimenez 2014): the 48 steps
    // stop showing as stripes; what's left is fine grain the half-size upscale and FXAA smooth away.
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    vec2 p = uv + delta * (jitter - 0.5);
    float decay = 1.0, sum = 0.0;
    for (int i = 0; i < 48; i++)
    {
        p += delta;
        if (p.x < 0.0 || p.x > 1.0 || p.y < 0.0 || p.y > 1.0) break;
        float sky = texture(texture0, p).r >= 0.99999 ? 1.0 : 0.0;
        vec2 toSun = (p - sunUv) * vec2(aspect, 1.0);
        sum += sky * decay * exp(-dot(toSun, toSun) * 5.0);
        decay *= 0.965;
    }
    finalColor = vec4(vec3(sum / 48.0 * 3.0), 1.0);
}
";

    // Physically based bloom (Jimenez, "Next Generation Post Processing in Call of Duty: Advanced Warfare", SIGGRAPH 2014):
    // no threshold; a chain of half-size copies, each a 13-tap filtered downsample (the first one in linear light, with the
    // Karis average so single bright sparkles don't bloom into blobs), then 3x3 tent upsamples added back up the chain.
    const string BloomDownFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 texel;        // one texel of the source
uniform float firstPass;   // 1: the scene (convert to linear light, Karis average)
out vec4 finalColor;
vec3 lin(vec3 c) { return firstPass > 0.5 ? pow(max(c, vec3(0.0001)), vec3(2.2)) : max(c, vec3(0.0001)); }
vec3 tap(vec2 o) { return lin(texture(texture0, uv + o * texel).rgb); }
float karis(vec3 c) { return 1.0 / (1.0 + dot(c, vec3(0.2126, 0.7152, 0.0722)) * 0.25); }
void main()
{
    vec3 a = tap(vec2(-2, 2)), b = tap(vec2(0, 2)), c = tap(vec2(2, 2));
    vec3 d = tap(vec2(-2, 0)), e = tap(vec2(0, 0)), f = tap(vec2(2, 0));
    vec3 g = tap(vec2(-2, -2)), h = tap(vec2(0, -2)), i = tap(vec2(2, -2));
    vec3 j = tap(vec2(-1, 1)), k = tap(vec2(1, 1)), l = tap(vec2(-1, -1)), m = tap(vec2(1, -1));
    vec3 g0 = (a + b + d + e) * 0.25, g1 = (b + c + e + f) * 0.25, g2 = (d + e + g + h) * 0.25, g3 = (e + f + h + i) * 0.25, g4 = (j + k + l + m) * 0.25;
    vec3 sum;
    if (firstPass > 0.5)
    {
        float w0 = karis(g0), w1 = karis(g1), w2 = karis(g2), w3 = karis(g3), w4 = karis(g4);
        sum = (g0 * w0 * 0.125 + g1 * w1 * 0.125 + g2 * w2 * 0.125 + g3 * w3 * 0.125 + g4 * w4 * 0.5)
            / (w0 * 0.125 + w1 * 0.125 + w2 * 0.125 + w3 * 0.125 + w4 * 0.5);
    }
    else sum = g0 * 0.125 + g1 * 0.125 + g2 * 0.125 + g3 * 0.125 + g4 * 0.5;
    finalColor = vec4(sum, 1.0);
}
";

    const string BloomUpFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 texel;        // one texel of the (smaller) source
uniform float radius;      // tent radius in source texels
out vec4 finalColor;
void main()
{
    vec2 o = texel * radius;
    vec3 s = texture(texture0, uv).rgb * 4.0;
    s += (texture(texture0, uv + vec2(-o.x, 0)).rgb + texture(texture0, uv + vec2(o.x, 0)).rgb
        + texture(texture0, uv + vec2(0, -o.y)).rgb + texture(texture0, uv + vec2(0, o.y)).rgb) * 2.0;
    s += texture(texture0, uv + vec2(-o.x, -o.y)).rgb + texture(texture0, uv + vec2(o.x, -o.y)).rgb
       + texture(texture0, uv + vec2(-o.x, o.y)).rgb + texture(texture0, uv + vec2(o.x, o.y)).rgb;
    finalColor = vec4(s / 16.0, 1.0);
}
";

    // Everything together, then filmic tone mapping and grading.
    const string CompositeFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;   // the world
uniform sampler2D aoTex;
uniform sampler2D bloomTex;
uniform sampler2D raysTex;
uniform vec2 aoTexel;
uniform float aoStrength;
uniform float roomShade;     // the AO picture's green: the wide, room-sized occlusion (0 = off)
uniform float bloomStrength;
uniform float raysStrength;
uniform vec3 sunColor;
uniform float exposure;
uniform float saturation;
uniform float contrast;
uniform float toneMap;
uniform float toneMapper;    // 0: ACES (Narkowicz fit), 1: AgX
uniform float agxGain;       // AgX's exposure scale (matches the old curve's overall brightness)
uniform vec4 agxLookParams;  // AgX look: power, saturation, (unused), (unused)
uniform sampler2D depthTex;
uniform sampler2D dofTex;
uniform float dofAmount;     // 0: no depth of field (outside cutscenes)
uniform float focusDist;     // meters
uniform vec4 grade;          // the cinematic grade: strength, temperature, vibrance, S-curve (strength 0: off)
uniform float highlightKeep; // 1: the white balance leaves highlights white (with the fuller sky); 0: the old grade
uniform sampler2D volTex;    // light through dust (VolumeFs), half size
uniform float volStrength;   // 0: none
uniform float hazeAmount;    // the rocket's dust over the level for good (0: none)
uniform vec3 hazeCam, hazeRight, hazeUp, hazeFwd, hazeSun;
uniform vec3 hazeColor;
uniform vec3 hazeShape;      // density per meter at the ground, meters up it halves, the clock
uniform float lensDirt;      // smudges on the lens lit up by bright light (bloom): 0 none
uniform float heatShimmer;   // far, sunny ground wobbling in the heat: 0 none
uniform float fxTime;        // seconds (Clock.Now), for the shimmer and the street dust
uniform float streetDust;    // sand clouds drifting low along the street before the rocket: 0 none
out vec4 finalColor;
" + DepthHelpers + @"

float hzHash(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float hzNoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hzHash(i), hzHash(i + vec2(1, 0)), u.x), mix(hzHash(i + vec2(0, 1)), hzHash(i + vec2(1, 1)), u.x), u.y);
}
// Billows: two layers of slow noise drifting with the wind, read where the view passes at a few depths (the old
// trick of big soft cards, done as noise: no sheets to clip through walls, nothing spawned, one pass).
float billow(vec3 p)
{
    vec2 w = vec2(hazeShape.z * 0.35, hazeShape.z * 0.12);
    return hzNoise(p.xz * 0.045 + vec2(p.y * 0.03, 0.0) - w * 0.045) * 0.6 + hzNoise(p.xz * 0.13 - p.y * 0.05 + w * 0.09) * 0.4;
}
// Dust over the picture: height fog (thick at the street, thinning up the towers) worked out along each pixel's view
// line exactly, broken into billows, lit brighter toward the sun and where the scene round it is bright.
vec3 dustHaze(vec3 c, out float hid)
{
    vec2 ndc = uv * 2.0 - 1.0;
    vec3 dir = normalize(hazeFwd + hazeRight * ndc.x * tanHalfFov * aspect + hazeUp * ndc.y * tanHalfFov);
    float raw = texture(depthTex, uv).r;
    float d = raw >= 0.99999 ? 900.0 : linearDepth(raw) / max(dot(dir, hazeFwd), 0.05);
    float k = 0.693 / hazeShape.y;                          // per meter up
    float start = hazeShape.x * exp(-k * max(hazeCam.y, 0.0));
    float rise = dir.y * k;
    float depth = abs(rise) > 1e-4 ? start * (1.0 - exp(-rise * d)) / rise : start * d;
    float b = billow(hazeCam + dir * min(d, 6.0)) * 0.25 + billow(hazeCam + dir * min(d, 18.0)) * 0.35 + billow(hazeCam + dir * min(d, 45.0)) * 0.4;
    float sky = raw >= 0.99999 ? 1.0 : 0.0;
    float amount = mix(max(1.0 - exp(-depth * (0.8 + 1.4 * b)), 0.1), 0.97, sky) * hazeAmount;   // (a little dust in the air even close up; the sky hidden behind it)
    float sun = pow(max(dot(dir, hazeSun), 0.0), 4.0);
    vec3 around = bloomStrength > 0.0 ? texture(bloomTex, uv).rgb : pow(max(c, vec3(0.0)), vec3(2.2));   // (linear, blurred: the light near here)
    float lit = clamp(pow(dot(around, vec3(0.2126, 0.7152, 0.0722)), 1.0 / 2.2) * 1.2, 0.3, 0.75) + 0.35 * sky;
    c *= mix(vec3(1.0), vec3(0.66, 0.6, 0.52), clamp(hazeAmount, 0.0, 1.0));   // the dust overhead takes the sun's edge off: a dim, sooty day
    vec3 col = hazeColor * lit + vec3(0.95, 0.62, 0.32) * sun * 0.75;   // rubble-brown dust, glowing amber toward the sun
    hid = clamp(amount, 0.0, mix(0.92, 0.97, sky));
    return mix(c, col, hid);
}

// Street dust before the rocket: low clouds of sand drifting along the ground on the breeze (the soft-card trick done as
// noise read at five depths along the view line, so nothing clips through walls), gone a few meters up.
vec3 streetDustOver(vec3 c)
{
    vec2 ndc = uv * 2.0 - 1.0;
    vec3 dir = normalize(hazeFwd + hazeRight * ndc.x * tanHalfFov * aspect + hazeUp * ndc.y * tanHalfFov);
    float raw = texture(depthTex, uv).r;
    float d = raw >= 0.99999 ? 120.0 : linearDepth(raw) / max(dot(dir, hazeFwd), 0.05);
    vec2 w = vec2(fxTime * 1.1, fxTime * 0.4);
    float sum = 0.0;
    for (int i = 0; i < 5; i++)
    {
        float t = 3.0 + 7.0 * float(i) + 2.5 * float(i * i);   // 3, 12.5, 27, 46.5, 71 m
        if (t > d) break;
        vec3 p = hazeCam + dir * t;
        float n = hzNoise(p.xz * 0.09 - w * 0.09 + p.y * 0.05) * 0.65 + hzNoise(p.xz * 0.23 - w * 0.2) * 0.35;
        sum += smoothstep(0.45, 0.85, n) * exp(-max(p.y, 0.0) / 1.6) * (0.6 + float(i) * 0.25);
    }
    float a = clamp(sum * 0.16 * streetDust, 0.0, 0.45);
    vec3 col = vec3(0.78, 0.64, 0.46) * clamp(dot(c, vec3(0.2126, 0.7152, 0.0722)) * 1.3 + 0.2, 0.4, 1.1);
    return mix(c, col, a);
}

vec3 aces(vec3 x)
{
    const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

// AgX (Troy Sobotka; the minimal polynomial fit used by Blender 4 and Godot): no hue skew or neon greens in hard
// sun, highlights roll off to white the way film does. Linear scene in, display-encoded out.
vec3 agxContrast(vec3 x)
{
    vec3 x2 = x * x, x4 = x2 * x2;
    return 15.5 * x4 * x2 - 40.14 * x4 * x + 31.96 * x4 - 6.868 * x2 * x + 0.4298 * x2 + 0.1191 * x - 0.00232;
}
vec3 agx(vec3 v)
{
    const mat3 inset = mat3(0.842479062253094, 0.0423282422610123, 0.0423756549057051,
                            0.0784335999999992, 0.878468636469772, 0.0784336,
                            0.0792237451477643, 0.0791661274605434, 0.879142973793104);
    const mat3 outset = mat3(1.19687900512017, -0.0528968517574562, -0.0529716355144438,
                             -0.0980208811401368, 1.15190312990417, -0.0980434501171241,
                             -0.0990297440797205, -0.0989611768448433, 1.15107367264116);
    const float minEv = -12.47393, maxEv = 4.026069;
    v = inset * max(v, vec3(1e-10));
    v = (clamp(log2(v), minEv, maxEv) - minEv) / (maxEv - minEv);
    v = agxContrast(v);
    // The look (ASC CDL power and saturation): AgX alone is gentle; this gives back some punch.
    float luma = dot(v, vec3(0.2126, 0.7152, 0.0722));
    v = pow(max(v, vec3(0.0)), vec3(agxLookParams.x));
    luma = dot(v, vec3(0.2126, 0.7152, 0.0722));
    v = luma + agxLookParams.y * (v - luma);
    return clamp(outset * v, 0.0, 1.0);
}

// Heat shimmer: the far, low part of the picture swims a little (a refraction faked by nudging where it reads from),
// growing with distance, gone close up and in the sky. One extra texture read.
vec2 shimmerUv()
{
    float raw = texture(depthTex, uv).r;
    if (raw >= 0.99999) return uv;
    float z = linearDepth(raw);
    float far = smoothstep(45.0, 110.0, z) * smoothstep(0.75, 0.35, uv.y);   // (only out near the horizon: matthew wanted it a lot harder to see)
    vec2 w = vec2(hzNoise(uv * vec2(38.0, 70.0) + vec2(0.0, fxTime * 0.9)), hzNoise(uv * vec2(42.0, 64.0) - vec2(fxTime * 0.7, 0.0))) - 0.5;
    return uv + w * vec2(0.0016, 0.0024) * far * heatShimmer;
}
// Lens dirt: soft smudges and specks on the lens, seen only where bright light (the bloom) falls across them.
float dirtMask(vec2 p)
{
    float m = hzNoise(p * 3.0) * 0.55 + hzNoise(p * 7.0 + 3.1) * 0.3;
    m = smoothstep(0.35, 0.8, m);
    float specks = smoothstep(0.93, 0.99, hzNoise(p * 55.0 + 7.7));
    return m * 0.8 + specks * 0.6;
}

void main()
{
    vec2 suv = heatShimmer > 0.0 ? shimmerUv() : uv;
    vec3 c = texture(texture0, suv).rgb;
    if (dofAmount > 0.0)
    {
        float z = linearDepth(texture(depthTex, uv).r);
        float coc = clamp((abs(z - focusDist) - focusDist * 0.12) / (focusDist * 0.9), 0.0, 1.0);
        c = mix(c, texture(dofTex, uv).rgb, coc * dofAmount);
    }
    float ao = 0.25 * (texture(aoTex, uv + aoTexel * vec2(0.6, 0.6)).r + texture(aoTex, uv + aoTexel * vec2(-0.6, 0.6)).r
                     + texture(aoTex, uv + aoTexel * vec2(0.6, -0.6)).r + texture(aoTex, uv + aoTexel * vec2(-0.6, -0.6)).r);
    c *= mix(1.0, ao, aoStrength);
    if (roomShade > 0.0)
    {
        float wide = 0.25 * (texture(aoTex, uv + aoTexel * vec2(1.5, 1.5)).g + texture(aoTex, uv + aoTexel * vec2(-1.5, 1.5)).g
                           + texture(aoTex, uv + aoTexel * vec2(1.5, -1.5)).g + texture(aoTex, uv + aoTexel * vec2(-1.5, -1.5)).g);
        c *= mix(1.0, wide, roomShade);
    }
    c += texture(raysTex, uv).r * sunColor * raysStrength;
    if (volStrength > 0.0) c += texture(volTex, uv).r * mix(sunColor, vec3(dot(sunColor, vec3(0.3, 0.55, 0.15))) * vec3(0.95, 0.85, 0.74), clamp(hazeAmount, 0.0, 1.0) * 0.55) * volStrength;   // (beams through the dust: dirtier, browner)
    float hazeHid = 0.0;
    if (hazeAmount > 0.0) c = dustHaze(c, hazeHid);
    else if (streetDust > 0.0) c = streetDustOver(c);   // (after the rocket its dust takes over)
    if (toneMap > 0.5)
    {
        vec3 lin = pow(max(c, vec3(0.0)), vec3(2.2));
        lin = mix(lin, mix(texture(bloomTex, uv).rgb, lin, hazeHid), bloomStrength);
        if (lensDirt > 0.0) { vec3 bl = texture(bloomTex, uv).rgb; lin += bl * smoothstep(0.8, 3.0, dot(bl, vec3(0.2126, 0.7152, 0.0722))) * dirtMask(uv * vec2(aspect, 1.0)) * lensDirt * 0.6; }   // (dirt on the lens catching the glow)   // energy-conserving bloom, in linear light (the dust hides the glow too, or the blue sky shone back through it)
        lin *= exposure * 1.6;
        c = toneMapper > 0.5 ? agx(lin * agxGain) : pow(aces(lin), vec3(1.0 / 2.2));
    }
    else c *= exposure;
    float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = mix(vec3(l), c, saturation);
    c = (c - 0.5) * contrast + 0.5;
    c += mix(vec3(-0.006, 0.0, 0.012), vec3(0.014, 0.004, -0.012), smoothstep(0.2, 0.8, l));   // cool shadows, warm light
    if (grade.x > 0.0)
    {
        vec3 g = clamp(c, 0.0, 1.0);
        // White balance, eased off in the highlights: scaled then renormalised, a white sky or sun came out lavender-blue.
        vec3 wb = vec3(1.0 + 0.2 * grade.y, 1.0 + 0.12 * grade.y, 1.0 - 0.28 * grade.y);
        g *= mix(wb, vec3(1.0), smoothstep(0.6, 0.95, max(g.r, max(g.g, g.b))) * highlightKeep);
        g /= max(1.0, max(g.r, max(g.g, g.b)));
        float gl = dot(g, vec3(0.2126, 0.7152, 0.0722));
        float sat = max(g.r, max(g.g, g.b)) - min(g.r, min(g.g, g.b));
        g = mix(vec3(gl), g, 1.0 + grade.z * (1.0 - sat));                                  // vibrance
        g = clamp(g, 0.0, 1.0);
        g = mix(g, g * g * (3.0 - 2.0 * g), grade.w);                                        // S-curve
        c = mix(c, g, grade.x);
    }
    finalColor = vec4(clamp(c, 0.0, 1.0), 1.0);
}
";

    // FXAA (after Timothy Lottes' FXAA 3.11 "console" version): blur only across edges.
    const string FxaaFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 texel;
uniform float sharpen;   // 0: off
out vec4 finalColor;
float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }
// Contrast-adaptive sharpening (after AMD's CAS, simplified): push away from the 4 neighbours, less where it's already
// contrasty, so textures get their detail back from FXAA without halos round edges.
vec3 sharp(vec3 c)
{
    if (sharpen <= 0.0) return c;
    vec3 n = texture(texture0, uv + vec2(0.0, texel.y)).rgb, s = texture(texture0, uv - vec2(0.0, texel.y)).rgb;
    vec3 e = texture(texture0, uv + vec2(texel.x, 0.0)).rgb, w = texture(texture0, uv - vec2(texel.x, 0.0)).rgb;
    vec3 mn = min(c, min(min(n, s), min(e, w))), mx = max(c, max(max(n, s), max(e, w)));
    vec3 amp = sqrt(clamp(min(mn, 1.0 - mx) / max(mx, 0.001), 0.0, 1.0));
    vec3 wgt = -amp * sharpen * 0.2;
    return clamp((c + (n + s + e + w) * wgt) / (1.0 + 4.0 * wgt), 0.0, 1.0);
}
// Triangle-shaped noise of one 8-bit step, added before the screen rounds to 256 levels: skies and fog fade smoothly
// instead of in bands. Two interleaved-gradient-noise values (fixed per pixel, so replays and pictures stay identical).
vec3 dither(vec3 c)
{
    float a = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    float b = fract(52.9829189 * fract(dot(gl_FragCoord.xy + vec2(47.0, 17.0), vec2(0.06711056, 0.00583715))));
    return c + (a + b - 1.0) / 255.0;
}
void main()
{
    vec3 rgbM = texture(texture0, uv).rgb;
    float lNW = luma(texture(texture0, uv + vec2(-1.0, -1.0) * texel).rgb);
    float lNE = luma(texture(texture0, uv + vec2(1.0, -1.0) * texel).rgb);
    float lSW = luma(texture(texture0, uv + vec2(-1.0, 1.0) * texel).rgb);
    float lSE = luma(texture(texture0, uv + vec2(1.0, 1.0) * texel).rgb);
    float lM = luma(rgbM);
    float lMin = min(lM, min(min(lNW, lNE), min(lSW, lSE)));
    float lMax = max(lM, max(max(lNW, lNE), max(lSW, lSE)));
    if (lMax - lMin < max(0.0312, lMax * 0.125)) { finalColor = vec4(dither(sharp(rgbM)), 1.0); return; }
    vec2 dir = vec2(-((lNW + lNE) - (lSW + lSE)), ((lNW + lSW) - (lNE + lSE)));
    float reduce = max((lNW + lNE + lSW + lSE) * 0.03125, 1.0 / 128.0);
    float rcp = 1.0 / (min(abs(dir.x), abs(dir.y)) + reduce);
    dir = clamp(dir * rcp, vec2(-8.0), vec2(8.0)) * texel;
    vec3 a = 0.5 * (texture(texture0, uv + dir * (1.0 / 3.0 - 0.5)).rgb + texture(texture0, uv + dir * (2.0 / 3.0 - 0.5)).rgb);
    vec3 b = a * 0.5 + 0.25 * (texture(texture0, uv - dir * 0.5).rgb + texture(texture0, uv + dir * 0.5).rgb);
    float lB = luma(b);
    finalColor = vec4(dither(sharp((lB < lMin || lB > lMax) ? a : b)), 1.0);
}
";

    sealed class Pass
    {
        public Shader Shader;
        readonly Dictionary<string, int> locs = new();
        public Pass(string fs) { Shader = ShaderCheck.Load("PostProcess", FullscreenVs, fs); }
        public int Loc(string name) => locs.TryGetValue(name, out int l) ? l : locs[name] = GetShaderLocation(Shader, name);
        public void Set(string name, float v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Float);
        public void Set(string name, Vector2 v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec2);
        public void Set(string name, Vector3 v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec3);
        public void Tex(string name, Texture2D t) => SetShaderValueTexture(Shader, Loc(name), t);
        /// <summary>A texture on a unit of its own (raylib binds only 4 extra a draw: the composite's 5th and 6th, the depth and the
        /// blur, were silently dropped whenever the light shafts were on). Units 10+ are free while post runs (Surfaces own 1-8, the shadow 9).</summary>
        public void TexAt(string name, Texture2D t, int unit)
        {
            SetShaderValue(Shader, Loc(name), unit, ShaderUniformDataType.Int);
            Rlgl.ActiveTextureSlot(unit); Rlgl.EnableTexture(t.Id); Rlgl.ActiveTextureSlot(0);
        }
        public void Tex4(string name, Vector4 v)  => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec4);
    }

    /// <summary>The post-process whose world picture is being drawn into right now (null when none).</summary>
    public static PostProcess? Capturing { get; private set; }

    RenderTexture2D world, aoRt, raysRt, dofRt, final, kept, volRt;
    readonly RenderTexture2D[] bloomMips = new RenderTexture2D[BloomMips];
    const int BloomMips = 6;
    int width, height;
    bool ok;
    readonly Pass ao, rays, bloomDown, bloomUp, composite, fxaa, dof, keep, volume;

    public PostProcess()
    {
        ao = new Pass(AoFs);
        rays = new Pass(RaysFs);
        bloomDown = new Pass(BloomDownFs);
        bloomUp = new Pass(BloomUpFs);
        composite = new Pass(CompositeFs);
        fxaa = new Pass(FxaaFs);
        dof = new Pass(DofFs);
        keep = new Pass(KeepFs);
        volume = new Pass(VolumeFs);
    }

    public bool Ok => ok;

    void EnsureSize()
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        if (EngineApp.Instance?.Target is RenderTexture2D t) { w = t.Texture.Width; h = t.Texture.Height; }
        if (w == width && h == height && ok) return;
        Free();
        width = w; height = h;
        world = MakeTarget(w, h, PixelFormat.UncompressedR16G16B16A16, depthTexture: true);
        if (world.Id == 0) world = MakeTarget(w, h, PixelFormat.UncompressedR8G8B8A8, depthTexture: true);
        aoRt = MakeTarget(w / 2, h / 2, PixelFormat.UncompressedR8G8B8A8, false);
        raysRt = MakeTarget(w / 2, h / 2, PixelFormat.UncompressedR8G8B8A8, false);
        dofRt = MakeTarget(w / 2, h / 2, PixelFormat.UncompressedR16G16B16A16, false);
        if (dofRt.Id == 0) dofRt = MakeTarget(w / 2, h / 2, PixelFormat.UncompressedR8G8B8A8, false);
        // The bloom chain: half size, then halving each time, in float (the bloom is linear light, above 1 in places).
        for (int i = 0; i < BloomMips; i++)
        {
            int bw = Math.Max(1, w >> (i + 1)), bh = Math.Max(1, h >> (i + 1));
            bloomMips[i] = MakeTarget(bw, bh, PixelFormat.UncompressedR16G16B16A16, false);
            if (bloomMips[i].Id == 0) bloomMips[i] = MakeTarget(bw, bh, PixelFormat.UncompressedR8G8B8A8, false);
        }
        final = MakeTarget(w, h, PixelFormat.UncompressedR8G8B8A8, false);
        ok = world.Id != 0 && aoRt.Id != 0 && raysRt.Id != 0 && dofRt.Id != 0 && bloomMips.All(m => m.Id != 0) && final.Id != 0;
    }

    static RenderTexture2D MakeTarget(int w, int h, PixelFormat format, bool depthTexture)
    {
        w = Math.Max(w, 1); h = Math.Max(h, 1);
        uint fbo = Rlgl.LoadFramebuffer();
        if (fbo == 0) return default;
        Rlgl.EnableFramebuffer(fbo);
        uint color;
        unsafe { color = Rlgl.LoadTexture(null, w, h, format, 1); }
        uint depth = Rlgl.LoadTextureDepth(w, h, !depthTexture);
        Rlgl.FramebufferAttach(fbo, color, FramebufferAttachType.ColorChannel0, FramebufferAttachTextureType.Texture2D, 0);
        Rlgl.FramebufferAttach(fbo, depth, FramebufferAttachType.Depth,
                               depthTexture ? FramebufferAttachTextureType.Texture2D : FramebufferAttachTextureType.Renderbuffer, 0);
        bool complete = color != 0 && Rlgl.FramebufferComplete(fbo);
        Rlgl.DisableFramebuffer();
        if (!complete)
        {
            if (color != 0) Rlgl.UnloadTexture(color);
            Rlgl.UnloadFramebuffer(fbo);
            return default;
        }
        var rt = new RenderTexture2D
        {
            Id = fbo,
            Texture = new Texture2D { Id = color, Width = w, Height = h, Mipmaps = 1, Format = format },
            Depth = new Texture2D { Id = depth, Width = w, Height = h, Mipmaps = 1 },
        };
        SetTextureFilter(rt.Texture, TextureFilter.Bilinear);
        SetTextureWrap(rt.Texture, TextureWrap.Clamp);
        if (depthTexture) { SetTextureFilter(rt.Depth, TextureFilter.Point); SetTextureWrap(rt.Depth, TextureWrap.Clamp); }
        return rt;
    }

    void Free()
    {
        foreach (var rt in new[] { world, aoRt, raysRt, dofRt, final, kept, volRt }.Concat(bloomMips))
            if (rt.Id != 0)
            {
                Rlgl.UnloadTexture(rt.Texture.Id);
                Rlgl.UnloadFramebuffer(rt.Id);   // also deletes its depth
            }
        world = aoRt = raysRt = dofRt = final = kept = volRt = default;
        if (Kept?.Owner == this) Kept = null;
        Array.Clear(bloomMips);
        ok = false;
    }

    public void Unload()
    {
        Free();
        foreach (var p in new[] { ao, rays, bloomDown, bloomUp, composite, fxaa, dof, keep, volume }) UnloadShader(p.Shader);
        if (Kept?.Owner == this) Kept = null;
        if (Capturing == this) Capturing = null;
    }

    /// <summary>Start of the frame's world: everything drawn until End goes into the world picture.</summary>
    public bool Begin(Color clear)
    {
        EnsureSize();
        if (!ok) return false;
        BeginTextureMode(world);
        ClearBackground(clear);
        Capturing = this;
        return true;
    }

    /// <summary>Reflections' strength (0: off). Background runs keep the old look unless a scenario sets PostInTests.</summary>
    public static float Reflect => DevTools.Reflections && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.Reflections, 0f, 1f) : 0f;

    /// <summary>Last frame's world and the camera it was seen from (null when reflections are off).</summary>
    public readonly record struct KeptFrame(PostProcess Owner, uint Texture, Vector3 Position, Vector3 Right, Vector3 Up, Vector3 Forward, Vector2 Tan);
    public static KeptFrame? Kept { get; private set; }

    void KeepForReflections(Camera3D camera, float near, float far, float tanHalf, float aspect)
    {
        if (Reflect <= 0f) { if (Kept?.Owner == this) Kept = null; return; }
        if (kept.Id == 0) kept = MakeTarget(width, height, PixelFormat.UncompressedR16G16B16A16, false);
        if (kept.Id == 0) return;
        BeginTextureMode(kept);
        Rlgl.DisableColorBlend();   // alpha carries the distance: write it, don't blend with it
        keep.Set("nearPlane", near); keep.Set("farPlane", far);
        keep.Set("res", new Vector2(width, height));
        BeginShaderMode(keep.Shader);
        keep.Tex("depthIn", world.Depth);
        DrawFull(world.Texture, kept);
        EndShaderMode();
        Rlgl.EnableColorBlend();
        EndTextureMode();
        Vector3 f = Vector3.Normalize(camera.Target - camera.Position);
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, camera.Up));
        Kept = new KeptFrame(this, kept.Texture.Id, camera.Position, r, Vector3.Cross(r, f), f, new Vector2(tanHalf * aspect, tanHalf));
    }

    /// <summary>Light through dust: its strength (0: off; background runs keep the old look unless PostInTests).</summary>
    static float Shafts => DevTools.LightShafts && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.LightShafts, 0f, 2f) : 0f;

    /// <summary>0..1: dust thrown into the air right now (GameScene, from the blast's dust), on top of the air's own.</summary>
    public static float Dust;

    /// <summary>0..2: the rocket's dust hanging over the level for good (GameScene, from Crumbling.Haze; 0 = none).</summary>
    public static float Haze;

    /// <summary>Back into the world picture after something drew into a texture of its own.</summary>
    public void Resume() => BeginTextureMode(world);

    /// <summary>Finish: run every step and draw the result where the frame was going.</summary>
    public void End(Camera3D camera, Vector3 sunDir, Vector3 sunColor, LightingData? look, bool toneMap = true)
    {
        if (Capturing != this) return;
        Capturing = null;
        EndTextureMode();
        look ??= new LightingData();

        float near = (float)Rlgl.GetCullDistanceNear(), far = (float)Rlgl.GetCullDistanceFar();
        float tanHalf = MathF.Tan(camera.FovY * 0.5f * MathF.PI / 180f), aspect = width / (float)height;
        var depthTex = world.Depth;
        GpuTimer.Mark("gpu: post: start");
        KeepForReflections(camera, near, far, tanHalf, aspect);
        GpuTimer.Mark("gpu: post: reflections copy");

        // Ambient occlusion (half size)
        BeginTextureMode(aoRt);
        ClearBackground(Color.White);
        if (DevTools.AmbientOcclusion && look.AmbientOcclusion > 0f)
        {
            ao.Set("nearPlane", near); ao.Set("farPlane", far); ao.Set("tanHalfFov", tanHalf); ao.Set("aspect", aspect);
            ao.Set("radius", GameSettings.AoRadius);
            ao.Set("wideRadius", RoomShade > 0f ? GameSettings.RoomShadeRadius : 0f);
            BeginShaderMode(ao.Shader);
            DrawFull(depthTex, aoRt);
            EndShaderMode();
        }
        EndTextureMode();

        GpuTimer.Mark("gpu: post: ambient occlusion");
        // Sun shafts (half size): only when the sun is in front of the camera.
        Vector3 fwd = Vector3.Normalize(camera.Target - camera.Position);
        Vector3 L = Vector3.Normalize(sunDir);
        float facing = Vector3.Dot(fwd, L);
        float raysAmount = DevTools.SunShafts ?look.SunShafts * Math.Clamp((facing + 0.15f) / 0.6f, 0f, 1f) : 0f;
        BeginTextureMode(raysRt);
        ClearBackground(Color.Black);
        if (raysAmount > 0.001f)
        {
            Vector2 sp = GetWorldToScreenEx(camera.Position + L * 500f, camera, width, height);
            Vector2 sunUv = new(sp.X / width, 1f - sp.Y / height);
            // Fade out as the sun leaves the picture, so the shafts don't snap off at the edge.
            float outside = Math.Max(Math.Max(-sunUv.X, sunUv.X - 1f), Math.Max(-sunUv.Y, sunUv.Y - 1f));
            raysAmount *= 1f - Math.Clamp(outside / 0.35f, 0f, 1f);
            rays.Set("sunUv", sunUv);
            rays.Set("aspect", aspect);
            BeginShaderMode(rays.Shader);
            DrawFull(depthTex, raysRt);
            EndShaderMode();
        }
        EndTextureMode();

        GpuTimer.Mark("gpu: post: sun shafts");
        // Light through dust (half size): needs the sun's shadow map.
        float shafts = Shafts;
        var sunMap = LightEngine.ShadowsActive ? LightEngine.Shadow : null;
        if (shafts > 0f && sunMap is { Rendered: true })
        {
            if (volRt.Id == 0) volRt = MakeTarget(width / 2, height / 2, PixelFormat.UncompressedR16G16B16A16, false);
            BeginTextureMode(volRt);
            ClearBackground(Color.Black);
            volume.Set("nearPlane", near); volume.Set("farPlane", far); volume.Set("tanHalfFov", tanHalf); volume.Set("aspect", aspect);
            Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, camera.Up));
            volume.Set("camPos", camera.Position); volume.Set("camRight", right); volume.Set("camUp", Vector3.Cross(right, fwd)); volume.Set("camFwd", fwd);
            volume.Set("sunDir", L);
            volume.Set("density", GameSettings.ShaftDust + Dust * GameSettings.ShaftBlastDust + Haze * GameSettings.HazeShaftDust);
            volume.Set("billows", new Vector2(Math.Clamp(Haze, 0f, 1f), (float)(Clock.Now % 10000.0)));
            volume.Set("reach", GameSettings.ShaftReach);
            SetShaderValueMatrix(volume.Shader, volume.Loc("lightVP"), sunMap.LightViewProjection);
            BeginShaderMode(volume.Shader);
            volume.Tex("shadowMap", new Texture2D { Id = sunMap.DepthTextureId, Width = sunMap.Size, Height = sunMap.Size, Mipmaps = 1 });
            DrawFull(depthTex, volRt);
            EndShaderMode();
            EndTextureMode();
        }
        else shafts = 0f;

        GpuTimer.Mark("gpu: post: light through dust");
        // Bloom: down the chain (13-tap filtered halvings), then back up it (tent upsamples added on top).
        bool bloom = DevTools.Bloom && look.Bloom > 0f;
        if (bloom)
        {
            for (int i = 0; i < BloomMips; i++)
            {
                Texture2D src = i == 0 ? world.Texture : bloomMips[i - 1].Texture;
                BeginTextureMode(bloomMips[i]);
                bloomDown.Set("texel", new Vector2(1f / src.Width, 1f / src.Height));
                bloomDown.Set("firstPass", i == 0 ? 1f : 0f);
                BeginShaderMode(bloomDown.Shader);
                DrawFull(src, bloomMips[i]);
                EndShaderMode();
                EndTextureMode();
            }
            for (int i = BloomMips - 1; i > 0; i--)
            {
                Texture2D src = bloomMips[i].Texture;
                BeginTextureMode(bloomMips[i - 1]);
                BeginBlendMode(BlendMode.Additive);
                bloomUp.Set("texel", new Vector2(1f / src.Width, 1f / src.Height));
                bloomUp.Set("radius", 1f);
                BeginShaderMode(bloomUp.Shader);
                DrawFull(src, bloomMips[i - 1]);
                EndShaderMode();
                EndBlendMode();
                EndTextureMode();
            }
        }
        GpuTimer.Mark("gpu: post: bloom");
        // Depth of field (cutscenes only, half size): the blurred picture the composite mixes in off the focus distance.
        float dofAmount = Cinematic && IsShaderValid(dof.Shader) ? Math.Clamp(Focus * GameSettings.DofStrength, 0f, 1f) : 0f;
        if (dofAmount > 0.001f)
        {
            BeginTextureMode(dofRt);
            dof.Set("texel", new Vector2(1f / dofRt.Texture.Width, 1f / dofRt.Texture.Height));
            dof.Set("radius", 7f);
            BeginShaderMode(dof.Shader);
            DrawFull(world.Texture, dofRt);
            EndShaderMode();
            EndTextureMode();
        }
        else dofAmount = 0f;

        // Together, tone mapped and graded
        BeginTextureMode(final);
        BeginShaderMode(composite.Shader);
        composite.Tex("aoTex", aoRt.Texture);
        composite.Tex("bloomTex", bloomMips[0].Texture);
        composite.Tex("raysTex", raysRt.Texture);
        composite.Set("aoTexel", new Vector2(1f / aoRt.Texture.Width, 1f / aoRt.Texture.Height));
        composite.Set("aoStrength", DevTools.AmbientOcclusion ? Math.Clamp(look.AmbientOcclusion, 0f, 1f) : 0f);
        composite.Set("roomShade", DevTools.AmbientOcclusion && look.AmbientOcclusion > 0f ? RoomShade : 0f);
        composite.Set("bloomStrength", bloom ? look.Bloom * GameSettings.BloomMix : 0f);
        composite.Set("toneMapper", GameSettings.ToneMapper);
        composite.Set("agxGain", GameSettings.AgxGain);
        composite.Tex4("agxLookParams", new Vector4(GameSettings.AgxPower, GameSettings.AgxSaturation, 0f, 0f));
        composite.Set("raysStrength", raysAmount);
        composite.Set("volStrength", shafts);
        if (shafts > 0f) composite.Tex("volTex", volRt.Texture);
        composite.Set("sunColor", sunColor);
        composite.Set("exposure", look.Exposure);
        composite.Set("saturation", look.Saturation * (1f - 0.8f * Math.Clamp(Drain, 0f, 1f)) * (1f - 0.12f * Math.Clamp(Haze, 0f, 1f)));   // (the dust dulls the colours: a grey, sooty grade)
        composite.Set("contrast", look.Contrast);
        composite.Set("toneMap", DevTools.ToneMapping && toneMap ? 1f : 0f);
        composite.TexAt("depthTex", depthTex, 10);
        composite.TexAt("dofTex", dofRt.Texture, 11);
        composite.Set("dofAmount", dofAmount);
        composite.Set("focusDist", Math.Max(0.3f, Vector3.Distance(camera.Position, camera.Target)));
        composite.Set("nearPlane", near); composite.Set("farPlane", far); composite.Set("tanHalfFov", tanHalf); composite.Set("aspect", aspect);
        composite.Set("highlightKeep", DevTools.Sky ? Math.Clamp(GameSettings.SkyDetail, 0f, 1f) : 0f);   // (goes with the fuller sky: off = the old look exactly)
        composite.Set("hazeAmount", Haze);
        composite.Set("lensDirt", DevTools.LensDirt ? Math.Clamp(GameSettings.LensDirt, 0f, 2f) : 0f);
        composite.Set("heatShimmer", DevTools.HeatShimmer ? Math.Clamp(GameSettings.HeatShimmer, 0f, 3f) : 0f);
        composite.Set("fxTime", (float)(Clock.Now % 1000.0));
        float streetDust = DevTools.StreetDust ? Math.Clamp(GameSettings.StreetDust, 0f, 2f) : 0f;
        composite.Set("streetDust", streetDust);
        if (Haze > 0f || streetDust > 0f)
        {
            Vector3 hr = Vector3.Normalize(Vector3.Cross(fwd, camera.Up));
            composite.Set("hazeCam", camera.Position); composite.Set("hazeRight", hr); composite.Set("hazeUp", Vector3.Cross(hr, fwd)); composite.Set("hazeFwd", fwd);
            composite.Set("hazeSun", L);
            composite.Set("hazeColor", new Vector3(0.46f, 0.34f, 0.22f));   // rubble-coloured, sooty concrete dust (matthew: "rubble colored and sorta blackish"; the sand colour 0.74, 0.61, 0.45 read yellow)
            composite.Set("hazeShape", new Vector3(GameSettings.HazeDensity, GameSettings.HazeHeight, (float)(Clock.Now % 10000.0)));
        }
        composite.Tex4("grade", Cinematic ? new Vector4(GameSettings.GradeStrength, GameSettings.GradeTemperature, GameSettings.GradeVibrance, GameSettings.GradeCurve) : Vector4.Zero);
        DrawFull(world.Texture, final);
        EndShaderMode();
        EndTextureMode();

        GpuTimer.Mark("gpu: post: depth of field, tone map");
        // Out to the screen (or the screenshot), anti-aliased
        LightEngine.ResumeOuterTarget();
        fxaa.Set("texel", new Vector2(1f / width, 1f / height));
        fxaa.Set("sharpen", Cinematic ? GameSettings.Sharpen : 0f);
        BeginShaderMode(fxaa.Shader);
        DrawTexturePro(final.Texture, new Rectangle(0, 0, width, -height), new Rectangle(0, 0, width, height), Vector2.Zero, 0f, Color.White);
        EndShaderMode();
    }

    /// <summary>A texture stretched over the whole of `into` (render textures are upside down, hence the flip).</summary>
    static void DrawFull(Texture2D tex, RenderTexture2D into)
        => DrawTexturePro(tex, new Rectangle(0, 0, tex.Width, -tex.Height),
                          new Rectangle(0, 0, into.Texture.Width, into.Texture.Height), Vector2.Zero, 0f, Color.White);
}
