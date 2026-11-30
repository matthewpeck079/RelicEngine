using System.Numerics;

namespace RelicEngine.Core;

/// <summary>What a rigid body is shaped like.</summary>
public enum BodyShape { Box, Sphere }

/// <summary>
/// A solid thing that falls, tumbles, slides and stacks (crates, drums, boulders). Position is its centre; it turns
/// by Rotation. Stepped by RigidWorld. The player can stand on it and push it; bullets knock it.
/// </summary>
public sealed class RigidBody
{
    public BodyShape Shape;
    public Vector3 HalfExtents;          // boxes: half the size along each local axis
    public float Radius;                 // spheres
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;      // world space, radians a second
    public float Friction = 0.6f;
    public float Restitution = 0.1f;
    public bool Asleep;

    /// <summary>The box the player collides with (its world bounds); never climbable, never blocks the camera.</summary>
    public Collider Proxy = new() { Solid = true, Visible = false, Climbable = false, BlocksCamera = false };

    /// <summary>What it was made from (the level's box data), for drawing and for the game.</summary>
    public object? Data;
    public string Tag = "";

    public float Mass { get; private set; }
    public float InvMass { get; private set; }
    Vector3 invInertiaLocal;
    internal float SleepTimer;
    internal int ContactsNow;   // how many contacts push it this substep (so they share the push-out)

    public RigidBody(BodyShape shape, Vector3 halfExtentsOrRadius, float mass)
    {
        Shape = shape;
        if (shape == BodyShape.Sphere) Radius = halfExtentsOrRadius.X; else HalfExtents = halfExtentsOrRadius;
        SetMass(mass);
        Proxy.Owner = this;
    }

    public void SetMass(float mass)
    {
        Mass = MathF.Max(mass, 0.01f);
        InvMass = 1f / Mass;
        if (Shape == BodyShape.Sphere)
        {
            float i = 0.4f * Mass * Radius * Radius;
            invInertiaLocal = new Vector3(1f / i);
        }
        else
        {
            Vector3 s = HalfExtents * 2f, s2 = s * s;
            invInertiaLocal = new Vector3(12f / (Mass * (s2.Y + s2.Z)), 12f / (Mass * (s2.X + s2.Z)), 12f / (Mass * (s2.X + s2.Y)));
        }
    }

    /// <summary>The inverse inertia applied to a world-space vector (turns torque into angular acceleration).</summary>
    public Vector3 InvInertiaTimes(Vector3 v)
    {
        Vector3 local = Vector3.Transform(v, Quaternion.Conjugate(Rotation));
        return Vector3.Transform(local * invInertiaLocal, Rotation);
    }

    /// <summary>World-space box around it.</summary>
    public Aabb Bounds
    {
        get
        {
            if (Shape == BodyShape.Sphere) return Aabb.FromCenter(Position, new Vector3(Radius * 2f));
            // |R| * h: each world axis' reach is the sum of the rotated half-extents' absolute components.
            var m = Matrix4x4.CreateFromQuaternion(Rotation);
            Vector3 h = HalfExtents;
            Vector3 e = new(
                MathF.Abs(m.M11) * h.X + MathF.Abs(m.M21) * h.Y + MathF.Abs(m.M31) * h.Z,
                MathF.Abs(m.M12) * h.X + MathF.Abs(m.M22) * h.Y + MathF.Abs(m.M32) * h.Z,
                MathF.Abs(m.M13) * h.X + MathF.Abs(m.M23) * h.Y + MathF.Abs(m.M33) * h.Z);
            return new Aabb(Position - e, Position + e);
        }
    }

    /// <summary>The velocity of a point of the body (world space).</summary>
    public Vector3 VelocityAt(Vector3 point) => Velocity + Vector3.Cross(AngularVelocity, point - Position);

    /// <summary>A push (kg·m/s) at a world point: it moves and spins it, and wakes it.</summary>
    public void ApplyImpulse(Vector3 impulse, Vector3 point)
    {
        Velocity += impulse * InvMass;
        AngularVelocity += InvInertiaTimes(Vector3.Cross(point - Position, impulse));
        Wake();
    }

    public void Wake() { Asleep = false; SleepTimer = 0f; }

    /// <summary>The body's transform for drawing: rotate, then move to its centre.</summary>
    public Matrix4x4 Transform => Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

