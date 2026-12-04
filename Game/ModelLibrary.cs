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
    public static readonly string[] Trees = { "tree_a", "tree_b", "tree_c", "tree_d" };
    // Real foliage: Megascans plant scans from Fab, clumped by Art/build_real.py (plant_banana, plant_fern and
    // plant_bush are still there for anything that asks for them by name).
    public static readonly string[] BigLeafPlants = { "plant_fern_real", "plant_fern_real_b", "plant_anthurium" };
    // Bushes: clumps of Taro scans, ~1-2k triangles each (Art/build_real.py).
    public static readonly string[] Bushes = { "bush_a", "bush_b", "bush_c" };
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
/// contains "Leaf" or "Leaves" never get a surface texture, so a tree's bark is textured but its leaves aren't.
/// Missing files are remembered, and callers fall back to the old shape drawing.
/// </summary>
public static class ModelLibrary
{
    /// <summary>LeafMaterial per raylib material: 0 solid, 1 leaves (lit from either side, glow when the sun is
    /// behind them), 2 foliage cards (leaves whose normals were set by hand to round the clump off: kept as they are).</summary>
    sealed record Entry(Model Model, BoundingBox Box, float[] LeafMaterial);

    static readonly Dictionary<string, Entry?> cache = new();

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Content", "Models");

    /// <summary>Where a model's file is.</summary>
    public static string PathFor(string name) => Path.Combine(Folder, name + ".glb");

