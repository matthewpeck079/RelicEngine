using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Vaulting: running into something knee- to waist-high (a log, a boulder, a low wall) takes you over it in one
/// move, a hand planted on top, instead of stopping dead. If it's too deep to clear, you mantle up onto it.
/// It only starts when you're moving into it, it's too tall to step up, and there's room to come down.
/// The numbers are in GameSettings ("Vaulting").
/// </summary>
public sealed partial class Player
{
    float vaultTimer, vaultDuration;
    Vector3 vaultStart, vaultEnd, vaultDir, vaultPlant;
    float vaultTop, vaultExitSpeed;
    bool vaultOver;   // true: over and down the far side; false: a mantle up onto the top

    /// <summary>How many vaults and mantles have been made (for scenarios and the self-test).</summary>
    public int Vaults { get; private set; }

    /// <summary>On the ground, moving at `speed` along `dir`, just blocked by something: vault it if it's the right size.</summary>
    bool TryStartVault(Vector3 dir, float speed)
    {
        if (speed < GameSettings.VaultMinSpeed || IsAiming || IsDead || landingTimer > 0f) return false;
        dir = Vector3.Normalize(new Vector3(dir.X, 0f, dir.Z));

        // What's in front of the shins.
        Vector3 probe = Position + new Vector3(0f, GameSettings.StepHeight * 0.5f, 0f);
        if (!world.Raycast(probe, dir, R + 0.6f, out float hitDist, out Collider? c, static k => k.Solid && k.Owner == null && !k.Fallen) || c == null)
            return false;
        var b = c.Bounds;
        float top = b.Max.Y;
        float rise = top - Position.Y;
        if (rise <= GameSettings.StepHeight || rise > GameSettings.VaultMaxHeight) return false;

        // How deep it is along the way we're going (from where we meet it to where we'd come out of its box).
        Vector3 entry = probe + dir * (hitDist + 0.01f);
        float depth = float.MaxValue;
        if (MathF.Abs(dir.X) > 1e-3f) depth = MathF.Min(depth, ((dir.X > 0 ? b.Max.X : b.Min.X) - entry.X) / dir.X);
        if (MathF.Abs(dir.Z) > 1e-3f) depth = MathF.Min(depth, ((dir.Z > 0 ? b.Max.Z : b.Min.Z) - entry.Z) / dir.Z);
        depth = MathF.Max(0f, depth);

        // Room over the top: a body standing on it just past the near edge.
        Vector3 onTop = new(entry.X + dir.X * MathF.Min(R + 0.1f, depth * 0.5f), top + PhysicsWorld.Skin, entry.Z + dir.Z * MathF.Min(R + 0.1f, depth * 0.5f));
        Vector3 end;
        bool over;
        if (depth <= GameSettings.VaultMaxDepth)
        {
            // Over: land on the far side, a body's width past it, on ground no higher than a step and not a long drop.
            Vector3 land = entry + dir * (depth + R + GameSettings.VaultLandGap);
            if (!world.Raycast(new Vector3(land.X, top + 0.6f, land.Z), -Vector3.UnitY, top + 0.6f - (Position.Y - 2.5f), out float down, out _, static k => k.Solid))
                return false;
            float groundY = top + 0.6f - down;
            if (groundY > Position.Y + GameSettings.StepHeight || groundY < Position.Y - 2.5f) return false;
            end = new Vector3(land.X, groundY + PhysicsWorld.Skin, land.Z);
            over = true;
            // The body clears the top at its middle, so that space must be free too (a body's height above it).
            if (!world.IsBoxFree(new Vector3(entry.X + dir.X * depth * 0.5f, top + 0.08f, entry.Z + dir.Z * depth * 0.5f), R, H)) return false;
        }
        else
        {
            // Mantle: up onto it, a little way in from the edge.
            end = onTop;
            over = false;
        }
        if (!world.IsBoxFree(end, R, H) || !world.IsBoxFree(onTop, R, H * 0.9f)) return false;

        vaultStart = Position;
        vaultEnd = end;
        vaultDir = dir;
        vaultTop = top;
        vaultOver = over;
        vaultPlant = new Vector3(entry.X + dir.X * 0.12f, top, entry.Z + dir.Z * 0.12f);
        vaultExitSpeed = MathF.Max(speed, GameSettings.WalkSpeed * 0.8f);
        vaultTimer = 0f;
        vaultDuration = over ? GameSettings.VaultTime : GameSettings.MantleTime;
        Velocity = Vector3.Zero;
        facingYaw = MathF.Atan2(dir.X, dir.Z);
        Vaults++;
        State = PlayerState.Vaulting;
        return true;
    }

    void UpdateVault(float dt)
    {
        Vector3 before = Position;
        vaultTimer += dt;
        float t = Math.Clamp(vaultTimer / vaultDuration, 0f, 1f);

        if (vaultOver)
        {
            // Up to just above the top by 40%, along it, then down the far side; across steadily (it's a running move).
            float across = MathUtil.SmoothStep(t * 0.85f + 0.15f * t * t);
            float clear = vaultTop + 0.08f;
            float y = t < 0.4f
                ? MathUtil.Lerp(vaultStart.Y, clear, MathUtil.SmoothStep(t / 0.4f))
                : MathUtil.Lerp(clear, vaultEnd.Y, MathUtil.SmoothStep((t - 0.4f) / 0.6f));
            Position = new Vector3(MathUtil.Lerp(vaultStart.X, vaultEnd.X, across), y, MathUtil.Lerp(vaultStart.Z, vaultEnd.Z, across));
        }
        else
        {
            // Mantle: up first, then onto it (like the climb-up from a hang, but quicker and from the ground).
            float up = MathUtil.SmoothStep(t / 0.65f);
            float forward = MathUtil.SmoothStep((t - 0.35f) / 0.65f);
            Position = new Vector3(MathUtil.Lerp(vaultStart.X, vaultEnd.X, forward), MathUtil.Lerp(vaultStart.Y, vaultEnd.Y, up),
                                   MathUtil.Lerp(vaultStart.Z, vaultEnd.Z, forward));
        }
        Velocity = (Position - before) / MathF.Max(dt, 1e-4f);   // for the body's pose and the camera

        if (t >= 1f)
        {
            Position = vaultEnd;
            // Keep running: come out of it at the speed you went in (a mantle comes out at a walk).
            Velocity = vaultDir * (vaultOver ? vaultExitSpeed : GameSettings.WalkSpeed * 0.5f);
            Velocity.Y = GameSettings.GroundStickVelocity;
            State = PlayerState.Grounded;
            coyoteTimer = GameSettings.CoyoteTime;
        }
    }
}
