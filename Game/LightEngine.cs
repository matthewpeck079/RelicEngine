using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

// ============================================================================================
// Relic's lighting engine. Every lit shader (level boxes and terrain, Blender models, instanced
// foliage) includes LightEngine.Glsl and calls lightUp(), so they all get the same light:
//
//   sun            direct light with real shadows: a shadow map rendered from the sun every frame,
//                  following the player, snapped to its texels (no shimmering), filtered with a
//                  rotated Poisson disc (soft edges), normal-offset so surfaces don't shadow themselves
//   sky + bounce   hemisphere ambient: sky light from above, warmer light bounced up off the ground
//   leaves         sunlight shining through them from behind (translucency)
//   highlights     a sun glint on stone, rock and glossy leaves (Blinn-Phong), killed in shadow
//   point lights   torches, lanterns and fill lights placed in the level: up to 16 nearest the camera,
//                  smooth falloff to zero at their reach, flickering like fire if asked
// After the frame, PostProcess adds ambient occlusion, bloom, sun shafts and filmic tone mapping.
// ============================================================================================
public static class LightEngine
{
    public const int MaxLights = 16;
    const int ShadowUnit = 9;   // texture unit of the shadow map (Surfaces uses 1-8)
    const int NearUnit = 12;    // the near cascade (10 and 11 are the bump maps)

    /// <summary>GLSL for every lit shader: paste after the shader's sunDir/sunColor/ambientColor/cameraPos uniforms.</summary>
    public static string Glsl => @"
uniform sampler2DShadow shadowMap;   // hardware PCF: each lookup is a filtered 2x2 compare (smooth edges for free)
uniform mat4 lightVP;
uniform float shadowOn;       // 0: no shadows (off, or while the shadow map itself is being drawn)
uniform float shadowTexel;    // 1 / shadow map size
uniform float shadowSoft;     // filter radius, in shadow map texels
uniform sampler2DShadow nearMap;     // the near cascade: a small, sharp map round the player
uniform mat4 nearVP;
uniform float nearOn;         // 0: the wide map alone (exactly the old shadows); up to 1: the near map's share
uniform float nearTexel;
uniform float nearSoft;
uniform vec3 bounceColor;     // ambient light bounced up off the ground (lights surfaces facing down)
uniform float specular;       // sun highlight strength (0 = everything matte)
uniform int lightCount;
uniform vec4 lightPos[16];    // xyz = where, w = how far it reaches
uniform vec4 lightCol[16];    // rgb = color * intensity

const vec2 poisson[12] = vec2[12](
    vec2(-0.326, -0.406), vec2(-0.840, -0.074), vec2(-0.696, 0.457), vec2(-0.203, 0.621),
    vec2(0.962, -0.195), vec2(0.473, -0.480), vec2(0.519, 0.767), vec2(0.185, -0.893),
    vec2(0.507, 0.064), vec2(0.896, 0.412), vec2(-0.322, -0.933), vec2(-0.792, -0.598));

// 1 = in the sun, 0 = in shadow, soft in between.
float sunShadow(vec3 p, vec3 n, float ndl)
{
    if (shadowOn < 0.5) return 1.0;
    vec3 q = p + n * (0.05 + 0.12 * (1.0 - clamp(ndl, 0.0, 1.0)));     // normal offset: no shadow acne
    vec4 l = lightVP * vec4(q, 1.0);
    vec3 c = l.xyz / l.w * 0.5 + 0.5;
    if (c.x <= 0.0 || c.x >= 1.0 || c.y <= 0.0 || c.y >= 1.0 || c.z >= 1.0) return 1.0;
    float a = fract(sin(dot(floor(gl_FragCoord.xy), vec2(12.9898, 78.233))) * 43758.5453) * 6.2831;
    mat2 rot = mat2(cos(a), sin(a), -sin(a), cos(a));                  // turned per pixel: soft, not stepped
    float lit = 0.0;
    for (int i = 0; i < 12; i++)
    {
        lit += texture(shadowMap, vec3(c.xy + rot * poisson[i] * shadowTexel * shadowSoft, c.z - 0.0006));
    }
    lit /= 12.0;
    float edge = max(abs(c.x - 0.5), abs(c.y - 0.5)) * 2.0;            // fade out at the edge of the map
    float wide = mix(lit, 1.0, smoothstep(0.82, 1.0, edge));
    if (nearOn <= 0.0) return wide;
    // The near cascade: texels ~7x smaller, so a smaller normal offset and bias (feet and props touch their shadows).
    vec3 qn = p + n * (0.012 + 0.03 * (1.0 - clamp(ndl, 0.0, 1.0)));
    vec4 ln = nearVP * vec4(qn, 1.0);
    vec3 cn = ln.xyz / ln.w * 0.5 + 0.5;
    float en = max(abs(cn.x - 0.5), abs(cn.y - 0.5)) * 2.0;
    if (en >= 1.0 || cn.z >= 1.0) return wide;
    float near = 0.0;
    for (int i = 0; i < 12; i++)
        near += texture(nearMap, vec3(cn.xy + rot * poisson[i] * nearTexel * nearSoft, cn.z - 0.00004));
    near /= 12.0;
    return mix(wide, near, nearOn * (1.0 - smoothstep(0.7, 0.95, en)));   // blended across a band, no seam
}

// The color of a surface with albedo `albedo` at p, facing n, under all the light there is.
// translucent: how much light comes through from behind (leaves). gloss: 0 matte .. 1 shiny.
vec3 lightUp(vec3 albedo, vec3 p, vec3 n, float translucent, float gloss)
{
    vec3 L = normalize(sunDir);
    float ndl = dot(n, L);
    float diff = max(ndl, 0.0) + translucent * max(-ndl, 0.0);
    // No sun reaches it (diff 0, so no highlight either): the shadow would be multiplied by 0, skip its 12-24 lookups.
    float sh = diff > 0.0 ? sunShadow(p, n, ndl) : 1.0;
    vec3 sky = mix(bounceColor, ambientColor, n.y * 0.5 + 0.5);
    vec3 lit = sky + sunColor * diff * sh;
    for (int i = 0; i < 16; i++)
    {
        if (i >= lightCount) break;
        vec3 d = lightPos[i].xyz - p;
        float dist = length(d);
        float r = lightPos[i].w;
        if (dist >= r) continue;
        vec3 l = d / max(dist, 0.001);
        float f = clamp(1.0 - pow(dist / r, 4.0), 0.0, 1.0);
        f = f * f / (1.0 + dist * dist * 0.4);
        float nl = max(dot(n, l), 0.0) * 0.85 + 0.15 + translucent * max(-dot(n, l), 0.0);
        lit += lightCol[i].rgb * nl * f;
    }
    vec3 col = albedo * lit;
    if (gloss > 0.0 && specular > 0.0 && ndl > 0.0)
    {
        vec3 h = normalize(L + normalize(cameraPos - p));
        col += sunColor * pow(max(dot(n, h), 0.0), mix(12.0, 90.0, gloss)) * gloss * specular * sh;
    }
    return col;
}
";

