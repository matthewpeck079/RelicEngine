using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Developer menu (F3): a panel down the left side with tabs, so the game stays visible.
/// Tabs are rebuilt every frame from a function, so what they show is always live.
///
/// Mouse: click tabs and rows, wheel scrolls. Keyboard: Up/Down pick a row, Left/Right change
/// it, Enter does it, Tab / Shift+Tab switch tabs, F3 or Esc closes. While it's open the player
/// ignores movement keys and the mouse is free. The scene decides the tabs (see GameScene).
/// </summary>
public sealed class DebugMenu : Entity
{
    // ---------------------------------------------------------------- what a tab is made of

    public abstract record Item;
    /// <summary>A section title.</summary>
    public sealed record Header(string Text) : Item;
    /// <summary>Read-only text (wraps).</summary>
    public sealed record Info(string Text, Color? Tint = null) : Item;
    /// <summary>Does something. Hint is shown dimmed on the right (e.g. a hotkey or "1/12").</summary>
    public sealed record Button(string Label, Action Run, string Hint = "") : Item;
    public sealed record Toggle(string Label, bool Value, Action<bool> Set, string Hint = "") : Item;
    /// <summary>One of several values; Left/Right or clicking the arrows steps through them.</summary>
    public sealed record Choice(string Label, string[] Options, int Index, Action<int> Set) : Item;

    public sealed record Tab(string Name, Func<IEnumerable<Item>> Build);

    // ---------------------------------------------------------------- look

    static readonly Color PanelColor = new((byte)16, (byte)18, (byte)22, (byte)236);
    static readonly Color Border = new((byte)62, (byte)68, (byte)80, (byte)255);
    static readonly Color Accent = new((byte)235, (byte)200, (byte)70, (byte)255);
    static readonly Color TextColor = new((byte)230, (byte)232, (byte)236, (byte)255);
    static readonly Color Dim = new((byte)140, (byte)146, (byte)158, (byte)255);
    static readonly Color RowHover = new((byte)40, (byte)44, (byte)54, (byte)255);
    static readonly Color TabIdle = new((byte)30, (byte)33, (byte)40, (byte)255);
    static readonly Color PillOff = new((byte)70, (byte)75, (byte)86, (byte)255);

    const int Margin = 20, Width = 470, Pad = 16;
    const int TitleHeight = 46, TabHeight = 32, FooterHeight = 30;
    const int RowHeight = 32, HeaderHeight = 30, InfoLine = 20, Gap = 4;
    const int TextSize = 18, SmallSize = 16;

    // ---------------------------------------------------------------- state

    readonly List<Tab> tabs;
    readonly Func<string> subtitle;
    int tabIndex;
    int selected = -1;       // index into the current tab's items (selectable ones only)
    float scroll;
    List<Item> items = new();

    public bool IsOpen { get; private set; }

    public DebugMenu(List<Tab> tabs, Func<string> subtitle)
    {
        this.tabs = tabs;
        this.subtitle = subtitle;
        DevTools.MenuOpen = false;
        int last = tabs.FindIndex(t => t.Name == DevTools.LastTab);
        tabIndex = last >= 0 ? last : 0;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        DevTools.MenuOpen = false;
        Input.LockCursor(true);
    }

    void Open()
    {
        items = tabs.Count > 0 ? tabs[tabIndex].Build().ToList() : new List<Item>();
        IsOpen = true;
        DevTools.MenuOpen = true;
        Input.LockCursor(false);
    }

    static bool Selectable(Item item) => item is Button or Toggle or Choice;

    // ---------------------------------------------------------------- layout

    Rectangle PanelRect() => new(Margin, Margin, Width, GetScreenHeight() - Margin * 2);

    Rectangle ListRect()
    {
        var p = PanelRect();
        float top = p.Y + TitleHeight + TabHeight + 8;
        return new Rectangle(p.X, top, p.Width, p.Y + p.Height - FooterHeight - top);
    }

    Rectangle TabRect(int i)
    {
        var p = PanelRect();
        float w = (p.Width - Pad * 2) / Math.Max(tabs.Count, 1);
        return new Rectangle(p.X + Pad + i * w, p.Y + TitleHeight, w - 4, TabHeight);
    }

