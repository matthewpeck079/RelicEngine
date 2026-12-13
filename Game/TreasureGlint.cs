using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A hidden collectible: a tiny golden glow on the ground, like the sparkle that gives
/// away loot in Uncharted. Glowing rays of light fan out from a bright core (always
/// facing the camera), slowly turn, pulse, and flare every few seconds.
/// Placed from the level's "glints" list, at exactly the position given.
/// Walk up to it and press Interact (E) to pick it up.
/// </summary>
public sealed class TreasureGlint : Entity
{
    static readonly Color RayColor = new((byte)255, (byte)205, (byte)90, (byte)210);
    static readonly Color CoreColor = new((byte)255, (byte)240, (byte)190, (byte)255);
    static readonly Color HaloColor = new((byte)255, (byte)190, (byte)60, (byte)60);
    static readonly Color GroundGlowColor = new((byte)255, (byte)180, (byte)50, (byte)45);

    readonly Vector3 position;   // on the surface
    public Vector3 Spot => position;   // where it is (for tools that describe the level)
    readonly Player player;
    readonly Action<Vector3> onCollected;   // given where it was, for the pickup sparkle
    readonly float phase;
    float time;
    bool playerInRange;

    public TreasureGlint(Vector3 surfacePosition, Player player, Action<Vector3> onCollected)
    {
        position = surfacePosition;
        this.player = player;
        this.onCollected = onCollected;
        phase = surfacePosition.X * 1.7f + surfacePosition.Z * 0.9f;
    }

    public override void Update(float dt)
    {
        time += dt;
        // In range is measured from the feet, since it's on the ground.
        playerInRange = player.CanUseWeapons // standing/jumping, not hanging or climbing
                        && Vector3.Distance(player.Position, position) < GameSettings.GlintInteractRadius;

        if (playerInRange && Input.IsPressed(GameActions.Interact))
        {
            onCollected(position + Vector3.UnitY * 0.1f);
            Destroy();
        }
    }

    public override void Draw3D(float alpha)
    {
        if (Scene == null) return;
        Camera3D cam = Scene.Camera;
        // Off screen: nothing to draw. Reach: the longest ray at full flare (1 + 1.6), or the biggest halo.
        if (!Culling.InView(cam, position, MathF.Max(GameSettings.GlintRayLength * 2.6f, 0.3f) + 0.15f, float.MaxValue, 1.25f)) return;

        // Billboard basis: rays lie in a plane facing the camera.
        Vector3 toCam = cam.Position - position;
        if (toCam.LengthSquared() < 1e-6f) return;
        toCam = Vector3.Normalize(toCam);
        Vector3 right = Vector3.Cross(Vector3.UnitY, toCam);
        right = right.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(right);
        Vector3 up = Vector3.Cross(toCam, right);

        // Lift slightly off the surface and toward the camera so the deck doesn't cut it.
        Vector3 center = position + Vector3.UnitY * 0.04f + toCam * 0.05f;

        float pulse = 0.8f + 0.2f * MathF.Sin(time * 5f + phase);
        float flare = MathF.Pow(MathF.Max(0f, MathF.Sin(time * 1.1f + phase)), 16f); // brief bright flash
        float length = GameSettings.GlintRayLength * (pulse + flare * 1.6f);
        float spin = time * GameSettings.GlintSpinSpeed;

        BeginBlendMode(BlendMode.Additive);

        // Soft glow pooled on the ground under it.
        DrawCylinder(position + Vector3.UnitY * 0.005f, 0.22f * pulse, 0.22f * pulse, 0.005f, 16, GroundGlowColor);

        // Rays: alternating long and short spikes, tapering to a point.
        int count = GameSettings.GlintRayCount;
        for (int i = 0; i < count; i++)
        {
            float angle = spin + i * MathF.Tau / count;
            float rayLength = length * (i % 2 == 0 ? 1f : 0.5f);
            Vector3 dir = right * MathF.Cos(angle) + up * MathF.Sin(angle);
            Vector3 side = Vector3.Normalize(Vector3.Cross(dir, toCam)) * GameSettings.GlintRayWidth;
            Vector3 tip = center + dir * rayLength;

            // Both windings so the ray shows no matter which side is facing us.
            DrawTriangle3D(center + side, center - side, tip, RayColor);
            DrawTriangle3D(center - side, center + side, tip, RayColor);
        }

        // Bright core inside layered halos, so it reads as a soft glow rather than a dot.
        DrawSphere(center, 0.03f + flare * 0.02f, CoreColor);
        DrawSphere(center, 0.07f * pulse + flare * 0.04f, HaloColor);
        DrawSphere(center, 0.13f * pulse + flare * 0.07f, HaloColor);
        DrawSphere(center, 0.2f * pulse + flare * 0.1f, new Color((byte)255, (byte)180, (byte)50, (byte)25));

        EndBlendMode();
    }

    public override void DrawUi()
    {
        if (!playerInRange) return;

        Hud.DrawPrompt($"Press {Input.KeyName(GameActions.Interact)} to pick up");
    }
}
