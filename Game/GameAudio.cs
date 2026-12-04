using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// All the game's sound, made in code (no sound files): footsteps, jump, landing, ledge grabs, shots, hits,
/// the pickup chime, and a looping bed for the place (jungle: river hush, insects, birds; sea: swell).
/// It only listens: it watches the player's state and reads the EventLog (fired, hurt, killed, picked up...),
/// so no gameplay code calls it and it can never change what happens. Silent in headless runs (tests, scenarios,
/// replays rendered to pictures), and its pitch wobble uses its own random stream, not Clock's, so replays match.
/// </summary>
public sealed class GameAudio : Entity
{
    const int Rate = 44100;
    static bool deviceOpen;

    readonly Player player;
    readonly PhysicsWorld world;
    readonly Dictionary<string, Sound[]> sounds = new();
    readonly Random wobble = new(12345);   // audio only: never feeds back into the game
    Music bed;
    System.Runtime.InteropServices.GCHandle bedData;   // raylib streams the bed from this memory every frame: keep it alive and unmoved
    bool hasBed, unloaded;
    long seen;
    PlayerState lastState;
    float airVelY, stride;
    Vector3 lastFeet;
    readonly int[] next = new int[16];

    public static float Volume = 0.8f;

    public GameAudio(Player player, PhysicsWorld world, string? ambience, bool sea)
    {
        this.player = player;
        this.world = world;
        lastState = player.State;
        lastFeet = player.Position;
        seen = EventLog.Total;
        if (Input.Headless) { unloaded = true; return; }
        if (!deviceOpen) { InitAudioDevice(); deviceOpen = IsAudioDeviceReady(); }
        if (!deviceOpen) { unloaded = true; return; }
        SetMasterVolume(Volume);

        foreach (var (name, variants, build) in Table) if (!name.StartsWith("bed_")) Make(name, variants, build);

        string? bedName = ambience == "jungle" ? "bed_jungle" : sea ? "bed_sea" : null;
        if (bedName != null)
        {
            var file = OverrideFiles(SoundFolder, bedName).FirstOrDefault();
            byte[] wav = file != null ? File.ReadAllBytes(file) : Wav(bedName == "bed_jungle" ? JungleBed() : SeaBed());
            bedData = System.Runtime.InteropServices.GCHandle.Alloc(wav, System.Runtime.InteropServices.GCHandleType.Pinned);
            unsafe
            {
                using var type = ".wav".ToUtf8Buffer();
                bed = LoadMusicStreamFromMemory(type.AsPointer(), (byte*)bedData.AddrOfPinnedObject(), wav.Length);
            }
            bed.Looping = true;
            SetMusicVolume(bed, 0.55f);
            PlayMusicStream(bed);
            hasBed = true;
        }
    }

    // ---------------------------------------------------------------- listening

    public override void Update(float dt)
    {
        if (unloaded) return;
        if (hasBed) UpdateMusicStream(bed);

        var state = player.State;
        Vector3 feet = player.Position;
        if (lastState == PlayerState.Grounded && state == PlayerState.Airborne && player.Velocity.Y > 2f) Play("jump", 0.5f);
        if (lastState == PlayerState.Airborne && state == PlayerState.Grounded)
            Play("land", Math.Clamp(0.25f + (-airVelY - 3f) / 14f, 0.2f, 1f), 1f - Math.Clamp((-airVelY - 6f) / 30f, 0f, 0.2f));
        if (state is PlayerState.Hanging or PlayerState.OnPole or PlayerState.Swinging && lastState == PlayerState.Airborne) Play("grab", 0.6f);
        if (state == PlayerState.ClimbingUp && lastState != PlayerState.ClimbingUp) Play("climb", 0.45f);
        if (state == PlayerState.Vaulting && lastState != PlayerState.Vaulting) { Play("grab", 0.5f); Play("jump", 0.45f); }   // the hand slaps the top
        if (state == PlayerState.Grounded)
        {
            float speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
            stride += new Vector2(feet.X - lastFeet.X, feet.Z - lastFeet.Z).Length();
            float gap = player.Sprinting ? 1.25f : 0.85f;
            if (speed > 0.6f && stride > gap)
            {
                stride = 0f;
                Play(OnStone(feet) ? "stepstone" : "step", Math.Clamp(0.18f + speed * 0.05f, 0.2f, 0.55f));
            }
        }
        else stride = 0.6f;   // first step right after landing comes soon
        if (state == PlayerState.Airborne) airVelY = player.Velocity.Y;
        lastState = state;
        lastFeet = feet;

        foreach (var e in EventLog.Since(seen))
        {
            if (e.Source == player.Name)
            {
                if (e.Kind == "fired") Play(player.GunLength > 0.45f ? "shot_ak" : "shot", 0.9f);   // the rifle is the long gun (PlayerShooting)
                else if (e.Kind is "hurt" or "died") Play("hurt", 0.9f);
            }
            else if (e.Kind == "shot") Play("enemyshot", Near(e.Source, 0.8f));
            else if (e.Kind is "hurt" or "killed" && e.Source.StartsWith("Enemy")) Play("hit", e.Kind == "killed" ? 0.9f : 0.6f);
            else if (e.Kind == "picked up") Play("pickup", 0.8f);
        }
        seen = EventLog.Total;
    }

