using System.Numerics;
using Raylib_cs;

namespace RelicEngine.Core;

/// <summary>
/// Orbit camera that follows a focus point and pulls in when a wall is in the way.
/// Tunables are plain fields so the game can fill them from its settings module.
/// </summary>
public sealed class ThirdPersonCamera
{
    public float Yaw;
    public float Pitch = 0.105f;   // the Roblox camera's resting angle: 6 degrees down
    public float Distance = 5f;

    public float MinDistance = 1.2f;
    public float MaxDistance = 9f;
    public float MinPitch = -0.35f;
    public float MaxPitch = 1.25f;
    public float MouseSensitivity = 0.0025f;
    public float MouseAcceleration;            // extra turn for fast flicks: up to (1 + this) times, reached at...
    public float MouseAccelerationSpeed = 1500f;   // ...this mouse speed in pixels per second
    public float ZoomStep = 0.5f;
    public float CollisionPadding = 0.25f;
    public float CollisionRadius = 0.2f;    // how far round the view's line it keeps clear of walls (under the body's 0.35, so walking along a wall never pulls it in)

    // Over-the-shoulder aiming. AimBlend goes 0 (normal) -> 1 (fully aimed in).
    public float AimBlend;
    public float AimDistance = 2.2f;
    public float ShoulderOffset = 0.6f;
    public float AimFov = 45f;
    public float AimSensitivity = 1f;          // look speed while aimed in, as a share of MouseSensitivity
    public float BaseFov;

    // Distance, height and shoulder are curves keyed by pitch (the Roblox shoulder camera, after Naughty Dog's): looking
    // down raises and pulls the camera back, looking up drops it in low and close. Rows: pitch (degrees, + = looking
    // down), distance as a share of the level one, height (m), shoulder (share of the level one).
    public static readonly float[][] FollowCurve =
    [
        [-52f, 0.467f, -0.196f, 1.000f],
        [-25f, 0.711f, -0.125f, 1.067f],
        [0f, 1.000f, 0.054f, 1.000f],
        [35f, 1.133f, 0.304f, 0.867f],
        [68f, 1.289f, 0.482f, 0.733f],
    ];
    public static readonly float[][] AimCurve =
    [
        [-52f, 0.786f, -0.143f, 0.928f],
        [0f, 1.000f, -0.036f, 1.000f],
        [68f, 1.107f, 0.107f, 1.024f],
    ];
    public float FollowShoulder;                // m right of centre while exploring (a touch, not over the shoulder)

    // Shoulder side (1 right, -1 left), swapped by the player; the view slides across on a critically damped spring.
    public float ShoulderSide = 1f;
    public float ShoulderSwapFrequency = 9f;
    float shoulderNow = 1f, shoulderVel;

    // Cover and climbing framings, blended in by the game (targets 0..1).
    public float CoverTarget, ClimbTarget;
    public float CoverDistance = 2f, CoverHeight = 0.5f, CoverPitch = 0.14f, CoverShoulder = 0.64f, CoverFov = 66f, CoverRate = 7f;
    public float ClimbExtraDistance = 0.71f, ClimbShoulder = 0.09f, ClimbFov = 70f, ClimbRate = 4f;
    float coverNow, climbNow;

    // Whiskers: a fan of rays round the boom that ease the view in before an obstacle actually blocks it.
    // { yaw offset deg, pitch offset deg, share of the gap kept (0 = full pull-in, 1 = ignore) }
    public static readonly float[][] Whiskers =
    [
        [18f, 0f, 0.6f], [-18f, 0f, 0.6f], [36f, 0f, 0.82f], [-36f, 0f, 0.82f], [0f, 16f, 0.7f], [0f, -16f, 0.7f],
    ];
    public float WhiskerIgnoreNear = 0.79f;     // hits closer than this are the hard cast's job (a wall you're hugging)
    public float WhiskerInRate = 7f;

