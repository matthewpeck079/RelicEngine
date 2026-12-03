using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A thing to climb or swing on that isn't a ledge: drainpipes and ladders (climb up and down, jump off),
/// swing bars and hanging ropes (swing, jump off at the right moment). They're level boxes with a Style
/// of "pipe", "ladder", "bar" or "rope" (see LevelDrawing for how they look).
/// </summary>
public sealed class ClimbFeature
{
    public enum Kinds { Pipe, Ladder, Bar, Rope }

    public required Kinds Kind;
    public required Collider Collider;
    public Aabb Bounds => Collider.Bounds;
    public bool Gone => Collider.Fallen;

    /// <summary>Pipes and ladders are climbed up and down; bars and ropes are swung on.</summary>
    public bool Vertical => Kind is Kinds.Pipe or Kinds.Ladder;

    public static readonly string[] Styles = { "pipe", "ladder", "bar", "rope" };

    public static ClimbFeature? From(Collider c) => c.Style switch
    {
        "pipe" => new ClimbFeature { Kind = Kinds.Pipe, Collider = c },
        "ladder" => new ClimbFeature { Kind = Kinds.Ladder, Collider = c },
        "bar" => new ClimbFeature { Kind = Kinds.Bar, Collider = c },
        "rope" => new ClimbFeature { Kind = Kinds.Rope, Collider = c },
        _ => null,
    };

    /// <summary>For a bar: the long horizontal axis (X or Z).</summary>
    public Vector3 BarAxis => Bounds.Size.X >= Bounds.Size.Z ? Vector3.UnitX : Vector3.UnitZ;

    /// <summary>For a ladder: the axis it's thin along (it's climbed from one side or the other of this).</summary>
    public Vector3 LadderNormalAxis => Bounds.Size.X < Bounds.Size.Z ? Vector3.UnitX : Vector3.UnitZ;

    /// <summary>Half its thickness in the direction it's climbed from.</summary>
    public float HalfThick => Kind == Kinds.Ladder
        ? (LadderNormalAxis.X != 0f ? Bounds.Size.X : Bounds.Size.Z) / 2f
        : MathF.Min(Bounds.Size.X, Bounds.Size.Z) / 2f;
}

/// <summary>
/// Uncharted-style moves beyond ledges: leaping sideways or backwards off a ledge, climbing pipes and
/// ladders, swinging on bars and ropes. All the numbers are in GameSettings ("Traversal").
/// </summary>
public sealed partial class Player
{
    /// <summary>The level's pipes, ladders, bars and ropes (GameScene fills this).</summary>
    public readonly List<ClimbFeature> Features = new();

    /// <summary>What the player is on right now (a pipe, a ladder, a bar or a rope), if anything.</summary>
    public ClimbFeature? OnFeature { get; private set; }

    // While leaping: the body keeps facing the way it jumped and doesn't steer (so the arc lands on the ledge).
    float leapTimer;
    ClimbFeature? lastFeature;
    float featureCooldown;

    // Pipes and ladders
    Vector3 poleNormal;   // out of the pipe / ladder, toward the player
    float poleClimbPhase, poleSpeed;

    // Bars and ropes: a pendulum in the plane of swingDir
    Vector3 swingPivot, swingDir;
    float swingAngle, swingSpeed, ropeLength, swingLength;

    /// <summary>How many leaps (side / back) have been made, for the self-test.</summary>
    public int Leaps { get; private set; }

    // ---------------------------------------------------------------- leaping off ledges

    /// <summary>Jump while hanging, with a direction: sideways or away from the wall. True if it leapt.</summary>
    bool TryLeapFromHang()
    {
        Vector3 wish = WishDirection();
        if (wish.LengthSquared() < 0.25f) return false;
        Vector3 right = Vector3.Cross(-ledgeNormal, Vector3.UnitY);
        float side = Vector3.Dot(wish, right), back = Vector3.Dot(wish, ledgeNormal);
        if (back > 0.55f && back >= MathF.Abs(side))
        {
            LeapBack(ledgeNormal);
            return true;
        }
        if (MathF.Abs(side) > 0.55f)
        {
            LeapSide(right * MathF.Sign(side), -ledgeNormal);
            return true;
        }
        return false;
    }

    void LeapSide(Vector3 dir, Vector3 face)
    {
        LetGo(dir * GameSettings.PoleSideJump + new Vector3(0f, GameSettings.PoleSideJumpUp, 0f), GameSettings.LedgeHopRegrabDelay);
        FaceDirection(face);
        leapTimer = GameSettings.LeapLockTime;
        Leaps++;
    }

