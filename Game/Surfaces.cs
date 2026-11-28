using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>What something is made of. Each kind has a photo texture in Content/Textures.</summary>
public enum Surface { None = 0, Ground = 1, Rock = 2, Stone = 3, Bark = 4 }

/// <summary>
/// Photo textures (Poly Haven, CC0, 2048x2048) laid over level boxes and Blender models:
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
        [Surface.Rock] = new("rock", 3.5f),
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

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        means[0] = Vector3.One;
        foreach (var (surface, info) in Table)
        {
            int i = (int)surface;
            // Missing color file: plain white (no detail). Missing bump map: flat (no bumps). Nothing breaks.
            colors[i] = LoadTiling(info.File, Color.White, out means[i], measure: true);
            normals[i] = LoadTiling(info.File + "_normal", new Color(128, 128, 255, 255), out _, measure: false);
        }
    }

    static Texture2D LoadTiling(string file, Color missing, out Vector3 mean, bool measure)
    {
        Image image = default;
        foreach (string ext in new[] { ".png", ".jpg" })
        {
            string path = Path.Combine(Folder, file + ext);
            if (!File.Exists(path)) continue;
            image = LoadImage(path);
            if (image.Width > 0) break;
        }
        if (image.Width <= 0) image = GenImageColor(1, 1, missing);

        mean = measure ? MeanColor(image) : Vector3.One;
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

    /// <summary>
    /// GLSL shared by every shader that shows surfaces. Paste in after the uniforms, then:
    ///   vec3 detail; applySurface(worldPos, n, detail);   // n becomes the bumpy normal
    ///   base.rgb *= detail;
    /// Bump maps use the "whiteout" triplanar blend (Ben Golus, "Normal Mapping for a Triplanar Shader").
    /// </summary>
    public const string Glsl = @"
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
