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

    public Collider Add(Collider c) { colliders.Add(c); Version++; return c; }
    public void Remove(Collider c) { colliders.Remove(c); Version++; }
    public void Clear() { colliders.Clear(); Version++; }

    /// <summary>First solid collider containing the point, or null.</summary>
    public Collider? ColliderAt(Vector3 point)
    {
        foreach (var c in colliders)
            if (c.Solid && c.Bounds.Contains(point)) return c;
        return null;
    }

    public bool IsBoxFree(Vector3 feet, float radius, float height)
    {
        var body = Aabb.FromFeet(feet, radius, height);
        foreach (var c in colliders)
            if (c.Solid && body.Intersects(c.Bounds)) return false;
        return true;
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
        var result = new MoveResult();

        if (delta.X != 0f)
        {
            feet.X += delta.X;
            foreach (var c in colliders)
            {
                if (!c.Solid || !Aabb.FromFeet(feet, radius, height).Intersects(c.Bounds)) continue;
                feet.X = delta.X > 0f ? c.Bounds.Min.X - radius - Skin : c.Bounds.Max.X + radius + Skin;
                result.HitX = true;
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
        foreach (var c in colliders)
        {
            if (filter != null && !filter(c)) continue;
            if (c.Bounds.Raycast(origin, dir, out float t) && t > 1e-4f && t < distance)
            {
                distance = t;
                hit = c;
            }
        }
        return hit != null;
    }
}
