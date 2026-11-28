using RelicEngine.Core;
using RelicEngine.Editor;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

// One program, two tools: RelicEngine.exe is the game, RelicEditor.exe (the same file, renamed by
// build-exe.bat) is the level editor. "--editor" also opens the editor.
// "--shots <folder>" renders pictures in the background (no window) and quits:
// the editor, or the game with "--play <level.json>".
// "--selftest <folder>" builds a level from nothing in the editor, plays it and writes a report.
string exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
string? Arg(string name) => Array.IndexOf(args, name) is int i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
string? shots = Arg("--shots");
string? play = Arg("--play");
string? selftest = Arg("--selftest");
string? poses = Arg("--poses");          // "--poses <folder>": a picture of every character pose
if (poses != null) shots ??= poses;
if (selftest != null) shots ??= selftest;
bool editor = selftest != null || play == null && poses == null && (args.Contains("--editor") || exeName.Contains("Editor", StringComparison.OrdinalIgnoreCase));

var config = new EngineConfig(
    Width: editor ? 1600 : GameSettings.WindowWidth,
    Height: editor ? 900 : GameSettings.WindowHeight,
    Title: editor ? "Relic Level Editor" : GameConfig.Current.Title,
    TargetFps: GameSettings.TargetFps,
    FixedTimestep: GameSettings.FixedTimestep,
    VSync: GameSettings.VSync,
    Msaa: GameSettings.Msaa,
    Hidden: shots != null);

GameActions.RegisterDefaultBindings();

var app = new EngineApp(config);
if (selftest != null) SelfTest.Attach(app, selftest);
else if (shots != null) ShotRunner.Attach(app, shots, play);

// The scene is created after the window opens, so it can load GPU resources.
app.Run(() =>
{
    if (shots != null) app.Target = LoadRenderTexture(config.Width, config.Height);
    if (poses != null) return new PoseSheetScene();
    return editor ? new EditorScene() : new GameScene(play ?? GameConfig.Current.StartLevel);
});