    // The points that touch things: a box's 8 corners and 12 edge midpoints (corners alone let edges sink in).
    internal static readonly Vector3[] SamplePoints = MakeSamples();
    static Vector3[] MakeSamples()
    {
        var pts = new List<Vector3>();
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    int zeros = (x == 0 ? 1 : 0) + (y == 0 ? 1 : 0) + (z == 0 ? 1 : 0);
                    if (zeros <= 1) pts.Add(new Vector3(x, y, z));   // corners (no zeros) and edge midpoints (one zero)
                }
        return pts.ToArray();
    }
}

/// <summary>
/// Real-time rigid-body physics: boxes and spheres under gravity, colliding with the level's static boxes, with each
/// other and with kinematic obstacles (the player), resolved with sequential impulses (Coulomb friction, a little
/// bounce), corrected in position without adding energy, and put to sleep once they settle (a resting stack costs
/// nothing and never jitters). Deterministic: fixed steps, lists only, no randomness.
/// </summary>
public sealed class RigidWorld
{
    public readonly List<RigidBody> Bodies = new();
    public Vector3 Gravity = new(0f, -20f, 0f);
    public int Substeps = 2;
    public int Iterations = 10;
    public float MaxSpeed = 40f, MaxSpin = 25f;
    public float SleepSpeed = 0.12f, SleepSpin = 0.18f, SleepTime = 0.6f;

    /// <summary>Boxes that push bodies but are never pushed back (the player), with how fast they're moving.</summary>
    public readonly List<(Aabb Box, Vector3 Velocity)> Obstacles = new();

    /// <summary>Contacts in the last step (for tests and the profiler).</summary>
    public int ContactCount { get; private set; }

    readonly PhysicsWorld world;
    public RigidWorld(PhysicsWorld world) { this.world = world; }

    public RigidBody Add(RigidBody b)
    {
        Bodies.Add(b);
        b.Proxy.Bounds = b.Bounds;
        world.Add(b.Proxy);
        return b;
    }

    public void Remove(RigidBody b)
    {
        Bodies.Remove(b);
        world.Remove(b.Proxy);
    }

    // ---------------------------------------------------------------- the static level, in a grid
    const float Cell = 4f;
    readonly Dictionary<(int, int), List<int>> grid = new();
    readonly List<Collider> statics = new();
    int gridVersion = -1;
    int[] stamp = Array.Empty<int>();
    int stampNow;

