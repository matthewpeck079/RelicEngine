using System.Globalization;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// Colors for the editor, themed like an old explorer's map: aged parchment panels, brown ink for text
/// and lines, a wax-seal red for what matters (Play, the tool in use, what's selected), forest-green ink
/// for drawing the map, and brass for small details.
/// </summary>
public static class Theme
{
    public static readonly Color Chrome = Hex(0x2B2116);       // dark leather
    public static readonly Color Viewport = Hex(0x14161A);
    public static readonly Color Glass = Hex(0xF0E5CB);        // parchment (floating panels)
    public static readonly Color GlassEdge = Hex(0x5A4128);    // their inked edge (used faintly)
    public static readonly Color Panel = Hex(0xF0E5CB);
    public static readonly Color PanelAlt = Hex(0xE5D6B4);     // cards: a shade darker than the sheet
    public static readonly Color Raised = Hex(0xF9F2E0);       // a card under the mouse / chosen
    public static readonly Color Header = Hex(0xEADDBF);
    public static readonly Color Field = Hex(0xFBF6E8);        // a space to write in
    public static readonly Color FieldHover = Hex(0xFFFCF3);
    public static readonly Color Border = Hex(0xCDB68D);
    public static readonly Color BorderLight = Hex(0x9C7E55);
    public static readonly Color Text = Hex(0x2A1D12);         // brown-black ink
    public static readonly Color TextDim = Hex(0x6E5A3F);
    public static readonly Color TextFaint = Hex(0xA48F6C);
    public static readonly Color Accent = Hex(0xA3302A);       // wax-seal red
    public static readonly Color AccentDark = Hex(0x7A211C);
    public static readonly Color AccentInk = Hex(0xFBF3E2);    // writing on the seal
    public static readonly Color AccentSoft = Hex(0xA3302A, 30);
    public static readonly Color Selection = Hex(0xD9BF8C);
    public static readonly Color SelectionText = Hex(0x2A1D12);
    public static readonly Color Button = Hex(0xE7D9B8);
    public static readonly Color ButtonHover = Hex(0xF4EAD2);
    public static readonly Color ButtonDown = Hex(0xDAC69F);
    public static readonly Color Good = Hex(0x3F6B2E);         // forest-green ink
    public static readonly Color Danger = Hex(0xA3271F);
    public static readonly Color InkWash = Hex(0x3B2A1A, 20);  // a light ink shading (hover)
    public static readonly Color DangerWash = Hex(0xA3271F, 34);
    public static readonly Color Brass = Hex(0xB8893A);
    public static readonly Color Burn = Hex(0x6B4A26);         // the darkened edges of old paper
    public static readonly Color Note = Hex(0xF8EFDA);         // small paper notes (tool tips, labels)
    public static readonly Color AxisX = Hex(0xC0392B);
    public static readonly Color AxisY = Hex(0x4E8B2E);
    public static readonly Color AxisZ = Hex(0x2F64B0);

    public static Color Hex(int rgb, byte a = 255) => new((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), a);
    public static Color Fade(Color c, float alpha) => new(c.R, c.G, c.B, (byte)(c.A * Math.Clamp(alpha, 0f, 1f)));
}

/// <summary>Icons from Windows' built-in icon font (Segoe MDL2 Assets).</summary>
public static class Icon
{
    public const int New = 0xE8A5, Open = 0xE838, Save = 0xE74E, SaveAs = 0xE792, Undo = 0xE7A7, Redo = 0xE7A6,
        Play = 0xE768, Help = 0xE897, Game = 0xE7FC, Check = 0xE9D5, Tick = 0xE73E, Select = 0xE7C9, Place = 0xE710,
        Erase = 0xE75C, Copy = 0xE8C8, Turn = 0xE7AD, Drop = 0xE896, Focus = 0xE71E, Delete = 0xE74D, Grid = 0xE80A,
        Eye = 0xE890, Hidden = 0xED1A, Search = 0xE721, ChevronDown = 0xE70D, ChevronRight = 0xE76C, Warning = 0xE7BA,
        Error = 0xE783, Snap = 0xED5E, Build = 0xECA5, Models = 0xF158, Nature = 0xEC0A, Decor = 0xE790, Story = 0xE82D,
        Kits = 0xEA86, Here = 0xE81D, Info = 0xE946, Close = 0xE711, Up = 0xE70E, Layers = 0xE81E, Settings = 0xE713,
        Flag = 0xE7C1, Box = 0xE7B8, Menu = 0xE700, List = 0xEA37, Expand = 0xE70E, Collapse = 0xE70D,
        Message = 0xE8BD, Exit = 0xE72A, Left = 0xE76B, Minus = 0xE738, Home = 0xE80F, Bigger = 0xE740, Smaller = 0xE73F,
        Pencil = 0xE70F, Map = 0xE707;

    public static readonly int[] All =
    {
        New, Open, Save, SaveAs, Undo, Redo, Play, Help, Game, Check, Tick, Select, Place, Erase, Copy, Turn, Drop, Focus,
        Delete, Grid, Eye, Hidden, Search, ChevronDown, ChevronRight, Warning, Error, Snap, Build, Models, Nature, Decor,
        Story, Kits, Here, Info, Close, Up, Layers, Settings, Flag, Box, Menu, List, Message, Exit, Left, Minus, Home, Bigger, Smaller, Pencil, Map,
    };
}

/// <summary>
/// A small immediate-mode UI for the editor: call a widget every frame, it draws itself and returns
/// true when the user changed it. Text uses Windows' Segoe UI when it's there, raylib's font otherwise.
/// </summary>
public static class Ui
{
    // ---------------------------------------------------------------- fonts