    /// <summary>Louder the closer the named entity is to the player.</summary>
    float Near(string name, float loud)
    {
        var e = Scene?.Entities.FirstOrDefault(x => x.Name == name) as Enemy;
        if (e == null) return loud * 0.5f;
        float d = Vector3.Distance(e.Position, player.Position);
        return loud * Math.Clamp(1f - d / 60f, 0.15f, 1f);
    }

    bool OnStone(Vector3 feet)
        => world.Raycast(feet + new Vector3(0, 0.3f, 0), -Vector3.UnitY, 0.8f, out _, out Collider? hit, c => c.Solid) && hit != null
           && Surfaces.Parse(hit.SurfaceName, hit.Style) is Surface.Stone or Surface.Rock;

    void Play(string name, float volume, float pitch = 1f)
    {
        if (!sounds.TryGetValue(name, out var set)) return;   // the beds are music streams, not in here
        int slot = name.GetHashCode() & 15;
        var s = set[next[slot]++ % set.Length];
        SetSoundVolume(s, volume);
        float wob = GunSounds.Contains(name) ? 0.01f : 0.07f;   // one real gun varies by about 1%; steps and cloth far more
        SetSoundPitch(s, pitch * (1f - wob + 2f * wob * wobble.NextSingle()));
        PlaySound(s);
    }

    public void Unload()
    {
        if (unloaded) return;
        unloaded = true;
        foreach (var set in sounds.Values) foreach (var s in set) UnloadSound(s);
        if (hasBed) { StopMusicStream(bed); UnloadMusicStream(bed); bedData.Free(); }
    }

    // ---------------------------------------------------------------- making the sounds

    /// <summary>Every sound: name, how many variants (so repeats don't sound identical), how it's made.</summary>
    static readonly (string Name, int Variants, Func<int, float[]> Build)[] Table =
    {
        ("step", 6, s => Footstep(s, 0.09f, 900f)),
        ("stepstone", 4, s => Footstep(s, 0.06f, 2600f)),
        ("jump", 2, s => Whoosh(s, 0.16f, 0.25f)),
        ("land", 2, s => Thump(s, 0.22f, 70f, 0.7f)),
        ("grab", 3, s => Footstep(s, 0.05f, 3200f, 0.55f)),
        ("climb", 2, s => Whoosh(s, 0.35f, 0.3f)),
        ("shot", 1, Gunshot),
        ("shot_ak", 1, Gunshot),
        ("enemyshot", 1, s => Lowpass(Gunshot(s), 1800f)),
        ("hit", 3, s => Thump(s, 0.12f, 110f, 0.8f)),
        ("hurt", 2, s => Thump(s, 0.25f, 55f, 1f)),
        ("pickup", 1, _ => Chime()),
        ("bed_jungle", 1, _ => JungleBed()),
        ("bed_sea", 1, _ => SeaBed()),
    };

    /// <summary>Gunfire: one sound per gun, never cycled through variants (a gun sounds the same every shot).</summary>
    public static readonly string[] GunSounds = { "shot", "shot_ak", "enemyshot" };

    /// <summary>How many variants a sound plays through: its files in folder, else the code table's count.</summary>
    public static int VariantCount(string name, string folder = SoundFolder)
        => OverrideFiles(folder, name) is { Count: > 0 } files ? files.Count : Table.First(t => t.Name == name).Variants;

    /// <summary>
    /// "--sounds folder": writes every sound as a .wav to listen to, and checks each is real audio (no NaN, not
    /// silent, not clipping hard). Returns 1 if any isn't.
    /// </summary>
    public static int Dump(string folder)
    {
        Directory.CreateDirectory(folder);
        int bad = 0;
        foreach (var (name, variants, build) in Table)
        {
            if (OverrideFiles(SoundFolder, name) is { Count: > 0 } files)
                Console.WriteLine($"file {name}: {string.Join(", ", files.Select(Path.GetFileName))} in {SoundFolder} replace the code version");
            for (int i = 0; i < variants; i++)
            {
                float[] b = build(i + name.Length * 31);
                float peak = 0f; double sum = 0;
                foreach (float s in b) { peak = MathF.Max(peak, MathF.Abs(s)); sum += s * s; }
                float rms = (float)Math.Sqrt(sum / Math.Max(1, b.Length));
                bool ok = float.IsFinite(peak) && rms > 0.002f && peak < 2.5f;
                if (!ok) bad++;
                Console.WriteLine($"{(ok ? "ok " : "BAD")} {name}_{i}.wav  {b.Length / (float)Rate:0.00}s  peak {peak:0.00}  rms {rms:0.000}");
                File.WriteAllBytes(Path.Combine(folder, $"{name}_{i}.wav"), Wav(b));
            }
        }
        return bad == 0 ? 0 : 1;
    }

