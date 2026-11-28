using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>Pop-up windows: open, save as, new level, the whole game, level check, help.</summary>
public sealed partial class EditorScene
{
    enum Dialog { None, Open, SaveAs, New, Help, Game, Check, Level }
    Dialog dialog;
    string dialogText = "";
    GameConfigData? gameDraft;
    List<(string Text, Sel? Where, bool Serious)> problems = new();

    void OpenDialog(Dialog d, string text)
    {
        dialog = d;
        dialogText = text;
        if (d is Dialog.SaveAs or Dialog.New) Ui.StartTyping("dialog-name", text);
    }

    void OpenGameDialog()
    {
        var c = GameConfig.Current;
        gameDraft = new GameConfigData { Title = c.Title, StartLevel = c.StartLevel, Levels = c.Levels.ToList() };
        dialog = Dialog.Game;
    }

    void OpenCheckDialog()
    {
        problems = CheckLevel();
        dialog = Dialog.Check;
    }

    void DrawDialog(int w, int h)
    {
        DrawRectangle(0, 0, w, h, Theme.Hex(0x1A120A, 140));
        float dw = dialog switch { Dialog.Help => 680, Dialog.Game or Dialog.Check or Dialog.Level => 600, Dialog.New => 640, _ => 460 };
        float dh = dialog switch { Dialog.Level => L.WaterLevel != null ? 560 : 480, Dialog.Open => 500, Dialog.Help => 740, Dialog.New => 400, Dialog.Game => 560, Dialog.Check => problems.Count == 0 ? 200 : 520, _ => 190 };
        var box = new Rectangle((w - dw) / 2, (h - dh) / 2, dw, dh);
        Ui.Block(new Rectangle(0, 0, w, h));
        Ui.Paper(box);
        float x = box.X + 26, y = box.Y + 24, cw = dw - 52;
        bool close = Ui.IconButton(new Rectangle(box.X + dw - 44, box.Y + 14, 30, 30), Icon.Close, Ui.HasIcons ? "" : "×", Ui.Style.Ghost, "Close (Esc)")
                     || (IsKeyPressed(KeyboardKey.Escape) && !Ui.Typing && !Ui.PopupOpen);

        switch (dialog)
        {
            case Dialog.Open:
            {
                Ui.Title("Open a level", x, y - 8, 36, Theme.Text);
                y += 34;
                if (EditorSession.Dirty) { Ui.Text("Unsaved changes are kept in LevelBackups (autosave).", x, y, 13, Theme.Accent); y += 22; }
                foreach (string file in LevelFiles())
                {
                    var r = new Rectangle(x, y, cw, 34);
                    bool current = file == EditorSession.FileName;
                    if (Ui.Button(r, "", Ui.Style.Normal)) { OpenLevel(file); dialog = Dialog.None; return; }
                    Ui.DrawIcon(Icon.New, r.X + 18, r.Y + 17, 14, current ? Theme.Accent : Theme.TextDim);
                    Ui.Text(file, r.X + 36, r.Y + 8, 15, current ? Theme.Accent : Theme.Text, bold: current);
                    if (file == GameConfig.Current.StartLevel)
                    {
                        var tag = new Rectangle(r.X + r.Width - 92, r.Y + 8, 82, 18);
                        Ui.RoundFill(tag, Theme.AccentSoft, 9f);
                        Ui.Caps("first level", tag.X + 9, tag.Y + 4, Theme.Accent, 9);
                    }
                    y += 38;
                    if (y > box.Y + dh - 50) break;
                }
                break;
            }
            case Dialog.SaveAs:
            case Dialog.New:
            {
                bool isNew = dialog == Dialog.New;
                Ui.Title(isNew ? "New level" : "Save as", x, y - 8, 36, Theme.Text);
                y += 34;
                if (isNew)
                {
                    // Pick a world to start from
                    Ui.Caps("Start from", x, y, Theme.TextDim);
                    y += 20;
                    float sw = (cw - (Starts.Length - 1) * 10) / Starts.Length;
                    for (int i = 0; i < Starts.Length; i++)
                    {
                        var st = Starts[i];
                        var card = new Rectangle(x + i * (sw + 10), y, sw, 168);
                        bool sel = newStart == i, hov = Ui.Hover(card);
                        if (sel) Ui.RoundFill(new Rectangle(card.X - 3, card.Y - 3, card.Width + 6, card.Height + 6), Theme.AccentSoft, 11f);
                        Ui.RoundFill(card, hov || sel ? Theme.Raised : Theme.PanelAlt, 8f);
                        var pic = new Rectangle(card.X + 5, card.Y + 5, card.Width - 10, 70);
                        DrawLookSwatch(pic, st.Look, st.Name.Contains("sea"));
                        Ui.RoundLine(new Rectangle(pic.X - 2, pic.Y - 2, pic.Width + 4, pic.Height + 4), hov || sel ? Theme.Raised : Theme.PanelAlt, 6f, 3f);
                        Ui.Text(Ui.Fit(st.Name, card.Width - 16, 14), card.X + 9, card.Y + 82, 14, sel ? Theme.Accent : Theme.Text, bold: true);
                        float ly = card.Y + 102;
                        foreach (string line in Ui.Wrap(st.Description, card.Width - 18, 12).Take(4)) { Ui.Text(line, card.X + 9, ly, 12, Theme.TextDim); ly += 15; }
                        Ui.RoundLine(card, sel ? Theme.Accent : hov ? Theme.BorderLight : Theme.Border, 8f, sel ? 2f : 1f);
                        if (hov) Ui.Hint = st.Name + ": " + st.Description;
                        if (hov && Ui.Pressed) newStart = i;
                    }
                    y += 186;
                }
                Ui.Text(isNew ? "Name:" : "File name:", x, y + 6, 15, Theme.TextDim);
                if (Ui.TextField("dialog-name", new Rectangle(x + 90, y, cw - 90, 30), dialogText, out string typed)) dialogText = typed;
                y += 50;
                bool go = Ui.Button(new Rectangle(x + cw - 120, y, 120, 32), isNew ? "Create" : "Save", Ui.Style.Accent)
                          || (IsKeyPressed(KeyboardKey.Enter) && !Ui.Typing);
                if (Ui.Button(new Rectangle(x + cw - 250, y, 120, 32), "Cancel")) close = true;
                if (go && dialogText.Trim().Length > 0)
                {
                    if (isNew)
                    {
                        if (EditorSession.Dirty) Autosave();
                        OpenLevel("");
                        EditorSession.Level = MakeStart(newStart, dialogText.Trim());
                        Rebuild();
                        StartView(LevelLoader.ToVector3(L.PlayerSpawn));
                        EditorSession.FileName = Slug(dialogText) + ".json";
                        Save();
                    }
                    else
                    {
                        string name = dialogText.Trim();
                        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name = name[..^5];
                        EditorSession.FileName = Slug(name) + ".json";
                        Save();
                    }
                    dialog = Dialog.None;
                    return;
                }
                break;
            }
            case Dialog.Game:
                if (DrawGameDialog(box, x, y, cw)) close = true;
                break;
            case Dialog.Level:
                if (DrawLevelDialog(box, x, y, cw)) close = true;
                break;
            case Dialog.Check:
                if (DrawCheckDialog(box, x, y, cw)) close = true;
                break;
            case Dialog.Help:
            {
                Ui.Title("Welcome to the Relic level editor", x, y - 8, 36, Theme.Text);
                y += 40;
                (string, string)[] lines =
                {
                    ("1. Pick", "Find a picture in the bar at the bottom (the buttons above it change what kind of things you see)."),
                    ("2. Place", "Drag the picture into your level, or click it and then click in your level. It lands on top of whatever is under the mouse. R turns it. Right-click when you're done."),
                    ("3. Change it", "Click a thing. A bubble pops up: Climb, Solid, Invisible, Bigger, Smaller, Turn, Copy, Delete."),
                    ("4. Events", "The Story tab has Message, Checkpoint and Level end: see-through boxes that do something when the player walks in. A label above each one says what it does. Click it to change the words or the level, and press Test it to try it straight away."),
                    ("5. Move it", "Drag it: it slides over the ground and onto other things. Shift + drag lifts it up and down."),
                    ("6. Play", "Press Play (top right). Press F4 in the game to come back here."),
                    ("Looking around", "Drag empty ground to slide the view. Right-drag to turn it. Scroll to zoom. Or use the buttons bottom right (the house goes back to the start)."),
                    ("The map", "Bottom left: the whole level from above, north up. Click or drag on it to look there. M hides it."),
                    ("This level", "Click the level's name at the top: its name, opening line, water, and which way the player starts."),
                    ("Menu", "New, open and save, the level's look, the whole game. Advanced mode shows every setting with numbers."),
                };
                foreach (var (head, text) in lines)
                {
                    Ui.Text(head, x, y, 15, Theme.Accent, bold: true);
                    float ly = y;
                    foreach (string line in Ui.Wrap(text, cw - 150, 14))
                    {
                        Ui.Text(line, x + 150, ly, 14, Theme.Text);
                        ly += 19;
                    }
                    y = MathF.Max(y + 26, ly) + 10;
                }
                if (Ui.Button(new Rectangle(x + cw - 140, box.Y + dh - 52, 140, 34), "Got it", Ui.Style.Accent)) close = true;
                break;
            }
        }
        if (close) { dialog = Dialog.None; Ui.StopTyping(); }
    }

