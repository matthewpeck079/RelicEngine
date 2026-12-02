using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>What a character wears. Data, so a new character is a new entry, not new code.</summary>
public sealed record CharacterLook(
    Color Skin, Color Hair, Color Shirt, Color Trousers, Color Boots, Color Gear,
    Color? Headband = null, bool Satchel = false, bool Holster = false)
{
    /// <summary>The hero: rolled-sleeve olive shirt, khaki trousers, worn boots, satchel and holster.</summary>
    public static readonly CharacterLook Explorer = new(
        Skin: new Color((byte)198, (byte)150, (byte)112, (byte)255),
        Hair: new Color((byte)52, (byte)36, (byte)26, (byte)255),
        Shirt: new Color((byte)98, (byte)104, (byte)70, (byte)255),
        Trousers: new Color((byte)150, (byte)128, (byte)94, (byte)255),
        Boots: new Color((byte)72, (byte)50, (byte)34, (byte)255),
        Gear: new Color((byte)112, (byte)76, (byte)46, (byte)255),
        Satchel: true, Holster: true);

    /// <summary>A pirate crew member: their outfit colour, a headband in their accent colour.</summary>
    public static CharacterLook Crew(Color outfit, Color accent) => new(
        Skin: new Color((byte)200, (byte)160, (byte)120, (byte)255),
        Hair: new Color((byte)30, (byte)24, (byte)20, (byte)255),
        Shirt: outfit,
        Trousers: new Color((byte)58, (byte)60, (byte)68, (byte)255),
        Boots: new Color((byte)34, (byte)30, (byte)28, (byte)255),
        Gear: new Color((byte)60, (byte)44, (byte)32, (byte)255),
        Headband: accent);

    public static readonly CharacterLook Flash = new(Color.White, Color.White, Color.White, Color.White, Color.White, Color.White);
}

public enum CharacterMotion { Stand, Air, Hang, ClimbUp, WallClimb, Swim, Dead, PoleClimb, Swing }

/// <summary>The bones a skinned character model has (names in the .glb: hips, spine, head, upperarm_R...).</summary>
public enum RigBone { Hips, Spine, Head, UpperArmR, ForearmR, UpperArmL, ForearmL, ThighR, ShinR, FootR, ThighL, ShinL, FootL }

/// <summary>A bone this frame: the joint it turns around, the way it points, and its side axis.</summary>
public readonly record struct BoneFrame(Vector3 Head, Vector3 Dir, Vector3 Side);

/// <summary>
/// The whole posed skeleton: every joint and the axes the drawing needs. Read from a rig to build a ragdoll from it,
/// written back from a ragdoll so the same drawing (and the skinned model) shows the physics.
/// </summary>
public struct RigPose
{
    public Vector3 Pelvis, HipL, HipR, KneeL, KneeR, AnkleL, AnkleR;
    public Vector3 Chest, ShL, ShR, ElL, ElR, WrL, WrR, Neck, Head;
    public Vector3 BodyUp, BodyRight, HipsUp, BendHR, BendHL, BendFR, BendFL, FootDirR, FootDirL, HeadRight;

    /// <summary>How far an elbow sticks out sideways past its shoulder (m): holding a gun, more than ~0.17 reads as wings.</summary>
    public readonly float ElbowFlare => MathF.Max(Vector3.Dot(ElR - ShR, BodyRight), Vector3.Dot(ElL - ShL, -BodyRight));

    /// <summary>`t` of the way from a to b (joints straight across, directions turned and kept unit length).</summary>
    public static RigPose Lerp(in RigPose a, in RigPose b, float t)
    {
        static Vector3 P(Vector3 x, Vector3 y, float t) => Vector3.Lerp(x, y, t);
        static Vector3 D(Vector3 x, Vector3 y, float t) { var v = Vector3.Lerp(x, y, t); return v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : y; }
        return new RigPose
        {
            Pelvis = P(a.Pelvis, b.Pelvis, t), HipL = P(a.HipL, b.HipL, t), HipR = P(a.HipR, b.HipR, t),
            KneeL = P(a.KneeL, b.KneeL, t), KneeR = P(a.KneeR, b.KneeR, t), AnkleL = P(a.AnkleL, b.AnkleL, t), AnkleR = P(a.AnkleR, b.AnkleR, t),
            Chest = P(a.Chest, b.Chest, t), ShL = P(a.ShL, b.ShL, t), ShR = P(a.ShR, b.ShR, t), ElL = P(a.ElL, b.ElL, t), ElR = P(a.ElR, b.ElR, t),
            WrL = P(a.WrL, b.WrL, t), WrR = P(a.WrR, b.WrR, t), Neck = P(a.Neck, b.Neck, t), Head = P(a.Head, b.Head, t),
            BodyUp = D(a.BodyUp, b.BodyUp, t), BodyRight = D(a.BodyRight, b.BodyRight, t), HipsUp = D(a.HipsUp, b.HipsUp, t),
            BendHR = D(a.BendHR, b.BendHR, t), BendHL = D(a.BendHL, b.BendHL, t), BendFR = D(a.BendFR, b.BendFR, t), BendFL = D(a.BendFL, b.BendFL, t),
            FootDirR = D(a.FootDirR, b.FootDirR, t), FootDirL = D(a.FootDirL, b.FootDirL, t), HeadRight = D(a.HeadRight, b.HeadRight, t),
        };
    }
}

/// <summary>What the brain (Player, Enemy) tells the body each frame.</summary>
public struct CharacterInput
{
    public CharacterMotion Motion;
    public Vector3 Feet, Facing, Velocity;
    public float WalkSpeed, RunSpeed;
    public Vector3 Lean;            // momentum sway at the head (world, meters)
    public float Crouch;            // 0..1: landing dip
    public Vector3? RightHand, LeftHand;   // holding something (a gun)
    public bool GunHold;            // ...both hands on a gun held out: elbows down under it, not out to the sides
    public Vector3 Grip;            // Hang / ClimbUp: middle of the hands, on the edge, at its top
    public Vector3 WallNormal;      // Hang / ClimbUp: out of the wall
    public bool OnLip;              // hanging from a stone lip (the wall is set back under it)
    public float Shimmy;            // sideways speed while hanging (+ = to the character's right)
    public float ClimbT;            // ClimbUp: 0..1
    public Vector3 ClimbEnd;        // ClimbUp: where the feet end up
    public float Squash;            // hit squash: shorter and wider for a moment
}

