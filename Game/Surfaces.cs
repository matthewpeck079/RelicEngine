using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>What something is made of. Each kind has a photo texture in Content/Textures.</summary>
public enum Surface { None = 0, Ground = 1, Rock = 2, Stone = 3, Bark = 4 }

/// <summary>
/// Photo textures (Megascans from Fab, 2048x2048; see CREDITS.md) laid over level boxes and Blender models:
/// a color picture for detail and a bump map so cracks, grooves and leaves catch the sun.
/// They're projected from the world's three axes ("triplanar"), so boxes of any size and
/// stretched models never need UVs and the texture never stretches. The texture only adds
/// detail: its average color is divided out, so the level's own colors still decide the look.
///
/// A level picks a surface per box with "surface" (ground, rock, stone, bark, none);
/// otherwise it comes from the style: rock → rock, ruin → stone, tree → bark.
/// </summary>
public static class Surfaces
{
    sealed record Info(string File, float TileMeters);

    /// <summary>
    /// Which texture each surface uses, and how many meters one copy of it covers.
    /// "<file>" is the color picture, "<file>_normal" its bump map (Poly Haven "nor_gl"). Each can be .png or .jpg.
    /// </summary>
    static readonly Dictionary<Surface, Info> Table = new()
    {
        [Surface.Ground] = new("ground", 3.0f),
        [Surface.Rock] = new("rock", 4.5f),   // Poly Haven "rock_face_03": cracked natural rock
        [Surface.Stone] = new("stone", 2.5f),
        [Surface.Bark] = new("bark", 1.6f),
    };

    /// <summary>Texture units: colors on 1-4, bump maps on 5-8 (unit 0 is raylib's own).</summary>
    const int FirstColorUnit = 1;
    const int FirstNormalUnit = 5;
    const int Count = 4;

    static readonly Texture2D[] colors = new Texture2D[Count + 1];
    static readonly Texture2D[] normals = new Texture2D[Count + 1];
    static readonly Vector3[] means = new Vector3[Count + 1];
    static bool loaded;

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Content", "Textures");

    /// <summary>The surface named in a level file, or the default for the style.</summary>
    public static Surface Parse(string? name, string style)
    {
        if (!string.IsNullOrWhiteSpace(name) && Enum.TryParse(name.Trim(), true, out Surface named) && Enum.IsDefined(named))
            return named;
        return style switch
        {
            "rock" => Surface.Rock,
            "ruin" => Surface.Stone,
            "tree" => Surface.Bark,
            _ => Surface.None,
        };
    }

    public static float Scale(Surface s) => Table.TryGetValue(s, out var info) ? 1f / info.TileMeters : 1f;

    public static Vector3 Mean(Surface s)
    {
        EnsureLoaded();
        return means[(int)s];
    }

    // One picture to decode: which surface, color or bump map, and (once decoded) the image and its mean color.
    sealed record Decoded(int Index, bool Bump, Image Image, Vector3 Mean);
    static Task<Decoded[]>? decoding;

    /// <summary>
    /// Start decoding the pictures on worker threads (JPEG/PNG decoding is the slow part, and it's thread-safe);
    /// the GPU upload waits for EnsureLoaded on the main thread, which owns the OpenGL context. Call early in a
    /// level's load so the decoding overlaps everything else.
    /// </summary>
    public static void BeginLoad()
    {
        if (loaded || decoding != null) return;
        var work = Table.SelectMany(kv => new[] { ((int)kv.Key, kv.Value.File, false), ((int)kv.Key, kv.Value.File + "_normal", true) }).ToArray();
        decoding = Task.Run(() =>
        {
            var done = new Decoded[work.Length];
            Parallel.For(0, work.Length, k =>
            {
                var (index, file, bump) = work[k];
                // Missing color file: plain white (no detail). Missing bump map: flat (no bumps). Nothing breaks.
                Image image = Decode(file, bump ? new Color(128, 128, 255, 255) : Color.White);
                done[k] = new Decoded(index, bump, image, bump ? Vector3.One : MeanColor(image));
            });
            return done;
        });
    }

    /// <summary>Have the textures on the GPU before the first frame (a level's load calls this).</summary>
    public static void Preload() => EnsureLoaded();

