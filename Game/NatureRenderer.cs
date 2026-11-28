using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Jungle drawing helpers: mossy boulders, trees with leafy canopies and hanging vines, bushes,
/// ferns, grass and sunbeams. Built from squashed spheres, cylinders and triangles.
/// Every random detail comes from a seed, so the same rock always looks the same.
/// </summary>
public static class NatureRenderer
{
    static readonly Color[] LeafGreens =
    {
        new((byte)47, (byte)90, (byte)35, (byte)255),
        new((byte)62, (byte)110, (byte)42, (byte)255),
        new((byte)79, (byte)127, (byte)48, (byte)255),
        new((byte)40, (byte)70, (byte)29, (byte)255),
        new((byte)92, (byte)143, (byte)46, (byte)255),
    };
    static readonly Color Moss = new((byte)88, (byte)112, (byte)48, (byte)255);
    static readonly Color VineColor = new((byte)58, (byte)82, (byte)36, (byte)255);

    /// <summary>A stable seed from a position, so placement in the level file decides the look.</summary>
    public static int SeedFrom(Vector3 p)
        => unchecked((int)(p.X * 92821f) ^ (int)(p.Y * 31337f) ^ (int)(p.Z * 68917f));

    static float Range(Random rng, float min, float max) => min + rng.NextSingle() * (max - min);
    static Color Leaf(Random rng) => MathUtil.Shade(LeafGreens[rng.Next(LeafGreens.Length)], Range(rng, 0.85f, 1.12f));

    /// <summary>A sphere squashed/stretched to the given radii.</summary>
    public static void Ellipsoid(Vector3 center, Vector3 radii, Color color, int rings = 8, int slices = 12)
    {
        Rlgl.PushMatrix();
        Rlgl.Translatef(center.X, center.Y, center.Z);
        Rlgl.Scalef(radii.X, radii.Y, radii.Z);
        DrawSphereEx(Vector3.Zero, 1f, rings, slices, color);
        Rlgl.PopMatrix();
    }

    /// <summary>
    /// raylib's DrawCube is unlit, so fake simple lighting: three slightly different-sized cubes
    /// so the top, X sides and Z sides each show a different shade.
    /// </summary>
    public static void ShadedBox(Aabb box, Color color)
    {
        const float e = 0.004f;
        Vector3 c = box.Center;
        Vector3 s = box.Size;
        DrawCube(c, s.X, s.Y, s.Z, MathUtil.Shade(color, 0.75f));
        DrawCube(c, s.X + e, s.Y - e, s.Z - e, MathUtil.Shade(color, 0.88f));
        DrawCube(c, s.X - e, s.Y + e, s.Z - e, color);
    }

    // ---------------------------------------------------------------- ancient stonework

