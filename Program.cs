using RelicEngine.Core;
using RelicEngine.Game;

var config = new EngineConfig(
    Width: GameSettings.WindowWidth,
    Height: GameSettings.WindowHeight,
    Title: GameSettings.WindowTitle,
    TargetFps: GameSettings.TargetFps,
    FixedTimestep: GameSettings.FixedTimestep,
    VSync: GameSettings.VSync,
    Msaa: GameSettings.Msaa);

GameActions.RegisterDefaultBindings();

// The scene is created after the window opens, so it can load GPU resources.
new EngineApp(config).Run(() => new GameScene(GameSettings.StartLevel));
