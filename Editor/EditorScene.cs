using System.Numerics;
using System.Text.Json;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The level editor. The 3D view in the middle shows the level exactly as the game draws it.
/// Left: tools, the Add palette (pictures of everything you can add) and the list of what's in the level.
/// Right: the inspector: every property of the selected thing (or of the level when nothing is selected).
///
/// Click a picture, then click in the world to place it (keep clicking to place more; Esc or right-click
/// to stop). Click things to select them (Shift: add to the selection, or drag a box around them), drag
/// to move (Shift: up/down), drag the colored cubes to resize, R to turn. F5 plays the level.
///
/// The code is split over a few files: this one (editing and tools), .View (3D drawing),
/// .Panels (toolbar, palette, outliner, inspector) and .Dialogs (open, save, game, check, help).
/// </summary>
public sealed partial class EditorScene : Scene
{

    Camera3D cam;
    static LevelData L => EditorSession.Level!;
    readonly PhysicsWorld world = new();
    readonly List<Collider> drawOnly = new();
    DecorRenderer? decor;
    TerrainRenderer? terrain;
    internal int TerrainTriangles => terrain?.Triangles ?? 0;
    WorldLighting? lighting;
    string lightingKey = "-";
    Water? water;
    string waterKey = "-";
    Color horizon, skyTop;
    readonly Inspector inspector;

    string status = "";
    Color statusColor = Theme.TextDim;
    float statusTimer;
    float autosaveTimer;
    bool looking;

    // Dragging in the 3D view
    enum Drag { None, Pending, Move, Handle, Box, Paint, Erase, Pan }
    Drag drag;
    Vector2 pressMouse;
    Vector3 dragStart, dragApplied, dragBase;
    bool dragVertical;
    float dragAxisStart;
    Handle? dragHandle;
    Vector3 dragPlanePoint;
    Vector3 lastPaint;
    Sel? hovered;

    // Stamping: where the thing under the mouse would go
    Vector3 stampPoint;
    bool stampValid;

    double lastClickTime;
    Sel? lastClicked;

    // Undo grouping: edits to the same field in quick succession are one undo step.
    string lastEditId = "";
    double lastEditTime;

    public EditorScene()
    {
        inspector = new Inspector(() => L, Edit);
        ClearColor = Theme.Viewport;
    }

    public override Camera3D Camera => cam;

    // ================================================================ setup

    public override void Load()
    {
        Ui.LoadFonts();
        if (Recorder.State == Recorder.Mode.Recording) Recorder.Stop();   // play ended: the next Play records afresh
        DecorRenderer.ShowHelpers = true;   // fill lights show as markers
        openedAt = Clock.Now;
        Input.LockCursor(false);
        DevTools.MenuOpen = false;
        if (EngineApp.Instance is { } app) app.TimeScale = 1f;
        string first = GameConfig.Current.StartLevel;
        if (EditorSession.Level == null) OpenLevel(LevelFiles().Contains(first) ? first : "");
        if (EditorSession.FirstRun && dialog == Dialog.None) dialog = Dialog.Help;
        EditorSession.FirstRun = false;
        UpdateCamera();
        Rebuild();
    }

    public override void Unload()
    {
        // Closing the window (or going to Play) with unsaved changes: keep a copy, so nothing is lost.
        if (EditorSession.Dirty && EditorSession.Level != null) Autosave();
        water?.Unload();
        lighting?.Unload();
        post?.Unload();
        DecorRenderer.ShowHelpers = false;
        base.Unload();
    }

