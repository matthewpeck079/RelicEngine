using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A thrown grenade (the Roblox game's Mk-NDI, Grenades.lua): a lob along the camera, bouncing off the level, a fixed
/// 2.3 s fuse, then a blast that hurts everything shootable within 6 m (falling off with distance squared; the
/// thrower takes half). PlayerShooting throws them (G, four per life); the blast's look is ShotEffects.Explosion.
/// </summary>
public sealed class Grenade : Entity
{
    const float S = 0.357f;                    // meters in a Roblox stud
    public const int PerLife = 4;
    public const float Cooldown = 0.6f;
    public const float Fuse = 2.3f;
    public const float Speed = 56f * S;
    public const float Radius = 17f * S;       // the blast
    public const float Damage = 95f;
    const float BallRadius = 0.7f * S * 0.5f;

    readonly PhysicsWorld world;
    readonly ShotEffects effects;
    readonly Player thrower;
    Vector3 position, previous, velocity;
    float age;

    public Vector3 Position => position;

    public Grenade(PhysicsWorld world, ShotEffects effects, Player thrower, Vector3 from, Vector3 direction)
    {
        this.world = world;
        this.effects = effects;
        this.thrower = thrower;
        position = previous = from;
        velocity = Vector3.Normalize(direction) * Speed;
    }

    public override void FixedUpdate(float dt)
    {
        previous = position;
        age += dt;
        if (age >= Fuse) { Explode(); return; }
        velocity.Y += GameSettings.Gravity * dt;
        Vector3 before = velocity;
        Vector3 n = ShotEffects.Bounce(world, ref position, ref velocity, dt, BallRadius, 0.3f, 0.75f);
        if (Vector3.Dot(before, n) < -1.5f) effects.OnSound?.Invoke("grenade_bounce", position);   // GameAudio listens
        if (n.Y > 0.7f) velocity *= MathF.Exp(-2.5f * dt);   // rolling to a stop on the ground
        if (position.Y < GameSettings.KillPlaneY) Destroy();
    }

    void Explode()
    {
        Destroy();
        Vector3 at = position;
        // Everyone in range, found before anyone is hurt (a kill takes its collider out of the world).
        var targets = world.Colliders.Where(c => c.Owner is IDamageable)
                                     .GroupBy(c => c.Owner!)
                                     .Select(g => ((IDamageable)g.Key, g.First().Bounds.Center))
                                     .ToList();
        var hurt = new List<string>();
        foreach (var (target, center) in targets)
        {
            float damage = Falloff(Vector3.Distance(center, at));
            if (damage <= 1f) continue;
            target.TakeDamage(damage, center);
            hurt.Add(FormattableString.Invariant($"{(target as Entity)?.Name ?? "a target"} {damage:0}"));
        }
        float self = Falloff(Vector3.Distance(thrower.Center, at)) * 0.5f;   // your own grenade still bites
        if (self > 1f) { thrower.TakeDamage(self); hurt.Add(FormattableString.Invariant($"{thrower.Name} {self:0}")); }

        effects.Explosion(at);
        Juice.Explosion(Vector3.Distance(thrower.Center, at));
        EventLog.Add(Name, "exploded", FormattableString.Invariant($"at {at.X:0.0} {at.Y:0.0} {at.Z:0.0}") + (hurt.Count > 0 ? ": " + string.Join(", ", hurt) : ""));
    }

    static float Falloff(float distance)
    {
        float k = Math.Clamp(1f - distance / Radius, 0f, 1f);
        return Damage * k * k;
    }

    public override void Draw3D(float alpha)
    {
        Vector3 p = Vector3.Lerp(previous, position, alpha);
        DrawSphereEx(p, BallRadius, 8, 10, new Color((byte)64, (byte)74, (byte)52, (byte)255));
        // The fuse: a small red glow on top, blinking faster as it burns down.
        float blink = MathF.Sin(age * (8f + age * 10f)) > 0f ? 1f : 0.45f;
        DrawSphereEx(p + new Vector3(0f, BallRadius * 0.95f, 0f), BallRadius * 0.28f, 5, 6, new Color((byte)255, (byte)60, (byte)40, (byte)(255 * blink)));
    }
}
