using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// "--poses folder": every pose the character body can do, side by side, lit like the game.
/// A test hook for checking the body without playing (the picture is saved by ShotRunner).
/// </summary>
public sealed class PoseSheetScene : Scene
{
    readonly WorldLighting lighting;
    readonly (string Name, CharacterRig Rig, CharacterLook Look, Func<float, CharacterInput> Input)[] cast;
    Camera3D camera;
    float time;
    public float Yaw = 0.55f;
    /// <summary>-1 = everyone; otherwise a close-up of that pose.</summary>
    public int Focus = -1;
    public int Count => cast.Length;
    public override Camera3D Camera => camera;

    public PoseSheetScene()
    {
        ClearColor = new Color((byte)150, (byte)175, (byte)200, (byte)255);
        lighting = new WorldLighting(new LightingData(), ClearColor);
        CharacterLook hero = CharacterLook.Explorer;
        CharacterLook crew = CharacterLook.Crew(new Color((byte)120, (byte)52, (byte)40, (byte)255), new Color((byte)200, (byte)170, (byte)60, (byte)255));
        var face = -Vector3.UnitZ;   // toward the camera

        CharacterInput Basic(float x, CharacterMotion m) => new()
        {
            Motion = m, Feet = new Vector3(x, 0f, 0f), Facing = face,
            WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
        };

        cast = new (string, CharacterRig, CharacterLook, Func<float, CharacterInput>)[]
        {
            ("Idle", new CharacterRig(GameSettings.PlayerHeight), hero, t => Basic(-10.5f, CharacterMotion.Stand)),
            ("Walk", new CharacterRig(GameSettings.PlayerHeight), hero, t => Basic(-7.5f, CharacterMotion.Stand) with { Velocity = face * GameSettings.WalkSpeed }),
            ("Run", new CharacterRig(GameSettings.PlayerHeight), hero, t => Basic(-4.5f, CharacterMotion.Stand) with { Velocity = face * GameSettings.RunSpeed, Lean = face * 0.05f }),
            ("Jump", new CharacterRig(GameSettings.PlayerHeight), hero, t => Basic(-1.5f, CharacterMotion.Air) with { Feet = new Vector3(-1.5f, 0.6f, 0f), Velocity = new Vector3(0, 4f, 0) }),
            ("Aim", new CharacterRig(GameSettings.PlayerHeight), hero, t =>
            {
                var c = Basic(1.5f, CharacterMotion.Stand);
                Vector3 right = Vector3.Cross(face, Vector3.UnitY);
                Vector3 grip = c.Feet + new Vector3(0, GameSettings.MuzzleHeight, 0) + face * (GameSettings.MuzzleForward - 0.3f) + right * GameSettings.MuzzleRight;
                c.RightHand = grip + face * 0.04f;
                c.LeftHand = grip + face * 0.02f - right * 0.06f - new Vector3(0, 0.02f, 0);
                return c;
            }),
            ("Hang", new CharacterRig(GameSettings.PlayerHeight), hero, t => Hang(4.5f, 0f, face)),
            ("Shimmy", new CharacterRig(GameSettings.PlayerHeight), hero, t => Hang(7.5f, GameSettings.ShimmySpeed, face)),
            ("Climb up", new CharacterRig(GameSettings.PlayerHeight), hero, t =>
            {
                var c = Hang(10.5f, 0f, face);
                c.Motion = CharacterMotion.ClimbUp;
                c.ClimbT = 0.45f;
                c.ClimbEnd = c.Grip - c.WallNormal * 0.9f;
                return c;
            }),
            ("Crew", new CharacterRig(GameSettings.EnemyHeight), crew, t => Basic(13.5f, CharacterMotion.Stand) with { Velocity = face * 4f }),
            ("Down", new CharacterRig(GameSettings.EnemyHeight), crew, t => Basic(16.5f, CharacterMotion.Dead) with { Facing = Vector3.UnitX }),
        };

        camera = new Camera3D { Up = Vector3.UnitY, FovY = 34f, Projection = CameraProjection.Perspective };
        PlaceCamera();
    }

    /// <summary>Hanging from a lip whose top is 2.3 m up, the wall behind the character.</summary>
    static CharacterInput Hang(float x, float shimmy, Vector3 face) => new()
    {
        Motion = CharacterMotion.Hang, Facing = face, Feet = new Vector3(x, 0.6f, 0f),
        Grip = new Vector3(x, 2.3f, 0.3f), WallNormal = face, OnLip = true, Shimmy = shimmy,
        WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
    };

    void PlaceCamera()
    {
        if (Focus >= 0 && Focus < cast.Length)
        {
            var c = cast[Focus].Input(time);
            var target = c.Feet with { Y = c.Motion is CharacterMotion.Hang or CharacterMotion.ClimbUp ? 1.6f : c.Feet.Y + 0.95f };
            camera.Target = target;
            camera.Position = target + new Vector3(MathF.Sin(Yaw) * 3.6f, 0.5f, -MathF.Cos(Yaw) * 3.6f);
            return;
        }
        var all = new Vector3(3f, 1.1f, 0f);
        camera.Target = all;
        camera.Position = all + new Vector3(MathF.Sin(Yaw) * -6f, 2.2f, -MathF.Cos(Yaw) * 25f);
    }

    public override void Update(float dt)
    {
        base.Update(dt);
        time += dt;
        foreach (var c in cast) c.Rig.Animate(c.Input(time), dt);
        PlaceCamera();
    }

    protected override void DrawWorld3D(float alpha)
    {
        lighting.Begin(camera);
        lighting.SetSurface(Surface.None);
        DrawPlane(new Vector3(3f, 0f, 0f), new Vector2(40f, 14f), new Color((byte)96, (byte)104, (byte)72, (byte)255));
        // The wall the climbers hang on, with its lip.
        DrawCube(new Vector3(7.5f, 1.4f, 0.75f), 10f, 2.8f, 0.9f, new Color((byte)120, (byte)116, (byte)100, (byte)255));
        DrawCube(new Vector3(7.5f, 2.175f, 0.15f), 10f, 0.25f, 0.3f, new Color((byte)150, (byte)142, (byte)118, (byte)255));
        foreach (var c in cast) if (c.Look != CharacterLook.Explorer) c.Rig.Draw(c.Look);
        lighting.End();
        ModelShading.Configure(new LightingData(), ClearColor);
        var body = SkinnedBody.Get("explorer");
        foreach (var c in cast)
            if (c.Look == CharacterLook.Explorer)
            {
                if (body != null) body.Draw(c.Rig);
                else c.Rig.Draw(c.Look);
            }
    }

    protected override void DrawHud()
    {
        foreach (var c in cast)
        {
            Vector3 p = c.Input(time).Feet with { Y = -0.2f };
            Vector2 s = GetWorldToScreen(p, camera);
            int w = MeasureText(c.Name, 20);
            DrawText(c.Name, (int)s.X - w / 2, (int)s.Y + 6, 20, Color.Black);
        }
    }

    public override void Unload() => lighting.Unload();
}
