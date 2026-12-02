using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A character on a full skeleton (Quaternius' Rigify bones: three spine bones, neck, collarbones, hands, toes)
/// playing motion-capture clips as made, with no rig and no foot or arm corrections. GameSettings.FullSkeleton.
///   explorer_full.glb (Art/build_explorer_full.py): the player, on the ground and in the air (Draw).
///   crew_full.glb (Art/build_crew_full.py): every enemy, Quaternius' mannequin in crew colours (DrawClip).
/// When physics has the body (a ragdoll, a flinch, getting up) it follows the 13-bone CharacterRig instead
/// (DrawPosed): each rig bone turns its full-skeleton bone, the bones in between turn with their parent.
/// One model per file is shared; each character has its own FullBody (its clip times and cross-fade).
/// </summary>
public sealed unsafe class FullBody
{
    const float FrameTime = 0.017f;   // raylib samples a glTF clip every 17 ms
    const float Fade = 0.15f;         // seconds to cross-fade when the clip changes
    // The speed each stride clip was made at (m/s): how fast its planted toes slide back, measured in Blender.
    static readonly (string Name, float Made)[] PlayerGait = { ("idle", 0f), ("walk", 1.15f), ("jog", 6.12f), ("sprint", 7.05f) };
    // With a gun out: the crouched, rolling gun walk and run (Mesh2Motion's rifle clips) up to aiming pace, the jog past it.
    // (The plain walk played 2.3 times too fast at the 2.6 m/s aiming pace, under a still gun: a goofy shuffle.)
    static readonly (string Name, float Made)[] GunGait = { ("rifle_aim", 0f), ("gun_walk", 1.13f), ("gun_run", 3.04f), ("jog", 6.12f), ("sprint", 7.05f) };
    public static readonly (string Name, float Made)[] CrewGait = { ("rifle_idle", 0f), ("rifle_walk", 1.07f), ("rifle_run", 2.97f) };
    const float JumpPushOff = 5f / 24f;               // jump_start's feet leave the ground at its frame 5 (24 fps)
    const float LandWeight = 0.3f, LandTime = 0.5f;   // all of the landing clip is a deep squat: a little of it, briefly

    // ---------------------------------------------------------------- the shared model
    sealed class Model3
    {
        public Model Model;
        public ModelAnimation* Anims;
        public ModelAnimation Blended;     // one frame, pointing at Pose: what raylib skins the mesh to
        public Transform* Pose;
        public readonly Dictionary<string, int> Clips = new();
        public int Bones, Hips, HandR = -1, HandL = -1, ArmR = -1, ArmL = -1;
        public bool[] InArm = null!;   // an upper arm or below it (what aiming turns)
        public int Index1 = -1, Index2 = -1, Index3 = -1;   // the right index finger's joints (the trigger finger)
        public bool[] InIndex1 = null!, InIndex2 = null!;
        public int Spine1 = -1, Chest = -1, MiddleR = -1;
        public int[] FistR = Array.Empty<int>(), FistL = Array.Empty<int>();   // a hand and its four fingers' joints: a held grip's middle
        public bool[] Upper = null!, InChest = null!;   // the lower spine and up (an upper-body layer's); the chest and up (what aiming bends)
        public int[] Parent = null!, Order = null!, Driver = null!;   // Driver: the RigBone that turns it, or -1
        public Vector3[] BindPos = null!; public Quaternion[] BindRot = null!;
        public readonly Quaternion[] RigBindRot = new Quaternion[13];
        public readonly Vector3[] RigBindDir = new Vector3[13], RigBindSide = new Vector3[13];
        public Vector3[] SumT = null!; public Quaternion[] SumR = null!;
    }

    static readonly Dictionary<string, Model3?> loaded = new();
    static readonly string[] RigNames =   // RigBone order
    {
        "DEF-hips", "DEF-spine.001", "DEF-head", "DEF-upper_arm.R", "DEF-forearm.R", "DEF-upper_arm.L", "DEF-forearm.L",
        "DEF-thigh.R", "DEF-shin.R", "DEF-foot.R", "DEF-thigh.L", "DEF-shin.L", "DEF-foot.L",
    };

    static Model3? Load(string name)
    {
        if (loaded.TryGetValue(name, out var m)) return m;
        loaded[name] = null;
        string path = ModelLibrary.PathFor(name);
        if (!File.Exists(path)) return null;
        using var _ = RelicEngine.Core.Profiler.Measure("load: skinned bodies");
        var d = new Model3 { Model = LoadModel(path) };
        int count = 0;
        d.Anims = LoadModelAnimations(path, ref count);
        if (d.Model.MeshCount == 0 || d.Model.BoneCount == 0 || d.Anims == null || count == 0) return null;
        for (int i = 0; i < count; i++) d.Clips[new string(d.Anims[i].Name)] = i;

        int n = d.Bones = d.Model.BoneCount;
        d.Parent = new int[n]; d.Driver = new int[n]; d.BindPos = new Vector3[n]; d.BindRot = new Quaternion[n];
        d.SumT = new Vector3[n]; d.SumR = new Quaternion[n];
        var index = new Dictionary<string, int>();
        for (int i = 0; i < n; i++)
        {
            index[new string(d.Model.Bones[i].Name)] = i;
            d.Parent[i] = d.Model.Bones[i].Parent;
            d.BindPos[i] = d.Model.BindPose[i].Translation;
            d.BindRot[i] = d.Model.BindPose[i].Rotation;
            d.Driver[i] = -1;
        }
        var rigBind = new Transform[13];
        for (int b = 0; b < 13; b++)
        {
            if (!index.TryGetValue(RigNames[b], out int i)) return null;
            d.Driver[i] = b;
            rigBind[b] = d.Model.BindPose[i];
        }
        SkinnedBody.BindFrames(rigBind, d.RigBindRot, d.RigBindDir, d.RigBindSide);
        d.Hips = index["DEF-hips"];
        d.HandR = index.GetValueOrDefault("DEF-hand.R", -1);
        d.HandL = index.GetValueOrDefault("DEF-hand.L", -1);
        d.ArmR = index["DEF-upper_arm.R"]; d.ArmL = index["DEF-upper_arm.L"];
        d.InArm = new bool[n];
        for (int i = 0; i < n; i++) for (int p = i; p >= 0; p = d.Parent[p]) if (p == d.ArmR || p == d.ArmL) d.InArm[i] = true;
        d.MiddleR = index.GetValueOrDefault("DEF-f_middle.01.R", -1);
        d.Index1 = index.GetValueOrDefault("DEF-f_index.01.R", -1);
        d.Index2 = index.GetValueOrDefault("DEF-f_index.02.R", -1);
        d.Index3 = index.GetValueOrDefault("DEF-f_index.03.R", -1);
        d.InIndex1 = new bool[n]; d.InIndex2 = new bool[n];
        for (int i = 0; i < n; i++)
            for (int p = i; p >= 0; p = d.Parent[p]) { if (p == d.Index1) d.InIndex1[i] = true; if (p == d.Index2) d.InIndex2[i] = true; }
        d.FistR = index.Where(kv => kv.Key == "DEF-hand.R" || kv.Key.StartsWith("DEF-f_") && kv.Key.EndsWith(".R")).Select(kv => kv.Value).ToArray();
        d.FistL = index.Where(kv => kv.Key == "DEF-hand.L" || kv.Key.StartsWith("DEF-f_") && kv.Key.EndsWith(".L")).Select(kv => kv.Value).ToArray();
        d.Spine1 = index["DEF-spine.001"]; d.Chest = index.GetValueOrDefault("DEF-spine.003", d.Spine1);
        d.Upper = new bool[n]; d.InChest = new bool[n];
        for (int i = 0; i < n; i++)
            for (int p = i; p >= 0; p = d.Parent[p]) { if (p == d.Spine1) d.Upper[i] = true; if (p == d.Chest) d.InChest[i] = true; }
        // Parents before children, for posing from the rig.
        var depth = new int[n];
        for (int i = 0; i < n; i++) for (int p = d.Parent[i]; p >= 0; p = d.Parent[p]) depth[i]++;
        d.Order = Enumerable.Range(0, n).OrderBy(i => depth[i]).ToArray();

        d.Pose = (Transform*)NativeMemory.Alloc((nuint)(n * sizeof(Transform)));
        var frames = (Transform**)NativeMemory.Alloc((nuint)sizeof(Transform*));
        frames[0] = d.Pose;
        ModelAnimation one = d.Anims[0];
        // Raylib-cs makes these fields readonly; this copy is ours to point at our one frame.
        System.Runtime.CompilerServices.Unsafe.AsRef(in one.FrameCount) = 1;
        *(Transform***)((byte*)&one + Marshal.OffsetOf<ModelAnimation>(nameof(ModelAnimation.FramePoses))) = frames;
        d.Blended = one;
        SkinnedBody.PrepareMaterials(d.Model);
        return loaded[name] = d;
    }

    /// <summary>A body of its own on the shared model; null if the model is missing or unusable.</summary>
    public static FullBody? For(string name) => Load(name) is { } d ? new FullBody(d) : null;

    // ---------------------------------------------------------------- this character
    readonly Model3 d;
    readonly Vector3[] lastT, fromT;
    readonly Quaternion[] lastR, fromR;
    Vector3 lastFeet; float lastYaw;
    string mode = "";
    float fadeT = Fade, sumW;

    // What it's doing (also read by scenarios: player.full.clip, player.full.hipsY).
    float phase, idleT, loopT, airT, landT = -1f;
    bool wasGrounded = true, jumped;
    string clip = "";
    float hipsY;
    internal string Clip => clip;
    internal string Layer => layer;
    /// <summary>Where the hips were last drawn, in the world (scenarios: is the body where the character is?).</summary>
    internal Vector3 HipsWorld => lastFeet + Vector3.Transform(lastT[d.Hips], Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw));

    FullBody(Model3 d)
    {
        this.d = d;
        lastT = new Vector3[d.Bones]; fromT = new Vector3[d.Bones];
        lastR = new Quaternion[d.Bones]; fromR = new Quaternion[d.Bones];
    }

    float Length(int a) => (d.Anims[a].FrameCount - 1) * FrameTime;

    /// <summary>Start this frame's pose; a new mode cross-fades from the last pose drawn.</summary>
    void Begin(string newMode)
    {
        if (newMode != mode)
        {
            if (mode != "") { Array.Copy(lastT, fromT, lastT.Length); Array.Copy(lastR, fromR, lastR.Length); fadeT = 0f; }
            mode = newMode;
        }
        Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
    }

    /// <summary>Add clip `name` at time t (seconds) with weight w to the blend.</summary>
    void Add(string name, float t, bool loop, float w)
    {
        if (w <= 0f || !d.Clips.TryGetValue(name, out int a)) return;
        ModelAnimation an = d.Anims[a];
        float len = Length(a);
        t = loop ? (t % len + len) % len : Math.Clamp(t, 0f, len);
        float f = t / FrameTime;
        int i0 = Math.Min((int)f, an.FrameCount - 1), i1 = Math.Min(i0 + 1, an.FrameCount - 1);
        float k = f - i0;
        Transform* p0 = an.FramePoses[i0], p1 = an.FramePoses[i1];
        for (int b = 0; b < d.Bones; b++)
        {
            Quaternion q = Quaternion.Slerp(p0[b].Rotation, p1[b].Rotation, k);
            if (Quaternion.Dot(d.SumR[b], q) < 0f) q = -q;   // the same way round as the rest of the blend
            d.SumR[b] += q * w;
            d.SumT[b] += Vector3.Lerp(p0[b].Translation, p1[b].Translation, k) * w;
        }
        sumW += w;
    }

    /// <summary>Stand, walk and run clips blended by speed, the strides kept in step on one shared cycle.</summary>
    void Gait((string Name, float Made)[] gait, float speed, float dt)
    {
        var w = new float[gait.Length];
        int hi = 1;
        while (hi < gait.Length - 1 && speed > gait[hi].Made) hi++;
        float u = Math.Clamp((speed - gait[hi - 1].Made) / (gait[hi].Made - gait[hi - 1].Made), 0f, 1f);
        w[hi - 1] = 1f - u; w[hi] = u;
        float stride = 0f;
        for (int i = 1; i < gait.Length; i++)
            if (d.Clips.TryGetValue(gait[i].Name, out int a)) stride += w[i] * gait[i].Made * Length(a);
        if (stride > 1e-3f) phase = (phase + dt * speed / stride) % 1f;
        idleT += dt;
        Add(gait[0].Name, idleT, true, w[0]);
        for (int i = 1; i < gait.Length; i++)
            if (d.Clips.TryGetValue(gait[i].Name, out int a)) Add(gait[i].Name, phase * Length(a), true, w[i]);
        clip = gait[w[hi] >= 0.5f ? hi : hi - 1].Name;
    }

    /// <summary>The blend becomes the pose (cross-faded from the last one if the clip just changed); draw it.</summary>
    void Finish(Vector3 feet, float yaw, Color tint, float rim, float dt)
    {
        Blend(dt);
        Render(feet, yaw, tint, rim);
    }

    void Blend(float dt)
    {
        fadeT += dt;
        float into = Math.Clamp(fadeT / Fade, 0f, 1f);
        for (int b = 0; b < d.Bones; b++)
        {
            Vector3 t = sumW > 0f ? d.SumT[b] / sumW : d.BindPos[b];
            Quaternion r = sumW > 0f ? Quaternion.Normalize(d.SumR[b]) : d.BindRot[b];
            if (into < 1f) { t = Vector3.Lerp(fromT[b], t, into); r = Quaternion.Slerp(fromR[b], r, into); }
            lastT[b] = t; lastR[b] = r;
        }
    }

    void Render(Vector3 feet, float yaw, Color tint, float rim)
    {
        for (int b = 0; b < d.Bones; b++) d.Pose[b] = new Transform { Translation = lastT[b], Rotation = lastR[b], Scale = Vector3.One };
        hipsY = lastT[d.Hips].Y;
        lastFeet = feet; lastYaw = yaw;
        UpdateModelAnimation(d.Model, d.Blended, 0);
        Rlgl.DisableBackfaceCulling();
        ModelShading.SetSurface(Surface.None);
        ModelShading.SetRim(rim);
        DrawModelEx(d.Model, feet, Vector3.UnitY, yaw * (180f / MathF.PI), Vector3.One, tint);
        ModelShading.SetRim(0f);
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>The player, on the ground and in the air. With a hold clip ("pistol_aim", "rifle_aim") and aim (a world
    /// direction): the gun out, the upper body in that clip over whatever the legs do, bent to point the gun along aim.</summary>
    public void Draw(Vector3 feet, float yaw, Vector3 velocity, bool grounded, float dt, Vector3? aim = null, string hold = "pistol_aim")
    {
        if (grounded != wasGrounded)
        {
            // A jump starts from its push-off (the game's jump has no wind-up), stepping off an edge goes straight
            // to the air loop, and touching down adds a touch of the landing.
            jumped = !grounded && velocity.Y > 1f;
            airT = jumped ? JumpPushOff : 0f;
            landT = grounded ? 0f : -1f;
            wasGrounded = grounded;
        }
        Begin((grounded ? "ground" : "air") + (aim != null ? "+" + hold : ""));
        if (!grounded)
        {
            airT += dt;
            float startLen = d.Clips.TryGetValue("jump_start", out int s) ? Length(s) : 0f;
            if (jumped && airT < startLen) { Add("jump_start", airT, false, 1f); clip = "jump_start"; }
            else { Add("jump", jumped ? airT - startLen : airT, true, 1f); clip = "jump"; }
        }
        else
        {
            Gait(aim != null && d.Clips.ContainsKey("gun_walk") ? GunGait : PlayerGait, new Vector2(velocity.X, velocity.Z).Length(), dt);
            if (landT >= 0f && landT < LandTime)
            {
                landT += dt;
                float share = LandWeight * (1f - landT / LandTime);
                Add("land", landT, false, sumW * share / (1f - share));
            }
        }
        Blend(dt);
        layer = "";
        if (aim is { } a && d.Clips.ContainsKey(hold))
        {
            // The stance clip's upper body, as recorded against the character's facing, set on the legs' lower spine.
            var (baseT, baseR) = (lastT[d.Spine1], lastR[d.Spine1]);
            Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
            holdT += dt;
            Add(hold, holdT, true, 1f);
            Vector3 shift = baseT - d.SumT[d.Spine1] / sumW;
            for (int b = 0; b < d.Bones; b++)
                if (d.Upper[b]) { lastT[b] = d.SumT[b] / sumW + shift; lastR[b] = Quaternion.Normalize(d.SumR[b]); }
            // Bend at the chest until the line from the chest to the right hand points along aim (up, down, a little aside).
            Vector3 want = Vector3.Normalize(Vector3.Transform(a, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)));
            // Turn so the gun points along aim: a pistol lies along the right hand, a rifle along the line from the right
            // fist to the left; no fingers: the chest-to-hand line.
            Vector3 pivot = lastT[d.Chest];
            Vector3 has = hold == "rifle_aim" && d.FistL.Length > 0 ? Mean(d.FistL) - Mean(d.FistR)
                        : d.MiddleR >= 0 ? lastT[d.MiddleR] - lastT[d.HandR] : lastT[d.HandR] - pivot;
            Quaternion q = FromTo(Vector3.Normalize(has), want);
            float bend = 2f * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0f, 1f)), most = 45f * MathF.PI / 180f;
            if (bend > most) q = Quaternion.Slerp(Quaternion.Identity, q, most / bend);   // past that the feet turn, not the spine
            // The chest takes some of it, the arms the rest at the shoulders: all in the chest, aiming 20 degrees down
            // folded him over with his head in his chest.
            Quaternion qc = Quaternion.Slerp(Quaternion.Identity, q, 0.4f);
            for (int b = 0; b < d.Bones; b++)
                if (d.InChest[b]) { lastT[b] = pivot + Vector3.Transform(lastT[b] - pivot, qc); lastR[b] = Quaternion.Normalize(qc * lastR[b]); }
            Vector3 shoulders = (lastT[d.ArmR] + lastT[d.ArmL]) * 0.5f;
            Quaternion qa = q * Quaternion.Inverse(qc);
            for (int b = 0; b < d.Bones; b++)
                if (d.InArm[b]) { lastT[b] = shoulders + Vector3.Transform(lastT[b] - shoulders, qa); lastR[b] = Quaternion.Normalize(qa * lastR[b]); }
            // The cross-fade into the stance (Begin) starts from the pose last drawn (Blend already faded the legs).
            float into = Math.Clamp(fadeT / Fade, 0f, 1f);
            if (into < 1f)
                for (int b = 0; b < d.Bones; b++) if (d.Upper[b]) { lastT[b] = Vector3.Lerp(fromT[b], lastT[b], into); lastR[b] = Quaternion.Slerp(fromR[b], lastR[b], into); }
            layer = hold;
            Grip(hold == "rifle_aim");
        }
        else heldModel = null;
        Render(feet, yaw, Color.White, GameSettings.CharacterRim);
    }

    string layer = "";   // scenarios: player.full.layer ("pistol_aim" / "rifle_aim" with a gun out)
    (Vector3 Back, Vector3 Aim)? heldModel;
    float triggerReach;   // scenarios: player.full.triggerReach, how far the index fingertip ended from the trigger (m)

    /// <summary>The gun held, in the world, as last drawn: its back end and the way it points (GunModels' placing).</summary>
    public (Vector3 Back, Vector3 Aim)? HeldGun
    {
        get
        {
            if (heldModel is not { } g) return null;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
            return (lastFeet + Vector3.Transform(g.Back, turn), Vector3.Transform(g.Aim, turn));
        }
    }

    /// <summary>The gun in the fists (a pistol's grip in the right, along the hand; a rifle's pistol grip in the right
    /// and its handguard in the left), then the index finger through the trigger guard onto the trigger.</summary>
    void Grip(bool rifle)
    {
        if (d.FistR.Length == 0 || d.MiddleR < 0) { heldModel = null; return; }
        Vector3 rFist = Mean(d.FistR), lFist = d.FistL.Length > 0 ? Mean(d.FistL) : rFist;
        Vector3 along = rifle && lFist != rFist ? Vector3.Normalize(lFist - rFist) : Vector3.Normalize(lastT[d.MiddleR] - lastT[d.HandR]);
        Vector3 right = Vector3.Normalize(Vector3.Cross(along, Vector3.UnitY));
        Vector3 back = rFist - (rifle ? GunModels.RifleHands(Vector3.Zero, along).Right : GunModels.PistolHands(Vector3.Zero, along, right).Right);
        heldModel = (back, along);
        if (d.Index1 < 0 || d.Index2 < 0 || d.Index3 < 0) return;

        // Two-joint reach: the knuckle and the middle joint bend so the fingertip lands on the trigger's face, the
        // middle joint kept forward (toward the muzzle) the way a finger curls round a trigger.
        Vector3 target = GunModels.Trigger(back, along, rifle);
        Vector3 a = lastT[d.Index1], b = lastT[d.Index2], c = lastT[d.Index3];
        Vector3 tip = c + (c - b) * 0.9f;
        float l1 = Vector3.Distance(a, b), l2 = Vector3.Distance(b, tip);
        Vector3 to = target - a;
        float dist = Math.Clamp(to.Length(), MathF.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);
        Vector3 u = Vector3.Normalize(to);
        Vector3 pole = along - u * Vector3.Dot(along, u);
        pole = pole.LengthSquared() > 1e-8f ? Vector3.Normalize(pole) : -Vector3.UnitY;
        float cosA = Math.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
        Vector3 b2 = a + u * (l1 * cosA) + pole * (l1 * MathF.Sqrt(1f - cosA * cosA)), tip2 = a + u * dist;
        Quaternion q1 = FromTo(Vector3.Normalize(b - a), Vector3.Normalize(b2 - a));
        for (int i = 0; i < d.Bones; i++)
            if (d.InIndex1[i]) { lastT[i] = a + Vector3.Transform(lastT[i] - a, q1); lastR[i] = Quaternion.Normalize(q1 * lastR[i]); }
        Vector3 tipNow = a + Vector3.Transform(tip - a, q1);
        Quaternion q2 = FromTo(Vector3.Normalize(tipNow - b2), Vector3.Normalize(tip2 - b2));
        for (int i = 0; i < d.Bones; i++)
            if (d.InIndex2[i]) { lastT[i] = b2 + Vector3.Transform(lastT[i] - b2, q2); lastR[i] = Quaternion.Normalize(q2 * lastR[i]); }
        triggerReach = Vector3.Distance(b2 + Vector3.Transform(tipNow - b2, q2), target);
    }
    float holdT;

    Vector3 Mean(int[] bones)
    {
        Vector3 m = Vector3.Zero;
        foreach (int b in bones) m += lastT[b];
        return m / bones.Length;
    }

    /// <summary>One looping clip, or (loop null) the gait blended by speed. With aim (a world direction) and a weight,
    /// the arms turn about the shoulders until the line from the right hand to the left points that way: the clip
    /// carries its rifle low, the game raises it at the player for each shot.</summary>
    public void DrawClip(Vector3 feet, float yaw, string? loop, (string Name, float Made)[] gait, float speed, float dt,
                         Color tint, float rim, Vector3 aim = default, float aimWeight = 0f)
    {
        Begin(loop ?? "gait");
        if (loop != null) { loopT += dt; Add(loop, loopT, true, 1f); clip = loop; }
        else Gait(gait, speed, dt);
        Blend(dt);
        if (aimWeight > 0f && d.HandR >= 0 && d.HandL >= 0 && d.ArmR >= 0 && d.ArmL >= 0)
        {
            Vector3 want = Vector3.Normalize(Vector3.Transform(aim, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)));
            Vector3 has = Vector3.Normalize(lastT[d.HandL] - lastT[d.HandR]);
            Quaternion q = Quaternion.Slerp(Quaternion.Identity, FromTo(has, want), Math.Clamp(aimWeight, 0f, 1f));
            Vector3 pivot = (lastT[d.ArmR] + lastT[d.ArmL]) * 0.5f;
            for (int b = 0; b < d.Bones; b++)
                if (d.InArm[b]) { lastT[b] = pivot + Vector3.Transform(lastT[b] - pivot, q); lastR[b] = Quaternion.Normalize(q * lastR[b]); }
        }
        Render(feet, yaw, tint, rim);
    }

    static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        float c = Vector3.Dot(a, b);
        if (c < -0.9999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1f + c));
    }

    /// <summary>Follow the 13-bone rig (a ragdoll, a flinch, getting up), drawn at feet facing yaw.</summary>
    public void DrawPosed(CharacterRig rig, Vector3 feet, float yaw, Color tint, float rim, float dt)
    {
        Begin("posed");
        var toModel = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);
        var delta = new Quaternion[d.Bones];
        // The rig's pelvis is its standing HipY up; this skeleton's hips stand at their own height.
        float hipsDrop = d.BindPos[d.Hips].Y - CharacterRig.HipY * rig.Scale;
        foreach (int b in d.Order)
        {
            int p = d.Parent[b];
            Quaternion pd = p >= 0 ? delta[p] : Quaternion.Identity;
            int r = d.Driver[b];
            if (r >= 0)
            {
                BoneFrame f = rig.Frame((RigBone)r);
                Vector3 dir = Vector3.Transform(f.Dir, toModel), side = Vector3.Transform(f.Side, toModel);
                delta[b] = SkinnedBody.FrameToFrame(d.RigBindDir[r], d.RigBindSide[r], dir, side);
            }
            else delta[b] = pd;
            lastR[b] = Quaternion.Normalize(delta[b] * d.BindRot[b]);
            if (b == d.Hips)
            {
                BoneFrame h = rig.Frame(RigBone.Hips);
                lastT[b] = Vector3.Transform(h.Head - feet, toModel) + Vector3.Normalize(Vector3.Transform(h.Dir, toModel)) * hipsDrop;
            }
            else lastT[b] = p >= 0 ? lastT[p] + Vector3.Transform(d.BindPos[b] - d.BindPos[p], pd) : d.BindPos[b];
        }
        fadeT += dt;
        float into = Math.Clamp(fadeT / Fade, 0f, 1f);
        if (into < 1f)
            for (int b = 0; b < d.Bones; b++) { lastT[b] = Vector3.Lerp(fromT[b], lastT[b], into); lastR[b] = Quaternion.Slerp(fromR[b], lastR[b], into); }
        clip = "posed";
        Render(feet, yaw, tint, rim);
    }

    /// <summary>The middle of each fist in the world, as last drawn: a rifle's grip in the right, its fore-end in the left.</summary>
    public (Vector3 Right, Vector3 Left)? Fists()
    {
        if (d.FistR.Length == 0 || d.FistL.Length == 0) return null;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
        return (lastFeet + Vector3.Transform(Mean(d.FistR), turn), lastFeet + Vector3.Transform(Mean(d.FistL), turn));
    }
}
