using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// A modelled, skinned character (.glb from Art/build_explorer.py) bent to whatever pose the
/// CharacterRig worked out. No animation files: each frame the rig's joints are written into the
/// model's one-frame animation and raylib skins the mesh to it.
/// Falls back to the rig's own capsule drawing if the model is missing.
/// </summary>
public sealed unsafe class SkinnedBody
{
    internal static readonly string[] BoneNames =
    {
        "hips", "spine", "head", "upperarm_R", "forearm_R", "upperarm_L", "forearm_L",
        "thigh_R", "shin_R", "foot_R", "thigh_L", "shin_L", "foot_L",
    };

    readonly Model model;
    readonly ModelAnimation* anims;
    readonly int animCount;
    readonly int[] index;                  // RigBone -> the model's bone index
    readonly Quaternion[] bindRotation;    // the model's own bind rotations
    readonly Vector3[] bindDir, bindSide;  // our frames for the bind pose
    public bool Ok { get; }

    static readonly Dictionary<string, SkinnedBody?> cache = new();

    /// <summary>The shared body for a model name (one per kind of character); null if it can't be used.</summary>
    public static SkinnedBody? Get(string name)
    {
        if (cache.TryGetValue(name, out var b)) return b;
        string path = ModelLibrary.PathFor(name);
        SkinnedBody? body = null;
        using var _ = RelicEngine.Core.Profiler.Measure("load: skinned bodies");
        if (File.Exists(path))
        {
            body = new SkinnedBody(path);
            if (!body.Ok) body = null;
        }
        cache[name] = body;
        return body;
    }

    SkinnedBody(string path)
    {
        model = LoadModel(path);
        int count = 0;
        anims = LoadModelAnimations(path, ref count);
        animCount = count;
        index = new int[BoneNames.Length];
        bindRotation = new Quaternion[BoneNames.Length];
        bindDir = new Vector3[BoneNames.Length];
        bindSide = new Vector3[BoneNames.Length];
        if (model.MeshCount == 0 || model.BoneCount == 0 || anims == null || animCount == 0 || anims[0].FrameCount == 0) return;

        for (int b = 0; b < BoneNames.Length; b++)
        {
            index[b] = -1;
            for (int i = 0; i < model.BoneCount; i++)
                if (new string(model.Bones[i].Name) == BoneNames[b]) index[b] = i;
            if (index[b] < 0) return;
        }

        PrepareMaterials(model);

        var bindPose = new Transform[BoneNames.Length];
        for (int b = 0; b < BoneNames.Length; b++) bindPose[b] = model.BindPose[index[b]];
        BindFrames(bindPose, bindRotation, bindDir, bindSide);
        Ok = true;
    }

    /// <summary>Our shader on every material, and mipmaps, as ModelLibrary gives every model picture (without them a
    /// photo-textured body sparkles at a distance). Shared with FullBody.</summary>
    internal static void PrepareMaterials(Model model)
    {
        for (int i = 0; i < model.MaterialCount; i++)
        {
            model.Materials[i].Shader = ModelShading.Shader;
            Texture2D tex = model.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Texture;
            if (tex.Id > 1 && tex.Mipmaps <= 1)
            {
                GenTextureMipmaps(ref tex);
                model.Materials[i].Maps[(int)MaterialMapIndex.Albedo].Texture = tex;
            }
            SetTextureFilter(tex, TextureFilter.Trilinear);
        }
    }

