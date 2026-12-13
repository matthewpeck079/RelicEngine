using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>Levels are JSON files: add content by editing data, not code.</summary>
public sealed class LevelData
{
    public string Name { get; set; } = "Untitled";
    public float[] PlayerSpawn { get; set; } = new float[3];
    public float PlayerSpawnYawDegrees { get; set; }
    public string SkyColor { get; set; } = "#87CEEB";      // horizon color (and fog color)
    public string? SkyTopColor { get; set; }                // top of the sky gradient; null = flat sky

    // Ocean (optional). Leave waterLevel out for levels without water.
    public float? WaterLevel { get; set; }
    public string WaterDeepColor { get; set; } = "#1D4E6B";
    public string WaterShallowColor { get; set; } = "#3F8FA8";
    public float WaveScale { get; set; } = 1f;               // 1 = ocean swell, small (e.g. 0.06) for a calm stream

    public List<BoxData> Boxes { get; set; } = new();
    public List<DecorData> Decor { get; set; } = new();
    public LightingData? Lighting { get; set; }              // sunlight, shade and fog (off when left out)
    public List<float[]> Treasures { get; set; } = new();
    public List<float[]> Glints { get; set; } = new();    // hidden collectibles: tiny golden glows on the ground
    public EnemyWaveData? EnemyWaves { get; set; }          // ocean levels only (needs waterLevel)
    public RescuePlaneData? RescuePlane { get; set; }        // story ending (needs waterLevel)
    public RpgAmbushData? RpgAmbush { get; set; }            // scripted RPG boat that ends the level (needs waterLevel)
    public string? StartSubtitle { get; set; }               // a line of subtitle shown when the level starts
    public string? StartSubtitleId { get; set; }             // its stable id in lines.csv (voice script, translation): MCP lines_export
    public List<GuardData> Guards { get; set; } = new();     // enemies placed in the level: they stand their ground and shoot
    public bool? GuardPerception { get; set; }               // guards start unaware and must see or hear you (empty = GameSettings.GuardPerception)
    public TileMapData? TileMap { get; set; }                // ground, hills, walls and holes drawn with the editor's Draw tool
    public List<float[]> AmmoPickups { get; set; } = new();  // ammo lying around: walk over it to pick it up
    public List<float[]> GunPickups { get; set; } = new();   // guns to find: each holds back the last loadout gun until walked over
    public string? Ambience { get; set; }                    // living background: "jungle" (falling leaves, butterflies, birds, mist), "sea" (gulls); null = none
    public List<float[]> AmbienceOff { get; set; } = new();  // boxes [x0, y0, z0, x1, y1, z1] where it all stops: indoors, under the hill
    public string? Music { get; set; }                       // the score: Content/Sounds/music_<music>_calm.wav and _combat.wav, crossfaded by how heated the fight is (GameAudio)
    public string? Look { get; set; }                        // a lighting preset (LightingLooks: "Jungle", "Desert", "OceanNight", "Place") over sky, lighting and water
    // Painted foliage (the editor's Foliage tool): per kind (FoliageTypes), a list of plants [x, y, z, size, yaw]
    public Dictionary<string, List<float[]>>? Foliage { get; set; }
    public List<MarkerData> Markers { get; set; } = new();   // named spots: cutscene cameras, where the hero stands (Content/story.json names them)
}

/// <summary>A named spot and the way it looks: a cutscene camera, where the hero or an NPC stands.</summary>
public sealed class MarkerData
{
    public string Name { get; set; } = "";
    public float[] Position { get; set; } = new float[3];
    public float[] Look { get; set; } = new float[] { 0f, 0f, 1f };   // unit vector: where a camera looks, the way someone stands
}

/// <summary>
/// What every placed thing (boxes and scenery) can have: collision, climbing, which way it faces,
/// and things that happen when the player touches it (a subtitle, a checkpoint, going to another level).
/// </summary>
public abstract class ThingData
{
    public string Tag { get; set; } = "";
    public bool Solid { get; set; } = true;            // you bump into it and can stand on it
    public bool Climbable { get; set; }                // (solid things) the player can grab its top edge and climb up
    public bool BlocksCamera { get; set; } = true;     // (solid things) the camera moves in front of it instead of through it
    public int? Turn { get; set; }                     // quarter turns (0-3) for models, rocks and trees; null = random
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Cover { get; set; }                    // (solid things) the player can take cover behind it, whatever its height (Game/PlayerCover.cs)

