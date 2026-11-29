using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class SoundFileTests
{
    [Fact]
    public void Sound_files_replace_a_sound_in_variant_order_and_dont_catch_similar_names()
    {
        string dir = Path.Combine(Path.GetTempPath(), "relic_sound_files_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in new[] { "step_10.wav", "step_2.wav", "step_x.wav", "stepstone_0.wav", "land.wav" }) File.WriteAllBytes(Path.Combine(dir, f), new byte[1]);
            Assert.Equal(new[] { "step_2.wav", "step_10.wav" }, GameAudio.OverrideFiles(dir, "step").Select(Path.GetFileName));
            Assert.Equal(new[] { "stepstone_0.wav" }, GameAudio.OverrideFiles(dir, "stepstone").Select(Path.GetFileName));
            Assert.Equal(new[] { "land.wav" }, GameAudio.OverrideFiles(dir, "land").Select(Path.GetFileName));
            Assert.Empty(GameAudio.OverrideFiles(dir, "jump"));
            Assert.Empty(GameAudio.OverrideFiles(Path.Combine(dir, "missing"), "step"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