    static void EnsureLoaded()
    {
        if (loaded) return;
        using var timing = RelicEngine.Core.Profiler.Measure("load: surface textures");
        BeginLoad();
        loaded = true;
        means[0] = Vector3.One;
        foreach (var d in decoding!.Result)            // in table order, so the result never depends on thread timing
        {
            (d.Bump ? normals : colors)[d.Index] = Upload(d.Image);
            if (!d.Bump) means[d.Index] = d.Mean;
        }
        decoding = null;
    }

    static Image Decode(string file, Color missing)
    {
        foreach (string ext in new[] { ".png", ".jpg" })
        {
            string path = Path.Combine(Folder, file + ext);
            if (File.Exists(path)) { Image image = LoadImage(path); if (image.Width > 0) return image; }
        }
        return GenImageColor(1, 1, missing);
    }

    static Texture2D Upload(Image image)
    {
        Texture2D texture = LoadTextureFromImage(image);
        UnloadImage(image);
        GenTextureMipmaps(ref texture);
        SetTextureFilter(texture, TextureFilter.Trilinear);
        Rlgl.TextureParameters(texture.Id, 0x3000, 8); // RL_TEXTURE_FILTER_ANISOTROPIC: stays sharp on ground seen at a low angle
        SetTextureWrap(texture, TextureWrap.Repeat);
        return texture;
    }

    static unsafe Vector3 MeanColor(Image image)
    {
        Color* pixels = LoadImageColors(image);
        long n = (long)image.Width * image.Height;
        double r = 0, g = 0, b = 0;
        for (long i = 0; i < n; i++)
        {
            r += pixels[i].R;
            g += pixels[i].G;
            b += pixels[i].B;
        }
        UnloadImageColors(pixels);
        double scale = 1.0 / (Math.Max(n, 1) * 255.0);
        return new Vector3((float)(r * scale), (float)(g * scale), (float)(b * scale));
    }

    /// <summary>Put the textures on their units. Call once a frame before drawing the world.</summary>
    public static void Bind()
    {
        EnsureLoaded();
        for (int i = 1; i <= Count; i++)
        {
            Rlgl.ActiveTextureSlot(FirstColorUnit + i - 1);
            Rlgl.EnableTexture(colors[i].Id);
            Rlgl.ActiveTextureSlot(FirstNormalUnit + i - 1);
            Rlgl.EnableTexture(normals[i].Id);
        }
        Rlgl.ActiveTextureSlot(0);
    }

    /// <summary>Point a shader's samplers at the texture units (once per shader).</summary>
    public static void SetupShader(Shader shader)
    {
        for (int i = 1; i <= Count; i++)
        {
            SetShaderValue(shader, GetShaderLocation(shader, "surfTex" + i), FirstColorUnit + i - 1, ShaderUniformDataType.Int);
            SetShaderValue(shader, GetShaderLocation(shader, "surfNor" + i), FirstNormalUnit + i - 1, ShaderUniformDataType.Int);
        }
        SetShaderValue(shader, GetShaderLocation(shader, "surfaceStrength"), GameSettings.SurfaceDetailStrength, ShaderUniformDataType.Float);
        SetShaderValue(shader, GetShaderLocation(shader, "surfaceBump"), GameSettings.SurfaceBumpStrength, ShaderUniformDataType.Float);
    }

    /// <summary>The level's atmosphere (calm ground, moss, mist) on a shader; null turns it all off.</summary>
    public static void SetAtmosphere(Shader shader, LightingData? data)
    {
        float calm = data?.GroundCalm ?? 0f, moss = data?.Moss ?? 0f, mist = data?.Mist ?? 0f;
        Color mc = MathUtil.ParseHexColor(data?.MistColor, new Color((byte)214, (byte)221, (byte)200, (byte)255));
        SetShaderValue(shader, GetShaderLocation(shader, "groundCalm"), Math.Clamp(calm, 0f, 1f), ShaderUniformDataType.Float);
        SetShaderValue(shader, GetShaderLocation(shader, "groundMoss"), Math.Clamp(moss, 0f, 1f), ShaderUniformDataType.Float);
        SetShaderValue(shader, GetShaderLocation(shader, "mistColor"),
            new Vector4(mc.R / 255f, mc.G / 255f, mc.B / 255f, Math.Clamp(mist, 0f, 1f)), ShaderUniformDataType.Vec4);
        SetShaderValue(shader, GetShaderLocation(shader, "mistShape"),
            new Vector2(data?.MistFloor ?? 0f, data?.MistHeight ?? 1.6f), ShaderUniformDataType.Vec2);
    }

