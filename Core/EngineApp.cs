using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

public sealed record EngineConfig(
    int Width,
    int Height,
    string Title,
    int TargetFps,
    float FixedTimestep,
    bool VSync,
    bool Msaa);

/// <summary>
/// Owns the window and the main loop.
/// Per frame:  Update(dt)  ->  FixedUpdate(step) x N  ->  Draw(alpha)
/// Physics runs at a fixed rate; rendering interpolates between physics steps.
/// </summary>
public sealed class EngineApp
{
    public static EngineApp? Instance { get; private set; }

    readonly EngineConfig config;
    Scene? scene;
    Func<Scene>? pendingScene;

    public EngineConfig Config => config;

    public EngineApp(EngineConfig config)
    {
        this.config = config;
        Instance = this;
    }

    /// <summary>Swap to a new scene at the end of the current frame.</summary>
    public void ChangeScene(Func<Scene> factory) => pendingScene = factory;

    public void Run(Func<Scene> firstScene)
    {
        ConfigFlags flags = ConfigFlags.ResizableWindow;
        if (config.Msaa) flags |= ConfigFlags.Msaa4xHint;
        if (config.VSync) flags |= ConfigFlags.VSyncHint;
        SetConfigFlags(flags);

        InitWindow(config.Width, config.Height, config.Title);
        SetTargetFPS(config.TargetFps);
        SetExitKey(KeyboardKey.Null); // Escape is used to free the mouse instead

        scene = firstScene();
        scene.Load();

        float accumulator = 0f;
        float step = config.FixedTimestep;

        while (!WindowShouldClose())
        {
            // Clamp huge frame spikes (window drag, breakpoints) so physics doesn't explode.
            float dt = MathF.Min(GetFrameTime(), 0.25f);

            scene.Update(dt);

            accumulator += dt;
            while (accumulator >= step)
            {
                scene.FixedUpdate(step);
                accumulator -= step;
            }

            float alpha = accumulator / step;

            BeginDrawing();
            ClearBackground(scene.ClearColor);
            scene.Draw(alpha);
            EndDrawing();

            if (pendingScene != null)
            {
                scene.Unload();
                scene = pendingScene();
                pendingScene = null;
                scene.Load();
                accumulator = 0f;
            }
        }

        scene.Unload();
        CloseWindow();
    }
}
