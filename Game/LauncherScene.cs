using System.Diagnostics;
using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The launcher: what a plain start of the game opens on (Program.cs). The explorer stands on the right in a low
/// dusk light (Content/Textures/launcher_hero.png, made by Art/build_launcher_art.py); the title and a short menu
/// sit on the left: Play (the start level), Level editor (RelicEditor in its own window) and Quit.
/// Keys (W/S or the arrows, Enter or Space, Esc) and the mouse move one focus, and the focused item is always
/// drawn, so a keyboard player knows where they are. Looks come from HudStyle; laid out at 1080p and scaled.
/// Scenarios start here when their first line is "launcher".
/// </summary>
public sealed class LauncherScene : Scene
{
    public enum Item { Continue, Play, Editor, Quit }
    // Continue (the story's save: Content/story.json's chapter and checkpoint) only when there's a save to go on from
    // (not after the last chapter's "TO BE CONTINUED": StorySave.Finished)
    readonly (Item Item, string Label)[] Items = StoryState.Save.HasSave && !StoryState.Save.Finished && Story.Data.Chapters.Count > 0
        ? new[] { (Item.Continue, "CONTINUE"), (Item.Play, "NEW GAME"), (Item.Editor, "LEVEL EDITOR"), (Item.Quit, "QUIT") }
        : new[] { (Item.Play, Story.Data.Chapters.Count > 0 ? "NEW GAME" : "PLAY"), (Item.Editor, "LEVEL EDITOR"), (Item.Quit, "QUIT") };

    const float FadeIn = 0.5f, FadeOut = 0.35f, Ease = 0.15f;   // seconds: open, leave, focus change

    static readonly Color SkyTop = new((byte)28, (byte)30, (byte)34, (byte)255);      // cool dusk overhead
    static readonly Color SkyLow = new((byte)58, (byte)36, (byte)20, (byte)255);      // warm haze at the horizon
    static readonly Color Sun = new((byte)255, (byte)170, (byte)90, (byte)255);

    /// <summary>The focused item (scenarios: scene.Focus).</summary>
    public int Focus { get; private set; }
    /// <summary>Scenarios: scene.CanContinue (the menu offers Continue).</summary>
    public bool CanContinue => Items[0].Item == Item.Continue;
    /// <summary>What was picked: the screen fades out, then it happens (scenarios: scene.Chosen).</summary>
    public Item? Chosen { get; private set; }

    float time, leaving;
    bool acted, pointing;
    readonly float[] lit = new float[4];   // 0..1 per item, easing toward 1 while it has the focus
    Vector2 lastMouse = new(-1f);
    Texture2D hero;
    readonly (Vector2 At, float Rise, float Size, float Phase)[] motes = new (Vector2, float, float, float)[48];

    public LauncherScene() => ClearColor = HudStyle.Shade;

    public override Camera3D Camera => default;

