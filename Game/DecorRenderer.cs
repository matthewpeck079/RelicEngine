using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Draws a level's "decor": scenery with no collision.
///   box       size
///   cylinder  radius, height, optional radiusTop; "outline": false for flat things like puddles
///             (flat and outline-free = a patch on the ground with a soft, uneven edge: paths, wet patches)
///   cone      radius, height
///   coffin    size (length along z); a stone coffin crusted with barnacles ("barnacles", "seed")
///   rope      points (a smooth curve through them), radius; "closed": true for a loop tied around something
///   bush      radius                     (a clump of leaves)
///   fern      radius = leaf length, count = number of leaves
///   grass     radius = patch size, count = number of blades
///   lightshaft points = [top, bottom], radius; a soft additive sunbeam
///   waterfall position = top-center, size = thickness/height/width (wider of x/z is the width)
///   liana     points = [from, to], radius; a leafy vine sagging between two trees, swaying a little
///   groundcover radius = patch size, count = number of fallen leaves
///   pebbles   radius = patch size, count = number of stones
///   glyphs    size (thinnest axis = the wall it's on), seed; a carved relief panel; "color" = stone
///   poster    size (thinnest axis = the wall it's on), seed picks the design; an old poster pasted up (Posters.cs)
///   graffiti  size likewise, seed picks the tag, "color" = the paint; a faded sprayed tag (Posters.cs)
///   flow      size = the stream surface area (it flows toward +x); moving streaks on the water
///   model     model = a Blender model name, size = the box it fills, position = base center;
///             optional "surface" (rock, stone, bark...) for a photo texture;
///             a see-through "color" (#RRGGBBAA) makes it glass: drawn after everything solid with its own vertex alpha
/// Colors may include alpha (#RRGGBBAA) for see-through things like wet patches.
/// Anything expensive (barnacle placement, rope curves) is worked out once at load.
/// </summary>
public sealed class DecorRenderer
{
    readonly record struct Barnacle(Vector3 Position, float Radius, Color Color);

    /// <summary>A leaf on a vine: where along it (0-1), which way it points, how big, what green.</summary>
    readonly record struct VineLeaf(float T, float Angle, float Tilt, float Size, Color Color, float Drop);

    /// <summary>A vine's leaves and the strands hanging off it.</summary>
    sealed class Vine
    {
        public readonly List<VineLeaf> Leaves = new();
        public readonly List<(float T, float Length, int Seed)> Strands = new();
        public Vector3 Side;      // horizontal, across the vine: the way it swings
        public float Phase;
    }

    static readonly Color[] LeafGreens =
    {
        new((byte)78, (byte)107, (byte)42, (byte)255),
        new((byte)95, (byte)127, (byte)48, (byte)255),
        new((byte)63, (byte)90, (byte)36, (byte)255),
        new((byte)110, (byte)138, (byte)58, (byte)255),
        new((byte)84, (byte)112, (byte)38, (byte)255),
    };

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
    readonly Dictionary<DecorData, Vine> vines = new();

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
                    {
                        var a = LevelLoader.ToVector3(d.Points[0]);
                        var b = LevelLoader.ToVector3(d.Points[1]);
                        ropes[d] = SaggingPath(a, b, 16);
                        vines[d] = MakeVine(a, b, d.Seed ?? NatureRenderer.SeedFrom(a + b));
                    }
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
        => d.Hazy || !bounds.TryGetValue(d, out var b) || Culling.InView(camera, b.Center, b.Radius, maxDistance,
               // models fill their size box (the sphere holds them all): also skip those off the picture's sides
               d.Shape.Equals("model", StringComparison.OrdinalIgnoreCase) ? 1.25f : 0f);

    /// <summary>The level editor shows things you can't see in the game (fill lights) as little markers.</summary>
    public static bool ShowHelpers;

    static bool IsTransparent(DecorData d)
        => d.Shape.Equals("lightshaft", StringComparison.OrdinalIgnoreCase)
           || d.Shape.Equals("waterfall", StringComparison.OrdinalIgnoreCase)
           || d.Shape.Equals("flow", StringComparison.OrdinalIgnoreCase)
           || Posters.IsGraffiti(d)
           || IsGlassModel(d);