    static readonly Dictionary<(int, bool), Font> fonts = new();
    static readonly Dictionary<int, Font?> iconFonts = new();
    static Font mono;
    static bool fontsLoaded;
    static string fontFolder = "";

    public static void LoadFonts()
    {
        if (fontsLoaded) return;
        fontsLoaded = true;
        // RELIC_FONT_DIR points at another fonts folder (used for pictures made on machines without Windows fonts).
        fontFolder = Environment.GetEnvironmentVariable("RELIC_FONT_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        mono = Load("consola.ttf", 15) ?? GetFontDefault();
    }

    /// <summary>Letters and symbols the editor uses: plain text, accents, and · × — … • ↑ ↓ ← →.</summary>
    static readonly int[] Codepoints = Enumerable.Range(32, 95)
        .Concat(Enumerable.Range(0xA0, 0x60))
        .Concat(new[] { 0x2014, 0x2013, 0x2026, 0x2022, 0x2190, 0x2191, 0x2192, 0x2193, 0x2018, 0x2019, 0x201C, 0x201D })
        .ToArray();

    static Font? Load(string file, int size)
    {
        string path = Path.Combine(fontFolder, file);
        if (!File.Exists(path)) return null;
        Font f = LoadFontEx(path, size, Codepoints, Codepoints.Length);
        if (f.Texture.Id == 0) return null;
        SetTextureFilter(f.Texture, TextureFilter.Bilinear);
        return f;
    }

    static Font FontFor(int size, bool bold)
    {
        if (fonts.TryGetValue((size, bold), out var f)) return f;
        f = Load(bold ? "palab.ttf" : "pala.ttf", size) ?? Load(bold ? "georgiab.ttf" : "georgia.ttf", size)
            ?? Load(bold ? "seguisb.ttf" : "segoeui.ttf", size) ?? GetFontDefault();
        fonts[(size, bold)] = f;
        return f;
    }

    static readonly Dictionary<int, Font> titleFonts = new();

    static Font TitleFont(int size)
    {
        if (titleFonts.TryGetValue(size, out var f)) return f;
        f = Load("Gabriola.ttf", size) ?? FontFor(size, true);
        titleFonts[size] = f;
        return f;
    }

    /// <summary>A hand-written-looking title (Gabriola), like the lettering on an old map.</summary>
    public static void Title(string text, float x, float y, int size, Color color)
        => DrawTextEx(TitleFont(size), text, new Vector2(MathF.Round(x), MathF.Round(y)), size, 0f, color);

    public static float MeasureTitle(string text, int size) => MeasureTextEx(TitleFont(size), text, size, 0f).X;

    static Font? IconFont(int size)
    {
        if (iconFonts.TryGetValue(size, out var f)) return f;
        f = null;
        string path = Path.Combine(fontFolder, "segmdl2.ttf");
        if (File.Exists(path))
        {
            Font loaded = LoadFontEx(path, size, Icon.All, Icon.All.Length);
            if (loaded.Texture.Id != 0)
            {
                SetTextureFilter(loaded.Texture, TextureFilter.Bilinear);
                f = loaded;
            }
        }
        iconFonts[size] = f;
        return f;
    }

    /// <summary>Draws an icon centred on a point (nothing if Windows' icon font isn't there).</summary>
    public static void DrawIcon(int icon, float cx, float cy, int size, Color color)
    {
        if (IconFont(size) is not Font f) return;
        string s = char.ConvertFromUtf32(icon);
        Vector2 m = MeasureTextEx(f, s, size, 0f);
        DrawTextEx(f, s, new Vector2(MathF.Round(cx - m.X / 2), MathF.Round(cy - m.Y / 2)), size, 0f, color);
    }

    public static bool HasIcons => IconFont(16) != null;

    /// <summary>Small spaced-out capitals for section titles.</summary>
    public static void Caps(string text, float x, float y, Color color, int size = 11)
        => DrawTextEx(FontFor(size, true), text.ToUpperInvariant(), new Vector2(MathF.Round(x), MathF.Round(y)), size, 1.2f, color);

    public static float MeasureCaps(string text, int size = 11) => MeasureTextEx(FontFor(size, true), text.ToUpperInvariant(), size, 1.2f).X;

    public static void Text(string text, float x, float y, int size, Color color, bool bold = false)
        => DrawTextEx(FontFor(size, bold), text, new Vector2(MathF.Round(x), MathF.Round(y)), size, 0f, color);

    public static void MonoText(string text, float x, float y, Color color)
        => DrawTextEx(mono, text, new Vector2(MathF.Round(x), MathF.Round(y)), 15, 0f, color);

    public static float Measure(string text, int size, bool bold = false) => MeasureTextEx(FontFor(size, bold), text, size, 0f).X;
    public static float MeasureMono(string text) => MeasureTextEx(mono, text, 15, 0f).X;

    /// <summary>Splits text into lines that fit a width.</summary>
    public static List<string> Wrap(string text, float width, int size)
    {
        var lines = new List<string>();
        string line = "";
        foreach (string word in text.Split(' '))
        {
            string attempt = line.Length == 0 ? word : line + " " + word;
            if (Measure(attempt, size) > width && line.Length > 0) { lines.Add(line); line = word; }
            else line = attempt;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>Text cut short with "…" to fit a width.</summary>
    public static string Fit(string text, float width, int size)
    {
        if (Measure(text, size) <= width) return text;
        while (text.Length > 1 && Measure(text + "…", size) > width) text = text[..^1];
        return text + "…";
    }

    // ---------------------------------------------------------------- per-frame state

    public static Vector2 Mouse;
    public static bool Pressed, Down, Released, RightPressed, RightDown;
    public static float Wheel;
    public static Vector2 MouseDelta;

    // Self-test: a pretend mouse (when FakeMouse is set, the real one is ignored).
    public static Vector2? FakeMouse;
    public static bool FakeLeft, FakeRight;
    public static float FakeWheel;
    static bool prevFakeLeft, prevFakeRight;
    static Vector2 prevMouse;
    static readonly List<Rectangle> blockers = new();
    static readonly List<Rectangle> lastBlockers = new();

    /// <summary>The id of the text field being typed in, if any.</summary>
    public static string? Focus { get; private set; }
    static string buffer = "";
    static int caretBlink;
    static string? dragId;
    static float dragStartX;
    static float dragStartValue;
    static bool dragMoved;

    /// <summary>Help text for whatever the mouse is over (shown in the status bar).</summary>
    public static string Hint = "";

    public static bool Typing => Focus != null;

    public static void BeginFrame()
    {
        if (FakeMouse is Vector2 fake)
        {
            Mouse = fake;
            Pressed = FakeLeft && !prevFakeLeft;
            Down = FakeLeft;
            Released = !FakeLeft && prevFakeLeft;
            RightPressed = FakeRight && !prevFakeRight;
            RightDown = FakeRight;
            Wheel = FakeWheel;
            FakeWheel = 0f;
            MouseDelta = Mouse - prevMouse;
            prevFakeLeft = FakeLeft;
            prevFakeRight = FakeRight;
        }
        else
        {
            Mouse = GetMousePosition();
            Pressed = IsMouseButtonPressed(MouseButton.Left);
            Down = IsMouseButtonDown(MouseButton.Left);
            Released = IsMouseButtonReleased(MouseButton.Left);
            RightPressed = IsMouseButtonPressed(MouseButton.Right);
            RightDown = IsMouseButtonDown(MouseButton.Right);
            Wheel = GetMouseWheelMove();
            MouseDelta = GetMouseDelta();
        }
        prevMouse = Mouse;
        lastBlockers.Clear();
        lastBlockers.AddRange(blockers);
        blockers.Clear();
        Hint = "";
        Cursor = MouseCursor.Default;
        caretBlink++;
        if (!Down) dragId = null;
    }

    /// <summary>Marks part of the screen as UI so the 3D view ignores clicks there.</summary>
    public static void Block(Rectangle r) => blockers.Add(r);

    /// <summary>Is the mouse over any UI (as of the last frame's layout)?</summary>
    public static bool MouseOverUi => lastBlockers.Any(r => CheckCollisionPointRec(Mouse, r)) || popup != null;

    public static bool Hover(Rectangle r) => CheckCollisionPointRec(Mouse, r) && (popup == null || inPopup);

    static bool inPopup;

    // ---------------------------------------------------------------- drawing helpers

    public static void Fill(Rectangle r, Color c) => DrawRectangleRec(r, c);

    public static void Outline(Rectangle r, Color c, float thick = 1f) => DrawRectangleLinesEx(r, thick, c);

    static float Roundness(Rectangle r, float radius) => Math.Clamp(radius * 2f / MathF.Max(MathF.Min(r.Width, r.Height), 1f), 0f, 1f);

    public static void RoundFill(Rectangle r, Color c, float radius = 5f) => DrawRectangleRounded(r, Roundness(r, radius), 8, c);

    public static void RoundLine(Rectangle r, Color c, float radius = 5f, float thick = 1f)
        => DrawRectangleRoundedLinesEx(r, Roundness(r, radius), 8, thick, c);

    /// <summary>A soft drop shadow under floating things (pop-ups, dialogs, tool tips).</summary>
    public static void Shadow(Rectangle r, float radius = 8f, int spread = 14)
    {
        // Layers of faint dark, widest first: a soft shadow that falls a little below the thing.
        for (int i = spread; i > 0; i -= 2)
        {
            var g = new Rectangle(r.X - i * 0.6f, r.Y - i * 0.3f + spread * 0.35f, r.Width + i * 1.2f, r.Height + i * 1.2f);
            DrawRectangleRounded(g, Roundness(g, radius + i * 0.6f), 8, new Color((byte)20, (byte)12, (byte)4, (byte)(6 + (spread - i) * 1.6f)));
        }
    }

    /// <summary>A slim scroll bar on the right edge of a list.</summary>
    public static void ScrollBar(Rectangle area, float scroll, float content)
    {
        if (content <= area.Height + 1f) return;
        float h = MathF.Max(28f, area.Height * area.Height / content);
        float y = area.Y + (area.Height - h) * (scroll / (content - area.Height));
        var bar = new Rectangle(area.X + area.Width - 6, y + 2, 3, h - 4);
        RoundFill(bar, CheckCollisionPointRec(Mouse, area) ? Theme.BorderLight : Theme.Border, 2f);
    }

    /// <summary>A section title: small capitals with a thin line running to the right.</summary>
    public static void SectionHeader(Rectangle r, string text, bool open = true)
    {
        float ty = r.Y + (r.Height - 11) / 2;
        Caps(text, r.X + 12, ty, Theme.TextDim);
        float lx = r.X + 12 + MeasureCaps(text) + 10;
        DrawRectangle((int)lx, (int)(r.Y + r.Height / 2), (int)MathF.Max(0, r.X + r.Width - lx - 12), 1, Theme.Border);
    }

    // ---------------------------------------------------------------- widgets

    public enum Style { Normal, Accent, Danger, Ghost }

    public static bool Button(Rectangle r, string label, Style style = Style.Normal, string hint = "", bool enabled = true)
        => IconButton(r, 0, label, style, hint, enabled);

    /// <summary>A button with an icon, a label, or both. Active draws it pressed in (a chosen tool, an on switch).</summary>
    public static bool IconButton(Rectangle r, int icon, string label, Style style = Style.Normal, string hint = "",
                                  bool enabled = true, bool active = false)
    {
        bool hover = enabled && Hover(r);
        if (Hover(r) && hint.Length > 0) Hint = hint;
        bool down = hover && Down;
        bool pressed = hover && Pressed;
        r = Pop($"b{icon}{label}{(int)r.X},{(int)r.Y}", r, hover, down, style == Style.Accent ? 1.04f : 1.06f);
        Color bg = style switch
        {
            Style.Accent => !enabled ? Theme.Fade(Theme.Accent, 0.35f) : down ? Theme.AccentDark : hover ? Theme.Hex(0xB8372E) : Theme.Accent,
            Style.Danger => hover ? Theme.DangerWash : Theme.Fade(Theme.Button, 0f),
            Style.Ghost => active ? Theme.Raised : hover ? Theme.Fade(Theme.ButtonHover, down ? 0.7f : 1f) : Theme.Fade(Theme.Button, 0f),
            _ => active ? Theme.Raised : down ? Theme.ButtonDown : hover ? Theme.ButtonHover : Theme.Button,
        };
        if (style == Style.Accent && enabled) RoundFill(new Rectangle(r.X, r.Y + 2, r.Width, r.Height), Theme.Hex(0x3A0E0A, 90), 8f);
        RoundFill(r, bg, 8f);
        if (style == Style.Accent && enabled)
            DrawRectangle((int)(r.X + 8), (int)r.Y + 1, (int)(r.Width - 16), 1, Theme.Hex(0xFFFFFF, 60));   // a glint on the seal
        if (style == Style.Normal) RoundLine(r, hover ? Theme.BorderLight : Theme.Border, 8f);
        if (style == Style.Danger) RoundLine(r, hover ? Theme.Danger : Theme.Border, 8f);

        Color fg = !enabled ? Theme.TextFaint
            : style == Style.Accent ? Theme.AccentInk
            : style == Style.Danger ? Theme.Danger
            : active ? Theme.Accent : hover ? Theme.Text : Theme.Fade(Theme.Text, 0.88f);
        bool icons = icon != 0 && HasIcons;
        float lw = label.Length > 0 ? Measure(label, 15, style == Style.Accent) : 0f;
        float iw = icons ? 17f : 0f;
        float gap = icons && label.Length > 0 ? 9f : 0f;
        float x = r.X + (r.Width - lw - iw - gap) / 2;
        if (icons) DrawIcon(icon, x + 8, r.Y + r.Height / 2, label.Length > 0 ? 15 : 17, style == Style.Accent || !enabled ? fg : active ? Theme.Accent : hover ? Theme.Text : Theme.TextDim);
        if (label.Length > 0) Text(label, x + iw + gap, r.Y + (r.Height - 15) / 2 - 1, 15, fg, bold: style == Style.Accent);
        if (active && style == Style.Ghost) DrawRectangleRounded(new Rectangle(r.X + 8, r.Y + r.Height - 3, r.Width - 16, 2), 1f, 4, Theme.Accent);
        return pressed;
    }

    /// <summary>A left-aligned button with a title and a dim description line (the Add palette).</summary>
    public static bool PaletteButton(Rectangle r, string title, string description, Color swatch)
    {
        bool hover = Hover(r);
        if (hover) Hint = description;
        RoundFill(r, hover ? Theme.ButtonHover : Theme.PanelAlt, 3f);
        DrawRectangleLinesEx(r, 1f, hover ? Theme.Accent : Theme.Border);
        DrawRectangle((int)r.X + 8, (int)r.Y + 8, 10, (int)r.Height - 16, swatch);
        Text(Fit(title, r.Width - 34, 15), r.X + 26, r.Y + 5, 15, Theme.Text, bold: true);
        Text(Fit(description, r.Width - 34, 13), r.X + 26, r.Y + 24, 13, Theme.TextDim);
        return hover && Pressed;
    }

    public static bool Toggle(Rectangle r, string label, bool value, out bool result, string hint = "")
    {
        result = value;
        bool hover = Hover(r);
        if (hover && hint.Length > 0) Hint = hint;
        Text(label, r.X, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.Text);
        var pill = new Rectangle(r.X + r.Width - 38, r.Y + (r.Height - 20) / 2, 34, 20);
        DrawRectangleRounded(pill, 1f, 12, value ? Theme.Accent : hover ? Theme.Hex(0xB89D6E) : Theme.Hex(0xC6AC7D));
        float knob = value ? pill.X + pill.Width - 10 : pill.X + 10;
        DrawCircle((int)knob, (int)(pill.Y + 10) + 1, 7.5f, Theme.Hex(0x000000, 60));
        DrawCircle((int)knob, (int)(pill.Y + 10), 7f, value ? Theme.Field : Theme.Field);
        if (hover && Pressed)
        {
            result = !value;
            return true;
        }
        return false;
    }

    /// <summary>
    /// A number: drag left/right on it to scrub the value, click it to type one, or use the arrows.
    /// </summary>
    public static bool Number(string id, Rectangle r, float value, float step, out float result, string hint = "", Color? tag = null)
    {
        result = value;
        bool hover = Hover(r);
        if (hover) { Hint = hint.Length > 0 ? hint : "Drag sideways to change, click to type a number"; Cursor = MouseCursor.ResizeEw; }

        if (Focus == id) return TextEditor(id, r, out string typed) && TryParse(typed, out result);

        var left = new Rectangle(r.X, r.Y, 16, r.Height);
        var right = new Rectangle(r.X + r.Width - 16, r.Y, 16, r.Height);
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 5f);
        RoundLine(r, dragId == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border, 5f);
        if (tag is Color t) DrawRectangleRounded(new Rectangle(r.X + 3, r.Y + 5, 3, r.Height - 10), 1f, 4, t);
        string text = Format(value);
        MonoText(text, r.X + (r.Width - MeasureMono(text)) / 2, r.Y + (r.Height - 15) / 2, Theme.Text);
        if (hover)
        {
            Text("‹", left.X + 5, left.Y + (r.Height - 17) / 2 - 1, 17, Theme.TextDim);
            Text("›", right.X + 5, right.Y + (r.Height - 17) / 2 - 1, 17, Theme.TextDim);
        }

        if (hover && Pressed)
        {
            dragId = id;
            dragStartX = Mouse.X;
            dragStartValue = value;
            dragMoved = false;
        }
        if (dragId == id && Down)
        {
            float dx = Mouse.X - dragStartX;
            if (MathF.Abs(dx) > 3f) dragMoved = true;
            if (dragMoved)
            {
                float fine = IsKeyDown(KeyboardKey.LeftShift) ? 0.1f : 1f;
                float v = dragStartValue + MathF.Round(dx / 6f) * step * fine;
                if (MathF.Abs(v - value) > 1e-6f) { result = v; return true; }
            }
        }
        if (dragId == id && Released && !dragMoved)
        {
            dragId = null;
            if (CheckCollisionPointRec(Mouse, left)) { result = value - step; return true; }
            if (CheckCollisionPointRec(Mouse, right)) { result = value + step; return true; }
            StartTyping(id, Format(value));
        }
        return false;
    }

    public static bool IsDragging => dragId != null && dragMoved;

    public static bool TextField(string id, Rectangle r, string value, out string result, string hint = "", string placeholder = "")
    {
        result = value;
        bool hover = Hover(r);
        if (hover) { Hint = hint.Length > 0 ? hint : "Click to type"; Cursor = MouseCursor.IBeam; }
        if (Focus == id) return TextEditor(id, r, out result);
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 5f);
        RoundLine(r, hover ? Theme.BorderLight : Theme.Border, 5f);
        if (value.Length > 0) Text(Fit(value, r.Width - 16, 15), r.X + 8, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.Text);
        else if (placeholder.Length > 0) Text(placeholder, r.X + 8, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.TextFaint);
        if (hover && Pressed) StartTyping(id, value);
        return false;
    }

    public static void StartTyping(string id, string value)
    {
        Focus = id;
        buffer = value;
        caretBlink = 0;
    }

    public static void StopTyping() => Focus = null;

    /// <summary>What's in the text box being typed in right now (for search-as-you-type).</summary>
    public static string Buffer => buffer;

    /// <summary>The active text box: type, Backspace, Enter (or click away) to keep, Esc to cancel.</summary>
    static bool TextEditor(string id, Rectangle r, out string result)
    {
        result = buffer;
        int ch;
        while ((ch = GetCharPressed()) > 0)
            if (ch >= 32 && buffer.Length < 200) buffer += char.ConvertFromUtf32(ch);
        if ((IsKeyPressed(KeyboardKey.Backspace) || IsKeyPressedRepeat(KeyboardKey.Backspace)) && buffer.Length > 0)
            buffer = buffer[..^1];

        RoundFill(new Rectangle(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4), Theme.AccentSoft, 7f);
        RoundFill(r, Theme.Field, 5f);
        RoundLine(r, Theme.Accent, 5f);
        string shown = buffer;
        while (shown.Length > 0 && Measure(shown, 15) > r.Width - 18) shown = shown[1..];
        Text(shown, r.X + 8, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.Text);
        if ((caretBlink / 30) % 2 == 0)
        {
            float cx = r.X + 9 + Measure(shown, 15);
            DrawRectangle((int)cx, (int)r.Y + 5, 1, (int)r.Height - 10, Theme.Accent);
        }

        bool commit = IsKeyPressed(KeyboardKey.Enter) || IsKeyPressed(KeyboardKey.KpEnter) || IsKeyPressed(KeyboardKey.Tab)
                      || (Pressed && !CheckCollisionPointRec(Mouse, r));
        if (IsKeyPressed(KeyboardKey.Escape)) { Focus = null; return false; }
        if (commit)
        {
            Focus = null;
            result = buffer;
            return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- popups (dropdown lists, color picker)

    sealed class Popup
    {
        public string Id = "";
        public Rectangle Anchor;
        public string[] Options = Array.Empty<string>();
        public string[] Labels = Array.Empty<string>();
        public string Current = "";
        public Action<string>? Chosen;
        public bool Colors;
        public float Scroll;
        public int Frame;
    }

    static Popup? popup;
    static int frameCounter;

    public static bool PopupOpen => popup != null;

    /// <summary>A button showing the current choice; click it for a list to pick from.</summary>
    public static void Dropdown(string id, Rectangle r, string current, string[] options, Action<string> chosen,
                                string hint = "", Func<string, string>? label = null)
    {
        bool hover = Hover(r);
        if (hover) Hint = hint.Length > 0 ? hint : "Click to choose";
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 5f);
        RoundLine(r, popup?.Id == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border, 5f);
        string shown = label != null ? label(current) : current;
        Text(Fit(shown, r.Width - 30, 15), r.X + 8, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.Text);
        float ax = r.X + r.Width - 16, ay = r.Y + r.Height / 2;
        if (HasIcons) DrawIcon(Icon.ChevronDown, ax, ay + 1, 11, hover ? Theme.Text : Theme.TextDim);
        else DrawTriangle(new Vector2(ax - 4, ay - 2), new Vector2(ax, ay + 3), new Vector2(ax + 4, ay - 2), Theme.TextDim);
        if (hover && Pressed && popup == null)
            popup = new Popup
            {
                Id = id, Anchor = r, Options = options, Current = current, Chosen = chosen, Frame = frameCounter,
                Labels = options.Select(o => label != null ? label(o) : o).ToArray(),
            };
    }

    /// <summary>A color swatch with its hex code; click it for a palette (or type a hex code).</summary>
    public static void ColorField(string id, Rectangle r, string hex, Action<string> chosen)
    {
        bool hover = Hover(r);
        if (hover) Hint = "Click to pick a color";
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 5f);
        RoundLine(r, popup?.Id == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border, 5f);
        Color c = RelicEngine.Core.MathUtil.ParseHexColor(hex, Color.Magenta);
        var sw = new Rectangle(r.X + 5, r.Y + 5, 30, r.Height - 10);
        DrawChecker(sw);
        RoundFill(sw, c, 3f);
        RoundLine(sw, Theme.Fade(Theme.Text, 0.5f), 3f);
        MonoText(hex.ToUpperInvariant(), r.X + 46, r.Y + (r.Height - 15) / 2, Theme.Text);
        if (hover && Pressed && popup == null)
            popup = new Popup { Id = id, Anchor = r, Current = hex, Chosen = chosen, Colors = true, Frame = frameCounter };
    }

    static void DrawChecker(Rectangle r)
    {
        for (int y = 0; y < (int)r.Height; y += 6)
            for (int x = 0; x < (int)r.Width; x += 6)
                DrawRectangle((int)r.X + x, (int)r.Y + y, Math.Min(6, (int)r.Width - x), Math.Min(6, (int)r.Height - y),
                              ((x + y) / 6) % 2 == 0 ? Theme.Hex(0x9A9A9A) : Theme.Hex(0x6A6A6A));
    }

    /// <summary>Colors that suit this game: stone, wood, foliage, water, paint, plus see-through ones.</summary>
    public static readonly string[] Palette =
    {
        "#F2EEE6", "#D8D2C4", "#B8B2A6", "#8A8670", "#77735F", "#5E5A4A", "#3E3B31", "#1E1F1E",
        "#9C6B3F", "#A87A4E", "#7A5E3A", "#6E3B2C", "#5A4430", "#8A4A22", "#C9B27A", "#E0B020",
        "#5C8F2E", "#4F7F30", "#3E6E2A", "#2F5A23", "#55702E", "#3F4A27", "#4A5236", "#7FA43E",
        "#4F86C0", "#3E87A0", "#1F4F6E", "#2C4A3C", "#B8CADB", "#B4C2A0", "#E2E0D8", "#8C979C",
        "#C0392B", "#E2531E", "#D9A520", "#2DA04A", "#B5523F", "#E0DCD0", "#2A2A2A", "#16222A70",
        "#FFF0C01C", "#FFF0C026", "#E8F0EE55", "#1E140F90", "#FFFFFF80", "#00000060",
    };

    /// <summary>Draws the open popup on top of everything. Call once at the very end of the frame.</summary>
    // ---------------------------------------------------------------- springy feedback and tool tips

    static readonly Dictionary<string, (float Scale, float Speed)> pops = new();
    static readonly HashSet<string> popSeen = new();

    /// <summary>
    /// Every action gets a reaction: returns the rectangle grown a little while hovered, squashed while
    /// pressed, and springing back (with a small overshoot) when let go.
    /// </summary>
    public static Rectangle Pop(string key, Rectangle r, bool hover, bool down, float hoverScale = 1.05f)
    {
        popSeen.Add(key);
        if (hover) Cursor = MouseCursor.PointingHand;
        float target = down ? 0.94f : hover ? hoverScale : 1f;
        var (scale, speed) = pops.TryGetValue(key, out var v) ? v : (1f, 0f);
        float dt = MathF.Min(RelicEngine.Core.Clock.Delta, 1f / 30f);
        speed += (target - scale) * 700f * dt;
        speed *= MathF.Exp(-22f * dt);
        scale += speed * dt;
        pops[key] = (scale, speed);
        float w = r.Width * scale, h = r.Height * scale;
        return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
    }

    /// <summary>A floating panel: a clean sheet of parchment with soft corners and a faint inked edge.</summary>
    public static void Glass(Rectangle r, float radius = 12f) => Sheet(r, radius, false);

    static Texture2D? grainTexture;

    /// <summary>A dialog: the same parchment, with a thin ruled line inside the edge like the frame of an old map.</summary>
    public static void Paper(Rectangle r, bool ornaments = true) => Sheet(r, 12f, ornaments);

    /// <summary>
    /// Parchment: a warm sheet, a whisper of paper grain (no blotches or burnt edges: those looked muddy),
    /// a soft shadow under it, a faint inked edge and a light top highlight.
    /// </summary>
    static void Sheet(Rectangle r, float radius, bool ruled)
    {
        Shadow(r, radius, 10);
        RoundFill(r, Theme.Glass, radius);
        var tex = grainTexture ??= MakeGrain();
        float inset = MathF.Min(radius * 0.7f, MathF.Min(r.Width, r.Height) / 2 - 1);
        if (inset > 0)
        {
            var inner = new Rectangle(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset);
            DrawTexturePro(tex, new Rectangle(inner.X * 0.73f, inner.Y * 0.73f, inner.Width, inner.Height), inner, Vector2.Zero, 0f, Color.White);
        }
        // A light edge on top (the sheet catches the light), a faint ink line all round.
        DrawRectangleGradientV((int)(r.X + radius), (int)r.Y + 1, (int)(r.Width - 2 * radius), 1, Theme.Hex(0xFFFFFF, 110), Theme.Hex(0xFFFFFF, 110));
        RoundLine(r, Theme.Fade(Theme.GlassEdge, 0.38f), radius, 1.2f);
        if (ruled && r.Width > 80 && r.Height > 60)
            RoundLine(new Rectangle(r.X + 7, r.Y + 7, r.Width - 14, r.Height - 14), Theme.Fade(Theme.GlassEdge, 0.18f), radius - 4, 1f);
    }

    /// <summary>A soft, tiling paper grain: see-through ink specks and faint long fibers.</summary>
    static Texture2D MakeGrain()
    {
        const int N = 256;
        var img = GenImageColor(N, N, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float n = 0.6f * Value(x, y, 32) + 0.4f * Value(x * 3, y, 8);   // soft clouds, stretched fibers
                float a = Math.Clamp((n - 0.4f) * 18f, 0f, 8f) + (Hash(x, y, 5) > 0.985f ? 9f : 0f);
                ImageDrawPixel(ref img, x, y, new Color((byte)0x6B, (byte)0x4A, (byte)0x26, (byte)a));
            }
        var tex = LoadTextureFromImage(img);
        UnloadImage(img);
        SetTextureWrap(tex, TextureWrap.Repeat);
        SetTextureFilter(tex, TextureFilter.Bilinear);
        return tex;

        static float Hash(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393) + (uint)(y * 668265263) + (uint)(salt * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }
        // Smooth noise that wraps at the texture edge, so panels tile without seams.
        static float Value(int x, int y, int cell)
        {
            int cells = N / cell;
            float fx = x / (float)cell, fy = y / (float)cell;
            int x0 = (int)fx, y0 = (int)fy;
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3 - 2 * tx);
            ty = ty * ty * (3 - 2 * ty);
            float a = Hash(x0 % cells, y0 % cells, cell), b = Hash((x0 + 1) % cells, y0 % cells, cell);
            float c = Hash(x0 % cells, (y0 + 1) % cells, cell), d = Hash((x0 + 1) % cells, (y0 + 1) % cells, cell);
            return a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty;
        }
    }