    // When the player touches it (or walks into it, for things that aren't solid):
    public string? Say { get; set; }                   // show this subtitle
    public float[]? LookAt { get; set; }               // a point worth seeing from in here: "Hold F to look" swings the camera to it
    public float[]? Camera { get; set; }               // (zones) frame the view on purpose while he's in here: [distance m (CameraDistance is 3.2), focus height m (+ up / - down), resting pitch degrees] (Game/CameraZones.cs)
    public string? CameraShot { get; set; }            // (zones) walking in the first time swings the view to this marker for CameraShotTime (a guard spotted, a door opening); he keeps control
    public string? SayId { get; set; }                 // its stable id in lines.csv (voice script, translation): MCP lines_export
    // Pressed E at it (Game/Interactables.cs): near it and facing it, "Press E to <use>" comes up.
    public string? Use { get; set; }                   // the prompt's words: "open the door", "look at the photo"
    public string? UseSay { get; set; }                // pressing it shows this subtitle
    public string? UseSayId { get; set; }              // its stable id in lines.csv
    public string? Note { get; set; }                  // pressing it opens this page to read (a letter, a diary; \n starts a paragraph), the game frozen until closed
    public float? Swing { get; set; }                  // (boxes) a door: pressing swings it open this many degrees about +y, and shut again; every box with its tag swings with it
    public string? Hinge { get; set; }                 // (doors) "min" or "max": the end of its long side it turns on
    public string? Toggles { get; set; }               // pressing switches this group on and off: boxes and lights with that toggledBy
    public string? ToggledBy { get; set; }             // (boxes, lights) only shown / lit while this group is on (off at the start)
    public string? Needs { get; set; }                 // pressing does nothing but say it's locked (and rattle) until a press somewhere has set this story flag
    public string? Sets { get; set; }                  // pressing sets this story flag (a key picked up, a fuse box switched on)
    public string? LockedSay { get; set; }             // what a locked press says (else "It's locked.")
    public bool Hold { get; set; }                     // "Hold E to <use>": E held for Interactables.HoldTime, not pressed
    public string? Carry { get; set; }                 // he picks up the decor with this tag and puts it back where the level has it (once; give it "sets")
    public float[]? CarryFrom { get; set; }            // (carry) where it lies to begin with: centre x, floor y, centre z, yaw, tilt (degrees)
    public float[]? CarryStands { get; set; }          // (carry) where he stands to pick it up and to put it down: x, z, x, z
    public bool Checkpoint { get; set; }               // dying restarts here
    public string? GoToLevel { get; set; }             // go to this level...
    public string? CutsceneText { get; set; }          // ...through a cutscene screen with this text (empty = straight there)
    public string? CutsceneTextId { get; set; }        // its stable id in lines.csv
    public bool Once { get; set; } = true;             // only the first time
    public string? Collapse { get; set; }              // ...set off this collapse group (everything with that Group falls)
    public int? Order { get; set; }                    // (checkpoints) its number in the chapter: the save keeps the furthest one (Content/story.json)
    public string? Bark { get; set; }                  // play these lines from Content/story.json's barks (once), while you keep playing
    public string? Hint { get; set; }                  // show this control hint from Content/story.json's hints (once)
    public string? Cutscene { get; set; }              // play this cutscene from Content/story.json mid-chapter (once a session)
    public bool EndChapter { get; set; }               // the chapter is finished: save, closing cutscene, next chapter
    public bool Kill { get; set; }                     // falling in here kills (a chasm, the sea): back to the last checkpoint
    public string? Event { get; set; }                 // start this scripted event (Crumbling.Events: "TempleRockfall"...)
    public string? Encounter { get; set; }             // wake the guards with this group (they wait till then); the last one down logs "encounter_clear"
    public string? When { get; set; }                  // (events) only while "hanging" from a ledge or "standing" on the ground;
                                                       // (kill) "falling": marks a fall too far, and he dies when he hits the ground
                                                       // (zones) "needs" waits until that story flag is set, "sets" sets one when it fires (StoryState.Flags, saved)

    // Crumbling (scripted climbing moments, Uncharted-style):
    public string? Crumble { get; set; }               // "after": falls just after the player leaves it (jumps off, climbs past)
                                                       // "hold": shakes as soon as the player is on it, then falls (keep moving!)
    public float? CrumbleDelay { get; set; }           // seconds: after leaving ("after", default 0.25) or of shaking ("hold", default 1.2)
    public string? Group { get; set; }                 // part of a collapse group: it all falls together when set off

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasBehavior => !string.IsNullOrWhiteSpace(Say) || Checkpoint || !string.IsNullOrWhiteSpace(GoToLevel)
                               || !string.IsNullOrWhiteSpace(Collapse) || !string.IsNullOrWhiteSpace(Bark) || !string.IsNullOrWhiteSpace(Hint)
                               || !string.IsNullOrWhiteSpace(Cutscene) || EndChapter || Kill || !string.IsNullOrWhiteSpace(Event) || !string.IsNullOrWhiteSpace(Encounter)
                               || (!string.IsNullOrWhiteSpace(Sets) && string.IsNullOrEmpty(Use));   // a "use" thing sets it when pressed, not touched

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Crumbles => Crumble is "after" or "hold" || !string.IsNullOrWhiteSpace(Group);
}