    /// <summary>
    /// Old overgrown stonework filling a collision box: shaded stone, mortar seams in staggered
    /// courses on every side, moss on top and creeping down the faces.
    /// </summary>
    public static void DrawRuin(Aabb box, Color stone, bool climbable, int seed)
    {
        var rng = new Random(seed);
        ShadedBox(box, stone);

        Vector3 min = box.Min, max = box.Max, size = box.Size;
        Color seam = MathUtil.Shade(stone, 0.55f);
        const float e = 0.012f;           // seams sit just outside the faces
        const float course = 0.55f;       // block height
        const float blockLength = 1.1f;

        int row = 0;
        for (float y = min.Y; y < max.Y - 0.05f; y += course, row++)
        {
            float y1 = MathF.Min(y + course, max.Y);
            if (y > min.Y)
            {
                // Horizontal joint all the way round.
                DrawLine3D(new Vector3(min.X - e, y, min.Z - e), new Vector3(max.X + e, y, min.Z - e), seam);
                DrawLine3D(new Vector3(min.X - e, y, max.Z + e), new Vector3(max.X + e, y, max.Z + e), seam);
                DrawLine3D(new Vector3(min.X - e, y, min.Z - e), new Vector3(min.X - e, y, max.Z + e), seam);
                DrawLine3D(new Vector3(max.X + e, y, min.Z - e), new Vector3(max.X + e, y, max.Z + e), seam);
            }

            // Vertical joints, offset every other course like real masonry.
            float offset = (row % 2) * blockLength * 0.5f;
            for (float x = min.X + offset + blockLength; x < max.X - 0.1f; x += blockLength)
            {
                DrawLine3D(new Vector3(x, y, min.Z - e), new Vector3(x, y1, min.Z - e), seam);
                DrawLine3D(new Vector3(x, y, max.Z + e), new Vector3(x, y1, max.Z + e), seam);
            }
            for (float z = min.Z + offset + blockLength; z < max.Z - 0.1f; z += blockLength)
            {
                DrawLine3D(new Vector3(min.X - e, y, z), new Vector3(min.X - e, y1, z), seam);
                DrawLine3D(new Vector3(max.X + e, y, z), new Vector3(max.X + e, y1, z), seam);
            }
        }

        // Moss over the top and in streaks down the sides.
        Color moss = MathUtil.LerpColor(Moss, stone, 0.25f);
        DrawCube(new Vector3(box.Center.X, max.Y + 0.03f, box.Center.Z), size.X + 0.05f, 0.06f, size.Z + 0.05f, moss);
        int streaks = Math.Clamp((int)((size.X + size.Z) * 0.6f), 2, 40);
        for (int i = 0; i < streaks; i++)
        {
            float length = Range(rng, 0.3f, MathF.Min(2f, size.Y * 0.8f));
            float width = Range(rng, 0.3f, 1.2f);
            Color c = MathUtil.Shade(moss, Range(rng, 0.8f, 1.1f));
            float y = max.Y - length * 0.5f;
            switch (rng.Next(4))
            {
                case 0: DrawCube(new Vector3(Range(rng, min.X, max.X), y, max.Z + 0.02f), width, length, 0.03f, c); break;
                case 1: DrawCube(new Vector3(Range(rng, min.X, max.X), y, min.Z - 0.02f), width, length, 0.03f, c); break;
                case 2: DrawCube(new Vector3(max.X + 0.02f, y, Range(rng, min.Z, max.Z)), 0.03f, length, width, c); break;
                default: DrawCube(new Vector3(min.X - 0.02f, y, Range(rng, min.Z, max.Z)), 0.03f, length, width, c); break;
            }
        }

        if (climbable)
        {
            // Worn pale lip along the top edge: the usual hint that you can grab it.
            DrawCube(new Vector3(box.Center.X, max.Y - 0.06f, box.Center.Z), size.X + 0.04f, 0.08f, size.Z + 0.04f,
                     new Color((byte)205, (byte)195, (byte)150, (byte)255));
        }
    }

    // ---------------------------------------------------------------- waterfall

    /// <summary>
    /// A waterfall: a see-through sheet of falling water with bright streaks sliding down it, and foam
    /// and mist churning at the bottom. top = top-center of the fall; size = thickness/height/width
    /// (the wider of x/z is its width). Draw in the transparent pass.
    /// </summary>
    public static void DrawWaterfall(Vector3 top, Vector3 size, float time)
    {
        bool alongZ = size.Z >= size.X;
        float width = alongZ ? size.Z : size.X;
        float thick = MathF.Max(alongZ ? size.X : size.Z, 0.1f);
        Vector3 center = top - new Vector3(0f, size.Y * 0.5f, 0f);
        Vector3 bottom = top - new Vector3(0f, size.Y, 0f);

        Rlgl.DisableDepthMask();

        DrawCube(center, alongZ ? thick : width, size.Y, alongZ ? width : thick, new Color((byte)170, (byte)205, (byte)215, (byte)110));

        // Streaks: short bright bands sliding down the sheet, each lane at its own pace.
        int lanes = Math.Max(4, (int)(width / 0.3f));
        for (int i = 0; i < lanes; i++)
        {
            float lane = -width * 0.5f + (i + 0.5f) * width / lanes;
            float speed = 5f + (i * 37 % 7) * 0.6f;
            float bandLength = size.Y * 0.18f;
            for (int k = 0; k < 3; k++)
            {
                float travel = (time * speed + i * 1.7f + k * size.Y / 3f) % size.Y;
                Vector3 p = top + new Vector3(alongZ ? 0f : lane, -travel - bandLength * 0.5f, alongZ ? lane : 0f);
                if (p.Y - bandLength * 0.5f < bottom.Y) continue;
                DrawCube(p, alongZ ? thick + 0.04f : 0.12f, bandLength, alongZ ? 0.12f : thick + 0.04f,
                         new Color((byte)235, (byte)245, (byte)250, (byte)120));
            }
        }

        // Foam and mist at the bottom.
        for (int i = 0; i < 7; i++)
        {
            float x = -width * 0.5f + (i + 0.5f) * width / 7f;
            float pulse = 0.85f + 0.15f * MathF.Sin(time * 4f + i * 1.3f);
            Vector3 p = bottom + new Vector3(alongZ ? 0.4f : x, 0.15f, alongZ ? x : 0.4f);
            Ellipsoid(p, new Vector3(0.6f, 0.35f, 0.6f) * pulse, new Color((byte)240, (byte)245, (byte)248, (byte)150), 5, 8);
        }
        Ellipsoid(bottom + new Vector3(alongZ ? 1f : 0f, 1f, alongZ ? 0f : 1f), new Vector3(width * 0.7f, 1.6f, width * 0.7f),
                  new Color((byte)230, (byte)238, (byte)240, (byte)35), 6, 10);

        Rlgl.EnableDepthMask();
    }

