using System.Numerics;
using Raylib_cs;

namespace RelicEngine.Core;

/// <summary>Axis-aligned bounding box.</summary>
public readonly record struct Aabb(Vector3 Min, Vector3 Max)
{
    public Vector3 Center => (Min + Max) * 0.5f;
    public Vector3 Size => Max - Min;

    public static Aabb FromCenter(Vector3 center, Vector3 size) => new(center - size * 0.5f, center + size * 0.5f);

    /// <summary>Upright body box with its origin at the feet.</summary>
    public static Aabb FromFeet(Vector3 feet, float radius, float height)
        => new(feet + new Vector3(-radius, 0f, -radius), feet + new Vector3(radius, height, radius));

    public bool Intersects(Aabb o) =>
        Min.X < o.Max.X && Max.X > o.Min.X &&
        Min.Y < o.Max.Y && Max.Y > o.Min.Y &&
        Min.Z < o.Max.Z && Max.Z > o.Min.Z;

    public bool Contains(Vector3 p) =>
        p.X >= Min.X && p.X <= Max.X &&
        p.Y >= Min.Y && p.Y <= Max.Y &&
        p.Z >= Min.Z && p.Z <= Max.Z;

    /// <summary>Slab test. Returns distance along dir (dir should be normalized).</summary>
    public bool Raycast(Vector3 origin, Vector3 dir, out float distance)
    {
        float tMin = 0f, tMax = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = MathUtil.Component(origin, axis);
            float d = MathUtil.Component(dir, axis);
            float lo = MathUtil.Component(Min, axis);
            float hi = MathUtil.Component(Max, axis);

            if (MathF.Abs(d) < 1e-7f)
            {
                if (o < lo || o > hi) { distance = 0f; return false; }
                continue;
            }

            float inv = 1f / d;
            float t1 = (lo - o) * inv;
            float t2 = (hi - o) * inv;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) { distance = 0f; return false; }
        }
        distance = tMin;
        return true;
    }

    /// <summary>
    /// Outward normal of the side face (±X or ±Z) that point p is outside of.
    /// Returns Vector3.Zero if p is inside the footprint.
    /// </summary>
    public Vector3 SideFaceNormal(Vector3 p)
    {
        float left = Min.X - p.X;
        float right = p.X - Max.X;
        float back = Min.Z - p.Z;
        float front = p.Z - Max.Z;

        float best = MathF.Max(MathF.Max(left, right), MathF.Max(back, front));
        if (best < 0f) return Vector3.Zero;
        if (best == left) return -Vector3.UnitX;
        if (best == right) return Vector3.UnitX;
        if (best == back) return -Vector3.UnitZ;
        return Vector3.UnitZ;
    }
}

/// <summary>A static solid box in the world.</summary>
public sealed class Collider
{
    public Aabb Bounds;
    public Color Color = Color.Gray;
    public bool Climbable;

    /// <summary>For a ledge lip: which way it faces, out from its wall. Zero = work it out from where the player is.</summary>
    public Vector3 LedgeNormal;
    public bool BlocksCamera = true;   // false for thin things (railings) so the camera doesn't snap in

    /// <summary>
    /// Solid colliders block movement. Non-solid ones (enemies, enemy boats) can still be hit
    /// by raycasts and bullets, but bodies pass through them.
    /// </summary>
    public bool Solid = true;

    /// <summary>False for invisible collision boxes whose look comes from somewhere else.</summary>
    public bool Visible = true;

    /// <summary>How the game draws it (e.g. "box", "rock", "tree"). The engine itself ignores this.</summary>
    public string Style = "box";
    public string Tag = "";

    /// <summary>Optional: a model that fills the box instead of the style's drawing, and what it's made of.</summary>
    public string Model = "";
    public string SurfaceName = "";
    public int? ModelTurn;             // quarter turns for models / rocks / trees; null = pick from the position (variety)

    /// <summary>The entity this collider belongs to (e.g. a shootable target), or null for level geometry.</summary>
    public object? Owner;

    /// <summary>What it was made from (the game's level data for this box), for systems that change it while playing.</summary>
    public object? Data;

