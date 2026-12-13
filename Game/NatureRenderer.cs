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
    /// A box with a shade per side: the top and bottom its color, the X sides 0.88 of it, the Z sides 0.75.
    /// One cube with a color per face. (It used to be three cubes 2 mm apart, whose faces fought for the depth
    /// buffer far off: the big ground boxes flickered in stripes.)
    /// </summary>
    public static void ShadedBox(Aabb box, Color color, bool lit = false)
    {
        Vector3 a = box.Min, b = box.Max;
        // lit: no made-up darkening of the sides, the light alone shades it (a stretch of plastered wall, "wall" style:
        // it sat as a dark patch in the wall beside the kit's own, which the light alone shades)
        Color x = lit ? color : MathUtil.Shade(color, 0.88f), z = lit ? color : MathUtil.Shade(color, 0.75f);
        Rlgl.CheckRenderBatchLimit(36);
        Rlgl.Begin(DrawMode.Triangles);
        // Each face's corners go round anticlockwise seen from outside, as DrawCube's do (back faces are culled).
        Face(Vector3.UnitY, color, new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z));
        Face(-Vector3.UnitY, color, new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z));
        Face(Vector3.UnitX, x, new(b.X, a.Y, b.Z), new(b.X, a.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z));
        Face(-Vector3.UnitX, x, new(a.X, a.Y, a.Z), new(a.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(a.X, b.Y, a.Z));
        Face(Vector3.UnitZ, z, new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z));
        Face(-Vector3.UnitZ, z, new(b.X, a.Y, a.Z), new(a.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z));
        Rlgl.End();

        static void Face(Vector3 n, Color col, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            Rlgl.Color4ub(col.R, col.G, col.B, col.A);
            Rlgl.Normal3f(n.X, n.Y, n.Z);
            V(p0); V(p1); V(p2); V(p0); V(p2); V(p3);   // no array: this runs for every box, every frame
            static void V(Vector3 p) => Rlgl.Vertex3f(p.X, p.Y, p.Z);
        }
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
        // Moss grows in soft patches over the top, with bare stone showing between them.
        int patches = Math.Clamp((int)(size.X * size.Z / 2.2f) + 1, 1, 48);
        float maxR = MathF.Min(MathF.Min(size.X, size.Z) * 0.5f, 1.7f);
        for (int i = 0; i < patches; i++)
        {
            float r = Range(rng, 0.45f, 1f) * maxR;
            float m = r * 1.3f;
            float px = size.X > 2f * m ? Range(rng, min.X + m, max.X - m) : box.Center.X;
            float pz = size.Z > 2f * m ? Range(rng, min.Z + m, max.Z - m) : box.Center.Z;
            if (size.X <= 2f * m || size.Z <= 2f * m) r = MathF.Min(r, MathF.Min(size.X, size.Z) * 0.36f);
            DrawSoftPatch(new Vector3(px, max.Y + 0.008f + i * 0.0006f, pz), r, MathUtil.Shade(moss, Range(rng, 0.82f, 1.04f)), rng.Next());
        }
        int streaks = Math.Clamp((int)((size.X + size.Z) * 0.6f), 2, 40);
        for (int i = 0; i < streaks; i++)
        {
            float length = Range(rng, 0.3f, MathF.Min(2f, size.Y * 0.8f));
            float width = Range(rng, 0.3f, 1.2f);
            Color c = MathUtil.Shade(moss, Range(rng, 0.8f, 1.1f));
            int side = rng.Next(4);
            float along = side < 2 ? Range(rng, min.X, max.X) : Range(rng, min.Z, max.Z);
            // A drip, not a sticker: full width at the top, narrowing and fading into the stone as it runs down.
            const int Steps = 4;
            for (int k = 0; k < Steps; k++)
            {
                float seg = length / Steps, w = width * (1f - k * 0.22f);
                float y = max.Y - seg * (k + 0.5f);
                Color ck = MathUtil.LerpColor(c, stone, 0.15f + k * 0.2f);
                switch (side)
                {
                    case 0: DrawCube(new Vector3(along, y, max.Z + 0.012f), w, seg, 0.02f, ck); break;
                    case 1: DrawCube(new Vector3(along, y, min.Z - 0.012f), w, seg, 0.02f, ck); break;
                    case 2: DrawCube(new Vector3(max.X + 0.012f, y, along), 0.02f, seg, w, ck); break;
                    default: DrawCube(new Vector3(min.X - 0.012f, y, along), 0.02f, seg, w, ck); break;
                }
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
        Rlgl.DisableBackfaceCulling();

        // The sheet: a strip that leaves the lip, arcs outward and then falls straight, drawn with a shader of
        // fast streaky water (clear and glassy at the lip, white and aerated lower down, thin at the edges).
        // shortcut: it arcs toward +x (or +z when it runs along x), the open side in the jungle; add a facing if a level needs the other way.
        Vector3 across = alongZ ? Vector3.UnitZ : Vector3.UnitX, outward = alongZ ? Vector3.UnitX : Vector3.UnitZ;
        Vector3 lip = top - outward * (thick * 0.5f);
        var shader = WaterfallShader();
        SetShaderValue(shader, waterfallTimeLoc, time, ShaderUniformDataType.Float);
        BeginShaderMode(shader);
        const int Rows = 18;
        Rlgl.Begin(DrawMode.Quads);
        for (int r = 0; r < Rows; r++)
        {
            float v0 = r / (float)Rows, v1 = (r + 1) / (float)Rows;
            Vector3 a0 = Fall(lip, outward, size.Y, v0), a1 = Fall(lip, outward, size.Y, v1);
            Vector3 h = across * (width * 0.5f);
            Rlgl.Color4ub(255, 255, 255, 255);
            Rlgl.TexCoord2f(0f, v0); Rlgl.Vertex3f(a0.X - h.X, a0.Y, a0.Z - h.Z);
            Rlgl.TexCoord2f(0f, v1); Rlgl.Vertex3f(a1.X - h.X, a1.Y, a1.Z - h.Z);
            Rlgl.TexCoord2f(1f, v1); Rlgl.Vertex3f(a1.X + h.X, a1.Y, a1.Z + h.Z);
            Rlgl.TexCoord2f(1f, v0); Rlgl.Vertex3f(a0.X + h.X, a0.Y, a0.Z + h.Z);
        }
        Rlgl.End();
        EndShaderMode();
        Rlgl.EnableBackfaceCulling();

        // Where it lands: churning foam in two rows, and mist puffs that rise, swell and fade.
        Vector3 foot = Fall(lip, outward, size.Y, 1f);
        for (int i = 0; i < 12; i++)
        {
            float t = -width * 0.5f + (i + 0.5f) * width / 12f;
            float pulse = 0.8f + 0.2f * MathF.Sin(time * 5f + i * 1.9f);
            Vector3 p = foot + across * t + outward * (0.3f + 0.5f * (i % 2)) + new Vector3(0f, 0.12f, 0f);
            Ellipsoid(p, new Vector3(0.55f, 0.28f, 0.55f) * pulse, new Color((byte)240, (byte)246, (byte)248, (byte)120), 5, 8);
        }
        for (int i = 0; i < 9; i++)
        {
            float phase = (time * 0.35f + i * 0.111f) % 1f;                 // each puff: born at the foam, rises 3 m, fades
            float t = -width * 0.5f + ((i * 0.618f) % 1f) * width;
            Vector3 p = foot + across * t + outward * (0.8f + phase * 1.5f) + new Vector3(0f, 0.3f + phase * 3f, 0f);
            float rad = 0.6f + phase * 1.6f;
            Ellipsoid(p, new Vector3(rad, rad * 0.8f, rad), new Color((byte)232, (byte)238, (byte)240, (byte)(42 * (1f - phase))), 5, 8);
        }

        Rlgl.EnableDepthMask();
    }

    /// <summary>The waterfall's path: off the lip it arcs outward (about 0.9 m), then falls straight. v 0 = lip, 1 = foot.</summary>
    static Vector3 Fall(Vector3 lip, Vector3 outward, float height, float v)
        => lip + outward * (0.9f * (1f - MathF.Pow(1f - MathF.Min(v * 4f, 1f), 2f))) - new Vector3(0f, height * v, 0f);

    static string WaterfallFs => @"#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
uniform float time;
out vec4 finalColor;
float hash(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vnoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) { float v = 0.0, a = 0.5; for (int k = 0; k < 4; k++) { v += a * vnoise(p); p = p * 2.07 + 11.3; a *= 0.5; } return v; }
void main()
{
    float u = fragTexCoord.x, v = fragTexCoord.y;
    float s1 = fbm(vec2(u * 16.0, v * 1.4 - time * 1.7));            // long streaks, falling fast
    float s2 = fbm(vec2(u * 38.0, v * 3.0 - time * 2.6));            // fine ones, faster
    float water = smoothstep(0.3, 0.75, s1 * 0.65 + s2 * 0.35);
    float aer = smoothstep(0.03, 0.55, v);                            // clear and glassy at the lip, white lower down
    float edge = smoothstep(0.0, 0.14, u) * smoothstep(1.0, 0.86, u);
    vec3 col = mix(vec3(0.42, 0.55, 0.56), vec3(0.88, 0.92, 0.93), clamp(water * aer + 0.2 * aer, 0.0, 1.0));
    float a = (0.3 + 0.6 * water) * mix(0.55, 1.0, aer) * edge;
    finalColor = vec4(col * 0.8, clamp(a, 0.0, 0.92));
}";

    static Shader? waterfallShader;
    static int waterfallTimeLoc;
    static Shader WaterfallShader()
    {
        if (waterfallShader is Shader s) return s;
        s = ShaderCheck.Load("NatureRenderer waterfall", null, WaterfallFs);
        waterfallTimeLoc = GetShaderLocation(s, "time");
        waterfallShader = s;
        return s;
    }

    /// <summary>The live window, after a code update: the waterfall shader builds again from its GLSL on next use.</summary>
    internal static void ReloadShaders()
    {
        if (waterfallShader is Shader s) UnloadShader(s);
        waterfallShader = null;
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
    /// A sunbeam through the canopy: nested soft shells (bright core, faint edge) that fade in below the
    /// leaves and thin out toward the ground, a warm pool of light where it lands, slow "breathing" as
    /// the leaves overhead move, and dust motes glinting as they drift through it.
    /// </summary>
    public static void DrawLightShaft(Vector3 top, Vector3 bottom, float radius, Color color, float time = 0f)
    {
        Vector3 axis = bottom - top;
        float length = axis.Length();
        if (length < 0.01f) return;
        Vector3 dir = axis / length;
        Vector3 u = Vector3.Normalize(Vector3.Cross(dir, MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        Vector3 v = Vector3.Cross(dir, u);
        int seed = SeedFrom(top);
        float phase = (seed & 1023) / 1023f * MathF.Tau;
        float breathe = 0.82f + 0.18f * MathF.Sin(time * 0.7f + phase) * MathF.Sin(time * 0.31f + phase * 2f);

        Rlgl.DrawRenderBatchActive(); // whatever is queued keeps its own depth and culling
        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();
        BeginBlendMode(BlendMode.Additive);

        ReadOnlySpan<float> rings = stackalloc float[] { 0f, 0.07f, 0.2f, 0.42f, 0.7f, 1f };
        ReadOnlySpan<float> shellSize = stackalloc float[] { 1f, 0.76f, 0.52f, 0.3f };
        ReadOnlySpan<float> shellAlpha = stackalloc float[] { 0.16f, 0.22f, 0.28f, 0.34f };
        const int Sides = 20;
        for (int s = 0; s < shellSize.Length; s++)
        {
            Rlgl.CheckRenderBatchLimit(Sides * 6 * (rings.Length - 1));
            Rlgl.Begin(DrawMode.Triangles);
            for (int k = 0; k < rings.Length - 1; k++)
            {
                float t0 = rings[k], t1 = rings[k + 1];
                float r0 = radius * (0.6f + 0.4f * t0) * shellSize[s], r1 = radius * (0.6f + 0.4f * t1) * shellSize[s];
                byte a0 = BeamAlpha(color.A * shellAlpha[s] * breathe, t0), a1 = BeamAlpha(color.A * shellAlpha[s] * breathe, t1);
                Vector3 c0 = top + axis * t0, c1 = top + axis * t1;
                for (int i = 0; i < Sides; i++)
                {
                    float g0 = i / (float)Sides * MathF.Tau, g1 = (i + 1) / (float)Sides * MathF.Tau;
                    Vector3 d0 = u * MathF.Cos(g0) + v * MathF.Sin(g0), d1 = u * MathF.Cos(g1) + v * MathF.Sin(g1);
                    Vertex(c0 + d0 * r0, color, a0); Vertex(c1 + d0 * r1, color, a1); Vertex(c1 + d1 * r1, color, a1);
                    Vertex(c0 + d0 * r0, color, a0); Vertex(c1 + d1 * r1, color, a1); Vertex(c0 + d1 * r0, color, a0);
                }
            }
            Rlgl.End();
        }

        // Where it lands: a soft warm pool on the ground.
        DrawGlowDisc(bottom + new Vector3(0f, 0.03f, 0f), radius * 1.25f, color, (byte)Math.Min(255f, color.A * 2.4f * breathe));

        // Dust drifting slowly down through the beam, catching the light now and then.
        var rng = new Random(seed);
        for (int i = 0; i < 26; i++)
        {
            float start = rng.NextSingle();
            float speed = Range(rng, 0.012f, 0.035f);
            float t = (start + time * speed) % 1f;                       // 0 = top, 1 = bottom
            float angle = Range(rng, 0f, MathF.Tau) + time * Range(rng, -0.3f, 0.3f);
            float r = radius * MathF.Sqrt(rng.NextSingle()) * (0.6f + 0.4f * t) * 0.75f;
            float glint = 0.35f + 0.65f * MathF.Max(0f, MathF.Sin(time * Range(rng, 1.5f, 3.5f) + i * 1.7f));
            float fade = MathF.Min(1f, t * 6f) * MathF.Min(1f, (1f - t) * 5f);
            Vector3 p = top + axis * t + u * (MathF.Cos(angle) * r) + v * (MathF.Sin(angle) * r)
                        + new Vector3(0f, MathF.Sin(time * 0.7f + i) * 0.12f, 0f);
            DrawSphereEx(p, Range(rng, 0.018f, 0.032f), 3, 4, new Color((byte)255, (byte)238, (byte)200, (byte)(190 * glint * fade)));
        }

        EndBlendMode();
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
    }

    /// <summary>The beam's brightness along its length: fades in under the leaves, thins toward the ground.</summary>
    static byte BeamAlpha(float a, float t)
    {
        float fadeIn = Math.Clamp(t / 0.2f, 0f, 1f);
        fadeIn = fadeIn * fadeIn * (3f - 2f * fadeIn);
        return (byte)Math.Clamp(a * fadeIn * MathF.Pow(1f - t, 1.3f), 0f, 255f);   // gone by the ground: no hard wedge where it meets it
    }

    static void Vertex(Vector3 p, Color c, byte a)
    {
        Rlgl.Color4ub(c.R, c.G, c.B, a);
        Rlgl.Vertex3f(p.X, p.Y, p.Z);
    }

    /// <summary>A flat disc glowing in the middle and fading to nothing at the edge (blend mode is the caller's).</summary>
    public static void DrawGlowDisc(Vector3 center, float radius, Color color, byte alpha)
    {
        const int Sides = 24;
        Rlgl.CheckRenderBatchLimit(Sides * 6);
        Rlgl.Begin(DrawMode.Triangles);
        for (int i = 0; i < Sides; i++)
        {
            float g0 = i / (float)Sides * MathF.Tau, g1 = (i + 1) / (float)Sides * MathF.Tau;
            Vector3 e0 = new(MathF.Cos(g0), 0f, MathF.Sin(g0)), e1 = new(MathF.Cos(g1), 0f, MathF.Sin(g1));
            Vertex(center, color, alpha);
            Vertex(center + e1 * radius * 0.45f, color, (byte)(alpha * 0.7f));
            Vertex(center + e0 * radius * 0.45f, color, (byte)(alpha * 0.7f));
            Vertex(center + e0 * radius * 0.45f, color, (byte)(alpha * 0.7f));
            Vertex(center + e1 * radius * 0.45f, color, (byte)(alpha * 0.7f));
            Vertex(center + e1 * radius, color, 0);
            Vertex(center + e0 * radius * 0.45f, color, (byte)(alpha * 0.7f));
            Vertex(center + e1 * radius, color, 0);
            Vertex(center + e0 * radius, color, 0);
        }
        Rlgl.End();
    }

    /// <summary>
    /// A patch lying flat on the ground (a path, a wet patch, foam) with a soft, uneven edge, so patches
    /// laid in a row blend into one winding path instead of a string of discs.
    /// </summary>
    public static void DrawSoftPatch(Vector3 center, float radius, Color color, int seed)
    {
        var rng = new Random(seed);
        float p1 = Range(rng, 0f, MathF.Tau), p2 = Range(rng, 0f, MathF.Tau), p3 = Range(rng, 0f, MathF.Tau);
        float Edge(float a) => 1f + 0.12f * MathF.Sin(3f * a + p1) + 0.07f * MathF.Sin(5f * a + p2) + 0.05f * MathF.Sin(9f * a + p3);
        const int Sides = 28;
        byte a = color.A;
        Rlgl.DisableBackfaceCulling();
        Rlgl.CheckRenderBatchLimit(Sides * 9);
        Rlgl.Begin(DrawMode.Triangles);
        for (int i = 0; i < Sides; i++)
        {
            float g0 = i / (float)Sides * MathF.Tau, g1 = (i + 1) / (float)Sides * MathF.Tau;
            float e0 = Edge(g0), e1 = Edge(g1);
            Vector3 d0 = new(MathF.Cos(g0), 0f, MathF.Sin(g0)), d1 = new(MathF.Cos(g1), 0f, MathF.Sin(g1));
            Vector3 i0 = center + d0 * (radius * 0.62f * e0), i1 = center + d1 * (radius * 0.62f * e1);
            Vector3 o0 = center + d0 * (radius * 1.12f * e0), o1 = center + d1 * (radius * 1.12f * e1);
            Vertex(center, color, a); Vertex(i0, color, a); Vertex(i1, color, a);
            Vertex(i0, color, a); Vertex(o0, color, 0); Vertex(o1, color, 0);
            Vertex(i0, color, a); Vertex(o1, color, 0); Vertex(i1, color, a);
        }
        Rlgl.End();
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>
    /// One leaf: a pointed oval from its stalk at `at` out along `dir`, rolled by `roll`, the two halves a
    /// shade apart so the midrib shows. Double-sided: turn backface culling off around a batch of these.
    /// </summary>
    public static void DrawLeaf(Vector3 at, Vector3 dir, float size, float roll, Color color)
    {
        Vector3 side = Vector3.Cross(dir, Vector3.UnitY);
        if (side.LengthSquared() < 1e-4f) side = Vector3.UnitX;
        side = Vector3.Normalize(side);
        Vector3 up = Vector3.Cross(side, dir);
        Vector3 w = Vector3.Normalize(side * MathF.Cos(roll * 0.5f) + up * MathF.Sin(roll * 0.5f) * 0.5f) * (size * 0.42f);
        Vector3 tip = at + dir * (size * 2f);
        Vector3 mid = at + dir * (size * 0.8f) - up * (size * 0.12f); // a little droop
        DrawTriangle3D(at, mid + w, tip, color);
        DrawTriangle3D(at, tip, mid - w, MathUtil.Shade(color, 0.82f));
    }

    // ---------------------------------------------------------------- ground detail

    static readonly Color[] LeafLitter =
    {
        new((byte)88, (byte)74, (byte)46, (byte)255),
        new((byte)104, (byte)88, (byte)54, (byte)255),
        new((byte)76, (byte)84, (byte)44, (byte)255),
        new((byte)62, (byte)70, (byte)38, (byte)255),
        new((byte)112, (byte)94, (byte)58, (byte)255),
        new((byte)70, (byte)58, (byte)38, (byte)255),
    };

    /// <summary>Fallen leaves lying on the ground: pointed, every which way, some overlapping, browns and dull greens.</summary>
    public static void DrawGroundCover(Vector3 pos, float radius, int count, int seed)
    {
        var rng = new Random(seed);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        for (int i = 0; i < count; i++)
        {
            float a = Range(rng, 0f, MathF.Tau);
            float d = MathF.Sqrt(rng.NextSingle()) * radius;
            float len = Range(rng, 0.08f, 0.17f);
            float turn = Range(rng, 0f, MathF.Tau);
            Vector3 p = pos + new Vector3(MathF.Cos(a) * d, 0.006f + i * 0.0004f, MathF.Sin(a) * d);
            Color c = MathUtil.Shade(LeafLitter[rng.Next(LeafLitter.Length)], Range(rng, 0.8f, 1.08f));
            FlatLeaf(p, new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)), len, Range(rng, 0.35f, 0.5f), Range(rng, 0f, 0.05f), c);
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>A leaf lying flat: pointed at both ends, widest a third of the way along, the tip curling up a little.</summary>
    static void FlatLeaf(Vector3 center, Vector3 along, float length, float width, float curl, Color c)
    {
        Vector3 side = new(-along.Z, 0f, along.X);
        Vector3 back = center - along * length, tip = center + along * length + new Vector3(0f, curl, 0f);
        Vector3 l1 = center - along * (length * 0.3f) + side * (length * width), r1 = center - along * (length * 0.3f) - side * (length * width);
        Vector3 l2 = center + along * (length * 0.45f) + side * (length * width * 0.7f) + new Vector3(0f, curl * 0.3f, 0f);
        Vector3 r2 = center + along * (length * 0.45f) - side * (length * width * 0.7f) + new Vector3(0f, curl * 0.3f, 0f);
        Color dark = MathUtil.Shade(c, 0.86f);
        DrawTriangle3D(back, l1, center, c);
        DrawTriangle3D(center, l1, l2, c);
        DrawTriangle3D(center, l2, tip, c);
        DrawTriangle3D(back, center, r1, dark);
        DrawTriangle3D(center, r2, r1, dark);
        DrawTriangle3D(center, tip, r2, dark);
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
            Ellipsoid(p, new Vector3(r, r * Range(rng, 0.45f, 0.75f), r * Range(rng, 0.7f, 1.1f)), c, 5, 9);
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
                var color = new Color((byte)200, (byte)215, (byte)210, (byte)(14 + rng.Next(18)));   // faint: on dark water brighter ones read as dashed lines
                DrawCube(new Vector3(center.X - size.X * 0.5f + x, center.Y + wobble, z), length, 0.01f, 0.06f, color);
            }
        }
        Rlgl.EnableDepthMask();
    }
}
