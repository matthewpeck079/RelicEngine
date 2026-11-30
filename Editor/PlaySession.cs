using System.Globalization;
using System.Numerics;
using System.Text.Json;
using RelicEngine.Core;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// "--play-session level.json [--out folder] [--test-mode]": the game played a turn at a time by a player outside it
/// (the MCP server's play tools: Claude). Commands come in on stdin in the scenario language (ScenarioRunner), a turn
/// at a time, each turn ending with a line "end"; "quit" ends the session. Between turns the game doesn't move, so
/// the player can think as long as it likes. After each turn one line goes to stdout: "@@PLAY " + JSON with the
/// frame and time, the player's state, what happened (the turn's log and events), a picture, and what's around
/// (ledges, story zones, treasure, enemies, each with its distance and direction from where the camera looks).
/// Everything is recorded: session.relicrec in the out folder replays it exactly (--replay file --show to watch).
/// Play mode allows only what a player can do (keys, mouse look, waiting); --test-mode also allows at, face, camera,
/// set and level, and then the recording replays exactly only up to the first of those.
/// </summary>
public static class PlaySession
{
    public const string Marker = "@@PLAY ";
    static readonly HashSet<string> Cheats = new() { "at", "face", "camera", "set", "level", "debug" };

    public static void Attach(EngineApp app, string folder, bool testMode)
    {
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        int turn = 0, reported = 0;
        long eventsSeen = EventLog.Total;
        int? firstCheat = null;

        void Reply(bool last = false)
        {
            var game = app.CurrentScene as GameScene;
            string picture = Path.Combine(folder, $"turn_{turn:000}.png");
            try { ScenarioRunner.SaveFrame(app, picture); } catch (Exception e) { picture = "(no picture: " + e.Message + ")"; }
            var all = EventLog.Since(eventsSeen).ToList();
            eventsSeen = EventLog.Total;
            var events = all.Where(e => e.Kind != "added").ToList();   // things being created is noise to a player
            var log = report.Skip(reported).Where(l => l.Trim().Length > 0).ToList();
            reported = report.Count;
            var reply = new Dictionary<string, object?>
            {
                ["turn"] = turn, ["frame"] = Clock.Frame, ["time"] = Math.Round(Clock.Now, 3), ["level"] = game?.LevelFile,
                ["player"] = game?.TestPlayer is Player p ? PlayerState(p, game) : null,
                ["log"] = log,
                ["errors"] = log.Count(l => l.StartsWith("ERROR")),
                ["events"] = events.Take(60).Select(EventLog.Line).ToList(),
                ["events_more"] = Math.Max(0, events.Count - 60),
                ["things_added"] = all.Count - events.Count,
                ["picture"] = Path.GetFullPath(picture),
                ["around"] = game?.TestPlayer is Player pl ? Around(game, pl) : null,
                ["first_cheat_frame"] = firstCheat,
            };
            if (last)
            {
                string? rec = Recorder.Save(firstCheat is int f ? $"play session (test mode: exact up to frame {f})" : "play session", folder, "session.relicrec");
                reply["recording"] = rec == null ? null : Path.GetFullPath(rec);
                reply["ended"] = true;
            }
            Console.Out.WriteLine(Marker + JsonSerializer.Serialize(reply));
            Console.Out.Flush();
        }

        IEnumerable<(int Number, string[] Words)> Turns()
        {
            int n = 0;
            while (true)
            {
                Reply();
                var batch = new List<string>();
                string? line;
                while ((line = Console.In.ReadLine()) != null && line.Trim() != "end") batch.Add(line);
                if (line == null || batch.Any(l => l.Trim() == "quit")) yield break;
                turn++;
                foreach (var (_, words) in ScenarioRunner.Parse(batch)) yield return (++n, words);
            }
        }

        string? Veto(string[] w)
        {
            if (!Cheats.Contains(w[0])) return null;
            if (!testMode) return $"'{w[0]}' isn't something a player can do (it needs a test-mode session)";
            firstCheat ??= Clock.Frame;
            return null;
        }

        ScenarioRunner.Start(app, Turns(), "Play session" + (testMode ? " (test mode)" : ""), folder, keepGoing: true, report, Veto,
                             onFinish: () => { turn++; Reply(last: true); });
    }

    static object PlayerState(Player p, GameScene game)
    {
        var cam = game.TestCamera;
        string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        var gun = game.TestShooting;
        return new Dictionary<string, object>
        {
            ["weapon"] = gun == null ? "none" : $"{gun.CurrentWeapon.Name} {gun.Magazine}/{gun.CurrentWeapon.MagazineSize} (+{gun.Reserve} spare){(gun.IsReloading ? ", reloading" : gun.Magazine == 0 ? ", EMPTY: press reload" : "")}",
            ["position"] = $"{F(p.Position.X)} {F(p.Position.Y)} {F(p.Position.Z)}",
            ["state"] = p.State.ToString(),
            ["speed"] = Math.Round(new Vector2(p.Velocity.X, p.Velocity.Z).Length(), 2),
            ["vertical_speed"] = Math.Round(p.Velocity.Y, 2),
            ["health"] = Math.Round(p.Health, 1),
            ["dead"] = p.IsDead,
            ["sprinting"] = p.Sprinting,
            ["facing"] = Bearing(cam, p.Position, p.Position + p.Facing) + $" (heading {ScenarioRunner.Heading(p.Facing):0}°)",
            ["camera_heading"] = Math.Round(ScenarioRunner.Heading(cam.Forward)),
        };
    }

