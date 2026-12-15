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
    /// behind them), 2 foliage cards (leaves whose normals were set by hand to round the clump off: kept as they are).
    /// Normals: each material's own normal map (id 0: none), taken off the material so raylib doesn't bind it to a
    /// unit the surfaces use; DrawWith binds it to Bumps.ModelNormalUnit.</summary>
    sealed record Entry(Model Model, BoundingBox Box, float[] LeafMaterial, Texture2D[] Normals)
    {
        public float Ground;   // ModelShading's ground: 1 a level's terrain (rbx_*_terrain), 2 a street (city_street)
    }

    static readonly Dictionary<string, Entry?> cache = new();

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Content", "Models");

    /// <summary>Where a model's file is.</summary>
    public static string PathFor(string name) => Path.Combine(Folder, name + ".glb");

    /// <summary>Drop models from memory (their files changed: the live window reloads them on next use).</summary>
    public static void Forget(IEnumerable<string> names)
    {
        foreach (string name in names)
            if (partSizes.Remove(name) | cache.Remove(name, out var e) && e != null)
            {
                ModelShading.Release(e.Model); UnloadModel(e.Model);
                foreach (var t in e.Normals) if (t.Id > 1) UnloadTexture(t);
            }
    }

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
                ModelShading.Use(model);
                var normals = new Texture2D[Math.Max(model.MaterialCount, 1)];
                unsafe
                {
                    var dropped = new HashSet<uint>();
                    for (int i = 0; i < model.MaterialCount; i++)
                    {
                        // Its normal map is kept for DrawWith; the other maps (metal, roughness, occlusion...) the shader
                        // never reads, and raylib would bind them over the surfaces' units (1-8), so they go.
                        Texture2D nt = model.Materials[i].Maps[(int)MaterialMapIndex.Normal].Texture;
                        if (nt.Id > 1)
                        {
                            if (nt.Mipmaps <= 1) GenTextureMipmaps(ref nt);
                            SetTextureFilter(nt, TextureFilter.Trilinear);
                            normals[i] = nt;
                            model.Materials[i].Maps[(int)MaterialMapIndex.Normal].Texture = default;
                        }
                        foreach (var map in new[] { MaterialMapIndex.Metalness, MaterialMapIndex.Roughness, MaterialMapIndex.Occlusion,
                                                    MaterialMapIndex.Emission, MaterialMapIndex.Height })
                        {
                            Texture2D t = model.Materials[i].Maps[(int)map].Texture;
                            if (t.Id > 1 && t.Id != nt.Id && dropped.Add(t.Id)) UnloadTexture(t);
                            if (t.Id > 1) model.Materials[i].Maps[(int)map].Texture = default;
                        }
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
                entry = new Entry(model, GetModelBoundingBox(model), LeafMaterials(path, model.MaterialCount), normals)
                {
                    Ground = name.EndsWith("_terrain") ? 1f : name.StartsWith("city_street") ? 2f : 0f,
                };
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
        string[] names = MaterialNames(path, materialCount);
        var leaf = new float[names.Length];
        for (int i = 0; i < names.Length; i++)
            if (names[i].Contains("leaf", StringComparison.OrdinalIgnoreCase) || names[i].Contains("leaves", StringComparison.OrdinalIgnoreCase))
                leaf[i] = names[i].Contains("card", StringComparison.OrdinalIgnoreCase) ? 2f : 1f;
        return leaf;
    }

    /// <summary>Each raylib material's name from the .glb ("" for raylib's own default, first, and any unreadable).</summary>
    internal static string[] MaterialNames(string path, int materialCount)
    {
        var names = Enumerable.Repeat("", Math.Max(materialCount, 1)).ToArray();
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67) return names; // "glTF"
            int jsonLength = BitConverter.ToInt32(bytes, 12);
            if (jsonLength <= 0 || 20 + jsonLength > bytes.Length) return names;
            using var doc = System.Text.Json.JsonDocument.Parse(new ReadOnlyMemory<byte>(bytes, 20, jsonLength));
            if (!doc.RootElement.TryGetProperty("materials", out var materials)) return names;
            int j = 0;
            foreach (var m in materials.EnumerateArray())
            {
                if (j + 1 < names.Length && m.TryGetProperty("name", out var n)) names[j + 1] = n.GetString() ?? "";
                j++;
            }
        }
        catch (Exception)
        {
            // Unreadable names just mean no part is anything special.
        }
        return names;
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
        if (level.Boxes.Any(b => b.Crumbles))   // what breaks off them is drawn from the rubble's pool (no level names it)
            foreach (var m in RubblePool.Models) yield return m;
        if (level.Boxes.Any(b => b.Group == "NorthFlatRocket.Floor"))   // the rocket's helicopter (Crumbling.Helicopter.cs)
            foreach (var m in new[] { "heli_body", "heli_rotor", "heli_tail_rotor", "rpg" }) yield return m;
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

    /// <summary>Does a ray hit the model as DrawFitted would draw it into `target`, within `maxDistance`? (For checks, not
    /// play: every triangle is tested. Crumbling.FloatingThings asks it what holds a wall's picture up.)</summary>
    public static unsafe bool RayHitsFitted(string name, Aabb target, int turn, Vector3 from, Vector3 dir, float maxDistance)
    {
        var e = Get(name);
        if (e == null) return false;
        Vector3 size = e.Box.Max - e.Box.Min;
        if (size.X < 1e-4f || size.Y < 1e-4f || size.Z < 1e-4f) return false;
        turn = ((turn % 4) + 4) % 4;
        bool sideways = (turn & 1) == 1;
        Vector3 want = target.Size, pivot = (e.Box.Min + e.Box.Max) * 0.5f, at = target.Center;
        var scale = new Vector3((sideways ? want.Z : want.X) / size.X, want.Y / size.Y, (sideways ? want.X : want.Z) / size.Z);
        var transform = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixMultiply(
            Raymath.MatrixTranslate(-pivot.X, -pivot.Y, -pivot.Z), Raymath.MatrixScale(scale.X, scale.Y, scale.Z)),
            Raymath.MatrixRotate(Vector3.UnitY, turn * 90f * (MathF.PI / 180f))), Raymath.MatrixTranslate(at.X, at.Y, at.Z));
        transform = Raymath.MatrixMultiply(e.Model.Transform, transform);
        var ray = new Ray(from, dir);
        for (int i = 0; i < e.Model.MeshCount; i++)
        {
            var h = GetRayCollisionMesh(ray, e.Model.Meshes[i], transform);
            if (h.Hit && h.Distance <= maxDistance) return true;
        }
        return false;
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
        DrawWith(e, Raymath.MatrixMultiply(model.Transform, transform), position.Y + e.Box.Min.Y * scale.Y, doubleSided, surface,
                 position.Y + (e.Box.Min.Y - pivot.Y) * scale.Y);   // (the wind's foot leaves the pivot out: plants are tuned to it)
    }

    /// <summary>Draw with a whole transform of its own (model space to world, raylib's row-vector order): things that
    /// bank and pitch, like a helicopter and its spinning rotors.</summary>
    public static bool DrawMatrix(string name, Matrix4x4 world, bool doubleSided = false)
    {
        var e = Get(name);
        if (e == null) return false;
        DrawWith(e, Raymath.MatrixMultiply(e.Model.Transform, world), 0f, doubleSided, Surface.None);   // footY: wind only, and no wind on these
        return true;
    }

    static readonly Dictionary<string, Vector3[]> partSizes = new();

    /// <summary>How many meshes (variants, for a pool like the rubble's) the model has; 0 if it's missing.</summary>
    public static int PartCount(string name) => Get(name)?.Model.MeshCount ?? 0;

    /// <summary>The size of one of the model's meshes (its own box), variant taken round the mesh count.</summary>
    public static unsafe Vector3 PartSize(string name, int variant)
    {
        var e = Get(name);
        if (e == null || e.Model.MeshCount == 0) return Vector3.One;
        if (!partSizes.TryGetValue(name, out var sizes))
        {
            sizes = new Vector3[e.Model.MeshCount];
            for (int i = 0; i < sizes.Length; i++) { var b = GetMeshBoundingBox(e.Model.Meshes[i]); sizes[i] = b.Max - b.Min; }
            partSizes[name] = sizes;
        }
        return sizes[(int)((uint)variant % (uint)sizes.Length)];
    }

    /// <summary>One mesh of the model on its own (a variant of a pool: Rubble.cs), its vertex colours times `tint`.
    /// world: the mesh as built (centred on its middle) to the world, raylib's row-vector order.</summary>
    public static unsafe bool DrawPart(string name, int variant, Matrix4x4 world, Color tint)
    {
        var e = Get(name);
        if (e == null || e.Model.MeshCount == 0) return false;
        int i = (int)((uint)variant % (uint)e.Model.MeshCount);
        int material = e.Model.MeshMaterial[i];
        Material mat = e.Model.Materials[material];
        Color was = mat.Maps[(int)MaterialMapIndex.Albedo].Color;
        mat.Maps[(int)MaterialMapIndex.Albedo].Color = tint;
        DrawMesh(e.Model.Meshes[i], mat, world);
        mat.Maps[(int)MaterialMapIndex.Albedo].Color = was;
        return true;
    }

    /// <summary>Many copies of one mesh in one call, with a shader of the caller's (RubblePool's instanced one).</summary>
    public static unsafe bool DrawPartInstanced(string name, int variant, Matrix4x4[] transforms, int count, Shader shader)
    {
        var e = Get(name);
        if (e == null || e.Model.MeshCount == 0 || count <= 0) return false;
        int i = (int)((uint)variant % (uint)e.Model.MeshCount);
        Material mat = e.Model.Materials[e.Model.MeshMaterial[i]];
        mat.Shader = shader;   // (a copy: the model keeps its own)
        DrawMeshInstanced(e.Model.Meshes[i], mat, transforms, count);
        return true;
    }

    /// <summary>Set round a draw: every part's colour times this (Crumbling's scorched furniture); null = as made.</summary>
    public static Color? Tint;

    static unsafe void DrawWith(Entry e, Matrix4x4 transform, float footY, bool doubleSided, Surface surface, float foot = -1e4f)
    {
        Model model = e.Model;
        if (doubleSided) Rlgl.DisableBackfaceCulling();
        ModelShading.SetGround(e.Ground, foot, e.Ground > 1.5f ? StreetUnion(GroundBox(e.Box, transform)) : default);
        for (int i = 0; i < model.MeshCount; i++)
        {
            int material = model.MeshMaterial[i];
            float leafKind = material >= 0 && material < e.LeafMaterial.Length ? e.LeafMaterial[material] : 0f;
            bool leafy = leafKind > 0f;
            ModelShading.SetSurface(leafy ? Surface.None : surface);
            ModelShading.SetWind(Sway, footY, leafy && DevTools.Wind ? GameSettings.LeafFlutter : 0f, leafKind);
            uint nid = material >= 0 && material < e.Normals.Length ? e.Normals[material].Id : 0;
            ModelShading.SetNormalMap(nid);
            if (Tint is Color tint)
            {   // (the material's own colour times the tint, put back after)
                var mat = model.Materials[material];
                Color was = mat.Maps[(int)MaterialMapIndex.Albedo].Color;
                mat.Maps[(int)MaterialMapIndex.Albedo].Color = new Color((byte)(was.R * tint.R / 255), (byte)(was.G * tint.G / 255), (byte)(was.B * tint.B / 255), was.A);
                DrawMesh(model.Meshes[i], mat, transform);
                mat.Maps[(int)MaterialMapIndex.Albedo].Color = was;
            }
            else DrawMesh(model.Meshes[i], model.Materials[material], transform);
        }
        ModelShading.SetNormalMap(0);
        ModelShading.SetSurface(Surface.None);
        ModelShading.SetWind(0f, 0f, 0f);
        ModelShading.SetGround(0f, -1e4f, default);
        if (doubleSided) Rlgl.EnableBackfaceCulling();
    }

    static readonly List<Vector4> streets = new();

    /// <summary>Street pieces laid end to end are one street: sand blows in at its ends and sides, not across the joins.
    /// shortcut: remembers every piece drawn this run (up to 64); pieces from another level only join if they touch.</summary>
    static Vector4 StreetUnion(Vector4 b)
    {
        if (!streets.Contains(b)) { if (streets.Count >= 64) streets.Clear(); streets.Add(b); }
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var s in streets)
            {
                bool touches = s.X <= b.Z + 0.1f && s.Z >= b.X - 0.1f && s.Y <= b.W + 0.1f && s.W >= b.Y - 0.1f;
                bool inside = s.X >= b.X && s.Y >= b.Y && s.Z <= b.Z && s.W <= b.W;
                if (touches && !inside)
                {
                    b = new Vector4(MathF.Min(b.X, s.X), MathF.Min(b.Y, s.Y), MathF.Max(b.Z, s.Z), MathF.Max(b.W, s.W));
                    grew = true;
                }
            }
        }
        return b;
    }

    /// <summary>A model's box across the ground in the world (min x, min z, max x, max z), as drawn with this transform.</summary>
    static Vector4 GroundBox(BoundingBox box, Matrix4x4 transform)
    {
        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
        for (int c = 0; c < 4; c++)
        {
            // (raylib's matrices are column-vector order in memory: Transform takes the transpose)
            Vector3 p = Vector3.Transform(new Vector3((c & 1) == 0 ? box.Min.X : box.Max.X, box.Min.Y, (c & 2) == 0 ? box.Min.Z : box.Max.Z),
                                          Matrix4x4.Transpose(transform));
            x0 = MathF.Min(x0, p.X); z0 = MathF.Min(z0, p.Z); x1 = MathF.Max(x1, p.X); z1 = MathF.Max(z1, p.Z);
        }
        return new Vector4(x0, z0, x1, z1);
    }
}

