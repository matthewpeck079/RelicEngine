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

/// <summary>What a placed guard knows about you (only with GameSettings.GuardPerception; otherwise it always knows).</summary>
public enum GuardAlert
{
    Unaware,    // hasn't noticed you: faces its own way, never fires
    Suspicious, // seen something: turns to look while its suspicion fills
    Alert,      // knows you're here: fights
    Searching,  // lost you a while ago: walks to where you were, looks round, then calms down and walks back to its post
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
                 Aabb boardTarget, Vector3 feet, bool guard = false, PhysicsProps? physics = null,
                 bool? levelPerception = null, string? group = null, string? wakeWhen = null)
    {
        this.physics = physics;
        this.guard = guard;
        this.levelPerception = levelPerception;
        Group = string.IsNullOrWhiteSpace(group) ? null : group;
        // "wakeWhen": "<group>:<n>": a reinforcement, waiting until that group is down to n
        if (wakeWhen?.Split(':') is [var wg, var wn] && wg.Trim().Length > 0 && int.TryParse(wn, out int n))
            WakeWhen = (wg.Trim(), n);
        dormant = Group != null || WakeWhen != null;
        this.def = def;
        this.world = world;
        this.player = player;
        this.water = water;
        this.effects = effects;
        this.boardTarget = boardTarget;
        // A guard placed a little into the floor stands on it. Otherwise its first step pushes it out sideways, or
        // straight through the street (the prologue's Rusher went 64 m south on his first step: MoveBody's way out).
        if (guard && world.Raycast(feet + new Vector3(0f, 0.5f, 0f), -Vector3.UnitY, 1f, out float toFloor, out _, static c => c.Solid))
            feet.Y += 0.5f - toFloor + PhysicsWorld.Skin;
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

    /// <summary>A target dummy (the F3 menu's weapons test): stands, turns to face you and takes hits, never fires.</summary>
    public bool Dummy;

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
        if (dormant && health > 0f) Wake("shot");
        else if (Perceives && health > 0f) Alert("shot");
        if (health > 0f && IsAlert) TakeCover("shot");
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
        if (!kill) Bark("hit");
        else if (guard && Scene != null)   // the dead can't shout: the nearest guard who'd hear it calls it
            Scene.Entities.OfType<Enemy>().Where(o => o != this && !o.IsDefeated && Vector3.Distance(o.Position, Position) <= GameSettings.GuardHearRange)
                 .OrderBy(o => Vector3.DistanceSquared(o.Position, Position)).FirstOrDefault()?.Bark("down");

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
        // Level guard "drops": "ammo": a magazine box where it fell (a fixed amount, no loot roll), so a long fight can't leave you dry.
        if (DropsAmmo && Scene?.Entities.OfType<PlayerShooting>().FirstOrDefault() is { } shooting)
        {
            Scene.Add(PointKinds.All.First(k => k.Id == "Ammo").Spawn(Position, new PointSpawn(player, shooting, _ => { })));
            EventLog.Add(Name, "dropped", "ammo");
        }
        // Reinforcements: a group down to a waiting wave's count brings that wave in ("more are coming").
        if (Scene != null)
        {
            var all = Scene.Entities.OfType<Enemy>().ToList();
            foreach (var w in all.Where(w => w.WaitingForWave))
                if (all.Count(o => o.Group == w.WakeWhen!.Value.Group && !o.IsDefeated && !o.WaitingForWave) <= w.WakeWhen!.Value.Alive)
                {
                    EventLog.Add("encounter", "encounter_wave", $"{w.Name} joins ({w.WakeWhen.Value.Group} down to {w.WakeWhen.Value.Alive})");
                    w.Wake("wave");
                }
        }
        // The last of an encounter's group down: the fight is over (a beat the story and scenarios can key on).
        if (Group != null && Scene != null && !Scene.Entities.OfType<Enemy>().Any(o => o != this && o.Group == Group && !o.IsDefeated))
        {
            EventLog.Add("encounter", "encounter_clear", Group);
            StoryLog.Add($"Encounter {Group} cleared");
            StoryState.SetFlag(Group + "_clear");   // a door or zone with "needs": "<group>_clear" stays shut until the fight is won
        }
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
        sinceAlert += dt;
        hitFlash -= dt;
        squash = MathF.Max(0f, squash - dt * 2.5f);

        switch (State)
        {
            case EnemyState.OnBoat:
                if (Busy || dormant) break;   // dormant: an encounter's guard, idle until its zone fires (Wake)
                if (Perceives && !Perceive(dt)) break;
                if (repositionTo != null || cover is CoverPhase.ToCover or CoverPhase.ToPeek) break;   // walking to a new spot: it faces where it goes and holds fire
                // Out of sight, a guard that perceives keeps facing where it last saw you (not tracking through walls).
                FaceTowards(Perceives && unseenTime > 0f ? lastKnown : player.Center);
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
        if (Dummy) return;
        fireTimer -= dt;
        if (windup > 0f)
        {
            windup -= dt;
            if (windup <= 0f) Fire();
            return;
        }
        if (suppressLeft > 0)
        {
            suppressGap -= dt;
            if (suppressGap > 0f) return;
            suppressLeft--;
            suppressGap = 0.12f;
            if (!player.IsDead && player.InCover) SuppressRound();
            else suppressLeft = 0;   // he broke cover: the burst stops, the next shot is a real (glinted) one
            return;
        }
        if (fireTimer > 0f) return;
        fireTimer = RandomRange(def.FireIntervalMin, def.FireIntervalMax);
        if (player.IsDead || Vector3.Distance(Position, player.Center) > def.ShotRange) return;

        // Fair fire (Inbound Shovel: "enemies that threaten fairly"). No glint at a player it can't hit: it holds aim on
        // the spot and winds up soon after he shows, so hiding is safe but peeking is a decision.
        if (!ClearShot())
        {
            if (CanSuppress())
            {
                suppressLeft = GameSettings.EnemySuppressBurst;
                suppressGap = 0f;
                holding = false;
                EventLog.Add(Name, "suppress", "pinning you in cover");
                return;
            }
            fireTimer = GameSettings.EnemyPeekReaction;
            aimHold = MathF.Max(aimHold, GameSettings.EnemyPeekReaction + 0.3f);   // the rifle stays up
            if (!holding) EventLog.Add(Name, "aim", "holding: can't see you");
            holding = true;
            return;
        }
        holding = false;
        // Only a few glint at once (counted live, so a death or reload never leaves a token stuck); the rest wait a moment.
        if (ShootersBusy())
        {
            fireTimer = RandomRange(0.2f, 0.6f);
            return;
        }
        aimAt = Target;   // the shot goes where you are now: move during the glint and it misses
        windup = GameSettings.EnemyShotWindup;
        EventLog.Add(Name, "aim", "winding up a shot");
        if (windup <= 0f) Fire();   // EnemyShotWindup 0: fire at once, as before
    }

    bool holding;      // last try found no clear shot (logged once per spell)
    Vector3 aimAt;     // where the current wind-up is aimed
    int suppressLeft;  // rounds left in a suppressing burst
    float suppressGap; // till the burst's next round

    /// <summary>Firing a suppressing burst at the cover you're pinned behind.</summary>
    public bool Suppressing => suppressLeft > 0 && State == EnemyState.OnBoat;

    /// <summary>The shared cap (EnemyMaxShooters): glinting and suppressing guards both count, counted live.</summary>
    bool ShootersBusy() => Scene != null
        && Scene.Entities.OfType<Enemy>().Count(e => e.WindingUp || e.Suppressing) >= GameSettings.EnemyMaxShooters;

    /// <summary>
    /// Pinned in cover (story-shooter pressure, Inbound Shovel "enemies that threaten fairly"): you're behind cover and
    /// it can't see you, so instead of only waiting it lays a wide burst over your cover's top. It never hits: every
    /// round is aimed above and to the sides of you, so the pressure is the near-miss edge, the noise and the chips.
    /// Not from a guard ducked behind its own cover, not before it's alert, and inside the shared shooter cap.
    /// </summary>
    bool CanSuppress()
        => GameSettings.EnemySuppressBurst > 0 && player.InCover && !def.Rushes   // a Rusher closes in instead
           && cover is CoverPhase.None or CoverPhase.Peek
           && (!Perceives || alertness == GuardAlert.Alert)
           && !ShootersBusy();

    int suppressRounds;               // counts its suppressing rounds (every third chips the cover; no randomness)

    void SuppressRound()
    {
        aimHold = 0.8f;
        var (butt, a) = Rifle(1f);
        Vector3 muzzle = butt + a * GunModels.RifleLength;
        // Over the top of his cover and wide: never at him (no damage, so no glint needed). Every third round goes into
        // the cover's top lip instead (aimed at the lip, never at his body, so the cover always stops it): the cover takes it.
        Vector3 side = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(Target - muzzle), Vector3.UnitY));
        float across = RandomRange(-1.2f, 1.2f), up = RandomRange(0.45f, 1.0f);
        Vector3 aim = Target + side * across + Vector3.UnitY * up;
        if (player.CoverCollider is { } c && suppressRounds++ % 3 == 0)
            aim = new Vector3(player.Center.X, c.Bounds.Max.Y - 0.08f, player.Center.Z) + side * across * 0.3f;
        Vector3 to = aim - muzzle;
        float d = to.Length();
        if (d < 0.01f) return;
        Vector3 dir = to / d;
        EventLog.Add(Name, "shot", "suppressing");
        if (world.Raycast(muzzle, dir, d, out float blocked, out var struck, static c => c.Solid))
        {
            Vector3 end = muzzle + dir * blocked;
            effects.Shot(muzzle, end, TracerColor, true, -dir, false, struck);   // chips off his cover, by its material (impact_<material> sound)
            Juice.NearMiss(muzzle, end, Target);
            if (struck != null && struck == player.CoverCollider)
            {   // it landed on the cover he's behind: the cover takes it (a knock felt through it, a beat scenarios can count)
                Juice.Shake(GameSettings.SuppressShake * 0.5f);
                EventLog.Add(Name, "cover_hit", "suppressing");
            }
        }
        else
        {
            Vector3 end = aim + dir * 4f;
            effects.Shot(muzzle, end, TracerColor, false, -dir, false);
            Juice.NearMiss(muzzle, end, Target);
        }
    }

    /// <summary>Where it shoots at: about 1.2 m above the player's feet.</summary>
    Vector3 Target => player.Center + new Vector3(0f, player.Crouched ? -0.25f : 0.3f, 0f);   // crouched, a low wall hides him

    /// <summary>Nothing solid between its muzzle and you.</summary>
    bool ClearShot()
    {
        var (b, a) = Rifle(1f);
        Vector3 muzzle = b + a * GunModels.RifleLength;
        Vector3 to = Target - muzzle;
        float d = to.Length();
        return d < 0.01f || !world.Raycast(muzzle, to / d, d, out _, out _, static c => c.Solid);
    }

    void Fire()
    {
        if (player.IsDead) return;

        aimHold = 0.8f;   // keep the rifle up a moment after the shot
        var (aimedButt, aimed) = Rifle(1f);
        Vector3 muzzle = aimedButt + aimed * GunModels.RifleLength;   // the shot leaves the drawn muzzle
        Vector3 target = Target;
        Vector3 toTarget = target - muzzle;
        // Moved across the line of fire during the glint (running straight at or away from it doesn't count).
        Vector3 moved = target - aimAt, along = toTarget.LengthSquared() > 1e-4f ? Vector3.Normalize(toTarget) : Vector3.UnitZ;
        bool dodged = GameSettings.EnemyDodgeDistance > 0f && GameSettings.EnemyShotWindup > 0f
                      && (moved - along * Vector3.Dot(moved, along)).Length() > GameSettings.EnemyDodgeDistance;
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

        // Dodging cuts the odds to a quarter rather than to nothing, so a player who never stops moving still gets hit.
        bool hits = Clock.Random.NextSingle() < def.HitChance * (dodged ? 0.25f : 1f);
        EventLog.Add(Name, "shot", hits ? "hit the player" : dodged ? "missed: you moved" : "missed");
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
            Vector3 miss = dodged ? aimAt + dir * 4f   // through where you were
                                  : target + side * offset + Vector3.UnitY * RandomRange(-0.4f, 0.8f) + dir * 4f;
            effects.Shot(muzzle, miss, TracerColor, false, -dir, false);
            Juice.NearMiss(muzzle, miss, target);   // the under-fire edge and flinch
        }
    }

    // ---------------------------------------------------------------- perception (guards, GameSettings.GuardPerception)

    GuardAlert alertness = GuardAlert.Alert;
    bool perceiving;               // perception has started for this guard (it began unaware)
    float suspicion;               // 0..1: full and it's alert
    float unseenTime;              // since it last saw you
    float sinceAlert = 99f;        // since it turned alert (the red tell above its head)
    float homeYaw;                 // the way it faced before it noticed anything
    Vector3 lastKnown;
    long heardUpTo;                // EventLog.Total it has listened up to
    Vector3 homePos;               // its post, where it stood before it noticed anything
    bool returning;                // calmed down away from its post: walking back
    Vector3? walkTo;               // where it's walking this frame (set by Perceive, moved in FixedUpdate)
    Vector3 walkVel;               // its walk, for the legs
    float walkTime, walkStuck;     // on this walk; making no headway
    float searchHold;              // looking round the spot it walked to

    /// <summary>Scenarios: how far it is from its post (0 before perception starts).</summary>
    internal float HealthLeft => health;
    internal string TypeName => def.Name;

    internal float FromHome =>perceiving ? new Vector2(Position.X - homePos.X, Position.Z - homePos.Z).Length() : 0f;

    public GuardAlert Alertness
    {
        get => alertness;
        private set
        {
            if (value != alertness) EventLog.Add(Name, "alertness", $"{alertness} -> {value}");
            alertness = value;
        }
    }

    /// <summary>Knows where you are and fights (always, for boat crews and with GuardPerception off).</summary>
    public bool IsAlert => !dormant && (!Perceives || alertness == GuardAlert.Alert);

    readonly bool? levelPerception;   // the level's guardPerception (null: GameSettings.GuardPerception, read live so scenarios can set it)
    bool Perceives => guard && (levelPerception ?? GameSettings.GuardPerception);

    /// <summary>The encounter group it belongs to (level guard "group"), or null.</summary>
    public string? Group { get; }
    bool dormant;                     // an encounter's guard before its zone fires: stands idle, sees and hears nothing

    /// <summary>Scenarios: idle, waiting for its encounter.</summary>
    internal bool Dormant => dormant;

    /// <summary>Level guard "wakeWhen": a reinforcement that wakes once this group has this many or fewer standing.</summary>
    public (string Group, int Alive)? WakeWhen { get; }

    /// <summary>Level guard "drops": "ammo": leaves an ammo box where it dies.</summary>
    public bool DropsAmmo { get; init; }

    /// <summary>A reinforcement still waiting for its wave (its encounter's zone doesn't wake it).</summary>
    public bool WaitingForWave => dormant && WakeWhen != null && !IsDefeated;

    /// <summary>
    /// An encounter's zone fired (StoryTriggers), or it was shot while waiting: it joins the fight now, with the usual
    /// short beat before its first shot.
    /// </summary>
    public void Wake(string why)
    {
        if (!dormant || IsDefeated) return;
        dormant = false;
        fireTimer = MathF.Max(fireTimer, 1.5f);
        EventLog.Add(Name, "woke", why);
        if (!Perceives) return;
        // it never perceived: set its post here, then it's alert (Alert skips one already marked Alert)
        homeYaw = facingYaw; homePos = Position; heardUpTo = EventLog.Total;
        alertness = GuardAlert.Unaware;
        Alert(why);
    }

    /// <summary>
    /// Inbound Shovel "enemy AI that's fun, not smart": readable sentries. Seeing you (in its cone, nothing solid
    /// between) fills suspicion, quicker up close; full means alert. Gunfire, explosions and deaths nearby alert it at
    /// once. Out of sight long enough, it searches where it saw you, then calms down. True while it's alert.
    /// </summary>
    bool Perceive(float dt)
    {
        if (!perceiving)
        {
            perceiving = true;
            homeYaw = facingYaw;
            homePos = Position;
            heardUpTo = EventLog.Total;
            suspicion = 0f;
            Alertness = GuardAlert.Unaware;
        }
        walkTo = null;
        Listen();
        bool sees = CanSee();
        if (sees) { lastKnown = player.Center; unseenTime = 0f; }
        else unseenTime += dt;

        if (alertness == GuardAlert.Alert)
        {
            if (unseenTime > GameSettings.GuardForgetTime)
            {
                Alertness = GuardAlert.Searching; suspicion = 0.5f;
                searchHold = 0f; walkTime = 0f; walkStuck = 0f;
                Bark("lost");
                repositionTo = null; cover = CoverPhase.None;
            }
            else if (!UpdateCover(dt)) Reposition(sees, dt);
            return alertness == GuardAlert.Alert;
        }
        if (sees)
        {
            if (alertness == GuardAlert.Unaware) Alertness = GuardAlert.Suspicious;
            float near = 1f - Math.Clamp(Vector3.Distance(Position, player.Center) / GameSettings.GuardSightRange, 0f, 1f);
            suspicion += dt * (1f + 2f * near) / MathF.Max(GameSettings.GuardSpotTime, 0.01f);
            FaceTowards(player.Center);   // it turns to look
            if (suspicion >= 1f) Alert("saw you");
        }
        else
        {
            suspicion = MathF.Max(0f, suspicion - dt * 0.5f / MathF.Max(GameSettings.GuardSpotTime, 0.01f));
            if (alertness == GuardAlert.Searching)
            {
                // Walks to where it last saw you, looks round there for EnemySearchTime, then heads back to its post.
                if (searchHold > 0f || WalkOver(lastKnown, dt)) searchHold += dt;
                FaceTowards(lastKnown);
                if (searchHold > GameSettings.EnemySearchTime) Calm("calm");
            }
            else if (alertness == GuardAlert.Suspicious && suspicion <= 0f) Calm("nothing");
            else if (alertness == GuardAlert.Unaware && returning && WalkOver(homePos, dt)) { returning = false; facingYaw = homeYaw; }
        }
        return alertness == GuardAlert.Alert;
    }

    Vector3? repositionTo;         // alert, no shot for a while: walking a few metres round you (or closer)
    float noShotTime;              // alert and unable to shoot you (unseen, blocked or out of range)

    /// <summary>Scenarios: an alert guard is walking to a new spot.</summary>
    internal bool Repositioning => repositionTo != null;

    /// <summary>
    /// Inbound Shovel "fun, not smart": an alert guard without a shot for EnemyRepositionTime barks and walks
    /// EnemyRepositionStep round your last-seen spot, 90 degrees either way, so camping one spot gets flanked.
    /// The circle's radius is capped at 60% of its ShotRange. A Rusher (Rushes) doesn't wait for a lost shot: it runs
    /// in twice as far at a time, soon after each stop, until it's within 40% of its ShotRange (10 m).
    /// At most all but one alert guard move at once: someone always keeps shooting.
    /// </summary>
    void Reposition(bool sees, float dt)
    {
        if (repositionTo is Vector3 r)
        {
            if (WalkOver(r, dt)) { repositionTo = null; noShotTime = 0f; }
            return;
        }
        float far = def.Rushes ? def.ShotRange * 0.4f : def.ShotRange;   // a Rusher isn't happy till he's close
        bool noShot = !sees || holding || Vector3.Distance(Position, lastKnown) > far;
        noShotTime = noShot ? noShotTime + dt : 0f;
        if (noShotTime < GameSettings.EnemyRepositionTime * (def.Rushes ? 0.4f : 1f) || Dummy || Scene == null) return;
        var alert = Scene.Entities.OfType<Enemy>().Where(e => e.guard && !e.IsDefeated && e.IsAlert).ToList();
        if (alert.Count(e => e.Repositioning) >= Math.Max(1, alert.Count - 1)) return;

        Vector3 off = Position - lastKnown;
        off.Y = 0f;
        float dist = off.Length();
        if (dist < 0.5f) return;
        float side = Clock.Random.NextSingle() < 0.5f ? -1f : 1f;
        Vector3 round = new Vector3(-off.Z, 0f, off.X) / dist * side;   // off turned 90 degrees
        Vector3 goal = lastKnown + round * MathF.Min(dist, def.ShotRange * (def.Rushes ? 0.25f : 0.6f));
        Vector3 step = goal - Position;
        step.Y = 0f;
        float len = step.Length();
        if (len < 0.5f) return;
        repositionTo = Position + step / len * MathF.Min(len, GameSettings.EnemyRepositionStep * (def.Rushes ? 2f : 1f));
        walkTime = 0f; walkStuck = 0f; windup = 0f;
        EventLog.Add(Name, "reposition", FormattableString.Invariant($"to {repositionTo.Value.X:0.0} {repositionTo.Value.Z:0.0}"));
        Bark("flank");
    }

    enum CoverPhase { None, ToCover, Hide, ToPeek, Peek }
    CoverPhase cover;
    Vector3 coverSpot, peekSpot;   // where it ducks (you can't see it there); where it steps back out to fire (it had a shot there)
    float coverTimer, hideFor;

    /// <summary>Scenarios: ducked behind cover, out of your sight.</summary>
    internal bool InCover => cover == CoverPhase.Hide;

    void SetCover(CoverPhase phase, string? log = null)
    {
        cover = phase; coverTimer = 0f; walkTime = 0f; walkStuck = 0f;
        if (log != null) EventLog.Add(Name, phase == CoverPhase.Peek ? "peek" : "cover", log);
    }

    /// <summary>
    /// Uncharted-style cover: a perceiving guard that's shot ducks behind the nearest tall cover you can't see it
    /// through, hides a moment, steps back out to where it stood to fire (the telegraphed wind-up: your window), and
    /// ducks again; hit while out, it ducks at once. There's no crouch clip, so it uses tall cover (walls, pillars) and
    /// walks in and out with the clips it has. Rushers don't (TakesCover); as with flanking, one guard always stays out.
    /// </summary>
    void TakeCover(string why)
    {
        if (!def.TakesCover || !Perceives || Dummy || Scene == null || cover is CoverPhase.ToCover or CoverPhase.Hide) return;
        if (cover == CoverPhase.Peek || cover == CoverPhase.ToPeek) { windup = 0f; SetCover(CoverPhase.ToCover, $"ducking back: {why}"); return; }
        var alert = Scene.Entities.OfType<Enemy>().Where(e => e.guard && !e.IsDefeated && e.IsAlert).ToList();
        if (alert.Count(e => e.cover is CoverPhase.ToCover or CoverPhase.Hide) >= Math.Max(1, alert.Count - 1)) return;
        if (FindCoverSpot() is not Vector3 spot) return;
        coverSpot = spot; peekSpot = Position;
        repositionTo = null; windup = 0f;
        SetCover(CoverPhase.ToCover, FormattableString.Invariant($"{why}: to {spot.X:0.0} {spot.Z:0.0}"));
    }

    /// <summary>The nearest spot within EnemyCoverSearch that it can walk straight to and stand on, where you can't see its chest or head.</summary>
    Vector3? FindCoverSpot()
    {
        Vector3? best = null;
        float bestR = float.MaxValue, start = Clock.Random.NextSingle() * MathF.Tau;   // which way it tries first
        const int dirs = 12;
        for (int i = 0; i < dirs; i++)
        {
            float a = start + i * MathF.Tau / dirs;
            Vector3 dir = new(MathF.Sin(a), 0f, MathF.Cos(a));
            for (float r = 1.5f; r <= GameSettings.EnemyCoverSearch && r < bestR; r += 0.75f)
            {
                Vector3 p = Position + dir * r;
                Vector3 side = new Vector3(-dir.Z, 0f, dir.X) * R, knee = Position + new Vector3(0f, 0.5f, 0f);
                if (world.Raycast(knee, dir, r + R, out _, out _, static c => c.Solid) || world.Raycast(knee + side, dir, r + R, out _, out _, static c => c.Solid)
                    || world.Raycast(knee - side, dir, r + R, out _, out _, static c => c.Solid)) break;   // something in the way of its body
                if (!world.Raycast(p + new Vector3(0f, 0.4f, 0f), -Vector3.UnitY, 1.4f, out float d, out _, static c => c.Solid)) break;   // no ground
                p.Y += 0.4f - d + PhysicsWorld.Skin;
                if (!Hidden(p) || !world.IsBoxFree(p, R, H)) continue;
                best = p; bestR = r;
            }
        }
        return best;
    }

    /// <summary>Solid between your chest and its chest and head, standing at feet.</summary>
    bool Hidden(Vector3 feet) => Blocked(feet + new Vector3(0f, 1.3f, 0f)) && Blocked(feet + new Vector3(0f, 1.6f, 0f));

    bool Blocked(Vector3 point)
    {
        Vector3 to = point - player.Center;
        float d = to.Length();
        return d > 0.01f && world.Raycast(player.Center, to / d, d, out _, out _, static c => c.Solid);
    }

    /// <summary>The cover loop, from Perceive while alert; true while it's using cover (flanking waits).</summary>
    bool UpdateCover(float dt)
    {
        if (cover == CoverPhase.None) return false;
        coverTimer += dt;
        noShotTime = 0f;
        switch (cover)
        {
            case CoverPhase.ToCover:
                if (WalkOver(coverSpot, dt, 0.1f))   // all the way in: 0.6 m short of the spot is still in view
                {
                    hideFor = RandomRange(GameSettings.EnemyCoverHideMin, GameSettings.EnemyCoverHideMax);
                    SetCover(CoverPhase.Hide, "hidden");
                }
                break;
            case CoverPhase.Hide:
                if (!Hidden(Position))
                {
                    // You've come round it (or it never got all the way in): flushed. It finds other cover, or fights where it is.
                    SetCover(CoverPhase.None, "flushed");
                    TakeCover("flushed");
                    return cover != CoverPhase.None;
                }
                if (coverTimer >= hideFor) SetCover(CoverPhase.ToPeek);
                break;
            case CoverPhase.ToPeek:
                if (WalkOver(peekSpot, dt, 0.1f))
                {
                    SetCover(CoverPhase.Peek, "stepped out");
                    fireTimer = MathF.Min(fireTimer, GameSettings.EnemyPeekReaction);   // the wind-up starts soon: fair, and quick
                }
                break;
            case CoverPhase.Peek:
                if (coverTimer >= GameSettings.EnemyCoverPeekTime && windup <= 0f) SetCover(CoverPhase.ToCover, "ducking back");
                break;
        }
        return true;
    }

    void Calm(string bark)
    {
        Alertness = GuardAlert.Unaware;
        suspicion = 0f;
        returning = true; walkTime = 0f; walkStuck = 0f;
        Bark(bark);
    }

    /// <summary>
    /// Walk toward a spot this frame (FixedUpdate does the stepping); true once there, or stuck, or walking too long.
    /// shortcut: a straight line, so a guard blocked by a wall or its own cover searches from where it stopped; use a
    /// flow field (Editor/FlowBot.cs's FlowField) once levels need guards to go round things.
    /// </summary>
    bool WalkOver(Vector3 spot, float dt, float near = 0.6f)
    {
        Vector3 d = spot - Position;
        if (d.X * d.X + d.Z * d.Z < near * near || walkStuck > 0.5f || walkTime > 20f) return true;
        walkTo = spot;
        walkTime += dt;
        FaceTowards(spot);
        return false;
    }

    /// <summary>A guard's feet on a walk (straight, stops short of a drop); counts how long it makes no headway.</summary>
    void Walk(float dt)
    {
        walkVel = Vector3.Zero;
        if (walkTo is not Vector3 to || stagger != Vector3.Zero) return;
        Vector3 d = to - Position;
        d.Y = 0f;
        float dist = d.Length();
        if (dist < 0.05f) return;
        Vector3 dir = d / dist;
        Vector3 ahead = Position + dir * (R + 0.35f) + new Vector3(0f, 0.4f, 0f);
        if (!world.Raycast(ahead, -Vector3.UnitY, 1.4f, out _, out _, static c => c.Solid)) { walkStuck += dt; return; }
        // in and out of cover under fire it runs, and so does a Rusher closing in
        float hurry = cover is CoverPhase.ToCover or CoverPhase.ToPeek || def.Rushes && repositionTo != null ? 2f : 1f;
        walkVel = dir * MathF.Min(GameSettings.GuardMoveSpeed * hurry * def.RunSpeed / EnemyTypes.Mercenary.RunSpeed, dist / dt);
        velocity.X = walkVel.X; velocity.Z = walkVel.Z;
        velocity.Y = MathF.Max(velocity.Y + GameSettings.Gravity * dt, GameSettings.MaxFallSpeed);
        Vector3 before = Position;
        MoveResult hit = world.MoveBody(ref Position, velocity * dt, R, H);
        if (hit.Grounded) velocity.Y = GameSettings.GroundStickVelocity;
        float moved = new Vector2(Position.X - before.X, Position.Z - before.Z).Length();
        walkStuck = moved < walkVel.Length() * dt * 0.3f ? walkStuck + dt : 0f;
    }

    // ---------------------------------------------------------------- barks (guards, GameSettings.GuardPerception)

    /// <summary>
    /// Inbound Shovel / Uncharted: the enemy says what it knows ("There he is!", "Where'd he go?"). One line per kind,
    /// shared by every guard, at most every GuardBarkCooldown, so three guards spotting you at once don't all shout.
    /// shortcut: lines live here, not in lines.csv (lines_export doesn't list them); move them when guards get voices.
    /// </summary>
    static readonly Dictionary<string, string[]> guardBarks = new()
    {
        ["spot"] = new[] { "There he is!", "Contact!", "Over there!" },
        ["heard"] = new[] { "Gunfire! Stay sharp!", "What was that?", "Somebody's shooting!" },
        ["lost"] = new[] { "Where'd he go?", "I lost him!", "He's gone quiet." },
        ["calm"] = new[] { "He's gone. Back to your posts.", "Nothing here.", "Must've slipped off." },
        ["nothing"] = new[] { "Huh. Must've been nothing.", "Seeing things." },
        ["hit"] = new[] { "I'm hit!", "Argh!", "He got me!" },
        ["down"] = new[] { "Man down!", "We lost one!", "He's dropping us!" },
        ["flank"] = new[] { "Moving up!", "Flanking!", "Going round!" },
        ["wave"] = new[] { "Here come more!", "Reinforcements, move in!", "We're coming, hold on!" },
    };
    static readonly Dictionary<string, double> lastBark = new();
    static string? lastShout;   // the last guard line put up (so the wave line knows it's only cutting a guard off)
    static int barksSaid;   // lines taken in turn (no randomness: a line's length decides what the next shout can do)

    void Bark(string kind)
    {
        if (!Perceives || !guardBarks.TryGetValue(kind, out var lines)) return;
        double now = Clock.Now;
        if (lastBark.TryGetValue(kind, out double t) && now >= t && now - t < GameSettings.GuardBarkCooldown) return;   // now < t: the clock restarted
        string line = lines[barksSaid % lines.Length], text = $"{def.Name}: {line}";
        // "more are coming" is the wave's telegraph: it talks over another guard's shout (never over story lines)
        if (kind == "wave" && Hud.SubtitleShowing && Hud.Subtitle == lastShout) Hud.Say(text);
        else if (!Hud.SayIfFree(text)) return;
        lastShout = text;
        lastBark[kind] = now;
        barksSaid++;
        EventLog.Add(Name, "bark", $"{kind}: {line}");
    }

    /// <summary>
    /// Alert now, and so are the guards near it. A short beat before its first shot (as at the start of a level).
    /// Public so an encounter or a story beat can wake guards.
    /// </summary>
    public void Alert(string why)
    {
        if (!guard || IsDefeated || dormant || alertness == GuardAlert.Alert) return;
        perceiving = true;
        Alertness = GuardAlert.Alert;
        suspicion = 1f; unseenTime = 0f; sinceAlert = 0f;
        lastKnown = player.Center;
        walkTo = null; repositionTo = null; noShotTime = 0f; cover = CoverPhase.None;
        fireTimer = MathF.Max(fireTimer, 1.5f);
        EventLog.Add(Name, "alerted", why);
        if (why != "shot" && !why.EndsWith("called it"))   // shot: its "hit" bark says it
            Bark(why switch { "saw you" or "encounter" => "spot", "wave" => "wave", _ => "heard" });   // wave: a reinforcement shouts he's arriving
        if (Scene == null) return;
        foreach (var o in Scene.Entities.OfType<Enemy>())
            if (o != this && Vector3.Distance(o.Position, Position) <= GameSettings.EnemyAlertShareRadius) o.Alert($"{Name} called it");
    }

    bool CanSee()
    {
        if (player.IsDead) return false;
        Vector3 eyes = Position + new Vector3(0f, 1.6f, 0f);
        Vector3 to = player.Center - eyes;
        float d = to.Length();
        if (d > GameSettings.GuardSightRange || d < 0.01f) return false;
        Vector3 flat = new(to.X, 0f, to.Z);
        if (flat.LengthSquared() > 1e-4f && Vector3.Dot(Vector3.Normalize(flat), Facing) < MathF.Cos(GameSettings.GuardSightAngle * MathF.PI / 180f)) return false;
        return !world.Raycast(eyes, to / d, d, out _, out _, static c => c.Solid);
    }

    /// <summary>Hears what the event log says happened since last frame: your shots, explosions, a guard hit or killed.</summary>
    void Listen()
    {
        if (EventLog.Total == heardUpTo) return;          // nothing new (Since walks the whole log)
        if (EventLog.Total < heardUpTo) heardUpTo = 0;   // the log was cleared
        string? why = null;
        Vector3 at = default;
        float range = GameSettings.GuardHearRange;
        foreach (var e in EventLog.Since(heardUpTo))
        {
            if (why != null) break;
            if (e.Source == player.Name && e.Kind == "fired" && Vector3.Distance(player.Center, Position) <= range) { why = "heard a shot"; at = player.Center; }
            else if (e.Kind == "exploded" && At(e.Detail) is Vector3 p && Vector3.Distance(p, Position) <= range) { why = "heard an explosion"; at = p; }
            else if (e.Kind is "killed" or "hurt" && e.Source != Name && Scene != null
                     && Scene.Entities.OfType<Enemy>().FirstOrDefault(o => o.Name == e.Source) is Enemy o
                     && Vector3.Distance(o.Position, Position) <= range) { why = $"{o.Name} was shot"; at = o.Position; }
        }
        heardUpTo = EventLog.Total;
        if (why == null) return;
        // Inbound Shovel "readable sentries": close by it's a fight at once; further off it walks over to look first,
        // and only seeing you there (suspicion filling as usual, so you have a beat to hide) makes it alert.
        if (alertness == GuardAlert.Alert || Vector3.Distance(at, Position) <= range * 0.5f) { Alert(why); return; }   // after the loop: Alert adds to the log
        if (alertness != GuardAlert.Searching) Bark("heard");
        Alertness = GuardAlert.Searching;
        lastKnown = at;
        searchHold = 0f; walkTime = 0f; walkStuck = 0f; returning = false;
        EventLog.Add(Name, "investigating", why);
    }

    /// <summary>"at x y z..." in an event's detail (Grenades' "exploded").</summary>
    static Vector3? At(string detail)
    {
        var w = detail.Split(' ', ':');
        int i = Array.IndexOf(w, "at");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (i < 0 || i + 3 >= w.Length || !float.TryParse(w[i + 1], inv, out float x)
            || !float.TryParse(w[i + 2], inv, out float y) || !float.TryParse(w[i + 3], inv, out float z)) return null;
        return new Vector3(x, y, z);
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
        walkVel = Vector3.Zero;   // Walk sets it again while walking; a guard knocked down or killed mid-walk stops
        if (down || getUp > 0f) return;
        if (guard && State == EnemyState.OnBoat) { MoveStagger(dt); Walk(dt); return; }   // a guard moves when shoved, or walks to search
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
        DrawAlertTell();
    }

    /// <summary>Above a perceiving guard's head: an amber light that swells with its suspicion ("?"), a red one as it turns alert ("!").</summary>
    void DrawAlertTell()
    {
        if (!Perceives || !perceiving || State != EnemyState.OnBoat || down) return;
        Vector3 head = Position + new Vector3(0f, H + 0.4f, 0f);
        bool alerted = alertness == GuardAlert.Alert;
        if (alerted && sinceAlert > 1.5f) return;
        if (!alerted && suspicion <= 0f && alertness == GuardAlert.Unaware) return;
        float far = Scene != null ? MathF.Max(1f, Vector3.Distance(Scene.Camera.Position, head) / 12f) : 1f;   // still reads far off
        float r = (alerted ? 0.16f : 0.05f + 0.1f * suspicion) * far;
        BeginBlendMode(BlendMode.Additive);
        DrawSphere(head, r, alerted ? new Color((byte)255, (byte)60, (byte)40, (byte)255) : new Color((byte)255, (byte)190, (byte)60, (byte)255));
        EndBlendMode();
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
        Vector3 to = (windup > 0f ? aimAt : Target) - aimedButt;   // glinting: held on where you were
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
            Velocity = State == EnemyState.OnDeck ? velocity : stagger + walkVel,   // a shoved guard's legs step it out; a searching one walks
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
