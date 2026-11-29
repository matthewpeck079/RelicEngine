using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>
/// Lines, boxes, points and labels any system can draw to show what it's thinking: a ray it cast, a box it checked,
/// the target it picked. Drawn over the finished picture (on top of everything, sharp, not pixelated), so screenshots,
/// motion strips and replays show them. Off unless asked for: "--debugdraw", "debugdraw on" in a scenario, or the
/// F3 menu. While off every call returns at once, so leaving them in the code costs nothing.
///
/// A call with no time lasts the frame it was made in (call it every update); give seconds to keep it longer.
/// </summary>
public static class DebugDraw
{
    public static bool On;

    enum Shape { Line, Box, Point, Text }
    readonly record struct Item(Shape Shape, Vector3 A, Vector3 B, float Size, Color Color, string? Text, double Until);
    static readonly List<Item> items = new();

    public static readonly Color Good = new((byte)60, (byte)230, (byte)90, (byte)255);
    public static readonly Color Bad = new((byte)255, (byte)60, (byte)60, (byte)255);
    public static readonly Color Info = new((byte)80, (byte)200, (byte)255, (byte)255);
    public static readonly Color Note = new((byte)255, (byte)210, (byte)60, (byte)255);

    static void Put(Shape s, Vector3 a, Vector3 b, float size, Color c, string? text, float seconds)
        => items.Add(new Item(s, a, b, size, c, text, Clock.Now + seconds));

    public static void Line(Vector3 from, Vector3 to, Color color, float seconds = 0f) { if (On) Put(Shape.Line, from, to, 0f, color, null, seconds); }

    /// <summary>A ray as cast: green to where it stopped if it hit nothing, red to the hit if it did.</summary>
    public static void Ray(Vector3 from, Vector3 dir, float length, bool hit, float hitDistance = 0f, float seconds = 0f)
    {
        if (!On) return;
        Put(Shape.Line, from, from + dir * (hit ? hitDistance : length), 0f, hit ? Bad : Good, null, seconds);
        if (hit) Put(Shape.Point, from + dir * hitDistance, default, 0.06f, Bad, null, seconds);
    }

    public static void Box(Aabb box, Color color, float seconds = 0f) { if (On) Put(Shape.Box, box.Min, box.Max, 0f, color, null, seconds); }
    public static void Point(Vector3 at, Color color, float radius = 0.08f, float seconds = 0f) { if (On) Put(Shape.Point, at, default, radius, color, null, seconds); }
    public static void Text(Vector3 at, string text, Color color, float seconds = 0f) { if (On) Put(Shape.Text, at, default, 0f, color, text, seconds); }

    /// <summary>By the engine, after the frame's picture is finished (world, screen effects), before the HUD.</summary>
    internal static void DrawOver(Camera3D camera)
    {
        if (items.Count == 0) return;
        if (!On) { items.Clear(); return; }
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthTest();
        BeginMode3D(camera);
        foreach (var i in items)
            switch (i.Shape)
            {
                case Shape.Line: DrawLine3D(i.A, i.B, i.Color); break;
                case Shape.Box: DrawBoundingBox(new BoundingBox(i.A, i.B), i.Color); break;
                case Shape.Point: DrawSphereEx(i.A, i.Size, 6, 6, i.Color); break;
            }
        EndMode3D();
        Rlgl.EnableDepthTest();
        foreach (var i in items.Where(i => i.Shape == Shape.Text))
        {
            Vector3 toThing = i.A - camera.Position;
            if (Vector3.Dot(toThing, camera.Target - camera.Position) <= 0f) continue;   // behind the camera
            Vector2 s = GetWorldToScreen(i.A, camera);
            int w = MeasureText(i.Text, 16);
            DrawRectangle((int)s.X - w / 2 - 3, (int)s.Y - 2, w + 6, 19, new Color((byte)0, (byte)0, (byte)0, (byte)160));
            DrawText(i.Text, (int)s.X - w / 2, (int)s.Y, 16, i.Color);
        }
        double now = Clock.Now;
        items.RemoveAll(i => i.Until <= now);
    }
}
