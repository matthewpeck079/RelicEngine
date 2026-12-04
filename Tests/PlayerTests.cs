using System.Numerics;
using RelicEngine.Editor;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class PlayerTests
{
    [Fact]
    public void Dropped_onto_the_floor_the_player_lands_and_stays_put()
    {
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 2, 0));
        Assert.True(t.Until(PlayerState.Grounded) >= 0);
        t.Frames(60);
        Assert.Equal(PlayerState.Grounded, t.Player.State);
        Assert.InRange(t.Player.Position.Y, 0f, 0.02f);
        Assert.True(new Vector2(t.Player.Position.X, t.Player.Position.Z).Length() < 0.01f);
    }

    [Fact]
    public void Holding_forward_walks_the_way_the_camera_looks()
    {
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Hold(GameActions.MoveForward);
        t.Frames(60);
        Assert.True(t.Player.Position.Z < -3f, $"z {t.Player.Position.Z}");     // camera yaw 0 looks along -Z
        Assert.True(MathF.Abs(t.Player.Position.X) < 0.2f);
    }

    /// <summary>The map tool's jump numbers come from its own copy of the jump physics. They must match the game's.</summary>
    [Fact]
    public void The_jump_peak_matches_the_map_tools_numbers()
    {
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        TestWorld.Press(GameActions.Jump);
        float peak = 0f;
        t.Frame();
        for (int i = 0; i < 300 && t.Player.State != PlayerState.Grounded; i++) { t.Frame(); peak = MathF.Max(peak, t.Player.Position.Y); }
        Assert.Equal(MapTool.Peak, peak, 1);   // within 5 cm
        Assert.Equal(PlayerState.Grounded, t.Player.State);
    }

    [Fact]
    public void A_running_jump_goes_about_as_far_as_the_map_tool_says()
    {
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Hold(GameActions.MoveForward, GameActions.Run);
        t.Frames(90);   // up to top speed
        float z0 = t.Player.Position.Z;
        TestWorld.Press(GameActions.Jump);
        t.Frame();
        while (t.Player.State == PlayerState.Grounded) t.Frame();
        float takeoff = t.Player.Position.Z;
        t.Until(PlayerState.Grounded, 300);
        float distance = MathF.Abs(t.Player.Position.Z - takeoff);
        Assert.True(z0 > takeoff);
        Assert.InRange(distance, MapTool.MaxJump(0f) - 0.6f, MapTool.MaxJump(0f) + 0.6f);
    }

    [Fact]
    public void A_step_lower_than_step_height_is_walked_up()
    {
        var t = new TestWorld().Floor().Box(new Vector3(-5, 0, -8), new Vector3(5, GameSettings.StepHeight - 0.1f, -4)).Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Player.FaceDirection(-Vector3.UnitZ);   // (facing away, he turns round first)
        t.Hold(GameActions.MoveForward);
        t.Frames(60);   // (90 at the 6.07 m/s jog runs off the far end of the 4 m step)
        Assert.True(t.Player.Position.Z < -4.5f, $"stopped at the step: z {t.Player.Position.Z}");
        Assert.InRange(t.Player.Position.Y, GameSettings.StepHeight - 0.15f, GameSettings.StepHeight);
    }

    /// <summary>Stopped right against a low step, then walking on: it's stepped up from standstill.</summary>
    [Fact]
    public void A_low_step_is_walked_up_even_from_standing_against_it()
    {
        var t = new TestWorld().Floor().Box(new Vector3(-5, 0, -8), new Vector3(5, 0.25f, -4)).Spawn(new Vector3(0, 0.05f, -4f + GameSettings.PlayerRadius + 0.002f));
        t.Until(PlayerState.Grounded);
        t.Player.FaceDirection(-Vector3.UnitZ);
        t.Frames(30);
        t.Hold(GameActions.MoveForward);
        t.Frames(60);
        Assert.True(t.Player.Position.Z < -4.5f, $"stuck at the step: z {t.Player.Position.Z}");
    }

    [Fact]
    public void A_wall_higher_than_a_jump_stops_the_player()
    {
        var t = new TestWorld().Floor().Box(new Vector3(-5, 0, -4), new Vector3(5, 3f, -3)).Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Hold(GameActions.MoveForward);
        t.Frames(90);
        Assert.True(t.Player.Position.Z > -3f, $"z {t.Player.Position.Z}");
    }

    [Fact]
    public void Jumping_at_a_climbable_ledge_in_reach_grabs_it()
    {
        // A climbable block whose top is 2.6 m up, just in front (2 m or lower is climbed straight over: a hang needs 2.18 m).
        var t = new TestWorld().Floor().Box(new Vector3(-3, 0, -3), new Vector3(3, 2.6f, -1.2f), climbable: true).Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Player.FaceDirection(-Vector3.UnitZ);
        t.Hold(GameActions.MoveForward);
        t.Frames(10);
        TestWorld.Press(GameActions.Jump);
        Assert.True(t.Until(PlayerState.Hanging, 120) >= 0, $"ended {t.Player.State} at {t.Player.Position}");
    }

    [Fact]
    public void A_wall_too_low_to_hang_from_is_caught_and_climbed_straight_over()
    {
        // 1.8 m: hanging from it would put the feet 0.38 m into the floor, so the catch goes on up (Player.LowCatch).
        var t = new TestWorld().Floor().Box(new Vector3(-3, 0, -3), new Vector3(3, 1.8f, -1.2f), climbable: true).Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Player.FaceDirection(-Vector3.UnitZ);
        t.Hold(GameActions.MoveForward);
        t.Frames(10);
        TestWorld.Press(GameActions.Jump);
        Assert.True(t.Until(PlayerState.ClimbingUp, 120) >= 0, $"ended {t.Player.State} at {t.Player.Position}");
        t.Hold();
        Assert.True(t.Until(PlayerState.Grounded, 180) >= 0, $"never stood: {t.Player.State}");
        Assert.InRange(t.Player.Position.Y, 1.75f, 1.85f);
    }

    [Fact]
    public void A_wall_giving_way_throws_the_climber_off_and_nothing_is_caught_for_a_moment()
    {
        // Hanging from a climbable block; ShakeOff (a scripted collapse) throws you out and blocks re-grabbing it.
        var t = new TestWorld().Floor().Box(new Vector3(-3, 0, -3), new Vector3(3, 2.6f, -1.2f), climbable: true).Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        t.Player.FaceDirection(-Vector3.UnitZ);
        t.Hold(GameActions.MoveForward);
        t.Frames(10);
        TestWorld.Press(GameActions.Jump);
        Assert.True(t.Until(PlayerState.Hanging, 120) >= 0, $"never hung: {t.Player.State}");
        t.Hold();
        t.Frames(30);
        t.Player.ShakeOff();
        Assert.Equal(PlayerState.Airborne, t.Player.State);
        Assert.True(t.Player.Velocity.Z > 2f, $"thrown out at {t.Player.Velocity}");
        Assert.True(t.Until(PlayerState.Hanging, 60) < 0, "caught the wall again straight away");
    }
}