/// <summary>An enemy placed in a level: stands where it's put and shoots at the player.</summary>
/// <summary>
/// A map drawn on a grid, like drawing on squared paper: each cell has a height (in whole meters above
/// the base) and a material. Becomes solid blocks; next-door cells with the same height and material
/// merge into one block. Raised edges are climbable.
/// </summary>
public sealed class TileMapData
{
    public float CellSize { get; set; } = 2f;
    public float BaseY { get; set; }                       // the top of a height-0 cell
    public List<int[]> Cells { get; set; } = new();        // [x, z, height, material]

    public static readonly string[] MaterialNames = { "Grass", "Rock", "Stone", "Sand", "Wood", "Dirt path" };
    static readonly (string Color, string? Surface)[] Materials =
    {
        ("#566E37", "ground"), ("#7A766C", "rock"), ("#8A8670", "stone"), ("#C9B27A", null), ("#8B6A43", "bark"),
        ("#6E5232", "ground"),
    };
    public static string MaterialColor(int m) => Materials[Math.Clamp(m, 0, Materials.Length - 1)].Color;

    public Dictionary<(int X, int Z), (int H, int M)> ToGrid()
    {
        var g = new Dictionary<(int, int), (int, int)>();
        foreach (var c in Cells)
            if (c.Length >= 4) g[(c[0], c[1])] = (c[2], c[3]);
        return g;
    }

    public void FromGrid(Dictionary<(int X, int Z), (int H, int M)> g)
    {
        Cells = g.OrderBy(kv => kv.Key.Z).ThenBy(kv => kv.Key.X)
                 .Select(kv => new[] { kv.Key.X, kv.Key.Z, kv.Value.H, kv.Value.M }).ToList();
    }

    /// <summary>The cell a world point falls in.</summary>
    public (int X, int Z) CellAt(float x, float z) => ((int)MathF.Floor(x / CellSize), (int)MathF.Floor(z / CellSize));

    /// <summary>The solid blocks (greedy merge of same height and material into rectangles).</summary>
    public List<BoxData> ToBoxes()
    {
        var grid = ToGrid();
        var done = new HashSet<(int, int)>();
        var boxes = new List<BoxData>();
        foreach (var key in grid.Keys.OrderBy(k => k.Z).ThenBy(k => k.X))
        {
            if (done.Contains(key)) continue;
            var v = grid[key];
            int x1 = key.X;
            while (grid.TryGetValue((x1 + 1, key.Z), out var n) && n == v && !done.Contains((x1 + 1, key.Z))) x1++;
            int z1 = key.Z;
            while (true)
            {
                int zz = z1 + 1;
                bool full = true;
                for (int x = key.X; x <= x1 && full; x++)
                    full = grid.TryGetValue((x, zz), out var n) && n == v && !done.Contains((x, zz));
                if (!full) break;
                z1 = zz;
            }
            for (int z = key.Z; z <= z1; z++)
                for (int x = key.X; x <= x1; x++)
                    done.Add((x, z));
            float bottom = BaseY - 1f, top = BaseY + v.H + 0.02f;   // a hair above the base so it never flickers against old ground
            var (color, surface) = Materials[Math.Clamp(v.M, 0, Materials.Length - 1)];
            boxes.Add(new BoxData
            {
                Position = new[] { (key.X + x1 + 1) * CellSize / 2f, (bottom + top) / 2f, (key.Z + z1 + 1) * CellSize / 2f },
                Size = new[] { (x1 - key.X + 1) * CellSize, top - bottom, (z1 - key.Z + 1) * CellSize },
                Color = color,
                Surface = surface,
                Climbable = v.H > 0,
                Tag = "map",
            });
        }
        return boxes;
    }