    /// <summary>A model with a see-through colour (#RRGGBBAA): its parts are glass, stains... (their own vertex alpha).</summary>
    static bool IsGlassModel(DecorData d)
        => d.Shape.Equals("model", StringComparison.OrdinalIgnoreCase) && d.Color.Length == 9 && MathUtil.ParseHexColor(d.Color, Color.Gray).A < 255;

    WorldLighting? lighting;

    /// <summary>Scenery something else draws for now (Interactables: pillows being carried); left out here and of the
    /// cached shadows (GameScene's staticVersion counts it).</summary>
    public static readonly HashSet<DecorData> Hidden = new();

    /// <summary>Solid scenery. Call before entities draw (with the level's lighting, so ground patches get the ground texture).</summary>
    /// slice/slices: draw only every slices-th item starting at slice (a cached shadow map is rebuilt over several frames).
    public void Draw(Camera3D camera, float maxDistance = float.MaxValue, WorldLighting? lighting = null, int slice = 0, int slices = 1)
    {
        this.lighting = lighting;
        int i = 0;
        foreach (var d in items)
            if (i++ % slices == slice && !IsTransparent(d) && !Hidden.Contains(d) && InView(d, camera, maxDistance)) DrawItem(d, camera);
        lighting?.SetSurface(Surface.None);
        this.lighting = null;
    }

    /// <summary>See-through scenery (sunbeams, falling and flowing water, flames). Call after everything solid.</summary>
    public void DrawTransparent(Camera3D camera, float maxDistance = float.MaxValue)
    {
        foreach (var d in items)
            if (IsTransparent(d) && InView(d, camera, maxDistance)) DrawItem(d, camera);
        foreach (var d in items)
            if (LightEngine.IsLight(d.Shape) && InView(d, camera, maxDistance)) DrawLightGlow(d, camera);
    }

    /// <summary>The bright part of a light: a torch's flame, a lantern's glowing glass, a fill light's marker (editor only).</summary>
    static void DrawLightGlow(DecorData d, Camera3D camera)
    {
        Vector3 pos = LevelLoader.ToVector3(d.Position);
        Color c = MathUtil.ParseHexColor(d.Color, new Color((byte)255, (byte)180, (byte)110, (byte)255));
        Vector3 at = pos + LightEngine.LightOffset(d.Shape);
        double t = Clock.Now;
        float k = LightEngine.FlickerAt(d.Flicker ?? (d.Shape == "torch" ? 0.3f : 0f), NatureRenderer.SeedFrom(at), t);
        if (d.Shape == "light")
        {
            if (!ShowHelpers) return;
            DrawSphereEx(at, 0.12f, 6, 8, c);
            DrawSphereWires(at, MathF.Max(d.Radius, 0.5f), 6, 10, new Color(c.R, c.G, c.B, (byte)40));
            return;
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Additive);
        if (d.Shape == "torch")
        {
            // A flame: layered tongues that lick upward and sway, white-hot at the bottom.
            float time = (float)(t % 1000.0) + (NatureRenderer.SeedFrom(at) & 63);
            for (int i = 0; i < 5; i++)
            {
                float h = (0.32f - i * 0.04f) * (0.85f + 0.3f * k);
                float sway = MathF.Sin(time * (6f + i) + i) * 0.035f;
                Vector3 baseP = at + new Vector3(0f, -0.08f, 0f);
                Vector3 tip = baseP + new Vector3(sway, h, MathF.Cos(time * (5f + i)) * 0.03f);
                Color fc = i < 2 ? new Color((byte)255, (byte)120, (byte)30, (byte)120) : new Color((byte)255, (byte)210, (byte)120, (byte)150);
                DrawCylinderEx(baseP, tip, 0.09f - i * 0.012f, 0.0f, 8, fc);
            }
            DrawSphereEx(at, 0.07f, 6, 8, new Color((byte)255, (byte)240, (byte)200, (byte)200));
        }
        else
        {
            // Lantern glass glowing
            DrawCube(at, 0.16f, 0.2f, 0.16f, new Color(c.R, c.G, c.B, (byte)(200 * k)));
        }
        // A soft halo round it, bigger when it flares: nested shells, so the glow falls off smoothly (two even
        // spheres read as hard-edged discs).
        for (int s = 1; s <= 6; s++)
            DrawSphereEx(at, 0.1f * s * (0.85f + 0.3f * k), 8, 10, new Color(c.R, c.G, c.B, (byte)(9 * k)));
        EndBlendMode();
        Rlgl.EnableDepthMask();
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
                if (!d.Outline && d.Height <= 0.03f)
                {
                    // A patch lying on the ground (a path, a wet patch, foam): soft uneven edge, and opaque
                    // ones take the ground texture so they read as bare earth rather than a painted disc.
                    bool earth = color.A == 255;
                    lighting?.SetSurface(earth ? Surface.Ground : Surface.None);
                    NatureRenderer.DrawSoftPatch(pos + new Vector3(0f, d.Height, 0f), d.Radius, color, d.Seed ?? NatureRenderer.SeedFrom(pos));
                    lighting?.SetSurface(Surface.None);
                    break;
                }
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
                // Thin hanging vines past 45 m are under a pixel wide: skip them (there are hundreds).
                if (d.Radius < 0.06f && bounds.TryGetValue(d, out var rb) && Vector3.Distance(camera.Position, rb.Center) - rb.Radius > 45f) break;
                if (ropes.TryGetValue(d, out var path)) DrawRope(path, d.Radius, color);
                break;

            case "liana":
                if (ropes.TryGetValue(d, out var vinePath) && vines.TryGetValue(d, out var vine))
                    DrawVine(vinePath, vine, d.Radius, color, (float)Clock.Now);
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

            case "poster":
                if (lighting != null) Posters.DrawPoster(d);   // (not in the shadow pass: paper on a wall casts none)
                break;

            case "graffiti":
                Posters.DrawGraffiti(d);
                break;

            case "flow":
                NatureRenderer.DrawFlow(pos, LevelLoader.ToVector3(d.Size), (float)Clock.Now);
                break;

            // Plants: Blender models when they're there, the old shapes otherwise.
            case "bush":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                ModelLibrary.Sway = DevTools.Wind ? GameSettings.BushSway : 0f;
                string bush = ModelSets.Bushes[(seed & 0x7fffffff) % ModelSets.Bushes.Length];
                if (!ModelLibrary.DrawToRadius(bush, pos, d.Radius, seed % 360))
                    NatureRenderer.DrawBush(pos, d.Radius, seed);
                ModelLibrary.Sway = 0f;
                break;
            }