/// <summary>
/// The shader every Blender model is drawn with: smooth sunlight and shade from the model's own
/// normals, leaves lit from either side, and the same distance fog as the rest of the level.
/// One shared shader for the whole run; each level sets its lighting with Configure.
/// </summary>
public static class ModelShading
{
    // Properties, not consts: hot reload can't patch a changed const in (it restarts the game), but it can a property.
    static string VertexShader => @"#version 330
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
    internal static string FragmentShader => @"#version 330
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
uniform float hairSoft;   // a person's hair parts' second pass: only their faint pixels, blended (FullBody.DrawParts)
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
uniform float wear;       // 0-1: age on plain painted surfaces (mottling, streaks, dust, a fine grain); 0 = off
uniform float bump;       // how deep the materials' normal maps read (0 = off: background runs, unless PostInTests)
uniform float modelBump;  // the same for a model's own normal map (scans, furniture), times bump being on
uniform sampler2D bumpAtlas;   // Bumps.cs: brick, plaster, concrete / wood, tile, fabric / metal, asphalt, carpet
uniform float detailOn;   // how much the materials' photo-scan colour detail shows (0 = off: background runs, unless PostInTests)
uniform sampler2D detailAtlas; // Bumps.cs: the same nine materials' detail maps (grey 128 = no change)
uniform sampler2D normalTex;   // this part's own normal map, when normalOn
uniform float normalOn;
uniform float leafLight;  // tree leaves: sky and sun light scattered through the crown (0 = off)
uniform float person;     // characters, per part (FullBody): 1 skin, 2 cloth, 3 leather, 4 hair; 0 = not a person
uniform float windowRooms; // fake rooms behind the windows of buildings you can't enter (the city kit's id 10 card): 0 off
uniform float glints;      // sun glinting off broken glass in the street: 0 off
uniform float puddles;     // a few wet patches on the asphalt, darker and mirroring the sky: 0 off
uniform float personLook; // how much the character shading shows: soft skin, cloth weave and sheen, backlit rim (0 = off)
uniform vec4 eyeLid;      // person 5, an eye: its bind-pose bottom and top height (in fragTexCoord.y), how shut (0-1), on
uniform vec3 lidSkin;     // the lid's colour: the face's skin
uniform float ground;     // 1 the level's terrain, 2 a street (ModelLibrary: by name); 0 anything else
uniform vec4 groundBox;   // a street's world bounds across the ground: min x, min z, max x, max z
uniform float groundLook; // sand by slope and wind ripples, sand blown onto the street, grime at walls' feet (0 = off)
uniform float footY;      // world height of the foot of the model being drawn
uniform float floorGrime; // a poor block's floors indoors: cheap cracked tile, stained concrete, worn lino, sand (0 = off)
uniform float reflectOn;  // glass, polished tile and metal mirror last frame's picture (0 = off)
uniform sampler2D keptFrame;   // last frame's world: linear colour, distance along its view in alpha
uniform vec3 keptPos, keptRight, keptUp, keptFwd;
uniform vec2 keptTan;     // tan(half fov) * aspect, tan(half fov)
" + Surfaces.Glsl + LightEngine.Glsl + @"
// Meters one picture of each material covers (index = material id, 0 unused): bumpScale, detailScale (Bumps.Scale, DetailScale).
" + Bumps.Glsl + @"

// gx, gy: the uv's screen gradients, worked out before any branch (so a skipped axis costs no texture read).
vec3 atlasNormal(int id, vec2 uv, vec2 gx, vec2 gy, float k)
{
    vec2 cell = vec2(float((id - 1) % 3), float((id - 1) / 3));
    const float inset = 0.006;
    vec2 a = (cell + inset + fract(uv) * (1.0 - 2.0 * inset)) / 3.0;
    vec2 g = vec2((1.0 - 2.0 * inset) / 3.0);
    vec3 t = textureGrad(bumpAtlas, a, gx * g, gy * g).rgb * 2.0 - 1.0;   // (the gradients of the unwrapped uv: no seam at the wrap)
    t.y = -t.y;           // the picture's top row is v = 0 here
    t.xy *= k;
    return t;
}

// The city kit's materials (no UVs): the material's normal map projected along each axis, whiteout blend (as applySurface).
// Only the axes that matter are read (most kit faces are square to one), and it fades out by 40 m, where mips flatten it anyway.
void applyBump(int id, vec3 p, inout vec3 n)
{
    float k = bump * (1.0 - smoothstep(25.0, 40.0, distance(p, cameraPos)));
    vec3 q = p / bumpScale[id];
    vec3 qx = dFdx(q), qy = dFdy(q);
    if (k <= 0.0) return;
    vec3 w = pow(abs(n), vec3(4.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    vec3 sgn = vec3(n.x < 0.0 ? -1.0 : 1.0, n.y < 0.0 ? -1.0 : 1.0, n.z < 0.0 ? -1.0 : 1.0);
    vec3 sum = vec3(0.0);
    if (w.x > 0.02) { vec3 t = atlasNormal(id, vec2(q.z * sgn.x, q.y), vec2(qx.z * sgn.x, qx.y), vec2(qy.z * sgn.x, qy.y), k); t.x *= sgn.x;
                      t = vec3(t.xy + n.zy, abs(t.z) * n.x); sum += t.zyx * w.x; }
    if (w.y > 0.02) { vec3 t = atlasNormal(id, vec2(q.x * sgn.y, q.z), vec2(qx.x * sgn.y, qx.z), vec2(qy.x * sgn.y, qy.z), k); t.x *= sgn.y;
                      t = vec3(t.xy + n.xz, abs(t.z) * n.y); sum += t.xzy * w.y; }
    if (w.z > 0.02) { vec3 t = atlasNormal(id, vec2(-q.x * sgn.z, q.y), vec2(-qx.x * sgn.z, qx.y), vec2(-qy.x * sgn.z, qy.y), k); t.x *= -sgn.z;
                      t = vec3(t.xy + n.xy, abs(t.z) * n.z); sum += t * w.z; }
    n = normalize(sum + n * 1e-4);
}

// The material's photo-scan colour detail at uv (in pictures), from its cell of the detail atlas (as atlasNormal).
vec3 atlasDetail(int id, vec2 uv, vec2 gx, vec2 gy)
{
    vec2 cell = vec2(float((id - 1) % 3), float((id - 1) / 3));
    const float inset = 0.004;
    vec2 a = (cell + inset + fract(uv) * (1.0 - 2.0 * inset)) / 3.0;
    vec2 g = vec2((1.0 - 2.0 * inset) / 3.0);
    return textureGrad(detailAtlas, a, gx * g, gy * g).rgb;
}

// Plaster and asphalt cover whole walls and streets, where one picture every few metres shows as a repeat: in big soft
// patches the same map is swapped in turned and at another size. (Asphalt's colour has no cracks, so its bump's still
// line up; brick, concrete, wood, tread plate and carpet keep their detail exactly on their bump.)
vec3 detailAt(int id, vec2 uv, vec2 gx, vec2 gy)
{
    vec3 c = atlasDetail(id, uv, gx, gy);
    if (id == 2 || id == 8)
    {
        float m = smoothstep(0.38, 0.62, vnoise(uv * 0.41 + 17.3));
        if (m > 0.0)
        {
            mat2 r = mat2(0.8, 0.6, -0.6, 0.8) * 1.37;
            c = mix(c, atlasDetail(id, r * uv + vec2(0.31, 0.57), r * gx, r * gy), m);
        }
    }
    return c;
}

// The city kit's materials' colour detail: real scans (brick and its joints, plaster, wood grain...) projected along each
// axis like applyBump (the same uv, so where the detail is the bump's own scan they line up), multiplied into the colour
// as detail * 2 (128 = no change). It fades out between 35 and 70 m, where it would only shimmer.
void applyDetail(int id, vec3 p, vec3 n, inout vec3 col)
{
    float k = detailOn * (1.0 - smoothstep(35.0, 70.0, distance(p, cameraPos)));
    vec3 q = p / detailScale[id];
    vec3 qx = dFdx(q), qy = dFdy(q);
    if (k <= 0.0) return;
    vec3 w = pow(abs(n), vec3(4.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    vec3 sgn = vec3(n.x < 0.0 ? -1.0 : 1.0, n.y < 0.0 ? -1.0 : 1.0, n.z < 0.0 ? -1.0 : 1.0);
    vec3 d = vec3(0.0);
    float ws = 0.0;
    if (w.x > 0.02) { d += detailAt(id, vec2(q.z * sgn.x, q.y), vec2(qx.z * sgn.x, qx.y), vec2(qy.z * sgn.x, qy.y)) * w.x; ws += w.x; }
    if (w.y > 0.02) { d += detailAt(id, vec2(q.x * sgn.y, q.z), vec2(qx.x * sgn.y, qx.z), vec2(qy.x * sgn.y, qy.z)) * w.y; ws += w.y; }
    if (w.z > 0.02) { d += detailAt(id, vec2(-q.x * sgn.z, q.y), vec2(-qx.x * sgn.z, qx.y), vec2(-qy.x * sgn.z, qy.y)) * w.z; ws += w.z; }
    col *= mix(vec3(1.0), d / max(ws, 1e-5) * 2.0, k);
}

// A model's own normal map, in a tangent frame worked out from the screen derivatives (no tangents needed in the file).
void applyModelNormal(vec3 p, vec2 uv, inout vec3 n)
{
    vec3 dp1 = dFdx(p), dp2 = dFdy(p);
    vec2 duv1 = dFdx(uv), duv2 = dFdy(uv);
    vec3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
    vec3 T = dp2perp * duv1.x + dp1perp * duv2.x;
    vec3 B = dp2perp * duv1.y + dp1perp * duv2.y;
    float m = max(dot(T, T), dot(B, B));
    if (m < 1e-12) return;
    float inv = inversesqrt(m);
    vec3 t = texture(normalTex, uv).rgb * 2.0 - 1.0;
    t.y = -t.y;           // OpenGL-style maps, uv's v running down the picture
    t.xy *= modelBump;
    n = normalize(mat3(T * inv, B * inv, n) * t);
}
// Cloth on people: the fabric weave from the bump atlas, in the uv FullBody lays over the body at load (one picture
// every 45 cm), in a tangent frame from the screen derivatives. Gone by 12 m, where it would only shimmer.
void applyCloth(vec3 p, vec2 uv, inout vec3 n)
{
    vec2 q = uv / 0.45;
    vec3 dp1 = dFdx(p), dp2 = dFdy(p);
    vec2 duv1 = dFdx(q), duv2 = dFdy(q);
    float k = 1.1 * personLook * (1.0 - smoothstep(6.0, 12.0, distance(p, cameraPos)));
    if (k <= 0.0) return;
    vec3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
    vec3 T = dp2perp * duv1.x + dp1perp * duv2.x;
    vec3 B = dp2perp * duv1.y + dp1perp * duv2.y;
    float m = max(dot(T, T), dot(B, B));
    if (m < 1e-12) return;
    float inv = inversesqrt(m);
    vec3 t;
    if (person > 2.1)
    {
        // Denim: a 3/1 twill, fine ribs running up to the left (one every 2 mm), each yarn a little uneven.
        float r = (q.x + q.y) * 0.45 / 0.002;
        float w = fwidth(r);
        float fade = 1.0 - smoothstep(0.35, 0.7, w);   // gone where the ribs get finer than a pixel
        float rib = cos(r * 6.2831853) + 0.35 * (vnoise(q * 160.0) - 0.5);
        t = normalize(vec3(vec2(0.7071, 0.7071) * rib * 0.35 * k * fade, 1.0));
    }
    else t = atlasNormal(6, q, duv1, duv2, k);
    n = normalize(mat3(T * inv, B * inv, n) * t);
}
// The desert's colour, in the shader's (display) space: what blows onto the street. shortcut: one sand for every
// level; take it from the level's look when a second desert-ish place needs another.
const vec3 sandColor = vec3(0.78, 0.64, 0.46);

// The ground: the terrain packs darker where it's steep, varies in big soft patches, and its flats carry wind ripples;
// a street gets sand blown in from its edges and lying in drifts; walls are grimy for their first metre.
void applyGround(int matId, vec3 p, inout vec3 n, inout vec3 col)
{
    float k = groundLook;
    float near = 1.0 - smoothstep(8.0, 22.0, distance(p, cameraPos));
    if (ground > 0.5 && ground < 1.5)
    {
        float steep = 1.0 - smoothstep(0.62, 0.95, n.y);
        col *= mix(vec3(1.0), vec3(0.8, 0.72, 0.64), steep * k);
        float m = vnoise(p.xz * 0.035) * 0.6 + vnoise(p.xz * 0.16 + 3.7) * 0.4;
        col *= 1.0 + (m - 0.5) * 0.2 * k;
        float level = smoothstep(0.85, 0.97, n.y) * near * k;
        if (level > 0.0)
        {
            // Ripples across the wind (from the west), wandering a little, finer and fainter where it's patchy.
            vec2 w = vec2(0.94, 0.34);
            float warp = vnoise(p.xz * 0.45) * 3.0;
            float ph = dot(p.xz, w) * 9.0 + warp;
            vec2 g = w * 9.0 * cos(ph);
            level *= smoothstep(0.35, 0.65, vnoise(p.xz * 0.09 + 5.3));   // in patches, not combed over everything
            n = normalize(n - vec3(g.x, 0.0, g.y) * 0.007 * level);
        }
    }
    else if (ground > 1.5 && n.y > 0.7 && (matId == 8 || matId == 3 || matId == 5))
    {
        float d = min(min(p.x - groundBox.x, groundBox.z - p.x), min(p.z - groundBox.y, groundBox.w - p.z));
        float edge = 1.0 - smoothstep(0.0, 4.5, d + (vnoise(p.xz * 0.55) - 0.5) * 3.5);
        float drift = smoothstep(0.66, 0.88, vnoise(p.xz * 0.11) * 0.65 + vnoise(p.xz * 0.6 + 9.1) * 0.35) * 0.55;
        float cover = clamp(max(edge, drift) * (0.75 + 0.25 * vnoise(p.xz * 3.0)), 0.0, 1.0) * k;
        col = mix(col, sandColor, max(cover * 0.9, 0.05 * k));   // (a little dust over all of it)
    }
    if (matId >= 1 && matId <= 3 && abs(n.y) < 0.35)
    {
        // Walls: splashed and dirtied up from the ground, a ragged top edge, darker toward the foot.
        float h = p.y - footY;
        float along = dot(p.xz, vec2(-n.z, n.x)) / max(length(n.xz), 0.05);
        float top = 0.9 + vnoise(vec2(along * 1.3, 0.0)) * 0.8;
        float g = (1.0 - smoothstep(0.0, top, h)) * (h > -0.05 ? 1.0 : 0.0) * k;
        col *= mix(vec3(1.0), vec3(0.46, 0.41, 0.36), g * (0.7 + 0.25 * vnoise(vec2(along * 4.0, h * 6.0))));
    }
}

float cellHash(vec2 c) { return fract(sin(dot(c, vec2(127.1, 311.7))) * 43758.5453); }

// A poor block's floors indoors (matthew: 'Why are the floors marble if this is a desert apartment in the slums'):
// cheap 30 cm ceramic (tile) with dirty grout, odd tiles off-shade, cracked or chipped; bare concrete (patched, oil and
// water stains, hairline cracks); worn lino (a greenish kit colour) scuffed through and peeling back to the slab. Over all
// of them stains and tracked-in sand. Up faces of buildings only, never the street (applyGround has that).
void applyFloor(int matId, vec3 p, inout vec3 col)
{
    float k = floorGrime;
    vec2 q = p.xz;
    float stain = vnoise(q * 0.6 + 1.7) * 0.6 + vnoise(q * 2.1 + 4.2) * 0.4;
    float aa = max(fwidth(q.x), fwidth(q.y));
    if (matId == 5)
    {
        vec2 cell = floor(q / 0.3), f = fract(q / 0.3);
        float h = cellHash(cell), h2 = cellHash(cell + 17.3);
        col *= 1.0 + (h - 0.5) * 0.16 * k;                                                  // no two tiles quite the same
        if (h2 > 0.93) col *= mix(1.0, 0.8, k);                                             // a replacement that never matched
        float d = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y)) * 0.3;                      // metres to the tile's edge
        float grout = 1.0 - smoothstep(0.002, 0.002 + aa * 1.5, d);
        col = mix(col, col * 0.9 * mix(vec3(1.0), vec3(0.62, 0.56, 0.48), k), max(1.0 - smoothstep(0.0, 0.03, d), 0.0) * 0.35 * k);   // grime by the joints
        col = mix(col, vec3(0.4, 0.36, 0.31), grout * 0.85 * k);                                    // the grout, black with dirt
        if (h > 0.86)
        {
            // a crack across the tile, wandering a little
            float a = h2 * 6.283;
            float dist = abs(dot(f - 0.5, vec2(-sin(a), cos(a))) * 0.3 + (vnoise(q * 40.0) - 0.5) * 0.012);
            col *= 1.0 - (1.0 - smoothstep(0.0006, 0.0006 + aa, dist)) * 0.35 * k;
        }
        if (h < 0.05) { float corner = length(f - step(0.5, f)); col = mix(col, vec3(0.42, 0.39, 0.34), (1.0 - smoothstep(0.18, 0.2, corner)) * k); }   // a chipped corner, the bed showing
    }
    else if (matId == 3)
    {
        col *= 1.0 + (vnoise(q * 0.35) - 0.5) * 0.3 * k;                                     // patched, poured on different days
        col = mix(col, col * vec3(0.62, 0.58, 0.55), smoothstep(0.66, 0.9, vnoise(q * 0.9 + 11.0)) * 0.28 * k);   // oil, water
    }
    else if (matId == 2 && col.g > col.r + 0.01)
    {
        vec2 c = floor(q / 0.3);                                                           // the lino's faded print: a two-tone check
        col *= mix(vec3(1.0), vec3(0.9, 1.0, 0.86), k) * (1.0 + (mod(c.x + c.y, 2.0) - 0.5) * 0.2 * k);
        float worn = smoothstep(0.55, 0.75, vnoise(q * 1.1 + 3.0) * 0.7 + vnoise(q * 6.0) * 0.3);
        col = mix(col, col * vec3(0.78, 0.74, 0.66), worn * k);                              // walked through to the backing
        float peel = vnoise(q * 2.2 + 21.0) * 0.8 + vnoise(q * 9.0) * 0.2;
        float edge = smoothstep(0.7, 0.705 + aa, peel);
        col = mix(col, vec3(0.2, 0.18, 0.15), (smoothstep(0.67, 0.7, peel) - edge) * 0.8 * k);   // the curled edge's shadow
        col = mix(col, vec3(0.5, 0.47, 0.42) * (0.85 + 0.3 * vnoise(q * 5.0)), edge * k);    // torn up: the slab under it
    }
    else return;
    col *= mix(vec3(1.0), vec3(0.72, 0.64, 0.55), smoothstep(0.62, 0.8, stain) * 0.55 * k); // old stains
    col = mix(col, sandColor * 0.82, (0.05 + 0.2 * smoothstep(0.45, 0.85, vnoise(q * 0.25 + 9.0))) * k);   // sand tracked in, everywhere
}

// Screen-space reflection from last frame's picture: march the reflected ray, project each step into that picture, and
// stop where it passes just behind what was there. w: how much to trust the hit (0 = nothing found, or near an edge).
vec3 reflection(vec3 p, vec3 n, out float w)
{
    w = 0.0;
    vec3 r = reflect(normalize(p - cameraPos), n);
    float t = 0.12 * (1.0 + 0.5 * fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))));
    for (int i = 0; i < 26; i++)
    {
        vec3 d = p + r * t - keptPos;
        float z = dot(d, keptFwd);
        if (z < 0.05) break;
        vec2 uv = vec2(dot(d, keptRight) / (z * keptTan.x), dot(d, keptUp) / (z * keptTan.y)) * 0.5 + 0.5;
        if (uv.x < 0.0 || uv.y < 0.0 || uv.x > 1.0 || uv.y > 1.0) break;
        vec4 s = textureLod(keptFrame, uv, 0.0);
        float behind = z - s.a;
        if (behind > 0.0 && behind < 0.2 + t * 0.12)
        {
            // Halve back to the crossing (4 steps): the reflection lands where the surface is, not a step past it.
            float lo = t / 1.2, hi = t;
            for (int j = 0; j < 4; j++)
            {
                float mid = 0.5 * (lo + hi);
                vec3 dm = p + r * mid - keptPos;
                float zm = dot(dm, keptFwd);
                vec2 um = vec2(dot(dm, keptRight) / (zm * keptTan.x), dot(dm, keptUp) / (zm * keptTan.y)) * 0.5 + 0.5;
                if (zm - textureLod(keptFrame, um, 0.0).a > 0.0) { hi = mid; uv = um; } else lo = mid;
            }
            s = textureLod(keptFrame, uv, 0.0);
            vec2 e = smoothstep(vec2(0.0), vec2(0.1), uv) * smoothstep(vec2(0.0), vec2(0.1), 1.0 - uv);
            w = e.x * e.y * (1.0 - smoothstep(9.0, 16.0, t));
            return s.rgb;
        }
        t *= 1.2;
    }
    return vec3(0.0);
}

