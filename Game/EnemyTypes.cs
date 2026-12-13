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
    float RunSpeed,            // boarders run at this; a guard walks at GuardMoveSpeed scaled by RunSpeed / Mercenary's
    float SwimSpeed,
    string OutfitColor,
    string AccentColor,
    bool TakesCover = true,    // a guard that's shot ducks behind cover and peeks out to fire (Enemy.StartCover)
    bool Rushes = false);      // an alert guard keeps closing in on you, even with a shot (Enemy.Reposition)

/// <summary>
/// The enemy table. Add a new kind of enemy by adding an entry here and to All;
/// a level picks one by name in "enemyWaves": { "enemyType": "..." }.
/// </summary>
public static class EnemyTypes
{
    public static readonly EnemyDefinition Mercenary = new(
        Name: "Mercenary",
        Health: 95f,           // 4 pistol body hits or 2 to the head, 3 rifle rounds: a story shooter, not a sponge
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

    /// <summary>The tank: soaks about fifteen pistol rounds, walks slowly, fires seldom but hard. Flank him or use a grenade.</summary>
    public static readonly EnemyDefinition Heavy = Mercenary with
    {
        Name = "Heavy",
        Health = 400f,
        ShotDamage = 14f,
        FireIntervalMin = 2.6f,
        FireIntervalMax = 4.0f,
        RunSpeed = 3.0f,
        SwimSpeed = 1.4f,
        OutfitColor = "#2B2B30",
        AccentColor = "#C9A227",
    };

    /// <summary>The flusher: frail and quick, short range, so an alert one closes in on you when he repositions.</summary>
    public static readonly EnemyDefinition Rusher = Mercenary with
    {
        Name = "Rusher",
        Health = 70f,
        ShotDamage = 5f,
        HitChance = 0.4f,
        FireIntervalMin = 1.0f,
        FireIntervalMax = 1.8f,
        ShotRange = 25f,
        MeleeDamage = 18f,
        RunSpeed = 6.3f,
        TakesCover = false,   // he flushes you; he doesn't hide
        Rushes = true,
        OutfitColor = "#6B4A2A",
        AccentColor = "#D8D0B8",
    };

    public static readonly IReadOnlyList<EnemyDefinition> All = new[] { Mercenary, Heavy, Rusher };

    public static EnemyDefinition Find(string? name)
        => All.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Mercenary;
}
