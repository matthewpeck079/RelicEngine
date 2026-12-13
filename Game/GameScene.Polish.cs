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
/// use (with "+30" in gold when a pickup adds rounds or grenades), treasure when one is found, a key-hint row the
/// first time you play.
/// </summary>
public sealed partial class GameScene
{
    float sceneTime;
    float letterbox;
    float crosshairAlpha, ammoAlpha, ammoShowTimer;
    int lastMagazine = -1, lastReserve = -1, lastGrenades = -1;
    string lastWeapon = "";
    int reserveGain, grenadeGain;               // what the last pickup added: "+30" beside the count (scenarios: game.reserveGainTimer)
    float reserveGainTimer, grenadeGainTimer;
    // Where the last shot that hit you came from: a red arc round the screen's centre points at the shooter
    // (scenarios: game.hitDirTimer, game.hitDirDegrees: 0 right, 90 straight behind the camera, 270 ahead).
    long hitSeen = -1;
    Vector3 hitFrom;
    float hitDirTimer, hitDirDegrees;
    float treasureToast;
    float lowHealth;   // 0..1 colour drained and picture darkened at low health (scenarios: game.lowHealth)
    static bool controlsShown;
    float controlsTimer;

    // ---------------------------------------------------------------- pause menu

    bool paused;
    bool showControls;
    int pauseIndex;
    bool showOptions;   // the Options page (Game/Prefs.cs): its own rows, Esc goes back to the menu
    int optionIndex;

    /// <summary>The pause menu is open (the game is frozen).</summary>
    public bool Paused => paused;

    // "Are you sure?" before what loses progress (restart, quit): No is picked first, Esc backs out.
    (string Ask, Action Run)? confirm;
    bool confirmYes;
    /// <summary>The pause menu is asking "are you sure?" (scenarios: game.Confirming).</summary>
    public bool Confirming => confirm != null;

    void SetPaused(bool on)
    {
        if (!on && showOptions) { showOptions = false; return; }   // Esc on the Options page: back to the menu
        if (!on && confirm != null) { confirm = null; return; }    // Esc on "are you sure?": back to the menu
        paused = on;
        showControls = false;
        pauseIndex = 0;
        Input.LockCursor(!on);
        audio?.SetPaused(on);   // the music and every sound hold still under the frozen game
    }

    void Ask(string question, Action run) { confirm = (question, run); confirmYes = false; showControls = showOptions = false; }

    (string Label, Action Run)[] PauseItems()
    {
        var items = new List<(string, Action)>
        {
            ("Resume", () => SetPaused(false)),
            ("Restart from checkpoint", () => Ask("Restart from the last checkpoint?", () => { SetPaused(false); Restart(); })),
            ("Controls", () => { showControls = !showControls; showOptions = false; }),
            ("Options", () => { showOptions = true; showControls = false; optionIndex = 0; }),
        };
        if (backToEditor != null) items.Add(("Back to the editor", () => EngineApp.Instance?.ChangeScene(backToEditor)));
        items.Add(("Quit the game", () => Ask("Quit the game? Progress since the last checkpoint is lost.", () => EngineApp.Instance?.Quit())));
        return items.ToArray();
    }

