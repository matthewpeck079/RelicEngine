using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "RelicEditor.exe --selftest folder": in a hidden window, builds a level from nothing in the editor
/// (with the same Add pictures and property switches a person uses), presses Play, then walks the
/// player through every story piece and writes what worked to selftest_report.txt (plus pictures).
/// </summary>
public static class SelfTest
{
    public static void Attach(EngineApp app, string folder)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        var report = new List<string> { $"Relic self-test  {DateTime.Now:yyyy-MM-dd HH:mm}", "" };
        int passed = 0, failed = 0;
        void Check(string what, bool ok, string detail = "")
        {
            report.Add($"{(ok ? "PASS" : "FAIL")}  {what}{(detail.Length > 0 ? "   [" + detail + "]" : "")}");
            if (ok) passed++; else failed++;
        }
        void Snap(string name)
        {
            if (app.Target is not Raylib_cs.RenderTexture2D t) return;
            var image = LoadImageFromTexture(t.Texture);
            ImageFlipVertical(ref image);
            ImageFormat(ref image, Raylib_cs.PixelFormat.UncompressedR8G8B8);
            ExportImage(image, Path.Combine(folder, name + ".png"));
            UnloadImage(image);
        }

        var script = Run(app, report, Check, Snap);
        int waitUntil = 30;
        bool finished = false;
        // Replay fingerprint: every frame of play, where the player is, how fast and in what state, folded into
        // one number (FNV-1a). Two runs of this test must print the same number, or something isn't repeatable.
        ulong print = 14695981039346656037UL;
        int printFrames = 0;
        void Fold(float v) { print = (print ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL; }
        app.AfterFrame = frame =>
        {
            Input.EndFakeFrame();
            if (!finished && app.CurrentScene is GameScene playing && playing.TestPlayer is Player pl)
            {
                Fold(pl.Position.X); Fold(pl.Position.Y); Fold(pl.Position.Z);
                Fold(pl.Velocity.X); Fold(pl.Velocity.Y); Fold(pl.Velocity.Z); Fold((int)pl.State);
                printFrames++;
            }
            if (finished || frame < waitUntil) return;
            bool more;
            try { more = script.MoveNext(); }
            catch (Exception e)
            {
                report.Add("FAIL  the test itself crashed: " + e.Message);
                failed++;
                more = false;
            }
            if (more) { waitUntil = frame + script.Current; return; }
            finished = true;
            Input.FakeDown.Clear();
            Ui.FakeMouse = null;
            report.Add("");
            report.Add($"{passed} passed, {failed} failed");
            report.Add($"Replay fingerprint {print:X16} over {printFrames} frames of play ({(Clock.Deterministic ? "fixed" : "real")} time; should match every run of this build on this machine)");
            File.WriteAllLines(Path.Combine(folder, "selftest_report.txt"), report);
            app.Quit();
        };
    }

    /// <summary>Changes the level directly (test setup), then lets the editor redraw it.</summary>
    static void Change(LevelData l, Action<LevelData> change)
    {
        change(l);
        (EngineApp.Instance?.CurrentScene as EditorScene)?.TestRebuild();
    }

    static IEnumerator<int> Run(EngineApp app, List<string> report, Action<string, bool, string> check, Action<string> snap)
    {
        void Check(string what, bool ok, string detail = "") => check(what, ok, detail);

        // ---- physics: a long move in one frame must not skip thin things
        {
            var w = new PhysicsWorld();
            w.Add(new Collider { Bounds = new Aabb(new Vector3(-5, -0.1f, -5), new Vector3(5, 0, 5)) });           // thin floor
            w.Add(new Collider { Bounds = new Aabb(new Vector3(3, 0, -5), new Vector3(3.05f, 3, 5)) });            // thin wall
            var fall = new Vector3(0, 8, 0);
            var fell = w.MoveBody(ref fall, new Vector3(0, -10f, 0), 0.35f, 1.8f);
            var run = new Vector3(0, 0.01f, 0);
            var ran = w.MoveBody(ref run, new Vector3(6f, 0, 0), 0.35f, 1.8f);
            Check("A fast fall lands on a thin floor", fell.Grounded && MathF.Abs(fall.Y) < 0.01f, $"y {fall.Y:0.00}");
            Check("A fast run stops at a thin wall", ran.HitX && run.X < 3f, $"x {run.X:0.00}");
        }

        // ---- the editor: build a level from a blank one
        var editor = app.CurrentScene as EditorScene;
        Check("The editor opens", editor != null);
        if (editor == null) yield break;
        report.Add("");
        report.Add("Building a level from nothing:");
        var t = editor.BuildSelfTestLevel(report);
        Check("Every piece came from the Add panel", !report.Any(l => l.StartsWith("FAIL  Add panel")));
        Check("Level check finds no problems", t.Problems.Count == 0, string.Join("; ", t.Problems));
        yield return 40;
        snap("selftest_1_editor");

        // ---- play it
        report.Add("");
        report.Add("Playing it:");
        editor.PlaySelfTest();
        yield return 60;
        var game = app.CurrentScene as GameScene;
        Check("Play opens the level in the game", game != null);
        if (game?.TestPlayer is not Player p || game.TestShooting is not PlayerShooting gun) yield break;
        snap("selftest_2_start");

        Check("The player starts at the player start", Vector2.Distance(new(p.Position.X, p.Position.Z), new(t.Spawn.X, t.Spawn.Z)) < 0.5f,
              $"at {Fmt(p.Position)}");
        Check("The player stands on the ground", p.State == PlayerState.Grounded && MathF.Abs(p.Position.Y) < 0.1f, $"{p.State}, y {p.Position.Y:0.00}");

        // Walk forward for a second
        Vector3 before = p.Position;
        Input.FakeDown.Add(GameActions.MoveForward);
        yield return 60;
        Input.FakeDown.Clear();
        yield return 10;
        float walked = Vector2.Distance(new(before.X, before.Z), new(p.Position.X, p.Position.Z));
        Check("The player can walk", walked > 1.5f, $"walked {walked:0.0} m");

        // Falling off sends you back to the last safe ground, not the start (Inbound Shovel)
        yield return 30;
        Vector3? safe = p.LastSafe;
        p.TeleportTo(new Vector3(p.Position.X, GameSettings.KillPlaneY - 5f, p.Position.Z));
        yield return 10;
        Check("Falling off puts you back on the last safe ground (with a little damage)",
              safe is Vector3 sv && Vector3.Distance(p.Position, sv) < 0.6f && p.Health < GameSettings.PlayerMaxHealth,
              safe is Vector3 sv2 ? $"back at {Fmt(p.Position)} (safe {Fmt(sv2)}), health {p.Health:0}" : "no safe ground remembered");
        p.Heal();
        yield return 30;

        // Ammo
        int reserve = gun.Reserve;
        p.TeleportTo(t.Ammo + new Vector3(0, 0.05f, 0));
        yield return 15;
        int expected = Math.Min(reserve + GameSettings.AmmoPickupAmount * gun.CurrentWeapon.MagazineSize, gun.CurrentWeapon.MaxReserve > 0 ? gun.CurrentWeapon.MaxReserve : int.MaxValue);
        Check("Ammo pickup gives ammo", gun.Reserve == expected, $"{reserve} -> {gun.Reserve}, expected {expected}");

        // Event zone with a subtitle
        p.TeleportTo(t.Zone + new Vector3(0, 0.05f, 0));
        yield return 15;
        Check("Event zone shows its subtitle", Hud.SubtitleShowing && Hud.Subtitle == t.ZoneText, $"\"{Hud.Subtitle}\"");
        snap("selftest_3_event_zone");

        // Checkpoint arch
        StoryState.ClearCheckpoint(game.LevelFile);
        p.TeleportTo(t.Arch + new Vector3(0, 0.05f, 0));
        yield return 15;
        var cp = StoryState.CheckpointFor(game.LevelFile);
        Check("Checkpoint arch saves a checkpoint", cp != null && Vector3.Distance(cp.Value, t.Arch) < 2f, cp is Vector3 c ? Fmt(c) : "none");

        // A plain block with the Climbable switch on
        p.TeleportTo(new Vector3(t.ClimbBlock.X, 0.4f, t.ClimbBlock.Z - 1f - 0.45f));
        p.FaceDirection(Vector3.UnitZ);
        yield return 10;
        Check("A block with Climbable on can be grabbed", p.State == PlayerState.Hanging, p.State.ToString());
        bool onLip = p.Ledge?.Style == LedgeLips.Style;
        float clear = (t.ClimbBlock.Z - 1f) - p.Position.Z;
        Check("...by the stone lip sticking out of it, body clear of the wall",
              onLip && clear >= GameSettings.LipDepth + GameSettings.PlayerRadius - 0.01f, $"{(onLip ? "lip" : "no lip")}, {clear:0.00} m out");
        snap("selftest_4_hanging");
        Input.FakePress(GameActions.Jump);
        yield return 90;
        Check("...and climbed on top of", p.State == PlayerState.Grounded && p.Position.Y > 1.9f, $"{p.State}, y {p.Position.Y:0.00}");

        // The same block with the switch off
        p.TeleportTo(new Vector3(t.PlainBlock.X, 0.4f, t.PlainBlock.Z - 1f - 0.45f));
        p.FaceDirection(Vector3.UnitZ);
        yield return 10;
        Check("A block with Climbable off can't be grabbed", p.State != PlayerState.Hanging, p.State.ToString());

        // Climbing wall kit: grab the lower ledge, hop to the upper one
        p.TeleportTo(new Vector3(t.Wall.X, 0.4f, t.Wall.Z - 1.0f - 0.45f));
        p.FaceDirection(Vector3.UnitZ);
        yield return 10;
        float firstTop = p.Ledge?.Bounds.Max.Y ?? 0f;
        Check("Climbing wall kit: grab the lower ledge", p.State == PlayerState.Hanging && MathF.Abs(firstTop - 2.5f) < 0.05f, $"{p.State}, ledge top {firstTop:0.00}");
        Input.FakePress(GameActions.Jump);
        yield return 60;
        float secondTop = p.Ledge?.Bounds.Max.Y ?? 0f;
        Check("Climbing wall kit: hop up to the upper ledge", p.State == PlayerState.Hanging && MathF.Abs(secondTop - 4.3f) < 0.05f, $"{p.State}, ledge top {secondTop:0.00}");
        snap("selftest_5_wall");

        Check("The enemy is in the level", game.TestEnemies >= 1, $"{game.TestEnemies}");

        // Level exit with a cutscene line, then the next level
        p.TeleportTo(t.Exit + new Vector3(0, 0.05f, 0));
        yield return 20;
        Check("Level exit shows the cutscene screen", app.CurrentScene is LoadingScene, app.CurrentScene?.GetType().Name ?? "none");
        snap("selftest_6_cutscene");
        // Wait for the cutscene screen to finish (by the clock: a hidden window can run faster than 60 fps).
        double until = Clock.Now + GameSettings.LoadingScreenTime + 10.0;
        while (app.CurrentScene is LoadingScene && Clock.Now < until) yield return 10;
        yield return 60;
        var next = app.CurrentScene as GameScene;
        Check("...then loads the next level", next?.LevelFile == t.ExitLevel, next?.LevelFile ?? app.CurrentScene?.GetType().Name ?? "none");
        snap("selftest_7_next_level");

        // ================================================================ a sea level from nothing
        report.Add("");
        report.Add("Building a sea level from nothing (enemy boats, RPG boat, rescue plane):");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) { Check("Back in the editor", false); yield break; }
        var seaProblems = editor.BuildSeaTestLevel(report);
        Check("Sea level: level check finds no problems", seaProblems.Count == 0, string.Join("; ", seaProblems));
        yield return 30;
        snap("selftest_8_sea_editor");
        editor.PlaySelfTest();
        yield return 60;
        var sea = app.CurrentScene as GameScene;
        Check("Sea level plays", sea != null && sea.LoadError == null, sea?.LoadError ?? "");
        if (sea?.TestPlayer is not Player sp) yield break;
        var director = sea.Entities.OfType<EnemyWaveDirector>().FirstOrDefault();
        var rpg = sea.Entities.OfType<RpgAmbush>().FirstOrDefault();
        var plane = sea.Entities.OfType<RescuePlane>().FirstOrDefault();
        Check("Sea level has water, enemy boats, the RPG boat and the plane", director != null && rpg != null && plane != null,
              $"boats {director != null}, rpg {rpg != null}, plane {plane != null}");
        if (director == null || rpg == null || plane == null) yield break;

