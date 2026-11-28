using System.Text.Json;

namespace RelicEngine.Game;

/// <summary>The game as a whole: its title, which level it starts on, and the levels in order.</summary>
public sealed class GameConfigData
{
    public string Title { get; set; } = GameSettings.WindowTitle;
    public string StartLevel { get; set; } = GameSettings.StartLevel;
    public List<string> Levels { get; set; } = GameSettings.Levels.ToList();
}

/// <summary>Reads and writes Content/game.json (made in the level editor's Game panel).</summary>
public static class GameConfig
{
    const string FileName = "game.json";
    static GameConfigData? current;

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static GameConfigData Current => current ??= Load();

    static string PathIn(string contentFolder) => Path.Combine(contentFolder, FileName);

    static GameConfigData Load()
    {
        try
        {
            string path = PathIn(Path.Combine(AppContext.BaseDirectory, "Content"));
            if (File.Exists(path))
                return JsonSerializer.Deserialize<GameConfigData>(File.ReadAllText(path), Options) ?? new GameConfigData();
        }
        catch (Exception)
        {
            // A broken game.json falls back to the built-in settings.
        }
        return new GameConfigData();
    }

    /// <summary>Save next to the exe and into the project (so the next build keeps it).</summary>
    public static void Save(GameConfigData data)
    {
        current = data;
        string json = JsonSerializer.Serialize(data, Options);
        var folders = new List<string> { Path.Combine(AppContext.BaseDirectory, "Content") };
        if (LevelLoader.ProjectLevelFolder() is { } levels && Directory.GetParent(levels) is { } content
            && Path.GetFullPath(content.FullName) != Path.GetFullPath(folders[0]))
            folders.Add(content.FullName);
        foreach (string folder in folders)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(PathIn(folder), json);
        }
    }
}