    /// <summary>
    /// GLSL shared by every shader that shows surfaces. Paste in after the uniforms, then:
    ///   vec3 detail; applySurface(worldPos, n, detail);   // n becomes the bumpy normal
    ///   base.rgb *= detail;
    /// Bump maps use the "whiteout" triplanar blend (Ben Golus, "Normal Mapping for a Triplanar Shader").
    /// </summary>
    public static string Glsl => @"
uniform sampler2D surfTex1;
uniform sampler2D surfTex2;
uniform sampler2D surfTex3;
uniform sampler2D surfTex4;
uniform sampler2D surfNor1;
uniform sampler2D surfNor2;
uniform sampler2D surfNor3;
uniform sampler2D surfNor4;
uniform int surface;
uniform float surfaceScale;
uniform vec3 surfaceMean;
uniform float surfaceStrength;
uniform float surfaceBump;
uniform float groundCalm;   // 0-1: flatten the ground picture's busy detail
uniform float groundMoss;   // 0-1: big soft moss / damp earth patches over the ground
uniform vec4 mistColor;     // rgb, a = how thick the ground mist is (0 = none)
uniform vec2 mistShape;     // x = height the mist lies on, y = how tall it is
uniform float worldTime;

float hash12(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

// Smooth value noise, 0-1.
float vnoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), u.x),
               mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Low mist lying on the ground: thickest at the floor, thinning with height, drifting slowly,
// and only noticeable a few meters away (so it never fogs the player's feet).
vec3 applyMist(vec3 col, vec3 p, vec3 cam)
{
    if (mistColor.a <= 0.0) return col;
    float dist = length(cam - p);
    float h = exp(-max(p.y - mistShape.x, 0.0) / max(mistShape.y, 0.05));
    vec2 drift = vec2(worldTime * 0.045, worldTime * 0.017);
    float wisps = 0.45 + 0.55 * (vnoise(p.xz * 0.09 + drift) * 0.65 + vnoise(p.xz * 0.27 - drift * 1.7) * 0.35);
    float m = mistColor.a * h * wisps * (1.0 - exp(-dist * 0.055));
    return mix(col, mistColor.rgb, clamp(m, 0.0, 0.8));
}

vec3 surfColor(vec2 uv)
{
    if (surface == 1) return texture(surfTex1, uv).rgb;
    if (surface == 2) return texture(surfTex2, uv).rgb;
    if (surface == 3) return texture(surfTex3, uv).rgb;
    return texture(surfTex4, uv).rgb;
}

// Tangent-space bump normal. The picture's top row is v = 0 here, so green (up) is flipped.
vec3 surfNormal(vec2 uv)
{
    vec3 t;
    if (surface == 1) t = texture(surfNor1, uv).rgb;
    else if (surface == 2) t = texture(surfNor2, uv).rgb;
    else if (surface == 3) t = texture(surfNor3, uv).rgb;
    else t = texture(surfNor4, uv).rgb;
    t = t * 2.0 - 1.0;
    t.y = -t.y;
    t.xy *= surfaceBump;
    return t;
}

