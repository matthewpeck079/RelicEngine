using System.Numerics;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// Everything the editor remembers while you test-play a level and come back: the level itself
/// (unsaved changes and all), the camera, undo history, selection and view settings.
/// </summary>
public static class EditorSession
{
    public static LevelData? Level;
    public static string FileName = "";
    public static bool Dirty;

    public static Vector3 CameraPosition = new(0f, 14f, -32f);
    public static float Yaw;
    public static float Pitch = -0.38f;

    public static readonly List<string> Undo = new();
    public static readonly List<string> Redo = new();

    public static Sel? Selected;

    public static bool Snap = true;
    public static float SnapStep = 0.5f;
    public static bool ShowGrid = true;
    public static bool ShowCollision = true;
    public static bool AddSolid = true;
    public static int PaletteTab;
    public static bool FirstRun = true;
}