    sealed class Locs
    {
        public int ShadowMap, LightVP, ShadowOn, ShadowTexel, ShadowSoft, Bounce, Specular, LightCount, LightPos, LightCol;
        public int NearMap, NearVP, NearOn, NearTexel, NearSoft;
    }

    readonly record struct Source(Vector3 Position, Vector3 Color, float Intensity, float Range, float Flicker, int Seed, string? Group);

    // Lights with a toggledBy group are lit only while it's on (Interactables: a lamp's switch, the TV).
    static readonly HashSet<string> groupsOn = new();
    public static void SetGroupOn(string group, bool on) { if (on) groupsOn.Add(group); else groupsOn.Remove(group); }

    static readonly Dictionary<uint, (Shader Shader, Locs Locs)> shaders = new();
    static readonly List<Source> sources = new();
    static readonly Vector4[] posBuf = new Vector4[MaxLights], colBuf = new Vector4[MaxLights];
    static ShadowMap? shadow, near;
    static Vector3 bounce = new(0.3f, 0.32f, 0.25f);
    static float specularStrength = 0.6f;
    static bool levelShadows = true;
    static Texture2D white;
    static int activeLights;

    /// <summary>Shadows are being drawn this frame (dev info, self-test).</summary>
    public static bool ShadowsActive => shadow != null && levelShadows && DevTools.Shadows;

