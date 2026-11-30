using System.Numerics;
using RelicEngine.Editor;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class TunablesTests
{
    [Fact]
    public void A_setting_changed_by_name_changes_how_the_game_plays()
    {
        try
        {
            float normal = Peak();
            Assert.Null(Tunables.Set("JumpVelocity", "10.5"));   // well above the 8.8 default
            float higher = Peak();
            Assert.True(higher > normal + 0.3f, $"peak {normal} -> {higher}");
            Assert.Equal(MapTool.Peak, higher, 1);   // the map tool follows the change too
            Assert.Equal("10.5", Tunables.Changed()["JumpVelocity"]);
        }
        finally { Tunables.Reset(); }
        Assert.Empty(Tunables.Changed());
    }

    [Fact]
    public void Bad_names_and_values_are_refused()
    {
        Assert.NotNull(Tunables.Set("NoSuchSetting", "1"));
        Assert.NotNull(Tunables.Set("JumpVelocity", "high"));
        Assert.NotNull(Tunables.SetPair("JumpVelocity"));
        Assert.Empty(Tunables.Changed());
    }

    static float Peak()
    {
        var t = new TestWorld().Floor().Spawn(new Vector3(0, 0.05f, 0));
        t.Until(PlayerState.Grounded);
        TestWorld.Press(GameActions.Jump);
        t.Frame();
        float peak = 0f;
        for (int i = 0; i < 300 && t.Player.State != PlayerState.Grounded; i++) { t.Frame(); peak = MathF.Max(peak, t.Player.Position.Y); }
        return peak;
    }
}