// Multiplies color detail into `detail` and bends `n` (world normal) by the bump map.
void applySurface(vec3 p, inout vec3 n, out vec3 detail)
{
    detail = vec3(1.0);
    if (surface == 0) return;

    vec3 w = pow(abs(n), vec3(4.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    vec3 sgn = vec3(n.x < 0.0 ? -1.0 : 1.0, n.y < 0.0 ? -1.0 : 1.0, n.z < 0.0 ? -1.0 : 1.0);

    // One picture projected along each axis; mirrored on the far sides so it never reads backwards.
    vec3 q = p * surfaceScale;
    vec2 uvX = vec2(q.z * sgn.x, q.y);
    vec2 uvY = vec2(q.x * sgn.y, q.z);
    vec2 uvZ = vec2(-q.x * sgn.z, q.y);

    vec3 mean = max(surfaceMean, vec3(0.02));
    vec3 near = (surfColor(uvX) * w.x + surfColor(uvY) * w.y + surfColor(uvZ) * w.z) / mean;
    if (surface == 1)
    {
        // Ground: calm the leaf litter down, then lay big soft patches over it (moss, damp dark earth,
        // dry leaves) so a wide floor reads as forest floor instead of one picture repeating.
        near = mix(vec3(1.0), near, 1.0 - groundCalm);
        near = mix(vec3(dot(near, vec3(0.3, 0.55, 0.15))), near, 0.35);   // the photo's autumn orange turned yellow under the green
        float m = vnoise(p.xz * 0.075) * 0.6 + vnoise(p.xz * 0.21 + 7.3) * 0.4;
        // dark damp earth, brown litter, deep moss: three calm tones instead of yellow-green blotches
        vec3 tint = mix(vec3(0.62, 0.52, 0.42), vec3(0.95, 0.84, 0.66), smoothstep(0.25, 0.5, m));
        tint = mix(tint, vec3(0.55, 0.78, 0.45), smoothstep(0.55, 0.8, m));
        tint *= 0.9 + 0.2 * vnoise(p.xz * 0.55 + 3.1);
        near *= mix(vec3(1.0), tint, groundMoss);
    }
    // A big, faint copy of the same picture breaks up the repeats on large surfaces.
    vec2 o = vec2(0.37, 0.71);
    vec3 broad = (surfColor(uvX * 0.23 + o) * w.x + surfColor(uvY * 0.23 + o) * w.y + surfColor(uvZ * 0.23 + o) * w.z) / mean;
    vec3 d = clamp(near * mix(vec3(1.0), broad, 0.35), 0.0, 2.5);
    detail = mix(vec3(1.0), d, surfaceStrength);

    vec3 tX = surfNormal(uvX); tX.x *= sgn.x;
    vec3 tY = surfNormal(uvY); tY.x *= sgn.y;
    vec3 tZ = surfNormal(uvZ); tZ.x *= -sgn.z;
    tX = vec3(tX.xy + n.zy, abs(tX.z) * n.x);
    tY = vec3(tY.xy + n.xz, abs(tY.z) * n.y);
    tZ = vec3(tZ.xy + n.xy, abs(tZ.z) * n.z);
    n = normalize(tX.zyx * w.x + tY.xzy * w.y + tZ.xyz * w.z);
}
";
}

/// <summary>One shader's "which surface am I drawing" uniforms, only re-sent when they change.</summary>
public sealed class SurfaceUniforms
{
    readonly Shader shader;
    readonly int surfaceLoc, scaleLoc, meanLoc, strengthLoc, bumpLoc;
    float sentStrength = -1f, sentBump = -1f;

    public Surface Current { get; private set; } = (Surface)(-1);

    public SurfaceUniforms(Shader shader)
    {
        this.shader = shader;
        surfaceLoc = GetShaderLocation(shader, "surface");
        scaleLoc = GetShaderLocation(shader, "surfaceScale");
        meanLoc = GetShaderLocation(shader, "surfaceMean");
        strengthLoc = GetShaderLocation(shader, "surfaceStrength");
        bumpLoc = GetShaderLocation(shader, "surfaceBump");
        Surfaces.SetupShader(shader);
    }

    /// <summary>Picks up the F3 menu's Textures / Bumps switches.</summary>
    void SyncStrength()
    {
        float strength = DevTools.Textures ? GameSettings.SurfaceDetailStrength : 0f;
        float bump = DevTools.Bumps ? GameSettings.SurfaceBumpStrength : 0f;
        if (strength != sentStrength)
        {
            sentStrength = strength;
            SetShaderValue(shader, strengthLoc, strength, ShaderUniformDataType.Float);
        }
        if (bump != sentBump)
        {
            sentBump = bump;
            SetShaderValue(shader, bumpLoc, bump, ShaderUniformDataType.Float);
        }
    }

    /// <summary>Switch surface. Batched drawing (DrawCube etc.) must be flushed first; see WorldLighting.SetSurface.</summary>
    public void Set(Surface s)
    {
        SyncStrength();
        if (s == Current) return;
        Current = s;
        SetShaderValue(shader, surfaceLoc, (int)s, ShaderUniformDataType.Int);
        SetShaderValue(shader, scaleLoc, Surfaces.Scale(s), ShaderUniformDataType.Float);
        SetShaderValue(shader, meanLoc, Surfaces.Mean(s), ShaderUniformDataType.Vec3);
    }
}