    /// <summary>Sound files that replace a sound made in code (the sound lab writes them): Content/Sounds/name_0.wav, name_1.wav...</summary>
    public const string SoundFolder = "Content/Sounds";

    /// <summary>The files standing in for one sound, in variant order: name_N.wav, or name.wav alone; empty when it's made in code.</summary>
    public static List<string> OverrideFiles(string folder, string name)
    {
        if (!Directory.Exists(folder)) return new();
        var numbered = Directory.GetFiles(folder, name + "_*.wav")
            .Select(f => (f, n: int.TryParse(Path.GetFileNameWithoutExtension(f)[(name.Length + 1)..], out int k) ? k : -1))
            .Where(x => x.n >= 0).OrderBy(x => x.n).Select(x => x.f).ToList();
        string single = Path.Combine(folder, name + ".wav");
        return numbered.Count > 0 ? numbered : File.Exists(single) ? new() { single } : new();
    }

    void Make(string name, int variants, Func<int, float[]> build)
    {
        var files = OverrideFiles(SoundFolder, name);
        if (files.Count > 0) variants = files.Count;
        var set = new Sound[variants];
        for (int i = 0; i < variants; i++)
        {
            Wave w = LoadWaveFromMemory(".wav", files.Count > 0 ? File.ReadAllBytes(files[i]) : Wav(build(i + name.Length * 31)));
            set[i] = LoadSoundFromWave(w);
            UnloadWave(w);
        }
        sounds[name] = set;
    }

    static float[] Buf(float seconds) => new float[(int)(seconds * Rate)];