    static (float D, float H, float S) Sample(float[][] curve, float pitchDeg)
    {
        if (pitchDeg <= curve[0][0]) return (curve[0][1], curve[0][2], curve[0][3]);
        for (int i = 0; i < curve.Length - 1; i++)
        {
            float[] a = curve[i], b = curve[i + 1];
            if (pitchDeg > b[0]) continue;
            float t = MathUtil.SmoothStep((pitchDeg - a[0]) / (b[0] - a[0]));
            return (MathUtil.Lerp(a[1], b[1], t), MathUtil.Lerp(a[2], b[2], t), MathUtil.Lerp(a[3], b[3], t));
        }
        float[] l = curve[^1];
        return (l[1], l[2], l[3]);
    }

    /// <summary>Keep the camera above this height (e.g. the water surface). Null = no limit.</summary>
    public float? MinHeight;

    float currentDistance;
    Camera3D camera;

    public Camera3D Camera => camera;

    /// <summary>Direction the view points for play: aiming, throwing, shooting (the yaw and pitch; not the lean that keeps him in frame\n    /// close to a wall, which is only the picture's).</summary>
    public Vector3 Forward => Vector3.Normalize(playTarget - playAt);
    Vector3 playAt, playTarget = -Vector3.UnitZ;

    /// <summary>Where the view is for play (the origin of aim and shots): the picture's place, but never the rise over his head
    /// close to a wall.</summary>
    public Vector3 PlayPosition => playAt;

    /// <summary>Direction the picture looks (through the center of the screen), lean included.</summary>
    public Vector3 ViewForward => Vector3.Normalize(camera.Target - camera.Position);

    /// <summary>Kick the view upward (gun recoil).</summary>
    public void AddRecoil(float radians) => Pitch = Math.Clamp(Pitch - radians, MinPitch, MaxPitch);

    public ThirdPersonCamera(float fovY)
    {
        BaseFov = fovY;
        camera = new Camera3D(
            new Vector3(0f, 3f, 6f),
            Vector3.Zero,
            Vector3.UnitY,
            fovY,
            CameraProjection.Perspective);
        currentDistance = Distance;
    }

    public void HandleInput()
    {
        Vector2 d = Input.MouseDelta;
        if (d.LengthSquared() > 0.25f) sinceMouse = 0f;
        // Slight acceleration: by speed (pixels per second, so the same at any frame rate), from Input and Clock.
        float speed = d.Length() / MathF.Max(Clock.Delta, 1f / 240f);
        float gain = MouseSensitivity * (1f + MouseAcceleration * MathF.Min(speed / MouseAccelerationSpeed, 1f))
                     * MathUtil.Lerp(1f, AimSensitivity, AimBlend);
        Yaw -= d.X * gain;
        Pitch = Math.Clamp(Pitch + d.Y * gain, MinPitch, MaxPitch);

        float wheel = Input.MouseWheel;
        if (wheel != 0f)
            Distance = Math.Clamp(Distance - wheel * ZoomStep, MinDistance, MaxDistance);
    }

    /// <summary>
    /// Swing the view smoothly toward a point seen from `from` (the player's head): the look button, for points of
    /// interest. Sharper the higher `sharpness`; pitch stays within MinPitch..MaxPitch.
    /// </summary>
    public void SteerToward(Vector3 from, Vector3 target, float dt, float sharpness = 5f)
    {
        Vector3 d = target - from;
        float flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        if (flat < 1e-3f) return;
        float goalYaw = MathF.Atan2(-d.X, -d.Z);
        float goalPitch = Math.Clamp(-MathF.Atan2(d.Y, flat) + 0.12f, MinPitch, MaxPitch);   // a little above: the player stays in the frame
        float k = 1f - MathF.Exp(-sharpness * dt);
        Yaw += MathF.IEEERemainder(goalYaw - Yaw, MathF.Tau) * k;
        Pitch += (goalPitch - Pitch) * k;
    }

    /// <summary>Unit vector from the focus point toward the camera.</summary>
    public Vector3 OrbitDirection => Orbit(Yaw, Pitch);

    static Vector3 Orbit(float yaw, float pitch) => new(
        MathF.Cos(pitch) * MathF.Sin(yaw),
        MathF.Sin(pitch),
        MathF.Cos(pitch) * MathF.Cos(yaw));