/// <summary>
/// The body: a jointed character posed procedurally (no animation files). The brain only says what
/// it's doing; this works out a walk / run cycle, jumps and falls, landings, hanging by the hands,
/// shimmying, mantling, aiming, swimming and falling dead, and draws it.
/// Arms and legs are two-bone IK: put the hand or foot somewhere and the elbow or knee follows.
/// Legs and arms are posed separately, so legs keep running while the arms aim (upper/lower split).
/// </summary>
public sealed partial class CharacterRig
{
    // Proportions in meters at Scale 1 (about 1.73 m tall).
    internal const float HipY = 0.92f, HipHalf = 0.1f, Thigh = 0.43f, Shin = 0.43f, AnkleY = 0.085f;
    internal const float Spine = 0.48f, ShoulderHalf = 0.19f, UpperArm = 0.29f, Forearm = 0.27f;
    internal const float NeckLen = 0.03f, HeadR = 0.105f;

    /// <summary>The size multiplier (height / NaturalHeight): every length above is scaled by it.</summary>
    public float Scale => S;

    /// <summary>The skeleton as it was last posed.</summary>
    public RigPose Pose => new()
    {
        Pelvis = pelvis, HipL = hipL, HipR = hipR, KneeL = kneeL, KneeR = kneeR, AnkleL = ankleL, AnkleR = ankleR,
        Chest = chest, ShL = shL, ShR = shR, ElL = elL, ElR = elR, WrL = wrL, WrR = wrR, Neck = neck, Head = head,
        BodyUp = bodyUp, BodyRight = bodyRight, HipsUp = hipsUp, BendHR = bendHR, BendHL = bendHL, BendFR = bendFR, BendFL = bendFL,
        FootDirR = footDirR, FootDirL = footDirL, HeadRight = headRight,
    };

    /// <summary>Pose it from outside (a ragdoll's bodies) instead of animating: drawing then shows exactly this.</summary>
    public void SetPose(in RigPose p)
    {
        pelvis = p.Pelvis; hipL = p.HipL; hipR = p.HipR; kneeL = p.KneeL; kneeR = p.KneeR; ankleL = p.AnkleL; ankleR = p.AnkleR;
        chest = p.Chest; shL = p.ShL; shR = p.ShR; elL = p.ElL; elR = p.ElR; wrL = p.WrL; wrR = p.WrR; neck = p.Neck; head = p.Head;
        bodyUp = p.BodyUp; bodyRight = p.BodyRight; hipsUp = p.HipsUp; bendHR = p.BendHR; bendHL = p.BendHL; bendFR = p.BendFR; bendFL = p.BendFL;
        footDirR = p.FootDirR; footDirL = p.FootDirL; headRight = p.HeadRight;
    }
    public const float NaturalHeight = 1.73f;

    readonly float S;
    public CharacterRig(float height) => S = height / NaturalHeight;

    // Animation state.
    float phase, moveAmt, runAmt, clock, stateTime, shimmyPhase, headYaw;
    float cycleRate, legYaw;   // stride cycles a second this frame; how far the legs turn from the facing toward the way we're going
    // Foot locking ([0] right, [1] left): a foot on the ground stays where it landed in the world until it lifts.
    readonly Vector3[] footLock = new Vector3[2], footEase = new Vector3[2];
    readonly bool[] footLocked = new bool[2], footLetGo = new bool[2];
    Vector3 prevF;
    Vector3 headRight = Vector3.UnitX;
    CharacterMotion last = (CharacterMotion)(-1);
    Vector3 hairLag, swayVel;

    // The posed joints (world) and the body frame.
    Vector3 f, r, up = Vector3.UnitY, bodyUp, bodyRight, footDirR, footDirL;
    Vector3 pelvis, hipL, hipR, kneeL, kneeR, ankleL, ankleR;
    Vector3 chest, shL, shR, elL, elR, wrL, wrR, neck, head;
    Vector3 tHR, tHL, tFR, tFL, pHR, pHL, pFR, pFL;   // IK targets and poles
    Vector3 bendHR, bendHL, bendFR, bendFL, hipsUp;   // which way each elbow / knee bends (for the skinned model)

    float handTwist;   // radians the forearms are turned (see Frame)

    public Vector3 RightHand => wrR;
    public Vector3 HeadPosition => head;

