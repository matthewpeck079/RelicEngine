using System.Globalization;
using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// "--fuzz <level.json> [--seconds 120] [--seed 1] [--out folder]": a bot plays the level with random inputs
/// (running, turning, jumping, dropping, aiming and shooting, in random bursts) in the background, at full speed,
/// while rules that must always hold are checked every frame:
///   no crash                     no error escapes a frame
///   numbers stay numbers         the player's position and speed are never NaN or infinite
///   no flying off                speed stays under 80 m/s
///   not inside walls             standing or in the air, the body isn't inside something solid (6+ frames running)
///   falling ends                 not airborne for 12 s straight, and never far below the respawn height
/// The first broken rule stops the run, and the run is saved as fail.relicrec: "--replay" plays it back exactly
/// (it's the same bot, the same seed, the same frames). It's a fixed-time run, so the same level and seed always
/// play out the same way. Places where the bot pushed into something and stayed put for 8 s are listed as notes
/// (often a wall, sometimes a spot the player gets stuck in).
/// Results go in fuzz_report.txt (Art/shots/fuzz_<level>_<seed> by default). Exit code 1 if a rule broke.
/// </summary>
public static class FuzzRunner
{
    public static void Attach(EngineApp app, string level, float seconds, int seed, string folder, bool flowBot = false, bool profile = false,
                              List<float[]>? goals = null)
    {
        // "--flowbot": instead of random bursts, a bot that follows a flow field to every goal (Editor/FlowBot.cs).
        var flow = flowBot ? new FlowBot { ExtraGoals = goals ?? new() } : null;
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        // Nobody watches: skip the costly looks. They don't change play (a replay with them on gives the same fingerprint).
        // Profiling ("--profile") keeps them: the point is to measure the real thing.
        if (!profile)
        {
            DevTools.Shadows = DevTools.Foliage = DevTools.Ambience = false;
            GameSettings.PostProcessing = false;
        }
        Profiler.On = profile;
        var bot = new Random(seed * 7919 + 1);
        var report = new List<string> { $"Fuzz {level}, seed {seed}, {seconds:0} s of play", "" };
        var notes = new List<(Vector3 At, string Text)>();
        var visited = new HashSet<(int, int, int)>();
        var stateTime = new Dictionary<PlayerState, int>();
        double start = -1;
        string? broken = null;
        int brokenAt = -1, inside = 0, airborne = 0;
        float segment = 0f;
        Vector3 stuckFrom = Vector3.Zero; float stuckTime = 0f;
        bool finished = false;
        var print = new Fingerprint();

        void Break(string rule, Player? p)
        {
            if (broken != null) return;
            broken = rule + (p == null ? "" : string.Format(CultureInfo.InvariantCulture, " (player at {0:0.00} {1:0.00} {2:0.00}, moving {3:0.0} {4:0.0} {5:0.0}, {6})",
                     p.Position.X, p.Position.Y, p.Position.Z, p.Velocity.X, p.Velocity.Y, p.Velocity.Z, p.State));
            brokenAt = Clock.Frame;
        }

        void Finish()
        {
            if (finished) return;
            finished = true;
            Input.FakeDown.Clear();
            Input.FakeMouseDelta = Vector2.Zero;
            double played = start < 0 ? 0 : Clock.Now - start;
            if (broken != null)
            {
                string? path = Recorder.Save("fuzz: " + broken, folder, "fail.relicrec");
                report.Add($"FAILED after {played:0.0} s: {broken}");
                report.Add($"Replay it:  dotnet run -- --replay {path}");
                Environment.ExitCode = 1;
            }
            else
            {
                string? path = Recorder.Save("fuzz: passed", folder, "run.relicrec");
                report.Add($"PASSED: {played:0} s of play, no rule broken. Watch it:  dotnet run -- --replay {path} --show");
            }
            report.Add($"Replay fingerprint {print} over {print.Frames} frames of play (--replay of the saved run gives the same)");
            report.Add("");
            int total = Math.Max(1, stateTime.Values.Sum());
            report.Add("Time in each state: " + string.Join(", ", stateTime.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {100.0 * kv.Value / total:0}%")));
            report.Add($"Ground covered: {visited.Count} different 2 m squares.");
            report.Add($"Events: {EventLog.Counts(EventLog.Last(20000))}");
            if (flow != null) { report.Add(""); report.AddRange(flow.Report()); }
            if (profile)
            {
                var lines = Profiler.Report().ToList();
                File.WriteAllLines(Path.Combine(folder, "profile.txt"), new[] { $"Profile of {level}, {seconds:0} s played by the flow-field bot, every look on", "" }.Concat(lines));
                report.Add("");
                report.Add("Profile (all of it in profile.txt): " + lines[0]);
            }
            if (broken != null)
            {
                report.Add("");
                report.Add("Last 25 events before it stopped:");
                report.AddRange(EventLog.Last(25).Select(e => "  " + EventLog.Line(e)));
            }
            report.Add("");
            report.Add(notes.Count == 0 ? "No places where the bot got stuck." : "Pushed against something and didn't move for 8 s (walls, or spots to look at):");
            foreach (var (at, text) in notes.Take(15)) report.Add(string.Format(CultureInfo.InvariantCulture, "  {0,7:0.0} {1,6:0.0} {2,7:0.0}  {3}", at.X, at.Y, at.Z, text));
            File.WriteAllLines(Path.Combine(folder, "fuzz_report.txt"), report);
            Console.WriteLine(report[2]);
            app.Quit();
        }

        app.OnError = e => { Break("CRASH: " + e.Message, (app.CurrentScene as GameScene)?.TestPlayer); report.Add(e.ToString()); Finish(); };

        app.AfterFrame = frame =>
        {
            if (finished) return;
            if (app.CurrentScene is GameScene fg && fg.TestPlayer is Player fp) print.Add(fp);
            if (broken != null) { if (Clock.Frame >= brokenAt + 30) Finish(); return; }   // a moment more, to see what followed
            if (app.CurrentScene is not GameScene g || g.TestPlayer is not Player p) return;   // loading screens
            if (start < 0) start = Clock.Now;
            if (g.LoadError != null) { Break($"the level failed to load: {g.LoadError}", null); return; }
            if (Clock.Now - start >= seconds) { Finish(); return; }

            // ---- the rules
            if (!Finite(p.Position) || !Finite(p.Velocity)) Break("the player's position or speed stopped being a number", p);
            else if (p.Velocity.Length() > 80f) Break($"the player is moving at {p.Velocity.Length():0} m/s", p);
            else if (p.Position.Y < p.KillHeight - 20f) Break("the player fell far below the respawn height and didn't respawn", p);
            inside = p.State is PlayerState.Grounded or PlayerState.Airborne
                     && !g.TestWorld.IsBoxFree(p.Position + new Vector3(0f, 0.06f, 0f), GameSettings.PlayerRadius * 0.8f, GameSettings.PlayerHeight * 0.8f)
                ? inside + 1 : 0;
            if (inside >= 6) Break("the player's body is inside something solid", p);
            airborne = p.State == PlayerState.Airborne ? airborne + 1 : 0;
            if (airborne >= 12 * 60) Break("the player has been in the air for 12 s", p);

            // ---- what the bot has seen
            stateTime[p.State] = stateTime.GetValueOrDefault(p.State) + 1;
            visited.Add(((int)MathF.Floor(p.Position.X / 2f), (int)MathF.Floor(p.Position.Y / 2f), (int)MathF.Floor(p.Position.Z / 2f)));
            bool pushing = Input.FakeDown.Overlaps(new[] { GameActions.MoveForward, GameActions.MoveBack, GameActions.MoveLeft, GameActions.MoveRight });
            if (pushing && p.State == PlayerState.Grounded && Vector3.Distance(p.Position, stuckFrom) < 0.3f) stuckTime += Clock.Delta;
            else { stuckFrom = p.Position; stuckTime = 0f; }
            if (stuckTime > 8f)
            {
                if (!notes.Any(n => Vector3.Distance(n.At, p.Position) < 3f)) notes.Add((p.Position, $"stuck while {p.State}"));
                stuckTime = 0f;
            }

            if (flow != null) { flow.Step(g, p); return; }

            // ---- the bot: a new burst of intentions every 0.25-1.5 s, presses in between
            segment -= Clock.Delta;
            if (segment <= 0f)
            {
                segment = 0.25f + (float)bot.NextDouble() * 1.25f;
                Input.FakeDown.Clear();
                if (bot.NextDouble() < 0.75)
                {
                    if (bot.NextDouble() < 0.7) Input.FakeDown.Add(GameActions.MoveForward);
                    else if (bot.NextDouble() < 0.3) Input.FakeDown.Add(GameActions.MoveBack);
                    if (bot.NextDouble() < 0.3) Input.FakeDown.Add(bot.NextDouble() < 0.5 ? GameActions.MoveLeft : GameActions.MoveRight);
                    if (bot.NextDouble() < 0.5) Input.FakeDown.Add(GameActions.Run);
                }
                if (bot.NextDouble() < 0.1) Input.FakeDown.Add(GameActions.Aim);
                Input.FakeMouseDelta = new Vector2(((float)bot.NextDouble() * 2f - 1f) * (bot.NextDouble() < 0.3 ? 14f : 4f), ((float)bot.NextDouble() * 2f - 1f) * 1.5f);
            }
            if (bot.NextDouble() < 0.9 / 60) Input.FakePress(GameActions.Jump);
            if (bot.NextDouble() < 0.12 / 60) Input.FakePress(GameActions.Drop);
            if (Input.FakeDown.Contains(GameActions.Aim) && bot.NextDouble() < 2.0 / 60) Input.FakePress(GameActions.Fire);
            if (bot.NextDouble() < 0.1 / 60) Input.FakePress(GameActions.Interact);
            if (bot.NextDouble() < 0.1 / 60) Input.FakePress(GameActions.Reload);
            if (bot.NextDouble() < 0.05 / 60) Input.FakePress(GameActions.Grenade);
            if (p.IsDead) Input.FakeDown.Clear();
        };
    }

    static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
