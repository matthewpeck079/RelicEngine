using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>
/// Action-based input. Game code asks "is Jump pressed?", never "is Space pressed?",
/// so keys can be rebound in one place.
/// </summary>
public static class Input
{
    static readonly Dictionary<string, KeyboardKey[]> bindings = new();
    static readonly Dictionary<string, MouseButton[]> mouseBindings = new();

    public static bool CursorLocked { get; private set; }

    /// <summary>Background (no window) runs: never grab the real mouse.</summary>
    public static bool Headless;

    /// <summary>Self-test: actions held down / pressed this frame by a test script instead of the keyboard.</summary>
    public static readonly HashSet<string> FakeDown = new();
    static readonly HashSet<string> fakePressed = new();
    public static void FakePress(string action) => fakePressed.Add(action);
    public static void EndFakeFrame() => fakePressed.Clear();

    public static void Bind(string action, params KeyboardKey[] keys) => bindings[action] = keys;

    public static void BindMouse(string action, params MouseButton[] buttons) => mouseBindings[action] = buttons;

    public static bool IsDown(string action)
    {
        if (FakeDown.Contains(action)) return true;
        if (bindings.TryGetValue(action, out var keys))
            foreach (var k in keys)
                if (IsKeyDown(k)) return true;

        if (mouseBindings.TryGetValue(action, out var buttons))
            foreach (var b in buttons)
                if (IsMouseButtonDown(b)) return true;

        return false;
    }

    public static bool IsPressed(string action)
    {
        if (fakePressed.Contains(action)) return true;
        if (bindings.TryGetValue(action, out var keys))
            foreach (var k in keys)
                if (IsKeyPressed(k)) return true;

        if (mouseBindings.TryGetValue(action, out var buttons))
            foreach (var b in buttons)
                if (IsMouseButtonPressed(b)) return true;

        return false;
    }

    /// <summary>-1, 0 or +1 from two opposing actions.</summary>
    public static float Axis(string negative, string positive)
        => (IsDown(positive) ? 1f : 0f) - (IsDown(negative) ? 1f : 0f);

    /// <summary>2D stick from four actions, normalized so diagonals aren't faster.</summary>
    public static Vector2 Vector(string left, string right, string back, string forward)
    {
        var v = new Vector2(Axis(left, right), Axis(back, forward));
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }

    public static Vector2 MouseDelta => CursorLocked ? GetMouseDelta() : Vector2.Zero;

    public static float MouseWheel => GetMouseWheelMove();

    public static void LockCursor(bool locked)
    {
        CursorLocked = locked;
        if (Headless) return;
        if (locked) DisableCursor();
        else EnableCursor();
    }
}