    // ---------------------------------------------------------------- the whole game

    /// <summary>The game's name, its first level and the order of levels (F6 and the menus use this order).</summary>
    bool DrawGameDialog(Rectangle box, float x, float y, float cw)
    {
        var g = gameDraft ??= new GameConfigData();
        Ui.Title("The game", x, y - 8, 36, Theme.Text);
        y += 30;
        Ui.Text("These settings are for the whole game, not just this level.", x, y, 13, Theme.TextDim);
        y += 30;

        Ui.Text("Name", x, y + 6, 15, Theme.TextDim);
        if (Ui.TextField("game-title", new Rectangle(x + 130, y, cw - 130, 30), g.Title, out string title, "The window title")) g.Title = title;
        y += 40;
        Ui.Text("First level", x, y + 6, 15, Theme.TextDim);
        Ui.Dropdown("game-start", new Rectangle(x + 130, y, cw - 130, 30), g.StartLevel, LevelFiles(), c => g.StartLevel = c,
                    "The level the game starts on");
        y += 48;

        Ui.SectionHeader(new Rectangle(x - 6, y, cw + 6, 24), "Level order");
        y += 30;
        for (int i = 0; i < g.Levels.Count; i++)
        {
            int k = i;
            var row = new Rectangle(x, y, cw, 30);
            Ui.RoundFill(row, Theme.PanelAlt, 6f);
            Ui.Text($"{i + 1}.", x + 8, y + 6, 15, Theme.TextDim);
            Ui.Text(g.Levels[i], x + 36, y + 6, 15, g.Levels[i] == g.StartLevel ? Theme.Accent : Theme.Text);
            if (Ui.IconButton(new Rectangle(x + cw - 96, y + 3, 28, 24), Icon.Up, "", Ui.Style.Ghost, "Earlier", k > 0))
                (g.Levels[k - 1], g.Levels[k]) = (g.Levels[k], g.Levels[k - 1]);
            if (Ui.IconButton(new Rectangle(x + cw - 64, y + 3, 28, 24), Icon.ChevronDown, "", Ui.Style.Ghost, "Later", k < g.Levels.Count - 1))
                (g.Levels[k + 1], g.Levels[k]) = (g.Levels[k], g.Levels[k + 1]);
            if (Ui.IconButton(new Rectangle(x + cw - 32, y + 3, 28, 24), Icon.Close, "", Ui.Style.Ghost, "Take it out of the order"))
            {
                g.Levels.RemoveAt(k);
                break;
            }
            y += 32;
        }
        var missing = LevelFiles().Where(f => !g.Levels.Contains(f)).ToArray();
        if (missing.Length > 0)
            Ui.Dropdown("game-add", new Rectangle(x, y + 4, 240, 30), "+ Add a level", missing, c => g.Levels.Add(c), "Put another level in the order");
        y += 44;

        bool done = false;
        if (Ui.Button(new Rectangle(x + cw - 130, box.Y + box.Height - 52, 130, 34), "Save", Ui.Style.Accent))
        {
            try
            {
                GameConfig.Save(g);
                Say("Saved the game settings (Content/game.json)", Theme.Good);
            }
            catch (Exception e)
            {
                Say("Couldn't save the game settings: " + e.Message, Theme.Danger);
            }
            done = true;
        }
        if (Ui.Button(new Rectangle(x + cw - 270, box.Y + box.Height - 52, 130, 34), "Cancel")) done = true;
        return done;
    }