    /// <summary>The near cascade's share (0: off). Background runs keep the old single map unless a scenario sets PostInTests.</summary>
    public static float Cascade => DevTools.ShadowCascade && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.ShadowCascade, 0f, 1f) : 0f;

    /// <summary>True while a shadow map is being drawn (casters that light themselves skip the lighting).</summary>
    public static bool InShadowPass { get; private set; }

    /// <summary>The wide sun shadow map and the near one (null when off), for passes that read them (light shafts).</summary>
    public static ShadowMap? NearShadow => near is { Rendered: true } && Cascade > 0f ? near : null;
    public static int ActiveLights => activeLights;
    public static int LightCount => sources.Count;

    // Gunshots' muzzle lights (ShotEffects): fading out over a few frames, lit ahead of the placed lights.
    readonly record struct Flash(Vector3 Position, Vector3 Color, float Intensity, float Range, double Born, float Life);
    static readonly List<Flash> flashes = new();
    public static void AddFlash(Vector3 at, Vector3 color, float intensity, float range, float life)
    {
        if (flashes.Count >= MaxLights) flashes.RemoveAt(0);
        flashes.Add(new Flash(at, color, intensity, range, Clock.Now, MathF.Max(life, 0.001f)));
    }
    static float FlashFade(Flash f) { double age = Clock.Now - f.Born; return age < 0 || age > f.Life ? 0f : 1f - (float)(age / f.Life); }
    /// <summary>Muzzle lights still glowing (scenarios: game.effects.MuzzleLights).</summary>
    public static int FlashesLit { get { flashes.RemoveAll(f => FlashFade(f) <= 0f); return flashes.Count; } }
    public static ShadowMap? Shadow => shadow;

    /// <summary>Every lit shader registers once; each frame they all get the same lights and shadow map.</summary>
    public static void Register(Shader s)
    {
        if (s.Id == 0 || shaders.ContainsKey(s.Id)) return;
        var l = new Locs
        {
            ShadowMap = GetShaderLocation(s, "shadowMap"), LightVP = GetShaderLocation(s, "lightVP"),
            ShadowOn = GetShaderLocation(s, "shadowOn"), ShadowTexel = GetShaderLocation(s, "shadowTexel"),
            ShadowSoft = GetShaderLocation(s, "shadowSoft"), Bounce = GetShaderLocation(s, "bounceColor"),
            Specular = GetShaderLocation(s, "specular"), LightCount = GetShaderLocation(s, "lightCount"),
            LightPos = GetShaderLocation(s, "lightPos"), LightCol = GetShaderLocation(s, "lightCol"),
            NearMap = GetShaderLocation(s, "nearMap"), NearVP = GetShaderLocation(s, "nearVP"), NearOn = GetShaderLocation(s, "nearOn"),
            NearTexel = GetShaderLocation(s, "nearTexel"), NearSoft = GetShaderLocation(s, "nearSoft"),
        };
        SetShaderValue(s, l.ShadowMap, ShadowUnit, ShaderUniformDataType.Int);
        SetShaderValue(s, l.NearMap, NearUnit, ShaderUniformDataType.Int);
        SetShaderValue(s, l.NearOn, 0f, ShaderUniformDataType.Float);
        SetShaderValue(s, l.ShadowOn, 0f, ShaderUniformDataType.Float);
        SetShaderValue(s, l.LightCount, 0, ShaderUniformDataType.Int);
        shaders[s.Id] = (s, l);
    }

    public static void Unregister(Shader s) => shaders.Remove(s.Id);

    /// <summary>A level starts (game or editor): its sky bounce, highlight strength, shadows and placed lights.</summary>
    public static void Configure(LevelData level)
    {
        var data = level.Lighting;
        Color amb = MathUtil.ParseHexColor(data?.AmbientColor, Color.Gray);
        Color bc = data?.BounceColor is { Length: > 0 } b ? MathUtil.ParseHexColor(b, amb) : new Color((byte)(amb.R * 0.45f), (byte)(amb.G * 0.42f), (byte)(amb.B * 0.32f), (byte)255);
        bounce = new Vector3(bc.R / 255f, bc.G / 255f, bc.B / 255f);
        specularStrength = data?.Specular ?? 0.6f;
        levelShadows = data != null && data.Shadows;
        CollectLights(level);
        shadow ??= new ShadowMap(GameSettings.ShadowMapSize);
        shadow.Invalidate();   // a new level: the cached static shadows belong to the old one
        near?.Invalidate();
    }

    /// <summary>The placed lights: decor shaped "torch", "lantern" or "light".</summary>
    public static void CollectLights(LevelData level)
    {
        sources.Clear();
        groupsOn.Clear();
        flashes.Clear();
        foreach (var d in level.Decor)
            if (IsLight(d.Shape))
            {
                Color c = MathUtil.ParseHexColor(d.Color, new Color((byte)255, (byte)180, (byte)110, (byte)255));
                Vector3 at = LevelLoader.ToVector3(d.Position) + LightOffset(d.Shape);
                sources.Add(new Source(at, new Vector3(c.R / 255f, c.G / 255f, c.B / 255f), d.Intensity ?? 1.5f, MathF.Max(d.Radius, 0.5f),
                                       d.Flicker ?? (d.Shape == "torch" ? 0.3f : 0f), NatureRenderer.SeedFrom(at), d.ToggledBy));
            }
    }

    public static bool IsLight(string shape) => shape is "torch" or "lantern" or "light";

    /// <summary>Where the light comes from on each kind: the flame of a torch, the glass of a lantern.</summary>
    public static Vector3 LightOffset(string shape) => shape switch
    {
        "torch" => new Vector3(0f, 1.45f, 0f),
        "lantern" => new Vector3(0f, 0.22f, 0f),
        _ => Vector3.Zero,
    };

    /// <summary>How bright a light is right now (fire flickers: two wobbling waves and a quick shimmer).</summary>
    public static float FlickerAt(float flicker, int seed, double time)
    {
        if (flicker <= 0f) return 1f;
        float t = (float)(time % 10000.0) + (seed & 255) * 0.37f;
        float w = 0.55f * MathF.Sin(t * 7.3f) + 0.3f * MathF.Sin(t * 13.1f + 1.7f) + 0.15f * MathF.Sin(t * 29.7f + 0.4f);
        return 1f - flicker * (0.5f + 0.5f * w);
    }

    /// <summary>
    /// Draw the shadow map for this frame. Call before anything else is drawn, outside BeginMode3D.
    /// drawCasters draws everything that should cast a shadow (it's called with the sun's camera).
    /// </summary>
    public static void RenderShadows(Vector3 focus, Vector3 sunDir, Action<Camera3D> drawCasters)
    {
        if (!ShadowsActive || shadow == null) return;
        BeforeShadowPass();
        shadow.Render(focus, sunDir, drawCasters);
        if (NearOn()) near!.Render(focus, sunDir, drawCasters);
        InShadowPass = false;
        ResumeOuterTarget();
    }

    // The shadow maps can't be read while they're being drawn: a plain white texture stands in.
    static void BeforeShadowPass()
    {
        if (white.Id == 0)
        {
            Image img = GenImageColor(1, 1, Color.White);
            white = LoadTextureFromImage(img);
            UnloadImage(img);
        }
        Rlgl.ActiveTextureSlot(ShadowUnit);
        Rlgl.EnableTexture(white.Id);
        Rlgl.ActiveTextureSlot(NearUnit);
        Rlgl.EnableTexture(white.Id);
        Rlgl.ActiveTextureSlot(0);
        foreach (var (s, l) in shaders.Values)
        {
            SetShaderValue(s, l.ShadowOn, 0f, ShaderUniformDataType.Float);
            SetShaderValue(s, l.NearOn, 0f, ShaderUniformDataType.Float);
        }
        InShadowPass = true;
    }

    // The near cascade is made on first use (a run that never turns it on never pays for it).
    static bool NearOn()
    {
        if (Cascade <= 0f) return false;
        near ??= new ShadowMap(GameSettings.NearShadowSize, () => GameSettings.NearShadowRange, () => GameSettings.NearShadowRange * 0.08f);
        return near.Ok;
    }

    /// <summary>
    /// The game's shadow map, with the static casters cached (see ShadowMap.RenderCached). staticVersion must change
    /// whenever a static caster comes or goes; drawStatic(cam, slice, slices) draws that share of them.
    /// </summary>
    public static void RenderShadowsCached(Vector3 focus, Vector3 sunDir, int staticVersion, Action<Camera3D, int, int> drawStatic, Action<Camera3D> drawDynamic, Action<Camera3D>? drawNear = null)
    {
        if (!ShadowsActive || shadow == null) return;
        BeforeShadowPass();
        shadow.RenderCached(focus, sunDir, staticVersion, drawStatic, drawDynamic);
        if (NearOn()) using (Profiler.Measure("shadow: near cascade")) near!.RenderCached(focus, sunDir, staticVersion, drawStatic, drawNear ?? drawDynamic);
        InShadowPass = false;
        ResumeOuterTarget();
    }

    /// <summary>After drawing into a texture of our own: carry on into whatever the frame was going to (screen or the screenshot target).</summary>
    public static void ResumeOuterTarget()
    {
        if (PostProcess.Capturing is { } post) { post.Resume(); return; }
        if (EngineApp.Instance?.Target is RenderTexture2D t) BeginTextureMode(t);
        else EndTextureMode();
    }

    /// <summary>No shadows or placed lights on anything drawn next (palette pictures); the next BeginFrame puts them back.</summary>
    public static void Neutral()
    {
        foreach (var (s, l) in shaders.Values)
        {
            SetShaderValue(s, l.ShadowOn, 0f, ShaderUniformDataType.Float);
            SetShaderValue(s, l.LightCount, 0, ShaderUniformDataType.Int);
            SetShaderValue(s, l.Bounce, new Vector3(0.35f, 0.36f, 0.33f), ShaderUniformDataType.Vec3);
        }
    }

    /// <summary>Each frame, before the world is drawn: the lights nearest the camera and the shadow map go to every shader.</summary>
    public static void BeginFrame(Vector3 cameraPos)
    {
        // Nearest lights first (they're the ones you'd notice missing).
        activeLights = 0;
        double time = Clock.Now;
        flashes.RemoveAll(f => FlashFade(f) <= 0f);
        foreach (var f in flashes)
        {
            if (!DevTools.PointLights || activeLights >= MaxLights / 4) break;   // placed lamps keep most slots: a volley mustn't blink them off
            if (Vector3.DistanceSquared(f.Position, cameraPos) > (f.Range + 20f) * (f.Range + 20f)) continue;
            posBuf[activeLights] = new Vector4(f.Position, f.Range);
            colBuf[activeLights] = new Vector4(f.Color * f.Intensity * FlashFade(f), 0f);
            activeLights++;
        }
        foreach (var src in sources.Where(s => s.Group == null || groupsOn.Contains(s.Group)).OrderBy(s => Vector3.DistanceSquared(s.Position, cameraPos) - s.Range * s.Range).Take(MaxLights - activeLights))
        {
            if (!DevTools.PointLights) break;
            float k = src.Intensity * FlickerAt(src.Flicker, src.Seed, time);
            posBuf[activeLights] = new Vector4(src.Position, src.Range);
            colBuf[activeLights] = new Vector4(src.Color * k, 0f);
            activeLights++;
        }
        bool shadows = ShadowsActive && shadow != null && shadow.Rendered;
        float nearOn = shadows && near is { Rendered: true } ? Cascade : 0f;
        if (shadows)
        {
            Rlgl.ActiveTextureSlot(ShadowUnit);
            Rlgl.EnableTexture(shadow!.DepthTextureId);
            if (nearOn > 0f) { Rlgl.ActiveTextureSlot(NearUnit); Rlgl.EnableTexture(near!.DepthTextureId); }
            Rlgl.ActiveTextureSlot(0);
        }
        foreach (var (s, l) in shaders.Values)
        {
            SetShaderValue(s, l.ShadowOn, shadows ? 1f : 0f, ShaderUniformDataType.Float);
            if (shadows)
            {
                SetShaderValueMatrix(s, l.LightVP, shadow!.LightViewProjection);
                SetShaderValue(s, l.ShadowTexel, 1f / shadow.Size, ShaderUniformDataType.Float);
                SetShaderValue(s, l.ShadowSoft, GameSettings.ShadowSoftness, ShaderUniformDataType.Float);
            }
            SetShaderValue(s, l.NearOn, nearOn, ShaderUniformDataType.Float);
            if (nearOn > 0f)
            {
                SetShaderValueMatrix(s, l.NearVP, near!.LightViewProjection);
                SetShaderValue(s, l.NearTexel, 1f / near.Size, ShaderUniformDataType.Float);
                SetShaderValue(s, l.NearSoft, GameSettings.NearShadowSoft, ShaderUniformDataType.Float);
            }
            SetShaderValue(s, l.Bounce, bounce, ShaderUniformDataType.Vec3);
            SetShaderValue(s, l.Specular, DevTools.Specular ? specularStrength : 0f, ShaderUniformDataType.Float);
            SetShaderValue(s, l.LightCount, activeLights, ShaderUniformDataType.Int);
            if (activeLights > 0)
            {
                SetShaderValueV(s, l.LightPos, posBuf, ShaderUniformDataType.Vec4, activeLights);
                SetShaderValueV(s, l.LightCol, colBuf, ShaderUniformDataType.Vec4, activeLights);
            }
        }
    }
}

