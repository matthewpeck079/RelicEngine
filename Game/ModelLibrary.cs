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

    // Ruins and props are named straight from the level file with "model" (e.g. "pillar").
    // Made by Art/build_assets.py: pillar, pillar_broken, carved_block, rubble, crate, barrel.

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
/// Every model is drawn with ModelShading, so it gets the level's sun, shade and fog, plus the
/// surface texture the caller asks for (rock, stone, bark...). Parts whose Blender material name
/// contains "Leaf" never get a surface texture, so a tree's bark is textured but its leaves aren't.
/// Missing files are remembered, and callers fall back to the old shape drawing.
/// </summary>
public static class ModelLibrary
{
    sealed record Entry(Model Model, BoundingBox Box, bool[] LeafMaterial);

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
                entry = new Entry(model, GetModelBoundingBox(model), LeafMaterials(path, model.MaterialCount));
            }
        }
        cache[name] = entry;
        return entry;
    }

    /// <summary>
    /// Reads the material names out of the .glb (raylib doesn't keep them) and marks the leafy ones.
    /// raylib puts its own default material first, so the file's material j is raylib's j + 1.
    /// </summary>
    static bool[] LeafMaterials(string path, int materialCount)
    {
        var leaf = new bool[Math.Max(materialCount, 1)];
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67) return leaf; // "glTF"
            int jsonLength = BitConverter.ToInt32(bytes, 12);
            if (jsonLength <= 0 || 20 + jsonLength > bytes.Length) return leaf;
            using var doc = System.Text.Json.JsonDocument.Parse(new ReadOnlyMemory<byte>(bytes, 20, jsonLength));
            if (!doc.RootElement.TryGetProperty("materials", out var materials)) return leaf;
            int j = 0;
            foreach (var m in materials.EnumerateArray())
            {
                if (j + 1 < leaf.Length && m.TryGetProperty("name", out var n)
                    && (n.GetString() ?? "").Contains("leaf", StringComparison.OrdinalIgnoreCase))
                    leaf[j + 1] = true;
                j++;
            }
        }
        catch (Exception)
        {
            // Unreadable names just mean no part is treated as leaves.
        }
        return leaf;
    }

    public static bool Has(string name) => Get(name) != null;

    /// <summary>The model's own size in meters (null if the file is missing).</summary>
    public static Vector3? Size(string name) => Get(name) is { } e ? e.Box.Max - e.Box.Min : null;

    /// <summary>Every model in Content/Models, by name.</summary>
    /// <summary>Animated characters (skinned, posed by CharacterRig): not props to place.</summary>
    public static readonly string[] CharacterModels = { "explorer" };

    public static string[] Available()
        => Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, "*.glb").Select(f => Path.GetFileNameWithoutExtension(f))
                       .Where(n => !CharacterModels.Contains(n)).OrderBy(n => n).ToArray()
            : Array.Empty<string>();

    /// <summary>
    /// Stretch the model to fill a box exactly (rocks, pillars, crates), turned by `turn` quarter turns.
    /// Turned sideways (1 or 3), the model's width fills the box's depth and the other way round.
    /// </summary>
    public static bool DrawFitted(string name, Aabb target, int turn, bool doubleSided = false, Surface surface = Surface.None)
    {
        var e = Get(name);
        if (e == null) return false;
        Vector3 size = e.Box.Max - e.Box.Min;
        if (size.X < 1e-4f || size.Y < 1e-4f || size.Z < 1e-4f) return false;

        turn = ((turn % 4) + 4) % 4;
        bool sideways = (turn & 1) == 1;
        Vector3 want = target.Size;
        var scale = new Vector3(
            (sideways ? want.Z : want.X) / size.X,
            want.Y / size.Y,
            (sideways ? want.X : want.Z) / size.Z);
        // Centered on its own middle, turning can't push it out of the box whichever way it turns.
        Vector3 pivot = (e.Box.Min + e.Box.Max) * 0.5f;
        Draw(e, target.Center, turn * 90f, scale, doubleSided, surface, pivot);
        return true;
    }

    /// <summary>Uniformly scale so the model is `height` tall, standing on `basePos` (trees).</summary>
    public static bool DrawToHeight(string name, Vector3 basePos, float height, float yawDegrees, bool doubleSided = false, Surface surface = Surface.None)
    {
        var e = Get(name);
        if (e == null) return false;
        float modelHeight = e.Box.Max.Y - e.Box.Min.Y;
        if (modelHeight < 1e-4f) return false;
        float s = height / modelHeight;
        Draw(e, basePos - new Vector3(0f, e.Box.Min.Y * s, 0f), yawDegrees, new Vector3(s), doubleSided, surface);
        return true;
    }

    /// <summary>Uniformly scale so the model's footprint radius is `radius` (plants).</summary>
    public static bool DrawToRadius(string name, Vector3 basePos, float radius, float yawDegrees, bool doubleSided = true, Surface surface = Surface.None)
    {
        var e = Get(name);
        if (e == null) return false;
        Vector3 size = e.Box.Max - e.Box.Min;
        float modelRadius = MathF.Max(size.X, size.Z) * 0.5f;
        if (modelRadius < 1e-4f) return false;
        float s = radius / modelRadius;
        Draw(e, basePos - new Vector3(0f, e.Box.Min.Y * s, 0f), yawDegrees, new Vector3(s), doubleSided, surface);
        return true;
    }

    /// <summary>Draw at a fixed scale (grass clumps).</summary>
    public static bool DrawAtScale(string name, Vector3 basePos, float scale, float yawDegrees, bool doubleSided = true, Surface surface = Surface.None)
    {
        var e = Get(name);
        if (e == null) return false;
        Draw(e, basePos - new Vector3(0f, e.Box.Min.Y * scale, 0f), yawDegrees, new Vector3(scale), doubleSided, surface);
        return true;
    }

    /// <summary>Same as raylib's DrawModelEx, but one part at a time so each part gets its own surface.</summary>
    static unsafe void Draw(Entry e, Vector3 position, float yawDegrees, Vector3 scale, bool doubleSided, Surface surface,
                            Vector3 pivot = default)
    {
        Model model = e.Model;
        Matrix4x4 transform = Raymath.MatrixMultiply(
            Raymath.MatrixMultiply(
                Raymath.MatrixMultiply(Raymath.MatrixTranslate(-pivot.X, -pivot.Y, -pivot.Z),
                                       Raymath.MatrixScale(scale.X, scale.Y, scale.Z)),
                Raymath.MatrixRotate(Vector3.UnitY, yawDegrees * (MathF.PI / 180f))),
            Raymath.MatrixTranslate(position.X, position.Y, position.Z));
        transform = Raymath.MatrixMultiply(model.Transform, transform);

        if (doubleSided) Rlgl.DisableBackfaceCulling();
        for (int i = 0; i < model.MeshCount; i++)
        {
            int material = model.MeshMaterial[i];
            bool leafy = material >= 0 && material < e.LeafMaterial.Length && e.LeafMaterial[material];
            ModelShading.SetSurface(leafy ? Surface.None : surface);
            DrawMesh(model.Meshes[i], model.Materials[material], transform);
        }
        ModelShading.SetSurface(Surface.None);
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
" + Surfaces.Glsl + @"
void main()
{
    // Blender exports vertex colors in linear space; bring them back to display colors.
    vec3 vcol = pow(max(fragColor.rgb, vec3(0.0)), vec3(1.0 / 2.2));
    vec4 base = texture(texture0, fragTexCoord) * colDiffuse * vec4(vcol, fragColor.a);

    vec3 n = normalize(fragNormal);
    if (!gl_FrontFacing) n = -n;                    // leaves are lit on whichever side you see
    vec3 detail;
    applySurface(fragPos, n, detail);               // rock / stone / bark texture and bumps (never on leaves)
    base.rgb *= detail;
    if (lit == 0) { finalColor = base; return; }

    float sun = max(dot(n, normalize(sunDir)), 0.0);
    float sky = 0.55 + 0.45 * n.y;
    vec3 col = base.rgb * (ambientColor * sky + sunColor * sun);

    float fog = clamp((length(cameraPos - fragPos) - fogStart) / max(fogEnd - fogStart, 0.001), 0.0, 1.0);
    finalColor = vec4(mix(col, fogColor, fog), base.a);
}
";

    static Shader? shader;
    static SurfaceUniforms? surfaces;

    public static Shader Shader => shader ??= LoadShaderFromMemory(VertexShader, FragmentShader);

    /// <summary>What the next model part is made of. Models draw one at a time, so no flush is needed.</summary>
    public static void SetSurface(Surface s) => (surfaces ??= new SurfaceUniforms(Shader)).Set(s);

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
