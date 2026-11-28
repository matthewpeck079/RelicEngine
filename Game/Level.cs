using System.Numerics;
using System.Text.Json;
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
}

/// <summary>
/// Scenery with no collision: distant islands, straps on crates, gas tanks, ropes, a coffin...
/// shape: "box" (size), "cylinder" (radius, height, optional radiusTop), "cone" (radius, height),
/// "coffin" (size), "rope" (points, radius). See DecorRenderer for details.
/// position is the box/coffin center, or the base center for cylinders and cones.
/// </summary>
public sealed class DecorData
{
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
    public bool? Flip { get; set; }                            // "model" shape: turned 180°; left out = random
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

public sealed class BoxData
{
    public float[] Position { get; set; } = new float[3];
    public float[] Size { get; set; } = new float[] { 1f, 1f, 1f };
    public string Color { get; set; } = "#888888";
    public bool Climbable { get; set; }
    public bool BlocksCamera { get; set; } = true;
    public bool Hidden { get; set; }        // collision only; something else draws it (e.g. a coffin decor)
    public string Style { get; set; } = "box"; // how it's drawn: "box", "rock" (mossy boulder), "tree" (trunk + canopy) or "ruin" (old stonework)
    public string Tag { get; set; } = "";
    public string? Model { get; set; }      // a Blender model (Content/Models/<name>.glb) stretched to fill the box, e.g. "pillar"
    public string? Surface { get; set; }    // photo texture: "ground", "rock", "stone", "bark" or "none" (default comes from the style)
    public bool? Flip { get; set; }         // model turned 180°: true / false; left out = random (for variety)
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

    public static Vector3 ToVector3(float[]? a)
        => a is { Length: >= 3 } ? new Vector3(a[0], a[1], a[2]) : Vector3.Zero;

    public static void BuildPhysics(LevelData level, PhysicsWorld world)
    {
        world.Clear();
        foreach (var box in level.Boxes)
        {
            world.Add(new Collider
            {
                Bounds = Aabb.FromCenter(ToVector3(box.Position), ToVector3(box.Size)),
                Color = MathUtil.ParseHexColor(box.Color, Color.Gray),
                Climbable = box.Climbable,
                BlocksCamera = box.BlocksCamera,
                Visible = !box.Hidden,
                Style = (box.Style ?? "box").ToLowerInvariant(),
                Tag = box.Tag,
                Model = box.Model ?? "",
                SurfaceName = box.Surface ?? "",
                ModelFlip = box.Flip,
            });
        }
    }
}