/// <summary>
/// The sun's shadow map: depth seen from the sun over a square round the player.
/// Render (the editor): everything drawn every frame, the square moving in whole texels so edges don't crawl.
/// RenderCached (the game): the static casters (level, rocks, trees, decor) are drawn into a cache only when the
/// player has moved ShadowRefreshDistance from its centre, the sun turns or the level changes, spread over
/// ShadowRefreshFrames frames into a second buffer while the first stays in use; every frame the cache is copied
/// into the live map and only what moves (the player, wind-blown plants) is drawn on top. Between refreshes the map
/// doesn't move at all, so there is no shimmer either.
/// </summary>
public sealed class ShadowMap
{
    readonly uint fbo, depthTex;
    public int Size { get; }
    public uint DepthTextureId => depthTex;
    public Matrix4x4 LightViewProjection { get; private set; }
    public bool Rendered { get; private set; }
    public bool Ok { get; }

    /// <summary>How many times the static cache has been (re)built, for the profile and tests.</summary>
    public int CacheRebuilds { get; private set; }

    // The static cache: two buffers, one in use (A) and one being built (B).
    sealed class Layer { public uint Fbo, Tex; public Camera3D Cam; public Matrix4x4 VP; public Vector3 Center; }
    readonly Layer?[] layers = new Layer?[2];
    int inUse = -1;               // which layer is the finished cache (-1: none yet)
    int building = -1, slice;     // the layer being built, and the next slice to draw into it
    Vector3 buildCenter, cachedSun;
    int cachedVersion = int.MinValue;
    Shader copyShader;
    bool copyLoaded;
    int copyTexLoc = -1, copyResLoc = -1;

