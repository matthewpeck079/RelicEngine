using System.Globalization;
using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>Colors and sizes for the editor: a dark, high-contrast tool look with one warm accent.</summary>
public static class Theme
{
    public static readonly Color Viewport = Hex(0x16171A);
    public static readonly Color Panel = Hex(0x1E2024);
    public static readonly Color PanelAlt = Hex(0x24272C);
    public static readonly Color Header = Hex(0x2A2D33);
    public static readonly Color Field = Hex(0x141518);
    public static readonly Color FieldHover = Hex(0x1A1C20);
    public static readonly Color Border = Hex(0x33363D);
    public static readonly Color BorderLight = Hex(0x454952);
    public static readonly Color Text = Hex(0xDADDE3);
    public static readonly Color TextDim = Hex(0x8C919B);
    public static readonly Color TextFaint = Hex(0x5E636C);
    public static readonly Color Accent = Hex(0xE8A33D);
    public static readonly Color AccentDark = Hex(0x8A5F22);
    public static readonly Color Selection = Hex(0x2F4566);
    public static readonly Color SelectionText = Hex(0xEAF1FF);
    public static readonly Color Button = Hex(0x2C2F35);
    public static readonly Color ButtonHover = Hex(0x373B42);
    public static readonly Color ButtonDown = Hex(0x23262B);
    public static readonly Color Good = Hex(0x5DBB63);
    public static readonly Color Danger = Hex(0xD9534F);
    public static readonly Color AxisX = Hex(0xE5534B);
    public static readonly Color AxisY = Hex(0x6CC24A);
    public static readonly Color AxisZ = Hex(0x4C8DF6);

    public static Color Hex(int rgb, byte a = 255) => new((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), a);
    public static Color Fade(Color c, float alpha) => new(c.R, c.G, c.B, (byte)(c.A * Math.Clamp(alpha, 0f, 1f)));
}

/// <summary>
/// A small immediate-mode UI for the editor: call a widget every frame, it draws itself and returns
/// true when the user changed it. Text uses Windows' Segoe UI when it's there, raylib's font otherwise.
/// </summary>
public static class Ui
{
    // ---------------------------------------------------------------- fonts

    static readonly Dictionary<(int, bool), Font> fonts = new();
    static Font mono;
    static bool fontsLoaded;
    static string fontFolder = "";

    public static void LoadFonts()
    {
        if (fontsLoaded) return;
        fontsLoaded = true;
        fontFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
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
        f = Load(bold ? "seguisb.ttf" : "segoeui.ttf", size) ?? Load("segoeui.ttf", size) ?? GetFontDefault();
        fonts[(size, bold)] = f;
        return f;
    }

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
    public static bool Pressed, Down, Released, RightPressed;
    public static float Wheel;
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
        Mouse = GetMousePosition();
        Pressed = IsMouseButtonPressed(MouseButton.Left);
        Down = IsMouseButtonDown(MouseButton.Left);
        Released = IsMouseButtonReleased(MouseButton.Left);
        RightPressed = IsMouseButtonPressed(MouseButton.Right);
        Wheel = GetMouseWheelMove();
        lastBlockers.Clear();
        lastBlockers.AddRange(blockers);
        blockers.Clear();
        Hint = "";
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

    public static void RoundFill(Rectangle r, Color c, float radius = 4f)
    {
        float roundness = Math.Clamp(radius * 2f / MathF.Max(MathF.Min(r.Width, r.Height), 1f), 0f, 1f);
        DrawRectangleRounded(r, roundness, 6, c);
    }

    public static void SectionHeader(Rectangle r, string text, bool open = true)
    {
        Fill(r, Theme.Header);
        DrawRectangle((int)r.X, (int)r.Y, 3, (int)r.Height, Theme.Accent);
        Text(text.ToUpperInvariant(), r.X + 12, r.Y + (r.Height - 14) / 2 - 1, 13, Theme.TextDim, bold: true);
    }

    // ---------------------------------------------------------------- widgets

    public enum Style { Normal, Accent, Danger, Ghost }

