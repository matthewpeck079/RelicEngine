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
    finalColor = vec4(vec3(clamp(1.0 - occl / float(N) * 1.8, 0.0, 1.0)), 1.0);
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
out vec4 finalColor;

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

void main()
{
    vec3 c = texture(texture0, uv).rgb;
    float ao = 0.25 * (texture(aoTex, uv + aoTexel * vec2(0.6, 0.6)).r + texture(aoTex, uv + aoTexel * vec2(-0.6, 0.6)).r
                     + texture(aoTex, uv + aoTexel * vec2(0.6, -0.6)).r + texture(aoTex, uv + aoTexel * vec2(-0.6, -0.6)).r);
    c *= mix(1.0, ao, aoStrength);
    c += texture(raysTex, uv).r * sunColor * raysStrength;
    if (toneMap > 0.5)
    {
        vec3 lin = pow(max(c, vec3(0.0)), vec3(2.2));
        lin = mix(lin, texture(bloomTex, uv).rgb, bloomStrength);   // energy-conserving bloom, in linear light
        lin *= exposure * 1.6;
        c = toneMapper > 0.5 ? agx(lin * agxGain) : pow(aces(lin), vec3(1.0 / 2.2));
    }
    else c *= exposure;
    float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = mix(vec3(l), c, saturation);
    c = (c - 0.5) * contrast + 0.5;
    c += mix(vec3(-0.006, 0.0, 0.012), vec3(0.014, 0.004, -0.012), smoothstep(0.2, 0.8, l));   // cool shadows, warm light
    finalColor = vec4(clamp(c, 0.0, 1.0), 1.0);
}
";

    // FXAA (after Timothy Lottes' FXAA 3.11 "console" version): blur only across edges.
    const string FxaaFs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 texel;
out vec4 finalColor;
float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }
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
    if (lMax - lMin < max(0.0312, lMax * 0.125)) { finalColor = vec4(dither(rgbM), 1.0); return; }
    vec2 dir = vec2(-((lNW + lNE) - (lSW + lSE)), ((lNW + lSW) - (lNE + lSE)));
    float reduce = max((lNW + lNE + lSW + lSE) * 0.03125, 1.0 / 128.0);
    float rcp = 1.0 / (min(abs(dir.x), abs(dir.y)) + reduce);
    dir = clamp(dir * rcp, vec2(-8.0), vec2(8.0)) * texel;
    vec3 a = 0.5 * (texture(texture0, uv + dir * (1.0 / 3.0 - 0.5)).rgb + texture(texture0, uv + dir * (2.0 / 3.0 - 0.5)).rgb);
    vec3 b = a * 0.5 + 0.25 * (texture(texture0, uv - dir * 0.5).rgb + texture(texture0, uv + dir * 0.5).rgb);
    float lB = luma(b);
    finalColor = vec4(dither((lB < lMin || lB > lMax) ? a : b), 1.0);
}
";

    // The PS1 look, in place of FXAA: big square pixels, and bright, clean candy colour (the flat pastel look
    // of late-90s children's games) cut to 16 shades a channel with an ordered dither.
    const string Ps1Fs = @"#version 330
