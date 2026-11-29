using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

public enum EnemyState
{
    OnBoat,     // riding an enemy boat, shooting at you
    Jumping,    // diving off their boat
    Swimming,   // heading for your hull
    Climbing,   // climbing up the hull and over the railing
    OnDeck,     // aboard your boat, chasing you
    Dead,
}

/// <summary>
/// An enemy crew member. Rides an EnemyBoat and shoots at the player; when told to board,
/// dives in, swims to the player's hull, climbs up and attacks hand-to-hand.
/// Its collider is non-solid: bullets hit it, but it never shoves bodies around.
/// </summary>
public sealed class Enemy : Entity, IDamageable
{
    static float R => GameSettings.EnemyRadius;
    static float H => GameSettings.EnemyHeight;
    static readonly Color SkinColor = new((byte)200, (byte)160, (byte)120, (byte)255);
    static readonly Color TracerColor = new((byte)255, (byte)150, (byte)90, (byte)255);

    readonly EnemyDefinition def;
    readonly PhysicsWorld world;
    readonly Player player;
    readonly Water? water;
    readonly bool guard;       // placed in the level: stands its ground and shoots (no boat, no boarding)
    readonly ShotEffects effects;
    readonly Aabb boardTarget;     // the hull they swim to and climb
    readonly Collider collider;
    readonly Color outfit, accent;

    public Vector3 Position;       // feet
    public EnemyState State
    {
        get => state;
        private set
        {
            if (value != state) EventLog.Add(Name, "state", FormattableString.Invariant($"{state} -> {value} at {Position.X:0.0} {Position.Y:0.0} {Position.Z:0.0}"));
            state = value;
        }
    }
    EnemyState state = EnemyState.OnBoat;
    public bool IsDefeated => State == EnemyState.Dead;
    public Action? OnKilled;

    float health;
    float stateTimer;
    float fireTimer;
    float windup;                  // seconds left of the glint before the next shot (0: not about to fire)
    float meleeTimer;
    float hitFlash;
    float facingYaw;
    Vector3 velocity;
    Vector3 moveFrom, moveTo;      // for the scripted dive and climb
    Vector3 swimTarget;
    Vector3 hullNormal;
    bool diedInWater;

    public Enemy(EnemyDefinition def, PhysicsWorld world, Player player, Water? water, ShotEffects effects,
                 Aabb boardTarget, Vector3 feet, bool guard = false)
    {
        this.guard = guard;
        this.def = def;
        this.world = world;
        this.player = player;
        this.water = water;
        this.effects = effects;
        this.boardTarget = boardTarget;
        Position = feet;
        health = def.Health;
        outfit = MathUtil.ParseHexColor(def.OutfitColor, Color.DarkGreen);
        accent = MathUtil.ParseHexColor(def.AccentColor, Color.Maroon);
        fireTimer = RandomRange(def.FireIntervalMin, def.FireIntervalMax) + 1.5f; // a beat before the first shot

        collider = world.Add(new Collider
        {
            Bounds = Aabb.FromFeet(feet, R, H),
            Solid = false,
            BlocksCamera = false,
            Owner = this,
            Tag = "enemy",
        });
    }

    static float RandomRange(float min, float max) => min + Clock.Random.NextSingle() * (max - min);

