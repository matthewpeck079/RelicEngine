using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>Every input action name, in one place. Rebind keys here.</summary>
public static class GameActions
{
    public const string MoveForward = "MoveForward";
    public const string MoveBack = "MoveBack";
    public const string MoveLeft = "MoveLeft";
    public const string MoveRight = "MoveRight";
    public const string Run = "Run";
    public const string Jump = "Jump";
    public const string Drop = "Drop";
    public const string Respawn = "Respawn";
    public const string Aim = "Aim";
    public const string Fire = "Fire";
    public const string Reload = "Reload";
    public const string Weapon1 = "Weapon1";
    public const string Weapon2 = "Weapon2";
    public const string NextWeapon = "NextWeapon";
    public const string Grenade = "Grenade";
    public const string ReleaseMouse = "ReleaseMouse";
    public const string ToggleDebug = "ToggleDebug";
    public const string ToggleColliders = "ToggleColliders";
    public const string ToggleDebugMenu = "ToggleDebugMenu";
    public const string ReloadLevel = "ReloadLevel";
    public const string NextLevel = "NextLevel";
    public const string BackToEditor = "BackToEditor";
    public const string Interact = "Interact";
    public const string Look = "Look";
    public const string Confirm = "Confirm";   // menus (the launcher): pick the focused item
    public const string Cover = "Cover";               // on the ground (C also drops from a hang)
    public const string WalkToggle = "WalkToggle";     // a careful walk, on and off
    public const string Crouch = "Crouch";             // on the ground (Ctrl also drops from a hang)
    public const string SwapShoulder = "SwapShoulder"; // scenarios: flips the camera's shoulder
    public const string ShoulderLeft = "ShoulderLeft";
    public const string ShoulderRight = "ShoulderRight";

    // The layout: W A S D move, Shift run, Space jump, mouse aim / fire, R reload, 1 2 / Tab weapons, G grenade,
    // Q / E camera shoulder, F use, V look, C cover (and let go of a ledge), Ctrl crouch, Caps Lock walk.
    // Prompts take their key from here (Input.KeyName), so rebinding one changes what the HUD says too.
    public static void RegisterDefaultBindings()
    {
        Input.Bind(MoveForward, KeyboardKey.W, KeyboardKey.Up);
        Input.Bind(MoveBack, KeyboardKey.S, KeyboardKey.Down);
        Input.Bind(MoveLeft, KeyboardKey.A, KeyboardKey.Left);
        Input.Bind(MoveRight, KeyboardKey.D, KeyboardKey.Right);
        Input.Bind(Run, KeyboardKey.LeftShift);
        Input.Bind(Jump, KeyboardKey.Space);
        Input.Bind(Drop, KeyboardKey.C, KeyboardKey.LeftControl);
        Input.Bind(Respawn, KeyboardKey.Backspace);
        Input.BindMouse(Aim, MouseButton.Right);
        Input.BindMouse(Fire, MouseButton.Left);
        Input.Bind(Reload, KeyboardKey.R);
        Input.Bind(Weapon1, KeyboardKey.One);
        Input.Bind(Weapon2, KeyboardKey.Two);
        Input.Bind(NextWeapon, KeyboardKey.Tab);   // (the mouse wheel zooms the camera)
        Input.Bind(Grenade, KeyboardKey.G);   // (the Roblox game also had L1; Input has no gamepad yet)
        Input.Bind(ReleaseMouse, KeyboardKey.Escape);
        Input.Bind(ToggleDebug, KeyboardKey.F1);
        Input.Bind(ToggleColliders, KeyboardKey.F2);
        Input.Bind(ToggleDebugMenu, KeyboardKey.F3);
        Input.Bind(ReloadLevel, KeyboardKey.F5);
        Input.Bind(NextLevel, KeyboardKey.F6);
        Input.Bind(BackToEditor, KeyboardKey.F4);
        Input.Bind(Interact, KeyboardKey.F);
        Input.Bind(Look, KeyboardKey.V);
        Input.Bind(Confirm, KeyboardKey.Enter, KeyboardKey.KpEnter, KeyboardKey.Space);
        Input.Bind(Cover, KeyboardKey.C);
        Input.Bind(Crouch, KeyboardKey.LeftControl);
        Input.Bind(WalkToggle, KeyboardKey.CapsLock);
        Input.Bind(SwapShoulder);
        Input.Bind(ShoulderLeft, KeyboardKey.Q);
        Input.Bind(ShoulderRight, KeyboardKey.E);
    }
}
