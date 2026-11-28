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

    public void Follow(Vector3 focus, PhysicsWorld world, float dt)
    {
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

        float baseDistance = MathUtil.Lerp(Distance, AimDistance, AimBlend);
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
