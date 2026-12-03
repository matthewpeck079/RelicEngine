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

    // Jointed bodies (a ragdoll's parts). Props leave all of these at their defaults.
    public int Group;                  // not 0: never collides with bodies of the same group; the group sleeps and wakes as one
    public bool IgnoreObstacles;       // the kinematic obstacles (the player's box) don't push it
    public bool NeverSleep;            // being driven (motors on): its group never goes to sleep
    public float LinearDamping, AngularDamping;   // fraction of speed lost a second (air drag, joint friction)

    /// <summary>Bodies joined to this one (they overlap at the joint, so they never collide with it).</summary>
    internal readonly List<RigidBody> Joined = new();

    /// <summary>Pinned in place (infinite mass): something a joint can hang from or a hand can hold.</summary>
    public bool Fixed { get; private set; }
    public void MakeFixed() { Fixed = true; InvMass = 0f; invInertiaLocal = Vector3.Zero; Velocity = Vector3.Zero; AngularVelocity = Vector3.Zero; }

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
        if (Fixed) return;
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
            if (inertiaFloor > 0f)
            {
                // Inverse inertia capped at 1/floor of the smallest one (the largest inertia's axis).
                float cap = MathF.Min(invInertiaLocal.X, MathF.Min(invInertiaLocal.Y, invInertiaLocal.Z)) / inertiaFloor;
                invInertiaLocal = Vector3.Min(invInertiaLocal, new Vector3(cap));
            }
        }
    }

    float inertiaFloor;

    /// <summary>
    /// No axis's inertia below this fraction of the largest. A thin limb has almost none about its length and spins
    /// wildly when a joint pulls on it; a floor of ~0.2 keeps jointed chains calm. 0 (props) = the exact box.
    /// </summary>
    public void SetInertiaFloor(float fraction) { inertiaFloor = Math.Clamp(fraction, 0f, 1f); SetMass(Mass); }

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

/// <summary>How a joint lets its two bodies turn.</summary>
public enum JointKind { Ball, Hinge }

/// <summary>
/// Two bodies pinned together at a point (a shoulder, a hip, a knee). Ball: they turn freely up to MaxBend from how
/// they sat when joined. Hinge: only about HingeAxis, between MinAngle and MaxAngle. A motor can drive the joint
/// toward a target turn (Target, B relative to A) with limited torque: a powered ragdoll's muscles.
/// </summary>
public sealed class Joint
{
    public readonly RigidBody A, B;
    public readonly Vector3 LocalA, LocalB;   // the pivot, in each body's own frame
    public readonly Quaternion Rest;          // B's turn relative to A when joined: conj(A.Rotation) · B.Rotation
    public JointKind Kind = JointKind.Ball;
    public Vector3 HingeAxis = Vector3.UnitX; // hinge: the axis, in A's frame
    public float MaxBend = MathF.PI;          // ball: radians from Rest
    public float MinAngle = -MathF.PI, MaxAngle = MathF.PI;   // hinge: radians about the axis from Rest

    // The motor (off while MotorTorque is 0): pulls B's turn relative to A toward Target.
    public Quaternion Target;
    public float MotorTorque;                 // the most it can push (N·m)
    public float MotorStiffness = 12f;        // how fast it closes the gap (1/s): turn speed = gap angle × this

    /// <summary>Join a and b at a world point, as they sit now.</summary>
    public Joint(RigidBody a, RigidBody b, Vector3 worldPivot)
    {
        A = a; B = b;
        LocalA = Vector3.Transform(worldPivot - a.Position, Quaternion.Conjugate(a.Rotation));
        LocalB = Vector3.Transform(worldPivot - b.Position, Quaternion.Conjugate(b.Rotation));
        Rest = Quaternion.Normalize(Quaternion.Conjugate(a.Rotation) * b.Rotation);
        Target = Rest;
    }

    /// <summary>B's turn relative to A now (same form as Rest and Target).</summary>
    public Quaternion Relative => Quaternion.Normalize(Quaternion.Conjugate(A.Rotation) * B.Rotation);

    /// <summary>How far the two pivot points have drifted apart (m): 0 for a perfect joint.</summary>
    public float Gap => Vector3.Distance(A.Position + Vector3.Transform(LocalA, A.Rotation), B.Position + Vector3.Transform(LocalB, B.Rotation));