    /// <summary>The live window, after a code update: the depth copy shader builds again from its GLSL on next use.</summary>
    internal void ReloadShaders()
    {
        if (copyLoaded) UnloadShader(copyShader);
        copyLoaded = false;
    }

    readonly Func<float> range, refresh;

    /// <summary>range: meters across (default GameSettings.ShadowRange); refresh: how far the player goes before the cache is redrawn.</summary>
    public ShadowMap(int size, Func<float>? range = null, Func<float>? refresh = null)
    {
        Size = size;
        this.range = range ?? (() => GameSettings.ShadowRange);
        this.refresh = refresh ?? (() => GameSettings.ShadowRefreshDistance);
        (fbo, depthTex) = MakeTarget(size);
        Ok = fbo != 0;
        if (Ok)
        {
            // The live map is read with sampler2DShadow: the hardware compares and filters (PCF). The cache layers
            // stay plain depth, because the copy pass reads their values. rlTextureParameters silently ignores the
            // compare parameters, so they go to GL directly.
            // shortcut: opengl32.dll is Windows only (the game ships win-x64); load libGL instead if it ever runs elsewhere.
            GlTexture.BindTexture(0x0DE1, depthTex);                // GL_TEXTURE_2D
            GlTexture.TexParameteri(0x0DE1, 0x884C, 0x884E);         // TEXTURE_COMPARE_MODE = COMPARE_REF_TO_TEXTURE
            GlTexture.TexParameteri(0x0DE1, 0x884D, 0x0203);         // TEXTURE_COMPARE_FUNC = LEQUAL
            GlTexture.BindTexture(0x0DE1, 0);
        }
    }

