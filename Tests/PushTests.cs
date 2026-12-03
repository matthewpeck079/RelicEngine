using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The player walking into a physics prop (Game/PhysicsProps.cs) shoves it along, at any jog speed.</summary>
public class PushTests
{
    // The test level's east barrel (30 kg, 0.7 x 1 x 0.7 m) 1.5 m dead ahead. It used to jam against the body after
    // 0.25 m at 5.8-6.07 m/s: the push tilts it, its near bottom edge rose into the bottom of the player's box, and that
    // contact pressed it down with enough friction to pin it.
    [Theory]
    [InlineData(5.6f)]
    [InlineData(5.8f)]
    [InlineData(6.07f)]
    [InlineData(6.2f)]
    public void Walking_into_a_barrel_shoves_it_along(float speed)
    {
        var (props, player, deepest) = Push(speed, 0f);
        Assert.True(deepest < 0.05f, $"the barrel went {deepest:0.000} m into the player's body");
        Assert.True(props.FarthestMoved > 1.5f, $"at {speed} m/s the barrel moved only {props.FarthestMoved:0.00} m");
        Assert.True(props.Bodies[0].Position.Z < -2.5f, $"pushed the wrong way: z {props.Bodies[0].Position.Z:0.00}");
        Assert.True(player.Position.Z < -1f, $"the player was held back at z {player.Position.Z:0.00}");
    }

    // Caught on its edge, it topples off to the side; it must still never end up inside the body.
    [Fact]
    public void A_barrel_hit_off_centre_never_sinks_into_the_body()
    {
        var (_, _, deepest) = Push(6.07f, 0.5f);
        Assert.True(deepest < 0.05f, $"the barrel went {deepest:0.000} m into the player's body");
    }

    static (PhysicsProps Props, Player Player, float Deepest) Push(float speed, float offsetX)
    {
        float old = GameSettings.WalkSpeed;
        GameSettings.WalkSpeed = speed;
        try
        {
            var t = new TestWorld().Floor().Spawn(new Vector3(0f, 0.05f, 0f));
            var barrel = new BoxData { Position = new[] { offsetX, 0.5f, -1.5f }, Size = new[] { 0.7f, 1f, 0.7f }, Dynamic = true, Mass = 30f };
            var props = new PhysicsProps(t.World, new[] { barrel }, t.Player);
            t.Hold(GameActions.MoveForward);
            float deepest = 0f;
            for (int f = 0; f < 150; f++)   // 2.5 s, stepped like the game: the player, then the props
            {
                Input.BeginFrame();
                t.Player.Update(TestWorld.Step * 2);
                for (int s = 0; s < 2; s++) { t.Player.FixedUpdate(TestWorld.Step); props.FixedUpdate(TestWorld.Step); }
                deepest = MathF.Max(deepest, DepthInside(props.Bodies[0], Aabb.FromFeet(t.Player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight)));
            }
            return (props, t.Player, deepest);
        }
        finally { GameSettings.WalkSpeed = old; }
    }

    /// <summary>How deep the body's deepest point (a 5x5x5 grid through its box) is inside the box.</summary>
    static float DepthInside(RigidBody b, Aabb box)
    {
        float deepest = 0f;
        for (int i = 0; i < 125; i++)
        {
            var l = new Vector3(i % 5, i / 5 % 5, i / 25) * 0.5f - Vector3.One;
            Vector3 p = b.Position + Vector3.Transform(l * b.HalfExtents, b.Rotation);
            Vector3 lo = p - box.Min, hi = box.Max - p;
            float d = MathF.Min(MathF.Min(MathF.Min(lo.X, hi.X), MathF.Min(lo.Y, hi.Y)), MathF.Min(lo.Z, hi.Z));
            deepest = MathF.Max(deepest, d);
        }
        return deepest;
    }
}
