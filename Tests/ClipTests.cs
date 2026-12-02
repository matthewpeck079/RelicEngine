using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>
/// Animation clips (Game/AnimationClips.cs, Game/CharacterRigClips.cs): a pose turned into model bone transforms the
/// way SkinnedBody.Draw does it, baked back into a clip, comes out as the same pose; and the rig plays it.
/// </summary>
public class ClipTests
{
    const float K = 1.8f / 1.73f;   // the explorer is built 1.8 m tall

    /// <summary>A stand-in for explorer.glb's bind pose: its joints (glTF axes: facing +Z, right -X), bones turned oddly.</summary>
    static AnimationClips.Bind MakeBind(out Transform[] bind)
    {
        float hipY = CharacterRig.HipY * K, chestY = hipY + CharacterRig.Spine * K;
        float spread = 17f * MathF.PI / 180f;
        var head = new Vector3[AnimClip.Bones];
        head[(int)RigBone.Hips] = new(0, hipY, 0);
        head[(int)RigBone.Spine] = new(0, hipY + 0.001f, 0);
        head[(int)RigBone.Head] = new(0, chestY + 0.03f * K, 0);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            bool right = sx < 0;
            var sh = new Vector3(sx * CharacterRig.ShoulderHalf * K, chestY - 0.02f * K, 0);
            var arm = new Vector3(sx * MathF.Sin(spread), -MathF.Cos(spread), 0);
            var hip = new Vector3(sx * CharacterRig.HipHalf * K, hipY, 0);
            head[(int)(right ? RigBone.UpperArmR : RigBone.UpperArmL)] = sh;
            head[(int)(right ? RigBone.ForearmR : RigBone.ForearmL)] = sh + arm * (CharacterRig.UpperArm * K);
            head[(int)(right ? RigBone.ThighR : RigBone.ThighL)] = hip;
            head[(int)(right ? RigBone.ShinR : RigBone.ShinL)] = hip - Vector3.UnitY * (CharacterRig.Thigh * K);
            head[(int)(right ? RigBone.FootR : RigBone.FootL)] = hip - Vector3.UnitY * ((CharacterRig.Thigh + CharacterRig.Shin) * K);
        }
        bind = new Transform[AnimClip.Bones];
        for (int b = 0; b < AnimClip.Bones; b++)
            bind[b] = new Transform { Translation = head[b], Rotation = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.3f * b, 0.7f - 0.2f * b, 0.1f * b)), Scale = Vector3.One };
        var rot = new Quaternion[AnimClip.Bones];
        var dir = new Vector3[AnimClip.Bones];
        var side = new Vector3[AnimClip.Bones];
        SkinnedBody.BindFrames(bind, rot, dir, side);
        return new AnimationClips.Bind(rot, dir, side, K);
    }

    /// <summary>The model's bone transforms for the rig's pose, exactly as SkinnedBody.Draw writes them.</summary>
    static Transform[] AsModel(CharacterRig rig, AnimationClips.Bind bind)
    {
        var t = new Transform[AnimClip.Bones];
        for (int b = 0; b < AnimClip.Bones; b++)
        {
            BoneFrame f = rig.Frame((RigBone)b);
            Quaternion delta = SkinnedBody.FrameToFrame(bind.Dir[b], bind.Side[b], f.Dir, f.Side);
            t[b] = new Transform { Translation = f.Head, Rotation = Quaternion.Normalize(delta * bind.Rotation[b]), Scale = Vector3.One };
        }
        return t;
    }

    /// <summary>A coded pose (no clips, whatever Content/Animations holds): the poses these tests turn into clips.</summary>
    static CharacterRig Posed(CharacterMotion motion, Vector3 velocity, Vector3 facing, Vector3? gun = null, int frames = 50)
    {
        var keep = AnimationClips.TestClips;
        AnimationClips.TestClips ??= new Dictionary<string, AnimClip>();
        try { return PosedNow(motion, velocity, facing, gun, frames); }
        finally { AnimationClips.TestClips = keep; }
    }

    static CharacterRig PosedNow(CharacterMotion motion, Vector3 velocity, Vector3 facing, Vector3? gun, int frames)
    {
        var rig = new CharacterRig(1.8f);
        for (int i = 0; i < frames; i++)
            rig.Animate(new CharacterInput
            {
                Motion = motion, Feet = Vector3.Zero, Facing = facing, Velocity = velocity,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed, RightHand = gun,
            }, 1f / 60f);
        return rig;
    }

    static Vector3[] Joints(in RigPose p) => new[]
    {
        p.Pelvis, p.HipL, p.HipR, p.KneeL, p.KneeR, p.AnkleL, p.AnkleR, p.Chest, p.ShL, p.ShR, p.ElL, p.ElR, p.WrL, p.WrR, p.Neck, p.Head,
    };

    static float WorstGap(in RigPose a, in RigPose b)
    {
        Vector3[] x = Joints(a), y = Joints(b);
        return x.Zip(y, Vector3.Distance).Max();
    }

    [Theory]
    [InlineData(CharacterMotion.Stand, 0f, 0f)]     // standing (breathing)
    [InlineData(CharacterMotion.Stand, 0f, 5.6f)]   // the jog: legs and arms mid-stride
    [InlineData(CharacterMotion.Air, 4f, 3f)]       // a running leap
    public void A_pose_baked_to_a_clip_comes_back_the_same(CharacterMotion motion, float vy, float vz)
    {
        var bind = MakeBind(out _);
        var rig = Posed(motion, new Vector3(0, vy, vz), Vector3.UnitZ);
        var clip = AnimationClips.Bake("test", new[] { AsModel(rig, bind) }, bind);
        var d = new Vector3[AnimClip.Bones];
        var s = new Vector3[AnimClip.Bones];
        clip.Sample(0f, false, d, s, out Vector3 pelvis);
        var back = AnimationClips.Build(pelvis * rig.Scale, d, s, rig.Scale);
        // Joints come back with the rig's fixed bone lengths: only the breathing spine (under 1.5 cm) differs.
        Assert.True(WorstGap(back, rig.Pose) < 0.015f, $"worst joint off by {WorstGap(back, rig.Pose):0.000} m");
        Assert.True(Vector3.Dot(back.FootDirR, rig.Pose.FootDirR) > 0.999f);
        Assert.True(Vector3.Dot(Vector3.Normalize(back.HeadRight), Vector3.Normalize(rig.Pose.HeadRight)) > 0.999f);
    }

    [Fact]
    public void The_rig_plays_a_clip_where_it_is_and_keeps_its_hands_on_a_gun()
    {
        var bind = MakeBind(out _);
        // The "fall": a leap pose, at the origin facing +Z. (In the air a clip plays as made: standing, the idle is
        // stood tall with its feet pinned to the ground.)
        var source = Posed(CharacterMotion.Air, new Vector3(0, 4, 3), Vector3.UnitZ);
        var clip = AnimationClips.Bake("fall", new[] { AsModel(source, bind) }, bind);
        float moveArms = GameSettings.ClipMoveArms;
        try
        {
            GameSettings.ClipMoveArms = 0f;   // the clip's own arms, not blended toward the coded swing
            AnimationClips.TestClips = new Dictionary<string, AnimClip> { ["fall"] = clip };
            var feet = new Vector3(5, 1, -3);
            var facing = -Vector3.UnitX;
            var rig = new CharacterRig(1.8f);
            Vector3? gun = null;
            for (int i = 0; i < 60; i++)
            {
                if (i == 40) gun = feet + new Vector3(-0.5f, 1.4f, 0.1f);
                rig.Animate(new CharacterInput
                {
                    Motion = CharacterMotion.Air, Feet = feet, Facing = facing, Velocity = Vector3.Zero,   // not rising: all "fall"
                    WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed, RightHand = gun,
                }, 1f / 60f);
                if (i == 39)
                {
                    // The clip's pose, turned to face -X and stood on the feet.
                    var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(facing.X, facing.Z));
                    var want = Joints(source.Pose).Select(p => feet + Vector3.Transform(p, q)).ToArray();
                    float worst = Joints(rig.Pose).Zip(want, Vector3.Distance).Max();
                    Assert.True(worst < 0.015f, $"playing the clip, worst joint off by {worst:0.000} m");
                }
            }
            Assert.True(Vector3.Distance(rig.RightHand, gun!.Value) < 0.01f, "the hand left the gun");
        }
        finally { AnimationClips.TestClips = null; GameSettings.ClipMoveArms = moveArms; }
    }

    // ---------------------------------------------------------------- the real clips (Content/Animations)

    static bool HaveClips => AnimationClips.Current.ContainsKey("run");

    [Theory]
    [InlineData(2.5f, 0f)]      // walk
    [InlineData(5.6f, 0f)]      // the jog
    [InlineData(7.8f, 0f)]      // sprint
    [InlineData(5.6f, 90f)]     // steering
    public void With_clips_planted_feet_hold(float speed, float degPerSec)
    {
        Assert.True(HaveClips, "no clips in Content/Animations (Art/mocap_clips.py makes them)");
        // A planted foot holds at the heel (walking: the ankle stays put as the toe settles) or at the toe (running: the
        // ball of the foot stays put as the heel rolls up), so each foot is measured at both and the steadier counts.
        var (ankles, toes, steps) = RigTests.SteerFeet(speed, degPerSec);
        float Held(Func<(Vector3 L, Vector3 R), Vector3> ankle, Func<(Vector3 L, Vector3 R), Vector3> toe)
            => MathF.Min(RigTests.WorstSlide(ankles.Select(ankle).ToList()), RigTests.WorstSlide(toes.Select(toe).ToList()));
        float l = Held(a => a.L, t => t.L), r = Held(a => a.R, t => t.R);
        Assert.True(MathF.Max(l, r) < 0.025f, $"{speed} m/s turning {degPerSec}: a planted foot slid {MathF.Max(l, r):F3} m");
        Assert.InRange(steps, 2.0f, 4.3f);
    }

    [Theory]
    [InlineData(2.5f)]
    [InlineData(5.6f)]
    [InlineData(7.8f)]
    public void With_clips_the_hips_never_jump(float speed)
    {
        Assert.True(HaveClips, "no clips in Content/Animations");
        var rig = new CharacterRig(GameSettings.PlayerHeight);
        var feet = Vector3.Zero;
        float worst = 0f, lastY = float.NaN;
        for (int i = 0; i < 420; i++)
        {
            Vector3 v = i is >= 90 and < 300 ? new Vector3(0, 0, -speed) : Vector3.Zero;
            feet += v / 60f;
            rig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = feet, Facing = new Vector3(0, 0, -1), Velocity = v,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, 1f / 60f);
            float y = rig.Pose.Pelvis.Y;
            if (!float.IsNaN(lastY)) worst = MathF.Max(worst, MathF.Abs(y - lastY));
            lastY = y;
        }
        Assert.True(worst < 0.025f, $"{speed} m/s: the hips jumped {worst * 100f:F1} cm in one frame");
    }

    [Theory]
    [InlineData(5.6f)]
    [InlineData(7.8f)]
    public void With_clips_running_arms_swing_close_in(float speed)
    {
        // The clips' own arms fly out sideways (up to 50-62 degrees) with a near-fixed elbow: stiff. Running, the arms
        // stay within 30 degrees of the body, swing through 30+ degrees and the elbow works through 15+.
        Assert.True(HaveClips, "no clips in Content/Animations");
        var rig = new CharacterRig(GameSettings.PlayerHeight);
        var facing = new Vector3(0, 0, -1);
        Vector3 feet = Vector3.Zero, right = Vector3.Cross(facing, Vector3.UnitY);
        float outMax = 0f, swingMin = 999f, swingMax = -999f, elbowMin = 999f, elbowMax = -999f;
        for (int i = 0; i < 300; i++)
        {
            var v = facing * speed; feet += v / 60f;
            rig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = feet, Facing = facing, Velocity = v,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, 1f / 60f);
            if (i < 150) continue;
            var p = rig.Pose;
            Vector3 ua = p.ElR - p.ShR;
            outMax = MathF.Max(outMax, MathF.Atan2(Vector3.Dot(ua, right), -ua.Y) * 57.3f);
            float swing = MathF.Atan2(Vector3.Dot(ua, facing), -ua.Y) * 57.3f;
            swingMin = MathF.Min(swingMin, swing); swingMax = MathF.Max(swingMax, swing);
            float elbow = 180f - MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(p.ShR - p.ElR), Vector3.Normalize(p.WrR - p.ElR)), -1f, 1f)) * 57.3f;
            elbowMin = MathF.Min(elbowMin, elbow); elbowMax = MathF.Max(elbowMax, elbow);
        }
        Assert.True(outMax < 30f, $"{speed} m/s: the arm flew {outMax:0} degrees out from the body");
        Assert.True(swingMax - swingMin > 30f, $"{speed} m/s: the arm only swung through {swingMax - swingMin:0} degrees");
        Assert.True(elbowMax - elbowMin > 15f, $"{speed} m/s: the elbow only worked through {elbowMax - elbowMin:0} degrees");
    }

    [Fact]
    public void Without_clips_the_coded_pose_is_untouched()
    {
        try
        {
            AnimationClips.TestClips = new Dictionary<string, AnimClip>();
            var a = Posed(CharacterMotion.Stand, new Vector3(0, 0, 5.6f), Vector3.UnitZ);
            AnimationClips.TestClips = null;
            GameSettings.Clips = false;
            var b = Posed(CharacterMotion.Stand, new Vector3(0, 0, 5.6f), Vector3.UnitZ);
            Assert.Equal(0f, WorstGap(a.Pose, b.Pose));
        }
        finally { AnimationClips.TestClips = null; GameSettings.Clips = true; }
    }
}