    void LeapBack(Vector3 away)
    {
        LetGo(away * GameSettings.EjectOut + new Vector3(0f, GameSettings.EjectUp, 0f), GameSettings.LedgeHopRegrabDelay);
        FaceDirection(away);   // turn round in the air to grab what's behind
        leapTimer = GameSettings.LeapLockTime;
        Leaps++;
    }

    // ---------------------------------------------------------------- grabbing pipes, ladders, bars, ropes

    /// <summary>In the air (or walking into a pipe or ladder): grab whatever climbable thing is in reach.</summary>
    bool TryGrabFeature(bool fromGround)
    {
        Vector3 hands = Position + new Vector3(0f, GameSettings.HangHandHeight, 0f);
        foreach (var f in Features)
        {
            if (f.Gone || (f == lastFeature && featureCooldown > 0f)) continue;
            var b = f.Bounds;
            Vector3 c = b.Center;
            if (f.Vertical)
            {
                // Hands on it, and the body beside it.
                if (!fromGround && (hands.Y < b.Min.Y + 0.4f || hands.Y > b.Max.Y + 0.15f)) continue;
                if (fromGround && (Position.Y < b.Min.Y - 0.3f || Position.Y > b.Max.Y - 1.2f)) continue;
                Vector3 to = new(Position.X - c.X, 0f, Position.Z - c.Z);
                Vector3 n;
                if (f.Kind == ClimbFeature.Kinds.Ladder)
                {
                    Vector3 axis = f.LadderNormalAxis, along = new(axis.Z, 0f, axis.X);
                    float halfWidth = MathF.Abs(Vector3.Dot(b.Size, along)) / 2f;
                    if (MathF.Abs(Vector3.Dot(to, along)) > halfWidth + 0.1f) continue;
                    float s = Vector3.Dot(to, axis);
                    n = axis * (s >= 0f ? 1f : -1f);
                    if (MathF.Abs(s) > f.HalfThick + R + (fromGround ? 0.25f : 0.5f)) continue;
                }
                else
                {
                    float d = to.Length();
                    if (d > f.HalfThick + R + (fromGround ? 0.25f : 0.5f)) continue;
                    n = d > 1e-3f ? to / d : -Facing;
                }
                // Heading toward it (or facing it).
                Vector3 toward = -n;
                if (Vector3.Dot(Facing, toward) < 0.2f && Vector3.Dot(new Vector3(Velocity.X, 0, Velocity.Z), toward) < 0.5f) continue;
                if (fromGround && Vector3.Dot(WishDirection(), toward) < 0.6f) continue;
                AttachPole(f, n);
                return true;
            }
            else
            {
                if (!fromGround && Velocity.Y > GameSettings.LedgeGrabMaxUpwardSpeed + 1.5f) continue;
                if (fromGround) continue;   // bars and ropes are jumped to
                if (f.Kind == ClimbFeature.Kinds.Bar)
                {
                    Vector3 axis = f.BarAxis;
                    float halfLen = MathF.Abs(Vector3.Dot(b.Size, axis)) / 2f;
                    Vector3 rel = hands - c;
                    if (MathF.Abs(Vector3.Dot(rel, axis)) > halfLen - 0.15f) continue;
                    Vector3 perp = rel - axis * Vector3.Dot(rel, axis);
                    if (perp.Length() > GameSettings.SwingGrabReach) continue;
                    Vector3 pivot = c + axis * Vector3.Dot(rel, axis);
                    AttachSwing(f, pivot, 0f);
                    return true;
                }
                else
                {
                    var anchor = new Vector3(c.X, b.Max.Y, c.Z);
                    float flat = new Vector2(hands.X - c.X, hands.Z - c.Z).Length();
                    if (flat > GameSettings.SwingGrabReach) continue;
                    if (hands.Y < b.Min.Y || hands.Y > b.Max.Y - 0.6f) continue;
                    AttachSwing(f, anchor, MathF.Max(0.6f, anchor.Y - hands.Y));
                    return true;
                }
            }
        }
        return false;
    }

