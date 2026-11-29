using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Climbable things grow stone lips: a ledge sticking out of the wall that the hands hold, with
/// the body hanging clear of the face (Uncharted-style). One along the top edge and, on tall
/// walls, another row every LipSpacing down the face, so one "Climb" wall is a ladder of hops.
/// A lip only goes where there's open air under it. Lips aren't solid: you can't bonk your head
/// on one or bump into it while walking. Grabbing and drawing are all a lip does.
/// </summary>
public static class LedgeLips
{
    public const string Style = "lip";
    static readonly Color Stone = new((byte)142, (byte)135, (byte)112, (byte)255);
    static readonly Vector3[] Faces = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ };

    /// <summary>Adds lips to every climbable level box in the world. Returns how many were made.</summary>
    public static int Add(PhysicsWorld world)
    {
        var solids = world.Colliders.Where(c => c.Solid).ToList();
        var walls = solids.Where(c => c.Climbable && c.Owner == null && c.Style != "tree"
                                      && (c.Visible || c.Tag == "map")           // not scenery's hidden boxes
                                      && c.Bounds.Size.Y >= GameSettings.LipHeight * 2f).ToList();
        var lips = new List<Collider>();
        foreach (var w in walls)
            for (int row = 0; row < 24; row++)
            {
                float top = w.Bounds.Max.Y - row * GameSettings.LipSpacing;
                if (top - GameSettings.LipHeight < w.Bounds.Min.Y) break;
                foreach (var n in Faces) AddRow(w, n, top, solids, lips);
            }
        foreach (var l in lips) world.Add(l);
        return lips.Count;
    }

    static void AddRow(Collider wall, Vector3 n, float top, List<Collider> solids, List<Collider> lips)
    {
        Aabb b = wall.Bounds;
        bool alongX = n.Z != 0f;   // a face looking along ±Z runs along X
        float from = alongX ? b.Min.X : b.Min.Z, to = alongX ? b.Max.X : b.Max.Z;
        if (to - from < GameSettings.LipMinLength) return;

        // Walk the face in short pieces; open pieces next to each other become one lip.
        int pieces = Math.Max(1, (int)MathF.Ceiling((to - from) / 0.5f));
        float step = (to - from) / pieces;
        int start = -1;
        for (int i = 0; i <= pieces; i++)
        {
            bool open = i < pieces && Open(wall, n, top, from + i * step, from + (i + 1) * step, solids);
            if (open) { if (start < 0) start = i; continue; }
            if (start < 0) continue;
            float a = from + start * step, z = from + i * step;
            if (z - a >= GameSettings.LipMinLength)
                lips.Add(new Collider
                {
                    Bounds = Strip(b, n, a, z, top - GameSettings.LipHeight, top),
                    Color = Blend(wall.Color, Stone, wall.Visible ? 0.55f : 0.85f),
                    Climbable = true,
                    Solid = false,
                    BlocksCamera = false,
                    Visible = true,
                    Style = Style,
                    SurfaceName = "stone",
                    LedgeNormal = n,
                    Data = wall.Data,   // a lip belongs to its wall (it falls with it)
                });
            start = -1;
        }
    }

    /// <summary>Nothing else is in the lip's spot or in the air under it (so it's never at chest height).</summary>
    static bool Open(Collider wall, Vector3 n, float top, float a, float z, List<Collider> solids)
    {
        Aabb s = Strip(wall.Bounds, n, a, z, top - GameSettings.LipClearBelow, top);
        const float e = 0.02f;
        s = new Aabb(s.Min + new Vector3(e), s.Max - new Vector3(e));
        foreach (var c in solids)
            if (c != wall && c.Bounds.Intersects(s)) return false;
        return true;
    }

    /// <summary>The box just outside a face, LipDepth deep, between a and z along the face.</summary>
    static Aabb Strip(Aabb b, Vector3 n, float a, float z, float y0, float y1)
    {
        float d = GameSettings.LipDepth;
        if (n.X != 0f)
        {
            float x0 = n.X > 0f ? b.Max.X : b.Min.X - d;
            return new Aabb(new Vector3(x0, y0, a), new Vector3(x0 + d, y1, z));
        }
        float z0 = n.Z > 0f ? b.Max.Z : b.Min.Z - d;
        return new Aabb(new Vector3(a, y0, z0), new Vector3(z, y1, z0 + d));
    }

    static Color Blend(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)255);

    /// <summary>A lip as worn stone blocks along the wall, a little uneven, the outer edge where the hands go.</summary>
    public static void Draw(Collider c, int seed)
    {
        var rng = new Random(seed);
        Aabb b = c.Bounds;
        Vector3 n = c.LedgeNormal;
        bool alongX = n.Z != 0f;
        float from = alongX ? b.Min.X : b.Min.Z, to = alongX ? b.Max.X : b.Max.Z;
        float sign = n.X + n.Z;                                       // +1 or -1
        float wallSide = sign > 0f ? (alongX ? b.Min.Z : b.Min.X) : (alongX ? b.Max.Z : b.Max.X);

        float pos = from;
        while (pos < to - 0.01f)
        {
            float len = MathF.Min(to - pos, 0.55f + (float)rng.NextDouble() * 0.6f);
            if (to - (pos + len) < 0.3f) len = to - pos;              // no sliver at the end
            float depth = GameSettings.LipDepth * (0.9f + (float)rng.NextDouble() * 0.1f);
            float y0 = b.Min.Y - (float)rng.NextDouble() * 0.06f;      // ragged underside
            float y1 = b.Max.Y - (float)rng.NextDouble() * 0.025f;     // tops not quite level
            float d0 = wallSide - sign * 0.03f, d1 = wallSide + sign * depth;
            float lo = MathF.Min(d0, d1), hi = MathF.Max(d0, d1);
            Vector3 min = alongX ? new(pos + 0.012f, y0, lo) : new(lo, y0, pos + 0.012f);
            Vector3 max = alongX ? new(pos + len - 0.012f, y1, hi) : new(hi, y1, pos + len - 0.012f);
            NatureRenderer.ShadedBox(new Aabb(min, max), MathUtil.Shade(c.Color, 0.9f + (float)rng.NextDouble() * 0.2f));
            pos += len;
        }
    }
}
