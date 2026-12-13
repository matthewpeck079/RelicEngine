using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// The look button (Uncharted's "look" prompt): near something worth seeing, "Hold F to look" comes up and holding
/// it swings the camera to it. Points come from level things with "lookAt": [x, y, z] (stand inside the thing's box),
/// and from story beats that have one right now (the RPG gunner taking aim), which win over the level's.
/// </summary>
public sealed class LookPoints : Entity
{
    readonly List<(Aabb Box, Vector3 At)> zones = new();
    readonly List<Func<Vector3?>> beats = new();
    readonly Player player;
    readonly ThirdPersonCamera camera;

    /// <summary>What there is to look at from where the player is now (for the prompt, scenarios and the play tool).</summary>
    public Vector3? Current { get; private set; }
    public bool Looking { get; private set; }

    public LookPoints(LevelData level, Player player, ThirdPersonCamera camera)
    {
        this.player = player;
        this.camera = camera;
        foreach (var b in level.Boxes)
            if (b.LookAt is { Length: 3 } at)
            {
                var box = b.Bounds();
                zones.Add((new Aabb(box.Min - new Vector3(GameSettings.TriggerPadding), box.Max + new Vector3(GameSettings.TriggerPadding)), LevelLoader.ToVector3(at)));
            }
    }

    /// <summary>A story beat's point of interest while it has one (null otherwise).</summary>
    public void AddBeat(Func<Vector3?> where) => beats.Add(where);

    public override void Update(float dt)
    {
        Current = null;
        if (!player.IsDead)
        {
            foreach (var b in beats) if (b() is Vector3 p) { Current = p; break; }
            if (Current == null)
            {
                var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
                foreach (var z in zones) if (body.Intersects(z.Box)) { Current = z.At; break; }
            }
        }
        Looking = Current is Vector3 at && Input.IsDown(GameActions.Look);
        if (Looking) camera.SteerToward(player.Position + new Vector3(0f, GameSettings.PlayerHeight * 0.9f, 0f), Current!.Value, dt);
    }

    public override void DrawUi()
    {
        if (Current != null && !Looking) Hud.DrawPrompt($"Hold {Input.KeyName(GameActions.Look)} to look");
    }
}
