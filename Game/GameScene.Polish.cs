using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The game's presentation (Uncharted-style: the picture first, as little HUD as possible):
/// a fade in from black and a chapter title card when a level starts, a film look over the picture
/// (vignette, warm grade, faint grain), cinema bars during conversations, a pause menu on Esc, and a
/// HUD that only shows what matters right now: the crosshair while aiming, ammo while the gun is in
/// use, treasure when one is found, a key-hint row the first time you play.
/// </summary>
public sealed partial class GameScene
{
    float sceneTime;
    float letterbox;
    float crosshairAlpha, ammoAlpha, ammoShowTimer;
    int lastMagazine = -1;
    string lastWeapon = "";
    float treasureToast;
    static bool controlsShown;
    float controlsTimer;

    // ---------------------------------------------------------------- pause menu

    bool paused;
    bool showControls;
    int pauseIndex;

    /// <summary>The pause menu is open (the game is frozen).</summary>
    public bool Paused => paused;

    void SetPaused(bool on)
    {
        paused = on;
        showControls = false;
        pauseIndex = 0;
        Input.LockCursor(!on);
    }

    (string Label, Action Run)[] PauseItems()
    {
        var items = new List<(string, Action)>
        {
            ("Resume", () => SetPaused(false)),
            ("Restart from checkpoint", () => { SetPaused(false); Restart(); }),
            ("Controls", () => showControls = !showControls),
        };
        if (backToEditor != null) items.Add(("Back to the editor", () => EngineApp.Instance?.ChangeScene(backToEditor)));
        items.Add(("Quit the game", () => EngineApp.Instance?.Quit()));
        return items.ToArray();
    }

