using RelicEngine.Editor;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The motion strip's flash measure (ScenarioRunner.WorstFlash, read in scenarios as strip.Flicker).</summary>
public class FlickerTests
{
    static float[] Flat(float v) => Enumerable.Repeat(v, 16).ToArray();
    static float[] Ramp(float from) => Enumerable.Range(0, 16).Select(i => from + i).ToArray();

    [Fact]
    public void A_frame_that_flashes_and_goes_back_scores_high()
    {
        Assert.Equal(30f, ScenarioRunner.WorstFlash(new[] { Flat(100), Flat(100), Flat(70), Flat(100), Flat(100) }), 3);
    }

    [Fact]
    public void Steady_change_and_standing_still_do_not()
    {
        Assert.True(ScenarioRunner.WorstFlash(new[] { Ramp(0), Ramp(5), Ramp(10), Ramp(15) }) < 0f);   // a steady pan
        Assert.Equal(0f, ScenarioRunner.WorstFlash(new[] { Flat(50), Flat(50), Flat(50) }));
        Assert.Equal(0f, ScenarioRunner.WorstFlash(new[] { Flat(50), Flat(90) }));                     // too few to tell
    }
}
