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
    float aimUp, aimHold;          // the rifle: 0 carried low across the body .. 1 shouldered and aimed; seconds it stays up after a shot
    float meleeTimer;
    float hitFlash;
    float facingYaw;
    Vector3 velocity;
    Vector3 moveFrom, moveTo;      // for the scripted dive and climb
    Vector3 swimTarget;
    Vector3 hullNormal;
    bool diedInWater;

    readonly PhysicsProps? physics;   // where a ragdoll goes when it dies (null: the old canned fall)
    Ragdoll? ragdoll;
    Vector3 lastHitPoint, lastHitDir;
    float flinch;                     // > 0: alive and reacting to a hit as physics (hips held)
    float blendBack;                  // > 0: after a flinch, easing from the physics back into the animation
    float dyingTime;                  // since death, while the body still has tone
    RigPose brace;                    // a dying body's protective pose (arms out toward the fall)

    bool CanFlinch => State is EnemyState.OnBoat or EnemyState.OnDeck;

    // Staggering and being knocked down.
    Vector3 stagger;                  // the shove still to be caught (m/s, flat): the legs step it out
    bool down;                        // knocked down: the body is a ragdoll, lying, until it gets up
    float downTime;
    RigPose downPose;                 // what its weakening muscles reach for while down (arms out toward the fall)
    float getUp;                      // > 0: getting back up, blending from lyingPose to the animation
    RigPose lyingPose;

    /// <summary>Its feet can be moved by a shove: a guard standing its ground, or one walking a deck (not on a boat).</summary>
    bool CanStagger => (guard && State == EnemyState.OnBoat) || State == EnemyState.OnDeck;

    /// <summary>Down or getting up: it can't shoot or swing.</summary>
    public bool Busy => down || getUp > 0f;

    /// <summary>Knocked down and lying (for scenarios).</summary>
    public bool IsDown => down;

    public Enemy(EnemyDefinition def, PhysicsWorld world, Player player, Water? water, ShotEffects effects,
                 Aabb boardTarget, Vector3 feet, bool guard = false, PhysicsProps? physics = null)
    {
        this.physics = physics;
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
        ClearRagdoll();
        Destroy();
    }

    void ClearRagdoll()
    {
        if (ragdoll != null) physics?.RemoveRagdoll(ragdoll);
        ragdoll = null;
    }

    /// <summary>Its body as physics (null while it's alive, or with ragdolls off).</summary>
    public Ragdoll? Ragdoll => ragdoll;

    public void TakeDamage(float amount, Vector3 hitPoint)
    {
        if (State == EnemyState.Dead)
        {
            // Shooting a body knocks it (the ragdoll), but it's already dead.
            ragdoll?.Hit(hitPoint, ShotDirection(hitPoint) * GameSettings.RagdollShotImpulse * 0.5f);
            return;
        }
        lastHitPoint = hitPoint;
        lastHitDir = ShotDirection(hitPoint);
        health -= amount;
        if (health > 0f && physics != null && GameSettings.Ragdolls && CanFlinch)
        {
            if (down)
                ragdoll?.Hit(hitPoint, lastHitDir * GameSettings.RagdollHitImpulse);   // lying: it just takes the knock
            else if (getUp <= 0f)
            {
                // A hit that doesn't kill: the body reacts as physics where it was struck, then recovers...
                ragdoll ??= physics.AddRagdoll(simRig.Pose, simRig.Scale, velocity);
                ragdoll.Hit(hitPoint, lastHitDir * GameSettings.RagdollHitImpulse);
                flinch = GameSettings.RagdollFlinchTime;
                blendBack = 0f;
                // ...and is shoved: the legs step to catch it. Shoves add up; one too many and it goes down.
                if (CanStagger)
                {
                    Vector3 push = new(lastHitDir.X, 0f, lastHitDir.Z);
                    if (push.LengthSquared() > 1e-4f) stagger += Vector3.Normalize(push) * GameSettings.StaggerPerHit * (amount / 20f);
                    if (stagger.Length() > GameSettings.StaggerFallSpeed) KnockDown("the shots");
                }
            }
        }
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

    /// <summary>Which way a shot that hit here was travelling (from the player's chest).</summary>
    Vector3 ShotDirection(Vector3 hitPoint)
    {
        Vector3 d = hitPoint - player.Center;
        return d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Facing * -1f;
    }

    void Die()
    {
        diedInWater = !guard && water != null && State is EnemyState.OnBoat or EnemyState.Jumping or EnemyState.Swimming;
        SetState(EnemyState.Dead);
        world.Remove(collider);
        // The body carries on as physics from exactly its pose, pushed by the killing shot where it hit.
        if (physics != null && GameSettings.Ragdolls && !diedInWater)
        {
            // Mid-flinch the body is already physics: let go of its hips and carry on from there.
            ragdoll ??= physics.AddRagdoll(simRig.Pose, simRig.Scale, velocity + knockback + stagger);
            ragdoll.Unpin();
            flinch = 0f; blendBack = 0f;
            ragdoll.Hit(lastHitPoint, lastHitDir * GameSettings.RagdollShotImpulse);
            // Still "conscious" for a moment: it tries to hold itself and throws its arms out toward the fall
            // (already lying: it just holds how it lies, then goes).
            dyingTime = 0f;
            brace = down ? ragdoll.Pose(1f) : Ragdoll.Brace(simRig.Pose, lastHitDir);
            ragdoll.Drive(brace, GameSettings.RagdollDeathTone);
            down = false; getUp = 0f; stagger = Vector3.Zero;
        }
        OnKilled?.Invoke();
    }

    /// <summary>
    /// Off its feet: the whole body goes over as a ragdoll with what's left of the shove, dazed (some muscle tone,
    /// arms out toward the fall, fading), and lies there until it's come to rest; then it gets up.
    /// </summary>
    void KnockDown(string why)
    {
        if (physics == null || down) return;
        ragdoll ??= physics.AddRagdoll(simRig.Pose, simRig.Scale, velocity);
        ragdoll.Unpin();
        foreach (var b in ragdoll.Bodies) b.Velocity += stagger;
        downPose = Ragdoll.Brace(simRig.Pose, stagger);
        ragdoll.Drive(downPose, GameSettings.StaggerDownTone);
        down = true; downTime = 0f;
        flinch = 0f; blendBack = 0f;
        stagger = Vector3.Zero;
        EventLog.Add(Name, "knocked down", why);
    }

    /// <summary>Lying: the feet follow the body; once it's rested long enough and there's room, it gets up.</summary>
    void UpdateDown(float dt)
    {
        if (ragdoll == null) { down = false; return; }
        downTime += dt;
        float k = 1f - downTime / MathF.Max(GameSettings.StaggerDownFade, 0.01f);
        if (k > 0f) ragdoll.Drive(downPose, GameSettings.StaggerDownTone * k * k);
        else ragdoll.Relax();

        Vector3 pel = ragdoll.Center;
        if (downTime < GameSettings.StaggerDownTime || ragdoll[Ragdoll.Part.Pelvis].Velocity.Length() > 0.6f) return;
        // Stand up where the hips are, on whatever is under them, if there's room for a standing body.
        if (!world.Raycast(pel + new Vector3(0f, 0.5f, 0f), -Vector3.UnitY, 3f, out float d, out _, static c => c.Solid)) return;
        Vector3 feet = new(pel.X, pel.Y + 0.5f - d + PhysicsWorld.Skin, pel.Z);
        if (!world.IsBoxFree(feet, R, H)) return;
        lyingPose = ragdoll.Pose(1f);
        Position = feet;
        velocity = Vector3.Zero;
        ClearRagdoll();
        down = false;
        getUp = GameSettings.StaggerGetUpTime;
        EventLog.Add(Name, "getting up", FormattableString.Invariant($"at {feet.X:0.0} {feet.Y:0.0} {feet.Z:0.0}"));
    }

    /// <summary>A guard's feet, shoved: they step it out (colliding with the world); shoved off an edge, it goes down.</summary>
    void MoveStagger(float dt)
    {
        if (stagger.LengthSquared() < 0.0025f) { stagger = Vector3.Zero; return; }
        Vector3 dir = Vector3.Normalize(stagger);
        Vector3 ahead = Position + dir * (R + 0.2f) + new Vector3(0f, 0.4f, 0f);
        if (!world.Raycast(ahead, -Vector3.UnitY, 1.4f, out _, out _, static c => c.Solid)) { KnockDown("pushed off an edge"); return; }
        velocity.X = stagger.X; velocity.Z = stagger.Z;
        velocity.Y = MathF.Max(velocity.Y + GameSettings.Gravity * dt, GameSettings.MaxFallSpeed);
        MoveResult hit = world.MoveBody(ref Position, velocity * dt, R, H);
        if (hit.Grounded) velocity.Y = GameSettings.GroundStickVelocity;
        if (hit.HitX) stagger.X = 0f;   // backed into something: it stops there
        if (hit.HitZ) stagger.Z = 0f;
        stagger *= MathF.Exp(-GameSettings.StaggerRecovery * dt);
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
                if (Busy) break;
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
                if (Busy) break;
                FaceTowards(player.Center);
                TryMelee(dt);
                break;

            case EnemyState.Dead:
                if (diedInWater) Position.Y -= dt * 0.8f; // sink
                if (ragdoll != null)
                {
                    // The muscle tone fades (squared: it holds a moment, then goes) until the body is limp.
                    dyingTime += dt;
                    float k = 1f - dyingTime / MathF.Max(GameSettings.RagdollDeathFade, 0.01f);
                    if (k > 0f) ragdoll.Drive(brace, GameSettings.RagdollDeathTone * k * k);
                    else ragdoll.Relax();
                }
                if (stateTimer > GameSettings.EnemyCorpseTime) { ClearRagdoll(); Destroy(); }
                break;
        }

        if (State != EnemyState.Dead)
        {
            if (down)
            {
                UpdateDown(dt);
                // Lying: what bullets can hit is a low box round the body.
                if (ragdoll != null) collider.Bounds = Aabb.FromCenter(ragdoll.Center, new Vector3(1.6f, 0.5f, 1.6f));
                else collider.Bounds = Aabb.FromFeet(Position, R, H);
                return;
            }
            collider.Bounds = Aabb.FromFeet(Position, R, H);
            // The body as the simulation sees it (drawing poses its own rig, between steps): a ragdoll starts from this.
            // The rifle comes up for the wind-up (a tell you can see), stays up a moment after the shot, then lowers.
            aimHold = MathF.Max(0f, aimHold - dt);
            aimUp = Math.Clamp(aimUp + (windup > 0f || aimHold > 0f ? dt : -dt) / 0.3f, 0f, 1f);
            if (physics != null) simRig.Animate(BodyInput(), dt);
            if (getUp > 0f) getUp = MathF.Max(0f, getUp - dt);
            else UpdateFlinch(dt);
        }
    }

    /// <summary>
    /// While a hit is being felt: the hips held where the animation has them, every joint's muscle pulling back toward
    /// the animated pose at full tone. Then the drawing blends from the physics back into the animation, and the
    /// body stops being physics.
    /// </summary>
    void UpdateFlinch(float dt)
    {
        if (ragdoll == null) return;
        var target = simRig.Pose;
        if (stagger.Length() > 0.6f) flinch = MathF.Max(flinch, 0.1f);   // still being shoved: the body keeps swaying
        if (flinch > 0f)
        {
            flinch -= dt;
            ragdoll.Pin(target.Pelvis);
            ragdoll.Drive(target, 1f, stiffness: 18f);
            if (flinch <= 0f) blendBack = GameSettings.RagdollFlinchBlend;
            return;
        }
        if (blendBack > 0f)
        {
            ragdoll.Pin(target.Pelvis);
            ragdoll.Drive(target, 1f, stiffness: 18f);
            blendBack -= dt;
            if (blendBack > 0f) return;
        }
        ClearRagdoll();   // back to animation only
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

        aimHold = 0.8f;   // keep the rifle up a moment after the shot
        var (aimedButt, aimed) = Rifle(1f);
        Vector3 muzzle = aimedButt + aimed * GunModels.RifleLength;   // the shot leaves the drawn muzzle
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
        if (down || getUp > 0f) return;
        if (guard && State == EnemyState.OnBoat) { MoveStagger(dt); return; }   // a guard only moves when shoved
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
        velocity.X = wish.X + knockback.X + stagger.X;
        velocity.Z = wish.Z + knockback.Z + stagger.Z;
        knockback *= MathF.Exp(-8f * dt);
        stagger *= MathF.Exp(-GameSettings.StaggerRecovery * dt);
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
        // GameSettings.FullSkeleton: Quaternius' mannequin in the crew's colour, playing motion capture as made
        // (Game/FullBody.cs); when physics has the body it follows the rig instead.
        FullBody? full = GameSettings.FullSkeleton ? body ??= FullBody.For("crew_full") : null;
        float yaw = MathF.Atan2(Facing.X, Facing.Z), dt = Clock.Delta * Juice.TimeScale;
        Color tint = hitFlash > 0f ? Color.White : look.Shirt;
        float rim = hitFlash > 0f ? 1.5f : GameSettings.CharacterRim;
        if (ragdoll != null && (State == EnemyState.Dead || down))
        {
            // Dead or knocked down: the body is physics now; draw exactly where its parts are.
            rig.SetPose(ragdoll.Pose(alpha));
            if (full != null) full.DrawPosed(rig, Position, yaw, tint, rim, dt);
            else rig.Draw(look);
            return;
        }
        // Same body as the player, in crew clothes. A hit flashes them white and squashes them.
        var c = BodyInput();
        bool armed = State is EnemyState.OnBoat or EnemyState.OnDeck;
        rig.Animate(c, Clock.Delta * Juice.TimeScale);
        if (getUp > 0f)
        {
            // Getting up: from how it lay into the standing pose (eased).
            float w = MathUtil.SmoothStep(getUp / MathF.Max(GameSettings.StaggerGetUpTime, 0.01f));
            rig.SetPose(RigPose.Lerp(rig.Pose, lyingPose, w));
        }
        else if (ragdoll != null)
        {
            // Flinching: the physics, then easing back to the animation.
            float w = blendBack > 0f ? blendBack / MathF.Max(GameSettings.RagdollFlinchBlend, 0.01f) : 1f;
            rig.SetPose(RigPose.Lerp(rig.Pose, ragdoll.Pose(alpha), w));
        }
        bool posed = getUp > 0f || ragdoll != null;
        if (full == null) rig.Draw(hitFlash > 0f ? CharacterLook.Flash : look);
        else if (posed) full.DrawPosed(rig, Position, yaw, tint, rim, dt);
        else
        {
            string? loop = State switch
            {
                EnemyState.OnBoat => "rifle_idle", EnemyState.Jumping => "jump",
                EnemyState.Swimming => "swim", EnemyState.Climbing => "climb", _ => null,   // on deck: walk / run by speed
            };
            full.DrawClip(Position, yaw, loop, FullBody.CrewGait, new Vector2(velocity.X, velocity.Z).Length(), dt, tint, rim,
                          Rifle(1f).Aim, armed ? MathUtil.SmoothStep(aimUp) : 0f);
        }
        // The gun goes where the drawn hand went (a flinching body takes it along); a clip's hands also aim it.
        var (butt, aim) = Rifle(aimUp);
        Vector3 hand = rig.RightHand;
        if (full != null && !posed && full.Fists() is var (rFist, lFist)) { hand = rFist; aim = Vector3.Normalize(lFist - rFist); }
        butt += hand - GunModels.RifleHands(butt, aim).Right;
        if (armed) GunModels.DrawRifle(butt, aim);
        if (WindingUp) DrawWindup(butt + aim * (GunModels.RifleLength + 0.05f));
    }

    /// <summary>Scenarios: how far an elbow sticks out sideways past its shoulder while holding the rifle (m; wings).</summary>
    internal float ElbowFlare => State is EnemyState.OnBoat or EnemyState.OnDeck ? rig.Pose.ElbowFlare : 0f;

    /// <summary>
    /// The rifle's butt and the way it points. Carried (up 0): low and slanted across the body, muzzle down to the left,
    /// so it reads from the front and the arms hang easy. Aimed (up 1): butt in the right shoulder, tipped at the player;
    /// shots leave its muzzle. (Always aimed, it pointed into the camera and only folded arms showed.)
    /// </summary>
    (Vector3 Butt, Vector3 Aim) Rifle(float up)
    {
        Vector3 right = Vector3.Cross(Facing, Vector3.UnitY);
        Vector3 aimedButt = Position + new Vector3(0f, 1.4f, 0f) + right * 0.1f + Facing * 0.06f;
        Vector3 to = player.Center + new Vector3(0f, 0.3f, 0f) - aimedButt;
        float pitch = Math.Clamp(MathF.Atan2(to.Y, MathF.Max(Vector3.Dot(to, Facing), 0.5f)), -0.6f, 0.6f);
        Vector3 aimed = Facing * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch);
        Vector3 carried = Vector3.Normalize(Facing * 0.7f - Vector3.UnitY * 0.35f - right * 0.55f);
        Vector3 carriedHand = Position + new Vector3(0f, 1.12f, 0f) + right * 0.12f + Facing * 0.2f;
        Vector3 carriedButt = carriedHand + Vector3.UnitY * 0.05f - carried * 0.2f;   // so the hand is on the grip
        float t = MathUtil.SmoothStep(up);
        return (Vector3.Lerp(carriedButt, aimedButt, t), Vector3.Normalize(Vector3.Lerp(carried, aimed, t)));
    }

    /// <summary>What the body should do now (the rig works out the pose from this).</summary>
    CharacterInput BodyInput()
    {
        var c = new CharacterInput
        {
            Feet = Position,
            Facing = Facing,
            Velocity = State == EnemyState.OnDeck ? velocity : stagger,   // a shoved guard's legs step it out
            Lean = stagger * GameSettings.StaggerLean,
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
        if (armed)
        {
            // Both hands on the rifle: the right on the grip, the left on the fore-end (within reach across the body).
            var (butt, aim) = Rifle(aimUp);
            (c.RightHand, c.LeftHand) = GunModels.RifleHands(butt, aim);   // the left on the fore-end, in reach both ways
            c.GunHold = true;
        }
        return c;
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
    readonly CharacterRig simRig = new(H);   // posed each Update, never by drawing: what a ragdoll is built from (replays stay exact)
    CharacterLook? lookCache;
    FullBody? body;   // GameSettings.FullSkeleton's body (Game/FullBody.cs)
    /// <summary>Scenarios: the clip the full skeleton drew this enemy with ("posed": following physics); null if it didn't.</summary>
    internal string? FullClip => GameSettings.FullSkeleton ? body?.Clip : null;
    internal string FullMaxAt => body?.MaxAt ?? "";
    /// <summary>Scenarios: how far (flat) the full skeleton's hips were drawn from the old rig's pelvis.</summary>
    internal float FullOffset => body == null ? 0f : new Vector2(body.HipsWorld.X - rig.Frame(RigBone.Hips).Head.X, body.HipsWorld.Z - rig.Frame(RigBone.Hips).Head.Z).Length();
    CharacterLook look => lookCache ??= CharacterLook.Crew(outfit, accent);
}
