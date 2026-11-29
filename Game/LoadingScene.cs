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

        // The words fade in, in the same old-book italic as the chapter titles.
        float a = Math.Clamp(time / 0.8f, 0f, 1f) * Math.Clamp((GameSettings.LoadingScreenTime - time) / 0.5f, 0f, 1f);
        HudStyle.Centered(text, h / 2f - HudStyle.Px(30), 46, HudStyle.Fade(HudStyle.Ink, a), serif: true, italic: true);

        // A thin turning ring, bottom-right.
        float start = time * 260f;
        var c = new Vector2(w - HudStyle.Px(60), h - HudStyle.Px(60));
        DrawRing(c, HudStyle.Px(13), HudStyle.Px(15), 0f, 360f, 48, HudStyle.Fade(HudStyle.Ink, 0.15f * a));
        DrawRing(c, HudStyle.Px(13), HudStyle.Px(15), start, start + 100f, 24, HudStyle.Fade(HudStyle.Gold, a));
    }
}
