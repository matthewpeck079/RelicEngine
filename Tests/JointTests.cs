using System.Numerics;
using RelicEngine.Core;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>Joints in the rigid-body solver (Core/RigidBodies.cs): the base a powered ragdoll is built on.</summary>
public class JointTests
{
    const float Dt = 1f / 60f;

    static RigidWorld World(bool gravity = true)
    {
        var world = new PhysicsWorld();
        world.Add(new Collider { Bounds = new Aabb(new Vector3(-20, -1, -20), new Vector3(20, 0, 20)) });
        return new RigidWorld(world) { Gravity = gravity ? new Vector3(0, -20, 0) : Vector3.Zero };
    }

    static RigidBody Anchor(RigidWorld w, Vector3 at)
    {
        var a = w.Add(new RigidBody(BodyShape.Sphere, new Vector3(0.05f), 1f) { Position = at });
        a.MakeFixed();
        return a;
    }

    static RigidBody Link(RigidWorld w, Vector3 at, float length = 0.5f, float mass = 3f)
    {
        var b = w.Add(new RigidBody(BodyShape.Box, new Vector3(0.05f, length / 2f, 0.05f), mass) { Position = at, Group = 1, IgnoreObstacles = true });
        b.SetInertiaFloor(0.2f);
        return b;
    }

    [Fact]
    public void A_pendulum_swings_and_keeps_its_length()
    {
        var w = World();
        var pivot = new Vector3(0, 3, 0);
        var anchor = Anchor(w, pivot);
        var bob = w.Add(new RigidBody(BodyShape.Sphere, new Vector3(0.1f), 1f) { Position = pivot + new Vector3(1, 0, 0) });
        var j = w.AddJoint(new Joint(anchor, bob, pivot));
        float lowest = 9f, worstGap = 0f;
        for (int i = 0; i < 180; i++)
        {
            w.Step(Dt);
            lowest = MathF.Min(lowest, bob.Position.Y);
            worstGap = MathF.Max(worstGap, j.Gap);
        }
        Assert.True(lowest < 2.2f, $"it never swung down (lowest {lowest:0.00})");
        Assert.True(worstGap < 0.01f, $"the pivot came apart by {worstGap:0.000} m");
        Assert.InRange(Vector3.Distance(bob.Position, pivot), 0.98f, 1.02f);
    }

    [Fact]
    public void A_hanging_chain_kicked_sideways_never_comes_apart()
    {
        var w = World();
        var top = new Vector3(0, 6, 0);
        RigidBody prev = Anchor(w, top);
        var joints = new List<Joint>();
        for (int k = 0; k < 6; k++)
        {
            var link = Link(w, top - new Vector3(0, 0.25f + 0.5f * k, 0));
            joints.Add(w.AddJoint(new Joint(prev, link, top - new Vector3(0, 0.5f * k, 0))));
            prev = link;
        }
        prev.ApplyImpulse(new Vector3(20, 0, 5), prev.Position);
        float worst = 0f;
        for (int i = 0; i < 240; i++) { w.Step(Dt); worst = MathF.Max(worst, joints.Max(j => j.Gap)); }
        Assert.True(worst < 0.03f, $"a link came {worst:0.000} m off its neighbour");
    }

