using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The 2D parts of the editor, built to be as simple as Mario Maker: the level fills the screen; the bar
/// at the bottom holds big pictures of things to add (plus the Hand and the Eraser); clicking a thing in
/// the level pops up a small bubble of big buttons. Menu (top left), Undo / Redo / Play (top right).
/// Everything with numbers (the inspector and the list of things) is behind Menu > Advanced mode.
/// </summary>
public sealed partial class EditorScene
{
    float paletteScroll, paletteScrollTo, outlinerScroll, inspectorScroll;
    double tabChangedAt;
    float pillX = -1f, pillW;
    string outlinerFilter = "";
    bool menuOpen, menuLooks;
    double armTime;
    const float M = 14f, DockH = 172f;

    // Where things were drawn last frame (the self-test clicks them like a person would).
    internal readonly Dictionary<string, Rectangle> Clickable = new();

    Rectangle DockRect => new(M, GetScreenHeight() - M - DockH, GetScreenWidth() - 2 * M, DockH);

    protected override void DrawHud()
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        Clickable.Clear();
        var dock = DockRect;
        DrawViewOverlay(dock);
        if (EditorSession.Advanced)
        {
            float top = M + 62, bottom = dock.Y - 12;
            DrawOutlinerPanel(new Rectangle(M, top, 300, bottom - top));
            DrawInspectorPanel(new Rectangle(w - M - 384, top, 384, bottom - top));
        }
        else
        {
            // The bubble grows out of where you clicked.
            string bubbleKey = "bubble:" + string.Join(",", EditorSession.Selection.Select(x => $"{x.Kind}{x.Index}"));
            bool pop = EditorSession.Selection.Count > 0 && Ui.BeginPopIn(bubbleKey, lastBubble is Rectangle lb0 ? new Vector2(lb0.X + lb0.Width / 2, lb0.Y + lb0.Height) : Ui.Mouse);
            DrawBubble(w, dock);
            Ui.EndPopIn(pop);
        }
        DrawCameraPad(w, dock);
        DrawMiniMap(dock);
        DrawDock(dock);
        DrawTopLeft();
        DrawTitle(w);
        DrawTopRight(w);
        DrawToast(w);
        if (menuOpen && dialog == Dialog.None)
        {
            bool pop = Ui.BeginPopIn("menu", new Vector2(M + 20, M + 56), 0.92f, 0.13f);
            DrawMenu();
            Ui.EndPopIn(pop);
        }
        if (dialog != Dialog.None)
        {
            // The level dims behind a dialog, and the dialog grows in.
            DrawRectangle(0, 0, w, h, Theme.Hex(0x1A120A, (byte)(150 * Ui.Appear("dim:" + dialog, 0.18f))));
            bool pop = Ui.BeginPopIn("dialog:" + dialog, new Vector2(w / 2f, h / 2f), 0.94f, 0.18f);
            DrawDialog(w, h);
            Ui.EndPopIn(pop);
        }
        DrawOpeningFade();
        Ui.DrawTooltip();
        Ui.EndFrame();
    }

    // ================================================================ top: menu, title, undo / redo / play

    Rectangle MenuButtonRect => new(M, M, 118, 48);

    void DrawTopLeft()
    {
        var r = MenuButtonRect;
        Ui.Block(r);
        Ui.Glass(r, 12f);
        if (Ui.IconButton(new Rectangle(r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8), Icon.Menu, "Menu", Ui.Style.Ghost,
                          "New, open and save levels, the level's look, the whole game, and more", active: menuOpen))
        {
            menuOpen = !menuOpen;
            menuLooks = false;
        }
    }

    void DrawTitle(int w)
    {
        string name = L.Name.Length > 0 ? L.Name : "Untitled level";
        string sub = EditorSession.Dirty ? "not saved" : EditorSession.FileName.Length > 0 ? "saved" : "not saved";
        float nw = Ui.MeasureTitle(name, 30), sw = Ui.Measure(sub, 13) + 14;
        float pw = MathF.Max(nw, sw) + 60;
        var r = new Rectangle((w - pw) / 2, M, pw, 52);
        Ui.Block(r);
        Ui.Glass(r);
        if (Ui.Hover(r)) Ui.RoundFill(r, Theme.InkWash, 12f);
        Ui.Title(name, r.X + (pw - nw) / 2, r.Y - 1, 30, Theme.Text);
        float sx = r.X + (pw - sw) / 2;
        DrawCircle((int)sx + 4, (int)r.Y + 39, 3.5f, EditorSession.Dirty ? Theme.Accent : Theme.Good);
        Ui.Text(sub, sx + 12, r.Y + 31, 13, EditorSession.Dirty ? Theme.Accent : Theme.TextDim);
        if (Ui.Hover(r))
        {
            Ui.Hint = "Click for this level's settings: name, opening line, water, which way you start. "
                      + (EditorSession.Dirty ? "Ctrl+S saves" : "Everything is saved");
            if (Ui.Pressed && dialog == Dialog.None) dialog = Dialog.Level;
        }
        Clickable["title"] = r;
    }

    void DrawTopRight(int w)
    {
        // Play: the big red seal on its own. Undo, Redo and Play-from-here on a small sheet next to it.
        var play = new Rectangle(w - M - 136, M, 136, 48);
        var r = new Rectangle(play.X - 10 - 152, M, 152, 48);
        Ui.Block(r);
        Ui.Block(play);
        Ui.Glass(r);
        float x = r.X + 4;
        if (Ui.IconButton(new Rectangle(x, r.Y + 4, 46, 40), Icon.Undo, "", Ui.Style.Ghost, "Undo (Ctrl+Z)", EditorSession.Undo.Count > 0)) UndoStep(false);
        if (Ui.IconButton(new Rectangle(x + 48, r.Y + 4, 46, 40), Icon.Redo, "", Ui.Style.Ghost, "Redo (Ctrl+Y)", EditorSession.Redo.Count > 0)) UndoStep(true);
        if (Ui.IconButton(new Rectangle(x + 96, r.Y + 4, 48, 40), Icon.Here, "", Ui.Style.Ghost,
                          "Play from here: start the game at the middle of the view (Shift+F5)")) Play(true);
        Ui.Shadow(play, 12f, 10);
        if (Ui.IconButton(play, Icon.Play, "Play", Ui.Style.Accent, "Try your level (F5). F4 in the game comes back here")) Play(false);
    }

    void DrawToast(int w)
    {
        if (statusTimer <= 0f) return;
        float a = Math.Clamp(statusTimer / 0.4f, 0f, 1f);
        string text = Ui.Fit(status, w - 200, 14);
        float tw = Ui.Measure(text, 14) + 52;
        var r = new Rectangle((w - tw) / 2, M + 58 - (1f - a) * 8f, tw, 36);
        Ui.Shadow(r, 18f, 8);
        Ui.RoundFill(r, Theme.Fade(Theme.Note, a), 18f);
        Ui.RoundLine(r, Theme.Fade(statusColor, 0.6f * a), 18f);
        Ui.DrawIcon(Icon.Info, r.X + 20, r.Y + 18, 14, Theme.Fade(statusColor, a));
        Ui.Text(text, r.X + 36, r.Y + 9, 14, Theme.Fade(Theme.Text, a));
    }

    // ================================================================ the menu

    void DrawMenu()
    {
        var items = new List<(int Icon, string Label, string Right, bool? Check, Action Act)>
        {
            (Icon.New, "New level", "", null, () => OpenDialog(Dialog.New, "my_level")),
            (Icon.Open, "Open a level", "", null, () => OpenDialog(Dialog.Open, "")),
            (Icon.Save, "Save", "Ctrl+S", null, Save),
            (Icon.SaveAs, "Save as…", "", null, () => OpenDialog(Dialog.SaveAs, EditorSession.FileName.Length > 0 ? EditorSession.FileName : Slug(L.Name) + ".json")),
            (0, "", "", null, () => { }),
            (Icon.Decor, "Change the look", "", null, () => menuLooks = !menuLooks),
        };
        if (menuLooks)
            foreach (var look in Looks)
                items.Add((-1, look.Name, "", look.Horizon == L.SkyColor && look.Top == L.SkyTopColor, () =>
                {
                    Change(() => look.ApplyTo(L));
                    Say($"Look: {look.Name}", Theme.Good);
                }));
        items.AddRange(new (int, string, string, bool?, Action)[]
        {
            (Icon.Pencil, "This level", "", null, () => dialog = Dialog.Level),
            (Icon.Game, "The whole game", "", null, OpenGameDialog),
            (Icon.Check, "Check this level", "", null, OpenCheckDialog),
            (0, "", "", null, () => { }),
            (Icon.Grid, "Show the grid", "G", EditorSession.ShowGrid, () => EditorSession.ShowGrid = !EditorSession.ShowGrid),
            (Icon.Eye, "Show invisible things", "", EditorSession.ShowCollision, () => EditorSession.ShowCollision = !EditorSession.ShowCollision),
            (Icon.Map, "Show the map", "M", EditorSession.ShowMap, () => EditorSession.ShowMap = !EditorSession.ShowMap),
            (Icon.Snap, "Snap", EditorSession.Snap ? Ui.Format(EditorSession.SnapStep) + " m" : "off", null, CycleSnap),
            (Icon.Settings, "Advanced mode", "", EditorSession.Advanced, () =>
            {
                EditorSession.Advanced = !EditorSession.Advanced;
                Say(EditorSession.Advanced ? "Advanced mode: every setting with numbers, and a list of everything" : "Simple mode", Theme.Accent);
            }),
            (0, "", "", null, () => { }),
            (Icon.Help, "How to use the editor", "", null, () => dialog = Dialog.Help),
        });

        const float rowH = 34f;
        float height = items.Sum(i => i.Label.Length == 0 ? 11f : i.Icon == -1 ? 30f : rowH) + 12;
        var box = new Rectangle(M, M + 56, 290, height);
        Ui.Block(box);
        Ui.Glass(box, 12f);
        float y = box.Y + 6;
        Action? chosen = null;
        bool keepOpen = false;
        foreach (var it in items)
        {
            if (it.Label.Length == 0)
            {
                DrawRectangle((int)box.X + 14, (int)y + 5, (int)box.Width - 28, 1, Theme.Border);
                y += 11;
                continue;
            }
            bool sub = it.Icon == -1;
            var r = new Rectangle(box.X + 6, y, box.Width - 12, sub ? 30 : rowH);
            bool hover = Ui.Hover(r);
            if (hover) Ui.RoundFill(r, Theme.ButtonHover, 8f);
            float tx = r.X + 40;
            if (sub)
            {
                if (Looks.FirstOrDefault(l => l.Name == it.Label) is LevelLook look)
                    DrawLookSwatch(new Rectangle(r.X + 40, r.Y + 6, 26, 18), look, false);
                tx = r.X + 76;
            }
            else Ui.DrawIcon(it.Icon, r.X + 20, r.Y + r.Height / 2, 15, hover ? Theme.Text : Theme.TextDim);
            Ui.Text(it.Label, tx, r.Y + (r.Height - 15) / 2 - 1, sub ? 14 : 15, Theme.Text);
            if (it.Check is bool on)
            {
                if (on) Ui.DrawIcon(Icon.Tick, r.X + r.Width - 20, r.Y + r.Height / 2, 13, Theme.Accent);
            }
            else if (it.Label == "Change the look")
                Ui.DrawIcon(menuLooks ? Icon.ChevronDown : Icon.ChevronRight, r.X + r.Width - 18, r.Y + r.Height / 2, 10, Theme.TextDim);
            else if (it.Right.Length > 0)
                Ui.Text(it.Right, r.X + r.Width - 14 - Ui.Measure(it.Right, 13), r.Y + (r.Height - 13) / 2 - 1, 13, Theme.TextDim);
            if (hover && Ui.Pressed)
            {
                chosen = it.Act;
                keepOpen = it.Label == "Change the look" || sub || it.Check != null || it.Label == "Snap";
            }
            y += r.Height;
        }
        if (chosen != null)
        {
            chosen();
            if (!keepOpen) menuOpen = false;
        }
        else if (Ui.Pressed && !Ui.Hover(box) && !Ui.Hover(MenuButtonRect)) menuOpen = false;
    }

    void CycleSnap()
    {
        float[] steps = { 0.25f, 0.5f, 1f, 2f };
        if (!EditorSession.Snap) { EditorSession.Snap = true; EditorSession.SnapStep = steps[0]; return; }
        int i = Array.IndexOf(steps, EditorSession.SnapStep);
        if (i < 0 || i == steps.Length - 1) EditorSession.Snap = false;
        else EditorSession.SnapStep = steps[i + 1];
    }

    // ================================================================ the bar at the bottom

    static readonly int[] TabIcons = { Icon.Build, Icon.Models, Icon.Nature, Icon.Decor, Icon.Story, Icon.Kits, Icon.Up };

    void DrawDock(Rectangle dock)
    {
        Ui.Block(dock);
        Ui.Glass(dock, 18f);

        // The tools: the Hand (pick up, move, change), Draw (paint the map) and the Eraser
        BigTool(new Rectangle(dock.X + 12, dock.Y + 10, 104, 36), Icon.Select, "Hand", Tool.Select,
                "Hand: click a thing to change it, drag it to move it");
        BigTool(new Rectangle(dock.X + 12, dock.Y + 49, 104, 36), Icon.Pencil, "Draw", Tool.Draw,
                "Draw: paint the ground itself (hills, walls, holes) like drawing on paper");
        BigTool(new Rectangle(dock.X + 12, dock.Y + 88, 104, 36), Icon.Nature, "Foliage", Tool.Foliage,
                "Foliage: paint bushes, ferns and grass over your level with a brush (4)");
        BigTool(new Rectangle(dock.X + 12, dock.Y + 127, 104, 36), Icon.Erase, "Eraser", Tool.Erase,
                "Eraser: click things to delete them, or drag over several");
        DrawRectangle((int)dock.X + 128, (int)dock.Y + 18, 1, (int)dock.Height - 36, Theme.Fade(Theme.Border, 0.8f));
        if (EditorSession.Tool == Tool.Draw)
        {
            DrawBrushBar(dock);
            return;
        }
        if (EditorSession.Tool == Tool.Foliage)
        {
            DrawFoliageBar(dock);
            return;
        }

        // Kinds of things. First the red pill behind the chosen tab: it slides from the old tab to the new one.
        if (FindQuery.Length == 0)
        {
            float px = dock.X + 142, pw = 0f;
            for (int i = 0; i <= EditorSession.PaletteTab && i < Palette.Tabs.Length; i++)
            {
                pw = Ui.Measure(Palette.Tabs[i], 15, true) + 48;
                if (i < EditorSession.PaletteTab) px += pw + 6;
            }
            if (pillX < 0f || RelicEngine.Core.Input.Headless) { pillX = px; pillW = pw; }
            float k = RelicEngine.Core.MathUtil.Damp(22f, RelicEngine.Core.Clock.Delta);
            pillX += (px - pillX) * k;
            pillW += (pw - pillW) * k;
            Ui.RoundFill(new Rectangle(pillX, dock.Y + 12, pillW, 34), Theme.Accent, 17f);
        }
        float x = dock.X + 142;
        for (int i = 0; i < Palette.Tabs.Length; i++)
        {
            string label = Palette.Tabs[i];
            float cw = Ui.Measure(label, 15, true) + 48;
            var r = new Rectangle(x, dock.Y + 12, cw, 34);
            Clickable["tab:" + label] = r;
            bool active = EditorSession.PaletteTab == i && FindQuery.Length == 0, hover = Ui.Hover(r);
            var pr = Ui.Pop($"tab{i}", r, hover && !active, hover && Ui.Down);
            if (!active && hover) Ui.RoundFill(pr, Theme.ButtonHover, 17f);
            bool lit = FindQuery.Length == 0 && pillX >= 0f && pr.X + pr.Width / 2 > pillX && pr.X + pr.Width / 2 < pillX + pillW;
            Ui.DrawIcon(TabIcons[i], pr.X + 20, pr.Y + pr.Height / 2, 14, lit ? Theme.AccentInk : hover ? Theme.Text : Theme.TextDim);
            Ui.Text(label, pr.X + 34, pr.Y + 8, 15, lit ? Theme.AccentInk : hover ? Theme.Text : Theme.TextDim, bold: true);
            if (hover && Ui.Pressed && !active)
            {
                findQuery = "";
                if (Ui.Focus == "dock-find") Ui.StopTyping();
                EditorSession.PaletteTab = i;
                paletteScroll = paletteScrollTo = 0f;
                tabChangedAt = RelicEngine.Core.Clock.Now;
                if (EditorSession.Tool == Tool.Stamp) SetTool(Tool.Select);
            }
            x += cw + 6;
        }

        // What to do next, in words
        string tip = EditorSession.Tool switch
        {
            Tool.Stamp => "Click in your level to place it   ·   R turns it   ·   Right-click to stop",
            Tool.Erase => "Click things to delete them   ·   Right-click to stop",
            Tool.Draw or Tool.Foliage => "",
            _ => EditorSession.Selection.Count > 0 ? "Drag it to move it   ·   Shift + drag lifts it"
                                                   : "Drag a picture into your level   ·   Drag the ground to move around   ·   Right-drag to turn",
        };
        // Find: type to find anything to add, in every tab (Ctrl+F or /)
        var find = new Rectangle(dock.X + dock.Width - 14 - 230, dock.Y + 12, 230, 34);
        Clickable["find"] = find;
        string query = FindQuery;
        if (Ui.TextField("dock-find", find, findQuery, out string typed, "Find anything to add: type a word like rock, ledge or crate (Ctrl+F)"))
        {
            findQuery = typed.Trim();
            // Enter picks the best match, ready to place.
            if (findQuery.Length > 0 && FindResults() is { Count: > 0 } hits && IsKeyPressed(KeyboardKey.Enter)) Arm(hits[0].Tab, hits[0].Entry);
        }
        if (Ui.Focus != "dock-find" && findQuery.Length == 0)
        {
            Ui.DrawIcon(Icon.Search, find.X + 16, find.Y + find.Height / 2, 13, Theme.TextFaint);
            Ui.Text("Find anything…", find.X + 30, find.Y + (find.Height - 15) / 2 - 1, 15, Theme.TextFaint);
        }
        if (Ui.Focus != "dock-find" && findQuery.Length > 0)
        {
            var clear = new Rectangle(find.X + find.Width - 30, find.Y + 4, 26, find.Height - 8);
            if (Ui.IconButton(clear, Icon.Close, "", Ui.Style.Ghost, "Clear the search (back to the tabs)")) findQuery = "";
        }

        float tw = Ui.Measure(tip, 14);
        if (x + tw + 24 < find.X - 8) Ui.Text(tip, find.X - tw - 18, dock.Y + 20, 14, Theme.TextDim);

        // The pictures (or what Find found)
        var strip = new Rectangle(dock.X + 138, dock.Y + 52, dock.Width - 148, dock.Height - 58);
        bool finding = query.Length > 0;
        var found = finding ? FindResults() : Palette.For(EditorSession.PaletteTab, L).Select(e => (Tab: EditorSession.PaletteTab, Entry: e)).ToList();
        var entries = found.Select(f => f.Entry).ToList();
        const float cardW = 112, gap = 10;
        float content = entries.Count * (cardW + gap);
        if (Ui.Hover(strip)) paletteScrollTo -= Ui.Wheel * 140f;
        paletteScrollTo = Math.Clamp(paletteScrollTo, 0f, MathF.Max(0f, content - strip.Width));
        // The strip glides to where it was scrolled.
        paletteScroll = RelicEngine.Core.Input.Headless ? paletteScrollTo
            : RelicEngine.Core.MathUtil.Lerp(paletteScroll, paletteScrollTo, RelicEngine.Core.MathUtil.Damp(18f, RelicEngine.Core.Clock.Delta));
        if (MathF.Abs(paletteScroll - paletteScrollTo) < 0.5f) paletteScroll = paletteScrollTo;
        BeginScissorMode((int)strip.X, (int)strip.Y - 6, (int)strip.Width, (int)strip.Height + 6);
        for (int i = 0; i < entries.Count; i++)
        {
            var r = new Rectangle(strip.X + 4 + i * (cardW + gap) - paletteScroll, strip.Y + 2, cardW, strip.Height - 12);
            if (r.X + r.Width < strip.X || r.X > strip.X + strip.Width) continue;
            if (!RelicEngine.Core.Input.Headless)
            {
                // A new tab's pictures rise into place one after another.
                float rise = Math.Clamp((float)(RelicEngine.Core.Clock.Now - tabChangedAt - i * 0.022) / 0.2f, 0f, 1f);
                r.Y += (1f - rise) * (1f - rise) * 18f;
            }
            var e = entries[i];
            int tab = found[i].Tab;
            Clickable["card:" + e.Title] = r;
            bool armed = EditorSession.Tool == Tool.Stamp && EditorSession.StampTitle == e.Title && EditorSession.PaletteTab == tab;
            bool hover = Ui.Hover(r) && Ui.Hover(strip);
            var pr = Ui.Pop("card" + e.Title, r, hover, hover && Ui.Down, 1.06f);
            if (hover || armed) Ui.Shadow(pr, 12f, 8);
            Ui.RoundFill(pr, hover || armed ? Theme.Raised : Theme.PanelAlt, 12f);
            var pic = new Rectangle(pr.X + 5, pr.Y + 5, pr.Width - 10, (pr.Width - 10) * Thumbnails.Height / Thumbnails.Width);
            if (Thumbnails.TryGet(ThumbKey(tab, e), out var tex)) Thumbnails.Draw(tex, pic);
            else
            {
                Ui.RoundFill(pic, Theme.Header, 7f);
                Ui.DrawIcon(TabIcons[tab], pic.X + pic.Width / 2, pic.Y + pic.Height / 2, 18, Theme.TextFaint);
            }
            if (finding) Ui.DrawIcon(TabIcons[tab], pic.X + 12, pic.Y + 12, 11, Theme.TextDim);   // which tab it lives in
            Ui.RoundLine(new Rectangle(pic.X - 2, pic.Y - 2, pic.Width + 4, pic.Height + 4), hover || armed ? Theme.Raised : Theme.PanelAlt, 9f, 3f);   // round the picture's corners
            string title = Ui.Fit(e.Title, pr.Width - 10, 14);
            Ui.Text(title, pr.X + (pr.Width - Ui.Measure(title, 14, armed)) / 2, pic.Y + pic.Height + 4, 14,
                    armed ? Theme.Accent : Theme.Text, bold: armed);
            if (armed) Ui.RoundLine(pr, Theme.Accent, 12f, 2f);
            if (hover)
            {
                Ui.Hint = e.Title + ": " + e.Description + (e.Paint ? " (drag to paint several)" : "") + (finding ? $"   (in {Palette.Tabs[tab]})" : "");
                if (Ui.Pressed)
                {
                    Arm(tab, e);
                    barDrag = true;   // let go over the level to drop it there; let go here to just pick it
                }
            }
        }
        EndScissorMode();
        if (finding && entries.Count == 0)
            Ui.Text($"Nothing called \u201C{query}\u201D. Try another word, like rock, crate, ledge or tree.", strip.X + 8, strip.Y + 40, 15, Theme.TextDim);
        if (content > strip.Width)
        {
            float bw = strip.Width * strip.Width / content;
            float bx = strip.X + (strip.Width - bw) * (paletteScroll / (content - strip.Width));
            Ui.RoundFill(new Rectangle(bx, dock.Y + dock.Height - 6, bw, 3), Theme.BorderLight, 2f);
        }
    }

    /// <summary>Draw tool: brushes, materials and brush size instead of the pictures.</summary>
    void DrawBrushBar(Rectangle dock)
    {
        float x = dock.X + 142, y = dock.Y + 12;
        Ui.Title("Draw your map", x, y - 2, 28, Theme.Text);
        Ui.Text("Pick a brush, then drag in your level.   Space + drag moves the view.", x + 132, y + 9, 13, Theme.TextDim);

        // Brush size, top right ([ and ] change it too)
        var sizes = BrushSizes;
        float sx = dock.X + dock.Width - 14 - sizes.Length * 44;
        Ui.Caps("Size", sx - 44, y + 12, Theme.TextDim, 10);
        for (int k = 0; k < sizes.Length; k++)
        {
            int n = sizes[k];
            var r = new Rectangle(sx + k * 44, y, 40, 34);
            Clickable["size:" + n] = r;
            bool on = EditorSession.BrushSize == n, hover = Ui.Hover(r);
            if (hover) Ui.Hint = (n == 1 ? "Tiny brush: one square" : n <= 3 ? $"{n} squares across" : $"Big round brush, {n} squares across") + "   ([ and ] change the size)";
            var pr = Ui.Pop("size" + n, r, hover && !on, hover && Ui.Down);
            Ui.RoundFill(pr, on ? Theme.Fade(Theme.Good, 0.2f) : hover ? Theme.ButtonHover : Theme.PanelAlt, 8f);
            if (on) Ui.RoundLine(pr, Theme.Good, 8f);
            float d = 3 + k * 2.5f;
            var dot = new Rectangle(pr.X + pr.Width / 2 - d, pr.Y + pr.Height / 2 - d, d * 2, d * 2);
            if (n >= 5) DrawCircle((int)(dot.X + d), (int)(dot.Y + d), d, on ? Theme.Good : Theme.TextDim);
            else DrawRectangleRec(dot, on ? Theme.Good : Theme.TextDim);
            if (hover && Ui.Pressed) EditorSession.BrushSize = n;
        }

        // Brushes, then materials
        var strip = new Rectangle(dock.X + 138, dock.Y + 52, dock.Width - 148, dock.Height - 58);
        (Brush B, string Name, string Hint)[] brushes =
        {
            (Brush.Ground, "Ground", "Paint flat ground (or change what the ground is made of)"),
            (Brush.Higher, "Higher", "Raise the ground one step (1 m) each time you drag over it. Edges can be climbed"),
            (Brush.Lower, "Lower", "Lower it one step each time you drag over it"),
            (Brush.Level, "Level", "Make it all as high as the spot where you start dragging: flat paths, tidy plateaus"),
            (Brush.Smooth, "Smooth", "Soften lumps and pits: each square moves a step toward the squares around it"),
            (Brush.Wall, "Wall", "A tall wall (4 m)"),
            (Brush.Remove, "Remove", "Take ground away: holes, gaps, water"),
        };
        const float cw = 96, gap = 7;
        float cx = strip.X + 4;
        foreach (var b in brushes)
        {
            var r = new Rectangle(cx, strip.Y + 2, cw, strip.Height - 12);
            Clickable["brush:" + b.Name] = r;
            bool on = EditorSession.Brush == b.B, hover = Ui.Hover(r);
            if (hover) Ui.Hint = b.Name + ": " + b.Hint;
            var pr = Ui.Pop("brush" + b.Name, r, hover, hover && Ui.Down, 1.06f);
            if (hover || on) Ui.Shadow(pr, 12f, 8);
            Ui.RoundFill(pr, on || hover ? Theme.Raised : Theme.PanelAlt, 12f);
            if (on) Ui.RoundLine(pr, Theme.Good, 12f, 2f);
            DrawBrushPicture(b.B, new Rectangle(pr.X + 10, pr.Y + 10, pr.Width - 20, pr.Height - 40));
            float lw = Ui.Measure(b.Name, 13, on);
            Ui.Text(b.Name, pr.X + (pr.Width - lw) / 2, pr.Y + pr.Height - 24, 13, on ? Theme.Good : Theme.Text, bold: on);
            if (hover && Ui.Pressed) EditorSession.Brush = b.B;
            cx += cw + gap;
        }
        DrawRectangle((int)cx + 4, (int)strip.Y + 10, 1, (int)strip.Height - 30, Theme.Border);
        cx += 16;
        Ui.Caps("Made of", cx, strip.Y + 4, Theme.TextDim, 10);
        for (int m = 0; m < TileMapData.MaterialNames.Length; m++)
        {
            var r = new Rectangle(cx, strip.Y + 22, 78, strip.Height - 32);
            string name = TileMapData.MaterialNames[m];
            Clickable["material:" + name] = r;
            bool on = EditorSession.BrushMaterial == m, hover = Ui.Hover(r);
            if (hover) Ui.Hint = $"Paint with {name.ToLowerInvariant()} (the Ground brush repaints what's there)";
            var pr = Ui.Pop("mat" + m, r, hover, hover && Ui.Down, 1.06f);
            Ui.RoundFill(pr, on || hover ? Theme.Raised : Theme.PanelAlt, 10f);
            if (on) Ui.RoundLine(pr, Theme.Good, 10f, 2f);
            var sw = new Rectangle(pr.X + 10, pr.Y + 8, pr.Width - 20, pr.Height - 38);
            Ui.RoundFill(sw, RelicEngine.Core.MathUtil.ParseHexColor(TileMapData.MaterialColor(m), Color.Gray), 6f);
            float lw = Ui.Measure(name, 13, on);
            Ui.Text(name, pr.X + (pr.Width - lw) / 2, pr.Y + pr.Height - 24, 13, on ? Theme.Good : Theme.Text, bold: on);
            if (hover && Ui.Pressed) EditorSession.BrushMaterial = m;
            cx += 86;
        }
    }

    /// <summary>A little side view of what each brush does.</summary>
    void DrawBrushPicture(Brush b, Rectangle r)
    {
        Color ground = RelicEngine.Core.MathUtil.ParseHexColor(TileMapData.MaterialColor(EditorSession.BrushMaterial), Color.Gray);
        Color dark = Theme.Hex(0x8A7350);
        float baseY = r.Y + r.Height * 0.72f, w = r.Width;
        void Slab(float x0, float x1, float top, Color c) => DrawRectangleRec(new Rectangle(r.X + x0 * w, top, (x1 - x0) * w, r.Y + r.Height - top), c);
        switch (b)
        {
            case Brush.Ground:
                Slab(0f, 1f, baseY, ground);
                break;
            case Brush.Higher:
                Slab(0f, 1f, baseY, dark);
                Slab(0.3f, 0.7f, baseY - r.Height * 0.32f, ground);
                Ui.DrawIcon(Icon.Up, r.X + w / 2, r.Y + 8, 14, Theme.Good);
                break;
            case Brush.Lower:
                Slab(0f, 0.3f, baseY - r.Height * 0.2f, dark);
                Slab(0.7f, 1f, baseY - r.Height * 0.2f, dark);
                Slab(0.3f, 0.7f, baseY + r.Height * 0.08f, ground);
                Ui.DrawIcon(Icon.ChevronDown, r.X + w / 2, r.Y + 8, 14, Theme.Hex(0x5AA0F0));
                break;
            case Brush.Level:
                Slab(0f, 0.25f, baseY - r.Height * 0.3f, dark);
                Slab(0.25f, 0.55f, baseY - r.Height * 0.12f, dark);
                Slab(0.55f, 1f, baseY - r.Height * 0.38f, dark);
                Slab(0f, 1f, baseY - r.Height * 0.22f, ground);
                DrawRectangleRec(new Rectangle(r.X, baseY - r.Height * 0.22f - 2, w, 2), Theme.Accent);
                break;
            case Brush.Smooth:
                Slab(0f, 1f, baseY, dark);
                for (int k = 0; k < 10; k++)
                {
                    float t0 = k / 10f, t1 = (k + 1) / 10f;
                    float bump = MathF.Sin(MathF.PI * (t0 + t1) / 2f);
                    Slab(t0, t1, baseY - r.Height * 0.3f * bump, ground);
                }
                break;
            case Brush.Wall:
                Slab(0f, 1f, baseY, dark);
                Slab(0.4f, 0.6f, r.Y + 2, ground);
                break;
            case Brush.Remove:
                Slab(0f, 0.3f, baseY, dark);
                Slab(0.7f, 1f, baseY, dark);
                Ui.DrawIcon(Icon.Close, r.X + w / 2, baseY + 6, 16, Theme.Danger);
                break;
        }
    }

    void BigTool(Rectangle r, int icon, string label, Tool tool, string hint)
    {
        bool active = EditorSession.Tool == tool, hover = Ui.Hover(r);
        if (hover) Ui.Hint = hint;
        var pr = Ui.Pop("tool" + label, r, hover, hover && Ui.Down, 1.06f);
        Color c = tool == Tool.Erase ? Theme.Danger : tool is Tool.Draw or Tool.Foliage ? Theme.Good : Theme.Accent;
        Ui.RoundFill(pr, active ? c : hover ? Theme.ButtonHover : Theme.PanelAlt, 12f);
        Ui.DrawIcon(icon, pr.X + 26, pr.Y + pr.Height / 2, 19, active ? Theme.AccentInk : hover ? Theme.Text : Theme.TextDim);
        Ui.Text(label, pr.X + 46, pr.Y + (pr.Height - 16) / 2 - 1, 16, active ? Theme.AccentInk : Theme.Text, bold: true);
        Clickable["tool:" + label] = r;
        if (hover && Ui.Pressed) SetTool(active && tool != Tool.Select ? Tool.Select : tool);
    }

    // ================================================================ the bubble on a clicked thing

    Rectangle? lastBubble;   // where the bubble was last frame (other labels keep clear of it)

    void DrawBubble(int w, Rectangle dock)
    {
        lastBubble = null;
        var sel = Selection.ToList();
        if (sel.Count == 0 || EditorSession.Tool != Tool.Select || looking || drag is Drag.Move or Drag.Handle or Drag.Box or Drag.Pan) return;

        // Where: just above the thing on screen
        var (min, max) = SelectionBounds();
        var top = new Vector3((min.X + max.X) / 2, max.Y + 0.2f, (min.Z + max.Z) / 2);
        Vector2 anchor = InFront(top) ? GetWorldToScreen(top, cam) : new Vector2(w / 2f, 150);

        var things = sel.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
        bool isThing = things.Count == sel.Count;
        var boxes = sel.Where(s => s.Kind == Kind.Box).Select(s => L.Boxes[s.Index]).ToList();
        bool isZone = isThing && boxes.Count == sel.Count && boxes.All(b => b.Hidden && !b.Solid);
        bool resizable = sel.All(s => s.Kind is Kind.Box or Kind.Decor);
        var ev = isThing ? LevelItems.EventOf(things[0]) : LevelItems.EventKind.None;
        if (isThing && things.Any(t => LevelItems.EventOf(t) != ev)) ev = LevelItems.EventKind.None;

        // Buttons: the switches (not for event zones, which are always invisible walk-through boxes), then the actions
        var buttons = new List<(int Icon, string Label, bool On, bool Danger, string Hint, bool Enabled, Action Act)>();
        if (isThing && !isZone)
        {
            bool climb = things.All(t => t.Climbable && t.Solid);
            bool solid = things.All(t => t.Solid);
            bool hidden = boxes.Count == sel.Count && boxes.All(b => b.Hidden);
            buttons.Add((Icon.Up, "Climb", climb, false, "Climbable: the player can grab its top edge and climb up", true,
                         () => SetOnSelection(t => { t.Climbable = !climb; if (!climb) t.Solid = true; })));
            buttons.Add((Icon.Box, "Solid", solid, false, "Solid: bump into it and stand on it. Off: walk through it", true,
                         () => SetOnSelection(t => t.Solid = !solid)));
            buttons.Add((Icon.Hidden, "Invisible", hidden, false, "Invisible: the player can't see it (an invisible wall)", boxes.Count == sel.Count,
                         () => SetOnSelection(t => { if (t is BoxData b) b.Hidden = !hidden; })));
            buttons.Add((0, "", false, false, "", true, () => { }));
        }
        if (resizable)
        {
            buttons.Add((Icon.Bigger, "Bigger", false, false, "Make it bigger", true, () => ResizeSelection(1.25f)));
            buttons.Add((Icon.Smaller, "Smaller", false, false, "Make it smaller", true, () => ResizeSelection(0.8f)));
        }
        buttons.Add((Icon.Turn, "Turn", false, false, "A quarter turn (R)", true, TurnSelection));
        buttons.Add((Icon.Copy, "Copy", false, false, "Make a copy right next to it (Ctrl+D)", true, DuplicateSelection));
        buttons.Add((Icon.Delete, "Delete", false, true, "Delete it (Delete key)", sel.Any(LevelItems.CanDelete), DeleteSelection));
        buttons.Add((Icon.Settings, "More", false, false, "Every setting, with numbers (Advanced mode)", true, () =>
        {
            EditorSession.Advanced = true;
            Say("Advanced mode: every setting. Menu > Advanced mode switches back", Theme.Accent);
        }));

        const float bw = 64, bh = 58;
        float rowW = buttons.Sum(b => b.Label.Length == 0 ? 13f : bw) + 16;
        float width = MathF.Max(rowW, isThing ? 520 : 0);
        if (isThing && !isZone && sel.All(x => x.Kind == Kind.Box)) width = MathF.Max(width, 600);   // room for the crumble choices
        string sentence = isThing ? LevelItems.EventSentence(things[0]) : "";
        var sentenceLines = isThing ? Ui.Wrap(sentence, width - 28, 14).Take(3).ToList() : new List<string>();
        int msgLines = isThing && ev == LevelItems.EventKind.Message ? MessageLines(things[0]).Count : 0;
        float extra = ev switch
        {
            LevelItems.EventKind.Message => 42 * msgLines + (msgLines < MaxMessageLines ? 38 : 0) + 42,
            LevelItems.EventKind.LevelEnd => 84,
            LevelItems.EventKind.Collapse => 84,
            _ => 0,
        };
        // Crumbling: solid blocks only (scenery and event zones don't crumble).
        bool crumbly = isThing && !isZone && boxes.Count == sel.Count && boxes.All(b => b.Solid);
        string crumbleText = crumbly ? LevelItems.CrumbleSentence(boxes[0]) : "";
        var crumbleLines = crumbleText.Length > 0 ? Ui.Wrap(crumbleText, width - 28, 14).Take(2).ToList() : new List<string>();
        bool inGroup = crumbly && boxes.Any(b => !string.IsNullOrWhiteSpace(b.Group));
        float crumbleH = crumbly ? 6 + 40 + crumbleLines.Count * 19 + (inGroup ? 42 : 0) + 10 : 0;
        float height = 34 + bh + 10 + crumbleH + (isThing ? 30 + 40 + sentenceLines.Count * 19 + 8 + extra + (ev != LevelItems.EventKind.None ? 46 : 0) : 0);
        string title = sel.Count == 1 ? DetailOf(LevelItems.Name(L, sel[0])) : $"{sel.Count} things";

        // Above the thing if there's room; otherwise beside it (never on top of it, so it can still be dragged).
        float bx = Math.Clamp(anchor.X - width / 2, M, w - M - width);
        float by = anchor.Y - height - 22;
        if (by < M + 60 && ScreenRect(min, max) is Rectangle sr)
        {
            float midY = Math.Clamp(sr.Y + sr.Height / 2 - height / 2, M + 60, dock.Y - 12 - height);
            if (sr.X + sr.Width + 18 + width <= w - M) { bx = sr.X + sr.Width + 18; by = midY; }
            else if (sr.X - 18 - width >= M) { bx = sr.X - 18 - width; by = midY; }
            else by = MathF.Min(sr.Y + sr.Height + 18, dock.Y - 12 - height);
        }
        else if (by < M + 60) by = MathF.Min(anchor.Y + 40, dock.Y - 12 - height);
        by = Math.Clamp(by, M + 60, dock.Y - 12 - height);
        var box = new Rectangle(bx, by, width, height);
        lastBubble = box;
        Ui.Block(box);
        Ui.Glass(box, 16f);
        if (anchor.Y > box.Y + box.Height && anchor.X > box.X + 20 && anchor.X < box.X + box.Width - 20)
        {
            float px = anchor.X, py = box.Y + box.Height;
            DrawTriangle(new Vector2(px - 9, py - 1), new Vector2(px, py + 10), new Vector2(px + 9, py - 1), Theme.Glass);
        }

        Color kind = LevelItems.KindColor(L, sel[0]);
        DrawCircle((int)box.X + 18, (int)box.Y + 18, 5f, kind);
        Ui.Title(Ui.Fit(title, width - 70, 15), box.X + 31, box.Y + 2, 26, Theme.Text);
        if (Ui.IconButton(new Rectangle(box.X + width - 34, box.Y + 5, 28, 26), Icon.Close, "", Ui.Style.Ghost, "Done (Esc)"))
            EditorSession.Selected = null;

        float x = box.X + 8, y = box.Y + 34;
        foreach (var b in buttons)
        {
            if (b.Label.Length == 0)
            {
                DrawRectangle((int)x + 6, (int)y + 10, 1, (int)bh - 20, Theme.Border);
                x += 13;
                continue;
            }
            var r = new Rectangle(x, y, bw - 4, bh);
            Clickable["bubble:" + b.Label] = r;
            bool hover = b.Enabled && Ui.Hover(r);
            if (Ui.Hover(r)) Ui.Hint = b.Hint;
            var pr = Ui.Pop("bub" + b.Label, r, hover, hover && Ui.Down, 1.08f);
            Color c = !b.Enabled ? Theme.TextFaint : b.Danger ? Theme.Danger : b.On ? Theme.Accent : hover ? Theme.Text : Theme.Fade(Theme.Text, 0.85f);
            Ui.RoundFill(pr, b.On ? Theme.AccentSoft : hover ? (b.Danger ? Theme.DangerWash : Theme.ButtonHover) : Theme.Fade(Theme.Button, 0f), 10f);
            if (b.On) Ui.RoundLine(pr, Theme.Fade(Theme.Accent, 0.7f), 10f);
            Ui.DrawIcon(b.Icon, pr.X + pr.Width / 2, pr.Y + 21, 18, c);
            float lw = Ui.Measure(b.Label, 13, b.On);
            Ui.Text(b.Label, pr.X + (pr.Width - lw) / 2, pr.Y + 37, 13, c, bold: b.On);
            if (hover && Ui.Pressed) b.Act();
            x += bw;
        }
        y += bh + 10;
        if (!isThing) return;

        // Does it crumble when climbed on? (Uncharted's "it's giving way!" moments.)
        if (crumbly)
        {
            DrawRectangle((int)box.X + 12, (int)y - 4, (int)width - 24, 1, Theme.Border);
            y += 6;
            Ui.Text("Climbed on:", box.X + 14, y + 9, 14, Theme.Text, bold: true);
            const float labelW = 96;
            string? mode = boxes.Select(b => b.Crumble).Distinct().Count() == 1 ? boxes[0].Crumble : "?";
            (string? Mode, int Icon, string Label, string Hint)[] cr =
            {
                (null, Icon.Box, "It holds", "It stays put"),
                ("after", Icon.Up, "Crumbles after", "Holds you, creaking, then falls just after you jump off or climb past it"),
                ("hold", Icon.Warning, "Gives way", "Starts shaking as soon as you're on it, then falls: keep moving!"),
            };
            float groupW = 124;
            float cwid = (width - 24 - labelW - groupW - 6) / cr.Length;
            for (int i = 0; i < cr.Length; i++)
            {
                var o = cr[i];
                var r = new Rectangle(box.X + 12 + labelW + i * cwid, y, cwid - 6, 34);
                Clickable["crumble:" + o.Label] = r;
                bool on = mode == o.Mode, hover = Ui.Hover(r);
                if (hover) Ui.Hint = o.Hint;
                Color oc = o.Mode == null ? Theme.TextDim : LevelItems.CollapseColor;
                var pr = Ui.Pop("crumble" + o.Label, r, hover && !on, hover && Ui.Down);
                Ui.RoundFill(pr, on ? Theme.Fade(oc, 0.2f) : hover ? Theme.ButtonHover : Theme.PanelAlt, 17f);
                if (on) Ui.RoundLine(pr, oc, 17f, 1.5f);
                float lw = Ui.Measure(o.Label, 13, on) + 22;
                Ui.DrawIcon(o.Icon, pr.X + (pr.Width - lw) / 2 + 7, pr.Y + pr.Height / 2, 13, on ? oc : Theme.TextDim);
                Ui.Text(o.Label, pr.X + (pr.Width - lw) / 2 + 22, pr.Y + 9, 13, on ? Theme.Text : Theme.TextDim, bold: on);
                string? m = o.Mode;
                if (hover && Ui.Pressed && !on) SetOnSelection(t => { t.Crumble = m; t.CrumbleDelay = null; });
            }
            // Part of a collapse group (a building that falls apart): a switch, then the group's name.
            var gr = new Rectangle(box.X + width - 12 - groupW, y, groupW, 34);
            Clickable["crumble:group"] = gr;
            bool ghover = Ui.Hover(gr);
            if (ghover) Ui.Hint = "Part of a collapse: everything in the same group falls together when a Collapse event sets it off";
            var gpr = Ui.Pop("crumble-group", gr, ghover && !inGroup, ghover && Ui.Down);
            Ui.RoundFill(gpr, inGroup ? Theme.Fade(LevelItems.CollapseColor, 0.2f) : ghover ? Theme.ButtonHover : Theme.PanelAlt, 17f);
            if (inGroup) Ui.RoundLine(gpr, LevelItems.CollapseColor, 17f, 1.5f);
            float glw = Ui.Measure("In a collapse", 13, inGroup) + 22;
            Ui.DrawIcon(Icon.Layers, gpr.X + (gpr.Width - glw) / 2 + 7, gpr.Y + gpr.Height / 2, 13, inGroup ? LevelItems.CollapseColor : Theme.TextDim);
            Ui.Text("In a collapse", gpr.X + (gpr.Width - glw) / 2 + 22, gpr.Y + 9, 13, inGroup ? Theme.Text : Theme.TextDim, bold: inGroup);
            if (ghover && Ui.Pressed)
            {
                string group = LevelItems.Groups(L).FirstOrDefault() ?? "collapse 1";
                SetOnSelection(t => t.Group = inGroup ? null : group);
            }
            y += 40;
            if (inGroup)
            {
                Ui.Text("Group", box.X + 14, y + 8, 14, Theme.TextDim);
                string current = boxes.First(b => !string.IsNullOrWhiteSpace(b.Group)).Group!;
                var field = new Rectangle(box.X + 92, y, width - 106 - 40, 34);
                if (Ui.TextField("bubble-group", field, current, out string gname, "The collapse group's name: everything with the same name falls together")
                    && gname.Trim().Length > 0)
                    SetOnSelection(t => t.Group = gname.Trim());
                var groups = LevelItems.Groups(L);
                Ui.Dropdown("bubble-group-pick", new Rectangle(field.X + field.Width + 6, y, 34, 34), "", groups,
                            g => SetOnSelection(t => t.Group = g), "Pick a group that's already in the level", _ => "");
                y += 42;
            }
            foreach (string line in crumbleLines)
            {
                Ui.Text(line, box.X + 14, y, 14, Theme.Fade(Theme.Text, 0.9f));
                y += 19;
            }
            y += 10;
        }

        // What happens when the player touches it, as four big choices and a plain sentence.
        DrawRectangle((int)box.X + 12, (int)y - 4, (int)width - 24, 1, Theme.Border);
        Ui.Text(isZone ? "When the player walks into this box:" : "When the player touches this:", box.X + 14, y + 6, 14, Theme.Text, bold: true);
        y += 30;
        (LevelItems.EventKind K, int Icon, string Label, string Hint)[] opts =
        {
            (LevelItems.EventKind.None, Icon.Close, "Nothing", "Nothing happens"),
            (LevelItems.EventKind.Message, Icon.Message, "Message", "Words appear on screen"),
            (LevelItems.EventKind.Checkpoint, Icon.Flag, "Checkpoint", "The game is saved here: the player comes back here if they die"),
            (LevelItems.EventKind.LevelEnd, Icon.Exit, "Level end", "The game goes to another level"),
            (LevelItems.EventKind.Collapse, Icon.Layers, "Collapse", "Sets off a collapse: a group of things shakes, then falls apart (a building giving way)"),
        };
        float ow = (width - 24) / opts.Length;
        for (int i = 0; i < opts.Length; i++)
        {
            var o = opts[i];
            var r = new Rectangle(box.X + 12 + i * ow, y, ow - 6, 34);
            Clickable["event:" + o.Label] = r;
            bool on = ev == o.K, hover = Ui.Hover(r);
            if (hover) Ui.Hint = o.Hint;
            Color oc = o.K == LevelItems.EventKind.None ? Theme.TextDim : LevelItems.EventColor(o.K switch
            {
                LevelItems.EventKind.Message => new BoxData { Say = "x" },
                LevelItems.EventKind.Checkpoint => new BoxData { Checkpoint = true },
                LevelItems.EventKind.Collapse => new BoxData { Collapse = "x" },
                _ => new BoxData { GoToLevel = "x" },
            });
            var pr = Ui.Pop("touch" + o.Label, r, hover && !on, hover && Ui.Down);
            Ui.RoundFill(pr, on ? Theme.Fade(oc, 0.2f) : hover ? Theme.ButtonHover : Theme.PanelAlt, 17f);
            if (on) Ui.RoundLine(pr, oc, 17f, 1.5f);
            float lw = Ui.Measure(o.Label, 13, on) + 22;
            Ui.DrawIcon(o.Icon, pr.X + (pr.Width - lw) / 2 + 7, pr.Y + pr.Height / 2, 13, on ? oc : Theme.TextDim);
            Ui.Text(o.Label, pr.X + (pr.Width - lw) / 2 + 22, pr.Y + 9, 13, on ? Theme.Text : Theme.TextDim, bold: on);
            if (hover && Ui.Pressed && !on) SetEvent(o.K);
        }
        y += 44;
        foreach (string line in sentenceLines)
        {
            Ui.Text(line, box.X + 14, y, 14, ev == LevelItems.EventKind.None ? Theme.TextDim : Theme.Fade(Theme.Text, 0.9f));
            y += 19;
        }
        y += 8;

        var first = things[0];
        if (ev == LevelItems.EventKind.Message)
        {
            // One box per line. Several lines play one after another, like a conversation;
            // "Name: words" shows who's talking.
            var lines = MessageLines(first);
            for (int i = 0; i < lines.Count; i++)
            {
                int li = i;
                Ui.Text(lines.Count == 1 ? "Words" : $"Line {i + 1}", box.X + 14, y + 8, 14, Theme.TextDim);
                float fw = width - 106 - (lines.Count > 1 ? 36 : 0);
                Clickable["say-line:" + i] = new Rectangle(box.X + 92, y, fw, 34);
                if (Ui.TextField("bubble-say-" + i, new Rectangle(box.X + 92, y, fw, 34), lines[i], out string typed,
                                 "What the player sees on screen. Start with a name and a colon to show who's talking (Sully: Look at this!)"))
                {
                    var edited = new List<string>(lines);
                    if (typed.Trim().Length > 0) edited[li] = typed.Trim();
                    else if (edited.Count > 1) edited.RemoveAt(li);   // emptied: that line goes
                    // (the only line left empty keeps its old words: pick Nothing to remove the message)
                    SetMessageLines(edited);
                    // Enter on the last line starts the next one, so a conversation can be typed straight through.
                    if (li == lines.Count - 1 && typed.Trim().Length > 0 && IsKeyPressed(KeyboardKey.Enter) && lines.Count < MaxMessageLines
                        && IsKeyDown(KeyboardKey.LeftShift))
                    {
                        SetMessageLines(edited.Append("").ToList());
                        Ui.StartTyping("bubble-say-" + (li + 1), "");
                    }
                }
                if (lines.Count > 1)
                {
                    var rm = new Rectangle(box.X + width - 46, y + 3, 30, 28);
                    Clickable["say-remove:" + i] = rm;
                    if (Ui.IconButton(rm, Icon.Close, "", Ui.Style.Ghost, "Remove this line"))
                        SetMessageLines(lines.Where((_, k) => k != li).ToList());
                }
                y += 42;
            }
            if (lines.Count < MaxMessageLines)
            {
                var add = new Rectangle(box.X + 92, y, width - 106, 30);
                Clickable["say-add"] = add;
                if (Ui.IconButton(add, Icon.Place, lines.Count == 1 ? "Add a line (a conversation)" : "Add a line", Ui.Style.Ghost,
                                  "Another line, shown after the one before (Shift+Enter while typing does it too)"))
                {
                    SetMessageLines(lines.Append("").ToList());
                    Ui.StartTyping("bubble-say-" + lines.Count, "");
                }
                y += 38;
            }
            if (Ui.Toggle(new Rectangle(box.X + 14, y, width - 28, 32), "Only the first time", first.Once, out bool once,
                          "On: the message shows once. Off: every time the player walks in"))
                SetOnSelection(t => t.Once = once);
            y += 42;
        }
        else if (ev == LevelItems.EventKind.LevelEnd)
        {
            Ui.Text("Go to", box.X + 14, y + 8, 14, Theme.TextDim);
            var files = LevelFiles().Where(f => f != EditorSession.FileName).ToArray();
            Ui.Dropdown("bubble-exit", new Rectangle(box.X + 92, y, width - 106, 34), first.GoToLevel ?? "", files,
                        f => SetOnSelection(t => t.GoToLevel = f), "Which level the player goes to");
            y += 42;
            Ui.Text("Loading", box.X + 14, y + 8, 14, Theme.TextDim);
            if (Ui.TextField("bubble-cut", new Rectangle(box.X + 92, y, width - 106, 34), first.CutsceneText ?? "", out string cut,
                             "Words on the loading screen (leave empty to go straight there)"))
            {
                var targets = Selection.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
                Edit("bubble-cut", () => { foreach (var t in targets) t.CutsceneText = cut.Length > 0 ? cut : null; });
            }
            y += 42;
        }
        else if (ev == LevelItems.EventKind.Collapse)
        {
            Ui.Text("Group", box.X + 14, y + 8, 14, Theme.TextDim);
            var field = new Rectangle(box.X + 92, y, width - 106 - 40, 34);
            if (Ui.TextField("bubble-collapse", field, first.Collapse ?? "", out string cg,
                             "Which collapse group falls: every block whose group has this name") && cg.Trim().Length > 0)
                SetOnSelection(t => t.Collapse = cg.Trim());
            Ui.Dropdown("bubble-collapse-pick", new Rectangle(field.X + field.Width + 6, y, 34, 34), "", LevelItems.Groups(L),
                        g => SetOnSelection(t => t.Collapse = g), "Pick a group that's already in the level", _ => "");
            y += 42;
            if (Ui.Toggle(new Rectangle(box.X + 14, y, width - 28, 32), "Only the first time", first.Once, out bool once2,
                          "On: it happens once. Off: every time the player walks in"))
                SetOnSelection(t => t.Once = once2);
            y += 42;
        }
        if (ev != LevelItems.EventKind.None)
        {
            Clickable["event:Test it"] = new Rectangle(box.X + 12, y + 2, width - 24, 36);
            if (Ui.IconButton(new Rectangle(box.X + 12, y + 2, width - 24, 36), Icon.Play, "Test it: play from right here", Ui.Style.Normal,
                              "Starts the game just in front of this, so you can walk in and see what happens. F4 comes back"))
                PlayAt(TestSpot(min, max));
        }
    }

    /// <summary>Where a box shows on screen (null if it's behind the camera).</summary>
    Rectangle? ScreenRect(Vector3 min, Vector3 max)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var p = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
            if (!InFront(p)) return null;
            var sp = GetWorldToScreen(p, cam);
            x0 = MathF.Min(x0, sp.X); y0 = MathF.Min(y0, sp.Y); x1 = MathF.Max(x1, sp.X); y1 = MathF.Max(y1, sp.Y);
        }
        return new Rectangle(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>A spot on the ground just in front of a box, on the camera's side (where Test it starts the player).</summary>
    Vector3 TestSpot(Vector3 min, Vector3 max)
    {
        Vector3 c = (min + max) / 2;
        Vector3 toCam = cam.Position - c;
        toCam.Y = 0f;
        toCam = toCam.LengthSquared() > 1e-4f ? Vector3.Normalize(toCam) : -Vector3.UnitZ;
        float reach = MathF.Max(max.X - min.X, max.Z - min.Z) / 2 + 2.5f;
        Vector3 spot = new(c.X + toCam.X * reach, max.Y + 4f, c.Z + toCam.Z * reach);
        if (world.Raycast(spot, -Vector3.UnitY, 40f, out float down, out _, cl => cl.Solid)) return spot - new Vector3(0f, down, 0f);
        return LevelLoader.ToVector3(L.PlayerSpawn);
    }

    const int MaxMessageLines = 8;

    /// <summary>A message's lines (one for a plain message; several for a conversation). Empty lines being typed are kept.</summary>
    static List<string> MessageLines(ThingData t)
    {
        var lines = (t.Say ?? "").Split('\n').Select(l => l.Trim()).ToList();
        if (lines.Count == 0) lines.Add("");
        return lines;
    }

    void SetMessageLines(List<string> lines)
    {
        string say = string.Join("\n", lines);
        if (say.Trim().Length == 0) return;
        var targets = Selection.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
        Change(() => { foreach (var t in targets) t.Say = say; });
    }

    void SetEvent(LevelItems.EventKind k)
    {
        string next = GameConfig.Current.Levels.SkipWhile(f => f != EditorSession.FileName).Skip(1).FirstOrDefault()
                      ?? LevelFiles().FirstOrDefault(f => f != EditorSession.FileName) ?? "";
        string firstGroup = LevelItems.Groups(L).FirstOrDefault() ?? "collapse 1";
        SetOnSelection(t =>
        {
            t.Say = k == LevelItems.EventKind.Message ? (string.IsNullOrWhiteSpace(t.Say) ? "Type your message here" : t.Say) : null;
            t.Checkpoint = k == LevelItems.EventKind.Checkpoint;
            t.GoToLevel = k == LevelItems.EventKind.LevelEnd ? (string.IsNullOrWhiteSpace(t.GoToLevel) ? next : t.GoToLevel) : null;
            t.Collapse = k == LevelItems.EventKind.Collapse ? (string.IsNullOrWhiteSpace(t.Collapse) ? firstGroup : t.Collapse) : null;
            if (k == LevelItems.EventKind.LevelEnd && t.CutsceneText == null) t.CutsceneText = "Later...";
            if (t is BoxData b && b.Hidden && !b.Solid) b.Color = k switch
            {
                LevelItems.EventKind.Checkpoint => "#5CCB72", LevelItems.EventKind.LevelEnd => "#F0A73C",
                LevelItems.EventKind.Collapse => "#D9653B", _ => "#B07CE8",
            };
        });
        if (k == LevelItems.EventKind.Message)
        {
            string say = Selection.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().FirstOrDefault()?.Say ?? "";
            Ui.StartTyping("bubble-say-0", say == "Type your message here" ? "" : say.Split('\n')[0]);
        }
    }

    void ResizeSelection(float f)
    {
        var sel = Selection.ToList();
        Change(() =>
        {
            foreach (var s in sel)
            {
                if (s.Kind == Kind.Box)
                {
                    var b = L.Boxes[s.Index];
                    float baseY = b.Position[1] - b.Size[1] / 2;
                    b.Size = b.Size.Select(v => v * f).ToArray();
                    b.Position = new[] { b.Position[0], baseY + b.Size[1] / 2, b.Position[2] };
                }
                else if (s.Kind == Kind.Decor)
                {
                    var d = L.Decor[s.Index];
                    d.Size = d.Size.Select(v => v * f).ToArray();
                    d.Radius *= f;
                    if (d.RadiusTop is float rt) d.RadiusTop = rt * f;
                    d.Height *= f;
                }
            }
        });
    }

    // ================================================================ labels over events, so you can see what each one does

    void DrawEventLabels()
    {
        var labels = new List<(float Dist, Vector2 At, int Icon, string Text, Color Color)>();
        void Add(ThingData t, Vector3 top)
        {
            if (!InFront(top)) return;
            float dist = Vector3.Distance(cam.Position, top);
            if (dist > 120f) return;
            var ev = LevelItems.EventOf(t);
            if (ev == LevelItems.EventKind.None)
            {
                // Crumbling blocks get a label too, so a crumbling climb can be read at a glance.
                if (!t.Crumbles) return;
                string what = t.Crumble switch { "after" => "Crumbles after", "hold" => "Gives way", _ => "" };
                if (!string.IsNullOrWhiteSpace(t.Group)) what = what.Length > 0 ? $"{what} · {t.Group}" : $"Collapse: {t.Group}";
                labels.Add((dist, GetWorldToScreen(top, cam), Icon.Layers, what, LevelItems.CollapseColor));
                return;
            }
            string text = ev switch
            {
                LevelItems.EventKind.Message => Hud.Lines(t.Say) is var ls && ls.Count > 1
                    ? $"\u201C{ls[0]}\u201D  +{ls.Count - 1} more"
                    : $"\u201C{t.Say?.Trim()}\u201D",
                LevelItems.EventKind.Checkpoint => "Checkpoint",
                LevelItems.EventKind.Collapse => $"Collapses \u201C{t.Collapse}\u201D",
                _ => "Goes to " + LevelItems.Pretty(Path.GetFileNameWithoutExtension(t.GoToLevel ?? "")),
            };
            int icon = ev switch
            {
                LevelItems.EventKind.Message => Icon.Message, LevelItems.EventKind.Checkpoint => Icon.Flag,
                LevelItems.EventKind.Collapse => Icon.Layers, _ => Icon.Exit,
            };
            labels.Add((dist, GetWorldToScreen(top, cam), icon, text, LevelItems.EventColor(t)));
        }
        var selected = EditorSession.Advanced ? new HashSet<Sel>() : Selection.ToHashSet();
        for (int i = 0; i < L.Boxes.Count; i++)
        {
            var b = L.Boxes[i];
            if (!(b.HasBehavior || b.Crumbles) || selected.Contains(new Sel(Kind.Box, i))) continue;
            var bb = b.Bounds();
            Add(b, new Vector3(bb.Center.X, bb.Max.Y + 0.3f, bb.Center.Z));
        }
        for (int i = 0; i < L.Decor.Count; i++)
        {
            var d = L.Decor[i];
            if (!d.HasBehavior || selected.Contains(new Sel(Kind.Decor, i))) continue;
            var bb = d.Bounds();
            Add(d, new Vector3(bb.Center.X, bb.Max.Y + 0.3f, bb.Center.Z));
        }
        foreach (var lb in labels.OrderByDescending(l => l.Dist).Take(40))
        {
            string text = Ui.Fit(lb.Text, 240, 13);
            float tw = Ui.Measure(text, 13) + 38;
            var r = new Rectangle(lb.At.X - tw / 2, lb.At.Y - 30, tw, 26);
            Ui.RoundFill(r, Theme.Fade(Theme.Note, 225 / 255f), 13f);
            Ui.RoundLine(r, Theme.Fade(lb.Color, 0.8f), 13f);
            DrawTriangle(new Vector2(lb.At.X - 5, r.Y + r.Height - 1), new Vector2(lb.At.X, r.Y + r.Height + 5), new Vector2(lb.At.X + 5, r.Y + r.Height - 1), Theme.Fade(Theme.Note, 225 / 255f));
            Ui.DrawIcon(lb.Icon, r.X + 16, r.Y + 13, 12, lb.Color);
            Ui.Text(text, r.X + 28, r.Y + 5, 13, Theme.Text);
        }
    }

    // ================================================================ camera buttons

    /// <summary>A compass rose that turns with the view (north is the level's +Z). Click it to go back to the start.</summary>
    void DrawCompass(Vector2 c, float radius)
    {
        var hit = new Rectangle(c.X - radius, c.Y - radius, radius * 2, radius * 2);
        Ui.Block(hit);
        bool hover = Ui.Hover(hit) && Vector2.Distance(Ui.Mouse, c) < radius;
        if (hover) Ui.Hint = "Compass: N points north in your level. Click it to go back to the player start";
        DrawCircle((int)c.X + 2, (int)c.Y + 3, radius + 2, Theme.Hex(0x000000, 50));
        DrawCircle((int)c.X, (int)c.Y, radius, hover ? Theme.Raised : Theme.Glass);
        DrawCircleLines((int)c.X, (int)c.Y, radius, Theme.GlassEdge);
        DrawCircleLines((int)c.X, (int)c.Y, radius - 5, Theme.Fade(Theme.GlassEdge, 0.6f));
        for (int k = 0; k < 32; k++)
        {
            float a = k * MathF.Tau / 32;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            DrawLineEx(c + d * (radius - 5), c + d * (radius - (k % 4 == 0 ? 10 : 7)), 1f, Theme.Fade(Theme.GlassEdge, 0.7f));
        }
        float yaw = EditorSession.Yaw;
        var north = new Vector2(MathF.Sin(yaw), -MathF.Cos(yaw));
        var east = new Vector2(-north.Y, north.X);
        void Point(Vector2 dir, float len, float wide, Color left, Color right)
        {
            Vector2 side = new(-dir.Y, dir.X);
            Vector2 tip = c + dir * len, a = c + side * wide, b = c - side * wide;
            DrawTriangle(tip, b, c, left);
            DrawTriangle(tip, c, a, right);
        }
        Color ink = Theme.GlassEdge, pale = Theme.Hex(0xC9AD78);
        foreach (var d in new[] { (north + east) / MathF.Sqrt(2), (east - north) / MathF.Sqrt(2), -(north + east) / MathF.Sqrt(2), (north - east) / MathF.Sqrt(2) })
            Point(d, radius * 0.55f, 4f, ink, pale);
        Point(east, radius - 12, 6f, ink, pale);
        Point(-north, radius - 12, 6f, ink, pale);
        Point(-east, radius - 12, 6f, ink, pale);
        Point(north, radius - 10, 6f, Theme.Accent, Theme.AccentDark);
        DrawCircle((int)c.X, (int)c.Y, 3f, Theme.Brass);
        var nPos = c + north * (radius + 9);
        Ui.Title("N", nPos.X - 6, nPos.Y - 13, 24, Theme.Accent);
        if (hover && Ui.Pressed) CameraButton("home");
    }

    void DrawCameraPad(int w, Rectangle dock)
    {
        const float pw = 5 * 42 + 10, ph = 50;
        float right = EditorSession.Advanced ? w - M - 384 - 12 : w - M;
        var r = new Rectangle(right - pw, dock.Y - 12 - ph, pw, ph);
        Ui.Block(r);
        Ui.Glass(r, 14f);
        DrawCompass(new Vector2(r.X + pw / 2, r.Y - 52), 44f);
        (int Icon, string What, string Hint)[] buttons =
        {
            (Icon.Left, "left", "Turn the view left (Q)"),
            (Icon.ChevronRight, "right", "Turn the view right (E)"),
            (Icon.Place, "in", "Zoom in (scroll up)"),
            (Icon.Minus, "out", "Zoom out (scroll down)"),
            (Icon.Home, "home", "Back to the player start"),
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            var br = new Rectangle(r.X + 5 + i * 42, r.Y + 5, 40, 40);
            Clickable["camera:" + buttons[i].What] = br;
            if (Ui.IconButton(br, buttons[i].Icon, "", Ui.Style.Ghost, buttons[i].Hint))
                CameraButton(buttons[i].What);
        }
    }

    // ================================================================ advanced mode: the list of everything

    void DrawOutlinerPanel(Rectangle area)
    {
        Ui.Block(area);
        Ui.Glass(area);
        DrawOutliner(new Rectangle(area.X + 4, area.Y + 4, area.Width - 8, area.Height - 8));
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

        var search = new Rectangle(area.X + 10, y, area.Width - 20, 30);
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
                if (hover) Ui.RoundFill(r, Theme.InkWash, 5f);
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
            else if (hover) Ui.RoundFill(r, Theme.InkWash, 5f);
            string name = LevelItems.Name(L, s);
            string shown = child ? DetailOf(name) : name;
            float ix = r.X + (child ? 38 : 0);
            DrawCircle((int)ix + 27, (int)(r.Y + rowH / 2 - 1), child ? 2.5f : 4f, LevelItems.KindColor(L, s));
            Ui.Text(Ui.Fit(shown, r.Width - (ix - r.X) - 46, 14), ix + 38, r.Y + 4, 14,
                    selected ? Theme.SelectionText : child ? Theme.Fade(Theme.Text, 0.85f) : Theme.Text, bold: !child);
            if (hover && Ui.Pressed)
            {
                double now = RelicEngine.Core.Clock.Now;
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
        if (rows.Count == 0) Ui.Text(outlinerFilter.Length > 0 ? "Nothing with that name." : "Empty. Add something from the bar below!", area.X + 16, listRect.Y + 6, 14, Theme.TextDim);
    }


    // ================================================================ advanced mode: every setting

    /// <summary>Advanced mode: every property of the selected thing (or of the level), with numbers.</summary>
    void DrawInspectorPanel(Rectangle panel)
    {
        Ui.Block(panel);
        Ui.Glass(panel);
        float RightW = panel.Width;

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

        DrawRectangle((int)panel.X + 10, (int)y - 4, (int)RightW - 20, 1, Theme.Border);
        y += 6;
        var body = new Rectangle(panel.X, y, RightW, panel.Y + panel.Height - y - 8);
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
                p => p.Name is not ("Boxes" or "Decor" or "Treasures" or "Glints" or "Guards" or "AmmoPickups" or "Foliage"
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
        if (hover) Ui.RoundFill(r, danger ? Theme.DangerWash : Theme.ButtonHover, 6f);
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


    // ================================================================ on top of the 3D view

    void DrawViewOverlay(Rectangle dock)
    {
        // The view is framed like an old map: the edges darken a little, toward sepia.
        int sw2 = GetScreenWidth(), sh = GetScreenHeight(), e = 110;
        Color burn = Theme.Fade(Theme.Burn, 0.16f), none = Theme.Fade(Theme.Burn, 0f);
        DrawRectangleGradientH(0, 0, e, sh, burn, none);
        DrawRectangleGradientH(sw2 - e, 0, e, sh, none, burn);
        DrawRectangleGradientV(0, 0, sw2, e, burn, none);
        DrawRectangleGradientV(0, sh - e, sw2, e, none, burn);
        DrawEventLabels();
        DrawReachLabel();

        // Name of what's under the mouse
        if (hovered is Sel hv && LevelItems.Exists(L, hv) && drag is Drag.None or Drag.Pending && !Ui.MouseOverUi && !looking
            && EditorSession.Tool != Tool.Stamp && !menuOpen)
        {
            bool erase = EditorSession.Tool == Tool.Erase;
            string name = (erase ? "Delete " : "") + LevelItems.Name(L, hv);
            float tw = Ui.Measure(name, 13) + 30;
            var tip = new Rectangle(Ui.Mouse.X + 18, Ui.Mouse.Y + 14, tw, 26);
            Ui.Shadow(tip, 13f, 6);
            Ui.RoundFill(tip, Theme.Fade(Theme.Note, 235 / 255f), 13f);
            DrawCircle((int)tip.X + 12, (int)tip.Y + 13, 4, erase ? Theme.Danger : LevelItems.KindColor(L, hv));
            Ui.Text(name, tip.X + 22, tip.Y + 5, 13, erase ? Theme.Danger : Theme.Text);
        }

        if (drag == Drag.Box)
        {
            var r = BoxRect();
            DrawRectangleRec(r, Theme.Fade(Theme.Accent, 0.10f));
            DrawRectangleLinesEx(r, 1f, Theme.Accent);
        }

        if (drag == Drag.Move || drag == Drag.Handle)
        {
            string text = dragVertical ? "Up and down" : drag == Drag.Handle ? "Resizing" : "Moving";
            if (EditorSession.Advanced) text += $"    {Ui.Format(dragApplied.X)}, {Ui.Format(dragApplied.Y)}, {Ui.Format(dragApplied.Z)}";
            float tw = Ui.Measure(text, 14, true) + 32;
            var r = new Rectangle((GetScreenWidth() - tw) / 2, M + 58, tw, 34);
            Ui.Shadow(r, 17f, 8);
            Ui.RoundFill(r, Theme.Fade(Theme.Note, 230 / 255f), 17f);
            Ui.RoundLine(r, Theme.Accent, 17f);
            Ui.Text(text, r.X + 16, r.Y + 8, 14, Theme.Accent, bold: true);
        }

        // (The compass by the camera buttons shows which way the view faces.)
    }
}
