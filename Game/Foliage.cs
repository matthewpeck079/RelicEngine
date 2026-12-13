using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

// ============================================================================================
// The foliage system: bushes, ferns, broad leaves and grass painted over a level in their
// hundreds, the way open-world games do it.
//
//   FoliageTypes      the table of kinds of foliage (data, not code: add a kind by adding a row)
//   FoliageLayer      the level's foliage: { "foliage": { "bush": [[x, y, z, size, yaw], ...] } }
//   FoliageRenderer   draws it: instanced (one draw per model per frame, however many plants),
//                     in 16 m cells culled against the view, dissolving out with distance;
//                     and moves it: every plant is a damped spring, bent by bodies walking through,
//                     gusts sweeping across, shots and landings, wobbling back upright
//   FoliageShading    the instanced shader (same lighting as every other model)
// The editor paints it with the Foliage tool (EditorScene.Foliage.cs).
// ============================================================================================

/// <summary>
/// A kind of foliage.
/// Models: one is picked per plant (by its position, so it never changes).
/// Size: for SizeIsRadius kinds, how wide the plant is (meters from the middle to the edge); otherwise the model's scale.
/// Spacing: painting keeps plants of this kind at least this far apart (meters, at size 1).
/// CullDistance: past this it's not drawn (it dissolves away over the last FadeFraction of the way).
/// Push: how far the plant bends away from the player walking through it (0 = stiff).
/// </summary>
public sealed record FoliageType(
    string Name, string Title, string Hint, string[] Models, bool SizeIsRadius,
    float MinSize, float MaxSize, float Spacing, float Sway, float CullDistance, float Push, string Swatch);

public static class FoliageTypes
{
    public static readonly FoliageType[] All =
    {
        new("bush", "Bush", "Leafy jungle bushes, waist to chest high", new[] { "bush_a", "bush_b", "bush_c" },
            SizeIsRadius: true, MinSize: 0.9f, MaxSize: 1.6f, Spacing: 1.7f, Sway: 0.04f, CullDistance: 95f, Push: 0.55f, Swatch: "#4C6B2C"),
        new("fern", "Fern", "Ferns on the forest floor", new[] { "plant_fern_real", "plant_fern_real_b" },
            SizeIsRadius: true, MinSize: 0.8f, MaxSize: 1.4f, Spacing: 1.2f, Sway: 0.07f, CullDistance: 70f, Push: 0.7f, Swatch: "#6E8A3A"),
        new("broadleaf", "Broad leaves", "Big glossy tropical leaves (anthurium)", new[] { "plant_anthurium" },
            SizeIsRadius: true, MinSize: 0.8f, MaxSize: 1.5f, Spacing: 1.3f, Sway: 0.06f, CullDistance: 70f, Push: 0.6f, Swatch: "#3E5E2A"),
        new("grass", "Grass", "Clumps of long grass", new[] { "plant_grass" },
            SizeIsRadius: false, MinSize: 0.8f, MaxSize: 1.5f, Spacing: 0.55f, Sway: 0.12f, CullDistance: 55f, Push: 0.8f, Swatch: "#7E9A44"),
    };

    public static FoliageType? Find(string name) => All.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Reading and changing a level's foliage. Each plant is [x, y, z, size, yaw degrees].</summary>
public static class FoliageLayer
{
    public static int Count(LevelData l) => l.Foliage?.Values.Sum(v => v.Count) ?? 0;

    public static int Count(LevelData l, string type) => l.Foliage != null && l.Foliage.TryGetValue(type, out var v) ? v.Count : 0;

    public static void Add(LevelData l, string type, Vector3 at, float size, float yawDegrees)
    {
        l.Foliage ??= new Dictionary<string, List<float[]>>();
        if (!l.Foliage.TryGetValue(type, out var list)) l.Foliage[type] = list = new List<float[]>();
        list.Add(new[] { R(at.X), R(at.Y), R(at.Z), R(size), MathF.Round(yawDegrees) });
    }

    static float R(float v) => MathF.Round(v * 100f) / 100f;

    /// <summary>Remove the plants within `radius` of `center` (flat distance), only of these kinds if given. Returns how many.</summary>
    public static int RemoveWithin(LevelData l, Vector3 center, float radius, ICollection<string>? types = null)
    {
        if (l.Foliage == null) return 0;
        int removed = 0;
        foreach (var (type, list) in l.Foliage)
        {
            if (types != null && types.Count > 0 && !types.Contains(type)) continue;
            removed += list.RemoveAll(p => new Vector2(p[0] - center.X, p[2] - center.Z).LengthSquared() < radius * radius
                                           && MathF.Abs(p[1] - center.Y) < 3f);
        }
        foreach (var empty in l.Foliage.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) l.Foliage.Remove(empty);
        if (l.Foliage.Count == 0) l.Foliage = null;
        return removed;
    }

