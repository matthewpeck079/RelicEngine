using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

public enum PlayerState
{
    Grounded,
    Airborne,
    Hanging,
    ClimbingUp,
}

/// <summary>
/// Third-person character: run, jump, auto-grab ledges, shimmy, climb up,
/// hop to the ledge above, and drop.
/// </summary>
public sealed class Player : Entity
{
    const float R = GameSettings.PlayerRadius;
    const float H = GameSettings.PlayerHeight;

    readonly PhysicsWorld world;
    readonly ThirdPersonCamera camera;

    public Vector3 Position;          // feet
    public Vector3 PreviousPosition;  // feet at the previous physics step (for smooth rendering)
    public Vector3 Velocity;
    public Vector3 SpawnPoint;
    public float SpawnYaw;

    public PlayerState State { get; private set; } = PlayerState.Airborne;
    public Collider? Ledge { get; private set; }

    /// <summary>Set by PlayerShooting. Aiming slows you down and turns you toward the crosshair.</summary>
    public bool IsAiming;

    public bool CanUseWeapons => !IsDead && State is PlayerState.Grounded or PlayerState.Airborne;

    // ---------- Health (Uncharted-style: no health bar, the screen reddens; it refills if you stay out of fire) ----------
    public float Health { get; private set; } = GameSettings.PlayerMaxHealth;
    public bool IsDead => Health <= 0f;
    public float DamageFlash { get; private set; }   // counts down after each hit, for the red flash
    float timeSinceDamage = 999f;

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Health = MathF.Max(0f, Health - amount);
        timeSinceDamage = 0f;
        DamageFlash = GameSettings.DamageFlashTime;
        Juice.PlayerHurt(amount);
        if (IsDead && State is PlayerState.Hanging or PlayerState.ClimbingUp)
            LetGo(Vector3.Zero, 999f);
    }

    /// <summary>Respawn when the feet drop below this (the kill plane, or just under the water).</summary>
    public float KillHeight = GameSettings.KillPlaneY;

    float facingYaw;
    Vector2 moveInput;

    // Feel: landing stagger, smooth ledge snap, shimmy easing, and the lean/squash used for drawing.
    float landingTimer;
    float landSquash;
    Vector3 snapOffset;
    float snapTimer;
    float shimmyVelocity;
    Vector3 lastPlanarVelocity;
    Vector3 lean;
    bool runHeld;
    bool jumpRequested;
    bool dropRequested;
    float jumpBufferTimer;
    float coyoteTimer;
    float regrabCooldown;

    Vector3 ledgeNormal;
    float climbTimer;
    Vector3 climbStart, climbEnd;

    public Player(PhysicsWorld world, ThirdPersonCamera camera, Vector3 spawn, float spawnYaw)
    {
        this.world = world;
        this.camera = camera;
        SpawnPoint = spawn;
        SpawnYaw = spawnYaw;
        Respawn();
    }

    public Vector3 Facing => new(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));
    public Vector3 Right => Vector3.Cross(Facing, Vector3.UnitY);
    public Vector3 Center => Position + new Vector3(0f, H * 0.5f, 0f);

    /// <summary>Instantly turn to face a direction (flattened onto the ground).</summary>
    public void FaceDirection(Vector3 direction)
    {
        if (direction.X * direction.X + direction.Z * direction.Z < 1e-6f) return;
        facingYaw = MathF.Atan2(direction.X, direction.Z);
    }

    /// <summary>Where the gun barrel is, for a given feet position.</summary>
    public Vector3 MuzzlePosition(Vector3 feet)
        => feet
           + new Vector3(0f, GameSettings.MuzzleHeight, 0f)
           + Facing * GameSettings.MuzzleForward
           + Right * GameSettings.MuzzleRight;

    public Vector3 RenderPosition(float alpha)
    {
        Vector3 p = Vector3.Lerp(PreviousPosition, Position, alpha);
        if (snapTimer > 0f)
        {
            float t = snapTimer / GameSettings.GrabSnapTime;
            p += snapOffset * (t * t);       // glide the last few centimeters into a ledge grab
        }
        return p;
    }

    /// <summary>Testing: put the player's feet somewhere, standing still.</summary>
    public void TeleportTo(Vector3 feet)
    {
        snapTimer = 0f;
        landingTimer = 0f;
        Position = PreviousPosition = feet;
        Velocity = Vector3.Zero;
        State = PlayerState.Airborne;
        Ledge = null;
    }

    /// <summary>Testing: back to full health (after testing damage).</summary>
    public void Heal()
    {
        if (IsDead) return;
        Health = GameSettings.PlayerMaxHealth;
        DamageFlash = 0f;
    }

    public void Respawn()
    {
        LastSafe = null;
        safeTimer = 0f;
        snapTimer = 0f;
        landingTimer = 0f;
        Position = PreviousPosition = SpawnPoint;
        Velocity = Vector3.Zero;
        facingYaw = SpawnYaw;
        State = PlayerState.Airborne;
        Ledge = null;
    }

    // ---------------------------------------------------------------- per frame

    public override void Update(float dt)
    {
        timeSinceDamage += dt;
        DamageFlash = MathF.Max(0f, DamageFlash - dt);

        if (IsDead)
        {
            moveInput = Vector2.Zero;
            runHeld = false;
            return;
        }

        if (timeSinceDamage > GameSettings.PlayerRegenDelay)
            Health = MathF.Min(GameSettings.PlayerMaxHealth, Health + GameSettings.PlayerRegenRate * dt);

        // The F3 menu uses the arrow keys and Enter, so the player stands still while it's open.
        if (DevTools.MenuOpen)
        {
            moveInput = Vector2.Zero;
            runHeld = false;
            return;
        }

        moveInput = fallBackFreeze > 0f ? Vector2.Zero
            : Input.Vector(GameActions.MoveLeft, GameActions.MoveRight, GameActions.MoveBack, GameActions.MoveForward);
        runHeld = Input.IsDown(GameActions.Run);

        if (Input.IsPressed(GameActions.Jump))
        {
            jumpRequested = true;
            jumpBufferTimer = GameSettings.JumpBufferTime;
        }
        if (Input.IsPressed(GameActions.Drop)) dropRequested = true;
        if (Input.IsPressed(GameActions.Respawn)) Respawn();
    }

    // ---------------------------------------------------------------- physics

    public override void FixedUpdate(float dt)
    {
        PreviousPosition = Position;
        snapTimer = MathF.Max(0f, snapTimer - dt);
        landingTimer = MathF.Max(0f, landingTimer - dt);
        landSquash = MathF.Max(0f, landSquash - dt * 4f);
        jumpBufferTimer -= dt;
        coyoteTimer -= dt;
        regrabCooldown -= dt;

        switch (State)
        {
            case PlayerState.Grounded:
            case PlayerState.Airborne:
                UpdateMovement(dt);
                break;
            case PlayerState.Hanging:
                UpdateHanging(dt);
                break;
            case PlayerState.ClimbingUp:
                UpdateClimbUp(dt);
                break;
        }

        // One-shot requests are consumed by the first physics step after the press.
        jumpRequested = false;
        dropRequested = false;

        // Lean into speeding up and slowing down (only used for drawing).
        var planar = new Vector3(Velocity.X, 0f, Velocity.Z);
        Vector3 accel = State is PlayerState.Grounded ? (planar - lastPlanarVelocity) / MathF.Max(dt, 1e-4f) : Vector3.Zero;
        lastPlanarVelocity = planar;
        Vector3 targetLean = accel / GameSettings.GroundAcceleration * GameSettings.LeanAmount;
        if (targetLean.Length() > GameSettings.LeanAmount) targetLean = Vector3.Normalize(targetLean) * GameSettings.LeanAmount;
        lean = Vector3.Lerp(lean, targetLean, MathUtil.Damp(10f, dt));

        FallBackFade = MathF.Max(0f, FallBackFade - dt * 2.5f);
        fallBackFreeze -= dt;
        if (Position.Y < KillHeight) FallBack();
    }

    // ---------------------------------------------------------------- safe ground (Inbound Shovel: hazards send you back, not to the start)

    /// <summary>The last spot the player stood on solid, level ground (not near an edge, not on anything that moves).</summary>
    public Vector3? LastSafe { get; private set; }

    /// <summary>1 right after being put back on safe ground, fading to 0 (the screen fades in from black).</summary>
    public float FallBackFade { get; private set; }

    float safeTimer, fallBackFreeze;

    void RememberSafeGround(float dt)
    {
        // All four sides of the feet must have ground under them, so the spot isn't right at an edge.
        float r = R + 0.25f;
        Vector3 up = new(0f, 0.3f, 0f);
        foreach (var o in new[] { new Vector3(r, 0, 0), new Vector3(-r, 0, 0), new Vector3(0, 0, r), new Vector3(0, 0, -r) })
            if (!world.Raycast(Position + o + up, -Vector3.UnitY, 0.6f, out _, out _, static c => c.Solid && c.Owner == null))
            {
                safeTimer = 0f;
                return;
            }
        safeTimer += dt;
        if (safeTimer >= GameSettings.SafeGroundTime) LastSafe = Position;
    }

    /// <summary>Fell off (into the sea or a pit): a little damage, then back on the last safe ground.</summary>
    public void FallBack()
    {
        if (LastSafe is not Vector3 safe) { Respawn(); return; }
        TakeDamage(GameSettings.FallBackDamage);
        snapTimer = 0f;
        landingTimer = 0f;
        Position = PreviousPosition = safe;
        Velocity = Vector3.Zero;
        State = PlayerState.Airborne;
        Ledge = null;
        FallBackFade = 1f;
        fallBackFreeze = GameSettings.FallBackFreeze;
        StoryLog.Add("Fell off: back on safe ground");
    }

    Vector3 WishDirection()
    {
        var (forward, right) = camera.FlatBasis();
        Vector3 wish = right * moveInput.X + forward * moveInput.Y;
        return wish.LengthSquared() > 1f ? Vector3.Normalize(wish) : wish;
    }

    void UpdateMovement(float dt)
    {
        bool grounded = State == PlayerState.Grounded;
        Vector3 wish = WishDirection();
        float wishAmount = MathF.Min(1f, wish.Length());
        Vector3 wishDir = wishAmount > 0.01f ? wish / wish.Length() : Vector3.Zero;

        float topSpeed = IsAiming ? GameSettings.AimMoveSpeed
                       : runHeld ? GameSettings.RunSpeed
                       : GameSettings.WalkSpeed;
        if (landingTimer > 0f) topSpeed *= GameSettings.LandingSpeedFactor;
        float targetSpeed = topSpeed * wishAmount;

        var planar = new Vector3(Velocity.X, 0f, Velocity.Z);
        float speed = planar.Length();
        bool pivoting = false;

        if (grounded)
        {
            if (wishAmount <= 0.01f)
            {
                planar = MathUtil.MoveTowards(planar, Vector3.Zero, GameSettings.GroundDeceleration * dt);
            }
            else if (speed < 0.3f || IsAiming)
            {
                // From a standstill (or strafing while aiming) just head where the stick says.
                planar = MathUtil.MoveTowards(planar, wishDir * targetSpeed, GameSettings.GroundAcceleration * dt);
            }
            else
            {
                Vector3 dir = planar / speed;
                float angle = MathF.Acos(Math.Clamp(Vector3.Dot(dir, wishDir), -1f, 1f)) * 180f / MathF.PI;
                if (angle > GameSettings.PivotAngle && speed > GameSettings.WalkSpeed * 0.6f)
                {
                    // Sharp reversal at speed: skid to a stop, then go the other way.
                    pivoting = true;
                    speed = MathF.Max(0f, speed - GameSettings.PivotDeceleration * dt);
                    planar = dir * speed;
                }
                else
                {
                    // Momentum: the run direction swings round (fast when slow, in arcs when running).
                    float turnRate = MathUtil.Lerp(GameSettings.TurnSpeedSlow, GameSettings.TurnSpeedFast,
                                                   Math.Clamp(speed / GameSettings.RunSpeed, 0f, 1f)) * MathF.PI / 180f;
                    dir = RotateTowards(dir, wishDir, turnRate * dt);
                    float rate = targetSpeed > speed ? GameSettings.GroundAcceleration : GameSettings.GroundDeceleration;
                    speed = MathUtil.MoveTowardsF(speed, targetSpeed, rate * dt);
                    planar = dir * speed;
                }
            }
        }
        else if (wishAmount > 0.01f)
        {
            // In the air you can steer a little, but you keep the speed you jumped with.
            planar = MathUtil.MoveTowards(planar, wishDir * MathF.Max(speed, targetSpeed),
                                          GameSettings.GroundAcceleration * GameSettings.AirControl * dt);
        }
        else
        {
            planar = MathUtil.MoveTowards(planar, Vector3.Zero, GameSettings.AirDrag * dt);
        }
        Velocity.X = planar.X;
        Velocity.Z = planar.Z;

        // Facing: toward the crosshair when aiming, else where you're going (or about to go, mid-pivot).
        if (IsAiming)
        {
            var (camForward, _) = camera.FlatBasis();
            float targetYaw = MathF.Atan2(camForward.X, camForward.Z);
            facingYaw = MathUtil.LerpAngle(facingYaw, targetYaw, MathUtil.Damp(GameSettings.AimTurnSharpness, dt));
        }
        else
        {
            Vector3 look = pivoting || planar.LengthSquared() < 0.25f ? wishDir : Vector3.Normalize(planar);
            if (look.LengthSquared() > 0.001f)
            {
                float targetYaw = MathF.Atan2(look.X, look.Z);
                facingYaw = MathUtil.LerpAngle(facingYaw, targetYaw, MathUtil.Damp(GameSettings.TurnSharpness, dt));
            }
        }

        // Jump (with coyote time and jump buffering for forgiving controls). Same height as always,
        // so every ledge that was reachable still is.
        if (jumpBufferTimer > 0f && (grounded || coyoteTimer > 0f) && landingTimer <= 0f)
        {
            Velocity.Y = GameSettings.JumpVelocity;
            if (runHeld && speed > GameSettings.WalkSpeed)
            {
                Velocity.X *= GameSettings.RunJumpBoost;
                Velocity.Z *= GameSettings.RunJumpBoost;
            }
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            grounded = false;
            State = PlayerState.Airborne;
        }

        float gravity = GameSettings.Gravity * (Velocity.Y < 0f && !grounded ? GameSettings.FallGravityMultiplier : 1f);
        Velocity.Y = MathF.Max(Velocity.Y + gravity * dt, GameSettings.MaxFallSpeed);
        float fallSpeed = -Velocity.Y;

        Vector3 before = Position;
        Vector3 delta = Velocity * dt;
        MoveResult hit = world.MoveBody(ref Position, delta, R, H);

        // Walk up low steps instead of stopping dead against them.
        if (grounded && (hit.HitX || hit.HitZ) && TryStepUp(before, delta, out Vector3 stepped))
        {
            Position = stepped;
            hit = new MoveResult { Grounded = true };
        }
        if (hit.HitX) Velocity.X = 0f;
        if (hit.HitZ) Velocity.Z = 0f;
        if (hit.HitCeiling && Velocity.Y > 0f) Velocity.Y = 0f;

        if (hit.Grounded)
        {
            if (State == PlayerState.Airborne && fallSpeed > GameSettings.LandingSoftSpeed)
            {
                // Big drop: a short stagger, longer the harder you land.
                float t = Math.Clamp((fallSpeed - GameSettings.LandingSoftSpeed) /
                                     (GameSettings.LandingHardSpeed - GameSettings.LandingSoftSpeed), 0f, 1f);
                landingTimer = MathUtil.Lerp(GameSettings.LandingMinTime, GameSettings.LandingMaxTime, t);
                landSquash = 0.4f + 0.6f * t;
                Juice.HardLanding(t);
            }
            State = PlayerState.Grounded;
            Velocity.Y = GameSettings.GroundStickVelocity;
            coyoteTimer = GameSettings.CoyoteTime;
            RememberSafeGround(dt);
        }
        else
        {
            State = PlayerState.Airborne;
        }

        if (State == PlayerState.Airborne
            && regrabCooldown <= 0f
            && Velocity.Y < GameSettings.LedgeGrabMaxUpwardSpeed)
        {
            if (!IsDead) TryGrabLedge();
        }
    }

    /// <summary>Try the same move again from StepHeight higher, then settle back down onto the step.</summary>
    bool TryStepUp(Vector3 from, Vector3 delta, out Vector3 result)
    {
        result = from;
        var horizontal = new Vector3(delta.X, 0f, delta.Z);
        if (horizontal.LengthSquared() < 1e-8f) return false;

        Vector3 up = from + new Vector3(0f, GameSettings.StepHeight, 0f);
        if (!world.IsBoxFree(up, R, H)) return false;
        Vector3 p = up;
        world.MoveBody(ref p, horizontal, R, H);
        var down = world.MoveBody(ref p, new Vector3(0f, -GameSettings.StepHeight - 0.05f, 0f), R, H);
        if (!down.Grounded || p.Y <= from.Y + 0.01f) return false;

        // Only worth it if it actually got further than walking into the step did.
        float normal = new Vector2(Position.X - from.X, Position.Z - from.Z).Length();
        float stepped = new Vector2(p.X - from.X, p.Z - from.Z).Length();
        if (stepped <= normal + 0.005f) return false;
        result = p;
        return true;
    }

    /// <summary>Turn a flat direction toward another by at most maxRadians.</summary>
    static Vector3 RotateTowards(Vector3 from, Vector3 to, float maxRadians)
    {
        float a = MathF.Atan2(from.X, from.Z);
        float b = MathF.Atan2(to.X, to.Z);
        float diff = MathF.IEEERemainder(b - a, MathF.Tau);
        a += Math.Clamp(diff, -maxRadians, maxRadians);
        return new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
    }

    // ---------------------------------------------------------------- ledges

    void TryGrabLedge()
    {
        if (!FindLedge(out Collider? found, out Vector3 normal, out Vector3 hangPos) || found == null) return;

        Ledge = found;
        ledgeNormal = normal;
        snapOffset = Position - hangPos;   // drawn from where we were, gliding into the hang
        snapTimer = snapOffset.LengthSquared() < 1.5f ? GameSettings.GrabSnapTime : 0f;
        shimmyVelocity = 0f;
        Position = hangPos;
        Velocity = Vector3.Zero;
        facingYaw = MathF.Atan2(-normal.X, -normal.Z);
        coyoteTimer = 0f;
        jumpBufferTimer = 0f;
        State = PlayerState.Hanging;
    }

    bool FindLedge(out Collider? best, out Vector3 bestNormal, out Vector3 bestHang)
    {
        best = null;
        bestNormal = Vector3.Zero;
        bestHang = Vector3.Zero;
        float bestScore = float.MaxValue;
        Vector3 facing = Facing;

        foreach (var c in world.Colliders)
        {
            if (!c.Climbable) continue;

            float top = c.Bounds.Max.Y;
            float rel = top - Position.Y;
            if (rel < GameSettings.LedgeGrabMinHeight || rel > GameSettings.LedgeGrabMaxHeight) continue;

            // Probe from the middle of the body forward, just under the ledge top
            // (a lip sticks out of its wall, so it can be right above us).
            bool touching = false;
            for (int i = 0; i < 6 && !touching; i++)
            {
                float d = (R + 0.05f + GameSettings.LedgeGrabReach) * (i / 5f);
                Vector3 probe = Position + facing * d;
                probe.Y = top - 0.05f;
                touching = c.Bounds.Contains(probe);
            }
            if (!touching) continue;

            Vector3 normal = c.LedgeNormal != Vector3.Zero ? c.LedgeNormal : c.Bounds.SideFaceNormal(Position);
            if (normal == Vector3.Zero) continue;
            if (Vector3.Dot(facing, -normal) < 0.5f) continue; // must be facing the wall

            Vector3 hang = HangPosition(c, normal, Position);
            if (!world.IsBoxFree(hang, R, H)) continue;

            float score = MathF.Abs(rel - GameSettings.HangHandHeight);
            if (c.LedgeNormal != Vector3.Zero) score -= GameSettings.LipPreference;   // hands on the stone lip, not the bare wall
            if (score < bestScore)
            {
                bestScore = score;
                best = c;
                bestNormal = normal;
                bestHang = hang;
            }
        }
        return best != null;
    }

    /// <summary>Where the feet go when hanging from this face, nearest to point p.</summary>
    static Vector3 HangPosition(Collider c, Vector3 normal, Vector3 p)
    {
        Aabb b = c.Bounds;
        float offset = R + PhysicsWorld.Skin * 2f;
        float margin = GameSettings.LedgeEdgeMargin;
        Vector3 result = p;
        result.Y = b.Max.Y - GameSettings.HangHandHeight;

        if (normal.X != 0f)
        {
            result.X = normal.X < 0f ? b.Min.X - offset : b.Max.X + offset;
            result.Z = MathUtil.ClampSafe(p.Z, b.Min.Z + margin, b.Max.Z - margin);
        }
        else
        {
            result.Z = normal.Z < 0f ? b.Min.Z - offset : b.Max.Z + offset;
            result.X = MathUtil.ClampSafe(p.X, b.Min.X + margin, b.Max.X - margin);
        }
        return result;
    }

    void UpdateHanging(float dt)
    {
        if (Ledge == null) { State = PlayerState.Airborne; return; }

        if (dropRequested)
        {
            LetGo(Vector3.Zero, GameSettings.LedgeRegrabCooldown);
            return;
        }

        if (jumpRequested)
        {
            // Climb onto the top if there's room, otherwise hop up toward the next ledge.
            if (!TryStartClimbUp())
                LetGo(new Vector3(0f, GameSettings.LedgeJumpUpVelocity, 0f), GameSettings.LedgeHopRegrabDelay);
            return;
        }

        // Shimmy sideways along the edge (camera-relative, so A/D feel right from any angle).
        Vector3 right = Vector3.Cross(-ledgeNormal, Vector3.UnitY);
        float side = Vector3.Dot(WishDirection(), right);
        float targetShimmy = MathF.Abs(side) > 0.1f ? MathF.Sign(side) * MathF.Min(1f, MathF.Abs(side)) * GameSettings.ShimmySpeed : 0f;
        shimmyVelocity = MathUtil.MoveTowardsF(shimmyVelocity, targetShimmy, GameSettings.ShimmyAcceleration * dt);
        if (MathF.Abs(shimmyVelocity) > 0.001f)
        {
            Vector3 next = HangPosition(Ledge, ledgeNormal, Position + right * shimmyVelocity * dt);
            if (world.IsBoxFree(next, R, H) && Vector3.DistanceSquared(next, Position) > 1e-8f) Position = next;
            else shimmyVelocity = 0f;   // reached the end of the ledge
        }
    }

    void LetGo(Vector3 velocity, float cooldown)
    {
        State = PlayerState.Airborne;
        Ledge = null;
        Velocity = velocity;
        regrabCooldown = cooldown;
        jumpBufferTimer = 0f;
        coyoteTimer = 0f;
    }

    bool TryStartClimbUp()
    {
        if (Ledge == null) return false;

        float lip = Ledge.LedgeNormal != Vector3.Zero ? GameSettings.LipDepth : 0f;   // reach over the lip onto the wall
        Vector3 end = Position - ledgeNormal * (2f * R + PhysicsWorld.Skin * 2f + GameSettings.ClimbUpInset + lip);
        end.Y = Ledge.Bounds.Max.Y + PhysicsWorld.Skin;
        if (!world.IsBoxFree(end, R, H)) return false;

        climbStart = Position;
        climbEnd = end;
        climbTimer = 0f;
        State = PlayerState.ClimbingUp;
        return true;
    }

    void UpdateClimbUp(float dt)
    {
        climbTimer += dt;
        float t = Math.Clamp(climbTimer / GameSettings.ClimbUpTime, 0f, 1f);

        // Pull up first, then step forward onto the ledge.
        float up = MathUtil.SmoothStep(t / 0.6f);
        float forward = MathUtil.SmoothStep((t - 0.5f) / 0.5f);

        Position = new Vector3(
            MathUtil.Lerp(climbStart.X, climbEnd.X, forward),
            MathUtil.Lerp(climbStart.Y, climbEnd.Y, up),
            MathUtil.Lerp(climbStart.Z, climbEnd.Z, forward));

        if (t >= 1f)
        {
            Position = climbEnd;
            Velocity = Vector3.Zero;
            Ledge = null;
            State = PlayerState.Grounded;
            coyoteTimer = GameSettings.CoyoteTime;
        }
    }

    // ---------------------------------------------------------------- drawing

    public override void Draw3D(float alpha)
    {
        Vector3 feet = RenderPosition(alpha);

        // Blob shadow straight down: makes jumps much easier to judge.
        Vector3 center = feet + new Vector3(0f, H * 0.5f, 0f);
        if (world.Raycast(center, -Vector3.UnitY, 60f, out float groundDist, out _, static c => c.Solid))
        {
            Vector3 shadowPos = new(center.X, center.Y - groundDist + 0.01f, center.Z);
            DrawCylinder(shadowPos, R, R, 0.01f, 16, new Color((byte)0, (byte)0, (byte)0, (byte)90));
        }

        rig.Animate(BodyInput(feet), GetFrameTime() * Juice.TimeScale);
        if (SkinnedBody.Get("explorer") is SkinnedBody body) body.Draw(rig);
        else rig.Draw(CharacterLook.Explorer);       // the simple body if the model is missing
    }

    // ---------------------------------------------------------------- the body (brain -> body)

    readonly CharacterRig rig = new(H);

    /// <summary>Set by PlayerShooting: the gun is out, and how long it is (pistol short, rifle long).</summary>
    public bool GunOut;
    public float GunLength = 0.3f;

    /// <summary>What the body should do this frame. The rig works out the pose from this.</summary>
    CharacterInput BodyInput(Vector3 feet)
    {
        var c = new CharacterInput
        {
            Feet = feet,
            Facing = Facing,
            Velocity = Velocity,
            WalkSpeed = GameSettings.WalkSpeed,
            RunSpeed = GameSettings.RunSpeed,
            Lean = State == PlayerState.Grounded ? lean : Vector3.Zero,
            Crouch = landSquash,
            Motion = IsDead ? CharacterMotion.Dead : State switch
            {
                PlayerState.Hanging => CharacterMotion.Hang,
                PlayerState.ClimbingUp => CharacterMotion.ClimbUp,
                PlayerState.Airborne => CharacterMotion.Air,
                _ => CharacterMotion.Stand,
            },
        };

        if (State is PlayerState.Hanging or PlayerState.ClimbingUp)
        {
            // The hands go on the top of the edge, straight in from where the body hangs.
            Vector3 hang = State == PlayerState.Hanging ? feet : climbStart;
            Vector3 grip = hang - ledgeNormal * (R + PhysicsWorld.Skin * 2f);
            grip.Y = hang.Y + GameSettings.HangHandHeight;
            c.Grip = grip;
            c.WallNormal = ledgeNormal;
            c.OnLip = Ledge?.LedgeNormal != Vector3.Zero;
            c.Shimmy = shimmyVelocity;
            c.ClimbT = Math.Clamp(climbTimer / GameSettings.ClimbUpTime, 0f, 1f);
            c.ClimbEnd = climbEnd;
        }

        if (GunOut && CanUseWeapons)
        {
            // Hands on the gun: the shooting hand on the grip, the other one supporting it.
            Vector3 muzzle = MuzzlePosition(feet);
            Vector3 grip = muzzle - Facing * GunLength;
            c.RightHand = grip + Facing * 0.04f;
            c.LeftHand = GunLength > 0.45f ? grip + Facing * (GunLength * 0.62f) - Right * 0.03f
                                           : grip + Facing * 0.02f - Right * 0.06f - new Vector3(0f, 0.02f, 0f);
        }
        return c;
    }
}