    // ---------------------------------------------------------------- level check

    List<(string Text, Sel? Where, bool Serious)> CheckLevel()
    {
        var list = new List<(string, Sel?, bool)>();
        var levelFiles = LevelFiles();
        var models = ModelLibrary.Available();

        // The player needs something to stand on.
        Vector3 spawn = LevelLoader.ToVector3(L.PlayerSpawn);
        bool ground = world.Raycast(spawn + new Vector3(0, 1f, 0), -Vector3.UnitY, 6f, out _, out _, c => c.Solid);
        if (!ground) list.Add(("There's nothing solid under the player start: they'll fall.", new Sel(Kind.Spawn, 0), true));

        for (int i = 0; i < L.Boxes.Count; i++)
        {
            var b = L.Boxes[i];
            var s = new Sel(Kind.Box, i);
            Vector3 size = LevelLoader.ToVector3(b.Size);
            if (size.X <= 0.01f || size.Y <= 0.01f || size.Z <= 0.01f) list.Add(($"{LevelItems.Name(L, s)} has no size.", s, true));
            if (!string.IsNullOrEmpty(b.Model) && !models.Contains(b.Model)) list.Add(($"{LevelItems.Name(L, s)} uses a model that isn't there ({b.Model}).", s, true));
            if (!string.IsNullOrWhiteSpace(b.GoToLevel) && !levelFiles.Contains(b.GoToLevel)) list.Add(($"{LevelItems.Name(L, s)} goes to a level that doesn't exist ({b.GoToLevel}).", s, true));
            if (b.Hidden && !b.Solid && !b.HasBehavior) list.Add(($"{LevelItems.Name(L, s)} is invisible, not solid and does nothing.", s, false));
            if (b.Climbable && !b.Solid) list.Add(($"{LevelItems.Name(L, s)} is climbable but not solid, so it can't be grabbed.", s, false));
            if (LevelLoader.ToVector3(b.Position).Y < -80f) list.Add(($"{LevelItems.Name(L, s)} is far below the world.", s, false));
        }
        for (int i = 0; i < L.Decor.Count; i++)
        {
            var d = L.Decor[i];
            var s = new Sel(Kind.Decor, i);
            if (d.Shape == "model" && !string.IsNullOrEmpty(d.Model) && !models.Contains(d.Model)) list.Add(($"{LevelItems.Name(L, s)} uses a model that isn't there ({d.Model}).", s, true));
            if (LevelItems.UsesPoints(d.Shape) && d.Points.Count < 2) list.Add(($"{LevelItems.Name(L, s)} needs at least two points.", s, true));
            if (!string.IsNullOrWhiteSpace(d.GoToLevel) && !levelFiles.Contains(d.GoToLevel)) list.Add(($"{LevelItems.Name(L, s)} goes to a level that doesn't exist ({d.GoToLevel}).", s, true));
        }

        bool hasWater = L.WaterLevel != null;
        if (L.EnemyWaves != null)
        {
            if (!hasWater) list.Add(("Enemy boats need water (turn on Water in the level settings).", null, true));
            if (L.EnemyWaves.Lanes.Count == 0) list.Add(("Enemy boats have no routes to sail.", null, true));
            if (!L.Boxes.Any(b => b.Tag == L.EnemyWaves.BoardTag)) list.Add(($"Enemy boats board a box tagged \"{L.EnemyWaves.BoardTag}\", but there isn't one.", null, true));
        }
        if (L.RpgAmbush != null)
        {
            if (!hasWater) list.Add(("The RPG boat needs water.", new Sel(Kind.Rpg, 0), true));
            if (!levelFiles.Contains(L.RpgAmbush.NextLevel)) list.Add(($"The RPG boat leads to a level that doesn't exist ({L.RpgAmbush.NextLevel}).", new Sel(Kind.Rpg, 0), true));
        }
        if (L.RescuePlane != null)
        {
            if (!hasWater) list.Add(("The rescue plane needs water to land on.", new Sel(Kind.Plane, 0), true));
            if (L.RescuePlane.ApproachPath.Count < 2) list.Add(("The rescue plane's flight path needs at least two points.", new Sel(Kind.Plane, 0), true));
        }
        for (int i = 0; i < L.Guards.Count; i++)
        {
            var g = L.Guards[i];
            if (!EnemyTypes.All.Any(e => e.Name == g.Type)) list.Add(($"Enemy {i + 1} has an unknown type ({g.Type}).", new Sel(Kind.Guard, i), true));
        }
        if (EditorSession.FileName.Length > 0 && !GameConfig.Current.Levels.Contains(EditorSession.FileName))
            list.Add(("This level isn't in the game's level order (Game, top bar).", null, false));
        return list;
    }