    static string tipText = "";
    static float tipTimer;

    /// <summary>The hint for whatever is under the mouse, shown as a bubble by the mouse after a moment.</summary>
    public static void DrawTooltip()
    {
        if (Hint != tipText) { tipText = Hint; tipTimer = 0f; }
        tipTimer += RelicEngine.Core.Clock.Delta;
        if (tipText.Length == 0 || tipTimer < 0.45f || PopupOpen || Down) return;
        float a = Math.Clamp((tipTimer - 0.45f) / 0.12f, 0f, 1f);
        var lines = Wrap(tipText, 320, 14).Take(5).ToList();
        float w = lines.Max(l => Measure(l, 14)) + 26, h = lines.Count * 19 + 16;
        float x = Mouse.X + 16, y = Mouse.Y + 22;
        if (x + w > GetScreenWidth() - 8) x = Mouse.X - w - 8;
        if (y + h > GetScreenHeight() - 8) y = Mouse.Y - h - 10;
        var r = new Rectangle(x, y + (1f - a) * 6f, w, h);
        Shadow(r, 8f, 8);
        RoundFill(r, Theme.Fade(Theme.Chrome, 0.94f * a), 8f);   // dark ink notes stand out from the parchment
        for (int i = 0; i < lines.Count; i++) Text(lines[i], r.X + 13, r.Y + 8 + i * 19, 14, Theme.Fade(Theme.Hex(0xF4EAD2), a));
    }

