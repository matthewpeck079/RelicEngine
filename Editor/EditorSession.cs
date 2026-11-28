using System.Numerics;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>What clicking in the 3D view does.</summary>
public enum Tool { Select, Stamp, Erase, Draw }

/// <summary>Draw tool brushes: paint the map like drawing on squared paper.</summary>
public enum Brush { Ground, Higher, Lower, Wall, Remove }

/// <summary>
/// Everything the editor remembers while you test-play a level and come back: the level itself
/// (unsaved changes and all), the camera, undo history, selection and view settings.
/// </summary>
public static class EditorSession
{
    public static LevelData? Level;
    public static string FileName = "";
    public static bool Dirty;

    public static Vector3 CameraPosition = new(0f, 14f, -32f);   // worked out from the three below
    public static Vector3 Focus;            // the point the camera looks at and turns around
    public static float Distance = 18f;     // how far the camera is from it
    public static float Yaw;
    public static float Pitch = -0.38f;

    public static readonly List<string> Undo = new();
    public static readonly List<string> Redo = new();

    /// <summary>Everything selected; the last one is the "main" one the inspector shows.</summary>
    public static readonly List<Sel> Selection = new();

    /// <summary>The main selected thing (setting it replaces the whole selection).</summary>
    public static Sel? Selected
    {
        get => Selection.Count > 0 ? Selection[^1] : null;
        set
        {
            Selection.Clear();
            if (value is Sel s) Selection.Add(s);
        }
    }

    public static Tool Tool = Tool.Select;
    public static string StampTitle = "";

    /// <summary>Copied things (Ctrl+C), as a little level of their own.</summary>
    public static LevelData? Clipboard;
    public static Vector3 ClipboardAnchor;

    public static bool Snap = true;
    public static float SnapStep = 0.5f;
    public static bool ShowGrid = true;
    public static bool ShowCollision = true;
    public static bool ShowMap = true;            // the overview map in the corner

    /// <summary>Off (simple mode): just the bar of pictures and the bubble. On: every setting with numbers, and the list.</summary>
    public static bool Advanced;

    public static Brush Brush = Brush.Ground;
    public static int BrushSize = 1;       // 1, 2 or 3 cells across
    public static int BrushMaterial;       // TileMapData.MaterialNames
    public static bool AddSolid = true;
    public static int PaletteTab;
    public static bool FirstRun = true;
}
