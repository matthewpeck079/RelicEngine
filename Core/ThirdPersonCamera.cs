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

    /// <summary>Direction the camera is looking (through the center of the screen).</summary>
    public Vector3 Forward => Vector3.Normalize(camera.Target - camera.Position);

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
        // 90, running straight across held the view at the split: input is by the view, so a held sideways key keeps
        // him exactly across it; panning behind him, holding a side curves him round in a wide circle, as in Uncharted.)
        float toward = MathF.Abs(d) <= 2f ? d : d > 0f ? d - MathF.PI : d + MathF.PI;
        Yaw += Math.Clamp(toward, -most, most);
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

    public void Follow(Vector3 focus, PhysicsWorld world, float dt)
    {
        sinceMouse += dt;
        float distanceWas = currentDistance;
        bool teleported = smoothFocus is not Vector3 was || Vector3.Distance(was, focus) > 4f;   // (or the first frame)
        bool cut = MathF.Abs(MathF.IEEERemainder(Yaw - yawWas, MathF.Tau)) + MathF.Abs(Pitch - pitchWas) > 0.15f;   // a cut to a new angle (a script, a respawn)
        yawWas = Yaw; pitchWas = Pitch;
        if (teleported || cut) sinceBlocked = 99f;   // a new shot: no slow easing out from the last one's wall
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

        // Slide the focus over the shoulder (but never into a wall).
        float sideOffset = shoulderX * shoulderNow;
        if (MathF.Abs(sideOffset) > 1e-3f)
        {
            var (_, right) = FlatBasis();
            Vector3 toSide = right * MathF.Sign(sideOffset);
            float offset = MathF.Abs(sideOffset);
            if (world.Raycast(focus, toSide, offset, out float sideHit, out _, BlocksCamera))
                offset = MathF.Max(0f, sideHit - 0.15f);
            focus += toSide * offset;
        }

        // A thin cone of rays, not one: the middle ray slipped past corners while the edge of the view went into the wall.
        // All start at the focus (always in open air), so hugging a wall doesn't pull the view in.
        float hard = baseDistance;
        Vector3 side = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY)), upward = Vector3.Cross(side, dir);
        for (int i = 0; i < 5; i++)
        {
            Vector3 edge = i switch { 1 => side, 2 => -side, 3 => upward, 4 => -upward, _ => Vector3.Zero } * CollisionRadius;
            Vector3 ray = dir * baseDistance + edge;
            float len = ray.Length();
            if (world.Raycast(focus, ray / len, len, out float hitDistance, out _, BlocksCamera))
                hard = MathF.Min(hard, MathF.Max(0.3f, hitDistance * (baseDistance / len) - CollisionPadding));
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
        if (wanted < currentDistance)
            // In fast but not in one frame (a snap read as a cut), and never so slowly it's behind most of the padding:
            // the view stays in front of the wall.
            currentDistance = hard <= soft ? MathF.Max(wanted, currentDistance - CollisionInSpeed * dt)
                                           : MathUtil.Lerp(currentDistance, wanted, MathUtil.Damp(WhiskerInRate, dt));
        else   // (out slowly after a wall, like a camera operator stepping back; a zoom or a pitch change as before)
            currentDistance = MathUtil.Lerp(currentDistance, wanted, MathUtil.Damp(sinceBlocked < 1.5f ? CollisionEaseOut : 6f, dt));
        sinceBlocked = wanted < baseDistance - 0.05f ? 0f : sinceBlocked + dt;
        currentDistance = MathF.Min(currentDistance, hard + CollisionPadding * 0.8f);
        distanceStep = MathF.Abs(currentDistance - distanceWas);
        if (!teleported && !cut && dt > 0f) distanceStepMax = MathF.Max(distanceStepMax, distanceStep);

        Vector3 position = focus + dir * currentDistance;
        if (MinHeight is float minY && position.Y < minY) position.Y = minY;

        camera.Position = position;
        camera.Target = focus;
    }

    /// <summary>Moves the view without changing where it orbits (screen shake). Call after Follow.</summary>
    public void Offset(Vector3 offset)
    {
        camera.Position += offset;
        camera.Target += offset;
    }
}
