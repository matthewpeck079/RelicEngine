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
        Ui.Fill(bar, Theme.Panel);
        DrawLine(0, TopH - 1, w, TopH - 1, Theme.Border);

        DrawRectangle(14, 13, 18, 18, Theme.Accent);
        DrawRectangle(19, 18, 8, 8, Theme.Panel);
        Ui.Text("RELIC", 40, 9, 17, Theme.Text, bold: true);
        Ui.Text("LEVEL EDITOR", 40 + Ui.Measure("RELIC", 17, true) + 8, 12, 13, Theme.TextDim, bold: true);

        float x = 220;
        Rectangle Btn(float width) { var r = new Rectangle(x, 7, width, 30); x += width + 5; return r; }
        if (Ui.Button(Btn(56), "New", hint: "Start a new level")) OpenDialog(Dialog.New, "my_level");
        if (Ui.Button(Btn(58), "Open", hint: "Open a level")) OpenDialog(Dialog.Open, "");
        if (Ui.Button(Btn(56), "Save", hint: "Save (Ctrl+S): into the game's levels and the project")) Save();
        if (Ui.Button(Btn(74), "Save as", hint: "Save under a new file name"))
            OpenDialog(Dialog.SaveAs, EditorSession.FileName.Length > 0 ? EditorSession.FileName : Slug(L.Name) + ".json");
        x += 8;
        if (Ui.Button(Btn(56), "Undo", hint: "Ctrl+Z", enabled: EditorSession.Undo.Count > 0)) UndoStep(false);
        if (Ui.Button(Btn(56), "Redo", hint: "Ctrl+Y", enabled: EditorSession.Redo.Count > 0)) UndoStep(true);
        x += 8;
        Ui.Dropdown("snap", Btn(104), EditorSession.Snap ? Ui.Format(EditorSession.SnapStep) : "off",
            new[] { "off", "0.1", "0.25", "0.5", "1", "2" }, c =>
            {
                if (c == "off") EditorSession.Snap = false;
                else { EditorSession.Snap = true; Ui.TryParse(c, out EditorSession.SnapStep); }
            }, "Moving and resizing jump in steps this size", c => c == "off" ? "Snap off" : $"Snap {c} m");
        x += 8;
        if (Ui.Button(Btn(60), "Game", hint: "The whole game: its name, first level and the order of the levels")) OpenGameDialog();
        if (Ui.Button(Btn(60), "Check", hint: "Look for problems in this level")) OpenCheckDialog();

        float px = w - 12;
        Rectangle Right(float width) { px -= width; var r = new Rectangle(px, 7, width, 30); px -= 6; return r; }
        if (Ui.Button(Right(54), "Help", hint: "How to use the editor")) dialog = Dialog.Help;
        if (Ui.Button(Right(124), "Play from here", hint: "Test play from the spot in the middle of the view (Shift+F5). F4 comes back")) Play(true);
        var play = Right(86);
        if (Ui.Button(play, "  Play", Ui.Style.Accent, "Test play from the player start (F5). F4 comes back here")) Play(false);
        DrawTriangle(new Vector2(play.X + 14, play.Y + 9), new Vector2(play.X + 14, play.Y + 21), new Vector2(play.X + 24, play.Y + 15), Theme.Hex(0x1A1308));

        string file = (EditorSession.FileName.Length > 0 ? EditorSession.FileName : "not saved yet") + (EditorSession.Dirty ? "  •" : "");
        float midStart = x + 12, midEnd = px - 12;
        if (midEnd - midStart > 100)
        {
            Ui.Text(Ui.Fit(L.Name, midEnd - midStart, 15), midStart, 6, 15, Theme.Text, bold: true);
            Ui.Text(Ui.Fit(file, midEnd - midStart, 13), midStart, 24, 13, EditorSession.Dirty ? Theme.Accent : Theme.TextDim);
        }
    }

    // ================================================================ left: tools, palette, outliner

    void DrawLeftPanel(int h)
    {
        var panel = new Rectangle(0, TopH, LeftW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawLine(LeftW - 1, TopH, LeftW - 1, h - StatusH, Theme.Border);

        float y = panel.Y + 8;
        // Tools
        float tw = (LeftW - 24f) / 3;
        ToolButton(new Rectangle(8, y, tw, 30), "Select", Tool.Select, "1 · Click to pick things, drag to move them");
        ToolButton(new Rectangle(12 + tw, y, tw, 30), "Place", Tool.Stamp, "2 · Click a picture below, then click in the world to place it");
        ToolButton(new Rectangle(16 + tw * 2, y, tw, 30), "Erase", Tool.Erase, "3 · Click things to delete them");
        y += 38;

        float paletteH = MathF.Floor(panel.Height * 0.6f);
        Ui.SectionHeader(new Rectangle(0, y, LeftW - 1, 24), "Add");
        y += 28;

        // Tabs (two rows of three)
        float tabW = (LeftW - 16f) / 3;
        for (int i = 0; i < Palette.Tabs.Length; i++)
        {
            var r = new Rectangle(8 + (i % 3) * tabW, y + (i / 3) * 28, tabW - 3, 25);
            bool active = EditorSession.PaletteTab == i;
            bool hover = Ui.Hover(r);
            Ui.RoundFill(r, active ? Theme.Accent : hover ? Theme.ButtonHover : Theme.PanelAlt, 3f);
            float lw = Ui.Measure(Palette.Tabs[i], 13, true);
            Ui.Text(Palette.Tabs[i], r.X + (r.Width - lw) / 2, r.Y + 4, 13, active ? Theme.Hex(0x1A1308) : Theme.Text, bold: true);
            if (hover && Ui.Pressed && !active)
            {
                EditorSession.PaletteTab = i;
                paletteScroll = 0f;
                if (EditorSession.Tool == Tool.Stamp) SetTool(Tool.Select);
            }
        }
        y += 60;

        if (EditorSession.PaletteTab == 1)
        {
            if (Ui.Toggle(new Rectangle(10, y, LeftW - 22, 24), "Add as solid", EditorSession.AddSolid, out bool solid,
                          "On: models you add are solid (you bump into them). You can change it per thing later"))
                EditorSession.AddSolid = solid;
            y += 28;
        }

        // Picture tiles
        var listRect = new Rectangle(0, y, LeftW - 1, panel.Y + paletteH - y);
        var entries = Palette.For(EditorSession.PaletteTab, L);
        const int cols = 2;
        float tileW = (LeftW - 8f - 10f - 6f * (cols - 1)) / cols, tileH = tileW * Thumbnails.Height / Thumbnails.Width + 24;
        int rows = (entries.Count + cols - 1) / cols;
        float content = rows * (tileH + 6);
        if (Ui.Hover(listRect)) paletteScroll = Math.Clamp(paletteScroll - Ui.Wheel * 50f, 0f, MathF.Max(0f, content - listRect.Height));
        paletteScroll = Math.Clamp(paletteScroll, 0f, MathF.Max(0f, content - listRect.Height));
        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        for (int i = 0; i < entries.Count; i++)
        {
            var r = new Rectangle(8 + (i % cols) * (tileW + 6), listRect.Y + (i / cols) * (tileH + 6) - paletteScroll, tileW, tileH);
            if (r.Y + r.Height < listRect.Y || r.Y > listRect.Y + listRect.Height) continue;
            var e = entries[i];
            bool armed = EditorSession.Tool == Tool.Stamp && EditorSession.StampTitle == e.Title;
            bool hover = Ui.Hover(r) && Ui.Hover(listRect);
            Ui.RoundFill(r, armed ? Theme.Fade(Theme.Accent, 0.25f) : hover ? Theme.ButtonHover : Theme.PanelAlt, 4f);
            DrawRectangleLinesEx(r, armed ? 2f : 1f, armed ? Theme.Accent : hover ? Theme.BorderLight : Theme.Border);
            var pic = new Rectangle(r.X + 3, r.Y + 3, r.Width - 6, r.Height - 27);
            if (Thumbnails.TryGet(ThumbKey(e), out var tex)) Thumbnails.Draw(tex, pic);
            else { Ui.Fill(pic, Theme.Header); Ui.Text("…", pic.X + pic.Width / 2 - 4, pic.Y + pic.Height / 2 - 10, 18, Theme.TextFaint); }
            DrawRectangle((int)r.X + 6, (int)(r.Y + r.Height - 17), 8, 8, e.Swatch);
            Ui.Text(Ui.Fit(e.Title, r.Width - 26, 13), r.X + 19, r.Y + r.Height - 21, 13, armed ? Theme.Accent : Theme.Text, bold: true);
            if (hover)
            {
                Ui.Hint = e.Title + ": " + e.Description + (e.Paint ? "  (click and drag to place several)" : "");
                if (Ui.Pressed)
                {
                    EditorSession.StampTitle = e.Title;
                    SetTool(Tool.Stamp);
                    Say($"{e.Title}: click in the world to place it. Right-click or Esc when you're done", Theme.Accent);
                }
            }
        }
        EndScissorMode();
        if (entries.Count == 0) Ui.Text("Nothing here yet.", 14, listRect.Y + 8, 15, Theme.TextDim);

        DrawOutliner(new Rectangle(0, panel.Y + paletteH, LeftW - 1, panel.Height - paletteH));
    }

    void ToolButton(Rectangle r, string label, Tool tool, string hint)
    {
        bool active = EditorSession.Tool == tool;
        bool enabled = tool != Tool.Stamp || EditorSession.StampTitle.Length > 0;
        bool hover = Ui.Hover(r) && enabled;
        if (Ui.Hover(r)) Ui.Hint = hint;
        Ui.RoundFill(r, active ? Theme.Accent : hover ? Theme.ButtonHover : Theme.Button, 3f);
        DrawRectangleLinesEx(r, 1f, active ? Theme.Accent : Theme.Border);
        float lw = Ui.Measure(label, 14, true);
        Ui.Text(label, r.X + (r.Width - lw) / 2, r.Y + 6, 14, active ? Theme.Hex(0x1A1308) : enabled ? Theme.Text : Theme.TextFaint, bold: true);
        if (hover && Ui.Pressed) SetTool(tool);
    }

    void DrawOutliner(Rectangle area)
    {
        float y = area.Y;
        var items = LevelItems.All(L).ToList();
        Ui.SectionHeader(new Rectangle(area.X, y, area.Width, 24), $"In this level  ({items.Count})");
        y += 28;
        if (Ui.TextField("outliner-filter", new Rectangle(8, y, area.Width - 16, 26), outlinerFilter, out string f,
                         "Type to find things by name", "Search…"))
            outlinerFilter = f;
        y += 32;

        var shown = outlinerFilter.Length == 0
            ? items
            : items.Where(s => LevelItems.Name(L, s).Contains(outlinerFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        var listRect = new Rectangle(area.X, y, area.Width, area.Y + area.Height - y - 4);
        const float rowH = 23;
        float content = shown.Count * rowH;
        if (Ui.Hover(listRect)) outlinerScroll = Math.Clamp(outlinerScroll - Ui.Wheel * 46f, 0f, MathF.Max(0f, content - listRect.Height));
        outlinerScroll = Math.Clamp(outlinerScroll, 0f, MathF.Max(0f, content - listRect.Height));

        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        int first = Math.Max(0, (int)(outlinerScroll / rowH));
        int last = Math.Min(shown.Count, first + (int)(listRect.Height / rowH) + 2);
        bool shift = IsKeyDown(KeyboardKey.LeftShift);
        for (int i = first; i < last; i++)
        {
            var s = shown[i];
            var r = new Rectangle(area.X + 4, listRect.Y + i * rowH - outlinerScroll, area.Width - 10, rowH - 1);
            bool selected = EditorSession.Selection.Contains(s);
            bool hover = Ui.Hover(r) && Ui.Hover(listRect);
            if (selected) Ui.Fill(r, Theme.Selection);
            else if (hover) Ui.Fill(r, Theme.PanelAlt);
            else if (i % 2 == 1) Ui.Fill(r, Theme.Fade(Theme.PanelAlt, 0.35f));
            DrawCircle((int)r.X + 12, (int)(r.Y + rowH / 2), 4, LevelItems.KindColor(L, s));
            Ui.Text(Ui.Fit(LevelItems.Name(L, s), r.Width - 30, 14), r.X + 24, r.Y + 3, 14, selected ? Theme.SelectionText : Theme.Text);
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
    }

    // ================================================================ right: inspector

    void DrawRightPanel(int w, int h)
    {
        var panel = new Rectangle(w - RightW, TopH, RightW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawLine((int)panel.X, TopH, (int)panel.X, h - StatusH, Theme.Border);

        float x = panel.X + 14, width = RightW - 28;
        var sel = Selection.ToList();
        Sel? main = sel.Count > 0 ? EditorSession.Selected : null;
        if (main is Sel m0 && !LevelItems.Exists(L, m0)) main = null;
        string title = sel.Count > 1 ? $"{sel.Count} things selected" : main is Sel ts ? LevelItems.Name(L, ts) : "Level settings";
        Ui.SectionHeader(new Rectangle(panel.X + 1, panel.Y, RightW - 1, 24), main != null ? "Inspector" : "Level");
        float y = panel.Y + 32;
        if (main is Sel ks && sel.Count == 1) DrawCircle((int)x + 5, (int)y + 11, 5, LevelItems.KindColor(L, ks));
        Ui.Text(Ui.Fit(title, width - 16, 18), x + (main != null && sel.Count == 1 ? 16 : 0), y, 18, Theme.Text, bold: true);
        y += 30;

        if (sel.Count > 0)
        {
            // Actions
            float bw = (width - 16) / 5;
            if (Ui.Button(new Rectangle(x, y, bw, 28), "Copy", hint: "Make a copy right next to it (Ctrl+D). Ctrl+C / Ctrl+V copy and paste")) DuplicateSelection();
            if (Ui.Button(new Rectangle(x + (bw + 4), y, bw, 28), "Turn", hint: "A quarter turn (R)")) TurnSelection();
            if (Ui.Button(new Rectangle(x + (bw + 4) * 2, y, bw, 28), "Drop", hint: "Drop it onto whatever is below it")) DropSelection();
            if (Ui.Button(new Rectangle(x + (bw + 4) * 3, y, bw, 28), "Focus", hint: "Fly the camera to it (F, or double-click)")) FocusSelection();
            if (Ui.Button(new Rectangle(x + (bw + 4) * 4, y, bw, 28), "Delete", Ui.Style.Danger, "Delete (Delete key)", sel.Any(LevelItems.CanDelete))) DeleteSelection();
            y += 36;

            // Quick switches for the properties every thing has
            var things = sel.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
            if (things.Count > 0)
            {
                float cw = (width - 8) / 3;
                QuickSwitch(new Rectangle(x, y, cw, 30), "Solid", things.All(t => t.Solid), v => SetOnSelection(t => t.Solid = v),
                            "Bump into it and stand on it. Off: walk through it");
                QuickSwitch(new Rectangle(x + cw + 4, y, cw, 30), "Climbable", things.All(t => t.Climbable && t.Solid), v => SetOnSelection(t =>
                {
                    t.Climbable = v;
                    if (v) t.Solid = true;
                }), "The player can grab its top edge and climb up");
                var boxes = sel.Where(s => s.Kind == Kind.Box).Select(s => L.Boxes[s.Index]).ToList();
                QuickSwitch(new Rectangle(x + (cw + 4) * 2, y, cw, 30), "Invisible", boxes.Count > 0 && boxes.All(b => b.Hidden), v => SetOnSelection(t =>
                {
                    if (t is BoxData b) b.Hidden = v;
                }), "Can't be seen (invisible wall, or an event zone if it isn't solid)", boxes.Count > 0);
                y += 38;
            }
        }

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
            Ui.Text($"{L.Boxes.Count} boxes  ·  {L.Decor.Count} scenery  ·  {L.Guards.Count} enemies  ·  {L.Glints.Count + L.Treasures.Count} treasure",
                    x, cy, 13, Theme.TextDim);
            cy += 24;
            inspector.Draw(L, "level", x, ref cy, width,
                p => p.Name is not ("Boxes" or "Decor" or "Treasures" or "Glints" or "Targets" or "Guards" or "AmmoPickups"
                                   or "PlayerSpawn" or "PlayerSpawnYawDegrees"));
        }

        float contentH = cy - start;
        inspectorScroll = Math.Clamp(inspectorScroll, 0f, MathF.Max(0f, contentH - body.Height + 20));
        EndScissorMode();
    }

    void QuickSwitch(Rectangle r, string label, bool on, Action<bool> set, string hint, bool enabled = true)
    {
        bool hover = enabled && Ui.Hover(r);
        if (Ui.Hover(r)) Ui.Hint = hint;
        Ui.RoundFill(r, on ? Theme.Fade(Theme.Accent, hover ? 1f : 0.9f) : hover ? Theme.ButtonHover : Theme.Button, 4f);
        DrawRectangleLinesEx(r, 1f, on ? Theme.Accent : Theme.Border);
        // a small check box
        var box = new Rectangle(r.X + 8, r.Y + (r.Height - 12) / 2, 12, 12);
        DrawRectangleLinesEx(box, 1.5f, on ? Theme.Hex(0x1A1308) : enabled ? Theme.TextDim : Theme.TextFaint);
        if (on) DrawRectangle((int)box.X + 3, (int)box.Y + 3, 6, 6, Theme.Hex(0x1A1308));
        Ui.Text(label, r.X + 26, r.Y + 7, 14, on ? Theme.Hex(0x1A1308) : enabled ? Theme.Text : Theme.TextFaint, bold: true);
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
        Ui.Fill(bar, Theme.Panel);
        DrawLine(0, h - StatusH, w, h - StatusH, Theme.Border);
        string defaultHelp = EditorSession.Tool switch
        {
            Tool.Stamp => "Click to place · Right-click or Esc: stop placing · Right-drag: look · WASD: fly",
            Tool.Erase => "Click (or drag over) things to delete them · Esc: stop erasing",
            _ => "Right-drag: look · WASD/QE: fly · Click: select (Shift: add) · Drag: move (Shift: up/down) · R: turn · Ctrl+D: copy · Del: delete · F5: play",
        };
        string left = statusTimer > 0f ? status : Ui.Hint.Length > 0 ? Ui.Hint : defaultHelp;
        Color color = statusTimer > 0f ? statusColor : Ui.Hint.Length > 0 ? Theme.Text : Theme.TextDim;
        Ui.Text(Ui.Fit(left, w - 330, 13), 12, h - StatusH + 6, 13, color);

        string right = $"{GetFPS()} fps   ·   {(EditorSession.Snap ? "snap " + Ui.Format(EditorSession.SnapStep) : "no snap")}   ·   fly {flySpeed:0} m/s";
        float rw = Ui.Measure(right, 13);
        Ui.Text(right, w - rw - 12, h - StatusH + 6, 13, Theme.TextDim);
    }

    void DrawViewportOverlay()
    {
        var vp = Viewport;

        // View switches in the top-left corner of the view
        float x = vp.X + 10, y = vp.Y + 10;
        var r1 = new Rectangle(x, y, 86, 24);
        var r2 = new Rectangle(x + 90, y, 156, 24);
        Ui.Block(new Rectangle(x, y, 246, 24));
        if (OverlayToggle(r1, "Grid (G)", EditorSession.ShowGrid)) EditorSession.ShowGrid = !EditorSession.ShowGrid;
        if (OverlayToggle(r2, "Invisible things", EditorSession.ShowCollision)) EditorSession.ShowCollision = !EditorSession.ShowCollision;

        // Tool badge in the top-right corner of the view
        string badge = EditorSession.Tool switch
        {
            Tool.Stamp => "PLACING  " + EditorSession.StampTitle.ToUpperInvariant(),
            Tool.Erase => "ERASER",
            _ => "",
        };
        if (badge.Length > 0)
        {
            float bw = Ui.Measure(badge, 13, true) + 20;
            var br = new Rectangle(vp.X + vp.Width - bw - 10, vp.Y + 10, bw, 24);
            Ui.RoundFill(br, EditorSession.Tool == Tool.Erase ? Theme.Danger : Theme.Accent, 3f);
            Ui.Text(badge, br.X + 10, br.Y + 4, 13, Theme.Hex(0x1A1308), bold: true);
        }

        // Name of what's under the mouse
        if (hovered is Sel hv && LevelItems.Exists(L, hv) && drag is Drag.None or Drag.Pending && !Ui.MouseOverUi && !looking
            && EditorSession.Tool != Tool.Stamp)
        {
            string name = (EditorSession.Tool == Tool.Erase ? "Delete: " : "") + LevelItems.Name(L, hv);
            float tw = Ui.Measure(name, 13) + 14;
            var tip = new Rectangle(Ui.Mouse.X + 16, Ui.Mouse.Y + 12, tw, 22);
            Ui.RoundFill(tip, Theme.Fade(Theme.Panel, 0.92f), 3f);
            Ui.Text(name, tip.X + 7, tip.Y + 3, 13, EditorSession.Tool == Tool.Erase ? Theme.Danger : Theme.Text);
        }

        // Box selection
        if (drag == Drag.Box)
        {
            var r = BoxRect();
            DrawRectangleRec(r, Theme.Fade(Theme.Accent, 0.12f));
            DrawRectangleLinesEx(r, 1f, Theme.Accent);
        }

        // Axis gizmo in the bottom-left of the view
        Vector2 o = new(vp.X + 46, vp.Y + vp.Height - 46);
        Vector3 f = Vector3.Normalize(cam.Target - cam.Position);
        Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, f);
        DrawCircle((int)o.X, (int)o.Y, 34, Theme.Fade(Theme.Panel, 0.7f));
        foreach (var (axis, color, label) in new[] { (Vector3.UnitX, Theme.AxisX, "X"), (Vector3.UnitY, Theme.AxisY, "Y"), (Vector3.UnitZ, Theme.AxisZ, "Z") })
        {
            Vector2 d = new(Vector3.Dot(axis, right), -Vector3.Dot(axis, up));
            Vector2 end = o + d * 26f;
            DrawLineEx(o, end, 2.5f, color);
            DrawCircle((int)end.X, (int)end.Y, 7, color);
            Ui.Text(label, end.X - 4, end.Y - 8, 12, Theme.Hex(0x101010), bold: true);
        }

        if (drag == Drag.Move || drag == Drag.Handle)
        {
            string text = $"{(dragVertical ? "Up / down" : "Moving")}   {Ui.Format(dragApplied.X)}, {Ui.Format(dragApplied.Y)}, {Ui.Format(dragApplied.Z)}";
            float tw = Ui.Measure(text, 14) + 18;
            var r = new Rectangle(vp.X + (vp.Width - tw) / 2, vp.Y + 10, tw, 26);
            Ui.RoundFill(r, Theme.Fade(Theme.Panel, 0.92f), 3f);
            Ui.Text(text, r.X + 9, r.Y + 4, 14, Theme.Accent);
        }
    }

    static bool OverlayToggle(Rectangle r, string label, bool on)
    {
        bool hover = Ui.Hover(r);
        Ui.RoundFill(r, on ? Theme.Fade(Theme.Accent, hover ? 1f : 0.85f) : Theme.Fade(Theme.Panel, hover ? 0.95f : 0.8f), 3f);
        float tw = Ui.Measure(label, 13, true);
        Ui.Text(label, r.X + (r.Width - tw) / 2, r.Y + 4, 13, on ? Theme.Hex(0x1A1308) : Theme.Text, bold: true);
        return hover && Ui.Pressed;
    }
}