    /// <summary>
    /// Our idea of each bone in the bind pose (the model faces +Z, its right is -X), from the bind transforms in
    /// RigBone order. Shared with AnimationClips, which turns a clip's bone turns back into directions with it.
    /// </summary>
    internal static void BindFrames(Transform[] bind, Quaternion[] rotation, Vector3[] dir, Vector3[] side)
    {
        Vector3 Head(RigBone b) => bind[(int)b].Translation;
        var right = -Vector3.UnitX;
        for (int b = 0; b < BoneNames.Length; b++) rotation[b] = bind[b].Rotation;
        void Set(RigBone b, Vector3 d, Vector3 s) { dir[(int)b] = Vector3.Normalize(d); side[(int)b] = s; }
        Set(RigBone.Hips, Vector3.UnitY, Head(RigBone.ThighR) - Head(RigBone.ThighL));
        Set(RigBone.Spine, Vector3.UnitY, right);
        Set(RigBone.Head, Vector3.UnitY, right);
        Set(RigBone.UpperArmR, Head(RigBone.ForearmR) - Head(RigBone.UpperArmR), right);
        Set(RigBone.ForearmR, Head(RigBone.ForearmR) - Head(RigBone.UpperArmR), right);
        Set(RigBone.UpperArmL, Head(RigBone.ForearmL) - Head(RigBone.UpperArmL), right);
        Set(RigBone.ForearmL, Head(RigBone.ForearmL) - Head(RigBone.UpperArmL), right);
        Set(RigBone.ThighR, Head(RigBone.ShinR) - Head(RigBone.ThighR), -right);
        Set(RigBone.ShinR, Head(RigBone.FootR) - Head(RigBone.ShinR), -right);
        Set(RigBone.ThighL, Head(RigBone.ShinL) - Head(RigBone.ThighL), -right);
        Set(RigBone.ShinL, Head(RigBone.FootL) - Head(RigBone.ShinL), -right);
        Set(RigBone.FootR, new Vector3(0f, -0.03f, 0.166f), -right);
        Set(RigBone.FootL, new Vector3(0f, -0.03f, 0.166f), -right);
    }

    /// <summary>Pose the model like the rig and draw it, lit like the rest of the world.</summary>
    public void Draw(CharacterRig rig)
    {
        Transform* pose = anims[0].FramePoses[0];
        for (int b = 0; b < BoneNames.Length; b++)
        {
            BoneFrame f = rig.Frame((RigBone)b);
            Quaternion delta = FrameToFrame(bindDir[b], bindSide[b], f.Dir, f.Side);
            int i = index[b];
            pose[i].Translation = f.Head;
            pose[i].Rotation = Quaternion.Normalize(delta * bindRotation[b]);
            pose[i].Scale = Vector3.One;
        }
        UpdateModelAnimation(model, anims[0], 0);

        Rlgl.DisableBackfaceCulling();
        ModelShading.SetSurface(Surface.None);
        ModelShading.SetRim(GameSettings.CharacterRim);
        DrawModel(model, Vector3.Zero, 1f, Color.White);
        ModelShading.SetRim(0f);
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>The rotation taking one (direction, side) frame to another.</summary>
    internal static Quaternion FrameToFrame(Vector3 dir0, Vector3 side0, Vector3 dir1, Vector3 side1)
    {
        dir0 = SafeNormalize(dir0, Vector3.UnitY);
        dir1 = SafeNormalize(dir1, dir0);
        side0 = SafeNormalize(side0 - dir0 * Vector3.Dot(side0, dir0), Perpendicular(dir0));
        side1 = side1 - dir1 * Vector3.Dot(side1, dir1);
        Quaternion q1 = FromTo(dir0, dir1);
        if (side1.LengthSquared() < 1e-8f) return q1;     // no hinge to go by: just point the bone
        side1 = Vector3.Normalize(side1);
        Vector3 s = Vector3.Transform(side0, q1);
        float angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(s, side1), dir1), Vector3.Dot(s, side1));
        return Quaternion.Concatenate(q1, Quaternion.CreateFromAxisAngle(dir1, angle));
    }

    static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        float d = Vector3.Dot(a, b);
        if (d < -0.9999f) return Quaternion.CreateFromAxisAngle(Perpendicular(a), MathF.PI);
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1f + d));
    }

    static Vector3 Perpendicular(Vector3 v)
        => Vector3.Normalize(MathF.Abs(v.X) < 0.9f ? Vector3.Cross(v, Vector3.UnitX) : Vector3.Cross(v, Vector3.UnitY));

    static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
        => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : fallback;
}
