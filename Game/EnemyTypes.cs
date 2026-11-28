namespace RelicEngine.Game;

/// <summary>Everything that makes one kind of enemy different from another.</summary>
public sealed record EnemyDefinition(
    string Name,
    float Health,
    float ShotDamage,          // per bullet that hits you
    float HitChance,           // 0..1 chance each shot hits when they can see you
    float FireIntervalMin,     // seconds between shots (random in this range)
    float FireIntervalMax,
    float ShotRange,
    float MeleeDamage,         // once they're on your boat
    float MeleeInterval,
    float MeleeRange,
    float RunSpeed,
    float SwimSpeed,
    string OutfitColor,
    string AccentColor);

/// <summary>
/// The enemy table. Add a new kind of enemy by adding an entry here and to All;
/// a level picks one by name in "enemyWaves": { "enemyType": "..." }.
/// </summary>
public static class EnemyTypes
{
    public static readonly EnemyDefinition Mercenary = new(
        Name: "Mercenary",
        Health: 150f,
        ShotDamage: 6f,
        HitChance: 0.3f,
        FireIntervalMin: 1.6f,
        FireIntervalMax: 3.0f,
        ShotRange: 90f,
        MeleeDamage: 12f,
        MeleeInterval: 1.0f,
        MeleeRange: 1.4f,
        RunSpeed: 4.2f,
        SwimSpeed: 2.0f,
        OutfitColor: "#3B4A3A",
        AccentColor: "#A8322B");

    public static readonly IReadOnlyList<EnemyDefinition> All = new[] { Mercenary };

    public static EnemyDefinition Find(string? name)
        => All.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Mercenary;
}