        double since = Clock.Now - 5;
        bool Logged(string text) => StoryLog.Entries.Any(e => e.Time >= since && e.Text.Contains(text));
        IEnumerable<int> WaitFor(Func<bool> done, double seconds)
        {
            double end = Clock.Now + seconds;
            while (!done() && Clock.Now < end)
            {
                (app.CurrentScene as GameScene)?.TestPlayer?.Heal();   // the test is about the story pieces, not surviving
                yield return 10;
            }
        }

        foreach (int w in WaitFor(() => Logged("Enemy boat 1 sent"), 15)) yield return w;
        Check("An enemy boat sets off", Logged("Enemy boat 1 sent"), director.DebugStatus.Split('\n')[0]);
        foreach (int w in WaitFor(() => Logged("Enemy boat 1 stopped"), 60)) yield return w;
        Check("...and stops by the island with its crew", Logged("Enemy boat 1 stopped"), director.DebugStatus.Split('\n')[0]);
        snap("selftest_9_enemy_boat");

        // Fight them for real: aim the camera at the nearest enemy, hold Aim, press Fire.
        var cam = sea.TestCamera;
        int crew = 2;
        int stopsBefore = Juice.HitStops, shakesBefore = Juice.Shakes;
        Input.FakeDown.Add(GameActions.Aim);
        double fightEnd = Clock.Now + 120;
        int shotsFired = 0, frame = 0;
        while (!Logged("Boat fight over") && Clock.Now < fightEnd)
        {
            sp.Heal();
            if (gunFor(sea) is PlayerShooting sgun)
            {
                if (sgun.Reserve < 20) sgun.AddAmmo(60);
                if (sgun.Magazine == 0) Input.FakePress(GameActions.Reload);
            }
            var target = sea.Entities.OfType<Enemy>().Where(e => !e.IsDefeated)
                            .OrderBy(e => Vector3.Distance(e.Position, sp.Position)).FirstOrDefault();
            if (target != null)
            {
                float error = AimAt(cam, target.Position + new Vector3(0f, 1.1f, 0f));
                if (error < 0.03f && ++frame % 8 == 0)
                {
                    Input.FakePress(GameActions.Fire);
                    shotsFired++;
                }
            }
            yield return 1;
        }
        Input.FakeDown.Remove(GameActions.Aim);
        Check("Shooting the crew (aim + fire) ends the boat fight", Logged("Boat fight over") && director.Kills >= crew,
              $"{director.Kills} of {crew} killed with {shotsFired} shots");
        snap("selftest_9b_fight_won");
        Check("Hits freeze the game for a moment and takedowns shake the camera (juice)",
              Juice.HitStops > stopsBefore && Juice.Shakes > shakesBefore,
              $"{Juice.HitStops - stopsBefore} hit-stops, {Juice.Shakes - shakesBefore} shakes");

        foreach (int w in WaitFor(() => Logged("RPG boat stopped"), 90)) yield return w;
        Check("Then the RPG boat comes in and stops", Logged("RPG boat stopped"), rpg.DebugStatus.Split('\n')[0]);
        snap("selftest_10_rpg_boat");
        foreach (int w in WaitFor(() => Logged("Rescue plane landed") || Logged("Rocket hit"), 90)) yield return w;
        Check("Then the rescue plane flies in and lands", Logged("Rescue plane landed"), plane.DebugStatus);
        snap("selftest_11_plane");
        foreach (int w in WaitFor(() => Logged("Rocket fired"), 60)) yield return w;
        Check("The RPG gunner fires his rocket by himself", Logged("Rocket fired"), rpg.DebugStatus.Split('\n')[0]);
        foreach (int w in WaitFor(() => app.CurrentScene is LoadingScene, 20)) yield return w;
        Check("The rocket hit cuts to the cutscene", Logged("Rocket hit") && app.CurrentScene is LoadingScene, app.CurrentScene?.GetType().Name ?? "none");

        // ================================================================ start worlds and looks
        report.Add("");
        report.Add("New level start worlds and one-click looks:");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        for (int i = 0; i < EditorScene.Starts.Length; i++)
        {
            var problems = editor.NewFromStartForTest(i);
            yield return 30;
            snap($"selftest_start_{i + 1}");
            editor.PlaySelfTest();
            yield return 90;
            var g = app.CurrentScene as GameScene;
            var gp = g?.TestPlayer;
            Check($"Start world \"{EditorScene.Starts[i].Name}\": no problems, and it plays",
                  problems.Count == 0 && g != null && g.LoadError == null && gp != null && gp.State == PlayerState.Grounded,
                  problems.Count > 0 ? string.Join("; ", problems) : gp == null ? "no player" : $"{gp.State} at {Fmt(gp.Position)}");
            app.ChangeScene(() => new EditorScene());
            yield return 30;
            editor = app.CurrentScene as EditorScene;
            if (editor == null) yield break;
        }
        editor.NewFromStartForTest(1);
        bool looksOk = true;
        for (int i = 0; i < EditorScene.Looks.Length; i++) looksOk &= editor.ApplyLookForTest(i);
        Check("Every look applies in one click", looksOk, string.Join(", ", EditorScene.Looks.Select(l => l.Name)));

        // ================================================================ the editor, used with a mouse
        report.Add("");
        report.Add("Using the editor with the mouse (a pretend mouse: drag, click, scroll, right-drag):");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        editor.NewFromStartForTest(0);
        yield return 30;
        var lv = editor.TestLevel;
        var view = new Vector2(GetScreenWidth() / 2f, GetScreenHeight() * 0.45f);
        Ui.FakeMouse = view;
        yield return 3;

