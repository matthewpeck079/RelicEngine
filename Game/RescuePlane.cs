using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The pilot's seaplane. Once its trigger fires (the RPG boat has stopped), it flies in along the
/// level's approach path, lands on the water and pulls up near your boat, with the pilot standing
/// on the float waving. The last point of the path is where it stops.
/// </summary>
public sealed class RescuePlane : Entity, IStoryDebug
{
    enum PlaneState { NotYet, Approaching, Waiting }

    static readonly Color BodyColor = new((byte)232, (byte)226, (byte)208, (byte)255);
    static readonly Color TrimColor = new((byte)165, (byte)45, (byte)38, (byte)255);
    static readonly Color GlassColor = new((byte)35, (byte)50, (byte)60, (byte)255);
    static readonly Color DarkColor = new((byte)40, (byte)40, (byte)44, (byte)255);
    static readonly Color JacketColor = new((byte)107, (byte)84, (byte)58, (byte)255);
    static readonly Color SkinColor = new((byte)205, (byte)165, (byte)125, (byte)255);
    static readonly Color CapColor = new((byte)60, (byte)55, (byte)50, (byte)255);

    readonly RescuePlaneData data;
    readonly Func<bool> trigger;
    readonly Water water;
    readonly PolyPath approach;

    PlaneState state = PlaneState.NotYet;
    bool triggered;
    float readyTimer;
    float distance;           // how far along the approach path
    float speed;
    Vector3 position;
    float yaw, pitch;
    float time;
    float propeller;

    public RescuePlane(RescuePlaneData data, Func<bool> trigger, Water water)
    {
        this.data = data;
        this.trigger = trigger;
        this.water = water;
        approach = new PolyPath(data.ApproachPath.Select(LevelLoader.ToVector3).ToList());
    }

    public override void Update(float dt)
    {
        time += dt;
        propeller += dt * (state == PlaneState.Waiting ? 18f : GameSettings.PropellerSpeed);

        switch (state)
        {
            case PlaneState.NotYet:
                // Nothing happens until the trigger fires; only then does the delay count.
                if (!triggered && trigger())
                {
                    triggered = true;
                    StoryLog.Add("Rescue plane triggered");
                }
                if (triggered) readyTimer += dt;
                if (triggered && readyTimer >= data.Delay && approach.Length > 0f)
                {
                    state = PlaneState.Approaching;
                    FollowPath(1f);   // onto the path now, or it's drawn for a frame at the world's origin (on the player)
                    StoryLog.Add("Rescue plane flying in");
                }
                break;

            case PlaneState.Approaching:
            {
                // Fast in the air, slowing all the way down to a stop near the boat.
                float remaining = MathF.Max(0f, approach.Length - distance);
                speed = MathF.Max(GameSettings.PlaneMinSpeed, GameSettings.PlaneCruiseSpeed * MathF.Sqrt(remaining / approach.Length));
                distance = MathF.Min(approach.Length, distance + speed * dt);
                FollowPath(dt);
                if (distance >= approach.Length)
                {
                    state = PlaneState.Waiting;
                    speed = 0f;
                    StoryLog.Add("Rescue plane landed by the boat");
                }
                break;
            }

            case PlaneState.Waiting:
                FollowPath(dt);
                break;
        }
    }

    // ---------------------------------------------------------------- F3 menu (testing)

    public string DebugTitle => "Rescue plane";

    public string DebugStatus => state switch
    {
        PlaneState.NotYet when !triggered => "Waiting for the RPG boat to stop.",
        PlaneState.NotYet => $"Triggered: comes in {MathF.Max(0f, data.Delay - readyTimer):0.0}s.",
        PlaneState.Approaching => $"Flying in: {MathF.Max(0f, approach.Length - distance):0}m to go.",
        _ => "Landed, pilot waiting on the float.",
    };