    static Entry? Get(string name)
    {
        if (cache.TryGetValue(name, out var cached)) return cached;

        using var _ = RelicEngine.Core.Profiler.Measure("load: models");
        Entry? entry = null;
        string path = PathFor(name);
        if (File.Exists(path))
        {
            Model model = LoadModel(path);
            if (model.MeshCount > 0)
            {
                Shader shader = ModelShading.Shader;
                unsafe
                {
                    for (int i = 0; i < model.MaterialCount; i++)
                    {
                        model.Materials[i].Shader = shader;
                        // Pictures on models (foliage cards, scans) need mipmaps, or they shimmer in the distance.
                        Texture2D tex = model.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Texture;
                        if (tex.Id > 1 && tex.Mipmaps <= 1)
                        {
                            GenTextureMipmaps(ref tex);
                            SetTextureFilter(tex, TextureFilter.Trilinear);
                            model.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Texture = tex;
                        }
                    }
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
    static float[] LeafMaterials(string path, int materialCount)
    {
        var leaf = new float[Math.Max(materialCount, 1)];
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
                if (j + 1 < leaf.Length && m.TryGetProperty("name", out var n))
                {
                    string name = n.GetString() ?? "";
                    if (name.Contains("leaf", StringComparison.OrdinalIgnoreCase) || name.Contains("leaves", StringComparison.OrdinalIgnoreCase))
                        leaf[j + 1] = name.Contains("card", StringComparison.OrdinalIgnoreCase) ? 2f : 1f;
                }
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

    /// <summary>Load these now (a level's load phase), so the first frame that draws them doesn't stall on the disk.</summary>
    public static void Preload(IEnumerable<string> names)
    {
        foreach (string name in names.Distinct()) Get(name);
    }

    /// <summary>
    /// The models a level will draw: those it names, the sets its styles and plants pick from, and the characters.
    /// shortcut: covers the named and styled models; anything drawn by name elsewhere still loads on first use.
    /// </summary>
    public static IEnumerable<string> UsedBy(LevelData level)
    {
        foreach (var b in level.Boxes)
        {
            if (b.Model != null) yield return b.Model;
            if (b.Style == "tree") foreach (var m in ModelSets.Trees) yield return m;
            if (b.Style == "rock") foreach (var m in ModelSets.RoundRocks) yield return m;
        }
        foreach (var d in level.Decor)
            if (d.Model != null) yield return d.Model;
        if (level.Foliage is { Count: > 0 })
            foreach (var m in ModelSets.BigLeafPlants.Concat(ModelSets.Bushes)) yield return m;
    }

    /// <summary>For instanced drawing (foliage): the loaded model, its box, and each material's leaf kind.</summary>
    internal static bool TryGet(string name, out Model model, out BoundingBox box, out float[] leafKinds)
    {
        var e = Get(name);
        model = e?.Model ?? default; box = e?.Box ?? default; leafKinds = e?.LeafMaterial ?? Array.Empty<float>();
        return e != null;
    }

    /// <summary>The model's own size in meters (null if the file is missing).</summary>
    public static Vector3? Size(string name) => Get(name) is { } e ? e.Box.Max - e.Box.Min : null;

    /// <summary>Every model in Content/Models, by name.</summary>
    /// <summary>Animated characters (skinned, posed by CharacterRig): not props to place.</summary>
    public static readonly string[] CharacterModels = { "explorer" };

    public static string[] Available()
        => Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, "*.glb").Select(f => Path.GetFileNameWithoutExtension(f))
                       .Where(n => !CharacterModels.Contains(n) && !n.EndsWith("_full")).OrderBy(n => n).ToArray()   // *_full: FullBody's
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
    /// <summary>
    /// rooted: the model's own origin is ground level (trees: their roots run on below it, into the ground),
    /// so it stands with its origin on basePos and is scaled so its top is `height` above it.
    /// </summary>
    public static bool DrawToHeight(string name, Vector3 basePos, float height, float yawDegrees, bool doubleSided = false, Surface surface = Surface.None,
                                    bool rooted = false)
    {
        var e = Get(name);
        if (e == null) return false;
        if (rooted && e.Box.Max.Y > 1e-4f)
        {
            float rs = height / e.Box.Max.Y;
            Draw(e, basePos, yawDegrees, new Vector3(rs), doubleSided, surface);
            return true;
        }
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

    /// <summary>
    /// How much the next models bend in the wind (plants set it while they draw, then put it back to 0).
    /// Roughly: grass 0.12, big leaves 0.07, bushes 0.04.
    /// </summary>
    public static float Sway { get; set; }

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
        float footY = position.Y + e.Box.Min.Y * scale.Y;

        if (doubleSided) Rlgl.DisableBackfaceCulling();
        for (int i = 0; i < model.MeshCount; i++)
        {
            int material = model.MeshMaterial[i];
            float leafKind = material >= 0 && material < e.LeafMaterial.Length ? e.LeafMaterial[material] : 0f;
            bool leafy = leafKind > 0f;
            ModelShading.SetSurface(leafy ? Surface.None : surface);
            ModelShading.SetWind(Sway, footY, leafy && DevTools.Wind ? GameSettings.LeafFlutter : 0f, leafKind);
            DrawMesh(model.Meshes[i], model.Materials[material], transform);
        }
        ModelShading.SetSurface(Surface.None);
        ModelShading.SetWind(0f, 0f, 0f);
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
uniform float worldTime;
uniform float sway;       // how far this model bends in the wind (0 = rigid: rocks, crates, pillars)
uniform float swayBase;   // world height of the model's foot (it doesn't move; the top moves most)
uniform float flutter;    // leaves quivering (meters)
uniform float leaf;       // 2 = foliage cards (their shading is painted into the vertex colors already)
out vec3 fragPos;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragNormal;
out float fragShade;
void main()
{
    vec3 wp = vec3(matModel * vec4(vertexPosition, 1.0));
    vec3 disp = vec3(0.0);
    // Plants are darker low down, inside the clump where little light gets in.
    fragShade = sway > 0.0 && leaf < 1.5 ? clamp(0.55 + (wp.y - swayBase) * 0.55, 0.55, 1.0) : 1.0;
    if (sway > 0.0)
    {
        // Bends from the root: slow sway, a faster shiver on top, and gusts that come and go.
        float h = max(wp.y - swayBase, 0.0);
        float bend = sway * h * h / (h + 0.35);
        float t = worldTime;
        float gust = 0.6 + 0.4 * sin(t * 0.37 + wp.x * 0.05 + wp.z * 0.03);
        vec2 wave = vec2(sin(t * 1.25 + wp.x * 0.31 + wp.z * 0.17), 0.55 * sin(t * 1.05 + wp.z * 0.27 - wp.x * 0.11))
                  + 0.3 * vec2(sin(t * 3.1 + wp.x * 1.3 + wp.z * 0.9), sin(t * 2.7 + wp.z * 1.4 + wp.x * 0.4));
        disp.xz += wave * bend * gust;
    }
    if (flutter > 0.0)
    {
        float ph = wp.x * 2.1 + wp.y * 1.7 + wp.z * 2.5;
        disp += flutter * vec3(sin(worldTime * 5.3 + ph), 0.6 * sin(worldTime * 6.1 + ph * 1.3), cos(worldTime * 4.7 + ph * 0.8));
    }
    // World offset back into the model's own space (the inverse of matModel is the transpose of matNormal).
    vec3 local = vertexPosition + transpose(mat3(matNormal)) * disp;

    fragPos = wp + disp;
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragNormal = normalize(vec3(matNormal * vec4(vertexNormal, 0.0)));
    gl_Position = mvp * vec4(local, 1.0);
}
";

    /// <summary>The fragment shader, shared with FoliageShading (instanced foliage) so both light the same way.</summary>
    internal const string FragmentShader = @"#version 330
in vec3 fragPos;
in vec2 fragTexCoord;
in vec4 fragColor;
in vec3 fragNormal;
in float fragShade;
uniform float leaf;       // 1 leaves (sunlight shines through them from behind), 2 foliage cards (normals kept as built)
uniform vec2 fade;        // foliage: fades out (dithered) between these distances; 0, 0 = never
uniform vec2 nearFade;    // foliage, the game's view only: gone nearer the camera than x, whole from y; 0, 0 = never
uniform vec4 seeThrough;  // foliage, the game's view only: the player (xyz) and a radius (w): plants in the way of the camera dissolve; w 0 = off
uniform vec3 bodyFade;    // the player's own draws only: the parts of him nearer the camera than y (m) dissolve, up to z at x and nearer (z 0 = off)...
uniform vec3 bodyView;    // ...and only those in the middle of the view (this is where it looks): what would block it
uniform float rim;        // characters: soft edge light so they stand out from the scenery (0 = off)
uniform float glassPass;  // see-through models (glass, stains) in the transparent pass: keep faint pixels (0 = off)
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
" + Surfaces.Glsl + LightEngine.Glsl + @"
void main()
{
    // Blender exports vertex colors in linear space; bring them back to display colors.
    vec3 vcol = pow(max(fragColor.rgb, vec3(0.0)), vec3(1.0 / 2.2));
    vec4 base = texture(texture0, fragTexCoord) * colDiffuse * vec4(vcol, fragColor.a);
    if (base.a < (glassPass > 0.5 ? 0.01 : 0.45)) discard;   // foliage cards: only the leaves, not the card around them
    bool leafy = leaf > 0.0;   // only leaves dissolve near the camera; rocks and people never
    bool seeThru = leafy || surface == 4;   // leaves and tree trunks (bark) dissolve in the camera's way: trees don't push the camera in, so a trunk could hide you
    if (fade.y > 0.0 || (leafy && nearFade.y > 0.0) || (seeThru && seeThrough.w > 0.0))
    {
        // Far foliage dissolves away in a fine pattern instead of popping out (screen-door fade); so does foliage
        // right in front of the camera, so a bush the camera backs into never fills the screen with flat leaves.
        const float bayer[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
        float dist = length(cameraPos - fragPos);
        float f = fade.y > 0.0 ? clamp((dist - fade.x) / max(fade.y - fade.x, 0.001), 0.0, 1.0) : 0.0;
        if (leafy && nearFade.y > 0.0) f = max(f, 1.0 - clamp((dist - nearFade.x) / max(nearFade.y - nearFade.x, 0.001), 0.0, 1.0));
        if (seeThru && seeThrough.w > 0.0)
        {
            // A tube from the camera to the player: leaves and trunks inside it (short of the player) dissolve, softly at its wall.
            vec3 seg = seeThrough.xyz - cameraPos;
            float t = clamp(dot(fragPos - cameraPos, seg) / max(dot(seg, seg), 0.0001), 0.0, 1.0);
            float off = length(fragPos - (cameraPos + seg * t));
            float inTube = 1.0 - smoothstep(seeThrough.w * 0.5, seeThrough.w, off);
            f = max(f, inTube * (1.0 - smoothstep(0.85, 1.0, t)));
        }
        int bx = int(mod(gl_FragCoord.x, 4.0)), by = int(mod(gl_FragCoord.y, 4.0));
        if (f > (bayer[bx + by * 4] + 0.5) / 16.0) discard;
    }
    if (bodyFade.z > 0.0)
    {
        // A wall forcing the camera in: the parts of the player near it and in the middle of the view (his head, a
        // shoulder) turn mostly see-through in the same screen-door way, so the view is never a head; the rest of him stays.
        const float order[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
        float d = length(cameraPos - fragPos);
        float g = bodyFade.z * (1.0 - smoothstep(bodyFade.x, bodyFade.y, d))
                * smoothstep(0.82, 0.97, dot((fragPos - cameraPos) / max(d, 0.001), bodyView));   // (within 15-35 degrees of the middle)
        int gx = int(mod(gl_FragCoord.x, 4.0)), gy = int(mod(gl_FragCoord.y, 4.0));
        if (g > (order[gx + gy * 4] + 0.5) / 16.0) discard;
    }

    vec3 n = normalize(fragNormal);
    // Leaves are lit on whichever side you see. Foliage cards keep the normals they were built with, which
    // point out from the middle of the bush, so the whole clump shades like one rounded mass.
    if (!gl_FrontFacing && leaf < 1.5) n = -n;
    vec3 detail;
    applySurface(fragPos, n, detail);               // rock / stone / bark texture and bumps (never on leaves)
    base.rgb *= detail;
    if (lit == 0) { finalColor = base; return; }

    // Sun (with shadows), sky and ground bounce, placed lights, highlights: see LightEngine.
    // Leaves let light through from behind and are a little glossy.
    float gloss = leaf > 1.5 ? 0.15 : leaf > 0.5 ? 0.4 : surface == 3 ? 0.35 : surface == 2 ? 0.25 : 0.1;
    vec3 col = lightUp(base.rgb, fragPos, n, min(leaf, 1.0) * 0.45, gloss) * fragShade;
    if (rim > 0.0)
    {
        float edge = pow(1.0 - max(dot(n, normalize(cameraPos - fragPos)), 0.0), 6.0);
        col += (sunColor * 0.5 + ambientColor * 0.5) * edge * rim * (0.6 + 0.4 * base.rgb);
    }

    float fog = clamp((length(cameraPos - fragPos) - fogStart) / max(fogEnd - fogStart, 0.001), 0.0, 1.0);
    finalColor = vec4(applyMist(mix(col, fogColor, fog), fragPos, cameraPos), base.a);
}
";

    static Shader? shader;
    static SurfaceUniforms? surfaces;

    public static Shader Shader => shader ??= Load();

    static Shader Load()
    {
        Shader s = LoadShaderFromMemory(VertexShader, FragmentShader);
        LightEngine.Register(s);
        return s;
    }

    /// <summary>What the next model part is made of. Models draw one at a time, so no flush is needed.</summary>
    public static void SetSurface(Surface s) => (surfaces ??= new SurfaceUniforms(Shader)).Set(s);

    /// <summary>Set the lighting for the current level (null = plain, unlit colors). Foliage shares it.</summary>
    public static void Configure(LightingData? data, Color fogColor)
    {
        ApplyLighting(Shader, data, fogColor);
        ApplyLighting(FoliageShading.Shader, data, fogColor);
    }

    internal static void ApplyLighting(Shader s, LightingData? data, Color fogColor)
    {
        SetShaderValue(s, GetShaderLocation(s, "lit"), data != null ? 1 : 0, ShaderUniformDataType.Int);
        Surfaces.SetAtmosphere(s, data);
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

    /// <summary>Once a frame: where the camera is, and the clock the wind and mist run on (models and foliage).</summary>
    public static void SetCamera(Vector3 position)
    {
        float t = (float)(Clock.Now % 10000.0);
        foreach (Shader s in new[] { Shader, FoliageShading.Shader })
        {
            SetShaderValue(s, GetShaderLocation(s, "cameraPos"), position, ShaderUniformDataType.Vec3);
            SetShaderValue(s, GetShaderLocation(s, "worldTime"), t, ShaderUniformDataType.Float);
        }
    }

    static int swayLoc = -2, swayBaseLoc, flutterLoc, leafLoc;
    static float sentSway = -1f, sentSwayBase = float.NaN, sentFlutter = -1f, sentLeaf = -1f;

    /// <summary>Wind for the next model part: how much it bends, where its foot is, how its leaves quiver.</summary>
    public static void SetWind(float sway, float swayBase, float flutter, float leaf = 0f)
    {
        if (swayLoc == -2)
        {
            swayLoc = GetShaderLocation(Shader, "sway");
            swayBaseLoc = GetShaderLocation(Shader, "swayBase");
            flutterLoc = GetShaderLocation(Shader, "flutter");
            leafLoc = GetShaderLocation(Shader, "leaf");
        }
        float lf = leaf;
        if (lf != sentLeaf) { sentLeaf = lf; SetShaderValue(Shader, leafLoc, lf, ShaderUniformDataType.Float); }
        if (sway != sentSway) { sentSway = sway; SetShaderValue(Shader, swayLoc, sway, ShaderUniformDataType.Float); }
        if (sway > 0f && swayBase != sentSwayBase) { sentSwayBase = swayBase; SetShaderValue(Shader, swayBaseLoc, swayBase, ShaderUniformDataType.Float); }
        if (flutter != sentFlutter) { sentFlutter = flutter; SetShaderValue(Shader, flutterLoc, flutter, ShaderUniformDataType.Float); }
    }

    /// <summary>
    /// The game's own view only: leaves nearer the camera than the near-fade distances, or between it and `target` (the
    /// player's chest), dissolve; null = off (shadow maps, the editor, pictures of models). Models and foliage both.
    /// </summary>
    public static void SetViewFades(Vector3? target)
    {
        var near = target != null ? new Vector2(GameSettings.FoliageNearFadeGone, GameSettings.FoliageNearFadeWhole) : Vector2.Zero;
        var tube = target is Vector3 p ? new Vector4(p, GameSettings.FoliageSeeThroughRadius) : Vector4.Zero;
        foreach (Shader s in new[] { Shader, FoliageShading.Shader })
        {
            SetShaderValue(s, GetShaderLocation(s, "nearFade"), near, ShaderUniformDataType.Vec2);
            SetShaderValue(s, GetShaderLocation(s, "seeThrough"), tube, ShaderUniformDataType.Vec4);
        }
    }

    static int bodyFadeLoc = -2;

    /// <summary>For the player's own draws only (set just before them, 0 right after): his parts nearer the camera than
    /// `whole` m dissolve, up to `amount` (under 1: never gone) at `gone` m and nearer.</summary>
    public static void SetBodyFade(float gone, float whole, float amount, Vector3 view = default)
    {
        if (bodyFadeLoc == -2) bodyFadeLoc = GetShaderLocation(Shader, "bodyFade");
        SetShaderValue(Shader, bodyFadeLoc, new Vector3(gone, whole, amount), ShaderUniformDataType.Vec3);
        SetShaderValue(Shader, GetShaderLocation(Shader, "bodyView"), view, ShaderUniformDataType.Vec3);
    }

    static int glassLoc = -2;

    /// <summary>The next models are see-through (vertex alpha: glass, stains), drawn after everything solid: keep faint pixels.</summary>
    public static void SetGlass(bool on)
    {
        if (glassLoc == -2) glassLoc = GetShaderLocation(Shader, "glassPass");
        SetShaderValue(Shader, glassLoc, on ? 1f : 0f, ShaderUniformDataType.Float);
    }

    static int rimLoc = -2;

    /// <summary>A soft light round the edges of the next draws (characters, so they read against busy scenery); 0 = off.</summary>
    public static void SetRim(float amount)
    {
        if (rimLoc == -2) rimLoc = GetShaderLocation(Shader, "rim");
        SetShaderValue(Shader, rimLoc, amount, ShaderUniformDataType.Float);
    }

    static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);
}
