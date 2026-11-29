using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--models <folder> [--only name]": every model (and the player) on its own, well lit with the game's model shader,
/// on a 1 m grid. For each: model_<name>.png, four views (three-quarter front, side, back, from above) with its size
/// and triangle count; plus models_all.png, one view of each, and models.txt with the numbers. It shows the models
/// themselves (whichever set the look uses: the PS1 copies with --ps1), not the screen effects on top.
/// </summary>
public sealed class ModelViewerScene : Scene
{
    static readonly LightingData Light = new()
    {
        SunDirection = new[] { 0.45f, 0.8f, -0.4f }, SunColor = "#FFF4E0", SunStrength = 1.0f,
        AmbientColor = "#A4ACB4", FogStart = 5000f, FogEnd = 6000f,
    };
    static readonly Color Background = new((byte)70, (byte)76, (byte)86, (byte)255);

    readonly WorldLighting lighting;
    readonly CharacterRig rig = new(GameSettings.PlayerHeight);
    Camera3D camera;
    public readonly List<string> Names;
    public int Index;
    public int View;
    public override Camera3D Camera => camera;

    public ModelViewerScene(string? only)
    {
        ClearColor = Background;
        lighting = new WorldLighting(Light, Background);
        Names = new[] { "explorer" }.Concat(ModelLibrary.Available()).Where(n => only == null || n.Contains(only)).ToList();
    }

    public bool IsCharacter => Names[Index] == "explorer";

    /// <summary>The model's size in meters.</summary>
    public Vector3 Size => IsCharacter ? new Vector3(0.7f, GameSettings.PlayerHeight, 0.45f) : ModelLibrary.Size(Names[Index]) ?? Vector3.One;

    public unsafe int Triangles
    {
        get
        {
            Model m;
            string path = ModelLibrary.PathFor(Names[Index]);
            if (IsCharacter) { m = LoadModel(path); int n = Count(m); UnloadModel(m); return n; }
            return ModelLibrary.TryGet(Names[Index], out m, out _, out _) ? Count(m) : 0;
            static int Count(Model m) { int n = 0; for (int i = 0; i < m.MeshCount; i++) n += m.Meshes[i].TriangleCount; return n; }
        }
    }

    public static readonly string[] ViewNames = { "front", "side", "back", "above" };

    void PlaceCamera()
    {
        Vector3 s = Size;
        var target = new Vector3(0f, s.Y * 0.5f, 0f);
        float r = MathF.Max(0.5f, s.Length() * 0.5f);
        float yaw = View switch { 0 => 35f, 1 => 90f, 2 => 215f, _ => 35f } * MathF.PI / 180f;
        float pitch = (View == 3 ? 62f : 14f) * MathF.PI / 180f;
        var dir = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
        camera = new Camera3D(target + dir * r * 3.3f, target, Vector3.UnitY, 40f, CameraProjection.Perspective);
    }

    public override void Update(float dt)
    {
        base.Update(dt);
        rig.Animate(new CharacterInput
        {
            Motion = CharacterMotion.Stand, Feet = Vector3.Zero, Facing = -Vector3.UnitZ,
            WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
        }, dt);
        PlaceCamera();
    }

    protected override void DrawWorld3D(float alpha)
    {
        ModelShading.Configure(Light, Background);
        LightEngine.Neutral();          // no level shadows or torches
        ModelShading.SetCamera(camera.Position);
        lighting.Begin(camera);
        lighting.SetSurface(Surface.None);
        float extent = MathF.Ceiling(MathF.Max(Size.X, Size.Z) * 0.75f + 1f);
        DrawPlane(Vector3.Zero, new Vector2(extent * 2, extent * 2), new Color((byte)96, (byte)100, (byte)92, (byte)255));
        lighting.End();
        for (float g = -extent; g <= extent + 0.01f; g += 1f)   // a meter grid, to judge size by
        {
            DrawLine3D(new Vector3(g, 0.003f, -extent), new Vector3(g, 0.003f, extent), new Color((byte)70, (byte)74, (byte)66, (byte)255));
            DrawLine3D(new Vector3(-extent, 0.003f, g), new Vector3(extent, 0.003f, g), new Color((byte)70, (byte)74, (byte)66, (byte)255));
        }
        if (IsCharacter) SkinnedBody.Get("explorer")?.Draw(rig);
        else
        {
            Vector3 s = Size;
            ModelLibrary.DrawFitted(Names[Index], Aabb.FromCenter(new Vector3(0f, s.Y * 0.5f, 0f), s), 0, doubleSided: true);
        }
    }

    protected override void DrawHud()
    {
        Vector3 s = Size;
        DrawText(Names[Index], 18, 14, 30, Color.RayWhite);
        DrawText($"{s.X:0.00} x {s.Y:0.00} x {s.Z:0.00} m   {Triangles} triangles   {ViewNames[View]}", 18, 50, 20, Color.LightGray);
    }

    public override void Unload() => lighting.Unload();

    /// <summary>Drives the scene through every model and view, saving the pictures.</summary>
    public static void Attach(EngineApp app, string folder)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        int settle = 20, waitUntil = settle;
        var views = new List<Image>();
        var overview = new List<(Image Image, string Name)>();
        var numbers = new List<string> { "model                    width  height depth   triangles" };
        app.AfterFrame = frame =>
        {
            if (frame < waitUntil || app.CurrentScene is not ModelViewerScene v) return;
            if (v.Names.Count == 0) { app.Quit(); return; }
            var image = ScenarioRunner.Grab(app);
            if (v.View == 0)
            {
                var small = ImageCopy(image);
                ImageResize(ref small, image.Width / 4, image.Height / 4);
                overview.Add((small, v.Names[v.Index]));
                Vector3 s = v.Size;
                numbers.Add($"{v.Names[v.Index],-24} {s.X,5:0.00}  {s.Y,5:0.00}  {s.Z,5:0.00}  {v.Triangles,9}");
            }
            ImageResize(ref image, image.Width / 2, image.Height / 2);
            views.Add(image);
            if (++v.View < ViewNames.Length) { waitUntil = frame + 2; return; }

            SaveGrid(views.Select(i => (i, "")).ToList(), 2, Path.Combine(folder, $"model_{v.Names[v.Index]}.png"));
            views.Clear();
            v.View = 0;
            if (++v.Index < v.Names.Count) { waitUntil = frame + settle; return; }

            SaveGrid(overview, 6, Path.Combine(folder, "models_all.png"));
            File.WriteAllLines(Path.Combine(folder, "models.txt"), numbers);
            app.Quit();
        };
    }

    static void SaveGrid(List<(Image Image, string Label)> tiles, int cols, string path)
    {
        int tw = tiles[0].Image.Width, th = tiles[0].Image.Height, label = tiles.Any(t => t.Label.Length > 0) ? 18 : 0;
        int rows = (tiles.Count + cols - 1) / cols;
        var sheet = GenImageColor(cols * tw, rows * (th + label), new Color((byte)24, (byte)24, (byte)28, (byte)255));
        for (int i = 0; i < tiles.Count; i++)
        {
            var (img, text) = tiles[i];
            int x = i % cols * tw, y = i / cols * (th + label);
            ImageDraw(ref sheet, img, new Rectangle(0, 0, img.Width, img.Height), new Rectangle(x, y, tw, th), Color.White);
            if (label > 0) ImageDrawText(ref sheet, text, x + 5, y + th + 4, 10, Color.RayWhite);
            UnloadImage(img);
        }
        ImageFormat(ref sheet, PixelFormat.UncompressedR8G8B8);
        ExportImage(sheet, path);
        UnloadImage(sheet);
    }
}
