using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using RelicEngine.Core;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// "--gym &lt;level.json&gt; [--seed n] [--out folder]": the game as an environment for learning bots (Tools/relic-rl:
/// EA-style curiosity agents). A bot drives the player a step at a time over stdin/stdout and the game waits in
/// between, so it can run flat out. Drawing stays on (the camera follows the player while drawing, and movement is
/// camera-relative, so recordings only replay exactly if it's drawn), but small and with the looks that don't change
/// play switched off. Every episode is its own recording, so anything a bot finds can be saved and replayed exactly.
///
/// In:  "step move run jump drop turn frames"  move 0 none, 1 forward, 2 forward-right, 3 right, 4 back-right, 5 back,
///                                             6 back-left, 7 left, 8 forward-left (camera-relative, as a player's keys);
///                                             run 0/1 (held), jump 0/1 and drop 0/1 (pressed on the first frame),
///                                             turn 0 none, 1 left, 2 right (the mouse); frames to hold it (default 4)
///      "reset [save path] [at x y z]"   start a new episode (the level from the top, or from a spot already reached);
///                            save the one that just ended first
///      "save path"           save this episode's recording so far
///      "info"                the observation layout
///      "quit"
/// Out: one line per command: "@@GYM " + JSON { obs: [...], info: { ... } }.
/// </summary>
public static class GymSession
{
    const string Marker = "@@GYM ";
    const int Rays = 16, DropRays = 8, SettleFrames = 20;
    const float RayLength = 10f, TurnPixels = 30f;
    static readonly PlayerState[] States = Enum.GetValues<PlayerState>();

    public static void Attach(EngineApp app, string level, string folder)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        // The costly looks don't change play (the scenario runner turns them off the same way to catch up to a moment).
        DevTools.Shadows = DevTools.Foliage = DevTools.Ambience = false;
        GameSettings.PostProcessing = false;
        GameScene.DrawWorld = Environment.GetEnvironmentVariable("RELIC_GYM_DRAW") == "1";   // the camera still follows; nothing's drawn

        MapTool.Grid? grid = null;
        int framesLeft = SettleFrames, episode = 0, steps = 0;
        bool jumpNow = false, dropNow = false;
        int move = 0, turn = 0; bool run = false;
        long eventsSeen = EventLog.Total;
        string? levelNow = null;

        void Send(object o) { Console.Out.WriteLine(Marker + JsonSerializer.Serialize(o)); Console.Out.Flush(); }

        app.AfterFrame = frame =>
        {
            Input.EndFakeFrame();
            if (app.CurrentScene is not GameScene game || game.TestPlayer is not Player p) return;   // loading
            if (framesLeft > 0)
            {
                framesLeft--;
                Apply(move, run, turn, jumpNow, dropNow);
                jumpNow = dropNow = false;
                return;
            }
            Input.FakeDown.Clear();
            Input.FakeMouseDelta = Vector2.Zero;

            // The map tool's places to stand and where they can be reached from the start: worked out once per level.
            if (grid == null || levelNow != game.LevelFile)
            {
                levelNow = game.LevelFile;
                grid = MapTool.Analyse(game.TestLevel, game.TestWorld, MapTool.Area(game.TestLevel, game.TestWorld), out _);
            }

            Send(Observe(game, p, grid, episode, steps, ref eventsSeen));

            // Wait for the bot's next command: the game doesn't move meanwhile.
            while (true)
            {
                string? line = Console.In.ReadLine();
                if (line == null) { app.Quit(); return; }
                var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) continue;
                switch (w[0])
                {
                    case "step":
                        int I(int i, int d) => w.Length > i && int.TryParse(w[i], out int v) ? v : d;
                        move = Math.Clamp(I(1, 0), 0, 8); run = I(2, 0) == 1; jumpNow = I(3, 0) == 1; dropNow = I(4, 0) == 1;
                        turn = Math.Clamp(I(5, 0), 0, 2);
                        framesLeft = Math.Max(1, I(6, 4)) - 1;
                        Apply(move, run, turn, jumpNow, dropNow);
                        jumpNow = dropNow = false;
                        steps++;
                        return;
                    case "reset":
                    {
                        // "reset [save <path>] [at x y z]": "at" starts the episode somewhere already reached (exploring
                        // from the frontier, Go-Explore style); the start goes in the recording, so it still replays exactly.
                        int si = Array.IndexOf(w, "save"), ai = Array.IndexOf(w, "at");
                        if (si > 0 && si + 1 < w.Length) Save(w[si + 1], episode);
                        Vector3? start = null;
                        if (ai > 0 && ai + 3 < w.Length && float.TryParse(w[ai + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float sx)
                            && float.TryParse(w[ai + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float sy)
                            && float.TryParse(w[ai + 3], NumberStyles.Float, CultureInfo.InvariantCulture, out float sz))
                            start = new Vector3(sx, sy, sz);
                        Recorder.Stop();   // the new scene starts the next episode's recording (and re-seeds the dice)
                        app.ChangeScene(() => new GameScene(level, spawnOverride: start));
                        episode++; steps = 0; move = turn = 0; run = false;
                        framesLeft = SettleFrames;
                        eventsSeen = EventLog.Total;
                        return;
                    }
                    case "save":
                        if (w.Length > 1) Send(new { saved = Save(w[1], episode) });
                        break;
                    case "info":
                        Send(new { layout = Layout(), rays = Rays, drop_rays = DropRays, states = States.Select(s => s.ToString()) });
                        break;
                    case "quit":
                        app.Quit();
                        return;
                    default:
                        Send(new { error = $"don't know '{w[0]}'" });
                        break;
                }
            }
        };
    }

