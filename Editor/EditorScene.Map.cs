using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The overview map (bottom left): the whole level from above, north up, drawn like a page of an
/// explorer's notebook. Ground, blocks, events, the player start, enemies and treasure are marked,
/// and the wedge shows where you're looking. Click or drag on it to look somewhere else.
/// Plus "This level": the level's own settings (name, opening line, water, which way you start).
/// </summary>
public sealed partial class EditorScene
{
    Rectangle MapRect(Rectangle dock) => new(M, dock.Y - 12 - 196, 260, 196);

    void DrawMiniMap(Rectangle dock)
    {
        if (!EditorSession.ShowMap || EditorSession.Advanced) return;
        var r = MapRect(dock);
        Ui.Block(r);
        Ui.Paper(r, false);
        Ui.Caps("Map", r.X + 14, r.Y + 9, Theme.TextDim);
        Ui.Text("N", r.X + r.Width - 28, r.Y + 6, 13, Theme.TextDim, bold: true);
        DrawTriangle(new Vector2(r.X + r.Width - 36, r.Y + 8), new Vector2(r.X + r.Width - 40, r.Y + 18), new Vector2(r.X + r.Width - 32, r.Y + 18), Theme.TextDim);
        var inner = new Rectangle(r.X + 10, r.Y + 26, r.Width - 20, r.Height - 36);

        // What's in the level (big scenery like far-off islands left out, so the map isn't all sea).
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        void Grow(float x, float z) { minX = MathF.Min(minX, x); maxX = MathF.Max(maxX, x); minZ = MathF.Min(minZ, z); maxZ = MathF.Max(maxZ, z); }
        // Frame where most things are: the far-off and the huge (horizon islands, sea floors, one stray
        // piece out at sea) are left out by keeping the middle 96% of block edges.
        var xs = new List<float>(); var zs = new List<float>();
        foreach (var b in L.Boxes)
        {
            var a = b.Bounds();
            if ((a.Max.X - a.Min.X) * (a.Max.Z - a.Min.Z) > 1600f) continue;
            xs.Add(a.Min.X); xs.Add(a.Max.X); zs.Add(a.Min.Z); zs.Add(a.Max.Z);
        }
        if (xs.Count > 0)
        {
            xs.Sort(); zs.Sort();
            int lo = (int)(xs.Count * 0.02f), hi = Math.Max(lo, xs.Count - 1 - (int)(xs.Count * 0.02f));
            Grow(xs[lo], zs[lo]); Grow(xs[hi], zs[hi]);
        }
        if (L.TileMap is { } tm)
            foreach (var c in tm.Cells) { Grow(c[0] * tm.CellSize, c[1] * tm.CellSize); Grow((c[0] + 1) * tm.CellSize, (c[1] + 1) * tm.CellSize); }
        Vector3 spawn = LevelLoader.ToVector3(L.PlayerSpawn);
        Grow(spawn.X, spawn.Z);
        foreach (var g in L.Guards) Grow(g.Position[0], g.Position[2]);
        foreach (var t in L.Treasures.Concat(L.Glints).Concat(L.AmmoPickups)) Grow(t[0], t[2]);
        if (minX > maxX) { minX = -20; maxX = 20; minZ = -20; maxZ = 20; }
        const float pad = 4f;
        float spanX = maxX - minX + pad * 2, spanZ = maxZ - minZ + pad * 2;
        float scale = MathF.Min(inner.Width / spanX, inner.Height / spanZ);
        float mx = (minX + maxX) / 2, mz = (minZ + maxZ) / 2;
        var mc = new Vector2(inner.X + inner.Width / 2, inner.Y + inner.Height / 2);
        // North (+Z) is up; looking north, east (-X) is on the right, the same as the 3D view.
        Vector2 Map(float x, float z) => new(mc.X - (x - mx) * scale, mc.Y - (z - mz) * scale);
        Rectangle MapBox(float x0, float z0, float x1, float z1)
        {
            Vector2 a = Map(x0, z0), b = Map(x1, z1);
            return new Rectangle(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(1f, MathF.Abs(a.X - b.X)), MathF.Max(1f, MathF.Abs(a.Y - b.Y)));
        }

        BeginScissorMode((int)inner.X, (int)inner.Y, (int)inner.Width, (int)inner.Height);
        Color paper = Theme.Hex(0xE3CFA2), ink = Theme.Hex(0x4A3420);
        DrawRectangleRec(inner, L.WaterLevel != null ? Theme.Hex(0xA9BDA8) : Theme.Hex(0xDCC69A));
        if (L.WaterLevel != null)          // little wave marks, the way old maps draw the sea
            for (float wy = inner.Y + 8; wy < inner.Y + inner.Height; wy += 14)
                for (float wx = inner.X + ((int)(wy / 14) % 2) * 9; wx < inner.X + inner.Width; wx += 18)
                    DrawLineBezier(new Vector2(wx, wy), new Vector2(wx + 7, wy), 1f, Theme.Fade(Theme.Hex(0x5E7E7A), 0.55f));

        if (L.TileMap is { } map)
            foreach (var c in map.Cells)
            {
                var cell = MapBox(c[0] * map.CellSize, c[1] * map.CellSize, (c[0] + 1) * map.CellSize, (c[1] + 1) * map.CellSize);
                Color mat = MathUtil.ParseHexColor(TileMapData.MaterialColor(c[3]), Color.Gray);
                DrawRectangleRec(cell, Mix(paper, MathUtil.Shade(mat, 1f - 0.08f * Math.Max(0, c[2])), 0.6f));
            }

        // Blocks: higher ones inked darker, like hill shading; events as dashed coloured outlines.
        foreach (var b in L.Boxes.OrderBy(b => b.Bounds().Max.Y))
        {
            var a = b.Bounds();
            var rr = MapBox(a.Min.X, a.Min.Z, a.Max.X, a.Max.Z);
            if (b.HasBehavior && (b.Hidden || !b.Solid))
            {
                DrawRectangleLinesEx(rr, 1.5f, LevelItems.EventColor(b));
                continue;
            }
            if (b.Hidden) continue;
            float height = Math.Clamp((a.Max.Y - (L.WaterLevel ?? 0f)) / 12f, 0f, 1f);
            Color fill = Mix(paper, MathUtil.ParseHexColor(b.Color, Color.Gray), 0.45f);
            DrawRectangleRec(rr, MathUtil.Shade(fill, 1f - 0.3f * height));
            if (rr.Width > 3 && rr.Height > 3) DrawRectangleLinesEx(rr, 1f, Theme.Fade(ink, 0.35f + 0.4f * height));
        }

        foreach (var t in L.Treasures.Concat(L.Glints)) DrawCircleV(Map(t[0], t[2]), 2.5f, Theme.Hex(0xC8962C));
        foreach (var a in L.AmmoPickups) DrawCircleV(Map(a[0], a[2]), 2.2f, Theme.Hex(0x6B7D3A));
        foreach (var g in L.Guards)
        {
            var p = Map(g.Position[0], g.Position[2]);
            DrawLineEx(p - new Vector2(3.5f, 3.5f), p + new Vector2(3.5f, 3.5f), 2f, Theme.Accent);    // X marks the enemy
            DrawLineEx(p + new Vector2(-3.5f, 3.5f), p + new Vector2(3.5f, -3.5f), 2f, Theme.Accent);
        }

        // Player start: an arrow the way you'll face.
        float sy = L.PlayerSpawnYawDegrees * MathF.PI / 180f;
        var sp = Map(spawn.X, spawn.Z);
        var sd = new Vector2(-MathF.Sin(sy), -MathF.Cos(sy));
        var ss = new Vector2(-sd.Y, sd.X);
        DrawTriangle(sp + sd * 8, sp - sd * 4 - ss * 5, sp - sd * 4 + ss * 5, Theme.Good);
        DrawTriangle(sp + sd * 8, sp - sd * 4 + ss * 5, sp - sd * 4 - ss * 5, Theme.Good);

        // Where you're looking: a wedge from the middle of the view.
        var fp = Map(EditorSession.Focus.X, EditorSession.Focus.Z);
        float yaw = EditorSession.Yaw;
        var fd = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        float reach = Math.Clamp(EditorSession.Distance * scale * 0.7f, 14f, 60f);
        Vector2 Turn(Vector2 v, float a) => new(v.X * MathF.Cos(a) - v.Y * MathF.Sin(a), v.X * MathF.Sin(a) + v.Y * MathF.Cos(a));
        Vector2 back = fp - fd * reach * 0.6f;
        DrawTriangle(back, back + Turn(fd, 0.5f) * reach, back + Turn(fd, -0.5f) * reach, Theme.Fade(ink, 0.12f));
        DrawTriangle(back, back + Turn(fd, -0.5f) * reach, back + Turn(fd, 0.5f) * reach, Theme.Fade(ink, 0.12f));
        DrawCircleV(fp, 3f, ink);
        EndScissorMode();
        DrawRectangleLinesEx(inner, 1f, Theme.Fade(ink, 0.6f));

        if (Ui.Hover(inner))
        {
            Ui.Hint = "The whole level from above, north up. Click or drag to look there";
            if (Ui.Down && dialog == Dialog.None)
            {
                var m = Ui.Mouse;
                float wx = mx - (m.X - mc.X) / scale, wz = mz - (m.Y - mc.Y) / scale;
                EditorSession.Focus = new Vector3(wx, EditorSession.Focus.Y, wz);
                UpdateCamera();
            }
        }
        Clickable["map"] = inner;
    }

