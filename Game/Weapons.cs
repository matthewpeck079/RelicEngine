namespace RelicEngine.Game;

/// <summary>Everything that makes one gun different from another.</summary>
public sealed record WeaponDefinition(
    string Name,
    float Damage,
    float FireRate,            // shots per second
    bool Automatic,            // hold to keep firing
    int MagazineSize,
    int StartingReserve,       // spare ammo
    float ReloadTime,          // seconds
    float HipSpreadDegrees,    // accuracy when not aiming
    float AimSpreadDegrees,    // accuracy when aiming
    float Range,               // meters
    float RecoilDegrees,       // camera kick per shot
    string TracerColor);

/// <summary>
/// The weapon table. Add a gun by adding an entry here and to Loadout.
/// No new code needed.
/// </summary>
public static class Weapons
{
    public static readonly WeaponDefinition Pistol = new(
        Name: "Pistol",
        Damage: 34f,
        FireRate: 5f,
        Automatic: false,
        MagazineSize: 12,
        StartingReserve: 60,
        ReloadTime: 1.2f,
        HipSpreadDegrees: 3.5f,
        AimSpreadDegrees: 0.5f,
        Range: 80f,
        RecoilDegrees: 1.2f,
        TracerColor: "#FFE08A");

    public static readonly WeaponDefinition Rifle = new(
        Name: "Rifle",
        Damage: 20f,
        FireRate: 10f,
        Automatic: true,
        MagazineSize: 30,
        StartingReserve: 120,
        ReloadTime: 2.0f,
        HipSpreadDegrees: 5f,
        AimSpreadDegrees: 1.2f,
        Range: 120f,
        RecoilDegrees: 0.6f,
        TracerColor: "#FFB060");

    /// <summary>What the player starts with, in slot order (1, 2, ...).</summary>
    public static readonly IReadOnlyList<WeaponDefinition> Loadout = new[] { Pistol, Rifle };
}
