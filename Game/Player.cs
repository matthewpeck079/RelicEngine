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
    OnPole,      // on a drainpipe or ladder
    Swinging,    // hanging from a swing bar or rope
    Vaulting,    // over (or up onto) something knee- to waist-high, mid-stride (PlayerVault.cs)
}

/// <summary>
/// Third-person character: run, jump, auto-grab ledges, shimmy, climb up,
/// hop to the ledge above, and drop.
/// </summary>
public sealed partial class Player : Entity
{
    static float R => GameSettings.PlayerRadius;   // live: a scenario or --set can change them
    static float H => GameSettings.PlayerHeight;

    readonly PhysicsWorld world;
    readonly ThirdPersonCamera camera;

    public Vector3 Position;          // feet
    public Vector3 PreviousPosition;  // feet at the previous physics step (for smooth rendering)
    public Vector3 Velocity;
    public Vector3 SpawnPoint;
    public float SpawnYaw;

    public PlayerState State
    {
        get => state;
        private set
        {
            if (value != state)
                EventLog.Add(Name, "state", FormattableString.Invariant($"{state} -> {value} at {Position.X:0.00} {Position.Y:0.00} {Position.Z:0.00}"));
            state = value;
        }
    }
    PlayerState state = PlayerState.Airborne;
    public Collider? Ledge { get; private set; }

    /// <summary>How many times a ledge fell away while hanging from it (for the self-test).</summary>
    public int LedgeLost { get; private set; }

    /// <summary>Set by PlayerShooting. Aiming slows you down and turns you toward the crosshair.</summary>
    public bool IsAiming;

    public bool CanUseWeapons => !IsDead && State is PlayerState.Grounded or PlayerState.Airborne;

    // ---------- Health (Uncharted-style: no health bar, the screen reddens; it refills if you stay out of fire) ----------
    public float Health { get; private set; } = GameSettings.PlayerMaxHealth;
    public bool IsDead => Health <= 0f;

    /// <summary>Which way (and how hard, 0-1) the player is trying to walk this step, on the ground: physics props use it
    /// to know they're being pushed (walking into one stops you, so your velocity can't say).</summary>
    public Vector3 Wish { get; private set; }

