using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// All the game's sound: files in Content/Sounds (name_0.wav...), else a few made in code. Footsteps per surface,
/// climbing, guns (one sound per gun), reloads, impacts, grenades, bodies, story cues, a looping bed for the place,
/// and the score: calm and combat music crossfaded as fights start and end (level "music"; MusicState, Heat).
/// It only listens: it watches the player's state and weapon, reads the EventLog (fired, hurt, killed, picked up...)
/// and ShotEffects.OnSound (cosmetic impacts and brass), so it can never change what happens. Headless runs
/// (tests, scenarios) listen without a device, counting what they'd play (scenarios: sound.name), and its pitch
/// wobble uses its own random stream, not Clock's, so replays match.
/// </summary>
public sealed class GameAudio : Entity
{
    const int Rate = 44100;
    static bool deviceOpen;

    readonly Player player;
    readonly PhysicsWorld world;
    readonly PlayerShooting? shooting;
    readonly float? waterLevel;
    readonly bool desert;
    readonly Dictionary<string, Sound[]> sounds = new();
    readonly Random wobble = new(12345);   // audio only: never feeds back into the game
    Music bed;
    System.Runtime.InteropServices.GCHandle bedData;   // raylib streams the bed from this memory every frame: keep it alive and unmoved
    bool hasBed, unloaded, silent;
    long seen;
    PlayerState lastState;
    bool lastHopping;   // the vault's hop had started (its sound once, at the hop)
    float airVelY, stride, climbed, lastSpeed, sinceFast = 9f;
    Vector3 lastFeet;
    bool wasReloading;
    WeaponDefinition? lastWeapon;
    readonly int[] next = new int[16];
    readonly Dictionary<Entity, (Vector3 Feet, float Stride)> walkers = new();   // enemies and Wade, for their footsteps
    readonly List<(string Name, float Volume, float Delay, Vector3 At)> later = new();   // far gunfire arrives late (sound: 343 m/s)

    /// <summary>The Options page: master volume takes effect at once, even paused (entities don't update then).</summary>
    public static void ApplyVolume() { if (deviceOpen) SetMasterVolume(GameSettings.MasterVolume); }

    // The score (level "music"): a calm and a combat stream crossfaded by Heat. A fight starts when an enemy aims or
    // fires, or the player fires with a living enemy within MusicFightRange; it ends MusicCalmAfter after the last.
    // Worked out headless too (scenarios: game.audio.MusicState), the streams only play with a device and files.
    public enum MusicMood { Calm, Combat }
    public MusicMood MusicState { get; private set; }
    public float Heat { get; private set; }   // 0 calm .. 1 combat: the crossfade
    // Ducking: gunfire and hits push Duck to 1, a subtitle on screen (a bark, a story line) holds it at half; it falls
    // back to 0 over MusicDuckRelease. The music and the bed play at 1 - MusicDuckDepth * Duck.
    public float Duck { get; private set; }
    static readonly HashSet<string> Ducks = new() { "shot", "shot_ak", "enemyshot", "hit", "hurt", "explosion" };
    float DuckLevel => 1f - Math.Clamp(GameSettings.MusicDuckDepth, 0f, 1f) * Duck;
    float sinceFight = float.MaxValue;
    bool killedThisFight;
    Music calmMusic, combatMusic;
    bool hasCalm, hasCombat;
    // Low health (under GameSettings.LowHealthBelow, alive): a heartbeat, faster the lower he is; stops once regen lifts him.
    public bool Heartbeat { get; private set; }
    float beatTimer;
    /// <summary>The pause menu: the music, the bed and every sound still ringing hold still until it closes (scenarios: game.audio.Paused).</summary>
    public bool Paused { get; private set; }
    /// <summary>The volume the last sound effect played at, after the Sound effects option (scenarios: game.audio.LastVolume).</summary>
    public float LastVolume { get; private set; }

    // Scenarios (sound.<name>): how many times each sound was asked for in this scene, file or no file, device or
    // none (headless runs listen too, they just don't play).
    static readonly Dictionary<string, int> asked = new();
    public static int Asked(string name) => asked.GetValueOrDefault(name);
    // sound.pan.<name>: where the last play of a sound from a place in the world sat, -1 hard left .. +1 hard right.
    static readonly Dictionary<string, float> pans = new();
    public static float Pan(string name) => pans.GetValueOrDefault(name);

