using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// What a blast leaves on walls, floors and ceilings (F3 Lighting "Decals: soot, chips, cracks", GameSettings.DecalLook):
/// the thin coloured boxes build_city.py lays on the surfaces for soot, pockmarks and cracks (Crumbling's "After"
/// pieces) drawn as soft decals instead: a blotchy stain, a chipped hole, a jagged crack, each multiplied into the
/// lit surface under it, so the light and the wall's own texture show through. Off: the boxes as before.
/// </summary>
public static class Decals
{
    public enum Kind { Soot, Chip, Crack, Rim }

    public static bool On => DevTools.Decals && GameSettings.DecalLook > 0f && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests);

    // build_city.py's colours for them (north_blast and flat_blast's SOOT, the pockmarks, their pale rims, the cracks)
    static readonly HashSet<uint> SootColours = new() { 0x4A4038, 0x62574B, 0x7D7162, 0x5C5248, 0x766B5E, 0x918678 };
    const uint ChipColour = 0x3A3530, RimColour = 0x8A8276, CrackColour = 0x2E2A26;

    /// <summary>A thin box that is a mark on a surface, and which kind; null for anything else (a real block).</summary>
    public static Kind? Of(Collider c)
    {
        if (!string.IsNullOrEmpty(c.Model)) return null;   // (solid or not: drawing only, its collider stays as it is)
        Vector3 s = c.Bounds.Size;
        float thin = MathF.Min(s.X, MathF.Min(s.Y, s.Z));
        if (thin > 0.05f) return null;
        uint rgb = (uint)(c.Color.R << 16 | c.Color.G << 8 | c.Color.B);
        return SootColours.Contains(rgb) ? Kind.Soot : rgb == ChipColour ? Kind.Chip : rgb == CrackColour ? Kind.Crack : rgb == RimColour ? Kind.Rim : null;
    }

    static Texture2D soot, chip, crack;

    static Texture2D Tex(Kind k)
    {
        if (soot.Id == 0) { soot = Make(SootMask); chip = Make(ChipMask); crack = Make(CrackMask); }
        return k == Kind.Chip ? chip : k == Kind.Crack ? crack : soot;
    }

    /// <summary>The masks made now (GameScene.PreloadAssets): on first use they froze the frame a blast hit on.</summary>
    public static void Preload() => Tex(Kind.Soot);

    /// <summary>A mask as a texture, premultiplied (rgb = alpha), for the multiply blend.</summary>
    static Texture2D Make(Func<float, float, float> mask)
    {
        const int N = 128;
        var img = GenImageColor(N, N, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                byte a = (byte)Math.Clamp(mask((x + 0.5f) / N, (y + 0.5f) / N) * 255f, 0f, 255f);
                ImageDrawPixel(ref img, x, y, new Color(a, a, a, a));
            }
        var t = LoadTextureFromImage(img);
        UnloadImage(img);
        GenTextureMipmaps(ref t);
        SetTextureFilter(t, TextureFilter.Trilinear);
        SetTextureWrap(t, TextureWrap.Clamp);
        return t;
    }

    static float Fbm(float x, float y, int seed)
    {
        float n = 0f, amp = 0.5f, f = 1f;
        for (int o = 0; o < 5; o++, amp *= 0.5f, f *= 2.03f) n += amp * Noise(x * f + seed * 3.7f + o * 11.1f, y * f - seed * 1.9f);
        return n;
    }

    static float Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }

    static float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }

    // Soot: a stain thick in the middle, ragged and streaky toward its edge, with flecks.
    static float SootMask(float u, float v)
    {
        float dx = u * 2f - 1f, dy = v * 2f - 1f, r = MathF.Sqrt(dx * dx + dy * dy);
        float n = Fbm(u * 5f, v * 5f, 1);
        float body = 1f - Smooth(0.1f + 0.45f * n, 1f, r);   // (a long soft falloff: overlapping stains blend, not pool)
        float fleck = Smooth(0.74f, 0.8f, Fbm(u * 22f, v * 22f, 7)) * (1f - Smooth(0.5f, 0.9f, r));
        return MathF.Min(1f, body * (0.5f + 0.25f * Fbm(u * 14f, v * 14f, 3)) + fleck * 0.3f);
    }

    // A chip knocked out of the stone: a dark irregular pit, a softer shadowed ring round it.
    static float ChipMask(float u, float v)
    {
        float dx = u * 2f - 1f, dy = v * 2f - 1f, r = MathF.Sqrt(dx * dx + dy * dy) * (0.8f + 0.5f * Fbm(u * 4f, v * 4f, 5));
        return (1f - Smooth(0.35f, 0.5f, r)) * 0.95f + (1f - Smooth(0.5f, 0.95f, r)) * 0.3f;
    }

    // A crack along u: a jagged dark line wandering about the middle, thinning to its ends, with a short branch.
    static float CrackMask(float u, float v)
    {
        float c = 0.5f + (Fbm(u * 3f, 0.3f, 9) - 0.5f) * 0.5f + (Noise(u * 40f, 4.2f) - 0.5f) * 0.04f;
        float w = 0.08f * (1f - Smooth(0.75f, 1f, MathF.Abs(u * 2f - 1f)));
        float line = 1f - Smooth(w * 0.4f, w, MathF.Abs(v - c));
        float bc = c + (u - 0.55f) * 0.9f;   // a branch off it from the middle
        float branch = u > 0.55f && u < 0.8f ? (1f - Smooth(0.006f, 0.016f, MathF.Abs(v - bc))) * (1f - Smooth(0.6f, 0.8f, u)) : 0f;
        return MathF.Min(1f, line + branch * 0.8f);
    }

    static readonly Kind[] Drawn = { Kind.Soot, Kind.Chip, Kind.Crack };
    static readonly float[] Sides = { -1f, 1f };
    readonly record struct Mark(Collider C, Kind K);
    static readonly List<Mark> queued = new();

    static readonly List<(Aabb Box, Color Color)> skirts = new();

    /// <summary>Crumbling: the dust and shade on the floor round a heap of rubble (soft, wider than it, its colour darkened).</summary>
    public static void QueueSkirt(Aabb heap, Color color) => skirts.Add((heap, color));

    /// <summary>Crumbling: this mark is drawn by the decal pass (Flush), not as its box.</summary>
    public static void Queue(Collider c, Kind k) { if (k != Kind.Rim) queued.Add(new Mark(c, k)); }

    /// <summary>Every queued mark, multiplied into what's already drawn under it. Call with the world shader off.</summary>
    public static void Flush()
    {
        if (queued.Count == 0 && skirts.Count == 0) return;
        float strength = Math.Clamp(GameSettings.DecalLook, 0f, 1f);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();
        BeginBlendMode(BlendMode.Multiplied);   // dst * src + dst * (1 - src alpha): the mask's premultiplied, so its edge leaves dst alone
        foreach (var k in Drawn)
        {
            Rlgl.SetTexture(Tex(k).Id);
            Rlgl.Begin(DrawMode.Quads);
            foreach (var m in queued) if (m.K == k) Quad(m.C, k, strength);
            Rlgl.End();
            Rlgl.DrawRenderBatchActive();
        }
        if (skirts.Count > 0)
        {
            Rlgl.SetTexture(Tex(Kind.Soot).Id);
            Rlgl.Begin(DrawMode.Quads);
            foreach (var (box, col) in skirts) Skirt(box, col, strength);
            Rlgl.End();
            Rlgl.DrawRenderBatchActive();
            skirts.Clear();
        }
        Rlgl.SetTexture(0);
        EndBlendMode();
        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
        queued.Clear();
    }

    static void Skirt(Aabb box, Color col, float strength)
    {
        Vector3 mid = box.Center, s = box.Size;
        float wa = s.X * 0.8f + 0.08f, wb = s.Z * 0.8f + 0.08f, y = box.Min.Y + 0.004f;   // (just over the floor it lies on)
        float turn = NatureRenderer.SeedFrom(mid) % 628 / 100f, cs = MathF.Cos(turn), sn = MathF.Sin(turn);
        // the heap's own colour, darker: its dust and the shade where it meets the floor, not a black hole
        byte Ch(byte v) => (byte)(255 - (255 - v * 0.85f) * strength * 0.55f);   // (0.55 / 0.85 drew black halos round every heap)
        Rlgl.Color4ub(Ch(col.R), Ch(col.G), Ch(col.B), (byte)255);
        for (int i = 0; i < 4; i++)
        {
            float u = i is 0 or 3 ? -1f : 1f, v = i < 2 ? -1f : 1f;
            Rlgl.TexCoord2f((u * cs - v * sn) * 0.5f + 0.5f, (u * sn + v * cs) * 0.5f + 0.5f);
            Rlgl.Vertex3f(mid.X + u * wa, y, mid.Z + v * wb);
        }
    }

    static int Closest(Vector3 s, float to)
    {
        float dx = MathF.Abs(s.X - to), dy = MathF.Abs(s.Y - to), dz = MathF.Abs(s.Z - to);
        return dx <= dy && dx <= dz ? 0 : dy <= dz ? 1 : 2;
    }

    static void Quad(Collider c, Kind k, float strength)
    {
        Vector3 lo = c.Bounds.Min, hi = c.Bounds.Max, s = hi - lo;
        // the surface's normal: the thin side (a crack's: the one standing 4.5 cm proud, its width can be thinner)
        int axis = k == Kind.Crack ? Closest(s, 0.045f) : s.X <= s.Y && s.X <= s.Z ? 0 : s.Y <= s.Z ? 1 : 2;
        Vector3 n = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 a = axis == 0 ? Vector3.UnitZ : Vector3.UnitX, b = axis == 1 ? Vector3.UnitZ : Vector3.UnitY;
        float la = Vector3.Dot(s, a), lb = Vector3.Dot(s, b);
        if (k == Kind.Crack && lb > la) { (a, b) = (b, a); (la, lb) = (lb, la); }   // u along the crack
        Vector3 mid = (lo + hi) * 0.5f;
        float grow = k == Kind.Soot ? 2.1f : k == Kind.Chip ? 1.3f : 1.0f;   // soft edges: wider than the box
        float wa = la * 0.5f * grow, wb = (k == Kind.Crack ? MathF.Max(lb * 6f, 0.12f) : lb) * 0.5f * grow;
        // a turn of the stain in its plane, from where it is (the same every run), so the copies don't line up
        float turn = k == Kind.Crack ? 0f : NatureRenderer.SeedFrom(mid) % 628 / 100f;
        float cs = MathF.Cos(turn), sn = MathF.Sin(turn);
        // Its colour, eased toward white by strength (full soot is dark, not black: the light under it shows).
        byte Ch(byte v) => (byte)(255 - (255 - v) * strength);
        // soot greyed toward its own brightness: a warm box colour multiplied into a sunlit wall read as orange, not smoke
        byte grey = (byte)((c.Color.R + c.Color.G + c.Color.B) / 3);
        byte Mix(byte v) => k == Kind.Soot ? (byte)((v + grey * 3) / 4) : v;
        Color col = new(Ch(Mix(c.Color.R)), Ch(Mix(c.Color.G)), Ch(Mix(c.Color.B)), (byte)255);
        Rlgl.Color4ub(col.R, col.G, col.B, col.A);
        float half = Vector3.Dot(s, n) * 0.5f + 0.002f;
        foreach (float side in Sides)   // both faces: the one against the surface is hidden by it
        {
            Vector3 o = mid + n * (half * side);
            for (int i = 0; i < 4; i++)
            {
                float u = i is 0 or 3 ? -1f : 1f, v = i < 2 ? -1f : 1f;
                float tu = (u * cs - v * sn) * 0.5f + 0.5f, tv = (u * sn + v * cs) * 0.5f + 0.5f;
                if (k == Kind.Crack) { tu = u * 0.5f + 0.5f; tv = v * 0.5f + 0.5f; }
                Rlgl.TexCoord2f(tu, tv);
                Vector3 p = o + a * (u * wa) + b * (v * wb);
                Rlgl.Vertex3f(p.X, p.Y, p.Z);
            }
        }
    }
}