    int ContentWidth => Width - Pad * 2 - 10;

    int ItemHeight(Item item) => item switch
    {
        Header => HeaderHeight,
        Info info => Wrap(info.Text, ContentWidth, SmallSize).Count * InfoLine + 2,
        _ => RowHeight,
    };

    /// <summary>Where each item sits, in list coordinates (0 = top of the scrolled list).</summary>
    List<(Item Item, float Y, int Height)> Layout()
    {
        var result = new List<(Item, float, int)>(items.Count);
        float y = 0f;
        foreach (var item in items)
        {
            int h = ItemHeight(item);
            result.Add((item, y, h));
            y += h + Gap;
        }
        return result;
    }

    static List<string> Wrap(string text, int width, int size)
    {
        var lines = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string attempt = line.Length == 0 ? word : line + " " + word;
                if (MeasureText(attempt, size) > width && line.Length > 0)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = attempt;
            }
            lines.Add(line);
        }
        return lines;
    }

    // ---------------------------------------------------------------- input

    public override void Update(float dt)
    {
        if (Input.IsPressed(GameActions.ToggleDebugMenu))
        {
            if (IsOpen) Close(); else Open();
            return;
        }
        if (!IsOpen) return;
        if (Input.KeyPressed(KeyboardKey.Escape)) { Close(); return; }

        items = tabs.Count > 0 ? tabs[tabIndex].Build().ToList() : new List<Item>();

        // Tabs
        bool shift = Input.KeyDown(KeyboardKey.LeftShift) || Input.KeyDown(KeyboardKey.RightShift);
        if (Input.KeyPressed(KeyboardKey.Tab) && tabs.Count > 0)
            SwitchTab((tabIndex + (shift ? tabs.Count - 1 : 1)) % tabs.Count);

        Vector2 mouse = Input.MousePosition;
        bool click = Input.MouseButtonPressed(MouseButton.Left);
        for (int i = 0; i < tabs.Count; i++)
            if (click && CheckCollisionPointRec(mouse, TabRect(i))) { SwitchTab(i); return; }

        var layout = Layout();
        var list = ListRect();

        // Scrolling
        float contentHeight = layout.Count > 0 ? layout[^1].Y + layout[^1].Height : 0f;
        float maxScroll = MathF.Max(0f, contentHeight - list.Height + 8);
        if (CheckCollisionPointRec(mouse, PanelRect())) scroll -= Input.MouseWheel * 60f;

        // Keyboard selection
        var selectable = Enumerable.Range(0, items.Count).Where(i => Selectable(items[i])).ToList();
        if (selectable.Count > 0)
        {
            int at = selectable.IndexOf(selected);
            if (Input.KeyPressed(KeyboardKey.Down)) { selected = selectable[at < 0 ? 0 : Math.Min(at + 1, selectable.Count - 1)]; KeepVisible(layout, list); }
            if (Input.KeyPressed(KeyboardKey.Up)) { selected = selectable[at < 0 ? 0 : Math.Max(at - 1, 0)]; KeepVisible(layout, list); }
        }
        scroll = Math.Clamp(scroll, 0f, maxScroll);

        // Mouse hover / click on rows
        if (CheckCollisionPointRec(mouse, list))
        {
            for (int i = 0; i < layout.Count; i++)
            {
                if (!Selectable(layout[i].Item)) continue;
                var r = RowRect(layout[i], list);
                if (!CheckCollisionPointRec(mouse, r)) continue;
                if (Input.RawMouseDelta.LengthSquared() > 0f || click) selected = i;
                if (click) Click(layout[i].Item, r, mouse);
            }
        }

        // Keyboard actions on the selected row
        if (selected >= 0 && selected < items.Count)
        {
            var item = items[selected];
            if (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.KpEnter))
            {
                if (item is Button b) b.Run();
                else if (item is Toggle t) t.Set(!t.Value);
                else if (item is Choice c) Step(c, 1, wrap: true);
            }
            else if (Input.KeyPressed(KeyboardKey.Right))
            {
                if (item is Toggle t) t.Set(true);
                else if (item is Choice c) Step(c, 1, wrap: false);
            }
            else if (Input.KeyPressed(KeyboardKey.Left))
            {
                if (item is Toggle t) t.Set(false);
                else if (item is Choice c) Step(c, -1, wrap: false);
            }
        }
    }

    void SwitchTab(int i)
    {
        tabIndex = i;
        DevTools.LastTab = tabs[i].Name;
        selected = -1;
        scroll = 0f;
        items = tabs[i].Build().ToList();
    }

    void KeepVisible(List<(Item Item, float Y, int Height)> layout, Rectangle list)
    {
        if (selected < 0 || selected >= layout.Count) return;
        var (_, y, h) = layout[selected];
        if (y < scroll) scroll = y;
        if (y + h > scroll + list.Height - 8) scroll = y + h - list.Height + 8;
    }

    static void Step(Choice c, int direction, bool wrap)
    {
        if (c.Options.Length == 0) return;
        int next = c.Index + direction;
        next = wrap ? (next + c.Options.Length) % c.Options.Length : Math.Clamp(next, 0, c.Options.Length - 1);
        if (next != c.Index) c.Set(next);
    }

    /// <summary>Clicks: buttons run, toggles flip, choices go back on "&lt;" and forward anywhere else.</summary>
    static void Click(Item item, Rectangle r, Vector2 mouse)
    {
        switch (item)
        {
            case Button b:
                b.Run();
                break;
            case Toggle t:
                t.Set(!t.Value);
                break;
            case Choice c when c.Options.Length > 0:
            {
                string value = c.Options[Math.Clamp(c.Index, 0, c.Options.Length - 1)];
                float valueX = r.X + r.Width - 12 - 20 - MeasureText(value, TextSize);
                bool back = mouse.X >= valueX - 30 && mouse.X < valueX;
                Step(c, back ? -1 : 1, wrap: !back);
                break;
            }
        }
    }

    Rectangle RowRect((Item Item, float Y, int Height) row, Rectangle list)
        => new(list.X + Pad, list.Y + row.Y - scroll, list.Width - Pad * 2 - 10, row.Height);

    // ---------------------------------------------------------------- drawing

    /// <summary>Drawn by the scene after its HUD, so the menu is always on top.</summary>
    public void DrawPanel()
    {
        if (!IsOpen) return;

        var p = PanelRect();
        DrawRectangleRec(p, PanelColor);
        DrawRectangleLinesEx(p, 1f, Border);

        // Title
        DrawText("DEV MENU", (int)p.X + Pad, (int)p.Y + 14, 22, Accent);
        string sub = subtitle();
        int subWidth = MeasureText(sub, SmallSize);
        DrawText(sub, (int)(p.X + p.Width - Pad - subWidth), (int)p.Y + 18, SmallSize, Dim);

        // Tabs
        Vector2 mouse = Input.MousePosition;
        for (int i = 0; i < tabs.Count; i++)
        {
            var r = TabRect(i);
            bool active = i == tabIndex;
            bool hover = CheckCollisionPointRec(mouse, r);
            DrawRectangleRec(r, active ? Accent : hover ? RowHover : TabIdle);
            int tw = MeasureText(tabs[i].Name, SmallSize);
            DrawText(tabs[i].Name, (int)(r.X + (r.Width - tw) / 2), (int)(r.Y + (r.Height - SmallSize) / 2), SmallSize,
                     active ? PanelColor : TextColor);
        }

        // Rows
        var list = ListRect();
        var layout = Layout();
        BeginScissorMode((int)list.X, (int)list.Y, (int)list.Width, (int)list.Height);
        if (layout.Count == 0)
            DrawText("Nothing here.", (int)list.X + Pad, (int)list.Y + 6, TextSize, Dim);
        for (int i = 0; i < layout.Count; i++)
        {
            var r = RowRect(layout[i], list);
            if (r.Y + r.Height < list.Y || r.Y > list.Y + list.Height) continue;
            DrawItem(layout[i].Item, r, i == selected);
        }
        EndScissorMode();

        // Scrollbar
        float contentHeight = layout.Count > 0 ? layout[^1].Y + layout[^1].Height : 0f;
        if (contentHeight > list.Height)
        {
            float barH = MathF.Max(30f, list.Height * list.Height / contentHeight);
            float barY = list.Y + (list.Height - barH) * (scroll / MathF.Max(contentHeight - list.Height + 8, 1f));
            DrawRectangleRec(new Rectangle(p.X + p.Width - 10, barY, 4, barH), Border);
        }

        // Footer
        DrawLine((int)p.X, (int)(p.Y + p.Height - FooterHeight), (int)(p.X + p.Width), (int)(p.Y + p.Height - FooterHeight), Border);
        DrawText("Up/Down pick   Left/Right change   Enter do   Tab next tab   F3 close",
                 (int)p.X + Pad, (int)(p.Y + p.Height - FooterHeight + 9), 14, Dim);
    }

    void DrawItem(Item item, Rectangle r, bool isSelected)
    {
        int textY = (int)(r.Y + (r.Height - TextSize) / 2);
        switch (item)
        {
            case Header h:
                DrawText(h.Text.ToUpperInvariant(), (int)r.X, (int)r.Y + 10, SmallSize, Accent);
                DrawLine((int)r.X, (int)(r.Y + r.Height - 2), (int)(r.X + r.Width), (int)(r.Y + r.Height - 2), Border);
                return;

            case Info info:
            {
                int y = (int)r.Y;
                foreach (string line in Wrap(info.Text, ContentWidth, SmallSize))
                {
                    DrawText(line, (int)r.X + 4, y, SmallSize, info.Tint ?? Dim);
                    y += InfoLine;
                }
                return;
            }
        }

        // Selectable rows
        if (isSelected)
        {
            DrawRectangleRec(r, RowHover);
            DrawRectangle((int)r.X, (int)r.Y, 3, (int)r.Height, Accent);
        }

        switch (item)
        {
            case Button b:
            {
                DrawText(b.Label, (int)r.X + 12, textY, TextSize, TextColor);
                int right = (int)(r.X + r.Width - 12);
                DrawText(">", right - MeasureText(">", TextSize), textY, TextSize, isSelected ? Accent : Dim);
                if (b.Hint.Length > 0)
                    DrawText(b.Hint, right - 22 - MeasureText(b.Hint, SmallSize), textY + 1, SmallSize, Dim);
                break;
            }
            case Toggle t:
            {
                DrawText(t.Label, (int)r.X + 12, textY, TextSize, TextColor);
                var pill = new Rectangle(r.X + r.Width - 56, r.Y + (r.Height - 20) / 2, 44, 20);
                DrawRectangleRounded(pill, 1f, 8, t.Value ? Accent : PillOff);
                float knobX = t.Value ? pill.X + pill.Width - 10 : pill.X + 10;
                DrawCircle((int)knobX, (int)(pill.Y + 10), 7, t.Value ? PanelColor : TextColor);
                if (t.Hint.Length > 0)
                    DrawText(t.Hint, (int)(pill.X - 12 - MeasureText(t.Hint, SmallSize)), textY + 1, SmallSize, Dim);
                break;
            }
            case Choice c:
            {
                DrawText(c.Label, (int)r.X + 12, textY, TextSize, TextColor);
                string value = c.Options.Length > 0 ? c.Options[Math.Clamp(c.Index, 0, c.Options.Length - 1)] : "-";
                int right = (int)(r.X + r.Width - 12);
                int vw = MeasureText(value, TextSize);
                int valueX = right - 20 - vw;
                Color arrow = isSelected ? Accent : Dim;
                DrawText("<", valueX - 22, textY, TextSize, c.Index > 0 ? arrow : Border);
                DrawText(value, valueX, textY, TextSize, TextColor);
                DrawText(">", right - MeasureText(">", TextSize), textY, TextSize, c.Index < c.Options.Length - 1 ? arrow : Border);
                break;
            }
        }
    }
}
