using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>What something is made of. Each kind has a photo texture in Content/Textures.</summary>
public enum Surface { None = 0, Ground = 1, Rock = 2, Stone = 3, Bark = 4 }

/// <summary>
/// Photo textures (Poly Haven, CC0) laid over level boxes and Blender models.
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

    /// <summary>Which texture each surface uses, and how many meters one copy of it covers.</summary>
    static readonly Dictionary<Surface, Info> Table = new()
    {
        [Surface.Ground] = new("ground", 3.0f),
        [Surface.Rock] = new("rock", 3.5f),
        [Surface.Stone] = new("stone", 2.5f),
        [Surface.Bark] = new("bark", 1.6f),
    };

    /// <summary>Texture unit for Surface 1 (unit 0 is raylib's own). Units 1-4 are kept for these.</summary>
    const int FirstUnit = 1;
    const int Count = 4;

    static readonly Texture2D[] textures = new Texture2D[Count + 1];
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
            string path = Path.Combine(Folder, info.File + ".png");
            Image image = File.Exists(path) ? LoadImage(path) : default;
            if (image.Width <= 0) image = GenImageColor(1, 1, Color.White); // missing file: no detail, nothing breaks

            means[(int)surface] = MeanColor(image);
            Texture2D texture = LoadTextureFromImage(image);
            UnloadImage(image);
            GenTextureMipmaps(ref texture);
            SetTextureFilter(texture, TextureFilter.Trilinear);
            SetTextureWrap(texture, TextureWrap.Repeat);
            textures[(int)surface] = texture;
        }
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
            Rlgl.ActiveTextureSlot(FirstUnit + i - 1);
            Rlgl.EnableTexture(textures[i].Id);
        }
        Rlgl.ActiveTextureSlot(0);
    }

    /// <summary>Point a shader's samplers at the texture units (once per shader).</summary>
    public static void SetupShader(Shader shader)
    {
        for (int i = 1; i <= Count; i++)
            SetShaderValue(shader, GetShaderLocation(shader, "surfTex" + i), FirstUnit + i - 1, ShaderUniformDataType.Int);
        SetShaderValue(shader, GetShaderLocation(shader, "surfaceStrength"), GameSettings.SurfaceDetailStrength, ShaderUniformDataType.Float);
    }

    /// <summary>
    /// GLSL shared by every shader that shows surfaces. Paste in after the uniforms and call
    /// surfaceDetail(worldPosition, worldNormal); multiply the base color by it.
    /// </summary>
    public const string Glsl = @"
uniform sampler2D surfTex1;
uniform sampler2D surfTex2;
uniform sampler2D surfTex3;
uniform sampler2D surfTex4;
uniform int surface;
uniform float surfaceScale;
uniform vec3 surfaceMean;
uniform float surfaceStrength;

vec3 surfSample(vec2 uv)
{
    if (surface == 1) return texture(surfTex1, uv).rgb;
    if (surface == 2) return texture(surfTex2, uv).rgb;
    if (surface == 3) return texture(surfTex3, uv).rgb;
    return texture(surfTex4, uv).rgb;
}

vec3 surfTriplanar(vec3 q, vec3 w)
{
    return surfSample(q.zy) * w.x + surfSample(q.xz) * w.y + surfSample(q.xy) * w.z;
}

vec3 surfaceDetail(vec3 p, vec3 n)
{
    if (surface == 0) return vec3(1.0);
    vec3 w = pow(abs(n), vec3(4.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    vec3 mean = max(surfaceMean, vec3(0.02));
    vec3 near = surfTriplanar(p * surfaceScale, w) / mean;
    // A big, faint copy of the same texture breaks up the repeats on large surfaces.
    vec3 broad = surfTriplanar(p * (surfaceScale * 0.23) + vec3(0.37, 0.11, 0.73), w) / mean;
    vec3 d = clamp(near * mix(vec3(1.0), broad, 0.35), 0.0, 2.5);
    return mix(vec3(1.0), d, surfaceStrength);
}
";
}

/// <summary>One shader's "which surface am I drawing" uniforms, only re-sent when they change.</summary>
public sealed class SurfaceUniforms
{
    readonly Shader shader;
    readonly int surfaceLoc, scaleLoc, meanLoc;

    public Surface Current { get; private set; } = (Surface)(-1);

    public SurfaceUniforms(Shader shader)
    {
        this.shader = shader;
        surfaceLoc = GetShaderLocation(shader, "surface");
        scaleLoc = GetShaderLocation(shader, "surfaceScale");
        meanLoc = GetShaderLocation(shader, "surfaceMean");
        Surfaces.SetupShader(shader);
    }

    /// <summary>Switch surface. Batched drawing (DrawCube etc.) must be flushed first; see WorldLighting.SetSurface.</summary>
    public void Set(Surface s)
    {
        if (s == Current) return;
        Current = s;
        SetShaderValue(shader, surfaceLoc, (int)s, ShaderUniformDataType.Int);
        SetShaderValue(shader, scaleLoc, Surfaces.Scale(s), ShaderUniformDataType.Float);
        SetShaderValue(shader, meanLoc, Surfaces.Mean(s), ShaderUniformDataType.Vec3);
    }
}