    static class GlTexture
    {
        [System.Runtime.InteropServices.DllImport("opengl32.dll", EntryPoint = "glBindTexture")]
        public static extern void BindTexture(uint target, uint texture);
        [System.Runtime.InteropServices.DllImport("opengl32.dll", EntryPoint = "glTexParameteri")]
        public static extern void TexParameteri(uint target, uint pname, int param);
    }

    static (uint Fbo, uint Tex) MakeTarget(int size)
    {
        uint f = Rlgl.LoadFramebuffer();
        if (f == 0) return (0, 0);
        Rlgl.EnableFramebuffer(f);
        uint tex = Rlgl.LoadTextureDepth(size, size, false);
        Rlgl.FramebufferAttach(f, tex, FramebufferAttachType.Depth, FramebufferAttachTextureType.Texture2D, 0);
        bool ok = Rlgl.FramebufferComplete(f);
        Rlgl.DisableFramebuffer();
        if (!ok) return (0, 0);
        // Smooth lookups between texels, and outside the map counts as lit.
        Rlgl.TextureParameters(tex, 0x2801, 0x2601); // MIN_FILTER = LINEAR
        Rlgl.TextureParameters(tex, 0x2800, 0x2601); // MAG_FILTER = LINEAR
        Rlgl.TextureParameters(tex, 0x2802, 0x812F); // WRAP_S = CLAMP_TO_EDGE
        Rlgl.TextureParameters(tex, 0x2803, 0x812F); // WRAP_T = CLAMP_TO_EDGE
        return (f, tex);
    }