in vec2 uv;
uniform sampler2D texture0;
uniform vec2 res;             // the low resolution, in pixels
out vec4 finalColor;
void main()
{
    const float bayer[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
    vec2 cell = floor(uv * res);
    vec3 c = texture(texture0, (cell + 0.5) / res).rgb;
    float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
    c = clamp(mix(vec3(l), c, 1.12), 0.0, 1.0);   // a little more colour (1.35 turned the greens neon)
    c = c * 0.95 + 0.035;                         // lifted a touch, so shadows are soft colour instead of black (more lift washed it out)

    float dither = bayer[int(mod(cell.x, 4.0)) + int(mod(cell.y, 4.0)) * 4] / 16.0;
    finalColor = vec4(floor(c * 15.0 + dither) / 15.0, 1.0);   // 16 shades a channel
}
";

    sealed class Pass
    {
        public Shader Shader;
        readonly Dictionary<string, int> locs = new();
        public Pass(string fs) { Shader = LoadShaderFromMemory(FullscreenVs, fs); }
        public int Loc(string name) => locs.TryGetValue(name, out int l) ? l : locs[name] = GetShaderLocation(Shader, name);
        public void Set(string name, float v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Float);
        public void Set(string name, Vector2 v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec2);
        public void Set(string name, Vector3 v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec3);
        public void Tex(string name, Texture2D t) => SetShaderValueTexture(Shader, Loc(name), t);
        public void Tex4(string name, Vector4 v) => SetShaderValue(Shader, Loc(name), v, ShaderUniformDataType.Vec4);
    }

    /// <summary>The post-process whose world picture is being drawn into right now (null when none).</summary>
    public static PostProcess? Capturing { get; private set; }

    RenderTexture2D world, aoRt, raysRt, final;
    readonly RenderTexture2D[] bloomMips = new RenderTexture2D[BloomMips];
    const int BloomMips = 6;
    int width, height;
    bool ok;
    readonly Pass ao, rays, bloomDown, bloomUp, composite, fxaa, ps1;

    public PostProcess()
    {
        ao = new Pass(AoFs);
        rays = new Pass(RaysFs);
        bloomDown = new Pass(BloomDownFs);
        bloomUp = new Pass(BloomUpFs);
        composite = new Pass(CompositeFs);
        fxaa = new Pass(FxaaFs);
        ps1 = new Pass(Ps1Fs);
    }

    public bool Ok => ok;

    /// <summary>The PS1 look's low resolution: the frame divided by a whole number, to about Ps1Lines rows.</summary>
    public static Vector2 Ps1Size()
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        if (EngineApp.Instance?.Target is RenderTexture2D t) { w = t.Texture.Width; h = t.Texture.Height; }
        return new Vector2(w, h) / Math.Max(1, (int)MathF.Round(h / (float)GameSettings.Ps1Lines));
    }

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
        // The bloom chain: half size, then halving each time, in float (the bloom is linear light, above 1 in places).
        for (int i = 0; i < BloomMips; i++)
        {
            int bw = Math.Max(1, w >> (i + 1)), bh = Math.Max(1, h >> (i + 1));
            bloomMips[i] = MakeTarget(bw, bh, PixelFormat.UncompressedR16G16B16A16, false);
            if (bloomMips[i].Id == 0) bloomMips[i] = MakeTarget(bw, bh, PixelFormat.UncompressedR8G8B8A8, false);
        }
        final = MakeTarget(w, h, PixelFormat.UncompressedR8G8B8A8, false);
        ok = world.Id != 0 && aoRt.Id != 0 && raysRt.Id != 0 && bloomMips.All(m => m.Id != 0) && final.Id != 0;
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
        foreach (var rt in new[] { world, aoRt, raysRt, final }.Concat(bloomMips))
            if (rt.Id != 0)
            {
                Rlgl.UnloadTexture(rt.Texture.Id);
                Rlgl.UnloadFramebuffer(rt.Id);   // also deletes its depth
            }
        world = aoRt = raysRt = final = default;
        Array.Clear(bloomMips);
        ok = false;
    }

    public void Unload()
    {
        Free();
        foreach (var p in new[] { ao, rays, bloomDown, bloomUp, composite, fxaa, ps1 }) UnloadShader(p.Shader);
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

    /// <summary>Back into the world picture after something drew into a texture of its own.</summary>
    public void Resume() => BeginTextureMode(world);

    /// <summary>Finish: run every step and draw the result where the frame was going.</summary>
    public void End(Camera3D camera, Vector3 sunDir, Vector3 sunColor, LightingData? look, bool toneMap = true)
    {
        if (Capturing != this) return;
        Capturing = null;
        EndTextureMode();
        look ??= new LightingData();
        bool fancy = !GameSettings.Ps1Look;   // the PS1 look has simple lighting: no AO, glow or sun shafts

        float near = (float)Rlgl.GetCullDistanceNear(), far = (float)Rlgl.GetCullDistanceFar();
        float tanHalf = MathF.Tan(camera.FovY * 0.5f * MathF.PI / 180f), aspect = width / (float)height;
        var depthTex = world.Depth;

        // Ambient occlusion (half size)
        BeginTextureMode(aoRt);
        ClearBackground(Color.White);
        if (fancy && DevTools.AmbientOcclusion && look.AmbientOcclusion > 0f)
        {
            ao.Set("nearPlane", near); ao.Set("farPlane", far); ao.Set("tanHalfFov", tanHalf); ao.Set("aspect", aspect);
            ao.Set("radius", GameSettings.AoRadius);
            BeginShaderMode(ao.Shader);
            DrawFull(depthTex, aoRt);
            EndShaderMode();
        }
        EndTextureMode();

        // Sun shafts (half size): only when the sun is in front of the camera.
        Vector3 fwd = Vector3.Normalize(camera.Target - camera.Position);
        Vector3 L = Vector3.Normalize(sunDir);
        float facing = Vector3.Dot(fwd, L);
        float raysAmount = fancy && DevTools.SunShafts ?look.SunShafts * Math.Clamp((facing + 0.15f) / 0.6f, 0f, 1f) : 0f;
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

        // Bloom: down the chain (13-tap filtered halvings), then back up it (tent upsamples added on top).
        bool bloom = fancy && DevTools.Bloom && look.Bloom > 0f;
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
        // Together, tone mapped and graded
        BeginTextureMode(final);
        BeginShaderMode(composite.Shader);
        composite.Tex("aoTex", aoRt.Texture);
        composite.Tex("bloomTex", bloomMips[0].Texture);
        composite.Tex("raysTex", raysRt.Texture);
        composite.Set("aoTexel", new Vector2(1f / aoRt.Texture.Width, 1f / aoRt.Texture.Height));
        composite.Set("aoStrength", fancy && DevTools.AmbientOcclusion ? Math.Clamp(look.AmbientOcclusion, 0f, 1f) : 0f);
        composite.Set("bloomStrength", bloom ? look.Bloom * GameSettings.BloomMix : 0f);
        composite.Set("toneMapper", GameSettings.ToneMapper);
        composite.Set("agxGain", GameSettings.AgxGain);
        composite.Tex4("agxLookParams", new Vector4(GameSettings.AgxPower, GameSettings.AgxSaturation, 0f, 0f));
        composite.Set("raysStrength", raysAmount);
        composite.Set("sunColor", sunColor);
        composite.Set("exposure", look.Exposure);
        composite.Set("saturation", look.Saturation);
        composite.Set("contrast", look.Contrast);
        composite.Set("toneMap", DevTools.ToneMapping && toneMap ? 1f : 0f);
        DrawFull(world.Texture, final);
        EndShaderMode();
        EndTextureMode();

        // Out to the screen (or the screenshot), anti-aliased
        LightEngine.ResumeOuterTarget();
        Pass last = fxaa;
        if (GameSettings.Ps1Look)
        {
            last = ps1;
            ps1.Set("res", Ps1Size());
        }
        else fxaa.Set("texel", new Vector2(1f / width, 1f / height));
        BeginShaderMode(last.Shader);
        DrawTexturePro(final.Texture, new Rectangle(0, 0, width, -height), new Rectangle(0, 0, width, height), Vector2.Zero, 0f, Color.White);
        EndShaderMode();
    }

    /// <summary>A texture stretched over the whole of `into` (render textures are upside down, hence the flip).</summary>
    static void DrawFull(Texture2D tex, RenderTexture2D into)
        => DrawTexturePro(tex, new Rectangle(0, 0, tex.Width, -tex.Height),
                          new Rectangle(0, 0, into.Texture.Width, into.Texture.Height), Vector2.Zero, 0f, Color.White);
}
