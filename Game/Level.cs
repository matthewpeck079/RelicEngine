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
    public List<TargetData> Targets { get; set; } = new();
    public EnemyWaveData? EnemyWaves { get; set; }          // ocean levels only (needs waterLevel)
    public RescuePlaneData? RescuePlane { get; set; }        // story ending (needs waterLevel)
    public RpgAmbushData? RpgAmbush { get; set; }            // scripted RPG boat that ends the level (needs waterLevel)
    public string? StartSubtitle { get; set; }               // a line of subtitle shown when the level starts
    public List<GuardData> Guards { get; set; } = new();     // enemies placed in the level: they stand their ground and shoot
    public List<float[]> AmmoPickups { get; set; } = new();  // ammo lying around: walk over it to pick it up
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

    // When the player touches it (or walks into it, for things that aren't solid):
    public string? Say { get; set; }                   // show this subtitle
    public bool Checkpoint { get; set; }               // dying restarts here
    public string? GoToLevel { get; set; }             // go to this level...
    public string? CutsceneText { get; set; }          // ...through a cutscene screen with this text (empty = straight there)
    public bool Once { get; set; } = true;             // only the first time

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasBehavior => !string.IsNullOrWhiteSpace(Say) || Checkpoint || !string.IsNullOrWhiteSpace(GoToLevel);
}

/// <summary>An enemy placed in a level: stands where it's put and shoots at the player.</summary>
public sealed class GuardData
{
    public float[] Position { get; set; } = new float[3];
    public string Type { get; set; } = "Mercenary";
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
    public List<float[]> Points { get; set; } = new();        // ropes: the path
    public bool Closed { get; set; }                           // ropes: loop back to the first point
    public int? Seed { get; set; }                             // random layout (barnacles, leaves); default comes from position
    public int Barnacles { get; set; } = 320;                  // coffins: how many
    public int Count { get; set; }                             // ferns: leaves, grass: blades
    public string? Model { get; set; }                         // "model" shape: which Blender model fills the size box (e.g. "barrel")
    public string? Surface { get; set; }                       // "model" shape: photo texture, like boxes (default none)
    public bool? Flip { get; set; }                            // old files: turned 180° (Turn replaces this)

    public static bool UsesSize(string shape) => shape is "box" or "coffin" or "glyphs" or "flow" or "waterfall" or "model";
    public static bool UsesPoints(string shape) => shape is "rope" or "liana" or "lightshaft";
    public static bool UsesRadius(string shape) => shape is "cylinder" or "cone" or "bush" or "fern" or "grass" or "groundcover" or "pebbles";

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
    public float FirstBoatDelay { get; set; } = GameSettings.FirstEnemyBoatDelay;
    public float BoatInterval { get; set; } = GameSettings.EnemyBoatInterval;
    public float BoardingTime { get; set; } = GameSettings.EnemyBoardingTime;
    public int CrewPerBoat { get; set; } = GameSettings.EnemyCrewPerBoat;
    public int MaxBoats { get; set; }                       // 0 = keep coming forever
    public string EnemyType { get; set; } = "Mercenary";    // a name from EnemyTypes.cs
    public string BoardTag { get; set; } = "hull";          // tag of the box enemies swim to and climb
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
    public string NextLevel { get; set; } = "jungle_level.json";
    public string LoadingText { get; set; } = "Temporary";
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
}

public sealed class TargetData
{
    public float[] Position { get; set; } = new float[3]; // feet position
    public float Health { get; set; } = GameSettings.TargetDefaultHealth;
}

public sealed class BoxData : ThingData
{
    public float[] Position { get; set; } = new float[3];
    public float[] Size { get; set; } = new float[] { 1f, 1f, 1f };
    public string Color { get; set; } = "#888888";
    public bool Hidden { get; set; }        // invisible (solid + hidden = invisible wall; neither = an event zone)
    public string Style { get; set; } = "box"; // how it's drawn: "box", "rock" (mossy boulder), "tree" (trunk + canopy) or "ruin" (old stonework)
    public string? Model { get; set; }      // a Blender model (Content/Models/<name>.glb) stretched to fill the box, e.g. "pillar"
    public string? Surface { get; set; }    // photo texture: "ground", "rock", "stone", "bark" or "none" (default comes from the style)
    public bool? Flip { get; set; }         // old files: model turned 180° (Turn replaces this)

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
    public static void BuildPhysics(LevelData level, PhysicsWorld world, List<Collider>? drawOnly = null)
    {
        world.Clear();
        drawOnly?.Clear();
        foreach (var box in level.Boxes)
        {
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
            };
            if (box.Solid) world.Add(c);
            else drawOnly?.Add(c);
        }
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
            });
        }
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
