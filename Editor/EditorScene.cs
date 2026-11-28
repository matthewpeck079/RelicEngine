using System.Numerics;
using System.Text.Json;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The level editor. The 3D view in the middle shows the level exactly as the game draws it.
/// Left: the Add palette (everything you can put in a level) and the outliner (everything that's in it).
/// Right: the inspector (every setting of the selected thing, or of the level when nothing is selected).
///
/// Mouse: right-drag to look around, WASD/QE to fly, wheel to zoom. Click to select, drag to move
/// (Shift: up/down), drag the colored cubes to resize. Ctrl+S save, Ctrl+Z undo, Ctrl+D duplicate,
/// Delete, F to focus, F5 to play.
/// </summary>
public sealed class EditorScene : Scene
{
    const int TopH = 44, StatusH = 28, LeftW = 310, RightW = 380;

    Camera3D cam;
    LevelData L => EditorSession.Level!;
    readonly PhysicsWorld world = new();
    DecorRenderer? decor;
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
    float flySpeed = 14f;
    bool looking;

    // Dragging in the 3D view
    enum Drag { None, Pending, Move, Handle }
    Drag drag;
    Vector2 pressMouse;
    Vector3 dragStart, dragApplied, dragBase;
    bool dragVertical;
    float dragAxisStart;
    Handle? dragHandle;
    Vector3 dragPlanePoint;
    Sel? hovered;

