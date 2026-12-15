using System.Globalization;
using System.Reflection;

namespace RelicEngine.Game;

/// <summary>
/// Every number and switch in GameSettings, changeable while the game runs, by name: "set JumpVelocity 8.2" in a
/// scenario, or "--set JumpVelocity=8.2" on the command line (any run: play, scenario, fuzz, self-test).
/// For trying a feature's numbers without rebuilding; when a value is right, write it into GameSettings.cs.
/// Recordings remember the changed values, so a replay plays with the same ones.
/// </summary>
public static class Tunables
{
    static readonly Dictionary<string, FieldInfo> fields = typeof(GameSettings)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => !f.IsLiteral && !f.IsInitOnly && (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool)))
        .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

    static readonly Dictionary<string, object> defaults = fields.ToDictionary(kv => kv.Key, kv => kv.Value.GetValue(null)!, StringComparer.OrdinalIgnoreCase);

    /// <summary>Only change how things look: not carried in recordings (a replay picks its own look).</summary>
    static readonly HashSet<string> LooksOnly = new(StringComparer.OrdinalIgnoreCase) { "PostProcessing", "ScreenShake", "HurtFlash", "SuppressVignette", "VignetteStrength", "VignetteStart", "VignetteWidth", "FilmGrain",
        "CinematicPost", "PostInTests", "GradeStrength", "GradeTemperature", "GradeVibrance", "GradeCurve", "Sharpen", "DofStrength", "CinematicWarmth", "CinematicVignette", "SurfaceWear", "BumpStrength", "DetailStrength", "ModelBumpStrength",
        "SkyDetail", "LeafLight", "RoomShade", "RoomShadeRadius", "PersonLook", "GroundLook",
        "ShadowCascade", "NearShadowRange", "NearShadowSoft", "Reflections",
        "LightShafts", "ShaftDust", "ShaftBlastDust", "ShaftReach", "DustHaze", "FloorGrime", "LensDirt", "HeatShimmer", "Skyline", "WindowRooms", "Glints", "Puddles", "StreetDust", "HazeDensity", "HazeHeight", "HazeRise", "HazeShaftDust", "FaceLook", "BlinkGap", "SmokeLook", "SmokeLinger", "AirMotes", "DecalLook" };

    /// <summary>Goes up on every change, so anything worked out from the settings knows to work it out again.</summary>
    public static int Version { get; private set; }

    public static IEnumerable<string> Names => fields.Keys.OrderBy(n => n);

    public static bool Has(string name) => fields.ContainsKey(name);

    public static object? Get(string name) => fields.TryGetValue(name, out var f) ? f.GetValue(null) : null;

    /// <summary>Set one by name. Returns null, or what's wrong (unknown name, not a number...).</summary>
    public static string? Set(string name, string value)
    {
        if (!fields.TryGetValue(name, out var f))
        {
            var close = fields.Keys.Where(k => k.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(k, StringComparison.OrdinalIgnoreCase)).Take(5).ToList();
            return $"no setting called {name}" + (close.Count > 0 ? $" (did you mean {string.Join(", ", close)}?)" : "");
        }
        object? parsed = f.FieldType == typeof(float) && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv) ? fv
                       : f.FieldType == typeof(int) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv) ? iv
                       : f.FieldType == typeof(bool) && bool.TryParse(value, out bool bv) ? bv : null;
        if (parsed == null) return $"{f.Name} is a {f.FieldType.Name}: \"{value}\" isn't one";
        f.SetValue(null, parsed);
        Version++;
        return null;
    }

    /// <summary>"Name=Value" (the command line's form).</summary>
    public static string? SetPair(string pair)
    {
        int eq = pair.IndexOf('=');
        return eq <= 0 ? $"\"{pair}\" should be Name=Value" : Set(pair[..eq].Trim(), pair[(eq + 1)..].Trim());
    }

    /// <summary>Every setting that isn't at its value in GameSettings.cs (looks left out), as text.</summary>
    public static Dictionary<string, string> Changed()
        => fields.Where(kv => !LooksOnly.Contains(kv.Key) && !Equals(kv.Value.GetValue(null), defaults[kv.Key]))
                 .ToDictionary(kv => kv.Value.Name, kv => Convert.ToString(kv.Value.GetValue(null), CultureInfo.InvariantCulture)!);

    /// <summary>Everything back to GameSettings.cs.</summary>
    public static void Reset()
    {
        foreach (var (name, f) in fields) f.SetValue(null, defaults[name]);
        Version++;
    }

    public static string Format(object? v) => v switch
    {
        null => "null",
        float x => x.ToString("0.####", CultureInfo.InvariantCulture),
        double x => x.ToString("0.####", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };
}
