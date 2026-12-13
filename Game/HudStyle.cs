using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// How the game's on-screen text and panels look: a clean sans for the HUD (Segoe UI), an old-book serif
/// for titles (Palatino), soft shadows instead of hard black outlines, and warm off-white instead of pure
/// white. Fonts come from Windows' fonts folder (RELIC_FONT_DIR can point elsewhere); raylib's own font is
/// the fallback. Everything is sized for 1080p and scales with the window (Scale).
/// </summary>
public static class HudStyle
{
    public static readonly Color Ink = new((byte)244, (byte)238, (byte)226, (byte)255);       // warm white
    public static readonly Color Dim = new((byte)200, (byte)192, (byte)176, (byte)255);
    public static readonly Color Gold = new((byte)236, (byte)196, (byte)104, (byte)255);
    public static readonly Color Danger = new((byte)232, (byte)84, (byte)64, (byte)255);
    public static readonly Color Shade = new((byte)10, (byte)8, (byte)6, (byte)255);

    /// <summary>1 at 1080p; text and spacing grow and shrink with the window.</summary>
    public static float Scale => Math.Clamp(GetScreenHeight() / 1080f, 0.6f, 2f);

    public static int Px(float v) => (int)MathF.Round(v * Scale);

    // ---------------------------------------------------------------- fonts

    enum Face { Sans, SansBold, Serif, SerifItalic }
    static readonly Dictionary<(Face, int), Font> fonts = new();
    static string? folder;

    static readonly int[] Codepoints = Enumerable.Range(32, 95).Concat(Enumerable.Range(0xA0, 0x60))
        .Concat(new[] { 0x2014, 0x2013, 0x2026, 0x2022, 0x00B7, 0x2018, 0x2019, 0x201C, 0x201D, 0x2191, 0x2193 }).ToArray();

