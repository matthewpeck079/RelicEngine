using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection.Metadata;
using Raylib_cs;

[assembly: MetadataUpdateHandler(typeof(RelicEngine.Game.LiveReload))]

namespace RelicEngine.Game;

/// <summary>
/// The live window: play while Claude works, and see each change land in the game you're playing.
/// RelicLive.exe (the game renamed, like RelicEditor.exe) starts the game from the project under "dotnet watch":
/// code edits are hot-reloaded into the running game, and an edit .NET can't patch in restarts it by itself.
/// In the game ("--live"), the project's Content folder is watched: when a level or model is rebuilt or an asset is
/// placed, the file is copied next to the exe, the changed models are dropped from memory, and the level reloads
/// round the player, who stays where they stand. A code update reloads the level the same way, so changes to how a
/// level is built show too, and rebuilds the shaders made once per run (ReloadShaders), so GLSL edits show. A note in
/// the top right corner says what changed (or which shader didn't build: ShaderCheck).
/// Live play only: it reads the real clock and files, so background runs never turn it on.
/// </summary>
public static class LiveReload
{
    public static bool On { get; private set; }

    static FileSystemWatcher? watcher;
    static string? source, target;                       // the project's Content folder, and the one next to the exe
    static readonly ConcurrentDictionary<string, byte> pending = new();
    static long lastEvent;                               // Environment.TickCount64 of the newest file change
    static volatile bool codeChanged;
    static string note = "watching for changes";
    static long noteAt;

    /// <summary>RelicLive.exe started on its own: start the game from the project under dotnet watch, so code edits
    /// hot-reload into it. Returns false (play here instead) when there's no project or no dotnet to do it with.</summary>
    public static bool LaunchUnderWatch()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_WATCH") != null) return false;   // already under it
        if (LevelLoader.ProjectLevelFolder() is not { } levels || Directory.GetParent(levels)?.Parent is not { } project) return false;
        try
        {
            // An edit hot reload can't patch in (a new field, a changed signature) restarts the game without asking.
            Environment.SetEnvironmentVariable("DOTNET_WATCH_RESTART_ON_RUDE_EDIT", "true");
            Process.Start(new ProcessStartInfo("dotnet", $"watch --project \"{Path.Combine(project.FullName, "RelicEngine.csproj")}\" run -- --live")
            {
                WorkingDirectory = project.FullName,
                UseShellExecute = true,                  // its own window: the build log and hot-reload messages
            });
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Couldn't start dotnet watch ({e.Message}); playing live without code reload.");
            return false;
        }
    }

    /// <summary>Turn live mode on: watch the project's Content folder.</summary>
    public static void Start()
    {
        if (On) return;
        On = true;
        target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Content"));
        if (LevelLoader.ProjectLevelFolder() is { } levels && Directory.GetParent(levels) is { } content)
            source = Path.GetFullPath(content.FullName);
        if (source == null || !Directory.Exists(source)) { note = "no project Content folder found: nothing to watch"; return; }
        watcher = new FileSystemWatcher(source)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,              // a kit rebuild writes dozens of files at once
        };
        FileSystemEventHandler seen = (_, e) => Seen(e.FullPath);
        watcher.Changed += seen;
        watcher.Created += seen;
        watcher.Renamed += (_, e) => Seen(e.FullPath);
        // Too many changes at once to list: take every file written in the last minute instead.
        watcher.Error += (_, _) =>
        {
            foreach (string f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                if (File.GetLastWriteTimeUtc(f) > DateTime.UtcNow.AddMinutes(-1)) Seen(f);
        };
        watcher.EnableRaisingEvents = true;
        Note($"watching {source}");
    }

    static void Seen(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".glb" or ".json" or ".png" or ".wav" or ".ogg")) return;
        pending[path] = 0;
        lastEvent = Environment.TickCount64;
    }

    // .NET calls these after each hot reload (MetadataUpdateHandler).
    internal static void ClearCache(Type[]? types) { }
    internal static void UpdateApplication(Type[]? types) => codeChanged = true;

    /// <summary>Each frame, on the main thread: true when the level should reload now. Changed files are copied in
    /// first; `models` are the models to drop from memory before the reload (ModelLibrary.Forget).</summary>
    public static bool Poll(out List<string> models)
    {
        models = null!; // Only populated when a reload is returned.
        if (!On) return false;
        if (codeChanged)
        {
            codeChanged = false;
            models = new List<string>();
            Note("code updated");
            ReloadShaders();                             // a GLSL failure's note replaces "code updated"
            return true;
        }
        // A rebuild writes its files over a few seconds: wait until it's been quiet for 1.5 s, then reload once.
        if (pending.IsEmpty || Environment.TickCount64 - lastEvent < 1500) return false;
        models = new List<string>();
        var names = new List<string>();
        foreach (string path in pending.Keys.ToList())
        {
            pending.TryRemove(path, out _);
            if (!File.Exists(path)) continue;
            try
            {
                if (source != null && target != null && source != target)
                {
                    string dest = Path.Combine(target, Path.GetRelativePath(source, path));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(path, dest, overwrite: true);
                }
            }
            catch (IOException)
            {
                pending[path] = 0;                       // still being written: try again once it's quiet
                lastEvent = Environment.TickCount64;
                continue;
            }
            names.Add(Path.GetFileName(path));
            if (Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase))
                models.Add(Path.GetFileNameWithoutExtension(path));
        }
        if (names.Count == 0) return false;
        Note(names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more");
        return true;
    }

    /// <summary>Shaders made once per run are dropped, so an edited GLSL string builds on the next draw (the level's own
    /// shaders are made again with it). Main thread only (GL). Scenarios too ("shaders reload").</summary>
    internal static void ReloadShaders()
    {
        FoliageShading.Reload();                         // first: ModelShading.Reload lights these again
        RubblePool.Reload();
        ModelShading.Reload();
        NatureRenderer.ReloadShaders();
        LightEngine.Shadow?.ReloadShaders();
    }

    internal static void Note(string text)
    {
        note = text;
        noteAt = Environment.TickCount64;
        Console.WriteLine($"[live] {text}");
    }

    /// <summary>The corner note: LIVE, and what changed last and how long ago.</summary>
    public static void DrawNote(int screenWidth)
    {
        if (!On) return;
        double ago = (Environment.TickCount64 - noteAt) / 1000.0;
        string line = $"LIVE  ·  {note}  ·  {(ago < 60 ? $"{ago:0}s" : $"{ago / 60:0}m")} ago";
        float tw = HudStyle.Measure(line, 12, bold: true, tracking: 1.5f);
        float x = screenWidth - tw - HudStyle.Px(30), y = HudStyle.Px(14);
        HudStyle.Panel(new Rectangle(x - HudStyle.Px(14), y, tw + HudStyle.Px(28), HudStyle.Px(28)), 0.8f, 14f);
        // Fresh changes in gold for a few seconds, then quiet.
        HudStyle.Text(line, x, y + HudStyle.Px(7), 12, ago < 4 ? HudStyle.Gold : new Color((byte)200, (byte)200, (byte)200, (byte)230),
                      bold: true, tracking: 1.5f);
    }
}
