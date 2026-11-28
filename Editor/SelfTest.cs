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
        app.AfterFrame = frame =>
        {
            Input.EndFakeFrame();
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
            File.WriteAllLines(Path.Combine(folder, "selftest_report.txt"), report);
            app.Quit();
        };
    }

    static IEnumerator<int> Run(EngineApp app, List<string> report, Action<string, bool, string> check, Action<string> snap)
    {
        void Check(string what, bool ok, string detail = "") => check(what, ok, detail);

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
        Check("Ammo pickup gives ammo", gun.Reserve == reserve + GameSettings.AmmoPickupAmount, $"{reserve} -> {gun.Reserve}");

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
        Check("Climbing wall kit: grab the lower ledge", p.State == PlayerState.Hanging && MathF.Abs(firstTop - 2.0f) < 0.05f, $"{p.State}, ledge top {firstTop:0.00}");
        Input.FakePress(GameActions.Jump);
        yield return 60;
        float secondTop = p.Ledge?.Bounds.Max.Y ?? 0f;
        Check("Climbing wall kit: hop up to the upper ledge", p.State == PlayerState.Hanging && MathF.Abs(secondTop - 3.8f) < 0.05f, $"{p.State}, ledge top {secondTop:0.00}");
        snap("selftest_5_wall");

        Check("The enemy is in the level", game.TestEnemies >= 1, $"{game.TestEnemies}");

        // Level exit with a cutscene line, then the next level
        p.TeleportTo(t.Exit + new Vector3(0, 0.05f, 0));
        yield return 20;
        Check("Level exit shows the cutscene screen", app.CurrentScene is LoadingScene, app.CurrentScene?.GetType().Name ?? "none");
        snap("selftest_6_cutscene");
        // Wait for the cutscene screen to finish (by the clock: a hidden window can run faster than 60 fps).
        double until = GetTime() + GameSettings.LoadingScreenTime + 10.0;
        while (app.CurrentScene is LoadingScene && GetTime() < until) yield return 10;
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

        double since = GetTime() - 5;
        bool Logged(string text) => StoryLog.Entries.Any(e => e.Time >= since && e.Text.Contains(text));
        IEnumerable<int> WaitFor(Func<bool> done, double seconds)
        {
            double end = GetTime() + seconds;
            while (!done() && GetTime() < end)
            {
                sp.Heal();   // the test is about the story pieces, not surviving the fight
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
        double fightEnd = GetTime() + 120;
        int shotsFired = 0, frame = 0;
        while (!Logged("Boat fight over") && GetTime() < fightEnd)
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
              zone != null && zone.Say != null && Ui.Focus == "bubble-say", zone == null ? "nothing placed" : $"typing: {Ui.Focus ?? "no"}");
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
            app.ChangeScene(() => new EditorScene());
            yield return 30;
            editor = app.CurrentScene as EditorScene;
            if (editor == null) yield break;
        }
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
