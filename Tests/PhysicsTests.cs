using System.Numerics;
using RelicEngine.Core;
using Xunit;

namespace RelicEngine.Tests;

public class PhysicsTests
{
    const float R = 0.35f, H = 1.8f;

    static PhysicsWorld World(params Aabb[] boxes)
    {
        var w = new PhysicsWorld();
        foreach (var b in boxes) w.Add(new Collider { Bounds = b });
        return w;
    }

    [Fact]
    public void A_fast_fall_lands_on_a_thin_floor()
    {
        var w = World(new Aabb(new Vector3(-5, -0.1f, -5), new Vector3(5, 0, 5)));
        var feet = new Vector3(0, 8, 0);
        var hit = w.MoveBody(ref feet, new Vector3(0, -10f, 0), R, H);
        Assert.True(hit.Grounded);
        Assert.InRange(feet.Y, 0f, 0.01f);
    }

    [Fact]
    public void A_fast_run_stops_at_a_thin_wall()
    {
        var w = World(new Aabb(new Vector3(3, 0, -5), new Vector3(3.05f, 3, 5)));
        var feet = new Vector3(0, 0.01f, 0);
        var hit = w.MoveBody(ref feet, new Vector3(6f, 0, 0), R, H);
        Assert.True(hit.HitX);
        Assert.True(feet.X < 3f - R + 0.01f);
    }

    [Fact]
    public void Running_into_a_wall_at_an_angle_slides_along_it()
    {
        var w = World(new Aabb(new Vector3(2, 0, -50), new Vector3(3, 3, 50)));
        var feet = new Vector3(0, 0.01f, 0);
        w.MoveBody(ref feet, new Vector3(4f, 0, 4f), R, H);
        Assert.True(feet.X < 2f);
        Assert.InRange(feet.Z, 3.99f, 4.01f);
    }

    [Fact]
    public void Raycast_finds_the_nearest_box()
    {
        var w = World(new Aabb(new Vector3(5, -1, -1), new Vector3(6, 1, 1)), new Aabb(new Vector3(2, -1, -1), new Vector3(3, 1, 1)));
        Assert.True(w.Raycast(Vector3.Zero, Vector3.UnitX, 100f, out float d, out var hit));
        Assert.Equal(2f, d, 3);
        Assert.Equal(2f, hit!.Bounds.Min.X);
    }

    [Fact]
    public void A_body_in_the_open_is_free_and_one_overlapping_a_box_isnt()
    {
        var w = World(new Aabb(new Vector3(-1, 0, -1), new Vector3(1, 1, 1)));
        Assert.True(w.IsBoxFree(new Vector3(5, 0, 0), R, H));
        Assert.False(w.IsBoxFree(new Vector3(0.5f, 0, 0), R, H));
    }
}