    void AttachPole(ClimbFeature f, Vector3 n)
    {
        OnFeature = f;
        poleNormal = n;
        var b = f.Bounds;
        float y = Math.Clamp(Position.Y, b.Min.Y - 0.05f, b.Max.Y - GameSettings.HangHandHeight + 0.15f);
        Vector3 feet = PoleFeet(f, y);
        if (!world.IsBoxFree(feet, R, H)) { OnFeature = null; return; }
        snapOffset = Position - feet;
        snapTimer = snapOffset.LengthSquared() < 1.5f ? GameSettings.GrabSnapTime : 0f;
        Position = feet;
        Velocity = Vector3.Zero;
        FaceDirection(-n);
        poleSpeed = 0f;
        State = PlayerState.OnPole;
        StoryLog.Add($"Grabbed a {f.Kind.ToString().ToLowerInvariant()}");
    }

    Vector3 PoleFeet(ClimbFeature f, float y)
    {
        var c = f.Bounds.Center;
        Vector3 axisPoint = f.Kind == ClimbFeature.Kinds.Ladder
            ? new Vector3(Position.X, 0f, Position.Z) - poleNormal * Vector3.Dot(new Vector3(Position.X - c.X, 0f, Position.Z - c.Z), poleNormal)
            : new Vector3(c.X, 0f, c.Z);
        Vector3 p = axisPoint + poleNormal * (f.HalfThick + R + PhysicsWorld.Skin * 4f + GameSettings.PoleGap);
        return new Vector3(p.X, y, p.Z);
    }

    void AttachSwing(ClimbFeature f, Vector3 pivot, float rope)
    {
        OnFeature = f;
        swingPivot = pivot;
        ropeLength = rope;
        swingLength = rope + GameSettings.SwingBodyLength;
        // Swing the way we were going (across a bar: never along it).
        Vector3 v = new(Velocity.X, 0f, Velocity.Z);
        if (f.Kind == ClimbFeature.Kinds.Bar) v -= f.BarAxis * Vector3.Dot(v, f.BarAxis);
        Vector3 dir = v.LengthSquared() > 0.25f ? Vector3.Normalize(v) : Facing;
        if (f.Kind == ClimbFeature.Kinds.Bar)
        {
            dir -= f.BarAxis * Vector3.Dot(dir, f.BarAxis);
            dir = dir.LengthSquared() > 1e-4f ? Vector3.Normalize(dir) : Vector3.Cross(f.BarAxis, Vector3.UnitY);
        }
        swingDir = dir;
        // Start where the body is (angle from straight down) moving as fast as it was.
        Vector3 hands = Position + new Vector3(0f, GameSettings.HangHandHeight, 0f);
        Vector3 fromPivot = hands - pivot;
        float sideways = Vector3.Dot(fromPivot, swingDir);
        swingAngle = rope > 0f ? Math.Clamp(MathF.Asin(Math.Clamp(sideways / MathF.Max(rope, 0.1f), -0.9f, 0.9f)), -0.9f, 0.9f) : 0f;
        swingSpeed = Math.Clamp(Vector3.Dot(Velocity, swingDir) / swingLength, -2.5f, 2.5f);
        FaceDirection(swingDir);
        Velocity = Vector3.Zero;
        if (f.Kind == ClimbFeature.Kinds.Rope) f.Collider.Visible = false;   // the player draws the swinging rope
        Position = SwingFeet();
        State = PlayerState.Swinging;
        StoryLog.Add($"Grabbed a {(f.Kind == ClimbFeature.Kinds.Rope ? "rope" : "bar")}");
    }

    Vector3 SwingHands() => swingPivot + (swingDir * MathF.Sin(swingAngle) - Vector3.UnitY * MathF.Cos(swingAngle)) * ropeLength;

    Vector3 SwingFeet()
    {
        Vector3 down = swingDir * MathF.Sin(swingAngle) - Vector3.UnitY * MathF.Cos(swingAngle);
        return SwingHands() + down * GameSettings.HangHandHeight;
    }

    void LeaveFeature(float cooldown)
    {
        if (OnFeature is { Kind: ClimbFeature.Kinds.Rope } rope && !rope.Gone) rope.Collider.Visible = true;
        lastFeature = OnFeature;
        featureCooldown = cooldown;
        OnFeature = null;
    }

    // ---------------------------------------------------------------- on a pipe or ladder