    public override void Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Content", "Textures", "launcher_hero.png");
        if (File.Exists(path))
        {
            hero = LoadTexture(path);
            GenTextureMipmaps(ref hero);
            SetTextureFilter(hero, TextureFilter.Trilinear);
        }
        var rng = Clock.Cosmetic;
        for (int i = 0; i < motes.Length; i++)
            motes[i] = (new Vector2(0.35f + rng.NextSingle() * 0.65f, rng.NextSingle()), 0.008f + rng.NextSingle() * 0.02f,
                        1f + rng.NextSingle() * 2.2f, rng.NextSingle() * MathF.Tau);
        Input.LockCursor(false);
        Input.Blocked = null;   // (left from a cutscene quit through the pause menu)
        StoryState.Playing = 0;
        EventLog.Add("Launcher", "opened");
    }

    public override void Unload()
    {
        if (hero.Id != 0) UnloadTexture(hero);
        if (pointing) SetMouseCursor(MouseCursor.Default);
    }

    // ---------------------------------------------------------------- input

    public override void Update(float dt)
    {
        base.Update(dt);
        time += dt;
        for (int i = 0; i < lit.Length; i++)
            lit[i] = Math.Clamp(lit[i] + (i == Focus ? dt : -dt) / Ease, 0f, 1f);

        if (Chosen is Item chosen)
        {
            leaving += dt;
            if (leaving >= FadeOut && !acted) { acted = true; Act(chosen); }
            return;
        }
        if (time < FadeIn * 0.5f) return;   // no picking before the screen is up

        if (Input.IsPressed(GameActions.MoveForward)) Focus = (Focus + Items.Length - 1) % Items.Length;
        if (Input.IsPressed(GameActions.MoveBack)) Focus = (Focus + 1) % Items.Length;

        // The mouse moves the focus only when it moves, so it never fights the keys; it never clears it.
        var mouse = Input.MousePosition;
        int under = -1;
        for (int i = 0; i < Items.Length; i++) if (CheckCollisionPointRec(mouse, ItemRect(i))) under = i;
        if (mouse != lastMouse && under >= 0) Focus = under;
        lastMouse = mouse;
        if (!Input.Headless && (under >= 0) != pointing)
        {
            pointing = under >= 0;
            SetMouseCursor(pointing ? MouseCursor.PointingHand : MouseCursor.Default);
        }

        if (Input.IsPressed(GameActions.Confirm)) Choose(Items[Focus].Item);
        else if (under >= 0 && Input.MouseButtonPressed(MouseButton.Left)) { Focus = under; Choose(Items[under].Item); }
        else if (Input.IsPressed(GameActions.ReleaseMouse)) Choose(Item.Quit);   // Esc
    }

    void Choose(Item item)
    {
        Chosen = item;
        Focus = Array.FindIndex(Items, it => it.Item == item);
        EventLog.Add("Launcher", "chose", item.ToString());
    }

    void Act(Item item)
    {
        var app = EngineApp.Instance!;
        switch (item)
        {
            case Item.Continue:
                app.ChangeScene(StoryDirector.Continue);
                break;
            case Item.Play:
                app.ChangeScene(() => Story.Chapter(1) != null ? StoryDirector.StartChapter(1, intro: true) : new GameScene(GameConfig.Current.StartLevel));
                break;
            case Item.Editor:
                // The editor is the same program opened with --editor, in its own (bigger) window.
                if (!Input.Headless && Environment.ProcessPath is string exe)
                    Process.Start(new ProcessStartInfo(exe, "--editor") { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory });
                app.Quit();
                break;
            default:
                app.Quit();
                break;
        }
    }

    // ---------------------------------------------------------------- layout (1080p units, scaled)

    static float Left => HudStyle.Px(150);
    static float MenuTop => GetScreenHeight() * 0.50f;

    /// <summary>Where an item sits: Play is a big gold button, the rest are rows under it (all over 44 px tall at 720p).</summary>
    static Rectangle ItemRect(int i)
    {
        float s = HudStyle.Scale;
        if (i == 0) return new Rectangle(Left, MenuTop, 400 * s, 80 * s);
        return new Rectangle(Left, MenuTop + (80 + 28) * s + (i - 1) * 68 * s, 400 * s, 64 * s);
    }

    static float Out(float x) => 1f - MathF.Pow(1f - Math.Clamp(x, 0f, 1f), 3f);   // ease-out cubic
    float Appear(float delay) => Out((time - delay) / 0.45f);

    // ---------------------------------------------------------------- drawing

    public override void Draw(float alpha)
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        float s = HudStyle.Scale;

        // Dusk: cool overhead, warm haze low down, and a low sun behind him.
        DrawRectangleGradientV(0, 0, w, h, SkyTop, SkyLow);
        DrawRectangleGradientV(0, (int)(h * 0.72f), w, h - (int)(h * 0.72f), HudStyle.Fade(HudStyle.Shade, 0f), HudStyle.Fade(HudStyle.Shade, 0.85f));
        // The sun sits behind his shoulders, so his outline stands off the haze.
        var sun = new Vector2(w * 0.66f, h * 0.36f);
        DrawCircleGradient((int)sun.X, (int)sun.Y, h * 0.70f, HudStyle.Fade(Sun, 0.34f), HudStyle.Fade(Sun, 0f));
        DrawCircleGradient((int)sun.X, (int)sun.Y, h * 0.26f, HudStyle.Fade(Sun, 0.30f), HudStyle.Fade(Sun, 0f));

        // Dust drifting up through the light.
        foreach (var m in motes)
        {
            float y = ((m.At.Y - time * m.Rise) % 1f + 1f) % 1f;
            float x = m.At.X + MathF.Sin(time * 0.4f + m.Phase) * 0.006f;
            float glow = 0.25f + 0.35f * (0.5f + 0.5f * MathF.Sin(time * 1.3f + m.Phase));
            DrawCircleV(new Vector2(x * w, y * h), m.Size * s, HudStyle.Fade(HudStyle.Gold, glow * Appear(0.1f)));
        }

        // The explorer, standing on the right; he leans a few pixels against the mouse (depth, not motion).
        if (hero.Id != 0)
        {
            float hh = h * 0.92f, hw = hh * hero.Width / hero.Height;
            var lean = Input.Headless ? Vector2.Zero : (Input.MousePosition - new Vector2(w, h) / 2f) * -0.008f;
            float rise = (1f - Appear(0.05f)) * 18f * s;
            var dst = new Rectangle(w * 0.66f - hw / 2f + lean.X, h - hh - h * 0.02f + lean.Y + rise, hw, hh);
            DrawEllipse((int)(dst.X + hw * 0.47f), (int)(dst.Y + hh * 0.985f), hw * 0.28f, hh * 0.022f, HudStyle.Fade(HudStyle.Shade, 0.55f * Appear(0.05f)));
            DrawTexturePro(hero, new Rectangle(0, 0, hero.Width, hero.Height), dst, Vector2.Zero, 0f, HudStyle.Fade(Color.White, Appear(0.05f)));
        }

        // Shade the left so the words read on anything behind them (Ink and Gold on it are well over 4.5:1).
        DrawRectangleGradientH(0, 0, (int)(w * 0.62f), h, HudStyle.Fade(HudStyle.Shade, 0.9f), HudStyle.Fade(HudStyle.Shade, 0f));
        HudStyle.FilmLook(0.9f, 0.5f, 0.45f);

        DrawTitle(w, h, s);
        for (int i = 0; i < Items.Length; i++) DrawItem(i, s);
        DrawHints(h, s);

        // Fade up from black on opening; down to black on leaving.
        float black = Math.Max(1f - time / FadeIn, Chosen != null ? leaving / FadeOut : 0f);
        if (black > 0f) DrawRectangle(0, 0, w, h, HudStyle.Fade(Color.Black, black));
    }

    void DrawTitle(int w, int h, float s)
    {
        float a = Appear(0.1f), slide = (1f - a) * 16f * s;
        float top = h * 0.24f + slide;
        HudStyle.Text("A STORY ADVENTURE", Left, top, 20, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 6f);

        string title = GameConfig.Current.Title.ToUpperInvariant();
        float column = w * 0.5f - Left;
        float size = MathF.Min(118f, 118f * column / MathF.Max(1f, HudStyle.Measure(title, 118f, serif: true, tracking: 6f)));
        HudStyle.Text(title, Left - 4 * s, top + 34 * s, size, HudStyle.Fade(HudStyle.Ink, a), serif: true, tracking: 6f);

        float ruleY = top + (34 + size * 1.22f) * s;
        DrawRectangle((int)Left, (int)ruleY, (int)(96 * s * Appear(0.25f)), Math.Max(2, HudStyle.Px(3)), HudStyle.Fade(HudStyle.Gold, a));
    }

    void DrawItem(int i, float s)
    {
        float a = Appear(0.3f + i * 0.07f), l = lit[i];
        var r = ItemRect(i);
        r.Y += (1f - a) * 14f * s;
        float press = Chosen != null && Focus == i ? 1f - Math.Clamp(leaving / 0.25f, 0f, 1f) : 0f;

        if (i == 0)
        {
            // The one gold button: brighter while focused, with a ring round it (focus shown apart from colour).
            var fill = Lerp(HudStyle.Fade(HudStyle.Gold, 0.82f), HudStyle.Gold, l);
            fill = Lerp(fill, HudStyle.Ink, press * 0.6f);
            float round = 0.18f;
            DrawRectangleRounded(new Rectangle(r.X, r.Y + 4 * s, r.Width, r.Height), round, 8, HudStyle.Fade(HudStyle.Shade, 0.5f * a));
            DrawRectangleRounded(r, round, 8, HudStyle.Fade(fill, a));
            if (l > 0.01f)
            {
                float g = 6f * s;
                DrawRectangleRoundedLinesEx(new Rectangle(r.X - g, r.Y - g, r.Width + 2 * g, r.Height + 2 * g), round, 8, MathF.Max(1.5f, 2f * s), HudStyle.Fade(HudStyle.Gold, l * a));
            }
            float ts = 30f;
            HudStyle.Text(Items[i].Label, r.X + 34 * s, r.Y + (r.Height - HudStyle.Px(ts) * 1.15f) / 2f, ts, HudStyle.Fade(HudStyle.Shade, a), bold: true, tracking: 8f, shadow: 0f);
            // A play arrow at the right end, nudging forward while focused.
            float cx = r.X + r.Width - 44 * s + l * 6 * s, cy = r.Y + r.Height / 2f, t = 11f * s;
            DrawTriangle(new Vector2(cx - t * 0.8f, cy - t), new Vector2(cx - t * 0.8f, cy + t), new Vector2(cx + t, cy), HudStyle.Fade(HudStyle.Shade, a));
            return;
        }

        // Rows: a faint panel and a gold bar at the left while focused; the words slide in a touch.
        if (l > 0.01f)
        {
            DrawRectangleRounded(r, 0.12f, 6, HudStyle.Fade(HudStyle.Ink, 0.07f * l * a));
            float bar = r.Height * 0.56f * l;
            DrawRectangle((int)r.X, (int)(r.Y + (r.Height - bar) / 2f), Math.Max(2, HudStyle.Px(4)), (int)bar, HudStyle.Fade(HudStyle.Gold, a));
        }
        var ink = Lerp(HudStyle.Dim, HudStyle.Ink, l);
        float size = 25f;
        HudStyle.Text(Items[i].Label, r.X + (26 + 8 * l) * s, r.Y + (r.Height - HudStyle.Px(size) * 1.15f) / 2f, size, HudStyle.Fade(ink, a), bold: true, tracking: 5f);
    }

    void DrawHints(int h, float s)
    {
        float a = Appear(0.6f), y = h - 70 * s, x = Left;
        foreach (var (keys, what) in new[] { (new[] { "↑", "↓" }, "Choose"), (new[] { "Enter" }, "Select"), (new[] { "Esc" }, "Quit") })
        {
            foreach (string k in keys) x += HudStyle.KeyCap(k, x, y, 18, a) + 6 * s;
            x += 6 * s;
            HudStyle.Text(what, x, y - HudStyle.Px(20) * 0.62f, 20, HudStyle.Fade(HudStyle.Dim, a));
            x += HudStyle.Measure(what, 20) + 34 * s;
        }
    }

    static Color Lerp(Color a, Color b, float t)
        => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));
}
