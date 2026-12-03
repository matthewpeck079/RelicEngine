using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The guns characters hold (Player, Enemy) and where the hands and the trigger finger go on them. A gun is placed by
/// its back end and the way it points. Real models in working pieces (Content/Models/Guns, Art/build_guns.py; the CZ 75 from a\n/// CC-BY Sketchfab model, Art/downloads/sketchfab/CREDITS.md): the
/// pistol's slide rides back on each shot and locks back empty, the AK's bolt carrier and charging handle ride back,
/// the trigger moves when pulled. Without the models it falls back to the primitive shapes.
/// </summary>
public static class GunModels
{
    public const float RifleLength = 0.88f, PistolLength = 0.183f;   // the pistol: a CZ 75 (Art/build_guns.py), back of the slide to the muzzle
    public const float SlideTravel = 0.04f, BoltTravel = 0.10f, TriggerTravel = 0.004f;   // metres back
    static readonly Color Metal = new((byte)45, (byte)47, (byte)50, (byte)255);
    static readonly Color Wood = new((byte)105, (byte)70, (byte)40, (byte)255);

    /// <summary>Under the gun, square to the way it points.</summary>
    static Vector3 Down(Vector3 aim)
    {
        Vector3 d = -Vector3.UnitY + aim * aim.Y;
        return d.LengthSquared() > 1e-4f ? Vector3.Normalize(d) : Vector3.UnitZ;
    }

    /// <summary>Rifle hands: the right round the pistol grip, the left under the lower handguard.</summary>
    public static (Vector3 Right, Vector3 Left) RifleHands(Vector3 butt, Vector3 aim)
    {
        Vector3 down = Down(aim);
        return (butt + aim * 0.24f + down * 0.085f, butt + aim * 0.60f + down * 0.035f);   // the right low on the grip: the trigger in reach
    }

    /// <summary>Pistol hands: the right round the grip, the left cupped under and around it.</summary>
    public static (Vector3 Right, Vector3 Left) PistolHands(Vector3 back, Vector3 aim, Vector3 right)
    {
        Vector3 grip = back + aim * 0.02f + Down(aim) * 0.065f;
        return (grip, grip - right * 0.045f + Down(aim) * 0.02f + aim * 0.01f);
    }

    /// <summary>The face of the trigger, inside the guard: where the trigger finger's tip goes.</summary>
    public static Vector3 Trigger(Vector3 back, Vector3 aim, bool rifle)
        => back + aim * (rifle ? 0.321f : 0.077f) + Down(aim) * (rifle ? 0.056f : 0.037f);

    public static void DrawRifle(Vector3 butt, Vector3 aim, float bolt = 0f, float trigger = 0f)
    {
        if (DrawParts(butt, aim, ("ak_body", 0f), ("ak_mag", 0f), ("ak_bolt", bolt * BoltTravel), ("ak_trigger", trigger * TriggerTravel))) return;
        Vector3 down = Down(aim);
        Vector3 At(float along) => butt + aim * along;
        DrawCylinderEx(At(0f) + down * 0.03f, At(0.25f), 0.05f, 0.032f, 6, Wood);                     // stock
        DrawCylinderEx(At(0.25f), At(0.52f), 0.042f, 0.042f, 6, Metal);                               // receiver
        DrawCylinderEx(At(0.38f), At(0.38f) + down * 0.17f + aim * 0.04f, 0.025f, 0.022f, 5, Metal);  // magazine
        DrawCylinderEx(At(0.52f), At(0.7f), 0.032f, 0.03f, 6, Wood);                                  // handguard
        DrawCylinderEx(At(0.52f), At(RifleLength), 0.014f, 0.014f, 5, Metal);                         // barrel
    }

    public static void DrawPistol(Vector3 back, Vector3 aim, float slide = 0f, float trigger = 0f)
    {
        if (DrawParts(back, aim, ("pistol_frame", 0f), ("pistol_mag", 0f), ("pistol_slide", slide * SlideTravel), ("pistol_trigger", trigger * TriggerTravel))) return;
        Vector3 down = Down(aim);
        DrawCylinderEx(back, back + aim * PistolLength, 0.024f, 0.022f, 6, Metal);                     // slide
        DrawCylinderEx(back + aim * 0.05f, back + down * 0.1f - aim * 0.01f, 0.019f, 0.017f, 5, Metal); // grip
    }

    // ---------------------------------------------------------------- the models
    static readonly Dictionary<string, Model?> parts = new();

    static Model? Part(string name)
    {
        if (parts.TryGetValue(name, out var m)) return m;
        string path = ModelLibrary.PathFor(Path.Combine("Guns", name));
        Model? model = null;
        if (File.Exists(path) && IsWindowReady())
        {
            Model loaded = LoadModel(path);
            if (loaded.MeshCount > 0) { SkinnedBody.PrepareMaterials(loaded); model = loaded; }
        }
        return parts[name] = model;
    }

    /// <summary>Each part placed in gun space (back end at the origin, barrel +Z, up +Y), moved back by its own amount.</summary>
    static bool DrawParts(Vector3 back, Vector3 aim, params (string Name, float Back)[] list)
    {
        foreach (var (name, _) in list) if (Part(name) == null) return false;
        Vector3 up = -Down(aim), left = Vector3.Cross(up, aim);
        var basis = new Matrix4x4(left.X, left.Y, left.Z, 0f, up.X, up.Y, up.Z, 0f, aim.X, aim.Y, aim.Z, 0f, 0f, 0f, 0f, 1f);
        Matrix4x4 place = Raymath.MatrixMultiply(Raymath.QuaternionToMatrix(Quaternion.CreateFromRotationMatrix(basis)),
                                                 Raymath.MatrixTranslate(back.X, back.Y, back.Z));
        ModelShading.SetSurface(Surface.None);
        foreach (var (name, by) in list)
        {
            Model m = Part(name)!.Value;
            Matrix4x4 t = Raymath.MatrixMultiply(Raymath.MatrixMultiply(m.Transform, Raymath.MatrixTranslate(0f, 0f, -by)), place);
            unsafe { for (int i = 0; i < m.MeshCount; i++) DrawMesh(m.Meshes[i], m.Materials[m.MeshMaterial[i]], t); }
        }
        return true;
    }
}