    public IEnumerable<(string Label, Action Run)> DebugActions
    {
        get
        {
            if (state == PlaneState.NotYet && approach.Length > 0f) yield return ("Bring the plane now", () =>
            {
                StoryLog.Add("[test] Rescue plane called in");
                triggered = true;
                readyTimer = data.Delay;
            });
            if (state != PlaneState.Waiting && approach.Length > 0f) yield return ("Land the plane now", () =>
            {
                StoryLog.Add("[test] Rescue plane landed instantly");
                triggered = true;
                distance = approach.Length;
                state = PlaneState.Waiting;
                speed = 0f;
                FollowPath(1f);
            });
        }
    }

    void FollowPath(float dt)
    {
        Vector3 p = approach.At(distance, out Vector3 dir);

        // On (or near) the water: ride the waves instead of the path's height.
        bool onWater = p.Y < GameSettings.PlaneWaterSnapHeight;
        if (onWater) p.Y = water.HeightAt(p.X, p.Z);
        position = p;

        if (dir.X * dir.X + dir.Z * dir.Z > 1e-6f)
            yaw = MathUtil.LerpAngle(yaw, MathF.Atan2(dir.X, dir.Z), MathUtil.Damp(2.5f, dt));
        float targetPitch = onWater ? 0f : MathF.Atan2(dir.Y, MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z));
        pitch = MathUtil.Lerp(pitch, targetPitch, MathUtil.Damp(3f, dt));
    }

    // ---------------------------------------------------------------- drawing

    public override void Draw3D(float alpha)
    {
        if (state == PlaneState.NotYet) return;

        float bobRoll = state == PlaneState.Waiting ? MathF.Sin(time * 1.1f) * 2.5f : 0f;
        float bank = state == PlaneState.Approaching && position.Y > 8f ? MathF.Sin(time * 0.5f) * 4f : 0f;

        Rlgl.PushMatrix();
        Rlgl.Translatef(position.X, position.Y, position.Z);
        Rlgl.Rotatef(yaw * 180f / MathF.PI, 0f, 1f, 0f);
        Rlgl.Rotatef(-pitch * 180f / MathF.PI, 1f, 0f, 0f);
        Rlgl.Rotatef(bobRoll + bank, 0f, 0f, 1f);

        // Floats and struts
        foreach (float x in new[] { -1.4f, 1.4f })
        {
            DrawCube(new Vector3(x, 0.25f, 0.2f), 0.45f, 0.5f, 6f, BodyColor);
            DrawCube(new Vector3(x, 0.25f, 3.3f), 0.3f, 0.35f, 0.4f, BodyColor);
            DrawCube(new Vector3(x, 0.47f, 0.2f), 0.47f, 0.06f, 6.02f, TrimColor);
            DrawCube(new Vector3(x * 0.6f, 0.85f, 1.3f), 0.08f, 0.9f, 0.08f, DarkColor);
            DrawCube(new Vector3(x * 0.6f, 0.85f, -0.8f), 0.08f, 0.9f, 0.08f, DarkColor);
        }

        // Fuselage, stripe, windows
        DrawCube(new Vector3(0f, 1.8f, 0.2f), 1.3f, 1.4f, 6.5f, BodyColor);
        DrawCube(new Vector3(0f, 1.55f, 0.2f), 1.32f, 0.18f, 6.52f, TrimColor);
        DrawCube(new Vector3(0f, 2.15f, 2.2f), 1.34f, 0.45f, 1.3f, GlassColor);
        DrawCube(new Vector3(0f, 2.2f, 2.95f), 1.1f, 0.4f, 0.1f, GlassColor);
        DrawCube(new Vector3(0.66f, 1.85f, 0.6f), 0.04f, 1.0f, 0.9f, DarkColor); // door

        // Nose, spinner and spinning propeller
        DrawCylinderEx(new Vector3(0f, 1.8f, 3.45f), new Vector3(0f, 1.8f, 3.95f), 0.66f, 0.5f, 12, TrimColor);
        DrawSphere(new Vector3(0f, 1.8f, 4.0f), 0.16f, DarkColor);
        Rlgl.PushMatrix();
        Rlgl.Translatef(0f, 1.8f, 4.05f);
        Rlgl.Rotatef(propeller * 180f / MathF.PI, 0f, 0f, 1f);
        DrawCube(Vector3.Zero, 0.16f, 2.6f, 0.05f, DarkColor);
        Rlgl.PopMatrix();

        // High wing with red tips
        DrawCube(new Vector3(0f, 2.6f, 0.9f), 13f, 0.18f, 1.8f, BodyColor);
        DrawCube(new Vector3(-6.2f, 2.6f, 0.9f), 0.6f, 0.2f, 1.82f, TrimColor);
        DrawCube(new Vector3(6.2f, 2.6f, 0.9f), 0.6f, 0.2f, 1.82f, TrimColor);

        // Tail boom and tail
        DrawCube(new Vector3(0f, 2.0f, -4.1f), 0.7f, 0.8f, 2.2f, BodyColor);
        DrawCube(new Vector3(0f, 2.9f, -4.9f), 0.12f, 1.4f, 1.1f, TrimColor);
        DrawCube(new Vector3(0f, 2.15f, -4.9f), 3.6f, 0.1f, 0.9f, BodyColor);

        if (state == PlaneState.Waiting) DrawPilotOnFloat();

        Rlgl.PopMatrix();
    }

    /// <summary>The pilot, standing on the float nearest your boat and waving you over.</summary>
    void DrawPilotOnFloat()
    {
        Vector3 feet = new(1.4f, 0.5f, 1.2f);
        DrawCapsule(feet + new Vector3(0f, 0.3f, 0f), feet + new Vector3(0f, 1.3f, 0f), 0.3f, 10, 5, JacketColor);
        DrawSphere(feet + new Vector3(0f, 1.6f, 0f), 0.19f, SkinColor);
        DrawCylinder(feet + new Vector3(0f, 1.68f, 0f), 0.2f, 0.21f, 0.12f, 10, CapColor);
        DrawCube(feet + new Vector3(0.12f, 1.69f, 0f), 0.18f, 0.03f, 0.3f, CapColor); // cap brim, facing the boat

        // Waving arm
        float swing = MathF.Sin(time * 6f) * 0.35f;
        Vector3 shoulder = feet + new Vector3(0f, 1.3f, 0.3f);
        Vector3 hand = shoulder + new Vector3(0.15f + swing * 0.3f, 0.6f, swing);
        DrawCapsule(shoulder, hand, 0.07f, 6, 3, JacketColor);
        DrawSphere(hand, 0.08f, SkinColor);
    }

    /// <summary>A path through points, measured by distance along it.</summary>
    sealed class PolyPath
    {
        readonly List<Vector3> points;
        readonly float[] cumulative;
        public float Length { get; }

        public PolyPath(List<Vector3> points)
        {
            this.points = points;
            cumulative = new float[Math.Max(points.Count, 1)];
            for (int i = 1; i < points.Count; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            Length = points.Count > 1 ? cumulative[^1] : 0f;
        }

        public Vector3 At(float s, out Vector3 direction)
        {
            direction = Vector3.UnitZ;
            if (points.Count == 0) return Vector3.Zero;
            if (points.Count == 1) return points[0];

            s = Math.Clamp(s, 0f, Length);
            int i = 0;
            while (i < points.Count - 2 && cumulative[i + 1] < s) i++;
            float segment = cumulative[i + 1] - cumulative[i];
            float t = segment > 1e-5f ? (s - cumulative[i]) / segment : 0f;
            Vector3 d = points[i + 1] - points[i];
            if (d.LengthSquared() > 1e-8f) direction = Vector3.Normalize(d);
            return Vector3.Lerp(points[i], points[i + 1], t);
        }
    }
}