    /// <summary>
    /// Scenery that makes drawn ground look lived-in: grass, fallen leaves and ferns on grass,
    /// stones at the foot of cliffs and scattered on rock and sand. Made fresh each time (not saved),
    /// always the same for the same map.
    /// </summary>
    public List<DecorData> Dressing()
    {
        var grid = ToGrid();
        var list = new List<DecorData>();
        float cs = CellSize;
        foreach (var ((x, z), (h, m)) in grid)
        {
            if (list.Count > 1200) break;
            float r = TerrainRenderer.Noise(x, z, 11);
            float ox = (TerrainRenderer.Noise(x, z, 12) * 0.6f + 0.2f) * cs, oz = (TerrainRenderer.Noise(x, z, 13) * 0.6f + 0.2f) * cs;
            var at = new[] { x * cs + ox, BaseY + h, z * cs + oz };
            int seed = x * 7919 + z * 104729;
            if (m == 0)
            {
                if (r < 0.55f) list.Add(new DecorData { Shape = "grass", Position = at, Radius = cs * 0.45f, Count = 26, Seed = seed });
                else if (r < 0.68f) list.Add(new DecorData { Shape = "groundcover", Position = at, Radius = cs * 0.5f, Count = 8, Seed = seed });
                else if (r < 0.75f) list.Add(new DecorData { Shape = "fern", Position = at, Radius = 0.9f, Count = 6, Seed = seed });
            }
            else if ((m == 1 && r < 0.3f) || (m == 3 && r < 0.12f))
                list.Add(new DecorData { Shape = "pebbles", Position = at, Radius = cs * 0.35f, Count = 7, Seed = seed });

            // Stones gather at the foot of a cliff.
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                if (grid.TryGetValue((x + dx, z + dz), out var n) && n.H >= h + 1 && TerrainRenderer.Noise(x, z, 20 + dx * 3 + dz) < 0.45f)
                {
                    var foot = new[] { (x + 0.5f + dx * 0.33f) * cs, BaseY + h, (z + 0.5f + dz * 0.33f) * cs };
                    list.Add(new DecorData { Shape = "pebbles", Position = foot, Radius = 0.6f, Count = 6, Seed = seed + dx * 31 + dz * 17 });
                }
        }
        return list;
    }

    /// <summary>A square of grass to start drawing on.</summary>
    public static TileMapData Square(int cells, float baseY = 0f)
    {
        var t = new TileMapData { BaseY = baseY };
        int half = cells / 2;
        for (int z = -half; z < cells - half; z++)
            for (int x = -half; x < cells - half; x++)
                t.Cells.Add(new[] { x, z, 0, 0 });
        return t;
    }
}

public sealed class GuardData
{
    public float[] Position { get; set; } = new float[3];
    public string Type { get; set; } = "Mercenary";
    public string? Group { get; set; }   // an encounter group: it stands idle until a zone with "encounter": this group fires
    public string? WakeWhen { get; set; }   // "<group>:<n>": a reinforcement, idle until that group has n or fewer standing
    public string? Drops { get; set; }      // "ammo": leaves an ammo box (the Ammo point kind) where it falls; default nothing
}

/// <summary>
/// Scenery with no collision: distant islands, straps on crates, gas tanks, ropes, a coffin...
/// shape: "box" (size), "cylinder" (radius, height, optional radiusTop), "cone" (radius, height),
/// "coffin" (size), "rope" (points, radius). See DecorRenderer for details.
/// position is the box/coffin center, or the base center for cylinders and cones.
/// </summary>
public sealed class DecorData : ThingData
{
    public DecorData()
    {
        Solid = false;          // scenery is walk-through unless it's made solid
        BlocksCamera = false;
    }

    public string Shape { get; set; } = "box";
    public float[] Position { get; set; } = new float[3];
    public float[] Size { get; set; } = new float[] { 1f, 1f, 1f };
    public float Radius { get; set; } = 0.5f;
    public float? RadiusTop { get; set; }
    public float Height { get; set; } = 1f;
    public string Color { get; set; } = "#888888";
    public bool Hazy { get; set; }   // fade into the horizon with distance (for far-off scenery)
    public bool Outline { get; set; } = true;                 // cylinders: draw edge lines
    public float? Intensity { get; set; }                     // lights (torch, lantern, light): how bright (empty = 1.5)
    public float? Flicker { get; set; }                       // lights: 0 steady, 0.3 a fire (empty = torches flicker)
    public List<float[]> Points { get; set; } = new();        // ropes: the path
    public bool Closed { get; set; }                           // ropes: loop back to the first point
    public int? Seed { get; set; }                             // random layout (barnacles, leaves); default comes from position
    public int Barnacles { get; set; } = 320;                  // coffins: how many
    public int Count { get; set; }                             // ferns: leaves, grass: blades
    public string? Model { get; set; }                         // "model" shape: which Blender model fills the size box (e.g. "barrel")
    public string? Surface { get; set; }                       // "model" shape: photo texture, like boxes (default none)
    public bool? Flip { get; set; }                            // old files: turned 180° (Turn replaces this)

    public static bool UsesSize(string shape) => shape is "box" or "coffin" or "glyphs" or "poster" or "graffiti" or "flow" or "waterfall" or "model";
    public static bool UsesPoints(string shape) => shape is "rope" or "liana" or "lightshaft";
    public static bool UsesRadius(string shape) => shape is "cylinder" or "cone" or "bush" or "fern" or "grass" or "groundcover" or "pebbles"
                                                   or "torch" or "lantern" or "light";