    public GameAudio(Player player, PhysicsWorld world, LevelData level, PlayerShooting? shooting = null, ShotEffects? effects = null)
    {
        this.player = player;
        this.world = world;
        this.shooting = shooting;
        waterLevel = level.WaterLevel;
        desert = level.Ambience == "desert" || level.Ambience == null && level.Look == "Desert";   // the Prologue: Look only
        lastState = player.State;
        lastFeet = player.Position;
        lastWeapon = shooting?.CurrentWeapon;
        seen = EventLog.Total;
        asked.Clear();
        pans.Clear();
        if (effects != null) effects.OnSound += (name, at) => Play(name, Near(at, 0.7f), at: at);   // impacts and brass (cosmetic)
        Hud.NoteOpened += NoteOpened;   // let go in Unload

        // The place's bed: bed_<ambience> (jungle, street, desert...), else the sea where there's water. Files only,
        // except jungle, sea and street, which have one made in code. Counted before the headless return (sound.bed_street).
        string? bedName = level.Ambience is { Length: > 0 } a ? "bed_" + a : waterLevel != null ? "bed_sea" : desert ? "bed_desert" : null;
        if (bedName != null && OverrideFiles(SoundFolder, bedName).Count == 0 && bedName is not ("bed_jungle" or "bed_sea" or "bed_street")) bedName = null;
        if (bedName != null) Heard(bedName);

        if (Input.Headless) { silent = true; return; }
        if (!deviceOpen) { InitAudioDevice(); deviceOpen = IsAudioDeviceReady(); }
        if (!deviceOpen) { silent = true; return; }
        ApplyVolume();

        foreach (var (name, variants, build) in Table) if (!name.StartsWith("bed_")) Make(name, variants, build);

        if (bedName != null)
        {
            var file = OverrideFiles(SoundFolder, bedName).FirstOrDefault();
            byte[] wav = file != null ? File.ReadAllBytes(file) : Wav(bedName switch { "bed_jungle" => JungleBed(), "bed_street" => StreetBed(), _ => SeaBed() });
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

        if (level.Music is { Length: > 0 } m)
        {
            hasCalm = LoadScore($"music_{m}_calm", out calmMusic, 1f);
            hasCombat = LoadScore($"music_{m}_combat", out combatMusic, 0f);
        }
    }

    static bool LoadScore(string name, out Music music, float volume)
    {
        music = default;
        string? file = OverrideFiles(SoundFolder, name).FirstOrDefault();
        if (file == null) return false;   // no file yet: silent, like the table's hooks
        music = LoadMusicStream(file);
        music.Looping = true;
        SetMusicVolume(music, volume * MusicLevel);
        PlayMusicStream(music);
        return true;
    }

    static float MusicLevel => 0.6f * GameSettings.MusicVolume;

    bool EnemyNear() => Scene != null && Scene.Entities.OfType<Enemy>()
        .Any(e => e.IsAlive && Vector3.Distance(e.Position, player.Position) < GameSettings.MusicFightRange);

    void Fight() { sinceFight = 0f; MusicState = MusicMood.Combat; }

    /// <summary>After the events: calm again once nobody has fired for a while (a sting if someone died), and the crossfade.</summary>
    void UpdateMusic(float dt)
    {
        sinceFight += dt;
        if (MusicState == MusicMood.Combat && sinceFight > GameSettings.MusicCalmAfter)
        {
            MusicState = MusicMood.Calm;
            if (killedThisFight && !EnemyNear()) Play("music_clear", 0.7f);   // the fight is won (or left behind)
            killedThisFight = false;
        }
        Heat = MathUtil.MoveTowardsF(Heat, MusicState == MusicMood.Combat ? 1f : 0f, dt / MathF.Max(0.01f, GameSettings.MusicFade));
        Duck = MathUtil.MoveTowardsF(Duck, 0f, dt / MathF.Max(0.01f, GameSettings.MusicDuckRelease));
        if (Hud.SubtitleShowing) Duck = MathF.Max(Duck, 0.5f);   // a spoken line reads over the score
        if (hasCalm) { UpdateMusicStream(calmMusic); SetMusicVolume(calmMusic, (1f - Heat) * MusicLevel * DuckLevel); }
        if (hasCombat) { UpdateMusicStream(combatMusic); SetMusicVolume(combatMusic, Heat * MusicLevel * DuckLevel); }
        if (hasBed) SetMusicVolume(bed, 0.55f * DuckLevel * GameSettings.SfxVolume);
    }

    // ---------------------------------------------------------------- listening

    public override void Update(float dt)
    {
        if (unloaded) return;
        if (hasBed) UpdateMusicStream(bed);

        var state = player.State;
        Vector3 feet = player.Position;
        float speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        if (lastState == PlayerState.Grounded && state == PlayerState.Airborne && player.Velocity.Y > 2f) Play("jump", 0.5f);
        if (lastState == PlayerState.Airborne && state == PlayerState.Grounded)
            Play("land", Math.Clamp(0.25f + (-airVelY - 3f) / 14f, 0.2f, 1f), 1f - Math.Clamp((-airVelY - 6f) / 30f, 0f, 0.2f));
        if (state != lastState && state == PlayerState.Swinging && player.OnFeature?.Kind == ClimbFeature.Kinds.Rope) Play("rope", 0.5f);
        if (state is PlayerState.Hanging or PlayerState.OnPole or PlayerState.Swinging && lastState == PlayerState.Airborne) Play("grab", 0.6f);
        if (state == PlayerState.ClimbingUp && lastState != PlayerState.ClimbingUp) Play("climb", 0.45f);
        // (the hop, not the run-up a stride before it: Player.VaultRunningUp)
        bool hopping = state == PlayerState.Vaulting && !player.VaultRunningUp;
        if (hopping && !lastHopping)
        {
            if (sounds.ContainsKey("vault") || silent) Play("vault", 0.5f);
            else { Play("grab", 0.5f); Play("jump", 0.45f); }   // no vault file: the hand slaps the top
        }
        lastHopping = hopping;
        if (state == PlayerState.Grounded || player.VaultRunningUp)
        {
            stride += new Vector2(feet.X - lastFeet.X, feet.Z - lastFeet.Z).Length();
            float gap = player.Sprinting ? 1.25f : 0.85f;
            if (speed > 0.6f && stride > gap)
            {
                stride = 0f;
                Step(feet, Math.Clamp(0.18f + speed * 0.05f, 0.2f, 0.55f), speed);
            }
            sinceFast = speed > 3.5f ? 0f : sinceFast + dt;
            if (lastSpeed >= 0.8f && speed < 0.8f && sinceFast < 0.6f) Play("scuff", 0.4f);   // a hard stop from a run
        }
        else stride = 0.6f;   // first step right after landing comes soon
        // Hands and feet on a ladder or pipe, hands along a ledge: a sound each 35-45 cm moved.
        if (state == lastState && state is PlayerState.OnPole or PlayerState.Hanging)
        {
            climbed += state == PlayerState.OnPole ? MathF.Abs(feet.Y - lastFeet.Y) : new Vector2(feet.X - lastFeet.X, feet.Z - lastFeet.Z).Length();
            if (climbed > (state == PlayerState.OnPole ? 0.35f : 0.45f))
            {
                climbed = 0f;
                Play(state == PlayerState.Hanging ? "shimmy" : player.OnFeature?.Kind == ClimbFeature.Kinds.Ladder ? "ladder" : "pipe", 0.4f);
            }
        }
        else climbed = 0f;
        if (state == PlayerState.Airborne) airVelY = player.Velocity.Y;
        lastState = state;
        lastFeet = feet;
        lastSpeed = state == PlayerState.Grounded ? speed : 0f;

        if (shooting != null)
        {
            if (shooting.IsReloading && !wasReloading) Play(shooting.CurrentWeapon.Automatic ? "reload_ak" : "reload", 0.6f);
            wasReloading = shooting.IsReloading;
            if (shooting.CurrentWeapon != lastWeapon) { Play("draw", 0.5f); lastWeapon = shooting.CurrentWeapon; }
        }

        Walkers();

        float frac = player.Health / GameSettings.PlayerMaxHealth, below = MathF.Max(0.01f, GameSettings.LowHealthBelow);
        Heartbeat = !player.IsDead && frac < below;
        beatTimer -= dt;
        if (!Heartbeat) beatTimer = 0f;   // the first beat comes at once when he drops low
        else if (beatTimer <= 0f)
        {
            float low = 1f - frac / below;
            Play("heartbeat", 0.35f + 0.35f * low);
            beatTimer = 0.95f - 0.35f * low;   // ~63 bpm at the line, ~100 near death
        }

        for (int i = later.Count - 1; i >= 0; i--)
        {
            var (name, volume, delay, from) = later[i];
            if (delay - dt > 0f) { later[i] = (name, volume, delay - dt, from); continue; }
            later.RemoveAt(i);
            Play(name, volume, count: false, at: from);   // counted when it happened; panned from where it was fired
        }

        foreach (var e in EventLog.Since(seen))
        {
            Entity? who = Scene?.Entities.FirstOrDefault(x => x.Name == e.Source);
            Vector3 at = who is Enemy en ? en.Position : who is WadeNpc w ? w.Position : player.Position;
            if (e.Source == player.Name)
            {
                if (e.Kind == "fired")
                {
                    Play(player.GunLength > 0.45f ? "shot_ak" : "shot", 0.9f);   // the rifle is the long gun (PlayerShooting)
                    if (e.Detail.EndsWith("in the head")) Play("headshot", 0.6f);   // a crisp tick, so a headshot never sounds like a body hit
                    if (EnemyNear()) Fight();
                }
                else if (e.Kind == "hurt") Play("hurt", 0.9f);
                else if (e.Kind == "died") Play("death", 0.9f, orElse: "hurt");
                else if (e.Kind == "fell to death") Play("fallthud", 1f);   // full volume: the file is mastered to -14 LUFS
                else if (e.Kind == "threw a grenade") Play("grenade_throw", 0.5f);
                else if (e.Kind == "cover") Play("cover", 0.45f);
                else if (e.Kind == "leap") Play("leap", 0.5f, orElse: "jump");
                else if (e.Kind == "corner") Play("shimmy", 0.4f);
                else if (e.Kind == "dryfire") Play("dryfire", 0.6f);   // the trigger on an empty gun (from the event: an auto-switch may already have drawn the next gun)
            }
            else if (e.Source == "Story" && e.Kind is "boom" or "thrown" or "gets up")
            {   // the opening's blast (Story's shot "boom"): not where his body is, so not placed
                if (e.Kind == "boom") { Play("explosion", 1f); Play("crumble", 0.8f); }
                else if (e.Kind == "thrown") Play("bodyfall", 0.9f);
                else Play("getup", 0.5f);
            }
            else if (e.Kind == "shot")
            {
                // The enemy's gun heard from where he is: quieter and later the further off.
                float d = Vector3.Distance(at, player.Position);
                Heard("enemyshot");
                Fight();
                later.Add((d < 15f ? "shot_ak" : "enemyshot", Near(at, 0.6f), d / 343f, at));   // close: his rifle as it is
                if (e.Detail == "missed" && d < 40f) Play("whiz", 0.5f, at: Vector3.Lerp(player.Position, at, 0.15f));   // passes by on his side, near you
            }
            else if (e.Kind is "hurt" or "killed" && e.Source.StartsWith("Enemy"))
            {
                Play("hit", e.Kind == "killed" ? 0.9f : 0.6f);
                if (e.Kind == "killed" && MusicState == MusicMood.Combat) killedThisFight = true;
                if (e.Kind == "killed") { Heard("bodyfall"); later.Add(("bodyfall", Near(at, 0.7f), 0.5f, at)); }
            }
            else if (e.Kind == "knocked down") Play("bodyfall", Near(at, 0.7f), at: at);
            else if (e.Kind == "getting up") Play("getup", Near(at, 0.4f), at: at);
            else if (e.Kind == "aim" && e.Source.StartsWith("Enemy")) { Play("enemy_aim", Near(at, 0.6f), at: at); Fight(); }
            else if (e.Kind == "picked up") Play(e.Source == "Ammo" ? "ammo" : "pickup", 0.8f);   // ammo isn't treasure: its own sound
            else if (e.Kind == "exploded") Play("explosion", Near(at, 1f, 120f), at: at);
            else if (e.Source == "Helicopter" && e.Kind == "fired") Play("rpg_launch", 1f);
            else if (e.Source == "Helicopter" && e.Kind == "arriving") Heard("heli_rotor");
            else if (e.Kind == "pushed") Play("push", 0.5f);
            else if (e.Kind == "fell out") Play("propfall", 0.6f);
            else if (e.Kind == "started" && e.Source.StartsWith("Crumbl")) Play("crumble", 0.8f);
            else if (e.Kind == "autosaved") Play("checkpoint", 0.5f);
            else if (e.Kind == "hint") Play("hint", 0.4f);
            else if (e.Kind == "locked") Play("rattle", 0.6f);
            else if (e.Kind == "door opened") Play("door_open", 0.6f);
            else if (e.Kind == "door shut") Play("door_shut", 0.7f);
            else if (e.Kind == "chapter begins") Play("chapter", 0.6f);
            else if (e.Kind == "encounter_wave") Play("encounter_wave", 0.7f);   // "more are coming": a sting as the reinforcements wake
            else if (e.Kind == "encounter_clear") { Play("music_clear", 0.7f); killedThisFight = false; }   // "it's over" on the last kill, not later when the music calms
            // A guard's shout voiced from where he stands (bark_spot_0.wav...); no file: the subtitle alone, as before.
            else if (e.Kind == "bark" && who is Enemy && e.Detail.IndexOf(':') is int colon and > 0)
                Play("bark_" + e.Detail[..colon], Near(at, 0.9f, 40f), at: at);
        }
        seen = EventLog.Total;
        UpdateMusic(dt);
        UpdateRotor();
    }

    // A note opened (Interactables -> Hud.OpenNote): the paper rustles at once (the open note freezes Update).
    void NoteOpened() { if (!unloaded) Play("paper", 0.6f); }

    /// <summary>A footstep for what's underfoot: a file per surface when there is one, else the old two sets. Faster
    /// steps land a little harder and higher.</summary>
    void Step(Vector3 feet, float volume, float speed)
    {
        string name = StepName(feet, out string orElse);
        Play(name, volume, 1f + Math.Clamp((speed - 3f) * 0.015f, -0.03f, 0.05f), orElse);
    }

    /// <summary>orElse: the set this surface used before it had its own (stone and rock: stepstone, the rest: step).</summary>
    string StepName(Vector3 feet, out string orElse)
    {
        bool found = world.Raycast(feet + new Vector3(0, 0.3f, 0), -Vector3.UnitY, 0.8f, out _, out Collider? hit, c => c.Solid) && hit != null;
        orElse = found && Surfaces.Parse(hit!.SurfaceName, hit.Style) is Surface.Stone or Surface.Rock ? "stepstone" : "step";
        if (waterLevel is float wl && feet.Y < wl + 0.05f) return "step_water";
        if (!found) return orElse;
        return ShotEffects.MaterialOf(hit!) switch
        {
            ShotEffects.Material.Wood => "step_wood",
            ShotEffects.Material.Metal => "step_metal",
            ShotEffects.Material.Soft when desert => "step_sand",
            _ => orElse,
        };
    }

    /// <summary>Enemies and Wade walking near the player: their footsteps, quieter with distance.</summary>
    void Walkers()
    {
        if (Scene == null) return;
        foreach (var e in Scene.Entities)
        {
            Vector3 feet;
            if (e is Enemy en && en.IsAlive && !en.IsDown) feet = en.Position;
            else if (e is WadeNpc w && w.IsAlive) feet = w.Position;
            else continue;
            if (!walkers.TryGetValue(e, out var was)) { walkers[e] = (feet, 0f); continue; }
            float s = was.Stride + new Vector2(feet.X - was.Feet.X, feet.Z - was.Feet.Z).Length();
            if (s > 0.9f)
            {
                s = 0f;
                if (Vector3.Distance(feet, player.Position) < 25f) Play(StepName(feet, out string orElse), Near(feet, 0.35f, 25f), 1f, orElse, at: feet);
            }
            walkers[e] = (feet, s);
        }
    }

    /// <summary>Louder the closer a place is to the player; never below 15% (at range and beyond), so cull far sounds yourself.</summary>
    float Near(Vector3 at, float loud, float range = 60f)
        => loud * Math.Clamp(1f - Vector3.Distance(at, player.Position) / range, 0.15f, 1f);

    static void Heard(string name) => asked[name] = asked.GetValueOrDefault(name) + 1;

    /// <summary>Play a sound: name's files, else orElse's; nothing if neither has any (a hook waiting for its file).</summary>
    void Play(string name, float volume, float pitch = 1f, string? orElse = null, bool count = true, Vector3? at = null)
    {
        if (count) Heard(name);
        if (Ducks.Contains(name)) Duck = 1f;   // before the headless return: scenarios read it
        volume *= Math.Clamp(GameSettings.SfxVolume, 0f, 1f);   // the Options page's Sound effects row (the score has its own)
        LastVolume = volume;
        float side = at is Vector3 p ? Side(p) : 0f;   // the player's own sounds stay centred
        if (at != null) pans[name] = side;
        if (silent) return;
        if (!sounds.ContainsKey(name) && orElse != null) name = orElse;
        if (!sounds.TryGetValue(name, out var set)) return;   // the beds are music streams, not in here
        int slot = name.GetHashCode() & 15;
        var s = set[next[slot]++ % set.Length];
        SetSoundVolume(s, volume);
        float wob = GunSounds.Contains(name) ? 0.01f : 0.07f;   // one real gun varies by about 1%; steps and cloth far more
        SetSoundPitch(s, pitch * (1f - wob + 2f * wob * wobble.NextSingle()));
        SetSoundPan(s, 0.5f - 0.4f * side);   // raylib 5.5: 1 is left, 0.5 centre; 0.4 so the far ear still hears it
        PlaySound(s);
    }

    /// <summary>Where a place sits across the view: -1 hard left .. +1 hard right of the camera, 0 ahead, behind or on you.</summary>
    float Side(Vector3 at)
    {
        if (Scene == null) return 0f;
        Camera3D cam = Scene.Camera;
        Vector3 fwd = cam.Target - cam.Position, to = at - cam.Position;
        Vector2 right = new(-fwd.Z, fwd.X), flat = new(to.X, to.Z);   // cross(forward, up) on the ground
        if (right.LengthSquared() < 1e-8f || flat.LengthSquared() < 0.01f) return 0f;
        return Math.Clamp(Vector2.Dot(Vector2.Normalize(right), Vector2.Normalize(flat)), -1f, 1f);
    }

    /// <summary>The pause menu opened or closed: hold every stream and sound where it is, then carry on from there.</summary>
    public void SetPaused(bool on)
    {
        if (Paused == on || unloaded) return;
        Paused = on;
        if (silent) return;
        foreach (var set in sounds.Values) foreach (var s in set) { if (on) PauseSound(s); else ResumeSound(s); }
        foreach (var (has, m) in new[] { (hasBed, bed), (hasCalm, calmMusic), (hasCombat, combatMusic) })
            if (has) { if (on) PauseMusicStream(m); else ResumeMusicStream(m); }
    }

    public void Unload()
    {
        if (unloaded) return;
        unloaded = true;
        Hud.NoteOpened -= NoteOpened;
        foreach (var set in sounds.Values) foreach (var s in set) UnloadSound(s);
        if (hasBed) { StopMusicStream(bed); UnloadMusicStream(bed); bedData.Free(); }
        if (hasCalm) { StopMusicStream(calmMusic); UnloadMusicStream(calmMusic); }
        if (hasCombat) { StopMusicStream(combatMusic); UnloadMusicStream(combatMusic); }
        if (hasRotor) { StopMusicStream(rotor); UnloadMusicStream(rotor); rotorData.Free(); }
    }

    // The RPG helicopter's rotor (Crumbling.HeliLoudness): a looped stream made on first need, its volume following it.
    Music rotor;
    System.Runtime.InteropServices.GCHandle rotorData;
    bool hasRotor;
    Crumbling? crumbling;

    void UpdateRotor()
    {
        if (silent || unloaded) return;
        crumbling ??= Scene?.Entities.OfType<Crumbling>().FirstOrDefault();
        float loud = crumbling?.HeliLoudness ?? 0f;
        if (loud <= 0f && !hasRotor) return;
        if (!hasRotor)
        {
            var file = OverrideFiles(SoundFolder, "heli_rotor").FirstOrDefault();
            byte[] wav = file != null ? File.ReadAllBytes(file) : Wav(RotorLoop());
            rotorData = System.Runtime.InteropServices.GCHandle.Alloc(wav, System.Runtime.InteropServices.GCHandleType.Pinned);
            unsafe
            {
                using var type = ".wav".ToUtf8Buffer();
                rotor = LoadMusicStreamFromMemory(type.AsPointer(), (byte*)rotorData.AddrOfPinnedObject(), wav.Length);
            }
            rotor.Looping = true;
            PlayMusicStream(rotor);
            hasRotor = true;
        }
        UpdateMusicStream(rotor);
        SetMusicVolume(rotor, loud * GameSettings.SfxVolume);
    }

    /// <summary>A helicopter close by: the blades' slap (a thudding pulse, 11 a second), the turbine's whine and the
    /// rush of the downwash. 4 s, a whole number of slaps, so it loops without a seam.</summary>
    static float[] RotorLoop()
    {
        const float len = 4f, slap = 11f;
        var r = new Random(23); var b = Buf(len);
        float lp = 0f, lp2 = 0f, hp = 0f, ph = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = r.NextSingle() * 2f - 1f;
            lp += 0.04f * (n - lp); lp2 += 0.25f * (n - lp2); hp = lp2 - lp;
            float u = t * slap % 1f;                          // where in a slap
            float pulse = MathF.Exp(-u * 9f);
            ph += MathF.Tau * (62f + 18f * pulse) / Rate;      // the thump, pitched up at its front
            float whine = 0.05f * MathF.Sin(MathF.Tau * 1760f * t) + 0.025f * MathF.Sin(MathF.Tau * 3520f * t + 1f);
            b[i] = 0.9f * MathF.Sin(ph) * pulse + 1.6f * lp * (0.35f + pulse) + 0.25f * hp * (0.4f + 0.6f * pulse) + whine;
        }
        for (int i = 0; i < b.Length; i++) b[i] *= 0.45f;
        return b;
    }

