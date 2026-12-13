using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The heaps a blast leaves (an event's "X.After" boxes with a rubble_heap model) made part of the room they lie in
/// (the user: "make the actual rubble look more like it's a part of its environment"):
///   what it broke off   each heap takes the colour of the wall that blew out ("X.Inner"), mixed a little with bare
///                       concrete, darkened with soot the nearer the blast it lies
///   sunk in             drawn a little lower and wider than its box, so it sits in a heap on the floor, not on it
///   a dust skirt        a soft dark stain on the floor round it (Decals, multiplied into the lit floor)
///   grit                small flakes and chips scattered round it, worked out once from where it is
/// Drawing only: the boxes, their colliders and play are as they were. No dice: everything from where each heap lies.
/// </summary>
public sealed partial class Crumbling
{
    static readonly Color Concrete = new((byte)138, (byte)130, (byte)118, (byte)255);
    static readonly Color SootTint = new((byte)70, (byte)62, (byte)54, (byte)255);

    readonly record struct Grit(Vector3 At, float Size, RubblePool.Kind Kind, int Variant, float Yaw);
    readonly Dictionary<Collider, Grit[]> heapGrit = new();

    /// <summary>Scenarios: how many bits of grit lie round the heaps (all of them, shown or not).</summary>
    public int GritCount => heapGrit.Values.Sum(g => g.Length);

    static float Hash01(Vector3 p, int salt)
    {
        uint h = (uint)NatureRenderer.SeedFrom(p) * 2654435761u + (uint)salt * 40503u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
        return (h & 0xffffff) / (float)0x1000000;
    }

    /// <summary>A piece blown out of a wall: its colour mixed with bare concrete and the blast's soot, by where it came from
    /// (no dice): plaster-white lumps lying in a scorched room read as pasted on.</summary>
    static Color Sooted(Color c, Vector3 at) => Mix(Mix(c, Concrete, 0.2f + 0.4f * Hash01(at, 3)), SootTint, 0.2f + 0.3f * Hash01(at, 4));

    static Color Mix(Color a, Color b, float t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)255);

    /// <summary>Once, after the pieces are built: each event's heaps coloured from their wall, and their grit laid out.</summary>
    void DressHeaps()
    {
        foreach (var group in pieces.Select(p => p.Thing.Group).Where(g => g != null && g.EndsWith(".After")).Distinct().ToList())
        {
            string what = group![..^".After".Length];
            var wall = pieces.Where(p => p.Thing.Group == what + ".Inner").ToList();
            Color from = wall.Count > 0 ? wall[0].Parts[0].Color : Concrete;
            Vector3 blast = MarkerAt(what + ".Hit") ?? (wall.Count > 0 ? wall.Aggregate(Vector3.Zero, (s, p) => s + p.Bounds.Center) / wall.Count : Vector3.Zero);
            foreach (var p in pieces)
            {
                if (p.Thing.Group != group) continue;
                foreach (var c in p.Parts)
                {
                    if (RubblePool.Parse(c.Model) != RubblePool.Kind.Heap) continue;
                    Vector3 at = c.Bounds.Center;
                    // the wall's plaster over concrete; the blast's soot on the near ones (and some on every one)
                    Color own = Mix(from, Concrete, 0.25f + 0.45f * Hash01(at, 1));
                    float near = 1f - Math.Clamp(Vector3.Distance(new Vector3(at.X, blast.Y, at.Z), blast) / 4.5f, 0f, 1f);
                    c.Color = Mix(own, SootTint, Math.Clamp(0.18f + 0.5f * near * near + 0.15f * Hash01(at, 2), 0f, 0.8f));
                    heapGrit[c] = LayGrit(c);
                }
            }
        }
    }

    /// <summary>Flakes and chips round a heap, on the floor under it, thinning out with distance: more round a big one.</summary>
    static Grit[] LayGrit(Collider c)
    {
        Vector3 s = c.Bounds.Size, mid = c.Bounds.Center;
        float reach = MathF.Max(s.X, s.Z) * 0.5f;
        int n = Math.Clamp((int)(reach * 30f), 4, 18);
        var grit = new Grit[n];
        for (int i = 0; i < n; i++)
        {
            float ang = Hash01(mid, 10 + i) * MathF.Tau, r = reach * (0.75f + 1.1f * MathF.Pow(Hash01(mid, 40 + i), 1.6f));
            float size = 0.025f + 0.06f * Hash01(mid, 70 + i) * Hash01(mid, 90 + i);
            var kind = Hash01(mid, 110 + i) < 0.55f ? RubblePool.Kind.Flake : RubblePool.Kind.Chunk;
            Vector3 at = new(mid.X + MathF.Cos(ang) * r * (s.X / MathF.Max(s.X, s.Z)), c.Bounds.Min.Y, mid.Z + MathF.Sin(ang) * r * (s.Z / MathF.Max(s.X, s.Z)));
            at.Y += RubblePool.RestHeight(kind) * size * 0.6f;   // (sat down into the dust a little)
            grit[i] = new Grit(at, size, kind, (int)(Hash01(mid, 130 + i) * 64), Hash01(mid, 150 + i) * MathF.Tau);
        }
        return grit;
    }

    /// <summary>A heap shown in the room: its grit (shaded a touch darker than it), and its dust skirt queued.</summary>
    void DrawHeapDressing(Collider c, bool decals)
    {
        if (!heapGrit.TryGetValue(c, out var grit)) return;
        Color tint = Mix(c.Color, SootTint, 0.2f);
        foreach (var g in grit) RubblePool.Draw(g.Kind, g.Variant, g.At, g.Size, Raymath.MatrixRotateY(g.Yaw), tint);
        if (decals) Decals.QueueSkirt(c.Bounds, c.Color);
    }

    /// <summary>A piece an event leaves at an angle (a slab hanging off a broken edge, a joist, a dangling balcony): its box
    /// turned round its middle by its tilt (degrees about x, then y, then z). Drawing only: it never collides.</summary>
    static void DrawTilted(Collider c, float[] tilt, WorldLighting? light)
    {
        var m = c.Bounds.Center;
        Rlgl.DrawRenderBatchActive();
        Rlgl.PushMatrix();
        Rlgl.Translatef(m.X, m.Y, m.Z);
        Rlgl.Rotatef(tilt[0], 1f, 0f, 0f);
        Rlgl.Rotatef(tilt[1], 0f, 1f, 0f);
        Rlgl.Rotatef(tilt[2], 0f, 0f, 1f);
        Rlgl.Translatef(-m.X, -m.Y, -m.Z);
        RubblePool.Pushed = true;
        LevelDrawing.DrawCollider(c, light);
        RubblePool.Pushed = false;
        Rlgl.DrawRenderBatchActive();
        Rlgl.PopMatrix();
    }

    /// <summary>The blast's things thrown and scorched: the nearer it struck, the blacker (a box's own colour; a model through
    /// ModelLibrary.Tint as it's drawn). shortcut: Reset (the dev menu) doesn't give the boxes their colour back.</summary>
    static void Scorch(IEnumerable<Piece> list, Vector3 at)
    {
        foreach (var p in list)
        {
            p.Burnt = Math.Clamp(0.8f - Vector3.Distance(p.Bounds.Center, at) * 0.09f, 0.3f, 0.75f);
            foreach (var c in p.Parts) c.Color = Mix(c.Color, SootTint, p.Burnt);
        }
    }

    /// <summary>A heap is drawn sunk into the floor and spread a little (its box is where it lies, not its mound's shape).</summary>
    public static Aabb Sunk(Aabb box)
    {
        Vector3 s = box.Size;
        float sink = s.Y * GameSettings.RubbleSink;
        return new Aabb(new Vector3(box.Min.X - s.X * 0.06f, box.Min.Y - sink, box.Min.Z - s.Z * 0.06f),
                        new Vector3(box.Max.X + s.X * 0.06f, box.Max.Y - sink * 0.35f, box.Max.Z + s.Z * 0.06f));
    }
}
