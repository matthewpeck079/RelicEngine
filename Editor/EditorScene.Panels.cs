using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>The 2D parts of the editor: toolbar, Add palette, outliner, inspector, status bar, view overlay.</summary>
public sealed partial class EditorScene
{
    float paletteScroll, outlinerScroll, inspectorScroll;
    string outlinerFilter = "";

    protected override void DrawHud()
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        DrawViewportOverlay();
        DrawTopBar(w);
        DrawLeftPanel(h);
        DrawRightPanel(w, h);
        DrawStatusBar(w, h);
        if (dialog != Dialog.None) DrawDialog(w, h);
        Ui.EndFrame();
    }

    // ================================================================ toolbar

    void DrawTopBar(int w)
    {
        var bar = new Rectangle(0, 0, w, TopH);
        Ui.Block(bar);
        DrawRectangleGradientV(0, 0, w, TopH, Theme.Hex(0x15171C), Theme.Chrome);
        DrawRectangle(0, TopH - 1, w, 1, Theme.Hex(0x000000));

        // Logo: an amber tile with a carved diamond
        var logo = new Rectangle(14, 13, 26, 26);
        Ui.RoundFill(logo, Theme.Accent, 6f);
        Vector2 c = new(logo.X + 13, logo.Y + 13);
        DrawTriangle(c + new Vector2(0, -7), c + new Vector2(-7, 0), c + new Vector2(7, 0), Theme.AccentInk);
        DrawTriangle(c + new Vector2(-7, 0), c + new Vector2(0, 7), c + new Vector2(7, 0), Theme.AccentInk);
        DrawTriangle(c + new Vector2(0, -3), c + new Vector2(-3, 0), c + new Vector2(3, 0), Theme.Accent);
        DrawTriangle(c + new Vector2(-3, 0), c + new Vector2(0, 3), c + new Vector2(3, 0), Theme.Accent);
        Ui.Text("Relic", 50, 10, 17, Theme.Text, bold: true);
        Ui.Caps("Level editor", 50, 31, Theme.TextDim, 10);

        float x = 176;
        const float bh = 34, by = 9;
        // A group of buttons sitting in one rounded tray.
        void Group(float width) => Ui.RoundFill(new Rectangle(x - 3, by - 3, width + 6, bh + 6), Theme.Hex(0xFFFFFF, 8), 8f);
        Rectangle Btn(float width) { var r = new Rectangle(x, by, width, bh); x += width + 2; return r; }

        Group(78 + 80 + 76 + 36 + 6);
        if (Ui.IconButton(Btn(78), Icon.New, "New", Ui.Style.Ghost, "Start a new level")) OpenDialog(Dialog.New, "my_level");
        if (Ui.IconButton(Btn(80), Icon.Open, "Open", Ui.Style.Ghost, "Open a level")) OpenDialog(Dialog.Open, "");
        if (Ui.IconButton(Btn(76), Icon.Save, "Save", Ui.Style.Ghost, "Save (Ctrl+S): into the game's levels and the project")) Save();
        if (Ui.IconButton(Btn(36), Icon.SaveAs, "", Ui.Style.Ghost, "Save as: save under a new file name"))
            OpenDialog(Dialog.SaveAs, EditorSession.FileName.Length > 0 ? EditorSession.FileName : Slug(L.Name) + ".json");
        x += 14;
        Group(36 + 36 + 2);
        if (Ui.IconButton(Btn(36), Icon.Undo, "", Ui.Style.Ghost, "Undo (Ctrl+Z)", EditorSession.Undo.Count > 0)) UndoStep(false);
        if (Ui.IconButton(Btn(36), Icon.Redo, "", Ui.Style.Ghost, "Redo (Ctrl+Y)", EditorSession.Redo.Count > 0)) UndoStep(true);
        x += 14;
        var snap = Btn(118);
        Ui.Dropdown("snap", snap, EditorSession.Snap ? Ui.Format(EditorSession.SnapStep) : "off",
            new[] { "off", "0.1", "0.25", "0.5", "1", "2" }, ch =>
            {
                if (ch == "off") EditorSession.Snap = false;
                else { EditorSession.Snap = true; Ui.TryParse(ch, out EditorSession.SnapStep); }
            }, "Moving and resizing jump in steps this size", ch => ch == "off" ? "       Snap off" : $"       Snap {ch} m");
        Ui.DrawIcon(Icon.Snap, snap.X + 16, snap.Y + bh / 2, 14, Theme.TextDim);
        x += 12;
        Group(84 + 84 + 2);
        if (Ui.IconButton(Btn(84), Icon.Game, "Game", Ui.Style.Ghost, "The whole game: its name, first level and the order of the levels")) OpenGameDialog();
        if (Ui.IconButton(Btn(84), Icon.Check, "Check", Ui.Style.Ghost, "Look for problems in this level")) OpenCheckDialog();

        float px = w - 12;
        Rectangle Right(float width) { px -= width; var r = new Rectangle(px, by, width, bh); px -= 8; return r; }
        if (Ui.IconButton(Right(36), Icon.Help, "", Ui.Style.Ghost, "How to use the editor")) dialog = Dialog.Help;
        if (Ui.IconButton(Right(138), Icon.Here, "Play from here", Ui.Style.Normal, "Test play from the spot in the middle of the view (Shift+F5). F4 comes back")) Play(true);
        if (Ui.IconButton(Right(96), Icon.Play, "Play", Ui.Style.Accent, "Test play from the player start (F5). F4 comes back here")) Play(false);

        // The level's name and file, in the middle
        float midStart = x + 16, midEnd = px - 16;
        if (midEnd - midStart > 120)
        {
            string name = Ui.Fit(L.Name.Length > 0 ? L.Name : "Untitled level", midEnd - midStart, 16);
            string file = EditorSession.FileName.Length > 0 ? EditorSession.FileName : "not saved yet";
            float nw = Ui.Measure(name, 16, true), fw = Ui.Measure(file, 12) + (EditorSession.Dirty ? 16 : 0);
            float cx = midStart + (midEnd - midStart) / 2;
            Ui.Text(name, cx - nw / 2, 8, 16, Theme.Text, bold: true);
            float fx = cx - fw / 2;
            if (EditorSession.Dirty)
            {
                DrawCircle((int)fx + 4, 36, 3.5f, Theme.Accent);
                fx += 14;
            }
            Ui.Text(file, fx, 28, 12, EditorSession.Dirty ? Theme.Accent : Theme.TextDim);
            if (EditorSession.Dirty && Ui.Hover(new Rectangle(cx - fw / 2, 26, fw, 18))) Ui.Hint = "Not saved yet: Ctrl+S saves";
        }
    }

    // ================================================================ left: tools, palette, outliner

    static readonly int[] TabIcons = { Icon.Build, Icon.Models, Icon.Nature, Icon.Decor, Icon.Story, Icon.Kits };

    void DrawLeftPanel(int h)
    {
        var panel = new Rectangle(0, TopH, LeftW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawRectangle(LeftW - 1, TopH, 1, h - TopH - StatusH, Theme.Hex(0x000000));

        // Tools: one segmented control
        float y = panel.Y + 12;
        var tray = new Rectangle(10, y, LeftW - 21, 36);
        Ui.RoundFill(tray, Theme.Field, 8f);
        Ui.RoundLine(tray, Theme.Border, 8f);
        float tw = (tray.Width - 6) / 3;
        ToolButton(new Rectangle(tray.X + 3, y + 3, tw, 30), Icon.Select, "Select", Tool.Select, "1 · Click to pick things, drag to move them");
        ToolButton(new Rectangle(tray.X + 3 + tw, y + 3, tw, 30), Icon.Place, "Place", Tool.Stamp, "2 · Click a picture below, then click in the world to place it");
        ToolButton(new Rectangle(tray.X + 3 + tw * 2, y + 3, tw, 30), Icon.Erase, "Erase", Tool.Erase, "3 · Click things to delete them");
        y += 50;

        float paletteH = MathF.Floor(panel.Height * 0.62f);
        Ui.SectionHeader(new Rectangle(0, y, LeftW - 1, 18), "Add to the level");
        y += 26;

        // Tabs: icon over label, with an underline on the open one
        float tabW = (LeftW - 20f) / Palette.Tabs.Length;
        DrawRectangle(10, (int)y + 46, LeftW - 21, 1, Theme.Border);
        for (int i = 0; i < Palette.Tabs.Length; i++)
        {
            var r = new Rectangle(10 + i * tabW, y, tabW, 46);
            bool active = EditorSession.PaletteTab == i;
            bool hover = Ui.Hover(r);
            if (hover && !active) Ui.RoundFill(new Rectangle(r.X + 2, r.Y, r.Width - 4, r.Height - 2), Theme.Hex(0xFFFFFF, 8), 6f);
            Color fg = active ? Theme.Text : hover ? Theme.Text : Theme.TextDim;
            Ui.DrawIcon(TabIcons[i], r.X + r.Width / 2, r.Y + 15, 16, active ? Theme.Accent : fg);
            float lw = Ui.Measure(Palette.Tabs[i], 12, active);
            Ui.Text(Palette.Tabs[i], r.X + (r.Width - lw) / 2, r.Y + 27, 12, fg, bold: active);
            if (active) DrawRectangleRounded(new Rectangle(r.X + 10, r.Y + 44, r.Width - 20, 3), 1f, 4, Theme.Accent);
            if (hover) Ui.Hint = $"{Palette.Tabs[i]}: things you can add";
            if (hover && Ui.Pressed && !active)
            {
                EditorSession.PaletteTab = i;
                paletteScroll = 0f;
                if (EditorSession.Tool == Tool.Stamp) SetTool(Tool.Select);
            }
        }
        y += 56;

        if (EditorSession.PaletteTab == 1)
        {
            if (Ui.Toggle(new Rectangle(14, y, LeftW - 30, 24), "Add as solid", EditorSession.AddSolid, out bool solid,
                          "On: models you add are solid (you bump into them). You can change it per thing later"))
                EditorSession.AddSolid = solid;
            y += 30;
        }

        // Picture cards
        var listRect = new Rectangle(0, y, LeftW - 1, panel.Y + paletteH - y);
        var entries = Palette.For(EditorSession.PaletteTab, L);
        const int cols = 2;
        const float gap = 8f;
        float tileW = (LeftW - 20f - gap * (cols - 1) - 6f) / cols;
        float picH = tileW * Thumbnails.Height / Thumbnails.Width;
        float tileH = picH + 28;
        int rows = (entries.Count + cols - 1) / cols;
        float content = rows * (tileH + gap) + 4;
        if (Ui.Hover(listRect)) paletteScroll = Math.Clamp(paletteScroll - Ui.Wheel * 60f, 0f, MathF.Max(0f, content - listRect.Height));
        paletteScroll = Math.Clamp(paletteScroll, 0f, MathF.Max(0f, content - listRect.Height));
        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        for (int i = 0; i < entries.Count; i++)
        {
            var r = new Rectangle(10 + (i % cols) * (tileW + gap), listRect.Y + 2 + (i / cols) * (tileH + gap) - paletteScroll, tileW, tileH);
            if (r.Y + r.Height < listRect.Y || r.Y > listRect.Y + listRect.Height) continue;
            var e = entries[i];
            bool armed = EditorSession.Tool == Tool.Stamp && EditorSession.StampTitle == e.Title;
            bool hover = Ui.Hover(r) && Ui.Hover(listRect);
            if (armed) Ui.RoundFill(new Rectangle(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6), Theme.AccentSoft, 10f);
            Ui.RoundFill(r, hover || armed ? Theme.Raised : Theme.PanelAlt, 8f);
            var pic = new Rectangle(r.X + 4, r.Y + 4, r.Width - 8, picH - 4);
            if (Thumbnails.TryGet(ThumbKey(e), out var tex)) Thumbnails.Draw(tex, pic);
            else
            {
                Ui.RoundFill(pic, Theme.Header, 6f);
                Ui.DrawIcon(TabIcons[EditorSession.PaletteTab], pic.X + pic.Width / 2, pic.Y + pic.Height / 2, 18, Theme.TextFaint);
            }
            // round off the picture's corners by painting the card colour over them
            Ui.RoundLine(new Rectangle(pic.X - 2, pic.Y - 2, pic.Width + 4, pic.Height + 4), hover || armed ? Theme.Raised : Theme.PanelAlt, 7f, 3f);
            if (e.Paint)
            {
                var badge = new Rectangle(pic.X + pic.Width - 44, pic.Y + 5, 40, 16);
                Ui.RoundFill(badge, Theme.Hex(0x000000, 150), 8f);
                Ui.Caps("paint", badge.X + 7, badge.Y + 3, Theme.Text, 9);
            }
            DrawCircle((int)r.X + 13, (int)(r.Y + r.Height - 13), 3.5f, e.Swatch);
            Ui.Text(Ui.Fit(e.Title, r.Width - 30, 13), r.X + 23, r.Y + r.Height - 21, 13, armed ? Theme.Accent : hover ? Theme.Text : Theme.Fade(Theme.Text, 0.9f), bold: armed);
            Ui.RoundLine(r, armed ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border, 8f, armed ? 2f : 1f);
            if (hover)
            {
                Ui.Hint = e.Title + ": " + e.Description + (e.Paint ? "  (click and drag to paint several)" : "");
                if (Ui.Pressed)
                {
                    EditorSession.StampTitle = e.Title;
                    SetTool(Tool.Stamp);
                    Say($"{e.Title}: click in the world to place it. Right-click or Esc when you're done", Theme.Accent);
                }
            }
        }
        EndScissorMode();
        Ui.ScrollBar(listRect, paletteScroll, content);
        if (entries.Count == 0) Ui.Text("Nothing here yet.", 14, listRect.Y + 8, 15, Theme.TextDim);

        DrawRectangle(0, (int)(panel.Y + paletteH), LeftW - 1, 1, Theme.Hex(0x000000));
        DrawOutliner(new Rectangle(0, panel.Y + paletteH + 1, LeftW - 1, panel.Height - paletteH - 1));
    }

    void ToolButton(Rectangle r, int icon, string label, Tool tool, string hint)
    {
        bool active = EditorSession.Tool == tool;
        bool enabled = tool != Tool.Stamp || EditorSession.StampTitle.Length > 0;
        bool hover = Ui.Hover(r) && enabled;
        if (Ui.Hover(r)) Ui.Hint = enabled ? hint : "Place: pick something in the pictures below first";
        if (active)
        {
            Ui.RoundFill(new Rectangle(r.X, r.Y + 1, r.Width, r.Height), Theme.Hex(0x000000, 90), 6f);
            Ui.RoundFill(r, Theme.Raised, 6f);
            Ui.RoundLine(r, Theme.BorderLight, 6f);
        }
        else if (hover) Ui.RoundFill(r, Theme.Hex(0xFFFFFF, 8), 6f);
        Color fg = active ? Theme.Text : enabled ? (hover ? Theme.Text : Theme.TextDim) : Theme.TextFaint;
        float lw = Ui.Measure(label, 13, true);
        float sx = r.X + (r.Width - lw - 22) / 2;
        Ui.DrawIcon(icon, sx + 7, r.Y + r.Height / 2, 14, active ? (tool == Tool.Erase ? Theme.Danger : Theme.Accent) : fg);
        Ui.Text(label, sx + 22, r.Y + (r.Height - 13) / 2 - 1, 13, fg, bold: true);
        if (hover && Ui.Pressed) SetTool(tool);
    }

    readonly HashSet<string> openGroups = new();
    readonly HashSet<string> seenGroups = new();

    /// <summary>"Invisible wall  ·  hull" is in the group "Invisible wall"; "Treasure 2" in "Treasure".</summary>
    static string GroupOf(string name)
    {
        int k = name.IndexOf('·');
        string g = (k > 0 ? name[..k] : name).Trim();
        int sp = g.LastIndexOf(' ');
        if (sp > 0 && g[(sp + 1)..].All(char.IsDigit)) g = g[..sp];
        return g;
    }

    /// <summary>The part of a name after its group ("hull"), or the whole name.</summary>
    static string DetailOf(string name)
    {
        int k = name.IndexOf('·');
        return k > 0 ? name[(k + 1)..].Trim() : name;
    }

    void DrawOutliner(Rectangle area)
    {
        float y = area.Y + 10;
        var items = LevelItems.All(L).ToList();
        Ui.SectionHeader(new Rectangle(area.X, y, area.Width - 54, 18), "In this level");
        string count = items.Count.ToString();
        float cw = Ui.Measure(count, 12, true) + 14;
        var pill = new Rectangle(area.X + area.Width - cw - 12, y, cw, 18);
        Ui.RoundFill(pill, Theme.Raised, 9f);
        Ui.Text(count, pill.X + 7, pill.Y + 1, 12, Theme.TextDim, bold: true);
        y += 26;

        var search = new Rectangle(10, y, area.Width - 20, 30);
        if (Ui.TextField("outliner-filter", search, outlinerFilter, out string f, "Type to find things by name", "      Search…"))
            outlinerFilter = f;
        if (Ui.Focus != "outliner-filter" && outlinerFilter.Length == 0) Ui.DrawIcon(Icon.Search, search.X + 15, search.Y + 15, 13, Theme.TextFaint);
        y += 38;

        // Rows: a heading per kind (click to open or close it), then the things in it.
        var rows = new List<(bool Heading, string Group, int Count, Sel Item)>();
        var named = items.Select(s => (Sel: s, Name: LevelItems.Name(L, s))).ToList();
        if (outlinerFilter.Length > 0)
        {
            foreach (var (s, n) in named)
                if (n.Contains(outlinerFilter, StringComparison.OrdinalIgnoreCase)) rows.Add((false, "", 0, s));
        }
        else
        {
            var selectedGroups = EditorSession.Selection.Where(s => LevelItems.Exists(L, s)).Select(s => GroupOf(LevelItems.Name(L, s))).ToHashSet();
            foreach (var group in named.GroupBy(t => GroupOf(t.Name)))
            {
                var list = group.ToList();
                if (seenGroups.Add(group.Key) && list.Count <= 4) openGroups.Add(group.Key);
                if (list.Count == 1) { rows.Add((false, "", 0, list[0].Sel)); continue; }
                rows.Add((true, group.Key, list.Count, list[0].Sel));
                if (openGroups.Contains(group.Key) || selectedGroups.Contains(group.Key))
                    foreach (var (s, _) in list) rows.Add((false, group.Key, 0, s));
            }
        }

        var listRect = new Rectangle(area.X, y, area.Width, area.Y + area.Height - y - 6);
        const float rowH = 26;
        float content = rows.Count * rowH;
        if (Ui.Hover(listRect)) outlinerScroll = Math.Clamp(outlinerScroll - Ui.Wheel * 52f, 0f, MathF.Max(0f, content - listRect.Height));
        outlinerScroll = Math.Clamp(outlinerScroll, 0f, MathF.Max(0f, content - listRect.Height));

        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        int first = Math.Max(0, (int)(outlinerScroll / rowH));
        int last = Math.Min(rows.Count, first + (int)(listRect.Height / rowH) + 2);
        bool shift = IsKeyDown(KeyboardKey.LeftShift);
        for (int i = first; i < last; i++)
        {
            var row = rows[i];
            var r = new Rectangle(area.X + 8, listRect.Y + i * rowH - outlinerScroll, area.Width - 22, rowH - 2);
            bool hover = Ui.Hover(r) && Ui.Hover(listRect);
            if (row.Heading)
            {
                bool open = openGroups.Contains(row.Group);
                if (hover) Ui.RoundFill(r, Theme.Hex(0xFFFFFF, 8), 5f);
                Ui.DrawIcon(open ? Icon.ChevronDown : Icon.ChevronRight, r.X + 11, r.Y + rowH / 2 - 1, 9, Theme.TextDim);
                DrawCircle((int)r.X + 27, (int)(r.Y + rowH / 2 - 1), 4, LevelItems.KindColor(L, row.Item));
                Ui.Text(Ui.Fit(row.Group, r.Width - 80, 14), r.X + 38, r.Y + 4, 14, Theme.Text, bold: true);
                string n = row.Count.ToString();
                float nw = Ui.Measure(n, 12) + 12;
                var np = new Rectangle(r.X + r.Width - nw - 4, r.Y + 4, nw, 17);
                Ui.RoundFill(np, Theme.PanelAlt, 8f);
                Ui.Text(n, np.X + 6, np.Y + 1, 12, Theme.TextDim);
                if (hover) Ui.Hint = (open ? "Hide" : "Show") + $" the {row.Count} {row.Group.ToLowerInvariant()} things. Shift-click selects them all";
                if (hover && Ui.Pressed)
                {
                    if (shift)
                    {
                        var all = named.Where(t => GroupOf(t.Name) == row.Group).Select(t => t.Sel).ToList();
                        EditorSession.Selection.Clear();
                        EditorSession.Selection.AddRange(all);
                    }
                    else if (!openGroups.Remove(row.Group)) openGroups.Add(row.Group);
                }
                continue;
            }

            var s = row.Item;
            bool selected = EditorSession.Selection.Contains(s);
            bool child = row.Group.Length > 0;
            if (selected)
            {
                Ui.RoundFill(r, Theme.Selection, 5f);
                DrawRectangleRounded(new Rectangle(r.X, r.Y + 5, 3, r.Height - 10), 1f, 4, Theme.Accent);
            }
            else if (hover) Ui.RoundFill(r, Theme.Hex(0xFFFFFF, 8), 5f);
            string name = LevelItems.Name(L, s);
            string shown = child ? DetailOf(name) : name;
            float ix = r.X + (child ? 38 : 0);
            DrawCircle((int)ix + 27, (int)(r.Y + rowH / 2 - 1), child ? 2.5f : 4f, LevelItems.KindColor(L, s));
            Ui.Text(Ui.Fit(shown, r.Width - (ix - r.X) - 46, 14), ix + 38, r.Y + 4, 14,
                    selected ? Theme.SelectionText : child ? Theme.Fade(Theme.Text, 0.85f) : Theme.Text, bold: !child);
            if (hover && Ui.Pressed)
            {
                double now = GetTime();
                if (shift) { if (!EditorSession.Selection.Remove(s)) EditorSession.Selection.Add(s); }
                else EditorSession.Selected = s;
                if (lastClicked == s && now - lastClickTime < 0.35) FocusSelection();
                lastClicked = s;
                lastClickTime = now;
                if (EditorSession.Tool != Tool.Select) SetTool(Tool.Select);
            }
        }
        EndScissorMode();
        Ui.ScrollBar(listRect, outlinerScroll, content);
        if (rows.Count == 0) Ui.Text(outlinerFilter.Length > 0 ? "Nothing with that name." : "Empty. Add something from above!", 16, listRect.Y + 6, 14, Theme.TextDim);
    }

    // ================================================================ right: inspector

    void DrawRightPanel(int w, int h)
    {
        var panel = new Rectangle(w - RightW, TopH, RightW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawRectangle((int)panel.X, TopH, 1, h - TopH - StatusH, Theme.Hex(0x000000));

        float x = panel.X + 16, width = RightW - 32;
        var sel = Selection.ToList();
        Sel? main = sel.Count > 0 ? EditorSession.Selected : null;
        if (main is Sel m0 && !LevelItems.Exists(L, m0)) main = null;

        // Header card: what this is
        float y = panel.Y + 12;
        var card = new Rectangle(panel.X + 10, y, RightW - 20, 58);
        Ui.RoundFill(card, Theme.PanelAlt, 8f);
        Ui.RoundLine(card, Theme.Border, 8f);
        var chip = new Rectangle(card.X + 10, card.Y + 10, 38, 38);
        Color kind = main is Sel kc ? LevelItems.KindColor(L, kc) : Theme.Accent;
        Ui.RoundFill(chip, Theme.Fade(kind, 0.18f), 8f);
        Ui.DrawIcon(sel.Count > 1 ? Icon.Layers : main != null ? Icon.Box : Icon.Settings, chip.X + 19, chip.Y + 19, 17, kind);
        string title, sub;
        if (sel.Count > 1) { title = $"{sel.Count} things selected"; sub = "Changes apply to all of them"; }
        else if (main is Sel ts)
        {
            string full = LevelItems.Name(L, ts);
            title = DetailOf(full);
            sub = full.Contains('·') ? GroupOf(full) : ts.Kind switch { Kind.Box => "Box", Kind.Decor => "Scenery", _ => "Story piece" };
        }
        else { title = "Level settings"; sub = EditorSession.FileName.Length > 0 ? EditorSession.FileName : "Sky, water, light and level-wide events"; }
        Ui.Text(Ui.Fit(title, card.Width - 72, 17), chip.X + 50, card.Y + 10, 17, Theme.Text, bold: true);
        Ui.Text(Ui.Fit(sub, card.Width - 72, 13), chip.X + 50, card.Y + 32, 13, Theme.TextDim);
        y += 70;

        if (sel.Count > 0)
        {
            // Actions: one tray of icon buttons
            var tray = new Rectangle(panel.X + 10, y, RightW - 20, 54);
            Ui.RoundFill(tray, Theme.Field, 8f);
            float bw = (tray.Width - 8) / 5;
            ActionButton(new Rectangle(tray.X + 4, y + 4, bw, 46), Icon.Copy, "Copy", "Make a copy right next to it (Ctrl+D). Ctrl+C / Ctrl+V copy and paste", true, DuplicateSelection);
            ActionButton(new Rectangle(tray.X + 4 + bw, y + 4, bw, 46), Icon.Turn, "Turn", "A quarter turn (R)", true, TurnSelection);
            ActionButton(new Rectangle(tray.X + 4 + bw * 2, y + 4, bw, 46), Icon.Drop, "Drop", "Drop it onto whatever is below it", true, DropSelection);
            ActionButton(new Rectangle(tray.X + 4 + bw * 3, y + 4, bw, 46), Icon.Focus, "Focus", "Fly the camera to it (F, or double-click)", true, FocusSelection);
            ActionButton(new Rectangle(tray.X + 4 + bw * 4, y + 4, bw, 46), Icon.Delete, "Delete", "Delete (Delete key)", sel.Any(LevelItems.CanDelete), DeleteSelection, danger: true);
            y += 64;

            // Quick switches for the properties every thing has
            var things = sel.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
            if (things.Count > 0)
            {
                float cw = (width - 12) / 3;
                x -= 6; width += 12;
                QuickSwitch(new Rectangle(x, y, cw, 34), "Solid", things.All(t => t.Solid), v => SetOnSelection(t => t.Solid = v),
                            "Bump into it and stand on it. Off: walk through it");
                QuickSwitch(new Rectangle(x + cw + 6, y, cw, 34), "Climbable", things.All(t => t.Climbable && t.Solid), v => SetOnSelection(t =>
                {
                    t.Climbable = v;
                    if (v) t.Solid = true;
                }), "The player can grab its top edge and climb up");
                var boxes = sel.Where(s => s.Kind == Kind.Box).Select(s => L.Boxes[s.Index]).ToList();
                QuickSwitch(new Rectangle(x + (cw + 6) * 2, y, cw, 34), "Invisible", boxes.Count > 0 && boxes.All(b => b.Hidden), v => SetOnSelection(t =>
                {
                    if (t is BoxData b) b.Hidden = v;
                }), "Can't be seen (invisible wall, or an event zone if it isn't solid)", boxes.Count > 0);
                x += 6; width -= 12;
                y += 46;
            }
        }

        DrawRectangle((int)panel.X + 10, (int)y - 4, RightW - 20, 1, Theme.Border);
        y += 6;
        var body = new Rectangle(panel.X, y, RightW, panel.Y + panel.Height - y);
        if (Ui.Hover(body) && !Ui.PopupOpen) inspectorScroll = MathF.Max(0f, inspectorScroll - Ui.Wheel * 50f);
        BeginScissorMode((int)body.X, (int)body.Y, (int)body.Width, (int)body.Height);
        float cy = y - inspectorScroll;
        float start = cy;

        if (sel.Count > 1)
        {
            Ui.Text("The switches above change all of them.", x, cy, 14, Theme.TextDim);
            cy += 22;
            Ui.Text("Drag any of them to move them together.", x, cy, 14, Theme.TextDim);
            cy += 22;
            Ui.Text("Shift-click or drag a box to add more.", x, cy, 14, Theme.TextDim);
            cy += 30;
            if (main is Sel ms && LevelItems.Target(L, ms) is { } mainTarget)
            {
                Ui.Text("Last picked: " + LevelItems.Name(L, ms), x, cy, 13, Theme.TextFaint, bold: true);
                cy += 22;
                inspector.Draw(mainTarget, $"{ms.Kind}{ms.Index}", x, ref cy, width);
            }
        }
        else if (main is Sel ss)
        {
            switch (ss.Kind)
            {
                case Kind.Spawn:
                    inspector.Draw(L, "level", x, ref cy, width, p => p.Name is "PlayerSpawn" or "PlayerSpawnYawDegrees");
                    break;
                case Kind.Glint:
                case Kind.Treasure:
                case Kind.Ammo:
                {
                    var list = ss.Kind switch { Kind.Glint => L.Glints, Kind.Treasure => L.Treasures, _ => L.AmmoPickups };
                    PointRow(ss.Kind.ToString(), x, ref cy, width, list, ss.Index);
                    string note = ss.Kind switch
                    {
                        Kind.Glint => "Put it right on the floor. Walk up to it and press E.",
                        Kind.Ammo => $"Walking over it gives every weapon {GameSettings.AmmoPickupAmount} rounds.",
                        _ => "A treasure pickup.",
                    };
                    Ui.Text(note, x, cy + 4, 13, Theme.TextDim);
                    cy += 26;
                    break;
                }
                default:
                    if (LevelItems.Target(L, ss) is { } target) inspector.Draw(target, $"{ss.Kind}{ss.Index}", x, ref cy, width);
                    if (ss.Kind is Kind.Lane && L.EnemyWaves != null)
                    {
                        cy += 8;
                        Ui.Text("All enemy boats", x, cy, 13, Theme.TextDim, bold: true);
                        cy += 22;
                        inspector.Draw(L.EnemyWaves, "waves", x, ref cy, width, p => p.Name != "Lanes");
                    }
                    break;
            }
        }
        else
        {
            // Little stat tiles
            (string Label, int Value)[] stats =
            {
                ("Boxes", L.Boxes.Count), ("Scenery", L.Decor.Count), ("Enemies", L.Guards.Count), ("Treasure", L.Glints.Count + L.Treasures.Count),
            };
            float sw = (width - 18) / 4;
            for (int i = 0; i < stats.Length; i++)
            {
                var t = new Rectangle(x + i * (sw + 6), cy, sw, 46);
                Ui.RoundFill(t, Theme.PanelAlt, 6f);
                string v = stats[i].Value.ToString();
                Ui.Text(v, t.X + (t.Width - Ui.Measure(v, 17, true)) / 2, t.Y + 5, 17, Theme.Text, bold: true);
                Ui.Caps(stats[i].Label, t.X + (t.Width - Ui.MeasureCaps(stats[i].Label, 9)) / 2, t.Y + 29, Theme.TextDim, 9);
            }
            cy += 58;

            // The look of the whole level in one click
            Ui.Text("Look", x, cy + 7, 14, Theme.TextDim);
            string current = Looks.FirstOrDefault(lk => lk.Horizon == L.SkyColor && lk.Top == L.SkyTopColor && L.Lighting?.SunColor == lk.Sun)?.Name ?? "Custom";
            var lookRect = new Rectangle(x + 132, cy, width - 132, 32);
            Ui.Dropdown("level-look", lookRect, current, Looks.Select(lk => lk.Name).ToArray(), name =>
            {
                if (Looks.FirstOrDefault(lk => lk.Name == name) is LevelLook look)
                {
                    Change(() => look.ApplyTo(L));
                    Say($"Look: {look.Name}. Change any color below to tweak it", Theme.Good);
                }
            }, "Sky, sunlight, fog and water colors for the whole level in one click",
            n => Looks.FirstOrDefault(lk => lk.Name == n) is LevelLook lk ? $"{lk.Name}  —  {lk.Description}" : n);
            cy += 44;
            inspector.Draw(L, "level", x, ref cy, width,
                p => p.Name is not ("Boxes" or "Decor" or "Treasures" or "Glints" or "Targets" or "Guards" or "AmmoPickups"
                                   or "PlayerSpawn" or "PlayerSpawnYawDegrees"));
        }

        float contentH = cy - start;
        inspectorScroll = Math.Clamp(inspectorScroll, 0f, MathF.Max(0f, contentH - body.Height + 20));
        EndScissorMode();
        Ui.ScrollBar(new Rectangle(body.X, body.Y, body.Width - 2, body.Height), inspectorScroll, contentH + 20);
    }

    /// <summary>An icon with a small label under it (the action tray).</summary>
    static void ActionButton(Rectangle r, int icon, string label, string hint, bool enabled, Action act, bool danger = false)
    {
        bool hover = enabled && Ui.Hover(r);
        if (Ui.Hover(r)) Ui.Hint = hint;
        if (hover) Ui.RoundFill(r, danger ? Theme.Hex(0x4A2224) : Theme.ButtonHover, 6f);
        Color fg = !enabled ? Theme.TextFaint : danger ? Theme.Danger : hover ? Theme.Text : Theme.Fade(Theme.Text, 0.85f);
        Ui.DrawIcon(icon, r.X + r.Width / 2, r.Y + 16, 16, fg);
        float lw = Ui.Measure(label, 12);
        Ui.Text(label, r.X + (r.Width - lw) / 2, r.Y + 28, 12, danger && enabled ? Theme.Danger : hover ? Theme.Text : Theme.TextDim);
        if (hover && Ui.Pressed) act();
    }

    void QuickSwitch(Rectangle r, string label, bool on, Action<bool> set, string hint, bool enabled = true)
    {
        bool hover = enabled && Ui.Hover(r);
        if (Ui.Hover(r)) Ui.Hint = hint;
        Ui.RoundFill(r, on ? Theme.AccentSoft : hover ? Theme.ButtonHover : Theme.Button, 7f);
        Ui.RoundLine(r, on ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border, 7f);
        var box = new Rectangle(r.X + 10, r.Y + (r.Height - 16) / 2, 16, 16);
        if (on)
        {
            Ui.RoundFill(box, Theme.Accent, 4f);
            Ui.DrawIcon(Icon.Tick, box.X + 8, box.Y + 8, 11, Theme.AccentInk);
        }
        else Ui.RoundLine(box, enabled ? Theme.TextDim : Theme.TextFaint, 4f, 1.5f);
        Ui.Text(label, r.X + 33, r.Y + (r.Height - 14) / 2 - 1, 14, on ? Theme.Accent : enabled ? Theme.Text : Theme.TextFaint, bold: true);
        if (hover && Ui.Pressed) set(!on);
    }

    void PointRow(string id, float x, ref float y, float w, List<float[]> list, int index)
    {
        Ui.Text("Position", x, y + 6, 15, Theme.TextDim);
        var arr = list[index].Length >= 3 ? list[index] : new float[3];
        string[] names = { "x", "y", "z" };
        Color[] colors = { Theme.AxisX, Theme.AxisY, Theme.AxisZ };
        float cw = (w - 132 - 8) / 3;
        for (int k = 0; k < 3; k++)
        {
            int kk = k;
            var cell = new Rectangle(x + 132 + k * (cw + 4), y + 2, cw, 26);
            if (Ui.Number($"{id}{index}.{k}", cell, arr[k], EditorSession.Snap ? EditorSession.SnapStep : 0.1f, out float v, names[k].ToUpperInvariant(), colors[k]))
                Edit($"{id}{index}.{k}", () =>
                {
                    var copy = (float[])arr.Clone();
                    copy[kk] = v;
                    list[index] = copy;
                });
        }
        y += 34;
    }

    // ================================================================ status bar and view overlay

    void DrawStatusBar(int w, int h)
    {
        var bar = new Rectangle(0, h - StatusH, w, StatusH);
        Ui.Block(bar);
        Ui.Fill(bar, Theme.Chrome);
        DrawRectangle(0, h - StatusH, w, 1, Theme.Hex(0x000000));
        float ty = h - StatusH + (StatusH - 13) / 2 - 1;

        if (statusTimer > 0f || Ui.Hint.Length > 0)
        {
            string text = statusTimer > 0f ? status : Ui.Hint;
            Color color = statusTimer > 0f ? statusColor : Theme.Text;
            Ui.DrawIcon(statusTimer > 0f ? Icon.Info : Icon.Help, 20, h - StatusH / 2f, 12, statusTimer > 0f ? statusColor : Theme.TextDim);
            Ui.Text(Ui.Fit(text, w - 360, 13), 34, ty, 13, color);
        }
        else
        {
            // Key hints drawn as key caps: "Key: what it does"
            string[] hints = EditorSession.Tool switch
            {
                Tool.Stamp => new[] { "Click: place", "Right-click: stop placing", "Right-drag: look", "WASD: fly" },
                Tool.Erase => new[] { "Click: delete", "Drag: delete several", "Esc: stop erasing" },
                _ => new[] { "Right-drag: look", "WASD: fly", "Click: select", "Shift: add", "Drag: move", "R: turn", "Ctrl+D: copy", "Del: delete", "F5: play" },
            };
            float hx = 12;
            foreach (string hint in hints)
            {
                int k = hint.IndexOf(':');
                string key = hint[..k], what = hint[(k + 1)..].Trim();
                float kw = Ui.Measure(key, 11, true) + 12;
                float ww = Ui.Measure(what, 12);
                if (hx + kw + ww + 20 > w - 330) break;
                var cap = new Rectangle(hx, h - StatusH + 6, kw, StatusH - 12);
                Ui.RoundFill(new Rectangle(cap.X, cap.Y + 1, cap.Width, cap.Height), Theme.Hex(0x000000), 4f);
                Ui.RoundFill(cap, Theme.Raised, 4f);
                Ui.Text(key, cap.X + 6, cap.Y + 2, 11, Theme.Text, bold: true);
                Ui.Text(what, cap.X + kw + 6, ty + 1, 12, Theme.TextDim);
                hx += kw + ww + 20;
            }
        }

        string right = $"{GetFPS()} fps     {(EditorSession.Snap ? "snap " + Ui.Format(EditorSession.SnapStep) + " m" : "no snap")}     fly {flySpeed:0} m/s";
        float rw = Ui.Measure(right, 12);
        Ui.Text(right, w - rw - 14, ty + 1, 12, Theme.TextFaint);
    }

    void DrawViewportOverlay()
    {
        var vp = Viewport;
        // A soft inner shadow round the edge of the view
        for (int i = 0; i < 6; i++)
            DrawRectangleLinesEx(new Rectangle(vp.X + i, vp.Y + i, vp.Width - i * 2, vp.Height - i * 2), 1f, Theme.Hex(0x000000, (byte)(60 - i * 10)));

        // View switches in the top-left corner of the view
        float x = vp.X + 12, y = vp.Y + 12;
        var tray = new Rectangle(x, y, 236, 32);
        Ui.Block(tray);
        Ui.RoundFill(tray, Theme.Hex(0x101216, 215), 8f);
        Ui.RoundLine(tray, Theme.Hex(0xFFFFFF, 18), 8f);
        if (OverlayToggle(new Rectangle(x + 3, y + 3, 82, 26), Icon.Grid, "Grid", EditorSession.ShowGrid, "Show the ground grid (G)")) EditorSession.ShowGrid = !EditorSession.ShowGrid;
        if (OverlayToggle(new Rectangle(x + 87, y + 3, 146, 26), EditorSession.ShowCollision ? Icon.Eye : Icon.Hidden, "Invisible things", EditorSession.ShowCollision,
                          "Show invisible walls and event zones as outlines"))
            EditorSession.ShowCollision = !EditorSession.ShowCollision;

        // Tool badge in the top-right corner of the view
        if (EditorSession.Tool != Tool.Select)
        {
            bool erase = EditorSession.Tool == Tool.Erase;
            string badge = erase ? "Erasing: click things to delete them" : "Placing " + EditorSession.StampTitle;
            float bw = Ui.Measure(badge, 13, true) + 64;
            var br = new Rectangle(vp.X + vp.Width - bw - 12, vp.Y + 12, bw, 32);
            Ui.Shadow(br, 8f, 8);
            Ui.RoundFill(br, Theme.Hex(0x101216, 230), 8f);
            Ui.RoundLine(br, erase ? Theme.Danger : Theme.Accent, 8f);
            Ui.DrawIcon(erase ? Icon.Erase : Icon.Place, br.X + 18, br.Y + 16, 14, erase ? Theme.Danger : Theme.Accent);
            Ui.Text(badge, br.X + 34, br.Y + 8, 13, Theme.Text, bold: true);
            var esc = new Rectangle(br.X + br.Width - 30, br.Y + 8, 22, 16);
            Ui.RoundFill(esc, Theme.Raised, 3f);
            Ui.Text("Esc", esc.X + 2, esc.Y + 1, 10, Theme.TextDim, bold: true);
        }

        // Name of what's under the mouse
        if (hovered is Sel hv && LevelItems.Exists(L, hv) && drag is Drag.None or Drag.Pending && !Ui.MouseOverUi && !looking
            && EditorSession.Tool != Tool.Stamp)
        {
            bool erase = EditorSession.Tool == Tool.Erase;
            string name = (erase ? "Delete " : "") + LevelItems.Name(L, hv);
            float tw = Ui.Measure(name, 13) + 30;
            var tip = new Rectangle(Ui.Mouse.X + 18, Ui.Mouse.Y + 14, tw, 26);
            Ui.Shadow(tip, 6f, 6);
            Ui.RoundFill(tip, Theme.Hex(0x101216, 235), 6f);
            DrawCircle((int)tip.X + 12, (int)tip.Y + 13, 4, erase ? Theme.Danger : LevelItems.KindColor(L, hv));
            Ui.Text(name, tip.X + 22, tip.Y + 5, 13, erase ? Theme.Danger : Theme.Text);
        }

        // Box selection
        if (drag == Drag.Box)
        {
            var r = BoxRect();
            DrawRectangleRec(r, Theme.Fade(Theme.Accent, 0.10f));
            DrawRectangleLinesEx(r, 1f, Theme.Accent);
        }

        // Axis gizmo in the bottom-left of the view
        Vector2 o = new(vp.X + 50, vp.Y + vp.Height - 50);
        Vector3 f = Vector3.Normalize(cam.Target - cam.Position);
        Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, f);
        DrawCircle((int)o.X, (int)o.Y, 38, Theme.Hex(0x101216, 190));
        DrawCircleLines((int)o.X, (int)o.Y, 38, Theme.Hex(0xFFFFFF, 18));
        var axes = new[] { (Vector3.UnitX, Theme.AxisX, "X"), (Vector3.UnitY, Theme.AxisY, "Y"), (Vector3.UnitZ, Theme.AxisZ, "Z") }
            .OrderBy(a => Vector3.Dot(a.Item1, f)).Reverse();   // far ones first
        foreach (var (axis, color, label) in axes)
        {
            Vector2 d = new(Vector3.Dot(axis, right), -Vector3.Dot(axis, up));
            Vector2 end = o + d * 26f;
            DrawLineEx(o, end, 2f, color);
            DrawCircle((int)end.X, (int)end.Y, 8, color);
            Ui.Text(label, end.X - 4, end.Y - 8, 12, Theme.Hex(0x101010), bold: true);
            Vector2 back = o - d * 22f;
            DrawCircle((int)back.X, (int)back.Y, 4, Theme.Fade(color, 0.45f));
        }

        if (drag == Drag.Move || drag == Drag.Handle)
        {
            string text = $"{(dragVertical ? "Up / down" : "Moving")}    {Ui.Format(dragApplied.X)}, {Ui.Format(dragApplied.Y)}, {Ui.Format(dragApplied.Z)}";
            float tw = Ui.Measure(text, 14) + 24;
            var r = new Rectangle(vp.X + (vp.Width - tw) / 2, vp.Y + 12, tw, 30);
            Ui.Shadow(r, 8f, 8);
            Ui.RoundFill(r, Theme.Hex(0x101216, 230), 8f);
            Ui.RoundLine(r, Theme.Accent, 8f);
            Ui.Text(text, r.X + 12, r.Y + 6, 14, Theme.Accent);
        }
    }

    static bool OverlayToggle(Rectangle r, int icon, string label, bool on, string hint)
    {
        bool hover = Ui.Hover(r);
        if (hover) Ui.Hint = hint;
        if (on) Ui.RoundFill(r, Theme.AccentSoft, 6f);
        else if (hover) Ui.RoundFill(r, Theme.Hex(0xFFFFFF, 12), 6f);
        float tw = Ui.Measure(label, 13, true);
        float sx = r.X + (r.Width - tw - 22) / 2;
        Ui.DrawIcon(icon, sx + 7, r.Y + r.Height / 2, 13, on ? Theme.Accent : Theme.TextDim);
        Ui.Text(label, sx + 22, r.Y + (r.Height - 13) / 2 - 1, 13, on ? Theme.Accent : hover ? Theme.Text : Theme.TextDim, bold: true);
        return hover && Ui.Pressed;
    }
}