    // Solver state for one substep.
    internal Vector3 RA, RB, PointImpulse, MotorImpulse, T1, T2, PointBias, MotorGoal;
    internal Mat3 PointMass, AngularMass;
    internal float LimitImpulse, LimitMass, AlignMass1, AlignMass2, LimitBias, AlignBias1, AlignBias2, MotorCap;
    internal Vector3 LimitAxis;
    internal int LimitSide;                   // 0 none, -1 at the low end (may only grow), +1 at the high end (may only shrink)
}

/// <summary>A 3x3 matrix by columns (joint effective masses).</summary>
internal readonly struct Mat3
{
    public readonly Vector3 C0, C1, C2;
    public Mat3(Vector3 c0, Vector3 c1, Vector3 c2) { C0 = c0; C1 = c1; C2 = c2; }
    public Vector3 Times(Vector3 v) => C0 * v.X + C1 * v.Y + C2 * v.Z;

    /// <summary>The inverse (by its rows: the columns' cross products over the determinant), as columns again.</summary>
    public Mat3 Inverse()
    {
        Vector3 r0 = Vector3.Cross(C1, C2), r1 = Vector3.Cross(C2, C0), r2 = Vector3.Cross(C0, C1);
        float det = Vector3.Dot(C0, r0);
        if (MathF.Abs(det) < 1e-12f) return new Mat3(Vector3.Zero, Vector3.Zero, Vector3.Zero);
        float k = 1f / det;
        r0 *= k; r1 *= k; r2 *= k;
        return new Mat3(new Vector3(r0.X, r1.X, r2.X), new Vector3(r0.Y, r1.Y, r2.Y), new Vector3(r0.Z, r1.Z, r2.Z));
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
        foreach (var j in Joints.Where(j => j.A == b || j.B == b).ToList()) RemoveJoint(j);
    }

    /// <summary>The joints between bodies (a ragdoll's shoulders, hips, knees...).</summary>
    public readonly List<Joint> Joints = new();

    public Joint AddJoint(Joint j)
    {
        Joints.Add(j);
        j.A.Joined.Add(j.B);
        j.B.Joined.Add(j.A);
        return j;
    }

    public void RemoveJoint(Joint j)
    {
        if (!Joints.Remove(j)) return;
        j.A.Joined.Remove(j.B);
        j.B.Joined.Remove(j.A);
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
            if (!b.Asleep && !b.Fixed) b.Velocity += Gravity * dt;

        // Something walking into a sleeper wakes it.
        foreach (var b in Bodies)
            if (b.Asleep && !b.IgnoreObstacles)
                foreach (var (ob, _) in Obstacles)
                    if (ob.Intersects(b.Bounds)) { b.Wake(); break; }
        WakeGroups();

        // Contacts
        contacts.Clear();
        for (int i = 0; i < Bodies.Count; i++)
        {
            var a = Bodies[i];
            if (a.Asleep || a.Fixed) continue;
            Aabb box = a.Bounds;
            Aabb reach = new(box.Min - new Vector3(0.05f), box.Max + new Vector3(0.05f));
            foreach (int k in StaticsNear(reach)) Collide(a, statics[k].Bounds, dt, Vector3.Zero);
            if (!a.IgnoreObstacles)
                foreach (var (ob, ov) in Obstacles)
                    if (ob.Intersects(reach))
                    {
                        int first = contacts.Count;
                        Collide(a, ob, dt, ov);
                        // An obstacle (the player) never presses things down from its feet: a prop tipped by a push lifts
                        // its near bottom edge into the bottom of the player's box, and that contact's friction pinned it.
                        for (int k = contacts.Count - 1; k >= first; k--) if (contacts[k].Normal.Y < -0.5f) contacts.RemoveAt(k);
                    }
        }
        for (int i = 0; i < Bodies.Count; i++)
            for (int j = i + 1; j < Bodies.Count; j++)
            {
                var a = Bodies[i]; var b = Bodies[j];
                if (a.Asleep && b.Asleep) continue;
                if (a.Group != 0 && a.Group == b.Group) continue;   // a ragdoll's own parts overlap at the joints: never collide
                if (a.Joined.Contains(b)) continue;                 // nor do any two bodies joined together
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

        foreach (var j in Joints) PrepareJoint(j, dt);

        // Solve velocities
        for (int it = 0; it < Iterations; it++)
        {
            foreach (var j in Joints) SolveJoint(j);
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
        }

        // Integrate
        foreach (var b in Bodies)
        {
            if (b.Asleep || b.Fixed) continue;
            if (b.LinearDamping > 0f) b.Velocity *= 1f / (1f + b.LinearDamping * dt);
            if (b.AngularDamping > 0f) b.AngularVelocity *= 1f / (1f + b.AngularDamping * dt);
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

        // Joints pulled back together in position too (velocities alone let a chain stretch a little each step).
        for (int pass = 0; pass < 2; pass++)
            foreach (var j in Joints) ProjectJoint(j);

        // Sleep. A body in a group (a ragdoll) sleeps only when its whole group is still, and never while driven.
        foreach (var b in Bodies)
        {
            if (b.Asleep) continue;
            if (b.Velocity.Length() < SleepSpeed && b.AngularVelocity.Length() < SleepSpin)
            {
                b.SleepTimer += dt;
                if (b.SleepTimer >= SleepTime && b.Group == 0 && !b.NeverSleep) { b.Asleep = true; b.Velocity = Vector3.Zero; b.AngularVelocity = Vector3.Zero; }
            }
            else b.SleepTimer = 0f;
        }
        SleepGroups();
    }

    // ---------------------------------------------------------------- groups (a ragdoll sleeps and wakes as one)
    readonly Dictionary<int, bool> groupFlag = new();

    /// <summary>Any part of a group awake: all of it wakes (a sleeping thigh would pin the shin like the ground).</summary>
    void WakeGroups()
    {
        groupFlag.Clear();
        foreach (var b in Bodies)
            if (b.Group != 0 && !b.Asleep) groupFlag[b.Group] = true;
        foreach (var b in Bodies)
            if (b.Group != 0 && b.Asleep && groupFlag.ContainsKey(b.Group)) b.Wake();
    }

    /// <summary>A group goes to sleep together, once every part has been still long enough and none is driven.</summary>
    void SleepGroups()
    {
        groupFlag.Clear();
        foreach (var b in Bodies)
            if (b.Group != 0)
            {
                bool still = !b.NeverSleep && (b.Asleep || b.SleepTimer >= SleepTime);
                groupFlag[b.Group] = groupFlag.TryGetValue(b.Group, out bool all) ? all && still : still;
            }
        foreach (var b in Bodies)
            if (b.Group != 0 && !b.Asleep && groupFlag[b.Group]) { b.Asleep = true; b.Velocity = Vector3.Zero; b.AngularVelocity = Vector3.Zero; }
    }

    // ---------------------------------------------------------------- joints
    const float JointBias = 0.2f;   // fraction of a joint's error fixed a step through velocity (the rest: ProjectJoint)

    Mat3 AngularMassOf(RigidBody a, RigidBody b)
        => new Mat3(a.InvInertiaTimes(Vector3.UnitX) + b.InvInertiaTimes(Vector3.UnitX),
                    a.InvInertiaTimes(Vector3.UnitY) + b.InvInertiaTimes(Vector3.UnitY),
                    a.InvInertiaTimes(Vector3.UnitZ) + b.InvInertiaTimes(Vector3.UnitZ)).Inverse();

    static Mat3 PointMassOf(RigidBody a, RigidBody b, Vector3 ra, Vector3 rb)
    {
        // How the pivot's relative velocity answers a unit push along each axis: K; the effective mass is K⁻¹.
        Vector3 Col(Vector3 e) => e * (a.InvMass + b.InvMass)
            + Vector3.Cross(a.InvInertiaTimes(Vector3.Cross(ra, e)), ra)
            + Vector3.Cross(b.InvInertiaTimes(Vector3.Cross(rb, e)), rb);
        return new Mat3(Col(Vector3.UnitX), Col(Vector3.UnitY), Col(Vector3.UnitZ)).Inverse();
    }

    static float AngularMassAlong(RigidBody a, RigidBody b, Vector3 n)
        => 1f / MathF.Max(Vector3.Dot(n, a.InvInertiaTimes(n)) + Vector3.Dot(n, b.InvInertiaTimes(n)), 1e-9f);

    /// <summary>The turn from Rest to now (in the frame A·Rest): shortest way round.</summary>
    static Quaternion Deviation(Joint j)
    {
        var d = Quaternion.Normalize(Quaternion.Conjugate(j.Rest) * j.Relative);
        return d.W < 0f ? new Quaternion(-d.X, -d.Y, -d.Z, -d.W) : d;
    }

    void PrepareJoint(Joint j, float dt)
    {
        var a = j.A; var b = j.B;
        j.RA = Vector3.Transform(j.LocalA, a.Rotation);
        j.RB = Vector3.Transform(j.LocalB, b.Rotation);
        j.PointMass = PointMassOf(a, b, j.RA, j.RB);
        j.AngularMass = AngularMassOf(a, b);
        j.PointImpulse = Vector3.Zero; j.MotorImpulse = Vector3.Zero;
        j.LimitImpulse = 0f;
        j.LimitSide = 0;

        Quaternion frame = a.Rotation * j.Rest;   // the frame the deviation is measured in
        Quaternion dev = Deviation(j);
        if (j.Kind == JointKind.Hinge)
        {
            // Keep B's copy of the axis on A's: two directions across the axis may not turn.
            Vector3 axisA = Vector3.Normalize(Vector3.Transform(j.HingeAxis, a.Rotation));
            Vector3 axisB = Vector3.Normalize(Vector3.Transform(Vector3.Transform(j.HingeAxis, Quaternion.Conjugate(j.Rest)), b.Rotation));
            Basis(axisA, out j.T1, out j.T2);
            j.AlignMass1 = AngularMassAlong(a, b, j.T1);
            j.AlignMass2 = AngularMassAlong(a, b, j.T2);
            Vector3 err = Vector3.Cross(axisA, axisB);            // the turn that took B's axis off A's
            j.LimitAxis = axisA;
            // The hinge angle: the deviation's twist about the axis (in the deviation's own frame).
            Vector3 axisDev = Vector3.Normalize(Vector3.Transform(j.HingeAxis, Quaternion.Conjugate(j.Rest)));
            float angle = 2f * MathF.Atan2(Vector3.Dot(new Vector3(dev.X, dev.Y, dev.Z), axisDev), dev.W);
            if (angle < j.MinAngle) { j.LimitSide = -1; j.LimitBias = (j.MinAngle - angle) * JointBias / dt; }
            else if (angle > j.MaxAngle) { j.LimitSide = 1; j.LimitBias = (j.MaxAngle - angle) * JointBias / dt; }
            j.LimitMass = AngularMassAlong(a, b, axisA);
            j.AlignBias1 = -Vector3.Dot(err, j.T1) * JointBias / dt;
            j.AlignBias2 = -Vector3.Dot(err, j.T2) * JointBias / dt;
        }
        else
        {
            float angle = 2f * MathF.Acos(Math.Clamp(dev.W, -1f, 1f));
            if (angle > j.MaxBend)
            {
                Vector3 axis = Vector3.Normalize(new Vector3(dev.X, dev.Y, dev.Z));
                j.LimitAxis = Vector3.Normalize(Vector3.Transform(axis, frame));
                j.LimitSide = 1;
                j.LimitBias = (j.MaxBend - angle) * JointBias / dt;
                j.LimitMass = AngularMassAlong(a, b, j.LimitAxis);
            }
        }
        j.PointBias = (b.Position + j.RB - a.Position - j.RA) * (JointBias / dt);
        j.MotorGoal = MotorGoalOf(j);
        j.MotorCap = j.MotorTorque * dt;
    }

    /// <summary>The relative turn speed (B minus A) the motor wants: toward Target, gap angle × stiffness.</summary>
    static Vector3 MotorGoalOf(Joint j)
    {
        if (j.MotorTorque <= 0f) return Vector3.Zero;
        var e = Quaternion.Normalize(j.Target * Quaternion.Conjugate(j.Relative));   // in A's frame
        if (e.W < 0f) e = new Quaternion(-e.X, -e.Y, -e.Z, -e.W);
        float s = MathF.Sqrt(MathF.Max(1f - e.W * e.W, 0f));
        if (s < 1e-6f) return Vector3.Zero;
        float angle = 2f * MathF.Acos(Math.Clamp(e.W, -1f, 1f));
        Vector3 axis = Vector3.Transform(new Vector3(e.X, e.Y, e.Z) / s, j.A.Rotation);
        return axis * (angle * j.MotorStiffness);
    }

    static void ApplyAngular(Joint j, Vector3 impulse)
    {
        j.A.AngularVelocity -= j.A.InvInertiaTimes(impulse);
        j.B.AngularVelocity += j.B.InvInertiaTimes(impulse);
    }

    void SolveJoint(Joint j)
    {
        var a = j.A; var b = j.B;
        if (a.Asleep && b.Asleep) return;

        // The motor first, so the hard limits get the last word.
        if (j.MotorTorque > 0f)
        {
            Vector3 rel = b.AngularVelocity - a.AngularVelocity;
            Vector3 imp = j.AngularMass.Times(j.MotorGoal - rel);
            Vector3 old = j.MotorImpulse, total = old + imp;
            float cap = j.MotorCap;
            if (total.Length() > cap) total = Vector3.Normalize(total) * cap;
            j.MotorImpulse = total;
            ApplyAngular(j, total - old);
        }

        if (j.Kind == JointKind.Hinge)
        {
            Vector3 rel = b.AngularVelocity - a.AngularVelocity;
            float l1 = j.AlignMass1 * (j.AlignBias1 - Vector3.Dot(rel, j.T1));
            float l2 = j.AlignMass2 * (j.AlignBias2 - Vector3.Dot(rel, j.T2));
            ApplyAngular(j, j.T1 * l1 + j.T2 * l2);
        }

        if (j.LimitSide != 0)
        {
            // At the high end the angle may only shrink (relative turn along the axis ≤ bias); at the low end only grow.
            Vector3 rel = b.AngularVelocity - a.AngularVelocity;
            float l = j.LimitMass * (j.LimitBias - Vector3.Dot(rel, j.LimitAxis));
            float old = j.LimitImpulse;
            j.LimitImpulse = j.LimitSide > 0 ? MathF.Min(old + l, 0f) : MathF.Max(old + l, 0f);
            ApplyAngular(j, j.LimitAxis * (j.LimitImpulse - old));
        }

        // The pivot: B's point and A's point move together.
        {
            Vector3 vA = a.Velocity + Vector3.Cross(a.AngularVelocity, j.RA);
            Vector3 vB = b.Velocity + Vector3.Cross(b.AngularVelocity, j.RB);
            Vector3 imp = j.PointMass.Times(-(vB - vA) - j.PointBias);
            j.PointImpulse += imp;
            a.Velocity -= imp * a.InvMass;
            a.AngularVelocity -= a.InvInertiaTimes(Vector3.Cross(j.RA, imp));
            b.Velocity += imp * b.InvMass;
            b.AngularVelocity += b.InvInertiaTimes(Vector3.Cross(j.RB, imp));
        }
    }

    /// <summary>Move the two bodies so the pivot points meet again (positions only, no energy added).</summary>
    static void ProjectJoint(Joint j)
    {
        var a = j.A; var b = j.B;
        if (a.Asleep && b.Asleep) return;
        Vector3 ra = Vector3.Transform(j.LocalA, a.Rotation), rb = Vector3.Transform(j.LocalB, b.Rotation);
        Vector3 gap = b.Position + rb - a.Position - ra;
        if (gap.LengthSquared() < 1e-10f) return;
        Vector3 p = PointMassOf(a, b, ra, rb).Times(-gap) * 0.8f;
        a.Position -= p * a.InvMass;
        b.Position += p * b.InvMass;
        a.Rotation = Turn(a.Rotation, -a.InvInertiaTimes(Vector3.Cross(ra, p)));
        b.Rotation = Turn(b.Rotation, b.InvInertiaTimes(Vector3.Cross(rb, p)));
    }

    /// <summary>A rotation turned by a small rotation vector (radians, world).</summary>
    static Quaternion Turn(Quaternion q, Vector3 w)
    {
        Quaternion spin = new Quaternion(w.X, w.Y, w.Z, 0f) * q;
        return Quaternion.Normalize(new Quaternion(q.X + spin.X * 0.5f, q.Y + spin.Y * 0.5f, q.Z + spin.Z * 0.5f, q.W + spin.W * 0.5f));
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
