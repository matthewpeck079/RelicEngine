using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The Foliage tool: paint bushes, ferns, broad leaves and grass over the level with a round brush,
/// the way open-world editors do. Pick one or more kinds, a brush size and how thick it grows, then drag.
/// Plants land on whatever is under the brush (ground, rocks, ruins), never in the water, and keep their
/// distance from each other so they grow naturally instead of piling up. Erase (or hold Ctrl) takes them away.
/// Everything goes in the level's foliage layer (FoliageLayer), drawn by FoliageRenderer.
/// </summary>
public sealed partial class EditorScene
{
    FoliageRenderer? foliage;
    bool foliagePainting;
    bool foliageBrushValid;
    Vector3 foliageBrushAt;
    readonly Random foliageRng = new(1234);

    static readonly float[] FoliageSizes = { 1f, 2f, 3f, 5f, 8f };
    static readonly (string Name, string Hint, float Spread)[] Densities =
    {
        ("Sparse", "A plant here and there, with ground showing between", 2.3f),
        ("Normal", "Plants growing close, the way they do in a jungle", 1.3f),
        ("Thick", "As dense as they'll grow: a wall of leaves", 1.0f),
    };

    void RebuildFoliage() => foliage = L.Foliage != null ? new FoliageRenderer(L) : null;

    // For the self-test.
    internal int TestFoliageCount => FoliageLayer.Count(L);
    internal FoliageRenderer? TestFoliageRenderer => foliage;

    void FoliageShortcuts()
    {
        if (IsKeyPressed(KeyboardKey.LeftBracket) || IsKeyPressed(KeyboardKey.RightBracket))
        {
            int k = Array.IndexOf(FoliageSizes, EditorSession.FoliageRadius);
            k = Math.Clamp((k < 0 ? 2 : k) + (IsKeyPressed(KeyboardKey.RightBracket) ? 1 : -1), 0, FoliageSizes.Length - 1);
            EditorSession.FoliageRadius = FoliageSizes[k];
            Say($"Foliage brush: {EditorSession.FoliageRadius:0} m across the middle", Theme.TextDim);
        }
        if (IsKeyPressed(KeyboardKey.X)) EditorSession.FoliageErase = !EditorSession.FoliageErase;
    }

    void FoliageMouse(bool overUi)
    {
        foliageBrushValid = !overUi && SurfaceUnder(Ui.Mouse, out foliageBrushAt, null, snap: false);
        if (Ui.Pressed && foliageBrushValid)
        {
            PushUndo();
            lastEditId = "";
            foliagePainting = true;
        }
        if (foliagePainting && Ui.Down && foliageBrushValid) FoliageDab(foliageBrushAt);
        if (!Ui.Down) foliagePainting = false;
    }

