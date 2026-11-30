using System.Numerics;
using RelicEngine.Core;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The rigid-body solver (Core/RigidBodies.cs), run headless at the game's fixed step.</summary>
public class RigidBodyTests
{
    const float Dt = 1f / 60f;

    static (PhysicsWorld World, RigidWorld Bodies) Floor(float thickness = 1f)
    {
        var world = new PhysicsWorld();
        world.Add(new Collider { Bounds = new Aabb(new Vector3(-20, -thickness, -20), new Vector3(20, 0, 20)) });
        return (world, new RigidWorld(world));
    }

    static RigidBody Crate(Vector3 at, float half = 0.5f, float mass = 20f) => new(BodyShape.Box, new Vector3(half), mass) { Position = at };

    static void Run(RigidWorld w, float seconds) { for (int i = 0; i < (int)(seconds / Dt); i++) w.Step(Dt); }

    [Fact]
    public void A_dropped_crate_comes_to_rest_on_the_floor_and_sleeps()
    {
        var (_, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 3, 0)));
        Run(w, 3f);
        Assert.InRange(c.Position.Y, 0.47f, 0.52f);
        Assert.True(c.Asleep, $"still awake: v {c.Velocity}, w {c.AngularVelocity}");
        Assert.InRange(MathF.Abs(c.Position.X) + MathF.Abs(c.Position.Z), 0f, 0.05f);   // straight down, no drift
    }

    [Fact]
    public void A_crate_dropped_on_its_corner_tumbles_and_settles_flat()
    {
        var (_, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 2.5f, 0)));
        c.Rotation = Quaternion.CreateFromYawPitchRoll(0.3f, 0.6f, 0.5f);
        Run(w, 5f);
        // Settled on a face: one of its axes points straight up, and it sits at its half-height.
        Vector3[] axes = { Vector3.Transform(Vector3.UnitX, c.Rotation), Vector3.Transform(Vector3.UnitY, c.Rotation), Vector3.Transform(Vector3.UnitZ, c.Rotation) };
        Assert.Contains(axes, a => MathF.Abs(a.Y) > 0.99f);
        Assert.InRange(c.Position.Y, 0.46f, 0.53f);
        Assert.True(c.Asleep);
    }

    [Fact]
    public void A_stack_of_three_stays_standing()
    {
        var (_, w) = Floor();
        var a = w.Add(Crate(new Vector3(0, 0.5f, 0)));
        var b = w.Add(Crate(new Vector3(0.05f, 1.5f, 0)));
        var c = w.Add(Crate(new Vector3(-0.05f, 2.5f, 0.05f)));
        Run(w, 5f);
        Assert.InRange(c.Position.Y, 2.42f, 2.53f);
        Assert.InRange(new Vector2(c.Position.X, c.Position.Z).Length(), 0f, 0.15f);
        Assert.True(a.Asleep && b.Asleep && c.Asleep, "the stack never settled");
    }

    [Fact]
    public void A_fast_crate_never_goes_through_a_thin_floor()
    {
        var (_, w) = Floor(0.2f);
        var c = w.Add(Crate(new Vector3(0, 3, 0), half: 0.3f));
        c.Velocity = new Vector3(0, -30f, 0);
        Run(w, 2f);
        Assert.True(c.Position.Y > 0f, $"fell through: {c.Position.Y}");
    }

    [Fact]
    public void A_pushed_crate_slides_and_friction_stops_it()
    {
        var (_, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 0.5f, 0)));
        Run(w, 1f);
        c.ApplyImpulse(new Vector3(20f * 4f, 0, 0), c.Position);   // 4 m/s along x
        Run(w, 3f);
        Assert.InRange(c.Position.X, 0.5f, 2.5f);                   // slid, then stopped (mu 0.6, g 20: about 1.3 m)
        Assert.True(c.Asleep);
    }

    [Fact]
    public void A_resting_crate_never_gains_energy()
    {
        var (_, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 0.5f, 0)));
        w.SleepTime = float.MaxValue;
        Run(w, 2f);
        float worst = 0f;
        for (int i = 0; i < 240; i++) { w.Step(Dt); worst = MathF.Max(worst, c.Velocity.Length()); }
        Assert.True(worst < 0.05f, $"jitters at {worst} m/s");
        Assert.InRange(c.Position.Y, 0.48f, 0.51f);
    }

    [Fact]
    public void A_sphere_rests_at_its_radius()
    {
        var (_, w) = Floor();
        var s = w.Add(new RigidBody(BodyShape.Sphere, new Vector3(0.4f), 10f) { Position = new Vector3(0, 2, 0) });
        Run(w, 3f);
        Assert.InRange(s.Position.Y, 0.37f, 0.42f);
    }

    [Fact]
    public void Spin_turns_the_right_way()
    {
        var w = new RigidWorld(new PhysicsWorld()) { Gravity = Vector3.Zero };
        var c = w.Add(Crate(Vector3.Zero));
        c.AngularVelocity = new Vector3(0, 1f, 0);       // 1 rad/s about +Y (right-handed: +X turns toward -Z)
        w.SleepTime = float.MaxValue;
        Run(w, 1f);
        Vector3 x = Vector3.Transform(Vector3.UnitX, c.Rotation);
        Assert.InRange(x.X, MathF.Cos(1f) - 0.03f, MathF.Cos(1f) + 0.03f);
        Assert.InRange(x.Z, -MathF.Sin(1f) - 0.03f, -MathF.Sin(1f) + 0.03f);
    }

    [Fact]
    public void The_same_scene_runs_the_same_every_time()
    {
        static uint RunOnce()
        {
            var (_, w) = Floor();
            for (int i = 0; i < 6; i++)
            {
                var c = w.Add(Crate(new Vector3((i % 3) * 0.7f - 0.7f, 1 + i * 1.1f, (i / 3) * 0.6f), half: 0.4f));
                c.Rotation = Quaternion.CreateFromYawPitchRoll(i * 0.4f, i * 0.3f, 0.2f);
            }
            Run(w, 4f);
            uint h = 2166136261u;
            foreach (var b in w.Bodies)
                foreach (float f in new[] { b.Position.X, b.Position.Y, b.Position.Z, b.Rotation.X, b.Rotation.Y, b.Rotation.Z, b.Rotation.W })
                    h = (h ^ (uint)BitConverter.SingleToInt32Bits(f)) * 16777619u;
            return h;
        }
        Assert.Equal(RunOnce(), RunOnce());
    }

    [Fact]
    public void Its_proxy_box_follows_it_and_is_never_climbable()
    {
        var (world, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 3, 0)));
        Run(w, 2f);
        Assert.Contains(c.Proxy, world.Colliders);
        Assert.False(c.Proxy.Climbable);
        Assert.False(c.Proxy.BlocksCamera);
        Assert.InRange(c.Proxy.Bounds.Center.Y, 0.45f, 0.55f);
    }

    [Fact]
    public void An_obstacle_pushes_a_crate_but_is_never_pushed()
    {
        var (_, w) = Floor();
        var c = w.Add(Crate(new Vector3(0, 0.5f, 0)));
        Run(w, 1f);
        // A wall of a body walking +x at 3 m/s into the crate's -x side.
        for (int i = 0; i < 60; i++)
        {
            float x = -1.2f + i * Dt * 3f;
            w.Obstacles.Clear();
            w.Obstacles.Add((new Aabb(new Vector3(x - 0.3f, 0, -0.3f), new Vector3(x + 0.3f, 1.8f, 0.3f)), new Vector3(3f, 0, 0)));
            w.Step(Dt);
        }
        Assert.True(c.Position.X > 0.6f, $"not pushed: {c.Position.X}");
    }
}
