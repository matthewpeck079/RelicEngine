using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Draws a level's "decor": scenery with no collision.
///   box       size
///   cylinder  radius, height, optional radiusTop; "outline": false for flat things like puddles
///   cone      radius, height
///   coffin    size (length along z); a stone coffin crusted with barnacles ("barnacles", "seed")
///   rope      points (a smooth curve through them), radius; "closed": true for a loop tied around something
///   bush      radius                     (a clump of leaves)
///   fern      radius = leaf length, count = number of leaves
///   grass     radius = patch size, count = number of blades
///   lightshaft points = [top, bottom], radius; a soft additive sunbeam
///   waterfall position = top-center, size = thickness/height/width (wider of x/z is the width)
///   liana     points = [from, to], radius; a vine sagging between two trees
///   groundcover radius = patch size, count = number of fallen leaves
///   pebbles   radius = patch size, count = number of stones
///   glyphs    size (thinnest axis = the wall it's on), seed; a carved relief panel; "color" = stone
///   flow      size = the stream surface area (it flows toward +x); moving streaks on the water
///   model     model = a Blender model name, size = the box it fills, position = base center;
///             optional "surface" (rock, stone, bark...) for a photo texture
/// Colors may include alpha (#RRGGBBAA) for see-through things like wet patches.
/// Anything expensive (barnacle placement, rope curves) is worked out once at load.
/// </summary>
public sealed class DecorRenderer
{
    readonly record struct Barnacle(Vector3 Position, float Radius, Color Color);

    static readonly Color[] BarnaclePalette =
    {
        new((byte)110, (byte)106, (byte)94, (byte)255),
        new((byte)138, (byte)133, (byte)119, (byte)255),
        new((byte)85, (byte)82, (byte)74, (byte)255),
        new((byte)156, (byte)151, (byte)137, (byte)255),
        new((byte)96, (byte)100, (byte)86, (byte)255),
    };

    readonly IReadOnlyList<DecorData> items;
    readonly Color horizon;
    readonly Dictionary<DecorData, List<Barnacle>> barnacles = new();
    readonly Dictionary<DecorData, List<Vector3>> ropes = new();
    readonly Dictionary<DecorData, (Vector3 Center, float Radius)> bounds = new();

    public DecorRenderer(IReadOnlyList<DecorData> items, Color horizon)
    {
        this.items = items;
        this.horizon = horizon;

        foreach (var d in items)
        {
            switch (d.Shape.ToLowerInvariant())
            {
                case "coffin":
                    barnacles[d] = MakeBarnacles(LevelLoader.ToVector3(d.Position), LevelLoader.ToVector3(d.Size), d.Barnacles, d.Seed ?? 1);
                    break;
                case "rope":
                    ropes[d] = SmoothPath(d.Points.Select(LevelLoader.ToVector3).ToList(), 6, d.Closed);
                    break;
                case "liana":
                    if (d.Points.Count >= 2)
                        ropes[d] = SaggingPath(LevelLoader.ToVector3(d.Points[0]), LevelLoader.ToVector3(d.Points[1]), 14);
                    break;
            }
            bounds[d] = ComputeBounds(d);
        }
    }

    /// <summary>A sphere around each item, so things behind the camera or deep in the fog can be skipped.</summary>
    (Vector3, float) ComputeBounds(DecorData d)
    {
        Vector3 pos = LevelLoader.ToVector3(d.Position);
        Vector3 size = LevelLoader.ToVector3(d.Size);
        switch (d.Shape.ToLowerInvariant())
        {
            case "cylinder":
            case "cone":
                return (pos + new Vector3(0f, d.Height * 0.5f, 0f), MathF.Max(MathF.Max(d.Radius, d.RadiusTop ?? 0f), d.Height * 0.5f) + 0.5f);
            case "bush":
            case "fern":
            case "grass":
            case "groundcover":
            case "pebbles":
                return (pos, d.Radius * 1.6f + 1f);
            case "waterfall":
                return (pos - new Vector3(0f, size.Y * 0.5f, 0f), size.Length() * 0.5f + 3f);
            case "model":
                return (pos + new Vector3(0f, size.Y * 0.5f, 0f), size.Length() * 0.5f + 0.5f);
            case "rope":
            case "liana":
            case "lightshaft":
            {
                if (ropes.TryGetValue(d, out var path) && path.Count > 0) return SphereAround(path);
                var pts = d.Points.Select(LevelLoader.ToVector3).ToList();
                if (pts.Count == 0) return (pos, 1f);
                var (c, r) = SphereAround(pts);
                return (c, r + d.Radius + 1f);
            }
            default:
                return (pos, size.Length() * 0.5f + 0.5f);
        }
    }

