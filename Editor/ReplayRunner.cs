using System.Globalization;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--replay <file.relicrec> [--out folder] [--show]": plays a recording back exactly as it was played (Core/Recorder.cs).
/// In the background (the default) it saves, in Art/shots/replay_<name> unless told otherwise:
///   end.png           the last frame: what was on screen when F9 was pressed (or the crash happened)
///   last.png / .csv   a motion strip and a trace of the last 3 seconds (see ScenarioRunner)
///   replay_report.txt what the recording is, the story log, where the player ended up, any crash with its stack,
///                     and a fingerprint (the same every time the same recording is played on the same build)
/// "--show" plays it in a window at normal speed instead, to watch it.
/// </summary>
public static class ReplayRunner
{
    const int LastFrames = 180;   // 3 s at 60 fps of strip and trace before the end

    public static void Attach(EngineApp app, Recorder.Header header, string file, string? folder)
    {
        bool pictures = folder != null;
        if (folder != null) Directory.CreateDirectory(folder);
        Input.Headless = pictures;
        // In the background, skip the costly looks until the last 3 s are filmed: a long session replays much faster,
        // and they don't change play (a run with them off replays with them on to the same fingerprint).
        var looks = (DevTools.Shadows, DevTools.Foliage, DevTools.Ambience, GameSettings.PostProcessing);
        if (pictures) { DevTools.Shadows = DevTools.Foliage = DevTools.Ambience = false; GameSettings.PostProcessing = false; }
        var print = new Fingerprint();
        var strip = new ScenarioRunner.Strip();
        var trace = new ScenarioRunner.Trace();
        var report = new List<string>
        {
            $"Replay of {Path.GetFileName(file)}",
            $"Recorded {header.Created} ({header.Reason}), {header.Frames} frames, window {header.Width}x{header.Height}, seed {header.Seed}",
            header.Build == Recorder.BuildId ? "Build: the same one it was recorded with."
                : $"Build: DIFFERENT from the recording ({header.Build} then, {Recorder.BuildId} now). If the code changed, the replay may go differently.",
            $"Starts in {header.Start.GetValueOrDefault("level", "?")}" + (header.Start.ContainsKey("spawn") ? " at " + header.Start["spawn"] : ""),
            "",
        };

        void Finish(string how, Exception? error)
        {
            var game = app.CurrentScene as GameScene;
            if (pictures && app.Target != null)
            {
                var image = ScenarioRunner.Grab(app);
                ImageFormat(ref image, Raylib_cs.PixelFormat.UncompressedR8G8B8);
                ExportImage(image, Path.Combine(folder!, "end.png"));
                UnloadImage(image);
            }
            if (strip.Active) strip.Save(folder!, report);
            if (trace.Active) trace.Save(folder!, report);
            report.Add("");
            report.Add($"{how} at frame {Recorder.FrameIndex} of {header.Frames} ({Clock.Now:0.00} s of game time), in {app.CurrentScene?.GetType().Name ?? "nothing"}" +
                       (game != null ? $" ({game.LevelFile})" : ""));
            if (game?.TestPlayer is Player p)
                report.Add(string.Format(CultureInfo.InvariantCulture, "Player at {0:0.00} {1:0.00} {2:0.00}, moving {3:0.00} {4:0.00} {5:0.00}, {6}, health {7:0}",
                           p.Position.X, p.Position.Y, p.Position.Z, p.Velocity.X, p.Velocity.Y, p.Velocity.Z, p.State, p.Health));
            if (error != null) { report.Add(""); report.Add("CRASH: " + error); Environment.ExitCode = 1; }
            report.Add("");
            report.Add("Story log (last 15):");
            report.AddRange(StoryLog.Entries.TakeLast(15).Select(e => $"  {e.Time,8:0.00}s  {e.Text}"));
            report.Add("");
            report.Add($"Events (last 30 of {EventLog.Total}; all of them in events.csv):");
            report.AddRange(EventLog.Last(30).Select(e => "  " + EventLog.Line(e)));
            if (pictures) File.WriteAllLines(Path.Combine(folder!, "events.csv"), new[] { "frame,time,source,kind,detail" }.Concat(EventLog.Last(20000).Select(EventLog.Csv)));
            report.Add("");
            report.Add(Check(header));
            report.Add($"Replay fingerprint {print} over {print.Frames} frames of play (the same every time this recording plays on this build)");
            if (pictures) File.WriteAllLines(Path.Combine(folder!, "replay_report.txt"), report);
            foreach (var line in report.TakeLast(3)) Console.WriteLine(line);
        }

        app.AfterFrame = frame =>
        {
            if (app.CurrentScene is GameScene g && g.TestPlayer is Player p) print.Add(p);
            if (pictures && !strip.Active && Recorder.FrameIndex >= header.Frames - LastFrames)
            {
                (DevTools.Shadows, DevTools.Foliage, DevTools.Ambience, GameSettings.PostProcessing) = looks;
                strip.Start("last", 3, false, app.CurrentScene as GameScene);
                trace.Start("last");
            }
            if (strip.Active) strip.Capture(app, frame);
            if (trace.Active) trace.Capture(app.CurrentScene as GameScene);
        };
        app.OnReplayEnd = () => Finish("Ended", null);
        app.OnError = e => Finish("CRASHED", e);
    }

    /// <summary>
    /// Did the replay go the way the recording did? The recording kept the game's state twice a frame (Core/Recorder.cs);
    /// the first difference names the frame, the step (after the update / after physics) and what differed.
    /// </summary>
    static string Check(Recorder.Header header)
    {
        if (!Recorder.Checkable) return "Replay check: not possible (recorded before recordings kept state checks)";
        if (Recorder.Divergence is var (frame, time, step, differ, same))
        {
            // Settings changed for this replay (--set) that the recording didn't have: an expected difference, not a bug.
            var recorded = header.Start.Where(kv => kv.Key.StartsWith("set:")).ToDictionary(kv => kv.Key[4..], kv => kv.Value);
            var changed = Tunables.Changed().Where(kv => !recorded.TryGetValue(kv.Key, out var v) || v != kv.Value).Select(kv => $"{kv.Key}={kv.Value}").ToList();
            string why = changed.Count > 0 ? $" Settings differ from the recording ({string.Join(", ", changed)}): that changes play."
                       : header.Build != Recorder.BuildId ? " (A different build: changed code can do that.)"
                       : " Same build and settings, so something in the game isn't deterministic there.";
            if (changed.Count == 0 && header.Build == Recorder.BuildId) Environment.ExitCode = 1;   // a determinism bug
            return FormattableString.Invariant($"Replay check: WENT DIFFERENTLY at frame {frame} ({time:0.00} s), after the {step} step: {string.Join(", ", differ)} differed") +
                   (same.Length > 0 ? $"; {string.Join(", ", same)} still matched" : "") +
                   $". The {frame} frames before it matched exactly." + why;
        }
        return $"Replay check: EXACT - all {Recorder.CheckedFrames} checked frames matched the recording (player, others, event log and camera, after the update and after physics)";
    }
}