    // ---------------------------------------------------------------- rocks

    /// <summary>A boulder filling a collision box: shadowed base, lit upper body, lumps, mossy top.</summary>
    public static void DrawRock(Aabb box, Color color, bool climbable, int seed)
    {
        var rng = new Random(seed);
        Vector3 c = box.Center;
        Vector3 h = box.Size * 0.5f;

        Ellipsoid(c, new Vector3(h.X * 1.1f, h.Y, h.Z * 1.1f), MathUtil.Shade(color, 0.7f));
        Ellipsoid(c + new Vector3(0f, h.Y * 0.1f, 0f), new Vector3(h.X * 1.02f, h.Y * 0.9f, h.Z * 1.02f), color);

        // Lumps break up the outline (kept below the top so you never float above them).
        for (int i = 0; i < 3; i++)
        {
            Vector3 offset = new(Range(rng, -0.5f, 0.5f) * h.X, Range(rng, -0.5f, -0.1f) * h.Y, Range(rng, -0.5f, 0.5f) * h.Z);
            Vector3 radii = new(h.X * Range(rng, 0.45f, 0.65f), h.Y * Range(rng, 0.4f, 0.55f), h.Z * Range(rng, 0.45f, 0.65f));
            Ellipsoid(c + offset, radii, MathUtil.Shade(color, Range(rng, 0.8f, 1.05f)));
        }

        // Moss over the top, like the jungle boulders.
        Color moss = MathUtil.LerpColor(Moss, color, Range(rng, 0.0f, 0.35f));
        Ellipsoid(c + new Vector3(0f, h.Y * 0.55f, 0f), new Vector3(h.X * 0.88f, h.Y * 0.46f, h.Z * 0.88f), moss);

        if (climbable)
        {
            // Same climb hint as other ledges: a pale rim around the top edge.
            DrawCube(new Vector3(c.X, box.Max.Y - 0.04f, c.Z), box.Size.X * 0.95f, 0.08f, box.Size.Z * 0.95f,
                     new Color((byte)215, (byte)200, (byte)140, (byte)255));
        }
    }

    // ---------------------------------------------------------------- trees