    /// <summary>The box this scenery fills (used for collision when it's solid, and by the editor).</summary>
    public Aabb Bounds()
    {
        Vector3 p = LevelLoader.ToVector3(Position);
        if (UsesSize(Shape))
        {
            Vector3 s = LevelLoader.ToVector3(Size);
            Vector3 c = Shape switch
            {
                "model" => p + new Vector3(0, s.Y * 0.5f, 0),      // position is the bottom middle
                "waterfall" => p - new Vector3(0, s.Y * 0.5f, 0),  // position is the top middle
                _ => p,
            };
            return Aabb.FromCenter(c, s);
        }
        // Lights: a small box round the thing itself (their reach is far bigger than what you'd click on).
        if (Shape == "torch") return new Aabb(p - new Vector3(0.25f, 0f, 0.25f), p + new Vector3(0.25f, 1.7f, 0.25f));
        if (Shape == "lantern") return new Aabb(p - new Vector3(0.2f, 0f, 0.2f), p + new Vector3(0.2f, 0.5f, 0.2f));
        if (Shape == "light") return Aabb.FromCenter(p, new Vector3(0.6f));
        if (Shape is "cylinder" or "cone")
        {
            float r = MathF.Max(Radius, RadiusTop ?? 0f);
            return new Aabb(p - new Vector3(r, 0, r), p + new Vector3(r, Height, r));
        }
        if (UsesRadius(Shape))
            return new Aabb(p - new Vector3(Radius, 0, Radius), p + new Vector3(Radius, MathF.Max(0.3f, Radius * 0.8f), Radius));
        if (UsesPoints(Shape) && Points.Count > 0)
        {
            Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
            foreach (var pt in Points) { var v = LevelLoader.ToVector3(pt); mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
            float pad = Radius + 0.15f;
            return new Aabb(mn - new Vector3(pad), mx + new Vector3(pad));
        }
        return Aabb.FromCenter(p, new Vector3(1f));
    }

    /// <summary>Quarter turns to draw a model with: Turn, else the old Flip, else random from the seed.</summary>
    public int ModelTurn(int seed) => Turn ?? (Flip is bool f ? (f ? 2 : 0) : ((seed & 1) == 1 ? 2 : 0));
}

/// <summary>
/// Enemy boats for an ocean level. Each lane is a route: the boat starts at "from" (x, z) far out
/// at sea and stops at "to" (x, z) near the player's boat. Boats use the lanes in order, looping.
/// </summary>
public sealed class EnemyWaveData
{
    public string? StartTag { get; set; }                   // the fight waits until the zone with this tag is entered...
    public float StartAfter { get; set; }                   // ...or this many seconds pass anyway (0 = only the zone)
    public float FirstBoatDelay { get; set; } = GameSettings.FirstEnemyBoatDelay;   // from the start (level load, or the startTag zone)
    public float BoatInterval { get; set; } = GameSettings.EnemyBoatInterval;
    public float BoardingTime { get; set; } = GameSettings.EnemyBoardingTime;
    public int CrewPerBoat { get; set; } = GameSettings.EnemyCrewPerBoat;
    public int MaxBoats { get; set; }                       // 0 = keep coming forever
    public string EnemyType { get; set; } = "Mercenary";    // a name from EnemyTypes.cs
    public string BoardTag { get; set; } = "hull";          // tag of the box enemies swim to and climb
    public string? Barks { get; set; }                      // one row per bark: a crew calls one out as its boat pulls up ("Mercenary: There he is!")
    public string? BarksId { get; set; }                    // its stable id in lines.csv (each row gets -1, -2...)
    public string? DoneLine { get; set; }                   // said when the fight is over
    public string? DoneLineId { get; set; }
    public List<BoatLaneData> Lanes { get; set; } = new();
}

public sealed class BoatLaneData
{
    public float[] From { get; set; } = new float[2];
    public float[] To { get; set; } = new float[2];
}

/// <summary>
/// The pilot's seaplane. After its trigger (the RPG boat stopping) plus "delay" seconds, it flies along
/// approachPath (x, y, z points) and stops at the last one. Points just above the water ride the waves.
/// </summary>
public sealed class RescuePlaneData
{
    public float Delay { get; set; } = GameSettings.RescueDelay;
    public List<float[]> ApproachPath { get; set; } = new();
}

/// <summary>
/// Scripted ambush: after the enemy boats are all done (+ delay), one more boat comes from "from" to
/// "to" (x, z) with a man carrying an RPG. He fires at you after fireDelay seconds; when the rocket hits,
/// the cutscene (loading screen with loadingText) plays and then nextLevel loads.
/// </summary>
public sealed class RpgAmbushData
{
    public float Delay { get; set; } = 5f;
    public float[] From { get; set; } = new float[2];
    public float[] To { get; set; } = new float[2];
    public float FireDelay { get; set; } = 3f;
    public string NextLevel { get; set; } = "test_level.json";
    public string LoadingText { get; set; } = "Temporary";
    public string? LoadingTextId { get; set; }        // its stable id in lines.csv
    // The sinking (optional): with sinkSeconds > 0 the rocket doesn't cut straight away. The boat goes down: the
    // sea rises to sinkTo over sinkSeconds and you climb for your life; feet at escapeHeight (after 8 s) and the
    // cutscene plays. If the water closes over your head, the sinking starts again from where you were hit.
    public float SinkSeconds { get; set; }
    public float SinkTo { get; set; } = 7.3f;
    public float EscapeHeight { get; set; } = 7.5f;
    public string? SinkLine { get; set; }             // said the moment the rocket hits
    public string? SinkLineId { get; set; }
    public string? ArriveLine { get; set; }           // said when the RPG boat stops and the gunner takes aim
    public string? ArriveLineId { get; set; }
}

/// <summary>Sun, shade and distance fog for a level. Leave it out for flat, unlit colors.</summary>
public sealed class LightingData
{
    public float[] SunDirection { get; set; } = new float[] { 0.45f, 0.75f, 0.35f };
    public string SunColor { get; set; } = "#FFF2D8";
    public float SunStrength { get; set; } = 0.8f;
    public string AmbientColor { get; set; } = "#8A9298";      // light in the shade
    public float FogStart { get; set; } = 30f;
    public float FogEnd { get; set; } = 140f;                   // the fog color is the level's skyColor

