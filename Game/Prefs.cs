using System.Text.Json;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The player's own options (the pause menu's Options page), kept apart from the story save in Saves/prefs.json
/// (tip: "Keybindings? A separate settings file"). Only these GameSettings names are written; each is a row of
/// the page with its range. Loaded once by Program.cs, in a real game run only: scenarios, replays and bots never
/// read the file (a player's sensitivity must not change how they play out), and only that run writes it (others save to memory).
/// </summary>
public static class Prefs
{
    /// <summary>The Options page's rows: label, GameSettings name, step, min, max.</summary>
    public static readonly (string Label, string Name, float Step, float Min, float Max)[] Rows =
    {
        ("Look sensitivity", nameof(GameSettings.MouseSensitivity), 0.00025f, 0.0005f, 0.01f),
        ("Aim sensitivity", nameof(GameSettings.AimLookSensitivity), 0.05f, 0.2f, 1.5f),
        ("Field of view", nameof(GameSettings.CameraFov), 5f, 50f, 90f),
        ("Volume", nameof(GameSettings.MasterVolume), 0.1f, 0f, 1f),
        ("Music", nameof(GameSettings.MusicVolume), 0.1f, 0f, 1f),
        ("Sound effects", nameof(GameSettings.SfxVolume), 0.1f, 0f, 1f),
        ("Subtitles", nameof(GameSettings.Subtitles), 0f, 0f, 0f),   // a switch
        ("Subtitle size", nameof(GameSettings.SubtitleScale), 0.2f, 0.8f, 1.6f),
        ("Subtitle backing", nameof(GameSettings.SubtitleBackdrop), 0.05f, 0.5f, 1f),
        ("Invert look Y", nameof(GameSettings.InvertLookY), 0f, 0f, 0f),
        // Comfort (motion and screen effects); new rows go at the end: scenarios reach rows by counting presses
        ("Screen shake", nameof(GameSettings.ScreenShake), 0.25f, 0f, 1f),   // also the FOV kick
        ("Damage flash", nameof(GameSettings.HurtFlash), 0.25f, 0f, 1f),
        ("Under-fire darkening", nameof(GameSettings.SuppressVignette), 0.1f, 0f, 1f),
        ("Vignette", nameof(GameSettings.VignetteStrength), 0.05f, 0f, 1f),
        ("Film grain", nameof(GameSettings.FilmGrain), 0.05f, 0f, 1f),
    };

    public static string SavePath = Path.Combine(AppContext.BaseDirectory, "Saves", "prefs.json");
    static string? memory;   // every other run (scenarios, replays, bots, tests): the "file"
    /// <summary>Set by Program.cs with Load, in a real game run only: nothing else ever writes the player's file.</summary>
    public static bool UseFile;

    /// <summary>Steps one row by dir (-1 / +1): a number within its range, a switch flips. Saves.</summary>
    public static void Step(int row, int dir)
    {
        var r = Rows[row];
        object? v = Tunables.Get(r.Name);
        if (v is bool b) Tunables.Set(r.Name, (!b).ToString());
        else if (v is float f)
            Tunables.Set(r.Name, Num(Math.Clamp(MathF.Round((f + dir * r.Step) / r.Step) * r.Step, r.Min, r.Max)));
        if (r.Name == nameof(GameSettings.MasterVolume)) GameAudio.ApplyVolume();
        Save();
    }

    /// <summary>The row's value as the page shows it.</summary>
    public static string Show(int row)
    {
        var r = Rows[row];
        return Tunables.Get(r.Name) switch
        {
            bool b => b ? "On" : "Off",
            float f when r.Name == nameof(GameSettings.MouseSensitivity) => $"{f / 0.0025f:0.0#}x",
            float f when r.Max <= 1f && r.Name != nameof(GameSettings.AimLookSensitivity) => $"{MathF.Round(f * 100f)}%",
            float f when r.Name == nameof(GameSettings.CameraFov) => $"{f:0}°",
            float f => $"{f:0.0#}x",
            var o => Tunables.Format(o),
        };
    }

    public static string Text() => JsonSerializer.Serialize(Rows.ToDictionary(r => r.Name, r => Tunables.Get(r.Name) is float f ? Num(f) : Tunables.Format(Tunables.Get(r.Name))),
                                                            new JsonSerializerOptions { WriteIndented = true });

    public static void Save()
    {
        string json = Text();
        if (!UseFile) { memory = json; return; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
            File.WriteAllText(SavePath + ".tmp", json);
            File.Move(SavePath + ".tmp", SavePath, overwrite: true);
        }
        catch (Exception ex) { Console.Error.WriteLine("Options weren't saved: " + ex.Message); }
    }

    /// <summary>Program.cs, a real game run only, before --set (so a --set still wins). A broken file is ignored.</summary>
    public static void Load()
    {
        try { if (File.Exists(SavePath)) Apply(File.ReadAllText(SavePath)); }
        catch (Exception ex) { Console.Error.WriteLine("Options didn't load: " + ex.Message); }
    }

    /// <summary>Only the known names, each kept within its row's range; anything else in the file is skipped.</summary>
    public static void Apply(string json)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
        foreach (var r in Rows)
        {
            if (!values.TryGetValue(r.Name, out string? text) || Tunables.Set(r.Name, text) != null) continue;
            if (Tunables.Get(r.Name) is float f) Tunables.Set(r.Name, Num(Math.Clamp(f, r.Min, r.Max)));
        }
    }

    // (Tunables.Format keeps 4 decimals: too few for the look sensitivity's 0.00025 steps)
    static string Num(float f) => f.ToString("0.#######", System.Globalization.CultureInfo.InvariantCulture);
}