    bool Erasing => EditorSession.FoliageErase || IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);

    /// <summary>One dab of the brush: plant (or take away) under the brush circle.</summary>
    void FoliageDab(Vector3 at)
    {
        float r = EditorSession.FoliageRadius;
        var kinds = EditorSession.FoliageKinds.Select(FoliageTypes.Find).OfType<FoliageType>().ToList();
        if (Erasing)
        {
            if (FoliageLayer.RemoveWithin(L, at, r, EditorSession.FoliageKinds) > 0) FoliageChanged();
            return;
        }
        if (kinds.Count == 0) { Say("Pick a kind of foliage first", Theme.Danger); return; }

        float spread = Densities[Math.Clamp(EditorSession.FoliageDensity, 0, Densities.Length - 1)].Spread;
        int tries = Math.Clamp((int)(r * r * 1.2f) + 2, 3, 60);
        bool changed = false;
        for (int i = 0; i < tries; i++)
        {
            // A random spot under the brush, dropped onto whatever is there.
            float a = foliageRng.NextSingle() * MathF.Tau, d = MathF.Sqrt(foliageRng.NextSingle()) * r;
            var from = new Vector3(at.X + MathF.Cos(a) * d, at.Y + 6f, at.Z + MathF.Sin(a) * d);
            if (!world.Raycast(from, -Vector3.UnitY, 14f, out float dist, out var hit, c => c.Solid) || hit == null) continue;
            var p = from - new Vector3(0f, dist, 0f);
            if (MathF.Abs(p.Y - hit.Bounds.Max.Y) > 0.05f) continue;           // only on top of things, not their sides
            if (L.WaterLevel is float wl && p.Y < wl + 0.05f) continue;         // nothing growing under water
            if (hit.Bounds.Size.X < 0.8f || hit.Bounds.Size.Z < 0.8f) continue; // not on ledges and posts
            var kind = kinds[foliageRng.Next(kinds.Count)];
            float size = kind.MinSize + foliageRng.NextSingle() * (kind.MaxSize - kind.MinSize);
            float spacing = kind.Spacing * spread * (kind.SizeIsRadius ? size : 1f);
            if (FoliageLayer.Crowded(L, p, spacing)) continue;
            FoliageLayer.Add(L, kind.Name, p, size, foliageRng.NextSingle() * 360f);
            changed = true;
        }
        if (changed) FoliageChanged();
    }

    void FoliageChanged()
    {
        EditorSession.Dirty = true;
        RebuildFoliage();
    }

    /// <summary>The brush in the level: a ring on the ground (red while erasing), and a soft disc inside it.</summary>
    void DrawFoliageBrush()
    {
        if (EditorSession.Tool != Tool.Foliage || !foliageBrushValid || looking) return;
        Color c = Erasing ? Theme.Danger : Theme.Good;
        float r = EditorSession.FoliageRadius;
        Vector3 at = foliageBrushAt + new Vector3(0f, 0.06f, 0f);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthTest();
        const int N = 48;
        for (int i = 0; i < N; i++)
        {
            float a0 = i / (float)N * MathF.Tau, a1 = (i + 1) / (float)N * MathF.Tau;
            var p0 = at + new Vector3(MathF.Cos(a0) * r, 0f, MathF.Sin(a0) * r);
            var p1 = at + new Vector3(MathF.Cos(a1) * r, 0f, MathF.Sin(a1) * r);
            DrawLine3D(p0, p1, c);
            DrawLine3D(p0 + new Vector3(0f, 0.02f, 0f), p1 + new Vector3(0f, 0.02f, 0f), c);
            DrawTriangle3D(at, p1, p0, Theme.Fade(c, 0.12f));
            DrawTriangle3D(at, p0, p1, Theme.Fade(c, 0.12f));
        }
        DrawLine3D(at, at + new Vector3(0f, 1.2f, 0f), c);
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
    }

    /// <summary>The bottom bar while painting foliage: kinds, brush size, density, paint / erase.</summary>
    void DrawFoliageBar(Rectangle dock)
    {
        float x = dock.X + 142, y = dock.Y + 12;
        Ui.Title("Paint foliage", x, y - 2, 28, Theme.Text);
        int total = FoliageLayer.Count(L);
        Ui.Text($"Drag in your level to grow plants.  Ctrl or Erase takes them away.  [ ] brush size.   {total} plant{(total == 1 ? "" : "s")} in this level",
                x + 178, y + 9, 13, Theme.TextDim);

        // Brush size, top right
        float sx = dock.X + dock.Width - 14 - FoliageSizes.Length * 44;
        Ui.Caps("Brush", sx - 50, y + 12, Theme.TextDim, 10);
        for (int k = 0; k < FoliageSizes.Length; k++)
        {
            float n = FoliageSizes[k];
            var r = new Rectangle(sx + k * 44, y, 40, 34);
            Clickable["fsize:" + n] = r;
            bool on = MathF.Abs(EditorSession.FoliageRadius - n) < 0.01f, hover = Ui.Hover(r);
            if (hover) Ui.Hint = $"Brush {n * 2:0} m across   ([ and ] change it)";
            var pr = Ui.Pop("fsize" + n, r, hover && !on, hover && Ui.Down);
            Ui.RoundFill(pr, on ? Theme.Fade(Theme.Good, 0.2f) : hover ? Theme.ButtonHover : Theme.PanelAlt, 8f);
            if (on) Ui.RoundLine(pr, Theme.Good, 8f);
            DrawCircle((int)(pr.X + pr.Width / 2), (int)(pr.Y + pr.Height / 2), 3 + k * 2.6f, on ? Theme.Good : Theme.TextDim);
            if (hover && Ui.Pressed) EditorSession.FoliageRadius = n;
        }

        var strip = new Rectangle(dock.X + 138, dock.Y + 52, dock.Width - 148, dock.Height - 58);
        float cx = strip.X + 4;

        // Kinds: click to switch each on or off (several on = a mix)
        Ui.Caps("Grow", cx, strip.Y + 4, Theme.TextDim, 10);
        foreach (var t in FoliageTypes.All)
        {
            var r = new Rectangle(cx, strip.Y + 22, 104, strip.Height - 32);
            Clickable["foliage:" + t.Title] = r;
            bool on = EditorSession.FoliageKinds.Contains(t.Name), hover = Ui.Hover(r);
            if (hover) Ui.Hint = $"{t.Title}: {t.Hint}" + (on ? "   (click to leave it out)" : "   (click to grow it too)");
            var pr = Ui.Pop("fkind" + t.Name, r, hover, hover && Ui.Down, 1.06f);
            if (hover || on) Ui.Shadow(pr, 10f, 6);
            Ui.RoundFill(pr, on || hover ? Theme.Raised : Theme.PanelAlt, 10f);
            if (on) Ui.RoundLine(pr, Theme.Good, 10f, 2f);
            DrawFoliagePicture(t, new Rectangle(pr.X + 8, pr.Y + 6, pr.Width - 16, pr.Height - 32));
            float lw = Ui.Measure(t.Title, 13, on);
            Ui.Text(t.Title, pr.X + (pr.Width - lw) / 2, pr.Y + pr.Height - 22, 13, on ? Theme.Good : Theme.Text, bold: on);
            int count = FoliageLayer.Count(L, t.Name);
            if (count > 0)
            {
                string cs = count.ToString();
                Ui.Caps(cs, pr.X + pr.Width - 8 - Ui.MeasureCaps(cs, 9), pr.Y + 6, Theme.TextDim, 9);
            }
            if (hover && Ui.Pressed && !EditorSession.FoliageKinds.Remove(t.Name)) EditorSession.FoliageKinds.Add(t.Name);
            cx += 112;
        }
        DrawRectangle((int)cx + 2, (int)strip.Y + 10, 1, (int)strip.Height - 30, Theme.Border);
        cx += 14;

        // How thick it grows
        Ui.Caps("How thick", cx, strip.Y + 4, Theme.TextDim, 10);
        for (int k = 0; k < Densities.Length; k++)
        {
            var r = new Rectangle(cx, strip.Y + 22 + k * 30, 96, 26);
            Clickable["density:" + Densities[k].Name] = r;
            bool on = EditorSession.FoliageDensity == k;
            if (Ui.Button(r, Densities[k].Name, on ? Ui.Style.Accent : Ui.Style.Normal, Densities[k].Hint)) EditorSession.FoliageDensity = k;
        }
        cx += 108;

        // Paint or erase
        Ui.Caps("Brush does", cx, strip.Y + 4, Theme.TextDim, 10);
        var paint = new Rectangle(cx, strip.Y + 22, 96, 40);
        var erase = new Rectangle(cx, strip.Y + 66, 96, 40);
        Clickable["foliage-paint"] = paint;
        Clickable["foliage-erase"] = erase;
        if (Ui.Button(paint, "Plant", !EditorSession.FoliageErase ? Ui.Style.Accent : Ui.Style.Normal, "Dragging grows plants")) EditorSession.FoliageErase = false;
        if (Ui.Button(erase, "Erase", EditorSession.FoliageErase ? Ui.Style.Danger : Ui.Style.Normal, "Dragging takes plants away (X switches; holding Ctrl erases too)"))
            EditorSession.FoliageErase = true;
        cx += 108;

        // Old-style plant scenery in this level? Offer to move it into the foliage layer.
        int old = L.Decor.Count(d => d.Shape is "bush" or "fern" or "grass");
        if (old > 0 && cx + 200 < strip.X + strip.Width)
        {
            var conv = new Rectangle(cx, strip.Y + 22, 200, 40);
            Clickable["foliage-convert"] = conv;
            if (Ui.Button(conv, $"Make {old} plants foliage", Ui.Style.Normal,
                          "This level has bushes, ferns and grass placed one by one as scenery. Turn them into painted foliage (faster, sways, parts round the player)"))
            {
                Change(() => FoliageLayer.ConvertDecor(L));
                Say($"{FoliageLayer.Count(L)} plants are foliage now", Theme.Good);
            }
        }
    }

    /// <summary>A little drawing of a kind of foliage for its card.</summary>
    static void DrawFoliagePicture(FoliageType t, Rectangle r)
    {
        Color c = RelicEngine.Core.MathUtil.ParseHexColor(t.Swatch, Color.Green);
        Color dark = RelicEngine.Core.MathUtil.Shade(c, 0.7f), light = RelicEngine.Core.MathUtil.Shade(c, 1.25f);
        float bx = r.X + r.Width / 2, by = r.Y + r.Height;
        switch (t.Name)
        {
            case "bush":
                DrawCircle((int)(bx - 14), (int)(by - 12), 13, dark);
                DrawCircle((int)(bx + 14), (int)(by - 12), 13, dark);
                DrawCircle((int)bx, (int)(by - 22), 17, c);
                DrawCircle((int)(bx - 6), (int)(by - 28), 8, light);
                break;
            case "grass":
                for (int i = -4; i <= 4; i++)
                    DrawLineEx(new Vector2(bx + i * 3, by), new Vector2(bx + i * 7 + (i % 2) * 4, by - 26 - (4 - Math.Abs(i)) * 3), 2.5f, i % 2 == 0 ? c : light);
                break;
            default:
                for (int i = 0; i < 7; i++)
                {
                    float a = (-150f + i * 20f) * MathF.PI / 180f;
                    var tip = new Vector2(bx + MathF.Cos(a) * 30, by - 4 + MathF.Sin(a) * 30);
                    float w = t.Name == "broadleaf" ? 6f : 3f;
                    DrawLineEx(new Vector2(bx, by - 2), tip, w, i % 2 == 0 ? c : dark);
                    if (t.Name == "broadleaf") DrawCircleV(tip, 6f, i % 2 == 0 ? c : dark);
                }
                break;
        }
    }
}