    // Atmosphere (all off when left out)
    public float GroundCalm { get; set; }                       // 0-1: tones down busy ground textures
    public float Moss { get; set; }                             // 0-1: big soft patches of moss and damp earth over the ground
    public float Mist { get; set; }                             // 0-1: low mist lying in the hollows
    public float MistHeight { get; set; } = 1.6f;               // how tall the mist is (meters above mistFloor)
    public float MistFloor { get; set; }                        // the height the mist lies on
    public string MistColor { get; set; } = "#D6DDC8";

    // Lighting engine (LightEngine, PostProcess)
    public bool Shadows { get; set; } = true;                   // the sun casts real shadows
    public string? BounceColor { get; set; }                    // light bounced up off the ground (null = from the shade color)
    public float Specular { get; set; } = 0.6f;                 // sun highlights on stone, rock and glossy leaves (0 = matte)
    public float Exposure { get; set; } = 1.1f;                 // overall brightness of the final picture
    public float Bloom { get; set; } = 0.35f;                   // bright things glow
    public float SunShafts { get; set; } = 0.55f;               // rays of sunlight streaming past trees and edges
    public float AmbientOcclusion { get; set; } = 0.7f;         // darkening in corners, under ledges and between plants
    public float Saturation { get; set; } = 1.05f;
    public float Contrast { get; set; } = 1.06f;

    /// <summary>Keep the atmosphere when the sun and fog are swapped for a different look.</summary>
    public void CopyAtmosphereFrom(LightingData? o)
    {
        if (o == null) return;
        GroundCalm = o.GroundCalm; Moss = o.Moss; Mist = o.Mist;
        MistHeight = o.MistHeight; MistFloor = o.MistFloor; MistColor = o.MistColor;
        Shadows = o.Shadows; BounceColor = o.BounceColor; Specular = o.Specular; Exposure = o.Exposure; Bloom = o.Bloom;
        SunShafts = o.SunShafts; AmbientOcclusion = o.AmbientOcclusion; Saturation = o.Saturation; Contrast = o.Contrast;
    }
}

public sealed class BoxData : ThingData
{
    public float[] Position { get; set; } = new float[3];
    public float[] Size { get; set; } = new float[] { 1f, 1f, 1f };
    public string Color { get; set; } = "#888888";
    public bool Hidden { get; set; }        // invisible (solid + hidden = invisible wall; neither = an event zone)
    public string Style { get; set; } = "box"; // how it's drawn: "box", "rock" (mossy boulder), "tree" (trunk + canopy), "ruin" (old stonework) or "wall" (plain, shaded by the light alone)
    public string? Model { get; set; }      // a Blender model (Content/Models/<name>.glb) stretched to fill the box, e.g. "pillar"
    public string? Surface { get; set; }    // photo texture: "ground", "rock", "stone", "bark" or "none" (default comes from the style)
    public bool? Flip { get; set; }         // old files: model turned 180° (Turn replaces this)
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Dynamic { get; set; }       // a real physics object (Core/RigidBodies.cs): falls, tumbles, stacks, gets pushed and knocked
    public float? Mass { get; set; }        // kg, for a dynamic box (default: from its size: GameSettings.PropDensity)
    public string? PhysicsShape { get; set; } // a dynamic box's collision shape: "box" (default) or "sphere" (rolls: boulders, drums on their side)
    public float[]? Tilt { get; set; }      // what an event leaves (Crumbling "X.After"): drawn turned round its middle, degrees about x, y, z (a hanging slab); never solid

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDynamic => Dynamic;

    public Aabb Bounds() => Aabb.FromCenter(LevelLoader.ToVector3(Position), LevelLoader.ToVector3(Size));
}

public static class LevelLoader
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string PathFor(string fileName)
        => Path.Combine(AppContext.BaseDirectory, GameSettings.LevelFolder, fileName);

