using System.Numerics;
using RelicEngine.Game;
using Xunit;
using Xunit.Abstractions;

namespace RelicEngine.Tests;

/// <summary>
/// The coded walk cycle (clips off: ClipTests measures the clip-driven one), measured on the rig itself: planted feet
/// stay put, strafing legs never cross, the hips never jump, the steps come at a human pace.
/// </summary>
public class RigTests : IDisposable
{
    readonly ITestOutputHelper log;
    public RigTests(ITestOutputHelper log) { this.log = log; GameSettings.Clips = false; }
    public void Dispose() => GameSettings.Clips = true;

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
    internal static float WorstSlide(List<Vector3> foot)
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
        // Planted feet are locked where they land, and lift off and land at a standstill (they used to slide 2-5 cm).
        Assert.True(MathF.Max(l, r) < 0.025f, $"a planted foot slid {MathF.Max(l, r):F3} m");
    }

    /// <summary>Runs while steering (the facing and the way we go turning together, as with the mouse).</summary>
    internal static (List<(Vector3 L, Vector3 R)> Ankles, float StepsPerSecond) Steer(float speed, float degPerSec)
    {
        var (ankles, _, steps) = SteerFeet(speed, degPerSec);
        return (ankles, steps);
    }

    /// <summary>As Steer, with the toes too (ankle + foot direction x the explorer's 0.163 m foot).</summary>
    internal static (List<(Vector3 L, Vector3 R)> Ankles, List<(Vector3 L, Vector3 R)> Toes, float StepsPerSecond) SteerFeet(float speed, float degPerSec)
    {
        var toes = new List<(Vector3, Vector3)>();
        float foot = 0.163f * GameSettings.PlayerHeight / 1.8f;
        var rig = new CharacterRig(GameSettings.PlayerHeight);
        var feet = Vector3.Zero;
        float yaw = 0f, lastAhead = 0f;
        int crossings = 0;
        var ankles = new List<(Vector3, Vector3)>();
        for (int i = 0; i < 360; i++)
        {
            yaw += degPerSec * MathF.PI / 180f / 60f;
            var facing = new Vector3(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
            feet += facing * speed / 60f;
            rig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = feet, Facing = facing, Velocity = facing * speed,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, 1f / 60f);
            if (i < 120) continue;
            var p = rig.Pose;
            ankles.Add((p.AnkleL, p.AnkleR));
            toes.Add((p.AnkleL + Vector3.Normalize(p.FootDirL) * foot, p.AnkleR + Vector3.Normalize(p.FootDirR) * foot));
            float ahead = Vector3.Dot(p.AnkleR - feet, facing);
            if (lastAhead < 0f && ahead >= 0f) crossings++;   // the right foot swings past under the body once a stride
            lastAhead = ahead;
        }
        return (ankles, toes, crossings * 2 / 4f);   // two steps a stride, over 4 s
    }

    [Theory]
    [InlineData(5.6f, 90f)]
    [InlineData(7.8f, 120f)]
    public void Planted_feet_hold_while_steering(float speed, float degPerSec)
    {
        var (ankles, _) = Steer(speed, degPerSec);
        float l = WorstSlide(ankles.Select(a => a.L).ToList()), r = WorstSlide(ankles.Select(a => a.R).ToList());
        log.WriteLine($"{speed} m/s turning {degPerSec} deg/s: left foot slides {l:F3} m, right {r:F3} m");
        Assert.True(MathF.Max(l, r) < 0.025f, $"a planted foot slid {MathF.Max(l, r):F3} m");
    }

    [Theory]
    [InlineData(2.5f, 2.0f, 3.0f)]   // a brisk walk
    [InlineData(5.6f, 2.6f, 3.4f)]   // the jog
    [InlineData(7.8f, 3.4f, 4.3f)]   // a sprint
    public void Steps_come_at_a_human_pace(float speed, float min, float max)
    {
        // People speed up mostly by lengthening the stride. Fixed-length strides had the legs at 5.5-6 steps a second.
        float steps = Steer(speed, 0f).StepsPerSecond;
        log.WriteLine($"{speed} m/s: {steps:F1} steps a second");
        Assert.InRange(steps, min, max);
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

    [Theory]
    [InlineData(0f, -1f, 2.5f)]    // walk
    [InlineData(0f, -1f, 5.6f)]    // jog
    [InlineData(0f, -1f, 7.8f)]    // sprint
    [InlineData(1f, 0f, 5.2f)]     // strafe
    [InlineData(0f, 1f, 4.3f)]     // backing up
    public void Hips_never_jump_a_frame_to_the_next(float x, float z, float speed)
    {
        // Stand, start, move, stop, stand: the pelvis rises and falls with the stride but never jumps. (Lowering the
        // hips each frame to whatever the feet could reach made a run judder 5 cm a frame.) Standing, it stands tall.
        var rig = new CharacterRig(GameSettings.PlayerHeight);
        var dir = Vector3.Normalize(new Vector3(x, 0, z));
        var feet = Vector3.Zero;
        float worst = 0f, lastY = float.NaN, standing = 0f;
        for (int i = 0; i < 420; i++)
        {
            Vector3 v = i is >= 90 and < 300 ? dir * speed : Vector3.Zero;
            feet += v / 60f;
            rig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = feet, Facing = Facing, Velocity = v,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, 1f / 60f);
            float y = rig.Pose.Pelvis.Y;
            if (!float.IsNaN(lastY)) worst = MathF.Max(worst, MathF.Abs(y - lastY));
            lastY = y;
            if (i == 80) standing = y;
        }
        log.WriteLine($"{speed} m/s ({x},{z}): biggest pelvis step {worst * 100f:F1} cm a frame; standing at {standing:F3} m");
        Assert.True(worst < 0.025f, $"the hips jumped {worst * 100f:F1} cm in one frame");
        Assert.True(standing > 0.95f, $"standing, the hips were only {standing:F3} m up (a half-sit)");
    }
}
