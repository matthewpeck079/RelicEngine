using System.Globalization;
using System.Numerics;
using System.Reflection;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--scenario script.txt [--out folder]": plays a little script in a hidden window and saves what it was asked to
/// look at. It's a replay (fixed 1/60 s frames, seeded chance), so the same script gives the same pictures every time.
///
/// One command a line; # starts a comment. Times are in seconds, distances in meters.
///   level test_level.json       load a level (the first one is loaded before the script starts)
///   launcher                    open the launcher (as the first line: the script starts there instead of a level)
///   at 3 0.05 -2  |  at spawn   stand the player's feet here, still
///   face 0 1                    turn the player to face this way (x z)
///   camera 180 0.25 3           hold the camera this many degrees round the player (0 behind, 90 their left,
///                               180 in front, looking at the face), at this pitch and distance; it stays put
///                               in the world from then on, even when the player turns; "... hands" at the end:
///                               round the middle of the drawn body's fists instead (a rung, a pipe, a lip close up)
///   camera free                 back to the normal following camera
///   hold forward run            keep these held (forward back left right run jump drop aim fire reload interact,
///   release forward | all       or any GameActions name)
///   press jump                  press once
///   look 90 [down]              turn the camera with the mouse, degrees right (and down); look at x z: toward a point;
///                               look at x y z: the crosshair on that point (aim first: hold aim)
///   mouse dx dy frames          raw mouse movement: dx, dy pixels every frame for that many frames
///   wait 0.5                    let the game run
///   waitfor grounded 3          run until the player is in this state (grounded, airborne, hanging...), at most 3 s
///   shot name                   save a picture: name.png
///   record name every 3 [full] [frames]  start a motion strip: every 3rd frame (20 a second) cropped round the
///                               player, or the whole picture with "full"; "frames" also saves every one full size
///                               as name/f0000.png, f0001.png... (no 72-frame limit; GIFs: the MCP's film tool)
///   trace name                  start writing the player's state every frame to name.csv (position, velocity,
///                               state, what they stand on, keys held), with a summary in the report: time in each
///                               state, peak height, airtime, distance, top speed
///   stop                        finish the strip (name.png, every frame in rows with its time under it) and the trace;
///                               then strip.Flicker is its worst one-frame flash (expect strip.Flicker &lt; 2)
/// Checking (a scenario is then a test: any failed expect makes the run fail, with exit code 1):
///   get player.Position         write a value in the report (any name Editor/Probe.cs understands)
///   expect player.State == Hanging          == != &lt; &lt;= &gt; &gt;= on numbers; == != on names and text
///   expect player.Position.Y ~ 2.3 0.1      ~ is "about": within the tolerance after it (default 0.05)
///   expect count.Enemy == 0
///   waituntil player.State == Grounded 3    run until it's true, at most 3 s (a failed expect if it never is)
/// Seeing inside:
///   debugdraw on | off          rays, boxes, states and reasons drawn over the pictures (Core/DebugDraw.cs)
///   events name                 everything that happened since the scenario started (or the last "events") to
///                               name.csv: arrivals, state changes, damage, shots, zones, story lines (Core/EventLog.cs)
/// Tuning:
///   set JumpVelocity 8.2        change a GameSettings number from here on (Game/Tunables.cs); "--set Name=Value"
///   debug Enemy boats: End the boat fight   run an F3 menu story action (menu title: action; starts of names will do)
///                               on the command line does it from the start
/// Places: "at tag hull" stands the player on top of the first box tagged hull; "at spawn" at the level start.
/// Everything that happened, with where the player was, goes in scenario_report.txt.
/// </summary>
public static class ScenarioRunner
{
    const int SettleFrames = 30;   // after a level loads: fades, the camera catching up
    const int MaxTiles = 72;

    /// <summary>The level the script starts in, so the game can open straight into it.</summary>
    public static string? FirstLevel(string path)
        => Lines(path).Select(l => l.Words).FirstOrDefault(w => w[0] == "level" && w.Length > 1)?[1];

    /// <summary>A script whose first line is "launcher" starts in the launcher (Game/LauncherScene.cs), not a level.</summary>
    public static bool StartsInLauncher(string path) => Lines(path).FirstOrDefault().Words?[0] == "launcher";

    static IEnumerable<(int Number, string[] Words)> Lines(string path) => Parse(File.ReadAllLines(path));

