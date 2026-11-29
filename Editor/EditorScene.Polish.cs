using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// Polish: the small things that make the editor feel finished. A camera that glides, selection
/// brackets that breathe, a pop when something is placed and a puff when it's deleted, a fade in
/// when the editor opens, the right mouse cursor for what's under it, and the window title showing
/// the level's name (with a * while there are unsaved changes).
/// </summary>
public sealed partial class EditorScene
{
    // ---------------------------------------------------------------- a camera that glides

    Vector3 glideFocus;
    float glideDistance, glideYaw, glidePitch;
    bool glideReady;

    /// <summary>Hands-on moves (turning, sliding the view) and tests follow at once; everything else eases.</summary>
    bool CameraDirect => !glideReady || Input.Headless || Ui.FakeMouse != null || looking || drag == Drag.Pan;

    void GlideCamera(float dt)
    {
        if (CameraDirect)
        {
            glideFocus = EditorSession.Focus;
            glideDistance = EditorSession.Distance;
            glideYaw = EditorSession.Yaw;
            glidePitch = EditorSession.Pitch;
            glideReady = true;
            return;
        }
        float k = MathUtil.Damp(14f, dt);
        glideFocus = Vector3.Lerp(glideFocus, EditorSession.Focus, k);
        glideDistance = MathUtil.Lerp(glideDistance, EditorSession.Distance, k);
        glideYaw = MathUtil.Lerp(glideYaw, EditorSession.Yaw, k);
        glidePitch = MathUtil.Lerp(glidePitch, EditorSession.Pitch, k);
    }

    // ---------------------------------------------------------------- selection brackets

    /// <summary>A selected (or hovered) thing: a faint box with bold corner brackets that pulse gently.</summary>
    void DrawBrackets(BoundingBox b, Color color, float strength, bool pulse)
    {
        Vector3 size = b.Max - b.Min, c = (b.Min + b.Max) / 2;
        float dist = Vector3.Distance(cam.Position, c);
        float w = Math.Clamp(dist * 0.0022f, 0.008f, 0.3f) * strength;
        float beat = pulse ? 0.85f + 0.15f * MathF.Sin((float)Clock.Now * 3.2f) : 1f;
        DrawBoundingBox(b, Theme.Fade(color, 0.28f * beat));
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? b.Min.X : b.Max.X, (i & 2) == 0 ? b.Min.Y : b.Max.Y, (i & 4) == 0 ? b.Min.Z : b.Max.Z);
            var dir = new Vector3((i & 1) == 0 ? 1 : -1, (i & 2) == 0 ? 1 : -1, (i & 4) == 0 ? 1 : -1);
            float lx = MathF.Min(size.X * 0.28f, 0.7f), ly = MathF.Min(size.Y * 0.28f, 0.7f), lz = MathF.Min(size.Z * 0.28f, 0.7f);
            var col = Theme.Fade(color, beat);
            DrawCylinderEx(corner, corner + new Vector3(dir.X * lx, 0, 0), w, w, 5, col);
            DrawCylinderEx(corner, corner + new Vector3(0, dir.Y * ly, 0), w, w, 5, col);
            DrawCylinderEx(corner, corner + new Vector3(0, 0, dir.Z * lz), w, w, 5, col);
        }
    }

    // ---------------------------------------------------------------- pops and puffs

    readonly List<(BoundingBox Box, double Start, bool Gone)> fx = new();

    /// <summary>Something was placed (a pop) or deleted (a puff) here.</summary>
    void Fx(BoundingBox b, bool gone)
    {
        if (Input.Headless || (b.Max - b.Min).Length() > 60f) return;
        fx.Add((b, Clock.Now, gone));
        if (fx.Count > 60) fx.RemoveAt(0);
    }

    void FxFor(IEnumerable<Sel> things, bool gone)
    {
        foreach (var s in things)
            if (LevelItems.Exists(L, s)) Fx(LevelItems.Bounds(L, s), gone);
    }

    void DrawFx()
    {
        double now = Clock.Now;
        fx.RemoveAll(f => now - f.Start > 0.45);
        foreach (var f in fx)
        {
            float t = (float)((now - f.Start) / 0.45);
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);
            Vector3 c = (f.Box.Min + f.Box.Max) / 2, size = f.Box.Max - f.Box.Min;
            var foot = new Vector3(c.X, f.Box.Min.Y + 0.03f, c.Z);
            float r = MathF.Max(size.X, size.Z) * 0.5f;
            if (!f.Gone)
            {
                // Placed: it lands with a soft flash that settles, and a ring spreading over the ground.
                float s = 1.14f - 0.14f * ease;
                DrawCubeV(c, size * s, Theme.Fade(Theme.Hex(0xFFF2CC), 0.4f * (1f - ease)));
                for (int k = 0; k < 2; k++)
                    DrawCircle3D(foot, r * (1f + ease * (0.9f + k * 0.25f)) + 0.2f, Vector3.UnitX, 90f, Theme.Fade(Theme.Hex(0xFFF2CC), 0.8f * (1f - t)));
            }
            else
            {
                // Deleted: it shrinks away in a red wash, with a few puffs drifting up.
                DrawCubeV(c, size * (1f - 0.35f * ease), Theme.Fade(Theme.Danger, 0.38f * (1f - ease)));
                for (int k = 0; k < 6; k++)
                {
                    float a = k * 1.047f + (float)f.Start;
                    var p = c + new Vector3(MathF.Cos(a) * r * (0.4f + ease * 0.7f), size.Y * 0.2f + ease * 0.8f, MathF.Sin(a) * r * (0.4f + ease * 0.7f));
                    DrawSphereEx(p, (0.12f + 0.2f * ease) * MathF.Min(1.5f, 0.5f + r), 4, 6, Theme.Fade(Theme.Hex(0xE8DCC0), 0.55f * (1f - t)));
                }
            }
        }
    }

    // ---------------------------------------------------------------- the frame around it all

    double openedAt;
    string windowTitle = "";

    /// <summary>The level's name in the window title, with a * while there are unsaved changes.</summary>
    void UpdateWindowTitle()
    {
        if (Input.Headless) return;
        string name = L.Name.Length > 0 ? L.Name : "Untitled level";
        string title = $"{name}{(EditorSession.Dirty ? " *" : "")}  ·  Relic Level Editor";
        if (title == windowTitle) return;
        windowTitle = title;
        SetWindowTitle(title);
    }

    /// <summary>The editor fades in from dark when it opens (and when you come back from playing).</summary>
    void DrawOpeningFade()
    {
        if (Input.Headless) return;
        float t = (float)((Clock.Now - openedAt) / 0.35);
        if (t >= 1f) return;
        DrawRectangle(0, 0, GetScreenWidth(), GetScreenHeight(), Theme.Fade(Theme.Chrome, (1f - t) * (1f - t)));
    }

    /// <summary>The mouse cursor says what a click will do: a hand over things, a cross while placing or drawing, arrows while moving.</summary>
    void PickCursor(bool overUi)
    {
        if (overUi) return;   // the widgets pick their own
        if (drag is Drag.Move or Drag.Handle or Drag.Pan || looking) Ui.Cursor = MouseCursor.ResizeAll;
        else if (EditorSession.Tool is Tool.Stamp or Tool.Draw or Tool.Erase or Tool.Foliage) Ui.Cursor = MouseCursor.Crosshair;
        else if (hovered != null) Ui.Cursor = MouseCursor.PointingHand;
    }
}