    void UpdatePole(float dt)
    {
        var f = OnFeature;
        if (f == null || f.Gone) { LeaveFeature(0.2f); State = PlayerState.Airborne; Velocity = Vector3.Zero; return; }
        var b = f.Bounds;
        float top = b.Max.Y - GameSettings.HangHandHeight + 0.15f;

        if (dropRequested)
        {
            LeaveFeature(GameSettings.LedgeRegrabCooldown);
            State = PlayerState.Airborne;
            Velocity = poleNormal * 0.8f;
            return;
        }
        if (jumpRequested)
        {
            Vector3 wish = WishDirection();
            Vector3 right = Vector3.Cross(-poleNormal, Vector3.UnitY);
            float side = Vector3.Dot(wish, right), back = Vector3.Dot(wish, poleNormal);
            LeaveFeature(GameSettings.LeapLockTime + 0.1f);
            State = PlayerState.Airborne;
            regrabCooldown = GameSettings.LedgeHopRegrabDelay;
            if (back > 0.55f && back >= MathF.Abs(side))
            {
                // Kick off backwards (the Roblox climber's pole kick-off is its wall kick-off).
                Velocity = poleNormal * GameSettings.EjectOut + new Vector3(0f, GameSettings.EjectUp, 0f);
                FaceDirection(poleNormal);
            }
            else if (MathF.Abs(side) > 0.55f)
                Velocity = right * MathF.Sign(side) * GameSettings.PoleSideJump + poleNormal * 1.07f + new Vector3(0f, GameSettings.PoleSideJumpUp, 0f);
            else
            {
                // Straight up: a quick hop up the pipe (it's grabbed again higher up), or to a ledge above.
                Velocity = new Vector3(0f, GameSettings.PoleHopVelocity, 0f) - poleNormal * 0.3f;
                featureCooldown = 0.18f;
            }
            leapTimer = GameSettings.LeapLockTime;
            Leaps++;
            return;
        }

        // Up and down (W / S, or the stick).
        float wantSpeed = moveInput.Y > 0.2f ? GameSettings.PoleClimbSpeed * moveInput.Y
                        : moveInput.Y < -0.2f ? GameSettings.PoleSlideSpeed * moveInput.Y : 0f;
        poleSpeed = MathUtil.MoveTowardsF(poleSpeed, wantSpeed, 14f * dt);
        float y = Position.Y + poleSpeed * dt;

        if (y >= top)
        {
            y = top;
            poleSpeed = MathF.Max(0f, poleSpeed) * 0f;
            // At the top, pushing up: climb off onto what's there (the top of a ladder, a roof).
            if (moveInput.Y > 0.5f && TryClimbOffTop(f)) return;
        }
        if (poleSpeed < 0f && (y <= b.Min.Y - 0.05f || world.Raycast(Position + new Vector3(0, 0.1f, 0), -Vector3.UnitY, 0.15f - poleSpeed * dt, out _, out _, c => c.Solid)))
        {
            // Slid to the bottom: stand there.
            LeaveFeature(0.4f);
            State = PlayerState.Airborne;
            Velocity = Vector3.Zero;
            return;
        }
        Vector3 next = PoleFeet(f, y);
        if (world.IsBoxFree(next, R, H)) Position = next;
        else poleSpeed = 0f;
        poleClimbPhase += poleSpeed * dt * 3.2f;
        // Sideways on a ladder (A / D), like a shimmy.
        if (f.Kind == ClimbFeature.Kinds.Ladder && MathF.Abs(moveInput.X) > 0.3f)
        {
            Vector3 along = Vector3.Cross(-poleNormal, Vector3.UnitY);
            Vector3 c = b.Center;
            float halfWidth = MathF.Abs(Vector3.Dot(b.Size, new Vector3(MathF.Abs(along.X), 0, MathF.Abs(along.Z)))) / 2f - R * 0.6f;
            Vector3 moved = Position + along * moveInput.X * GameSettings.ShimmySpeed * 0.6f * dt;
            float off = Vector3.Dot(new Vector3(moved.X - c.X, 0f, moved.Z - c.Z), along);
            if (MathF.Abs(off) <= MathF.Max(0f, halfWidth) && world.IsBoxFree(moved, R, H)) Position = moved;
        }
    }

    /// <summary>Over the top of a ladder or pipe onto the floor beyond it (if there is one).</summary>
    bool TryClimbOffTop(ClimbFeature f)
    {
        var b = f.Bounds;
        Vector3 c = b.Center;
        Vector3 beyond = new Vector3(Position.X, 0f, Position.Z) - poleNormal * (2f * (f.HalfThick + R) + GameSettings.PoleGap + 0.35f);
        float floorY = b.Max.Y + 0.6f;
        if (!world.Raycast(new Vector3(beyond.X, floorY, beyond.Z), -Vector3.UnitY, 1.2f, out float d, out _, cl => cl.Solid)) return false;
        var end = new Vector3(beyond.X, floorY - d + PhysicsWorld.Skin, beyond.Z);
        if (!world.IsBoxFree(end, R, H)) return false;
        LeaveFeature(0.5f);
        climbStart = Position;
        climbEnd = end;
        climbTimer = 0f;
        ledgeNormal = poleNormal;
        State = PlayerState.ClimbingUp;
        return true;
    }

