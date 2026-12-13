using System.Globalization;
using System.Numerics;
using System.Reflection;
using RelicEngine.Core;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// Reads any value in the running game by a dotted name, for scenario "get", "expect" and "waituntil":
///   player.State  player.Position.Y  player.Velocity.length  player.Health  player.facingYaw (private ones too)
///   game.LevelFile  game.TestEnemies   camera.Yaw   level.Name   settings.JumpVelocity   clock.Now   hud.Subtitle.Length
///   scene.type      the scene's class name (LauncherScene, GameScene); scene.Focus and the like read the scene itself
///   count.Enemy     how many entities of that type are in the scene (any class name: Treasure, EnemyBoat...)
///   sound.reload    how many times GameAudio asked for that sound this scene (file or not; headless runs count too)
///   event.reloaded  how many EventLog events of that kind there are (fired, reload, reloaded, switched, dryfire...)
///   flag.met_wade   true when that story flag is set (StoryState.Flags)
/// Vectors also have .length and .hlength (across the ground). Lists and arrays have .Count / .Length.
/// </summary>
public static class Probe
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy | BindingFlags.IgnoreCase;

    public static object? Read(GameScene? game, string path)
    {
        var parts = path.Split('.');
        string root = parts[0].ToLowerInvariant();
        if (root == "count")
        {
            if (game == null) throw new InvalidOperationException("no game to count in");
            if (parts.Length != 2) throw new ArgumentException("count.<TypeName>, like count.Enemy");
            return game.Entities.Count(e => e.IsAlive && e.GetType().Name.Equals(parts[1], StringComparison.OrdinalIgnoreCase));
        }
        if (root == "sound")
        {   // sound.reload: how many times GameAudio asked for that sound this scene (headless runs listen too)
            // sound.pan.shot_ak: where its last play from a place sat, -1 left .. +1 right of the camera
            if (parts.Length == 3 && parts[1] == "pan" && GameAudio.Names.Contains(parts[2])) return GameAudio.Pan(parts[2]);
            if (parts.Length != 2 || !GameAudio.Names.Contains(parts[1])) throw new ArgumentException($"sound.<name>, one of: {string.Join(", ", GameAudio.Names)}");
            return GameAudio.Asked(parts[1]);
        }
        if (root == "event")
        {   // event.reloaded: how many events of that one-word kind the EventLog holds (the last 20000)
            if (parts.Length != 2) throw new ArgumentException("event.<kind>, like event.reloaded");
            return EventLog.Last(int.MaxValue).Count(e => e.Kind.Equals(parts[1], StringComparison.OrdinalIgnoreCase));
        }
        if (root == "flag")
        {   // flag.met_wade: is that story flag set (StoryState.Flags: level things' "sets"/"needs")
            if (parts.Length != 2) throw new ArgumentException("flag.<name>, like flag.met_wade");
            return StoryState.Flags.Contains(parts[1]);
        }
        object? value; Type type;
        switch (root)
        {
            case "player": value = game?.TestPlayer ?? throw new InvalidOperationException("no player here"); type = value.GetType(); break;
            case "game": value = game ?? throw new InvalidOperationException("no game here"); type = value.GetType(); break;
            case "use": value = game?.TestUse ?? throw new InvalidOperationException("nothing to use here"); type = value.GetType(); break;
            case "camera": value = game?.TestCamera ?? throw new InvalidOperationException("no camera here"); type = value.GetType(); break;
            case "level": value = game?.TestLevel ?? throw new InvalidOperationException("no level here"); type = value.GetType(); break;
            case "settings": value = null; type = typeof(GameSettings); break;
            case "clock": value = null; type = typeof(Clock); break;
            case "hud": value = null; type = typeof(Hud); break;
            case "juice": value = null; type = typeof(Juice); break;   // juice.HitStops, juice.Shakes
            case "strip": value = null; type = typeof(ScenarioRunner.Strip); break;   // strip.Flicker: the last strip's worst flash
            case "walk": value = null; type = typeof(ScenarioRunner.Walk); break;     // walk.StuckFrames: the last walkto's numbers
            case "scene": value = EngineApp.Instance?.CurrentScene ?? throw new InvalidOperationException("no scene"); type = value.GetType(); break;
            default: throw new ArgumentException($"\"{parts[0]}\" isn't something to look in: player, game, camera, level, settings, clock, hud, strip, scene, count or sound");
        }
        for (int i = 1; i < parts.Length; i++)
        {
            string name = parts[i];
            if (root == "scene" && i == 1 && name == "type") { value = type.Name; type = typeof(string); continue; }   // scene.type == LauncherScene
            if (value is Vector3 v3 && name is "length" or "hlength")
                { value = name == "length" ? v3.Length() : new Vector2(v3.X, v3.Z).Length(); type = typeof(float); continue; }
            if (value is Vector2 v2 && name == "length") { value = v2.Length(); type = typeof(float); continue; }
            var member = type.GetMember(name, MemberTypes.Field | MemberTypes.Property, Any).FirstOrDefault()
                         ?? throw new ArgumentException($"{string.Join('.', parts[..i])} has nothing called {name}");
            value = member switch
            {
                FieldInfo f => f.GetValue(f.IsStatic ? null : value),
                PropertyInfo p => p.GetValue(p.GetMethod?.IsStatic == true ? null : value),
                _ => null,
            };
            if (value == null) { if (i < parts.Length - 1) throw new InvalidOperationException($"{string.Join('.', parts[..(i + 1)])} is empty"); break; }
            type = value.GetType();
        }
        return value;
    }

    /// <summary>Compare a value with text from a script: numbers (== != &lt; &lt;= &gt; &gt;= ~ for "about", within tolerance),
    /// or names, true/false and text (== and != only, any case).</summary>
    public static bool Compare(object? actual, string op, string expected, float tolerance)
    {
        if (actual != null && double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out double want) && IsNumber(actual))
        {
            double got = Convert.ToDouble(actual, CultureInfo.InvariantCulture);
            return op switch
            {
                "==" => got == want, "!=" => got != want, "<" => got < want, "<=" => got <= want, ">" => got > want, ">=" => got >= want,
                "~" or "~=" => Math.Abs(got - want) <= tolerance,
                _ => throw new ArgumentException($"don't know the comparison {op} (== != < <= > >= ~)"),
            };
        }
        string text = actual is null ? "null"   // Convert.ToString(null) is "", which would never match "null"
            : actual is Vector3 v ? string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##}", v.X, v.Y, v.Z)
            : Convert.ToString(actual, CultureInfo.InvariantCulture) ?? "null";
        bool same = text.Equals(expected, StringComparison.OrdinalIgnoreCase);
        return op switch
        {
            "==" or "~" or "~=" => same, "!=" => !same,
            _ => throw new ArgumentException($"{text} isn't a number, so only == and != work on it"),
        };
    }

    static bool IsNumber(object o) => o is float or double or int or long or short or byte or uint or decimal;

    public static string Show(object? v) => v is Vector3 p
        ? string.Format(CultureInfo.InvariantCulture, "({0:0.###} {1:0.###} {2:0.###})", p.X, p.Y, p.Z)
        : Tunables.Format(v);
}
