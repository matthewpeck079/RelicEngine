using System.Numerics;
using RelicEngine.Core;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>PhysicsWorld's grid (static colliders filed in 4 m columns) answers exactly like checking every collider.</summary>
public class PhysicsGridTests
{
    static (PhysicsWorld Grid, PhysicsWorld Plain, List<Collider> InGrid) Worlds(int seed)
    {
        var rng = new Random(seed);
        var grid = new PhysicsWorld();
        var plain = new PhysicsWorld();
        var inGrid = new List<Collider>();
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        for (int i = 0; i < 400; i++)
        {
            var min = new Vector3(R(-60, 60), R(-2, 10), R(-60, 60));
            var size = i % 50 == 0 ? new Vector3(R(10, 40), R(0.2f, 3), R(10, 40)) : new Vector3(R(0.05f, 5), R(0.05f, 5), R(0.05f, 5));
            var b = new Aabb(min, min + size);
            bool solid = i % 7 != 0;
            inGrid.Add(grid.Add(new Collider { Bounds = b, Solid = solid }));
            plain.Add(new Collider { Bounds = b, Solid = solid });
        }
        grid.MarkAllStatic();
        // Something that moves, added after the level: it's checked every time.
        var mover = new Aabb(new Vector3(3, 0, 3), new Vector3(4, 2, 4));
        inGrid.Add(grid.Add(new Collider { Bounds = mover }));
        plain.Add(new Collider { Bounds = mover });
        return (grid, plain, inGrid);
    }

    [Fact]
    public void Rays_boxes_and_moves_match_the_plain_loop()
    {
        var (grid, plain, _) = Worlds(7);
        var rng = new Random(11);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        for (int i = 0; i < 3000; i++)
        {
            var o = new Vector3(R(-80, 80), R(-3, 12), R(-80, 80));
            var d = Vector3.Normalize(new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)));
            if (i % 10 == 0) d = Vector3.Normalize(new Vector3(0, -1, 0.0001f * (i % 3)));   // straight down: one column
            if (i % 13 == 0) d = Vector3.UnitX;                                               // along a grid line
            float max = i % 4 == 0 ? 500f : R(0.5f, 30f);
            bool a = grid.Raycast(o, d, max, out float ta, out var ha);
            bool b = plain.Raycast(o, d, max, out float tb, out var hb);
            Assert.Equal(b, a);
            Assert.Equal(tb, ta);
            if (a) Assert.Equal(hb!.Bounds, ha!.Bounds);

            Assert.Equal(plain.IsBoxFree(o, 0.35f, 1.8f), grid.IsBoxFree(o, 0.35f, 1.8f));
            Assert.Equal(plain.ColliderAt(o)?.Bounds, grid.ColliderAt(o)?.Bounds);

            Vector3 fa = o, fb = o, delta = new(R(-1, 1), R(-1, 1), R(-1, 1));
            var ma = grid.MoveBody(ref fa, delta, 0.35f, 1.8f);
            var mb = plain.MoveBody(ref fb, delta, 0.35f, 1.8f);
            Assert.Equal(fb, fa);
            Assert.Equal(mb.Grounded, ma.Grounded);
        }
    }

    [Fact]
    public void Taking_a_collider_out_takes_it_out_of_the_grid()
    {
        var (grid, _, inGrid) = Worlds(3);
        var big = inGrid[0];
        var p = big.Bounds.Center;
        Assert.True(grid.Raycast(p + new Vector3(0, 50, 0), -Vector3.UnitY, 100f, out _, out _, c => c == big));
        grid.Remove(big);
        Assert.False(grid.Raycast(p + new Vector3(0, 50, 0), -Vector3.UnitY, 100f, out _, out _, c => c == big));
        Assert.NotSame(big, grid.ColliderAt(p));
    }
}
