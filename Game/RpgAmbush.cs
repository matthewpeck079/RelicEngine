using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Scripted story moment: once the trigger fires, one more boat arrives carrying a man with an RPG.
/// He takes aim and fires at the player's boat; the instant the rocket hits, the game cuts to the
/// cutscene (for now a loading screen) and then loads the next level.
/// He's part of the script, so he can't be shot down first.
/// </summary>
public sealed class RpgAmbush : Entity, IStoryDebug
{
    enum AmbushState { NotYet, Approaching, Aiming, RocketInFlight, Done }

    struct Puff
    {
        public Vector3 Position;
        public float Age;
    }

    static readonly Color OutfitColor = new((byte)52, (byte)50, (byte)46, (byte)255);
    static readonly Color SkinColor = new((byte)190, (byte)150, (byte)110, (byte)255);
    static readonly Color LauncherColor = new((byte)72, (byte)84, (byte)52, (byte)255);
    static readonly Color WarheadColor = new((byte)95, (byte)100, (byte)70, (byte)255);

    readonly RpgAmbushData data;
    readonly Func<bool> trigger;
    readonly Water water;
    readonly PhysicsWorld world;
    readonly Player player;
    readonly List<Puff> smoke = new();

    AmbushState state = AmbushState.NotYet;
    EnemyBoat? boat;
    bool triggered;
    float readyTimer;
    float timer;
    float smokeTimer;
    float facingYaw;
    Vector3 rocket;
    Vector3 rocketVelocity;

    /// <summary>True once the RPG boat has stopped (other story beats can key off this).</summary>
    public bool HasArrived => boat != null && boat.HasArrived;

    public RpgAmbush(RpgAmbushData data, Func<bool> trigger, Water water, PhysicsWorld world, Player player)
    {
        this.data = data;
        this.trigger = trigger;
        this.water = water;
        this.world = world;
        this.player = player;
    }

    /// <summary>Debug: bring the RPG boat in right away, skipping the trigger and delay.</summary>
    public void StartNow()
    {
        if (state != AmbushState.NotYet) return;
        if (!triggered) StoryLog.Add("[test] RPG boat called in");
        triggered = true;
        readyTimer = data.Delay;
    }

    // ---------------------------------------------------------------- F3 menu (testing)

    public string DebugTitle => "RPG boat";

    public string DebugStatus => (state switch
    {
        AmbushState.NotYet when !triggered => "Waiting for the boat fight to end.",
        AmbushState.NotYet => $"Triggered: comes in {MathF.Max(0f, data.Delay - readyTimer):0.0}s.",
        AmbushState.Approaching => "Sailing in.",
        AmbushState.Aiming => $"Stopped and aiming: fires in {MathF.Max(0f, data.FireDelay - timer):0.0}s.",
        AmbushState.RocketInFlight => "Rocket in the air.",
        _ => "Done: cut to the cutscene.",
    }) + $"\nNext: \"{data.LoadingText}\" screen, then {data.NextLevel}.";

    public IEnumerable<(string Label, Action Run)> DebugActions
    {
        get
        {
            if (state == AmbushState.NotYet) yield return ("Bring the RPG boat now", StartNow);
            if (state is AmbushState.Approaching or AmbushState.Aiming) yield return ("Fire the rocket now", () =>
            {
                StoryLog.Add("[test] Rocket fired early");
                Fire();
            });
            if (state != AmbushState.Done) yield return ("Rocket hits now (go to the cutscene)", () =>
            {
                StoryLog.Add("[test] Rocket hit forced");
                CutToCutscene();
            });
        }
    }

