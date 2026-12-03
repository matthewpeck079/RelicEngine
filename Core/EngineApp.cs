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

    /// <summary>When set, an error during a frame is handed here and the engine stops, instead of crashing
    /// (replays and the fuzz bot report it). Unset, errors crash as usual.</summary>
    public Action<Exception>? OnError { get; set; }

    /// <summary>When set, called once a recording being played back has run out of frames.</summary>
    public Action? OnReplayEnd { get; set; }

    bool quitRequested;

    /// <summary>The scene that's running now.</summary>
    public Scene? CurrentScene => scene;

    /// <summary>Close the window at the end of this frame.</summary>
    public void Quit() => quitRequested = true;

    public void Run(Func<Scene> firstScene)
    {
        ConfigFlags flags = ConfigFlags.ResizableWindow;
        if (config.Msaa) flags |= ConfigFlags.Msaa4xHint;
        if (config.VSync && !Clock.Deterministic) flags |= ConfigFlags.VSyncHint;
        if (config.Hidden) flags |= ConfigFlags.HiddenWindow;
        SetConfigFlags(flags);

        InitWindow(config.Width, config.Height, config.Title);
        SetTargetFPS(Clock.Deterministic ? 0 : config.TargetFps);   // a replay's time doesn't come from the real clock: run flat out
        SetExitKey(KeyboardKey.Null); // Escape is used to free the mouse instead

        scene = firstScene();
        scene.Load();

        float accumulator = 0f;
        float step = config.FixedTimestep;

        int frame = 0;
        while (!WindowShouldClose() && !quitRequested)
        {
            if (OnError == null) Frame(ref accumulator, step, ref frame);
            else
            {
                try { Frame(ref accumulator, step, ref frame); }
                catch (Exception e) { OnError(e); break; }
            }
        }

        scene.Unload();
        CloseWindow();
    }

    /// <summary>
    /// The last frame before a scene change stays on screen while the next scene loads: black, for scenes that ask
    /// (the game: it then fades in from black, so the world never flashes frozen mid-load).
    /// shortcut: loading blocks the loop, so there's no spinner for slow loads; upgrade if levels ever load in the background.
    /// </summary>
    void DrawLoadingCover(Scene scene)
    {
        if (pendingScene != null && scene.CoverWhileLoading) DrawRectangle(0, 0, 1 << 15, 1 << 15, Color.Black);
    }

    void Frame(ref float accumulator, float step, ref int frame)
    {
        var scene = this.scene!;
        {
            // Real time, a fixed 1/60 s, or the recorded frame length when playing one back.
            if (!Clock.Tick()) { OnReplayEnd?.Invoke(); OnReplayEnd = null; Quit(); return; }
            var whole = Profiler.Measure("frame");
            Input.BeginFrame();
            float dt = Clock.Delta * TimeScale;
            if (stepRequested)
            {
                stepRequested = false;
                dt = step - accumulator + 1e-6f; // just enough for one physics step
            }

            using (Profiler.Measure("frame: update"))
                scene.Update(dt);
            Recorder.Checkpoint(0, scene);   // recordings keep the state here and after physics, to say where a replay went differently

            accumulator += dt;
            using (Profiler.Measure("frame: physics steps"))
                while (accumulator >= step)
                {
                    scene.FixedUpdate(step);
                    accumulator -= step;
                }
            Recorder.Checkpoint(1, scene);

            float alpha = accumulator / step;

            if (Target is RenderTexture2D target)
            {
                using (Profiler.Measure("frame: draw"))
                {
                    BeginTextureMode(target);
                    ClearBackground(scene.ClearColor);
                    scene.Draw(alpha);
                    DrawLoadingCover(scene);
                    EndTextureMode();
                }
                using (Profiler.Measure("frame: present (waits for the GPU)"))
                {
                    BeginDrawing();
                    EndDrawing();
                }
            }
            else
            {
                BeginDrawing();
                ClearBackground(scene.ClearColor);
                using (Profiler.Measure("frame: draw"))
                    scene.Draw(alpha);
                DrawLoadingCover(scene);
                using (Profiler.Measure("frame: present (waits for the GPU)"))
                    EndDrawing();
            }
            whole.Dispose();
            Profiler.EndFrame();
            AfterFrame?.Invoke(frame++);

            if (pendingScene != null)
            {
                scene.Unload();
                this.scene = scene = pendingScene();
                pendingScene = null;
                scene.Load();
                accumulator = 0f;
            }
        }
    }
}