// Value noise projected along the normal's main axes (so walls, floors and ceilings all get it, unstretched).
float tri(vec3 p, vec3 w) { return vnoise(p.zy) * w.x + vnoise(p.xz) * w.y + vnoise(p.xy) * w.z; }

// Painted plaster, concrete and wood are never one even colour: big and small mottling, dirt washed down walls in
// long streaks, dust lying on up faces, and a fine grain in the normal for the light to catch (near the camera only).
void applyWear(vec3 p, inout vec3 n, inout vec3 col)
{
    vec3 w = pow(abs(n), vec3(4.0));
    w /= max(w.x + w.y + w.z, 1e-5);
    float m = tri(p * 0.45, w) * 0.5 + tri(p * 1.7 + 3.1, w) * 0.3 + tri(p * 6.0 + 7.7, w) * 0.2;
    float k = 1.0 + (m - 0.5) * 0.24 * wear;
    float vert = 1.0 - smoothstep(0.35, 0.6, abs(n.y));
    float along = dot(p.xz, vec2(-n.z, n.x)) / max(length(n.xz), 0.05);   // across the wall, level
    float streak = vnoise(vec2(along * 2.3, p.y * 0.12)) * vnoise(vec2(along * 0.7 + 5.0, p.y * 0.05));
    k *= 1.0 - vert * smoothstep(0.25, 0.65, streak) * 0.1 * wear;   // (0.18 read as stripes on the flat's walls)
    k *= 1.0 - smoothstep(0.6, 0.9, n.y) * smoothstep(0.5, 0.85, tri(p * 0.3 + 11.0, w)) * 0.12 * wear;
    col *= k;
    float near = 1.0 - smoothstep(12.0, 25.0, length(cameraPos - p));
    if (near <= 0.0) return;
    const float e = 0.02, s = 9.0;
    float h0 = tri(p * s, w);
    vec3 g = vec3(tri((p + vec3(e, 0.0, 0.0)) * s, w), tri((p + vec3(0.0, e, 0.0)) * s, w), tri((p + vec3(0.0, 0.0, e)) * s, w)) - h0;
    g /= e;
    g -= n * dot(g, n);
    n = normalize(n - g * 0.01 * wear * near);
}
// Interior mapping: the window's flat card (the city kit's id 10) is a ray into a box room behind it, worked out per
// pixel: side walls, floor, ceiling and the back wall, each room its own paint, darker away from the window, some with
// a curtain part drawn. Rooms are 3.2 x 3 x 4 m cells on the wall's own axes.
float roomHash(vec2 c) { return fract(sin(dot(c, vec2(12.9898, 78.233))) * 43758.5453); }
vec3 interiorRoom(vec3 p, vec3 n)
{
    vec3 up = vec3(0.0, 1.0, 0.0);
    vec3 t = normalize(cross(up, n));
    vec3 v = normalize(p - cameraPos);
    vec3 d = vec3(dot(v, t), dot(v, up), max(-dot(v, n), 1e-3));
    const vec3 room = vec3(3.2, 3.0, 4.0);
    vec2 q = vec2(dot(p, t), p.y + 0.6);
    vec2 cell = floor(q / room.xy);
    vec2 lp = q - cell * room.xy;
    float tx = (d.x > 0.0 ? room.x - lp.x : -lp.x) / (abs(d.x) > 1e-4 ? d.x : 1e-4);
    float ty = (d.y > 0.0 ? room.y - lp.y : -lp.y) / (abs(d.y) > 1e-4 ? d.y : 1e-4);
    float tz = room.z / d.z;
    float tm = min(min(tx, ty), tz);
    float h = roomHash(cell);
    vec3 wall = mix(vec3(0.64, 0.56, 0.45), vec3(0.52, 0.58, 0.54), step(0.55, h)) * (0.8 + 0.3 * fract(h * 7.0));
    vec3 c = tm == tz ? wall * 0.8 : tm == tx ? wall : d.y > 0.0 ? vec3(0.7, 0.68, 0.62) : vec3(0.4, 0.34, 0.28);
    c *= mix(1.0, 0.4, clamp(d.z * tm / room.z, 0.0, 1.0));   // darker away from the window
    float cur = fract(h * 13.0);
    if (cur > 0.4)
    {
        float x = lp.x / room.x, edge = (cur - 0.4) * 0.9;
        float fold = 0.85 + 0.15 * sin(lp.x * 28.0);
        if (x < edge || x > 1.0 - edge * 0.6) c = mix(vec3(0.58, 0.44, 0.32), vec3(0.42, 0.47, 0.52), step(0.75, cur)) * fold;
    }
    return c;
}
// A wet patch on the asphalt (0-1): rare, soft-edged.
float puddleAt(vec3 p) { return smoothstep(0.74, 0.8, vnoise(p.xz * 0.3) * 0.7 + vnoise(p.xz * 1.4 + 9.1) * 0.3); }

