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
    }

    static string Fmt(Vector3 v) => $"{v.X:0.0}, {v.Y:0.0}, {v.Z:0.0}";
}
