using System.Numerics;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The Roblox game's lighting presets (Game/LightingLooks.cs) and the ambience's indoor boxes.</summary>
public class LookTests
{
    [Fact]
    public void A_look_replaces_sky_light_and_grade_but_keeps_the_levels_atmosphere()
    {
        var l = new LevelData { Look = "jungle", Lighting = new LightingData { Mist = 0.4f, Moss = 0.3f, Shadows = false } };
        Assert.True(LightingLooks.Apply(l));
        var k = LightingLooks.All["Jungle"];
        Assert.Equal(k.Horizon, l.SkyColor);
        Assert.Equal(k.FogEnd, l.Lighting!.FogEnd);
        Assert.Equal(k.Saturation, l.Lighting.Saturation);
        Assert.Equal(0.4f, l.Lighting.Mist);
        Assert.False(l.Lighting.Shadows);
        Assert.Equal("jungle", l.Ambience);   // the jungle's air-life comes with it...
        var sea = new LevelData { Look = "Jungle", Ambience = "sea" };
        LightingLooks.Apply(sea);
        Assert.Equal("sea", sea.Ambience);    // ...but never over a level's own
    }

    [Fact]
    public void No_look_leaves_the_level_alone_and_an_unknown_one_says_so()
    {
        var l = new LevelData { SkyColor = "#123456" };
        Assert.True(LightingLooks.Apply(l));
        Assert.Equal("#123456", l.SkyColor);
        Assert.Null(l.Lighting);
        Assert.False(LightingLooks.Apply(new LevelData { Look = "Mars" }));
    }

    [Fact]
    public void Every_look_has_a_sun_above_the_horizon_and_fog_that_ends_after_it_starts()
    {
        foreach (var (name, k) in LightingLooks.All)
        {
            Assert.True(k.SunDirection[1] > 0f, name);
            Assert.True(k.FogEnd > k.FogStart, name);
        }
    }

    [Fact]
    public void Ambience_stops_inside_its_off_boxes_whichever_way_round_the_corners_are()
    {
        var boxes = new List<float[]> { new[] { 10f, 0f, 10f, 0f, 5f, 0f } };
        Assert.True(Ambience.InsideAny(boxes, new Vector3(5f, 2f, 5f)));
        Assert.False(Ambience.InsideAny(boxes, new Vector3(5f, 6f, 5f)));
        Assert.False(Ambience.InsideAny(new List<float[]> { new[] { 1f, 2f } }, Vector3.Zero));
    }
}
