using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// One tile in the Add palette. Add puts it into a level at a point on a surface and returns what it
/// added (kits add several things). Paint: drag with it to scatter several (grass, leaves...).
/// </summary>
public sealed record PaletteEntry(string Title, string Description, Color Swatch, Func<LevelData, Vector3, List<Sel>> Add, bool Paint = false);

/// <summary>
/// Everything you can add to a level. Things are plain to start with; what they do comes from their
/// properties (solid, climbable, invisible, facing, what happens on touch), set in the inspector.
/// </summary>
public static class Palette
{
    public static readonly string[] Tabs = { "Build", "Models", "Nature", "Decor", "Story", "Kits" };

    static readonly Color Stone = Theme.Hex(0xA89F8A), Green = Theme.Hex(0x6FA35A), Gold = Theme.Hex(0xF2C14E),
                          Wood = Theme.Hex(0x9C6B3F), Water = Theme.Hex(0x9CC7D9), Story = Theme.Hex(0xB07CE8);

    static float[] At(Vector3 p, float up = 0f) => new[] { p.X, p.Y + up, p.Z };
    static float[] At(Vector3 p, float x, float y, float z) => new[] { p.X + x, p.Y + y, p.Z + z };

    static Sel Box(LevelData l, BoxData b) { l.Boxes.Add(b); return new Sel(Kind.Box, l.Boxes.Count - 1); }
    static Sel Decor(LevelData l, DecorData d) { l.Decor.Add(d); return new Sel(Kind.Decor, l.Decor.Count - 1); }
    static List<Sel> One(Sel s) => new() { s };

    static PaletteEntry E(string title, string description, Color swatch, Func<LevelData, Vector3, Sel> add, bool paint = false)
        => new(title, description, swatch, (l, p) => One(add(l, p)), paint);

    public static List<PaletteEntry> For(int tab, LevelData level) => tab switch
    {
        0 => Build(),
        1 => Models(),
        2 => Nature(),
        3 => Decorations(),
        4 => StoryItems(level),
        _ => Kits(),
    };

    // ---------------------------------------------------------------- Build