    RenderTexture2D Target(uint f, uint tex) => new()
    {
        Id = f,
        Texture = new Texture2D { Id = 0, Width = Size, Height = Size, Mipmaps = 1 },
        Depth = new Texture2D { Id = tex, Width = Size, Height = Size, Mipmaps = 1 },
    };

    /// <summary>The sun's camera over a square centred on `focus` (snapped to whole texels).</summary>
    Camera3D SunCamera(Vector3 focus, Vector3 sunDir)
    {
        Vector3 L = Vector3.Normalize(sunDir);
        float range = this.range();
        Vector3 up = MathF.Abs(L.Y) > 0.95f ? Vector3.UnitZ : Vector3.UnitY;
        Vector3 right = Vector3.Normalize(Vector3.Cross(up, L));
        Vector3 camUp = Vector3.Cross(L, right);
        float texel = range / Size;
        float rx = MathF.Round(Vector3.Dot(focus, right) / texel) * texel;
        float ry = MathF.Round(Vector3.Dot(focus, camUp) / texel) * texel;
        float rz = Vector3.Dot(focus, L);
        Vector3 center = right * rx + camUp * ry + L * rz;
        return new Camera3D { Position = center + L * 160f, Target = center, Up = camUp, FovY = range, Projection = CameraProjection.Orthographic };
    }

    /// <summary>Forget the cache (a new level): the next RenderCached builds it again, all at once.</summary>
    public void Invalidate() { inUse = -1; building = -1; cachedVersion = int.MinValue; }

    public void Render(Vector3 focus, Vector3 sunDir, Action<Camera3D> drawCasters)
    {
        Rendered = false;
        if (!Ok) return;
        Invalidate();   // the editor draws straight into the live map: any cache is stale now
        var cam = SunCamera(focus, sunDir);
        Rlgl.DrawRenderBatchActive();
        BeginTextureMode(Target(fbo, depthTex));
        ClearBackground(Color.White);
        BeginMode3D(cam);
        LightViewProjection = Raymath.MatrixMultiply(Rlgl.GetMatrixModelview(), Rlgl.GetMatrixProjection());
        Culling.Box = (new Vector2(cam.Target.X, cam.Target.Z), GameSettings.ShadowRange * 0.75f);
        try { drawCasters(cam); }
        finally { Culling.Box = null; }
        EndMode3D();
        EndTextureMode();
        Rendered = true;
    }

