using System.Numerics;
using RelicEngine.Game;
using Xunit;
using Xunit.Abstractions;

namespace RelicEngine.Tests;

/// <summary>The walk cycle, measured on the rig itself: planted feet stay put, and strafing legs never cross.</summary>
public class RigTests
{
    readonly ITestOutputHelper log;
    public RigTests(ITestOutputHelper log) => this.log = log;

    static readonly Vector3 Facing = new(0, 0, -1);

    /// <summary>Walks the rig at a steady velocity; returns the solved ankles (world) for 2 s after a 2 s warm-up.</summary>
    static List<(Vector3 L, Vector3 R)> Walk(Vector3 velocity)
    {
        var rig = new CharacterRig(GameSettings.PlayerHeight);
        var feet = Vector3.Zero;
        var frames = new List<(Vector3, Vector3)>();
        const float dt = 1f / 60f;
        for (int i = 0; i < 240; i++)
        {
            feet += velocity * dt;
            rig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = feet, Facing = Facing, Velocity = velocity,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, dt);
            if (i >= 120) frames.Add((rig.Frame(RigBone.FootL).Head, rig.Frame(RigBone.FootR).Head));
        }
        return frames;
    }

    /// <summary>Worst slide of a foot along the ground while it's down (within 1 cm of its lowest).</summary>
    static float WorstSlide(List<Vector3> foot)
    {
        float low = foot.Min(p => p.Y), worst = 0f;
        Vector3? plantedAt = null;
        foreach (var p in foot)
        {
            if (p.Y > low + 0.01f) { plantedAt = null; continue; }
            plantedAt ??= p;
            worst = MathF.Max(worst, new Vector2(p.X - plantedAt.Value.X, p.Z - plantedAt.Value.Z).Length());
        }
        return worst;
    }

    [Theory]
    [InlineData(0f, -1f, 5.6f)]    // the jog, straight ahead
    [InlineData(0f, -1f, 7.8f)]    // sprint
    [InlineData(0f, -1f, 2.5f)]    // a crewman's walk
    [InlineData(0f, 1f, 4.3f)]     // backing up toward the camera
    [InlineData(1f, 0f, 5.2f)]     // strafing
    [InlineData(0.7f, -0.7f, 5.4f)] // diagonal
    public void Planted_feet_do_not_slide(float x, float z, float speed)
    {
        var v = Vector3.Normalize(new Vector3(x, 0, z)) * speed;
        var f = Walk(v);
        float l = WorstSlide(f.Select(p => p.L).ToList()), r = WorstSlide(f.Select(p => p.R).ToList());
        log.WriteLine($"{speed} m/s ({x},{z}): left foot slides {l:F3} m, right {r:F3} m");
        Assert.True(MathF.Max(l, r) < 0.06f, $"a planted foot slid {MathF.Max(l, r):F2} m");
    }

    [Theory]
    [InlineData(1f, 0f, 5.2f)]     // strafing right
    [InlineData(-1f, 0f, 5.2f)]    // strafing left
    [InlineData(0.7f, -0.7f, 5.4f)]
    [InlineData(-0.7f, 0.7f, 4.6f)]
    [InlineData(1f, 0f, 2f)]       // a slow sidestep
    [InlineData(0f, -1f, 5.6f)]
    [InlineData(0f, 1f, 4.3f)]
    public void Legs_never_pass_through_each_other(float x, float z, float speed)
    {
        // Strafing, the legs turn to run the way you're going (the body keeps facing the camera), so the feet pass
        // in front of and behind each other: what must never happen is the ankles meeting.
        var v = Vector3.Normalize(new Vector3(x, 0, z)) * speed;
        float closest = Walk(v).Min(p => new Vector2(p.R.X - p.L.X, p.R.Z - p.L.Z).Length());
        log.WriteLine($"{speed} m/s ({x},{z}): closest the ankles come {closest:F3} m");
        Assert.True(closest > 0.12f, $"the ankles came within {closest:F2} m of each other");
    }
}