    Vector3 Facing => new(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));
    Vector3 GunnerFeet => boat?.DeckPoint(new Vector3(0f, 0f, 1.2f)) ?? Vector3.Zero;

    Vector3 LauncherFront()
    {
        Vector3 right = Vector3.Cross(Facing, Vector3.UnitY);
        return GunnerFeet + new Vector3(0f, 1.55f, 0f) + right * 0.18f + Facing * 0.75f;
    }

    public override void Update(float dt)
    {
        timer += dt;

        switch (state)
        {
            case AmbushState.NotYet:
                // Nothing happens until the trigger fires; only then does the delay count.
                if (!triggered && trigger())
                {
                    triggered = true;
                    StoryLog.Add($"RPG boat triggered (comes in {data.Delay:0.#}s)");
                }
                if (triggered) readyTimer += dt;
                if (triggered && readyTimer >= data.Delay && Scene != null)
                {
                    Vector3 from = new(data.From.ElementAtOrDefault(0), water.Level, data.From.ElementAtOrDefault(1));
                    Vector3 to = new(data.To.ElementAtOrDefault(0), water.Level, data.To.ElementAtOrDefault(1));
                    boat = Scene.Add(new EnemyBoat(water, world, from, to, float.MaxValue, holdPosition: true));
                    state = AmbushState.Approaching;
                    StoryLog.Add("RPG boat coming");
                    timer = 0f;
                }
                break;

            case AmbushState.Approaching:
                AimAtPlayer();
                if (HasArrived)
                {
                    state = AmbushState.Aiming;
                    timer = 0f;
                    StoryLog.Add("RPG boat stopped, gunner aiming");
                }
                break;

            case AmbushState.Aiming:
                AimAtPlayer();
                if (timer >= data.FireDelay) Fire();
                break;

            case AmbushState.RocketInFlight:
                UpdateRocket(dt);
                break;
        }

        // Smoke trail drifts up and fades.
        for (int i = smoke.Count - 1; i >= 0; i--)
        {
            var p = smoke[i];
            p.Age += dt;
            p.Position.Y += dt * 0.4f;
            if (p.Age > 1.6f) smoke.RemoveAt(i);
            else smoke[i] = p;
        }
    }

    void AimAtPlayer()
    {
        Vector3 d = player.Position - GunnerFeet;
        if (d.X * d.X + d.Z * d.Z > 1e-4f) facingYaw = MathF.Atan2(d.X, d.Z);
    }

    void Fire()
    {
        rocket = LauncherFront();
        Vector3 target = player.Center;
        Vector3 dir = target - rocket;
        rocketVelocity = dir.LengthSquared() > 1e-6f ? Vector3.Normalize(dir) * GameSettings.RocketSpeed : Vector3.UnitZ;
        state = AmbushState.RocketInFlight;
        timer = 0f;
        StoryLog.Add("Rocket fired");
        Juice.Boom(0.35f);
    }

    void UpdateRocket(float dt)
    {
        Vector3 step = rocketVelocity * dt;
        float stepLength = step.Length();
        Vector3 dir = step / MathF.Max(stepLength, 1e-6f);

        // Hits whatever solid thing is in the way, or reaches the player.
        bool hit = world.Raycast(rocket, dir, stepLength, out _, out _, static c => c.Solid)
                   || Vector3.Distance(rocket + step, player.Center) < 0.8f
                   || timer > 6f;
        rocket += step;

        smokeTimer -= dt;
        if (smokeTimer <= 0f)
        {
            smoke.Add(new Puff { Position = rocket - dir * 0.4f });
            smokeTimer = 0.025f;
        }

        if (hit) CutToCutscene();
    }

    /// <summary>The moment the rocket hits: straight to the cutscene, then the next level.</summary>
    void CutToCutscene()
    {
        state = AmbushState.Done;
        StoryLog.Add($"Rocket hit: cutscene, then {data.NextLevel}");
        string next = data.NextLevel;
        string text = data.LoadingText;
        EngineApp.Instance?.ChangeScene(() => new LoadingScene(next, text));
    }

    public override void Draw3D(float alpha)
    {
        if (boat != null) DrawGunner();

        if (state == AmbushState.RocketInFlight)
        {
            Vector3 dir = Vector3.Normalize(rocketVelocity);
            DrawCylinderEx(rocket - dir * 0.35f, rocket + dir * 0.2f, 0.06f, 0.06f, 8, WarheadColor);
            DrawCylinderEx(rocket + dir * 0.2f, rocket + dir * 0.45f, 0.09f, 0.01f, 8, WarheadColor);

            BeginBlendMode(BlendMode.Additive);
            DrawSphere(rocket - dir * 0.45f, 0.16f, new Color((byte)255, (byte)170, (byte)60, (byte)220));
            DrawSphere(rocket - dir * 0.45f, 0.3f, new Color((byte)255, (byte)120, (byte)30, (byte)70));
            EndBlendMode();
        }

        foreach (var p in smoke)
        {
            float k = p.Age / 1.6f;
            byte a = (byte)(150 * (1f - k));
            DrawSphereEx(p.Position, 0.12f + k * 0.5f, 4, 6, new Color((byte)170, (byte)170, (byte)165, a));
        }
    }

    void DrawGunner()
    {
        Vector3 feet = GunnerFeet;
        Vector3 right = Vector3.Cross(Facing, Vector3.UnitY);

        DrawCapsule(feet + new Vector3(0f, 0.35f, 0f), feet + new Vector3(0f, 1.32f, 0f), 0.33f, 10, 5, OutfitColor);
        DrawSphere(feet + new Vector3(0f, 1.6f, 0f), 0.2f, SkinColor);

        // Launcher on the right shoulder, pointing at you.
        Vector3 front = LauncherFront();
        Vector3 back = front - Facing * 1.3f;
        DrawCylinderEx(back, front, 0.085f, 0.085f, 8, LauncherColor);
        if (state is AmbushState.Approaching or AmbushState.Aiming)
            DrawCylinderEx(front, front + Facing * 0.4f, 0.12f, 0.02f, 8, WarheadColor);
        DrawCapsule(feet + new Vector3(0f, 1.25f, 0f) + right * 0.3f, front - Facing * 0.3f, 0.07f, 6, 3, OutfitColor);
    }
}