    /// <summary>Script text into numbered commands (# comments and blank lines dropped, the command word lower-cased).</summary>
    internal static IEnumerable<(int Number, string[] Words)> Parse(IEnumerable<string> lines)
        => lines
            .Select((text, i) => (i + 1, text.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(l => l.Item2.Length > 0)
            .Select(l => (l.Item1, l.Item2.Select((w, k) => k == 0 ? w.ToLowerInvariant() : w).ToArray()));

    public static void Attach(EngineApp app, string scriptPath, string folder)
        => Start(app, Lines(scriptPath), $"Scenario {Path.GetFileName(scriptPath)}", folder, keepGoing: false);

    /// <summary>
    /// Runs commands as they come (a script file, or a live session's turns: Editor/PlaySession.cs). keepGoing: an
    /// error is reported and the next command runs (a live player), instead of stopping (a test). veto can refuse a
    /// command before it runs; onFinish runs just before the game quits.
    /// </summary>
    public static void Start(EngineApp app, IEnumerable<(int Number, string[] Words)> lines, string title, string folder, bool keepGoing,
                             List<string>? reportTo = null, Func<string[], string?>? veto = null, Action? onFinish = null)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        var report = reportTo ?? new List<string>();
        report.AddRange(new[] { title, "" });
        var strip = new Strip();
        var trace = new Trace();
        var script = Run(app, lines, folder, report, strip, trace, keepGoing, veto);
        int waitUntil = SettleFrames;
        bool finished = false;

        // Starting from a moment in a recording (--replay file --scenario script [--until frame]): play up to it fast
        // (the costly looks off: they don't change play), then the script runs from exactly that state.
        bool fromReplay = Recorder.State == Recorder.Mode.Playing;
        var looks = (DevTools.Shadows, DevTools.Foliage, DevTools.Ambience, GameSettings.PostProcessing);
        if (fromReplay)
        {
            DevTools.Shadows = DevTools.Foliage = DevTools.Ambience = false;
            GameSettings.PostProcessing = false;
            int frames = Recorder.Current?.Frames ?? 0;
            report.Add($"Starts from a recording ({Recorder.Current?.Reason}, {frames} frames), at frame {Recorder.HandOverAt?.ToString() ?? "its end"}" +
                       (Recorder.HandOverAt > frames ? $": NOTE it ends at {frames}, so it starts from its end" : ""));
            report.Add("");
        }

        void Finish(bool ok)
        {
            finished = true;
            Input.FakeDown.Clear();
            if (strip.Active) strip.Save(folder, report);
            if (trace.Active) trace.Save(folder, report);
            int expects = report.Count(l => l.Contains(" PASS ") || l.Contains(" FAIL ")), failedExpects = report.Count(l => l.Contains(" FAIL "));
            report.Add("");
            if (expects > 0) report.Add($"Expectations: {expects - failedExpects} passed, {failedExpects} failed.");
            report.Add(ok ? "Done." : "Stopped by an error.");
            if (!ok || failedExpects > 0) Environment.ExitCode = 1;
            File.WriteAllLines(Path.Combine(folder, "scenario_report.txt"), report);
            foreach (var line in report.Where(l => l.StartsWith("ERROR"))) Console.Error.WriteLine(line);
            onFinish?.Invoke();
            app.Quit();
        }

        app.AfterFrame = frame =>
        {
            Input.EndFakeFrame();
            if (finished) return;
            if (fromReplay)
            {
                if (Recorder.State == Recorder.Mode.Playing) return;      // still getting to the moment
                fromReplay = false;
                (DevTools.Shadows, DevTools.Foliage, DevTools.Ambience, GameSettings.PostProcessing) = looks;
                report.Add($"Reached the moment: frame {frame}, {Clock.Now:0.00} s in" +
                           (app.CurrentScene is GameScene at && at.TestPlayer is Player ap
                               ? FormattableString.Invariant($", player at {ap.Position.X:0.00} {ap.Position.Y:0.00} {ap.Position.Z:0.00}, {ap.State}") : ""));
                waitUntil = frame + 1;
                return;
            }
            if (strip.Active) strip.Capture(app, frame);
            if (trace.Active) trace.Capture(app.CurrentScene as GameScene);
            if (frame < waitUntil) return;
            bool more;
            try { more = script.MoveNext(); }
            catch (Exception e) { report.Add("ERROR  " + e.Message); Finish(false); return; }
            if (more) { waitUntil = frame + Math.Max(1, script.Current); return; }
            Finish(keepGoing || !report.Any(l => l.StartsWith("ERROR")));   // a live session reports errors as it goes
        };
    }

    static IEnumerator<int> Run(EngineApp app, IEnumerable<(int Number, string[] Words)> lines, string folder, List<string> report, Strip strip, Trace trace,
                                bool keepGoing, Func<string[], string?>? veto)
    {
        GameScene? Game() => app.CurrentScene as GameScene;
        Vector3 spawn = Game()?.TestPlayer?.Position ?? Vector3.Zero;
        long eventsFrom = Recorder.HandedOver ? 0 : EventLog.Total;   // jumped into a recording: what led up to the moment counts

        foreach (var (number, w) in lines)
        {
            if (veto?.Invoke(w) is string refused)
            {
                report.Add($"ERROR  line {number}: {refused}");
                if (keepGoing) continue;
                yield break;
            }
            string Where()
            {
                var p = Game()?.TestPlayer;
                return p == null ? "no player" : $"player at {p.Position.X:0.00} {p.Position.Y:0.00} {p.Position.Z:0.00}, {p.State}";
            }
            void Log(string what) => report.Add($"{Clock.Frame,6}  {Clock.Now,7:0.000}s  line {number,-3} {what,-34} {Where()}");
            int wait = 0;
            string? error = null;
            var game = Game();
            var player = game?.TestPlayer;

            switch (w[0])
            {
                case "level":
                    if (w.Length < 2) { error = "level needs a file name"; break; }
                    bool fresh = w.Length > 2 && w[2] == "fresh";   // "level x.json fresh": load it again even if it's open (a second take)
                    if (game?.LevelFile == w[1] && !fresh) { Log($"level {w[1]} (already open)"); break; }
                    string file = w[1];
                    app.ChangeScene(() => new GameScene(file));
                    yield return 2;
                    for (int i = 0; i < 600 && (Game()?.LevelFile != file || Game() == game); i++) yield return 1;
                    if (Game()?.LevelFile != file) { error = $"level {file} didn't open"; break; }
                    yield return SettleFrames;
                    spawn = Game()?.TestPlayer?.Position ?? spawn;
                    Log($"level {file}");
                    break;

                case "launcher":
                    if (app.CurrentScene is not LauncherScene)
                    {
                        app.ChangeScene(() => new LauncherScene());
                        yield return 2;
                    }
                    Log("launcher");
                    break;

                case "at":
                    if (player == null) { error = "no player here"; break; }
                    if (w.Length > 1 && w[1] == "spawn") player.TeleportTo(spawn);
                    else if (w.Length > 2 && w[1] == "tag")
                    {
                        var box = game!.TestLevel.Boxes.FirstOrDefault(b => b.Tag == w[2]);
                        if (box == null) { error = $"no box tagged {w[2]}"; break; }
                        var bb = box.Bounds();
                        player.TeleportTo(new Vector3((bb.Min.X + bb.Max.X) / 2f, bb.Max.Y + 0.05f, (bb.Min.Z + bb.Max.Z) / 2f));
                    }
                    else if (Numbers(w, 3) is float[] at) player.TeleportTo(new Vector3(at[0], at[1], at[2]));
                    else { error = "at needs x y z, spawn, or tag <name>"; break; }
                    Log(string.Join(' ', w));
                    wait = 1;
                    break;

                case "face":
                    if (player == null) { error = "no player here"; break; }
                    if (Numbers(w, 2) is not float[] dir) { error = "face needs x z"; break; }
                    player.FaceDirection(new Vector3(dir[0], 0f, dir[1]));
                    Log(string.Join(' ', w));
                    break;

                case "body":   // "body wade_full": another full-skeleton character plays the player's moves (films a companion)
                    if (player == null || w.Length < 2) { error = "body needs a model name (e.g. wade_full)"; break; }
                    player.BodyModel = w[1];
                    Log(string.Join(' ', w));
                    break;

                case "camera":
                    if (game == null || player == null) { error = "no game here"; break; }
                    if (w.Length > 1 && w[1] == "free") { game.ScriptCamera = null; game.ScriptFocus = null; Log("camera free"); break; }
                    // "... gun": round the middle of the held gun (close-ups of the hands on it); "... hands": round the
                    // middle of the drawn body's two fists (close-ups of the hands on a rung, a pipe, a lip); "... head": his eyes' height
                    // standing (face close-ups); else the player
                    bool onGun = w[^1] == "gun", onHands = w[^1] == "hands", onHead = w[^1] == "head";
                    game.ScriptFocus = onGun ? () => { var (b, a) = player.DrawnGun(player.Position); return b + a * (player.GunLength > 0.45f ? 0.35f : 0.05f); }
                                     : onHands ? () => player.DrawnHands ?? player.Position + new Vector3(0f, 1.6f, 0f)
                                     : onHead ? () => player.Position + new Vector3(0f, 1.68f, 0f) : null;
                    string[] cw = onGun || onHands || onHead ? w[..^1] : w;
                    if (Numbers(cw, 1) is not float[] cam) { error = "camera needs degrees [pitch] [distance], or free"; break; }
                    float pitch = cw.Length > 2 && Numbers(cw, 2) is float[] c2 ? c2[1] : game.TestCamera.Pitch;
                    float distance = cw.Length > 3 && Numbers(cw, 3) is float[] c3 ? c3[2] : game.TestCamera.Distance;
                    // The direction the camera looks: the player's facing turned round by this much.
                    float look = MathF.Atan2(player.Facing.X, player.Facing.Z) + cam[0] * MathF.PI / 180f;
                    game.ScriptCamera = (MathF.Atan2(-MathF.Sin(look), -MathF.Cos(look)), pitch, distance);
                    Log(string.Join(' ', w));
                    wait = 20;   // let the camera swing round and settle before anything is filmed
                    break;

                case "hold":
                case "press":
                    foreach (string name in w.Skip(1))
                    {
                        if (ActionName(name) is not string action) { error = $"no action called {name}"; break; }
                        if (w[0] == "hold") Input.FakeDown.Add(action); else Input.FakePress(action);
                    }
                    Log(string.Join(' ', w));
                    wait = 1;
                    break;

                case "release":
                    if (w.Length > 1 && w[1] == "all") Input.FakeDown.Clear();
                    else foreach (string name in w.Skip(1))
                        if (ActionName(name) is string action) Input.FakeDown.Remove(action);
                        else { error = $"no action called {name}"; break; }
                    Log(string.Join(' ', w));
                    break;

                case "wait":
                    if (Numbers(w, 1) is not float[] secs) { error = "wait needs seconds"; break; }
                    Log(string.Join(' ', w));
                    wait = Frames(secs[0]);
                    break;

                case "waitfor":
                    if (player == null) { error = "no player here"; break; }
                    if (w.Length < 2 || !Enum.TryParse(w[1], true, out PlayerState want)) { error = "waitfor needs a player state: " + string.Join(", ", Enum.GetNames<PlayerState>()); break; }
                    float limit = w.Length > 2 && Numbers(w, 2) is float[] t ? t[1] : 5f;
                    int frames = 0;
                    while (player.State != want && frames < Frames(limit)) { frames++; yield return 1; }
                    Log(player.State == want ? $"waitfor {want}: {frames} frames" : $"waitfor {want}: gave up after {limit} s");
                    break;

                case "shot":
                    if (w.Length < 2) { error = "shot needs a name"; break; }
                    SaveFrame(app, Path.Combine(folder, w[1] + ".png"));
                    Log(string.Join(' ', w));
                    break;

                case "record":
                    if (w.Length < 2) { error = "record needs a name"; break; }
                    if (strip.Active) strip.Save(folder, report);
                    int every = 3;
                    int e = Array.IndexOf(w, "every");
                    if (e > 0 && e + 1 < w.Length && !int.TryParse(w[e + 1], out every)) { error = "every needs a whole number"; break; }
                    // "frames" empties a folder of this name: a plain name only, never a path out of the run's folder
                    if (w.Skip(2).Contains("frames") && !System.Text.RegularExpressions.Regex.IsMatch(w[1], @"^[\w-]+$")) { error = "a record with frames needs a plain name (letters, digits, _ and -)"; break; }
                    strip.Start(w[1], Math.Max(1, every), w.Contains("full"), Game(), w.Skip(2).Contains("frames") ? folder : null);
                    Log(string.Join(' ', w) + ": " + strip.Describe());
                    break;

                case "lighting":
                    if (game == null || w.Length < 2) { error = "lighting needs a game and a name from LightingLooks.cs"; break; }
                    if (!game.SetLook(w[1])) { error = $"no look called {w[1]} ({string.Join(", ", LightingLooks.All.Keys)})"; break; }
                    Log($"lighting {w[1]}");
                    wait = 2;   // the shadow cache rebuilds with the new sun
                    break;

                case "ambience":
                    if (game == null || w.Length < 2) { error = "ambience needs a game and jungle, sea or none"; break; }
                    game.SetAmbience(w[1] == "none" ? null : w[1]);
                    Log($"ambience {w[1]}");
                    wait = 1;
                    break;

                case "shaders":   // "shaders reload [typo]": what the live window does after a code update ("typo": every rebuilt shader gets a GLSL typo)
                    if (w.Length < 2 || w[1] != "reload") { error = "shaders needs reload [typo]"; break; }
                    ShaderCheck.Typo = w.Contains("typo");
                    LiveReload.ReloadShaders();
                    Log(string.Join(' ', w));
                    wait = 1;
                    break;

                case "debugdraw":
                    DebugDraw.On = w.Length < 2 || w[1] != "off";
                    Log(string.Join(' ', w));
                    wait = 1;   // so the next picture is drawn with it
                    break;

                case "profile":   // "profile on" ... "profile off <name>": what each part of those frames took, to <name>.txt
                    if (w.Length > 1 && w[1] == "on") { Profiler.Reset(); Profiler.On = true; }
                    else
                    {
                        Profiler.On = false;
                        File.WriteAllLines(Path.Combine(folder, (w.Length > 2 ? w[2] : "profile") + ".txt"), Profiler.Report());
                    }
                    Log(string.Join(' ', w));   // (the times only go to the file: the report must repeat exactly)
                    break;

                case "events":
                {
                    if (w.Length < 2) { error = "events needs a name"; break; }
                    var list = EventLog.Since(eventsFrom).ToList();
                    eventsFrom = EventLog.Total;
                    File.WriteAllLines(Path.Combine(folder, w[1] + ".csv"), new[] { "frame,time,source,kind,detail" }.Concat(list.Select(EventLog.Csv)));
                    Log($"events {w[1]}: {list.Count} ({EventLog.Counts(list)})");
                    break;
                }

                case "set":
                    if (w.Length < 3) { error = "set needs a name and a value"; break; }
                    var before = Tunables.Get(w[1]);
                    if (Tunables.Set(w[1], w[2]) is string bad) { error = bad; break; }
                    Log($"set {w[1]} {Tunables.Format(before)} -> {Tunables.Format(Tunables.Get(w[1]))}");
                    break;

                case "debug":
                {
                    // An F3 menu story action: "debug Enemy boats: End the boat fight" (title: action, case and endings loose).
                    string rest = string.Join(' ', w.Skip(1));
                    int colon = rest.IndexOf(':');
                    if (game == null || colon < 0) { error = "debug needs a game and \"<menu title>: <action>\""; break; }
                    string title = rest[..colon].Trim(), label = rest[(colon + 1)..].Trim();
                    // ...or a button on one of the menu's own tabs: "debug Debug: Refill ammo" (tab: button).
                    var tab = game.TestMenuTabs.FirstOrDefault(t => t.Name.Equals(title, StringComparison.OrdinalIgnoreCase));
                    var button = tab?.Build().OfType<DebugMenu.Button>().FirstOrDefault(b => b.Label.StartsWith(label, StringComparison.OrdinalIgnoreCase));
                    if (button != null)
                    {
                        button.Run();
                        Log($"debug {tab!.Name}: {button.Label}");
                        break;
                    }
                    var panel = game.Entities.OfType<IStoryDebug>().FirstOrDefault(d => d.DebugTitle.StartsWith(title, StringComparison.OrdinalIgnoreCase));
                    (string Label, Action Run)? action = null;
                    foreach (var a in panel?.DebugActions ?? Enumerable.Empty<(string, Action)>())
                        if (a.Label.StartsWith(label, StringComparison.OrdinalIgnoreCase)) { action = a; break; }
                    if (panel == null || action == null)
                    {
                        error = panel == null ? $"no F3 story panel \"{title}\" ({string.Join(", ", game.Entities.OfType<IStoryDebug>().Select(d => d.DebugTitle))})"
                                              : $"\"{panel.DebugTitle}\" has no action \"{label}\" now ({string.Join(", ", panel.DebugActions.Select(a => a.Label))})";
                        break;
                    }
                    action.Value.Run();
                    Log($"debug {panel.DebugTitle}: {action.Value.Label}");
                    break;
                }

                case "get":
                    if (w.Length < 2) { error = "get needs a name"; break; }
                    Log($"get {w[1]} = {Probe.Show(Probe.Read(game, w[1]))}");
                    break;

                case "expect":
                {
                    if (w.Length < 4) { error = "expect needs: name, comparison, value [tolerance]"; break; }
                    object? actual = Probe.Read(game, w[1]);
                    float tol = w.Length > 4 && float.TryParse(w[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float tl) ? tl : 0.05f;
                    bool pass = Probe.Compare(actual, w[2], w[3], tol);
                    Log($"{(pass ? "PASS" : "FAIL")} {w[1]} {w[2]} {w[3]}" + (pass ? "" : $" (it's {Probe.Show(actual)})"));
                    break;
                }

                case "waituntil":
                {
                    if (w.Length < 4) { error = "waituntil needs: name, comparison, value [seconds]"; break; }
                    float limit2 = w.Length > 4 && float.TryParse(w[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float l2) ? l2 : 5f;
                    int frames2 = 0;
                    while (!Probe.Compare(Probe.Read(Game(), w[1]), w[2], w[3], 0.05f) && frames2 < Frames(limit2)) { frames2++; yield return 1; }
                    object? now = Probe.Read(Game(), w[1]);
                    bool met = Probe.Compare(now, w[2], w[3], 0.05f);
                    Log(met ? $"PASS waituntil {w[1]} {w[2]} {w[3]}: {frames2} frames"
                            : $"FAIL waituntil {w[1]} {w[2]} {w[3]}: not after {limit2} s (it's {Probe.Show(now)})");
                    break;
                }

                case "trace":
                    if (w.Length < 2) { error = "trace needs a name"; break; }
                    if (trace.Active) trace.Save(folder, report);
                    trace.Start(w[1]);
                    Log(string.Join(' ', w));
                    break;

                case "stop":
                    if (!strip.Active && !trace.Active) { error = "stop without a record or trace"; break; }
                    Log("stop " + string.Join(", ", new[] { strip.Active ? strip.Name : null, trace.Active ? trace.Name : null }.Where(n => n != null)));
                    if (strip.Active) strip.Save(folder, report);
                    if (trace.Active) trace.Save(folder, report);
                    break;

                case "mouse":
                {
                    // "mouse dx dy frames": the mouse moves dx, dy pixels every frame for that many frames (raw input,
                    // recorded like a player's: mouse acceleration and sensitivity apply).
                    var inv = CultureInfo.InvariantCulture;
                    if (w.Length < 4 || !float.TryParse(w[1], NumberStyles.Float, inv, out float mx) || !float.TryParse(w[2], NumberStyles.Float, inv, out float my)
                        || !int.TryParse(w[3], out int mouseFrames)) { error = "mouse needs dx dy frames"; break; }
                    for (int i = 0; i < mouseFrames; i++) { Input.FakeMouseDelta = new Vector2(mx, my); yield return 1; }
                    Input.FakeMouseDelta = Vector2.Zero;
                    break;
                }

                case "look":
                {
                    // Turns the camera the way a player does, with the mouse (so it's recorded like real input):
                    // "look 90" turns 90 degrees right, "look -45 10" left and 10 down, "look at x z" toward a point.
                    if (game == null || player == null) { error = "no game here"; break; }
                    var view = game.TestCamera;
                    var inv = CultureInfo.InvariantCulture;
                    float goalYaw, goalPitch = view.Pitch;
                    if (w.Length > 4 && w[1] == "at" && float.TryParse(w[2], NumberStyles.Float, inv, out float ax) && float.TryParse(w[3], NumberStyles.Float, inv, out float ay)
                        && float.TryParse(w[4], NumberStyles.Float, inv, out float az))
                    {
                        // "look at x y z": put the crosshair on a point (aiming), steering by where the camera really looks.
                        var target = new Vector3(ax, ay, az);
                        int steps = 0; float off = 0f;
                        for (; steps < 150; steps++)
                        {
                            Vector3 fwd = view.Forward, toAim = Vector3.Normalize(target - view.PlayPosition);   // (where aim comes from)
                            var flat = Vector3.Normalize(new Vector3(fwd.X, 0f, fwd.Z));
                            var side = Vector3.Cross(flat, Vector3.UnitY);
                            float across = MathF.Atan2(Vector3.Dot(toAim, side), Vector3.Dot(toAim, flat));                 // + : the point is to the right
                            float upDown = MathF.Asin(Math.Clamp(toAim.Y, -1f, 1f)) - MathF.Asin(Math.Clamp(fwd.Y, -1f, 1f));   // + : the point is higher
                            off = MathF.Max(MathF.Abs(across), MathF.Abs(upDown));
                            if (off < 0.004f) break;
                            // mouse right turns right (yaw down); mouse up looks up (pitch down)
                            Input.FakeMouseDelta = new Vector2(Math.Clamp(across / view.MouseSensitivity, -80f, 80f), Math.Clamp(-upDown / view.MouseSensitivity, -80f, 80f));
                            yield return 1;
                        }
                        Input.FakeMouseDelta = Vector2.Zero;
                        Log(FormattableString.Invariant($"{string.Join(' ', w)}: {steps} frames, crosshair {off * 180f / MathF.PI:0.0}° off"));
                        break;
                    }
                    if (w.Length > 3 && w[1] == "at" && float.TryParse(w[2], NumberStyles.Float, inv, out float lx) && float.TryParse(w[3], NumberStyles.Float, inv, out float lz))
                    {
                        var to = new Vector2(lx - player.Position.X, lz - player.Position.Z);
                        if (to.LengthSquared() < 1e-4f) { error = "look at: that's where the player is"; break; }
                        goalYaw = MathF.Atan2(-to.X, -to.Y);   // camera forward is (-sin yaw, -cos yaw)
                    }
                    else if (w.Length > 1 && float.TryParse(w[1], NumberStyles.Float, inv, out float deg))
                    {
                        goalYaw = view.Yaw - deg * MathF.PI / 180f;   // yaw goes down as the view turns right
                        if (w.Length > 2 && float.TryParse(w[2], NumberStyles.Float, inv, out float down))
                            goalPitch = Math.Clamp(view.Pitch + down * MathF.PI / 180f, view.MinPitch, view.MaxPitch);
                    }
                    else { error = "look needs degrees [down-degrees], at x z (turn toward), or at x y z (aim the crosshair)"; break; }
                    int turned = 0;
                    for (; turned < 120; turned++)
                    {
                        float yawErr = MathF.IEEERemainder(goalYaw - view.Yaw, MathF.Tau), pitchErr = goalPitch - view.Pitch;
                        if (MathF.Abs(yawErr) < 0.01f && MathF.Abs(pitchErr) < 0.01f) break;
                        Input.FakeMouseDelta = new Vector2(Math.Clamp(-yawErr / view.MouseSensitivity, -80f, 80f), Math.Clamp(pitchErr / view.MouseSensitivity, -80f, 80f));
                        yield return 1;
                    }
                    Input.FakeMouseDelta = Vector2.Zero;
                    Log($"{string.Join(' ', w)}: {turned} frames, camera heading {Heading(view.Forward):0}°");
                    break;
                }

                case "walkto":
                {
                    // "walkto x z [seconds]": walks him to a point the way a player does, the view (mouse) kept on it and
                    // forward held, and measures how cleanly he got there: walk.Reached, Time, WallFrames (touching a
                    // wall), StuckFrames (under 0.5 m/s after setting off), Slowest, Mean (straight-line m/s).
                    if (game == null || player == null) { error = "no game here"; break; }
                    var inv = CultureInfo.InvariantCulture;
                    if (w.Length < 3 || !float.TryParse(w[1], NumberStyles.Float, inv, out float tx) || !float.TryParse(w[2], NumberStyles.Float, inv, out float tz))
                        { error = "walkto needs x z [seconds]"; break; }
                    float walkLimit = w.Length > 3 && float.TryParse(w[3], NumberStyles.Float, inv, out float wl) ? wl : 8f;
                    var view = game.TestCamera;
                    var goal = new Vector2(tx, tz);
                    float startDist = Vector2.Distance(goal, new Vector2(player.Position.X, player.Position.Z));
                    int grace = new Vector2(player.Velocity.X, player.Velocity.Z).Length() < 1f ? Frames(0.4f) : 0;
                    Walk.Reset();
                    string? forward = ActionName("forward");
                    if (forward != null) Input.FakeDown.Add(forward);
                    int f = 0;
                    for (; f < Frames(walkLimit); f++)
                    {
                        var to = goal - new Vector2(player.Position.X, player.Position.Z);
                        if (to.Length() < 0.35f) { Walk.Reached = true; break; }
                        float yawErr = MathF.IEEERemainder(MathF.Atan2(-to.X, -to.Y) - view.Yaw, MathF.Tau);   // camera forward is (-sin yaw, -cos yaw)
                        Input.FakeMouseDelta = new Vector2(Math.Clamp(-yawErr / view.MouseSensitivity, -80f, 80f), 0f);
                        float speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
                        if (player.SinceWall <= 0f) Walk.WallFrames++;
                        if (f >= grace) { if (speed < 0.5f) Walk.StuckFrames++; Walk.Slowest = MathF.Min(Walk.Slowest, speed); }
                        yield return 1;
                    }
                    Input.FakeMouseDelta = Vector2.Zero;
                    if (forward != null) Input.FakeDown.Remove(forward);
                    Walk.Time = f * Clock.ReplayStep;
                    Walk.Mean = Walk.Time > 0f ? startDist / Walk.Time : 0f;
                    if (Walk.Slowest == float.MaxValue) Walk.Slowest = 0f;
                    Log(FormattableString.Invariant($"walkto {tx:0.##} {tz:0.##}: {(Walk.Reached ? "reached" : "NOT reached")} in {Walk.Time:0.00} s, mean {Walk.Mean:0.00} m/s, slowest {Walk.Slowest:0.00}, {Walk.WallFrames} wall frames, {Walk.StuckFrames} stuck"));
                    break;
                }

                default:
                    error = $"don't know '{w[0]}'";
                    break;
            }

            if (error != null)
            {
                report.Add($"ERROR  line {number}: {error}");
                if (keepGoing) continue;
                yield break;
            }
            if (wait > 0) yield return wait;
        }
    }

    static int Frames(float seconds) => Math.Max(1, (int)MathF.Round(seconds / Clock.ReplayStep));

    /// <summary>Compass heading of a direction, in degrees: 0 north (+z), 90 east (+x).</summary>
    internal static float Heading(Vector3 dir) => (MathF.Atan2(dir.X, dir.Z) * 180f / MathF.PI + 360f) % 360f;

    static float[]? Numbers(string[] w, int count)
    {
        if (w.Length < count + 1) return null;
        var n = new float[count];
        for (int i = 0; i < count; i++)
            if (!float.TryParse(w[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) return null;
        return n;
    }

    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["forward"] = GameActions.MoveForward, ["back"] = GameActions.MoveBack,
        ["left"] = GameActions.MoveLeft, ["right"] = GameActions.MoveRight,
    };

    static string? ActionName(string name)
    {
        if (Aliases.TryGetValue(name, out var a)) return a;
        return typeof(GameActions).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(f => (string?)f.GetValue(null)).FirstOrDefault();
    }

    /// <summary>The frame just drawn, the right way up.</summary>
    internal static Image Grab(EngineApp app)
    {
        var target = app.Target ?? throw new InvalidOperationException("no picture to save (not a background run)");
        var image = LoadImageFromTexture(target.Texture);
        ImageFlipVertical(ref image);
        ImageFormat(ref image, PixelFormat.UncompressedR8G8B8A8);
        return image;
    }

    internal static void SaveFrame(EngineApp app, string path)
    {
        var image = Grab(app);
        ImageFormat(ref image, PixelFormat.UncompressedR8G8B8);
        ExportImage(image, path);
        UnloadImage(image);
    }

    /// <summary>The player's state every frame, as a table, plus a short summary of what it shows.</summary>
    internal sealed class Trace
    {
        public bool Active;
        public string Name = "";
        double startTime;
        readonly List<(double T, Vector3 P, Vector3 V, PlayerState S, string On, string Held)> rows = new();

        public void Start(string name) { Name = name; Active = true; startTime = Clock.Now; rows.Clear(); }

        public void Capture(GameScene? game)
        {
            if (game?.TestPlayer is not Player p) return;
            string on = "";
            if (game.TestWorld.Raycast(p.Position + new Vector3(0f, 0.1f, 0f), -Vector3.UnitY, 0.35f, out _, out var hit, c => c.Solid) && hit != null)
                on = hit.Tag.Length > 0 ? "tag:" + hit.Tag : hit.Model.Length > 0 ? "model:" + hit.Model : hit.Style;
            rows.Add((Clock.Now - startTime, p.Position, p.Velocity, p.State, on, string.Join('+', Input.FakeDown.OrderBy(a => a))));
        }

        public void Save(string folder, List<string> report)
        {
            Active = false;
            if (rows.Count == 0) { report.Add($"       trace {Name}: no frames"); return; }
            var inv = CultureInfo.InvariantCulture;
            var lines = new List<string> { "time,x,y,z,vx,vy,vz,hspeed,state,on,held" };
            foreach (var r in rows)
                lines.Add(string.Format(inv, "{0:0.000},{1:0.000},{2:0.000},{3:0.000},{4:0.000},{5:0.000},{6:0.000},{7:0.000},{8},{9},{10}",
                    r.T, r.P.X, r.P.Y, r.P.Z, r.V.X, r.V.Y, r.V.Z, new Vector2(r.V.X, r.V.Z).Length(), r.S, r.On, r.Held));
            File.WriteAllLines(Path.Combine(folder, Name + ".csv"), lines);

            // The story of the trace in one go: each state and how long it lasted, then the numbers that matter for jumps.
            var spans = new List<string>();
            for (int i = 0, j; i < rows.Count; i = j)
            {
                for (j = i; j < rows.Count && rows[j].S == rows[i].S; j++) { }
                spans.Add($"{rows[i].S} {(j < rows.Count ? rows[j].T : rows[^1].T + Clock.ReplayStep) - rows[i].T:0.00}s");
            }
            float y0 = rows[0].P.Y, peak = rows.Max(r => r.P.Y);
            float dist = new Vector2(rows[^1].P.X - rows[0].P.X, rows[^1].P.Z - rows[0].P.Z).Length();
            float top = rows.Max(r => new Vector2(r.V.X, r.V.Z).Length());
            double air = rows.Count(r => r.S == PlayerState.Airborne) * Clock.ReplayStep;
            report.Add($"       trace {Name}.csv: {rows.Count} frames. {string.Join(" -> ", spans)}");
            report.Add(string.Format(inv, "       peak {0:0.00} m above the start, airborne {1:0.00}s, moved {2:0.00} m across, top speed {3:0.00} m/s, ended {4:+0.00;-0.00;0} m up",
                                     peak - y0, air, dist, top, rows[^1].P.Y - y0));
            rows.Clear();
        }
    }

    /// <summary>
    /// The worst one-frame flash in a run of frames (each a list of pixel brightnesses): how much more a frame differs
    /// from both its neighbours than they differ from each other. Steady motion is below 0; a flash and back is high.
    /// </summary>
    public static float WorstFlash(IReadOnlyList<float[]> frames)
    {
        static float Diff(float[] a, float[] b) { float s = 0f; for (int i = 0; i < a.Length; i++) s += MathF.Abs(a[i] - b[i]); return s / a.Length; }
        float worst = float.NegativeInfinity;
        for (int i = 1; i + 1 < frames.Count; i++)
            worst = MathF.Max(worst, MathF.Min(Diff(frames[i], frames[i - 1]), Diff(frames[i], frames[i + 1])) - Diff(frames[i - 1], frames[i + 1]));
        return float.IsFinite(worst) ? worst : 0f;
    }

    /// <summary>A motion strip: frames taken at a steady rate, laid out in rows, each with its time.</summary>
    /// <summary>The last walkto's numbers (probe root "walk").</summary>
    internal static class Walk
    {
        public static bool Reached;
        public static float Time, Slowest, Mean;
        public static int WallFrames, StuckFrames;
        public static void Reset() { Reached = false; Time = Mean = 0f; Slowest = float.MaxValue; WallFrames = StuckFrames = 0; }
    }

    internal sealed class Strip
    {
        public bool Active;
        public string Name = "";
        int every, startFrame;
        bool full;
        float boxH;
        double startTime;
        readonly List<(Image Image, double Time)> tiles = new();
        bool overflow;
        string? framesDir;   // "frames": every tile is also saved here full size
        int frameCount;

        /// <summary>How many full-size frames the last strip saved ("record ... frames"; expect strip.Frames == 10).</summary>
        public static int Frames;

        public void Start(string name, int every, bool full, GameScene? game, string? framesIn = null)
        {
            Name = name; this.every = every; this.full = full;
            Active = true; overflow = false; startFrame = Clock.Frame; startTime = Clock.Now;
            frameCount = 0;
            framesDir = framesIn == null ? null : Path.Combine(framesIn, name);
            if (framesDir != null)
            {
                if (Directory.Exists(framesDir)) Directory.Delete(framesDir, true);   // a longer earlier take's frames would play on
                Directory.CreateDirectory(framesDir);
            }
            // The crop box is sized once, from how tall the player stands on screen now, so every tile is to the same scale.
            boxH = 0f;
            if (!full && game?.TestPlayer is Player p && EngineApp.Instance?.Target is RenderTexture2D t)
            {
                var (feet, head) = PlayerOnScreen(game, p, t.Texture.Width, t.Texture.Height);
                float h = MathF.Abs(feet.Y - head.Y) * 1.45f;
                // Off screen or behind the camera gives nonsense: then whole frames instead.
                boxH = float.IsFinite(h) ? Math.Clamp(h, 64f, t.Texture.Height) : 0f;
            }
        }

        public string Describe() => (full || boxH <= 0f ? "whole frames" : $"cropped round the player ({boxH * 0.8f:0}x{boxH:0} px)")
                                    + (framesDir != null ? $", each saved full size in {Name}/" : "");

        static (Vector2 Feet, Vector2 Head) PlayerOnScreen(GameScene game, Player p, int w, int h)
            => (GetWorldToScreenEx(p.Position, game.Camera, w, h),
                GetWorldToScreenEx(p.Position + new Vector3(0f, GameSettings.PlayerHeight, 0f), game.Camera, w, h));

        public void Capture(EngineApp app, int frame)
        {
            if ((Clock.Frame - startFrame) % every != 0) return;
            if (tiles.Count >= MaxTiles) { overflow = true; if (framesDir == null) return; }
            var image = Grab(app);
            var box = CropBox(app, image.Width, image.Height);
            if (box is var (x, y, w, h)) ImageCrop(ref image, new Rectangle(x, y, w, h));
            if (framesDir != null)
            {
                var copy = ImageCopy(image);
                ImageFormat(ref copy, PixelFormat.UncompressedR8G8B8);
                ExportImage(copy, Path.Combine(framesDir, $"f{frameCount++:0000}.png"));
                UnloadImage(copy);
                if (tiles.Count >= MaxTiles) { UnloadImage(image); return; }
            }
            if (box != null) ImageResizeNN(ref image, 192, 240);   // square pixels, so the strips stay crisp
            else ImageResizeNN(ref image, image.Width / 4, image.Height / 4);
            tiles.Add((image, Clock.Now - startTime));
        }

        /// <summary>The box round the player in whole pixels, always inside the picture; null for whole frames.
        /// (raylib trusts the rectangle it's given: a bad one writes outside the image.)</summary>
        (int X, int Y, int W, int H)? CropBox(EngineApp app, int width, int height)
        {
            if (full || boxH <= 0f || app.CurrentScene is not GameScene game || game.TestPlayer is not Player p) return null;
            var (feet, head) = PlayerOnScreen(game, p, width, height);
            float cx = (feet.X + head.X) * 0.5f, cy = (feet.Y + head.Y) * 0.5f;
            if (!float.IsFinite(cx) || !float.IsFinite(cy)) return null;
            int h = Math.Min((int)boxH, height), w = Math.Min((int)(boxH * 0.8f), width);
            int x = Math.Clamp((int)(cx - w / 2f), 0, width - w), y = Math.Clamp((int)(cy - h / 2f), 0, height - h);
            return w >= 8 && h >= 8 ? (x, y, w, h) : null;
        }

        /// <summary>
        /// The last finished strip's worst one-frame flash (scenarios: expect strip.Flicker &lt; 3): how much more a tile
        /// differs from both its neighbours than they differ from each other, in mean brightness steps (0-255) per pixel.
        /// Steady motion scores below 0; a frame that flashes (a lit patch, the ground going dark) and then goes back
        /// scores high.
        /// </summary>
        public static float Flicker;

        static float[] Brightness(Image img)
        {
            var v = new List<float>();
            for (int y = 1; y < img.Height; y += 3)
                for (int x = 1; x < img.Width; x += 3)
                {
                    var c = GetImageColor(img, x, y);
                    v.Add(0.299f * c.R + 0.587f * c.G + 0.114f * c.B);
                }
            return v.ToArray();
        }

        public void Save(string folder, List<string> report)
        {
            Active = false;
            Frames = frameCount;
            if (tiles.Count == 0) { report.Add($"       strip {Name}: no frames"); return; }
            Flicker = WorstFlash(tiles.Select(t => Brightness(t.Image)).ToList());
            int tw = tiles[0].Image.Width, th = tiles[0].Image.Height;
            int cols = full ? 4 : 8, rows = (tiles.Count + cols - 1) / cols;
            const int label = 16, header = 22;
            var sheet = GenImageColor(cols * tw, header + rows * (th + label), new Color((byte)24, (byte)24, (byte)28, (byte)255));
            ImageDrawText(ref sheet, $"{Name}   every {every} frames ({every * Clock.ReplayStep * 1000f:0} ms), {tiles.Count} frames" +
                                     (overflow ? $", stopped at {MaxTiles}" : ""), 6, 5, 10, Color.RayWhite);
            for (int i = 0; i < tiles.Count; i++)
            {
                var (img, time) = tiles[i];
                int x = i % cols * tw, y = header + i / cols * (th + label);
                ImageDraw(ref sheet, img, new Rectangle(0, 0, img.Width, img.Height), new Rectangle(x, y, tw, th), Color.White);
                ImageDrawText(ref sheet, $"{time:0.00}s", x + 4, y + th + 3, 10, Color.LightGray);
                UnloadImage(img);
            }
            tiles.Clear();
            ImageFormat(ref sheet, PixelFormat.UncompressedR8G8B8);
            ExportImage(sheet, Path.Combine(folder, Name + ".png"));
            UnloadImage(sheet);
            report.Add($"       strip {Name}.png: {rows} rows x {cols}" + (overflow ? $" (only the first {MaxTiles} frames)" : "") +
                       FormattableString.Invariant($", worst one-frame flash {Flicker:0.0}") +
                       (framesDir != null ? $"; {frameCount} full-size frames in {Name}/ (every {every})" : ""));
        }
    }
}