    /// <summary>The shoulder the view sits over right now (1 right, -1 left, in between mid-swap).</summary>
    public float Shoulder => shoulderNow;

    /// <summary>Camera-relative movement axes flattened onto the ground.</summary>
    public (Vector3 Forward, Vector3 Right) FlatBasis()
    {
        var forward = new Vector3(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));
        var right = Vector3.Cross(forward, Vector3.UnitY);
        return (forward, right);
    }

    static bool BlocksCamera(Collider c) => c.BlocksCamera;

    // Smooth following: the view trails the player a little (more up and down, so jumps don't bounce it).
    Vector3? smoothFocus;
    public float FollowSharpness = 12f, FollowSharpnessUp = 4.5f;
    public float ExtraDistance;     // pulled back (sprinting)
    float extraNow;
    float sinceMouse = 99f;

    /// <summary>Swings the view in behind something moving this way (call each frame; does nothing for a while after the mouse moves).</summary>
    public void AutoTurn(Vector3 velocity, float rate, float delay, float dt)
    {
        var flat = new Vector3(velocity.X, 0f, velocity.Z);
        if (sinceMouse < delay || AimBlend > 0.01f || flat.LengthSquared() < 9f) return;
        float target = MathF.Atan2(-flat.X, -flat.Z);   // the yaw that looks the way it's going
        float diff = MathF.IEEERemainder(target - Yaw, MathF.Tau);
        if (MathF.Abs(diff) > 2.2f) return;   // running toward the camera: leave it be
        float speed01 = Math.Clamp((flat.Length() - 3f) / 4f, 0f, 1f);
        Yaw += Math.Clamp(diff, -rate * dt * speed01, rate * dt * speed01);
    }

    /// <summary>How far (radians, summed) SoftFollow has panned the view on its own. The player takes it back out of his
    /// input's frame while the same keys stay held, so the view coming round behind him doesn't steer him round in a
    /// circle (Player.WishDirection). The wall turn and the hanging AutoTurn still steer: backing into a wall, being
    /// turned along it is what keeps him in view.</summary>
    public float AutoTurned;

    /// <summary>
    /// Uncharted's exploring camera, only while the mouse is left alone (it waits `delay` s after the mouse last moved,
    /// then eases in over 0.6 s; any mouse move takes over at once). The view pans with him by how far across it he's
    /// running, at most `rate` rad/s: going away it comes round behind him, coming toward it pans to keep him (never
    /// spinning round), straight at it or away from it, nothing. Turning on the spot doesn't move it (it goes by his
    /// travel, not his facing). The pitch settles back to `restPitch`, so the ground ahead is in view again after a look
    /// up or down. Not while aiming or in cover (they frame over the shoulder).
    /// </summary>
    public void SoftFollow(Vector3 velocity, float rate, float delay, float restPitch, float pitchSettle, float dt)
    {
        if (AimBlend > 0.01f || CoverTarget > 0f) return;
        float ease = MathUtil.SmoothStep(Math.Clamp((sinceMouse - delay) / 0.6f, 0f, 1f));
        var flat = new Vector3(velocity.X, 0f, velocity.Z);
        float moving = Math.Clamp((flat.Length() - 1f) / 4f, 0f, 1f);   // a walk barely, a jog fully
        if (ease <= 0f || moving <= 0f) return;
        float d = MathF.IEEERemainder(MathF.Atan2(-flat.X, -flat.Z) - Yaw, MathF.Tau);   // off the view that looks his way
        float most = rate * dt * ease * moving * MathF.Abs(MathF.Sin(d));
        // In behind him; only clearly coming at the view (past about 115 degrees) does it pan to keep facing him. (Split at
        // 90, running straight across held the view at the split.) Its turns are summed in AutoTurned, which the player
        // takes back out of his input while the keys stay held: holding a side key he runs straight and the view comes
        // round behind him (it used to steer him round a 5.5 m circle, which the user found weird).
        float toward = MathF.Abs(d) <= 2f ? d : d > 0f ? d - MathF.PI : d + MathF.PI;
        float step = Math.Clamp(toward, -most, most);
        Yaw += step;
        AutoTurned += step;
        Pitch = MathUtil.Lerp(Pitch, restPitch, MathUtil.Damp(pitchSettle * ease * moving, dt));
    }

    /// <summary>Scenarios: seconds since the mouse last moved the view.</summary>
    public float SinceMouse => sinceMouse;

    // Look-ahead: the view leads a little the way the player is going, so you see more of where you're heading.
    Vector3 leadNow;

    // Climb lift: while hanging or climbing, the view rises so the next ledge is in frame, not the back of your head.
    float liftNow;

    /// <summary>Raise the view by `lift` m (0 = not), easing toward it this quickly.</summary>
    public void ClimbLift(float lift, float sharpness, float dt) => liftNow = MathUtil.Lerp(liftNow, lift, MathUtil.Damp(sharpness, dt));

    /// <summary>Lead the view along this (flat) velocity: `seconds` of it, at most `max` m, eased in and out.</summary>
    public void LookAhead(Vector3 velocity, float seconds, float max, float sharpness, float dt)
    {
        var flat = new Vector3(velocity.X, 0f, velocity.Z) * seconds;
        if (flat.Length() > max) flat = Vector3.Normalize(flat) * max;
        if (AimBlend > 0.01f) flat = Vector3.Zero;   // aiming frames over the shoulder instead
        leadNow = Vector3.Lerp(leadNow, flat, MathUtil.Damp(sharpness, dt));
    }

    public float CollisionEaseOut = 2.5f;   // how quickly the view eases back out once a wall behind it is gone
    public float CollisionInSpeed = 15f;    // m/s the view pulls in at most when a wall comes behind it (0.25 m a frame)
    float sinceBlocked = 99f;               // seconds since a wall last pulled the view in
    float yawWas, pitchWas;
    float distanceStep, distanceStepMax;    // scenarios: how far the view's distance moved this frame, and the most it ever has (m)

    // A wall squeezing the view, with the mouse left alone, turns it round him toward the side with room (set by the game
    // each frame: only where the soft follow would run). WallTurning: scenarios, it's turning now.
    public bool WallTurn;
    public float LeanMost = 0.8f, RiseMost = 0.5f;   // close to a wall: how far the view may lean toward him (rad) and rise over his head (m)
    float riseNow;                                   // the rise now (it moves 0.04 m a frame at most)
    public Vector3 PlayerVelocity;   // (set by the game each frame: how fast he's closing on the view)
    public float WallTurnDelay = 0.4f, WallTurnRate = 2.5f, WallTurnAhead = 0.5f;
    public bool WallTurning { get; private set; }
    /// <summary>Seconds since the last cut to a new shot (a script's camera, a teleport, a respawn).</summary>
    public float SinceCut { get; private set; }
    float turnSide;                 // the way this squeeze's turn goes (kept while it lasts)
    float turnFrom = float.NaN;     // the yaw this squeeze began at
    /// <summary>How far (m) walls hold the view in from where it wants to be (0 = not at all; a close shot asked for isn't).</summary>
    public float PulledIn { get; private set; }
    Vector3 offsetWas;                     // the view's place relative to the focus last frame
    float positionStep, positionStepMax;     // scenarios: how far that moved this frame (no cuts, no mouse), and the most it ever has (m)
    /// <summary>Set by a scenario's scripted camera when it moves the view this frame: never counted in the step limits
    /// above, however small (a 0.14 rad script turn, under the cut threshold, read as a 0.44 m jump).</summary>
    public bool ScriptMoved;

    // How far back the view could go from `from` along `dir` before a wall (less the padding).
    float Boom(PhysicsWorld world, Vector3 from, Vector3 dir, float length) =>
        world.Raycast(from, dir, length, out float hit, out _, BlocksCamera) ? MathF.Max(0f, hit - CollisionPadding) : length;

    // How far the focus can go this way before a wall (stopping 0.15 m short).
    static float Room(PhysicsWorld world, Vector3 from, Vector3 way, float most) =>
        world.Raycast(from, way, most, out float hit, out _, BlocksCamera) ? MathF.Max(0f, hit - 0.15f) : most;

    public void Follow(Vector3 focus, PhysicsWorld world, float dt)
    {
        sinceMouse += dt;
        float distanceWas = currentDistance;
        bool teleported = smoothFocus is not Vector3 was || Vector3.Distance(was, focus) > 4f;   // (or the first frame)
        bool cut = MathF.Abs(MathF.IEEERemainder(Yaw - yawWas, MathF.Tau)) + MathF.Abs(Pitch - pitchWas) > 0.15f;   // a cut to a new angle (a script, a respawn)
        float yawStep = WallTurning ? MathF.Abs(MathF.IEEERemainder(Yaw - yawWas, MathF.Tau)) : 0f;   // how far its own turn swung it round since last frame
        yawWas = Yaw; pitchWas = Pitch;
        if (teleported || cut) sinceBlocked = 99f;   // a new shot: no slow easing out from the last one's wall
        SinceCut = teleported || cut ? 0f : SinceCut + dt;
        if (liftNow > 1e-3f)
        {
            // Never lift into an overhang: stop short of whatever is above.
            float lift = liftNow;
            if (world.Raycast(focus, Vector3.UnitY, lift, out float upHit, out _, BlocksCamera)) lift = MathF.Max(0f, upHit - 0.25f);
            focus.Y += lift;
        }
        if (leadNow.LengthSquared() > 1e-6f)
        {
            // Never lead into a wall: stop short of whatever is in the way.
            float len = leadNow.Length();
            Vector3 d = leadNow / len;
            if (world.Raycast(focus, d, len, out float leadHit, out _, BlocksCamera)) len = MathF.Max(0f, leadHit - 0.3f);
            focus += d * len;
        }
        if (smoothFocus is not Vector3 sf || Vector3.Distance(sf, focus) > 4f) sf = focus;   // a teleport: snap
        float kx = MathUtil.Damp(FollowSharpness, dt), ky = MathUtil.Damp(FollowSharpnessUp, dt);
        sf = new Vector3(MathUtil.Lerp(sf.X, focus.X, kx), MathUtil.Lerp(sf.Y, focus.Y, ky), MathUtil.Lerp(sf.Z, focus.Z, kx));
        smoothFocus = sf;
        focus = sf;
        Vector3 anchor = sf;
        extraNow = MathUtil.Lerp(extraNow, ExtraDistance, MathUtil.Damp(2.5f, dt));
        coverNow = MathUtil.Lerp(coverNow, CoverTarget, MathUtil.Damp(CoverRate, dt));
        climbNow = MathUtil.Lerp(climbNow, ClimbTarget, MathUtil.Damp(ClimbRate, dt));
        float coverT = MathUtil.SmoothStep(coverNow), climbT = MathUtil.SmoothStep(climbNow);
        float sdt = MathF.Min(dt, 1f / 20f), w = ShoulderSwapFrequency;   // the swap spring (capped step: stable on a hitch)
        shoulderVel += (-2f * w * shoulderVel - w * w * (shoulderNow - ShoulderSide)) * sdt;
        shoulderNow += shoulderVel * sdt;

        // Framing from the pitch curves, blended follow -> aim, then climbing and cover on top.
        float pitchDeg = Pitch * 180f / MathF.PI;
        var (fd, fh, fs) = Sample(FollowCurve, pitchDeg);
        var (ad, ah, asx) = Sample(AimCurve, pitchDeg);
        float baseDistance = MathUtil.Lerp((Distance + extraNow) * fd, AimDistance * ad, AimBlend) + ClimbExtraDistance * climbT;
        float shoulderX = MathUtil.Lerp(MathUtil.Lerp(FollowShoulder * fs, ShoulderOffset * asx, AimBlend), ClimbShoulder, climbT);
        baseDistance = MathUtil.Lerp(baseDistance, CoverDistance, coverT);
        shoulderX = MathUtil.Lerp(shoulderX, CoverShoulder, coverT);
        focus.Y += MathUtil.Lerp(fh, ah, AimBlend) + CoverHeight * coverT;
        camera.FovY = MathUtil.Lerp(MathUtil.Lerp(MathUtil.Lerp(BaseFov, AimFov, AimBlend), ClimbFov, climbT), CoverFov, coverT);
        Vector3 dir = Orbit(Yaw, Pitch + CoverPitch * coverT);   // cover tips the view down over the top

        // Where the focus would be over the shoulder (never into a wall): what the wall checks below measure from.
        float sideOffset = shoulderX * shoulderNow;
        Vector3 centreFocus = focus;
        var (_, flatRight) = FlatBasis();
        if (MathF.Abs(sideOffset) > 1e-3f)
        {
            Vector3 toSide = flatRight * MathF.Sign(sideOffset);
            focus += toSide * MathF.Min(MathF.Abs(sideOffset), Room(world, centreFocus, toSide, MathF.Abs(sideOffset) + 0.15f));
        }
        float squeezeWeight = (1f - AimBlend) * (1f - coverT) * (1f - climbT);   // (aiming, cover and climbing frame themselves)
        float centre = Boom(world, focus, dir, baseDistance);
        // Coming at the view, it looks WallTurnAhead seconds of that further back, so the turn starts as the wall comes within
        // reach, before the pull-in has to happen (backing into a wall, the view was over his head for 0.3 s first).
        float flatLen = MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
        float closing = flatLen > 1e-3f ? Math.Clamp((PlayerVelocity.X * dir.X + PlayerVelocity.Z * dir.Z) / flatLen * WallTurnAhead, 0f, 4f) : 0f;
        float reach = baseDistance + closing;
        float ahead = closing > 0.01f ? Boom(world, focus, dir, reach) : centre;
        bool squeezed = ahead < reach - 0.3f;

        // 1. A wall squeezing the view, the mouse left alone: turn round him first, toward the nearest side with room,
        // keeping the distance, the way a camera operator steps sideways (backed flat to a wall, it ends up looking along
        // the wall at his side). Eased, never more than WallTurnRate; the mouse always wins (it waits WallTurnDelay).
        // Each frame it heads for the smallest turn from here that makes room (20 degrees a step), but never more than 160
        // degrees from where this squeeze began (round a truck there's room nowhere near: it would go all the way round);
        // while the mouse moves it never turns (the player has it); it waits WallTurnDelay after the last move.
        WallTurning = false;
        if (!squeezed || teleported || cut) turnFrom = float.NaN;
        if (squeezed && float.IsNaN(turnFrom)) turnFrom = Yaw;
        if (WallTurn && squeezed && squeezeWeight > 0.99f && sinceMouse > WallTurnDelay && !teleported && !cut)
        {
            float enough = MathF.Max(reach * 0.75f, MathF.Min(ahead + 0.5f, reach)), found = 0f;
            float prefer = turnSide != 0f ? turnSide : MathF.Sign(sideOffset) is var sg && sg != 0f ? sg : 1f;
            for (int k = 1; k <= 6 && found == 0f; k++)
                for (int j = 0; j < 2 && found == 0f; j++)
                {
                    float a = (j == 0 ? prefer : -prefer) * k * 0.349f;
                    if (MathF.Abs(MathF.IEEERemainder(Yaw + a - turnFrom, MathF.Tau)) > 2.8f) continue;
                    if (Boom(world, focus, Orbit(Yaw + a, Pitch), reach) >= enough) found = a;
                }
            if (found != 0f)
            {
                turnSide = MathF.Sign(found);
                float ease = MathUtil.SmoothStep(Math.Clamp((sinceMouse - WallTurnDelay) / 0.3f, 0f, 1f));
                float turn = MathF.Min(MathF.Abs(found) * 3f, WallTurnRate) * ease * dt;   // slows as it gets there
                // ...and with the pull-in never more than 0.24 m a frame round him (the last frame's pull-in, as the guide)
                turn = MathF.Min(turn, MathF.Sqrt(MathF.Max(0f, 0.0576f - distanceStep * distanceStep)) / MathF.Max(currentDistance, 0.3f));
                Yaw += turnSide * turn;   // (not in AutoTurned: backing into a wall it steers him along it, which keeps him in view)
                WallTurning = true;
            }
        }
        if (!squeezed) turnSide = 0f;

        // 2. Where turning can't make room (a corner, a doorway, the mouse in use), the shoulder offset shrinks as a wall
        // holds the view in, so the view never goes so far aside that he leaves the picture: at most about 25 degrees
        // off him (0.47 x the distance), so right in at him it's behind his head, not beside it looking at nothing.
        float lateral = sideOffset;
        float gate = Math.Clamp(PulledIn / 0.5f, 0f, 1f) * squeezeWeight;   // (not aiming, in cover or climbing)
        float most = MathUtil.Lerp(10f, MathF.Max(0.47f * currentDistance, 0.02f), gate);
        lateral = Math.Clamp(lateral, -most, most);
        focus = centreFocus;
        if (MathF.Abs(lateral) > 1e-3f)
        {
            Vector3 way = flatRight * MathF.Sign(lateral);
            float off = MathF.Abs(lateral);
            if (world.Raycast(centreFocus, way, off, out float sideHit, out _, BlocksCamera)) off = MathF.Max(0f, sideHit - 0.15f);
            focus += way * off;   // (over the shoulder, never into a wall)
        }

        // A thin cone of rays, not one: the middle ray slipped past corners while the edge of the view went into the wall.
        // All start at the focus (always in open air), so hugging a wall doesn't pull the view in.
        // (No floor of 0.3 m any more: in a corner that put the view past the second wall. Right in at his head, he dissolves.)
        float hard = baseDistance, wall = float.MaxValue;
        Vector3 side = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY)), upward = Vector3.Cross(side, dir);
        for (int i = 0; i < 5; i++)
        {
            Vector3 edge = i switch { 1 => side, 2 => -side, 3 => upward, 4 => -upward, _ => Vector3.Zero } * CollisionRadius;
            Vector3 ray = dir * baseDistance + edge;
            float len = ray.Length();
            if (world.Raycast(focus, ray / len, len, out float hitDistance, out _, BlocksCamera))
            {
                wall = MathF.Min(wall, hitDistance * (baseDistance / len));
                hard = MathF.Min(hard, MathF.Max(0.05f, wall - CollisionPadding));
            }
        }

        // Whiskers (not while aiming): ease in before the boom is actually blocked.
        float soft = baseDistance, whiskerWeight = 1f - AimBlend;
        if (whiskerWeight > 0.01f)
            foreach (var wk in Whiskers)
            {
                const float Deg = MathF.PI / 180f;
                Vector3 wd = Orbit(Yaw + wk[0] * Deg, Math.Clamp(Pitch - wk[1] * Deg, MinPitch - 0.3f, MaxPitch + 0.3f));
                if (world.Raycast(focus, wd, baseDistance, out float h, out _, BlocksCamera) && h > WhiskerIgnoreNear)
                    soft = MathF.Min(soft, MathUtil.Lerp(baseDistance, h + (baseDistance - h) * wk[2], whiskerWeight));
            }

        // A hard hit snaps in at once so we never see through walls; whiskers ease in; the way back out eases.
        float wanted = MathF.Min(hard, soft);
        // (with the view also swinging round him this frame, the pull-in gives way so the two stay a 0.25 m step; the wall
        // cap below still keeps it in front of the wall)
        float arc = yawStep * currentDistance;   // (only its own turn: a mouse move pulls in as before)
        float inRoom = MathF.Sqrt(MathF.Max(0f, 0.0625f - arc * arc));
        if (wanted < currentDistance)
            // In fast but not in one frame (a snap read as a cut), and never so slowly it's behind most of the padding:
            // the view stays in front of the wall.
            currentDistance = hard <= soft ? MathF.Max(wanted, currentDistance - MathF.Min(CollisionInSpeed * dt, inRoom))
                                           : MathUtil.Lerp(currentDistance, wanted, MathUtil.Damp(WhiskerInRate, dt));
        else   // (out slowly after a wall, like a camera operator stepping back; a zoom or a pitch change as before)
            currentDistance = MathUtil.Lerp(currentDistance, wanted, MathUtil.Damp(sinceBlocked < 1.5f ? CollisionEaseOut : 6f, dt));
        sinceBlocked = wanted < baseDistance - 0.05f ? 0f : sinceBlocked + dt;
        currentDistance = MathF.Min(currentDistance, MathF.Min(hard + CollisionPadding * 0.8f, MathF.Max(0.05f, wall - 0.05f)));
        // Only a wall: easing back out after a pitch change or a zoom isn't being held in (the lean and the fade go by this).
        PulledIn = sinceBlocked < 1.5f ? MathF.Max(0f, baseDistance - currentDistance) : 0f;
        distanceStep = MathF.Abs(currentDistance - distanceWas);
        if (!teleported && !cut && !ScriptMoved && dt > 0f) distanceStepMax = MathF.Max(distanceStepMax, distanceStep);

        Vector3 position = focus + dir * currentDistance;
        Vector3 look = -dir;
        playAt = position;
        if (MinHeight is float lowest && playAt.Y < lowest) playAt.Y = lowest;

        // 4. Held right in by a wall, he stays in the picture: the view rises a little over his head (never into anything
        // above) and tips toward his chest just enough that he's in frame, the nearer the more (at most LeanMost: flatter left
        // him off screen with the wall at his back). The mouse still turns it (only where it looks leans, not the yaw that
        // steers him); not aiming, in cover or climbing.
        float keep = Math.Clamp(PulledIn / 0.5f, 0f, 1f) * squeezeWeight;
        if (keep <= 0.01f) riseNow = 0f;
        else
        {
            float rise = keep * Math.Clamp(1f - currentDistance / 1.5f, 0f, 1f) * RiseMost;
            if (world.Raycast(position, Vector3.UnitY, rise + 0.2f, out float upHit, out _, BlocksCamera)) rise = MathF.Max(0f, upHit - 0.2f);
            riseNow = teleported || cut ? rise : riseNow + Math.Clamp(rise - riseNow, -0.04f, 0.04f);   // (at most 0.04 m a frame: on top of a 0.25 m pull-in it stays a step)
            position.Y += riseNow;
            Vector3 toChest = centreFocus - new Vector3(0f, 0.45f, 0f) - position;
            if (toChest.LengthSquared() > 1e-4f)
            {
                toChest = Vector3.Normalize(toChest);
                float off = MathF.Acos(Math.Clamp(Vector3.Dot(look, toChest), -1f, 1f));
                float inFrame = camera.FovY * (MathF.PI / 360f) * 0.7f;   // well inside the frame's top and bottom edges
                Vector3 axis = Vector3.Cross(look, toChest);
                if (off > inFrame && axis.LengthSquared() > 1e-8f)
                    look = Vector3.Transform(look, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Min(off - inFrame, LeanMost) * keep));
            }
        }

        if (MinHeight is float minY && position.Y < minY) position.Y = minY;
        positionStep = Vector3.Distance(position - anchor, offsetWas);
        offsetWas = position - anchor;
        if (!teleported && !cut && !ScriptMoved && dt > 0f && sinceMouse > dt) positionStepMax = MathF.Max(positionStepMax, positionStep);
        ScriptMoved = false;

        playTarget = focus;   // (aiming and throwing go by the view as it was before any rise or lean: exactly the old numbers)
        camera.Position = position;
        camera.Target = keep > 0.01f ? position + look * MathF.Max(currentDistance, 1f) : focus;   // (exactly as before when nothing leans)
    }

    /// <summary>Moves the view without changing where it orbits (screen shake). Call after Follow.</summary>
    public void Offset(Vector3 offset)
    {
        camera.Position += offset;
        camera.Target += offset;
        playAt += offset;
        playTarget += offset;
    }
}
