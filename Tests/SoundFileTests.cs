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

    /// <summary>Every installed sound says where it came from: its name is in Content/Sounds/CREDITS.md.</summary>
    [Fact]
    public void Every_sound_file_is_credited()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Sounds");
        string credits = File.ReadAllText(Path.Combine(dir, "CREDITS.md"));
        foreach (string name in GameAudio.Names.Where(n => GameAudio.OverrideFiles(dir, n).Count > 0))
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(credits, $@"\b{name}_0\b"), $"{name} isn't in CREDITS.md");
    }

    /// <summary>GameAudio.Samples reads 16-bit .wav files (enemy fire is made from the rifle's): stereo averages to mono.</summary>
    [Fact]
    public void Wav_samples_read_back_and_stereo_averages_to_mono()
    {
        short[] pcm = { 16384, 0, -32768, -32768, 0, 8192 };   // three stereo frames
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            w.Write("RIFF"u8); w.Write(36 + pcm.Length * 2); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(44100); w.Write(44100 * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data"u8); w.Write(pcm.Length * 2); foreach (short s in pcm) w.Write(s);
        }
        Assert.Equal(new[] { 0.25f, -1f, 0.125f }, GameAudio.Samples(ms.ToArray()));
    }

    /// <summary>The re-cut set (Art/import_real_sounds.py --recut): levelled to loudness, so a jog's steps don't lurch
    /// (variants within 2 dB), peaks leave room under -1 dBTP, and the player being hurt is quieter than his gunfire.</summary>
    [Fact]
    public void Recut_sounds_are_level_matched_and_under_the_gunfire()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Sounds");
        static float Db(float[] s) => 10f * MathF.Log10(s.Sum(x => x * x) / s.Length);
        float[] Read(string f) => GameAudio.Samples(File.ReadAllBytes(f));
        foreach (string name in new[] { "step", "stepstone", "land" })
        {
            var levels = GameAudio.OverrideFiles(dir, name).Select(f => Db(Read(f))).ToList();
            Assert.True(levels.Max() - levels.Min() <= 2f, $"{name} variants differ by {levels.Max() - levels.Min():0.0} dB");
        }
        foreach (string name in new[] { "step", "stepstone", "land", "hurt", "pickup", "bed_jungle", "bed_sea" })
            foreach (string f in GameAudio.OverrideFiles(dir, name))
                Assert.True(Read(f).Max(MathF.Abs) <= 0.8f, $"{Path.GetFileName(f)} peaks over -2 dBFS");
        static float Hit(float[] s) => 10f * MathF.Log10(s.Take(6615).Sum(x => x * x) / 6615f);   // the first 150 ms
        float hurt = Hit(Read(GameAudio.OverrideFiles(dir, "hurt")[0]));
        foreach (string gun in new[] { "shot", "shot_ak" })
            Assert.True(Hit(Read(GameAudio.OverrideFiles(dir, gun)[0])) > hurt + 3f, $"{gun} isn't clearly louder than hurt");
    }

    /// <summary>The real recordings (Art/import_real_sounds.py): every file loads in raylib, is 44.1 kHz 16-bit, isn't
    /// silent or clipped, and every sound the game plays has one.</summary>
    [Fact]
    public void Every_sound_file_loads_and_is_real_audio()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", "Sounds");
        var files = Directory.GetFiles(dir, "*.wav");
        Assert.NotEmpty(files);
        foreach (string name in new[] { "step", "stepstone", "jump", "land", "grab", "climb", "shot", "shot_ak", "hit", "hurt", "pickup", "bed_jungle", "bed_sea" })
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
