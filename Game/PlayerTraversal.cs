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

    /// <summary>How many leaps (between holds, kick-offs, off pipes and swings) have been made, for the self-test.</summary>
    public int Leaps { get; private set; }

    /// <summary>How many corners were turned while shimmying (inside and outside), for scenarios.</summary>
    public int Corners { get; private set; }

    /// <summary>How many short climbs between close holds (up, down, across) were made, for scenarios.</summary>
    public int Steps { get; private set; }

    /// <summary>How many leaps round a corner onto the next face (outside or inside) were made, for scenarios.</summary>
    public int CornerLeaps { get; private set; }

    /// <summary>Where the hanging camera squares up to: the wall, or (a hold in reach round an outside corner) turned
    /// toward that corner so the hold round it is in view.</summary>
    public Vector3 HangView { get; private set; } = -Vector3.UnitZ;

    /// <summary>The wall gives way under you (a scripted collapse): thrown off whatever you hold, and nothing can be
    /// caught for a moment, so you don't just grab the lower holds of the same wall.</summary>
    public void ShakeOff()
    {
        if (State == PlayerState.Hanging && !moving) Release(ledgeNormal * GameSettings.ShakeOffPush, GameSettings.ShakeOffRegrab, block: true);
        else if (State == PlayerState.OnPole) { LeaveFeature(GameSettings.ShakeOffRegrab); State = PlayerState.Airborne; Velocity = poleNormal * GameSettings.ShakeOffPush; regrabCooldown = GameSettings.ShakeOffRegrab; }
    }

    // ---------------------------------------------------------------- hanging (the Roblox game's ClimbController)
    // A hold is a climbable box's face (or a lip). Shimmying runs on across holds that meet, turns corners, steps to
    // close holds without a jump, and leaps (a real jump that lands on the hold) to ones further off: toward the stick,
    // after reaching for AutoLeapTime, or at once on jump. Jump + away kicks off the wall, or leaps to a hold behind.

    // Via: a leap round an outside corner flies by this point (where the two hanging lines meet), not through the wall.
    readonly record struct Hold(Collider C, Vector3 N, Vector3 Hang, Vector3? Via = null);

    // A short scripted move while hanging (corner turn, step, a leap's wind-up, a hop): the body glides there.
    bool moving;
    Vector3 moveFrom, moveTo;
    float moveT, moveTime, moveArc, yawFrom, yawTo;
    Action? moveDone;
    float sinceMove = 99f;     // since the last move ended (a jump pressed during one waits ChainDelay after it)
    bool jumpPending, fastArmed;
    Hold? reachHold;           // reaching toward a hold too far to step to: leap once it's been AutoLeapTime
    float reachT;

    // A leap in flight (State Airborne): a push off, then free flight under LeapGravity onto the hold.
    Hold? leapHold;
    Vector3 leapFrom, leapV0, flightPos;
    float leapT, leapTotal, leapFlight, leapYaw0, leapYaw1;

    /// <summary>In a leap between holds (Airborne, but still climbing: the camera keeps its climbing view).</summary>
    public bool Leaping => leapHold != null;

    Collider? blockedLedge;    // just let go of: not caught again for SameLedgeBlock
    float blockTimer;
    // The whole edge: the hold, and its wall's bare top behind a lip (a lip shares its wall's Data); lower rows stay free.
    bool Blocked(Collider c) => blockTimer > 0f && blockedLedge != null
        && (c == blockedLedge || (c.Data != null && c.Data == blockedLedge.Data && MathF.Abs(c.Bounds.Max.Y - blockedLedge.Bounds.Max.Y) < 0.05f));

    Vector3 HangRight => Vector3.Cross(-ledgeNormal, Vector3.UnitY);
    bool FastClimbing => fastArmed && Input.IsDown(GameActions.Jump);

    void UpdateHanging(float dt)
    {
        if (Ledge == null) { State = PlayerState.Airborne; return; }
        if (!Input.IsDown(GameActions.Jump)) fastArmed = false;
        if (jumpRequested) fastArmed = true;   // holding jump (pressed while climbing) is the fast way
        float pace = FastClimbing ? GameSettings.FastClimb : 1f;

        // The ledge crumbled away under the hands: fall (and catch the next ledge down if there is one).
        if (!world.Colliders.Contains(Ledge))
        {
            moving = false;
            LetGo(new Vector3(0f, -1f, 0f), GameSettings.LedgeLostRegrabDelay);
            LedgeLost++;
            return;
        }

        if (moving)
        {
            if (Vector3.DistanceSquared(Position, flightPos) > 1e-6f) moving = false;   // teleported mid-move
            else
            {
                if (jumpRequested) jumpPending = true;
                StepMove(dt * pace);
                return;
            }
        }
        sinceMove += dt;
        // The camera turns toward an outside corner with a hold round it (the nearer, if both ends have one).
        HangView = -ledgeNormal;
        Hold? l = FindCornerLeap(-1f, outsideOnly: true), r = FindCornerLeap(1f, outsideOnly: true);
        float side0 = l is Hold lh && (r is not Hold rh || Vector3.DistanceSquared(lh.Hang, Position) < Vector3.DistanceSquared(rh.Hang, Position)) ? -1f
                    : r != null ? 1f : 0f;
        if (side0 != 0f) HangView = Vector3.Normalize(-ledgeNormal - HangRight * side0 * GameSettings.CornerLeapView);

        if (dropRequested)
        {
            Release(ledgeNormal * GameSettings.LedgeDropPush, GameSettings.LedgeRegrabCooldown, block: true);
            return;
        }
        if (jumpRequested || (jumpPending && sinceMove >= GameSettings.ChainDelay))
        {
            jumpPending = false;
            HangJump();
            return;
        }

        Vector3 right = HangRight;
        float along = Vector3.Dot(WishDirection(), right), vertical = moveInput.Y;
        float th = GameSettings.StickThreshold;
        bool mostlyVertical = MathF.Abs(vertical) > 0.6f && MathF.Abs(vertical) > MathF.Abs(along) * 1.2f;

        // Jump held: once the hands have held a moment, on to the next hold the stick points at.
        if (FastClimbing && sinceMove >= GameSettings.ChainDelay && MathF.Max(MathF.Abs(along), MathF.Abs(vertical)) > th
            && FindLeap(along, vertical) is Hold chain)
        {
            StartLeap(chain);
            return;
        }

        // Up / down, held a moment: over the top, a step to a close hold, or reach for one further off.
        if (mostlyVertical)
        {
            shimmyVelocity = 0f;
            climbHold += dt;
            if (climbHold < GameSettings.ClimbHoldTime) return;
            if (vertical > 0f && snapTimer <= 0f && TryStartClimbUp()) return;
            Hold? step = vertical > 0f ? FindHold(ledgeNormal, along, 1f, (u, dv, _) => dv >= GameSettings.StepMin && dv <= GameSettings.StepMax && MathF.Abs(u) <= 0.64f)
                                       : FindHold(ledgeNormal, along, -1f, (u, dv, _) => dv <= -GameSettings.StepMin && dv >= -GameSettings.StepMax && MathF.Abs(u) <= 0.64f);
            if (step is Hold s) { StepTo(s, vertical > 0f ? GameSettings.StepTime : GameSettings.StepDownTime); return; }
            Reach(FindLeap(along, vertical) ?? (vertical > 0f ? FindUp() : FindDown()), dt);
            return;
        }
        climbHold = 0f;

        // Shimmy along the hold, round corners and across onto holds that meet it.
        bool shimmying = MathF.Abs(along) > th && MathF.Abs(along) >= MathF.Abs(vertical) * 0.6f;
        if (!shimmying) { reachHold = null; reachT = 0f; }
        else if (reachHold is Hold reaching)
        {
            // Reaching toward a hold: keep reaching while the stick stays that way.
            if (MathF.Sign(along) == MathF.Sign(Vector3.Dot(reaching.Hang - Position, right))) { Reach(reaching, dt); return; }
            reachHold = null;
        }
        float fast = FastClimbing ? GameSettings.FastShimmy : 1f;
        float target = shimmying ? MathF.Sign(along) * MathF.Min(1f, MathF.Abs(along)) * GameSettings.ShimmySpeed * fast : 0f;
        shimmyVelocity = MathUtil.MoveTowardsF(shimmyVelocity, target, GameSettings.ShimmyAcceleration * fast * dt);
        if (MathF.Abs(shimmyVelocity) > 1e-4f && (ShimmyStep(shimmyVelocity * dt) || moving)) return;
        if (!shimmying) return;

        // Blocked: across a small gap with a step, or reach for a hold further off (unless this one carries on).
        shimmyVelocity = 0f;
        float side = MathF.Sign(along);
        if (FindHold(ledgeNormal, side, 0f, (u, dv, _) => side * u > 0.1f && side * u <= GameSettings.StepSideMax && MathF.Abs(dv) <= GameSettings.StepSideRise) is Hold across)
        {
            StepTo(across, GameSettings.StepSideTime);
            return;
        }
        // (Not "unless the ledge carries on": the shimmy is already blocked here, and a separate stone just past a gap
        // counted as carrying on, so holding toward one 1.2-1.3 m off neither stepped nor leapt.)
        Reach(FindLeap(along, vertical) ?? FindCornerLeap(side), dt);
    }

    /// <summary>Reach toward a hold (null: stop reaching); held long enough, leap to it.</summary>
    void Reach(Hold? h, float dt)
    {
        if (h is not Hold hold) { reachHold = null; reachT = 0f; return; }
        if (reachHold is not Hold r || r.C != hold.C) reachT = 0f;
        reachHold = hold;
        reachT += dt;
        if (reachT >= GameSettings.AutoLeapTime) StartLeap(hold);
    }

    /// <summary>Jump while hanging (the Roblox climber's doJump): away / down, sideways, up, or a hop.</summary>
    void HangJump()
    {
        Vector3 right = HangRight;
        float along = Vector3.Dot(WishDirection(), right), vertical = moveInput.Y, th = GameSettings.StickThreshold;
        bool away = Vector3.Dot(WishDirection(), ledgeNormal) > 0.6f;
        if (vertical < -th || away)
        {
            // A hold behind you facing you: leap round to it. Else leap down to one below, else kick off the wall.
            if (FindEject() is Hold behind) { StartLeap(behind); return; }
            if (vertical < -th && (FindLeap(along, vertical) ?? FindDown()) is Hold below) { StartLeap(below); return; }
            KickOff();
            return;
        }
        if (MathF.Abs(along) > th && MathF.Abs(along) > vertical)
        {
            if (FindLeap(along, vertical) is Hold sideways) { StartLeap(sideways); return; }
            if (LedgeCarriesOn(MathF.Sign(along), GameSettings.SideJumpShimmyFirst)) return;   // keep shimmying
            if (FindCornerLeap(MathF.Sign(along)) is Hold round) { StartLeap(round); return; }   // nothing this side: round the corner
        }
        if (TryStartClimbUp()) return;
        if ((vertical > th ? FindLeap(along, vertical) ?? FindUp() : FindUp()) is Hold above) { StartLeap(above); return; }
        // Nothing in reach: a little hop on the spot.
        StartMove(Position, 0.36f, null, arc: 0.21f);
    }

    /// <summary>The Roblox climber's findLeapToward: every hold in reach, scored by distance times how far off the stick it is.</summary>
    Hold? FindLeap(float along, float vertical)
    {
        if (MathF.Abs(along) < 1e-3f && MathF.Abs(vertical) < 1e-3f) return null;
        var aim = Vector2.Normalize(new Vector2(along, vertical));
        float cone = MathF.Cos(GameSettings.LeapAimCone * MathF.PI / 180f);
        return FindHold(ledgeNormal, aim.X, aim.Y, (u, dv, _) =>
        {
            float r = dv > 0f ? GameSettings.JumpUpReach : GameSettings.LeapDownReach;
            float e = u / GameSettings.SideJumpReach, f = dv / r;
            bool inReach = e * e + f * f <= 1f || (MathF.Abs(u) <= GameSettings.SideJumpReach && dv >= -GameSettings.SideJumpDrop && dv <= GameSettings.SideJumpRise);
            float d = MathF.Sqrt(u * u + dv * dv);
            return inReach && d >= GameSettings.LeapMinDistance && (u * aim.X + dv * aim.Y) / d >= cone;
        }, aimScore: true);
    }

    Hold? FindUp() => FindHold(ledgeNormal, 0f, 1f, (u, dv, _) => dv >= GameSettings.JumpUpMin && dv <= GameSettings.JumpUpReach && MathF.Abs(u) <= 0.64f);
    Hold? FindDown() => FindHold(ledgeNormal, 0f, -1f, (u, dv, _) => dv <= -GameSettings.LeapDownMin && dv >= -GameSettings.LeapDownReach && MathF.Abs(u) <= 0.64f);

    /// <summary>
    /// A leap round a corner onto the next face, the way you push (side: -1 left, +1 right): a hold on the face that
    /// turns away from you (outside: a tower's corner) or toward you (inside), within CornerLeapReach of the hands
    /// going round the corner (along this wall, then along that one) and SideJumpRise / SideJumpDrop up or down. Its
    /// face must have wall under it (as the shimmy's outside turn asks), so a lone stone's end face never counts, and
    /// the whole flight must be clear. The nearest wins; null when there's none (nothing happens, he keeps his grip).
    /// </summary>
    Hold? FindCornerLeap(float side, bool outsideOnly = false)
    {
        Vector3 toward = HangRight * side;
        Hold? best = null;
        float bestL = float.MaxValue;
        for (int k = 0; k < (outsideOnly ? 1 : 2); k++)
        {
            bool inside = k == 1;
            Vector3 n2 = inside ? -toward : toward;
            foreach (var c in world.Colliders)
            {
                if (c == Ledge || !IsHold(c, n2)) continue;
                var b = c.Bounds;
                float dv = b.Max.Y - GameSettings.HangHandHeight - Position.Y;
                if (dv > GameSettings.SideJumpRise || dv < -GameSettings.SideJumpDrop) continue;
                Vector3 hang = HangPosition(c, n2, Position), to = hang - Position;
                float a = Vector3.Dot(to, toward), across = Vector3.Dot(to, inside ? ledgeNormal : -ledgeNormal);
                // Ahead of us and round the corner (inside, close to it, the new hang is about level with ours: it's mostly out).
                if (inside ? a < -0.1f || across < -0.3f : a < 0.2f || across < 0.2f) continue;
                // The hands' way round: along this face to where the two faces' planes meet, then along that one (the
                // hangs stand R out from each face: an outside corner's way is that much shorter, an inside one's longer).
                float off = R + PhysicsWorld.Skin * 2f, reach = a + across + (inside ? 2f * off : -2f * off);
                if (reach > GameSettings.CornerLeapReach) continue;
                Vector3 grip = hang + new Vector3(0f, GameSettings.HangHandHeight, 0f) - n2 * (R + 0.1f);
                if (!WallUnder(grip, n2, 0.6f)) continue;
                Vector3? via = inside ? null : new Vector3(Position.X, 0f, Position.Z) + toward * a;
                if (!world.IsBoxFree(hang, R, H) || !LeapClear(hang, via)) continue;
                if (c.LedgeNormal != Vector3.Zero) reach -= GameSettings.LipPreference;
                if (reach < bestL) { bestL = reach; best = new Hold(c, n2, hang, via); }
            }
        }
        return best;
    }

    /// <summary>Solid wall under a grip on a face with normal n (0.43 m down, cast in from 0.18 m out): the corner leap's
    /// and the outside turn's check. Tried at the grip and 3 cm either side along the face, so a seam between two wall
    /// boxes, flush or a hair apart (the Hollow's are 0.5 mm), counts as wall; a lone stone's end face still doesn't.</summary>
    bool WallUnder(Vector3 grip, Vector3 n, float reach)
    {
        Vector3 from = grip + n * 0.18f - new Vector3(0f, 0.43f, 0f), along = new(n.Z, 0f, -n.X);
        for (int i = -1; i <= 1; i++)
            if (world.Raycast(from + along * (0.03f * i), -n, reach, out _, out _, static q => q.Solid)) return true;
        return false;
    }

    /// <summary>Every point of the leap from here to `to` (bent round `via`) has room for the body.</summary>
    bool LeapClear(Vector3 to, Vector3? via)
    {
        var (v0, total) = LeapArc(to - Position, via);
        for (int i = 1; i < 12; i++)
            if (!world.IsBoxFree(LeapPoint(Position, to, via, v0, total * i / 12f), R, H)) return false;
        return true;
    }

    /// <summary>The Roblox climber's startFlight: rise as high as the distance calls for (or just over the hold), under
    /// one constant gravity, landing exactly on the hold after a short push off. Round a corner the distance is the
    /// way round it.</summary>
    static (Vector3 V0, float Total) LeapArc(Vector3 d, Vector3? via)
    {
        float across = new Vector2(d.X, d.Z).Length(), g = GameSettings.LeapGravity, tp = GameSettings.LeapPush;
        if (via is Vector3 q) across = PathLength(Vector3.Zero, d, q);
        float top = MathF.Max(Math.Clamp(GameSettings.LeapHopPerMeter * across, GameSettings.LeapHopMin, GameSettings.LeapHopMax), d.Y + GameSettings.LeapUpOvershoot);
        float flight = MathF.Sqrt(2f * top / g) + MathF.Sqrt(2f * (top - d.Y) / g);
        return ((d + Vector3.UnitY * (0.5f * g * flight * flight)) / (flight + tp / 2f), tp + flight);
    }

    static float PathLength(Vector3 from, Vector3 to, Vector3 via) =>
        new Vector2(via.X - from.X, via.Z - from.Z).Length() + new Vector2(to.X - via.X, to.Z - via.Z).Length();

    /// <summary>Where a leap is at time t: the push, then free flight. Bent round `via`, the height is the same and the
    /// ground track runs to the corner point and then along the next face, at the same pace (never through the wall).</summary>
    static Vector3 LeapPoint(Vector3 from, Vector3 to, Vector3? via, Vector3 v0, float t)
    {
        float tp = GameSettings.LeapPush, g = GameSettings.LeapGravity;
        Vector3 p = t < tp ? from + v0 * (t * t / (2f * tp)) : from + v0 * (tp / 2f + (t - tp)) - Vector3.UnitY * (0.5f * g * (t - tp) * (t - tp));
        if (via is not Vector3 q) return p;
        Vector2 d = new(to.X - from.X, to.Z - from.Z);
        float f = Math.Clamp(Vector2.Dot(new Vector2(p.X - from.X, p.Z - from.Z), d) / MathF.Max(d.LengthSquared(), 1e-6f), 0f, 1f);
        float l1 = new Vector2(q.X - from.X, q.Z - from.Z).Length(), s = f * PathLength(from, to, q);
        Vector3 xz = s <= l1 ? Vector3.Lerp(from, q with { Y = from.Y }, s / MathF.Max(l1, 1e-6f))
                             : Vector3.Lerp(q with { Y = to.Y }, to, (s - l1) / MathF.Max(PathLength(from, to, q) - l1, 1e-6f));
        return new Vector3(xz.X, p.Y, xz.Z);
    }

    /// <summary>A hold behind you (across a gap, its face toward you): the nearest, preferring one about level.</summary>
    Hold? FindEject() =>
        FindHold(-ledgeNormal, 0f, 0f, (u, dv, depth) => MathF.Abs(u) <= 0.7f && depth >= GameSettings.LeapMinDistance && depth <= GameSettings.EjectReach
                                                          && dv >= -2.5f && dv <= 1.07f, behind: true);

    /// <summary>
    /// The best hold (other than this one) with a face along `n`, scored by distance (and, with aimScore, how far off
    /// the aim it is), where ok(u, dv, depth) passes: u along the wall (+ = right), dv up, depth out from our wall.
    /// A hold is tried at its end nearest the hands and, aiming up or down, where the aim's line crosses it.
    /// </summary>
    Hold? FindHold(Vector3 n, float aimX, float aimY, Func<float, float, float, bool> ok, bool aimScore = false, bool behind = false)
    {
        Vector3 right = HangRight;
        float hands = Position.Y + GameSettings.HangHandHeight;
        Hold? best = null;
        float bestScore = float.MaxValue;
        foreach (var c in world.Colliders)
        {
            if (c == Ledge || !IsHold(c, n)) continue;
            var b = c.Bounds;
            float a = Vector3.Dot(b.Min - Position, right), z = Vector3.Dot(b.Max - Position, right);
            float u0 = MathF.Min(a, z), u1 = MathF.Max(a, z), dv = b.Max.Y - hands;
            if (u1 < -GameSettings.SideJumpReach - 1f || u0 > GameSettings.SideJumpReach + 1f || MathF.Abs(dv) > 3f) continue;
            float m = MathF.Min(GameSettings.LedgeEdgeMargin, (u1 - u0) / 2f);
            for (int k = 0; k < 2; k++)
            {
                if (k == 1 && MathF.Abs(aimY) <= 0.2f) break;
                float u = Math.Clamp(k == 0 ? 0f : dv * aimX / aimY, u0 + m, u1 - m);
                Vector3 hang = HangPosition(c, n, Position + right * u);
                float depth = Vector3.Dot(hang - Position, ledgeNormal);
                if (behind ? depth < 0f : MathF.Abs(depth) > 0.6f) continue;   // on this wall (give or take), or across the gap behind
                if (!ok(u, dv, depth) || !world.IsBoxFree(hang, R, H)) continue;
                float d = MathF.Sqrt(u * u + dv * dv + (behind ? depth * depth : 0f));
                float score = aimScore ? d * (1f + GameSettings.LeapAimWeight * (1f - (u * aimX + dv * aimY) / MathF.Max(d, 1e-3f))) : d;
                if (c.LedgeNormal != Vector3.Zero) score -= GameSettings.LipPreference;   // the stone lip, not the bare wall
                if (score < bestScore) { bestScore = score; best = new Hold(c, n, hang); }
            }
        }
        return best;
    }

    bool IsHold(Collider c, Vector3 n) =>
        c.Climbable && !c.Fallen && !Blocked(c) && (c.LedgeNormal == Vector3.Zero || Vector3.Dot(c.LedgeNormal, n) > 0.9f);

    /// <summary>Where a face of a box is, along its normal (an axis).</summary>
    static float FacePlane(Aabb b, Vector3 n) => n.X != 0f ? (n.X > 0f ? b.Max.X : b.Min.X) : (n.Z > 0f ? b.Max.Z : b.Min.Z);

    /// <summary>The hold (this one, or one that meets it about level, on the same wall) under point p.</summary>
    Collider? HoldAt(Vector3 p, float topY)
    {
        Collider? found = null;
        float plane = FacePlane(Ledge!.Bounds, ledgeNormal);
        foreach (var c in world.Colliders)
        {
            if (!IsHold(c, ledgeNormal)) continue;
            var b = c.Bounds;
            if (MathF.Abs(b.Max.Y - topY) > GameSettings.ShimmyStepTolerance || MathF.Abs(FacePlane(b, ledgeNormal) - plane) > 0.15f) continue;
            float x = ledgeNormal.X != 0f ? p.Z : p.X, lo = ledgeNormal.X != 0f ? b.Min.Z : b.Min.X, hi = ledgeNormal.X != 0f ? b.Max.Z : b.Max.X;
            if (x < lo || x > hi) continue;
            if (c == Ledge) return c;
            found ??= c;
        }
        return found;
    }

    bool LedgeCarriesOn(float side, float distance)
        => HoldAt(Position + HangRight * side * (distance + GameSettings.LedgeEdgeMargin), Ledge!.Bounds.Max.Y) != null;

    /// <summary>
    /// One shimmy step along the wall: on along this hold or one that meets it (the leading hand must still be on one),
    /// or round an inside corner (a wall ahead with a hold on it) or an outside one (the hold wraps round its end).
    /// False if blocked.
    /// </summary>
    bool ShimmyStep(float step)
    {
        Vector3 right = HangRight;
        float side = MathF.Sign(step), top = Ledge!.Bounds.Max.Y;
        Vector3 want = Position + right * step;
        Collider? at = HoldAt(want, top);
        if (at != null && HoldAt(want + right * side * GameSettings.LedgeEdgeMargin, top) != null)
        {
            Vector3 next = want;
            next.Y = at.Bounds.Max.Y - GameSettings.HangHandHeight;
            float off = R + PhysicsWorld.Skin * 2f;
            if (ledgeNormal.X != 0f) next.X = FacePlane(at.Bounds, ledgeNormal) + ledgeNormal.X * off;
            else next.Z = FacePlane(at.Bounds, ledgeNormal) + ledgeNormal.Z * off;
            if (world.IsBoxFree(next, R, H))
            {
                if (MathF.Abs(next.Y - Position.Y) > 1e-3f)
                {
                    // Onto a hold a little higher or lower: the body eases over the step (the grab's glide), no pop.
                    snapOffset = new Vector3(0f, Position.Y - next.Y, 0f);
                    snapTimer = GameSettings.GrabSnapTime;
                }
                Position = next;
                Ledge = at;
                return true;
            }
        }
        return TurnCorner(side, inside: true) || TurnCorner(side, inside: false);
    }

    /// <summary>
    /// Round a corner onto a hold about level with this one. Inside: a wall right ahead whose hold faces back at you.
    /// Outside: past the end of this hold, one facing the way you're going, with wall under it, carrying on at least
    /// 0.36 m (so it never wraps onto the little side face of a rock).
    /// </summary>
    bool TurnCorner(float side, bool inside)
    {
        Vector3 right = HangRight, n2 = inside ? -right * side : right * side;
        float top = Ledge!.Bounds.Max.Y;
        Vector3 hint = inside ? Position + right * side * (R + GameSettings.CornerProbe)
                              : Position + right * side * (R + 0.3f) - ledgeNormal * (R + 0.36f);
        Hold? best = null;
        float bestD = float.MaxValue;
        foreach (var c in world.Colliders)
        {
            if (!IsHold(c, n2) || (inside && c == Ledge)) continue;
            var b = c.Bounds;
            if (MathF.Abs(b.Max.Y - top) > GameSettings.ShimmyStepTolerance) continue;
            Vector3 hang = HangPosition(c, n2, hint);
            hang.Y = b.Max.Y - GameSettings.HangHandHeight;
            Vector3 to = hang - Position;
            float ahead = Vector3.Dot(to, right * side), back = Vector3.Dot(to, -ledgeNormal);
            // Inside: the new face is just ahead (a lip's face can be a little behind the body's middle: lips overlap there).
            float toFace = ((n2.X != 0f ? Position.X : Position.Z) - FacePlane(b, n2)) * (n2.X + n2.Z);
            if (inside ? (toFace < -0.1f || toFace > R + GameSettings.CornerProbe || MathF.Abs(back) > 0.6f)
                       : (ahead <= 0f || back < 0.1f || to.Length() > 1.6f)) continue;
            if (!inside)
            {
                float span = ledgeNormal.X != 0f ? b.Size.X : b.Size.Z;   // how far it runs along its face, back from the corner
                if (span < 0.36f + GameSettings.LedgeEdgeMargin) continue;
                Vector3 grip = hang + new Vector3(0f, GameSettings.HangHandHeight, 0f) - n2 * (R + 0.1f);
                if (!WallUnder(grip, n2, 0.5f)) continue;
            }
            if (!world.IsBoxFree(hang, R, H)) continue;
            // The stone lip, not the bare wall top behind it (it sticks out LipDepth further, so it's that much further off).
            float d = to.Length() - (c.LedgeNormal != Vector3.Zero ? GameSettings.LipDepth + GameSettings.LipPreference : 0f);
            if (d < bestD) { bestD = d; best = new Hold(c, n2, hang); }
        }
        if (best is not Hold h) return false;
        Ledge = h.C;
        ledgeNormal = h.N;
        shimmyVelocity = 0f;
        StartMove(h.Hang, GameSettings.CornerTime, null, face: -h.N);
        Corners++;
        EventLog.Add(Name, "corner", inside ? "inside" : "outside");
        return true;
    }

    /// <summary>A short climb to a close hold, no jump (up, down or across a small gap).</summary>
    void StepTo(Hold h, float time)
    {
        if (TryWallClimb(h)) return;
        Ledge = h.C;
        ledgeNormal = h.N;
        reachHold = null;
        Steps++;
        StartMove(h.Hang, time, null);
    }

    void StartMove(Vector3 to, float time, Action? done, float arc = 0f, Vector3? face = null)
    {
        moving = true;
        wallClimbing = false;
        moveFrom = Position;
        moveTo = to;
        moveT = 0f;
        moveTime = MathF.Max(time, 1e-3f);
        moveArc = arc;
        moveDone = done;
        yawFrom = facingYaw;
        yawTo = face is Vector3 f ? MathF.Atan2(f.X, f.Z) : facingYaw;
        flightPos = Position;
    }

    void StepMove(float dt)
    {
        moveT += dt;
        float a = Math.Clamp(moveT / moveTime, 0f, 1f), s = MathUtil.SmoothStep(a);
        if (wallClimbing && ClipBody is FullBody wb) s = WallClimbProgress(wb, a);   // up or down as the clip's hands pull
        Position = Vector3.Lerp(moveFrom, moveTo, s) + new Vector3(0f, MathF.Sin(MathF.PI * a) * moveArc, 0f);
        facingYaw = MathUtil.LerpAngle(yawFrom, yawTo, s);
        flightPos = Position;
        if (a < 1f) return;
        moving = false;
        wallClimbing = false;
        sinceMove = 0f;
        var done = moveDone;
        moveDone = null;
        done?.Invoke();
    }

    /// <summary>Leap to a hold: a wind-up against the jump, then the flight (FixedUpdate runs UpdateLeapFlight).</summary>
    void StartLeap(Hold h)
    {
        reachHold = null;
        reachT = 0f;
        if (TryWallClimb(h)) return;
        Leaps++;
        // Load the other way along the wall (never into it: the body would stick in the wall); a leap straight out dips.
        Vector3 away = h.Hang - Position;
        away -= ledgeNormal * Vector3.Dot(away, ledgeNormal);
        Vector3 load = away.LengthSquared() > 0.01f ? -Vector3.Normalize(away) : -Vector3.UnitY;
        if (!world.IsBoxFree(Position + load * GameSettings.LeapLoad, R, H)) load = Vector3.Zero;   // toes on a floor: no dip into it
        StartMove(Position + load * GameSettings.LeapLoad,GameSettings.LeapAnticipation, () => BeginFlight(h));
    }

    void BeginFlight(Hold h)
    {
        Vector3 d = h.Hang - Position;
        (leapV0, leapTotal) = LeapArc(d, h.Via);
        leapFrom = Position;
        leapFlight = leapTotal - GameSettings.LeapPush;
        leapT = 0f;
        if (Vector3.Dot(h.N, ledgeNormal) < 0.5f && Vector3.Dot(h.N, ledgeNormal) > -0.5f) CornerLeaps++;   // onto the next face
        leapYaw0 = facingYaw;
        leapYaw1 = MathF.Atan2(-h.N.X, -h.N.Z);
        leapHold = h;
        flightPos = Position;
        Ledge = null;
        State = PlayerState.Airborne;
        regrabCooldown = leapTotal;   // nothing else is caught on the way: it lands on the hold
        EventLog.Add(Name, "leap", FormattableString.Invariant($"to {h.C.Tag ?? "hold"} {d.Length():0.00} m in {leapTotal:0.00} s"));
    }

    /// <summary>A leap in the air: follow the arc; on landing, hang from the hold. Anything in the way ends it as a fall.</summary>
    void UpdateLeapFlight(float dt)
    {
        var h = leapHold!.Value;
        if (IsDead || h.C.Fallen || Vector3.DistanceSquared(Position, flightPos) > 1e-6f) { leapHold = null; return; }
        leapT = MathF.Min(leapT + dt * (FastClimbing ? GameSettings.FastClimb : 1f), leapTotal);
        Vector3 p = leapT >= leapTotal ? h.Hang : LeapPoint(leapFrom, h.Hang, h.Via, leapV0, leapT);
        float tp = GameSettings.LeapPush;
        Vector3 v = leapT < tp ? leapV0 * (leapT / tp) : leapV0 - Vector3.UnitY * (GameSettings.LeapGravity * (leapT - tp));
        if (h.Via != null) { Vector3 step = (p - Position) / MathF.Max(dt, 1e-4f); v.X = step.X; v.Z = step.Z; }   // bent round the corner
        if (!world.IsBoxFree(p, R, H)) { leapHold = null; Velocity = v; regrabCooldown = 0f; return; }   // hit something: just fall
        Position = flightPos = p;
        Velocity = v;
        facingYaw = MathUtil.LerpAngle(leapYaw0, leapYaw1, MathUtil.SmoothStep(leapT / leapTotal));
        if (leapT < leapTotal) return;
        // Caught it.
        leapHold = null;
        Ledge = h.C;
        ledgeNormal = h.N;
        Velocity = Vector3.Zero;
        shimmyVelocity = 0f;
        climbHold = 0f;
        sinceMove = 0f;
        State = PlayerState.Hanging;
    }

    /// <summary>Jump away with nothing to leap to: crouch against the wall, then kick off it, turning to face out.</summary>
    void KickOff()
    {
        Vector3 n = ledgeNormal;
        StartMove(Position - Vector3.UnitY * 0.05f, GameSettings.EjectAnticipation, () =>
        {
            Release(n * GameSettings.EjectOut + Vector3.UnitY * GameSettings.EjectUp, GameSettings.RegrabDelay, block: true);
            FaceDirection(n);
            leapTimer = GameSettings.EjectCarryTime;
            Leaps++;
        });
    }

    /// <summary>Let go of the hold (block: it can't be caught again for SameLedgeBlock).</summary>
    void Release(Vector3 velocity, float regrab, bool block)
    {
        if (block) { blockedLedge = Ledge; blockTimer = GameSettings.SameLedgeBlock; }
        moving = false;
        jumpPending = false;
        reachHold = null;
        LetGo(velocity, regrab);
    }

    // ---------------------------------------------------------------- grabbing pipes, ladders, bars, ropes

    /// <summary>In the air (or walking into a pipe or ladder): grab whatever climbable thing is in reach.</summary>
    bool TryGrabFeature(bool fromGround)
    {
        foreach (var f in Features)
        {
            if (f.Gone || (f == lastFeature && featureCooldown > 0f)) continue;
            Vector3 hands = Position + new Vector3(0f, f.Vertical ? GameSettings.PoleHandHeight : GameSettings.SwingHandHeight, 0f);
            var b = f.Bounds;
            Vector3 c = b.Center;
            if (f.Vertical)
            {
                // Hands on it, and the body beside it.
                if (!fromGround && (hands.Y < b.Min.Y + 0.4f || hands.Y > b.Max.Y + 0.15f)) continue;
                if (fromGround && (Position.Y < b.Min.Y - 0.3f || Position.Y > b.Max.Y - 1.2f)) continue;
                Vector3 to = new(Position.X - c.X, 0f, Position.Z - c.Z);
                Vector3 n;
                float gap;   // body middle to its surface
                if (f.Kind == ClimbFeature.Kinds.Ladder)
                {
                    Vector3 axis = f.LadderNormalAxis, along = new(axis.Z, 0f, axis.X);
                    float halfWidth = MathF.Abs(Vector3.Dot(b.Size, along)) / 2f;
                    if (MathF.Abs(Vector3.Dot(to, along)) > halfWidth + 0.1f) continue;
                    float s = Vector3.Dot(to, axis);
                    n = axis * (s >= 0f ? 1f : -1f);
                    gap = MathF.Abs(s) - f.HalfThick;
                }
                else
                {
                    float d = to.Length();
                    n = d > 1e-3f ? to / d : -Facing;
                    gap = d - f.HalfThick;
                }
                if (gap > R + (fromGround ? 0.25f : 0.5f)) continue;
                // Heading toward it (or facing it), or right on it (the Roblox climber's findPole: within a stud, any way).
                Vector3 toward = -n;
                if (gap > 0.36f && Vector3.Dot(Facing, toward) < 0.2f && Vector3.Dot(new Vector3(Velocity.X, 0, Velocity.Z), toward) < 0.5f) continue;
                // Walking into it. A ladder (already in front of its rails, against it) takes any push into it, up to ~70 deg
                // off square: Roblox's 0.6 let a player aimed a few degrees off slide past along the wall (the Prologue's).
                float into = f.Kind == ClimbFeature.Kinds.Ladder ? 0.35f : 0.6f;
                if (fromGround && Vector3.Dot(WishDirection(), toward) < into) continue;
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
        float y = Math.Clamp(Position.Y, b.Min.Y - 0.05f, b.Max.Y - GameSettings.PoleHandHeight + 0.15f);
        Vector3 feet = PoleFeet(f, y);
        if (!world.IsBoxFree(feet, R, H)) { OnFeature = null; return; }
        snapOffset = Position - feet;
        snapTimer = snapOffset.LengthSquared() < 1.5f ? GameSettings.GrabSnapTime : 0f;
        Position = feet;
        Velocity = Vector3.Zero;
        FaceDirection(-n);
        poleSpeed = 0f;
        poleClipOn = false;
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
        Vector3 hands = Position + new Vector3(0f, GameSettings.SwingHandHeight, 0f);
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
        return SwingHands() + down * GameSettings.SwingHandHeight;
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
        float top = b.Max.Y - GameSettings.PoleHandHeight + 0.15f;

        if (dropRequested)
        {
            LeaveFeature(GameSettings.LedgeRegrabCooldown);
            State = PlayerState.Airborne;
            Velocity = poleNormal * 0.8f;
            return;
        }
        if (jumpRequested && Position.Y >= top - 0.05f && TryPoleTopLedge()) return;   // jump at the top: onto a ledge in reach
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
        bool ladder = f.Kind == ClimbFeature.Kinds.Ladder;
        float wantSpeed = moveInput.Y > 0.2f ? (ladder ? GameSettings.LadderClimbSpeed : GameSettings.PipeClimbSpeed) * moveInput.Y
                        : moveInput.Y < -0.2f ? (ladder ? GameSettings.LadderClimbSpeed : GameSettings.PoleSlideSpeed) * moveInput.Y : 0f;
        poleSpeed = MathUtil.MoveTowardsF(poleSpeed, wantSpeed, 14f * dt);
        float y = Position.Y + poleSpeed * dt, clipWas = poleClipT;
        string clip = ladder ? "ladder_climb" : "pipe_climb";
        if (ClipBody is FullBody body && body.Has(clip) && (ladder || poleSpeed >= 0f) && body.Mark(clip, "climb_per_loop") is float loop && !float.IsNaN(loop))
        {
            // Moved by the clip: its time runs (backwards, down a ladder) at the stick's push, the body rising as far as
            // it climbs (in surges, as the mocap does), so the hand holding on stays put. A ladder's place in the loop
            // is set by height, so each foot steps onto a drawn rung.
            float k = loop / MathF.Max(body.ClimbSoFar(clip, body.ClipLength(clip)), 1e-3f);
            if (!poleClipOn)
            {
                if (ladder)
                {
                    float step = body.Mark(clip, "steps", 0, 2);
                    float b0 = b.Min.Y + 0.25f + GameSettings.LadderAnkleOverRung - (float.IsNaN(step) ? 0f : step);
                    poleBase = b0 + MathF.Floor((Position.Y - b0) / loop) * loop;
                    poleClipT = body.ClimbTimeAt(clip, (Position.Y - poleBase) / k);
                }
                else poleBase = Position.Y - k * body.ClimbSoFar(clip, poleClipT);
                clipWas = poleClipT;
                poleClipOn = true;
            }
            float made = body.Mark(clip, "speed");   // the clip's own pace: faster settings play it faster
            poleClipT += dt * poleSpeed / (float.IsNaN(made) || made <= 0f ? (ladder ? GameSettings.LadderClimbSpeed : GameSettings.PipeClimbSpeed) : made);
            y = poleBase + k * body.ClimbSoFar(clip, poleClipT);
        }
        else poleClipOn = false;

        if (y >= top)
        {
            if (poleClipOn) poleClipT = clipWas;
            y = top;
            poleSpeed = MathF.Max(0f, poleSpeed) * 0f;
            // At the top, pushing up: climb off onto what's there (the top of a ladder, a roof), or onto a ledge beside it.
            if (moveInput.Y > 0.5f && (TryClimbOffTop(f) || TryPoleTopLedge())) return;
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
        else { poleSpeed = 0f; poleClipT = clipWas; }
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
        ledgeNormal = poleNormal;
        BeginClimbUp(-1f);
        return true;
    }

    /// <summary>
    /// At the top of a pipe or ladder: a ledge within reach in any direction (the Roblox climber's poleTopExit: its
    /// face within 0.82 m, its top from 0.5 m below the hands to 0.57 m above) is reached across to and hung from.
    /// </summary>
    bool TryPoleTopLedge()
    {
        float hands = Position.Y + GameSettings.PoleHandHeight;
        Hold? best = null;
        float bestD = float.MaxValue;
        foreach (var c in world.Colliders)
        {
            if (!c.Climbable || c.Fallen || Blocked(c) || c.Bounds.Max.Y < hands - 0.5f || c.Bounds.Max.Y > hands + 0.57f) continue;
            foreach (var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                if (!IsHold(c, n)) continue;
                var b = c.Bounds;
                Vector3 face = new(Math.Clamp(Position.X, b.Min.X, b.Max.X), 0f, Math.Clamp(Position.Z, b.Min.Z, b.Max.Z));
                Vector3 to = new Vector3(Position.X, 0f, Position.Z) - face;
                float d = to.Length();
                if (Vector3.Dot(to, n) <= 0f || d > R + 0.82f) continue;   // on the face's open side, and in reach
                // Straight across, or slid along the ledge (0.1 m steps, within reach) past a pier or post in the way.
                Vector3 along = Vector3.Cross(n, Vector3.UnitY), hang = default;
                bool free = false;
                for (int k = 0; k <= 16 && !free; k++)
                {
                    float s = (k + 1) / 2 * 0.1f * (k % 2 == 0 ? 1f : -1f);
                    hang = HangPosition(c, n, Position + along * s);
                    free = new Vector2(hang.X - Position.X, hang.Z - Position.Z).Length() <= R + 0.82f + 0.4f && world.IsBoxFree(hang, R, H);
                }
                if (!free) continue;
                d -= c.LedgeNormal != Vector3.Zero ? GameSettings.LipPreference : 0f;
                if (d < bestD) { bestD = d; best = new Hold(c, n, hang); }
            }
        }
        if (best is not Hold h) return false;
        LeaveFeature(0.5f);
        Ledge = h.C;
        ledgeNormal = h.N;
        Velocity = Vector3.Zero;
        shimmyVelocity = 0f;
        climbHold = 0f;
        State = PlayerState.Hanging;
        StartMove(h.Hang, 0.3f, null, arc: 0.12f, face: -h.N);   // Roblox: 0.3 s with a 0.35-stud lift
        Leaps++;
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
        Position = SwingHands() - new Vector3(0f, GameSettings.SwingHandHeight, 0f);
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
