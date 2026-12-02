using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// A character's body as real physics: eleven rigid parts (pelvis, torso, head, upper and lower arms and legs)
/// joined at the hips, knees, shoulders, elbows, neck and waist, built from the rig's pose at that moment so it
/// carries on from exactly where the animation was. Knees and elbows are hinges with their real range; the rest are
/// ball joints with limits. The parts never collide with each other, sleep and wake as one, and aren't pushed by
/// the player. Its pose is written back into a CharacterRig for drawing (the same drawing, the same skinned model).
///
/// Each joint has a motor (off until Drive is called): stage 3, the powered ragdoll, pulls the body toward a
/// target pose with limited strength, which is what makes it react like a person instead of a dropped puppet.
/// </summary>
public sealed class Ragdoll
{
    public enum Part { Pelvis, Torso, Head, UpperArmR, ForearmR, UpperArmL, ForearmL, ThighR, ShinR, ThighL, ShinL }
    public const int PartCount = 11;

    static int nextGroup = 1;

    readonly RigidWorld world;
    readonly float s;                       // the rig's scale: every length is the rig's own times this
    readonly int group;                     // its parts' collision group (they never collide with each other)
    public readonly RigidBody[] Bodies = new RigidBody[PartCount];
    public readonly List<Joint> Joints = new();
    readonly Vector3 footLocalR, footLocalL;   // each foot's direction in its shin's frame
    readonly Vector3[] prevPos = new Vector3[PartCount];
    readonly Quaternion[] prevRot = new Quaternion[PartCount];

    public RigidBody this[Part p] => Bodies[(int)p];
    public bool Removed { get; private set; }

    /// <summary>Build it in the world from a rig's current pose, every part moving at `velocity`.</summary>
    public Ragdoll(RigidWorld world, in RigPose p, float scale, Vector3 velocity)
    {
        this.world = world;
        s = scale;
        group = nextGroup++;

        Vector3 hipAxis = Safe(p.HipR - p.HipL, p.BodyRight);
        Add(Part.Pelvis, Box(p.Pelvis, hipAxis, p.HipsUp, new Vector3(CharacterRig.HipHalf + 0.05f, 0.09f, 0.1f) * s, 11f));
        Add(Part.Torso, Limb(p.Pelvis, p.Chest, p.BodyRight, 0.16f, 0.1f, 25f));
        Add(Part.Head, Sphere(p.Head, Safe(p.Head - p.Neck, p.BodyUp), p.HeadRight, CharacterRig.HeadR * 1.15f * s, 5f));
        Add(Part.UpperArmR, Limb(p.ShR, p.ElR, Vector3.Cross(p.BendHR, p.ElR - p.ShR), 0.05f, 0.05f, 2.5f));
        Add(Part.ForearmR, Limb(p.ElR, p.WrR + Safe(p.WrR - p.ElR, -Vector3.UnitY) * 0.08f * s, Vector3.Cross(p.BendHR, p.ElR - p.ShR), 0.045f, 0.045f, 2f));
        Add(Part.UpperArmL, Limb(p.ShL, p.ElL, Vector3.Cross(p.BendHL, p.ElL - p.ShL), 0.05f, 0.05f, 2.5f));
        Add(Part.ForearmL, Limb(p.ElL, p.WrL + Safe(p.WrL - p.ElL, -Vector3.UnitY) * 0.08f * s, Vector3.Cross(p.BendHL, p.ElL - p.ShL), 0.045f, 0.045f, 2f));
        Add(Part.ThighR, Limb(p.HipR, p.KneeR, Vector3.Cross(p.BendFR, p.KneeR - p.HipR), 0.075f, 0.075f, 9f));
        Add(Part.ShinR, Limb(p.KneeR, p.AnkleR, Vector3.Cross(p.BendFR, p.KneeR - p.HipR), 0.055f, 0.06f, 5f));
        Add(Part.ThighL, Limb(p.HipL, p.KneeL, Vector3.Cross(p.BendFL, p.KneeL - p.HipL), 0.075f, 0.075f, 9f));
        Add(Part.ShinL, Limb(p.KneeL, p.AnkleL, Vector3.Cross(p.BendFL, p.KneeL - p.HipL), 0.055f, 0.06f, 5f));
        footLocalR = Vector3.Transform(Safe(p.FootDirR, Vector3.UnitZ), Quaternion.Conjugate(this[Part.ShinR].Rotation));
        footLocalL = Vector3.Transform(Safe(p.FootDirL, Vector3.UnitZ), Quaternion.Conjugate(this[Part.ShinL].Rotation));

        foreach (var b in Bodies)
        {
            b.Group = group;
            b.IgnoreObstacles = true;
            b.Friction = 0.8f;
            b.Restitution = 0.05f;
            b.LinearDamping = 0.05f;
            b.AngularDamping = 1.0f;
            b.SetInertiaFloor(0.25f);
            b.Velocity = velocity;
            b.Tag = "ragdoll";
            b.Proxy.Solid = false;   // the player walks through a body (and the bullets' targets are the characters' own colliders)
            world.Add(b);
        }

        Ball(Part.Pelvis, Part.Torso, p.Pelvis, 0.75f);
        Ball(Part.Torso, Part.Head, p.Neck, 0.8f);
        Ball(Part.Torso, Part.UpperArmR, p.ShR, 2.1f);
        Ball(Part.Torso, Part.UpperArmL, p.ShL, 2.1f);
        Ball(Part.Pelvis, Part.ThighR, p.HipR, 1.6f);
        Ball(Part.Pelvis, Part.ThighL, p.HipL, 1.6f);
        Hinge(Part.UpperArmR, Part.ForearmR, p.ElR, p.BendHR, 2.5f);
        Hinge(Part.UpperArmL, Part.ForearmL, p.ElL, p.BendHL, 2.5f);
        Hinge(Part.ThighR, Part.ShinR, p.KneeR, p.BendFR, 2.5f);
        Hinge(Part.ThighL, Part.ShinL, p.KneeL, p.BendFL, 2.5f);
        SavePrevious();
    }

