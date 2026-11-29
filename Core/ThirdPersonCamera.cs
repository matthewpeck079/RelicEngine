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
    public float Pitch = 0.35f;
    public float Distance = 5f;

    public float MinDistance = 1.2f;
    public float MaxDistance = 9f;
    public float MinPitch = -0.35f;
    public float MaxPitch = 1.25f;
    public float MouseSensitivity = 0.0025f;
    public float ZoomStep = 0.5f;
    public float CollisionPadding = 0.25f;

    // Over-the-shoulder aiming. AimBlend goes 0 (normal) -> 1 (fully aimed in).
    public float AimBlend;
    public float AimDistance = 2.2f;
    public float ShoulderOffset = 0.6f;
    public float AimFov = 45f;
    public float BaseFov;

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
        Yaw -= d.X * MouseSensitivity;
        Pitch = Math.Clamp(Pitch + d.Y * MouseSensitivity, MinPitch, MaxPitch);

        float wheel = Input.MouseWheel;
        if (wheel != 0f)
            Distance = Math.Clamp(Distance - wheel * ZoomStep, MinDistance, MaxDistance);
    }

    /// <summary>Unit vector from the focus point toward the camera.</summary>
    public Vector3 OrbitDirection => new(
        MathF.Cos(Pitch) * MathF.Sin(Yaw),
        MathF.Sin(Pitch),
        MathF.Cos(Pitch) * MathF.Cos(Yaw));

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
        sinceMouse += dt;
        var flat = new Vector3(velocity.X, 0f, velocity.Z);
        if (sinceMouse < delay || AimBlend > 0.01f || flat.LengthSquared() < 9f) return;
        float target = MathF.Atan2(-flat.X, -flat.Z);   // the yaw that looks the way it's going
        float diff = MathF.IEEERemainder(target - Yaw, MathF.Tau);
        if (MathF.Abs(diff) > 2.2f) return;   // running toward the camera: leave it be
        float speed01 = Math.Clamp((flat.Length() - 3f) / 4f, 0f, 1f);
        Yaw += Math.Clamp(diff, -rate * dt * speed01, rate * dt * speed01);
    }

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

    public void Follow(Vector3 focus, PhysicsWorld world, float dt)
    {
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
        Vector3 dir = OrbitDirection;

        // Slide the focus over the right shoulder while aiming (but never into a wall).
        if (AimBlend > 0.001f)
        {
            var (_, right) = FlatBasis();
            float offset = ShoulderOffset * AimBlend;
            if (world.Raycast(focus, right, offset, out float sideHit, out _, BlocksCamera))
                offset = MathF.Max(0f, sideHit - 0.15f);
            focus += right * offset;
        }

        float baseDistance = MathUtil.Lerp(Distance + extraNow, AimDistance, AimBlend);
        camera.FovY = MathUtil.Lerp(BaseFov, AimFov, AimBlend);

        float wanted = baseDistance;
        if (world.Raycast(focus, dir, baseDistance, out float hitDistance, out _, BlocksCamera))
            wanted = MathF.Max(0.3f, hitDistance - CollisionPadding);

        // Snap in instantly so we never see through walls; ease back out.
        currentDistance = wanted < currentDistance
            ? wanted
            : MathUtil.Lerp(currentDistance, wanted, MathUtil.Damp(6f, dt));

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
