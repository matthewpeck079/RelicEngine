using System.Numerics;
using System.Reflection;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>What a point thing gets when the game spawns it.</summary>
public sealed record PointSpawn(Player Player, PlayerShooting? Shooting, Action<Vector3> OnTreasure);

/// <summary>
/// One kind of thing placed at a single point in a level (treasure, hidden treasure, ammo): everything the editor,
/// the map tools, the flow bot and the game need to know about it, in one row.
/// </summary>
public sealed record PointKind(
    string Id,                 // the name of its value in Editor's Kind enum ("Glint")
    string Label,              // the editor's name for one ("Hidden treasure" shows as "Hidden treasure 3")
    string Word,               // its word in the map report and the flow bot ("glint")
    string Field,              // its list on LevelData: nameof(LevelData.Glints)
    string Hint,               // the Add palette tile's text
    Func<string> Note,         // the inspector's line about it (a function: it may quote a live setting)
    int Color,                 // editor color, 0xRRGGBB
    float PlaceUp,             // placed this far above the surface clicked
    Vector3 BoxMin,            // the editor's pick box, relative to its position
    Vector3 BoxMax,
    bool IsTreasure,           // counts toward "N of M treasure found" (and spawns before the gun: see GameScene)
    Func<Vector3, PointSpawn, Entity> Spawn)
{
    PropertyInfo? prop;

    /// <summary>This kind's positions in a level.</summary>
    public List<float[]> List(LevelData level)
    {
        prop ??= typeof(LevelData).GetProperty(Field) ?? throw new InvalidOperationException($"LevelData has no {Field}");
        return (List<float[]>)prop.GetValue(level)!;
    }
}

/// <summary>
/// The point-thing table. Add a kind: a List&lt;float[]&gt; on LevelData, a value named like Id in Editor's Kind enum,
/// a row here, and the Entity it spawns. The editor (palette, outliner, inspector, move, copy, delete, map), the map
/// tool, the flow bot and the game all read this table. Order matters: the game spawns them in this order.
/// </summary>
public static class PointKinds
{
    public static readonly IReadOnlyList<PointKind> All = new PointKind[]
    {
        new("Treasure", "Treasure", "treasure", nameof(LevelData.Treasures), "A treasure pickup",
            () => "A treasure pickup.", 0xF2C14E, 0.3f,
            new Vector3(-0.35f, -0.05f, -0.35f), new Vector3(0.35f, 0.65f, 0.35f), IsTreasure: true,
            (p, s) => new Treasure(p, s.Player, s.OnTreasure)),
        new("Glint", "Hidden treasure", "glint", nameof(LevelData.Glints), "A tiny golden glow; walk up and press E",
            () => "Put it right on the floor. Walk up to it and press E.", 0xF2C14E, 0f,
            new Vector3(-0.3f, -0.15f, -0.3f), new Vector3(0.3f, 0.45f, 0.3f), IsTreasure: true,
            (p, s) => new TreasureGlint(p, s.Player, s.OnTreasure)),
        new("Ammo", "Ammo", "ammo", nameof(LevelData.AmmoPickups), "Walk over it to pick up ammo",
            () => $"Walking over it gives every weapon {GameSettings.AmmoPickupAmount} magazine(s), up to what it can carry; with every gun full it stays.", 0x9AAF5C, 0f,
            new Vector3(-0.3f, 0f, -0.2f), new Vector3(0.3f, 0.35f, 0.2f), IsTreasure: false,
            (p, s) => new AmmoPickup(p, s.Player, s.Shooting!)),
        new("Gun", "Gun", "gun", nameof(LevelData.GunPickups), "A gun to find; the level starts without it",
            () => "The level starts without the last gun of the loadout (the rifle); walking over this gives it, with its ammo, in hand. The pistol is always carried.", 0x6E7C8C, 0f,
            new Vector3(-0.5f, 0f, -0.15f), new Vector3(0.6f, 0.2f, 0.15f), IsTreasure: false,
            (p, s) => new GunPickup(p, s.Player, s.Shooting!)),
    };

    public static PointKind? Find(string id) => All.FirstOrDefault(k => k.Id == id);
}