    // ---------------------------------------------------------------- building
    void Add(Part part, RigidBody b) => Bodies[(int)part] = b;

    static Vector3 Safe(Vector3 v, Vector3 fallback) => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : Vector3.Normalize(fallback);

    /// <summary>The turn whose local Y is `up` and local X is `side` (made square to up).</summary>
    static Quaternion Frame(Vector3 up, Vector3 side)
    {
        Vector3 y = Safe(up, Vector3.UnitY);
        Vector3 x = side - y * Vector3.Dot(side, y);
        x = x.LengthSquared() > 1e-8f ? Vector3.Normalize(x) : Safe(Vector3.Cross(y, MathF.Abs(y.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ), Vector3.UnitX);
        Vector3 z = Vector3.Cross(x, y);
        var m = new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }

    static RigidBody Box(Vector3 center, Vector3 side, Vector3 up, Vector3 half, float mass)
        => new(BodyShape.Box, half, mass) { Position = center, Rotation = Frame(up, side) };

    RigidBody Limb(Vector3 from, Vector3 to, Vector3 side, float halfWidth, float halfDepth, float mass)
    {
        float len = MathF.Max(Vector3.Distance(from, to), 0.05f);
        return new RigidBody(BodyShape.Box, new Vector3(halfWidth * s, len / 2f, halfDepth * s), mass)
        {
            Position = (from + to) / 2f,
            Rotation = Frame(to - from, side),
        };
    }

    static RigidBody Sphere(Vector3 center, Vector3 up, Vector3 side, float radius, float mass)
        => new(BodyShape.Sphere, new Vector3(radius), mass) { Position = center, Rotation = Frame(up, side) };

    void Ball(Part a, Part b, Vector3 pivot, float maxBend)
        => Joints.Add(world.AddJoint(new Joint(this[a], this[b], pivot) { MaxBend = maxBend }));

    /// <summary>
    /// A knee or elbow: turns only about the limb's side axis, from straight to `maxBend`. The joint's angle counts
    /// from how it's bent right now, so the limits are set relative to that; which way is "bending" is found by
    /// turning the lower part a little and seeing whether it swings away from the knee's (elbow's) pointing side.
    /// </summary>
    void Hinge(Part upper, Part lower, Vector3 pivot, Vector3 bendSide, float maxBend)
    {
        var a = this[upper]; var b = this[lower];
        Vector3 upDir = Vector3.Transform(Vector3.UnitY, a.Rotation), lowDir = Vector3.Transform(Vector3.UnitY, b.Rotation);
        Vector3 axis = Vector3.Transform(Vector3.UnitX, a.Rotation);
        float bent = MathF.Acos(Math.Clamp(Vector3.Dot(upDir, lowDir), -1f, 1f));
        Vector3 nudged = Vector3.Transform(lowDir, Quaternion.CreateFromAxisAngle(axis, 0.05f));
        bool positiveBends = Vector3.Dot(nudged - lowDir, -bendSide) > 0f;
        var j = new Joint(a, b, pivot) { Kind = JointKind.Hinge, HingeAxis = Vector3.UnitX };
        if (positiveBends) { j.MinAngle = -bent - 0.02f; j.MaxAngle = maxBend - bent; }
        else { j.MinAngle = bent - maxBend; j.MaxAngle = bent + 0.02f; }
        Joints.Add(world.AddJoint(j));
    }

    // ---------------------------------------------------------------- muscles (the powered ragdoll)
    // How strong each joint's muscle is at full tone (N·m), in the order the joints were made: waist, neck, shoulders,
    // hips, elbows, knees. A torso held upright needs about 25 kg × 20 × 0.24 m ≈ 120 at the waist.
    static readonly float[] FullTorque = { 260f, 45f, 60f, 60f, 260f, 260f, 40f, 40f, 210f, 210f };

    /// <summary>Each part's turn in a pose, made the same way the parts were (limb along Y, its side along X).</summary>
    static Quaternion[] PartTurns(in RigPose p)
    {
        var q = new Quaternion[PartCount];
        q[(int)Part.Pelvis] = Frame(p.HipsUp, Safe(p.HipR - p.HipL, p.BodyRight));
        q[(int)Part.Torso] = Frame(p.Chest - p.Pelvis, p.BodyRight);
        q[(int)Part.Head] = Frame(p.Head - p.Neck, p.HeadRight);
        q[(int)Part.UpperArmR] = Frame(p.ElR - p.ShR, Vector3.Cross(p.BendHR, p.ElR - p.ShR));
        q[(int)Part.ForearmR] = Frame(p.WrR - p.ElR, Vector3.Cross(p.BendHR, p.ElR - p.ShR));
        q[(int)Part.UpperArmL] = Frame(p.ElL - p.ShL, Vector3.Cross(p.BendHL, p.ElL - p.ShL));
        q[(int)Part.ForearmL] = Frame(p.WrL - p.ElL, Vector3.Cross(p.BendHL, p.ElL - p.ShL));
        q[(int)Part.ThighR] = Frame(p.KneeR - p.HipR, Vector3.Cross(p.BendFR, p.KneeR - p.HipR));
        q[(int)Part.ShinR] = Frame(p.AnkleR - p.KneeR, Vector3.Cross(p.BendFR, p.KneeR - p.HipR));
        q[(int)Part.ThighL] = Frame(p.KneeL - p.HipL, Vector3.Cross(p.BendFL, p.KneeL - p.HipL));
        q[(int)Part.ShinL] = Frame(p.AnkleL - p.KneeL, Vector3.Cross(p.BendFL, p.KneeL - p.HipL));
        return q;
    }

    /// <summary>
    /// Muscles on: every joint pulls toward how it sits in `target`, with `tone` of its full strength (0 = limp).
    /// Limited strength is the point: a hit or a fall still moves the body; the muscles only fight back.
    /// </summary>
    public void Drive(in RigPose target, float tone, float stiffness = 12f)
    {
        tone = MathF.Max(tone, 0f);
        var turns = PartTurns(target);
        for (int i = 0; i < Joints.Count; i++)
        {
            var j = Joints[i];
            int a = Array.IndexOf(Bodies, j.A), b = Array.IndexOf(Bodies, j.B);
            j.Target = Quaternion.Normalize(Quaternion.Conjugate(turns[a]) * turns[b]);
            j.MotorTorque = FullTorque[i] * tone;
            j.MotorStiffness = stiffness;
        }
        if (root != null && tone > 0f)
        {
            root.Target = turns[(int)Part.Pelvis];   // the anchor never turns: the pelvis's own turn is the target
            root.MotorTorque = 600f * tone;
            root.MotorStiffness = stiffness;
        }
        foreach (var body in Bodies) body.NeverSleep = tone > 0f;
    }

    /// <summary>Muscles off: a limp body.</summary>
    public void Relax()
    {
        foreach (var j in Joints) j.MotorTorque = 0f;
        if (root != null) root.MotorTorque = 0f;
        foreach (var body in Bodies) body.NeverSleep = false;
    }

    // The root pin: while a living character flinches, its hips stay held where the character is standing
    // (a fixed body moved each frame, joined to the pelvis), so the hit moves the body but doesn't knock it over.
    RigidBody? anchor;
    Joint? root;

    /// <summary>Hold the pelvis at this point (moved there each call), until Unpin.</summary>
    public void Pin(Vector3 pelvisAt)
    {
        if (anchor == null)
        {
            anchor = world.Add(new RigidBody(BodyShape.Sphere, new Vector3(0.05f), 1f) { Position = pelvisAt, Tag = "ragdoll-pin", IgnoreObstacles = true, Group = group });
            anchor.Proxy.Solid = false;
            anchor.MakeFixed();
            root = world.AddJoint(new Joint(anchor, this[Part.Pelvis], this[Part.Pelvis].Position));
        }
        anchor.Position = pelvisAt;
    }

    /// <summary>Let go of the pelvis (it falls with the rest).</summary>
    public void Unpin()
    {
        if (anchor == null) return;
        world.Remove(anchor);   // takes the root joint with it
        anchor = null;
        root = null;
    }

    /// <summary>
    /// A protective pose for a fall: the creation pose with both arms reaching forward and down the way the body is
    /// going (hands out to break the fall), the rest held as it was.
    /// </summary>
    public static RigPose Brace(in RigPose from, Vector3 fallDirection)
    {
        var p = from;
        Vector3 fall = new(fallDirection.X, 0f, fallDirection.Z);
        fall = fall.LengthSquared() > 1e-4f ? Vector3.Normalize(fall) : Safe(Vector3.Cross(p.BodyRight, Vector3.UnitY), Vector3.UnitZ);
        Vector3 reach = Safe(fall * 0.8f - Vector3.UnitY * 0.45f, Vector3.UnitZ);
        p.ElR = p.ShR + Safe(reach + p.BodyRight * 0.25f, reach) * Vector3.Distance(from.ShR, from.ElR);
        p.WrR = p.ElR + Safe(reach - Vector3.UnitY * 0.2f, reach) * Vector3.Distance(from.ElR, from.WrR);
        p.ElL = p.ShL + Safe(reach - p.BodyRight * 0.25f, reach) * Vector3.Distance(from.ShL, from.ElL);
        p.WrL = p.ElL + Safe(reach - Vector3.UnitY * 0.2f, reach) * Vector3.Distance(from.ElL, from.WrL);
        p.BendHR = Safe(-reach + Vector3.UnitY * 0.3f, -Vector3.UnitZ);   // elbows point back and up: a slight bend
        p.BendHL = p.BendHR;
        return p;
    }

    // ---------------------------------------------------------------- each step
    /// <summary>Where every part was before this step (for drawing between steps).</summary>
    public void SavePrevious()
    {
        for (int i = 0; i < PartCount; i++) { prevPos[i] = Bodies[i].Position; prevRot[i] = Bodies[i].Rotation; }
    }

    /// <summary>Out of the world (the body's been cleared away).</summary>
    public void Remove()
    {
        if (Removed) return;
        Removed = true;
        Unpin();
        foreach (var b in Bodies) world.Remove(b);
    }

    /// <summary>A push at a world point (a bullet, a blow): on the part nearest to it.</summary>
    public void Hit(Vector3 point, Vector3 impulse)
    {
        RigidBody nearest = Bodies[0];
        float best = float.MaxValue;
        foreach (var b in Bodies)
        {
            float d = Vector3.DistanceSquared(b.Position, point);
            if (d < best) { best = d; nearest = b; }
        }
        nearest.ApplyImpulse(impulse, point);
    }

    /// <summary>The pelvis: where the body is (the character's feet follow it while it's down).</summary>
    public Vector3 Center => this[Part.Pelvis].Position;

    /// <summary>All asleep: it's come to rest.</summary>
    public bool Settled => Bodies.All(b => b.Asleep);

    // ---------------------------------------------------------------- drawing
    /// <summary>
    /// The skeleton from the parts, `alpha` of the way from the last step to this one. Joints come from each part's
    /// turn and the rig's fixed bone lengths (not the parts' raw ends), so a joint pulled a little apart never
    /// stretches the drawn body or the skinned model.
    /// </summary>
    public RigPose Pose(float alpha)
    {
        Quaternion R(Part p) => Quaternion.Slerp(prevRot[(int)p], Bodies[(int)p].Rotation, alpha);
        Vector3 Pos(Part p) => Vector3.Lerp(prevPos[(int)p], Bodies[(int)p].Position, alpha);
        static Vector3 X(Quaternion q) => Vector3.Transform(Vector3.UnitX, q);
        static Vector3 Y(Quaternion q) => Vector3.Transform(Vector3.UnitY, q);

        var o = new RigPose();
        Quaternion pel = R(Part.Pelvis), tor = R(Part.Torso), hd = R(Part.Head);
        o.Pelvis = Pos(Part.Pelvis);
        o.HipR = o.Pelvis + X(pel) * (CharacterRig.HipHalf * s);
        o.HipL = o.Pelvis - X(pel) * (CharacterRig.HipHalf * s);
        o.HipsUp = Y(pel);
        Vector3 spine = Y(tor);
        o.BodyUp = spine;
        o.BodyRight = X(tor);
        o.Chest = o.Pelvis + spine * (CharacterRig.Spine * s);
        o.ShR = o.Chest + o.BodyRight * (CharacterRig.ShoulderHalf * s) - spine * (0.02f * s);
        o.ShL = o.Chest - o.BodyRight * (CharacterRig.ShoulderHalf * s) - spine * (0.02f * s);
        o.Neck = o.Chest + spine * (0.03f * s);
        o.Head = o.Neck + Y(hd) * ((CharacterRig.NeckLen + CharacterRig.HeadR) * s);
        o.HeadRight = X(hd);

        Quaternion uaR = R(Part.UpperArmR), faR = R(Part.ForearmR), uaL = R(Part.UpperArmL), faL = R(Part.ForearmL);
        o.ElR = o.ShR + Y(uaR) * (CharacterRig.UpperArm * s);
        o.WrR = o.ElR + Y(faR) * (CharacterRig.Forearm * s);
        o.BendHR = Vector3.Cross(Y(uaR), X(uaR));
        o.ElL = o.ShL + Y(uaL) * (CharacterRig.UpperArm * s);
        o.WrL = o.ElL + Y(faL) * (CharacterRig.Forearm * s);
        o.BendHL = Vector3.Cross(Y(uaL), X(uaL));

        Quaternion thR = R(Part.ThighR), shR = R(Part.ShinR), thL = R(Part.ThighL), shL = R(Part.ShinL);
        o.KneeR = o.HipR + Y(thR) * (CharacterRig.Thigh * s);
        o.AnkleR = o.KneeR + Y(shR) * (CharacterRig.Shin * s);
        o.BendFR = Vector3.Cross(Y(thR), X(thR));
        o.FootDirR = Vector3.Transform(footLocalR, shR);
        o.KneeL = o.HipL + Y(thL) * (CharacterRig.Thigh * s);
        o.AnkleL = o.KneeL + Y(shL) * (CharacterRig.Shin * s);
        o.BendFL = Vector3.Cross(Y(thL), X(thL));
        o.FootDirL = Vector3.Transform(footLocalL, shL);
        return o;
    }

    /// <summary>For the recordings' state checks: every part's place and turn.</summary>
    public uint Hash(uint h)
    {
        static uint F(uint h, float v) => (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 16777619u;
        foreach (var b in Bodies)
            h = F(F(F(F(F(F(F(h, b.Position.X), b.Position.Y), b.Position.Z), b.Rotation.X), b.Rotation.Y), b.Rotation.Z), b.Rotation.W);
        return h;
    }
}