            case "fern":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                string plant = ModelSets.BigLeafPlants[(seed & 0x7fffffff) % ModelSets.BigLeafPlants.Length];
                ModelLibrary.Sway = DevTools.Wind ? GameSettings.FernSway : 0f;
                if (!ModelLibrary.DrawToRadius(plant, pos, d.Radius, seed % 360))
                    NatureRenderer.DrawFern(pos, d.Radius, d.Count > 0 ? d.Count : 7, seed);
                ModelLibrary.Sway = 0f;
                break;
            }

            case "grass":
            {
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                int blades = d.Count > 0 ? d.Count : 40;
                if (ModelLibrary.Has(ModelSets.GrassClump))
                {
                    ModelLibrary.Sway = DevTools.Wind ? GameSettings.GrassSway : 0f;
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
                    ModelLibrary.Sway = 0f;
                }
                else
                {
                    NatureRenderer.DrawGrass(pos, d.Radius, blades, seed);
                }
                break;
            }

            case "waterfall":
                NatureRenderer.DrawWaterfall(pos, LevelLoader.ToVector3(d.Size), (float)Clock.Now);
                break;

            case "model":
            {
                // A Blender model filling the size box, standing on position (barrels and other props).
                Vector3 size = LevelLoader.ToVector3(d.Size);
                var box = Aabb.FromCenter(pos + new Vector3(0f, size.Y * 0.5f, 0f), size);
                int seed = d.Seed ?? NatureRenderer.SeedFrom(pos);
                // See-through models: one side only (a thin pane's two big faces would stack), no depth written.
                bool glass = IsGlassModel(d);
                if (glass) { ModelShading.SetGlass(true); Rlgl.DisableDepthMask(); }
                if (string.IsNullOrEmpty(d.Model)
                    || !ModelLibrary.DrawFitted(d.Model, box, d.ModelTurn(seed), doubleSided: !glass, surface: Surfaces.Parse(d.Surface, "")))   // like box models: scans have flipped triangles (the boat's deck had holes)
                    NatureRenderer.ShadedBox(box, color);
                if (glass) { Rlgl.EnableDepthMask(); ModelShading.SetGlass(false); }
                break;
            }

            case "torch":
                // A wooden pole with a wrapped, tarred head (its flame draws with the see-through things).
                DrawCylinderEx(pos, pos + new Vector3(0f, 1.32f, 0f), 0.045f, 0.035f, 7, new Color((byte)74, (byte)52, (byte)34, (byte)255));
                DrawCylinderEx(pos + new Vector3(0f, 1.2f, 0f), pos + new Vector3(0f, 1.4f, 0f), 0.07f, 0.08f, 8, new Color((byte)44, (byte)34, (byte)26, (byte)255));
                break;

            case "lantern":
                // An old brass lantern: base, four posts, a cap and a handle (the glass glows, drawn later).
                {
                    var brass = new Color((byte)120, (byte)96, (byte)52, (byte)255);
                    DrawCube(pos + new Vector3(0f, 0.04f, 0f), 0.24f, 0.08f, 0.24f, brass);
                    for (int i = 0; i < 4; i++)
                    {
                        float sx = (i & 1) == 0 ? -0.1f : 0.1f, sz = (i & 2) == 0 ? -0.1f : 0.1f;
                        DrawCube(pos + new Vector3(sx, 0.22f, sz), 0.025f, 0.3f, 0.025f, brass);
                    }
                    DrawCylinderEx(pos + new Vector3(0f, 0.36f, 0f), pos + new Vector3(0f, 0.46f, 0f), 0.15f, 0.04f, 8, brass);
                    DrawCylinderWiresEx(pos + new Vector3(0f, 0.5f, 0f), pos + new Vector3(0f, 0.52f, 0f), 0.06f, 0.06f, 8, brass);
                }
                break;

            case "light":
                break;   // a fill light: nothing to see (the editor shows a marker)

            case "lightshaft":
                if (d.Points.Count >= 2)
                    NatureRenderer.DrawLightShaft(LevelLoader.ToVector3(d.Points[0]), LevelLoader.ToVector3(d.Points[1]), d.Radius, color, (float)Clock.Now);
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

    /// <summary>Leaves along a vine and a few strands hanging off it, worked out once (seeded).</summary>
    static Vine MakeVine(Vector3 a, Vector3 b, int seed)
    {
        var rng = new Random(seed);
        var v = new Vine { Phase = rng.NextSingle() * MathF.Tau };
        Vector3 along = b - a;
        along.Y = 0f;
        v.Side = along.LengthSquared() > 1e-4f ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY, along)) : Vector3.UnitX;

        float length = Vector3.Distance(a, b);
        int leaves = Math.Clamp((int)(length * 4.5f), 8, 120);
        for (int i = 0; i < leaves; i++)
        {
            // Leaves bunch toward the ends (near the trees) and thin out in the middle.
            float t = rng.NextSingle();
            if (rng.NextSingle() < 0.35f) t = rng.NextSingle() < 0.5f ? t * 0.25f : 1f - t * 0.25f;
            v.Leaves.Add(new VineLeaf(t, rng.NextSingle() * MathF.Tau, 0.3f + rng.NextSingle() * 0.9f,
                                      0.14f + rng.NextSingle() * 0.14f, LeafGreens[rng.Next(LeafGreens.Length)], 0f));
        }
        int strands = Math.Clamp((int)(length / 3.5f), 1, 5);
        for (int i = 0; i < strands; i++)
            v.Strands.Add((0.15f + rng.NextSingle() * 0.7f, 0.6f + rng.NextSingle() * 1.6f, rng.Next()));
        return v;
    }

    readonly List<Vector3> swayed = new();

    /// <summary>A vine: a thick woody stem that swings a little, leaves along it and strands hanging off it.</summary>
    void DrawVine(List<Vector3> path, Vine vine, float radius, Color color, float time)
    {
        // Swing: the middle moves most, the ends are tied to the trees.
        float swing = DevTools.Wind ? GameSettings.LianaSway * MathF.Sin(time * 0.55f + vine.Phase)
                                      + GameSettings.LianaSway * 0.3f * MathF.Sin(time * 1.4f + vine.Phase * 2f) : 0f;
        swayed.Clear();
        for (int i = 0; i < path.Count; i++)
        {
            float t = i / (float)(path.Count - 1);
            float k = MathF.Sin(MathF.PI * t);
            swayed.Add(path[i] + vine.Side * (swing * k) + new Vector3(0f, -MathF.Abs(swing) * 0.15f * k, 0f));
        }

        float r = MathF.Max(radius * 1.5f, 0.055f);
        // Woody, mossy green-brown: the level's dark vine colors read as black lines against the sky.
        Color stem = MathUtil.LerpColor(color, new Color((byte)112, (byte)112, (byte)64, (byte)255), 0.55f);
        Color dark = MathUtil.Shade(stem, 0.88f);
        for (int i = 0; i < swayed.Count - 1; i++)
        {
            float t = i / (float)(swayed.Count - 1);
            float rr = r * (1.15f - 0.35f * MathF.Sin(MathF.PI * t)); // thicker where it leaves the trees
            Color c = i % 2 == 0 ? stem : dark;
            DrawCylinderEx(swayed[i], swayed[i + 1], rr, rr, 7, c);
            DrawSphereEx(swayed[i], rr, 3, 7, c);
        }

        Rlgl.DisableBackfaceCulling();
        foreach (var leaf in vine.Leaves)
        {
            Vector3 at = PointOn(swayed, leaf.T);
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(leaf.Angle), -leaf.Tilt, MathF.Sin(leaf.Angle)));
            float flutter = DevTools.Wind ? MathF.Sin(time * 4.3f + leaf.Angle * 5f) * 0.12f : 0f;
            dir = Vector3.Normalize(dir + new Vector3(flutter, 0f, -flutter));
            NatureRenderer.DrawLeaf(at, dir, leaf.Size, leaf.Angle, leaf.Color);
        }
        foreach (var (t, length, seed) in vine.Strands)
        {
            Vector3 top = PointOn(swayed, t);
            float lag = DevTools.Wind ? MathF.Sin(time * 0.55f + vine.Phase - 0.6f) * GameSettings.LianaSway * 0.6f : 0f;
            Vector3 bottom = top + new Vector3(0f, -length, 0f) + vine.Side * lag;
            float sr = r * 0.45f;
            DrawCylinderEx(top, Vector3.Lerp(top, bottom, 0.5f) + vine.Side * lag * 0.3f, sr, sr, 5, stem);
            DrawCylinderEx(Vector3.Lerp(top, bottom, 0.5f) + vine.Side * lag * 0.3f, bottom, sr, sr * 0.6f, 5, dark);
            var rng = new Random(seed);
            for (int k = 0; k < 4; k++)
            {
                float f = 0.3f + 0.7f * k / 3f;
                Vector3 p = Vector3.Lerp(top, bottom, f);
                float ang = rng.NextSingle() * MathF.Tau;
                NatureRenderer.DrawLeaf(p, Vector3.Normalize(new Vector3(MathF.Cos(ang), -0.6f, MathF.Sin(ang))),
                                        0.1f + rng.NextSingle() * 0.08f, ang, LeafGreens[rng.Next(LeafGreens.Length)]);
            }
        }
        Rlgl.DrawRenderBatchActive(); // leaves are queued: draw them while culling is still off
        Rlgl.EnableBackfaceCulling();
    }

    static Vector3 PointOn(List<Vector3> path, float t)
    {
        float f = Math.Clamp(t, 0f, 1f) * (path.Count - 1);
        int i = Math.Min((int)f, path.Count - 2);
        return Vector3.Lerp(path[i], path[i + 1], f - i);
    }

    /// <summary>Tube along the path, alternating two shades so it reads as twisted rope.</summary>
    static void DrawRope(List<Vector3> path, float radius, Color color)
    {
        Color dark = MathUtil.Shade(color, 0.72f);
        bool thin = radius < 0.06f;   // hanging vines: joints can't be seen, four sides read as round (there are hundreds)
        for (int i = 0; i < path.Count - 1; i++)
        {
            Color c = i % 2 == 0 ? color : dark;
            DrawCylinderEx(path[i], path[i + 1], radius, radius, thin ? 4 : 6, c);
            if (!thin) DrawSphereEx(path[i], radius, 3, 6, c); // smooth the joints
        }
    }
}