    /// <summary>A short crunch: filtered noise with a fast decay and a soft low knock under it.</summary>
    static float[] Footstep(int seed, float len, float cutoff, float knock = 1f)
    {
        var r = new Random(seed); var b = Buf(len + 0.05f);
        float lp = 0f, a = 1f - MathF.Exp(-MathF.Tau * cutoff / Rate);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float env = MathF.Exp(-t / (len * 0.35f)) * MathF.Min(1f, t * 600f);
            lp += a * ((r.NextSingle() * 2f - 1f) - lp);
            float grit = r.NextSingle() < 0.02f ? (r.NextSingle() - 0.5f) * 0.8f : 0f;   // a twig or a grain here and there
            b[i] = (lp * 1.6f + grit) * env + knock * 0.35f * MathF.Sin(MathF.Tau * 75f * t) * MathF.Exp(-t / 0.025f);
        }
        return b;
    }

    /// <summary>Cloth and air: band noise that swells and fades.</summary>
    static float[] Whoosh(int seed, float len, float loud)
    {
        var r = new Random(seed); var b = Buf(len);
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)b.Length;
            float n = r.NextSingle() * 2f - 1f;
            lp += 0.08f * (n - lp); lp2 += 0.02f * (n - lp2);
            b[i] = (lp - lp2) * 3f * loud * MathF.Sin(MathF.PI * t) * MathF.Sin(MathF.PI * t);
        }
        return b;
    }

    /// <summary>A body hitting something: a dropping low tone and a burst of muffled noise.</summary>
    static float[] Thump(int seed, float len, float freq, float loud)
    {
        var r = new Random(seed); var b = Buf(len);
        float lp = 0f, phase = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            phase += MathF.Tau * freq * (1f + 1.5f * MathF.Exp(-t / 0.02f)) / Rate;
            lp += 0.05f * ((r.NextSingle() * 2f - 1f) - lp);
            b[i] = loud * (MathF.Sin(phase) * 0.8f * MathF.Exp(-t / (len * 0.3f)) + lp * 2f * MathF.Exp(-t / 0.03f));
        }
        return b;
    }

    /// <summary>Crack, boom and a ringing tail off the trees.</summary>
    static float[] Gunshot(int seed)
    {
        var r = new Random(seed); var b = Buf(0.9f);
        float lp = 0f, tail = 0f, phase = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = r.NextSingle() * 2f - 1f;
            lp += 0.35f * (n - lp); tail += 0.03f * (n - tail);
            phase += MathF.Tau * (55f + 90f * MathF.Exp(-t / 0.03f)) / Rate;
            float crack = n * MathF.Exp(-t / 0.006f);
            float body = lp * MathF.Exp(-t / 0.05f);
            float boom = MathF.Sin(phase) * MathF.Exp(-t / 0.12f);
            float echo = tail * 3f * MathF.Exp(-t / 0.35f) * MathF.Min(1f, t * 40f);
            b[i] = 0.9f * crack + 0.8f * body + 0.7f * boom + 0.5f * echo;
        }
        return b;
    }

    static float[] Lowpass(float[] b, float cutoff)
    {
        float a = 1f - MathF.Exp(-MathF.Tau * cutoff / Rate), y = 0f;
        for (int i = 0; i < b.Length; i++) { y += a * (b[i] - y); b[i] = y * 0.7f; }
        return b;
    }

    /// <summary>Three bell notes rising, each with a soft overtone.</summary>
    static float[] Chime()
    {
        var b = Buf(1.4f);
        float[] notes = { 784f, 988f, 1319f };
        for (int k = 0; k < notes.Length; k++)
        {
            int start = (int)(k * 0.09f * Rate);
            for (int i = start; i < b.Length; i++)
            {
                float t = (i - start) / (float)Rate;
                float env = MathF.Exp(-t / 0.45f) * MathF.Min(1f, t * 300f);
                b[i] += 0.22f * env * (MathF.Sin(MathF.Tau * notes[k] * t) + 0.3f * MathF.Sin(MathF.Tau * notes[k] * 2.01f * t));
            }
        }
        return b;
    }

    /// <summary>
    /// 16 seconds of jungle that loops without a seam: a low river and wind hush, insects chirring in waves,
    /// and bird calls dotted through it.
    /// </summary>
    static float[] JungleBed()
    {
        const float len = 16f;
        var r = new Random(7);
        var b = Buf(len);
        float lp = 0f, lp2 = 0f, hp = 0f, prev = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = r.NextSingle() * 2f - 1f;
            lp += 0.02f * (n - lp); lp2 += 0.004f * (n - lp2);
            float hush = (lp * 1.2f + lp2 * 2.5f) * (0.8f + 0.2f * MathF.Sin(MathF.Tau * t / len * 2f));
            hp = 0.9f * (hp + n - prev); prev = n;   // bright noise for the insects
            float chirr = hp * 0.05f * MathF.Max(0f, MathF.Sin(MathF.Tau * 31f * t)) * (0.5f + 0.5f * MathF.Sin(MathF.Tau * t / len * 3f));
            b[i] = hush * 0.5f + chirr;
        }
        // Bird calls: a few kinds of whistles, placed so none runs over the loop point.
        for (int k = 0; k < 14; k++)
        {
            float at = 0.3f + r.NextSingle() * (len - 2.2f);
            int kind = r.Next(3), notes = 1 + r.Next(4);
            float f0 = 1800f + r.NextSingle() * 2200f, loud = 0.04f + r.NextSingle() * 0.06f;
            for (int nn = 0; nn < notes; nn++)
            {
                float start = at + nn * (0.12f + 0.05f * kind), dur = kind == 2 ? 0.35f : 0.1f;
                float phase = 0f;
                for (int i = (int)(start * Rate); i < (int)((start + dur) * Rate) && i < b.Length; i++)
                {
                    float u = (i / (float)Rate - start) / dur;
                    float f = kind switch { 0 => f0 * (1f + 0.4f * u), 1 => f0 * (1.3f - 0.4f * u), _ => f0 * (1f + 0.08f * MathF.Sin(u * 40f)) };
                    phase += MathF.Tau * f / Rate;
                    b[i] += loud * MathF.Sin(phase) * MathF.Sin(MathF.PI * u);
                }
            }
        }
        return Seamless(b);
    }

    /// <summary>The sea: slow swells of low noise, and a hiss as each one breaks.</summary>
    static float[] SeaBed()
    {
        const float len = 14f;
        var r = new Random(9); var b = Buf(len);
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = r.NextSingle() * 2f - 1f;
            lp += 0.01f * (n - lp); lp2 += 0.12f * (n - lp2);
            float swell = 0.5f + 0.5f * MathF.Sin(MathF.Tau * t / len * 4f);
            b[i] = lp * 3f * (0.5f + 0.5f * swell) + lp2 * 0.25f * swell * swell * swell;
        }
        return Seamless(b);
    }

    /// <summary>Crossfades the last second into the first, so the loop has no click.</summary>
    static float[] Seamless(float[] b)
    {
        int f = Rate;
        var o = new float[b.Length - f];
        Array.Copy(b, o, o.Length);
        for (int i = 0; i < f; i++) { float k = i / (float)f; o[i] = b[i] * k + b[o.Length + i] * (1f - k); }
        return o;
    }

    /// <summary>Mono 16-bit WAV bytes (soft-clipped), for raylib to load from memory.</summary>
    static byte[] Wav(float[] samples)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (float s in samples) w.Write((short)(MathF.Tanh(s) * 30000f));
        return ms.ToArray();
    }
}
