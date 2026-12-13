namespace RelicEngine.Game;

/// <summary>Everything that makes one gun different from another.</summary>
public sealed record WeaponDefinition(
    string Name,
    float Damage,
    float FireRate,            // shots per second
    bool Automatic,            // hold to keep firing
    int MagazineSize,          // +1 in the chamber when reloading a magazine that isn't empty
    int StartingReserve,       // spare ammo
    float ReloadTime,          // seconds, with a round still chambered
    float HipSpreadDegrees,    // accuracy when not aiming (before bloom)
    float AimSpreadDegrees,    // accuracy when aiming
    float Range,               // meters
    float RecoilDegrees,       // camera kick per shot
    string TracerColor,
    float HeadDamage = 0f,     // a hit in the top of an enemy's box; 0 = same as Damage
    float ReloadEmptyTime = 0f,   // from empty (the slide / bolt has to be released too); 0 = ReloadTime
    float RecoilSideDegrees = 0f, // random sideways camera kick per shot, up to this
    GunFx? Fx = null,          // its flash, smoke, tracer and brass (ShotEffects); null = the pistol's
    int MaxReserve = 0,        // the most spare rounds it can carry (ammo pickups stop here); 0 = no cap
    float ShakePerShot = 0f,   // screen-shake trauma each shot adds (Juice.Shake; 0.1 a nudge), less while aiming
    float AimFovScale = 1f,        // its aim view, as shares of the global AimFov / AimCameraDistance / AimLookSensitivity:
    float AimDistanceScale = 1f,   // under 1 a tighter, slower aim (the rifle), so every gun doesn't aim the same
    float AimLookScale = 1f,
    float AimSwayDegrees = 0f);    // aimed in, the reticle drifts about this far while moving (settles standing still); 0 = rigid

/// <summary>
/// The weapon table. Add a gun by adding an entry here and to Loadout.
/// No new code needed. Numbers from the Roblox game (Port/roblox GameSettings.lua S.Pistol / S.Rifle, Weapons/Config.lua),
/// studs turned into meters (1 stud = 0.357 m). Roblox's recoil kicks a reticle dot 1.9 / 2.2 degrees that springs back;
/// what stays is the camera's share, 0.62 * kick / 1.9 up and 0.14 * side / 0.6 sideways, which is what's here.
/// </summary>
public static class Weapons
{
    public static readonly WeaponDefinition Pistol = new(
        Name: "Pistol",            // the CZ 75 B
        Damage: 26f,
        FireRate: 1f / 0.12f,
        Automatic: false,
        MagazineSize: 16,
        StartingReserve: 64,
        ReloadTime: 1.45f,
        HipSpreadDegrees: 2.4f,
        AimSpreadDegrees: 0.35f,
        Range: 450f * 0.357f,
        RecoilDegrees: 0.62f,
        TracerColor: "#FFD696",
        HeadDamage: 55f,
        ReloadEmptyTime: 1.75f,
        RecoilSideDegrees: 0.14f,
        Fx: GunFx.Pistol,
        MaxReserve: 96,
        ShakePerShot: 0.07f,
        AimSwayDegrees: 0.35f);

    public static readonly WeaponDefinition Rifle = new(
        Name: "Rifle",             // the AK-47
        Damage: 34f,
        FireRate: 10f,
        Automatic: true,
        MagazineSize: 30,
        StartingReserve: 90,
        ReloadTime: 2.2f,
        HipSpreadDegrees: 4.6f,
        AimSpreadDegrees: 0.35f,
        Range: 520f * 0.357f,
        RecoilDegrees: 0.62f * 2.2f / 1.9f,
        TracerColor: "#FFD696",
        HeadDamage: 70f,
        ReloadEmptyTime: 2.55f,
        RecoilSideDegrees: 0.14f * 0.9f / 0.6f,
        Fx: GunFx.Rifle,
        MaxReserve: 180,
        ShakePerShot: 0.05f,    // smaller per round: ten a second add up
        AimFovScale: 0.8f,          // 40 degrees to the pistol's 50: a tighter look down the longer gun
        AimDistanceScale: 0.95f,   // (with the tighter FOV he already fills more of the frame)
        AimLookScale: 0.8f,
        AimSwayDegrees: 0.45f);   // the heavier gun wanders a touch more

    /// <summary>What the player starts with, in slot order (1, 2, ...).</summary>
    public static readonly IReadOnlyList<WeaponDefinition> Loadout = new[] { Pistol, Rifle };
}