    /// <summary>Sprinting (Shift, moving fast): the camera pulls back a little.</summary>
    public bool Sprinting => runHeld && State == PlayerState.Grounded && new Vector2(Velocity.X, Velocity.Z).Length() > GameSettings.WalkSpeed + 0.5f;
    public float DamageFlash { get; private set; }   // counts down after each hit, for the red flash
    float timeSinceDamage = 999f;

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Health = MathF.Max(0f, Health - amount);
        EventLog.Add(Name, IsDead ? "died" : "hurt", FormattableString.Invariant($"{amount:0.#} damage, health {Health:0}"));
        timeSinceDamage = 0f;
        DamageFlash = GameSettings.DamageFlashTime;
        Juice.PlayerHurt(amount);
        if (IsDead && State == PlayerState.Vaulting) State = PlayerState.Airborne;   // drop out of it where you are
        if (IsDead && State is PlayerState.Hanging or PlayerState.ClimbingUp or PlayerState.OnPole or PlayerState.Swinging)
        {
            if (OnFeature != null) LeaveFeature(999f);
            LetGo(Vector3.Zero, 999f);
        }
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
    float climbHold;   // how long, hanging, the stick has pushed toward the wall
    float shimmyVelocity;
    Vector3 lastPlanarVelocity;
    Vector3 lean;
    bool runHeld;
    bool skidding;   // a pivot skid, once started, runs down to a stop (it used to hand over to steering midway and arc round)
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
        takeoff = null;
        tapFrom = null;
        cover = null;
        if (OnFeature != null) LeaveFeature(0f);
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
        EventLog.Add(Name, "respawned", FormattableString.Invariant($"at {SpawnPoint.X:0.0} {SpawnPoint.Y:0.0} {SpawnPoint.Z:0.0}"));
        LastSafe = null;
        safeTimer = 0f;
        snapTimer = 0f;
        landingTimer = 0f;
        Position = PreviousPosition = SpawnPoint;
        Velocity = Vector3.Zero;
        facingYaw = SpawnYaw;
        State = PlayerState.Airborne;
        Ledge = null;
        if (OnFeature != null) LeaveFeature(0f);
    }

    // ---------------------------------------------------------------- per frame

    /// <summary>Debug drawing: the body's box, where it's heading, its state, the ledge held and the last safe spot.</summary>
    void ShowDebug()
    {
        var body = Aabb.FromFeet(Position, R, H);
        DebugDraw.Box(body, State == PlayerState.Grounded ? DebugDraw.Good : DebugDraw.Info);
        DebugDraw.Line(Center, Center + Velocity * 0.25f, DebugDraw.Note);
        DebugDraw.Line(Center, Center + Facing * 0.8f, DebugDraw.Info);
        DebugDraw.Text(Position + new Vector3(0f, H + 0.35f, 0f), FormattableString.Invariant($"{State}  {new Vector2(Velocity.X, Velocity.Z).Length():0.0} m/s"), DebugDraw.Note);
        if (Ledge != null) DebugDraw.Box(Ledge.Bounds, DebugDraw.Note);
        if (LastSafe is Vector3 safe) DebugDraw.Point(safe, DebugDraw.Good, 0.12f);
    }

    public override void Update(float dt)
    {
        if (DebugDraw.On) ShowDebug();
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
        bool onGround = State == PlayerState.Grounded;
        if (Input.IsPressed(GameActions.Cover) && onGround) coverRequested = true;
        if (Input.IsPressed(GameActions.WalkToggle) && onGround) walkToggled = !walkToggled;
        CoverAvailable = onGround && !InCover && FindCover(CoverHeading(), out _, out _) != null;
    }

    bool walkToggled;           // Ctrl: a careful walk (SlowWalkSpeed) until pressed again
    Vector3? tapFrom;           // where the current push of the move keys started (a tap carries TapDistance from here)
    Vector3 tapWish;
    float tapIdle;
    float takeoffSpeed;         // the ground pace a jump left at (it lands back at no more than this)

    // ---------------------------------------------------------------- physics

    public override void FixedUpdate(float dt)
    {
        PreviousPosition = Position;
        snapTimer = MathF.Max(0f, snapTimer - dt);
        landingTimer = MathF.Max(0f, landingTimer - dt);
        landSquash = MathF.Max(0f, landSquash - dt * 4f);
        if (landingTimer <= 0f) jumpBufferTimer -= dt;   // a jump pressed during a landing stumble waits for it (it used to be eaten)
        coyoteTimer -= dt;
        regrabCooldown -= dt;
        leapTimer -= dt;
        featureCooldown -= dt;
        blockTimer -= dt;
        if (State is not (PlayerState.Grounded or PlayerState.Airborne)) takeoff = null;   // grabbed or climbing: no longer in a jump
        if (InCover && (State != PlayerState.Grounded || IsDead)) LeaveCover(IsDead ? "died" : "left the ground");

        switch (State)
        {
            case PlayerState.Grounded when InCover:
                UpdateCover(dt);
                break;
            case PlayerState.Grounded when coverRequested && TryEnterCover():
                break;
            case PlayerState.Grounded:
            case PlayerState.Airborne:
                if (leapHold != null) UpdateLeapFlight(dt);   // a leap between holds (PlayerTraversal.cs)
                else UpdateMovement(dt);
                break;
            case PlayerState.Hanging:
                UpdateHanging(dt);
                break;
            case PlayerState.ClimbingUp:
                UpdateClimbUp(dt);
                break;
            case PlayerState.OnPole:
                UpdatePole(dt);
                break;
            case PlayerState.Swinging:
                UpdateSwing(dt);
                break;
            case PlayerState.Vaulting:
                UpdateVault(dt);
                break;
        }

        // One-shot requests are consumed by the first physics step after the press.
        jumpRequested = false;
        dropRequested = false;
        coverRequested = false;

        // Lean into speeding up and slowing down (only used for drawing).
        var planar = new Vector3(Velocity.X, 0f, Velocity.Z);
        Vector3 accel = State is PlayerState.Grounded ? (planar - lastPlanarVelocity) / MathF.Max(dt, 1e-4f) : Vector3.Zero;
        lastPlanarVelocity = planar;
        Vector3 targetLean = accel / 60f * GameSettings.LeanAmount;   // full lean at 60 m/s² (the stick body's lean, as it was)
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
        // It stings, but it never kills: slipping into the river again and again shouldn't end in the death screen.
        float sting = GameSettings.FallBackCanKill ? GameSettings.FallBackDamage : MathF.Min(GameSettings.FallBackDamage, Health - 1f);
        if (sting > 0f) TakeDamage(sting);
        snapTimer = 0f;
        landingTimer = 0f;
        Position = PreviousPosition = safe;
        Velocity = Vector3.Zero;
        State = PlayerState.Airborne;
        Ledge = null;
        if (OnFeature != null) LeaveFeature(0f);
        FallBackFade = 1f;
        fallBackFreeze = GameSettings.FallBackFreeze;
        StoryLog.Add("Fell off: back on safe ground");
    }

    // The input's frame is the view's yaw less the soft follow's pan since these keys were pressed (camera.AutoTurned).
    // Holding a side key, the soft follow panned the view in behind him and "right" turned with it, so he ran a 5.5 m
    // circle for as long as it was held; now he runs straight the way pressed and the view comes round behind him. The
    // mouse, a script, a bot and the wall turn (which steers him along a wall he backs into) still steer at once.
    // Pressing, letting go or changing a key (a stick turned past about 15 degrees) reads the view afresh; so does aiming.
    float autoAtPress;
    Vector2 inputFor;   // the keys the frame was taken for (zero: none held)
    Vector3 WishDirection()
    {
        if (moveInput.LengthSquared() < 0.01f || inputFor.LengthSquared() < 0.01f || IsAiming
            || Vector2.Dot(Vector2.Normalize(moveInput), Vector2.Normalize(inputFor)) < 0.966f)
        {
            autoAtPress = camera.AutoTurned;
            inputFor = moveInput;
        }
        float yaw = camera.Yaw - (camera.AutoTurned - autoAtPress);
        var forward = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        var right = Vector3.Cross(forward, Vector3.UnitY);
        Vector3 wish = right * moveInput.X + forward * moveInput.Y;
        return wish.LengthSquared() > 1f ? Vector3.Normalize(wish) : wish;
    }

    /// <summary>How hard to brake, sliding along dir at speed without pushing (keys let go, or braking out of a reversal),
    /// so the slide never carries you over a drop: the normal rate, EdgeBrake with a drop within stopping distance, or
    /// enough to stop at once right at the lip.</summary>
    float CoastBrake(Vector3 dir, float speed, float rate, float dt)
    {
        if (DropAhead(dir, speed * dt + 0.05f)) return speed / dt;
        return DropAhead(dir, 0.2f + speed * speed / (2f * GameSettings.EdgeBrake)) ? MathF.Max(rate, GameSettings.EdgeBrake) : rate;
    }

    /// <summary>The tap carry's drop ray: more than about 1.9 m down, this far ahead. A wall in the way is no drop.</summary>
    bool DropAhead(Vector3 dir, float distance)
    {
        Vector3 knee = Position + new Vector3(0f, 0.5f, 0f);
        if (world.Raycast(knee, dir, distance, out _, out _, static c => c.Solid)) return false;
        return !world.Raycast(knee + dir * distance, -Vector3.UnitY, 2.36f, out _, out _, static c => c.Solid);
    }

    /// <summary>
    /// Aiming on the ground, the legs walk on real mocap for the way he's going against his facing (the crosshair's): the
    /// walk ahead, walk_back behind, a side-step either side, and a diagonal the two nearest blended by its angle, played
    /// in step on one shared cycle (lined up on the left foot coming down in each). He's moved by the planted feet: each
    /// clip's own pace as made at that moment (a side-step and the back-up lurch within each step), along its way,
    /// weighted (a diagonal on the nearer clip alone slid its feet 1.1 m/s). Returns the pace and sets the way
    /// (aimStepDir); AimMoveSpeed without the full-skeleton body.
    /// </summary>
    float AimStepPace(Vector3 wishDir, float wishAmount, bool grounded, float dt)
    {
        aimStepDir = null;
        float speed = new Vector2(Velocity.X, Velocity.Z).Length();
        bool moving = grounded && (wishAmount > 0.01f || speed > 0.3f);
        aimStepW = MathUtil.MoveTowardsF(aimStepW, moving ? 1f : 0f, dt / 0.15f);
        if (ClipBody is not FullBody body) return GameSettings.AimMoveSpeed;
        var facingDir = new Vector3(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));
        var leftDir = Vector3.Cross(Vector3.UnitY, facingDir);
        if (wishAmount > 0.01f)
        {
            float ahead = Vector3.Dot(wishDir, facingDir), leftward = Vector3.Dot(wishDir, leftDir);
            string along = ahead >= 0f ? "walk" : "walk_back", side = leftward >= 0f ? "strafe_left" : "strafe_right";
            float madeAlong = body.StepMade(along), madeSide = body.StepMade(side);
            if (madeAlong <= 0f || madeSide <= 0f) return GameSettings.AimMoveSpeed;
            // Weighted so the blend's planted feet go the stick's way: each clip by how much of the way is its, over its pace.
            float wa = MathF.Abs(ahead) / madeAlong, ws = MathF.Abs(leftward) / madeSide, sum = wa + ws;
            aimSteps[0] = (along, wa / sum); aimSteps[1] = (side, ws / sum);
        }
        // One cycle for both, at their own rates weighted; each carries the body at its pace there, scaled to that rate.
        float rate = 0f;
        foreach (var (c, w) in aimSteps) rate += w / body.StepLength(c);
        Vector3 v = Vector3.Zero;
        foreach (var (c, w) in aimSteps)
        {
            if (w <= 0f) continue;
            float pace = body.StepPace(c, body.StepTime(c, aimPhase));
            if (pace < 0f) return GameSettings.AimMoveSpeed;
            Vector3 way = c switch { "walk" => facingDir, "walk_back" => -facingDir, "strafe_left" => leftDir, _ => -leftDir };
            v += way * (w * pace * rate * body.StepLength(c));
        }
        float carry = v.Length();
        if (carry > 1e-3f) aimStepDir = v / carry;
        if (moving) aimPhase = (aimPhase + dt * rate * (carry > 0.05f ? MathF.Min(1f, speed / carry) : 1f)) % 1f;   // as far as the body has gone
        return carry;
    }
    readonly (string Clip, float W)[] aimSteps = { ("walk", 1f), ("strafe_left", 0f) };
    float aimPhase, aimStepW;
    Vector3? aimStepDir;   // the way the aiming steps carry him this frame
    (string Clip, float T, float W)[]? AimStep => IsAiming && State == PlayerState.Grounded && aimStepW > 0f && ClipBody is FullBody body
        ? aimSteps.Where(s => s.W > 0f).Select(s => (s.Clip, body.StepTime(s.Clip, aimPhase), s.W * aimStepW)).ToArray() : null;

    void UpdateMovement(float dt)
    {
        bool grounded = State == PlayerState.Grounded;
        if (!IsAiming) aimStepW = 0f;
        Vector3 wish = WishDirection();
        // A tap carries (the Roblox game's TapDistance): once you set off you go at least that far, even if the key is let
        // go at once. Not while aiming, not in the air, never on over an edge, given up after TapTime.
        bool carrying = false;
        if (wish.LengthSquared() > 0.01f) { tapFrom ??= Position; tapWish = wish; tapIdle = 0f; }
        else if (tapFrom is Vector3 from)
        {
            tapIdle += dt;
            carrying = grounded && !IsAiming && tapIdle < GameSettings.TapTime
                && new Vector2(Position.X - from.X, Position.Z - from.Z).Length() < GameSettings.TapDistance
                && world.Raycast(Position + Vector3.Normalize(tapWish) * 0.9f + new Vector3(0f, 0.5f, 0f), -Vector3.UnitY, 2.36f, out _, out _, static c => c.Solid);
            if (carrying) wish = tapWish; else tapFrom = null;
        }
        float wishAmount = MathF.Min(1f, wish.Length());
        Vector3 wishDir = wishAmount > 0.01f ? wish / wish.Length() : Vector3.Zero;
        Wish = wishDir * wishAmount;

        float topSpeed = IsAiming ? AimStepPace(wishDir, wishAmount, grounded, dt)
                       : runHeld ? GameSettings.RunSpeed
                       : walkToggled ? GameSettings.SlowWalkSpeed
                       : GameSettings.WalkSpeed;
        if (landingTimer > 0f) topSpeed *= GameSettings.LandingSpeedFactor;
        float targetSpeed = topSpeed * wishAmount;

        var planar = new Vector3(Velocity.X, 0f, Velocity.Z);
        float speed = planar.Length();
        bool pivoting = false;

        if (grounded)
        {
            // Momentum, like a real body: the speed builds from a strong first push that tapers into the jog, and runs
            // down over steps when you let go (longer from faster); the way you're going is a separate thing (below).
            if (wishAmount <= 0.01f)
            {
                // Never coasts over a drop (keys let go; holding a direction over an edge still runs off it).
                float rate = speed > 0.05f ? CoastBrake(planar / speed, speed, GameSettings.GroundDeceleration, dt) : GameSettings.GroundDeceleration;
                planar = MathUtil.MoveTowards(planar, Vector3.Zero, rate * dt);
            }
            else
            {
                // (Setting off, the way he faces: he goes along it as it comes round, never sideways or backward to it.)
                Vector3 dir = speed > 0.3f ? planar / speed : IsAiming ? wishDir : new Vector3(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));
                float angle = MathF.Acos(Math.Clamp(Vector3.Dot(dir, wishDir), -1f, 1f)) * 180f / MathF.PI;
                if (angle > GameSettings.PivotAngle && speed > 0.3f && (skidding || speed > GameSettings.WalkSpeed * 0.6f))
                {
                    // Reversing (or a hard turn) at speed: brake along the old way, plant, then push off the new way from
                    // a standstill (it used to flip round in 0.22 s).
                    pivoting = true;
                    speed = MathF.Max(0f, speed - CoastBrake(dir, speed, GameSettings.PivotDeceleration, dt) * dt);   // (never over an edge)
                    planar = dir * speed;
                }
                else
                {
                    // Steering: aiming, it goes the way the clips step (AimStepPace; the body faces the crosshair);
                    // facing where you run, it swings round, no faster than a body turns (in arcs at a run).
                    if (IsAiming) dir = aimStepDir ?? wishDir;
                    else
                    {
                        float turnRate = MathF.Min(MathUtil.Lerp(GameSettings.TurnSpeedSlow, GameSettings.TurnSpeedFast,
                                                   Math.Clamp(speed / GameSettings.RunSpeed, 0f, 1f)), GameSettings.TurnRate) * MathF.PI / 180f;
                        dir = RotateTowards(dir, wishDir, turnRate * dt);
                        // From a near-stand the push-off waits on the turn: turning on the spot to go back, it pushes off
                        // as he comes round past side-on (it set off backward while the body snapped round).
                        if (speed < GameSettings.WalkSpeed * 0.6f) targetSpeed *= MathF.Max(0f, Vector3.Dot(dir, wishDir));
                    }
                    float rate = targetSpeed > speed
                        ? MathF.Max(GameSettings.GroundAcceleration - GameSettings.AccelerationFalloff * speed, 2f)
                        : GameSettings.GroundDeceleration;
                    speed = MathUtil.MoveTowardsF(speed, targetSpeed, rate * dt);
                    planar = dir * speed;
                }
            }
        }
        else if (leapTimer > 0f)
        {
            // Mid-leap: the arc is set (so it lands where it was aimed).
        }
        else if (wishAmount > 0.01f)
        {
            // In the air you can steer, keeping the speed you jumped with; from a standing jump you can only drift (up to
            // AirControl of the ground pace), so steering never carries a jump further than before.
            planar = MathUtil.MoveTowards(planar, wishDir * MathF.Max(speed, targetSpeed * GameSettings.AirControl),
                                          GameSettings.AirAcceleration * dt);
        }
        else
        {
            planar = MathUtil.MoveTowards(planar, Vector3.Zero, GameSettings.AirDrag * dt);
        }
        Velocity.X = planar.X;
        Velocity.Z = planar.Z;
        skidding = pivoting;

        // Facing: toward the crosshair when aiming, else where you're going (standing, the way you stopped).
        if (IsAiming)
        {
            var (camForward, _) = camera.FlatBasis();
            facingYaw = MathUtil.LerpAngle(facingYaw, MathF.Atan2(camForward.X, camForward.Z), MathUtil.Damp(GameSettings.AimTurnSharpness, dt));
        }
        else if (leapTimer <= 0f || grounded)
        {
            // (Braking out of a reversal faces the way it's still going: turned to the stick, it stepped forward while
            // sliding backward. It turns once it's down to a walk.)
            Vector3 look = planar.LengthSquared() < 0.25f ? wishDir : Vector3.Normalize(planar);
            if (look.LengthSquared() > 0.001f)
            {
                // Eased in, but no faster than a person turns (TurnRate: a half turn in about 0.26 s; eased alone, a
                // half turn snapped round in two frames).
                float off = MathF.IEEERemainder(MathF.Atan2(look.X, look.Z) - facingYaw, MathF.Tau);
                float most = GameSettings.TurnRate * MathF.PI / 180f * dt;
                facingYaw += Math.Clamp(off * MathUtil.Damp(GameSettings.TurnSharpness, dt), -most, most);
            }
        }

        if (TryVault(wishDir, wishAmount, dt)) return;   // a low wall ahead: over it or onto it (PlayerVault.cs)

        // Jump (with coyote time and jump buffering for forgiving controls). Same height as always,
        // so every ledge that was reachable still is.
        if (jumpBufferTimer > 0f && (grounded || coyoteTimer > 0f) && landingTimer <= 0f)
        {
            Velocity.Y = GameSettings.JumpVelocity;
            float carry = GameSettings.JumpCarry * (runHeld && speed > GameSettings.WalkSpeed ? GameSettings.RunJumpBoost : 1f);
            takeoffSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            Velocity.X *= carry;
            Velocity.Z *= carry;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            grounded = false;
            State = PlayerState.Airborne;
            takeoff = Position;
        }

        // A jump from the ground falls under its own, stronger gravity (snappy); leaps, hops and plain falls keep Gravity.
        float baseGravity = takeoff != null && !grounded ? GameSettings.JumpGravity : GameSettings.Gravity;
        float gravity = baseGravity * (Velocity.Y < 0f && !grounded ? GameSettings.FallGravityMultiplier : 1f);
        // Hang time at the top of a jump (Uncharted's long, floaty leaps), and a pull toward a ledge in reach.
        if (!grounded && MathF.Abs(Velocity.Y) < GameSettings.ApexBand) gravity = baseGravity * GameSettings.ApexFloat;
        if (!grounded && !IsDead && leapTimer <= 0f && Velocity.Y < GameSettings.LedgeGrabMaxUpwardSpeed + 3f) LedgeAssist(dt);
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
        if (carrying && (hit.HitX || hit.HitZ)) tapFrom = null;   // a tap never carries you into a wall
        if (hit.HitX) Velocity.X = 0f;
        if (hit.HitZ) Velocity.Z = 0f;
        if (hit.HitCeiling && Velocity.Y > 0f) Velocity.Y = 0f;

        if (hit.Grounded)
        {
            float landSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            // A jump falls under the stronger JumpGravity, so it lands faster from the same height: judge it as the same drop.
            if (takeoff != null) fallSpeed *= MathF.Sqrt(GameSettings.Gravity / GameSettings.JumpGravity);
            if (State == PlayerState.Airborne && takeoff is Vector3 t0)
            {
                LastJumpDistance = new Vector2(Position.X - t0.X, Position.Z - t0.Z).Length();
                takeoff = null;
                // The jump's extra carry (JumpCarry, RunJumpBoost) is for the air: the feet land at the pace they left at
                // (a 7.8 m/s sprint jump flies at 12.4 and, with momentum on the ground, slid 5 m on after landing).
                float keep = MathF.Max(takeoffSpeed, GameSettings.RunSpeed * GameSettings.AirControl);   // (or a standing jump's drift)
                if (landSpeed > keep)
                {
                    Velocity.X *= keep / landSpeed;
                    Velocity.Z *= keep / landSpeed;
                }
            }
            if (State == PlayerState.Airborne && fallSpeed > GameSettings.LandingSoftSpeed && landSpeed > GameSettings.RollSpeed)
            {
                // Moving fast: roll out of it and keep going, like Drake.
                landSquash = 0.7f;
                Rolls++;
                Juice.HardLanding(0.15f);
            }
            else if (State == PlayerState.Airborne && fallSpeed > GameSettings.LandingSoftSpeed)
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
        // Pipes, ladders, bars and ropes: grabbed in the air; pipes and ladders also by walking into them.
        if (!IsDead && Features.Count > 0)
        {
            if (State == PlayerState.Airborne && regrabCooldown <= 0f) TryGrabFeature(fromGround: false);
            else if (State == PlayerState.Grounded && moveInput.Y > 0.5f) TryGrabFeature(fromGround: true);
        }
    }

    Vector3? takeoff;

    /// <summary>Mid-jump from the ground: the height jumped from (the camera holds it); null otherwise.</summary>
    public float? JumpTakeoffY => takeoff?.Y;

    /// <summary>How far (flat) the last jump from the ground carried, takeoff to landing.</summary>
    public float LastJumpDistance { get; private set; }

    /// <summary>How many times a hard landing was rolled out of (for the self-test).</summary>
    public int Rolls { get; private set; }

    /// <summary>
    /// Jump assist: in the air, heading for a ledge that's nearly in reach, drift toward the spot where
    /// the hands would catch it. Jumps that look like they should make it, do.
    /// </summary>
    void LedgeAssist(float dt)
    {
        Vector3 facing = Facing;
        Vector3 planar = new(Velocity.X, 0f, Velocity.Z);
        Vector3 heading = planar.LengthSquared() > 1f ? Vector3.Normalize(planar) : facing;
        float best = float.MaxValue;
        Vector3 pull = Vector3.Zero;
        foreach (var c in world.Colliders)
        {
            if (!c.Climbable || c.Fallen || Blocked(c)) continue;
            float rel = c.Bounds.Max.Y - Position.Y;
            if (rel < GameSettings.LedgeGrabMinHeight - 0.2f || rel > GameSettings.LedgeGrabMaxHeight + 0.6f) continue;
            // The nearest point of its top edge, flat.
            var b = c.Bounds;
            var near = new Vector3(Math.Clamp(Position.X, b.Min.X, b.Max.X), 0f, Math.Clamp(Position.Z, b.Min.Z, b.Max.Z));
            Vector3 to = near - new Vector3(Position.X, 0f, Position.Z);
            float d = to.Length();
            if (d < R + 0.05f || d > R + GameSettings.LedgeAssistRange) continue;
            Vector3 dir = to / d;
            if (Vector3.Dot(dir, heading) < 0.75f || Vector3.Dot(dir, facing) < 0.5f) continue;
            if (d < best) { best = d; pull = dir; }
        }
        if (best == float.MaxValue) return;
        Velocity.X += pull.X * GameSettings.LedgeAssist * dt;
        Velocity.Z += pull.Z * GameSettings.LedgeAssist * dt;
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

        // Only worth it if it actually got further than walking into the step did. The margin must be tiny: stopped
        // against a step, one physics step from standstill moves only ~2 mm (30 m/s2 x (1/120 s)^2), and a 5 mm margin
        // left the player stuck at the foot of every low step for good (found by Tests/PlayerTests).
        float normal = new Vector2(Position.X - from.X, Position.Z - from.Z).Length();
        float stepped = new Vector2(p.X - from.X, p.Z - from.Z).Length();
        if (stepped <= normal + 0.0005f) return false;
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
        climbHold = 0f;
        Position = PreviousPosition = hangPos;   // snapOffset alone carries the glide; a stale PreviousPosition doubled it (a frame inside the wall)
        Velocity = Vector3.Zero;
        facingYaw = MathF.Atan2(-normal.X, -normal.Z);
        coyoteTimer = 0f;
        jumpBufferTimer = 0f;
        State = PlayerState.Hanging;
        // A top too low to hang from (the feet would be in the floor under it): straight on up, the pull-up from where
        // it has as far left to rise (no room up there: no catch).
        if (lowCatch > 0.15f && !TryStartClimbUp(fromLow: true)) { blockedLedge = Ledge; blockTimer = GameSettings.SameLedgeBlock; LetGo(Vector3.Zero, GameSettings.LedgeRegrabCooldown); }
    }

    float lowCatch;   // FindLedge's pick hangs this far up off the floor under it (LowCatch; a few cm: just hangs, toes down)

    /// <summary>A hang whose feet would be in a floor just under it, lifted onto that floor (up to 0.75 m): the top is
    /// lower than the hang's 2.18 m (a 1.5-2.2 m wall), caught and climbed straight over.</summary>
    float LowCatch(ref Vector3 hang)
    {
        if (!world.Raycast(hang + new Vector3(0f, H, 0f), -Vector3.UnitY, H + 0.1f, out float d, out _, static c => c.Solid)) return 0f;
        float lift = H - d + PhysicsWorld.Skin;
        if (lift <= 0f || lift > 0.75f || !world.IsBoxFree(hang + new Vector3(0f, lift, 0f), R, H)) return 0f;
        hang.Y += lift;
        return lift;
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
            if (!c.Climbable || Blocked(c)) continue;

            float top = c.Bounds.Max.Y;
            float rel = top - Position.Y;
            if (rel < GameSettings.LedgeGrabMinHeight || rel > GameSettings.LedgeGrabMaxHeight) continue;

            // Probe from the middle of the body forward, just under the ledge top
            // (a lip sticks out of its wall, so it can be right above us).
            // The middle and 2 cm either side, so a seam between two wall tops (flush or a hair apart) isn't a hole.
            bool touching = false;
            Vector3 side = new(-facing.Z, 0f, facing.X);
            for (int i = 0; i < 18 && !touching; i++)
            {
                float d = (R + 0.05f + GameSettings.LedgeGrabReach) * (i / 3 / 5f);
                Vector3 probe = Position + facing * d + side * (0.02f * (i % 3 - 1));
                probe.Y = top - 0.05f;
                touching = c.Bounds.Contains(probe);
            }
            if (!touching) continue;

            // Debug drawing: each ledge in reach, and why it wasn't taken.
            Vector3 label = new(Math.Clamp(Position.X, c.Bounds.Min.X, c.Bounds.Max.X), top + 0.15f, Math.Clamp(Position.Z, c.Bounds.Min.Z, c.Bounds.Max.Z));
            Vector3 normal = c.LedgeNormal != Vector3.Zero ? c.LedgeNormal : c.Bounds.SideFaceNormal(Position);
            // Right under a ledge that juts out over its wall (the boat's roof band), the feet are inside its footprint:
            // take the face we're looking at, so a standing jump at the wall still catches it.
            if (normal == Vector3.Zero && Position.Y + H <= c.Bounds.Min.Y + 0.1f)
                normal = MathF.Abs(facing.X) > MathF.Abs(facing.Z) ? new Vector3(-MathF.Sign(facing.X), 0f, 0f) : new Vector3(0f, 0f, -MathF.Sign(facing.Z));
            if (normal == Vector3.Zero) { DebugDraw.Text(label, "grab: inside it", DebugDraw.Bad); continue; }
            if (Vector3.Dot(facing, -normal) < 0.5f) { DebugDraw.Text(label, "grab: not facing it", DebugDraw.Bad); continue; } // must be facing the wall

            Vector3 hang = HangPosition(c, normal, Position);
            // On a seam the top carries on into the next box: no edge margin pulls the hang off it onto this one.
            Vector3 onSeam = normal.X != 0f ? hang with { Z = Position.Z } : hang with { X = Position.X };
            if (onSeam != hang && TopCarriesOn(c, normal, onSeam)) hang = onSeam;
            float low = world.IsBoxFree(hang, R, H) ? 0f : LowCatch(ref hang);
            if (!world.IsBoxFree(hang, R, H)) { DebugDraw.Box(Aabb.FromFeet(hang, R, H), DebugDraw.Bad); DebugDraw.Text(label, "grab: no room to hang", DebugDraw.Bad); continue; }
            DebugDraw.Box(Aabb.FromFeet(hang, R, H), DebugDraw.Good);

            float score = MathF.Abs(rel - GameSettings.HangHandHeight);
            if (c.LedgeNormal != Vector3.Zero) score -= GameSettings.LipPreference;   // hands on the stone lip, not the bare wall
            if (score < bestScore)
            {
                bestScore = score;
                best = c;
                bestNormal = normal;
                bestHang = hang;
                lowCatch = low;
            }
        }
        return best != null;
    }

    /// <summary>Another climbable box carries c's top on past its end toward p (same height, same face, meeting it
    /// flush or up to 2 cm apart): p, within c's edge margin, is by a seam, not at an end.</summary>
    bool TopCarriesOn(Collider c, Vector3 n, Vector3 p)
    {
        Aabb cb = c.Bounds;
        float plane = FacePlane(cb, n), px = n.X != 0f ? p.Z : p.X, mid = n.X != 0f ? (cb.Min.Z + cb.Max.Z) / 2f : (cb.Min.X + cb.Max.X) / 2f;
        float x = px > mid ? (n.X != 0f ? cb.Max.Z : cb.Max.X) + 0.03f : (n.X != 0f ? cb.Min.Z : cb.Min.X) - 0.03f;   // just past that end
        foreach (var o in world.Colliders)
        {
            if (o == c || !o.Climbable || o.Fallen || Blocked(o)) continue;
            var b = o.Bounds;
            if (MathF.Abs(b.Max.Y - c.Bounds.Max.Y) > GameSettings.ShimmyStepTolerance || MathF.Abs(FacePlane(b, n) - plane) > 0.15f) continue;
            float lo = n.X != 0f ? b.Min.Z : b.Min.X, hi = n.X != 0f ? b.Max.Z : b.Max.X;
            if (x >= lo - 0.01f && x <= hi) return true;
        }
        return false;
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

    // Hanging (shimmy, corners, steps, leaps, drop): UpdateHanging is in PlayerTraversal.cs.

    void LetGo(Vector3 velocity, float cooldown)
    {
        State = PlayerState.Airborne;
        Ledge = null;
        Velocity = velocity;
        regrabCooldown = cooldown;
        jumpBufferTimer = 0f;
        coyoteTimer = 0f;
    }

    bool TryStartClimbUp(bool fromLow = false)
    {
        if (Ledge == null) return false;

        float lip = Ledge.LedgeNormal != Vector3.Zero ? GameSettings.LipDepth : 0f;   // reach over the lip onto the wall
        Vector3 end = Position - ledgeNormal * (2f * R + PhysicsWorld.Skin * 2f + GameSettings.ClimbUpInset + lip);
        end.Y = Ledge.Bounds.Max.Y + PhysicsWorld.Skin;
        // No room straight in (a post, an invisible blocker at the edge): stand up a little along the edge instead.
        Vector3 along = Vector3.Cross(ledgeNormal, Vector3.UnitY);
        float[] nudges = { 0f, 0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f, 0.4f, -0.4f };
        int free = Array.FindIndex(nudges, s => world.IsBoxFree(end + along * s, R, H));
        if (free < 0) return false;
        end += along * nudges[free];

        climbStart = Position;
        climbEnd = end;
        BeginClimbUp(fromLow ? -1f : GameSettings.ClimbUpClipStart);
        return true;
    }

    void UpdateClimbUp(float dt)
    {
        climbTimer += dt;
        float t = Math.Clamp(climbTimer / climbDuration, 0f, 1f);

        // Pull up first, then step forward onto the ledge: as the clip's hips go (no body drawn: a code curve).
        var (up, forward) = ClimbUpProgress(t);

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

        // Blob shadow straight down, in the air only (it makes jumps easier to judge; on the ground the real shadow
        // is enough and a hard disk looked dated). Soft-edged rings, fading as the drop gets longer.
        Vector3 center = feet + new Vector3(0f, H * 0.5f, 0f);
        if (State is PlayerState.Airborne or PlayerState.Vaulting && world.Raycast(center, -Vector3.UnitY, 60f, out float groundDist, out _, static c => c.Solid))
        {
            Vector3 shadowPos = new(center.X, center.Y - groundDist + 0.01f, center.Z);
            float fade = Math.Clamp(1f - (groundDist - H * 0.5f) / 14f, 0.25f, 1f);
            for (int ring = 0; ring < 3; ring++)
                DrawCylinder(shadowPos + new Vector3(0f, ring * 0.002f, 0f), R * (1.3f - ring * 0.3f), R * (1.3f - ring * 0.3f), 0.01f, 20,
                             new Color((byte)0, (byte)0, (byte)0, (byte)(24 * fade)));
        }

        DrawSwingRope(feet);
        // Draw3D runs twice a frame (the sun's shadow pass, then the screen): the body steps on once a frame, or every
        // clip plays at double speed and the feet slide.
        float animDt = Clock.Frame != animFrame ? Clock.Delta * Juice.TimeScale : 0f;
        animFrame = Clock.Frame;
        rig.Animate(BodyInput(feet), animDt);
        bool rifle = GunLength > 0.45f;
        full = ClipBody;
        heldGun = null; GunUp = null;
        if (animDt > 0f) ClimbClip = "";
        if (full != null && !IsDead && State is PlayerState.Grounded or PlayerState.Airborne)
        {
            Vector3 aim = Vector3.Normalize(AimDir);
            // A leap between holds: drawn as near the wall as the hangs at both ends are (no lurch out and back in).
            if (leapHold is Hold lh && leapTotal > 0f)
                feet -= Vector3.Lerp(ledgeNormal, lh.N, MathUtil.SmoothStep(leapT / leapTotal)) * HangInset(full);
            full.Draw(feet, facingYaw, Velocity, State == PlayerState.Grounded, animDt,
                      GunOut ? aim : null, rifle ? "rifle_aim" : "pistol_aim", GunCycle, steps: CoverSideStep ?? AimStep,
                      upper: Leaping ? "ledge_hang" : null);   // a leap between holds: the arms stay up for the next hold
            if (GunOut) { heldGun = full.HeldGun; GunUp = full.HeldUp; }   // in his hands where the grip fit holds it
        }
        else if (full != null && !IsDead && DrawClimb(full, feet, animDt)) { }   // hanging, the pull-up, ladders, pipes: the climbing mocap
        else if (full != null) full.DrawPosed(rig, feet, facingYaw, Color.White, GameSettings.CharacterRim, animDt);   // bars, ropes, the vault, dead: the rig's pose, same body
        else if (SkinnedBody.Get("explorer") is SkinnedBody body) body.Draw(rig);
        else rig.Draw(CharacterLook.Explorer);       // the simple body if the model is missing
    }

    // ---------------------------------------------------------------- the body (brain -> body)

    readonly CharacterRig rig = new(H);
    int animFrame = -1;          // the Clock.Frame the body last stepped on (see Draw3D)
    /// <summary>Which full-skeleton body draws the player (scenarios: "body wade_full" films Wade on the player's moves).</summary>
    public string BodyModel = "explorer_full";
    string fullBodyOf = "explorer_full";
    FullBody? fullBody, full;   // the full-skeleton body; full: when it drew the player this frame (GameSettings.FullSkeleton)

    /// <summary>The full-skeleton body's clips, for play code as well as drawing: the climb-up, wall climbs, ladders, the
    /// clamber, cover steps and aim steps all move as their clips do. Loaded here, never only by drawing: with drawing off
    /// (the learning bots' gym) every one of them fell back to its code curve, so a bot's run and its replay (drawn) went
    /// differently. Not without a window (unit tests have no GPU to load a model): there the code curves stand in.</summary>
    FullBody? ClipBody
    {
        get
        {
            if (fullBodyOf != BodyModel) { fullBody = null; fullBodyOf = BodyModel; }
            if (!GameSettings.FullSkeleton) return null;
            return fullBody ??= IsWindowReady() ? FullBody.For(BodyModel) : null;
        }
    }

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
                PlayerState.OnPole => CharacterMotion.PoleClimb,
                PlayerState.Swinging => CharacterMotion.Swing,
                PlayerState.Airborne or PlayerState.Vaulting => CharacterMotion.Air,
                _ => CharacterMotion.Stand,
            },
        };
        if (State == PlayerState.Vaulting) c.Velocity.Y = MathF.Max(c.Velocity.Y, -2f);   // coming down the far side isn't a fall (no arms flung up)
        if (State == PlayerState.Vaulting && vaultTimer < vaultDuration * 0.6f)
        {
            // A hand (both, for a mantle) planted on the top as you go over.
            Vector3 side = Vector3.Normalize(Vector3.Cross(vaultDir, Vector3.UnitY));
            c.RightHand = vaultPlant + side * 0.14f + new Vector3(0f, 0.02f, 0f);
            c.LeftHand = vaultPlant - side * 0.14f + new Vector3(0f, 0.02f, 0f);
        }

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
            c.ClimbT = Math.Clamp(climbTimer / climbDuration, 0f, 1f);
            c.ClimbEnd = climbEnd;
        }

        if (State == PlayerState.OnPole && OnFeature is { } pole)
        {
            // Hands and feet on the pipe / ladder, in front of the body.
            var pc = pole.Bounds.Center;
            Vector3 axis = pole.Kind == ClimbFeature.Kinds.Ladder ? feet - poleNormal * (R + PhysicsWorld.Skin * 4f + GameSettings.PoleGap + pole.HalfThick * 0.5f)
                                                                   : new Vector3(pc.X, feet.Y, pc.Z) + poleNormal * pole.HalfThick;
            c.Grip = new Vector3(axis.X, feet.Y + GameSettings.PoleHandHeight - 0.1f, axis.Z);
            c.WallNormal = poleNormal;
            c.ClimbT = poleClimbPhase;
            c.Shimmy = pole.Kind == ClimbFeature.Kinds.Ladder ? 1f : 0f;
        }
        if (State == PlayerState.Swinging)
        {
            c.Grip = feet + (SwingHands() - SwingFeet());
            c.WallNormal = -swingDir;
            c.ClimbT = swingAngle;
        }

        if (GunOut && CanUseWeapons)
        {
            // Both hands on the gun, elbows down.
            var (back, aim) = GunPose(feet);
            (c.RightHand, c.LeftHand) = GunLength > 0.45f ? GunModels.RifleHands(back, aim) : GunModels.PistolHands(back, aim, Right);
            c.GunHold = true;
        }
        return c;
    }

    /// <summary>
    /// Where the gun is drawn and held: its back end and the way it points. A pistol is out in both hands at chest
    /// height, arms nearly straight; a rifle's butt sits in the right shoulder. Shots still start at MuzzlePosition
    /// (inside the drawn barrel). Held back at the muzzle point, the hand was 0.3 m from the shoulder: the arm folded,
    /// the elbow stuck out like a wing and the gun was hidden against the chest.
    /// </summary>
    public (Vector3 Back, Vector3 Aim) GunPose(Vector3 feet) => GunLength > 0.45f
        ? (feet + new Vector3(0f, 1.4f, 0f) + Right * 0.1f + Facing * 0.06f, Facing)
        : (feet + new Vector3(0f, 1.38f, 0f) + Right * 0.12f + Facing * 0.43f, Facing);

    /// <summary>Where the gun was last drawn: in the full-skeleton body's right hand when it held the pistol
    /// (GameSettings.FullSkeleton), else GunPose. The flash and tracer come out of this barrel.</summary>
    public (Vector3 Back, Vector3 Aim) DrawnGun(Vector3 feet) => heldGun ?? GunPose(feet);

    /// <summary>The middle of the drawn body's two fists, as last drawn (scenarios: close-ups of the hands on a hold).</summary>
    public Vector3? DrawnHands => full?.Fists() is var (r, l) ? (r + l) * 0.5f : null;
    (Vector3 Back, Vector3 Aim)? heldGun;
    /// <summary>The held gun's up, when the hand cants it (FullBody.HeldUp); null: level.</summary>
    public Vector3? GunUp;

    /// <summary>Where the camera aims (set by PlayerShooting): the full-skeleton body points the pistol along it.</summary>
    public Vector3 AimDir = Vector3.UnitZ;

    /// <summary>Set by PlayerShooting: seconds since the last shot, and whether the magazine is empty.</summary>
    public float GunCycle = 10f;
    public bool GunEmpty;
    /// <summary>How far back the pistol's slide / the AK's bolt is (0..1): it slams back on the shot and returns;
    /// a pistol's slide stays locked back on an empty magazine until the reload.</summary>
    public float SlideBack => GunLength <= 0.45f && GunEmpty && GunCycle > CycleBack ? 1f
        : GunCycle < CycleBack ? GunCycle / CycleBack : MathF.Max(0f, 1f - (GunCycle - CycleBack) / CycleReturn);
    public float TriggerPull => GunCycle < 0.07f ? 1f : 0f;
    const float CycleBack = 0.02f, CycleReturn = 0.05f;
}
