using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Which Blender models stand in for which kind of thing. Add a variant by exporting another
/// .glb into Content/Models and listing its name here.
/// </summary>
public static class ModelSets
{
    public static readonly string[] RoundRocks = { "rock_a", "rock_c" };
    public const string FlatRock = "rock_b";
    public const string TallRock = "rock_c";
    public static readonly string[] Trees = { "tree_a", "tree_b" };
    public static readonly string[] BigLeafPlants = { "plant_banana", "plant_fern" };
    public const string Bush = "plant_bush";
    public const string GrassClump = "plant_grass";

    /// <summary>Pick a rock that suits the box's proportions, so it isn't stretched out of shape.</summary>
    public static string RockFor(Vector3 size, int seed)
    {
        float footprint = MathF.Min(size.X, size.Z);
        if (size.Y < footprint * 0.4f) return FlatRock;
        if (size.Y > MathF.Max(size.X, size.Z) * 0.9f) return TallRock;
        return RoundRocks[(seed & 0x7fffffff) % RoundRocks.Length];
    }
}

/// <summary>
/// Loads .glb models from Content/Models once and keeps them for the whole run (levels share them).
/// Every model is drawn with ModelShading, so it gets the level's sun, shade and fog.
/// Missing files are remembered, and callers fall back to the old shape drawing.
/// </summary>
public static class ModelLibrary
{
    sealed record Entry(Model Model, BoundingBox Box);

    static readonly Dictionary<string, Entry?> cache = new();

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Content", "Models");

    static Entry? Get(string name)
    {
        if (cache.TryGetValue(name, out var cached)) return cached;

        Entry? entry = null;
        string path = Path.Combine(Folder, name + ".glb");
        if (File.Exists(path))
        {
            Model model = LoadModel(path);
            if (model.MeshCount > 0)
            {
                Shader shader = ModelShading.Shader;
                unsafe
                {
                    for (int i = 0; i < model.MaterialCount; i++)
                        model.Materials[i].Shader = shader;
                }
                entry = new Entry(model, GetModelBoundingBox(model));
            }
        }
        cache[name] = entry;
        return entry;
    }

    public static bool Has(string name) => Get(name) != null;

    /// <summary>Stretch the model to fill a box exactly (rocks). flip turns it 180° for variety.</summary>
    public static bool DrawFitted(string name, Aabb target, bool flip, bool doubleSided = false)
    {
        var e = Get(name);
        if (e == null) return false;
        Vector3 size = e.Box.Max - e.Box.Min;
        if (size.X < 1e-4f || size.Y < 1e-4f || size.Z < 1e-4f) return false;

        Vector3 scale = target.Size / size;
        // Where the model's lowest corner ends up after scaling (and turning, if flipped).
        Vector3 corner = flip
            ? new Vector3(-e.Box.Max.X * scale.X, e.Box.Min.Y * scale.Y, -e.Box.Max.Z * scale.Z)
            : e.Box.Min * scale;
        Draw(e.Model, target.Min - corner, flip ? 180f : 0f, scale, doubleSided);
        return true;
    }

    /// <summary>Uniformly scale so the model is `height` tall, standing on `basePos` (trees).</summary>
    public static bool DrawToHeight(string name, Vector3 basePos, float height, float yawDegrees, bool doubleSided = false)
    {
        var e = Get(name);
        if (e == null) return false;
        float modelHeight = e.Box.Max.Y - e.Box.Min.Y;
        if (modelHeight < 1e-4f) return false;
        float s = height / modelHeight;
        Draw(e.Model, basePos - new Vector3(0f, e.Box.Min.Y * s, 0f), yawDegrees, new Vector3(s), doubleSided);
        return true;
    }

    /// <summary>Uniformly scale so the model's footprint radius is `radius` (plants).</summary>
    public static bool DrawToRadius(string name, Vector3 basePos, float radius, float yawDegrees, bool doubleSided = true)
    {
        var e = Get(name);
        if (e == null) return false;
        Vector3 size = e.Box.Max - e.Box.Min;
        float modelRadius = MathF.Max(size.X, size.Z) * 0.5f;
        if (modelRadius < 1e-4f) return false;
        float s = radius / modelRadius;
        Draw(e.Model, basePos - new Vector3(0f, e.Box.Min.Y * s, 0f), yawDegrees, new Vector3(s), doubleSided);
        return true;
    }

