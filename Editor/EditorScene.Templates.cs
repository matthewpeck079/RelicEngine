using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>A whole-level mood in one click (like picking a theme in Mario Maker): sky, sunlight, fog and water colors.</summary>
public sealed record LevelLook(string Name, string Description, string Horizon, string Top, string Sun, float Strength,
                               string Shade, float[] SunDirection, float FogStart, float FogEnd, string Deep, string Shallow)
{
    public void ApplyTo(LevelData l)
    {
        l.SkyColor = Horizon;
        l.SkyTopColor = Top;
        var old = l.Lighting;
        l.Lighting = new LightingData
        {
            SunColor = Sun, SunStrength = Strength, AmbientColor = Shade,
            SunDirection = (float[])SunDirection.Clone(), FogStart = FogStart, FogEnd = FogEnd,
        };
        l.Lighting.CopyAtmosphereFrom(old); // mist, moss and the rest are the level's own, not the look's
        l.WaterDeepColor = Deep;
        l.WaterShallowColor = Shallow;
    }
}

/// <summary>A world to start a new level from.</summary>
public sealed record LevelStart(string Name, string Description, LevelLook Look, Action<LevelData> Build);

public sealed partial class EditorScene
{
    public static readonly LevelLook[] Looks =
    {
        new("Jungle day", "Green haze, warm sun through the trees", "#B4C2A0", "#8FA886", "#FFE6B8", 0.75f, "#8E9C84",
            new[] { 0.35f, 0.85f, 0.3f }, 20f, 115f, "#2C4A3C", "#4E7A60"),
        new("Sunny sea", "Clear blue sky and bright water", "#B8CADB", "#4F86C0", "#FFF2D8", 0.85f, "#8A9298",
            new[] { 0.45f, 0.75f, 0.35f }, 60f, 320f, "#1F4F6E", "#3E87A0"),
        new("Golden evening", "Low orange sun and long shadows", "#E8B98A", "#6E7FA8", "#FFC27A", 0.9f, "#7C6E78",
            new[] { 0.85f, 0.3f, 0.2f }, 40f, 220f, "#2A3E5A", "#5B7E8E"),
        new("Misty morning", "Pale, soft light and thick fog", "#C9CFC8", "#A9B6B8", "#FFF4E0", 0.55f, "#A2AAA6",
            new[] { 0.3f, 0.5f, 0.6f }, 8f, 70f, "#3A5552", "#6E8C86"),
        new("Stormy", "Dark clouds, grey sea, flat light", "#7E8890", "#4A535C", "#D8DEE4", 0.45f, "#5E666E",
            new[] { 0.2f, 0.9f, 0.3f }, 25f, 160f, "#18303C", "#3B5A66"),
        new("Night", "Moonlight and deep blue shadows", "#2A3550", "#0E1424", "#9FB4E0", 0.5f, "#2E3A58",
            new[] { -0.4f, 0.7f, 0.4f }, 15f, 120f, "#0C1C2A", "#1E3A4E"),
    };