    void UpdatePauseMenu()
    {
        // Through actions (arrows / WASD, Enter / Space), so scenarios can drive the menu with "press".
        int down = (Input.IsPressed(GameActions.MoveBack) ? 1 : 0) - (Input.IsPressed(GameActions.MoveForward) ? 1 : 0);
        if (confirm is { } c)
        {
            if (down != 0 || Input.IsPressed(GameActions.MoveLeft) || Input.IsPressed(GameActions.MoveRight)) confirmYes = !confirmYes;
            if (Input.IsPressed(GameActions.Confirm)) { confirm = null; if (confirmYes) c.Run(); }
            return;
        }
        if (showOptions)
        {
            int n = Prefs.Rows.Length;
            optionIndex = (optionIndex + down + n) % n;
            int dir = (Input.IsPressed(GameActions.MoveRight) || Input.IsPressed(GameActions.Confirm) ? 1 : 0) - (Input.IsPressed(GameActions.MoveLeft) ? 1 : 0);
            if (dir != 0) Prefs.Step(optionIndex, dir);
            return;
        }
        var items = PauseItems();
        pauseIndex = (pauseIndex + down + items.Length) % items.Length;
        if (Input.IsPressed(GameActions.Confirm)) items[pauseIndex].Run();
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
            if (CheckCollisionPointRec(mouse, row) && Input.RawMouseDelta.LengthSquared() > 0f && !showOptions && confirm == null) pauseIndex = i;
            bool on = i == pauseIndex;
            if (on)
            {
                DrawRectangleGradientH((int)row.X, (int)row.Y, (int)row.Width, (int)row.Height, HudStyle.Fade(HudStyle.Gold, 0.22f), HudStyle.Fade(HudStyle.Gold, 0f));
                DrawRectangle((int)row.X, (int)row.Y, Math.Max(2, HudStyle.Px(3)), (int)row.Height, HudStyle.Gold);
            }
            HudStyle.Text(items[i].Label, x + (on ? HudStyle.Px(8) : 0), y + HudStyle.Px(9), 28, on ? HudStyle.Ink : HudStyle.Dim, bold: on);
            if (CheckCollisionPointRec(mouse, row) && Input.MouseButtonPressed(MouseButton.Left) && confirm == null) { showOptions = false; items[i].Run(); }
            y += rowH + HudStyle.Px(4);
        }
        if (showControls) DrawControlsPanel(w * 0.52f, h * 0.3f);
        if (showOptions) DrawOptionsPanel(w * 0.52f, h * 0.3f);
        if (confirm != null) DrawConfirmPanel(w * 0.52f, h * 0.3f);
        HudStyle.Text(showOptions ? "Up / Down  choose     Left / Right  change     Esc  back"
                      : confirm != null ? "Left / Right  choose     Enter  confirm     Esc  back" : "Esc  resume",
                      x, h - HudStyle.Px(70), 18, HudStyle.Fade(HudStyle.Dim, 0.8f));
    }

    /// <summary>"Are you sure?": the question and No / Yes (No first); hover picks, a click answers.</summary>
    void DrawConfirmPanel(float x, float y)
    {
        if (confirm is not { } c) return;
        float width = HudStyle.Px(560), btnW = HudStyle.Px(140), btnH = HudStyle.Px(46);
        HudStyle.Panel(new Rectangle(x - HudStyle.Px(24), y - HudStyle.Px(20), width + HudStyle.Px(48), HudStyle.Px(150)), 1f, 14f);
        HudStyle.Text(c.Ask, x, y, 22, HudStyle.Ink);
        Vector2 mouse = Input.MousePosition;
        for (int i = 0; i < 2; i++)
        {
            bool yes = i == 1;
            var b = new Rectangle(x + i * (btnW + HudStyle.Px(20)), y + HudStyle.Px(56), btnW, btnH);
            bool hover = CheckCollisionPointRec(mouse, b);
            if (hover && Input.RawMouseDelta.LengthSquared() > 0f) confirmYes = yes;
            bool on = confirmYes == yes;
            DrawRectangleRec(b, HudStyle.Fade(HudStyle.Gold, on ? 0.25f : 0.06f));
            if (on) DrawRectangle((int)b.X, (int)b.Y, Math.Max(2, HudStyle.Px(3)), (int)b.Height, HudStyle.Gold);
            HudStyle.Text(yes ? "Yes" : "No", b.X + HudStyle.Px(20), b.Y + HudStyle.Px(9), 24, on ? HudStyle.Ink : HudStyle.Dim, bold: on);
            if (hover && Input.MouseButtonPressed(MouseButton.Left)) { confirm = null; if (yes) c.Run(); return; }
        }
    }

    /// <summary>The Options page: one row per Prefs.Rows entry, "&lt; value &gt;" on the right. Mouse: hover picks a
    /// row, a click on the left or right half of the value steps it down or up.</summary>
    void DrawOptionsPanel(float x, float y)
    {
        float rowH = HudStyle.Px(44), width = HudStyle.Px(560);
        HudStyle.Panel(new Rectangle(x - HudStyle.Px(24), y - HudStyle.Px(20), width + HudStyle.Px(48), Prefs.Rows.Length * rowH + HudStyle.Px(36)), 1f, 14f);
        Vector2 mouse = Input.MousePosition;
        float valueX = x + width - HudStyle.Px(200);
        for (int i = 0; i < Prefs.Rows.Length; i++)
        {
            var row = new Rectangle(x - HudStyle.Px(12), y - HudStyle.Px(6), width + HudStyle.Px(24), rowH - HudStyle.Px(4));
            bool hover = CheckCollisionPointRec(mouse, row);
            if (hover && Input.RawMouseDelta.LengthSquared() > 0f) optionIndex = i;
            if (hover && Input.MouseButtonPressed(MouseButton.Left) && mouse.X >= valueX) Prefs.Step(i, mouse.X < valueX + HudStyle.Px(100) ? -1 : 1);
            bool on = i == optionIndex;
            if (on) DrawRectangleGradientH((int)row.X, (int)row.Y, (int)row.Width, (int)row.Height, HudStyle.Fade(HudStyle.Gold, 0.18f), HudStyle.Fade(HudStyle.Gold, 0f));
            HudStyle.Text(Prefs.Rows[i].Label, x, y, 22, on ? HudStyle.Ink : HudStyle.Dim, bold: on);
            string v = Prefs.Show(i);
            float vw = HudStyle.Measure(v, 22, bold: true);
            var arrow = HudStyle.Fade(HudStyle.Gold, on ? 1f : 0.4f);
            HudStyle.Text("<", valueX, y, 22, arrow, bold: true);
            HudStyle.Text(">", valueX + HudStyle.Px(190), y, 22, arrow, bold: true);
            HudStyle.Text(v, valueX + HudStyle.Px(100) - vw / 2f, y, 22, on ? HudStyle.Ink : HudStyle.Dim, bold: true);
            y += rowH;
        }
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
        if (player != null)
        {   // "One more hit": under LowHealthBelow the colour drains (half at once, all of it near 0); regen past it brings it back.
            float frac = player.Health / GameSettings.PlayerMaxHealth, below = MathF.Max(0.01f, GameSettings.LowHealthBelow);
            float target = !player.IsDead && frac < below ? 0.5f + 0.5f * (1f - frac / below) : 0f;
            lowHealth = MathUtil.MoveTowardsF(lowHealth, target, realDt * 2.5f);
        }

        if (shooting != null && player != null)
        {
            Hud.Grenades = shooting.GrenadesLeft;
            // The crosshair only while aiming; ammo while the gun is in use, then it fades away.
            crosshairAlpha = MathUtil.MoveTowardsF(crosshairAlpha, shooting.IsAiming && player.CanUseWeapons ? 1f : 0f, realDt * 7f);
            string weapon = shooting.CurrentWeapon.Name;
            // A pickup: the reserve (same gun: each has its own) or the grenades went up. Show what it gave.
            reserveGainTimer -= realDt;
            grenadeGainTimer -= realDt;
            if (weapon == lastWeapon && lastReserve >= 0 && shooting.Reserve > lastReserve)
            {
                reserveGain = shooting.Reserve - lastReserve;
                reserveGainTimer = GameSettings.AmmoGainTime;
                ammoShowTimer = GameSettings.AmmoHudLinger;
            }
            if (lastGrenades >= 0 && shooting.GrenadesLeft > lastGrenades)
            {
                grenadeGain = shooting.GrenadesLeft - lastGrenades;
                grenadeGainTimer = GameSettings.AmmoGainTime;
                ammoShowTimer = GameSettings.AmmoHudLinger;
            }
            lastReserve = shooting.Reserve;
            lastGrenades = shooting.GrenadesLeft;
            if (shooting.IsAiming || shooting.IsReloading || shooting.Magazine != lastMagazine || weapon != lastWeapon
                || shooting.Magazine == 0)
                ammoShowTimer = GameSettings.AmmoHudLinger;
            lastMagazine = shooting.Magazine;
            lastWeapon = weapon;
            ammoShowTimer -= realDt;
            ammoAlpha = MathUtil.MoveTowardsF(ammoAlpha, ammoShowTimer > 0f && player.CanUseWeapons ? 1f : 0f, realDt * 4f);
        }

        UpdateHitDirection(realDt);

        // Sprinting widens the view a touch (speed), aiming narrows it as before.
        float fovTarget = GameSettings.CameraFov + (player?.Sprinting == true ? GameSettings.CameraSprintFov : 0f);
        camera.BaseFov = MathUtil.Lerp(camera.BaseFov, fovTarget, MathUtil.Damp(4f, realDt));
        camera.FovKick = Juice.FovKick;   // a kill's punch in, a hit's jolt out (on top of aim, cover and climb)
    }

    /// <summary>Reads the enemies' "shot ... hit the player" events (only listens) and keeps the shooter's direction
    /// on screen: the angle round the centre, kept up to date as the camera turns.</summary>
    void UpdateHitDirection(float realDt)
    {
        if (hitSeen < 0) hitSeen = EventLog.Total;
        foreach (var e in EventLog.Since(hitSeen))
            if (e.Kind == "shot" && e.Detail == "hit the player" && Entities.FirstOrDefault(x => x.Name == e.Source) is Enemy en)
            {
                hitFrom = en.Position;
                hitDirTimer = GameSettings.HitDirectionTime;
            }
        hitSeen = EventLog.Total;
        hitDirTimer = MathF.Max(0f, hitDirTimer - realDt);
        if (player == null || hitDirTimer <= 0f) return;
        Vector3 f = Camera.Target - Camera.Position, to = hitFrom - player.Position;
        f.Y = 0f; to.Y = 0f;
        if (f.LengthSquared() < 1e-6f || to.LengthSquared() < 1e-6f) return;
        f = Vector3.Normalize(f);
        Vector3 right = Vector3.Cross(f, Vector3.UnitY);
        float x = Vector3.Dot(to, right), ahead = Vector3.Dot(to, f);
        hitDirDegrees = (MathF.Atan2(-ahead, x) * 180f / MathF.PI + 360f) % 360f;   // screen y points down: ahead is up
    }

    void DrawHitDirection(int w, int h)
    {
        if (hitDirTimer <= 0f || player == null || player.IsDead) return;
        float a = Math.Clamp(hitDirTimer / (GameSettings.HitDirectionTime * 0.5f), 0f, 1f);
        var c = new Vector2(w / 2f, h / 2f);
        float r = HudStyle.Px(240), t = HudStyle.Px(9);   // clear of his body round the centre
        DrawRing(c, r - t - HudStyle.Px(2), r + HudStyle.Px(2), hitDirDegrees - 24f, hitDirDegrees + 24f, 24, HudStyle.Fade(HudStyle.Shade, 0.35f * a));
        DrawRing(c, r - t, r, hitDirDegrees - 22f, hitDirDegrees + 22f, 24, HudStyle.Fade(HudStyle.Danger, 0.9f * a));
        DrawRing(c, r - t * 1.6f, r - t, hitDirDegrees - 8f, hitDirDegrees + 8f, 12, HudStyle.Fade(HudStyle.Danger, 0.9f * a));   // a point in the middle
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
        if (player is { IsDead: false }) Juice.DrawSuppression(w, h);
        if (!(story?.Busy ?? false))   // a cutscene shows only the picture and its lines
        {
            DrawHitDirection(w, h);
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
        float focal = h / 2f / MathF.Tan(Camera.FovY * MathF.PI / 360f);   // aim sway: the reticle sits where shots go
        cx += MathF.Tan(shooting.SwayYaw) * focal;
        cy -= MathF.Tan(shooting.SwayPitch) * focal;
        // On a living enemy the ticks go red and close in a little; blocked by cover they dim (an X shows where it'd stop).
        bool onTarget = shooting.TargetUnderCrosshair, blocked = shooting.AimBlocked;
        var ink = HudStyle.Fade(onTarget ? HudStyle.Danger : HudStyle.Ink, (blocked ? 0.35f : 0.9f) * a);
        var shade = HudStyle.Fade(HudStyle.Shade, 0.45f * a);
        float gap = HudStyle.Px(5 + shooting.CurrentSpreadDegrees * 3f) + (1f - a) * HudStyle.Px(14) - (onTarget ? HudStyle.Px(2) : 0f);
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
            // A hit: a small red X. A headshot: gold, popping in a touch big. A takedown: thicker and longer, growing out.
            var kind = shooting.LastHit;
            float r0 = HudStyle.Px(6), r1 = HudStyle.Px(13), mt = t;
            var col = HudStyle.Fade(HudStyle.Danger, MathF.Min(1f, shooting.HitMarkerTimer * 8f));
            if (kind == HitKind.Kill)
            {
                float grow = MathF.Min(1f, (1f - shooting.HitMarkerTimer / GameSettings.KillMarkerTime) * 4f);
                r1 = HudStyle.Px(10f + 10f * grow);
                mt = t * 1.8f;
                col = HudStyle.Fade(HudStyle.Danger, MathF.Min(1f, shooting.HitMarkerTimer * 6f));
            }
            else if (kind == HitKind.Head)
            {
                float pop = 1f + 0.4f * MathF.Max(0f, shooting.HitMarkerTimer / GameSettings.HitMarkerTime);
                r1 = HudStyle.Px(13f * pop);
                mt = t * 1.3f;
                col = HudStyle.Fade(HudStyle.Gold, MathF.Min(1f, shooting.HitMarkerTimer * 8f));
            }
            foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                DrawLineEx(new Vector2(cx, cy) + Vector2.Normalize(d) * r0, new Vector2(cx, cy) + Vector2.Normalize(d) * r1, mt, col);
        }
        if (blocked && Vector3.Dot(shooting.BlockedPoint - Camera.Position, Camera.Target - Camera.Position) > 0f)
        {
            // Where the barrel would really put the shot (Uncharted's blocked X): the camera sees over cover the gun can't.
            Vector2 s = GetWorldToScreenEx(shooting.BlockedPoint, Camera, w, h);
            float x = HudStyle.Px(5);
            var xc = HudStyle.Fade(HudStyle.Ink, 0.9f * a);
            DrawLineEx(s + new Vector2(-x, -x), s + new Vector2(x, x), t + 1, shade);
            DrawLineEx(s + new Vector2(-x, x), s + new Vector2(x, -x), t + 1, shade);
            DrawLineEx(s + new Vector2(-x, -x), s + new Vector2(x, x), t, xc);
            DrawLineEx(s + new Vector2(-x, x), s + new Vector2(x, -x), t, xc);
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
        GainText(reserveGain, reserveGainTimer, right, bottom - HudStyle.Px(30), 20, a);
        HudStyle.Text(mag, right - rw - HudStyle.Px(8) - mw, bottom - HudStyle.Px(64), 52, HudStyle.Fade(low ? HudStyle.Danger : HudStyle.Ink, a), bold: true);
        if (Hud.Grenades >= 0)
        {
            string g = Hud.Grenades == 1 ? "1 GRENADE" : $"{Hud.Grenades} GRENADES";
            float gw = HudStyle.Measure(g, 13, bold: true, tracking: 2.5f);
            HudStyle.Text(g, right - gw, bottom - HudStyle.Px(110), 13, HudStyle.Fade(Hud.Grenades > 0 ? HudStyle.Dim : HudStyle.Danger, a), bold: true, tracking: 2.5f);
            GainText(grenadeGain, grenadeGainTimer, right, bottom - HudStyle.Px(112), 15, a);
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

    /// <summary>"+30" in gold just right of a count, rising a little and fading over GameSettings.AmmoGainTime.</summary>
    static void GainText(int gain, float timer, float x, float y, float size, float a)
    {
        if (timer <= 0f || gain <= 0) return;
        float t = 1f - timer / GameSettings.AmmoGainTime;   // 0 just picked up .. 1 gone
        float fade = a * Math.Clamp(timer / 0.4f, 0f, 1f) * Math.Clamp(t / 0.08f, 0f, 1f);
        HudStyle.Text("+" + gain, x + HudStyle.Px(8), y - t * HudStyle.Px(10), size, HudStyle.Fade(HudStyle.Gold, fade), bold: true);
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