    // ---------------------------------------------------------------- polish: cursors and pop-ins

    /// <summary>The mouse cursor for this frame (widgets under the mouse set it; reset every frame).</summary>
    public static MouseCursor Cursor = MouseCursor.Default;
    static MouseCursor shownCursor = MouseCursor.Default;

    static readonly Dictionary<string, double> popIns = new();
    static readonly HashSet<string> popInSeen = new();

    /// <summary>
    /// Things that appear (pop-ups, dialogs, menus) grow in from a point over a blink, with a little
    /// overshoot, instead of just being there. Wrap their drawing in BeginPopIn / EndPopIn.
    /// </summary>
    public static bool BeginPopIn(string key, Vector2 from, float startScale = 0.9f, float seconds = 0.16f)
    {
        popInSeen.Add(key);
        if (!popIns.TryGetValue(key, out double t0)) popIns[key] = t0 = RelicEngine.Core.Clock.Now;
        float t = (float)((RelicEngine.Core.Clock.Now - t0) / seconds);
        if (t >= 1f || FakeMouse != null) return false;
        float u = t - 1f;
        float ease = 1f + 2.2f * u * u * u + 1.2f * u * u;   // ease out, a touch past, and back
        float s = startScale + (1f - startScale) * ease;
        Rlgl.DrawRenderBatchActive();
        Rlgl.PushMatrix();
        Rlgl.Translatef(from.X, from.Y, 0f);
        Rlgl.Scalef(s, s, 1f);
        Rlgl.Translatef(-from.X, -from.Y, 0f);
        return true;
    }

