using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>A floating collectible. Placed from the level file's "treasures" list.</summary>
public sealed class Treasure : Entity
{
    readonly Vector3 basePosition;
    readonly Player player;
    readonly Action onCollected;
    float time;

    public Treasure(Vector3 position, Player player, Action onCollected)
    {
        basePosition = position;
        this.player = player;
        this.onCollected = onCollected;
        time = position.X * 0.7f + position.Z * 0.3f; // stagger the bobbing
    }

    Vector3 CurrentPosition => basePosition + new Vector3(0f, MathF.Sin(time * 2f) * 0.15f, 0f);

    public override void Update(float dt)
    {
        time += dt;
        if (Vector3.Distance(player.Center, CurrentPosition) < GameSettings.TreasurePickupRadius)
        {
            onCollected();
            Destroy();
        }
    }

    public override void Draw3D(float alpha)
    {
        Vector3 p = CurrentPosition;
        DrawSphere(p, 0.25f, Color.Gold);
        DrawSphereWires(p, 0.27f, 6, 8, Color.Orange);
    }
}
