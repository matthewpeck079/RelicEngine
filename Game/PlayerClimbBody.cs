using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The climbing states drawn with the climbing mocap, as made (FullBody.DrawAt; the clips' numbers are the body's
/// _climb.json): hanging (ledge_hang), shimmying (ledge_shimmy_right / _left, moved by the clip's own pace and phased by
/// the ground the hands have covered, so a planted hand stays put), the pull-up (ledge_climb_up, the body moved by the
/// clip's hips), ladders (ladder_climb, phased by height so the feet land on the rungs) and pipes (pipe_climb). Each
/// clip's root is placed so its hands are where the game holds on. Leaps are the air clips between two hangs
/// (FullBody.Draw). Anything without a clip (bars, ropes, the vault) still follows the rig's code pose.
/// </summary>
public sealed partial class Player
{
    const string ClimbUpClip = "ledge_climb_up";
    const float ClimbUpFeetOn = 1.6f;   // ledge_climb_up: by here (s) the knee is on the top and the hands come off (the root may slide)

    float climbDuration = 1f;           // this pull-up's length (s)
    float climbClipFrom, climbClipTo;   // the part of ledge_climb_up it plays
    float shimmyTravel;                 // the hands' way along the wall so far (+ right): the shimmy clip's place
    Vector3 hangFeetWas;
    bool hangDrawn;
    float hangClipT;

    /// <summary>The climbing clip drawn this frame ("" when none: on the ground, in the air, or a code pose). Scenarios.</summary>
    public string ClimbClip { get; private set; } = "";

    /// <summary>Start the pull-up, playing ledge_climb_up from `from` (s); from &lt; 0 (over a ladder's or pipe's top):
    /// from where the clip has as far left to rise as there is to go.</summary>
    void BeginClimbUp(float from)
    {
        float start = GameSettings.ClimbUpClipStart, to = GameSettings.ClimbUpClipEnd;
        if (from < 0f)
        {
            from = start;
            if (fullBody is FullBody b && b.Has(ClimbUpClip))
            {
                float need = climbEnd.Y - climbStart.Y, endY = b.HipsAt(ClimbUpClip, to).Y;
                for (float s = start; s < to - 0.3f; s += 0.02f)
                    if (endY - b.HipsAt(ClimbUpClip, s).Y <= need) { from = s; break; }
            }
        }
        climbClipFrom = from;
        climbClipTo = to;
        climbDuration = GameSettings.ClimbUpTime * (to - from) / MathF.Max(to - start, 1e-3f);
        climbTimer = 0f;
        State = PlayerState.ClimbingUp;
    }

    /// <summary>How far through the pull-up's rise and its way in onto the top (0..1 each) at t (0..1 of it): as the
    /// clip's hips go, or (no body drawn yet) a code curve.</summary>
    (float Up, float Forward) ClimbUpProgress(float t)
    {
        if (fullBody is FullBody b && b.Has(ClimbUpClip))
        {
            Vector3 h0 = b.HipsAt(ClimbUpClip, climbClipFrom), h = b.HipsAt(ClimbUpClip, MathUtil.Lerp(climbClipFrom, climbClipTo, t)) - h0;
            Vector3 e = b.HipsAt(ClimbUpClip, climbClipTo) - h0;
            return (Math.Clamp(h.Y / MathF.Max(e.Y, 1e-3f), 0f, 1f), Math.Clamp(h.Z / MathF.Max(e.Z, 1e-3f), 0f, 1f));
        }
        return (MathUtil.SmoothStep(t / 0.6f), MathUtil.SmoothStep((t - 0.5f) / 0.5f));
    }

    /// <summary>Where a hanging clip's root goes so its hands lie on the lip the feet hang from: the lip's edge
    /// `lip forward` ahead of the root and `lip up` over it (the body hangs closer in than its collision box).</summary>
    Vector3 HangRoot(FullBody full, string clip, Vector3 feet)
    {
        float f = full.Mark(clip, "lip", 1), u = full.Mark(clip, "lip", 2);
        if (float.IsNaN(f)) { f = full.Mark("ledge_hang", "lip", 1); u = full.Mark("ledge_hang", "lip", 2); }
        if (float.IsNaN(f)) return feet;
        Vector3 root = feet - ledgeNormal * (R + PhysicsWorld.Skin * 2f - f) + Vector3.UnitY * (GameSettings.HangHandHeight - u);
        // The clip hangs straight, its knees and thighs `body_front` ahead of the root: a stone right under this one (a
        // column of them) would cut into them, so the body stands off it that far (up to 0.25 m; the hands then sit that
        // far out from the edge). Scenarios: player.HangStandOff.
        float front = full.Mark("ledge_hang", "body_front", 1) + 0.02f, push = 0f;
        if (!float.IsNaN(front))
            for (float y = 0.3f; y < 1.45f; y += 0.08f)
            {
                Vector3 from = root + Vector3.UnitY * y + ledgeNormal * 0.5f;
                if (world.Raycast(from, -ledgeNormal, 0.5f + front, out float d, out _, static c => c.Solid))
                    push = MathF.Max(push, front - (d - 0.5f));   // (d - 0.5: how far behind the root that surface is)
            }
        HangStandOff = MathF.Min(push, 0.25f);
        return root + ledgeNormal * HangStandOff;
    }

    /// <summary>How far the hanging body was last stood off the wall under the hold (see HangRoot). Scenarios.</summary>
    public float HangStandOff { get; private set; }

    /// <summary>How much nearer the wall than the collision box a hanging body is drawn (its hands on the lip).</summary>
    float HangInset(FullBody full) => float.IsNaN(full.Mark("ledge_hang", "lip", 1)) ? 0f : R + PhysicsWorld.Skin * 2f - full.Mark("ledge_hang", "lip", 1);

    /// <summary>Draw this climbing state with its clip; false when there's none for it (the caller draws the code pose).</summary>
    bool DrawClimb(FullBody full, Vector3 feet, float dt)
    {
        Color tint = Color.White;
        float rim = GameSettings.CharacterRim;
        bool hanging = State == PlayerState.Hanging && Ledge != null;
        if (!hanging) hangDrawn = false;
        switch (State)
        {
            case PlayerState.Hanging when Ledge != null && full.Has("ledge_hang"):
            {
                // The shimmy's place: how far the feet went along the wall (not round a corner, not a step or a leap).
                float moved = Vector3.Dot(feet - hangFeetWas, HangRight);
                if (hangDrawn && !moving && MathF.Abs(moved) < 0.1f) shimmyTravel += moved;
                hangFeetWas = feet;
                hangDrawn = true;
                string clip = "ledge_hang";
                string shimmy = shimmyVelocity > 0f ? "ledge_shimmy_right" : "ledge_shimmy_left";
                float t;
                if (!moving && MathF.Abs(shimmyVelocity) > 0.03f && full.Has(shimmy))
                {
                    clip = shimmy;
                    t = shimmyTravel * MathF.Sign(shimmyVelocity) / full.Mark(shimmy, "travel_per_cycle") * full.Mark(shimmy, "cycle_seconds");
                }
                else t = hangClipT += dt;
                full.DrawAt(HangRoot(full, "ledge_hang", feet), facingYaw, clip, t, true, dt, tint, rim);
                ClimbClip = clip;
                return true;
            }
            case PlayerState.ClimbingUp when full.Has(ClimbUpClip):
            {
                float u = Math.Clamp(climbTimer / climbDuration, 0f, 1f), tc = MathUtil.Lerp(climbClipFrom, climbClipTo, u);
                Vector3 fwd = -ledgeNormal;
                bool fromLedge = climbClipFrom <= GameSettings.ClimbUpClipStart + 1e-3f;
                // From a hang: the hands on the lip. From a ladder's or pipe's top: the hips where the climber's are.
                Vector3 from = fromLedge ? HangRoot(full, ClimbUpClip, climbStart)
                                         : climbStart - Vector3.UnitY * (full.HipsAt(ClimbUpClip, climbClipFrom).Y - full.HipsAt(ClimbUpClip, 0f).Y);
                // Standing at the end: the feet (under the hips) on the top where the game stands him.
                Vector3 end = full.HipsAt(ClimbUpClip, climbClipTo);
                float stand = full.Mark(ClimbUpClip, "ledge_top");
                Vector3 to = climbEnd - Vector3.UnitY * (float.IsNaN(stand) ? end.Y - full.HipsAt("idle", 0f).Y : stand) - fwd * end.Z;
                // What the clip and the game disagree on slides the root while the feet are on the top, not while hanging.
                float w = MathUtil.SmoothStep((tc - ClimbUpFeetOn) / MathF.Max(climbClipTo - ClimbUpFeetOn, 1e-3f));
                full.DrawAt(Vector3.Lerp(from, to, fromLedge ? w : u), facingYaw, ClimbUpClip, tc, false, dt, tint, rim);
                ClimbClip = ClimbUpClip;
                return true;
            }
            case PlayerState.OnPole when OnFeature is ClimbFeature f:
            {
                bool ladder = f.Kind == ClimbFeature.Kinds.Ladder;
                string clip = ladder ? "ladder_climb" : "pipe_climb";
                if (!full.Has(clip)) return false;
                float grip = full.Mark(clip, "grip", 1);
                if (float.IsNaN(grip)) return false;
                // The hands `grip` ahead of the root, on the rungs' plane (the ladder's middle) or round the pipe; the clip
                // at the place UpdatePole moves him by (sliding down a pipe, the hands hold theirs).
                Vector3 hold = ladder ? feet - poleNormal * (f.HalfThick + R + PhysicsWorld.Skin * 4f + GameSettings.PoleGap)
                                      : new Vector3(f.Bounds.Center.X, feet.Y, f.Bounds.Center.Z);
                hold.Y = feet.Y;
                Vector3 sway = Vector3.Transform(full.ClimbSway(clip, poleClipT), Quaternion.CreateFromAxisAngle(Vector3.UnitY, facingYaw));
                full.DrawAt(hold + poleNormal * grip - sway, facingYaw, clip, poleClipT, true, dt, tint, rim);
                ClimbClip = clip;
                return true;
            }
            case PlayerState.Swinging when OnFeature is { Kind: ClimbFeature.Kinds.Rope } && full.Has("rope_hang") && full.Has("rope_swing"):
            {
                // Hanging still: rope_hang. Swinging: rope_swing, its own swing timed to the pendulum's (its furthest
                // forward when the pendulum's is). The upper hand where the game holds the rope.
                float w0 = MathF.Sqrt(MathF.Abs(GameSettings.Gravity) / MathF.Max(swingLength, 0.1f));
                float amp = MathF.Sqrt(swingAngle * swingAngle + swingSpeed * swingSpeed / (w0 * w0));
                bool swinging = amp > GameSettings.RopeSwingClipFrom;
                string clip = swinging ? "rope_swing" : "rope_hang";
                float t;
                if (swinging)
                {
                    float len = full.ClipLength(clip), front = RopeFront(full, len);
                    float phase = MathF.Atan2(-swingSpeed / w0, swingAngle) / MathF.Tau;   // 0 at the front of the swing
                    t = front + phase * len;
                }
                else t = hangClipT += dt;
                Vector3 grip = new(full.MarkGrip(clip, "R", 0), full.MarkGrip(clip, "R", 2), full.MarkGrip(clip, "R", 1));   // (the upper hand in both)
                if (float.IsNaN(grip.X)) return false;
                Vector3 hands = feet + (SwingHands() - SwingFeet());
                full.DrawAt(hands - Vector3.Transform(grip, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facingYaw)), facingYaw, clip, t, true, dt, tint, rim);
                ClimbClip = clip;
                return true;
            }
            case PlayerState.Vaulting when VaultWasClamber && full.Has("clamber_up"):
            {
                // The clamber's path is the game's (it fits any height and run-up); the clip's limbs go along it: its
                // hips kept on the body's, its time through the move.
                const string clip = "clamber_up";
                float t = Math.Clamp(vaultTimer / MathF.Max(vaultDuration, 1e-3f), 0f, 1f) * full.ClipLength(clip);
                Vector3 move = full.HipsAt(clip, t) - full.HipsAt(clip, 0f);
                full.DrawAt(feet - Vector3.Transform(move, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facingYaw)), facingYaw, clip, t, false, dt, tint, rim);
                ClimbClip = clip;
                return true;
            }
        }
        return false;
    }

    float ropeFront = -1f;
    /// <summary>rope_swing's time at its furthest forward (the hips most ahead of the hands).</summary>
    float RopeFront(FullBody full, float len)
    {
        if (ropeFront >= 0f) return ropeFront;
        float best = float.MinValue;
        for (float s = 0f; s < len; s += 0.017f)
        {
            float z = full.HipsAt("rope_swing", s).Z;
            if (z > best) { best = z; ropeFront = s; }
        }
        return ropeFront;
    }
    float poleClipT, poleBase;   // UpdatePole: the pole clip's time, and the height its climb is counted from
    bool poleClipOn;             // ...moving him by it (not sliding down a pipe)
}