    public void Animate(in CharacterInput c, float dt)
    {
        dt = Math.Clamp(dt, 0f, 0.05f);
        if (c.Motion != last)
        {
            if ((int)last >= 0) StartClipFade(c.Feet);
            stateTime = 0f; last = c.Motion;
            footLocked[0] = footLocked[1] = footLetGo[0] = footLetGo[1] = false;   // off the ground: no foot is planted
            footEase[0] = footEase[1] = Vector3.Zero;
        }
        stateTime += dt;
        clock += dt;
        // Free hands turn palm-to-thigh (GameSettings.HandTwist); on a gun or a grip they stay as placed, eased between.
        float twistTo = c.RightHand == null && c.Motion is CharacterMotion.Stand or CharacterMotion.Air ? GameSettings.HandTwist : 0f;
        handTwist = MathUtil.Lerp(handTwist, twistTo, MathUtil.Damp(10f, dt));

        f = Flat(c.Facing);
        if (c.Motion is CharacterMotion.Hang or CharacterMotion.ClimbUp or CharacterMotion.PoleClimb or CharacterMotion.Swing) f = Flat(-c.WallNormal);
        r = Vector3.Cross(f, up);
        footDirR = footDirL = f;

        var planar = new Vector3(c.Velocity.X, 0f, c.Velocity.Z);
        float speed = planar.Length();
        bool walking = c.Motion == CharacterMotion.Stand;
        // Turning on the spot (the body following the camera round): the feet step round instead of the body spinning on them.
        float turnRate = prevF == Vector3.Zero ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(prevF, f), -1f, 1f)) / MathF.Max(dt, 1e-4f);
        prevF = f;
        // Stopping, the stride winds down over a few steps instead of the feet snapping together (that read as a pop).
        float moveTarget = walking ? MathF.Max(Math.Clamp(speed / 1.2f, 0f, 1f), Math.Clamp(turnRate / 4f, 0f, 0.6f)) : 0f;
        moveAmt = MathUtil.Lerp(moveAmt, moveTarget, MathUtil.Damp(moveTarget < moveAmt ? 4.5f : 10f, dt));
        cycleRate = walking && speed <= 0.05f && moveAmt > 0.05f ? 2.2f * moveAmt : 0f;   // the settling steps keep the feet moving
        float run01 = c.RunSpeed > c.WalkSpeed ? Math.Clamp((speed - c.WalkSpeed * 0.6f) / (c.RunSpeed - c.WalkSpeed * 0.6f), 0f, 1f) : 0f;
        if (speed > 0.1f) run01 *= MathF.Max(0f, Vector3.Dot(planar / speed, f));   // strafing or backing up is never a sprint pose
        runAmt = MathUtil.Lerp(runAmt, walking ? run01 : 0f, MathUtil.Damp(6f, dt));
        // Strides a second rise slowly with speed, as people's do: about 3 steps a second at a jog, 3.6 at a sprint
        // (the stride lengthens instead). Strides of a fixed length had the legs going 5.5-6 steps a second: frantic.
        // With stride clips the stride is theirs: as many cycles a second as cover the ground at this speed with the
        // clips' own stride length, so their feet keep pace with the ground (CharacterRigClips.ClipCycleRate).
        if (walking && speed > 0.05f) cycleRate = ClipCycleRate(speed, backAmt) ?? (0.95f + 0.14f * speed) / S;
        phase += cycleRate * MathF.Tau * dt;

        // The legs run the way we're going while the body keeps facing the camera (strafing, they'd otherwise scissor
        // through each other); heading more than 120 degrees off the facing, they back-pedal instead.
        float legTarget = 0f;
        if (walking && speed > 0.3f)
        {
            Vector3 md = planar / speed;
            float heading = MathF.Atan2(Vector3.Dot(Vector3.Cross(f, md), up), Vector3.Dot(f, md));
            legTarget = MathF.Abs(heading) <= 2.1f ? heading : heading - MathF.PI * MathF.Sign(heading);
        }
        legYaw = MathUtil.Lerp(legYaw, legTarget, MathUtil.Damp(10f, dt));

        // Secondary motion (momentum sway): hair trails behind the head's movement and springs back.
        Vector3 lagTarget = -c.Lean * 0.35f - planar * 0.004f;
        swayVel += ((lagTarget - hairLag) * 90f - swayVel * 11f) * dt;
        hairLag += swayVel * dt;
        if (hairLag.Length() > 0.04f * S) hairLag = Vector3.Normalize(hairLag) * (0.04f * S);

        // Head look: running, the head leads into a turn (looks where you're going before the body gets there);
        // standing, it glances round now and then. Everything else looks straight ahead.
        float lookTarget = 0f;
        if (walking && speed > 0.5f)
        {
            Vector3 md = planar / speed;
            lookTarget = Math.Clamp(MathF.Atan2(Vector3.Dot(Vector3.Cross(f, md), up), Vector3.Dot(f, md)) * 0.9f, -0.7f, 0.7f);
        }
        else if (walking && speed < 0.3f)
            lookTarget = 0.55f * MathF.Sin(clock * 0.23f) * MathF.Max(0f, MathF.Sin(clock * 0.11f + 0.5f));
        headYaw = MathUtil.Lerp(headYaw, lookTarget, MathUtil.Damp(5f, dt));

        switch (c.Motion)
        {
            case CharacterMotion.Air: PoseAir(c); break;
            case CharacterMotion.Hang: PoseHang(c, dt); break;
            case CharacterMotion.ClimbUp: PoseClimbUp(c); break;
            case CharacterMotion.WallClimb: PoseWallClimb(c); break;
            case CharacterMotion.Swim: PoseSwim(c); break;
            case CharacterMotion.PoleClimb: PosePoleClimb(c); break;
            case CharacterMotion.Swing: PoseSwing(c); break;
            default: PoseStand(c, planar, speed, dt); break;
        }
        Vector3 neckAxis = head - neck;
        headRight = neckAxis.LengthSquared() > 1e-8f
            ? Vector3.Transform(bodyRight, Quaternion.CreateFromAxisAngle(Vector3.Normalize(neckAxis), headYaw))
            : bodyRight;

        // Upper body: hold what we're told to (a gun), whatever the legs are doing.
        if (c.RightHand is Vector3 rh && c.Motion is CharacterMotion.Stand or CharacterMotion.Air)
        {
            tHR = rh; pHR = -f * 0.3f + r - up * 0.6f;
            tHL = c.LeftHand ?? rh - r * 0.05f * S; pHL = -f * 0.3f - r - up * 0.6f;
            if (c.GunHold) { pHR = -f * 0.2f + r * 0.6f - up; pHL = -f * 0.1f + r * 0.25f - up; }
        }
        Solve();
        ApplyClips(c, dt);   // animation clips over the coded pose, where there are any (CharacterRigClips.cs)

        if (c.Motion == CharacterMotion.Dead)
        {
            float a = MathF.PI * 0.5f * MathUtil.SmoothStep(Math.Min(1f, stateTime / 0.45f));
            Tip(c.Feet, -a);
            Shift(up * (0.12f * S * a / (MathF.PI * 0.5f)));
        }
        else if (c.Motion == CharacterMotion.Swim) Tip(pelvis, -1.25f);
        else if (c.Motion == CharacterMotion.Swing) Tip(c.Grip, c.ClimbT);

        if (c.Squash > 0f) SquashBy(c.Feet, 1f - c.Squash, 1f + c.Squash * 0.6f);
    }

    // ---------------------------------------------------------------- poses

    Vector3 L(Vector3 root, float x, float y, float z) => root + (r * x + up * y + f * z) * S;

    void PoseStand(in CharacterInput c, Vector3 planar, float speed, float dt)
    {
        Vector3 root = c.Feet;
        float m = moveAmt, run = runAmt;
        Vector3 moveDir = speed > 0.1f ? planar / speed : f;
        float breathe = MathF.Sin(clock * 2.1f);
        float crouch = c.Crouch;

        float bob = (0.02f + 0.04f * run) * m * (1f - MathF.Abs(MathF.Cos(phase)));
        float side = 0.022f * MathF.Sin(phase) * m * (1f - run * 0.5f);
        // Standing: weight shifts slowly from foot to foot (the planted legs flex to follow), the hip on the loaded side dropping a little.
        float idle = 1f - m;
        float shift = MathF.Sin(clock * 0.5f + 0.7f * MathF.Sin(clock * 0.17f));
        side += 0.022f * shift * idle;
        bob += 0.006f * MathF.Abs(shift) * idle;
        breathe *= 1f + 0.8f * idle;
        // Standing still, the legs are nearly straight (hips 0.94 m, knees bent about 6 degrees); moving, the hips sit at
        // the stride's height (0.905 m), blended by how much we're moving. (Standing at 0.905 m was a 35-degree half-sit.
        // Lowering the hips each frame to whatever the feet could reach made a run judder 5 cm a frame: don't.)
        Vector3 pel = L(root, side, HipY - 0.015f + 0.035f * idle - bob - crouch * 0.06f, 0.02f * run);
        // Lean into forward motion only; backing up (the body facing the camera) sits back a touch instead.
        float ahead = speed > 0.1f ? Vector3.Dot(moveDir, f) : 1f;
        float pitch = 0.03f + (0.07f + 0.1f * run) * m * (ahead >= 0f ? ahead : 0.5f * ahead) + crouch * 0.1f;   // running 11 degrees; landing, a slight give (a deeper dip read as squatting)
        Torso(pel, pitch, 0.18f * MathF.Sin(phase) * m * (0.6f + 0.6f * run), c.Lean, breathe * 0.006f);

        // Lower body: the legs face legF (the way we're going, or away from it backing up); the hips turn half as far.
        Vector3 legF = Vector3.Transform(f, Quaternion.CreateFromAxisAngle(up, legYaw)), legR = Vector3.Cross(legF, up);
        Vector3 hipAxis = Vector3.Transform(r, Quaternion.CreateFromAxisAngle(up, legYaw * 0.5f));
        hipR = pelvis + hipAxis * (HipHalf * S);
        hipL = pelvis - hipAxis * (HipHalf * S);

        // A planted foot stays put: it moves back at exactly our speed over the part of the stride it's down for,
        // then swings forward in an arc. Its planted stretch is no longer than the leg can reach, so a jog has a
        // moment with both feet off the ground (it slid 0.2-0.4 m a step when the feet just swung in a sine).
        float D = cycleRate > 1e-3f ? speed / cycleRate : 0f;                  // ground covered in one stride cycle
        float H = MathF.Min((0.42f - 0.12f * run) * D * 0.5f, (0.3f + 0.08f * run) * S);   // half the planted stretch
        // ...and no longer than the leg reaches from the hips' height (past that the knee locked and the foot dragged).
        float legDrop = (HipY - 0.015f + 0.035f * (1f - m) - crouch * 0.06f - AnkleY) * S, legLong = (Thigh + Shin) * S * 0.99f;
        H = MathF.Min(H, MathF.Sqrt(MathF.Max(0f, legLong * legLong - legDrop * legDrop)));
        float down = (D > 1e-3f ? Math.Clamp(2f * H / D, 0.05f, 0.75f) : 0.42f) * MathF.PI;  // half the planted part of the cycle (radians)
        for (int s = -1; s <= 1; s += 2)
        {
            float lp = phase + (s > 0 ? 0f : MathF.PI);
            float a = lp - MathF.PI;                                           // 0 = the middle of this foot's time down
            a -= MathF.Tau * MathF.Floor((a + MathF.PI) / MathF.Tau);
            float along, lift = 0f;
            if (MathF.Abs(a) <= down) along = -H * a / down;
            else
            {
                float t = (a > down ? a - down : a + MathF.Tau - down) / (MathF.Tau - 2f * down);
                // Eased over the ground, not against the body: the foot leaves the ground and lands at a standstill
                // (eased against the body, it set off and touched down at the body's full speed: a skid every step).
                float carried = D * (1f - down / MathF.PI);   // how far the body goes while this foot swings
                along = -H + (2f * H + carried) * MathUtil.SmoothStep(t) - carried * t;
                lift = MathF.Sin(MathF.PI * t) * (0.08f + 0.14f * run) * m * S;
            }
            Vector3 foot = root + legR * (s * 0.105f * S) + up * (AnkleY * S + lift) + moveDir * along;

            // Locked: a foot on the ground stays where it landed in the world, whatever the body does meanwhile
            // (speeding up, slowing down, steering). It lets go when its time down ends, or if the leg can't reach it,
            // then eases back into the stride. (Placed by the stride alone, planted feet slid 2-5 cm a step.)
            int k = s > 0 ? 0 : 1;
            bool onGround = m > 0.05f && MathF.Abs(a) <= down;
            Vector3 hip = s > 0 ? hipR : hipL;
            if (!onGround) footLetGo[k] = false;
            if (onGround && !footLocked[k] && !footLetGo[k]) { footLocked[k] = true; footLock[k] = foot + footEase[k]; }
            if (footLocked[k] && (!onGround || Vector3.Distance(hip, footLock[k]) > (Thigh + Shin) * S))
            {
                footLocked[k] = false;
                footLetGo[k] = onGround;
                footEase[k] = footLock[k] - foot;
            }
            if (footLocked[k]) foot = footLock[k];
            else
            {
                footEase[k] *= MathF.Exp(-12f * dt);
                foot += footEase[k];
            }

            Vector3 sh = s > 0 ? shR : shL;
            float swing = -MathF.Sin(lp) * (0.1f + 0.2f * run) * m;
            // Running, the elbows bend to about a right angle and the hands pump from hip to chest (a straight arm
            // reaching forward read as a zombie): hands higher and closer in, rising as they swing forward.
            float pump = run * m;
            // The elbow works through the swing: the hand rises as it comes forward and the elbow opens as it goes back
            // (a fixed elbow read as stiff). Standing, the arms drift a little with the breath, each to its own beat.
            float elbowWork = MathF.Max(0f, swing) * 0.5f * pump + MathF.Min(0f, swing) * 0.3f * m;
            float drift = MathF.Sin(clock * (1.05f + 0.13f * s) + s * 0.8f) * idle;
            Vector3 hand = sh + up * (-(0.52f - 0.2f * pump - crouch * 0.08f) * S + elbowWork * S + 0.01f * drift * S)
                           + f * ((swing * (1f - 0.35f * pump) + 0.04f + 0.04f * pump + crouch * 0.1f + 0.022f * drift) * S)
                           + bodyRight * (s * (0.035f + 0.01f * breathe - 0.03f * pump) * S);
            Vector3 armPole = -f * (1f + pump) + r * (s * 0.4f) - up * 0.3f;
            Vector3 legPole = legF + legR * (s * 0.12f);
            if (s > 0) { tFR = foot; tHR = hand; pHR = armPole; pFR = legPole; }
            else { tFL = foot; tHL = hand; pHL = armPole; pFL = legPole; }
        }
        // Toes point along the legs (backing up, legF faces away from the way we go, so they never point backwards).
        footDirR = footDirL = legF;
    }

    void PoseAir(in CharacterInput c)
    {
        Vector3 root = c.Feet;
        float rising = Math.Clamp(c.Velocity.Y / 5f, 0f, 1f);
        // Arms flail up only in a real fall: an ordinary hop lands at about 10 m/s and threw its arms overhead every time.
        float falling = Math.Clamp((-c.Velocity.Y - 8f) / 8f, 0f, 1f);
        float flail = MathF.Sin(clock * 9f) * 0.05f * falling;
        // A running leap is a stride in the air: lead leg reaching forward, trailing leg bent up behind, the body
        // pitched into it and the arms swinging opposite (a standing jump keeps the tucked pose).
        float leap = Math.Clamp((new Vector2(c.Velocity.X, c.Velocity.Z).Length() - 3f) / 4f, 0f, 1f) * (1f - 0.6f * falling);
        // Only a slight lean into a leap (14 degrees read as bent over, looking down).
        Torso(L(root, 0f, HipY, 0f), 0.05f + 0.04f * rising - 0.05f * falling + 0.05f * leap, 0f, Vector3.Zero, 0f);

        // Both legs together, a two-footed jump: knees drawn up on the way up, reaching down for the landing (one
        // knee up and the other trailing read as a skip). A running leap splits them only a little.
        // A slight knee bend leaving and meeting the ground, a clear one at the top, one leg a little more than the
        // other (knees drawn right up read as squatting; held nearly straight, as a pencil).
        float tuck = 0.07f + 0.11f * (1f - Math.Clamp(MathF.Abs(c.Velocity.Y) / 5f, 0f, 1f));
        // Each leg its own way: a small scissor through the flight, the right foot leading off the ground and the left
        // leading into the landing, the forward knee the higher (both moving as one read as stiff; a 0.5 m split, a skip).
        float scissor = MathF.Sin(stateTime * 6.5f + 0.4f) * (0.12f + 0.04f * leap);
        tFR = L(root, 0.11f, tuck + 0.3f * scissor + flail, 0.04f + scissor + 0.08f * leap);
        tFL = L(root, -0.11f, tuck * 0.8f - 0.3f * scissor - flail, 0.02f - scissor - 0.04f * leap);
        pFR = f; pFL = f;
        // The arms ride the jump's arc: thrown up and forward off the ground, settling at the top, lifting out to the
        // sides for balance coming down (held in one pose from take-off to landing, they read as stiff).
        float up1 = Math.Clamp(c.Velocity.Y / 5f, 0f, 1f), down1 = Math.Clamp(-c.Velocity.Y / 5f, 0f, 1f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 sh = s > 0 ? shR : shL;
            // Hanging nearly the arm's length from the shoulder, so the elbows bend only 20-35 degrees and the arms swing
            // rather than fold (held 30 cm from the shoulder, the elbows folded to a right angle: weirdly bent).
            Vector3 hand = sh + f * (0.08f * up1 * S) + r * (s * 0.08f * down1 * S)
                              + r * (s * MathUtil.Lerp(0.14f, 0.3f, falling) * S)
                              + up * (MathUtil.Lerp(-0.48f, 0.12f, falling) * S + flail * s)
                              + f * (MathUtil.Lerp(0.1f, 0.02f, falling) * S);
            // (No opposite-arm swing in a leap any more: the legs stay together, and an arm thrown back folded its elbow 71 degrees.)
            if (s > 0) { tHR = hand; pHR = -f - up + r * 0.5f; } else { tHL = hand; pHL = -f - up - r * 0.5f; }
        }
        footDirR = footDirL = Vector3.Normalize(f - up * 0.35f);
    }

    /// <summary>Where the shoulders hang under the hands: close to the wall, arms nearly straight.</summary>
    Vector3 HangShoulders(in CharacterInput c)
        => c.Grip + Flat(c.WallNormal) * (c.OnLip ? -0.03f : 0.15f) * S - up * (0.53f * S);

    void PoseHang(in CharacterInput c, float dt)
    {
        Vector3 n = Flat(c.WallNormal);
        shimmyPhase += c.Shimmy * dt * 6.5f;
        float shimmying = Math.Clamp(MathF.Abs(c.Shimmy) / 1.5f, 0f, 1f);
        float settle = MathF.Sin(stateTime * 5.5f) * 0.05f * MathF.Exp(-stateTime * 3f);   // swing in after the grab
        float sway = MathF.Sin(shimmyPhase) * 0.04f * shimmying;

        Vector3 shoulders = HangShoulders(c);
        Vector3 pel = shoulders - up * (Spine * S) + f * (0.03f * S) - n * settle + r * sway;
        Torso(pel, 0f, 0f, Vector3.Zero, 0f, shoulders);

        // Hand over hand: the leading hand reaches, the other catches up.
        float reach = MathF.Sin(shimmyPhase) * 0.07f * shimmying;
        float lift = MathF.Max(0f, MathF.Cos(shimmyPhase)) * 0.05f * shimmying;
        tHR = c.Grip + r * ((0.17f + reach) * S) - n * (0.05f * S) + up * ((0.02f + (reach > 0f ? lift : 0f)) * S);
        tHL = c.Grip - r * ((0.17f - reach) * S) - n * (0.05f * S) + up * ((0.02f + (reach < 0f ? lift : 0f)) * S);
        pHR = r + n * 0.4f; pHL = -r + n * 0.4f;

        Vector3 root = pel - up * (HipY * S);
        float kick = MathF.Sin(shimmyPhase + 1.2f) * 0.08f * shimmying;
        tFR = root + r * ((0.12f + kick) * S) + up * ((0.12f + 0.03f * MathF.Sin(clock * 1.3f)) * S) + f * (0.12f * S);
        tFL = root - r * ((0.11f - kick) * S) + up * (0.08f * S) + f * (0.08f * S);
        pFR = f; pFL = f;
        footDirR = footDirL = Vector3.Normalize(f * 0.5f - up);
    }

    void PoseClimbUp(in CharacterInput c)
    {
        float t = Math.Clamp(c.ClimbT, 0f, 1f);
        Vector3 n = Flat(c.WallNormal);
        Vector3 hangRoot = HangShoulders(c) - up * ((HipY + Spine) * S);
        float upT = MathUtil.SmoothStep(t / 0.6f);
        float fwdT = MathUtil.SmoothStep((t - 0.45f) / 0.55f);
        var root = new Vector3(MathUtil.Lerp(hangRoot.X, c.ClimbEnd.X, fwdT),
                               MathUtil.Lerp(hangRoot.Y, c.ClimbEnd.Y, upT),
                               MathUtil.Lerp(hangRoot.Z, c.ClimbEnd.Z, fwdT));
        float bend = MathF.Sin(MathF.PI * t);
        Torso(L(root, 0f, HipY - 0.22f * bend, 0f), 0.6f * bend, 0f, Vector3.Zero, 0f);

        // Hands stay on the edge while the body comes up over them, then let go.
        float let = MathUtil.SmoothStep((t - 0.65f) / 0.35f);
        Vector3 gripR = c.Grip + r * (0.17f * S) - n * (0.05f * S) + up * (0.02f * S);
        Vector3 gripL = c.Grip - r * (0.17f * S) - n * (0.05f * S) + up * (0.02f * S);
        tHR = Vector3.Lerp(gripR, shR - up * (0.52f * S) + f * (0.04f * S), let);
        tHL = Vector3.Lerp(gripL, shL - up * (0.52f * S) + f * (0.04f * S), let);
        pHR = n + up * 0.6f + r * 0.3f; pHL = n + up * 0.6f - r * 0.3f;

        // One knee comes up onto the edge, then both feet stand.
        float knee = MathUtil.SmoothStep((t - 0.25f) / 0.3f) * (1f - MathUtil.SmoothStep((t - 0.7f) / 0.3f));
        Vector3 standR = L(root, 0.105f, AnkleY, 0f), standL = L(root, -0.105f, AnkleY, 0f);
        Vector3 edge = c.Grip + r * (0.1f * S) - n * (0.12f * S) + up * (0.06f * S);
        tFR = Vector3.Lerp(standR, edge, knee);
        tFL = standL;
        pFR = f + up * 0.3f; pFL = f;
    }

    void PoseWallClimb(in CharacterInput c)
    {
        Vector3 root = c.Feet;
        Torso(L(root, 0f, HipY, 0.05f), -0.06f, 0f, Vector3.Zero, 0f);
        float a = clock * 6f;
        tHR = L(root, 0.2f, 1.78f + 0.12f * MathF.Sin(a), 0.28f);
        tHL = L(root, -0.2f, 1.78f + 0.12f * MathF.Sin(a + MathF.PI), 0.28f);
        tFR = L(root, 0.13f, 0.3f + 0.12f * MathF.Sin(a + MathF.PI), 0.24f);
        tFL = L(root, -0.13f, 0.3f + 0.12f * MathF.Sin(a), 0.24f);
        pHR = r - f; pHL = -r - f; pFR = f; pFL = f;
    }

    /// <summary>On a drainpipe or ladder: hands and feet on it, hand over hand as it climbs (ClimbT is the climb phase).</summary>
    void PosePoleClimb(in CharacterInput c)
    {
        Vector3 n = Flat(c.WallNormal);
        bool ladder = c.Shimmy > 0.5f;
        float a = c.ClimbT;
        Vector3 root = c.Feet;
        Vector3 grip = c.Grip;
        Vector3 pel = L(root, 0f, HipY - 0.06f, 0.02f);
        Torso(pel, -0.04f, 0f, Vector3.Zero, 0f);
        float handW = ladder ? 0.19f : 0.06f, footW = ladder ? 0.16f : 0.1f;
        tHR = grip + r * (handW * S) + up * ((0.1f * MathF.Sin(a)) * S) + n * (0.02f * S);
        tHL = grip - r * (handW * S) + up * ((0.1f * MathF.Sin(a + MathF.PI) - 0.14f) * S) + n * (0.02f * S);
        pHR = r + n * 0.8f; pHL = -r + n * 0.8f;
        Vector3 footBase = new(grip.X, root.Y, grip.Z);
        tFR = footBase + r * (footW * S) + up * ((0.32f + 0.12f * MathF.Sin(a + MathF.PI)) * S) + n * (0.08f * S);
        tFL = footBase - r * (footW * S) + up * ((0.32f + 0.12f * MathF.Sin(a)) * S) + n * (0.08f * S);
        pFR = r * 0.6f + n; pFL = -r * 0.6f + n;
        footDirR = footDirL = Vector3.Normalize(f - up * 0.3f);
    }

    /// <summary>Hanging from a swing bar or rope: arms up to the hands, the body swung out by ClimbT radians.</summary>
    void PoseSwing(in CharacterInput c)
    {
        Vector3 grip = c.Grip;
        float angle = c.ClimbT;
        Vector3 shoulders = grip - up * (0.5f * S);
        Vector3 pel = shoulders - up * (Spine * S);
        Torso(pel, 0f, 0f, Vector3.Zero, 0f, shoulders);
        tHR = grip + r * (0.13f * S);
        tHL = grip - r * (0.13f * S);
        pHR = r - f * 0.2f; pHL = -r - f * 0.2f;
        // Legs trail the swing: knees bend a little forward at the back of the swing, and stretch at the front.
        Vector3 root = pel - up * (HipY * S);
        float tuck = 0.12f + 0.1f * MathF.Max(0f, -angle);
        tFR = root + r * (0.1f * S) + up * ((AnkleY + tuck) * S) + f * ((0.06f + 0.18f * angle) * S);
        tFL = root - r * (0.1f * S) + up * ((AnkleY + tuck * 0.6f) * S) + f * ((0.02f + 0.14f * angle) * S);
        pFR = f; pFL = f;
        footDirR = footDirL = Vector3.Normalize(f * 0.4f - up);
        // (The whole body swings out round the hands after the arms and legs are solved: see Animate.)
    }

    void PoseSwim(in CharacterInput c)
    {
        Vector3 root = c.Feet;
        Torso(L(root, 0f, HipY, 0f), 0f, 0.15f * MathF.Sin(clock * 4f), Vector3.Zero, 0f);
        for (int s = -1; s <= 1; s += 2)
        {
            float a = clock * 4f + (s > 0 ? 0f : MathF.PI);
            Vector3 sh = s > 0 ? shR : shL;
            Vector3 hand = sh + up * (MathF.Sin(a) * 0.35f * S) + f * (MathF.Cos(a) * 0.35f * S + 0.1f * S) + r * (s * 0.12f * S);
            Vector3 foot = L(root, s * 0.1f, AnkleY + 0.05f, 0.1f * MathF.Sin(clock * 8f + s));
            if (s > 0) { tHR = hand; tFR = foot; pHR = r - f; pFR = f; }
            else { tHL = hand; tFL = foot; pHL = -r - f; pFL = f; }
        }
    }

    // ---------------------------------------------------------------- solving

    /// <summary>Spine, shoulders, hips and head from the pelvis. chestAt overrides where the shoulders end up.</summary>
    void Torso(Vector3 pel, float pitch, float twist, Vector3 lean, float breathe, Vector3? chestAt = null)
    {
        pelvis = pel;
        Vector3 spineDir = chestAt is Vector3 ca
            ? Vector3.Normalize(ca - pel)
            : Vector3.Normalize(up + f * MathF.Tan(pitch) + lean * 1.1f);
        chest = chestAt ?? pel + spineDir * ((Spine + breathe) * S);
        bodyUp = spineDir;
        Vector3 sr = Vector3.Transform(r, Quaternion.CreateFromAxisAngle(spineDir, twist));
        bodyRight = Vector3.Normalize(sr - spineDir * Vector3.Dot(sr, spineDir));
        shR = chest + bodyRight * (ShoulderHalf * S) - spineDir * (0.02f * S);
        shL = chest - bodyRight * (ShoulderHalf * S) - spineDir * (0.02f * S);
        hipR = pelvis + r * (HipHalf * S);
        hipL = pelvis - r * (HipHalf * S);
        neck = chest + spineDir * (0.03f * S);
        hipsUp = Vector3.Normalize(up * 0.6f + spineDir * 0.4f);
        Vector3 headDir = Vector3.Normalize(spineDir * 0.55f + up * 0.45f + lean * 0.5f);
        head = neck + headDir * ((NeckLen + HeadR) * S);
    }

    void Solve()
    {
        kneeR = TwoBone(hipR, tFR, Thigh * S, Shin * S, pFR, out ankleR, out bendFR);
        kneeL = TwoBone(hipL, tFL, Thigh * S, Shin * S, pFL, out ankleL, out bendFL);
        SolveArms();
    }

    void SolveArms()
    {
        elR = TwoBone(shR, tHR, UpperArm * S, Forearm * S, pHR, out wrR, out bendHR);
        elL = TwoBone(shL, tHL, UpperArm * S, Forearm * S, pHL, out wrL, out bendHL);
    }

    /// <summary>Two-bone IK: the joint between a and the end, bending toward pole. end = the reached point.</summary>
    static Vector3 TwoBone(Vector3 a, Vector3 target, float l1, float l2, Vector3 pole, out Vector3 end, out Vector3 bend)
    {
        Vector3 d = target - a;
        float dist = d.Length();
        Vector3 dir = dist > 1e-5f ? d / dist : -Vector3.UnitY;
        dist = Math.Clamp(dist, MathF.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-4f);
        end = a + dir * dist;
        float cosA = Math.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
        float sinA = MathF.Sqrt(1f - cosA * cosA);
        Vector3 p = pole - dir * Vector3.Dot(pole, dir);
        if (p.LengthSquared() < 1e-6f) p = Vector3.Cross(dir, Vector3.UnitX);
        p = Vector3.Normalize(p);
        bend = p;
        return a + dir * (l1 * cosA) + p * (l1 * sinA);
    }

    void ForEachJoint(Func<Vector3, Vector3> map)
    {
        pelvis = map(pelvis); hipL = map(hipL); hipR = map(hipR); kneeL = map(kneeL); kneeR = map(kneeR);
        ankleL = map(ankleL); ankleR = map(ankleR); chest = map(chest); shL = map(shL); shR = map(shR);
        elL = map(elL); elR = map(elR); wrL = map(wrL); wrR = map(wrR); neck = map(neck); head = map(head);
    }

    /// <summary>Tip the whole body over around a point (negative = forward, toward the facing).</summary>
    void Tip(Vector3 pivot, float angle)
    {
        var q = Quaternion.CreateFromAxisAngle(r, angle);
        ForEachJoint(p => pivot + Vector3.Transform(p - pivot, q));
        bodyUp = Vector3.Transform(bodyUp, q);
        bodyRight = Vector3.Transform(bodyRight, q);
        hipsUp = Vector3.Transform(hipsUp, q);
        bendHR = Vector3.Transform(bendHR, q); bendHL = Vector3.Transform(bendHL, q);
        bendFR = Vector3.Transform(bendFR, q); bendFL = Vector3.Transform(bendFL, q);
        footDirR = Vector3.Transform(footDirR, q);
        footDirL = Vector3.Transform(footDirL, q);
    }

    void Shift(Vector3 by) => ForEachJoint(p => p + by);

    void SquashBy(Vector3 root, float sy, float sw)
        => ForEachJoint(p =>
        {
            Vector3 d = p - root;
            return root + new Vector3(d.X * sw, d.Y * sy, d.Z * sw);
        });

    static Vector3 Flat(Vector3 v)
    {
        v.Y = 0f;
        return v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : Vector3.UnitZ;
    }

    // ---------------------------------------------------------------- bones (for a skinned model)

    /// <summary>
    /// Where each bone of a skinned model goes this frame: its head (the joint it turns around),
    /// the way it points, and its side axis (the elbow / knee hinge for limbs).
    /// </summary>
    /// <summary>A forearm's side axis turned `a` radians about the forearm (pronation/supination: the hand turns with it).</summary>
    static Vector3 Twist(Vector3 side, Vector3 along, float a)
        => a == 0f || along.LengthSquared() < 1e-10f ? side : Vector3.Transform(side, Quaternion.CreateFromAxisAngle(Vector3.Normalize(along), a));

    public BoneFrame Frame(RigBone b) => b switch
    {
        RigBone.Hips => new(pelvis, hipsUp, hipR - hipL),
        RigBone.Spine => new(pelvis, chest - pelvis, bodyRight),
        RigBone.Head => new(neck, head - neck, headRight),
        RigBone.UpperArmR => new(shR, elR - shR, Vector3.Cross(bendHR, elR - shR)),
        RigBone.ForearmR => new(elR, wrR - elR, Twist(Vector3.Cross(bendHR, elR - shR), wrR - elR, handTwist)),
        RigBone.UpperArmL => new(shL, elL - shL, Vector3.Cross(bendHL, elL - shL)),
        RigBone.ForearmL => new(elL, wrL - elL, Twist(Vector3.Cross(bendHL, elL - shL), wrL - elL, -handTwist)),
        RigBone.ThighR => new(hipR, kneeR - hipR, Vector3.Cross(bendFR, kneeR - hipR)),
        RigBone.ShinR => new(kneeR, ankleR - kneeR, Vector3.Cross(bendFR, kneeR - hipR)),
        RigBone.FootR => new(ankleR, footDirR, Vector3.Cross(bendFR, kneeR - hipR)),
        RigBone.ThighL => new(hipL, kneeL - hipL, Vector3.Cross(bendFL, kneeL - hipL)),
        RigBone.ShinL => new(kneeL, ankleL - kneeL, Vector3.Cross(bendFL, kneeL - hipL)),
        _ => new(ankleL, footDirL, Vector3.Cross(bendFL, kneeL - hipL)),
    };

    // ---------------------------------------------------------------- drawing

    void Cap(Vector3 a, Vector3 b, float radius, Color color) => DrawCapsule(a, b, radius * S, 8, 3, color);
    void Ball(Vector3 p, float radius, Color color) => DrawSphereEx(p, radius * S, 8, 10, color);

    public void Draw(CharacterLook k)
    {
        Color shirtDark = MathUtil.Shade(k.Shirt, 0.82f);
        Color gearDark = MathUtil.Shade(k.Gear, 0.75f);

        // Legs: trousers to mid-shin, then boots, then the foot.
        DrawLeg(hipR, kneeR, ankleR, footDirR, k);
        DrawLeg(hipL, kneeL, ankleL, footDirL, k);

        // Hips and belt.
        Cap(hipL, hipR, 0.11f, k.Trousers);
        Cap(Vector3.Lerp(hipL, hipR, 0.08f) + bodyUp * (0.075f * S), Vector3.Lerp(hipL, hipR, 0.92f) + bodyUp * (0.075f * S), 0.108f, k.Gear);

        // Torso: two capsules side by side, so it's broader than it is deep; shoulders across the top.
        Vector3 waist = pelvis + bodyUp * (0.1f * S), top = chest - bodyUp * (0.07f * S);
        Cap(waist + bodyRight * (0.06f * S), top + bodyRight * (0.075f * S), 0.125f, k.Shirt);
        Cap(waist - bodyRight * (0.06f * S), top - bodyRight * (0.075f * S), 0.125f, k.Shirt);
        Cap(shL, shR, 0.075f, k.Shirt);

        Vector3 front = Vector3.Normalize(Vector3.Cross(bodyUp, bodyRight));   // the way the chest faces

        if (k.Satchel)
        {
            // Strap from the right shoulder across the chest to a bag on the left hip.
            Cap(shR + front * (0.07f * S) + bodyUp * (0.02f * S), hipL + front * (0.1f * S) + bodyUp * (0.1f * S), 0.017f, k.Gear);
            Vector3 bag = hipL - bodyRight * (0.1f * S) - bodyUp * (0.04f * S);
            Cap(bag - front * (0.05f * S), bag + front * (0.08f * S), 0.075f, gearDark);
        }
        if (k.Holster)
            Cap(hipR + bodyRight * (0.07f * S) - bodyUp * (0.03f * S), hipR + bodyRight * (0.075f * S) - bodyUp * (0.2f * S), 0.035f, gearDark);

        // Arms: sleeve, rolled cuff, bare forearm, hand.
        DrawArm(shR, elR, wrR, k, shirtDark);
        DrawArm(shL, elL, wrL, k, shirtDark);

        // Neck and head.
        Vector3 headUp = Vector3.Normalize(head - neck);
        Vector3 face = Vector3.Normalize(front - headUp * Vector3.Dot(front, headUp));
        Vector3 faceRight = Vector3.Cross(face, headUp);
        Cap(chest, Vector3.Lerp(neck, head, 0.4f), 0.05f, k.Skin);
        Ball(head, HeadR, k.Skin);
        Ball(head + headUp * (0.028f * S) - face * (0.032f * S) + hairLag, HeadR * 1.01f, k.Hair);
        Ball(head + face * (0.1f * S) - headUp * (0.012f * S), 0.02f, MathUtil.Shade(k.Skin, 0.92f));                 // nose
        Color eye = new((byte)30, (byte)24, (byte)20, (byte)255);
        Ball(head + face * (0.092f * S) + headUp * (0.018f * S) + faceRight * (0.036f * S), 0.013f, eye);
        Ball(head + face * (0.092f * S) + headUp * (0.018f * S) - faceRight * (0.036f * S), 0.013f, eye);
        if (k.Headband is Color band)
            DrawCylinderEx(head + headUp * (0.01f * S), head + headUp * (0.055f * S), HeadR * 1.04f * S, HeadR * 1.0f * S, 12, band);
    }

    void DrawLeg(Vector3 hip, Vector3 knee, Vector3 ankle, Vector3 footDir, CharacterLook k)
    {
        Cap(hip, knee, 0.078f, k.Trousers);
        Vector3 mid = Vector3.Lerp(knee, ankle, 0.55f);
        Cap(knee, mid, 0.064f, k.Trousers);
        Cap(mid, ankle, 0.066f, k.Boots);
        Vector3 fd = Vector3.Normalize(footDir);
        Vector3 down = -bodyUp;
        Cap(ankle - fd * (0.04f * S) + down * (0.035f * S), ankle + fd * (0.15f * S) + down * (0.045f * S), 0.05f, k.Boots);
    }

    void DrawArm(Vector3 sh, Vector3 el, Vector3 wr, CharacterLook k, Color cuff)
    {
        Cap(sh, el, 0.06f, k.Shirt);
        Cap(el, Vector3.Lerp(el, wr, 0.22f), 0.058f, cuff);
        Cap(el, wr, 0.046f, k.Skin);
        Vector3 d = wr - el;
        Ball(wr + (d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : -up) * (0.045f * S), 0.05f, k.Skin);
    }
}
