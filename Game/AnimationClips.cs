using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// One animation clip, baked to what the rig needs: for every frame, where the pelvis is (feet at the origin, facing +Z,
/// at rig Scale 1) and which way every bone points (its direction and side axis, as CharacterRig.Frame gives them).
/// Joints are rebuilt from these with the rig's own bone lengths, so blends never shorten a limb.
/// </summary>
public sealed class AnimClip
{
    public const int Bones = 13;   // RigBone
    public readonly string Name;
    public readonly int Frames;
    public readonly float FrameTime;
    readonly Vector3[] pelvis;      // [frame]
    readonly Vector3[] dir, side;   // [frame * Bones + bone]

    /// <summary>
    /// Per frame, how high each ankle is above its lowest in the clip (m at rig Scale 1); and when the right foot is
    /// most firmly down (0..1 through the clip). Playing a stride clip in time with the engine's own footfalls, the
    /// feet are placed by the engine and swing as high as the clip has them.
    /// </summary>
    public readonly float[] LiftR, LiftL;
    public readonly float RightDown;
    /// <summary>The pelvis's average height through the clip (m at rig Scale 1): its bounce is measured from this.</summary>
    public readonly float PelvisHeight;
    /// <summary>The speed (m/s at rig Scale 1) a stride clip was made at, from its folder's speeds.txt; 0 if not given.</summary>
    public float MadeSpeed { get; internal set; }

    public AnimClip(string name, float frameTime, Vector3[] pelvis, Vector3[] dir, Vector3[] side)
    {
        Name = name; FrameTime = frameTime; Frames = pelvis.Length;
        this.pelvis = pelvis; this.dir = dir; this.side = side;

        LiftR = new float[Frames]; LiftL = new float[Frames];
        var d = new Vector3[Bones]; var s = new Vector3[Bones];
        for (int f = 0; f < Frames; f++)
        {
            Array.Copy(dir, f * Bones, d, 0, Bones);
            Array.Copy(side, f * Bones, s, 0, Bones);
            var pose = AnimationClips.Build(pelvis[f], d, s, 1f);
            LiftR[f] = pose.AnkleR.Y; LiftL[f] = pose.AnkleL.Y;
        }
        PelvisHeight = pelvis.Average(p => p.Y);
        float lowR = LiftR.Min(), lowL = LiftL.Min();
        for (int f = 0; f < Frames; f++) { LiftR[f] -= lowR; LiftL[f] -= lowL; }
        // The middle of the right foot's time down (within 1.5 cm of its lowest), round the loop.
        float sx = 0f, sy = 0f;
        int loopFrames = Math.Max(1, Frames - 1);
        for (int f = 0; f < loopFrames; f++)
            if (LiftR[f] < 0.015f) { float a = MathF.Tau * f / loopFrames; sx += MathF.Cos(a); sy += MathF.Sin(a); }
        float at = MathF.Atan2(sy, sx) / MathF.Tau;
        RightDown = at - MathF.Floor(at);
    }

    /// <summary>How high an ankle is above the ground `u` (0..1, looping) of the way through the clip.</summary>
    public float Lift(bool right, float u)
    {
        float[] l = right ? LiftR : LiftL;
        if (Frames < 2) return l[0];
        float f = (u - MathF.Floor(u)) * (Frames - 1);
        int a = Math.Min((int)f, Frames - 2);
        return l[a] + (l[a + 1] - l[a]) * (f - a);
    }

    /// <summary>The pelvis's height on the last frame (a landing ends standing: its dip is measured from this).</summary>
    public float EndPelvisHeight => pelvis[Frames - 1].Y;

    /// <summary>Seconds from the first frame to the last.</summary>
    public float Length => (Frames - 1) * FrameTime;

    /// <summary>The pose `t` seconds in (looping round, or held on the last frame), feet at the origin facing +Z.</summary>
    public void Sample(float t, bool loop, Vector3[] d, Vector3[] s, out Vector3 p)
    {
        float len = Length;
        int a = 0; float u = 0f;
        if (Frames > 1 && len > 0f)
        {
            t = loop ? t - len * MathF.Floor(t / len) : Math.Clamp(t, 0f, len);
            float f = t / FrameTime;
            a = Math.Min((int)f, Frames - 2);
            u = Math.Clamp(f - a, 0f, 1f);
        }
        int b0 = a * Bones, b1 = Math.Min(a + 1, Frames - 1) * Bones;
        p = Vector3.Lerp(pelvis[a], pelvis[Math.Min(a + 1, Frames - 1)], u);
        for (int b = 0; b < Bones; b++)
        {
            d[b] = Vector3.Lerp(dir[b0 + b], dir[b1 + b], u);
            s[b] = Vector3.Lerp(side[b0 + b], side[b1 + b], u);
        }
    }
}

