using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Stand-in for a cutscene: a black screen with a line of text and a spinning loading ring in the
/// bottom-left corner. After a few seconds it loads the next level.
/// </summary>
public sealed class LoadingScene : Scene
{
    readonly string nextLevel;
    readonly string text;
    readonly Camera3D camera = new(Vector3.One, Vector3.Zero, Vector3.UnitY, 45f, CameraProjection.Perspective);
    float time;
    bool leaving;

    readonly Func<Scene>? backToEditor;

    public LoadingScene(string nextLevel, string text, Func<Scene>? backToEditor = null)
    {
        this.backToEditor = backToEditor;
        this.nextLevel = nextLevel;
        this.text = text;
        ClearColor = Color.Black;
    }

    public override Camera3D Camera => camera;

    public override void Load()
    {
        Hud.Clear();
        StoryLog.Add($"Cutscene screen: \"{text}\" (then {nextLevel})");
    }

    public override void Update(float dt)
    {
        time += dt;
        if (!leaving && time >= GameSettings.LoadingScreenTime)
        {
            leaving = true;
            string level = nextLevel;
            var back = backToEditor;
            EngineApp.Instance?.ChangeScene(() => new GameScene(level, backToEditor: back));
        }
    }

    public override void Draw(float alpha)
    {
        int w = GetScreenWidth();
        int h = GetScreenHeight();

        const int size = 40;
        DrawText(text, (w - MeasureText(text, size)) / 2, h / 2 - size / 2, size, new Color((byte)200, (byte)200, (byte)200, (byte)255));

        // Spinning ring, bottom-left.
        float start = time * 300f;
        DrawRing(new Vector2(60f, h - 60f), 14f, 22f, start, start + 270f, 36, Color.RayWhite);
    }
}