    void UpdatePauseMenu()
    {
        var items = PauseItems();
        if (Input.KeyPressed(KeyboardKey.Down) || Input.KeyPressed(KeyboardKey.S)) pauseIndex = (pauseIndex + 1) % items.Length;
        if (Input.KeyPressed(KeyboardKey.Up) || Input.KeyPressed(KeyboardKey.W)) pauseIndex = (pauseIndex + items.Length - 1) % items.Length;
        if (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)) items[pauseIndex].Run();
    }

    void DrawPauseMenu(int w, int h)
    {
        DrawRectangle(0, 0, w, h, new Color((byte)8, (byte)6, (byte)4, (byte)150));
        float x = w * 0.09f, y = h * 0.3f;
        HudStyle.Text(level.Name.Length > 0 ? level.Name : "Paused", x, y, 54, HudStyle.Ink, serif: true, italic: true);
        y += HudStyle.Px(78);
        DrawRectangle((int)x, (int)y, HudStyle.Px(260), Math.Max(1, HudStyle.Px(1.5f)), HudStyle.Fade(HudStyle.Gold, 0.8f));
        y += HudStyle.Px(26);
        var items = PauseItems();
        Vector2 mouse = Input.MousePosition;
        for (int i = 0; i < items.Length; i++)
        {
            float rowH = HudStyle.Px(48);
            var row = new Rectangle(x - HudStyle.Px(16), y, HudStyle.Px(420), rowH);
            if (CheckCollisionPointRec(mouse, row) && Input.RawMouseDelta.LengthSquared() > 0f) pauseIndex = i;
            bool on = i == pauseIndex;
            if (on)
            {
                DrawRectangleGradientH((int)row.X, (int)row.Y, (int)row.Width, (int)row.Height, HudStyle.Fade(HudStyle.Gold, 0.22f), HudStyle.Fade(HudStyle.Gold, 0f));
                DrawRectangle((int)row.X, (int)row.Y, Math.Max(2, HudStyle.Px(3)), (int)row.Height, HudStyle.Gold);
            }
            HudStyle.Text(items[i].Label, x + (on ? HudStyle.Px(8) : 0), y + HudStyle.Px(9), 28, on ? HudStyle.Ink : HudStyle.Dim, bold: on);
            if (CheckCollisionPointRec(mouse, row) && Input.MouseButtonPressed(MouseButton.Left)) items[i].Run();
            y += rowH + HudStyle.Px(4);
        }
        if (showControls) DrawControlsPanel(w * 0.52f, h * 0.3f);
        HudStyle.Text("Esc  resume", x, h - HudStyle.Px(70), 18, HudStyle.Fade(HudStyle.Dim, 0.8f));
    }

    static readonly (string Keys, string What)[] Controls =
    {
        ("W A S D", "Move (Shift: sprint)"),
        ("Space", "Jump · climb up · with a direction: leap"),
        ("C", "Let go"),
        ("Right mouse", "Aim"),
        ("Left mouse", "Shoot"),
        ("R", "Reload"),
        ("1  2  Q", "Weapons"),
        ("E", "Pick up"),
        ("Esc", "Menu"),
    };

    void DrawControlsPanel(float x, float y)
    {
        float rowH = HudStyle.Px(40);
        var panel = new Rectangle(x - HudStyle.Px(24), y - HudStyle.Px(20), HudStyle.Px(620), Controls.Length * rowH + HudStyle.Px(36));
        HudStyle.Panel(panel, 1f, 14f);
        foreach (var (keys, what) in Controls)
        {
            HudStyle.Text(keys, x, y, 20, HudStyle.Gold, bold: true);
            HudStyle.Text(what, x + HudStyle.Px(190), y, 20, HudStyle.Ink);
            y += rowH;
        }
    }

    // ---------------------------------------------------------------- per frame

    void UpdatePolish(float realDt)
    {
        sceneTime += realDt;
        controlsTimer += realDt;
        treasureToast = MathF.Max(0f, treasureToast - realDt);
        // (a cutscene draws its own cinema bars: the HUD's letterbox stays out of their way)
        letterbox = MathUtil.MoveTowardsF(letterbox, Hud.InConversation && !(story?.Busy ?? false) ? 1f : 0f, realDt * 2.2f);

        if (shooting != null && player != null)
        {
            Hud.Grenades = shooting.GrenadesLeft;
            // The crosshair only while aiming; ammo while the gun is in use, then it fades away.
            crosshairAlpha = MathUtil.MoveTowardsF(crosshairAlpha, shooting.IsAiming && player.CanUseWeapons ? 1f : 0f, realDt * 7f);
            string weapon = shooting.CurrentWeapon.Name;
            if (shooting.IsAiming || shooting.IsReloading || shooting.Magazine != lastMagazine || weapon != lastWeapon
                || shooting.Magazine == 0)
                ammoShowTimer = GameSettings.AmmoHudLinger;
            lastMagazine = shooting.Magazine;
            lastWeapon = weapon;
            ammoShowTimer -= realDt;
            ammoAlpha = MathUtil.MoveTowardsF(ammoAlpha, ammoShowTimer > 0f && player.CanUseWeapons ? 1f : 0f, realDt * 4f);
        }

        // Sprinting widens the view a touch (speed), aiming narrows it as before.
        float fovTarget = GameSettings.CameraFov + (player?.Sprinting == true ? GameSettings.CameraSprintFov : 0f);
        camera.BaseFov = MathUtil.Lerp(camera.BaseFov, fovTarget, MathUtil.Damp(4f, realDt));
    }

    /// <summary>Over the 3D picture, under the HUD: the film look (see HudStyle.FilmLook).</summary>
    void DrawFilmLook()
    {
        if (!GameSettings.FilmLook || PostProcess.Capturing != null) return;   // with post-processing it goes on after
        EndMode3D();
        HudStyle.FilmLook(GameSettings.VignetteStrength, GameSettings.ColorWarmth, Input.Headless ? 0f : GameSettings.FilmGrain);
        BeginMode3D(Camera);
    }

    // ---------------------------------------------------------------- the HUD

    void DrawPolishedHud(int w, int h)
    {
        HudStyle.Letterbox(letterbox);
        DrawDamageOverlay(w, h);
        if (!(story?.Busy ?? false))   // a cutscene shows only the picture and its lines
        {
            DrawCrosshair(w, h);
            DrawAmmo(w, h);
            DrawTreasureToast(w);
        }
        Hud.DrawSubtitle();
        DrawControlsHint(h);
        if (loadError != null) HudStyle.Text("Level failed to load: " + loadError, HudStyle.Px(24), HudStyle.Px(80), 20, HudStyle.Danger);
        if (!Input.CursorLocked && !paused && !(debugMenu?.IsOpen ?? false) && !Input.Headless)
        {
            HudStyle.Panel(new Rectangle(w / 2f - HudStyle.Px(130), h / 2f + HudStyle.Px(30), HudStyle.Px(260), HudStyle.Px(50)), 0.9f, 25f);
            HudStyle.Centered("Click to play", h / 2f + HudStyle.Px(40), 26, HudStyle.Ink, bold: true);
        }
        DrawTitleCard(w, h);
        DrawLevelFade(w, h);
    }

    void DrawCrosshair(int w, int h)
    {
        if (shooting == null || player == null || crosshairAlpha <= 0.01f) return;
        float cx = w / 2f, cy = h / 2f, a = crosshairAlpha;
        var ink = HudStyle.Fade(HudStyle.Ink, 0.9f * a);
        var shade = HudStyle.Fade(HudStyle.Shade, 0.45f * a);
        float gap = HudStyle.Px(5 + shooting.CurrentSpreadDegrees * 3f) + (1f - a) * HudStyle.Px(14);
        float len = HudStyle.Px(8), t = MathF.Max(1.5f, HudStyle.Px(2));
        foreach (var d in new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) })
        {
            Vector2 p0 = new Vector2(cx, cy) + d * gap, p1 = p0 + d * len;
            DrawLineEx(p0 + new Vector2(1, 1), p1 + new Vector2(1, 1), t + 1, shade);
            DrawLineEx(p0, p1, t, ink);
        }
        DrawCircleV(new Vector2(cx, cy), t * 0.8f, ink);
        if (shooting.HitMarkerTimer > 0f)
        {
            var red = HudStyle.Fade(HudStyle.Danger, MathF.Min(1f, shooting.HitMarkerTimer * 8f));
            float r0 = HudStyle.Px(6), r1 = HudStyle.Px(13);
            foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                DrawLineEx(new Vector2(cx, cy) + Vector2.Normalize(d) * r0, new Vector2(cx, cy) + Vector2.Normalize(d) * r1, t, red);
        }
        if (shooting.IsReloading)
        {
            // Reload: a thin ring fills round the crosshair.
            float r = HudStyle.Px(24);
            DrawRing(new Vector2(cx, cy), r - t, r, 0f, 360f, 48, HudStyle.Fade(HudStyle.Shade, 0.35f));
            DrawRing(new Vector2(cx, cy), r - t, r, -90f, -90f + 360f * shooting.ReloadProgress, 48, HudStyle.Fade(HudStyle.Ink, 0.95f));
        }
    }

    void DrawAmmo(int w, int h)
    {
        if (shooting == null || player == null || ammoAlpha <= 0.01f) return;
        float a = ammoAlpha;
        float right = w - HudStyle.Px(56), bottom = h - HudStyle.Px(64) + (1f - a) * HudStyle.Px(12);
        string mag = shooting.Magazine.ToString(), reserve = "/ " + shooting.Reserve;
        float rw = HudStyle.Measure(reserve, 24, bold: true), mw = HudStyle.Measure(mag, 52, bold: true);
        bool empty = shooting.Magazine == 0;
        bool low = shooting.Magazine <= shooting.CurrentWeapon.MagazineSize / 4;   // running low: the count warns before it's empty
        HudStyle.Text(reserve, right - rw, bottom - HudStyle.Px(32), 24, HudStyle.Fade(HudStyle.Dim, a), bold: true);
        HudStyle.Text(mag, right - rw - HudStyle.Px(8) - mw, bottom - HudStyle.Px(64), 52, HudStyle.Fade(low ? HudStyle.Danger : HudStyle.Ink, a), bold: true);
        if (Hud.Grenades >= 0)
        {
            string g = Hud.Grenades == 1 ? "1 GRENADE" : $"{Hud.Grenades} GRENADES";
            float gw = HudStyle.Measure(g, 13, bold: true, tracking: 2.5f);
            HudStyle.Text(g, right - gw, bottom - HudStyle.Px(110), 13, HudStyle.Fade(Hud.Grenades > 0 ? HudStyle.Dim : HudStyle.Danger, a), bold: true, tracking: 2.5f);
        }
        string name = shooting.CurrentWeapon.Name.ToUpperInvariant();
        float nw = HudStyle.Measure(name, 15, bold: true, tracking: 3f);
        HudStyle.Text(name, right - nw, bottom - HudStyle.Px(88), 15, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 3f);
        // A thin line under it all, like a brass plate edge.
        DrawRectangleGradientH((int)(right - HudStyle.Px(180)), (int)bottom, HudStyle.Px(180), Math.Max(1, HudStyle.Px(1.5f)),
                               HudStyle.Fade(HudStyle.Gold, 0f), HudStyle.Fade(HudStyle.Gold, 0.7f * a));
        if (empty && !shooting.IsReloading)
        {
            string hint = shooting.Reserve > 0 ? "Reload" : "Out of ammo";
            float x = right - HudStyle.Measure(hint, 18, bold: true) - (shooting.Reserve > 0 ? HudStyle.Px(40) : 0);
            if (shooting.Reserve > 0) HudStyle.KeyCap("R", right - HudStyle.Px(30), bottom + HudStyle.Px(26), 15, a);
            HudStyle.Text(hint, x, bottom + HudStyle.Px(14), 18, HudStyle.Fade(HudStyle.Danger, a), bold: true);
        }
    }

    void DrawTreasureToast(int w)
    {
        if (treasureToast <= 0f) return;
        float t = GameSettings.TreasureFoundMessageTime + 1f - treasureToast;   // seconds since found
        float slide = Math.Clamp(t / 0.35f, 0f, 1f);
        slide = 1f - (1f - slide) * (1f - slide) * (1f - slide);
        float a = Math.Clamp(treasureToast / 0.5f, 0f, 1f) * slide;
        float pw = HudStyle.Px(320), ph = HudStyle.Px(84);
        float x = w - pw - HudStyle.Px(36) + (1f - slide) * HudStyle.Px(60), y = HudStyle.Px(40);
        HudStyle.Panel(new Rectangle(x, y, pw, ph), a, 12f);
        DrawRectangle((int)x, (int)y, Math.Max(2, HudStyle.Px(3)), (int)ph, HudStyle.Fade(HudStyle.Gold, a));
        bool all = treasureCollected >= treasureTotal && treasureTotal > 0;
        HudStyle.Text(all ? "ALL TREASURE FOUND" : "TREASURE FOUND", x + HudStyle.Px(22), y + HudStyle.Px(14), 15, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 2.5f);
        HudStyle.Text($"{treasureCollected} of {treasureTotal}", x + HudStyle.Px(22), y + HudStyle.Px(38), 28, HudStyle.Fade(HudStyle.Ink, a), serif: true, italic: true);
        // A little sparkle where the gold edge meets the top.
        float spark = MathF.Max(0f, 1f - t * 1.5f);
        if (spark > 0f) DrawCircleV(new Vector2(x + HudStyle.Px(1.5f), y), HudStyle.Px(4 + 10 * spark), HudStyle.Fade(HudStyle.Gold, 0.5f * spark * a));
    }

    /// <summary>The first time you play: a row of key hints, bottom left, that fades after a while.</summary>
    void DrawControlsHint(int h)
    {
        if (controlsShown && controlsTimer > GameSettings.ControlsHintTime + 1f) return;
        float a = Math.Clamp((controlsTimer - 1.2f) / 0.6f, 0f, 1f) * Math.Clamp((GameSettings.ControlsHintTime - controlsTimer) / 1f, 0f, 1f);
        if (a <= 0.01f || Input.Headless) return;
        float x = HudStyle.Px(40), cy = h - HudStyle.Px(48);
        foreach (var (key, what) in new[] { ("WASD", "Move"), ("Space", "Jump / climb"), ("Shift", "Sprint"), ("Esc", "Menu") })
        {
            x += HudStyle.KeyCap(key, x, cy, 15, a) + HudStyle.Px(10);
            HudStyle.Text(what, x, cy - HudStyle.Px(11), 18, HudStyle.Fade(HudStyle.Ink, a));
            x += HudStyle.Measure(what, 18) + HudStyle.Px(30);
        }
    }

    /// <summary>
    /// The chapter card when a level starts: "CHAPTER 2" in small spaced capitals, the level's name large
    /// in an old-book italic, a thin gold rule. Fades in over the opening shot and away again.
    /// </summary>
    void DrawTitleCard(int w, int h)
    {
        if (!showTitleCard || level.Name.Length == 0 || Input.Headless) return;
        float t = sceneTime - 0.5f, total = GameSettings.TitleCardTime;
        if (t < 0f || t > total) return;
        float a = Math.Clamp(t / 0.9f, 0f, 1f) * Math.Clamp((total - t) / 1.1f, 0f, 1f);
        float rise = (1f - Math.Clamp(t / 1.2f, 0f, 1f)) * HudStyle.Px(10);
        int chapter = GameConfig.Current.Levels.IndexOf(levelFile) + 1;
        float y = h * 0.38f + rise;
        DrawRectangleGradientV(0, (int)(y - HudStyle.Px(80)), w, HudStyle.Px(110), HudStyle.Fade(HudStyle.Shade, 0f), HudStyle.Fade(HudStyle.Shade, 0.35f * a));
        DrawRectangleGradientV(0, (int)(y + HudStyle.Px(30)), w, HudStyle.Px(110), HudStyle.Fade(HudStyle.Shade, 0.35f * a), HudStyle.Fade(HudStyle.Shade, 0f));
        if (chapter > 0) HudStyle.Centered($"CHAPTER {chapter}", y - HudStyle.Px(40), 17, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 6f);
        HudStyle.Centered(level.Name, y - HudStyle.Px(6), 64, HudStyle.Fade(HudStyle.Ink, a), serif: true, italic: true);
        float lineW = HudStyle.Px(220) * Math.Clamp(t / 1.4f, 0f, 1f);
        DrawRectangleGradientH((int)(w / 2f - lineW), (int)(y + HudStyle.Px(78)), (int)lineW, Math.Max(1, HudStyle.Px(1.5f)), HudStyle.Fade(HudStyle.Gold, 0f), HudStyle.Fade(HudStyle.Gold, a));
        DrawRectangleGradientH((int)(w / 2f), (int)(y + HudStyle.Px(78)), (int)lineW, Math.Max(1, HudStyle.Px(1.5f)), HudStyle.Fade(HudStyle.Gold, a), HudStyle.Fade(HudStyle.Gold, 0f));
    }

    bool showTitleCard;

    /// <summary>Every level opens with a fade in from black (shorter after a restart).</summary>
    void DrawLevelFade(int w, int h)
    {
        if (Input.Headless) return;
        float len = fromRestart ? 0.5f : 1.2f;
        float a = 1f - Math.Clamp(sceneTime / len, 0f, 1f);
        if (a > 0f) DrawRectangle(0, 0, w, h, new Color((byte)0, (byte)0, (byte)0, (byte)(255 * a * a)));
    }
}
