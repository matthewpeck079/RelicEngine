using System.Numerics;

namespace RelicEngine.Game;

/// <summary>
/// Game feel in one place: every hit and every big moment goes through here, so the feedback is the
/// same everywhere and easy to tune. (From the tip docs: Pragmatic Game Developer's "juice" -
/// flash, knockback, hit-stop, screen shake, particles, sized to how much the hit matters - and
/// Inbound Shovel's hit-stop and trauma-based screen shake.) Never changes the rules, only how they feel.
/// </summary>
public static class Juice
{
    static float hitStopLeft, trauma, time;

    /// <summary>For the self-test: how many times hit-stop and shake have been asked for.</summary>
    public static int HitStops { get; private set; }
    public static int Shakes { get; private set; }

    /// <summary>0 while a hit-stop freezes the game, else 1. GameScene multiplies the game speed by this.</summary>
    public static float TimeScale => hitStopLeft > 0f ? 0f : 1f;

    public static void Reset()
    {
        hitStopLeft = 0f;
        trauma = 0f;
    }

    /// <summary>Call once a frame with the real (unscaled) frame time, so a freeze can end.</summary>
    public static void Update(float realDt)
    {
        if (hitStopLeft > 0f) hitStopLeft -= realDt;
        trauma = MathF.Max(0f, trauma - realDt * GameSettings.ShakeRecovery);
        time += realDt;
    }

    public static void HitStop(float seconds)
    {
        hitStopLeft = MathF.Max(hitStopLeft, seconds);
        HitStops++;
    }

    /// <summary>Add trauma: 0.1 a nudge, 0.4 a hard hit, 1 the biggest thing that can happen.</summary>
    public static void Shake(float amount)
    {
        if (amount <= 0f || GameSettings.ScreenShake <= 0f) return;
        trauma = MathF.Min(1f, trauma + amount);
        Shakes++;
    }

    /// <summary>Where to move the camera this frame (shake grows with trauma squared, so small hits stay subtle).</summary>
    public static Vector3 ShakeOffset(Vector3 right, Vector3 up)
    {
        float s = trauma * trauma * GameSettings.ScreenShake;
        if (s <= 0f) return Vector3.Zero;
        return (right * Noise(time * 25f) + up * Noise(time * 25f + 100f)) * GameSettings.ShakeMaxOffset * s;
    }

    static float Noise(float t) => MathF.Sin(t) * MathF.Sin(t * 2.3f + 1.7f);

    // ---------------------------------------------------------------- the moments

    /// <summary>The player's shot landed on an enemy. Returns how big the hit is (0..1) for the enemy's own reaction.</summary>
    public static float EnemyHit(float damage, bool kill)
    {
        float size = kill ? 1f : Math.Clamp(damage / 40f, 0.2f, 0.6f);
        HitStop(kill ? GameSettings.HitStopKill : GameSettings.HitStopHit);
        Shake(kill ? 0.22f : 0.04f * size);   // your own shots barely shake; a takedown thumps
        return size;
    }

    /// <summary>The player got hurt.</summary>
    public static void PlayerHurt(float damage) => Shake(Math.Clamp(damage / 25f, 0.15f, 0.5f));

    /// <summary>A hard landing; t is 0 (just over the soft limit) to 1 (the hardest).</summary>
    public static void HardLanding(float t) => Shake(0.12f + 0.3f * t);

    /// <summary>Treasure found (Inbound Shovel's "juice the moments that matter: pickups"): a held beat.</summary>
    public static void Pickup() => HitStop(GameSettings.PickupHitStop);

    /// <summary>Something big and loud nearby (a rocket launch).</summary>
    public static void Boom(float strength) => Shake(strength);

    /// <summary>A grenade went off this far from the player: a thump that fades with distance (none past 30 m).</summary>
    public static void Explosion(float distance) => Shake(0.5f * MathF.Max(0f, 1f - distance / 30f));
}