    static string? Save(string path, int episode)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return Recorder.Save($"learning bot, episode {episode}", Path.GetDirectoryName(full), Path.GetFileName(full));
    }

    static void Apply(int move, bool run, int turn, bool jump, bool drop)
    {
        Input.FakeDown.Clear();
        bool f = move is 1 or 2 or 8, b = move is 4 or 5 or 6, r = move is 2 or 3 or 4, l = move is 6 or 7 or 8;
        if (f) Input.FakeDown.Add(GameActions.MoveForward);
        if (b) Input.FakeDown.Add(GameActions.MoveBack);
        if (r) Input.FakeDown.Add(GameActions.MoveRight);
        if (l) Input.FakeDown.Add(GameActions.MoveLeft);
        if (run) Input.FakeDown.Add(GameActions.Run);
        if (jump) Input.FakePress(GameActions.Jump);
        if (drop) Input.FakePress(GameActions.Drop);
        Input.FakeMouseDelta = new Vector2(turn == 1 ? -TurnPixels : turn == 2 ? TurnPixels : 0f, 0f);
    }

    /// <summary>What each number in obs is, in order.</summary>
    static List<string> Layout()
    {
        var l = new List<string> { "x", "y", "z", "vx", "vy", "vz" };
        l.AddRange(States.Select(s => "state_" + s));
        l.AddRange(new[] { "health", "cam_sin", "cam_cos", "cam_pitch" });
        for (int i = 0; i < Rays; i++) l.Add($"wall_{i}");
        for (int i = 0; i < Rays; i++) l.Add($"high_{i}");
        for (int i = 0; i < DropRays; i++) l.Add($"drop_{i}");
        l.AddRange(new[] { "ledge_dx", "ledge_dy", "ledge_dz", "ledge_found" });
        return l;
    }

    static object Observe(GameScene game, Player p, MapTool.Grid grid, int episode, int steps, ref long eventsSeen)
    {
        var cam = game.TestCamera;
        var world = game.TestWorld;
        var (fwd, right) = cam.FlatBasis();
        var obs = new List<float>(96)
        {
            p.Position.X, p.Position.Y, p.Position.Z, p.Velocity.X, p.Velocity.Y, p.Velocity.Z,
        };
        foreach (var s in States) obs.Add(p.State == s ? 1f : 0f);
        obs.Add(p.Health / GameSettings.PlayerMaxHealth);
        obs.Add(MathF.Sin(cam.Yaw)); obs.Add(MathF.Cos(cam.Yaw)); obs.Add(cam.Pitch);

        // Rays round the player, turning with the camera (the way the controls do): walls at the waist, ledges above
        // the head, and how far the ground drops a step and a half ahead.
        bool Solid(Collider c) => c.Solid;
        Vector3 Dir(int i, int n) { float a = i * MathF.Tau / n; return Vector3.Normalize(fwd * MathF.Cos(a) + right * MathF.Sin(a)); }
        for (int i = 0; i < Rays; i++)
            obs.Add(world.Raycast(p.Position + new Vector3(0, 0.9f, 0), Dir(i, Rays), RayLength, out float d, out _, Solid) ? d / RayLength : 1f);
        for (int i = 0; i < Rays; i++)
            obs.Add(world.Raycast(p.Position + new Vector3(0, 2.6f, 0), Dir(i, Rays), RayLength, out float d, out _, Solid) ? d / RayLength : 1f);
        for (int i = 0; i < DropRays; i++)
        {
            var from = p.Position + Dir(i, DropRays) * 1.5f + new Vector3(0, 1f, 0);
            obs.Add(world.Raycast(from, -Vector3.UnitY, RayLength, out float d, out _, Solid) ? (d - 1f) / RayLength : 1f);
        }

        // The nearest climbable edge, in the camera's frame.
        Vector3? best = null; float bestD = 15f;
        foreach (var b in game.TestLevel.Boxes)
        {
            if (!b.Climbable || !b.Solid) continue;
            var bb = b.Bounds();
            var near = new Vector3(Math.Clamp(p.Position.X, bb.Min.X, bb.Max.X), bb.Max.Y, Math.Clamp(p.Position.Z, bb.Min.Z, bb.Max.Z));
            float dist = Vector3.Distance(near, p.Position);
            if (dist < bestD && bb.Max.Y > p.Position.Y - 1f) { bestD = dist; best = near; }
        }
        if (best is Vector3 e)
        {
            var rel = e - p.Position;
            obs.Add(Vector3.Dot(rel, right) / 15f); obs.Add(rel.Y / 15f); obs.Add(Vector3.Dot(rel, fwd) / 15f); obs.Add(1f);
        }
        else { obs.Add(0f); obs.Add(0f); obs.Add(0f); obs.Add(0f); }

        // What happened since the last step, and where the map says this spot is reachable from.
        var events = EventLog.Since(eventsSeen).ToList();
        eventsSeen = EventLog.Total;
        var kinds = events.GroupBy(x => x.Kind).ToDictionary(g => g.Key, g => g.Count());
        string reach = grid.NodeAt(p.Position) is int n ? grid.Reach[n].ToString() : "air";
        var info = new Dictionary<string, object?>
        {
            ["episode"] = episode, ["steps"] = steps, ["frame"] = Clock.Frame,
            ["level"] = game.LevelFile, ["state"] = p.State.ToString(), ["dead"] = p.IsDead,
            ["reach"] = reach,   // Walk / Jump / Climb: the map says you can get here; None / High: it says you can't
            ["events"] = kinds,
            ["say"] = events.Where(x => x.Kind is "say" or "subtitle").Select(x => x.Detail).ToList(),
        };
        return new { obs = obs.Select(v => float.IsFinite(v) ? MathF.Round(v, 4) : 0f), info };
    }
}