    /// <summary>An RPG going off: a sharp crack, a deep whump and the rocket motor's hiss tearing away.</summary>
    static float[] RpgLaunch(int seed)
    {
        var whump = Thump(seed, 0.7f, 48f, 1.1f);
        var hiss = Whoosh(seed + 1, 1.2f, 0.9f);
        var b = Buf(1.2f);
        var r = new Random(seed + 2);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            b[i] = (i < whump.Length ? whump[i] : 0f) + hiss[i] * MathF.Exp(-t * 1.5f) + (r.NextSingle() * 2f - 1f) * 0.9f * MathF.Exp(-t / 0.012f);
        }
        return b;
    }

    // ---------------------------------------------------------------- making the sounds

    /// <summary>Every sound: name, how many variants (so repeats don't sound identical), how it's made. Rows with 0 and
    /// null are hooks waiting for files: silent until Content/Sounds has name_0.wav... (no placeholder noises).</summary>
    static readonly (string Name, int Variants, Func<int, float[]>? Build)[] Table =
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
        ("ammo", 2, s => Footstep(s, 0.07f, 2200f, 0.7f)),   // a box of rounds rattling into the pack (not the treasure chime)
        ("headshot", 1, s => Thump(s, 0.05f, 1500f, 0.5f)),
        ("heartbeat", 1, _ => LubDub()),   // low health: lub-dub (a file in Content/Sounds replaces it)
        ("bed_jungle", 1, _ => JungleBed()),
        ("bed_sea", 1, _ => SeaBed()),
        ("bed_street", 1, _ => StreetBed()),
        ("rpg_launch", 1, s => RpgLaunch(s)),   // the helicopter gunman's RPG going off (Crumbling.Helicopter.cs)
        ("heli_rotor", 0, null),   // its rotor: a loop made in code (RotorLoop), a file in Content/Sounds replaces it
        ("bed_desert", 0, null),
        ("rattle", 0, null),     // a locked door tried (Interactables: "needs")
        // A use door swinging open and shut, a note picked up to read (Interactables; files from Art/sound_recipes)
        ("door_open", 0, null),
        ("door_shut", 0, null),
        ("paper", 0, null),
        ("fallthud", 0, null),   // a body hitting the street from the flat's balcony (Art/sound_recipes)
        ("reload", 0, null),
        ("reload_ak", 0, null),
        ("dryfire", 0, null),
        ("draw", 0, null),
        ("casing", 0, null),
        ("whiz", 0, null),
        ("impact_soft", 0, null),
        ("impact_stone", 0, null),
        ("impact_wood", 0, null),
        ("impact_metal", 0, null),
        ("grenade_throw", 0, null),
        ("grenade_bounce", 0, null),
        ("explosion", 0, null),
        ("step_sand", 0, null),
        ("step_wood", 0, null),
        ("step_metal", 0, null),
        ("step_water", 0, null),
        ("scuff", 0, null),
        ("vault", 0, null),
        ("leap", 0, null),
        ("shimmy", 0, null),
        ("ladder", 0, null),
        ("pipe", 0, null),
        ("rope", 0, null),
        ("cover", 0, null),
        ("bodyfall", 0, null),
        ("getup", 0, null),
        ("death", 0, null),
        ("enemy_aim", 0, null),
        ("push", 0, null),
        ("propfall", 0, null),
        ("crumble", 0, null),
        ("checkpoint", 0, null),
        ("hint", 0, null),
        ("chapter", 0, null),
        // Guard barks (Enemy.Bark kinds): voice slots, silent until a recording is put in Content/Sounds
        ("bark_spot", 0, null), ("bark_heard", 0, null), ("bark_hit", 0, null), ("bark_down", 0, null),
        ("bark_lost", 0, null), ("bark_flank", 0, null), ("bark_calm", 0, null), ("bark_nothing", 0, null), ("bark_wave", 0, null),
        ("encounter_wave", 0, null),   // a sting as an encounter's reinforcement wave wakes (Enemy.Die); silent until a file is in Content/Sounds
        ("music_clear", 0, null),   // a sting as the combat music ends after a kill (the score itself: level "music" streams)
    };

    /// <summary>Every sound name the game asks for (scenarios, the MCP's sound_game and sound_install).</summary>
    public static IEnumerable<string> Names => Table.Select(t => t.Name);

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
            for (int i = 0; i < variants && build != null; i++)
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

    void Make(string name, int variants, Func<int, float[]>? build)
    {
        var files = OverrideFiles(SoundFolder, name);
        // Enemy fire is the player's own rifle recording heard from afar: duller (low-passed) and quieter. Close by,
        // the rifle file itself plays (EnemyShot).
        if (name == "enemyshot" && files.Count == 0 && OverrideFiles(SoundFolder, "shot_ak") is { Count: > 0 } rifle)
        {
            Wave far = LoadWaveFromMemory(".wav", Wav(Lowpass(Samples(File.ReadAllBytes(rifle[0])), 1800f)));
            sounds[name] = new[] { LoadSoundFromWave(far) };
            UnloadWave(far);
            return;
        }
        if (files.Count > 0) variants = files.Count;
        else if (build == null) return;   // a hook waiting for its file: silent
        var set = new Sound[variants];
        for (int i = 0; i < variants; i++)
        {
            Wave w = LoadWaveFromMemory(".wav", files.Count > 0 ? File.ReadAllBytes(files[i]) : Wav(build!(i + name.Length * 31)));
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
    /// <summary>A heartbeat: two soft low thuds (lub, then a quieter dub 0.16 s later), pure sine so it sits under the mix.</summary>
    static float[] LubDub()
    {
        var b = Buf(0.5f);
        foreach (var (start, loud) in new[] { (0f, 0.9f), (0.16f, 0.6f) })
            for (int i = (int)(start * Rate); i < b.Length; i++)
            {
                float t = i / (float)Rate - start;
                b[i] += loud * MathF.Sin(MathF.Tau * (48f + 30f * MathF.Exp(-t / 0.015f)) * t) * MathF.Exp(-t / 0.06f) * MathF.Min(1f, t * 400f);
            }
        return b;
    }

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

    /// <summary>
    /// 18 seconds of town street that loops: a low city rumble, wind gusting along the street, a few cars passing
    /// at a distance (a swell of filtered road noise) and the odd far metal clank. Nothing near or loud: it fills
    /// the quiet between shots without hiding them.
    /// </summary>
    static float[] StreetBed()
    {
        const float len = 18f;
        var r = new Random(11); var b = Buf(len);
        float rum = 0f, rum2 = 0f, wind = 0f, wind2 = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = r.NextSingle() * 2f - 1f;
            rum += 0.006f * (n - rum); rum2 += 0.0015f * (n - rum2);   // far traffic and generators: a dull low bed
            wind += 0.03f * (n - wind); wind2 += 0.25f * (wind - wind2);
            float gust = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(MathF.Tau * t / len * 3f + 1.3f * MathF.Sin(MathF.Tau * t / len)), 2f);
            b[i] = rum * 2.6f + rum2 * 4f + (wind - wind2) * 0.35f * gust;
        }
        // Cars passing far off: road noise that swells and fades, its pitch falling a little as it goes by.
        for (int k = 0; k < 4; k++)
        {
            float at = 0.5f + k * (len - 2f) / 4f + r.NextSingle() * 1.2f, dur = 3f + r.NextSingle() * 1.5f, loud = 0.08f + 0.05f * r.NextSingle();
            float lp = 0f, lp2 = 0f;
            for (int i = (int)(at * Rate); i < (int)((at + dur) * Rate) && i < b.Length; i++)
            {
                float u = (i / (float)Rate - at) / dur;
                float n = r.NextSingle() * 2f - 1f, cut = 0.05f - 0.025f * u;
                lp += cut * (n - lp); lp2 += cut * (lp - lp2);
                b[i] += loud * lp2 * 6f * MathF.Pow(MathF.Sin(MathF.PI * u), 2f);
            }
        }
        // A far clank now and then (a shutter, a pipe): two inharmonic tones ringing down.
        for (int k = 0; k < 3; k++)
        {
            float at = 1.5f + r.NextSingle() * (len - 3.5f), f0 = 300f + r.NextSingle() * 500f, loud = 0.025f + 0.02f * r.NextSingle();
            for (int i = (int)(at * Rate); i < (int)((at + 0.8f) * Rate) && i < b.Length; i++)
            {
                float u = i / (float)Rate - at;
                b[i] += loud * MathF.Exp(-u * 7f) * (MathF.Sin(MathF.Tau * f0 * u) + 0.6f * MathF.Sin(MathF.Tau * f0 * 2.76f * u));
            }
        }
        for (int i = 0; i < b.Length; i++) b[i] *= 0.5f;   // about the jungle recording's level (rms ~0.06): under the shots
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

    /// <summary>A 16-bit PCM .wav's samples, -1..1, its channels averaged to mono (the sound files are written that way).</summary>
    public static float[] Samples(byte[] wav)
    {
        int channels = 1, at = 12;
        while (at + 8 <= wav.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(wav, at, 4);
            int size = BitConverter.ToInt32(wav, at + 4);
            if (id == "fmt ") channels = Math.Max(1, (int)BitConverter.ToInt16(wav, at + 10));
            if (id == "data")
            {
                int frames = Math.Min(size, wav.Length - at - 8) / 2 / channels;
                var o = new float[frames];
                for (int i = 0; i < frames; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++) sum += BitConverter.ToInt16(wav, at + 8 + (i * channels + c) * 2);
                    o[i] = sum / channels / 32768f;
                }
                return o;
            }
            at += 8 + size + (size & 1);
        }
        return Array.Empty<float>();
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
