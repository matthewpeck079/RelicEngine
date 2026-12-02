using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Clip playback (Game/AnimationClips.cs): after the rig has posed itself by code, the clips for what it's doing are
/// blended over that pose. A motion without clips keeps the coded pose exactly (nothing here runs).
/// Blending happens on bone directions, then the joints are rebuilt with the rig's bone lengths.
/// Hanging, climbing, swinging and swimming stay coded: they're placed by the hands' grip, which clips don't know.
/// </summary>
public sealed partial class CharacterRig
{
    const int B = AnimClip.Bones;
    readonly Vector3[] sampleDir = new Vector3[B], sampleSide = new Vector3[B];
    readonly Vector3[] sumDir = new Vector3[B], sumSide = new Vector3[B];
    readonly Vector3[] fadeDir = new Vector3[B], fadeSide = new Vector3[B];   // the body at the last change of motion (facing +Z)
    Vector3 fadePelvis;                                                        // ...its pelvis from the feet
    float fadeLeft;                                                            // seconds of crossfade left
    bool fadeFromClip, playedClip;
    float clipMove, backAmt;   // how much we're really moving (not turning on the spot); how much we're backing up
    float runBlend, sprintBlend;   // eased: how much run (vs walk) and sprint (vs run)
    CharacterMotion clipMotion;    // the motion last frame (landing = Air to Stand)
    bool jumped, landing;          // this time in the air began with a jump (not a step off an edge); the landing clip plays
    float landT;                   // seconds since touching down
    readonly Vector3[] clipLockAt = new Vector3[2], clipEase = new Vector3[2];   // [0] right, [1] left: a planted foot's spot
    readonly bool[] clipLocked = new bool[2];

