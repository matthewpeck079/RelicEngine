using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A small enemy speedboat. Races in along a lane, stops off the player's boat and lets its
/// crew shoot. If the crew is still alive when the boarding timer runs out they dive in and
/// swim over; an empty boat drives off and disappears.
/// </summary>
public sealed class EnemyBoat : Entity
{
    enum BoatState { Approaching, Waiting, Leaving }

    // Hull size in the boat's own space (z = forward).
    const float HalfWidth = 1.5f, HalfLength = 3.5f, Bottom = -0.5f, DeckHeight = 0.9f;

    static readonly Color HullColor = new((byte)55, (byte)60, (byte)66, (byte)255);
    static readonly Color DeckColor = new((byte)120, (byte)112, (byte)98, (byte)255);
    static readonly Color CabinColor = new((byte)210, (byte)208, (byte)200, (byte)255);
    static readonly Color GlassColor = new((byte)30, (byte)40, (byte)48, (byte)255);
    static readonly Color StripeColor = new((byte)170, (byte)50, (byte)40, (byte)255);
    static readonly Color FoamColor = new((byte)235, (byte)240, (byte)245, (byte)200);

    // Where the crew stand on deck, in boat space.
    static readonly Vector3[] CrewSpots =
    {
        new(-0.75f, 0f, 1.6f), new(0.75f, 0f, 0.6f), new(0f, 0f, -0.6f),
        new(0.7f, 0f, 2.6f), new(-0.7f, 0f, -0.2f),
    };

    readonly Water water;
    readonly PhysicsWorld world;
    readonly Vector3 from, to;
    readonly float boardingTime;
    readonly bool holdPosition;
    readonly Collider hull;
    readonly List<Enemy> crew = new();

    BoatState state = BoatState.Approaching;
    Vector3 position;
    float yaw;
    float speed;
    float stateTimer;
    float time;

    public bool HasArrived => state != BoatState.Approaching;
    public bool IsLeaving => state == BoatState.Leaving;
    public IReadOnlyList<Enemy> Crew => crew;
    public int CrewAboard => crew.Count(e => e.State == EnemyState.OnBoat);

    /// <summary>Seconds until the crew dive in (only meaningful once arrived).</summary>
    public float TimeUntilBoarding => state == BoatState.Waiting ? MathF.Max(0f, boardingTime - stateTimer) : boardingTime;

    public Action? OnArrived;

    /// <param name="holdPosition">Scripted boats: stay put once arrived, even with nobody aboard.</param>
    public EnemyBoat(Water water, PhysicsWorld world, Vector3 from, Vector3 to, float boardingTime, bool holdPosition = false)
    {
        this.holdPosition = holdPosition;
        this.water = water;
        this.world = world;
        this.from = from;
        this.to = to;
        this.boardingTime = boardingTime;
        position = from;
        Vector3 dir = to - from;
        yaw = MathF.Atan2(dir.X, dir.Z);
        speed = GameSettings.EnemyBoatSpeed;

        hull = world.Add(new Collider
        {
            Bounds = ComputeBounds(),
            Solid = false,          // the player never stands on it; it only stops bullets
            BlocksCamera = false,
            Owner = this,
            Tag = "enemy-boat",
        });
    }

    /// <summary>Create the crew. Call right after adding the boat to a scene.</summary>
    public void SpawnCrew(int count, Func<Vector3, Enemy> createEnemy)
    {
        if (Scene == null) return;
        for (int i = 0; i < Math.Min(count, CrewSpots.Length); i++)
        {
            var enemy = createEnemy(CrewWorldPosition(i));
            crew.Add(Scene.Add(enemy));
        }
    }

    Vector3 ToWorld(Vector3 local)
    {
        float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
        return position + new Vector3(local.X * c + local.Z * s, local.Y, -local.X * s + local.Z * c);
    }

    /// <summary>A point on deck (boat space, x = right, z = forward) in world space.</summary>
    public Vector3 DeckPoint(Vector3 local) => ToWorld(local + new Vector3(0f, DeckHeight, 0f));

    Vector3 CrewWorldPosition(int i) => ToWorld(CrewSpots[i] + new Vector3(0f, DeckHeight, 0f));

    Aabb ComputeBounds()
    {
        float c = MathF.Abs(MathF.Cos(yaw)), s = MathF.Abs(MathF.Sin(yaw));
        float ex = c * HalfWidth + s * HalfLength;
        float ez = s * HalfWidth + c * HalfLength;
        return new Aabb(
            new Vector3(position.X - ex, position.Y + Bottom, position.Z - ez),
            new Vector3(position.X + ex, position.Y + DeckHeight, position.Z + ez));
    }