    /// <summary>"ahead", "ahead-right 30°", "right 90°", "behind-left 150°": where a point is from the way the camera looks.</summary>
    static string Bearing(ThirdPersonCamera cam, Vector3 from, Vector3 to)
    {
        var (fwd, right) = cam.FlatBasis();
        var d = new Vector2(to.X - from.X, to.Z - from.Z);
        if (d.LengthSquared() < 1e-6f) return "here";
        float a = MathF.Atan2(Vector2.Dot(d, new Vector2(right.X, right.Z)), Vector2.Dot(d, new Vector2(fwd.X, fwd.Z))) * 180f / MathF.PI;
        float m = MathF.Abs(a);
        string side = a > 0 ? "right" : "left";
        return m < 15f ? "ahead" : m < 70f ? $"ahead-{side} {m:0}°" : m < 110f ? $"{side} {m:0}°" : m < 165f ? $"behind-{side} {m:0}°" : "behind";
    }

    /// <summary>What a player would look for nearby, nearest first: ledges to grab, story zones, treasure, enemies.</summary>
    static object Around(GameScene game, Player p, float radius = 25f)
    {
        var cam = game.TestCamera;
        var feet = p.Position;
        string Where(Vector3 at) => FormattableString.Invariant($"{Vector2.Distance(new(feet.X, feet.Z), new(at.X, at.Z)):0.0} m {Bearing(cam, feet, at)}");
        var items = new List<(float D, string Text)>();

        foreach (var b in game.TestLevel.Boxes)
        {
            var bb = b.Bounds();
            // the nearest point of the box's top, seen from above
            var near = new Vector3(Math.Clamp(feet.X, bb.Min.X, bb.Max.X), bb.Max.Y, Math.Clamp(feet.Z, bb.Min.Z, bb.Max.Z));
            float d = Vector2.Distance(new(feet.X, feet.Z), new(near.X, near.Z));
            if (d > radius) continue;
            bool inside = feet.X >= bb.Min.X && feet.X <= bb.Max.X && feet.Z >= bb.Min.Z && feet.Z <= bb.Max.Z && feet.Y >= bb.Min.Y - 0.2f && feet.Y <= bb.Max.Y + 2f;
            string name = string.IsNullOrEmpty(b.Tag) ? b.Style : b.Tag;
            var what = new List<string>();
            if (b.Say != null) what.Add($"says \"{Short(b.Say)}\"");
            if (b.Checkpoint) what.Add("checkpoint");
            if (b.GoToLevel != null) what.Add($"exit to {b.GoToLevel}");
            if (b.Collapse != null) what.Add($"sets off collapse '{b.Collapse}'");
            if (b.Crumble != null) what.Add($"crumbles ({b.Crumble})");
            if (what.Count > 0)
                items.Add((d, $"zone {name}: {string.Join(", ", what)}; {(inside ? "you're in it" : Where(near))}"));
            if (b.Climbable && b.Solid)
            {
                float up = MathF.Round(bb.Max.Y - feet.Y, 1) + 0f;   // + 0f: no "-0.0"
                if (d < 0.05f && MathF.Abs(up) < 0.15f) items.Add((d, $"ledge {name}: you're standing on it"));
                else if (MathF.Abs(up) < 12f) items.Add((d, FormattableString.Invariant($"ledge {name}: top edge {up:+0.0;-0.0;0.0} m from your feet, {Where(near)}")));
            }
        }
        string Up(float v) { v = MathF.Round(v, 1) + 0f; return v.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture); }   // + 0f: no "-0.0"
        // Threats come first and at any distance: crews shoot from far out (an enemy's shot range is up to 90 m).
        var threats = new List<(float D, string Text)>();
        foreach (var e in game.Entities)
        {
            switch (e)
            {
                case TreasureGlint g when Vector3.Distance(g.Spot, feet) < radius: items.Add((Vector3.Distance(g.Spot, feet), $"glint (hidden treasure, press interact by it): {Where(g.Spot)}, {Up(g.Spot.Y - feet.Y)} m up")); break;
                case Treasure t when Vector3.Distance(t.Spot, feet) < radius: items.Add((Vector3.Distance(t.Spot, feet), $"treasure: {Where(t.Spot)}, {Up(t.Spot.Y - feet.Y)} m up")); break;
                case Enemy en when !en.IsDefeated:
                {
                    float d = Vector3.Distance(en.Position, feet);
                    threats.Add((d, FormattableString.Invariant($"ENEMY {en.Name} ({en.State}): {Where(en.Position)}, {Up(en.Position.Y - feet.Y)} m up{(d <= 90f ? ", in rifle range" : "")} (aim: look at {en.Position.X:0.0} {en.Position.Y + 1.2f:0.0} {en.Position.Z:0.0})")));
                    break;
                }
                case EnemyBoat boat when !boat.IsLeaving && boat.Crew.FirstOrDefault(c => !c.IsDefeated) is Enemy lead:
                    threats.Add((Vector3.Distance(lead.Position, feet) + 0.01f, $"enemy boat: {boat.CrewAboard} aboard, {(boat.HasArrived ? FormattableString.Invariant($"stopped, they swim over in {boat.TimeUntilBoarding:0} s") : "still coming in")}, {Where(lead.Position)}"));
                    break;
            }
        }
        return threats.OrderBy(i => i.D).Concat(items.OrderBy(i => i.D).Take(20)).Select(i => i.Text).ToList();
    }

    static string Short(string s) { s = s.Replace("\n", " / "); return s.Length > 60 ? s[..57] + "..." : s; }
}