    /// <summary>It crumbled and fell (it's not there to stand on, hang from or climb any more).</summary>
    public bool Fallen;

    /// <summary>Level geometry whose Bounds never change while it's in the world: PhysicsWorld files it in its grid.
    /// Anything that moves (enemies, props, boats) leaves this false and is checked every time.</summary>
    public bool Static;

    internal int Seq;     // order of adding: queries visit candidates in this order, exactly as the plain list did
    internal int Stamp;   // last query that collected it (no duplicates from several cells)
    public bool InWorld { get; internal set; }   // (PhysicsWorld: added and not removed; a grid cell never hands back one that left)
}

public struct MoveResult
{
    public bool HitX, HitZ, Grounded, HitCeiling;
}

/// <summary>
/// Simple, predictable box physics. Bodies move one axis at a time and get pushed
/// out of anything they overlap, which gives sliding along walls for free.
/// </summary>
public sealed class PhysicsWorld
{
    public const float Skin = 0.001f;

    readonly List<Collider> colliders = new();
    public IReadOnlyList<Collider> Colliders => colliders;

    /// <summary>Goes up whenever a collider is added or removed (systems that index the level rebuild then).</summary>
    public int Version { get; private set; }

    public Collider Add(Collider c)
    {
        c.Seq = nextSeq++; colliders.Add(c); c.InWorld = true;
        bool kept = indexedVersion == Version;
        Version++;
        if (kept) { Enter(c); indexedVersion = Version; }   // (the grid kept up to date, not built again: a blast moves hundreds a second)
        return c;
    }

    public void Remove(Collider c)
    {
        if (!colliders.Remove(c)) return;
        c.InWorld = false;
        bool kept = indexedVersion == Version;
        Version++;
        if (kept) { Leave(c); indexedVersion = Version; }
    }

    /// <summary>One collider into the built grid (as Index puts it), or out of it again.</summary>
    void Enter(Collider c)
    {
        if (!c.Static) { moving.Add(c); return; }
        staticBounds = staticBounds.Min.X <= staticBounds.Max.X ? new Aabb(Vector3.Min(staticBounds.Min, c.Bounds.Min), Vector3.Max(staticBounds.Max, c.Bounds.Max)) : c.Bounds;
        for (int x = CellOf(c.Bounds.Min.X); x <= CellOf(c.Bounds.Max.X); x++)
            for (int z = CellOf(c.Bounds.Min.Z); z <= CellOf(c.Bounds.Max.Z); z++)
            {
                if (!grid.TryGetValue(Key(x, z), out var list)) grid[Key(x, z)] = list = new List<Collider>(4);
                list.Add(c);
            }
    }

    void Leave(Collider c)
    {
        if (!c.Static) { moving.Remove(c); return; }
        for (int x = CellOf(c.Bounds.Min.X); x <= CellOf(c.Bounds.Max.X); x++)
            for (int z = CellOf(c.Bounds.Min.Z); z <= CellOf(c.Bounds.Max.Z); z++)
                if (grid.TryGetValue(Key(x, z), out var list)) list.Remove(c);
        // (staticBounds stays as wide: it only clips queries, wider is never wrong)
    }
    public void Clear() { foreach (var c in colliders) c.InWorld = false; colliders.Clear(); Version++; }

    // ---- Broad phase: a grid of 4 m columns holding the Static colliders (big levels: the Roblox port has ~11k boxes).
    // Every query gathers the colliders from the cells it touches plus everything that moves, in the order they were
    // added, so the answers are exactly the plain loop's. Small worlds skip it.
    const float GridCell = 4f;
    const int GridMin = 64;            // below this many colliders the plain loop is as fast
    readonly Dictionary<long, List<Collider>> grid = new();
    readonly List<Collider> moving = new();
    readonly List<Collider> buffer = new();
    Aabb staticBounds;
    int indexedVersion = -1, nextSeq, stamp;
    bool bufferBusy;
    static readonly Comparison<Collider> BySeq = (a, b) => a.Seq.CompareTo(b.Seq);