/// <summary>
/// Animation clips: .glb files in Content/Animations, made on the explorer's skeleton (same bone names). A file with
/// one animation is named after the file (run.glb is "run"); one with several uses each animation's own name.
/// The rig plays them where it has them (CharacterRig.ApplyClips) and poses by code where it doesn't:
///   idle, walk, run (on the ground: blended by speed; walk and run are one stride cycle, timed to the feet)
///   jump, fall (in the air)
/// Clips play in place: the hips' drift from the first frame to the last (root motion) is taken out.
/// Loading is CPU-only (no GPU), so every run mode sees the same clips and replays stay exact.
/// </summary>
public static class AnimationClips
{
    /// <summary>raylib samples glTF animations every 17 ms (GLTF_ANIMDELAY in rmodels.c).</summary>
    public const float FrameTime = 0.017f;

    static readonly Dictionary<string, Dictionary<string, AnimClip>> cache = new();
    static readonly Dictionary<string, AnimClip> none = new();

    /// <summary>The folder (under Content) clips come from now.</summary>
    public static string Folder => GameSettings.ClipDemo ? Path.Combine("Animations", "Demo") : "Animations";

    /// <summary>The clips in use, by name; empty when clips are off or there are none (then everything is posed by code).</summary>
    public static IReadOnlyDictionary<string, AnimClip> Current =>
        !GameSettings.Clips ? none : TestClips ?? (GameSettings.ClipSet == 1 && !GameSettings.ClipDemo ? Over(Folder, Path.Combine("Animations", "CMU")) : In(Folder));

    /// <summary>A folder's clips laid over another's by name (a clip set that has only some motions).</summary>
    static IReadOnlyDictionary<string, AnimClip> Over(string under, string over)
    {
        string key = under + "+" + over;
        if (cache.TryGetValue(key, out var clips)) return clips;
        clips = new(In(under));
        foreach (var (name, clip) in In(over)) clips[name] = clip;
        cache[key] = clips;
        return clips;
    }

    /// <summary>Unit tests: clips made in code instead of loaded.</summary>
    internal static IReadOnlyDictionary<string, AnimClip>? TestClips;