    public override void Update(float dt)
    {
        time += dt;
        stateTimer += dt;

        switch (state)
        {
            case BoatState.Approaching:
            {
                Vector3 d = to - position;
                d.Y = 0f;
                float dist = d.Length();
                // Ease off the throttle for the last stretch.
                float v = GameSettings.EnemyBoatSpeed * Math.Clamp(dist / 18f, 0.12f, 1f);
                if (dist <= v * dt + 0.05f)
                {
                    position.X = to.X;
                    position.Z = to.Z;
                    state = BoatState.Waiting;
                    stateTimer = 0f;
                    speed = 0f;
                    OnArrived?.Invoke();
                }
                else
                {
                    position += d / dist * v * dt;
                    speed = v;
                }
                break;
            }

            case BoatState.Waiting:
                if (holdPosition)
                    break;
                if (CrewAboard == 0)
                {
                    StartLeaving();
                }
                else if (stateTimer >= boardingTime)
                {
                    foreach (var e in crew) e.StartBoarding();
                    StartLeaving();
                }
                break;

            case BoatState.Leaving:
            {
                Vector3 away = from - to;
                away.Y = 0f;
                if (away.LengthSquared() < 1e-4f) away = Vector3.UnitX;
                away = Vector3.Normalize(away);
                yaw = MathUtil.LerpAngle(yaw, MathF.Atan2(away.X, away.Z), MathUtil.Damp(1.2f, dt));
                speed = MathF.Min(GameSettings.EnemyBoatSpeed, speed + 4f * dt);
                position += new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * speed * dt;

                if (stateTimer > GameSettings.EnemyBoatLeaveTime)
                {
                    world.Remove(hull);
                    Destroy();
                    return;
                }
                break;
            }
        }

        position.Y = water.HeightAt(position.X, position.Z);
        hull.Bounds = ComputeBounds();

        for (int i = 0; i < crew.Count; i++)
            crew[i].SetBoatPosition(CrewWorldPosition(i));
    }

    /// <summary>Take the boat out of the scene immediately.</summary>
    public void Remove()
    {
        world.Remove(hull);
        Destroy();
    }

    void StartLeaving()
    {
        state = BoatState.Leaving;
        stateTimer = 0f;
    }

    public override void Draw3D(float alpha)
    {
        // Gentle rocking, a bit more when running fast.
        float roll = MathF.Sin(time * 1.3f) * 3f;
        float pitch = MathF.Sin(time * 0.9f) * 2f - speed * 0.25f;

        Rlgl.PushMatrix();
        Rlgl.Translatef(position.X, position.Y, position.Z);
        Rlgl.Rotatef(yaw * 180f / MathF.PI, 0f, 1f, 0f);
        Rlgl.Rotatef(roll, 0f, 0f, 1f);
        Rlgl.Rotatef(pitch, 1f, 0f, 0f);

        float hullHeight = DeckHeight - Bottom;
        float hullMid = (DeckHeight + Bottom) * 0.5f;
        DrawCube(new Vector3(0f, hullMid, 0f), HalfWidth * 2f, hullHeight, HalfLength * 2f, HullColor);
        DrawCube(new Vector3(0f, hullMid + 0.15f, HalfLength + 0.4f), HalfWidth * 1.2f, hullHeight - 0.3f, 0.8f, HullColor); // bow
        DrawCube(new Vector3(0f, DeckHeight - 0.25f, 0f), HalfWidth * 2f + 0.02f, 0.12f, HalfLength * 2f + 0.02f, StripeColor);
        DrawCube(new Vector3(0f, DeckHeight - 0.03f, 0f), HalfWidth * 2f - 0.3f, 0.08f, HalfLength * 2f - 0.3f, DeckColor);

        // Little console/cabin and windshield toward the back, outboard motor on the stern.
        DrawCube(new Vector3(0f, DeckHeight + 0.55f, -1.9f), 1.6f, 1.1f, 1.2f, CabinColor);
        DrawCube(new Vector3(0f, DeckHeight + 0.85f, -1.28f), 1.5f, 0.45f, 0.05f, GlassColor);
        DrawCube(new Vector3(0f, DeckHeight - 0.1f, -HalfLength - 0.3f), 0.45f, 1.1f, 0.5f, new Color((byte)25, (byte)25, (byte)28, (byte)255));

        // Foam at the bow and a wake behind when moving.
        if (speed > 1f)
        {
            float k = Math.Clamp(speed / GameSettings.EnemyBoatSpeed, 0f, 1f);
            DrawCube(new Vector3(0f, -0.05f, HalfLength + 0.5f), HalfWidth * 1.6f, 0.08f, 0.6f, FoamColor);
            DrawCube(new Vector3(0f, -0.08f, -HalfLength - 1.5f * k - 0.5f), HalfWidth * 1.4f, 0.06f, 3f * k + 0.5f, FoamColor);
        }

        Rlgl.PopMatrix();
    }
}