    public static string[] LevelFiles()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, GameSettings.LevelFolder);
        var files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.json").Select(f => Path.GetFileName(f))
            : Enumerable.Empty<string>();
        return files.Concat(GameConfig.Current.Levels).Distinct().OrderBy(f => f).ToArray();
    }

    void OpenLevel(string file)
    {
        if (EditorSession.Level != null && EditorSession.Dirty) Autosave();
        try
        {
            EditorSession.Level = file.Length > 0 ? LevelLoader.Load(file) : NewLevel("Untitled");
            EditorSession.FileName = file;
            Say(file.Length > 0 ? $"Opened {file}" : "New level", Theme.Good);
        }
        catch (Exception e)
        {
            EditorSession.Level = NewLevel("Untitled");
            EditorSession.FileName = "";
            Say("Couldn't open " + file + ": " + e.Message, Theme.Danger);
        }
        EditorSession.Undo.Clear();
        EditorSession.Redo.Clear();
        EditorSession.Selected = null;
        EditorSession.Dirty = false;
        openGroups.Clear();
        seenGroups.Clear();
        Rebuild();
        glideReady = false;   // a new level: the view starts there, it doesn't fly in
        StartView(LevelLoader.ToVector3(EditorSession.Level.PlayerSpawn));
        if (file.Length > 0) CheckForUnsavedWork(file);
    }

    /// <summary>Puts the camera behind and above the player start, picking a side with a clear view.</summary>
    void StartView(Vector3 spawn)
    {
        Vector3 focus = spawn + new Vector3(0f, 1f, 0f);
        const float pitch = -0.55f;
        foreach (float dist in new[] { 18f, 12f, 8f })
            for (int k = 0; k < 8; k++)
            {
                float yaw = k * MathF.PI / 4f;
                var fwd = Dir(yaw, pitch);
                Vector3 pos = focus - fwd * dist;
                if (world.Raycast(focus, -fwd, dist + 0.5f, out _, out _, c => c.Visible)) continue;
                // Big scenery (trees, leaves, rocks) blocks the view too.
                if (L.Decor.Any(d => d.Bounds() is var bb && (bb.Max - bb.Min).Length() > 1.2f && !bb.Contains(focus)
                                     && bb.Raycast(focus, -fwd, out float t) && t < dist)) continue;
                LookAt(focus, dist, yaw, pitch);
                return;
            }
        LookAt(focus, 14f, 0f, -1.2f);   // boxed in everywhere: look down from above
    }

    void LookAt(Vector3 focus, float distance, float yaw, float pitch)
    {
        EditorSession.Focus = focus;
        EditorSession.Distance = distance;
        EditorSession.Yaw = yaw;
        EditorSession.Pitch = pitch;
        UpdateCamera();
    }

    static LevelData NewLevel(string name) => new()
    {
        Name = name,
        PlayerSpawn = new[] { 0f, 0f, 0f },
        SkyColor = "#B4C2A0",
        SkyTopColor = "#7FA0C0",
        Lighting = new LightingData { FogStart = 40f, FogEnd = 220f },
        Boxes =
        {
            new BoxData { Position = new[] { 0f, -0.5f, 0f }, Size = new[] { 40f, 1f, 40f }, Color = "#4A5236", Tag = "ground", Surface = "ground" },
        },
    };

    /// <summary>Rebuild what's drawn from the level data (after any change).</summary>
    void Rebuild()
    {
        horizon = MathUtil.ParseHexColor(L.SkyColor, Color.SkyBlue);
        skyTop = MathUtil.ParseHexColor(L.SkyTopColor ?? L.SkyColor, horizon);
        LevelLoader.BuildPhysics(L, world, drawOnly);
        decor = new DecorRenderer(L.TileMap == null ? L.Decor : L.Decor.Concat(L.TileMap.Dressing()).ToList(), horizon);
        RebuildFoliage();
        RebuildTerrain(force: false);

        string lk = L.Lighting == null ? "" : JsonSerializer.Serialize(L.Lighting) + L.SkyColor;
        if (lk != lightingKey)
        {
            lighting?.Unload();
            lighting = L.Lighting != null ? new WorldLighting(L.Lighting, horizon) : null;
            lightingKey = lk;
        }
        ModelShading.Configure(L.Lighting, horizon);
        if (L.Lighting != null) LightEngine.Configure(L);   // shadows, sky bounce, the torches and lamps placed in the level

        string wk = L.WaterLevel is float wl ? $"{wl}|{L.WaterDeepColor}|{L.WaterShallowColor}|{L.WaveScale}|{L.SkyColor}" : "";
        if (wk != waterKey)
        {
            water?.Unload();
            water = L.WaterLevel is float level
                ? new Water(level, MathUtil.ParseHexColor(L.WaterDeepColor, Color.DarkBlue),
                            MathUtil.ParseHexColor(L.WaterShallowColor, Color.Blue), horizon, L.WaveScale) { Scene = this }
                : null;
            waterKey = wk;
        }
        EditorSession.Selection.RemoveAll(s => !LevelItems.Exists(L, s));
    }

    // The drawn map's ground mesh is slow to build on big maps, so it's only rebuilt when the map itself
    // changed (not when a crate moves), and at most a few times a second while a brush stroke is going.
    long terrainKey = long.MinValue;
    double terrainBuiltAt = -10;
    bool terrainStale;
    internal int TerrainBuilds;

    static long MapKey(TileMapData? map)
    {
        if (map == null) return 0;
        unchecked
        {
            long k = 17 + (long)(map.CellSize * 1000) * 31 + (long)(map.BaseY * 1000) * 131;
            foreach (var c in map.Cells)
                foreach (int v in c) k = k * 1000003 + v;
            return k == long.MinValue ? 1 : k;
        }
    }

    void RebuildTerrain(bool force)
    {
        long key = MapKey(L.TileMap);
        if (key == terrainKey && !force) return;
        if (!force && painting && Clock.Now - terrainBuiltAt < 0.1)
        {
            terrainStale = true;   // drawn soon (Update), and for sure when the stroke ends
            return;
        }
        terrain = L.TileMap != null && L.TileMap.Cells.Count > 0 ? new TerrainRenderer(L.TileMap) : null;
        terrainKey = key;
        terrainBuiltAt = Clock.Now;
        terrainStale = false;
        TerrainBuilds++;
    }

    // ================================================================ editing, undo, saving

    /// <summary>Every change goes through here: one undo step (grouped per field), then a refresh.</summary>
    void Edit(string id, Action change)
    {
        double now = Clock.Now;
        if (id != lastEditId || now - lastEditTime > 0.8) PushUndo();
        lastEditId = id;
        lastEditTime = now;
        change();
        EditorSession.Dirty = true;
        Rebuild();
    }

    /// <summary>A change that's always its own undo step.</summary>
    void Change(Action change)
    {
        Edit("step" + Clock.Now, change);
        lastEditId = "";
    }

    void PushUndo()
    {
        EditorSession.Undo.Add(LevelLoader.Snapshot(L));
        if (EditorSession.Undo.Count > 200) EditorSession.Undo.RemoveAt(0);
        EditorSession.Redo.Clear();
    }

    void UndoStep(bool redo)
    {
        var from = redo ? EditorSession.Redo : EditorSession.Undo;
        var to = redo ? EditorSession.Undo : EditorSession.Redo;
        if (from.Count == 0) { Say(redo ? "Nothing to redo" : "Nothing to undo", Theme.TextDim); return; }
        to.Add(LevelLoader.Snapshot(L));
        EditorSession.Level = LevelLoader.FromSnapshot(from[^1]);
        from.RemoveAt(from.Count - 1);
        lastEditId = "";
        EditorSession.Dirty = true;
        Rebuild();
        Say(redo ? "Redo" : "Undo", Theme.TextDim);
    }

    void Save()
    {
        if (EditorSession.FileName.Length == 0) { OpenDialog(Dialog.SaveAs, Slug(L.Name) + ".json"); return; }
        try
        {
            var written = LevelLoader.Save(L, EditorSession.FileName);
            EditorSession.Dirty = false;
            // Saved: the safety copy isn't needed any more (and mustn't offer old changes next time).
            try { if (File.Exists(AutosavePath(EditorSession.FileName))) File.Delete(AutosavePath(EditorSession.FileName)); }
            catch (Exception) { }
            Say($"Saved {EditorSession.FileName}" + (written.Count > 1 ? " (to the game and to the project)" : ""), Theme.Good);
        }
        catch (Exception e)
        {
            Say("Save failed: " + e.Message, Theme.Danger);
        }
    }

    void Autosave()
    {
        try
        {
            LevelLoader.WriteTo(L, AutosavePath(EditorSession.FileName));
        }
        catch (Exception)
        {
            // Autosave is a safety net; it never interrupts editing.
        }
    }

    /// <summary>Where a level's unsaved changes are kept (LevelBackups/autosave_name.json).</summary>
    public static string AutosavePath(string fileName)
    {
        string root = LevelLoader.ProjectLevelFolder() is { } levels
            ? Directory.GetParent(levels)!.Parent!.FullName
            : AppContext.BaseDirectory;
        string name = fileName.Length > 0 ? Path.GetFileNameWithoutExtension(fileName) : "untitled";
        return Path.Combine(root, "LevelBackups", "autosave_" + name + ".json");
    }

    // ---------------------------------------------------------------- bring back unsaved changes

    string? recoverPath;
    LevelData? recoverLevel;
    DateTime recoverTime;

    /// <summary>
    /// After opening a level: if the editor closed (or crashed) with changes that were never saved, the
    /// autosave is newer than the level file and different from it. Then offer to bring them back.
    /// </summary>
    void CheckForUnsavedWork(string file)
    {
        recoverPath = null;
        recoverLevel = null;
        try
        {
            string auto = AutosavePath(file);
            if (!File.Exists(auto) || EditorSession.Declined.Contains(auto)) return;
            DateTime autoTime = File.GetLastWriteTime(auto);
            string levelPath = file.Length > 0 ? LevelLoader.PathFor(file) : "";
            if (levelPath.Length > 0 && File.Exists(levelPath) && autoTime <= File.GetLastWriteTime(levelPath).AddSeconds(2)) return;
            var saved = LevelLoader.FromSnapshot(File.ReadAllText(auto));
            if (LevelLoader.Snapshot(saved) == LevelLoader.Snapshot(L)) return;
            recoverPath = auto;
            recoverLevel = saved;
            recoverTime = autoTime;
            dialog = Dialog.Recover;
        }
        catch (Exception)
        {
            // A broken autosave is just ignored.
        }
    }

    void RecoverUnsavedWork(bool bringBack)
    {
        if (recoverPath == null) return;
        if (bringBack && recoverLevel != null)
        {
            PushUndo();   // Undo goes back to the saved level
            EditorSession.Level = recoverLevel;
            EditorSession.Dirty = true;
            lastEditId = "";
            Rebuild();
            Say("Your unsaved changes are back. Save (Ctrl+S) to keep them", Theme.Good);
        }
        else
        {
            // Keep the file (renamed, in LevelBackups) so nothing is lost, but don't ask about it again.
            try
            {
                string kept = Path.Combine(Path.GetDirectoryName(recoverPath)!,
                    Path.GetFileNameWithoutExtension(recoverPath).Replace("autosave_", "unsaved_") + $"_{recoverTime:yyyy-MM-dd_HH-mm-ss}.json");
                File.Move(recoverPath, kept, overwrite: true);
            }
            catch (Exception)
            {
                EditorSession.Declined.Add(recoverPath);
            }
            Say("Kept the saved level (the unsaved copy is in LevelBackups)", Theme.TextDim);
        }
        recoverPath = null;
        recoverLevel = null;
    }

    /// <summary>"12 minutes ago", "yesterday at 21:40"...</summary>
    static string Ago(DateTime when)
    {
        var span = DateTime.Now - when;
        if (span.TotalMinutes < 1.5) return "a minute ago";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} minutes ago";
        if (span.TotalHours < 2) return "an hour ago";
        if (when.Date == DateTime.Today) return $"today at {when:HH:mm}";
        if (when.Date == DateTime.Today.AddDays(-1)) return $"yesterday at {when:HH:mm}";
        return $"{when:d MMMM} at {when:HH:mm}";
    }

    static string Slug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        string s = new string(chars).Trim('_');
        while (s.Contains("__")) s = s.Replace("__", "_");
        return s.Length > 0 ? s : "level";
    }

    void Say(string text, Color color)
    {
        status = text;
        statusColor = color;
        statusTimer = 5f;
    }

    /// <summary>Test play starting at a spot (the Test it button on events).</summary>
    void PlayAt(Vector3 spot)
    {
        var data = LevelLoader.Clone(L);
        string file = EditorSession.FileName.Length > 0 ? EditorSession.FileName : "untitled.json";
        EngineApp.Instance?.ChangeScene(() => new GameScene(file, data, spot + new Vector3(0f, 0.1f, 0f), () => new EditorScene()));
    }

    void Play(bool fromHere)
    {
        Vector3? spawn = null;
        if (fromHere) spawn = CenterPoint() + new Vector3(0f, 0.1f, 0f);
        var data = LevelLoader.Clone(L);
        string file = EditorSession.FileName.Length > 0 ? EditorSession.FileName : "untitled.json";
        EngineApp.Instance?.ChangeScene(() => new GameScene(file, data, spawn, () => new EditorScene()));
    }

    // ================================================================ per frame

    Rectangle Viewport => new(0, 0, GetScreenWidth(), GetScreenHeight());

    public override void Update(float dt)
    {
        Ui.BeginFrame();
        statusTimer -= dt;
        water?.Update(dt);
        MakeThumbnails();
        if (terrainStale && (!painting || Clock.Now - terrainBuiltAt >= 0.1)) RebuildTerrain(force: true);

        autosaveTimer += dt;
        if (autosaveTimer > 60f)
        {
            autosaveTimer = 0f;
            if (EditorSession.Dirty) Autosave();
        }

        bool overUi = Ui.MouseOverUi || !CheckCollisionPointRec(Ui.Mouse, Viewport) || dialog != Dialog.None;
        CameraControls(dt, overUi);
        if (!Ui.Typing && dialog == Dialog.None) Shortcuts();
        if (dialog == Dialog.None) ViewportMouse(overUi);
        PickCursor(overUi);
        UpdateWindowTitle();
        base.Update(dt);
    }

    /// <summary>Makes a few palette pictures per frame until the bar (or the search results) has them all.</summary>
    void MakeThumbnails()
    {
        int made = 0;
        var shown = FindQuery.Length > 0 ? FindResults()
                  : Palette.For(EditorSession.PaletteTab, L).Select(e => (EditorSession.PaletteTab, e)).ToList();
        foreach (var (tab, entry) in shown)
        {
            string key = ThumbKey(tab, entry);
            if (Thumbnails.TryGet(key, out _)) continue;
            Thumbnails.Render(key, entry);
            if (++made >= 3) break;
        }
        if (made > 0) ModelShading.Configure(L.Lighting, horizon); // pictures use their own lighting
    }

    static string ThumbKey(int tab, PaletteEntry e) => tab + ":" + e.Title;

    // ---------------------------------------------------------------- Find: type to find anything to add

    string findQuery = "";
    string findCachedFor = "\0";
    double findCachedAt;
    List<(int Tab, PaletteEntry Entry)> findCache = new();

    /// <summary>What's typed in the Find box (live, while typing).</summary>
    string FindQuery => (Ui.Focus == "dock-find" ? Ui.Buffer : findQuery).Trim();

    /// <summary>Everything in every tab whose name or description has all the typed words in it, best matches first.</summary>
    List<(int Tab, PaletteEntry Entry)> FindResults()
    {
        string q = FindQuery;
        if (q == findCachedFor && Clock.Now - findCachedAt < 1.0) return findCache;
        findCachedFor = q;
        findCachedAt = Clock.Now;
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(int Tab, PaletteEntry Entry, int Score)>();
        for (int tab = 0; tab < Palette.Tabs.Length; tab++)
            foreach (var e in Palette.For(tab, L))
            {
                // A word matches anywhere in the name, or as a whole word in the description ("rock" finds
                // "rocks" but not "rocket").
                var described = (e.Description + " " + Palette.Tabs[tab]).Split(' ', ',', '.', '(', ')', ':', ';', '/');
                bool Matches(string w) => e.Title.Contains(w, StringComparison.OrdinalIgnoreCase)
                    || described.Any(d => d.Equals(w, StringComparison.OrdinalIgnoreCase) || d.Equals(w + "s", StringComparison.OrdinalIgnoreCase)
                                          || d.Equals(w + "es", StringComparison.OrdinalIgnoreCase));
                if (!words.All(Matches)) continue;
                int score = e.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0
                          : e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                if (!found.Any(f => f.Entry.Title == e.Title)) found.Add((tab, e, score));
            }
        findCache = found.OrderBy(f => f.Score).Select(f => (f.Tab, f.Entry)).ToList();
        return findCache;
    }

    /// <summary>Picks a thing to place (from the bar or from Find): its tab becomes the current one.</summary>
    void Arm(int tab, PaletteEntry e)
    {
        EditorSession.PaletteTab = tab;
        EditorSession.StampTitle = e.Title;
        SetTool(Tool.Stamp);
        armTime = Clock.Now;
        stampTurn = 0;
    }

    // ================================================================ camera (like a map: it always looks down at the level)

    const float MinPitch = -1.45f, MaxPitch = -0.12f;   // never below the horizon, never upside down

    void UpdateCamera()
    {
        EditorSession.Pitch = Math.Clamp(EditorSession.Pitch, MinPitch, MaxPitch);
        EditorSession.Distance = Math.Clamp(EditorSession.Distance, 2.5f, 300f);
        EditorSession.CameraPosition = EditorSession.Focus - Forward * EditorSession.Distance;
        // What's drawn glides toward where the view was told to go (see Polish).
        if (CameraDirect) GlideCamera(0f);
        cam = new Camera3D(glideFocus - Dir(glideYaw, glidePitch) * glideDistance, glideFocus, Vector3.UnitY, 60f, CameraProjection.Perspective);
    }

    static Vector3 Dir(float yaw, float pitch) => new(
        MathF.Cos(pitch) * MathF.Sin(yaw),
        MathF.Sin(pitch),
        MathF.Cos(pitch) * MathF.Cos(yaw));

    static Vector3 Forward => Dir(EditorSession.Yaw, EditorSession.Pitch);

    /// <summary>
    /// Right-drag turns around the point you're looking at. Drag empty ground (or middle-drag) slides the
    /// view like a map. The wheel zooms toward the mouse. W A S D / arrows slide, Q / E turn.
    /// </summary>
    void CameraControls(float dt, bool overUi)
    {
        if (Ui.RightPressed && !overUi)
        {
            looking = true;
            pressRight = Ui.Mouse;
            rightMoved = false;
        }
        if (looking && !Ui.RightDown)
        {
            looking = false;
            // A right-click without dragging puts the current tool away (back to the Hand).
            if (!rightMoved && EditorSession.Tool != Tool.Select) SetTool(Tool.Select);
        }
        if (looking)
        {
            Vector2 d = Ui.MouseDelta;
            if (Vector2.Distance(Ui.Mouse, pressRight) > 3f) rightMoved = true;
            EditorSession.Yaw -= d.X * 0.006f;
            EditorSession.Pitch -= d.Y * 0.005f;
        }

        // Middle-drag (or Space + drag) slides the view, whatever the tool.
        if ((IsMouseButtonPressed(MouseButton.Middle) || (Ui.Pressed && IsKeyDown(KeyboardKey.Space) && !Ui.Typing)) && !overUi) StartPan();
        if (drag == Drag.Pan && !Ui.Down && !IsMouseButtonDown(MouseButton.Middle)) drag = Drag.None;
        if (drag == Drag.Pan) PanUpdate();

        // Wheel: zoom toward what's under the mouse.
        if (!overUi && Ui.Wheel != 0f)
        {
            float old = EditorSession.Distance;
            float next = Math.Clamp(old * MathF.Pow(0.82f, Ui.Wheel), 2.5f, 300f);
            if (SurfaceUnder(Ui.Mouse, out Vector3 under))
                EditorSession.Focus += (under - EditorSession.Focus) * (1f - next / old);
            EditorSession.Distance = next;
        }

        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        if (!Ui.Typing && !ctrl && dialog == Dialog.None)
        {
            var flatFwd = new Vector3(MathF.Sin(EditorSession.Yaw), 0f, MathF.Cos(EditorSession.Yaw));
            var flatRight = Vector3.Normalize(Vector3.Cross(flatFwd, Vector3.UnitY));
            Vector3 move = Vector3.Zero;
            if (IsKeyDown(KeyboardKey.W) || IsKeyDown(KeyboardKey.Up)) move += flatFwd;
            if (IsKeyDown(KeyboardKey.S) || IsKeyDown(KeyboardKey.Down)) move -= flatFwd;
            if (IsKeyDown(KeyboardKey.D) || IsKeyDown(KeyboardKey.Right)) move += flatRight;
            if (IsKeyDown(KeyboardKey.A) || IsKeyDown(KeyboardKey.Left)) move -= flatRight;
            float fast = IsKeyDown(KeyboardKey.LeftShift) ? 2.5f : 1f;
            if (move != Vector3.Zero) EditorSession.Focus += Vector3.Normalize(move) * MathF.Max(6f, EditorSession.Distance * 1.1f) * fast * dt;
            if (IsKeyDown(KeyboardKey.Q)) EditorSession.Yaw += 1.8f * dt;
            if (IsKeyDown(KeyboardKey.E)) EditorSession.Yaw -= 1.8f * dt;
        }
        GlideCamera(dt);
        UpdateCamera();
    }

    float panPlaneY;
    Vector3 panGrab;

    void StartPan()
    {
        panPlaneY = SurfaceUnder(Ui.Mouse, out Vector3 p) ? p.Y : EditorSession.Focus.Y;
        panGrab = GroundAt(Ui.Mouse, panPlaneY) ?? EditorSession.Focus;
        drag = Drag.Pan;
    }

    /// <summary>Keeps the grabbed bit of ground under the mouse while you drag.</summary>
    void PanUpdate()
    {
        if (GroundAt(Ui.Mouse, panPlaneY) is not Vector3 now) return;
        Vector3 d = panGrab - now;
        EditorSession.Focus += new Vector3(d.X, 0f, d.Z);
        UpdateCamera();
    }

    Vector3? GroundAt(Vector2 screen, float y)
    {
        Ray ray = GetScreenToWorldRay(screen, cam);
        if (MathF.Abs(ray.Direction.Y) < 1e-3f) return null;
        float t = (y - ray.Position.Y) / ray.Direction.Y;
        return t > 0f && t < 2000f ? ray.Position + ray.Direction * t : null;
    }

    /// <summary>The on-screen camera buttons.</summary>
    void CameraButton(string what)
    {
        switch (what)
        {
            case "left": EditorSession.Yaw += MathF.PI / 4f; break;
            case "right": EditorSession.Yaw -= MathF.PI / 4f; break;
            case "in": EditorSession.Distance *= 0.7f; break;
            case "out": EditorSession.Distance /= 0.7f; break;
            case "home": StartView(LevelLoader.ToVector3(L.PlayerSpawn)); break;
        }
        UpdateCamera();
    }

    Vector2 pressRight;
    bool rightMoved;

    void Shortcuts()
    {
        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        bool shift = IsKeyDown(KeyboardKey.LeftShift) || IsKeyDown(KeyboardKey.RightShift);
        if (ctrl && IsKeyPressed(KeyboardKey.S)) Save();
        if ((ctrl && IsKeyPressed(KeyboardKey.F)) || (!ctrl && IsKeyPressed(KeyboardKey.Slash)))
        {
            if (EditorSession.Tool == Tool.Draw) SetTool(Tool.Select);
            Ui.StartTyping("dock-find", findQuery);
            while (GetCharPressed() > 0) { }   // the "/" itself isn't part of the search
        }
        if (ctrl && IsKeyPressed(KeyboardKey.Z)) UndoStep(redo: shift);
        if (ctrl && IsKeyPressed(KeyboardKey.Y)) UndoStep(redo: true);
        if (ctrl && IsKeyPressed(KeyboardKey.D)) DuplicateSelection();
        if (ctrl && IsKeyPressed(KeyboardKey.C)) CopySelection();
        if (ctrl && IsKeyPressed(KeyboardKey.V)) Paste();
        if (ctrl && IsKeyPressed(KeyboardKey.A)) { EditorSession.Selection.Clear(); EditorSession.Selection.AddRange(LevelItems.All(L).Where(s => s.Kind != Kind.Spawn)); }
        if (IsKeyPressed(KeyboardKey.Delete) || IsKeyPressed(KeyboardKey.Backspace)) DeleteSelection();
        if (!ctrl && IsKeyPressed(KeyboardKey.F)) FocusSelection();
        if (!ctrl && IsKeyPressed(KeyboardKey.R))
        {
            if (EditorSession.Tool == Tool.Stamp) stampTurn = (stampTurn + 1) % 4;
            else TurnSelection();
        }
        if (IsKeyPressed(KeyboardKey.F5)) Play(fromHere: shift);
        if (IsKeyPressed(KeyboardKey.Escape) && !Ui.PopupOpen && !Ui.Typing)
        {
            if (menuOpen) menuOpen = false;
            else if (EditorSession.Tool != Tool.Select) SetTool(Tool.Select);
            else EditorSession.Selected = null;
        }
        if (!ctrl && IsKeyPressed(KeyboardKey.G)) EditorSession.ShowGrid = !EditorSession.ShowGrid;
        if (!ctrl && IsKeyPressed(KeyboardKey.M)) EditorSession.ShowMap = !EditorSession.ShowMap;
        if (!ctrl && IsKeyPressed(KeyboardKey.L))
        {
            EditorSession.FinalLook = !EditorSession.FinalLook;
            Say(EditorSession.FinalLook ? "Final look: the game's ambient occlusion, bloom, sun shafts and tone mapping (L)" : "Final look off (L)", Theme.TextDim);
        }
        if (!ctrl && IsKeyPressed(KeyboardKey.One)) SetTool(Tool.Select);
        if (!ctrl && IsKeyPressed(KeyboardKey.Two) && EditorSession.StampTitle.Length > 0) SetTool(Tool.Stamp);
        if (!ctrl && IsKeyPressed(KeyboardKey.Three)) SetTool(Tool.Erase);
        if (!ctrl && IsKeyPressed(KeyboardKey.Four)) SetTool(Tool.Foliage);
        if (EditorSession.Tool == Tool.Foliage) FoliageShortcuts();
        if (EditorSession.Tool == Tool.Draw && (IsKeyPressed(KeyboardKey.LeftBracket) || IsKeyPressed(KeyboardKey.RightBracket)))
        {
            int k = Array.IndexOf(BrushSizes, EditorSession.BrushSize);
            k = Math.Clamp((k < 0 ? 0 : k) + (IsKeyPressed(KeyboardKey.RightBracket) ? 1 : -1), 0, BrushSizes.Length - 1);
            EditorSession.BrushSize = BrushSizes[k];
            Say($"Brush: {EditorSession.BrushSize} square{(EditorSession.BrushSize == 1 ? "" : "s")} across", Theme.TextDim);
        }
    }

    void SetTool(Tool tool)
    {
        EditorSession.Tool = tool;
        drag = Drag.None;
        if (tool == Tool.Stamp) armTime = Clock.Now;
        if (tool == Tool.Draw)
        {
            // Look down at the level, like a map on a table.
            if (EditorSession.Pitch > -1.0f) EditorSession.Pitch = -1.2f;
            UpdateCamera();
        }
    }

    PaletteEntry? StampEntry => EditorSession.Tool == Tool.Stamp
        ? Palette.For(EditorSession.PaletteTab, L).FirstOrDefault(e => e.Title == EditorSession.StampTitle)
        : null;

    // ================================================================ selection actions

    IEnumerable<Sel> Selection => EditorSession.Selection.Where(s => LevelItems.Exists(L, s));

    void DuplicateSelection()
    {
        var sel = Selection.ToList();
        if (sel.Count == 0) return;
        float step = EditorSession.Snap ? MathF.Max(EditorSession.SnapStep, 1f) : 1f;
        var copies = new List<Sel>();
        Change(() =>
        {
            foreach (var s in sel)
                if (LevelItems.Duplicate(L, s, new Vector3(step, 0f, 0f)) is Sel c) copies.Add(c);
        });
        if (copies.Count > 0)
        {
            EditorSession.Selection.Clear();
            EditorSession.Selection.AddRange(copies);
            FxFor(copies, gone: false);
            Say(copies.Count == 1 ? "Copied" : $"Copied {copies.Count} things", Theme.TextDim);
        }
        else Say("That's one of a kind (it can't be copied)", Theme.TextDim);
    }

    void DeleteSelection()
    {
        var sel = Selection.ToList();
        if (sel.Count == 0) return;
        if (sel.All(s => !LevelItems.CanDelete(s))) { Say("The player start can't be deleted (move it instead)", Theme.TextDim); return; }
        int n = sel.Count(LevelItems.CanDelete);
        FxFor(sel.Where(LevelItems.CanDelete), gone: true);
        Change(() => LevelItems.DeleteAll(L, sel));
        EditorSession.Selected = null;
        Say(n == 1 ? "Deleted" : $"Deleted {n} things", Theme.TextDim);
    }

    void TurnSelection()
    {
        var sel = Selection.ToList();
        if (sel.Count == 0) return;
        bool any = false;
        Change(() => { foreach (var s in sel) any |= LevelItems.Rotate(L, s); });
        Say(any ? "Turned a quarter turn" : "That doesn't turn", Theme.TextDim);
    }

    void FocusSelection()
    {
        var sel = Selection.ToList();
        if (sel.Count == 0) return;
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var s in sel)
        {
            var b = LevelItems.Bounds(L, s);
            mn = Vector3.Min(mn, b.Min);
            mx = Vector3.Max(mx, b.Max);
        }
        Vector3 c = (mn + mx) * 0.5f;
        float r = MathF.Max(2f, (mx - mn).Length() * 0.6f);
        EditorSession.Focus = c;
        EditorSession.Distance = Math.Clamp(r * 2.4f, 4f, 250f);
        UpdateCamera();
    }

    /// <summary>Drops the selection onto whatever is under it (or the water / ground level).</summary>
    void DropSelection()
    {
        var sel = Selection.ToList();
        if (sel.Count == 0) return;
        Change(() =>
        {
            foreach (var s in sel)
            {
                var b = LevelItems.Bounds(L, s);
                Vector3 bottom = new((b.Min.X + b.Max.X) / 2, b.Min.Y, (b.Min.Z + b.Max.Z) / 2);
                float best = float.MinValue;
                for (int i = 0; i < L.Boxes.Count; i++)
                {
                    if (s.Kind == Kind.Box && s.Index == i) continue;
                    if (!L.Boxes[i].Solid) continue;
                    var c = L.Boxes[i].Bounds();
                    if (bottom.X < c.Min.X || bottom.X > c.Max.X || bottom.Z < c.Min.Z || bottom.Z > c.Max.Z) continue;
                    if (c.Max.Y <= bottom.Y + 0.01f && c.Max.Y > best) best = c.Max.Y;
                }
                if (best == float.MinValue) best = L.WaterLevel ?? 0f;
                LevelItems.Move(L, s, new Vector3(0f, best - b.Min.Y, 0f));
            }
        });
    }

    /// <summary>Copies the selection (Ctrl+C) into a little level of its own.</summary>
    void CopySelection()
    {
        var sel = Selection.Where(s => s.Kind is not (Kind.Spawn or Kind.Rpg or Kind.Plane or Kind.Lane)).ToList();
        if (sel.Count == 0) return;
        var clip = new LevelData();
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var s in sel)
        {
            var b = LevelItems.Bounds(L, s);
            mn = Vector3.Min(mn, b.Min);
            mx = Vector3.Max(mx, b.Max);
            switch (s.Kind)
            {
                case Kind.Box: clip.Boxes.Add(LevelLoader.CloneItem(L.Boxes[s.Index])); break;
                case Kind.Decor: clip.Decor.Add(LevelLoader.CloneItem(L.Decor[s.Index])); break;
                case Kind.Glint: clip.Glints.Add((float[])L.Glints[s.Index].Clone()); break;
                case Kind.Treasure: clip.Treasures.Add((float[])L.Treasures[s.Index].Clone()); break;
                case Kind.Guard: clip.Guards.Add(LevelLoader.CloneItem(L.Guards[s.Index])); break;
                case Kind.Ammo: clip.AmmoPickups.Add((float[])L.AmmoPickups[s.Index].Clone()); break;
            }
        }
        EditorSession.Clipboard = clip;
        EditorSession.ClipboardAnchor = new Vector3((mn.X + mx.X) / 2, mn.Y, (mn.Z + mx.Z) / 2);
        Say(sel.Count == 1 ? "Copied (Ctrl+V pastes it where the mouse is)" : $"Copied {sel.Count} things (Ctrl+V pastes them where the mouse is)", Theme.TextDim);
    }

    /// <summary>Pastes the copied things on the surface under the mouse (or the middle of the view).</summary>
    void Paste()
    {
        if (EditorSession.Clipboard is not LevelData clip) return;
        Vector3 at = CheckCollisionPointRec(Ui.Mouse, Viewport) && SurfaceUnder(Ui.Mouse, out Vector3 p) ? p : CenterPoint();
        Vector3 offset = at - EditorSession.ClipboardAnchor;
        var pasted = new List<Sel>();
        Change(() =>
        {
            var copy = LevelLoader.Clone(clip);
            foreach (var b in copy.Boxes) { L.Boxes.Add(b); pasted.Add(new Sel(Kind.Box, L.Boxes.Count - 1)); }
            foreach (var d in copy.Decor) { L.Decor.Add(d); pasted.Add(new Sel(Kind.Decor, L.Decor.Count - 1)); }
            foreach (var g in copy.Glints) { L.Glints.Add(g); pasted.Add(new Sel(Kind.Glint, L.Glints.Count - 1)); }
            foreach (var t in copy.Treasures) { L.Treasures.Add(t); pasted.Add(new Sel(Kind.Treasure, L.Treasures.Count - 1)); }
            foreach (var g in copy.Guards) { L.Guards.Add(g); pasted.Add(new Sel(Kind.Guard, L.Guards.Count - 1)); }
            foreach (var a in copy.AmmoPickups) { L.AmmoPickups.Add(a); pasted.Add(new Sel(Kind.Ammo, L.AmmoPickups.Count - 1)); }
            foreach (var s in pasted) LevelItems.Move(L, s, offset);
        });
        EditorSession.Selection.Clear();
        EditorSession.Selection.AddRange(pasted);
        FxFor(pasted, gone: false);
        Say(pasted.Count == 1 ? "Pasted" : $"Pasted {pasted.Count} things", Theme.TextDim);
    }

    /// <summary>Sets a property on every selected thing that has it (the quick switches in the inspector).</summary>
    void SetOnSelection(Action<ThingData> set)
    {
        var things = Selection.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().ToList();
        if (things.Count == 0) return;
        Change(() => { foreach (var t in things) set(t); });
    }

    void Place(PaletteEntry entry, Vector3 at, bool addToSelection)
    {
        List<Sel> added = new();
        Edit("place", () => added = entry.Add(L, at));
        lastEditId = "";
        if (!addToSelection) EditorSession.Selection.Clear();
        EditorSession.Selection.AddRange(added);
        FxFor(added, gone: false);
    }

    // ================================================================ picking and dragging

    /// <summary>A big, low, flat box: the level's ground (it can still be changed in Advanced mode).</summary>
    static bool IsGround(BoxData b) => b.Size[0] * b.Size[2] >= 900f && b.Size[1] <= 2f;

    (Sel? Sel, float Distance, Vector3 Point) Pick(Ray ray)
    {
        Sel? best = null;
        float bestDist = float.MaxValue, bestSize = float.MaxValue;
        Vector3 point = Vector3.Zero;
        foreach (var s in LevelItems.All(L))
        {
            if (s.Kind == Kind.Box && L.Boxes[s.Index].Hidden && !EditorSession.ShowCollision) continue;
            // Simple mode: the ground is the floor, not a thing; clicking it slides the view instead of grabbing it.
            if (!EditorSession.Advanced && s.Kind == Kind.Box && IsGround(L.Boxes[s.Index])) continue;
            var b = LevelItems.Bounds(L, s);
            var hit = GetRayCollisionBox(ray, b);
            if (!hit.Hit) continue;
            float size = (b.Max - b.Min).LengthSquared();
            // Nearest wins; when two are about as near, the smaller one wins (so things on a big box are pickable).
            if (hit.Distance < bestDist - 0.3f || (hit.Distance < bestDist + 0.3f && size < bestSize))
            {
                best = s;
                bestDist = hit.Distance;
                bestSize = size;
                point = hit.Point;
            }
        }
        return (best, bestDist, point);
    }

    /// <summary>The surface point under a screen position: solid level boxes, else the water / ground plane.</summary>
    bool SurfaceUnder(Vector2 screen, out Vector3 point) => SurfaceUnder(screen, out point, null);

    /// <summary>Same, ignoring things with these bounds (the things being dragged).</summary>
    bool SurfaceUnder(Vector2 screen, out Vector3 point, List<BoundingBox>? skip, bool snap = true)
    {
        Ray ray = GetScreenToWorldRay(screen, cam);
        float best = float.MaxValue;
        point = Vector3.Zero;
        foreach (var c in world.Colliders)
        {
            if (c.Style == LedgeLips.Style) continue;   // lips are a look, not something to place things on
            if (skip != null && skip.Any(b => Vector3.Distance(b.Min, c.Bounds.Min) < 0.01f && Vector3.Distance(b.Max, c.Bounds.Max) < 0.01f)) continue;
            var hit = GetRayCollisionBox(ray, new BoundingBox(c.Bounds.Min, c.Bounds.Max));
            if (hit.Hit && hit.Distance < best) { best = hit.Distance; point = hit.Point; }
        }
        float floor = L.WaterLevel ?? 0f;
        if (ray.Direction.Y < -1e-3f)
        {
            float t = (floor - ray.Position.Y) / ray.Direction.Y;
            if (t > 0f && t < best && t < 600f) { best = t; point = ray.Position + ray.Direction * t; }
        }
        if (best == float.MaxValue) return false;
        if (snap && EditorSession.Snap) { point.X = SnapValue(point.X); point.Z = SnapValue(point.Z); }
        return true;
    }

    /// <summary>Where Play from here starts: the surface in the middle of the view.</summary>
    Vector3 CenterPoint()
    {
        var vp = Viewport;
        var c = new Vector2(vp.X + vp.Width / 2, vp.Y + vp.Height / 2);
        return SurfaceUnder(c, out Vector3 p) ? p : cam.Position + Forward * 10f;
    }

    void ViewportMouse(bool overUi)
    {
        if (looking) return;
        Ray ray = GetScreenToWorldRay(Ui.Mouse, cam);
        hovered = overUi || drag is Drag.Move or Drag.Handle ? hovered : Pick(ray).Sel;
        bool shift = IsKeyDown(KeyboardKey.LeftShift);
        stampValid = !overUi && SurfaceUnder(Ui.Mouse, out stampPoint);

        if (drag == Drag.Pan) return;   // sliding the view, not editing
        switch (EditorSession.Tool)
        {
            case Tool.Stamp:
                StampMouse(overUi);
                return;
            case Tool.Erase:
                EraseMouse(overUi);
                return;
            case Tool.Draw:
                DrawMouse(overUi);
                return;
            case Tool.Foliage:
                FoliageMouse(overUi);
                return;
        }

        if (Ui.Pressed && !overUi)
        {
            // Grab a handle of the selected thing?
            if (EditorSession.Advanced && EditorSession.Selection.Count == 1 && EditorSession.Selected is Sel sel && LevelItems.Exists(L, sel))
                foreach (var h in LevelItems.Handles(L, sel))
                {
                    Vector2 sp = GetWorldToScreen(h.Position, cam);
                    if (Vector2.Distance(sp, Ui.Mouse) < 11f && InFront(h.Position))
                    {
                        drag = Drag.Handle;
                        dragHandle = h;
                        dragApplied = Vector3.Zero;
                        dragBase = Vector3.Zero;
                        dragPlanePoint = h.Position;
                        dragVertical = shift;
                        if (h.Axis != Vector3.Zero) dragAxisStart = AxisParam(ray, h.Position, h.Axis);
                        else dragStart = PlaneHit(ray, dragPlanePoint, dragVertical);
                        PushUndo();
                        lastEditId = "";
                        return;
                    }
                }

            var (picked, _, point) = Pick(ray);
            if (picked is Sel p)
            {
                double now = Clock.Now;
                bool doubleClick = lastClicked == p && now - lastClickTime < 0.35;
                lastClicked = p;
                lastClickTime = now;

                if (shift)
                {
                    // Shift-click adds to (or takes out of) the selection.
                    if (!EditorSession.Selection.Remove(p)) EditorSession.Selection.Add(p);
                    return;
                }
                if (!EditorSession.Selection.Contains(p)) EditorSession.Selected = p;
                else { EditorSession.Selection.Remove(p); EditorSession.Selection.Add(p); } // make it the main one
                if (doubleClick) FocusSelection();

                drag = Drag.Pending;
                pressMouse = Ui.Mouse;
                dragPlanePoint = point;
                dragVertical = false;
                dragStart = PlaneHit(ray, point, false);
                dragApplied = Vector3.Zero;
                dragBase = Vector3.Zero;
            }
            else if (shift)
            {
                // Shift + drag on empty space: a box to select several things.
                drag = Drag.Box;
                pressMouse = Ui.Mouse;
            }
            else
            {
                // Empty space: let go of the selection and slide the view like a map.
                EditorSession.Selected = null;
                StartPan();
            }
        }

        if (drag == Drag.Pending && Ui.Down && Vector2.Distance(Ui.Mouse, pressMouse) > 4f)
        {
            // Alt + drag: drag off a copy and leave the original where it was.
            bool copy = IsKeyDown(KeyboardKey.LeftAlt) || IsKeyDown(KeyboardKey.RightAlt) || TestAltDrag;
            if (copy)
            {
                PushUndo();
                var originals = Selection.ToList();
                var copies = new List<Sel>();
                foreach (var s0 in originals)
                    if (LevelItems.Duplicate(L, s0, Vector3.Zero) is Sel c) copies.Add(c);
                if (copies.Count > 0)
                {
                    EditorSession.Selection.Clear();
                    EditorSession.Selection.AddRange(copies);
                    EditorSession.Dirty = true;
                    Rebuild();
                    Say(copies.Count == 1 ? "Copy" : $"{copies.Count} copies", Theme.TextDim);
                }
            }
            drag = Drag.Move;
            dragVertical = shift;
            dragStart = PlaneHit(ray, dragPlanePoint, dragVertical);
            // Simple mode: the thing slides over the ground and onto other things, like placing.
            Vector3 baseCenter = SelectionBase();
            dragGrab = new Vector3(dragPlanePoint.X - baseCenter.X, 0f, dragPlanePoint.Z - baseCenter.Z);
            dragSkip = Selection.Select(s => LevelItems.Bounds(L, s)).ToList();
            if (!copy) PushUndo();   // (a copy already made its undo step, before the copies were added)
            lastEditId = "";
        }

        if ((drag == Drag.Move || drag == Drag.Handle) && Ui.Down) DragUpdate(ray, shift);

        if (drag == Drag.Box && Ui.Released)
        {
            var r = BoxRect();
            if (r.Width > 4 && r.Height > 4)
            {
                foreach (var s in LevelItems.All(L))
                {
                    if (s.Kind == Kind.Box && L.Boxes[s.Index].Hidden && !EditorSession.ShowCollision) continue;
                    var b = LevelItems.Bounds(L, s);
                    Vector3 c = (b.Min + b.Max) * 0.5f;
                    if (!InFront(c)) continue;
                    if (CheckCollisionPointRec(GetWorldToScreen(c, cam), r) && !EditorSession.Selection.Contains(s))
                        EditorSession.Selection.Add(s);
                }
                Say($"{EditorSession.Selection.Count} selected", Theme.TextDim);
            }
        }

        if ((Ui.Released || !Ui.Down) && !(drag == Drag.Pan && IsMouseButtonDown(MouseButton.Middle)))
        {
            drag = Drag.None;
            dragHandle = null;
        }
    }

    Vector3 dragGrab;
    List<BoundingBox> dragSkip = new();

    (Vector3 Min, Vector3 Max) SelectionBounds()
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var s in Selection)
        {
            var b = LevelItems.Bounds(L, s);
            mn = Vector3.Min(mn, b.Min);
            mx = Vector3.Max(mx, b.Max);
        }
        return (mn, mx);
    }

    /// <summary>The middle of the bottom of the selection (where it rests on things).</summary>
    Vector3 SelectionBase()
    {
        var (mn, mx) = SelectionBounds();
        return new Vector3((mn.X + mx.X) / 2, mn.Y, (mn.Z + mx.Z) / 2);
    }

    Rectangle BoxRect()
    {
        float x0 = MathF.Min(pressMouse.X, Ui.Mouse.X), y0 = MathF.Min(pressMouse.Y, Ui.Mouse.Y);
        return new Rectangle(x0, y0, MathF.Abs(Ui.Mouse.X - pressMouse.X), MathF.Abs(Ui.Mouse.Y - pressMouse.Y));
    }

    void DragUpdate(Ray ray, bool shift)
    {
        // Shift switches between sliding along the floor and moving up/down, mid-drag.
        if (shift != dragVertical && (drag == Drag.Move || dragHandle?.Axis == Vector3.Zero))
        {
            dragVertical = shift;
            dragBase = dragApplied;
            dragPlanePoint += dragApplied;
            dragStart = PlaneHit(ray, dragPlanePoint, dragVertical);
        }

        if (drag == Drag.Move && !dragVertical && !EditorSession.Advanced)
        {
            if (!SurfaceUnder(Ui.Mouse, out Vector3 onto, dragSkip)) return;
            Vector3 target = new(SnapValue(onto.X - dragGrab.X), onto.Y, SnapValue(onto.Z - dragGrab.Z));
            Vector3 move = target - SelectionBase();
            if (move.LengthSquared() < 1e-8f) return;
            foreach (var s in Selection.ToList()) LevelItems.Move(L, s, move);
            dragApplied += move;
            EditorSession.Dirty = true;
            Rebuild();
            dragSkip = Selection.Select(s => LevelItems.Bounds(L, s)).ToList();
            return;
        }

        Vector3 total;
        if (drag == Drag.Handle && dragHandle != null && dragHandle.Axis != Vector3.Zero)
        {
            float t = AxisParam(ray, dragHandle.Position, dragHandle.Axis) - dragAxisStart;
            total = dragHandle.Axis * SnapValue(t);
        }
        else
        {
            Vector3 hit = PlaneHit(ray, dragPlanePoint, dragVertical);
            Vector3 seg = hit - dragStart;
            seg = dragVertical ? new Vector3(0f, seg.Y, 0f) : new Vector3(seg.X, 0f, seg.Z);
            seg = new Vector3(SnapValue(seg.X), SnapValue(seg.Y), SnapValue(seg.Z));
            total = dragBase + seg;
        }

        Vector3 delta = total - dragApplied;
        if (delta.LengthSquared() < 1e-10f) return;
        if (drag == Drag.Handle && dragHandle != null) dragHandle.Apply(delta);
        else foreach (var s in Selection.ToList()) LevelItems.Move(L, s, delta);
        dragApplied = total;
        EditorSession.Dirty = true;
        Rebuild();
    }

    void StampMouse(bool overUi)
    {
        var entry = StampEntry;
        if (entry == null) { SetTool(Tool.Select); return; }
        // Dragged straight out of the bar: drop it where the mouse is let go.
        if (barDrag)
        {
            if (!Ui.Down)
            {
                barDrag = false;
                if (!overUi && stampValid) PlaceStamp(entry);
            }
            return;
        }
        if (Ui.Pressed && !overUi && stampValid)
        {
            PlaceStamp(entry);
            if (EditorSession.Tool != Tool.Stamp) return;
            drag = entry.Paint ? Drag.Paint : Drag.None;
            lastPaint = stampPoint;
        }
        // Paintable things (grass, leaves...): keep placing while dragging.
        if (drag == Drag.Paint && Ui.Down && stampValid)
        {
            float spacing = MathF.Max(1.2f, StampSpacing(entry));
            if (Vector3.Distance(stampPoint, lastPaint) >= spacing)
            {
                Place(entry, stampPoint, true);
                lastPaint = stampPoint;
            }
        }
        if (!Ui.Down) drag = Drag.None;
    }

    bool barDrag;
    int stampTurn;

    // ================================================================ the Draw tool: paint the map

    readonly HashSet<(int, int)> strokeDone = new();
    bool painting;
    (int X, int Z)? brushCell;

    TileMapData Map => L.TileMap ??= new TileMapData { BaseY = L.WaterLevel is float w ? w + 0.4f : 0f };

    /// <summary>The map cell under the mouse (the block you're pointing at, or the ground where there's none).</summary>
    bool CellUnder(Vector2 screen, out (int X, int Z) cell)
    {
        cell = default;
        if (!SurfaceUnder(screen, out Vector3 p, null, snap: false)) return false;
        Vector3 dir = GetScreenToWorldRay(screen, cam).Direction;
        p += dir * 0.05f;   // a hair into what was hit, so a wall's side picks the wall
        cell = Map.CellAt(p.X, p.Z);
        return true;
    }

    /// <summary>Brush sizes, in squares across. The big ones are round, like a real brush.</summary>
    public static readonly int[] BrushSizes = { 1, 2, 3, 5, 7 };

    IEnumerable<(int X, int Z)> BrushCells((int X, int Z) c)
    {
        int n = EditorSession.BrushSize, lo = -(n - 1) / 2;
        float r = n / 2f, mid = lo + (n - 1) / 2f;
        for (int dz = lo; dz < lo + n; dz++)
            for (int dx = lo; dx < lo + n; dx++)
            {
                if (n >= 5)
                {
                    float fx = dx - mid, fz = dz - mid;
                    if (fx * fx + fz * fz > r * r - 0.25f) continue;   // round off the corners
                }
                yield return (c.X + dx, c.Z + dz);
            }
    }

    (int X, int Z)? lastStrokeCell;
    int strokeHeight;   // the Level brush flattens everything to the height where the stroke started

    void DrawMouse(bool overUi)
    {
        brushCell = !overUi && CellUnder(Ui.Mouse, out var c) ? c : null;
        if (Ui.Pressed && brushCell is (int, int) first)
        {
            PushUndo();
            lastEditId = "";
            strokeDone.Clear();
            painting = true;
            lastStrokeCell = null;
            strokeHeight = Map.ToGrid().TryGetValue(first, out var v) ? v.H : 0;
        }
        if (painting && Ui.Down && brushCell is (int, int) cell)
        {
            // Every square between the last spot and this one, so a quick stroke leaves no gaps.
            Paint(lastStrokeCell is (int, int) from ? Line(from, cell) : new[] { cell });
            lastStrokeCell = cell;
        }
        if (!Ui.Down && painting)
        {
            painting = false;
            lastStrokeCell = null;
        }
    }

    /// <summary>The squares on a straight line between two squares (both ends included).</summary>
    public static List<(int X, int Z)> Line((int X, int Z) a, (int X, int Z) b)
    {
        var cells = new List<(int, int)>();
        int x = a.X, z = a.Z, dx = Math.Abs(b.X - a.X), dz = -Math.Abs(b.Z - a.Z);
        int sx = a.X < b.X ? 1 : -1, sz = a.Z < b.Z ? 1 : -1, err = dx + dz;
        while (true)
        {
            cells.Add((x, z));
            if (x == b.X && z == b.Z) break;
            int e2 = 2 * err;
            if (e2 >= dz) { err += dz; x += sx; }
            if (e2 <= dx) { err += dx; z += sz; }
        }
        return cells;
    }

    /// <summary>Brush dabs along a stroke. Each square changes at most once per stroke (so Higher raises by one step per drag).</summary>
    void Paint(IEnumerable<(int X, int Z)> centers)
    {
        var map = Map;
        var grid = map.ToGrid();
        var before = EditorSession.Brush == Brush.Smooth ? new Dictionary<(int X, int Z), (int H, int M)>(grid) : grid;
        bool changed = false;
        int mat = EditorSession.BrushMaterial;
        foreach (var center in centers)
            foreach (var cell in BrushCells(center))
            {
                if (!strokeDone.Add(cell)) continue;
                bool has = grid.TryGetValue(cell, out var v);
                switch (EditorSession.Brush)
                {
                    case Brush.Ground: grid[cell] = has ? (v.H, mat) : (0, mat); break;
                    case Brush.Higher: grid[cell] = has ? (Math.Min(v.H + 1, 12), mat) : (1, mat); break;
                    case Brush.Lower: if (has && v.H > 0) grid[cell] = (v.H - 1, v.M); else continue; break;
                    case Brush.Level: grid[cell] = (strokeHeight, has ? v.M : mat); break;
                    case Brush.Smooth:
                        if (!has || SmoothHeight(before, cell) is not int sh || sh == v.H) continue;
                        grid[cell] = (sh, v.M);
                        break;
                    case Brush.Wall: grid[cell] = (4, mat); break;
                    case Brush.Remove: if (!grid.Remove(cell)) continue; break;
                }
                changed = true;
            }
        if (!changed) return;
        map.FromGrid(grid);
        EditorSession.Dirty = true;
        Rebuild();
    }

    /// <summary>The Smooth brush: a square moves one step toward the average of the squares around it.</summary>
    static int? SmoothHeight(Dictionary<(int X, int Z), (int H, int M)> grid, (int X, int Z) cell)
    {
        if (!grid.TryGetValue(cell, out var v)) return null;
        float sum = 0f;
        int n = 0;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (grid.TryGetValue((cell.X + dx, cell.Z + dz), out var nb)) { sum += nb.H; n++; }
        float avg = sum / n;
        if (MathF.Abs(avg - v.H) < 0.5f) return v.H;
        return v.H + (avg > v.H ? 1 : -1);
    }

    void PlaceStamp(PaletteEntry entry)
    {
        Place(entry, stampPoint, false);
        if (stampTurn > 0)
        {
            var placed = Selection.ToList();
            Edit("place", () => { for (int i = 0; i < stampTurn; i++) foreach (var s in placed) LevelItems.Rotate(L, s); });
            lastEditId = "";
        }
        // A Message: go straight to typing its words.
        if (Selection.Select(s => LevelItems.Thing(L, s)).OfType<ThingData>().FirstOrDefault() is { } t && !t.Solid
            && !string.IsNullOrEmpty(t.Say))
        {
            SetTool(Tool.Select);
            Ui.StartTyping("bubble-say-0", t.Say == "Type your message here" ? "" : (t.Say ?? "").Split('\n')[0]);
            Say("Type the words the player will see, then press Enter", Theme.Accent);
        }
    }

    static float StampSpacing(PaletteEntry entry)
    {
        var scratch = new LevelData();
        var added = entry.Add(scratch, Vector3.Zero);
        if (added.Count == 0) return 1f;
        var b = LevelItems.Bounds(scratch, added[0]);
        return MathF.Max(b.Max.X - b.Min.X, b.Max.Z - b.Min.Z) * 0.8f;
    }

    void EraseMouse(bool overUi)
    {
        if (overUi) return;
        if (Ui.Pressed) { drag = Drag.Erase; PushUndo(); lastEditId = ""; }
        if (drag == Drag.Erase && Ui.Down && hovered is Sel h && LevelItems.Exists(L, h) && LevelItems.CanDelete(h))
        {
            Fx(LevelItems.Bounds(L, h), gone: true);
            LevelItems.Delete(L, h);
            EditorSession.Selection.Clear();
            hovered = null;
            EditorSession.Dirty = true;
            Rebuild();
        }
        if (!Ui.Down) drag = Drag.None;
    }

    bool InFront(Vector3 p) => Vector3.Dot(p - cam.Position, cam.Target - cam.Position) > 0f;

    static float SnapValue(float v)
    {
        if (!EditorSession.Snap) return v;
        float step = EditorSession.SnapStep;
        return MathF.Round(v / step) * step;
    }

    /// <summary>Where the mouse ray meets the drag plane: flat through the point, or upright facing the camera.</summary>
    Vector3 PlaneHit(Ray ray, Vector3 point, bool vertical)
    {
        Vector3 normal = Vector3.UnitY;
        if (vertical)
        {
            Vector3 f = cam.Target - cam.Position;
            f.Y = 0f;
            normal = f.LengthSquared() > 1e-6f ? Vector3.Normalize(f) : Vector3.UnitZ;
        }
        float denom = Vector3.Dot(ray.Direction, normal);
        if (MathF.Abs(denom) < 1e-4f) return point;
        float t = Vector3.Dot(point - ray.Position, normal) / denom;
        if (t < 0f || t > 2000f) return point;
        return ray.Position + ray.Direction * t;
    }

    /// <summary>How far along an axis line (through origin) the mouse ray passes closest.</summary>
    static float AxisParam(Ray ray, Vector3 origin, Vector3 axis)
    {
        Vector3 w0 = origin - ray.Position;
        float a = Vector3.Dot(axis, axis), b = Vector3.Dot(axis, ray.Direction), c = Vector3.Dot(ray.Direction, ray.Direction);
        float d = Vector3.Dot(axis, w0), e = Vector3.Dot(ray.Direction, w0);
        float denom = a * c - b * b;
        if (MathF.Abs(denom) < 1e-6f) return 0f;
        return (b * e - c * d) / denom;
    }
}