    static List<PaletteEntry> Build() => new()
    {
        E("Block", "A solid block. Make it climbable, invisible or turn it in the inspector", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 1f), Size = new[] { 2f, 2f, 2f }, Color = "#8A8670" })),
        E("Wall", "An upright wall", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 1.5f), Size = new[] { 6f, 3f, 0.6f }, Color = "#8A8670" })),
        E("Floor", "A flat stone floor", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 0.25f), Size = new[] { 8f, 0.5f, 8f }, Color = "#8A8670", Surface = "stone" })),
        E("Ground", "A big piece of jungle floor", Theme.Hex(0x4A5236),
            (l, p) => Box(l, new BoxData { Position = At(p, -0.5f), Size = new[] { 20f, 1f, 20f }, Color = "#4A5236", Surface = "ground", Tag = "ground" })),
        E("Platform", "A thin slab to jump between", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 0.15f), Size = new[] { 3f, 0.3f, 3f }, Color = "#7F7B66" })),
        E("Column", "A tall square post", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 2.5f), Size = new[] { 1f, 5f, 1f }, Color = "#8A8670", Style = "ruin" })),
        E("Ramp step", "A low step (walk straight up it)", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 0.2f), Size = new[] { 3f, 0.4f, 0.8f }, Color = "#7F7B66" })),
        E("Wooden deck", "Planks to walk on", Wood,
            (l, p) => Box(l, new BoxData { Position = At(p, 0.1f), Size = new[] { 4f, 0.2f, 4f }, Color = "#7A5E3A" })),
    };

    // ---------------------------------------------------------------- Models (every .glb in Content/Models)

    static List<PaletteEntry> Models()
    {
        var list = new List<PaletteEntry>();
        foreach (string m in ModelLibrary.Available().Where(m => !m.StartsWith("plant_") && !m.StartsWith("rock_") && !m.StartsWith("tree_")))
        {
            string model = m;
            Vector3 size = ModelLibrary.Size(model) ?? Vector3.One;
            int? turn = model.StartsWith("boat_") ? 0 : null; // boat parts are built facing the right way
            list.Add(E(LevelItems.Pretty(model), "Blender model. Solid on/off is a property", Stone, (l, p) => EditorSession.AddSolid
                ? Box(l, new BoxData { Position = At(p, size.Y / 2f), Size = new[] { size.X, size.Y, size.Z }, Model = model, Color = "#8A8670", Turn = turn })
                : Decor(l, new DecorData { Shape = "model", Model = model, Position = At(p), Size = new[] { size.X, size.Y, size.Z }, Turn = turn })));
        }
        return list;
    }

    // ---------------------------------------------------------------- Nature

    static List<PaletteEntry> Nature() => new()
    {
        E("Boulder", "A mossy rock", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 1f), Size = new[] { 3f, 2f, 2.6f }, Style = "rock", Color = "#7C7666" })),
        E("Flat rock", "A low rock slab", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 0.4f), Size = new[] { 4f, 0.8f, 3f }, Style = "rock", Color = "#857E6C" })),
        E("Tall rock", "A rock taller than it is wide", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 2f), Size = new[] { 2f, 4f, 2f }, Style = "rock", Color = "#6F6A5C" })),
        E("Cliff", "A big rock face", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 5f), Size = new[] { 10f, 10f, 8f }, Style = "rock", Color = "#6E6B5C" })),
        E("Tree", "A jungle tree, as tall as its box", Green,
            (l, p) => Box(l, new BoxData { Position = At(p, 8f), Size = new[] { 0.9f, 16f, 0.9f }, Style = "tree", Color = "#6B5640" })),
        E("Ruin wall", "Old mossy stonework", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 1.5f), Size = new[] { 6f, 3f, 1f }, Style = "ruin", Color = "#8A8670" })),
        E("Ruin block", "A block of old stonework", Stone,
            (l, p) => Box(l, new BoxData { Position = At(p, 1f), Size = new[] { 2f, 2f, 2f }, Style = "ruin", Color = "#7F7B66" })),
        E("Bush", "A leafy bush. Drag to plant several", Green,
            (l, p) => Decor(l, new DecorData { Shape = "bush", Position = At(p), Radius = 1f }), paint: true),
        E("Big leaves", "Banana leaves or a fern. Drag to plant several", Green,
            (l, p) => Decor(l, new DecorData { Shape = "fern", Position = At(p), Radius = 1.2f, Count = 7 }), paint: true),
        E("Grass", "A patch of grass. Drag to paint it", Green,
            (l, p) => Decor(l, new DecorData { Shape = "grass", Position = At(p), Radius = 1.4f, Count = 40 }), paint: true),
        E("Leaf litter", "Fallen leaves. Drag to paint them", Theme.Hex(0x8A6A3A),
            (l, p) => Decor(l, new DecorData { Shape = "groundcover", Position = At(p), Radius = 2f, Count = 16 }), paint: true),
        E("Pebbles", "Small stones. Drag to scatter them", Stone,
            (l, p) => Decor(l, new DecorData { Shape = "pebbles", Position = At(p), Radius = 1f, Count = 8 }), paint: true),
        E("Liana", "A vine hanging between two points", Green, (l, p) => Decor(l, new DecorData
        {
            Shape = "liana", Radius = 0.05f, Color = "#3A5224", Position = At(p),
            Points = { At(p, -4, 6, 0), At(p, 4, 6, 0) },
        })),
        E("Waterfall", "Falling water", Water,
            (l, p) => Decor(l, new DecorData { Shape = "waterfall", Position = At(p, 10f), Size = new[] { 0.6f, 10f, 4f } })),
        E("Stream flow", "Moving streaks on water", Water,
            (l, p) => Decor(l, new DecorData { Shape = "flow", Position = At(p, 0.04f), Size = new[] { 16f, 0.01f, 4f } })),
        E("Sunbeam", "A soft shaft of light", Theme.Hex(0xFFF0C0), (l, p) => Decor(l, new DecorData
        {
            Shape = "lightshaft", Radius = 2f, Color = "#FFF0C01C", Position = At(p),
            Points = { At(p, 4, 24, -3), At(p) },
        })),
    };

    // ---------------------------------------------------------------- Decor

    static List<PaletteEntry> Decorations() => new()
    {
        E("Shape box", "A box of any color (scenery)", Stone,
            (l, p) => Decor(l, new DecorData { Shape = "box", Position = At(p, 0.5f), Size = new[] { 1f, 1f, 1f }, Color = "#8A8670" })),
        E("Cylinder", "Posts, pipes, drums, buoys", Wood,
            (l, p) => Decor(l, new DecorData { Shape = "cylinder", Position = At(p), Radius = 0.4f, Height = 1f, Color = "#9C6B3F" })),
        E("Cone", "Spikes, roofs, hills", Stone,
            (l, p) => Decor(l, new DecorData { Shape = "cone", Position = At(p), Radius = 1f, Height = 2f, Color = "#4F5E52" })),
        E("Rope", "A rope through a few points", Theme.Hex(0xA88A58), (l, p) => Decor(l, new DecorData
        {
            Shape = "rope", Radius = 0.03f, Color = "#A88A58", Position = At(p),
            Points = { At(p, 0f, 0.05f, 0f), At(p, 1.5f, 0.05f, 0f), At(p, 3f, 0.05f, 0.5f) },
        })),
        E("Carved glyphs", "A carved relief panel for a wall", Stone,
            (l, p) => Decor(l, new DecorData { Shape = "glyphs", Position = At(p, 1.2f), Size = new[] { 2f, 1.4f, 0.06f }, Color = "#918C75" })),
        E("Coffin", "A stone coffin crusted with barnacles", Theme.Hex(0x3B4245),
            (l, p) => Decor(l, new DecorData { Shape = "coffin", Position = At(p, 0.35f), Size = new[] { 1f, 0.7f, 2.4f }, Color = "#3B4245", Barnacles = 320 })),
        E("Puddle", "A wet patch on the floor", Theme.Hex(0x16222A),
            (l, p) => Decor(l, new DecorData { Shape = "cylinder", Position = At(p, 0.002f), Radius = 1.2f, Height = 0.003f, Color = "#16222A70", Outline = false })),
        E("Distant island", "A hazy island on the horizon", Theme.Hex(0x4F5E52),
            (l, p) => Decor(l, new DecorData { Shape = "cone", Position = At(p), Radius = 60f, Height = 25f, Color = "#4F5E52", Hazy = true })),
    };

    // ---------------------------------------------------------------- Story and gameplay

    static List<PaletteEntry> StoryItems(LevelData level)
    {
        var list = new List<PaletteEntry>
        {
            E("Player start", "Where the player starts the level", Theme.Good, (l, p) =>
            {
                l.PlayerSpawn = At(p);
                return new Sel(Kind.Spawn, 0);
            }),
            // Events: invisible boxes that do something when the player walks into them.
            E("Message", "Words appear on screen when the player walks in here", Theme.Hex(0xB07CE8),
                (l, p) => Box(l, new BoxData
                {
                    Position = At(p, 1.5f), Size = new[] { 4f, 3f, 4f }, Solid = false, Hidden = true, Color = "#B07CE8",
                    Say = "Type your message here",
                })),
            E("Checkpoint", "Saves the game when the player walks in here (they come back here if they die)", Theme.Hex(0x5CCB72),
                (l, p) => Box(l, new BoxData
                {
                    Position = At(p, 1.5f), Size = new[] { 4f, 3f, 4f }, Solid = false, Hidden = true, Color = "#5CCB72",
                    Checkpoint = true,
                })),
            E("Level end", "Walk in here to go to the next level", Theme.Hex(0xF0A73C),
                (l, p) => Box(l, new BoxData
                {
                    Position = At(p, 1.5f), Size = new[] { 4f, 3f, 4f }, Solid = false, Hidden = true, Color = "#F0A73C",
                    GoToLevel = GameConfig.Current.Levels.FirstOrDefault() ?? "", CutsceneText = "Later...",
                })),
            E("Enemy", "An enemy who stands their ground and shoots", Theme.Danger, (l, p) =>
            {
                l.Guards.Add(new GuardData { Position = At(p) });
                return new Sel(Kind.Guard, l.Guards.Count - 1);
            }),
            E("Hidden treasure", "A tiny golden glow; walk up and press E", Gold, (l, p) =>
            {
                l.Glints.Add(At(p));
                return new Sel(Kind.Glint, l.Glints.Count - 1);
            }),
            E("Treasure", "A treasure pickup", Gold, (l, p) =>
            {
                l.Treasures.Add(At(p, 0.3f));
                return new Sel(Kind.Treasure, l.Treasures.Count - 1);
            }),
            E("Ammo", "Walk over it to pick up ammo", Theme.Hex(0x9AAF5C), (l, p) =>
            {
                l.AmmoPickups.Add(At(p));
                return new Sel(Kind.Ammo, l.AmmoPickups.Count - 1);
            }),
            E("Shooting target", "Something to shoot at", Theme.Danger, (l, p) =>
            {
                l.Targets.Add(new TargetData { Position = At(p) });
                return new Sel(Kind.Target, l.Targets.Count - 1);
            }),
            E(level.EnemyWaves == null ? "Enemy boats" : "Boat route",
                level.EnemyWaves == null ? "Boats of enemies that come one by one (adds water)" : "Another route for the enemy boats",
                Theme.Hex(0xE88B3D), (l, p) =>
                {
                    l.WaterLevel ??= 0f;
                    l.EnemyWaves ??= new EnemyWaveData { MaxBoats = 3 };
                    l.EnemyWaves.Lanes.Add(new BoatLaneData { From = new[] { p.X + 150f, p.Z + 20f }, To = new[] { p.X + 25f, p.Z } });
                    return new Sel(Kind.Lane, l.EnemyWaves.Lanes.Count - 1);
                }),
        };
        if (level.RpgAmbush == null)
            list.Add(E("RPG boat", "A last boat whose rocket hit cuts to the cutscene (adds water)", Theme.Danger, (l, p) =>
            {
                l.WaterLevel ??= 0f;
                l.RpgAmbush = new RpgAmbushData { From = new[] { p.X + 180f, p.Z - 60f }, To = new[] { p.X + 30f, p.Z - 6f } };
                return new Sel(Kind.Rpg, 0);
            }));
        if (level.RescuePlane == null)
            list.Add(E("Rescue plane", "A seaplane that flies in and lands here (adds water)", Theme.AxisZ, (l, p) =>
            {
                l.WaterLevel ??= 0f;
                float wy = l.WaterLevel ?? 0f;
                l.RescuePlane = new RescuePlaneData
                {
                    Delay = 0f,
                    ApproachPath = { At(p, -140, 40, -140), At(p, -50, 20, -100), At(p, 0, 4, -60), new[] { p.X, wy, p.Z } },
                };
                return new Sel(Kind.Plane, 0);
            }));
        return list;
    }

    // ---------------------------------------------------------------- Kits: ready-made pieces

    static List<PaletteEntry> Kits() => new()
    {
        new("Climbing wall", "A ruin wall with two ledges: jump, grab, hop up, climb on top", Theme.Accent, (l, p) =>
        {
            var s = new List<Sel>
            {
                Box(l, new BoxData { Position = At(p, 0, 2.8f, 0), Size = new[] { 6f, 5.6f, 1f }, Style = "ruin", Color = "#8A8670", Climbable = true, Tag = "climb-wall" }),
                Box(l, new BoxData { Position = At(p, 0, 1.85f, -0.75f), Size = new[] { 6f, 0.3f, 0.5f }, Style = "ruin", Color = "#77735F", Climbable = true, Tag = "ledge" }),
                Box(l, new BoxData { Position = At(p, 0, 3.65f, -0.75f), Size = new[] { 6f, 0.3f, 0.5f }, Style = "ruin", Color = "#77735F", Climbable = true, Tag = "ledge" }),
            };
            return s;
        }),
        new("Stairs", "Six stone steps (walk straight up)", Stone, (l, p) =>
        {
            var s = new List<Sel>();
            for (int i = 0; i < 6; i++)
            {
                float h = (i + 1) * 0.35f;
                s.Add(Box(l, new BoxData { Position = At(p, 0, h / 2f, i * 0.7f), Size = new[] { 3f, h, 0.7f }, Style = "ruin", Color = "#8A8670", Tag = "stairs" }));
            }
            return s;
        }),
        new("Rope bridge", "Wooden deck with posts and rope rails", Wood, (l, p) =>
        {
            var s = new List<Sel> { Box(l, new BoxData { Position = At(p, 0, 0.1f, 0), Size = new[] { 2f, 0.2f, 10f }, Color = "#7A5E3A", Tag = "bridge" }) };
            foreach (float x in new[] { -0.95f, 0.95f })
            {
                foreach (float z in new[] { -5f, 5f })
                    s.Add(Decor(l, new DecorData { Shape = "cylinder", Position = At(p, x, 0.2f, z), Radius = 0.08f, Height = 1.1f, Color = "#5A4430" }));
                s.Add(Decor(l, new DecorData
                {
                    Shape = "rope", Radius = 0.03f, Color = "#A88A58", Position = At(p, x, 1.25f, 0),
                    Points = { At(p, x, 1.25f, -5f), At(p, x, 1.0f, -2.5f), At(p, x, 0.9f, 0f), At(p, x, 1.0f, 2.5f), At(p, x, 1.25f, 5f) },
                }));
            }
            return s;
        }),
        new("Ruin doorway", "Two pillars and a carved lintel you can climb", Stone, (l, p) => new List<Sel>
        {
            Box(l, new BoxData { Position = At(p, -1.8f, 2.5f, 0), Size = new[] { 1.2f, 5f, 1.2f }, Model = "pillar", Color = "#8A8670", Turn = 0 }),
            Box(l, new BoxData { Position = At(p, 1.8f, 2.5f, 0), Size = new[] { 1.2f, 5f, 1.2f }, Model = "pillar", Color = "#8A8670", Turn = 0 }),
            Box(l, new BoxData { Position = At(p, 0, 5.4f, 0), Size = new[] { 4.8f, 0.8f, 1.3f }, Style = "ruin", Color = "#918C75", Climbable = true, Tag = "lintel" }),
            Decor(l, new DecorData { Shape = "glyphs", Position = At(p, 0, 5.4f, -0.68f), Size = new[] { 4.2f, 0.6f, 0.06f }, Color = "#918C75" }),
        }),
        new("Jungle corner", "A tree, a boulder and undergrowth", Green, (l, p) => new List<Sel>
        {
            Box(l, new BoxData { Position = At(p, 0, 8f, 0), Size = new[] { 0.9f, 16f, 0.9f }, Style = "tree", Color = "#6B5640" }),
            Box(l, new BoxData { Position = At(p, 2.8f, 1f, 1.5f), Size = new[] { 3f, 2f, 2.6f }, Style = "rock", Color = "#7C7666" }),
            Decor(l, new DecorData { Shape = "bush", Position = At(p, -2f, 0, 1.5f), Radius = 1f }),
            Decor(l, new DecorData { Shape = "fern", Position = At(p, 1.5f, 0, -2f), Radius = 1.2f, Count = 7 }),
            Decor(l, new DecorData { Shape = "grass", Position = At(p, -1.2f, 0, -1.5f), Radius = 1.4f, Count = 40 }),
            Decor(l, new DecorData { Shape = "groundcover", Position = At(p), Radius = 2.6f, Count = 18 }),
        }),
        new("Crate stack", "Crates and a barrel to hide behind", Wood, (l, p) => new List<Sel>
        {
            Box(l, new BoxData { Position = At(p, 0, 0.6f, 0), Size = new[] { 1.2f, 1.2f, 1.2f }, Model = "crate", Color = "#9C6B3F" }),
            Box(l, new BoxData { Position = At(p, 1.3f, 0.6f, 0.1f), Size = new[] { 1.2f, 1.2f, 1.2f }, Model = "crate", Color = "#9C6B3F" }),
            Box(l, new BoxData { Position = At(p, 0.65f, 1.75f, 0.05f), Size = new[] { 1.1f, 1.1f, 1.1f }, Model = "crate", Color = "#9C6B3F" }),
            Box(l, new BoxData { Position = At(p, -1.1f, 0.5f, 0.4f), Size = new[] { 0.84f, 1f, 0.84f }, Model = "barrel", Color = "#5A4430" }),
        }),
        new("Treasure nook", "A hidden treasure behind rubble", Gold, (l, p) =>
        {
            var s = new List<Sel>
            {
                Box(l, new BoxData { Position = At(p, 0, 0.4f, 0), Size = new[] { 1.6f, 0.8f, 1.2f }, Model = "rubble", Color = "#7F7B66" }),
                Box(l, new BoxData { Position = At(p, 1.2f, 1f, 0.9f), Size = new[] { 1.2f, 2f, 1.2f }, Model = "pillar_broken", Color = "#7F7B66" }),
            };
            l.Glints.Add(At(p, 0.4f, 0f, 1.1f));
            s.Add(new Sel(Kind.Glint, l.Glints.Count - 1));
            return s;
        }),
        new("Checkpoint arch", "Two pillars with a checkpoint between them", Story, (l, p) => new List<Sel>
        {
            Box(l, new BoxData { Position = At(p, -1.6f, 1.5f, 0), Size = new[] { 0.8f, 3f, 0.8f }, Model = "pillar", Color = "#8A8670", Turn = 0 }),
            Box(l, new BoxData { Position = At(p, 1.6f, 1.5f, 0), Size = new[] { 0.8f, 3f, 0.8f }, Model = "pillar", Color = "#8A8670", Turn = 0 }),
            Box(l, new BoxData { Position = At(p, 0, 1.5f, 0), Size = new[] { 2.4f, 3f, 1f }, Solid = false, Hidden = true, Color = "#B07CE8", Tag = "checkpoint", Checkpoint = true }),
        }),
        new("Level exit", "Walk in to go to the next level (pick it in the inspector)", Story, (l, p) => new List<Sel>
        {
            Box(l, new BoxData
            {
                Position = At(p, 0, 1.5f, 0), Size = new[] { 3f, 3f, 3f }, Solid = false, Hidden = true, Color = "#B07CE8", Tag = "exit",
                GoToLevel = GameConfig.Current.Levels.FirstOrDefault() ?? "", CutsceneText = "Later...",
            }),
        }),
    };
}
