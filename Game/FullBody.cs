using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A character on a full skeleton (Quaternius' Rigify bones: three spine bones, neck, collarbones, hands, toes)
/// playing motion-capture clips as made, with no rig and no foot or arm corrections. GameSettings.FullSkeleton.
///   explorer_full.glb and wade_full.glb (Art/build_roblox_body.py -- explorer|wade): the player, on the ground and
///   in the air (Draw), and Wade (DrawClip). Art/build_explorer_full.py now writes the old explorer_fab_full.glb.
///   crew_full.glb (Art/build_crew_full.py): every enemy, Quaternius' mannequin in crew colours (DrawClip).
/// When physics has the body (a ragdoll, a flinch, getting up) it follows the 13-bone CharacterRig instead
/// (DrawPosed): each rig bone turns its full-skeleton bone, the bones in between turn with their parent.
/// One model per file is shared; each character has its own FullBody (its clip times and cross-fade).
/// </summary>
public sealed unsafe class FullBody
{
    const float FrameTime = 0.017f;   // raylib samples a glTF clip every 17 ms
    const float Fade = 0.15f;         // seconds to cross-fade when the clip changes
    // The speed each stride clip takes over at (m/s): about how fast its planted toes slide back, as measured in Blender.
    // These only choose which clips show at a speed; the cycle's pace uses the speeds measured as the game plays them
    // (MadeSpeed: walk 1.05, jog 5.90, sprint 8.79), so planted feet stay put.
    public static readonly (string Name, float Made)[] PlayerGait = { ("idle", 0f), ("walk", 1.05f), ("jog", 5.75f), ("sprint", 7.05f) };
    // With a gun out: the rifle stance's legs standing, then the upright walk, jog and sprint as made, under the hold.
    // Aiming walks at the walk's own pace (GameSettings.AimMoveSpeed 1.15), like a person: at 2.6 m/s (past the ~2 m/s
    // walk-to-run switch) only run clips fit, and Mesh2Motion's crouched gun_walk/gun_run there looked high-kneed and
    // squatting; the plain walk played 2.3 times too fast there was a goofy shuffle. (reports/Game animation production craft.md)
    static readonly (string Name, float Made)[] GunGait = { ("rifle_aim", 0f), ("walk", 1.05f), ("jog", 5.75f), ("sprint", 7.05f) };
    // Ctrl's crouch: Quaternius' crouch idle and walk (made at 0.73 m/s, Art/mocap/CATALOG.md); a gun's stance lies over them.
    static readonly (string Name, float Made)[] CrouchGait = { ("crouch_idle", 0f), ("crouch_walk", 0.73f) };
    // Side-steps (Mesh2Motion's, CC0: Art/build_roblox_body.py names each by the way its body goes), for the slide along
    // cover; their speeds as made, measured from how fast their planted toes slide in the build.
    // A side-step is no steady walk: its body lurches and pauses within each step (the planted toe slides 1.4 m/s, then
    // stands), so moved at a steady speed its planted foot slid 0.3-0.7 m/s at any pace. The slide along cover goes by
    // the clip instead (root motion): SideStepSpeed is how fast its planted toe slides at that moment of the clip.
    public const float StrafeMade = 0.787f;   // their mean speed (the build measures it; the left step is the right one mirrored)
    readonly Dictionary<string, float[]> stepSpeeds = new();

    /// <summary>How fast a side-step clip's body travels at time t (s) into it, as made: the speed its planted (lower)
    /// toe slides over the ground there, the clip playing on the spot (m/s); -1 without the clip.</summary>
    public float SideStepSpeed(bool left, float t) => ClipPace(left ? "strafe_left" : "strafe_right", t);

    /// <summary>How fast a stepping clip's body travels at time t (s) into it, as made (see SideStepSpeed).</summary>
    float ClipPace(string name, float t)
    {
        if (!d.Clips.TryGetValue(name, out int a) || d.Toes.Length == 0) return -1f;
        if (!stepSpeeds.TryGetValue(name, out var curve))
        {
            ModelAnimation an = d.Anims[a];
            int n = an.FrameCount - 1;   // the last frame is the first again (a loop)
            curve = new float[Math.Max(n, 1)];
            Vector2 Step(int i, int toe) { Vector3 m = an.FramePoses[i + 1][toe].Translation - an.FramePoses[i][toe].Translation; return new Vector2(m.X, m.Z); }
            // The way the body goes: against the lower toe's slide over the whole loop.
            Vector2 way = Vector2.Zero;
            for (int i = 0; i < n; i++) way -= Step(i, d.Toes.MinBy(k => an.FramePoses[i][k].Translation.Y));
            way = way.LengthSquared() > 1e-10f ? Vector2.Normalize(way) : Vector2.UnitX;
            float floor = float.MaxValue;
            for (int i = 0; i < n; i++) foreach (int k in d.Toes) floor = MathF.Min(floor, an.FramePoses[i][k].Translation.Y);
            for (int i = 0; i < n; i++)
            {
                // The planted foot: near the ground, sliding back against the way the body goes (a shuffling side-step's
                // swinging toe skims the floor, sometimes lower than the planted one); its slide back is the body's speed.
                float best = 0f;
                foreach (int k in d.Toes)
                    if (an.FramePoses[i][k].Translation.Y < floor + 0.05f) best = MathF.Max(best, -Vector2.Dot(Step(i, k), way));
                curve[i] = best / FrameTime;
            }
            stepSpeeds[name] = curve;
        }
        int f = (int)(t / FrameTime) % curve.Length;
        return curve[f < 0 ? f + curve.Length : f];
    }

    /// <summary>How fast a stepping clip carries the body at time t (s) into it, as made (m/s): a side-step by its moment
    /// (SideStepSpeed), a walk at its planted toes' steady pace; walk_back, until the model has it, is the walk played
    /// backwards (StepClip). -1 without the clip.</summary>
    public float StepPace(string clip, float t)
    {
        // (a side-step and the back-up lurch within each step: by the pace at that moment; the walk is steady)
        if (clip is "strafe_left" or "strafe_right" || clip == "walk_back" && d.Clips.ContainsKey(clip)) return ClipPace(clip, t);
        return d.Clips.TryGetValue(StepClip(clip).Name, out int a) && d.Made[a] > 0f ? d.Made[a] : -1f;
    }

    /// <summary>A stepping clip's speed as made (its planted toes' median pace), -1 without it.</summary>
    public float StepMade(string clip) => d.Clips.TryGetValue(StepClip(clip).Name, out int a) && d.Made[a] > 0f ? d.Made[a] : -1f;

    /// <summary>A stepping clip's cycle (s).</summary>
    public float StepLength(string clip) => d.Clips.TryGetValue(StepClip(clip).Name, out int a) ? Length(a) : 1f;

    /// <summary>Where a stepping clip is (s, as made) at a share of a cycle shared with others, lined up on the left foot
    /// coming down in each, so blended clips' steps fall together.</summary>
    public float StepTime(string clip, float phase) =>
        d.Clips.TryGetValue(StepClip(clip).Name, out int a) ? ((phase + d.Down[a]) % 1f + 1f) % 1f * Length(a) : 0f;

    /// <summary>The clip a step plays and which way in time: walk_back on a model without it is the walk backwards.</summary>
    (string Name, float Way) StepClip(string clip) => clip == "walk_back" && !d.Clips.ContainsKey(clip) ? ("walk", -1f) : (clip, 1f);
    public static readonly (string Name, float Made)[] CrewGait = { ("rifle_idle", 0f), ("rifle_walk", 1.07f), ("rifle_run", 2.97f) };
    const float JumpPushOff = 5f / 24f;               // jump_start's feet leave the ground at its frame 5 (24 fps)
    const float LandWeight = 0.3f, LandTime = 0.5f;   // all of the landing clip is a deep squat: a little of it, briefly
    const float LandRunWeight = 0.12f, LandRunTime = 0.25f;   // ...landing on the run, less again: he runs on out of it
    const float LeapPace = 3.5f;                      // m/s in the air: a jump faster than this is the running leap (run_jump)
    const float LeapTail = 2.5f / 24f;                // run_jump's poses after its touchdown
    const float ReachTime = 0.2f;                     // a jump on the spot or a drop: the legs reach for the ground this long before it
    const float StrideTime = 0.1f;                    // the leap eases into the run's foot coming down this long before it does
    const float FarFall = 0.8f;                       // still this long to fall: the falling loop, not a leap held stretched

    // ---------------------------------------------------------------- the shared model
    sealed class Model3
    {
        public Model Model;
        public float[] PartKind = Array.Empty<float>();   // per raylib material, ModelShading.SetPerson's kind: 1 skin, 2 cloth, 3 leather, 4 hair, 5 eye
        public Vector2[] EyeSpan = Array.Empty<Vector2>();   // per mesh, an eye's bottom and top height in the bind pose (its uvs' v)
        public int SkinMat = -1;
        public uint[] Normal = Array.Empty<uint>();   // per material, its own normal map's texture id (0: none): the face's skin
        public bool[] Tinted = Array.Empty<bool>();   // per material, takes the draw's tint (a crew member's outfit): the shirt; on a body with no skin, all
        public ModelAnimation* Anims;
        public ModelAnimation Blended;     // one frame, pointing at Pose: what raylib skins the mesh to
        public Transform* Pose;
        public Transform[]? SkinnedPose;   // the pose the mesh was last skinned to (null: unknown), so the same pose isn't skinned twice
        public readonly Dictionary<string, int> Clips = new();
        public int Bones, Hips, HandR = -1, HandL = -1, ArmR = -1, ArmL = -1;
        public bool[] InArm = null!;   // an upper arm or below it (what aiming turns)
        public int Index1 = -1, Index2 = -1, Index3 = -1;   // the right index finger's joints (the trigger finger)
        public string[] Names = null!;
        public (int Forearm, int Hand)[] ForearmHand = Array.Empty<(int, int)>();
        public int[][] Below = null!;   // each bone and every bone below it
        public (int Index1, int Middle1, int Pinky1)[] Knuckles = new (int, int, int)[2];   // [0] left, [1] right
        public float[] Limit = null!;   // how far each joint may turn from its rest pose (degrees; see JointLimit)
        public bool[] InIndex1 = null!, InIndex2 = null!;
        public int Spine1 = -1, Spine2 = -1, Chest = -1, Neck = -1, Head = -1, MiddleR = -1;
        // The guns' places in the hands, fitted for the Roblox game (Art/build_roblox_body.py): a bone under the hand
        // whose frame is the gun's own (GunModels' gun space). -1 on a model without them (the crew).
        public int GunR = -1, GunL = -1, GunP = -1;   // the AK in the right hand, the AK in the left, the CZ in the right
        public readonly (Vector3 T, Quaternion Q)[] GunInHand = new (Vector3, Quaternion)[3];   // each against its hand, at rest
        public int[] Toes = Array.Empty<int>();
        public float[] Mid = Array.Empty<float>();   // each clip's left mid-stance, as a share of the clip (see MidStance)
        public float[] Made = Array.Empty<float>();  // each clip's planted-toe speed as the game plays it (see MadeSpeed)
        public float[][] Pace = Array.Empty<float[]>();  // each clip's planted-toe speed frame by frame, as a share of Made (see PaceOf)
        public float[] Down = Array.Empty<float>();  // each clip's left foot coming down, as a share of the clip (see FootDown)
        public readonly Dictionary<string, float> Starts = new();   // StartPhase, per standing clip, walk and side
        public int[] Mirror = null!;   // each bone's twin on the other side (itself on the middle line)
        public Vector3[] TmpT = null!; public Quaternion[] TmpR = null!;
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

    /// <summary>A material's part of a person, by its name in the .glb (the bodies' materials are plain colours).</summary>
    static float PartKindOf(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("skin")) return 1f;
        if (n.Contains("eye") && !n.Contains("brow")) return 5f;   // the eyes (Explorer_EyeL/R): lids drawn over them (ModelShading.SetEyeLid)
        if (n.Contains("hair") || n.Contains("brow") || n.Contains("beard")) return 4f;
        if (n.Contains("boot") || n.Contains("shoe") || n.Contains("belt") || n.Contains("glove")) return 3f;
        if (n.Contains("jean") || n.Contains("denim")) return 2.25f;   // denim: the twill in place of the cotton weave (ModelShading.applyCloth)
        if (n.Contains("shirt") || n.Contains("jacket") || n.Contains("pant") || n.Contains("trouser")
            || n.Contains("hat") || n.Contains("main")) return 2f;   // (crew_full is one material, M_Main: overalls)
        return 0f;
    }

    /// <summary>
    /// The bodies have no texture, so no use for uvs: lay some over them for the cloth weave (ModelShading.applyCloth),
    /// from the bind pose, in meters, each face projected along its normal's main axis. Untextured meshes only.
    /// </summary>
    static void ClothUvs(Model3 d)
    {
        Model model = d.Model;
        d.EyeSpan = new Vector2[model.MeshCount];
        uint white = Rlgl.GetTextureIdDefault();
        for (int i = 0; i < model.MeshCount; i++)
        {
            Mesh* m = &model.Meshes[i];
            if (m->Vertices == null || m->Normals == null || m->VaoId == 0) continue;
            if (model.Materials[model.MeshMaterial[i]].Maps[(int)MaterialMapIndex.Albedo].Texture.Id != white) continue;
            int vc = m->VertexCount;
            bool had = m->TexCoords != null;
            if (!had) m->TexCoords = (float*)MemAlloc((uint)(vc * 2 * sizeof(float)));
            for (int v = 0; v < vc; v++)
            {
                float x = m->Vertices[v * 3], y = m->Vertices[v * 3 + 1], z = m->Vertices[v * 3 + 2];
                float ax = MathF.Abs(m->Normals[v * 3]), ay = MathF.Abs(m->Normals[v * 3 + 1]), az = MathF.Abs(m->Normals[v * 3 + 2]);
                bool eye = d.PartKind[model.MeshMaterial[i]] == 5f;   // an eye: v is its height, whichever way it faces (the lid)
                (float u, float w) = eye ? (x, y) : ax >= ay && ax >= az ? (z, y) : ay >= az ? (x, z) : (x, y);
                if (eye) d.EyeSpan[i] = v == 0 ? new Vector2(y, y) : new Vector2(MathF.Min(d.EyeSpan[i].X, y), MathF.Max(d.EyeSpan[i].Y, y));
                m->TexCoords[v * 2] = u; m->TexCoords[v * 2 + 1] = w;
            }
            int size = vc * 2 * sizeof(float);
            if (had && m->VboId[1] != 0) Rlgl.UpdateVertexBuffer(m->VboId[1], m->TexCoords, size, 0);
            else
            {
                Rlgl.EnableVertexArray(m->VaoId);
                m->VboId[1] = Rlgl.LoadVertexBuffer(m->TexCoords, size, false);
                Rlgl.SetVertexAttribute(1, 2, 0x1406, false, 0, 0);   // location 1: raylib's vertexTexCoord; GL_FLOAT
                Rlgl.EnableVertexAttribute(1);
                Rlgl.DisableVertexArray();
            }
        }
    }

    /// <summary>DrawModelEx, one mesh at a time, telling the shader which part of the person each is (skin, cloth...).</summary>
    void DrawParts(Vector3 at, float yaw, Color tint)
    {
        Model model = d.Model;
        bool face = ModelShading.FaceOn;
        float lid = lidNow = EyesShut ? 1f : Blink(RelicEngine.Core.Clock.Now);
        Matrix4x4 place = Raymath.MatrixMultiply(Raymath.MatrixRotate(Vector3.UnitY, yaw), Raymath.MatrixTranslate(at.X, at.Y, at.Z));
        Matrix4x4 transform = Raymath.MatrixMultiply(model.Transform, place);
        // Everything, hair, brows and lashes cut out at half their alpha; then again the hair parts' fainter pixels only,
        // blended over what's there without writing depth (their soft edges are fewer hairs, not a cut-out line; blended
        // with depth written, a faint card edge drawn first showed the sky through the hair behind it as a line).
        int firstHairy = FirstHairy(model);
        for (int pass = 0; pass < (firstHairy >= 0 && !LightEngine.InShadowPass ? 2 : 1); pass++)
        for (int i = 0; i < model.MeshCount; i++)
        {
            int mat = model.MeshMaterial[i];
            bool hairy = mat < d.PartKind.Length && d.PartKind[mat] == 4f;
            if (pass == 1 && !hairy) continue;
            if (pass == 1 && i == firstHairy)
            {
                Rlgl.DrawRenderBatchActive();
                Rlgl.SetBlendFactorsSeparate(0x0302, 0x0303, 0, 1, 0x8006, 0x8006);   // (src alpha, 1 - src alpha; dst alpha kept)
                BeginBlendMode(BlendMode.CustomSeparate);
                Rlgl.DisableDepthMask();
                ModelShading.SetHairSoft(true);
            }
            ref Color albedo = ref model.Materials[mat].Maps[(int)MaterialMapIndex.Albedo].Color;
            Color was = albedo;
            albedo = mat < d.Tinted.Length && !d.Tinted[mat] ? new Color(was.R, was.G, was.B, (byte)(was.A * tint.A / 255))   // (its own colour: skin, hair, trousers)
                : new Color((byte)(was.R * tint.R / 255), (byte)(was.G * tint.G / 255), (byte)(was.B * tint.B / 255), (byte)(was.A * tint.A / 255));
            float kind = mat < d.PartKind.Length ? d.PartKind[mat] : 0f;
            if (kind == 5f)
            {   // an eye: with the face look, its lid (else a plain part, as before: ShutEyes recolours it asleep)
                if (!face) kind = 0f;
                else ModelShading.SetEyeLid(d.EyeSpan[i].X, d.EyeSpan[i].Y, lid, 1f, d.SkinMat >= 0 ? model.Materials[d.SkinMat].Maps[(int)MaterialMapIndex.Albedo].Color : albedo);
            }
            ModelShading.SetPerson(kind);
            ModelShading.SetNormalMap(mat < d.Normal.Length ? d.Normal[mat] : 0);
            DrawMesh(model.Meshes[i], model.Materials[mat], transform);
            albedo = was;
        }
        ModelShading.SetNormalMap(0);
        if (firstHairy >= 0 && !LightEngine.InShadowPass)
        {
            EndBlendMode();
            Rlgl.EnableDepthMask();
            ModelShading.SetHairSoft(false);
        }
        ModelShading.SetPerson(0f);
        if (face) ModelShading.SetEyeLid(0f, 0f, 0f, 0f, default);
    }

    int FirstHairy(Model model)
    {
        for (int i = 0; i < model.MeshCount; i++)
            if (model.MeshMaterial[i] < d.PartKind.Length && d.PartKind[model.MeshMaterial[i]] == 4f) return i;
        return -1;
    }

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
        Unstep(path, d.Anims, count);
        var matNames = ModelLibrary.MaterialNames(path, d.Model.MaterialCount);
        d.PartKind = matNames.Select(PartKindOf).ToArray();
        d.SkinMat = Array.IndexOf(d.PartKind, 1f);
        d.Tinted = matNames.Select(m => d.SkinMat < 0 || m.Contains("Shirt", StringComparison.OrdinalIgnoreCase) || m.Contains("Main")).ToArray();
        ClothUvs(d);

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
        d.Toes = new[] { "DEF-toe.L", "DEF-toe.R" }.Where(index.ContainsKey).Select(t => index[t]).ToArray();
        d.Mid = new float[count]; d.Made = new float[count]; d.Down = new float[count]; d.Pace = new float[count][];
        if (d.Toes.Length == 2)
            for (int a = 0; a < count; a++)
            {
                d.Mid[a] = MidStance(d.Anims[a], d.Toes[0], d.Hips); d.Made[a] = MadeSpeed(d.Anims[a], d.Toes);
                d.Down[a] = FootDown(d.Anims[a], d.Toes[0]);
                d.Pace[a] = PaceOf(d.Anims[a], d.Toes, d.Made[a]);
            }
        d.HandR = index.GetValueOrDefault("DEF-hand.R", -1);
        d.HandL = index.GetValueOrDefault("DEF-hand.L", -1);
        d.ArmR = index["DEF-upper_arm.R"]; d.ArmL = index["DEF-upper_arm.L"];
        d.ForearmHand = new[] { (index["DEF-forearm.L"], index["DEF-hand.L"]), (index["DEF-forearm.R"], index["DEF-hand.R"]) };
        foreach (var (side, s) in new[] { (0, "L"), (1, "R") })
            d.Knuckles[side] = (index.GetValueOrDefault($"DEF-f_index.01.{s}", -1), index.GetValueOrDefault($"DEF-f_middle.01.{s}", -1),
                                index.GetValueOrDefault($"DEF-f_pinky.01.{s}", -1));
        d.Below = Enumerable.Range(0, n).Select(r => Enumerable.Range(0, n).Where(i => { for (int p = i; p >= 0; p = d.Parent[p]) if (p == r) return true; return false; }).ToArray()).ToArray();
        d.InArm = new bool[n];
        for (int i = 0; i < n; i++) for (int p = i; p >= 0; p = d.Parent[p]) if (p == d.ArmR || p == d.ArmL) d.InArm[i] = true;
        d.Names = new string[n]; d.Limit = new float[n];
        foreach (var (nm, i) in index) { d.Names[i] = nm; d.Limit[i] = JointLimit(nm); }
        d.Mirror = new int[n]; d.TmpT = new Vector3[n]; d.TmpR = new Quaternion[n];
        for (int i = 0; i < n; i++)
            d.Mirror[i] = index.GetValueOrDefault(System.Text.RegularExpressions.Regex.Replace(d.Names[i], @"\.(L|R)(?=$|\.)",
                m => m.Groups[1].Value == "L" ? ".R" : ".L"), i);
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
        d.Spine2 = index.GetValueOrDefault("DEF-spine.002", -1); d.Neck = index.GetValueOrDefault("DEF-neck", -1); d.Head = index.GetValueOrDefault("DEF-head", -1);
        int gi = 0;
        foreach (var (gun, hand) in new[] { ("gun_rifle.R", "DEF-hand.R"), ("gun_rifle.L", "DEF-hand.L"), ("gun_pistol.R", "DEF-hand.R") })
        {
            int g = index.GetValueOrDefault(gun, -1), h = index.GetValueOrDefault(hand, -1);
            if (g >= 0 && h >= 0)
            {
                Quaternion inv = Quaternion.Inverse(d.BindRot[h]);
                d.GunInHand[gi] = (Vector3.Transform(d.BindPos[g] - d.BindPos[h], inv), Quaternion.Normalize(inv * d.BindRot[g]));
            }
            if (gi == 0) d.GunR = g; else if (gi == 1) d.GunL = g; else d.GunP = g;
            gi++;
        }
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
        d.Normal = new uint[d.Model.MaterialCount];
        for (int i = 0; i < d.Model.MaterialCount; i++)
        {   // (kept out of the material, as ModelLibrary does, so raylib doesn't bind it over the surfaces' units)
            ref Texture2D nt = ref d.Model.Materials[i].Maps[(int)MaterialMapIndex.Normal].Texture;
            if (nt.Id <= 1) continue;
            if (nt.Mipmaps <= 1) GenTextureMipmaps(ref nt);
            SetTextureFilter(nt, TextureFilter.Trilinear);
            d.Normal[i] = nt.Id;
            nt = default;
        }
        return loaded[name] = d;
    }

    /// <summary>
    /// raylib 5.5's glTF loader samples a clip every 17 ms but holds each key until the next one, so a 24 fps clip came
    /// out as runs of 2-3 identical frames: the body moved in 24 fps jerks while the world moved smoothly, and planted
    /// feet skated. Put the in-between frames back: key k is the first frame at or after its time; every frame is
    /// interpolated between the two keys around it (model space; keys 42 ms apart, so bone lengths hold).
    /// </summary>
    internal static void Unstep(string path, ModelAnimation* anims, int count)
    {
        var step = KeySteps(path);
        for (int a = 0; a < count; a++)
        {
            ModelAnimation an = anims[a];
            if (!step.TryGetValue(new string(an.Name), out float T) || T <= FrameTime * 1.01f) continue;
            int frames = an.FrameCount, bones = an.BoneCount;
            var keys = new List<Transform[]>();
            for (int k = 0; ; k++)
            {
                int j = (int)MathF.Ceiling(k * T / FrameTime - 1e-3f);
                if (j >= frames) break;
                var key = new Transform[bones];
                for (int b = 0; b < bones; b++) key[b] = an.FramePoses[j][b];
                keys.Add(key);
            }
            // shortcut: past the last key raylib sampled (the clip's final ~40 ms) the pose holds; fine for 24 fps loops.
            for (int j = 0; j < frames; j++)
            {
                float u = j * FrameTime / T;
                int k0 = Math.Min((int)u, keys.Count - 1), k1 = Math.Min(k0 + 1, keys.Count - 1);
                float s = k1 == k0 ? 0f : u - k0;
                for (int b = 0; b < bones; b++)
                {
                    Transform p = keys[k0][b], q = keys[k1][b];
                    an.FramePoses[j][b] = new Transform
                    {
                        Translation = Vector3.Lerp(p.Translation, q.Translation, s),
                        Rotation = Quaternion.Normalize(Quaternion.Slerp(p.Rotation, q.Rotation, s)),
                        Scale = Vector3.Lerp(p.Scale, q.Scale, s),
                    };
                }
            }
        }
    }

    /// <summary>
    /// Where in a stepping clip (a share of it) the left toe passes under the hips while planted: the gait clips are
    /// played lined up on it, so their steps fall together. Each mocap clip starts its cycle somewhere else (the walk's
    /// left foot is under the hips 0.19 of a cycle after the jog's): blended at the same time, one clip's planted foot
    /// was the other's swinging one, and between walk and jog both feet left the ground for a quarter of a second.
    /// 0 for a clip that doesn't step.
    /// </summary>
    static float MidStance(ModelAnimation an, int toe, int hips)
    {
        int n = an.FrameCount;
        float low = float.MaxValue;
        for (int f = 0; f < n; f++) low = MathF.Min(low, an.FramePoses[f][toe].Translation.Y);
        for (int f = 0; f + 1 < n; f++)
        {
            float z0 = an.FramePoses[f][toe].Translation.Z - an.FramePoses[f][hips].Translation.Z;
            float z1 = an.FramePoses[f + 1][toe].Translation.Z - an.FramePoses[f + 1][hips].Translation.Z;
            if (an.FramePoses[f][toe].Translation.Y < low + 0.03f && z0 >= 0f && z1 < 0f)
                return (f + z0 / (z0 - z1)) / (n - 1);
        }
        return 0f;
    }

    /// <summary>Where in a stepping clip (a share of it) the left toe comes down to the ground: the walk and a side-step
    /// blended for a diagonal are lined up on it (mid-stance means nothing in a side-step, whose toes hardly go forward
    /// or back). 0 for a clip whose foot never lifts.</summary>
    static float FootDown(ModelAnimation an, int toe)
    {
        int n = an.FrameCount;
        float low = float.MaxValue;
        for (int f = 0; f < n; f++) low = MathF.Min(low, an.FramePoses[f][toe].Translation.Y);
        for (int f = 1; f < n; f++)
            if (an.FramePoses[f][toe].Translation.Y < low + 0.03f && an.FramePoses[f - 1][toe].Translation.Y >= low + 0.03f)
                return (float)f / (n - 1);
        return 0f;
    }

    /// <summary>
    /// How fast a stepping clip's planted toes slide back, frame to frame as the game plays it (the median, m/s): the
    /// speed the body must go for them to stand still. (The sprint's measured 8.8 here; the 7.05 measured in Blender
    /// over whole contacts at 24 keys a second played it 25% too fast for the body, the planted toes skating 1.3 m/s.)
    /// 0 for a clip that doesn't step.
    /// </summary>
    static float MadeSpeed(ModelAnimation an, int[] toes)
    {
        int n = an.FrameCount;
        float low = float.MaxValue;
        for (int f = 0; f < n; f++) foreach (int t in toes) low = MathF.Min(low, an.FramePoses[f][t].Translation.Y);
        var speeds = new List<float>();
        for (int f = 0; f + 1 < n; f++)
            foreach (int t in toes)
            {
                Vector3 a = an.FramePoses[f][t].Translation, b = an.FramePoses[f + 1][t].Translation;
                if (a.Y > low + 0.04f || b.Y > low + 0.04f) continue;
                float s = new Vector2(b.X - a.X, b.Z - a.Z).Length() / FrameTime;
                if (s > 0f) speeds.Add(s);   // (raylib's held last frame doesn't move)
            }
        if (speeds.Count < 4) return 0f;
        speeds.Sort();
        return speeds[speeds.Count / 2];
    }

    /// <summary>
    /// How fast a stepping clip's planted toe slides back at each frame, as a share of its made speed (1 where no foot is
    /// down, kept to 0.6-1.6). A stride's planted foot doesn't slide back at one speed: the
    /// sprint's goes 5.7 to 9 m/s within each contact, so a body going at one speed skated the planted foot back and
    /// forth (0.9 m/s steady at the sprint). The gait's cycle goes on by this (Gait): a little quicker where the foot
    /// slides slow, slower where it slides fast, so the planted foot stays put. The clip plays as made, only its
    /// timing follows the ground.
    /// </summary>
    static float[] PaceOf(ModelAnimation an, int[] toes, float made)
    {
        int n = an.FrameCount;
        var pace = new float[Math.Max(n, 1)];
        Array.Fill(pace, 1f);
        if (made <= 0f || n < 4) return pace;
        float low = float.MaxValue;
        for (int f = 0; f < n; f++) foreach (int t in toes) low = MathF.Min(low, an.FramePoses[f][t].Translation.Y);
        var raw = new float[n];
        for (int f = 0; f + 1 < n; f++)
        {
            float best = 0f; bool down = false;
            foreach (int t in toes)
            {
                Vector3 a = an.FramePoses[f][t].Translation, b = an.FramePoses[f + 1][t].Translation;
                if (a.Y > low + 0.04f || b.Y > low + 0.04f) continue;
                float s = new Vector2(b.X - a.X, b.Z - a.Z).Length() / FrameTime;
                if (s > 0f) { best = down ? MathF.Min(best, s) : s; down = true; }   // (both down: the one that's stiller)
            }
            raw[f] = down ? Math.Clamp(best / made, 0.6f, 1.6f) : 1f;
        }
        raw[n - 1] = raw[0];   // (the last frame is the first again)
        for (int f = 0; f < n; f++) pace[f] = raw[f % (n - 1)];   // (eased over 3 frames it kept half the slide: 0.8 m/s at the sprint, 0.45 as is)
        return pace;
    }

    /// <summary>A clip's pace (PaceOf) at time t in it (s), between its frames.</summary>
    float PaceAt(int a, float t)
    {
        var p = a < d.Pace.Length ? d.Pace[a] : null;
        if (p == null || p.Length < 2) return 1f;
        float x = Math.Clamp(t / FrameTime, 0f, p.Length - 1.001f);
        int i = (int)x;
        return p[i] + (p[i + 1] - p[i]) * (x - i);
    }

    /// <summary>Each clip's seconds between keys, read from the GLB's own animation samplers.</summary>
    static Dictionary<string, float> KeySteps(string path)
    {
        var steps = new Dictionary<string, float>();
        byte[] glb = File.ReadAllBytes(path);
        if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67) return steps;   // "glTF"
        int len = (int)BitConverter.ToUInt32(glb, 12);
        using var doc = System.Text.Json.JsonDocument.Parse(glb.AsMemory(20, len));
        var root = doc.RootElement;
        if (!root.TryGetProperty("animations", out var animations)) return steps;
        var accessors = root.GetProperty("accessors");
        foreach (var anim in animations.EnumerateArray())
        {
            float best = float.MaxValue;
            foreach (var s in anim.GetProperty("samplers").EnumerateArray())
            {
                var input = accessors[s.GetProperty("input").GetInt32()];
                int n = input.GetProperty("count").GetInt32();
                if (n > 2 && input.TryGetProperty("max", out var max) && input.TryGetProperty("min", out var min))
                    best = MathF.Min(best, (max[0].GetSingle() - min[0].GetSingle()) / (n - 1));
            }
            if (best < float.MaxValue && anim.TryGetProperty("name", out var nm)) steps[nm.GetString() ?? ""] = best;
        }
        return steps;
    }

    /// <summary>A body of its own on the shared model; null if the model is missing or unusable.</summary>
    public static FullBody? For(string name) => Load(name) is { } d ? new FullBody(d) { marks = LoadMarks(name) } : null;

    // ---------------------------------------------------------------- climbing clips (Player.DrawClimb)
    // <body>_climb.json (Art/build_roblox_body.py climb_marks): where each climbing clip's hands grip, how far a loop
    // climbs, when hands plant. Metres from the root, [his left, forward, up].
    System.Text.Json.JsonElement? marks;
    bool leftClimb;   // this frame's Begin left a climbing clip

    static System.Text.Json.JsonElement? LoadMarks(string name)
    {
        string path = Path.Combine(Path.GetDirectoryName(ModelLibrary.PathFor(name)) ?? "", name + "_climb.json");
        if (!File.Exists(path)) return null;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    /// <summary>A number from the climb marks: clip's key, or its i-th entry (a [left, forward, up] point); NaN if missing.</summary>
    public float Mark(string clipName, string key, int i = -1, int j = -1)
    {
        if (marks is not { } m || !m.TryGetProperty(clipName, out var c) || !c.TryGetProperty(key, out var v)) return float.NaN;
        foreach (int k in new[] { i, j })
        {
            if (k < 0) break;
            if (v.ValueKind != System.Text.Json.JsonValueKind.Array || k >= v.GetArrayLength()) return float.NaN;
            v = v[k];
        }
        return v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetSingle() : float.NaN;
    }

    /// <summary>A rope clip's grip, per hand ("L" / "R"): its i-th coordinate (his left, forward, up); NaN if missing.</summary>
    public float MarkGrip(string clipName, string hand, int i)
    {
        if (marks is not { } m || !m.TryGetProperty(clipName, out var c) || !c.TryGetProperty("grip", out var g)
            || g.ValueKind != System.Text.Json.JsonValueKind.Object || !g.TryGetProperty(hand, out var v) || i >= v.GetArrayLength()) return float.NaN;
        return v[i].GetSingle();
    }

    public bool Has(string clipName) => d.Clips.ContainsKey(clipName);

    /// <summary>A clip's length as played (seconds).</summary>
    public float ClipLength(string clipName) => d.Clips.TryGetValue(clipName, out int a) ? Length(a) : 0f;

    /// <summary>Where a clip has the hips at time t, from its root (his left, up, forward): a climb's root motion (the
    /// pull-up carries the body 2.1 m up in its hips).</summary>
    public Vector3 HipsAt(string clipName, float t)
    {
        if (!d.Clips.TryGetValue(clipName, out int a)) return Vector3.Zero;
        ModelAnimation an = d.Anims[a];
        float f = Math.Clamp(t, 0f, Length(a)) / FrameTime;
        int i0 = Math.Min((int)f, an.FrameCount - 1), i1 = Math.Min(i0 + 1, an.FrameCount - 1);
        return Vector3.Lerp(an.FramePoses[i0][d.Hips].Translation, an.FramePoses[i1][d.Hips].Translation, f - i0);
    }

    /// <summary>How far an on-the-spot climbing loop (ladder_climb, pipe_climb) has climbed by time t (any t: whole
    /// loops add up): the gripping hand slides down as the body climbs, so it's the faster-falling hand's drop, summed
    /// frame to frame (build_roblox_body.climb_marks' measure). Moving the body by this keeps the holding hand still.</summary>
    public float ClimbSoFar(string clipName, float t)
    {
        float[] cum = ClimbCurve(clipName);
        if (cum.Length < 2) return 0f;
        float len = (cum.Length - 1) * FrameTime, loops = MathF.Floor(t / len), f = (t - loops * len) / FrameTime;
        int i = Math.Min((int)f, cum.Length - 2);
        return loops * cum[^1] + cum[i] + (cum[i + 1] - cum[i]) * (f - i);
    }

    /// <summary>The time (within one loop, from 0) when ClimbSoFar first reaches h (0 .. one loop's climb).</summary>
    public float ClimbTimeAt(string clipName, float h)
    {
        float[] cum = ClimbCurve(clipName);
        for (int i = 1; i < cum.Length; i++)
            if (cum[i] >= h) return (i - 1 + (cum[i] > cum[i - 1] ? (h - cum[i - 1]) / (cum[i] - cum[i - 1]) : 0f)) * FrameTime;
        return (cum.Length - 1) * FrameTime;
    }

    // Where a hand holds on: its middle finger's knuckle (the build measures the finger's curl; the wrist swings round a rung).
    int GripL => d.Knuckles[0].Middle1 >= 0 ? d.Knuckles[0].Middle1 : d.HandL;
    int GripR => d.Knuckles[1].Middle1 >= 0 ? d.Knuckles[1].Middle1 : d.HandR;

    readonly Dictionary<string, float[]> climbCurves = new();
    float[] ClimbCurve(string clipName)
    {
        if (climbCurves.TryGetValue(clipName, out var c)) return c;
        if (!d.Clips.TryGetValue(clipName, out int a) || d.HandL < 0 || d.HandR < 0) return climbCurves[clipName] = Array.Empty<float>();
        ModelAnimation an = d.Anims[a];
        int n = an.FrameCount;
        c = new float[n];
        var sway = new Vector3[n];
        for (int f = 1; f < n; f++)
        {
            Vector3 ml = an.FramePoses[f][GripL].Translation - an.FramePoses[f - 1][GripL].Translation;
            Vector3 mr = an.FramePoses[f][GripR].Translation - an.FramePoses[f - 1][GripR].Translation;
            c[f] = c[f - 1] + MathF.Max(0f, -MathF.Min(ml.Y, mr.Y));
            // The holding hand (the faster-falling one) also drifts across and in and out as the body sways on it.
            Vector3 m = ml.Y <= mr.Y ? ml : mr;
            sway[f] = sway[f - 1] + new Vector3(m.X, 0f, m.Z);
        }
        for (int f = 0; f < n; f++) sway[f] -= sway[n - 1] * (f / (float)Math.Max(n - 1, 1));   // a loop: no drift over a whole one
        climbSway[clipName] = sway;
        return climbCurves[clipName] = c;
    }

    readonly Dictionary<string, Vector3[]> climbSway = new();

    /// <summary>How far an on-the-spot climbing loop's holding hand has drifted across and in or out by time t (model
    /// space, against the loop's start): the root moves back by this, so that hand stays on its rung.</summary>
    public Vector3 ClimbSway(string clipName, float t)
    {
        ClimbCurve(clipName);
        if (!climbSway.TryGetValue(clipName, out var s) || s.Length < 2) return Vector3.Zero;
        float len = (s.Length - 1) * FrameTime, f = (t - MathF.Floor(t / len) * len) / FrameTime;
        int i = Math.Min((int)f, s.Length - 2);
        return Vector3.Lerp(s[i], s[i + 1], f - i);
    }

    /// <summary>A climbing clip as made at time t (looped, or held at its ends), its root at feet facing yaw. A change of
    /// clip (or from the ground, the air, a code pose) cross-fades.</summary>
    /// <summary>Asleep (a cutscene's "sleep" pose): his eyes drawn shut, the eye pieces (Explorer_EyeL/R, the darkest
    /// materials, near black) in the skin's colour a shade darker, so they read as closed lids. The face has no lid bones.</summary>
    public bool EyesShut;
    float lidNow;   // scenarios: player.full.lidNow, how shut his eyes were last drawn (0 open, 1 shut)
    static int bodiesMade;
    readonly float blinkSeed = bodiesMade++ * 7.31f;   // each body blinks on its own beat

    /// <summary>How shut his eyes are at game time now from blinking: a 0.15 s blink once every BlinkGap seconds, at a
    /// fresh moment in each (a hash of the time, so it repeats exactly in replays and baselines).</summary>
    float Blink(double now)
    {
        float gap = MathF.Max(GameSettings.BlinkGap, 0.5f);
        float t = (float)((now + blinkSeed) % 100000.0) / gap;
        float cycle = MathF.Floor(t);
        float h = MathF.Abs(MathF.Sin(cycle * 12.9898f + blinkSeed) * 43758.547f) % 1f;
        float s = ((t - cycle) * gap - h * (gap - 0.3f)) / 0.15f;   // 0 to 1 through the blink
        return s is > 0f and < 1f ? MathF.Sin(s * MathF.PI) : 0f;
    }
    int[]? eyeMats;
    int skinMat = -1;

    unsafe Color[] ShutEyes()
    {
        var m = d.Model;
        if (eyeMats == null)
        {
            var cols = Enumerable.Range(0, m.MaterialCount).Select(i => m.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Color).ToArray();
            eyeMats = Enumerable.Range(1, m.MaterialCount - 1).Where(i => cols[i].R < 45 && cols[i].G < 40 && cols[i].B < 35).ToArray();
            skinMat = Enumerable.Range(1, m.MaterialCount - 1).Where(i => cols[i].R > cols[i].G && cols[i].G > cols[i].B).OrderByDescending(i => cols[i].R).FirstOrDefault(-1);   // the brightest warm one
        }
        var was = eyeMats.Select(i => m.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Color).ToArray();
        if (skinMat < 0) return was;
        Color skin = m.Materials[skinMat].Maps[(int)MaterialMapIndex.Albedo].Color;
        var lid = new Color((byte)(skin.R * 0.66f), (byte)(skin.G * 0.6f), (byte)(skin.B * 0.58f), skin.A);
        foreach (int i in eyeMats) m.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Color = lid;
        return was;
    }

    unsafe void OpenEyes(Color[] was)
    {
        for (int k = 0; k < eyeMats!.Length; k++) d.Model.Materials[eyeMats[k]].Maps[(int)MaterialMapIndex.Albedo].Color = was[k];
    }

    public void DrawAt(Vector3 feet, float yaw, string clipName, float t, bool loop, float dt, Color tint, float rim)
    {
        Begin("clip:" + clipName, feet, yaw);
        Add(clipName, t, loop, 1f);
        clip = clipName;
        heldModel = null; heldBone = -1;
        Blend(dt);
        SnapshotRaw();
        Render(feet, yaw, tint, rim);
        MeasureHandSlide(clipName);
    }

    /// <summary>Between his two hands' grips (their middle knuckles) in the world, as last drawn: what he carries.</summary>
    public Vector3 HandsMid => lastFeet + Vector3.Transform((lastT[GripL] + lastT[GripR]) * 0.5f, Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw));

    // Scenarios: player.full.handSlide, how fast the stiller hand moves in the world (m/s) in a climbing clip: the one
    // holding on, which a clip moved at its own pace keeps near 0. handSlideAvg: its mean over every frame of the clip
    // after its first 0.2 s (the cross-fade into it; reset when the clip changes), handSlideMax the worst frame of those.
    float handSlide, handSlideAvg, handSlideMax, handSum, handTime, handSlideUpAvg, handUpSum;   // handSlideUpAvg: the up-and-down part alone
    int handFrame = -1;
    string handClip = "";
    Vector3 handWasL, handWasR;
    void MeasureHandSlide(string clipName)
    {
        if (d.HandL < 0 || d.HandR < 0 || RelicEngine.Core.Clock.Frame == handFrame) return;
        float dt = RelicEngine.Core.Clock.Delta;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
        Vector3 l = lastFeet + Vector3.Transform(lastT[GripL], turn), r = lastFeet + Vector3.Transform(lastT[GripR], turn);
        bool same = handClip == clipName && handFrame == RelicEngine.Core.Clock.Frame - 1;
        if (!same) { handClip = clipName; handSum = 0f; handTime = 0f; handSlideAvg = 0f; handSlideMax = 0f; handUpSum = 0f; handSlideUpAvg = 0f; }
        else if (dt > 0f)
        {
            handSlide = MathF.Min(Vector3.Distance(l, handWasL), Vector3.Distance(r, handWasR)) / dt;
            handTime += dt;
            float up = MathF.Min(MathF.Abs(l.Y - handWasL.Y), MathF.Abs(r.Y - handWasR.Y)) / dt;   // (along the climb only)
            if (handTime > 0.2f)
            {
                handSum += handSlide * dt; handSlideAvg = handSum / (handTime - 0.2f); handSlideMax = MathF.Max(handSlideMax, handSlide);
                handUpSum += up * dt; handSlideUpAvg = handUpSum / (handTime - 0.2f);
            }
        }
        handWasL = l; handWasR = r;
        handFrame = RelicEngine.Core.Clock.Frame;
    }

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
    float footReach;   // scenarios: how far the lower foot's toe hangs below the hips (m): tucked in the air, reaching before it lands
    bool leap, leapMirror;   // this jump is the running leap (run_jump); off the left foot (the clip goes off the right)
    float strideW;           // the run's share of the pose, coming down out of the leap
    float leapP, farW, airTime, fallSpeed;   // how far through the leap (0..1), the falling loop's share, seconds in the air, how fast he last fell
    string clip = "";
    float gaitSpeed;   // the speed the gait was last drawn at
    float hipsY, headPitch, headSide;
    internal string Clip => clip;
    internal string Layer => layer;
    internal string MaxAt => maxAt;
    /// <summary>Where the hips were last drawn, in the world (scenarios: is the body where the character is?).</summary>
    internal Vector3 HipsWorld => lastFeet + Vector3.Transform(lastT[d.Hips], Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw));

    /// <summary>The body as last drawn, in the world, as limb capsules (each deforming bone to its parent, no fingers or gun
    /// bones, plus the head up to its crown): what the scenarios' framing checks see (GameScene.BodySeen, FrameCovered).
    /// Returns how many it wrote.</summary>
    internal int Limbs(Span<(Vector3 A, Vector3 B, float R)> into)
    {
        major ??= d.Names.Select(n => n.StartsWith("DEF-") && !n.Contains("f_") && !n.Contains("thumb") && !n.Contains("palm")).ToArray();
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
        Vector3 W(int b) => lastFeet + Vector3.Transform(lastT[b], turn);
        int n = 0;
        for (int b = 0; b < d.Bones && n < into.Length - 1; b++)
        {
            int p = d.Parent[b];
            if (!major[b] || p < 0 || !major[p]) continue;
            string name = d.Names[p];
            float r = name.Contains("spine") || name.Contains("hips") ? 0.14f : name.Contains("thigh") ? 0.08f : 0.055f;
            into[n++] = (W(p), W(b), r);
        }
        if (d.Head >= 0 && n < into.Length)   // the head: from its bone up its length (Y along the bone) to the crown
            into[n++] = (W(d.Head), W(d.Head) + Vector3.Transform(Vector3.Transform(new Vector3(0f, 0.2f, 0f), lastR[d.Head]), turn), 0.11f);
        return n;
    }
    bool[]? major;
    /// <summary>The crown of his head as last drawn, in the world (null: no head bone): the camera keeps it in frame.</summary>
    internal Vector3? HeadTop => d.Head < 0 ? null : lastFeet + Vector3.Transform(lastT[d.Head] + Vector3.Transform(new Vector3(0f, 0.2f, 0f), lastR[d.Head]), Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw));

    FullBody(Model3 d)
    {
        this.d = d;
        lastT = new Vector3[d.Bones]; fromT = new Vector3[d.Bones];
        lastR = new Quaternion[d.Bones]; fromR = new Quaternion[d.Bones];
        fadeT2 = new Vector3[d.Bones]; fadeR2 = new Quaternion[d.Bones];
        usage = new float[d.Bones]; rawT = new Vector3[d.Bones]; rawR = new Quaternion[d.Bones];
        carryT = new Vector3[d.Bones]; carryR = new Quaternion[d.Bones];
    }

    float Length(int a) => (d.Anims[a].FrameCount - 1) * FrameTime;

    /// <summary>Start this frame's pose; a new mode cross-fades from the last pose drawn, where it was drawn (a climb's
    /// clip is drawn from a root of its own, off the body's feet: the fade starts from the old pose's place, no pop).</summary>
    void Begin(string newMode, Vector3 feet, float yaw)
    {
        leftClimb = false;
        if (newMode != mode)
        {
            if (mode != "")
            {
                Array.Copy(lastT, fromT, lastT.Length); Array.Copy(lastR, fromR, lastR.Length); fadeT = 0f;
                // (only into or out of a climb: on the ground and in the air the old pose goes on with the body, as before)
                if (newMode.StartsWith("clip:") || mode.StartsWith("clip:"))
                {
                Quaternion was = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw), now = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);
                Quaternion turn = Quaternion.Normalize(now * was);
                for (int b = 0; b < d.Bones; b++)
                {
                    fromT[b] = Vector3.Transform(lastFeet + Vector3.Transform(fromT[b], was) - feet, now);
                    fromR[b] = Quaternion.Normalize(turn * fromR[b]);
                }
                }
            }
            leftClimb = mode.StartsWith("clip:");
            mode = newMode;
        }
        Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
    }

    /// <summary>Add clip `name` at time t (seconds) with weight w to the blend; mirrored: left for right, as if filmed
    /// in a mirror.</summary>
    void Add(string name, float t, bool loop, float w, bool mirror = false)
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
            d.TmpR[b] = Quaternion.Slerp(p0[b].Rotation, p1[b].Rotation, k);
            d.TmpT[b] = Vector3.Lerp(p0[b].Translation, p1[b].Translation, k);
        }
        for (int b = 0; b < d.Bones; b++)
        {
            Quaternion q = d.TmpR[b];
            Vector3 p = d.TmpT[b];
            if (mirror)
            {
                // The twin's pose reflected across the body's middle (x = 0), the twin's own rest turned into this bone's:
                // pose' = M pose(twin) bind(twin)^-1 M bind(this), M the reflection.
                int s = d.Mirror[b];
                static Quaternion Flip(Quaternion r) => new(r.X, -r.Y, -r.Z, r.W);
                static Vector3 M(Vector3 v) => new(-v.X, v.Y, v.Z);
                Quaternion restInv = Quaternion.Inverse(d.BindRot[s]);
                p = M(d.TmpT[s] + Vector3.Transform(Vector3.Transform(M(d.BindPos[b]) - d.BindPos[s], restInv), d.TmpR[s]));
                q = Quaternion.Normalize(Flip(d.TmpR[s]) * Flip(restInv) * d.BindRot[b]);
            }
            if (Quaternion.Dot(d.SumR[b], q) < 0f) q = -q;   // the same way round as the rest of the blend
            d.SumR[b] += q * w;
            d.SumT[b] += p * w;
        }
        sumW += w;
    }

    /// <summary>
    /// The point of the cycle to set off from standing at: where the walk has the standing clip's front foot planted
    /// just where it stands, so the first step is the back foot's (from the cycle's start the walk's front foot slid 30 cm
    /// back under the hips in the first four frames).
    /// </summary>
    float StartPhase((string Name, float Made)[] gait, bool mirror)
    {
        string key = gait[0].Name + "/" + gait[1].Name + (mirror ? "/mirrored" : "");
        if (d.Starts.TryGetValue(key, out float p)) return p;
        p = 0f;
        if (d.Toes.Length == 2 && d.Clips.TryGetValue(gait[0].Name, out int a0) && d.Clips.TryGetValue(gait[1].Name, out int a1))
        {
            Transform* stand = d.Anims[a0].FramePoses[0];
            int toe = stand[d.Toes[0]].Translation.Z >= stand[d.Toes[1]].Translation.Z ? d.Toes[0] : d.Toes[1];
            float at = stand[toe].Translation.Z;
            if (mirror) toe = d.Mirror[toe];   // (mirrored, the other foot is forward, as far)
            ModelAnimation an = d.Anims[a1];
            int n = an.FrameCount;
            float low = float.MaxValue;
            for (int f = 0; f < n; f++) low = MathF.Min(low, an.FramePoses[f][toe].Translation.Y);
            for (int f = 0; f + 1 < n; f++)
            {
                float z0 = an.FramePoses[f][toe].Translation.Z, z1 = an.FramePoses[f + 1][toe].Translation.Z;
                if (an.FramePoses[f + 1][toe].Translation.Y < low + 0.03f && z0 >= at && z1 < at)
                {
                    p = ((f + (z0 - at) / (z0 - z1)) / (n - 1) - d.Mid[a1] + 1f) % 1f;
                    break;
                }
            }
        }
        return d.Starts[key] = p;
    }

    /// <summary>How far the feet last drawn are from where the standing clip (mirrored or not) puts them: a planted foot
    /// counts in full, one in the air (it can land anywhere) a quarter.</summary>
    float StandCost(string stand, bool mirror)
    {
        if (d.Toes.Length != 2 || !d.Clips.TryGetValue(stand, out int a)) return 0f;
        Transform* s = d.Anims[a].FramePoses[0];
        float cost = 0f;
        foreach (int t in d.Toes)
        {
            Vector3 want = mirror ? s[d.Mirror[t]].Translation * new Vector3(-1f, 1f, 1f) : s[t].Translation;
            cost += Vector2.Distance(new Vector2(lastT[t].X, lastT[t].Z), new Vector2(want.X, want.Z)) * (lastT[t].Y < 0.04f ? 1f : 0.25f);
        }
        return cost;
    }
    /// <summary>The running leap starts on whichever foot his stride has behind: how far the toes last drawn are from
    /// its first pose (off the right foot), or from that mirrored.</summary>
    bool LeapOffLeft()
    {
        if (d.Toes.Length != 2 || !d.Clips.TryGetValue("run_jump", out int a)) return false;
        Transform* s = d.Anims[a].FramePoses[0];
        float ahead = s[d.Toes[0]].Translation.Z - s[d.Toes[1]].Translation.Z;   // the left foot's lead in the clip
        return (lastT[d.Toes[0]].Z - lastT[d.Toes[1]].Z) * ahead < 0f;
    }

    /// <summary>Out of the running leap onto its front foot: the stride goes on from that foot coming down. Returns the
    /// run's clip for a pace.</summary>
    string RunOutOfLeap(float speed)
    {
        string run = speed > (PlayerGait[2].Made + PlayerGait[3].Made) * 0.5f ? "sprint" : "jog";
        if (d.Clips.TryGetValue(run, out int a)) phase = ((d.Down[a] - d.Mid[a] + (leapMirror ? 0.5f : 0f)) % 1f + 1f) % 1f;
        return run;
    }

    bool standMirror;
    float standW = 1f;   // the standing clip's weight last frame

    /// <summary>Stand, walk and run clips blended by speed, the strides kept in step on one shared cycle.</summary>
    void Gait((string Name, float Made)[] gait, float speed, float dt)
    {
        var w = new float[gait.Length];
        int hi = 1;
        while (hi < gait.Length - 1 && speed > gait[hi].Made) hi++;
        float u = Math.Clamp((speed - gait[hi - 1].Made) / (gait[hi].Made - gait[hi - 1].Made), 0f, 1f);
        w[hi - 1] = 1f - u; w[hi] = u;
        // The cycle goes on by the ground covered over the blend's stride (each clip's planted-toe speed as played), so
        // the planted foot stays put whatever the blend; the weights only choose which clips show.
        float stride = 0f;
        for (int i = 1; i < gait.Length; i++)
            if (d.Clips.TryGetValue(gait[i].Name, out int a))
                stride += w[i] * (d.Made[a] > 0f ? d.Made[a] * (GameSettings.GaitPaceByFoot ? PaceAt(a, ((phase + d.Mid[a]) % 1f) * Length(a)) : 1f) : gait[i].Made) * Length(a);
        // Coming to a stand: the standing clip as made, or mirrored, whichever has its feet nearer where the stride's
        // feet are (it stands with one foot forward: into the other way round, the planted foot slid up to 0.6 m).
        if (w[0] > 0f && standW <= 0f && gait[0].Name == "idle") standMirror = StandCost(gait[0].Name, true) < StandCost(gait[0].Name, false);
        standW = w[0];
        // (scenarios: which of a start or a stop the toe slide measured this frame belongs to)
        if (dt > 0f)
        {
            int was = slideIn;
            slideIn = speed > gaitSpeed + 1e-4f ? 1 : speed < gaitSpeed - 1e-4f || slideIn == 2 && ++stopTail <= 3 ? 2 : 0;
            if (slideIn != was && slideIn != 0) { slideRun[slideIn] = (0f, 0); stopTail = 0; }
        }
        if (w[0] >= 1f) phase = StartPhase(gait, standMirror);   // standing: set off with the front foot where it stands
        else if (stride > 1e-3f) phase = (phase + dt * speed / stride) % 1f;
        idleT += dt;
        Add(gait[0].Name, idleT, true, w[0], standMirror && gait[0].Name == "idle");
        for (int i = 1; i < gait.Length; i++)
            if (d.Clips.TryGetValue(gait[i].Name, out int a)) Add(gait[i].Name, (phase + d.Mid[a]) * Length(a), true, w[i]);
        // A speed that snaps (a walker that starts at full pace, a run stopped by a wall) would snap the legs from standing
        // to full stride in a frame or two: that change of gait eases across like any change of motion. A speed that
        // builds and runs down (the player's momentum) already walks through the gaits, and a fade over it only smeared.
        string now = gait[w[hi] >= 0.5f ? hi : hi - 1].Name;
        bool snapped = dt > 0f && MathF.Abs(speed - gaitSpeed) > 30f * dt;
        if (now != clip && clip != "" && snapped && !leftClimb) { Array.Copy(lastT, fromT, lastT.Length); Array.Copy(lastR, fromR, lastR.Length); fadeT = 0f; }
        clip = now;
        if (dt > 0f) gaitSpeed = speed;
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
            lastT[b] = sumW > 0f ? d.SumT[b] / sumW : d.BindPos[b];
            lastR[b] = sumW > 0f ? Quaternion.Normalize(d.SumR[b]) : d.BindRot[b];
        }
        FadeFrom(into);
    }

    readonly Vector3[] fadeT2, carryT;
    readonly Quaternion[] fadeR2, carryR;

    /// <summary>Cross-fade from the pose last drawn (fromT/fromR) into this one (lastT/lastR), joint by joint: each
    /// bone's turn and offset against its parent. (Fading every bone in the world on its own, a fingertip swung up to
    /// 174 degrees against its hand for a frame or two, landing.) With `only`, just those bones fade; the rest are final.</summary>
    void FadeFrom(float into, bool[]? only = null) => FadeFrom(into, only, fromT, fromR);

    void FadeFrom(float into, bool[]? only, Vector3[] fromT, Quaternion[] fromR)
    {
        if (into >= 1f) return;
        foreach (int b in d.Order)
        {
            int p = d.Parent[b];
            if (only != null && !only[b]) { fadeT2[b] = lastT[b]; fadeR2[b] = lastR[b]; continue; }
            if (p < 0)
            {
                fadeT2[b] = Vector3.Lerp(fromT[b], lastT[b], into);
                fadeR2[b] = Quaternion.Slerp(fromR[b], lastR[b], into);
                continue;
            }
            Quaternion fromInv = Quaternion.Inverse(fromR[p]), toInv = Quaternion.Inverse(lastR[p]);
            Quaternion turn = Quaternion.Slerp(fromInv * fromR[b], toInv * lastR[b], into);
            Vector3 offset = Vector3.Lerp(Vector3.Transform(fromT[b] - fromT[p], fromInv), Vector3.Transform(lastT[b] - lastT[p], toInv), into);
            fadeR2[b] = Quaternion.Normalize(fadeR2[p] * turn);
            fadeT2[b] = fadeT2[p] + Vector3.Transform(offset, fadeR2[p]);
        }
        Array.Copy(fadeT2, lastT, d.Bones);
        Array.Copy(fadeR2, lastR, d.Bones);
    }

    /// <summary>A real forearm rolls along its length, the wrist only bends: half of each hand's roll about the
    /// forearm goes into the forearm (whose skin runs elbow to wrist), so the wrist doesn't wring (the AK's support
    /// hand turned palm-up measured 130 degrees at the wrist).</summary>
    void SpreadForearmTwist()
    {
        foreach (var (f, h) in d.ForearmHand)
        {
            Vector3 axis = lastT[h] - lastT[f];
            if (axis.LengthSquared() < 1e-8f) continue;
            axis = Vector3.Normalize(axis);
            Quaternion straight = lastR[f] * Quaternion.Inverse(d.BindRot[f]) * d.BindRot[h];   // the hand with no wrist turn
            Quaternion wrist = lastR[h] * Quaternion.Inverse(straight);
            Vector3 along = axis * Vector3.Dot(new Vector3(wrist.X, wrist.Y, wrist.Z), axis);
            var twist = new Quaternion(along, wrist.W);
            if (twist.LengthSquared() < 1e-10f) continue;
            lastR[f] = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, Quaternion.Normalize(twist), GameSettings.ForearmTwistShare) * lastR[f]);
        }
    }

    /// <summary>How far a joint may turn from the skeleton's rest pose, in degrees: about what a body allows, a little
    /// over (the rest pose has the arms down and the legs straight; a joint's turn is measured against its parent).</summary>
    static float JointLimit(string bone) => bone switch
    {
        _ when bone.Contains("spine") => 45f,           // each of three spine bones (the whole back over three)
        "DEF-neck" => 45f,
        "DEF-head" => 50f,
        _ when bone.Contains("shoulder") => 35f,        // the collarbone
        _ when bone.Contains("upper_arm") => 175f,
        _ when bone.Contains("forearm") => 155f,        // the elbow
        _ when bone.Contains("hand") => 85f,            // the wrist
        _ when bone.Contains("f_") || bone.Contains("thumb") => 110f,
        _ when bone.Contains("thigh") => 140f,
        _ when bone.Contains("shin") => 155f,           // the knee
        _ when bone.Contains("foot") => 60f,            // the ankle
        _ when bone.Contains("toe") => 70f,
        _ => 360f,                                       // the root and the hips: anything goes
    };

    /// <summary>Scenarios (player.full.worst / worstOver, maxOver / maxAt): the joint turned furthest past its limit
    /// this frame, and the worst ever, with what the body was doing then.</summary>
    string worst = "";
    float worstOver, maxOver;
    string maxAt = "";

    void CheckJoints()
    {
        worstOver = -999f; worst = "";
        for (int b = 0; b < d.Bones; b++)
        {
            int p = d.Parent[b];
            if (p < 0) continue;
            // The joint's own turn: the bone against its parent, now against at rest.
            Quaternion now = Quaternion.Inverse(lastR[p]) * lastR[b], rest = Quaternion.Inverse(d.BindRot[p]) * d.BindRot[b];
            Quaternion turn = Bend(b, now * Quaternion.Inverse(rest), rest, out _);
            float deg = 2f * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0f, 1f)) * (180f / MathF.PI);
            float over = deg - d.Limit[b];
            usage[b] = d.Limit[b] < 360f ? deg / d.Limit[b] : 0f;
            if (over > worstOver) { worstOver = over; worst = $"{d.Names[b]} {deg:0}deg"; }
        }
        if (worstOver > maxOver) { maxOver = worstOver; maxAt = $"{worst} (limit +{worstOver:0}) in {clip}{(layer != "" ? "+" + layer : "")}"; }
    }

    /// <summary>The safety net: no joint shows past its range (JointLimit), whatever posed it (clips, blending,
    /// aiming, grips, a ragdoll). Each joint's turn against its parent is cut back to the limit, from the hips out,
    /// carrying everything beyond it along.</summary>
    void ClampJoints()
    {
        foreach (int b in d.Order)
        {
            int p = d.Parent[b];
            if (p < 0) { fadeT2[b] = lastT[b]; fadeR2[b] = lastR[b]; continue; }
            Quaternion parentInv = Quaternion.Inverse(lastR[p]);
            Quaternion local = parentInv * lastR[b];
            Vector3 offset = Vector3.Transform(lastT[b] - lastT[p], parentInv);
            if (d.Limit[b] < 360f)
            {
                Quaternion rest = Quaternion.Inverse(d.BindRot[p]) * d.BindRot[b];
                Quaternion turn = Bend(b, local * Quaternion.Inverse(rest), rest, out Quaternion roll);
                if (turn.W < 0f) turn = -turn;
                float deg = 2f * MathF.Acos(Math.Clamp(turn.W, 0f, 1f)) * (180f / MathF.PI);
                if (deg > d.Limit[b]) local = Quaternion.Slerp(Quaternion.Identity, turn, d.Limit[b] / deg) * roll * rest;
            }
            fadeR2[b] = Quaternion.Normalize(fadeR2[p] * local);
            fadeT2[b] = fadeT2[p] + Vector3.Transform(offset, fadeR2[p]);
        }
        Array.Copy(fadeT2, lastT, d.Bones);
        Array.Copy(fadeR2, lastR, d.Bones);
    }

    /// <summary>A joint's turn from rest, the part its limit is about. A forearm's own roll (pronation: palm down to palm
    /// up is about 180 degrees) is the forearm's to make, not the elbow's bend: it comes out as `roll`, the elbow's
    /// bend is what's left. Every other joint: the whole turn (roll identity).</summary>
    Quaternion Bend(int b, Quaternion turn, Quaternion rest, out Quaternion roll)
    {
        roll = Quaternion.Identity;
        if (!d.Names[b].Contains("forearm")) return turn;
        Vector3 axis = Vector3.Transform(Vector3.UnitY, rest);   // the bone's length, in its parent's frame (bones run along +Y)
        roll = new Quaternion(axis * Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        if (roll.LengthSquared() < 1e-10f) { roll = Quaternion.Identity; return turn; }
        roll = Quaternion.Normalize(roll);
        return Quaternion.Normalize(turn * Quaternion.Inverse(roll));
    }

    const float WristFlex = 70f, WristSide = 40f, WristRoll = 45f;   // sideways: toward the little finger reaches about 40 (a support hand under a handguard uses it)   // degrees: toward / away from the palm, sideways, roll

    /// <summary>
    /// A wrist is not a ball: it bends about 70 degrees toward or away from the palm but only about 40 sideways (toward the
    /// thumb or the little finger), and the forearm does the rolling. Measures each wrist that way (returns the worst
    /// excess) and, with apply, cuts each part back to its range, turning the hand and fingers with it.
    /// </summary>
    float Wrists(bool apply)
    {
        float worstWrist = -999f;
        for (int side = 0; side < 2; side++)
        {
            var (f, h) = d.ForearmHand[side];
            var (idx, mid, pinky) = d.Knuckles[side];
            if (idx < 0 || mid < 0 || pinky < 0) continue;
            Quaternion forearmTurn = lastR[f] * Quaternion.Inverse(d.BindRot[f]);
            Quaternion straight = forearmTurn * d.BindRot[h];          // the hand with a straight wrist
            Quaternion wrist = lastR[h] * Quaternion.Inverse(straight);
            if (wrist.W < 0f) wrist = -wrist;
            Vector3 along = Vector3.Normalize(Vector3.Transform(d.BindPos[mid] - d.BindPos[h], forearmTurn));
            Vector3 across = Vector3.Transform(d.BindPos[idx] - d.BindPos[pinky], forearmTurn);
            across = Vector3.Normalize(across - along * Vector3.Dot(across, along));
            Vector3 palm = Vector3.Cross(along, across);
            // Roll about the hand's length, then the bend: toward the palm about `across`, sideways about `palm`.
            Vector3 v = new(wrist.X, wrist.Y, wrist.Z);
            var roll = new Quaternion(along * Vector3.Dot(v, along), wrist.W);
            roll = roll.LengthSquared() > 1e-10f ? Quaternion.Normalize(roll) : Quaternion.Identity;
            Quaternion bend = wrist * Quaternion.Inverse(roll);
            if (bend.W < 0f) bend = -bend;
            Vector3 bv = new(bend.X, bend.Y, bend.Z);
            float bendDeg = 2f * MathF.Acos(Math.Clamp(bend.W, 0f, 1f)) * (180f / MathF.PI);
            Vector3 bendAxis = bv.LengthSquared() > 1e-10f ? Vector3.Normalize(bv) : across;
            float flex = bendDeg * Vector3.Dot(bendAxis, across), sideways = bendDeg * Vector3.Dot(bendAxis, palm);
            float rollDeg = 2f * MathF.Atan2(Vector3.Dot(new Vector3(roll.X, roll.Y, roll.Z), along), roll.W) * (180f / MathF.PI);
            float over = MathF.Max(MathF.Abs(flex) - WristFlex, MathF.Max(MathF.Abs(sideways) - WristSide, MathF.Abs(rollDeg) - WristRoll));
            if (!apply) usage[h] = MathF.Max(MathF.Abs(flex) / WristFlex, MathF.Max(MathF.Abs(sideways) / WristSide, MathF.Abs(rollDeg) / WristRoll));
            if (over > worstWrist) { worstWrist = over; if (!apply && over > worstOver) { worstOver = over; worst = $"{d.Names[h]} wrist {flex:0}/{sideways:0}/{rollDeg:0}deg (bend/side/roll)"; } }
            if (!apply || over <= 0f) continue;
            const float rad = MathF.PI / 180f;
            Quaternion fixedWrist = Quaternion.CreateFromAxisAngle(across, Math.Clamp(flex, -WristFlex, WristFlex) * rad)
                                  * Quaternion.CreateFromAxisAngle(palm, Math.Clamp(sideways, -WristSide, WristSide) * rad)
                                  * Quaternion.CreateFromAxisAngle(along, Math.Clamp(rollDeg, -WristRoll, WristRoll) * rad);
            Quaternion want = Quaternion.Normalize(fixedWrist * straight);
            Turn(h, Quaternion.Normalize(want * Quaternion.Inverse(lastR[h])), lastT[h]);
        }
        return worstWrist;
    }

    // ---------------------------------------------------------------- debug views (GameSettings.ShowSkeleton, ShowRawClip)
    readonly float[] usage;                  // each joint's bend as a share of its range, before the clamp
    readonly Vector3[] rawT;
    readonly Quaternion[] rawR;
    bool hasRaw;

    /// <summary>Keep the pose as the clips made it, before aiming, IK, grips, twist and clamps (ShowRawClip draws it).</summary>
    void SnapshotRaw()
    {
        Array.Copy(lastT, rawT, d.Bones); Array.Copy(lastR, rawR, d.Bones);
        hasRaw = true;
    }

    /// <summary>ShowRawClip: a blue-tinted copy 0.9 m to his right, posed as the clips made it.</summary>
    void DrawRawGhost(Vector3 feet, float yaw)
    {
        if (!GameSettings.ShowRawClip || !hasRaw) return;
        for (int b = 0; b < d.Bones; b++) d.Pose[b] = new Transform { Translation = rawT[b], Rotation = rawR[b], Scale = Vector3.One };
        UpdateModelAnimation(d.Model, d.Blended, 0);
        d.SkinnedPose = null;   // the mesh now holds the ghost's pose
        Vector3 right = Vector3.Transform(-Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
        DrawModelEx(d.Model, feet + right * 0.9f, Vector3.UnitY, yaw * (180f / MathF.PI), Vector3.One, new Color((byte)150, (byte)180, (byte)255, (byte)255));
    }

    /// <summary>ShowSkeleton: every bone drawn over the body, through it, each joint coloured by how much of its range
    /// it uses: green, yellow past 70%, orange past 90%, red past its limit (what the clamp cut back).</summary>
    void DrawSkeleton(Vector3 feet, float yaw)
    {
        if (!GameSettings.ShowSkeleton) return;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        Vector3 W(int b) => feet + Vector3.Transform(lastT[b], turn);
        static Color Shade(float u) => u > 1f ? new Color((byte)235, (byte)40, (byte)40, (byte)255)
            : u > 0.9f ? new Color((byte)255, (byte)140, (byte)0, (byte)255)
            : u > 0.7f ? new Color((byte)240, (byte)220, (byte)40, (byte)255)
            : new Color((byte)60, (byte)220, (byte)90, (byte)255);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthTest();
        for (int b = 0; b < d.Bones; b++)
        {
            int p = d.Parent[b];
            if (p < 0 || p == d.Parent[d.Hips] && b != d.Hips) continue;
            if (p >= 0 && b != d.Hips) DrawLine3D(W(p), W(b), Shade(usage[b]));
            DrawSphere(W(b), b == d.Hips ? 0.012f : 0.007f, Shade(usage[b]));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
    }

    // Scenarios: player.full.toeSlide, how fast the planted toe (the lower one, within 4 cm of the ground) moves over
    // the ground (m/s); 0 while neither is down. A clip played at the speed it was made at keeps this near 0.
    // player.full.toeSlideAvg: the mean of it over every planted frame so far (one number per take).
    // The planted toe: of those within 4 cm of the ground both this frame and last, the one that moved least (a
    // side-step shuffles, both toes near the floor, and its swinging toe dips lower than the planted one at times).
    // player.full.startSlide / stopSlide: the same mean over the last start only (speed rising) and the last stop only
    // (speed falling, and the first frames standing); startSlideM / stopSlideM: how far the planted toes slid in it (m).
    Vector3 toeLocal;
    float toeSlide, toeSlideAvg, slideSum; int slideN, slideFrame = -1;
    float startSlide, stopSlide, startSlideM, stopSlideM;
    float toeSlideRecent;   // ...and over about the last 10 planted frames (a running mean), for a steady move's own slide
    int slideIn, stopTail;   // 1 starting, 2 stopping, 0 neither
    readonly (float Sum, int N)[] slideRun = new (float, int)[3];
    readonly Dictionary<int, Vector3> toeWas = new();   // each toe's place last frame, while it was down (world)
    void MeasureToeSlide()
    {
        if (d.Toes.Length == 0 || RelicEngine.Core.Clock.Frame == slideFrame) return;   // once a frame (the shadow pass draws too)
        slideFrame = RelicEngine.Core.Clock.Frame;
        toeSlide = 0f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
        toeLocal = lastT[d.Toes.MinBy(t => lastT[t].Y)];
        float least = float.MaxValue;
        foreach (int t in d.Toes)
        {
            Vector3 at = lastFeet + Vector3.Transform(lastT[t], turn);
            if (lastT[t].Y > 0.04f || !wasGrounded) { toeWas.Remove(t); continue; }   // (in the air a toe reaching down isn't on the ground)
            if (toeWas.TryGetValue(t, out Vector3 was))
            {
                float moved = new Vector2(at.X - was.X, at.Z - was.Z).Length();
                if (moved < 0.5f) least = MathF.Min(least, moved);   // 0.5 m in a frame: a teleport
            }
            toeWas[t] = at;
        }
        if (least < float.MaxValue && RelicEngine.Core.Clock.Delta > 0f)
        {
            toeSlide = least / RelicEngine.Core.Clock.Delta;
            slideSum += toeSlide; toeSlideAvg = slideSum / ++slideN;
            toeSlideRecent += (toeSlide - toeSlideRecent) * 0.1f;
            if (slideIn != 0)
            {
                var (sum, count) = slideRun[slideIn] = (slideRun[slideIn].Sum + toeSlide, slideRun[slideIn].N + 1);
                if (slideIn == 1) { startSlide = sum / count; startSlideM = sum * RelicEngine.Core.Clock.Delta; }
                else { stopSlide = sum / count; stopSlideM = sum * RelicEngine.Core.Clock.Delta; }
            }
        }
    }

    /// <summary>Skins the mesh to d.Pose (CPU skinning: the body's biggest cost), unless the mesh already holds exactly
    /// that pose: the shadow pass and the screen draw the same pose each frame, and the result would be the same bytes.</summary>
    void Skin()
    {
        var pose = new ReadOnlySpan<Transform>(d.Pose, d.Bones);
        if (d.SkinnedPose != null && MemoryMarshal.AsBytes(pose).SequenceEqual(MemoryMarshal.AsBytes(d.SkinnedPose.AsSpan()))) return;
        UpdateModelAnimation(d.Model, d.Blended, 0);
        d.SkinnedPose ??= new Transform[d.Bones];
        pose.CopyTo(d.SkinnedPose);
    }

    void Render(Vector3 feet, float yaw, Color tint, float rim)
    {
        var poseScope = RelicEngine.Core.Profiler.Measure("body: pose fixes");
        if (!hasRaw) SnapshotRaw();
        SpreadForearmTwist();
        CheckJoints();   // before the clamp: what it had to fix (scenarios watch this stay small)
        Wrists(apply: false);
        if (worstOver > maxOver) { maxOver = worstOver; maxAt = $"{worst} (limit +{worstOver:0}) in {clip}{(layer != "" ? "+" + layer : "")}"; }
        ClampJoints();
        Wrists(apply: true);
        for (int b = 0; b < d.Bones; b++) d.Pose[b] = new Transform { Translation = lastT[b], Rotation = lastR[b], Scale = Vector3.One };
        hipsY = lastT[d.Hips].Y;
        if (d.Head >= 0)
        {   // scenarios: player.full.headPitch / headSide, the head bone's lean forward / sideways (degrees; the model faces +Z)
            Vector3 up = Vector3.Transform(Vector3.UnitY, lastR[d.Head]);
            headPitch = MathF.Atan2(up.Z, up.Y) * 180f / MathF.PI;
            headSide = MathF.Atan2(up.X, up.Y) * 180f / MathF.PI;
        }
        lastFeet = feet; lastYaw = yaw;
        MeasureToeSlide();
        poseScope.Dispose();
        using (RelicEngine.Core.Profiler.Measure("body: skin")) Skin();
        using var drawScope = RelicEngine.Core.Profiler.Measure("body: draw meshes");
        Rlgl.DisableBackfaceCulling();
        ModelShading.SetSurface(Surface.None);
        ModelShading.SetRim(rim);
        Color[]? eyes = EyesShut && !ModelShading.FaceOn ? ShutEyes() : null;
        DrawParts(feet, yaw, tint);
        if (eyes != null) OpenEyes(eyes);
        DrawRawGhost(feet, yaw);
        ModelShading.SetRim(0f);
        Rlgl.EnableBackfaceCulling();
        DrawSkeleton(feet, yaw);
        hasRaw = false;
    }

    /// <summary>The player, on the ground and in the air. With a hold clip ("pistol_aim", "rifle_aim") and aim (a world
    /// direction): the gun out, the upper body in that clip over whatever the legs do, bent to point the gun along aim.
    /// airLeft: in the air, the seconds until his feet touch down (Player.AirLeft).</summary>
    public void Draw(Vector3 feet, float yaw, Vector3 velocity, bool grounded, float dt, Vector3? aim = null, string hold = "pistol_aim",
                     float sinceShot = 10f, (string Clip, float T, float W)[]? steps = null, string? upper = null, float reload = -1f,
                     bool crouched = false, float airLeft = 0f)
    {
        // A low step down (a stair, a kerb) isn't a fall: the legs just walk on.
        if (!grounded && wasGrounded && velocity.Y <= 1f && airLeft < 0.15f) grounded = true;
        // Reloading (reload: how far through, 0..1) with the gun out: the reload clip's upper body, timed to the reload,
        // in place of the stance; the pistol stays in the right fist (Quaternius has no rifle reload: the rifle keeps its stance).
        bool reloading = reload >= 0f && aim != null && hold == "pistol_aim" && d.Clips.ContainsKey("pistol_reload");
        if (grounded != wasGrounded)
        {
            // A jump starts from its push-off (the game's jump has no wind-up), stepping off an edge goes straight
            // to the air loop, and touching down adds a touch of the landing.
            jumped = !grounded && velocity.Y > 1f;
            airT = jumped ? JumpPushOff : 0f;
            landT = grounded && airTime > 0.1f ? 0f : -1f;
            if (!grounded)
            {
                var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
                leap = jumped && upper == null && !crouched && d.Clips.ContainsKey("run_jump") && Vector3.Dot(velocity, ahead) > LeapPace;
                leapMirror = leap && LeapOffLeft();
                leapP = 0f; farW = 0f; strideW = 0f; airTime = 0f; fallSpeed = 0f;
            }
            else if (leap && new Vector2(velocity.X, velocity.Z).Length() > 2f) RunOutOfLeap(new Vector2(velocity.X, velocity.Z).Length());
            wasGrounded = grounded;
        }
        // (a step is its own mode: starting, stopping and changing one cross-fades)
        steps = steps?.Where(s => s.W > 0f && d.Clips.ContainsKey(StepClip(s.Clip).Name)).ToArray();
        if (steps is { Length: 0 }) steps = null;
        crouched &= d.Clips.ContainsKey("crouch_walk");
        Begin((grounded ? (steps != null ? "step:" + steps.MaxBy(s => s.W).Clip : crouched ? "crouch" : "ground") : "air") + (reloading ? "+reload" : aim != null ? "+" + hold : ""), feet, yaw);
        // Off a climb (a leap from a hang, standing up from a pull-up): the air starts at the jump's push-off, a pull-up's
        // end is no landing.
        // (Onto the run the pose is already the stride's: a whole fade from it held the planted foot still under him, and it slid.)
        if (grounded && leap && strideW > 0.5f && fadeT == 0f && new Vector2(velocity.X, velocity.Z).Length() > LeapPace) fadeT = Fade * 0.7f;
        if (grounded) strideW = 0f;
        if (leftClimb) { leap = false; wasGrounded = grounded; jumped = !grounded && velocity.Y > 1f; airT = jumped ? JumpPushOff : 0f; landT = -1f; }
        if (!grounded)
        {
            airT += dt; airTime += dt;
            fallSpeed = MathF.Max(0f, -velocity.Y);
            // The running leap: played by how far through the air he is, so a short hop, a full jump and a drop all land on
            // its front foot as the ground arrives.
            leapP = MathF.Min(1f, leapP + (1f - leapP) * dt / MathF.Max(airLeft, MathF.Max(dt, 1e-3f)));
            // Legs tucked or hanging, then (coming down) reaching for the ground: the landing's first pose.
            float reach = !leap && velocity.Y < 0f ? RelicEngine.Core.MathUtil.SmoothStep(Math.Clamp(1f - airLeft / ReachTime, 0f, 1f)) : 0f;
            farW = RelicEngine.Core.MathUtil.MoveTowardsF(farW, leap && airLeft > FarFall ? 1f : 0f, dt / 0.25f);
            float startLen = d.Clips.TryGetValue("jump_start", out int s) ? Length(s) : 0f;
            if (leap)
            {
                float pace = new Vector2(velocity.X, velocity.Z).Length();
                strideW = velocity.Y < 0f && pace > LeapPace
                    ? (1f - farW) * RelicEngine.Core.MathUtil.SmoothStep(Math.Clamp(1f - airLeft / StrideTime, 0f, 1f)) : 0f;
                if (strideW > 0f)
                {
                    string run = RunOutOfLeap(pace);
                    if (d.Clips.TryGetValue(run, out int r)) Add(run, (phase + d.Mid[r]) * Length(r), true, strideW);
                    else strideW = 0f;
                }
                Add("run_jump", leapP * (Length(d.Clips["run_jump"]) - LeapTail), false, 1f - farW - strideW, leapMirror);
                Add("jump", airT, true, farW);
                clip = farW < 0.5f ? "run_jump" : "jump";
            }
            else if (jumped && airT < startLen) { Add("jump_start", airT, false, 1f - reach); clip = "jump_start"; }
            else { Add("jump", jumped ? airT - startLen : airT, true, 1f - reach); clip = "jump"; }
            if (reach > 0f) Add("land", 0f, false, reach);
        }
        else
        {
            bool gun = aim != null && d.Clips.ContainsKey("rifle_aim");
            // Stepping (side-stepping along cover; walking, backing up or side-stepping while aiming): the clip as made at
            // the time the body's travel has reached in it (he's moved by the clip's own pace: StepPace), so its planted
            // foot stays put; a diagonal blends two (in step); setting off and stopping, eased from and into the stance.
            if (steps != null)
            {
                float sum = 0f;
                foreach (var st in steps)
                {
                    var (name, way) = StepClip(st.Clip);
                    Add(name, st.T * way, true, st.W);
                    sum += st.W;
                }
                idleT += dt;
                if (sum < 1f) Add(gun ? GunGait[0].Name : PlayerGait[0].Name, idleT, true, 1f - sum);
                clip = steps.MaxBy(s => s.W).Clip;
            }
            else Gait(crouched ? CrouchGait : gun ? GunGait : PlayerGait, new Vector2(velocity.X, velocity.Z).Length(), dt);
            bool running = new Vector2(velocity.X, velocity.Z).Length() > LeapPace;
            float landFor = running ? LandRunTime : LandTime;
            if (landT >= 0f && landT < landFor)
            {
                landT += dt;
                // (as much of it as he fell: a jump on the flat, about 10 m/s, all of it; a hop down, hardly any)
                float share = (running ? LandRunWeight : LandWeight) * Math.Clamp((fallSpeed - 3f) / 6f, 0f, 1f) * MathF.Max(0f, 1f - landT / landFor);
                Add("land", landT, false, sumW * share / (1f - share));
            }
        }
        Blend(dt);
        SnapshotRaw();   // ShowRawClip: the clips as made
        layer = "";
        if (d.Toes.Length == 2) footReach = lastT[d.Hips].Y - MathF.Min(lastT[d.Toes[0]].Y, lastT[d.Toes[1]].Y);
        if (reloading)
        {
            // As made, set on the legs' lower spine (no aim bend: he looks at the gun); the fade (Begin) eases in and out.
            heldModel = null; heldBone = d.GunP;
            Vector3 baseT = lastT[d.Spine1];
            Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
            Add("pistol_reload", reload * Length(d.Clips["pistol_reload"]), false, 1f);
            Vector3 shift = baseT - d.SumT[d.Spine1] / sumW;
            for (int b = 0; b < d.Bones; b++)
                if (d.Upper[b]) { lastT[b] = d.SumT[b] / sumW + shift; lastR[b] = Quaternion.Normalize(d.SumR[b]); }
            SnapshotRaw();
            FadeFrom(Math.Clamp(fadeT / Fade, 0f, 1f), d.Upper);
            layer = "pistol_reload";
        }
        else if (aim is { } a && d.Clips.ContainsKey(hold))
        {
            // The stance clip's upper body, as recorded against the character's facing, set on the legs' lower spine.
            var (baseT, baseR) = (lastT[d.Spine1], lastR[d.Spine1]);
            Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
            holdT += dt;
            Add(hold, holdT, true, 1f);
            Vector3 shift = baseT - d.SumT[d.Spine1] / sumW;
            for (int b = 0; b < d.Bones; b++)
                if (d.Upper[b]) { lastT[b] = d.SumT[b] / sumW + shift; lastR[b] = Quaternion.Normalize(d.SumR[b]); }
            SnapshotRaw();   // ShowRawClip: the clips as made
            // Bend at the chest until the line from the chest to the right hand points along aim (up, down, a little aside).
            Vector3 want = Vector3.Normalize(Vector3.Transform(a, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)));
            // Turn so the gun points along aim: a pistol lies along the right hand, a rifle along the line from the right
            // fist to the left; no fingers: the chest-to-hand line.
            // A rifle's chest bend is just aim's tilt from level ahead: its arms are placed by ShoulderRifle.
            bool rifle = hold == "rifle_aim" && d.FistL.Length > 0 && d.FistR.Length > 0;
            bool fitted = rifle ? d.GunR >= 0 && d.GunL >= 0 : d.GunP >= 0;   // the gun where the Roblox game's grip fit put it
            Vector3 pivot = lastT[d.Chest];
            Vector3 has = rifle ? Vector3.UnitZ
                        : fitted ? Vector3.Transform(Vector3.UnitZ, lastR[d.GunP])   // the CZ's barrel, in the clip's hand
                        : d.MiddleR >= 0 ? lastT[d.MiddleR] - lastT[d.HandR] : lastT[d.HandR] - pivot;
            Quaternion q = FromTo(Vector3.Normalize(has), want);
            float bend = 2f * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0f, 1f)), most = 45f * MathF.PI / 180f;
            if (bend > most) q = Quaternion.Slerp(Quaternion.Identity, q, most / bend);   // past that the feet turn, not the spine
            // The chest takes some of it, the arms the rest at the shoulders: all in the chest, aiming 20 degrees down
            // folded him over with his head in his chest.
            Quaternion qc = Quaternion.Slerp(Quaternion.Identity, q, 0.4f);
            for (int b = 0; b < d.Bones; b++)
                if (d.InChest[b]) { lastT[b] = pivot + Vector3.Transform(lastT[b] - pivot, qc); lastR[b] = Quaternion.Normalize(qc * lastR[b]); }
            if (rifle && fitted) ShoulderFitted(want, sinceShot);
            else if (rifle) ShoulderRifle(want);
            else
            {
                Vector3 shoulders = (lastT[d.ArmR] + lastT[d.ArmL]) * 0.5f;
                Quaternion qa = q * Quaternion.Inverse(qc);
                for (int b = 0; b < d.Bones; b++)
                    if (d.InArm[b]) { lastT[b] = shoulders + Vector3.Transform(lastT[b] - shoulders, qa); lastR[b] = Quaternion.Normalize(qa * lastR[b]); }
            }
            // The cross-fade into the stance (Begin) starts from the pose last drawn (Blend already faded the legs).
            float into = Math.Clamp(fadeT / Fade, 0f, 1f);
            FadeFrom(into, d.Upper);
            layer = hold;
            heldBone = fitted ? (rifle ? d.GunR : d.GunP) : -1;
            if (fitted) { heldModel = null; TriggerFinger(rifle, move: false); }   // as the Roblox game held them: fit23 lays the index across the AK's trigger, fit3 rests it along the CZ's frame (the trigger is too close to that knuckle to curl onto)
            else Grip(hold == "rifle_aim");
        }
        else if (upper != null && d.Clips.ContainsKey(upper))
        {
            // An upper-body layer with no gun (a leap between holds: the arms stay on the hang, reaching for the next
            // hold, over the legs' push-off and air clip): the clip's upper body set on the legs' lower spine, as made.
            heldModel = null; heldBone = -1;
            Vector3 baseT = lastT[d.Spine1];
            Array.Clear(d.SumT); Array.Clear(d.SumR); sumW = 0f;
            holdT += dt;
            Add(upper, holdT, true, 1f);
            Vector3 shift = baseT - d.SumT[d.Spine1] / sumW;
            for (int b = 0; b < d.Bones; b++)
                if (d.Upper[b]) { lastT[b] = d.SumT[b] / sumW + shift; lastR[b] = Quaternion.Normalize(d.SumR[b]); }
            FadeFrom(Math.Clamp(fadeT / Fade, 0f, 1f), d.Upper);
            layer = upper;
        }
        else { heldModel = null; heldBone = -1; }
        Render(feet, yaw, Color.White, GameSettings.CharacterRim);
        // scenarios: player.full.gripErr, how far the left wrist ended from where fit23 holds the AK in the right hand from
        // it (after every limit), and gripTurn, how far it is turned off that (degrees)
        if (heldBone == d.GunR && d.GunR >= 0)
        {
            // (against where ShoulderFitted put it: fit23's hand, slid to the handguard's middle and turned on its palm)
            gripErr = Vector3.Distance(lastT[d.HandL], supportWant.Wrist);
            Quaternion off = supportWant.Rot * Quaternion.Inverse(lastR[d.HandL]);
            gripTurn = 2f * MathF.Acos(Math.Clamp(MathF.Abs(off.W), 0f, 1f)) * 180f / MathF.PI;
            // scenarios: which way each palm faces on the AK (its plane: wrist, index and pinky knuckles; mirrored
            // for the left hand), against the gun's up and left. A support hand cups the handguard from below:
            // palmUpL near 1. The right hand closes round the grip from its right: palmLeftR near 1.
            Vector3 up = Vector3.Transform(Vector3.UnitY, lastR[d.GunR]), left = Vector3.Transform(Vector3.UnitX, lastR[d.GunR]);
            Vector3 Palm(int hand, int side)
            {
                var k = d.Knuckles[side];
                if (k.Index1 < 0 || k.Pinky1 < 0) return Vector3.Zero;
                Vector3 n = Vector3.Cross(lastT[k.Index1] - lastT[hand], lastT[k.Pinky1] - lastT[hand]) * (side == 1 ? 1f : -1f);
                return n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.Zero;
            }
            Vector3 pl = Palm(d.HandL, 0), pr = Palm(d.HandR, 1);
            palmUpL = Vector3.Dot(pl, up); palmLeftL = Vector3.Dot(pl, left);
            palmUpR = Vector3.Dot(pr, up); palmLeftR = Vector3.Dot(pr, left);
            // ...where the support knuckles sit along the gun (m from its back end: the handguard is 0.50-0.66), and
            // how far the left wrist bends (forearm against the hand's line to its middle knuckle, degrees)
            if (d.FistL.Length > 0)
                supportAlong = Vector3.Dot(Mean(d.FistL) - lastT[d.GunR], Vector3.Transform(Vector3.UnitZ, lastR[d.GunR]));
            int midL = d.Knuckles[0].Middle1, foreL = d.ForearmHand[0].Forearm;
            if (midL >= 0 && foreL >= 0)
                wristBendL = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(lastT[d.HandL] - lastT[foreL]),
                    Vector3.Normalize(lastT[midL] - lastT[d.HandL])), -1f, 1f)) * 180f / MathF.PI;
        }
    }
    float palmUpL, palmLeftL, palmUpR, palmLeftR, supportAlong, wristBendL;

    int heldBone = -1;   // the gun bone holding the gun this frame (fitted models), or -1
    float gripErr, gripTurn, reachShortL, reachShortR;   // scenarios: how far each wrist stopped short of where the fit wants it (m)

    /// <summary>
    /// The AK shouldered the way the Roblox game does it (MocapBody.lua shoulderRifle), with the hands from its grip fit
    /// (fit23): the chest bladed 30 degrees over two spine bones, the head turned back to the front; the butt in the
    /// right shoulder's pocket (0.38 studs in front of the joint, the body's depth there), the barrel along aim, kicked
    /// up and back after a shot; each hand where the fit holds the gun from it (its gun bone), the arms reaching there
    /// by two-bone IK, the right elbow down and out, the left under the handguard. The fingers are the fit's, in the clip.
    /// </summary>
    void ShoulderFitted(Vector3 want, float sinceShot)
    {
        const float S = 2.7277f, Deg = MathF.PI / 180f;   // studs per metre on this body
        if (d.Spine2 >= 0 && d.Neck >= 0)
        {
            Quaternion half = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -15f * Deg);   // toward his right
            Turn(d.Spine2, half, lastT[d.Spine2]);
            Turn(d.Chest, half, lastT[d.Chest]);
            Turn(d.Neck, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 30f * Deg), lastT[d.Neck]);
        }
        Vector3 shR = lastT[d.ArmR], shL = lastT[d.ArmL];
        Vector3 inward = Flat(lastT[d.Chest] - shR, Vector3.UnitX), fwd = Flat(Vector3.Cross(Vector3.UnitY, shR - shL), Vector3.UnitZ);
        float kick = sinceShot < 0.5f ? MathF.Exp(-sinceShot / 0.06f) : 0f;
        Vector3 upW = Vector3.UnitY - want * want.Y;
        upW = upW.LengthSquared() > 1e-6f ? Vector3.Normalize(upW) : Vector3.UnitZ;
        Vector3 along = Vector3.Normalize(want + upW * MathF.Tan(3.5f * Deg * kick));
        Vector3 pocket = shR + (inward * 0.12f - Vector3.UnitY * 0.1f + fwd * 0.38f - along * 0.06f * kick) / S;
        Quaternion gun = GunFrame(along);
        Vector3 back = pocket - Vector3.Transform(GunModels.RifleButt, gun);
        Vector3 right = Vector3.Cross(along, Vector3.UnitY);
        right = right.LengthSquared() > 1e-8f ? Vector3.Normalize(right) : -Vector3.UnitX;
        foreach (var (upper, fore, hand, fit, pole) in new[]
                 { (d.ArmR, d.ForearmHand[1].Forearm, d.HandR, d.GunInHand[0], right - along * 0.6f - Vector3.UnitY * 0.35f),
                   (d.ArmL, d.ForearmHand[0].Forearm, d.HandL, d.GunInHand[1], -Vector3.UnitY - right * 0.4f) })
        {
            Quaternion handRot = Quaternion.Normalize(gun * Quaternion.Inverse(fit.Q));
            Vector3 wrist = back - Vector3.Transform(fit.T, handRot);
            // The support hand holds the gun where gun_rifle.L puts it (build_roblox_body.py: fit23's hand slid to the
            // handguard's middle and turned on its palm to run on from the forearm, its fingers fitted round the gun
            // there); the elbow hangs down and out under the gun.
            supportWant = hand == d.HandL ? (wrist, handRot) : supportWant;
            Reach(upper, fore, hand, wrist, pole);
            if (hand == d.HandL) reachShortL = Vector3.Distance(lastT[hand], wrist); else reachShortR = Vector3.Distance(lastT[hand], wrist);
            // The forearm rolls the hand over (pronation): all of the hand's roll about the forearm goes into it, so the
            // wrist only bends (a wrist rolled past its range was cut back and turned the hand off the gun).
            Vector3 axis = lastT[hand] - lastT[fore];
            if (axis.LengthSquared() > 1e-8f)
            {
                axis = Vector3.Normalize(axis);
                Quaternion straight = lastR[fore] * Quaternion.Inverse(d.BindRot[fore]) * d.BindRot[hand];
                Quaternion turn = handRot * Quaternion.Inverse(straight);
                var twist = new Quaternion(axis * Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
                if (twist.LengthSquared() > 1e-10f) Turn(fore, Quaternion.Normalize(twist), lastT[fore]);
            }
            Turn(hand, Quaternion.Normalize(handRot * Quaternion.Inverse(lastR[hand])), lastT[hand]);
        }
    }

    (Vector3 Wrist, Quaternion Rot) supportWant;   // where ShoulderFitted wants the left hand (gripErr / gripTurn measure it)

    static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.Y = 0f;
        return v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : fallback;
    }

    /// <summary>The right index fingertip onto the held gun's trigger (move: bend it there; else only measure how far
    /// it is, for scenarios: player.full.triggerReach).</summary>
    void TriggerFinger(bool rifle, bool move)
    {
        if (d.Index1 < 0 || d.Index2 < 0 || d.Index3 < 0 || heldBone < 0) return;
        Quaternion g = lastR[heldBone];
        Vector3 target = lastT[heldBone] + Vector3.Transform(rifle ? GunModels.RifleTrigger : GunModels.PistolTrigger, g);
        Vector3 along = Vector3.Transform(Vector3.UnitZ, g);
        if (move) BendIndexTo(target, along, crease: true);
        // fit23 lays the finger across the trigger, in the crease of its middle and end bones (the end bone's head)
        triggerReach = Vector3.Distance(lastT[d.Index3], target);
    }

    string layer = "";   // scenarios: player.full.layer ("pistol_aim" / "rifle_aim" with a gun out)
    (Vector3 Back, Vector3 Aim)? heldModel;
    float triggerReach;   // scenarios: player.full.triggerReach, how far the index fingertip ended from the trigger (m)

    /// <summary>The gun held, in the world, as last drawn: its back end and the way it points (GunModels' placing).</summary>
    public (Vector3 Back, Vector3 Aim)? HeldGun
    {
        get
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw);
            if (heldBone >= 0)   // where the hand that holds it has it, after every limit (the gun stays in the fist)
                return (lastFeet + Vector3.Transform(lastT[heldBone], turn), Vector3.Transform(Vector3.Transform(Vector3.UnitZ, lastR[heldBone]), turn));
            if (heldModel is not { } g) return null;
            return (lastFeet + Vector3.Transform(g.Back, turn), Vector3.Transform(g.Aim, turn));
        }
    }

    /// <summary>The held gun's up (the fit can cant it a little in the hand); null when GunModels' level up is right.</summary>
    public Vector3? HeldUp => heldBone >= 0
        ? Vector3.Transform(Vector3.Transform(Vector3.UnitY, lastR[heldBone]), Quaternion.CreateFromAxisAngle(Vector3.UnitY, lastYaw))
        : null;

    /// <summary>
    /// A rifle shouldered: the stock in the right shoulder's pocket, the barrel along aim. The only rifle mocap is a
    /// low carry, and turning those arms to aim folded the right forearm across the chest with the elbow in a twisted
    /// V. So the gun goes where a shooter puts it, each hand keeps its mocap grip on it (moved with the gun), and the
    /// arms reach there by two-bone IK: the right elbow down and a little out, the left under the handguard.
    /// </summary>
    void ShoulderRifle(Vector3 along1)
    {
        Vector3 rF = Mean(d.FistR), lF = Mean(d.FistL);
        if (Vector3.DistanceSquared(rF, lF) < 1e-6f) return;
        Vector3 along0 = Vector3.Normalize(lF - rF);
        Vector3 b0 = rF - GunModels.RifleHands(Vector3.Zero, along0).Right;            // where the carry has the stock
        Vector3 inward = lastT[d.Chest] - lastT[d.ArmR]; inward.Y = 0f;
        inward = inward.LengthSquared() > 1e-8f ? Vector3.Normalize(inward) : Vector3.UnitX;
        Vector3 b1 = lastT[d.ArmR] + inward * 0.05f - Vector3.UnitY * 0.03f;           // the shoulder's pocket
        Quaternion move = GunFrame(along1) * Quaternion.Inverse(GunFrame(along0));
        Vector3 right = Vector3.Cross(along1, Vector3.UnitY);
        right = right.LengthSquared() > 1e-8f ? Vector3.Normalize(right) : -Vector3.UnitX;
        // Each hand held the way a shooter grips a rifle, its fingers still the mocap's: the right with its knuckles
        // forward and a touch down, index on top (the carry clip's hand pointed down the grip, flexed 90 degrees, and
        // folded at the wrist however the arm reached it); the left under the handguard, palm up, fingers wrapping up
        // the far side, index forward. The fist goes on its hold, the arm reaches the wrist that puts it there, the
        // right elbow down and out behind the grip, the left under the handguard.
        Vector3 up1 = Vector3.UnitY - along1 * along1.Y;
        up1 = up1.LengthSquared() > 1e-6f ? Vector3.Normalize(up1) : Vector3.UnitZ;
        var (holdR, holdL) = GunModels.RifleHands(b1, along1);
        foreach (var (upper, fore, hand, fist, side, hold, axis, thumbSide, pole) in new[]
                 { (d.ArmR, d.ForearmHand[1].Forearm, d.HandR, d.FistR, 1, holdR, along1 + up1 * 0.1f, up1, right - along1 * 0.6f - Vector3.UnitY * 0.35f),
                   (d.ArmL, d.ForearmHand[0].Forearm, d.HandL, d.FistL, 0, holdL, right * 0.8f + along1 * 0.4f + up1 * 0.2f, along1, -Vector3.UnitY - right * 0.4f) })
        {
            var (index1, middle1, pinky1) = d.Knuckles[side];
            Quaternion grip;
            if (index1 >= 0 && middle1 >= 0 && pinky1 >= 0)
                grip = Quaternion.Normalize(SkinnedBody.FrameToFrame(d.BindPos[middle1] - d.BindPos[hand], d.BindPos[index1] - d.BindPos[pinky1],
                                                                     Vector3.Normalize(axis), thumbSide) * d.BindRot[hand]);
            else grip = Quaternion.Normalize(move * lastR[hand]);
            Vector3 fistFromWrist = Vector3.Transform(Mean(fist) - lastT[hand], Quaternion.Inverse(lastR[hand]));
            Vector3 wrist = hold - Vector3.Transform(fistFromWrist, grip);
            Reach(upper, fore, hand, wrist, pole);
            Turn(hand, Quaternion.Normalize(grip * Quaternion.Inverse(lastR[hand])), lastT[hand]);
        }
    }

    static Quaternion GunFrame(Vector3 along)
    {
        Vector3 up = Vector3.UnitY - along * along.Y;
        up = up.LengthSquared() > 1e-6f ? Vector3.Normalize(up) : Vector3.UnitZ;
        Vector3 left = Vector3.Cross(up, along);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(left.X, left.Y, left.Z, 0f, up.X, up.Y, up.Z, 0f, along.X, along.Y, along.Z, 0f, 0f, 0f, 0f, 1f));
    }

    /// <summary>Turn a bone and everything below it by q about pivot.</summary>
    void Turn(int root, Quaternion q, Vector3 pivot)
    {
        foreach (int b in d.Below[root]) { lastT[b] = pivot + Vector3.Transform(lastT[b] - pivot, q); lastR[b] = Quaternion.Normalize(q * lastR[b]); }
    }

    /// <summary>Two-bone IK: bend the upper bone and the one below it so the third's head lands on target, the
    /// middle joint toward pole.</summary>
    void Reach(int upper, int lower, int end, Vector3 target, Vector3 pole)
    {
        Vector3 a = lastT[upper], b = lastT[lower], c = lastT[end];
        float l1 = Vector3.Distance(a, b), l2 = Vector3.Distance(b, c);
        Vector3 to = target - a;
        float dist = Math.Clamp(to.Length(), MathF.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);
        Vector3 u = Vector3.Normalize(to);
        Vector3 pv = pole - u * Vector3.Dot(pole, u);
        pv = pv.LengthSquared() > 1e-8f ? Vector3.Normalize(pv) : -Vector3.UnitY;
        float cosA = Math.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
        Vector3 b2 = a + u * (l1 * cosA) + pv * (l1 * MathF.Sqrt(1f - cosA * cosA)), c2 = a + u * dist;
        Turn(upper, FromTo(Vector3.Normalize(b - a), Vector3.Normalize(b2 - a)), a);
        Turn(lower, FromTo(Vector3.Normalize(lastT[end] - b2), Vector3.Normalize(c2 - b2)), b2);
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
        BendIndexTo(GunModels.Trigger(back, along, rifle), along);
    }

    /// <summary>Two-joint reach: the knuckle and the middle joint bend so the fingertip lands on the trigger's face, the
    /// middle joint kept forward (toward the muzzle, `along`) the way a finger curls round a trigger.</summary>
    void BendIndexTo(Vector3 target, Vector3 along, bool crease = false)
    {
        Vector3 a = lastT[d.Index1], b = lastT[d.Index2], c = lastT[d.Index3];
        Vector3 tip = crease ? c : c + (c - b) * 0.9f;   // crease: the trigger in the bend of the middle and end bones (fit23's way)
        float l1 = Vector3.Distance(a, b), l2 = Vector3.Distance(b, tip);
        Vector3 to = target - a;
        // The middle joint bends 100 degrees at most: a trigger closer than that, the fingertip stops short of it.
        float closest = MathF.Sqrt(l1 * l1 + l2 * l2 - 2f * l1 * l2 * MathF.Cos(80f * MathF.PI / 180f));
        float dist = Math.Clamp(to.Length(), closest, l1 + l2 - 1e-4f);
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
        Begin(loop ?? "gait", feet, yaw);
        if (loop != null) { loopT += dt; Add(loop, loopT, true, 1f); clip = loop; }
        else Gait(gait, speed, dt);
        Blend(dt);
        SnapshotRaw();   // ShowRawClip: the clips as made
        if (aimWeight > 0f && d.FistR.Length > 0 && d.FistL.Length > 0)
        {
            // Raising the rifle to shoot: from the clip's carry into the shouldered hold (ShoulderRifle), joint by joint.
            Vector3 want = Vector3.Normalize(Vector3.Transform(aim, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw)));
            Array.Copy(lastT, carryT, d.Bones); Array.Copy(lastR, carryR, d.Bones);
            ShoulderRifle(want);
            FadeFrom(Math.Clamp(aimWeight, 0f, 1f), d.InArm, carryT, carryR);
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
        Begin("posed", feet, yaw);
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
        FadeFrom(into);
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