    [Fact]
    public void A_motor_turns_its_joint_to_the_target_and_holds_it()
    {
        var w = World(gravity: false);
        var pivot = new Vector3(0, 3, 0);   // in open air (at the origin the arm lay on the floor and hit it as it turned)
        var anchor = Anchor(w, pivot);
        var arm = Link(w, pivot + new Vector3(0, 0.25f, 0));
        var j = w.AddJoint(new Joint(anchor, arm, pivot));
        j.Target = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.2f) * j.Rest;
        j.MotorTorque = 40f;
        for (int i = 0; i < 120; i++) w.Step(Dt);
        float off = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(j.Relative, j.Target)), 0f, 1f));
        Assert.True(off < 0.05f, $"{off * 180f / MathF.PI:0.0} degrees off the target (relative {j.Relative}, spin {arm.AngularVelocity}, at {arm.Position}, gap {j.Gap:0.000})");
        Assert.True(arm.AngularVelocity.Length() < 0.2f, "still turning");
    }

    [Fact]
    public void A_weak_motor_cannot_hold_a_heavy_arm_up()
    {
        // Limited torque is what makes a powered ragdoll give: a strong push or gravity beats a weak muscle.
        var w = World();
        var anchor = Anchor(w, new Vector3(0, 3, 0));
        var arm = Link(w, new Vector3(0.25f, 3, 0), mass: 10f);
        arm.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);   // sticking out sideways
        var j = w.AddJoint(new Joint(anchor, arm, new Vector3(0, 3, 0)));
        j.MotorTorque = 2f;   // gravity's pull on it is about 10 kg × 20 × 0.25 m = 50 N·m
        for (int i = 0; i < 120; i++) w.Step(Dt);
        Assert.True(arm.Position.Y < 2.85f, $"the arm stayed up (y {arm.Position.Y:0.00})");
    }

    [Fact]
    public void A_hinge_only_bends_one_way_and_stops_at_its_limit()
    {
        var w = World();
        var anchor = Anchor(w, new Vector3(0, 3, 0));
        var shin = Link(w, new Vector3(0, 2.75f, 0));
        var knee = w.AddJoint(new Joint(anchor, shin, new Vector3(0, 3, 0)) { Kind = JointKind.Hinge, HingeAxis = Vector3.UnitX, MinAngle = 0f, MaxAngle = 2.2f });
        shin.ApplyImpulse(new Vector3(4, 0, 6), shin.Position + new Vector3(0, -0.25f, 0));   // a kick across the hinge and along it
        float worstOff = 0f, worstAngle = -9f, leastAngle = 9f;
        for (int i = 0; i < 180; i++)
        {
            w.Step(Dt);
            Vector3 axisNow = Vector3.Transform(Vector3.UnitX, shin.Rotation);
            worstOff = MathF.Max(worstOff, MathF.Acos(Math.Clamp(MathF.Abs(axisNow.X), 0f, 1f)));
            var dev = Quaternion.Conjugate(knee.Rest) * knee.Relative;
            if (dev.W < 0) dev = Quaternion.Negate(dev);
            float angle = 2f * MathF.Atan2(dev.X, dev.W);
            worstAngle = MathF.Max(worstAngle, angle);
            leastAngle = MathF.Min(leastAngle, angle);
        }
        Assert.True(worstOff < 0.1f, $"the shin twisted {worstOff * 180f / MathF.PI:0} degrees off the hinge axis");
        Assert.True(leastAngle > -0.1f, $"it bent the wrong way ({leastAngle:0.00} rad)");
        Assert.True(worstAngle < 2.3f, $"it bent past its limit ({worstAngle:0.00} rad)");
    }

    [Fact]
    public void A_ragdoll_group_settles_and_sleeps_as_one()
    {
        var w = World();
        var a = Link(w, new Vector3(0, 1, 0));
        var b = Link(w, new Vector3(0, 1.5f, 0));
        a.Rotation = b.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.3f);
        w.AddJoint(new Joint(a, b, (a.Position + b.Position) / 2f));
        for (int i = 0; i < 400; i++) w.Step(Dt);
        Assert.True(a.Asleep && b.Asleep, "the pair never settled");
        b.ApplyImpulse(new Vector3(0, 0, 3), b.Position);
        w.Step(Dt);
        Assert.False(a.Asleep, "waking one part didn't wake the other");
    }

    [Fact]
    public void Two_identical_runs_end_bit_for_bit_the_same()
    {
        static Vector3[] Run()
        {
            var w = World();
            var top = new Vector3(0, 5, 0);
            RigidBody prev = Anchor(w, top);
            var links = new List<RigidBody>();
            for (int k = 0; k < 5; k++)
            {
                var link = Link(w, top - new Vector3(0, 0.25f + 0.5f * k, 0));
                var j = w.AddJoint(new Joint(prev, link, top - new Vector3(0, 0.5f * k, 0)));
                j.MotorTorque = 5f;
                j.Target = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f) * j.Rest;
                links.Add(link);
                prev = link;
            }
            prev.ApplyImpulse(new Vector3(8, 0, 3), prev.Position);
            for (int i = 0; i < 300; i++) w.Step(Dt);
            return links.Select(l => l.Position).ToArray();
        }
        Assert.Equal(Run(), Run());
    }
}
