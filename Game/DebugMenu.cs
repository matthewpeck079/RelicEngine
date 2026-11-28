using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Developer menu (F3). Frees the mouse and shows a list of buttons; clicking one runs it and
/// closes the menu. The scene decides which buttons exist (see GameScene.Load).
/// </summary>
public sealed class DebugMenu : Entity
{
    public sealed record Option(string Label, Action Run);

    static readonly Color Panel = new((byte)20, (byte)22, (byte)26, (byte)225);
    static readonly Color Button = new((byte)55, (byte)60, (byte)70, (byte)255);
    static readonly Color ButtonHover = new((byte)85, (byte)95, (byte)112, (byte)255);

    readonly List<Option> options;

    public bool IsOpen { get; private set; }

    public DebugMenu(List<Option> options) => this.options = options;

    const int Width = 360, ButtonHeight = 40, Pad = 16, TitleHeight = 40;

    Rectangle PanelRect()
    {
        int rows = Math.Max(options.Count, 1);
        int height = TitleHeight + rows * (ButtonHeight + 10) + Pad;
        return new Rectangle((GetScreenWidth() - Width) / 2f, (GetScreenHeight() - height) / 2f, Width, height);
    }

    Rectangle ButtonRect(int i)
    {
        Rectangle p = PanelRect();
        return new Rectangle(p.X + Pad, p.Y + TitleHeight + i * (ButtonHeight + 10), Width - Pad * 2, ButtonHeight);
    }

    public override void Update(float dt)
    {
        if (Input.IsPressed(GameActions.ToggleDebugMenu))
        {
            IsOpen = !IsOpen;
            Input.LockCursor(!IsOpen);
            return;
        }

        bool clicked = IsMouseButtonPressed(MouseButton.Left);
        if (!IsOpen || !clicked) return;

        Vector2 mouse = GetMousePosition();
        for (int i = 0; i < options.Count; i++)
        {
            bool hit = CheckCollisionPointRec(mouse, ButtonRect(i));
            if (hit)
            {
                options[i].Run();
                IsOpen = false;
                Input.LockCursor(true);
                return;
            }
        }
    }

    public override void DrawUi()
    {
        if (!IsOpen) return;

        Rectangle p = PanelRect();
        DrawRectangleRec(p, Panel);
        DrawText("DEBUG MENU  (F3 to close)", (int)p.X + Pad, (int)p.Y + 12, 18, Color.LightGray);

        if (options.Count == 0)
        {
            DrawText("Nothing to do in this level.", (int)p.X + Pad, (int)p.Y + TitleHeight + 10, 18, Color.Gray);
            return;
        }

        Vector2 mouse = GetMousePosition();
        for (int i = 0; i < options.Count; i++)
        {
            Rectangle r = ButtonRect(i);
            bool hover = CheckCollisionPointRec(mouse, r);
            DrawRectangleRec(r, hover ? ButtonHover : Button);
            DrawText(options[i].Label, (int)r.X + 12, (int)(r.Y + (r.Height - 20) / 2), 20, Color.RayWhite);
        }
    }
}