    /// <summary>Is there a plant closer than its spacing to `at`? (Painting uses this so plants don't pile up.)</summary>
    public static bool Crowded(LevelData l, Vector3 at, float spacing)
    {
        if (l.Foliage == null) return false;
        foreach (var (type, list) in l.Foliage)
        {
            float own = FoliageTypes.Find(type)?.Spacing ?? 1f;
            float need = MathF.Max(spacing, own) * 0.5f + MathF.Min(spacing, own) * 0.5f;
            foreach (var p in list)
            {
                float dx = p[0] - at.X, dz = p[2] - at.Z;
                if (dx * dx + dz * dz < need * need && MathF.Abs(p[1] - at.Y) < 2f) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Move a level's bush, fern and grass scenery into its foliage layer (the faster, painted kind).
    /// Grass patches become a few clumps each, the way they were drawn. Returns how many plants were made.
    /// </summary>
    public static int ConvertDecor(LevelData l)
    {
        int made = 0;
        var keep = new List<DecorData>();
        foreach (var d in l.Decor)
        {
            Vector3 pos = LevelLoader.ToVector3(d.Position);
            int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
            var rng = new Random(seed);
            switch (d.Shape.ToLowerInvariant())
            {
                case "bush":
                    Add(l, "bush", pos, d.Radius, seed % 360); made++;
                    break;
                case "fern":
                    Add(l, (seed & 1) == 0 ? "fern" : "broadleaf", pos, d.Radius, seed % 360); made++;
                    break;
                case "grass":
                    int clumps = Math.Max(1, (d.Count > 0 ? d.Count : 40) / 16);
                    for (int i = 0; i < clumps; i++)
                    {
                        float a = rng.NextSingle() * MathF.Tau, r = MathF.Sqrt(rng.NextSingle()) * d.Radius;
                        Add(l, "grass", pos + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r), 0.8f + rng.NextSingle() * 0.7f, rng.NextSingle() * 360f);
                        made++;
                    }
                    break;
                default:
                    keep.Add(d);
                    break;
            }
        }
        l.Decor = keep;
        return made;
    }
}

/// <summary>
/// The instanced foliage shader: the model shader's lighting (shared fragment shader), with the plant's
/// placement coming per instance, wind rooted at each plant's foot, and the player parting the leaves.
/// </summary>
public static class FoliageShading
{
    static string VertexShader => @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
in mat4 instanceTransform;
uniform mat4 mvp;
uniform float worldTime;
uniform float sway;       // how far this kind bends in the wind
uniform float flutter;    // leaves quivering (meters)
uniform float leaf;       // 2 = foliage cards: their shading is painted into the vertex colors already
uniform vec4 pusher;      // xyz = the player's middle, w = how far round them leaves are pushed aside (0 = none)
uniform float pushStrength;
out vec3 fragPos;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragNormal;
out float fragShade;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void main()
{
    vec3 wp = vec3(instanceTransform * vec4(vertexPosition, 1.0));
    vec3 root = vec3(instanceTransform[3]);
    float h = max(wp.y - root.y, 0.0);
    float rnd = hash(root.xz);
    vec3 disp = vec3(0.0);

    // Wind: bends from the root, each plant a little out of step with its neighbours.
    if (sway > 0.0)
    {
        float bend = sway * h * h / (h + 0.35);
        float t = worldTime + rnd * 6.0;
        float gust = 0.6 + 0.4 * sin(worldTime * 0.37 + root.x * 0.05 + root.z * 0.03);
        // Blades lean downwind as they sway (the breeze is from -x, a little -z), not just rock about upright.
        vec2 wave = vec2(0.916, 0.401) * 0.55
                  + vec2(sin(t * 1.25 + wp.x * 0.31 + wp.z * 0.17), 0.55 * sin(t * 1.05 + wp.z * 0.27 - wp.x * 0.11))
                  + 0.3 * vec2(sin(t * 3.1 + wp.x * 1.3 + wp.z * 0.9), sin(t * 2.7 + wp.z * 1.4 + wp.x * 0.4));
        disp.xz += wave * bend * gust;
    }
    if (flutter > 0.0)
    {
        float ph = wp.x * 2.1 + wp.y * 1.7 + wp.z * 2.5;
        disp += flutter * vec3(sin(worldTime * 5.3 + ph), 0.6 * sin(worldTime * 6.1 + ph * 1.3), cos(worldTime * 4.7 + ph * 0.8));
    }
    // Walking through it: leaves near the player are pushed aside and down, more the higher up the plant.
    if (pusher.w > 0.0)
    {
        vec2 away = wp.xz - pusher.xz;
        float d = length(away);
        float k = clamp(1.0 - d / pusher.w, 0.0, 1.0) * clamp(1.0 - abs(wp.y - pusher.y) / 1.6, 0.0, 1.0);
        k = k * k * pushStrength * min(h + 0.15, 1.0);
        disp.xz += (d > 0.001 ? away / d : vec2(0.0)) * k;
        disp.y -= k * 0.35;
    }

    fragPos = wp + disp;
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragNormal = normalize(mat3(instanceTransform) * vertexNormal);
    // Darker low down inside the clump (not cards: theirs is painted in), and no two plants quite the same shade.
    fragShade = (leaf < 1.5 ? clamp(0.55 + h * 0.55, 0.55, 1.0) : 1.0) * (0.88 + 0.24 * rnd);
    gl_Position = mvp * vec4(fragPos, 1.0);
}
";

    static Shader? shader;
    static int swayLoc, flutterLoc, leafLoc, fadeLoc, pusherLoc, pushStrengthLoc;

    /// <summary>False if this graphics driver can't draw instances: plants are then drawn one at a time.</summary>
    public static bool InstancingOk { get; private set; }

    public static Shader Shader => shader ??= Load();

    static unsafe Shader Load()
    {
        Shader s = ShaderCheck.Load("FoliageShading", VertexShader, ModelShading.FragmentShader);
        // raylib sends each instance's matrix to the attribute at the "model matrix" slot.
        int loc = GetShaderLocationAttrib(s, "instanceTransform");
        if (s.Locs != null && loc >= 0) s.Locs[(int)ShaderLocationIndex.MatrixModel] = loc;   // (never on raylib's own shader: see ShaderCheck)
        InstancingOk = loc >= 0 && s.Id > 0;
        LightEngine.Register(s);
        swayLoc = GetShaderLocation(s, "sway");
        flutterLoc = GetShaderLocation(s, "flutter");
        leafLoc = GetShaderLocation(s, "leaf");
        fadeLoc = GetShaderLocation(s, "fade");
        pusherLoc = GetShaderLocation(s, "pusher");
        pushStrengthLoc = GetShaderLocation(s, "pushStrength");
        return s;
    }

    /// <summary>The live window, after a code update: build again from the (maybe edited) GLSL on next use.</summary>
    internal static void Reload()
    {
        if (shader is not Shader s) return;
        LightEngine.Unregister(s);
        UnloadShader(s);
        shader = null;
    }

    public static void SetPusher(Vector3? at, float radius)
        => SetShaderValue(Shader, pusherLoc, at is Vector3 p ? new Vector4(p, radius) : Vector4.Zero, ShaderUniformDataType.Vec4);

    public static void SetKind(FoliageType type, float fadeStart, float fadeEnd)
    {
        SetShaderValue(Shader, swayLoc, DevTools.Wind ? type.Sway : 0f, ShaderUniformDataType.Float);
        SetShaderValue(Shader, pushStrengthLoc, type.Push * 0.5f, ShaderUniformDataType.Float);   // leaves part; the plant itself bends by physics
        SetShaderValue(Shader, fadeLoc, new Vector2(fadeStart, fadeEnd), ShaderUniformDataType.Vec2);
    }

    public static void SetPart(float leafKind)
    {
        SetShaderValue(Shader, leafLoc, leafKind, ShaderUniformDataType.Float);
        SetShaderValue(Shader, flutterLoc, leafKind > 0f && DevTools.Wind ? GameSettings.LeafFlutter : 0f, ShaderUniformDataType.Float);
    }
}

/// <summary>
/// Draws a level's foliage layer, and moves it: every plant is a little spring-mounted body.
///
/// Drawing: plants are sorted once into 16 m cells per model; each frame the cells in view and in range
/// are gathered and every model is drawn in one instanced call.
///
/// Physics: each plant has a bend (how far its top leans, as a shear: meters sideways per meter up) and a
/// bend velocity, pulled back upright by a damped spring, so it wobbles and settles like a real plant.
/// Pushed by: bodies walking through it (the player and enemies, harder the faster they go), wind gusts
/// that sweep across the level in waves, shots flying through or hitting next to it, and heavy landings.
/// The bend goes into the plant's instance matrix (a shear rooted at its foot), so the shadow bends too.
/// Plants that have settled are skipped until something touches them again.
/// </summary>
public sealed class FoliageRenderer
{
    sealed class Plant
    {
        public Matrix4x4 Pre, Place, Final;   // Final = Pre, then the bend, then Place (translation)
        public Vector3 Root;
        public float Height, Radius, Stiffness, Damping, Softness;
        public Vector2 Bend, Vel;
        public bool Moving;
        public Vector2 GustPhase;
    }

    sealed class Batch
    {
        public required FoliageType Type;
        public required string Model;
        public readonly List<Plant> Plants = new();
        public readonly Dictionary<(int X, int Z), (Vector3 Center, List<int> Plants)> Cells = new();
    }

    /// <summary>Something pushing through the foliage this frame: feet position, horizontal velocity, body radius.</summary>
    public readonly record struct Pusher(Vector3 Feet, Vector3 Velocity, float Radius);

    readonly List<Batch> batches = new();
    readonly List<Plant> moving = new();
    Matrix4x4[] buffer = new Matrix4x4[512];
    float gustClock, gustTimer = 3f;
    Vector2 gustDir = Vector2.Normalize(new Vector2(0.8f, 0.35f));
    float gustFront = float.NaN, gustStrength;

    /// <summary>How many plants the level has, and how many were drawn last frame (dev info, self-test).</summary>
    public int Count { get; }
    public int DrawnLastFrame { get; private set; }
    public int CallsLastFrame { get; private set; }
    /// <summary>Plants swaying or springing back right now (dev info, self-test).</summary>
    public int MovingCount => moving.Count;

    public FoliageRenderer(LevelData level)
    {
        if (level.Foliage == null) return;
        foreach (var (typeName, plants) in level.Foliage)
        {
            var type = FoliageTypes.Find(typeName);
            if (type == null) continue;
            var byModel = new Dictionary<string, Batch>();
            foreach (var p in plants)
            {
                if (p.Length < 3) continue;
                var at = new Vector3(p[0], p[1], p[2]);
                int pick = (int)((uint)NatureRenderer.SeedFrom(at) % (uint)type.Models.Length);
                string model = type.Models[pick];
                if (!ModelLibrary.TryGet(model, out var m, out var box, out _)) continue;
                if (!byModel.TryGetValue(model, out var batch)) byModel[model] = batch = new Batch { Type = type, Model = model };

                float size = p.Length > 3 ? p[3] : 1f, yaw = p.Length > 4 ? p[4] : 0f;
                float radius = MathF.Max(box.Max.X - box.Min.X, box.Max.Z - box.Min.Z) * 0.5f;
                float s = type.SizeIsRadius ? size / MathF.Max(radius, 1e-3f) : size;
                Matrix4x4 pre = Raymath.MatrixMultiply(m.Transform,
                    Raymath.MatrixMultiply(Raymath.MatrixScale(s, s, s), Raymath.MatrixRotate(Vector3.UnitY, yaw * (MathF.PI / 180f))));
                Matrix4x4 place = Raymath.MatrixTranslate(at.X, at.Y - box.Min.Y * s, at.Z);
                float height = MathF.Max((box.Max.Y - box.Min.Y) * s, 0.2f);
                // Big plants are stiffer and heavier; grass is quick and light. Softness = how easily it's pushed.
                float stiffness = GameSettings.FoliageStiffness / MathF.Sqrt(height);
                var plant = new Plant
                {
                    Pre = pre, Place = place, Final = Raymath.MatrixMultiply(pre, place), Root = at,
                    Height = height, Radius = radius * s, Stiffness = stiffness,
                    Damping = 2f * GameSettings.FoliageDampingRatio * MathF.Sqrt(stiffness),
                    Softness = type.Push, GustPhase = new Vector2(at.X, at.Z),
                };
                int index = batch.Plants.Count;
                batch.Plants.Add(plant);

                var cell = CellOf(at);
                if (!batch.Cells.TryGetValue(cell, out var c)) c = (Vector3.Zero, new List<int>());
                c.Plants.Add(index);
                c.Center += at;
                batch.Cells[cell] = c;
                Count++;
            }
            foreach (var b in byModel.Values)
            {
                foreach (var key in b.Cells.Keys.ToList())
                {
                    var c = b.Cells[key];
                    b.Cells[key] = (c.Center / c.Plants.Count, c.Plants);
                }
                batches.Add(b);
            }
        }
    }

    static (int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / GameSettings.FoliageCellSize), (int)MathF.Floor(p.Z / GameSettings.FoliageCellSize));

    /// <summary>Every plant within `radius` of `at` (flat distance), in the cells round it.</summary>
    IEnumerable<Plant> Near(Vector3 at, float radius)
    {
        int r = (int)MathF.Ceiling(radius / GameSettings.FoliageCellSize);
        var (cx, cz) = CellOf(at);
        foreach (var b in batches)
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    if (b.Cells.TryGetValue((cx + dx, cz + dz), out var c))
                        foreach (int i in c.Plants)
                        {
                            var p = b.Plants[i];
                            float fx = p.Root.X - at.X, fz = p.Root.Z - at.Z;
                            if (fx * fx + fz * fz < (radius + p.Radius) * (radius + p.Radius) && MathF.Abs(p.Root.Y - at.Y) < 3f) yield return p;
                        }
    }

    void Wake(Plant p)
    {
        if (p.Moving) return;
        p.Moving = true;
        moving.Add(p);
    }

    /// <summary>A sudden shove outward from `at` (a landing, an explosion): plants within `radius` whip away and spring back.</summary>
    public void Impulse(Vector3 at, float radius, float strength)
    {
        foreach (var p in Near(at, radius))
        {
            var away = new Vector2(p.Root.X - at.X, p.Root.Z - at.Z);
            float d = away.Length();
            away = d > 1e-3f ? away / d : new Vector2(1f, 0f);
            float k = strength * (1f - Math.Clamp(d / (radius + p.Radius), 0f, 1f)) * p.Softness / MathF.Sqrt(p.Height);
            p.Vel += away * k;
            Wake(p);
        }
    }

    /// <summary>A shot from `from` to `to`: plants it passes through are flicked sideways; a hit kicks the plants round it.</summary>
    public void Shot(Vector3 from, Vector3 to, bool hitSomething)
    {
        Vector3 seg = to - from;
        float len = seg.Length();
        if (len < 1e-3f) return;
        Vector3 dir = seg / len;
        // Plants near the line (checked a few meters at a time so long shots stay cheap).
        for (float t = 0f; t < len; t += GameSettings.FoliageCellSize * 0.5f)
        {
            Vector3 c = from + dir * MathF.Min(t + GameSettings.FoliageCellSize * 0.25f, len);
            foreach (var p in Near(c, GameSettings.FoliageCellSize * 0.4f))
            {
                // Closest point of the shot to the plant's middle.
                Vector3 mid = p.Root + new Vector3(0f, p.Height * 0.5f, 0f);
                float along = Math.Clamp(Vector3.Dot(mid - from, dir), 0f, len);
                Vector3 off = mid - (from + dir * along);
                float d = off.Length();
                if (d > p.Radius + 0.2f) continue;
                p.Vel += new Vector2(dir.X, dir.Z) * GameSettings.FoliageShotKick * p.Softness / MathF.Sqrt(p.Height);
                Wake(p);
            }
        }
        if (hitSomething) Impulse(to, 1.6f, GameSettings.FoliageShotKick * 0.7f);
    }

    /// <summary>
    /// Step the plants: bodies pushing through, gusts sweeping across, springs pulling them back.
    /// Call once a frame (dt in seconds; 0 while paused).
    /// </summary>
    public void Simulate(float dt, IReadOnlyList<Pusher> pushers, Vector3 cameraPos)
    {
        if (dt <= 0f || batches.Count == 0) return;
        dt = MathF.Min(dt, 1f / 30f);

        // Bodies: plants in their way are bent aside, more the deeper in and the faster they come.
        foreach (var body in pushers)
            foreach (var p in Near(body.Feet, body.Radius + 0.4f))
            {
                if (body.Feet.Y > p.Root.Y + p.Height || body.Feet.Y + 1.8f < p.Root.Y) continue;
                var away = new Vector2(p.Root.X - body.Feet.X, p.Root.Z - body.Feet.Z);
                float d = away.Length();
                float reach = body.Radius + MathF.Max(p.Radius * 0.75f, 0.25f);
                float depth = reach - d;
                if (depth <= 0f) continue;
                away = d > 1e-3f ? away / d : Vector2.Normalize(new Vector2(body.Velocity.X, body.Velocity.Z) + new Vector2(1e-3f, 0f));
                var walk = new Vector2(body.Velocity.X, body.Velocity.Z);
                p.Vel += (away * (depth / reach) * GameSettings.FoliagePushForce + walk * GameSettings.FoliageDrag)
                         * p.Softness / MathF.Sqrt(p.Height) * dt;
                Wake(p);
            }

        // Gusts: every so often a front of wind sweeps across, bending the plants it passes over.
        gustClock += dt;
        gustTimer -= dt;
        if (gustTimer <= 0f && DevTools.Wind)
        {
            gustTimer = GameSettings.FoliageGustGapMin + (float)Clock.Cosmetic.NextDouble() * (GameSettings.FoliageGustGapMax - GameSettings.FoliageGustGapMin);
            float a = MathF.Atan2(0.35f, 0.8f) + ((float)Clock.Cosmetic.NextDouble() - 0.5f) * 0.8f;
            gustDir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            gustFront = Vector2.Dot(new Vector2(cameraPos.X, cameraPos.Z), gustDir) - GameSettings.FoliageGustReach;
            gustStrength = 0.6f + (float)Clock.Cosmetic.NextDouble() * 0.6f;
        }
        if (!float.IsNaN(gustFront))
        {
            gustFront += GameSettings.FoliageGustSpeed * dt;
            float camAlong = Vector2.Dot(new Vector2(cameraPos.X, cameraPos.Z), gustDir);
            if (gustFront > camAlong + GameSettings.FoliageGustReach) gustFront = float.NaN;
            else
                foreach (var b in batches)
                    foreach (var (center, list) in b.Cells.Values)
                    {
                        float along = Vector2.Dot(new Vector2(center.X, center.Z), gustDir);
                        if (MathF.Abs(along - gustFront) > GameSettings.FoliageCellSize) continue;
                        foreach (int i in list)
                        {
                            var p = b.Plants[i];
                            float pa = Vector2.Dot(new Vector2(p.Root.X, p.Root.Z), gustDir);
                            float f = 1f - MathF.Min(MathF.Abs(pa - gustFront) / 3f, 1f);   // the front is a few meters deep
                            if (f <= 0f) continue;
                            float flutter = 0.75f + 0.25f * MathF.Sin(gustClock * 9f + p.GustPhase.X * 0.7f + p.GustPhase.Y);
                            p.Vel += gustDir * (f * gustStrength * GameSettings.FoliageGustForce * flutter * p.Softness / MathF.Sqrt(p.Height) * dt);
                            Wake(p);
                        }
                    }
        }

        // Springs: semi-implicit Euler, then the plants that have settled go back to sleep.
        for (int i = moving.Count - 1; i >= 0; i--)
        {
            var p = moving[i];
            Vector2 acc = -p.Bend * p.Stiffness - p.Vel * p.Damping;
            p.Vel += acc * dt;
            p.Bend += p.Vel * dt;
            float max = GameSettings.FoliageMaxBend;
            if (p.Bend.LengthSquared() > max * max) { p.Bend = Vector2.Normalize(p.Bend) * max; p.Vel *= 0.5f; }
            if (p.Bend.LengthSquared() < 1e-6f && p.Vel.LengthSquared() < 1e-5f)
            {
                p.Bend = p.Vel = Vector2.Zero;
                p.Moving = false;
                p.Final = Raymath.MatrixMultiply(p.Pre, p.Place);
                moving.RemoveAt(i);
                continue;
            }
            // The bend as a shear rooted at the foot: sideways in proportion to height, a little shorter as it leans.
            float sy = 1f - 0.5f * p.Bend.LengthSquared();
            var shear = new Matrix4x4(1f, p.Bend.X, 0f, 0f,
                                      0f, sy, 0f, 0f,
                                      0f, p.Bend.Y, 1f, 0f,
                                      0f, 0f, 0f, 1f);
            p.Final = Raymath.MatrixMultiply(Raymath.MatrixMultiply(p.Pre, shear), p.Place);
        }
    }

    /// <summary>The biggest bend of any plant within `radius` of `at` (self-test).</summary>
    public float BendNear(Vector3 at, float radius) => Near(at, radius).Select(p => p.Bend.Length()).DefaultIfEmpty(0f).Max();

    /// <summary>The bend of the plant nearest `at` (self-test).</summary>
    public Vector2 BendOfNearest(Vector3 at)
        => Near(at, 3f).OrderBy(p => Vector3.DistanceSquared(p.Root, at)).Select(p => p.Bend).FirstOrDefault();

    /// <summary>
    /// Draw the foliage. Call inside BeginMode3D, after ModelShading.SetCamera this frame.
    /// pusher: the player's middle (leaves part round them), or null.
    /// </summary>
    public void Draw(Camera3D camera, float maxDistance, Vector3? pusher = null)
    {
        DrawnLastFrame = 0;
        CallsLastFrame = 0;
        if (batches.Count == 0 || !DevTools.Foliage) return;
        FoliageShading.SetPusher(pusher, GameSettings.FoliagePushRadius);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        float cellReach = GameSettings.FoliageCellSize * 0.75f + 2f;
        for (int bi = 0; bi < batches.Count; bi++)
        {
            var b = batches[bi];
            float cull = MathF.Min(b.Type.CullDistance, maxDistance);
            int n = 0;
            foreach (var (center, plants) in b.Cells.Values)
            {
                if (!Culling.InView(camera, center, cellReach, cull, 1.25f)) continue;
                if (n + plants.Count > buffer.Length) Array.Resize(ref buffer, Math.Max(buffer.Length * 2, n + plants.Count));
                foreach (int i in plants) buffer[n++] = b.Plants[i].Final;
            }
            if (n == 0) continue;
            DrawnLastFrame += n;
            FoliageShading.SetKind(b.Type, cull * (1f - GameSettings.FoliageFadeFraction), cull);
            DrawBatch(b.Model, n, (bi, LightEngine.InShadowPass));
        }
        Rlgl.EnableBackfaceCulling();
    }

    unsafe void DrawBatch(string modelName, int count, (int, bool) slot)
    {
        if (!ModelLibrary.TryGet(modelName, out var model, out _, out var leafKinds)) return;
        uint vbo = FoliageShading.InstancingOk ? Instances(slot, count) : 0;
        for (int i = 0; i < model.MeshCount; i++)
        {
            int mi = model.MeshMaterial[i];
            float kind = mi >= 0 && mi < leafKinds.Length ? leafKinds[mi] : 0f;
            Material mat = model.Materials[mi];
            if (FoliageShading.InstancingOk)
            {
                FoliageShading.SetPart(kind);
                mat.Shader = FoliageShading.Shader;
                if (vbo == 0 || !DrawInstanced(model.Meshes[i], mat, vbo, count)) DrawMeshInstanced(model.Meshes[i], mat, buffer, count);
                CallsLastFrame++;
            }
            else
            {
                // No instancing on this driver: the ordinary model shader, one plant at a time (no fade or parting).
                ModelShading.SetWind(0f, 0f, kind > 0f && DevTools.Wind ? GameSettings.LeafFlutter : 0f, kind);
                for (int k = 0; k < count; k++) DrawMesh(model.Meshes[i], mat, buffer[k]);
                ModelShading.SetWind(0f, 0f, 0f);
                CallsLastFrame += count;
            }
        }
    }

    // raylib's DrawMeshInstanced makes, fills and frees a buffer of the plants' matrices for every mesh of every draw.
    // Here each batch and pass (screen, shadow) keeps one, shared by the model's meshes and refilled only when its
    // matrices change (most frames none do: the wind is in the shader). The draw itself is raylib 5.5's, step for step.
    sealed class Kept { public uint Vbo; public int Capacity, Count = -1; public Matrix4x4[] Data = Array.Empty<Matrix4x4>(); }
    static readonly Dictionary<(int, bool), Kept> kept = new();   // static: renderers come and go with levels; a slot's contents are always compared, so sharing is safe
    Matrix4x4[] upload = new Matrix4x4[512];

    /// <summary>The kept buffer for this slot holding buffer[0..count), laid out as raylib's MatrixToFloatV lays it.</summary>
    unsafe uint Instances((int, bool) slot, int count)
    {
        if (upload.Length < count) Array.Resize(ref upload, Math.Max(upload.Length * 2, count));
        for (int i = 0; i < count; i++) upload[i] = Matrix4x4.Transpose(buffer[i]);
        if (!kept.TryGetValue(slot, out var k)) kept[slot] = k = new Kept();
        var now = upload.AsSpan(0, count);
        if (k.Count == count && System.Runtime.InteropServices.MemoryMarshal.AsBytes(now).SequenceEqual(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(k.Data.AsSpan(0, count)))) return k.Vbo;
        if (k.Vbo == 0 || k.Capacity < count)
        {
            if (k.Vbo != 0) Rlgl.UnloadVertexBuffer(k.Vbo);
            k.Capacity = Math.Max(count, k.Capacity * 2);
            k.Data = new Matrix4x4[k.Capacity];
            k.Vbo = Rlgl.LoadVertexBuffer(null, k.Capacity * sizeof(Matrix4x4), true);
        }
        fixed (Matrix4x4* p = upload) Rlgl.UpdateVertexBuffer(k.Vbo, p, count * sizeof(Matrix4x4), 0);
        now.CopyTo(k.Data);
        k.Count = count;
        return k.Vbo;
    }

    /// <summary>raylib 5.5's DrawMeshInstanced (rmodels.c) with the instance buffer given. False, drawing nothing, where
    /// raylib would also do what this leaves out (a specular colour, bone matrices: the foliage shader has neither).</summary>
    static unsafe bool DrawInstanced(Mesh mesh, Material material, uint vbo, int instances)
    {
        int* locs = material.Shader.Locs;
        int model = locs[(int)ShaderLocationIndex.MatrixModel];
        if (model < 0 || mesh.VaoId == 0 || locs[(int)ShaderLocationIndex.ColorSpecular] != -1
            || locs[(int)ShaderLocationIndex.BoneMatrices] != -1 && mesh.BoneMatrices != null) return false;
        Rlgl.EnableShader(material.Shader.Id);
        if (locs[(int)ShaderLocationIndex.ColorDiffuse] != -1)
        {
            Color c = material.Maps[(int)MaterialMapIndex.Albedo].Color;
            var v = new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
            Rlgl.SetUniform(locs[(int)ShaderLocationIndex.ColorDiffuse], &v, (int)ShaderUniformDataType.Vec4, 1);
        }
        Matrix4x4 matModel = Matrix4x4.Identity, matView = Rlgl.GetMatrixModelview(), matProjection = Rlgl.GetMatrixProjection();
        if (locs[(int)ShaderLocationIndex.MatrixView] != -1) Rlgl.SetUniformMatrix(locs[(int)ShaderLocationIndex.MatrixView], matView);
        if (locs[(int)ShaderLocationIndex.MatrixProjection] != -1) Rlgl.SetUniformMatrix(locs[(int)ShaderLocationIndex.MatrixProjection], matProjection);
        Rlgl.EnableVertexArray(mesh.VaoId);
        Rlgl.EnableVertexBuffer(vbo);
        for (int i = 0; i < 4; i++)
        {
            Rlgl.EnableVertexAttribute((uint)(model + i));
            Rlgl.SetVertexAttribute((uint)(model + i), 4, 0x1406, false, sizeof(Matrix4x4), i * sizeof(Vector4));   // GL_FLOAT
            Rlgl.SetVertexAttributeDivisor((uint)(model + i), 1);
        }
        Rlgl.DisableVertexBuffer();
        Rlgl.DisableVertexArray();
        Matrix4x4 matModelView = Raymath.MatrixMultiply(Rlgl.GetMatrixTransform(), matView);
        if (locs[(int)ShaderLocationIndex.MatrixNormal] != -1)
            Rlgl.SetUniformMatrix(locs[(int)ShaderLocationIndex.MatrixNormal], Raymath.MatrixTranspose(Raymath.MatrixInvert(matModel)));
        for (int i = 0; i < 12; i++)   // MAX_MATERIAL_MAPS
        {
            if (material.Maps[i].Texture.Id == 0) continue;
            Rlgl.ActiveTextureSlot(i);
            if (i is (int)MaterialMapIndex.Irradiance or (int)MaterialMapIndex.Prefilter or (int)MaterialMapIndex.Cubemap) Rlgl.EnableTextureCubemap(material.Maps[i].Texture.Id);
            else Rlgl.EnableTexture(material.Maps[i].Texture.Id);
            int unit = i;
            Rlgl.SetUniform(locs[(int)ShaderLocationIndex.MapAlbedo + i], &unit, (int)ShaderUniformDataType.Int, 1);
        }
        Rlgl.EnableVertexArray(mesh.VaoId);
        Rlgl.SetUniformMatrix(locs[(int)ShaderLocationIndex.MatrixMvp], Raymath.MatrixMultiply(matModelView, matProjection));
        if (mesh.Indices != null) Rlgl.DrawVertexArrayElementsInstanced(0, mesh.TriangleCount * 3, null, instances);
        else Rlgl.DrawVertexArrayInstanced(0, mesh.VertexCount, instances);
        for (int i = 0; i < 12; i++)
        {
            if (material.Maps[i].Texture.Id == 0) continue;
            Rlgl.ActiveTextureSlot(i);
            if (i is (int)MaterialMapIndex.Irradiance or (int)MaterialMapIndex.Prefilter or (int)MaterialMapIndex.Cubemap) Rlgl.DisableTextureCubemap();
            else Rlgl.DisableTexture();
        }
        Rlgl.DisableVertexArray();
        Rlgl.DisableVertexBuffer();
        Rlgl.DisableVertexBufferElement();
        Rlgl.DisableShader();
        return true;
    }
}
