using System.Globalization;
using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>Loads a level file, spawns the player and treasure, draws world + HUD.</summary>
public sealed partial class GameScene : Scene
{

    readonly string levelFile;
    readonly PhysicsWorld world = new();
    Crumbling? crumbling;
    Dust? dust;
    GameAudio? audio;
    Sky? sky;
    Ambience? ambience;
    AirMotes? motes;
    FoliageRenderer? foliage;
    PostProcess? post;

    /// <summary>The level's painted foliage (for the self-test).</summary>
    public FoliageRenderer? TestFoliage => foliage;
    public PostProcess? TestPost => post;

    /// <summary>The level's ambience, if it has one (for the self-test).</summary>
    public Ambience? TestAmbience => ambience;
    public int TestTreasureTotal => treasureTotal;

    /// <summary>Movement dust (for the self-test).</summary>
    public Dust? TestDust => dust;

    /// <summary>Crumbling ledges and collapse groups (for the self-test).</summary>
    public Crumbling? TestCrumbling => crumbling;

    /// <summary>The city kit's scan colour detail (Bumps.cs): its strength as drawn (0 = off) and how many maps loaded.</summary>
    public float DetailShown => ModelShading.DetailShown;
    public int DetailMaps => Bumps.DetailMaps;
    readonly ThirdPersonCamera camera;

    LevelData level = new();
    Player? player;
    PlayerShooting? shooting;
    Water? water;
    Color skyTop;
    Color horizon;
    int treasureTotal;
    int treasureCollected;
    ShotEffects? effects;   // sparks: shots, kills and the treasure pickup
    float treasureFoundTimer;
    EnemyWaveDirector? director;
    DebugMenu? debugMenu;
    DecorRenderer? decor;
    TerrainRenderer? terrain;
    WorldLighting? lighting;
    float deathTimer;
    bool deathLogged;
    string? loadError;

    // F3 menu: story shortcuts this level offers, and the tagged places you can teleport to.
    readonly List<(string Label, Action Run)> storyShortcuts = new();
    readonly List<(string Tag, List<Collider> Colliders)> places = new();

    // Test play from the level editor: the level as it is in the editor (unsaved changes and all),
    // optionally starting somewhere else, and F4 goes back to the editor.
    readonly LevelData? preloaded;
    readonly Vector3? spawnOverride;
    readonly Func<Scene>? backToEditor;
    readonly bool fromRestart;   // a restart (death, F5) keeps the checkpoint; arriving any other way clears it

    /// <summary>Boxes that aren't solid: drawn, but not part of the physics world.</summary>
    readonly List<Collider> drawOnly = new();
    readonly List<BoxData> dynamicBoxes = new();   // the level's physics props, before they're bodies
    PhysicsProps? props;                             // the props themselves (null: the level has none)

    public GameScene(string levelFile, LevelData? preloaded = null, Vector3? spawnOverride = null, Func<Scene>? backToEditor = null,
                     bool fromRestart = false)
    {
        this.fromRestart = fromRestart;
        this.levelFile = levelFile;
        this.preloaded = preloaded;
        this.spawnOverride = spawnOverride;
        this.backToEditor = backToEditor;
        camera = new ThirdPersonCamera(GameSettings.CameraFov)
        {
            Distance = GameSettings.CameraDistance,
            MinDistance = GameSettings.CameraMinDistance,
            MaxDistance = GameSettings.CameraMaxDistance,
            MinPitch = GameSettings.CameraMinPitch,
            MaxPitch = GameSettings.CameraMaxPitch,
            MouseSensitivity = GameSettings.MouseSensitivity,
            MouseAcceleration = GameSettings.MouseAcceleration,
            MouseAccelerationSpeed = GameSettings.MouseAccelerationSpeed,
            ZoomStep = GameSettings.CameraZoomStep,
            CollisionPadding = GameSettings.CameraCollisionPadding,
            AimDistance = GameSettings.AimCameraDistance,
            ShoulderOffset = GameSettings.AimShoulderOffset,
            AimFov = GameSettings.AimFov,
        };
        if (!fromRestart) StartRecording(levelFile, preloaded, spawnOverride, backToEditor != null);
    }

    /// <summary>
    /// Play starts: record it (Core/Recorder.cs) with everything needed to start the same way again: the level's
    /// contents as they are now (it may be unsaved editor work), where the player starts, and the game speed.
    /// F9 saves the recording; a crash saves it too. Levels after this one load from their files as usual.
    /// </summary>
    static void StartRecording(string levelFile, LevelData? preloaded, Vector3? spawnOverride, bool backToEditor)
    {
        if (!Recorder.Enabled || Recorder.State != Recorder.Mode.Off) return;
        var start = new Dictionary<string, string> { ["level"] = levelFile, ["speed"] = DevTools.SpeedIndex.ToString() };
        try { start["levelJson"] = LevelLoader.RecordingJson(preloaded ?? LevelLoader.Load(levelFile)); } catch (Exception) { }
        if (backToEditor) start["fromEditor"] = "1";
        foreach (var (name, value) in Tunables.Changed()) start["set:" + name] = value;   // tuned numbers play back the same
        if (spawnOverride is Vector3 s) start["spawn"] = FormattableString.Invariant($"{s.X} {s.Y} {s.Z}");
        if (StoryState.Pending is StoryBegin b) start["story"] = b.ToString();   // how the chapter began (intro or a checkpoint)
        Recorder.Start(start, GetScreenWidth(), GetScreenHeight());
    }

    /// <summary>A recording's first scene, set up the way it was when the recording started.</summary>
    public static GameScene FromRecording(Recorder.Header h)
    {
        var s = h.Start;
        if (s.TryGetValue("speed", out var sp) && int.TryParse(sp, out int speed)) DevTools.SpeedIndex = speed;
        foreach (var (key, value) in s.Where(kv => kv.Key.StartsWith("set:"))) Tunables.Set(key[4..], value);
        StoryState.Pending = s.TryGetValue("story", out var sb) ? StoryBegin.Parse(sb) : null;
        LevelData? level = s.TryGetValue("levelJson", out var json) ? LevelLoader.FromJson(json) : null;
        Vector3? spawn = null;
        if (s.TryGetValue("spawn", out var sv))
        {
            var p = sv.Split(' ').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            spawn = new Vector3(p[0], p[1], p[2]);
        }
        // Played from the editor: the pause menu had "Back to the editor" (and F4 worked), so the replay needs one too,
        // or the menu has one item fewer and the recorded key presses land on different items. Here it ends the replay.
        Func<Scene>? back = s.ContainsKey("fromEditor") ? () => { EngineApp.Instance?.Quit(); return new LoadingScene("", "Back to the editor"); } : null;
        return new GameScene(s.GetValueOrDefault("level", GameConfig.Current.StartLevel), level, spawn, back);
    }

    public override Camera3D Camera => (story?.CutsceneCamera != null ? entryCamera : null) ?? story?.CutsceneCamera ?? handoffCamera ?? camera.Camera;
    // A cutscene's end glides from its last frame into the game's view (CutsceneBlendTime) instead of cutting back;
    // its start glides the other way, from the game's view into the first shot (CutsceneEntryTime).
    Camera3D? lastCutscene, handoffCamera, entryFrom, entryCamera;
    float handoffT, entryT;
    bool inCutscene;
    public override bool CoverWhileLoading => true;   // black while the next level loads, then the level fades in (DrawLevelFade)
    StoryDirector? story;
    internal StoryDirector? TestStory => story;