    static (Vector3, float) SphereAround(List<Vector3> points)
    {
        Vector3 min = points[0], max = points[0];
        foreach (var p in points)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return ((min + max) * 0.5f, (max - min).Length() * 0.5f + 0.5f);
    }

    bool InView(DecorData d, Camera3D camera, float maxDistance)
        => d.Hazy || !bounds.TryGetValue(d, out var b) || Culling.InView(camera, b.Center, b.Radius, maxDistance);

    static bool IsTransparent(DecorData d)
        => d.Shape.Equals("lightshaft", StringComparison.OrdinalIgnoreCase)
           || d.Shape.Equals("waterfall", StringComparison.OrdinalIgnoreCase)
           || d.Shape.Equals("flow", StringComparison.OrdinalIgnoreCase);

    /// <summary>Solid scenery. Call before entities draw.</summary>
    public void Draw(Camera3D camera, float maxDistance = float.MaxValue)
    {
        foreach (var d in items)
            if (!IsTransparent(d) && InView(d, camera, maxDistance)) DrawItem(d, camera);
    }

    /// <summary>See-through scenery (sunbeams, falling and flowing water). Call after everything solid.</summary>
    public void DrawTransparent(Camera3D camera, float maxDistance = float.MaxValue)
    {
        foreach (var d in items)
            if (IsTransparent(d) && InView(d, camera, maxDistance)) DrawItem(d, camera);
    }

    void DrawItem(DecorData d, Camera3D camera)
    {
        Vector3 pos = LevelLoader.ToVector3(d.Position);
        Color color = MathUtil.ParseHexColor(d.Color, Color.Gray);

        if (d.Hazy)
        {
            // Fade far scenery into the horizon, matching the water's fog.
            float dist = Vector3.Distance(camera.Position, pos);
            float fog = Math.Clamp((dist - GameSettings.FogStart) / (GameSettings.FogEnd - GameSettings.FogStart), 0f, 0.92f);
            color = MathUtil.LerpColor(color, horizon, fog);
        }

        switch (d.Shape.ToLowerInvariant())
        {
            case "cone":
                DrawCylinder(pos, 0f, d.Radius, d.Height, 24, color);
                break;

            case "cylinder":
                DrawCylinder(pos, d.RadiusTop ?? d.Radius, d.Radius, d.Height, 16, color);
                if (d.Outline)
                    DrawCylinderWires(pos, d.RadiusTop ?? d.Radius, d.Radius, d.Height, 16, MathUtil.Shade(color, 0.8f));
                break;

            case "coffin":
                DrawCoffin(pos, LevelLoader.ToVector3(d.Size), color);
                if (barnacles.TryGetValue(d, out var crust))
                    foreach (var b in crust)
                        DrawSphereEx(b.Position, b.Radius, 3, 5, b.Color);
                break;

            case "rope":
            case "liana":
                if (ropes.TryGetValue(d, out var path)) DrawRope(path, d.Radius, color);
                break;

            case "groundcover":
                NatureRenderer.DrawGroundCover(pos, d.Radius, d.Count > 0 ? d.Count : 14, d.Seed ?? NatureRenderer.SeedFrom(pos));
                break;

            case "pebbles":
                NatureRenderer.DrawPebbles(pos, d.Radius, d.Count > 0 ? d.Count : 8, d.Seed ?? NatureRenderer.SeedFrom(pos));
                break;

            case "glyphs":
                NatureRenderer.DrawGlyphs(pos, LevelLoader.ToVector3(d.Size), color, d.Seed ?? NatureRenderer.SeedFrom(pos));
                break;

            case "flow":
                NatureRenderer.DrawFlow(pos, LevelLoader.ToVector3(d.Size), (float)GetTime());
                break;

            // Plants: Blender models when they're there, the old shapes otherwise.
            case "bush":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                if (!ModelLibrary.DrawToRadius(ModelSets.Bush, pos, d.Radius, seed % 360))
                    NatureRenderer.DrawBush(pos, d.Radius, seed);
                break;
            }

            case "fern":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                string plant = ModelSets.BigLeafPlants[(seed & 0x7fffffff) % ModelSets.BigLeafPlants.Length];
                if (!ModelLibrary.DrawToRadius(plant, pos, d.Radius, seed % 360))
                    NatureRenderer.DrawFern(pos, d.Radius, d.Count > 0 ? d.Count : 7, seed);
                break;
            }