    bool DrawCheckDialog(Rectangle box, float x, float y, float cw)
    {
        Ui.Title("Level check", x, y - 8, 36, Theme.Text);
        y += 34;
        if (problems.Count == 0)
        {
            Ui.DrawIcon(Icon.Tick, x + 8, y + 9, 16, Theme.Good);
            Ui.Text("No problems found. It's ready to play.", x + 26, y, 15, Theme.Good);
        }
        else
        {
            int serious = problems.Count(p => p.Serious);
            Ui.Text(serious > 0 ? $"{serious} problem{(serious == 1 ? "" : "s")} to fix" + (problems.Count > serious ? $", {problems.Count - serious} to look at" : "")
                                : $"{problems.Count} thing{(problems.Count == 1 ? "" : "s")} to look at", x, y, 14, Theme.TextDim);
            y += 28;
            foreach (var (text, where, isSerious) in problems.Take(12))
            {
                Ui.DrawIcon(isSerious ? Icon.Error : Icon.Warning, x + 7, y + 11, 14, isSerious ? Theme.Danger : Theme.Accent);
                float tw = cw - (where != null ? 90 : 20);
                float ly = y;
                foreach (string line in Ui.Wrap(text, tw, 14)) { Ui.Text(line, x + 18, ly + 2, 14, Theme.Text); ly += 18; }
                if (where is Sel s && Ui.Button(new Rectangle(x + cw - 64, y, 64, 26), "Show", hint: "Select it and fly there"))
                {
                    EditorSession.Selected = s;
                    FocusSelection();
                    return true;
                }
                y = MathF.Max(y + 30, ly + 10);
            }
        }
        if (Ui.Button(new Rectangle(x + cw - 250, box.Y + box.Height - 52, 120, 34), "Check again")) problems = CheckLevel();
        return Ui.Button(new Rectangle(x + cw - 120, box.Y + box.Height - 52, 120, 34), "Close", Ui.Style.Accent);
    }
}