    /// <summary>
    /// A jungle tree whose trunk fills the collision box (narrow box = trunk, its height = tree height):
    /// flared roots, a tapering trunk, a canopy of leaf clumps, and a few hanging vines.
    /// </summary>
    public static void DrawTree(Aabb box, Color trunk, int seed)
    {
        var rng = new Random(seed);
        Vector3 c = box.Center;
        float radius = MathF.Min(box.Size.X, box.Size.Z) * 0.5f;
        float height = box.Size.Y;
        Vector3 basePos = new(c.X, box.Min.Y, c.Z);
        Vector3 top = basePos + new Vector3(0f, height, 0f);

        DrawCylinder(basePos, radius * 1.0f, radius * 1.7f, 0.7f, 10, MathUtil.Shade(trunk, 0.8f));
        DrawCylinder(basePos, radius * 0.65f, radius, height, 10, trunk);

        // Buttress roots spreading out over the ground.
        int roots = 4 + rng.Next(3);
        for (int i = 0; i < roots; i++)
        {
            float yaw = i * 360f / roots + Range(rng, -20f, 20f);
            float length = radius * Range(rng, 1.8f, 2.8f);
            Rlgl.PushMatrix();
            Rlgl.Translatef(basePos.X, basePos.Y, basePos.Z);
            Rlgl.Rotatef(yaw, 0f, 1f, 0f);
            Ellipsoid(new Vector3(0f, radius * 0.25f, length * 0.55f), new Vector3(radius * 0.28f, radius * 0.55f, length * 0.6f),
                      MathUtil.Shade(trunk, Range(rng, 0.75f, 0.9f)), 5, 8);
            Rlgl.PopMatrix();
        }

        // Moss creeping up one side of the lower trunk.
        Color trunkMoss = MathUtil.LerpColor(Moss, trunk, 0.3f);
        float mossHeight = Range(rng, 1.5f, 3.5f);
        DrawCylinder(basePos + new Vector3(0f, 0.5f, 0f), radius * 0.94f + 0.03f, radius * 1.02f + 0.03f, mossHeight, 10, trunkMoss);

        // A couple of branches reaching out under the canopy.
        for (int i = 0; i < 2; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            Vector3 from = basePos + new Vector3(0f, height * Range(rng, 0.65f, 0.85f), 0f);
            Vector3 to = from + new Vector3(MathF.Cos(a) * 2.5f, 1.8f, MathF.Sin(a) * 2.5f);
            DrawCylinderEx(from, to, radius * 0.35f, radius * 0.15f, 6, trunk);
        }

        // Canopy: overlapping leaf clumps.
        int clumps = 7 + rng.Next(4);
        for (int i = 0; i < clumps; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = Range(rng, 0f, 3.2f);
            Vector3 p = top + new Vector3(MathF.Cos(a) * d, Range(rng, -1.5f, 1.2f), MathF.Sin(a) * d);
            float r = Range(rng, 1.8f, 3.4f);
            Ellipsoid(p, new Vector3(r, r * 0.6f, r), Leaf(rng), 6, 10);
        }

        // Vines hanging from the canopy.
        int vines = rng.Next(1, 4);
        for (int v = 0; v < vines; v++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = Range(rng, 1.2f, 3f);
            Vector3 start = top + new Vector3(MathF.Cos(a) * d, -1f, MathF.Sin(a) * d);
            float length = Range(rng, height * 0.35f, height * 0.75f);
            Vector3 prev = start;
            const int segments = 8;
            for (int s = 1; s <= segments; s++)
            {
                float t = s / (float)segments;
                Vector3 p = start + new Vector3(MathF.Sin(t * 3f + a) * 0.25f, -length * t, MathF.Cos(t * 2f + a) * 0.25f);
                DrawCylinderEx(prev, p, 0.035f, 0.03f, 4, VineColor);
                prev = p;
            }
            Ellipsoid(prev, new Vector3(0.18f, 0.25f, 0.18f), Leaf(rng), 4, 6);
        }
    }

    // ---------------------------------------------------------------- undergrowth

    public static void DrawBush(Vector3 pos, float radius, int seed)
    {
        var rng = new Random(seed);
        int clumps = 5 + rng.Next(4);
        for (int i = 0; i < clumps; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = Range(rng, 0f, radius * 0.6f);
            float r = radius * Range(rng, 0.45f, 0.75f);
            Vector3 p = pos + new Vector3(MathF.Cos(a) * d, r * 0.55f + Range(rng, 0f, radius * 0.3f), MathF.Sin(a) * d);
            Ellipsoid(p, new Vector3(r, r * 0.75f, r), Leaf(rng), 5, 8);
        }
    }

    /// <summary>Big broad leaves fanning out from the ground (banana / elephant-ear style).</summary>
    public static void DrawFern(Vector3 pos, float leafLength, int leaves, int seed)
    {
        var rng = new Random(seed);
        leaves = Math.Max(leaves, 3);
        for (int i = 0; i < leaves; i++)
        {
            float yaw = i * 360f / leaves + Range(rng, -15f, 15f);
            float tilt = Range(rng, 15f, 45f);
            float length = leafLength * Range(rng, 0.7f, 1.1f);

            Rlgl.PushMatrix();
            Rlgl.Translatef(pos.X, pos.Y + 0.05f, pos.Z);
            Rlgl.Rotatef(yaw, 0f, 1f, 0f);
            Rlgl.Rotatef(-tilt, 1f, 0f, 0f);
            Ellipsoid(new Vector3(0f, 0f, length * 0.5f), new Vector3(length * 0.17f, 0.02f, length * 0.5f), Leaf(rng), 4, 8);
            Rlgl.PopMatrix();
        }
    }

