using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>
/// Action-based input. Game code asks "is Jump pressed?", never "is Space pressed?",
/// so keys can be rebound in one place.
///
/// Everything the game reads (keys, mouse, window focus, and presses from test scripts and bots) is taken once a
/// frame into one Frame, and every question is answered from it. That one Frame is what Recorder saves, and what
/// it plays back, so a replay sees exactly what the game saw. Game code must never ask raylib directly: use
/// KeyDown / KeyPressed / MouseButtonPressed / MousePosition / WindowFocused here instead.
/// </summary>
public static class Input
{
    static readonly Dictionary<string, KeyboardKey[]> bindings = new();
    static readonly Dictionary<string, MouseButton[]> mouseBindings = new();

    public static bool CursorLocked { get; private set; }

    /// <summary>Background (no window) runs: never grab the real mouse or read the real keyboard.</summary>
    public static bool Headless;

    /// <summary>Test scripts and bots: actions held / pressed, taken into the next frame.</summary>
    public static readonly HashSet<string> FakeDown = new();
    static readonly HashSet<string> fakePressed = new();
    public static void FakePress(string action) => fakePressed.Add(action);
    /// <summary>Kept for old callers: presses are now taken (and cleared) when the next frame starts.</summary>
    public static void EndFakeFrame() { }
    /// <summary>Bots: mouse movement to add each frame while set (turning the camera).</summary>
    public static Vector2 FakeMouseDelta;

    /// <summary>One frame of input, as the game saw it.</summary>
    public sealed class Frame
    {
        public readonly HashSet<int> KeysDown = new(), KeysPressed = new();
        public int MouseDown, MousePressed;          // bit per mouse button
        public Vector2 MousePosition, MouseDelta;
        public float Wheel;
        public bool Focused = true;
        public readonly HashSet<string> FakeDown = new(), FakePressed = new();

        public void Clear()
        {
            KeysDown.Clear(); KeysPressed.Clear(); FakeDown.Clear(); FakePressed.Clear();
            MouseDown = MousePressed = 0; MousePosition = MouseDelta = Vector2.Zero; Wheel = 0f; Focused = true;
        }
    }

    static readonly Frame now = new();
    static readonly KeyboardKey[] AllKeys = Enum.GetValues<KeyboardKey>().Where(k => k != KeyboardKey.Null).Distinct().ToArray();
    static readonly MouseButton[] AllButtons = Enum.GetValues<MouseButton>().Distinct().ToArray();

    /// <summary>Once a frame, by the engine, after the clock: take this frame's input (or the recording's).</summary>
    internal static void BeginFrame()
    {
        now.Clear();
        if (Recorder.State == Recorder.Mode.Playing) Recorder.ReadInput(now);
        else
        {
            if (!Headless)
            {
                foreach (var k in AllKeys)
                {
                    if (IsKeyDown(k)) now.KeysDown.Add((int)k);
                    if (IsKeyPressed(k)) now.KeysPressed.Add((int)k);
                }
                foreach (var b in AllButtons)
                {
                    if (IsMouseButtonDown(b)) now.MouseDown |= 1 << (int)b;
                    if (IsMouseButtonPressed(b)) now.MousePressed |= 1 << (int)b;
                }
                now.MousePosition = GetMousePosition();
                now.MouseDelta = GetMouseDelta();
                now.Wheel = GetMouseWheelMove();
                now.Focused = IsWindowFocused();
            }
            now.MouseDelta += FakeMouseDelta;
            now.FakeDown.UnionWith(FakeDown);
            now.FakePressed.UnionWith(fakePressed);
            fakePressed.Clear();
            if (Recorder.State == Recorder.Mode.Recording) Recorder.Write(Clock.Delta, now);
        }
    }

    public static void Bind(string action, params KeyboardKey[] keys) => bindings[action] = keys;

    public static void BindMouse(string action, params MouseButton[] buttons) => mouseBindings[action] = buttons;

    /// <summary>The first key bound to an action, as a prompt shows it ("E", "CAPS LOCK"); "?" when unbound.</summary>
    public static string KeyName(string action) => bindings.TryGetValue(action, out var keys) && keys.Length > 0
        ? keys[0] switch { KeyboardKey.LeftControl => "CTRL", KeyboardKey.CapsLock => "CAPS LOCK", KeyboardKey.Tab => "TAB", var k => k.ToString().ToUpperInvariant() }
        : "?";

    /// <summary>Actions this says are blocked read as not held and not pressed (a cutscene has the controls).</summary>
    public static Predicate<string>? Blocked;

    public static bool IsDown(string action)
    {
        if (Blocked?.Invoke(action) == true) return false;
        if (now.FakeDown.Contains(action)) return true;
        if (bindings.TryGetValue(action, out var keys))
            foreach (var k in keys)
                if (now.KeysDown.Contains((int)k)) return true;
        if (mouseBindings.TryGetValue(action, out var buttons))
            foreach (var b in buttons)
                if ((now.MouseDown & (1 << (int)b)) != 0) return true;
        return false;
    }

    public static bool IsPressed(string action)
    {
        if (Blocked?.Invoke(action) == true) return false;
        if (now.FakePressed.Contains(action)) return true;
        if (bindings.TryGetValue(action, out var keys))
            foreach (var k in keys)
                if (now.KeysPressed.Contains((int)k)) return true;
        if (mouseBindings.TryGetValue(action, out var buttons))
            foreach (var b in buttons)
                if ((now.MousePressed & (1 << (int)b)) != 0) return true;
        return false;
    }

    // Raw keys and mouse, for menus. Still from this frame's input, so they're recorded too.
    public static bool KeyDown(KeyboardKey k) => now.KeysDown.Contains((int)k);
    public static bool KeyPressed(KeyboardKey k) => now.KeysPressed.Contains((int)k);
    public static bool MouseButtonPressed(MouseButton b) => (now.MousePressed & (1 << (int)b)) != 0;
    public static Vector2 MousePosition => now.MousePosition;
    /// <summary>How far the mouse moved, locked or not (menus: "did the mouse move?").</summary>
    public static Vector2 RawMouseDelta => now.MouseDelta;
    public static bool WindowFocused => now.Focused;

    /// <summary>-1, 0 or +1 from two opposing actions.</summary>
    public static float Axis(string negative, string positive)
        => (IsDown(positive) ? 1f : 0f) - (IsDown(negative) ? 1f : 0f);

    /// <summary>2D stick from four actions, normalized so diagonals aren't faster.</summary>
    public static Vector2 Vector(string left, string right, string back, string forward)
    {
        var v = new Vector2(Axis(left, right), Axis(back, forward));
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }

    public static Vector2 MouseDelta => CursorLocked ? now.MouseDelta : Vector2.Zero;

    public static float MouseWheel => now.Wheel;

    public static void LockCursor(bool locked)
    {
        CursorLocked = locked;
        if (Headless || Recorder.State == Recorder.Mode.Playing) return;
        if (locked) DisableCursor();
        else EnableCursor();
    }
}