    public override void Load()
    {
        Hud.Clear();
        Surfaces.BeginLoad();   // the textures decode on worker threads while the rest of the level loads
        try
        {
            level = preloaded != null ? LevelLoader.Clone(preloaded) : LevelLoader.Load(levelFile);
        }
        catch (Exception ex)
        {
            loadError = ex.Message;
            level = new LevelData();
        }

        StoryLog.Add($"Loaded \"{level.Name}\" ({levelFile})" + (loadError != null ? " FAILED: " + loadError : ""));

        if (!LightingLooks.Apply(level)) loadError ??= $"no look called \"{level.Look}\" (LightingLooks.cs)";
        LevelLoader.BuildPhysics(level, world, drawOnly, dynamicBoxes);
        if (!fromRestart) StoryState.ClearCheckpoint(levelFile);

        SetUpLook();
        decor =new DecorRenderer(level.TileMap == null ? level.Decor : level.Decor.Concat(level.TileMap.Dressing()).ToList(), horizon);
        terrain = level.TileMap != null ? new TerrainRenderer(level.TileMap) : null;
        DecorRenderer.ShowHelpers = false;
        post = new PostProcess();           // AO, bloom, sun shafts, tone mapping (levels with lighting)
        ambience = Ambience.For(level, world, horizon);
        motes = new AirMotes(world);
        foliage = level.Foliage != null ? new FoliageRenderer(level) : null;

        if (level.WaterLevel is float waterLevel)
        {
            water = Add(new Water(
                waterLevel,
                MathUtil.ParseHexColor(level.WaterDeepColor, Color.DarkBlue),
                MathUtil.ParseHexColor(level.WaterShallowColor, Color.Blue),
                horizon,
                level.WaveScale,
                level.Lighting?.FogStart,
                level.Lighting?.FogEnd));
            camera.MinHeight = waterLevel + 0.4f;
        }

        // a restart at a checkpoint faces the checkpoint's way (StoryTriggers), not the level's spawn way
        float spawnYaw = (spawnOverride == null ? StoryState.CheckpointYawFor(levelFile) : null) ?? level.PlayerSpawnYawDegrees * MathF.PI / 180f;
        Vector3 start = spawnOverride ?? StoryState.CheckpointFor(levelFile) ?? LevelLoader.ToVector3(level.PlayerSpawn);
        player = Add(new Player(world, camera, start, spawnYaw));
        if (water != null) player.KillHeight = water.Level - GameSettings.OverboardDepth;
        props = Add(new PhysicsProps(world, dynamicBoxes, player));   // after the player: it pushes them. Always made: ragdolls live in it too
        player.Physics = props;   // a fall to death leaves his body here as a ragdoll
        camera.Yaw = spawnYaw + MathF.PI; // start behind the player

        // Treasure spawns before the sparks and the gun, so a pickup's sparks start moving the frame it's picked up.
        foreach (var kind in PointKinds.All.Where(k => k.IsTreasure))
            foreach (var t in kind.List(level))
            {
                Add(kind.Spawn(LevelLoader.ToVector3(t), new PointSpawn(player, null, OnTreasureCollected)));
                treasureTotal++;
            }

        var effects = this.effects = Add(new ShotEffects());
        effects.OnShot = (from, to, hit) => foliage?.Shot(from, to, hit);   // shots rustle the bushes they pass through
        shooting = Add(new PlayerShooting(player, camera, world, effects));

        // Placed enemies, pickups (PointKinds), and things that happen when the player touches something.
        foreach (var g in level.Guards.Where(g => !StoryState.Cleared(g.Group)))   // a fight already won (Enemy.Die set <group>_clear) stays won through a restart or Continue
            Add(new Enemy(EnemyTypes.Find(g.Type), world, player, water, effects, default, LevelLoader.ToVector3(g.Position), guard: true, physics: props,
                          levelPerception: level.GuardPerception, group: g.Group, wakeWhen: g.WakeWhen) { DropsAmmo = g.Drops == "ammo" });
        foreach (var kind in PointKinds.All.Where(k => !k.IsTreasure))
            foreach (var a in kind.List(level))
                Add(kind.Spawn(LevelLoader.ToVector3(a), new PointSpawn(player, shooting, OnTreasureCollected)));
        if (fromRestart && StoryState.KitFor(levelFile) is { } kit) shooting.Restore(kit);   // after the GunPickups: one whose gun is back goes
        crumbling =Add(new Crumbling(level, world, drawOnly, player, () => lighting));
        dust = Add(new Dust(player, world));
        audio = Add(new GameAudio(player, world, level, shooting, effects));
        // Pipes, ladders, swing bars and ropes the player can climb or swing on.
        foreach (var c in world.Colliders.Concat(drawOnly))
            if (ClimbFeature.From(c) is { } feature) player.Features.Add(feature);
        var triggers = Add(new StoryTriggers(level, levelFile, player, backToEditor));
        triggers.Fired += t => { if (t.Checkpoint) StoryState.SetKit(levelFile, shooting.Snapshot()); };   // a restart there keeps the guns
        var lookPoints = looks = Add(new LookPoints(level, player, camera));
        Add(new CameraZones(level, player, camera));
        use = Add(new Interactables(level, world, drawOnly, player, lookPoints, () => lighting));
        if (!string.IsNullOrWhiteSpace(level.StartSubtitle)) Hud.SayLines(level.StartSubtitle);

        // Enemy boats (ocean levels only): they need water to sail on and a hull to board.
        if (level.EnemyWaves is { } waves && water != null)
        {
            Collider? boardTarget = world.Colliders.FirstOrDefault(c => c.Tag == waves.BoardTag);
            if (boardTarget != null)
            {
                var fight = director = Add(new EnemyWaveDirector(waves, water, world, player, effects, boardTarget.Bounds));
                if (!string.IsNullOrWhiteSpace(waves.StartTag))
                {
                    triggers.Fired += t => { if (t.Tag == waves.StartTag) fight.Start($"the player reached \"{t.Tag}\""); };
                    fight.OnStarted += () => triggers.MarkDone(waves.StartTag);   // started by time: its zone's line ("boats!") is past
                }
            }
            else
                loadError = $"enemyWaves: no box tagged \"{waves.BoardTag}\" for enemies to board";
        }

        // Story beats once the fighting is over: the RPG boat, then the rescue plane
        // (which shows up as soon as the RPG boat stops, if there is one).
        var waveDirector = director;
        Func<bool> fightOver = () => waveDirector == null || waveDirector.AllBoatsDone;
        RpgAmbush? ambush = rpg = null;
        if (level.RpgAmbush is { } ambushData && water != null)
        {
            var gunner = ambush = rpg = Add(new RpgAmbush(ambushData, fightOver, water, world, player));
            lookPoints.AddBeat(() => gunner.LookTarget);
        }

        if (level.RescuePlane is { } rescue && water != null)
        {
            var rpg = ambush;
            Func<bool> planeTrigger = rpg != null ? () => rpg.HasArrived : fightOver;
            Add(new RescuePlane(rescue, planeTrigger, water));
        }

        // Developer menu (F3): story testing, teleports, debugging. See the *Tab methods below.
        if (ambush != null)
        {
            var rpgAmbush = ambush;
            storyShortcuts.Add(("Skip to the RPG boat", () =>
            {
                waveDirector?.SkipToEnd();
                rpgAmbush.StartNow();
            }));
        }
        foreach (var c in world.Colliders)
        {
            if (c.Owner != null || c.Tag.Length == 0) continue;
            int i = places.FindIndex(p => p.Tag == c.Tag);
            if (i < 0) places.Add((c.Tag, new List<Collider> { c }));
            else places[i].Colliders.Add(c);
        }
        debugTabs = new List<DebugMenu.Tab>
        {
            new("Story", StoryTab),
            new("Teleport", TeleportTab),
            new("Debug", DebugTab),
            new("Level", LevelTab),
            new("Log", LogTab),
        };
        debugMenu = Add(new DebugMenu(debugTabs, () => levelFile));
        story = Add(new StoryDirector(level, levelFile, player, world));   // chapters, cutscenes, barks, hints, the save (Content/story.json)
        story.Effects = effects;   // a cutscene's boom shakes dust down
        story.StartEvent = n => crumbling?.StartEvent(n, default);   // ... and can set off the level's damage ("event")
        foreach (var ev in Crumbling.EventNames.Where(StoryState.Flags.Contains)) crumbling?.Already(ev);   // past it already (a restart, Continue): the damage stays
        triggers.Fired += story.OnZone;

        Input.LockCursor(true);
        showTitleCard = spawnOverride == null && !fromRestart && story.Chapter == null;   // a chapter shows its own card
        camera.BaseFov = GameSettings.CameraFov;
        if (!controlsShown) { controlsShown = true; controlsTimer = 0f; } else controlsTimer = 999f;
        PreloadAssets();
    }

    /// <summary>
    /// The load phase: everything the level will draw goes to the GPU now, not on the first frame that needs it
    /// (that frame took 0.8 s: models, the player's skinned body and the surface textures, all loaded mid-frame).
    /// Drawing-only, so it never changes the simulation: replays and scenarios stay frame-exact.
    /// </summary>
    void PreloadAssets()
    {
        using var timing = RelicEngine.Core.Profiler.Measure("load: level assets (before the first frame)");
        ModelLibrary.Preload(ModelLibrary.UsedBy(level));
        foreach (string character in ModelLibrary.CharacterModels) SkinnedBody.Get(character);   // skinned: their own loader
        if (level.Foliage is { Count: > 0 }) _ = FoliageShading.Shader;
        Surfaces.Preload();
        if (level.Boxes.Any(b => b.Crumbles)) { _ = RubblePool.Shader; Decals.Preload(); _ = Haze.Puff; }   // (a blast's first frame made these)
    }

    // Self-test access (RelicEditor.exe --selftest).
    internal Player? TestPlayer => player;
    internal PlayerShooting? TestShooting => shooting;
    List<DebugMenu.Tab> debugTabs = new();
    /// <summary>Scenarios ("debug Debug: Refill ammo"): the F3 menu's tabs, to press their buttons.</summary>
    internal IReadOnlyList<DebugMenu.Tab> TestMenuTabs => debugTabs;
    internal string LevelFile => levelFile;
    internal int TestEnemies => Entities.OfType<Enemy>().Count();
    internal PhysicsProps? TestProps => props;
    internal int TestKills => director?.Kills ?? 0;
    internal RpgAmbush? TestRpg => rpg;
    internal LookPoints? TestLooks => looks;
    internal Interactables? TestUse => use;
    Interactables? use;
    LookPoints? looks;
    RpgAmbush? rpg;
    internal int TestEnemiesWindingUp => Entities.OfType<Enemy>().Count(e => e.WindingUp);
    internal int TestEnemiesAlert => Entities.OfType<Enemy>().Count(e => e.IsAlert && !e.IsDefeated);
    internal int TestEnemiesDormant => Entities.OfType<Enemy>().Count(e => e.Dormant && !e.IsDefeated);
    internal int TestEnemiesSearching => Entities.OfType<Enemy>().Count(e => e.Alertness == GuardAlert.Searching && !e.IsDefeated);
    internal float TestGuardFromHome => Entities.OfType<Enemy>().Where(e => !e.IsDefeated).Select(e => e.FromHome).DefaultIfEmpty(0f).Max();
    internal int TestBarks => EventLog.Last(5000).Count(e => e.Kind == "bark");
    internal int TestEnemiesRepositioning => Entities.OfType<Enemy>().Count(e => e.Repositioning && !e.IsDefeated);
    internal float TestEnemyHealthMax => Entities.OfType<Enemy>().Where(e => !e.IsDefeated).Select(e => e.HealthLeft).DefaultIfEmpty(0f).Max();
    internal float TestEnemyHealthMin => Entities.OfType<Enemy>().Where(e => !e.IsDefeated).Select(e => e.HealthLeft).DefaultIfEmpty(0f).Min();
    internal int TestEnemiesDown => Entities.OfType<Enemy>().Count(e => e.IsDown);
    internal int TestEnemiesBusy => Entities.OfType<Enemy>().Count(e => e.Busy);
    /// <summary>Scenarios: how many enemies the full skeleton drew last frame, and how many of them followed physics.</summary>
    internal int TestEnemiesFull => Entities.OfType<Enemy>().Count(e => e.FullClip != null);
    internal string TestEnemyWorstJoint => Entities.OfType<Enemy>().Select(e => e.FullMaxAt).Where(s => s != "").DefaultIfEmpty("").First();
    internal float TestEnemyFullOffset => Entities.OfType<Enemy>().Select(e => e.FullOffset).DefaultIfEmpty(0f).Max();
    internal int TestEnemiesFullPosed => Entities.OfType<Enemy>().Count(e => e.FullClip == "posed");
    internal float TestEnemyElbowFlare => Entities.OfType<Enemy>().Select(e => e.ElbowFlare).DefaultIfEmpty(0f).Max();
    internal string? LoadError => loadError;
    internal ThirdPersonCamera TestCamera => camera;
    internal PhysicsWorld TestWorld => world;
    internal LevelData TestLevel => level;

    /// <summary>Scenario scripts: hold the camera at this yaw and pitch (radians) and distance instead of swinging behind the player.</summary>
    internal (float Yaw, float Pitch, float Distance)? ScriptCamera;
    internal Func<Vector3>? ScriptFocus;   // scenarios ("camera ... gun"): what the held camera looks at, else the player

    /// <summary>Background screenshots: turn the camera round the player.</summary>
    /// <summary>Testing: point the camera so "forward" (W) is this way.</summary>
    public void TestCameraFace(Vector3 dir)
    {
        camera.Yaw = MathF.Atan2(-dir.X, -dir.Z);
    }

    internal void ShotTurn(float radians, float pitch)
    {
        camera.Yaw += radians;
        camera.Pitch = pitch;
    }

    /// <summary>Screenshots: stand the player here, the camera looking along yaw (degrees, 0 = north).</summary>
    internal void ShotAt(Vector3 feet, float yawDegrees, float pitch)
    {
        player?.TeleportTo(feet);
        camera.Yaw = yawDegrees * MathF.PI / 180f + MathF.PI;
        camera.Pitch = pitch;
        ambience?.SendFlock();
    }

    /// <summary>Sky, sun, fog and grade from the level's data (at load, and again when SetLook changes it).</summary>
    void SetUpLook()
    {
        ClearColor = horizon = MathUtil.ParseHexColor(level.SkyColor, Color.SkyBlue);
        skyTop = MathUtil.ParseHexColor(level.SkyTopColor, horizon);
        var sunDir = level.Lighting?.SunDirection is { Length: 3 } sd ? new Vector3(sd[0], sd[1], sd[2]) : GameSettings.SunDirection;
        sky?.Unload();
        sky = new Sky(horizon, skyTop, sunDir, MathUtil.ParseHexColor(level.Lighting?.SunColor, new Color((byte)255, (byte)242, (byte)216, (byte)255)), clouds: 0.55f);
        lighting?.Unload();
        lighting = level.Lighting is { } lightingData ? new WorldLighting(lightingData, horizon) : null;
        if (level.Lighting != null) LightEngine.Configure(level);   // shadows, sky bounce, placed lights
        ModelShading.Configure(level.Lighting, horizon); // Blender models share the level's lighting
        water?.SetLook(MathUtil.ParseHexColor(level.WaterDeepColor, Color.DarkBlue), MathUtil.ParseHexColor(level.WaterShallowColor, Color.Blue),
                       horizon, level.Lighting?.FogStart, level.Lighting?.FogEnd);
    }

    /// <summary>A new chapter's lighting mid-level (LightingLooks: "Jungle", "Desert"...). False if there's no such look.</summary>
    internal bool SetLook(string name)
    {
        string? was = level.Look;
        level.Look = name;
        if (!LightingLooks.Apply(level)) { level.Look = was; return false; }
        SetUpLook();
        StoryLog.Add($"Look: {name}");
        return true;
    }