    // ---------------------------------------------------------------- swinging on a bar or rope

    void UpdateSwing(float dt)
    {
        var f = OnFeature;
        if (f == null || f.Gone) { ReleaseSwing(false); return; }

        if (jumpRequested) { ReleaseSwing(true); return; }
        if (dropRequested) { ReleaseSwing(false); return; }

        // Pendulum, with a push from the stick (W toward where we face, S back) to build up the swing.
        float g = MathF.Abs(GameSettings.Gravity);
        float accel = -(g / swingLength) * MathF.Sin(swingAngle) - GameSettings.SwingDamping * swingSpeed;
        // Holding a direction pumps: a push along whichever way the swing is going (like kicking your legs),
        // so the swing grows each time; from still, it starts the way the stick points.
        float push = MathF.Min(1f, WishDirection().Length());
        if (push > 0.2f)
        {
            float way = MathF.Abs(swingSpeed) > 0.05f ? MathF.Sign(swingSpeed) : MathF.Sign(Vector3.Dot(WishDirection(), swingDir) + 1e-3f);
            accel += way * push * GameSettings.SwingPump * MathF.Cos(swingAngle);
        }
        float oldAngle = swingAngle;
        swingSpeed += accel * dt;
        swingAngle = Math.Clamp(swingAngle + swingSpeed * dt, -GameSettings.SwingMaxAngle, GameSettings.SwingMaxAngle);
        if (MathF.Abs(swingAngle) >= GameSettings.SwingMaxAngle) swingSpeed *= -0.2f;
        Vector3 feet = SwingFeet();
        if (!world.IsBoxFree(feet, R, H))
        {
            // Swung into something: bump back.
            swingAngle = oldAngle;
            swingSpeed *= -0.35f;
            feet = SwingFeet();
            if (!world.IsBoxFree(feet, R, H)) { ReleaseSwing(false); return; }
        }
        Position = feet;
        Velocity = (swingDir * MathF.Cos(swingAngle) + Vector3.UnitY * MathF.Sin(swingAngle)) * swingSpeed * swingLength;
        FaceDirection(swingDir);
    }

    /// <summary>The swing right now: angle out from straight down (radians, + = forward) and how fast it's changing.</summary>
    public (float Angle, float Speed) Swing => (swingAngle, swingSpeed);

    void ReleaseSwing(bool jump)
    {
        float speed = swingSpeed * swingLength;
        Vector3 tangent = swingDir * MathF.Cos(swingAngle) + Vector3.UnitY * MathF.Sin(swingAngle);
        Velocity = tangent * speed;
        if (jump)
        {
            // Let go at the front of the swing and fly: a push forward and up on top of the swing's speed.
            Velocity += swingDir * GameSettings.SwingLaunchForward + new Vector3(0f, GameSettings.SwingLaunchUp, 0f);
            Leaps++;
        }
        // The hands were up at the bar: the body keeps its place, standing upright again.
        Position = SwingHands() - new Vector3(0f, GameSettings.HangHandHeight, 0f);
        if (!world.IsBoxFree(Position, R, H)) Position = SwingFeet();
        LeaveFeature(GameSettings.SwingRegrabCooldown);
        State = PlayerState.Airborne;
        regrabCooldown = GameSettings.LedgeHopRegrabDelay;
        leapTimer = jump ? GameSettings.LeapLockTime : 0f;
        FaceDirection(swingDir);
    }

    /// <summary>The swinging rope, from where it hangs to the hands.</summary>
    void DrawSwingRope(Vector3 feet)
    {
        if (State != PlayerState.Swinging || OnFeature is not { Kind: ClimbFeature.Kinds.Rope } rope) return;
        Vector3 hands = feet + (SwingHands() - SwingFeet());
        var color = rope.Collider.Color;
        DrawCylinderEx(swingPivot, hands, 0.035f, 0.035f, 6, color);
        // The tail of the rope below the hands.
        Vector3 down = Vector3.Normalize(hands - swingPivot);
        float tail = MathF.Max(0f, rope.Bounds.Size.Y - ropeLength);
        if (tail > 0.05f) DrawCylinderEx(hands, hands + down * tail, 0.035f, 0.03f, 6, color);
    }
}