    static Color Mix(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)255);

    // ================================================================ This level

    bool DrawLevelDialog(Rectangle box, float x, float y, float cw)
    {
        Ui.Title("This level", x, y - 8, 36, Theme.Text);
        y += 30;
        Ui.Text("Settings for this level only. You see changes straight away (Ctrl+Z undoes them).", x, y, 13, Theme.TextDim);
        y += 32;
        const float label = 150f;

        Ui.Text("Name", x, y + 6, 15, Theme.TextDim);
        if (Ui.TextField("level-name", new Rectangle(x + label, y, cw - label, 30), L.Name, out string name, "The level's name (shown at the top while you edit)"))
            Edit("level-name", () => L.Name = name);
        y += 40;
        Ui.Text("Opening line", x, y + 6, 15, Theme.TextDim);
        if (Ui.TextField("level-open", new Rectangle(x + label, y, cw - label, 30), L.StartSubtitle ?? "", out string open,
                         "A line of subtitle when the level starts", "Nothing"))
            Edit("level-open", () => L.StartSubtitle = open.Length > 0 ? open : null);
        y += 48;

        Ui.SectionHeader(new Rectangle(x - 6, y, cw + 6, 24), "The start");
        y += 32;
        string[] dirs = { "north", "west", "south", "east" };
        int q = ((int)MathF.Round(L.PlayerSpawnYawDegrees / 90f) % 4 + 4) % 4;
        Ui.Text("The player faces", x, y + 6, 15, Theme.TextDim);
        Ui.Text(dirs[q], x + label, y + 6, 15, Theme.Text, bold: true);
        if (Ui.IconButton(new Rectangle(x + label + 80, y, 110, 30), Icon.Turn, "Turn", Ui.Style.Normal, "A quarter turn (or select the player start and press R)"))
            Change(() => LevelItems.Rotate(L, new Sel(Kind.Spawn, 0)));
        y += 46;

        Ui.SectionHeader(new Rectangle(x - 6, y, cw + 6, 24), "Water");
        y += 32;
        bool hasWater = L.WaterLevel != null;
        if (Ui.Toggle(new Rectangle(x, y, cw, 30), "Sea or river around the level", hasWater, out bool water,
                      "Water you can fall into (boats and the rescue plane need it)"))
            Change(() => L.WaterLevel = water ? 0f : null);
        y += 38;
        if (L.WaterLevel is float level)
        {
            Ui.Text("Water height", x, y + 6, 15, Theme.TextDim);
            if (Ui.IconButton(new Rectangle(x + label, y, 34, 30), Icon.Minus, "", Ui.Style.Normal, "Lower the water half a meter"))
                Edit("level-water", () => L.WaterLevel = level - 0.5f);
            Ui.Text(Ui.Format(level) + " m", x + label + 46, y + 6, 15, Theme.Text, bold: true);
            if (Ui.IconButton(new Rectangle(x + label + 110, y, 34, 30), Icon.Place, "", Ui.Style.Normal, "Raise the water half a meter"))
                Edit("level-water", () => L.WaterLevel = level + 0.5f);
            y += 40;
            Ui.Text("Waves", x, y + 6, 15, Theme.TextDim);
            bool calm = L.WaveScale < 0.5f;
            if (Ui.Button(new Rectangle(x + label, y, 120, 30), "Calm river", calm ? Ui.Style.Accent : Ui.Style.Normal, "Gentle ripples (streams, lagoons)"))
                Change(() => L.WaveScale = 0.06f);
            if (Ui.Button(new Rectangle(x + label + 128, y, 120, 30), "Ocean swell", calm ? Ui.Style.Normal : Ui.Style.Accent, "Rolling sea waves"))
                Change(() => L.WaveScale = 1f);
            y += 40;
        }

        return Ui.Button(new Rectangle(x + cw - 130, box.Y + box.Height - 52, 130, 34), "Done", Ui.Style.Accent);
    }
}