    /// <summary>The living background changes mid-level ("jungle", "sea", or null for none), like the look.</summary>
    internal void SetAmbience(string? name)
    {
        ambience?.Unload();
        level.Ambience = name;
        ambience = Ambience.For(level, world, horizon);
        StoryLog.Add($"Ambience: {name ?? "none"}");
    }

    void Restart()
    {
        var (file, data, spawn, back) = (levelFile, preloaded, spawnOverride, backToEditor);
        EngineApp.Instance?.ChangeScene(() => new GameScene(file, data, spawn, back, fromRestart: true));
    }

    /// <summary>Treasure found, at this spot: make it a moment (sparkle, a quick zoom, a held beat), then the toast.</summary>
    void OnTreasureCollected(Vector3 at)
    {
        treasureCollected++;
        EventLog.Add("Treasure", "picked up", $"{treasureCollected} of {treasureTotal}");
        effects?.Burst(at, Vector3.UnitY, GameSettings.PickupSparks, new Color((byte)255, (byte)210, (byte)90, (byte)255));
        camera.BaseFov -= GameSettings.PickupZoom;   // UpdatePolish eases it back to normal
        Juice.Pickup();
        treasureFoundTimer = GameSettings.TreasureFoundMessageTime;
        treasureToast = GameSettings.TreasureFoundMessageTime + 1f;
    }