    public static void EndPopIn(bool began)
    {
        if (!began) return;
        Rlgl.DrawRenderBatchActive();
        Rlgl.PopMatrix();
    }

    /// <summary>0..1 since something keyed like this first appeared (for fades).</summary>
    public static float Appear(string key, float seconds)
    {
        popInSeen.Add(key);
        if (!popIns.TryGetValue(key, out double t0)) popIns[key] = t0 = RelicEngine.Core.Clock.Now;
        return Math.Clamp((float)((RelicEngine.Core.Clock.Now - t0) / seconds), 0f, 1f);
    }

    public static void EndFrame()
    {
        foreach (string k in popIns.Keys.Where(k => !popInSeen.Contains(k)).ToList()) popIns.Remove(k);
        popInSeen.Clear();
        if (popup != null) Cursor = MouseCursor.PointingHand;
        if (Cursor != shownCursor && !RelicEngine.Core.Input.Headless) { SetMouseCursor(Cursor); shownCursor = Cursor; }
        frameCounter++;
        foreach (string k in pops.Keys.Where(k => !popSeen.Contains(k)).ToList()) pops.Remove(k);
        popSeen.Clear();
        if (popup == null) return;
        var p = popup;
        inPopup = true;
        bool fresh = p.Frame == frameCounter - 1;

        Rectangle box;
        if (p.Colors)
        {
            const int cols = 8, cell = 26;
            int rows = (Palette.Length + cols - 1) / cols;
            box = new Rectangle(p.Anchor.X, p.Anchor.Y + p.Anchor.Height + 2, cols * cell + 12, rows * cell + 52);
            box = KeepOnScreen(box);
            Shadow(box);
            RoundFill(box, Theme.Header, 8f);
            RoundLine(box, Theme.BorderLight, 8f);
            for (int i = 0; i < Palette.Length; i++)
            {
                var cellRect = new Rectangle(box.X + 6 + (i % cols) * cell, box.Y + 6 + (i / cols) * cell, cell - 3, cell - 3);
                DrawChecker(cellRect);
                DrawRectangleRec(cellRect, RelicEngine.Core.MathUtil.ParseHexColor(Palette[i], Color.Magenta));
                bool hover = CheckCollisionPointRec(Mouse, cellRect);
                if (hover) { DrawRectangleLinesEx(cellRect, 2f, Theme.Text); Hint = Palette[i]; }
                if (hover && Pressed && !fresh) { p.Chosen?.Invoke(Palette[i]); popup = null; inPopup = false; return; }
            }
            var hexRect = new Rectangle(box.X + 6, box.Y + box.Height - 38, box.Width - 12, 30);
            if (TextField(p.Id + "#hex", hexRect, p.Current, out string typed, "Type a hex color like #8A8670 (or #RRGGBBAA for see-through)"))
            {
                if (RelicEngine.Core.MathUtil.ParseHexColor(typed, new Color(1, 2, 3, 4)) is var parsed && !(parsed.R == 1 && parsed.G == 2 && parsed.B == 3))
                    p.Chosen?.Invoke(typed.StartsWith('#') ? typed : "#" + typed);
                popup = null;
                inPopup = false;
                return;
            }
        }
        else
        {
            const int row = 26;
            int visible = Math.Min(p.Options.Length, 14);
            box = new Rectangle(p.Anchor.X, p.Anchor.Y + p.Anchor.Height + 2, MathF.Max(p.Anchor.Width, 180), visible * row + 6);
            box = KeepOnScreen(box);
            Shadow(box);
            RoundFill(box, Theme.Header, 8f);
            RoundLine(box, Theme.BorderLight, 8f);
            float maxScroll = MathF.Max(0, p.Options.Length - visible) * row;
            if (CheckCollisionPointRec(Mouse, box)) p.Scroll = Math.Clamp(p.Scroll - Wheel * row * 2, 0, maxScroll);
            BeginScissorMode((int)box.X, (int)box.Y + 3, (int)box.Width, (int)box.Height - 6);
            for (int i = 0; i < p.Options.Length; i++)
            {
                var rr = new Rectangle(box.X + 3, box.Y + 3 + i * row - p.Scroll, box.Width - 6, row);
                if (rr.Y + rr.Height < box.Y || rr.Y > box.Y + box.Height) continue;
                bool hover = CheckCollisionPointRec(Mouse, rr) && CheckCollisionPointRec(Mouse, box);
                bool current = p.Options[i] == p.Current;
                if (hover) RoundFill(rr, Theme.Selection, 5f);
                if (current && HasIcons) DrawIcon(Icon.Tick, rr.X + rr.Width - 16, rr.Y + row / 2, 11, Theme.Accent);
                Text(Fit(p.Labels[i], rr.Width - 34, 15), rr.X + 10, rr.Y + 4, 15, current ? Theme.Accent : Theme.Text);
                if (hover && Pressed && !fresh)
                {
                    EndScissorMode();
                    p.Chosen?.Invoke(p.Options[i]);
                    popup = null;
                    inPopup = false;
                    return;
                }
            }
            EndScissorMode();
        }

        // Click anywhere else (or Esc) closes it.
        if (!fresh && ((Pressed && !CheckCollisionPointRec(Mouse, box) && !CheckCollisionPointRec(Mouse, p.Anchor)) || IsKeyPressed(KeyboardKey.Escape)))
            popup = null;
        else if (!fresh && Pressed && CheckCollisionPointRec(Mouse, p.Anchor))
            popup = null;
        inPopup = false;
    }

    static Rectangle KeepOnScreen(Rectangle r)
    {
        if (r.X + r.Width > GetScreenWidth() - 4) r.X = GetScreenWidth() - 4 - r.Width;
        if (r.Y + r.Height > GetScreenHeight() - 4) r.Y = MathF.Max(4, GetScreenHeight() - 4 - r.Height);
        return r;
    }

    // ---------------------------------------------------------------- numbers

    public static string Format(float v)
    {
        if (MathF.Abs(v) < 0.0005f) v = 0f;
        return v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string s, out float v)
        => float.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
