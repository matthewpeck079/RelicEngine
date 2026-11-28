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
    bool Msaa,
    bool Hidden = false);   // no visible window (used to render screenshots in the background)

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

    /// <summary>Game speed: 1 = normal, 0.5 = slow motion, 0 = paused. Applies to Update and physics.</summary>
    public float TimeScale { get; set; } = 1f;
    bool stepRequested;

    /// <summary>Advance exactly one physics step on the next frame (for stepping while paused).</summary>
    public void StepOneFrame() => stepRequested = true;

    public EngineApp(EngineConfig config)
    {
        this.config = config;
        Instance = this;
    }

    /// <summary>Swap to a new scene at the end of the current frame.</summary>
    public void ChangeScene(Func<Scene> factory) => pendingScene = factory;

    /// <summary>When set, every frame is drawn into this texture instead of the window (background screenshots).</summary>
    public RenderTexture2D? Target { get; set; }

    /// <summary>Called after each frame is drawn, with the frame number.</summary>
    public Action<int>? AfterFrame { get; set; }

    bool quitRequested;

    /// <summary>The scene that's running now.</summary>
    public Scene? CurrentScene => scene;

    /// <summary>Close the window at the end of this frame.</summary>
    public void Quit() => quitRequested = true;

    public void Run(Func<Scene> firstScene)
    {
        ConfigFlags flags = ConfigFlags.ResizableWindow;
        if (config.Msaa) flags |= ConfigFlags.Msaa4xHint;
        if (config.VSync) flags |= ConfigFlags.VSyncHint;
        if (config.Hidden) flags |= ConfigFlags.HiddenWindow;
        SetConfigFlags(flags);

        InitWindow(config.Width, config.Height, config.Title);
        SetTargetFPS(config.TargetFps);
        SetExitKey(KeyboardKey.Null); // Escape is used to free the mouse instead

        scene = firstScene();
        scene.Load();

        float accumulator = 0f;
        float step = config.FixedTimestep;

        int frame = 0;
        while (!WindowShouldClose() && !quitRequested)
        {
            // Clamp huge frame spikes (window drag, breakpoints) so physics doesn't explode.
            float dt = MathF.Min(GetFrameTime(), 0.25f) * TimeScale;
            if (stepRequested)
            {
                stepRequested = false;
                dt = step - accumulator + 1e-6f; // just enough for one physics step
            }

            scene.Update(dt);

            accumulator += dt;
            while (accumulator >= step)
            {
                scene.FixedUpdate(step);
                accumulator -= step;
            }

            float alpha = accumulator / step;

            if (Target is RenderTexture2D target)
            {
                BeginTextureMode(target);
                ClearBackground(scene.ClearColor);
                scene.Draw(alpha);
                EndTextureMode();
                BeginDrawing();
                EndDrawing();
            }
            else
            {
                BeginDrawing();
                ClearBackground(scene.ClearColor);
                scene.Draw(alpha);
                EndDrawing();
            }
            AfterFrame?.Invoke(frame++);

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