    /// <summary>Everything in the world now is level geometry that won't move (LevelLoader.BuildPhysics calls this).</summary>
    public void MarkAllStatic()
    {
        foreach (var c in colliders) c.Static = true;
        indexedVersion = -1;
    }

    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
    static int CellOf(float v) => (int)MathF.Floor(v / GridCell);

    void Index()
    {
        if (indexedVersion == Version) return;
        indexedVersion = Version;
        grid.Clear(); moving.Clear();
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var c in colliders)
        {
            if (!c.Static) { moving.Add(c); continue; }
            mn = Vector3.Min(mn, c.Bounds.Min); mx = Vector3.Max(mx, c.Bounds.Max);
            for (int x = CellOf(c.Bounds.Min.X); x <= CellOf(c.Bounds.Max.X); x++)
                for (int z = CellOf(c.Bounds.Min.Z); z <= CellOf(c.Bounds.Max.Z); z++)
                {
                    if (!grid.TryGetValue(Key(x, z), out var list)) grid[Key(x, z)] = list = new List<Collider>(4);
                    list.Add(c);
                }
        }
        staticBounds = new Aabb(mn, mx);
    }

    List<Collider> Take() { if (bufferBusy) return new List<Collider>(); bufferBusy = true; buffer.Clear(); return buffer; }
    void Give(IReadOnlyList<Collider> list) { if (ReferenceEquals(list, buffer)) bufferBusy = false; }

    void Collect(List<Collider> into, int x, int z)
    {
        if (!grid.TryGetValue(Key(x, z), out var list)) return;
        foreach (var c in list)
            if (c.Stamp != stamp && c.InWorld) { c.Stamp = stamp; into.Add(c); }
    }

    /// <summary>The colliders that could touch this box (all of them in a small world), in adding order. Give it back.</summary>
    IReadOnlyList<Collider> Near(Aabb box)
    {
        if (colliders.Count < GridMin) return colliders;
        var list = Gather(box);
        if (list == null) return colliders;
        list.Sort(BySeq);
        return list;
    }

    /// <summary>The level's solid boxes (no owner) touching this box, in adding order, into a list of the caller's.</summary>
    internal void LevelTouching(Aabb box, List<Collider> into)
    {
        into.Clear();
        var near = colliders.Count < GridMin ? null : Gather(box);
        foreach (var c in near ?? colliders)
            if (c.Solid && c.Owner == null && c.Bounds.Intersects(box)) into.Add(c);
        if (near != null) { Give(near); into.Sort(BySeq); }
    }

    /// <summary>What's in the grid's cells under this box and everything that moves, in no order; null: look at everything.</summary>
    List<Collider>? Gather(Aabb box)
    {
        Index();
        int x0 = CellOf(MathF.Max(box.Min.X, staticBounds.Min.X)), x1 = CellOf(MathF.Min(box.Max.X, staticBounds.Max.X));
        int z0 = CellOf(MathF.Max(box.Min.Z, staticBounds.Min.Z)), z1 = CellOf(MathF.Min(box.Max.Z, staticBounds.Max.Z));
        if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 20000) return null;   // a box over most of the level: just look at everything
        var list = Take();
        stamp++;
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                Collect(list, x, z);
        list.AddRange(moving);
        return list;
    }

    /// <summary>The colliders whose columns the ray passes over (2D walk of the grid), in no order. Give it back.</summary>
    IReadOnlyList<Collider> Along(Vector3 origin, Vector3 dir, float maxDistance)
    {
        if (colliders.Count < GridMin) return colliders;
        Index();
        var list = Take();
        stamp++;
        // Clip the ray to the static colliders' columns (the whole height: cells are columns).
        var area = new Aabb(new Vector3(staticBounds.Min.X, float.MinValue, staticBounds.Min.Z), new Vector3(staticBounds.Max.X, float.MaxValue, staticBounds.Max.Z));
        float t0 = 0f, t1 = maxDistance;
        bool any = staticBounds.Min.X <= staticBounds.Max.X;
        for (int a = 0; a < 3 && any; a += 2)
        {
            float o = a == 0 ? origin.X : origin.Z, d = a == 0 ? dir.X : dir.Z;
            float lo = a == 0 ? area.Min.X : area.Min.Z, hi = a == 0 ? area.Max.X : area.Max.Z;
            if (MathF.Abs(d) < 1e-9f) { if (o < lo || o > hi) any = false; continue; }
            float ta = (lo - o) / d, tb = (hi - o) / d;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = MathF.Max(t0, ta); t1 = MathF.Min(t1, tb);
            if (t0 > t1) any = false;
        }
        if (any)
        {
            // Amanatides & Woo through the columns from t0 to t1.
            float sx = origin.X + dir.X * t0, sz = origin.Z + dir.Z * t0;
            int x = CellOf(sx), z = CellOf(sz);
            int stepX = dir.X > 0 ? 1 : -1, stepZ = dir.Z > 0 ? 1 : -1;
            float tMaxX = MathF.Abs(dir.X) < 1e-9f ? float.MaxValue : t0 + ((x + (stepX > 0 ? 1 : 0)) * GridCell - sx) / dir.X;
            float tMaxZ = MathF.Abs(dir.Z) < 1e-9f ? float.MaxValue : t0 + ((z + (stepZ > 0 ? 1 : 0)) * GridCell - sz) / dir.Z;
            float dX = MathF.Abs(dir.X) < 1e-9f ? float.MaxValue : GridCell / MathF.Abs(dir.X);
            float dZ = MathF.Abs(dir.Z) < 1e-9f ? float.MaxValue : GridCell / MathF.Abs(dir.Z);
            for (int guard = 0; guard < 100000; guard++)
            {
                Collect(list, x, z);
                // A ray grazing a cell corner: take the diagonal neighbours too (floats can step past them).
                if (MathF.Abs(tMaxX - tMaxZ) < 1e-4f) { Collect(list, x + stepX, z); Collect(list, x, z + stepZ); }
                if (MathF.Min(tMaxX, tMaxZ) > t1) break;
                if (tMaxX < tMaxZ) { x += stepX; tMaxX += dX; } else { z += stepZ; tMaxZ += dZ; }
            }
        }
        list.AddRange(moving);
        return list;
    }

    /// <summary>First solid collider containing the point, or null.</summary>
    public Collider? ColliderAt(Vector3 point)
    {
        var near = Near(new Aabb(point, point));
        try
        {
            foreach (var c in near)
                if (c.Solid && c.Bounds.Contains(point)) return c;
            return null;
        }
        finally { Give(near); }
    }

    public bool IsBoxFree(Vector3 feet, float radius, float height)
    {
        var body = Aabb.FromFeet(feet, radius, height);
        var near = Near(body);
        try
        {
            foreach (var c in near)
                if (c.Solid && body.Intersects(c.Bounds)) return false;
            return true;
        }
        finally { Give(near); }
    }

    public MoveResult MoveBody(ref Vector3 feet, Vector3 delta, float radius, float height)
    {
        // A long move (a frame hitch, a fast fall) goes in pieces no longer than the body is thick,
        // so it can't jump clean over a thin wall or floor. Ordinary frames are one piece, as before.
        float need = MathF.Max(MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Z)) / radius, MathF.Abs(delta.Y) / (height * 0.5f));
        int steps = Math.Clamp((int)MathF.Ceiling(need), 1, 64);
        var result = new MoveResult();
        for (int i = 0; i < steps; i++)
        {
            var r = MoveStep(ref feet, delta / steps, radius, height);
            result.HitX |= r.HitX; result.HitZ |= r.HitZ; result.Grounded |= r.Grounded; result.HitCeiling |= r.HitCeiling;
        }
        return result;
    }

    MoveResult MoveStep(ref Vector3 feet, Vector3 delta, float radius, float height)
    {
        // Everything the body could touch this step: from where it is to where it's going, with room for push-outs.
        var from = Aabb.FromFeet(feet, radius, height);
        var to = Aabb.FromFeet(feet + delta, radius, height);
        var pad = new Vector3(2f);
        var region = new Aabb(Vector3.Min(from.Min, to.Min) - pad, Vector3.Max(from.Max, to.Max) + pad);
        var colliders = Near(region);
        Vector3 start = feet;
        bool whole = ReferenceEquals(colliders, this.colliders);
        try
        {
            var result = MoveStepAmong(colliders, ref feet, delta, radius, height, whole ? null : region);
            if (result is MoveResult r) return r;
        }
        finally { Give(colliders); }
        // Pushed right out of the region (it started deep inside something big): do it again against everything.
        feet = start;
        return MoveStepAmong(this.colliders, ref feet, delta, radius, height, null)!.Value;
    }

    static bool Inside(Aabb outer, Aabb inner) =>
        inner.Min.X >= outer.Min.X && inner.Min.Y >= outer.Min.Y && inner.Min.Z >= outer.Min.Z &&
        inner.Max.X <= outer.Max.X && inner.Max.Y <= outer.Max.Y && inner.Max.Z <= outer.Max.Z;

    /// <summary>One step against these colliders; null if a push left the region (the colliders might not cover it any more).</summary>
    static MoveResult? MoveStepAmong(IReadOnlyList<Collider> colliders, ref Vector3 feet, Vector3 delta, float radius, float height, Aabb? region)
    {
        var result = new MoveResult();

        if (delta.X != 0f)
        {
            feet.X += delta.X;
            foreach (var c in colliders)
            {
                if (!c.Solid || !Aabb.FromFeet(feet, radius, height).Intersects(c.Bounds)) continue;
                feet.X = delta.X > 0f ? c.Bounds.Min.X - radius - Skin : c.Bounds.Max.X + radius + Skin;
                result.HitX = true;
                if (region is Aabb rx && !Inside(rx, Aabb.FromFeet(feet, radius, height))) return null;
            }
        }

        if (delta.Z != 0f)
        {
            feet.Z += delta.Z;
            foreach (var c in colliders)
            {
                if (!c.Solid || !Aabb.FromFeet(feet, radius, height).Intersects(c.Bounds)) continue;
                feet.Z = delta.Z > 0f ? c.Bounds.Min.Z - radius - Skin : c.Bounds.Max.Z + radius + Skin;
                result.HitZ = true;
                if (region is Aabb rz && !Inside(rz, Aabb.FromFeet(feet, radius, height))) return null;
            }
        }

        if (delta.Y != 0f)
        {
            feet.Y += delta.Y;
            foreach (var c in colliders)
            {
                if (!c.Solid || !Aabb.FromFeet(feet, radius, height).Intersects(c.Bounds)) continue;
                if (delta.Y < 0f)
                {
                    feet.Y = c.Bounds.Max.Y + Skin;
                    result.Grounded = true;
                }
                else
                {
                    feet.Y = c.Bounds.Min.Y - height - Skin;
                    result.HitCeiling = true;
                }
                if (region is Aabb ry && !Inside(ry, Aabb.FromFeet(feet, radius, height))) return null;
            }
        }

        return result;
    }

    /// <summary>Closest hit along a ray. dir must be normalized.</summary>
    public bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out float distance, out Collider? hit,
                        Func<Collider, bool>? filter = null)
    {
        distance = maxDistance;
        hit = null;
        // The ray's own box (and a hair): a collider clear of it is passed over before the slower slab test.
        Vector3 end = origin + dir * maxDistance, pad = new(0.01f);
        Vector3 lo = Vector3.Min(origin, end) - pad, hi = Vector3.Max(origin, end) + pad;
        var near = Along(origin, dir, maxDistance);
        try
        {
            foreach (var c in near)
            {
                Vector3 mn = c.Bounds.Min, mx = c.Bounds.Max;
                if (mn.Y > hi.Y || mx.Y < lo.Y || mn.X > hi.X || mx.X < lo.X || mn.Z > hi.Z || mx.Z < lo.Z) continue;
                // (equally near: the one added first, as if they came in order; sorting them cost most of a blast's physics)
                if (c.Bounds.Raycast(origin, dir, out float t) && t > 1e-4f && (t < distance || t == distance && hit != null && c.Seq < hit.Seq)
                    && (filter == null || filter(c)))   // (asked last: most of a column is nowhere near the ray)
                {
                    distance = t;
                    hit = c;
                }
            }
        }
        finally { Give(near); }
        return hit != null;
    }
}
