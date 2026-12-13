using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Cover, ported from the Roblox game's CoverController: walk up to something waist- to chest-high and press C. The
/// body plants against it and the camera swings round behind you to look over it. A / D slide along it (stopping at
/// its ends); aiming pops you out of the cover framing into the normal aim view; C again or holding away from it for a
/// moment leaves; jump goes over it (thin) or up onto it (deep), PlayerVault's moves, when it's low enough. The player stays Grounded the whole time (cover is a hold on top of standing).
/// Roblox planted the back against the face and looked away from it; here you face the cover, so it stands between
/// you and what you're shooting at, and the camera never sits inside it.
/// </summary>
public sealed partial class Player
{
    Collider? cover;
    Vector3 coverNormal, coverTangent, coverCenter;
    float coverS, coverHalf, coverOffset, coverExitHeld;
    bool coverRequested;
    float coverStepT;                 // how far into the side-step clip the slide is (s)
    bool coverStepLeft, coverStepping;
    float coverShoulderSet;           // the shoulder side cover last put the view on (0 = the player swapped it: leave it be)
    /// <summary>Side-stepping along cover this step: which way (his left?) and how far into the clip (FullBody.Draw).</summary>
    (string Clip, float T, float W)[]? CoverSideStep => InCover && coverStepping ? new[] { (coverStepLeft ? "strafe_left" : "strafe_right", coverStepT, 1f) } : null;

    /// <summary>Planted against cover (Roblox InCover).</summary>
    public bool InCover => cover != null;
    /// <summary>In cover and aiming over it (Roblox CoverAim): for the body / gun to pose.</summary>
    public bool CoverAim => InCover && IsAiming;
    /// <summary>Outward normal of the face you're behind (Roblox CoverNormal); zero out of cover.</summary>
    public Vector3 CoverNormal => InCover ? coverNormal : Vector3.Zero;
    /// <summary>What you're behind (null out of cover): a guard's round that lands on it is felt (Enemy.SuppressRound).</summary>
    public Collider? CoverCollider => cover;
    /// <summary>Something to take cover behind right now (for the prompt; refreshed each frame on the ground).</summary>
    public bool CoverAvailable { get; private set; }

    /// <summary>Cover in front of the feet along heading, or null. Rays fan out at 0, ±22, ±44 degrees.</summary>
    Collider? FindCover(Vector3 heading, out Vector3 normal, out float along)
    {
        normal = Vector3.Zero;
        along = 0f;
        Collider? best = null;
        float bestScore = float.MaxValue;
        Vector3 origin = Position + new Vector3(0f, 0.9f, 0f);   // waist height
        foreach (float off in (ReadOnlySpan<float>)[0f, 22f, -22f, 44f, -44f])
        {
            float a = MathF.Atan2(heading.X, heading.Z) + off * MathF.PI / 180f;
            var dir = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
            if (!world.Raycast(origin, dir, GameSettings.CoverReach, out float dist, out Collider? c, static c => c.Solid && (c.Visible || IsFlaggedCover(c)) && c.Owner == null) || c == null)
                continue;
            bool flagged = IsFlaggedCover(c);   // flagged "cover" in the level: always cover, a wall or a waist-high crate
            float top = c.Bounds.Max.Y - Position.Y;
            if (top < GameSettings.CoverMinTop || (!flagged && top > GameSettings.CoverMaxTop)) continue;
            Vector3 n = c.Bounds.SideFaceNormal(origin);
            if (n == Vector3.Zero) continue;
            Vector3 hitPoint = origin + dir * dist;
            // Nothing stacked on top (a crate under another isn't cover you can see or shoot over).
            Vector3 above = hitPoint - n * 0.05f;
            above.Y = c.Bounds.Max.Y + 0.02f;
            if (!flagged && world.Raycast(above, Vector3.UnitY, 1.57f, out _, out _, static c => c.Solid)) continue;
            // The face needs room for a body (no cover on a post).
            var t = new Vector3(n.Z, 0f, -n.X);
            Vector3 size = c.Bounds.Size;
            float half = (MathF.Abs(t.X) * size.X + MathF.Abs(t.Z) * size.Z) * 0.5f;
            if (half * 2f < 0.43f) continue;
            float score = dist + MathF.Abs(off) * 0.007f;
            if (score >= bestScore) continue;
            bestScore = score;
            best = c;
            normal = n;
            along = Vector3.Dot(hitPoint - c.Bounds.Center, t);
        }
        return best;
    }

    static bool IsFlaggedCover(Collider c) => c.Data is ThingData { Cover: true };

    /// <summary>The view's shoulder toward the cover's nearer end (+1 right): looking over it, the view's right is coverTangent.</summary>
    float OpenSide() => coverS >= 0f ? 1f : -1f;

    Vector3 CoverHeading() => Wish.LengthSquared() > 0.15f * 0.15f ? Vector3.Normalize(Wish) : Facing;

    Vector3 CoverSpot(float s)
    {
        Vector3 p = coverCenter + coverTangent * s + coverNormal * coverOffset;
        return new Vector3(p.X, Position.Y, p.Z);
    }

