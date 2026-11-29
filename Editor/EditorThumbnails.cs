using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// Little pictures for the Add palette: each tile's thing is built in a scratch level and drawn with
/// the game's own drawing code, so the picture is exactly what you'll get. Made once, then kept.
/// </summary>
public static class Thumbnails
{
    public const int Width = 128, Height = 92;
    static readonly Dictionary<string, RenderTexture2D> cache = new();
    static readonly Color Background = Theme.Hex(0x2B2F36);
    static readonly LightingData Light = new()
    {
        SunDirection = new[] { 0.5f, 0.8f, -0.35f }, SunColor = "#FFF2D8", SunStrength = 0.85f,
        AmbientColor = "#8E98A2", FogStart = 5000f, FogEnd = 6000f,
    };
    static WorldLighting? lighting;

    public static bool TryGet(string key, out Texture2D texture)
    {
        if (cache.TryGetValue(key, out var rt)) { texture = rt.Texture; return true; }
        texture = default;
        return false;
    }

    /// <summary>Draws one picture. Call outside BeginDrawing (in Update), then restore the level's model lighting.</summary>
    public static void Render(string key, PaletteEntry entry)
    {
        var scratch = new LevelData { PlayerSpawn = new[] { 0f, -5000f, 0f } }; // start marker out of the picture
        List<Sel> added;
        try { added = entry.Add(scratch, Vector3.Zero); }
        catch (Exception) { added = new List<Sel>(); }

        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var s in added)
        {
            var b = LevelItems.Bounds(scratch, s);
            mn = Vector3.Min(mn, b.Min);
            mx = Vector3.Max(mx, b.Max);
        }
        if (added.Count == 0 || mn.X > mx.X) { mn = new Vector3(-0.5f); mx = new Vector3(0.5f); }
        if (added.Any(s => s.Kind is Kind.Lane or Kind.Rpg or Kind.Plane))
        {
            // Routes are huge; show the near end.
            mn = new Vector3(-6f, -2f, -6f);
            mx = new Vector3(30f, 6f, 10f);
        }
        Vector3 c = (mn + mx) * 0.5f;
        float r = MathF.Max(0.6f, (mx - mn).Length() * 0.5f);
        var cam = new Camera3D(c + Vector3.Normalize(new Vector3(0.75f, 0.62f, -1f)) * r * 2.55f, c, Vector3.UnitY, 45f, CameraProjection.Perspective);

        var world = new PhysicsWorld();
        var extra = new List<Collider>();
        LevelLoader.BuildPhysics(scratch, world, extra);
        var decor = new DecorRenderer(scratch.Decor, Background);
        lighting ??= new WorldLighting(Light, Background);
        ModelShading.Configure(Light, Background);
        LightEngine.Neutral();   // pictures of things: no level shadows or torches on them

        var rt = LoadRenderTexture(Width * 2, Height * 2);   // twice the size it's shown at: crisp edges
        BeginTextureMode(rt);
        ClearBackground(Background);
        DrawRectangleGradientV(0, 0, Width * 2, Height * 2, Theme.Hex(0xFAF4E4), Theme.PanelAlt);   // fades into the card it sits on
        BeginMode3D(cam);
        Surfaces.Bind();
        lighting.Begin(cam);
        ModelShading.SetCamera(cam.Position);
        LevelDrawing.DrawColliders(world.Colliders.Concat(extra), cam, lighting, 1e6f);
        lighting.SetSurface(Surface.None);
        decor.Draw(cam, float.MaxValue, lighting);
        lighting.End();
        decor.DrawTransparent(cam);
        EditorScene.DrawMarkers(scratch, showCollision: true, thumbnail: true);
        EndMode3D();
        EndTextureMode();
        SetTextureFilter(rt.Texture, TextureFilter.Bilinear);
        cache[key] = rt;
    }

    /// <summary>Draws a cached picture into a rectangle (render textures are stored upside down).</summary>
    public static void Draw(Texture2D t, Rectangle dest)
        => DrawTexturePro(t, new Rectangle(0, 0, t.Width, -t.Height), dest, Vector2.Zero, 0f, Color.White);
}