    public static bool Button(Rectangle r, string label, Style style = Style.Normal, string hint = "", bool enabled = true)
    {
        bool hover = enabled && Hover(r);
        if (hover && hint.Length > 0) Hint = hint;
        Color bg = style switch
        {
            Style.Accent => hover ? Theme.Hex(0xF2B457) : Theme.Accent,
            Style.Danger => hover ? Theme.Hex(0xE36763) : Theme.Hex(0x9C3A37),
            Style.Ghost => hover ? Theme.ButtonHover : Theme.Fade(Theme.Button, 0f),
            _ => hover ? (Down ? Theme.ButtonDown : Theme.ButtonHover) : Theme.Button,
        };
        RoundFill(r, bg, 3f);
        if (style == Style.Normal) DrawRectangleLinesEx(r, 1f, hover ? Theme.BorderLight : Theme.Border);
        Color fg = !enabled ? Theme.TextFaint : style == Style.Accent ? Theme.Hex(0x1A1308) : Theme.Text;
        float w = Measure(label, 15);
        Text(label, r.X + (r.Width - w) / 2, r.Y + (r.Height - 15) / 2 - 1, 15, fg, bold: style == Style.Accent);
        return hover && Pressed;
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
        var pill = new Rectangle(r.X + r.Width - 40, r.Y + (r.Height - 18) / 2, 36, 18);
        DrawRectangleRounded(pill, 1f, 8, value ? Theme.Accent : Theme.Hex(0x3A3D44));
        float knob = value ? pill.X + pill.Width - 9 : pill.X + 9;
        DrawCircle((int)knob, (int)(pill.Y + 9), 6.5f, value ? Theme.Hex(0x1A1308) : Theme.Text);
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
        if (hover) Hint = hint.Length > 0 ? hint : "Drag sideways to change, click to type a number";

        if (Focus == id) return TextEditor(id, r, out string typed) && TryParse(typed, out result);

        var left = new Rectangle(r.X, r.Y, 16, r.Height);
        var right = new Rectangle(r.X + r.Width - 16, r.Y, 16, r.Height);
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 3f);
        DrawRectangleLinesEx(r, 1f, dragId == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border);
        if (tag is Color t) DrawRectangle((int)r.X + 1, (int)r.Y + 1, 3, (int)r.Height - 2, t);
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
        if (hover) Hint = hint.Length > 0 ? hint : "Click to type";
        if (Focus == id) return TextEditor(id, r, out result);
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 3f);
        DrawRectangleLinesEx(r, 1f, hover ? Theme.BorderLight : Theme.Border);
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

    /// <summary>The active text box: type, Backspace, Enter (or click away) to keep, Esc to cancel.</summary>
    static bool TextEditor(string id, Rectangle r, out string result)
    {
        result = buffer;
        int ch;
        while ((ch = GetCharPressed()) > 0)
            if (ch >= 32 && buffer.Length < 200) buffer += char.ConvertFromUtf32(ch);
        if ((IsKeyPressed(KeyboardKey.Backspace) || IsKeyPressedRepeat(KeyboardKey.Backspace)) && buffer.Length > 0)
            buffer = buffer[..^1];

        RoundFill(r, Theme.Field, 3f);
        DrawRectangleLinesEx(r, 1f, Theme.Accent);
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
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 3f);
        DrawRectangleLinesEx(r, 1f, popup?.Id == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border);
        string shown = label != null ? label(current) : current;
        Text(Fit(shown, r.Width - 30, 15), r.X + 8, r.Y + (r.Height - 15) / 2 - 1, 15, Theme.Text);
        float ax = r.X + r.Width - 16, ay = r.Y + r.Height / 2;
        DrawTriangle(new Vector2(ax - 4, ay - 2), new Vector2(ax, ay + 3), new Vector2(ax + 4, ay - 2), Theme.TextDim);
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
        RoundFill(r, hover ? Theme.FieldHover : Theme.Field, 3f);
        DrawRectangleLinesEx(r, 1f, popup?.Id == id ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border);
        Color c = RelicEngine.Core.MathUtil.ParseHexColor(hex, Color.Magenta);
        var sw = new Rectangle(r.X + 4, r.Y + 4, 34, r.Height - 8);
        DrawChecker(sw);
        DrawRectangleRec(sw, c);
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
    public static void EndFrame()
    {
        frameCounter++;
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
            Fill(box, Theme.PanelAlt);
            DrawRectangleLinesEx(box, 1f, Theme.Accent);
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
            Fill(box, Theme.PanelAlt);
            DrawRectangleLinesEx(box, 1f, Theme.Accent);
            float maxScroll = MathF.Max(0, p.Options.Length - visible) * row;
            if (CheckCollisionPointRec(Mouse, box)) p.Scroll = Math.Clamp(p.Scroll - Wheel * row * 2, 0, maxScroll);
            BeginScissorMode((int)box.X, (int)box.Y + 3, (int)box.Width, (int)box.Height - 6);
            for (int i = 0; i < p.Options.Length; i++)
            {
                var rr = new Rectangle(box.X + 3, box.Y + 3 + i * row - p.Scroll, box.Width - 6, row);
                if (rr.Y + rr.Height < box.Y || rr.Y > box.Y + box.Height) continue;
                bool hover = CheckCollisionPointRec(Mouse, rr) && CheckCollisionPointRec(Mouse, box);
                bool current = p.Options[i] == p.Current;
                if (hover || current) Fill(rr, hover ? Theme.Selection : Theme.Header);
                Text(Fit(p.Labels[i], rr.Width - 16, 15), rr.X + 8, rr.Y + 4, 15, current ? Theme.Accent : Theme.Text);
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