    bool TryEnterCover()
    {
        if (FindCover(CoverHeading(), out Vector3 n, out float along) is not { } c) return false;
        var t = new Vector3(n.Z, 0f, -n.X);
        Vector3 size = c.Bounds.Size;
        float half = MathF.Max((MathF.Abs(t.X) * size.X + MathF.Abs(t.Z) * size.Z) * 0.5f - 0.21f, 0f);
        float depth = (MathF.Abs(n.X) * size.X + MathF.Abs(n.Z) * size.Z) * 0.5f;
        Vector3 center = c.Bounds.Center;
        float s = Math.Clamp(along, -half, half);
        Vector3 spot = new Vector3(center.X, Position.Y, center.Z) + t * s + n * (depth + GameSettings.CoverStandOff);
        if (!world.IsBoxFree(spot, R, H)) return false;

        cover = c;
        coverNormal = n;
        coverTangent = t;
        coverCenter = new Vector3(center.X, 0f, center.Z);
        coverHalf = half;
        coverOffset = depth + GameSettings.CoverStandOff;
        coverS = s;
        coverExitHeld = 0f;
        tapFrom = null;   // a tap from before must not carry you off after leaving
        Position = spot;
        Velocity = Vector3.Zero;
        facingYaw = MathF.Atan2(-n.X, -n.Z);                // facing the cover
        camera.Yaw = MathF.Atan2(n.X, n.Z);                 // the view behind you, looking over it
        coverShoulderSet = camera.ShoulderSide = OpenSide();
        EventLog.Add(Name, "cover", FormattableString.Invariant($"in at {Position.X:0.00} {Position.Z:0.00}"));
        return true;
    }

    void LeaveCover(string why)
    {
        if (cover == null) return;
        cover = null;
        EventLog.Add(Name, "cover", "out: " + why);
    }

    /// <summary>One physics step in cover (instead of UpdateMovement).</summary>
    void UpdateCover(float dt)
    {
        if (cover == null) return;
        if (!world.Colliders.Contains(cover)) { LeaveCover("cover gone"); return; }
        if (coverRequested || jumpRequested)
        {
            LeaveCover("pressed");
            jumpBufferTimer = 0f;
            // Jump: over the cover (or up onto it) in one move, Uncharted's push forward or flank, the vault's own path.
            if (jumpRequested && !coverRequested && !IsAiming
                && Scan(-coverNormal, 0f, GameSettings.ClamberHeight, GameSettings.VaultReach + coverOffset, out var over))
                BeginVault(over, -coverNormal, pushing: false);
            return;
        }

        // Holding away from it for a moment steps out (and you walk off that way).
        Vector3 wish = WishDirection();
        coverExitHeld = Vector3.Dot(wish, coverNormal) > 0.65f ? coverExitHeld + dt : 0f;
        if (coverExitHeld > GameSettings.CoverExitHold) { LeaveCover("stepped away"); return; }

        // Slide along the face (camera-relative, so A / D read right from any angle), clamped to its ends. A side-step
        // (the body's clip, as made) moves him: each moment at the speed its planted foot slides in the clip, so the
        // foot stays put (the clip lurches and pauses within a step; at a steady pace the feet slid). Without a drawn
        // full-skeleton body, the steady CoverSlideSpeed.
        float slide = Vector3.Dot(wish, coverTangent);
        float pace = GameSettings.CoverSlideSpeed * MathF.Abs(slide);
        bool stepping = MathF.Abs(slide) > 0.2f;
        if (stepping)
        {
            var facingDir = new Vector3(MathF.Sin(facingYaw), 0f, MathF.Cos(facingYaw));
            bool left = Vector3.Dot(coverTangent * MathF.Sign(slide), Vector3.Cross(Vector3.UnitY, facingDir)) > 0f;
            if (left != coverStepLeft || !coverStepping) coverStepT = 0f;   // each way starts its step from the clip's start
            coverStepLeft = left;
            if (ClipBody?.SideStepSpeed(left, coverStepT) is float clip && clip >= 0f) pace = clip;
            coverStepT += dt;
        }
        float s = Math.Clamp(coverS + MathF.Sign(slide) * pace * dt, -coverHalf, coverHalf);
        Vector3 next = CoverSpot(s);
        bool moved = MathF.Abs(s - coverS) > 1e-5f && world.IsBoxFree(next, R, H);
        if (moved) { coverS = s; Position = next; }
        // The view sits over the shoulder on the open side (the nearer end), Uncharted's way, so the cover never fills the
        // screen; the player's own swap (X) holds until he leaves this cover.
        if (coverShoulderSet != 0f) coverShoulderSet = camera.ShoulderSide != coverShoulderSet ? 0f : (camera.ShoulderSide = OpenSide());
        coverStepping = stepping && moved;   // at an end he stands (no stepping on the spot)
        Velocity = (Position - PreviousPosition) / MathF.Max(dt, 1e-4f);   // the body's walk reads the slide
        Wish = coverTangent * slide;
        if (IsAiming)
        {
            var (camForward, _) = camera.FlatBasis();
            facingYaw = MathUtil.LerpAngle(facingYaw, MathF.Atan2(camForward.X, camForward.Z), MathUtil.Damp(GameSettings.AimTurnSharpness, dt));
        }
        else facingYaw = MathUtil.LerpAngle(facingYaw, MathF.Atan2(-coverNormal.X, -coverNormal.Z), MathUtil.Damp(GameSettings.TurnSharpness, dt));
    }

    public override void DrawUi()
    {
        if (IsDead) return;
        if (InCover) Hud.DrawPrompt($"Press {Input.KeyName(GameActions.Cover)} to leave cover");   // (the key cap comes from "Press C ...")
        else if (CoverAvailable) Hud.DrawPrompt($"Press {Input.KeyName(GameActions.Cover)} to take cover");
    }
}