    /// <summary>
    /// The game's shadow map. staticVersion changes whenever a static caster comes or goes (a bridge slab falls).
    /// drawStatic(cam, slice, slices) draws that share of the static casters; drawDynamic(cam) what moves.
    /// </summary>
    public void RenderCached(Vector3 focus, Vector3 sunDir, int staticVersion, Action<Camera3D, int, int> drawStatic, Action<Camera3D> drawDynamic)
    {
        Rendered = false;
        if (!Ok) return;
        Rlgl.DrawRenderBatchActive();
        for (int k = 0; k < 2; k++)
            if (layers[k] == null)
            {
                var (f, tex) = MakeTarget(Size);
                if (f == 0) { Render(focus, sunDir, cam => { drawStatic(cam, 0, 1); drawDynamic(cam); }); return; }
                layers[k] = new Layer { Fbo = f, Tex = tex };
            }

        Vector3 sun = Vector3.Normalize(sunDir);
        bool changed = staticVersion != cachedVersion || Vector3.Distance(sun, cachedSun) > 1e-3f;
        if (inUse < 0 || changed)
        {
            // Nothing usable: build it now, all at once (level start, or the level just changed).
            Build(inUse < 0 ? 0 : inUse, focus, sun, drawStatic, 0, 1);
            if (inUse < 0) inUse = 0;
            building = -1;
            cachedVersion = staticVersion;
            cachedSun = sun;
        }
        else
        {
            var cur = layers[inUse]!;
            var flat = new Vector2(focus.X - cur.Center.X, focus.Z - cur.Center.Z);
            if (building < 0 && flat.Length() > refresh())
            {
                building = 1 - inUse; slice = 0; buildCenter = focus;   // start the next one, centred on where we are now
            }
            if (building >= 0)
            {
                int slices = Math.Max(1, GameSettings.ShadowRefreshFrames);
                Build(building, buildCenter, sun, drawStatic, slice, slices);
                if (++slice >= slices) { inUse = building; building = -1; }
            }
        }

        // The live map: the cache copied in, then what moves drawn on top, from the same sun camera.
        var use = layers[inUse]!;
        BeginTextureMode(Target(fbo, depthTex));
        ClearBackground(Color.White);
        CopyDepth(use.Tex);
        BeginMode3D(use.Cam);
        LightViewProjection = use.VP;
        Culling.Box = (new Vector2(use.Cam.Target.X, use.Cam.Target.Z), GameSettings.ShadowRange * 0.75f);
        try { drawDynamic(use.Cam); }
        finally { Culling.Box = null; }
        EndMode3D();
        EndTextureMode();
        Rendered = true;
    }

    void Build(int index, Vector3 focus, Vector3 sun, Action<Camera3D, int, int> drawStatic, int slice, int slices)
    {
        var layer = layers[index]!;
        if (slice == 0)
        {
            layer.Cam = SunCamera(focus, sun);
            layer.Center = focus;
            CacheRebuilds++;
        }
        BeginTextureMode(Target(layer.Fbo, layer.Tex));
        if (slice == 0) ClearBackground(Color.White);
        BeginMode3D(layer.Cam);
        if (slice == 0) layer.VP = Raymath.MatrixMultiply(Rlgl.GetMatrixModelview(), Rlgl.GetMatrixProjection());
        Culling.Box = (new Vector2(layer.Cam.Target.X, layer.Cam.Target.Z), GameSettings.ShadowRange * 0.75f);
        try { drawStatic(layer.Cam, slice, slices); }
        finally { Culling.Box = null; }
        EndMode3D();
        EndTextureMode();
    }

    static string CopyFs => @"#version 330
uniform sampler2D depthIn;
uniform vec2 res;
out vec4 finalColor;
void main() { gl_FragDepth = texture(depthIn, gl_FragCoord.xy / res).r; finalColor = vec4(1.0); }";

    /// <summary>Write the cached depth into the bound target (a full-screen pass that writes depth only).</summary>
    void CopyDepth(uint tex)
    {
        if (!copyLoaded)
        {
            copyLoaded = true;
            copyShader = ShaderCheck.Load("ShadowMap depth copy", null, CopyFs);
            copyTexLoc = GetShaderLocation(copyShader, "depthIn");
            copyResLoc = GetShaderLocation(copyShader, "res");
        }
        Rlgl.EnableDepthTest();
        Rlgl.EnableDepthMask();
        BeginShaderMode(copyShader);
        SetShaderValue(copyShader, copyResLoc, new Vector2(Size, Size), ShaderUniformDataType.Vec2);
        SetShaderValueTexture(copyShader, copyTexLoc, new Texture2D { Id = tex, Width = Size, Height = Size, Mipmaps = 1, Format = PixelFormat.UncompressedR32 });
        DrawRectangle(0, 0, Size, Size, Color.White);
        EndShaderMode();
        Rlgl.DrawRenderBatchActive();
    }
}