    public static readonly LevelStart[] Starts =
    {
        new("Empty", "A flat patch of ground to build on", Looks[0], _ => { }),
        new("Jungle clearing", "Ground, trees, bushes, rocks and old ruins round the edge", Looks[0], l =>
        {
            l.Boxes[0].Size = new[] { 70f, 1f, 70f };
            var rng = new Random(7);
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * MathF.Tau + (float)rng.NextDouble() * 0.2f, r = 22f + (float)rng.NextDouble() * 9f;
                AddPiece(l, i % 3 == 0 ? "Boulder" : "Tree", new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r));
            }
            for (int i = 0; i < 24; i++)
            {
                float a = (float)rng.NextDouble() * MathF.Tau, r = 8f + (float)rng.NextDouble() * 18f;
                AddPiece(l, (i % 3) switch { 0 => "Bush", 1 => "Big leaves", _ => "Grass" }, new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r));
            }
            for (int i = 0; i < 10; i++)
                AddPiece(l, "Leaf litter", new Vector3((float)rng.NextDouble() * 30f - 15f, 0, (float)rng.NextDouble() * 30f - 15f));
            AddPiece(l, "Ruin wall", new Vector3(-6, 0, 14));
            AddPiece(l, "Ruin block", new Vector3(-1, 0, 14));
            AddPiece(l, "Column", new Vector3(5, 0, 13));
        }),
        new("Island at sea", "A sandy island in open water: ready for boats and the rescue plane", Looks[1], l =>
        {
            l.WaterLevel = 0f;
            l.Boxes[0].Position = new[] { 0f, 0.4f, 0f };
            l.Boxes[0].Size = new[] { 30f, 1f, 30f };
            l.Boxes[0].Color = "#C9B27A";
            l.Boxes[0].Tag = "hull";
            l.Boxes[0].Surface = null;
            l.PlayerSpawn = new[] { 0f, 0.9f, 0f };
            var p = new Vector3(0, 0.9f, 0);
            AddPiece(l, "Boulder", p + new Vector3(10, 0, 9));
            AddPiece(l, "Flat rock", p + new Vector3(-11, 0, -8));
            AddPiece(l, "Tree", p + new Vector3(-8, 0, 9));
            AddPiece(l, "Tree", p + new Vector3(7, 0, -10));
            AddPiece(l, "Bush", p + new Vector3(-5, 0, 11));
            AddPiece(l, "Pebbles", p + new Vector3(4, 0, 4));
            AddPiece(l, "Distant island", new Vector3(0, 0, 0));
        }),
        new("Draw your own", "Grass you can reshape with the Draw tool: raise hills, dig holes, draw walls", Looks[0], l =>
        {
            l.Boxes.Clear();
            l.TileMap = TileMapData.Square(16);
        }),
        new("Ancient ruins", "A stone courtyard with walls and columns", Looks[2], l =>
        {
            l.Boxes[0].Color = "#7F7B66";
            l.Boxes[0].Surface = "stone";
            for (int i = -2; i <= 2; i++)
            {
                AddPiece(l, "Column", new Vector3(i * 5f, 0, 12));
                AddPiece(l, "Column", new Vector3(i * 5f, 0, -12));
            }
            AddPiece(l, "Ruin wall", new Vector3(-15, 0, 0)).ForEach(s => { if (s.Kind == Kind.Box) l.Boxes[s.Index].Turn = 1; });
            AddPiece(l, "Ruin wall", new Vector3(15, 0, 0)).ForEach(s => { if (s.Kind == Kind.Box) l.Boxes[s.Index].Turn = 1; });
            AddPiece(l, "Ruin block", new Vector3(-4, 0, 4));
            AddPiece(l, "Carved glyphs", new Vector3(0, 0, 12));
            for (int i = 0; i < 6; i++) AddPiece(l, "Grass", new Vector3(-10 + i * 4, 0, 8 - (i % 2) * 14));
        }),
    };

    /// <summary>Adds a picture from the Add panel straight into a level (for building a start world).</summary>
    static List<Sel> AddPiece(LevelData l, string title, Vector3 at)
    {
        for (int t = 0; t < Palette.Tabs.Length; t++)
            if (Palette.For(t, l).FirstOrDefault(e => e.Title == title) is PaletteEntry e) return e.Add(l, at);
        return new List<Sel>();
    }

    internal static LevelData MakeStart(int index, string name)
    {
        var start = Starts[Math.Clamp(index, 0, Starts.Length - 1)];
        var l = NewLevel(name);
        start.Look.ApplyTo(l);
        start.Build(l);
        return l;
    }

    int newStart;

    /// <summary>Two little sky-colored cards per look/start (used in the New window and the look picker).</summary>
    static void DrawLookSwatch(Rectangle r, LevelLook look, bool water)
    {
        var top = RelicEngine.Core.MathUtil.ParseHexColor(look.Top, Color.SkyBlue);
        var horizon = RelicEngine.Core.MathUtil.ParseHexColor(look.Horizon, Color.SkyBlue);
        var ground = water ? RelicEngine.Core.MathUtil.ParseHexColor(look.Shallow, Color.Blue) : Theme.Hex(0x4A5236);
        float split = r.Y + r.Height * 0.62f;
        Raylib.DrawRectangleGradientV((int)r.X, (int)r.Y, (int)r.Width, (int)(split - r.Y), top, horizon);
        Raylib.DrawRectangle((int)r.X, (int)split, (int)r.Width, (int)(r.Y + r.Height - split), ground);
        var sun = RelicEngine.Core.MathUtil.ParseHexColor(look.Sun, Color.White);
        Raylib.DrawCircle((int)(r.X + r.Width * 0.75f), (int)(r.Y + r.Height * 0.28f), r.Height * 0.11f, sun);
    }
}