    public override void Update(float dt)
    {
        if (LiveReload.Poll(out var changedModels))
        {
            // The live window: something changed on disk (or in the code). Reload the level round the player.
            var (file, at, back) = (levelFile, player?.Position ?? spawnOverride, backToEditor);
            EngineApp.Instance?.ChangeScene(() => { ModelLibrary.Forget(changedModels); return new GameScene(file, null, at, back, fromRestart: true); });
            return;
        }
        treasureFoundTimer -= dt;
        Hud.Update(dt);
        ambience?.Update(paused ? 0f : dt, Camera.Position);
        AirMotes.Outdoors = DevTools.DustHaze ? Math.Clamp((crumbling?.DustHaze ?? 0f) * GameSettings.DustHaze, 0f, 1f) : 0f;
        motes?.Update(paused ? 0f : dt, Camera.Position);
        SimulateFoliage(paused ? 0f : dt);

        if (player != null && player.IsDead)
        {
            if (!deathLogged) StoryLog.Add("Player died (restarting the level)");
            deathLogged = true;
            deathTimer += dt;
            // a press skips the wait (the fall's linger too) once the death has read: retrying a hard fight stays quick
            bool skip = deathTimer > GameSettings.DeathSkipAfter && !paused
                        && (Input.IsPressed(GameActions.Confirm) || Input.IsPressed(GameActions.Fire));
            if (skip) EventLog.Add("Player", "death skipped", deathTimer.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            if (skip || deathTimer > GameSettings.DeathRestartTime + player.DeathLinger)
                Restart();
        }

        // Read the click now but capture the mouse after entities update,
        // so the click that captures the mouse doesn't also fire a shot.
        // F9: save a replay of this session so far (to send with a bug report).
        if (Input.KeyPressed(KeyboardKey.F9) && Recorder.State == Recorder.Mode.Recording && Recorder.Save("F9") is string saved)
        {
            Hud.Say("Replay saved: " + Path.GetFileName(saved), 4f);
            Console.WriteLine("Replay saved: " + saved);
        }
        UpdatePolish(RelicEngine.Core.Clock.Delta);
        if (Hud.NoteOpen)
        {   // reading a found note (Interactables): the game holds still until it's put down (Esc closes it, not the pause menu)
            if (Input.IsPressed(GameActions.Interact) || Input.IsPressed(GameActions.Confirm) || Input.IsPressed(GameActions.ReleaseMouse)) Hud.CloseNote();
            if (EngineApp.Instance is { } na) na.TimeScale = 0f;
            return;
        }
        bool clicked = Input.MouseButtonPressed(MouseButton.Left);
        bool clickToLock = !Input.CursorLocked && clicked && !(debugMenu?.IsOpen ?? false) && !paused;
        // Esc: the pause menu (or back out of it). Losing the window pauses too.
        if (Input.IsPressed(GameActions.ReleaseMouse) && !(debugMenu?.IsOpen ?? false) && !(player?.IsDead ?? false)) SetPaused(!paused);
        if (!paused && !Input.WindowFocused && Input.CursorLocked) SetPaused(true);
        if (paused)
        {
            UpdatePauseMenu();
            if (EngineApp.Instance is { } pa) pa.TimeScale = 0f;
            return;
        }
        if (Input.IsPressed(GameActions.ToggleDebug)) DevTools.ShowInfo = !DevTools.ShowInfo;
        if (Input.IsPressed(GameActions.ToggleColliders)) DevTools.ShowColliders = !DevTools.ShowColliders;
        // Juice: hit-stop freezes the game for a moment (on real time, so the freeze can end).
        Juice.Update(RelicEngine.Core.Clock.Delta);
        if (EngineApp.Instance is { } app) app.TimeScale = DevTools.Speeds[DevTools.SpeedIndex].Scale * Juice.TimeScale;
        HideEntityUi = DevTools.HideHud;
        if (Input.IsPressed(GameActions.ReloadLevel))
            Restart();
        if (backToEditor != null && Input.IsPressed(GameActions.BackToEditor))
            EngineApp.Instance?.ChangeScene(backToEditor);
        var order = GameConfig.Current.Levels;
        if (Input.IsPressed(GameActions.NextLevel) && order.Count > 0)
        {
            int index = order.IndexOf(levelFile);
            string next = order[(index + 1) % order.Count];
            EngineApp.Instance?.ChangeScene(() => new GameScene(next, backToEditor: backToEditor));
        }

        camera.AimOnTarget = shooting?.TargetUnderCrosshair == true; camera.AimFriction = GameSettings.AimFriction;   // (last frame's crosshair)
        camera.RecoilReturnDelay = GameSettings.RecoilReturnDelay; camera.RecoilReturnShare = GameSettings.RecoilReturnShare; camera.RecoilReturnRate = GameSettings.RecoilReturnRate;
        camera.HandleInput();
        if (Input.IsPressed(GameActions.SwapShoulder)) camera.ShoulderSide = -camera.ShoulderSide;
        if (Input.IsPressed(GameActions.ShoulderLeft)) camera.ShoulderSide = -1f;
        if (Input.IsPressed(GameActions.ShoulderRight)) camera.ShoulderSide = 1f;
        base.Update(dt);

        if (clickToLock) Input.LockCursor(true);
    }

    public override void Draw(float alpha)
    {
        // Follow the *interpolated* position so the camera is smooth at any frame rate.
        if (player != null)
        {
            Vector3 body = player.RenderPosition(alpha);
            // A jump doesn't lift the view (the whole screen bobbed 1.15 m with every hop): it holds the take-off height,
            // following only below it; landing higher or grabbing a ledge ends the jump and the view eases up.
            if (player.JumpTakeoffY is float jumpFloor && body.Y > jumpFloor) body.Y = jumpFloor;
            Vector3 focus = ScriptFocus?.Invoke() ?? body + new Vector3(0f, GameSettings.CameraFocusHeight, 0f);
            // Uncharted-style camera: trails a little, pans with you when the mouse is left alone, pulls back when you sprint.
            camera.CollisionEaseOut = GameSettings.CameraCollisionEaseOut; camera.CollisionInSpeed = GameSettings.CameraCollisionInSpeed;
            camera.FollowSharpness = GameSettings.CameraFollowSharpness;
            camera.FollowSharpnessUp = GameSettings.CameraFollowSharpnessUp;
            camera.ExtraDistance = player.Sprinting ? GameSettings.CameraSprintPullBack : 0f;
            bool indoorsStill = player.Indoors > 0.5f && player.State is PlayerState.Grounded or PlayerState.Airborne or PlayerState.Vaulting;
            if (ScriptCamera is var (holdYaw, holdPitch, holdDistance))
            {
                camera.ScriptMoved |= holdYaw != camera.Yaw || holdPitch != camera.Pitch || holdDistance != camera.Distance;
                camera.Yaw = holdYaw; camera.Pitch = holdPitch; camera.Distance = holdDistance;
            }
            // (Not while pushing along a wall: input is by the view, so the view panning after a slide along a wall turned a
            // held diagonal into the next wall, and he ground along it at a crawl.)
            // Indoors (the flat, stairwells: Player.Indoors) the view never moves on its own, only with the mouse: the soft
            // follow, the wall turn and the lead all steered it round the tight rooms and the user had to fight it back.
            // Walls there only pull it in (distance), never turn it.
            // The RPG helicopter rising into the window (Crumbling.Helicopter.cs): the view turns to it while it comes and fires
            // (his controls are off for that; the camera's yaw is play, so it's the same every run).
            else if (crumbling?.HeliLook is Vector3 heliAt) camera.SteerToward(focus, heliAt, RelicEngine.Core.Clock.Delta, 3f);
            else if (indoorsStill) { }
            else if (player.State is PlayerState.Grounded or PlayerState.Airborne && !DevTools.MenuOpen && player.SinceWall > 0.4f)
                camera.SoftFollow(player.Velocity, GameSettings.CameraFollowTurn, GameSettings.CameraAutoTurnDelay,
                                  GameSettings.CameraRestPitch, GameSettings.CameraPitchSettle, RelicEngine.Core.Clock.Delta);
            else if (player.State == PlayerState.Hanging && !DevTools.MenuOpen)
                // Hanging: square up behind you, facing the wall, so "up" on the stick reads as up the wall (never against the mouse);
                // turned toward an outside corner with a hold round it, so that hold is in view (Player.HangView).
                camera.AutoTurn(player.HangView * 7f, GameSettings.CameraClimbTurn, GameSettings.CameraAutoTurnDelay, RelicEngine.Core.Clock.Delta);
            bool climbing = ScriptFocus == null && (player.State is PlayerState.Hanging or PlayerState.ClimbingUp or PlayerState.OnPole || player.Leaping);   // (a scenario's close-up: no climbing lift)
            camera.ClimbLift(climbing ? GameSettings.CameraClimbLift : 0f, GameSettings.CameraClimbLiftSharpness, RelicEngine.Core.Clock.Delta);
            // Lead the view the way you're running (not while hanging or climbing: there the wall is the subject).
            Vector3 leadVel = player.State is PlayerState.Grounded or PlayerState.Airborne or PlayerState.Vaulting && !player.Leaping && !indoorsStill ? player.Velocity : Vector3.Zero;
            camera.LookAhead(leadVel, GameSettings.CameraLookAhead, GameSettings.CameraLookAheadMax, GameSettings.CameraLookAheadSharpness, RelicEngine.Core.Clock.Delta);
            // The aim view's numbers follow the settings live (a scenario's or sweep's "set" took no effect before).
            // (Scaled by the held gun's own aim view: the rifle aims tighter and slower than the pistol; Weapons.cs.)
            var aimGun = shooting?.CurrentWeapon;
            camera.AimDistance = GameSettings.AimCameraDistance * (aimGun?.AimDistanceScale ?? 1f); camera.ShoulderOffset = GameSettings.AimShoulderOffset; camera.AimFov = GameSettings.AimFov * (aimGun?.AimFovScale ?? 1f);
            camera.AimSensitivity = GameSettings.AimLookSensitivity * (aimGun?.AimLookScale ?? 1f); camera.MouseSensitivity = GameSettings.MouseSensitivity; camera.InvertY = GameSettings.InvertLookY; camera.FollowShoulder = GameSettings.CameraFollowShoulder; camera.ShoulderSwapFrequency = GameSettings.ShoulderSwapFrequency;
            camera.CoverDistance = GameSettings.CoverCameraDistance; camera.CoverHeight = GameSettings.CoverCameraHeight; camera.CoverPitch = GameSettings.CoverCameraPitch;
            camera.CoverShoulder = GameSettings.CoverCameraShoulder; camera.CoverFov = GameSettings.CoverFov;
            camera.ClimbFov = GameSettings.ClimbFov; camera.ClimbExtraDistance = GameSettings.ClimbCameraExtraDistance;
            camera.CoverTarget = player.InCover && !player.IsAiming ? 1f : 0f;
            camera.ClimbTarget = climbing && !player.IsAiming ? 1f : 0f;
            camera.WallTurn = ScriptCamera == null && player.State is PlayerState.Grounded or PlayerState.Airborne && !DevTools.MenuOpen && !indoorsStill;
            camera.PlayerVelocity = player.Velocity; camera.LeanMost = GameSettings.CameraCloseLean; camera.RiseMost = GameSettings.CameraCloseRise;
            camera.WallTurnDelay = GameSettings.CameraWallTurnDelay; camera.WallTurnRate = GameSettings.CameraWallTurnRate; camera.WallTurnAhead = GameSettings.CameraWallTurnAhead; camera.DoorAhead = GameSettings.CameraDoorAhead; camera.LeanMoving = GameSettings.CameraLeanMoving;
            if (ScriptCamera == null && (player.Doomed || player.DeathLinger > 0f))
            {
                // A fall to death: the view drifts slowly out ahead of him and tilts down onto him, and stays (no input steers it).
                float k = MathUtil.Damp(GameSettings.FallDeathCameraRate, RelicEngine.Core.Clock.Delta);
                camera.Yaw = MathUtil.LerpAngle(camera.Yaw, player.FallYaw, k);
                camera.Pitch = MathUtil.Lerp(camera.Pitch, GameSettings.FallDeathCameraPitch, k);
                camera.Distance = MathUtil.Lerp(camera.Distance, GameSettings.FallDeathCameraDistance, k);
                camera.WallTurn = false;
            }
            else if (ScriptCamera == null && player.IsDead)
            {
                // Any other death (shot down): a slow push-in, tipping down onto him. Yaw stays the mouse's on purpose.
                float k = MathUtil.Damp(GameSettings.DeathCameraRate, RelicEngine.Core.Clock.Delta);
                camera.Pitch = MathUtil.Lerp(camera.Pitch, GameSettings.DeathCameraPitch, k);
                camera.Distance = MathUtil.Lerp(camera.Distance, GameSettings.DeathCameraDistance, k);
                camera.ZoneTarget = 0f;   // (inside a camera zone its distance would win over the push-in)
                camera.WallTurn = false;
            }
            camera.HeadAt = player.DrawnBody?.HeadTop;   // (as last drawn: a frame behind, as near as the view can know it)
            camera.Follow(focus, world, RelicEngine.Core.Clock.Delta);
            MeasureCloseView(player.RenderPosition(alpha));
            MeasureLensBlockers(player.RenderPosition(alpha));
            Vector3 f = camera.Forward;
            Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
            camera.Offset(Juice.ShakeOffset(right, Vector3.Cross(right, f)));
        }
        HandoffFromCutscene();
        if (DrawWorld) base.Draw(alpha);
    }

    /// <summary>After a cutscene, the view eases from its last frame to the game's (position, look and FOV) over
    /// CutsceneBlendTime. Only the picture blends: camera.Camera, which play and the close-view checks read, stays true.
    /// A last frame far away or behind a wall still cuts (a straight glide would fly through the level).</summary>
    void HandoffFromCutscene()
    {
        if (story?.CutsceneCamera is Camera3D cut)
        {
            if (!inCutscene)
            {
                // the first shot's frame: glide in from what was on screen (the game's view, or a handoff still under way)
                inCutscene = true; entryT = 0f;
                entryFrom = GlideClear(handoffCamera ?? camera.Camera, cut) ? handoffCamera ?? camera.Camera : null;
            }
            lastCutscene = cut; handoffT = 0f; handoffCamera = null;
            entryCamera = null;
            if (entryFrom is not Camera3D a) return;
            entryT += RelicEngine.Core.Clock.Delta;
            float e = GameSettings.CutsceneEntryTime > 0f ? Math.Clamp(entryT / GameSettings.CutsceneEntryTime, 0f, 1f) : 1f;
            if (e >= 1f) { entryFrom = null; return; }
            float k = e * e * (3f - 2f * e);
            entryCamera = new Camera3D(Vector3.Lerp(a.Position, cut.Position, k), Vector3.Lerp(a.Target, cut.Target, k),
                                       Vector3.UnitY, MathUtil.Lerp(a.FovY, cut.FovY, k), CameraProjection.Perspective);
            return;
        }
        inCutscene = false; entryFrom = null; entryCamera = null;
        if (lastCutscene is not Camera3D from) return;
        Camera3D to = camera.Camera;
        if (handoffT == 0f && !GlideClear(from, to)) { lastCutscene = null; return; }
        handoffT += RelicEngine.Core.Clock.Delta;
        float t = GameSettings.CutsceneBlendTime > 0f ? Math.Clamp(handoffT / GameSettings.CutsceneBlendTime, 0f, 1f) : 1f;
        if (t >= 1f) { lastCutscene = null; handoffCamera = null; return; }
        float u = t * t * (3f - 2f * t);
        handoffCamera = new Camera3D(Vector3.Lerp(from.Position, to.Position, u), Vector3.Lerp(from.Target, to.Target, u),
                                     Vector3.UnitY, MathUtil.Lerp(from.FovY, to.FovY, u), CameraProjection.Perspective);
    }
    /// <summary>A glide between these two views stays in the level: not too far, no wall between (else it cuts).</summary>
    bool GlideClear(Camera3D from, Camera3D to)
    {
        Vector3 gap = to.Position - from.Position;
        float len = gap.Length();
        return len <= GameSettings.CutsceneBlendMaxDistance
            && !(len > 0.05f && world.Raycast(from.Position, gap / len, len, out _, out _, c => c.BlocksCamera));
    }
    /// <summary>Scenarios: how far the picture's eye is from the game's own view (0 once a cutscene's handoff is done).</summary>
    internal float HandoffGap => Vector3.Distance(Camera.Position, camera.Camera.Position);
    /// <summary>Scenarios: how far the picture's eye is from the cutscene's own shot (0 once its glide in is done, or none plays).</summary>
    internal float EntryGap => story?.CutsceneCamera is Camera3D c ? Vector3.Distance(Camera.Position, c.Position) : 0f;

    // The view forced in close (a wall holding it in): how much the parts of him nearest it dissolve, and the checks the
    // scenarios read.
    float bodyFade;                  // the most any part of him dissolves now (ModelShading.SetBodyFade; 0 = not at all)
    float bodyCover, bodyCoverMax;   // scenarios: the share of the frame his (undissolved) body covers now, and the most it ever has
    float bodyVisible, bodyVisibleMin = 1f;   // scenarios: the share of him in the frame and seen (in sight, not dissolved), and the least it ever was
    float headVisible = 1f, headVisibleMin = 1f;   // scenarios: the same for his head alone (recognisable: a back with no head isn't him)
    int viewBlockedFrames;           // scenarios: frames a wall stood between his head and the view (should stay 0)
    Vector3? measuredFeet;           // where he was when last measured

    /// <summary>How much the part of him at this point dissolves (the shader's own sum: near the view, and in its middle).</summary>
    float FadeAt(Vector3 point)
    {
        static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / MathF.Max(b - a, 1e-4f), 0f, 1f); return t * t * (3f - 2f * t); }
        Vector3 to = point - camera.Camera.Position;
        float dist = MathF.Max(to.Length(), 1e-3f);
        return bodyFade * (1f - Smooth(GameSettings.CameraBodyFadeGone, GameSettings.CameraBodyFadeWhole, dist))
                        * Smooth(0.82f, 0.97f, Vector3.Dot(to / dist, camera.ViewForward));
    }

    void MeasureCloseView(Vector3 feet)
    {
        Vector3 eye = camera.Camera.Position;
        // Only a wall forcing it in (a close shot a script asked for keeps him whole), and never all of him gone.
        bodyFade = ScriptCamera == null && GameSettings.CameraBodyFadeWhole > GameSettings.CameraBodyFadeGone
            ? GameSettings.CameraBodyFadeMost * Math.Clamp(camera.PulledIn / 0.5f, 0f, 1f) : 0f;

        // His real pose as last drawn (limb capsules) where there is one: an upright cylinder missed him tumbling out of view.
        int limbs = player.DrawnBody?.Limbs(limbBuf) ?? 0;
        if (limbs > 0)
        {
            bodyCover = LimbsCovered(camera.Camera, limbBuf.AsSpan(0, limbs), FadeAt);
            bodyVisible = LimbsSeen(camera.Camera, limbBuf.AsSpan(0, limbs));
            headVisible = LimbsSeen(camera.Camera, limbBuf.AsSpan(limbs - 1, 1));   // (Limbs puts the head last)
        }
        else
        {
            bodyCover = FrameCovered(camera.Camera, feet, GameSettings.PlayerRadius, GameSettings.PlayerHeight, FadeAt);
            bodyVisible = BodySeen(camera.Camera, feet);
        }
        // (a teleport, a scenario's "at": the view is still where he was; real moves never go 1 m in a frame)
        bool jumped = measuredFeet is Vector3 was && Vector3.DistanceSquared(was, feet) > 1f;
        measuredFeet = feet;
        if (camera.SinceCut > 0.3f && ScriptCamera == null && !jumped)   // (a script's held shot, or the moment after a cut, isn't the game's camera)
        {
            Vector3 head = feet + new Vector3(0f, 1.5f, 0f), toEye = eye - head;
            float len = toEye.Length();
            if (len > 0.05f && world.Raycast(head, toEye / len, len, out _, out _, c => c.BlocksCamera)) viewBlockedFrames++;
            bodyCoverMax = MathF.Max(bodyCoverMax, bodyCover);
            bodyVisibleMin = MathF.Min(bodyVisibleMin, bodyVisible);
            headVisibleMin = MathF.Min(headVisibleMin, headVisible);
        }
    }

    /// <summary>The share of him the player can see: 35 points over his silhouette (7 up his height, 5 across him as the
    /// view sees him), each counted if it's in the picture and no wall hides it, less however much it's dissolved.</summary>
    float BodySeen(Camera3D view, Vector3 feet)
    {
        Vector3 f = Vector3.Normalize(view.Target - view.Position);
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)), u = Vector3.Cross(r, f);
        float tanY = MathF.Tan(view.FovY * MathF.PI / 360f);
        float tanX = tanY * (GetRenderHeight() > 0 ? (float)GetRenderWidth() / GetRenderHeight() : 16f / 9f);
        Vector3 across = Vector3.Normalize(new Vector3(r.X, 0f, r.Z));
        float seen = 0f;
        for (int i = 0; i < 7; i++)
            for (int j = 0; j < 5; j++)
            {
                Vector3 p = feet + new Vector3(0f, 0.15f + i * 0.25f, 0f) + across * ((j - 2) * 0.09f);
                Vector3 to = p - view.Position;
                float depth = Vector3.Dot(to, f);
                if (depth < 0.05f || MathF.Abs(Vector3.Dot(to, r)) > depth * tanX || MathF.Abs(Vector3.Dot(to, u)) > depth * tanY) continue;
                float len = to.Length();
                if (world.Raycast(view.Position, to / len, MathF.Max(len - 0.05f, 0f), out _, out _, c => c.BlocksCamera)) continue;
                seen += 1f - FadeAt(p);
            }
        return seen / 35f;
    }

    readonly (Vector3 A, Vector3 B, float R)[] limbBuf = new (Vector3, Vector3, float)[64];

    /// <summary>BodySeen on his posed limbs: three points along each, weighted by its length, each counted if it's in
    /// the picture and no wall hides it, less however much it's dissolved.</summary>
    float LimbsSeen(Camera3D view, ReadOnlySpan<(Vector3 A, Vector3 B, float R)> limbs)
    {
        Vector3 f = Vector3.Normalize(view.Target - view.Position);
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)), u = Vector3.Cross(r, f);
        float tanY = MathF.Tan(view.FovY * MathF.PI / 360f);
        float tanX = tanY * (GetRenderHeight() > 0 ? (float)GetRenderWidth() / GetRenderHeight() : 16f / 9f);
        float seen = 0f, all = 0f;
        foreach (var l in limbs)
        {
            float w = Vector3.Distance(l.A, l.B) + l.R;   // (its length, and a little for its thickness)
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = Vector3.Lerp(l.A, l.B, (k + 0.5f) / 3f);
                all += w;
                Vector3 to = p - view.Position;
                float depth = Vector3.Dot(to, f);
                if (depth < 0.05f || MathF.Abs(Vector3.Dot(to, r)) > depth * tanX || MathF.Abs(Vector3.Dot(to, u)) > depth * tanY) continue;
                float len = to.Length();
                if (world.Raycast(view.Position, to / len, MathF.Max(len - 0.05f, 0f), out _, out _, c => c.BlocksCamera)) continue;
                seen += w * (1f - FadeAt(p));
            }
        }
        return all > 0f ? seen / all : 0f;
    }

    /// <summary>FrameCovered on his posed limbs: the share of a 64 x 36 grid of view rays passing within a limb's radius of
    /// it, each less however much `fade` dissolves him there.</summary>
    internal static float LimbsCovered(Camera3D view, ReadOnlySpan<(Vector3 A, Vector3 B, float R)> limbs, Func<Vector3, float>? fade = null)
    {
        Vector3 f = Vector3.Normalize(view.Target - view.Position);
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)), u = Vector3.Cross(r, f);
        float tanY = MathF.Tan(view.FovY * MathF.PI / 360f);
        float aspect = GetRenderHeight() > 0 ? (float)GetRenderWidth() / GetRenderHeight() : 16f / 9f;
        const int W = 64, H = 36;
        float hits = 0f;
        Vector3 o = view.Position;
        for (int j = 0; j < H; j++)
            for (int i = 0; i < W; i++)
            {
                Vector3 d = Vector3.Normalize(f + r * (((i + 0.5f) / W * 2f - 1f) * tanY * aspect) + u * ((1f - (j + 0.5f) / H * 2f) * tanY));
                float best = float.MaxValue; Vector3 at = default;
                foreach (var l in limbs)
                {
                    // closest approach between the ray (o + d t, t >= 0) and the limb (A + e s, 0..1)
                    Vector3 e = l.B - l.A, w0 = o - l.A;
                    float b = Vector3.Dot(d, e), c = Vector3.Dot(e, e), dd = Vector3.Dot(d, w0), ee = Vector3.Dot(e, w0);
                    float den = c - b * b;
                    float s = den > 1e-8f ? Math.Clamp((ee - b * dd) / den, 0f, 1f) : 0f;
                    float t = MathF.Max(Vector3.Dot(d, l.A + e * s - o), 0f);
                    if (c > 1e-8f) s = Math.Clamp(Vector3.Dot(o + d * t - l.A, e) / c, 0f, 1f);
                    Vector3 q = l.A + e * s, p = o + d * t;
                    float gap = Vector3.Distance(p, q) - l.R;
                    if (gap < 0f && t > 0.01f && t < best) { best = t; at = p; }
                }
                if (best < float.MaxValue) hits += 1f - (fade?.Invoke(at) ?? 0f);
            }
        return hits / (W * H);
    }
    /// <summary>The share of the picture an upright cylinder (his body: feet, radius, height) covers, by a 64 x 36 grid of
    /// view rays, each less however much `fade` dissolves him at that distance. (A cylinder is a little fatter than the
    /// body, so this is an upper bound; walls in front aren't counted.)</summary>
    internal static float FrameCovered(Camera3D view, Vector3 feet, float radius, float height, Func<Vector3, float>? fade = null)
    {
        Vector3 f = Vector3.Normalize(view.Target - view.Position);
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)), u = Vector3.Cross(r, f);
        float tanY = MathF.Tan(view.FovY * MathF.PI / 360f);
        float aspect = GetRenderHeight() > 0 ? (float)GetRenderWidth() / GetRenderHeight() : 16f / 9f;
        const int W = 64, H = 36;
        float hits = 0f;
        Vector2 o = new(view.Position.X - feet.X, view.Position.Z - feet.Z);
        for (int j = 0; j < H; j++)
            for (int i = 0; i < W; i++)
            {
                Vector3 d = f + r * (((i + 0.5f) / W * 2f - 1f) * tanY * aspect) + u * ((1f - (j + 0.5f) / H * 2f) * tanY);
                // Where the ray is within `radius` of his axis (flat), then whether it's between his feet and his height there.
                Vector2 dh = new(d.X, d.Z);
                float a = Vector2.Dot(dh, dh), b = Vector2.Dot(o, dh), c = Vector2.Dot(o, o) - radius * radius;
                float t0, t1;
                if (a < 1e-8f) { if (c > 0f) continue; t0 = 0f; t1 = 1e4f; }
                else
                {
                    float disc = b * b - a * c;
                    if (disc < 0f) continue;
                    float s = MathF.Sqrt(disc);
                    t0 = (-b - s) / a; t1 = (-b + s) / a;
                }
                t0 = MathF.Max(t0, 0.01f);   // (in front of the view only)
                if (t1 < t0) continue;
                float y0 = view.Position.Y + d.Y * t0 - feet.Y, y1 = view.Position.Y + d.Y * t1 - feet.Y;
                if (MathF.Max(y0, y1) >= 0f && MathF.Min(y0, y1) <= height) hits += 1f - (fade?.Invoke(view.Position + d * t0) ?? 0f);
            }
        return hits / (W * H);
    }

    /// <summary>
    /// Fingerprints for the recordings' state checks (Core/Recorder.cs): the player, everything else that moves on
    /// its own (enemies, and how many things there are), the event log, and the camera (movement is camera-relative).
    /// </summary>
    public override void StateHash(Span<uint> parts)
    {
        static uint F(uint h, float v) => (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 16777619u;
        static uint I(uint h, long v) => F(F(h, (int)v), (int)(v >> 32));
        const uint Basis = 2166136261u;
        uint p = Basis;
        if (player != null)
        {
            p = F(F(F(p, player.Position.X), player.Position.Y), player.Position.Z);
            p = F(F(F(p, player.Velocity.X), player.Velocity.Y), player.Velocity.Z);
            p = F(F(p, player.Facing.X), player.Facing.Z);
            p = I(I(p, (int)player.State), BitConverter.SingleToInt32Bits(player.Health));
        }
        uint o = I(Basis, Entities.Count);
        foreach (var e in Entities)
            if (e is Enemy en) o = I(F(F(F(o, en.Position.X), en.Position.Y), en.Position.Z), (int)en.State);
            else if (e is PhysicsProps pp) o = pp.Hash(o);
        parts[0] = p;
        parts[1] = o;
        parts[2] = I(Basis, EventLog.Total - Recorder.EventBase);
        parts[3] = F(F(F(Basis, camera.Yaw), camera.Pitch), camera.Distance);
    }

    public override string[] StateHashNames => new[] { "player", "others (enemies, how many things)", "event log", "camera" };

    /// <summary>Learning bots (Editor/GymSession.cs) turn this off: the camera still follows (movement is camera-relative),
    /// but nothing is drawn, so they run many times faster. Recordings still replay exactly with drawing on.</summary>
    internal static bool DrawWorld = true;

    public override void Unload()
    {
        water?.Unload();
        audio?.Unload();
        sky?.Unload();
        lighting?.Unload();
        ambience?.Unload();
        post?.Unload();
        base.Unload();
    }

    protected override void DrawBackground()
    {
        // Sky: colour by view height, the sun, drifting clouds (Game/Sky.cs). The flat gradient if it isn't made yet.
        if (sky != null) sky.Draw(Camera, Rlgl.GetFramebufferWidth(), Rlgl.GetFramebufferHeight());
        else DrawRectangleGradientV(0, 0, GetScreenWidth(), GetScreenHeight(), skyTop, horizon);
    }

    /// <summary>How far away things are still drawn (past the fog there's nothing to see).</summary>
    float DrawDistance => lighting != null ? lighting.FogEnd + 15f : 2000f;

    protected override void DrawWorld3D(float alpha)
    {
        // Sun, shade and fog for everything solid (the level, characters, effects) until the transparent pass.
        Surfaces.Bind();
        if (lighting != null) LightEngine.BeginFrame(Camera.Position);
        lighting?.Begin(Camera);
        ModelShading.SetCamera(Camera.Position);   // models and foliage: camera, wind clock
        RubblePool.View = Camera;                  // (its pieces are culled to the view)
        // Leaves right at the camera, or between it and the player, dissolve, so you never lose sight of yourself.
        ModelShading.SetViewFades(player != null ? player.RenderPosition(alpha) + new Vector3(0f, 0.9f, 0f) : null);

        float drawDistance = DrawDistance;
        GpuTimer.Mark("gpu: sky");
        using (Profiler.Measure("draw: level boxes and models"))
            LevelDrawing.DrawColliders(world.Colliders.Concat(drawOnly), Camera, lighting, drawDistance);

        GpuTimer.Mark("gpu: level boxes and models");
        using (Profiler.Measure("draw: physics props")) props?.Draw(alpha, lighting, Camera, drawDistance);
        GpuTimer.Mark("gpu: physics props");
        lighting?.SetSurface(Surface.None);
        using (Profiler.Measure("draw: terrain")) terrain?.Draw(lighting);
        GpuTimer.Mark("gpu: terrain");
        lighting?.SetSurface(Surface.None);
        using (Profiler.Measure("draw: decor (trees, plants, props)")) decor?.Draw(Camera, drawDistance, lighting);
        GpuTimer.Mark("gpu: decor");
        // Painted foliage; leaves part round the player walking through it.
        using (Profiler.Measure("draw: foliage layer"))
            foliage?.Draw(Camera, drawDistance, player != null ? player.RenderPosition(alpha) + new Vector3(0f, 0.9f, 0f) : null);
        GpuTimer.Mark("gpu: foliage");
        using (Profiler.Measure("draw: ambience")) ambience?.Draw(Camera);
        ModelShading.SetViewFades(null);   // off again before the shadow map and anything else drawn with these shaders

        if (DevTools.ShowColliders)
        {
            foreach (var c in world.Colliders)
            {
                var s = c.Bounds.Size;
                DrawCubeWires(c.Bounds.Center, s.X, s.Y, s.Z, c.Climbable ? Color.Lime : Color.Red);
            }
            if (player != null)
            {
                var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
                DrawCubeWires(body.Center, body.Size.X, body.Size.Y, body.Size.Z, Color.Yellow);
            }
        }
    }

    Vector3 SunDirection => level.Lighting is { } l && LevelLoader.ToVector3(l.SunDirection) is var d && d.LengthSquared() > 1e-6f
        ? Vector3.Normalize(d) : GameSettings.SunDirection;

    Vector3 SunColorRgb => level.Lighting is { } l
        ? new Vector3(MathUtil.ParseHexColor(l.SunColor, Color.White).R, MathUtil.ParseHexColor(l.SunColor, Color.White).G,
                      MathUtil.ParseHexColor(l.SunColor, Color.White).B) / 255f * l.SunStrength
        : Vector3.One;

    /// <summary>The lighting engine's work before the world is drawn: the sun's shadow map, then start the post-process picture.</summary>
    protected override void BeginWorldPass(float alpha)
    {
        if (lighting != null)
        {
            Vector3 focus = player != null ? player.RenderPosition(alpha) : Camera.Target;
            // Static casters are cached and only redrawn when the player has moved on or the level changed
            // (a slab falling changes the counts); only what moves is drawn every frame.
            // Only the boxes drawn count: a blast's pieces are hidden as it hits, then leave the world one by one for seconds.
            int staticVersion = DecorRenderer.Hidden.Count * 104729;
            foreach (var c in world.Colliders) if (c.Visible && c.Owner == null) staticVersion = unchecked(staticVersion + c.Seq * 31 + 7919);
            foreach (var c in drawOnly) if (c.Visible) staticVersion++;
            if (GameSettings.ShadowCache)
                LightEngine.RenderShadowsCached(focus, SunDirection, staticVersion,
                    (sun, slice, slices) => DrawStaticShadowCasters(sun, slice, slices),
                    sun => DrawDynamicShadowCasters(sun, alpha),
                    sun => { DrawDynamicShadowCasters(sun, alpha); DrawNearShadowCasters(alpha); });
            else
                LightEngine.RenderShadows(focus, SunDirection, sun => { DrawStaticShadowCasters(sun, 0, 1); DrawDynamicShadowCasters(sun, alpha); });
        }
        if (post != null && GameSettings.PostProcessing && lighting != null) post.Begin(ClearColor);
    }

    // A level with no lighting keeps its own colours: nothing added, nothing graded.
    static readonly LightingData PlainLook = new() { Exposure = 1f, Bloom = 0f, SunShafts = 0f, AmbientOcclusion = 0f, Saturation = 1f, Contrast = 1f };

    float hazeShown;   // scenarios: the rocket's dust haze in the last picture (PostProcess.Haze)

    protected override void EndWorldPass(float alpha)
    {
        if (post == null || PostProcess.Capturing != post) return;
        PostProcess.Drain = lowHealth;   // low health: the colour drains (GameScene.Polish)
        PostProcess.Dust = crumbling?.DustInAir ?? 0f;
        PostProcess.Haze = hazeShown = DevTools.DustHaze && (!Input.Headless || GameSettings.PostInTests) ? (crumbling?.DustHaze ?? 0f) * Math.Clamp(GameSettings.DustHaze, 0f, 2f) : 0f;
        bool cine = GameSettings.CinematicPost && (!Input.Headless || GameSettings.PostInTests);
        PostProcess.Cinematic = cine;
        PostProcess.Focus = cine ? (story?.Bars ?? 0f) : 0f;   // depth of field only in cutscenes, easing with the bars
        post.End(Camera, SunDirection, SunColorRgb, level.Lighting ?? PlainLook, toneMap: level.Lighting != null);
        PostProcess.Drain = 0f; PostProcess.Cinematic = false; PostProcess.Focus = 0f; PostProcess.Dust = 0f; PostProcess.Haze = 0f;
        if (GameSettings.FilmLook) HudStyle.FilmLook(cine ? MathF.Min(GameSettings.CinematicVignette, GameSettings.VignetteStrength) : GameSettings.VignetteStrength,   // (the Options slider reaches it too)
                                                     cine ? GameSettings.CinematicWarmth : GameSettings.ColorWarmth,
                                                     Input.Headless ? 0f : GameSettings.FilmGrain);
    }

    readonly List<FoliageRenderer.Pusher> foliagePushers = new();
    readonly List<FoliageRenderer.Pusher> foliageStep = new();
    PlayerState lastFoliageState;
    float lastFallSpeed;
    Vector3? lastPlayerFeet;

    /// <summary>The foliage's physics: the player and enemies push through it; heavy landings shake it.</summary>
    void SimulateFoliage(float dt)
    {
        if (foliage == null || dt <= 0f) return;
        foliagePushers.Clear();
        if (player != null && !player.IsDead)
        {
            foliagePushers.Add(new FoliageRenderer.Pusher(player.Position, player.Velocity, GameSettings.PlayerRadius + 0.1f));
            if (lastFoliageState == PlayerState.Airborne && player.State == PlayerState.Grounded && lastFallSpeed < -5f)
                foliage.Impulse(player.Position, 1.2f + MathF.Min(-lastFallSpeed * 0.15f, 2f), MathF.Min(-lastFallSpeed * 0.5f, 6f));
            if (player.State == PlayerState.Airborne) lastFallSpeed = player.Velocity.Y;
            lastFoliageState = player.State;
        }
        foreach (var e in Entities)
            if (e is Enemy enemy && enemy.IsAlive)
                foliagePushers.Add(new FoliageRenderer.Pusher(enemy.Position, Vector3.Zero, 0.4f));

        // Small steps (a slow frame mustn't let the player skip through a bush): the player
        // slides from last frame's spot to this one's over the steps.
        int steps = Math.Clamp((int)MathF.Ceiling(dt * 120f), 1, 12);
        Vector3 from = lastPlayerFeet ?? player?.Position ?? Vector3.Zero;
        for (int k = 1; k <= steps; k++)
        {
            foliageStep.Clear();
            foreach (var pu in foliagePushers) foliageStep.Add(pu);
            if (player != null && foliageStep.Count > 0 && !player.IsDead)
                foliageStep[0] = foliageStep[0] with { Feet = Vector3.Lerp(from, player.Position, k / (float)steps) };
            foliage.Simulate(dt / steps, foliageStep, Camera.Position);
        }
        lastPlayerFeet = player?.Position;
    }

    /// <summary>What casts a shadow and never moves (cached), drawn from the sun: this share (slice of slices) of it.</summary>
    void DrawStaticShadowCasters(Camera3D sun, int slice, int slices)
    {
        using (Profiler.Measure("shadow: level boxes and models"))
        {
            int i = 0;
            LevelDrawing.DrawColliders(world.Colliders.Concat(drawOnly).Where(_ => i++ % slices == slice), sun, null, 1000f);
        }
        if (slice == 0) using (Profiler.Measure("shadow: terrain")) terrain?.Draw(null);
        using (Profiler.Measure("shadow: decor")) decor?.Draw(sun, 1000f, null, slice, slices);
    }

    /// <summary>What casts a shadow and moves (drawn every frame over the cache): the player, the wind-blown plants.</summary>
    void DrawDynamicShadowCasters(Camera3D sun, float alpha)
    {
        using (Profiler.Measure("shadow: foliage")) foliage?.Draw(sun, 1000f);
        using (Profiler.Measure("shadow: player")) player?.Draw3D(alpha);
        using (Profiler.Measure("shadow: physics props")) props?.Draw(alpha, null, sun, 1000f);
    }

    /// <summary>Only in the near cascade (the wide map stays as it was): Wade, and the pieces and helicopter of an event as they move.</summary>
    void DrawNearShadowCasters(float alpha)
    {
        using var _ = Profiler.Measure("shadow: near extras");
        crumbling?.DrawShadow();
        foreach (var e in Entities) if (e is WadeNpc w) w.DrawShadow(alpha);
    }

    // The view forced in close: the parts of him (and his gun) nearest it dissolve, in his own draws only; Wade, guards
    // and props right beside him, and his shadow (drawn in the shadow pass, not here), stay whole.
    protected override void BeforeEntityDraw(Entity e)
    {
        if (bodyFade > 0f && (e == player || e == shooting))
            ModelShading.SetBodyFade(GameSettings.CameraBodyFadeGone, GameSettings.CameraBodyFadeWhole, bodyFade, camera.ViewForward);
        else LensFadeBefore(e);   // a guard or Wade between the view and him (GameScene.LensFade.cs)
    }

    protected override void AfterEntityDraw(Entity e)
    {
        if (bodyFade > 0f && (e == player || e == shooting) || lensBlockers.Contains(e)) ModelShading.SetBodyFade(0f, 0f, 0f);
    }

    protected override void DrawTransparent3D(float alpha)
    {
        lighting?.End();
        decor?.DrawTransparent(Camera, DrawDistance);
        ambience?.DrawTransparent(Camera);
        motes?.Draw(Camera);
        DrawFilmLook();
    }

    protected override void DrawHud()
    {
        int sw = GetScreenWidth(), sh = GetScreenHeight();
        if (!DevTools.HideHud) DrawPolishedHud(sw, sh);
        if (backToEditor != null && !paused)
        {
            // A small tag, top middle: this is a test from the editor.
            string tag = "TEST PLAY  ·  F4 BACK TO THE EDITOR";
            float tw = HudStyle.Measure(tag, 13, bold: true, tracking: 2f);
            HudStyle.Panel(new Rectangle((sw - tw) / 2 - HudStyle.Px(16), HudStyle.Px(14), tw + HudStyle.Px(32), HudStyle.Px(30)), 0.8f, 15f);
            HudStyle.Text(tag, (sw - tw) / 2, HudStyle.Px(21), 13, HudStyle.Gold, bold: true, tracking: 2f);
        }
        if (paused) DrawPauseMenu(sw, sh);
        DrawSpeedBadge();
        LiveReload.DrawNote(sw);
        if (DevTools.ShowInfo) DrawDebugInfo();
        debugMenu?.DrawPanel(); // last, so it's on top of everything
    }

    /// <summary>Uncharted-style health: the screen edges redden as you get hurt; no health bar.</summary>
    void DrawDamageOverlay(int w, int h)
    {
        if (player == null) return;

        // Put back on safe ground after a fall: a quick fade from black.
        if (player.FallBackFade > 0f)
            DrawRectangle(0, 0, w, h, new Color((byte)0, (byte)0, (byte)0, (byte)(255 * Math.Clamp(player.FallBackFade, 0f, 1f))));

        float hurt = 1f - player.Health / GameSettings.PlayerMaxHealth;
        float flash = player.DamageFlash / GameSettings.DamageFlashTime;
        float edge = Math.Clamp(hurt * 1.1f + flash * 0.4f, 0f, 1f) * GameSettings.HurtFlash;
        if (player.IsDead) hurt = edge = 0f;   // dead: no red, just him lying there (the user's ask)
        if (edge > 0.01f)
        {
            var red = new Color((byte)140, (byte)10, (byte)6, (byte)(190 * edge));
            var clear = new Color((byte)140, (byte)10, (byte)6, (byte)0);
            int bw = w / 3, bh = h / 3;
            DrawRectangleGradientH(0, 0, bw, h, red, clear);
            DrawRectangleGradientH(w - bw, 0, bw, h, clear, red);
            DrawRectangleGradientV(0, 0, w, bh, red, clear);
            DrawRectangleGradientV(0, h - bh, w, bh, clear, red);
        }
        if (hurt > 0.5f)
            DrawRectangle(0, 0, w, h, new Color((byte)120, (byte)0, (byte)0, (byte)(90 * (hurt - 0.5f) * 2f * (1f - 0.6f * lowHealth) * GameSettings.HurtFlash)));   // the drain takes over from the red
        if (lowHealth > 0.01f)   // with the drained colour (PostProcess.Drain): the picture dims, so "about to die" reads apart from "hurt"
            DrawRectangle(0, 0, w, h, new Color((byte)10, (byte)10, (byte)12, (byte)(70 * lowHealth)));

        if (player.IsDead)
        {
            // Darkens to near black, then a quiet line; the level restarts from the checkpoint.
            float shown = deathTimer - player.DeathLinger;   // a fall to death lingers on the body before the fade
            float d = Math.Clamp(shown / (GameSettings.DeathRestartTime * 0.8f), 0f, 1f);
            DrawRectangle(0, 0, w, h, new Color((byte)0, (byte)0, (byte)0, (byte)(235 * d)));
            float ta = Math.Clamp((shown - 0.8f) / 0.8f, 0f, 1f);
            HudStyle.Centered("You died", h / 2f - HudStyle.Px(40), 48, HudStyle.Fade(HudStyle.Ink, ta), serif: true, italic: true);
            HudStyle.Centered("BACK TO THE LAST CHECKPOINT", h / 2f + HudStyle.Px(24), 14, HudStyle.Fade(HudStyle.Dim, ta * 0.8f), bold: true, tracking: 4f);
            float ra = Math.Clamp((deathTimer - GameSettings.DeathSkipAfter) / 0.5f, 0f, 1f);   // the skip works from here (Update)
            HudStyle.Centered("Press Enter to retry", h / 2f + HudStyle.Px(60), 18, HudStyle.Fade(HudStyle.Dim, ra * 0.8f));
        }
    }

    // ================================================================ F3 menu tabs
    // Each tab is rebuilt every frame while the menu is open, so everything shown is live.

    static readonly Color InfoBright = new((byte)215, (byte)220, (byte)228, (byte)255);
    static readonly Color TestColor = new((byte)235, (byte)200, (byte)70, (byte)255);
    static readonly Color SubtitleColor = new((byte)150, (byte)200, (byte)255, (byte)255);

    IEnumerable<DebugMenu.Item> StoryTab()
    {
        if (storyShortcuts.Count > 0)
        {
            yield return new DebugMenu.Header("Shortcuts");
            foreach (var (label, run) in storyShortcuts)
                yield return new DebugMenu.Button(label, () =>
                {
                    StoryLog.Add($"[test] {label}");
                    run();
                });
        }

        bool any = false;
        foreach (var system in Entities.OfType<IStoryDebug>())
        {
            any = true;
            yield return new DebugMenu.Header(system.DebugTitle);
            yield return new DebugMenu.Info(system.DebugStatus, InfoBright);
            foreach (var (label, run) in system.DebugActions)
                yield return new DebugMenu.Button(label, run);
        }
        if (!any) yield return new DebugMenu.Info("This level has no story events yet.");

        // The Roblox dev panel's chapter jumps: start any chapter at its opening cutscene.
        if (Story.Data.Chapters.Count > 0)
        {
            yield return new DebugMenu.Header("Chapters");
            foreach (var ch in Story.Data.Chapters)
                yield return new DebugMenu.Button($"Start chapter {ch.Number}: {ch.Title}", () =>
                {
                    StoryLog.Add($"[test] Start chapter {ch.Number}");
                    int n = ch.Number;
                    EngineApp.Instance?.ChangeScene(() => StoryDirector.StartChapter(n, intro: true));
                }, ch.Level);
        }

        yield return new DebugMenu.Header("Subtitles");
        yield return new DebugMenu.Info(Hud.SubtitleShowing ? "A subtitle is showing." : "No subtitle showing.");
        yield return new DebugMenu.Button("Show a test subtitle", () => Hud.Say("This is a test subtitle, to check how lines look on screen."));
        yield return new DebugMenu.Button("Clear the subtitle", Hud.Clear);
    }

    IEnumerable<DebugMenu.Item> TeleportTab()
    {
        if (player == null) yield break;
        var p = player;

        yield return new DebugMenu.Header("Quick");
        yield return new DebugMenu.Button("Level start", () => Teleport(p.SpawnPoint, "level start"), Fmt(p.SpawnPoint));
        bool looking = LookingAt(out Vector3 lookPoint, out _);
        if (looking)
            yield return new DebugMenu.Button("Where the camera is looking", TeleportToLook, Fmt(lookPoint));
        yield return new DebugMenu.Button("Save this spot", () =>
        {
            DevTools.SavedSpots[levelFile] = p.Position;
            StoryLog.Add($"[test] Saved spot {Fmt(p.Position)}");
        }, Fmt(p.Position));
        if (DevTools.SavedSpots.TryGetValue(levelFile, out Vector3 saved))
            yield return new DebugMenu.Button("Go to the saved spot", () => Teleport(saved, "saved spot"), Fmt(saved));

        // The Roblox dev panel's checkpoint teleports: every checkpoint zone in this level, in the chapter's order.
        var checkpoints = level.Boxes.Where(b => b.Checkpoint).OrderBy(b => b.Order ?? int.MaxValue).ToList();
        if (checkpoints.Count > 0)
        {
            yield return new DebugMenu.Header("Checkpoints");
            foreach (var b in checkpoints)
            {
                Vector3 c = LevelLoader.ToVector3(b.Position), s = LevelLoader.ToVector3(b.Size);
                Vector3 feet = new(c.X, c.Y - s.Y / 2f + 0.05f, c.Z);
                string name = b.Tag.Length > 0 ? PrettyTag(b.Tag) : "Checkpoint";
                yield return new DebugMenu.Button(b.Order is int o ? $"{name} ({o})" : name, () => Teleport(feet, name), Fmt(feet));
            }
        }
        yield return new DebugMenu.Header("Places in this level");
        if (places.Count == 0) yield return new DebugMenu.Info("No tagged boxes in this level (give boxes a \"tag\" to list them here).");
        foreach (var (tag, colliders) in places)
        {
            string key = levelFile + "|" + tag;
            int next = DevTools.TagCursor.GetValueOrDefault(key) % colliders.Count;
            string hint = colliders.Count > 1 ? $"{next + 1} of {colliders.Count}" : "";
            yield return new DebugMenu.Button(PrettyTag(tag), () => TeleportToTag(tag, colliders), hint);
        }
        yield return new DebugMenu.Info("Places come from the boxes' \"tag\" in the level file. Press one again to go to the next box with that tag.");
    }

    IEnumerable<DebugMenu.Item> DebugTab()
    {
        yield return new DebugMenu.Header("Overlays");
        yield return new DebugMenu.Toggle("Debug info", DevTools.ShowInfo, v => DevTools.ShowInfo = v, "F1");
        yield return new DebugMenu.Toggle("Colliders", DevTools.ShowColliders, v => DevTools.ShowColliders = v, "F2");
        yield return new DebugMenu.Toggle("Hide HUD", DevTools.HideHud, v => DevTools.HideHud = v);

        yield return new DebugMenu.Header("Time");
        yield return new DebugMenu.Choice("Game speed", DevTools.Speeds.Select(x => x.Name).ToArray(), DevTools.SpeedIndex,
                                          i => DevTools.SpeedIndex = i);
        yield return new DebugMenu.Button("Step one frame", () =>
        {
            DevTools.SpeedIndex = 0; // stepping only makes sense while paused
            EngineApp.Instance?.StepOneFrame();
        }, "pauses");

        yield return new DebugMenu.Header("Rendering");
        yield return new DebugMenu.Toggle("Photo textures", DevTools.Textures, v => DevTools.Textures = v);
        yield return new DebugMenu.Toggle("Texture bumps", DevTools.Bumps, v => DevTools.Bumps = v);
        yield return new DebugMenu.Toggle("Scan colour detail (brick, plaster, wood)", DevTools.Detail, v => DevTools.Detail = v);
        yield return new DebugMenu.Toggle("Wind in the plants", DevTools.Wind, v => DevTools.Wind = v);
        yield return new DebugMenu.Toggle("Ambience (leaves, birds, mist)", DevTools.Ambience, v => DevTools.Ambience = v);
        yield return new DebugMenu.Toggle("Foliage", DevTools.Foliage, v => DevTools.Foliage = v);
        yield return new DebugMenu.Toggle("Sun shadows", DevTools.Shadows, v => DevTools.Shadows = v);
        yield return new DebugMenu.Toggle("  Sharp near shadows (second cascade)", DevTools.ShadowCascade, v => DevTools.ShadowCascade = v);
        yield return new DebugMenu.Toggle("Torches and lamps (point lights)", DevTools.PointLights, v => DevTools.PointLights = v);
        yield return new DebugMenu.Toggle("Sun highlights", DevTools.Specular, v => DevTools.Specular = v);
        yield return new DebugMenu.Toggle("Post-processing", GameSettings.PostProcessing, v => GameSettings.PostProcessing = v);
        yield return new DebugMenu.Toggle("Debug drawing (rays, boxes, states)", DebugDraw.On, v => DebugDraw.On = v);
        yield return new DebugMenu.Toggle("  Ambient occlusion", DevTools.AmbientOcclusion, v => DevTools.AmbientOcclusion = v);
        yield return new DebugMenu.Toggle("  Bloom", DevTools.Bloom, v => DevTools.Bloom = v);
        yield return new DebugMenu.Toggle("  Sun shafts", DevTools.SunShafts, v => DevTools.SunShafts = v);
        yield return new DebugMenu.Toggle("  Light through dust (beams)", DevTools.LightShafts, v => DevTools.LightShafts = v);
        yield return new DebugMenu.Toggle("  Dust haze after the rocket", DevTools.DustHaze, v => DevTools.DustHaze = v);
        yield return new DebugMenu.Toggle("  Worn floors indoors", DevTools.FloorGrime, v => DevTools.FloorGrime = v);
        yield return new DebugMenu.Toggle("  Far city on the horizon", DevTools.Skyline, v => DevTools.Skyline = v);
        yield return new DebugMenu.Toggle("  Fake rooms behind windows", DevTools.WindowRooms, v => DevTools.WindowRooms = v);
        yield return new DebugMenu.Toggle("  Glass glints in the street", DevTools.Glints, v => DevTools.Glints = v);
        yield return new DebugMenu.Toggle("  Puddles", DevTools.Puddles, v => DevTools.Puddles = v);
        yield return new DebugMenu.Toggle("  Street dust clouds", DevTools.StreetDust, v => DevTools.StreetDust = v);
        yield return new DebugMenu.Toggle("  Lens dirt", DevTools.LensDirt, v => DevTools.LensDirt = v);
        yield return new DebugMenu.Toggle("  Heat shimmer", DevTools.HeatShimmer, v => DevTools.HeatShimmer = v);
        yield return new DebugMenu.Toggle("  Eyelids (blinking, shut asleep)", DevTools.Face, v => DevTools.Face = v);
        yield return new DebugMenu.Toggle("  Hanging smoke and dust (soft puffs, motes)", DevTools.Smoke, v => DevTools.Smoke = v);
        yield return new DebugMenu.Toggle("  Decals: soot, chips, cracks", DevTools.Decals, v => DevTools.Decals = v);
        yield return new DebugMenu.Toggle("  Filmic tone mapping", DevTools.ToneMapping, v => DevTools.ToneMapping = v);
        yield return new DebugMenu.Toggle("  Full sky (sun disc, lit clouds)", DevTools.Sky, v => DevTools.Sky = v);
        yield return new DebugMenu.Toggle("  Light through leaves", DevTools.LeafLight, v => DevTools.LeafLight = v);
        yield return new DebugMenu.Toggle("  Room shade (corners, under things)", DevTools.RoomShade, v => DevTools.RoomShade = v);
        yield return new DebugMenu.Toggle("  People: soft skin, cloth, rim light", DevTools.People, v => DevTools.People = v);
        yield return new DebugMenu.Toggle("  Ground: sand, drifts, grime", DevTools.Ground, v => DevTools.Ground = v);
        yield return new DebugMenu.Toggle("  Reflections (glass, tile, metal)", DevTools.Reflections, v => DevTools.Reflections = v);
        yield return new DebugMenu.Toggle("  Cinematic grade, sharpen, cutscene focus", GameSettings.CinematicPost, v => GameSettings.CinematicPost = v);

        yield return new DebugMenu.Header("Copy for level files");
        if (player != null)
        {
            var p = player;
            yield return new DebugMenu.Button("Copy my position", () => SetClipboardText(Fmt(p.Position)), Fmt(p.Position));
        }
        if (LookingAt(out Vector3 point, out _))
            yield return new DebugMenu.Button("Copy the point I'm looking at", () => SetClipboardText(Fmt(point)), Fmt(point));
        yield return new DebugMenu.Info("Copies [x, y, z], ready to paste into a level file.");

        if (player != null)
        {
            var p = player;
            yield return new DebugMenu.Header("Player tests");
            yield return new DebugMenu.Info($"Health {p.Health:0} / {GameSettings.PlayerMaxHealth:0}, {p.State}", InfoBright);
            yield return new DebugMenu.Button("Take 25 damage", () => p.TakeDamage(25f));
            yield return new DebugMenu.Button("Heal to full", p.Heal);
            yield return new DebugMenu.Button("Die (test the death screen)", () => p.TakeDamage(1e6f));
            yield return new DebugMenu.Button("Respawn at the start", p.Respawn, "Backspace");
        }
        // The Roblox dev panel's weapons tests: refill, and target dummies that never fire back.
        yield return new DebugMenu.Header("Weapons");
        if (shooting is { } sh)
        {
            yield return new DebugMenu.Info($"{sh.CurrentWeapon.Name}: {sh.Magazine} + {sh.Reserve}, {sh.GrenadesLeft} grenades", InfoBright);
            yield return new DebugMenu.Button("Refill ammo and grenades", () => { sh.Refill(); StoryLog.Add("[test] Refilled ammo and grenades"); });
        }
        yield return new DebugMenu.Button("Target dummy in front of me", () => SpawnDummy());
        foreach (var def in EnemyTypes.All.Skip(1)) yield return new DebugMenu.Button($"{def.Name} dummy in front of me", () => SpawnDummy(def));
        int dummies = Entities.OfType<Enemy>().Count(e => e.Dummy && e.IsAlive);
        if (dummies > 0)
            yield return new DebugMenu.Button($"Remove the target dummies ({dummies})", () =>
            {
                foreach (var e in Entities.OfType<Enemy>().Where(e => e.Dummy).ToList()) e.Remove();
            });
        if (Entities.OfType<Enemy>().Any(e => !e.IsDefeated))   // past a fight to what comes after it (story beats)
            yield return new DebugMenu.Button("Defeat every enemy", () =>
            {
                foreach (var e in Entities.OfType<Enemy>().Where(e => !e.IsDefeated).ToList()) e.TakeDamage(1e6f, e.Position);
            });
    }

    /// <summary>A target dummy 4 m ahead of where the camera looks, on whatever is there (a guard that never fires).</summary>
    void SpawnDummy(EnemyDefinition? def = null)
    {
        if (player == null || effects == null) return;
        Vector3 ahead = Camera.Target - Camera.Position;
        ahead = new Vector3(ahead.X, 0f, ahead.Z);
        ahead = ahead.LengthSquared() > 1e-6f ? Vector3.Normalize(ahead) : Vector3.UnitZ;
        Vector3 feet = player.Position + ahead * 4f;
        if (world.Raycast(feet + new Vector3(0f, 2f, 0f), -Vector3.UnitY, 6f, out float d, out _, c => c.Solid)) feet.Y += 2f - d;
        Add(new Enemy(def ?? EnemyTypes.Mercenary, world, player, water, effects, default, feet, guard: true, physics: props) { Dummy = true });
        StoryLog.Add($"[test] Target dummy at {Fmt(feet)}");
    }

    IEnumerable<DebugMenu.Item> LevelTab()
    {
        yield return new DebugMenu.Header("This level");
        yield return new DebugMenu.Info($"{level.Name}\n{levelFile}: {world.Colliders.Count} boxes, {level.Decor.Count} decor, {Entities.Count} entities",
                                        InfoBright);
        if (loadError != null) yield return new DebugMenu.Info("Load error: " + loadError, Color.Red);
        yield return new DebugMenu.Button("Restart this level", Restart, "F5");
        if (backToEditor != null) yield return new DebugMenu.Button("Back to the level editor", () => EngineApp.Instance?.ChangeScene(backToEditor), "F4");

        yield return new DebugMenu.Header("Load a level");
        foreach (string file in LevelFiles())
        {
            string f = file;
            yield return new DebugMenu.Button(f, () => EngineApp.Instance?.ChangeScene(() => new GameScene(f, backToEditor: backToEditor)),
                                              f == levelFile ? "this one" : "");
        }
        yield return new DebugMenu.Info("Every .json in Content/Levels. F6 steps through the game's level order (set in the editor's Game panel).");
    }

    IEnumerable<DebugMenu.Item> LogTab()
    {
        yield return new DebugMenu.Button("Copy the log", () =>
            SetClipboardText(string.Join("\n", StoryLog.Entries.Select(e => $"{Clock(e.Time)}  {e.Text}"))));
        yield return new DebugMenu.Button("Clear the log", StoryLog.Clear);
        yield return new DebugMenu.Header($"Story events, newest first ({StoryLog.Entries.Count})");
        if (StoryLog.Entries.Count == 0) yield return new DebugMenu.Info("Nothing yet.");
        for (int i = StoryLog.Entries.Count - 1; i >= 0; i--)
        {
            var e = StoryLog.Entries[i];
            Color tint = e.Text.StartsWith("[test]") ? TestColor
                       : e.Text.StartsWith("Subtitle") ? SubtitleColor
                       : InfoBright;
            yield return new DebugMenu.Info($"{Clock(e.Time)}  {e.Text}", tint);
        }
    }

    // ---------------------------------------------------------------- F3 helpers

    static IEnumerable<string> LevelFiles()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, GameSettings.LevelFolder);
        var files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.json").Select(f => Path.GetFileName(f))
            : Enumerable.Empty<string>();
        return files.Concat(GameConfig.Current.Levels).Distinct().OrderBy(f => f);
    }

    /// <summary>What's under the middle of the screen (level boxes only).</summary>
    bool LookingAt(out Vector3 point, out Collider? hit)
    {
        Vector3 from = Camera.Position;
        Vector3 dir = Camera.Target - from;
        point = default;
        hit = null;
        if (dir.LengthSquared() < 1e-8f) return false;
        dir = Vector3.Normalize(dir);
        if (!world.Raycast(from, dir, 500f, out float distance, out hit, c => c.Owner == null) || hit == null) return false;
        point = from + dir * distance;
        return true;
    }

    void Teleport(Vector3 feet, string where)
    {
        player?.TeleportTo(feet);
        StoryLog.Add($"[test] Teleported to {where} {Fmt(feet)}");
    }

    void TeleportToLook()
    {
        if (!LookingAt(out Vector3 point, out Collider? hit) || hit == null) return;
        Vector3 dir = Vector3.Normalize(Camera.Target - Camera.Position);
        Vector3 feet;
        if (point.Y >= hit.Bounds.Max.Y - 0.02f)
        {
            feet = point + new Vector3(0f, 0.05f, 0f); // stand on top
        }
        else
        {
            // A wall: stand just in front of it.
            var back = new Vector3(dir.X, 0f, dir.Z);
            back = back.LengthSquared() > 1e-6f ? Vector3.Normalize(back) : Vector3.Zero;
            feet = point - back * (GameSettings.PlayerRadius + 0.3f) - new Vector3(0f, GameSettings.PlayerHeight * 0.5f, 0f);
        }
        Teleport(feet, "camera spot");
    }

    void TeleportToTag(string tag, List<Collider> colliders)
    {
        string key = levelFile + "|" + tag;
        int index = DevTools.TagCursor.GetValueOrDefault(key) % colliders.Count;
        DevTools.TagCursor[key] = index + 1;
        var b = colliders[index].Bounds;
        Teleport(new Vector3(b.Center.X, b.Max.Y + 0.05f, b.Center.Z), $"{tag} {index + 1}/{colliders.Count}");
    }

    static string PrettyTag(string tag)
    {
        string t = tag.Replace('-', ' ').Replace('_', ' ');
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }

    static string Fmt(Vector3 v)
        => string.Create(CultureInfo.InvariantCulture, $"[{v.X:0.##}, {v.Y:0.##}, {v.Z:0.##}]");

    static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
    }

    /// <summary>"PAUSED" / "SLOW MOTION" at the top, so a changed game speed is never forgotten.</summary>
    void DrawSpeedBadge()
    {
        if (DevTools.SpeedIndex == DevTools.NormalSpeed) return;
        string name = DevTools.Speeds[DevTools.SpeedIndex].Name;
        string text = DevTools.SpeedIndex == 0 ? "PAUSED  (F3 > Debug > Game speed)" : $"GAME SPEED {name}";
        CenteredText(text, 14, 20, TestColor);
    }

    /// <summary>F1: what the game is doing right now, and what's under the middle of the screen.</summary>
    void DrawDebugInfo()
    {
        var lines = new List<string>
        {
            $"FPS {GetFPS()}  ({RelicEngine.Core.Clock.Delta * 1000f:0.0} ms)   speed {DevTools.Speeds[DevTools.SpeedIndex].Name}",
            $"Level {levelFile}   {world.Colliders.Count} boxes   {Entities.Count} entities",
        };
        if (player != null)
        {
            var p = player;
            lines.Add($"Player {p.State}   health {p.Health:0}   ledge {(p.Ledge == null ? "-" : p.Ledge.Tag.Length > 0 ? p.Ledge.Tag : "(no tag)")}");
            lines.Add($"  pos {Fmt(p.Position)}   vel {Fmt(p.Velocity)}");
        }
        lines.Add($"Camera {Fmt(Camera.Position)}   yaw {camera.Yaw * 180f / MathF.PI:0} pitch {camera.Pitch * 180f / MathF.PI:0}");
        if (LookingAt(out Vector3 point, out Collider? hit) && hit != null)
        {
            string tag = hit.Tag.Length > 0 ? hit.Tag : "(no tag)";
            string model = hit.Model.Length > 0 ? $"  model {hit.Model}" : "";
            string surface = Surfaces.Parse(hit.SurfaceName, hit.Style) is var s && s != Surface.None ? $"  surface {s}" : "";
            lines.Add($"Looking at {tag}   style {hit.Style}{model}{surface}{(hit.Climbable ? "  climbable" : "")}");
            lines.Add($"  box {Fmt(hit.Bounds.Center)} size {Fmt(hit.Bounds.Size)}   {Vector3.Distance(Camera.Position, point):0.0} m away");
        }
        else lines.Add("Looking at nothing");

        const int size = 16, lineHeight = 20;
        int width = lines.Max(l => MeasureText(l, size)) + 24;
        int x = GetScreenWidth() - width - 20;
        int y = GetScreenHeight() - lines.Count * lineHeight - 60;
        DrawRectangle(x, y, width, lines.Count * lineHeight + 16, new Color((byte)16, (byte)18, (byte)22, (byte)200));
        for (int i = 0; i < lines.Count; i++)
            DrawText(lines[i], x + 12, y + 8 + i * lineHeight, size, i == 0 ? TestColor : InfoBright);

        // A small dot in the middle so you can see what "looking at" means.
        DrawCircle(GetScreenWidth() / 2, GetScreenHeight() / 2, 2, TestColor);
    }

    static void ShadowText(string text, int x, int y, int size, Color color)
    {
        DrawText(text, x + 2, y + 2, size, new Color((byte)0, (byte)0, (byte)0, (byte)160));
        DrawText(text, x, y, size, color);
    }

    static void CenteredText(string text, int y, int size, Color color)
    {
        int x = (GetScreenWidth() - MeasureText(text, size)) / 2;
        ShadowText(text, x, y, size, color);
    }
}