            case "grass":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                int blades = d.Count > 0 ? d.Count : 40;
                if (ModelLibrary.Has(ModelSets.GrassClump))
                {
                    // A few grass clumps scattered over the patch.
                    var rng = new Random(seed);
                    int clumps = Math.Max(1, blades / 16);
                    for (int i = 0; i < clumps; i++)
                    {
                        float a = rng.NextSingle() * MathF.Tau;
                        float r = MathF.Sqrt(rng.NextSingle()) * d.Radius;
                        var p = pos + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
                        ModelLibrary.DrawAtScale(ModelSets.GrassClump, p, 0.8f + rng.NextSingle() * 0.7f, rng.NextSingle() * 360f);
                    }
                }
                else
                {
                    NatureRenderer.DrawGrass(pos, d.Radius, blades, seed);
                }
                break;
            }

            case "waterfall":
                NatureRenderer.DrawWaterfall(pos, LevelLoader.ToVector3(d.Size), (float)GetTime());
                break;

            case "model":
            {
                // A Blender model filling the size box, standing on position (barrels and other props).
                Vector3 size = LevelLoader.ToVector3(d.Size);
                var box = Aabb.FromCenter(pos + new Vector3(0f, size.Y * 0.5f, 0f), size);
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                if (string.IsNullOrEmpty(d.Model)
                    || !ModelLibrary.DrawFitted(d.Model, box, d.Flip ?? (seed & 1) == 1, surface: Surfaces.Parse(d.Surface, "")))
                    NatureRenderer.ShadedBox(box, color);
                break;
            }

            case "lightshaft":
                if (d.Points.Count >= 2)
                    NatureRenderer.DrawLightShaft(LevelLoader.ToVector3(d.Points[0]), LevelLoader.ToVector3(d.Points[1]), d.Radius, color, (float)GetTime());
                break;

            default:
                Vector3 s = LevelLoader.ToVector3(d.Size);
                DrawCube(pos, s.X, s.Y, s.Z, color);
                break;
        }
    }

    // ---------------------------------------------------------------- coffin

    /// <summary>Stone coffin: a plinth, the body, a lid lip and a raised lid, like a sarcophagus.</summary>
    static void DrawCoffin(Vector3 center, Vector3 size, Color stone)
    {
        float bottom = center.Y - size.Y * 0.5f;
        float bodyTop = bottom + size.Y * 0.72f;
        Color dark = MathUtil.Shade(stone, 0.75f);
        Color lid = MathUtil.Shade(stone, 1.15f);

        DrawCube(new Vector3(center.X, bottom + 0.06f, center.Z), size.X + 0.08f, 0.12f, size.Z + 0.08f, dark);
        DrawCube(new Vector3(center.X, (bottom + bodyTop) * 0.5f, center.Z), size.X, bodyTop - bottom, size.Z, stone);
        DrawCubeWires(new Vector3(center.X, (bottom + bodyTop) * 0.5f, center.Z), size.X, bodyTop - bottom, size.Z, dark);
        DrawCube(new Vector3(center.X, bodyTop + 0.04f, center.Z), size.X + 0.06f, 0.08f, size.Z + 0.06f, lid);

        float lidBottom = bodyTop + 0.08f;
        float top = bottom + size.Y;
        DrawCube(new Vector3(center.X, (lidBottom + top) * 0.5f, center.Z), size.X * 0.8f, top - lidBottom, size.Z * 0.88f, lid);
        DrawCubeWires(new Vector3(center.X, (lidBottom + top) * 0.5f, center.Z), size.X * 0.8f, top - lidBottom, size.Z * 0.88f, stone);
    }

    /// <summary>
    /// Scatter barnacles over the coffin: thick on the lower sides (where it sat in the seabed),
    /// in clumps on the lid. Seeded so the same coffin always looks the same.
    /// </summary>
    static List<Barnacle> MakeBarnacles(Vector3 center, Vector3 size, int count, int seed)
    {
        var rng = new Random(seed);
        var result = new List<Barnacle>(count);
        float bottom = center.Y - size.Y * 0.5f;
        float bodyTop = bottom + size.Y * 0.72f;
        float top = bottom + size.Y;
        float hx = size.X * 0.5f, hz = size.Z * 0.5f;

        // A few clump centers on the lid.
        var clumps = new List<Vector2>();
        for (int i = 0; i < 5; i++)
            clumps.Add(new Vector2((rng.NextSingle() * 2f - 1f) * hx * 0.7f, (rng.NextSingle() * 2f - 1f) * hz * 0.8f));

        for (int i = 0; i < count; i++)
        {
            float r = 0.016f + rng.NextSingle() * 0.03f;
            Color baseColor = BarnaclePalette[rng.Next(BarnaclePalette.Length)];
            Color color = MathUtil.Shade(baseColor, 0.85f + rng.NextSingle() * 0.3f);
            Vector3 p;
            int face = rng.Next(10);

            if (face < 6)
            {
                // Long sides (±X), denser toward the bottom.
                float sign = face < 3 ? -1f : 1f;
                float y = bottom + 0.05f + (bodyTop - bottom) * MathF.Pow(rng.NextSingle(), 1.7f);
                p = new Vector3(center.X + sign * (hx + r * 0.3f), y, center.Z + (rng.NextSingle() * 2f - 1f) * hz * 0.98f);
            }
            else if (face < 8)
            {
                // Ends (±Z).
                float sign = face == 6 ? -1f : 1f;
                float y = bottom + 0.05f + (bodyTop - bottom) * MathF.Pow(rng.NextSingle(), 1.7f);
                p = new Vector3(center.X + (rng.NextSingle() * 2f - 1f) * hx * 0.98f, y, center.Z + sign * (hz + r * 0.3f));
            }
            else
            {
                // Clumps on the lid.
                Vector2 c = clumps[rng.Next(clumps.Count)];
                float a = rng.NextSingle() * MathF.Tau;
                float d = MathF.Pow(rng.NextSingle(), 0.6f) * 0.22f;
                float x = Math.Clamp(c.X + MathF.Cos(a) * d, -hx * 0.8f, hx * 0.8f);
                float z = Math.Clamp(c.Y + MathF.Sin(a) * d, -hz * 0.88f, hz * 0.88f);
                p = new Vector3(center.X + x, top + r * 0.3f, center.Z + z);
            }

            result.Add(new Barnacle(p, r, color));
        }
        return result;
    }

    // ---------------------------------------------------------------- rope

    /// <summary>Catmull-Rom curve through the points, so a few points make a natural-looking rope.</summary>
    static List<Vector3> SmoothPath(List<Vector3> points, int subdivisions, bool closed)
    {
        int n = points.Count;
        if (n < 2) return points;

        Vector3 P(int i) => closed ? points[((i % n) + n) % n] : points[Math.Clamp(i, 0, n - 1)];

        var result = new List<Vector3>();
        int segments = closed ? n : n - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector3 p0 = P(i - 1), p1 = P(i), p2 = P(i + 1), p3 = P(i + 2);
            for (int s = 0; s < subdivisions; s++)
            {
                float t = s / (float)subdivisions;
                float t2 = t * t, t3 = t2 * t;
                result.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        result.Add(closed ? points[0] : points[n - 1]);
        return result;
    }

    /// <summary>A vine hanging between two points, drooping most in the middle.</summary>
    static List<Vector3> SaggingPath(Vector3 a, Vector3 b, int segments)
    {
        float sag = Vector3.Distance(a, b) * 0.18f;
        var path = new List<Vector3>(segments + 1);
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            path.Add(Vector3.Lerp(a, b, t) - new Vector3(0f, sag * 4f * t * (1f - t), 0f));
        }
        return path;
    }

    /// <summary>Tube along the path, alternating two shades so it reads as twisted rope.</summary>
    static void DrawRope(List<Vector3> path, float radius, Color color)
    {
        Color dark = MathUtil.Shade(color, 0.72f);
        for (int i = 0; i < path.Count - 1; i++)
        {
            Color c = i % 2 == 0 ? color : dark;
            DrawCylinderEx(path[i], path[i + 1], radius, radius, 6, c);
            DrawSphereEx(path[i], radius, 3, 6, c); // smooth the joints
        }
    }
}
