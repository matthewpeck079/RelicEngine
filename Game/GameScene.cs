using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>Loads a level file, spawns the player and treasure, draws world + HUD.</summary>
public sealed class GameScene : Scene
{
    static readonly Color LedgeRim = new((byte)235, (byte)200, (byte)70, (byte)255);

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
    WorldLighting? lighting;
    float deathTimer;
    int targetTotal;
    int targetsDestroyed;
    bool showDebug = GameSettings.ShowDebugOnStart;
    bool showColliders;
    string? loadError;

    public GameScene(string levelFile)
    {
        this.levelFile = levelFile;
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
            level = LevelLoader.Load(levelFile);
        }
        catch (Exception ex)
        {
            loadError = ex.Message;
            level = new LevelData();
        }

        ClearColor = MathUtil.ParseHexColor(level.SkyColor, Color.SkyBlue);
        LevelLoader.BuildPhysics(level, world);

        horizon = ClearColor;
        skyTop = MathUtil.ParseHexColor(level.SkyTopColor, horizon);
        decor = new DecorRenderer(level.Decor, horizon);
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
        player = Add(new Player(world, camera, LevelLoader.ToVector3(level.PlayerSpawn), spawnYaw));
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

        // Developer menu (F3).
        var debugOptions = new List<DebugMenu.Option>();
        if (ambush != null)
        {
            var rpgAmbush = ambush;
            debugOptions.Add(new DebugMenu.Option("Skip to the RPG boat", () =>
            {
                waveDirector?.SkipToEnd();
                rpgAmbush.StartNow();
            }));
        }
        debugMenu = Add(new DebugMenu(debugOptions));

        Input.LockCursor(true);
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
            deathTimer += dt;
            if (deathTimer > GameSettings.DeathRestartTime)
                EngineApp.Instance?.ChangeScene(() => new GameScene(levelFile));
        }

        // Read the click now but capture the mouse after entities update,
        // so the click that captures the mouse doesn't also fire a shot.
        bool clicked = IsMouseButtonPressed(MouseButton.Left);
        bool clickToLock = !Input.CursorLocked && clicked && !(debugMenu?.IsOpen ?? false);
        if (Input.IsPressed(GameActions.ReleaseMouse)) Input.LockCursor(false);
        if (Input.IsPressed(GameActions.ToggleDebug)) showDebug = !showDebug;
        if (Input.IsPressed(GameActions.ToggleColliders)) showColliders = !showColliders;
        if (Input.IsPressed(GameActions.ReloadLevel))
            EngineApp.Instance?.ChangeScene(() => new GameScene(levelFile));
        if (Input.IsPressed(GameActions.NextLevel) && GameSettings.Levels.Length > 0)
        {
            int index = Array.IndexOf(GameSettings.Levels, levelFile);
            string next = GameSettings.Levels[(index + 1) % GameSettings.Levels.Length];
            EngineApp.Instance?.ChangeScene(() => new GameScene(next));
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
        foreach (var c in world.Colliders)
        {
            if (c.Owner != null || !c.Visible) continue; // entities with colliders draw themselves
            float radius = c.Bounds.Size.Length() * 0.5f + (c.Style == "tree" ? 7f : 0f); // canopies spread past the trunk
            if (Culling.InView(Camera, c.Bounds.Center, radius, drawDistance)) DrawCollider(c);
        }

        lighting?.SetSurface(Surface.None);
        decor?.Draw(Camera, drawDistance);

        if (showColliders)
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

    /// <summary>
    /// raylib's DrawCube is unlit, so fake simple lighting: three slightly different-sized
    /// cubes so the top, X sides and Z sides each show a different shade.
    /// Climbable boxes get a painted rim on their top edge, Uncharted-style.
    /// </summary>
    void DrawCollider(Collider c)
    {
        Surface surface = Surfaces.Parse(c.SurfaceName, c.Style);
        int seed = NatureRenderer.SeedFrom(c.Bounds.Center);

        // A Blender model named in the level (pillar, carved block, crate...) fills the box.
        if (c.Model.Length > 0 && ModelLibrary.DrawFitted(c.Model, c.Bounds, (seed & 1) == 1, surface: surface))
            return;

        switch (c.Style)
        {
            case "rock":
            {
                // Blender rock model stretched to the collision box; the old shapes if it's missing.
                if (!ModelLibrary.DrawFitted(ModelSets.RockFor(c.Bounds.Size, seed), c.Bounds, (seed & 1) == 1, surface: surface))
                {
                    lighting?.SetSurface(surface);
                    NatureRenderer.DrawRock(c.Bounds, c.Color, c.Climbable, seed);
                }
                break;
            }
            case "tree":
            {
                // Blender tree standing on the trunk box, as tall as the box (bark textured, leaves not).
                string model = ModelSets.Trees[(seed & 0x7fffffff) % ModelSets.Trees.Length];
                var basePos = new Vector3(c.Bounds.Center.X, c.Bounds.Min.Y, c.Bounds.Center.Z);
                if (!ModelLibrary.DrawToHeight(model, basePos, c.Bounds.Size.Y, seed % 360, doubleSided: true, surface: surface))
                {
                    lighting?.SetSurface(Surface.None); // the old shape tree is mostly leaves
                    NatureRenderer.DrawTree(c.Bounds, c.Color, seed);
                }
                break;
            }
            case "ruin":
                lighting?.SetSurface(surface);
                NatureRenderer.DrawRuin(c.Bounds, c.Color, c.Climbable, seed);
                break;
            default:
                lighting?.SetSurface(surface);
                DrawShadedBox(c);
                break;
        }
    }

    protected override void DrawTransparent3D(float alpha)
    {
        lighting?.End();
        decor?.DrawTransparent(Camera, DrawDistance);
    }

    static void DrawShadedBox(Collider c)
    {
        Vector3 center = c.Bounds.Center;
        Vector3 s = c.Bounds.Size;
        NatureRenderer.ShadedBox(c.Bounds, c.Color);

        if (c.Climbable)
        {
            var rimCenter = new Vector3(center.X, c.Bounds.Max.Y - 0.04f, center.Z);
            DrawCube(rimCenter, s.X + 0.02f, 0.08f, s.Z + 0.02f, LedgeRim);
        }
    }

    protected override void DrawHud()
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

        if (showDebug && player != null)
        {
            DrawFPS(w - 100, 20);
            var p = player.Position;
            var v = player.Velocity;
            ShadowText($"Level: {level.Name}", 20, 110, 20, Color.RayWhite);
            ShadowText($"State: {player.State}", 20, 134, 20, Color.RayWhite);
            ShadowText($"Pos:   {p.X:0.00}, {p.Y:0.00}, {p.Z:0.00}", 20, 158, 20, Color.RayWhite);
            ShadowText($"Vel:   {v.X:0.00}, {v.Y:0.00}, {v.Z:0.00}", 20, 182, 20, Color.RayWhite);
            ShadowText($"Ledge: {(player.Ledge == null ? "-" : player.Ledge.Tag)}", 20, 206, 20, Color.RayWhite);
        }
    }

    /// <summary>Uncharted-style health: the screen edges redden as you get hurt; no health bar.</summary>
    void DrawDamageOverlay(int w, int h)
    {
        if (player == null) return;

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
