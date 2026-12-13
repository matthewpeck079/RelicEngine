using System.Numerics;
using RelicEngine.Core;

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
    static float lastEnemyHitStop = float.NegativeInfinity;

    /// <summary>For the self-test: how many times hit-stop and shake have been asked for.</summary>
    public static int HitStops { get; private set; }
    public static int Shakes { get; private set; }

    /// <summary>0 while a hit-stop freezes the game; during a slow-mo its scale, easing back to 1 at its end; else 1.
    /// GameScene multiplies the game speed by this.</summary>
    public static float TimeScale
    {
        get
        {
            if (hitStopLeft > 0f) return 0f;
            if (SlowMoLeft <= 0f) return 1f;
            float k = Math.Clamp(1f - SlowMoLeft / MathF.Max(slowEase, 1e-3f), 0f, 1f);   // held, then eases up over the last slowEase
            return slowScale + (1f - slowScale) * k * k * (3f - 2f * k);
        }
    }
    static float slowScale = 1f, slowEase;

    /// <summary>Real seconds left of a slow-mo: the last guard of an encounter going down, or a set piece's
    /// (scenarios: juice.SlowMoLeft).</summary>
    public static float SlowMoLeft { get; private set; }

    /// <summary>Run the world at `scale` for `seconds` of real time, easing back to full speed over the last `ease` of them
    /// (a set piece's big moment: Inbound Shovel's "juice the moments that matter").</summary>
    public static void SlowMo(float seconds, float scale, float ease)
    {
        if (seconds <= 0f) return;
        SlowMoLeft = seconds; slowScale = Math.Clamp(scale, 0.05f, 1f); slowEase = Math.Clamp(ease, 0f, seconds);
        SlowMos++;
    }
    /// <summary>For scenarios: how many fights ended in slow-mo.</summary>
    public static int SlowMos { get; private set; }
    static long clearSeen = -1;

    /// <summary>Degrees to add to the view's field this frame (a kill punches in, a hit jolts out); eases back to 0.
    /// The camera adds it last, so it shows aimed in too.</summary>
    public static float FovKick { get; private set; }

    public static void Reset()
    {
        hitStopLeft = 0f;
        trauma = 0f;
        FovKick = 0f;
        SuppressLeft = 0f;
        SlowMoLeft = 0f;
        clearSeen = -1;
        lastEnemyHitStop = float.NegativeInfinity;
    }

    /// <summary>Call once a frame with the real (unscaled) frame time, so a freeze can end.</summary>
    public static void Update(float realDt)
    {
        // Inbound Shovel's "juice the moments that matter": the fight's last guard down (Enemy.Die logs "encounter_clear")
        // slows the world a beat after the kill's freeze. Only listens to the log; game time only, input is read every frame.
        if (clearSeen < 0 || clearSeen > EventLog.Total) clearSeen = EventLog.Total;
        foreach (var e in EventLog.Since(clearSeen))
            if (e.Kind == "encounter_clear") SlowMo(GameSettings.SlowMoTime, GameSettings.SlowMoScale, GameSettings.SlowMoTime / 2f);
        clearSeen = EventLog.Total;
        if (hitStopLeft > 0f) hitStopLeft -= realDt;
        else SlowMoLeft = MathF.Max(0f, SlowMoLeft - realDt);
        trauma = MathF.Max(0f, trauma - realDt * GameSettings.ShakeRecovery);
        if (hitStopLeft <= 0f) FovKick *= MathF.Exp(-GameSettings.FovKickRecovery * realDt);   // held through a kill's freeze, then eases
        SuppressLeft = MathF.Max(0f, SuppressLeft - realDt / MathF.Max(0.01f, GameSettings.SuppressTime));
        time += realDt;
    }

    /// <summary>Punch the field of view by this many degrees (negative = in); the bigger of a kick in progress and this one.</summary>
    public static void Kick(float degrees)
    {
        degrees *= GameSettings.ScreenShake;   // (the same motion switch as shake)
        if (MathF.Abs(degrees) > MathF.Abs(FovKick)) FovKick = degrees;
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
        // Inbound Shovel's hit-stop sized to the attack: single shots and kills freeze, a full-auto stream doesn't stutter.
        if (kill || time - lastEnemyHitStop >= GameSettings.HitStopGap)
        {
            HitStop(kill ? GameSettings.HitStopKill : GameSettings.HitStopHit);
            lastEnemyHitStop = time;
        }
        Shake(kill ? 0.22f : 0.04f * size);   // your own shots barely shake; a takedown thumps
        if (kill) Kick(GameSettings.FovKickKill);
        return size;
    }

    /// <summary>The player got hurt.</summary>
    public static void PlayerHurt(float damage)
    {
        Shake(Math.Clamp(damage / 25f, 0.15f, 0.5f));
        Kick(GameSettings.FovKickHurt * Math.Clamp(damage / 25f, 0.4f, 1.5f));
    }

    /// <summary>A hard landing; t is 0 (just over the soft limit) to 1 (the hardest).</summary>
    public static void HardLanding(float t) => Shake(0.12f + 0.3f * t);

    /// <summary>Treasure found (Inbound Shovel's "juice the moments that matter: pickups"): a held beat.</summary>
    public static void Pickup() => HitStop(GameSettings.PickupHitStop);

    /// <summary>Something big and loud nearby (a rocket launch).</summary>
    public static void Boom(float strength) => Shake(strength);

    /// <summary>A grenade went off this far from the player: a thump that fades with distance (none past 30 m).</summary>
    public static void Explosion(float distance) => Shake(0.5f * MathF.Max(0f, 1f - distance / 30f));

    /// <summary>Under fire: 0..1, how dark the screen's edges are from the last near miss; fades over SuppressTime.</summary>
    public static float SuppressLeft { get; private set; }
    /// <summary>For scenarios: near misses that counted.</summary>
    public static int NearMisses { get; private set; }

    /// <summary>An enemy round flew from..to and missed: if it passed within SuppressRadius of head, the edges darken and
    /// the view flinches, more the closer it came, so being shot at reads even when nothing hits (cover feels earned).</summary>
    public static void NearMiss(Vector3 from, Vector3 to, Vector3 head)
    {
        Vector3 seg = to - from;
        float t = seg.LengthSquared() > 1e-6f ? Math.Clamp(Vector3.Dot(head - from, seg) / seg.LengthSquared(), 0f, 1f) : 0f;
        float close = 1f - Vector3.Distance(head, from + seg * t) / MathF.Max(0.01f, GameSettings.SuppressRadius);
        if (close <= 0f) return;
        SuppressLeft = MathF.Max(SuppressLeft, close);
        NearMisses++;
        Shake(GameSettings.SuppressShake * close);
    }

    /// <summary>The under-fire edge: dark (not the red of being hurt), over the picture and under the HUD.</summary>
    public static void DrawSuppression(int w, int h)
    {
        float a = SuppressLeft * GameSettings.SuppressVignette;
        if (a <= 0.01f) return;
        var dark = new Raylib_cs.Color((byte)6, (byte)4, (byte)2, (byte)(255 * Math.Clamp(a, 0f, 1f)));
        var clear = new Raylib_cs.Color((byte)6, (byte)4, (byte)2, (byte)0);
        int bw = w / 4, bh = h / 4;
        Raylib_cs.Raylib.DrawRectangleGradientH(0, 0, bw, h, dark, clear);
        Raylib_cs.Raylib.DrawRectangleGradientH(w - bw, 0, bw, h, clear, dark);
        Raylib_cs.Raylib.DrawRectangleGradientV(0, 0, w, bh, dark, clear);
        Raylib_cs.Raylib.DrawRectangleGradientV(0, h - bh, w, bh, clear, dark);
    }
}
