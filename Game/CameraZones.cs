using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Camera zones (Uncharted's per-area framing): a level box with "camera": [distance, height, pitch] frames the view on
/// purpose while the player stands in it, close and low in a corridor, further back in a fight room. The camera eases
/// in on entering and back out on leaving (ThirdPersonCamera.Zone*). Walls still pull the view in as everywhere.
/// A box with "cameraShot": "<marker>" swings the view to that marker the first time he walks in (a guard spotted, a
/// door opening) for CameraShotTime, without a cutscene: he keeps moving, and moving the mouse takes the view back.
/// </summary>
public sealed class CameraZones : Entity
{
    readonly List<(Aabb Box, float Distance, float Height, float Pitch)> zones = new();
    readonly List<(Aabb Box, Vector3 At, string Marker)> shots = new();   // "cameraShot" zones, each fired once
    readonly HashSet<int> shotsDone = new();
    readonly Player player;
    readonly ThirdPersonCamera camera;
    Vector3 shotAt;
    float shotLeft;

    public CameraZones(LevelData level, Player player, ThirdPersonCamera camera)
    {
        this.player = player;
        this.camera = camera;
        foreach (var b in level.Boxes)
            if (b.Camera is { Length: >= 1 } c)
            {
                var box = b.Bounds();
                zones.Add((new Aabb(box.Min - new Vector3(GameSettings.TriggerPadding), box.Max + new Vector3(GameSettings.TriggerPadding)),
                           c[0], c.Length > 1 ? c[1] : 0f, c.Length > 2 ? c[2] * MathF.PI / 180f : GameSettings.CameraRestPitch));
            }
        foreach (var b in level.Boxes)
            if (!string.IsNullOrWhiteSpace(b.CameraShot))
            {
                var m = level.Markers.FirstOrDefault(m => m.Name == b.CameraShot);
                if (m == null) { Console.WriteLine($"cameraShot: no marker \"{b.CameraShot}\" in this level"); continue; }
                var box = b.Bounds();
                shots.Add((new Aabb(box.Min - new Vector3(GameSettings.TriggerPadding), box.Max + new Vector3(GameSettings.TriggerPadding)),
                           LevelLoader.ToVector3(m.Position), m.Name));
            }
    }

    public override void Update(float dt)
    {
        camera.ZoneTarget = 0f;
        var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
        Shots(body, dt);
        foreach (var z in zones)
            if (body.Intersects(z.Box))
            {
                camera.ZoneTarget = 1f;
                camera.ZoneDistance = z.Distance; camera.ZoneHeight = z.Height; camera.ZonePitch = z.Pitch;
                break;
            }
    }

    // A "cameraShot" zone walked into starts its swing; camera.ShotLeft shows it to scenarios.
    void Shots(Aabb body, float dt)
    {
        if (shotLeft > 0f)
        {
            // The mouse moved since it began: the player wants the view back.
            if (camera.SinceMouse < GameSettings.CameraShotTime - shotLeft || player.IsDead) shotLeft = 0f;
            else
            {
                camera.SteerToward(player.Position + new Vector3(0f, GameSettings.PlayerHeight * 0.9f, 0f), shotAt, dt, 4f);
                shotLeft = MathF.Max(0f, shotLeft - dt);
            }
            camera.ShotLeft = shotLeft;
            return;
        }
        for (int i = 0; i < shots.Count; i++)
            if (!shotsDone.Contains(i) && body.Intersects(shots[i].Box))
            {
                shotsDone.Add(i);
                shotAt = shots[i].At;
                camera.ShotLeft = shotLeft = GameSettings.CameraShotTime;
                EventLog.Add("camera", "camera_shot", shots[i].Marker);
                return;
            }
    }
}