    public static void DrawGrass(Vector3 pos, float radius, int blades, int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < blades; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = MathF.Sqrt(rng.NextSingle()) * radius;
            Vector3 root = pos + new Vector3(MathF.Cos(a) * d, 0.01f, MathF.Sin(a) * d);
            float lean = Range(rng, 0f, MathF.Tau);
            float h = Range(rng, 0.25f, 0.7f);
            Vector3 tip = root + new Vector3(MathF.Cos(lean) * h * 0.35f, h, MathF.Sin(lean) * h * 0.35f);
            Vector3 side = new Vector3(-MathF.Sin(lean), 0f, MathF.Cos(lean)) * 0.03f;
            Color c = Leaf(rng);
            // Both windings so blades show from either side.
            DrawTriangle3D(root - side, root + side, tip, c);
            DrawTriangle3D(root + side, root - side, tip, c);
        }
    }

    /// <summary>
    /// A soft beam of sunlight through the canopy. Additive and see-through, and it doesn't write depth,
    /// so it never hides anything behind it.
    /// </summary>
    public static void DrawLightShaft(Vector3 top, Vector3 bottom, float radius, Color color, float time = 0f)
    {
        Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Additive);
        DrawCylinderEx(top, bottom, radius * 0.6f, radius, 16, color);
        DrawCylinderEx(top, bottom, radius * 0.35f, radius * 0.6f, 16, color);

        // Dust drifting slowly through the beam.
        var rng = new Random(SeedFrom(top));
        var dust = new Color((byte)255, (byte)235, (byte)190, (byte)150);
        for (int i = 0; i < 14; i++)
        {
            float phase = rng.NextSingle();
            float speed = Range(rng, 0.015f, 0.04f);
            float t = (phase + time * speed) % 1f;                       // 0 = top, 1 = bottom
            float angle = Range(rng, 0f, MathF.Tau) + time * Range(rng, -0.3f, 0.3f);
            float r = radius * MathF.Sqrt(rng.NextSingle()) * (0.6f + 0.4f * t) * 0.8f;
            Vector3 p = Vector3.Lerp(top, bottom, t) + new Vector3(MathF.Cos(angle) * r, MathF.Sin(time * 0.7f + i) * 0.15f, MathF.Sin(angle) * r);
            DrawSphereEx(p, 0.025f, 3, 4, dust);
        }

        EndBlendMode();
        Rlgl.EnableDepthMask();
    }

    // ---------------------------------------------------------------- ground detail

    static readonly Color[] LeafLitter =
    {
        new((byte)90, (byte)74, (byte)46, (byte)255),
        new((byte)107, (byte)90, (byte)53, (byte)255),
        new((byte)78, (byte)90, (byte)44, (byte)255),
        new((byte)63, (byte)74, (byte)36, (byte)255),
        new((byte)119, (byte)100, (byte)54, (byte)255),
    };

    /// <summary>Fallen leaves and dead foliage lying flat on the ground.</summary>
    public static void DrawGroundCover(Vector3 pos, float radius, int count, int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = MathF.Sqrt(rng.NextSingle()) * radius;
            float r = Range(rng, 0.12f, 0.35f);
            Vector3 p = pos + new Vector3(MathF.Cos(a) * d, 0.006f + i * 0.0004f, MathF.Sin(a) * d);
            Color c = MathUtil.Shade(LeafLitter[rng.Next(LeafLitter.Length)], Range(rng, 0.85f, 1.1f));
            Ellipsoid(p, new Vector3(r, 0.004f, r * Range(rng, 0.45f, 0.8f)), c, 2, 7);
        }
    }

    /// <summary>Small stones half-buried in the ground.</summary>
    public static void DrawPebbles(Vector3 pos, float radius, int count, int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = MathF.Sqrt(rng.NextSingle()) * radius;
            float r = Range(rng, 0.06f, 0.28f);
            Vector3 p = pos + new Vector3(MathF.Cos(a) * d, r * 0.3f, MathF.Sin(a) * d);
            Color c = MathUtil.Shade(new Color((byte)128, (byte)122, (byte)106, (byte)255), Range(rng, 0.7f, 1.1f));
            Ellipsoid(p, new Vector3(r, r * Range(rng, 0.45f, 0.75f), r * Range(rng, 0.7f, 1.1f)), c, 4, 6);
        }
    }

    // ---------------------------------------------------------------- carvings

    /// <summary>
    /// A carved relief panel on a wall: a recessed slab covered in raised geometric glyphs
    /// (blocks, rings, bars), worn away in places. The thinnest axis of size is the wall's facing.
    /// </summary>
    public static void DrawGlyphs(Vector3 center, Vector3 size, Color stone, int seed)
    {
        var rng = new Random(seed);
        DrawCube(center, size.X, size.Y, size.Z, MathUtil.Shade(stone, 0.78f));

        // Panel axes: u across, v up (or across the floor), n = facing.
        int axis = size.X <= size.Y && size.X <= size.Z ? 0 : size.Z <= size.Y ? 2 : 1;
        Vector3 u = axis == 0 ? Vector3.UnitZ : Vector3.UnitX;
        Vector3 v = axis == 1 ? Vector3.UnitZ : Vector3.UnitY;
        float width = axis == 0 ? size.Z : size.X;
        float height = axis == 1 ? size.Z : size.Y;
        float depth = axis == 0 ? size.X : axis == 1 ? size.Y : size.Z;

        const float cell = 0.32f;
        int cols = Math.Max(1, (int)(width / cell));
        int rows = Math.Max(1, (int)(height / cell));
        float raise = depth + 0.06f;
        Color carved = MathUtil.Shade(stone, 1.1f);

        Vector3 Box(float sizeU, float sizeV)
            => axis == 0 ? new Vector3(raise, sizeV, sizeU)
             : axis == 1 ? new Vector3(sizeU, raise, sizeV)
             : new Vector3(sizeU, sizeV, raise);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                Vector3 p = center
                    + u * ((c + 0.5f) * width / cols - width * 0.5f)
                    + v * ((r + 0.5f) * height / rows - height * 0.5f);
                Color col = MathUtil.Shade(carved, Range(rng, 0.9f, 1.08f));
                float s = cell * 0.7f;
                switch (rng.Next(6))
                {
                    case 0: // block
                        DrawCube(p, Box(s, s).X, Box(s, s).Y, Box(s, s).Z, col);
                        break;
                    case 1: // ring of four studs
                        foreach (var o in new[] { u, -u, v, -v })
                        {
                            Vector3 q = p + o * s * 0.32f;
                            Vector3 b = Box(s * 0.26f, s * 0.26f);
                            DrawCube(q, b.X, b.Y, b.Z, col);
                        }
                        break;
                    case 2: // horizontal bar
                    {
                        Vector3 b = Box(s, s * 0.28f);
                        DrawCube(p, b.X, b.Y, b.Z, col);
                        break;
                    }
                    case 3: // vertical bar
                    {
                        Vector3 b = Box(s * 0.28f, s);
                        DrawCube(p, b.X, b.Y, b.Z, col);
                        break;
                    }
                    case 4: // step motif
                    {
                        Vector3 b1 = Box(s, s * 0.3f);
                        Vector3 b2 = Box(s * 0.5f, s * 0.3f);
                        DrawCube(p - v * s * 0.2f, b1.X, b1.Y, b1.Z, col);
                        DrawCube(p + v * s * 0.15f - u * s * 0.25f, b2.X, b2.Y, b2.Z, col);
                        break;
                    }
                    default: // worn away
                        break;
                }
            }
        }

        // A border frame around the panel.
        Vector3 top = Box(width, 0.07f), side = Box(0.07f, height);
        DrawCube(center + v * (height * 0.5f), top.X, top.Y, top.Z, carved);
        DrawCube(center - v * (height * 0.5f), top.X, top.Y, top.Z, carved);
        DrawCube(center + u * (width * 0.5f), side.X, side.Y, side.Z, carved);
        DrawCube(center - u * (width * 0.5f), side.X, side.Y, side.Z, carved);
    }

    // ---------------------------------------------------------------- moving water

    /// <summary>
    /// Pale streaks sliding along a stream's surface (toward +x), so the water reads as flowing.
    /// center = middle of the surface; size.X = length, size.Z = width. Draw in the transparent pass.
    /// </summary>
    public static void DrawFlow(Vector3 center, Vector3 size, float time)
    {
        var rng = new Random(SeedFrom(center));
        int lanes = Math.Max(3, (int)(size.Z / 0.35f));
        Rlgl.DisableDepthMask();
        for (int i = 0; i < lanes; i++)
        {
            float z = center.Z - size.Z * 0.5f + (i + 0.5f) * size.Z / lanes + Range(rng, -0.1f, 0.1f);
            float speed = Range(rng, 1.2f, 2.2f);
            int streaks = Math.Max(2, (int)(size.X / 4f));
            for (int k = 0; k < streaks; k++)
            {
                float length = Range(rng, 0.6f, 1.6f);
                float x = (rng.NextSingle() * size.X + time * speed) % size.X;
                float wobble = MathF.Sin(time * 2f + i + k) * 0.03f;
                var color = new Color((byte)225, (byte)238, (byte)235, (byte)(50 + rng.Next(40)));
                DrawCube(new Vector3(center.X - size.X * 0.5f + x, center.Y + wobble, z), length, 0.01f, 0.06f, color);
            }
        }
        Rlgl.EnableDepthMask();
    }
}