        IEnumerable<int> Drag(Vector2 from, Vector2 to, bool right = false)
        {
            Ui.FakeMouse = from;
            yield return 2;
            if (right) Ui.FakeRight = true; else Ui.FakeLeft = true;
            yield return 2;
            for (int k = 1; k <= 12; k++)
            {
                Ui.FakeMouse = Vector2.Lerp(from, to, k / 12f);
                yield return 1;
            }
            yield return 2;
            Ui.FakeLeft = false;
            Ui.FakeRight = false;
            yield return 3;
        }
        IEnumerable<int> Click(Vector2 at, bool right = false)
        {
            Ui.FakeMouse = at;
            yield return 2;
            if (right) Ui.FakeRight = true; else Ui.FakeLeft = true;
            yield return 2;
            Ui.FakeLeft = false;
            Ui.FakeRight = false;
            yield return 4;
        }
        Vector2 Mid(Raylib_cs.Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        bool Has(string key, out Vector2 at)
        {
            bool ok = editor!.Clickable.TryGetValue(key, out var r);
            at = ok ? Mid(r) : default;
            return ok;
        }

        // Slide the view by dragging the ground
        Vector3 groundPos = LevelLoader.ToVector3(lv.Boxes[0].Position);
        Vector3 focus0 = EditorSession.Focus;
        foreach (int f in Drag(view, view + new Vector2(240, 60))) yield return f;
        Check("Dragging the ground slides the view (and leaves the ground where it is)",
              Vector3.Distance(EditorSession.Focus, focus0) > 1f && LevelLoader.ToVector3(lv.Boxes[0].Position) == groundPos,
              $"view moved {Vector3.Distance(EditorSession.Focus, focus0):0.0} m");

        float dist0 = EditorSession.Distance;
        Ui.FakeMouse = view;
        Ui.FakeWheel = 2f;
        yield return 4;
        Check("Scrolling zooms in", EditorSession.Distance < dist0 * 0.8f, $"{dist0:0.0} -> {EditorSession.Distance:0.0} m");

        float yaw0 = EditorSession.Yaw;
        foreach (int f in Drag(view, view + new Vector2(180, 0), right: true)) yield return f;
        Check("Right-drag turns the view", MathF.Abs(EditorSession.Yaw - yaw0) > 0.3f, $"turned {MathF.Abs(EditorSession.Yaw - yaw0) * 57.3f:0} degrees");

        if (Has("camera:home", out var home)) foreach (int f in Click(home)) yield return f;
        Vector3 spawnPt = LevelLoader.ToVector3(lv.PlayerSpawn);
        Check("The house button goes back to the player start", Vector3.Distance(EditorSession.Focus, spawnPt + Vector3.UnitY) < 0.5f,
              $"looking at {Fmt(EditorSession.Focus)}");
        yield return 5;

        // Drag a Block from the bar into the level
        if (Has("tab:Build", out var buildTab)) foreach (int f in Click(buildTab)) yield return f;
        yield return 3;
        int boxes0 = lv.Boxes.Count;
        Vector2 drop = view + new Vector2(-120, 40);
        editor.TestGroundUnder(drop, out Vector3 dropPoint);
        if (Has("card:Block", out var blockCard)) foreach (int f in Drag(blockCard, drop)) yield return f;
        var block = lv.Boxes.Count > boxes0 ? lv.Boxes[^1] : null;
        Vector3 blockPos = block != null ? LevelLoader.ToVector3(block.Position) : Vector3.Zero;
        Check("Dragging a picture from the bar into the level places it there",
              block != null && Vector2.Distance(new(blockPos.X, blockPos.Z), new(dropPoint.X, dropPoint.Z)) < 1f
              && MathF.Abs(blockPos.Y - block.Size[1] / 2 - dropPoint.Y) < 0.05f,
              block == null ? "nothing placed" : $"at {Fmt(blockPos)}, mouse over {Fmt(dropPoint)}");
        snap("selftest_mouse_1_placed");

        foreach (int f in Click(view, right: true)) yield return f;
        Check("Right-click stops placing (back to the Hand)", editor.TestTool == Tool.Select, editor.TestTool.ToString());
        if (block == null) yield break;
        int blockIndex = lv.Boxes.Count - 1;

        // Click it: the bubble
        foreach (int f in Click(editor.ScreenOf(blockPos))) yield return f;
        yield return 3;
        bool bubble = Has("bubble:Climb", out var climbBtn);
        Check("Clicking a thing selects it and shows its bubble",
              editor.TestSelection.Contains(new Sel(Kind.Box, blockIndex)) && bubble);
        if (bubble) foreach (int f in Click(climbBtn)) yield return f;
        Check("The Climb button makes it climbable", block.Climbable);
        float size0 = block.Size[0];
        if (Has("bubble:Bigger", out var bigger)) foreach (int f in Click(bigger)) yield return f;
        Check("The Bigger button makes it bigger (and it stays on the ground)",
              block.Size[0] > size0 * 1.2f && MathF.Abs(block.Position[1] - block.Size[1] / 2 - dropPoint.Y) < 0.05f,
              $"{size0:0.0} -> {block.Size[0]:0.0} m");
        snap("selftest_mouse_2_bubble");

        // Drag it somewhere else: it slides over the ground
        Vector2 at = editor.ScreenOf(LevelLoader.ToVector3(block.Position));
        foreach (int f in Drag(at, at + new Vector2(200, 0))) yield return f;
        Vector3 moved = LevelLoader.ToVector3(block.Position);
        Check("Dragging a thing moves it along the ground",
              Vector3.Distance(moved, blockPos) > 1f && MathF.Abs(moved.Y - block.Size[1] / 2 - dropPoint.Y) < 0.05f,
              $"{Fmt(blockPos)} -> {Fmt(moved)}");

        // The overview map: clicking it moves the view there
        if (Has("map", out var mapMid))
        {
            var fBefore = EditorSession.Focus;
            var mr = editor.Clickable["map"];
            foreach (int f in Click(new Vector2(mr.X + 12, mr.Y + 12))) yield return f;
            Check("Clicking the overview map moves the view there", Vector3.Distance(fBefore, EditorSession.Focus) > 2f,
                  $"{Fmt(fBefore)} -> {Fmt(EditorSession.Focus)}");
            foreach (int f in Click(mapMid)) yield return f;
        }
        else Check("The overview map is on screen", false);

        // The title opens this level's settings
        if (Has("title", out var titleAt)) foreach (int f in Click(titleAt)) yield return f;
        Check("Clicking the level's name opens its settings", editor.TestDialog == "Level", editor.TestDialog);
        editor.TestCloseDialog();
        yield return 3;

        // The player start turns with the bubble's Turn button
        EditorSession.Selected = new Sel(Kind.Spawn, 0);
        yield return 4;
        float startYaw0 = lv.PlayerSpawnYawDegrees;
        if (Has("bubble:Turn", out var turnBtn)) foreach (int f in Click(turnBtn)) yield return f;
        Check("Turn turns the player start a quarter turn", MathF.Abs(((lv.PlayerSpawnYawDegrees - startYaw0) % 360 + 360) % 360 - 90f) < 0.5f,
              $"{startYaw0:0} -> {lv.PlayerSpawnYawDegrees:0} degrees");
        EditorSession.Selected = null;
        yield return 3;

        // An event: drag a Message in; it goes straight to typing; switch it to a checkpoint; Test it
        if (Has("tab:Story", out var storyTab)) foreach (int f in Click(storyTab)) yield return f;
        yield return 3;
        int boxes1 = lv.Boxes.Count;
        if (Has("card:Message", out var msgCard)) foreach (int f in Drag(msgCard, view + new Vector2(150, -20))) yield return f;
        yield return 3;
        var zone = lv.Boxes.Count > boxes1 ? lv.Boxes[^1] : null;
        Check("A Message dragged in goes straight to typing its words",
              zone != null && zone.Say != null && Ui.Focus == "bubble-say-0", zone == null ? "nothing placed" : $"typing: {Ui.Focus ?? "no"}");
        snap("selftest_mouse_3_message");
        Ui.StopTyping();
        yield return 3;
        if (zone == null) yield break;
        if (Has("event:Checkpoint", out var cpChip)) foreach (int f in Click(cpChip)) yield return f;
        Check("Clicking Checkpoint turns the Message into a checkpoint", zone.Checkpoint && zone.Say == null,
              LevelItems.EventSentence(zone));
        Vector3 zoneC = LevelLoader.ToVector3(zone.Position);
        if (Has("event:Test it", out var testIt)) foreach (int f in Click(testIt)) yield return f;
        yield return 60;
        Ui.FakeMouse = null;
        var tg = app.CurrentScene as GameScene;
        var tp = tg?.TestPlayer;
        Check("Test it starts the game right in front of the event",
              tp != null && Vector2.Distance(new(tp.Position.X, tp.Position.Z), new(zoneC.X, zoneC.Z)) < 6f,
              tp == null ? app.CurrentScene?.GetType().Name ?? "none" : $"player at {Fmt(tp.Position)}, event at {Fmt(zoneC)}");
        snap("selftest_mouse_4_test_it");

        // ---- Draw the map with the mouse
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        int drawStart = Array.FindIndex(EditorScene.Starts, st => st.Name == "Draw your own");
        editor.NewFromStartForTest(drawStart);
        yield return 30;
        lv = editor.TestLevel;
        Ui.FakeMouse = view;
        yield return 3;
        Check("\"Draw your own\" starts as drawn grass", lv.TileMap != null && lv.TileMap.Cells.Count > 100 && lv.Boxes.Count == 0,
              $"{lv.TileMap?.Cells.Count ?? 0} squares");
        if (lv.TileMap == null) yield break;
        if (Has("tool:Draw", out var drawTool)) foreach (int f in Click(drawTool)) yield return f;
        Check("The Draw tool is picked", editor.TestTool == Tool.Draw);
        if (Has("brush:Higher", out var higher)) foreach (int f in Click(higher)) yield return f;
        if (Has("size:2", out var size2)) foreach (int f in Click(size2)) yield return f;
        foreach (int f in Drag(view + new Vector2(-160, -130), view + new Vector2(160, -130))) yield return f;
        int raised = lv.TileMap.Cells.Count(c => c[2] >= 1);
        Check("Dragging with Higher raises the ground into a ledge", raised >= 6, $"{raised} squares raised one step");
        var ledgeBlocks = lv.TileMap.ToBoxes().Where(bx => bx.Position[1] + bx.Size[1] / 2 > lv.TileMap.BaseY + 0.9f).ToList();
        Check("Raised ground is solid and its edge climbable", ledgeBlocks.Count > 0 && ledgeBlocks.All(bx => bx.Climbable),
              $"{ledgeBlocks.Count} raised blocks");
        Check("Drawn ground looks natural: a smooth terrain mesh with grass and stones, not boxes",
              editor.TerrainTriangles > 2000 && lv.TileMap.Dressing().Count > 30,
              $"{editor.TerrainTriangles} triangles, {lv.TileMap.Dressing().Count} grass / stone pieces");
        int cellsBefore = lv.TileMap.Cells.Count;
        if (Has("brush:Remove", out var remove)) foreach (int f in Click(remove)) yield return f;
        foreach (int f in Drag(view + new Vector2(-60, -230), view + new Vector2(60, -230))) yield return f;
        Check("Dragging with Remove takes ground away", lv.TileMap.Cells.Count < cellsBefore, $"{cellsBefore} -> {lv.TileMap.Cells.Count} squares");
        snap("selftest_draw_1_editor");
        Ui.FakeMouse = null;
        editor.PlaySelfTest();
        yield return 90;
        var dg = app.CurrentScene as GameScene;
        var dp = dg?.TestPlayer;
        Check("The drawn map plays: the player stands on it", dp != null && dp.State == PlayerState.Grounded && MathF.Abs(dp.Position.Y - lv.TileMap.BaseY) < 0.1f,
              dp == null ? "no player" : $"{dp.State} at {Fmt(dp.Position)}");
        snap("selftest_draw_2_game");

        // ================================================================ newer tools: Find, the reach ruler, brushes, Alt+drag, conversations, recovery
        report.Add("");
        report.Add("Find, the reach ruler, better brushes, Alt + drag, conversations, bringing back unsaved work:");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        editor.NewFromStartForTest(0);
        yield return 20;
        lv = editor.TestLevel;
        view = new Vector2(GetScreenWidth() / 2f, GetScreenHeight() * 0.45f);
        Ui.FakeMouse = view;
        yield return 3;
        if (Has("tool:Hand", out var hand0)) foreach (int f in Click(hand0)) yield return f;   // (the Draw tool may still be out)

        // Find: one word finds things from every tab
        editor.TestFind("wall");
        yield return 6;
        var hits = editor.TestFindResults();
        Check("Find \"wall\" finds things in several tabs", hits.Select(h => h.Tab).Distinct().Count() >= 2 && hits.Count >= 3,
              string.Join(", ", hits.Take(6).Select(h => $"{h.Entry.Title} ({Palette.Tabs[h.Tab]})")));
        editor.TestFind("crate");
        yield return 6;
        var crateHit = editor.TestFindResults().FirstOrDefault();
        bool crateCard = Has("card:" + (crateHit.Entry?.Title ?? "?"), out var crateAt);
        int boxesF = lv.Boxes.Count, decorF = lv.Decor.Count;
        if (crateCard) foreach (int f in Drag(crateAt, view + new Vector2(-120, 40))) yield return f;
        yield return 4;
        Check("A Find result drags into the level like any picture",
              crateHit.Entry != null && lv.Boxes.Count + lv.Decor.Count > boxesF + decorF && editor.TestPaletteTab == crateHit.Tab,
              crateHit.Entry == null ? "nothing found" : $"{crateHit.Entry.Title} from {Palette.Tabs[crateHit.Tab]}, card {(crateCard ? "shown" : "not shown")}, "
              + $"{boxesF + decorF} -> {lv.Boxes.Count + lv.Decor.Count} things, tool {editor.TestTool}, tab {Palette.Tabs[editor.TestPaletteTab]}");
        editor.TestFind("");
        foreach (int f in Click(view, right: true)) yield return f;
        EditorSession.Selected = null;
        yield return 3;

        // The reach ruler
        Check("Reach: a 0.3 m step is walked up", EditorScene.ReachFor(0.3f, false).Kind == EditorScene.ReachKind.Walk);
        Check("Reach: a 1 m block is jumped onto", EditorScene.ReachFor(1.0f, false).Kind == EditorScene.ReachKind.Jump,
              $"jump reach {EditorScene.JumpReach:0.00} m");
        Check("Reach: a 2 m climbable block is grabbed and climbed", EditorScene.ReachFor(2.0f, true).Kind == EditorScene.ReachKind.Climb);
        Check("Reach: a 2 m block without Climb is too high", EditorScene.ReachFor(2.0f, false).Kind == EditorScene.ReachKind.NeedsClimb);
        Check("Reach: 3.5 m is too high even to grab", EditorScene.ReachFor(3.5f, true).Kind == EditorScene.ReachKind.TooHigh);
        int bi = lv.Boxes.Count;
        Change(lv, l => l.Boxes.Add(new BoxData { Position = new[] { 4f, 1f, 2f }, Size = new[] { 2f, 2f, 2f }, Color = "#8A8670" }));
        editor.TestPick(new Sel(Kind.Box, bi));
        yield return 4;
        var r1 = editor.TestReach;
        Check("Picking a 2 m block shows the ruler: 2.0 m, needs Climb", r1 is { } a1 && MathF.Abs(a1.Height - 2f) < 0.05f && a1.Kind == EditorScene.ReachKind.NeedsClimb,
              r1 is { } x1 ? $"{x1.Height:0.00} m, {x1.Kind}" : "no ruler");
        if (Has("bubble:Climb", out var climbBtn2)) foreach (int f in Click(climbBtn2)) yield return f;
        editor.TestPick(new Sel(Kind.Box, bi));
        yield return 4;
        var r2 = editor.TestReach;
        Check("...and with Climb on: grab and climb", r2 is { } a2 && a2.Kind == EditorScene.ReachKind.Climb, r2 is { } x2 ? $"{x2.Height:0.00} m, {x2.Kind}" : "no ruler");
        snap("selftest_new_1_reach");

        // Alt + drag leaves the original and moves a copy
        Vector2 blockScreen = editor.ScreenOf(new Vector3(4f, 2f, 2f));
        int boxesA = lv.Boxes.Count;
        editor.TestAltDrag = true;
        foreach (int f in Drag(blockScreen, blockScreen + new Vector2(160, 0))) yield return f;
        editor.TestAltDrag = false;
        Check("Alt + drag makes a copy and leaves the original where it was",
              lv.Boxes.Count == boxesA + 1 && MathF.Abs(lv.Boxes[bi].Position[0] - 4f) < 0.01f && MathF.Abs(lv.Boxes[^1].Position[0] - 4f) > 0.4f,
              $"{boxesA} -> {lv.Boxes.Count} blocks, copy at x {lv.Boxes[^1].Position[0]:0.0}");
        EditorSession.Selected = null;
        yield return 3;

        // Brushes on a drawn map: a quick stroke leaves no gaps; Level flattens; Smooth softens; big brushes are round
        int drawStart2 = Array.FindIndex(EditorScene.Starts, st => st.Name == "Draw your own");
        editor.NewFromStartForTest(drawStart2);
        yield return 20;
        lv = editor.TestLevel;
        if (lv.TileMap == null) yield break;
        if (Has("tool:Draw", out var drawTool2)) foreach (int f in Click(drawTool2)) yield return f;
        editor.TestSetBrush(Brush.Higher, 1);
        Vector2 s0 = view + new Vector2(-260, -60), s1 = view + new Vector2(260, -60);
        var c0 = editor.TestCellAt(s0);
        var c1 = editor.TestCellAt(s1);
        // One big jump of the mouse between two frames (a fast flick)
        Ui.FakeMouse = s0;
        yield return 2;
        Ui.FakeLeft = true;
        yield return 2;
        Ui.FakeMouse = s1;
        yield return 2;
        Ui.FakeLeft = false;
        yield return 3;
        var line = EditorScene.Line(c0, c1);
        var gridA = lv.TileMap.ToGrid();
        int lineRaised = line.Count(c => gridA.TryGetValue(c, out var v) && v.H >= 1);
        Check("A quick brush stroke leaves no gaps", line.Count > 6 && lineRaised == line.Count, $"{lineRaised} of {line.Count} squares on the line raised");
        // Level: start on the raised line, drag across low ground: it all comes up to that height
        editor.TestSetBrush(Brush.Level, 3);
        Vector2 lv0 = Vector2.Lerp(s0, s1, 0.5f), lv1 = lv0 + new Vector2(0, 120);
        var lc0 = editor.TestCellAt(lv0);
        foreach (int f in Drag(lv0, lv1)) yield return f;
        var gridB = lv.TileMap.ToGrid();
        var lc1 = editor.TestCellAt(lv1);
        Check("The Level brush flattens to the height where the stroke started",
              gridB.TryGetValue(lc0, out var hv0) && gridB.TryGetValue(lc1, out var hv1) && hv0.H == 1 && hv1.H == 1,
              $"start {(gridB.TryGetValue(lc0, out var q0) ? q0.H : -1)}, end {(gridB.TryGetValue(lc1, out var q1) ? q1.H : -1)}");
        // Smooth: a lone spike comes down
        var spike = (lc1.X + 6, lc1.Z);
        Change(lv, l => { var g = l.TileMap!.ToGrid(); g[spike] = (5, 0); l.TileMap.FromGrid(g); });
        editor.TestSetBrush(Brush.Smooth, 3);
        Vector2 spikeScreen = editor.ScreenOf(new Vector3((spike.Item1 + 0.5f) * lv.TileMap.CellSize, lv.TileMap.BaseY, (spike.Item2 + 0.5f) * lv.TileMap.CellSize));
        foreach (int f in Click(spikeScreen)) yield return f;
        int spikeAfter = lv.TileMap.ToGrid().TryGetValue(spike, out var sv3) ? sv3.H : -1;
        Check("The Smooth brush brings a spike down a step", spikeAfter is >= 0 and < 5, $"5 -> {spikeAfter}");
        Check("Big brushes are round", editor.TestBrushCount(7) is int n7 && n7 < 49 && n7 > 30, $"{editor.TestBrushCount(7)} squares in a size-7 brush");
        int builds0 = editor.TerrainBuilds;
        Change(lv, l => l.Boxes.Add(new BoxData { Position = new[] { 2f, 1f, 2f }, Size = new[] { 1f, 1f, 1f }, Color = "#8A8670" }));
        editor.TestRebuild();
        Check("Moving or adding things doesn't rebuild the drawn ground (only drawing does)", editor.TerrainBuilds == builds0,
              $"{editor.TerrainBuilds - builds0} rebuilds");
        if (Has("tool:Hand", out var handTool)) foreach (int f in Click(handTool)) yield return f;
        snap("selftest_new_2_brushes");

        // Conversations: several lines, one after another, with who's talking
        Hud.Clear();
        Hud.SayLines("Sully: Kid, look at this.\nNate: Is that what I think it is?\n\nSully: Only one way to find out.");
        string firstLine = Hud.Subtitle;
        int waiting = Hud.LinesWaiting;
        var (who, words) = Hud.Split(firstLine);
        for (int k = 0; k < 600 && Hud.Subtitle == firstLine; k++) Hud.Update(1f / 60f);
        Check("A conversation plays its lines one after another (blank rows skipped)",
              waiting == 2 && who == "Sully" && words == "Kid, look at this." && Hud.Subtitle.StartsWith("Nate:"),
              $"first \"{firstLine}\", then \"{Hud.Subtitle}\", {waiting} waiting");
        Check("Time in a line isn't a speaker", Hud.Split("Note: 12:30 sharp").Speaker == "Note" && Hud.Split("At 12:30 we go").Speaker == null);
        Hud.Clear();
        Hud.Say("The opening line, still being read.");
        Hud.SayWhenFree("A story zone's line.");
        string stillUp = Hud.Subtitle;
        for (int k = 0; k < 600 && Hud.Subtitle == stillUp; k++) Hud.Update(1f / 60f);
        Check("A story zone's line waits for the line showing to finish", stillUp.StartsWith("The opening") && Hud.Subtitle == "A story zone's line.",
              $"first \"{stillUp}\", then \"{Hud.Subtitle}\"");
        Hud.Clear();

        // Bringing back unsaved work: autosave newer than the file, then open the level again
        string? recoverFile = editor.TestLevelFiles().FirstOrDefault(f => f.StartsWith("test_level"));
        if (recoverFile != null)
        {
            editor.OpenForTest(recoverFile);
            yield return 5;
            var tl = editor.TestLevel;
            string oldName = tl.Name;
            Change(tl, l => l.Name = "Self-test: unsaved change");
            editor.TestMarkDirty();
            editor.TestAutosave();
            string auto = EditorScene.AutosavePath(recoverFile);
            File.SetLastWriteTime(auto, DateTime.Now.AddMinutes(5));
            editor.OpenForTest2(recoverFile);
            yield return 5;
            bool offered = editor.TestRecoverOffered != null;
            editor.TestRecover(true);
            yield return 3;
            Check("Unsaved changes are offered back when the level is opened again, and come back",
                  offered && editor.TestLevel.Name == "Self-test: unsaved change", offered ? editor.TestLevel.Name : "not offered");
            // Don't leave the test's change behind
            editor.OpenForTest2(recoverFile);
            yield return 3;
            if (editor.TestRecoverOffered != null) editor.TestRecover(false);
            Check("...and when it's turned down, the saved level stays and it isn't offered again",
                  editor.TestLevel.Name == oldName && !File.Exists(auto), editor.TestLevel.Name);
            foreach (var junk in Directory.GetFiles(Path.GetDirectoryName(auto)!, "unsaved_" + Path.GetFileNameWithoutExtension(recoverFile) + "_*.json"))
                File.Delete(junk);
        }

        // ================================================================ crumbling and collapses
        report.Add("");
        report.Add("Crumbling ledges and collapses (the Crumbling climb kit):");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        editor.NewFromStartForTest(0);
        yield return 10;
        var kitAt = new Vector3(0f, 0f, 8f);
        var kit = editor.PlaceForTest("Crumbling climb", kitAt);
        var kitLevel = editor.TestLevel;
        Check("The Crumbling climb kit goes in from the Kits tab", kit.Count == 8, $"{kit.Count} pieces");
        string towerName = kitLevel.Boxes.FirstOrDefault(b => b.Tag == "tower")?.Group ?? "";
        var kitProblems = editor.TestCheckLevel();
        Check("...and the level check is happy with it", kitProblems.Count == 0, string.Join("; ", kitProblems));
        EditorSession.Selection.Clear();
        yield return 20;
        snap("selftest_crumble_1_editor");
        editor.PlaySelfTest();
        yield return 60;
        var cg = app.CurrentScene as GameScene;
        var cp2 = cg?.TestPlayer;
        var crumbling = cg?.TestCrumbling;
        Check("The game finds the crumbling pieces", crumbling != null && crumbling.Count == 6, $"{crumbling?.Count ?? 0} pieces");
        if (cp2 == null || crumbling == null) yield break;

        // Ledge 1 holds you (creaking)...
        cp2.TeleportTo(new Vector3(kitAt.X - 1f, 0.4f, kitAt.Z - 1.0f - 0.45f));
        cp2.FaceDirection(Vector3.UnitZ);
        yield return 10;
        Check("Grab a crumbling ledge: it holds you, creaking", cp2.State == PlayerState.Hanging && crumbling.IsShaking("ledge 1") && !crumbling.HasFallen("ledge 1"),
              $"{cp2.State}, ledge top {cp2.Ledge?.Bounds.Max.Y ?? 0:0.00}");
        // ...and falls right after you hop up to the next one
        Input.FakePress(GameActions.Jump);
        // (Watch frame by frame: the next ledge gives way after a moment, so don't look too late.)
        bool reached = false, belowFell = false;
        for (int k = 0; k < 90 && !(reached && belowFell); k++)
        {
            yield return 1;
            reached |= cp2.State == PlayerState.Hanging && MathF.Abs((cp2.Ledge?.Bounds.Max.Y ?? 0) - 4.3f) < 0.05f;
            belowFell |= reached && crumbling.HasFallen("ledge 1");
        }
        Check("Hop up to the next ledge: the one below crumbles behind you", reached && belowFell,
              $"{(reached ? "reached ledge 2" : "didn't reach ledge 2")}, ledge 1 {(crumbling.HasFallen("ledge 1") ? "fell" : "still there")}");
        foreach (int w in WaitFor(() => Logged("Collapse: " + towerName), 5)) yield return w;
        Check("Grabbing ledge 2 sets the tower collapsing", Logged("Collapse: " + towerName), towerName);
        yield return 20;
        snap("selftest_crumble_2_falling");
        // Ledge 2 gives way while you hang there: you drop
        foreach (int w in WaitFor(() => crumbling.HasFallen("ledge 2"), 150)) yield return w;
        yield return 6;
        Check("A giving-way ledge falls while you hang from it, and you drop",
              crumbling.HasFallen("ledge 2") && cp2.LedgeLost >= 1 && cp2.State != PlayerState.Hanging, $"{cp2.State}, lost {cp2.LedgeLost} ledge(s)");
        foreach (int w in WaitFor(() => crumbling.FallenInGroup(towerName) == 3, 200)) yield return w;
        Check("The whole tower comes down, top first", crumbling.FallenInGroup(towerName) == 3, $"{crumbling.FallenInGroup(towerName)} of 3 down");
        yield return 60;
        snap("selftest_crumble_3_rubble");
        // F3 dev menu: put it all back and try again
        crumbling.Reset();
        cp2.Heal();
        cp2.TeleportTo(new Vector3(kitAt.X - 1f, 0.4f, kitAt.Z - 1.0f - 0.45f));
        cp2.FaceDirection(Vector3.UnitZ);
        yield return 10;
        Check("\"Put everything back\" (F3) rebuilds it to try the climb again",
              crumbling.Fallen == 0 && cp2.State == PlayerState.Hanging && MathF.Abs((cp2.Ledge?.Bounds.Max.Y ?? 0) - 2.5f) < 0.05f, $"{crumbling.Fallen} fallen, {cp2.State}");

        // ================================================================ Uncharted climbing moves
        report.Add("");
        report.Add("Uncharted-style climbing (the Climb tab): leaps, a drainpipe, a ladder, a swing bar, a rope:");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        editor.NewFromStartForTest(0);
        yield return 10;
        var tl2 = editor.TestLevel;
        tl2.Boxes.Add(new BoxData { Position = new[] { 0f, 2f, 10.5f }, Size = new[] { 16f, 4f, 1f }, Style = "ruin", Color = "#8A8670", Tag = "test wall" });
        int placedClimb = 0;
        float jumpBlock = EditorScene.JumpReach - 0.05f;   // the highest block the reach ruler calls "jump up"
        tl2.Boxes.Add(new BoxData { Position = new[] { 10f, jumpBlock / 2f, -16f }, Size = new[] { 2f, jumpBlock, 2f }, Color = "#8A8670", Tag = "jump block" });
        placedClimb += editor.PlaceForTest("Ledge", new Vector3(-2f, 2.2f, 9.75f)).Count;
        // (Looking at the wall, screen-right is -x: the handhold is to the right of the ledge, the pipe behind it.)
        placedClimb += editor.PlaceForTest("Handhold", new Vector3(-5f, 2.2f, 9.75f)).Count;
        placedClimb += editor.PlaceForTest("Drainpipe", new Vector3(-5f, 0f, 7.0f)).Count;
        placedClimb += editor.PlaceForTest("Ladder", new Vector3(6f, 0f, 9.94f)).Count;
        tl2.Boxes[^1].Size = new[] { 0.9f, 4f, 0.12f };
        tl2.Boxes[^1].Position = new[] { 6f, 2f, 9.94f };
        placedClimb += editor.PlaceForTest("Swing bar", new Vector3(-6f, 0f, 4f)).Count;
        placedClimb += editor.PlaceForTest("Rope swing", new Vector3(-12f, 0f, -4f)).Count;
        editor.TestRebuild();
        Check("Every Climb piece goes in from the Climb tab", placedClimb == 6, $"{placedClimb} of 6");
        EditorSession.Selection.Clear();
        yield return 20;
        snap("selftest_climb_1_editor");
        editor.PlaySelfTest();
        yield return 60;
        var ug = app.CurrentScene as GameScene;
        var up2 = ug?.TestPlayer;
        if (ug == null || up2 == null) { Check("The climbing level plays", false); yield break; }
        Check("The game finds the pipe, ladder, bar and rope", up2.Features.Count == 4, $"{up2.Features.Count}");
        ug.TestCameraFace(Vector3.UnitZ);

        // Side leap: hang on the ledge, hold D, jump: across to the handhold
        up2.TeleportTo(new Vector3(-3f, 0.4f, 9.05f));
        up2.FaceDirection(Vector3.UnitZ);
        yield return 10;
        bool hangA = up2.State == PlayerState.Hanging;
        Input.FakeDown.Add(GameActions.MoveRight);
        yield return 2;
        Input.FakePress(GameActions.Jump);
        bool onB = false;
        for (int k = 0; k < 90 && !onB; k++)
        {
            yield return 1;
            onB = up2.State == PlayerState.Hanging && MathF.Abs((up2.Ledge?.Bounds.Center.X ?? 0) + 5f) < 0.1f;
        }
        Input.FakeDown.Clear();
        Check("Hang + jump + D leaps sideways to the handhold", hangA && onB && up2.Leaps >= 1,
              $"{(hangA ? "hung on the ledge" : "didn't hang")}, {up2.State} at x {up2.Position.X:0.0}");
        snap("selftest_climb_2_side_leap");

        // Back leap: away from the wall onto the drainpipe behind
        Input.FakeDown.Add(GameActions.MoveBack);
        yield return 2;
        Input.FakePress(GameActions.Jump);
        bool onPipe = false;
        for (int k = 0; k < 90 && !onPipe; k++)
        {
            yield return 1;
            onPipe = up2.State == PlayerState.OnPole && up2.OnFeature?.Kind == ClimbFeature.Kinds.Pipe;
        }
        Input.FakeDown.Clear();
        Check("Hang + jump + S leaps back off the wall and grabs the drainpipe behind", onPipe, $"{up2.State} at {Fmt(up2.Position)}");
        snap("selftest_climb_3_pipe");
        // Climb up and slide down the pipe
        float pipeY0 = up2.Position.Y;
        ug.TestCameraFace(up2.Facing);
        Input.FakeDown.Add(GameActions.MoveForward);
        yield return 90;   // (the pipe_climb clip's own pace: 0.5 m/s)
        Input.FakeDown.Clear();
        float pipeY1 = up2.Position.Y;
        Check("W climbs up the pipe", up2.State == PlayerState.OnPole && pipeY1 > pipeY0 + 0.5f, $"{pipeY0:0.0} -> {pipeY1:0.0} m");
        Input.FakeDown.Add(GameActions.MoveBack);
        for (int k = 0; k < 200 && up2.State == PlayerState.OnPole; k++) yield return 1;
        Input.FakeDown.Clear();
        yield return 20;
        Check("S slides down it to the ground", up2.State == PlayerState.Grounded && up2.Position.Y < 0.2f, $"{up2.State}, y {up2.Position.Y:0.00}");

        // Ladder: walk into it, climb, step off at the top
        ug.TestCameraFace(Vector3.UnitZ);
        up2.TeleportTo(new Vector3(6f, 0.05f, 8.6f));
        up2.FaceDirection(Vector3.UnitZ);
        yield return 5;
        Input.FakeDown.Add(GameActions.MoveForward);
        bool onLadder = false;
        for (int k = 0; k < 60 && !onLadder; k++) { yield return 1; onLadder = up2.OnFeature?.Kind == ClimbFeature.Kinds.Ladder; }
        for (int k = 0; k < 900 && !(up2.State == PlayerState.Grounded && up2.Position.Y > 3.5f); k++) yield return 1;   // (ladder_climb as made: 0.43 m/s)
        Input.FakeDown.Clear();
        Check("Walk into a ladder, climb it, and step off onto the top", onLadder && up2.State == PlayerState.Grounded && up2.Position.Y > 3.9f,
              $"{(onLadder ? "climbed on" : "never got on")}, {up2.State} at y {up2.Position.Y:0.00}");

        // Swing bar: drop onto it, pump with W, jump off
        ug.TestCameraFace(Vector3.UnitZ);
        up2.TeleportTo(new Vector3(-6f, 3.6f + 0.25f - GameSettings.HangHandHeight, 4f));
        up2.FaceDirection(Vector3.UnitZ);
        bool onBar = false;
        for (int k = 0; k < 40 && !onBar; k++) { yield return 1; onBar = up2.State == PlayerState.Swinging && up2.OnFeature?.Kind == ClimbFeature.Kinds.Bar; }
        Input.FakeDown.Add(GameActions.MoveForward);
        yield return 90;
        snap("selftest_climb_4_swing");
        // Let go swinging forward, just past the bottom
        for (int k = 0; k < 200 && !(up2.Swing.Speed > 0.5f && up2.Swing.Angle > 0.05f && up2.Swing.Angle < 0.6f); k++) yield return 1;
        float swingAmp = up2.Swing.Speed;
        float barZ = up2.Position.Z;
        int leaps0 = up2.Leaps;
        Input.FakePress(GameActions.Jump);
        yield return 3;
        Input.FakeDown.Clear();
        bool flying = up2.State == PlayerState.Airborne && up2.Leaps > leaps0;
        for (int k = 0; k < 120 && up2.State != PlayerState.Grounded; k++) yield return 1;
        Check("Grab a swing bar, pump the swing, and jump off flying forward",
              onBar && flying && up2.Position.Z > barZ + 2.5f, $"{(onBar ? "swung" : "never grabbed")} ({swingAmp:0.0} rad/s), let go at z {barZ:0.0}, landed at z {up2.Position.Z:0.0}");

        // Rope: grab it mid-air and swing
        up2.TeleportTo(new Vector3(-12f, 5f - GameSettings.HangHandHeight, -4f));
        up2.FaceDirection(Vector3.UnitZ);
        bool onRope = false;
        for (int k = 0; k < 40 && !onRope; k++) { yield return 1; onRope = up2.State == PlayerState.Swinging && up2.OnFeature?.Kind == ClimbFeature.Kinds.Rope; }
        Input.FakeDown.Add(GameActions.MoveForward);
        float ropeSwing = 0f;   // the widest the swing gets (a moment's position could be mid-swing)
        for (int k = 0; k < 60; k++) { yield return 1; ropeSwing = MathF.Max(ropeSwing, MathF.Abs(up2.Position.Z - (-4f))); }
        Input.FakePress(GameActions.Jump);
        yield return 3;
        Input.FakeDown.Clear();
        Check("Grab a rope, swing on it, and jump off", onRope && ropeSwing > 0.3f && up2.State == PlayerState.Airborne,
              $"{(onRope ? "on the rope" : "never grabbed")}, swung {ropeSwing:0.0} m out, then {up2.State}");
        yield return 60;

        // ---- Uncharted-style running and jumping
        report.Add("");
        report.Add("Uncharted-style running and jumping:");
        ug.TestCameraFace(Vector3.UnitX);
        up2.TeleportTo(new Vector3(-16f, 0.05f, -12f));
        up2.FaceDirection(Vector3.UnitX);
        yield return 5;
        Input.FakeDown.Add(GameActions.MoveForward);
        Input.FakeDown.Add(GameActions.Run);
        // Up to full sprint (watching the speed: frames can be long in a hidden window), then jump.
        for (int k = 0; k < 60 && new Vector2(up2.Velocity.X, up2.Velocity.Z).Length() < GameSettings.RunSpeed - 0.3f; k++) yield return 1;
        Input.FakePress(GameActions.Jump);
        for (int k = 0; k < 10 && up2.State == PlayerState.Grounded; k++) yield return 1;
        for (int k = 0; k < 120 && up2.State != PlayerState.Grounded; k++) yield return 1;
        float leap = up2.LastJumpDistance;
        Input.FakeDown.Clear();
        Check("A sprinting jump carries far (long, floaty Uncharted leaps, about 6 m)", leap > 5f && leap < 8f, $"{leap:0.0} m");
        yield return 20;

        // The reach ruler is true in the game: a block it calls "jump up" can be jumped onto
        ug.TestCameraFace(Vector3.UnitZ);
        // (A jogging jump from just short of it: setting off takes 0.6 s and 2.1 m to reach the jog, so start that far back.)
        up2.TeleportTo(new Vector3(10f, 0.05f, -20.2f));
        up2.FaceDirection(Vector3.UnitZ);
        yield return 5;
        Input.FakeDown.Add(GameActions.MoveForward);
        yield return 36;
        Input.FakePress(GameActions.Jump);
        for (int k = 0; k < 90 && !(up2.State == PlayerState.Grounded && up2.Position.Y > jumpBlock - 0.05f); k++) yield return 1;
        Input.FakeDown.Clear();
        Check("The reach ruler is right: the tallest \"jump up\" block can be jumped onto", up2.Position.Y > jumpBlock - 0.05f,
              $"block {jumpBlock:0.00} m, feet at {up2.Position.Y:0.00} m");

        // Jump assist: a standing jump at a ledge a little too far still catches it
        ug.TestCameraFace(Vector3.UnitZ);
        up2.TeleportTo(new Vector3(-2f, 0.05f, 9.5f - GameSettings.PlayerRadius - 1.1f));
        up2.FaceDirection(Vector3.UnitZ);
        yield return 10;
        Input.FakePress(GameActions.Jump);
        bool caught = false;
        for (int k = 0; k < 60 && !caught; k++) { yield return 1; caught = up2.State == PlayerState.Hanging; }
        Check("Jump assist: a standing jump at a ledge 1.1 m away still catches it", caught, up2.State.ToString());

        // Landing roll: a big drop while running rolls out instead of stumbling
        up2.TeleportTo(new Vector3(-16f, 5f, -14f));
        up2.Velocity = new Vector3(6f, 0f, 0f);
        int rolls0 = up2.Rolls;
        for (int k = 0; k < 90 && up2.State != PlayerState.Grounded; k++) yield return 1;
        Check("Landing a big drop while running rolls out of it and keeps going", up2.Rolls > rolls0, $"{up2.Rolls - rolls0} roll(s)");
        Check("...and the landing kicks up dust", ug.TestDust is { Bursts: > 0 }, $"{ug.TestDust?.Bursts ?? 0} dust bursts");

        // ================================================================ foliage
        report.Add("");
        report.Add("Foliage (the Foliage tool and painted plants):");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        editor.NewFromStartForTest(0);
        yield return 20;
        var fview = new Vector2(GetScreenWidth() / 2f, GetScreenHeight() * 0.45f);
        Ui.FakeMouse = fview;
        yield return 3;
        if (Has("tool:Foliage", out var foliageTool)) foreach (int f in Click(foliageTool)) yield return f;
        Check("The Foliage tool is picked", editor.TestTool == Tool.Foliage);
        if (Has("foliage:Grass", out var grassKind)) foreach (int f in Click(grassKind)) yield return f;
        Check("Kinds of foliage can be mixed", EditorSession.FoliageKinds.SetEquals(new[] { "bush", "fern", "grass" }),
              string.Join(", ", EditorSession.FoliageKinds));
        if (Has("fsize:3", out var fsize)) foreach (int f in Click(fsize)) yield return f;
        foreach (int f in Drag(fview + new Vector2(-220, 40), fview + new Vector2(220, 40))) yield return f;
        int planted = editor.TestFoliageCount;
        Check("Dragging the Foliage brush grows plants", planted >= 12, $"{planted} plants");
        var bushes = editor.TestLevel.Foliage?.GetValueOrDefault("bush") ?? new List<float[]>();
        float closest = float.MaxValue;
        for (int i = 0; i < bushes.Count; i++)
            for (int j = i + 1; j < bushes.Count; j++)
                closest = MathF.Min(closest, new Vector2(bushes[i][0] - bushes[j][0], bushes[i][2] - bushes[j][2]).Length());
        Check("...spaced out naturally, not piled up", bushes.Count < 2 || closest > 0.9f, $"{bushes.Count} bushes, closest two {closest:0.0} m apart");
        Check("...and drawn as foliage", editor.TestFoliageRenderer?.Count == planted, $"{editor.TestFoliageRenderer?.Count ?? 0} drawn of {planted}");
        snap("selftest_foliage_1_painted");
        if (Has("foliage-erase", out var eraseMode)) foreach (int f in Click(eraseMode)) yield return f;
        foreach (int f in Drag(fview + new Vector2(-60, 40), fview + new Vector2(60, 40))) yield return f;
        Check("Erase takes plants away", editor.TestFoliageCount < planted, $"{planted} -> {editor.TestFoliageCount}");
        if (Has("foliage-paint", out var paintMode)) foreach (int f in Click(paintMode)) yield return f;
        EditorSession.FoliageKinds.Remove("grass");
        Ui.FakeMouse = null;
        int beforePlay = editor.TestFoliageCount;
        editor.PlaySelfTest();
        yield return 60;
        var fg = app.CurrentScene as GameScene;
        var fr = fg?.TestFoliage;
        Check("Painted foliage plays: drawn in a few instanced calls", fr != null && fr.Count == beforePlay && fr.DrawnLastFrame > 0
                                                                     && (!FoliageShading.InstancingOk || fr.CallsLastFrame < fr.DrawnLastFrame),
              fr == null ? "no foliage" : $"{fr.DrawnLastFrame} plants in {fr.CallsLastFrame} draw calls (instancing {(FoliageShading.InstancingOk ? "on" : "off")})");
        snap("selftest_foliage_2_game");

        // Foliage physics: walk through a plant, watch it bend aside, then wobble back upright.
        var plantAt = EditorSession.Level?.Foliage?.Values.SelectMany(v => v).OrderByDescending(p => p[3]).FirstOrDefault();
        if (fr != null && plantAt != null && fg?.TestPlayer is { } fp)
        {
            var plantPos = new Vector3(plantAt[0], plantAt[1], plantAt[2]);
            fp.TeleportTo(plantPos + new Vector3(-2.2f, 0.1f, 0.05f));
            fg.TestCameraFace(Vector3.UnitX);
            yield return 10;
            Input.FakeDown.Add(GameActions.MoveForward);
            float maxBend = 0f;
            for (int k = 0; k < 120 && fp.Position.X < plantPos.X + 1.6f; k++)
            {
                yield return 1;
                maxBend = MathF.Max(maxBend, fr.BendNear(plantPos, 0.3f));
            }
            Input.FakeDown.Clear();
            Check("Walking through a plant bends it aside (foliage physics)", maxBend > 0.08f, $"leaned {maxBend:0.00} m per m up at most");
            // Left alone it swings back past upright (a spring, not a snap) and settles.
            Vector2 first = fr.BendOfNearest(plantPos);
            bool overshot = false;
            for (int k = 0; k < 240; k++)
            {
                yield return 1;
                if (Vector2.Dot(fr.BendOfNearest(plantPos), first) < -1e-4f) overshot = true;
                if (overshot && fr.BendOfNearest(plantPos).Length() < 0.01f) break;
            }
            Check("...then springs back, wobbling past upright before it settles", overshot && fr.BendOfNearest(plantPos).Length() < 0.05f,
                  $"{(overshot ? "swung back past upright" : "no wobble")}, now {fr.BendOfNearest(plantPos).Length():0.000}");
            fr.Impulse(plantPos, 3f, 6f);
            yield return 2;
            Check("A blast (landing, shot) shakes the plants round it", fr.MovingCount > 0 && fr.BendNear(plantPos, 3f) > 0.01f,
                  $"{fr.MovingCount} plants moving");
            snap("selftest_foliage_3_physics");
        }

        // ================================================================ the real levels
        report.Add("");
        report.Add("The game's own levels:");
        app.ChangeScene(() => new EditorScene());
        yield return 30;
        editor = app.CurrentScene as EditorScene;
        if (editor == null) yield break;
        foreach (string file in editor.TestLevelFiles())
        {
            // Saving in the editor must keep everything: load, write the file text, read it back, compare.
            LevelData original;
            try { original = LevelLoader.Load(file); }
            catch (Exception e) { Check($"{file}: loads", false, e.Message); continue; }
            string before2 = LevelLoader.Snapshot(original);
            string after = LevelLoader.Snapshot(LevelLoader.FromSnapshot(LevelLoader.ToJson(original)));
            Check($"{file}: saving from the editor keeps everything", before2 == after,
                  before2 == after ? $"{original.Boxes.Count} boxes, {original.Decor.Count} scenery" : FirstDifference(before2, after));

            // Open it in the editor and press Play.
            editor.OpenForTest(file);
            yield return 20;
            editor.PlaySelfTest();
            yield return 90;
            var g = app.CurrentScene as GameScene;
            var gp = g?.TestPlayer;
            Check($"{file}: opens in the editor and plays", g != null && g.LoadError == null && gp != null && !gp.IsDead
                                                          && gp.State is PlayerState.Grounded or PlayerState.Hanging,
                  g?.LoadError ?? (gp == null ? "no player" : $"{gp.State} at {Fmt(gp.Position)}"));
            snap("selftest_level_" + Path.GetFileNameWithoutExtension(file));

            if (Path.GetFileName(file) == "test_level.json" && g != null && gp != null)
            {
                Check("Test level: lit by the lighting engine (sun shadows, post-processing)",
                      LightEngine.ShadowsActive && LightEngine.Shadow is { Ok: true, Rendered: true } && g.TestPost is { Ok: true },
                      $"shadow map {(LightEngine.Shadow?.Ok == true ? "ok" : "failed")}, post-processing {(g.TestPost?.Ok == true ? "on" : "off")}");
                Check("Test level: the camp's props are real physics, resting where they were put", g.TestProps is { Bodies.Count: 6, AwakeCount: 0 } pr && pr.FarthestMoved < 0.05f,
                      g.TestProps == null ? "no physics props" : $"{g.TestProps.Bodies.Count} props, {g.TestProps.AwakeCount} still moving, moved at most {g.TestProps.FarthestMoved:0.00} m");
                Check("Test level: its plants are painted foliage", g.TestFoliage is { Count: > 200 },
                      g.TestFoliage == null ? "no foliage" : $"{g.TestFoliage.Count} plants");
            }
            app.ChangeScene(() => new EditorScene());
            yield return 30;
            editor = app.CurrentScene as EditorScene;
            if (editor == null) yield break;
        }

        // ================================================================ the camera never changes what happens in play
        // The same fight twice, from the same seed and the same input: he stands in the combat range's corner with the
        // guards shooting at him, looks their way (the same yaw and pitch both times) and lobs a grenade. Once the view is
        // at its usual distance, pressed into the wall at his back (pulled in, rising and leaning over his head); once it's
        // asked in close (0.6 m), so no wall holds it. The throw goes by the view's yaw and pitch, so it must land in the
        // same place to the micrometre, and the guards, his health and the game's dice must come out the same: where the
        // view sits only changes the picture. (Its turn round him is off here: that changes the yaw, which steers him by
        // design.) Putting back the bug this guards (aim by the leaned picture, or one ulp off in it) fails it.
        report.Add("");
        report.Add("The camera never changes what happens in play:");
        var outcomes = new List<string>();
        var views = new List<(Vector3 At, float PulledIn)>();
        float turnDelayWas = GameSettings.CameraWallTurnDelay;
        GameSettings.CameraWallTurnDelay = 1e6f;
        foreach (int shot in new[] { 0, 1 })
        {
            Clock.Reseed(4242);
            app.ChangeScene(() => new GameScene("test_level.json"));
            yield return 30;
            if (app.CurrentScene is not GameScene fight || fight.TestPlayer is not Player fighter) { Check("The fight level plays", false); yield break; }
            fighter.TeleportTo(new Vector3(-61f, 0.05f, -24f));
            fighter.FaceDirection(Vector3.Normalize(new Vector3(-1f, 0f, 1f)));
            fight.TestCamera.Yaw = MathF.PI / 2f;   // looking west, at the guards: the view behind him is east, into the wall
            fight.TestCamera.Pitch = 0.2f;
            if (shot == 1) fight.TestCamera.Distance = 0.6f;
            float mostIn = 0f;
            for (int i = 0; i < 24; i++) { yield return 10; mostIn = MathF.Max(mostIn, fight.TestCamera.PulledIn); }
            Input.FakePress(GameActions.Grenade);
            yield return 40;
            string lob = fight.Entities.OfType<Grenade>().Select(g => $"{g.Position.X:0.000000} {g.Position.Y:0.000000} {g.Position.Z:0.000000}").FirstOrDefault() ?? "none";
            for (int i = 0; i < 24; i++) { yield return 10; mostIn = MathF.Max(mostIn, fight.TestCamera.PulledIn); }
            var guards = fight.Entities.OfType<Enemy>().Select(e => $"{e.Position.X:0.0000} {e.Position.Y:0.0000} {e.Position.Z:0.0000}");
            outcomes.Add($"grenade at {lob}; guards {string.Join(", ", guards)}; health {fighter.Health:0.00}; next die {Clock.Random.Next()}");
            views.Add((fight.TestCamera.Camera.Position, mostIn));
        }
        GameSettings.CameraWallTurnDelay = turnDelayWas;
        Check("...the two views were really different (one pressed into the wall at his back, one asked in close)",
              views[0].PulledIn > 1.5f && views[1].PulledIn < 0.1f,
              $"{Vector3.Distance(views[0].At, views[1].At):0.0} m apart, pulled in at most {views[0].PulledIn:0.00} and {views[1].PulledIn:0.00} m");
        Check("...and the fight came out the same: his grenade, the guards, his health, the dice", outcomes[0] == outcomes[1] && outcomes[0].Contains("health 100.00") == false,
              outcomes[0] == outcomes[1] ? outcomes[0] : $"{outcomes[0]}  vs  {outcomes[1]}");
    }

    static PlayerShooting? gunFor(GameScene g) => g.TestShooting;

    /// <summary>Turns the game camera a step toward a point; returns how far off it still is (radians).</summary>
    static float AimAt(ThirdPersonCamera cam, Vector3 target)
    {
        Vector3 d = Vector3.Normalize(target - cam.Camera.Position);
        Vector3 f = cam.Forward;
        float yawError = MathF.IEEERemainder(MathF.Atan2(-d.X, -d.Z) - MathF.Atan2(-f.X, -f.Z), MathF.Tau);
        float pitchError = MathF.Asin(Math.Clamp(d.Y, -1f, 1f)) - MathF.Asin(Math.Clamp(f.Y, -1f, 1f));
        cam.Yaw += yawError * 0.6f;
        cam.Pitch = Math.Clamp(cam.Pitch - pitchError * 0.6f, cam.MinPitch, cam.MaxPitch);
        return MathF.Abs(yawError) + MathF.Abs(pitchError);
    }

    static string FirstDifference(string a, string b)
    {
        int i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        int from = Math.Max(0, i - 40);
        return $"differs at {i}: ...{a.Substring(from, Math.Min(80, a.Length - from))} vs ...{b.Substring(from, Math.Min(80, b.Length - from))}";
    }

    static string Fmt(Vector3 v) => $"{v.X:0.0}, {v.Y:0.0}, {v.Z:0.0}";
}
