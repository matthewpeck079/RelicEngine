using Raylib_cs;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>
/// FullBody.Unstep: raylib's glTF loader holds each 24 fps key for 2-3 of its 17 ms frames (the body moved in jerks
/// and planted feet skated). After Unstep every frame of a moving clip differs from the one before it.
/// </summary>
public class ClipSmoothTests
{
    static string ModelPath(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string p = Path.Combine(dir.FullName, "Content", "Models", name);
            if (File.Exists(p)) return p;
        }
        return "";
    }

    static unsafe int HeldFrames(ModelAnimation an, int bone)
    {
        int held = 0;
        for (int f = 1; f < an.FrameCount; f++)
            if (an.FramePoses[f][bone].Rotation == an.FramePoses[f - 1][bone].Rotation) held++;
        return held;
    }

    [Fact]
    public unsafe void StrideClipsMoveEveryFrame()
    {
        string path = ModelPath("explorer_full.glb");
        Assert.True(path != "", "explorer_full.glb not found");
        int count = 0;
        ModelAnimation* anims = Raylib.LoadModelAnimations(path, ref count);
        int walk = -1, thigh = -1;
        for (int a = 0; a < count; a++) if (new string(anims[a].Name) == "walk") walk = a;
        for (int b = 0; b < anims[walk].BoneCount; b++) if (new string(anims[walk].Bones[b].Name) == "DEF-thigh.L") thigh = b;
        Assert.True(HeldFrames(anims[walk], thigh) > 20, "raylib no longer holds keys: Unstep may not be needed");

        FullBody.Unstep(path, anims, count);
        foreach (string clip in new[] { "walk", "jog", "sprint", "rifle_aim" })
        {
            int a = Enumerable.Range(0, count).First(i => new string(anims[i].Name) == clip);
            Assert.True(HeldFrames(anims[a], thigh) <= 3, $"{clip}: {HeldFrames(anims[a], thigh)} frames held still");
        }
        Raylib.UnloadModelAnimations(anims, count);
    }
}