    static Font Get(Face face, int size)
    {
        size = Math.Max(8, size);
        if (fonts.TryGetValue((face, size), out var f)) return f;
        folder ??= Environment.GetEnvironmentVariable("RELIC_FONT_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string[] files = face switch
        {
            Face.Sans => new[] { "segoeui.ttf", "arial.ttf" },
            Face.SansBold => new[] { "seguisb.ttf", "segoeuib.ttf", "arialbd.ttf" },
            Face.Serif => new[] { "pala.ttf", "georgia.ttf" },
            _ => new[] { "palai.ttf", "georgiai.ttf", "pala.ttf", "georgia.ttf" },
        };
        f = GetFontDefault();
        foreach (string file in files)
        {
            string path = Path.Combine(folder, file);
            if (!File.Exists(path)) continue;
            Font loaded = LoadFontEx(path, size, Codepoints, Codepoints.Length);
            if (loaded.Texture.Id == 0) continue;
            SetTextureFilter(loaded.Texture, TextureFilter.Bilinear);
            f = loaded;
            break;
        }
        fonts[(face, size)] = f;
        return f;
    }

    static Font FontFor(bool bold, bool serif, bool italic, int size)
        => Get(serif ? (italic ? Face.SerifItalic : Face.Serif) : bold ? Face.SansBold : Face.Sans, size);

    static float Spacing(Font f, int size) => f.Texture.Id == GetFontDefault().Texture.Id ? size / 10f : 0f;

    // ---------------------------------------------------------------- text

    /// <summary>Width of text at a 1080p size.</summary>
    public static float Measure(string text, float size, bool bold = false, bool serif = false, bool italic = false, float tracking = 0f)
    {
        int px = Px(size);
        var f = FontFor(bold, serif, italic, px);
        return MeasureTextEx(f, text, px, Spacing(f, px) + tracking * Scale).X;
    }

    /// <summary>Text with a soft shadow under it (several faint offsets, not one hard copy).</summary>
    public static void Text(string text, float x, float y, float size, Color color, bool bold = false, bool serif = false,
                            bool italic = false, float tracking = 0f, float shadow = 0.6f)
    {
        if (color.A == 0 || text.Length == 0) return;
        int px = Px(size);
        var f = FontFor(bold, serif, italic, px);
        float sp = Spacing(f, px) + tracking * Scale;
        var pos = new Vector2(MathF.Round(x), MathF.Round(y));
        if (shadow > 0f)
        {
            byte a = (byte)(color.A * shadow * 0.45f);
            var sc = new Color(Shade.R, Shade.G, Shade.B, a);
            float o = MathF.Max(1f, px / 18f);
            DrawTextEx(f, text, pos + new Vector2(0, o), px, sp, sc);
            DrawTextEx(f, text, pos + new Vector2(o, o * 1.5f), px, sp, sc);
            DrawTextEx(f, text, pos + new Vector2(-o * 0.5f, o * 1.2f), px, sp, new Color(sc.R, sc.G, sc.B, (byte)(a / 2)));
        }
        DrawTextEx(f, text, pos, px, sp, color);
    }

    public static void Centered(string text, float cy, float size, Color color, bool bold = false, bool serif = false,
                                bool italic = false, float tracking = 0f)
        => Text(text, (GetScreenWidth() - Measure(text, size, bold, serif, italic, tracking)) / 2, cy, size, color, bold, serif, italic, tracking);

    /// <summary>Splits text into lines that fit a width (in screen pixels).</summary>
    public static List<string> Wrap(string text, float width, float size, bool bold = false, bool serif = false)
    {
        var lines = new List<string>();
        string line = "";
        foreach (string word in text.Split(' '))
        {
            string attempt = line.Length == 0 ? word : line + " " + word;
            if (Measure(attempt, size, bold, serif) > width && line.Length > 0) { lines.Add(line); line = word; }
            else line = attempt;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    public static Color Fade(Color c, float a) => new(c.R, c.G, c.B, (byte)(c.A * Math.Clamp(a, 0f, 1f)));

    // ---------------------------------------------------------------- panels

    /// <summary>A soft dark panel: see-through, rounded, with feathered edges (no hard box).</summary>
    public static void Panel(Rectangle r, float alpha = 1f, float radius = 10f)
    {
        if (alpha <= 0.01f) return;
        radius *= Scale;
        for (int i = 3; i >= 1; i--)
        {
            float g = i * 3f * Scale;
            var gr = new Rectangle(r.X - g, r.Y - g, r.Width + g * 2, r.Height + g * 2);
            DrawRectangleRounded(gr, Round(gr, radius + g), 8, Fade(Shade, 0.05f * alpha));
        }
        DrawRectangleRounded(r, Round(r, radius), 8, Fade(Shade, 0.42f * alpha));
    }

    static float Round(Rectangle r, float radius) => Math.Clamp(radius * 2f / MathF.Max(1f, MathF.Min(r.Width, r.Height)), 0f, 1f);

    /// <summary>A keyboard key drawn as a small rounded cap with its letter: [E].</summary>
    public static float KeyCap(string key, float x, float cy, float size, float alpha = 1f)
    {
        float tw = Measure(key, size, bold: true);
        float h = Px(size) * 1.45f, w = MathF.Max(h, tw + Px(size) * 0.9f);
        var r = new Rectangle(x, cy - h / 2, w, h);
        DrawRectangleRounded(new Rectangle(r.X, r.Y + 2 * Scale, r.Width, r.Height), 0.35f, 6, Fade(Shade, 0.5f * alpha));
        DrawRectangleRounded(r, 0.35f, 6, Fade(Ink, 0.95f * alpha));
        Text(key, r.X + (w - tw) / 2, cy - Px(size) * 0.55f, size, Fade(Shade, alpha), bold: true, shadow: 0f);
        return w;
    }

    // ---------------------------------------------------------------- the frame over the whole picture

    static Texture2D? vignette, grain;
    static (float, float) vignetteShape;

    /// <summary>
    /// The film look over the 3D picture: darker, warmer corners (a lens vignette), a light warm grade,
    /// and a faint moving film grain. Drawn before the HUD so the HUD stays crisp.
    /// </summary>
    public static void FilmLook(float vignetteStrength, float warmth, float grainStrength)
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        if (vignetteShape != (GameSettings.VignetteStart, GameSettings.VignetteWidth) && vignette is Texture2D old) { UnloadTexture(old); vignette = null; }
        vignetteShape = (GameSettings.VignetteStart, GameSettings.VignetteWidth);
        vignette ??= MakeVignette();
        grain ??= MakeGrain();
        if (warmth > 0f)
        {
            // Multiply by a warm tint: cooler blues pull back a little, like a graded film.
            BeginBlendMode(BlendMode.Multiplied);
            DrawRectangle(0, 0, w, h, new Color((byte)255, (byte)(255 - 10 * warmth), (byte)(255 - 26 * warmth), (byte)255));
            EndBlendMode();
        }
        DrawTexturePro(vignette.Value, new Rectangle(0, 0, vignette.Value.Width, vignette.Value.Height),
                       new Rectangle(0, 0, w, h), Vector2.Zero, 0f, Fade(Color.White, vignetteStrength));
        if (grainStrength > 0f)
        {
            // The grain jumps around every frame (like film), tiled at its own size.
            var g = grain.Value;
            float ox = (float)(RelicEngine.Core.Clock.Cosmetic.NextDouble() * g.Width), oy = (float)(RelicEngine.Core.Clock.Cosmetic.NextDouble() * g.Height);
            DrawTexturePro(g, new Rectangle(ox, oy, w, h), new Rectangle(0, 0, w, h), Vector2.Zero, 0f, Fade(Color.White, grainStrength));
        }
    }

    /// <summary>Black bars top and bottom (cinematic moments). amount 0..1.</summary>
    public static void Letterbox(float amount)
    {
        if (amount <= 0.001f) return;
        int w = GetScreenWidth(), h = GetScreenHeight();
        float ease = amount * amount * (3f - 2f * amount);
        int bar = (int)(h * 0.1f * ease);
        DrawRectangle(0, 0, w, bar, Color.Black);
        DrawRectangle(0, h - bar, w, bar, Color.Black);
    }

    static Texture2D MakeVignette()
    {
        const int W = 320, H = 180;
        var img = GenImageColor(W, H, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dx = (x + 0.5f) / W * 2f - 1f, dy = (y + 0.5f) / H * 2f - 1f;
                float d = MathF.Sqrt(dx * dx * 0.8f + dy * dy * 1.05f);
                float a = Math.Clamp((d - GameSettings.VignetteStart) / MathF.Max(GameSettings.VignetteWidth, 1e-3f), 0f, 1f);
                a = a * a * (3f - 2f * a);
                ImageDrawPixel(ref img, x, y, new Color((byte)14, (byte)9, (byte)4, (byte)(a * 200)));
            }
        var tex = LoadTextureFromImage(img);
        UnloadImage(img);
        SetTextureFilter(tex, TextureFilter.Bilinear);
        return tex;
    }

    static Texture2D MakeGrain()
    {
        const int N = 256;
        var img = GenImageColor(N, N, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        var rng = new Random(3);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int v = rng.Next(256);
                bool light = v > 128;
                byte a = (byte)(Math.Abs(v - 128) / 128f * 22);
                ImageDrawPixel(ref img, x, y, light ? new Color((byte)255, (byte)250, (byte)240, a) : new Color((byte)0, (byte)0, (byte)0, a));
            }
        var tex = LoadTextureFromImage(img);
        UnloadImage(img);
        SetTextureWrap(tex, TextureWrap.Repeat);
        return tex;
    }
}
