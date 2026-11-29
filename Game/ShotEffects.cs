using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>Anything that can be shot.</summary>
public interface IDamageable
{
    void TakeDamage(float amount, Vector3 hitPoint);
}

/// <summary>Bullet tracers, muzzle flashes and impact sparks. Purely visual.</summary>
public sealed class ShotEffects : Entity
{
    struct Tracer
    {
        public Vector3 From, To;
        public float Life;
        public Color Color;
    }

    struct Spark
    {
        public Vector3 Position, Velocity;
        public float Life;
        public Color Color;
    }

    readonly List<Tracer> tracers = new();
    readonly List<Spark> sparks = new();
    Vector3 flashPosition;
    float flashLife;

    /// <summary>A burst of sparks flying out (an enemy going down).</summary>
    public void Burst(Vector3 at, Vector3 direction, int count, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 random = new(Clock.Cosmetic.NextSingle() * 2f - 1f, Clock.Cosmetic.NextSingle() * 1.5f, Clock.Cosmetic.NextSingle() * 2f - 1f);
            sparks.Add(new Spark
            {
                Position = at,
                Velocity = (direction * 2.5f + random * 3f) * (0.6f + Clock.Cosmetic.NextSingle()),
                Life = 0.3f + Clock.Cosmetic.NextSingle() * 0.3f,
                Color = color,
            });
        }
    }

    /// <summary>Every shot fired (from, to, hit something): the foliage listens so bushes rustle when shots go through.</summary>
    public Action<Vector3, Vector3, bool>? OnShot;

    public void Shot(Vector3 muzzle, Vector3 end, Color tracerColor, bool hitSomething, Vector3 surfaceFacing, bool hitTarget)
    {
        OnShot?.Invoke(muzzle, end, hitSomething);
        tracers.Add(new Tracer { From = muzzle, To = end, Life = GameSettings.TracerLifetime, Color = tracerColor });
        flashPosition = muzzle;
        flashLife = 0.05f;

        if (!hitSomething) return;

        Color sparkColor = hitTarget ? new Color((byte)255, (byte)90, (byte)70, (byte)255)
                                     : new Color((byte)255, (byte)200, (byte)120, (byte)255);
        for (int i = 0; i < GameSettings.ImpactSparkCount; i++)
        {
            Vector3 random = new(
                Clock.Cosmetic.NextSingle() * 2f - 1f,
                Clock.Cosmetic.NextSingle() * 2f - 1f,
                Clock.Cosmetic.NextSingle() * 2f - 1f);
            Vector3 velocity = (surfaceFacing * 2.5f + random * 2f) * (0.6f + Clock.Cosmetic.NextSingle());
            sparks.Add(new Spark
            {
                Position = end + surfaceFacing * 0.02f,
                Velocity = velocity,
                Life = 0.25f + Clock.Cosmetic.NextSingle() * 0.2f,
                Color = sparkColor,
            });
        }
    }

    public override void Update(float dt)
    {
        flashLife -= dt;

        for (int i = tracers.Count - 1; i >= 0; i--)
        {
            var t = tracers[i];
            t.Life -= dt;
            if (t.Life <= 0f) tracers.RemoveAt(i);
            else tracers[i] = t;
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i];
            s.Life -= dt;
            s.Velocity.Y += GameSettings.Gravity * 0.5f * dt;
            s.Position += s.Velocity * dt;
            if (s.Life <= 0f) sparks.RemoveAt(i);
            else sparks[i] = s;
        }
    }

    public override void Draw3D(float alpha)
    {
        foreach (var t in tracers)
        {
            float a = Math.Clamp(t.Life / GameSettings.TracerLifetime, 0f, 1f);
            var c = new Color(t.Color.R, t.Color.G, t.Color.B, (byte)(220 * a));
            DrawCylinderEx(t.From, t.To, 0.012f, 0.012f, 4, c);
        }

        if (flashLife > 0f)
            DrawSphere(flashPosition, 0.12f, new Color((byte)255, (byte)230, (byte)150, (byte)230));

        foreach (var s in sparks)
            DrawSphere(s.Position, 0.035f, s.Color);
    }
}
