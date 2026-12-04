using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Little puffs of dust that make movement feel physical: kicked up by footsteps when sprinting, a
/// ring when landing (bigger the harder the landing), and a puff of grit where the hands catch a ledge.
/// The dust takes its color from what's underfoot (sand is sandy, grass is earthy), lightened.
/// </summary>
public sealed class Dust : Entity
{
    sealed class Puff
    {
        public Vector3 Pos, Vel;
        public float Size, Age, Life;
        public Color Color;
    }

    readonly List<Puff> puffs = new();
    readonly Player player;
    readonly PhysicsWorld world;
    readonly Random rng = new(11);
    PlayerState lastState;
    float airVelY, stride;
    Vector3 lastFeet;

    public Dust(Player player, PhysicsWorld world)
    {
        this.player = player;
        this.world = world;
        lastState = player.State;
        lastFeet = player.Position;
    }

    /// <summary>How many puffs are in the air (for the self-test).</summary>
    public int Count => puffs.Count;
    public int Bursts { get; private set; }

    public override void FixedUpdate(float dt)
    {
        var state = player.State;
        Vector3 feet = player.Position;

        if (lastState == PlayerState.Airborne && state == PlayerState.Grounded && airVelY < -6f)
        {
            float k = Math.Clamp((-airVelY - 6f) / 12f, 0f, 1f);
            Burst(feet, 6 + (int)(k * 10), 0.6f + k * 1.6f, ring: true);
        }
        if (lastState == PlayerState.Airborne && state == PlayerState.Hanging && player.Ledge is Collider l)
        {
            // A few specks of grit knocked off the edge under the hands (big puffs here read as a bubble round the head).
            Bursts++;
            var hands = new Vector3(feet.X, l.Bounds.Max.Y, feet.Z) + player.Facing * GameSettings.PlayerRadius;
            for (int i = 0; i < 4; i++)
                Spawn(hands + Jitter(0.3f) * new Vector3(1f, 0f, 1f), Jitter(0.4f) + new Vector3(0f, -0.9f, 0f), 0.025f, 0.45f, Lighten(l.Color));
        }
        if (state == PlayerState.Grounded && player.Sprinting)
        {
            stride += new Vector2(feet.X - lastFeet.X, feet.Z - lastFeet.Z).Length();
            if (stride > 1.15f)
            {
                stride = 0f;
                Vector3 back = -new Vector3(player.Velocity.X, 0f, player.Velocity.Z);
                if (back.LengthSquared() > 0.01f) back = Vector3.Normalize(back);
                for (int i = 0; i < 3; i++) Spawn(feet + back * 0.2f, back * 0.8f + Jitter(0.5f) + new Vector3(0, 0.5f, 0), 0.14f, 0.55f, GroundColor(feet));
            }
        }
        if (state == PlayerState.Airborne) airVelY = player.Velocity.Y;
        lastState = state;
        lastFeet = feet;

        foreach (var p in puffs)
        {
            p.Age += dt;
            p.Pos += p.Vel * dt;
            p.Vel *= MathF.Exp(-3.2f * dt);
            p.Vel.Y += 0.25f * dt;   // warm dust drifts up a little
        }
        puffs.RemoveAll(p => p.Age >= p.Life);
    }

    void Burst(Vector3 at, int n, float strength, bool ring, Color? colorFrom = null)
    {
        Bursts++;
        Color c = colorFrom is Color cf ? Lighten(cf) : GroundColor(at);
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * MathF.Tau + (float)rng.NextDouble() * 0.4f;
            Vector3 v = ring ? new Vector3(MathF.Cos(a), 0.15f, MathF.Sin(a)) * strength * (1.5f + (float)rng.NextDouble())
                             : Jitter(0.8f) + new Vector3(0, -0.4f, 0);
            Spawn(at + new Vector3(0, 0.05f, 0), v, 0.16f + strength * 0.08f, 0.7f + strength * 0.25f, c);
        }
    }

    void Spawn(Vector3 pos, Vector3 vel, float size, float life, Color color)
    {
        if (puffs.Count > 160) puffs.RemoveAt(0);
        puffs.Add(new Puff { Pos = pos, Vel = vel, Size = size * (0.8f + (float)rng.NextDouble() * 0.4f), Life = life, Color = color });
    }

    Vector3 Jitter(float s) => new(((float)rng.NextDouble() - 0.5f) * s, ((float)rng.NextDouble() - 0.5f) * s, ((float)rng.NextDouble() - 0.5f) * s);

    Color GroundColor(Vector3 feet)
    {
        if (world.Raycast(feet + new Vector3(0, 0.3f, 0), -Vector3.UnitY, 0.8f, out _, out Collider? hit, c => c.Solid) && hit != null)
            return Lighten(hit.Color);
        return new Color((byte)200, (byte)188, (byte)164, (byte)255);
    }

    static Color Lighten(Color c) => new((byte)(c.R + (225 - c.R) * 0.55f), (byte)(c.G + (215 - c.G) * 0.55f), (byte)(c.B + (195 - c.B) * 0.55f), (byte)255);

    public override void Draw3D(float alpha)
    {
        foreach (var p in puffs)
        {
            float k = p.Age / p.Life;
            float size = p.Size * (1f + k * 2.2f);
            byte a = (byte)(120 * (1f - k) * (1f - k) * MathF.Min(1f, p.Age * 12f));
            DrawSphereEx(p.Pos, size, 5, 7, new Color(p.Color.R, p.Color.G, p.Color.B, a));
        }
    }
}