    /// <summary>The clips in a folder under Content (loaded the first time it's asked for).</summary>
    public static IReadOnlyDictionary<string, AnimClip> In(string folder)
    {
        if (cache.TryGetValue(folder, out var clips)) return clips;
        clips = new();
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", folder);
        if (Directory.Exists(dir))
        {
            string[] files = Directory.GetFiles(dir, "*.glb");
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length > 0)
            {
                using var timing = RelicEngine.Core.Profiler.Measure("load: animation clips");
                if (Reference() is Bind bind)
                    foreach (string file in files)
                        foreach (var clip in Load(file, bind)) clips[clip.Name] = clip;
            }
            // speeds.txt: "name m/s" lines, the speed each stride clip was made at (Art/mocap_clips.py writes it).
            string speeds = Path.Combine(dir, "speeds.txt");
            if (File.Exists(speeds))
                foreach (string line in File.ReadAllLines(speeds))
                {
                    string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length == 2 && !w[0].StartsWith('#') && clips.TryGetValue(w[0], out var c)
                        && float.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                        c.MadeSpeed = v;
                }
        }
        cache[folder] = clips;
        return clips;
    }

    /// <summary>The explorer's bind pose: what each clip's bone turns are measured from.</summary>
    internal sealed record Bind(Quaternion[] Rotation, Vector3[] Dir, Vector3[] Side, float Scale);

    static Bind? reference;

    /// <summary>
    /// From explorer.glb's own one-frame "Pose" animation (the rest pose, keyed by Art/build_explorer.py): the same
    /// transforms as its bind pose, read without loading the mesh onto the GPU.
    /// </summary>
    static unsafe Bind? Reference()
    {
        if (reference != null) return reference;
        string path = ModelLibrary.PathFor("explorer");
        if (!File.Exists(path)) return null;
        int count = 0;
        ModelAnimation* anims = LoadModelAnimations(path, ref count);
        if (anims == null) return null;
        try
        {
            if (count == 0 || anims[0].FrameCount == 0 || Indices(anims[0]) is not int[] index) return null;
            var bind = new Transform[AnimClip.Bones];
            for (int b = 0; b < AnimClip.Bones; b++) bind[b] = anims[0].FramePoses[0][index[b]];
            var rot = new Quaternion[AnimClip.Bones];
            var dir = new Vector3[AnimClip.Bones];
            var side = new Vector3[AnimClip.Bones];
            SkinnedBody.BindFrames(bind, rot, dir, side);
            return reference = new Bind(rot, dir, side, bind[(int)RigBone.Hips].Translation.Y / CharacterRig.HipY);
        }
        finally { UnloadModelAnimations(anims, count); }
    }

    /// <summary>RigBone -> the animation's bone index, by name; null if a bone is missing.</summary>
    static unsafe int[]? Indices(ModelAnimation a)
    {
        var index = new int[AnimClip.Bones];
        for (int b = 0; b < AnimClip.Bones; b++)
        {
            index[b] = -1;
            for (int i = 0; i < a.BoneCount; i++)
                if (new string(a.Bones[i].Name) == SkinnedBody.BoneNames[b]) index[b] = i;
            if (index[b] < 0) return null;
        }
        return index;
    }

    static unsafe List<AnimClip> Load(string path, Bind bind)
    {
        var list = new List<AnimClip>();
        int count = 0;
        ModelAnimation* anims = LoadModelAnimations(path, ref count);
        if (anims == null) return list;
        for (int i = 0; i < count; i++)
        {
            ModelAnimation a = anims[i];
            string name = count == 1 ? Path.GetFileNameWithoutExtension(path) : new string(a.Name);
            name = name[(name.LastIndexOf('|') + 1)..].Trim().ToLowerInvariant();   // Blender may write "rig|idle"
            if (a.FrameCount == 0 || Indices(a) is not int[] index) continue;
            var frames = new Transform[a.FrameCount][];
            for (int f = 0; f < frames.Length; f++)
            {
                frames[f] = new Transform[AnimClip.Bones];
                for (int b = 0; b < AnimClip.Bones; b++) frames[f][b] = a.FramePoses[f][index[b]];
            }
            list.Add(Bake(name, frames, bind));
        }
        UnloadModelAnimations(anims, count);
        return list;
    }

    /// <summary>
    /// Each frame's bone transforms (model space, [frame][RigBone]) to directions and side axes: the inverse of what
    /// SkinnedBody.Draw does to pose the model.
    /// </summary>
    internal static AnimClip Bake(string name, Transform[][] poses, Bind bind)
    {
        int frames = poses.Length;
        var pelvis = new Vector3[frames];
        var dir = new Vector3[frames * AnimClip.Bones];
        var side = new Vector3[frames * AnimClip.Bones];
        for (int f = 0; f < frames; f++)
        {
            Transform[] pose = poses[f];
            for (int b = 0; b < AnimClip.Bones; b++)
            {
                var delta = Quaternion.Normalize(pose[b].Rotation * Quaternion.Conjugate(bind.Rotation[b]));
                dir[f * AnimClip.Bones + b] = Vector3.Transform(bind.Dir[b], delta);
                side[f * AnimClip.Bones + b] = Vector3.Transform(bind.Side[b], delta);
            }
            pelvis[f] = pose[(int)RigBone.Hips].Translation / bind.Scale;
        }
        // In place: the hips' drift across the clip comes out (it would rubber-band at every loop), the sway stays.
        if (frames > 1)
        {
            Vector3 drift = pelvis[frames - 1] - pelvis[0];
            drift.Y = 0f;
            for (int f = 0; f < frames; f++) pelvis[f] -= drift * (f / (float)(frames - 1));
        }
        return new AnimClip(name, FrameTime, pelvis, dir, side);
    }

    /// <summary>
    /// The skeleton from bone frames (directions and side axes, as CharacterRig.Frame gives them) and the pelvis:
    /// joints placed with the rig's own bone lengths, as Ragdoll.Pose does. Directions needn't be unit length.
    /// </summary>
    public static RigPose Build(Vector3 pelvis, Vector3[] dir, Vector3[] side, float s)
    {
        Vector3 D(RigBone b) => Unit(dir[(int)b], Vector3.UnitY);
        Vector3 X(RigBone b)
        {
            Vector3 d = D(b), x = side[(int)b];
            return Unit(x - d * Vector3.Dot(x, d), Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ)));
        }
        Vector3 Bend(RigBone upper) => Vector3.Cross(D(upper), X(upper));

        var o = new RigPose { Pelvis = pelvis, HipsUp = D(RigBone.Hips) };
        Vector3 hipAxis = X(RigBone.Hips);
        o.HipR = pelvis + hipAxis * (CharacterRig.HipHalf * s);
        o.HipL = pelvis - hipAxis * (CharacterRig.HipHalf * s);
        Vector3 spine = D(RigBone.Spine);
        o.BodyUp = spine;
        o.BodyRight = X(RigBone.Spine);
        o.Chest = pelvis + spine * (CharacterRig.Spine * s);
        o.ShR = o.Chest + o.BodyRight * (CharacterRig.ShoulderHalf * s) - spine * (0.02f * s);
        o.ShL = o.Chest - o.BodyRight * (CharacterRig.ShoulderHalf * s) - spine * (0.02f * s);
        o.Neck = o.Chest + spine * (0.03f * s);
        o.Head = o.Neck + D(RigBone.Head) * ((CharacterRig.NeckLen + CharacterRig.HeadR) * s);
        o.HeadRight = X(RigBone.Head);

        o.ElR = o.ShR + D(RigBone.UpperArmR) * (CharacterRig.UpperArm * s);
        o.WrR = o.ElR + D(RigBone.ForearmR) * (CharacterRig.Forearm * s);
        o.BendHR = Bend(RigBone.UpperArmR);
        o.ElL = o.ShL + D(RigBone.UpperArmL) * (CharacterRig.UpperArm * s);
        o.WrL = o.ElL + D(RigBone.ForearmL) * (CharacterRig.Forearm * s);
        o.BendHL = Bend(RigBone.UpperArmL);

        o.KneeR = o.HipR + D(RigBone.ThighR) * (CharacterRig.Thigh * s);
        o.AnkleR = o.KneeR + D(RigBone.ShinR) * (CharacterRig.Shin * s);
        o.BendFR = Bend(RigBone.ThighR);
        o.FootDirR = D(RigBone.FootR);
        o.KneeL = o.HipL + D(RigBone.ThighL) * (CharacterRig.Thigh * s);
        o.AnkleL = o.KneeL + D(RigBone.ShinL) * (CharacterRig.Shin * s);
        o.BendFL = Bend(RigBone.ThighL);
        o.FootDirL = D(RigBone.FootL);
        return o;
    }

    /// <summary>
    /// --clips [folder]: every clip in a Content folder (default Animations): frames, length, which motion plays it,
    /// and where its hands, head and pelvis start (m from the feet: right, up, forward). Exit 1 if a file has no usable clip.
    /// </summary>
    public static int Report(string? folder)
    {
        folder ??= "Animations";
        string dir = Path.Combine(AppContext.BaseDirectory, "Content", folder);
        string[] files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.glb") : Array.Empty<string>();
        Console.WriteLine($"{files.Length} clip file(s) in Content/{folder}");
        if (files.Length == 0) return 0;
        if (Reference() is null) { Console.WriteLine("  can't read the explorer's skeleton (Content/Models/explorer.glb)"); return 1; }
        var clips = In(folder);
        var plays = new Dictionary<string, string>
        {
            ["idle"] = "standing", ["walk"] = "walking (one stride cycle)", ["run"] = "running (one stride cycle)",
            ["jump"] = "rising in the air", ["fall"] = "falling",
        };
        var d = new Vector3[AnimClip.Bones];
        var s = new Vector3[AnimClip.Bones];
        static string V(Vector3 v) => $"({-v.X:0.00}, {v.Y:0.00}, {v.Z:0.00})";   // model right is -X
        foreach (var clip in clips.Values.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {clip.Name}: {clip.Frames} frames, {clip.Length:0.000} s, "
                              + (plays.TryGetValue(clip.Name, out string? what) ? "plays " + what : "not played (no motion uses this name)"));
            foreach (float at in new[] { 0f, 0.25f })
            {
                clip.Sample(at * clip.Length, false, d, s, out Vector3 p);
                var pose = Build(p, d, s, 1f);
                // The head's turn: + is to the character's left (its HeadRight swung toward the front).
                float turn = MathF.Atan2(pose.HeadRight.Z, -pose.HeadRight.X) * 180f / MathF.PI;
                Console.WriteLine($"    {(at == 0f ? "start" : "1/4  ")}: pelvis {V(pose.Pelvis)}  head {V(pose.Head)} turned {turn:0} deg  "
                                  + $"right hand {V(pose.WrR)}  left hand {V(pose.WrL)}");
            }
        }
        int bad = 0;
        foreach (string file in files)
        {
            string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            if (clips.ContainsKey(name)) continue;
            int count = 0;
            unsafe
            {
                ModelAnimation* anims = LoadModelAnimations(file, ref count);
                bool ok = false;
                for (int i = 0; i < count; i++) ok |= anims[i].FrameCount > 0 && Indices(anims[i]) != null;
                if (anims != null) UnloadModelAnimations(anims, count);
                if (count == 1 || !ok) { Console.WriteLine($"  {Path.GetFileName(file)}: no usable clip ({count} animation(s); every one needs the explorer's 13 bones by name)"); bad++; }
            }
        }
        return bad > 0 ? 1 : 0;
    }

    static Vector3 Unit(Vector3 v, Vector3 fallback) => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : fallback;
}