    public static LevelData Load(string fileName)
    {
        string path = PathFor(fileName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Level not found: {path}");

        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<LevelData>(json, Options)
               ?? throw new InvalidDataException($"Level file is empty or invalid: {path}");
    }

    // ---------------------------------------------------------------- saving (used by the level editor)

    static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The whole level as one string (undo history).</summary>
    public static string Snapshot(LevelData level) => JsonSerializer.Serialize(level, WriteOptions);

    public static LevelData FromSnapshot(string json) => JsonSerializer.Deserialize<LevelData>(json, Options) ?? new LevelData();

    /// <summary>A deep copy of any piece of a level (a box, a decor item...).</summary>
    public static T CloneItem<T>(T item) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(item, WriteOptions), Options)!;

    /// <summary>A level from its JSON text (ToJson's tidy file, or RecordingJson).</summary>
    public static LevelData FromJson(string json) => JsonSerializer.Deserialize<LevelData>(json, Options) ?? new LevelData();

    /// <summary>The level exactly as it is in memory, every number to the last bit (recordings carry this, so a
    /// replay of unsaved editor work starts with everything exactly where it was).</summary>
    public static string RecordingJson(LevelData level) => JsonSerializer.Serialize(level, WriteOptions);

    /// <summary>A full, independent copy of a level.</summary>
    public static LevelData Clone(LevelData level)
        => JsonSerializer.Deserialize<LevelData>(JsonSerializer.Serialize(level, WriteOptions), Options) ?? new LevelData();

