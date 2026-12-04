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

    /// <summary>A gun sounds the same every shot: each gun's firing sound has exactly one file (or code variant).</summary>
    [Fact]
    public void Every_gun_has_one_firing_sound()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Sounds");
        foreach (string gun in GameAudio.GunSounds) Assert.True(GameAudio.VariantCount(gun, dir) == 1, $"{gun} has more than one firing sound");
    }

    /// <summary>The real recordings (Art/import_real_sounds.py): every file loads in raylib, is 44.1 kHz 16-bit, isn't
    /// silent or clipped, and every sound the game plays has one.</summary>
    [Fact]
    public void Every_sound_file_loads_and_is_real_audio()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Sounds");
        var files = Directory.GetFiles(dir, "*.wav");
        Assert.NotEmpty(files);
        foreach (string name in new[] { "step", "stepstone", "jump", "land", "grab", "climb", "shot", "shot_ak", "enemyshot", "hit", "hurt", "pickup", "bed_jungle", "bed_sea" })
            Assert.True(GameAudio.OverrideFiles(dir, name).Count > 0, $"no file for {name}");
        foreach (string f in files)
        {
            var wave = Raylib_cs.Raylib.LoadWave(f);
            try
            {
                Assert.True(wave.SampleCount > 0, f);
                Assert.Equal(44100u, wave.SampleRate);
                Assert.Equal(16u, wave.SampleSize);
                short peak = 0;
                unsafe
                {
                    var s = (short*)wave.Data;
                    for (long i = 0; i < wave.SampleCount; i++) peak = Math.Max(peak, Math.Abs(s[i] == short.MinValue ? short.MaxValue : s[i]));
                }
                Assert.InRange(peak / 32767f, 0.05f, 0.995f);
            }
            finally { Raylib_cs.Raylib.UnloadWave(wave); }
        }
    }
}