    /// <summary>Draw at a fixed scale (grass clumps).</summary>
    public static bool DrawAtScale(string name, Vector3 basePos, float scale, float yawDegrees, bool doubleSided = true)
    {
        var e = Get(name);
        if (e == null) return false;
        Draw(e.Model, basePos - new Vector3(0f, e.Box.Min.Y * scale, 0f), yawDegrees, new Vector3(scale), doubleSided);
        return true;
    }

    static void Draw(Model model, Vector3 position, float yawDegrees, Vector3 scale, bool doubleSided)
    {
        if (doubleSided) Rlgl.DisableBackfaceCulling();
        DrawModelEx(model, position, Vector3.UnitY, yawDegrees, scale, Color.White);
        if (doubleSided) Rlgl.EnableBackfaceCulling();
    }
}

/// <summary>
/// The shader every Blender model is drawn with: smooth sunlight and shade from the model's own
/// normals, leaves lit from either side, and the same distance fog as the rest of the level.
/// One shared shader for the whole run; each level sets its lighting with Configure.
/// </summary>
public static class ModelShading
{
    const string VertexShader = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
uniform mat4 mvp;
uniform mat4 matModel;
uniform mat4 matNormal;
out vec3 fragPos;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragNormal;
void main()
{
    fragPos = vec3(matModel * vec4(vertexPosition, 1.0));
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragNormal = normalize(vec3(matNormal * vec4(vertexNormal, 0.0)));
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
";

    const string FragmentShader = @"#version 330
in vec3 fragPos;
in vec2 fragTexCoord;
in vec4 fragColor;
in vec3 fragNormal;
uniform sampler2D texture0;
uniform vec4 colDiffuse;
uniform int lit;
uniform vec3 sunDir;
uniform vec3 sunColor;
uniform vec3 ambientColor;
uniform vec3 cameraPos;
uniform vec3 fogColor;
uniform float fogStart;
uniform float fogEnd;
out vec4 finalColor;
void main()
{
    // Blender exports vertex colors in linear space; bring them back to display colors.
    vec3 vcol = pow(max(fragColor.rgb, vec3(0.0)), vec3(1.0 / 2.2));
    vec4 base = texture(texture0, fragTexCoord) * colDiffuse * vec4(vcol, fragColor.a);
    if (lit == 0) { finalColor = base; return; }

    vec3 n = normalize(fragNormal);
    if (!gl_FrontFacing) n = -n;                    // leaves are lit on whichever side you see
    float sun = max(dot(n, normalize(sunDir)), 0.0);
    float sky = 0.55 + 0.45 * n.y;
    vec3 col = base.rgb * (ambientColor * sky + sunColor * sun);

    float fog = clamp((length(cameraPos - fragPos) - fogStart) / max(fogEnd - fogStart, 0.001), 0.0, 1.0);
    finalColor = vec4(mix(col, fogColor, fog), base.a);
}
";

    static Shader? shader;

    public static Shader Shader => shader ??= LoadShaderFromMemory(VertexShader, FragmentShader);

    /// <summary>Set the lighting for the current level (null = plain, unlit colors).</summary>
    public static void Configure(LightingData? data, Color fogColor)
    {
        Shader s = Shader;
        SetShaderValue(s, GetShaderLocation(s, "lit"), data != null ? 1 : 0, ShaderUniformDataType.Int);
        if (data == null) return;

        Vector3 sunDir = LevelLoader.ToVector3(data.SunDirection);
        if (sunDir.LengthSquared() < 1e-6f) sunDir = GameSettings.SunDirection;
        SetShaderValue(s, GetShaderLocation(s, "sunDir"), Vector3.Normalize(sunDir), ShaderUniformDataType.Vec3);
        SetShaderValue(s, GetShaderLocation(s, "sunColor"), Rgb(MathUtil.ParseHexColor(data.SunColor, Color.White)) * data.SunStrength, ShaderUniformDataType.Vec3);
        SetShaderValue(s, GetShaderLocation(s, "ambientColor"), Rgb(MathUtil.ParseHexColor(data.AmbientColor, Color.Gray)), ShaderUniformDataType.Vec3);
        SetShaderValue(s, GetShaderLocation(s, "fogColor"), Rgb(fogColor), ShaderUniformDataType.Vec3);
        SetShaderValue(s, GetShaderLocation(s, "fogStart"), data.FogStart, ShaderUniformDataType.Float);
        SetShaderValue(s, GetShaderLocation(s, "fogEnd"), data.FogEnd, ShaderUniformDataType.Float);
    }

    public static void SetCamera(Vector3 position)
        => SetShaderValue(Shader, GetShaderLocation(Shader, "cameraPos"), position, ShaderUniformDataType.Vec3);

    static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);
}