    // Panels
    float paletteScroll, outlinerScroll, inspectorScroll;
    string outlinerFilter = "";
    enum Dialog { None, Open, SaveAs, New, Help }
    Dialog dialog;
    string dialogText = "";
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
        Input.LockCursor(false);
        DevTools.MenuOpen = false;
        if (EngineApp.Instance is { } app) app.TimeScale = 1f;
        if (EditorSession.Level == null) OpenLevel(LevelFiles().Contains(GameSettings.StartLevel) ? GameSettings.StartLevel : "");
        if (EditorSession.FirstRun) dialog = Dialog.Help;
        EditorSession.FirstRun = false;
        UpdateCamera();
        Rebuild();
    }

    public override void Unload()
    {
        water?.Unload();
        lighting?.Unload();
        base.Unload();
    }

    public static string[] LevelFiles()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, GameSettings.LevelFolder);
        var files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.json").Select(f => Path.GetFileName(f))
            : Enumerable.Empty<string>();
        return files.Concat(GameSettings.Levels).Distinct().OrderBy(f => f).ToArray();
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
        // Start the camera looking at the player start.
        Vector3 spawn = LevelLoader.ToVector3(EditorSession.Level.PlayerSpawn);
        EditorSession.Yaw = 0f;
        EditorSession.Pitch = -0.42f;
        EditorSession.CameraPosition = spawn + new Vector3(0f, 9f, -16f);
        Rebuild();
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
        LevelLoader.BuildPhysics(L, world);
        decor = new DecorRenderer(L.Decor, horizon);

        string lk = L.Lighting == null ? "" : JsonSerializer.Serialize(L.Lighting) + L.SkyColor;
        if (lk != lightingKey)
        {
            lighting?.Unload();
            lighting = L.Lighting != null ? new WorldLighting(L.Lighting, horizon) : null;
            lightingKey = lk;
        }
        ModelShading.Configure(L.Lighting, horizon);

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
        if (EditorSession.Selected is Sel s && !LevelItems.Exists(L, s)) EditorSession.Selected = null;
    }

    // ================================================================ editing, undo, saving

    /// <summary>Every change goes through here: one undo step (grouped per field), then a refresh.</summary>
    void Edit(string id, Action change)
    {
        double now = GetTime();
        if (id != lastEditId || now - lastEditTime > 0.8) PushUndo();
        lastEditId = id;
        lastEditTime = now;
        change();
        EditorSession.Dirty = true;
        Rebuild();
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
            string root = LevelLoader.ProjectLevelFolder() is { } levels
                ? Directory.GetParent(levels)!.Parent!.FullName
                : AppContext.BaseDirectory;
            string name = EditorSession.FileName.Length > 0 ? Path.GetFileNameWithoutExtension(EditorSession.FileName) : "untitled";
            LevelLoader.WriteTo(L, Path.Combine(root, "LevelBackups", "autosave_" + name + ".json"));
        }
        catch (Exception)
        {
            // Autosave is a safety net; it never interrupts editing.
        }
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

    void Play(bool fromHere)
    {
        Vector3? spawn = null;
        if (fromHere) spawn = PlacementPoint() + new Vector3(0f, 0.1f, 0f);
        var data = LevelLoader.Clone(L);
        string file = EditorSession.FileName.Length > 0 ? EditorSession.FileName : "untitled.json";
        EngineApp.Instance?.ChangeScene(() => new GameScene(file, data, spawn, () => new EditorScene()));
    }

    // ================================================================ per frame

    Rectangle Viewport => new(LeftW, TopH, GetScreenWidth() - LeftW - RightW, GetScreenHeight() - TopH - StatusH);

    public override void Update(float dt)
    {
        Ui.BeginFrame();
        statusTimer -= dt;
        water?.Update(dt);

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
        base.Update(dt);
    }

    void UpdateCamera()
    {
        Vector3 fwd = Forward;
        cam = new Camera3D(EditorSession.CameraPosition, EditorSession.CameraPosition + fwd, Vector3.UnitY, 60f, CameraProjection.Perspective);
    }

    static Vector3 Forward => new(
        MathF.Cos(EditorSession.Pitch) * MathF.Sin(EditorSession.Yaw),
        MathF.Sin(EditorSession.Pitch),
        MathF.Cos(EditorSession.Pitch) * MathF.Cos(EditorSession.Yaw));

    void CameraControls(float dt, bool overUi)
    {
        if (IsMouseButtonPressed(MouseButton.Right) && !overUi)
        {
            looking = true;
            DisableCursor();
        }
        if (looking && !IsMouseButtonDown(MouseButton.Right))
        {
            looking = false;
            EnableCursor();
        }

        Vector3 fwd = Forward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, Vector3.UnitY));
        if (looking)
        {
            Vector2 d = GetMouseDelta();
            EditorSession.Yaw -= d.X * 0.0035f;
            EditorSession.Pitch = Math.Clamp(EditorSession.Pitch - d.Y * 0.0035f, -1.55f, 1.55f);
            if (Ui.Wheel != 0f) flySpeed = Math.Clamp(flySpeed * (Ui.Wheel > 0 ? 1.25f : 0.8f), 2f, 200f);
        }

        if (!Ui.Typing && (looking || !overUi))
        {
            Vector3 move = Vector3.Zero;
            if (IsKeyDown(KeyboardKey.W)) move += fwd;
            if (IsKeyDown(KeyboardKey.S)) move -= fwd;
            if (IsKeyDown(KeyboardKey.D)) move += right;
            if (IsKeyDown(KeyboardKey.A)) move -= right;
            if (IsKeyDown(KeyboardKey.E)) move += Vector3.UnitY;
            if (IsKeyDown(KeyboardKey.Q)) move -= Vector3.UnitY;
            bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
            if (move != Vector3.Zero && !ctrl)
            {
                float speed = flySpeed * (IsKeyDown(KeyboardKey.LeftShift) ? 3f : 1f);
                EditorSession.CameraPosition += Vector3.Normalize(move) * speed * dt;
            }
        }
        if (!looking && !overUi && Ui.Wheel != 0f)
            EditorSession.CameraPosition += fwd * Ui.Wheel * MathF.Max(2f, flySpeed * 0.25f);
        UpdateCamera();
    }

    void Shortcuts()
    {
        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        bool shift = IsKeyDown(KeyboardKey.LeftShift) || IsKeyDown(KeyboardKey.RightShift);
        if (ctrl && IsKeyPressed(KeyboardKey.S)) Save();
        if (ctrl && IsKeyPressed(KeyboardKey.Z)) UndoStep(redo: shift);
        if (ctrl && IsKeyPressed(KeyboardKey.Y)) UndoStep(redo: true);
        if (ctrl && IsKeyPressed(KeyboardKey.D)) DuplicateSelected();
        if (IsKeyPressed(KeyboardKey.Delete)) DeleteSelected();
        if (!ctrl && IsKeyPressed(KeyboardKey.F)) FocusSelected();
        if (IsKeyPressed(KeyboardKey.F5)) Play(fromHere: shift);
        if (IsKeyPressed(KeyboardKey.Escape) && !Ui.PopupOpen) EditorSession.Selected = null;
        if (!ctrl && IsKeyPressed(KeyboardKey.G)) EditorSession.ShowGrid = !EditorSession.ShowGrid;
    }

    void DuplicateSelected()
    {
        if (EditorSession.Selected is not Sel s) return;
        Sel? copy = null;
        float step = EditorSession.Snap ? MathF.Max(EditorSession.SnapStep, 1f) : 1f;
        Edit("duplicate", () => copy = LevelItems.Duplicate(L, s, new Vector3(step, 0f, 0f)));
        lastEditId = "";
        if (copy != null) { EditorSession.Selected = copy; Say("Duplicated", Theme.TextDim); }
        else Say("There can only be one " + LevelItems.Name(L, s).ToLowerInvariant(), Theme.TextDim);
    }

    void DeleteSelected()
    {
        if (EditorSession.Selected is not Sel s) return;
        if (!LevelItems.CanDelete(s)) { Say("The player start can't be deleted (move it instead)", Theme.TextDim); return; }
        string name = LevelItems.Name(L, s);
        Edit("delete", () => LevelItems.Delete(L, s));
        lastEditId = "";
        EditorSession.Selected = null;
        Say("Deleted " + name, Theme.TextDim);
    }

    void FocusSelected()
    {
        if (EditorSession.Selected is not Sel s) return;
        var b = LevelItems.Bounds(L, s);
        Vector3 c = (b.Min + b.Max) * 0.5f;
        float r = MathF.Max(2f, (b.Max - b.Min).Length() * 0.6f);
        EditorSession.CameraPosition = c - Forward * (r * 2.2f);
        UpdateCamera();
    }

    // ================================================================ picking and dragging

    (Sel? Sel, float Distance, Vector3 Point) Pick(Ray ray)
    {
        Sel? best = null;
        float bestDist = float.MaxValue, bestSize = float.MaxValue;
        Vector3 point = Vector3.Zero;
        foreach (var s in LevelItems.All(L))
        {
            if (s.Kind == Kind.Box && L.Boxes[s.Index].Hidden && !EditorSession.ShowCollision) continue;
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

    void ViewportMouse(bool overUi)
    {
        if (looking) return;
        Ray ray = GetScreenToWorldRay(Ui.Mouse, cam);
        hovered = overUi || drag != Drag.None ? hovered : Pick(ray).Sel;
        bool shift = IsKeyDown(KeyboardKey.LeftShift);

        if (Ui.Pressed && !overUi)
        {
            // Grab a handle of the selected thing?
            if (EditorSession.Selected is Sel sel)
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
                // Double-click: fly to it.
                double now = GetTime();
                if (lastClicked == p && now - lastClickTime < 0.35) { EditorSession.Selected = p; FocusSelected(); }
                lastClicked = p;
                lastClickTime = now;

                EditorSession.Selected = p;
                drag = Drag.Pending;
                pressMouse = Ui.Mouse;
                dragPlanePoint = point;
                dragVertical = shift;
                dragStart = PlaneHit(ray, point, dragVertical);
                dragApplied = Vector3.Zero;
                dragBase = Vector3.Zero;
            }
            else EditorSession.Selected = null;
        }

        if (drag == Drag.Pending && Ui.Down && Vector2.Distance(Ui.Mouse, pressMouse) > 4f)
        {
            drag = Drag.Move;
            PushUndo();
            lastEditId = "";
        }

        if ((drag == Drag.Move || drag == Drag.Handle) && Ui.Down)
        {
            // Shift switches between sliding along the floor and moving up/down, mid-drag.
            if (shift != dragVertical && (drag == Drag.Move || dragHandle?.Axis == Vector3.Zero))
            {
                dragVertical = shift;
                dragBase = dragApplied;
                dragPlanePoint += dragApplied;
                dragStart = PlaneHit(ray, dragPlanePoint, dragVertical);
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
            if (delta.LengthSquared() > 1e-10f && EditorSession.Selected is Sel s)
            {
                if (drag == Drag.Handle && dragHandle != null) dragHandle.Apply(delta);
                else LevelItems.Move(L, s, delta);
                dragApplied = total;
                EditorSession.Dirty = true;
                Rebuild();
            }
        }

        if (Ui.Released || !Ui.Down)
        {
            drag = Drag.None;
            dragHandle = null;
        }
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

    /// <summary>Where new things go: the spot under the middle of the 3D view.</summary>
    Vector3 PlacementPoint()
    {
        var vp = Viewport;
        Ray ray = GetScreenToWorldRay(new Vector2(vp.X + vp.Width / 2, vp.Y + vp.Height / 2), cam);
        Vector3 p;
        if (world.Raycast(ray.Position, ray.Direction, 300f, out float dist, out _, c => c.Owner == null))
            p = ray.Position + ray.Direction * dist;
        else
        {
            float floor = L.WaterLevel ?? 0f;
            float t = ray.Direction.Y < -1e-3f ? (floor - ray.Position.Y) / ray.Direction.Y : -1f;
            p = t > 0f && t < 300f ? ray.Position + ray.Direction * t : ray.Position + ray.Direction * 10f;
        }
        if (EditorSession.Snap) { p.X = SnapValue(p.X); p.Z = SnapValue(p.Z); }
        return p;
    }

    // ================================================================ 3D drawing

    protected override void DrawBackground()
        => DrawRectangleGradientV(0, 0, GetScreenWidth(), GetScreenHeight(), skyTop, horizon);

    float DrawDistance => lighting != null ? lighting.FogEnd + 15f : 2000f;

    protected override void DrawWorld3D(float alpha)
    {
        Surfaces.Bind();
        lighting?.Begin(cam);
        if (lighting != null) ModelShading.SetCamera(cam.Position);
        LevelDrawing.DrawColliders(world.Colliders, cam, lighting, DrawDistance);
        lighting?.SetSurface(Surface.None);
        decor?.Draw(cam, DrawDistance);
        water?.Draw3D(1f);
    }

    protected override void DrawTransparent3D(float alpha)
    {
        lighting?.End();
        decor?.DrawTransparent(cam, DrawDistance);

        if (EditorSession.ShowGrid) DrawEditorGrid();
        DrawMarkers();

        // Hover and selection outlines, then handles on top of everything.
        if (hovered is Sel h && h != EditorSession.Selected && LevelItems.Exists(L, h))
            Wire(LevelItems.Bounds(L, h), Theme.Fade(Theme.Text, 0.55f));
        if (EditorSession.Selected is Sel s && LevelItems.Exists(L, s))
        {
            var b = LevelItems.Bounds(L, s);
            Rlgl.DrawRenderBatchActive();
            Rlgl.DisableDepthTest();
            Wire(b, Theme.Fade(Theme.Accent, 0.35f));
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthTest();
            Wire(b, Theme.Accent);
            Rlgl.DrawRenderBatchActive();
            Rlgl.DisableDepthTest();
            foreach (var hd in LevelItems.Handles(L, s))
            {
                float size = MathF.Max(0.12f, Vector3.Distance(cam.Position, hd.Position) * 0.018f);
                bool hot = Vector2.Distance(GetWorldToScreen(hd.Position, cam), Ui.Mouse) < 11f || dragHandle?.Position == hd.Position;
                if (hd.Axis == Vector3.Zero) DrawSphere(hd.Position, size * 0.8f, hot ? Theme.Accent : hd.Color);
                else
                {
                    DrawLine3D(hd.Position - hd.Axis * size * 3f, hd.Position, Theme.Fade(hd.Color, 0.6f));
                    DrawCube(hd.Position, size, size, size, hot ? Theme.Accent : hd.Color);
                }
            }
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthTest();
        }
    }

    static void Wire(BoundingBox b, Color c) => DrawBoundingBox(b, c);

    void DrawEditorGrid()
    {
        float y = (L.WaterLevel ?? 0f) + 0.01f;
        Vector3 c = cam.Position;
        int cx = (int)MathF.Round(c.X), cz = (int)MathF.Round(c.Z);
        const int half = 60;
        for (int i = -half; i <= half; i++)
        {
            bool major = (cx + i) % 10 == 0;
            Color col = major ? Theme.Fade(Theme.Hex(0xFFFFFF), 0.16f) : Theme.Fade(Theme.Hex(0xFFFFFF), 0.06f);
            DrawLine3D(new Vector3(cx + i, y, cz - half), new Vector3(cx + i, y, cz + half), col);
            bool majorZ = (cz + i) % 10 == 0;
            Color colZ = majorZ ? Theme.Fade(Theme.Hex(0xFFFFFF), 0.16f) : Theme.Fade(Theme.Hex(0xFFFFFF), 0.06f);
            DrawLine3D(new Vector3(cx - half, y, cz + i), new Vector3(cx + half, y, cz + i), colZ);
        }
        DrawLine3D(new Vector3(-1000, y, 0), new Vector3(1000, y, 0), Theme.Fade(Theme.AxisX, 0.5f));
        DrawLine3D(new Vector3(0, y, -1000), new Vector3(0, y, 1000), Theme.Fade(Theme.AxisZ, 0.5f));
    }

    /// <summary>Things the game shows differently (or not at all) get a marker in the editor.</summary>
    void DrawMarkers()
    {
        // Collision-only boxes
        if (EditorSession.ShowCollision)
            foreach (var b in L.Boxes.Where(b => b.Hidden))
            {
                Vector3 c = LevelLoader.ToVector3(b.Position), s = LevelLoader.ToVector3(b.Size);
                DrawCubeWiresV(c, s, Theme.Fade(Theme.Hex(0x47B5C9), 0.45f));
            }

        // Player start: a figure with an arrow showing which way it faces
        Vector3 spawn = LevelLoader.ToVector3(L.PlayerSpawn);
        float yaw = L.PlayerSpawnYawDegrees * MathF.PI / 180f;
        Vector3 face = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        DrawCapsule(spawn + new Vector3(0, 0.35f, 0), spawn + new Vector3(0, 1.45f, 0), 0.35f, 10, 4, Theme.Fade(Theme.Good, 0.85f));
        DrawLine3D(spawn + new Vector3(0, 0.05f, 0), spawn + new Vector3(0, 0.05f, 0) + face * 1.4f, Theme.Good);
        DrawSphere(spawn + new Vector3(0, 0.05f, 0) + face * 1.4f, 0.09f, Theme.Good);

        foreach (var g in L.Glints)
        {
            Vector3 p = LevelLoader.ToVector3(g);
            DrawSphere(p + new Vector3(0, 0.15f, 0), 0.15f, Theme.Hex(0xF2C14E));
            DrawLine3D(p, p + new Vector3(0, 1.2f, 0), Theme.Fade(Theme.Hex(0xF2C14E), 0.7f));
        }
        foreach (var t in L.Treasures)
        {
            Vector3 p = LevelLoader.ToVector3(t);
            DrawCube(p + new Vector3(0, 0.3f, 0), 0.5f, 0.4f, 0.35f, Theme.Hex(0xD9A520));
            DrawCubeWires(p + new Vector3(0, 0.3f, 0), 0.5f, 0.4f, 0.35f, Theme.Hex(0xF2C14E));
        }
        foreach (var t in L.Targets)
        {
            Vector3 p = LevelLoader.ToVector3(t.Position);
            DrawCylinder(p, 0.05f, 0.05f, 1.2f, 6, Theme.Hex(0x8A8A8A));
            DrawCylinder(p + new Vector3(0, 1.2f, 0), 0.45f, 0.45f, 0.08f, 20, Theme.Hex(0xE5534B));
        }

        // Boat routes: a line from where the boat starts to where it stops
        float wy = LevelItems.WaterY(L) + 0.3f;
        if (L.EnemyWaves != null)
            foreach (var lane in L.EnemyWaves.Lanes)
                Route(LevelItems.Flat(lane.From, L) with { Y = wy }, LevelItems.Flat(lane.To, L) with { Y = wy }, Theme.Hex(0xE88B3D));
        if (L.RpgAmbush != null)
            Route(LevelItems.Flat(L.RpgAmbush.From, L) with { Y = wy }, LevelItems.Flat(L.RpgAmbush.To, L) with { Y = wy }, Theme.Danger);
        if (L.RescuePlane != null)
        {
            var path = L.RescuePlane.ApproachPath.Select(LevelLoader.ToVector3).ToList();
            for (int i = 0; i + 1 < path.Count; i++) DrawLine3D(path[i], path[i + 1], Theme.AxisZ);
            foreach (var p in path) DrawSphere(p, 0.35f, Theme.Fade(Theme.AxisZ, 0.8f));
        }
    }

    static void Route(Vector3 from, Vector3 to, Color color)
    {
        DrawLine3D(from, to, color);
        DrawCube(from, 1.2f, 0.6f, 1.2f, Theme.Fade(color, 0.6f));
        DrawCube(to, 1.6f, 0.8f, 1.6f, color);
        Vector3 dir = to - from;
        if (dir.LengthSquared() < 1e-4f) return;
        dir = Vector3.Normalize(dir);
        Vector3 side = Vector3.Cross(dir, Vector3.UnitY) * 1.2f;
        Vector3 tip = to - dir * 1.2f;
        DrawLine3D(tip, tip - dir * 2f + side, color);
        DrawLine3D(tip, tip - dir * 2f - side, color);
    }

    // ================================================================ 2D: panels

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

    void DrawTopBar(int w)
    {
        var bar = new Rectangle(0, 0, w, TopH);
        Ui.Block(bar);
        Ui.Fill(bar, Theme.Panel);
        DrawLine(0, TopH - 1, w, TopH - 1, Theme.Border);

        // Logo
        DrawRectangle(14, 13, 18, 18, Theme.Accent);
        DrawRectangle(19, 18, 8, 8, Theme.Panel);
        Ui.Text("RELIC", 40, 9, 17, Theme.Text, bold: true);
        Ui.Text("LEVEL EDITOR", 40 + Ui.Measure("RELIC", 17, true) + 8, 12, 13, Theme.TextDim, bold: true);

        float x = 220;
        Rectangle Btn(float width) { var r = new Rectangle(x, 7, width, 30); x += width + 6; return r; }
        if (Ui.Button(Btn(64), "New", hint: "Start a new level")) OpenDialog(Dialog.New, "my_level");
        if (Ui.Button(Btn(64), "Open", hint: "Open a level")) OpenDialog(Dialog.Open, "");
        if (Ui.Button(Btn(64), "Save", hint: "Save (Ctrl+S). Goes to the game's levels and the project")) Save();
        if (Ui.Button(Btn(82), "Save as", hint: "Save under a new file name")) OpenDialog(Dialog.SaveAs, EditorSession.FileName.Length > 0 ? EditorSession.FileName : Slug(L.Name) + ".json");
        x += 10;
        if (Ui.Button(Btn(64), "Undo", hint: "Ctrl+Z", enabled: EditorSession.Undo.Count > 0)) UndoStep(false);
        if (Ui.Button(Btn(64), "Redo", hint: "Ctrl+Y", enabled: EditorSession.Redo.Count > 0)) UndoStep(true);
        x += 10;

        // Snap
        string snapLabel = EditorSession.Snap ? $"Snap {Ui.Format(EditorSession.SnapStep)} m" : "Snap off";
        Ui.Dropdown("snap", Btn(118), EditorSession.Snap ? Ui.Format(EditorSession.SnapStep) : "off",
            new[] { "off", "0.1", "0.25", "0.5", "1", "2" }, c =>
            {
                if (c == "off") EditorSession.Snap = false;
                else { EditorSession.Snap = true; Ui.TryParse(c, out EditorSession.SnapStep); }
            }, "Moving and resizing jump in steps this size", c => c == "off" ? "Snap off" : $"Snap {c} m");
        _ = snapLabel;

        // Play buttons on the right
        float px = w - 12;
        Rectangle Right(float width) { px -= width; var r = new Rectangle(px, 7, width, 30); px -= 6; return r; }
        if (Ui.Button(Right(64), "Help", hint: "How to use the editor")) dialog = Dialog.Help;
        if (Ui.Button(Right(130), "Play from here", hint: "Test play starting at the spot in the middle of the view (Shift+F5). F4 comes back")) Play(true);
        var play = Right(92);
        if (Ui.Button(play, "  Play", Ui.Style.Accent, "Test play from the player start (F5). F4 comes back here")) Play(false);
        DrawTriangle(new Vector2(play.X + 16, play.Y + 9), new Vector2(play.X + 16, play.Y + 21), new Vector2(play.X + 26, play.Y + 15), Theme.Hex(0x1A1308));

        // Level name and file in the middle
        string file = (EditorSession.FileName.Length > 0 ? EditorSession.FileName : "not saved yet") + (EditorSession.Dirty ? "  •" : "");
        float midStart = x + 12, midEnd = px - 12;
        if (midEnd - midStart > 120)
        {
            string title = Ui.Fit(L.Name, midEnd - midStart, 15);
            Ui.Text(title, midStart, 6, 15, Theme.Text, bold: true);
            Ui.Text(Ui.Fit(file, midEnd - midStart, 13), midStart, 24, 13, EditorSession.Dirty ? Theme.Accent : Theme.TextDim);
        }
    }

    // ---------------------------------------------------------------- Add palette and outliner

    sealed record Entry(string Title, string Description, Color Swatch, Func<Vector3, Sel?> Add);

    static readonly string[] TabNames = { "Build", "Models", "Nature", "Decor", "Story" };

    List<Entry> PaletteEntries(int tab)
    {
        var list = new List<Entry>();
        Color stone = Theme.Hex(0xA89F8A), green = Theme.Hex(0x6FA35A), gold = Theme.Hex(0xF2C14E);
        Sel AddBox(BoxData b) { L.Boxes.Add(b); return new Sel(Kind.Box, L.Boxes.Count - 1); }
        Sel AddDecor(DecorData d) { L.Decor.Add(d); return new Sel(Kind.Decor, L.Decor.Count - 1); }
        float[] At(Vector3 p, float up = 0f) => new[] { p.X, p.Y + up, p.Z };

        switch (tab)
        {
            case 0:
                list.Add(new("Box", "A solid block you can stand on", stone,
                    p => AddBox(new BoxData { Position = At(p, 1f), Size = new[] { 2f, 2f, 2f }, Color = "#8A8670" })));
                list.Add(new("Ground", "A big flat piece of jungle floor", Theme.Hex(0x4A5236),
                    p => AddBox(new BoxData { Position = At(p, -0.5f), Size = new[] { 20f, 1f, 20f }, Color = "#4A5236", Surface = "ground", Tag = "ground" })));
                list.Add(new("Stone floor", "A flat stone slab", stone,
                    p => AddBox(new BoxData { Position = At(p, 0.25f), Size = new[] { 8f, 0.5f, 8f }, Color = "#8A8670", Surface = "stone" })));
                list.Add(new("Wall", "A plain upright wall", stone,
                    p => AddBox(new BoxData { Position = At(p, 1.5f), Size = new[] { 6f, 3f, 0.6f }, Color = "#8A8670" })));
                list.Add(new("Climbable ledge", "Jump up and grab its top edge", Theme.Accent,
                    p => AddBox(new BoxData { Position = At(p, 1.1f), Size = new[] { 4f, 2.2f, 1f }, Color = "#8A8670", Climbable = true, Style = "ruin" })));
                list.Add(new("Invisible wall", "Blocks the player, can't be seen", Theme.Hex(0x47B5C9),
                    p => AddBox(new BoxData { Position = At(p, 1.5f), Size = new[] { 4f, 3f, 0.3f }, Hidden = true, BlocksCamera = false, Color = "#47B5C9" })));
                break;

            case 1:
                foreach (string m in ModelLibrary.Available().Where(m => !m.StartsWith("plant_") && !m.StartsWith("rock_") && !m.StartsWith("tree_")))
                {
                    string model = m;
                    Vector3 size = ModelLibrary.Size(model) ?? Vector3.One;
                    bool fixedFacing = model.StartsWith("boat_");
                    list.Add(new(LevelItems.Pretty(model), EditorSession.AddSolid ? "Blender model, solid" : "Blender model, scenery (no collision)",
                        stone, p => EditorSession.AddSolid
                            ? AddBox(new BoxData
                            {
                                Position = At(p, size.Y / 2f), Size = new[] { size.X, size.Y, size.Z }, Model = model, Color = "#8A8670",
                                Flip = fixedFacing ? false : null,
                            })
                            : AddDecor(new DecorData
                            {
                                Shape = "model", Model = model, Position = At(p), Size = new[] { size.X, size.Y, size.Z },
                                Flip = fixedFacing ? false : null,
                            })));
                }
                break;

            case 2:
                list.Add(new("Boulder", "A mossy rock (Blender model)", stone,
                    p => AddBox(new BoxData { Position = At(p, 1f), Size = new[] { 3f, 2f, 2.6f }, Style = "rock", Color = "#7C7666" })));
                list.Add(new("Flat rock", "A low rock slab", stone,
                    p => AddBox(new BoxData { Position = At(p, 0.4f), Size = new[] { 4f, 0.8f, 3f }, Style = "rock", Color = "#857E6C" })));
                list.Add(new("Tall rock", "A rock taller than it is wide", stone,
                    p => AddBox(new BoxData { Position = At(p, 2f), Size = new[] { 2f, 4f, 2f }, Style = "rock", Color = "#6F6A5C" })));
                list.Add(new("Climbable rock", "A rock with a grabbable top edge", Theme.Accent,
                    p => AddBox(new BoxData { Position = At(p, 1.1f), Size = new[] { 3f, 2.2f, 2.4f }, Style = "rock", Color = "#7C7666", Climbable = true })));
                list.Add(new("Tree", "A jungle tree, as tall as its box", green,
                    p => AddBox(new BoxData { Position = At(p, 8f), Size = new[] { 0.9f, 16f, 0.9f }, Style = "tree", Color = "#6B5640" })));
                list.Add(new("Ruin wall", "Old stonework you can climb", stone,
                    p => AddBox(new BoxData { Position = At(p, 1.5f), Size = new[] { 6f, 3f, 1f }, Style = "ruin", Color = "#8A8670", Climbable = true })));
                list.Add(new("Ruin block", "A block of old stonework", stone,
                    p => AddBox(new BoxData { Position = At(p, 1f), Size = new[] { 2f, 2f, 2f }, Style = "ruin", Color = "#7F7B66" })));
                list.Add(new("Bush", "A leafy bush", green, p => AddDecor(new DecorData { Shape = "bush", Position = At(p), Radius = 1f })));
                list.Add(new("Big-leaf plant", "Banana leaves or a fern", green, p => AddDecor(new DecorData { Shape = "fern", Position = At(p), Radius = 1.2f, Count = 7 })));
                list.Add(new("Grass", "A patch of grass", green, p => AddDecor(new DecorData { Shape = "grass", Position = At(p), Radius = 1.4f, Count = 40 })));
                list.Add(new("Leaf litter", "Fallen leaves on the ground", Theme.Hex(0x8A6A3A), p => AddDecor(new DecorData { Shape = "groundcover", Position = At(p), Radius = 2f, Count = 16 })));
                list.Add(new("Pebbles", "A scatter of small stones", stone, p => AddDecor(new DecorData { Shape = "pebbles", Position = At(p), Radius = 1f, Count = 8 })));
                list.Add(new("Liana", "A vine hanging between two points", green, p => AddDecor(new DecorData
                {
                    Shape = "liana", Radius = 0.05f, Color = "#3A5224", Position = At(p),
                    Points = { At(p + new Vector3(-4, 6, 0)), At(p + new Vector3(4, 6, 0)) },
                })));
                list.Add(new("Waterfall", "Falling water (position = top middle)", Theme.Hex(0x9CC7D9),
                    p => AddDecor(new DecorData { Shape = "waterfall", Position = At(p, 10f), Size = new[] { 0.6f, 10f, 4f } })));
                list.Add(new("Stream flow", "Moving streaks on water", Theme.Hex(0x9CC7D9),
                    p => AddDecor(new DecorData { Shape = "flow", Position = At(p, 0.04f), Size = new[] { 16f, 0.01f, 4f } })));
                list.Add(new("Sunbeam", "A soft shaft of light", Theme.Hex(0xFFF0C0), p => AddDecor(new DecorData
                {
                    Shape = "lightshaft", Radius = 2f, Color = "#FFF0C01C", Position = At(p),
                    Points = { At(p + new Vector3(4, 24, -3)), At(p) },
                })));
                break;

            case 3:
                list.Add(new("Scenery box", "A box you can't bump into", stone,
                    p => AddDecor(new DecorData { Shape = "box", Position = At(p, 0.5f), Size = new[] { 1f, 1f, 1f }, Color = "#8A8670" })));
                list.Add(new("Cylinder", "Posts, pipes, drums, buoys", stone,
                    p => AddDecor(new DecorData { Shape = "cylinder", Position = At(p), Radius = 0.4f, Height = 1f, Color = "#9C6B3F" })));
                list.Add(new("Cone", "Spikes, roofs, distant islands", stone,
                    p => AddDecor(new DecorData { Shape = "cone", Position = At(p), Radius = 1f, Height = 2f, Color = "#4F5E52" })));
                list.Add(new("Rope", "A rope through a few points", Theme.Hex(0xA88A58), p => AddDecor(new DecorData
                {
                    Shape = "rope", Radius = 0.03f, Color = "#A88A58", Position = At(p),
                    Points = { At(p, 0.05f), At(p + new Vector3(1.5f, 0, 0), 0.05f), At(p + new Vector3(3f, 0, 0.5f), 0.05f) },
                })));
                list.Add(new("Carved glyphs", "A carved relief panel for a wall", stone,
                    p => AddDecor(new DecorData { Shape = "glyphs", Position = At(p, 1.2f), Size = new[] { 2f, 1.4f, 0.06f }, Color = "#918C75" })));
                list.Add(new("Coffin", "A stone coffin covered in barnacles", Theme.Hex(0x3B4245),
                    p => AddDecor(new DecorData { Shape = "coffin", Position = At(p, 0.35f), Size = new[] { 1f, 0.7f, 2.4f }, Color = "#3B4245", Barnacles = 320 })));
                list.Add(new("Puddle", "A wet patch on the floor", Theme.Hex(0x16222A),
                    p => AddDecor(new DecorData { Shape = "cylinder", Position = At(p, 0.002f), Radius = 1.2f, Height = 0.003f, Color = "#16222A70", Outline = false })));
                list.Add(new("Distant island", "A hazy island on the horizon", Theme.Hex(0x4F5E52),
                    p => AddDecor(new DecorData { Shape = "cone", Position = At(p), Radius = 60f, Height = 25f, Color = "#4F5E52", Hazy = true })));
                break;

            case 4:
                list.Add(new("Player start", "Move where the player starts to here", Theme.Good, p =>
                {
                    L.PlayerSpawn = At(p);
                    return new Sel(Kind.Spawn, 0);
                }));
                list.Add(new("Hidden treasure", "A tiny golden glow; press E to pick up", gold, p =>
                {
                    L.Glints.Add(At(p));
                    return new Sel(Kind.Glint, L.Glints.Count - 1);
                }));
                list.Add(new("Treasure", "A treasure pickup", gold, p =>
                {
                    L.Treasures.Add(At(p, 0.3f));
                    return new Sel(Kind.Treasure, L.Treasures.Count - 1);
                }));
                list.Add(new("Shooting target", "Something to shoot at", Theme.Danger, p =>
                {
                    L.Targets.Add(new TargetData { Position = At(p) });
                    return new Sel(Kind.Target, L.Targets.Count - 1);
                }));
                list.Add(new(L.EnemyWaves == null ? "Enemy boat waves" : "Enemy boat route",
                    L.EnemyWaves == null ? "Boats of enemies that come one by one (adds water)" : "Another route for the enemy boats", Theme.Hex(0xE88B3D), p =>
                    {
                        L.WaterLevel ??= 0f;
                        L.EnemyWaves ??= new EnemyWaveData { MaxBoats = 3 };
                        L.EnemyWaves.Lanes.Add(new BoatLaneData { From = new[] { p.X + 150f, p.Z + 20f }, To = new[] { p.X + 25f, p.Z } });
                        return new Sel(Kind.Lane, L.EnemyWaves.Lanes.Count - 1);
                    }));
                if (L.RpgAmbush == null)
                    list.Add(new("RPG boat", "A last boat whose rocket cuts to the cutscene (adds water)", Theme.Danger, p =>
                    {
                        L.WaterLevel ??= 0f;
                        L.RpgAmbush = new RpgAmbushData { From = new[] { p.X + 180f, p.Z - 60f }, To = new[] { p.X + 30f, p.Z - 6f } };
                        return new Sel(Kind.Rpg, 0);
                    }));
                if (L.RescuePlane == null)
                    list.Add(new("Rescue plane", "A seaplane that flies in and lands here (adds water)", Theme.AxisZ, p =>
                    {
                        L.WaterLevel ??= 0f;
                        L.RescuePlane = new RescuePlaneData
                        {
                            Delay = 0f,
                            ApproachPath = { At(p + new Vector3(-140, 40, -140)), At(p + new Vector3(-50, 20, -100)), At(p + new Vector3(0, 4, -60)), At(p with { Y = LevelItems.WaterY(L) }) },
                        };
                        return new Sel(Kind.Plane, 0);
                    }));
                break;
        }
        return list;
    }

    void DrawLeftPanel(int h)
    {
        var panel = new Rectangle(0, TopH, LeftW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawLine(LeftW - 1, TopH, LeftW - 1, h - StatusH, Theme.Border);

        float paletteH = MathF.Floor(panel.Height * 0.55f);
        float y = panel.Y;
        Ui.SectionHeader(new Rectangle(0, y, LeftW - 1, 26), "Add");
        y += 30;

        // Tabs
        float tw = (LeftW - 16f) / TabNames.Length;
        for (int i = 0; i < TabNames.Length; i++)
        {
            var r = new Rectangle(8 + i * tw, y, tw - 3, 26);
            bool active = EditorSession.PaletteTab == i;
            bool hover = Ui.Hover(r);
            Ui.RoundFill(r, active ? Theme.Accent : hover ? Theme.ButtonHover : Theme.PanelAlt, 3f);
            float lw = Ui.Measure(TabNames[i], 13, true);
            Ui.Text(TabNames[i], r.X + (r.Width - lw) / 2, r.Y + 5, 13, active ? Theme.Hex(0x1A1308) : Theme.Text, bold: true);
            if (hover && Ui.Pressed) { EditorSession.PaletteTab = i; paletteScroll = 0f; }
        }
        y += 32;

        if (EditorSession.PaletteTab == 1)
        {
            if (Ui.Toggle(new Rectangle(10, y, LeftW - 22, 26), "Solid (you bump into it)", EditorSession.AddSolid, out bool solid,
                          "On: models are added as solid boxes. Off: as scenery you walk through"))
                EditorSession.AddSolid = solid;
            y += 30;
        }

        var listRect = new Rectangle(0, y, LeftW - 1, panel.Y + paletteH - y);
        var entries = PaletteEntries(EditorSession.PaletteTab);
        const float entryH = 46;
        float content = entries.Count * (entryH + 4);
        if (Ui.Hover(listRect)) paletteScroll = Math.Clamp(paletteScroll - Ui.Wheel * 40f, 0f, MathF.Max(0f, content - listRect.Height));
        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        for (int i = 0; i < entries.Count; i++)
        {
            var r = new Rectangle(8, listRect.Y + i * (entryH + 4) - paletteScroll, LeftW - 18, entryH);
            if (r.Y + r.Height < listRect.Y || r.Y > listRect.Y + listRect.Height) continue;
            if (Ui.PaletteButton(r, entries[i].Title, entries[i].Description, entries[i].Swatch) && Ui.Hover(listRect))
            {
                var entry = entries[i];
                Vector3 p = PlacementPoint();
                Sel? added = null;
                Edit("add", () => added = entry.Add(p));
                lastEditId = "";
                if (added != null) EditorSession.Selected = added;
                Say($"Added {entry.Title.ToLowerInvariant()}: drag it into place", Theme.Good);
            }
        }
        EndScissorMode();
        if (entries.Count == 0) Ui.Text("Nothing here yet.", 14, listRect.Y + 8, 15, Theme.TextDim);

        DrawOutliner(new Rectangle(0, panel.Y + paletteH, LeftW - 1, panel.Height - paletteH));
    }

    void DrawOutliner(Rectangle area)
    {
        float y = area.Y;
        var items = LevelItems.All(L).ToList();
        Ui.SectionHeader(new Rectangle(area.X, y, area.Width, 26), $"In this level  ({items.Count})");
        y += 30;
        if (Ui.TextField("outliner-filter", new Rectangle(8, y, area.Width - 16, 28), outlinerFilter, out string f,
                         "Type to find things by name", "Search…"))
            outlinerFilter = f;
        y += 34;

        var shown = outlinerFilter.Length == 0
            ? items
            : items.Where(s => LevelItems.Name(L, s).Contains(outlinerFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        var listRect = new Rectangle(area.X, y, area.Width, area.Y + area.Height - y - 4);
        const float rowH = 24;
        float content = shown.Count * rowH;
        if (Ui.Hover(listRect)) outlinerScroll = Math.Clamp(outlinerScroll - Ui.Wheel * 48f, 0f, MathF.Max(0f, content - listRect.Height));
        outlinerScroll = Math.Clamp(outlinerScroll, 0f, MathF.Max(0f, content - listRect.Height));

        BeginScissorMode((int)listRect.X, (int)listRect.Y, (int)listRect.Width, (int)listRect.Height);
        int first = Math.Max(0, (int)(outlinerScroll / rowH));
        int last = Math.Min(shown.Count, first + (int)(listRect.Height / rowH) + 2);
        for (int i = first; i < last; i++)
        {
            var s = shown[i];
            var r = new Rectangle(area.X + 4, listRect.Y + i * rowH - outlinerScroll, area.Width - 10, rowH - 1);
            bool selected = EditorSession.Selected == s;
            bool hover = Ui.Hover(r) && Ui.Hover(listRect);
            if (selected) Ui.Fill(r, Theme.Selection);
            else if (hover) Ui.Fill(r, Theme.PanelAlt);
            else if (i % 2 == 1) Ui.Fill(r, Theme.Fade(Theme.PanelAlt, 0.35f));
            DrawCircle((int)r.X + 12, (int)(r.Y + rowH / 2), 4, LevelItems.KindColor(L, s));
            Ui.Text(Ui.Fit(LevelItems.Name(L, s), r.Width - 30, 14), r.X + 24, r.Y + 3, 14, selected ? Theme.SelectionText : Theme.Text);
            if (hover && Ui.Pressed)
            {
                double now = GetTime();
                EditorSession.Selected = s;
                if (lastClicked == s && now - lastClickTime < 0.35) FocusSelected();
                lastClicked = s;
                lastClickTime = now;
            }
        }
        EndScissorMode();
    }

    // ---------------------------------------------------------------- inspector

    void DrawRightPanel(int w, int h)
    {
        var panel = new Rectangle(w - RightW, TopH, RightW, h - TopH - StatusH);
        Ui.Block(panel);
        Ui.Fill(panel, Theme.Panel);
        DrawLine((int)panel.X, TopH, (int)panel.X, h - StatusH, Theme.Border);

        float x = panel.X + 14, width = RightW - 28;
        Sel? sel = EditorSession.Selected is Sel s0 && LevelItems.Exists(L, s0) ? s0 : null;
        string title = sel is Sel ts ? LevelItems.Name(L, ts) : "Level settings";
        Ui.SectionHeader(new Rectangle(panel.X + 1, panel.Y, RightW - 1, 26), sel != null ? "Inspector" : "Level");
        float y = panel.Y + 34;
        if (sel is Sel ks) DrawCircle((int)x + 5, (int)y + 11, 5, LevelItems.KindColor(L, ks));
        Ui.Text(Ui.Fit(title, width - 16, 18), x + (sel != null ? 16 : 0), y, 18, Theme.Text, bold: true);
        y += 30;

        if (sel is Sel s)
        {
            float bw = (width - 12) / 4;
            if (Ui.Button(new Rectangle(x, y, bw, 28), "Copy", hint: "Duplicate it (Ctrl+D)")) DuplicateSelected();
            if (Ui.Button(new Rectangle(x + (bw + 4), y, bw, 28), "Focus", hint: "Fly the camera to it (F, or double-click)")) FocusSelected();
            if (Ui.Button(new Rectangle(x + (bw + 4) * 2, y, bw, 28), "Drop", hint: "Drop it onto whatever is below it")) DropSelected(s);
            if (Ui.Button(new Rectangle(x + (bw + 4) * 3, y, bw, 28), "Delete", Ui.Style.Danger, "Delete it (Delete key)", LevelItems.CanDelete(s))) DeleteSelected();
            y += 38;
        }

        var body = new Rectangle(panel.X, y, RightW, panel.Y + panel.Height - y);
        if (Ui.Hover(body) && !Ui.PopupOpen) inspectorScroll = MathF.Max(0f, inspectorScroll - Ui.Wheel * 50f);
        BeginScissorMode((int)body.X, (int)body.Y, (int)body.Width, (int)body.Height);
        float cy = y - inspectorScroll;
        float start = cy;

        if (sel is Sel ss)
        {
            switch (ss.Kind)
            {
                case Kind.Spawn:
                    inspector.Draw(L, "level", x, ref cy, width, p => p.Name is "PlayerSpawn" or "PlayerSpawnYawDegrees");
                    break;
                case Kind.Glint:
                case Kind.Treasure:
                {
                    var list = ss.Kind == Kind.Glint ? L.Glints : L.Treasures;
                    PointRow("point", x, ref cy, width, list, ss.Index);
                    Ui.Text(ss.Kind == Kind.Glint ? "Put it right on the floor. Walk up to it and press E." : "A treasure pickup.",
                            x, cy + 4, 13, Theme.TextDim);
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
            int boxes = L.Boxes.Count, decorCount = L.Decor.Count;
            Ui.Text($"{boxes} boxes  ·  {decorCount} scenery  ·  {L.Glints.Count + L.Treasures.Count} treasure", x, cy, 13, Theme.TextDim);
            cy += 24;
            inspector.Draw(L, "level", x, ref cy, width,
                p => p.Name is not ("Boxes" or "Decor" or "Treasures" or "Glints" or "Targets" or "PlayerSpawn" or "PlayerSpawnYawDegrees"));
        }

        float contentH = cy - start;
        inspectorScroll = Math.Clamp(inspectorScroll, 0f, MathF.Max(0f, contentH - body.Height + 20));
        EndScissorMode();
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

    void DropSelected(Sel s)
    {
        var b = LevelItems.Bounds(L, s);
        Vector3 bottom = new((b.Min.X + b.Max.X) / 2, b.Min.Y, (b.Min.Z + b.Max.Z) / 2);
        // Find the highest surface below it (ignoring itself).
        float best = float.MinValue;
        for (int i = 0; i < L.Boxes.Count; i++)
        {
            if (s.Kind == Kind.Box && s.Index == i) continue;
            var c = LevelItems.Bounds(L, new Sel(Kind.Box, i));
            if (bottom.X < c.Min.X || bottom.X > c.Max.X || bottom.Z < c.Min.Z || bottom.Z > c.Max.Z) continue;
            if (c.Max.Y <= bottom.Y + 0.01f && c.Max.Y > best) best = c.Max.Y;
        }
        if (best == float.MinValue) best = L.WaterLevel ?? 0f;
        float dy = best - b.Min.Y;
        if (MathF.Abs(dy) < 1e-4f) return;
        Edit("drop", () => LevelItems.Move(L, s, new Vector3(0f, dy, 0f)));
        lastEditId = "";
    }

    // ---------------------------------------------------------------- status bar and viewport overlay

    void DrawStatusBar(int w, int h)
    {
        var bar = new Rectangle(0, h - StatusH, w, StatusH);
        Ui.Block(bar);
        Ui.Fill(bar, Theme.Panel);
        DrawLine(0, h - StatusH, w, h - StatusH, Theme.Border);
        string left = statusTimer > 0f ? status : Ui.Hint.Length > 0 ? Ui.Hint
            : "Right-drag: look   WASD/QE: fly   Wheel: zoom   Click: select   Drag: move (Shift: up/down)   Ctrl+D: copy   Del: delete   F: focus   F5: play";
        Color color = statusTimer > 0f ? statusColor : Ui.Hint.Length > 0 ? Theme.Text : Theme.TextDim;
        Ui.Text(Ui.Fit(left, w - 330, 13), 12, h - StatusH + 6, 13, color);

        string right = $"{GetFPS()} fps   ·   {(EditorSession.Snap ? "snap " + Ui.Format(EditorSession.SnapStep) : "no snap")}   ·   fly {flySpeed:0} m/s";
        float rw = Ui.Measure(right, 13);
        Ui.Text(right, w - rw - 12, h - StatusH + 6, 13, Theme.TextDim);
    }

    void DrawViewportOverlay()
    {
        var vp = Viewport;
        // Crosshair: where new things get added
        float cx = vp.X + vp.Width / 2, cy = vp.Y + vp.Height / 2;
        DrawLine((int)cx - 7, (int)cy, (int)cx + 7, (int)cy, Theme.Fade(Theme.Text, 0.5f));
        DrawLine((int)cx, (int)cy - 7, (int)cx, (int)cy + 7, Theme.Fade(Theme.Text, 0.5f));

        // View toggles in the top-left corner of the view
        float x = vp.X + 10, y = vp.Y + 10;
        var r1 = new Rectangle(x, y, 92, 24);
        var r2 = new Rectangle(x + 96, y, 132, 24);
        Ui.Block(new Rectangle(x, y, 230, 24));
        if (OverlayToggle(r1, "Grid (G)", EditorSession.ShowGrid)) EditorSession.ShowGrid = !EditorSession.ShowGrid;
        if (OverlayToggle(r2, "Collision boxes", EditorSession.ShowCollision)) EditorSession.ShowCollision = !EditorSession.ShowCollision;

        // Name of what's under the mouse
        if (hovered is Sel hv && LevelItems.Exists(L, hv) && drag == Drag.None && !Ui.MouseOverUi && !looking)
        {
            string name = LevelItems.Name(L, hv);
            float tw = Ui.Measure(name, 13) + 14;
            var tip = new Rectangle(Ui.Mouse.X + 16, Ui.Mouse.Y + 12, tw, 22);
            Ui.RoundFill(tip, Theme.Fade(Theme.Panel, 0.92f), 3f);
            Ui.Text(name, tip.X + 7, tip.Y + 3, 13, Theme.Text);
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

    // ---------------------------------------------------------------- dialogs

    void OpenDialog(Dialog d, string text)
    {
        dialog = d;
        dialogText = text;
        if (d is Dialog.SaveAs or Dialog.New) Ui.StartTyping("dialog-name", text);
    }

    void DrawDialog(int w, int h)
    {
        DrawRectangle(0, 0, w, h, Theme.Fade(Theme.Hex(0x000000), 0.55f));
        float dw = dialog == Dialog.Help ? 640 : 460;
        float dh = dialog switch { Dialog.Open => 480, Dialog.Help => 560, _ => 190 };
        var box = new Rectangle((w - dw) / 2, (h - dh) / 2, dw, dh);
        Ui.Block(new Rectangle(0, 0, w, h));
        Ui.Fill(box, Theme.Panel);
        DrawRectangleLinesEx(box, 1f, Theme.BorderLight);
        DrawRectangle((int)box.X, (int)box.Y, (int)box.Width, 3, Theme.Accent);
        float x = box.X + 22, y = box.Y + 20, cw = dw - 44;
        bool close = Ui.Button(new Rectangle(box.X + dw - 36, box.Y + 12, 24, 24), "×", Ui.Style.Ghost) || (IsKeyPressed(KeyboardKey.Escape) && !Ui.Typing);

        switch (dialog)
        {
            case Dialog.Open:
            {
                Ui.Text("Open a level", x, y, 20, Theme.Text, bold: true);
                y += 34;
                if (EditorSession.Dirty) { Ui.Text("Unsaved changes are kept in LevelBackups (autosave).", x, y, 13, Theme.Accent); y += 22; }
                foreach (string file in LevelFiles())
                {
                    var r = new Rectangle(x, y, cw, 34);
                    bool current = file == EditorSession.FileName;
                    if (Ui.Button(r, "", current ? Ui.Style.Ghost : Ui.Style.Normal)) { OpenLevel(file); dialog = Dialog.None; return; }
                    Ui.Text(file, r.X + 12, r.Y + 8, 15, current ? Theme.Accent : Theme.Text);
                    y += 38;
                    if (y > box.Y + dh - 50) break;
                }
                break;
            }
            case Dialog.SaveAs:
            case Dialog.New:
            {
                bool isNew = dialog == Dialog.New;
                Ui.Text(isNew ? "New level" : "Save as", x, y, 20, Theme.Text, bold: true);
                y += 34;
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
                        L.Name = dialogText.Trim();
                        EditorSession.FileName = Slug(dialogText) + ".json";
                        Save();
                    }
                    else
                    {
                        string name = dialogText.Trim();
                        if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name += ".json";
                        EditorSession.FileName = Slug(Path.GetFileNameWithoutExtension(name)) + ".json";
                        Save();
                    }
                    dialog = Dialog.None;
                    return;
                }
                break;
            }
            case Dialog.Help:
            {
                Ui.Text("Welcome to the Relic level editor", x, y, 22, Theme.Text, bold: true);
                y += 40;
                (string, string)[] lines =
                {
                    ("Look around", "Hold the right mouse button and move the mouse. Fly with W A S D (Q down, E up, Shift faster)."),
                    ("Add things", "Point the middle of the view where you want it, then click something in the Add panel on the left."),
                    ("Select", "Click it in the view, or in the list under Add. Double-click to fly to it."),
                    ("Move", "Drag it. Hold Shift while dragging to move it up and down."),
                    ("Resize", "Drag the colored cubes on its sides. White balls move single points (ropes, boat routes)."),
                    ("Change anything", "Every setting is on the right. Nothing selected? It shows the level's own settings."),
                    ("Test it", "Press Play (F5). In the game, F4 brings you back here, with nothing lost."),
                    ("Keep it", "Save with Ctrl+S. Undo with Ctrl+Z. The editor also autosaves a backup every minute."),
                };
                foreach (var (head, text) in lines)
                {
                    Ui.Text(head, x, y, 15, Theme.Accent, bold: true);
                    float ly = y;
                    foreach (string line in Ui.Wrap(text, cw - 140, 14))
                    {
                        Ui.Text(line, x + 140, ly, 14, Theme.Text);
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
}
