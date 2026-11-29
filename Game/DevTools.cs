using System.Numerics;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Developer settings changed from the F3 menu. They're static, so they last across level loads
/// (restart a level and the colliders stay on, slow motion stays slow, and so on).
/// </summary>
public static class DevTools
{
    public static bool MenuOpen;
    public static bool ShowInfo = GameSettings.ShowDebugOnStart;
    public static bool ShowColliders;
    public static bool HideHud;
    public static bool Textures = true;
    public static bool Bumps = true;
    public static bool Wind = true;        // plants sway, leaves quiver
    public static bool Ambience = true;    // falling leaves, butterflies, birds, mist
    public static bool Foliage = true;     // the painted foliage layer
    // Lighting engine (F3 menu, Lighting)
    public static bool Shadows = true;
    public static bool PointLights = true;
    public static bool Specular = true;
    public static bool AmbientOcclusion = true;
    public static bool Bloom = true;
    public static bool SunShafts = true;
    public static bool ToneMapping = true;

    /// <summary>Game speed choices (time scale). Paused + "Step one frame" for frame-by-frame testing.</summary>
    public static readonly (string Name, float Scale)[] Speeds =
    {
        ("Paused", 0f), ("0.1x", 0.1f), ("0.25x", 0.25f), ("0.5x", 0.5f), ("1x", 1f), ("2x", 2f), ("4x", 4f),
    };
    public const int NormalSpeed = 4;
    public static int SpeedIndex = NormalSpeed;

    /// <summary>A saved teleport spot per level file.</summary>
    public static readonly Dictionary<string, Vector3> SavedSpots = new();

    /// <summary>Which instance of each tag "Teleport" went to last, so pressing it again goes to the next one.</summary>
    public static readonly Dictionary<string, int> TagCursor = new();

    public static string LastTab = "";
}

/// <summary>
/// A story system the F3 menu can show and drive: a line saying where it's at, and buttons that
/// jump its beats (for testing a scene without playing up to it). Any entity that implements this
/// shows up in the menu's Story tab by itself.
/// </summary>
public interface IStoryDebug
{
    string DebugTitle { get; }
    string DebugStatus { get; }
    IEnumerable<(string Label, Action Run)> DebugActions { get; }
}

/// <summary>Timestamped list of story events and subtitles, shown in the F3 menu's Log tab.</summary>
public static class StoryLog
{
    public readonly record struct Entry(double Time, string Text);

    const int Max = 300;
    static readonly List<Entry> entries = new();

    public static IReadOnlyList<Entry> Entries => entries;

    public static void Add(string text)
    {
        RelicEngine.Core.EventLog.Add("story", "log", text);
        entries.Add(new Entry(RelicEngine.Core.Clock.Now, text));
        if (entries.Count > Max) entries.RemoveAt(0);
    }

    public static void Clear() => entries.Clear();
}
