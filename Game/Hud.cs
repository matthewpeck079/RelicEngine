using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Shared on-screen story text: one subtitle line at a time (dialogue, warnings) and the
/// "Press E to ..." interaction prompt. Everything that talks or can be interacted with uses this,
/// so subtitles never overlap and all prompts look the same.
/// </summary>
public static class Hud
{
    static readonly Color PromptColor = new((byte)255, (byte)215, (byte)110, (byte)255);
    static readonly Color Backdrop = new((byte)0, (byte)0, (byte)0, (byte)150);

    static string subtitle = "";
    static float subtitleTimer;

    /// <summary>Show a subtitle line (replaces whatever is showing).</summary>
    public static void Say(string text, float seconds = GameSettings.SubtitleTime)
    {
        StoryLog.Add($"Subtitle: \"{text}\"");
        subtitle = text;
        subtitleTimer = seconds;
    }

    public static void Clear()
    {
        subtitle = "";
        subtitleTimer = 0f;
    }

    public static void Update(float dt) => subtitleTimer -= dt;

    /// <summary>The current (or last) subtitle line.</summary>
    public static string Subtitle => subtitle;

    public static bool SubtitleShowing => subtitleTimer > 0f && subtitle.Length > 0;

    /// <summary>Seconds since the last subtitle disappeared (0 while one is showing).</summary>
    public static float SinceSubtitleEnded => MathF.Max(0f, -subtitleTimer);

    public static void DrawSubtitle()
    {
        if (!SubtitleShowing) return;
        const int size = 24;
        int width = MeasureText(subtitle, size);
        int x = (GetScreenWidth() - width) / 2;
        int y = (int)(GetScreenHeight() * 0.8f);
        DrawRectangle(x - 14, y - 8, width + 28, size + 16, Backdrop);
        DrawText(subtitle, x, y, size, Color.RayWhite);
    }

    public static void DrawPrompt(string text)
    {
        const int size = 22;
        int width = MeasureText(text, size);
        int x = (GetScreenWidth() - width) / 2;
        int y = (int)(GetScreenHeight() * 0.64f);
        DrawRectangle(x - 12, y - 8, width + 24, size + 16, new Color((byte)0, (byte)0, (byte)0, (byte)140));
        DrawText(text, x, y, size, PromptColor);
    }
}