void main()
{
    // Blender exports vertex colors in linear space; bring them back to display colors.
    vec3 vcol = pow(max(fragColor.rgb, vec3(0.0)), vec3(1.0 / 2.2));
    // The city kit writes each face's material into its vertex alpha, 255 - id (Bumps.cs): read it, then it's opaque.
    int matId = 0;
    if (fragColor.a > 0.958 && fragColor.a < 0.998) matId = clamp(int(round((1.0 - fragColor.a) * 255.0)), 1, 10);
    vec4 base = texture(texture0, fragTexCoord) * colDiffuse * vec4(vcol, matId > 0 ? 1.0 : fragColor.a);
    float cut = 0.45;
    if (person > 3.5 && person < 4.5)
    {   // hair, brows, lashes: cut out at half, then (hairSoft) their fainter pixels blended over it (FullBody.DrawParts; a 4x4 dither showed as stipple)
        cut = hairSoft > 0.5 ? 0.06 : 0.5;
        if (hairSoft > 0.5 && base.a >= 0.5) discard;
    }
    if (base.a < (glassPass > 0.5 ? 0.01 : cut)) discard;   // foliage cards: only the leaves, not the card around them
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
    if (detailOn > 0.0 && surface == 0 && leaf < 1.5 && matId > 0 && matId < 10 && glassPass < 0.5) applyDetail(matId, fragPos, n, base.rgb);
    if (bump > 0.0 && surface == 0 && leaf < 1.5 && matId < 10)
    {
        if (matId > 0) applyBump(matId, fragPos, n);
        else if (normalOn > 0.5) applyModelNormal(fragPos, fragTexCoord, n);
    }
    if (personLook > 0.0 && person > 1.5 && person < 2.5) applyCloth(fragPos, fragTexCoord, n);
    float pk = person;   // the part as lit: an eye under its lid is skin
    if (person > 4.5 && eyeLid.w > 0.0)
    {
        // The lid comes down from the eye's top edge: skin, a little darker toward its edge, with a dark lash line on
        // the edge. Shut, it stops short of the bottom, leaving a thin curve of the eye: a closed eye's lashes.
        float y = (fragTexCoord.y - eyeLid.x) / max(eyeLid.y - eyeLid.x, 0.001);   // 0 the eye's bottom, 1 its top
        float edge = 1.0 - eyeLid.z * 0.8;
        float aa = fwidth(y) + 0.02;
        float over = smoothstep(edge - aa, edge + aa, y);
        vec3 lidc = lidSkin * mix(0.6, 0.8, clamp((y - edge) * 4.0, 0.0, 1.0));   // the crease's shade toward the lashes
        base.rgb = mix(base.rgb, lidc, over);
        base.rgb *= 1.0 - 0.75 * (1.0 - smoothstep(0.0, 0.07 + aa, abs(y - edge - 0.02))) * step(0.03, eyeLid.z);   // lashes
        pk = over > 0.5 ? 1.0 : 5.0;
    }
    if (matId == 10 && windowRooms <= 0.0) matId = 0;   // (a plain dark card: nothing below treats it)
    if (groundLook > 0.0 && (ground > 0.5 || (matId > 0 && matId < 10)) && leaf == 0.0 && glassPass < 0.5) applyGround(matId, fragPos, n, base.rgb);
    if (floorGrime > 0.0 && ground < 0.5 && matId > 0 && n.y > 0.7 && leaf == 0.0 && glassPass < 0.5) applyFloor(matId, fragPos, base.rgb);
    float pud = puddles > 0.0 && matId == 8 && n.y > 0.9 ? puddleAt(fragPos) * puddles : 0.0;
    base.rgb *= 1.0 - 0.45 * pud;   // wet asphalt goes darker
    if (wear > 0.0 && surface == 0 && leaf == 0.0 && rim <= 0.0 && glassPass < 0.5 && matId < 10) applyWear(fragPos, n, base.rgb);   // (not people, plants, glass)
    if (lit == 0) { finalColor = base; return; }

    // Sun (with shadows), sky and ground bounce, placed lights, highlights: see LightEngine.
    // Leaves let light through from behind and are a little glossy.
    float gloss = leaf > 1.5 ? 0.15 : leaf > 0.5 ? 0.4 : surface == 3 ? 0.35 : surface == 2 ? 0.25 : 0.1;
    if (personLook > 0.0 && pk > 0.5) gloss = pk < 1.5 ? 0.22 : pk < 2.5 ? 0.03 : pk < 3.5 ? 0.32 : pk < 4.5 ? 0.03 : 0.6;   // skin, cloth, leather, hair (0.28 mirrored the sky: dark hair read grey-violet; 0.12 still lit cards seen edge-on as a pale line and a blue edge), wet eye
    vec3 col = lightUp(base.rgb, fragPos, n, min(leaf, 1.0) * 0.45, gloss) * fragShade;
    if (matId == 10) col = mix(col, interiorRoom(fragPos, normalize(fragNormal)) * (ambientColor * 1.0 + sunColor * 0.18), windowRooms);
    if (pud > 0.0)   // the wet patch mirrors the sky (the haze colour toward the horizon, bluer overhead), more at a grazing look
    {
        vec3 V = normalize(cameraPos - fragPos);
        float fres = 0.15 + 0.85 * pow(1.0 - max(V.y, 0.0), 5.0);
        col = mix(col, mix(fogColor, ambientColor * 1.6, 0.35) * 1.05, pud * fres * 0.85);
    }
    if (glints > 0.0 && n.y > 0.7 && (ground > 0.5 || matId == 8 || matId == 3) && distance(fragPos, cameraPos) < 16.0)
    {
        // Broken glass in the street: a rare shard in a 1.5 cm grid, tilted its own way, flashing when it mirrors the sun.
        vec2 g = floor(fragPos.xz * 66.0);
        float hs = roomHash(g);
        if (hs > 0.996)
        {
            vec3 sn = normalize(vec3(roomHash(g + 3.1) - 0.5, 1.6, roomHash(g + 7.7) - 0.5));
            vec3 L = normalize(sunDir), V = normalize(cameraPos - fragPos);
            float s = pow(max(dot(reflect(-L, sn), V), 0.0), 60.0) * sunShadow(fragPos, n, max(dot(n, L), 0.05));
            col += sunColor * s * 6.0 * glints * (1.0 - smoothstep(9.0, 16.0, distance(fragPos, cameraPos)));
        }
    }
    if (personLook > 0.0 && pk > 0.5)
    {
        vec3 L = normalize(sunDir), V = normalize(cameraPos - fragPos);
        float ndl = dot(n, L);
        if (pk < 1.5)
        {
            // Skin: light soaks in and comes back out redder just past where the sun stops reaching (wrapped diffuse,
            // the cheap subsurface look), so a face turns from the light softly instead of a hard grey line.
            float wrapd = max((ndl + 0.5) / 1.5, 0.0) - max(ndl, 0.0);
            col += base.rgb * sunColor * wrapd * sunShadow(fragPos, n, max(ndl, 0.05)) * vec3(0.85, 0.32, 0.2) * 0.6 * personLook;
            col += base.rgb * ambientColor * vec3(0.1, 0.04, 0.02) * personLook;   // warmth kept in the shade
        }
        else if (pk < 2.5)
        {
            // Cloth: fibres catch the light at grazing angles, a soft sheen toward the silhouette.
            float sheen = pow(1.0 - max(dot(n, V), 0.0), 3.0);
            col += (ambientColor * 0.4 + sunColor * 0.25 * max(ndl, 0.0)) * sheen * 0.3 * personLook;
        }
        else if (pk > 4.5)
        {
            // An eye (not under its lid): deep in its socket the sun and the AO leave the whites greyer than the cheek,
            // which reads dead; sky light reaches it from the front. And the wet cornea mirrors the bright sky above
            // the viewer: a small catchlight, the thing that makes an eye look alive.
            col += base.rgb * dot(ambientColor, vec3(0.3333)) * 0.25 * personLook;   // (grey sky light: the blue of the sky made them stare)
            float white = smoothstep(0.30, 0.55, dot(base.rgb, vec3(0.3333)));   // the sclera, not the iris
            col = mix(col, vec3(dot(col, vec3(0.3333))) * vec3(1.12, 0.98, 0.80) * 0.95, white);   // (the socket's AO and the grade after left plain whites darker than the cheek and lavender: lifted and pre-warmed)
            col = mix(col, base.rgb * 0.8, 0.5 * (1.0 - white) * personLook);   // (the iris lit from the front, as the sky does: greyed and in the socket's shade it was a flat black disc)
            vec3 R = reflect(-V, n);
            float spec = pow(max(dot(R, normalize(V + vec3(0.06, 0.22, 0.0))), 0.0), 32.0);   // (90 gave a pinpoint: read glassy; a little above the iris's middle, not under the lid)
            col += vec3(1.0, 0.97, 0.92) * spec * 1.1 * personLook;   // (white: the sky's blue here read as a cold glint)
        }
    }
    if (leafLight > 0.0 && leaf > 0.5 && leaf < 1.5)
    {
        // A crown isn't solid: sky light comes in from all round and the sun shines through thin leaves, so even its
        // shaded side stays green instead of going near-black (canopy scattering, cheaply).
        float through = pow(max(dot(normalize(fragPos - cameraPos), normalize(sunDir)), 0.0), 4.0);
        col += base.rgb * (ambientColor * 0.4 + sunColor * (0.05 + 0.45 * through)) * leafLight * fragShade;   // (0.55 sky, 0.12 sun read lime)
    }
    if (rim > 0.0 && pk < 3.5)   // (not on an eye: the sky-coloured rim turned its whites lavender; not on hair: a card seen edge-on lit as a white line)
    {
        vec3 V = normalize(cameraPos - fragPos);
        float edge = pow(1.0 - max(dot(n, V), 0.0), personLook > 0.0 ? 4.0 : 6.0);
        // With the character look: strongest with the sun behind him (a backlit outline), on the side the sun is on.
        float back = 1.0;
        if (personLook > 0.0)
            back = mix(1.0, (0.45 + 1.6 * pow(max(dot(-V, normalize(sunDir)), 0.0), 2.0)) * clamp(dot(n, normalize(sunDir)) + 0.6, 0.25, 1.0), personLook);
        col += (sunColor * 0.5 + ambientColor * 0.5) * edge * rim * back * (0.6 + 0.4 * base.rgb);
    }

    if (reflectOn > 0.0 && leaf == 0.0 && person < 0.5 && rim <= 0.0)
    {
        // How much mirror: glass most, then a dull sheen on bare metal and the cheap floor tile. (Tile at 0.42 and wood
        // floors at 0.12 read as polished marble in a slum block; metal at 0.3 made the fridge and lift doors chrome.)
        float shine = pud > 0.0 ? 0.6 * pud : glassPass > 0.5 ? 0.75 : matId == 5 && n.y > 0.6 ? 0.06 - 0.04 * floorGrime : matId == 7 ? 0.12 : 0.0;
        if (shine > 0.0)
        {
            float w;
            vec3 seen = reflection(fragPos, normalize(mix(normalize(fragNormal) * (gl_FrontFacing ? 1.0 : -1.0), n, 0.35)), w);   // (the bumps only ripple it)
            float fres = 0.3 + 0.7 * pow(1.0 - max(dot(n, normalize(cameraPos - fragPos)), 0.0), 4.0);
            float k = shine * fres * w * reflectOn;
            col = mix(col, seen, k);
            if (glassPass > 0.5) base.a = mix(base.a, 1.0, k);   // a reflection on glass hides what's behind it
        }
    }
    float fog = clamp((length(cameraPos - fragPos) - fogStart) / max(fogEnd - fogStart, 0.001), 0.0, 1.0);
    // (A person's alpha: 1, but in the hair parts' soft pass theirs: blended over what's drawn, FullBody.DrawParts.)
    finalColor = vec4(applyMist(mix(col, fogColor, fog), fragPos, cameraPos), person > 3.5 && person < 4.5 && hairSoft > 0.5 ? base.a : person > 0.5 ? 1.0 : base.a);
}
";

    static Shader? shader;
    static SurfaceUniforms? surfaces;

    public static Shader Shader => shader ??= Load();

    static Shader Load()
    {
        Shader s = ShaderCheck.Load("ModelShading", VertexShader, FragmentShader);
        LightEngine.Register(s);
        return s;
    }

    // Every loaded model's materials (they keep a copy of the shader, so a rebuilt one has to be handed to them).
    static readonly List<(nint Materials, int Count)> users = new();

    /// <summary>Our shader on every material of a loaded model.</summary>
    internal static unsafe void Use(Model model)
    {
        for (int i = 0; i < model.MaterialCount; i++) model.Materials[i].Shader = Shader;
        users.Add(((nint)model.Materials, model.MaterialCount));
    }

    /// <summary>Before a model is unloaded.</summary>
    internal static unsafe void Release(Model model) => users.RemoveAll(u => u.Materials == (nint)model.Materials);

    /// <summary>The live window, after a code update: build the shader again from its (maybe edited) GLSL, and move
    /// every loaded model onto it.</summary>
    internal static unsafe void Reload()
    {
        if (shader is not Shader old) return;
        LightEngine.Unregister(old);
        UnloadShader(old);
        shader = null;
        surfaces = null;
        swayLoc = bodyFadeLoc = glassLoc = rimLoc = personLoc = groundLoc = normalOnLoc = -2;
        sentGround = -1f; sentFoot = float.NaN;
        boundNormal = 0;
        sentSway = sentFlutter = sentLeaf = -1f;
        sentSwayBase = float.NaN;
        foreach (var (materials, count) in users)
            for (int i = 0; i < count; i++) ((Material*)materials)[i].Shader = Shader;
        if (configured is (var data, var fog)) Configure(data, fog);   // the new program starts with every uniform at 0
    }

    static (LightingData? Data, Color Fog)? configured;

    /// <summary>What the next model part is made of. Models draw one at a time, so no flush is needed.</summary>
    public static void SetSurface(Surface s) => (surfaces ??= new SurfaceUniforms(Shader)).Set(s);

    /// <summary>Set the lighting for the current level (null = plain, unlit colors). Foliage shares it.</summary>
    public static void Configure(LightingData? data, Color fogColor)
    {
        configured = (data, fogColor);
        ApplyLighting(Shader, data, fogColor);
        ApplyLighting(FoliageShading.Shader, data, fogColor);
        ApplyLighting(RubblePool.Shader, data, fogColor);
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
        // Background runs keep the old look unless asked (PostInTests), so baselines don't all move.
        bool looks = GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests);
        float leafLight = looks && DevTools.LeafLight ? GameSettings.LeafLight : 0f;
        foreach (Shader s in new[] { Shader, FoliageShading.Shader, RubblePool.Shader })
        {
            SetShaderValue(s, GetShaderLocation(s, "cameraPos"), position, ShaderUniformDataType.Vec3);
            SetShaderValue(s, GetShaderLocation(s, "worldTime"), t, ShaderUniformDataType.Float);
            SetShaderValue(s, GetShaderLocation(s, "leafLight"), leafLight, ShaderUniformDataType.Float);
        }
        float wear = looks ? GameSettings.SurfaceWear : 0f;
        float bump = looks ? GameSettings.BumpStrength : 0f;
        float detail = looks && DevTools.Detail ? Math.Clamp(GameSettings.DetailStrength, 0f, 2f) : 0f;
        float personLook = looks && DevTools.People ? Math.Clamp(GameSettings.PersonLook, 0f, 1f) : 0f;
        SetShaderValue(Shader, GetShaderLocation(Shader, "personLook"), personLook, ShaderUniformDataType.Float);
        float groundLook = looks && DevTools.Ground ? Math.Clamp(GameSettings.GroundLook, 0f, 1f) : 0f;
        SetShaderValue(Shader, GetShaderLocation(Shader, "groundLook"), groundLook, ShaderUniformDataType.Float);
        float floorGrime = looks && DevTools.FloorGrime ? Math.Clamp(GameSettings.FloorGrime, 0f, 1f) : 0f;
        SetShaderValue(Shader, GetShaderLocation(Shader, "windowRooms"), looks && DevTools.WindowRooms ? Math.Clamp(GameSettings.WindowRooms, 0f, 1f) : 0f, ShaderUniformDataType.Float);
        SetShaderValue(Shader, GetShaderLocation(Shader, "glints"), looks && DevTools.Glints ? Math.Clamp(GameSettings.Glints, 0f, 3f) : 0f, ShaderUniformDataType.Float);
        SetShaderValue(Shader, GetShaderLocation(Shader, "puddles"), looks && DevTools.Puddles ? Math.Clamp(GameSettings.Puddles, 0f, 1f) : 0f, ShaderUniformDataType.Float);
        SetShaderValue(Shader, GetShaderLocation(Shader, "floorGrime"), floorGrime, ShaderUniformDataType.Float);
        foreach (Shader s in new[] { Shader, RubblePool.Shader })   // (the rubble: ModelShading's fragment shader, instanced)
        {
            SetShaderValue(s, GetShaderLocation(s, "wear"), wear, ShaderUniformDataType.Float);
            SetShaderValue(s, GetShaderLocation(s, "bump"), bump, ShaderUniformDataType.Float);
            SetShaderValue(s, GetShaderLocation(s, "modelBump"), GameSettings.ModelBumpStrength, ShaderUniformDataType.Float);
            SetShaderValue(s, GetShaderLocation(s, "bumpAtlas"), Bumps.AtlasUnit, ShaderUniformDataType.Int);
            SetShaderValue(s, GetShaderLocation(s, "normalTex"), Bumps.ModelNormalUnit, ShaderUniformDataType.Int);
            SetShaderValue(s, GetShaderLocation(s, "detailOn"), detail, ShaderUniformDataType.Float);
            SetShaderValue(s, GetShaderLocation(s, "detailAtlas"), Bumps.DetailUnit, ShaderUniformDataType.Int);
        }
        if (bump > 0f || personLook > 0f) Bumps.Bind();   // (the cloth weave reads the same atlas)
        if (detail > 0f) Bumps.BindDetail();
        DetailShown = detail > 0f && Bumps.DetailAtlas.Id != 0 ? detail : 0f;
        // Reflections: march through last frame's picture (PostProcess.Kept), seen from where it was taken.
        float reflect = PostProcess.Kept is { } k ? PostProcess.Reflect : 0f;
        SetShaderValue(Shader, GetShaderLocation(Shader, "reflectOn"), reflect, ShaderUniformDataType.Float);
        if (reflect > 0f)
        {
            var kf = PostProcess.Kept!.Value;
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptFrame"), KeptUnit, ShaderUniformDataType.Int);
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptPos"), kf.Position, ShaderUniformDataType.Vec3);
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptRight"), kf.Right, ShaderUniformDataType.Vec3);
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptUp"), kf.Up, ShaderUniformDataType.Vec3);
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptFwd"), kf.Forward, ShaderUniformDataType.Vec3);
            SetShaderValue(Shader, GetShaderLocation(Shader, "keptTan"), kf.Tan, ShaderUniformDataType.Vec2);
            Rlgl.ActiveTextureSlot(KeptUnit);
            Rlgl.EnableTexture(kf.Texture);
            Rlgl.ActiveTextureSlot(0);
        }
    }

    /// <summary>The scan colour detail's strength as last set for the city kit (0: off; scenarios: game.DetailShown).</summary>
    public static float DetailShown { get; private set; }

    const int KeptUnit = 13;   // last frame's picture, for reflections (12 is the near shadow map)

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
    static int hairSoftLoc = -2;
    /// <summary>A person's hair parts' second pass: only their faint pixels, blended over the first (FullBody.DrawParts).</summary>
    public static void SetHairSoft(bool on)
    {
        if (hairSoftLoc == -2) hairSoftLoc = GetShaderLocation(Shader, "hairSoft");
        SetShaderValue(Shader, hairSoftLoc, on ? 1f : 0f, ShaderUniformDataType.Float);
    }
    public static void SetGlass(bool on)
    {
        if (glassLoc == -2) glassLoc = GetShaderLocation(Shader, "glassPass");
        SetShaderValue(Shader, glassLoc, on ? 1f : 0f, ShaderUniformDataType.Float);
    }

    static int normalOnLoc = -2;
    static uint boundNormal;

    /// <summary>The next model part's own normal map (its texture id; 0 = none): bound to Bumps.ModelNormalUnit.</summary>
    public static void SetNormalMap(uint id)
    {
        if (normalOnLoc == -2) normalOnLoc = GetShaderLocation(Shader, "normalOn");
        if (id == boundNormal) return;
        if (id != 0)
        {
            Rlgl.ActiveTextureSlot(Bumps.ModelNormalUnit);
            Rlgl.EnableTexture(id);
            Rlgl.ActiveTextureSlot(0);
        }
        if ((id != 0) != (boundNormal != 0)) SetShaderValue(Shader, normalOnLoc, id != 0 ? 1f : 0f, ShaderUniformDataType.Float);
        boundNormal = id;
    }

    static int groundLoc = -2, groundBoxLoc, footLoc;
    static float sentGround = -1f, sentFoot = float.NaN;

    /// <summary>The next model is ground (1 terrain, 2 a street lying in `box`: min x, min z, max x, max z) or not (0);
    /// its foot is at `foot` (walls are grimy for their first metre above it).</summary>
    public static void SetGround(float ground, float foot, Vector4 box)
    {
        if (groundLoc == -2)
        {
            groundLoc = GetShaderLocation(Shader, "ground");
            groundBoxLoc = GetShaderLocation(Shader, "groundBox");
            footLoc = GetShaderLocation(Shader, "footY");
        }
        if (ground != sentGround) { sentGround = ground; SetShaderValue(Shader, groundLoc, ground, ShaderUniformDataType.Float); }
        if (foot != sentFoot) { sentFoot = foot; SetShaderValue(Shader, footLoc, foot, ShaderUniformDataType.Float); }
        if (ground > 1.5f) SetShaderValue(Shader, groundBoxLoc, box, ShaderUniformDataType.Vec4);
    }

    static int rimLoc = -2, personLoc = -2, eyeLidLoc = -2, lidSkinLoc = -2;

    /// <summary>Eyelids drawn over the eyes (FullBody: blinks, shut asleep); off keeps the old recolour (FullBody.ShutEyes).</summary>
    public static bool FaceOn => DevTools.Face && GameSettings.FaceLook > 0f && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests);

    /// <summary>The next draw is an eye (person 5): its bind-pose bottom and top height, how shut (0-1), and the lid's skin.
    /// on 0 after, or with the face look off.</summary>
    public static void SetEyeLid(float bottom, float top, float shut, float on, Color skin)
    {
        if (eyeLidLoc == -2) { eyeLidLoc = GetShaderLocation(Shader, "eyeLid"); lidSkinLoc = GetShaderLocation(Shader, "lidSkin"); }
        SetShaderValue(Shader, eyeLidLoc, new Vector4(bottom, top, shut, on), ShaderUniformDataType.Vec4);
        if (on > 0f) SetShaderValue(Shader, lidSkinLoc, new Vector3(skin.R / 255f, skin.G / 255f, skin.B / 255f), ShaderUniformDataType.Vec3);
    }

    /// <summary>What part of a person the next draws are (FullBody, per material): 1 skin, 2 cloth, 3 leather, 4 hair; 0 after.</summary>
    public static void SetPerson(float kind)
    {
        if (personLoc == -2) personLoc = GetShaderLocation(Shader, "person");
        SetShaderValue(Shader, personLoc, kind, ShaderUniformDataType.Float);
    }

    /// <summary>A soft light round the edges of the next draws (characters, so they read against busy scenery); 0 = off.</summary>
    public static void SetRim(float amount)
    {
        if (rimLoc == -2) rimLoc = GetShaderLocation(Shader, "rim");
        SetShaderValue(Shader, rimLoc, amount, ShaderUniformDataType.Float);
    }

    static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);
}