    /// <summary>
    /// The level as a tidy file: settings first, then one line per box / decor item, leaving out
    /// anything that's just the default value (so files stay short and readable).
    /// </summary>
    public static string ToJson(LevelData level)
    {
        var root = (JsonObject)JsonSerializer.SerializeToNode(level, WriteOptions)!;
        var sb = new StringBuilder();
        sb.Append("// Made with the Relic level editor (RelicEditor.exe).\n{\n");
        var entries = root.ToList();
        for (int i = 0; i < entries.Count; i++)
        {
            var (key, value) = (entries[i].Key, entries[i].Value);
            if (value == null) continue;
            if (value is JsonArray arr && arr.Count == 0) continue;
            string comma = ",";
            if (value is JsonArray list && list.Count > 0 && list[0] is JsonObject)
            {
                Type? itemType = typeof(LevelData).GetProperties()
                    .FirstOrDefault(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase))?.PropertyType
                    .GetGenericArguments().FirstOrDefault();
                sb.Append($"  \"{key}\": [\n");
                foreach (var item in list)
                    sb.Append("    ").Append(Compact(item!.DeepClone(), itemType)).Append(",\n");
                sb.Append("  ]").Append(comma).Append('\n');
            }
            else if (value is JsonArray points && points.Count > 0 && points[0] is JsonArray)
            {
                sb.Append($"  \"{key}\": [\n");
                foreach (var p in points) sb.Append("    ").Append(p!.ToJsonString()).Append(",\n");
                sb.Append("  ]").Append(comma).Append('\n');
            }
            else
            {
                Type? type = typeof(LevelData).GetProperties()
                    .FirstOrDefault(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase))?.PropertyType;
                string text = value is JsonObject obj ? Compact(obj.DeepClone(), type) : value.ToJsonString();
                sb.Append($"  \"{key}\": ").Append(text).Append(comma).Append('\n');
            }
        }
        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>One line of JSON without the properties that equal a fresh object's defaults.</summary>
    static string Compact(JsonNode node, Type? type)
    {
        if (node is JsonObject obj && type != null && type.GetConstructor(Type.EmptyTypes) != null)
        {
            var defaults = JsonSerializer.SerializeToNode(Activator.CreateInstance(type), type, WriteOptions) as JsonObject;
            if (defaults != null)
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                    if (key != "position" && defaults[key] is { } d && obj[key] is { } v && d.ToJsonString() == v.ToJsonString())
                        obj.Remove(key);
        }
        return Spaced(node.ToJsonString());
    }

    /// <summary>Adds a space after ':' and ',' (outside of text values) so one-line JSON is easier to read.</summary>
    static string Spaced(string json)
    {
        var sb = new StringBuilder(json.Length + json.Length / 4);
        bool inString = false, escaped = false;
        foreach (char ch in json)
        {
            sb.Append(ch);
            if (inString)
            {
                if (escaped) escaped = false;
                else if (ch == '\\') escaped = true;
                else if (ch == '"') inString = false;
            }
            else if (ch == '"') inString = true;
            else if (ch == ':' || ch == ',') sb.Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>The project's own Content/Levels folder (where levels are kept), if the exe is inside the project.</summary>
    public static string? ProjectLevelFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RelicEngine.csproj")))
                return Path.Combine(dir.FullName, GameSettings.LevelFolder);
        return null;
    }

    /// <summary>
    /// Save a level next to the exe (so the game sees it straight away) and into the project's
    /// Content/Levels (so the next build keeps it). The old file is backed up first.
    /// Returns where it was written.
    /// </summary>
    public static List<string> Save(LevelData level, string fileName)
    {
        string json = ToJson(level);
        var folders = new List<string> { Path.Combine(AppContext.BaseDirectory, GameSettings.LevelFolder) };
        if (ProjectLevelFolder() is { } project && !folders.Any(f => Path.GetFullPath(f) == Path.GetFullPath(project)))
            folders.Add(project);

        var written = new List<string>();
        foreach (string folder in folders)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, fileName);
            if (File.Exists(path) && File.ReadAllText(path) != json) Backup(path);
            File.WriteAllText(path, json);
            written.Add(path);
        }
        return written;
    }

    /// <summary>Copies a file into LevelBackups (next to the levels folder's parent) with a timestamp.</summary>
    public static void Backup(string path, string suffix = "")
    {
        try
        {
            string root = Directory.GetParent(Path.GetDirectoryName(path)!)!.Parent!.FullName;
            string folder = Path.Combine(root, "LevelBackups");
            Directory.CreateDirectory(folder);
            string name = Path.GetFileNameWithoutExtension(path) + suffix + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".json";
            File.Copy(path, Path.Combine(folder, name), true);
        }
        catch (Exception)
        {
            // A failed backup never stops a save.
        }
    }

    /// <summary>Write a level straight to a path (autosaves).</summary>
    public static void WriteTo(LevelData level, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson(level));
    }

    public static Vector3 ToVector3(float[]? a)
        => a is { Length: >= 3 } ? new Vector3(a[0], a[1], a[2]) : Vector3.Zero;

    /// <summary>
    /// Turns the level's boxes (and any scenery made solid) into collision. Boxes that aren't solid
    /// don't collide at all; they go in drawOnly so they can still be drawn.
    /// </summary>
    /// <param name="dynamic">When given, dynamic boxes go here (the game makes them rigid bodies) instead of becoming
    /// static collision; when not (the editor), they're ordinary boxes where they stand.</param>
    public static void BuildPhysics(LevelData level, PhysicsWorld world, List<Collider>? drawOnly = null, List<BoxData>? dynamic = null)
    {
        world.Clear();
        drawOnly?.Clear();
        dynamic?.Clear();
        foreach (var box in level.Boxes)
        {
            if (dynamic != null && box.IsDynamic) { dynamic.Add(box); continue; }
            var c = new Collider
            {
                Bounds = box.Bounds(),
                Color = MathUtil.ParseHexColor(box.Color, Color.Gray),
                Climbable = box.Climbable,
                BlocksCamera = box.BlocksCamera,
                Visible = !box.Hidden,
                Style = (box.Style ?? "box").ToLowerInvariant(),
                Tag = box.Tag,
                Model = box.Model ?? "",
                SurfaceName = box.Surface ?? "",
                ModelTurn = box.Turn ?? (box.Flip is bool f ? (f ? 2 : 0) : null),
                Data = box,
            };
            if (box.Solid) world.Add(c);
            else drawOnly?.Add(c);
        }
        if (level.TileMap != null)
            foreach (var b in level.TileMap.ToBoxes())
                world.Add(new Collider
                {
                    Bounds = b.Bounds(),
                    Color = MathUtil.ParseHexColor(b.Color, Color.Gray),
                    Climbable = b.Climbable,
                    BlocksCamera = true,
                    Visible = false,                  // TerrainRenderer draws the natural-looking ground
                    Style = (b.Style ?? "box").ToLowerInvariant(),
                    Tag = "map",
                    SurfaceName = b.Surface ?? "",
                });
        foreach (var d in level.Decor)
        {
            if (!d.Solid) continue;
            world.Add(new Collider
            {
                Bounds = d.Bounds(),
                Climbable = d.Climbable,
                BlocksCamera = d.BlocksCamera,
                Visible = false,                  // the scenery draws itself
                Tag = d.Tag,
                Data = d,
            });
        }
        LedgeLips.Add(world);   // climbable things grow the stone lips you hang from
        world.MarkAllStatic();  // the level stays put: the physics files it in its grid (crumbling takes pieces out, never moves them)
    }

    /// <summary>The boxes and scenery that do something when the player touches them.</summary>
    public static IEnumerable<(ThingData Thing, Aabb Zone)> Behaviors(LevelData level)
    {
        foreach (var b in level.Boxes)
            if (b.HasBehavior) yield return (b, b.Bounds());
        foreach (var d in level.Decor)
            if (d.HasBehavior) yield return (d, d.Bounds());
    }
}