    void RebuildGrid()
    {
        grid.Clear(); statics.Clear();
        foreach (var c in world.Colliders)
        {
            // Level geometry only: things with an owner (enemies, boats, bodies' own proxies) move every frame.
            if (!c.Solid || c.Owner != null) continue;
            int i = statics.Count;
            statics.Add(c);
            var (x0, z0) = CellOf(c.Bounds.Min); var (x1, z1) = CellOf(c.Bounds.Max);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!grid.TryGetValue((x, z), out var l)) grid[(x, z)] = l = new List<int>();
                    l.Add(i);
                }
        }
        stamp = new int[statics.Count];
        stampNow = 0;
        gridVersion = world.Version;
        foreach (var b in Bodies) b.Wake();   // what held them up may be gone (a ledge crumbled)
    }

    static (int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell));

    readonly List<int> found = new();
    /// <summary>The static boxes that may touch this box, in the level's order (so results never depend on the grid).</summary>
    List<int> StaticsNear(Aabb box)
    {
        found.Clear();
        stampNow++;
        var (x0, z0) = CellOf(box.Min); var (x1, z1) = CellOf(box.Max);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (grid.TryGetValue((x, z), out var l))
                    foreach (int i in l)
                        if (stamp[i] != stampNow) { stamp[i] = stampNow; if (statics[i].Bounds.Intersects(box)) found.Add(i); }
        found.Sort();
        return found;
    }

    // ---------------------------------------------------------------- contacts
    struct Contact
    {
        public RigidBody A;
        public RigidBody? B;          // null: something that doesn't move (static) or isn't moved by us (an obstacle)
        public Vector3 Point, Normal; // Normal points from B into A: A goes that way to get out
        public float Depth;
        public Vector3 OtherVelocity; // an obstacle's own velocity (B null)
        public Vector3 RA, RB, T1, T2;
        public float MassN, MassT1, MassT2, Bounce, Pn, Pt1, Pt2, Mu;
    }
    readonly List<Contact> contacts = new();

    void AddContact(RigidBody a, RigidBody? b, Vector3 point, Vector3 normal, float depth, Vector3 otherVel = default)
        => contacts.Add(new Contact { A = a, B = b, Point = point, Normal = normal, Depth = depth, OtherVelocity = otherVel });

    /// <summary>A body against a box that doesn't move with it (level geometry or an obstacle).</summary>
    void Collide(RigidBody a, Aabb s, float dt, Vector3 otherVel)
    {
        if (a.Shape == BodyShape.Sphere)
        {
            Vector3 q = Vector3.Clamp(a.Position, s.Min, s.Max);
            Vector3 d = a.Position - q;
            float len = d.Length();
            if (len >= a.Radius) return;
            if (len > 1e-5f) AddContact(a, null, q, d / len, a.Radius - len, otherVel);
            else { var (n, depth) = ExitFace(a.Position, a.Position - a.Velocity * dt, s); if (depth > 0f) AddContact(a, null, a.Position, n, depth + a.Radius, otherVel); }
            return;
        }
        // The body's points inside the box: pushed out the face they came in through (never through a thin floor).
        foreach (var lp in RigidBody.SamplePoints)
        {
            Vector3 p = a.Position + Vector3.Transform(lp * a.HalfExtents, a.Rotation);
            // (Within Edge of a face counts: a crate flush with a ledge's edge has its corners exactly on that plane.)
            if (!(p.X > s.Min.X - Edge && p.X < s.Max.X + Edge && p.Y > s.Min.Y - Edge && p.Y < s.Max.Y + Edge && p.Z > s.Min.Z - Edge && p.Z < s.Max.Z + Edge)) continue;
            Vector3 prev = p - (a.VelocityAt(p) - otherVel) * dt;
            var (n, depth) = ExitFace(p, prev, s);
            if (depth > 0f) AddContact(a, null, p, n, depth, otherVel);
        }
        // The box's corners inside the body (a crate on a narrow ledge rests on the ledge's corner).
        for (int k = 0; k < 8; k++)
        {
            Vector3 c = new((k & 1) != 0 ? s.Max.X : s.Min.X, (k & 2) != 0 ? s.Max.Y : s.Min.Y, (k & 4) != 0 ? s.Max.Z : s.Min.Z);
            if (PointInBox(a, c, c + (a.VelocityAt(c) - otherVel) * dt, out Vector3 n, out float depth)) AddContact(a, null, c, -n, depth, otherVel);
        }
    }

    /// <summary>Which face of the box a point inside it should leave by: the shallowest one it was outside of a step
    /// ago (it came in that way); if none, simply the shallowest.</summary>
    const float Edge = 0.01f;     // a point this close outside a face still counts as on it (flush faces)
    const float Graze = 0.002f;   // shallower than this into a face: grazing it (flush), not in through it
    const float Fresh = 0.03f;    // no deeper than this a step ago: that's the face it came in by

    /// <summary>Which face to leave by: the shallowest one it came in through (outside it, or barely in, a step ago),
    /// else the shallowest it's really in; never one it only grazes. -1: only grazing (touching, not in).</summary>
    static int PickFace(ReadOnlySpan<float> depth, ReadOnlySpan<float> was)
    {
        int best = -1;
        for (int i = 0; i < depth.Length; i++) if (depth[i] > Graze && was[i] <= Fresh && (best < 0 || depth[i] < depth[best])) best = i;
        if (best >= 0) return best;
        // It came in by a face it's only grazing: resting on it, touching. Never push it out through a far side instead.
        for (int i = 0; i < depth.Length; i++) if (was[i] <= Fresh) return -1;
        // Nothing fresh at all (it started out inside, overlapping): the shallowest way out.
        for (int i = 0; i < depth.Length; i++) if (depth[i] > Graze && (best < 0 || depth[i] < depth[best])) best = i;
        return best;
    }

    static (Vector3 Normal, float Depth) ExitFace(Vector3 p, Vector3 prev, Aabb s)
    {
        Span<float> depth = stackalloc float[6] { p.X - s.Min.X, s.Max.X - p.X, p.Y - s.Min.Y, s.Max.Y - p.Y, p.Z - s.Min.Z, s.Max.Z - p.Z };
        Span<float> was = stackalloc float[6] { prev.X - s.Min.X, s.Max.X - prev.X, prev.Y - s.Min.Y, s.Max.Y - prev.Y, prev.Z - s.Min.Z, s.Max.Z - prev.Z };
        // A face the point only grazes (flush with it: a crate against a wall) isn't the one it went in through.
        int best = PickFace(depth, was);
        if (best < 0) return (Vector3.Zero, 0f);
        Vector3 n = best switch { 0 => -Vector3.UnitX, 1 => Vector3.UnitX, 2 => -Vector3.UnitY, 3 => Vector3.UnitY, 4 => -Vector3.UnitZ, _ => Vector3.UnitZ };
        return (n, depth[best]);
    }

    /// <summary>Is a world point inside a box body? If so, the outward normal (world) of the face it should leave by,
    /// and how deep: the face it came in through (prev: where it was a step ago, relative to the body), never one it
    /// only grazes (stacked crates' sides are flush: their corners lie exactly on each other's faces).</summary>
    static bool PointInBox(RigidBody b, Vector3 p, Vector3 prev, out Vector3 normal, out float depth)
    {
        normal = default; depth = 0f;
        var inv = Quaternion.Conjugate(b.Rotation);
        Vector3 l = Vector3.Transform(p - b.Position, inv), lp = Vector3.Transform(prev - b.Position, inv);
        Vector3 h = b.HalfExtents;
        Span<float> d = stackalloc float[3] { h.X - MathF.Abs(l.X), h.Y - MathF.Abs(l.Y), h.Z - MathF.Abs(l.Z) };
        if (d[0] <= -Edge || d[1] <= -Edge || d[2] <= -Edge) return false;   // flush counts (stacked crates line up exactly)
        Span<float> lv = stackalloc float[3] { l.X, l.Y, l.Z };
        Span<float> pv = stackalloc float[3] { lp.X, lp.Y, lp.Z };
        Span<float> hv = stackalloc float[3] { h.X, h.Y, h.Z };
        Span<float> was = stackalloc float[3];
        for (int k = 0; k < 3; k++) was[k] = hv[k] - (lv[k] < 0f ? -pv[k] : pv[k]);   // depth into the same face, a step ago
        int best = PickFace(d, was);
        if (best < 0) return false;                       // only grazing every face: touching, not in
        depth = d[best];
        float s = lv[best] < 0f ? -1f : 1f;
        normal = Vector3.Transform(best == 0 ? new Vector3(s, 0, 0) : best == 1 ? new Vector3(0, s, 0) : new Vector3(0, 0, s), b.Rotation);
        return true;
    }
    /// <summary>Two bodies. Contacts are stored with A pushed along the normal and B against it.</summary>
    void Collide(RigidBody a, RigidBody b, float dt)
    {
        if (a.Shape == BodyShape.Sphere && b.Shape == BodyShape.Sphere)
        {
            Vector3 d = a.Position - b.Position; float len = d.Length(), r = a.Radius + b.Radius;
            if (len >= r) return;
            Vector3 n = len > 1e-5f ? d / len : Vector3.UnitY;
            AddContact(a, b, b.Position + n * b.Radius, n, r - len);
            return;
        }
        if (a.Shape == BodyShape.Sphere) { (a, b) = (b, a); }      // from here on A is a box
        if (b.Shape == BodyShape.Sphere)
        {
            // The sphere's centre against the box: the closest point of the box to it.
            Vector3 l = Vector3.Transform(b.Position - a.Position, Quaternion.Conjugate(a.Rotation));
            Vector3 q = Vector3.Clamp(l, -a.HalfExtents, a.HalfExtents);
            Vector3 dl = l - q; float len = dl.Length();
            if (len >= b.Radius || len < 1e-5f) return;
            Vector3 n = Vector3.Transform(dl / len, a.Rotation);            // out of the box, toward the sphere
            AddContact(b, a, a.Position + Vector3.Transform(q, a.Rotation), n, b.Radius - len);
            return;
        }
        foreach (var lp in RigidBody.SamplePoints)
        {
            Vector3 p = a.Position + Vector3.Transform(lp * a.HalfExtents, a.Rotation);
            if (PointInBox(b, p, p - (a.VelocityAt(p) - b.VelocityAt(p)) * dt, out Vector3 n, out float depth)) AddContact(a, b, p, n, depth);
        }
        foreach (var lp in RigidBody.SamplePoints)
        {
            Vector3 p = b.Position + Vector3.Transform(lp * b.HalfExtents, b.Rotation);
            if (PointInBox(a, p, p - (b.VelocityAt(p) - a.VelocityAt(p)) * dt, out Vector3 n, out float depth)) AddContact(a, b, p, -n, depth);
        }
    }

    // ---------------------------------------------------------------- the step
    /// <summary>Advance every awake body by dt (a fixed step), in Substeps pieces.</summary>
    public void Step(float dt)
    {
        if (gridVersion != world.Version) RebuildGrid();
        if (Bodies.Count == 0) return;
        float h = dt / Substeps;
        for (int s = 0; s < Substeps; s++) Substep(h);
        foreach (var b in Bodies) b.Proxy.Bounds = b.Bounds;
    }

    void Substep(float dt)
    {
        // Forces
        foreach (var b in Bodies)
            if (!b.Asleep) b.Velocity += Gravity * dt;

        // Something walking into a sleeper wakes it.
        foreach (var b in Bodies)
            if (b.Asleep)
                foreach (var (ob, _) in Obstacles)
                    if (ob.Intersects(b.Bounds)) { b.Wake(); break; }

        // Contacts
        contacts.Clear();
        for (int i = 0; i < Bodies.Count; i++)
        {
            var a = Bodies[i];
            if (a.Asleep) continue;
            Aabb box = a.Bounds;
            Aabb reach = new(box.Min - new Vector3(0.05f), box.Max + new Vector3(0.05f));
            foreach (int k in StaticsNear(reach)) Collide(a, statics[k].Bounds, dt, Vector3.Zero);
            foreach (var (ob, ov) in Obstacles) if (ob.Intersects(reach)) Collide(a, ob, dt, ov);
        }
        for (int i = 0; i < Bodies.Count; i++)
            for (int j = i + 1; j < Bodies.Count; j++)
            {
                var a = Bodies[i]; var b = Bodies[j];
                if (a.Asleep && b.Asleep) continue;
                if (!a.Bounds.Intersects(b.Bounds)) continue;
                // A sleeper hit by something moving wakes; nudged gently, it stays put and holds like the ground.
                if (a.Asleep && b.Velocity.LengthSquared() > 0.25f) a.Wake();
                if (b.Asleep && a.Velocity.LengthSquared() > 0.25f) b.Wake();
                Collide(a, b, dt);
            }
        ContactCount = contacts.Count;

        // Prepare
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(contacts);
        for (int i = 0; i < span.Length; i++)
        {
            ref var c = ref span[i];
            var a = c.A; var b = c.B;
            bool bMoves = b != null && !b.Asleep;
            c.RA = c.Point - a.Position;
            c.RB = b != null ? c.Point - b.Position : Vector3.Zero;
            c.MassN = 1f / EffectiveMass(a, b, bMoves, c.RA, c.RB, c.Normal);
            Basis(c.Normal, out c.T1, out c.T2);
            c.MassT1 = 1f / EffectiveMass(a, b, bMoves, c.RA, c.RB, c.T1);
            c.MassT2 = 1f / EffectiveMass(a, b, bMoves, c.RA, c.RB, c.T2);
            c.Mu = b != null ? MathF.Sqrt(a.Friction * b.Friction) : a.Friction;
            float vn = Vector3.Dot(RelativeVelocity(ref c, bMoves), c.Normal);
            float e = b != null ? MathF.Max(a.Restitution, b.Restitution) : a.Restitution;
            c.Bounce = vn < -1.0f ? -e * vn : 0f;   // slow contacts don't bounce (resting stays resting)
        }

        // Solve velocities
        for (int it = 0; it < Iterations; it++)
            for (int i = 0; i < span.Length; i++)
            {
                ref var c = ref span[i];
                bool bMoves = c.B != null && !c.B.Asleep;
                Vector3 v = RelativeVelocity(ref c, bMoves);
                float dPn = c.MassN * (c.Bounce - Vector3.Dot(v, c.Normal));
                float pn0 = c.Pn; c.Pn = MathF.Max(pn0 + dPn, 0f); dPn = c.Pn - pn0;
                Apply(ref c, c.Normal * dPn, bMoves);

                v = RelativeVelocity(ref c, bMoves);
                float limit = c.Mu * c.Pn;
                float d1 = -c.MassT1 * Vector3.Dot(v, c.T1);
                float p1 = c.Pt1; c.Pt1 = Math.Clamp(p1 + d1, -limit, limit); d1 = c.Pt1 - p1;
                float d2 = -c.MassT2 * Vector3.Dot(v, c.T2);
                float p2 = c.Pt2; c.Pt2 = Math.Clamp(p2 + d2, -limit, limit); d2 = c.Pt2 - p2;
                Apply(ref c, c.T1 * d1 + c.T2 * d2, bMoves);
            }

        // Integrate
        foreach (var b in Bodies)
        {
            if (b.Asleep) continue;
            if (b.Velocity.Length() > MaxSpeed) b.Velocity = Vector3.Normalize(b.Velocity) * MaxSpeed;
            if (b.AngularVelocity.Length() > MaxSpin) b.AngularVelocity = Vector3.Normalize(b.AngularVelocity) * MaxSpin;
            b.Position += b.Velocity * dt;
            Vector3 w = b.AngularVelocity;
            Quaternion spin = new Quaternion(w.X, w.Y, w.Z, 0f) * b.Rotation;
            b.Rotation = Quaternion.Normalize(new Quaternion(
                b.Rotation.X + spin.X * 0.5f * dt, b.Rotation.Y + spin.Y * 0.5f * dt,
                b.Rotation.Z + spin.Z * 0.5f * dt, b.Rotation.W + spin.W * 0.5f * dt));
        }

        // Push out of what's still overlapping (positions only: no energy added, so nothing bounces off the ground).
        // Each body's contacts share its push, so eight corners on the floor lift it once, not eight times.
        foreach (var b in Bodies) b.ContactsNow = 0;
        foreach (ref var c in span) { c.A.ContactsNow++; if (c.B != null) c.B.ContactsNow++; }
        for (int i = 0; i < span.Length; i++)
        {
            ref var c = ref span[i];
            float corr = MathF.Max(c.Depth - 0.004f, 0f) * 0.5f;
            if (corr <= 0f) continue;
            bool bMoves = c.B != null && !c.B.Asleep;
            float wa = c.A.InvMass, wb = bMoves ? c.B!.InvMass : 0f;
            if (wa + wb <= 0f) continue;
            c.A.Position += c.Normal * (corr * 2f * wa / (wa + wb) / Math.Max(1, c.A.ContactsNow));
            if (bMoves) c.B!.Position -= c.Normal * (corr * 2f * wb / (wa + wb) / Math.Max(1, c.B!.ContactsNow));
        }

        // Sleep
        foreach (var b in Bodies)
        {
            if (b.Asleep) continue;
            if (b.Velocity.Length() < SleepSpeed && b.AngularVelocity.Length() < SleepSpin)
            {
                b.SleepTimer += dt;
                if (b.SleepTimer >= SleepTime) { b.Asleep = true; b.Velocity = Vector3.Zero; b.AngularVelocity = Vector3.Zero; }
            }
            else b.SleepTimer = 0f;
        }
    }

    static float EffectiveMass(RigidBody a, RigidBody? b, bool bMoves, Vector3 ra, Vector3 rb, Vector3 n)
    {
        float k = a.InvMass + Vector3.Dot(n, Vector3.Cross(a.InvInertiaTimes(Vector3.Cross(ra, n)), ra));
        if (bMoves) k += b!.InvMass + Vector3.Dot(n, Vector3.Cross(b.InvInertiaTimes(Vector3.Cross(rb, n)), rb));
        return MathF.Max(k, 1e-6f);
    }

    static Vector3 RelativeVelocity(ref Contact c, bool bMoves)
    {
        Vector3 va = c.A.Velocity + Vector3.Cross(c.A.AngularVelocity, c.RA);
        Vector3 vb = bMoves ? c.B!.Velocity + Vector3.Cross(c.B.AngularVelocity, c.RB) : c.OtherVelocity;
        return va - vb;
    }

    static void Apply(ref Contact c, Vector3 p, bool bMoves)
    {
        c.A.Velocity += p * c.A.InvMass;
        c.A.AngularVelocity += c.A.InvInertiaTimes(Vector3.Cross(c.RA, p));
        if (!bMoves) return;
        c.B!.Velocity -= p * c.B.InvMass;
        c.B.AngularVelocity -= c.B.InvInertiaTimes(Vector3.Cross(c.RB, p));
    }

    static void Basis(Vector3 n, out Vector3 t1, out Vector3 t2)
    {
        t1 = MathF.Abs(n.X) > 0.57f ? Vector3.Normalize(new Vector3(n.Y, -n.X, 0f)) : Vector3.Normalize(new Vector3(0f, n.Z, -n.Y));
        t2 = Vector3.Cross(n, t1);
    }
}