    Vector3 Facing => new(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));

    /// <summary>Called by the boat every frame while this enemy is riding it.</summary>
    public void SetBoatPosition(Vector3 feet)
    {
        if (State == EnemyState.OnBoat) Position = feet;
    }

    /// <summary>Time's up: dive in and swim for the player's boat.</summary>
    public void StartBoarding()
    {
        if (State != EnemyState.OnBoat) return;
        PickSwimTarget();

        Vector3 toTarget = swimTarget - Position;
        toTarget.Y = 0f;
        Vector3 dir = toTarget.LengthSquared() > 1e-4f ? Vector3.Normalize(toTarget) : Vector3.UnitZ;

        moveFrom = Position;
        moveTo = Position + dir * 2.5f;
        moveTo.Y = (water?.Level ?? Position.Y) - GameSettings.EnemySwimDepth;
        facingYaw = MathF.Atan2(dir.X, dir.Z);
        SetState(EnemyState.Jumping);
    }

    void SetState(EnemyState state)
    {
        State = state;
        stateTimer = 0f;
    }

    /// <summary>Closest spot on the hull's side to swim to, just outside it.</summary>
    void PickSwimTarget()
    {
        Vector3 closest = new(
            Math.Clamp(Position.X, boardTarget.Min.X + 0.5f, boardTarget.Max.X - 0.5f),
            0f,
            Math.Clamp(Position.Z, boardTarget.Min.Z + 0.5f, boardTarget.Max.Z - 0.5f));

        hullNormal = boardTarget.SideFaceNormal(Position);
        if (hullNormal == Vector3.Zero) hullNormal = Vector3.UnitX;

        // Snap onto the face we're outside of, then step out a little into the water.
        if (hullNormal.X > 0) closest.X = boardTarget.Max.X;
        else if (hullNormal.X < 0) closest.X = boardTarget.Min.X;
        else if (hullNormal.Z > 0) closest.Z = boardTarget.Max.Z;
        else closest.Z = boardTarget.Min.Z;

        swimTarget = closest + hullNormal * (R + 0.15f);
    }

    /// <summary>Take this enemy out of the scene immediately (no death, no kill counted).</summary>
    public void Remove()
    {
        world.Remove(collider);
        Destroy();
    }

    public void TakeDamage(float amount, Vector3 hitPoint)
    {
        if (State == EnemyState.Dead) return;
        health -= amount;
        bool kill = health <= 0f;
        EventLog.Add(Name, kill ? "killed" : "hurt", FormattableString.Invariant($"{amount:0.#} damage, health {MathF.Max(0f, health):0}"));

        // Juice: flash, knockback and a squash, sized to the hit (Juice adds hit-stop and shake).
        float size = Juice.EnemyHit(amount, kill);
        hitFlash = 0.05f + 0.05f * size;
        squash = 0.25f * size;
        Vector3 away = Position - player.Position;
        away.Y = 0f;
        if (away.LengthSquared() > 1e-4f)
        {
            away = Vector3.Normalize(away);
            knockback = away * GameSettings.KnockbackSpeed * (0.5f + size);
        }
        if (kill)
        {
            effects.Burst(Position + new Vector3(0f, 1.0f, 0f), away, GameSettings.KillBurstSparks, new Color((byte)255, (byte)90, (byte)70, (byte)255));
            Die();
        }
    }

    float squash;
    Vector3 knockback;

    void Die()
    {
        diedInWater = !guard && water != null && State is EnemyState.OnBoat or EnemyState.Jumping or EnemyState.Swimming;
        SetState(EnemyState.Dead);
        world.Remove(collider);
        OnKilled?.Invoke();
    }

    // ---------------------------------------------------------------- per frame

    public override void Update(float dt)
    {
        stateTimer += dt;
        hitFlash -= dt;
        squash = MathF.Max(0f, squash - dt * 2.5f);

        switch (State)
        {
            case EnemyState.OnBoat:
                FaceTowards(player.Center);
                TryShoot(dt);
                break;

            case EnemyState.Jumping:
            {
                float t = Math.Clamp(stateTimer / GameSettings.EnemyJumpTime, 0f, 1f);
                Position = Vector3.Lerp(moveFrom, moveTo, t) + new Vector3(0f, 4f * t * (1f - t) * 1.2f, 0f);
                if (t >= 1f) SetState(EnemyState.Swimming);
                break;
            }

            case EnemyState.Swimming:
            {
                Vector3 to = swimTarget - Position;
                to.Y = 0f;
                float dist = to.Length();
                if (dist < 0.25f)
                {
                    BeginClimb();
                    break;
                }
                Vector3 dir = to / dist;
                facingYaw = MathF.Atan2(dir.X, dir.Z);
                Position += dir * MathF.Min(def.SwimSpeed * dt, dist);
                if (water != null) Position.Y = water.HeightAt(Position.X, Position.Z) - GameSettings.EnemySwimDepth;
                break;
            }

            case EnemyState.Climbing:
            {
                float t = Math.Clamp(stateTimer / GameSettings.EnemyClimbTime, 0f, 1f);
                float up = MathUtil.SmoothStep(t / 0.65f);
                float across = MathUtil.SmoothStep((t - 0.5f) / 0.5f);
                // Rise above the railing first, then swing over and drop onto the deck.
                const float overRail = 1.2f;
                Position = new Vector3(
                    MathUtil.Lerp(moveFrom.X, moveTo.X, across),
                    MathUtil.Lerp(moveFrom.Y, moveTo.Y + overRail, up) - overRail * across,
                    MathUtil.Lerp(moveFrom.Z, moveTo.Z, across));
                if (t >= 1f)
                {
                    velocity = Vector3.Zero;
                    SetState(EnemyState.OnDeck);
                }
                break;
            }

            case EnemyState.OnDeck:
                FaceTowards(player.Center);
                TryMelee(dt);
                break;

            case EnemyState.Dead:
                if (diedInWater) Position.Y -= dt * 0.8f; // sink
                if (stateTimer > GameSettings.EnemyCorpseTime) Destroy();
                break;
        }

        if (State != EnemyState.Dead)
            collider.Bounds = Aabb.FromFeet(Position, R, H);
    }

    void FaceTowards(Vector3 point)
    {
        Vector3 d = point - Position;
        if (d.X * d.X + d.Z * d.Z > 1e-4f) facingYaw = MathF.Atan2(d.X, d.Z);
    }

    void BeginClimb()
    {
        // Land a little inside the hull edge (past the railing), on whatever surface is there.
        Vector3 inside = swimTarget - hullNormal * (R + 0.15f + 1.2f);
        float deckY = boardTarget.Max.Y;
        Vector3 probe = new(inside.X, boardTarget.Max.Y + 10f, inside.Z);
        if (world.Raycast(probe, -Vector3.UnitY, 20f, out float d, out _, static c => c.Solid))
            deckY = probe.Y - d;

        moveFrom = Position;
        moveTo = new Vector3(inside.X, deckY + PhysicsWorld.Skin, inside.Z);
        SetState(EnemyState.Climbing);
    }

    // ---------------------------------------------------------------- combat

    /// <summary>About to fire: the muzzle is glinting (for the self-test and scenarios).</summary>
    public bool WindingUp => windup > 0f && State == EnemyState.OnBoat;

    /// <summary>
    /// Every shot is telegraphed (Inbound Shovel: "everything dangerous needs a wind-up"): when the timer runs out
    /// the muzzle glints for EnemyShotWindup, then the shot goes. The wind-up comes out of the gap between shots,
    /// so they fire just as often as before.
    /// </summary>
    void TryShoot(float dt)
    {
        fireTimer -= dt;
        if (windup > 0f)
        {
            windup -= dt;
            if (windup <= 0f) Fire();
            return;
        }
        if (fireTimer > 0f) return;
        fireTimer = RandomRange(def.FireIntervalMin, def.FireIntervalMax);
        if (player.IsDead || Vector3.Distance(Position, player.Center) > def.ShotRange) return;
        windup = GameSettings.EnemyShotWindup;
        EventLog.Add(Name, "aim", "winding up a shot");
        if (windup <= 0f) Fire();   // EnemyShotWindup 0: fire at once, as before
    }

    void Fire()
    {
        if (player.IsDead) return;

        Vector3 right = Vector3.Cross(Facing, Vector3.UnitY);
        Vector3 muzzle = Position + new Vector3(0f, 1.35f, 0f) + Facing * 0.6f + right * 0.2f;
        Vector3 target = player.Center + new Vector3(0f, 0.3f, 0f);
        Vector3 toTarget = target - muzzle;
        float dist = toTarget.Length();
        if (dist > def.ShotRange || dist < 0.01f) return;
        Vector3 dir = toTarget / dist;

        // Cover works: solid level geometry between us blocks the shot.
        bool covered = world.Raycast(muzzle, dir, dist, out float blocked, out _, static c => c.Solid);
        DebugDraw.Ray(muzzle, dir, dist, covered, blocked, 0.4f);
        if (covered)
        {
            EventLog.Add(Name, "shot", "blocked by cover");
            effects.Shot(muzzle, muzzle + dir * blocked, TracerColor, true, -dir, false);
            return;
        }

        bool hits = Clock.Random.NextSingle() < def.HitChance;
        EventLog.Add(Name, "shot", hits ? "hit the player" : "missed");
        if (hits)
        {
            player.TakeDamage(def.ShotDamage);
            effects.Shot(muzzle, target, TracerColor, false, -dir, false);
        }
        else
        {
            // Near miss: the round zips past you.
            Vector3 side = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
            float offset = (Clock.Random.NextSingle() < 0.5f ? -1f : 1f) * RandomRange(0.6f, 1.6f);
            Vector3 miss = target + side * offset + Vector3.UnitY * RandomRange(-0.4f, 0.8f) + dir * 4f;
            effects.Shot(muzzle, miss, TracerColor, false, -dir, false);
        }
    }

    void TryMelee(float dt)
    {
        meleeTimer -= dt;
        if (player.IsDead) return;

        Vector3 d = player.Position - Position;
        float flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        if (flat <= def.MeleeRange - GameSettings.PlayerHurtboxShrink && MathF.Abs(d.Y) < 1.5f && meleeTimer <= 0f)
        {
            player.TakeDamage(def.MeleeDamage);
            meleeTimer = def.MeleeInterval;
        }
    }

    // ---------------------------------------------------------------- physics (only while on deck)

    public override void FixedUpdate(float dt)
    {
        if (State != EnemyState.OnDeck) return;

        Vector3 to = player.Position - Position;
        to.Y = 0f;
        float dist = to.Length();
        Vector3 wish = dist > def.MeleeRange * 0.8f && !player.IsDead ? to / dist * def.RunSpeed : Vector3.Zero;

        // Look before walking (Inbound Shovel: raycasts so enemies don't walk off ledges):
        // no ground just ahead of the feet means stop, rather than stroll off the deck.
        if (wish.LengthSquared() > 0f)
        {
            Vector3 ahead = Position + Vector3.Normalize(wish) * (R + 0.35f) + new Vector3(0f, 0.4f, 0f);
            if (!world.Raycast(ahead, -Vector3.UnitY, 1.4f, out _, out _, static c => c.Solid)) wish = Vector3.Zero;
        }
        velocity.X = wish.X + knockback.X;
        velocity.Z = wish.Z + knockback.Z;
        knockback *= MathF.Exp(-8f * dt);
        velocity.Y = MathF.Max(velocity.Y + GameSettings.Gravity * dt, GameSettings.MaxFallSpeed);

        MoveResult hit = world.MoveBody(ref Position, velocity * dt, R, H);
        if (hit.Grounded) velocity.Y = GameSettings.GroundStickVelocity;

        // Knocked or fell overboard: swim back and climb up again.
        if (water != null && Position.Y < water.Level - 0.5f)
        {
            Position.Y = water.HeightAt(Position.X, Position.Z) - GameSettings.EnemySwimDepth;
            PickSwimTarget();
            SetState(EnemyState.Swimming);
        }
    }

    // ---------------------------------------------------------------- drawing

    public override void Draw3D(float alpha)
    {
        // Same body as the player, in crew clothes. A hit flashes them white and squashes them.
        var c = new CharacterInput
        {
            Feet = Position,
            Facing = Facing,
            Velocity = State == EnemyState.OnDeck ? velocity : Vector3.Zero,
            WalkSpeed = 2.5f,
            RunSpeed = 6f,
            Squash = squash,
            Motion = State switch
            {
                EnemyState.Dead => CharacterMotion.Dead,
                EnemyState.Jumping => CharacterMotion.Air,
                EnemyState.Swimming => CharacterMotion.Swim,
                EnemyState.Climbing => CharacterMotion.WallClimb,
                _ => CharacterMotion.Stand,
            },
        };

        bool armed = State is EnemyState.OnBoat or EnemyState.OnDeck;
        Vector3 right = Vector3.Cross(Facing, Vector3.UnitY);
        Vector3 grip = Position + new Vector3(0f, 1.3f, 0f) + right * 0.2f;
        if (armed)
        {
            c.RightHand = grip + Facing * 0.08f;
            c.LeftHand = grip + Facing * 0.42f - right * 0.04f;
        }

        rig.Animate(c, Clock.Delta * Juice.TimeScale);
        rig.Draw(hitFlash > 0f ? CharacterLook.Flash : look);
        if (armed) DrawCylinderEx(grip, grip + Facing * 0.65f, 0.045f, 0.035f, 6, Color.DarkGray);
        if (WindingUp) DrawWindup(grip + Facing * 0.7f);
    }

    /// <summary>The tell: a hot glint at the muzzle that swells and pulses until the shot, sized up with distance
    /// so it still reads from a boat far out.</summary>
    void DrawWindup(Vector3 muzzle)
    {
        float t = 1f - windup / GameSettings.EnemyShotWindup;   // 0 just started .. 1 firing
        float far = Scene != null ? MathF.Max(1f, Vector3.Distance(Scene.Camera.Position, muzzle) / 12f) : 1f;
        float pulse = 0.75f + 0.25f * MathF.Sin(t * 30f);
        float r = (0.05f + 0.07f * t) * pulse * far;
        BeginBlendMode(BlendMode.Additive);
        DrawSphere(muzzle, r * 1.8f, new Color((byte)255, (byte)90, (byte)40, (byte)(70 + 90 * t)));
        DrawSphere(muzzle, r, new Color((byte)255, (byte)220, (byte)150, (byte)255));
        EndBlendMode();
    }

    readonly CharacterRig rig = new(H);
    CharacterLook? lookCache;
    CharacterLook look => lookCache ??= CharacterLook.Crew(outfit, accent);
}
