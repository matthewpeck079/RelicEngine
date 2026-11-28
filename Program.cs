using RelicEngine.Core;
using RelicEngine.Editor;
using RelicEngine.Game;

// One program, two tools: RelicEngine.exe is the game, RelicEditor.exe (the same file, renamed by
// build-exe.bat) is the level editor. "--editor" also opens the editor.
string exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
bool editor = args.Contains("--editor") || exeName.Contains("Editor", StringComparison.OrdinalIgnoreCase);

var config = new EngineConfig(
    Width: editor ? 1600 : GameSettings.WindowWidth,
    Height: editor ? 900 : GameSettings.WindowHeight,
    Title: editor ? "Relic Level Editor" : GameSettings.WindowTitle,
    TargetFps: GameSettings.TargetFps,
    FixedTimestep: GameSettings.FixedTimestep,
    VSync: GameSettings.VSync,
    Msaa: GameSettings.Msaa);

GameActions.RegisterDefaultBindings();

// The scene is created after the window opens, so it can load GPU resources.
new EngineApp(config).Run(() => editor ? new EditorScene() : new GameScene(GameSettings.StartLevel));
