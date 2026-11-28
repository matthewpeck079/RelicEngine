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
        if (IsDead && State is PlayerState.Hanging or PlayerState.ClimbingUp)
            LetGo(Vector3.Zero, 999f);
    }

    /// <summary>Respawn when the feet drop below this (the kill plane, or just under the water).</summary>
    public float KillHeight = GameSettings.KillPlaneY;

    float facingYaw;
    Vector2 moveInput;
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

    public Vector3 RenderPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, alpha);

    /// <summary>Testing: put the player's feet somewhere, standing still.</summary>
    public void TeleportTo(Vector3 feet)
    {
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

        moveInput = Input.Vector(GameActions.MoveLeft, GameActions.MoveRight, GameActions.MoveBack, GameActions.MoveForward);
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

        if (Position.Y < KillHeight) Respawn();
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

        // Horizontal velocity eases toward the wish velocity.
        float speed = IsAiming ? GameSettings.AimMoveSpeed
                    : runHeld ? GameSettings.RunSpeed
                    : GameSettings.WalkSpeed;
        float accel = GameSettings.GroundAcceleration * (grounded ? 1f : GameSettings.AirControl);
        var horizontal = new Vector3(Velocity.X, 0f, Velocity.Z);
        horizontal = MathUtil.MoveTowards(horizontal, wish * speed, accel * dt);
        Velocity.X = horizontal.X;
        Velocity.Z = horizontal.Z;

        if (IsAiming)
        {
            // Strafe while aiming: body follows the camera, not the movement direction.
            var (camForward, _) = camera.FlatBasis();
            float targetYaw = MathF.Atan2(camForward.X, camForward.Z);
            facingYaw = MathUtil.LerpAngle(facingYaw, targetYaw, MathUtil.Damp(GameSettings.AimTurnSharpness, dt));
        }
        else if (wish.LengthSquared() > 0.001f)
        {
            float targetYaw = MathF.Atan2(wish.X, wish.Z);
            facingYaw = MathUtil.LerpAngle(facingYaw, targetYaw, MathUtil.Damp(GameSettings.TurnSharpness, dt));
        }

        // Jump (with coyote time and jump buffering for forgiving controls).
        if (jumpBufferTimer > 0f && (grounded || coyoteTimer > 0f))
        {
            Velocity.Y = GameSettings.JumpVelocity;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            grounded = false;
            State = PlayerState.Airborne;
        }

        Velocity.Y = MathF.Max(Velocity.Y + GameSettings.Gravity * dt, GameSettings.MaxFallSpeed);

        MoveResult hit = world.MoveBody(ref Position, Velocity * dt, R, H);
        if (hit.HitX) Velocity.X = 0f;
        if (hit.HitZ) Velocity.Z = 0f;
        if (hit.HitCeiling && Velocity.Y > 0f) Velocity.Y = 0f;

        if (hit.Grounded)
        {
            State = PlayerState.Grounded;
            Velocity.Y = GameSettings.GroundStickVelocity;
            coyoteTimer = GameSettings.CoyoteTime;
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

    // ---------------------------------------------------------------- ledges

    void TryGrabLedge()
    {
        if (!FindLedge(out Collider? found, out Vector3 normal, out Vector3 hangPos) || found == null) return;

        Ledge = found;
        ledgeNormal = normal;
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

            // Probe a few points in front of the body, just under the ledge top.
            bool touching = false;
            for (int i = 0; i < 3 && !touching; i++)
            {
                float d = R + 0.05f + GameSettings.LedgeGrabReach * (i / 2f);
                Vector3 probe = Position + facing * d;
                probe.Y = top - 0.05f;
                touching = c.Bounds.Contains(probe);
            }
            if (!touching) continue;

            Vector3 normal = c.Bounds.SideFaceNormal(Position);
            if (normal == Vector3.Zero) continue;
            if (Vector3.Dot(facing, -normal) < 0.5f) continue; // must be facing the wall

            Vector3 hang = HangPosition(c, normal, Position);
            if (!world.IsBoxFree(hang, R, H)) continue;

            float score = MathF.Abs(rel - GameSettings.HangHandHeight);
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
        if (MathF.Abs(side) > 0.1f)
        {
            Vector3 next = HangPosition(Ledge, ledgeNormal, Position + right * side * GameSettings.ShimmySpeed * dt);
            if (world.IsBoxFree(next, R, H)) Position = next;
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

        Vector3 end = Position - ledgeNormal * (2f * R + PhysicsWorld.Skin * 2f + GameSettings.ClimbUpInset);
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

        if (IsDead)
        {
            // Lying on the deck.
            Vector3 lieStart = feet + new Vector3(0f, R, 0f);
            DrawCapsule(lieStart, lieStart + Facing * (H - 2f * R), R, 12, 6, new Color((byte)45, (byte)80, (byte)150, (byte)255));
            return;
        }

        Color body = State switch
        {
            PlayerState.Hanging => new Color((byte)230, (byte)160, (byte)60, (byte)255),
            PlayerState.ClimbingUp => new Color((byte)240, (byte)200, (byte)90, (byte)255),
            _ => new Color((byte)60, (byte)110, (byte)200, (byte)255),
        };

        DrawCapsule(feet + new Vector3(0f, R, 0f), feet + new Vector3(0f, H - R, 0f), R, 12, 6, body);

        // "Nose" so you can see which way the character faces.
        Vector3 nose = feet + new Vector3(0f, H * 0.8f, 0f) + Facing * (R + 0.05f);
        DrawSphere(nose, 0.09f, Color.RayWhite);
    }
}