    /// <summary>+Z turned to face `facing` (the clips' space to the world).</summary>
    static Quaternion Yaw(Vector3 facing) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(facing.X, facing.Z));

    static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : Vector3.Zero;

    /// <summary>
    /// The speed a stride clip was made at (m/s at rig Scale 1), from its folder's speeds.txt (measured on the source's
    /// own full skeleton: the game's 13-bone ankles can't, since without toes a foot is never still at its lowest).
    /// Without one, Mesh2Motion's.
    /// </summary>
    static float Made(IReadOnlyDictionary<string, AnimClip> clips, string name)
        => clips.TryGetValue(name, out var c) && c.MadeSpeed > 0f ? c.MadeSpeed
           : name switch { "walk" => 0.74f, "run" => 4.72f, "sprint" => 7.13f, "walk_back" => 0.53f, _ => 1f };

    /// <summary>How much run (vs walk) and sprint (vs run) at this speed: by the speeds the clips were made at. (A clip
    /// set whose sprint is no faster than its run, CMU's, blends to it over the next 2 m/s.)</summary>
    static (float run, float sprint) GaitWeights(IReadOnlyDictionary<string, AnimClip> clips, float speed)
    {
        float walk = Made(clips, "walk"), run = Made(clips, "run"), sprint = MathF.Max(Made(clips, "sprint"), run + 2f);
        return (Math.Clamp((speed - walk) / MathF.Max(0.1f, run - walk), 0f, 1f), Math.Clamp((speed - run) / (sprint - run), 0f, 1f));
    }

    /// <summary>Stride cycles a second that make the stride clips' feet keep pace with the ground at `speed` (their
    /// stride lengths blended as their weights are); null with no stride clips (the coded cadence is used).</summary>
    float? ClipCycleRate(float speed, float backing)
    {
        var clips = AnimationClips.Current;
        float Stride(string n) => clips.TryGetValue(n, out var c) ? Made(clips, n) * c.Length * S : 0f;
        if (!clips.ContainsKey("run")) return null;
        var (run, spr) = GaitWeights(clips, speed);
        float ahead = Stride("walk") * (1f - run) + Stride("run") * run * (1f - spr) + Stride("sprint") * run * spr;
        float back = Stride("walk_back") > 0f ? Stride("walk_back") : ahead;
        float stride = MathUtil.Lerp(ahead, back, backing);
        if (stride < 1e-3f) return null;
        // At least 1.1 cycles (2.2 steps) a second once really moving: the jog's stride is 5.5 m a cycle, so slower
        // paces got 1.6 long, lazy steps a second where people keep 2 or more and shorten the step instead.
        float rate = speed / stride;
        if (speed > 1.5f) rate = MathF.Max(rate, 1.1f);
        // Backing up at a run (far faster than walk_back was made for): at most 1.6 times its own pace, or the legs blur.
        if (backing > 0.5f && clips.TryGetValue("walk_back", out var wb) && wb.Length > 0f) rate = MathF.Min(rate, 1.6f / wb.Length);
        return rate;
    }

    /// <summary>The explorer's foot bone, sole flat on the ground: ankle to toe 0.16 m forward, 0.03 m down (Art/build_explorer.py).</summary>
    static readonly float FootFlat = MathF.Atan2(0.03f, 0.16f);

    /// <summary>A foot's direction kept natural: flat when planted, toes at most 30 degrees down off the ground, turned
    /// at most 15 degrees from `heading`.</summary>
    Vector3 TameFoot(Vector3 d, Vector3 ankle, Vector3 heading, bool standing, float groundY, bool pinned = false)
    {
        Vector3 fwd = Unit(new Vector3(heading.X, 0f, heading.Z));
        var flat = new Vector3(d.X, 0f, d.Z);
        float len = flat.Length();
        Vector3 dirH = len > 1e-4f ? flat / len : fwd;
        const float maxTurn = 0.26f;   // 15 degrees
        if (Vector3.Dot(dirH, fwd) < MathF.Cos(maxTurn))
        {
            float side = Vector3.Dot(Vector3.Cross(fwd, dirH), up) >= 0f ? 1f : -1f;
            dirH = Vector3.Transform(fwd, Quaternion.CreateFromAxisAngle(up, side * maxTurn));
        }
        bool planted = standing && !pinned && ankle.Y - groundY < (AnkleY + 0.025f) * S;   // (a toe-pinned foot keeps its roll)
        float pitch = planted ? FootFlat : Math.Clamp(MathF.Atan2(-d.Y, len), -0.1f, 0.52f);   // down is positive; 30 degrees
        return dirH * MathF.Cos(pitch) - up * MathF.Sin(pitch);
    }

    /// <summary>Re-aims an arm's elbow hinge (in sumDir/sumSide) to point back and a little out (s: 1 right, -1 left),
    /// keeping the upper arm's direction and how far the elbow is bent.</summary>
    void HingeElbow(RigBone upper, RigBone fore, float s)
    {
        Vector3 u = Unit(sumDir[(int)upper]), fo = Unit(sumDir[(int)fore]);
        if (u == Vector3.Zero || fo == Vector3.Zero) return;
        float bend = MathF.Acos(Math.Clamp(Vector3.Dot(u, fo), -1f, 1f));
        Vector3 want = -f + r * (s * 0.35f) - up * 0.4f;   // where the elbow points
        Vector3 b = Unit(want - u * Vector3.Dot(want, u));
        if (b == Vector3.Zero) return;
        sumDir[(int)fore] = u * MathF.Cos(bend) - b * MathF.Sin(bend);
        Vector3 side = Vector3.Cross(b, u);                // Build's hinge: Dir x Side = the way the elbow points
        sumSide[(int)upper] = side;
        sumSide[(int)fore] = side;
    }

    /// <summary>The motion is changing: keep the body as it is now, so the next one crossfades from it.</summary>
    void StartClipFade(Vector3 feet)
    {
        if (AnimationClips.Current.Count == 0) return;
        var back = Quaternion.Conjugate(Yaw(f));
        for (int b = 0; b < B; b++)
        {
            BoneFrame fr = Frame((RigBone)b);
            fadeDir[b] = Vector3.Transform(Unit(fr.Dir), back);
            fadeSide[b] = Vector3.Transform(Unit(fr.Side), back);
        }
        fadePelvis = Vector3.Transform(pelvis - feet, back);
        fadeLeft = GameSettings.ClipBlendTime;
        fadeFromClip = playedClip;
    }

    /// <summary>Blend this motion's clips (and any crossfade still running) over the pose the code just made.</summary>
    void ApplyClips(in CharacterInput c, float dt)
    {
        var clips = AnimationClips.Current;
        if (clips.Count == 0) { playedClip = false; return; }

        Quaternion q = Yaw(f);
        Array.Clear(sumDir);
        Array.Clear(sumSide);
        Vector3 pel = Vector3.Zero;
        float used = 0f;
        Vector3 feet = c.Feet;

        // Stride clips turn their legs the way we're going (strafing; the hips turn half as far, as the coded legs do).
        Quaternion legTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, legYaw) * q;
        Quaternion hipTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, legYaw * 0.5f) * q;
        float liftR = 0f, liftL = 0f, liftW = 0f;
        bool standing = c.Motion == CharacterMotion.Stand;

        // Adds `w` of a clip (t in seconds, or as a 0..1 fraction of the clip) if there is one.
        void Add(string name, float w, float t, bool loop, bool fraction = false, bool stride = false)
        {
            if (w <= 1e-4f || !clips.TryGetValue(name, out var clip)) return;
            if (stride) t += clip.RightDown - 0.5f;   // its right foot down when the engine's is (phase 0.5)
            clip.Sample(fraction ? (t - MathF.Floor(t)) * clip.Length : t, loop, sampleDir, sampleSide, out Vector3 p);
            // Standing, tall: the idle's own hips stand at the coded standing height (its feet are pinned to the ground
            // below, so its knees straighten). The idle was made knees-bent: in the game it read as a half-sit.
            // (A landing's dip is measured from where it ends, standing, and kept to 40%: the whole of it, 45 cm, is a squat.)
            if (!stride && standing)
                p.Y = HipY + 0.02f + (name == "land" ? (p.Y - clip.EndPelvisHeight) * 0.4f : p.Y - clip.PelvisHeight);
            if (stride && clip.Length > 0f && cycleRate > 0f)
            {
                // Played at more strides a second than it was made for, it bounces less: a runner's time in the air,
                // and so the bounce's height, goes as 1/(strides a second) squared. (The jog was made with a 26 cm
                // hop: played at our pace unscaled, the hips jumped 6 cm a frame.)
                float made = 1f / clip.Length, scale = MathF.Min(1f, made * made / (cycleRate * cycleRate * S * S));
                // ...and the captures bob far more than people do: the jog's hips drop 25 cm at every footfall (0.95 to
                // 0.70 m), a lunge; a runner's move 5-8 cm (GameSettings.ClipBounce).
                p.Y = clip.PelvisHeight + (p.Y - clip.PelvisHeight) * scale * GameSettings.ClipBounce;
            }
            for (int b = 0; b < B; b++)
            {
                Quaternion turn = !stride ? q : b == (int)RigBone.Hips ? hipTurn : b >= (int)RigBone.ThighR ? legTurn : q;
                sumDir[b] += Vector3.Transform(Unit(sampleDir[b]), turn) * w;
                sumSide[b] += Vector3.Transform(Unit(sampleSide[b]), turn) * w;
            }
            pel += (feet + Vector3.Transform(p * S, stride ? hipTurn : q)) * w;
            used += w;
            if (stride) { liftR += clip.Lift(true, t) * w; liftL += clip.Lift(false, t) * w; liftW += w; }
        }

        switch (c.Motion)
        {
            case CharacterMotion.Stand:
            {
                // Which stride clips, by how fast and which way we're going; idle by how little we're moving.
                var planar = new Vector3(c.Velocity.X, 0f, c.Velocity.Z);
                float speed = planar.Length();
                bool backing = false;
                if (speed > 0.3f)
                {
                    Vector3 md = planar / speed;
                    backing = MathF.Abs(MathF.Atan2(Vector3.Dot(Vector3.Cross(f, md), up), Vector3.Dot(f, md))) > 2.1f;
                }
                backAmt = MathUtil.Lerp(backAmt, backing ? 1f : 0f, MathUtil.Damp(8f, dt));
                float movingTarget = Math.Clamp(speed / 1.2f, 0f, 1f);   // real speed, not turning on the spot
                clipMove = MathUtil.Lerp(clipMove, movingTarget, MathUtil.Damp(movingTarget < clipMove ? 4.5f : 10f, dt));
                // Walk, run or sprint by speed, eased (a sudden stop flipped run to walk in one frame: the hips jumped).
                var (runTarget, sprintTarget) = GaitWeights(clips, speed);   // by the speeds the clips were made at
                if (speed < 0.05f) { runTarget = runBlend; sprintTarget = sprintBlend; }   // stopping: keep the gait, it fades with clipMove
                runBlend = MathUtil.Lerp(runBlend, runTarget, MathUtil.Damp(6f, dt));
                sprintBlend = MathUtil.Lerp(sprintBlend, sprintTarget, MathUtil.Damp(6f, dt));
                float runW = runBlend, sprintW = sprintBlend;
                float ahead = clipMove * (1f - backAmt);
                float stridePhase = phase / MathF.Tau;   // the engine's stride: 0.5 = its right foot mid-stance
                // Just landed: the landing clip (legs reaching down, the knees taking it, standing up again), from its
                // touch-down frame, at about half strength (a full one is a deep squat) and less moving on.
                if (clipMotion == CharacterMotion.Air) { landing = clips.ContainsKey("land"); landT = 0f; }
                float landW = 0f;
                if (landing)
                {
                    landT += dt;
                    landW = 0.55f * GameSettings.ClipJumpAmount * (1f - MathUtil.SmoothStep(Math.Clamp((landT - 0.3f) / 0.3f, 0f, 1f))) * (1f - 0.6f * clipMove);
                    if (landT > 0.6f) landing = false;
                }
                float rest = 1f - landW;
                Add("land", landW, 0.08f + landT * 1.3f, false);
                Add("idle", (1f - clipMove) * rest, clock, true);
                Add("walk", ahead * (1f - runW) * rest, stridePhase, true, fraction: true, stride: true);
                Add("run", ahead * runW * (1f - sprintW) * rest, stridePhase, true, fraction: true, stride: true);
                Add("sprint", ahead * runW * sprintW * rest, stridePhase, true, fraction: true, stride: true);
                Add("walk_back", clipMove * backAmt * rest, stridePhase, true, fraction: true, stride: true);
                break;
            }
            case CharacterMotion.Air:
                if (clips.ContainsKey("fall"))
                {
                    float rising = Math.Clamp(c.Velocity.Y / 5f, 0f, 1f);
                    Add("jump", rising, stateTime, false);
                    Add("fall", 1f - rising, stateTime, true);
                }
                else
                {
                    // A real jump (Mesh2Motion's jump-start, jump-air): from the push-off (jump_start's frame 4, body
                    // stretched as the feet leave the ground) through the tuck, then the flight, looped. Stepping off an
                    // edge has no push-off: straight to the flight.
                    if (clipMotion != CharacterMotion.Air) jumped = c.Velocity.Y > 1f && clips.ContainsKey("jump_start");
                    float toAir = jumped ? MathUtil.SmoothStep(Math.Clamp((stateTime - 0.15f) / 0.2f, 0f, 1f)) : 1f;
                    float amount = GameSettings.ClipJumpAmount;   // the rest is the coded air pose
                    Add("jump_start", (1f - toAir) * amount, 4f / 24f + stateTime, false);
                    Add("jump", toAir * amount, stateTime, true);
                }
                break;
        }
        clipMotion = c.Motion;

        bool fading = fadeLeft > 0f && (used > 0f || fadeFromClip);
        fadeLeft -= dt;
        playedClip = used > 0f;
        if (!playedClip && !fading) return;

        // The rest is the coded pose.
        float coded = 1f - used;
        if (coded > 1e-4f)
        {
            for (int b = 0; b < B; b++)
            {
                BoneFrame fr = Frame((RigBone)b);
                sumDir[b] += Unit(fr.Dir) * coded;
                sumSide[b] += Unit(fr.Side) * coded;
            }
            pel += pelvis * coded;
        }
        float total = used + coded;
        pel /= total;

        // Landing dip (c.Crouch): the clips don't have one, so dip the hips and pitch the upper body forward as the coded
        // pose does (the legs bend to the ground below). Ignored, a hard landing kept the hips at standing height.
        if (standing && c.Crouch > 0f && playedClip)
        {
            pel -= up * (c.Crouch * 0.06f * S);
            Quaternion lean = Quaternion.CreateFromAxisAngle(r, -c.Crouch * 0.1f);
            for (int b = (int)RigBone.Spine; b <= (int)RigBone.ForearmL; b++)
            {
                if (b == (int)RigBone.Head) continue;   // the eyes stay ahead, not on the ground
                sumDir[b] = Vector3.Transform(sumDir[b], lean);
                sumSide[b] = Vector3.Transform(sumSide[b], lean);
            }
        }

        // The arms: mostly the engine's own swing (in step with the legs: the same stride clock), some of the clip's.
        // The clips' arms fly out sideways up to 60 degrees running and hang frozen standing: they read as stiff.
        // In the air too: the leap's arms sweep back 30 cm behind the shoulders (a "Naruto run").
        if (playedClip && (standing || c.Motion == CharacterMotion.Air))
        {
            float arms = standing ? GameSettings.ClipIdleArms * (1f - clipMove) + GameSettings.ClipMoveArms * clipMove : GameSettings.ClipMoveArms;
            // The body and head too, moving or in the air: the clips hunch forward and look at the ground (walking 16
            // degrees, running 26, the leap 18, the head tipped further down on top). Standing, the idle's own spine stays.
            float body = standing ? GameSettings.ClipMoveArms * clipMove : GameSettings.ClipMoveArms;
            // Hands placed (on a gun held out, a grip): the torso squares up to them. The idle's spine is turned 18
            // degrees, and aiming with it the arms reached across the chest, through the body.
            if (c.RightHand != null || c.LeftHand != null) body = 1f;
            // (The legs are the clips' own: in the air the real jump's, on the ground placed by the engine below.)
            for (int i = (int)RigBone.Spine; i <= (int)RigBone.ForearmL; i++)
            {
                var b = (RigBone)i;
                float own = b is RigBone.Spine or RigBone.Head ? body : arms;
                BoneFrame fr = Frame(b);
                sumDir[(int)b] = Vector3.Lerp(Unit(sumDir[(int)b]), Unit(fr.Dir), own);
                sumSide[(int)b] = Vector3.Lerp(Unit(sumSide[(int)b]), Unit(fr.Side), own);
            }
            // The elbows hinge as a real elbow does: pointing back and a little out (down with the arm raised in front),
            // the forearm bending forward in that plane, as far as it was bent. The hand has no wrist bone: it turns
            // with the hinge, so a tipped hinge (the clips' pointed 24 degrees up, or 17 out) rolled the palm forward.
            if (!GameSettings.ClipAsMade)
            {
                HingeElbow(RigBone.UpperArmR, RigBone.ForearmR, 1f);
                HingeElbow(RigBone.UpperArmL, RigBone.ForearmL, -1f);
            }
        }

        // Where the clip alone puts the feet: standing feet go there, not where the crossfade's old pose has them (landing,
        // that's the jump's trailing foot half a metre back: out of reach, it hung in the air).
        bool stance = standing && fading;
        RigPose unfaded = stance ? AnimationClips.Build(pel, sumDir, sumSide, S) : default;
        if (fading)
        {
            float k = MathUtil.SmoothStep(Math.Clamp((fadeLeft + dt) / MathF.Max(GameSettings.ClipBlendTime, 1e-4f), 0f, 1f));
            for (int b = 0; b < B; b++)
            {
                sumDir[b] = Unit(sumDir[b]) * (1f - k) + Vector3.Transform(fadeDir[b], q) * k;
                sumSide[b] = Unit(sumSide[b]) * (1f - k) + Vector3.Transform(fadeSide[b], q) * k;
            }
            float clipY = pel.Y;
            pel = Vector3.Lerp(pel, feet + Vector3.Transform(fadePelvis, q), k);
            // Landing, the hips drop straight to the clip's (crouched) height: held up at the leap's, the legs couldn't reach.
            if (standing) pel.Y = MathF.Min(pel.Y, clipY);
        }

        SetPose(AnimationClips.Build(pel, sumDir, sumSide, S));

        // Moving, the legs are the clips' own (their stride, played at the rate that keeps pace with the ground: see
        // ClipCycleRate). A foot the clip has down is pinned where it touched down, so it doesn't skate, and eases back
        // to the clip's as it lifts. Standing, the feet stay on the ground where the idle has them. (The engine's own
        // hand-made stride used to place the feet here: it ran in a low, wide, bow-legged crouch.)
        if (c.Motion == CharacterMotion.Stand)
        {
            float k = Math.Clamp(moveAmt, 0f, 1f);
            float lr = liftW > 1e-4f ? liftR / liftW : 0f, ll = liftW > 1e-4f ? liftL / liftW : 0f;
            float ground = feet.Y + AnkleY * S;
            Vector3 Grounded(Vector3 ankle) => new(ankle.X, ground, ankle.Z);
            float footLen = 0.163f * S;   // ankle to toe (Art/build_explorer.py)
            Vector3 ClipFoot(int i, Vector3 a, float lift)
            {
                // As high off the ground as the clip has it (with the hips' bob cut down, the clip's own ankle height
                // would leave a planted foot hanging): the knee straightens to reach.
                a.Y = ground + lift * S;
                // The toe is what stays put on the ground (a runner is on the ball of the foot, the heel rolling up),
                // pinned once the clip has the foot within 1.5 cm of the ground and held until it lifts past 2.5 cm.
                // (Pinning the ankle dragged the leg out of reach as the heel rose: it skated 6-13 cm a step.)
                Vector3 dir = Unit(i == 0 ? footDirR : footDirL);
                if (k > 0.3f && lift < 0.015f && !clipLocked[i] && !GameSettings.ClipAsMade)
                {
                    clipLocked[i] = true;
                    clipLockAt[i] = a + dir * footLen;   // the toe
                }
                if (clipLocked[i] && (k <= 0.3f || lift > 0.025f)) { clipLocked[i] = false; clipEase[i] = clipLockAt[i] - (a + dir * footLen); }
                if (clipLocked[i]) return clipLockAt[i] - dir * footLen;
                clipEase[i] *= MathF.Exp(-14f * dt);
                return a + clipEase[i];
            }
            Vector3 stR = stance ? unfaded.AnkleR : ankleR, stL = stance ? unfaded.AnkleL : ankleL;
            Vector3 aimR = Vector3.Lerp(Grounded(stR), ClipFoot(0, stR, lr), k), aimL = Vector3.Lerp(Grounded(stL), ClipFoot(1, stL, ll), k);
            kneeR = TwoBone(hipR, aimR, Thigh * S, Shin * S, bendFR, out ankleR, out bendFR);
            kneeL = TwoBone(hipL, aimL, Thigh * S, Shin * S, bendFL, out ankleL, out bendFL);
        }

        // The feet: the clips point them hard (28 degrees down standing, toes in the ground; 56-77 swinging and in the
        // air, like a dancer's) and turn one out 45 degrees. A planted foot lies flat; off the ground the toes point
        // down at most 30 degrees; either way within 15 degrees of the leg's heading, never backwards.
        Vector3 heading = Vector3.Transform(f, Quaternion.CreateFromAxisAngle(up, standing ? legYaw : 0f));
        if (!GameSettings.ClipAsMade)
        {
            footDirR = TameFoot(footDirR, ankleR, heading, standing, feet.Y, clipLocked[0]);
            footDirL = TameFoot(footDirL, ankleL, heading, standing, feet.Y, clipLocked[1]);
        }

        // Holding a gun: the hands stay on it whatever the clip's arms were doing.
        if (c.RightHand != null && c.Motion is CharacterMotion.Stand or CharacterMotion.Air) SolveArms();
    }
}
