using System.Globalization;
using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>Loads a level file, spawns the player and treasure, draws world + HUD.</summary>
public sealed class GameScene : Scene
{

    readonly string levelFile;
    readonly PhysicsWorld world = new();
    readonly ThirdPersonCamera camera;

    LevelData level = new();
    Player? player;
    PlayerShooting? shooting;
    Water? water;
    Color skyTop;
    Color horizon;
    int treasureTotal;
    int treasureCollected;
    float treasureFoundTimer;
    EnemyWaveDirector? director;
    DebugMenu? debugMenu;
    DecorRenderer? decor;
    TerrainRenderer? terrain;
    WorldLighting? lighting;
    float deathTimer;
    int targetTotal;
    int targetsDestroyed;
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
            ZoomStep = GameSettings.CameraZoomStep,
            CollisionPadding = GameSettings.CameraCollisionPadding,
            AimDistance = GameSettings.AimCameraDistance,
            ShoulderOffset = GameSettings.AimShoulderOffset,
            AimFov = GameSettings.AimFov,
        };
    }

    public override Camera3D Camera => camera.Camera;

    public override void Load()
    {
        Hud.Clear();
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

        ClearColor = MathUtil.ParseHexColor(level.SkyColor, Color.SkyBlue);
        LevelLoader.BuildPhysics(level, world, drawOnly);
        if (!fromRestart) StoryState.ClearCheckpoint(levelFile);

        horizon = ClearColor;
        skyTop = MathUtil.ParseHexColor(level.SkyTopColor, horizon);
        decor = new DecorRenderer(level.TileMap == null ? level.Decor : level.Decor.Concat(level.TileMap.Dressing()).ToList(), horizon);
        terrain = level.TileMap != null ? new TerrainRenderer(level.TileMap) : null;
        if (level.Lighting is { } lightingData)
            lighting = new WorldLighting(lightingData, horizon);
        ModelShading.Configure(level.Lighting, horizon); // Blender models share the level's lighting

        if (level.WaterLevel is float waterLevel)
        {
            water = Add(new Water(
                waterLevel,
                MathUtil.ParseHexColor(level.WaterDeepColor, Color.DarkBlue),
                MathUtil.ParseHexColor(level.WaterShallowColor, Color.Blue),
                horizon,
                level.WaveScale));
            camera.MinHeight = waterLevel + 0.4f;
        }

        float spawnYaw = level.PlayerSpawnYawDegrees * MathF.PI / 180f;
        Vector3 start = spawnOverride ?? StoryState.CheckpointFor(levelFile) ?? LevelLoader.ToVector3(level.PlayerSpawn);
        player = Add(new Player(world, camera, start, spawnYaw));
        if (water != null) player.KillHeight = water.Level - GameSettings.OverboardDepth;
        camera.Yaw = spawnYaw + MathF.PI; // start behind the player

        foreach (var t in level.Treasures)
        {
            Add(new Treasure(LevelLoader.ToVector3(t), player, OnTreasureCollected));
            treasureTotal++;
        }

        foreach (var g in level.Glints)
        {
            Add(new TreasureGlint(LevelLoader.ToVector3(g), player, OnTreasureCollected));
            treasureTotal++;
        }

        foreach (var t in level.Targets)
        {
            Add(new ShootingTarget(world, LevelLoader.ToVector3(t.Position), t.Health, () => targetsDestroyed++));
            targetTotal++;
        }

        var effects = Add(new ShotEffects());
        shooting = Add(new PlayerShooting(player, camera, world, effects));

        // Placed enemies, ammo, and things that happen when the player touches something.
        foreach (var g in level.Guards)
            Add(new Enemy(EnemyTypes.Find(g.Type), world, player, water, effects, default, LevelLoader.ToVector3(g.Position), guard: true));
        foreach (var a in level.AmmoPickups)
            Add(new AmmoPickup(LevelLoader.ToVector3(a), player, shooting));
        Add(new StoryTriggers(level, levelFile, player, backToEditor));
        if (!string.IsNullOrWhiteSpace(level.StartSubtitle)) Hud.Say(level.StartSubtitle);

        // Enemy boats (ocean levels only): they need water to sail on and a hull to board.
        if (level.EnemyWaves is { } waves && water != null)
        {
            Collider? boardTarget = world.Colliders.FirstOrDefault(c => c.Tag == waves.BoardTag);
            if (boardTarget != null)
                director = Add(new EnemyWaveDirector(waves, water, world, player, effects, boardTarget.Bounds));
            else
                loadError = $"enemyWaves: no box tagged \"{waves.BoardTag}\" for enemies to board";
        }

        // Story beats once the fighting is over: the RPG boat, then the rescue plane
        // (which shows up as soon as the RPG boat stops, if there is one).
        var waveDirector = director;
        Func<bool> fightOver = () => waveDirector == null || waveDirector.AllBoatsDone;
        RpgAmbush? ambush = null;
        if (level.RpgAmbush is { } ambushData && water != null)
            ambush = Add(new RpgAmbush(ambushData, fightOver, water, world, player));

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
        debugMenu = Add(new DebugMenu(new List<DebugMenu.Tab>
        {
            new("Story", StoryTab),
            new("Teleport", TeleportTab),
            new("Debug", DebugTab),
            new("Level", LevelTab),
            new("Log", LogTab),
        }, () => levelFile));

        Input.LockCursor(true);
    }

    // Self-test access (RelicEditor.exe --selftest).
    internal Player? TestPlayer => player;
    internal PlayerShooting? TestShooting => shooting;
    internal string LevelFile => levelFile;
    internal int TestEnemies => Entities.OfType<Enemy>().Count();
    internal string? LoadError => loadError;
    internal ThirdPersonCamera TestCamera => camera;

    /// <summary>Background screenshots: turn the camera round the player.</summary>
    internal void ShotTurn(float radians, float pitch)
    {
        camera.Yaw += radians;
        camera.Pitch = pitch;
    }

    void Restart()
    {
        var (file, data, spawn, back) = (levelFile, preloaded, spawnOverride, backToEditor);
        EngineApp.Instance?.ChangeScene(() => new GameScene(file, data, spawn, back, fromRestart: true));
    }

    void OnTreasureCollected()
    {
        treasureCollected++;
        treasureFoundTimer = GameSettings.TreasureFoundMessageTime;
    }

    public override void Update(float dt)
    {
        treasureFoundTimer -= dt;
        Hud.Update(dt);

        if (player != null && player.IsDead)
        {
            if (!deathLogged) StoryLog.Add("Player died (restarting the level)");
            deathLogged = true;
            deathTimer += dt;
            if (deathTimer > GameSettings.DeathRestartTime)
                Restart();
        }

        // Read the click now but capture the mouse after entities update,
        // so the click that captures the mouse doesn't also fire a shot.
        bool clicked = IsMouseButtonPressed(MouseButton.Left);
        bool clickToLock = !Input.CursorLocked && clicked && !(debugMenu?.IsOpen ?? false);
        if (Input.IsPressed(GameActions.ReleaseMouse)) Input.LockCursor(false);
        if (Input.IsPressed(GameActions.ToggleDebug)) DevTools.ShowInfo = !DevTools.ShowInfo;
        if (Input.IsPressed(GameActions.ToggleColliders)) DevTools.ShowColliders = !DevTools.ShowColliders;
        // Juice: hit-stop freezes the game for a moment (on real time, so the freeze can end).
        Juice.Update(GetFrameTime());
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

        camera.HandleInput();
        base.Update(dt);

        if (clickToLock) Input.LockCursor(true);
    }

    public override void Draw(float alpha)
    {
        // Follow the *interpolated* position so the camera is smooth at any frame rate.
        if (player != null)
        {
            Vector3 focus = player.RenderPosition(alpha) + new Vector3(0f, GameSettings.CameraFocusHeight, 0f);
            camera.Follow(focus, world, GetFrameTime());
            Vector3 f = camera.Forward;
            Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
            camera.Offset(Juice.ShakeOffset(right, Vector3.Cross(right, f)));
        }
        base.Draw(alpha);
    }

    public override void Unload()
    {
        water?.Unload();
        lighting?.Unload();
        base.Unload();
    }

    protected override void DrawBackground()
    {
        // Sky gradient: deeper blue overhead fading to the hazy horizon color.
        DrawRectangleGradientV(0, 0, GetScreenWidth(), GetScreenHeight(), skyTop, horizon);
    }

    /// <summary>How far away things are still drawn (past the fog there's nothing to see).</summary>
    float DrawDistance => lighting != null ? lighting.FogEnd + 15f : 2000f;

    protected override void DrawWorld3D(float alpha)
    {
        // Sun, shade and fog for everything solid (the level, characters, effects) until the transparent pass.
        Surfaces.Bind();
        lighting?.Begin(Camera);
        if (lighting != null) ModelShading.SetCamera(Camera.Position);

        float drawDistance = DrawDistance;
        LevelDrawing.DrawColliders(world.Colliders.Concat(drawOnly), Camera, lighting, drawDistance);

        lighting?.SetSurface(Surface.None);
        terrain?.Draw(lighting);
        lighting?.SetSurface(Surface.None);
        decor?.Draw(Camera, drawDistance);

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

    protected override void DrawTransparent3D(float alpha)
    {
        lighting?.End();
        decor?.DrawTransparent(Camera, DrawDistance);
    }

    protected override void DrawHud()
    {
        if (!DevTools.HideHud) DrawGameHud();
        if (backToEditor != null) CenteredText("TEST PLAY   F4: back to the editor", GetScreenHeight() - 60, 18, new Color((byte)235, (byte)200, (byte)70, (byte)255));
        DrawSpeedBadge();
        if (DevTools.ShowInfo) DrawDebugInfo();
        debugMenu?.DrawPanel(); // last, so it's on top of everything
    }

    void DrawGameHud()
    {
        int w = GetScreenWidth();
        int h = GetScreenHeight();

        DrawDamageOverlay(w, h);

        ShadowText($"Treasure  {treasureCollected} / {treasureTotal}", 20, 20, 28, Color.Gold);
        if (targetTotal > 0)
            ShadowText($"Targets   {targetsDestroyed} / {targetTotal}", 20, 54, 24, new Color((byte)255, (byte)140, (byte)120, (byte)255));

        if (treasureFoundTimer > 0f)
            CenteredText(treasureCollected >= treasureTotal ? "All treasure found!" : "Treasure found!",
                         h / 2 - 110, 48, Color.Gold);
        if (targetTotal > 0 && targetsDestroyed >= targetTotal)
            CenteredText("All targets down!", h / 2 - 160, 40, new Color((byte)255, (byte)140, (byte)120, (byte)255));

        if (!Input.CursorLocked)
            CenteredText("Click to play", h / 2 + 40, 32, Color.RayWhite);

        if (loadError != null)
            ShadowText("Level failed to load: " + loadError, 20, 84, 20, Color.Red);

        DrawWeaponHud(w, h);
        Hud.DrawSubtitle();

        ShadowText("WASD move  Shift run  Space jump/climb  C drop  RMB aim  LMB shoot  R reload  " +
                   "1/2/Q weapons  E pick up  Backspace respawn  F1 debug  F2 colliders  F3 debug menu  F5 reload  F6 next level  Esc mouse",
                   20, h - 30, 16, Color.RayWhite);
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
        float edge = Math.Clamp(hurt * 1.1f + flash * 0.4f, 0f, 1f);
        if (edge > 0.01f)
        {
            var red = new Color((byte)170, (byte)0, (byte)0, (byte)(200 * edge));
            var clear = new Color((byte)170, (byte)0, (byte)0, (byte)0);
            int bw = w / 4, bh = h / 4;
            DrawRectangleGradientH(0, 0, bw, h, red, clear);
            DrawRectangleGradientH(w - bw, 0, bw, h, clear, red);
            DrawRectangleGradientV(0, 0, w, bh, red, clear);
            DrawRectangleGradientV(0, h - bh, w, bh, clear, red);
        }
        if (hurt > 0.5f)
            DrawRectangle(0, 0, w, h, new Color((byte)120, (byte)0, (byte)0, (byte)(90 * (hurt - 0.5f) * 2f)));

        if (player.IsDead)
        {
            DrawRectangle(0, 0, w, h, new Color((byte)0, (byte)0, (byte)0, (byte)Math.Clamp(deathTimer * 90f, 0f, 160f)));
            CenteredText("YOU DIED", h / 2 - 40, 64, new Color((byte)200, (byte)40, (byte)30, (byte)255));
            CenteredText("Restarting...", h / 2 + 36, 22, Color.RayWhite);
        }
    }

    void DrawWeaponHud(int w, int h)
    {
        if (shooting == null || player == null || !Input.CursorLocked) return;

        int cx = w / 2;
        int cy = h / 2;

        if (player.CanUseWeapons)
        {
            // Crosshair: four ticks whose gap grows with the current spread.
            var white = new Color((byte)255, (byte)255, (byte)255, (byte)(shooting.IsAiming ? 230 : 140));
            int gap = 4 + (int)(shooting.CurrentSpreadDegrees * 3f);
            const int len = 7, thick = 2;
            DrawRectangle(cx - gap - len, cy - thick / 2, len, thick, white);
            DrawRectangle(cx + gap, cy - thick / 2, len, thick, white);
            DrawRectangle(cx - thick / 2, cy - gap - len, thick, len, white);
            DrawRectangle(cx - thick / 2, cy + gap, thick, len, white);
            DrawRectangle(cx - 1, cy - 1, 2, 2, white);

            // Hit marker: a red X when a shot lands on a target.
            if (shooting.HitMarkerTimer > 0f)
            {
                var red = new Color((byte)255, (byte)70, (byte)60, (byte)255);
                DrawLine(cx - 12, cy - 12, cx - 5, cy - 5, red);
                DrawLine(cx + 12, cy - 12, cx + 5, cy - 5, red);
                DrawLine(cx - 12, cy + 12, cx - 5, cy + 5, red);
                DrawLine(cx + 12, cy + 12, cx + 5, cy + 5, red);
            }
        }

        // Ammo, bottom-right.
        string name = shooting.CurrentWeapon.Name.ToUpperInvariant();
        string ammo = $"{shooting.Magazine} / {shooting.Reserve}";
        int ammoWidth = MeasureText(ammo, 36);
        ShadowText(ammo, w - ammoWidth - 30, h - 90, 36, shooting.Magazine == 0 ? Color.Red : Color.RayWhite);
        ShadowText(name, w - MeasureText(name, 20) - 30, h - 114, 20, Color.LightGray);

        if (shooting.IsReloading)
        {
            const int barW = 120, barH = 6;
            int bx = cx - barW / 2, by = cy + 30;
            DrawRectangle(bx - 1, by - 1, barW + 2, barH + 2, new Color((byte)0, (byte)0, (byte)0, (byte)170));
            DrawRectangle(bx, by, (int)(barW * shooting.ReloadProgress), barH, Color.RayWhite);
            CenteredText("RELOADING", by + 12, 16, Color.RayWhite);
        }
        else if (shooting.Magazine == 0)
        {
            CenteredText(shooting.Reserve > 0 ? "Press R to reload" : "Out of ammo", cy + 30, 18, Color.Red);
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
            $"FPS {GetFPS()}  ({GetFrameTime() * 1000f:0.0} ms)   speed {DevTools.Speeds[DevTools.SpeedIndex].Name}",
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
